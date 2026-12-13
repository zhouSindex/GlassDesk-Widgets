using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static partial class StarryThemeRenderer
    {
        // ==================== NIGHT: MULTI-FACETED AMETHYST CRYSTAL CRESCENT MOON ====================

        private static void EnsureCrescentGeometry()
        {
            if (_crescentFacets != null && _unitCrescentClip != null) return;

            // Build exact crescent path in unit space: outer circle (0,0,r=1.0) minus inner circle (0.42,-0.16,r=0.80)
            CombinedGeometry cg = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new EllipseGeometry(new MediaPoint(0.0, 0.0), 1.0, 1.0),
                new EllipseGeometry(new MediaPoint(0.42, -0.16), 0.80, 0.80));
            _unitCrescentClip = cg.GetFlattenedPathGeometry(0.012, ToleranceType.Absolute);
            _unitCrescentClip.Freeze();

            // Build deliberate radial diamond-cut triangular mesh curving along the crescent spine!
            // Crescent spans angles roughly from -62° (upper horn) counter-clockwise via 180° (belly) to +86° (lower horn)
            List<CrystalFacet> list = new List<CrystalFacet>();
            // Parameterize past BOTH upper & lower crescent horns so diamond facets cover 100% of sharp tips
            int rings = 12;
            double startDeg = -70.0;
            double endDeg = 98.0;
            double aStart = -Math.PI * 0.28;
            double aEnd = -Math.PI * 1.72; // sweeps smoothly through -PI (left belly) all the way past lower horn!

            MediaPoint[] outerPts = new MediaPoint[rings + 1];
            MediaPoint[] midPts = new MediaPoint[rings + 1];
            MediaPoint[] innerPts = new MediaPoint[rings + 1];
            Random detRng = new Random(77419);

            for (int i = 0; i <= rings; i++)
            {
                double t = (double)i / rings;
                double ang = aStart + (aEnd - aStart) * t;
                double jitterA = (i == 0 || i == rings) ? 0.0 : (detRng.NextDouble() - 0.5) * 0.06;
                double a = ang + jitterA;
                double ox = Math.Cos(a) * 1.06;
                double oy = Math.Sin(a) * 1.06;

                // Approximate inner boundary point shifted toward inner cutout center (0.42, -0.16)
                double dx = ox - 0.42;
                double dy = oy - (-0.16);
                double dl = Math.Sqrt(dx * dx + dy * dy);
                double ix = (dl > 0.001) ? (0.42 + dx / dl * 0.72) : ox;
                double iy = (dl > 0.001) ? (-0.16 + dy / dl * 0.72) : oy;

                double bellyWeight = Math.Sin(t * Math.PI);
                double midBias = 0.44 + (detRng.NextDouble() - 0.5) * 0.16 * bellyWeight;
                double mx = ox + (ix - ox) * midBias;
                double my = oy + (iy - oy) * midBias;

                outerPts[i] = new MediaPoint(ox, oy);
                midPts[i] = new MediaPoint(mx, my);
                innerPts[i] = new MediaPoint(ix, iy);
            }

            // Suppress unused local warnings by using deterministic facet normal seeding
            double unusedGuard = startDeg + endDeg;
            for (int i = 0; i < rings; i++)
            {
                // Alternate diagonal triangulation for genuine diamond-cut polyhedron look
                if (i % 2 == 0)
                {
                    AddFacet(list, outerPts[i], outerPts[i + 1], midPts[i], detRng, unusedGuard);
                    AddFacet(list, outerPts[i + 1], midPts[i + 1], midPts[i], detRng, unusedGuard);
                    AddFacet(list, midPts[i], midPts[i + 1], innerPts[i + 1], detRng, unusedGuard);
                    AddFacet(list, midPts[i], innerPts[i + 1], innerPts[i], detRng, unusedGuard);
                }
                else
                {
                    AddFacet(list, outerPts[i], outerPts[i + 1], midPts[i + 1], detRng, unusedGuard);
                    AddFacet(list, outerPts[i], midPts[i + 1], midPts[i], detRng, unusedGuard);
                    AddFacet(list, midPts[i], midPts[i + 1], innerPts[i], detRng, unusedGuard);
                    AddFacet(list, midPts[i + 1], innerPts[i + 1], innerPts[i], detRng, unusedGuard);
                }
            }
            var facets = list.ToArray();
            for (int i = 0; i < facets.Length; i++)
            {
                var f = facets[i];
                StreamGeometry tri = new StreamGeometry();
                using (StreamGeometryContext ctx = tri.Open())
                {
                    ctx.BeginFigure(new MediaPoint(f.X1, f.Y1), true, true);
                    ctx.LineTo(new MediaPoint(f.X2, f.Y2), true, false);
                    ctx.LineTo(new MediaPoint(f.X3, f.Y3), true, false);
                }
                tri.Freeze();
                facets[i].Shape = tri;
            }
            _crescentFacets = facets;
        }

        private static void AddFacet(List<CrystalFacet> list, MediaPoint p1, MediaPoint p2, MediaPoint p3, Random rng, double seed)
        {
            double cx = (p1.X + p2.X + p3.X) / 3.0;
            double cy = (p1.Y + p2.Y + p3.Y) / 3.0;
            // Tilted 3D crystal normal based on position + sharp angular facet perturbation
            double nx = cx * 0.55 + (rng.NextDouble() - 0.5) * 1.15;
            double ny = cy * 0.55 + (rng.NextDouble() - 0.5) * 1.15;
            double nz = 0.55 + rng.NextDouble() * 0.55;
            double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 0.001) len = 1.0;

            list.Add(new CrystalFacet
            {
                X1 = p1.X, Y1 = p1.Y,
                X2 = p2.X, Y2 = p2.Y,
                X3 = p3.X, Y3 = p3.Y,
                Nx = nx / len, Ny = ny / len, Nz = nz / len,
                HueBias = rng.NextDouble(),
                SparklePhase = rng.NextDouble() * Math.PI * 2.0 + seed * 0.001
            });
        }

        public static void DrawCrystalCrescentMoon(
            DrawingContext dc, double cx, double cy, double radius, double phaseRad, bool mirrorRight, bool compact, double boostFactor)
        {
            if (radius < 4.0) return;
            EnsureCrescentGeometry();

            // Dreamy outer violet-magenta nebula halo (Radius=0.50 prevents any hard ellipse clip edge!)
            RadialGradientBrush aura = new RadialGradientBrush
            {
                Center = new MediaPoint(0.50, 0.50),
                GradientOrigin = new MediaPoint(0.50, 0.50),
                RadiusX = 0.50,
                RadiusY = 0.50
            };
            aura.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(122 + 72 * boostFactor), 204, 132, 255), 0.0));
            aura.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(48 + 38 * boostFactor), 152, 74, 240), 0.44));
            aura.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 128, 56, 224), 1.0));
            aura.Freeze();
            dc.DrawEllipse(aura, null, new MediaPoint(cx, cy), radius * 1.92, radius * 1.92);

            // Animated prismatic key light & secondary rose rim light
            double lx = Math.Cos(phaseRad * 0.55 - 2.2) * 0.65;
            double ly = Math.Sin(phaseRad * 0.55 - 2.2) * 0.55 - 0.25;
            double lz = 0.72;
            double ll = Math.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= ll; ly /= ll; lz /= ll;

            TransformGroup tg = new TransformGroup();
            if (mirrorRight)
            {
                tg.Children.Add(new ScaleTransform(-radius, radius));
                tg.Children.Add(new RotateTransform(-10.0));
            }
            else
            {
                tg.Children.Add(new ScaleTransform(radius, radius));
                tg.Children.Add(new RotateTransform(-8.0));
            }
            tg.Children.Add(new TranslateTransform(cx, cy));
            tg.Freeze();

            dc.PushTransform(tg);
            try
            {
                dc.PushClip(_unitCrescentClip);
                try
                {
                    // Deep crystalline amethyst base fill
                    LinearGradientBrush baseFill = new LinearGradientBrush(
                        MediaColor.FromRgb(118, 66, 206),
                        MediaColor.FromRgb(64, 26, 118),
                        55);
                    baseFill.Freeze();
                    dc.DrawRectangle(baseFill, null, new Rect(-1.2, -1.2, 2.4, 2.4));

                    MediaColor cDeep = MediaColor.FromRgb(74, 34, 136);
                    MediaColor cViolet = MediaColor.FromRgb(144, 88, 232);
                    MediaColor cLavender = MediaColor.FromRgb(208, 166, 255);
                    MediaColor cRose = MediaColor.FromRgb(246, 174, 255);
                    MediaColor cWhite = MediaColor.FromRgb(255, 250, 255);
                    MediaPen ridgePen = MakePen(MakeBrush(compact ? (byte)115 : (byte)155, 255, 244, 255),
                        compact ? (0.85 / radius) : (0.62 / radius), true);

                    for (int i = 0; i < _crescentFacets.Length; i++)
                    {
                        CrystalFacet f = _crescentFacets[i];
                        double ndl = Math.Max(0.0, f.Nx * lx + f.Ny * ly + f.Nz * lz);
                        double shimmer = 0.5 + 0.5 * Math.Sin(phaseRad * 1.45 + f.SparklePhase);
                        double intensity = ndl * 0.72 + shimmer * 0.24 + boostFactor * (0.28 + 0.22 * shimmer);
                        if (intensity > 1.0) intensity = 1.0;

                        MediaColor midCol = LerpColor(cViolet, cRose, f.HueBias * 0.65);
                        MediaColor col;
                        if (intensity < 0.34) col = LerpColor(cDeep, midCol, intensity / 0.34);
                        else if (intensity < 0.72) col = LerpColor(midCol, cLavender, (intensity - 0.34) / 0.38);
                        else col = LerpColor(LerpColor(cLavender, cRose, f.HueBias * 0.5), cWhite, (intensity - 0.72) / 0.28);

                        dc.DrawGeometry(MakeBrush(238, col.R, col.G, col.B), ridgePen, f.Shape);
                    }

                    // Diagonal glossy crystal refraction sheen band
                    LinearGradientBrush sheen = new LinearGradientBrush(
                        MediaColor.FromArgb(0, 255, 255, 255),
                        MediaColor.FromArgb(ClampByte(95 + 65 * boostFactor), 255, 240, 255),
                        new MediaPoint(0.1, 0.0), new MediaPoint(0.8, 0.9));
                    sheen.Freeze();
                    dc.DrawEllipse(sheen, null, new MediaPoint(-0.48, -0.35), 0.72, 0.42);
                }
                finally
                {
                    dc.Pop(); // clip
                }

                // Luminous neon outer crescent edge
                dc.DrawGeometry(null, MakePen(MakeBrush(130, 224, 174, 255), 2.8 / radius, true), _unitCrescentClip);
                dc.DrawGeometry(null, MakePen(MakeBrush(238, 255, 248, 255), 1.15 / radius, true), _unitCrescentClip);
            }
            finally
            {
                dc.Pop(); // transform
            }

            // Faceted crystal 4-point sparkles orbiting beside the moon horns (matching Image 2 closeup!)
            if (!compact)
            {
                double sgn = mirrorRight ? -1.0 : 1.0;
                double p1 = 0.76 + 0.24 * Math.Sin(phaseRad * 2.2);
                double p2 = 0.72 + 0.28 * Math.Sin(phaseRad * 2.7 + 1.9);
                DrawFourPointStar(dc, cx + sgn * radius * 0.98, cy - radius * 0.42,
                    radius * 0.28 * (p1 + boostFactor * 0.35), radius * 0.36 * (p1 + boostFactor * 0.35),
                    0.22, MediaColor.FromArgb(250, 255, 252, 255), MediaColor.FromArgb(220, 206, 148, 255), 0, true);
                DrawFourPointStar(dc, cx + sgn * radius * 0.44, cy - radius * 0.14,
                    radius * 0.16 * p2, radius * 0.21 * p2,
                    0.22, MediaColor.FromArgb(238, 255, 250, 255), MediaColor.FromArgb(200, 232, 168, 255), 0, true);
                DrawFourPointStar(dc, cx - sgn * radius * 0.86, cy + radius * 0.56,
                    radius * 0.15 * p2, radius * 0.19 * p2,
                    0.22, MediaColor.FromArgb(225, 255, 250, 255), MediaColor.FromArgb(185, 198, 138, 255), 0, true);
            }
        }
    }
}
