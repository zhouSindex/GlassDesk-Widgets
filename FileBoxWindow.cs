using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal class StoredEntry
    {
        public string FullPath { get; set; }
        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public DateTime LastWriteTime { get; set; }
        public long FileSize { get; set; }
    }

    public class FileBoxWindow : Window
    {
        private const double BoxWidth = 304.0;
        private const double BoxHeight = 338.0;

        private GlassDeskHost _host;
        private GlassDeskConfig _config;
        private FileBoxSettings _boxCfg;
        private HwndSource _hwndSource;
        private IntPtr _hwnd;

        private Border _outerGlassBorder;
        private Grid _rootGrid;
        private Border _headerBar;
        private TextBlock _titleLabel;
        private Border _badgePill;
        private TextBlock _countBadge;
        private ScrollViewer _scrollViewer;
        private UniformGrid _gridPanel;
        private Border _dropOverlay;
        private TextBlock _dropHintText;
        private StackPanel _emptyPanel;
        private TextBlock _emptyIconLbl;
        private TextBlock _emptyLine1Lbl;
        private TextBlock _emptyLine2Lbl;

        private List<StoredEntry> _entries = new List<StoredEntry>();
        private List<TextBlock> _tileLabels = new List<TextBlock>();
        private List<TextBlock> _headerBtnLabels = new List<TextBlock>();
        private Dictionary<string, BitmapSource> _iconCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        private string _selectedPath = null;
        private Border _selectedTileBorder = null;
        private MediaBrush _currentAccentBrush;
        private MediaPoint _dragStartPoint;
        private bool _isPotentialDragOut = false;
        private StoredEntry _dragOutEntry = null;

        private FileSystemWatcher _watcher;
        private DispatcherTimer _reloadDebounceTimer;
        private DispatcherTimer _zOrderTimer;
        private bool _isContextMenuOpen = false;
        private bool _allowClose = false;
        private SolidColorBrush _livePreviewBgBrush;
        private SolidColorBrush _livePreviewBorderBrush;
        private bool _inLivePreview = false;
        private bool _inLiveBorderPreview = false;
        private int _lastPreviewDarkFlag = -1;

        private double _targetScrollY = 0;
        private double _currentScrollY = 0;
        private bool _isSmoothScrolling = false;
        private Stopwatch _stopwatch = new Stopwatch();
        private double _lastFrameTime = 0;

        public FileBoxWindow(GlassDeskHost host)
        {
            _host = host;
            _config = host.Config;
            _boxCfg = _config.FileBox;

            Title = "琉璃桌面 · 文件收纳箱";
            Width = BoxWidth;
            Height = BoxHeight;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = false;
            Background = MediaBrushes.Transparent;
            AllowDrop = true;
            Topmost = !_boxCfg.PinToDesktop;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.GlassFrameThickness = new Thickness(-1);
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            WindowChrome.SetWindowChrome(this, chrome);

            BuildUI();
            PositionWindow();
            SetupWatcher();

            SourceInitialized += OnWindowSourceInitialized;
            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            PreviewDragEnter += OnBoxDragEnter;
            PreviewDragOver += OnBoxDragOver;
            PreviewDragLeave += OnBoxDragLeave;
            PreviewDrop += OnBoxDrop;
            MouseRightButtonUp += OnBoxRightClick;
            LocationChanged += OnBoxLocationChanged;
        }

        private Border _newFolderBtn;
        private Border _menuBtn;
        private Border _closeBtn;

        public void ApplyLanguage()
        {
            Title = L.T("box_title");
            if (_titleLabel != null) _titleLabel.Text = L.T("box_title");
            if (_headerBar != null) _headerBar.ToolTip = L.T("box_header_tip");
            if (_emptyLine1Lbl != null) _emptyLine1Lbl.Text = L.T("box_empty_1");
            if (_emptyLine2Lbl != null) _emptyLine2Lbl.Text = L.T("box_empty_2");
            if (_newFolderBtn != null) _newFolderBtn.ToolTip = L.T("box_btn_new_folder");
            if (_menuBtn != null) _menuBtn.ToolTip = L.T("box_btn_menu");
            if (_closeBtn != null) _closeBtn.ToolTip = L.T("box_btn_close");
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        private ThemeSettings ActiveTheme
        {
            get { return _config.GlobalTheme.SyncAll ? _config.GlobalTheme : _boxCfg.LocalTheme; }
        }

        private void BuildUI()
        {
            _outerGlassBorder = new Border();
            _outerGlassBorder.CornerRadius = new CornerRadius(10);
            _outerGlassBorder.BorderThickness = new Thickness(1);
            _outerGlassBorder.ClipToBounds = true;

            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _headerBar = new Border();
            _headerBar.BorderThickness = new Thickness(0, 0, 0, 1);
            _headerBar.Padding = new Thickness(12, 0, 8, 0);
            _headerBar.Cursor = _boxCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
            _headerBar.ToolTip = "按住标题栏可自由拖动位置（右键可锁定或归位）";
            _headerBar.MouseLeftButtonDown += OnHeaderMouseDown;

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _titleLabel = new TextBlock
            {
                Text = "文件收纳箱",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                VerticalAlignment = VerticalAlignment.Center
            };
            titleLeft.Children.Add(_titleLabel);

            _badgePill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countBadge = new TextBlock
            {
                Text = "0",
                FontSize = 10.5,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI")
            };
            _badgePill.Child = _countBadge;
            titleLeft.Children.Add(_badgePill);

            Grid.SetColumn(titleLeft, 0);
            headerGrid.Children.Add(titleLeft);

            StackPanel headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _newFolderBtn = CreateHeaderIconButton("+", L.T("box_btn_new_folder"), delegate { CreateNewFolderPrompt(); }, false);
            _menuBtn = CreateHeaderIconButton("···", L.T("box_btn_menu"), delegate { ShowContextMenu(null); }, false);
            _menuBtn.Margin = new Thickness(3, 0, 0, 0);
            _closeBtn = CreateHeaderIconButton("×", L.T("box_btn_close"), delegate { _host.SetFileBoxVisible(false); }, true);
            _closeBtn.Margin = new Thickness(3, 0, 0, 0);

            headerActions.Children.Add(_newFolderBtn);
            headerActions.Children.Add(_menuBtn);
            headerActions.Children.Add(_closeBtn);
            Grid.SetColumn(headerActions, 1);
            headerGrid.Children.Add(headerActions);

            _headerBar.Child = headerGrid;
            Grid.SetRow(_headerBar, 0);
            _rootGrid.Children.Add(_headerBar);

            Grid bodyHost = new Grid { Background = MediaBrushes.Transparent };
            bodyHost.MouseLeftButtonDown += OnHeaderMouseDown;

            _scrollViewer = new ScrollViewer();
            _scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _scrollViewer.PanningMode = PanningMode.VerticalOnly;
            _scrollViewer.Padding = new Thickness(7, 6, 4, 6);
            _scrollViewer.Background = MediaBrushes.Transparent;
            _scrollViewer.PreviewMouseWheel += OnScrollPreviewMouseWheel;
            _scrollViewer.ScrollChanged += OnScrollViewerScrollChanged;
            ApplyThinScrollBarStyle(_scrollViewer);

            _gridPanel = new UniformGrid();
            _gridPanel.Columns = 3;
            _gridPanel.VerticalAlignment = VerticalAlignment.Top;
            _gridPanel.Background = MediaBrushes.Transparent;
            _scrollViewer.Content = _gridPanel;
            bodyHost.Children.Add(_scrollViewer);

            _emptyPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _emptyIconLbl = new TextBlock
            {
                Text = "＋",
                FontSize = 26,
                FontWeight = FontWeights.Light,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _emptyLine1Lbl = new TextBlock
            {
                Text = "把桌面文件或文件夹拖进来",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _emptyLine2Lbl = new TextBlock
            {
                Text = "3×3 宫格收纳 · 滚轮上下翻找",
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            _emptyPanel.Children.Add(_emptyIconLbl);
            _emptyPanel.Children.Add(_emptyLine1Lbl);
            _emptyPanel.Children.Add(_emptyLine2Lbl);
            bodyHost.Children.Add(_emptyPanel);

            Grid.SetRow(bodyHost, 1);
            _rootGrid.Children.Add(bodyHost);

            _dropOverlay = new Border();
            _dropOverlay.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(230, 255, 255, 255));
            _dropOverlay.BorderThickness = new Thickness(2);
            _dropOverlay.CornerRadius = new CornerRadius(8);
            _dropOverlay.Margin = new Thickness(6);
            _dropOverlay.Visibility = Visibility.Collapsed;
            _dropOverlay.IsHitTestVisible = false;

            _dropHintText = new TextBlock
            {
                Text = "松开移入收纳箱",
                Foreground = MediaBrushes.White,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dropOverlay.Child = _dropHintText;
            Grid.SetRowSpan(_dropOverlay, 2);
            _rootGrid.Children.Add(_dropOverlay);

            _outerGlassBorder.Child = _rootGrid;
            Content = _outerGlassBorder;
        }

        private Border CreateHeaderIconButton(string text, string tooltip, Action onClick, bool isDangerHover)
        {
            Border btn = new Border
            {
                Width = 23,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                Cursor = Cursors.Hand,
                ToolTip = tooltip
            };
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = isDangerHover ? 14 : 13,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            btn.Child = tb;
            _headerBtnLabels.Add(tb);

            btn.MouseEnter += delegate
            {
                btn.Background = isDangerHover
                    ? new SolidColorBrush(MediaColor.FromArgb(145, 232, 92, 102))
                    : new SolidColorBrush(MediaColor.FromArgb(100, 255, 255, 255));
            };
            btn.MouseLeave += delegate { btn.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)); };
            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            btn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; onClick(); };
            return btn;
        }

        private void ApplyThinScrollBarStyle(ScrollViewer sv)
        {
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='Width' Value='5'/>" +
                "<Setter Property='MinWidth' Value='5'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Grid Background='Transparent' Margin='0,4,2,4'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border CornerRadius='2.5' Background='#78706880'/>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";

            try
            {
                Style sbStyle = XamlReader.Parse(xaml) as Style;
                if (sbStyle != null) sv.Resources.Add(typeof(ScrollBar), sbStyle);
            }
            catch
            {
            }
        }

        private void PositionWindow()
        {
            Rect workArea = SystemParameters.WorkArea;
            if (_boxCfg.Left < -90000 || _boxCfg.Top < -90000)
            {
                Left = workArea.Right - Width - 18.0;
                Top = workArea.Top + 14.0;
            }
            else
            {
                double maxLeft = workArea.Right - 60;
                double minLeft = workArea.Left - Width + 60;
                double maxTop = workArea.Bottom - 60;
                double minTop = workArea.Top;

                Left = Math.Max(minLeft, Math.Min(maxLeft, _boxCfg.Left));
                Top = Math.Max(minTop, Math.Min(maxTop, _boxCfg.Top));
            }
        }

        public void SnapToTopRight()
        {
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 18.0;
            Top = workArea.Top + 14.0;
            _boxCfg.Left = Left;
            _boxCfg.Top = Top;
            AppDataStore.Save(_config);
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null)
            {
                if (_hwndSource.CompositionTarget != null)
                {
                    _hwndSource.CompositionTarget.BackgroundColor = MediaColor.FromArgb(0, 0, 0, 0);
                }
                _hwndSource.AddHook(WndProc);
            }

            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

            ApplyTheme();
            ApplyPinMode();
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            ReloadItems();
            ApplyTheme();
            ApplyPinMode();

            _stopwatch.Start();
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnCompositionRendering;

            _zOrderTimer = new DispatcherTimer();
            _zOrderTimer.Interval = TimeSpan.FromMilliseconds(900);
            _zOrderTimer.Tick += delegate
            {
                if (IsVisible && _boxCfg.PinToDesktop && !_isContextMenuOpen && _hwnd != IntPtr.Zero)
                {
                    IntPtr targetAfter;
                    if (NativeMethods.NeedsDesktopZOrderFix(_hwnd, out targetAfter))
                    {
                        NativeMethods.SetWindowPos(
                            _hwnd, targetAfter, 0, 0, 0, 0,
                            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                    }
                }
            };
            _zOrderTimer.Start();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (_zOrderTimer != null)
            {
                _zOrderTimer.Stop();
                _zOrderTimer = null;
            }
            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
                _watcher = null;
            }
            CompositionTarget.Rendering -= OnCompositionRendering;
            _boxCfg.Left = Left;
            _boxCfg.Top = Top;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _boxCfg.PinToDesktop)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0)
                {
                    IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                    IntPtr insertAfter = (defHost != IntPtr.Zero)
                        ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                        : NativeMethods.HWND_NOTOPMOST;
                    if (insertAfter == _hwnd || insertAfter == IntPtr.Zero)
                    {
                        pos.flags |= NativeMethods.SWP_NOZORDER;
                    }
                    else
                    {
                        pos.hwndInsertAfter = insertAfter;
                    }
                    Marshal.StructureToPtr(pos, lParam, true);
                }
            }
            else if (msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE) handled = true;
            }
            return IntPtr.Zero;
        }

        public void ApplyTheme()
        {
            ThemeSettings active = ActiveTheme;
            ResolvedGlassStyle style = ThemeEngine.Resolve(active);
            _currentAccentBrush = style.AccentSolidBrush;

            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            if (isFeather)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(0);
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, Height, 44.0, style.R, style.G, style.B, active.FrostLevel, active.FeatherBlend);
            }
            else
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(10);
                _outerGlassBorder.Background = style.OuterBackground;
            }
            _outerGlassBorder.BorderBrush = style.OuterBorderBrush;
            _outerGlassBorder.BorderThickness = style.OuterBorderThickness;

            _headerBar.Background = isFeather ? MediaBrushes.Transparent : style.HeaderBgBrush;
            _headerBar.BorderBrush = isFeather ? MediaBrushes.Transparent : style.HeaderBorderBrush;
            _badgePill.Background = style.BadgeBgBrush;
            _dropOverlay.Background = style.DropOverlayBgBrush;

            _titleLabel.Foreground = style.PrimaryTextBrush;
            _countBadge.Foreground = style.SecondaryTextBrush;
            if (_emptyIconLbl != null) _emptyIconLbl.Foreground = style.SecondaryTextBrush;
            if (_emptyLine1Lbl != null) _emptyLine1Lbl.Foreground = style.PrimaryTextBrush;
            if (_emptyLine2Lbl != null) _emptyLine2Lbl.Foreground = style.SecondaryTextBrush;

            for (int i = 0; i < _headerBtnLabels.Count; i++) _headerBtnLabels[i].Foreground = style.PrimaryTextBrush;
            for (int i = 0; i < _tileLabels.Count; i++) _tileLabels[i].Foreground = style.PrimaryTextBrush;
            if (_selectedTileBorder != null) ApplySelectedVisual(_selectedTileBorder, true);

            if (_hwnd != IntPtr.Zero)
            {
                if (style.IsTransparentMode)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, style.UseDwmRoundCorner, NativeMethods.DWMWA_COLOR_NONE);
                }
                else
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND, style.DwmAbgrColor, style.UseDwmRoundCorner, style.DwmBorderBgr);
                }
            }
        }

        public void BeginLiveBorderPreview()
        {
            if (_inLiveBorderPreview) return;
            _inLiveBorderPreview = true;
            if (_livePreviewBorderBrush == null) _livePreviewBorderBrush = new SolidColorBrush(Colors.White);
            _outerGlassBorder.BorderThickness = new Thickness(1.5);
            _outerGlassBorder.BorderBrush = _livePreviewBorderBrush;
            if (_hwnd != IntPtr.Zero)
            {
                // Disable DWM outer edge briefly during hover drag so pure WPF GPU border previews at 60fps
                uint none = NativeMethods.DWMWA_COLOR_NONE;
                try { NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref none, sizeof(uint)); } catch { }
            }
        }

        public void UpdateLiveBorderPreview(byte r, byte g, byte b)
        {
            if (!_inLiveBorderPreview) BeginLiveBorderPreview();
            _livePreviewBorderBrush.Color = MediaColor.FromArgb(230, r, g, b);
        }

        public void EndLiveBorderPreview()
        {
            if (!_inLiveBorderPreview) return;
            _inLiveBorderPreview = false;
            ApplyTheme();
        }

        public void BeginLiveColorPreview()
        {
            if (_inLivePreview) return;
            _inLivePreview = true;
            _lastPreviewDarkFlag = -1;

            ThemeSettings t = ActiveTheme;
            bool isNone = string.Equals(t.FrostLevel, "none", StringComparison.OrdinalIgnoreCase);
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            if (!isNone && !isFeather && _hwnd != IntPtr.Zero)
            {
                // Single DWM call for neutral acrylic blur; every hover/drag color frame runs zero-cost in WPF GPU
                NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND, 0x01808080, true, 0x00E4DCE8);
            }
            if (!isFeather)
            {
                if (_livePreviewBgBrush == null)
                {
                    _livePreviewBgBrush = new SolidColorBrush(Colors.Transparent);
                }
                _outerGlassBorder.Background = _livePreviewBgBrush;
            }
        }

        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark)
        {
            if (!_inLivePreview) BeginLiveColorPreview();
            ThemeSettings t = ActiveTheme;
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            if (isFeather)
            {
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, Height, 44.0, r, g, b, t.FrostLevel, t.FeatherBlend);
            }
            else
            {
                _livePreviewBgBrush.Color = MediaColor.FromArgb(previewAlpha, r, g, b);
            }

            int darkFlag = isDark ? 1 : 0;
            if (darkFlag != _lastPreviewDarkFlag)
            {
                _lastPreviewDarkFlag = darkFlag;
                MediaBrush fg = isDark
                    ? new SolidColorBrush(MediaColor.FromArgb(245, 250, 250, 255))
                    : new SolidColorBrush(MediaColor.FromArgb(242, 34, 24, 48));
                fg.Freeze();
                _titleLabel.Foreground = fg;
                for (int i = 0; i < _headerBtnLabels.Count; i++) _headerBtnLabels[i].Foreground = fg;
                for (int i = 0; i < _tileLabels.Count; i++) _tileLabels[i].Foreground = fg;
            }
        }

        public void EndLiveColorPreview()
        {
            if (!_inLivePreview) return;
            _inLivePreview = false;
            _lastPreviewDarkFlag = -1;
            ApplyTheme();
        }

        public void ApplyPinMode()
        {
            if (_hwnd == IntPtr.Zero) return;

            if (_boxCfg.PinToDesktop)
            {
                Topmost = false;
                IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                IntPtr insertAfter = (defHost != IntPtr.Zero)
                    ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                    : NativeMethods.HWND_NOTOPMOST;
                if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) insertAfter = NativeMethods.HWND_NOTOPMOST;
                NativeMethods.SetWindowPos(
                    _hwnd, insertAfter, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
            else
            {
                Topmost = true;
                NativeMethods.SetWindowPos(
                    _hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private void SetupWatcher()
        {
            _reloadDebounceTimer = new DispatcherTimer();
            _reloadDebounceTimer.Interval = TimeSpan.FromMilliseconds(220);
            _reloadDebounceTimer.Tick += delegate { _reloadDebounceTimer.Stop(); ReloadItems(); };

            try
            {
                AppDataStore.EnsureDirectory(_boxCfg.StoragePath);
                _watcher = new FileSystemWatcher(_boxCfg.StoragePath);
                _watcher.IncludeSubdirectories = false;
                _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
                FileSystemEventHandler onFs = delegate { ScheduleReload(); };
                RenamedEventHandler onRen = delegate { ScheduleReload(); };
                _watcher.Created += onFs;
                _watcher.Deleted += onFs;
                _watcher.Renamed += onRen;
                _watcher.EnableRaisingEvents = true;
            }
            catch
            {
            }
        }

        private void ScheduleReload()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _reloadDebounceTimer.Stop();
                _reloadDebounceTimer.Start();
            }));
        }

        public void ReloadItems()
        {
            AppDataStore.EnsureDirectory(_boxCfg.StoragePath);
            List<StoredEntry> list = new List<StoredEntry>();

            try
            {
                DirectoryInfo root = new DirectoryInfo(_boxCfg.StoragePath);
                DirectoryInfo[] dirs = root.GetDirectories();
                for (int i = 0; i < dirs.Length; i++)
                {
                    if ((dirs[i].Attributes & FileAttributes.Hidden) != 0) continue;
                    list.Add(new StoredEntry
                    {
                        FullPath = dirs[i].FullName,
                        Name = dirs[i].Name,
                        IsDirectory = true,
                        LastWriteTime = dirs[i].LastWriteTime
                    });
                }

                FileInfo[] files = root.GetFiles();
                for (int i = 0; i < files.Length; i++)
                {
                    if ((files[i].Attributes & FileAttributes.Hidden) != 0) continue;
                    if (string.Equals(files[i].Name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new StoredEntry
                    {
                        FullPath = files[i].FullName,
                        Name = files[i].Name,
                        IsDirectory = false,
                        LastWriteTime = files[i].LastWriteTime,
                        FileSize = files[i].Length
                    });
                }
            }
            catch
            {
            }

            string mode = _boxCfg.SortMode ?? "folders_recent";
            list.Sort(delegate(StoredEntry a, StoredEntry b)
            {
                if (mode == "name")
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    return StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
                }
                else if (mode == "recent")
                {
                    return b.LastWriteTime.CompareTo(a.LastWriteTime);
                }
                else
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    return b.LastWriteTime.CompareTo(a.LastWriteTime);
                }
            });

            _entries = list;
            _countBadge.Text = _entries.Count.ToString();

            _gridPanel.Children.Clear();
            _tileLabels.Clear();
            _selectedTileBorder = null;

            if (_entries.Count == 0)
            {
                _emptyPanel.Visibility = Visibility.Visible;
                return;
            }

            _emptyPanel.Visibility = Visibility.Collapsed;
            ResolvedGlassStyle curStyle = ThemeEngine.Resolve(ActiveTheme);

            for (int i = 0; i < _entries.Count; i++)
            {
                _gridPanel.Children.Add(CreateTileVisual(_entries[i], curStyle.PrimaryTextBrush));
            }
        }

        private BitmapSource GetCachedIcon(StoredEntry entry)
        {
            string key = entry.FullPath + "|" + entry.LastWriteTime.Ticks;
            BitmapSource cached;
            if (_iconCache.TryGetValue(key, out cached)) return cached;
            BitmapSource bmp = NativeMethods.ExtractVisual(entry.FullPath, 96, entry.IsDirectory, entry.IsDirectory);
            if (_iconCache.Count > 250) _iconCache.Clear();
            _iconCache[key] = bmp;
            return bmp;
        }

        private UIElement CreateTileVisual(StoredEntry entry, MediaBrush labelFg)
        {
            Border tile = new Border
            {
                Height = 92,
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = entry.IsDirectory
                    ? (entry.Name + "\n文件夹 · 修改于 " + entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + "\n双击打开 · 按住可拖出")
                    : (entry.Name + "\n" + FormatFileSize(entry.FileSize) + " · 修改于 " + entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + "\n双击打开 · 按住可拖出")
            };

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 4, 3, 2)
            };

            MediaImage img = new MediaImage
            {
                Width = 44,
                Height = 44,
                Margin = new Thickness(0, 2, 0, 4),
                Source = GetCachedIcon(entry),
                RenderTransformOrigin = new MediaPoint(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ScaleTransform scale = new ScaleTransform(1.0, 1.0);
            img.RenderTransform = scale;
            sp.Children.Add(img);

            TextBlock lbl = new TextBlock
            {
                Text = entry.Name,
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = labelFg,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 80,
                MaxHeight = 30,
                LineHeight = 14.5,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _tileLabels.Add(lbl);
            sp.Children.Add(lbl);
            tile.Child = sp;

            if (string.Equals(_selectedPath, entry.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                ApplySelectedVisual(tile, true);
                _selectedTileBorder = tile;
            }

            tile.MouseEnter += delegate
            {
                AnimateScale(scale, 1.12, 130);
                if (_selectedTileBorder != tile)
                {
                    tile.Background = new SolidColorBrush(MediaColor.FromArgb(72, 255, 255, 255));
                    tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(120, 255, 255, 255));
                }
            };

            tile.MouseLeave += delegate
            {
                AnimateScale(scale, 1.0, 150);
                if (_selectedTileBorder != tile)
                {
                    tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                    tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                }
            };

            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                SelectTile(tile, entry.FullPath);
                if (ev.ClickCount == 2)
                {
                    _isPotentialDragOut = false;
                    OpenEntry(entry);
                    ev.Handled = true;
                    return;
                }
                _dragStartPoint = ev.GetPosition(this);
                _isPotentialDragOut = true;
                _dragOutEntry = entry;
                ev.Handled = true;
            };

            tile.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_isPotentialDragOut && ev.LeftButton == MouseButtonState.Pressed && _dragOutEntry == entry)
                {
                    MediaPoint cur = ev.GetPosition(this);
                    if (Math.Abs(cur.X - _dragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(cur.Y - _dragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
                    {
                        _isPotentialDragOut = false;
                        try
                        {
                            DataObject dobj = new DataObject(DataFormats.FileDrop, new string[] { entry.FullPath });
                            DragDrop.DoDragDrop(tile, dobj, DragDropEffects.Copy | DragDropEffects.Move);
                        }
                        catch
                        {
                        }
                    }
                }
            };

            tile.MouseLeftButtonUp += delegate
            {
                _isPotentialDragOut = false;
                _dragOutEntry = null;
            };

            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                SelectTile(tile, entry.FullPath);
                ev.Handled = true;
                ShowContextMenu(entry);
            };

            return tile;
        }

        private void SelectTile(Border tile, string fullPath)
        {
            if (_selectedTileBorder != null && _selectedTileBorder != tile)
            {
                ApplySelectedVisual(_selectedTileBorder, false);
            }
            _selectedTileBorder = tile;
            _selectedPath = fullPath;
            ApplySelectedVisual(tile, true);
        }

        private void ApplySelectedVisual(Border tile, bool selected)
        {
            if (selected)
            {
                tile.Background = new SolidColorBrush(MediaColor.FromArgb(105, 255, 255, 255));
                tile.BorderBrush = _currentAccentBrush ?? new SolidColorBrush(MediaColor.FromArgb(185, 168, 126, 240));
            }
            else
            {
                tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
            }
        }

        private void AnimateScale(ScaleTransform transform, double target, int durationMs)
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
        }

        private void OnScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
            _targetScrollY += (e.Delta > 0 ? -74.0 : 74.0);
            double maxOffset = _scrollViewer.ScrollableHeight;
            if (_targetScrollY < 0) _targetScrollY = 0;
            if (_targetScrollY > maxOffset) _targetScrollY = maxOffset;
            _isSmoothScrolling = true;
            e.Handled = true;
        }

        private void OnScrollViewerScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (!IsVisible || !_isSmoothScrolling) return;

            double now = _stopwatch.Elapsed.TotalSeconds;
            double dt = now - _lastFrameTime;
            _lastFrameTime = now;
            if (dt <= 0) return;
            if (dt > 0.05) dt = 0.05;

            double diff = _targetScrollY - _currentScrollY;
            if (Math.Abs(diff) < 0.4)
            {
                _currentScrollY = _targetScrollY;
                _scrollViewer.ScrollToVerticalOffset(_currentScrollY);
                _isSmoothScrolling = false;
            }
            else
            {
                _currentScrollY += diff * (1.0 - Math.Exp(-18.0 * dt));
                _scrollViewer.ScrollToVerticalOffset(_currentScrollY);
            }
        }

        private void OpenEntry(StoredEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.FullPath)) return;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = entry.FullPath, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开 " + entry.Name + "：\n" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnBoxDragEnter(object sender, DragEventArgs e) { UpdateDropFeedback(e); e.Handled = true; }
        private void OnBoxDragOver(object sender, DragEventArgs e) { UpdateDropFeedback(e); e.Handled = true; }
        private void OnBoxDragLeave(object sender, DragEventArgs e) { _dropOverlay.Visibility = Visibility.Collapsed; }

        private void UpdateDropFeedback(DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && IsInsideStorage(files[0]))
                {
                    e.Effects = DragDropEffects.None;
                    _dropOverlay.Visibility = Visibility.Collapsed;
                    return;
                }
                bool isCopy = (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;
                e.Effects = isCopy ? DragDropEffects.Copy : DragDropEffects.Move;
                _dropHintText.Text = isCopy ? "松开复制到收纳箱" : "松开移入收纳箱";
                _dropOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
                _dropOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void OnBoxDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            bool isCopy = (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;
            ImportPathsIntoStorage(files, isCopy);
            e.Handled = true;
        }

        private bool IsInsideStorage(string path)
        {
            try
            {
                string storageRoot = Path.GetFullPath(_boxCfg.StoragePath).TrimEnd('\\') + "\\";
                string candidate = Path.GetFullPath(path).TrimEnd('\\');
                if (string.Equals(candidate + "\\", storageRoot, StringComparison.OrdinalIgnoreCase)) return true;
                string parent = Path.GetDirectoryName(candidate);
                if (!string.IsNullOrEmpty(parent) &&
                    string.Equals(parent.TrimEnd('\\') + "\\", storageRoot, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch
            {
            }
            return false;
        }

        private string GetUniqueDestPath(string targetDir, string name, bool isDir)
        {
            string dest = Path.Combine(targetDir, name);
            if (!File.Exists(dest) && !Directory.Exists(dest)) return dest;

            string baseName = isDir ? name : Path.GetFileNameWithoutExtension(name);
            string ext = isDir ? "" : Path.GetExtension(name);
            int idx = 2;
            while (true)
            {
                string candidate = Path.Combine(targetDir, string.Format("{0} ({1}){2}", baseName, idx, ext));
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
                idx++;
            }
        }

        private void ImportPathsIntoStorage(string[] paths, bool copyMode)
        {
            AppDataStore.EnsureDirectory(_boxCfg.StoragePath);
            List<string> errors = new List<string>();

            for (int i = 0; i < paths.Length; i++)
            {
                string src = paths[i];
                if (string.IsNullOrEmpty(src) || IsInsideStorage(src)) continue;
                try
                {
                    bool isDir = Directory.Exists(src);
                    bool isFile = !isDir && File.Exists(src);
                    if (!isDir && !isFile) continue;

                    if (isDir)
                    {
                        string srcFull = Path.GetFullPath(src).TrimEnd('\\') + "\\";
                        string dstRoot = Path.GetFullPath(_boxCfg.StoragePath).TrimEnd('\\') + "\\";
                        if (dstRoot.StartsWith(srcFull, StringComparison.OrdinalIgnoreCase)) continue;
                    }

                    string name = Path.GetFileName(src.TrimEnd('\\', '/'));
                    string dest = GetUniqueDestPath(_boxCfg.StoragePath, name, isDir);

                    if (isDir)
                    {
                        if (copyMode) FileSystem.CopyDirectory(src, dest, UIOption.OnlyErrorDialogs);
                        else FileSystem.MoveDirectory(src, dest, UIOption.OnlyErrorDialogs);
                    }
                    else
                    {
                        if (copyMode) FileSystem.CopyFile(src, dest, UIOption.OnlyErrorDialogs);
                        else FileSystem.MoveFile(src, dest, UIOption.OnlyErrorDialogs);
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(Path.GetFileName(src) + "：" + ex.Message);
                }
            }

            ReloadItems();
            if (errors.Count > 0)
            {
                MessageBox.Show("部分项目未能完成收纳：\n" + string.Join("\n", errors.ToArray()), "收纳提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CreateNewFolderPrompt()
        {
            SimpleInputDialog dlg = new SimpleInputDialog("新建文件夹", "请输入新文件夹名称：", "新建文件夹");
            if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
            {
                try
                {
                    string safeName = SanitizeFileName(dlg.InputText);
                    if (string.IsNullOrEmpty(safeName)) return;
                    Directory.CreateDirectory(GetUniqueDestPath(_boxCfg.StoragePath, safeName, true));
                    ReloadItems();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("创建文件夹失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void RenameEntryPrompt(StoredEntry entry)
        {
            if (entry == null) return;
            SimpleInputDialog dlg = new SimpleInputDialog("重命名", "请输入新名称：", entry.Name);
            if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
            {
                string safeName = SanitizeFileName(dlg.InputText);
                if (string.IsNullOrEmpty(safeName) || string.Equals(safeName, entry.Name, StringComparison.Ordinal)) return;
                try
                {
                    string newPath = Path.Combine(Path.GetDirectoryName(entry.FullPath), safeName);
                    if (entry.IsDirectory) Directory.Move(entry.FullPath, newPath);
                    else File.Move(entry.FullPath, newPath);
                    ReloadItems();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("重命名失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void MoveEntryBackToDesktop(StoredEntry entry)
        {
            if (entry == null) return;
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string dest = GetUniqueDestPath(desktop, entry.Name, entry.IsDirectory);
                if (entry.IsDirectory) FileSystem.MoveDirectory(entry.FullPath, dest, UIOption.OnlyErrorDialogs);
                else FileSystem.MoveFile(entry.FullPath, dest, UIOption.OnlyErrorDialogs);
                ReloadItems();
            }
            catch (Exception ex)
            {
                MessageBox.Show("移回桌面失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RecycleEntry(StoredEntry entry)
        {
            if (entry == null) return;
            if (MessageBox.Show("确定将“" + entry.Name + "”移至回收站吗？", "确认移至回收站", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            try
            {
                if (entry.IsDirectory) FileSystem.DeleteDirectory(entry.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                else FileSystem.DeleteFile(entry.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                ReloadItems();
            }
            catch (Exception ex)
            {
                MessageBox.Show("移至回收站失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SweepDesktopFilesIntoBox()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            List<string> candidates = new List<string>();

            try
            {
                string[] dirs = Directory.GetDirectories(desktop);
                for (int i = 0; i < dirs.Length; i++) candidates.Add(dirs[i]);

                string[] files = Directory.GetFiles(desktop);
                for (int i = 0; i < files.Length; i++)
                {
                    string ext = Path.GetExtension(files[i]);
                    string name = Path.GetFileName(files[i]);
                    if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                        AppDataStore.IsSelfName(name))
                    {
                        continue;
                    }
                    candidates.Add(files[i]);
                }
            }
            catch
            {
            }

            if (candidates.Count == 0)
            {
                MessageBox.Show("当前桌面上没有需要收纳的普通文件或文件夹了（已自动跳过快捷方式）。", "一键收纳", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Format("发现桌面上有 {0} 个普通文件/文件夹（已跳过快捷方式）：", candidates.Count));
            for (int i = 0; i < Math.Min(candidates.Count, 8); i++) sb.AppendLine("• " + Path.GetFileName(candidates[i]));
            if (candidates.Count > 8) sb.AppendLine(string.Format("... 等共 {0} 项", candidates.Count));
            sb.AppendLine("\n确定将它们全部移入“桌面文件收纳箱”吗？");

            if (MessageBox.Show(sb.ToString(), "一键收纳桌面文件", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                ImportPathsIntoStorage(candidates.ToArray(), false);
            }
        }

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++) name = name.Replace(invalid[i].ToString(), "");
            return name.Trim();
        }

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_boxCfg.Locked)
            {
                try
                {
                    DragMove();
                    _boxCfg.Left = Left;
                    _boxCfg.Top = Top;
                    AppDataStore.Save(_config);
                    if (_boxCfg.PinToDesktop) ApplyPinMode();
                }
                catch
                {
                }
                e.Handled = true;
            }
        }

        private void OnBoxLocationChanged(object sender, EventArgs e)
        {
            if (IsLoaded)
            {
                _boxCfg.Left = Left;
                _boxCfg.Top = Top;
            }
        }

        private void OnBoxRightClick(object sender, MouseButtonEventArgs e)
        {
            ShowContextMenu(null);
            e.Handled = true;
        }

        private void ShowContextMenu(StoredEntry target)
        {
            ContextMenu menu = new ContextMenu();
            menu.Closed += delegate { _isContextMenuOpen = false; };
            _isContextMenuOpen = true;

            if (target != null)
            {
                MenuItem openMi = new MenuItem { Header = L.F("menu_open_item", target.Name) };
                openMi.Click += delegate { OpenEntry(target); };
                menu.Items.Add(openMi);

                MenuItem revealMi = new MenuItem { Header = L.T("reveal_explorer") };
                revealMi.Click += delegate { try { Process.Start("explorer.exe", "/select,\"" + target.FullPath + "\""); } catch { } };
                menu.Items.Add(revealMi);

                MenuItem renameMi = new MenuItem { Header = L.T("rename") };
                renameMi.Click += delegate { RenameEntryPrompt(target); };
                menu.Items.Add(renameMi);

                MenuItem moveBackMi = new MenuItem { Header = L.T("move_desktop") };
                moveBackMi.Click += delegate { MoveEntryBackToDesktop(target); };
                menu.Items.Add(moveBackMi);

                MenuItem deleteMi = new MenuItem { Header = L.T("recycle") };
                deleteMi.Click += delegate { RecycleEntry(target); };
                menu.Items.Add(deleteMi);

                menu.Items.Add(new Separator());
            }

            MenuItem newFolderMi = new MenuItem { Header = L.T("new_folder_menu") };
            newFolderMi.Click += delegate { CreateNewFolderPrompt(); };
            menu.Items.Add(newFolderMi);

            MenuItem sweepMi = new MenuItem { Header = L.T("sweep_desktop") };
            sweepMi.Click += delegate { SweepDesktopFilesIntoBox(); };
            menu.Items.Add(sweepMi);

            MenuItem openRootMi = new MenuItem { Header = L.T("open_storage_dir") };
            openRootMi.Click += delegate { try { Process.Start("explorer.exe", "\"" + _boxCfg.StoragePath + "\""); } catch { } };
            menu.Items.Add(openRootMi);

            menu.Items.Add(new Separator());

            MenuItem sortMenu = new MenuItem { Header = L.T("sort_mode") };
            AddSortChoice(sortMenu, L.T("sort_folders_recent"), "folders_recent");
            AddSortChoice(sortMenu, L.T("sort_recent"), "recent");
            AddSortChoice(sortMenu, L.T("sort_name"), "name");
            menu.Items.Add(sortMenu);

            MenuItem colorMenu = new MenuItem { Header = L.T("menu_color") };
            MenuItem frostMenu = new MenuItem { Header = L.T("menu_frost") };
            MenuItem borderMenu = new MenuItem { Header = L.T("menu_border") };
            ThemeEngine.PopulateWpfThemeMenus(
                colorMenu, frostMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomColorPicker(false);
                });
            ThemeEngine.PopulateWpfBorderMenu(
                borderMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomBorderPicker(false);
                });
            menu.Items.Add(colorMenu);
            menu.Items.Add(frostMenu);
            menu.Items.Add(borderMenu);

            menu.Items.Add(new Separator());

            MenuItem pinDesktopMi = new MenuItem { Header = L.T("pin_desktop"), IsCheckable = true, IsChecked = _boxCfg.PinToDesktop };
            pinDesktopMi.Click += delegate { _boxCfg.PinToDesktop = true; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(pinDesktopMi);

            MenuItem topmostMi = new MenuItem { Header = L.T("pin_top"), IsCheckable = true, IsChecked = !_boxCfg.PinToDesktop };
            topmostMi.Click += delegate { _boxCfg.PinToDesktop = false; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(topmostMi);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsCheckable = true, IsChecked = _boxCfg.Locked };
            lockMi.Click += delegate
            {
                _boxCfg.Locked = !_boxCfg.Locked;
                _headerBar.Cursor = _boxCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
                AppDataStore.Save(_config);
            };
            menu.Items.Add(lockMi);

            MenuItem snapMi = new MenuItem { Header = L.T("reset_box_pos") };
            snapMi.Click += delegate { SnapToTopRight(); };
            menu.Items.Add(snapMi);

            MenuItem hideMi = new MenuItem { Header = L.T("close_filebox_hint") };
            hideMi.Click += delegate { _host.SetFileBoxVisible(false); };
            menu.Items.Add(hideMi);

            MenuItem langMenu = new MenuItem { Header = L.T("menu_language") };
            ThemeEngine.PopulateWpfLanguageMenu(langMenu, delegate(string code) { _host.ChangeLanguage(code); });
            menu.Items.Add(langMenu);

            MenuItem startupMi = new MenuItem { Header = L.T("startup"), IsCheckable = true, IsChecked = StartupHelper.IsEnabled() };
            startupMi.Click += delegate { StartupHelper.SetEnabled(!StartupHelper.IsEnabled()); };
            menu.Items.Add(startupMi);

            MenuItem refreshMi = new MenuItem { Header = L.T("refresh") };
            refreshMi.Click += delegate { _iconCache.Clear(); ReloadItems(); };
            menu.Items.Add(refreshMi);

            menu.Items.Add(new Separator());

            MenuItem exitMi = new MenuItem { Header = L.T("exit_app") };
            exitMi.Click += delegate { _host.ExitAll(); };
            menu.Items.Add(exitMi);

            menu.PlacementTarget = this;
            menu.IsOpen = true;
        }

        private void AddSortChoice(MenuItem parent, string label, string mode)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = string.Equals(_boxCfg.SortMode, mode, StringComparison.OrdinalIgnoreCase) };
            mi.Click += delegate { _boxCfg.SortMode = mode; AppDataStore.Save(_config); ReloadItems(); };
            parent.Items.Add(mi);
        }
    }
}
