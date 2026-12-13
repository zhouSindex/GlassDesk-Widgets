using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;
using MediaPath = System.Windows.Shapes.Path;

namespace GlassDesk
{
    public partial class FestivalVisualLayer
    {
        // ==================== 5. SAKURA SEASON (樱花季：垂枝五瓣樱、日式玻璃风铃+短册、翩飞粉蝶、缺口樱瓣) ====================

        private void BuildSakuraScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(84, 255, 198, 224),
                MediaColor.FromArgb(34, 240, 140, 188),
                MediaColor.FromArgb(0, 116, 54, 92));

            // Sweeping dark cherry boughs from upper corners with blooming 5-petal sakura clusters!
            AddSakuraBough(FgCanvas, edgeInset, isFeathered ? 8.0 : 2.0, false);
            AddSakuraBough(FgCanvas, w - edgeInset - 78.0, isFeathered ? 8.0 : 2.0, true);

            // Swaying Japanese Glass Wind Chimes (风铃 / Furin with swaying wish strip!)
            int chimeCount = isTallBox ? 2 : Math.Max(3, (int)Math.Round((w - edgeInset * 2) / 260.0));
            for (int i = 0; i < chimeCount; i++)
            {
                double u = (i + 1.0) / (chimeCount + 1.0);
                double cx = edgeInset + u * Math.Max(60.0, w - edgeInset * 2.0);
                AddFurinWindChime(cx, isFeathered ? 7.0 : 2.0, i);
            }

