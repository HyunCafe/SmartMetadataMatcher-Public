using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Playnite.SDK;

namespace SmartMetadataMatcher
{
    // History dialogs are presentation. Writes and undo remain in the journal services.
    internal sealed partial class LibraryWorkspacePreview
    {
        private static string ChangedFields(EnrichmentEntry item)
        {
            var parts = new List<string>();
            if (item.ChangedName) parts.Add("Title");
            if (item.ChangedSorting) parts.Add("Sorting title");
            if (item.ChangedDescription) parts.Add("Description");
            if (item.ChangedCover) parts.Add("Cover");
            if (item.ChangedIcon) parts.Add("Icon");
            if (item.ChangedBackground) parts.Add("Background");
            if (item.ChangedRelease) parts.Add("Release date");
            if (item.ChangedGenres) parts.Add("Genres");
            if (item.ChangedDevelopers) parts.Add("Developers");
            if (item.ChangedPublishers) parts.Add("Publishers");
            if (item.ChangedSeries) parts.Add("Series");
            return parts.Count == 0 ? "Other changes" : String.Join(", ", parts);
        }
        private static Expander BackupHelp()
        {
            return new Expander {Header="How to back up in Playnite",Foreground=Text,IsExpanded=false,
                Margin=new Thickness(0,0,0,7),
                Content=Label("Cancel here. In Playnite, open the main menu and choose Library → Create backup. "+
                    "Include Library, Library files and Extensions data together. Playnite restarts to create the backup. "+
                    "Check the backup before returning.",12,Muted)};
        }

        private void ShowWorkspaceRecoveryStatus()
        {
            try
            {
                var status = WorkspaceHistoryUndo.InspectRecovery(dataPath);
                var message = "Metadata journal operations: " + status.JournalOperations +
                    "\nUnfinished metadata operations: " + status.PendingOperations +
                    "\nArtwork stages: " + status.MediaStages +
                    "\nUnfinished artwork stages: " + status.OpenStages +
                    "\n\n" + (status.AllowsWrites ?
                        "No unfinished operations were found. Undo still checks that " +
                        "the fields have not changed since the import." :
                        "Imports and undo are paused. An unfinished step can appear here before any import appears in History.\n"+
                        String.Join("\n", status.Problems)+
                        "\n\nClose Playnite and keep a copy of the library and extension data. Leave the recovery files in place. "+
                        "Check a matching backup of both in a separate profile before restoring. Older backups can discard later edits.");
                api.Dialogs.ShowMessage(message, "Recovery status — read-only");
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Could not check recovery records. " +
                    ex.Message + "\nNo records changed.", "Recovery status unavailable");
            }
        }

