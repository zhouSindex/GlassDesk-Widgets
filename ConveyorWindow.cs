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
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal class ConveyorSlot
    {
        public DockItemConfig Item { get; set; }
        public Border Root { get; set; }
        public TranslateTransform Translate { get; set; }
        public ScaleTransform IconScale { get; set; }
        public Border HighlightBg { get; set; }
        public TextBlock Label { get; set; }
        public double BaseX { get; set; }
    }

    public class ConveyorWindow : Window
    {
        private const double SlotPitch = 78.0;
        private const double DockHeight = 92.0;

        private GlassDeskHost _host;
        private GlassDeskConfig _config;
        private DockSettings _dockCfg;
        private HwndSource _hwndSource;
        private IntPtr _hwnd;

        private Border _outerGlassBorder;
        private Grid _mainGrid;
        private Border _dragGrip;
        private Grid _conveyorHost;
        private Canvas _trackCanvas;
        private Border _dropOverlay;
        private TextBlock _emptyHint;

        private List<ConveyorSlot> _slots = new List<ConveyorSlot>();
        private Dictionary<string, BitmapSource> _iconCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        private double _totalTrackWidth = 0;
        private double _scrollOffset = 0;
        private double _currentSpeed = 0;
        private double _wheelBoost = 0;
        private bool _isMouseOverDock = false;
        private bool _isContextMenuOpen = false;
        private Stopwatch _stopwatch = new Stopwatch();
        private double _lastFrameTime = 0;

        private DispatcherTimer _zOrderTimer;
        private DateTime _lastLaunchTime = DateTime.MinValue;
        private string _lastLaunchPath = null;
        private bool _allowClose = false;

        public ConveyorWindow(GlassDeskHost host)
        {
            _host = host;
            _config = host.Config;
            _dockCfg = _config.Dock;

            Title = "琉璃桌面 · 应用传送带";
            Height = DockHeight;
            Width = _dockCfg.Width;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = false;
            Background = MediaBrushes.Transparent;
            AllowDrop = true;
            Topmost = !_dockCfg.PinToDesktop;

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 0;
            chrome.GlassFrameThickness = new Thickness(-1);
            chrome.ResizeBorderThickness = new Thickness(0);
            chrome.CornerRadius = new CornerRadius(0);
            WindowChrome.SetWindowChrome(this, chrome);

            BuildUI();
            PositionWindow();

            SourceInitialized += OnWindowSourceInitialized;
            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            MouseEnter += OnDockMouseEnter;
            MouseLeave += OnDockMouseLeave;
            PreviewMouseWheel += OnDockMouseWheel;
            PreviewDragEnter += OnDockDragEnter;
            PreviewDragOver += OnDockDragOver;
            PreviewDragLeave += OnDockDragLeave;
            PreviewDrop += OnDockDrop;
            MouseRightButtonUp += OnDockRightClick;
            LocationChanged += OnDockLocationChanged;
        }

        public void ForceClose()
        {
            _allowClose = true;
            Close();
        }

        private ThemeSettings ActiveTheme
        {
            get { return _config.GlobalTheme.SyncAll ? _config.GlobalTheme : _dockCfg.LocalTheme; }
        }

        private void BuildUI()
        {
            _outerGlassBorder = new Border();
            _outerGlassBorder.CornerRadius = new CornerRadius(10);
            _outerGlassBorder.BorderThickness = new Thickness(1);
            _outerGlassBorder.ClipToBounds = true;

            _mainGrid = new Grid();
            _mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            _mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });

            _dragGrip = new Border();
            _dragGrip.Background = MediaBrushes.Transparent;
            _dragGrip.Cursor = _dockCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
            _dragGrip.ToolTip = "按住拖动位置（右键可换色、调速度或隐藏）";
            _dragGrip.MouseLeftButtonDown += OnGripMouseDown;

            Grid dots = new Grid();
            dots.Width = 10;
            dots.Height = 26;
            dots.HorizontalAlignment = HorizontalAlignment.Center;
            dots.VerticalAlignment = VerticalAlignment.Center;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    Border dot = new Border();
                    dot.Width = 3;
                    dot.Height = 3;
                    dot.CornerRadius = new CornerRadius(1.5);
                    dot.Background = new SolidColorBrush(MediaColor.FromArgb(140, 255, 255, 255));
                    dot.HorizontalAlignment = HorizontalAlignment.Left;
                    dot.VerticalAlignment = VerticalAlignment.Top;
                    dot.Margin = new Thickness(c * 6 + 1, r * 9 + 2, 0, 0);
                    dots.Children.Add(dot);
                }
            }
            _dragGrip.Child = dots;
            Grid.SetColumn(_dragGrip, 0);
            _mainGrid.Children.Add(_dragGrip);

            _conveyorHost = new Grid();
            _conveyorHost.ClipToBounds = true;
            _conveyorHost.Background = MediaBrushes.Transparent;
            _conveyorHost.MouseLeftButtonDown += OnBackgroundMouseDown;

            _trackCanvas = new Canvas();
            _trackCanvas.Background = MediaBrushes.Transparent;
            _conveyorHost.Children.Add(_trackCanvas);

            _emptyHint = new TextBlock();
            _emptyHint.Text = "将应用快捷方式或程序拖到这里，即可开始循环滚动";
            _emptyHint.FontSize = 13;
            _emptyHint.FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
            _emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyHint.VerticalAlignment = VerticalAlignment.Center;
            _emptyHint.Visibility = Visibility.Collapsed;
            _conveyorHost.Children.Add(_emptyHint);

            Grid.SetColumn(_conveyorHost, 1);
            _mainGrid.Children.Add(_conveyorHost);

            _dropOverlay = new Border();
            _dropOverlay.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(230, 255, 255, 255));
            _dropOverlay.BorderThickness = new Thickness(2);
            _dropOverlay.CornerRadius = new CornerRadius(8);
            _dropOverlay.Margin = new Thickness(4);
            _dropOverlay.Visibility = Visibility.Collapsed;
            _dropOverlay.IsHitTestVisible = false;

            TextBlock dropText = new TextBlock();
            dropText.Text = "+ 松开添加到应用传送带";
            dropText.Foreground = MediaBrushes.White;
            dropText.FontSize = 15;
            dropText.FontWeight = FontWeights.SemiBold;
            dropText.FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
            dropText.HorizontalAlignment = HorizontalAlignment.Center;
            dropText.VerticalAlignment = VerticalAlignment.Center;
            _dropOverlay.Child = dropText;

            Grid.SetColumnSpan(_dropOverlay, 3);
            _mainGrid.Children.Add(_dropOverlay);

            _outerGlassBorder.Child = _mainGrid;
            Content = _outerGlassBorder;
        }

        private void PositionWindow()
        {
            Rect workArea = SystemParameters.WorkArea;
            if (_dockCfg.Left < -90000 || _dockCfg.Top < -90000)
            {
                Left = workArea.Left + (workArea.Width - Width) / 2.0;
                Top = workArea.Top + 14.0;
            }
            else
            {
                double maxLeft = workArea.Right - 80;
                double minLeft = workArea.Left - Width + 80;
                double maxTop = workArea.Bottom - 40;
                double minTop = workArea.Top;

                Left = Math.Max(minLeft, Math.Min(maxLeft, _dockCfg.Left));
                Top = Math.Max(minTop, Math.Min(maxTop, _dockCfg.Top));
            }
        }

        public void ResetPositionToTopCenter()
        {
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Left + (workArea.Width - Width) / 2.0;
            Top = workArea.Top + 14.0;
            _dockCfg.Left = Left;
            _dockCfg.Top = Top;
            AppDataStore.Save(_config);
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null)
            {
                if (_hwndSource.CompositionTarget != null)
                {
                    _hwndSource.CompositionTarget.BackgroundColor = MediaColor.FromArgb(0, 0, 0, 0);
                }
                _hwndSource.AddHook(WndProc);
            }

            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

            ApplyTheme();
            ApplyPinMode();
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            RebuildTrack();
            ApplyTheme();
            ApplyPinMode();

            _stopwatch.Start();
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnCompositionRendering;

            _zOrderTimer = new DispatcherTimer();
            _zOrderTimer.Interval = TimeSpan.FromMilliseconds(900);
            _zOrderTimer.Tick += delegate
            {
                if (IsVisible && _dockCfg.PinToDesktop && !_isContextMenuOpen && _hwnd != IntPtr.Zero)
                {
                    IntPtr targetAfter;
                    if (NativeMethods.NeedsDesktopZOrderFix(_hwnd, out targetAfter))
                    {
                        NativeMethods.SetWindowPos(
                            _hwnd,
                            targetAfter,
                            0, 0, 0, 0,
                            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                    }
                }
            };
            _zOrderTimer.Start();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (_zOrderTimer != null)
            {
                _zOrderTimer.Stop();
                _zOrderTimer = null;
            }
            CompositionTarget.Rendering -= OnCompositionRendering;
            _dockCfg.Left = Left;
            _dockCfg.Top = Top;
            _dockCfg.Width = Width;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _dockCfg.PinToDesktop)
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
            else if (msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE) handled = true;
            }
            return IntPtr.Zero;
        }

        public void ApplyTheme()
        {
            ResolvedGlassStyle style = ThemeEngine.Resolve(ActiveTheme);

            _outerGlassBorder.Background = style.OuterBackground;
            _outerGlassBorder.BorderBrush = style.OuterBorderBrush;
            _dropOverlay.Background = style.DropOverlayBgBrush;
            _emptyHint.Foreground = style.PrimaryTextBrush;

            if (_hwnd != IntPtr.Zero)
            {
                if (style.IsTransparentMode)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
                else
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND, style.DwmAbgrColor, true, style.DwmBorderBgr);
                }
            }

            for (int i = 0; i < _slots.Count; i++)
            {
                _slots[i].Label.Foreground = style.PrimaryTextBrush;
            }
        }

        public void ApplyPinMode()
        {
            if (_hwnd == IntPtr.Zero) return;

            if (_dockCfg.PinToDesktop)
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

        private BitmapSource GetCachedIcon(string path)
        {
            BitmapSource cached;
            if (_iconCache.TryGetValue(path, out cached)) return cached;
            BitmapSource bmp = NativeMethods.ExtractVisual(path, 96, true, false);
            _iconCache[path] = bmp;
            return bmp;
        }

        public void ReloadDockItems()
        {
            _iconCache.Clear();
            RebuildTrack();
        }

        private void RebuildTrack()
        {
            _trackCanvas.Children.Clear();
            _slots.Clear();
            _scrollOffset = 0;

            if (_dockCfg.Items == null || _dockCfg.Items.Count == 0)
            {
                _emptyHint.Visibility = Visibility.Visible;
                _totalTrackWidth = 0;
                return;
            }

            _emptyHint.Visibility = Visibility.Collapsed;

            double viewportW = Math.Max(300.0, Width - 32.0);
            int baseCount = _dockCfg.Items.Count;
            int repeatCount = 1;
            while (baseCount * repeatCount * SlotPitch < viewportW + SlotPitch * 2)
            {
                repeatCount++;
            }

            int totalSlots = baseCount * repeatCount;
            _totalTrackWidth = totalSlots * SlotPitch;

            ResolvedGlassStyle curStyle = ThemeEngine.Resolve(ActiveTheme);
            for (int i = 0; i < totalSlots; i++)
            {
                DockItemConfig item = _dockCfg.Items[i % baseCount];
                ConveyorSlot slot = CreateSlotVisual(item, i * SlotPitch, curStyle.PrimaryTextBrush);
                _slots.Add(slot);
                _trackCanvas.Children.Add(slot.Root);
            }

            LayoutSlots();
        }

        private ConveyorSlot CreateSlotVisual(DockItemConfig item, double baseX, MediaBrush labelBrush)
        {
            ConveyorSlot slot = new ConveyorSlot { Item = item, BaseX = baseX };

            Border root = new Border
            {
                Width = SlotPitch - 6,
                Height = DockHeight - 10,
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = item.Name + "\n单击打开 · 右键移除"
            };

            TranslateTransform translate = new TranslateTransform(baseX, 4);
            root.RenderTransform = translate;

            Grid inner = new Grid();
            Border highlight = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(1, 2, 1, 2)
            };
            inner.Children.Add(highlight);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            MediaImage img = new MediaImage
            {
                Width = 40,
                Height = 40,
                Margin = new Thickness(0, 4, 0, 3),
                Source = GetCachedIcon(item.Path),
                RenderTransformOrigin = new MediaPoint(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ScaleTransform scale = new ScaleTransform(1.0, 1.0);
            img.RenderTransform = scale;
            sp.Children.Add(img);

            TextBlock lbl = new TextBlock
            {
                Text = item.Name,
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = labelBrush,
                MaxWidth = SlotPitch - 10,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sp.Children.Add(lbl);

            inner.Children.Add(sp);
            root.Child = inner;

            slot.Root = root;
            slot.Translate = translate;
            slot.IconScale = scale;
            slot.HighlightBg = highlight;
            slot.Label = lbl;

            root.MouseEnter += delegate
            {
                AnimateScale(scale, 1.18, 150);
                highlight.Background = new SolidColorBrush(MediaColor.FromArgb(88, 255, 255, 255));
                highlight.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(145, 255, 255, 255));
            };

            root.MouseLeave += delegate
            {
                AnimateScale(scale, 1.0, 180);
                highlight.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                highlight.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
            };

            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (Keyboard.Modifiers == ModifierKeys.Alt && !_dockCfg.Locked)
                {
                    StartWindowDrag();
                    ev.Handled = true;
                    return;
                }
                AnimateScale(scale, 0.92, 70);
                root.CaptureMouse();
                ev.Handled = true;
            };

            root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                bool wasCaptured = root.IsMouseCaptured;
                if (wasCaptured) root.ReleaseMouseCapture();
                AnimateScale(scale, 1.18, 120);
                if (wasCaptured) LaunchItem(item);
                ev.Handled = true;
            };

            root.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                ShowContextMenu(item);
            };

            return slot;
        }

        private void AnimateScale(ScaleTransform transform, double target, int durationMs)
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (!IsVisible) return;

            double now = _stopwatch.Elapsed.TotalSeconds;
            double dt = now - _lastFrameTime;
            _lastFrameTime = now;
            if (dt <= 0) return;
            if (dt > 0.05) dt = 0.05;
            if (_totalTrackWidth <= 0 || _slots.Count == 0) return;

            bool shouldPause = _dockCfg.Paused || _isMouseOverDock || _isContextMenuOpen;
            double targetSpeed = shouldPause ? 0.0 : (_dockCfg.Speed * _dockCfg.Direction);

            double dampRate = shouldPause ? 26.0 : 10.0;
            _currentSpeed += (targetSpeed - _currentSpeed) * (1.0 - Math.Exp(-dampRate * dt));

            if (Math.Abs(_wheelBoost) > 0.2)
            {
                _scrollOffset += _wheelBoost * dt;
                _wheelBoost *= Math.Exp(-8.5 * dt);
            }
            else
            {
                _wheelBoost = 0;
            }

            if (Math.Abs(_currentSpeed) > 0.05 || Math.Abs(_wheelBoost) > 0.05)
            {
                _scrollOffset += _currentSpeed * dt;
                _scrollOffset = ((_scrollOffset % _totalTrackWidth) + _totalTrackWidth) % _totalTrackWidth;
                LayoutSlots();
            }
        }

        private void LayoutSlots()
        {
            double trackW = _totalTrackWidth;
            if (trackW <= 0) return;

            double viewW = _conveyorHost.ActualWidth;
            if (viewW <= 0) viewW = Math.Max(300.0, Width - 32.0);
            double fadeZone = 44.0;
            double slotCenterOffset = (SlotPitch - 6.0) * 0.5;

            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot slot = _slots[i];
                double rawX = slot.BaseX - _scrollOffset;
                double wrappedX = ((rawX % trackW) + trackW) % trackW;
                if (wrappedX > trackW - SlotPitch) wrappedX -= trackW;
                slot.Translate.X = wrappedX;

                double center = wrappedX + slotCenterOffset;
                double op = 1.0;
                if (center < fadeZone) op = center / fadeZone;
                else if (center > viewW - fadeZone) op = (viewW - center) / fadeZone;
                if (op < 0.0) op = 0.0;
                if (op > 1.0) op = 1.0;
                slot.Root.Opacity = op;
            }
        }

        private void LaunchItem(DockItemConfig item)
        {
            if (item == null || string.IsNullOrEmpty(item.Path)) return;

            DateTime now = DateTime.UtcNow;
            if (string.Equals(_lastLaunchPath, item.Path, StringComparison.OrdinalIgnoreCase) &&
                (now - _lastLaunchTime).TotalMilliseconds < 450)
            {
                return;
            }
            _lastLaunchTime = now;
            _lastLaunchPath = item.Path;

            try
            {
                if (!File.Exists(item.Path) && !Directory.Exists(item.Path))
                {
                    MessageBox.Show("找不到目标文件：\n" + item.Path + "\n\n可右键移除该图标后重新拖入。", "快捷方式已失效", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo { FileName = item.Path, UseShellExecute = true };
                string dir = Path.GetDirectoryName(item.Path);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开 " + item.Name + "：\n" + ex.Message, "启动提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnDockMouseEnter(object sender, MouseEventArgs e) { _isMouseOverDock = true; }
        private void OnDockMouseLeave(object sender, MouseEventArgs e) { _isMouseOverDock = false; }

        private void OnDockMouseWheel(object sender, MouseWheelEventArgs e)
        {
            _wheelBoost += (e.Delta > 0 ? -420.0 : 420.0);
            e.Handled = true;
        }

        private void OnGripMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_dockCfg.Locked)
            {
                StartWindowDrag();
                e.Handled = true;
            }
        }

        private void OnBackgroundMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_dockCfg.Locked)
            {
                StartWindowDrag();
                e.Handled = true;
            }
        }

        private void StartWindowDrag()
        {
            try
            {
                DragMove();
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                AppDataStore.Save(_config);
                if (_dockCfg.PinToDesktop) ApplyPinMode();
            }
            catch
            {
            }
        }

        private void OnDockLocationChanged(object sender, EventArgs e)
        {
            if (IsLoaded)
            {
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
            }
        }

        private void OnDockDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dropOverlay.Visibility = Visibility.Visible;
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDockDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDockDragLeave(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
        }

        private void OnDockDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            bool addedAny = false;
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                if (string.IsNullOrEmpty(f)) continue;
                string managedPath = AppDataStore.ImportIfShortcut(f);
                bool exists = false;
                for (int j = 0; j < _dockCfg.Items.Count; j++)
                {
                    if (string.Equals(_dockCfg.Items[j].Path, managedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (exists) continue;

                _dockCfg.Items.Add(new DockItemConfig { Path = managedPath, Name = AppDataStore.CleanDisplayName(f) });
                addedAny = true;
            }

            if (addedAny)
            {
                AppDataStore.Save(_config);
                RebuildTrack();
            }
            e.Handled = true;
        }

        private void OnDockRightClick(object sender, MouseButtonEventArgs e)
        {
            ShowContextMenu(null);
            e.Handled = true;
        }

        private void ShowContextMenu(DockItemConfig targetItem)
        {
            ContextMenu menu = new ContextMenu();
            menu.Closed += delegate { _isContextMenuOpen = false; };
            _isContextMenuOpen = true;

            if (targetItem != null)
            {
                MenuItem openItem = new MenuItem { Header = "打开 " + targetItem.Name };
                openItem.Click += delegate { LaunchItem(targetItem); };
                menu.Items.Add(openItem);

                MenuItem restoreOneItem = new MenuItem { Header = "还原 " + targetItem.Name + " 到桌面" };
                restoreOneItem.Click += delegate
                {
                    if (AppDataStore.RestoreShortcutToDesktop(targetItem))
                    {
                        AppDataStore.Save(_config);
                        MessageBox.Show("已将“" + targetItem.Name + "”还原到桌面。", "还原成功", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                };
                menu.Items.Add(restoreOneItem);

                MenuItem removeItem = new MenuItem { Header = "从传送带移除 " + targetItem.Name };
                removeItem.Click += delegate
                {
                    _dockCfg.Items.Remove(targetItem);
                    AppDataStore.Save(_config);
                    RebuildTrack();
                };
                menu.Items.Add(removeItem);
                menu.Items.Add(new Separator());
            }

            MenuItem pauseItem = new MenuItem { Header = _dockCfg.Paused ? "继续滚动" : "暂停滚动" };
            pauseItem.Click += delegate { _dockCfg.Paused = !_dockCfg.Paused; AppDataStore.Save(_config); };
            menu.Items.Add(pauseItem);

            MenuItem speedMenu = new MenuItem { Header = "滚动速度" };
            AddSpeedChoice(speedMenu, "舒缓慢速", 22.0);
            AddSpeedChoice(speedMenu, "柔和适中（推荐）", 48.0);
            AddSpeedChoice(speedMenu, "轻快流动", 85.0);
            AddSpeedChoice(speedMenu, "高速传送", 140.0);
            menu.Items.Add(speedMenu);

            MenuItem dirMenu = new MenuItem { Header = "滚动方向" };
            MenuItem dirLeft = new MenuItem { Header = "向左滚动", IsCheckable = true, IsChecked = (_dockCfg.Direction == 1) };
            dirLeft.Click += delegate { _dockCfg.Direction = 1; AppDataStore.Save(_config); };
            MenuItem dirRight = new MenuItem { Header = "向右滚动", IsCheckable = true, IsChecked = (_dockCfg.Direction == -1) };
            dirRight.Click += delegate { _dockCfg.Direction = -1; AppDataStore.Save(_config); };
            dirMenu.Items.Add(dirLeft);
            dirMenu.Items.Add(dirRight);
            menu.Items.Add(dirMenu);

            MenuItem colorMenu = new MenuItem { Header = "配色色系" };
            MenuItem frostMenu = new MenuItem { Header = "磨砂透明度" };
            ThemeEngine.PopulateWpfThemeMenus(
                colorMenu, frostMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(true, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomColorPicker(true);
                });
            menu.Items.Add(colorMenu);
            menu.Items.Add(frostMenu);

            MenuItem widthMenu = new MenuItem { Header = "长条宽度" };
            AddWidthChoice(widthMenu, "紧凑 (580px)", 580);
            AddWidthChoice(widthMenu, "标准 (820px)", 820);
            AddWidthChoice(widthMenu, "宽幅 (1040px)", 1040);
            AddWidthChoice(widthMenu, "超宽 (1280px)", 1280);
            menu.Items.Add(widthMenu);

            menu.Items.Add(new Separator());

            MenuItem pinDesktopItem = new MenuItem { Header = "贴在桌面壁纸上（不遮挡窗口）", IsCheckable = true, IsChecked = _dockCfg.PinToDesktop };
            pinDesktopItem.Click += delegate { _dockCfg.PinToDesktop = true; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(pinDesktopItem);

            MenuItem topmostItem = new MenuItem { Header = "始终悬浮置顶", IsCheckable = true, IsChecked = !_dockCfg.PinToDesktop };
            topmostItem.Click += delegate { _dockCfg.PinToDesktop = false; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(topmostItem);

            MenuItem lockItem = new MenuItem { Header = "锁定位置（防止误拖）", IsCheckable = true, IsChecked = _dockCfg.Locked };
            lockItem.Click += delegate
            {
                _dockCfg.Locked = !_dockCfg.Locked;
                _dragGrip.Cursor = _dockCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
                AppDataStore.Save(_config);
            };
            menu.Items.Add(lockItem);

            menu.Items.Add(new Separator());

            MenuItem addItem = new MenuItem { Header = "浏览添加应用..." };
            addItem.Click += delegate { BrowseAndAddItem(); };
            menu.Items.Add(addItem);

            MenuItem rescanItem = new MenuItem { Header = "从桌面选择导入快捷方式..." };
            rescanItem.Click += delegate { _host.RunDesktopShortcutImportWizard(false); };
            menu.Items.Add(rescanItem);

            MenuItem restoreAllItem = new MenuItem { Header = "还原已隐藏的桌面快捷方式" };
            restoreAllItem.Click += delegate { _host.RestoreAllHiddenDesktopShortcuts(); };
            menu.Items.Add(restoreAllItem);

            MenuItem resetPosItem = new MenuItem { Header = "还原到屏幕顶部居中" };
            resetPosItem.Click += delegate { ResetPositionToTopCenter(); };
            menu.Items.Add(resetPosItem);

            MenuItem hideItem = new MenuItem { Header = "隐藏传送带（可在托盘恢复）" };
            hideItem.Click += delegate { _host.SetDockVisible(false); };
            menu.Items.Add(hideItem);

            MenuItem startupItem = new MenuItem { Header = "开机自动启动琉璃桌面", IsCheckable = true, IsChecked = StartupHelper.IsEnabled() };
            startupItem.Click += delegate { StartupHelper.SetEnabled(!StartupHelper.IsEnabled()); };
            menu.Items.Add(startupItem);

            menu.Items.Add(new Separator());

            MenuItem exitItem = new MenuItem { Header = "退出琉璃桌面" };
            exitItem.Click += delegate { _host.ExitAll(); };
            menu.Items.Add(exitItem);

            menu.PlacementTarget = this;
            menu.IsOpen = true;
        }

        private void AddSpeedChoice(MenuItem parent, string label, double speed)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = Math.Abs(_dockCfg.Speed - speed) < 1.0 };
            mi.Click += delegate { _dockCfg.Speed = speed; AppDataStore.Save(_config); };
            parent.Items.Add(mi);
        }

        private void AddWidthChoice(MenuItem parent, string label, double newWidth)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = Math.Abs(Width - newWidth) < 10 };
            mi.Click += delegate
            {
                double center = Left + Width / 2.0;
                Width = newWidth;
                Left = center - Width / 2.0;
                _dockCfg.Width = Width;
                _dockCfg.Left = Left;
                AppDataStore.Save(_config);
                RebuildTrack();
            };
            parent.Items.Add(mi);
        }

        private void BrowseAndAddItem()
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "选择要添加到传送带的应用或快捷方式",
                Filter = "应用与快捷方式 (*.lnk;*.exe;*.url)|*.lnk;*.exe;*.url|所有文件 (*.*)|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog() == true)
            {
                bool changed = false;
                for (int i = 0; i < dlg.FileNames.Length; i++)
                {
                    string f = dlg.FileNames[i];
                    _dockCfg.Items.Add(new DockItemConfig
                    {
                        Path = AppDataStore.ImportIfShortcut(f),
                        Name = AppDataStore.CleanDisplayName(f)
                    });
                    changed = true;
                }
                if (changed)
                {
                    AppDataStore.Save(_config);
                    RebuildTrack();
                }
            }
        }
    }
}
