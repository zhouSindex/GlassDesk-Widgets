using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Flagship floating GlassDesk AI Quota Monitor Widget for Claude, Gemini, and ChatGPT (Codex).
    /// Displays real-time 5-hour rolling usage &amp; 7-day weekly usage bars plus exact live recovery countdowns.
    /// Inherits 100% of Conveyor/FileBox visual &amp; foundation features via GlassWidgetChrome:
    /// themes, colors, frost/opacity, Liquid Glass + glint, Feather/Sideless/Lace borders, Corner Radius,
    /// Starry day/night, BTTH live dynamic flames + filigree, all Festival particles &amp; external frame ornaments,
    /// live 60fps color/border pickers, Pin-to-Wallpaper/Topmost, Lock, Scale, Snap, Fullscreen avoidance,
    /// Compact Fold mode, Multi-Monitor recovery, and Independent On/Off Switch.
    /// </summary>
    public sealed class AiQuotaWidgetWindow : Window
    {
        private const double BaseWidth = 348.0;
        private const double BaseHeaderH = 38.0;
        private const double BaseCardH = 92.0;
        private const double BaseCompactH = 40.0;

        private sealed class ProviderRowUi
        {
            public string Key;
            public MediaColor BrandColor;
            public Border Card;
            public Border AccentStripe;
            public TextBlock NameLbl;
            public Border StatusPill;
            public TextBlock StatusLbl;
            public TextBlock FiveLbl;
            public TextBlock FivePctLbl;
            public TextBlock FiveResetLbl;
            public Border FiveTrack;
            public Border FiveFill;
            public TextBlock SevenLbl;
            public TextBlock SevenPctLbl;
            public TextBlock SevenResetLbl;
            public Border SevenTrack;
            public Border SevenFill;
        }

        private readonly GlassDeskHost _host;
        private readonly AiQuotaWidgetSettings _cfg;
        private readonly AiQuotaMonitorService _service = new AiQuotaMonitorService();
        private readonly Dictionary<string, ProviderRowUi> _rows = new Dictionary<string, ProviderRowUi>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Button> _headerBtns = new List<Button>();

        private GlassWidgetChrome _chrome;
        private Grid _rootGrid;
        private Border _headerBar;
        private MediaImage _themeEmblem;
        private TextBlock _titleLabel;
        private TextBlock _compactSummaryTxt;
        private StackPanel _cardsStack;
        private Button _btnRefresh;
        private Button _btnCalibrate;
        private Button _btnFold;

        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private DispatcherTimer _secondTimer;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _zOrderTimer;
        private bool _allowClose = false;
        private bool _isDragging = false;
        private bool _isFullscreenSuppressed = false;
        private bool _renderingHooked = false;
        private double _lastFrameSec = 0.0;
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private List<AiProviderSnapshot> _previewOverrideSnapshots = null;
        private ResolvedGlassStyle _lastStyle;
        private bool _lastIsDark = true;
        private ThemeSettings _previewThemeDraft = null;

        public IntPtr WindowHandlePublic { get { return _hwnd; } }

        public AiQuotaWidgetWindow(GlassDeskHost host)
        {
            _host = host;
            _cfg = (_host != null && _host.Config != null && _host.Config.AiQuotaWidget != null)
                ? _host.Config.AiQuotaWidget
                : AiQuotaWidgetSettings.CreateDefault();

            Title = "GlassDesk AI Quota Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = false;

            BuildUi();
            ApplyScaledDimensions();
            PositionFromConfig(false);

            SourceInitialized += OnSourceInitialized;
            Loaded += delegate
            {
                ApplyTheme(false);
                ApplyLanguage();
                RefreshUiFromSnapshots(DateTime.UtcNow);
                SyncTimersAndLoop();
                if (_cfg.Enabled && _cfg.AutoSyncLocalCli) TriggerPollNow();
            };
            IsVisibleChanged += delegate
            {
                if (_chrome != null) _chrome.OnVisibilityChanged(IsVisible);
                SyncTimersAndLoop();
                if (IsVisible) ApplyTheme(false);
            };
            LocationChanged += delegate
            {
                if (_chrome != null && !_isDragging) _chrome.SyncPositionOnly(this);
            };
            MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_chrome != null) _chrome.OnMouseMove(ev.GetPosition(this));
                SyncRenderLoopOnly();
            };
            MouseLeave += delegate
            {
                if (_chrome != null) _chrome.OnMouseLeave();
                SyncRenderLoopOnly();
            };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs ev)
            {
                if (!_allowClose)
                {
                    ev.Cancel = true;
                    if (_host != null) _host.SetAiQuotaWidgetEnabled(false);
                }
            };
        }

        private ThemeSettings ActiveTheme
        {
            get
            {
                if (_previewThemeDraft != null) return _previewThemeDraft;
                return (_host != null && _host.Config != null && _host.Config.GlobalTheme != null)
                    ? _host.Config.GlobalTheme
                    : ThemeSettings.CreateDefault();
            }
        }

        public void SetLivePreviewDraft(ThemeSettings draftTheme, bool fastDraft)
        {
            _previewThemeDraft = (draftTheme != null) ? draftTheme.Clone() : null;
            ApplyTheme(fastDraft);
        }

        public void ClearLivePreviewDraft()
        {
            _previewThemeDraft = null;
            ApplyTheme(false);
        }

        private double ResolveCornerRadius()
        {
            if (_cfg.CornerRadius >= 0.0) return _cfg.CornerRadius;
            if (_host != null && _host.Config != null && _host.Config.Dock != null)
            {
                return Math.Max(0.0, Math.Min(22.0, _host.Config.Dock.CornerRadius));
            }
            return 14.0;
        }

        private int VisibleProviderCount()
        {
            int n = 0;
            if (_cfg.ShowClaude) n++;
            if (_cfg.ShowGemini) n++;
            if (_cfg.ShowChatGpt) n++;
            return Math.Max(1, n);
        }

        private void ApplyScaledDimensions()
        {
            double sc = Math.Max(0.75, Math.Min(1.40, _cfg.ScalePercent / 100.0));
            Width = Math.Round(BaseWidth * sc);
            if (_cfg.CompactMode)
            {
                Height = Math.Round(BaseCompactH * sc);
            }
            else
            {
                int vis = VisibleProviderCount();
                Height = Math.Round((BaseHeaderH + vis * BaseCardH + 14.0) * sc);
            }
            if (_rootGrid != null)
            {
                if (Math.Abs(sc - 1.0) > 0.01)
                {
                    _rootGrid.LayoutTransform = new ScaleTransform(sc, sc);
                }
                else
                {
                    _rootGrid.LayoutTransform = Transform.Identity;
                }
            }
        }

        private void BuildUi()
        {
            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BaseHeaderH) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header bar (draggable, shows Starry/BTTH emblem + title + compact summary + Refresh/Calibrate/Fold)
            _headerBar = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 0, 9, 0),
                Cursor = _cfg.Locked ? Cursors.Arrow : Cursors.SizeAll
            };

            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _themeEmblem = new MediaImage
            {
                Width = 17, Height = 17, Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_themeEmblem, BitmapScalingMode.HighQuality);
            leftTitle.Children.Add(_themeEmblem);

            _titleLabel = new TextBlock
            {
                Text = L.T("aiq_title"),
                FontSize = 12.6,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                VerticalAlignment = VerticalAlignment.Center
            };
            leftTitle.Children.Add(_titleLabel);

            _compactSummaryTxt = new TextBlock
            {
                Text = "",
                FontSize = 11.0,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI, Consolas"),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            leftTitle.Children.Add(_compactSummaryTxt);

            Grid.SetColumn(leftTitle, 0);
            hdr.Children.Add(leftTitle);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // Vector Refresh icon
            _btnRefresh = CreateIconBtn("M 10,3.2 A 4.4,4.4 0 1 0 10.6,7.2 M 10,1.4 L 10,4.2 L 7.2,4.2", L.T("aiq_tip_refresh"), delegate { TriggerPollNow(); });
            // Vector Calibrate / Sliders icon
            _btnCalibrate = CreateIconBtn("M 1.5,3.5 L 10.5,3.5 M 1.5,8.5 L 10.5,8.5 M 4.2,2.0 L 4.2,5.0 M 7.8,7.0 L 7.8,10.0", L.T("aiq_tip_calibrate"), delegate { OpenCalibrationDialog(AiQuotaMonitorService.KeyClaude); });
            // Vector Fold / Expand chevron
            _btnFold = CreateIconBtn("M 2.5,4.2 L 6.0,7.8 L 9.5,4.2", L.T("aiq_tip_compact"), delegate { SetCompactMode(!_cfg.CompactMode); });
            btns.Children.Add(_btnRefresh);
            btns.Children.Add(_btnCalibrate);
            btns.Children.Add(_btnFold);
            Grid.SetColumn(btns, 1);
            hdr.Children.Add(btns);

            _headerBar.Child = hdr;
            Grid.SetRow(_headerBar, 0);
            _rootGrid.Children.Add(_headerBar);

            // Body: 3 provider cards (Claude, Gemini, ChatGPT)
            _cardsStack = new StackPanel { Margin = new Thickness(10, 6, 10, 8) };
            BuildProviderCard(AiQuotaMonitorService.KeyClaude, "Claude", MediaColor.FromRgb(242, 138, 92));
            BuildProviderCard(AiQuotaMonitorService.KeyGemini, "Gemini", MediaColor.FromRgb(76, 172, 255));
            BuildProviderCard(AiQuotaMonitorService.KeyChatGpt, "ChatGPT", MediaColor.FromRgb(42, 214, 158));

            Grid.SetRow(_cardsStack, 1);
            _rootGrid.Children.Add(_cardsStack);

            _chrome = new GlassWidgetChrome(_rootGrid, ResolveCornerRadius());
            Content = _chrome.OuterBorder;

            MouseLeftButtonDown += OnWindowMouseLeftButtonDown;
            MouseRightButtonUp += OnWindowRightClick;
        }

        private Button CreateIconBtn(string strokePathData, string tooltip, Action onClick)
        {
            System.Windows.Shapes.Path ico = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(strokePathData),
                Stroke = MediaBrushes.White,
                StrokeThickness = 1.45,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false
            };
            Button b = new Button
            {
                Content = ico,
                Width = 24, Height = 22,
                Margin = new Thickness(3, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                BorderThickness = new Thickness(0.8),
                Focusable = false
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            b.Click += delegate(object s, RoutedEventArgs ev) { ev.Handled = true; if (onClick != null) onClick(); };
            _headerBtns.Add(b);
            return b;
        }

        private void BuildProviderCard(string key, string displayName, MediaColor brand)
        {
            ProviderRowUi ui = new ProviderRowUi { Key = key, BrandColor = brand };

            Border card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(0.9),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand
            };
            string provKey = key;
            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (ev.ClickCount == 2)
                {
                    ev.Handled = true;
                    OpenCalibrationDialog(provKey);
                }
            };

            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top row: Brand pill dot + Provider Name + Source status badge
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border dot = new Border
            {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(brand),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            ui.AccentStripe = dot;
            Grid.SetColumn(dot, 0);
            top.Children.Add(dot);

            ui.NameLbl = new TextBlock
            {
                Text = displayName,
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(ui.NameLbl, 1);
            top.Children.Add(ui.NameLbl);

            ui.StatusPill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                VerticalAlignment = VerticalAlignment.Center
            };
            ui.StatusLbl = new TextBlock
            {
                Text = "",
                FontSize = 9.5,
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily()
            };
            ui.StatusPill.Child = ui.StatusLbl;
            Grid.SetColumn(ui.StatusPill, 2);
            top.Children.Add(ui.StatusPill);

            Grid.SetRow(top, 0);
            g.Children.Add(top);

            // Row 1: 5-hour rolling quota meter + live recovery countdown
            Grid r5 = BuildMeterRow(L.T("aiq_win_5h"), brand, out ui.FiveLbl, out ui.FivePctLbl, out ui.FiveResetLbl, out ui.FiveTrack, out ui.FiveFill);
            r5.Margin = new Thickness(0, 0, 0, 4);
            Grid.SetRow(r5, 1);
            g.Children.Add(r5);

            // Row 2: 7-day weekly quota meter + live recovery countdown
            Grid r7 = BuildMeterRow(L.T("aiq_win_7d"), brand, out ui.SevenLbl, out ui.SevenPctLbl, out ui.SevenResetLbl, out ui.SevenTrack, out ui.SevenFill);
            Grid.SetRow(r7, 2);
            g.Children.Add(r7);

            card.Child = g;
            ui.Card = card;
            _rows[key] = ui;
            _cardsStack.Children.Add(card);
        }

        private Grid BuildMeterRow(
            string tagText,
            MediaColor brand,
            out TextBlock tagLbl,
            out TextBlock pctLbl,
            out TextBlock resetLbl,
            out Border track,
            out Border fill)
        {
            Grid row = new Grid();
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid info = new Grid { Margin = new Thickness(0, 0, 0, 2.5) };
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            tagLbl = new TextBlock
            {
                Text = tagText,
                FontSize = 10.0,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                Width = 48,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(tagLbl, 0);
            info.Children.Add(tagLbl);

            pctLbl = new TextBlock
            {
                Text = "--%",
                FontSize = 10.6,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Segoe UI, Consolas"),
                Width = 44,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pctLbl, 1);
            info.Children.Add(pctLbl);

            resetLbl = new TextBlock
            {
                Text = "",
                FontSize = 9.8,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(resetLbl, 2);
            info.Children.Add(resetLbl);

            Grid.SetRow(info, 0);
            row.Children.Add(info);

            track = new Border
            {
                Height = 5.0,
                CornerRadius = new CornerRadius(2.5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ClipToBounds = true
            };
            fill = new Border
            {
                Height = 5.0,
                Width = 0.0,
                CornerRadius = new CornerRadius(2.5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(brand)
            };
            track.Child = fill;
            Grid.SetRow(track, 1);
            row.Children.Add(track);
            return row;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            if (_hwndSource != null)
            {
                _hwnd = _hwndSource.Handle;
                _hwndSource.AddHook(WndProc);
                int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
                exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
                exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
                ApplyZOrder();
            }
            if (_zOrderTimer == null)
            {
                _zOrderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };
                _zOrderTimer.Tick += delegate { if (IsVisible && !_isDragging && _cfg.PinToDesktop) ApplyZOrder(); };
                _zOrderTimer.Start();
            }
            ApplyTheme(false);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _cfg.PinToDesktop)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0)
                {
                    IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                    IntPtr insertAfter = (defHost != IntPtr.Zero)
                        ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                        : NativeMethods.HWND_NOTOPMOST;
                    if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) pos.flags |= NativeMethods.SWP_NOZORDER;
                    else pos.hwndInsertAfter = insertAfter;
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

        public void ApplyPinMode()
        {
            ApplyZOrder();
            if (_chrome != null) _chrome.SyncFrameDecor(this, _hwnd, ActiveTheme, _cfg.PinToDesktop, _isDragging);
        }

        private void ApplyZOrder()
        {
            if (_hwnd == IntPtr.Zero) return;
            if (_cfg.PinToDesktop)
            {
                Topmost = false;
                IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                IntPtr insertAfter = (defHost != IntPtr.Zero)
                    ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                    : NativeMethods.HWND_NOTOPMOST;
                if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) insertAfter = NativeMethods.HWND_NOTOPMOST;
                NativeMethods.SetWindowPos(_hwnd, insertAfter, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
            else
            {
                Topmost = true;
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private static bool IsInsideButton(DependencyObject src)
        {
            DependencyObject cur = src;
            while (cur != null)
            {
                if (cur is Button) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _cfg.Locked) return;
            if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
            _isDragging = true;
            try
            {
                if (_chrome != null) _chrome.HideDecor();
                if (_hwnd != IntPtr.Zero) NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                DragMove();
                Rect wa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this);
                bool shiftBypass = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double sL, sT;
                DisplayPositionHelper.SnapToWorkAreaEdges(Left, Top, Width, Height, wa, shiftBypass, DisplayPositionHelper.IsTaskbarAutoHideEnabled(), out sL, out sT);
                Left = sL; Top = sT;
                _cfg.Left = Left; _cfg.Top = Top;
                double rx, ry;
                DisplayPositionHelper.ComputeRelativePosition(Left, Top, Width, Height, wa, out rx, out ry);
                _cfg.MonitorDeviceName = DisplayPositionHelper.GetMonitorDeviceNameForRect(Left, Top, Width, Height, this);
                _cfg.RelWorkX = rx; _cfg.RelWorkY = ry;
                if (_host != null) AppDataStore.SaveDeferred(_host.Config, 150);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
            finally
            {
                _isDragging = false;
                ApplyTheme(false);
            }
        }

        private void OnWindowRightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ContextMenu cm = new ContextMenu();

            MenuItem miRefresh = new MenuItem { Header = L.T("aiq_menu_refresh") };
            miRefresh.Click += delegate { TriggerPollNow(); };
            cm.Items.Add(miRefresh);

            MenuItem miCal = new MenuItem { Header = L.T("aiq_menu_calibrate") };
            miCal.Click += delegate { OpenCalibrationDialog(AiQuotaMonitorService.KeyClaude); };
            cm.Items.Add(miCal);

            MenuItem miCompact = new MenuItem { Header = L.T("aiq_menu_compact"), IsChecked = _cfg.CompactMode };
            miCompact.Click += delegate { SetCompactMode(!_cfg.CompactMode); };
            cm.Items.Add(miCompact);

            cm.Items.Add(new Separator());

            // Show/Hide individual AI providers
            MenuItem provSub = new MenuItem { Header = L.T("aiq_menu_providers") };
            MenuItem pCl = new MenuItem { Header = "Claude", IsChecked = _cfg.ShowClaude };
            pCl.Click += delegate { _cfg.ShowClaude = !_cfg.ShowClaude; ApplyProviderVisibilityAndResize(); };
            MenuItem pGm = new MenuItem { Header = "Gemini", IsChecked = _cfg.ShowGemini };
            pGm.Click += delegate { _cfg.ShowGemini = !_cfg.ShowGemini; ApplyProviderVisibilityAndResize(); };
            MenuItem pCg = new MenuItem { Header = "ChatGPT (Codex)", IsChecked = _cfg.ShowChatGpt };
            pCg.Click += delegate { _cfg.ShowChatGpt = !_cfg.ShowChatGpt; ApplyProviderVisibilityAndResize(); };
            provSub.Items.Add(pCl); provSub.Items.Add(pGm); provSub.Items.Add(pCg);
            cm.Items.Add(provSub);

            // Corner radius (inherited from Conveyor!)
            MenuItem crSub = new MenuItem { Header = L.T("menu_tray_corner") };
            MenuItem crFollow = new MenuItem { Header = L.T("aiq_corner_follow"), IsChecked = (_cfg.CornerRadius < 0.0) };
            crFollow.Click += delegate { SetCornerRadius(-1.0); };
            crSub.Items.Add(crFollow);
            double[] radii = new double[] { 0, 6, 14, 22 };
            for (int i = 0; i < radii.Length; i++)
            {
                double rv = radii[i];
                MenuItem ri = new MenuItem { Header = ((int)rv) + " px", IsChecked = (Math.Abs(_cfg.CornerRadius - rv) < 0.5) };
                ri.Click += delegate { SetCornerRadius(rv); };
                crSub.Items.Add(ri);
            }
            cm.Items.Add(crSub);

            // Scale %
            MenuItem scaleSub = new MenuItem { Header = L.T("widget_menu_scale") };
            int[] scales = new int[] { 80, 100, 115, 130 };
            for (int i = 0; i < scales.Length; i++)
            {
                int pct = scales[i];
                MenuItem si = new MenuItem { Header = pct + "%", IsChecked = (_cfg.ScalePercent == pct) };
                si.Click += delegate { SetScalePercent(pct); };
                scaleSub.Items.Add(si);
            }
            cm.Items.Add(scaleSub);

            // Quick Theme / Border / Color customization inherited from Conveyor!
            MenuItem themeSub = new MenuItem { Header = L.T("aiq_menu_appearance") };
            MenuItem miCol = new MenuItem { Header = L.T("custom_color") };
            miCol.Click += delegate { if (_host != null) _host.OpenLiveCustomColorPicker(true); };
            MenuItem miBrd = new MenuItem { Header = L.T("border_custom") };
            miBrd.Click += delegate { if (_host != null) _host.OpenLiveCustomBorderPicker(true); };
            MenuItem miOp = new MenuItem { Header = L.T("menu_frost") };
            miOp.Click += delegate { if (_host != null) _host.OpenCustomOpacitySliderDialog(true); };
            themeSub.Items.Add(miCol); themeSub.Items.Add(miBrd); themeSub.Items.Add(miOp);
            cm.Items.Add(themeSub);

            cm.Items.Add(new Separator());
            MenuItem pinDesk = new MenuItem { Header = L.T("pin_desktop"), IsChecked = _cfg.PinToDesktop };
            pinDesk.Click += delegate { _cfg.PinToDesktop = true; ApplyPinMode(); SaveAndNotify(); };
            MenuItem pinTop = new MenuItem { Header = L.T("pin_top"), IsChecked = !_cfg.PinToDesktop };
            pinTop.Click += delegate { _cfg.PinToDesktop = false; ApplyPinMode(); SaveAndNotify(); };
            cm.Items.Add(pinDesk);
            cm.Items.Add(pinTop);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsChecked = _cfg.Locked };
            lockMi.Click += delegate
            {
                _cfg.Locked = !_cfg.Locked;
                if (_headerBar != null) _headerBar.Cursor = _cfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
                SaveAndNotify();
            };
            cm.Items.Add(lockMi);

            MenuItem hideMi = new MenuItem { Header = L.T("aiq_menu_hide") };
            hideMi.Click += delegate { if (_host != null) _host.SetAiQuotaWidgetEnabled(false); };
            cm.Items.Add(hideMi);

            MenuItem setMi = new MenuItem { Header = L.T("tray_open_settings") };
            setMi.Click += delegate { if (_host != null) _host.OpenSettingsWindow(0); };
            cm.Items.Add(setMi);

            cm.IsOpen = true;
        }

        public void SetCompactMode(bool compact)
        {
            _cfg.CompactMode = compact;
            if (_cardsStack != null) _cardsStack.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            if (_compactSummaryTxt != null) _compactSummaryTxt.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            if (_btnFold != null)
            {
                System.Windows.Shapes.Path p = _btnFold.Content as System.Windows.Shapes.Path;
                if (p != null) p.Data = Geometry.Parse(compact ? "M 2.5,7.8 L 6.0,4.2 L 9.5,7.8" : "M 2.5,4.2 L 6.0,7.8 L 9.5,4.2");
            }
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme(false);
            RefreshUiFromSnapshots(DateTime.UtcNow);
            SaveAndNotify();
        }

        public void SetCornerRadius(double r)
        {
            _cfg.CornerRadius = r;
            ApplyTheme(false);
            SaveAndNotify();
        }

        public void SetScalePercent(int pct)
        {
            _cfg.ScalePercent = Math.Max(75, Math.Min(140, pct));
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme(false);
            RefreshUiFromSnapshots(DateTime.UtcNow);
            SaveAndNotify();
        }

        public void ApplyProviderVisibilityAndResize()
        {
            if (!_cfg.ShowClaude && !_cfg.ShowGemini && !_cfg.ShowChatGpt) _cfg.ShowClaude = true;
            if (_rows.ContainsKey(AiQuotaMonitorService.KeyClaude)) _rows[AiQuotaMonitorService.KeyClaude].Card.Visibility = _cfg.ShowClaude ? Visibility.Visible : Visibility.Collapsed;
            if (_rows.ContainsKey(AiQuotaMonitorService.KeyGemini)) _rows[AiQuotaMonitorService.KeyGemini].Card.Visibility = _cfg.ShowGemini ? Visibility.Visible : Visibility.Collapsed;
            if (_rows.ContainsKey(AiQuotaMonitorService.KeyChatGpt)) _rows[AiQuotaMonitorService.KeyChatGpt].Card.Visibility = _cfg.ShowChatGpt ? Visibility.Visible : Visibility.Collapsed;
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme(false);
            RefreshUiFromSnapshots(DateTime.UtcNow);
            SaveAndNotify();
        }

        private void SaveAndNotify()
        {
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void PositionFromConfig(bool forceDefault)
        {
            Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (!forceDefault && _cfg.Left > -50000 && _cfg.Top > -50000)
            {
                Left = _cfg.Left;
                Top = _cfg.Top;
                EnsureVisibleOnConnectedMonitors(false);
            }
            else
            {
                // Clean left-column stack directly below Clock (top=28) and Music (top=168)
                Left = Math.Round(wa.Left + 28.0);
                Top = Math.Round(Math.Min(wa.Bottom - Height - 28.0, wa.Top + 314.0));
                _cfg.Left = Left;
                _cfg.Top = Top;
            }
        }

        public void EnsureVisibleOnConnectedMonitors(bool forcePrimary)
        {
            if (forcePrimary)
            {
                PositionFromConfig(true);
                return;
            }
            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(Left, Top, Width, Height, this, 64.0);
            if (Math.Abs(clamped.Left - Left) > 1.0 || Math.Abs(clamped.Top - Top) > 1.0)
            {
                Left = clamped.Left; Top = clamped.Top;
                _cfg.Left = Left; _cfg.Top = Top;
                if (_chrome != null) _chrome.SyncPositionOnly(this);
            }
        }

        public void SetFullscreenSuppressed(bool suppressed)
        {
            if (_isFullscreenSuppressed == suppressed) return;
            _isFullscreenSuppressed = suppressed;
            if (suppressed)
            {
                if (IsVisible) Hide();
                if (_chrome != null) _chrome.HideDecor();
            }
            else if (_cfg.Enabled && !IsVisible)
            {
                Show();
                ApplyTheme(false);
            }
            SyncTimersAndLoop();
        }

        public void ApplyLanguage()
        {
            if (_titleLabel != null) _titleLabel.Text = L.T("aiq_title");
            if (_btnRefresh != null) _btnRefresh.ToolTip = L.T("aiq_tip_refresh");
            if (_btnCalibrate != null) _btnCalibrate.ToolTip = L.T("aiq_tip_calibrate");
            if (_btnFold != null) _btnFold.ToolTip = L.T("aiq_tip_compact");
            foreach (KeyValuePair<string, ProviderRowUi> kv in _rows)
            {
                kv.Value.FiveLbl.Text = L.T("aiq_win_5h");
                kv.Value.SevenLbl.Text = L.T("aiq_win_7d");
            }
            RefreshUiFromSnapshots(DateTime.UtcNow);
        }

        public void ApplyTheme()
        {
            ApplyTheme(false);
        }

        public void ApplyTheme(bool fastDraft)
        {
            if (_chrome == null) return;
            ThemeSettings active = ActiveTheme;
            bool isStarry, isStarryDay, isBtth;
            ResolvedGlassStyle style = _chrome.ApplyTheme(
                this, _hwnd, active, _cfg.PinToDesktop, ResolveCornerRadius(),
                _isDragging, false, fastDraft,
                out isStarry, out isStarryDay, out isBtth);
            _lastStyle = style;
            bool dark = style.IsDarkBackground || isBtth;
            _lastIsDark = dark;

            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);

            if (_themeEmblem != null)
            {
                if (isStarry)
                {
                    _themeEmblem.Source = StarryThemeRenderer.GetMiniEmblem(isStarryDay, false);
                    _themeEmblem.Visibility = Visibility.Visible;
                }
                else if (isBtth)
                {
                    _themeEmblem.Source = BtthFlameBorderRenderer.GetMiniEmblemImage();
                    _themeEmblem.Visibility = Visibility.Visible;
                }
                else
                {
                    _themeEmblem.Visibility = Visibility.Collapsed;
                    _themeEmblem.Source = null;
                }
            }

            if (_headerBar != null)
            {
                _headerBar.Background = (isFeather || isSideless || isLiquid) ? MediaBrushes.Transparent : style.HeaderBgBrush;
                _headerBar.BorderBrush = (isFeather || isSideless || _cfg.CompactMode) ? MediaBrushes.Transparent : style.HeaderBorderBrush;
                _headerBar.Cursor = _cfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
            }

            MediaBrush primaryFg = isBtth ? new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)) : style.PrimaryTextBrush;
            MediaBrush secondaryFg = isBtth ? new SolidColorBrush(MediaColor.FromArgb(205, 198, 214, 236)) : style.SecondaryTextBrush;
            if (_titleLabel != null) { _titleLabel.Foreground = primaryFg; _titleLabel.Effect = style.TextShadowEffect; }
            if (_compactSummaryTxt != null) { _compactSummaryTxt.Foreground = primaryFg; _compactSummaryTxt.Effect = style.TextShadowEffect; }

            for (int i = 0; i < _headerBtns.Count; i++)
            {
                Button b = _headerBtns[i];
                b.Background = style.ButtonRestBgBrush;
                b.BorderBrush = style.ButtonRestBorderBrush;
                System.Windows.Shapes.Path ico = b.Content as System.Windows.Shapes.Path;
                if (ico != null) ico.Stroke = primaryFg;
            }

            MediaBrush cardBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isBtth ? (byte)92 : (byte)64, 14, 18, 30))
                : new SolidColorBrush(MediaColor.FromArgb(82, 255, 255, 255));
            MediaBrush cardBorder = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isBtth ? (byte)86 : (byte)54, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(95, 34, 42, 66));
            MediaBrush trackBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(52, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(46, 24, 34, 58));

            foreach (KeyValuePair<string, ProviderRowUi> kv in _rows)
            {
                ProviderRowUi u = kv.Value;
                u.Card.Background = cardBg;
                u.Card.BorderBrush = cardBorder;
                u.NameLbl.Foreground = primaryFg;
                u.FiveLbl.Foreground = secondaryFg;
                u.FivePctLbl.Foreground = primaryFg;
                u.FiveResetLbl.Foreground = secondaryFg;
                u.FiveTrack.Background = trackBg;
                u.SevenLbl.Foreground = secondaryFg;
                u.SevenPctLbl.Foreground = primaryFg;
                u.SevenResetLbl.Foreground = secondaryFg;
                u.SevenTrack.Background = trackBg;
                u.StatusPill.Background = dark
                    ? new SolidColorBrush(MediaColor.FromArgb(42, 255, 255, 255))
                    : new SolidColorBrush(MediaColor.FromArgb(36, 22, 34, 58));
                u.StatusLbl.Foreground = secondaryFg;
            }

            if (_cardsStack != null) _cardsStack.Visibility = _cfg.CompactMode ? Visibility.Collapsed : Visibility.Visible;
            if (_compactSummaryTxt != null) _compactSummaryTxt.Visibility = _cfg.CompactMode ? Visibility.Visible : Visibility.Collapsed;
            if (_rows.ContainsKey(AiQuotaMonitorService.KeyClaude)) _rows[AiQuotaMonitorService.KeyClaude].Card.Visibility = _cfg.ShowClaude ? Visibility.Visible : Visibility.Collapsed;
            if (_rows.ContainsKey(AiQuotaMonitorService.KeyGemini)) _rows[AiQuotaMonitorService.KeyGemini].Card.Visibility = _cfg.ShowGemini ? Visibility.Visible : Visibility.Collapsed;
            if (_rows.ContainsKey(AiQuotaMonitorService.KeyChatGpt)) _rows[AiQuotaMonitorService.KeyChatGpt].Card.Visibility = _cfg.ShowChatGpt ? Visibility.Visible : Visibility.Collapsed;

            SyncRenderLoopOnly();
        }

        // ==================== LIVE 60FPS COLOR & BORDER PREVIEW (CONVEYOR PARITY) ====================

        public void BeginLiveColorPreview() { if (_chrome != null) _chrome.BeginLiveColorPreview(ActiveTheme); }
        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark) { if (_chrome != null) _chrome.UpdateLiveColorPreview(this, ActiveTheme, r, g, b, previewAlpha, isDark); }
        public void EndLiveColorPreview() { if (_chrome != null) _chrome.EndLiveColorPreview(); ApplyTheme(false); }
        public void BeginLiveBorderPreview() { if (_chrome != null) _chrome.BeginLiveBorderPreview(ActiveTheme, _hwnd); }
        public void UpdateLiveBorderPreview(byte r, byte g, byte b) { if (_chrome != null) _chrome.UpdateLiveBorderPreview(this, ActiveTheme, r, g, b); }
        public void EndLiveBorderPreview() { if (_chrome != null) _chrome.EndLiveBorderPreview(); ApplyTheme(false); }

        // ==================== LIVE POLLING, 1-SECOND COUNTDOWN & ANIMATION LOOP ====================

        public void TriggerPollNow()
        {
            _service.RefreshAllAsync(_cfg, delegate
            {
                try
                {
                    if (Dispatcher != null)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { RefreshUiFromSnapshots(DateTime.UtcNow); }));
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
            });
        }

        private void SyncTimersAndLoop()
        {
            bool active = IsVisible && _cfg.Enabled && !_isFullscreenSuppressed;
            if (active)
            {
                if (_secondTimer == null)
                {
                    _secondTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
                    _secondTimer.Tick += delegate { if (!RenderPerformance.IsPausedForLock) RefreshUiFromSnapshots(DateTime.UtcNow); };
                }
                if (!_secondTimer.IsEnabled) _secondTimer.Start();

                if (_pollTimer == null)
                {
                    _pollTimer = new DispatcherTimer();
                    _pollTimer.Tick += delegate { if (_cfg.AutoSyncLocalCli && !RenderPerformance.IsPausedForLock) TriggerPollNow(); };
                }
                _pollTimer.Interval = TimeSpan.FromMinutes(Math.Max(1, Math.Min(30, _cfg.RefreshIntervalMinutes)));
                if (!_pollTimer.IsEnabled) _pollTimer.Start();
            }
            else
            {
                if (_secondTimer != null && _secondTimer.IsEnabled) _secondTimer.Stop();
                if (_pollTimer != null && _pollTimer.IsEnabled) _pollTimer.Stop();
            }
            SyncRenderLoopOnly();
        }

        private void SyncRenderLoopOnly()
        {
            bool need = (_chrome != null) && _chrome.NeedsAnimationTick(IsVisible && _cfg.Enabled, _isFullscreenSuppressed, IsMouseOver);
            if (need && !_renderingHooked)
            {
                _lastFrameSec = _sw.Elapsed.TotalSeconds;
                FrameClock.Request(this, OnRenderTick);
                _renderingHooked = true;
            }
            else if (!need && _renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isDragging || RenderPerformance.IsPausedForLock) { SyncRenderLoopOnly(); return; }
            double now = _sw.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameSec, out dt)) return;
            if (_chrome != null) _chrome.Tick(dt, now, IsMouseOver);
            SyncRenderLoopOnly();
        }

        internal void SetSimulatedPreview(List<AiProviderSnapshot> snapshots, DateTime refNowUtc)
        {
            _previewOverrideSnapshots = snapshots;
            ApplyTheme(false);
            RefreshUiFromSnapshots(refNowUtc);
        }

        private void RefreshUiFromSnapshots(DateTime nowUtc)
        {
            List<AiProviderSnapshot> snaps = _previewOverrideSnapshots ?? _service.GetEffectiveSnapshots(_cfg, nowUtc);
            bool isZh = (L.CurrentLanguage != null && L.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            List<string> compactParts = new List<string>();
            double trackW = Math.Max(120.0, BaseWidth - 44.0);

            for (int i = 0; i < snaps.Count; i++)
            {
                AiProviderSnapshot s = snaps[i];
                ProviderRowUi ui;
                if (!_rows.TryGetValue(s.ProviderKey, out ui)) continue;

                // Source badge label & subtle tint
                string srcTxt;
                MediaColor badgeColor;
                if (s.SourceKind == "live_api") { srcTxt = L.T("aiq_src_api"); badgeColor = MediaColor.FromRgb(42, 226, 174); }
                else if (s.SourceKind == "local_log") { srcTxt = L.T("aiq_src_log"); badgeColor = MediaColor.FromRgb(94, 194, 255); }
                else if (s.SourceKind == "manual") { srcTxt = L.T("aiq_src_manual"); badgeColor = MediaColor.FromRgb(255, 198, 92); }
                else { srcTxt = L.T("aiq_src_unlinked"); badgeColor = MediaColor.FromRgb(166, 176, 196); }

                ui.StatusLbl.Text = srcTxt;
                ui.StatusLbl.Foreground = new SolidColorBrush(_lastIsDark ? badgeColor : MediaColor.FromRgb(40, 52, 76));
                ui.Card.ToolTip = !string.IsNullOrEmpty(s.DetailNote) ? s.DetailNote : L.T("aiq_tip_calibrate");

                // 5-hour REMAINING quota energy bar (100% = full healthy bar, drains down -> amber -> crimson; --% when unlinked!)
                double rem5 = AiQuotaMonitorService.ComputeRemainingPercent(s.FiveHourPercent);
                ui.FivePctLbl.Text = (rem5 >= 0.0) ? string.Format("{0:0}%", Math.Round(rem5)) : "--%";
                ui.FiveResetLbl.Text = (rem5 >= 0.0)
                    ? AiQuotaMonitorService.FormatResetSummary(s.FiveHourResetUtc, nowUtc, isZh)
                    : L.T("aiq_reset_unlinked");
                double w5 = (ui.FiveTrack.ActualWidth > 20.0) ? ui.FiveTrack.ActualWidth : trackW;
                ui.FiveFill.Width = (rem5 >= 0.0) ? Math.Max(rem5 > 0.5 ? 4.0 : 0.0, w5 * (rem5 / 100.0)) : 0.0;
                ui.FiveFill.Background = BuildRemainingGaugeBrush(ui.BrandColor, rem5);

                // 7-day REMAINING quota energy bar
                double rem7 = AiQuotaMonitorService.ComputeRemainingPercent(s.SevenDayPercent);
                ui.SevenPctLbl.Text = (rem7 >= 0.0) ? string.Format("{0:0}%", Math.Round(rem7)) : "--%";
                ui.SevenResetLbl.Text = (rem7 >= 0.0)
                    ? AiQuotaMonitorService.FormatResetSummary(s.SevenDayResetUtc, nowUtc, isZh)
                    : L.T("aiq_reset_unlinked");
                double w7 = (ui.SevenTrack.ActualWidth > 20.0) ? ui.SevenTrack.ActualWidth : trackW;
                ui.SevenFill.Width = (rem7 >= 0.0) ? Math.Max(rem7 > 0.5 ? 4.0 : 0.0, w7 * (rem7 / 100.0)) : 0.0;
                ui.SevenFill.Background = BuildRemainingGaugeBrush(ui.BrandColor, rem7);

                bool visible = (s.ProviderKey == AiQuotaMonitorService.KeyClaude && _cfg.ShowClaude)
                    || (s.ProviderKey == AiQuotaMonitorService.KeyGemini && _cfg.ShowGemini)
                    || (s.ProviderKey == AiQuotaMonitorService.KeyChatGpt && _cfg.ShowChatGpt);
                if (visible)
                {
                    string shortTag = (s.ProviderKey == AiQuotaMonitorService.KeyClaude) ? "C" : ((s.ProviderKey == AiQuotaMonitorService.KeyGemini) ? "G" : "O");
                    compactParts.Add(shortTag + " " + (isZh ? "余" : "") + ui.FivePctLbl.Text);
                }
            }

            if (_compactSummaryTxt != null)
            {
                _compactSummaryTxt.Text = string.Join(" · ", compactParts.ToArray());
            }
        }

        private static MediaBrush BuildRemainingGaugeBrush(MediaColor brand, double remainingPct)
        {
            MediaColor c1, c2;
            if (remainingPct >= 0.0 && remainingPct <= 10.0)
            {
                // Critical low remaining quota (<= 10%): glowing crimson alert
                c1 = MediaColor.FromRgb(255, 118, 64);
                c2 = MediaColor.FromRgb(255, 58, 92);
            }
            else if (remainingPct >= 0.0 && remainingPct <= 28.0)
            {
                // Low remaining quota (11%..28%): amber caution
                c1 = MediaColor.FromRgb(255, 206, 76);
                c2 = MediaColor.FromRgb(255, 134, 58);
            }
            else
            {
                // Healthy remaining quota (> 28%): vibrant provider brand energy gradient
                c1 = MediaColor.FromRgb(
                    (byte)Math.Min(255, brand.R + 28),
                    (byte)Math.Min(255, brand.G + 28),
                    (byte)Math.Min(255, brand.B + 28));
                c2 = brand;
            }
            LinearGradientBrush lg = new LinearGradientBrush(c1, c2, new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
            lg.Freeze();
            return lg;
        }

        // ==================== QUICK CALIBRATION / WEB-ACCOUNT TIMER DIALOG ====================

        public void OpenCalibrationDialog(string initialProviderKey)
        {
            string activeKey = string.IsNullOrEmpty(initialProviderKey) ? AiQuotaMonitorService.KeyClaude : initialProviderKey;

            Window dlg = new Window
            {
                Title = L.T("aiq_cal_title"),
                Width = 410,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(MediaColor.FromRgb(20, 24, 38)),
                Foreground = MediaBrushes.White,
                FontFamily = L.GetUiFontFamily(),
                Topmost = true
            };

            StackPanel sp = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
            sp.Children.Add(new TextBlock
            {
                Text = L.T("aiq_cal_desc"),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(186, 202, 226)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });

            ComboBox cmbProv = new ComboBox { Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(8, 5, 8, 5) };
            cmbProv.Items.Add("Claude");
            cmbProv.Items.Add("Gemini");
            cmbProv.Items.Add("ChatGPT (Codex)");
            cmbProv.SelectedIndex = (activeKey == AiQuotaMonitorService.KeyGemini) ? 1 : ((activeKey == AiQuotaMonitorService.KeyChatGpt) ? 2 : 0);
            sp.Children.Add(cmbProv);

            CheckBox chkManual = new CheckBox
            {
                Content = L.T("aiq_cal_use_manual"),
                Foreground = MediaBrushes.White,
                Margin = new Thickness(0, 0, 0, 10)
            };
            sp.Children.Add(chkManual);

            TextBox txt5Pct = MakeCalRow(sp, L.T("aiq_cal_5h_pct"), "100");
            TextBox txt5Min = MakeCalRow(sp, L.T("aiq_cal_5h_mins"), "300");
            TextBox txt7Pct = MakeCalRow(sp, L.T("aiq_cal_7d_pct"), "100");
            TextBox txt7Hrs = MakeCalRow(sp, L.T("aiq_cal_7d_hrs"), "168");

            Func<string> getSelectedKey = delegate
            {
                return (cmbProv.SelectedIndex == 1) ? AiQuotaMonitorService.KeyGemini
                     : ((cmbProv.SelectedIndex == 2) ? AiQuotaMonitorService.KeyChatGpt : AiQuotaMonitorService.KeyClaude);
            };

            Action loadProviderFields = delegate
            {
                string pk = getSelectedKey();
                AiProviderCalibration c = _cfg.GetOrCreateCalibration(pk);
                DateTime nowUtc = DateTime.UtcNow;
                chkManual.IsChecked = c.UseManualOverride;
                double rem5 = AiQuotaMonitorService.ComputeRemainingPercent(c.FiveHourPercent);
                txt5Pct.Text = Math.Round(rem5 < 0.0 ? 100.0 : rem5).ToString(CultureInfo.InvariantCulture);
                DateTime? r5 = AiQuotaMonitorService.ParseIsoUtc(c.FiveHourResetIsoUtc);
                int m5 = (r5.HasValue && r5.Value > nowUtc) ? (int)Math.Round((r5.Value - nowUtc).TotalMinutes) : 300;
                txt5Min.Text = m5.ToString(CultureInfo.InvariantCulture);

                double rem7 = AiQuotaMonitorService.ComputeRemainingPercent(c.SevenDayPercent);
                txt7Pct.Text = Math.Round(rem7 < 0.0 ? 100.0 : rem7).ToString(CultureInfo.InvariantCulture);
                DateTime? r7 = AiQuotaMonitorService.ParseIsoUtc(c.SevenDayResetIsoUtc);
                int h7 = (r7.HasValue && r7.Value > nowUtc) ? (int)Math.Round((r7.Value - nowUtc).TotalHours) : 168;
                txt7Hrs.Text = h7.ToString(CultureInfo.InvariantCulture);
            };
            cmbProv.SelectionChanged += delegate { loadProviderFields(); };
            loadProviderFields();

            // One-click "Start 5h Window Now" helper
            Button btnStart5h = new Button
            {
                Content = L.T("aiq_cal_start_now"),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 4, 0, 12),
                Cursor = Cursors.Hand
            };
            btnStart5h.Click += delegate
            {
                chkManual.IsChecked = true;
                txt5Min.Text = "300";
                double curRem;
                if (!double.TryParse(txt5Pct.Text, out curRem) || curRem >= 100.0) txt5Pct.Text = "95";
            };
            sp.Children.Add(btnStart5h);

            StackPanel foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnCancel = new Button { Content = L.T("btn_cancel"), Width = 78, Height = 28, Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand };
            btnCancel.Click += delegate { dlg.Close(); };
            Button btnSave = new Button { Content = L.T("aiq_btn_save"), Width = 86, Height = 28, Cursor = Cursors.Hand };
            btnSave.Click += delegate
            {
                string pk = getSelectedKey();
                AiProviderCalibration c = _cfg.GetOrCreateCalibration(pk);
                c.UseManualOverride = (chkManual.IsChecked == true);
                double rem5 = 100.0, rem7 = 100.0;
                double.TryParse(txt5Pct.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out rem5);
                double.TryParse(txt7Pct.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out rem7);
                rem5 = Math.Max(0.0, Math.Min(100.0, rem5));
                rem7 = Math.Max(0.0, Math.Min(100.0, rem7));

                DateTime nowUtc = DateTime.UtcNow;
                DateTime? r5Utc = AiQuotaMonitorService.ParseFlexibleResetInput(txt5Min.Text, false, 300.0, nowUtc);
                DateTime? r7Utc = AiQuotaMonitorService.ParseFlexibleResetInput(txt7Hrs.Text, true, 168.0, nowUtc);

                // Stored internally as used% so auto-rollover cleanly resets used% -> 0 (remaining -> 100%)
                c.FiveHourPercent = Math.Round(100.0 - rem5, 1);
                c.FiveHourResetIsoUtc = r5Utc.HasValue ? r5Utc.Value.ToString("o", CultureInfo.InvariantCulture) : "";
                c.SevenDayPercent = Math.Round(100.0 - rem7, 1);
                c.SevenDayResetIsoUtc = r7Utc.HasValue ? r7Utc.Value.ToString("o", CultureInfo.InvariantCulture) : "";

                if (_host != null) AppDataStore.Save(_host.Config);
                RefreshUiFromSnapshots(DateTime.UtcNow);
                dlg.Close();
            };
            foot.Children.Add(btnCancel);
            foot.Children.Add(btnSave);
            sp.Children.Add(foot);

            dlg.Content = sp;
            dlg.ShowDialog();
        }

        private static TextBox MakeCalRow(StackPanel parent, string label, string defVal)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            TextBlock tb = new TextBlock { Text = label, FontSize = 11.8, VerticalAlignment = VerticalAlignment.Center, Foreground = MediaBrushes.White };
            Grid.SetColumn(tb, 0);
            g.Children.Add(tb);
            TextBox box = new TextBox { Text = defVal, Padding = new Thickness(6, 3, 6, 3), FontSize = 12 };
            Grid.SetColumn(box, 1);
            g.Children.Add(box);
            parent.Children.Add(g);
            return box;
        }

        public void ForceClose()
        {
            _allowClose = true;
            if (_renderingHooked) { FrameClock.Release(this); _renderingHooked = false; }
            if (_secondTimer != null) { _secondTimer.Stop(); _secondTimer = null; }
            if (_pollTimer != null) { _pollTimer.Stop(); _pollTimer = null; }
            if (_zOrderTimer != null) { _zOrderTimer.Stop(); _zOrderTimer = null; }
            if (_chrome != null) { _chrome.Dispose(); }
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
        }
    }
}
