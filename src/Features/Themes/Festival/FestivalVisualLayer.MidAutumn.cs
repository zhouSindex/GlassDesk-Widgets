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
        // ==================== 6. MID-AUTUMN (中秋节：玉兔满月、流动月云、金桂枝、孔明灯、玉兔小花灯、四瓣金桂) ====================

        private void BuildMidAutumnScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(84, 255, 224, 134),
                MediaColor.FromArgb(30, 120, 168, 228),
                MediaColor.FromArgb(0, 18, 38, 72));

            // Glowing Full Golden Moon with Jade Rabbit silhouette (玉兔望月)!
            double moonSz = isTallBox ? 68.0 : 44.0;
            Canvas moonGroup = new Canvas { Width = moonSz + 30, Height = moonSz + 30, Opacity = isTallBox ? 0.38 : 0.30, IsHitTestVisible = false };
            Ellipse moonHalo = new Ellipse { Width = moonSz + 30, Height = moonSz + 30 };
            RadialGradientBrush mhb = new RadialGradientBrush();
            mhb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 228, 136), 0.0));
            mhb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(55, 255, 214, 108), 0.55));
            mhb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 214, 108), 1.0));
            mhb.Freeze();
            moonHalo.Fill = mhb;
            moonGroup.Children.Add(moonHalo);

            Ellipse moonDisc = new Ellipse { Width = moonSz, Height = moonSz };
            RadialGradientBrush mdb = new RadialGradientBrush { Center = new MediaPoint(0.4, 0.38), GradientOrigin = new MediaPoint(0.35, 0.35) };
            mdb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 252, 224), 0.0));
            mdb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(252, 216, 118), 0.85));
            mdb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(236, 186, 86), 1.0));
            mdb.Freeze();
            moonDisc.Fill = mdb;
            Canvas.SetLeft(moonDisc, 15); Canvas.SetTop(moonDisc, 15);
            moonGroup.Children.Add(moonDisc);

            // Jade Rabbit silhouette inside the moon!
            Canvas rabbit = CreateJadeRabbitSilhouette(moonSz * 0.44, MediaColor.FromArgb(155, 62, 74, 112));
            Canvas.SetLeft(rabbit, 15 + moonSz * 0.28);
            Canvas.SetTop(rabbit, 15 + moonSz * 0.36);
            moonGroup.Children.Add(rabbit);

            Canvas.SetLeft(moonGroup, isTallBox ? (w - moonSz - 34.0) : (w - edgeInset - moonSz - 28.0));
            Canvas.SetTop(moonGroup, isTallBox ? 32.0 : 4.0);
            BgCanvas.Children.Add(moonGroup);
            _watermarkGlow = moonGroup;
            _watermarkBaseOp = isTallBox ? 0.38 : 0.30;

            // Golden Osmanthus corner branch (金桂花枝)
            AddOsmanthusCornerBranch(BgCanvas, edgeInset + 4.0, isTallBox ? 36.0 : 10.0);

            // Drifting translucent moonlight cloud wisps gliding slowly across the sky!
            for (int i = 0; i < (isTallBox ? 3 : 4); i++) AddMoonCloudGlider(w, h);

            // Twinkling moonlight stars across upper canopy
            int starCount = Math.Max(6, (int)(w / 68.0));
            for (int i = 0; i < starCount; i++)
            {
                double sx = edgeInset + 14.0 + ((i + 0.5) / starCount) * Math.Max(30.0, w - edgeInset * 2.0 - 28.0);
                double sy = (isFeathered ? 12.0 : 6.0) + ((i % 3) * 5.0);
                AddFairyBulb(sx, sy, (i % 2 == 0) ? MediaColor.FromRgb(255, 232, 156) : MediaColor.FromRgb(210, 234, 255), i);
            }

            // Rising glowing Kongming Sky Lanterns (孔明灯)
            int lanternCount = isTallBox ? 6 : Math.Max(5, (int)(w / 145.0));
            for (int i = 0; i < lanternCount; i++) AddSkyLanternParticle(w, h);

            // Authentic 4-petal Golden Osmanthus flowers (四瓣金桂) drifting gently!
            int osmCount = isTallBox ? 11 : Math.Max(9, (int)(w / 95.0));
            for (int i = 0; i < osmCount; i++) AddOsmanthusFlowerParticle(w, h);
        }

        private static Canvas CreateJadeRabbitSilhouette(double sz, MediaColor color)
        {
            Canvas r = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            SolidColorBrush b = new SolidColorBrush(color); b.Freeze();
            // Sitting bunny body, head, two long ears & fluffy tail
            Ellipse body = new Ellipse { Width = sz * 0.56, Height = sz * 0.48, Fill = b };
            Canvas.SetLeft(body, sz * 0.24); Canvas.SetTop(body, sz * 0.44);
            Ellipse head = new Ellipse { Width = sz * 0.34, Height = sz * 0.32, Fill = b };
            Canvas.SetLeft(head, sz * 0.16); Canvas.SetTop(head, sz * 0.26);
            Ellipse ear1 = new Ellipse { Width = sz * 0.13, Height = sz * 0.36, Fill = b, RenderTransform = new RotateTransform(-16, sz * 0.06, sz * 0.34) };
            Ellipse ear2 = new Ellipse { Width = sz * 0.13, Height = sz * 0.34, Fill = b, RenderTransform = new RotateTransform(10, sz * 0.06, sz * 0.32) };
            Canvas.SetLeft(ear1, sz * 0.24); Canvas.SetTop(ear1, sz * 0.02);
            Canvas.SetLeft(ear2, sz * 0.34); Canvas.SetTop(ear2, sz * 0.05);
            Ellipse tail = new Ellipse { Width = sz * 0.18, Height = sz * 0.18, Fill = b };
            Canvas.SetLeft(tail, sz * 0.72); Canvas.SetTop(tail, sz * 0.64);
            r.Children.Add(body); r.Children.Add(head); r.Children.Add(ear1); r.Children.Add(ear2); r.Children.Add(tail);
            return r;
        }

        private static void AddOsmanthusCornerBranch(Canvas target, double x, double y)
        {
            Canvas g = new Canvas { Width = 66, Height = 30, Opacity = 0.62, IsHitTestVisible = false };
            PathFigure bf = new PathFigure { StartPoint = new MediaPoint(0, 6) };
            bf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(28, 18), new MediaPoint(60, 12), true));
            PathGeometry bg = new PathGeometry(); bg.Figures.Add(bf); bg.Freeze();
            g.Children.Add(new MediaPath { Data = bg, Stroke = new SolidColorBrush(MediaColor.FromRgb(124, 96, 58)), StrokeThickness = 1.6 });

            SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 212, 86));
            double[,] pts = new double[,] { { 14, 10 }, { 19, 13 }, { 30, 14 }, { 36, 17 }, { 48, 13 }, { 54, 11 } };
            for (int i = 0; i < 6; i++)
            {
                Ellipse fl = new Ellipse { Width = 4.2, Height = 4.2, Fill = goldB };
                Canvas.SetLeft(fl, pts[i, 0]); Canvas.SetTop(fl, pts[i, 1]);
                g.Children.Add(fl);
            }
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddMoonCloudGlider(double w, double h)
        {
            double cw = 44.0 + _rng.NextDouble() * 28.0;
            Canvas cl = new Canvas { Width = cw, Height = 16, IsHitTestVisible = false };
            LinearGradientBrush cb = new LinearGradientBrush(MediaColor.FromArgb(110, 232, 240, 255), MediaColor.FromArgb(20, 180, 206, 255), 90);
            cb.Freeze();
            Ellipse c1 = new Ellipse { Width = cw * 0.52, Height = 11, Fill = cb };
            Ellipse c2 = new Ellipse { Width = cw * 0.46, Height = 13, Fill = cb };
            Ellipse c3 = new Ellipse { Width = cw * 0.42, Height = 9, Fill = cb };
            Canvas.SetLeft(c1, 0); Canvas.SetTop(c1, 4);
            Canvas.SetLeft(c2, cw * 0.28); Canvas.SetTop(c2, 1);
            Canvas.SetLeft(c3, cw * 0.56); Canvas.SetTop(c3, 5);
            cl.Children.Add(c1); cl.Children.Add(c2); cl.Children.Add(c3);

            TranslateTransform tf = new TranslateTransform();
            cl.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 14.0 + _rng.NextDouble() * Math.Min(70.0, h * 0.45);
            tf.X = sx; tf.Y = sy;
            double baseOp = 0.35 + _rng.NextDouble() * 0.25;
            cl.Opacity = baseOp;
            BgCanvas.Children.Add(cl);

            ParticleNode p = new ParticleNode();
            p.Visual = cl; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = 7.0 + _rng.NextDouble() * 7.0; p.DriftAmp = 1.5; p.DriftFreq = 0.5; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 4;
            _particles.Add(p);
        }

        private void AddOsmanthusFlowerParticle(double w, double h)
        {
            double sz = 6.5 + _rng.NextDouble() * 3.5;
            Canvas fl = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            SolidColorBrush gb = new SolidColorBrush(MediaColor.FromArgb(235, 255, 214, 92)); gb.Freeze();
            double c = sz * 0.5;
            for (int i = 0; i < 4; i++)
            {
                Ellipse pet = new Ellipse { Width = sz * 0.36, Height = sz * 0.48, Fill = gb, RenderTransform = new RotateTransform(i * 90.0, sz * 0.18, sz * 0.46) };
                Canvas.SetLeft(pet, c - sz * 0.18); Canvas.SetTop(pet, c - sz * 0.46);
                fl.Children.Add(pet);
            }
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, c, c);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            fl.RenderTransform = tg;

            double px = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.48 + _rng.NextDouble() * 0.38;
            fl.Opacity = baseOp;
            FgCanvas.Children.Add(fl);

            ParticleNode p = new ParticleNode();
            p.Visual = fl; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vx = 6.0 + _rng.NextDouble() * 8.0; p.Vy = 10.0 + _rng.NextDouble() * 10.0;
            p.DriftAmp = 6.0 + _rng.NextDouble() * 8.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (24.0 + _rng.NextDouble() * 32.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddSkyLanternParticle(double w, double h)
        {
            double scale = 0.72 + _rng.NextDouble() * 0.45;
            double lw = 14.0 * scale;
            double lh = 18.0 * scale;
            Canvas sky = new Canvas { Width = lw + 16, Height = lh + 16, IsHitTestVisible = false };

            Ellipse glow = new Ellipse { Width = lw + 16, Height = lh + 16 };
            RadialGradientBrush gb = new RadialGradientBrush();
            gb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 198, 84), 0.0));
            gb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 164, 52), 1.0));
            gb.Freeze();
            glow.Fill = gb;
            sky.Children.Add(glow);

            Border body = new Border
            {
                Width = lw, Height = lh,
                CornerRadius = new CornerRadius(lw * 0.42, lw * 0.42, 2, 2),
                Background = new LinearGradientBrush(MediaColor.FromArgb(220, 255, 186, 78), MediaColor.FromArgb(245, 255, 240, 170), 90),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(170, 255, 212, 112)), BorderThickness = new Thickness(0.8)
            };
            Canvas.SetLeft(body, 8); Canvas.SetTop(body, 8);
            sky.Children.Add(body);

            TranslateTransform tf = new TranslateTransform();
            sky.RenderTransform = tf;
            double bx = 14.0 + _rng.NextDouble() * Math.Max(20.0, w - 40.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.56 + _rng.NextDouble() * 0.34;
            sky.Opacity = baseOp;
            FgCanvas.Children.Add(sky);

            ParticleNode p = new ParticleNode();
            p.Visual = sky; p.Translate = tf; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = -(7.0 + _rng.NextDouble() * 7.5);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 9.0; p.DriftFreq = 0.65 + _rng.NextDouble() * 0.55; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 1;
            _particles.Add(p);
        }
    }
}
