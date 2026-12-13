using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    // Absolute-time particle paths keep every widget independent of the render rate.
    // A short train shares a vent, current and cycle, but the smaller bubbles lag.
    internal sealed class OceanBubbles
    {
        private struct Vent
        {
            internal double X, Offset, Rise, Period, Drift, Phase, Radius, Light;
        }

        private struct Plankton
        {
            internal double X, Offset, Period, Radius;
        }

        private readonly Vent[] jets;
        private readonly Plankton[] motes;
        private readonly double height;
        private readonly double sway;
        private readonly bool panel;
        private const int Levels = 20;
        private static readonly DrawingImage[] bubble = new DrawingImage[Levels + 1];
        private static readonly Pen[] ripple = new Pen[Levels + 1];
        private static readonly Brush[] speck = new Brush[Levels + 1];

        static OceanBubbles()
        {
            // Share a frozen family of glass rims across all panels. No temporary
            // opacity layers, gradients or geometry are needed in the frame loop.
            for (int i = 1; i <= Levels; i++)
            {
                double a = i / (double)Levels;
                var shine = new SolidColorBrush(Tint(a, 255, 251, 255, 255));
                var film = new RadialGradientBrush();
                film.GradientStops.Add(new GradientStop(Tint(a, 4, 74, 205, 239), .48));
                film.GradientStops.Add(new GradientStop(Tint(a, 87, 95, 230, 245), .78));
                film.GradientStops.Add(new GradientStop(Tint(a, 184, 182, 255, 253), 1));
                var rim = new LinearGradientBrush(Tint(a, 255, 249, 255, 255), Tint(a, 147, 102, 221, 255), 55);
                var art = new DrawingGroup();
                using (var dc = art.Open())
                {
                    dc.DrawEllipse(film, new Pen(rim, .96), new Point(0, 0), 5, 5);
                    dc.DrawGeometry(shine, null, Geometry.Parse("M-4.22,-.72 Q-3.67,-4.22 .15,-4.28 Q-1.87,-3.08 -2.34,-1.57 Q-3.96,.26 -4.22,-.72Z"));
                    dc.DrawEllipse(shine, null, new Point(1.16, -3.49), .59, .53);
                    dc.DrawGeometry(new SolidColorBrush(Tint(a, 225, 136, 255, 239)), null,
                        Geometry.Parse("M1.2,4.2 Q4,3.3 4.2,.5 Q3.2,2.1 1.2,4.2Z"));
                }
                bubble[i] = new DrawingImage(art);
                bubble[i].Freeze();
                ripple[i] = new Pen(new SolidColorBrush(Tint(a, 209, 180, 255, 248)), .85);
                ripple[i].Freeze();
                speck[i] = new SolidColorBrush(Tint(a, 255, 186, 253, 255));
                speck[i].Freeze();
            }
        }

        private static Color Tint(double light, int alpha, byte r, byte g, byte b)
        {
            return Color.FromArgb((byte)(alpha * light), r, g, b);
        }

        internal OceanBubbles(double width, double height, OceanSurface surface)
        {
            this.height = Math.Max(1, height);
            panel = surface != OceanSurface.Dock && surface != OceanSurface.Library;
            var rng = new Random(1409 + 173 * (int)surface);
            // Always keep a pair at the edges, even when a card has a narrow body.
            int count = Math.Min(18, Math.Max(width < 52 ? 1 : 2, (int)Math.Round(width / 111)));
            double margin = Math.Min(width * .14, panel ? 17 : 31);
            double spacing = (width - margin * 2) / Math.Max(1, count - 1);
            double extent = Math.Min(1, Math.Min(width / 130, height / 64));
            sway = Math.Min(14, 4 + height * .066) * extent;
            jets = new Vent[count];
            for (int i = 0; i < count; i++)
            {
                bool edge = i == 0 || i == count - 1;
                double x = count == 1 ? width * .51 : margin + i * spacing;
                if (!edge) x += (rng.NextDouble() - .5) * spacing * .43;
                double rise = Math.Max(1.65, Math.Min(9.5, height / (20 + 8 * rng.NextDouble())));
                double cycle = rise + 1.1 + rng.NextDouble() * .58;
                double size = (4.45 + 2.45 * rng.NextDouble()) * (.64 + extent * .36);
                jets[i] = new Vent {
                    X = x, Rise = rise, Period = cycle,
                    Offset = cycle * (.17 + i * .618 + rng.NextDouble() * .24),
                    Drift = edge ? (i == 0 ? .94 : -.94) : rng.NextDouble() * 3 - 1.5,
                    Phase = rng.NextDouble() * 2 * Math.PI,
                    Radius = panel && !edge ? size * .78 : size,
                    Light = edge ? 1 : panel ? .61 : .84 + .16 * rng.NextDouble()
                };
            }
            int particles = (int)Math.Max(2, Math.Min(panel ? 19 : 46, width * height / (panel ? 4950 : 2920)));
            motes = new Plankton[particles];
            for (int i = 0; i < motes.Length; i++)
                motes[i] = new Plankton {
                    X = width * rng.NextDouble(), Offset = rng.NextDouble(),
                    Period = 6 + rng.NextDouble() * 7, Radius = .54 + rng.NextDouble() * .85
                };
        }

        internal void Draw(DrawingContext dc, double seconds, bool reduced)
        {
            double t = seconds * (reduced ? .44 : 1);
            double amplitude = reduced ? sway * .45 : sway;
            for (int i = 0; i < jets.Length; i++)
            {
                Vent vent = jets[i];
                double phase = t * 1.82 + vent.Phase;
                double current = Math.Sin(phase * .54);
                double trainGap = Math.Min(.67, vent.Rise * .18);
                for (int j = 0; j < (reduced ? 2 : 3); j++)
                {
                    double age = (t + vent.Offset - j * trainGap) % vent.Period;
                    if (age < 0) age += vent.Period;
                    double rise = vent.Rise * (1 + .036 * j);
                    if (age > rise + (j == 0 && !reduced ? .57 : 0)) continue;
                    double u = Math.Min(1, age / rise);
                    double oscillation = Math.Sin(phase - .82 * j + 3.6 * u);
                    double x = vent.X + amplitude * (vent.Drift * u + .65 * oscillation + .55 * current);
                    if (age >= rise)
                    {
                        // A brief, low-contrast capillary wave where the lead bubble bursts.
                        double p = (age - rise) / .57;
                        int level = (int)(Levels * vent.Light * (1 - p) * (1 - p));
                        if (level > 0)
                            dc.DrawEllipse(null, ripple[level], new Point(x, 3.1), 3 + 17 * p, .75 + 1.45 * p);
                        continue;
                    }
                    double radius = vent.Radius * (j == 0 ? 1 : j == 1 ? .62 : .39);
                    double y = height - 1 - (height - 4) * u * (.72 + .28 * u);
                    double fade = Math.Min(1, Math.Min(age / .28, (rise - age) / .14));
                    int light = (int)(Levels * vent.Light * fade);
                    if (light <= 0) continue;
                    radius *= (.76 + .29 * u) * Math.Min(1, .5 + age * 1.9);
                    double rx = radius * (1 + .06 * oscillation);
                    double ry = radius * (.94 - .06 * oscillation);
                    dc.DrawImage(bubble[light], new Rect(x - rx, y - ry, 2 * rx, 2 * ry));
                }
            }

            if (reduced) return;
            for (int i = 0; i < motes.Length; i++)
            {
                Plankton m = motes[i];
                double u = m.Offset + t / m.Period;
                u -= Math.Floor(u);
                double pulse = .70 + .30 * Math.Sin(t * 1.39 + i);
                int light = (int)((panel ? 11 : 15) * pulse * Math.Sin(Math.PI * u));
                if (light == 0) continue;
                double x = m.X + sway * 1.6 * Math.Sin(i + t * .78);
                dc.DrawEllipse(speck[light], null, new Point(x, height * (1 - u)), m.Radius, m.Radius);
            }
        }
    }
}
