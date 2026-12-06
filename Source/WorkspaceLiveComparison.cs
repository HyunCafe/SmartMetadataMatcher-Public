using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SmartMetadataMatcher
{
    // Read-only field availability evidence for ONE exact IGDB identity.
    // This is not an import plan. Images must still download as valid JPEGs,
    // shared Playnite entities must still be resolved, and every import must
    // pass the existing live preflight, backup and approval path.
    internal sealed class WorkspaceLiveFieldRow
    {
        internal string Field;
        internal string Current;
        internal string PossibleAction;
        internal bool MayAdd;
        internal string ProposedValue;
    }

    internal sealed class WorkspaceLiveComparisonResult
    {
        internal Guid GameId;
        internal string GameName;
        internal string Platform;
        internal int MissingMask, IncompleteMask;
        internal long IgdbId;
        internal string IgdbName;
        internal readonly List<WorkspaceLiveFieldRow> Fields = new List<WorkspaceLiveFieldRow>();
        internal readonly List<string> ArtworkForReview = new List<string>();
        internal int PossibleAdditions { get {return Fields.Count(x => x.MayAdd);} }
        internal string UnavailableFields { get { return String.Join("; ",Fields
            .Where(x=>x.Current=="Missing" && !x.MayAdd).Select(x=>x.Field+": "+x.PossibleAction)); } }
    }

    // One pure missing-only provider plan. Availability is not a download or commit.
    internal sealed class WorkspaceFieldPlan
    {
        internal readonly int AvailableMask, IncompleteMask;
        internal readonly int ReleaseYear;
        internal readonly List<string> Genres, Developers, Publishers, Series;
        internal WorkspaceFieldPlan(CatalogGame exact,long platformId,int missing)
            : this(exact,platformId>0 ? new[]{platformId} : new long[0],missing) { }

        internal WorkspaceFieldPlan(CatalogGame exact,long[] platforms,int missing)
        {
            CatalogEnrichmentNeeds.Count(missing);
            if (exact==null) throw new ArgumentNullException("exact");
            Genres=Names(exact.Genres); Developers=Names(exact.Developers);
            Publishers=Names(exact.Publishers); Series=Names(exact.SeriesNames);
            var years=(exact.ReleaseDates ?? new List<CatalogRelease>())
                .Where(x=>x!=null && x.Year>=1970 && x.Year<=DateTime.UtcNow.Year+5)
                .ToLookup(x=>x.PlatformId,x=>x.Year);
            var earliest=platforms.Select(id=>years[id].DefaultIfEmpty(0).Min()).Distinct().ToList();
            ReleaseYear=earliest.Count==1 ? earliest[0] : 0;
            IncompleteMask=missing & exact.IncompleteMetadataMask;
            if ((missing&(int)CatalogMissingField.Release)!=0 &&
                exact.HasIncompleteReleaseData(platforms))
                IncompleteMask|=(int)CatalogMissingField.Release;
            bool cover=MetadataPlan.SafeImageId(exact.CoverImageId);
            AvailableMask=missing & ~IncompleteMask & CatalogEnrichmentNeeds.Mask(
                !String.IsNullOrWhiteSpace(exact.Summary),cover,
                MetadataPlan.SafeImageId(exact.ScreenshotImageId),cover,ReleaseYear>0,
                Genres.Count>0,Developers.Count>0,Publishers.Count>0,Series.Count>0);
        }
        private static List<string> Names(List<string> values)
        {
            return (values ?? new List<string>()).Where(x=>!String.IsNullOrWhiteSpace(x)).ToList();
        }
        internal bool Has(CatalogMissingField field) {return (AvailableMask & (int)field)!=0;}
    }

    internal static class WorkspaceLiveComparison
    {
        private static string ShortNames(IEnumerable<string> source)
        {
            var values = (source ?? Enumerable.Empty<string>())
                .Where(x => !String.IsNullOrWhiteSpace(x))
                .Select(x => String.Join(" ", x.Split(new [] {'\r','\n','\t'}, StringSplitOptions.RemoveEmptyEntries)).Trim())
                .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (values.Count == 0) return "No IGDB value";
            var text = String.Join(", ", values.Take(3));
            if (text.Length > 95) text = text.Substring(0, 92) + "...";
            if (values.Count > 3) text += " (and " + (values.Count - 3) + " more)";
            return text;
        }
        private static void Add(WorkspaceLiveComparisonResult result, string name, int bit,
            bool available, string value, string unavailable, string proposed)
        {
            bool missing = (result.MissingMask & bit) != 0;
            // Existing supported data is never proposed for replacement.
            if (!missing && name != "Cover") return;
            result.Fields.Add(new WorkspaceLiveFieldRow {
                Field = name,
                Current = missing ? "Missing" : "Present",
                PossibleAction = !missing ? "Keep existing" :
                    available ? value :
                    (result.IncompleteMask & bit)!=0 ? "IGDB returned incomplete or unusable field data" : unavailable,
                MayAdd = missing && available,
                ProposedValue = missing && available ? proposed : null
            });
        }
        internal static WorkspaceLiveComparisonResult Build(CatalogInput current,
            CatalogGame exact, long expectedId, string expectedTitle)
        {
            if (current == null || current.Id == Guid.Empty || current.MissingCount <= 0 ||
                current.MissingMask <= 0 || (current.MissingMask & ~CatalogEnrichmentNeeds.AllMask) != 0 ||
                current.MissingCount != CatalogEnrichmentNeeds.Count(current.MissingMask) ||
                String.IsNullOrWhiteSpace(current.Name) || current.Platform == null ||
                exact == null || expectedId <= 0 || exact.Id != expectedId ||
                String.IsNullOrWhiteSpace(expectedTitle) ||
                !String.Equals(exact.Name, expectedTitle, StringComparison.Ordinal))
                throw new InvalidOperationException("Live IGDB identity or Playnite metadata changed; reload and review again.");
            var result = new WorkspaceLiveComparisonResult {
                GameId = current.Id, GameName = current.Name, Platform = current.Platform,
                MissingMask = current.MissingMask, IgdbId = exact.Id, IgdbName = exact.Name
            };
            var plan=new WorkspaceFieldPlan(exact,CatalogCore.TargetPlatforms(current),current.MissingMask);
            result.IncompleteMask=plan.IncompleteMask;
            bool sharedArt=exact.PlatformIds!=null && exact.PlatformIds.Except(CatalogCore.TargetPlatforms(current)).Any();
            string artNote=sharedArt ? " · verify platform" : "";
            bool desc = !String.IsNullOrWhiteSpace(exact.Summary);
            string summary = desc ? String.Join(" ", exact.Summary.Split(new [] {'\r','\n','\t'},
                StringSplitOptions.RemoveEmptyEntries)).Trim() : "";
            if (summary.Length > 95) summary = summary.Substring(0, 92) + "...";
            Add(result,"Description",1,plan.Has(CatalogMissingField.Description),
                summary.Length == 0 ? "Summary found · verify on import" : summary,
                "Not supplied by IGDB", exact.Summary);
            Add(result,"Cover",2,plan.Has(CatalogMissingField.Cover),
                "Image found · verify JPEG download on import", "No usable IGDB cover ID", "Catalog cover"+artNote);
            Add(result,"Background",4,plan.Has(CatalogMissingField.Background),
                "Screenshot found · verify JPEG download on import", "No usable IGDB screenshot ID", "Catalog screenshot"+artNote);
            Add(result,"Icon",8,plan.Has(CatalogMissingField.Icon),
                "Cover image found · verify JPEG download on import", "No usable IGDB cover ID", "From catalog cover"+artNote);
            if (sharedArt)
                result.ArtworkForReview.AddRange(result.Fields.Where(f=>f.MayAdd &&
                    (f.Field=="Cover" || f.Field=="Background" || f.Field=="Icon")).Select(f=>f.Field));
            string year=plan.ReleaseYear.ToString(CultureInfo.InvariantCulture);
            Add(result,"Release date",16,plan.Has(CatalogMissingField.Release),
                "Year "+year+" · verified for the selected platform scope",
                "No common release year for the selected platform scope", year);
            Add(result,"Genres",32,plan.Has(CatalogMissingField.Genres),
                ShortNames(plan.Genres),"No genres supplied by IGDB",String.Join(", ",plan.Genres.Distinct()));
            Add(result,"Developers",64,plan.Has(CatalogMissingField.Developers),
                ShortNames(plan.Developers),"No developers supplied by IGDB",String.Join(", ",plan.Developers.Distinct()));
            Add(result,"Publishers",128,plan.Has(CatalogMissingField.Publishers),
                ShortNames(plan.Publishers),"No publishers supplied by IGDB",String.Join(", ",plan.Publishers.Distinct()));
            Add(result,"Series",256,plan.Has(CatalogMissingField.Series),
                ShortNames(plan.Series),"No series supplied by IGDB",String.Join(", ",plan.Series.Distinct()));
            result.Fields.Add(new WorkspaceLiveFieldRow {Field="Display title",Current=current.Name,
                PossibleAction="Keep existing · renaming requires separate approval",MayAdd=false});
            return result;
        }
    }
}
