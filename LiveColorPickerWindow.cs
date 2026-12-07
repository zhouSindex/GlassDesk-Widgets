using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public class LiveColorPickerWindow : Window
    {
        private const double SvWidth = 276.0;
        private const double SvHeight = 164.0;
        private const double HueWidth = 276.0;
        private const double HueHeight = 18.0;

        private Action<byte, byte, byte> _onLivePreview;
        private byte _origR, _origG, _origB;

        // Locked (clicked) HSV vs hovered preview (coalesced per display frame)
        private double _lockedH, _lockedS, _lockedV;
        private double _pendingH, _pendingS, _pendingV;
        private bool _pendingNotify = false;
        private bool _frameDirty = false;
        private bool _isDraggingSv = false;
        private bool _isDraggingHue = false;
        private bool _updatingHexText = false;

        // Reusable mutable brushes — zero per-frame allocations
        private SolidColorBrush _svHueBrush;
        private SolidColorBrush _previewChipBrush;
        private SolidColorBrush _okBtnBrush;

        private Canvas _svCanvas;
        private Border _svBaseHueLayer;
        private Ellipse _svThumb;
        private Canvas _hueCanvas;
        private Border _hueThumb;
        private Border _previewChip;
        private TextBox _hexInput;
        private TextBlock _rgbLabel;
        private Button _okBtn;

        public bool Confirmed { get; private set; }
        public byte SelectedR { get; private set; }
        public byte SelectedG { get; private set; }
        public byte SelectedB { get; private set; }

        private static readonly byte[][] QuickSwatches = new byte[][]
        {
            new byte[] { 184, 146, 240 }, // 薰衣草紫
            new byte[] { 244, 162,  97 }, // 落日暖橙
            new byte[] { 245, 238, 219 }, // 奶油米白
            new byte[] { 244, 168, 200 }, // 樱花粉桃
            new byte[] { 138, 198, 242 }, // 海盐冰蓝
            new byte[] { 146, 223, 196 }, // 薄荷抹茶
            new byte[] { 246, 210, 148 }, // 暖杏奶油
            new byte[] { 166, 184, 232 }, // 雾霾蓝紫
            new byte[] { 232, 134, 142 }, // 玫瑰豆沙
            new byte[] {  42,  44,  58 }  // 曜石烟黑
        };

        private string _headerTitle;
        private string _headerSubtitle;

        public LiveColorPickerWindow(byte initialR, byte initialG, byte initialB, Action<byte, byte, byte> onLivePreview)
            : this(initialR, initialG, initialB, onLivePreview, L.T("picker_color_title"), L.T("picker_color_sub"))
        {
        }

        public LiveColorPickerWindow(byte initialR, byte initialG, byte initialB, Action<byte, byte, byte> onLivePreview, string headerTitle, string headerSubtitle)
        {
            _headerTitle = string.IsNullOrEmpty(headerTitle) ? L.T("picker_color_title") : headerTitle;
            _headerSubtitle = string.IsNullOrEmpty(headerSubtitle) ? L.T("picker_color_sub") : headerSubtitle;
            _origR = initialR;
            _origG = initialG;
            _origB = initialB;
            SelectedR = initialR;
            SelectedG = initialG;
            SelectedB = initialB;
            _onLivePreview = onLivePreview;
            Confirmed = false;

            RgbToHsv(initialR, initialG, initialB, out _lockedH, out _lockedS, out _lockedV);
            _pendingH = _lockedH;
            _pendingS = _lockedS;
            _pendingV = _lockedV;

            _svHueBrush = new SolidColorBrush(Colors.MediumPurple);
            _previewChipBrush = new SolidColorBrush(MediaColor.FromRgb(initialR, initialG, initialB));
            _okBtnBrush = new SolidColorBrush(MediaColor.FromRgb(138, 96, 224));

            Title = _headerTitle + L.T("color_picker_live_suffix");
            Width = 324;
            Height = 406;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush(MediaColor.FromRgb(250, 248, 255));

            BuildUI();
            ApplyHsvImmediate(_lockedH, _lockedS, _lockedV, false);
            CompositionTarget.Rendering += OnPickerRendering;
        }

        private void BuildUI()
        {
            StackPanel root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            root.Children.Add(new TextBlock
            {
                Text = _headerTitle,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 26, 74))
            });
            root.Children.Add(new TextBlock
            {
                Text = _headerSubtitle,
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(118, 102, 148)),
                Margin = new Thickness(0, 3, 0, 12)
            });

            // 1. 2D Saturation-Value Canvas
            Border svFrame = new Border
            {
                Width = SvWidth,
                Height = SvHeight,
                CornerRadius = new CornerRadius(10),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(140, 160, 150, 185)),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Cursor = Cursors.Cross
            };

            Grid svLayers = new Grid();
            _svBaseHueLayer = new Border { Background = _svHueBrush };
            svLayers.Children.Add(_svBaseHueLayer);

            // White -> Transparent horizontal gradient (Saturation)
            LinearGradientBrush satGrad = new LinearGradientBrush(
                MediaColor.FromArgb(255, 255, 255, 255),
                MediaColor.FromArgb(0, 255, 255, 255),
                new MediaPoint(0, 0.5),
                new MediaPoint(1, 0.5));
            svLayers.Children.Add(new Border { Background = satGrad });

            // Transparent -> Black vertical gradient (Value)
            LinearGradientBrush valGrad = new LinearGradientBrush(
                MediaColor.FromArgb(0, 0, 0, 0),
                MediaColor.FromArgb(255, 0, 0, 0),
                new MediaPoint(0.5, 0),
                new MediaPoint(0.5, 1));
            svLayers.Children.Add(new Border { Background = valGrad });

            _svCanvas = new Canvas
            {
                Width = SvWidth,
                Height = SvHeight,
                Background = MediaBrushes.Transparent
            };

            _svThumb = new Ellipse
            {
                Width = 14,
                Height = 14,
                Stroke = MediaBrushes.White,
                StrokeThickness = 2.5,
                Fill = MediaBrushes.Transparent,
                IsHitTestVisible = false
            };
            _svCanvas.Children.Add(_svThumb);
            svLayers.Children.Add(_svCanvas);
            svFrame.Child = svLayers;

            _svCanvas.MouseMove += OnSvMouseMove;
            _svCanvas.MouseLeave += OnSvMouseLeave;
            _svCanvas.MouseLeftButtonDown += OnSvMouseDown;
            _svCanvas.MouseLeftButtonUp += OnSvMouseUp;

            root.Children.Add(svFrame);

            // 2. Rainbow Hue Bar
            Border hueFrame = new Border
            {
                Width = HueWidth,
                Height = HueHeight,
                CornerRadius = new CornerRadius(9),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(130, 160, 150, 185)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 12, 0, 12),
                ClipToBounds = true,
                Cursor = Cursors.Hand
            };

            LinearGradientBrush rainbow = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0.5),
                EndPoint = new MediaPoint(1, 0.5)
            };
            rainbow.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 0, 0), 0.00));
            rainbow.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 255, 0), 0.167));
            rainbow.GradientStops.Add(new GradientStop(MediaColor.FromRgb(0, 255, 0), 0.333));
            rainbow.GradientStops.Add(new GradientStop(MediaColor.FromRgb(0, 255, 255), 0.500));
            rainbow.GradientStops.Add(new GradientStop(MediaColor.FromRgb(0, 0, 255), 0.667));
            rainbow.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 0, 255), 0.833));
            rainbow.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 0, 0), 1.00));

            _hueCanvas = new Canvas
            {
                Width = HueWidth,
                Height = HueHeight,
                Background = rainbow
            };

            _hueThumb = new Border
            {
                Width = 8,
                Height = HueHeight - 2,
                CornerRadius = new CornerRadius(4),
                Background = MediaBrushes.White,
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(180, 60, 50, 80)),
                BorderThickness = new Thickness(1.2),
                IsHitTestVisible = false
            };
            Canvas.SetTop(_hueThumb, 0);
            _hueCanvas.Children.Add(_hueThumb);
            hueFrame.Child = _hueCanvas;

            _hueCanvas.MouseMove += OnHueMouseMove;
            _hueCanvas.MouseLeave += OnHueMouseLeave;
            _hueCanvas.MouseLeftButtonDown += OnHueMouseDown;
            _hueCanvas.MouseLeftButtonUp += OnHueMouseUp;

            root.Children.Add(hueFrame);

            // 3. Quick hover-preview swatch dots
            StackPanel swatchRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            };
            for (int i = 0; i < QuickSwatches.Length; i++)
            {
                byte sr = QuickSwatches[i][0];
                byte sg = QuickSwatches[i][1];
                byte sb = QuickSwatches[i][2];

                Border dot = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = new SolidColorBrush(MediaColor.FromRgb(sr, sg, sb)),
                    BorderBrush = new SolidColorBrush(MediaColor.FromArgb(130, 120, 115, 135)),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(2.5, 0, 2.5, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = L.F("color_picker_swatch_tip", sr, sg, sb)
                };

                dot.MouseEnter += delegate
                {
                    dot.BorderBrush = new SolidColorBrush(MediaColor.FromRgb(70, 50, 120));
                    dot.BorderThickness = new Thickness(1.8);
                    double h, s, v;
                    RgbToHsv(sr, sg, sb, out h, out s, out v);
                    SyncVisualsFromHsv(h, s, v, true);
                };
                dot.MouseLeave += delegate
                {
                    dot.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(130, 120, 115, 135));
                    dot.BorderThickness = new Thickness(1);
                    SyncVisualsFromHsv(_lockedH, _lockedS, _lockedV, true);
                };
                dot.MouseLeftButtonUp += delegate
                {
                    RgbToHsv(sr, sg, sb, out _lockedH, out _lockedS, out _lockedV);
                    SyncVisualsFromHsv(_lockedH, _lockedS, _lockedV, true);
                };

                swatchRow.Children.Add(dot);
            }
            root.Children.Add(swatchRow);

            // 4. Current Color Preview + Hex Input
            Grid infoRow = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _previewChip = new Border
            {
                Width = 34,
                Height = 30,
                CornerRadius = new CornerRadius(7),
                Background = _previewChipBrush,
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(140, 140, 135, 155)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(_previewChip, 0);
            infoRow.Children.Add(_previewChip);

            _hexInput = new TextBox
            {
                Height = 30,
                FontSize = 13,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(210, 198, 232)),
                Background = MediaBrushes.White
            };
            _hexInput.TextChanged += OnHexTextChanged;
            Grid.SetColumn(_hexInput, 1);
            infoRow.Children.Add(_hexInput);

            _rgbLabel = new TextBlock
            {
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(110, 96, 136)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(_rgbLabel, 2);
            infoRow.Children.Add(_rgbLabel);

            root.Children.Add(infoRow);

            // 5. OK / Cancel Buttons
            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button cancelBtn = new Button
            {
                Content = L.T("cancel_restore"),
                Width = 86,
                Height = 32,
                FontSize = 12.5,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = MediaBrushes.White,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(92, 78, 120)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(210, 198, 232)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                IsCancel = true,
                Margin = new Thickness(0, 0, 10, 0)
            };
            cancelBtn.Click += delegate
            {
                Confirmed = false;
                DialogResult = false;
                Close();
            };

            _okBtn = new Button
            {
                Content = L.T("apply"),
                Width = 104,
                Height = 32,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = _okBtnBrush,
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                IsDefault = true
            };
            _okBtn.Click += delegate
            {
                byte r, g, b;
                HsvToRgb(_lockedH, _lockedS, _lockedV, out r, out g, out b);
                SelectedR = r;
                SelectedG = g;
                SelectedB = b;
                Confirmed = true;
                DialogResult = true;
                Close();
            };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(_okBtn);
            root.Children.Add(btnRow);

            Content = root;

            Closed += delegate
            {
                CompositionTarget.Rendering -= OnPickerRendering;
                if (!Confirmed && _onLivePreview != null)
                {
                    // Roll back the live desktop theme if cancelled
                    _onLivePreview(_origR, _origG, _origB);
                }
            };
        }

        private void OnSvMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingSv = true;
            _svCanvas.CaptureMouse();
            UpdateSvFromPoint(e.GetPosition(_svCanvas), true);
            e.Handled = true;
        }

        private void OnSvMouseMove(object sender, MouseEventArgs e)
        {
            MediaPoint pt = e.GetPosition(_svCanvas);
            if (_isDraggingSv)
            {
                UpdateSvFromPoint(pt, true);
            }
            else
            {
                // Hovering over the palette live-previews the entire desktop UI!
                UpdateSvFromPoint(pt, false);
            }
        }

        private void OnSvMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDraggingSv)
            {
                _isDraggingSv = false;
                _svCanvas.ReleaseMouseCapture();
                UpdateSvFromPoint(e.GetPosition(_svCanvas), true);
            }
            e.Handled = true;
        }

        private void OnSvMouseLeave(object sender, MouseEventArgs e)
        {
            if (!_isDraggingSv)
            {
                SyncVisualsFromHsv(_lockedH, _lockedS, _lockedV, true);
            }
        }

        private void UpdateSvFromPoint(MediaPoint pt, bool commitLock)
        {
            double s = Math.Max(0.0, Math.Min(1.0, pt.X / SvWidth));
            double v = Math.Max(0.0, Math.Min(1.0, 1.0 - (pt.Y / SvHeight)));
            if (commitLock)
            {
                _lockedS = s;
                _lockedV = v;
            }
            SyncVisualsFromHsv(_lockedH, s, v, true);
        }

        private void OnHueMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingHue = true;
            _hueCanvas.CaptureMouse();
            UpdateHueFromPoint(e.GetPosition(_hueCanvas), true);
            e.Handled = true;
        }

        private void OnHueMouseMove(object sender, MouseEventArgs e)
        {
            MediaPoint pt = e.GetPosition(_hueCanvas);
            if (_isDraggingHue)
            {
                UpdateHueFromPoint(pt, true);
            }
            else
            {
                // Hovering over the rainbow hue bar also live-previews the desktop color!
                UpdateHueFromPoint(pt, false);
            }
        }

        private void OnHueMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDraggingHue)
            {
                _isDraggingHue = false;
                _hueCanvas.ReleaseMouseCapture();
                UpdateHueFromPoint(e.GetPosition(_hueCanvas), true);
            }
            e.Handled = true;
        }

        private void OnHueMouseLeave(object sender, MouseEventArgs e)
        {
            if (!_isDraggingHue)
            {
                SyncVisualsFromHsv(_lockedH, _lockedS, _lockedV, true);
            }
        }

        private void UpdateHueFromPoint(MediaPoint pt, bool commitLock)
        {
            double h = Math.Max(0.0, Math.Min(359.9, (pt.X / HueWidth) * 360.0));
            if (commitLock)
            {
                _lockedH = h;
            }
            SyncVisualsFromHsv(h, _lockedS, _lockedV, true);
        }

        private void OnHexTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updatingHexText) return;
            byte r, g, b;
            if (ThemeEngine.TryParseHexRgb(_hexInput.Text, out r, out g, out b))
            {
                RgbToHsv(r, g, b, out _lockedH, out _lockedS, out _lockedV);
                SyncVisualsFromHsv(_lockedH, _lockedS, _lockedV, true);
            }
        }

        private void SyncVisualsFromHsv(double h, double s, double v, bool notifyLive)
        {
            // Coalesce high-frequency mouse moves (125-1000Hz) to 1 smooth update per display VSync frame
            _pendingH = h;
            _pendingS = s;
            _pendingV = v;
            if (notifyLive) _pendingNotify = true;
            _frameDirty = true;
        }

        private double _lastPickerRenderTime = 0.0;

        private void OnPickerRendering(object sender, EventArgs e)
        {
            if (!_frameDirty) return;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(RenderPerformance.NowSeconds, ref _lastPickerRenderTime, out dt)) return;
            _frameDirty = false;
            bool notify = _pendingNotify;
            _pendingNotify = false;
            ApplyHsvImmediate(_pendingH, _pendingS, _pendingV, notify);
        }

        private void ApplyHsvImmediate(double h, double s, double v, bool notifyLive)
        {
            byte hr, hg, hb;
            HsvToRgb(h, 1.0, 1.0, out hr, out hg, out hb);
            _svHueBrush.Color = MediaColor.FromRgb(hr, hg, hb);

            Canvas.SetLeft(_svThumb, Math.Max(0, Math.Min(SvWidth, s * SvWidth)) - 7);
            Canvas.SetTop(_svThumb, Math.Max(0, Math.Min(SvHeight, (1.0 - v) * SvHeight)) - 7);

            double hueX = (h / 360.0) * HueWidth;
            Canvas.SetLeft(_hueThumb, Math.Max(0, Math.Min(HueWidth - 8, hueX - 4)));

            byte r, g, b;
            HsvToRgb(h, s, v, out r, out g, out b);
            _previewChipBrush.Color = MediaColor.FromRgb(r, g, b);
            _rgbLabel.Text = string.Format("RGB {0},{1},{2}", r, g, b);

            double luma = 0.299 * r + 0.587 * g + 0.114 * b;
            if (luma < 175)
            {
                _okBtnBrush.Color = MediaColor.FromRgb(r, g, b);
            }
            else
            {
                _okBtnBrush.Color = MediaColor.FromRgb((byte)(r * 0.65), (byte)(g * 0.65), (byte)(b * 0.65));
            }

            if (!_hexInput.IsKeyboardFocused)
            {
                _updatingHexText = true;
                _hexInput.Text = string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
                _updatingHexText = false;
            }

            if (notifyLive && _onLivePreview != null)
            {
                _onLivePreview(r, g, b);
            }
        }

        private static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
        {
            double c = v * s;
            double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
            double m = v - c;
            double r1 = 0, g1 = 0, b1 = 0;

            if (h < 60) { r1 = c; g1 = x; b1 = 0; }
            else if (h < 120) { r1 = x; g1 = c; b1 = 0; }
            else if (h < 180) { r1 = 0; g1 = c; b1 = x; }
            else if (h < 240) { r1 = 0; g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; g1 = 0; b1 = c; }
            else { r1 = c; g1 = 0; b1 = x; }

            r = (byte)Math.Round(Math.Max(0, Math.Min(255, (r1 + m) * 255.0)));
            g = (byte)Math.Round(Math.Max(0, Math.Min(255, (g1 + m) * 255.0)));
            b = (byte)Math.Round(Math.Max(0, Math.Min(255, (b1 + m) * 255.0)));
        }

        private static void RgbToHsv(byte rByte, byte gByte, byte bByte, out double h, out double s, out double v)
        {
            double r = rByte / 255.0;
            double g = gByte / 255.0;
            double b = bByte / 255.0;

            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            h = 0;
            if (delta > 0.00001)
            {
                if (max == r) h = 60.0 * (((g - b) / delta) % 6.0);
                else if (max == g) h = 60.0 * (((b - r) / delta) + 2.0);
                else h = 60.0 * (((r - g) / delta) + 4.0);
                if (h < 0) h += 360.0;
            }

            s = (max <= 0.00001) ? 0.0 : (delta / max);
            v = max;
        }
    }
}
