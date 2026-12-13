using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>
    /// Monitor-scoped full-screen transparent stage driving the BTTH Flame Lotus entrance:
    /// Enter (3.20s) -&gt; Infinite Wait (rotating lotus + 2.80s shockwaves &amp; void-glass shatter)
    /// -&gt; Left-Click Transform, Triple Seal Gates &amp; C1 Hermite Homing (6.40s, handoff 6.30..6.40s).
    /// Esc skips immediately directly to Docked settled state without playing Transform or firing Landed.
    /// </summary>
    public sealed class BtthStageWindow : Window
    {
        private const int VK_ESCAPE = 0x1B;
        private const int VK_LBUTTON = 0x01;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const double LandingAftermathSec = 1.15;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private static BtthStageWindow _active;
        private static int _sessionSeq = 0;

        private readonly int _sessionId;
        private readonly BtthEntranceGate _gate;
        private readonly BtthStageRenderer _renderer;
        private readonly WriteableBitmap _wb;
        private readonly Func<Point> _getLiveAnchorPx;
        private readonly Func<Size> _getLiveCrownPx;
        private readonly Action<double> _onDockCrossfade;
        private readonly Action<int> _onLanded; // fired strictly ONCE on natural contact (never on Esc skip / cancel!)
        private readonly Action<bool> _onFinished; // param: completedOrExplicitlySkipped
        private readonly Rect _monitorBoundsPx;
        private readonly Stopwatch _sw = new Stopwatch();
        private readonly Border _hintPill;
        private readonly TextBlock _hintText;

        private bool _hooked;
        private bool _disposed;
        private bool _landedFired;
        private bool _aftermathActive;
        private double _aftermathStartT = -1.0;
        private bool _escWasDown;
        private double _lastRenderT = -1.0;
        private double _nextFrameDueT = 0.0;
        private double _pausedAtSec = -1.0;
        private double _totalPausedSec = 0.0;
        private BtthStagePhase _lastShownPhase = BtthStagePhase.Enter;

        public static bool IsAnyActive { get { return _active != null && !_active._disposed; } }
        public int SessionId { get { return _sessionId; } }

        public static void CancelActiveImmediately()
        {
            BtthStageWindow cur = _active;
            if (cur != null)
            {
                _active = null;
                try { cur.CompleteAndClose(false); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }
        }

        /// <summary>
        /// Backward-compatible 5-arg overload.
        /// </summary>
        public static bool TryLaunch(
            Window hostDockWindow,
            Func<Point> getLiveAnchorPx,
            Action<double> onDockCrossfade,
            Action<bool> onFinished,
            bool triggeredFromLongPress)
        {
            return TryLaunch(hostDockWindow, getLiveAnchorPx, null, onDockCrossfade, null, onFinished, triggeredFromLongPress);
        }

        /// <summary>
        /// Attempts to launch the BTTH Flame Lotus entrance on the target Dock's monitor.
        /// Returns false (without writing BtthIntroSeen!) if blocked by another stage, fullscreen app, or busy state.
        /// </summary>
        public static bool TryLaunch(
            Window hostDockWindow,
            Func<Point> getLiveAnchorPx,
            Func<Size> getLiveCrownPx,
            Action<double> onDockCrossfade,
            Action<int> onLanded,
            Action<bool> onFinished,
            bool triggeredFromLongPress)
        {
            if (IsAnyActive || FestivalEasterEggStageWindow.IsAnyActive) return false;
            if (RenderPerformance.IsPausedForLock) return false;

            IntPtr hostHwnd = IntPtr.Zero;
            if (hostDockWindow != null)
            {
                try { hostHwnd = new WindowInteropHelper(hostDockWindow).Handle; }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }
            if (hostHwnd != IntPtr.Zero && NativeMethods.IsMonitorOccupiedByFullscreenApp(hostHwnd))
            {
                return false;
            }
            if (ShellNotificationGuard.IsUserBusyOrFullscreen()) return false;

            // Resolve target monitor strictly from the Dock's current position (handles negative secondary monitors!)
            Point anchorPx = (getLiveAnchorPx != null) ? getLiveAnchorPx() : new Point(960, 540);
            Forms.Screen targetScreen = Forms.Screen.FromPoint(new System.Drawing.Point((int)Math.Round(anchorPx.X), (int)Math.Round(anchorPx.Y)));
            if (targetScreen == null) targetScreen = Forms.Screen.PrimaryScreen;
            System.Drawing.Rectangle b = targetScreen.Bounds;

            double dpiX, dpiY;
            NativeMethods.GetVisualDpiScale(hostDockWindow, out dpiX, out dpiY);
            if (dpiX <= 0.1) dpiX = 1.0;
            if (dpiY <= 0.1) dpiY = 1.0;

            Rect monBoundsPx = new Rect(b.Left, b.Top, Math.Max(320, b.Width), Math.Max(200, b.Height));
            Rect monBoundsDip = new Rect(b.Left / dpiX, b.Top / dpiY, b.Width / dpiX, b.Height / dpiY);

            // Default L0 full visual glory; respect explicit ReducedFlashMode or OS Reduced Motion -> L3
            FestivalSettings fs = FestivalEngine.EffectiveSettings;
            bool reducedMotion = (fs != null && fs.ReducedFlashMode);
            try { if (!SystemParameters.ClientAreaAnimation) reducedMotion = true; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            int initTier = reducedMotion ? 3 : 0;

            bool leftAlreadyDown = triggeredFromLongPress || ((GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0);

            // Ensure procedural polar textures are ready (background pre-bake when first activated, near-instant thereafter)
            if (!BtthPolarArt.IsReady)
            {
                BtthPolarArt.EnsureLoadedAsync(delegate
                {
                    if (Application.Current != null)
                    {
                        Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            // Section 11: abort cleanly without marking seen if theme switched or source host closed!
                            if (IsAnyActive || FestivalEasterEggStageWindow.IsAnyActive) return;
                            if (!FestivalEngine.IsBtthActive()) return;
                            if (hostDockWindow != null && (!hostDockWindow.IsVisible || !hostDockWindow.IsLoaded)) return;
                            ShowStageNow(monBoundsPx, monBoundsDip, initTier, leftAlreadyDown, getLiveAnchorPx, getLiveCrownPx, onDockCrossfade, onLanded, onFinished);
                        }));
                    }
                });
                return true;
            }

            ShowStageNow(monBoundsPx, monBoundsDip, initTier, leftAlreadyDown, getLiveAnchorPx, getLiveCrownPx, onDockCrossfade, onLanded, onFinished);
            return true;
        }

        private static void ShowStageNow(
            Rect monBoundsPx,
            Rect monBoundsDip,
            int initTier,
            bool leftAlreadyDown,
            Func<Point> getLiveAnchorPx,
            Func<Size> getLiveCrownPx,
            Action<double> onDockCrossfade,
            Action<int> onLanded,
            Action<bool> onFinished)
        {
            BtthStageWindow win = new BtthStageWindow(
                monBoundsPx, monBoundsDip, initTier, leftAlreadyDown,
                getLiveAnchorPx, getLiveCrownPx, onDockCrossfade, onLanded, onFinished);
            _active = win;
            win.Show();
            try { win.Activate(); win.Focus(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
        }

        private BtthStageWindow(
            Rect monBoundsPx,
            Rect monBoundsDip,
            int initialQualityTier,
            bool leftAlreadyDown,
            Func<Point> getLiveAnchorPx,
            Func<Size> getLiveCrownPx,
            Action<double> onDockCrossfade,
            Action<int> onLanded,
            Action<bool> onFinished)
        {
            _sessionId = System.Threading.Interlocked.Increment(ref _sessionSeq);
            _monitorBoundsPx = monBoundsPx;
            _getLiveAnchorPx = getLiveAnchorPx;
            _getLiveCrownPx = getLiveCrownPx;
            _onDockCrossfade = onDockCrossfade;
            _onLanded = onLanded;
            _onFinished = onFinished;
            _gate = new BtthEntranceGate(leftAlreadyDown);
            _renderer = new BtthStageRenderer((int)monBoundsPx.Width, (int)monBoundsPx.Height, initialQualityTier, 2026);
            _wb = new WriteableBitmap(_renderer.W, _renderer.H, 96, 96, PixelFormats.Pbgra32, null);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            Left = monBoundsDip.Left;
            Top = monBoundsDip.Top;
            Width = monBoundsDip.Width;
            Height = monBoundsDip.Height;
            Cursor = Cursors.Hand;

            Grid root = new Grid { Background = Brushes.Transparent };
            Image stageImg = new Image
            {
                Source = _wb,
                Stretch = Stretch.Fill,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(stageImg, BitmapScalingMode.Linear);
            root.Children.Add(stageImg);

            _hintText = new TextBlock
            {
                Text = L.T("btth_hint_arrive"),
                FontSize = 12.2,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(Color.FromArgb(232, 232, 240, 248))
            };
            _hintPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 34),
                Padding = new Thickness(16, 7, 16, 7),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(Color.FromArgb(148, 16, 25, 38)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(118, 153, 167, 255)),
                BorderThickness = new Thickness(1.0),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Child = _hintText
            };
            root.Children.Add(_hintPill);
            Content = root;

            // Hide docked lotus at t=0 so ONLY one lotus exists during entrance!
            if (_onDockCrossfade != null)
            {
                try { _onDockCrossfade(0.0); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }

            PreviewMouseLeftButtonUp += delegate
            {
                _gate.NotifyLeftButtonReleased();
            };

            PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (_disposed) return;
                // Strictly verify current session & Wait state; ignore early clicks, held clicks, or double-click 2nd press!
                double t = GetEffectiveTimeSec();
                if (_gate.TryPress(t))
                {
                    // Immediately align deadline so first Transform frame renders on the very next vsync tick!
                    _nextFrameDueT = t;
                    if (_hintText != null) _hintText.Text = L.T("btth_hint_descend");
                }
            };

            // Explicitly ignore Right/Middle/Wheel/Focus-loss so ONLY a fresh Left-Down commits Transform!
            PreviewMouseRightButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Escape)
                {
                    ev.Handled = true;
                    SkipImmediately();
                }
            };

            Loaded += delegate
            {
                _escWasDown = ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0);
                _sw.Restart();
                _nextFrameDueT = 0.0;
                StartLoop();
            };

            Closed += delegate
            {
                CompleteAndClose(false);
            };
        }

        private double GetEffectiveTimeSec()
        {
            double raw = _sw.Elapsed.TotalSeconds;
            if (_pausedAtSec >= 0.0) return Math.Max(0.0, _pausedAtSec - _totalPausedSec);
            return Math.Max(0.0, raw - _totalPausedSec);
        }

        private void StartLoop()
        {
            if (_hooked || _disposed) return;
            _hooked = true;
            FrameClock.Request(this, OnFrameTick);
        }

        private void SkipImmediately()
        {
            if (_disposed) return;
            _gate.Skip();
            CompleteAndClose(true);
        }

        private void SampleLiveHostMetrics(out double ax, out double ay, out double crownWBuf, out double crownHBuf)
        {
            ax = 0.50;
            ay = 0.72;
            crownWBuf = 0.0;
            crownHBuf = 0.0;

            double monW = Math.Max(1.0, _monitorBoundsPx.Width);
            double monH = Math.Max(1.0, _monitorBoundsPx.Height);

            if (_getLiveAnchorPx != null)
            {
                try
                {
                    Point pPx = _getLiveAnchorPx();
                    ax = (pPx.X - _monitorBoundsPx.Left) / monW;
                    ay = (pPx.Y - _monitorBoundsPx.Top) / monH;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }

            if (_getLiveCrownPx != null && _renderer != null)
            {
                try
                {
                    Size cPx = _getLiveCrownPx();
                    if (!cPx.IsEmpty && cPx.Width > 1.0 && cPx.Height > 1.0)
                    {
                        crownWBuf = cPx.Width * (_renderer.W / monW);
                        crownHBuf = cPx.Height * (_renderer.H / monH);
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }
        }

        private void MakeWindowClickThrough()
        {
            IsHitTestVisible = false;
            if (_hintPill != null) _hintPill.Opacity = 0.0;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            if (_disposed) return;

            // Global Esc poll works even if another window grabbed focus!
            bool escDown = ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0);
            if (escDown && !_escWasDown)
            {
                _escWasDown = true;
                SkipImmediately();
                return;
            }
            _escWasDown = escDown;

            // Also track mouse release globally in case user released outside window after long-press
            if (_gate.RequireReleaseBeforeConfirm && ((GetAsyncKeyState(VK_LBUTTON) & 0x8000) == 0))
            {
                _gate.NotifyLeftButtonReleased();
            }

            // Pause clock cleanly on lock screen (never auto-advance or burn CPU while locked!)
            if (RenderPerformance.IsPausedForLock)
            {
                if (_pausedAtSec < 0.0) _pausedAtSec = _sw.Elapsed.TotalSeconds;
                return;
            }
            if (_pausedAtSec >= 0.0)
            {
                _totalPausedSec += Math.Max(0.0, _sw.Elapsed.TotalSeconds - _pausedAtSec);
                _pausedAtSec = -1.0;
            }

            double t = GetEffectiveTimeSec();
            if (_aftermathActive)
            {
                double aftElapsed = Math.Max(0.0, t - _aftermathStartT);
                if (aftElapsed >= LandingAftermathSec)
                {
                    CompleteAndClose(true);
                    return;
                }
                const double AftStep = 1.0 / 60.0;
                const double AftTol = 0.0025;
                if (_lastRenderT >= 0.0 && (t + AftTol) < _nextFrameDueT) return;
                _lastRenderT = t;
                _nextFrameDueT = t + AftStep;

                double aftAx, aftAy, aftCw, aftCh;
                SampleLiveHostMetrics(out aftAx, out aftAy, out aftCw, out aftCh);
                _renderer.RenderLandingAftermath(aftElapsed, t, aftAx, aftAy, aftCw, aftCh, _wb);
                return;
            }

            BtthStagePhase phase = _gate.GetPhase(t);
            if (phase == BtthStagePhase.Docked)
            {
                // Section 04 & 12.09: NEVER drop exact contact/Landed when frame jumps past DescentSec!
                if (!_gate.Skipped && _gate.ClickSec >= 0.0 && !_landedFired)
                {
                    double tEnd = _gate.ClickSec + BtthEntranceGate.DescentSec;
                    double endAx, endAy, endCw, endCh;
                    SampleLiveHostMetrics(out endAx, out endAy, out endCw, out endCh);

                    // Sample exact v = DescentSec endpoint (catches any uncrossed gates monotonically & settles pose)
                    _renderer.RenderFrame(_gate, tEnd, endAx, endAy, endCw, endCh, false, _wb);

                    // Hand off visible lotus cleanly to Dock & emit strictly single Landed(sessionId) event!
                    if (_onDockCrossfade != null)
                    {
                        try { _onDockCrossfade(1.0); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
                    }
                    _landedFired = true;
                    if (_onLanded != null)
                    {
                        try { _onLanded(_sessionId); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
                    }

                    // Launch 1.15s click-through Cataclysmic Landing Shockwave & Full-Screen Earthquake Aftermath (L0..L2)!
                    if (_renderer.QualityTier < 3)
                    {
                        _aftermathActive = true;
                        _aftermathStartT = t;
                        _lastRenderT = t;
                        _nextFrameDueT = t + (1.0 / 60.0);
                        MakeWindowClickThrough();
                        _renderer.RenderLandingAftermath(0.0, t, endAx, endAy, endCw, endCh, _wb);
                        return;
                    }
                }
                CompleteAndClose(true);
                return;
            }

            // Section 09.9 & 09.10: Smart deadline/accumulator cadence (zero alternating-frame drops at 60Hz!):
            // - Enter / Transform (including Triple Seal Gates): full 60 Hz
            // - Wait: 60 Hz during active shockwave/void-shatter/gather windows; calm idle 14/10 Hz; L3 static 0 Hz!
            double stepInterval;
            if (phase == BtthStagePhase.Wait)
            {
                double waitAge = Math.Max(0.0, t - BtthEntranceGate.ArrivalSec);
                if (_renderer.QualityTier >= 3 && _lastShownPhase == BtthStagePhase.Wait && _lastRenderT >= 0.0)
                {
                    return; // L3 Wait stops redrawing completely until Left-Click or Esc!
                }

                bool waitFastMotion = false;
                double cycleTime = waitAge - 0.45;
                if (cycleTime >= 0.0)
                {
                    double u = (cycleTime % 2.80) / 2.80;
                    double blastClock = waitAge - 0.45 - 0.22 * 2.80;
                    double blastElapsed = (blastClock >= 0.0) ? (blastClock % 2.80) : 99.0;
                    if (u < 0.22 || blastElapsed <= 2.28)
                    {
                        waitFastMotion = true;
                    }
                }

                if (waitFastMotion)
                {
                    stepInterval = 1.0 / 60.0;
                }
                else
                {
                    stepInterval = (waitAge >= 10.0) ? (1.0 / 10.0) : (1.0 / 14.0);
                }
            }
            else
            {
                stepInterval = 1.0 / 60.0;
            }

            // Deadline cadence with 2.5ms vsync jitter tolerance prevents 60Hz ticks at ~15.8ms from dropping to 30Hz!
            const double JitterTol = 0.0025;
            if (_lastRenderT >= 0.0 && (t + JitterTol) < _nextFrameDueT)
            {
                return;
            }
            _lastRenderT = t;
            if (_nextFrameDueT <= 0.0 || (t - _nextFrameDueT) > stepInterval * 2.5)
            {
                _nextFrameDueT = t + stepInterval;
            }
            else
            {
                _nextFrameDueT += stepInterval;
                if (_nextFrameDueT < t) _nextFrameDueT = t + stepInterval;
            }

            // Update bottom hint pill text & smooth visibility
            if (phase != _lastShownPhase)
            {
                _lastShownPhase = phase;
                if (_hintText != null)
                {
                    if (phase == BtthStagePhase.Wait) _hintText.Text = L.T("btth_hint_wait");
                    else if (phase == BtthStagePhase.Transform) _hintText.Text = L.T("btth_hint_descend");
                }
            }
            if (_hintPill != null)
            {
                double pillIn = Math.Min(1.0, Math.Max(0.0, (t - 0.55) / 0.45));
                double pillOut = (_gate.ClickSec >= 0.0)
                    ? Math.Max(0.0, 1.0 - Math.Max(0.0, (t - _gate.ClickSec) - 2.60) / 0.50)
                    : 1.0;
                _hintPill.Opacity = pillIn * pillOut * 0.90;
            }

            // Read exact live Dock top-center physical pixel anchor & physical crown size relative to this monitor!
            double ax, ay, cwBuf, chBuf;
            SampleLiveHostMetrics(out ax, out ay, out cwBuf, out chBuf);

            // Complementary handoff during final 100ms (v = 6.30..6.40s) -> single bright core, zero double-lotus!
            if (_onDockCrossfade != null)
            {
                double dockAlpha = _gate.GetDockCrossfadeWeight(t);
                try { _onDockCrossfade(dockAlpha); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }

            _renderer.RenderFrame(_gate, t, ax, ay, cwBuf, chBuf, true, _wb);
        }

        private void CompleteAndClose(bool completedOrSkipped)
        {
            if (_disposed) return;
            _disposed = true;

            if (_hooked)
            {
                FrameClock.Release(this);
                _hooked = false;
            }
            if (_active == this) _active = null;

            // Restore docked Fire Lotus to 100% visibility on handoff or skip!
            if (_onDockCrossfade != null)
            {
                try { _onDockCrossfade(1.0); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }

            // Immediately release large ~8 MiB stage buffers
            if (_renderer != null) _renderer.ReleaseBuffers();

            if (_onFinished != null)
            {
                try { _onFinished(completedOrSkipped); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }

            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
        }
    }
}
