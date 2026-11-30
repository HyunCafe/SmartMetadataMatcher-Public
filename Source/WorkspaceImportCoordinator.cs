using System;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    // Commit boundary for reviewed workspace imports.
    // Call only on the Playnite UI dispatcher. The existing writer remains the
    // single owner of staging, metadata writes, durable journals, and undo.
    internal static class WorkspaceImportCoordinator
    {
        internal static CatalogApplyResult ApplyOne(IPlayniteAPI api, EnrichmentJournal journal,
            WorkspaceReviewContract reviewed, Func<Game, CatalogInput> liveSnapshot,
            Guid gameId, string expectedName, string expectedPlatform,
            string expectedDescription, string expectedCover, string expectedIcon,
            string expectedBackground, string expectedSorting, CatalogGame catalog,
            byte[] cover, byte[] icon, byte[] background, bool rename,
            GameExtrasSnapshot expectedExtras, string approvedDisplayTitle,
            CatalogImportDraft draft = null, string omittedArtwork = null)
        {
            if (api == null) throw new ArgumentNullException("api");
            if (journal == null) throw new ArgumentNullException("journal");
            if (reviewed == null) throw new ArgumentNullException("reviewed");
            if (liveSnapshot == null)
                throw new InvalidOperationException("Live Playnite snapshot provider required for reviewed import.");
            // Recheck just this game. Earlier commits in a batch must not
            // invalidate the remaining games' reviewed snapshots.
            var liveGame = api.Database.Games[gameId];
            reviewed.EnsureOneCurrent(gameId,
                liveGame == null ? null : liveSnapshot(liveGame),
                catalog == null ? 0 : catalog.Id,
                catalog == null ? null : catalog.Name,
                approvedDisplayTitle, draft);
            // The original writer again checks the game, provider platform,
            // expected fields and recovery ledger before changing anything.
            return CatalogEnrichmentWriter.ApplyOne(api, journal, gameId,
                expectedName, expectedPlatform, expectedDescription, expectedCover,
                expectedIcon, expectedBackground, expectedSorting, catalog,
                cover, icon, background, rename, expectedExtras,
                approvedDisplayTitle, draft, omittedArtwork);
        }
    }
}
