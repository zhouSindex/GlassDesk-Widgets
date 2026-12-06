using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaPoint = System.Windows.Point;
using MediaPath = System.Windows.Shapes.Path;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    internal class FestivalFrameDecorWindow : Window
    {
        public const double PadTop = 54.0;
        public const double PadLeft = 42.0;
        public const double PadRight = 42.0;
        public const double PadBottom = 26.0;

        private class AnimProp
        {
            public RotateTransform Sway;
            public TranslateTransform Bob;
            public UIElement GlowEl;
            public double Phase;
            public double Speed;
            public double SwayAmp;
            public double BobAmp;
            public double BaseGlowOp;
        }

        private Canvas _canvas;
        private IntPtr _hwnd;
        private IntPtr _hostHwnd;
        private bool _pinToDesktop = true;
        private bool _allowClose = false;

        private string _activeKey = "none";
        private double _hostW = 0;
        private double _hostH = 0;
        private double _hostCorner = 10;
        private bool _isFeathered = false;
        private int _opacityPercent = 32;

        private List<AnimProp> _animProps = new List<AnimProp>();

        // Naiwa peeking frame prop animation
        private MediaImage _naiwaPeekImg;
        private TranslateTransform _naiwaPeekShake;
        private ScaleTransform _naiwaPeekScale;
        private FrameworkElement _naiwaBoltCrown;
        private double _naiwaLaughTimer = 0.0;
        private int _naiwaPoseToggle = 0;

        public IntPtr Handle { get { return _hwnd; } }

        public FestivalFrameDecorWindow()
        {
            Title = "GlassDesk Festival Decor";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            IsHitTestVisible = false;
            Focusable = false;
            Topmost = false;

            _canvas = new Canvas
            {
                Background = MediaBrushes.Transparent,
                IsHitTestVisible = false,
                ClipToBounds = false
            };
            Content = _canvas;

            SourceInitialized += OnSourceInitialized;
            Closing += OnWindowClosing;
            NaiwaAudioPlayer.OnThunderLaughTriggered += HandleNaiwaLaugh;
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
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

            ApplyZOrder();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
            }
        }

        public void ForceClose()
        {
            NaiwaAudioPlayer.OnThunderLaughTriggered -= HandleNaiwaLaugh;
            _allowClose = true;
            Close();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(NativeMethods.MA_NOACTIVATE);
            }
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _pinToDesktop)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0)
                {
                    IntPtr targetAfter = ComputeDesktopInsertAfter();
                    if (targetAfter == _hwnd)
                    {
                        pos.flags |= NativeMethods.SWP_NOZORDER;
                    }
                    else
                    {
                        pos.hwndInsertAfter = targetAfter;
                    }
                    Marshal.StructureToPtr(pos, lParam, true);
                }
            }
            return IntPtr.Zero;
        }

        private IntPtr ComputeDesktopInsertAfter()
        {
            if (_hostHwnd != IntPtr.Zero)
            {
                IntPtr prev = NativeMethods.GetWindow(_hostHwnd, NativeMethods.GW_HWNDPREV);
                if (prev == _hwnd) return _hwnd;
                if (prev != IntPtr.Zero) return prev;
                return NativeMethods.HWND_NOTOPMOST;
            }
            IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
            if (defHost != IntPtr.Zero)
            {
                IntPtr prev = NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV);
                if (prev == _hwnd) return _hwnd;
                if (prev != IntPtr.Zero) return prev;
            }
            return NativeMethods.HWND_NOTOPMOST;
        }

        public void ApplyZOrder()
        {
            if (_hwnd == IntPtr.Zero)
            {
                Topmost = !_pinToDesktop;
                return;
            }
            if (_pinToDesktop)
            {
                Topmost = false;
                IntPtr insertAfter = ComputeDesktopInsertAfter();
                if (insertAfter != _hwnd)
                {
                    NativeMethods.SetWindowPos(
                        _hwnd, insertAfter, 0, 0, 0, 0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                }
            }
            else
            {
                Topmost = true;
                NativeMethods.SetWindowPos(
                    _hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }

        public void SyncToHost(
            double hostLeft,
            double hostTop,
            double hostW,
            double hostH,
            double hostCornerRadius,
            bool hostVisible,
            double hostOpacity,
            bool pinToDesktop,
            IntPtr hostHwnd,
            string festivalKey,
            int opacityPercent,
            bool isFeathered)
        {
            string key = string.IsNullOrEmpty(festivalKey) ? "none" : festivalKey;
            _hostHwnd = hostHwnd;
            _opacityPercent = Math.Max(0, Math.Min(100, opacityPercent));

            bool pinChanged = (_pinToDesktop != pinToDesktop);
            _pinToDesktop = pinToDesktop;

            bool shouldShow = hostVisible &&
                hostOpacity > 0.02 &&
                hostW >= 60 && hostH >= 40 &&
                !string.Equals(key, "none", StringComparison.OrdinalIgnoreCase);

            if (!shouldShow)
            {
                _activeKey = key;
                if (IsVisible) Hide();
                return;
            }

            bool needRebuild =
                !string.Equals(key, _activeKey, StringComparison.OrdinalIgnoreCase) ||
                Math.Abs(hostW - _hostW) > 3.0 ||
                Math.Abs(hostH - _hostH) > 3.0 ||
                Math.Abs(hostCornerRadius - _hostCorner) > 3.0 ||
                (_isFeathered != isFeathered) ||
                _canvas.Children.Count == 0;

            _activeKey = key;
            _hostW = hostW;
            _hostH = hostH;
            _hostCorner = hostCornerRadius;
            _isFeathered = isFeathered;

            double targetW = hostW + PadLeft + PadRight;
            double targetH = hostH + PadTop + PadBottom;
            double targetL = hostLeft - PadLeft;
            double targetT = hostTop - PadTop;

            if (Math.Abs(Width - targetW) > 0.5) Width = targetW;
            if (Math.Abs(Height - targetH) > 0.5) Height = targetH;
            if (Math.Abs(Left - targetL) > 0.5) Left = targetL;
            if (Math.Abs(Top - targetT) > 0.5) Top = targetT;

            if (needRebuild)
            {
                BuildDecorScene(key, hostW, hostH, hostCornerRadius, isFeathered);
            }

            double frac = _opacityPercent / 100.0;
            double opScale = 0.28 + 0.72 * frac;
            Opacity = Math.Max(0.0, Math.Min(1.0, opScale * hostOpacity));

            if (!IsVisible)
            {
                Show();
                ApplyZOrder();
            }
            else if (pinChanged)
            {
                ApplyZOrder();
            }
        }

        public void SyncPositionOnly(double hostLeft, double hostTop, bool hostVisible, double hostOpacity)
        {
            if (string.Equals(_activeKey, "none", StringComparison.OrdinalIgnoreCase) || !hostVisible || hostOpacity <= 0.02)
            {
                if (IsVisible) Hide();
                return;
            }
            double targetL = hostLeft - PadLeft;
            double targetT = hostTop - PadTop;
            if (Math.Abs(Left - targetL) > 0.4) Left = targetL;
            if (Math.Abs(Top - targetT) > 0.4) Top = targetT;

            double frac = _opacityPercent / 100.0;
            Opacity = Math.Max(0.0, Math.Min(1.0, (0.28 + 0.72 * frac) * hostOpacity));

            if (!IsVisible)
            {
                Show();
                ApplyZOrder();
            }
        }

        public void HideDecor()
        {
            if (IsVisible) Hide();
        }

        private void HandleNaiwaLaugh()
        {
            if (!string.Equals(_activeKey, "naiwa", StringComparison.OrdinalIgnoreCase)) return;
            if (!IsVisible) return;
            _naiwaLaughTimer = 4.0;
            _naiwaPoseToggle = (_naiwaPoseToggle + 1) % 2;
            UpdateNaiwaPeekSprite();
        }

        private void UpdateNaiwaPeekSprite()
        {
            if (_naiwaPeekImg == null) return;
            string res = (_naiwaLaughTimer > 0.0)
                ? (_naiwaPoseToggle == 0 ? "GlassDesk.naiwa_cut_laugh.png" : "GlassDesk.naiwa_cut_belly.png")
                : "GlassDesk.naiwa_cut_heart.png";
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(res);
            if (bmp != null) _naiwaPeekImg.Source = bmp;
        }

        public void Tick(double dt, double elapsed)
        {
            if (!IsVisible || string.Equals(_activeKey, "none", StringComparison.OrdinalIgnoreCase)) return;

            for (int i = 0; i < _animProps.Count; i++)
            {
                AnimProp p = _animProps[i];
                double wave = Math.Sin(elapsed * p.Speed + p.Phase);
                if (p.Sway != null)
                {
                    p.Sway.Angle = wave * p.SwayAmp;
                }
                if (p.Bob != null)
                {
                    p.Bob.Y = Math.Sin(elapsed * (p.Speed * 0.9) + p.Phase) * p.BobAmp;
                }
                if (p.GlowEl != null)
                {
                    double pulse = 0.68 + 0.32 * Math.Sin(elapsed * (p.Speed * 1.45) + p.Phase * 1.3);
                    p.GlowEl.Opacity = Math.Max(0.14, Math.Min(1.0, p.BaseGlowOp * pulse));
                }
            }

            if (_naiwaPeekImg != null && _naiwaPeekShake != null && _naiwaPeekScale != null)
            {
                if (_naiwaLaughTimer > 0.0)
                {
                    _naiwaLaughTimer = Math.Max(0.0, _naiwaLaughTimer - dt);
                    double intensity = Math.Min(1.0, _naiwaLaughTimer / 0.8);
                    _naiwaPeekShake.X = Math.Sin(elapsed * 42.0) * 3.8 * intensity;
                    _naiwaPeekShake.Y = -Math.Abs(Math.Sin(elapsed * 26.0)) * 5.5 * intensity;
                    double s = 1.0 + 0.14 * Math.Abs(Math.Sin(elapsed * 20.0)) * intensity;
                    _naiwaPeekScale.ScaleX = s;
                    _naiwaPeekScale.ScaleY = s;
                    if (_naiwaBoltCrown != null)
                    {
                        _naiwaBoltCrown.Opacity = 0.65 + 0.35 * Math.Abs(Math.Sin(elapsed * 32.0));
                    }
                    if (_naiwaLaughTimer <= 0.0)
                    {
                        _naiwaPeekShake.X = 0;
                        _naiwaPeekShake.Y = 0;
                        _naiwaPeekScale.ScaleX = 1.0;
                        _naiwaPeekScale.ScaleY = 1.0;
                        if (_naiwaBoltCrown != null) _naiwaBoltCrown.Opacity = 0.52;
                        UpdateNaiwaPeekSprite();
                    }
                }
                else
                {
                    _naiwaPeekShake.X = 0;
                    _naiwaPeekShake.Y = Math.Sin(elapsed * 2.4) * 1.8;
                    double breathe = 1.0 + 0.025 * Math.Sin(elapsed * 2.4);
                    _naiwaPeekScale.ScaleX = breathe;
                    _naiwaPeekScale.ScaleY = breathe;
                    if (_naiwaBoltCrown != null)
                    {
                        _naiwaBoltCrown.Opacity = 0.36 + 0.24 * Math.Sin(elapsed * 3.2);
                    }
                }
            }
        }

        private void ClearScene()
        {
            _canvas.Children.Clear();
            _animProps.Clear();
            _naiwaPeekImg = null;
            _naiwaPeekShake = null;
            _naiwaPeekScale = null;
            _naiwaBoltCrown = null;
        }

        private MediaImage AddSpriteProp(
            string resName,
            double centerX,
            double bottomY,
            double drawW,
            double drawH,
            double baseTiltDeg,
            double swayAmp,
            double bobAmp,
            double speed,
            double phase,
            bool pivotTop,
            bool nearestPixel)
        {
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(resName);
            if (bmp == null) return null;

            MediaImage img = new MediaImage
            {
                Source = bmp,
                Width = drawW,
                Height = drawH,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(img, nearestPixel ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);

            TransformGroup tg = new TransformGroup();
            if (Math.Abs(baseTiltDeg) > 0.01)
            {
                tg.Children.Add(new RotateTransform(baseTiltDeg, drawW * 0.5, pivotTop ? 2.0 : drawH * 0.92));
            }
            RotateTransform sway = null;
            TranslateTransform bob = null;
            if (swayAmp > 0.01)
            {
                sway = new RotateTransform(0, drawW * 0.5, pivotTop ? 2.0 : drawH * 0.92);
                tg.Children.Add(sway);
            }
            if (bobAmp > 0.01)
            {
                bob = new TranslateTransform(0, 0);
                tg.Children.Add(bob);
            }
            if (tg.Children.Count > 0) img.RenderTransform = tg;

            Canvas.SetLeft(img, centerX - drawW * 0.5);
            Canvas.SetTop(img, bottomY - drawH);
            _canvas.Children.Add(img);

            if (sway != null || bob != null)
            {
                _animProps.Add(new AnimProp
                {
                    Sway = sway,
                    Bob = bob,
                    Phase = phase,
                    Speed = speed,
                    SwayAmp = swayAmp,
                    BobAmp = bobAmp
                });
            }
            return img;
        }

        private void AddRadialGlow(double centerX, double centerY, double size, MediaColor inner, MediaColor outer, double baseOp, double speed, double phase)
        {
            Ellipse halo = new Ellipse
            {
                Width = size,
                Height = size,
                Opacity = baseOp,
                Fill = new RadialGradientBrush(inner, outer),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(halo, centerX - size * 0.5);
            Canvas.SetTop(halo, centerY - size * 0.5);
            _canvas.Children.Add(halo);
            _animProps.Add(new AnimProp { GlowEl = halo, BaseGlowOp = baseOp, Speed = speed, Phase = phase });
        }

        private void BuildDecorScene(string key, double w, double h, double cornerRadius, bool isFeathered)
        {
            ClearScene();
            _canvas.Width = w + PadLeft + PadRight;
            _canvas.Height = h + PadTop + PadBottom;

            double ox = PadLeft;
            double oy = PadTop;
            double inset = Math.Max(8.0, Math.Min(28.0, cornerRadius * 0.72));

            if (string.Equals(key, "christmas", StringComparison.OrdinalIgnoreCase))
                BuildChristmasFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "spring_festival", StringComparison.OrdinalIgnoreCase))
                BuildSpringFestivalFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "new_year", StringComparison.OrdinalIgnoreCase))
                BuildNewYearFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "valentine", StringComparison.OrdinalIgnoreCase))
                BuildValentineFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "sakura", StringComparison.OrdinalIgnoreCase))
                BuildSakuraFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "mid_autumn", StringComparison.OrdinalIgnoreCase))
                BuildMidAutumnFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "halloween", StringComparison.OrdinalIgnoreCase))
                BuildHalloweenFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "naiwa", StringComparison.OrdinalIgnoreCase))
                BuildNaiwaFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "minecraft", StringComparison.OrdinalIgnoreCase))
                BuildMinecraftFrameProps(ox, oy, w, h, inset);

            // Tall widgets (FileBox card & sidebar drawer): dress BOTH left & right vertical rims richly!
            if (h > 220.0)
            {
                BuildTallSideProps(key, ox, oy, w, h);
            }
        }

        private void BuildTallSideProps(string key, double ox, double oy, double w, double h)
        {
            double lx = ox - 12.0;
            double rx = ox + w + 12.0;
            double y1 = oy + h * 0.24;
            double y2 = oy + h * 0.52;
            double y3 = oy + h * 0.80;

            if (string.Equals(key, "christmas", StringComparison.OrdinalIgnoreCase))
            {
                // Soft vertical string of warm golden Christmas fairy lights along both sides
                AddVerticalFairyLights(ox - 2.0, oy + 42.0, oy + h - 40.0, 6, MediaColor.FromRgb(255, 224, 112), MediaColor.FromRgb(255, 92, 102));
                AddVerticalFairyLights(ox + w + 2.0, oy + 42.0, oy + h - 40.0, 6, MediaColor.FromRgb(120, 228, 255), MediaColor.FromRgb(255, 224, 112));

                AddSpriteProp("GlassDesk.fest.xmas_snowflake.png", lx - 2.0, y1, 24, 24, 0, 12.0, 3.0, 1.5, 0.4, false, false);
                AddSpriteProp("GlassDesk.fest.xmas_bell.png", lx, y2 + 12.0, 28, 28, -10, 7.0, 0, 2.2, 1.2, true, false);
                AddSpriteProp("GlassDesk.fest.xmas_gift.png", lx + 2.0, y3 + 16.0, 30, 30, -8, 2.5, 0, 1.8, 2.1, false, false);
                AddSpriteProp("GlassDesk.fest.xmas_tree.png", lx + 4.0, oy + h + 4.0, 38, 38, 0, 2.5, 0, 1.6, 0.9, false, false);

                AddSpriteProp("GlassDesk.fest.xmas_bell.png", rx, y1 + 12.0, 26, 26, 10, 7.0, 0, 2.3, 1.9, true, false);
                AddSpriteProp("GlassDesk.fest.xmas_snowflake.png", rx + 2.0, y2, 24, 24, 0, 10.0, 3.2, 1.6, 2.5, false, false);
                AddSpriteProp("GlassDesk.fest.xmas_snowman.png", rx - 2.0, y3 + 18.0, 36, 36, 4, 3.5, 1.2, 1.9, 0.7, false, false);
                AddSpriteProp("GlassDesk.fest.xmas_gift.png", rx - 4.0, oy + h + 4.0, 28, 28, 8, 0, 0, 1.0, 0, false, false);
            }
            else if (string.Equals(key, "spring_festival", StringComparison.OrdinalIgnoreCase))
            {
                // Left side: couplet + swaying firecracker + lower glowing lantern + red envelope
                AddSpriteProp("GlassDesk.fest.sf_firecracker.png", lx, y2 + 16.0, 32, 32, -8, 5.0, 0, 2.5, 0.8, true, false);
                BuildHanging3DLantern(lx - 4.0, y3 - 18.0, 1.5);
                AddSpriteProp("GlassDesk.fest.sf_envelope.png", lx + 2.0, oy + h + 2.0, 28, 28, -12, 3.0, 0, 1.9, 2.2, false, false);

                // Right side: red envelope + glowing lantern + firecracker
                AddSpriteProp("GlassDesk.fest.sf_envelope.png", rx, y2 + 10.0, 28, 28, 12, 3.5, 0, 1.8, 1.3, false, false);
                BuildHanging3DLantern(rx + 4.0, y3 - 16.0, 2.6);
                AddSpriteProp("GlassDesk.fest.sf_firecracker.png", rx - 2.0, oy + h + 4.0, 30, 30, 8, 4.5, 0, 2.4, 0.5, true, false);
            }
            else if (string.Equals(key, "new_year", StringComparison.OrdinalIgnoreCase))
            {
                AddVerticalFairyLights(ox - 2.0, oy + 48.0, oy + h - 44.0, 5, MediaColor.FromRgb(255, 220, 96), MediaColor.FromRgb(255, 134, 186));
                AddVerticalFairyLights(ox + w + 2.0, oy + 48.0, oy + h - 44.0, 5, MediaColor.FromRgb(120, 212, 255), MediaColor.FromRgb(255, 220, 96));

                AddSpriteProp("GlassDesk.fest.ny_balloon.png", lx - 2.0, y1 + 14.0, 34, 34, -10, 4.5, 3.2, 1.8, 0.5, false, false);
                AddSpriteProp("GlassDesk.fest.ny_sparkles.png", lx, y2 + 10.0, 28, 28, 0, 5.0, 2.4, 2.3, 1.6, false, false);
                AddSpriteProp("GlassDesk.fest.ny_popper.png", lx + 2.0, y3 + 16.0, 34, 34, -14, 4.0, 0, 2.0, 2.4, false, false);

                AddSpriteProp("GlassDesk.fest.ny_sparkles.png", rx, y1 + 12.0, 26, 26, 0, 5.0, 2.6, 2.2, 1.2, false, false);
                AddSpriteProp("GlassDesk.fest.ny_balloon.png", rx + 2.0, y2 + 16.0, 34, 34, 10, 4.5, 3.4, 1.9, 2.0, false, false);
                AddSpriteProp("GlassDesk.fest.ny_popper.png", rx - 2.0, y3 + 16.0, 32, 32, 14, 4.0, 0, 2.1, 0.9, false, false);
            }
            else if (string.Equals(key, "valentine", StringComparison.OrdinalIgnoreCase))
            {
                AddVerticalVine(ox - 3.0, oy + 36.0, oy + h - 36.0, MediaColor.FromArgb(195, 64, 156, 88));
                AddVerticalVine(ox + w + 3.0, oy + 36.0, oy + h - 36.0, MediaColor.FromArgb(195, 64, 156, 88));

                AddSpriteProp("GlassDesk.fest.val_rose.png", lx, y1 + 12.0, 28, 28, -16, 4.0, 0, 1.8, 0.4, false, false);
                AddSpriteProp("GlassDesk.fest.val_heart.png", lx - 2.0, y2 + 14.0, 32, 32, -8, 4.5, 3.2, 2.0, 1.4, false, false);
                AddSpriteProp("GlassDesk.fest.val_bouquet.png", lx + 2.0, y3 + 18.0, 36, 36, -6, 3.0, 0, 1.7, 2.2, false, false);

                AddSpriteProp("GlassDesk.fest.val_heart.png", rx + 2.0, y1 + 14.0, 30, 30, 8, 4.5, 3.0, 2.1, 0.9, false, false);
                AddSpriteProp("GlassDesk.fest.val_rose.png", rx, y2 + 12.0, 28, 28, 16, 4.0, 0, 1.9, 1.8, false, false);
                AddSpriteProp("GlassDesk.fest.val_heart.png", rx - 2.0, y3 + 16.0, 32, 32, 10, 4.5, 2.8, 2.2, 2.7, false, false);
            }
            else if (string.Equals(key, "sakura", StringComparison.OrdinalIgnoreCase))
            {
                AddVerticalVine(ox - 3.0, oy + 40.0, oy + h - 42.0, MediaColor.FromArgb(205, 126, 82, 68));
                AddVerticalVine(ox + w + 3.0, oy + 40.0, oy + h - 42.0, MediaColor.FromArgb(205, 126, 82, 68));

                AddSpriteProp("GlassDesk.fest.sakura_flower.png", lx, y1 + 10.0, 28, 28, -12, 5.5, 0, 1.7, 0.3, false, false);
                AddSpriteProp("GlassDesk.fest.sakura_chime.png", lx - 2.0, y2 + 26.0, 38, 38, 0, 7.5, 0, 2.0, 1.1, true, false);
                AddSpriteProp("GlassDesk.fest.sakura_flower.png", lx + 2.0, y3 + 12.0, 30, 30, 10, 5.0, 0, 1.8, 2.1, false, false);
                AddSpriteProp("GlassDesk.fest.sakura_flower.png", lx + 4.0, oy + h + 2.0, 24, 24, -8, 4.5, 0, 1.9, 2.8, false, false);

                AddSpriteProp("GlassDesk.fest.sakura_flower.png", rx, y1 + 14.0, 26, 26, 12, 5.0, 0, 1.8, 0.8, false, false);
                AddSpriteProp("GlassDesk.fest.sakura_flower.png", rx + 2.0, y2 + 12.0, 30, 30, -10, 5.5, 0, 1.6, 1.9, false, false);
                AddSpriteProp("GlassDesk.fest.sakura_chime.png", rx + 2.0, y3 + 24.0, 36, 36, 0, 7.0, 0, 2.1, 2.5, true, false);
            }
            else if (string.Equals(key, "mid_autumn", StringComparison.OrdinalIgnoreCase))
            {
                AddVerticalFairyLights(ox - 2.0, oy + 46.0, oy + h - 44.0, 5, MediaColor.FromRgb(255, 224, 118), MediaColor.FromRgb(255, 186, 66));
                AddVerticalFairyLights(ox + w + 2.0, oy + 46.0, oy + h - 44.0, 5, MediaColor.FromRgb(255, 224, 118), MediaColor.FromRgb(255, 186, 66));

                AddSpriteProp("GlassDesk.fest.ma_mooncake.png", lx, y1 + 12.0, 28, 28, -8, 2.5, 0, 1.7, 0.5, false, false);
                AddRadialGlow(lx, y2, 38, MediaColor.FromArgb(145, 255, 224, 118), MediaColor.FromArgb(0, 255, 180, 40), 0.85, 1.8, 1.2);
                AddSpriteProp("GlassDesk.fest.ma_rabbit.png", lx + 2.0, y2 + 18.0, 36, 36, -4, 3.0, 1.8, 2.0, 1.2, false, false);
                AddSpriteProp("GlassDesk.fest.ma_moon.png", lx + 2.0, y3 + 16.0, 32, 32, 0, 0, 2.0, 1.4, 2.3, false, false);

                AddSpriteProp("GlassDesk.fest.ma_rabbit.png", rx - 2.0, y1 + 16.0, 34, 34, 4, 3.0, 1.8, 2.1, 0.9, false, false);
                AddSpriteProp("GlassDesk.fest.ma_mooncake.png", rx, y2 + 14.0, 28, 28, 8, 2.5, 0, 1.8, 1.8, false, false);
                AddSpriteProp("GlassDesk.fest.ma_mooncake.png", rx - 2.0, y3 + 14.0, 24, 24, -6, 0, 0, 1.0, 0, false, false);
            }
            else if (string.Equals(key, "halloween", StringComparison.OrdinalIgnoreCase))
            {
                AddSpriteProp("GlassDesk.fest.hw_bat.png", lx - 2.0, y1 + 14.0, 34, 34, -12, 8.0, 3.6, 2.8, 0.4, false, false);
                AddRadialGlow(lx, y2 + 2.0, 44, MediaColor.FromArgb(155, 255, 132, 22), MediaColor.FromArgb(0, 255, 86, 0), 0.88, 3.2, 1.1);
                AddSpriteProp("GlassDesk.fest.hw_pumpkin.png", lx + 2.0, y2 + 20.0, 36, 36, -6, 3.0, 0, 2.0, 1.1, false, false);
                AddSpriteProp("GlassDesk.fest.hw_ghost.png", lx - 2.0, y3 + 18.0, 36, 36, -8, 4.5, 4.5, 2.3, 2.2, false, false);

                AddSpriteProp("GlassDesk.fest.hw_ghost.png", rx + 2.0, y1 + 18.0, 34, 34, 8, 4.5, 4.2, 2.1, 1.0, false, false);
                AddSpriteProp("GlassDesk.fest.hw_bat.png", rx, y2 + 14.0, 34, 34, 12, 8.0, 3.8, 2.9, 1.9, false, false);
                AddSpriteProp("GlassDesk.fest.hw_pumpkin.png", rx - 2.0, y3 + 18.0, 34, 34, 6, 3.0, 0, 2.1, 2.6, false, false);
            }
            else if (string.Equals(key, "naiwa", StringComparison.OrdinalIgnoreCase))
            {
                // Side-peeking authentic cutout Naiwas clinging to the left & right vertical rims!
                AddSpriteProp("GlassDesk.naiwa_cut_idle.png", lx + 2.0, y1 + 22.0, 42, 42, -16, 4.0, 2.2, 2.2, 0.5, false, false);
                AddSpriteProp("GlassDesk.naiwa_cut_belly.png", lx + 2.0, y3 + 20.0, 44, 44, -12, 5.0, 2.4, 2.5, 1.7, false, false);

                AddSpriteProp("GlassDesk.naiwa_cut_heart.png", rx - 2.0, y2 + 22.0, 42, 42, 14, 4.0, 2.2, 2.1, 1.1, false, false);
                AddSpriteProp("GlassDesk.naiwa_cut_laugh.png", rx - 2.0, y3 + 22.0, 40, 40, 12, 5.5, 2.8, 2.8, 2.3, false, false);
            }
            else if (string.Equals(key, "minecraft", StringComparison.OrdinalIgnoreCase))
            {
                // Left vertical side: mounted pixel torch + grass block shelf + diamond + hovering bee + peeking creeper!
                AddRadialGlow(lx + 4.0, y1 - 4.0, 36, MediaColor.FromArgb(175, 255, 192, 54), MediaColor.FromArgb(0, 255, 110, 10), 0.9, 4.6, 0.6);
                AddSpriteProp("GlassDesk.fest.mc_torch.png", lx + 4.0, y1 + 14.0, 28, 28, -14, 0, 0, 1.0, 0, false, true);
                AddSpriteProp("GlassDesk.fest.mc_grass.png", lx + 2.0, y2 + 12.0, 28, 28, 0, 0, 0, 1.0, 0, false, false);
                AddSpriteProp("GlassDesk.fest.mc_poppy.png", lx + 2.0, y2 - 12.0, 22, 22, 0, 3.0, 0, 2.0, 1.3, false, true);
                AddSpriteProp("GlassDesk.fest.mc_bee.png", lx - 4.0, y3 + 4.0, 34, 34, 6, 4.5, 5.0, 2.7, 1.9, false, false);
                AddSpriteProp("GlassDesk.fest.mc_diamond.png", lx + 4.0, oy + h - 8.0, 24, 24, -10, 0, 2.4, 2.3, 0.8, false, true);

                // Right vertical side: diamond + grass block + torch + standing 3D Creeper!
                AddSpriteProp("GlassDesk.fest.mc_bee.png", rx + 4.0, y1 + 12.0, 32, 32, -8, 4.5, 4.8, 2.6, 0.9, false, false);
                AddRadialGlow(rx - 4.0, y2 - 4.0, 36, MediaColor.FromArgb(175, 255, 192, 54), MediaColor.FromArgb(0, 255, 110, 10), 0.9, 4.4, 1.8);
                AddSpriteProp("GlassDesk.fest.mc_torch.png", rx - 4.0, y2 + 14.0, 28, 28, 14, 0, 0, 1.0, 0, false, true);
                AddSpriteProp("GlassDesk.fest.mc_grass.png", rx - 2.0, y3 + 14.0, 28, 28, 0, 0, 0, 1.0, 0, false, false);
                AddSpriteProp("GlassDesk.fest.mc_creeper.png", rx - 2.0, oy + h + 4.0, 26, 52, 0, 2.2, 1.0, 1.9, 2.1, false, false);
            }
        }

        private void AddVerticalFairyLights(double x, double yStart, double yEnd, int count, MediaColor c1, MediaColor c2)
        {
            if (count < 2 || yEnd <= yStart + 20) return;
            Line wire = new Line
            {
                X1 = x, Y1 = yStart, X2 = x, Y2 = yEnd,
                Stroke = new SolidColorBrush(MediaColor.FromArgb(115, 255, 242, 198)),
                StrokeThickness = 1.0
            };
            _canvas.Children.Add(wire);

            double step = (yEnd - yStart) / (count - 1);
            for (int i = 0; i < count; i++)
            {
                double py = yStart + i * step;
                MediaColor col = (i % 2 == 0) ? c1 : c2;
                AddRadialGlow(x, py, 18, MediaColor.FromArgb(185, col.R, col.G, col.B), MediaColor.FromArgb(0, col.R, col.G, col.B), 0.88, 2.8 + (i % 3) * 0.5, i * 0.9);
                Ellipse bulb = new Ellipse { Width = 5.5, Height = 5.5, Fill = new SolidColorBrush(col) };
                Canvas.SetLeft(bulb, x - 2.75); Canvas.SetTop(bulb, py - 2.75);
                _canvas.Children.Add(bulb);
            }
        }

        private void AddVerticalVine(double x, double yStart, double yEnd, MediaColor col)
        {
            if (yEnd <= yStart + 40) return;
            double mid1 = yStart + (yEnd - yStart) * 0.33;
            double mid2 = yStart + (yEnd - yStart) * 0.66;
            MediaPath vine = new MediaPath
            {
                Data = Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "M {0:F1},{1:F1} Q {2:F1},{3:F1} {0:F1},{4:F1} Q {5:F1},{6:F1} {0:F1},{7:F1}",
                    x, yStart, x - 7.0, (yStart + mid1) * 0.5, mid1, x + 7.0, (mid1 + mid2) * 0.5, yEnd)),
                Stroke = new SolidColorBrush(col),
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _canvas.Children.Add(vine);
        }

        // =========================================================================
        // 1. CHRISTMAS — Fluffy Snowdrifts + Icicles + Fluent 3D Snowman / Tree / Gift / Bell / Snowflake
        // =========================================================================
        private void BuildChristmasFrameProps(double ox, double oy, double w, double h, double inset)
        {
            bool isTall = h > 220;

            // A. Fluffy snowdrift blanket draped along top border
            double snowStart = ox + inset;
            double snowEnd = ox + w - inset;
            double span = Math.Max(40, snowEnd - snowStart);
            int puffs = Math.Max(6, Math.Min(22, (int)(span / 32.0)));
            double step = span / puffs;

            for (int i = 0; i <= puffs; i++)
            {
                double cx = snowStart + i * step;
                double pw = step * (1.28 + ((i % 3) * 0.14));
                double ph = 10.5 + ((i % 2) * 3.5);
                Ellipse shadowPuff = new Ellipse
                {
                    Width = pw, Height = ph,
                    Fill = new SolidColorBrush(MediaColor.FromArgb(140, 165, 212, 245))
                };
                Canvas.SetLeft(shadowPuff, cx - pw * 0.5);
                Canvas.SetTop(shadowPuff, oy - ph * 0.36 + 2.2);
                _canvas.Children.Add(shadowPuff);
            }
            for (int i = 0; i <= puffs; i++)
            {
                double cx = snowStart + i * step;
                double pw = step * (1.26 + ((i % 3) * 0.12));
                double ph = 11.0 + ((i % 2) * 4.2);
                Ellipse puff = new Ellipse
                {
                    Width = pw, Height = ph,
                    Fill = new LinearGradientBrush(MediaColor.FromArgb(248, 255, 255, 255), MediaColor.FromArgb(232, 226, 243, 255), 90)
                };
                Canvas.SetLeft(puff, cx - pw * 0.5);
                Canvas.SetTop(puff, oy - ph * 0.56);
                _canvas.Children.Add(puff);
            }

            // B. Glistening icicles hanging beneath snow rim
            int icicleCount = Math.Max(4, Math.Min(12, (int)(span / 62.0)));
            for (int i = 0; i < icicleCount; i++)
            {
                double ix = snowStart + (i + 0.5) * (span / icicleCount);
                double len = 9.0 + ((i * 7) % 11);
                double bw = 4.6 + (i % 2) * 1.4;
                Polygon icicle = new Polygon
                {
                    Points = new PointCollection { new MediaPoint(0, 0), new MediaPoint(bw, 0), new MediaPoint(bw * 0.48, len) },
                    Fill = new LinearGradientBrush(MediaColor.FromArgb(210, 232, 250, 255), MediaColor.FromArgb(135, 165, 224, 255), 90)
                };
                Canvas.SetLeft(icicle, ix - bw * 0.5);
                Canvas.SetTop(icicle, oy + 2.5);
                _canvas.Children.Add(icicle);
            }

            // C. Fluent 3D Snowman perched on the snow rim
            double snowmanX = isTall ? (ox + w * 0.25) : (ox + Math.Min(150.0, w * 0.22));
            AddSpriteProp("GlassDesk.fest.xmas_snowman.png", snowmanX, oy + 4.0, 48, 48, 0, 4.0, 1.0, 2.0, 0.3, false, false);

            // D. Fluent 3D Christmas Tree with golden topper halo
            double treeX = isTall ? (ox + w * 0.76) : (ox + w - Math.Min(138.0, w * 0.20));
            AddRadialGlow(treeX, oy - 38.0, 34, MediaColor.FromArgb(180, 255, 228, 110), MediaColor.FromArgb(0, 255, 196, 40), 0.9, 2.2, 1.1);
            AddSpriteProp("GlassDesk.fest.xmas_tree.png", treeX, oy + 3.0, 52, 52, 0, 2.6, 0, 1.8, 1.4, false, false);

            // E. Fluent 3D Wrapped Gift beside tree + Golden Bell at upper-left corner
            AddSpriteProp("GlassDesk.fest.xmas_gift.png", treeX - 34.0, oy + 3.0, 26, 26, -6, 0, 0, 1.0, 0, false, false);
            AddSpriteProp("GlassDesk.fest.xmas_bell.png", ox + inset * 0.5, oy + 12.0, 26, 26, -12, 7.0, 0, 2.4, 0.8, true, false);
            AddSpriteProp("GlassDesk.fest.xmas_snowflake.png", ox + w + 12.0, oy + 28.0, 22, 22, 0, 12.0, 3.0, 1.5, 2.1, false, false);
        }

        // =========================================================================
        // 2. SPRING FESTIVAL — Fluent 3D Hanging Palace Lanterns + Dragon + Firecracker + Red Envelope + Couplets
        // =========================================================================
        private void BuildSpringFestivalFrameProps(double ox, double oy, double w, double h, double inset)
        {
            bool isTall = h > 220;

            // Left & right hanging 3D Red Paper Lanterns outside upper corners
            BuildHanging3DLantern(ox - 16.0, oy + 2.0, 0.2);
            BuildHanging3DLantern(ox + w + 16.0, oy + 2.0, 2.0);

            // Top-center glowing 3D Dragon & Red Envelopes
            AddRadialGlow(ox + w * 0.5, oy - 18.0, 56, MediaColor.FromArgb(145, 255, 206, 82), MediaColor.FromArgb(0, 255, 96, 30), 0.85, 2.0, 0.4);
            AddSpriteProp("GlassDesk.fest.sf_dragon.png", ox + w * 0.5, oy + 4.0, 44, 44, 0, 3.0, 1.4, 1.9, 0.6, false, false);
            AddSpriteProp("GlassDesk.fest.sf_envelope.png", ox + inset + 26.0, oy + 2.0, 28, 28, -12, 3.0, 0, 1.8, 1.1, false, false);
            AddSpriteProp("GlassDesk.fest.sf_firecracker.png", ox + w - inset - 24.0, oy + 3.0, 32, 32, 10, 4.5, 0, 2.6, 1.7, true, false);

            if (isTall)
            {
                BuildMiniCoupletStrip(ox - 20.0, oy + 96.0, "迎\n春\n纳\n福");
                BuildMiniCoupletStrip(ox + w + 4.0, oy + 144.0, "吉\n祥\n如\n意");
            }
        }

        private void BuildHanging3DLantern(double anchorX, double anchorY, double phase)
        {
            AddRadialGlow(anchorX, anchorY + 28.0, 48, MediaColor.FromArgb(165, 255, 138, 42), MediaColor.FromArgb(0, 255, 76, 18), 0.85, 1.9, phase);

            Canvas g = new Canvas { Width = 40, Height = 66, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 20, 2);
            g.RenderTransform = sway;

            Line cord = new Line { X1 = 20, Y1 = 0, X2 = 20, Y2 = 10, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 212, 88)), StrokeThickness = 1.6 };
            g.Children.Add(cord);

            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.fest.sf_lantern.png");
            if (bmp != null)
            {
                MediaImage img = new MediaImage { Source = bmp, Width = 36, Height = 36, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Canvas.SetLeft(img, 2); Canvas.SetTop(img, 8);
                g.Children.Add(img);
            }

            // Golden hanging tassels below 3D lantern
            for (int t = -1; t <= 1; t++)
            {
                Line tas = new Line
                {
                    X1 = 20 + t * 2.4, Y1 = 42,
                    X2 = 20 + t * 3.4, Y2 = 59 - Math.Abs(t) * 2.5,
                    Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 198, 66)),
                    StrokeThickness = 1.4
                };
                g.Children.Add(tas);
            }

            Canvas.SetLeft(g, anchorX - 20);
            Canvas.SetTop(g, anchorY);
            _canvas.Children.Add(g);
            _animProps.Add(new AnimProp { Sway = sway, Phase = phase, Speed = 1.7, SwayAmp = 5.5 });
        }

        private void BuildMiniCoupletStrip(double x, double y, string verticalText)
        {
            Border strip = new Border
            {
                Width = 17,
                Padding = new Thickness(0, 4, 0, 4),
                CornerRadius = new CornerRadius(2.5),
                Background = new LinearGradientBrush(MediaColor.FromRgb(210, 22, 32), MediaColor.FromRgb(158, 12, 20), 90),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(255, 212, 92)),
                BorderThickness = new Thickness(1.0)
            };
            strip.Child = new TextBlock
            {
                Text = verticalText,
                FontSize = 9.5,
                LineHeight = 12,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 228, 128)),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Canvas.SetLeft(strip, x); Canvas.SetTop(strip, y);
            _canvas.Children.Add(strip);
        }

        // =========================================================================
        // 3. NEW YEAR — Fluent 3D Party Popper + Balloons + Sparkles + Streamers
        // =========================================================================
        private void BuildNewYearFrameProps(double ox, double oy, double w, double h, double inset)
        {
            AddRadialGlow(ox + w * 0.5, oy - 18.0, 52, MediaColor.FromArgb(165, 255, 226, 120), MediaColor.FromArgb(0, 255, 195, 60), 0.88, 2.4, 0.5);
            AddSpriteProp("GlassDesk.fest.ny_sparkles.png", ox + w * 0.5, oy + 2.0, 40, 40, 0, 4.0, 2.0, 2.2, 0.4, false, false);
            AddSpriteProp("GlassDesk.fest.ny_popper.png", ox + inset + 24.0, oy + 4.0, 38, 38, -8, 4.5, 0, 2.0, 1.0, false, false);
            AddSpriteProp("GlassDesk.fest.ny_balloon.png", ox + w - inset - 20.0, oy + 4.0, 42, 42, 8, 5.0, 3.2, 1.8, 2.1, false, false);
            AddSpriteProp("GlassDesk.fest.ny_balloon.png", ox + w - inset - 44.0, oy + 10.0, 30, 30, -10, 4.0, 2.5, 2.1, 0.8, false, false);

            MediaPath ribbonL = new MediaPath
            {
                Data = Geometry.Parse("M 18,4 C 6,10 14,22 4,30 C 12,38 2,48 8,56"),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 212, 92)),
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            Canvas.SetLeft(ribbonL, ox - 18); Canvas.SetTop(ribbonL, oy + 6);
            _canvas.Children.Add(ribbonL);

            MediaPath ribbonR = new MediaPath
            {
                Data = Geometry.Parse("M 4,4 C 16,10 8,22 18,30 C 10,38 20,48 14,56"),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 142, 188)),
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            Canvas.SetLeft(ribbonR, ox + w - 2); Canvas.SetTop(ribbonR, oy + 6);
            _canvas.Children.Add(ribbonR);
        }

        // =========================================================================
        // 4. VALENTINE — Fluent 3D Sparkling Hearts + Bouquet + Rose Garland
        // =========================================================================
        private void BuildValentineFrameProps(double ox, double oy, double w, double h, double inset)
        {
            double startX = ox + inset;
            double endX = ox + w - inset;
            double span = Math.Max(60, endX - startX);
            MediaPath vine = new MediaPath
            {
                Data = Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "M {0:F1},{1:F1} Q {2:F1},{3:F1} {4:F1},{1:F1} Q {5:F1},{3:F1} {6:F1},{1:F1}",
                    startX, oy, startX + span * 0.25, oy + 7.5, startX + span * 0.5, startX + span * 0.75, endX)),
                Stroke = new SolidColorBrush(MediaColor.FromArgb(200, 62, 152, 86)),
                StrokeThickness = 2.0
            };
            _canvas.Children.Add(vine);

            AddSpriteProp("GlassDesk.fest.val_heart.png", ox + inset + 22.0, oy + 2.0, 38, 38, -8, 4.5, 3.0, 2.0, 0.3, false, false);
            AddSpriteProp("GlassDesk.fest.val_bouquet.png", ox + w - inset - 26.0, oy + 4.0, 44, 44, 6, 3.0, 0, 1.7, 1.5, false, false);
            AddSpriteProp("GlassDesk.fest.val_rose.png", ox + w * 0.5, oy + 6.0, 30, 30, 14, 3.5, 0, 1.9, 2.4, false, false);
            AddSpriteProp("GlassDesk.fest.val_heart.png", ox - 12.0, oy + 36.0, 24, 24, -12, 4.0, 2.6, 2.3, 1.2, false, false);
        }

        // =========================================================================
        // 5. SAKURA — Arching Cherry Bough + Fluent 3D Cherry Blossoms + Hanging 3D Furin Wind Chime
        // =========================================================================
        private void BuildSakuraFrameProps(double ox, double oy, double w, double h, double inset)
        {
            double boughLen = Math.Min(w * 0.56, 260.0);
            MediaPath branch = new MediaPath
            {
                Data = Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "M {0:F1},{1:F1} C {2:F1},{3:F1} {4:F1},{5:F1} {6:F1},{7:F1}",
                    ox - 24, oy + 14,
                    ox + boughLen * 0.22, oy - 16,
                    ox + boughLen * 0.62, oy - 14,
                    ox + boughLen, oy + 4)),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(116, 74, 62)),
                StrokeThickness = 4.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _canvas.Children.Add(branch);

            MediaPath twig = new MediaPath
            {
                Data = Geometry.Parse(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "M {0:F1},{1:F1} Q {2:F1},{3:F1} {4:F1},{5:F1}",
                    ox + boughLen * 0.34, oy - 8,
                    ox + boughLen * 0.45, oy - 26,
                    ox + boughLen * 0.58, oy - 24)),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(126, 82, 68)),
                StrokeThickness = 2.4,
                StrokeEndLineCap = PenLineCap.Round
            };
            _canvas.Children.Add(twig);

            AddSpriteProp("GlassDesk.fest.sakura_flower.png", ox - 14.0, oy + 18.0, 26, 26, -15, 5.0, 0, 1.8, 0.2, false, false);
            AddSpriteProp("GlassDesk.fest.sakura_flower.png", ox + 10.0, oy + 6.0, 32, 32, 8, 4.5, 0, 1.6, 0.9, false, false);
            AddSpriteProp("GlassDesk.fest.sakura_flower.png", ox + boughLen * 0.34, oy - 2.0, 30, 30, -10, 5.0, 0, 1.7, 1.6, false, false);
            AddSpriteProp("GlassDesk.fest.sakura_flower.png", ox + boughLen * 0.58, oy - 10.0, 24, 24, 14, 5.5, 0, 2.0, 2.3, false, false);
            AddSpriteProp("GlassDesk.fest.sakura_flower.png", ox + boughLen * 0.86, oy + 10.0, 26, 26, -6, 4.5, 0, 1.9, 3.0, false, false);

            // Swaying 3D Japanese Wind Chime dangling off upper-right outer corner
            AddSpriteProp("GlassDesk.fest.sakura_chime.png", ox + w + 12.0, oy + 48.0, 42, 42, 0, 7.5, 0, 2.0, 1.1, true, false);
        }

        // =========================================================================
        // 6. MID-AUTUMN — Glowing Fluent 3D Full Moon + Perched Jade Rabbit + Mooncake
        // =========================================================================
        private void BuildMidAutumnFrameProps(double ox, double oy, double w, double h, double inset)
        {
            double moonCx = ox + w - inset - 28.0;
            AddRadialGlow(moonCx, oy - 18.0, 72, MediaColor.FromArgb(180, 255, 228, 128), MediaColor.FromArgb(0, 255, 192, 66), 0.9, 1.5, 0.4);
            AddSpriteProp("GlassDesk.fest.ma_moon.png", moonCx, oy + 6.0, 46, 46, 0, 0, 1.6, 1.3, 0.4, false, false);

            double rabX = ox + Math.Min(w * 0.32, 155.0);
            AddSpriteProp("GlassDesk.fest.ma_rabbit.png", rabX, oy + 4.0, 42, 42, 0, 2.5, 1.6, 2.1, 1.2, false, false);
            AddSpriteProp("GlassDesk.fest.ma_mooncake.png", rabX + 40.0, oy + 4.0, 26, 26, 0, 0, 0, 1.0, 0, false, false);
        }

        // =========================================================================
        // 7. HALLOWEEN — Fluent 3D Jack-o'-Lantern + Ghost + Bat + Dangling Spider
        // =========================================================================
        private void BuildHalloweenFrameProps(double ox, double oy, double w, double h, double inset)
        {
            double pumpX = ox + inset + 28.0;
            AddRadialGlow(pumpX, oy - 16.0, 54, MediaColor.FromArgb(170, 255, 138, 22), MediaColor.FromArgb(0, 255, 92, 0), 0.9, 3.4, 0.2);
            AddSpriteProp("GlassDesk.fest.hw_pumpkin.png", pumpX, oy + 4.0, 44, 44, -4, 3.0, 0, 2.0, 0.3, false, false);

            AddSpriteProp("GlassDesk.fest.hw_bat.png", ox + w - inset - 30.0, oy - 4.0, 40, 40, 10, 8.0, 3.8, 3.0, 1.1, false, false);
            AddSpriteProp("GlassDesk.fest.hw_ghost.png", ox - 14.0, oy + Math.Min(72.0, h * 0.52), 38, 38, -6, 4.0, 4.5, 2.2, 0.8, false, false);

            // Silk thread + 3D spider dangling outside upper-right corner
            Line silk = new Line { X1 = ox + w + 14.0, Y1 = oy + 2.0, X2 = ox + w + 14.0, Y2 = oy + 36.0, Stroke = new SolidColorBrush(MediaColor.FromArgb(160, 235, 228, 255)), StrokeThickness = 1.0 };
            _canvas.Children.Add(silk);
            AddSpriteProp("GlassDesk.fest.hw_spider.png", ox + w + 14.0, oy + 52.0, 26, 26, 0, 8.0, 0, 1.9, 2.0, true, false);
        }

        // =========================================================================
        // 8. NAIWA — Authentic Peeking Naiwa gripping TOP border with frog paws + Thunder Crown
        // =========================================================================
        private void BuildNaiwaFrameProps(double ox, double oy, double w, double h, double inset)
        {
            double peekCx = ox + Math.Min(w * 0.28, 165.0);
            if (w < 420) peekCx = ox + w * 0.50;

            Canvas holder = new Canvas { Width = 68, Height = 54 };
            _naiwaPeekScale = new ScaleTransform(1.0, 1.0, 34, 46);
            _naiwaPeekShake = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_naiwaPeekScale);
            tg.Children.Add(_naiwaPeekShake);
            holder.RenderTransform = tg;

            Canvas bolts = new Canvas { Width = 68, Height = 54, Opacity = 0.52 };
            Ellipse thunderHalo = new Ellipse
            {
                Width = 64, Height = 44,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(165, 255, 232, 82), MediaColor.FromArgb(0, 62, 224, 255))
            };
            Canvas.SetLeft(thunderHalo, 2); Canvas.SetTop(thunderHalo, 2);
            bolts.Children.Add(thunderHalo);

            MediaPath boltL = new MediaPath
            {
                Data = Geometry.Parse("M 10,8 L 4,18 L 9,18 L 5,28"),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 232, 72)),
                StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round
            };
            MediaPath boltR = new MediaPath
            {
                Data = Geometry.Parse("M 58,8 L 64,18 L 59,18 L 63,28"),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(82, 236, 255)),
                StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round
            };
            bolts.Children.Add(boltL); bolts.Children.Add(boltR);
            _naiwaBoltCrown = bolts;
            holder.Children.Add(bolts);

            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.naiwa_cut_heart.png")
                ?? NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.naiwa_cut_idle.png");
            _naiwaPeekImg = new MediaImage { Source = bmp, Width = 48, Height = 48, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_naiwaPeekImg, BitmapScalingMode.HighQuality);
            Canvas.SetLeft(_naiwaPeekImg, 10); Canvas.SetTop(_naiwaPeekImg, 4);
            holder.Children.Add(_naiwaPeekImg);

            SolidColorBrush pawFill = new SolidColorBrush(MediaColor.FromRgb(248, 224, 136));
            SolidColorBrush pawStroke = new SolidColorBrush(MediaColor.FromRgb(126, 98, 42));
            Ellipse pawL = new Ellipse { Width = 12, Height = 7.5, Fill = pawFill, Stroke = pawStroke, StrokeThickness = 1.0 };
            Ellipse pawR = new Ellipse { Width = 12, Height = 7.5, Fill = pawFill, Stroke = pawStroke, StrokeThickness = 1.0 };
            Canvas.SetLeft(pawL, 12); Canvas.SetTop(pawL, 42);
            Canvas.SetLeft(pawR, 44); Canvas.SetTop(pawR, 42);
            holder.Children.Add(pawL); holder.Children.Add(pawR);

            Canvas.SetLeft(holder, peekCx - 34);
            Canvas.SetTop(holder, oy - 44);
            _canvas.Children.Add(holder);

            TextBlock zap = new TextBlock { Text = "⚡", FontSize = 18, Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 228, 72)) };
            TranslateTransform zBob = new TranslateTransform(0, 0);
            zap.RenderTransform = zBob;
            Canvas.SetLeft(zap, ox + w - inset - 16); Canvas.SetTop(zap, oy - 24);
            _canvas.Children.Add(zap);
            _animProps.Add(new AnimProp { Bob = zBob, GlowEl = zap, Phase = 0.5, Speed = 3.2, BobAmp = 3.0, BaseGlowOp = 0.92 });
        }

        // =========================================================================
        // 9. MINECRAFT — Authentic Official 3D Isometric Renders (Creeper / Oak Tree / Grass Block / Bee / Torch / Diamond / Poppy)
        // =========================================================================
        private void BuildMinecraftFrameProps(double ox, double oy, double w, double h, double inset)
        {
            // A. Authentic 3D Isometric Minecraft Creeper standing right ON TOP of the left border!
            double creeperX = ox + inset + 32.0;
            AddSpriteProp("GlassDesk.fest.mc_creeper.png", creeperX, oy + 5.0, 28, 56, 0, 2.2, 1.0, 1.8, 0.4, false, false);

            // B. Authentic 3D Isometric Minecraft Grass Block + Poppy right beside Creeper
            AddSpriteProp("GlassDesk.fest.mc_grass.png", creeperX - 24.0, oy + 6.0, 26, 26, 0, 0, 0, 1.0, 0, false, false);
            AddSpriteProp("GlassDesk.fest.mc_poppy.png", creeperX + 26.0, oy + 2.0, 22, 22, 0, 3.0, 0, 2.0, 1.1, false, true);

            // C. Upright Glowing Minecraft Torch in the middle
            double torchX = ox + w * 0.50;
            AddRadialGlow(torchX, oy - 20.0, 38, MediaColor.FromArgb(185, 255, 192, 54), MediaColor.FromArgb(0, 255, 110, 10), 0.9, 4.8, 1.3);
            AddSpriteProp("GlassDesk.fest.mc_torch.png", torchX, oy + 3.0, 28, 28, 0, 0, 0, 1.0, 0, false, true);

            // D. Authentic 3D Isometric Minecraft Oak Tree planted right ON TOP of the right border!
            double oakX = ox + w - inset - 36.0;
            AddSpriteProp("GlassDesk.fest.mc_oak.png", oakX, oy + 6.0, 56, 56, 0, 1.5, 0, 1.4, 2.0, false, false);

            // E. Sparkling Minecraft Diamond perched beside Oak Tree
            AddRadialGlow(oakX - 32.0, oy - 12.0, 26, MediaColor.FromArgb(145, 76, 242, 255), MediaColor.FromArgb(0, 42, 180, 255), 0.85, 2.8, 0.7);
            AddSpriteProp("GlassDesk.fest.mc_diamond.png", oakX - 32.0, oy + 2.0, 22, 22, -8, 0, 2.2, 2.4, 0.7, false, true);

            // F. Cute Hovering 3D Minecraft Bee flying outside the upper-right corner!
            AddSpriteProp("GlassDesk.fest.mc_bee.png", ox + w + 12.0, oy + 8.0, 34, 34, -6, 4.0, 5.2, 2.8, 1.6, false, false);
        }
    }
}
