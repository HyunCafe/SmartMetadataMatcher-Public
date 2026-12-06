using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    internal sealed partial class LibraryWorkspacePreview
    {
        // Secondary tools are available only on demand. Close the hub before
        // opening a child dialog or starting maintenance on the workspace.
        private void ShowWorkspaceSettings()
        {
            if (BusyForNavigation()) return;
            var dialog = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            dialog.Title = "Settings";
            FitWindow(dialog,560,460,420,320);
            dialog.Owner=window; dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            dialog.Background=Background;
            var root=new DockPanel {Margin=new Thickness(18)};
            var close=ActionButton("Close", "\uE8BB", ()=>dialog.Close());
            DockPanel.SetDock(close,Dock.Bottom);root.Children.Add(close);
            var form=new StackPanel();
            root.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Action selected=null;
            Action<Action> open=action=>{selected=action;dialog.DialogResult=true;};
            form.Children.Add(Label("Connection",16,Text));
            form.Children.Add(ActionButton("IGDB connection...", "\uE713", ()=>open(ShowIgdbSettings)));
            form.Children.Add(Label("Maintenance",16,Text));
            form.Children.Add(ActionButton("Reset match cache (archive first)...", "\uE777", ()=>open(StartFullRescan)));
            form.Children.Add(ActionButton("Reload library (F5)", "\uE72C", ()=>open(SafeReload)));
            form.Children.Add(Label("Diagnostics and help",16,Text));
            form.Children.Add(ActionButton("Export library diagnostics (CSV, read-only)...", "\uE8B7", ()=>open(ExportWorkspaceDiagnostics)));
            form.Children.Add(ActionButton("Keyboard shortcuts...", "\uE897", ()=>open(ShowWorkspaceShortcuts)));
            dialog.Content=root;
            if (dialog.ShowDialog()==true && selected!=null && !BusyForNavigation()) selected();
        }
        private void ExportWorkspaceDiagnostics()
        {
            if (BusyForNavigation()) return;
            try {DiagnosticExport.Run(api);}
            catch(Exception ex) {api.Dialogs.ShowErrorMessage("CSV export failed: "+ex.Message,"Diagnostic export");}
        }
        private void ShowWorkspaceShortcuts()
        {
            api.Dialogs.ShowMessage(
                "Ctrl+F: search the library or review list\nF5: reload from the library page\nCtrl/Shift-click or Ctrl+A: select games\nCtrl+M: save selection across filters\n" +
                "Ctrl+Enter or double-click a game: review or resolve its match\n" +
                "Esc: clear focused search\nCtrl/Shift-click: select History operations\n" +
                "Scan selected processes only highlighted eligible games. Scan all shown uses the current filter. Scan & apply requires authorization; " +
                "Review first requires separate approval.","Workspace shortcuts");
        }

        private void ShowIgdbSettings()
        {
            if (scanning) return;
            CatalogCredentialData stored;
            try {stored = new CatalogCredentialStore(dataPath).Load();}
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Stored credentials could not be read: " + ex.Message,
                    "IGDB settings unavailable");
                return;
            }
            var dialog = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton = false});
            dialog.Title = "IGDB / Twitch settings — Design C";
            dialog.Width = 650; dialog.Height = 435;
            dialog.MinWidth = 490; dialog.MinHeight = 380;
            dialog.Owner = window; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.Background = Background;
            var root = new DockPanel {Margin = new Thickness(18)};
            var form = new StackPanel(); root.Children.Add(form);
            form.Children.Add(Label("Use a Twitch Developer application's Client ID and Client Secret " +
                "for IGDB access. Stored values are encrypted for your Windows account.", 13, Muted));
            var idCaption = Label("Twitch Developer Client ID", 12, Text);
            idCaption.Margin = new Thickness(0, 14, 0, 5); form.Children.Add(idCaption);
            var clientId = new TextBox {Text = stored.ClientId ?? "", Height = ToolbarHeight,
                Background = Panel, Foreground = Text, BorderBrush = Stroke, FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center};
            form.Children.Add(clientId);
            System.Windows.Automation.AutomationProperties.SetName(clientId,"Twitch Client ID");
            var secretCaption = Label("Client Secret", 12, Text);
            secretCaption.Margin = new Thickness(0, 13, 0, 5); form.Children.Add(secretCaption);
            var clientSecret = new PasswordBox {Password = stored.ClientSecret ?? "", Height = ToolbarHeight,
                Background = Panel, Foreground = Text, BorderBrush = Stroke, FontSize = 13};
            form.Children.Add(clientSecret);
            System.Windows.Automation.AutomationProperties.SetName(clientSecret,"Twitch Client Secret");
            var testState = Label("Not tested in this session.", 12, Muted);
            testState.Margin = new Thickness(0, 13, 0, 0); form.Children.Add(testState);
            var footer = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 15, 0, 0)};
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Insert(0, footer);
            var testToken = new CancellationTokenSource();
            dialog.Closed += (sender, args) => testToken.Cancel();
            Button test = null, save = null;
            bool testPassed = false;
            clientId.TextChanged += (sender, args) => {testPassed = false; testState.Text = "Not tested with these credentials.";};
            clientSecret.PasswordChanged += (sender, args) => {testPassed = false; testState.Text = "Not tested with these credentials.";};
            test = ActionButton("Test connection", "\uE774", () => {
                if (String.IsNullOrWhiteSpace(clientId.Text) || String.IsNullOrWhiteSpace(clientSecret.Password))
                {testState.Text = "Enter both credentials first.";return;}
                var id = clientId.Text; var secret = clientSecret.Password;
                testPassed = false;
                clientId.IsEnabled = false; clientSecret.IsEnabled = false;
                test.IsEnabled = false; save.IsEnabled = false;
                testState.Text = "Checking Twitch authentication and IGDB read access...";
                Task.Run(() => {
                    IgdbConnectionResult result = null;
                    try {result = WorkspaceCatalogLookup.TestConnection(id, secret, testToken.Token);}
                    catch (OperationCanceledException) { }
                    catch (Exception) {result = IgdbConnectionResult.BadResponse();}
                    dialog.Dispatcher.BeginInvoke(new Action(() => {
                        if (!dialog.IsVisible) return;
                        testPassed = result != null && result.Connected;
                        testState.Text = result == null ? "Connection test canceled." : result.Message;
                        testState.Foreground = testPassed ? Good : Warning;
                        clientId.IsEnabled = true; clientSecret.IsEnabled = true;
                        test.IsEnabled = true; save.IsEnabled = true;
                    }));
                });
            });
            footer.Children.Add(test);
            save = ActionButton("Save credentials", "\uE74E", () => {
                if (String.IsNullOrWhiteSpace(clientId.Text) || String.IsNullOrWhiteSpace(clientSecret.Password))
                {testState.Text = "Both credentials are required.";return;}
                try
                {
                    new CatalogCredentialStore(dataPath).Save(clientId.Text, clientSecret.Password);
                    scanStatus.Text = testPassed ? "IGDB settings saved; connection verified." :
                        "IGDB settings saved securely (not tested).";
                    dialog.DialogResult = true;
                }
                catch (Exception ex)
                {api.Dialogs.ShowErrorMessage("Could not save encrypted settings: " + ex.Message,
                    "IGDB settings");}
            }, true);
            footer.Children.Add(save);
            footer.Children.Add(ActionButton("Cancel", "\uE8BB", () => dialog.DialogResult = false));
            dialog.Content = root;
            if (dialog.ShowDialog()==true) SafeReload();
        }

        private List<Guid> ScopedIds(IEnumerable<LibraryWorkspaceItem> eligible, WorkspaceScanScope requestedScope)
        {
            var shown=table==null ? Enumerable.Empty<Guid>() : table.Items.Cast<object>()
                .OfType<LibraryWorkspaceItem>().Select(x=>x.GameId);
            return WorkspaceScanSelection.ForScope(eligible.Select(x=>x.GameId),requestedScope,shown,markedIds,
                Highlighted().Select(x=>x.GameId));
        }
        private static string ScanScopeName(WorkspaceScanScope requestedScope)
        {
            switch(requestedScope)
            {
                case WorkspaceScanScope.EntireLibrary: return "entire eligible library, regardless of filters";
                case WorkspaceScanScope.MarkedGames: return "saved selection only, including games outside this view";
                case WorkspaceScanScope.SelectedGames: return "selected games only";
                default: return "current filtered view only";
            }
        }
        private List<Guid> PendingScope(WorkspaceScanScope requestedScope)
        {
            return ScopedIds(items.Where(x=>x.Group==WorkspaceTaskGroup.CheckNeeded || (x.CanAutoScan && x.CanReplanChoice))
                .OrderBy(x=>CatalogEnrichmentNeeds.Priority(x.MissingMask))
                .ThenBy(x=>x.Title,StringComparer.OrdinalIgnoreCase),requestedScope);
        }
        private bool ReviewBeforeApplying {get {return reviewBeforeApplying!=null && reviewBeforeApplying.IsChecked==true;}}

        private List<Guid> ReviewScope(WorkspaceScanScope requestedScope)
        {
            return ScopedIds(items.Where(x=>x.CanAutoScan && x.MissingMask!=0),requestedScope);
        }

        private int ScanCount(WorkspaceScanScope requestedScope)
        {
            return ReviewBeforeApplying ? ReviewScope(requestedScope).Count : AutomaticScope(requestedScope).Count;
        }
        private string ScanActionLabel(WorkspaceScanScope requestedScope, int count)
        {
            string target = requestedScope==WorkspaceScanScope.SelectedGames ? "selected" :
                requestedScope==WorkspaceScanScope.MarkedGames ? "saved selection" : "all shown";
            return (ReviewBeforeApplying ? "Review " : "Scan & apply ")+target+" ("+count+")";
        }

        private readonly Dictionary<Guid,List<CatalogGame>> reviewDiscoveryLeads=new Dictionary<Guid,List<CatalogGame>>();

        private void StartSelectedWorkflow(WorkspaceScanScope requestedScope)
        {
            if (BusyForNavigation() || ShowingScanResults) return;
            if (!ReviewBeforeApplying) {StartAutomaticScan(null,requestedScope);return;}
            reviewDiscoveryLeads.Clear();
            var selected=ReviewScope(requestedScope);
            if (selected.Count==0 || selected.Count>WorkspaceReviewHandoff.MaximumSelectedGames) return;
            var handoff=new WorkspaceReviewHandoff(selected);
            var selectedIds=new HashSet<Guid>(selected);
            var pending=PendingScope(requestedScope).Where(selectedIds.Contains).ToList();
            if (pending.Count==0) {OpenScopedReview(handoff);return;}
            StartDirectScan(pending, ()=>OpenScopedReview(handoff),requestedScope);
        }

        // Never extend the captured IDs, even if a filter or mark changes on reload.
        private void OpenScopedReview(WorkspaceReviewHandoff handoff)
        {
            if (BusyForNavigation() || window==null || !window.IsVisible) return;
            OpenWorkspaceReview(handoff,reviewDiscoveryLeads,Guid.Empty);
        }

        private void UpdateScanControls()
        {
            if (automaticScanButton == null) return;
            int selectedCount=ScanCount(WorkspaceScanScope.SelectedGames);
            int visibleCount=ScanCount(WorkspaceScanScope.CurrentView);
            int savedCount=ScanCount(WorkspaceScanScope.MarkedGames);
            bool idle=!BusyForNavigation() && !ShowingScanResults;
            if (scanFooter!=null) scanFooter.Visibility=ShowingScanResults && !scanning ?
                Visibility.Collapsed : Visibility.Visible;
            if (markControls!=null)
            {
                markControls.Visibility=ShowingScanResults ? Visibility.Collapsed : Visibility.Visible;
                markControls.IsEnabled=idle;
            }
            int limit=WorkspaceReviewHandoff.MaximumSelectedGames;
            bool selectedReady=idle && selectedCount>0 && selectedCount<=limit;
            bool visibleReady=idle && visibleCount>0 && visibleCount<=limit;
            SetReviewAction(automaticScanButton,"\uE8FB",ScanActionLabel(WorkspaceScanScope.SelectedGames,selectedCount),selectedReady,selectedReady);
            SetReviewAction(visibleScanButton,"\uE721",ScanActionLabel(WorkspaceScanScope.CurrentView,visibleCount),visibleReady,!selectedReady);
            SetReviewAction(markedScanButton,"\uE721",ScanActionLabel(WorkspaceScanScope.MarkedGames,savedCount),idle && savedCount>0 && savedCount<=limit,false);
            markedScanButton.Visibility=markedIds.Count>0 ? Visibility.Visible : Visibility.Collapsed;
            automaticScanButton.ToolTip="Process only the highlighted eligible games. Never expands to all shown.";
            visibleScanButton.ToolTip="Process all eligible games in this filtered view, regardless of highlighting.";
            markedScanButton.ToolTip="Process only the saved selection, including games outside this view.";
            if (reviewBeforeApplying!=null) reviewBeforeApplying.IsEnabled=idle;
            if (automaticResultButton!=null)
            {
                automaticResultButton.Visibility=lastAutomaticResult==null ? Visibility.Collapsed : Visibility.Visible;
                automaticResultButton.IsEnabled=idle;
            }
            if (scopeSummary!=null) scopeSummary.Text=ShowingScanResults ? "Retrying the selected game." :
                (ReviewBeforeApplying ? "Review first: no metadata changes until you approve." : "Scan & apply: fills missing fields after authorization.")+
                " Ctrl/Shift-click to select games."+
                (selectedCount>limit || visibleCount>limit || savedCount>limit ? " Select or filter to 1,000 eligible games or fewer." : "")+
                (selectedCount==0 && visibleCount==0 && savedCount==0 ? " No eligible games here." : "");
            if (cancelScanButton != null)
                cancelScanButton.Visibility = scanning ? Visibility.Visible : Visibility.Collapsed;
            if (settingsButton != null) settingsButton.IsEnabled = !BusyForNavigation();
            if (table != null) {UpdateSelectionSummary(); UpdateInspector();}
        }

        // A fresh bounded resolver run is the ONLY way to obtain native strict
        // evidence. Reusing a saved Strong score is never sufficient. This is
        // read-only and does not confirm an identity or approve metadata writes.
        private void VerifyFreshStrictEvidence(List<LibraryWorkspaceItem> selected, Action<string> continueReview)
        {
            if (selected.Count==0)
            {
                scanStatus.Text="No saved identities need verification.";
                return;
            }
            if (selected.Count>WorkspaceReviewHandoff.MaximumSelectedGames)
            {
                scanStatus.Text="Too many games for one bounded review.";
                return;
            }
            CatalogCredentialData credentials;
            try {credentials=new CatalogCredentialStore(dataPath).Load();}
            catch(Exception ex)
            {
                api.Dialogs.ShowErrorMessage(ex.Message,"IGDB settings unavailable");return;
            }
            if (String.IsNullOrWhiteSpace(credentials.ClientId) ||
                String.IsNullOrWhiteSpace(credentials.ClientSecret))
            {ShowIgdbSettings();return;}
            var requests=new List<Tuple<CatalogInput,long,string,string>>();
            try
            {
                var cache=new CatalogScanCache(dataPath);
                cache.Load();
                foreach(var row in selected)
                {
                    Game game=api.Database.Games[row.GameId];
                    if (game==null) throw new InvalidOperationException("A selected game disappeared.");
                    var live=ScanInput(game);
                    if (!String.Equals(row.Title,live.Name,StringComparison.Ordinal) ||
                        !String.Equals(row.Platform,live.Platform,StringComparison.Ordinal) ||
                        row.MissingMask!=live.MissingMask)
                        throw new InvalidOperationException("A selected game changed; reload first.");
                    long id;
                    if (!Int64.TryParse(row.CachedCatalogId,out id) || id<=0 ||
                        String.IsNullOrWhiteSpace(row.CachedCatalogName))
                        throw new InvalidOperationException("A selected game has no exact IGDB identity.");
                    CatalogScanRecord saved;
                    if (!cache.TryGet(live,DateTime.UtcNow,out saved) ||
                        !WorkspaceIdentityRules.SameSaved(saved,row.CachedCatalogId,row.CachedCatalogName,live) ||
                        !String.Equals(saved.ScannedUtc,row.CachedScannedUtc,StringComparison.Ordinal))
                        throw new InvalidOperationException("Saved lookup changed; reload before strict review.");
                    requests.Add(Tuple.Create(live,id,row.CachedCatalogName,row.CachedScannedUtc));
                }
            }
            catch(Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Strict review blocked: "+ex.Message,
                    "Refresh required");return;
            }
            foreach(var request in requests)reviewState.ForgetStrict(request.Item1.Id);
            var token=scanOperation.Start();
            UpdateScanControls();
            scanStatus.Text="Checking fresh strict evidence: 0 / "+requests.Count+". No writes.";
            Task.Run(()=>{
                var proved=new List<FreshStrictEvidence>();
                int done=0;bool canceled=false;string error=null;
                try
                {
                    WorkspaceFreshStrictLookup.Check(requests,credentials.ClientId,
                        credentials.ClientSecret,token,
                        proof=>proved.Add(proof),
                        completed=>{
                            done=completed;
                            window.Dispatcher.BeginInvoke(new Action(()=>{
                                if (window.IsVisible)scanStatus.Text="Fresh identity recheck "+
                                    completed+" / "+requests.Count+". Read-only.";
                            }));
                        }, new EnrichmentJournal(dataPath,true).ImportedReleaseValues());
                }
                catch(OperationCanceledException){canceled=true;}
                catch(Exception ex){error=ex.Message;}
                int checkedCount=done;
                bool wasCanceled=canceled;
                string failure=error;
                window.Dispatcher.BeginInvoke(new Action(()=>{
                    scanOperation.Complete();
                    // Recheck both Playnite and the exact saved identity before
                    // publishing a single proof from a network worker.
                    int ready=0;
                    try
                    {
                        var cache=new CatalogScanCache(dataPath);
                        cache.Load();
                        ready=cache.SaveVerified(proved,id=>{
                            var game=api.Database.Games[id];
                            return game==null ? null : ScanInput(game);
                        });
                        SafeReload();
                    }
                    catch(Exception ex)
                    {
                        reviewState.ClearStrict();
                        SafeReload();
                        scanStatus.Text="Strict evidence could not be verified: "+ex.Message;
                        UpdateScanControls();return;
                    }
                    scanStatus.Text=wasCanceled?"Strict review canceled: "+ready+
                        " eligible of "+checkedCount+" checked; no import approved.":
                        failure!=null?"Strict review stopped after "+checkedCount+
                        ": "+failure+". "+ready+" eligible; no import approved.":
                        "Fresh strict check: "+ready+" / "+requests.Count+
                        " eligible for live preflight. Review and approve separately.";
                    UpdateScanControls();
                    if (!wasCanceled && continueReview != null && window.IsVisible)
                        continueReview(scanStatus.Text);
                }));
            });
        }

        // Explicit, opt-in full rescan. Archive the entire lookup cache before
        // rebuilding the pending queue; never delete confirmations, ignored
        // decisions, metadata journals, media staging or Playnite game records.
        private void StartFullRescan()
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying ||
                window == null || !window.IsVisible) return;
            try
            {
                // Fail closed on malformed cached data, before any file move.
                var cache = new CatalogScanCache(dataPath);
                cache.Load();
                int saved = items.Count(x => x.FromSaved);
                var answer = api.Dialogs.ShowMessage(
                    "Archive all saved IGDB lookup results and make eligible games pending again?\n\n" +
                    "This is an explicit full rescan reset, not an IGDB request or metadata import. " +
                    "Approximately " + saved + " currently displayed games have reusable lookup results.\n\n" +
                    "Saved lookup data is archived for recovery; no Playnite metadata, " +
                    "game/ROM files, paths, confirmed identities, ignored decisions, " +
                    "import history, or undo/recovery journals are changed.\n\n" +
                    "Temporary marked selections, staged drafts, and read-only field checks " +
                    "will be cleared. You can start the primary scan afterward.",
                    "Confirm full IGDB rescan", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (answer != MessageBoxResult.Yes) return;
                string archived = cache.ArchiveAndClear(DateTime.UtcNow);
                markedIds.Clear();
                reviewState.ClearDrafts();
                reviewState.ClearStrict();
                reviewState.LiveFields = null;
                SafeReload();
                scanStatus.Text = "Saved IGDB lookup cache reset" +
                    (String.IsNullOrWhiteSpace(archived) ? " (no prior file). " :
                    " (previous cache archived). ") +
                    "Use the primary scan to refresh suggestions. No metadata changed.";
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage(
                    "Full rescan reset stopped: " + ex.Message +
                    "\nSaved data was not deliberately deleted. Do not remove recovery files manually.",
                    "Could not archive IGDB lookup cache");
            }
        }

        private void StartDirectScan(List<Guid> capturedPending, Action continueReview, WorkspaceScanScope requestedScope)
        {
            if (BusyForNavigation() || ShowingScanResults || table == null) return;
            CatalogCredentialData credentials;
            try {credentials = new CatalogCredentialStore(dataPath).Load();}
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Could not load IGDB credentials: " + ex.Message,
                    "IGDB settings"); return;
            }
            if (String.IsNullOrWhiteSpace(credentials.ClientId) ||
                String.IsNullOrWhiteSpace(credentials.ClientSecret))
            {
                ShowIgdbSettings();
                return; // Never start an unannounced scan after opening settings.
            }
            var pending=PendingScope(requestedScope);
            var selected=capturedPending;
            if (selected==null) return; // Never discover an implicit or widened scope.
            if (selected.Any(id=>!pending.Contains(id)))
            {scanStatus.Text="Selection changed before discovery. No metadata changed.";return;}
            if (selected.Count == 0)
            {
                scanStatus.Text="No pending games in the chosen scope.";
                return;
            }
            var inputs = new List<CatalogInput>();
            foreach (var id in selected)
            {
                Game game;
                if (!knownGames.TryGetValue(id, out game) || game == null) continue;
                var latest = api.Database.Games[id];
                if (latest == null || !String.Equals(latest.Name, game.Name, StringComparison.Ordinal))
                {scanStatus.Text = "Library changed. Reload (F5) before scanning.";return;}
                var originalPlatform = CatalogCore.PlatformLabel(game.Platforms == null ? null : game.Platforms.Select(p=>p.Name));
                var live = ScanInput(latest);
                var prior = ScanInput(game);
                if (!String.Equals(originalPlatform, live.Platform, StringComparison.Ordinal) ||
                    live.MissingCount <= 0 || live.MissingMask != prior.MissingMask ||
                    live.LocalReleaseYear != prior.LocalReleaseYear)
                {scanStatus.Text = "Library metadata changed. Reload (F5) before scanning.";return;}
                inputs.Add(live);
            }
            if (inputs.Count != selected.Count)
            {scanStatus.Text = "Selection changed. Reload (F5) before scanning.";return;}
            foreach(var input in inputs) reviewState.ForgetStrict(input.Id);
            var token = scanOperation.Start();
            var draftIds = new HashSet<Guid>(inputs.Where(x => reviewState.HasDraft(x.Id)).Select(x => x.Id));
            scanStatus.Text = "Searching IGDB: 0 / " + inputs.Count + ". Metadata remains unchanged.";
            UpdateScanControls();
            Task.Run(() => {
                WorkspaceScanOutcome result;
                try
                {
                    result = new WorkspaceCatalogLookup(dataPath).Run(inputs,
                        credentials.ClientId, credentials.ClientSecret, token, (done, total) => {
                            window.Dispatcher.BeginInvoke(new Action(() => {
                                if (window.IsVisible && !token.IsCancellationRequested) scanStatus.Text = "IGDB scan " + done +
                                    " / " + total + ". Saved lookup results only; no metadata changes.";
                            }));
                        }, draftIds: draftIds);
                }
                catch (Exception ex) { result = new WorkspaceScanOutcome {Error = ex.Message}; }
                int finished = result.Completed;
                bool wasCanceled = result.Canceled;
                string stoppedReason = result.Error;
                window.Dispatcher.BeginInvoke(new Action(() => {
                    scanOperation.Complete();
                    if (!wasCanceled && stoppedReason == null)
                        foreach (var proof in result.Strict) reviewState.RememberStrict(proof);
                    // Reload validates each proof against the saved record and current game.
                    SafeReload();
                    if (stoppedReason != null)
                        scanStatus.Text = "Scan stopped after " + finished + " / " + inputs.Count +
                            " games: " + stoppedReason;
                    else if (wasCanceled)
                        scanStatus.Text = "Scan canceled after " + finished + " / " + inputs.Count +
                            " games. Completed results retained.";
                    else scanStatus.Text = "Scanned " + finished + " games. Review suggestions before import.";
                    UpdateScanControls();
                    if (!wasCanceled && stoppedReason==null && finished==inputs.Count && continueReview!=null && window.IsVisible)
                    {
                        foreach (var pair in result.Unresolved.Where(x=>x.Value.ReviewLeads!=null && x.Value.ReviewLeads.Count>0))
                            reviewDiscoveryLeads[pair.Key]=pair.Value.ReviewLeads;
                        continueReview();
                    }
                }));
            });
        }

        // Requests reach a safe stop before the workspace closes.
    }
}
