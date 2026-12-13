using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Flagship floating GlassDesk Desktop Clock &amp; Lunar Date Widget.
    /// Inspired by open-source Liquid Glass &amp; Rainmeter clocks (liquid-glass-clock, Svtter/time-clock),
    /// natively built with zero external dependencies, Chinese Lunar Calendar, 3 visual styles (Glass / Neon / Minimal),
    /// live glowing 60-second neon progress filament, drag-snap, and independent on/off switch.
    /// </summary>
    public sealed class ClockWidgetWindow : Window
    {
        private const double BaseWidth = 308.0;
        private const double BaseHeight = 124.0;

        private static readonly string[] LunarMonths = new string[]
        {
            "正月", "二月", "三月", "四月", "五月", "六月",
            "七月", "八月", "九月", "十月", "冬月", "腊月"
        };
        private static readonly string[] LunarDays = new string[]
        {
            "初一", "初二", "初三", "初四", "初五", "初六", "初七", "初八", "初九", "初十",
            "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十",
            "廿一", "廿二", "廿三", "廿四", "廿五", "廿六", "廿七", "廿八", "廿九", "三十"
        };
        private static readonly string[] WeekdaysZh = new string[] { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };

        private readonly GlassDeskHost _host;
        private readonly ClockWidgetSettings _cfg;

        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private GlassWidgetChrome _chrome;
        private TextBlock _timeMainTxt;
        private TextBlock _timeSecTxt;
        private TextBlock _ampmTxt;
        private TextBlock _dateLineTxt;
        private Border _secTrack;
        private Border _secFill;

        private DispatcherTimer _tickTimer;
        private DispatcherTimer _zOrderTimer;
        private bool _allowClose = false;
        private bool _isDragging = false;
        private bool _isFullscreenSuppressed = false;
        private bool _renderingHooked = false;
        private double _lastFrameSec = 0.0;
        private readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
        private long _lastSecond = -1;

        public IntPtr WindowHandlePublic { get { return _hwnd; } }

        public ClockWidgetWindow(GlassDeskHost host)
        {
            _host = host;
            _cfg = (_host != null && _host.Config != null && _host.Config.ClockWidget != null)
                ? _host.Config.ClockWidget
                : ClockWidgetSettings.CreateDefault();

            Title = "GlassDesk Clock Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = false;

            ApplyScaledDimensions();
            BuildUi();
            PositionFromConfig(false);

            SourceInitialized += OnSourceInitialized;
            Loaded += delegate
            {
                ApplyTheme();
                UpdateClockText(true);
                SyncTimerState();
            };
            IsVisibleChanged += delegate
            {
                if (_chrome != null) _chrome.OnVisibilityChanged(IsVisible);
                SyncTimerState();
                if (IsVisible) ApplyTheme();
            };
            LocationChanged += delegate { if (_chrome != null && !_isDragging) _chrome.SyncPositionOnly(this); };
            MouseMove += delegate(object s, MouseEventArgs ev) { if (_chrome != null) _chrome.OnMouseMove(ev.GetPosition(this)); SyncChromeLoop(); };
            MouseLeave += delegate { if (_chrome != null) _chrome.OnMouseLeave(); SyncChromeLoop(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs ev)
            {
                if (!_allowClose)
                {
                    ev.Cancel = true;
                    if (_host != null) _host.SetClockWidgetEnabled(false);
                }
            };
        }

        /// <summary>
        /// Pure zero-dependency Chinese Lunar date formatter using built-in .NET ChineseLunisolarCalendar (unit-testable!).
        /// </summary>
        public static string FormatChineseLunarDate(DateTime dt)
        {
            try
            {
                ChineseLunisolarCalendar cal = new ChineseLunisolarCalendar();
                if (dt < cal.MinSupportedDateTime || dt > cal.MaxSupportedDateTime) return "";
                int year = cal.GetYear(dt);
                int month = cal.GetMonth(dt);
                int day = cal.GetDayOfMonth(dt);
                int leapMonth = cal.GetLeapMonth(year);
                bool isLeap = false;
                if (leapMonth > 0)
                {
                    if (month == leapMonth) { isLeap = true; month--; }
                    else if (month > leapMonth) { month--; }
                }
                string mStr = (month >= 1 && month <= 12) ? LunarMonths[month - 1] : (month + "月");
                string dStr = (day >= 1 && day <= 30) ? LunarDays[day - 1] : (day + "日");
                return "农历" + (isLeap ? "闰" : "") + mStr + dStr;
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "ClockWidgetWindow");
                return "";
            }
        }

        public static void FormatClockParts(DateTime now, bool use24h, out string hhmm, out string ss, out string ampm)
        {
            int h = now.Hour;
            if (use24h)
            {
                hhmm = string.Format("{0:D2}:{1:D2}", h, now.Minute);
                ampm = "";
            }
            else
            {
                ampm = (h >= 12) ? "PM" : "AM";
                int h12 = h % 12;
                if (h12 == 0) h12 = 12;
                hhmm = string.Format("{0:D2}:{1:D2}", h12, now.Minute);
            }
            ss = string.Format("{0:D2}", now.Second);
        }

        private void ApplyScaledDimensions()
        {
            double sc = Math.Max(0.75, Math.Min(1.50, _cfg.ScalePercent / 100.0));
            Width = Math.Round(BaseWidth * sc);
            Height = Math.Round(BaseHeight * sc);
        }

        private void BuildUi()
        {
            Grid root = new Grid { Margin = new Thickness(16, 10, 16, 10) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Row 0: Crisp Hero Digital Time (HH:MM + :SS + AM/PM)
            StackPanel timeRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _timeMainTxt = new TextBlock
            {
                Text = "00:00",
                FontSize = 46,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI"),
                Foreground = MediaBrushes.White,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            timeRow.Children.Add(_timeMainTxt);

            StackPanel sideTime = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(5, 0, 0, 8.5)
            };
            _ampmTxt = new TextBlock
            {
                Text = "",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(205, 160, 226, 255)),
                Visibility = Visibility.Collapsed
            };
            _timeSecTxt = new TextBlock
            {
                Text = "00",
                FontSize = 18.5,
                FontWeight = FontWeights.Medium,
                FontFamily = new FontFamily("Segoe UI, Consolas"),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(225, 210, 236, 255))
            };
            sideTime.Children.Add(_ampmTxt);
            sideTime.Children.Add(_timeSecTxt);
            timeRow.Children.Add(sideTime);

            TextStyles.Role(timeRow, 2);
            var timeFit = new Viewbox { Child = timeRow, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            Grid.SetRow(timeFit, 0);
            root.Children.Add(timeFit);

            // Row 1: Date + Weekday + Optional Chinese Lunar Date
            _dateLineTxt = new TextBlock
            {
                Text = "",
                FontSize = 11.8,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(215, 224, 234, 248)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 7)
            };
            Grid.SetRow(_dateLineTxt, 1);
            root.Children.Add(_dateLineTxt);

            // Row 2: Sleek luminous 60-second neon progress filament
            _secTrack = new Border
            {
                Height = 3.0,
                CornerRadius = new CornerRadius(1.5),
                Background = new SolidColorBrush(MediaColor.FromArgb(46, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ClipToBounds = true
            };
            _secFill = new Border
            {
                Height = 3.0,
                Width = 10.0,
                CornerRadius = new CornerRadius(1.5),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _secTrack.Child = _secFill;
            Grid.SetRow(_secTrack, 2);
            root.Children.Add(_secTrack);

            _chrome = new GlassWidgetChrome(root, 16.0);
            _chrome.FestivalLayer.Surface = OceanSurface.Clock;
            Content = _chrome.OuterBorder;

            MouseLeftButtonDown += OnWindowMouseLeftButtonDown;
            MouseRightButtonUp += OnWindowRightClick;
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
            ApplyTheme();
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

        private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _cfg.Locked) return;
            if (e.ClickCount == 2)
            {
                string next = (_cfg.Style == "glass") ? "neon" : ((_cfg.Style == "neon") ? "minimal" : "glass");
                SetStyle(next);
                e.Handled = true;
                return;
            }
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
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ClockWidgetWindow"); }
            finally
            {
                _isDragging = false;
                ApplyTheme();
            }
        }

        private void OnWindowRightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ContextMenu cm = new ContextMenu();

            MenuItem styleSub = new MenuItem { Header = L.T("clock_menu_style") };
            string[] styles = new string[] { "glass", "neon", "minimal" };
            for (int i = 0; i < styles.Length; i++)
            {
                string st = styles[i];
                MenuItem si = new MenuItem { Header = L.T("clock_style_" + st), IsChecked = (_cfg.Style == st) };
                si.Click += delegate { SetStyle(st); };
                styleSub.Items.Add(si);
            }
            cm.Items.Add(styleSub);

            MenuItem mi24 = new MenuItem { Header = L.T("clock_opt_24h"), IsChecked = _cfg.Use24Hour };
            mi24.Click += delegate { _cfg.Use24Hour = !_cfg.Use24Hour; UpdateClockText(true); SaveAndNotify(); };
            cm.Items.Add(mi24);

            MenuItem miSec = new MenuItem { Header = L.T("clock_opt_seconds"), IsChecked = _cfg.ShowSeconds };
            miSec.Click += delegate { _cfg.ShowSeconds = !_cfg.ShowSeconds; UpdateClockText(true); SaveAndNotify(); };
            cm.Items.Add(miSec);

            MenuItem miLunar = new MenuItem { Header = L.T("clock_opt_lunar"), IsChecked = _cfg.ShowLunar };
            miLunar.Click += delegate { _cfg.ShowLunar = !_cfg.ShowLunar; UpdateClockText(true); SaveAndNotify(); };
            cm.Items.Add(miLunar);

            MenuItem scaleSub = new MenuItem { Header = L.T("widget_menu_scale") };
            int[] scales = new int[] { 80, 100, 120, 140 };
            for (int i = 0; i < scales.Length; i++)
            {
                int pct = scales[i];
                MenuItem si = new MenuItem { Header = pct + "%", IsChecked = (_cfg.ScalePercent == pct) };
                si.Click += delegate { SetScalePercent(pct); };
                scaleSub.Items.Add(si);
            }
            cm.Items.Add(scaleSub);

            cm.Items.Add(new Separator());
            MenuItem pinMi = new MenuItem { Header = L.T("pin_desktop"), IsChecked = _cfg.PinToDesktop };
            pinMi.Click += delegate { _cfg.PinToDesktop = !_cfg.PinToDesktop; ApplyZOrder(); SaveAndNotify(); };
            cm.Items.Add(pinMi);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsChecked = _cfg.Locked };
            lockMi.Click += delegate { _cfg.Locked = !_cfg.Locked; SaveAndNotify(); };
            cm.Items.Add(lockMi);

            MenuItem hideMi = new MenuItem { Header = L.T("clock_menu_hide") };
            hideMi.Click += delegate { if (_host != null) _host.SetClockWidgetEnabled(false); };
            cm.Items.Add(hideMi);

            MenuItem setMi = new MenuItem { Header = L.T("tray_open_settings") };
            setMi.Click += delegate { if (_host != null) _host.OpenWidgetSettings("studio_clock"); };
            cm.Items.Add(setMi);

            cm.IsOpen = true;
        }

        private void SaveAndNotify()
        {
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void SetStyle(string style)
        {
            _cfg.Style = ClockWidgetSettings.NormalizeStyle(style);
            ApplyTheme();
            UpdateClockText(true);
            SaveAndNotify();
        }

        public void SetScalePercent(int pct)
        {
            _cfg.ScalePercent = Math.Max(75, Math.Min(150, pct));
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme();
            UpdateClockText(true);
            SaveAndNotify();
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
                // Clean top-left position (stacked cleanly above Music Widget, clear of bottom Dock & right FileBox!)
                Left = Math.Round(wa.Left + 28.0);
                Top = Math.Round(wa.Top + 28.0);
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
            }
        }

        public void SetFullscreenSuppressed(bool suppressed)
        {
            if (_isFullscreenSuppressed == suppressed) return;
            _isFullscreenSuppressed = suppressed;
            if (suppressed)
            {
                if (IsVisible) Hide();
            }
            else if (_cfg.Enabled && !IsVisible)
            {
                Show();
                ApplyTheme();
                UpdateClockText(true);
            }
            SyncTimerState();
        }

        public void ApplyLanguage()
        {
            UpdateClockText(true);
        }

        private ThemeSettings _previewThemeDraft = null;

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
            ApplyTheme();
        }

        public void ClearLivePreviewDraft()
        {
            _previewThemeDraft = null;
            ApplyTheme();
        }

        private double ResolveCornerRadius()
        {
            if (_host != null && _host.Config != null && _host.Config.Dock != null)
            {
                return Math.Max(0.0, Math.Min(22.0, _host.Config.Dock.CornerRadius));
            }
            return 16.0;
        }

        public void BeginLiveColorPreview() { if (_chrome != null) _chrome.BeginLiveColorPreview(ActiveTheme); }
        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark) { if (_chrome != null) _chrome.UpdateLiveColorPreview(this, ActiveTheme, r, g, b, previewAlpha, isDark); }
        public void EndLiveColorPreview() { if (_chrome != null) _chrome.EndLiveColorPreview(); ApplyTheme(); }
        public void BeginLiveBorderPreview() { if (_chrome != null) _chrome.BeginLiveBorderPreview(ActiveTheme, _hwnd); }
        public void UpdateLiveBorderPreview(byte r, byte g, byte b) { if (_chrome != null) _chrome.UpdateLiveBorderPreview(this, ActiveTheme, r, g, b); }
        public void EndLiveBorderPreview() { if (_chrome != null) _chrome.EndLiveBorderPreview(); ApplyTheme(); }

        public void ApplyTheme()
        {
            if (_chrome == null) return;
            ThemeSettings active = ActiveTheme;
            double sc = Math.Max(0.75, Math.Min(1.50, _cfg.ScalePercent / 100.0));
            TextStyles.BaseSize(_timeMainTxt, Math.Round(46.0 * sc));
            TextStyles.BaseSize(_timeSecTxt, Math.Round(18.5 * sc));
            TextStyles.BaseSize(_dateLineTxt, Math.Round(11.6 * sc));

            string st = ClockWidgetSettings.NormalizeStyle(_cfg.Style);
            bool btthNow = FestivalEngine.IsBtthActive();

            // Neon progress filament gradient
            LinearGradientBrush barGrad = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0.5), EndPoint = new MediaPoint(1, 0.5) };
            if (OceanTheme.Active)
            {
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(86, 169, 255), 0.0));
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(68, 251, 218), 0.55));
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 194, 144), 1.0));
            }
            else if (btthNow)
            {
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(32, 228, 255), 0.0));
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 210, 108), 0.52));
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 76, 38), 1.0));
            }
            else
            {
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(28, 240, 255), 0.0));
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(152, 98, 255), 0.55));
                barGrad.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 86, 212), 1.0));
            }
            barGrad.Freeze();
            _secFill.Background = barGrad;

            if (st == "minimal")
            {
                _chrome.SetMinimalOverride(true, _hwnd);
                _timeMainTxt.Foreground = MediaBrushes.White;
                _timeMainTxt.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 1.5, Opacity = 0.72 };
                _timeSecTxt.Foreground = new SolidColorBrush(MediaColor.FromArgb(235, 216, 240, 255));
                _dateLineTxt.Foreground = new SolidColorBrush(MediaColor.FromArgb(235, 242, 246, 255));
                _dateLineTxt.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 1, Opacity = 0.72 };
                SyncChromeLoop();
                return;
            }

            _chrome.SetMinimalOverride(false, _hwnd);
            bool isStarry, isStarryDay, btth;
            ResolvedGlassStyle style = _chrome.ApplyTheme(
                this, _hwnd, active, _cfg.PinToDesktop, ResolveCornerRadius(),
                _isDragging, st == "neon", false,
                out isStarry, out isStarryDay, out btth);

            if (st == "neon")
            {
                if (!isStarry && !btth && !OceanTheme.Active && string.Equals(active.BorderMode ?? "normal", "normal", StringComparison.OrdinalIgnoreCase) && !ThemeEngine.IsLiquidMaterial(active))
                {
                    _chrome.OuterBorder.BorderBrush = barGrad;
                    _chrome.OuterBorder.BorderThickness = new Thickness(1.2);
                }
                LinearGradientBrush neonText = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0), EndPoint = new MediaPoint(1, 0.8) };
                if (OceanTheme.Active)
                {
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(141, 244, 255), 0.0));
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(246, 255, 242), 0.6));
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 215, 171), 1.0));
                }
                else if (btth)
                {
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(118, 246, 255), 0.0));
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 232, 152), 0.52));
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 118, 72), 1.0));
                }
                else
                {
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(76, 248, 255), 0.0));
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(186, 134, 255), 0.55));
                    neonText.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 112, 224), 1.0));
                }
                neonText.Freeze();
                _timeMainTxt.Foreground = neonText;
                _timeMainTxt.Effect = new DropShadowEffect
                {
                    Color = btth ? MediaColor.FromRgb(255, 162, 54) : MediaColor.FromRgb(42, 212, 255),
                    BlurRadius = 14, ShadowDepth = 0, Opacity = 0.72
                };
                _timeSecTxt.Foreground = new SolidColorBrush(btth ? MediaColor.FromRgb(255, 216, 132) : MediaColor.FromRgb(138, 238, 255));
                _dateLineTxt.Foreground = new SolidColorBrush(MediaColor.FromArgb(220, 224, 236, 255));
                _dateLineTxt.Effect = null;
            }
            else
            {
                bool dark = style.IsDarkBackground || btth;
                _timeMainTxt.Foreground = dark ? MediaBrushes.White : new SolidColorBrush(MediaColor.FromRgb(22, 28, 42));
                _timeMainTxt.Effect = dark
                    ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 1, Opacity = 0.35 }
                    : null;
                _timeSecTxt.Foreground = dark
                    ? new SolidColorBrush(MediaColor.FromArgb(220, 186, 228, 255))
                    : new SolidColorBrush(MediaColor.FromArgb(200, 48, 68, 102));
                _dateLineTxt.Foreground = dark
                    ? new SolidColorBrush(MediaColor.FromArgb(215, 222, 232, 248))
                    : new SolidColorBrush(MediaColor.FromArgb(210, 40, 52, 72));
                _dateLineTxt.Effect = null;
            }
            SyncChromeLoop();
        }

        private void SyncChromeLoop()
        {
            bool need = (_chrome != null) && _chrome.NeedsAnimationTick(IsVisible && _cfg.Enabled, _isFullscreenSuppressed, IsMouseOver);
            if (need && !_renderingHooked)
            {
                _lastFrameSec = _sw.Elapsed.TotalSeconds;
                FrameClock.Request(this, OnChromeTick);
                _renderingHooked = true;
            }
            else if (!need && _renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        private void OnChromeTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isDragging || RenderPerformance.IsPausedForLock) { SyncChromeLoop(); return; }
            double now = _sw.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameSec, out dt)) return;
            if (_chrome != null) _chrome.Tick(dt, now, IsMouseOver);
            SyncChromeLoop();
        }

        private void SyncTimerState()
        {
            bool active = IsVisible && _cfg.Enabled && !_isFullscreenSuppressed;
            if (active)
            {
                if (_tickTimer == null)
                {
                    _tickTimer = new DispatcherTimer();
                    _tickTimer.Tick += delegate
                    {
                        DateTime now = DateTime.Now;
                        if (!RenderPerformance.IsPausedForLock) UpdateClockTextForTime(now, false);
                        _tickTimer.Interval = TimeSpan.FromMilliseconds(1001 - now.Millisecond);
                    };
                }
                if (!_tickTimer.IsEnabled)
                {
                    UpdateClockText(true);
                    _tickTimer.Interval = TimeSpan.FromMilliseconds(1001 - DateTime.Now.Millisecond);
                    _tickTimer.Start();
                }
            }
            else if (_tickTimer != null && _tickTimer.IsEnabled)
            {
                _tickTimer.Stop();
            }
            SyncChromeLoop();
        }

        private void UpdateClockText(bool force)
        {
            UpdateClockTextForTime(DateTime.Now, force);
        }

        internal void SetPreviewTime(DateTime now)
        {
            ApplyTheme();
            UpdateClockTextForTime(now, true);
        }

        private void UpdateClockTextForTime(DateTime now, bool force)
        {
            long second = now.Ticks / TimeSpan.TicksPerSecond;
            if (!force && second == _lastSecond) return;
            _lastSecond = second;

            string hhmm, ss, ampm;
            FormatClockParts(now, _cfg.Use24Hour, out hhmm, out ss, out ampm);
            _timeMainTxt.Text = hhmm;
            _timeSecTxt.Text = ss;
            _timeSecTxt.Visibility = _cfg.ShowSeconds ? Visibility.Visible : Visibility.Collapsed;
            _ampmTxt.Text = ampm;
            _ampmTxt.Visibility = string.IsNullOrEmpty(ampm) ? Visibility.Collapsed : Visibility.Visible;

            bool isZh = (L.CurrentLanguage != null && L.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            string dateStr;
            if (isZh)
            {
                string wk = WeekdaysZh[(int)now.DayOfWeek];
                dateStr = string.Format("{0}年{1:D2}月{2:D2}日 {3}", now.Year, now.Month, now.Day, wk);
                if (_cfg.ShowLunar)
                {
                    string lunar = FormatChineseLunarDate(now);
                    if (!string.IsNullOrEmpty(lunar)) dateStr += " · " + lunar;
                }
            }
            else
            {
                dateStr = now.ToString("ddd, MMM dd, yyyy", CultureInfo.InvariantCulture);
            }
            _dateLineTxt.Text = dateStr;

            // Smooth 60-second luminous progress bar width
            double trackW = (_secTrack != null && _secTrack.ActualWidth > 20.0) ? _secTrack.ActualWidth : Math.Max(120.0, Width - 34.0);
            double frac = (now.Second + now.Millisecond / 1000.0) / 60.0;
            if (_secFill != null) _secFill.Width = Math.Max(4.0, trackW * Math.Max(0.02, Math.Min(1.0, frac)));
        }

        public void ForceClose()
        {
            _allowClose = true;
            if (_renderingHooked) { FrameClock.Release(this); _renderingHooked = false; }
            if (_tickTimer != null) { _tickTimer.Stop(); _tickTimer = null; }
            if (_zOrderTimer != null) { _zOrderTimer.Stop(); _zOrderTimer = null; }
            if (_chrome != null) _chrome.Dispose();
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ClockWidgetWindow"); }
        }
    }
}
