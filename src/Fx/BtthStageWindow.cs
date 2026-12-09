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
    /// Monitor-scoped full-screen transparent stage driving the 3-act BTTH Flame Lotus entrance:
    /// Enter (3.20s) -> Infinite Wait (cached lotus, <= 96 embers @ 10-15 Hz) -> Left-Click Transform &amp; Descend (4.00s).
    /// Esc skips immediately directly to Docked without playing Transform.
    /// </summary>
    public sealed class BtthStageWindow : Window
    {
        private const int VK_ESCAPE = 0x1B;
        private const int VK_LBUTTON = 0x01;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private static BtthStageWindow _active;
        private static int _sessionSeq = 0;

        private readonly int _sessionId;
        private readonly BtthEntranceGate _gate;
        private readonly BtthStageRenderer _renderer;
        private readonly WriteableBitmap _wb;
        private readonly Func<Point> _getLiveAnchorPx;
        private readonly Action<double> _onDockCrossfade;
        private readonly Action<bool> _onFinished; // param: completedOrExplicitlySkipped
        private readonly Rect _monitorBoundsPx;
        private readonly Stopwatch _sw = new Stopwatch();
        private readonly Border _hintPill;
        private readonly TextBlock _hintText;

        private bool _hooked;
        private bool _disposed;
        private bool _escWasDown;
        private double _lastRenderT = -1.0;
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
        /// Attempts to launch the BTTH Flame Lotus entrance on the target Dock's monitor.
        /// Returns false (without writing BtthIntroSeen!) if blocked by another stage, fullscreen app, or busy state.
        /// </summary>
        public static bool TryLaunch(
            Window hostDockWindow,
            Func<Point> getLiveAnchorPx,
            Action<double> onDockCrossfade,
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
                            if (IsAnyActive || FestivalEasterEggStageWindow.IsAnyActive) return;
                            ShowStageNow(monBoundsPx, monBoundsDip, initTier, leftAlreadyDown, getLiveAnchorPx, onDockCrossfade, onFinished);
                        }));
                    }
                });
                return true;
            }

            ShowStageNow(monBoundsPx, monBoundsDip, initTier, leftAlreadyDown, getLiveAnchorPx, onDockCrossfade, onFinished);
            return true;
        }

        private static void ShowStageNow(
            Rect monBoundsPx,
            Rect monBoundsDip,
            int initTier,
            bool leftAlreadyDown,
            Func<Point> getLiveAnchorPx,
            Action<double> onDockCrossfade,
            Action<bool> onFinished)
        {
            BtthStageWindow win = new BtthStageWindow(monBoundsPx, monBoundsDip, initTier, leftAlreadyDown, getLiveAnchorPx, onDockCrossfade, onFinished);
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
            Action<double> onDockCrossfade,
            Action<bool> onFinished)
        {
            _sessionId = System.Threading.Interlocked.Increment(ref _sessionSeq);
            _monitorBoundsPx = monBoundsPx;
            _getLiveAnchorPx = getLiveAnchorPx;
            _onDockCrossfade = onDockCrossfade;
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
            BtthStagePhase phase = _gate.GetPhase(t);
            if (phase == BtthStagePhase.Docked)
            {
                CompleteAndClose(true);
                return;
            }

            // Throttle frame rate smartly per state:
            // - Enter / Transform: 60 Hz ceiling
            // - Wait: 14 Hz for first 10s, then 10 Hz indefinitely (L3 static -> 0 redraws once drawn!)
            double minInterval;
            if (phase == BtthStagePhase.Wait)
            {
                double waitAge = Math.Max(0.0, t - BtthEntranceGate.ArrivalSec);
                if (_renderer.QualityTier >= 3 && _lastShownPhase == BtthStagePhase.Wait && _lastRenderT >= 0.0)
                {
                    return; // L3 Wait stops redrawing completely until Left-Click or Esc!
                }
                minInterval = (waitAge >= 10.0) ? (1.0 / 10.0) : (1.0 / 14.0);
            }
            else
            {
                minInterval = 1.0 / 60.0;
            }

            if (_lastRenderT >= 0.0 && (t - _lastRenderT) < minInterval) return;
            _lastRenderT = t;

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

            // Read exact live Dock top-center physical pixel anchor relative to this monitor!
            double ax = 0.50, ay = 0.72;
            if (_getLiveAnchorPx != null)
            {
                try
                {
                    Point pPx = _getLiveAnchorPx();
                    ax = (pPx.X - _monitorBoundsPx.Left) / Math.Max(1.0, _monitorBoundsPx.Width);
                    ay = (pPx.Y - _monitorBoundsPx.Top) / Math.Max(1.0, _monitorBoundsPx.Height);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }

            // Cross-fade Docked Fire Lotus smoothly during final 100ms (v = 3.90..4.00s) -> single bright core!
            if (_onDockCrossfade != null)
            {
                double dockAlpha = _gate.GetDockCrossfadeWeight(t);
                try { _onDockCrossfade(dockAlpha); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthStageWindow"); }
            }

            _renderer.RenderFrame(_gate, t, ax, ay, true, _wb);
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
