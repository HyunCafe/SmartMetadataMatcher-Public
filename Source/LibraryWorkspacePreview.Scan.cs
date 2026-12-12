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
            ShowConnectionDialog(WorkspaceCatalogLookup.TestConnection);
        }

        // A test never starts discovery. Only a verified, unchanged pair can replace saved settings.
        private void ShowConnectionDialog(Func<string,string,CancellationToken,IgdbConnectionResult> check)
        {
            if (BusyForNavigation()) return;
            CatalogCredentialData stored;
            bool unreadable=false;
            try {stored = new CatalogCredentialStore(dataPath).Load() ?? new CatalogCredentialData();}
            catch (Exception)
            {
                stored=new CatalogCredentialData();
                unreadable=true;
            }
            var dialog=api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            dialog.Title="Connect to IGDB";
            FitWindow(dialog,640,540,440,340);
            dialog.Owner=window;
            dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            dialog.Background=Background;
            var root=new DockPanel {Margin=new Thickness(18)};
            var footer=new StackPanel {Margin=new Thickness(0,10,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var form=new StackPanel();
            root.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            var heading=Label("Connect to the Internet Game Database",18,Text);
            heading.FontWeight=FontWeights.SemiBold;
            form.Children.Add(heading);
            var intro=Label("IGDB supplies game details and artwork. Use your own Twitch developer app. "+
                "You only need to set this up once on this Windows account.",13,Muted);
            intro.Margin=new Thickness(0,5,0,10);
            form.Children.Add(intro);
            var guide=new StackPanel {Margin=new Thickness(12,7,6,6)};
            guide.Children.Add(Label("1. Sign in to Twitch with two-factor authentication. Register a new application.\n"+
                "2. Give it a unique name, add http://localhost as the redirect URL and choose Confidential.\n"+
                "3. Open Manage, copy the Client ID and use New Secret. A new secret invalidates the previous one.",13,Text));
            var portal=ActionButton("Open Twitch developer console", "\uE8A7", ()=>{
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        "https://dev.twitch.tv/console/apps") {UseShellExecute=true});
                }
                catch (Exception)
                {
                    api.Dialogs.ShowMessage("Open https://dev.twitch.tv/console/apps in your browser.","Twitch developer console");
                }
            });
            portal.Margin=new Thickness(0,8,0,0);
            portal.HorizontalAlignment=HorizontalAlignment.Left;
            guide.Children.Add(portal);
            form.Children.Add(new Expander {Header="Where do I get these details?",Content=guide,
                Foreground=Text,Background=Panel,IsExpanded=String.IsNullOrWhiteSpace(stored.ClientSecret)});
            var idCaption=Label("Client ID",13,Text);
            idCaption.Margin=new Thickness(0,12,0,4);
            form.Children.Add(idCaption);
            var clientId=new TextBox {Text=stored.ClientId ?? "",Height=ToolbarHeight,
                Background=Panel,Foreground=Text,BorderBrush=Stroke,FontSize=13,
                VerticalContentAlignment=VerticalAlignment.Center};
            form.Children.Add(clientId);
            System.Windows.Automation.AutomationProperties.SetName(clientId,"Twitch Client ID");
            var secretCaption=Label("Client Secret",13,Text);
            secretCaption.Margin=new Thickness(0,10,0,4);
            form.Children.Add(secretCaption);
            var clientSecret=new PasswordBox {Password=stored.ClientSecret ?? "",Height=ToolbarHeight,
                Background=Panel,Foreground=Text,BorderBrush=Stroke,FontSize=13,
                VerticalContentAlignment=VerticalAlignment.Center};
            form.Children.Add(clientSecret);
            System.Windows.Automation.AutomationProperties.SetName(clientSecret,"Twitch Client Secret");
            var privacy=Label("Use the app secret, never your Twitch password. Verified details are encrypted for this Windows account.",12,Muted);
            privacy.Margin=new Thickness(0,6,0,0);
            form.Children.Add(privacy);
            var testState=Label(unreadable ? "Saved details could not be read. Reconnect to replace them." :
                "Connecting checks access only. You choose which games to scan next.",13,unreadable ? Warning : Muted);
            footer.Children.Add(testState);
            var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
            footer.Children.Add(buttons);
            var cancel=ActionButton("Close","\uE8BB",()=>dialog.DialogResult=false);
            cancel.IsCancel=true;
            buttons.Children.Add(cancel);
            var testToken=new CancellationTokenSource();
            var token=testToken.Token;
            dialog.Closed+=(sender,args)=>testToken.Cancel();
            bool testing=false;
            Func<bool> unchanged=()=>!unreadable && !String.IsNullOrWhiteSpace(stored.ClientSecret) &&
                clientId.Text==stored.ClientId && clientSecret.Password==stored.ClientSecret;
            Button connect=null;
            Action refresh=()=>{
                bool ready=!String.IsNullOrWhiteSpace(clientId.Text) && !String.IsNullOrWhiteSpace(clientSecret.Password);
                SetReviewAction(connect,"\uE774",testing ? "Checking access..." :
                    unchanged() ? "Test connection" : "Connect and save",ready && !testing,true);
            };
            connect=ActionButton("Connect and save","\uE774",()=>{
                if (testing || String.IsNullOrWhiteSpace(clientId.Text) || String.IsNullOrWhiteSpace(clientSecret.Password)) return;
                var id=clientId.Text.Trim();
                var secret=clientSecret.Password.Trim();
                bool testOnly=unchanged();
                testing=true;
                clientId.IsEnabled=clientSecret.IsEnabled=false;
                testState.Text="Checking Twitch and IGDB access...";
                SetReviewAction(cancel,"\uE8BB","Cancel",true,false);
                testState.Foreground=Muted;
                refresh();
                Task.Run(() => {
                    IgdbConnectionResult result;
                    try {result=check(id,secret,token);}
                    catch (OperationCanceledException) {if (token.IsCancellationRequested) return; result=IgdbConnectionResult.Timeout();}
                    catch (Exception) {result=IgdbConnectionResult.BadResponse();}
                    dialog.Dispatcher.BeginInvoke(new Action(()=>{
                        if (!dialog.IsVisible || token.IsCancellationRequested) return;
                        testing=false;
                        SetReviewAction(cancel,"\uE8BB","Close",true,false);
                        clientId.IsEnabled=clientSecret.IsEnabled=true;
                        refresh();
                        if (id!=clientId.Text.Trim() || secret!=clientSecret.Password.Trim()) return;
                        if (result==null) result=IgdbConnectionResult.BadResponse();
                        testState.Text=result.Message;
                        testState.Foreground=result.Connected ? Good : Warning;
                        if (!result.Connected || testOnly) return;
                        try {new CatalogCredentialStore(dataPath).Save(clientId.Text, clientSecret.Password);}
                        catch (Exception)
                        {
                            testState.Text="Connected, but Windows could not save the details. Check access to the extension data folder and retry.";
                            testState.Foreground=Warning;
                            return;
                        }
                        dialog.DialogResult=true;
                    }));
                });
            },true);
            buttons.Children.Add(connect);
            connect.IsDefault=true;
            Action edited=()=>{
                testState.Foreground=Muted;
                testState.Text="Connecting checks access only. You choose which games to scan next.";
                refresh();
            };
            clientId.TextChanged+=(sender,args)=>edited();
            clientSecret.PasswordChanged+=(sender,args)=>edited();
            refresh();
            dialog.Content=root;
            dialog.Loaded+=(sender,args)=>{if (!unchanged()) clientId.Focus();};
            if (dialog.ShowDialog()==true)
            {
                SafeReload();
                scanStatus.Text="IGDB connection verified and saved.";
            }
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
            if (requestedScope==WorkspaceScanScope.MarkedGames && markedIds.Count==0) return 0;
            if (requestedScope==WorkspaceScanScope.SelectedGames && (table==null || table.SelectedItems.Count==0)) return 0;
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
            if (!ReviewBeforeApplying && recoveryBlocked) {ShowWorkspaceRecoveryStatus();return;}
            if (needsSetup) {ShowIgdbSettings();return;}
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

        // Selection only. Use the grid's current filtered and sorted order, then
        // let the usual named-scope authorization revalidate the highlighted IDs.
        private void ShowBatchChoices()
        {
            if (BusyForNavigation() || ShowingScanResults) return;
            int limit=WorkspaceReviewHandoff.MaximumSelectedGames;
            var shown=table.Items.OfType<LibraryWorkspaceItem>()
                .Where(x=>x.CanAutoScan && x.MissingMask!=0).ToList();
            if (shown.Count<=limit) return;
            var menu=new ContextMenu {PlacementTarget=batchButton};
            for (int start=0;start<shown.Count;start+=limit)
            {
                var page=shown.GetRange(start,Math.Min(limit,shown.Count-start));
                var option=new MenuItem {Header="Games "+(start+1)+"–"+(start+page.Count)+" of "+shown.Count,
                    ToolTip=page.First().Title+" … "+page.Last().Title};
                option.Click+=(sender,args)=>{
                    if (BusyForNavigation() || ShowingScanResults) return;
                    var available=new HashSet<LibraryWorkspaceItem>(table.Items.OfType<LibraryWorkspaceItem>());
                    if (page.Any(x=>!available.Contains(x) || !x.CanAutoScan || x.MissingMask==0))
                    {scanStatus.Text="The list changed. Choose a batch again.";return;}
                    restoringSelection=true;
                    try
                    {
                        table.SelectedItems.Clear();
                        foreach (var row in page) table.SelectedItems.Add(row);
                        table.ScrollIntoView(page[0]);
                    }
                    finally {restoringSelection=false;UpdateScanControls();}
                };
                menu.Items.Add(option);
            }
            menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.Closed+=(sender,args)=>{if (batchButton.ContextMenu==menu) batchButton.ContextMenu=null;};
            batchButton.ContextMenu=menu;
            menu.IsOpen=true;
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
            if (noticeAction!=null) noticeAction.IsEnabled=!BusyForNavigation();
            bool mayRun=!recoveryBlocked || ReviewBeforeApplying;
            bool readyToScan=!needsSetup && mayRun;
            bool hasHighlight=table!=null && table.SelectedItems.Count>0;
            bool selectedReady=idle && selectedCount>0 && selectedCount<=limit;
            bool visibleReady=idle && visibleCount>0 && visibleCount<=limit;
            // Keep the selected and shown scopes distinct. A first-run scan click
            // opens setup only and a recovery block still allows read-only review.
            SetReviewAction(automaticScanButton,"\uE8FB",ScanActionLabel(WorkspaceScanScope.SelectedGames,selectedCount),
                selectedReady && mayRun,selectedReady && readyToScan);
            SetReviewAction(visibleScanButton,"\uE721",ScanActionLabel(WorkspaceScanScope.CurrentView,visibleCount),
                visibleReady && mayRun,!hasHighlight && readyToScan);
            SetReviewAction(markedScanButton,"\uE721",ScanActionLabel(WorkspaceScanScope.MarkedGames,savedCount),
                idle && mayRun && savedCount>0 && savedCount<=limit,false);
            markedScanButton.Visibility=markedIds.Count>0 ? Visibility.Visible : Visibility.Collapsed;
            automaticScanButton.Visibility=hasHighlight ? Visibility.Visible : Visibility.Collapsed;
            visibleScanButton.Visibility=visibleCount>limit || (selectedReady && selectedCount==visibleCount) ?
                Visibility.Collapsed : Visibility.Visible;
            batchButton.Visibility=visibleCount>limit ? Visibility.Visible : Visibility.Collapsed;
            if (visibleCount>limit)
                SetReviewAction(batchButton,"\uE8FD","Select a batch...",idle,!selectedReady && readyToScan);
            batchButton.ToolTip="Highlight up to "+limit.ToString("N0")+" eligible games in the order shown. No scan starts.";
            automaticScanButton.ToolTip="Process only the highlighted eligible games. Never expands to all shown.";
            visibleScanButton.ToolTip="Process all eligible games in this filtered view, regardless of highlighting.";
            markedScanButton.ToolTip="Process only the saved selection, including games outside this view.";
            if (reviewBeforeApplying!=null) reviewBeforeApplying.IsEnabled=idle;
            if (automaticResultButton!=null)
            {
                automaticResultButton.Visibility=lastAutomaticResult==null ? Visibility.Collapsed : Visibility.Visible;
                automaticResultButton.IsEnabled=idle;
            }
            if (scopeSummary!=null)
            {
                int picked=table==null ? 0 : table.SelectedItems.Count;
                int displayed=table==null ? 0 : table.Items.Count;
                bool tooMany=selectedCount>limit || savedCount>limit || visibleCount>limit;
                string guidance=ShowingScanResults ? "Retrying the selected game." :
                    recoveryBlocked ? "Only review is available until recovery is complete." :
                    items.Count==0 ? "" :
                    needsSetup ? "Use Ctrl or Shift to select several games. Connecting does not start a scan." :
                    selectedCount==0 && visibleCount==0 && savedCount==0 ? "No eligible games here." :
                    ReviewBeforeApplying ? "Review first lets you choose games and fields before applying changes." :
                    "Scan & apply fills missing fields after approval. Existing titles and details stay unchanged.";
                if (tooMany && !recoveryBlocked && !selectedReady)
                    guidance+=visibleCount>limit ? " Choose a batch of up to 1,000 games." : " Select 1,000 eligible games or fewer.";
                if (picked>selectedCount) guidance+=picked==1 ? " The selected game is not eligible." :
                    " "+selectedCount+" of "+picked+" selected games are eligible.";
                else if (displayed>visibleCount && visibleCount>0) guidance+=" "+visibleCount+" of "+displayed+" shown are eligible.";
                scopeSummary.Text=guidance;
                scopeSummary.Visibility=guidance.Length==0 ? Visibility.Collapsed : Visibility.Visible;
            }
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
            if (credentials==null || String.IsNullOrWhiteSpace(credentials.ClientId) ||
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
            scanStatus.Text="Checking game matches · 0 / "+requests.Count+". No writes.";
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
                        scanStatus.Text="Could not verify the game matches. "+ex.Message;
                        UpdateScanControls();return;
                    }
                    scanStatus.Text=wasCanceled?"Match check canceled. "+ready+
                        " matches verified out of "+checkedCount+" checked. No changes approved.":
                        failure!=null?"Match check stopped after "+checkedCount+
                        ": "+failure+". "+ready+" matches verified. No changes approved.":
                        "Matches verified · "+ready+" / "+requests.Count+
                        " ready for a field check. You can review changes before applying them.";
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
            catch (Exception)
            {
                ShowIgdbSettings();
                return;
            }
            if (credentials==null || String.IsNullOrWhiteSpace(credentials.ClientId) ||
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
