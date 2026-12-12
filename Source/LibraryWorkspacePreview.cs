using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Playnite.SDK;
using Playnite.SDK.Models;

namespace SmartMetadataMatcher
{
    // Design C workspace: read-only scans and explicitly approved single/confirmed-batch imports.
    // Native IGDB scanning may persist lookup-cache records only; marking or
    // scanning never approves an import. All writes use the shared journaled writer.
    // A saved candidate is never marked ready for an automatic metadata import here.
    internal sealed partial class LibraryWorkspacePreview
    {
        private readonly IPlayniteAPI api;
        private readonly string dataPath;
        private Window window;
        private DataGrid table;
        private ComboBox scope;
        private TextBlock scopeSummary;
        private Grid workspaceColumns, libraryFilterRow;
        private Border scanResultView, scanFooter;
        private readonly List<Button> navigation = new List<Button>();
        private TextBox search;
        private TextBlock notice;
        private Border noticeFrame;
        private Button noticeAction, batchButton, clearHighlight;
        private bool needsSetup, recoveryBlocked;
        private DockPanel gameInspector;
        private ScrollViewer overview;
        private bool overviewCurrent;
        private TextBlock metricChoices, metricImprove;
        private const int ImproveView = 0, AllGamesView = 5;
        private static readonly string[] LibraryViews = {"To improve", "Needs attention", "To check", "Complete", "Catalog limits", "All games", "Ignored", "Suggestions"};
        private TextBlock detailTitle, detailPlatform, detailStatus, detailMatch, detailHelp;
        private TextBlock detailVerification, detailEvidence;
        private Button identitySearchButton, identityConfirmButton, identityForgetButton;
        private TextBlock detailFieldSummary, listSummary, artworkNote;
        private TextBlock liveFieldStatus;
        private Button cancelFieldCheckButton, editDraftButton, reviewFocusedButton, ignoreRestoreButton;
        private TextBlock draftStatus;
        private readonly WorkspaceReviewState reviewState = new WorkspaceReviewState();
        private bool checkingLiveFields { get { return reviewState.FocusedFields.IsActive; } }
        private bool checkingBatchFields { get { return reviewState.BatchFields.IsActive; } }
        private bool nativeApplying { get { return reviewState.Import.IsActive; } }
        private TextBlock markTraySummary;
        private WrapPanel markControls;
        private CheckBox markShownCheck;
        private DataGrid fieldComparison;
        private Button previousGameButton, nextGameButton;
        private Expander artworkExpander;
        // One existing filter control handles platforms and optional Playnite
        // source facets; no additional toolbar row or trusted identity input.
        private const string SourceFacetPrefix = "Source: ";
        private ComboBox platformFilter;
        private Button toolbarResetButton, searchClearButton;
        private TextBlock searchPlaceholder;
        private const double ToolbarHeight = 36;
        private const double ToolbarGap = 8;
        private const double ToolbarGroupGap = 16;
        private DataGridColumn savedSelectionColumn;
        private Button visibleScanButton, markedScanButton;
        private bool restoringSelection;
        private Image headlineCover, existingCover, existingIcon, existingBackground, suggestedCover, suggestedScreenshot;
        private TextBlock headlineArtFallback;
        private Button suggestedArtButton;
        private bool FreshStrictReady(LibraryWorkspaceItem row, CatalogInput input)
        {
            return row != null && row.FromSaved && row.IdentityConflict==null &&
                reviewState.IsFresh(input, row.CachedCatalogId, row.CachedCatalogName, row.CachedScannedUtc);
        }
        // UI enablement must tolerate a game disappearing or changing while
        // the independent read-only field-check worker is finishing.
        private bool NativeIdentityReady(LibraryWorkspaceItem row)
        {
            if (row == null) return false;
            Game game;
            if (!knownGames.TryGetValue(row.GameId,out game) || game==null) return false;
            try { return row.IdentityConfirmed || FreshStrictReady(row,ScanInput(game)); }
            catch (Exception) { return false; }
        }
        // In-memory selection only. Handing off IDs never authorizes a write.
        private readonly HashSet<Guid> markedIds = new HashSet<Guid>();
        private readonly Dictionary<Guid, Game> knownGames = new Dictionary<Guid, Game>();
        private readonly List<LibraryWorkspaceItem> items = new List<LibraryWorkspaceItem>();
        private const string PreviewLabel = "Library Workspace";
        private Button cancelScanButton, settingsButton;
        private CheckBox reviewBeforeApplying;
        private TextBlock scanStatus;
        private readonly WorkspaceOperation scanOperation = new WorkspaceOperation();
        private bool scanning { get { return scanOperation.IsActive; } }

        internal LibraryWorkspacePreview(IPlayniteAPI api, string dataPath)
        {
            if (api == null) throw new ArgumentNullException("api");
            if (String.IsNullOrWhiteSpace(dataPath)) throw new ArgumentException("Extension data path is required");
            this.api = api;
            this.dataPath = dataPath;
        }

        private static Brush Color(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
        // Retain the classic Matcher's deep-blue and cyan identity, with more
        // restrained layout and clearer status colors. Color is never the only
        // indication of what a game needs: every state also has a text label.
        private static readonly Brush Background = Color(10, 18, 37);
        private static readonly Brush Panel = Color(15, 27, 51);
        private static readonly Brush PanelRaised = Color(20, 37, 65);
        private static readonly Brush Accent = Color(50, 193, 240);
        private static readonly Brush Text = Color(227, 237, 248);
        private static readonly Brush Muted = Color(170, 186, 207);
        private static readonly Brush Stroke = Color(55, 103, 145);
        private static readonly Brush SoftStroke = Color(38, 65, 96);
        private static readonly Brush Good = Color(102, 225, 148);
        private static readonly Brush Warning = Color(231, 182, 105);
        private static readonly Brush Bad = Color(244, 154, 140);
        private static readonly Brush Selection = Color(23, 69, 98);
        private static readonly Brush AlternateRow = Color(16, 31, 54);
        private static readonly Brush HoverRow = Color(23, 47, 74);

        private static void FitWindow(Window target, double width, double height, double minWidth, double minHeight)
        {
            var area = SystemParameters.WorkArea;
            target.Width = Math.Min(width,area.Width-20);
            target.Height = Math.Min(height,area.Height-20);
            target.MinWidth = Math.Min(minWidth,target.Width);
            target.MinHeight = Math.Min(minHeight,target.Height);
        }

        private static ControlTemplate GridRowTemplate()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            border.AppendChild(new FrameworkElementFactory(typeof(DataGridCellsPresenter),"PART_CellsPresenter"));
            return new ControlTemplate(typeof(DataGridRow)) {VisualTree=border};
        }

