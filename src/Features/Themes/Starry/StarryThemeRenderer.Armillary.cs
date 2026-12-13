using System;
using System.Collections.Generic;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static partial class StarryThemeRenderer
    {
        // ==================== DAY: REAL-TIME 3D GOLD ARMILLARY SPHERE ====================

        private struct Ring3DSegment
        {
            public MediaPoint P0;
            public MediaPoint P1;
            public double Z;
            public double Width;
            public double Light;
            public bool IsTick;
            public bool IsBand;
            public bool IsWire;
        }

        private static void RotatePoint3D(
            double x, double y, double z,
            double tiltX, double tiltY, double tiltZ,
            out double ox, out double oy, out double oz)
        {
            // Rotate Z -> X -> Y
            double cz = Math.Cos(tiltZ), sz = Math.Sin(tiltZ);
            double x1 = x * cz - y * sz;
            double y1 = x * sz + y * cz;
            double z1 = z;

            double cx = Math.Cos(tiltX), sx = Math.Sin(tiltX);
            double x2 = x1;
            double y2 = y1 * cx - z1 * sx;
            double z2 = y1 * sx + z1 * cx;

            double cy = Math.Cos(tiltY), sy = Math.Sin(tiltY);
            ox = x2 * cy + z2 * sy;
            oy = y2;
            oz = -x2 * sy + z2 * cy;
        }

        private static MediaPoint Project3D(double x, double y, double z, double cx, double cy, double scale)
        {
            double persp = 1.0 / (1.0 - z * 0.24);
            return new MediaPoint(cx + x * scale * persp, cy + y * scale * persp);
        }

        private static void AddArmillaryRing(
            List<Ring3DSegment> backSegs,
            List<Ring3DSegment> frontSegs,
            double cx, double cy, double radius,
            double ringR, double bandWidth,
            double tiltX, double tiltY, double tiltZ,
            double spinAngle, int steps, bool withTicks, bool isWire)
        {
            double stepRad = (Math.PI * 2.0) / steps;
            double prevX = 0, prevY = 0, prevZ = 0;
            MediaPoint prevPt = new MediaPoint();

            // Key specular light from upper-left-front (-0.52, -0.68, 0.52)
            const double lx = -0.52, ly = -0.68, lz = 0.52;

            for (int i = 0; i <= steps; i++)
            {
                double a = i * stepRad + spinAngle;
                double ux = Math.Cos(a) * ringR;
                double uy = Math.Sin(a) * ringR;
                double uz = 0.0;

                double rx, ry, rz;
                RotatePoint3D(ux, uy, uz, tiltX, tiltY, tiltZ, out rx, out ry, out rz);
                MediaPoint pt = Project3D(rx, ry, rz, cx, cy, radius);

                if (i > 0)
                {
                    double mz = 0.5 * (prevZ + rz);
                    double mx = 0.5 * (prevX + rx);
                    double my = 0.5 * (prevY + ry);
                    double len = Math.Sqrt(mx * mx + my * my + mz * mz);
                    double dot = (len > 0.001) ? ((mx * lx + my * ly + mz * lz) / len) : 0.0;
                    double light = 0.35 + 0.65 * Math.Max(0.0, Math.Min(1.0, (dot + 0.55) * 0.72));
                    if (mz > 0.0) light = Math.Min(1.0, light + 0.16 * mz);
                    else light *= (0.58 + 0.32 * (mz + 1.0));

                    Ring3DSegment seg = new Ring3DSegment
                    {
                        P0 = prevPt,
                        P1 = pt,
                        Z = mz,
                        Width = bandWidth * (0.86 + 0.22 * ((mz + 1.0) * 0.5)),
                        Light = light,
                        IsTick = false,
                        IsBand = !isWire && bandWidth >= 2.2,
                        IsWire = isWire
                    };
                    if (mz < 0.0) backSegs.Add(seg);
                    else frontSegs.Add(seg);
                }

                // Etched astronomical graduation tick marks across the brass band
                if (withTicks && i < steps && (i % 2 == 0))
                {
                    bool major = (i % 6 == 0);
                    double tickH = major ? 0.075 : 0.045;
                    double tx0, ty0, tz0, tx1, ty1, tz1;
                    RotatePoint3D(ux, uy, -tickH, tiltX, tiltY, tiltZ, out tx0, out ty0, out tz0);
                    RotatePoint3D(ux, uy, tickH, tiltX, tiltY, tiltZ, out tx1, out ty1, out tz1);
                    double tmz = 0.5 * (tz0 + tz1);
                    if (tmz > -0.15)
                    {
                        Ring3DSegment tseg = new Ring3DSegment
                        {
                            P0 = Project3D(tx0, ty0, tz0, cx, cy, radius),
                            P1 = Project3D(tx1, ty1, tz1, cx, cy, radius),
                            Z = tmz + 0.02,
                            Width = major ? Math.Max(0.65, bandWidth * 0.19) : Math.Max(0.45, bandWidth * 0.12),
                            Light = major ? 0.15 : 0.28,
                            IsTick = true,
                            IsBand = false,
                            IsWire = false
                        };
                        frontSegs.Add(tseg);
                    }
                }

                prevX = rx; prevY = ry; prevZ = rz;
                prevPt = pt;
            }
        }

        private static void RenderRingSegments(DrawingContext dc, List<Ring3DSegment> segs)
        {
            segs.Sort(delegate(Ring3DSegment a, Ring3DSegment b) { return a.Z.CompareTo(b.Z); });
            MediaColor darkBronze = MediaColor.FromRgb(82, 54, 20);
            MediaColor richGold = MediaColor.FromRgb(208, 158, 72);
            MediaColor brightChampagne = MediaColor.FromRgb(255, 232, 166);
            MediaColor specularWhite = MediaColor.FromRgb(255, 252, 236);

            // Multi-pass painter produces glass-smooth machined metallic brass bands (zero per-segment seam rings!)
            // Pass 1: thin orbital wires + dark bronze outer bevel edges for bands
            for (int i = 0; i < segs.Count; i++)
            {
                Ring3DSegment s = segs[i];
                if (s.IsTick) continue;
                if (s.IsWire)
                {
                    byte wa = ClampByte(115 + 115 * s.Light);
                    MediaColor wc = LerpColor(richGold, brightChampagne, s.Light);
                    dc.DrawLine(MakePen(MakeBrush(wa, wc.R, wc.G, wc.B), s.Width, true), s.P0, s.P1);
                }
                else if (s.IsBand)
                {
                    dc.DrawLine(MakePen(MakeBrush(225, 62, 38, 12), s.Width + 1.15, true), s.P0, s.P1);
                }
            }

            // Pass 2: smooth metallic gold cores
            for (int i = 0; i < segs.Count; i++)
            {
                Ring3DSegment s = segs[i];
                if (s.IsTick || s.IsWire) continue;
                MediaColor col;
                if (s.Light < 0.45) col = LerpColor(darkBronze, richGold, s.Light / 0.45);
                else if (s.Light < 0.84) col = LerpColor(richGold, brightChampagne, (s.Light - 0.45) / 0.39);
                else col = LerpColor(brightChampagne, specularWhite, (s.Light - 0.84) / 0.16);
                double wCore = s.IsBand ? (s.Width * 0.82) : s.Width;
                dc.DrawLine(MakePen(MakeBrush(252, col.R, col.G, col.B), wCore, true), s.P0, s.P1);
            }

            // Pass 3: subtle gleaming specular highlight ridge along sunlit curves
            for (int i = 0; i < segs.Count; i++)
            {
                Ring3DSegment s = segs[i];
                if (!s.IsBand || s.Light <= 0.54) continue;
                byte ha = ClampByte((s.Light - 0.54) * 390.0);
                dc.DrawLine(MakePen(MakeBrush(ha, 255, 253, 240), Math.Max(0.55, s.Width * 0.25), true), s.P0, s.P1);
            }

            // Pass 4: delicate watchmaker engraved graduation tick marks
            for (int i = 0; i < segs.Count; i++)
            {
                Ring3DSegment s = segs[i];
                if (!s.IsTick) continue;
                dc.DrawLine(MakePen(MakeBrush(102, 74, 46, 14), s.Width * 0.72, false), s.P0, s.P1);
            }
        }

        private static void DrawGoldOrb(DrawingContext dc, double x, double y, double r, double glowStrength)
        {
            if (glowStrength > 0.01)
            {
                RadialGradientBrush aura = new RadialGradientBrush(
                    MediaColor.FromArgb(ClampByte(150 * glowStrength), 255, 214, 120),
                    MediaColor.FromArgb(0, 255, 200, 96));
                aura.Freeze();
                dc.DrawEllipse(aura, null, new MediaPoint(x, y), r * 2.5, r * 2.5);
            }
            RadialGradientBrush sphere = new RadialGradientBrush
            {
                GradientOrigin = new MediaPoint(0.32, 0.28),
                Center = new MediaPoint(0.42, 0.38),
                RadiusX = 0.72,
                RadiusY = 0.72
            };
            sphere.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 253, 242), 0.0));
            sphere.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 224, 146), 0.28));
            sphere.GradientStops.Add(new GradientStop(MediaColor.FromRgb(198, 144, 56), 0.66));
            sphere.GradientStops.Add(new GradientStop(MediaColor.FromRgb(94, 58, 18), 0.94));
            sphere.GradientStops.Add(new GradientStop(MediaColor.FromRgb(152, 108, 42), 1.0));
            sphere.Freeze();
            dc.DrawEllipse(sphere, MakePen(MakeBrush(140, 255, 236, 178), Math.Max(0.4, r * 0.08), true), new MediaPoint(x, y), r, r);
        }

        public static void DrawGoldArmillarySphere(
            DrawingContext dc, double cx, double cy, double radius, double phaseRad, bool compact, double boostFactor)
        {
            if (radius < 4.0) return;

            // Soft golden atmospheric aura behind the sphere
            RadialGradientBrush bgGlow = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte(92 + 75 * boostFactor), 255, 210, 118),
                MediaColor.FromArgb(0, 255, 196, 88));
            bgGlow.Freeze();
            dc.DrawEllipse(bgGlow, null, new MediaPoint(cx, cy), radius * 1.72, radius * 1.48);

            List<Ring3DSegment> backSegs = new List<Ring3DSegment>(160);
            List<Ring3DSegment> frontSegs = new List<Ring3DSegment>(160);

            int steps = compact ? 28 : (radius >= 34.0 ? 56 : 44);
            double bw = Math.Max(1.0, radius * (compact ? 0.11 : 0.105));
            double slow = phaseRad * 0.42;

            // 1. Outer meridian band (tilted gracefully like Image 1 closeup)
            AddArmillaryRing(backSegs, frontSegs, cx, cy, radius, 0.98, bw * 0.88,
                0.38 + Math.Sin(slow * 0.45) * 0.08, 0.42 + slow * 0.25, -0.22, 0.0, steps, !compact, false);

            // 2. Broad calibrated ecliptic zodiac band (hero diagonal gold ring with engraved ticks)
            AddArmillaryRing(backSegs, frontSegs, cx, cy, radius, 0.87, bw * 1.18,
                1.08 + Math.Cos(slow * 0.5) * 0.10, -0.35 - slow * 0.38, 0.56, slow * 0.4, steps, !compact, false);

            // 3. Secondary counter-tilted equatorial ring
            AddArmillaryRing(backSegs, frontSegs, cx, cy, radius, 0.78, bw * 0.78,
                0.86, 0.92 + slow * 0.52, -0.62, -slow * 0.3, steps, false, false);

            if (!compact)
            {
                // 4. Inner fine polar ring
                AddArmillaryRing(backSegs, frontSegs, cx, cy, radius, 0.62, bw * 0.52,
                    1.28, -0.82 - slow * 0.65, 0.18, slow * 0.6, radius >= 34.0 ? 40 : 32, false, false);

                // 5. Sweeping outer eccentric wire orbits carrying orbiting golden planet beads
                AddArmillaryRing(backSegs, frontSegs, cx, cy, radius, 1.30, Math.Max(0.65, radius * 0.025),
                    1.26, 0.18, -0.26, slow * 0.15, radius >= 34.0 ? 48 : 40, false, true);
                AddArmillaryRing(backSegs, frontSegs, cx, cy, radius, 1.14, Math.Max(0.55, radius * 0.02),
                    1.14, -0.28, 0.42, -slow * 0.12, radius >= 34.0 ? 42 : 36, false, true);
            }

            // Orbiting planet beads (back pass)
            double[] beadOrbitR = compact ? new double[] { 1.16 } : new double[] { 1.30, 1.30, 1.14 };
            double[] beadTx = compact ? new double[] { 1.18 } : new double[] { 1.26, 1.26, 1.14 };
            double[] beadTy = compact ? new double[] { 0.2 } : new double[] { 0.18, 0.18, -0.28 };
            double[] beadTz = compact ? new double[] { -0.3 } : new double[] { -0.26, -0.26, 0.42 };
            double[] beadAng = compact
                ? new double[] { phaseRad * 0.8 + 0.7 }
                : new double[] { phaseRad * 0.58 + 0.55, phaseRad * 0.58 + 3.45, -phaseRad * 0.44 + 1.85 };
            double[] beadSz = compact ? new double[] { 0.11 } : new double[] { 0.095, 0.072, 0.082 };

            for (int b = 0; b < beadOrbitR.Length; b++)
            {
                double bx, by, bz;
                RotatePoint3D(Math.Cos(beadAng[b]) * beadOrbitR[b], Math.Sin(beadAng[b]) * beadOrbitR[b], 0.0,
                    beadTx[b], beadTy[b], beadTz[b], out bx, out by, out bz);
                if (bz < 0.0)
                {
                    MediaPoint bp = Project3D(bx, by, bz, cx, cy, radius);
                    DrawGoldOrb(dc, bp.X, bp.Y, Math.Max(1.6, radius * beadSz[b]), 0.45);
                }
            }

            // Back-hemisphere rings
            RenderRingSegments(dc, backSegs);

            // Central golden sun orb + diagonal spindle axis
            if (!compact)
            {
                double ax0, ay0, az0, ax1, ay1, az1;
                RotatePoint3D(0, 0, -0.92, 0.38, 0.42 + slow * 0.25, -0.22, out ax0, out ay0, out az0);
                RotatePoint3D(0, 0, 0.92, 0.38, 0.42 + slow * 0.25, -0.22, out ax1, out ay1, out az1);
                dc.DrawLine(MakePen(MakeBrush(145, 224, 182, 98), Math.Max(0.6, radius * 0.024), true),
                    Project3D(ax0, ay0, az0, cx, cy, radius),
                    Project3D(ax1, ay1, az1, cx, cy, radius));
            }
            DrawGoldOrb(dc, cx, cy, Math.Max(2.2, radius * 0.24), 0.95 + boostFactor * 0.65);

            // Front-hemisphere interlocking rings + calibration tick marks
            RenderRingSegments(dc, frontSegs);

            // Orbiting planet beads (front pass)
            for (int b = 0; b < beadOrbitR.Length; b++)
            {
                double bx, by, bz;
                RotatePoint3D(Math.Cos(beadAng[b]) * beadOrbitR[b], Math.Sin(beadAng[b]) * beadOrbitR[b], 0.0,
                    beadTx[b], beadTy[b], beadTz[b], out bx, out by, out bz);
                if (bz >= 0.0)
                {
                    MediaPoint bp = Project3D(bx, by, bz, cx, cy, radius);
                    DrawGoldOrb(dc, bp.X, bp.Y, Math.Max(1.8, radius * beadSz[b] * 1.12), 0.78 + boostFactor * 0.3);
                }
            }

            // Subtle upper-left specular 4-point star glint on the brass rim
            if (!compact)
            {
                double pulse = 0.72 + 0.28 * Math.Sin(phaseRad * 2.1);
                DrawFourPointStar(dc, cx - radius * 0.34, cy - radius * 0.78,
                    radius * 0.22 * (pulse + boostFactor * 0.4), radius * 0.22 * (pulse + boostFactor * 0.4),
                    0.18, MediaColor.FromArgb(245, 255, 252, 236), MediaColor.FromArgb(215, 255, 212, 118), 0, true);
                DrawFourPointStar(dc, cx + radius * 0.72, cy + radius * 0.46,
                    radius * 0.14 * pulse, radius * 0.14 * pulse,
                    0.20, MediaColor.FromArgb(220, 255, 248, 224), MediaColor.FromArgb(180, 255, 204, 102), 15, false);
            }
        }
    }
}
