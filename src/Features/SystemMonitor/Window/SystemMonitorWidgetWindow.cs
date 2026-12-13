using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    /// <summary>
    /// Low-overhead Desktop System Resource Monitor Widget (CPU / GPU+VRAM / RAM) with:
    /// - Shared AppScheduler adaptive sampling (2s normal / 1s expanded-interactive / 3s compact / 0 paused when hidden)
    /// - Single-flight background ThreadPool execution (zero dedicated thread, zero queue buildup)
    /// - Fixed-capacity 60-slot ring buffer sparklines &amp; click-to-expand Top-5 process leaderboard
    /// - Hysteresis alert states &amp; sustained high-load lightweight reminder
    /// - Safe two-tier manual memory optimization (Light default + Standard opt-in app picker), 60s cooldown &amp; 30s rebound tracking
    /// - Full GlassWidgetChrome theme inheritance + theme-specific ambient visuals (Ocean water level, Starry trails, BTTH flame intensity).
    /// </summary>
    public sealed partial class SystemMonitorWidgetWindow : Window
    {
        private const string SchedSampleKey = "sysmon_sample";
        private const string SchedReboundKey = "sysmon_rebound";
        private const string SchedStatusClearKey = "sysmon_status_clear";

        private const double BaseWidth = 332.0;
        private const double BaseHeaderH = 38.0;
        private const double BaseCompactH = 40.0;

        private sealed class MetricCardUi
        {
            public string MetricKey; // "cpu" | "gpu" | "memory"
            public MediaColor NormalColor;
            public Border Card;
            public Canvas FxCanvas;
            public Path FxPathPrimary;
            public Path FxPathSecondary;
            public TextBlock NameLbl;
            public Border TagPill;
            public TextBlock TagLbl;
            public TextBlock PctLbl;
            public TextBlock SubLbl;
            public Border GaugeTrack;
            public Border GaugeFill;
            public Grid VramRow;
            public TextBlock VramLbl;
            public Border VramTrack;
            public Border VramFill;
            public Canvas SparkCanvas;
            public Polygon SparkArea;
            public Polyline SparkLine;
            public double LastPercent;
        }

        private readonly GlassDeskHost _host;
        private readonly SystemMonitorWidgetSettings _cfg;
        private readonly SystemMetricsService _metrics = new SystemMetricsService();
        private readonly MemoryOptimizerService _optimizer = new MemoryOptimizerService();
        private readonly List<Button> _headerBtns = new List<Button>();

        private readonly double[] _histCpu = new double[MetricsHistory.DefaultCapacity];
        private readonly double[] _histGpu = new double[MetricsHistory.DefaultCapacity];
        private readonly double[] _histMem = new double[MetricsHistory.DefaultCapacity];
        private readonly double[] _histVram = new double[MetricsHistory.DefaultCapacity];

        private GlassWidgetChrome _chrome;
        private Grid _rootGrid;
        private Border _headerBar;
        private MediaImage _themeEmblem;
        private TextBlock _titleLabel;
        private TextBlock _compactSummaryTxt;
        private Button _btnOptimize;
        private Button _btnStdOpt;
        private Button _btnFold;
        private StackPanel _bodyPanel;
        private MetricCardUi _cpuCard;
        private MetricCardUi _gpuCard;
        private MetricCardUi _memCard;

        // Inline Top-5 process leaderboard panel
        private Border _topPanel;
        private TextBlock _topHeaderTxt;
        private StackPanel _topRowsStack;
        private string _expandedTopMetric = ""; // "" | "cpu" | "gpu" | "memory"

        // Smart sustained high-load banner & memory optimize feedback strip
        private Border _alertBanner;
        private TextBlock _alertBannerTxt;
        private Button _alertActionBtn;
        private Border _statusStrip;
        private TextBlock _statusStripTxt;

        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private bool _allowClose = false;
        private bool _disposed = false;
        private bool _isDragging = false;
        private bool _isFullscreenSuppressed = false;
        private bool _isMouseInteractive = false;
        private bool _renderingHooked = false;
        private bool _inApplyTheme = false;
        private bool _lastIsDark = true;
        private bool _lastIsOcean = false;
        private bool _lastIsStarry = false;
        private bool _lastIsBtth = false;
        private double _lastFrameSec = 0.0;
        private double _fxPhase = 0.0;
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private ThemeSettings _previewThemeDraft = null;
        private SystemMetricsSnapshot _previewOverrideSnapshot = null;
        private SystemMetricsSnapshot _lastRenderedSnapshot = SystemMetricsSnapshot.CreateEmpty(DateTime.MinValue);

        public IntPtr WindowHandlePublic { get { return _hwnd; } }
        internal SystemMetricsService MetricsService { get { return _metrics; } }
        internal MemoryOptimizerService OptimizerService { get { return _optimizer; } }

        public SystemMonitorWidgetWindow(GlassDeskHost host)
        {
            _host = host;
            _cfg = (_host != null && _host.Config != null && _host.Config.SystemMonitorWidget != null)
                ? _host.Config.SystemMonitorWidget
                : SystemMonitorWidgetSettings.CreateDefault();

            Title = "GlassDesk System Monitor Widget";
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
                RenderSnapshot(_lastRenderedSnapshot);
                SyncSchedulerAndLoop();
            };
            IsVisibleChanged += delegate
            {
                if (_chrome != null) _chrome.OnVisibilityChanged(IsVisible);
                if (!IsVisible)
                {
                    PauseMonitoring();
                }
                else
                {
                    ApplyTheme(false);
                    _metrics.PrimeBaseline();
                    SyncSchedulerAndLoop();
                }
            };
            MouseEnter += delegate
            {
                _isMouseInteractive = true;
                SyncSchedulerAndLoop();
            };
            MouseLeave += delegate
            {
                _isMouseInteractive = false;
                if (_chrome != null) _chrome.OnMouseLeave();
                SyncSchedulerAndLoop();
            };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_chrome != null) _chrome.OnMouseMove(e.GetPosition(this));
            };
            LocationChanged += delegate
            {
                if (_chrome != null && !_isDragging) _chrome.SyncPositionOnly(this);
            };
            SizeChanged += delegate
            {
                if (_chrome != null && !_isDragging) _chrome.SyncPositionOnly(this);
                RedrawAllSparklines();
            };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!_allowClose)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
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

        public void SetFullscreenSuppressed(bool suppressed)
        {
            if (_isFullscreenSuppressed == suppressed) return;
            _isFullscreenSuppressed = suppressed;
            if (suppressed)
            {
                PauseMonitoring();
                if (IsVisible) Hide();
            }
            else if (_cfg.Enabled && !_disposed)
            {
                Show();
                ApplyTheme(false);
                _metrics.PrimeBaseline();
                SyncSchedulerAndLoop();
            }
        }

        public void PositionFromConfig(bool forceReset)
        {
            Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (!forceReset && _cfg.Left > -50000 && _cfg.Top > -50000)
            {
                Left = Math.Round(_cfg.Left);
                Top = Math.Round(_cfg.Top);
                EnsureVisibleOnConnectedMonitors(false);
                return;
            }
            Left = Math.Round(wa.Left + 28.0);
            Top = Math.Round(Math.Min(wa.Bottom - Height - 28.0, wa.Top + 136.0));
            _cfg.Left = Left;
            _cfg.Top = Top;
        }

        public void EnsureVisibleOnConnectedMonitors(bool forcePrimary)
        {
            if (forcePrimary)
            {
                PositionFromConfig(true);
                _metrics.RefreshGpuCatalog();
                return;
            }
            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(Left, Top, Width, Height, this, 64.0);
            if (Math.Abs(clamped.Left - Left) > 1.0 || Math.Abs(clamped.Top - Top) > 1.0)
            {
                Left = Math.Round(clamped.Left);
                Top = Math.Round(clamped.Top);
                _cfg.Left = Left;
                _cfg.Top = Top;
                if (_chrome != null) _chrome.SyncPositionOnly(this);
            }
            _metrics.RefreshGpuCatalog();
        }

        public void ApplyScaledDimensions()
        {
            double sc = Math.Max(0.75, Math.Min(1.40, _cfg.ScalePercent / 100.0));
            if (_bodyPanel != null)
            {
                _bodyPanel.Visibility = _cfg.CompactMode ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_rootGrid != null)
            {
                _rootGrid.Width = BaseWidth;
                _rootGrid.Height = double.NaN;
                _rootGrid.LayoutTransform = (Math.Abs(sc - 1.0) > 0.005) ? new ScaleTransform(sc, sc) : Transform.Identity;
            }

            double bodyH = _cfg.CompactMode ? 0.0 : ComputeExpandedBodyHeight();
            double unscaledH = _cfg.CompactMode ? BaseCompactH : (BaseHeaderH + bodyH);
            double targetW = Math.Round(BaseWidth * sc) + 2.0;
            double targetH = Math.Round(unscaledH * sc) + 2.0;

            bool sizeChanged = (Math.Abs(Width - targetW) > 0.5 || Math.Abs(Height - targetH) > 0.5);
            Width = targetW;
            Height = targetH;

            if (_rootGrid != null)
            {
                _rootGrid.Height = unscaledH;
            }

            if (sizeChanged && _chrome != null && !_inApplyTheme && IsLoaded)
            {
                ApplyTheme(false);
            }
        }

        private double ComputeExpandedBodyHeight()
        {
            if (_bodyPanel != null)
            {
                if (IsLoaded) UpdateLayout();
                _bodyPanel.Measure(new Size(BaseWidth, double.PositiveInfinity));
                double measured = Math.Ceiling(_bodyPanel.DesiredSize.Height);
                if (measured > 40.0)
                {
                    return Math.Min(680.0, measured + 2.0);
                }
            }
            // Fallback before visual tree exists
            double cardBase = _cfg.ShowSparklines ? 83.0 : 54.0;
            bool vramVisible = _cfg.ShowVram && (_gpuCard == null || _gpuCard.VramRow == null || _gpuCard.VramRow.Visibility == Visibility.Visible);
            double gpuExtra = vramVisible ? 20.0 : 0.0;
            double h = 16.0 + (cardBase * 3.0) + gpuExtra;
            if (!string.IsNullOrEmpty(_expandedTopMetric)) h += 148.0;
            if (_alertBanner != null && _alertBanner.Visibility == Visibility.Visible) h += 38.0;
            if (_statusStrip != null && _statusStrip.Visibility == Visibility.Visible) h += 34.0;
            return Math.Min(680.0, h);
        }

        public void ApplyLanguage()
        {
            if (_titleLabel != null)
            {
                _titleLabel.Text = L.T("sysmon_title");
                TextStyles.Role(_titleLabel, 0);
            }
            if (_btnOptimize != null) _btnOptimize.ToolTip = L.T("sysmon_tip_opt_light");
            if (_btnStdOpt != null) _btnStdOpt.ToolTip = L.T("sysmon_tip_opt_std");
            if (_btnFold != null) _btnFold.ToolTip = L.T("sysmon_tip_fold");
            if (_cpuCard != null) _cpuCard.NameLbl.Text = L.T("sysmon_cpu");
            if (_gpuCard != null) _gpuCard.NameLbl.Text = L.T("sysmon_gpu");
            if (_memCard != null) _memCard.NameLbl.Text = L.T("sysmon_ram");
            if (_compactSummaryTxt != null) TextStyles.Role(_compactSummaryTxt, 2);
            RenderSnapshot(_lastRenderedSnapshot);
        }

        // ==================== SHARED APPSCHEDULER ADAPTIVE SAMPLING ====================

        private void PauseMonitoring()
        {
            AppScheduler.Cancel(SchedSampleKey);
            _metrics.PauseAndReleaseResources();
            if (_renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        public void SyncSchedulerAndLoop()
        {
            if (_disposed) return;
            bool pausedOrSuppressed = _isFullscreenSuppressed || RenderPerformance.IsPausedForLock;
            bool interactive = _isMouseInteractive || !string.IsNullOrEmpty(_expandedTopMetric);
            TimeSpan interval = SystemMetricsService.ComputeSamplingInterval(
                IsVisible, _cfg.Enabled, pausedOrSuppressed, _cfg.CompactMode, interactive);

            if (interval <= TimeSpan.Zero)
            {
                PauseMonitoring();
                return;
            }

            // Prime on first activation so first sample arrives promptly (~180ms) with a real CPU delta
            TimeSpan firstDelay = (_metrics.TotalSampleCount == 0) ? TimeSpan.FromMilliseconds(180) : interval;
            if (_metrics.TotalSampleCount == 0) _metrics.PrimeBaseline();
            AppScheduler.ScheduleOnce(SchedSampleKey, firstDelay, OnScheduledSampleTick);
            SyncRenderLoopOnly();
        }

        private void OnScheduledSampleTick()
        {
            if (_disposed) return;
            bool pausedOrSuppressed = _isFullscreenSuppressed || RenderPerformance.IsPausedForLock;
            bool interactive = _isMouseInteractive || !string.IsNullOrEmpty(_expandedTopMetric);
            TimeSpan interval = SystemMetricsService.ComputeSamplingInterval(
                IsVisible, _cfg.Enabled, pausedOrSuppressed, _cfg.CompactMode, interactive);

            if (interval <= TimeSpan.Zero)
            {
                PauseMonitoring();
                return;
            }

            if (_previewOverrideSnapshot != null)
            {
                AppScheduler.ScheduleOnce(SchedSampleKey, interval, OnScheduledSampleTick);
                return;
            }

            _metrics.RequestSampleAsync(_cfg.GpuSelectionMode, _cfg.SmartAlertsEnabled, delegate(SystemMetricsSnapshot snap)
            {
                try
                {
                    if (_disposed || Dispatcher == null) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_disposed || !IsVisible || !_cfg.Enabled) return;
                        _lastRenderedSnapshot = snap;
                        RenderSnapshot(snap);
                        if (!string.IsNullOrEmpty(_expandedTopMetric))
                        {
                            RefreshTopProcessPanelAsync(_expandedTopMetric);
                        }
                        TimeSpan nextInterval = SystemMetricsService.ComputeSamplingInterval(
                            IsVisible, _cfg.Enabled, _isFullscreenSuppressed || RenderPerformance.IsPausedForLock,
                            _cfg.CompactMode, _isMouseInteractive || !string.IsNullOrEmpty(_expandedTopMetric));
                        if (nextInterval > TimeSpan.Zero)
                        {
                            AppScheduler.ScheduleOnce(SchedSampleKey, nextInterval, OnScheduledSampleTick);
                        }
                    }), DispatcherPriority.Background);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow"); }
            });
        }

        private void SyncRenderLoopOnly()
        {
            bool hasThemeFx = (!_cfg.CompactMode) && (_lastIsOcean || _lastIsStarry || _lastIsBtth) && !RenderPerformance.AllowStaticGlassOnly;
            bool chromeNeed = (_chrome != null) && _chrome.NeedsAnimationTick(IsVisible && _cfg.Enabled, _isFullscreenSuppressed, _isMouseInteractive);
            bool need = (!_disposed) && IsVisible && _cfg.Enabled && !_isFullscreenSuppressed && !RenderPerformance.IsPausedForLock && (chromeNeed || hasThemeFx);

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
            if (_disposed || !IsVisible || _isDragging || RenderPerformance.IsPausedForLock)
            {
                SyncRenderLoopOnly();
                return;
            }
            double now = _sw.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameSec, out dt)) return;

            if (_chrome != null) _chrome.Tick(dt, now, _isMouseInteractive);
            if (!_cfg.CompactMode && (_lastIsOcean || _lastIsStarry || _lastIsBtth))
            {
                _fxPhase += dt;
                if (_fxPhase > 10000.0) _fxPhase -= 10000.0;
                TickThemeMetricOverlays(_fxPhase);
            }
            SyncRenderLoopOnly();
        }

        public void SetCompactMode(bool compact)
        {
            _cfg.CompactMode = compact;
            if (compact) _expandedTopMetric = "";
            if (_topPanel != null) _topPanel.Visibility = Visibility.Collapsed;
            ApplyScaledDimensions();
            ApplyTheme(false);
            RenderSnapshot(_lastRenderedSnapshot);
            SyncSchedulerAndLoop();
            SaveAndNotify();
        }

        public void SetGpuSelectionMode(string mode)
        {
            _cfg.GpuSelectionMode = SystemMonitorWidgetSettings.NormalizeGpuSelectionMode(mode);
            SaveAndNotify();
            if (IsVisible && _cfg.Enabled) OnScheduledSampleTick();
        }

        public void SetShowSparklines(bool show)
        {
            _cfg.ShowSparklines = show;
            ApplySparklineVisibility();
            ApplyScaledDimensions();
            RedrawAllSparklines();
            SaveAndNotify();
        }

        public void SetShowVram(bool show)
        {
            _cfg.ShowVram = show;
            ApplyScaledDimensions();
            RenderSnapshot(_lastRenderedSnapshot);
            SaveAndNotify();
        }

        public void SetSmartAlertsEnabled(bool enabled)
        {
            _cfg.SmartAlertsEnabled = enabled;
            if (!enabled && _alertBanner != null)
            {
                _alertBanner.Visibility = Visibility.Collapsed;
                ApplyScaledDimensions();
            }
            SaveAndNotify();
        }

        private void SaveAndNotify()
        {
            if (_host != null)
            {
                AppDataStore.SaveDeferred(_host.Config, 180);
                _host.NotifySettingsChanged();
            }
        }

        public void ForceClose()
        {
            _disposed = true;
            _allowClose = true;
            AppScheduler.Cancel(SchedSampleKey);
            AppScheduler.Cancel(SchedReboundKey);
            AppScheduler.Cancel(SchedStatusClearKey);
            if (_renderingHooked) { FrameClock.Release(this); _renderingHooked = false; }
            if (_hwndSource != null)
            {
                try { _hwndSource.RemoveHook(WndProc); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow"); }
                _hwndSource = null;
            }
            if (_chrome != null) { _chrome.Dispose(); }
            _metrics.Dispose();
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow"); }
        }
    }
}
