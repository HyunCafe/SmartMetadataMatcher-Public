using System;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    // Undo support for description and cover journals written by older previews.
    internal static class CatalogMetadataWriter
    {
        internal static string UndoLast(IPlayniteAPI api, MetadataJournal journal)
        {
            var entry = journal.LatestPending();
            if (entry == null) return "No metadata changes to undo.";
            var game = api.Database.Games[entry.GameId];
            if (game == null) throw new InvalidOperationException("Original game no longer exists. Restore the library backup if necessary.");
            bool before = MetadataPlan.IsBefore(entry, game.Description, game.CoverImage);
            if (!before && !MetadataPlan.CanUndo(entry, game.Description, game.CoverImage))
                throw new InvalidOperationException("A changed field was edited after import. Refusing to overwrite newer customizations.");
            if (!before)
            {
                if (entry.ChangedDescription) game.Description = entry.BeforeDescription;
                if (entry.ChangedCover) game.CoverImage = entry.BeforeCover;
                api.Database.Games.Update(game);
            }
            journal.MarkUndone(entry.OperationId);
            // The image was imported by this operation, and only the original
            // reference is restored. Never delete any pre-existing user artwork.
            if (entry.ChangedCover && !String.IsNullOrWhiteSpace(entry.AfterCover) &&
                !String.Equals(entry.AfterCover,entry.BeforeCover,StringComparison.Ordinal) &&
                !CatalogEnrichmentWriter.MediaIsReferenced(api,entry.AfterCover))
            {
                try { api.Database.RemoveFile(entry.AfterCover); }
                catch (Exception ex) { return "Metadata restored, but unused image cleanup failed: " + ex.Message; }
            }
            return before ? "No database update was found; the interrupted operation was cleared." :
                "Restored the previous description and cover for " + game.Name + ".";
        }
    }
}
