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
        // ==================== 1. CHRISTMAS (圣诞节：松枝金铃、拐杖糖、圣诞礼盒、圣诞雪橇、六瓣枝晶雪花) ====================

        private void BuildChristmasScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(74, 255, 206, 110),
                MediaColor.FromArgb(26, 232, 82, 92),
                MediaColor.FromArgb(0, 20, 68, 52));

            // Bottom snowbank + mini wrapped gift boxes perched on the snow!
            if (!isFeathered)
            {
                double snowH = isTallBox ? 34.0 : 18.0;
                PathFigure snowFig = new PathFigure { StartPoint = new MediaPoint(0, h) };
                snowFig.Segments.Add(new LineSegment(new MediaPoint(0, h - snowH * 0.55), true));
                snowFig.Segments.Add(new BezierSegment(
                    new MediaPoint(w * 0.25, h - snowH * 1.10),
                    new MediaPoint(w * 0.48, h - snowH * 0.22),
                    new MediaPoint(w * 0.72, h - snowH * 0.85), true));
                snowFig.Segments.Add(new QuadraticBezierSegment(
                    new MediaPoint(w * 0.88, h - snowH * 1.05),
                    new MediaPoint(w, h - snowH * 0.50), true));
                snowFig.Segments.Add(new LineSegment(new MediaPoint(w, h), true));
                snowFig.IsClosed = true;
                PathGeometry snowGeo = new PathGeometry(); snowGeo.Figures.Add(snowFig); snowGeo.Freeze();
                LinearGradientBrush snowBrush = new LinearGradientBrush(MediaColor.FromArgb(66, 245, 252, 255), MediaColor.FromArgb(14, 210, 235, 255), 90);
                snowBrush.Freeze();
                BgCanvas.Children.Add(new MediaPath { Data = snowGeo, Fill = snowBrush, IsHitTestVisible = false });

                // Mini gift boxes sitting in lower corner snow
                AddChristmasGiftBox(BgCanvas, edgeInset + 10.0, h - 20.0, 15.0, 13.0, MediaColor.FromRgb(222, 46, 58), MediaColor.FromRgb(255, 216, 102));
                AddChristmasGiftBox(BgCanvas, edgeInset + 27.0, h - 16.0, 11.0, 10.0, MediaColor.FromRgb(56, 168, 112), MediaColor.FromRgb(255, 224, 132));
            }

            // Striped Candy Cane + Holly accent on edges
            AddCandyCane(BgCanvas, edgeInset + 4.0, isTallBox ? 34.0 : 14.0, -18.0);
            if (!isTallBox) AddCandyCane(BgCanvas, w - edgeInset - 18.0, 14.0, 18.0);

            // FileBox pine tree + star watermark
            if (isTallBox)
            {
                Canvas treeGroup = new Canvas { Width = 68, Height = 98, Opacity = 0.25, IsHitTestVisible = false };
                Ellipse treeAura = new Ellipse { Width = 80, Height = 90 };
                RadialGradientBrush auraBrush = new RadialGradientBrush();
                auraBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 214, 110), 0.0));
                auraBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 214, 110), 1.0));
                auraBrush.Freeze();
                treeAura.Fill = auraBrush;
                Canvas.SetLeft(treeAura, -6); Canvas.SetTop(treeAura, 2);
                treeGroup.Children.Add(treeAura);

                LinearGradientBrush pineGrad = new LinearGradientBrush(MediaColor.FromArgb(230, 125, 238, 178), MediaColor.FromArgb(180, 42, 138, 92), 90);
                pineGrad.Freeze();
                treeGroup.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(34, 48), new MediaPoint(6, 86), new MediaPoint(62, 86) }), Fill = pineGrad });
                treeGroup.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(34, 30), new MediaPoint(11, 64), new MediaPoint(57, 64) }), Fill = pineGrad });
                treeGroup.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(34, 14), new MediaPoint(17, 42), new MediaPoint(51, 42) }), Fill = pineGrad });
                treeGroup.Children.Add(new Polygon
                {
                    Points = new PointCollection(new MediaPoint[]
                    {
                        new MediaPoint(34, 2), new MediaPoint(36.5, 9.5), new MediaPoint(44, 12),
                        new MediaPoint(36.5, 14.5), new MediaPoint(34, 22), new MediaPoint(31.5, 14.5),
                        new MediaPoint(24, 12), new MediaPoint(31.5, 9.5)
                    }),
                    Fill = new SolidColorBrush(MediaColor.FromArgb(255, 255, 226, 122))
                });
                MediaColor[] ornColors = new MediaColor[] { MediaColor.FromRgb(255, 92, 104), MediaColor.FromRgb(255, 218, 108), MediaColor.FromRgb(126, 226, 255) };
                double[,] ornPts = new double[,] { { 30, 36 }, { 39, 46 }, { 25, 56 }, { 37, 62 }, { 44, 74 }, { 24, 76 } };
                for (int o = 0; o < 6; o++)
                {
                    Ellipse orn = new Ellipse { Width = 4.2, Height = 4.2, Fill = new SolidColorBrush(ornColors[o % ornColors.Length]) };
                    Canvas.SetLeft(orn, ornPts[o, 0]); Canvas.SetTop(orn, ornPts[o, 1]);
                    treeGroup.Children.Add(orn);
                }
                Canvas.SetLeft(treeGroup, w - 72.0); Canvas.SetTop(treeGroup, h - 104.0);
                BgCanvas.Children.Add(treeGroup);
                _watermarkGlow = treeGroup;
                _watermarkBaseOp = 0.25;
            }

            // Top pine-garland wire + swaying golden jingle bells & red ribbon bows + twinkling fairy lights
            double startX = edgeInset + 4.0;
            double endX = w - edgeInset - 4.0;
            double span = Math.Max(40.0, endX - startX);
            int swagCount = Math.Max(2, (int)Math.Round(span / 130.0));
            double swagW = span / swagCount;
            double baseTopY = isFeathered ? 7.0 : 2.0;
            double swagSag = isTallBox ? 11.0 : 9.0;

            PathFigure wireFig = new PathFigure { StartPoint = new MediaPoint(startX, baseTopY) };
            for (int s = 0; s < swagCount; s++)
            {
                double x0 = startX + s * swagW;
                double x1 = x0 + swagW;
                wireFig.Segments.Add(new QuadraticBezierSegment(new MediaPoint((x0 + x1) * 0.5, baseTopY + swagSag * 2.0), new MediaPoint(x1, baseTopY), true));
            }
            PathGeometry wireGeo = new PathGeometry(); wireGeo.Figures.Add(wireFig); wireGeo.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = wireGeo, Stroke = new SolidColorBrush(MediaColor.FromArgb(180, 36, 128, 78)), StrokeThickness = 2.4, IsHitTestVisible = false });

            // Swaying golden jingle bells + red ribbon bows at each swag peak!
            for (int s = 1; s < swagCount; s++)
            {
                AddJingleBellCluster(startX + s * swagW, baseTopY + 1.0, s);
            }

            MediaColor[] bulbColors = new MediaColor[]
            {
                MediaColor.FromRgb(255, 214, 102), MediaColor.FromRgb(255, 78, 92),
                MediaColor.FromRgb(74, 232, 162), MediaColor.FromRgb(126, 226, 255), MediaColor.FromRgb(255, 242, 204)
            };
            int bulbCount = Math.Max(5, (int)Math.Round(span / 46.0));
            for (int i = 0; i < bulbCount; i++)
            {
                double u = (i + 0.5) / bulbCount;
                double bx = startX + u * span;
                double localPos = (bx - startX) / swagW;
                double t = localPos - Math.Floor(localPos);
                double wireY = (1.0 - t) * (1.0 - t) * baseTopY + 2.0 * (1.0 - t) * t * (baseTopY + swagSag * 2.0) + t * t * baseTopY;
                AddFairyBulb(bx, wireY + 3.8, bulbColors[i % bulbColors.Length], i);
            }

            // Gliding Santa Sleigh silhouette in the upper starry sky!
            AddSantaSleighGlider(w, h);

            // Branched dendrite crystal snowflakes + bokeh snow + golden stardust
            int flakeCount = isTallBox ? 11 : Math.Max(9, (int)(w / 85.0));
            int bokehCount = isTallBox ? 10 : Math.Max(8, (int)(w / 95.0));
            int dustCount = isTallBox ? 8 : Math.Max(6, (int)(w / 130.0));
            for (int i = 0; i < bokehCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(230, 255, 255, 255), MediaColor.FromArgb(105, 225, 245, 255), false);
            for (int i = 0; i < flakeCount; i++)
                AddDendriteSnowflake(w, h);
            for (int i = 0; i < dustCount; i++)
                AddSparkleParticle(w, h, MediaColor.FromArgb(245, 255, 228, 138), true);
        }

        private void AddChristmasGiftBox(Canvas target, double x, double y, double bw, double bh, MediaColor boxColor, MediaColor ribColor)
        {
            Canvas g = new Canvas { Width = bw, Height = bh + 4, Opacity = 0.52, IsHitTestVisible = false };
            Rectangle box = new Rectangle { Width = bw, Height = bh, RadiusX = 1.8, RadiusY = 1.8, Fill = new SolidColorBrush(boxColor) };
            Canvas.SetTop(box, 3);
            g.Children.Add(box);
            Rectangle vRib = new Rectangle { Width = 2.6, Height = bh, Fill = new SolidColorBrush(ribColor) };
            Canvas.SetLeft(vRib, (bw - 2.6) * 0.5); Canvas.SetTop(vRib, 3);
            g.Children.Add(vRib);
            Rectangle hRib = new Rectangle { Width = bw, Height = 2.4, Fill = new SolidColorBrush(ribColor) };
            Canvas.SetTop(hRib, 3 + (bh - 2.4) * 0.5);
            g.Children.Add(hRib);
            Ellipse bowL = new Ellipse { Width = 4.5, Height = 3.2, Stroke = new SolidColorBrush(ribColor), StrokeThickness = 1.1 };
            Ellipse bowR = new Ellipse { Width = 4.5, Height = 3.2, Stroke = new SolidColorBrush(ribColor), StrokeThickness = 1.1 };
            Canvas.SetLeft(bowL, bw * 0.5 - 4.2); Canvas.SetTop(bowL, 0.2);
            Canvas.SetLeft(bowR, bw * 0.5 - 0.3); Canvas.SetTop(bowR, 0.2);
            g.Children.Add(bowL); g.Children.Add(bowR);
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddCandyCane(Canvas target, double x, double y, double tiltDeg)
        {
            Canvas c = new Canvas { Width = 14, Height = 24, Opacity = 0.58, IsHitTestVisible = false, RenderTransform = new RotateTransform(tiltDeg, 7, 12) };
            StreamGeometry caneGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = caneGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(9, 22), false, false);
                ctx.LineTo(new MediaPoint(9, 7), true, false);
                ctx.ArcTo(new MediaPoint(2, 7), new Size(3.5, 3.8), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            caneGeo.Freeze();
            c.Children.Add(new MediaPath { Data = caneGeo, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 250, 245)), StrokeThickness = 3.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new MediaPath { Data = caneGeo, Stroke = new SolidColorBrush(MediaColor.FromRgb(232, 46, 58)), StrokeThickness = 3.0, StrokeDashArray = new DoubleCollection(new double[] { 1.1, 1.3 }), StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat });
            Canvas.SetLeft(c, x); Canvas.SetTop(c, y);
            target.Children.Add(c);
        }

        private void AddJingleBellCluster(double cx, double topY, int idx)
        {
            Canvas g = new Canvas { Width = 18, Height = 20, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 9, 2);
            g.RenderTransform = sway;

            // Tiny crimson ribbon bow
            SolidColorBrush bowB = new SolidColorBrush(MediaColor.FromRgb(236, 52, 66));
            Polygon bowL = new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(9, 4), new MediaPoint(3, 1), new MediaPoint(3, 7) }), Fill = bowB };
            Polygon bowR = new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(9, 4), new MediaPoint(15, 1), new MediaPoint(15, 7) }), Fill = bowB };
            g.Children.Add(bowL); g.Children.Add(bowR);

            // Golden bell dome
            LinearGradientBrush bellGrad = new LinearGradientBrush(MediaColor.FromRgb(255, 240, 162), MediaColor.FromRgb(226, 170, 56), 60);
            bellGrad.Freeze();
            Polygon bell = new Polygon
            {
                Points = new PointCollection(new MediaPoint[] { new MediaPoint(9, 5), new MediaPoint(5, 13), new MediaPoint(3.5, 15.5), new MediaPoint(14.5, 15.5), new MediaPoint(13, 13) }),
                Fill = bellGrad
            };
            Ellipse clapper = new Ellipse { Width = 3, Height = 3, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 232, 136)) };
            Canvas.SetLeft(clapper, 7.5); Canvas.SetTop(clapper, 15);
            g.Children.Add(bell); g.Children.Add(clapper);

            Canvas.SetLeft(g, cx - 9.0); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Core = g; node.SwayTransform = sway; node.SwayAmp = 6.5;
            node.Phase = idx * 1.4; node.Speed = 1.6;
            _nodes.Add(node);
        }

        private void AddSantaSleighGlider(double w, double h)
        {
            Canvas sl = new Canvas { Width = 34, Height = 14, Opacity = 0.36, IsHitTestVisible = false };
            SolidColorBrush goldSil = new SolidColorBrush(MediaColor.FromArgb(215, 255, 234, 168));
            goldSil.Freeze();

            // Sleigh runner + body
            StreamGeometry sleighGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = sleighGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(2, 11), false, false);
                ctx.LineTo(new MediaPoint(14, 11), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(16, 11), new MediaPoint(17, 9), true, false);
                ctx.BeginFigure(new MediaPoint(3, 9), true, true);
                ctx.LineTo(new MediaPoint(4, 5), true, false);
                ctx.LineTo(new MediaPoint(12, 6), true, false);
                ctx.LineTo(new MediaPoint(14, 9), true, false);
            }
            sleighGeo.Freeze();
            sl.Children.Add(new MediaPath { Data = sleighGeo, Stroke = goldSil, Fill = goldSil, StrokeThickness = 1.0 });

            // Reins + tiny reindeer silhouette + glowing red Rudolph nose!
            sl.Children.Add(new Line { X1 = 14, Y1 = 7, X2 = 25, Y2 = 6, Stroke = goldSil, StrokeThickness = 0.6 });
            Ellipse deer = new Ellipse { Width = 6, Height = 3.2, Fill = goldSil };
            Canvas.SetLeft(deer, 23); Canvas.SetTop(deer, 5);
            Ellipse nose = new Ellipse { Width = 2.4, Height = 2.4, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 72, 78)) };
            Canvas.SetLeft(nose, 29.2); Canvas.SetTop(nose, 4.4);
            sl.Children.Add(deer); sl.Children.Add(nose);

            TranslateTransform tf = new TranslateTransform();
            sl.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 18.0 + _rng.NextDouble() * Math.Min(36.0, h * 0.25);
            tf.X = sx; tf.Y = sy;
            BgCanvas.Children.Add(sl);

            ParticleNode p = new ParticleNode();
            p.Visual = sl; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = 22.0; p.DriftAmp = 3.5; p.DriftFreq = 1.6; p.DriftPhase = 0.5;
            p.BaseOpacity = 0.40; p.Kind = 4;
            _particles.Add(p);
        }

        private void AddDendriteSnowflake(double w, double h)
        {
            double sz = 7.5 + _rng.NextDouble() * 6.5;
            double c = sz * 0.5;
            double r = sz * 0.45;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                for (int i = 0; i < 6; i++)
                {
                    double ang = i * Math.PI / 3.0;
                    double ex = c + Math.Cos(ang) * r;
                    double ey = c + Math.Sin(ang) * r;
                    ctx.BeginFigure(new MediaPoint(c, c), false, false);
                    ctx.LineTo(new MediaPoint(ex, ey), true, false);
                    // Mini side crystal branches at 62% along each arm
                    double bx = c + Math.Cos(ang) * (r * 0.60);
                    double by = c + Math.Sin(ang) * (r * 0.60);
                    double br = r * 0.28;
                    ctx.BeginFigure(new MediaPoint(bx, by), false, false);
                    ctx.LineTo(new MediaPoint(bx + Math.Cos(ang + 0.72) * br, by + Math.Sin(ang + 0.72) * br), true, false);
                    ctx.BeginFigure(new MediaPoint(bx, by), false, false);
                    ctx.LineTo(new MediaPoint(bx + Math.Cos(ang - 0.72) * br, by + Math.Sin(ang - 0.72) * br), true, false);
                }
            }
            geo.Freeze();

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, c, c);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            MediaPath flake = new MediaPath
            {
                Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(235, 255, 255, 255)),
                StrokeThickness = 0.95, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Width = sz, Height = sz, IsHitTestVisible = false, RenderTransform = tg
            };
            double px = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.50 + _rng.NextDouble() * 0.38;
            flake.Opacity = baseOp;
            FgCanvas.Children.Add(flake);

            ParticleNode p = new ParticleNode();
            p.Visual = flake; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 13.0 + _rng.NextDouble() * 14.0;
            p.DriftAmp = 6.0 + _rng.NextDouble() * 10.0;
            p.DriftFreq = 0.75 + _rng.NextDouble() * 0.85;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (16.0 + _rng.NextDouble() * 26.0);
            p.Angle = _rng.NextDouble() * 360.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }
    }
}
