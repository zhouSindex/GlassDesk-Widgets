using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
    public partial class FestivalVisualLayer
    {
        // ==================== 8. NAIWA FUN THEME (奶蛙趣味 · 雷霆大笑互动 + 原声播放) ====================

        private void BuildNaiwaScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(8.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(88, 255, 232, 76),
                MediaColor.FromArgb(40, 150, 240, 82),
                MediaColor.FromArgb(0, 136, 104, 18));

            // Thunder lightning bolts overlay (flashes dramatically during Thunder Laugh!)
            Canvas bolts = new Canvas { Width = w, Height = h, Opacity = 0.0, IsHitTestVisible = false };
            AddLightningBolt(bolts, w * 0.18, 0, h * 0.78, MediaColor.FromRgb(255, 248, 128));
            AddLightningBolt(bolts, w * 0.72, 0, h * 0.85, MediaColor.FromRgb(144, 255, 250));
            if (w > 450) AddLightningBolt(bolts, w * 0.46, 0, h * 0.72, MediaColor.FromRgb(255, 236, 98));
            BgCanvas.Children.Add(bolts);
            _naiwaLightningOverlay = bolts;

            // Top electric lightning-sparkle nodes
            MediaColor[] boltCols = new MediaColor[]
            {
                MediaColor.FromRgb(255, 236, 82),
                MediaColor.FromRgb(152, 248, 96),
                MediaColor.FromRgb(124, 242, 255)
            };
            int nodeCount = Math.Max(4, (int)((w - edgeInset * 2) / 76.0));
            for (int i = 0; i < nodeCount; i++)
            {
                double lx = edgeInset + 16.0 + ((i + 0.5) / nodeCount) * Math.Max(40.0, w - edgeInset * 2.0 - 32.0);
                AddFairyBulb(lx, (isFeathered ? 10.0 : 5.0) + ((i % 2) * 3.5), boltCols[i % boltCols.Length], i);
            }

            // Authentic Real-Meme Interactive Naiwa Sprite (idle zen -> hover heart -> roaring belly/closeup laugh!)
            double mw = isTallBox ? 76.0 : 56.0;
            double mh = isTallBox ? 84.0 : 62.0;
            Canvas mascot = CreateInteractiveNaiwaMascot(mw, mh);
            double mx = isTallBox ? (w - mw - 10.0) : (w - edgeInset - mw - 4.0);
            double my = h - mh - (isTallBox ? 8.0 : 2.0);
            Canvas.SetLeft(mascot, mx);
            Canvas.SetTop(mascot, my);
            InteractiveCanvas.Children.Add(mascot);
            _naiwaCenterX = mx + mw * 0.5;
            _naiwaCenterY = my + mh * 0.45;

            // Floating Mini Naiwa Sticker Particles (real authentic Naiwa sprites drifting & rotating across the glass!)
            string[] naiwaSprites = new string[]
            {
                "GlassDesk.naiwa_cut_idle.png",
                "GlassDesk.naiwa_cut_heart.png",
                "GlassDesk.naiwa_cut_belly.png",
                "GlassDesk.naiwa_cut_laugh.png"
            };
            int miniNaiwaCount = isTallBox ? 10 : Math.Max(9, (int)(w / 92.0));
            for (int i = 0; i < miniNaiwaCount; i++)
            {
                AddMiniNaiwaParticle(w, h, naiwaSprites[i % naiwaSprites.Length], i % 2 == 0);
            }

            int spCount = isTallBox ? 5 : Math.Max(4, (int)(w / 180.0));
            for (int i = 0; i < spCount; i++)
                AddSparkleParticle(w, h, MediaColor.FromArgb(245, 255, 242, 108), true);
        }

        private void AddMiniNaiwaParticle(double w, double h, string resName, bool rise)
        {
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(resName);
            if (bmp == null) return;

            double sz = 18.0 + _rng.NextDouble() * 14.0;
            MediaImage img = new MediaImage
            {
                Source = bmp,
                Width = sz,
                Height = sz,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(rot);
            tg.Children.Add(tf);
            img.RenderTransform = tg;

            double px = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - sz - 10.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.42 + _rng.NextDouble() * 0.34;
            img.Opacity = baseOp;
            FgCanvas.Children.Add(img);

            ParticleNode p = new ParticleNode();
            p.Visual = img; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = rise ? -(10.0 + _rng.NextDouble() * 12.0) : (10.0 + _rng.NextDouble() * 12.0);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 10.0;
            p.DriftFreq = 0.8 + _rng.NextDouble() * 0.9;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (18.0 + _rng.NextDouble() * 30.0);
            p.Angle = -20.0 + _rng.NextDouble() * 40.0;
            p.BaseOpacity = baseOp;
            p.Kind = 0;
            _particles.Add(p);
        }

        private static void AddLightningBolt(Canvas target, double startX, double topY, double len, MediaColor color)
        {
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(startX, topY), false, false);
                ctx.LineTo(new MediaPoint(startX - 10, topY + len * 0.32), true, false);
                ctx.LineTo(new MediaPoint(startX + 4, topY + len * 0.38), true, false);
                ctx.LineTo(new MediaPoint(startX - 14, topY + len * 0.72), true, false);
                ctx.LineTo(new MediaPoint(startX + 2, topY + len * 0.76), true, false);
                ctx.LineTo(new MediaPoint(startX - 8, topY + len), true, false);
            }
            geo.Freeze();
            target.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(140, color.R, color.G, color.B)), StrokeThickness = 5.5, StrokeLineJoin = PenLineJoin.Round });
            target.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(250, 255, 255, 245)), StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round });
        }

        private Canvas CreateInteractiveNaiwaMascot(double w, double h)
        {
            Canvas root = new Canvas
            {
                Width = w,
                Height = h,
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_naiwa_tip")
            };

            _naiwaScale = new ScaleTransform(1.0, 1.0, w * 0.5, h * 0.88);
            _naiwaShake = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_naiwaScale);
            tg.Children.Add(_naiwaShake);
            root.RenderTransform = tg;

            // Soft golden-lime electric aura behind the authentic Naiwa sticker
            Ellipse aura = new Ellipse { Width = w * 1.16, Height = h * 1.08, IsHitTestVisible = false };
            RadialGradientBrush ab = new RadialGradientBrush();
            ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(135, 255, 234, 82), 0.0));
            ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(40, 152, 248, 92), 0.55));
            ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 234, 82), 1.0));
            ab.Freeze();
            aura.Fill = ab;
            Canvas.SetLeft(aura, -w * 0.08); Canvas.SetTop(aura, -h * 0.04);
            root.Children.Add(aura);

            _naiwaSpriteImg = new MediaImage
            {
                Width = w,
                Height = h,
                Stretch = Stretch.Uniform,
                Source = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.naiwa_cut_idle.png")
            };
            RenderOptions.SetBitmapScalingMode(_naiwaSpriteImg, BitmapScalingMode.HighQuality);
            root.Children.Add(_naiwaSpriteImg);

            root.MouseEnter += delegate
            {
                _naiwaHovered = true;
                UpdateNaiwaSpriteVisual();
                if (_naiwaLaughTimer <= 0 && _naiwaScale != null)
                {
                    _naiwaScale.ScaleX = 1.12;
                    _naiwaScale.ScaleY = 1.12;
                }
            };
            root.MouseLeave += delegate
            {
                _naiwaHovered = false;
                UpdateNaiwaSpriteVisual();
                if (_naiwaLaughTimer <= 0 && _naiwaScale != null)
                {
                    _naiwaScale.ScaleX = 1.0;
                    _naiwaScale.ScaleY = 1.0;
                }
            };
            root.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs ev) { ev.Handled = true; };
            root.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                NaiwaAudioPlayer.PlayThunderLaugh();
            };

            return root;
        }

        private void SpawnNaiwaLaughBurst()
        {
            string[] burstSprites = new string[]
            {
                "GlassDesk.naiwa_cut_belly.png",
                "GlassDesk.naiwa_cut_laugh.png",
                "GlassDesk.naiwa_cut_heart.png",
                "GlassDesk.naiwa_cut_idle.png"
            };
            for (int i = 0; i < 12; i++)
            {
                UIElement vis;
                TranslateTransform tf = new TranslateTransform(_naiwaCenterX, _naiwaCenterY);
                if (i % 3 != 2)
                {
                    // Erupting mini laughing Naiwa stickers!
                    double sz = 20.0 + _rng.NextDouble() * 14.0;
                    MediaImage img = new MediaImage
                    {
                        Source = NaiwaAudioPlayer.LoadEmbeddedSprite(burstSprites[i % burstSprites.Length]),
                        Width = sz,
                        Height = sz,
                        Stretch = Stretch.Uniform,
                        IsHitTestVisible = false
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    RotateTransform rot = new RotateTransform(-18 + _rng.Next(36), sz * 0.5, sz * 0.5);
                    TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
                    img.RenderTransform = tg;
                    vis = img;
                }
                else
                {
                    TextBlock tb = new TextBlock
                    {
                        Text = (i % 6 == 2) ? "⚡" : "哈哈哈!",
                        FontSize = 13 + _rng.Next(5),
                        FontWeight = FontWeights.Black,
                        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                        Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 242, 92)),
                        IsHitTestVisible = false,
                        RenderTransform = tf
                    };
                    vis = tb;
                }
                FgCanvas.Children.Add(vis);

                double ang = -Math.PI * 0.12 - _rng.NextDouble() * Math.PI * 0.82;
                double spd = 62.0 + _rng.NextDouble() * 105.0;
                ParticleNode p = new ParticleNode();
                p.Visual = vis; p.Translate = tf;
                p.X = _naiwaCenterX; p.Y = _naiwaCenterY;
                p.Vx = Math.Cos(ang) * spd;
                p.Vy = Math.Sin(ang) * spd;
                p.LifePhase = 0.0;
                p.LifeSpeed = 0.52 + _rng.NextDouble() * 0.32;
                p.BaseOpacity = 0.96;
                _burstParticles.Add(p);
            }
        }
    }
}
