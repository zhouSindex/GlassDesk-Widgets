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
        // ==================== 2. SPRING FESTIVAL (春节：宫灯、红鞭炮、金元宝、古铜钱、中国结、窗花、礼花) ====================

        private void BuildSpringFestivalScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(8.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(88, 255, 198, 72),
                MediaColor.FromArgb(42, 232, 46, 46),
                MediaColor.FromArgb(0, 128, 18, 24));

            // Traditional golden fretwork corner lattice (回纹窗花) + auspicious cloud floor
            if (!isFeathered)
            {
                AddChineseFretCorner(BgCanvas, 5, h - 25, false);
                AddChineseFretCorner(BgCanvas, w - 25, h - 25, true);

                double ch = isTallBox ? 24.0 : 13.0;
                PathFigure cf = new PathFigure { StartPoint = new MediaPoint(0, h) };
                cf.Segments.Add(new LineSegment(new MediaPoint(0, h - ch * 0.42), true));
                cf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(w * 0.18, h - ch * 1.15), new MediaPoint(w * 0.36, h - ch * 0.52), true));
                cf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(w * 0.54, h - ch * 1.18), new MediaPoint(w * 0.72, h - ch * 0.48), true));
                cf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(w * 0.88, h - ch * 1.08), new MediaPoint(w, h - ch * 0.40), true));
                cf.Segments.Add(new LineSegment(new MediaPoint(w, h), true));
                cf.IsClosed = true;
                PathGeometry cg = new PathGeometry(); cg.Figures.Add(cf); cg.Freeze();
                LinearGradientBrush cb = new LinearGradientBrush(MediaColor.FromArgb(56, 255, 206, 92), MediaColor.FromArgb(12, 255, 174, 52), 90);
                cb.Freeze();
                BgCanvas.Children.Add(new MediaPath { Data = cg, Fill = cb, IsHitTestVisible = false });
            }

            // Hanging Firecracker string (红鞭炮串) on side!
            AddFirecrackerString(BgCanvas, edgeInset + 4.0, isTallBox ? 36.0 : 16.0, isTallBox ? 6 : 4);
            if (!isTallBox) AddChineseKnot(BgCanvas, w - edgeInset - 22.0, 16.0);

            if (isTallBox)
            {
                // Golden "福" diamond medallion + knot
                Canvas fu = new Canvas { Width = 78, Height = 82, Opacity = 0.24, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 90, Height = 90 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 204, 78), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 204, 78), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -6); Canvas.SetTop(aura, -4);
                fu.Children.Add(aura);

                Border diamond = new Border
                {
                    Width = 50, Height = 50, CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(MediaColor.FromArgb(190, 178, 22, 30)),
                    BorderBrush = new SolidColorBrush(MediaColor.FromArgb(245, 255, 214, 96)),
                    BorderThickness = new Thickness(1.8),
                    RenderTransform = new RotateTransform(45, 25, 25)
                };
                Canvas.SetLeft(diamond, 14); Canvas.SetTop(diamond, 14);
                fu.Children.Add(diamond);

                TextBlock fuChar = new TextBlock
                {
                    Text = "福", FontSize = 30, FontWeight = FontWeights.Bold,
                    FontFamily = new System.Windows.Media.FontFamily("KaiTi, Microsoft YaHei UI"),
                    Foreground = new SolidColorBrush(MediaColor.FromArgb(250, 255, 224, 114)),
                    Width = 78, TextAlignment = TextAlignment.Center
                };
                Canvas.SetLeft(fuChar, 0); Canvas.SetTop(fuChar, 19);
                fu.Children.Add(fuChar);

                Canvas.SetLeft(fu, w - 84.0); Canvas.SetTop(fu, h - 90.0);
                BgCanvas.Children.Add(fu);
                _watermarkGlow = fu;
                _watermarkBaseOp = 0.24;
            }

            // Golden cord + Swaying Palace Red Lanterns
            double startX = edgeInset + 6.0;
            double endX = w - edgeInset - 6.0;
            double span = Math.Max(60.0, endX - startX);
            double topY = isFeathered ? 6.0 : 2.0;

            PathFigure cordFig = new PathFigure { StartPoint = new MediaPoint(startX, topY) };
            cordFig.Segments.Add(new QuadraticBezierSegment(new MediaPoint((startX + endX) * 0.5, topY + 12.0), new MediaPoint(endX, topY), true));
            PathGeometry cordGeo = new PathGeometry(); cordGeo.Figures.Add(cordFig); cordGeo.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = cordGeo, Stroke = new SolidColorBrush(MediaColor.FromArgb(180, 255, 208, 92)), StrokeThickness = 1.25, IsHitTestVisible = false });

            int lanternCount = isTallBox ? 3 : Math.Max(4, (int)Math.Round(span / 135.0));
            for (int i = 0; i < lanternCount; i++)
            {
                double u = (i + 0.5) / lanternCount;
                double lx = startX + u * span;
                double ly = (1.0 - u) * (1.0 - u) * topY + 2.0 * (1.0 - u) * u * (topY + 12.0) + u * u * topY;
                AddRedLantern(lx, ly, i);
            }

            // Signature floating Golden Ingots (金元宝) & Ancient Copper Coins (古铜钱)!
            int ingotCount = isTallBox ? 5 : Math.Max(4, (int)(w / 180.0));
            for (int i = 0; i < ingotCount; i++) AddGoldIngotParticle(w, h);

            int coinCount = isTallBox ? 5 : Math.Max(4, (int)(w / 180.0));
            for (int i = 0; i < coinCount; i++) AddLuckyCoinParticle(w, h);

            // Celebratory Fireworks + Gold Foil Sparkles
            int fwCount = isTallBox ? 4 : Math.Max(4, (int)(w / 200.0));
            MediaColor[] fwColors = new MediaColor[] { MediaColor.FromRgb(255, 214, 88), MediaColor.FromRgb(255, 108, 92), MediaColor.FromRgb(255, 238, 158) };
            for (int i = 0; i < fwCount; i++) AddFireworkBurstParticle(w, h, fwColors[i % fwColors.Length]);

            int foilCount = isTallBox ? 10 : Math.Max(8, (int)(w / 100.0));
            for (int i = 0; i < foilCount; i++) AddSparkleParticle(w, h, MediaColor.FromArgb(245, 255, 218, 96), true);
        }

        private static void AddChineseFretCorner(Canvas target, double x, double y, bool mirror)
        {
            Canvas g = new Canvas { Width = 20, Height = 20, Opacity = 0.42, IsHitTestVisible = false };
            if (mirror) g.RenderTransform = new ScaleTransform(-1, 1, 10, 10);
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(2, 2), false, false);
                ctx.LineTo(new MediaPoint(2, 18), true, false);
                ctx.LineTo(new MediaPoint(18, 18), true, false);
                ctx.BeginFigure(new MediaPoint(6, 7), false, false);
                ctx.LineTo(new MediaPoint(6, 14), true, false);
                ctx.LineTo(new MediaPoint(13, 14), true, false);
                ctx.LineTo(new MediaPoint(13, 11), true, false);
                ctx.LineTo(new MediaPoint(9, 11), true, false);
            }
            geo.Freeze();
            g.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 214, 102)), StrokeThickness = 1.2 });
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddFirecrackerString(Canvas target, double x, double y, int count)
        {
            Canvas g = new Canvas { Width = 16, Height = count * 8 + 14, Opacity = 0.62, IsHitTestVisible = false };
            SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 216, 98));
            SolidColorBrush redB = new SolidColorBrush(MediaColor.FromRgb(236, 44, 52));
            g.Children.Add(new Line { X1 = 8, Y1 = 0, X2 = 8, Y2 = count * 8 + 4, Stroke = goldB, StrokeThickness = 1.0 });

            for (int i = 0; i < count; i++)
            {
                bool left = (i % 2 == 0);
                Rectangle cr = new Rectangle { Width = 7.5, Height = 3.2, RadiusX = 1, RadiusY = 1, Fill = redB, Stroke = goldB, StrokeThickness = 0.45, RenderTransform = new RotateTransform(left ? -24 : 24, 3.75, 1.6) };
                Canvas.SetLeft(cr, left ? 1.5 : 7.0);
                Canvas.SetTop(cr, 3 + i * 7.2);
                g.Children.Add(cr);
            }

            // Sparkling fuse glow at the bottom!
            Ellipse spark = new Ellipse { Width = 12, Height = 12 };
            RadialGradientBrush sb = new RadialGradientBrush();
            sb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(240, 255, 248, 175), 0.0));
            sb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 168, 42), 0.45));
            sb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 168, 42), 1.0));
            sb.Freeze();
            spark.Fill = sb;
            Canvas.SetLeft(spark, 2); Canvas.SetTop(spark, count * 7.2 + 1);
            g.Children.Add(spark);

            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = spark; node.Phase = 0.9; node.Speed = 5.5; node.BaseHaloOpacity = 0.85;
            _nodes.Add(node);
        }

        private static void AddChineseKnot(Canvas target, double x, double y)
        {
            Canvas g = new Canvas { Width = 18, Height = 28, Opacity = 0.56, IsHitTestVisible = false };
            SolidColorBrush redB = new SolidColorBrush(MediaColor.FromRgb(240, 48, 56));
            SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 214, 96));
            Border body = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = redB, BorderBrush = goldB, BorderThickness = new Thickness(1.0), RenderTransform = new RotateTransform(45, 5, 5) };
            Canvas.SetLeft(body, 4); Canvas.SetTop(body, 4);
            g.Children.Add(body);
            g.Children.Add(new Line { X1 = 9, Y1 = 16, X2 = 9, Y2 = 26, Stroke = goldB, StrokeThickness = 1.6 });
            g.Children.Add(new Line { X1 = 7, Y1 = 18, X2 = 6, Y2 = 25, Stroke = redB, StrokeThickness = 1.0 });
            g.Children.Add(new Line { X1 = 11, Y1 = 18, X2 = 12, Y2 = 25, Stroke = redB, StrokeThickness = 1.0 });
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddGoldIngotParticle(double w, double h)
        {
            // Authentic curved golden Yuanbao (金元宝)
            double sz = 11.0 + _rng.NextDouble() * 4.5;
            Canvas ing = new Canvas { Width = sz, Height = sz * 0.65, IsHitTestVisible = false };
            LinearGradientBrush gb = new LinearGradientBrush(MediaColor.FromRgb(255, 244, 168), MediaColor.FromRgb(234, 174, 42), 90);
            gb.Freeze();

            Ellipse bump = new Ellipse { Width = sz * 0.48, Height = sz * 0.36, Fill = gb };
            Canvas.SetLeft(bump, sz * 0.26); Canvas.SetTop(bump, 0);
            ing.Children.Add(bump);

            StreamGeometry boat = new StreamGeometry();
            using (StreamGeometryContext ctx = boat.Open())
            {
                ctx.BeginFigure(new MediaPoint(0, sz * 0.16), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(sz * 0.5, sz * 0.36), new MediaPoint(sz, sz * 0.16), true, false);
                ctx.LineTo(new MediaPoint(sz * 0.78, sz * 0.62), true, false);
                ctx.LineTo(new MediaPoint(sz * 0.22, sz * 0.62), true, false);
            }
            boat.Freeze();
            ing.Children.Add(new MediaPath { Data = boat, Fill = gb, Stroke = new SolidColorBrush(MediaColor.FromArgb(165, 255, 248, 200)), StrokeThickness = 0.6 });

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.32);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            ing.RenderTransform = tg;

            double px = 12.0 + _rng.NextDouble() * Math.Max(20.0, w - 24.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.36;
            ing.Opacity = baseOp;
            FgCanvas.Children.Add(ing);

            ParticleNode p = new ParticleNode();
            p.Visual = ing; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(8.0 + _rng.NextDouble() * 9.0);
            p.DriftAmp = 5.0 + _rng.NextDouble() * 8.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (14.0 + _rng.NextDouble() * 18.0);
            p.Angle = -15.0 + _rng.NextDouble() * 30.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddLuckyCoinParticle(double w, double h)
        {
            // Ancient Chinese square-hole gold coin (方孔铜钱)
            double sz = 9.0 + _rng.NextDouble() * 4.0;
            Canvas coin = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            Ellipse outer = new Ellipse
            {
                Width = sz, Height = sz,
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 214, 96)),
                StrokeThickness = 1.6,
                Fill = new SolidColorBrush(MediaColor.FromArgb(75, 255, 208, 72))
            };
            Rectangle hole = new Rectangle
            {
                Width = sz * 0.32, Height = sz * 0.32,
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 232, 145)),
                StrokeThickness = 0.9
            };
            Canvas.SetLeft(hole, sz * 0.34); Canvas.SetTop(hole, sz * 0.34);
            coin.Children.Add(outer); coin.Children.Add(hole);

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            coin.RenderTransform = tg;

            double px = 12.0 + _rng.NextDouble() * Math.Max(20.0, w - 24.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.42 + _rng.NextDouble() * 0.36;
            coin.Opacity = baseOp;
            FgCanvas.Children.Add(coin);

            ParticleNode p = new ParticleNode();
            p.Visual = coin; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 11.0 + _rng.NextDouble() * 11.0;
            p.DriftAmp = 4.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 0.9 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (28.0 + _rng.NextDouble() * 34.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddRedLantern(double cx, double topY, int idx)
        {
            double haloSz = 48.0;
            Ellipse halo = new Ellipse { Width = haloSz, Height = haloSz, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(148, 255, 180, 62), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 240, 48, 48), 0.45));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 240, 48, 48), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - haloSz * 0.5); Canvas.SetTop(halo, topY - haloSz * 0.5 + 11.0);
            FgCanvas.Children.Add(halo);

            Canvas lantern = new Canvas { Width = 18, Height = 28, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 9, 0);
            lantern.RenderTransform = sway;

            Rectangle capTop = new Rectangle { Width = 7, Height = 2.2, RadiusX = 1, RadiusY = 1, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 212, 86)) };
            Canvas.SetLeft(capTop, 5.5); Canvas.SetTop(capTop, 2);
            lantern.Children.Add(capTop);

            Ellipse body = new Ellipse { Width = 14, Height = 12 };
            RadialGradientBrush bodyBrush = new RadialGradientBrush { Center = new MediaPoint(0.5, 0.5), GradientOrigin = new MediaPoint(0.5, 0.42) };
            bodyBrush.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 224, 118), 0.0));
            bodyBrush.GradientStops.Add(new GradientStop(MediaColor.FromRgb(242, 42, 46), 0.65));
            bodyBrush.GradientStops.Add(new GradientStop(MediaColor.FromRgb(166, 16, 22), 1.0));
            bodyBrush.Freeze();
            body.Fill = bodyBrush;
            body.Stroke = new SolidColorBrush(MediaColor.FromArgb(185, 255, 210, 92));
            body.StrokeThickness = 0.8;
            Canvas.SetLeft(body, 2); Canvas.SetTop(body, 4);
            lantern.Children.Add(body);

            Rectangle capBot = new Rectangle { Width = 6, Height = 2, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 212, 86)) };
            Canvas.SetLeft(capBot, 6); Canvas.SetTop(capBot, 15.5);
            lantern.Children.Add(capBot);

            Rectangle tassel = new Rectangle { Width = 1.6, Height = 7.5, RadiusX = 0.8, RadiusY = 0.8, Fill = new SolidColorBrush(MediaColor.FromArgb(225, 255, 198, 76)) };
            Canvas.SetLeft(tassel, 8.2); Canvas.SetTop(tassel, 17.5);
            lantern.Children.Add(tassel);

            Canvas.SetLeft(lantern, cx - 9.0); Canvas.SetTop(lantern, topY);
            FgCanvas.Children.Add(lantern);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.InnerGlow = body; node.Core = lantern; node.SwayTransform = sway;
            node.Phase = idx * 1.3 + _rng.NextDouble(); node.Speed = 1.45 + (idx % 3) * 0.35;
            node.BaseHaloOpacity = 0.74; node.SwayAmp = 4.8;
            _nodes.Add(node);
        }
    }
}
