using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    internal sealed partial class LibraryWorkspacePreview
    {
        private Button automaticScanButton, automaticResultButton;
        private AutomaticScanResult lastAutomaticResult;
        private int lastAutomaticScopeCount;
        private Guid lastAutomaticSelection;
        private bool showAllScanOutcomes;
        private string lastRetryNote;

        private enum ResultAction { None, Review, Retry, InspectGame, Recovery }
        private sealed class ResultRow
        {
            internal Guid GameId;
            internal ResultAction Action;
            public string Text {get;set;}
        }

        private List<LibraryWorkspaceItem> AutomaticScope(WorkspaceScanScope requestedScope)
        {
            var eligible=items.Where(x=>x.CanAutoScan && x.MissingMask!=0).ToList();
            var chosen=new HashSet<Guid>(ScopedIds(eligible,requestedScope));
            return eligible.Where(x=>chosen.Contains(x.GameId)).ToList();
        }

        private void ShowLastAutomaticResult()
        {
            if (!BusyForNavigation() && lastAutomaticResult!=null)
                ShowAutomaticResult(lastAutomaticResult,lastAutomaticScopeCount);
        }

        private void OpenAutomaticResultGame(Guid id,bool review)
        {
            var row=items.FirstOrDefault(x=>x.GameId==id);
            if (row==null)
            {
                api.Dialogs.ShowMessage("This game is not available in the current workspace. Check History or reload the library.", "Scan result");
                return;
            }
            if (review && row.CanMark && row.FromSaved && lastAutomaticResult!=null)
            {
                var ids=lastAutomaticResult.Exceptions.Select(x=>x.Key)
                    .Where(gameId=>ReviewResultAction(ReviewLibraryGame(gameId))==ResultAction.Review)
                    .Concat(lastAutomaticResult.CouldNotCheck.Select(x=>x.Key).Where(gameId=>
                        !completedInReview.Contains(gameId) && (ReviewResultAction(ReviewLibraryGame(gameId))==ResultAction.Review ||
                        RetryResultAction(ReviewLibraryGame(gameId))==ResultAction.Retry)))
                    .Concat(new[]{id}).Distinct().ToList();
                OpenWorkspaceReview(new WorkspaceReviewHandoff(ids),lastAutomaticResult.IdentityAlternatives,id,lastAutomaticResult);
                return;
            }
            // A completed, excluded or unscanned row cannot enter saved-match review.
            // Reveal its current status instead of reporting a false selection error.
            ShowLibraryView();
            if (!InScope(row, scope.SelectedIndex)) scope.SelectedIndex=AllGamesView;
            if (!MatchesPlatformOrSource(row, platformFilter.SelectedItem as string)) platformFilter.SelectedIndex=0;
            if (!table.Items.Contains(row)) search.Clear();
            UpdateToolbarActions();
            table.SelectedItem=row;table.ScrollIntoView(row);table.Focus();
            scanStatus.Text=row.Title+": "+row.NextAction+". Last scan result remains available.";
        }

        private bool ShowingScanResults {get {return scanResultView!=null && scanResultView.Visibility==Visibility.Visible;}}

        private void ShowLibraryView()
        {
            if (ShowingWorkspaceReview && BusyForNavigation()) return;
            ShowingWorkspaceReview=false;
            if (scanResultView!=null) scanResultView.Visibility=Visibility.Collapsed;
            if (workspaceColumns!=null) workspaceColumns.Visibility=Visibility.Visible;
            if (libraryFilterRow!=null) libraryFilterRow.Visibility=Visibility.Visible;
            UpdateScanControls();
        }

        private static Style ResultRowStyle()
        {
            // Explicit colors in every interaction state; do not inherit host dark-on-dark text.
            var style=new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty,Text));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));
            var template=new ControlTemplate(typeof(ListBoxItem));
            var border=new FrameworkElementFactory(typeof(Border),"ResultBorder");
            border.SetValue(Border.BackgroundProperty,Panel);
            border.SetValue(Border.BorderBrushProperty,SoftStroke);
            border.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,0,1));
            border.SetValue(Border.PaddingProperty,new Thickness(10,8,10,8));
            var content=new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);
            content.SetValue(ContentPresenter.ContentSourceProperty,"Content");
            border.AppendChild(content);template.VisualTree=border;
            var selected=new Trigger {Property=ListBoxItem.IsSelectedProperty,Value=true};
            selected.Setters.Add(new Setter(Border.BackgroundProperty,Selection,"ResultBorder"));
            template.Triggers.Add(selected);
            var focused=new Trigger {Property=UIElement.IsKeyboardFocusWithinProperty,Value=true};
            focused.Setters.Add(new Setter(Border.BorderBrushProperty,Accent,"ResultBorder"));
            focused.Setters.Add(new Setter(Border.BorderThicknessProperty,new Thickness(1),"ResultBorder"));
            template.Triggers.Add(focused);
            style.Setters.Add(new Setter(Control.TemplateProperty,template));return style;
        }

        private ResultAction ReviewResultAction(LibraryWorkspaceItem row)
        {
            if (row==null || completedInReview.Contains(row.GameId) || !row.CanMark || row.Group==WorkspaceTaskGroup.NotFound ||
                row.Group==WorkspaceTaskGroup.NoNewInformation) return ResultAction.None;
            return row.FromSaved ? ResultAction.Review : ResultAction.InspectGame;
        }

        private ResultAction RetryResultAction(LibraryWorkspaceItem row)
        {
            if (row==null || !row.CanAutoScan) return ResultAction.None;
            Game game;
            return knownGames.TryGetValue(row.GameId,out game) && game!=null &&
                CatalogCore.TargetPlatforms(ScanInput(game)).Length>0 ? ResultAction.Retry : ResultAction.InspectGame;
        }

        private void ShowAutomaticResult(AutomaticScanResult result,int count)
        {
            if (scanResultView==null) return;
            var current=items.ToDictionary(row=>row.GameId);
            Func<Guid,LibraryWorkspaceItem> find=id=>{
                LibraryWorkspaceItem row;
                return current.TryGetValue(id,out row) ? row : null;
            };
            // A partial update is one outcome with a follow-up, never two games.
            var warnings=result.FieldWarnings.ToDictionary(row=>row.Key,row=>row.Value);
            var details=result.RecoveryRequired.Select(row=>new ResultRow {
                    GameId=row.Key,Text=row.Value,Action=ResultAction.Recovery})
                .Concat(result.Exceptions.Select(row=>new ResultRow {
                    GameId=row.Key,Text=row.Value,Action=ReviewResultAction(find(row.Key))}))
                .Concat(result.CouldNotCheck.Select(row=>new ResultRow {
                    GameId=row.Key,Text=row.Value,Action=completedInReview.Contains(row.Key) ? ResultAction.None :
                        result.IdentityAlternatives.ContainsKey(row.Key) && ReviewResultAction(find(row.Key))==ResultAction.Review ?
                            ResultAction.Review : RetryResultAction(find(row.Key))}))
                .Concat(result.NoCatalogMatch.Select(row=>new ResultRow {
                    GameId=row.Key,Text=row.Value}))
                .Concat(result.UpdatedEntries.Select(entry=>{
                    string warning;
                    bool partial=warnings.TryGetValue(entry.GameId,out warning);
                    return new ResultRow {GameId=entry.GameId,
                        Text=entry.BeforeName+" — Updated: "+ChangedFields(entry)+(partial ? ". "+warning : ""),
                        Action=partial && current.ContainsKey(entry.GameId) ? ResultAction.InspectGame : ResultAction.None};
                }))
                .Concat(result.NoChangeDetails.Select(row=>new ResultRow {GameId=row.Key,Text=row.Value})).ToList();
            var followUps=details.Where(row=>row.Action!=ResultAction.None).ToList();
            var root=new DockPanel();
            var heading=new StackPanel {Margin=new Thickness(0,0,0,10)};
            var title=Label("Scan results",20,Text);title.FontWeight=FontWeights.SemiBold;
            heading.Children.Add(title);
            heading.Children.Add(Label(result.Summary(count),14,Text));
            if (lastRetryNote!=null) heading.Children.Add(Label(lastRetryNote,12,Muted));
            if (followUps.Count==0 && result.NotProcessed(count)==0)
                heading.Children.Add(Label("No decisions or retries for the completed checks.",12,Muted));
            if (result.NotProcessed(count)>0)
                heading.Children.Add(Label("Return to the library to select games that were not processed.",12,Muted));
            if (result.RecoveryRequired.Count>0) heading.Children.Add(Label("Inspect History / Undo before starting another scan.",13,Warning));
            var view=new ComboBox {Width=200,Height=ToolbarHeight,HorizontalAlignment=HorizontalAlignment.Left,
                Margin=new Thickness(0,8,0,0),Background=Panel,Foreground=Text,BorderBrush=Stroke};
            view.Items.Add("Next steps ("+followUps.Count+")");
            view.Items.Add("All outcomes ("+details.Count+")");
            view.SelectedIndex=showAllScanOutcomes || followUps.Count==0 ? 1 : 0;
            System.Windows.Automation.AutomationProperties.SetName(view,"Scan result view");
            heading.Children.Add(view);
            DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
            var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,8,0,0)};
            DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
            var list=new ListBox {Background=Panel,Foreground=Text,BorderBrush=Stroke};
            var template=new DataTemplate(typeof(ResultRow));
            var rowText=new FrameworkElementFactory(typeof(TextBlock));
            rowText.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"));
            rowText.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
            rowText.SetValue(TextBlock.ForegroundProperty,Text);
            template.VisualTree=rowText;
            list.ItemTemplate=template;
            list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
            list.ItemContainerStyle=ResultRowStyle();
            System.Windows.Automation.AutomationProperties.SetName(list,"Scan outcomes");
            var evidenceText=Label("",12,Muted);
            var evidencePanel=new Expander {Header="Check details",Foreground=Muted,
                Margin=new Thickness(0,6,0,0),Content=new ScrollViewer {
                    MaxHeight=150,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=evidenceText}};
            DockPanel.SetDock(evidencePanel,Dock.Bottom);root.Children.Add(evidencePanel);
            root.Children.Add(list);
            // All outcomes can locate a game even when it needs no follow-up.
            Func<ResultRow,ResultAction> actionFor = row => row == null ? ResultAction.None :
                row.Action == ResultAction.None && current.ContainsKey(row.GameId) ? ResultAction.InspectGame : row.Action;
            var open=ActionButton("Review match","\uE8A7",()=>{
                var selected=list.SelectedItem as ResultRow;
                if (BusyForNavigation() || selected==null) return;
                switch (actionFor(selected))
                {
                    case ResultAction.Retry: StartAutomaticScan(selected.GameId); return;
                    case ResultAction.Recovery: ShowHistoryPreview(); return;
                    case ResultAction.InspectGame: OpenAutomaticResultGame(selected.GameId,false); return;
                    case ResultAction.Review: OpenAutomaticResultGame(selected.GameId,true); break;
                }
                if (ShowingScanResults && !ShowingWorkspaceReview && !BusyForNavigation()) ShowAutomaticResult(result,count);
            },true);
            Action refreshSelection=()=>{
                var selected=list.SelectedItem as ResultRow;
                if (selected!=null) lastAutomaticSelection=selected.GameId;
                string evidence;
                bool available=selected!=null && result.ReviewEvidence.TryGetValue(selected.GameId,out evidence);
                evidencePanel.Visibility=available ? Visibility.Visible : Visibility.Collapsed;
                evidenceText.Text=available ? result.ReviewEvidence[selected.GameId] : "";
                evidencePanel.IsExpanded=false;
                var action=actionFor(selected);
                string caption=action==ResultAction.Recovery ? "Inspect recovery" :
                    action==ResultAction.Retry ? "Retry game" : action==ResultAction.InspectGame ? "View game" :
                    "Review games";
                open.Content=IconLabel("\uE8A7",caption,Background);
                System.Windows.Automation.AutomationProperties.SetName(open,caption);
                open.Visibility=action==ResultAction.None ? Visibility.Collapsed : Visibility.Visible;
                open.IsEnabled=!BusyForNavigation();
            };
            Action selectView=()=>{
                var visible=view.SelectedIndex==0 ? followUps : details;
                var keep=lastAutomaticSelection;
                list.ItemsSource=visible;
                list.SelectedItem=visible.FirstOrDefault(row=>row.GameId==keep) ?? visible.FirstOrDefault();
                refreshSelection();
            };
            list.SelectionChanged+=(sender,args)=>refreshSelection();
            view.SelectionChanged+=(sender,args)=>{showAllScanOutcomes=view.SelectedIndex==1;selectView();};
            buttons.Children.Add(open);
            buttons.Children.Add(ActionButton("History / Undo","\uE81C",ShowHistoryPreview));
            buttons.Children.Add(ActionButton("Back to library","\uE76B",ShowLibraryView));
            ShowingWorkspaceReview=false;
            scanResultView.Child=root;
            workspaceColumns.Visibility=Visibility.Collapsed;
            libraryFilterRow.Visibility=Visibility.Collapsed;
            scanResultView.Visibility=Visibility.Visible;
            selectView();
            UpdateScanControls();
        }

        private void StartAutomaticScan(Guid? retryId, WorkspaceScanScope requestedScope=WorkspaceScanScope.CurrentView)
        {
            if (BusyForNavigation() || (ShowingScanResults && !retryId.HasValue)) return;
            var previous=retryId.HasValue ? lastAutomaticResult : null;
            if (retryId.HasValue && (previous==null || !previous.CouldNotCheck.Any(row=>row.Key==retryId.Value))) return;
            var expectedScope=requestedScope;
            var expectedIds=retryId.HasValue ? new HashSet<Guid>{retryId.Value} :
                new HashSet<Guid>(AutomaticScope(expectedScope).Select(x=>x.GameId));
            SafeReload();
            if (recoveryBlocked) {ShowWorkspaceRecoveryStatus();return;}
            if (needsSetup) {ShowIgdbSettings();return;}
            var rows=retryId.HasValue ? items.Where(row=>row.GameId==retryId.Value &&
                RetryResultAction(row)==ResultAction.Retry).ToList() : AutomaticScope(expectedScope);
            if (!expectedIds.SetEquals(rows.Select(x=>x.GameId)))
            {
                const string changed="The eligible scope changed. Check the updated selection and start again.";
                if (retryId.HasValue)
                {
                    lastRetryNote=changed;
                    ShowAutomaticResult(previous,lastAutomaticScopeCount);
                }
                else scanStatus.Text=changed;
                return;
            }
            if (rows.Count==0 || rows.Count>WorkspaceReviewHandoff.MaximumSelectedGames)
            {
                api.Dialogs.ShowMessage("There are "+rows.Count+" eligible games in this scope. Choose a scope of 1 to 1,000 eligible games to continue.","Scan and apply");
                return;
            }
            try
            {
                CatalogCredentialData credentials;
                try {credentials=IdentityCredentials();}
                catch (Exception) {ShowIgdbSettings();return;}
                var cache=LoadReviewCache();
                var confirmations=new CatalogConfirmedIdentities(dataPath);
                confirmations.Load();
                var scope=new List<AutomaticScanItem>();
                foreach(var row in rows)
                {
                    var game=api.Database.Games[row.GameId];
                    if (game==null) throw new InvalidOperationException("A game disappeared. Reload the library.");
                    var input=ScanInput(game);
                    CatalogScanRecord saved;
                    cache.TryGet(input,DateTime.UtcNow,out saved);
                    if (input.Name!=row.Title || input.Platform!=row.Platform || input.MissingMask!=row.MissingMask)
                        throw new InvalidOperationException("The library changed during selection. Try again.");
                    if (row.StaleChoiceKey!=null)
                    {
                        if (!WorkspaceRefreshPolicy.MatchesStaleChoice(cache,input,DateTime.UtcNow,row.StaleChoiceKey))
                            throw new InvalidOperationException("The saved choice changed during selection. Try again.");
                        cache.TryGetStored(row.GameId,out saved);
                    }
                    else if (row.FromSaved!=(saved!=null) || (saved!=null && (row.CachedScannedUtc!=saved.ScannedUtc ||
                            row.CachedCatalogId!=saved.CatalogId || row.CachedCatalogName!=saved.Candidate)))
                        throw new InvalidOperationException("The suggestion changed during selection. Try again.");
                    scope.Add(new AutomaticScanItem {Input=input,Before=WorkspaceNativeApprovedSnapshot.Capture(game),
                        Saved=saved,HasDraft=reviewState.HasDraft(row.GameId),StaleChoiceKey=row.StaleChoiceKey,
                        ExpectedConfirmation=confirmations.Get(row.GameId)});
                }
                var dialog=api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
                dialog.Owner=window; dialog.Title="Authorize scan and apply";
                FitWindow(dialog,740,480,500,340);
                dialog.WindowStartupLocation=WindowStartupLocation.CenterOwner;
                dialog.Background=Background;
                var body=new DockPanel {Margin=new Thickness(16)};
                var heading=Label("Fill missing details and artwork for "+scope.Count+(scope.Count==1 ? " game" : " games")+
                    " · "+(retryId.HasValue ? "Retry selected game" : ScanScopeName(expectedScope))+"\n"+
                    "Only listed games can change. Existing values, titles and saved matches stay in place. "+
                    "It checks compatible alternatives when a saved match conflicts. Uncertain matches are left for review.",14,Text);
                if (!retryId.HasValue && expectedScope==WorkspaceScanScope.MarkedGames && markedIds.Count>scope.Count)
                    heading.Text += " "+(markedIds.Count-scope.Count)+" marked game(s) excluded because they are not eligible for missing-field automation.";
                DockPanel.SetDock(heading,Dock.Top);body.Children.Add(heading);
                heading.Margin=new Thickness(0,0,0,9);
                var footer=new StackPanel {Margin=new Thickness(0,10,0,0)};
                DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
                var backup=new CheckBox {Content=Label("I verified a restorable backup of my Playnite library AND extension data.",13,Text),
                    Foreground=Text,IsChecked=false};
                footer.Children.Add(BackupHelp());
                footer.Children.Add(backup);
                var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,8,0,0)};
                footer.Children.Add(buttons);
                var cancel=ActionButton("Cancel","\uE8BB",()=>dialog.DialogResult=false);
                cancel.IsCancel=true; buttons.Children.Add(cancel);
                var apply=ActionButton("Scan and apply","\uE8FB",()=>dialog.DialogResult=true,true);
                apply.IsEnabled=false;buttons.Children.Add(apply);
                backup.Checked+=(s,e)=>apply.IsEnabled=true;
                backup.Unchecked+=(s,e)=>apply.IsEnabled=false;
                body.Children.Add(new ListBox {ItemsSource=scope.Select(x=>x.Input.Name+" · "+x.Input.Platform).ToList(),
                    Background=Panel,Foreground=Text,BorderBrush=Stroke,ItemContainerStyle=ResultRowStyle()});
                dialog.Content=body;
                if (dialog.ShowDialog()!=true || backup.IsChecked!=true) return;
                var operation=AutomaticScanOperation.Authorize(scope,true,backup.IsChecked==true);
                var token=scanOperation.Start();
                UpdateScanControls();
                scanStatus.Text="Starting authorized scan...";
                var operationClock=System.Diagnostics.Stopwatch.StartNew();
                Task.Run(()=>{
                    var result=operation.Run(api,dataPath,window.Dispatcher,ScanInput,credentials,token,
                        message=>window.Dispatcher.BeginInvoke(new Action(()=>{
                            if (!token.IsCancellationRequested) scanStatus.Text=message;
                        })));
                    long workerMs=operationClock.ElapsedMilliseconds;
                    window.Dispatcher.BeginInvoke(new Action(()=>{
                        long callbackMs=operationClock.ElapsedMilliseconds;
                        scanOperation.Complete();
                        var reloadClock=System.Diagnostics.Stopwatch.StartNew();
                        // Remove only resolved members of this run; leave exceptions,
                        // unprocessed games, artwork omissions and unrelated marks intact.
                        var omitted=new HashSet<Guid>(result.FieldWarnings.Select(x=>x.Key));
                        markedIds.ExceptWith(result.UpdatedEntries.Where(x=>!omitted.Contains(x.GameId)).Select(x=>x.GameId));
                        markedIds.ExceptWith(result.NoChangeDetails.Select(x=>x.Key));
                        markedIds.ExceptWith(result.NoCatalogMatch.Select(x=>x.Key));
                        SafeReload();
                        long reloadMs=reloadClock.ElapsedMilliseconds;
                        if (retryId.HasValue)
                        {
                            previous.ReplaceIncomplete(retryId.Value,result);
                            lastRetryNote="Retry · "+result.Summary(1);
                        }
                        else
                        {
                            lastAutomaticResult=result;
                            completedInReview.Clear();
                            reviewGames=null;
                            lastAutomaticScopeCount=scope.Count;
                            lastAutomaticSelection=Guid.Empty;
                            showAllScanOutcomes=false;
                            lastRetryNote=null;
                        }
                        scanStatus.Text=result.Summary(scope.Count);
                        UpdateScanControls();
                        Playnite.SDK.LogManager.GetLogger().Info(String.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "SMM scan/apply result: scope={0} worker={1}ms callback_wait={2}ms reload_attempt={3}ms total={4}ms updated={5} unchanged={6} review={7} stopped={8} incomplete={9} recovery_inspection={10}",
                            scope.Count,workerMs,callbackMs-workerMs,reloadMs,operationClock.ElapsedMilliseconds,
                            result.Applied,result.Unchanged,result.Exceptions.Count,result.StopReason!=null,result.CouldNotCheck.Count,result.RecoveryRequired.Count));
                        ShowAutomaticResult(lastAutomaticResult,lastAutomaticScopeCount);
                    }));
                });
            }
            catch(Exception ex) {api.Dialogs.ShowErrorMessage(ex.Message,"Scan and apply unavailable");}
        }
    }
}
