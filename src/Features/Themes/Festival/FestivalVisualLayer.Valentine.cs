using System;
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
        // ==================== 4. VALENTINE'S DAY (情人节：水晶爱心挂饰、丘比特之箭、玫瑰花朵、情书信封、柔光爱心) ====================

        private void BuildValentineScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(84, 255, 148, 188),
                MediaColor.FromArgb(34, 232, 68, 122),
                MediaColor.FromArgb(0, 118, 28, 66));

            // Blooming layered Roses in corners!
            AddBloomingRose(BgCanvas, edgeInset + 4.0, isTallBox ? 36.0 : 14.0, 22.0);
            if (!isTallBox) AddBloomingRose(BgCanvas, w - edgeInset - 26.0, 14.0, 22.0);

            // FileBox Cupid's Arrow through Heart watermark!
            if (isTallBox)
            {
                Canvas cupid = new Canvas { Width = 86, Height = 76, Opacity = 0.25, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 92, Height = 84 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 138, 182), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 138, 182), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -3); Canvas.SetTop(aura, -4);
                cupid.Children.Add(aura);

                MediaPath bigHeart = CreateHeartPath(52.0, MediaColor.FromArgb(220, 255, 146, 188));
                Canvas.SetLeft(bigHeart, 17); Canvas.SetTop(bigHeart, 12);
                cupid.Children.Add(bigHeart);

                // Golden Cupid's arrow piercing diagonally!
                SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 226, 152));
                cupid.Children.Add(new Line { X1 = 6, Y1 = 62, X2 = 76, Y2 = 12, Stroke = goldB, StrokeThickness = 2.0 });
                cupid.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(79, 10), new MediaPoint(70, 11), new MediaPoint(75, 19) }), Fill = goldB });
                cupid.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(4, 63), new MediaPoint(11, 53), new MediaPoint(15, 58), new MediaPoint(12, 65) }), Fill = goldB });

                Canvas.SetLeft(cupid, w - 90.0); Canvas.SetTop(cupid, h - 84.0);
                BgCanvas.Children.Add(cupid);
                _watermarkGlow = cupid;
                _watermarkBaseOp = 0.25;
            }

            // Glowing Crystal Heart Garland along the top (heart pendulums instead of round bulbs!)
            double startX = edgeInset + 6.0;
            double endX = w - edgeInset - 6.0;
            double span = Math.Max(60.0, endX - startX);
            double topY = isFeathered ? 7.0 : 2.0;
            PathFigure chain = new PathFigure { StartPoint = new MediaPoint(startX, topY) };
            chain.Segments.Add(new QuadraticBezierSegment(new MediaPoint((startX + endX) * 0.5, topY + 14.0), new MediaPoint(endX, topY), true));
            PathGeometry cg = new PathGeometry(); cg.Figures.Add(chain); cg.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = cg, Stroke = new SolidColorBrush(MediaColor.FromArgb(145, 255, 192, 214)), StrokeThickness = 1.0, IsHitTestVisible = false });

            int hPendCount = Math.Max(4, (int)Math.Round(span / 68.0));
            for (int i = 0; i < hPendCount; i++)
            {
                double u = (i + 0.5) / hPendCount;
                double hx = startX + u * span;
                double hy = (1 - u) * (1 - u) * topY + 2 * (1 - u) * u * (topY + 14.0) + u * u * topY;
                AddHangingGlowHeart(hx, hy, i);
            }

            // Floating Love Letters (情书信封 with crimson wax seal)!
            int envCount = isTallBox ? 4 : Math.Max(3, (int)(w / 220.0));
            for (int i = 0; i < envCount; i++) AddLoveEnvelopeParticle(w, h);

            // Floating glowing hearts + rose petals + stardust
            int heartCount = isTallBox ? 8 : Math.Max(7, (int)(w / 105.0));
            for (int i = 0; i < heartCount; i++) AddFloatingHeartParticle(w, h);

            int petalCount = isTallBox ? 8 : Math.Max(7, (int)(w / 115.0));
            for (int i = 0; i < petalCount; i++) AddNotchedPetalParticle(w, h, MediaColor.FromArgb(225, 242, 78, 126), MediaColor.FromArgb(235, 255, 162, 194), false);

            int dustCount = isTallBox ? 6 : Math.Max(5, (int)(w / 150.0));
            for (int i = 0; i < dustCount; i++) AddSparkleParticle(w, h, MediaColor.FromArgb(240, 255, 214, 230), true);
        }

        private void AddHangingGlowHeart(double cx, double topY, int idx)
        {
            MediaColor col = (idx % 2 == 0) ? MediaColor.FromRgb(255, 118, 166) : MediaColor.FromRgb(255, 198, 218);
            Ellipse halo = new Ellipse { Width = 34, Height = 34, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, col.R, col.G, col.B), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, col.R, col.G, col.B), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - 17); Canvas.SetTop(halo, topY - 10);
            FgCanvas.Children.Add(halo);

            Canvas g = new Canvas { Width = 12, Height = 16, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 6, 0);
            g.RenderTransform = sway;
            g.Children.Add(new Line { X1 = 6, Y1 = 0, X2 = 6, Y2 = 4, Stroke = new SolidColorBrush(MediaColor.FromArgb(170, 255, 216, 228)), StrokeThickness = 0.8 });
            MediaPath h = CreateHeartPath(10.0, col);
            Canvas.SetLeft(h, 1); Canvas.SetTop(h, 3.5);
            g.Children.Add(h);
            Canvas.SetLeft(g, cx - 6); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.Core = g; node.SwayTransform = sway; node.SwayAmp = 5.5;
            node.Phase = idx * 1.2; node.Speed = 1.6; node.BaseHaloOpacity = 0.72;
            _nodes.Add(node);
        }

        private static void AddBloomingRose(Canvas target, double x, double y, double sz)
        {
            Canvas g = new Canvas { Width = sz, Height = sz, Opacity = 0.56, IsHitTestVisible = false };
            // Leaves
            SolidColorBrush leafB = new SolidColorBrush(MediaColor.FromRgb(64, 156, 102));
            Ellipse l1 = new Ellipse { Width = sz * 0.55, Height = sz * 0.24, Fill = leafB, RenderTransform = new RotateTransform(-35, sz * 0.27, sz * 0.12) };
            Ellipse l2 = new Ellipse { Width = sz * 0.55, Height = sz * 0.24, Fill = leafB, RenderTransform = new RotateTransform(32, sz * 0.27, sz * 0.12) };
            Canvas.SetLeft(l1, 0); Canvas.SetTop(l1, sz * 0.55);
            Canvas.SetLeft(l2, sz * 0.45); Canvas.SetTop(l2, sz * 0.55);
            g.Children.Add(l1); g.Children.Add(l2);

            // Layered rose petals
            Ellipse outer = new Ellipse { Width = sz * 0.72, Height = sz * 0.72, Fill = new SolidColorBrush(MediaColor.FromRgb(226, 46, 98)) };
            Ellipse mid = new Ellipse { Width = sz * 0.50, Height = sz * 0.50, Fill = new SolidColorBrush(MediaColor.FromRgb(252, 114, 156)) };
            Ellipse core = new Ellipse { Width = sz * 0.26, Height = sz * 0.26, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 198, 218)) };
            Canvas.SetLeft(outer, sz * 0.14); Canvas.SetTop(outer, sz * 0.08);
            Canvas.SetLeft(mid, sz * 0.25); Canvas.SetTop(mid, sz * 0.18);
            Canvas.SetLeft(core, sz * 0.37); Canvas.SetTop(core, sz * 0.28);
            g.Children.Add(outer); g.Children.Add(mid); g.Children.Add(core);
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddLoveEnvelopeParticle(double w, double h)
        {
            Canvas env = new Canvas { Width = 14, Height = 10, IsHitTestVisible = false };
            Rectangle body = new Rectangle
            {
                Width = 14, Height = 10, RadiusX = 1.5, RadiusY = 1.5,
                Fill = new SolidColorBrush(MediaColor.FromArgb(225, 255, 240, 246)),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 156, 192)), StrokeThickness = 0.8
            };
            env.Children.Add(body);
            Polyline flap = new Polyline
            {
                Points = new PointCollection(new MediaPoint[] { new MediaPoint(1, 1), new MediaPoint(7, 6), new MediaPoint(13, 1) }),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(242, 112, 154)), StrokeThickness = 0.85
            };
            env.Children.Add(flap);
            Ellipse seal = new Ellipse { Width = 3.2, Height = 3.2, Fill = new SolidColorBrush(MediaColor.FromRgb(236, 42, 84)) };
            Canvas.SetLeft(seal, 5.4); Canvas.SetTop(seal, 4.2);
            env.Children.Add(seal);

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, 7, 5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            env.RenderTransform = tg;

            double px = 14.0 + _rng.NextDouble() * Math.Max(20.0, w - 28.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.50 + _rng.NextDouble() * 0.35;
            env.Opacity = baseOp;
            FgCanvas.Children.Add(env);

            ParticleNode p = new ParticleNode();
            p.Visual = env; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(7.0 + _rng.NextDouble() * 8.0);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 9.0; p.DriftFreq = 0.75 + _rng.NextDouble() * 0.65; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (12.0 + _rng.NextDouble() * 14.0);
            p.Angle = -14 + _rng.NextDouble() * 28;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private static MediaPath CreateHeartPath(double size, MediaColor color)
        {
            double s = size / 24.0;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(12 * s, 21 * s), true, true);
                ctx.BezierTo(new MediaPoint(12 * s, 21 * s), new MediaPoint(2 * s, 14.5 * s), new MediaPoint(2 * s, 8.2 * s), true, false);
                ctx.BezierTo(new MediaPoint(2 * s, 4.4 * s), new MediaPoint(5.2 * s, 2 * s), new MediaPoint(8.5 * s, 2 * s), true, false);
                ctx.BezierTo(new MediaPoint(10.5 * s, 2 * s), new MediaPoint(11.6 * s, 3.2 * s), new MediaPoint(12 * s, 4.6 * s), true, false);
                ctx.BezierTo(new MediaPoint(12.4 * s, 3.2 * s), new MediaPoint(13.5 * s, 2 * s), new MediaPoint(15.5 * s, 2 * s), true, false);
                ctx.BezierTo(new MediaPoint(18.8 * s, 2 * s), new MediaPoint(22 * s, 4.4 * s), new MediaPoint(22 * s, 8.2 * s), true, false);
                ctx.BezierTo(new MediaPoint(22 * s, 14.5 * s), new MediaPoint(12 * s, 21 * s), new MediaPoint(12 * s, 21 * s), true, false);
            }
            geo.Freeze();
            SolidColorBrush b = new SolidColorBrush(color); b.Freeze();
            return new MediaPath { Data = geo, Fill = b, Width = size, Height = size, IsHitTestVisible = false };
        }

        private void AddFloatingHeartParticle(double w, double h)
        {
            double sz = 7.0 + _rng.NextDouble() * 6.0;
            MediaColor c = (_rng.Next(2) == 0) ? MediaColor.FromArgb(225, 255, 146, 188) : MediaColor.FromArgb(225, 255, 198, 222);
            MediaPath heart = CreateHeartPath(sz, c);
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            heart.RenderTransform = tg;

            double bx = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.42 + _rng.NextDouble() * 0.40;
            heart.Opacity = baseOp;
            FgCanvas.Children.Add(heart);

            ParticleNode p = new ParticleNode();
            p.Visual = heart; p.Translate = tf; p.Rotate = rot; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = -(10.0 + _rng.NextDouble() * 11.0);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 9.0; p.DriftFreq = 0.9 + _rng.NextDouble() * 0.8; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (10.0 + _rng.NextDouble() * 16.0);
            p.Angle = -12.0 + _rng.NextDouble() * 24.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }
    }
}
