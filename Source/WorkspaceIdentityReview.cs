using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace SmartMetadataMatcher
{
    internal enum IdentityPlatformFit { Compatible, Incompatible, Unknown }

    // Manual IGDB choices are only lookup suggestions. Confirmation records a user's
    // identity decision, never grants permission to import or bypass live preflight.
    internal static class WorkspaceIdentityRules
    {
        internal static IdentityPlatformFit CandidatePlatform(CatalogInput input,CatalogGame candidate)
        {
            var targets=CatalogCore.TargetPlatforms(input);
            if (targets.Length==0 || candidate==null || !HasComparableIdentity(candidate,candidate.Id))
                return IdentityPlatformFit.Unknown;
            return CatalogCore.CoversPlatforms(candidate.PlatformIds,targets) ?
                IdentityPlatformFit.Compatible : IdentityPlatformFit.Incompatible;
        }

        internal static List<CatalogGame> CandidateOptions(CatalogInput input,IEnumerable<CatalogGame> records,
            ISet<long> rejected,out int omitted)
        {
            var groups=(records ?? Enumerable.Empty<CatalogGame>()).Where(g=>g!=null && g.Id>0).GroupBy(g=>g.Id).ToList();
            var allowed=groups.Where(group=>!rejected.Contains(group.Key) &&
                !group.Any(g=>CandidatePlatform(input,g)==IdentityPlatformFit.Incompatible))
                .Select(group=>group.OrderByDescending(g=>CandidatePlatform(input,g)==IdentityPlatformFit.Compatible).First())
                .ToList();
            omitted=groups.Count-allowed.Count;
            return allowed;
        }

        internal sealed class RankedChoice
        {
            internal CatalogGame Game;
            internal IdentityPlatformFit Fit;
            internal bool Steam, Date, Title, Conflict, Developer, AliasOnly, EditionConflict;
            internal double Similarity;
            internal int ContextAgreement;
            internal string Evidence, MatchingDeveloper;
            internal bool Supported { get { return Fit==IdentityPlatformFit.Compatible && !Conflict && Title && (Steam || Date); } }
        }

        internal static List<RankedChoice> RankOptions(CatalogInput input,IEnumerable<CatalogGame> records,
            ISet<long> rejected,out int omitted)
        {
            var platforms=CatalogCore.TargetPlatforms(input);
            return CandidateOptions(input,records,rejected,out omitted).Select(game=>{
                var match=CatalogCore.Choose(input,new[]{game});
                var fit=CandidatePlatform(input,game);
                bool steam=input.SteamAppId>0 && platforms.Length==1 && platforms[0]==6 &&
                    game.SteamAppIds!=null && game.SteamAppIds.Contains(input.SteamAppId);
                bool platformDate=input.LocalReleaseYear>=1970 && !input.LocalReleaseFromMatcher && platforms.Length>0 &&
                    (game.ReleaseDates??new List<CatalogRelease>()).Any(r=>r!=null && platforms.Contains(r.PlatformId) && r.Year==input.LocalReleaseYear);
                bool originalDate=input.LocalReleaseYear>=1970 && !input.LocalReleaseFromMatcher &&
                    String.Equals(CatalogCore.QueryTitle(input.Name,input.Platform),game.Name,StringComparison.OrdinalIgnoreCase) &&
                    game.FirstReleaseYear==input.LocalReleaseYear;
                bool date=platformDate || originalDate;
                bool title=match.Game!=null && match.ExactTrustedTitleEvidence && !match.AliasOnlyUnrelatedTitle;
                bool conflict=match.Game==null || match.EditionConflict || !CatalogSmartResolver.LiveIdentityCompatible(input,game);
                var matchingDeveloper=FirstNameAgreement(input.ReviewDevelopers,game.Developers);
                bool developers=matchingDeveloper!=null;
                bool publishers=FirstNameAgreement(input.ReviewPublishers,game.Publishers)!=null;
                bool genres=FirstNameAgreement(input.ReviewGenres,game.Genres)!=null;
                return new RankedChoice {Game=game,Fit=fit,Developer=developers,MatchingDeveloper=matchingDeveloper,AliasOnly=match.AliasOnlyUnrelatedTitle,EditionConflict=match.EditionConflict,Steam=steam,Date=date,Title=title,Conflict=conflict,
                    Similarity=match.Score,ContextAgreement=(developers ? 2 : 0)+(publishers ? 2 : 0)+(genres ? 1 : 0),
                    Evidence=String.Join(" · ",new[]{fit==IdentityPlatformFit.Compatible ? "Platform listed" : "Platform evidence missing",
                        title ? "Exact title/alias" : "Title needs review", steam ? "Steam link" : null,
                        platformDate ? "Platform year agrees" : originalDate ? "Original release year agrees" : null, developers ? "Developer agrees" : null,
                        publishers ? "Publisher agrees" : null, genres ? "Genre agrees" : null,
                        conflict ? "Check release/edition" : null}.Where(x=>x!=null))};
            }).OrderByDescending(x=>x.Fit==IdentityPlatformFit.Compatible).ThenBy(x=>x.Conflict)
                .ThenByDescending(x=>x.Steam).ThenByDescending(x=>x.Title).ThenByDescending(x=>x.Date)
                .ThenByDescending(x=>x.ContextAgreement).ThenByDescending(x=>x.Similarity).ThenBy(x=>x.Game.Id).ToList();
        }

        private static string FirstNameAgreement(IEnumerable<string> local,IEnumerable<string> catalog)
        {
            return (local??Enumerable.Empty<string>()).Where(x=>!String.IsNullOrWhiteSpace(x))
                .Select(x=>x.Trim()).Intersect((catalog??Enumerable.Empty<string>()).Where(x=>!String.IsNullOrWhiteSpace(x))
                .Select(x=>x.Trim()),StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }

        // Deliberately no suggestion when another supported identity survives.
        // A suggestion is never a confirmation or import permission.
        internal static long SuggestedChoice(List<RankedChoice> ranked,long verifiedId=0)
        {
            if (ranked==null || ranked.Count==0) return 0;
            if (verifiedId>0)
                return ranked.Any(x=>x.Game.Id==verifiedId && x.Fit==IdentityPlatformFit.Compatible) ? verifiedId : 0;
            var lead=ranked[0];
            if (lead.Supported && ranked.Count(x=>x.Supported)==1) return lead.Game.Id;
            // A credit distinguishes homonyms for review only when we know the rivals' credits.
            // At the eight-lead display limit, additional same-title records may have been omitted.
            if (ranked.Count>1 && ranked.Count<8 && lead.Developer && ranked.All(x=>x.Title && !x.Conflict &&
                x.Fit==IdentityPlatformFit.Compatible && x.Game.Developers!=null &&
                x.Game.Developers.Any(d=>!String.IsNullOrWhiteSpace(d))) &&
                ranked.Skip(1).All(x=>!x.Developer && !x.Supported)) return lead.Game.Id;
            return 0;
        }

        internal static bool MatchesExact(CatalogInput current, long id, string title, CatalogGame exact)
        {
            return ExactConflict(current,id,title,exact) == null;
        }
        // The same exact gate is used for confirmation and writes. Expose the
        // specific reason instead of reporting every failure as a changed identity.
        internal static string ExactConflict(CatalogInput current, long id, string title, CatalogGame exact)
        {
            if (exact == null) return "IGDB no longer returns the saved game. Choose the correct match.";
            if (id <= 0 || exact.Id != id) return "IGDB returned a different game ID. Choose the correct match.";
            if (String.IsNullOrWhiteSpace(title) || !String.Equals(exact.Name,title,StringComparison.Ordinal))
                return "IGDB title changed to '" + exact.Name + "'. Confirm the correct match.";
            var platforms=CatalogCore.TargetPlatforms(current);
            if (platforms.Length==0) return "This Playnite platform cannot be verified against IGDB.";
            if (!HasComparableIdentity(exact,id)) return "IGDB did not provide verifiable platform evidence for this game.";
            if (!CatalogCore.CoversPlatforms(exact.PlatformIds,platforms))
                return "IGDB '" + exact.Name + "' (ID " + exact.Id + ") does not list " + current.Platform +
                    ".";
            return null;
        }
        // Missing or malformed evidence is not a contradiction. Never persist
        // a permanent identity conflict solely because a provider read is incomplete.
        internal static bool HasComparableIdentity(CatalogGame exact, long id)
        {
            return exact != null && id > 0 && exact.Id == id &&
                !String.IsNullOrWhiteSpace(exact.Name) && exact.PlatformIds != null &&
                exact.PlatformIds.Count > 0 && exact.PlatformIds.All(p => p > 0);
        }
        internal static bool ValidSearch(string value)
        {
            return !String.IsNullOrWhiteSpace(value) && value.Trim().Length >= 2 &&
                value.Trim().Length <= 120 && !value.Any(Char.IsControl);
        }
        internal static bool SameSaved(CatalogScanRecord saved, string id, string title,
            CatalogInput current)
        {
            return saved != null && current != null && current.Id != Guid.Empty &&
                current.MissingCount > 0 &&
                String.Equals(saved.CatalogId, id, StringComparison.Ordinal) &&
                String.Equals(saved.Candidate, title, StringComparison.Ordinal) &&
                saved.GameId == current.Id &&
                String.Equals(saved.Name, current.Name, StringComparison.Ordinal) &&
                String.Equals(saved.Platform, current.Platform, StringComparison.Ordinal) &&
                saved.MissingCount == current.MissingCount &&
                saved.MissingMask.HasValue && saved.MissingMask.Value == current.MissingMask;
        }
        internal static CatalogScanRecord ManualRecord(CatalogInput current, CatalogGame exact,
            DateTime utcNow)
        {
            if (current == null || current.Id == Guid.Empty || current.MissingCount <= 0 ||
                String.IsNullOrWhiteSpace(current.Name) || current.Platform == null ||
                exact == null || exact.Id <= 0 || String.IsNullOrWhiteSpace(exact.Name) ||
                exact.Name.Length > 1024 || utcNow.Kind != DateTimeKind.Utc)
                throw new ArgumentException("Invalid manual identity or live game state");
            return new CatalogScanRecord {
                GameId = current.Id, Name = current.Name, Platform = current.Platform,
                MissingCount = current.MissingCount, MissingMask = current.MissingMask,
                LocalReleaseYear = current.LocalReleaseYear,
                ScannedUtc = utcNow.ToString("o", CultureInfo.InvariantCulture),
                CatalogId = exact.Id.ToString(CultureInfo.InvariantCulture),
                Candidate = exact.Name, Status = "Review", Score = "",
                Evidence = "Manually chosen IGDB identity. Verify game, platform and edition. " +
                    "Not automatic match evidence or import approval.",
                AvailableMetadata = (String.IsNullOrWhiteSpace(exact.Summary) ? "" : "description ") +
                    (String.IsNullOrWhiteSpace(exact.CoverImageId) ? "" : "cover ") +
                    (String.IsNullOrWhiteSpace(exact.ScreenshotImageId) ? "" : "screenshot"),
                Summary = exact.Summary, CoverId = exact.CoverImageId,
                ScreenshotId = exact.ScreenshotImageId, Queries = "Manual exact IGDB ID",
                FoundCount = "1", ReleaseYear = exact.FirstReleaseYear <= 0 ? "" :
                    exact.FirstReleaseYear.ToString(CultureInfo.InvariantCulture),
                Alternatives = ""
            };
        }
    }

    internal sealed class WorkspaceIdentityReview
    {
        private readonly string dataPath;
        internal WorkspaceIdentityReview(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("Plugin data required");
            dataPath = path;
        }
        internal List<CatalogGame> Search(string term, CatalogInput local, string clientId, string clientSecret,
            CancellationToken token)
        {
            if (!WorkspaceIdentityRules.ValidSearch(term))
                throw new ArgumentException("Enter 2–120 characters to search IGDB");
            using (var client = new IgdbReadOnly(clientId, clientSecret))
            {
                var found=client.SearchVariants(new[]{term.Trim()},token);
                var targets=CatalogCore.TargetPlatforms(local);
                if (!found.Any(g=>WorkspaceIdentityRules.CandidatePlatform(local,g)==IdentityPlatformFit.Compatible) &&
                    CatalogSmartResolver.BuildPrefixQuery(term.Trim(),targets).Length>0)
                    found.AddRange(client.SearchTitlePrefix(term.Trim(),targets,token));
                return found;
            }
        }
        internal Dictionary<Guid,CatalogMatch> DiscoverChoices(IEnumerable<CatalogInput> inputs,string clientId,string clientSecret,CancellationToken token)
        {
            var queue=inputs.ToList();
            if (queue.Count==0 || queue.Count>WorkspaceReviewHandoff.MaximumSelectedGames || queue.Select(x=>x.Id).Distinct().Count()!=queue.Count)
                throw new ArgumentException("Invalid review selection.");
            var matches=new Dictionary<Guid,CatalogMatch>();
            using (var client=new IgdbReadOnly(clientId,clientSecret))
            {
                foreach(var input in queue)
                {
                    token.ThrowIfCancellationRequested();
                    var pool=new List<CatalogGame>();
                    var match=WorkspaceCatalogLookup.Discover(input,CatalogCore.QueryVariants(input.Name,input.Platform),client,token,pool);
                    var options=match.NoCompatibleMatch ? new List<CatalogGame>() :
                        match.ReviewLeads??CatalogSmartResolver.ReviewLeads(input,pool);
                    if (match.Game!=null && CatalogCore.CanAutoPlan(match)) options=new[]{match.Game}.Concat(options).ToList();
                    match.ReviewLeads=options;
                    matches.Add(input.Id,match);
                    if (match.ProviderCheckIncomplete) break;
                }
            }
            return matches;
        }

        internal CatalogGame FetchExact(long id, string clientId, string clientSecret,
            CancellationToken token)
        {
            if (id <= 0) throw new ArgumentException("IGDB ID must be positive");
            using (var client = new IgdbReadOnly(clientId, clientSecret))
                return client.FetchById(id, token);
        }

        internal Dictionary<long,CatalogGame> FetchIdentities(IEnumerable<long> ids, string clientId,
            string clientSecret, CancellationToken token)
        {
            using (var client = new IgdbReadOnly(clientId, clientSecret))
                return client.FetchIdentities(ids, token);
        }

        internal void ReadFieldPages(IEnumerable<long> ids, string clientId, string clientSecret,
            CancellationToken token, Action<List<long>,Dictionary<long,CatalogGame>> acceptPage)
        {
            var requested = ids.Distinct().ToList();
            if (requested.Count > WorkspaceReviewHandoff.MaximumSelectedGames || requested.Any(id => id <= 0))
                throw new ArgumentException("Invalid field review selection.");
            using (var client = new IgdbReadOnly(clientId, clientSecret))
            {
                for (int start = 0; start < requested.Count; start += IgdbReadOnly.ExactPageSize)
                {
                    token.ThrowIfCancellationRequested();
                    var page = requested.GetRange(start, Math.Min(IgdbReadOnly.ExactPageSize, requested.Count - start));
                    var records = client.FetchExactPage(page, token);
                    token.ThrowIfCancellationRequested();
                    acceptPage(page, records);
                }
            }
        }

        internal void ConfirmBatch(IEnumerable<Tuple<CatalogInput,CatalogGame>> included)
        {
            var cache = new CatalogScanCache(dataPath);
            cache.Load();
            var now = DateTime.UtcNow;
            var records = included.Select(choice => {
                var live = choice.Item1;
                var exact = choice.Item2;
                CatalogScanRecord saved;
                if (live == null || exact == null || !WorkspaceIdentityRules.MatchesExact(live, exact.Id, exact.Name, exact) ||
                    !cache.TryGet(live, now, out saved) || saved.IdentityConflict!=null || !WorkspaceIdentityRules.SameSaved(saved,
                        exact.Id.ToString(CultureInfo.InvariantCulture), exact.Name, live))
                    throw new InvalidOperationException("A saved identity or platform changed. Recheck identities.");
                return new ConfirmedIdentity { GameId = live.Id, GameName = live.Name, Platform = live.Platform,
                    IgdbId = exact.Id, CatalogTitle = exact.Name, ConfirmedUtc = now.ToString("o", CultureInfo.InvariantCulture) };
            }).ToList();
            var confirmations = new CatalogConfirmedIdentities(dataPath);
            confirmations.Load();
            confirmations.ConfirmMany(records);
        }
        private CatalogScanRecord CheckedCache(CatalogInput live, string expectedId,
            string expectedTitle, out CatalogScanCache cache)
        {
            cache = new CatalogScanCache(dataPath);
            cache.Load(); // Fail closed if existing lookup file is damaged.
            CatalogScanRecord saved;
            if (!cache.TryGet(live, DateTime.UtcNow, out saved) ||
                !WorkspaceIdentityRules.SameSaved(saved, expectedId, expectedTitle, live))
                throw new InvalidOperationException("Saved IGDB identity or Playnite fields changed. Reload first.");
            return saved;
        }
        internal void StageChoice(CatalogInput live, string expectedId, string expectedTitle,
            CatalogGame fetched,string staleChoiceKey = null,bool confirmChoice = false)
        {
            CatalogScanCache cache;
            if (staleChoiceKey == null) CheckedCache(live, expectedId, expectedTitle, out cache);
            else
            {
                cache = new CatalogScanCache(dataPath);
                cache.Load();
                if (!WorkspaceRefreshPolicy.MatchesStaleChoice(cache,live,DateTime.UtcNow,staleChoiceKey))
                    throw new InvalidOperationException("The previous identity changed. Reload before choosing again.");
            }
            if (confirmChoice && (fetched == null || !WorkspaceIdentityRules.MatchesExact(live,fetched.Id,fetched.Name,fetched)))
                throw new InvalidOperationException("The selected IGDB game does not verify for this Playnite platform.");
            var record = WorkspaceIdentityRules.ManualRecord(live, fetched, DateTime.UtcNow);
            var confirmations = new CatalogConfirmedIdentities(dataPath);
            confirmations.Load(); // Preserve fail-closed handling of malformed decisions.
            // Preserve the old authoritative decision until the new Review-only
            // cache record is durable. If confirmation replacement fails, a
            // differing cache ID cannot match the retained confirmation.
            cache.SaveBatch(new [] {record}, DateTime.UtcNow);
            // Explicit approval is an identity decision, not write authorization.
            if (confirmChoice) confirmations.Confirm(live.Id,live.Name,live.Platform,fetched.Id,fetched.Name,DateTime.UtcNow);
            else confirmations.Forget(live.Id);
        }
        internal void Confirm(CatalogInput live, string expectedId, string expectedTitle,
            CatalogGame exact)
        {
            long id;
            if (!Int64.TryParse(expectedId, out id) || !WorkspaceIdentityRules.MatchesExact(live,id,expectedTitle,exact))
                throw new InvalidOperationException(WorkspaceIdentityRules.ExactConflict(live,id,expectedTitle,exact));
            CatalogScanCache cache;
            var saved = CheckedCache(live, expectedId, expectedTitle, out cache);
            if (saved.IdentityConflict != null)
                throw new InvalidOperationException("Choose the correct match to resolve the previous conflict.");
            var confirmations = new CatalogConfirmedIdentities(dataPath);
            confirmations.Load();
            confirmations.Confirm(live.Id, live.Name, live.Platform, exact.Id,
                exact.Name, DateTime.UtcNow);
        }
        internal void Forget(CatalogInput live, string expectedId, string expectedTitle)
        {
            CatalogScanCache cache;
            CheckedCache(live, expectedId, expectedTitle, out cache);
            var confirmations = new CatalogConfirmedIdentities(dataPath);
            confirmations.Load();
            confirmations.Forget(live.Id);
        }
    }
}
