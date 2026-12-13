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
        // ==================== SHARED PRIMITIVES ====================

        private void AddTopAmbientWash(double w, double h, bool isTallBox, MediaColor inner, MediaColor mid, MediaColor outer)
        {
            Rectangle ambient = new Rectangle
            {
                Width = w,
                Height = Math.Min(h, isTallBox ? 190.0 : h * 0.90),
                IsHitTestVisible = false
            };
            RadialGradientBrush ambBrush = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.0),
                GradientOrigin = new MediaPoint(0.5, 0.0),
                RadiusX = 0.72,
                RadiusY = 0.95
            };
            ambBrush.GradientStops.Add(new GradientStop(inner, 0.0));
            ambBrush.GradientStops.Add(new GradientStop(mid, 0.48));
            ambBrush.GradientStops.Add(new GradientStop(outer, 1.0));
            ambBrush.Freeze();
            ambient.Fill = ambBrush;
            BgCanvas.Children.Add(ambient);
            _ambientGlow = ambient;
        }

        private void AddFairyBulb(double cx, double cy, MediaColor color, int idx)
        {
            double haloSize = 34.0;
            Ellipse halo = new Ellipse { Width = haloSize, Height = haloSize, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, color.R, color.G, color.B), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(40, color.R, color.G, color.B), 0.45));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, color.R, color.G, color.B), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - haloSize * 0.5);
            Canvas.SetTop(halo, cy - haloSize * 0.5);
            FgCanvas.Children.Add(halo);

            double innerSize = 13.0;
            Ellipse inner = new Ellipse { Width = innerSize, Height = innerSize, IsHitTestVisible = false };
            RadialGradientBrush ib = new RadialGradientBrush();
            ib.GradientStops.Add(new GradientStop(MediaColor.FromArgb(240, 255, 255, 255), 0.0));
            ib.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, color.R, color.G, color.B), 0.55));
            ib.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, color.R, color.G, color.B), 1.0));
            ib.Freeze();
            inner.Fill = ib;
            Canvas.SetLeft(inner, cx - innerSize * 0.5);
            Canvas.SetTop(inner, cy - innerSize * 0.5);
            FgCanvas.Children.Add(inner);

            Ellipse bulb = new Ellipse
            {
                Width = 4.5,
                Height = 5.8,
                Fill = new SolidColorBrush(MediaColor.FromArgb(245,
                    (byte)Math.Min(255, color.R + 55),
                    (byte)Math.Min(255, color.G + 55),
                    (byte)Math.Min(255, color.B + 55))),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(bulb, cx - 2.25);
            Canvas.SetTop(bulb, cy - 2.4);
            FgCanvas.Children.Add(bulb);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.InnerGlow = inner; node.Core = bulb;
            node.Phase = idx * 1.17 + _rng.NextDouble() * 1.5;
            node.Speed = 1.65 + (idx % 3) * 0.5;
            node.BaseHaloOpacity = 0.72;
            _nodes.Add(node);
        }

        private void AddSparkleParticle(double w, double h, MediaColor color, bool rise)
        {
            double sz = 4.0 + _rng.NextDouble() * 4.8;
            TranslateTransform tf = new TranslateTransform();
            Polygon glint = new Polygon
            {
                Points = new PointCollection(new MediaPoint[]
                {
                    new MediaPoint(sz * 0.5, 0), new MediaPoint(sz * 0.64, sz * 0.36),
                    new MediaPoint(sz, sz * 0.5), new MediaPoint(sz * 0.64, sz * 0.64),
                    new MediaPoint(sz * 0.5, sz), new MediaPoint(sz * 0.36, sz * 0.64),
                    new MediaPoint(0, sz * 0.5), new MediaPoint(sz * 0.36, sz * 0.36)
                }),
                Fill = new SolidColorBrush(color),
                IsHitTestVisible = false,
                RenderTransform = tf
            };
            double bx = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.48;
            glint.Opacity = baseOp;
            FgCanvas.Children.Add(glint);

            ParticleNode p = new ParticleNode();
            p.Visual = glint; p.Translate = tf; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = rise ? -(5.5 + _rng.NextDouble() * 7.5) : (6.0 + _rng.NextDouble() * 8.5);
            p.DriftAmp = 4.0 + _rng.NextDouble() * 7.5;
            p.DriftFreq = 0.85 + _rng.NextDouble() * 0.85;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.BaseOpacity = baseOp;
            p.TwinklePhase = _rng.NextDouble() * Math.PI * 2.0;
            p.TwinkleSpeed = 2.2 + _rng.NextDouble() * 2.6;
            p.Kind = 2;
            _particles.Add(p);
        }

        private void AddFireworkBurstParticle(double w, double h, MediaColor color)
        {
            double sz = 30.0 + _rng.NextDouble() * 20.0;
            double c = sz * 0.5;
            Canvas fw = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };

            Ellipse coreGlow = new Ellipse { Width = sz * 0.72, Height = sz * 0.72 };
            RadialGradientBrush rg = new RadialGradientBrush();
            rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, color.R, color.G, color.B), 0.0));
            rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, color.R, color.G, color.B), 1.0));
            rg.Freeze();
            coreGlow.Fill = rg;
            Canvas.SetLeft(coreGlow, c - sz * 0.36); Canvas.SetTop(coreGlow, c - sz * 0.36);
            fw.Children.Add(coreGlow);

            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                for (int r = 0; r < 12; r++)
                {
                    double ang = r * (Math.PI * 2.0 / 12.0);
                    double r0 = sz * 0.12;
                    double r1 = sz * ((r % 2 == 0) ? 0.46 : 0.32);
                    ctx.BeginFigure(new MediaPoint(c + Math.Cos(ang) * r0, c + Math.Sin(ang) * r0), false, false);
                    ctx.LineTo(new MediaPoint(c + Math.Cos(ang) * r1, c + Math.Sin(ang) * r1), true, false);
                }
            }
            geo.Freeze();
            SolidColorBrush rayBrush = new SolidColorBrush(MediaColor.FromArgb(240,
                (byte)Math.Min(255, color.R + 45), (byte)Math.Min(255, color.G + 45), (byte)Math.Min(255, color.B + 45)));
            rayBrush.Freeze();
            fw.Children.Add(new MediaPath
            {
                Data = geo, Stroke = rayBrush, StrokeThickness = 1.25,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });

            TranslateTransform tf = new TranslateTransform();
            ScaleTransform sc = new ScaleTransform(0.3, 0.3, c, c);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(sc); tg.Children.Add(tf);
            fw.RenderTransform = tg;

            double bx = 22.0 + _rng.NextDouble() * Math.Max(20.0, w - 44.0 - sz);
            double by = 10.0 + _rng.NextDouble() * Math.Max(16.0, h * 0.65 - sz * 0.5);
            tf.X = bx; tf.Y = by;
            FgCanvas.Children.Add(fw);

            ParticleNode p = new ParticleNode();
            p.Visual = fw; p.Translate = tf; p.Scale = sc;
            p.BaseX = bx; p.X = bx; p.Y = by;
            p.LifePhase = _rng.NextDouble();
            p.LifeSpeed = 0.28 + _rng.NextDouble() * 0.18;
            p.BaseOpacity = 0.80;
            p.Kind = 3;
            _particles.Add(p);
        }

        private void AddSoftBokehOrb(double w, double h, MediaColor coreColor, MediaColor haloColor, bool rise)
        {
            double sz = 4.0 + _rng.NextDouble() * 6.5;
            TranslateTransform tf = new TranslateTransform();
            Ellipse orb = new Ellipse { Width = sz, Height = sz, IsHitTestVisible = false, RenderTransform = tf };
            RadialGradientBrush rb = new RadialGradientBrush();
            rb.GradientStops.Add(new GradientStop(coreColor, 0.0));
            rb.GradientStops.Add(new GradientStop(haloColor, 0.55));
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, haloColor.R, haloColor.G, haloColor.B), 1.0));
            rb.Freeze();
            orb.Fill = rb;

            double bx = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.32 + _rng.NextDouble() * 0.44;
            orb.Opacity = baseOp;
            FgCanvas.Children.Add(orb);

            ParticleNode p = new ParticleNode();
            p.Visual = orb; p.Translate = tf; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = rise ? -(8.0 + _rng.NextDouble() * 12.0) : (10.0 + _rng.NextDouble() * 16.0);
            p.DriftAmp = 4.0 + _rng.NextDouble() * 8.0;
            p.DriftFreq = 0.6 + _rng.NextDouble() * 0.85;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.BaseOpacity = baseOp;
            p.Kind = 1;
            _particles.Add(p);
        }
    }
}
