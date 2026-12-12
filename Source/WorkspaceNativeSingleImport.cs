using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    // First native Design C execution route: one explicitly confirmed game.
    // Network I/O runs off-thread. Only the existing coordinator/writer may
    // change Playnite, and only on its UI dispatcher after fresh verification.
    internal sealed class WorkspaceNativeApprovedSnapshot
    {
        internal Guid GameId;
        internal uint SteamAppId;
        internal string Name, Platform, Description, Cover, Icon, Background, Sorting;
        internal GameExtrasSnapshot Extras;
        internal static WorkspaceNativeApprovedSnapshot Capture(Game game)
        {
            if (game == null) throw new InvalidOperationException("The Playnite game no longer exists.");
            return new WorkspaceNativeApprovedSnapshot {
                GameId=game.Id, Name=game.Name,
                SteamAppId=CatalogCore.PlayniteSteamAppId(game.PluginId,game.GameId),
                Platform=CatalogCore.PlatformLabel(game.Platforms == null ? null : game.Platforms.Select(p=>p.Name)),
                Description=game.Description, Cover=game.CoverImage,
                Icon=game.Icon, Background=game.BackgroundImage,
                Sorting=game.SortingName, Extras=GameExtrasSnapshot.Capture(game)
            };
        }
        internal bool Matches(Game game)
        {
            return game!=null && game.Id==GameId && SteamAppId==CatalogCore.PlayniteSteamAppId(game.PluginId,game.GameId) &&
                String.Equals(game.Name,Name,StringComparison.Ordinal) &&
                String.Equals(CatalogCore.PlatformLabel(game.Platforms == null ? null : game.Platforms.Select(p=>p.Name)),Platform,
                    StringComparison.Ordinal) &&
                EnrichmentPlan.IsExpected(Description,game.Description) &&
                EnrichmentPlan.IsExpected(Cover,game.CoverImage) &&
                EnrichmentPlan.IsExpected(Icon,game.Icon) &&
                EnrichmentPlan.IsExpected(Background,game.BackgroundImage) &&
                EnrichmentPlan.IsExpected(Sorting,game.SortingName) &&
                Extras!=null && Extras.Matches(game);
        }
    }

    internal static class WorkspaceNativeSingleImport
    {
        // A batch owns only private read/replay memos, never authorization.
        // Each commit still reloads exact disk content and checks live state.
        internal sealed class BatchPersistence
        {
            internal readonly string DataPath;
            internal readonly EnrichmentJournal Journal;
            internal readonly CatalogScanCache Cache;
            internal BatchPersistence(string dataPath)
            {
                DataPath=dataPath;
                Journal=new EnrichmentJournal(dataPath,true);
                Cache=new CatalogScanCache(dataPath,true);
            }
        }

        private static void CheckIdentityDecision(string dataPath, CatalogInput input,
            long catalogId, string catalogTitle, bool strict)
        {
            var decisions = new CatalogConfirmedIdentities(dataPath);
            decisions.Load();
            if (strict && !decisions.Has(input.Id)) return;
            if (!decisions.TryMatch(input.Id, input.Name, input.Platform,
                catalogId, catalogTitle))
                throw new InvalidOperationException(
                    "The exact IGDB identity is not currently confirmed. Confirm the game and edition before importing.");
        }
        // For freshly and independently strict-resolved identities only. This
        // never writes a user-confirmation record or bypasses final approval.
        internal static CatalogApplyResult ExecuteStrict(IPlayniteAPI api, string dataPath,
            WorkspaceReviewContract review, Func<Game,CatalogInput> liveSnapshot,
            WorkspaceNativeApprovedSnapshot approved, Dispatcher dispatcher, Guid gameId, long catalogId, string catalogTitle,
            string approvedTitle, CatalogImportDraft draft, string clientId,
            string clientSecret, CancellationToken token, IgdbReadOnly sharedClient=null, CatalogGame prepared=null, BatchPersistence persistence=null)
        {
            return ExecuteCore(api,dataPath,review,liveSnapshot,approved,dispatcher,
                gameId,catalogId,catalogTitle,approvedTitle,draft,clientId,clientSecret,token,true,sharedClient,prepared,true,persistence);
        }
        internal static CatalogApplyResult Execute(IPlayniteAPI api, string dataPath,
            WorkspaceReviewContract review, Func<Game,CatalogInput> liveSnapshot,
            WorkspaceNativeApprovedSnapshot approved, Dispatcher dispatcher, Guid gameId, long catalogId, string catalogTitle,
            string approvedTitle, CatalogImportDraft draft, string clientId,
            string clientSecret, CancellationToken token, IgdbReadOnly sharedClient=null, CatalogGame prepared=null, BatchPersistence persistence=null)
        {
            return ExecuteCore(api,dataPath,review,liveSnapshot,approved,dispatcher,
                gameId,catalogId,catalogTitle,approvedTitle,draft,clientId,clientSecret,token,false,sharedClient,prepared,true,persistence);
        }
        internal static CatalogApplyResult ExecuteCore(IPlayniteAPI api, string dataPath,
            WorkspaceReviewContract review, Func<Game,CatalogInput> liveSnapshot,
            WorkspaceNativeApprovedSnapshot approved, Dispatcher dispatcher, Guid gameId, long catalogId, string catalogTitle,
            string approvedTitle, CatalogImportDraft draft, string clientId,
            string clientSecret, CancellationToken token, bool requireFreshStrict,
            IgdbReadOnly sharedClient=null, CatalogGame prepared=null, bool rename=true, BatchPersistence persistence=null)
        {
            if (api == null || dispatcher == null || liveSnapshot == null || review == null ||
                approved == null || approved.GameId != gameId || gameId == Guid.Empty || catalogId <= 0 ||
                String.IsNullOrWhiteSpace(catalogTitle) ||
                String.IsNullOrWhiteSpace(approvedTitle) ||
                String.IsNullOrWhiteSpace(clientId) ||
                String.IsNullOrWhiteSpace(clientSecret))
                throw new InvalidOperationException("Native import is missing its verified context.");
            if (persistence!=null && !String.Equals(persistence.DataPath,dataPath,StringComparison.Ordinal))
                throw new InvalidOperationException("Batch persistence directory mismatch.");
            token.ThrowIfCancellationRequested();
            CatalogInput approvedIdentity = null;
            dispatcher.Invoke(new Action(() => {
                var game = api.Database.Games[gameId];
                var current = game == null ? null : liveSnapshot(game);
                review.EnsureOneCurrent(gameId,current,catalogId,catalogTitle,approvedTitle,draft);
                CheckIdentityDecision(dataPath,current,catalogId,catalogTitle,requireFreshStrict);
                approvedIdentity = current;
                if (!approved.Matches(game))
                    throw new ImportItemUnavailableException("Playnite metadata changed since final approval.");
            }));
            bool reusedProof=requireFreshStrict && review.HasCurrentProof(approvedIdentity);
            long collectionId=review.CollectionId(gameId);
            long baseReleaseId=review.BaseReleaseId(gameId);
            CatalogGame exact;
            byte[] cover = null, icon = null, background = null;
            var omitted = new List<string>();
            using (var owned = sharedClient == null ? new IgdbReadOnly(clientId,clientSecret) : null)
            {
                var client = sharedClient ?? owned;
                exact = prepared ?? client.FetchById(catalogId,token);
                review.EnsurePrepared(gameId,exact);
                if (reusedProof && !review.MatchesProviderFacts(approvedIdentity,exact)) reusedProof=false;
                if (requireFreshStrict && !reusedProof)
                {
                    // The in-memory mark is only a UI hint. Re-run ALL bounded
                    // rival searches through the original strict resolver now.
                    // This is independent of saved scores and persisted confirmations.
                    if (approvedIdentity == null || approvedIdentity.Id != gameId)
                        throw new InvalidOperationException("Strict identity snapshot is missing.");
                    var identityJournal=persistence==null ? new EnrichmentJournal(dataPath) : persistence.Journal;
                    approvedIdentity.CheckReleaseOrigin(identityJournal.ImportedReleaseValues());
                    var variants=CatalogCore.QueryVariants(approvedIdentity.Name,approvedIdentity.Platform);
                    var matches=client.SearchVariants(variants.Select(x=>x.Text),token);
                    var resolved=CatalogSmartResolver.ResolveWithExactFallback(approvedIdentity,matches,client,token);
                    if (!CatalogCore.CanAutoPlan(resolved) || resolved.Game==null ||
                        resolved.Game.Id!=catalogId ||
                        (collectionId>0 && resolved.CollectionId!=collectionId) ||
                        (baseReleaseId>0 && resolved.BaseReleaseId!=baseReleaseId) ||
                        !String.Equals(resolved.Game.Name,catalogTitle,StringComparison.Ordinal) ||
                        CatalogSmartResolver.DecisionFacts(approvedIdentity,resolved.Game,resolved.CollectionId,resolved.BaseReleaseId)!=
                            CatalogSmartResolver.DecisionFacts(approvedIdentity,exact,resolved.CollectionId,resolved.BaseReleaseId))
                        throw new InvalidOperationException(
                            "Fresh strict matching no longer uniquely verifies this exact IGDB game and edition. Review identity manually.");
                    collectionId=resolved.CollectionId;
                    baseReleaseId=resolved.BaseReleaseId;
                }
                if (requireFreshStrict && !CatalogSmartResolver.LiveIdentityCompatible(approvedIdentity,exact,collectionId:collectionId,baseReleaseId:baseReleaseId))
                    throw new InvalidOperationException("Strict provider identity changed.");
                var exactIdentity = approvedIdentity;
                if (!WorkspaceIdentityRules.MatchesExact(exactIdentity,catalogId,catalogTitle,exact))
                    throw new InvalidOperationException(WorkspaceIdentityRules.ExactConflict(exactIdentity,catalogId,catalogTitle,exact));
                token.ThrowIfCancellationRequested();
                var mediaClock=System.Diagnostics.Stopwatch.StartNew();
                int missingArtwork=CatalogEnrichmentNeeds.Mask(false,MetadataPlan.Missing(approved.Cover),
                    MetadataPlan.Missing(approved.Background),MetadataPlan.Missing(approved.Icon),
                    false,false,false,false,false);
                var fields=new WorkspaceFieldPlan(exact,CatalogCore.TargetPlatforms(exactIdentity),
                    CatalogImportDraft.ProviderFields(missingArtwork,draft));
                if (fields.Has(CatalogMissingField.Cover))
                    cover = ImportFailurePolicy.OptionalArtwork("cover",ct=>client.DownloadCover(exact.CoverImageId,ct),token,omitted);
                if (fields.Has(CatalogMissingField.Icon))
                    icon = ImportFailurePolicy.OptionalArtwork("icon",ct=>client.DownloadIcon(exact.CoverImageId,ct),token,omitted);
                if (fields.Has(CatalogMissingField.Background))
                    background = ImportFailurePolicy.OptionalArtwork("background",ct=>client.DownloadBackground(exact.ScreenshotImageId,ct),token,omitted);
                client.MediaMilliseconds+=mediaClock.ElapsedMilliseconds;
            }
            token.ThrowIfCancellationRequested();
            var commitClock=System.Diagnostics.Stopwatch.StartNew();
            CatalogApplyResult outcome = null;
            // Do not open a second writer, create a new journal format, or allow
            // cancellation to interrupt an already-started Playnite transaction.
            dispatcher.Invoke(new Action(() => {
                token.ThrowIfCancellationRequested();
                var latest = api.Database.Games[gameId];
                var current = latest == null ? null : liveSnapshot(latest);
                review.EnsureOneCurrent(gameId,current,catalogId,catalogTitle,approvedTitle,draft);
                CheckIdentityDecision(dataPath,current,catalogId,catalogTitle,requireFreshStrict);
                if (requireFreshStrict && (approvedIdentity == null || current == null ||
                    current.Id != approvedIdentity.Id ||
                    !String.Equals(current.Name,approvedIdentity.Name,StringComparison.Ordinal) ||
                    !String.Equals(current.Platform,approvedIdentity.Platform,StringComparison.Ordinal) ||
                    current.MissingMask != approvedIdentity.MissingMask ||
                    current.MissingCount != approvedIdentity.MissingCount ||
                    current.LocalReleaseYear != approvedIdentity.LocalReleaseYear))
                    throw new InvalidOperationException("Strict-matched Playnite identity changed before commit.");
                var cache = persistence == null ? new CatalogScanCache(dataPath) : persistence.Cache;
                cache.Load();
                review.EnsureSaved(cache,current);
                if (reusedProof && !review.HasCurrentProof(current))
                    throw new InvalidOperationException("Resolver proof expired before commit.");
                if (new CatalogIgnored(dataPath).Load().Contains(gameId))
                    throw new InvalidOperationException("Game was ignored during import.");
                if (!approved.Matches(latest))
                    throw new ImportItemUnavailableException("Playnite metadata changed after final approval.");
                var journal = persistence == null ? new EnrichmentJournal(dataPath) : persistence.Journal;
                try
                {
                    outcome = WorkspaceImportCoordinator.ApplyOne(api,journal,review,liveSnapshot,
                        gameId,approved.Name,approved.Platform,approved.Description,approved.Cover,
                        approved.Icon,approved.Background,approved.Sorting,exact,cover,icon,background,
                        rename,approved.Extras,approvedTitle,draft,String.Join(", ",omitted));
                }
                catch (OperationCanceledException ex)
                {
                    // No cancellation is authorized inside the writer. A thrown
                    // cancellation here has an uncertain write outcome.
                    throw new ImportWriteOutcomeUnknownException("Writer interrupted; inspect recovery before another import.",ex);
                }
                catch (ImportItemUnavailableException) { throw; }
                catch (Exception ex)
                {
                    throw new ImportWriteOutcomeUnknownException("Writer failed; inspect History / Recovery before another import.",ex);
                }
            }));
            if (sharedClient!=null) sharedClient.CommitMilliseconds+=commitClock.ElapsedMilliseconds;
            if (outcome==null) throw new InvalidOperationException("Native importer returned no result.");
            outcome.OmittedArtwork=String.Join(", ",omitted);
            return outcome;
        }
    }
}
