using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>One transient, monitor-local scene. No desktop, audio, or application settings are modified.</summary>
    internal sealed class OceanStageWindow : Window
    {
        internal const double Duration = 16.0;
        private static OceanStageWindow active;
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly DispatcherTimer timeout = new DispatcherTimer();
        private readonly Film canvas;
        private readonly bool quiet;
        private readonly int frameLimit;
        private double next;
        private bool finished;
        internal static bool IsAnyActive { get { return active != null; } }

        internal static void CancelActiveImmediately()
        {
            if (active != null) active.Stop();
        }

        internal static void Play(Window owner, bool reducedFlash)
        {
            if (IsAnyActive || BtthStageWindow.IsAnyActive || FestivalEasterEggStageWindow.IsAnyActive
                || RenderPerformance.IsSessionLocked) return;
            OceanStageWindow win = null;
            try
            {
                IntPtr hwnd = owner == null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
                var monitor = hwnd == IntPtr.Zero ? Forms.Screen.FromPoint(Forms.Cursor.Position) : Forms.Screen.FromHandle(hwnd);
                var b = monitor.Bounds;
                double sx = 1, sy = 1;
                if (owner != null) NativeMethods.GetVisualDpiScale(owner, out sx, out sy);
                if (sx <= 0 || sy <= 0) sx = sy = 1;
                win = new OceanStageWindow(reducedFlash || !SystemParameters.ClientAreaAnimation,
                    b.Width * (long)b.Height >= 3800000L);
                active = win;
                win.Left = b.Left / sx;
                win.Top = b.Top / sy;
                win.Width = b.Width / sx;
                win.Height = b.Height / sy;
                win.SourceInitialized += delegate
                {
                    NativeMethods.SetWindowPos(new WindowInteropHelper(win).Handle, NativeMethods.HWND_TOPMOST,
                        b.Left, b.Top, b.Width, b.Height, NativeMethods.SWP_NOACTIVATE);
                };
                win.Show();
                win.Activate();
                win.Focus();
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "OceanStage.Play");
                if (win != null) win.Stop();
            }
        }

        private OceanStageWindow(bool reduced, bool largeDisplay)
        {
            quiet = reduced;
            frameLimit = reduced || largeDisplay || (RenderCapability.Tier >> 16) < 2 ? 30 : 60;
            WindowStyle = WindowStyle.None;
            // The film covers the entire monitor. Keep the native swap chain opaque
            // and fade the artwork over black instead of compositing the desktop.
            AllowsTransparency = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Cursor = Cursors.None;
            Background = Brushes.Black;
            Content = canvas = new Film(this);
            PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e) { e.Handled = true; Stop(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; Stop(); }
            };
            timeout.Interval = TimeSpan.FromSeconds(Duration + 0.25);
            timeout.Tick += delegate { Stop(); };
            Loaded += delegate
            {
                if (finished || elapsed.IsRunning) return;
                elapsed.Start();
                timeout.Start();
                CompositionTarget.Rendering += Advance;
            };
            Deactivated += delegate { if (elapsed.IsRunning) Stop(); };
            Closed += delegate { Release(); };
        }

        private void Release()
        {
            if (finished) return;
            finished = true;
            timeout.Stop();
            elapsed.Stop();
            CompositionTarget.Rendering -= Advance;
            if (active == this) active = null;
        }

        private void Stop()
        {
            if (finished) return;
            Release();
            try { Close(); }
            catch (Exception ex) { AppLog.Swallow(ex, "OceanStage.Close"); }
        }

        private void Advance(object sender, EventArgs args)
        {
            double t = elapsed.Elapsed.TotalSeconds;
            if (finished) return;
            if (t >= Duration || RenderPerformance.IsSessionLocked) { Stop(); return; }
            if (t < next) return;
            int fps = frameLimit;
            if (RenderPerformance.TargetFps > 0) fps = Math.Min(fps, RenderPerformance.TargetFps);
            double step = 1.0 / fps;
            next = Math.Max(next + step, t + 0.15 * step);
            canvas.Time = t;
            canvas.InvalidateVisual();
        }

        private sealed class Film : FrameworkElement
        {
            private readonly OceanStageWindow stage;
            private readonly OceanStageArt art = new OceanStageArt();
            internal double Time;
            internal Film(OceanStageWindow win)
            {
                stage = win;
                // Resolve vector plates and fonts before the playback clock starts.
                art.Prepare(win.quiet);
            }

            protected override void OnRender(DrawingContext context)
            {
                try
                {
                    art.Paint(context, ActualWidth, ActualHeight, Time, stage.quiet);
                    double exposure=OceanStageArt.Ease(0,.36,Time)*(1-OceanStageArt.Ease(15.30,Duration,Time));
                    if(exposure<1)
                    {
                        var matte=new SolidColorBrush(Color.FromArgb((byte)Math.Round(255*(1-exposure)),0,0,0));
                        matte.Freeze();
                        context.DrawRectangle(matte,null,new Rect(0,0,ActualWidth,ActualHeight));
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Swallow(ex, "OceanStage.Render");
                    Dispatcher.BeginInvoke(new Action(stage.Stop));
                }
            }
        }

        internal static void DrawScene(DrawingContext dc, double width, double height, double seconds, bool reducedFlash)
        {
            new OceanStageArt().Paint(dc, width, height, seconds, reducedFlash);
        }
    }
}
