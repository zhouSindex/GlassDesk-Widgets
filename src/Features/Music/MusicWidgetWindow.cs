using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Flagship floating GlassDesk Neon Music Visualizer &amp; Media Control Widget.
    /// Captures live system audio via zero-dependency WASAPI Loopback + FFT, follows GlassDesk theme &amp; glass blur,
    /// supports 3 visualizer styles, 4 neon palettes, universal media controls, drag-snap, and independent on/off switch.
    /// </summary>
    public sealed class MusicWidgetWindow : Window
    {
        private const double BaseWidth = 364.0;
        private const double BaseHeight = 132.0;

        private readonly GlassDeskHost _host;
        private readonly MusicWidgetSettings _cfg;
        private readonly SystemAudioSpectrumEngine _audio = new SystemAudioSpectrumEngine();
        private readonly float[] _bands = new float[SystemAudioSpectrumEngine.BandCount];
        private readonly float[] _peaks = new float[SystemAudioSpectrumEngine.BandCount];

        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private GlassWidgetChrome _chrome;
        private Border _beatDot;
        private TextBlock _titleLabel;
        private TextBlock _statusBadge;
        private NeonSpectrumCanvas _spectrumCanvas;
        private Button _btnPrev, _btnPlay, _btnNext;

        private bool _allowClose = false;
        private bool _isDragging = false;
        private bool _isFullscreenSuppressed = false;
        private bool _renderingHooked = false;
        private double _lastFrameSec = 0.0;
        private double _titlePollAccum = 9.0;
        private string _detectedTrack = "";
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private DispatcherTimer _zOrderTimer;

        public IntPtr WindowHandlePublic { get { return _hwnd; } }

        public MusicWidgetWindow(GlassDeskHost host)
        {
            _host = host;
            _cfg = (_host != null && _host.Config != null && _host.Config.MusicWidget != null)
                ? _host.Config.MusicWidget
                : MusicWidgetSettings.CreateDefault();

            Title = "GlassDesk Music Neon Widget";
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
                ApplyLanguage();
                SyncAudioAndRenderLoop();
            };
            IsVisibleChanged += delegate
            {
                if (_chrome != null) _chrome.OnVisibilityChanged(IsVisible);
                SyncAudioAndRenderLoop();
                if (IsVisible) ApplyTheme();
            };
            LocationChanged += delegate { if (_chrome != null && !_isDragging) _chrome.SyncPositionOnly(this); };
            MouseMove += delegate(object s, MouseEventArgs ev) { if (_chrome != null) _chrome.OnMouseMove(ev.GetPosition(this)); };
            MouseLeave += delegate { if (_chrome != null) _chrome.OnMouseLeave(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs ev)
            {
                if (!_allowClose)
                {
                    ev.Cancel = true;
                    if (_host != null) _host.SetMusicWidgetEnabled(false);
                }
            };
        }

        private void ApplyScaledDimensions()
        {
            double sc = Math.Max(0.75, Math.Min(1.40, _cfg.ScalePercent / 100.0));
            Width = Math.Round(BaseWidth * sc);
            Height = Math.Round(BaseHeight * sc);
        }

        private void BuildUi()
        {
            Grid root = new Grid { Margin = new Thickness(12, 9, 12, 8) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top header: glowing beat orb + track title + media controls
            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _beatDot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(MediaColor.FromRgb(24, 232, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0)
            };
            Grid.SetColumn(_beatDot, 0);
            hdr.Children.Add(_beatDot);

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _titleLabel = new TextBlock
            {
                Text = L.T("music_idle_title"),
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(244, 248, 255)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _statusBadge = new TextBlock
            {
                Text = L.T("music_status_idle"),
                FontSize = 9.5,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(185, 166, 224, 255)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleStack.Children.Add(_titleLabel);
            titleStack.Children.Add(_statusBadge);
            Grid.SetColumn(titleStack, 1);
            hdr.Children.Add(titleStack);

            StackPanel controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnPrev = CreateMediaBtn("M 1.8,2.2 L 3.4,2.2 L 3.4,9.8 L 1.8,9.8 Z M 9.8,2.2 L 4.0,6.0 L 9.8,9.8 Z", delegate { MediaControlHelper.SendPrevTrack(); });
            _btnPlay = CreateMediaBtn("M 1.4,2.2 L 6.4,6.0 L 1.4,9.8 Z M 7.4,2.4 L 8.9,2.4 L 8.9,9.6 L 7.4,9.6 Z M 9.9,2.4 L 11.4,2.4 L 11.4,9.6 L 9.9,9.6 Z", delegate { MediaControlHelper.SendPlayPause(); });
            _btnNext = CreateMediaBtn("M 2.2,2.2 L 8.0,6.0 L 2.2,9.8 Z M 8.6,2.2 L 10.2,2.2 L 10.2,9.8 L 8.6,9.8 Z", delegate { MediaControlHelper.SendNextTrack(); });
            controls.Children.Add(_btnPrev);
            controls.Children.Add(_btnPlay);
            controls.Children.Add(_btnNext);
            Grid.SetColumn(controls, 2);
            hdr.Children.Add(controls);

            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            // Live neon spectrum stage (click to cycle mode smoothly!)
            _spectrumCanvas = new NeonSpectrumCanvas { Margin = new Thickness(0, 4, 0, 0), Cursor = Cursors.Hand };
            _spectrumCanvas.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (ev.ClickCount == 2)
                {
                    CycleVisualMode();
                    ev.Handled = true;
                }
            };
            Grid.SetRow(_spectrumCanvas, 1);
            root.Children.Add(_spectrumCanvas);

            _chrome = new GlassWidgetChrome(root, 16.0);
            _chrome.FestivalLayer.Surface = OceanSurface.Music;
            Content = _chrome.OuterBorder;

            MouseLeftButtonDown += OnWindowMouseLeftButtonDown;
            MouseRightButtonUp += OnWindowRightClick;
        }

        private Button CreateMediaBtn(string pathData, Action onClick)
        {
            System.Windows.Shapes.Path icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Fill = new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)),
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false
            };
            Button b = new Button
            {
                Content = icon,
                Width = 27, Height = 24,
                Margin = new Thickness(4, 0, 0, 0),
                Cursor = Cursors.Hand,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)),
                Background = new SolidColorBrush(MediaColor.FromArgb(30, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(58, 255, 255, 255)),
                BorderThickness = new Thickness(0.85),
                Focusable = false
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            b.MouseEnter += delegate { b.Background = new SolidColorBrush(MediaColor.FromArgb(84, 56, 224, 255)); };
            b.MouseLeave += delegate { b.Background = new SolidColorBrush(MediaColor.FromArgb(36, 255, 255, 255)); };
            b.Click += delegate(object s, RoutedEventArgs ev) { ev.Handled = true; if (onClick != null) onClick(); };
            return b;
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
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "MusicWidgetWindow"); }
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

            MenuItem mBars = new MenuItem { Header = L.T("music_mode_bars"), IsChecked = (_cfg.VisualMode == "bars") };
            mBars.Click += delegate { SetVisualMode("bars"); };
            MenuItem mWave = new MenuItem { Header = L.T("music_mode_wave"), IsChecked = (_cfg.VisualMode == "wave") };
            mWave.Click += delegate { SetVisualMode("wave"); };
            MenuItem mRing = new MenuItem { Header = L.T("music_mode_ring"), IsChecked = (_cfg.VisualMode == "ring") };
            mRing.Click += delegate { SetVisualMode("ring"); };
            MenuItem modeSub = new MenuItem { Header = L.T("music_menu_mode") };
            modeSub.Items.Add(mBars); modeSub.Items.Add(mWave); modeSub.Items.Add(mRing);
            cm.Items.Add(modeSub);

            MenuItem colSub = new MenuItem { Header = L.T("music_menu_color") };
            string[] schemes = new string[] { "auto", "cyber", "btth", "aurora" };
            for (int i = 0; i < schemes.Length; i++)
            {
                string sc = schemes[i];
                MenuItem ci = new MenuItem { Header = L.T("music_color_" + sc), IsChecked = (_cfg.ColorScheme == sc) };
                ci.Click += delegate { SetColorScheme(sc); };
                colSub.Items.Add(ci);
            }
            cm.Items.Add(colSub);

            MenuItem scaleSub = new MenuItem { Header = L.T("widget_menu_scale") };
            int[] scales = new int[] { 80, 100, 120, 135 };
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
            pinMi.Click += delegate
            {
                _cfg.PinToDesktop = !_cfg.PinToDesktop;
                ApplyZOrder();
                if (_host != null) AppDataStore.Save(_host.Config);
            };
            cm.Items.Add(pinMi);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsChecked = _cfg.Locked };
            lockMi.Click += delegate
            {
                _cfg.Locked = !_cfg.Locked;
                if (_host != null) AppDataStore.Save(_host.Config);
            };
            cm.Items.Add(lockMi);

            MenuItem hideMi = new MenuItem { Header = L.T("music_menu_hide") };
            hideMi.Click += delegate { if (_host != null) _host.SetMusicWidgetEnabled(false); };
            cm.Items.Add(hideMi);

            MenuItem setMi = new MenuItem { Header = L.T("tray_open_settings") };
            setMi.Click += delegate { if (_host != null) _host.OpenWidgetSettings("studio_music"); };
            cm.Items.Add(setMi);

            cm.IsOpen = true;
        }

        public void CycleVisualMode()
        {
            string next = (_cfg.VisualMode == "bars") ? "wave" : ((_cfg.VisualMode == "wave") ? "ring" : "bars");
            SetVisualMode(next);
        }

        public void SetVisualMode(string mode)
        {
            _cfg.VisualMode = MusicWidgetSettings.NormalizeVisualMode(mode);
            ApplyTheme();
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void SetColorScheme(string scheme)
        {
            _cfg.ColorScheme = MusicWidgetSettings.NormalizeColorScheme(scheme);
            ApplyTheme();
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void SetScalePercent(int pct)
        {
            _cfg.ScalePercent = Math.Max(75, Math.Min(140, pct));
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme();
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
                // Default clean top-left stack directly beneath Clock Widget (zero overlap with bottom Dock or right FileBox!)
                Left = Math.Round(wa.Left + 28.0);
                Top = Math.Round(wa.Top + 168.0);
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
            }
            SyncAudioAndRenderLoop();
        }

        public void ApplyLanguage()
        {
            if (_titleLabel != null && string.IsNullOrEmpty(_detectedTrack))
            {
                _titleLabel.Text = L.T("music_idle_title");
            }
            if (_statusBadge != null)
            {
                _statusBadge.Text = _audio.HasLiveAudio ? L.T("music_status_live") : L.T("music_status_idle");
            }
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
            bool isStarry, isStarryDay, btth;
            ResolvedGlassStyle style = _chrome.ApplyTheme(
                this, _hwnd, active, _cfg.PinToDesktop, ResolveCornerRadius(),
                _isDragging, true, false,
                out isStarry, out isStarryDay, out btth);

            bool isDefaultNormalBorder = !isStarry && !btth && !OceanTheme.Active
                && string.Equals(active.BorderMode ?? "normal", "normal", StringComparison.OrdinalIgnoreCase)
                && !ThemeEngine.IsLiquidMaterial(active);
            if (isDefaultNormalBorder)
            {
                LinearGradientBrush borderGrad = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0), EndPoint = new MediaPoint(1, 1) };
                if (_cfg.ColorScheme == "btth")
                {
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 36, 224, 255), 0.0));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, 240, 196, 104), 0.50));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 255, 78, 42), 1.0));
                }
                else if (_cfg.ColorScheme == "aurora")
                {
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 36, 255, 186), 0.0));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(180, 56, 198, 255), 0.52));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 198, 128, 255), 1.0));
                }
                else
                {
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, 32, 238, 255), 0.0));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 162, 92, 255), 0.52));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, 255, 68, 212), 1.0));
                }
                borderGrad.Freeze();
                _chrome.OuterBorder.BorderBrush = borderGrad;
                _chrome.OuterBorder.BorderThickness = new Thickness(1.1);
            }

            if (_spectrumCanvas != null)
            {
                SolidColorBrush accBrush = style.AccentSolidBrush as SolidColorBrush;
                MediaColor accentCol = (accBrush != null) ? accBrush.Color : MediaColor.FromRgb(style.R, style.G, style.B);
                _spectrumCanvas.SetVisualStyle(_cfg.VisualMode, _cfg.ColorScheme, true, accentCol);
            }
        }

        private void SyncAudioAndRenderLoop()
        {
            bool active = IsVisible && _cfg.Enabled && !_isFullscreenSuppressed && !RenderPerformance.IsPausedForLock;
            if (active)
            {
                if (!_audio.IsRunning) _audio.Start();
                if (!_renderingHooked)
                {
                    _lastFrameSec = _sw.Elapsed.TotalSeconds;
                    FrameClock.Request(this, OnRenderTick);
                    _renderingHooked = true;
                }
            }
            else
            {
                if (_renderingHooked)
                {
                    FrameClock.Release(this);
                    _renderingHooked = false;
                }
                if (_audio.IsRunning) _audio.Stop();
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isDragging || RenderPerformance.IsPausedForLock) return;
            double now = _sw.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameSec, out dt)) return;

            if (_chrome != null) _chrome.Tick(dt, now, IsMouseOver);
            _audio.SampleVisualBands(dt, _bands, _peaks);
            if (_spectrumCanvas != null)
            {
                _spectrumCanvas.UpdateSpectrum(_bands, _peaks, _audio.BassEnergy, _audio.HasLiveAudio, now);
            }

            // Beat-reactive glowing indicator dot
            if (_beatDot != null)
            {
                double b = _audio.HasLiveAudio ? _audio.BassEnergy : (0.25 + 0.20 * Math.Sin(now * 2.4));
                double sc = 0.88 + 0.36 * b;
                var scale = _beatDot.RenderTransform as ScaleTransform;
                if (scale == null || scale.IsFrozen)
                {
                    _beatDot.RenderTransformOrigin = new MediaPoint(0.5, 0.5);
                    _beatDot.RenderTransform = scale = new ScaleTransform();
                }
                scale.ScaleX = scale.ScaleY = sc;
                var color = _audio.HasLiveAudio
                    ? MediaColor.FromRgb((byte)(40 + 215 * b), (byte)(238 - 40 * b), 255)
                    : MediaColor.FromArgb(165, 96, 198, 255);
                var brush = _beatDot.Background as SolidColorBrush;
                if (brush == null || brush.IsFrozen) _beatDot.Background = new SolidColorBrush(color);
                else if (brush.Color != color) brush.Color = color;
            }

            // Refresh Now-Playing track title every 1.6 seconds cleanly
            _titlePollAccum += dt;
            if (_titlePollAccum >= 1.6)
            {
                _titlePollAccum = 0.0;
                bool live = _audio.HasLiveAudio;
                string track = MediaControlHelper.DetectNowPlayingTitle(live);
                _detectedTrack = track;
                if (_titleLabel != null)
                {
                    _titleLabel.Text = !string.IsNullOrEmpty(track)
                        ? track
                        : (live ? L.T("music_live_generic") : L.T("music_idle_title"));
                }
                if (_statusBadge != null)
                {
                    _statusBadge.Text = live ? L.T("music_status_live") : L.T("music_status_idle");
                }
            }
        }

        internal void SetSimulatedPreview(float[] bands, float[] peaks, float bass, string trackTitle, string visualMode, string colorScheme)
        {
            _cfg.VisualMode = MusicWidgetSettings.NormalizeVisualMode(visualMode);
            _cfg.ColorScheme = MusicWidgetSettings.NormalizeColorScheme(colorScheme);
            ApplyTheme();
            if (_titleLabel != null && !string.IsNullOrEmpty(trackTitle)) _titleLabel.Text = trackTitle;
            if (_statusBadge != null) _statusBadge.Text = L.T("music_status_live");
            if (_spectrumCanvas != null)
            {
                _spectrumCanvas.UpdateSpectrum(bands, peaks, bass, true, 1.85);
            }
        }

        public void ForceClose()
        {
            _allowClose = true;
            if (_renderingHooked) { FrameClock.Release(this); _renderingHooked = false; }
            if (_zOrderTimer != null) { _zOrderTimer.Stop(); _zOrderTimer = null; }
            if (_chrome != null) _chrome.Dispose();
            _audio.Dispose();
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MusicWidgetWindow"); }
        }
    }
}
