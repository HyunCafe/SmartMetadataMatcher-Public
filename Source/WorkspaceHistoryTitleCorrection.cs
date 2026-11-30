using System;
using System.Collections.Generic;
using System.Linq;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    internal sealed class WorkspaceTitleCorrection
    {
        internal Guid GameId, IdentityOperationId;
        internal long IgdbId;
        internal string CatalogTitle, Platform, BeforeName, AfterName, BeforeSorting, AfterSorting;

        internal bool SamePlan(WorkspaceTitleCorrection other)
        {
            return GameId==other.GameId && IdentityOperationId==other.IdentityOperationId &&
                IgdbId==other.IgdbId && CatalogTitle==other.CatalogTitle && Platform==other.Platform &&
                BeforeName==other.BeforeName && AfterName==other.AfterName &&
                BeforeSorting==other.BeforeSorting && AfterSorting==other.AfterSorting;
        }
    }

    internal static class WorkspaceHistoryTitleCorrection
    {
        private static string Platforms(Game game)
        {
            return CatalogCore.PlatformLabel(game.Platforms == null ? null : game.Platforms.Select(p=>p.Name));
        }

        internal static List<WorkspaceTitleCorrection> Preview(IPlayniteAPI api, string dataPath,
            IEnumerable<Guid> operationIds)
        {
            var journal = new EnrichmentJournal(dataPath);
            var recovery = CatalogRecoveryConsistency.Inspect(journal.MediaStaging.AllStages(),journal.AllEntries());
            if (!recovery.AllowsWrites)
                throw new InvalidOperationException("Recovery is required before correcting titles: " + recovery.Problems[0]);
            var active = journal.Committed();
            var selected = new HashSet<Guid>(operationIds);
            var gameIds = active.Where(x=>selected.Contains(x.OperationId)).Select(x=>x.GameId).Distinct().ToList();
            if (selected.Count==0 || active.Count(x=>selected.Contains(x.OperationId))!=selected.Count)
                throw new InvalidOperationException("Select only currently applied import records.");
            if (gameIds.Count>20)
                throw new InvalidOperationException("Select at most 20 distinct games for a supervised title correction.");

            var games = api.Database.Games.Where(x=>x!=null).ToDictionary(x=>x.Id);
            var titles = games.Values.ToDictionary(x=>x.Id,x=>Tuple.Create(x.Id,x.Name,Platforms(x)));
            var plan = new List<WorkspaceTitleCorrection>();
            foreach (var gameId in gameIds)
            {
                var identity = active.First(x=>x.GameId==gameId);
                Game game;
                if (!games.TryGetValue(gameId,out game) || !EnrichmentPlan.IsExpected(game.Name,identity.AfterName) ||
                    identity.IgdbId<=0 || !EnrichmentPlan.IsSafeTitle(identity.CatalogTitle))
                    throw new InvalidOperationException("The latest recorded identity or title no longer matches a selected game. Reopen History.");
                var platform = titles[gameId].Item3;
                var wanted = EnrichmentPlan.SuggestedUniqueDisplayTitle(game.Name,identity.CatalogTitle,
                    gameId,platform,titles.Values);
                if (String.IsNullOrWhiteSpace(wanted))
                    throw new InvalidOperationException("No unique display title can be proposed for " + game.Name + ".");
                if (String.Equals(game.Name,wanted,StringComparison.Ordinal)) continue;
                plan.Add(new WorkspaceTitleCorrection {
                    GameId=gameId, IdentityOperationId=identity.OperationId, IgdbId=identity.IgdbId,
                    CatalogTitle=identity.CatalogTitle, Platform=platform,
                    BeforeName=game.Name, AfterName=wanted, BeforeSorting=game.SortingName,
                    AfterSorting=String.Equals(game.SortingName,game.Name,StringComparison.Ordinal) ? wanted : game.SortingName
                });
                titles[gameId]=Tuple.Create(gameId,wanted,platform);
            }
            return plan;
        }

        internal static int Apply(IPlayniteAPI api, string dataPath, IList<Guid> operationIds,
            IList<WorkspaceTitleCorrection> approved)
        {
            var current = Preview(api,dataPath,operationIds);
            if (approved.Count==0 || current.Count!=approved.Count || !current.Zip(approved,(x,y)=>x.SamePlan(y)).All(x=>x))
                throw new InvalidOperationException("The correction plan changed after approval. Reopen History.");
            var journal = new EnrichmentJournal(dataPath);
            var completed = 0;
            try
            {
                foreach (var item in current)
                {
                    var game = api.Database.Games[item.GameId];
                    if (game==null || !String.Equals(game.SortingName,item.BeforeSorting,StringComparison.Ordinal) ||
                        !String.Equals(Platforms(game),item.Platform,StringComparison.Ordinal))
                        throw new InvalidOperationException("The platform or sorting title changed after approval.");
                    CatalogEnrichmentWriter.RenameDisplayTitle(api,journal,item.GameId,item.BeforeName,
                        item.IgdbId,item.CatalogTitle,item.AfterName,false);
                    completed++;
                }
                return completed;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Stopped after " + completed + " of " + current.Count +
                    " title corrections. Inspect History before retrying. " + ex.Message,ex);
            }
        }
    }
}
