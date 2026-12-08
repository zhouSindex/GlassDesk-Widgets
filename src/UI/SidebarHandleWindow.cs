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
    internal class SidebarHandleWindow : Window
    {
        public const double HandleWinWidth = 30.0;
        public const double HandleWinHeight = 86.0;

        private FileBoxWindow _ownerBox;
        private Border _pillBorder;
        private TranslateTransform _slideTransform;
        private TextBlock _chevronText;
        private Border _gripLine;
        private StackPanel _contentStack;

        private IntPtr _hwnd;
        private bool _pinToDesktop = true;
        private bool _isRightSide = true;
        private bool _isShowing = false;
        private bool _allowClose = false;

        private byte _themeR = 205;
        private byte _themeG = 186;
        private byte _themeB = 236;
        private bool _isHovered = false;

        public IntPtr Handle { get { return _hwnd; } }
        public bool IsHandleShown { get { return _isShowing; } }

        public SidebarHandleWindow(FileBoxWindow ownerBox)
        {
            _ownerBox = ownerBox;

            Title = "琉璃桌面 · 侧边栏拉手";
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

            _slideTransform = new TranslateTransform(HandleWinWidth, 0);

            _pillBorder = new Border
            {
                Width = 26,
                Height = 76,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                CornerRadius = new CornerRadius(14, 0, 0, 14),
                BorderThickness = new Thickness(1.2, 1.2, 0, 1.2),
                Cursor = Cursors.Hand,
                RenderTransform = _slideTransform,
                Opacity = 0.0
            };

            _contentStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _chevronText = new TextBlock
            {
                Text = "‹",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -3, 2, 0)
            };

            _gripLine = new Border
            {
                Width = 2.5,
                Height = 20,
                CornerRadius = new CornerRadius(1.25),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.65
            };

            _contentStack.Children.Add(_chevronText);
            _contentStack.Children.Add(_gripLine);
            _pillBorder.Child = _contentStack;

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
                if (_ownerBox != null) _ownerBox.ExpandSidebar(true, false);
            };
            _pillBorder.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (_ownerBox != null) _ownerBox.ShowContextMenuFromHandle();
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
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
                if (_ownerBox != null) _ownerBox.ExpandSidebar(false, true);
            }
        }

        public void ConfigureSide(bool isRightSide, Rect workArea, double drawerTop, double drawerHeight)
        {
            _isRightSide = isRightSide;
            Left = isRightSide ? (workArea.Right - Width) : workArea.Left;
            Top = Math.Round(drawerTop + (drawerHeight - Height) * 0.5);

            _pillBorder.HorizontalAlignment = isRightSide ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            _pillBorder.CornerRadius = isRightSide ? new CornerRadius(14, 0, 0, 14) : new CornerRadius(0, 14, 14, 0);
            _pillBorder.BorderThickness = isRightSide ? new Thickness(1.2, 1.2, 0, 1.2) : new Thickness(0, 1.2, 1.2, 1.2);

            _contentStack.Children.Clear();
            if (isRightSide)
            {
                _chevronText.Text = "‹";
                _chevronText.Margin = new Thickness(0, -3, 2, 0);
                _contentStack.Children.Add(_chevronText);
                _contentStack.Children.Add(_gripLine);
            }
            else
            {
                _chevronText.Text = "›";
                _chevronText.Margin = new Thickness(2, -3, 0, 0);
                _contentStack.Children.Add(_gripLine);
                _contentStack.Children.Add(_chevronText);
            }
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
            _pillBorder.ToolTip = L.T("box_handle_tip");
            UpdatePillBrush();
        }

        public void ApplyLanguage()
        {
            if (_pillBorder != null) _pillBorder.ToolTip = L.T("box_handle_tip");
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
                    90);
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

            double hiddenX = _isRightSide ? HandleWinWidth : -HandleWinWidth;
            if (!IsVisible)
            {
                _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _pillBorder.BeginAnimation(UIElement.OpacityProperty, null);
                _slideTransform.X = hiddenX;
                _pillBorder.Opacity = 0.0;
                Show();
                ApplyPinMode(_pinToDesktop);
            }

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slideTransform.BeginAnimation(
                TranslateTransform.XProperty,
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

            double hiddenX = _isRightSide ? HandleWinWidth : -HandleWinWidth;
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            DoubleAnimation slideAnim = new DoubleAnimation(hiddenX, TimeSpan.FromMilliseconds(155)) { EasingFunction = ease };
            DoubleAnimation fadeAnim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(145)) { EasingFunction = ease };
            slideAnim.Completed += delegate
            {
                if (!_isShowing && IsVisible)
                {
                    Hide();
                }
            };
            _slideTransform.BeginAnimation(TranslateTransform.XProperty, slideAnim);
            _pillBorder.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        }

        public void HideImmediately()
        {
            _isShowing = false;
            _isHovered = false;
            _slideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            _pillBorder.BeginAnimation(UIElement.OpacityProperty, null);
            _pillBorder.Opacity = 0.0;
            if (IsVisible) Hide();
        }
    }
}
