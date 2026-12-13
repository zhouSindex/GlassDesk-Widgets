using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    /// <summary>
    /// Flagship Multi-Account GlassDesk AI Quota Remaining Widget for Claude, Gemini, and ChatGPT (Codex).
    /// Features:
    /// - Multi-account isolated profiles (`CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `GEMINI_CLI_HOME`) with in-widget One-Click Official Login
    /// - 2 display modes: Tiled All Accounts (`all`) OR Per-Provider Interactive Pill Switcher (`tabs`)
    /// - 100% honest remaining-quota energy bars (5h &amp; 7d + live exact recovery countdowns, zero guessed numbers)
    /// - Full Conveyor/FileBox theme, border, lace, Liquid Glass glint, festival particle, and mini-charm inheritance via GlassWidgetChrome.
    /// </summary>
    public sealed partial class AiQuotaWidgetWindow : Window
    {
        private const double BaseWidth = 356.0;
        private const double BaseHeaderH = 38.0;
        private const double BaseCardH = 94.0;
        private const double BaseTabCardH = 120.0;
        private const double BaseCompactH = 40.0;
        private const double MaxBodyHeight = 520.0;

        private sealed class AccountCardUi
        {
            public AiProviderSnapshot Current;
            public double LastFive = double.NaN, LastSeven = double.NaN;
            public string AccountId;
            public string ProviderKey;
            public MediaColor BrandColor;
            public Border Card;
            public TextBlock NameLbl;
            public Border AliasPill;
            public TextBlock AliasLbl;
            public Border StatusPill;
            public TextBlock StatusLbl;
            public WrapPanel TabsRow;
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
        private readonly List<AccountCardUi> _cards = new List<AccountCardUi>();
        private readonly List<Button> _headerBtns = new List<Button>();

        private GlassWidgetChrome _chrome;
        private Grid _rootGrid;
        private Border _headerBar;
        private MediaImage _themeEmblem;
        private TextBlock _titleLabel;
        private TextBlock _compactSummaryTxt;
        private ScrollViewer _cardsScroller;
        private StackPanel _cardsStack;
        private Button _btnAddAcct;
        private Button _btnMode;
        private Button _btnRefresh;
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
        private bool _lastIsDark = true;
        private ThemeSettings _previewThemeDraft = null;
        private string _lastTopologySignature = "";

        public IntPtr WindowHandlePublic { get { return _hwnd; } }

        public AiQuotaWidgetWindow(GlassDeskHost host)
        {
            _host = host;
            _cfg = (_host != null && _host.Config != null && _host.Config.AiQuotaWidget != null)
                ? _host.Config.AiQuotaWidget
                : AiQuotaWidgetSettings.CreateDefault();
            _cfg.EnsureAccountsInitialized();

            Title = "GlassDesk AI Quota Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = false;

            BuildUi();
            RebuildCardsIfNeeded(true);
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
                if (IsVisible)
                {
                    ApplyTheme(false);
                    if (IsLoaded && _lastClock != DateTime.MinValue) TickCountdowns(DateTime.UtcNow);
                }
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
            _cfg.EnsureAccountsInitialized();
            ContextMenu cm = new ContextMenu();

            MenuItem miAccts = new MenuItem { Header = L.T("aiq_menu_accounts"), FontWeight = FontWeights.SemiBold };
            miAccts.Click += delegate { OpenAccountManagerDialog(""); };
            cm.Items.Add(miAccts);

            MenuItem miRefresh = new MenuItem { Header = L.T("aiq_menu_refresh") };
            miRefresh.Click += delegate { TriggerPollNow(true); };
            cm.Items.Add(miRefresh);

            MenuItem modeSub = new MenuItem { Header = L.T("aiq_menu_display_mode") };
            bool isTabs = (AiQuotaWidgetSettings.NormalizeDisplayMode(_cfg.DisplayMode) == "tabs");
            MenuItem mAll = new MenuItem { Header = L.T("aiq_mode_all"), IsChecked = !isTabs };
            mAll.Click += delegate { SetDisplayMode("all"); };
            MenuItem mTabs = new MenuItem { Header = L.T("aiq_mode_tabs"), IsChecked = isTabs };
            mTabs.Click += delegate { SetDisplayMode("tabs"); };
            modeSub.Items.Add(mAll);
            modeSub.Items.Add(mTabs);
            cm.Items.Add(modeSub);

            MenuItem miCompact = new MenuItem { Header = L.T("aiq_menu_compact"), IsChecked = _cfg.CompactMode };
            miCompact.Click += delegate { SetCompactMode(!_cfg.CompactMode); };
            cm.Items.Add(miCompact);

            cm.Items.Add(new Separator());

            // Show/Hide individual configured accounts
            MenuItem provSub = new MenuItem { Header = L.T("aiq_menu_providers") };
            for (int i = 0; i < _cfg.Accounts.Count; i++)
            {
                AiQuotaAccountConfig acc = _cfg.Accounts[i];
                if (acc == null) continue;
                string lbl = AiQuotaMonitorService.GetDefaultDisplayName(acc.ProviderKey);
                if (!string.IsNullOrWhiteSpace(acc.Label)) lbl += " · " + acc.Label.Trim();
                MenuItem ai = new MenuItem { Header = lbl, IsChecked = acc.Visible };
                ai.Click += delegate
                {
                    acc.Visible = !acc.Visible;
                    RebuildAndRelayout(true);
                    SaveAndNotify();
                };
                provSub.Items.Add(ai);
            }
            cm.Items.Add(provSub);

            // Corner radius (inherited from Conveyor)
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
            setMi.Click += delegate { if (_host != null) _host.OpenWidgetSettings("studio_quota"); };
            cm.Items.Add(setMi);

            cm.IsOpen = true;
        }

        public void SetDisplayMode(string mode)
        {
            _cfg.DisplayMode = AiQuotaWidgetSettings.NormalizeDisplayMode(mode);
            RebuildAndRelayout(true);
            SaveAndNotify();
        }

        public void SetCompactMode(bool compact)
        {
            _cfg.CompactMode = compact;
            if (_cardsScroller != null) _cardsScroller.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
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

        public void RebuildAndRelayout(bool forceCards)
        {
            RebuildCardsIfNeeded(forceCards);
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme(false);
            RefreshUiFromSnapshots(DateTime.UtcNow);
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
            if (_btnAddAcct != null) _btnAddAcct.ToolTip = L.T("aiq_tip_accounts");
            if (_btnMode != null) _btnMode.ToolTip = L.T("aiq_tip_mode");
            if (_btnRefresh != null) _btnRefresh.ToolTip = L.T("aiq_tip_refresh");
            if (_btnFold != null) _btnFold.ToolTip = L.T("aiq_tip_compact");
            for (int i = 0; i < _cards.Count; i++)
            {
                _cards[i].FiveLbl.Text = L.T("aiq_win_5h");
                _cards[i].SevenLbl.Text = L.T("aiq_win_7d");
            }
            RefreshUiFromSnapshots(DateTime.UtcNow);
        }

        private DateTime _nextBoundary = DateTime.MaxValue;
        private DateTime _lastClock = DateTime.MinValue;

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