        private void UndoLatestFromHistory(Window historyDialog)
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying)
            {
                api.Dialogs.ShowMessage("Finish the active scan, field verification, or import before undo.",
                    "Undo unavailable"); return;
            }
            WorkspaceLatestUndoPreview latest;
            try { latest = WorkspaceHistoryUndo.PreviewLatest(dataPath); }
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage(ex.Message + "\nNo metadata changed.",
                    "Undo blocked"); return;
            }
            if (latest == null)
            {
                api.Dialogs.ShowMessage("No recorded import remains to undo.", "Nothing to undo"); return;
            }
            var confirm = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            confirm.Title = "Confirm undo of latest imported metadata";
            confirm.Width=680; confirm.Height=340;
            confirm.MinWidth=520; confirm.MinHeight=260;
            confirm.Owner=historyDialog;
            confirm.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            confirm.Background=Background;
            var body=new DockPanel {Margin=new Thickness(18)};
            var footer=new StackPanel();
            DockPanel.SetDock(footer,Dock.Bottom);
            body.Children.Add(footer);
            var detail=new StackPanel();
            detail.Children.Add(Label("Undo the latest import across all History?", 18, Text));
            detail.Children.Add(Label("Game: " + latest.AfterName + (latest.LegacyMetadata
                ? "\nLegacy metadata record: " + latest.Fields +
                    "\n\nRestore the recorded fields or reconcile the entry if those fields already have their original values."
                : (latest.BeforeName!=latest.AfterName ? "\nPrevious Playnite title: "+latest.BeforeName : "") +
                    "\n" + latest.Fields) +
                "\n\nNewer field edits are protected.", 12, Muted));
            var backup=new CheckBox {Content="I verified a restorable backup of my Playnite library AND extension data.",
                IsChecked=false,Foreground=Text,Margin=new Thickness(0,14,0,12)};
            footer.Children.Add(backup);
            var actions=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};
            var undo=ActionButton("Undo latest import", "\uE7A7", ()=>confirm.DialogResult=true,true);
            undo.IsEnabled=false;
            backup.Checked+=(s,e)=>undo.IsEnabled=true;
            backup.Unchecked+=(s,e)=>undo.IsEnabled=false;
            actions.Children.Add(ActionButton("Cancel — no changes", "\uE8BB", ()=>confirm.DialogResult=false));
            actions.Children.Add(undo);
            footer.Children.Add(actions);
            body.Children.Add(new ScrollViewer {Content=detail,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            confirm.Content=body;
            if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying)
            {
                api.Dialogs.ShowMessage("A new operation began. Undo was not started.","Undo unavailable");return;
            }
            reviewState.Import.Start();
            try
            {
                var result=WorkspaceHistoryUndo.UndoLatest(api,dataPath,latest.OperationId,latest.LegacyMetadata);
                historyDialog.Close();
                SafeReload();
                api.Dialogs.ShowMessage(result,"Undo completed");
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Undo stopped: " + ex.Message +
                    "\nInspect History and Recovery before retrying.","Undo failed safely");
            }
            finally { reviewState.Import.Complete(); UpdateScanControls(); }
        }

        // A selected history range is permission only for a contiguous newest-first
        // prefix. Display order, selection order and cached row status grant no authority.
        private void UndoSelectedFromHistory(Window historyDialog, DataGrid historyGrid)
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying)
            {
                api.Dialogs.ShowMessage("Finish the active scan, field verification, or import before undo.",
                    "Undo unavailable"); return;
            }
            var chosen = historyGrid.SelectedItems.OfType<WorkspaceHistoryPreviewRow>().ToList();
            if (chosen.Count == 0)
            {
                api.Dialogs.ShowMessage("Select the most recent applied operation, then optionally " +
                    "the next older applied operations with Ctrl-click or Shift-click.",
                    "Select operations to undo"); return;
            }
            if (chosen.Any(x => x.OperationId == Guid.Empty || x.Status != "Recorded applied"))
            {
                api.Dialogs.ShowMessage("Only currently applied operations can be selected. " +
                    "Previously undone and interrupted records cannot be restored again.",
                    "Undo selection blocked"); return;
            }
            List<WorkspaceLatestUndoPreview> approved;
            try
            {
                approved = WorkspaceHistoryUndo.PreviewSelected(dataPath,
                    chosen.Select(x => x.OperationId));
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage(ex.Message + "\nNo metadata changed.",
                    "Undo selection blocked"); return;
            }
            // One itemized approval covers exactly the journal operations shown.
            var confirm = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            confirm.Title = "Confirm undo of " + approved.Count + " recent metadata imports";
            confirm.Width = 740; confirm.Height = 560;
            confirm.MinWidth = 550; confirm.MinHeight = 350;
            confirm.Owner = historyDialog;
            confirm.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            confirm.Background = Background;
            var body = new DockPanel {Margin = new Thickness(18)};
            var heading = Label("Restore " + approved.Count + " most recent import(s)?", 18, Text);
            heading.FontWeight = FontWeights.SemiBold;
            heading.Margin = new Thickness(0,0,0,10);
            DockPanel.SetDock(heading, Dock.Top); body.Children.Add(heading);
            var explanation = Label("Newest first. A gap or changed journal blocks the entire request. " +
                "Each operation checks the live Playnite fields before undo; a conflict stops " +
                "the remaining operations. ROM files and executables are never changed.", 12, Muted);
            explanation.Margin = new Thickness(0,0,0,10);
            DockPanel.SetDock(explanation,Dock.Top); body.Children.Add(explanation);
            var footer = new StackPanel {Margin = new Thickness(0,12,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom); body.Children.Add(footer);
            var backup = new CheckBox {
                Content = "I verified a restorable backup of my Playnite library AND extension data.",
                IsChecked = false, Foreground = Text, Margin = new Thickness(0,0,0,12)};
            footer.Children.Add(backup);
            var actions = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right};
            var undoSelected = ActionButton("Undo " + approved.Count + " selected import(s)",
                "\uE7A7", () => confirm.DialogResult=true, true);
            undoSelected.IsEnabled = false;
            backup.Checked += (s,e) => undoSelected.IsEnabled=true;
            backup.Unchecked += (s,e) => undoSelected.IsEnabled=false;
            actions.Children.Add(ActionButton("Cancel — no changes", "\uE8BB",
                () => confirm.DialogResult=false));
            actions.Children.Add(undoSelected);
            footer.Children.Add(actions);
            var list = String.Join("\n\n", approved.Select((x,i) => (i+1) + ". " +
                x.AfterName + "\n   Previous: " + x.BeforeName + "\n   " + x.Fields));
            var details = new ScrollViewer {VerticalScrollBarVisibility = ScrollBarVisibility.Auto};
            details.Content = Label(list, 12, Text);
            body.Children.Add(details);
            confirm.Content=body;
            if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying)
            {
                api.Dialogs.ShowMessage("A new operation began. No undo was started.",
                    "Undo unavailable"); return;
            }
            // Freeze approved IDs before leaving the dialog. Revalidate the entire
            // prefix and both recovery ledgers after confirmation, on the UI thread.
            var ids = approved.Select(x => x.OperationId).ToList();
            reviewState.Import.Start();
            try
            {
                var result = WorkspaceHistoryUndo.UndoSelected(api,dataPath,ids);
                historyDialog.Close();
                SafeReload();
                api.Dialogs.ShowMessage(result, "Selected undo completed");
            }
            catch (Exception ex)
            {
                // Earlier operations may already have been undone. Always refresh
                // displayed state and report the exact committed prefix.
                historyDialog.Close();
                SafeReload();
                api.Dialogs.ShowErrorMessage("Selected undo stopped: " + ex.Message +
                    "\nInspect History and Recovery before retrying.", "Selected undo stopped safely");
            }
            finally { reviewState.Import.Complete(); UpdateScanControls(); }
        }

        // Ignore/restore is a private discovery preference, not a Playnite metadata update.
        // CatalogIgnored remains the single durable store; all file operations live in the service.

        private void CorrectSelectedHistoryTitles(Window historyDialog, DataGrid historyGrid)
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying) return;
            var ids = historyGrid.SelectedItems.OfType<WorkspaceHistoryPreviewRow>().Select(x=>x.OperationId).ToList();
            List<WorkspaceTitleCorrection> plan;
            try { plan = WorkspaceHistoryTitleCorrection.Preview(api,dataPath,ids); }
            catch (Exception ex) { api.Dialogs.ShowErrorMessage(ex.Message,"Title correction unavailable"); return; }
            if (plan.Count==0)
            {
                api.Dialogs.ShowMessage("The selected games already have their catalog display titles.","Title correction");
                return;
            }

            var confirm = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            confirm.Title = "Confirm Playnite display-title corrections";
            confirm.Owner = historyDialog;
            confirm.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            confirm.Width = 720; confirm.Height = 490; confirm.MinWidth = 520; confirm.MinHeight = 330;
            confirm.Background = Background;
            var body = new DockPanel {Margin=new Thickness(18)};
            var explanation = Label("Review the display-title corrections below. The approval covers only " +
                "the listed games and title fields. Each correction is journaled for undo.",13,Text);
            DockPanel.SetDock(explanation,Dock.Top); body.Children.Add(explanation);
            var footer = new StackPanel {Margin=new Thickness(0,12,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom); body.Children.Add(footer);
            var backup = new CheckBox {
                Content="I verified a restorable backup of my Playnite library AND extension data.",
                IsChecked=false,Foreground=Text,Margin=new Thickness(0,0,0,12)
            };
            footer.Children.Add(backup);
            var actions = new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};
            footer.Children.Add(actions);
            actions.Children.Add(ActionButton("Cancel", "\uE8BB", ()=>confirm.DialogResult=false));
            var apply = ActionButton("Apply title corrections", "\uE8FB", ()=>confirm.DialogResult=true,true);
            apply.IsEnabled=false;
            backup.Checked+=(s,e)=>apply.IsEnabled=true;
            backup.Unchecked+=(s,e)=>apply.IsEnabled=false;
            actions.Children.Add(apply);
            var details = String.Join("\n\n",plan.Select(x=>x.BeforeName+" → "+x.AfterName+" ("+x.Platform+")"+
                (x.BeforeSorting==x.AfterSorting ? "" : "\nSorting title: "+x.BeforeSorting+" → "+x.AfterSorting)));
            body.Children.Add(new ScrollViewer {
                Content=Label(details,13,Text),VerticalScrollBarVisibility=ScrollBarVisibility.Auto
            });
            confirm.Content=body;
            if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying) return;

            reviewState.Import.Start();
            try
            {
                var completed = WorkspaceHistoryTitleCorrection.Apply(api,dataPath,ids,plan);
                api.Dialogs.ShowMessage("Corrected "+completed+" Playnite display title(s).","Title corrections completed");
            }
            catch (Exception ex) { api.Dialogs.ShowErrorMessage(ex.Message,"Title corrections stopped safely"); }
            finally
            {
                reviewState.Import.Complete();
                historyDialog.Close();
                SafeReload();
            }
        }

        // Presentation-only history visibility uses the existing atomic
        // preference store. Never delete, reorder or edit write-ahead journal entries.
        private void ChangeHistoryVisibility(DataGrid historyGrid, bool hide, Action refresh)
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying) return;
            var selected = historyGrid.SelectedItems.OfType<WorkspaceHistoryPreviewRow>()
                .Where(x=>x!=null && x.OperationId!=Guid.Empty).ToList();
            if (selected.Count==0 || selected.Any(x=>x.Hidden==hide))
            {
                api.Dialogs.ShowMessage(hide ?
                    "Select visible operations to hide from this view." :
                    "Select hidden operations (enable Include hidden) to restore.",
                    "Select history operations"); return;
            }
            var ids=selected.Select(x=>x.OperationId).Distinct().ToList();
            if (ids.Count != selected.Count)
            {api.Dialogs.ShowMessage("Duplicate history operations in selection. Reload history.",
                "History state changed");return;}
            if (hide && api.Dialogs.ShowMessage("Hide " + ids.Count +
                " operation(s) from the normal History view?\n\n" +
                "This does not delete journal entries or change metadata. " +
                "Hidden operations remain in the undo stack and can be restored here.",
                "Hide history entries",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
            try
            {
                // Shared service verifies fresh journal identity, stale preferences,
                // atomic persistence and durable re-read. UI never writes files.
                WorkspaceHistoryVisibility.Set(dataPath,ids,hide);
                refresh();
            }
            catch(Exception ex)
            {
                api.Dialogs.ShowErrorMessage("History visibility could not be updated: "+ex.Message+
                    "\nNo import or undo was initiated.","History visibility");
            }
        }

        private void ShowHistoryPreview()
        {
            if (BusyForNavigation()) return;
            try
            {
                var journal = new EnrichmentJournal(dataPath);
                // Hidden operation preferences are independent of the journal.
                // remain in the immutable undo history and newest-first stack.
                var hiddenStore = new HistoryVisibilityStore(dataPath);
                var hiddenIds = hiddenStore.Load();
                var history = journal.AllEntries().Select(x => new WorkspaceHistoryPreviewRow {
                    Game = !String.IsNullOrWhiteSpace(x.AfterName) ? x.AfterName : x.BeforeName,
                    OperationId = x.OperationId,
                    Hidden = hiddenIds.Contains(x.OperationId),
                    Status = x.Undone ? "Undone" : x.Committed ? "Recorded applied" : "Pending / interrupted",
                    Fields = ChangedFields(x),
                    When = x.CommittedUtc.Year > 2000 ? x.CommittedUtc.ToLocalTime().ToString("g") : "Unknown"
                }).ToList();
                string legacyError = null;
                try
                {
                    history.AddRange(new MetadataJournal(dataPath).AllEntries().Select(x => new WorkspaceHistoryPreviewRow {
                        Game=x.GameName, OperationId=x.OperationId, When="Unknown (legacy)",
                        Hidden=hiddenIds.Contains(x.OperationId),
                        Status=x.Undone ? "Undone" : "Legacy import",
                        Fields=WorkspaceHistoryUndo.LegacyFields(x)
                    }));
                }
                catch (Exception ex) { legacyError = "Legacy metadata history could not be loaded: " + ex.Message; }
                var dialog = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton = false});
                dialog.Title = "Update history & safe undo";
                FitWindow(dialog,1020,660,570,400);
                dialog.Owner = window; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                dialog.Background = Background;
                var root = new DockPanel {Margin = new Thickness(15)};
                var title = Label(history.Count + " recorded operations · journal history", 19, Text);
                title.FontWeight = FontWeights.SemiBold; title.Margin = new Thickness(0, 0, 0, 8);
                DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
                var help = Label((recoveryBlocked ? "Imports and undo are paused. Open Recovery status for the next step." :
                    history.Count==0 ? "Imports will appear here. Use Recovery status to check for interrupted work." :
                    "Undo latest restores the most recent import across all History. To undo several, select consecutive imports starting with the newest. Later edits are protected.") +
                    (history.Any(x=>x.Status=="Legacy import") ? " Legacy metadata is available through Undo latest after newer imports are undone." : "") +
                    (legacyError == null ? "" : "\n" + legacyError), 12, recoveryBlocked ? Warning : Muted);
                help.Margin = new Thickness(0, 0, 0, 12);
                DockPanel.SetDock(help, Dock.Top); root.Children.Add(help);
                var bottom = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 12, 0, 0)};
                DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
                bottom.Children.Add(ActionButton("Recovery status", "\uE721", ShowWorkspaceRecoveryStatus,recoveryBlocked));
                var undoLatest=ActionButton("Undo latest import...", "\uE7A7", () => UndoLatestFromHistory(dialog), !recoveryBlocked);
                undoLatest.IsEnabled=!recoveryBlocked && history.Any(x=>x.Status=="Recorded applied" || x.Status=="Legacy import");
                bottom.Children.Add(undoLatest);
                bottom.Children.Add(ActionButton("Close history", "\uE8BB", () => dialog.Close()));
                // Search/status/hide are presentation only. Filtering never changes
                // journal order or changes which operation is legally undoable.
                var filters = new WrapPanel {Margin = new Thickness(0,0,0,10)};
                DockPanel.SetDock(filters,Dock.Top); root.Children.Add(filters);
                filters.Children.Add(Label("Show",12,Muted));
                var historyState = new ComboBox {Width=112,Height=34,Margin=new Thickness(8,0,12,0)};
                foreach(var value in new [] {HistoryViewFilter.All,HistoryViewFilter.Applied,HistoryViewFilter.Undone})
                    historyState.Items.Add(value);
                historyState.SelectedIndex=0; filters.Children.Add(historyState);
                var historySearch = new TextBox {Width=200,Height=34,
                    Margin=new Thickness(0,0,12,0),ToolTip="Search game names, dates and changed fields"};
                filters.Children.Add(historySearch);
                var includeHidden = new CheckBox {Content="Include hidden",Foreground=Text,
                    VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
                filters.Children.Add(includeHidden);
                var grid = new DataGrid {AutoGenerateColumns = false, IsReadOnly = true,
                    SelectionMode = DataGridSelectionMode.Extended, HeadersVisibility = DataGridHeadersVisibility.Column,
                    Background = Panel, Foreground = Text, RowBackground = Panel,
                    AlternatingRowBackground = AlternateRow, AlternationCount = 2,
                    ColumnHeaderHeight = 34, RowHeight = 31, GridLinesVisibility = DataGridGridLinesVisibility.None};
                grid.RowStyle = SelectableRows();
                grid.ColumnHeaderStyle = ReadableHeaders();
                grid.RowHeight = Double.NaN;
                grid.MinRowHeight = 32;
                AddColumn(grid, "Recorded", "When", 100,true);
                AddColumn(grid, "Game", "Game", 145,true);
                AddColumn(grid, "State", "Status", 92,true);
                AddColumn(grid, "Fields", "Fields", 130,true);
                AddColumn(grid, "Visibility", "VisibilityLabel", 76,true);
                var visibilityColumn = grid.Columns[4];
                System.Windows.Automation.AutomationProperties.SetName(historySearch,"Search history");
                System.Windows.Automation.AutomationProperties.SetName(historyState,"Filter history by state");
                // Rebuild only the view. The journal remains complete, including
                // hidden or filtered operations used by the undo safety policy.
                Action refreshHistoryView = () => {
                    var visibility = hiddenStore.Load();
                    foreach(var row in history) row.Hidden=visibility.Contains(row.OperationId);
                    string state = historyState.SelectedItem as string ?? HistoryViewFilter.All;
                    var visible = history.Where(x => (includeHidden.IsChecked==true || !x.Hidden) &&
                        HistoryViewFilter.Includes(x.Status=="Recorded applied" || x.Status=="Legacy import" ?
                            HistoryViewFilter.Applied : x.Status=="Undone" ?
                            HistoryViewFilter.Undone : "Pending",x.Game,x.Fields,x.When,
                            state,historySearch.Text)).ToList();
                    grid.ItemsSource = visible;
                    visibilityColumn.Visibility = includeHidden.IsChecked==true ? Visibility.Visible : Visibility.Collapsed;
                    title.Text=visible.Count+" of "+history.Count+" recorded operations";
                };
                historyState.SelectionChanged += (sender,args) => refreshHistoryView();
                historySearch.TextChanged += (sender,args) => refreshHistoryView();
                includeHidden.Checked += (sender,args) => refreshHistoryView();
                includeHidden.Unchecked += (sender,args) => refreshHistoryView();
                Button visibilityButton = null;
                visibilityButton = ActionButton("More history actions", "\uE8D4", () => {
                    var menu = new ContextMenu {PlacementTarget = visibilityButton,
                        Placement = PlacementMode.Bottom};
                    var hide = new MenuItem {Header = "Hide selected from this view..."};
                    hide.Click += (sender,args) => ChangeHistoryVisibility(grid,true,refreshHistoryView);
                    menu.Items.Add(hide);
                    var restore = new MenuItem {Header = "Restore selected hidden operations..."};
                    restore.Click += (sender,args) => ChangeHistoryVisibility(grid,false,refreshHistoryView);
                    menu.Items.Add(restore);
                    var correct = new MenuItem {Header="Correct selected titles..."};
                    correct.Click += (sender,args) => CorrectSelectedHistoryTitles(dialog,grid);
                    menu.Items.Add(correct);
                    if (File.Exists(Path.Combine(dataPath,"rename-journal-v1.log")))
                    {
                        var legacyTitles = new MenuItem {Header="Undo legacy title cleanup batch..."};
                        legacyTitles.Click += (sender,args) => {
                            if (BusyForNavigation()) return;
                            dialog.Close();
                            reviewState.Import.Start();
                            try {LegacyTitleRecovery.UndoLegacyTitleBatch(api,window,new RenameJournal(dataPath),dataPath);}
                            finally {reviewState.Import.Complete(); SafeReload();}
                        };
                        menu.Items.Add(legacyTitles);
                    }
                    menu.IsOpen = true;
                });
                visibilityButton.ToolTip = "Manage history visibility or explicitly approve title corrections and legacy undo. Journal records are retained.";
                filters.Children.Add(visibilityButton);
                var selectedUndo=ActionButton("Undo selected recent...", "\uE7A7",()=>UndoSelectedFromHistory(dialog,grid));
                selectedUndo.IsEnabled=false;
                grid.SelectionChanged+=(sender,args)=>selectedUndo.IsEnabled=!recoveryBlocked && grid.SelectedItems.Count>0;
                bottom.Children.Insert(2,selectedUndo);
                refreshHistoryView();
                root.Children.Add(grid);
                dialog.Content = root; dialog.ShowDialog();
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage("Could not read update history safely: " + ex.Message +
                    "\nNo records were changed. Inspect recovery status next.", "History could not be loaded");
                ShowWorkspaceRecoveryStatus();
            }
        }
        // This is guidance only. It never certifies the IGDB identity, infers that
        // a field exists remotely, or approves a Playnite write.
    }

    internal sealed class WorkspaceHistoryPreviewRow
    {
        public Guid OperationId {get; set;}
        public bool Hidden {get; set;}
        public string VisibilityLabel {get {return Hidden ? "Hidden" : "Shown";}}
        public string When {get; set;}
        public string Game {get; set;}
        public string Status {get; set;}
        public string Fields {get; set;}
    }
}
