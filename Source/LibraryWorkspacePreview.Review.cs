using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    internal sealed partial class LibraryWorkspacePreview
    {
        private enum ReviewStage { Match, Check, Ready, Complete }
        private sealed class ReviewGame : INotifyPropertyChanged
        {
            internal Guid Id;
            internal string Message, SearchTerm;
            internal ReviewStage Stage;
            private bool included;
            internal bool Included
            {
                get { return included; }
                set
                {
                    if (included == value) return;
                    included = value;
                    if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("IncludeInReview"));
                }
            }

            internal Action SelectionChanged;
            public bool CanInclude { get { return Stage == ReviewStage.Ready; } }
            public bool IncludeInReview
            {
                get { return Included; }
                set
                {
                    if (!CanInclude || Included == value) return;
                    Included = value;
                    if (SelectionChanged != null) SelectionChanged();
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;
            internal void RefreshCells() {if (PropertyChanged!=null) PropertyChanged(this,new PropertyChangedEventArgs(""));}
            internal List<CatalogGame> Leads;
            internal bool DiscoveryIncomplete, SuggestionChecked, NoCompatibleMatch, ManualSearchLeads;
            internal long VerifiedLeadId;
            public List<IdentityChoiceRow> Choices { get; set; }
            private IdentityChoiceRow pendingChoice;
            public IdentityChoiceRow PendingChoice
            {
                get { return pendingChoice; }
                set { if (pendingChoice==value) return; pendingChoice=value;
                    if (PropertyChanged!=null) {
                        PropertyChanged(this,new PropertyChangedEventArgs("PendingChoice"));
                        PropertyChanged(this,new PropertyChangedEventArgs("ChoiceEvidence"));
                        PropertyChanged(this,new PropertyChangedEventArgs("DecisionDetail"));
                    }
                    if (ChoiceChanged!=null) ChoiceChanged(); }
            }
            internal Action ChoiceChanged;
            public bool CanChoose { get { return (Stage==ReviewStage.Match || DiscoveryIncomplete && Stage==ReviewStage.Check) && Choices!=null && Choices.Count>0; } }
            internal WorkspaceReviewAction RowAction {get {return WorkspaceReviewMatrix.RowAction(
                Stage==ReviewStage.Match,Stage==ReviewStage.Check,DiscoveryIncomplete,Choices==null ? 0 : Choices.Count);}}
            public bool HasChoicePicker {get {return RowAction==WorkspaceReviewAction.Choose;}}
            public bool ShowLead {get {return CanChoose && !HasChoicePicker;}}
            public bool HasRowAction {get {return RowActionLabel.Length!=0;}}
            public string RowActionLabel
            {
                get
                {
                    switch (RowAction)
                    {
                        case WorkspaceReviewAction.ConfirmSingle: return "Confirm match";
                        case WorkspaceReviewAction.Search: return "Search catalog";
                        case WorkspaceReviewAction.Check: return "Check details";
                        default: return "";
                    }
                }
            }
            internal WorkspaceBatchReviewRow Plan;
            internal WorkspaceLiveBatchTarget Target;
            internal WorkspaceLiveComparisonResult Comparison;
            internal List<WorkspaceVerifiedFieldRow> Fields;
            internal WorkspaceNativeApprovedSnapshot Snapshot;
            internal WorkspaceReviewMatrix Values;
            internal bool Updated;
            public string Name { get; set; }
            public string Platform { get; set; }
            public string TitlePreview { get { return Values.Title.Value; } }
            public string TitleProposal { get { return Values.Title.Changes ? Values.Title.Cue : ""; } }
            public string Status
            {
                get
                {
                    switch (Stage)
                    {
                        case ReviewStage.Ready: return "Ready";
                        case ReviewStage.Match: return NoCompatibleMatch ? "No catalog match found" : "Match needed";
                        case ReviewStage.Check: return "Check needed";
                        default: return Updated ? "Updated" : "No changes";
                    }
                }
            }
            public string LeadDetail
            {
                get
                {
                    var lead=Choices==null ? null : Choices.FirstOrDefault();
                    if (lead==null) return StatusDetail;
                    return (lead.IsSuggested ? "Suggested: " : "Lead: ")+lead.Title;
                }
            }
            public string LeadEvidence
            {
                get
                {
                    var lead=Choices==null ? null : Choices.FirstOrDefault();
                    return lead==null ? Message ?? StatusDetail : lead.EvidenceLabel;
                }
            }
            public string DecisionDetail {get {var lead=PendingChoice ?? (Choices==null ? null : Choices.FirstOrDefault());
                return lead!=null ? lead.DecisionDetail : (Stage==ReviewStage.Match || DiscoveryIncomplete) ?
                    WorkspaceReviewValue.CompactLine(Message ?? "Search for the intended title and platform.") : "";}}
            public bool HasDecisionDetail {get {return DecisionDetail.Length!=0;}}
            public string ChoiceEvidence {get {return PendingChoice==null ? LeadEvidence : PendingChoice.EvidenceLabel;}}
            public string StatusDetail
            {
                get
                {
                    switch (Stage)
                    {
                        case ReviewStage.Ready:
                            int count = Values.ChangeCount;
                            return count + (count == 1 ? " change" : " changes");
                        case ReviewStage.Match: return "";
                        case ReviewStage.Check: return DiscoveryIncomplete ? "Discovery incomplete" : "Inspect to retry";
                        default: return Updated ? "See outcome" : "Finished";
                    }
                }
            }
            public Brush StatusColor { get { return Stage == ReviewStage.Ready || Updated ? Good :
                Stage == ReviewStage.Complete ? Muted : Warning; } }
            public WorkspaceReviewValue DescriptionCell { get { return Values[CatalogMissingField.Description]; } }
            public WorkspaceReviewValue CoverCell { get { return Values[CatalogMissingField.Cover]; } }
            public WorkspaceReviewValue BackgroundCell { get { return Values[CatalogMissingField.Background]; } }
            public WorkspaceReviewValue IconCell { get { return Values[CatalogMissingField.Icon]; } }
            public WorkspaceReviewValue ReleaseCell { get { return Values[CatalogMissingField.Release]; } }
            public WorkspaceReviewValue GenresCell { get { return Values[CatalogMissingField.Genres]; } }
            public WorkspaceReviewValue DevelopersCell { get { return Values[CatalogMissingField.Developers]; } }
            public WorkspaceReviewValue PublishersCell { get { return Values[CatalogMissingField.Publishers]; } }
            public WorkspaceReviewValue SeriesCell { get { return Values[CatalogMissingField.Series]; } }
        }

        private List<ReviewGame> reviewGames;
        private Guid reviewFocus;
        private string reviewMessage;
        private bool ShowingWorkspaceReview;
        private AutomaticScanResult reviewSourceResult;
        private readonly HashSet<Guid> completedInReview=new HashSet<Guid>();
        private Grid reviewBody;
        private TextBlock reviewFeedback;
        private Button reviewApply, reviewStop;
        private CheckBox reviewBackup;

        private void OpenWorkspaceReview(WorkspaceReviewHandoff scope,
            IDictionary<Guid,List<CatalogGame>> leads, Guid focus, AutomaticScanResult source=null)
        {
            if (BusyForNavigation() || !window.IsVisible) return;
            var incompleteIds=new HashSet<Guid>(source==null ? Enumerable.Empty<Guid>() : source.CouldNotCheck.Select(x=>x.Key));
            var chosen=scope.Filter(items,x=>x.GameId).Where(x=>x.CanMark &&
                (x.FromSaved || incompleteIds.Contains(x.GameId) && x.CanAutoScan) &&
                x.Group!=WorkspaceTaskGroup.NoNewInformation && x.Group!=WorkspaceTaskGroup.NotFound).ToList();
            if (chosen.Count==0)
            {
                scanStatus.Text="There are no games ready to review in this selection.";
                return;
            }
            var previous=(reviewGames??new List<ReviewGame>()).ToDictionary(x=>x.Id);
            reviewGames=chosen.Select(item=>{
                bool incomplete=incompleteIds.Contains(item.GameId) || item.Group==WorkspaceTaskGroup.CouldNotCheck;
                ReviewGame old;
                if (source==reviewSourceResult && previous.TryGetValue(item.GameId,out old) && old.Stage!=ReviewStage.Complete &&
                    old.Name==item.Title && old.Platform==item.Platform &&
                    (old.Stage != ReviewStage.Ready || NativeIdentityReady(item)) &&
                    (old.Target == null || item.CachedScannedUtc == old.Target.CacheTimestamp &&
                        old.Snapshot != null && old.Snapshot.Matches(api.Database.Games[item.GameId])))
                    return old;
                List<CatalogGame> options;
                string evidence=null;
                if (source!=null) source.ReviewEvidence.TryGetValue(item.GameId,out evidence);
                return new ReviewGame {Id=item.GameId,Name=item.Title,Platform=item.Platform,
                    Leads=leads!=null && leads.TryGetValue(item.GameId,out options) ? options : null,
                    DiscoveryIncomplete=incomplete && !NativeIdentityReady(item),
                    Message=incompleteIds.Contains(item.GameId) ? source.CouldNotCheck.First(x=>x.Key==item.GameId).Value : evidence ?? item.Detail,
                    Stage=incomplete || NativeIdentityReady(item) ? ReviewStage.Check : ReviewStage.Match};
            }).ToList();
            reviewFocus=focus!=Guid.Empty ? focus : reviewFocus;
            reviewSourceResult=source;
            reviewView = ReviewView.All;
            reviewQuery = "";
            reviewDetailOpen = false;
            reviewMessage=null;
            RenderWorkspaceReview();
            PrepareWorkspaceFields(reviewGames.Where(g=>g.Stage==ReviewStage.Check && g.Comparison==null &&
                NativeIdentityReady(ReviewLibraryGame(g.Id))).ToList());
        }

        private LibraryWorkspaceItem ReviewLibraryGame(Guid id)
        {
            return items.FirstOrDefault(x=>x.GameId==id);
        }

        private UIElement BuildWorkspaceReviewDetail(ReviewGame game)
        {
            var body = new StackPanel {Margin = new Thickness(1, 0, 8, 1)};
            var title = Label(game.Name, 20, Text);
            title.FontWeight = FontWeights.SemiBold;
            body.Children.Add(title);
            body.Children.Add(Label(game.Platform, 13, Muted));
            body.Children.Add(Label(game.Status, 13, game.StatusColor));
            var item = ReviewLibraryGame(game.Id);
            if ((game.Stage == ReviewStage.Match || game.DiscoveryIncomplete && game.Stage==ReviewStage.Check) && item != null && item.FromSaved)
                AddWorkspaceMatchControls(body, game, item);
            if (game.Stage==ReviewStage.Check && game.DiscoveryIncomplete && item!=null &&
                reviewSourceResult!=null && reviewSourceResult==lastAutomaticResult &&
                reviewSourceResult.CouldNotCheck.Any(x=>x.Key==game.Id) && RetryResultAction(item)==ResultAction.Retry)
                body.Children.Add(ActionButton("Retry scan for this game", "\uE721", ()=>StartAutomaticScan(game.Id)));
            if (game.Stage == ReviewStage.Check && !game.DiscoveryIncomplete && item != null)
            {
                body.Children.Add(Label("Check the current catalog record before applying changes.", 13, Muted));
                var actions = new WrapPanel {Margin = new Thickness(0, 7, 0, 0)};
                actions.Children.Add(ActionButton("Check again", "\uE721", () => PrepareWorkspaceFields(new List<ReviewGame> {game})));
                actions.Children.Add(ActionButton("Find another match", "\uE721", () => {
                    game.Stage = ReviewStage.Match;
                    game.Comparison = null;
                    game.Values = null;
                    RenderWorkspaceReview();
                }));
                body.Children.Add(actions);
            }
            if (item != null && game.Comparison != null && game.Snapshot != null &&
                (game.Stage == ReviewStage.Ready || game.Stage == ReviewStage.Check))
            {
                var customize = ActionButton("Customize fields…", "\uE70F", () => CustomizeWorkspaceReview(game, item));
                customize.HorizontalAlignment = HorizontalAlignment.Left;
                customize.Margin = new Thickness(0, 9, 0, 0);
                body.Children.Add(customize);
            }
            if (!String.IsNullOrWhiteSpace(game.Message))
            {
                if (game.Stage == ReviewStage.Complete) body.Children.Add(Label(game.Message, 13, Muted));
                else body.Children.Add(new Expander {Header = "Check details", Content = Label(game.Message, 13, Muted),
                    Foreground = Muted, Margin = new Thickness(0, 9, 0, 0)});
            }
            if (game.Stage == ReviewStage.Match) return body;
            AddReviewArtwork(body, game);
            if (game.Values.Title.Changes)
                AddReviewValueDetail(body, "Display title", game.Values.Title);
            foreach (var field in WorkspaceReviewMatrix.Columns.Where(f => game.Values[f.Key].Changes))
                AddReviewValueDetail(body, field.Value, game.Values[field.Key]);
            var other = new StackPanel {Margin = new Thickness(9, 0, 0, 0)};
            foreach (var field in WorkspaceReviewMatrix.Columns.Where(f => !game.Values[f.Key].Changes))
                AddReviewValueDetail(other, field.Value, game.Values[field.Key]);
            if (other.Children.Count != 0)
                body.Children.Add(new Expander {Header = game.Values.ChangeCount == 0 ? "Fields" : "Other fields",
                    Foreground = Text, Content = other, IsExpanded = game.Values.ChangeCount == 0,
                    Margin = new Thickness(0, 12, 0, 0)});
            return body;
        }

        private static void AddReviewValueDetail(StackPanel body, string field, WorkspaceReviewValue value)
        {
            var section = new StackPanel {Margin = new Thickness(0, 10, 0, 0)};
            var heading = Label(field + "  ·  " + value.State, 13, ReviewValueColor(value.Kind));
            heading.FontWeight = FontWeights.SemiBold;
            section.Children.Add(heading);
            if (value.Current != null) section.Children.Add(Label(
                value.Kind == WorkspaceReviewValueKind.Replace ? "Current  ·  " + value.Current : value.Current, 13, Muted));
            if (value.Proposed != null) section.Children.Add(Label(
                value.Kind == WorkspaceReviewValueKind.Replace ? "Proposed  ·  " + value.Proposed : value.Proposed, 13, Text));
            if (value.Note != null) section.Children.Add(Label(value.Note, 12, Muted));
            body.Children.Add(section);
        }

        private void AddReviewArtwork(StackPanel body, ReviewGame game)
        {
            Game local;
            knownGames.TryGetValue(game.Id, out local);
            var current = local == null ? "" : local.CoverImage;
            var existingBackground = local == null ? "" : local.BackgroundImage;
            var exact = game.Stage == ReviewStage.Ready ? game.Target.Exact : null;
            bool cover = exact != null && (game.CoverCell.Changes || game.IconCell.Changes);
            bool background = exact != null && game.BackgroundCell.Changes;
            if (String.IsNullOrWhiteSpace(current) && String.IsNullOrWhiteSpace(existingBackground) && !cover && !background)
                return;
            var art = new Expander {Header = "Artwork previews", Foreground = Text, Margin = new Thickness(0, 10, 0, 0)};
            art.Expanded += (s, e) => {
                if (art.Content != null) return;
                var rows = new StackPanel {Margin = new Thickness(9, 4, 0, 0)};
                var localImages = new WrapPanel();
                AddLocalReviewImage(localImages, "Playnite cover", current, 78);
                AddLocalReviewImage(localImages, "Playnite background", existingBackground, 177);
                if (localImages.Children.Count > 0) rows.Children.Add(localImages);
                if (cover || background)
                {
                    var proposals = new WrapPanel();
                    var preview = ActionButton("Load catalog images", "\uE91B", () => {
                        proposals.Children.Clear();
                        if (cover) AddCatalogReviewImage(proposals, "IGDB cover", exact.CoverImageId, "cover_big", 78);
                        if (background) AddCatalogReviewImage(proposals, "IGDB background", exact.ScreenshotImageId, "screenshot_med", 177);
                    });
                    preview.HorizontalAlignment = HorizontalAlignment.Left;
                    rows.Children.Add(preview);
                    rows.Children.Add(proposals);
                }
                art.Content = rows;
            };
            body.Children.Add(art);
        }

        private void AddLocalReviewImage(WrapPanel panel, string name, string id, int width)
        {
            if (String.IsNullOrWhiteSpace(id)) return;
            var image = ReviewImage(name, width);
            AddReviewImage(panel, name, ShowExisting(image, id, width * 2) ? (UIElement)image :
                Label("Local image unavailable", 12, Muted));
        }

        private static void AddCatalogReviewImage(WrapPanel panel, string name, string id, string size, int width)
        {
            var image = ReviewImage(name, width);
            var card = AddReviewImage(panel, name, image);
            Action unavailable = () => {
                card.Children.Remove(image);
                card.Children.Add(Label("Catalog image unavailable", 12, Muted));
            };
            image.ImageFailed += (s, e) => unavailable();
            try
            {
                image.Source = SuggestedArtworkImage(id, size, width * 2);
                if (image.Source == null) unavailable();
            }
            catch (Exception) { unavailable(); }
        }

        private static Image ReviewImage(string name, int width)
        {
            var image = new Image {Width = width, Height = 104, Stretch = Stretch.Uniform};
            System.Windows.Automation.AutomationProperties.SetName(image, name);
            return image;
        }

        private static StackPanel AddReviewImage(WrapPanel panel, string name, UIElement image)
        {
            var card = new StackPanel {Margin = new Thickness(0, 6, 12, 8)};
            card.Children.Add(Label(name, 12, Muted));
            card.Children.Add(image);
            panel.Children.Add(card);
            return card;
        }

        private static IEnumerable<CatalogGame> WorkspaceReviewLeads(ReviewGame game,CatalogInput input)
        {
            return game.ManualSearchLeads ? game.Leads : CatalogSmartResolver.ReviewReleaseLeads(input,game.Leads);
        }

        private void AddWorkspaceMatchControls(StackPanel body,ReviewGame game,LibraryWorkspaceItem item)
        {
            if (reviewState.HasDraft(item.GameId))
            {
                body.Children.Add(Label("Review this game's saved draft before changing its match.",13,Muted));
                body.Children.Add(ActionButton("Review draft…","\uE70F",()=>ShowMarkedPreview(game.Id)));
                return;
            }
            var local=ReviewRankingInput(knownGames[item.GameId]);
            bool mapped=CatalogCore.TargetPlatforms(local).Length>0;
            int excluded;
            var choices=DisplayCandidateRows(WorkspaceReviewLeads(game,local),local,new HashSet<long>(),out excluded,game.DiscoveryIncomplete,game.VerifiedLeadId);
            var options=new ComboBox {ItemsSource=choices,Height=ToolbarHeight,Background=Panel,
                Foreground=Text,BorderBrush=Stroke,DisplayMemberPath="ChoiceLabel",Margin=new Thickness(0,0,0,6)};
            System.Windows.Automation.AutomationProperties.SetName(options,"Catalog match");
            var use=ActionButton("Use this match","\uE8FB",()=>{
                var selection=options.SelectedItem as IdentityChoiceRow;
                if (selection!=null) ChooseWorkspaceMatch(game,item,selection.Record);
            },true);
            use.IsEnabled=false;
            var evidence=Label("",12,Muted);
            options.SelectionChanged+=(s,e)=>{
                use.IsEnabled=mapped && options.SelectedItem!=null;
                var selected=options.SelectedItem as IdentityChoiceRow;
                evidence.Text=selected==null ? "Choose a candidate to see its evidence." : selected.EvidenceLabel;
            };
            if (choices.Count==1)
            {
                var only=choices[0];
                body.Children.Add(Label(only.EvidenceLabel,12,Muted));
                var confirm=ActionButton("Confirm this match","\uE8FB",()=>ChooseWorkspaceMatch(game,item,only.Record),true);
                confirm.IsEnabled=mapped;
                body.Children.Add(confirm);
            }
            else if (choices.Count>1)
            {
                body.Children.Add(options);
                body.Children.Add(evidence);
                body.Children.Add(use);
                options.SelectedItem=choices.FirstOrDefault(c=>game.PendingChoice!=null && c.Record.Id==game.PendingChoice.Record.Id);
                if (options.SelectedItem==null) evidence.Text="Choose a candidate to see its evidence.";
            }
            var query=new TextBox {Text=game.SearchTerm ?? CatalogCore.DiscoveryTitle(item.Title,item.Platform),Height=ToolbarHeight,
                Background=Panel,Foreground=Text,BorderBrush=Stroke,VerticalContentAlignment=VerticalAlignment.Center,
                Padding=new Thickness(8,0,8,0),Margin=new Thickness(0,12,0,6)};
            System.Windows.Automation.AutomationProperties.SetName(query,"Search catalog by title or ID");
            body.Children.Add(query);
            var searchMatch=ActionButton("Search catalog","\uE721",()=>SearchWorkspaceMatch(game,item,query.Text));
            query.KeyDown+=(s,e)=>{if (e.Key==Key.Enter) {e.Handled=true;SearchWorkspaceMatch(game,item,query.Text);}};
            body.Children.Add(searchMatch);
            if (choices.Count==0 && !String.IsNullOrEmpty(item.CachedCatalogId))
                body.Children.Add(ActionButton("Check saved suggestion","\uE721",
                    ()=>SearchWorkspaceMatch(game,item,"id:"+item.CachedCatalogId)));
            if (!mapped) body.Children.Add(Label("Set a supported platform in Playnite before confirming a match.",13,Warning));
            else if (choices.Count==0 && game.Leads!=null)
                body.Children.Add(Label("No compatible candidate shown. Try another title or enter id: followed by the catalog number.",13,Muted));
        }

        private static List<IdentityChoiceRow> DisplayWorkspaceReviewLeads(ReviewGame game,CatalogInput input,out int omitted)
        {
            return DisplayCandidateRows(WorkspaceReviewLeads(game,input),input,new HashSet<long>(),out omitted,
                game.DiscoveryIncomplete,game.VerifiedLeadId);
        }

        private void RefreshReviewChoices(ReviewGame game)
        {
            long pending=game.PendingChoice==null ? 0 : game.PendingChoice.Record.Id;
            var item=ReviewLibraryGame(game.Id);
            Game local;
            int omitted;
            var choices=(game.Stage==ReviewStage.Match || game.Stage==ReviewStage.Check && game.DiscoveryIncomplete) &&
                item!=null && item.FromSaved && !reviewState.HasDraft(game.Id) && knownGames.TryGetValue(game.Id,out local) && local!=null
                ? DisplayWorkspaceReviewLeads(game,ReviewRankingInput(local),out omitted) : new List<IdentityChoiceRow>();
            if (game.Choices!=null && game.Choices.Count==choices.Count && game.Choices.Zip(choices,
                (old,next)=>Object.ReferenceEquals(old.Record,next.Record) && old.EvidenceLabel==next.EvidenceLabel && old.DecisionDetail==next.DecisionDetail && old.IsSuggested==next.IsSuggested).All(x=>x)) return;
            game.Choices=choices;
            game.PendingChoice=choices.FirstOrDefault(c=>c.Record.Id==pending);
        }

        private void SetHighlightedInclusion(bool include)
        {
            if (BusyForNavigation() || reviewDetailOpen) return;
            foreach (var game in reviewGrid.SelectedItems.OfType<ReviewGame>().Where(g=>g.CanInclude).ToList()) game.Included=include;
            ReviewInclusionChanged();
        }

        private bool CanDiscoverReviewChoice(ReviewGame game)
        {
            var item=ReviewLibraryGame(game.Id);
            return (game.Stage==ReviewStage.Match || game.DiscoveryIncomplete && game.Stage==ReviewStage.Check) &&
                !game.NoCompatibleMatch && !reviewState.HasDraft(game.Id) && item!=null && item.FromSaved;
        }

        private void FindHighlightedChoices()
        {
            if (BusyForNavigation() || reviewDetailOpen || reviewView==ReviewView.Selected) return;
            FindReviewChoices(reviewGrid.SelectedItems.OfType<ReviewGame>().Where(g=>g.PendingChoice==null && CanDiscoverReviewChoice(g)).ToList(),null);
        }

        private void FindReviewChoices(List<ReviewGame> games,List<ReviewGame> suggestScope)
        {
            if (games.Count==0) return;
            var snapshots=new Dictionary<Guid,WorkspaceNativeApprovedSnapshot>();
            var inputs=new List<CatalogInput>();
            CatalogCredentialData credentials;
            try
            {
                credentials=IdentityCredentials();
                foreach(var game in games)
                {
                    CurrentIdentityInput(ReviewLibraryGame(game.Id));
                    var local=api.Database.Games[game.Id];
                    inputs.Add(ReviewRankingInput(local));
                    snapshots.Add(game.Id,WorkspaceNativeApprovedSnapshot.Capture(local));
                }
            }
            catch(Exception ex) {reviewFeedback.Text=ex.Message;return;}
            var service=new WorkspaceIdentityReview(dataPath);
            RunWorkspaceReviewCheck("Finding choices for "+games.Count+" games…",token=>
                service.DiscoverChoices(inputs,credentials.ClientId,credentials.ClientSecret,token),results=>{
                int checkedCount=0;
                foreach(var game in games)
                {
                    CatalogMatch match;
                    if (!results.TryGetValue(game.Id,out match)) continue;
                    if (!snapshots[game.Id].Matches(api.Database.Games[game.Id]))
                    {
                        game.Leads=null;game.PendingChoice=null;game.Choices=null;
                        RequireWorkspaceRecheck(game,"The game changed. Return to the library and scan again.");continue;
                    }
                    // Do not erase usable leads or an explicit pending selection on a partial response.
                    if (match.ReviewLeads!=null && match.ReviewLeads.Count>0 || !match.ProviderCheckIncomplete && !match.LookupLimited)
                    {
                        game.Leads=match.ReviewLeads;
                        game.ManualSearchLeads=false;
                        game.PendingChoice=null;
                    }
                    game.Message=match.Reason;
                    game.NoCompatibleMatch=match.NoCompatibleMatch;
                    game.VerifiedLeadId=CatalogCore.CanAutoPlan(match) ? match.Game.Id : 0;
                    game.DiscoveryIncomplete=match.LookupLimited || match.ProviderCheckIncomplete;
                    game.Stage=game.DiscoveryIncomplete ? ReviewStage.Check : ReviewStage.Match;
                    game.Values=null;
                    checkedCount++;
                }
                if (suggestScope!=null)
                {
                    // Only returned, unchanged rows can contribute fresh suggestions.
                    foreach(var game in games) {game.ChoiceChanged=null;RefreshReviewChoices(game);}
                    ChooseSupportedSuggestions(suggestScope);
                    foreach(var game in suggestScope.Where(g=>!games.Contains(g) || results.ContainsKey(g.Id))) game.SuggestionChecked=true;
                    reviewMessage=checkedCount+" of "+games.Count+" lookups returned. "+SuggestionSummary(suggestScope);
                }
                else reviewMessage=checkedCount+" of "+games.Count+" checked. Select the intended identities before saving.";
            });
        }

        private void ChooseSupportedSuggestions(List<ReviewGame> games)
        {
            foreach (var game in games.Where(g=>g.CanChoose && g.PendingChoice==null))
            {
                var option=game.Choices.FirstOrDefault(c=>c.IsSuggested);
                if (option!=null) game.PendingChoice=option;
            }
        }

        private static string SuggestionSummary(List<ReviewGame> games)
        {
            var unresolved=games.Where(g=>g.Stage==ReviewStage.Match || g.Stage==ReviewStage.Check && g.DiscoveryIncomplete).ToList();
            int chosen=unresolved.Count(g=>g.PendingChoice!=null);
            int manual=unresolved.Count(g=>g.PendingChoice==null && g.CanChoose);
            int missing=unresolved.Count-chosen-manual;
            return chosen+" choices ready for confirmation · "+manual+" need a decision · "+missing+
                " need discovery. This search did not save identities or import metadata.";
        }

        private void SuggestHighlightedChoices()
        {
            if (BusyForNavigation() || reviewDetailOpen || reviewView==ReviewView.Selected) return;
            var games=reviewGrid.SelectedItems.OfType<ReviewGame>().ToList();
            ChooseSupportedSuggestions(games);
            // Reuse existing evidence; only investigate absent or incomplete leads.
            // Explicit choices are never replaced by this action.
            var discover=games.Where(g=>g.PendingChoice==null && CanDiscoverReviewChoice(g) &&
                (!g.CanChoose || g.DiscoveryIncomplete)).ToList();
            if (discover.Count>0) {FindReviewChoices(discover,games);return;}
            foreach(var game in games) game.SuggestionChecked=true;
            reviewMessage=SuggestionSummary(games);
            reviewFeedback.Text=reviewMessage;
            UpdateWorkspaceReviewActions();
        }

        private List<ReviewGame> ShownSuggestions()
        {
            return shownReviewGames.Where(g=>g.CanChoose && !g.DiscoveryIncomplete && g.PendingChoice==null &&
                g.Choices.Any(c=>c.IsSuggested)).ToList();
        }

        private void ConfirmShownSuggestions()
        {
            if (BusyForNavigation() || reviewDetailOpen || reviewView==ReviewView.Selected) return;
            var games=ShownSuggestions();
            if (games.Count>0) ConfirmWorkspaceChoices(games,games.ToDictionary(g=>g.Id,g=>g.Choices.Single(c=>c.IsSuggested).Record));
        }

        private void ConfirmHighlightedChoices()
        {
            if (BusyForNavigation() || reviewDetailOpen || reviewView==ReviewView.Selected) return;
            var games=reviewGrid.SelectedItems.OfType<ReviewGame>().Where(g=>g.CanChoose && g.PendingChoice!=null).ToList();
            if (games.Count==0) return;
            ConfirmWorkspaceChoices(games,games.ToDictionary(g=>g.Id,g=>g.PendingChoice.Record));
        }

        private void ConfirmWorkspaceChoices(List<ReviewGame> games,Dictionary<Guid,CatalogGame> chosen)
        {
            if (BusyForNavigation() || games.Count==0 || games.Count>WorkspaceReviewHandoff.MaximumSelectedGames) return;
            var expected=new Dictionary<Guid,LibraryWorkspaceItem>();
            var snapshots=new Dictionary<Guid,WorkspaceNativeApprovedSnapshot>();
            CatalogCredentialData credentials;
            try
            {
                credentials=IdentityCredentials();
                foreach (var game in games)
                {
                    var item=ReviewLibraryGame(game.Id);
                    var input=CurrentIdentityInput(item);
                    if (reviewState.HasDraft(game.Id) || WorkspaceIdentityRules.CandidatePlatform(input,chosen[game.Id])==IdentityPlatformFit.Incompatible)
                        throw new InvalidOperationException("A selected game has a saved draft or incompatible match. Inspect it first.");
                    expected.Add(game.Id,item);
                    snapshots.Add(game.Id,WorkspaceNativeApprovedSnapshot.Capture(api.Database.Games[game.Id]));
                }
            }
            catch (Exception ex) {reviewFeedback.Text=ex.Message;return;}
            var service=new WorkspaceIdentityReview(dataPath);
            RunWorkspaceReviewCheck("Checking "+games.Count+" chosen matches…",token=>{
                var exact=new Dictionary<long,CatalogGame>();
                service.ReadFieldPages(chosen.Values.Select(c=>c.Id),credentials.ClientId,credentials.ClientSecret,token,
                    (page,rows)=>{foreach(var row in rows) exact.Add(row.Key,row.Value);});
                return exact;
            },exact=>{
                var accepted=new List<ReviewGame>();
                foreach(var game in games)
                {
                    try
                    {
                        var item=expected[game.Id];
                        var current=CurrentIdentityInput(item);
                        if (!snapshots[game.Id].Matches(api.Database.Games[game.Id]) || reviewState.HasDraft(game.Id))
                            throw new InvalidOperationException("The game or its draft changed. Inspect it again.");
                        var candidate=chosen[game.Id];
                        CatalogGame record;
                        exact.TryGetValue(candidate.Id,out record);
                        var problem=WorkspaceIdentityRules.ExactConflict(current,candidate.Id,candidate.Name,record);
                        if (problem!=null)
                        {
                            if (WorkspaceIdentityRules.CandidatePlatform(current,record)==IdentityPlatformFit.Incompatible)
                                game.Leads=(game.Leads??new List<CatalogGame>()).Where(g=>g.Id!=candidate.Id).ToList();
                            throw new InvalidOperationException(problem);
                        }
                        service.StageChoice(current,item.CachedCatalogId,item.CachedCatalogName,record,item.StaleChoiceKey,true);
                        game.DiscoveryIncomplete=false;
                        game.NoCompatibleMatch=false;
                        game.VerifiedLeadId=0;
                        game.PendingChoice=null;
                        game.Stage=ReviewStage.Check;
                        game.Comparison=null;game.Values=null;game.Included=false;
                        accepted.Add(game);
                    }
                    catch(Exception ex) {game.Message=ex.Message;game.PendingChoice=null;}
                }
                SafeReload();
                var cache=LoadReviewCache();
                foreach(var game in accepted)
                {
                    try {BindWorkspaceFields(game,ReviewLibraryGame(game.Id),exact[chosen[game.Id].Id],cache);}
                    catch(Exception ex) {RequireWorkspaceRecheck(game,ex.Message);}
                }
                int ready=accepted.Count(g=>g.Stage==ReviewStage.Ready);
                int complete=accepted.Count(g=>g.Stage==ReviewStage.Complete);
                int outstanding=reviewGames.Count(g=>g.Stage==ReviewStage.Check || g.Stage==ReviewStage.Match);
                reviewMessage=WorkspaceReviewMatrix.ConfirmationSummary(games.Count,accepted.Count,ready,complete,outstanding);
                if (accepted.Count>0) reviewDetailOpen=false;
                if (ready>0)
                {
                    reviewView=ReviewView.Ready;
                    reviewQuery="";
                    reviewFocus=accepted.First(g=>g.Stage==ReviewStage.Ready).Id;
                }
            });
        }

        private void SearchWorkspaceMatch(ReviewGame game,LibraryWorkspaceItem item,string query)
        {
            if (BusyForNavigation()) return;
            query=(query??"").Trim();
            game.SearchTerm=query;
            var service=new WorkspaceIdentityReview(dataPath);
            CatalogInput input;
            CatalogCredentialData credentials;
            try {input=CurrentIdentityInput(item);credentials=IdentityCredentials();}
            catch (Exception ex) {reviewFeedback.Text=ex.Message;return;}
            long id=0;
            bool exact=query.StartsWith("id:",StringComparison.OrdinalIgnoreCase);
            if (exact ? !Int64.TryParse(query.Substring(3).Trim(),out id) || id<=0 : !WorkspaceIdentityRules.ValidSearch(query))
            {reviewFeedback.Text="Enter a game title or id: followed by a positive catalog number.";return;}
            RunWorkspaceReviewCheck("Searching the catalog…",token=>exact ?
                new List<CatalogGame>{service.FetchExact(id,credentials.ClientId,credentials.ClientSecret,token)} :
                service.Search(query,input,credentials.ClientId,credentials.ClientSecret,token),choices=>{
                game.Leads=choices;
                game.ManualSearchLeads=true;
                game.VerifiedLeadId=0;
                game.NoCompatibleMatch=false;
                game.PendingChoice=null;
                reviewMessage=null;
            });
        }

        private void ChooseWorkspaceMatch(ReviewGame game,LibraryWorkspaceItem item,CatalogGame candidate)
        {
            if (BusyForNavigation() || item==null || candidate==null || reviewState.HasDraft(item.GameId)) return;
            ConfirmWorkspaceChoices(new List<ReviewGame>{game},new Dictionary<Guid,CatalogGame>{{game.Id,candidate}});
        }

        private void RunWorkspaceReviewCheck<T>(string waiting,Func<CancellationToken,T> work,Action<T> success)
        {
            var token=reviewState.BatchFields.Start();
            reviewFeedback.Text=waiting;
            UpdateWorkspaceReviewActions();
            Task.Run(()=>{
                T result=default(T);
                string error=null;
                try {result=work(token);}
                catch (OperationCanceledException) {error="Catalog check canceled.";}
                catch (Exception ex) {error=ex.Message;}
                window.Dispatcher.BeginInvoke(new Action(()=>{
                    reviewState.BatchFields.Complete();
                    if (!window.IsVisible) return;
                    if (token.IsCancellationRequested)
                        reviewMessage="Catalog check canceled.";
                    else if (error!=null)
                        reviewMessage=error;
                    else
                    {
                        try {success(result);}
                        catch (Exception ex) {reviewMessage=ex.Message;}
                    }
                    RenderWorkspaceReview();
                }));
            });
        }

        private void PrepareWorkspaceFields(List<ReviewGame> games)
        {
            if (games.Count==0 || BusyForNavigation()) return;
            CatalogCredentialData credentials;
            var requests=new Dictionary<Guid,long>();
            var snapshots=new Dictionary<Guid,WorkspaceNativeApprovedSnapshot>();
            try
            {
                credentials=IdentityCredentials();
                foreach (var game in games)
                {
                    var row=ReviewLibraryGame(game.Id);
                    long id;
                    if (NativeIdentityReady(row) && Int64.TryParse(row.CachedCatalogId,out id) && id>0)
                    {
                        requests.Add(game.Id,id);
                        snapshots.Add(game.Id,WorkspaceNativeApprovedSnapshot.Capture(api.Database.Games[game.Id]));
                    }
                    else
                    {
                        game.Stage=ReviewStage.Match;
                        game.DiscoveryIncomplete=false;
                        game.Included=false;
                        game.Comparison=null;
                        game.Values=null;
                        game.Message="Verify the catalog match before checking fields.";
                    }
                }
            }
            catch (Exception ex) {reviewFeedback.Text=ex.Message;return;}
            if (requests.Count==0) {RenderWorkspaceReview();return;}
            var service=new WorkspaceIdentityReview(dataPath);
            RunWorkspaceReviewCheck("Checking available metadata for "+requests.Count+" games…",token=>{
                var records=new Dictionary<long,CatalogGame>();
                service.ReadFieldPages(requests.Values,credentials.ClientId,credentials.ClientSecret,token,
                    (page,rows)=>{foreach (var row in rows) records.Add(row.Key,row.Value);});
                return records;
            },records=>{
                var cache=LoadReviewCache();
                var targets=new WorkspaceReviewHandoff(requests.Keys);
                var plans=BuildWorkspaceReviewPlan(targets).ToDictionary(x=>x.GameId);
                foreach (var game in games.Where(g=>requests.ContainsKey(g.Id)))
                {
                    try
                    {
                        CatalogGame exact;
                        records.TryGetValue(requests[game.Id],out exact);
                        if (!snapshots[game.Id].Matches(api.Database.Games[game.Id]))
                            throw new InvalidOperationException("The game changed in Playnite. Check it again.");
                        BindWorkspaceFields(game,ReviewLibraryGame(game.Id),exact,cache,plans[game.Id]);
                    }
                    catch (Exception ex) {
                        if (game.Stage == ReviewStage.Match) game.Message = ex.Message;
                        else RequireWorkspaceRecheck(game, ex.Message);
                    }
                }
                reviewMessage=null;
            });
        }

        private void BindWorkspaceFields(ReviewGame game,LibraryWorkspaceItem row,CatalogGame exact,
            CatalogScanCache cache, WorkspaceBatchReviewRow plan=null)
        {
            if (!NativeIdentityReady(row)) throw new InvalidOperationException("The saved match needs verification.");
            var input=CurrentIdentityInput(row);
            var checkedLookup=ConfirmUnchangedLookup(input,row.CachedCatalogId,row.CachedCatalogName,cache,row.CachedScannedUtc);
            long id=Int64.Parse(row.CachedCatalogId,CultureInfo.InvariantCulture);
            string conflict=WorkspaceIdentityRules.ExactConflict(input,id,row.CachedCatalogName,exact);
            if (conflict!=null)
            {
                if (WorkspaceIdentityRules.HasComparableIdentity(exact,id))
                {
                    cache.ReplaceCheckedIdentity(input,checkedLookup,
                        WorkspaceRefreshPolicy.RejectIdentity(input,checkedLookup,conflict),DateTime.UtcNow,CancellationToken.None);
                    game.Stage=ReviewStage.Match;
                    game.Included=false;
                    game.Comparison=null;
                    game.Values=null;
                    game.Leads=null;
                    reviewState.ForgetStrict(game.Id);
                    SafeReload();
                }
                throw new InvalidOperationException(conflict);
            }
            if (!row.IdentityConfirmed && !checkedLookup.MatchesProviderFacts(input,exact))
                throw new InvalidOperationException("The catalog evidence changed. Scan this game again.");
            var comparison=WorkspaceLiveComparison.Build(input,exact,id,row.CachedCatalogName);
            var draft=CurrentDraft(row);
            bool wasReady=game.Stage==ReviewStage.Ready;
            var target=WorkspaceBatchLivePreflight.Capture(input,id,exact.Name,draft==null ? null : draft.Draft);
            target.Exact=exact;
            target.CacheTimestamp=row.CachedScannedUtc;
            target.Proof=reviewState.Proof(game.Id);
            game.Plan=plan ?? BuildWorkspaceReviewPlan(new WorkspaceReviewHandoff(new[]{game.Id})).Single();
            game.Target=target;
            game.Comparison=comparison;
            game.Fields=WorkspaceBatchLivePreflight.PrepareFieldRows(game.Plan,target,comparison);
            game.Snapshot=WorkspaceNativeApprovedSnapshot.Capture(api.Database.Games[game.Id]);
            game.Values = null;
            if (String.IsNullOrWhiteSpace(game.Plan.TargetTitle))
            {
                game.Stage=ReviewStage.Check;
                game.Included=false;
                game.Message="Edit the proposed display title before applying.";
                return;
            }
            bool changes=game.Plan.TargetTitle!=input.Name || game.Plan.AvailableFields.Length>0 ||
                WorkspaceReviewMatrix.CustomDescriptionChanges(target.Draft, game.Snapshot.Description);
            game.Stage=changes ? ReviewStage.Ready : comparison.IncompleteMask!=0 ? ReviewStage.Check : ReviewStage.Complete;
            game.Included=changes && (!wasReady || game.Included);
            game.Message=comparison.IncompleteMask!=0 ? "Some fields are unavailable. "+comparison.UnavailableFields :
                changes ? null : "Nothing to apply";
            if (!changes && target.Draft==null)
            {
                cache.SaveExactAvailability(input,checkedLookup,comparison,DateTime.UtcNow,CancellationToken.None);
                if (game.Stage==ReviewStage.Complete && reviewSourceResult!=null &&
                    reviewSourceResult==lastAutomaticResult) completedInReview.Add(game.Id);
            }
        }

        private static void RequireWorkspaceRecheck(ReviewGame game, string message)
        {
            game.Stage = ReviewStage.Check;
            game.Included = false;
            game.Comparison = null;
            game.Values = null;
            game.Message = message;
        }

        private void ToggleReviewedField(ReviewGame game,string field)
        {
            if (game==null || BusyForNavigation() || reviewDetailOpen || game.Updated || game.Snapshot==null ||
                (game.Stage!=ReviewStage.Ready && game.Stage!=ReviewStage.Complete) ||
                !WorkspaceDraftPolicy.MayInclude(game.Comparison,field)) return;
            bool included=game.Included;
            var previousStage=game.Stage;
            reviewBackup.IsChecked=false;
            try
            {
                var item=ReviewLibraryGame(game.Id);
                if (!game.Snapshot.Matches(api.Database.Games[game.Id]))
                    throw new InvalidOperationException("Playnite changed. Recheck the game before editing.");
                var input=CurrentIdentityInput(item);
                var cache=LoadReviewCache();
                ConfirmUnchangedLookup(input,item.CachedCatalogId,item.CachedCatalogName,cache,game.Target.CacheTimestamp);
                var existing=CurrentDraft(item);
                var draft=existing==null ? WorkspaceDraftPolicy.New(input,game.Comparison) : existing.Draft.Copy();
                if (!WorkspaceBatchLivePreflight.SameDraft(existing==null ? null : existing.Draft,game.Target.Draft))
                    throw new InvalidOperationException("The field draft changed. Reopen the comparison.");
                if (field=="Description" && draft.CustomDescriptionEnabled) return;
                bool enable=!WorkspaceDraftPolicy.Included(draft,field);
                WorkspaceDraftPolicy.SetIncluded(draft,field,enable);
                var library=api.Database.Games.Where(g=>g!=null).Select(g=>Tuple.Create(g.Id,g.Name,
                    CatalogCore.PlatformLabel(g.Platforms==null ? null : g.Platforms.Select(p=>p.Name))));
                reviewState.SaveDraft(game.Id,WorkspaceDraftPolicy.Save(input,game.Comparison,draft,library));
                BindWorkspaceFields(game,item,game.Target.Exact,cache);
                game.Included=included && game.Stage==ReviewStage.Ready;
                reviewMessage=game.Name+" · "+field+(enable ? " included." : " excluded.");
            }
            catch (Exception ex) {RequireWorkspaceRecheck(game,ex.Message);reviewMessage=ex.Message;}
            RefreshReviewValues(game);
            game.RefreshCells();
            reviewFeedback.Text=reviewMessage;
            if (previousStage!=game.Stage && reviewView!=ReviewView.All) UpdateReviewRows();
            else UpdateWorkspaceReviewActions();
        }

        private void CustomizeWorkspaceReview(ReviewGame game,LibraryWorkspaceItem item)
        {
            if (BusyForNavigation() || game.Comparison == null || game.Snapshot == null) return;
            try
            {
                if (!game.Snapshot.Matches(api.Database.Games[game.Id]))
                    throw new InvalidOperationException("The game changed. Check it again.");
                reviewState.LiveFields=game.Comparison;
                EditWorkspaceDraft(item);
                if (!game.Snapshot.Matches(api.Database.Games[game.Id]))
                    throw new InvalidOperationException("The game changed. Check it again.");
                BindWorkspaceFields(game,item,game.Target.Exact,LoadReviewCache());
            }
            catch (Exception ex) {
                if (game.Stage == ReviewStage.Match) game.Message = ex.Message;
                else RequireWorkspaceRecheck(game, ex.Message);
            }
            RefreshReviewValues(game);
            game.RefreshCells();
            reviewBackup.IsChecked=false;
            UpdateReviewRows();
            ShowReviewInspector(shownReviewGames.Contains(game) ? game : null);
        }

        private void ApplyWorkspaceReview()
        {
            if (BusyForNavigation() || reviewDetailOpen) return;
            if (reviewView != ReviewView.Selected)
            {
                reviewMessage = "Review the included games and fields, then acknowledge the backup and apply.";
                reviewFeedback.Text = reviewMessage;
                reviewScope.SelectedIndex = (int)ReviewView.Selected;
                reviewGrid.Focus();
                return;
            }
            if (reviewBackup.IsChecked!=true) return;
            var selected = SelectedWorkspaceChanges();
            if (selected.Count == 0 || !new HashSet<ReviewGame>(selected).SetEquals(reviewGrid.Items.Cast<ReviewGame>())) return;
            var stale = selected.Where(g=>!g.Snapshot.Matches(api.Database.Games[g.Id])).ToList();
            if (stale.Count > 0)
            {
                foreach (var game in stale) RequireWorkspaceRecheck(game, "The game changed in Playnite. Check its fields again.");
                reviewFocus = stale[0].Id;
                reviewView = ReviewView.Checks;
                reviewQuery = "";
                reviewMessage = "Some games changed since review. Check those games again before applying.";
                SafeReload();
                RenderWorkspaceReview();
                return;
            }
            StartNativeConfirmedBatch(selected.Select(g=>ReviewLibraryGame(g.Id)).ToList(),
                selected.Select(g=>g.Plan).ToList(),window,reviewFeedback,selected.ToDictionary(g=>g.Id,g=>g.Target),
                selected.ToDictionary(g=>g.Id,g=>g.Fields),()=>reviewBackup.IsChecked==true, result=>{
                foreach (var game in selected)
                {
                    string problem;
                    bool updated = result.AppliedGameIds.Contains(game.Id);
                    if (result.Unfinished.TryGetValue(game.Id, out problem))
                    {
                        RequireWorkspaceRecheck(game, updated ? "Updated in Playnite · " + problem : problem);
                    }
                    else if (result.ProcessedGameIds.Contains(game.Id))
                    {
                        game.Stage=ReviewStage.Complete;
                        game.Included=false;
                        game.Updated = updated;
                        game.Comparison = game.Updated ? null : game.Comparison;
                        game.Values = null;
                        game.Message=game.Updated ? "Updated in Playnite" : "Nothing to apply";
                        if (reviewSourceResult!=null && reviewSourceResult==lastAutomaticResult) completedInReview.Add(game.Id);
                    }
                }
                reviewView = ReviewView.All;
                reviewQuery = "";
                int notAttempted = result.Total - result.Applied - result.Skipped - result.Failed;
                reviewMessage=result.Applied+" updated · "+result.Skipped+" with no changes"+
                    (result.Failed>0 ? " · "+result.Failed+" incomplete" : "")+
                    (result.ArtworkWarnings.Count>0 ? " · "+result.ArtworkWarnings.Count+" with artwork unavailable" : "")+
                    (notAttempted>0 ? " · "+notAttempted+" not attempted" : "")+
                    (result.Canceled ? ". Stopped at your request." : "")+
                    (result.Failure==null ? "" : ". Update stopped. Open History to inspect recovery.");
                SafeReload();
                RenderWorkspaceReview();
            });
            UpdateWorkspaceReviewActions();
        }
    }
}
