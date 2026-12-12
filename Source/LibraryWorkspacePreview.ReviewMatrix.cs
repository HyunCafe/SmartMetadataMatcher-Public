using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    internal sealed partial class LibraryWorkspacePreview
    {
        private enum ReviewView { All, Ready, Selected, Matches, Checks, Complete }
        private enum ReviewColumns { Details, Artwork, All }

        private ReviewView reviewView;
        private ReviewColumns reviewColumns;
        private bool reviewDetailOpen;
        private string reviewQuery = "";
        private DataGrid reviewGrid;
        private ComboBox reviewScope;
        private Button reviewInspect, reviewConfirmChoices, reviewShownSuggestions, reviewSuggest, reviewDone;
        private readonly HashSet<Guid> reviewHighlights = new HashSet<Guid>();
        private bool restoringReviewHighlights;
        private CheckBox reviewShownCheck;
        private Grid reviewToolbar;
        private Border reviewSheet, reviewShade;
        private TextBlock reviewCount, reviewEmpty, reviewNext;
        private TextBox reviewSearch;
        private Grid reviewSearchBox;
        private List<ReviewGame> shownReviewGames;

        private List<ReviewGame> SelectedWorkspaceChanges()
        {
            return reviewGames.Where(g => g.Stage == ReviewStage.Ready && g.Included).ToList();
        }

        private void RenderWorkspaceReview()
        {
            if (reviewGames == null || !window.IsVisible) return;
            Guid inspected = reviewDetailOpen ? reviewFocus : Guid.Empty;
            foreach (var game in reviewGames)
            {
                if (game.Values == null) RefreshReviewValues(game);
                game.SelectionChanged = ReviewInclusionChanged;
                game.ChoiceChanged=null;
                RefreshReviewChoices(game);
                game.ChoiceChanged=UpdateWorkspaceReviewActions;
            }
            var root = new DockPanel();
            var heading = new DockPanel {Margin = new Thickness(2, 1, 0, 12)};
            var back = ActionButton(reviewSourceResult != null ? "Scan results" : "Library", "\uE76B", () => {
                if (BusyForNavigation()) return;
                if (reviewSourceResult != null) ShowLastAutomaticResult(); else ShowLibraryView();
            });
            DockPanel.SetDock(back, Dock.Right);
            heading.Children.Add(back);
            var headingText = new StackPanel();
            var title = Label("Review metadata", 23, Text);
            title.FontWeight = FontWeights.SemiBold;
            headingText.Children.Add(title);
            var groups = new[] {
                Tuple.Create(ReviewStage.Ready, "ready"), Tuple.Create(ReviewStage.Match, "need a match"),
                Tuple.Create(ReviewStage.Check, "to check"), Tuple.Create(ReviewStage.Complete, "finished")
            };
            headingText.Children.Add(Label(reviewGames.Count + " games  ·  " + String.Join("  ·  ",
                groups.Select(g => new {Count = reviewGames.Count(x => x.Stage == g.Item1), Label = g.Item2})
                      .Where(g => g.Count > 0).Select(g => g.Count + " " + g.Label)), 13, Muted));
            heading.Children.Add(headingText);
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);

            reviewToolbar = BuildReviewToolbar();
            DockPanel.SetDock(reviewToolbar, Dock.Top);
            root.Children.Add(reviewToolbar);

            var footer = BuildReviewFooter();
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            reviewGrid = BuildReviewGrid();
            reviewBody = new Grid();
            reviewBody.Children.Add(reviewGrid);
            reviewEmpty = Label("", 15, Muted);
            reviewEmpty.HorizontalAlignment = HorizontalAlignment.Center;
            reviewEmpty.TextAlignment = TextAlignment.Center;
            reviewEmpty.IsHitTestVisible = false;
            reviewBody.Children.Add(reviewEmpty);
            reviewShade = new Border {Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(184, 7, 13, 25)),
                Visibility = Visibility.Collapsed};
            reviewBody.Children.Add(reviewShade);
            reviewSheet = Frame(PanelRaised, Stroke, new Thickness(14));
            reviewSheet.MaxWidth = 545;
            reviewSheet.HorizontalAlignment = HorizontalAlignment.Right;
            reviewSheet.Visibility = Visibility.Collapsed;
            reviewBody.Children.Add(reviewSheet);
            root.Children.Add(reviewBody);

            root.PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape && reviewDetailOpen && !BusyForNavigation())
                {
                    e.Handled = true;
                    ShowReviewInspector(null);
                }
            };
            scanResultView.Child = root;
            ShowingWorkspaceReview = true;
            scanResultView.Visibility = Visibility.Visible;
            workspaceColumns.Visibility = Visibility.Collapsed;
            libraryFilterRow.Visibility = Visibility.Collapsed;
            UpdateReviewRows();
            UpdateScanControls();
            UpdateWorkspaceReviewActions();
            if (reviewDetailOpen) ShowReviewInspector(shownReviewGames.FirstOrDefault(g => g.Id == inspected));
            else reviewGrid.Focus();
        }

        private Grid BuildReviewToolbar()
        {
            var toolbar = new Grid {Margin = new Thickness(0, 0, 0, 9)};
            toolbar.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(1, GridUnitType.Star)});
            for (int i = 0; i < 3; i++) toolbar.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            reviewSearch = new TextBox {Text = reviewQuery, Height = ToolbarHeight, FontSize = 13,
                MinWidth = 115, Foreground = Text, Background = Panel, BorderBrush = Stroke,
                VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(9, 0, 9, 0)};
            AutomationProperties.SetName(reviewSearch, "Find a game in this review");
            var searchHint = Label("Find a game", 13, Muted);
            searchHint.Margin = new Thickness(10, 0, 0, 0);
            searchHint.IsHitTestVisible = false;
            reviewSearchBox = new Grid {Margin = new Thickness(0, 0, 8, 0)};
            reviewSearchBox.Children.Add(reviewSearch);
            reviewSearchBox.Children.Add(searchHint);
            searchHint.Visibility = String.IsNullOrEmpty(reviewQuery) ? Visibility.Visible : Visibility.Collapsed;
            toolbar.Children.Add(reviewSearchBox);
            reviewSearch.TextChanged += (s, e) => {
                reviewQuery = reviewSearch.Text.Trim();
                searchHint.Visibility = reviewSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                UpdateReviewRows();
            };
            reviewScope = ReviewPicker("Games to show", 151,
                "All games", "Ready to apply", "Included changes", "Need a match", "Need a check", "Finished");
            reviewScope.SelectedIndex = (int)reviewView;
            Grid.SetColumn(reviewScope, 1);
            toolbar.Children.Add(reviewScope);
            reviewScope.SelectionChanged += (s, e) => {
                if (reviewScope.SelectedIndex < 0) return;
                reviewView = (ReviewView)reviewScope.SelectedIndex;
                reviewBackup.IsChecked = false;
                UpdateReviewRows();
            };
            var columns = ReviewPicker("Metadata columns", 154, "Game details", "Artwork & text", "All fields");
            columns.SelectedIndex = (int)reviewColumns;
            columns.SelectionChanged += (s, e) => {
                if (columns.SelectedIndex < 0) return;
                reviewColumns = (ReviewColumns)columns.SelectedIndex;
                // Clear the prior horizontal offset when the column set changes.
                ShowReviewColumns();
                if (reviewGrid.SelectedItem != null)
                    reviewGrid.ScrollIntoView(reviewGrid.SelectedItem, reviewGrid.Columns[2]);
            };
            Grid.SetColumn(columns, 2);
            toolbar.Children.Add(columns);
            reviewInspect = ActionButton("Inspect game", "\uE946", () => ShowReviewInspector(reviewGrid.SelectedItem as ReviewGame));
            Grid.SetColumn(reviewInspect, 3);
            toolbar.Children.Add(reviewInspect);
            return toolbar;
        }

        private static ComboBox ReviewPicker(string name, double width, params string[] labels)
        {
            var picker = new ComboBox {Width = width, Height = ToolbarHeight, FontSize = 13,
                Foreground = Text, Background = PanelRaised, BorderBrush = Stroke, Margin = new Thickness(0, 0, 8, 0)};
            AutomationProperties.SetName(picker, name);
            foreach (var label in labels) picker.Items.Add(label);
            return picker;
        }

        private StackPanel BuildReviewFooter()
        {
            var footer = new StackPanel {Margin = new Thickness(2, 7, 0, 0)};
            var guide = Label("+ Add     → Replace     = Keep     |     Ctrl/Shift: highlight games for matching", 12, Muted);
            guide.ToolTip = "For a replacement, the first line is the current value and the arrow points to the proposed value.";
            footer.Children.Add(guide);
            reviewNext = Label("", 13, Text);
            reviewNext.FontWeight = FontWeights.SemiBold;
            reviewNext.Margin = new Thickness(0, 5, 0, 2);
            AutomationProperties.SetName(reviewNext, "Next step in metadata review");
            footer.Children.Add(reviewNext);
            var backupHelp=BackupHelp();
            backupHelp.Visibility=Visibility.Collapsed;
            footer.Children.Add(backupHelp);
            reviewFeedback = Label(reviewMessage ?? "", 13, Text);
            AutomationProperties.SetName(reviewFeedback, "Review progress and results");
            footer.Children.Add(new ScrollViewer {Content = reviewFeedback, MaxHeight = 52,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto});
            var actionBar = new DockPanel {Margin = new Thickness(0, 5, 0, 0)};
            var actions = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right};
            DockPanel.SetDock(actions, Dock.Right);
            actionBar.Children.Add(actions);
            reviewStop = ActionButton("Stop", "\uE71A", () => {
                reviewState.BatchFields.Cancel();
                reviewState.Import.Cancel();
                reviewFeedback.Text = "Stopping at the next safe point…";
            });
            actions.Children.Add(reviewStop);
            reviewBackup = new CheckBox {Content = Label("I verified a restorable backup of Playnite and extension data.", 13, Text),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 10, 3), Foreground = Text};
            AutomationProperties.SetName(reviewBackup, "Verified restorable backup of Playnite and extension data");
            backupHelp.SetBinding(UIElement.VisibilityProperty,new Binding("Visibility") {Source=reviewBackup});
            actions.Children.Add(reviewBackup);
            reviewApply = ActionButton("Review included", "\uE8FB", ApplyWorkspaceReview, true);
            actions.Children.Add(reviewApply);
            reviewConfirmChoices = ActionButton("Confirm highlighted choices", "\uE8FB", ConfirmHighlightedChoices);
            actions.Children.Insert(0, reviewConfirmChoices);
            reviewShownSuggestions=ActionButton("Confirm shown suggestions","\uE8FB",ConfirmShownSuggestions);
            reviewShownSuggestions.ToolTip="Confirm the suggested identities in this view. Explicit choices are separate. You review fields before applying.";
            actions.Children.Insert(0,reviewShownSuggestions);
            reviewSuggest = ActionButton("Find & suggest", "\uE721", SuggestHighlightedChoices);
            actions.Children.Insert(0, reviewSuggest);
            reviewDone = ActionButton("Done for now", "\uE8FB", () => {
                if (!BusyForNavigation() && !reviewDetailOpen && SelectedWorkspaceChanges().Count==0 &&
                    !reviewGames.Any(g=>g.PendingChoice!=null)) ShowLibraryView();
            });
            actions.Children.Add(reviewDone);
            reviewCount = Label("", 13, Muted);
            actionBar.Children.Add(reviewCount);
            footer.Children.Add(actionBar);
            reviewBackup.Checked += (s, e) => UpdateWorkspaceReviewActions();
            reviewBackup.Unchecked += (s, e) => UpdateWorkspaceReviewActions();
            return footer;
        }

        private DataGrid BuildReviewGrid()
        {
            var grid = new DataGrid {AutoGenerateColumns = false, IsReadOnly = true,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                CanUserAddRows = false, CanUserDeleteRows = false, CanUserReorderColumns = false,
                CanUserSortColumns = false, IsSynchronizedWithCurrentItem = false,
                EnableRowVirtualization = true, EnableColumnVirtualization = true,
                SelectionMode = DataGridSelectionMode.Extended, SelectionUnit = DataGridSelectionUnit.FullRow,
                MinRowHeight = 51, ColumnHeaderHeight = 34, FontSize = 13, Background = Panel,
                Foreground = Text, BorderBrush = Stroke, RowStyle = SelectableRows(),
                ColumnHeaderStyle = ReadableHeaders(), GridLinesVisibility = DataGridGridLinesVisibility.All,
                HorizontalGridLinesBrush = SoftStroke, VerticalGridLinesBrush = SoftStroke, AlternationCount = 2};
            VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(grid, true);
            AutomationProperties.SetName(grid, "Metadata comparison across games");
            var style = new Style(typeof(DataGridCell));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            ShowKeyboardFocus(style);
            grid.CellStyle = style;
            reviewShownCheck = new CheckBox {IsThreeState = true, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, ToolTip = "Include or exclude all ready games shown from the next import"};
            AutomationProperties.SetName(reviewShownCheck, "Select or clear the ready games shown");
            reviewShownCheck.Click += (s, e) => {
                var visible = shownReviewGames.Where(g => g.Stage == ReviewStage.Ready).ToList();
                bool include = visible.Any(g => !g.Included);
                foreach (var game in visible) game.Included = include;
                ReviewInclusionChanged();
            };
            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IncludeInReview") {
                Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged});
            check.SetBinding(UIElement.IsEnabledProperty, new Binding("CanInclude"));
            check.SetBinding(UIElement.VisibilityProperty, new Binding("CanInclude") {Converter = new BooleanToVisibilityConverter()});
            check.SetValue(ToolTipService.ToolTipProperty, "Include these verified changes in the next import");
            check.SetBinding(AutomationProperties.NameProperty, new Binding("Name") {StringFormat = "Include {0}"});
            grid.Columns.Add(new DataGridTemplateColumn {Header = reviewShownCheck, Width = 39,
                CanUserResize = false, CellTemplate = new DataTemplate {VisualTree = check}});
            grid.Columns.Add(new DataGridTemplateColumn {Header = "Game in Playnite", Width = 218, MinWidth = 150,
                CellTemplate = ReviewGameTemplate()});
            grid.Columns.Add(new DataGridTemplateColumn {Header = "Status", Width = 220, MinWidth = 145,
                CellTemplate = ReviewStatusTemplate()});
            foreach (var field in WorkspaceReviewMatrix.Columns)
            {
                bool media = IsReviewMediaField(field.Key);
                bool release = field.Key == CatalogMissingField.Release;
                bool description = field.Key == CatalogMissingField.Description;
                grid.Columns.Add(new DataGridTemplateColumn {
                    Header = field.Value,
                    Width = release ? new DataGridLength(96) : new DataGridLength(description ? 2.8 : 1, DataGridLengthUnitType.Star),
                    MinWidth = release ? 96 : description ? 160 : media ? 99 : 110,
                    Visibility = ReviewFieldVisibility(field.Key),
                    CellTemplate = ReviewFieldTemplate(field.Key)
                });
            }
            grid.FrozenColumnCount = 2;
            grid.SelectionChanged += (s, e) => {
                if (grid!=reviewGrid) return;
                var game = grid.CurrentItem as ReviewGame ?? grid.SelectedItem as ReviewGame;
                if (game != null) reviewFocus = game.Id;
                if (!restoringReviewHighlights)
                {
                    reviewHighlights.Clear();
                    foreach (var row in grid.SelectedItems.OfType<ReviewGame>()) reviewHighlights.Add(row.Id);
                }
                UpdateWorkspaceReviewActions();
            };
            grid.PreviewMouseDoubleClick += (s, e) => {
                var cell = FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(DataGridRow)) as DataGridRow;
                if (cell == null || FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(Button)) != null ||
                    FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(CheckBox)) != null ||
                    FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(ComboBox)) != null) return;
                e.Handled = true;
                ShowReviewInspector(cell.Item as ReviewGame);
            };
            grid.PreviewKeyDown += (s, e) => {
                var row = FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(DataGridRow)) as DataGridRow;
                if (row == null || e.Key != Key.Enter || FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(Button)) != null ||
                    FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(ComboBox)) != null) return;
                e.Handled = true;
                ShowReviewInspector(row.Item as ReviewGame);
            };
            grid.ContextMenuOpening += (s, e) => {e.Handled = grid.SelectedItem == null;};
            grid.PreviewMouseRightButtonDown += (s, e) => {
                var row = FindReviewAncestor(e.OriginalSource as DependencyObject, typeof(DataGridRow)) as DataGridRow;
                if (row != null) { if (!grid.SelectedItems.Contains(row.Item)) grid.SelectedItem = row.Item;
                    reviewFocus=((ReviewGame)row.Item).Id; }
                else e.Handled = true;
            };
            var menu = new ContextMenu();
            var inspect = new MenuItem {Header = "Inspect game"};
            inspect.Click += (s, e) => ShowReviewInspector(grid.SelectedItems.OfType<ReviewGame>().FirstOrDefault(g=>g.Id==reviewFocus) ?? grid.SelectedItem as ReviewGame);
            menu.Items.Add(inspect);
            var includeHighlighted = new MenuItem {Header="Include highlighted ready games"};
            includeHighlighted.Click += (s,e)=>SetHighlightedInclusion(true);
            menu.Items.Add(includeHighlighted);
            var exclude = new MenuItem {Header="Exclude highlighted games"};
            exclude.Click += (s,e)=>SetHighlightedInclusion(false);
            menu.Items.Add(exclude);
            var suggest = new MenuItem {Header="Suggest matches for highlighted games"};
            suggest.Click += (s,e)=>SuggestHighlightedChoices();
            menu.Items.Add(suggest);
            var find = new MenuItem {Header="Find matches for highlighted games"};
            find.Click += (s,e)=>FindHighlightedChoices();
            menu.Items.Add(find);
            var confirm = new MenuItem {Header="Confirm chosen highlighted matches"};
            confirm.Click += (s,e)=>ConfirmHighlightedChoices();
            menu.Items.Add(confirm);
            var clearChoice = new MenuItem {Header="Clear highlighted match choices"};
            clearChoice.Click += (s,e)=>{
                if (BusyForNavigation() || reviewDetailOpen) return;
                foreach(var game in grid.SelectedItems.OfType<ReviewGame>().ToList()) game.PendingChoice=null;
                UpdateWorkspaceReviewActions();
            };
            menu.Items.Add(clearChoice);
            grid.ContextMenu = menu;
            return grid;
        }

        private static DependencyObject FindReviewAncestor(DependencyObject node, Type type)
        {
            while (node is Visual && !type.IsInstanceOfType(node))
                node = VisualTreeHelper.GetParent(node);
            return type.IsInstanceOfType(node) ? node : null;
        }

        private static bool IsReviewMediaField(CatalogMissingField field)
        {
            return field == CatalogMissingField.Cover || field == CatalogMissingField.Background ||
                field == CatalogMissingField.Icon || field == CatalogMissingField.Description;
        }

        private Visibility ReviewFieldVisibility(CatalogMissingField field)
        {
            return reviewColumns == ReviewColumns.All ||
                IsReviewMediaField(field) == (reviewColumns == ReviewColumns.Artwork) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowReviewColumns()
        {
            const int firstFieldColumn = 3;
            for (int i = 0; i < WorkspaceReviewMatrix.Columns.Length; i++)
                reviewGrid.Columns[firstFieldColumn + i].Visibility = ReviewFieldVisibility(WorkspaceReviewMatrix.Columns[i].Key);
        }

        private void UpdateReviewRows()
        {
            var focus = reviewFocus;
            int previousIndex = reviewGrid.SelectedIndex;
            bool finalReview = reviewView == ReviewView.Selected;
            reviewSearchBox.Visibility = finalReview ? Visibility.Hidden : Visibility.Visible;
            shownReviewGames = finalReview ? SelectedWorkspaceChanges() : reviewGames.Where(g =>
                (reviewView == ReviewView.All || reviewView == ReviewView.Ready && g.Stage == ReviewStage.Ready ||
                    reviewView == ReviewView.Matches && g.Stage == ReviewStage.Match ||
                    reviewView == ReviewView.Checks && g.Stage == ReviewStage.Check ||
                    reviewView == ReviewView.Complete && g.Stage == ReviewStage.Complete) &&
                (reviewQuery.Length == 0 || g.Name.IndexOf(reviewQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    g.Platform.IndexOf(reviewQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (g.Values.Title.Proposed ?? "").IndexOf(reviewQuery, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            var highlighted = new HashSet<Guid>(reviewHighlights);
            restoringReviewHighlights=true;
            try
            {
                reviewGrid.ItemsSource = shownReviewGames;
                foreach (var game in shownReviewGames.Where(g=>highlighted.Contains(g.Id) && !reviewGrid.SelectedItems.Contains(g))) reviewGrid.SelectedItems.Add(game);
                if (reviewGrid.SelectedItems.Count==0)
                    reviewGrid.SelectedItem = shownReviewGames.FirstOrDefault(g => g.Id == focus) ??
                        (shownReviewGames.Count == 0 ? null : shownReviewGames[Math.Max(0, Math.Min(previousIndex, shownReviewGames.Count - 1))]);
            }
            finally { restoringReviewHighlights=false; }
            reviewHighlights.Clear();
            foreach (var game in reviewGrid.SelectedItems.OfType<ReviewGame>()) reviewHighlights.Add(game.Id);
            if (reviewGrid.SelectedItem != null) reviewGrid.ScrollIntoView(reviewGrid.SelectedItem);
            reviewEmpty.Text = finalReview
                ? "No games included. Check ready games in All games to continue."
                : "No games in this view.";
            reviewEmpty.Visibility = shownReviewGames.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateWorkspaceReviewActions();
        }

        private void ReviewInclusionChanged()
        {
            reviewBackup.IsChecked = false;
            if (reviewView == ReviewView.Selected) UpdateReviewRows();
            else UpdateWorkspaceReviewActions();
        }

        private void UpdateWorkspaceReviewActions()
        {
            if (!ShowingWorkspaceReview || reviewApply == null || shownReviewGames == null) return;
            bool busy = BusyForNavigation();
            var eligible = shownReviewGames.Where(g => g.CanInclude).ToList();
            int shownIncluded = eligible.Count(g => g.Included);
            int count = SelectedWorkspaceChanges().Count;
            bool finalReview = reviewView == ReviewView.Selected;
            string label = finalReview ? "Apply " + count + (count == 1 ? " game" : " games") : "Review included (" + count + ")";
            reviewCount.Text = shownReviewGames.Count + " shown  ·  " + reviewGrid.SelectedItems.Count + " highlighted  ·  " + count + " included";
            var highlights=reviewGrid.SelectedItems.OfType<ReviewGame>().ToList();
            int choices=highlights.Count(g=>g.CanChoose && g.PendingChoice!=null);
            int suggested=ShownSuggestions().Count;
            bool showSuggestions=!finalReview && !reviewDetailOpen && suggested>0;
            SetReviewAction(reviewShownSuggestions,"\uE8FB","Confirm shown suggestions ("+suggested+")",showSuggestions && !busy,false);
            reviewShownSuggestions.Visibility=showSuggestions ? Visibility.Visible : Visibility.Collapsed;
            bool canConfirm=!busy && !reviewDetailOpen && !finalReview && choices>0;
            bool canSuggest=!busy && !reviewDetailOpen && !finalReview && highlights.Any(g=>g.CanChoose || CanDiscoverReviewChoice(g));
            bool canReview = !busy && !reviewDetailOpen && count > 0;
            bool canApply = canReview && (!finalReview || reviewBackup.IsChecked == true);
            bool anyPending=reviewGames.Any(g=>g.PendingChoice!=null);
            int ready=reviewGames.Count(g=>g.Stage==ReviewStage.Ready);
            int remaining=reviewGames.Count(g=>g.Stage==ReviewStage.Match || g.Stage==ReviewStage.Check);
            bool discovery=highlights.Any(g=>!g.SuggestionChecked && g.PendingChoice==null && CanDiscoverReviewChoice(g) && (!g.CanChoose || g.DiscoveryIncomplete));
            // Use matching foreground/background for the active action, not dark text
            // on a secondary dark button. Hide actions with no applicable work.
            SetReviewAction(reviewConfirmChoices, "\uE8FB", "Confirm "+choices+" matches", canConfirm, canConfirm);
            reviewConfirmChoices.Visibility=!finalReview && choices>0 ? Visibility.Visible : Visibility.Collapsed;
            SetReviewAction(reviewSuggest, "\uE721", "Find & suggest", canSuggest,
                canSuggest && !canConfirm && count==0 && discovery);
            reviewSuggest.Visibility=!finalReview && canSuggest ? Visibility.Visible : Visibility.Collapsed;
            SetReviewAction(reviewApply, "\uE8FB", label, canApply, canApply && !canConfirm);
            reviewApply.Visibility=count>0 ? Visibility.Visible : Visibility.Collapsed;
            bool canFinish=!busy && !reviewDetailOpen && !finalReview && count==0 && !anyPending;
            SetReviewAction(reviewDone, "\uE8FB", "Done for now", canFinish, canFinish && !discovery && ready==0);
            reviewDone.Visibility=canFinish ? Visibility.Visible : Visibility.Collapsed;
            reviewNext.Text=WorkspaceReviewMatrix.NextInstruction(busy, reviewDetailOpen, finalReview,
                reviewBackup.IsChecked==true, choices, count, ready, remaining, anyPending, discovery,
                highlights.Any(g=>g.CanChoose));
            reviewBackup.IsEnabled = canReview;
            reviewBackup.Visibility = finalReview && count > 0 ? Visibility.Visible : Visibility.Collapsed;
            reviewStop.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            reviewToolbar.IsEnabled = !busy && !reviewDetailOpen;
            reviewInspect.IsEnabled = !busy && reviewGrid.SelectedItem != null && !reviewDetailOpen;
            reviewBody.IsEnabled = !busy;
            reviewGrid.IsEnabled = !reviewDetailOpen;
            reviewGrid.Columns[0].Visibility = eligible.Count != 0 ? Visibility.Visible : Visibility.Collapsed;
            reviewShownCheck.IsEnabled = !busy && !reviewDetailOpen && eligible.Count != 0;
            reviewShownCheck.IsChecked = shownIncluded == 0 ? false :
                shownIncluded == eligible.Count ? (bool?)true : null;
        }

        private static void SetReviewAction(Button button, string glyph, string label, bool enabled, bool primary)
        {
            var foreground = enabled ? (primary ? Background : Text) : Muted;
            button.Background = enabled && primary ? Accent : PanelRaised;
            button.BorderBrush = enabled && primary ? Accent : Stroke;
            button.Foreground = foreground;
            button.Content = IconLabel(glyph, label, foreground);
            AutomationProperties.SetName(button, label);
            button.IsEnabled = enabled;
        }

        private void ShowReviewInspector(ReviewGame game)
        {
            if (BusyForNavigation()) return;
            reviewDetailOpen = game != null;
            reviewShade.Visibility = reviewSheet.Visibility = reviewDetailOpen ? Visibility.Visible : Visibility.Collapsed;
            reviewSheet.Child = null;
            if (game == null)
            {
                UpdateWorkspaceReviewActions();
                reviewGrid.Focus();
                return;
            }
            if (!reviewGrid.SelectedItems.Contains(game)) reviewGrid.SelectedItem = game;
            reviewFocus = game.Id;
            var drawer = new DockPanel();
            var close = ActionButton("Back to comparison", "\uE72B", () => ShowReviewInspector(null));
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(close, Dock.Top);
            drawer.Children.Add(close);
            drawer.Children.Add(new ScrollViewer {Content = BuildWorkspaceReviewDetail(game),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled});
            reviewSheet.Child = drawer;
            UpdateWorkspaceReviewActions();
            close.Focus();
        }

        private static FrameworkElementFactory ReviewText(string path, double size, Brush color)
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(path));
            text.SetValue(TextBlock.FontSizeProperty, size);
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            if (color != null) text.SetValue(TextBlock.ForegroundProperty, color);
            return text;
        }

        private static FrameworkElementFactory ReviewCellStack()
        {
            var stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(FrameworkElement.MarginProperty, new Thickness(9, 0, 8, 0));
            stack.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            return stack;
        }

        private static DataTemplate ReviewGameTemplate()
        {
            var stack = ReviewCellStack();
            var title = ReviewText("TitlePreview", 13, Text);
            title.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            title.SetBinding(ToolTipService.ToolTipProperty, new Binding("Name"));
            stack.AppendChild(title);
            var proposed = ReviewText("TitleProposal", 12, ReviewReplacement);
            proposed.SetBinding(ToolTipService.ToolTipProperty, new Binding("TitleProposal"));
            var collapse = new Style(typeof(TextBlock));
            var same = new DataTrigger {Binding = new Binding("TitleProposal"), Value = ""};
            same.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
            collapse.Triggers.Add(same);
            proposed.SetValue(FrameworkElement.StyleProperty, collapse);
            stack.AppendChild(proposed);
            var platform = ReviewText("Platform", 11, Muted);
            platform.SetBinding(ToolTipService.ToolTipProperty, new Binding("Platform"));
            stack.AppendChild(platform);
            return new DataTemplate {VisualTree = stack};
        }

        private DataTemplate ReviewStatusTemplate()
        {
            var stack = ReviewCellStack();
            var state = ReviewText("Status", 12, null);
            state.SetBinding(TextBlock.ForegroundProperty, new Binding("StatusColor"));
            state.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            stack.AppendChild(state);
            var detail=ReviewText("StatusDetail", 11, Muted);
            detail.SetBinding(ToolTipService.ToolTipProperty,new Binding("LeadEvidence"));
            var detailStyle=new Style(typeof(TextBlock));
            var emptyDetail=new DataTrigger {Binding=new Binding("StatusDetail"),Value=""};
            emptyDetail.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed));
            detailStyle.Triggers.Add(emptyDetail);detail.SetValue(FrameworkElement.StyleProperty,detailStyle);
            stack.AppendChild(detail);
            var choiceCell=new FrameworkElementFactory(typeof(Grid));
            choiceCell.SetBinding(UIElement.VisibilityProperty,new Binding("CanChoose") {Converter=new BooleanToVisibilityConverter()});
            var picker=new FrameworkElementFactory(typeof(ComboBox));
            picker.SetValue(FrameworkElement.HeightProperty,23.0);
            picker.SetValue(Control.FontSizeProperty,11.0);
            picker.SetValue(Control.BackgroundProperty,PanelRaised);
            picker.SetValue(Control.ForegroundProperty,Text);
            var optionText=new FrameworkElementFactory(typeof(TextBlock));
            optionText.SetBinding(TextBlock.TextProperty,new Binding("ChoiceLabel"));
            optionText.SetBinding(ToolTipService.ToolTipProperty,new Binding("EvidenceLabel"));
            optionText.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
            optionText.SetBinding(AutomationProperties.NameProperty,new Binding("EvidenceLabel"));
            picker.SetValue(ItemsControl.ItemTemplateProperty,new DataTemplate {VisualTree=optionText});
            picker.SetValue(ComboBox.MaxDropDownHeightProperty,320.0);
            picker.SetBinding(ToolTipService.ToolTipProperty,new Binding("ChoiceEvidence"));
            picker.SetBinding(ItemsControl.ItemsSourceProperty,new Binding("Choices"));
            picker.SetBinding(Selector.SelectedItemProperty,new Binding("PendingChoice") {Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
            picker.SetBinding(AutomationProperties.NameProperty,new Binding("Name") {StringFormat="Choose catalog match for {0}"});
            // A local unbased Style suppresses Playnite's implicit ComboBox theme.
            // Bind visibility directly and retain the same theme as the toolbar.
            picker.SetBinding(UIElement.VisibilityProperty,new Binding("HasChoicePicker") {Converter=new BooleanToVisibilityConverter()});
            choiceCell.AppendChild(picker);
            // A visible lead is a placeholder, not a selected ComboBox item.
            // Keep the compact two-line row and the native keyboard behavior.
            var lead=ReviewText("LeadDetail",11,Muted);
            lead.SetValue(UIElement.IsHitTestVisibleProperty,false);
            lead.SetValue(FrameworkElement.MarginProperty,new Thickness(5,0,24,0));
            lead.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            var placeholder=new Style(typeof(TextBlock));
            placeholder.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed));
            var unchosen=new MultiDataTrigger();
            unchosen.Conditions.Add(new Condition(new Binding("HasChoicePicker"),true));
            unchosen.Conditions.Add(new Condition(new Binding("PendingChoice"),null));
            unchosen.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible));
            placeholder.Triggers.Add(unchosen);
            lead.SetValue(FrameworkElement.StyleProperty,placeholder);
            choiceCell.AppendChild(lead);
            stack.AppendChild(choiceCell);
            var soleLead=ReviewText("LeadDetail",11,Muted);
            soleLead.SetBinding(UIElement.VisibilityProperty,new Binding("ShowLead") {Converter=new BooleanToVisibilityConverter()});
            soleLead.SetBinding(ToolTipService.ToolTipProperty,new Binding("LeadEvidence"));
            stack.AppendChild(soleLead);
            var action=new FrameworkElementFactory(typeof(Button));
            action.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
            action.SetValue(FrameworkElement.MarginProperty,new Thickness(0,3,0,0));
            action.SetBinding(ContentControl.ContentProperty,new Binding("RowActionLabel"));
            action.SetBinding(ToolTipService.ToolTipProperty,new Binding("LeadEvidence"));
            action.SetBinding(UIElement.VisibilityProperty,new Binding("HasRowAction") {Converter=new BooleanToVisibilityConverter()});
            action.SetBinding(AutomationProperties.NameProperty,new MultiBinding {
                StringFormat="{0} for {1}",Bindings={new Binding("RowActionLabel"),new Binding("Name")}
            });
            action.AddHandler(Button.ClickEvent,new RoutedEventHandler(ActivateReviewRow));
            stack.AppendChild(action);
            var why=ReviewText("DecisionDetail",11,Muted);
            why.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
            why.SetBinding(ToolTipService.ToolTipProperty,new Binding("LeadEvidence"));
            why.SetBinding(UIElement.VisibilityProperty,new Binding("HasDecisionDetail") {Converter=new BooleanToVisibilityConverter()});
            stack.AppendChild(why);
            return new DataTemplate {VisualTree = stack};
        }

        private void ActivateReviewRow(object sender,RoutedEventArgs args)
        {
            var button=sender as Button;
            var game=button==null ? null : button.DataContext as ReviewGame;
            if (game==null || BusyForNavigation() || reviewDetailOpen || reviewView==ReviewView.Selected) return;
            switch (game.RowAction)
            {
                case WorkspaceReviewAction.ConfirmSingle:
                    ChooseWorkspaceMatch(game,ReviewLibraryGame(game.Id),game.Choices[0].Record);
                    break;
                case WorkspaceReviewAction.Search:
                case WorkspaceReviewAction.Check:
                    ShowReviewInspector(game);
                    break;
            }
        }

        private static readonly Brush ReviewReplacement = Color(198, 186, 255);
        private static Brush ReviewValueColor(WorkspaceReviewValueKind kind)
        {
            if (kind == WorkspaceReviewValueKind.Add) return Good;
            if (kind == WorkspaceReviewValueKind.Replace) return ReviewReplacement;
            return kind == WorkspaceReviewValueKind.Incomplete ? Warning : Muted;
        }

        private DataTemplate ReviewFieldTemplate(CatalogMissingField field)
        {
            var stack = ReviewCellStack();
            // Bind the public row properties so the virtualized cells need no converters or I/O.
            var path = field.ToString() + "Cell";
            var value = ReviewText(path + ".Value", 13, null);
            var valueStyle = new Style(typeof(TextBlock));
            valueStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, Muted));
            var cue = ReviewText(path + ".Cue", 11, null);
            var cueStyle = new Style(typeof(TextBlock));
            cueStyle.Setters.Add(new Setter(TextBlock.ForegroundProperty, Muted));
            foreach (var kind in new[] {WorkspaceReviewValueKind.Add, WorkspaceReviewValueKind.Replace, WorkspaceReviewValueKind.Incomplete})
            {
                var cueState = new DataTrigger {Binding = new Binding(path + ".Kind"), Value = kind};
                cueState.Setters.Add(new Setter(TextBlock.ForegroundProperty, ReviewValueColor(kind)));
                cueStyle.Triggers.Add(cueState);
                if (kind == WorkspaceReviewValueKind.Incomplete) continue;
                var valueState = new DataTrigger {Binding = new Binding(path + ".Kind"), Value = kind};
                valueState.Setters.Add(new Setter(TextBlock.ForegroundProperty, Text));
                valueStyle.Triggers.Add(valueState);
            }
            value.SetValue(FrameworkElement.StyleProperty, valueStyle);
            value.SetBinding(ToolTipService.ToolTipProperty, new Binding(path + ".Value"));
            cue.SetValue(FrameworkElement.StyleProperty, cueStyle);
            cue.SetBinding(ToolTipService.ToolTipProperty, new Binding(path + ".Cue"));
            stack.AppendChild(value);
            var actions=new FrameworkElementFactory(typeof(WrapPanel));
            actions.AppendChild(cue);
            var toggle=new FrameworkElementFactory(typeof(Button));
            toggle.SetBinding(ContentControl.ContentProperty,new Binding(path+".ToggleLabel"));
            toggle.SetBinding(UIElement.VisibilityProperty,new Binding(path+".CanToggle") {Converter=new BooleanToVisibilityConverter()});
            toggle.SetValue(Control.FontSizeProperty,11.0);
            toggle.SetValue(FrameworkElement.MarginProperty,new Thickness(5,0,0,0));
            string label=WorkspaceReviewMatrix.Columns.Single(c=>c.Key==field).Value;
            toggle.SetBinding(AutomationProperties.NameProperty,new Binding(path+".ToggleLabel") {StringFormat="{0} "+label});
            toggle.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>{
                args.Handled=true;
                ToggleReviewedField(((Button)sender).DataContext as ReviewGame,label);
            }));
            actions.AppendChild(toggle);
            stack.AppendChild(actions);
            return new DataTemplate {VisualTree = stack};
        }

        private void RefreshReviewValues(ReviewGame game)
        {
            var local = api.Database.Games[game.Id];
            if (game.Comparison != null && (game.Snapshot == null || !game.Snapshot.Matches(local)))
                RequireWorkspaceRecheck(game, "The game changed in Playnite. Check its fields again.");
            if (local != null)
            {
                game.Name = local.Name;
                game.Platform = CatalogCore.PlatformLabel(local.Platforms == null ? null : local.Platforms.Select(p => p.Name));
            }
            game.Values = WorkspaceReviewMatrix.Build(game.Name,
                local == null ? CatalogEnrichmentNeeds.AllMask : MissingMask(local),
                field => ReadReviewValue(local, field), game.Comparison,
                game.Stage == ReviewStage.Ready || (game.Stage==ReviewStage.Complete && !game.Updated && game.Target!=null && game.Target.Draft!=null) ? game.Plan.TargetTitle : null,
                game.Target == null ? null : game.Target.Draft);
        }

        private static string ReadReviewValue(Game game, CatalogMissingField field)
        {
            if (game == null) return null;
            switch (field)
            {
                case CatalogMissingField.Description: return game.Description;
                case CatalogMissingField.Cover: return "Existing cover";
                case CatalogMissingField.Background: return "Existing background";
                case CatalogMissingField.Icon: return "Existing icon";
                case CatalogMissingField.Release: return game.ReleaseDate.HasValue ? game.ReleaseDate.Value.ToString() : null;
                case CatalogMissingField.Genres: return ReviewNames(game.Genres);
                case CatalogMissingField.Developers: return ReviewNames(game.Developers);
                case CatalogMissingField.Publishers: return ReviewNames(game.Publishers);
                case CatalogMissingField.Series: return ReviewNames(game.Series);
                default: throw new ArgumentOutOfRangeException("field");
            }
        }

        private static string ReviewNames(IEnumerable<DatabaseObject> values)
        {
            return values == null ? null : String.Join(", ", values.Where(v => v != null).Select(v => v.Name));
        }
    }
}
