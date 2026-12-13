using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// Borderless, click-through, FrameClock-driven macOS-style Genie tapered-mesh stage
    /// that smoothly sucks a running window into its Conveyor icon on minimize,
    /// or springs it back out of the icon on restore.
    /// </summary>
    public sealed class WindowGenieStageWindow : Window
    {
        private const int StripCount = 44;
        private const int GWL_EXSTYLE = -20;
        private const long WS_EX_TRANSPARENT = 0x00000020L;
        private const long WS_EX_TOOLWINDOW  = 0x00000080L;
        private const long WS_EX_NOACTIVATE  = 0x08000000L;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private static WindowGenieStageWindow _activeStage;

        private sealed class GenieCanvasHost : FrameworkElement
        {
            private readonly VisualCollection _children;
            public readonly DrawingVisual Visual = new DrawingVisual();

            public GenieCanvasHost()
            {
                _children = new VisualCollection(this);
                _children.Add(Visual);
                IsHitTestVisible = false;
            }

            protected override int VisualChildrenCount { get { return _children.Count; } }
            protected override Visual GetVisualChild(int index) { return _children[index]; }
        }

        private readonly GenieCanvasHost _host = new GenieCanvasHost();
        private readonly CroppedBitmap[] _strips;
        private readonly Rect _localWinRect;
        private readonly Rect _localIconRect;
        private readonly bool _reverse;
        private readonly double _durationSec;
        private readonly Action _onFirstFrame;
        private readonly Action _onComplete;
        private readonly Stopwatch _sw = new Stopwatch();
        private bool _firstFrameFired;
        private bool _completedFired;
        private bool _hooked;

        private WindowGenieStageWindow(
            BitmapSource sourceBitmap,
            Rect stageBoundsDip,
            Rect winRectDip,
            Rect iconRectDip,
            bool reverse,
            double durationSec,
            Action onFirstFrame,
            Action onComplete)
        {
            _reverse = reverse;
            _durationSec = Math.Max(0.14, Math.Min(0.45, durationSec));
            _onFirstFrame = onFirstFrame;
            _onComplete = onComplete;

            _localWinRect = new Rect(
                winRectDip.Left - stageBoundsDip.Left,
                winRectDip.Top - stageBoundsDip.Top,
                Math.Max(24.0, winRectDip.Width),
                Math.Max(24.0, winRectDip.Height));
            _localIconRect = new Rect(
                iconRectDip.Left - stageBoundsDip.Left,
                iconRectDip.Top - stageBoundsDip.Top,
                Math.Max(16.0, iconRectDip.Width),
                Math.Max(16.0, iconRectDip.Height));

            _strips = SliceBitmap(sourceBitmap, StripCount);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;

            Left = stageBoundsDip.Left;
            Top = stageBoundsDip.Top;
            Width = Math.Max(32.0, stageBoundsDip.Width);
            Height = Math.Max(32.0, stageBoundsDip.Height);
            Content = _host;

            SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                        SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "WindowGenieStage"); }
            };

            // Pre-render exact frame 0 before Show() so there is zero blank flash
            RenderAtProgress(0.0);
        }

        private static CroppedBitmap[] SliceBitmap(BitmapSource src, int count)
        {
            CroppedBitmap[] arr = new CroppedBitmap[count];
            if (src == null) return arr;
            int pw = src.PixelWidth;
            int ph = src.PixelHeight;
            if (pw <= 0 || ph <= 0) return arr;

            for (int i = 0; i < count; i++)
            {
                int y0 = (int)Math.Floor((double)i * ph / count);
                int y1 = (int)Math.Floor((double)(i + 1) * ph / count);
                int sh = Math.Max(1, y1 - y0);
                if (y0 >= ph) y0 = ph - 1;
                if (y0 + sh > ph) sh = ph - y0;
                if (sh <= 0) continue;

                CroppedBitmap cb = new CroppedBitmap(src, new Int32Rect(0, y0, pw, sh));
                cb.Freeze();
                arr[i] = cb;
            }
            return arr;
        }

        private static double Clamp01(double v)
        {
            return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v);
        }

        private static double SmoothStep(double t)
        {
            t = Clamp01(t);
            return t * t * (3.0 - 2.0 * t);
        }

        private static double EaseInOutCubic(double t)
        {
            t = Clamp01(t);
            return t < 0.5 ? (4.0 * t * t * t) : (1.0 - Math.Pow(-2.0 * t + 2.0, 3.0) * 0.5);
        }

        /// <summary>
        /// Pure, deterministic Genie tapered-mesh strip rectangle calculator (public for unit tests).
        /// For minimize (reverse=false): progress=0 -> exact full window slice; progress=1 -> inside iconRect.
        /// For restore  (reverse=true):  progress=0 -> inside iconRect; progress=1 -> exact full window slice.
        /// </summary>
        public static Rect ComputeGenieStripRect(
            double rawProgress01,
            int stripIdx,
            int stripCount,
            Rect winRect,
            Rect iconRect,
            bool reverse)
        {
            int n = Math.Max(1, stripCount);
            int idx = Math.Max(0, Math.Min(n - 1, stripIdx));

            // u = 0 means full window, u = 1 means fully sucked into iconRect
            double p = Clamp01(rawProgress01);
            double u = reverse ? (1.0 - p) : p;

            double v0 = (double)idx / n;
            double v1 = (double)(idx + 1) / n;
            double vMid = 0.5 * (v0 + v1);

            // Fast exact endpoints so tests & frame-0/frame-end are pixel-exact
            if (u <= 0.0001)
            {
                return new Rect(winRect.Left, winRect.Top + v0 * winRect.Height, winRect.Width, (v1 - v0) * winRect.Height);
            }
            if (u >= 0.9999)
            {
                return new Rect(iconRect.Left, iconRect.Top + v0 * iconRect.Height, iconRect.Width, (v1 - v0) * iconRect.Height);
            }

            double winCenterY = winRect.Top + winRect.Height * 0.5;
            double iconCenterY = iconRect.Top + iconRect.Height * 0.5;
            bool pullToTop = (iconCenterY <= winCenterY);

            // Distance along the window axis from the icon-facing edge (0 = closest to icon, 1 = farthest)
            double distFromIcon = pullToTop ? vMid : (1.0 - vMid);

            // 1) Horizontal Genie funnel pinch: near-icon strips pinch earlier, far strips taper smoothly into an S-curve neck
            double pinchStart = 0.34 * distFromIcon;
            double pinchSpan = 0.66;
            double localPinch = SmoothStep((u - pinchStart) / pinchSpan);
            // Guarantee exact convergence by u=1
            double pinchT = SmoothStep(Math.Min(1.0, localPinch * 0.88 + SmoothStep(u) * 0.12));

            double winCx = winRect.Left + winRect.Width * 0.5;
            double iconCx = iconRect.Left + iconRect.Width * 0.5;
            double stripW = winRect.Width + (iconRect.Width - winRect.Width) * pinchT;
            double stripCx = winCx + (iconCx - winCx) * pinchT;
            double stripLeft = stripCx - stripW * 0.5;

            // 2) Vertical suction slide: leading edge hits icon quickly, trailing edge accelerates smoothly in
            double slideEase = EaseInOutCubic(u);
            double nearEase = SmoothStep(Clamp01(u * 1.35));
            double farEase = EaseInOutCubic(Clamp01((u - 0.12) / 0.88));

            double topY, botY;
            if (pullToTop)
            {
                topY = winRect.Top + (iconRect.Top - winRect.Top) * nearEase;
                botY = winRect.Bottom + (iconRect.Bottom - winRect.Bottom) * farEase;
            }
            else
            {
                topY = winRect.Top + (iconRect.Top - winRect.Top) * farEase;
                botY = winRect.Bottom + (iconRect.Bottom - winRect.Bottom) * nearEase;
            }
            // Blend gently with unified slideEase for rock-solid monotonicity
            double curTop = topY * 0.72 + (winRect.Top + (iconRect.Top - winRect.Top) * slideEase) * 0.28;
            double curBot = botY * 0.72 + (winRect.Bottom + (iconRect.Bottom - winRect.Bottom) * slideEase) * 0.28;
            if (curBot < curTop + 1.0) curBot = curTop + 1.0;

            double curSpanH = curBot - curTop;
            double stripTop = curTop + v0 * curSpanH;
            double stripH = (v1 - v0) * curSpanH;

            return new Rect(stripLeft, stripTop, Math.Max(1.0, stripW), Math.Max(0.8, stripH));
        }

        private void RenderAtProgress(double p)
        {
            double u = _reverse ? (1.0 - Clamp01(p)) : Clamp01(p);
            double alpha = (u < 0.74) ? 1.0 : Math.Max(0.0, 1.0 - (u - 0.74) / 0.26);

            using (DrawingContext dc = _host.Visual.RenderOpen())
            {
                if (alpha <= 0.005) return;
                if (alpha < 0.995) dc.PushOpacity(alpha);

                for (int i = 0; i < _strips.Length; i++)
                {
                    CroppedBitmap cb = _strips[i];
                    if (cb == null) continue;
                    Rect r = ComputeGenieStripRect(p, i, _strips.Length, _localWinRect, _localIconRect, _reverse);
                    // +0.85 DIP vertical overlap eliminates any subpixel seam between adjacent strips
                    Rect drawRect = new Rect(r.Left, r.Top, r.Width, r.Height + (i < _strips.Length - 1 ? 0.85 : 0.0));
                    dc.DrawImage(cb, drawRect);
                }

                // Subtle specular glass glint sweeping across the funnel midpoint
                double glintIntensity = Math.Sin(u * Math.PI) * 0.18;
                if (glintIntensity > 0.01)
                {
                    Rect midR = ComputeGenieStripRect(p, _strips.Length / 2, _strips.Length, _localWinRect, _localIconRect, _reverse);
                    byte a = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(glintIntensity * 255.0)));
                    SolidColorBrush glow = new SolidColorBrush(Color.FromArgb(a, 225, 240, 255));
                    dc.DrawRoundedRectangle(glow, null, new Rect(midR.Left, midR.Top - 8.0, midR.Width, 18.0), 8.0, 8.0);
                }

                if (alpha < 0.995) dc.Pop();
            }
        }

        private void StartAnimation()
        {
            _sw.Restart();
            if (!_hooked)
            {
                FrameClock.Request(this, OnFrameTick);
                _hooked = true;
            }
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            if (!_firstFrameFired)
            {
                _firstFrameFired = true;
                if (_onFirstFrame != null)
                {
                    try { _onFirstFrame(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "WindowGenieStage"); }
                }
            }

            double elapsed = _sw.Elapsed.TotalSeconds;
            double p = Clamp01(elapsed / _durationSec);
            RenderAtProgress(p);

            if (p >= 1.0)
            {
                FinishAndClose();
            }
        }

        private void FinishAndClose()
        {
            if (_hooked)
            {
                FrameClock.Release(this);
                _hooked = false;
            }
            if (!_completedFired)
            {
                _completedFired = true;
                if (_onComplete != null)
                {
                    try { _onComplete(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "WindowGenieStage"); }
                }
            }
            if (_activeStage == this) _activeStage = null;
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "WindowGenieStage"); }
        }

        /// <summary>
        /// Plays a Genie minimize or restore animation from/to an icon rect on screen.
        /// Safely converts pixel bounds to WPF DIP coordinates using the host visual's DPI.
        /// </summary>
        public static void Play(
            Visual dpiReference,
            BitmapSource bitmap,
            Rect winBoundsPx,
            Rect iconBoundsDip,
            bool reverse,
            Action onFirstFrame,
            Action onComplete)
        {
            if (_activeStage != null)
            {
                try { _activeStage.FinishAndClose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "WindowGenieStage"); }
                _activeStage = null;
            }

            if (bitmap == null || winBoundsPx.IsEmpty || iconBoundsDip.IsEmpty)
            {
                if (onFirstFrame != null) onFirstFrame();
                if (onComplete != null) onComplete();
                return;
            }

            double sx, sy;
            NativeMethods.GetVisualDpiScale(dpiReference, out sx, out sy);
            if (sx <= 0.1) sx = 1.0;
            if (sy <= 0.1) sy = 1.0;

            Rect winRectDip = new Rect(
                winBoundsPx.Left / sx,
                winBoundsPx.Top / sy,
                Math.Max(48.0, winBoundsPx.Width / sx),
                Math.Max(48.0, winBoundsPx.Height / sy));

            Rect union = winRectDip;
            union.Union(iconBoundsDip);
            union.Inflate(16.0, 16.0);

            double dur = reverse ? 0.23 : 0.26;
            WindowGenieStageWindow stage = new WindowGenieStageWindow(
                bitmap, union, winRectDip, iconBoundsDip, reverse, dur, onFirstFrame, onComplete);
            _activeStage = stage;
            stage.Show();
            stage.StartAnimation();
        }
    }
}
