using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;

namespace GlassDesk
{
    internal class ConveyorDrawerHandleWindow : Window
    {
        public const double HandleWinWidth = 92.0;
        public const double HandleWinHeight = 30.0;

        private ConveyorWindow _ownerDock;
        private Border _pillBorder;
        private TranslateTransform _slideTransform;
        private TextBlock _chevronText;
        private Border _gripLine;

        private IntPtr _hwnd;
        private bool _pinToDesktop = true;
        private bool _isShowing = false;
        private bool _allowClose = false;

        private byte _themeR = 205;
        private byte _themeG = 186;
        private byte _themeB = 236;
        private bool _isHovered = false;

        public IntPtr Handle { get { return _hwnd; } }
        public bool IsHandleShown { get { return _isShowing; } }

        public ConveyorDrawerHandleWindow(ConveyorWindow ownerDock)
        {
            _ownerDock = ownerDock;

            Title = "琉璃桌面 · 传送带拉手";
            Width = HandleWinWidth;
            Height = HandleWinHeight;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            AllowDrop = true;
            Topmost = false;

            BuildUI();

            SourceInitialized += OnSourceInitialized;
            Closing += OnWindowClosing;
            PreviewDragEnter += OnHandleDragEnter;
            PreviewDragOver += OnHandleDragEnter;
        }

        private void BuildUI()
        {
            Grid root = new Grid
            {
                Background = MediaBrushes.Transparent,
                ClipToBounds = true
            };

            _slideTransform = new TranslateTransform(0, -HandleWinHeight);

            _pillBorder = new Border
            {
                Width = 82,
                Height = 25,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(0, 0, 14, 14),
                BorderThickness = new Thickness(1.2, 0, 1.2, 1.2),
                Cursor = Cursors.Hand,
                RenderTransform = _slideTransform,
                Opacity = 0.0
            };

            StackPanel stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _gripLine = new Border
            {
                Width = 22,
                Height = 2.5,
                CornerRadius = new CornerRadius(1.25),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, -2),
                Opacity = 0.65
            };

            _chevronText = new TextBlock
            {
                Text = "⌄",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -4, 0, 1)
            };

            stack.Children.Add(_gripLine);
            stack.Children.Add(_chevronText);
            _pillBorder.Child = stack;

