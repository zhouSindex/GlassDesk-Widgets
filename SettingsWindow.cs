using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public class SettingsWindow : Window
    {
        private GlassDeskHost _host;
        private int _activeTab = 0;
        private string _selectedDockId = null;
        private string _themeTargetKey = "global"; // "global", "filebox", or "dock:<id>"

        private Border[] _navButtons;
        private TextBlock[] _navLabels;
        private System.Windows.Shapes.Path[] _navIcons;
        private TextBlock _brandTitleText;
        private StackPanel _contentHost;
        private ScrollViewer _contentScroll;
        private TextBlock _headerTitle;
        private TextBlock _liveBadgeText;

        // Pinned live mini-conveyor preview strip
        private Border _previewStripBorder;
        private TextBlock _previewCaptionText;
        private TextBlock _previewMetaText;
        private Border _previewDockBorder;
        private System.Windows.Controls.Image _previewLaceImg;
        private StackPanel _previewIconsRow;
        private System.Windows.Controls.Image _previewFestL;
        private System.Windows.Controls.Image _previewFestR;

        private const string IconPalette  = "M 12,2 A 10,10 0 1 0 12,22 A 2.2,2.2 0 0 0 14.2,19.8 C 14.2,19.2 14,18.7 13.7,18.3 A 2.1,2.1 0 0 1 15.3,14.8 L 17.6,14.8 A 4.4,4.4 0 0 0 22,10.4 C 22,5.6 17.5,2 12,2 Z";
        private const string IconDock     = "M 3,6 L 21,6 A 2,2 0 0 1 23,8 L 23,16 A 2,2 0 0 1 21,18 L 3,18 A 2,2 0 0 1 1,16 L 1,8 A 2,2 0 0 1 3,6 Z M 7,12 L 7.01,12 M 12,12 L 12.01,12 M 17,12 L 17.01,12";
        private const string IconFolder   = "M 3,6 A 2,2 0 0 1 5,4 L 9.5,4 L 11.5,6.5 L 19,6.5 A 2,2 0 0 1 21,8.5 L 21,18 A 2,2 0 0 1 19,20 L 5,20 A 2,2 0 0 1 3,18 Z";
        private const string IconSparkle  = "M 12,2 L 14.4,9.6 L 22,12 L 14.4,14.4 L 12,22 L 9.6,14.4 L 2,12 L 9.6,9.6 Z";
        private const string IconGear     = "M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 1 0 12,15 Z M 19.4,15 A 1.65,1.65 0 0 0 19.73,16.82 L 19.79,16.88 A 2,2 0 1 1 16.96,19.71 L 16.9,19.65 A 1.65,1.65 0 0 0 15.08,19.32 A 1.65,1.65 0 0 0 14,20.85 L 14,21 A 2,2 0 1 1 10,21 L 10,20.91 A 1.65,1.65 0 0 0 8.92,19.38 A 1.65,1.65 0 0 0 7.1,19.71 L 7.04,19.77 A 2,2 0 1 1 4.21,16.94 L 4.27,16.88 A 1.65,1.65 0 0 0 4.6,15.06 A 1.65,1.65 0 0 0 3.07,14 L 3,14 A 2,2 0 1 1 3,10 L 3.09,10 A 1.65,1.65 0 0 0 4.62,8.92 A 1.65,1.65 0 0 0 4.29,7.1 L 4.23,7.04 A 2,2 0 1 1 7.06,4.21 L 7.12,4.27 A 1.65,1.65 0 0 0 8.94,4.6 L 9,4.6 A 1.65,1.65 0 0 0 10,3.09 L 10,3 A 2,2 0 1 1 14,3 L 14,3.09 A 1.65,1.65 0 0 0 15,4.6 A 1.65,1.65 0 0 0 16.82,4.27 L 16.88,4.21 A 2,2 0 1 1 19.71,7.04 L 19.65,7.1 A 1.65,1.65 0 0 0 19.32,8.92 L 19.32,9 A 1.65,1.65 0 0 0 20.85,10 L 21,10 A 2,2 0 1 1 21,14 L 20.91,14 A 1.65,1.65 0 0 0 19.4,15 Z";
        private const string IconPlus     = "M 12,5 L 12,19 M 5,12 L 19,12";
        private const string IconEdit     = "M 16.5,3.5 L 20.5,7.5 L 8,20 L 3,21 L 4,16 Z";
        private const string IconTrash    = "M 4,7 L 20,7 M 10,11 L 10,17 M 14,11 L 14,17 M 6,7 L 7,20 L 17,20 L 18,7 M 9,7 L 9,4 L 15,4 L 15,7";
        private const string IconRefresh  = "M 20,12 A 8,8 0 1 1 17.6,6.3 L 20,8.5 M 20,4 L 20,8.5 L 15.5,8.5";
        private const string IconReset    = "M 4,12 A 8,8 0 1 0 6.4,6.3 L 4,8.5 M 4,4 L 4,8.5 L 8.5,8.5";
        private const string IconList     = "M 8,6 L 20,6 M 8,12 L 20,12 M 8,18 L 20,18 M 4,6 L 4.01,6 M 4,12 L 4.01,12 M 4,18 L 4.01,18";
        private const string IconDownload = "M 12,3 L 12,15 M 7,10 L 12,15 L 17,10 M 4,19 L 20,19";
        private const string IconPin      = "M 12,21 L 12,13 M 7,4 L 17,4 L 15,10 L 18,13 L 6,13 L 9,10 Z";
        private const string IconTarget   = "M 12,21 A 9,9 0 1 0 12,3 A 9,9 0 1 0 12,21 Z M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 1 0 12,15 Z";
        private const string IconPlay     = "M 7,5 L 19,12 L 7,19 Z";
        private const string IconDrop     = "M 12,2.5 C 12,2.5 5.5,10 5.5,14.5 A 6.5,6.5 0 0 0 18.5,14.5 C 18.5,10 12,2.5 12,2.5 Z";

        private static readonly SolidColorBrush AccentHoverBrush = CreateFrozenBrush(255, 110, 72, 196);
        private static readonly SolidColorBrush SecondaryHoverBrush = CreateFrozenBrush(255, 236, 231, 247);

        private DispatcherTimer _tbDebounceTimer;
        private ThemeSettings _pendingTbTheme;
        private DispatcherTimer _sliderFrameTimer;
        private DispatcherTimer _sliderSettleTimer;
        private Action _pendingSliderDraft;
        private Action _pendingSliderCommit;
        private TextBlock _updMetaText;
        private TextBlock _updStatusText;
        private Button _updCheckBtn;

        private static readonly SolidColorBrush BgWindow = CreateFrozenBrush(255, 246, 244, 251);
        private static readonly SolidColorBrush BgSidebar = CreateFrozenBrush(255, 239, 235, 248);
        private static readonly SolidColorBrush BgCard = CreateFrozenBrush(255, 255, 255, 255);
        private static readonly SolidColorBrush BorderSubtle = CreateFrozenBrush(255, 228, 222, 240);
        private static readonly SolidColorBrush AccentBrush = CreateFrozenBrush(255, 126, 86, 212);
        private static readonly SolidColorBrush AccentSoftBg = CreateFrozenBrush(255, 237, 230, 255);
        private static readonly SolidColorBrush TextPrimary = CreateFrozenBrush(255, 36, 26, 60);
        private static readonly SolidColorBrush TextSecondary = CreateFrozenBrush(255, 112, 102, 136);
        private static readonly SolidColorBrush ToggleOffBg = CreateFrozenBrush(255, 204, 198, 218);
        private static readonly SolidColorBrush NavHoverBg = CreateFrozenBrush(115, 255, 255, 255);
        private static readonly SolidColorBrush LiveChipBg = CreateFrozenBrush(255, 231, 245, 236);
        private static readonly SolidColorBrush LiveChipBorder = CreateFrozenBrush(255, 186, 228, 202);
        private static readonly SolidColorBrush LiveChipText = CreateFrozenBrush(255, 32, 114, 68);
        private static readonly SolidColorBrush SwatchBorder = CreateFrozenBrush(120, 0, 0, 0);
        private static readonly System.Windows.Media.FontFamily UiFont = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        private static readonly System.Windows.Media.FontFamily MonoFont = new System.Windows.Media.FontFamily("Consolas");

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public SettingsWindow(GlassDeskHost host, int initialTab, string initialDockId)
        {
            _host = host;
            _activeTab = Math.Max(0, Math.Min(4, initialTab));
            _selectedDockId = initialDockId;
            EnsureValidSelectedDock();

            Title = L.T("settings_title");
            Width = 800;
            Height = 650;
            MinWidth = 730;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgWindow;
            Topmost = true;
            ShowInTaskbar = true;

            _tbDebounceTimer = new DispatcherTimer(DispatcherPriority.Background);
            _tbDebounceTimer.Interval = TimeSpan.FromMilliseconds(320);
            _tbDebounceTimer.Tick += delegate
            {
                _tbDebounceTimer.Stop();
                ThemeSettings pending = _pendingTbTheme;
                _pendingTbTheme = null;
                if (pending != null)
                {
                    ThemeEngine.SyncTaskbarThemeAsync(pending, false);
                }
            };

            // Coalesce high-frequency 125-1000Hz mouse slider events into smooth frame-paced draft updates
            _sliderFrameTimer = new DispatcherTimer(DispatcherPriority.Render);
            _sliderFrameTimer.Interval = TimeSpan.FromMilliseconds(16);
            _sliderFrameTimer.Tick += delegate
            {
                _sliderFrameTimer.Stop();
                Action draft = _pendingSliderDraft;
                _pendingSliderDraft = null;
                if (draft != null) draft();
            };

            // Run final full-resolution crisp pass once the user pauses dragging a slider
            _sliderSettleTimer = new DispatcherTimer(DispatcherPriority.Background);
            _sliderSettleTimer.Interval = TimeSpan.FromMilliseconds(170);
            _sliderSettleTimer.Tick += delegate
            {
                _sliderSettleTimer.Stop();
                FlushPendingSliderCommit();
            };

            if (_host.Updater != null)
            {
                _host.Updater.StatusChanged += OnUpdaterStatusChanged;
            }
            Closing += delegate
            {
                if (_sliderFrameTimer != null) _sliderFrameTimer.Stop();
                if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
                FlushPendingSliderCommit();
                if (_host.Updater != null)
                {
                    _host.Updater.StatusChanged -= OnUpdaterStatusChanged;
                }
                AppDataStore.FlushSave();
            };

            BuildShellUI();
            SelectTab(_activeTab);
        }

        private void ScheduleSliderUpdate(Action draftAction, Action commitAction)
        {
            _pendingSliderDraft = draftAction;
            _pendingSliderCommit = commitAction;
            if (!_sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Start();
            }
            _sliderSettleTimer.Stop();
            _sliderSettleTimer.Start();
        }

        private void FlushPendingSliderCommit()
        {
            if (_sliderFrameTimer != null && _sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Stop();
            }
            _pendingSliderDraft = null;
            Action commit = _pendingSliderCommit;
            _pendingSliderCommit = null;
            if (commit != null)
            {
                try { commit(); } catch { }
            }
        }

        private void OnUpdaterStatusChanged()
        {
            RefreshUpdaterControls();
        }

        private void RefreshUpdaterControls()
        {
            if (_updMetaText == null && _updStatusText == null && _updCheckBtn == null) return;
            UpdateSettings u = (_host.Config != null) ? _host.Config.Update : null;
            string lastStr = AutoUpdater.FormatLastCheckLocal(u != null ? u.LastCheckUtc : "");
            if (_updMetaText != null)
            {
                _updMetaText.Text = L.F("upd_meta_line", AppInfo.Version, lastStr);
            }
            bool busy = (_host.Updater != null && _host.Updater.IsChecking);
            if (_updStatusText != null)
            {
                string st = (_host.Updater != null) ? _host.Updater.StatusText : "";
                _updStatusText.Text = st;
                _updStatusText.Visibility = string.IsNullOrEmpty(st) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_updCheckBtn != null)
            {
                _updCheckBtn.IsEnabled = !busy;
                _updCheckBtn.Opacity = busy ? 0.65 : 1.0;
                SetActionButtonLabel(_updCheckBtn, busy ? L.T("upd_btn_checking") : L.T("upd_btn_check"));
            }
        }

        public void SelectDockById(string dockId)
        {
            _selectedDockId = dockId;
            EnsureValidSelectedDock();
        }

        private void EnsureValidSelectedDock()
        {
            ConveyorWindow found = _host.FindDockById(_selectedDockId);
            if (found != null) _selectedDockId = found.DockCfg.Id;
        }

        private ConveyorWindow GetSelectedDockWin()
        {
            EnsureValidSelectedDock();
            return _host.FindDockById(_selectedDockId);
        }

        public void SelectTab(int idx)
        {
            _activeTab = Math.Max(0, Math.Min(4, idx));
            UpdateNavVisuals();
            RebuildActivePage();
            if (_contentScroll != null) _contentScroll.ScrollToTop();
        }

        public void RefreshFromExternalChange()
        {
            Title = L.T("settings_title");
            if (_brandTitleText != null) _brandTitleText.Text = L.T("set_brand_title");
            if (_liveBadgeText != null) _liveBadgeText.Text = L.T("settings_live_badge");
            if (_previewCaptionText != null) _previewCaptionText.Text = L.T("set_preview_label");
            string[] navTitles = GetNavTitles();
            for (int i = 0; i < _navLabels.Length && i < navTitles.Length; i++)
            {
                _navLabels[i].Text = navTitles[i];
            }
            UpdateNavVisuals();
            RebuildActivePage();
        }

        private string[] GetNavTitles()
        {
            return new string[]
            {
                L.T("settings_nav_appearance"),
                L.T("settings_nav_dock"),
                L.T("settings_nav_box"),
                L.T("settings_nav_festival"),
                L.T("settings_nav_general")
            };
        }

        private static string[] GetNavIconPaths()
        {
            return new string[] { IconPalette, IconDock, IconFolder, IconSparkle, IconGear };
        }

        private static System.Windows.Shapes.Path CreateLinearIcon(string pathData, MediaBrush stroke, double size)
        {
            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };
        }

        private void BuildShellUI()
        {
            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(184) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left sidebar
            Border sideBorder = new Border
            {
                Background = BgSidebar,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(12, 18, 12, 14)
            };
            DockPanel sideDock = new DockPanel { LastChildFill = true };

            // Top brand header
            StackPanel brandPanel = new StackPanel { Margin = new Thickness(6, 0, 6, 18) };
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _brandTitleText = new TextBlock
            {
                Text = L.T("set_brand_title"),
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                FontFamily = UiFont,
                Foreground = TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            brandRow.Children.Add(_brandTitleText);
            Border verBadge = new Border
            {
                Background = AccentBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            verBadge.Child = new TextBlock
            {
                Text = AppInfo.ShortVersion,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = MediaBrushes.White
            };
            brandRow.Children.Add(verBadge);
            brandPanel.Children.Add(brandRow);
            brandPanel.Children.Add(new TextBlock
            {
                Text = "GlassDesk Widgets",
                FontSize = 11,
                Foreground = TextSecondary,
                Margin = new Thickness(0, 2, 0, 0)
            });
            DockPanel.SetDock(brandPanel, Dock.Top);
            sideDock.Children.Add(brandPanel);

            // Bottom live-save status chip
            Border liveChip = new Border
            {
                Background = LiveChipBg,
                BorderBrush = LiveChipBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(2, 10, 2, 0)
            };
            _liveBadgeText = new TextBlock
            {
                Text = L.T("settings_live_badge"),
                FontSize = 11,
                FontFamily = UiFont,
                Foreground = LiveChipText,
                TextWrapping = TextWrapping.Wrap
            };
            liveChip.Child = _liveBadgeText;
            DockPanel.SetDock(liveChip, Dock.Bottom);
            sideDock.Children.Add(liveChip);

            // Nav list with unified linear vector icons
            StackPanel navStack = new StackPanel();
            string[] titles = GetNavTitles();
            string[] iconPaths = GetNavIconPaths();
            _navButtons = new Border[titles.Length];
            _navLabels = new TextBlock[titles.Length];
            _navIcons = new System.Windows.Shapes.Path[titles.Length];
            for (int i = 0; i < titles.Length; i++)
            {
                int idx = i;
                Border nb = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 5),
                    Cursor = Cursors.Hand,
                    Background = MediaBrushes.Transparent
                };
                StackPanel nRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                System.Windows.Shapes.Path nIcon = CreateLinearIcon(iconPaths[i], TextSecondary, 15.0);
                nIcon.Margin = new Thickness(0, 0, 10, 0);
                TextBlock nl = new TextBlock
                {
                    Text = titles[i],
                    FontSize = 13,
                    FontFamily = UiFont,
                    Foreground = TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center
                };
                nRow.Children.Add(nIcon);
                nRow.Children.Add(nl);
                nb.Child = nRow;
                nb.MouseEnter += delegate
                {
                    if (_activeTab != idx) nb.Background = NavHoverBg;
                };
                nb.MouseLeave += delegate
                {
                    if (_activeTab != idx) nb.Background = MediaBrushes.Transparent;
                };
                nb.MouseLeftButtonUp += delegate { SelectTab(idx); };
                _navButtons[i] = nb;
                _navLabels[i] = nl;
                _navIcons[i] = nIcon;
                navStack.Children.Add(nb);
            }
            sideDock.Children.Add(navStack);
            sideBorder.Child = sideDock;
            Grid.SetColumn(sideBorder, 0);
            root.Children.Add(sideBorder);

            // Right content area
            DockPanel rightDock = new DockPanel { LastChildFill = true };

            Border topBar = new Border
            {
                Background = BgWindow,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 13, 24, 11)
            };
            _headerTitle = new TextBlock
            {
                Text = "",
                FontSize = 16.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextPrimary
            };
            topBar.Child = _headerTitle;
            DockPanel.SetDock(topBar, Dock.Top);
            rightDock.Children.Add(topBar);

            // Pinned Live Mini-Conveyor Preview Strip (stays visible at top while adjusting colors, opacity, radius, border, etc.)
            _previewStripBorder = BuildLivePreviewStrip();
            DockPanel.SetDock(_previewStripBorder, Dock.Top);
            rightDock.Children.Add(_previewStripBorder);

            _contentHost = new StackPanel { Margin = new Thickness(22, 14, 22, 24) };
            _contentScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _contentHost
            };
            rightDock.Children.Add(_contentScroll);

            Grid.SetColumn(rightDock, 1);
            root.Children.Add(rightDock);

            Content = root;
        }

        private Border BuildLivePreviewStrip()
        {
            LinearGradientBrush wall = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(1, 1)
            };
            wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(42, 46, 86), 0.0));
            wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(96, 76, 148), 0.36));
            wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(178, 124, 168), 0.68));
            wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(78, 136, 178), 1.0));
            wall.Freeze();

            Border outerWrap = new Border
            {
                Background = BgWindow,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(22, 10, 22, 10)
            };

            Border stage = new Border
            {
                Height = 94,
                CornerRadius = new CornerRadius(12),
                Background = wall,
                BorderBrush = CreateFrozenBrush(65, 255, 255, 255),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            Grid stageGrid = new Grid();

            // Soft luminous bokeh orbs behind the mini conveyor so liquid/frosted translucency reads clearly
            System.Windows.Shapes.Ellipse orb1 = new System.Windows.Shapes.Ellipse
            {
                Width = 170, Height = 120,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(60, -28, 0, 0),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(115, 255, 214, 165), MediaColor.FromArgb(0, 255, 214, 165))
            };
            System.Windows.Shapes.Ellipse orb2 = new System.Windows.Shapes.Ellipse
            {
                Width = 190, Height = 120,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 44, -34),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(105, 126, 228, 255), MediaColor.FromArgb(0, 126, 228, 255))
            };
            stageGrid.Children.Add(orb1);
            stageGrid.Children.Add(orb2);

            _previewCaptionText = new TextBlock
            {
                Text = L.T("set_preview_label"),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = CreateFrozenBrush(215, 255, 255, 255),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10, 6, 0, 0),
                IsHitTestVisible = false
            };
            stageGrid.Children.Add(_previewCaptionText);

            _previewMetaText = new TextBlock
            {
                FontSize = 9.5,
                FontFamily = MonoFont,
                Foreground = CreateFrozenBrush(235, 255, 255, 255),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 10, 0),
                IsHitTestVisible = false
            };
            stageGrid.Children.Add(_previewMetaText);

            // Mini conveyor + optional peeking behind-glass festival emblems
            Grid dockCenter = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            _previewFestL = new System.Windows.Controls.Image
            {
                Width = 24, Height = 24,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(-14, 0, 0, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _previewFestR = new System.Windows.Controls.Image
            {
                Width = 24, Height = 24,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, -14, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_previewFestL, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_previewFestR, BitmapScalingMode.HighQuality);
            dockCenter.Children.Add(_previewFestL);
            dockCenter.Children.Add(_previewFestR);

            _previewDockBorder = new Border
            {
                Width = 372,
                Height = 52,
                CornerRadius = new CornerRadius(14),
                ClipToBounds = true
            };
            Grid dockLayers = new Grid();
            _previewLaceImg = new System.Windows.Controls.Image
            {
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            dockLayers.Children.Add(_previewLaceImg);

            _previewIconsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            dockLayers.Children.Add(_previewIconsRow);
            _previewDockBorder.Child = dockLayers;
            dockCenter.Children.Add(_previewDockBorder);
            stageGrid.Children.Add(dockCenter);

            stage.Child = stageGrid;
            outerWrap.Child = stage;
            return outerWrap;
        }

        private void UpdateLivePreviewStrip(bool fastDraft)
        {
            if (_previewDockBorder == null || _previewIconsRow == null || _host == null || _host.Config == null) return;
            try
            {
                ConveyorWindow dockWin = GetEditingCustomDock() ?? GetSelectedDockWin() ?? _host.DockWin;
                DockSettings d = (dockWin != null) ? dockWin.DockCfg : _host.Config.Dock;
                ThemeSettings active = GetEditingTheme();
                bool followsFest = (d == null || !d.UseCustomStyle);
                ResolvedGlassStyle style = ThemeEngine.Resolve(active, followsFest);

                int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
                bool isLiquid = ThemeEngine.IsLiquidMaterial(active);
                bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
                bool isSideless = ThemeEngine.IsSidelessBorder(active);
                bool isLace = ThemeEngine.IsLaceBorder(active);
                bool hideNames = (d != null && d.HideAppNames);
                bool showRefl = (d != null && d.WaterReflection);

                double realH = (dockWin != null) ? dockWin.CurrentDockHeightPublic : (hideNames ? (showRefl ? 94.0 : 74.0) : (showRefl ? 110.0 : 92.0));
                double pw = hideNames ? 336.0 : 382.0;
                double ph = hideNames ? (showRefl ? 54.0 : 46.0) : (showRefl ? 62.0 : 54.0);
                double realR = (d != null) ? Math.Max(0.0, Math.Min(realH * 0.5, d.CornerRadius)) : 23.0;
                double pr = isSideless ? 0.0 : Math.Min(ph * 0.5, realR * (ph / Math.Max(1.0, realH)));

                _previewDockBorder.Width = pw;
                _previewDockBorder.Height = ph;
                _previewDockBorder.CornerRadius = new CornerRadius(pr);

                if (!isSideless && pr > 0.5)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0, 0, pw, ph), pr, pr);
                    clip.Freeze();
                    _previewDockBorder.Clip = clip;
                }
                else
                {
                    _previewDockBorder.Clip = null;
                }

                if (isLiquid)
                {
                    _previewDockBorder.BorderThickness = new Thickness(0);
                    _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                    _previewDockBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                        pw, ph, pr, style.R, style.G, style.B, opPct,
                        active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
                }
                else if (isSideless)
                {
                    _previewDockBorder.BorderThickness = new Thickness(0);
                    _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                    _previewDockBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                        pw, ph, style.R, style.G, style.B, opPct, active.FeatherBlend, style.IsDarkBackground, fastDraft);
                }
                else if (isFeather)
                {
                    _previewDockBorder.BorderThickness = new Thickness(0);
                    _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                    _previewDockBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                        pw, ph, pr, style.R, style.G, style.B, opPct, active.FeatherBlend, fastDraft);
                }
                else
                {
                    _previewDockBorder.BorderThickness = style.OuterBorderThickness;
                    _previewDockBorder.BorderBrush = style.OuterBorderBrush;
                    _previewDockBorder.Background = style.OuterBackground;
                }

                string fKeyPreview = followsFest ? (FestivalEngine.GetCurrentActiveKey() ?? "none") : "none";
                bool isStarryPrev = StarryThemeRenderer.IsStarryKey(fKeyPreview);
                bool starryDayPrev = isStarryPrev && StarryThemeRenderer.IsCurrentDay();
                if (starryDayPrev)
                {
                    _previewDockBorder.CornerRadius = new CornerRadius(0);
                    _previewDockBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, pw, ph, 9.5);
                }
                else
                {
                    _previewDockBorder.Clip = null;
                }

                if (_previewLaceImg != null)
                {
                    if (isStarryPrev)
                    {
                        _previewLaceImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(pw, ph, pr, starryDayPrev, false);
                        _previewLaceImg.Visibility = Visibility.Visible;
                    }
                    else if (isLace)
                    {
                        MediaColor lc = ThemeEngine.ResolveLaceColor(active, style, followsFest);
                        _previewLaceImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                            pw, ph, pr, active.BorderLaceStyle, lc, style.IsDarkBackground, opPct);
                        _previewLaceImg.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        _previewLaceImg.Visibility = Visibility.Collapsed;
                        _previewLaceImg.Source = null;
                    }
                }

                // Populate mini 9-dot Launchpad tile + 6 colorful mini app tiles
                _previewIconsRow.Children.Clear();
                double iconSz = hideNames ? 26.0 : 22.0;
                double gapX = hideNames ? 11.0 : 16.0;

                // Mini 9-dot tile
                Border miniNine = new Border
                {
                    Width = iconSz, Height = iconSz,
                    CornerRadius = new CornerRadius(iconSz * 0.28),
                    Background = style.ButtonRestBgBrush,
                    BorderBrush = style.ButtonRestBorderBrush,
                    BorderThickness = new Thickness(0.8)
                };
                Grid ng = new Grid { Width = 11, Height = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                        ng.Children.Add(new Border
                        {
                            Width = 2.4, Height = 2.4, CornerRadius = new CornerRadius(0.9),
                            Background = style.PrimaryTextBrush,
                            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                            Margin = new Thickness(c * 4.2, r * 4.2, 0, 0)
                        });
                miniNine.Child = ng;
                _previewIconsRow.Children.Add(WrapMiniSlot(miniNine, iconSz, 0, hideNames, showRefl, style.PrimaryTextBrush, MediaColor.FromArgb(145, 255, 255, 255)));

                // Subtle divider
                _previewIconsRow.Children.Add(new Border
                {
                    Width = 0.9, Height = ph - 18,
                    Margin = new Thickness(9, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = CreateFrozenBrush(95, 255, 255, 255)
                });

                MediaColor[] cols = new MediaColor[]
                {
                    MediaColor.FromRgb(78, 158, 255),
                    MediaColor.FromRgb(255, 118, 146),
                    MediaColor.FromRgb(82, 212, 154),
                    MediaColor.FromRgb(255, 190, 76),
                    MediaColor.FromRgb(166, 124, 255),
                    MediaColor.FromRgb(72, 212, 226)
                };
                for (int i = 0; i < cols.Length; i++)
                {
                    MediaColor c = cols[i];
                    Border tile = new Border
                    {
                        Width = iconSz, Height = iconSz,
                        CornerRadius = new CornerRadius(iconSz * 0.28),
                        Background = CreateFrozenBrush(245, c.R, c.G, c.B),
                        BorderBrush = CreateFrozenBrush(95, 255, 255, 255),
                        BorderThickness = new Thickness(0.7)
                    };
                    _previewIconsRow.Children.Add(WrapMiniSlot(tile, iconSz, (i == cols.Length - 1) ? 0 : gapX, hideNames, showRefl, style.PrimaryTextBrush, c));
                }

                // Festival side emblems in preview when Festival mode is enabled
                string fKey = followsFest ? (FestivalEngine.GetCurrentActiveKey() ?? "none") : "none";
                bool hasFest = !string.Equals(fKey, "none", StringComparison.OrdinalIgnoreCase);
                if (hasFest)
                {
                    if (StarryThemeRenderer.IsStarryKey(fKey))
                    {
                        bool sd = StarryThemeRenderer.IsCurrentDay();
                        _previewFestL.Source = StarryThemeRenderer.GetMiniEmblem(sd, false);
                        _previewFestR.Source = StarryThemeRenderer.GetMiniEmblem(sd, true);
                    }
                    else
                    {
                        string r1 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKey, false);
                        string r2 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKey, true);
                        _previewFestL.Source = string.IsNullOrEmpty(r1) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r1);
                        _previewFestR.Source = string.IsNullOrEmpty(r2) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r2);
                    }
                    _previewFestL.Visibility = (_previewFestL.Source != null) ? Visibility.Visible : Visibility.Collapsed;
                    _previewFestR.Visibility = (_previewFestR.Source != null) ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    _previewFestL.Visibility = Visibility.Collapsed;
                    _previewFestR.Visibility = Visibility.Collapsed;
                }

                string matTxt = isLiquid ? L.T("mat_liquid") : L.T("mat_frosted");
                int parenIdx = matTxt.IndexOf('（');
                if (parenIdx < 0) parenIdx = matTxt.IndexOf('(');
                if (parenIdx > 0) matTxt = matTxt.Substring(0, parenIdx).Trim();
                string modeTxt = hideNames ? L.T("set_preview_icons_only") : L.T("set_preview_with_names");
                string reflTxt = showRefl ? (" · " + L.T("set_preview_refl_on")) : "";
                _previewMetaText.Text = string.Format("{0} · {1}% · {2} · {3}{4}",
                    matTxt, opPct, L.F("set_preview_radius", (int)Math.Round(realR)), modeTxt, reflTxt);
            }
            catch
            {
            }
        }

        private static StackPanel WrapMiniSlot(Border tile, double iconSz, double rightMargin, bool hideNames, bool showRefl, MediaBrush textBrush, MediaColor reflCol)
        {
            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, rightMargin, 0)
            };
            sp.Children.Add(tile);
            if (showRefl)
            {
                LinearGradientBrush rf = new LinearGradientBrush(
                    MediaColor.FromArgb(140, reflCol.R, reflCol.G, reflCol.B),
                    MediaColor.FromArgb(0, reflCol.R, reflCol.G, reflCol.B),
                    90);
                rf.Freeze();
                sp.Children.Add(new Border
                {
                    Width = iconSz, Height = 8,
                    CornerRadius = new CornerRadius(3),
                    Margin = new Thickness(0, 0.5, 0, 0),
                    Background = rf
                });
            }
            if (!hideNames)
            {
                sp.Children.Add(new Border
                {
                    Width = iconSz * 0.85, Height = 3.2,
                    CornerRadius = new CornerRadius(1.6),
                    Margin = new Thickness(0, 3.2, 0, 0),
                    Opacity = 0.78,
                    Background = textBrush
                });
            }
            return sp;
        }

        private void UpdateNavVisuals()
        {
            string[] titles = GetNavTitles();
            for (int i = 0; i < _navButtons.Length; i++)
            {
                bool active = (i == _activeTab);
                _navButtons[i].Background = active ? AccentBrush : MediaBrushes.Transparent;
                _navLabels[i].Foreground = active ? MediaBrushes.White : TextPrimary;
                _navLabels[i].FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                if (_navIcons != null && i < _navIcons.Length && _navIcons[i] != null)
                {
                    _navIcons[i].Stroke = active ? MediaBrushes.White : TextSecondary;
                }
            }
            if (_headerTitle != null && _activeTab >= 0 && _activeTab < titles.Length)
            {
                _headerTitle.Text = titles[_activeTab];
            }
        }

        private void RebuildActivePage()
        {
            if (_contentHost == null) return;
            FlushPendingSliderCommit();
            _updMetaText = null;
            _updStatusText = null;
            _updCheckBtn = null;
            _contentHost.Children.Clear();
            if (_activeTab == 0) BuildAppearancePage();
            else if (_activeTab == 1) BuildDockPage();
            else if (_activeTab == 2) BuildFileBoxPage();
            else if (_activeTab == 3) BuildFestivalPage();
            else BuildGeneralPage();
            UpdateLivePreviewStrip(false);
        }

        private ThemeSettings GetEditingTheme()
        {
            GlassDeskConfig cfg = _host.Config;
            if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                return cfg.FileBox.LocalTheme;
            }
            if (!string.IsNullOrEmpty(_themeTargetKey) && _themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                ConveyorWindow dw = _host.FindDockById(_themeTargetKey.Substring(5));
                if (dw != null) return dw.DockCfg.LocalTheme;
            }
            return cfg.GlobalTheme;
        }

        private ConveyorWindow GetEditingCustomDock()
        {
            if (!string.IsNullOrEmpty(_themeTargetKey) && _themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                return _host.FindDockById(_themeTargetKey.Substring(5));
            }
            return null;
        }

        private void ApplyThemeChange(ThemeSettings next, bool syncAll, bool syncTb, bool debounceTaskbar)
        {
            ApplyThemeChange(next, syncAll, syncTb, debounceTaskbar, false);
        }

        private void ApplyThemeChange(ThemeSettings next, bool syncAll, bool syncTb, bool debounceTaskbar, bool fastDraft)
        {
            GlassDeskConfig cfg = _host.Config;
            ConveyorWindow customDock = GetEditingCustomDock();
            if (customDock != null)
            {
                customDock.DockCfg.UseCustomStyle = true;
                customDock.DockCfg.LocalTheme = next.Clone();
                AppDataStore.SaveDeferred(cfg, 300);
                customDock.ApplyTheme(fastDraft);
                UpdateLivePreviewStrip(fastDraft);
                return;
            }

            if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                cfg.GlobalTheme.SyncAll = false;
                cfg.FileBox.LocalTheme = next.Clone();
                AppDataStore.SaveDeferred(cfg, 300);
                if (_host.BoxWin != null) _host.BoxWin.ApplyTheme(fastDraft);
                UpdateLivePreviewStrip(fastDraft);
                return;
            }

            bool wasSyncTb = cfg.GlobalTheme.SyncTaskbar;
            cfg.GlobalTheme.SyncAll = syncAll;
            cfg.GlobalTheme.SyncTaskbar = syncTb;
            cfg.GlobalTheme.ColorPreset = next.ColorPreset;
            cfg.GlobalTheme.CustomHex = next.CustomHex;
            cfg.GlobalTheme.FrostLevel = next.FrostLevel;
            cfg.GlobalTheme.CustomOpacity = next.CustomOpacity;
            cfg.GlobalTheme.BorderMode = next.BorderMode;
            cfg.GlobalTheme.BorderCustomHex = next.BorderCustomHex;
            cfg.GlobalTheme.BorderLaceStyle = ThemeEngine.NormalizeLaceStyle(next.BorderLaceStyle);
            cfg.GlobalTheme.FeatherBlend = next.FeatherBlend;
            cfg.GlobalTheme.GlassMaterial = string.IsNullOrEmpty(next.GlassMaterial) ? "frosted" : next.GlassMaterial;

            for (int i = 0; i < cfg.Docks.Count; i++)
            {
                if (!cfg.Docks[i].UseCustomStyle)
                {
                    cfg.Docks[i].LocalTheme = next.Clone();
                }
            }
            if (syncAll)
            {
                cfg.FileBox.LocalTheme = next.Clone();
            }

            AppDataStore.SaveDeferred(cfg, fastDraft ? 350 : 200);
            for (int i = 0; i < _host.DockWins.Count; i++) _host.DockWins[i].ApplyTheme(fastDraft);
            if (_host.BoxWin != null) _host.BoxWin.ApplyTheme(fastDraft);
            if (!fastDraft) _host.RefreshTrayIconPublic();
            UpdateLivePreviewStrip(fastDraft);

            if (syncTb)
            {
                ThemeSettings tbSnap = cfg.GlobalTheme.Clone();
                if (debounceTaskbar || fastDraft)
                {
                    // Win10/Win11-21H2 SWCA is pure in-memory P/Invoke (update live); TTB & Win11 registry commit after debounce
                    if (!ThemeEngine.IsTranslucentTBRunning() && ThemeEngine.GetWindowsBuildNumber() < 22621)
                    {
                        ThemeEngine.SyncTaskbarThemeAsync(tbSnap, true);
                    }
                    _pendingTbTheme = tbSnap;
                    _tbDebounceTimer.Stop();
                    _tbDebounceTimer.Start();
                }
                else
                {
                    _tbDebounceTimer.Stop();
                    _pendingTbTheme = null;
                    ThemeEngine.SyncTaskbarThemeAsync(tbSnap, false);
                }
            }
            else if (wasSyncTb)
            {
                _tbDebounceTimer.Stop();
                _pendingTbTheme = null;
                ThemeEngine.RestoreTaskbarAsync(true);
            }
        }

        // ==================== PAGE 0: APPEARANCE ====================
        private void BuildAppearancePage()
        {
            GlassDeskConfig cfg = _host.Config;
            ConveyorWindow customDock = GetEditingCustomDock();
            if (_themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase) && customDock == null)
            {
                _themeTargetKey = "global";
            }
            ThemeSettings active = GetEditingTheme();

            // Card 0: One-click Recommended Minimal Liquid Preset
            StackPanel recCard = AddCard(L.T("set_app_rec_card"));
            Grid recRow = new Grid();
            recRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            recRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock recDesc = new TextBlock
            {
                Text = L.T("set_preview_rec_desc"),
                FontSize = 11.5,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(recDesc, 0);
            recRow.Children.Add(recDesc);
            Button recBtn = CreateActionButton(L.T("set_preview_rec_btn"), true, IconSparkle);
            recBtn.Click += delegate
            {
                _themeTargetKey = "global";
                _host.ApplyRecommendedMinimalStyle();
                RebuildActivePage();
            };
            Grid.SetColumn(recBtn, 1);
            recRow.Children.Add(recBtn);
            recCard.Children.Add(recRow);

            // Card 1: Scope & Target selector (Global / FileBox / Individual Conveyor Custom Style)
            StackPanel scopeCard = AddCard(L.T("set_app_scope_card"));
            System.Collections.Generic.List<string> targetLabels = new System.Collections.Generic.List<string>();
            System.Collections.Generic.List<string> targetKeys = new System.Collections.Generic.List<string>();
            targetLabels.Add(L.T("set_app_target_global"));
            targetKeys.Add("global");
            targetLabels.Add(L.T("set_app_target_box"));
            targetKeys.Add("filebox");
            for (int i = 0; i < _host.DockWins.Count; i++)
            {
                DockSettings dc = _host.DockWins[i].DockCfg;
                targetLabels.Add((dc.UseCustomStyle ? "• " : "") + (dc.Name ?? L.F("set_dock_fallback_name", i + 1)));
                targetKeys.Add("dock:" + dc.Id);
            }
            int curTargetIdx = 0;
            for (int i = 0; i < targetKeys.Count; i++)
            {
                if (string.Equals(targetKeys[i], _themeTargetKey, StringComparison.OrdinalIgnoreCase)) { curTargetIdx = i; break; }
            }
            AddPillGroupRow(scopeCard, L.T("set_app_editing_label"), targetLabels.ToArray(), curTargetIdx, delegate(int idx)
            {
                _themeTargetKey = targetKeys[idx];
                ConveyorWindow picked = GetEditingCustomDock();
                if (picked != null && !picked.DockCfg.UseCustomStyle)
                {
                    _host.ToggleConveyorCustomStyle(picked, true);
                }
                RebuildActivePage();
            });

            if (customDock != null)
            {
                AddToggleRow(scopeCard, L.F("set_app_custom_dock_title", customDock.DockCfg.Name), L.T("set_app_custom_dock_desc"), customDock.DockCfg.UseCustomStyle, delegate(bool v)
                {
                    _host.ToggleConveyorCustomStyle(customDock, v);
                    if (!v) _themeTargetKey = "global";
                    RebuildActivePage();
                });
            }
            else if (string.Equals(_themeTargetKey, "global", StringComparison.OrdinalIgnoreCase))
            {
                AddToggleRow(scopeCard, L.T("set_app_sync_box_title"), L.T("set_app_sync_box_desc"), cfg.GlobalTheme.SyncAll, delegate(bool v)
                {
                    ApplyThemeChange(active.Clone(), v, cfg.GlobalTheme.SyncTaskbar, false);
                    RebuildActivePage();
                });
                string tbEngine = ThemeEngine.GetTaskbarEngineMode();
                string tbDescKey = "set_app_sync_tb_desc_win11";
                if (string.Equals(tbEngine, "ttb", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_ttb";
                else if (string.Equals(tbEngine, "win10_swca", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_win10";
                else if (string.Equals(tbEngine, "win11_ttb_stopped", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_ttb_stopped";

                AddToggleRow(scopeCard, L.T("set_app_sync_tb_title"), L.T(tbDescKey), cfg.GlobalTheme.SyncTaskbar, delegate(bool v)
                {
                    ApplyThemeChange(active.Clone(), cfg.GlobalTheme.SyncAll, v, false);
                    RebuildActivePage();
                });

                if (string.Equals(tbEngine, "win11_accent", StringComparison.Ordinal))
                {
                    WrapPanel ttbTipRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 2) };
                    Button getTtbBtn = CreateActionButton(L.T("set_app_get_ttb_btn"), false, IconDownload);
                    getTtbBtn.Click += delegate { ThemeEngine.LaunchTranslucentTBDownload(); };
                    ttbTipRow.Children.Add(getTtbBtn);
                    scopeCard.Children.Add(ttbTipRow);
                }
            }

            // Card 1.5: Glass Material (Frosted Glass vs Apple-style Liquid Glass)
            StackPanel matCard = AddCard(L.T("mat_card_title"));
            bool isLiq = ThemeEngine.IsLiquidMaterial(active);
            AddPillGroupRow(
                matCard,
                L.T("mat_label"),
                new string[] { L.T("mat_frosted"), L.T("mat_liquid") },
                isLiq ? 1 : 0,
                delegate(int idx)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.GlassMaterial = (idx == 1) ? "liquid" : "frosted";
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false, false);
                });
            matCard.Children.Add(new TextBlock
            {
                Text = L.T("mat_desc"),
                FontSize = 11,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, -2, 0, 0)
            });

            // Card 2: Color Presets + Live Color Picker
            StackPanel colorCard = AddCard(L.T("set_app_color_card"));
            WrapPanel swatches = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            for (int i = 0; i < ThemeEngine.Presets.Length; i++)
            {
                ColorPresetDef preset = ThemeEngine.Presets[i];
                bool selected = string.Equals(active.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 6, 12, 6),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = selected ? AccentSoftBg : BgWindow,
                    BorderBrush = selected ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(selected ? 1.6 : 1.0)
                };
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new Border
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
                    Background = CreateFrozenBrush(255, preset.R, preset.G, preset.B),
                    BorderBrush = SwatchBorder,
                    BorderThickness = new Thickness(0.8),
                    Margin = new Thickness(0, 0, 7, 0)
                });
                row.Children.Add(new TextBlock
                {
                    Text = L.T("preset_" + preset.Key),
                    FontSize = 12,
                    FontFamily = UiFont,
                    Foreground = selected ? AccentBrush : TextPrimary,
                    FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal
                });
                chip.Child = row;
                string pKey = preset.Key;
                chip.MouseLeftButtonUp += delegate
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.ColorPreset = pKey;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false);
                    RebuildActivePage();
                };
                swatches.Children.Add(chip);
            }
            colorCard.Children.Add(swatches);

            Button customColorBtn = CreateActionButton(L.T("set_app_color_picker_btn"), true, IconPalette);
            customColorBtn.HorizontalAlignment = HorizontalAlignment.Left;
            customColorBtn.Click += delegate
            {
                ConveyorWindow cd = GetEditingCustomDock();
                if (cd != null) _host.OpenLiveCustomColorPickerForDock(cd);
                else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase)) _host.OpenLiveCustomColorPicker(false);
                else _host.OpenLiveCustomColorPicker(true);
                RebuildActivePage();
            };
            colorCard.Children.Add(customColorBtn);

            // Card 3: Live 0-100% Opacity Slider (frame-coalesced draft + crisp commit)
            StackPanel opCard = AddCard(L.T("set_app_opacity_card"));
            int curOp = ThemeEngine.GetEffectiveOpacityPercent(active);
            AddLiveSliderWithPills(
                opCard,
                L.T("set_app_opacity_label"),
                0, 100, curOp, "%",
                new int[] { 0, 18, 27, 43, 68, 100 },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.FrostLevel = "custom";
                    next.CustomOpacity = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, true);
                },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.FrostLevel = "custom";
                    next.CustomOpacity = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, false);
                });

            // Card 4: Border Mode + Lace Pattern Picker + Live 0-100% Feather / Sideless Blend Slider
            StackPanel borderCard = AddCard(L.T("set_app_border_card"));
            string curBMode = active.BorderMode ?? "normal";
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLace = ThemeEngine.IsLaceBorder(active);
            int bIdx = string.Equals(curBMode, "custom", StringComparison.OrdinalIgnoreCase) ? 1
                : (string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase) ? 2
                : (isSideless ? 3 : (isLace ? 4 : 0)));
            AddPillGroupRow(borderCard, L.T("set_app_border_label"),
                new string[] { L.T("set_app_border_normal"), L.T("set_app_border_custom"), L.T("set_app_border_feather"), L.T("border_sideless"), L.T("border_lace") },
                bIdx, delegate(int idx)
            {
                ThemeSettings next = GetEditingTheme().Clone();
                next.BorderMode = (idx == 1) ? "custom"
                    : ((idx == 2) ? "feather"
                    : ((idx == 3) ? "sideless"
                    : ((idx == 4) ? "lace" : "normal")));
                ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false);
                RebuildActivePage();
            });

            if (bIdx == 1)
            {
                Button borderColBtn = CreateActionButton(L.T("set_app_border_pick_btn"), false, IconDrop);
                borderColBtn.HorizontalAlignment = HorizontalAlignment.Left;
                borderColBtn.Margin = new Thickness(0, 4, 0, 8);
                borderColBtn.Click += delegate
                {
                    ConveyorWindow cd = GetEditingCustomDock();
                    if (cd != null) _host.OpenLiveCustomBorderPickerForDock(cd);
                    else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase)) _host.OpenLiveCustomBorderPicker(false);
                    else _host.OpenLiveCustomBorderPicker(true);
                    RebuildActivePage();
                };
                borderCard.Children.Add(borderColBtn);
            }
            else if (bIdx == 4)
            {
                string curLace = ThemeEngine.NormalizeLaceStyle(active.BorderLaceStyle);
                string[] laceLabels = new string[ThemeEngine.AllLaceStyleKeys.Length];
                int laceIdx = 0;
                for (int li = 0; li < ThemeEngine.AllLaceStyleKeys.Length; li++)
                {
                    string lk = ThemeEngine.AllLaceStyleKeys[li];
                    laceLabels[li] = L.T("lace_" + lk);
                    if (string.Equals(curLace, lk, StringComparison.OrdinalIgnoreCase)) laceIdx = li;
                }
                AddPillGroupRow(borderCard, L.T("border_lace_menu"), laceLabels, laceIdx, delegate(int li)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.BorderMode = "lace";
                    next.BorderLaceStyle = ThemeEngine.AllLaceStyleKeys[Math.Max(0, Math.Min(ThemeEngine.AllLaceStyleKeys.Length - 1, li))];
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false);
                    RebuildActivePage();
                });

                WrapPanel laceActions = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
                Button laceColBtn = CreateActionButton(L.T("border_lace_color"), false, IconDrop);
                laceColBtn.Margin = new Thickness(0, 0, 8, 4);
                laceColBtn.Click += delegate
                {
                    ConveyorWindow cd = GetEditingCustomDock();
                    if (cd != null) _host.OpenLiveCustomBorderPickerForDock(cd);
                    else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase)) _host.OpenLiveCustomBorderPicker(false);
                    else _host.OpenLiveCustomBorderPicker(true);
                    RebuildActivePage();
                };
                laceActions.Children.Add(laceColBtn);

                Button laceAutoBtn = CreateActionButton(L.T("border_lace_auto_color"), false, IconReset);
                laceAutoBtn.Margin = new Thickness(0, 0, 0, 4);
                laceAutoBtn.Click += delegate
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.BorderMode = "lace";
                    next.BorderCustomHex = "#FFFFFF";
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false);
                    RebuildActivePage();
                };
                laceActions.Children.Add(laceAutoBtn);
                borderCard.Children.Add(laceActions);
            }

            AddLiveSliderWithPills(
                borderCard,
                isSideless ? L.T("blend_slider_sideless") : L.T("set_app_feather_label"),
                0, 100, Math.Max(0, Math.Min(100, active.FeatherBlend)), "%",
                new int[] { 0, 25, 50, 75, 100 },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    if (!ThemeEngine.IsSidelessBorder(next)) next.BorderMode = "feather";
                    next.FeatherBlend = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, true);
                },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    if (!ThemeEngine.IsSidelessBorder(next)) next.BorderMode = "feather";
                    next.FeatherBlend = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, false);
                });
        }

        // ==================== PAGE 1: CONVEYOR DOCK ====================
        private void BuildDockPage()
        {
            ConveyorWindow dockWin = GetSelectedDockWin();
            if (dockWin == null) return;
            DockSettings d = dockWin.DockCfg;

            // Card 0: Multi-Conveyor Switcher & Manager (Create / Rename / Delete / Nameplate / Custom Style)
            StackPanel mgrCard = AddCard(L.F("set_dock_mgr_card", _host.DockWins.Count));
            string[] dockNames = new string[_host.DockWins.Count];
            int selIdx = 0;
            for (int i = 0; i < _host.DockWins.Count; i++)
            {
                DockSettings dc = _host.DockWins[i].DockCfg;
                dockNames[i] = (dc.UseCustomStyle ? "• " : "") + (dc.Name ?? L.F("set_dock_fallback_name", i + 1));
                if (string.Equals(dc.Id, d.Id, StringComparison.OrdinalIgnoreCase)) selIdx = i;
            }
            AddPillGroupRow(mgrCard, L.T("set_dock_select_label"), dockNames, selIdx, delegate(int idx)
            {
                if (idx >= 0 && idx < _host.DockWins.Count)
                {
                    _selectedDockId = _host.DockWins[idx].DockCfg.Id;
                    RebuildActivePage();
                }
            });

            WrapPanel crudRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            Button newBtn = CreateActionButton(L.T("set_dock_new_btn"), true, IconPlus);
            newBtn.Margin = new Thickness(0, 0, 8, 6);
            newBtn.Click += delegate
            {
                ConveyorWindow created = _host.PromptCreateNewConveyor();
                if (created != null)
                {
                    _selectedDockId = created.DockCfg.Id;
                    RebuildActivePage();
                }
            };
            crudRow.Children.Add(newBtn);

            Button renBtn = CreateActionButton(L.F("set_dock_rename_btn", d.Name), false, IconEdit);
            renBtn.Margin = new Thickness(0, 0, 8, 6);
            renBtn.Click += delegate
            {
                _host.PromptRenameConveyor(dockWin);
                RebuildActivePage();
            };
            crudRow.Children.Add(renBtn);

            Button delBtn = CreateActionButton(L.T("set_dock_delete_btn"), false, IconTrash);
            delBtn.Margin = new Thickness(0, 0, 8, 6);
            delBtn.IsEnabled = (_host.DockWins.Count > 1);
            delBtn.Opacity = delBtn.IsEnabled ? 1.0 : 0.45;
            delBtn.Click += delegate
            {
                if (_host.DeleteConveyor(dockWin, true))
                {
                    EnsureValidSelectedDock();
                    RebuildActivePage();
                }
            };
            crudRow.Children.Add(delBtn);
            mgrCard.Children.Add(crudRow);

            AddToggleRow(mgrCard, L.T("set_dock_badge_title"), L.T("set_dock_badge_desc"), d.ShowNameBadge, delegate(bool v)
            {
                dockWin.SetShowNameBadge(v);
            });
            AddToggleRow(mgrCard, L.T("set_dock_custom_title"), L.T("set_dock_custom_desc"), d.UseCustomStyle, delegate(bool v)
            {
                _host.ToggleConveyorCustomStyle(dockWin, v);
                RebuildActivePage();
            });
            if (d.UseCustomStyle)
            {
                Button editStyleBtn = CreateActionButton(L.F("set_dock_edit_style_btn", d.Name), true, IconPalette);
                editStyleBtn.HorizontalAlignment = HorizontalAlignment.Left;
                editStyleBtn.Margin = new Thickness(0, 2, 0, 2);
                editStyleBtn.Click += delegate
                {
                    _themeTargetKey = "dock:" + d.Id;
                    SelectTab(0);
                };
                mgrCard.Children.Add(editStyleBtn);
            }

            StackPanel basicCard = AddCard(L.F("set_dock_basic_card", d.Name));
            AddToggleRow(basicCard, L.T("set_dock_vis_title"), L.T("set_dock_vis_desc"), d.Visible, delegate(bool v)
            {
                _host.SetDockVisible(dockWin, v);
            });
            AddPillGroupRow(basicCard, L.T("set_display_mode"), new string[] { L.T("set_dock_mode_float"), L.T("set_dock_mode_drawer") }, d.DrawerMode ? 1 : 0, delegate(int idx)
            {
                dockWin.SetDrawerMode(idx == 1, idx == 1);
                RebuildActivePage();
            });
            AddPillGroupRow(basicCard, L.T("set_zorder_label"), new string[] { L.T("set_zorder_desk"), L.T("set_zorder_top") }, d.PinToDesktop ? 0 : 1, delegate(int idx)
            {
                d.PinToDesktop = (idx == 0);
                AppDataStore.Save(_host.Config);
                dockWin.ApplyPinMode();
            });
            AddToggleRow(basicCard, L.T("set_dock_lock_title"), L.T("set_dock_lock_desc"), d.Locked, delegate(bool v)
            {
                dockWin.SetLocked(v);
            });

            StackPanel scrollCard = AddCard(L.T("set_dock_scroll_card"));
            int sMode = d.LoopScrolling ? 0 : (d.StaticPagedMode ? 2 : 1);
            AddPillGroupRow(scrollCard, L.T("set_dock_run_mode"), new string[] { L.T("set_dock_run_loop"), L.T("set_dock_run_static"), L.T("set_dock_run_paged") }, sMode, delegate(int idx)
            {
                dockWin.SetScrollMode(idx == 0, idx == 2);
                RebuildActivePage();
            });
            if (d.LoopScrolling)
            {
                AddToggleRow(scrollCard, L.T("set_dock_pause_title"), L.T("set_dock_pause_desc"), d.Paused, delegate(bool v)
                {
                    d.Paused = v;
                    AppDataStore.SaveDeferred(_host.Config, 200);
                    dockWin.UpdateRenderingLoopState();
                });
                AddLiveSliderWithPills(
                    scrollCard,
                    L.T("set_dock_speed_label"),
                    10, 180, (int)Math.Round(d.Speed), " px/s",
                    new int[] { 22, 48, 85, 140 },
                    delegate(int v)
                    {
                        d.Speed = v;
                    },
                    delegate(int v)
                    {
                        d.Speed = v;
                        AppDataStore.SaveDeferred(_host.Config, 250);
                    });
                AddPillGroupRow(scrollCard, L.T("set_dock_dir_label"), new string[] { L.T("set_dock_dir_left"), L.T("set_dock_dir_right") }, d.Direction >= 0 ? 0 : 1, delegate(int idx)
                {
                    d.Direction = (idx == 0) ? 1 : -1;
                    AppDataStore.Save(_host.Config);
                });
            }

            StackPanel visualCard = AddCard(L.T("set_dock_visual_card"));
            int maxScreenW = Math.Max(600, (int)Math.Round(SystemParameters.WorkArea.Width - 40));
            AddLiveSliderWithPills(
                visualCard,
                L.T("set_dock_width_label"),
                300, maxScreenW, Math.Max(300, Math.Min(maxScreenW, (int)Math.Round(d.Width))), " px",
                new int[] { 480, 680, 820, 1040, Math.Min(1280, maxScreenW) },
                delegate(int v)
                {
                    dockWin.SetDockWidthLive(v, false);
                },
                delegate(int v)
                {
                    dockWin.SetDockWidthLive(v, true);
                });

            int maxR = (int)Math.Floor(dockWin.CurrentDockHeightPublic * 0.5);
            AddLiveSliderWithPills(
                visualCard,
                L.T("set_dock_radius_label"),
                0, maxR, (int)Math.Round(Math.Min(maxR, d.CornerRadius)), " px",
                new int[] { 0, 12, Math.Min(23, maxR), maxR },
                delegate(int v)
                {
                    dockWin.SetCornerRadius(v, false, true);
                    UpdateLivePreviewStrip(true);
                },
                delegate(int v)
                {
                    dockWin.SetCornerRadius(v, true, false);
                    UpdateLivePreviewStrip(false);
                });

            AddToggleRow(visualCard, L.T("dock_hide_names_title"), L.T("dock_hide_names_desc"), d.HideAppNames, delegate(bool v)
            {
                dockWin.SetHideAppNames(v);
                RebuildActivePage();
            });

            AddToggleRow(visualCard, L.T("set_dock_refl_title"), L.T("set_dock_refl_desc"), d.WaterReflection, delegate(bool v)
            {
                dockWin.ApplyReflectionSettings(v, d.ReflectionQuality);
                RebuildActivePage();
            });
            if (d.WaterReflection)
            {
                string q = d.ReflectionQuality ?? "medium";
                int qIdx = string.Equals(q, "low", StringComparison.OrdinalIgnoreCase) ? 0
                    : (string.Equals(q, "high", StringComparison.OrdinalIgnoreCase) ? 2 : 1);
                AddPillGroupRow(visualCard, L.T("set_dock_refl_quality"), new string[] { L.T("set_dock_refl_low"), L.T("set_dock_refl_med"), L.T("set_dock_refl_high") }, qIdx, delegate(int idx)
                {
                    string qk = (idx == 0) ? "low" : ((idx == 2) ? "high" : "medium");
                    dockWin.ApplyReflectionSettings(true, qk);
                });
            }

            StackPanel desktopCard = AddCard(L.T("set_dock_tools_card"));
            if (dockWin == _host.DockWin)
            {
                AddToggleRow(desktopCard, L.T("set_dock_autocollect_title"), L.T("set_dock_autocollect_desc"), d.AutoCollectAndRestoreDesktop, delegate(bool v)
                {
                    d.AutoCollectAndRestoreDesktop = v;
                    _host.SyncWatchdogState();
                    AppDataStore.Save(_host.Config);
                });
                AddToggleRow(desktopCard, L.T("watchdog_title"), L.T("watchdog_desc"), d.WatchdogRestoreOnKill, delegate(bool v)
                {
                    d.WatchdogRestoreOnKill = v;
                    _host.SyncWatchdogState();
                    AppDataStore.Save(_host.Config);
                });
            }

            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            Button orderBtn = CreateActionButton(L.T("set_dock_order_btn"), true, IconList);
            orderBtn.Margin = new Thickness(0, 0, 8, 8);
            orderBtn.Click += delegate { dockWin.OpenOrderManager(); };
            actions.Children.Add(orderBtn);

            Button wizardBtn = CreateActionButton(L.T("set_dock_wizard_btn"), false, IconDownload);
            wizardBtn.Margin = new Thickness(0, 0, 8, 8);
            wizardBtn.Click += delegate { _host.RunDesktopShortcutImportWizard(false); };
            actions.Children.Add(wizardBtn);

            Button restoreBtn = CreateActionButton(L.T("set_dock_restore_btn"), false, IconReset);
            restoreBtn.Margin = new Thickness(0, 0, 8, 8);
            restoreBtn.Click += delegate { _host.RestoreAllHiddenDesktopShortcuts(); };
            actions.Children.Add(restoreBtn);

            Button pinLayoutBtn = CreateActionButton(L.T("layout_capture_btn"), false, IconPin);
            pinLayoutBtn.Margin = new Thickness(0, 0, 8, 8);
            pinLayoutBtn.Click += delegate { _host.CaptureAndPinDesktopLayoutInteractive(); };
            actions.Children.Add(pinLayoutBtn);

            Button resetDockPosBtn = CreateActionButton(L.T("set_dock_center_btn"), false, IconTarget);
            resetDockPosBtn.Margin = new Thickness(0, 0, 8, 8);
            resetDockPosBtn.Click += delegate { dockWin.ResetPositionToTopCenter(); RebuildActivePage(); };
            actions.Children.Add(resetDockPosBtn);

            desktopCard.Children.Add(actions);
        }

        // ==================== PAGE 2: FILE BOX ====================
        private void BuildFileBoxPage()
        {
            FileBoxSettings f = _host.Config.FileBox;

            StackPanel basicCard = AddCard(L.T("set_box_basic_card"));
            AddToggleRow(basicCard, L.T("set_box_vis_title"), L.T("set_box_vis_desc"), f.Visible, delegate(bool v)
            {
                _host.SetFileBoxVisible(v);
            });

            bool isRight = !string.Equals(f.SidebarSide, "left", StringComparison.OrdinalIgnoreCase);
            int modeIdx = !f.SidebarMode ? 0 : (isRight ? 1 : 2);
            AddPillGroupRow(basicCard, L.T("set_display_mode"), new string[] { L.T("set_box_mode_card"), L.T("set_box_mode_right"), L.T("set_box_mode_left") }, modeIdx, delegate(int idx)
            {
                if (_host.BoxWin != null)
                {
                    if (idx == 0) _host.BoxWin.SetSidebarMode(false, f.SidebarSide, false);
                    else if (idx == 1) _host.BoxWin.SetSidebarMode(true, "right", true);
                    else _host.BoxWin.SetSidebarMode(true, "left", true);
                }
                RebuildActivePage();
            });

            AddPillGroupRow(basicCard, L.T("set_zorder_label"), new string[] { L.T("set_zorder_desk"), L.T("set_zorder_top") }, f.PinToDesktop ? 0 : 1, delegate(int idx)
            {
                f.PinToDesktop = (idx == 0);
                AppDataStore.Save(_host.Config);
                if (_host.BoxWin != null) _host.BoxWin.ApplyPinMode();
            });
            AddToggleRow(basicCard, L.T("set_box_lock_title"), L.T("set_box_lock_desc"), f.Locked, delegate(bool v)
            {
                if (_host.BoxWin != null) _host.BoxWin.SetLocked(v);
            });

            StackPanel sortCard = AddCard(L.T("set_box_sort_card"));
            string[] sortKeys = new string[] { "folders_recent", "name_asc", "size_desc", "type" };
            int sIdx = 0;
            for (int i = 0; i < sortKeys.Length; i++) if (string.Equals(f.SortMode, sortKeys[i], StringComparison.OrdinalIgnoreCase)) { sIdx = i; break; }
            AddPillGroupRow(sortCard, L.T("set_box_sort_label"), new string[] { L.T("set_box_sort_fr"), L.T("set_box_sort_name"), L.T("set_box_sort_size"), L.T("set_box_sort_type") }, sIdx, delegate(int idx)
            {
                if (_host.BoxWin != null) _host.BoxWin.SetSortMode(sortKeys[idx]);
            });

            TextBlock pathLbl = new TextBlock
            {
                Text = L.F("set_box_path_prefix", f.StoragePath ?? ""),
                FontSize = 11.5,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 8)
            };
            sortCard.Children.Add(pathLbl);

            WrapPanel actions = new WrapPanel();
            Button openDirBtn = CreateActionButton(L.T("set_box_open_dir_btn"), true, IconFolder);
            openDirBtn.Margin = new Thickness(0, 0, 8, 6);
            openDirBtn.Click += delegate
            {
                try
                {
                    AppDataStore.EnsureDirectory(f.StoragePath);
                    Process.Start("explorer.exe", f.StoragePath);
                }
                catch { }
            };
            actions.Children.Add(openDirBtn);

            Button snapBtn = CreateActionButton(L.T("set_box_snap_btn"), false, IconTarget);
            snapBtn.Margin = new Thickness(0, 0, 8, 6);
            snapBtn.Click += delegate { if (_host.BoxWin != null) _host.BoxWin.SnapToTopRight(); RebuildActivePage(); };
            actions.Children.Add(snapBtn);
            sortCard.Children.Add(actions);
        }

        // ==================== PAGE 3: FESTIVALS & FUN ====================
        private void BuildFestivalPage()
        {
            if (_host.Config.Festival == null) _host.Config.Festival = FestivalSettings.CreateDefault();
            FestivalSettings fest = _host.Config.Festival;

            StackPanel ctrlCard = AddCard(L.T("set_fest_ctrl_card"));
            AddToggleRow(ctrlCard, L.T("set_fest_enable_title"), L.T("set_fest_enable_desc"), fest.Enabled, delegate(bool v)
            {
                _host.UpdateFestivalSettings(v, fest.Mode);
                RebuildActivePage();
            });

            string[] regionKeys = new string[] { "auto", "CN", "TW", "JP", "KR", "US" };
            string[] regionNames = new string[] { L.T("set_fest_reg_auto"), L.T("set_fest_reg_cn"), L.T("set_fest_reg_tw"), L.T("set_fest_reg_jp"), L.T("set_fest_reg_kr"), L.T("set_fest_reg_us") };
            int rIdx = 0;
            for (int i = 0; i < regionKeys.Length; i++)
                if (string.Equals(fest.RegionOverride, regionKeys[i], StringComparison.OrdinalIgnoreCase)) { rIdx = i; break; }
            AddPillGroupRow(ctrlCard, L.T("set_fest_region_label"), regionNames, rIdx, delegate(int idx)
            {
                _host.UpdateFestivalRegion(regionKeys[idx]);
                RebuildActivePage();
            });

            int curDecorScale = FestivalEngine.NormalizeDecorScalePercent(fest.DecorScalePercent);
            AddLiveSliderWithPills(
                ctrlCard,
                L.T("set_fest_scale_label"),
                60,
                150,
                curDecorScale,
                "%",
                new int[] { 60, 80, 100, 125, 150 },
                delegate(int v) { _host.UpdateFestivalDecorScale(v, true); },
                delegate(int v) { _host.UpdateFestivalDecorScale(v, false); });
            ctrlCard.Children.Add(new TextBlock
            {
                Text = L.T("set_fest_scale_desc"),
                FontSize = 11.0,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, -2, 0, 2)
            });

            // Starry Day/Night phase card (Auto 06:00-18:00 / Force Day / Force Night)
            StackPanel starryCard = AddCard(L.T("set_starry_card"));
            string[] phaseKeys = new string[] { "auto", "day", "night" };
            string[] phaseLabels = new string[]
            {
                L.T("starry_mode_auto"),
                L.T("starry_mode_day"),
                L.T("starry_mode_night")
            };
            string curPhaseOv = StarryThemeRenderer.NormalizePhaseOverride(fest.StarryPhaseOverride);
            int pIdx = (curPhaseOv == "day") ? 1 : ((curPhaseOv == "night") ? 2 : 0);
            AddPillGroupRow(starryCard, L.T("set_starry_phase_label"), phaseLabels, pIdx, delegate(int idx)
            {
                if (!fest.Enabled || !StarryThemeRenderer.IsStarryKey(fest.Mode))
                {
                    _host.UpdateFestivalSettings(true, "starry");
                }
                _host.UpdateStarryPhaseOverride(phaseKeys[idx]);
                UpdateLivePreviewStrip(false);
                RebuildActivePage();
            });
            bool curIsDay = StarryThemeRenderer.ResolveIsDay(fest, DateTime.Now);
            starryCard.Children.Add(new TextBlock
            {
                Text = L.F("set_starry_phase_desc", L.T(curIsDay ? "starry_phase_day_full" : "starry_phase_night_full")),
                FontSize = 11.0,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

            // All 10 themes + Auto card grid
            StackPanel themeCard = AddCard(L.T("set_fest_pick_card"));
            WrapPanel grid = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };

            string[,] items = new string[,]
            {
                { "auto",            L.T("set_fest_tile_auto"),            "" },
                { "starry",          L.T("set_fest_tile_starry"),          "__starry__" },
                { "christmas",       L.T("set_fest_tile_christmas"),       "GlassDesk.fest.xmas_snowman.png" },
                { "spring_festival", L.T("set_fest_tile_spring_festival"), "GlassDesk.fest.sf_lantern.png" },
                { "new_year",        L.T("set_fest_tile_new_year"),        "GlassDesk.fest.ny_popper.png" },
                { "valentine",       L.T("set_fest_tile_valentine"),       "GlassDesk.fest.val_heart.png" },
                { "sakura",          L.T("set_fest_tile_sakura"),          "GlassDesk.fest.sakura_branch.png" },
                { "mid_autumn",      L.T("set_fest_tile_mid_autumn"),      "GlassDesk.fest.ma_rabbit.png" },
                { "halloween",       L.T("set_fest_tile_halloween"),       "GlassDesk.fest.hw_pumpkin.png" },
                { "naiwa",           L.T("set_fest_tile_naiwa"),           "GlassDesk.naiwa_cut_heart.png" },
                { "minecraft",       L.T("set_fest_tile_minecraft"),       "GlassDesk.fest.mc_creeper.png" }
            };

            for (int i = 0; i < items.GetLength(0); i++)
            {
                string key = items[i, 0];
                string label = items[i, 1];
                string spriteRes = items[i, 2];
                bool isSel = fest.Enabled && string.Equals(fest.Mode, key, StringComparison.OrdinalIgnoreCase);

                Border tile = new Border
                {
                    Width = 172,
                    Height = 52,
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = isSel ? AccentSoftBg : BgWindow,
                    BorderBrush = isSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(isSel ? 1.8 : 1.0)
                };
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (string.Equals(spriteRes, "__starry__", StringComparison.Ordinal))
                {
                    System.Windows.Controls.Image starIm = new System.Windows.Controls.Image
                    {
                        Source = StarryThemeRenderer.GetMiniEmblem(StarryThemeRenderer.IsCurrentDay(), false),
                        Width = 28,
                        Height = 28,
                        Stretch = Stretch.Uniform,
                        Margin = new Thickness(0, 0, 8, 0)
                    };
                    RenderOptions.SetBitmapScalingMode(starIm, BitmapScalingMode.HighQuality);
                    sp.Children.Add(starIm);
                }
                else if (!string.IsNullOrEmpty(spriteRes))
                {
                    BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(spriteRes);
                    if (bmp != null)
                    {
                        System.Windows.Controls.Image im = new System.Windows.Controls.Image
                        {
                            Source = bmp,
                            Width = 28,
                            Height = 28,
                            Stretch = Stretch.Uniform,
                            Margin = new Thickness(0, 0, 8, 0)
                        };
                        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                        sp.Children.Add(im);
                    }
                }
                else
                {
                    System.Windows.Shapes.Path autoIc = CreateLinearIcon(IconSparkle, isSel ? AccentBrush : TextSecondary, 18.0);
                    autoIc.Margin = new Thickness(4, 0, 10, 0);
                    sp.Children.Add(autoIc);
                }
                sp.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 11.8,
                    FontFamily = UiFont,
                    Foreground = isSel ? AccentBrush : TextPrimary,
                    FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 112
                });
                tile.Child = sp;
                tile.MouseLeftButtonUp += delegate
                {
                    _host.UpdateFestivalSettings(true, key);
                    RebuildActivePage();
                };
                grid.Children.Add(tile);
            }
            themeCard.Children.Add(grid);

            // Naiwa 8-clip soundboard
            StackPanel audioCard = AddCard(L.T("set_fest_audio_card"));
            Button rndBtn = CreateActionButton(L.T("set_fest_audio_rnd_btn"), true, IconPlay);
            rndBtn.HorizontalAlignment = HorizontalAlignment.Left;
            rndBtn.Margin = new Thickness(0, 0, 0, 8);
            rndBtn.Click += delegate { NaiwaAudioPlayer.PlayThunderLaugh(); };
            audioCard.Children.Add(rndBtn);

            bool isZh = L.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            WrapPanel clipWrap = new WrapPanel();
            for (int i = 0; i < NaiwaAudioPlayer.Clips.Length; i++)
            {
                int clipIdx = i;
                string clipText = isZh ? NaiwaAudioPlayer.Clips[i].Label : L.F("set_fest_clip_fmt", i + 1);
                Button cb = CreateActionButton(clipText, false, IconPlay);
                cb.Margin = new Thickness(0, 0, 6, 6);
                cb.Click += delegate { NaiwaAudioPlayer.PlayClipByIndex(clipIdx); };
                clipWrap.Children.Add(cb);
            }
            audioCard.Children.Add(clipWrap);
        }

        // ==================== PAGE 4: GENERAL, PERFORMANCE & AUTO-UPDATE ====================
        private void BuildGeneralPage()
        {
            if (_host.Config.Performance == null) _host.Config.Performance = PerformanceSettings.CreateDefault();
            if (_host.Config.Update == null) _host.Config.Update = UpdateSettings.CreateDefault();
            PerformanceSettings perf = _host.Config.Performance;
            UpdateSettings upd = _host.Config.Update;

            // Card 1: Performance & Frame Rate Limit (30 ~ 240 fps + Unlimited)
            StackPanel perfCard = AddCard(L.T("perf_card_title"));
            BuildFpsControl(perfCard, perf);
            AddToggleRow(
                perfCard,
                L.T("perf_smooth_title"),
                L.T("perf_smooth_desc"),
                perf.SmoothMode,
                delegate(bool v)
                {
                    _host.UpdatePerformanceSettings(perf.TargetFps, v, true);
                });

            // Card 2: Automatic Update (GitHub Releases + mirror fallback)
            StackPanel updCard = AddCard(L.T("upd_card_title"));
            AddToggleRow(
                updCard,
                L.T("upd_auto_title"),
                L.T("upd_auto_desc"),
                upd.AutoUpdateEnabled,
                delegate(bool v)
                {
                    _host.UpdateAutoUpdateSettings(v, upd.CheckIntervalHours, upd.UseMirrorFallback);
                });

            int[] intVals = new int[] { 24, 48, 168 };
            int curIntIdx = 0;
            if (upd.CheckIntervalHours >= 120) curIntIdx = 2;
            else if (upd.CheckIntervalHours >= 36) curIntIdx = 1;
            AddPillGroupRow(
                updCard,
                L.T("upd_interval_label"),
                new string[] { L.T("upd_int_24"), L.T("upd_int_48"), L.T("upd_int_168") },
                curIntIdx,
                delegate(int idx)
                {
                    _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, intVals[idx], upd.UseMirrorFallback);
                });

            AddToggleRow(
                updCard,
                L.T("upd_mirror_title"),
                L.T("upd_mirror_desc"),
                upd.UseMirrorFallback,
                delegate(bool v)
                {
                    _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, upd.CheckIntervalHours, v);
                });

            _updMetaText = new TextBlock
            {
                FontSize = 11.5,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                Margin = new Thickness(0, 4, 0, 4)
            };
            updCard.Children.Add(_updMetaText);

            _updStatusText = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                FontFamily = UiFont,
                Foreground = AccentBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            updCard.Children.Add(_updStatusText);

            _updCheckBtn = CreateActionButton(L.T("upd_btn_check"), true, IconRefresh);
            _updCheckBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _updCheckBtn.Margin = new Thickness(0, 2, 0, 0);
            _updCheckBtn.Click += delegate
            {
                if (_host.Updater != null) _host.Updater.CheckNowAsync(true);
                RefreshUpdaterControls();
            };
            updCard.Children.Add(_updCheckBtn);
            RefreshUpdaterControls();

            // Card 3: Language
            StackPanel langCard = AddCard(L.T("set_gen_lang_card"));
            WrapPanel langGrid = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            for (int i = 0; i < L.Languages.Length; i++)
            {
                LanguageDef ld = L.Languages[i];
                bool isSel = string.Equals(L.CurrentLanguage, ld.Code, StringComparison.OrdinalIgnoreCase);
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 7, 12, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = isSel ? AccentBrush : BgWindow,
                    BorderBrush = isSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(1)
                };
                chip.Child = new TextBlock
                {
                    Text = ld.NativeName,
                    FontSize = 12,
                    FontFamily = UiFont,
                    Foreground = isSel ? MediaBrushes.White : TextPrimary,
                    FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Normal
                };
                string code = ld.Code;
                chip.MouseLeftButtonUp += delegate
                {
                    _host.ChangeLanguage(code);
                    RefreshFromExternalChange();
                };
                langGrid.Children.Add(chip);
            }
            langCard.Children.Add(langGrid);

            StackPanel sysCard = AddCard(L.T("set_gen_sys_card"));
            AddToggleRow(sysCard, L.T("set_gen_startup_title"), L.T("set_gen_startup_desc"), StartupHelper.IsEnabled(), delegate(bool v)
            {
                StartupHelper.SetEnabled(v);
            });

            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Button resetPosBtn = CreateActionButton(L.T("set_gen_reset_pos_btn"), false, IconTarget);
            resetPosBtn.Margin = new Thickness(0, 0, 8, 6);
            resetPosBtn.Click += delegate { _host.ResetAllPositions(); };
            actions.Children.Add(resetPosBtn);

            Button resetDefBtn = CreateActionButton(L.T("settings_reset_defaults"), false, IconReset);
            resetDefBtn.Margin = new Thickness(0, 0, 8, 6);
            resetDefBtn.Click += delegate
            {
                if (MessageBox.Show(L.T("set_gen_reset_confirm_msg"), L.T("set_gen_reset_confirm_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _host.ResetPreferencesToDefaults();
                    RefreshFromExternalChange();
                }
            };
            actions.Children.Add(resetDefBtn);
            sysCard.Children.Add(actions);

            TextBlock credit = new TextBlock
            {
                Text = L.F("set_gen_credit", AppInfo.ShortVersion),
                FontSize = 10.5,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("set_gen_credit_tip")
            };
            credit.MouseLeftButtonUp += delegate
            {
                try { System.Diagnostics.Process.Start("https://icons8.com"); } catch { }
            };
            sysCard.Children.Add(credit);
        }

        private void BuildFpsControl(StackPanel parent, PerformanceSettings perf)
        {
            const int UnlimitedSliderVal = 250;
            int initSliderVal = (perf.TargetFps <= 0) ? UnlimitedSliderVal : Math.Max(30, Math.Min(240, perf.TargetFps));

            StackPanel block = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock
            {
                Text = L.T("perf_fps_label"),
                FontSize = 12.5,
                FontFamily = UiFont,
                Foreground = TextPrimary
            });

            TextBlock valText = new TextBlock
            {
                Text = (perf.TargetFps <= 0) ? L.T("perf_fps_unlimited_long") : (perf.TargetFps + " fps"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush
            };
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = 30,
                Maximum = UnlimitedSliderVal,
                Value = initSliderVal,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 0, 0, 7)
            };

            int[] presetVals = new int[] { 30, 60, 90, 120, 144, 240, 0 };
            Border[] chips = new Border[presetVals.Length];
            TextBlock[] chipLabels = new TextBlock[presetVals.Length];

            Action<int> syncChipHighlights = delegate(int activeFps)
            {
                for (int i = 0; i < presetVals.Length; i++)
                {
                    bool sel = (presetVals[i] == activeFps);
                    chips[i].Background = sel ? AccentBrush : BgWindow;
                    chips[i].BorderBrush = sel ? AccentBrush : BorderSubtle;
                    chipLabels[i].Foreground = sel ? MediaBrushes.White : TextPrimary;
                    chipLabels[i].FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
                }
            };

            WrapPanel pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            for (int i = 0; i < presetVals.Length; i++)
            {
                int pv = presetVals[i];
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 6, 4),
                    Background = BgWindow,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                TextBlock ct = new TextBlock
                {
                    Text = (pv <= 0) ? L.T("perf_fps_unlimited") : (pv + " fps"),
                    FontSize = 11.2,
                    FontFamily = UiFont,
                    Foreground = TextPrimary
                };
                chip.Child = ct;
                chip.MouseLeftButtonUp += delegate
                {
                    slider.Value = (pv <= 0) ? UnlimitedSliderVal : pv;
                };
                chips[i] = chip;
                chipLabels[i] = ct;
                pills.Children.Add(chip);
            }
            syncChipHighlights(perf.TargetFps);

            slider.ValueChanged += delegate
            {
                int raw = (int)Math.Round(slider.Value);
                // Any drag into top snap zone (>240) activates Unlimited mode (TargetFps = 0)
                int effectiveFps = (raw > 240) ? 0 : Math.Max(30, raw);
                valText.Text = (effectiveFps <= 0) ? L.T("perf_fps_unlimited_long") : (effectiveFps + " fps");
                syncChipHighlights(effectiveFps);
                ScheduleSliderUpdate(
                    delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, true); },
                    delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, true); });
            };

            block.Children.Add(slider);
            block.Children.Add(pills);
            block.Children.Add(new TextBlock
            {
                Text = L.T("perf_fps_desc"),
                FontSize = 11,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            parent.Children.Add(block);
        }

        // ==================== REUSABLE FLUENT UI BUILDERS ====================

        private StackPanel AddCard(string title)
        {
            Border card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 14)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextPrimary,
                Margin = new Thickness(0, 0, 0, 10)
            });
            card.Child = sp;
            _contentHost.Children.Add(card);
            return sp;
        }

        private void AddToggleRow(StackPanel parent, string label, string desc, bool initial, Action<bool> onChanged)
        {
            Grid row = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(new TextBlock { Text = label, FontSize = 12.5, FontFamily = UiFont, Foreground = TextPrimary });
            if (!string.IsNullOrEmpty(desc))
            {
                left.Children.Add(new TextBlock { Text = desc, FontSize = 11, FontFamily = UiFont, Foreground = TextSecondary, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            }
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            bool state = initial;
            Border track = new Border
            {
                Width = 44, Height = 24, CornerRadius = new CornerRadius(12),
                Background = state ? AccentBrush : ToggleOffBg,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            Border thumb = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
                Background = MediaBrushes.White,
                HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0)
            };
            track.Child = thumb;
            track.MouseLeftButtonUp += delegate
            {
                state = !state;
                track.Background = state ? AccentBrush : ToggleOffBg;
                thumb.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                onChanged(state);
            };
            Grid.SetColumn(track, 1);
            row.Children.Add(track);
            parent.Children.Add(row);
        }

        private void AddPillGroupRow(StackPanel parent, string label, string[] options, int selectedIdx, Action<int> onSelected)
        {
            StackPanel block = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            block.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                FontFamily = UiFont,
                Foreground = TextPrimary,
                Margin = new Thickness(0, 0, 0, 6)
            });

            WrapPanel wrap = new WrapPanel();
            Border[] pills = new Border[options.Length];
            TextBlock[] texts = new TextBlock[options.Length];
            int cur = selectedIdx;

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                bool active = (i == cur);
                Border b = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, 7, 6),
                    Cursor = Cursors.Hand,
                    Background = active ? AccentBrush : BgWindow,
                    BorderBrush = active ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(1)
                };
                TextBlock t = new TextBlock
                {
                    Text = options[i],
                    FontSize = 12,
                    FontFamily = UiFont,
                    Foreground = active ? MediaBrushes.White : TextPrimary,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                };
                b.Child = t;
                b.MouseLeftButtonUp += delegate
                {
                    cur = idx;
                    for (int k = 0; k < pills.Length; k++)
                    {
                        bool sel = (k == cur);
                        pills[k].Background = sel ? AccentBrush : BgWindow;
                        pills[k].BorderBrush = sel ? AccentBrush : BorderSubtle;
                        texts[k].Foreground = sel ? MediaBrushes.White : TextPrimary;
                        texts[k].FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                    onSelected(idx);
                };
                pills[i] = b;
                texts[i] = t;
                wrap.Children.Add(b);
            }
            block.Children.Add(wrap);
            parent.Children.Add(block);
        }

        private void AddLiveSliderWithPills(
            StackPanel parent,
            string label,
            int minVal,
            int maxVal,
            int initVal,
            string unit,
            int[] quickValues,
            Action<int> onChanged)
        {
            AddLiveSliderWithPills(parent, label, minVal, maxVal, initVal, unit, quickValues, onChanged, onChanged);
        }

        private void AddLiveSliderWithPills(
            StackPanel parent,
            string label,
            int minVal,
            int maxVal,
            int initVal,
            string unit,
            int[] quickValues,
            Action<int> onDraftChanged,
            Action<int> onCommitFinal)
        {
            StackPanel block = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock { Text = label, FontSize = 12.5, FontFamily = UiFont, Foreground = TextPrimary });

            TextBlock valText = new TextBlock
            {
                Text = initVal + unit,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush
            };
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = minVal,
                Maximum = maxVal,
                Value = Math.Max(minVal, Math.Min(maxVal, initVal)),
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 0, 0, 6)
            };
            bool suppressCoalesce = false;
            slider.ValueChanged += delegate
            {
                int v = (int)Math.Round(slider.Value);
                valText.Text = v + unit;
                if (suppressCoalesce)
                {
                    if (onCommitFinal != null) onCommitFinal(v);
                    return;
                }
                ScheduleSliderUpdate(
                    delegate { if (onDraftChanged != null) onDraftChanged(v); },
                    delegate { if (onCommitFinal != null) onCommitFinal(v); });
            };
            slider.PreviewMouseLeftButtonUp += delegate
            {
                if (_pendingSliderCommit != null)
                {
                    if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
                    FlushPendingSliderCommit();
                }
            };
            block.Children.Add(slider);

            if (quickValues != null && quickValues.Length > 0)
            {
                WrapPanel pills = new WrapPanel();
                for (int i = 0; i < quickValues.Length; i++)
                {
                    int qv = quickValues[i];
                    Border chip = new Border
                    {
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(9, 3, 9, 3),
                        Margin = new Thickness(0, 0, 6, 4),
                        Background = BgWindow,
                        BorderBrush = BorderSubtle,
                        BorderThickness = new Thickness(1),
                        Cursor = Cursors.Hand
                    };
                    chip.Child = new TextBlock { Text = qv + unit, FontSize = 11, FontFamily = UiFont, Foreground = TextPrimary };
                    chip.MouseLeftButtonUp += delegate
                    {
                        suppressCoalesce = true;
                        try
                        {
                            if ((int)Math.Round(slider.Value) == qv)
                            {
                                if (onCommitFinal != null) onCommitFinal(qv);
                            }
                            else
                            {
                                slider.Value = qv;
                            }
                        }
                        finally
                        {
                            suppressCoalesce = false;
                        }
                    };
                    pills.Children.Add(chip);
                }
                block.Children.Add(pills);
            }

            parent.Children.Add(block);
        }

        private static ControlTemplate _roundedBtnTemplate;

        private static ControlTemplate GetRoundedButtonTemplate()
        {
            if (_roundedBtnTemplate != null) return _roundedBtnTemplate;
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            tpl.Seal();
            _roundedBtnTemplate = tpl;
            return tpl;
        }

        private static void SetActionButtonLabel(Button btn, string text)
        {
            if (btn == null) return;
            TextBlock tb = btn.Tag as TextBlock;
            if (tb != null) tb.Text = text;
            else btn.Content = text;
        }

        private Button CreateActionButton(string text, bool primary)
        {
            return CreateActionButton(text, primary, null);
        }

        private Button CreateActionButton(string text, bool primary, string iconPathData)
        {
            MediaBrush restBg = primary ? AccentBrush : BgWindow;
            MediaBrush hoverBg = primary ? AccentHoverBrush : SecondaryHoverBrush;
            MediaBrush fg = primary ? MediaBrushes.White : TextPrimary;

            TextBlock lbl = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontFamily = UiFont,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            };

            object content;
            if (!string.IsNullOrEmpty(iconPathData))
            {
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                System.Windows.Shapes.Path ic = CreateLinearIcon(iconPathData, fg, 13.0);
                ic.Margin = new Thickness(0, 0, 6.5, 0);
                row.Children.Add(ic);
                row.Children.Add(lbl);
                content = row;
            }
            else
            {
                content = lbl;
            }

            Button btn = new Button
            {
                Content = content,
                Tag = lbl,
                Template = GetRoundedButtonTemplate(),
                Padding = new Thickness(13, 6.5, 13, 6.5),
                Background = restBg,
                Foreground = fg,
                BorderBrush = primary ? AccentBrush : BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.MouseEnter += delegate { if (btn.IsEnabled) btn.Background = hoverBg; };
            btn.MouseLeave += delegate { btn.Background = restBg; };
            return btn;
        }
    }
}