        private static Style SelectableRows()
        {
            var rows = new Style(typeof(DataGridRow));
            rows.Setters.Add(new Setter(Control.TemplateProperty,GridRowTemplate()));
            rows.Setters.Add(new Setter(Control.BackgroundProperty,Panel));
            rows.Setters.Add(new Setter(Control.ForegroundProperty,Text));
            rows.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty,VerticalAlignment.Center));
            var alternate = new Trigger {Property=ItemsControl.AlternationIndexProperty,Value=1};
            alternate.Setters.Add(new Setter(Control.BackgroundProperty,AlternateRow));
            rows.Triggers.Add(alternate);
            var hovered = new Trigger {Property=UIElement.IsMouseOverProperty,Value=true};
            hovered.Setters.Add(new Setter(Control.BackgroundProperty,HoverRow));
            rows.Triggers.Add(hovered);
            var selected = new Trigger {Property=DataGridRow.IsSelectedProperty,Value=true};
            selected.Setters.Add(new Setter(Control.BackgroundProperty,Selection));
            rows.Triggers.Add(selected);
            return rows;
        }

        private static void ShowKeyboardFocus(Style cells)
        {
            var focused = new Trigger {Property=UIElement.IsKeyboardFocusWithinProperty,Value=true};
            focused.Setters.Add(new Setter(Control.BorderBrushProperty,Accent));
            focused.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));
            cells.Triggers.Add(focused);
        }

        private static Style ReadableHeaders()
        {
            var headers = new Style(typeof(DataGridColumnHeader));
            headers.Setters.Add(new Setter(Control.BackgroundProperty,PanelRaised));
            headers.Setters.Add(new Setter(Control.ForegroundProperty,Text));
            headers.Setters.Add(new Setter(Control.BorderBrushProperty,SoftStroke));
            headers.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0,0,1,1)));
            headers.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(6,4,6,4)));
            headers.Setters.Add(new Setter(Control.FontWeightProperty,FontWeights.SemiBold));
            return headers;
        }

        private static TextBlock Label(string text, double size, Brush color)
        {
            return new TextBlock {Text = text, FontFamily = new FontFamily("Segoe UI"),
                FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center};
        }
        private static TextBlock Symbol(string glyph, Brush color, double size = 16)
        {
            // Segoe MDL2 Assets ships with supported Windows desktop versions.
            // Icons supplement, rather than replace, readable text labels.
            return new TextBlock {Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)};
        }
        private static StackPanel IconLabel(string glyph, string title, Brush color, double size = 13)
        {
            var pair = new StackPanel {Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center};
            pair.Children.Add(Symbol(glyph, color));
            var caption = Label(title, size, color);
            caption.FontWeight = FontWeights.SemiBold;
            pair.Children.Add(caption);
            return pair;
        }
        // Review plans and exact-field comparisons are documents, not row actions.
        // Keep text tooltips and scrollbars usable without selectable-looking rows.
        // The main library grid and IGDB identity chooser remain fully interactive.
        private static void ConfigureReadOnlyReviewGrid(DataGrid grid, bool keyboardScroll = false)
        {
            grid.IsTabStop = keyboardScroll;
            grid.Focusable = keyboardScroll;
            grid.IsSynchronizedWithCurrentItem = false;
            grid.SelectionMode = DataGridSelectionMode.Single;
            grid.SelectionUnit = DataGridSelectionUnit.FullRow;
            grid.CanUserSortColumns = false;
            grid.CanUserReorderColumns = false;
            grid.ColumnHeaderStyle = ReadableHeaders();
            grid.RowBackground = Panel;
            grid.AlternatingRowBackground = Panel;
            grid.GridLinesVisibility = DataGridGridLinesVisibility.Horizontal;
            grid.HorizontalGridLinesBrush = SoftStroke;

            MouseButtonEventHandler preventRowSelection = (sender, args) => {
                var hit = args.OriginalSource as DependencyObject;
                while (hit != null && hit != grid && !(hit is DataGridRow))
                    hit = VisualTreeHelper.GetParent(hit);
                if (hit is DataGridRow) args.Handled = true;
            };
            grid.PreviewMouseLeftButtonDown += preventRowSelection;
            grid.PreviewMouseRightButtonDown += preventRowSelection;

            var cells = new Style(typeof(DataGridCell));
            cells.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            cells.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            cells.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            cells.Setters.Add(new Setter(UIElement.FocusableProperty, false));
            var hoveredCell = new Trigger {Property = UIElement.IsMouseOverProperty, Value = true};
            hoveredCell.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            cells.Triggers.Add(hoveredCell);
            var selectedCell = new Trigger {Property = DataGridCell.IsSelectedProperty, Value = true};
            selectedCell.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            selectedCell.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            cells.Triggers.Add(selectedCell);
            grid.CellStyle = cells;

            var rows = new Style(typeof(DataGridRow));
            rows.Setters.Add(new Setter(Control.BackgroundProperty, Panel));
            rows.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            rows.Setters.Add(new Setter(UIElement.FocusableProperty, false));
            // The host theme's row template animates alternating rows using its
            // own brushes. Informational tables keep a single, inert surface.
            rows.Setters.Add(new Setter(Control.TemplateProperty,GridRowTemplate()));
            var hoveredRow = new Trigger {Property = UIElement.IsMouseOverProperty, Value = true};
            hoveredRow.Setters.Add(new Setter(Control.BackgroundProperty, Panel));
            rows.Triggers.Add(hoveredRow);
            var selectedRow = new Trigger {Property = DataGridRow.IsSelectedProperty, Value = true};
            selectedRow.Setters.Add(new Setter(Control.BackgroundProperty, Panel));
            rows.Triggers.Add(selectedRow);
            grid.RowStyle = rows;
            if (keyboardScroll) grid.PreviewKeyDown += ScrollReviewGrid;
        }

        private static ScrollViewer ReviewScrollViewer(DependencyObject parent)
        {
            for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent,i);
                var scroll = child as ScrollViewer ?? ReviewScrollViewer(child);
                if (scroll != null) return scroll;
            }
            return null;
        }

        private static void ScrollReviewGrid(object sender, KeyEventArgs args)
        {
            var scroll = ReviewScrollViewer((DataGrid)sender);
            if (scroll == null) return;
            switch (args.Key)
            {
                case Key.Up: scroll.LineUp(); break;
                case Key.Down: scroll.LineDown(); break;
                case Key.Left: scroll.LineLeft(); break;
                case Key.Right: scroll.LineRight(); break;
                case Key.PageUp: scroll.PageUp(); break;
                case Key.PageDown: scroll.PageDown(); break;
                case Key.Home: scroll.ScrollToHome(); break;
                case Key.End: scroll.ScrollToEnd(); break;
                default: return;
            }
            args.Handled = true;
        }

        private static DataGrid ApprovalFields(List<WorkspaceVerifiedFieldRow> values, bool groupByGame)
        {
            var fields = new DataGrid {
                AutoGenerateColumns=false, IsReadOnly=true, CanUserAddRows=false, CanUserDeleteRows=false,
                Background=Panel, Foreground=Text, HeadersVisibility=DataGridHeadersVisibility.Column,
                EnableRowVirtualization=true, ColumnHeaderHeight=36, RowHeight=Double.NaN, MinRowHeight=34
            };
            ConfigureReadOnlyReviewGrid(fields,true);
            System.Windows.Automation.AutomationProperties.SetName(fields,"Import field changes");
            AddColumn(fields,"Field","Field",90,true);
            AddColumn(fields,"In Playnite","Current",112,true);
            AddColumn(fields,"From IGDB","Igdb",118,true);
            AddColumn(fields,"After import","PlannedAction",124,true);
            fields.Columns[0].Width = new DataGridLength(0.78,DataGridLengthUnitType.Star);
            fields.Columns[1].Width = new DataGridLength(1,DataGridLengthUnitType.Star);
            fields.Columns[2].Width = new DataGridLength(1.55,DataGridLengthUnitType.Star);
            fields.Columns[3].Width = new DataGridLength(1.35,DataGridLengthUnitType.Star);
            VirtualizingPanel.SetScrollUnit(fields,ScrollUnit.Pixel);
            var rows = new ListCollectionView(values);
            if (groupByGame)
            {
                rows.GroupDescriptions.Add(new PropertyGroupDescription("GameId"));
                var heading = new FrameworkElementFactory(typeof(TextBlock));
                heading.SetBinding(TextBlock.TextProperty,new Binding("Items[0].GameIdentity"));
                heading.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,
                    new Binding("Items[0].GameIdentity"));
                heading.SetValue(TextBlock.ForegroundProperty,Text);
                heading.SetValue(TextBlock.BackgroundProperty,PanelRaised);
                heading.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);
                heading.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
                heading.SetValue(TextBlock.PaddingProperty,new Thickness(8,7,8,7));
                var group = new Style(typeof(GroupItem));
                group.Setters.Add(new Setter(System.Windows.Automation.AutomationProperties.NameProperty,
                    new Binding("Items[0].GameIdentity")));
                fields.GroupStyle.Add(new GroupStyle {ContainerStyle=group,
                    HeaderTemplate=new DataTemplate {VisualTree=heading}});
                VirtualizingPanel.SetIsVirtualizingWhenGrouping(fields,true);
            }
            fields.ItemsSource = rows;
            return fields;
        }

        private static Button ActionButton(string caption, string glyph, Action action, bool primary = false)
        {
            var color = primary ? Background : Text;
            var button = new Button {Content = IconLabel(glyph, caption, color),
                Padding = new Thickness(12, 0, 12, 0), MinHeight = ToolbarHeight,
                Height = ToolbarHeight, Margin = new Thickness(0, 0, ToolbarGap, 0), FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = primary ? Accent : PanelRaised, Foreground = color,
                BorderBrush = primary ? Accent : Stroke, BorderThickness = new Thickness(1)};
            System.Windows.Automation.AutomationProperties.SetName(button,caption);
            button.Click += (sender, args) => action();
            return button;
        }
        private static Button CompactToolbarButton(string caption, string glyph, Action action,
            double width, string tooltip)
        {
            var button = ActionButton(caption, glyph, action);
            button.Width = width;
            button.MinWidth = width;
            button.Height = ToolbarHeight;
            button.MinHeight = ToolbarHeight;
            button.Padding = new Thickness(9, 0, 9, 0);
            button.Margin = new Thickness(0);
            button.ToolTip = tooltip;
            return button;
        }
        // Actions are enabled by actual filter state, never by the selected tab.
        // A collapsed clear button never consumes search-field space.
        private void UpdateToolbarActions()
        {
            var hasSearch = search != null && !String.IsNullOrEmpty(search.Text);
            if (searchClearButton != null)
                searchClearButton.Visibility = hasSearch ? Visibility.Visible : Visibility.Collapsed;
            if (searchPlaceholder != null)
                searchPlaceholder.Visibility = hasSearch ? Visibility.Collapsed : Visibility.Visible;
            if (toolbarResetButton != null)
                toolbarResetButton.IsEnabled = hasSearch ||
                    (platformFilter != null && platformFilter.SelectedIndex > 0) ||
                    (scope != null && scope.SelectedIndex != ImproveView);
        }
        private static Border Frame(Brush fill, Brush stroke, Thickness padding)
        {
            return new Border {Background = fill, BorderBrush = stroke,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
                Padding = padding};
        }
        private static Brush GroupColor(WorkspaceTaskGroup group)
        {
            if (group == WorkspaceTaskGroup.Suggestions) return Accent;
            if (group == WorkspaceTaskGroup.NeedsChoice || group == WorkspaceTaskGroup.CheckNeeded ||
                group == WorkspaceTaskGroup.CouldNotCheck) return Warning;
            if (group == WorkspaceTaskGroup.Updated) return Good;
            if (group == WorkspaceTaskGroup.NeedsRecovery) return Bad;
            return Muted;
        }
        private static string GroupGlyph(WorkspaceTaskGroup group)
        {
            if (group == WorkspaceTaskGroup.Suggestions) return "\uE8F4";
            if (group == WorkspaceTaskGroup.Updated) return "\uE73E";
            if (group == WorkspaceTaskGroup.CheckNeeded) return "\uE72C";
            if (group == WorkspaceTaskGroup.NoNewInformation) return "\uE8D1";
            if (group == WorkspaceTaskGroup.Ignored) return "\uE711";
            if (group == WorkspaceTaskGroup.NeedsRecovery) return "\uE7BA";
            if (group == WorkspaceTaskGroup.NotFound) return "\uE711";
            return "\uE7BA";
        }
        // Common destination shortcuts; detailed status filters share the same view state.
        private Button NavigationTab(string title, Brush accent, int index, out TextBlock number)
        {
            var line = new StackPanel {Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center};
            var label = Label(title, 14, Text);
            label.FontWeight = FontWeights.SemiBold;
            line.Children.Add(label);
            number = Label("—", 18, accent);
            number.FontWeight = FontWeights.SemiBold;
            number.Margin = new Thickness(9, 0, 0, 0);
            line.Children.Add(number);
            var button = new Button {Content = line, Background = Background,
                BorderBrush = SoftStroke, BorderThickness = new Thickness(0, 0, 0, 3),
                Padding = new Thickness(12, 10, 12, 9),
                Margin = new Thickness(0, 0, 6, 0), ToolTip = "Show " + title};
            button.Click += (sender, args) => {ShowLibraryView(); scope.SelectedIndex = index;};
            navigation.Add(button);
            return button;
        }
        private void UpdateNavigation()
        {
            int active = scope == null ? -1 : scope.SelectedIndex;
            if (active != ImproveView && active != 1) active = -1;
            for (int index = 0; index < navigation.Count; index++)
            {
                navigation[index].BorderBrush = index == active ? Accent : SoftStroke;
                navigation[index].Background = index == active ? PanelRaised : Background;
            }
        }
        private static Border ArtworkTile(Image image, string label, double width, double height)
        {
            var tile = Frame(Panel, SoftStroke, new Thickness(4));
            tile.Margin = new Thickness(0, 0, 6, 5);
            tile.Width = width + 10;
            var body = new StackPanel();
            image.Width = width; image.Height = height;
            image.Stretch = Stretch.Uniform;
            body.Children.Add(image);
            var name = Label(label, 10, Muted);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, 4, 0, 0);
            body.Children.Add(name);
            tile.Child = body;
            return tile;
        }
        private static DataGridTemplateColumn StatusColumn()
        {
            var column = new DataGridTemplateColumn {Header = "Status", IsReadOnly = true,
                SortMemberPath = "Status"};
            var template = new DataTemplate();
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var icon = new FrameworkElementFactory(typeof(TextBlock));
            icon.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            icon.SetValue(TextBlock.FontSizeProperty, 13d);
            icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 7, 0));
            icon.SetBinding(TextBlock.TextProperty, new Binding("StatusGlyph"));
            icon.SetBinding(TextBlock.ForegroundProperty, new Binding("StatusBrush"));
            row.AppendChild(icon);
            var caption = new FrameworkElementFactory(typeof(TextBlock));
            caption.SetValue(TextBlock.FontSizeProperty, 13d);
            caption.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            caption.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            caption.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            caption.SetBinding(TextBlock.TextProperty, new Binding("Status"));
            caption.SetBinding(TextBlock.ForegroundProperty, new Binding("StatusBrush"));
            row.AppendChild(caption);
            template.VisualTree = row;
            column.CellTemplate = template;
            return column;
        }
        private static string Name(WorkspaceTaskGroup group)
        {
            switch (group)
            {
                case WorkspaceTaskGroup.Suggestions: return "Suggested";
                case WorkspaceTaskGroup.NeedsChoice: return "Needs review";
                case WorkspaceTaskGroup.NotFound: return "No catalog match";
                case WorkspaceTaskGroup.CheckNeeded: return "To check";
                case WorkspaceTaskGroup.NoNewInformation: return "Complete";
                case WorkspaceTaskGroup.Updated: return "Complete";
                case WorkspaceTaskGroup.Ignored: return "Ignored";
                case WorkspaceTaskGroup.CouldNotCheck: return "Lookup unsuccessful";
                case WorkspaceTaskGroup.NeedsRecovery: return "Recovery needs attention";
                default: return "Needs review";
            }
        }
        internal static string StatusGlyphFor(WorkspaceTaskGroup group) {return GroupGlyph(group);}
        internal static Brush StatusBrushFor(WorkspaceTaskGroup group) {return GroupColor(group);}
        private static bool InScope(LibraryWorkspaceItem row, int selectedIndex)
        {
            return row != null && WorkspaceTaskClassifier.InView(row.Group, row.MissingMask != 0, row.CanAutoScan, selectedIndex);
        }
        private static int MissingMask(Game game)
        {
            return CatalogEnrichmentNeeds.Mask(
                MetadataPlan.Missing(game.Description), MetadataPlan.Missing(game.CoverImage),
                MetadataPlan.Missing(game.BackgroundImage), MetadataPlan.Missing(game.Icon),
                !game.ReleaseDate.HasValue,
                game.GenreIds == null || game.GenreIds.Count == 0,
                game.DeveloperIds == null || game.DeveloperIds.Count == 0,
                game.PublisherIds == null || game.PublisherIds.Count == 0,
                game.SeriesIds == null || game.SeriesIds.Count == 0);
        }
        // Mirrors the classic scan's read-only identity inputs. The local
        // v0.5.18 cache may additionally invalidate on release year changes.
        private static CatalogInput ScanInput(Game game)
        {
            int mask = MissingMask(game);
            string release=GameExtrasSnapshot.ReleaseValue(game);
            return new CatalogInput {Id = game.Id, Name = game.Name,
                Platform = CatalogCore.PlatformLabel(game.Platforms == null ? null : game.Platforms.Select(p=>p.Name)),
                TargetPlatformIds = CatalogCore.MapPlatforms(game.Platforms == null ? null : game.Platforms.Select(p=>p.Name)),
                MissingMask = mask, MissingCount = CatalogEnrichmentNeeds.Count(mask),
                SteamAppId=CatalogCore.PlayniteSteamAppId(game.PluginId,game.GameId),
                LocalReleaseYear = CatalogCore.YearFromRelease(release),LocalReleaseValue=release};
        }
        private static bool JournalIsStillApplied(EnrichmentEntry entry, Game live)
        {
            return entry != null && live != null &&
                EnrichmentPlan.IsFullyApplied(entry, live.Name, live.SortingName,
                    live.Description, live.CoverImage, live.Icon, live.BackgroundImage) &&
                EnrichmentPlan.ExtraFieldsApplied(entry, GameExtrasSnapshot.ReleaseValue(live),
                    live.GenreIds, live.DeveloperIds, live.PublisherIds, live.SeriesIds);
        }
        private void ReadLocalLibrary()
        {
            // Read all required stores before publishing any counts. A malformed
            // journal/cache must not silently relabel 500 existing games as new.
            var scanCache = new CatalogScanCache(dataPath);
            scanCache.Load();
            var ignored = new CatalogIgnored(dataPath).Load();
            var confirmations = new CatalogConfirmedIdentities(dataPath);
            confirmations.Load();
            var journal = new EnrichmentJournal(dataPath);
            var journalEntries = journal.AllEntries();
            var completed = journalEntries.Where(entry => entry.Committed && !entry.Undone)
                .GroupBy(x => x.GameId).ToDictionary(x => x.Key, x => x.ToList());
            var recovery = CatalogRecoveryConsistency.Inspect(
                journal.MediaStaging.AllStages(), journalEntries);
            recoveryBlocked = !recovery.AllowsWrites;
            var local = new List<LibraryWorkspaceItem>();
            var localGames = new Dictionary<Guid, Game>();
            var now = DateTime.UtcNow;
            foreach (var game in api.Database.Games.Where(g => g != null &&
                !String.IsNullOrWhiteSpace(g.Name) && !CatalogCore.IsTestingOnly(g.Name)))
            {
                localGames[game.Id] = game;
                var input = ScanInput(game);
                List<EnrichmentEntry> previous;
                bool applied = completed.TryGetValue(game.Id, out previous) &&
                    previous.Any(entry => JournalIsStillApplied(entry, game));
                CatalogScanRecord cached;
                bool saved = scanCache.TryGet(input, now, out cached);
                string staleChoice = saved ? null : WorkspaceRefreshPolicy.StaleChoiceKey(scanCache,input,now,
                    confirmations.Has(game.Id),reviewState.HasDraft(game.Id));
                CatalogScanRecord storedChoice = null;
                if (staleChoice != null) scanCache.TryGetStored(game.Id,out storedChoice);
                var choice=confirmations.Get(game.Id);
                bool canReplanChoice=(staleChoice!=null || (saved && (cached.IdentityConflict!=null ||
                    !WorkspaceIdentityRules.SameSaved(cached,cached.CatalogId,cached.Candidate,input)))) &&
                    WorkspaceRefreshPolicy.CanRecoverConfirmation(input,choice,storedChoice ?? cached,
                        reviewState.HasDraft(game.Id),now,journalEntries);
                WorkspaceIdentityState identity = WorkspaceIdentityState.Unknown;
                string matchTitle = "Not checked";
                string evidence = "No reusable IGDB result for this game. It may be new or its metadata may have changed.";
                if (saved)
                {
                    matchTitle = String.IsNullOrWhiteSpace(cached.Candidate) ? "(no candidate)" : cached.Candidate;
                    evidence = "Saved IGDB result, not fresh approval evidence. No metadata will be changed here.";
                    long catalogId;
                    bool confirmed = Int64.TryParse(cached.CatalogId, out catalogId) && catalogId > 0 &&
                        confirmations.TryMatch(game.Id, input.Name, input.Platform, catalogId, cached.Candidate,journalEntries);
                    var proof=cached.RestoreProof(input,catalogId);
                    if (proof!=null) reviewState.RememberStrict(proof);
                    else reviewState.ForgetStrict(game.Id);
                    if (cached.IdentityConflict!=null)
                    {
                        identity=WorkspaceIdentityState.NeedsReview;
                        evidence=cached.IdentityConflict;
                    }
                    else if (confirmed) identity = WorkspaceIdentityState.UserConfirmed;
                    else if (confirmations.Has(game.Id)) identity = WorkspaceIdentityState.NeedsReview;
                    else if (cached.Status == "Unmatched")
                    {
                        identity = WorkspaceIdentityState.Unmatched;
                        evidence = cached.Evidence;
                    }
                    else if (cached.Status == "Review") identity = WorkspaceIdentityState.NeedsReview;
                    else if (cached.Status == "Strong candidate") identity = WorkspaceIdentityState.Suggested;
                }
                // A confirmed game can need a new field check after import. Keep the
                // stale key for scan validation and never revive old approval evidence.
                bool recheckConfirmed = staleChoice != null && canReplanChoice &&
                    (storedChoice == null || (storedChoice.IdentityConflict == null &&
                    storedChoice.CatalogId == choice.IgdbId.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
                    CatalogConfirmedIdentities.SameDisplayText(storedChoice.Candidate,choice.CatalogTitle)));
                if (recheckConfirmed)
                {
                    matchTitle = choice.CatalogTitle;
                    evidence = "Your match is saved. The next scan will recheck IGDB ID " +
                        choice.IgdbId + " for missing fields.";
                }
                else if (staleChoice != null)
                {
                    identity = WorkspaceIdentityState.NeedsReview;
                    matchTitle = storedChoice == null ? (choice==null ? "Previous choice needs review" : choice.CatalogTitle) : storedChoice.Candidate;
                    evidence = "The previous choice is retained but is not valid for the current local snapshot. " +
                        (storedChoice == null ? (choice==null ? "" : "Previous IGDB ID: " + choice.IgdbId + ". ") : "Previous IGDB ID: " + storedChoice.CatalogId + ". ") +
                        (canReplanChoice ? "The next scan will recheck the confirmed ID." : "Choose the correct identity again.");
                }
                // A draft or conflicting confirmation must remain available for review.
                bool noAdditions = saved && !reviewState.HasDraft(game.Id) &&
                    (identity == WorkspaceIdentityState.UserConfirmed ||
                        (identity == WorkspaceIdentityState.Suggested && !confirmations.Has(game.Id) && cached.HasCurrentPolicyBinding())) &&
                    cached.HasRecentNoAdditions(input, now);
                bool noCandidateAdditions=saved && choice==null &&
                    !WorkspaceRefreshPolicy.PreserveChoice(cached,false,reviewState.HasDraft(game.Id)) &&
                    cached.HasRecentCandidateNoAdditions(input,now);
                bool discoveryDue=saved && !WorkspaceRefreshPolicy.PreserveChoice(cached,choice!=null,reviewState.HasDraft(game.Id)) &&
                    (!cached.HasRecentAssessment(now) || cached.CandidateCheckIncomplete) &&
                    !noAdditions && !noCandidateAdditions;
                bool candidateCheckIncomplete=saved && !reviewState.HasDraft(game.Id) && cached.CandidateCheckIncomplete;
                bool checkedNoMatch=saved && !reviewState.HasDraft(game.Id) &&
                    cached.HasRecentNoCompatibleMatch(input,choice,now);
                bool uncheckedAbsence=saved && !checkedNoMatch &&
                    (cached.Status=="Unmatched" || cached.NoCompatibleMatch);
                if (checkedNoMatch)
                {
                    identity=WorkspaceIdentityState.Unmatched;
                    evidence=cached.Evidence;
                }
                bool exactFieldsIncomplete=saved && (cached.IncompleteFieldMask & input.MissingMask)!=0 &&
                    (identity==WorkspaceIdentityState.UserConfirmed || cached.HasFreshProof(now)) &&
                    !reviewState.HasDraft(game.Id);
                if (noCandidateAdditions) evidence=CatalogScanRecord.CandidateNoAdditionsReason;
                if (candidateCheckIncomplete) evidence=cached.Evidence;
                if (exactFieldsIncomplete) evidence="Incomplete IGDB fields: "+
                    CatalogEnrichmentNeeds.Describe(cached.IncompleteFieldMask & input.MissingMask);
                var state = new WorkspaceTaskInput {
                    Lookup = candidateCheckIncomplete || exactFieldsIncomplete ? WorkspaceLookupState.Failed :
                        uncheckedAbsence || recheckConfirmed ? WorkspaceLookupState.NotChecked :
                        saved || staleChoice != null ? WorkspaceLookupState.Saved : WorkspaceLookupState.NotChecked,
                    Identity = identity,
                    Fields = noAdditions ? WorkspaceFieldsState.VerifiedNoChanges :
                        noCandidateAdditions ? WorkspaceFieldsState.NoCandidateAdditions : WorkspaceFieldsState.Potential,
                    Write = ignored.Contains(game.Id) ? WorkspaceWriteState.Ignored :
                        applied ? WorkspaceWriteState.Applied : WorkspaceWriteState.NotApplied,
                    HasSupportedMetadataGaps = input.MissingCount > 0
                };
                var decision = WorkspaceTaskClassifier.Classify(state);
                local.Add(new LibraryWorkspaceItem {
                    GameId = game.Id, Title = input.Name, Platform = input.Platform,
                    Source = game.Source == null ? "" : (game.Source.Name ?? "").Trim(),
                    Candidate = matchTitle, Group = decision.Group,
                    Status = decision.Group == WorkspaceTaskGroup.NoNewInformation && input.MissingCount > 0 ?
                        decision.NextAction : Name(decision.Group),
                    NextAction = decision.NextAction, Missing = CatalogEnrichmentNeeds.Describe(input.MissingMask),
                    Detail = evidence, FromSaved = saved || staleChoice != null,
                    StaleChoiceKey = staleChoice, CanReplanChoice = canReplanChoice || discoveryDue,
                    IdentityConflict=saved ? cached.IdentityConflict : storedChoice==null ? null : storedChoice.IdentityConflict,
                    CachedCatalogId = saved ? cached.CatalogId : null,
                    CachedCatalogName = saved ? cached.Candidate : null,
                    CachedMatchStatus = saved ? cached.Status : null,
                    CachedEvidence = saved ? cached.Evidence : null,
                    CachedScore = saved ? cached.Score : null,
                    CachedScannedUtc = saved ? cached.ScannedUtc : null,
                    MissingMask = input.MissingMask, IdentityConfirmed = identity == WorkspaceIdentityState.UserConfirmed,
                    SuggestedCoverId = saved ? cached.CoverId : null,
                    SuggestedScreenshotId = saved ? cached.ScreenshotId : null,
                    CachedFieldHints = saved ? cached.AvailableMetadata : null
                });
            }
            // Complete the read before publishing it; failed cache/journal loads
            // cannot silently replace valid state with an empty 'new games' queue.
            var keepSelection = new HashSet<Guid>(Highlighted().Select(x=>x.GameId));
            Guid keepFocus = table == null ? Guid.Empty :
                ((table.SelectedItem as LibraryWorkspaceItem) == null ? Guid.Empty :
                    ((LibraryWorkspaceItem)table.SelectedItem).GameId);
            reviewReleaseOrigins=journalEntries.Where(e=>e.Committed && !e.Undone && e.ChangedRelease)
                .GroupBy(e=>e.GameId).ToDictionary(g=>g.Key,g=>g.First().AfterRelease);
            knownGames.Clear();
            foreach (var pair in localGames) knownGames.Add(pair.Key, pair.Value);
            items.Clear();
            items.AddRange(local.OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase));
            var rowsById = local.ToDictionary(row => row.GameId);
            // A refresh, identity correction, cache reset, or modified game snapshot
            // invalidates the earlier fresh evidence before another review can open.
            foreach (var key in reviewState.StrictIds.ToList())
            {
                LibraryWorkspaceItem savedRow;
                Game currentGame;
                if (!rowsById.TryGetValue(key,out savedRow) || !knownGames.TryGetValue(key,out currentGame) ||
                    !FreshStrictReady(savedRow,ScanInput(currentGame)))
                    reviewState.ForgetStrict(key);
            }
            markedIds.RemoveWhere(id => !rowsById.ContainsKey(id) || !rowsById[id].CanMark);
            bulkMarking = true;
            try
            {
                foreach (var item in items)
                {
                    item.MarkedChanged = OnMarkedChanged;
                    item.Marked = item.CanMark && markedIds.Contains(item.GameId);
                }
            }
            finally {bulkMarking = false;}
            needsSetup = !new CatalogCredentialStore(dataPath).HasSavedCredentials;
            noticeFrame.Visibility = recoveryBlocked || needsSetup || items.Count == 0 ?
                Visibility.Visible : Visibility.Collapsed;
            notice.Text = recoveryBlocked ? "Imports and undo are paused. Check the interrupted update before making changes." :
                items.Count == 0 ? "No games found. Add games in Playnite, then reload the library." :
                "Connect to the Internet Game Database (IGDB) once to find missing game details and artwork.";
            noticeAction.Visibility=noticeFrame.Visibility;
            SetReviewAction(noticeAction,recoveryBlocked ? "\uE721" : items.Count==0 ? "\uE72C" : "\uE774",
                recoveryBlocked ? "Recovery status" : items.Count==0 ? "Reload library" : "Connect IGDB",
                !BusyForNavigation(),true);
            var counts = Enumerable.Range(0, LibraryViews.Length)
                .Select(index => items.Count(x => InScope(x, index))).ToArray();
            UpdateLibraryViewCounts(counts);
            metricChoices.Text = counts[1].ToString();
            metricImprove.Text = counts[ImproveView].ToString();
            notice.Foreground = recoveryBlocked ? Warning : Text;
            noticeFrame.BorderBrush = recoveryBlocked ? Warning : SoftStroke;
            // Rebuild platform options without firing partial-state filters mid-reload.
            var oldPlatform = platformFilter == null ? null : platformFilter.SelectedItem as string;
            if (platformFilter != null)
            {
                platformFilter.Items.Clear();
                platformFilter.Items.Add("All platforms");
                foreach (var platform in items.Select(x => x.Platform).Where(x => !String.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    platformFilter.Items.Add(platform);
                // Source is a display-only Playnite library facet, not a console
                // alias or IGDB match criterion. Keep it in the existing filter.
                foreach (var source in items.Select(x => x.Source).Where(x =>
                    !String.IsNullOrWhiteSpace(x) && x.Length + SourceFacetPrefix.Length <= 256)
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    platformFilter.Items.Add(SourceFacetPrefix + source);
                platformFilter.SelectedItem = oldPlatform != null &&
                    platformFilter.Items.Contains(oldPlatform) ? oldPlatform : "All platforms";
            }
            restoringSelection = true;
            try
            {
                table.ItemsSource = null;
                table.ItemsSource = items;
                ApplyFilter();
                var currentView = CollectionViewSource.GetDefaultView(table.ItemsSource);
                LibraryWorkspaceItem focused;
                if (rowsById.TryGetValue(keepFocus, out focused) && currentView.Contains(focused))
                    table.SelectedItem = focused;
                if (keepSelection.Count > 0)
                {
                    table.SelectedItems.Clear();
                    if (focused != null && keepSelection.Contains(focused.GameId) && currentView.Contains(focused))
                        table.SelectedItems.Add(focused);
                    foreach (var row in currentView.Cast<object>().OfType<LibraryWorkspaceItem>())
                        if (keepSelection.Contains(row.GameId) && !table.SelectedItems.Contains(row)) table.SelectedItems.Add(row);
                }
            }
            finally { restoringSelection = false; }
            UpdateSelectionSummary();
            UpdateScanControls();
        }
        private void UpdateLibraryViewCounts(int[] counts)
        {
            if (scope==null) return;
            for (int i=0;i<LibraryViews.Length;i++)
                ((ComboBoxItem)scope.Items[i]).Content=LibraryViews[i]+" ("+(counts==null?"—":counts[i].ToString())+")";
        }
        private void OnMarkedChanged(LibraryWorkspaceItem item)
        {
            if (item.Marked && item.CanMark)
            {
                if (!markedIds.Contains(item.GameId) &&
                    !WorkspaceReviewHandoff.CanAddMarks(markedIds.Count, 1))
                {
                    // A checkbox must not create a selection the review cannot open.
                    // Reverting the checkbox triggers one ordinary unmark callback.
                    item.Marked = false;
                    if (scanStatus != null) scanStatus.Text =
                        "Review is limited to 1000 marked games at once. Unmark some first.";
                    return;
                }
                markedIds.Add(item.GameId);
            }
            else markedIds.Remove(item.GameId);
            if (!bulkMarking) {UpdateSelectionSummary(); UpdateScanControls();}
        }
        private List<LibraryWorkspaceItem> Highlighted()
        {
            return table == null ? new List<LibraryWorkspaceItem>() :
                table.SelectedItems.OfType<LibraryWorkspaceItem>().ToList();
        }
        private bool bulkMarking;
        private void MarkHighlighted(bool mark)
        {
            if (BusyForNavigation() || ShowingScanResults) return;
            var highlighted = Highlighted().Where(x => x.CanMark).ToList();
            int additions = mark ? highlighted.Count(x => !x.Marked) : 0;
            if (mark && !WorkspaceReviewHandoff.CanAddMarks(markedIds.Count, additions))
            {
                if (scanStatus != null) scanStatus.Text =
                    "Cannot mark selected games: review is limited to 1000 games. " +
                    "Unmark some games or narrow your selection first.";
                return;
            }
            bulkMarking = true;
            try {foreach (var item in highlighted) item.Marked = mark;}
            finally {bulkMarking = false;
                UpdateSelectionSummary(); UpdateScanControls();}
        }
        // A filtered view is an explicit, read-only selection scope, not import approval.
        // Hidden games and ineligible games are never added by this shortcut.
        private void MarkShown(bool mark)
        {
            if (BusyForNavigation() || ShowingScanResults ||
                table == null || table.ItemsSource == null) return;
            var shown = table.Items.Cast<object>().OfType<LibraryWorkspaceItem>()
                .Where(x => x.CanMark && x.Marked != mark).ToList();
            if (mark && !WorkspaceReviewHandoff.CanAddMarks(markedIds.Count, shown.Count))
            {
                if (scanStatus != null) scanStatus.Text =
                    "Cannot mark all shown: this would exceed the 1000-game review limit. " +
                    "Narrow the filter or unmark some games first; no marks changed.";
                UpdateSelectionSummary();
                return;
            }
            bulkMarking = true;
            try { foreach (var item in shown) item.Marked = mark; }
            finally {bulkMarking = false;
                UpdateSelectionSummary(); UpdateScanControls();}
            if (scanStatus != null) scanStatus.Text = (mark ? "Marked " : "Unmarked ") +
                shown.Count + " visible eligible game(s). No metadata changed.";
        }
        private void ClearMarks()
        {
            if (BusyForNavigation() || ShowingScanResults) return;
            bulkMarking = true;
            try {foreach (var item in items.Where(x => x.Marked).ToList()) item.Marked = false;}
            finally {bulkMarking = false; UpdateSelectionSummary();}
            markedIds.Clear();
            UpdateSelectionSummary(); UpdateScanControls();
        }
        private void UpdateSelectionSummary()
        {
            if (markTraySummary == null) return;
            var highlightedRows = Highlighted();
            int highlighted = highlightedRows.Count;
            var visible = table == null || table.ItemsSource == null ? new List<LibraryWorkspaceItem>() :
                table.Items.Cast<object>().OfType<LibraryWorkspaceItem>().Where(x=>x.CanMark).ToList();
            int visibleMarked = visible.Count(x=>x.Marked);
            if (markShownCheck != null)
            {
                markShownCheck.IsEnabled = !BusyForNavigation() && !ShowingScanResults && visible.Count > 0;
                markShownCheck.IsChecked = visibleMarked == 0 ? (bool?)false :
                    visibleMarked == visible.Count ? (bool?)true : null;
            }
            if (clearHighlight!=null) clearHighlight.Visibility=highlighted>0 ? Visibility.Visible : Visibility.Collapsed;
            markTraySummary.Text = highlighted + " selected" +
                (markedIds.Count == 0 ? "" : " · " + markedIds.Count + " saved for later" +
                    (markedIds.Count > visibleMarked ? " (" + (markedIds.Count - visibleMarked) + " outside this view)" : ""));
            if (savedSelectionColumn != null)
                savedSelectionColumn.Visibility = markedIds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        // Presentation-only facet. This never changes CatalogInput.Platform,
        // source trust, selections outside the view, or approved import plans.
        private static bool MatchesPlatformOrSource(LibraryWorkspaceItem row, string chosen)
        {
            if (row == null) return false;
            if (String.IsNullOrEmpty(chosen) || chosen == "All platforms") return true;
            if (chosen.StartsWith(SourceFacetPrefix, StringComparison.Ordinal))
                return String.Equals(row.Source,chosen.Substring(SourceFacetPrefix.Length),
                    StringComparison.OrdinalIgnoreCase);
            return String.Equals(row.Platform,chosen,StringComparison.OrdinalIgnoreCase);
        }
        private void ApplyFilter()
        {
            if (table == null || table.ItemsSource == null || scope == null || search == null) return;
            var view = CollectionViewSource.GetDefaultView(table.ItemsSource);
            if (view == null) return;
            var term = (search.Text ?? "").Trim();
            int selected = scope.SelectedIndex;
            var platform = platformFilter == null ? "All platforms" : platformFilter.SelectedItem as string;
            Guid focusedId = (table.SelectedItem as LibraryWorkspaceItem) == null ? Guid.Empty :
                ((LibraryWorkspaceItem)table.SelectedItem).GameId;
            view.Filter = obj => {
                var row = obj as LibraryWorkspaceItem;
                if (row == null || !InScope(row, selected)) return false;
                if (!MatchesPlatformOrSource(row, platform)) return false;
                return term.Length == 0 ||
                    ((row.Title ?? "") + " " + (row.Platform ?? "") + " " +
                     (row.Source ?? "") + " " + (row.Candidate ?? "") + " " + (row.Status ?? ""))
                        .IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
            };
            // Setting Filter refreshes the view. Do not refresh it a second time.
            overviewCurrent=false;
            var visible = view.Cast<object>().OfType<LibraryWorkspaceItem>().ToList();
            var focused = visible.FirstOrDefault(x => x.GameId == focusedId);
            if (focused != null && !Highlighted().Contains(focused)) table.SelectedItem = focused;
            // A new view must never replace a filtered-out selection with a different game.
            else if (table.SelectedItem != null && !view.Contains(table.SelectedItem))
                table.SelectedItems.Clear();
            if (listSummary != null)
                listSummary.Text = visible.Count + " shown of " + items.Count +
                    (visible.Count == 0 ? (selected==ImproveView && term.Length==0 && platform=="All platforms" ?
                        " — No games need improvement right now." : " — No matches. Clear search or filters.") :
                    " games");
            UpdateSelectionSummary();
            UpdateNavigation();
            UpdateScanControls();
        }
        private static BitmapSource LoadLocalArtwork(string path, int decodeWidth)
        {
            // Never fetch URL artwork during passive browsing. Some Playnite
            // fields may hold HTTPS URLs or inaccessible local paths.
            if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) ||
                !File.Exists(path) || new FileInfo(path).Length > 24 * 1024 * 1024) return null;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = decodeWidth;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
        }
        private bool ShowExisting(Image target, string imageId, int decodeWidth)
        {
            target.Source = null;
            if (String.IsNullOrWhiteSpace(imageId)) return false;
            try
            {
                var path = api.Database.GetFullFilePath(imageId);
                target.Source = LoadLocalArtwork(path, decodeWidth);
            }
            catch (Exception) {target.Source = null;}
            return target.Source != null;
        }
        private void ClearSuggestedArtwork()
        {
            if (suggestedCover != null) suggestedCover.Source = null;
            if (suggestedScreenshot != null) suggestedScreenshot.Source = null;
        }
        private static BitmapImage SuggestedArtworkImage(string id, string size, int decodeWidth)
        {
            if (!MetadataPlan.SafeImageId(id)) return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.DecodePixelWidth = decodeWidth;
            image.CacheOption = BitmapCacheOption.OnDemand;
            image.UriSource = new Uri("https://images.igdb.com/igdb/image/upload/t_" + size + "/" + id + ".jpg", UriKind.Absolute);
            image.EndInit();
            return image;
        }

        private void LoadSuggestedArtwork()
        {
            var item = table == null ? null : table.SelectedItem as LibraryWorkspaceItem;
            ClearSuggestedArtwork();
            if (item == null || !item.FromSaved) return;
            // Opt-in HTTPS image previews from saved IGDB image IDs only;
            // not new IGDB searches, identity confirmation or write evidence.
            try
            {
                suggestedCover.Source = SuggestedArtworkImage(item.SuggestedCoverId, "cover_big", 240);
                suggestedScreenshot.Source = SuggestedArtworkImage(item.SuggestedScreenshotId, "screenshot_med", 280);
                artworkNote.Text = "Suggested images come from a saved catalog candidate, not a verified match.";
            }
            catch (Exception ex)
            {
                ClearSuggestedArtwork();
                artworkNote.Text = "Suggested artwork is unavailable: " + ex.Message;
            }
        }
        // A saved lookup can hint at available imagery/summary, but only a live
        // exact-ID preflight can establish actual field additions. Never write
        // "2 to add" based solely on the locally cached candidate.
        private static List<WorkspaceFieldPreviewRow> FieldPreview(LibraryWorkspaceItem row)
        {
            var rows = new List<WorkspaceFieldPreviewRow>();
            if (row == null) return rows;
            var fields = new[] {
                new {Title="Description", Bit=1, Hint="description"},
                new {Title="Cover", Bit=2, Hint="cover"},
                new {Title="Background", Bit=4, Hint="screenshot"},
                new {Title="Icon", Bit=8, Hint="cover"},
                new {Title="Release date", Bit=16, Hint=""},
                new {Title="Genres", Bit=32, Hint=""},
                new {Title="Developers", Bit=64, Hint=""},
                new {Title="Publishers", Bit=128, Hint=""},
                new {Title="Series", Bit=256, Hint=""}
            };
            foreach (var field in fields)
            {
                bool missing = (row.MissingMask & field.Bit) != 0;
                if (!missing && field.Title != "Cover") continue;
                bool hinted = missing && field.Hint.Length != 0 &&
                    (" " + (row.CachedFieldHints ?? "").Replace(',', ' ').Replace(';', ' ') + " ")
                    .IndexOf(" " + field.Hint + " ", StringComparison.OrdinalIgnoreCase) >= 0;
                rows.Add(new WorkspaceFieldPreviewRow {
                    Field = field.Title,
                    Current = missing ? "Missing" : "Present",
                    Proposed = !missing ? "Keep existing" :
                        hinted ? "Candidate may have it · verify" : "Check live availability"
                });
            }
            rows.Add(new WorkspaceFieldPreviewRow {Field = "Display title", Current = row.Title,
                Proposed = "Keep existing · renaming is separate"});
            return rows;
        }
        private void MoveFocused(int offset)
        {
            if (table == null) return;
            var visible = table.Items.Cast<object>().OfType<LibraryWorkspaceItem>().ToList();
            if (visible.Count == 0) return;
            var focused = table.SelectedItem as LibraryWorkspaceItem;
            int at = visible.FindIndex(x => focused != null && x.GameId == focused.GameId);
            int next = Math.Max(0, Math.Min(visible.Count - 1, at + offset));
            // Navigation highlights; it never toggles an import mark.
            table.SelectedItem = visible[next];
            table.ScrollIntoView(visible[next]);
            table.Focus();
        }
        // Keep the user's place across the existing, separately approved review.
        private static bool NeedsManualIdentity(LibraryWorkspaceItem row)
        {
            long catalogId;
            return row != null && row.FromSaved && row.CanMark &&
                (row.IdentityConflict!=null || !Int64.TryParse(row.CachedCatalogId, out catalogId) || catalogId <= 0 ||
                 String.IsNullOrWhiteSpace(row.CachedCatalogName));
        }
        private void ReviewFocusedGame()
        {
            if (BusyForNavigation() || table == null) return;
            var row = table.SelectedItem as LibraryWorkspaceItem;
            if (row == null || !row.CanMark || !row.FromSaved) return;
            if (needsSetup) {ShowIgdbSettings();return;}
            if (row.Group==WorkspaceTaskGroup.NotFound || row.Group==WorkspaceTaskGroup.NoNewInformation)
            {
                ShowIdentitySearch(row.GameId,false);
                return;
            }
            OpenWorkspaceReview(new WorkspaceReviewHandoff(new[]{row.GameId}),null,row.GameId);
        }
        private void ShowMarkedPreview(Guid focusedGameId)
        {
            if (BusyForNavigation()) return;
            WorkspaceReviewHandoff reviewScope;
            try { reviewScope = WorkspaceReviewHandoff.ForReviewScope(markedIds, focusedGameId); }
            catch (ArgumentException ex)
            {
                api.Dialogs.ShowMessage(ex.Message + " Unmark games or choose a smaller filtered set. " +
                    "No metadata was changed.", "Review selection unavailable");
                return;
            }
            var chosen = reviewScope.Filter(items, x => x.GameId)
                .OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ToList();
            if (chosen.Count != reviewScope.Count || chosen.Any(x => !x.CanMark))
            {
                api.Dialogs.ShowMessage("A selected game is no longer eligible. Reload the library " +
                    "before reviewing; no metadata changed.", "Review selection changed");
                return;
            }
            // Resolve prerequisites before constructing a review that cannot proceed.
            // Other preview marks are unchanged; a corrected identity must still
            // receive an independent confirmation, live field check, and approval.
            var unscanned = chosen.FirstOrDefault(x => !x.FromSaved);
            if (unscanned != null)
            {
                api.Dialogs.ShowMessage("Scan " + unscanned.Title + " using Review first " +
                    "in the workspace. The saved lookup is required before identity review. " +
                    "No metadata was changed.", "Scan required before review");
                return;
            }
            var unresolved = chosen.FirstOrDefault(NeedsManualIdentity);
            if (unresolved != null)
            {
                // Only this focused identity is corrected. Never widen to marks.
                if (ShowIdentitySearch(unresolved.GameId, false))
                    ShowMarkedPreview(focusedGameId);
                return;
            }
            PrepareReviewSelection(reviewScope, chosen, null);
        }

        private void PrepareReviewSelection(WorkspaceReviewHandoff reviewScope, List<LibraryWorkspaceItem> chosen, string notice)
        {
            var recheck = chosen.Where(x => x.CachedMatchStatus == "Strong candidate" && !NativeIdentityReady(x)).ToList();
            if (recheck.Count == 0)
                ShowReviewSelection(reviewScope, chosen, notice);
            else
                VerifyFreshStrictEvidence(recheck, message => {
                    var current = reviewScope.Filter(items, x => x.GameId)
                        .OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase).ToList();
                    if (current.Count != reviewScope.Count || current.Any(x => !x.CanMark || !x.FromSaved || NeedsManualIdentity(x)))
                    {
                        scanStatus.Text = "Review selection changed during verification. Review the current selection again.";
                        return;
                    }
                    ShowReviewSelection(reviewScope, current, (notice == null ? "" : notice + " ") + message);
                });
        }

        private void ShowReviewSelection(WorkspaceReviewHandoff reviewScope, List<LibraryWorkspaceItem> chosen, string notice)
        {
            while (reviewScope != null)
            {
                var reduced = ShowReviewPlan(reviewScope, chosen, notice);
                if (reduced == null) {SafeReload(); return;}
                reviewScope = reduced.Item1;
                notice = reduced.Item2;
                if (reviewScope != null) chosen = reviewScope.Filter(chosen, x => x.GameId);
            }
            scanStatus.Text = notice;
        }

        private List<WorkspaceBatchReviewRow> BuildWorkspaceReviewPlan(WorkspaceReviewHandoff reviewScope)
        {
            var all = items.Select(x => {
                Game live;
                if (!knownGames.TryGetValue(x.GameId, out live) || live == null)
                    throw new InvalidOperationException("A Playnite game was removed. Reload before reviewing.");
                var input = ScanInput(live);
                return new WorkspaceBatchReviewInput {
                    GameId=x.GameId, GameName=input.Name, Platform=input.Platform,
                    MissingMask=input.MissingMask, MissingCount=input.MissingCount,
                    LocalReleaseYear=input.LocalReleaseYear, Marked=reviewScope.Includes(x.GameId),
                    Saved=x.FromSaved, Confirmed=x.IdentityConfirmed,
                    StrictEvidence=FreshStrictReady(x,input),
                    Completed=x.Group==WorkspaceTaskGroup.Updated,
                    Ignored=!x.CanMark && x.Group!=WorkspaceTaskGroup.Updated,
                    CandidateId=x.CachedCatalogId, CandidateTitle=x.CachedCatalogName,
                    MatchStatus=FreshStrictReady(x,input)?"Strong candidate":x.CachedMatchStatus,
                    DraftState=reviewScope.Includes(x.GameId)?CurrentDraft(x):null
                };
            }).ToList();
            var library = api.Database.Games.Where(g=>g!=null).Select(g=>
                Tuple.Create(g.Id,g.Name,CatalogCore.PlatformLabel(g.Platforms == null ? null : g.Platforms.Select(p=>p.Name)))).ToList();
            return WorkspaceBatchReview.Preview(all, library);
        }

        private Tuple<WorkspaceReviewHandoff,string> ShowReviewPlan(WorkspaceReviewHandoff reviewScope,
            List<LibraryWorkspaceItem> chosen, string notice)
        {
            // Native batch preview uses the EXISTING pure review planner. Never
            // infer strict evidence from restored scores or cached suggestions.
            List<WorkspaceBatchReviewRow> plan;
            try
            {
                plan = BuildWorkspaceReviewPlan(reviewScope);
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage(ex.Message, "Review selection needs attention");
                return null;
            }
            Tuple<WorkspaceReviewHandoff,string> reduced = null;
            var dialog = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton = false});
            // One marked game and one focused game use the SAME compact plan.
            // The number of games, not the entry point, determines the layout;
            // exact GameId scope still comes exclusively from reviewScope.
            bool singleGameReview = chosen.Count == 1;
            dialog.Title = singleGameReview ? "Game — proposed review plan" :
                "Selected games — proposed review plan";
            FitWindow(dialog, singleGameReview ? 880 : 1050, singleGameReview ? 350 : 600, 570, 320);
            dialog.Owner = window; dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dialog.Background = Background;
            var root = new DockPanel {Margin = new Thickness(15)};
            var title = Label((singleGameReview ?
                "Review: " + chosen[0].Title :
                chosen.Count + " selected games") +
                " · Not yet approved", 19, Text);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
            // Group prerequisites separately from the final decision. The
            // original button instances still own all enablement and callbacks.
            var actions = new StackPanel {Margin = new Thickness(0, 10, 0, 0)};
            var preparationActions = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Left};
            var decisionActions = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 7, 0, 0)};
            actions.Children.Add(preparationActions);
            actions.Children.Add(decisionActions);
            DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
            var closeReviewButton = ActionButton("Close review", "\uE8BB", () => dialog.Close());
            bool needsConfirmation = chosen.Any(x => !NativeIdentityReady(x));
            var liveStatus = Label((notice == null ? "" : notice + " ") + (needsConfirmation ?
                "Confirm the matches that need review, then check available fields." :
                "Check available fields to see the proposed changes."), 12, Muted);
            liveStatus.Margin = new Thickness(0, 7, 0, 4);
            DockPanel.SetDock(liveStatus, Dock.Bottom);
            root.Children.Add(liveStatus);
            DataGrid grid = null;
            // A verified live field result belongs only to this modal review.
            // It cannot authorize imports and is discarded on a new check.
            var verifiedTargets = new Dictionary<Guid, WorkspaceLiveBatchTarget>();
            var verifiedDetails = new Dictionary<Guid,List<WorkspaceVerifiedFieldRow>>();
            // Both paths can use temporary strict proof, with a fresh resolver
            // check immediately before each journaled write.
            var nativeApplyButton = ActionButton("Review changes...", "\uE8FB", () =>
                StartNativeSingleImport(chosen,plan,dialog,liveStatus,
                    verifiedTargets,verifiedDetails), true);
            nativeApplyButton.IsEnabled=false;
            nativeApplyButton.ToolTip="Requires a confirmed or freshly verified identity, complete exact-field check, " +
                "itemized final approval and a restorable backup. Uses the original journaled writer.";
            var nativeBatchButton = ActionButton("Review changes...", "\uE8FB", () =>
                StartNativeConfirmedBatch(chosen,plan,dialog,liveStatus,
                    verifiedTargets,verifiedDetails), true);
            nativeBatchButton.IsEnabled=false;
            nativeBatchButton.ToolTip="Requires two or more confirmed or freshly strict-verified IGDB identities, " +
                "complete exact-field verification, one itemized approval, and a restorable backup. " +
                "Isolated pre-write failures may be skipped; safety failures stop the batch. Completed games remain independently undoable.";
            Button detailsButton = null;
            detailsButton = ActionButton("View field-by-field plan", "\uE8A7", () => {
                try {ShowVerifiedBatchDetails(dialog,plan,verifiedTargets,verifiedDetails);}
                catch (Exception ex)
                {
                    verifiedTargets.Clear();verifiedDetails.Clear();
                    detailsButton.IsEnabled=false;
                    detailsButton.Visibility=Visibility.Collapsed;
                    nativeApplyButton.IsEnabled=false;nativeBatchButton.IsEnabled=false;
                    liveStatus.Text="Field plan invalidated. Recheck exact IGDB fields.";
                    api.Dialogs.ShowMessage("Field plan invalidated: " + ex.Message +
                        "\nNo metadata changed.","Field review unavailable");
                }
            });
            detailsButton.IsEnabled = false;
            detailsButton.Visibility = Visibility.Collapsed; // Not relevant before a complete field check.
            detailsButton.ToolTip = "View current Playnite values and IGDB field availability after every exact check succeeds. No import is approved here.";
            var continueButton = ActionButton("Review checked games only", "\uE8FB", () => {
                var excluded = new HashSet<Guid>(chosen.Where(x => !verifiedTargets.ContainsKey(x.GameId)).Select(x => x.GameId));
                if (excluded.Count == 0 || excluded.Count == chosen.Count || checkingBatchFields) return;
                reduced = Tuple.Create(reviewScope.Excluding(excluded),
                    excluded.Count + " unchecked or blocked game(s) left out of this review.");
                dialog.Close();
            });
            continueButton.Visibility = Visibility.Collapsed;
            Button liveCheckButton = null;
            liveCheckButton = ActionButton("Check exact fields (read-only)", "\uE721", () =>
                CheckMarkedLiveFields(chosen, plan, grid, dialog, liveStatus,
                    liveCheckButton, detailsButton, nativeApplyButton,
                    nativeBatchButton,verifiedTargets,verifiedDetails,continueButton));
            Button confirmBatchIdentitiesButton = null;
            confirmBatchIdentitiesButton = ActionButton("Review unconfirmed identities...", "\uE8A7", () =>
                ConfirmMarkedIdentities(chosen,plan,dialog,grid,liveStatus,
                    nativeApplyButton,nativeBatchButton,detailsButton,
                    liveCheckButton,confirmBatchIdentitiesButton,
                    verifiedTargets,verifiedDetails, (excluded, message) => {
                        reduced = Tuple.Create(reviewScope.Excluding(excluded), message);
                        dialog.Close();
                    }));
            confirmBatchIdentitiesButton.ToolTip = "Review exact IGDB identities together. " +
                "Uncheck any game to leave it out of this review.";
            // One contextual Apply action per review. In particular, never show
            // a disabled batch-apply control when reviewing only one game.
            // Keep the same validation, dialogs, importer, and undo paths.
            confirmBatchIdentitiesButton.IsEnabled = needsConfirmation;
            confirmBatchIdentitiesButton.Visibility = needsConfirmation ? Visibility.Visible : Visibility.Collapsed;
            preparationActions.Children.Add(confirmBatchIdentitiesButton);
            preparationActions.Children.Add(liveCheckButton);
            preparationActions.Children.Add(detailsButton);
            decisionActions.Children.Add(continueButton);
            decisionActions.Children.Add(closeReviewButton);
            decisionActions.Children.Add(chosen.Count == 1 ? nativeApplyButton : nativeBatchButton);
            dialog.Closing += (sender, args) => {
                if (!checkingBatchFields && !nativeApplying) return;
                args.Cancel = true;
                reviewState.Import.Cancel();
                reviewState.BatchFields.Cancel();
                liveStatus.Text = "Canceling exact IGDB field checks at the next safe boundary...";
            };
            grid = new DataGrid {AutoGenerateColumns = false, IsReadOnly = true,
                CanUserAddRows = false, CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                Background = Panel, Foreground = Text,
                ColumnHeaderHeight = 34, RowHeight = Double.NaN, MinRowHeight=31};
            ConfigureReadOnlyReviewGrid(grid,true);
            if (singleGameReview)
            {
                grid.MaxHeight = 105; // One row must not fill a large blank table.
                // No ten-column horizontal scroll for one game; all exact field
                // actions remain in the existing verified details dialog.
                AddColumn(grid, "Current title", "CurrentTitle", 105,true);
                AddColumn(grid, "Title after import", "TargetTitle", 110,true);
                AddColumn(grid, "Match", "Identity", 96,true);
                AddColumn(grid, "Next step", "NextStep", 126,true);
            }
            else
            {
                // Only task-driving columns belong in the batch overview.
                // Current title duplicates Game; Proposed title duplicates
                // TargetTitle; exact per-field availability has its own plan.
                // All truncated values retain their full-text tooltips.
                AddColumn(grid, "Game", "Game", 107,true);
                AddColumn(grid, "Platform", "Platform", 80,true);
                AddColumn(grid, "Title after import", "TargetTitle", 110,true);
                AddColumn(grid, "Match", "Identity", 100,true);
                AddColumn(grid, "Next step", "NextStep", 106,true);
                AddColumn(grid, "Field check", "LiveCheck", 90,true);
                if (chosen.Any(x=>reviewState.HasDraft(x.GameId)))
                    AddColumn(grid, "Draft", "Draft", 90,true);
            }
            grid.ItemsSource = plan;
            root.Children.Add(grid);
            dialog.ContentRendered += (sender, args) => {
                var next = needsConfirmation ? confirmBatchIdentitiesButton : liveCheckButton;
                if (next.IsEnabled) next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            dialog.Content = root; dialog.ShowDialog();
            return reduced;
        }

        // Native multi-game import: either individually confirmed identities
        // OR current-session strict evidence. Each strict identity must also
        // pass a brand-new bounded resolver check at the write boundary.
        // No import begins until every marked game passes the exact field check,
        // the user sees the itemized full batch, and acknowledges a backup.
        // Native human-review path for saved suggestions. A cached Strong score
        // is NEVER converted into strict automatic import evidence. Only a
        // separate, exact-ID, per-game human Yes persists an identity decision.
        // This operation does not touch Playnite metadata or import journals.
        private void ConfirmMarkedIdentities(List<LibraryWorkspaceItem> chosen,
            List<WorkspaceBatchReviewRow> plan, Window dialog, DataGrid grid,
            TextBlock status, Button singleButton,
            Button nativeBatchButton, Button detailsButton, Button checkButton,
            Button reviewButton,
            Dictionary<Guid,WorkspaceLiveBatchTarget> verifiedTargets,
            Dictionary<Guid,List<WorkspaceVerifiedFieldRow>> verifiedDetails,
            Action<HashSet<Guid>,string> reopenReducedReview)
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying ||
                chosen == null || plan == null || chosen.Count != plan.Count) return;
            var pending = chosen.Where(x => !NativeIdentityReady(x)).ToList();
            if (pending.Count == 0)
            {
                status.Text = "All selected identities are already confirmed. Check exact fields before import.";
                return;
            }
            CatalogCredentialData credentials;
            try { credentials = IdentityCredentials(); }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage(ex.Message,"Batch identity review blocked");
                return;
            }
            // Identity changes invalidate ALL previous exact-field checks and
            // approval buttons. A fresh field comparison is mandatory afterward.
            verifiedTargets.Clear(); verifiedDetails.Clear();
            foreach (var row in plan)
            {
                row.LiveCheck="Not checked";
                row.AvailableFields="—";
            }
            grid.Items.Refresh();
            singleButton.IsEnabled=false;
            nativeBatchButton.IsEnabled=false;
            detailsButton.IsEnabled=false;
            detailsButton.Visibility=Visibility.Collapsed;
            checkButton.IsEnabled=false;
            reviewButton.IsEnabled=false;
            var rows = pending.Select(item => new BulkIdentityRow(item)).ToList();
            var cancellation = reviewState.BatchFields.Start();
            status.Text = "Checking " + rows.Count + " exact IGDB identities...";
            var review = new WorkspaceIdentityReview(dataPath);
            Task.Run(() => {
                Dictionary<long,CatalogGame> exact = null;
                string failure = null;
                try
                {
                    exact = review.FetchIdentities(rows.Where(row => row.CatalogId > 0)
                        .Select(row => row.CatalogId), credentials.ClientId, credentials.ClientSecret, cancellation);
                }
                catch (OperationCanceledException) { failure = "The identity lookup was interrupted."; }
                catch (Exception ex) { failure = ex.Message; }
                dialog.Dispatcher.BeginInvoke(new Action(() => {
                    HashSet<Guid> excluded = null;
                    string message = null;
                    try
                    {
                        if (!dialog.IsVisible) return;
                        cancellation.ThrowIfCancellationRequested();
                        if (failure != null) throw new InvalidOperationException(failure);
                        var cache = new CatalogScanCache(dataPath);
                        cache.Load();
                        var now = DateTime.UtcNow;
                        foreach (var row in rows)
                        {
                            try
                            {
                                var current = CurrentIdentityInput(row.Item);
                                CatalogScanRecord saved;
                                CatalogGame match;
                                if (!cache.TryGet(current, now, out saved) || !WorkspaceIdentityRules.SameSaved(
                                    saved, row.Item.CachedCatalogId, row.Item.CachedCatalogName, current))
                                    throw new InvalidOperationException("Saved identity changed. Reload before reviewing.");
                                if (!exact.TryGetValue(row.CatalogId, out match) ||
                                    !WorkspaceIdentityRules.MatchesExact(current, row.CatalogId, row.Item.CachedCatalogName, match))
                                    throw new InvalidOperationException("Exact IGDB identity, title or platform did not match.");
                                row.Exact = match;
                                row.Included = true;
                            }
                            catch (InvalidOperationException ex) { row.Error = ex.Message; }
                        }
                        if (!ShowBulkIdentityReview(dialog, rows))
                        {
                            status.Text = "Identity review canceled. Review identities to continue.";
                            return;
                        }
                        cancellation.ThrowIfCancellationRequested();
                        var included = rows.Where(row => row.Included && row.CanInclude).ToList();
                        if (included.Count > 0)
                        {
                            review.ConfirmBatch(included.Select(row => Tuple.Create(CurrentIdentityInput(row.Item), row.Exact)));
                            foreach (var row in included)
                            {
                                row.Item.IdentityConfirmed = true;
                                reviewState.ForgetStrict(row.Item.GameId);
                            }
                        }
                        var includedIds = new HashSet<Guid>(included.Select(row => row.Item.GameId));
                        excluded = new HashSet<Guid>(rows.Select(row => row.Item.GameId).Where(id => !includedIds.Contains(id)));
                        message = "Confirmed " + included.Count + (included.Count == 1 ? " identity." : " identities.");
                        if (excluded.Count > 0)
                            message += " " + excluded.Count + (excluded.Count == 1 ? " game left" : " games left") +
                                " out of this review.";
                        if (excluded.Count == chosen.Count)
                            message += " No games remain in this review.";
                    }
                    catch (OperationCanceledException) { status.Text = "Identity review canceled. Review identities to continue."; }
                    catch (Exception ex) { status.Text = "Identity review stopped: " + ex.Message; }
                    finally
                    {
                        reviewState.BatchFields.Complete();
                        if (dialog.IsVisible)
                        {
                            checkButton.IsEnabled = true;
                            reviewButton.IsEnabled = true;
                        }
                    }
                    if (excluded != null && dialog.IsVisible) reopenReducedReview(excluded, message);
                }));
            });
        }

        private sealed class BulkIdentityRow
        {
            internal readonly LibraryWorkspaceItem Item;
            internal readonly long CatalogId;
            internal CatalogGame Exact;
            internal string Error;

            internal BulkIdentityRow(LibraryWorkspaceItem item)
            {
                Item = item;
                Int64.TryParse(item.CachedCatalogId, out CatalogId);
            }
            public string Game { get { return Item.Title; } }
            public string Platform { get { return Item.Platform; } }
            public bool Included { get; set; }
            public bool CanInclude { get { return Exact != null; } }
            public string Verification { get { return Error ?? "Exact ID, title and platform checked"; } }
            public string Identity
            {
                get
                {
                    string title = Exact == null ? Item.CachedCatalogName : Exact.Name;
                    return title + " · ID " + CatalogId +
                        (Exact == null || Exact.FirstReleaseYear == 0 ? "" : " · " + Exact.FirstReleaseYear) +
                        (Exact == null || String.IsNullOrWhiteSpace(Exact.VersionTitle) ? "" : " · " + Exact.VersionTitle);
                }
            }
        }

        private bool ShowBulkIdentityReview(Window owner, List<BulkIdentityRow> rows)
        {
            var confirm = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton = false});
            confirm.Title = "Review IGDB identities";
            FitWindow(confirm, 1030, 650, 680, 365);
            confirm.Owner = owner;
            confirm.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            confirm.Background = Background;
            var body = new DockPanel {Margin = new Thickness(16)};
            var header = new StackPanel {Margin = new Thickness(0,0,0,10)};
            header.Children.Add(Label("Review " + rows.Count + (rows.Count == 1 ? " IGDB identity" : " IGDB identities"), 19, Text));
            header.Children.Add(Label("Check the title, platform and edition. Uncheck games to leave them out of this review. " +
                "Confirming saves identities. Metadata approval comes after the field check.", 12, Muted));
            DockPanel.SetDock(header, Dock.Top);
            body.Children.Add(header);
            var buttons = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,10,0,0)};
            var cancel = ActionButton("Cancel", "\uE8BB", () => confirm.DialogResult = false);
            cancel.IsCancel = true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ActionButton("Confirm included identities", "\uE8FB", () => confirm.DialogResult = true, true));
            DockPanel.SetDock(buttons, Dock.Bottom);
            body.Children.Add(buttons);

            var grid = new DataGrid {AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                IsReadOnly = true, HeadersVisibility = DataGridHeadersVisibility.Column,
                EnableRowVirtualization = true, ColumnHeaderStyle = ReadableHeaders(), RowStyle = SelectableRows(),
                Background = Panel, Foreground = Text, RowHeight = Double.NaN, MinRowHeight = 32};
            VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Included") {
                Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged});
            check.SetBinding(UIElement.IsEnabledProperty, new Binding("CanInclude"));
            check.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,
                new Binding("Game") {StringFormat = "Include {0}"});
            grid.Columns.Add(new DataGridTemplateColumn {Header = "Include", Width = 66, CanUserSort = false,
                CellTemplate = new DataTemplate {VisualTree = check}});
            AddColumn(grid, "Game in Playnite", "Game", 155, true);
            AddColumn(grid, "Playnite platform", "Platform", 105, true);
            AddColumn(grid, "IGDB identity", "Identity", 185, true);
            AddColumn(grid, "Verification", "Verification", 135, true);
            grid.ItemsSource = rows;
            body.Children.Add(grid);
            confirm.Content = body;
            return confirm.ShowDialog() == true;
        }

        private void StartNativeConfirmedBatch(List<LibraryWorkspaceItem> chosen,
            List<WorkspaceBatchReviewRow> plan, Window reviewOwner, TextBlock status,
            Dictionary<Guid,WorkspaceLiveBatchTarget> verifiedTargets,
            Dictionary<Guid,List<WorkspaceVerifiedFieldRow>> verifiedDetails,
            Func<bool> approveInline=null, Action<WorkspaceNativeBatchResult> onComplete=null)
        {
            if (nativeApplying || checkingBatchFields || checkingLiveFields || scanning ||
                chosen == null || plan == null || chosen.Count < (approveInline==null ? 2 : 1) ||
                chosen.Count != plan.Count)
                return;
            WorkspaceReviewContract frozen;
            CatalogCredentialData credentials;
            var approved = new List<WorkspaceNativeBatchEntry>();
            try
            {
                if (!chosen.All(x=>NativeIdentityReady(x)))
                    throw new InvalidOperationException("Check the match for each selected game before applying changes.");
                if (!WorkspaceBatchLivePreflight.DetailedPlanReady(plan,verifiedTargets,verifiedDetails))
                    throw new InvalidOperationException("Check exact IGDB fields for every selected game first.");
                frozen=WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails);
                var byId=plan.ToDictionary(x=>x.GameId);
                var confirmed=new CatalogConfirmedIdentities(dataPath);
                confirmed.Load();
                var cache = LoadReviewCache();
                foreach (var selected in chosen)
                {
                    var proposed=byId[selected.GameId];
                    var target=verifiedTargets[selected.GameId];
                    var current=CurrentIdentityInput(selected);
                    ConfirmUnchangedLookup(current,selected.CachedCatalogId,selected.CachedCatalogName,cache,selected.CachedScannedUtc);
                    WorkspaceBatchLivePreflight.EnsureCurrent(target,current,
                        target.IgdbId,target.CatalogTitle);
                    bool hadDraft=reviewState.HasDraft(selected.GameId);
                    var actualDraft=CurrentDraft(selected);
                    if ((hadDraft && actualDraft==null) ||
                        !WorkspaceBatchLivePreflight.SameDraft(target.Draft,
                            actualDraft==null?null:actualDraft.Draft))
                        throw new InvalidOperationException("Staged draft changed for "+selected.Title+". Recheck the batch.");
                    bool strict = !selected.IdentityConfirmed && FreshStrictReady(selected,current);
                    if (!strict && !confirmed.TryMatch(current.Id,current.Name,current.Platform,
                        target.IgdbId,target.CatalogTitle))
                        throw new InvalidOperationException("Check or confirm the IGDB match for "+selected.Title+".");
                    approved.Add(new WorkspaceNativeBatchEntry {
                        FreshStrict=strict,
                        GameId=selected.GameId, IgdbId=target.IgdbId,
                        CatalogTitle=target.CatalogTitle, ApprovedTitle=proposed.TargetTitle,
                        Draft=target.Draft==null?null:target.Draft.Copy(),
                        Snapshot=WorkspaceNativeApprovedSnapshot.Capture(api.Database.Games[selected.GameId])
                    });
                }
                frozen.EnsureSamePlan(approved.Select(x=>Tuple.Create(x.GameId,x.IgdbId,
                    x.CatalogTitle,x.ApprovedTitle,x.Draft)));
                frozen.EnsureCurrent(id => {
                    var latest=api.Database.Games[id];
                    return latest==null?null:ScanInput(latest);
                });
                credentials=IdentityCredentials();
            }
            catch (Exception ex)
            {
                if (approveInline==null) api.Dialogs.ShowMessage(ex.Message,"Native batch approval blocked");
                else status.Text=ex.Message;
                return;
            }
            if (approveInline==null ? !ConfirmWorkspaceBatch(reviewOwner,plan,verifiedDetails) : !approveInline()) return;
            try
            {
                frozen.EnsureCurrent(id=>{
                    var latest=api.Database.Games[id];
                    return latest==null?null:ScanInput(latest);
                });
                frozen.EnsureSamePlan(approved.Select(x=>Tuple.Create(x.GameId,x.IgdbId,
                    x.CatalogTitle,x.ApprovedTitle,x.Draft)));
                var againConfirmed=new CatalogConfirmedIdentities(dataPath);
                againConfirmed.Load();
                var cache = LoadReviewCache();
                foreach (var entry in approved)
                {
                    var selected=chosen.Single(x=>x.GameId==entry.GameId);
                    var current=CurrentIdentityInput(selected);
                    ConfirmUnchangedLookup(current,selected.CachedCatalogId,selected.CachedCatalogName,cache,selected.CachedScannedUtc);
                    if (entry.FreshStrict)
                    {
                        if (selected.IdentityConfirmed || !FreshStrictReady(selected,current))
                            throw new InvalidOperationException("The match needs to be checked again for "+entry.Snapshot.Name+".");
                    }
                    else if (!selected.IdentityConfirmed ||
                        !againConfirmed.TryMatch(current.Id,current.Name,current.Platform,
                            entry.IgdbId,entry.CatalogTitle))
                        throw new InvalidOperationException("Human-confirmed identity expired or changed for "+entry.Snapshot.Name+".");
                    if (!entry.Snapshot.Matches(api.Database.Games[entry.GameId]))
                        throw new InvalidOperationException("Playnite metadata changed during approval for "+entry.Snapshot.Name+".");
                    var draft=CurrentDraft(selected);
                    if ((reviewState.HasDraft(selected.GameId) && draft==null) ||
                        !WorkspaceBatchLivePreflight.SameDraft(entry.Draft,
                            draft==null?null:draft.Draft))
                        throw new InvalidOperationException("A batch draft changed after final review.");
                }
            }
            catch (Exception ex)
            {
                if (approveInline==null) api.Dialogs.ShowMessage(ex.Message,"Approval invalidated — no import started");
                else status.Text=ex.Message;
                return;
            }
            var cancellation=reviewState.Import.Start();
            status.Text="Applying changes · 0 / "+approved.Count+" processed…";
            UpdateScanControls();
            Task.Run(()=>{
                WorkspaceNativeBatchResult result;
                try
                {
                    result=WorkspaceNativeConfirmedBatch.Execute(api,dataPath,frozen,ScanInput,
                        reviewOwner.Dispatcher,approved,credentials.ClientId,credentials.ClientSecret,
                        cancellation,(completed,total,appliedCount,description)=>
                            reviewOwner.Dispatcher.BeginInvoke(new Action(()=>{
                                if (reviewOwner.IsVisible)
                                    status.Text="Applying changes · "+completed+" / "+total+" processed ("+appliedCount+" updated).";
                            })));
                }
                catch (Exception ex)
                {
                    result=WorkspaceNativeBatchResult.Fatal(approved.Count,ex.Message);
                }
                reviewOwner.Dispatcher.BeginInvoke(new Action(()=>{
                    reviewState.Import.Complete();
                    verifiedTargets.Clear();verifiedDetails.Clear();
                    foreach(var done in result.ProcessedGameIds)markedIds.Remove(done);
                    if (!reviewOwner.IsVisible) return;
                    var summary="Native batch: "+result.Applied+" applied, "+
                        result.Skipped+" no changes, "+result.Failed+" failed, "+
                        (result.Total-result.Applied-result.Skipped-result.Failed)+" not attempted."+
                        (result.Canceled?" Canceled at a safe boundary.":"")+
                        (result.Failure==null?"":" Stopped: "+result.Failure)+
                        " Individual completed updates remain in History/Undo."+
                        (result.ItemFailures.Count==0?"":"\nSkipped failures:\n"+String.Join("\n",result.ItemFailures))+
                        (result.ArtworkWarnings.Count==0?"":"\nArtwork not downloaded:\n"+String.Join("\n",result.ArtworkWarnings));
                    status.Text=summary;
                    UpdateScanControls();
                    if (onComplete!=null)
                    {
                        onComplete(result);
                        return;
                    }
                    if (result.Applied>0 || result.Skipped>0)
                    {
                        reviewOwner.Close();
                        SafeReload();
                    }
                    if (result.Failure!=null)
                        api.Dialogs.ShowErrorMessage(summary+"\nInspect History/Recovery before another import.",
                            "Native batch stopped");
                    else api.Dialogs.ShowMessage(summary,"Native batch result");
                }));
            });
        }

        private bool ConfirmWorkspaceBatch(Window reviewOwner,List<WorkspaceBatchReviewRow> plan,
            Dictionary<Guid,List<WorkspaceVerifiedFieldRow>> verifiedDetails)
        {
            var confirm=api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            confirm.Title="Confirm changes to selected games";
            FitWindow(confirm,1060,730,550,415);
            confirm.Owner=reviewOwner;
            confirm.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            confirm.Background=Background;
            var body=new DockPanel {Margin=new Thickness(16)};
            var heading=new StackPanel {Margin=new Thickness(0,0,0,12)};
            DockPanel.SetDock(heading,Dock.Top);body.Children.Add(heading);
            heading.Children.Add(Label("Approve "+plan.Count+" verified Playnite metadata updates",19,Text));
            heading.Children.Add(Label("Check each game and its proposed changes. Existing metadata is kept unless your draft replaces it.",12,Muted));
            var footer=new StackPanel {Margin=new Thickness(0,10,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
            footer.Children.Add(Label("If you stop the import, completed games stay updated and can be undone in History.",12,Warning));
            var backup=new CheckBox {Content=Label("I verified a restorable backup of my Playnite library AND extension data.",13,Text),
                IsChecked=false,Foreground=Text,Margin=new Thickness(0,9,0,9)};
            footer.Children.Add(BackupHelp());
            footer.Children.Add(backup);
            var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};
            footer.Children.Add(buttons);
            var apply=ActionButton("Apply "+plan.Count+" verified games","\uE8FB",
                ()=>confirm.DialogResult=true,true);
            apply.IsEnabled=false;
            backup.Checked+=(s,e)=>apply.IsEnabled=true;
            backup.Unchecked+=(s,e)=>apply.IsEnabled=false;
            var cancel=ActionButton("Cancel — no changes","\uE8BB",()=>confirm.DialogResult=false);
            cancel.IsCancel=true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(apply);
            var fields = ApprovalFields(plan.SelectMany(x=>verifiedDetails[x.GameId]).ToList(),true);
            body.Children.Add(fields);confirm.Content=body;
            return confirm.ShowDialog()==true && backup.IsChecked==true;
        }

        // Native single-game final approval, deliberately distinct from merely
        // marking a row or checking IGDB field availability.
        private void EnsureConfirmedIdentity(CatalogInput current, WorkspaceLiveBatchTarget target)
        {
            var identities = new CatalogConfirmedIdentities(dataPath);
            identities.Load();
            if (!identities.TryMatch(current.Id,current.Name,current.Platform,target.IgdbId,target.CatalogTitle))
                throw new InvalidOperationException("The confirmed IGDB identity is no longer valid.");
        }

        private void StartNativeSingleImport(List<LibraryWorkspaceItem> chosen,
            List<WorkspaceBatchReviewRow> plan, Window reviewOwner, TextBlock status,
            Dictionary<Guid,WorkspaceLiveBatchTarget> verifiedTargets,
            Dictionary<Guid,List<WorkspaceVerifiedFieldRow>> verifiedDetails)
        {
            if (nativeApplying || checkingBatchFields || chosen.Count!=1 || plan.Count!=1)
                return;
            LibraryWorkspaceItem selected=chosen[0];
            if (!NativeIdentityReady(selected))
            {
                api.Dialogs.ShowMessage("Verify this game's exact IGDB identity before reviewing changes.",
                    "Identity verification required");
                return;
            }
            WorkspaceReviewContract frozen;
            WorkspaceNativeApprovedSnapshot approvedSnapshot;
            WorkspaceLiveBatchTarget target;
            WorkspaceBatchReviewRow proposed=plan[0];
            CatalogCredentialData credentials;
            bool strict;
            try
            {
                if (!WorkspaceBatchLivePreflight.DetailedPlanReady(plan,verifiedTargets,verifiedDetails))
                    throw new InvalidOperationException("Recheck exact IGDB fields before applying.");
                target=verifiedTargets[selected.GameId];
                var current=CurrentIdentityInput(selected);
                ConfirmUnchangedLookup(current,selected.CachedCatalogId,selected.CachedCatalogName);
                WorkspaceBatchLivePreflight.EnsureCurrent(target,current,
                    target.IgdbId,target.CatalogTitle);
                var actualDraft=CurrentDraft(selected);
                if ((reviewState.HasDraft(selected.GameId) && actualDraft==null) ||
                    !WorkspaceBatchLivePreflight.SameDraft(target.Draft,
                        actualDraft==null?null:actualDraft.Draft))
                    throw new InvalidOperationException("The staged draft changed since the field check.");
                strict = !selected.IdentityConfirmed && FreshStrictReady(selected,current);
                if (!strict) EnsureConfirmedIdentity(current,target);
                frozen=WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails);
                frozen.EnsureSamePlan(new[] {Tuple.Create(selected.GameId,target.IgdbId,
                    target.CatalogTitle,proposed.TargetTitle,target.Draft)});
                frozen.EnsureCurrent(id => {
                    var latest=api.Database.Games[id];
                    return latest==null?null:ScanInput(latest);
                });
                approvedSnapshot=WorkspaceNativeApprovedSnapshot.Capture(
                    api.Database.Games[selected.GameId]);
                credentials=IdentityCredentials();
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage(ex.Message,"Native import review blocked");
                return;
            }
            // Itemized final approval: no checkbox for disabling standard title
            // cleanup. Only Playnite's display Name may change, never ROM paths.
            var confirm=api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            confirm.Title="Confirm changes to this game";
            FitWindow(confirm,900,650,550,400);
            confirm.Owner=reviewOwner;
            confirm.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            confirm.Background=Background;
            var body=new DockPanel {Margin=new Thickness(16)};
            var heading=new StackPanel {Margin=new Thickness(0,0,0,12)};
            DockPanel.SetDock(heading,Dock.Top);body.Children.Add(heading);
            heading.Children.Add(Label("Review import",19,Text));
            heading.Children.Add(Label("Game: "+target.GameName+"  ·  "+target.Platform+
                "  ·  exact IGDB ID "+target.IgdbId,13,Muted));
            heading.Children.Add(Label("Display title after import: "+proposed.TargetTitle+
                ". Game files and launch settings stay unchanged.",12,Muted));
            var footer=new StackPanel {Margin=new Thickness(0,10,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
            var backup=new CheckBox {Content=Label("I verified a restorable backup of my Playnite library AND extension data.",13,Text),
                IsChecked=false,Foreground=Text,Margin=new Thickness(0,0,0,9)};
            footer.Children.Add(BackupHelp());
            footer.Children.Add(backup);
            var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};
            footer.Children.Add(buttons);
            var approve=ActionButton("Apply this game","\uE8FB",()=>confirm.DialogResult=true,true);
            approve.IsEnabled=false;
            backup.Checked+=(s,e)=>approve.IsEnabled=true;
            backup.Unchecked+=(s,e)=>approve.IsEnabled=false;
            var cancel=ActionButton("Cancel — no changes","\uE8BB",()=>confirm.DialogResult=false);
            cancel.IsCancel=true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(approve);
            var fields = ApprovalFields(verifiedDetails[selected.GameId],false);
            body.Children.Add(fields);confirm.Content=body;
            if (confirm.ShowDialog()!=true || backup.IsChecked!=true) return;
            // Recheck after the modal; user could have changed the underlying
            // Playnite record using another interface while reviewing.
            try
            {
                frozen.EnsureCurrent(id => {
                    var latest=api.Database.Games[id];
                    return latest==null?null:ScanInput(latest);
                });
                var current=CurrentIdentityInput(selected);
                ConfirmUnchangedLookup(current,selected.CachedCatalogId,selected.CachedCatalogName);
                if (strict)
                {
                    if (!FreshStrictReady(selected,current))
                        throw new InvalidOperationException("The match changed during approval. Check the game again.");
                }
                else EnsureConfirmedIdentity(current,target);
                if (!approvedSnapshot.Matches(api.Database.Games[selected.GameId]))
                    throw new InvalidOperationException("Playnite metadata changed during final approval.");
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage(ex.Message,"Approval invalidated — no import started");
                return;
            }
            var token=reviewState.Import.Start();
            status.Text="Fetching exact IGDB identity and artwork for one approved game...";
            var frozenDraft=target.Draft==null?null:target.Draft.Copy();
            Task.Run(() => {
                CatalogApplyResult applied=null;
                string failure=null;
                bool cancelled=false;
                try
                {
                    applied=strict ? WorkspaceNativeSingleImport.ExecuteStrict(api,dataPath,frozen,ScanInput,
                        approvedSnapshot,reviewOwner.Dispatcher,selected.GameId,target.IgdbId,target.CatalogTitle,
                        proposed.TargetTitle,frozenDraft,credentials.ClientId,credentials.ClientSecret,token) :
                        WorkspaceNativeSingleImport.Execute(api,dataPath,frozen,ScanInput,
                        approvedSnapshot,reviewOwner.Dispatcher,selected.GameId,target.IgdbId,target.CatalogTitle,
                        proposed.TargetTitle,frozenDraft,credentials.ClientId,credentials.ClientSecret,token);
                }
                catch (OperationCanceledException) {cancelled=true;}
                catch (Exception ex) {failure=ex.Message;}
                var outcome=applied;
                var error=failure;
                var wasCancelled=cancelled;
                reviewOwner.Dispatcher.BeginInvoke(new Action(() => {
                    reviewState.Import.Complete();
                    // A completed, failed, or canceled attempt requires a NEW
                    // live field check; never reuse this approval or field plan.
                    verifiedTargets.Clear();verifiedDetails.Clear();
                    if (!reviewOwner.IsVisible) return;
                    if (error != null)
                    {
                        status.Text="Native import stopped: "+error;
                        api.Dialogs.ShowErrorMessage(error+"\nInspect History/Recovery before any retry.",
                            "Native metadata import stopped");
                    }
                    else if (wasCancelled)
                    {
                        status.Text="Native import canceled before the next Playnite write.";
                    }
                    else
                    {
                        status.Text=outcome!=null && outcome.NoChanges?
                            "No safe new metadata fields available; no write recorded.":
                            "One game imported through the shared journaled writer.";
                        if (outcome!=null && outcome.HasOmissions)
                            status.Text=(outcome.NoChanges?"No metadata written.":"Metadata updated; partial import.")+
                                " Artwork not downloaded: "+outcome.OmittedArtwork+".";
                        reviewOwner.Close();
                        SafeReload();
                        api.Dialogs.ShowMessage(status.Text,"Smart Metadata Matcher");
                    }
                }));
            });
        }

        // Inspect the exact-record field comparison without claiming approval.
        // This is a read-only proposal. The final dialog asks
        // for final confirmation before any Playnite metadata write.
        private void ShowVerifiedBatchDetails(Window owner,
            List<WorkspaceBatchReviewRow> plan,
            Dictionary<Guid,WorkspaceLiveBatchTarget> verifiedTargets,
            Dictionary<Guid,List<WorkspaceVerifiedFieldRow>> verifiedDetails)
        {
            if (!WorkspaceBatchLivePreflight.DetailedPlanReady(plan,verifiedTargets,
                verifiedDetails))
            {
                api.Dialogs.ShowMessage("The live field plan is incomplete or stale. " +
                    "Check every selected game again.", "Field review unavailable");
                return;
            }
            foreach (var row in plan)
            {
                var target=verifiedTargets[row.GameId];
                var game=CurrentIdentityInput(items.Single(x=>x.GameId==row.GameId));
                ConfirmUnchangedLookup(game,target.IgdbId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture),target.CatalogTitle);
                WorkspaceBatchLivePreflight.EnsureCurrent(target,game,
                    target.IgdbId,target.CatalogTitle);
                var item=items.Single(x=>x.GameId==row.GameId);
                bool hadDraft=reviewState.HasDraft(row.GameId);
                var currentDraft=CurrentDraft(item);
                if ((hadDraft && currentDraft==null) ||
                    !WorkspaceBatchLivePreflight.SameDraft(target.Draft,
                        currentDraft==null?null:currentDraft.Draft))
                    throw new InvalidOperationException("Draft changed after verification. Recheck exact fields.");
            }
            var review=api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton=false});
            review.Title="Verified IGDB field proposals — read-only";
            FitWindow(review,940,650,550,370);
            review.Owner=owner;review.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            review.Background=Background;
            var root=new DockPanel {Margin=new Thickness(15)};
            var heading=Label("Verified field availability · " + plan.Count +
                " selected games",19,Text);
            heading.FontWeight=FontWeights.SemiBold;
            heading.Margin=new Thickness(0,0,0,7);
            DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
            var note=Label("Compare the available values. Confirm the game identities to continue to import.",12,Muted);
            note.Margin=new Thickness(0,0,0,12);
            DockPanel.SetDock(note,Dock.Top);root.Children.Add(note);
            var close=ActionButton("Back to review","\uE8BB",()=>review.Close());
            var footer=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(0,12,0,0)};
            footer.Children.Add(close);
            DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
            var grid = ApprovalFields(plan.SelectMany(x=>verifiedDetails[x.GameId]).ToList(),true);
            root.Children.Add(grid);
            review.Content=root;review.ShowDialog();
        }

        // Inspect marked exact IGDB records without approving or writing metadata.
        // Snapshots are checked both before and after network I/O. The original
        // The importer's final safety checks remain authoritative.
        private void CheckMarkedLiveFields(List<LibraryWorkspaceItem> chosen,
            List<WorkspaceBatchReviewRow> plan, DataGrid grid, Window dialog,
            TextBlock status, Button checkButton,
            Button detailsButton, Button nativeApplyButton, Button nativeBatchButton,
            Dictionary<Guid,WorkspaceLiveBatchTarget> verifiedTargets,
            Dictionary<Guid,List<WorkspaceVerifiedFieldRow>> verifiedDetails, Button continueButton)
        {
            if (checkingBatchFields)
            {
                reviewState.BatchFields.Cancel();
                status.Text = "Canceling exact IGDB checks at the next safe boundary...";
                return;
            }
            if (scanning || checkingLiveFields || nativeApplying) return;
            CatalogCredentialData credentials;
            try { credentials = IdentityCredentials(); }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage(ex.Message, "IGDB exact-field inspection");
                return;
            }
            continueButton.Visibility = Visibility.Collapsed;
            verifiedTargets.Clear();
            verifiedDetails.Clear();
            detailsButton.IsEnabled = false;
            detailsButton.Visibility = Visibility.Collapsed;
            nativeApplyButton.IsEnabled = false;
            nativeBatchButton.IsEnabled = false;
            var byId = plan.ToDictionary(x => x.GameId);
            var work = new List<Tuple<LibraryWorkspaceItem,WorkspaceLiveBatchTarget,WorkspaceBatchReviewRow>>();
            CatalogScanCache initialCache;
            try { initialCache = LoadReviewCache(); }
            catch (Exception ex) { status.Text = "Cannot verify saved suggestions: " + ex.Message; return; }
            foreach (var item in chosen)
            {
                var row = byId[item.GameId];
                row.LiveCheck = "Not checked";
                row.AvailableFields = "—";
                try
                {
                    long catalogId;
                    if (!Int64.TryParse(item.CachedCatalogId, out catalogId) || catalogId <= 0 ||
                        String.IsNullOrWhiteSpace(item.CachedCatalogName))
                    {
                        row.LiveCheck = "No exact IGDB identity";
                        continue;
                    }
                    var input = CurrentIdentityInput(item);
                    ConfirmUnchangedLookup(input,item.CachedCatalogId,item.CachedCatalogName,initialCache,item.CachedScannedUtc);
                    bool hadDraft = reviewState.HasDraft(item.GameId);
                    var draft = CurrentDraft(item);
                    if (hadDraft && draft == null)
                        throw new InvalidOperationException("The game has changed. Check it again before editing.");
                    var target = WorkspaceBatchLivePreflight.Capture(input,catalogId,
                        item.CachedCatalogName,draft == null ? null : draft.Draft);
                    row.LiveCheck = "Queued";
                    work.Add(Tuple.Create(item,target,row));
                }
                catch (Exception ex)
                {
                    row.LiveCheck = "Blocked: " + ex.Message;
                }
            }
            grid.Items.Refresh();
            if (work.Count == 0)
            {
                status.Text = "No saved, unchanged IGDB identities eligible for an exact-field check.";
                return;
            }
            var cancellation = reviewState.BatchFields.Start();
            bool identityBlocked=false;
            checkButton.Content = IconLabel("\uE8BB","Cancel field checks",Text);
            status.Text = "Checking 0 / " + work.Count + " exact IGDB records (read-only)...";
            Task.Run(() => {
                int checkedCount = 0, blocked = chosen.Count - work.Count;
                string batchError = null;
                try
                {
                    var groups = work.ToLookup(entry => entry.Item2.IgdbId);
                    var review = new WorkspaceIdentityReview(dataPath);
                    review.ReadFieldPages(groups.Select(group => group.Key), credentials.ClientId,
                        credentials.ClientSecret, cancellation, (page, records) => {
                        dialog.Dispatcher.Invoke(new Action(() => {
                            if (!dialog.IsVisible || cancellation.IsCancellationRequested) return;
                            var cache = LoadReviewCache();
                            foreach (var entry in page.SelectMany(id => groups[id]))
                            {
                                try
                                {
                                    CatalogGame result;
                                    records.TryGetValue(entry.Item2.IgdbId, out result);
                                    var current = CurrentIdentityInput(entry.Item1);
                                    var checkedRecord=ConfirmUnchangedLookup(current,entry.Item2.IgdbId.ToString(
                                        System.Globalization.CultureInfo.InvariantCulture),entry.Item2.CatalogTitle,cache,entry.Item1.CachedScannedUtc);
                                    string identityConflict=WorkspaceIdentityRules.ExactConflict(current,entry.Item2.IgdbId,entry.Item2.CatalogTitle,result);
                                    if (identityConflict!=null)
                                    {
                                        // Preserve the draft/confirmation; the next review routes directly to match correction.
                                        cache.ReplaceCheckedIdentity(current,checkedRecord,
                                            WorkspaceRefreshPolicy.RejectIdentity(current,checkedRecord,identityConflict),DateTime.UtcNow,cancellation);
                                        reviewState.ForgetStrict(current.Id);
                                        identityBlocked=true;
                                        throw new InvalidOperationException(identityConflict);
                                    }
                                    WorkspaceBatchLivePreflight.EnsureCurrent(entry.Item2,current,
                                        entry.Item2.IgdbId,entry.Item2.CatalogTitle);
                                    var compared = WorkspaceLiveComparison.Build(current,result,
                                        entry.Item2.IgdbId,entry.Item2.CatalogTitle);
                                    var expected = ConfirmUnchangedLookup(current,entry.Item1.CachedCatalogId,
                                        entry.Item1.CachedCatalogName,initialCache,entry.Item1.CachedScannedUtc);
                                    cache.SaveExactAvailability(current,expected,compared,DateTime.UtcNow,cancellation);
                                    if (entry.Item2.Draft != null)
                                        WorkspaceDraftPolicy.CheckComparison(current,compared);
                                    entry.Item2.Exact=result;
                                    entry.Item2.Proof=reviewState.Proof(current.Id);
                                    entry.Item2.CacheTimestamp=entry.Item1.CachedScannedUtc;
                                    verifiedDetails[entry.Item1.GameId]=WorkspaceBatchLivePreflight.PrepareFieldRows(
                                        entry.Item3,entry.Item2,compared);
                                    verifiedTargets[entry.Item1.GameId] = entry.Item2;
                                }
                                catch (Exception ex)
                                {
                                    verifiedTargets.Remove(entry.Item1.GameId);
                                    verifiedDetails.Remove(entry.Item1.GameId);
                                    entry.Item3.LiveCheck = "Blocked: " + ex.Message;
                                    entry.Item3.AvailableFields = "—";
                                    blocked++;
                                }
                                checkedCount++;
                            }
                            status.Text = "Checked " + checkedCount + " / " + work.Count +
                                " · " + blocked + " blocked. Read-only; final import approval still required.";
                            grid.Items.Refresh();
                        }));
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { batchError = ex.Message; }
                var lastError = batchError;
                dialog.Dispatcher.BeginInvoke(new Action(() => {
                    reviewState.BatchFields.Complete();
                    if (!dialog.IsVisible) return;
                    bool planReady = WorkspaceBatchLivePreflight.DetailedPlanReady(
                        plan, verifiedTargets,verifiedDetails) && !cancellation.IsCancellationRequested;
                    if (nativeApplyButton != null)
                        nativeApplyButton.IsEnabled = planReady && plan.Count==1 &&
                            chosen.Count==1 && NativeIdentityReady(chosen[0]) && !nativeApplying;
                    if (nativeBatchButton != null)
                        nativeBatchButton.IsEnabled = planReady && plan.Count>1 &&
                            plan.Count==chosen.Count &&
                            chosen.All(x=>NativeIdentityReady(x)) &&
                            !nativeApplying;
                    if (!cancellation.IsCancellationRequested && verifiedTargets.Count > 0 && verifiedTargets.Count < chosen.Count)
                    {
                        continueButton.Content = IconLabel("\uE8FB", "Review " + verifiedTargets.Count + " checked game(s) only", Text);
                        continueButton.Visibility = Visibility.Visible;
                    }
                    bool readyForApproval = nativeApplyButton.IsEnabled || nativeBatchButton.IsEnabled;
                    detailsButton.IsEnabled = planReady;
                    detailsButton.Visibility = planReady && !readyForApproval ? Visibility.Visible : Visibility.Collapsed;
                    checkButton.Content = IconLabel("\uE721","Recheck exact fields (read-only)",Text);
                    if (identityBlocked) checkButton.IsEnabled=false;
                    status.Text = lastError != null ? "Exact-field check stopped: " + lastError :
                        cancellation.IsCancellationRequested ?
                        "Canceled after " + checkedCount + " / " + work.Count +
                        " records; no metadata changed." :
                        "Checked " + checkedCount + " / " + work.Count +
                        " records; " + blocked + " blocked. " +
                        (!planReady ?
                            (chosen.Count==1 && blocked>0 ? plan[0].LiveCheck + ". No import approved or applied." :
                            "Resolve incomplete or blocked checks. No import approved or applied.") :
                            readyForApproval ? "Fields checked. Review the changes before approving." :
                            "Fields checked. Confirm the remaining identities to import.");
                    if (readyForApproval)
                    {
                        var next = chosen.Count == 1 ? nativeApplyButton : nativeBatchButton;
                        next.Focus();
                        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                }));
            });
        }
        private void ToggleFocusedIgnore()
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying) return;
            var selected = table == null ? null : table.SelectedItem as LibraryWorkspaceItem;
            if (selected == null || selected.GameId == Guid.Empty ||
                selected.Group == WorkspaceTaskGroup.Updated ||
                selected.Group == WorkspaceTaskGroup.NeedsRecovery) return;
            var ignored = selected.Group == WorkspaceTaskGroup.Ignored;
            Game live;
            if (!knownGames.TryGetValue(selected.GameId, out live) || live == null ||
                api.Database.Games[selected.GameId] == null ||
                !String.Equals(api.Database.Games[selected.GameId].Name, selected.Title, StringComparison.Ordinal))
            {
                api.Dialogs.ShowMessage("The Playnite game changed. Reload the library before changing its ignored state.",
                    "Game state changed");
                SafeReload();
                return;
            }
            var verb = ignored ? "Restore" : "Ignore";
            var explanation = ignored ?
                "The game can return to pending review. Saved IGDB results and confirmations remain unchanged." :
                "Exclude this game from scans and review until you restore it. Its saved results are retained.";
            if (api.Dialogs.ShowMessage(verb + " this game?\n\n" + selected.Title +
                "\n\n" + explanation + "\n\nNo Playnite metadata or ROM files will change.",
                verb + " game", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                // Compare the expected current state against the *durable* store after consent.
                // Stale or malformed store data fails closed and is never silently overwritten.
                WorkspaceIgnoreDecision.Set(dataPath, selected.GameId, ignored, !ignored);
                markedIds.Remove(selected.GameId);
                reviewState.ForgetDraft(selected.GameId);
                reviewState.ForgetStrict(selected.GameId);
                reviewState.LiveFields = null;
                SafeReload();
                var revised = items.FirstOrDefault(x => x.GameId == selected.GameId);
                if (revised != null && table != null && table.ItemsSource != null)
                {
                    var view = CollectionViewSource.GetDefaultView(table.ItemsSource);
                    if (view != null && view.Contains(revised))
                    {table.SelectedItem = revised; table.ScrollIntoView(revised);}
                }
                if (scanStatus != null) scanStatus.Text = ignored ?
                    "Game restored for review. Saved lookup retained; no metadata changed." :
                    "Game ignored. Restore it using the Ignored status filter; no metadata changed.";
                UpdateInspector();
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Ignore/restore state could not be verified: " + ex.Message +
                    "\nReload the library and inspect the ignored status before retrying.",
                    "Ignored list unavailable");
                SafeReload();
            }
        }

        // Bulk triage affects only ignored-ID preferences. All selected IDs must
        // remain eligible and unchanged; mixed state is refused rather than skipped.
        private void SetHighlightedIgnored(bool ignore)
        {
            if (scanning || checkingLiveFields || checkingBatchFields || nativeApplying ||
                table == null) return;
            var selected = Highlighted();
            if (selected.Count == 0)
            {
                api.Dialogs.ShowMessage("Highlight one or more games with Ctrl/Shift-click.",
                    "Bulk ignore / restore");return;
            }
            if (selected.Any(x => x.GameId == Guid.Empty) ||
                selected.Select(x => x.GameId).Distinct().Count() != selected.Count ||
                selected.Any(x => ignore ?
                    x.Group == WorkspaceTaskGroup.Ignored ||
                    x.Group == WorkspaceTaskGroup.Updated ||
                    x.Group == WorkspaceTaskGroup.NeedsRecovery :
                    x.Group != WorkspaceTaskGroup.Ignored))
            {
                api.Dialogs.ShowMessage(ignore ?
                    "Select only unresolved, non-ignored games. Updated and recovery-needed games cannot be ignored." :
                    "Select only ignored games to restore. Mixed selections cannot be changed in bulk.",
                    "Bulk ignore / restore");return;
            }
            // No partial changes if a Playnite game was renamed, removed, or moved to
            // a different platform after the workspace loaded.
            foreach (var row in selected)
            {
                Game game;
                if (!knownGames.TryGetValue(row.GameId,out game) || game == null)
                {api.Dialogs.ShowMessage("Library changed; reload before changing ignored games.",
                    "Bulk triage blocked");return;}
                var live = api.Database.Games[row.GameId];
                if (live == null ||
                    !String.Equals(live.Name,row.Title,StringComparison.Ordinal) ||
                    !String.Equals(ScanInput(live).Platform,row.Platform,StringComparison.Ordinal))
                {api.Dialogs.ShowMessage("A selected game changed; reload before changing ignored games.",
                    "Bulk triage blocked");return;}
            }
            string verb=ignore ? "Ignore" : "Restore";
            string names=String.Join("\n",selected.Take(10).Select(x=>
                " • " + x.Title + " [" + x.Platform + "]"));
            if (selected.Count>10) names += "\n ...and " + (selected.Count-10) + " more highlighted games";
            if (api.Dialogs.ShowMessage(verb + " " + selected.Count + " highlighted game(s)?\n\n"+
                names + "\n\nOnly ignored-game preferences will change. " +
                "Saved matches and confirmed identities remain available. " +
                "No Playnite metadata, journal or ROM file changes.",
                verb + " highlighted games",MessageBoxButton.YesNo,
                MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            try
            {
                // Revalidate the complete selected set and its durable membership
                // after approval. A single changed state rejects the entire batch.
                if (selected.Any(row => {
                    var live=api.Database.Games[row.GameId];
                    return live==null ||
                        !String.Equals(live.Name,row.Title,StringComparison.Ordinal) ||
                        !String.Equals(ScanInput(live).Platform,row.Platform,StringComparison.Ordinal);
                })) throw new InvalidOperationException("Playnite changed since approval.");
                WorkspaceIgnoreDecision.SetMany(dataPath,
                    selected.Select(x=>x.GameId),!ignore,ignore);
                foreach(var row in selected)
                {
                    markedIds.Remove(row.GameId);
                    reviewState.ForgetDraft(row.GameId);
                    reviewState.ForgetStrict(row.GameId);
                }
                reviewState.LiveFields=null;
                SafeReload();
                if (scanStatus != null) scanStatus.Text=verb + "d " + selected.Count +
                    " game(s). Existing IGDB results preserved; no Playnite metadata changed.";
                UpdateSelectionSummary();
            }
            catch(Exception ex)
            {
                api.Dialogs.ShowErrorMessage("Bulk ignored-state change was stopped: " + ex.Message +
                    "\nReload to inspect the durable list before retrying.","Bulk triage stopped");
                SafeReload();
            }
        }

        private static string SavedEvidence(LibraryWorkspaceItem row)
        {
            if (row == null || !row.FromSaved) return "This game has no saved IGDB result.";
            if (row.StaleChoiceKey != null) return row.Detail;
            string title = row.CachedCatalogName ?? "(none)";
            string identity = String.IsNullOrWhiteSpace(row.CachedCatalogId) ? "No IGDB ID" :
                "IGDB ID " + row.CachedCatalogId;
            string score = String.IsNullOrWhiteSpace(row.CachedScore) ? "" :
                " · ranking score " + row.CachedScore + " (not a probability)";
            DateTime checkedUtc;
            string age = DateTime.TryParse(row.CachedScannedUtc, out checkedUtc) ?
                " · lookup " + checkedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "";
            string evidence = row.CachedEvidence ?? "";
            if (evidence.Length > 380) evidence = evidence.Substring(0, 380) + "…";
            return title + " · " + identity + score + age + "\n" +
                "Saved candidate; identity not newly confirmed. " + evidence;
        }
        private static string NextStepFor(LibraryWorkspaceItem row)
        {
            if (row == null) return "Select a game to see its next step.";
            if (row.IdentityConflict!=null && row.Group==WorkspaceTaskGroup.NeedsChoice)
                return "The saved identity conflicts with the catalog. Review any compatible alternatives.";
            if (row.StaleChoiceKey != null && (row.Group == WorkspaceTaskGroup.NeedsChoice ||
                row.Group == WorkspaceTaskGroup.CheckNeeded)) return row.Detail;
            switch (row.Group)
            {
                case WorkspaceTaskGroup.Suggestions:
                    return "Scan & apply checks what IGDB can add. Existing values stay as they are.";
                case WorkspaceTaskGroup.NeedsChoice:
                    return "Choose the correct release to preview available changes.";
                case WorkspaceTaskGroup.NotFound:
                    return row.Detail+" Search manually if you know another title or catalog ID.";
                case WorkspaceTaskGroup.CouldNotCheck:
                    return row.Detail+"\nUse Scan & apply to retry.";
                case WorkspaceTaskGroup.CheckNeeded:
                    return "This game has not been checked against IGDB. Use Scan & apply below.";
                case WorkspaceTaskGroup.Updated:
                    return "This game has a recorded update. Open History to inspect " +
                        "the applied fields or supported undo options.";
                case WorkspaceTaskGroup.Ignored:
                    return "This game is excluded from Smart Metadata Matcher review. " +
                        "Use Restore this game below to include it again. Your saved match is retained.";
                case WorkspaceTaskGroup.NeedsRecovery:
                    return "A recovery record needs attention. Open History > Recovery status for " +
                        "details before making changes.";
                case WorkspaceTaskGroup.NoNewInformation:
                    return row.MissingMask != 0 ?
                        row.Detail==CatalogScanRecord.CandidateNoAdditionsReason ? row.Detail :
                            "IGDB had no available additions at the last exact check. You can review this game manually if needed." :
                        "No missing supported fields were found in Playnite.";
                default:
                    return "No missing supported fields were found in Playnite.";
            }
        }
        private bool LiveFieldPreviewMatches(LibraryWorkspaceItem row)
        {
            return row != null && reviewState.LiveFields != null && row.FromSaved &&
                reviewState.LiveFields.GameId == row.GameId &&
                reviewState.LiveFields.MissingMask == row.MissingMask &&
                String.Equals(reviewState.LiveFields.GameName, row.Title, StringComparison.Ordinal) &&
                String.Equals(reviewState.LiveFields.Platform, row.Platform, StringComparison.Ordinal) &&
                String.Equals(reviewState.LiveFields.IgdbId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    row.CachedCatalogId, StringComparison.Ordinal) &&
                String.Equals(reviewState.LiveFields.IgdbName, row.CachedCatalogName, StringComparison.Ordinal);
        }
        private WorkspaceDraftState CurrentDraft(LibraryWorkspaceItem row)
        {
            if (row == null) return null;
            WorkspaceDraftState saved;
            if (!reviewState.TryDraft(row.GameId, out saved)) return null;
            Game known;
            long id;
            if (!knownGames.TryGetValue(row.GameId, out known) || known == null ||
                !row.FromSaved || !row.CanMark ||
                !Int64.TryParse(row.CachedCatalogId, out id) || id <= 0 ||
                !saved.Matches(ScanInput(known), id, row.CachedCatalogName))
            {
                reviewState.ForgetDraft(row.GameId);
                return null;
            }
            return saved;
        }

        // Edit only a previously checked exact ID. This dialog stages no metadata
        // writes, identity decisions, durable drafts or batch approval.
        private void EditFocusedDraft()
        {
            if (BusyForNavigation() || table == null) return;
            var selected = table.SelectedItem as LibraryWorkspaceItem;
            if (!LiveFieldPreviewMatches(selected))
            {
                if (selected==null || !selected.CanMark || !selected.FromSaved || selected.IdentityConflict!=null) return;
                if (needsSetup) {ShowIgdbSettings();return;}
                var id=selected.GameId;
                CheckLiveFieldAvailability(()=>{
                    var focused=table.SelectedItem as LibraryWorkspaceItem;
                    if (focused!=null && focused.GameId==id && LiveFieldPreviewMatches(focused)) EditFocusedDraft();
                });
                return;
            }
            EditWorkspaceDraft(selected);
        }

        private void EditWorkspaceDraft(LibraryWorkspaceItem selected)
        {
            CatalogInput before;
            WorkspaceLiveComparisonResult compared = reviewState.LiveFields;
            try
            {
                before = CurrentIdentityInput(selected);
                ConfirmUnchangedLookup(before, selected.CachedCatalogId, selected.CachedCatalogName);
                WorkspaceDraftPolicy.CheckComparison(before, compared);
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage(ex.Message, "Edit proposed metadata");
                return;
            }
            var existing = CurrentDraft(selected);
            var draft = existing == null ? WorkspaceDraftPolicy.New(before, compared) :
                existing.Draft.Copy();
            var dialog = new Window {Title = "Choose fields and custom text — " + before.Name,
                Width = 760, Height = 750, MinWidth = 565, MinHeight = 480,
                Owner = window, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Background, ResizeMode = ResizeMode.CanResize};
            var root = new DockPanel {Margin = new Thickness(16)};
            var heading = new StackPanel {Margin = new Thickness(0, 0, 0, 12)};
            DockPanel.SetDock(heading, Dock.Top);root.Children.Add(heading);
            var title = Label("Choose fields and optional custom text", 19, Text);
            title.FontWeight = FontWeights.SemiBold;heading.Children.Add(title);
            heading.Children.Add(Label("Playnite: " + before.Name + " · " + before.Platform, 12, Muted));
            heading.Children.Add(Label("IGDB: " + compared.IgdbName + " · ID " + compared.IgdbId, 12, Accent));
            var warning = Label("Check a field to include its IGDB value; those values are not inline-editable. " +
                "Custom title and description are editable below. This session-only draft does NOT update " +
                "Playnite or confirm identity; importing still requires fresh checks, a backup and final approval.",
                12, Warning);
            warning.Margin = new Thickness(0, 8, 0, 0);
            heading.Children.Add(warning);
            var footer = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)};
            DockPanel.SetDock(footer, Dock.Bottom);root.Children.Add(footer);
            var scroll = new ScrollViewer {VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled};
            root.Children.Add(scroll);
            var body = new StackPanel {Margin = new Thickness(1, 0, 8, 2)};
            scroll.Content = body;
            var choices = new Dictionary<string, CheckBox>(StringComparer.Ordinal);
            body.Children.Add(Label("CUSTOM TEXT · OPTIONAL", 12, Accent));
            var customTitle = new CheckBox {Content = "Propose a different Playnite display title",
                IsChecked = draft.CustomTitleEnabled, Foreground = Text, FontSize = 13,
                Margin = new Thickness(0, 12, 0, 4)};
            body.Children.Add(customTitle);
            var titleInput = new TextBox {Text = draft.CustomTitleEnabled ? draft.CustomTitle ?? "" : before.Name,
                Height = ToolbarHeight, IsEnabled = draft.CustomTitleEnabled,
                Padding = new Thickness(8, 6, 8, 4), Background = PanelRaised,
                Foreground = Text, BorderBrush = Stroke, FontSize = 13};
            customTitle.Checked += (sender, args) => titleInput.IsEnabled = true;
            customTitle.Unchecked += (sender, args) => titleInput.IsEnabled = false;
            body.Children.Add(titleInput);
            body.Children.Add(Label("A custom title is collision-checked and changes only Playnite's " +
                "display name when separately approved. ROM files and launch paths stay unchanged.", 11, Muted));
            var customDescription = new CheckBox {Content = "Supply a custom description",
                IsChecked = draft.CustomDescriptionEnabled, Foreground = Text, FontSize = 13,
                Margin = new Thickness(0, 13, 0, 4)};
            body.Children.Add(customDescription);
            var descriptionInput = new TextBox {Text = draft.CustomDescription ?? "",
                Height = 105, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                IsEnabled = draft.CustomDescriptionEnabled, MaxLength = 12000,
                Padding = new Thickness(8, 5, 8, 5), Background = PanelRaised,
                Foreground = Text, BorderBrush = Stroke, FontSize = 13};
            customDescription.Checked += (sender, args) => descriptionInput.IsEnabled = true;
            customDescription.Unchecked += (sender, args) => descriptionInput.IsEnabled = false;
            body.Children.Add(descriptionInput);
            body.Children.Add(Label("Custom descriptions can replace an existing Playnite " +
                "description only after a separate explicit import approval.", 11, Warning));
            var fieldHeading = Label("IGDB VALUES · CHECK TO INCLUDE", 12, Muted);
            fieldHeading.FontWeight = FontWeights.SemiBold;
            fieldHeading.Margin = new Thickness(0, 18, 0, 7);
            body.Children.Add(fieldHeading);
            foreach (var field in compared.Fields.Where(x => x.Field != "Display title"))
            {
                var panel = Frame(Panel, SoftStroke, new Thickness(8));
                panel.Margin = new Thickness(0, 0, 0, 6);
                var block = new StackPanel();
                panel.Child = block;
                var box = new CheckBox {Content = field.Field,
                    IsChecked = field.MayAdd && WorkspaceDraftPolicy.Included(draft, field.Field),
                    IsEnabled = field.MayAdd, Foreground = Text, FontSize = 13,
                    FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                    MinHeight = 26};
                block.Children.Add(box);
                var detail = Label(field.Current + " · " + field.PossibleAction, 11,
                    field.MayAdd ? Muted : Warning);
                detail.Margin = new Thickness(23, 0, 0, 2);
                block.Children.Add(detail);
                choices.Add(field.Field, box);
                body.Children.Add(panel);
            }
            var error = Label("", 12, Warning);
            error.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(error);
            var save = ActionButton("Save draft", "\uE74E", () =>
            {
                foreach (var option in choices)
                    if (option.Value.IsEnabled)
                        WorkspaceDraftPolicy.SetIncluded(draft, option.Key,
                            option.Value.IsChecked == true);
                draft.CustomTitleEnabled = customTitle.IsChecked == true;
                draft.CustomTitle = draft.CustomTitleEnabled ? titleInput.Text : null;
                draft.CustomDescriptionEnabled = customDescription.IsChecked == true;
                draft.CustomDescription = draft.CustomDescriptionEnabled ? descriptionInput.Text : null;
                try
                {
                    var current = CurrentIdentityInput(selected);
                    ConfirmUnchangedLookup(current, selected.CachedCatalogId, selected.CachedCatalogName);
                    if (current.Id != before.Id || current.MissingMask != before.MissingMask ||
                        current.LocalReleaseYear != before.LocalReleaseYear)
                        throw new InvalidOperationException("Playnite fields changed while the draft was open.");
                    var library = api.Database.Games.Where(g => g != null).Select(g =>
                        Tuple.Create(g.Id, g.Name, CatalogCore.PlatformLabel(g.Platforms == null ? null : g.Platforms.Select(p=>p.Name)))).ToList();
                    var saved = WorkspaceDraftPolicy.Save(current, compared, draft, library);
                    if (!LiveFieldPreviewMatches(selected))
                        throw new InvalidOperationException("IGDB evidence changed. Recheck fields first.");
                    reviewState.SaveDraft(selected.GameId, saved);
                    dialog.DialogResult = true;
                }
                catch (Exception ex) {error.Text = ex.Message;}
            }, true);
            footer.Children.Add(save);
            footer.Children.Add(ActionButton("Reset draft", "\uE711", () =>
            {
                reviewState.ForgetDraft(selected.GameId);
                dialog.DialogResult = true;
            }));
            footer.Children.Add(ActionButton("Cancel", "\uE8BB", () => dialog.Close()));
            dialog.Content = root;
            if (dialog.ShowDialog() == true)
            {
                UpdateInspector();
                scanStatus.Text = "Draft preferences updated for " + before.Name +
                    ". Session-only proposal; no import or metadata write performed.";
            }
        }

        // The library entry point has no implicit selection. Show what is missing
        // in the filtered scope, without an online lookup or loading every cover.
        private void UpdateOverview()
        {
            if (overviewCurrent) return;
            var shown=table.Items.OfType<LibraryWorkspaceItem>().ToList();
            var eligible=shown.Where(x=>x.CanAutoScan && x.MissingMask!=0).ToList();
            var body=new StackPanel {Margin=new Thickness(16,14,16,12)};
            var title=Label(eligible.Count==0 ? (shown.Count==0 ? "No games shown" : "Nothing to scan here") :
                "Missing details and artwork",18,Text);
            title.FontWeight=FontWeights.SemiBold;
            body.Children.Add(title);
            var summary=Label(eligible.Count==0 ? (items.Count==0 ? notice.Text :
                "Try another filter or select a game to see its status.") :
                eligible.Count+(eligible.Count==1 ? " game can be checked." : " games can be checked.")+
                " These counts show gaps in Playnite. IGDB may have only some of the missing information.",13,Muted);
            summary.Margin=new Thickness(0,5,0,10);
            body.Children.Add(summary);
            if (eligible.Count>0)
            {
                foreach (CatalogMissingField field in Enum.GetValues(typeof(CatalogMissingField)))
                {
                    int bit=(int)field;
                    if (bit==0) continue;
                    int missing=eligible.Count(x=>(x.MissingMask & bit)!=0);
                    if (missing==0) continue;
                    var line=new DockPanel {Margin=new Thickness(0,4,0,4)};
                    var value=Label(missing.ToString(),14,Accent);
                    value.FontWeight=FontWeights.SemiBold;
                    DockPanel.SetDock(value,Dock.Right);
                    line.Children.Add(value);
                    line.Children.Add(Label(CatalogEnrichmentNeeds.Describe(bit),13,Text));
                    body.Children.Add(line);
                }
                var tip=Label("Select a game for details. Choose Review first to see changes before applying them.",13,Muted);
                tip.Margin=new Thickness(0,12,0,0);
                body.Children.Add(tip);
            }
            overview.Content=body;
            overview.ScrollToTop();
            overviewCurrent=true;
        }

        private void UpdateInspector()
        {
            if (detailTitle == null) return;
            var row = table == null ? null : table.SelectedItem as LibraryWorkspaceItem;
            overview.Visibility=row==null ? Visibility.Visible : Visibility.Collapsed;
            gameInspector.Visibility=row==null ? Visibility.Collapsed : Visibility.Visible;
            if (row==null) UpdateOverview();
            detailTitle.Text = row == null ? "Choose a game" : row.Title;
            detailPlatform.Text = row == null ? "" : row.Platform +
                (String.IsNullOrWhiteSpace(row.Source) ? "" : "  ·  Source: " + row.Source);
            detailStatus.Text = row == null ? "Select a row to see what needs attention." : row.Status;
            detailStatus.Foreground = row == null ? Muted : row.StatusBrush;
            detailMatch.Text = row == null || !row.FromSaved ? "" :
                "IGDB: " + row.Candidate;
            detailMatch.Visibility = detailMatch.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            detailHelp.Text = row!=null && row.Group==WorkspaceTaskGroup.CheckNeeded && needsSetup && !recoveryBlocked ?
                "Connect IGDB to check this game's missing fields." : NextStepFor(row);
            detailHelp.ToolTip = row == null ? null : row.Detail;
            if (detailEvidence != null) detailEvidence.Text = SavedEvidence(row);
            if (identitySearchButton != null)
                identitySearchButton.IsEnabled = !scanning && !checkingLiveFields && row != null && row.FromSaved && row.CanMark;
            long savedIgdbId;
            bool hasSavedId = row != null && row.FromSaved && row.CanMark &&
                Int64.TryParse(row.CachedCatalogId, out savedIgdbId) && savedIgdbId > 0 &&
                !String.IsNullOrWhiteSpace(row.CachedCatalogName);
            if (identityConfirmButton != null)
                identityConfirmButton.IsEnabled = !scanning && !checkingLiveFields && hasSavedId && !row.IdentityConfirmed && row.IdentityConflict==null;
            if (ignoreRestoreButton != null)
            {
                bool canIgnore = row != null && row.Group != WorkspaceTaskGroup.Updated &&
                    row.Group != WorkspaceTaskGroup.NeedsRecovery;
                ignoreRestoreButton.Visibility = canIgnore ? Visibility.Visible : Visibility.Collapsed;
                ignoreRestoreButton.IsEnabled = canIgnore && !scanning && !checkingLiveFields &&
                    !checkingBatchFields && !nativeApplying;
                ignoreRestoreButton.Content = IconLabel("\uE711",
                    row != null && row.Group == WorkspaceTaskGroup.Ignored ?
                    "Restore this game" : "Ignore this game", Text);
            }
            if (identityForgetButton != null)
            {
                identityForgetButton.Visibility = row != null && row.IdentityConfirmed ?
                    Visibility.Visible : Visibility.Collapsed;
                identityForgetButton.IsEnabled = !scanning && !checkingLiveFields && row != null && row.IdentityConfirmed;
            }
            if (detailVerification != null)
            {
                detailVerification.Text = row != null && row.IdentityConflict!=null ? row.IdentityConflict :
                    row != null && row.IdentityConfirmed ? "Identity confirmed by you" : "";
                detailVerification.Visibility = detailVerification.Text.Length == 0 ?
                    Visibility.Collapsed : Visibility.Visible;
            }
            bool hasLiveFields = LiveFieldPreviewMatches(row);
            var draftState = CurrentDraft(row);
            if (reviewFocusedButton != null)
            {
                bool needsMatch = NeedsManualIdentity(row);
                reviewFocusedButton.IsEnabled = !BusyForNavigation() && (hasSavedId || needsMatch);
                reviewFocusedButton.Visibility = hasSavedId || needsMatch ? Visibility.Visible : Visibility.Collapsed;
                reviewFocusedButton.Content = IconLabel("\uE8A7", needsMatch ?
                    "Review match..." : "Review this game...", Text);
                reviewFocusedButton.ToolTip = needsMatch ?
                    "Choose and confirm the correct IGDB game. Metadata approval remains separate." :
                    "Review only the focused game; import still requires live checks and separate approval.";
            }
            if (editDraftButton != null)
            {
                editDraftButton.Visibility=hasSavedId && row.IdentityConflict==null ? Visibility.Visible : Visibility.Collapsed;
                editDraftButton.IsEnabled = !BusyForNavigation() && hasSavedId && row.IdentityConflict==null;
                editDraftButton.Content = IconLabel("\uE70F", draftState == null ?
                    "Customize metadata" : "Edit saved metadata choices", Text);
            }
            if (draftStatus != null)
            {
                draftStatus.Text = draftState == null ?
                    "No custom field choices saved." :
                    "Session draft · " + (hasLiveFields ? WorkspaceDraftPolicy.IncludedAvailable(
                        reviewState.LiveFields, draftState.Draft).ToString() + " possible additions included" :
                        "recheck IGDB fields to edit") +
                    (draftState.Draft.CustomTitleEnabled ? " · proposed title" : "") +
                    (draftState.Draft.CustomDescriptionEnabled ? " · custom description" : "") +
                    ". Not import approval.";
                draftStatus.Foreground = Accent;
                draftStatus.Visibility = draftState == null ? Visibility.Collapsed : Visibility.Visible;
            }
            if (detailFieldSummary != null)
            {
                int count = row == null ? 0 : CatalogEnrichmentNeeds.Count(row.MissingMask);
                detailFieldSummary.Text = row == null ? "No game selected" :
                    count + (count == 1 ? " missing field" : " missing fields") +
                    (count>0 ? " · " + row.Missing.Replace("; ",", ") : "") +
                    (hasLiveFields ? " · " + reviewState.LiveFields.PossibleAdditions +
                        " possible addition" + (reviewState.LiveFields.PossibleAdditions == 1 ? "" : "s") :
                        row != null && row.Group == WorkspaceTaskGroup.NoNewInformation && row.MissingMask != 0 ?
                        " · 0 available at last check" : "");
            }
            if (cancelFieldCheckButton != null)
            {
                cancelFieldCheckButton.IsEnabled = checkingLiveFields;
                cancelFieldCheckButton.Visibility = checkingLiveFields ? Visibility.Visible : Visibility.Collapsed;
            }
            if (liveFieldStatus != null)
            {
                liveFieldStatus.Text = checkingLiveFields ? "Checking for missing fields on IGDB..." :
                    hasLiveFields ? "Exact IGDB record fetched this session. Potential additions only: " +
                    "media downloads, identity and import still require verification and approval." :
                    hasSavedId ? "Customize metadata to check available values." : "Check the match before comparing IGDB values.";
                liveFieldStatus.Foreground = hasLiveFields ? Good : Muted;
            }
            if (fieldComparison != null)
                fieldComparison.ItemsSource = hasLiveFields ? reviewState.LiveFields.Fields.Select(x =>
                    new WorkspaceFieldPreviewRow {Field = x.Field, Current = x.Current,
                        Proposed = WorkspaceDraftPolicy.ActionLabel(x,
                            draftState == null ? null : draftState.Draft)}).ToList() : FieldPreview(row);
            if (previousGameButton != null)
            {
                var visible = table.Items.Cast<object>().OfType<LibraryWorkspaceItem>().ToList();
                int position = visible.FindIndex(x => row != null && x.GameId == row.GameId);
                previousGameButton.IsEnabled = position > 0;
                nextGameButton.IsEnabled = position >= 0 && position < visible.Count - 1;
            }
            if (existingCover == null) return;
            existingCover.Source = null; existingIcon.Source = null; existingBackground.Source = null;
            headlineCover.Source = null;
            headlineArtFallback.Visibility = Visibility.Visible;
            ClearSuggestedArtwork();
            if (row == null)
            {
                artworkNote.Text = "Choose a game to see artwork already in Playnite.";
                suggestedArtButton.IsEnabled = false;
                return;
            }
            Game game;
            if (knownGames.TryGetValue(row.GameId, out game))
            {
                bool compact = ShowExisting(headlineCover, game.CoverImage, 180);
                headlineArtFallback.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                // Decode only the small cover during list navigation. The full
                // gallery's extra images are loaded when the user expands it.
                bool galleryOpen = artworkExpander != null && artworkExpander.IsExpanded;
                existingCover.Source = galleryOpen ? headlineCover.Source : null;
                bool icon = galleryOpen && ShowExisting(existingIcon, game.Icon, 110);
                bool background = galleryOpen && ShowExisting(existingBackground, game.BackgroundImage, 230);
                artworkNote.Text = !galleryOpen ? "Expand to see current artwork. Online previews are opt-in." :
                    compact || icon || background ?
                    "Existing Playnite artwork is above. Missing images are blank." :
                    "No local artwork to display. Internet artwork is not loaded automatically.";
            }
            suggestedArtButton.IsEnabled = row.FromSaved &&
                (MetadataPlan.SafeImageId(row.SuggestedCoverId) || MetadataPlan.SafeImageId(row.SuggestedScreenshotId));
        }

        // Verify the live Playnite state BEFORE changing the lookup or confirmation
        // store. This does not certify a game identity or an import destination.
        private CatalogInput CurrentIdentityInput(LibraryWorkspaceItem selected)
        {
            if (selected == null || !selected.FromSaved || !selected.CanMark)
                throw new InvalidOperationException("Select a saved, unresolved game first.");
            Game original;
            if (!knownGames.TryGetValue(selected.GameId, out original) || original == null)
                throw new InvalidOperationException("Reload the library before reviewing this game.");
            var latest = api.Database.Games[selected.GameId];
            if (latest == null) throw new InvalidOperationException("Game removed from Playnite. Reload first.");
            var before = ScanInput(original);
            var live = ScanInput(latest);
            if (!String.Equals(live.Name, selected.Title, StringComparison.Ordinal) ||
                !String.Equals(live.Name, before.Name, StringComparison.Ordinal) ||
                !String.Equals(live.Platform, before.Platform, StringComparison.Ordinal) ||
                live.MissingMask != before.MissingMask || live.MissingCount <= 0 ||
                live.LocalReleaseYear != before.LocalReleaseYear)
                throw new InvalidOperationException("The game or supported metadata changed. Reload (F5) first.");
            return live;
        }
        // An explicit live field check never approves an IGDB identity or an import.
        // Validate saved lookup and current Playnite fields before AND after HTTPS.
        private void CheckLiveFieldAvailability(Action afterVerified)
        {
            if (checkingLiveFields)
            {
                reviewState.FocusedFields.Cancel();
                return;
            }
            if (scanning || table == null) return;
            var selected = table.SelectedItem as LibraryWorkspaceItem;
            CatalogInput input;
            CatalogCredentialData credentials;
            long igdbId;
            CatalogScanRecord expected;
            try
            {
                input = CurrentIdentityInput(selected);
                if (selected.IdentityConflict!=null || !Int64.TryParse(selected.CachedCatalogId, out igdbId) || igdbId <= 0 ||
                    String.IsNullOrWhiteSpace(selected.CachedCatalogName))
                    throw new InvalidOperationException("Choose a saved IGDB identity first.");
                expected = ConfirmUnchangedLookup(input, selected.CachedCatalogId, selected.CachedCatalogName,
                    null, selected.CachedScannedUtc);
                credentials = IdentityCredentials();
            }
            catch (Exception ex)
            {
                api.Dialogs.ShowMessage(ex.Message, "IGDB field comparison");
                return;
            }
            var expectedId = selected.CachedCatalogId;
            var expectedTitle = selected.CachedCatalogName;
            reviewState.LiveFields = null;
            var cancellation = reviewState.FocusedFields.Start();
            UpdateScanControls();
            Task.Run(() => {
                CatalogGame exact = null;
                string error = null;
                bool canceled = false;
                try
                {
                    exact = new WorkspaceIdentityReview(dataPath).FetchExact(igdbId,
                        credentials.ClientId, credentials.ClientSecret, cancellation);
                }
                catch (OperationCanceledException) {canceled = true;}
                catch (Exception ex) {error = ex.Message;}
                window.Dispatcher.BeginInvoke(new Action(() => {
                    reviewState.FocusedFields.Complete();
                    if (!window.IsVisible) return;
                    if (canceled || cancellation.IsCancellationRequested)
                    {
                        scanStatus.Text = "IGDB field check canceled. No metadata changed.";
                    }
                    else if (error != null)
                    {
                        scanStatus.Text = "IGDB field check unavailable: " + error;
                    }
                    else
                    {
                        try
                        {
                            var current = CurrentIdentityInput(selected);
                            var cache = LoadReviewCache();
                            ConfirmUnchangedLookup(current, expectedId, expectedTitle, cache, selected.CachedScannedUtc);
                            if (current.Id != input.Id || current.MissingMask != input.MissingMask ||
                                current.LocalReleaseYear != input.LocalReleaseYear ||
                                !String.Equals(current.Name, input.Name, StringComparison.Ordinal) ||
                                !String.Equals(current.Platform, input.Platform, StringComparison.Ordinal))
                                throw new InvalidOperationException("Playnite metadata changed during IGDB lookup.");
                            string identityConflict=WorkspaceIdentityRules.ExactConflict(current,igdbId,expectedTitle,exact);
                            if (identityConflict!=null)
                            {
                                cache.ReplaceCheckedIdentity(current,expected,
                                    WorkspaceRefreshPolicy.RejectIdentity(current,expected,identityConflict),DateTime.UtcNow,cancellation);
                                reviewState.ForgetStrict(current.Id);
                                SafeReload();
                                throw new InvalidOperationException(identityConflict);
                            }
                            var compared = WorkspaceLiveComparison.Build(current, exact,
                                igdbId, expectedTitle);
                            if (cache.SaveExactAvailability(current,expected,compared,DateTime.UtcNow,cancellation))
                                SafeReload();
                            reviewState.LiveFields = compared;
                            scanStatus.Text = "Checked IGDB fields for " + current.Name +
                                ": " + compared.PossibleAdditions +
                                " possible addition(s). No import approved.";
                        }
                        catch (Exception ex)
                        {
                            reviewState.LiveFields = null;
                            scanStatus.Text = "Field comparison invalidated: " + ex.Message;
                        }
                    }
                    UpdateScanControls();
                    if (afterVerified!=null && !canceled && !cancellation.IsCancellationRequested &&
                        error==null && reviewState.LiveFields!=null) afterVerified();
                }));
            });
        }
        private CatalogScanCache LoadReviewCache()
        {
            var cache = new CatalogScanCache(dataPath);
            cache.Load(); // Never overwrite or ignore malformed saved records.
            return cache;
        }
        private CatalogScanRecord ConfirmUnchangedLookup(CatalogInput live, string id, string title,
            CatalogScanCache snapshot = null, string expectedTimestamp = null)
        {
            var cache = snapshot ?? LoadReviewCache();
            CatalogScanRecord record;
            if (!cache.TryGet(live, DateTime.UtcNow, out record) ||
                (expectedTimestamp != null && !String.Equals(record.ScannedUtc,expectedTimestamp,StringComparison.Ordinal)) ||
                !WorkspaceIdentityRules.SameSaved(record, id, title, live))
                throw new InvalidOperationException("Saved IGDB suggestion changed. Reload before comparing fields.");
            return record;
        }
        private CatalogCredentialData IdentityCredentials()
        {
            var values = new CatalogCredentialStore(dataPath).Load();
            if (String.IsNullOrWhiteSpace(values.ClientId) ||
                String.IsNullOrWhiteSpace(values.ClientSecret))
                throw new InvalidOperationException("Configure your Twitch/IGDB credentials in Settings first.");
            return values;
        }
        private static string CandidateLabel(CatalogGame value)
        {
            if (value == null) return "(no IGDB record)";
            string platforms = String.Join(", ", (value.Platforms ?? new List<string>()).Take(3));
            return (value.Name ?? "(untitled)") + "   ·   ID " + value.Id +
                (value.FirstReleaseYear > 0 ? " · " + value.FirstReleaseYear : "") +
                (platforms.Length == 0 ? " · platform not specified" : " · " + platforms);
        }
        private sealed class IdentityChoiceRow
        {
            internal CatalogGame Record;
            public string Title { get { return Record == null ? "" : Record.Name ?? ""; } }
            public string Platform { get { return Record == null || Record.Platforms == null ||
                Record.Platforms.Count == 0 ? "Not listed" : String.Join(", ", Record.Platforms); } }
            public string Year { get { return Record != null && Record.FirstReleaseYear > 0 ?
                Record.FirstReleaseYear.ToString() : "—"; } }
            public string Id { get { return Record == null ? "" : Record.Id.ToString(); } }
            public string ChoiceLabel {get {return (IsSuggested ? "★ " : "")+Title+" · "+Year+" · #"+Id;}}
            public string EvidenceLabel {get {return Title+" · "+Year+" · "+Platform+Environment.NewLine+Relevance+" · IGDB "+Id;}}
            public string Relevance { get; set; }
            internal bool IsSuggested;
            public string DecisionDetail { get; set; }
        }
        // Presentation order only. These labels are not matching evidence or
        // permission to import; the selected ID is always re-fetched by the service.
        private IDictionary<Guid,string> reviewReleaseOrigins = new Dictionary<Guid,string>();
        private CatalogInput ReviewRankingInput(Game game)
        {
            var input=ScanInput(game);
            input.CheckReleaseOrigin(reviewReleaseOrigins);
            input.ReviewDevelopers=game.Developers==null ? null : game.Developers.Where(x=>x!=null).Select(x=>x.Name).ToArray();
            input.ReviewPublishers=game.Publishers==null ? null : game.Publishers.Where(x=>x!=null).Select(x=>x.Name).ToArray();
            input.ReviewGenres=game.Genres==null ? null : game.Genres.Where(x=>x!=null).Select(x=>x.Name).ToArray();
            return input;
        }
        private static List<IdentityChoiceRow> DisplayCandidateRows(IEnumerable<CatalogGame> games,
            CatalogInput local, ISet<long> rejected, out int incompatible,bool incomplete=false,long verifiedId=0)
        {
            var ranked=WorkspaceIdentityRules.RankOptions(local,games,rejected,out incompatible);
            long suggested=incomplete ? 0 : WorkspaceIdentityRules.SuggestedChoice(ranked,verifiedId);
            return ranked.Take(25).Select(x=>new IdentityChoiceRow {Record=x.Game,
                IsSuggested=x.Game.Id==suggested,
                DecisionDetail=incomplete ? "Search incomplete · retry before accepting a recommendation." :
                    x.Game.Id==suggested && verifiedId>0 ? "Title and release checked · confirm this match." :
                    x.Fit==IdentityPlatformFit.Unknown ? "Platform missing · verify the release." :
                    x.EditionConflict ? "The edition differs · verify the release." :
                    x.AliasOnly ? "An alternate name agrees · the official title differs." :
                    !x.Game.GameTypeId.HasValue ? "IGDB has not identified the release type." :
                    x.Conflict && !x.Title ? "Title differs · compare the full game name." :
                    x.Conflict ? "Title or release evidence conflicts · check the intended game." :
                    x.Game.Id==suggested && x.Developer && !x.Supported ? "Developer agrees: "+x.MatchingDeveloper+" · confirm the release." :
                    x.Game.Id==suggested ? (x.Steam ? "Steam link agrees" : "Release year agrees")+" · confirm the edition." :
                    ranked.Count>1 ? "Multiple leads · compare release and platform." : "Confirm this release against your copy.",
                Relevance=(x.Game.Id==suggested ? "Suggested · " : "Review required · ")+x.Evidence}).ToList();
        }
        private void ShowIdentitySearch()
        {
            var selected = table == null ? null : table.SelectedItem as LibraryWorkspaceItem;
            if (selected != null) ShowIdentitySearch(selected.GameId, false);
        }
        private bool ShowIdentitySearch(Guid selectedGameId, bool restoreReviewMark)
        {
            return ShowIdentitySearch(selectedGameId,restoreReviewMark,true);
        }
        private bool ShowIdentitySearch(Guid selectedGameId, bool restoreReviewMark, bool searchOnOpen,
            List<CatalogGame> preparedAlternatives=null)
        {
            if (BusyForNavigation() || selectedGameId == Guid.Empty) return false;
            var selected = items.FirstOrDefault(x => x.GameId == selectedGameId);
            if (selected == null || !selected.FromSaved || !selected.CanMark) return false;
            if (needsSetup) {ShowIgdbSettings();return false;}
            CatalogCredentialData credentials;
            CatalogInput before;
            try {before=CurrentIdentityInput(selected); credentials = IdentityCredentials();}
            catch (Exception ex)
            {api.Dialogs.ShowMessage(ex.Message, "IGDB identity review");return false;}
            var dialog = new Window {Title = "Choose IGDB game — " + selected.Title,
                Owner = window, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Background, ResizeMode = ResizeMode.CanResize};
            FitWindow(dialog,1000,670,670,475);
            var root = new DockPanel {Margin = new Thickness(18)};
            var head = new StackPanel {Margin = new Thickness(0, 0, 0, 12)};
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            var heading = Label("Find the correct IGDB game", 19, Text);
            heading.FontWeight = FontWeights.SemiBold;
            head.Children.Add(heading);
            var context = Label("Playnite · " + selected.Title + "   |   " + selected.Platform, 12, Muted);
            context.Margin = new Thickness(0, 3, 0, 10); head.Children.Add(context);
            if (selected.IdentityConflict!=null) head.Children.Add(Label(selected.IdentityConflict,12,Warning));
            var queryRow = new Grid {Margin = new Thickness(0, 0, 0, 8), Height = ToolbarHeight};
            queryRow.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(1, GridUnitType.Star)});
            queryRow.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            head.Children.Add(queryRow);
            // Use the existing discovery-only normalization to make filename-like
            // titles easier to search; this is never identity or rename evidence.
            var suggestedSearch = CatalogCore.DiscoveryTitle(selected.Title, selected.Platform);
            if (!WorkspaceIdentityRules.ValidSearch(suggestedSearch)) suggestedSearch = selected.Title;
            var query = new TextBox {Text = suggestedSearch, Height = ToolbarHeight, FontSize = 13,
                Padding = new Thickness(9, 0, 9, 0), VerticalContentAlignment = VerticalAlignment.Center,
                Background = Panel, Foreground = Text, BorderBrush = Stroke};
            System.Windows.Automation.AutomationProperties.SetName(query,"IGDB title");
            queryRow.Children.Add(query);
            var idRow = new Grid {Margin = new Thickness(0, 0, 0, 10), Height = ToolbarHeight};
            idRow.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            idRow.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(176)});
            idRow.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            head.Children.Add(idRow);
            var exactCaption = Label("Or enter exact IGDB ID", 12, Muted);
            exactCaption.Margin = new Thickness(0, 0, 10, 0);
            idRow.Children.Add(exactCaption);
            var idField = new TextBox {Height = ToolbarHeight, FontSize = 13,
                Padding = new Thickness(9, 0, 9, 0), VerticalContentAlignment = VerticalAlignment.Center,
                Background = Panel, Foreground = Text, BorderBrush = Stroke};
            System.Windows.Automation.AutomationProperties.SetName(idField,"Exact IGDB ID");
            Grid.SetColumn(idField, 1); idRow.Children.Add(idField);
            var status = Label("Search by title, or check an exact ID.", 12, Muted);
            head.Children.Add(status);
            var footer = new Grid {Margin = new Thickness(0, 11, 0, 0)};
            footer.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(1, GridUnitType.Star)});
            footer.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            var safety = Label("Check the game and edition. You can come back to this decision later.", 11, Muted);
            footer.Children.Add(safety);
            var footerActions = new StackPanel {Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right};
            Grid.SetColumn(footerActions, 1); footer.Children.Add(footerActions);
            var results = new DataGrid {AutoGenerateColumns = false, IsReadOnly = true,
                CanUserAddRows = false, CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Single,
                SelectionUnit = DataGridSelectionUnit.FullRow, RowHeight = 36, ColumnHeaderHeight = 36,
                Background = Panel, Foreground = Text, RowBackground = Panel,
                AlternatingRowBackground = AlternateRow, AlternationCount = 2,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                BorderBrush = Stroke, BorderThickness = new Thickness(1),
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalGridLinesBrush = SoftStroke, EnableRowVirtualization = true};
            var choiceHeaderStyle = new Style(typeof(DataGridColumnHeader));
            choiceHeaderStyle.Setters.Add(new Setter(Control.BackgroundProperty, PanelRaised));
            choiceHeaderStyle.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
            choiceHeaderStyle.Setters.Add(new Setter(Control.BorderBrushProperty, SoftStroke));
            choiceHeaderStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
            choiceHeaderStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 5, 8, 5)));
            choiceHeaderStyle.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            results.ColumnHeaderStyle = choiceHeaderStyle;
            var choiceCellStyle = new Style(typeof(DataGridCell));
            choiceCellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 3, 10, 3)));
            choiceCellStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            choiceCellStyle.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            choiceCellStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            // WPF otherwise renders a bright keyboard-focus rectangle around each
            // clicked cell, even when the picker is configured for whole rows.
            // Keep the chosen game visually unified as one selected row.
            choiceCellStyle.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            choiceCellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            choiceCellStyle.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            var choiceSelectedCell = new Trigger {Property = DataGridCell.IsSelectedProperty, Value = true};
            choiceSelectedCell.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            choiceSelectedCell.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            choiceSelectedCell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            choiceCellStyle.Triggers.Add(choiceSelectedCell);
            ShowKeyboardFocus(choiceCellStyle);
            results.CellStyle = choiceCellStyle;
            var choiceRowStyle = SelectableRows();
            choiceRowStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new Binding("Relevance") {
                StringFormat="{0}"
            }));
            results.RowStyle = choiceRowStyle;
            AddColumn(results, "IGDB game", "Title", 300);
            AddColumn(results, "Platform(s)", "Platform", 250);
            AddColumn(results, "Year", "Year", 62);
            AddColumn(results, "IGDB ID", "Id", 90);
            results.Columns[0].Width = new DataGridLength(2.2, DataGridLengthUnitType.Star);
            results.Columns[1].Width = new DataGridLength(1.7, DataGridLengthUnitType.Star);
            results.Columns[2].Width = new DataGridLength(68);
            results.Columns[3].Width = new DataGridLength(95);
            ScrollViewer.SetHorizontalScrollBarVisibility(results, ScrollBarVisibility.Auto);
            System.Windows.Automation.AutomationProperties.SetName(results,"Candidate identities");
            Button find = null, use = null, exact = null;
            bool busyLookup = false;
            bool mapped=CatalogCore.TargetPlatforms(before).Length>0;
            var rejected=new HashSet<long>();
            var returned=new List<CatalogGame>();
            CatalogGame checkedChoice=null;
            CancellationTokenSource active = null;
            dialog.Closed += (sender, args) => {if (active != null) active.Cancel();};
            Action updateControls = () => {
                long number;
                find.IsEnabled = !busyLookup && WorkspaceIdentityRules.ValidSearch(query.Text);
                use.IsEnabled = !busyLookup && mapped && (checkedChoice!=null || results.SelectedItem!=null);
                use.Content=IconLabel("\uE8FB",checkedChoice==null ? "Check selected match" : "Confirm match",Background);
                System.Windows.Automation.AutomationProperties.SetName(use,checkedChoice==null ? "Check selected match" : "Confirm match");
                exact.IsEnabled = !busyLookup && mapped && Int64.TryParse(idField.Text.Trim(),out number) &&
                    number>0 && !rejected.Contains(number);
                query.IsEnabled = !busyLookup;
                idField.IsEnabled = !busyLookup && mapped;
                results.IsEnabled = !busyLookup;
            };
            Func<CatalogInput> readCurrent=()=>{
                var live=CurrentIdentityInput(selected);
                if (live.Platform!=before.Platform || live.MissingMask!=before.MissingMask ||
                    live.LocalReleaseYear!=before.LocalReleaseYear || live.SteamAppId!=before.SteamAppId ||
                    !CatalogCore.TargetPlatforms(live).SequenceEqual(CatalogCore.TargetPlatforms(before)))
                    throw new InvalidOperationException("The game changed. Reopen match review to check its current details.");
                return live;
            };
            Action showRows=()=>{
                int incompatible;
                var visible=DisplayCandidateRows(returned,ReviewRankingInput(knownGames[selectedGameId]),rejected,out incompatible);
                results.ItemsSource=visible;
                results.SelectedItem=null;
                var omitted=incompatible==0 ? "" : " "+incompatible+" incompatible result(s) excluded.";
                status.Text=!mapped ? "The Playnite platform needs a supported mapping before a match can be confirmed." :
                    (visible.Count==0 ? "No candidates to check. Try another title or enter a known IGDB ID." :
                        visible.Count+(visible.Count==25 ? " candidates shown." : " candidate(s).")+
                        " Select one to check its exact IGDB record.")+omitted;
            };
            var service = new WorkspaceIdentityReview(dataPath);
            Action<long> pick = igdbId => {
                if (busyLookup || !mapped || igdbId<=0 || rejected.Contains(igdbId)) return;
                checkedChoice=null;
                var request=active=new CancellationTokenSource();
                var localToken=request.Token;
                busyLookup=true;updateControls();
                status.Text = "Checking IGDB ID " + igdbId + "…";
                Task.Run(() => {
                    CatalogGame fetched = null; string failure = null;
                    try {fetched = service.FetchExact(igdbId, credentials.ClientId,
                        credentials.ClientSecret, localToken);}
                    catch (OperationCanceledException) {failure = "Verification canceled.";}
                    catch (Exception ex) {failure = ex.Message;}
                    var final = fetched;var error = failure;
                    dialog.Dispatcher.BeginInvoke(new Action(() => {
                        active=null;request.Dispose();
                        if (!dialog.IsVisible) return;
                        busyLookup=false;updateControls();
                        if (error != null) {status.Text = error;return;}
                        CatalogInput liveIdentity;
                        try {liveIdentity=readCurrent();}
                        catch (Exception ex) {status.Text=ex.Message;return;}
                        string conflict=WorkspaceIdentityRules.ExactConflict(liveIdentity,igdbId,final==null?null:final.Name,final);
                        if (conflict!=null)
                        {
                            if (WorkspaceIdentityRules.CandidatePlatform(liveIdentity,final)==IdentityPlatformFit.Incompatible)
                            {
                                rejected.Add(igdbId);
                                showRows();
                            }
                            status.Text=conflict+" Try another title or IGDB ID, or close and return later.";
                            updateControls();
                            return;
                        }
                        checkedChoice=final;
                        status.Text=CandidateLabel(final)+"\nConfirm match saves this identity. Metadata approval follows.";
                        updateControls();use.Focus();
                    }));
                });
            };
            find = ActionButton("Search IGDB", "\uE721", () => {
                if (busyLookup) return;
                if (!WorkspaceIdentityRules.ValidSearch(query.Text))
                {status.Text = "Enter a game title of 2–120 characters.";return;}
                string term = query.Text;
                checkedChoice=null;
                results.SelectedItem=null;
                var request=active=new CancellationTokenSource();
                var localToken=request.Token;
                busyLookup=true;updateControls();
                status.Text = "Searching IGDB…";
                Task.Run(() => {
                    List<CatalogGame> found = null;string failure = null;
                    try {found = service.Search(term,before,credentials.ClientId,credentials.ClientSecret,localToken);}
                    catch (OperationCanceledException) {failure = "Search canceled.";}
                    catch (Exception ex) {failure = ex.Message;}
                    var error = failure;
                    dialog.Dispatcher.BeginInvoke(new Action(() => {
                        active=null;request.Dispose();
                        if (!dialog.IsVisible) return;
                        busyLookup=false;updateControls();
                        if (error != null) {status.Text = error;return;}
                        returned=found;
                        showRows();
                    }));
                });
            });
            find.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(find, 1); queryRow.Children.Add(find);
            exact = ActionButton("Check exact ID", "\uE8A7", () => {
                long number;
                if (!Int64.TryParse(idField.Text.Trim(), out number) || number <= 0)
                {status.Text = "Enter a positive numeric IGDB ID.";return;}
                pick(number);
            });
            exact.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(exact, 2); idRow.Children.Add(exact);
            use = ActionButton("Check selected match", "\uE8FB", () => {
                if (checkedChoice==null)
                {
                    var choice=results.SelectedItem as IdentityChoiceRow;
                    if (choice!=null) pick(choice.Record.Id);
                    return;
                }
                try
                {
                    service.StageChoice(readCurrent(),selected.CachedCatalogId,selected.CachedCatalogName,
                        checkedChoice,selected.StaleChoiceKey,true);
                    markedIds.Remove(selected.GameId);
                    dialog.DialogResult=true;
                }
                catch (Exception ex) {status.Text="Could not save match. "+ex.Message;}
            }, true);
            Action resetChoice=()=>{
                if (checkedChoice!=null)
                {
                    checkedChoice=null;
                    status.Text="Check the selected match or exact ID again.";
                }
                updateControls();
            };
            results.SelectionChanged+=(sender,args)=>resetChoice();
            query.TextChanged+=(sender,args)=>resetChoice();
            idField.TextChanged+=(sender,args)=>resetChoice();
            query.KeyDown+=(sender,args)=>{if (args.Key==Key.Enter && find.IsEnabled) {
                args.Handled=true;find.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}};
            idField.KeyDown+=(sender,args)=>{if (args.Key==Key.Enter && exact.IsEnabled) {
                args.Handled=true;exact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}};
            footerActions.Children.Add(use);
            var closePicker=ActionButton("Close", "\uE8BB", () => dialog.Close());
            closePicker.IsCancel=true;
            footerActions.Children.Add(closePicker);
            root.Children.Add(results);
            dialog.Content = root;
            if (preparedAlternatives!=null)
            {
                returned=preparedAlternatives;
                showRows();
            }
            updateControls();
            if (searchOnOpen) dialog.ContentRendered+=(sender,args)=>{
                if (find.IsEnabled && WorkspaceIdentityRules.ValidSearch(query.Text))
                    find.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            if (dialog.ShowDialog() != true) return false;
            // Restore review intent only after the exact choice is explicitly
            // confirmed. No previous strict evidence, fields or write approval survives.
            if (restoreReviewMark) markedIds.Add(selected.GameId);
            SafeReload();
            var current = items.FirstOrDefault(x => x.GameId == selected.GameId);
            if (current == null || !current.CanMark || !current.FromSaved ||
                NeedsManualIdentity(current) ||
                (restoreReviewMark && !markedIds.Contains(selected.GameId)))
            {
                markedIds.Remove(selected.GameId);
                scanStatus.Text = "IGDB choice saved, but the game changed. Reload before reviewing.";
                return false;
            }
            scanStatus.Text = "Confirmed the correct IGDB match for " + selected.Title +
                ". Metadata approval remains separate.";
            return true;
        }
        private void StartConfirmIdentity()
        {
            if (scanning) return;
            if (needsSetup) {ShowIgdbSettings();return;}
            var selected = table == null ? null : table.SelectedItem as LibraryWorkspaceItem;
            long igdbId;
            if (selected == null || !selected.FromSaved || !selected.CanMark ||
                selected.IdentityConfirmed || !Int64.TryParse(selected.CachedCatalogId, out igdbId) ||
                igdbId <= 0 || String.IsNullOrWhiteSpace(selected.CachedCatalogName)) return;
            CatalogCredentialData credentials;
            CatalogInput before;
            try {before=CurrentIdentityInput(selected); credentials = IdentityCredentials();}
            catch (Exception ex) {api.Dialogs.ShowMessage(ex.Message, "IGDB identity review");return;}
            var token = scanOperation.Start();
            scanStatus.Text = "Checking exact IGDB identity before manual confirmation...";
            UpdateScanControls();
            Task.Run(() => {
                CatalogGame exact = null;string failure = null;
                try {exact = new WorkspaceIdentityReview(dataPath).FetchExact(igdbId,
                    credentials.ClientId, credentials.ClientSecret, token);}
                catch (OperationCanceledException) {failure = "Identity check canceled.";}
                catch (Exception ex) {failure = ex.Message;}
                var fetched = exact;var error = failure;
                window.Dispatcher.BeginInvoke(new Action(() => {
                    scanOperation.Complete();
                    if (error != null) {scanStatus.Text = error;UpdateScanControls();return;}
                    string conflict=WorkspaceIdentityRules.ExactConflict(before,igdbId,selected.CachedCatalogName,fetched);
                    if (conflict!=null)
                    {
                        scanStatus.Text=conflict;
                        UpdateScanControls();return;
                    }
                    if (api.Dialogs.ShowMessage("Remember this exact IGDB identity for this Playnite game?\n\n" +
                        "Playnite: " + selected.Title + " · " + selected.Platform + "\n" +
                        "IGDB: " + CandidateLabel(fetched) + "\n\n" +
                        "Verify game, platform and edition carefully. This remembers only an " +
                        "identity decision. The importer STILL performs live verification, " +
                        "field comparison and requires separate backup and final approval.",
                        "Confirm IGDB identity", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                    {scanStatus.Text = "No identity decision saved.";UpdateScanControls();return;}
                    try
                    {
                        var live = CurrentIdentityInput(selected);
                        new WorkspaceIdentityReview(dataPath).Confirm(live,
                            selected.CachedCatalogId, selected.CachedCatalogName, fetched);
                        SafeReload();
                        scanStatus.Text = "Identity confirmed for " + selected.Title +
                            ". No Playnite metadata changed or import authorized.";
                    }
                    catch (Exception ex) {scanStatus.Text = "Confirmation not saved: " + ex.Message;}
                    UpdateScanControls();
                }));
            });
        }
        private void ForgetFocusedIdentity()
        {
            if (scanning) return;
            var selected = table == null ? null : table.SelectedItem as LibraryWorkspaceItem;
            if (selected == null || !selected.IdentityConfirmed) return;
            if (api.Dialogs.ShowMessage("Forget the manual IGDB confirmation for " +
                selected.Title + "?\nNo game metadata or history will be changed.",
                "Forget IGDB identity", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                var live = CurrentIdentityInput(selected);
                new WorkspaceIdentityReview(dataPath).Forget(live,
                    selected.CachedCatalogId, selected.CachedCatalogName);
                markedIds.Remove(selected.GameId);
                SafeReload();
                scanStatus.Text = "Identity confirmation forgotten; game requires review again.";
            }
            catch (Exception ex) {api.Dialogs.ShowMessage("Could not forget identity: " + ex.Message,
                "IGDB identity review");}
        }

        // DPAPI credential store. No plaintext settings files,
        // logs, exports, or automated network testing on opening the workspace.
        private bool BusyForNavigation()
        {
            return scanning || checkingLiveFields || checkingBatchFields || nativeApplying;
        }
        private static void AddColumn(DataGrid grid, string header, string property, double width, bool wrap = false)
        {
            var style = new Style(typeof(TextBlock));
            if (wrap)
            {
                style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                style.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(6,4,6,4)));
            }
            else style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty,
                wrap ? VerticalAlignment.Top : VerticalAlignment.Center));
            style.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(property)));
            grid.Columns.Add(new DataGridTextColumn {
                Header = header, Binding = new Binding(property),
                Width = wrap ? new DataGridLength(width,DataGridLengthUnitType.Star) : new DataGridLength(width),
                MinWidth = wrap ? width : 20,
                ElementStyle = style, IsReadOnly = true});
        }
        internal void Show()
        {
            Show(null);
        }

        internal void Show(HashSet<Guid> initialSelection)
        {
            window = api.Dialogs.CreateWindow(new WindowCreationOptions {ShowMinimizeButton = false});
            window.Title = "Smart Metadata Matcher — " + PreviewLabel + " · v" +
                typeof(SmartMetadataMatcherPlugin).Assembly.GetName().Version.ToString(3);
            FitWindow(window,1440,840,680,500);
            var owner = api.Dialogs.GetCurrentAppWindow();
            if (owner != null && owner != window) window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.Background = Background;
            window.Closing += (sender, args) => {
                if (!BusyForNavigation()) return;
                args.Cancel = true;
                scanOperation.Cancel();
                reviewState.Cancel();
                if (scanStatus != null) scanStatus.Text = "Stopping IGDB request at the next safe boundary...";
            };
            var root = new DockPanel {Margin = new Thickness(13)};

            // Task-first workspace with one explicit processing scope and one library status filter.
            var header = new StackPanel {Margin = new Thickness(0, 0, 0, 8)};
            DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
            var brand = new Grid {Margin = new Thickness(0, 0, 0, 9)};
            brand.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(1, GridUnitType.Star)});
            brand.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            header.Children.Add(brand);
            var identity = new StackPanel {Orientation = Orientation.Horizontal};
            identity.Children.Add(Symbol("\uE7FC", Accent, 31));
            var identityText = new StackPanel();
            var name = Label("Smart Metadata Matcher", 23, Text);
            name.FontWeight = FontWeights.SemiBold;
            identityText.Children.Add(name);
            identity.Children.Add(identityText);
            brand.Children.Add(identity);
            var trailing = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center};
            settingsButton = ActionButton("Settings", "\uE713", ShowWorkspaceSettings);
            settingsButton.ToolTip = "Connection, maintenance, diagnostics and help";
            trailing.Children.Add(settingsButton);
            trailing.Children.Add(ActionButton("History", "\uE81C", ShowHistoryPreview));
            Grid.SetColumn(trailing, 1); brand.Children.Add(trailing);

            scope = new ComboBox {MinWidth=150, Height=ToolbarHeight, FontSize=13,
                Background=Panel, Foreground=Text, BorderBrush=Stroke, Margin=new Thickness(0,0,ToolbarGap,0)};
            System.Windows.Automation.AutomationProperties.SetName(scope,"Library status filter");
            foreach (var label in LibraryViews)
                scope.Items.Add(new ComboBoxItem {Content=label});
            var nav = new WrapPanel {Margin = new Thickness(0, 8, 0, 8)};
            nav.Children.Add(NavigationTab("To improve", Text, ImproveView, out metricImprove));
            nav.Children.Add(NavigationTab("Needs attention", Warning, 1, out metricChoices));
            noticeFrame = Frame(Panel, SoftStroke, new Thickness(9, 6, 9, 6));
            noticeFrame.Margin = new Thickness(0, 0, 0, 8);
            notice = Label("",13,Text);
            var prompt=new DockPanel();
            noticeAction=ActionButton("Connect IGDB","\uE774",()=>{
                if (BusyForNavigation()) return;
                if (recoveryBlocked) ShowWorkspaceRecoveryStatus();
                else if (items.Count==0) SafeReload();
                else ShowIgdbSettings();
            },true);
            noticeAction.Margin=new Thickness(10,0,0,0);
            DockPanel.SetDock(noticeAction,Dock.Right);
            prompt.Children.Add(noticeAction);
            prompt.Children.Add(notice);
            noticeFrame.Child=prompt;
            noticeFrame.Visibility = Visibility.Collapsed;
            header.Children.Add(noticeFrame);
            // Full-width bottom action bar: direct actions for selected or visible games.
            var scanBar = new StackPanel();
            var taskCard=Frame(PanelRaised,Stroke,new Thickness(12,8,12,8));
            scanFooter=taskCard;
            taskCard.Margin=new Thickness(0,8,0,0);
            taskCard.Child=scanBar;
            var actionRow = new Grid();
            actionRow.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto, MaxWidth=260});
            actionRow.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            markControls=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};
            actionRow.Children.Add(markControls);
            var scanActions = new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(scanActions,1); actionRow.Children.Add(scanActions);
            scanBar.Children.Add(actionRow);
            scopeSummary=Label("Loading eligible games...",12,Muted);
            scopeSummary.Margin=new Thickness(0,0,0,2);scanBar.Children.Add(scopeSummary);
            automaticScanButton = ActionButton("Scan selected", "\uE8FB", () => StartSelectedWorkflow(WorkspaceScanScope.SelectedGames), true);
            visibleScanButton = ActionButton("Scan all shown", "\uE721", () => StartSelectedWorkflow(WorkspaceScanScope.CurrentView));
            markedScanButton = ActionButton("Scan saved selection", "\uE721", () => StartSelectedWorkflow(WorkspaceScanScope.MarkedGames));
            reviewBeforeApplying=new CheckBox {Content="Review first",Foreground=Text,
                IsChecked=false,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,ToolbarGap,0)};
            reviewBeforeApplying.ToolTip="Prepare matches and a review plan. No metadata is written without separate itemized approval.";
            scanActions.Children.Add(reviewBeforeApplying);
            scanActions.Children.Add(markedScanButton);
            batchButton=ActionButton("Select a batch...","\uE8FD",ShowBatchChoices);
            batchButton.Visibility=Visibility.Collapsed;
            scanActions.Children.Add(batchButton);
            scanActions.Children.Add(visibleScanButton);
            scanActions.Children.Add(automaticScanButton);
            automaticResultButton=ActionButton("View last results", "\uE9D9", ShowLastAutomaticResult);
            automaticResultButton.Visibility=Visibility.Collapsed;
            automaticResultButton.ToolTip="Reopen the latest scan-and-apply outcome and its exception list in this workspace session.";
            markControls.Children.Add(automaticResultButton);
            cancelScanButton = ActionButton("Stop scan", "\uE71A", () => {
                scanOperation.Cancel();
                scanStatus.Text="Stopping at the next safe boundary. Completed updates are kept.";
            });
            cancelScanButton.Visibility = Visibility.Collapsed;
            scanActions.Children.Add(cancelScanButton);
            scanStatus = Label("", 12, Muted);
            var statusStyle=new Style(typeof(TextBlock));
            var emptyStatus=new DataTrigger {Binding=new Binding("Text") {RelativeSource=new RelativeSource(RelativeSourceMode.Self)},Value=""};
            emptyStatus.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Collapsed));
            statusStyle.Triggers.Add(emptyStatus); scanStatus.Style=statusStyle;
            scanStatus.Margin = new Thickness(0, 4, 0, 0);
            scanBar.Children.Add(scanStatus);
            header.Children.Add(nav);
            // A shared 36-DIP control baseline. Columns own all inter-control
            // spacing; there are no overlapping button margins or WrapPanel breaks.
            // Search expands while filters and utilities stay at stable widths.
            var filterRow = new Grid {Height = ToolbarHeight,
                Margin = new Thickness(0, 0, 0, 12)};
            libraryFilterRow=filterRow;
            filterRow.ColumnDefinitions.Add(new ColumnDefinition {
                Width = new GridLength(1, GridUnitType.Star), MinWidth = 125});
            filterRow.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            filterRow.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            filterRow.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            header.Children.Add(filterRow);

            var searchHost = new Grid {Height = ToolbarHeight,
                Margin = new Thickness(0, 0, ToolbarGroupGap, 0)};
            search = new TextBox {Height = ToolbarHeight, FontSize = 13,
                Padding = new Thickness(34, 0, 36, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Panel, Foreground = Text, BorderBrush = Stroke,
                ToolTip = "Search games, platforms and catalog suggestions (Ctrl+F)"};
            System.Windows.Automation.AutomationProperties.SetName(search, "Search games");
            searchHost.Children.Add(search);
            var searchGlyph = Symbol("\uE721", Accent, 15);
            searchGlyph.Margin = new Thickness(11, 0, 0, 0);
            searchGlyph.HorizontalAlignment = HorizontalAlignment.Left;
            searchGlyph.IsHitTestVisible = false;
            searchHost.Children.Add(searchGlyph);
            searchPlaceholder = Label("Search games", 13, Muted);
            searchPlaceholder.Margin = new Thickness(34, 0, 32, 0);
            searchPlaceholder.IsHitTestVisible = false;
            searchHost.Children.Add(searchPlaceholder);
            searchClearButton = new Button {
                Content = new TextBlock {Text = "\uE8BB",
                    FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13,
                    Foreground = Muted, VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center},
                Width = 28, Height = 28, Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0), Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), ToolTip = "Clear search",
                Visibility = Visibility.Collapsed};
            System.Windows.Automation.AutomationProperties.SetName(searchClearButton, "Clear search");
            searchClearButton.Click += (sender, args) => {search.Clear(); search.Focus();};
            searchHost.Children.Add(searchClearButton);
            filterRow.Children.Add(searchHost);

            platformFilter = new ComboBox {Width = 145, Height = ToolbarHeight, FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Panel, Foreground = Text, BorderBrush = Stroke,
                Margin = new Thickness(0, 0, ToolbarGap, 0)};
            System.Windows.Automation.AutomationProperties.SetName(platformFilter, "Filter by platform");
            platformFilter.ToolTip = "Platforms and Playnite sources (Steam, Epic, emulators, etc.). " +
                "Source filters do not affect IGDB platform identity.";
            platformFilter.Items.Add("All platforms"); platformFilter.SelectedIndex = 0;
            Grid.SetColumn(platformFilter, 1); filterRow.Children.Add(platformFilter);
            Grid.SetColumn(scope, 2); filterRow.Children.Add(scope);
            var utilities = new StackPanel {Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center};
            var separator = new Border {Width = 1, Height = 24, Background = SoftStroke,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, ToolbarGroupGap, 0)};
            utilities.Children.Add(separator);
            toolbarResetButton = CompactToolbarButton("Reset", "\uE777", () => {
                search.Clear(); platformFilter.SelectedIndex = 0; scope.SelectedIndex = ImproveView;
                ApplyFilter();
            }, 104, "Clear search and reset platform and status filters");
            utilities.Children.Add(toolbarResetButton);
            Grid.SetColumn(utilities, 3); filterRow.Children.Add(utilities);
            UpdateToolbarActions();

            var columns = new Grid();
            workspaceColumns=columns;
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(61, GridUnitType.Star), MinWidth = 350});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(8)});
            columns.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(39, GridUnitType.Star), MinWidth = 260});
            var workspaceContent=new Grid();
            workspaceContent.Children.Add(columns);
            scanResultView=Frame(Panel,Stroke,new Thickness(12));
            scanResultView.Visibility=Visibility.Collapsed;
            workspaceContent.Children.Add(scanResultView);
            // Dock before the filling content so the action bar stays visible when the list scrolls.
            DockPanel.SetDock(taskCard, Dock.Bottom); root.Children.Add(taskCard);
            KeyboardNavigation.SetTabIndex(header,0);
            KeyboardNavigation.SetTabIndex(workspaceContent,1);
            KeyboardNavigation.SetTabIndex(taskCard,2);
            root.Children.Add(workspaceContent);

            var listPanel = Frame(Panel, Stroke, new Thickness(0));
            Grid.SetColumn(listPanel, 0); columns.Children.Add(listPanel);
            var listLayout = new DockPanel(); listPanel.Child = listLayout;
            var listHeading = new StackPanel {Orientation = Orientation.Horizontal,
                Margin = new Thickness(12, 9, 8, 4)};
            DockPanel.SetDock(listHeading, Dock.Top); listLayout.Children.Add(listHeading);
            var listCaption = Label("Games", 14, Text);
            listCaption.FontWeight = FontWeights.SemiBold;
            listHeading.Children.Add(listCaption);
            var summaryPanel = new StackPanel {Margin = new Thickness(12, 0, 10, 7)};
            DockPanel.SetDock(summaryPanel, Dock.Top); listLayout.Children.Add(summaryPanel);
            listSummary = Label("Loading games...", 12, Muted);
            summaryPanel.Children.Add(listSummary);
            // Selection and processing share the footer, not separate panels.
            markTraySummary = Label("0 selected", 13, Text);
            markTraySummary.Margin=new Thickness(0,0,12,0);
            markControls.Children.Insert(0,markTraySummary);
            clearHighlight=ActionButton("Clear selection","\uE711",()=>{
                if (table==null || BusyForNavigation() || ShowingScanResults) return;
                table.SelectedItems.Clear();
                table.Focus();
            });
            clearHighlight.ToolTip="Return to the overview. Your saved selection and filters stay in place.";
            clearHighlight.Visibility=Visibility.Collapsed;
            markControls.Children.Insert(1,clearHighlight);
            table = new DataGrid {
                AutoGenerateColumns = false, IsReadOnly = true,
                CanUserAddRows = false, CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                SelectionMode = DataGridSelectionMode.Extended,
                IsSynchronizedWithCurrentItem = false,
                SelectionUnit = DataGridSelectionUnit.FullRow,
                RowHeight = 39, ColumnHeaderHeight = 38,
                Background = Panel, AlternationCount = 2,
                Foreground = Text, BorderBrush = SoftStroke, BorderThickness = new Thickness(0),
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalGridLinesBrush = SoftStroke,
                EnableRowVirtualization = true, EnableColumnVirtualization = true,
                FontSize = 13
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(table, ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(table, ScrollBarVisibility.Auto);
            var headerStyle = new Style(typeof(DataGridColumnHeader));
            headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, PanelRaised));
            headerStyle.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
            headerStyle.Setters.Add(new Setter(Control.BorderBrushProperty, SoftStroke));
            headerStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
            headerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 5, 7, 5)));
            headerStyle.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            table.ColumnHeaderStyle = headerStyle;
            var cellStyle = new Style(typeof(DataGridCell));
            cellStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            cellStyle.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            cellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            cellStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            cellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 2, 12, 2)));
            // A Playnite theme can supply light selected-cell brushes. Keep the
            // cell transparent so the deliberate dark row selection is visible.
            var chosenCell = new Trigger {Property = DataGridCell.IsSelectedProperty, Value = true};
            chosenCell.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            chosenCell.Setters.Add(new Setter(Control.ForegroundProperty, Text));
            cellStyle.Triggers.Add(chosenCell);
            ShowKeyboardFocus(cellStyle);
            table.CellStyle = cellStyle;
            table.RowStyle = SelectableRows();
            markShownCheck=new CheckBox {IsThreeState=true,VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Center,ToolTip="Mark or unmark all eligible games in this view"};
            System.Windows.Automation.AutomationProperties.SetName(markShownCheck,"Mark or unmark visible eligible games");
            markShownCheck.Click+=(sender,args)=> {
                args.Handled=true;
                var visible=table.Items.Cast<object>().OfType<LibraryWorkspaceItem>().Where(x=>x.CanMark).ToList();
                MarkShown(visible.Any(x=>!x.Marked));
                UpdateSelectionSummary();
            };
            var checkedColumn = new DataGridTemplateColumn {Header = markShownCheck, Width = 56,
                IsReadOnly = true, CanUserSort = false};
            var checkedTemplate = new DataTemplate();
            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Marked") {
                Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged});
            check.SetBinding(UIElement.IsEnabledProperty, new Binding("CanMark"));
            check.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,
                new Binding("Title") {StringFormat = "Mark {0} for scan"});
            checkedTemplate.VisualTree = check;
            checkedColumn.CellTemplate = checkedTemplate;
            savedSelectionColumn = checkedColumn;
            savedSelectionColumn.Visibility = Visibility.Collapsed;
            table.Columns.Add(checkedColumn);
            AddColumn(table, "Game in Playnite", "Title", 250);
            table.Columns.Add(StatusColumn());
            AddColumn(table, "Platform", "Platform", 155);
            AddColumn(table, "IGDB suggestion", "Candidate", 190);
            // Prioritize full platform and game names. Every cell has 12-DIP
            // side padding; truncated values retain accessible full-text tooltips.
            table.Columns[1].Width = new DataGridLength(1.65, DataGridLengthUnitType.Star);
            table.Columns[2].Width = new DataGridLength(0.95, DataGridLengthUnitType.Star);
            table.Columns[3].Width = new DataGridLength(1.30, DataGridLengthUnitType.Star);
            table.Columns[4].Width = new DataGridLength(1.15, DataGridLengthUnitType.Star);
            // Keep the main columns readable when the inspector is wide. The
            // selected game's suggested match is also visible in the inspector.
            table.SizeChanged+=(sender,args)=>{
                if (!args.WidthChanged || table.Columns.Count<5) return;
                table.Columns[4].Visibility=args.NewSize.Width<600 ? Visibility.Collapsed : Visibility.Visible;
                table.Columns[3].Visibility=args.NewSize.Width<455 ? Visibility.Collapsed : Visibility.Visible;
            };
            table.SelectionChanged += (sender, args) => {if (!restoringSelection) UpdateScanControls();};
            table.PreviewKeyDown += (sender, args) => {
                if (args.Key == Key.M && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {MarkHighlighted(true); args.Handled = true;}
                else if (args.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control &&
                    reviewFocusedButton != null && reviewFocusedButton.IsEnabled)
                {ReviewFocusedGame(); args.Handled = true;}
            };
            table.MouseDoubleClick += (sender, args) => {
                // Only a game row can open a dialog. In particular, double-clicking
                // Mark must not start a review or trigger the old details modal.
                var visual = args.OriginalSource as DependencyObject;
                DataGridCell clickedCell = null;
                while (visual != null && visual != table && !(visual is DataGridRow))
                {
                    if (visual is CheckBox) return;
                    if (clickedCell == null) clickedCell = visual as DataGridCell;
                    visual = VisualTreeHelper.GetParent(visual);
                }
                var hitRow = visual as DataGridRow;
                if (hitRow == null || (clickedCell != null && clickedCell.Column == checkedColumn)) return;
                var current = hitRow.Item as LibraryWorkspaceItem;
                if (current == null) return;
                // DataGrid normally selects on the first click, but bind the
                // target explicitly to prevent a stale focused GameId being used.
                if (table.SelectedItem != current) table.SelectedItem = current;
                if (reviewFocusedButton != null && reviewFocusedButton.IsEnabled)
                    ReviewFocusedGame();
                else UpdateInspector();
                args.Handled = true;
            };
            table.PreviewMouseRightButtonDown += (sender,args) => {
                var visual=args.OriginalSource as DependencyObject;
                while(visual!=null && !(visual is DataGridRow))
                    visual=VisualTreeHelper.GetParent(visual);
                var target=visual as DataGridRow;
                if (target != null && !target.IsSelected) table.SelectedItem=target.Item;
            };
            var context = new ContextMenu();
            var scanSelectedMenu = new MenuItem {Header = "Scan selected games"};
            scanSelectedMenu.Click += (sender,args) => StartSelectedWorkflow(WorkspaceScanScope.SelectedGames);
            context.Items.Add(scanSelectedMenu);
            var savedMenu = new MenuItem {Header = "Saved selection (across filters)"};
            context.Items.Add(savedMenu);
            var markMenu = new MenuItem {Header = "Add selected games"};
            markMenu.Click += (sender, args) => MarkHighlighted(true);
            savedMenu.Items.Add(markMenu);
            var unmarkMenu = new MenuItem {Header = "Remove selected games"};
            unmarkMenu.Click += (sender, args) => MarkHighlighted(false);
            savedMenu.Items.Add(unmarkMenu);
            var clearSavedMenu = new MenuItem {Header = "Clear saved selection"};
            clearSavedMenu.Click += (sender,args) => ClearMarks();
            savedMenu.Items.Add(clearSavedMenu);
            var copyMenu = new MenuItem {Header = "Copy focused game title"};
            copyMenu.Click += (sender, args) => {
                var item = table.SelectedItem as LibraryWorkspaceItem;
                if (item != null) Clipboard.SetText(item.Title);
            };
            context.Items.Add(copyMenu);
            var copyIgdb = new MenuItem {Header="Copy saved IGDB candidate ID"};
            copyIgdb.Click += (sender,args) => {
                var item=table.SelectedItem as LibraryWorkspaceItem;
                long candidateId;
                if(item!=null && Int64.TryParse(item.CachedCatalogId,out candidateId) && candidateId>0)
                    Clipboard.SetText(item.CachedCatalogId);
            };
            context.Items.Add(copyIgdb);
            context.Items.Add(new Separator());
            var reviewOne = new MenuItem {Header="Review this game only..."};
            reviewOne.Click += (sender,args) => ReviewFocusedGame();
            context.Items.Add(reviewOne);
            var chooseIdentity = new MenuItem {Header="Find / correct IGDB identity..."};
            chooseIdentity.Click += (sender,args) => ShowIdentitySearch();
            context.Items.Add(chooseIdentity);
            var editProposal = new MenuItem {Header="Customize metadata..."};
            editProposal.Click += (sender,args) => EditFocusedDraft();
            context.Items.Add(editProposal);
            var ignoreMenu = new MenuItem {Header="Ignore / restore focused game..."};
            ignoreMenu.Click += (sender,args) => ToggleFocusedIgnore();
            context.Items.Add(ignoreMenu);
            var ignoreSelected = new MenuItem {Header="Ignore selected games..."};
            ignoreSelected.Click+=(sender,args)=>SetHighlightedIgnored(true);
            context.Items.Add(ignoreSelected);
            var restoreSelected = new MenuItem {Header="Restore selected ignored games..."};
            restoreSelected.Click+=(sender,args)=>SetHighlightedIgnored(false);
            context.Items.Add(restoreSelected);
            context.Opened += (sender,args) => {
                var item = table.SelectedItem as LibraryWorkspaceItem;
                bool idle=!scanning && !checkingLiveFields && !checkingBatchFields && !nativeApplying;
                var selectedRows=Highlighted();
                scanSelectedMenu.IsEnabled=automaticScanButton.IsEnabled;
                scanSelectedMenu.Header=ScanActionLabel(WorkspaceScanScope.SelectedGames,ScanCount(WorkspaceScanScope.SelectedGames));
                clearSavedMenu.IsEnabled=idle && markedIds.Count>0;
                markMenu.IsEnabled=idle && selectedRows.Any(x=>x.CanMark && !x.Marked);
                unmarkMenu.IsEnabled=idle && selectedRows.Any(x=>x.CanMark && x.Marked);
                ignoreSelected.Visibility=selectedRows.Count>1 ? Visibility.Visible : Visibility.Collapsed;
                restoreSelected.Visibility=ignoreSelected.Visibility;
                ignoreSelected.IsEnabled=idle && selectedRows.Count>1 && selectedRows.All(x=>
                    x.Group!=WorkspaceTaskGroup.Ignored && x.Group!=WorkspaceTaskGroup.Updated && x.Group!=WorkspaceTaskGroup.NeedsRecovery);
                restoreSelected.IsEnabled=idle && selectedRows.Count>1 && selectedRows.All(x=>x.Group==WorkspaceTaskGroup.Ignored);
                ignoreMenu.Visibility=selectedRows.Count>1 ? Visibility.Collapsed : Visibility.Visible;
                copyMenu.IsEnabled=item!=null;
                long id;
                copyIgdb.IsEnabled=item!=null && Int64.TryParse(item.CachedCatalogId,out id) && id>0;
                reviewOne.IsEnabled=idle && reviewFocusedButton!=null &&
                    reviewFocusedButton.IsEnabled;
                reviewOne.Header=NeedsManualIdentity(item) ?
                    "Find IGDB match..." : "Review this game only...";
                chooseIdentity.IsEnabled=idle && identitySearchButton!=null && identitySearchButton.IsEnabled;
                chooseIdentity.Visibility=NeedsManualIdentity(item) ? Visibility.Collapsed : Visibility.Visible;
                editProposal.IsEnabled=idle && editDraftButton!=null && editDraftButton.IsEnabled;
                ignoreMenu.IsEnabled=idle && ignoreRestoreButton!=null && ignoreRestoreButton.IsEnabled;
                ignoreMenu.Header=item!=null && item.Group==WorkspaceTaskGroup.Ignored ?
                    "Restore focused game..." : "Ignore focused game...";
            };
            table.ContextMenu = context;
            listLayout.Children.Add(table);

            var splitter = new GridSplitter {Width = 8, Background = Background,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ResizeDirection = GridResizeDirection.Columns,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                ShowsPreview = true};
            Grid.SetColumn(splitter, 1); columns.Children.Add(splitter);
            var inspector = Frame(Panel, Stroke, new Thickness(0));
            Grid.SetColumn(inspector, 2); columns.Children.Add(inspector);
            var inspectorPages=new Grid();
            inspector.Child=inspectorPages;
            var inspectorLayout = new DockPanel();
            gameInspector=inspectorLayout;
            inspectorPages.Children.Add(inspectorLayout);
            overview=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            inspectorPages.Children.Add(overview);
            var inspectorHeading = new Grid {Margin = new Thickness(13, 8, 10, 7)};
            inspectorHeading.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(1, GridUnitType.Star)});
            inspectorHeading.ColumnDefinitions.Add(new ColumnDefinition {Width = GridLength.Auto});
            DockPanel.SetDock(inspectorHeading, Dock.Top); inspectorLayout.Children.Add(inspectorHeading);
            var inspectorCaption = Label("GAME DETAILS", 12, Muted);
            inspectorCaption.FontWeight = FontWeights.SemiBold;
            inspectorHeading.Children.Add(inspectorCaption);
            var paging = new WrapPanel {HorizontalAlignment = HorizontalAlignment.Right};
            previousGameButton = ActionButton("Previous", "\uE76B", () => MoveFocused(-1));
            nextGameButton = ActionButton("Next", "\uE76C", () => MoveFocused(1));
            previousGameButton.Height = 32; nextGameButton.Height = 32;
            previousGameButton.MinHeight = 32; nextGameButton.MinHeight = 32;
            paging.Children.Add(previousGameButton); paging.Children.Add(nextGameButton);
            Grid.SetColumn(paging, 1); inspectorHeading.Children.Add(paging);
            var scroll = new ScrollViewer {VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled};
            inspectorLayout.Children.Add(scroll);
            var detail = new StackPanel {Margin = new Thickness(13, 2, 13, 13)};
            scroll.Content = detail;
            var titleGrid = new Grid {Margin = new Thickness(0, 0, 0, 5)};
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(66)});
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition {Width = new GridLength(1, GridUnitType.Star)});
            var titleArt = Frame(PanelRaised, SoftStroke, new Thickness(3));
            titleArt.Width = 60; titleArt.Height = 79;
            var titleArtwork = new Grid();
            headlineArtFallback = Label("No cover", 10, Muted);
            headlineArtFallback.HorizontalAlignment = HorizontalAlignment.Center;
            headlineArtFallback.TextAlignment = TextAlignment.Center;
            titleArtwork.Children.Add(headlineArtFallback);
            headlineCover = new Image {Stretch = Stretch.Uniform};
            titleArtwork.Children.Add(headlineCover);
            titleArt.Child = titleArtwork;
            titleGrid.Children.Add(titleArt);
            var titleLine = new StackPanel {Margin = new Thickness(9, 0, 0, 0)};
            Grid.SetColumn(titleLine, 1);
            titleGrid.Children.Add(titleLine);
            detailTitle = Label("Choose a game", 20, Text);
            detailTitle.FontWeight = FontWeights.SemiBold;
            titleLine.Children.Add(detailTitle);
            detailPlatform = Label("", 12, Muted);
            titleLine.Children.Add(detailPlatform);
            detailStatus = Label("", 12, Accent);
            detailStatus.FontWeight = FontWeights.SemiBold;
            detailStatus.Margin = new Thickness(0, 4, 0, 7);
            titleLine.Children.Add(detailStatus);
            detailMatch = Label("", 12, Muted);
            detailMatch.Margin = new Thickness(0, 0, 0, 7);
            titleLine.Children.Add(detailMatch);
            detail.Children.Add(titleGrid);
            detailVerification = Label("", 11, Warning);
            detailVerification.Margin = new Thickness(0, 0, 0, 7);
            detailVerification.Visibility = Visibility.Collapsed;
            detail.Children.Add(detailVerification);

            // Primary task card. The same review, field-check and draft handlers
            // are reused; this layout does not create a second import path.
            var nextCard = Frame(PanelRaised, Stroke, new Thickness(12, 10, 12, 9));
            nextCard.Margin = new Thickness(0, 0, 0, 11);
            var nextBody = new StackPanel();
            var nextCaption = Label("Metadata", 14, Text);
            nextCaption.FontWeight = FontWeights.SemiBold;
            nextCaption.Margin = new Thickness(0, 0, 0, 8);
            nextBody.Children.Add(nextCaption);
            reviewFocusedButton = ActionButton("Review this game...", "\uE8A7", ReviewFocusedGame);
            reviewFocusedButton.Margin = new Thickness(0, 0, 0, 8);
            reviewFocusedButton.ToolTip = "Review only this game, or find its IGDB match first if none was saved. " +
                "No metadata changes without live checks and final approval.";
            ToolTipService.SetShowOnDisabled(reviewFocusedButton, true);
            System.Windows.Automation.AutomationProperties.SetName(reviewFocusedButton, "Review focused game");
            nextBody.Children.Add(reviewFocusedButton);
            detailHelp = Label("", 12, Muted);
            detailHelp.Margin = new Thickness(0, 0, 0, 8);
            nextBody.Children.Add(detailHelp);
            detailFieldSummary = Label("No game selected", 12, Muted);
            detailFieldSummary.Margin = new Thickness(0, 0, 0, 8);
            nextBody.Children.Add(detailFieldSummary);
            cancelFieldCheckButton = ActionButton("Cancel field check", "\uE711",
                () => reviewState.FocusedFields.Cancel());
            cancelFieldCheckButton.Visibility = Visibility.Collapsed;
            cancelFieldCheckButton.Margin = new Thickness(0, 0, 0, 7);
            cancelFieldCheckButton.ToolTip = "Stop the current read-only metadata check.";
            var customFields=new StackPanel {Margin=new Thickness(9,6,5,4)};

            liveFieldStatus = Label("Customize metadata to check available values.", 11, Muted);
            liveFieldStatus.Margin = new Thickness(0, 0, 0, 8);

            editDraftButton = ActionButton("Customize metadata", "\uE70F", EditFocusedDraft);
            editDraftButton.Margin = new Thickness(0, 0, 0, 7);
            editDraftButton.ToolTip = "Checks exact IGDB fields automatically. Select which IGDB fields to include, " +
                "or type a custom display title or description. Other field values are not inline-editable. " +
                "The draft is session-only; import still needs verification and approval.";
            ToolTipService.SetShowOnDisabled(editDraftButton, true);
            nextBody.Children.Add(editDraftButton);
            nextBody.Children.Add(cancelFieldCheckButton);
            customFields.Children.Add(liveFieldStatus);
            draftStatus = Label("No draft saved.", 11, Muted);
            draftStatus.Margin = new Thickness(0, 0, 0, 4);
            nextBody.Children.Add(draftStatus);
            nextBody.Children.Add(new Expander {Header="Field comparison",IsExpanded=false,
                Foreground=Text,Background=Panel,Content=customFields});
            nextCard.Child = nextBody;
            detail.Children.Add(nextCard);

            // Less-frequent identity/game management is still discoverable but
            // no longer competes with the primary review and field-check actions.
            var manageBody = new StackPanel {Margin = new Thickness(9, 7, 5, 4)};
            var identityActions = new WrapPanel {Margin = new Thickness(0, 0, 0, 8)};
            identitySearchButton = ActionButton("Find or change match", "\uE721", ShowIdentitySearch);
            identitySearchButton.ToolTip = "Search IGDB or enter an exact ID; choosing an identity does not confirm or import it";
            identityActions.Children.Add(identitySearchButton);
            identityConfirmButton = ActionButton("Confirm saved identity", "\uE8FB", StartConfirmIdentity);
            identityConfirmButton.ToolTip = "Explicitly remember this game's exact IGDB ID and title after live verification; never import approval";
            identityActions.Children.Add(identityConfirmButton);
            identityForgetButton = ActionButton("Forget confirmation", "\uE711", ForgetFocusedIdentity);
            identityForgetButton.ToolTip = "Revoke an identity decision; Playnite metadata and history are unchanged";
            identityActions.Children.Add(identityForgetButton);
            manageBody.Children.Add(identityActions);
            ignoreRestoreButton = ActionButton("Ignore this game", "\uE711", ToggleFocusedIgnore);
            ignoreRestoreButton.ToolTip = "Exclude or restore this game from Smart Metadata Matcher review. " +
                "Saved IGDB matches and Playnite metadata stay unchanged.";
            ignoreRestoreButton.Margin = new Thickness(0, 0, 0, 9);
            manageBody.Children.Add(ignoreRestoreButton);
            var evidencePanel = new StackPanel {Margin = new Thickness(2, 0, 0, 7)};
            detailEvidence = Label("This game has no saved IGDB result.", 11, Muted);
            evidencePanel.Children.Add(detailEvidence);
            manageBody.Children.Add(new Expander {Header = "About this saved match",
                IsExpanded = false, Foreground = Muted, Background = Panel,
                Margin = new Thickness(0, 0, 0, 7), Content = evidencePanel});
            detail.Children.Add(new Expander {Header = "Game actions",
                IsExpanded = false, Foreground = Text, Background = Panel,
                Margin = new Thickness(0, 0, 0, 10), Content = manageBody});
            var proposedTitle = Label("Metadata preview · read-only", 13, Text);
            proposedTitle.FontWeight = FontWeights.SemiBold;
            proposedTitle.Margin = new Thickness(0, 0, 0, 6);
            customFields.Children.Add(proposedTitle);
            fieldComparison = new DataGrid {
                AutoGenerateColumns = false, IsReadOnly = true,
                CanUserAddRows = false, CanUserDeleteRows = false,
                SelectionMode = DataGridSelectionMode.Single,
                IsTabStop = false, Focusable = false,
                Background = Panel, Foreground = Text, RowBackground = Panel,
                AlternatingRowBackground = AlternateRow, AlternationCount = 2,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalGridLinesBrush = SoftStroke,
                ColumnHeaderHeight = 30, RowHeight = 34,
                BorderBrush = SoftStroke, BorderThickness = new Thickness(1),
                MaxHeight = 240
            };
            // The comparison is information, not a multi-select field editor.
            // Suppress row clicks only; do not block scrollbars, mouse wheel,
            // tooltips or navigation/marking in the main library grid.
            ConfigureReadOnlyReviewGrid(fieldComparison,true);
            System.Windows.Automation.AutomationProperties.SetName(fieldComparison,"Game field comparison");
            AddColumn(fieldComparison, "Field", "Field", 105);
            AddColumn(fieldComparison, "In Playnite", "Current", 118);
            AddColumn(fieldComparison, "Possible action", "Proposed", 250);
            fieldComparison.Columns[0].Width = new DataGridLength(1.1, DataGridLengthUnitType.Star);
            fieldComparison.Columns[1].Width = new DataGridLength(1.0, DataGridLengthUnitType.Star);
            fieldComparison.Columns[2].Width = new DataGridLength(2.1, DataGridLengthUnitType.Star);
            customFields.Children.Add(fieldComparison);
            // Artwork is secondary to identity and field diffs, but is still
            // discoverable and never fetched from IGDB on row selection.
            var galleryCard = Frame(PanelRaised, SoftStroke, new Thickness(10));
            var galleryBody = new StackPanel();
            galleryBody.Children.Add(Label("EXISTING PLAYNITE ARTWORK", 12, Muted));
            var gallery = new WrapPanel {Margin = new Thickness(0, 8, 0, 7)};
            existingCover = new Image(); existingIcon = new Image(); existingBackground = new Image();
            gallery.Children.Add(ArtworkTile(existingCover, "Current cover", 85, 113));
            gallery.Children.Add(ArtworkTile(existingIcon, "Icon", 64, 72));
            gallery.Children.Add(ArtworkTile(existingBackground, "Background", 100, 68));
            galleryBody.Children.Add(gallery);
            artworkNote = Label("Playnite images are local. Suggested images are not loaded automatically.", 11, Muted);
            galleryBody.Children.Add(artworkNote);
            galleryBody.Children.Add(Label("SUGGESTED IGDB ARTWORK · UNVERIFIED", 11, Muted));
            var suggestedGallery = new WrapPanel {Margin = new Thickness(0, 7, 0, 7)};
            suggestedCover = new Image(); suggestedScreenshot = new Image();
            suggestedCover.ImageFailed += (sender, args) => {
                if (artworkNote != null) artworkNote.Text = "Suggested cover could not load; nothing was changed.";};
            suggestedScreenshot.ImageFailed += (sender, args) => {
                if (artworkNote != null) artworkNote.Text = "Suggested screenshot could not load; nothing was changed.";};
            suggestedGallery.Children.Add(ArtworkTile(suggestedCover, "Suggested cover", 92, 114));
            suggestedGallery.Children.Add(ArtworkTile(suggestedScreenshot, "Screenshot", 132, 78));
            galleryBody.Children.Add(suggestedGallery);
            suggestedArtButton = ActionButton("Preview suggested artwork (online)", "\uE91B", LoadSuggestedArtwork);
            suggestedArtButton.IsEnabled = false;
            suggestedArtButton.ToolTip = "Only loads images from images.igdb.com on your explicit request";
            galleryBody.Children.Add(suggestedArtButton);
            galleryCard.Child = galleryBody;
            artworkExpander = new Expander {Header = "Artwork · current and suggested",
                IsExpanded = false, Foreground = Text, Background = Panel,
                Margin = new Thickness(0, 2, 0, 10), Content = galleryCard};
            artworkExpander.Expanded += (sender, args) => UpdateInspector();
            detail.Children.Add(artworkExpander);
            scope.SelectionChanged += (sender, args) => {
                ShowLibraryView(); ApplyFilter(); UpdateToolbarActions(); UpdateNavigation();};
            reviewBeforeApplying.Checked += (sender,args)=>UpdateScanControls();
            reviewBeforeApplying.Unchecked += (sender,args)=>UpdateScanControls();
            search.TextChanged += (sender, args) => {ApplyFilter(); UpdateToolbarActions();};
            platformFilter.SelectionChanged += (sender, args) => {ApplyFilter(); UpdateToolbarActions();};
            window.PreviewKeyDown += (sender, args) => {
                if (args.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    var target = ShowingWorkspaceReview && reviewView != ReviewView.Selected && !reviewDetailOpen
                        ? reviewSearch : !ShowingScanResults ? search : null;
                    if (target != null && target.IsEnabled)
                    {
                        target.Focus();
                        target.SelectAll();
                        args.Handled = true;
                    }
                }
                else if (args.Key == Key.Escape && search.IsKeyboardFocusWithin && search.Text.Length > 0)
                {search.Clear(); args.Handled = true;}
                else if (args.Key == Key.Escape && ShowingWorkspaceReview && !reviewDetailOpen &&
                    reviewSearch != null && reviewSearch.IsKeyboardFocusWithin && reviewSearch.Text.Length > 0)
                {reviewSearch.Clear(); args.Handled = true;}
                else if (args.Key == Key.F5 && !ShowingScanResults && !BusyForNavigation())
                {SafeReload(); args.Handled = true;}
            };
            window.Content = root;
            scope.SelectedIndex = ImproveView;
            SafeReload();
            if (initialSelection != null) SelectFromPlaynite(initialSelection);
            UpdateScanControls();
            window.ShowDialog();
        }
        private void SelectFromPlaynite(HashSet<Guid> ids)
        {
            scope.SelectedIndex = AllGamesView;
            restoringSelection = true;
            try
            {
                table.SelectedItems.Clear();
                foreach (var row in table.Items.OfType<LibraryWorkspaceItem>().Where(x => ids.Contains(x.GameId)))
                    table.SelectedItems.Add(row);
            }
            finally { restoringSelection = false; }
            if (table.SelectedItem != null) table.ScrollIntoView(table.SelectedItem);
            scanStatus.Text = table.SelectedItems.Count==ids.Count ? "" :
                table.SelectedItems.Count + " of " + ids.Count + " Playnite selections shown.";
        }

        private void SafeReload()
        {
            if (scanning || checkingLiveFields) return;
            reviewState.LiveFields = null; // Revalidate data and identity on every library reload.
            try {ReadLocalLibrary();}
            catch (Exception ex)
            {
                // Fail visibly rather than turning an unreadable cache/history
                // into an inaccurate claim that everything needs rescanning.
                items.Clear();
                knownGames.Clear();
                markedIds.Clear();
                table.ItemsSource = null;
                noticeFrame.Visibility = Visibility.Visible;
                noticeAction.Visibility = Visibility.Collapsed;
                overviewCurrent=false;
                notice.Text = "Read-only data check failed: " + ex.Message +
                    " Open History for Recovery status. No data was changed.";
                notice.Foreground = Warning;
                noticeFrame.BorderBrush = Warning;
                UpdateLibraryViewCounts(null);
                metricChoices.Text = "—";
                metricImprove.Text = "—";
                UpdateScanControls();
                UpdateInspector();
            }
        }
    }

    internal sealed class WorkspaceFieldPreviewRow
    {
        public string Field {get; set;}
        public string Current {get; set;}
        public string Proposed {get; set;}
    }
    internal sealed class LibraryWorkspaceItem : INotifyPropertyChanged
    {
        internal Guid GameId;
        internal WorkspaceTaskGroup Group;
        internal bool FromSaved;
        internal bool IdentityConfirmed;
        internal string StaleChoiceKey;
        internal bool CanReplanChoice;
        internal string IdentityConflict;
        internal int MissingMask;
        internal string SuggestedCoverId, SuggestedScreenshotId, CachedFieldHints;
        internal string CachedCatalogId, CachedCatalogName, CachedMatchStatus,
            CachedEvidence, CachedScore, CachedScannedUtc;
        internal Action<LibraryWorkspaceItem> MarkedChanged;
        private bool isMarked;
        public event PropertyChangedEventHandler PropertyChanged;
        // No-additions rows can still be manually reviewed; never queue them automatically.
        internal bool CanAutoScan {get {return CanMark && Group != WorkspaceTaskGroup.NoNewInformation &&
            Group != WorkspaceTaskGroup.NotFound;}}
        public bool CanMark {get {return (Group == WorkspaceTaskGroup.NoNewInformation && MissingMask != 0) ||
            Group == WorkspaceTaskGroup.Suggestions ||
            Group == WorkspaceTaskGroup.NeedsChoice || Group == WorkspaceTaskGroup.CheckNeeded ||
            Group == WorkspaceTaskGroup.NotFound || Group == WorkspaceTaskGroup.CouldNotCheck;}}
        public bool Marked
        {
            get {return isMarked;}
            set
            {
                bool requested = value && CanMark;
                if (isMarked == requested) return;
                isMarked = requested;
                if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Marked"));
                if (MarkedChanged != null) MarkedChanged(this);
            }
        }
        internal string Detail;
        public string Title {get; set;}
        public string Platform {get; set;}
        public string Source {get; set;}
        public string Candidate {get; set;}
        public string Status {get; set;}
        public string NextAction {get; set;}
        public string Missing {get; set;}
        private WorkspaceTaskGroup DisplayGroup {get {return Group==WorkspaceTaskGroup.NoNewInformation && MissingMask==0 ? WorkspaceTaskGroup.Updated : Group;}}
        public string StatusGlyph {get {return LibraryWorkspacePreview.StatusGlyphFor(DisplayGroup);}}
        public Brush StatusBrush {get {return LibraryWorkspacePreview.StatusBrushFor(DisplayGroup);}}
    }
}