            _pillBorder.MouseEnter += delegate
            {
                _isHovered = true;
                UpdatePillBrush();
            };
            _pillBorder.MouseLeave += delegate
            {
                _isHovered = false;
                UpdatePillBrush();
            };
            _pillBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _pillBorder.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (_ownerDock != null) _ownerDock.ExpandDrawer(true, false);
            };
            _pillBorder.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (_ownerDock != null) _ownerDock.ShowContextMenuFromHandle();
            };

            root.Children.Add(_pillBorder);
            Content = root;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource src = HwndSource.FromHwnd(_hwnd);
            if (src != null)
            {
                src.AddHook(WndProc);
            }

            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

            ApplyPinMode(_pinToDesktop);
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                HideImmediately();
            }
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _pinToDesktop)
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
            return IntPtr.Zero;
        }

        private void OnHandleDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
                if (_ownerDock != null) _ownerDock.ExpandDrawer(false, true);
            }
        }

        public void ConfigurePosition(Rect workArea)
        {
            Left = Math.Round(workArea.Left + (workArea.Width - Width) * 0.5);
            Top = workArea.Top;
        }

        private bool _isLiquidGlass = false;

        public void ApplyTheme(ResolvedGlassStyle style)
        {
            if (style == null) return;
            _themeR = style.R;
            _themeG = style.G;
            _themeB = style.B;
            _isLiquidGlass = style.IsLiquidGlass;
            _chevronText.Foreground = style.PrimaryTextBrush;
            _gripLine.Background = style.PrimaryTextBrush;
            _pillBorder.ToolTip = L.T("dock_handle_tip");
            UpdatePillBrush();
        }

        public void ApplyLanguage()
        {
            if (_pillBorder != null) _pillBorder.ToolTip = L.T("dock_handle_tip");
        }

        private void UpdatePillBrush()
        {
            if (_isLiquidGlass)
            {
                LinearGradientBrush lg = new LinearGradientBrush { StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(0, 1) };
                lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(_isHovered ? (byte)230 : (byte)175, 255, 255, 255), 0.0));
                lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(_isHovered ? (byte)190 : (byte)135, (byte)Math.Min(255, _themeR + 30), (byte)Math.Min(255, _themeG + 36), (byte)Math.Min(255, _themeB + 46)), 0.45));
                lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(_isHovered ? (byte)215 : (byte)155, (byte)Math.Min(255, _themeR + 50), (byte)Math.Min(255, _themeG + 46), (byte)Math.Min(255, _themeB + 64)), 1.0));
                lg.Freeze();
                _pillBorder.Background = lg;
                LinearGradientBrush rim = new LinearGradientBrush(
                    MediaColor.FromArgb(235, 224, 248, 255),
                    MediaColor.FromArgb(225, 242, 228, 255),
                    0);
                rim.Freeze();
                _pillBorder.BorderBrush = rim;
                return;
            }
            byte hiR = (byte)Math.Min(255, _themeR + 34);
            byte hiG = (byte)Math.Min(255, _themeG + 34);
            byte hiB = (byte)Math.Min(255, _themeB + 34);
            byte aTop = _isHovered ? (byte)228 : (byte)176;
            byte aBot = _isHovered ? (byte)205 : (byte)148;
            LinearGradientBrush fg = new LinearGradientBrush(
                MediaColor.FromArgb(aTop, hiR, hiG, hiB),
                MediaColor.FromArgb(aBot, _themeR, _themeG, _themeB),
                90);
            fg.Freeze();
            _pillBorder.Background = fg;
            SolidColorBrush fb = new SolidColorBrush(
                MediaColor.FromArgb(_isHovered ? (byte)220 : (byte)145, 255, 255, 255));
            fb.Freeze();
            _pillBorder.BorderBrush = fb;
        }

        public void ApplyPinMode(bool pinToDesktop)
        {
            _pinToDesktop = pinToDesktop;
            if (_hwnd == IntPtr.Zero)
            {
                Topmost = !pinToDesktop;
                return;
            }
            if (pinToDesktop)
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

        public void SlideOutHandle()
        {
            if (_isShowing && IsVisible) return;
            _isShowing = true;

            if (!IsVisible)
            {
                _slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
                _pillBorder.BeginAnimation(UIElement.OpacityProperty, null);
                _slideTransform.Y = -HandleWinHeight;
                _pillBorder.Opacity = 0.0;
                Show();
                ApplyPinMode(_pinToDesktop);
            }

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slideTransform.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(175)) { EasingFunction = ease });
            _pillBorder.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        }

        public void SlideInHandle()
        {
            if (!_isShowing) return;
            _isShowing = false;
            _isHovered = false;
            UpdatePillBrush();

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            DoubleAnimation slideAnim = new DoubleAnimation(-HandleWinHeight, TimeSpan.FromMilliseconds(155)) { EasingFunction = ease };
            DoubleAnimation fadeAnim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(145)) { EasingFunction = ease };
            slideAnim.Completed += delegate
            {
                if (!_isShowing && IsVisible)
                {
                    Hide();
                }
            };
            _slideTransform.BeginAnimation(TranslateTransform.YProperty, slideAnim);
            _pillBorder.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        }

        public void HideImmediately()
        {
            _isShowing = false;
            _isHovered = false;
            _slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            _pillBorder.BeginAnimation(UIElement.OpacityProperty, null);
            _pillBorder.Opacity = 0.0;
            if (IsVisible) Hide();
        }
    }
}
