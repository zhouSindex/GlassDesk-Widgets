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
        // ==================== 3. NEW YEAR (元旦跨年：庆典三角彩旗、动态午夜指针时钟、彩带纸屑、香槟杯流光、烟花) ====================

        private void BuildNewYearScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(80, 255, 224, 138),
                MediaColor.FromArgb(32, 118, 148, 255),
                MediaColor.FromArgb(0, 20, 30, 70));

            // Animated Midnight Gala Clockface (跨年指针时钟) on FileBox!
            if (isTallBox)
            {
                Canvas clk = new Canvas { Width = 74, Height = 74, Opacity = 0.26, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 84, Height = 84 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(140, 255, 224, 128), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 224, 128), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -5); Canvas.SetTop(aura, -5);
                clk.Children.Add(aura);

                SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 226, 138));
                Ellipse rim = new Ellipse { Width = 62, Height = 62, Stroke = goldB, StrokeThickness = 1.8 };
                Canvas.SetLeft(rim, 6); Canvas.SetTop(rim, 6);
                clk.Children.Add(rim);

                // 12 clock hour tick marks
                for (int t = 0; t < 12; t++)
                {
                    double ang = t * (Math.PI * 2.0 / 12.0);
                    double r0 = (t % 3 == 0) ? 23.0 : 25.5;
                    clk.Children.Add(new Line
                    {
                        X1 = 37 + Math.Cos(ang) * r0, Y1 = 37 + Math.Sin(ang) * r0,
                        X2 = 37 + Math.Cos(ang) * 28.5, Y2 = 37 + Math.Sin(ang) * 28.5,
                        Stroke = goldB, StrokeThickness = (t % 3 == 0) ? 1.8 : 1.0
                    });
                }

                // Hour hand near 12, animated minute & sweeping golden second hand!
                clk.Children.Add(new Line { X1 = 37, Y1 = 37, X2 = 37, Y2 = 21, Stroke = goldB, StrokeThickness = 2.2, StrokeEndLineCap = PenLineCap.Round });
                _clockMinHand = new RotateTransform(-12, 37, 37);
                clk.Children.Add(new Line { X1 = 37, Y1 = 37, X2 = 37, Y2 = 14, Stroke = goldB, StrokeThickness = 1.6, StrokeEndLineCap = PenLineCap.Round, RenderTransform = _clockMinHand });
                _clockSecHand = new RotateTransform(0, 37, 37);
                clk.Children.Add(new Line { X1 = 37, Y1 = 39, X2 = 37, Y2 = 12, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 138, 182)), StrokeThickness = 1.1, RenderTransform = _clockSecHand });
                Ellipse pin = new Ellipse { Width = 5, Height = 5, Fill = goldB };
                Canvas.SetLeft(pin, 34.5); Canvas.SetTop(pin, 34.5);
                clk.Children.Add(pin);

                Canvas.SetLeft(clk, w - 82.0); Canvas.SetTop(clk, h - 84.0);
                BgCanvas.Children.Add(clk);
                _watermarkGlow = clk;
                _watermarkBaseOp = 0.26;
            }

            // Gala Celebration Bunting Pennants (三角星光彩旗) draped across the top!
            double startX = edgeInset + 4.0;
            double endX = w - edgeInset - 4.0;
            double span = Math.Max(60.0, endX - startX);
            double topY = isFeathered ? 7.0 : 2.0;
            double sag = isTallBox ? 10.0 : 8.0;

            PathFigure cord = new PathFigure { StartPoint = new MediaPoint(startX, topY) };
            cord.Segments.Add(new QuadraticBezierSegment(new MediaPoint((startX + endX) * 0.5, topY + sag * 2.0), new MediaPoint(endX, topY), true));
            PathGeometry cg = new PathGeometry(); cg.Figures.Add(cord); cg.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = cg, Stroke = new SolidColorBrush(MediaColor.FromArgb(170, 255, 224, 132)), StrokeThickness = 1.1, IsHitTestVisible = false });

            MediaColor[] flagCols = new MediaColor[]
            {
                MediaColor.FromArgb(195, 255, 214, 96),
                MediaColor.FromArgb(185, 245, 248, 255),
                MediaColor.FromArgb(190, 255, 142, 186),
                MediaColor.FromArgb(190, 118, 214, 255)
            };
            int flagCount = Math.Max(6, (int)Math.Round(span / 26.0));
            for (int i = 0; i < flagCount; i++)
            {
                double u0 = (double)i / flagCount;
                double u1 = (double)(i + 1) / flagCount;
                double um = (u0 + u1) * 0.5;
                double x0 = startX + u0 * span;
                double x1 = startX + u1 * span;
                double xm = startX + um * span;
                double y0 = (1 - u0) * (1 - u0) * topY + 2 * (1 - u0) * u0 * (topY + sag * 2.0) + u0 * u0 * topY;
                double y1 = (1 - u1) * (1 - u1) * topY + 2 * (1 - u1) * u1 * (topY + sag * 2.0) + u1 * u1 * topY;
                double ym = (y0 + y1) * 0.5 + 10.5;

                Polygon flag = new Polygon
                {
                    Points = new PointCollection(new MediaPoint[] { new MediaPoint(x0 + 1.5, y0), new MediaPoint(x1 - 1.5, y1), new MediaPoint(xm, ym) }),
                    Fill = new SolidColorBrush(flagCols[i % flagCols.Length]),
                    Stroke = new SolidColorBrush(MediaColor.FromArgb(130, 255, 248, 220)),
                    StrokeThickness = 0.5,
                    IsHitTestVisible = false
                };
                FgCanvas.Children.Add(flag);

                if (i % 2 == 0)
                {
                    AddFairyBulb(xm, y0 + 2.5, MediaColor.FromRgb(255, 228, 146), i);
                }
            }

            // Multi-color radial New Year Firework bursts!
            MediaColor[] fwColors = new MediaColor[] { MediaColor.FromRgb(255, 220, 108), MediaColor.FromRgb(255, 136, 188), MediaColor.FromRgb(126, 224, 255), MediaColor.FromRgb(255, 244, 186) };
            int fwCount = isTallBox ? 5 : Math.Max(5, (int)(w / 165.0));
            for (int i = 0; i < fwCount; i++) AddFireworkBurstParticle(w, h, fwColors[i % fwColors.Length]);

            // Fluttering multi-color Confetti Ribbons (飘落彩带纸屑)!
            int confCount = isTallBox ? 14 : Math.Max(12, (int)(w / 68.0));
            for (int i = 0; i < confCount; i++) AddConfettiRibbonParticle(w, h, fwColors[i % fwColors.Length]);

            // Rising Champagne Bubbles
            int bubCount = isTallBox ? 9 : Math.Max(8, (int)(w / 110.0));
            for (int i = 0; i < bubCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(235, 255, 246, 210), MediaColor.FromArgb(120, 255, 212, 108), true);
        }

        private void AddConfettiRibbonParticle(double w, double h, MediaColor color)
        {
            double rw = 5.5 + _rng.NextDouble() * 4.5;
            double rh = 2.4 + _rng.NextDouble() * 1.8;
            Rectangle ribbon = new Rectangle { Width = rw, Height = rh, RadiusX = 0.8, RadiusY = 0.8, Fill = new SolidColorBrush(color), IsHitTestVisible = false };
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, rw * 0.5, rh * 0.5);
            ScaleTransform sc = new ScaleTransform(1.0, 1.0, rw * 0.5, rh * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(sc); tg.Children.Add(rot); tg.Children.Add(tf);
            ribbon.RenderTransform = tg;

            double px = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.55 + _rng.NextDouble() * 0.38;
            ribbon.Opacity = baseOp;
            FgCanvas.Children.Add(ribbon);

            ParticleNode p = new ParticleNode();
            p.Visual = ribbon; p.Translate = tf; p.Rotate = rot; p.Scale = sc;
            p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 14.0 + _rng.NextDouble() * 16.0;
            p.DriftAmp = 7.0 + _rng.NextDouble() * 10.0; p.DriftFreq = 1.0 + _rng.NextDouble() * 1.0; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (55.0 + _rng.NextDouble() * 85.0);
            p.TwinklePhase = _rng.NextDouble() * Math.PI * 2.0; p.TwinkleSpeed = 3.5 + _rng.NextDouble() * 3.0;
            p.BaseOpacity = baseOp; p.Kind = 5;
            _particles.Add(p);
        }
    }
}
