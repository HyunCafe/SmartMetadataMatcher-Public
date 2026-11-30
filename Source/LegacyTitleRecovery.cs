using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Playnite.SDK;

namespace SmartMetadataMatcher
{
    internal static class LegacyTitleRecovery
    {
        private static Button Button(Panel p, string name, Action action)
        {
            var b = new Button { Content = name, Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 0, 8, 4), MinWidth = 95 };
            b.Click += (s, e) => action();
            p.Children.Add(b);
            return b;
        }

        private static TextBlock ThemeLine(string text, bool wrap)
        {
            var block = new TextBlock { Text = text, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };
            block.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            return block;
        }

        // Scrollable full preview: no hidden changes beyond the first 10 rows.
        private static bool ConfirmBatch(IPlayniteAPI api, Window owner, string title, string note,
            IList<string> descriptions, string verb)
        {
            bool accepted = false;
            var dialog = api.Dialogs.CreateWindow(new WindowCreationOptions { ShowMinimizeButton = false });
            dialog.Title = title;
            dialog.Width = 820;
            dialog.Height = 610;
            dialog.MinWidth = 500;
            dialog.MinHeight = 350;
            if (owner != null) dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var root = new DockPanel { Margin = new Thickness(12) };
            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
            var heading = ThemeLine(note, true);
            heading.Margin = new Thickness(0, 0, 0, 10);
            top.Children.Add(heading);
            var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);
            Button(footer, "Cancel", () => dialog.Close());
            var approve = Button(footer, verb, () => { accepted = true; dialog.Close(); });
            approve.IsEnabled = false;
            var backup = new CheckBox {
                Content="I verified a restorable backup of my Playnite library AND extension data.",
                Margin=new Thickness(0,0,8,0)
            };
            backup.SetResourceReference(Control.ForegroundProperty,"TextBrush");
            backup.Checked+=(s,e)=>approve.IsEnabled=true;
            backup.Unchecked+=(s,e)=>approve.IsEnabled=false;
            footer.Children.Insert(0,backup);
            var list = new ListBox { ItemsSource = descriptions, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            root.Children.Add(list);
            dialog.Content = root;
            dialog.ShowDialog();
            return accepted;
        }

        private static void EnsureLegacyUndoAllowed(string dataPath, IEnumerable<JournalEntry> entries)
        {
            var journal = new EnrichmentJournal(dataPath);
            var recovery = CatalogRecoveryConsistency.Inspect(journal.MediaStaging.AllStages(),journal.AllEntries());
            if (!recovery.AllowsWrites)
                throw new InvalidOperationException("Recovery is required before undo: " + recovery.Problems[0]);
            var gameIds = new HashSet<Guid>(entries.Select(x=>x.GameId));
            if (journal.Committed().Any(x=>x.ChangedName && gameIds.Contains(x.GameId)))
                throw new InvalidOperationException("Undo newer display-title changes for these games through History first.");
        }

        internal static void UndoLegacyTitleBatch(IPlayniteAPI api, Window owner, RenameJournal journal, string dataPath)
        {
            List<JournalEntry> latest;
            try
            {
                latest = journal.LatestPendingBatch();
                EnsureLegacyUndoAllowed(dataPath,latest);
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Cannot read the private undo journal; no changes attempted: " +
                    ex.Message, "Smart Metadata Matcher");
                return;
            }
            if (latest.Count == 0)
            {
                api.Dialogs.ShowMessage("No pending rename batch was found in the private journal.",
                    "Smart Metadata Matcher");
                return;
            }
            var valid = new List<JournalEntry>();
            var notApplied = new List<JournalEntry>();
            var unavailable = new List<string>();
            foreach (var entry in latest)
            {
                var game = api.Database.Games[entry.GameId];
                if (game != null && String.Equals(game.Name, entry.After, StringComparison.Ordinal))
                    valid.Add(entry);
                else if (game != null && String.Equals(game.Name, entry.Before, StringComparison.Ordinal))
                    notApplied.Add(entry); // interrupted write-ahead record; no DB change to reverse
                else unavailable.Add(entry.After);
            }
            if (valid.Count == 0 && notApplied.Count == 0)
            {
                api.Dialogs.ShowMessage("The latest journaled batch has no unchanged rename results to undo. " +
                    "If titles were edited afterward, no automatic overwrite is permitted.",
                    "Smart Metadata Matcher");
                return;
            }
            var plan = valid.Select(e => e.After + "  →  " + e.Before).ToList();
            plan.AddRange(notApplied.Select(e => e.Before + " (already original; clear journal marker only)"));
            if (!ConfirmBatch(api,owner,"Confirm undo of latest rename batch",
                "Restore " + valid.Count + " Playnite title(s) and clear " + notApplied.Count +
                " unapplied journal records? " + unavailable.Count +
                " unavailable/stale entries will remain untouched. Undo changes only names that still " +
                "exactly match this plugin's recorded result.", plan, "Restore titles")) return;
            int restored = 0;
            int skipped = unavailable.Count;
            string failure = null;
            try
            {
                var current = journal.LatestPendingBatch();
                EnsureLegacyUndoAllowed(dataPath,current);
                if (current.Count!=latest.Count || !current.Zip(latest,(x,y)=>x.BatchId==y.BatchId &&
                    x.GameId==y.GameId && x.Before==y.Before && x.After==y.After).All(x=>x))
                    throw new InvalidOperationException("The latest title batch changed. Reopen the review.");
                foreach (var entry in notApplied)
                {
                    var game = api.Database.Games[entry.GameId];
                    if (game != null && String.Equals(game.Name,entry.Before,StringComparison.Ordinal))
                        journal.MarkUndone(entry.BatchId,entry.GameId);
                    else skipped++;
                }
                foreach (var entry in valid)
                {
                    var game = api.Database.Games[entry.GameId];
                    if (game == null || !String.Equals(game.Name, entry.After, StringComparison.Ordinal))
                    {
                        skipped++;
                        continue;
                    }
                    game.Name = entry.Before;
                    api.Database.Games.Update(game);
                    journal.MarkUndone(entry.BatchId, entry.GameId);
                    restored++;
                }
            }
            catch (Exception ex) { failure = ex.Message; }
            var message = "Restored " + restored + " name(s). Skipped " + skipped +
                " changed/unavailable entries. Game files and metadata were untouched.";
            if (failure == null) api.Dialogs.ShowMessage(message, "Smart Metadata Matcher");
            else api.Dialogs.ShowErrorMessage(message + "\nUndo stopped: " + failure,
                "Smart Metadata Matcher");
        }

    }
}