            // Minimalist Torii Gate + Sakura watermark on FileBox!
            if (isTallBox)
            {
                Canvas torii = new Canvas { Width = 78, Height = 76, Opacity = 0.24, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 86, Height = 82 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 196, 224), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 196, 224), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -4); Canvas.SetTop(aura, -3);
                torii.Children.Add(aura);

                SolidColorBrush toriiB = new SolidColorBrush(MediaColor.FromRgb(255, 162, 194));
                // Curved top lintel (kasagi) + lower crossbeam + two pillars
                PathFigure topF = new PathFigure { StartPoint = new MediaPoint(6, 18) };
                topF.Segments.Add(new QuadraticBezierSegment(new MediaPoint(39, 25), new MediaPoint(72, 18), true));
                PathGeometry tg = new PathGeometry(); tg.Figures.Add(topF); tg.Freeze();
                torii.Children.Add(new MediaPath { Data = tg, Stroke = toriiB, StrokeThickness = 5.0, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                Rectangle bar2 = new Rectangle { Width = 54, Height = 3.5, Fill = toriiB };
                Canvas.SetLeft(bar2, 12); Canvas.SetTop(bar2, 30);
                Rectangle p1 = new Rectangle { Width = 4.5, Height = 48, Fill = toriiB };
                Rectangle p2 = new Rectangle { Width = 4.5, Height = 48, Fill = toriiB };
                Canvas.SetLeft(p1, 20); Canvas.SetTop(p1, 22);
                Canvas.SetLeft(p2, 53.5); Canvas.SetTop(p2, 22);
                torii.Children.Add(bar2); torii.Children.Add(p1); torii.Children.Add(p2);

                Canvas.SetLeft(torii, w - 84.0); Canvas.SetTop(torii, h - 84.0);
                BgCanvas.Children.Add(torii);
                _watermarkGlow = torii;
                _watermarkBaseOp = 0.24;
            }

            // Gliding Spring Butterflies (翩飞粉蝶)!
            int bflyCount = isTallBox ? 3 : Math.Max(3, (int)(w / 240.0));
            for (int i = 0; i < bflyCount; i++) AddSpringButterflyGlider(w, h);

            // Authentic heart-notched Sakura petals + full 5-petal blossoms drifting on spring breeze!
            int petalCount = isTallBox ? 14 : Math.Max(12, (int)(w / 62.0));
            for (int i = 0; i < petalCount; i++)
                AddNotchedPetalParticle(w, h, MediaColor.FromArgb(235, 255, 168, 208), MediaColor.FromArgb(245, 255, 232, 244), true);

            int bloomCount = isTallBox ? 4 : Math.Max(3, (int)(w / 220.0));
            for (int i = 0; i < bloomCount; i++) AddFullSakuraBlossomParticle(w, h);
        }

        private static void AddSakuraBough(Canvas target, double x, double y, bool mirror)
        {
            Canvas g = new Canvas { Width = 78, Height = 36, Opacity = 0.72, IsHitTestVisible = false };
            if (mirror) g.RenderTransform = new ScaleTransform(-1, 1, 39, 18);

            PathFigure bf = new PathFigure { StartPoint = new MediaPoint(0, 4) };
            bf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(32, 16), new MediaPoint(72, 10), true));
            PathGeometry bg = new PathGeometry(); bg.Figures.Add(bf); bg.Freeze();
            g.Children.Add(new MediaPath { Data = bg, Stroke = new SolidColorBrush(MediaColor.FromRgb(86, 42, 62)), StrokeThickness = 2.0, StrokeEndLineCap = PenLineCap.Round });

            double[,] pts = new double[,] { { 14, 6 }, { 34, 11 }, { 52, 10 }, { 66, 7 }, { 24, 15 } };
            for (int i = 0; i < 5; i++)
            {
                Canvas flower = CreateFivePetalSakura(i % 2 == 0 ? 11.0 : 8.5);
                Canvas.SetLeft(flower, pts[i, 0] - 5); Canvas.SetTop(flower, pts[i, 1] - 5);
                g.Children.Add(flower);
            }
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private static Canvas CreateFivePetalSakura(double sz)
        {
            Canvas fl = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            double c = sz * 0.5;
            SolidColorBrush pBrush = new SolidColorBrush(MediaColor.FromArgb(238, 255, 214, 234));
            pBrush.Freeze();
            for (int i = 0; i < 5; i++)
            {
                Ellipse pet = new Ellipse
                {
                    Width = sz * 0.36, Height = sz * 0.52, Fill = pBrush,
                    RenderTransform = new RotateTransform(i * 72.0, sz * 0.18, sz * 0.48)
                };
                Canvas.SetLeft(pet, c - sz * 0.18); Canvas.SetTop(pet, c - sz * 0.48);
                fl.Children.Add(pet);
            }
            Ellipse center = new Ellipse { Width = sz * 0.22, Height = sz * 0.22, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 134, 174)) };
            Canvas.SetLeft(center, c - sz * 0.11); Canvas.SetTop(center, c - sz * 0.11);
            fl.Children.Add(center);
            return fl;
        }

        private void AddFurinWindChime(double cx, double topY, int idx)
        {
            Ellipse halo = new Ellipse { Width = 34, Height = 34, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(120, 255, 206, 230), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 206, 230), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - 17); Canvas.SetTop(halo, topY - 4);
            FgCanvas.Children.Add(halo);

            Canvas g = new Canvas { Width = 16, Height = 34, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 8, 0);
            g.RenderTransform = sway;

            // Translucent glass bell dome
            Border dome = new Border
            {
                Width = 12, Height = 10, CornerRadius = new CornerRadius(6, 6, 1.5, 1.5),
                Background = new LinearGradientBrush(MediaColor.FromArgb(185, 255, 238, 246), MediaColor.FromArgb(150, 255, 152, 198), 90),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(220, 255, 248, 252)),
                BorderThickness = new Thickness(0.9)
            };
            Canvas.SetLeft(dome, 2); Canvas.SetTop(dome, 3);
            g.Children.Add(dome);

            // Thread + swaying Tanzaku paper wish strip (短册)
            g.Children.Add(new Line { X1 = 8, Y1 = 13, X2 = 8, Y2 = 18, Stroke = new SolidColorBrush(MediaColor.FromArgb(180, 255, 236, 245)), StrokeThickness = 0.8 });
            Rectangle strip = new Rectangle
            {
                Width = 5.5, Height = 14.0, RadiusX = 1, RadiusY = 1,
                Fill = new LinearGradientBrush(MediaColor.FromArgb(220, 255, 236, 244), MediaColor.FromArgb(210, 255, 174, 210), 90)
            };
            Canvas.SetLeft(strip, 5.25); Canvas.SetTop(strip, 18);
            g.Children.Add(strip);

            Canvas.SetLeft(g, cx - 8); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.Core = g; node.SwayTransform = sway; node.SwayAmp = 7.5;
            node.Phase = idx * 1.6; node.Speed = 1.4; node.BaseHaloOpacity = 0.65;
            _nodes.Add(node);
        }

        private void AddSpringButterflyGlider(double w, double h)
        {
            Canvas bf = new Canvas { Width = 14, Height = 12, IsHitTestVisible = false };
            SolidColorBrush wingB = new SolidColorBrush(MediaColor.FromArgb(220, 255, 218, 238));
            SolidColorBrush edgeB = new SolidColorBrush(MediaColor.FromArgb(190, 255, 140, 190));
            Ellipse wl = new Ellipse { Width = 7, Height = 9, Fill = wingB, Stroke = edgeB, StrokeThickness = 0.6, RenderTransform = new RotateTransform(-24, 3.5, 4.5) };
            Ellipse wr = new Ellipse { Width = 7, Height = 9, Fill = wingB, Stroke = edgeB, StrokeThickness = 0.6, RenderTransform = new RotateTransform(24, 3.5, 4.5) };
            Canvas.SetLeft(wl, 0.5); Canvas.SetTop(wl, 1);
            Canvas.SetLeft(wr, 6.5); Canvas.SetTop(wr, 1);
            bf.Children.Add(wl); bf.Children.Add(wr);

            TranslateTransform tf = new TranslateTransform();
            bf.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 16.0 + _rng.NextDouble() * Math.Max(20.0, h * 0.60);
            tf.X = sx; tf.Y = sy;
            double baseOp = 0.55 + _rng.NextDouble() * 0.35;
            bf.Opacity = baseOp;
            FgCanvas.Children.Add(bf);

            ParticleNode p = new ParticleNode();
            p.Visual = bf; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (14.0 + _rng.NextDouble() * 14.0);
            p.DriftAmp = 7.0 + _rng.NextDouble() * 8.0; p.DriftFreq = 2.4 + _rng.NextDouble() * 1.2; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.BaseOpacity = baseOp; p.Kind = 4;
            _particles.Add(p);
        }

        private void AddNotchedPetalParticle(double w, double h, MediaColor c1, MediaColor c2, bool breezeDiagonal)
        {
            double sz = 7.0 + _rng.NextDouble() * 5.0;
            double s = sz / 12.0;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                // Authentic heart-notched sakura/rose petal silhouette
                ctx.BeginFigure(new MediaPoint(6 * s, 11.5 * s), true, true);
                ctx.BezierTo(new MediaPoint(1 * s, 8 * s), new MediaPoint(1 * s, 2 * s), new MediaPoint(4.5 * s, 0.8 * s), true, false);
                ctx.LineTo(new MediaPoint(6 * s, 2.8 * s), true, false);
                ctx.LineTo(new MediaPoint(7.5 * s, 0.8 * s), true, false);
                ctx.BezierTo(new MediaPoint(11 * s, 2 * s), new MediaPoint(11 * s, 8 * s), new MediaPoint(6 * s, 11.5 * s), true, false);
            }
            geo.Freeze();
            LinearGradientBrush pb = new LinearGradientBrush(c2, c1, 60); pb.Freeze();

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            MediaPath petal = new MediaPath { Data = geo, Fill = pb, Width = sz, Height = sz, IsHitTestVisible = false, RenderTransform = tg };

            double bx = 6.0 + _rng.NextDouble() * Math.Max(20.0, w - 12.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.52 + _rng.NextDouble() * 0.40;
            petal.Opacity = baseOp;
            FgCanvas.Children.Add(petal);

            ParticleNode p = new ParticleNode();
            p.Visual = petal; p.Translate = tf; p.Rotate = rot; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vx = breezeDiagonal ? (10.0 + _rng.NextDouble() * 14.0) : 0.0;
            p.Vy = 11.0 + _rng.NextDouble() * 14.0;
            p.DriftAmp = 7.0 + _rng.NextDouble() * 11.0; p.DriftFreq = 0.9 + _rng.NextDouble() * 0.85; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (30.0 + _rng.NextDouble() * 44.0);
            p.Angle = _rng.NextDouble() * 360.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddFullSakuraBlossomParticle(double w, double h)
        {
            double sz = 10.0 + _rng.NextDouble() * 4.5;
            Canvas fl = CreateFivePetalSakura(sz);
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            fl.RenderTransform = tg;

            double bx = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.48 + _rng.NextDouble() * 0.35;
            fl.Opacity = baseOp;
            FgCanvas.Children.Add(fl);

            ParticleNode p = new ParticleNode();
            p.Visual = fl; p.Translate = tf; p.Rotate = rot; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vx = 8.0 + _rng.NextDouble() * 10.0; p.Vy = 10.0 + _rng.NextDouble() * 10.0;
            p.DriftAmp = 6.0 + _rng.NextDouble() * 10.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (20.0 + _rng.NextDouble() * 28.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }
    }
}
