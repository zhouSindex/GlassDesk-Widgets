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
        // ==================== 7. HALLOWEEN (万圣节：双角蛛网+悬丝小蜘蛛、飘浮萌幽灵、女巫帽南瓜灯、蝙蝠群、玉米糖) ====================

        private void BuildHalloweenScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(80, 255, 138, 36),
                MediaColor.FromArgb(38, 152, 74, 246),
                MediaColor.FromArgb(0, 42, 20, 70));

            // Dual corner spiderwebs + bobbing little spider on a silk thread!
            if (!isFeathered)
            {
                AddCobwebCorner(BgCanvas, 0, 0, isTallBox ? 52.0 : 36.0, false);
                AddCobwebCorner(BgCanvas, w - (isTallBox ? 52.0 : 36.0), 0, isTallBox ? 52.0 : 36.0, true);
            }
            AddDanglingSpider(edgeInset + 22.0, isFeathered ? 8.0 : 2.0);

            // Jack-o'-Lantern wearing a pointed Witch Hat (戴女巫帽的南瓜灯) on FileBox!
            if (isTallBox)
            {
                Canvas pump = new Canvas { Width = 78, Height = 86, Opacity = 0.26, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 88, Height = 88 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 142, 34), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 142, 34), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -5); Canvas.SetTop(aura, 2);
                pump.Children.Add(aura);

                // Pointed Witch Hat perched on the pumpkin!
                Polygon hatCone = new Polygon
                {
                    Points = new PointCollection(new MediaPoint[] { new MediaPoint(44, 2), new MediaPoint(22, 28), new MediaPoint(56, 28) }),
                    Fill = new SolidColorBrush(MediaColor.FromRgb(48, 22, 78))
                };
                Ellipse hatBrim = new Ellipse { Width = 54, Height = 10, Fill = new SolidColorBrush(MediaColor.FromRgb(64, 30, 102)) };
                Canvas.SetLeft(hatBrim, 12); Canvas.SetTop(hatBrim, 23);
                Rectangle hatBand = new Rectangle { Width = 28, Height = 3.5, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 152, 42)) };
                Canvas.SetLeft(hatBand, 25); Canvas.SetTop(hatBand, 23);
                pump.Children.Add(hatBrim); pump.Children.Add(hatCone); pump.Children.Add(hatBand);

                Ellipse body = new Ellipse { Width = 54, Height = 42, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 132, 28)) };
                Canvas.SetLeft(body, 12); Canvas.SetTop(body, 30);
                pump.Children.Add(body);

                SolidColorBrush glowEye = new SolidColorBrush(MediaColor.FromRgb(255, 242, 150));
                pump.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(25, 46), new MediaPoint(30, 39), new MediaPoint(34, 46) }), Fill = glowEye });
                pump.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(44, 46), new MediaPoint(48, 39), new MediaPoint(53, 46) }), Fill = glowEye });
                pump.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(25, 54), new MediaPoint(33, 60), new MediaPoint(39, 57), new MediaPoint(45, 60), new MediaPoint(53, 54), new MediaPoint(47, 64), new MediaPoint(31, 64) }), Fill = glowEye });

                Canvas.SetLeft(pump, w - 82.0); Canvas.SetTop(pump, h - 90.0);
                BgCanvas.Children.Add(pump);
                _watermarkGlow = pump;
                _watermarkBaseOp = 0.26;
            }

            // Flickering spooky mini pumpkin & mystic lights
            MediaColor[] spookyCols = new MediaColor[] { MediaColor.FromRgb(255, 142, 34), MediaColor.FromRgb(184, 106, 255), MediaColor.FromRgb(82, 238, 152) };
            int lightCount = Math.Max(4, (int)((w - edgeInset * 2) / 72.0));
            for (int i = 0; i < lightCount; i++)
            {
                double lx = edgeInset + 20.0 + ((i + 0.5) / lightCount) * Math.Max(40.0, w - edgeInset * 2.0 - 40.0);
                AddFairyBulb(lx, (isFeathered ? 10.0 : 5.0) + ((i % 2) * 4.0), spookyCols[i % spookyCols.Length], i);
            }

            // Cute glowing translucent Ghosts floating upward (飘浮小幽灵)!
            int ghostCount = isTallBox ? 4 : Math.Max(4, (int)(w / 195.0));
            for (int i = 0; i < ghostCount; i++) AddCuteGhostParticle(w, h);

            // Floating Candy Corns (万圣三色玉米糖)!
            int candyCount = isTallBox ? 5 : Math.Max(4, (int)(w / 190.0));
            for (int i = 0; i < candyCount; i++) AddCandyCornParticle(w, h);

            // Gliding Bats across the night sky
            int batCount = isTallBox ? 4 : Math.Max(4, (int)(w / 185.0));
            for (int i = 0; i < batCount; i++) AddBatGliderParticle(w, h);

            // Mystic Wisps
            int wispCount = isTallBox ? 7 : Math.Max(6, (int)(w / 130.0));
            for (int i = 0; i < wispCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(235, 218, 166, 255), MediaColor.FromArgb(135, 158, 76, 245), true);
        }

        private void AddDanglingSpider(double cx, double topY)
        {
            Canvas g = new Canvas { Width = 14, Height = 30, Opacity = 0.72, IsHitTestVisible = false };
            TranslateTransform bob = new TranslateTransform(0, 0);
            g.RenderTransform = bob;

            SolidColorBrush webB = new SolidColorBrush(MediaColor.FromArgb(145, 232, 214, 255));
            SolidColorBrush spB = new SolidColorBrush(MediaColor.FromRgb(28, 14, 42));
            g.Children.Add(new Line { X1 = 7, Y1 = -12, X2 = 7, Y2 = 17, Stroke = webB, StrokeThickness = 0.7 });
            Ellipse body = new Ellipse { Width = 6.5, Height = 6.5, Fill = spB, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 156, 52)), StrokeThickness = 0.6 };
            Canvas.SetLeft(body, 3.75); Canvas.SetTop(body, 16);
            g.Children.Add(body);
            // Tiny spider legs
            for (int i = -1; i <= 1; i++)
            {
                g.Children.Add(new Line { X1 = 4, Y1 = 19 + i * 1.5, X2 = 0.5, Y2 = 17.5 + i * 2.5, Stroke = spB, StrokeThickness = 0.8 });
                g.Children.Add(new Line { X1 = 10, Y1 = 19 + i * 1.5, X2 = 13.5, Y2 = 17.5 + i * 2.5, Stroke = spB, StrokeThickness = 0.8 });
            }
            Canvas.SetLeft(g, cx); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Core = g; node.BobTransform = bob; node.BobAmp = 6.0;
            node.Phase = 0.4; node.Speed = 1.25;
            _nodes.Add(node);
        }

        private void AddCuteGhostParticle(double w, double h)
        {
            double sz = 13.0 + _rng.NextDouble() * 5.0;
            double s = sz / 16.0;
            Canvas gh = new Canvas { Width = sz, Height = sz * 1.15, IsHitTestVisible = false };

            StreamGeometry bodyGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = bodyGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(2 * s, 15 * s), true, true);
                ctx.LineTo(new MediaPoint(2 * s, 7 * s), true, false);
                ctx.ArcTo(new MediaPoint(14 * s, 7 * s), new Size(6 * s, 6 * s), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new MediaPoint(14 * s, 15 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(11 * s, 13 * s), new MediaPoint(8 * s, 15 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(5 * s, 13 * s), new MediaPoint(2 * s, 15 * s), true, false);
            }
            bodyGeo.Freeze();
            gh.Children.Add(new MediaPath { Data = bodyGeo, Fill = new SolidColorBrush(MediaColor.FromArgb(205, 244, 236, 255)) });
            Ellipse e1 = new Ellipse { Width = 2.0 * s, Height = 2.4 * s, Fill = new SolidColorBrush(MediaColor.FromRgb(42, 18, 66)) };
            Ellipse e2 = new Ellipse { Width = 2.0 * s, Height = 2.4 * s, Fill = new SolidColorBrush(MediaColor.FromRgb(42, 18, 66)) };
            Canvas.SetLeft(e1, 5.2 * s); Canvas.SetTop(e1, 5.8 * s);
            Canvas.SetLeft(e2, 8.8 * s); Canvas.SetTop(e2, 5.8 * s);
            gh.Children.Add(e1); gh.Children.Add(e2);

            TranslateTransform tf = new TranslateTransform();
            gh.RenderTransform = tf;
            double px = 14.0 + _rng.NextDouble() * Math.Max(20.0, w - 28.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.48 + _rng.NextDouble() * 0.34;
            gh.Opacity = baseOp;
            FgCanvas.Children.Add(gh);

            ParticleNode p = new ParticleNode();
            p.Visual = gh; p.Translate = tf; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(8.0 + _rng.NextDouble() * 8.0);
            p.DriftAmp = 8.0 + _rng.NextDouble() * 10.0; p.DriftFreq = 1.0 + _rng.NextDouble() * 0.8; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 1;
            _particles.Add(p);
        }

        private void AddCandyCornParticle(double w, double h)
        {
            double sz = 9.0 + _rng.NextDouble() * 3.5;
            Polygon cc = new Polygon
            {
                Points = new PointCollection(new MediaPoint[] { new MediaPoint(sz * 0.5, 0), new MediaPoint(0, sz), new MediaPoint(sz, sz) }),
                IsHitTestVisible = false
            };
            LinearGradientBrush cb = new LinearGradientBrush { StartPoint = new MediaPoint(0.5, 0), EndPoint = new MediaPoint(0.5, 1) };
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 250, 240), 0.0));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 250, 240), 0.30));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 146, 32), 0.34));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 146, 32), 0.68));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 218, 62), 0.72));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 218, 62), 1.0));
            cb.Freeze();
            cc.Fill = cb;

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            cc.RenderTransform = tg;

            double px = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.34;
            cc.Opacity = baseOp;
            FgCanvas.Children.Add(cc);

            ParticleNode p = new ParticleNode();
            p.Visual = cc; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 11.0 + _rng.NextDouble() * 11.0;
            p.DriftAmp = 5.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (26.0 + _rng.NextDouble() * 34.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private static void AddCobwebCorner(Canvas target, double x, double y, double sz, bool mirror)
        {
            Canvas g = new Canvas { Width = sz, Height = sz, Opacity = 0.50, IsHitTestVisible = false };
            if (mirror) g.RenderTransform = new ScaleTransform(-1, 1, sz * 0.5, sz * 0.5);
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                for (int i = 0; i < 4; i++)
                {
                    double ang = (i * 0.25 + 0.08) * Math.PI * 0.5;
                    ctx.BeginFigure(new MediaPoint(0, 0), false, false);
                    ctx.LineTo(new MediaPoint(Math.Cos(ang) * sz, Math.Sin(ang) * sz), true, false);
                }
                for (int r = 1; r <= 3; r++)
                {
                    double rad = sz * (r / 3.4);
                    ctx.BeginFigure(new MediaPoint(rad, 0), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(rad * 0.65, rad * 0.65), new MediaPoint(0, rad), true, false);
                }
            }
            geo.Freeze();
            g.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(135, 232, 214, 255)), StrokeThickness = 0.9 });
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddBatGliderParticle(double w, double h)
        {
            double sz = 11.0 + _rng.NextDouble() * 5.0;
            double s = sz / 20.0;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(10 * s, 9 * s), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(5 * s, 2 * s), new MediaPoint(0, 7 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(4 * s, 9 * s), new MediaPoint(6 * s, 12 * s), true, false);
                ctx.LineTo(new MediaPoint(10 * s, 10.5 * s), true, false);
                ctx.LineTo(new MediaPoint(14 * s, 12 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(16 * s, 9 * s), new MediaPoint(20 * s, 7 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(15 * s, 2 * s), new MediaPoint(10 * s, 9 * s), true, false);
            }
            geo.Freeze();
            MediaPath bat = new MediaPath
            {
                Data = geo, Fill = new SolidColorBrush(MediaColor.FromArgb(195, 26, 12, 42)),
                Stroke = new SolidColorBrush(MediaColor.FromArgb(145, 255, 168, 72)), StrokeThickness = 0.6,
                Width = sz, Height = sz * 0.7, IsHitTestVisible = false
            };

            TranslateTransform tf = new TranslateTransform();
            bat.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 14.0 + _rng.NextDouble() * Math.Max(18.0, h * 0.55);
            tf.X = sx; tf.Y = sy;
            double baseOp = 0.58 + _rng.NextDouble() * 0.30;
            bat.Opacity = baseOp;
            FgCanvas.Children.Add(bat);

            ParticleNode p = new ParticleNode();
            p.Visual = bat; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (18.0 + _rng.NextDouble() * 18.0);
            p.DriftAmp = 5.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 2.6 + _rng.NextDouble() * 1.4; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 4;
            _particles.Add(p);
        }
    }
}
