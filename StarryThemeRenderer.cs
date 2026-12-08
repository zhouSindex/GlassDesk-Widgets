using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static class StarryThemeRenderer
    {
        public const string ThemeKey = "starry";
        public const int DayStartHour = 6;   // 06:00 - 17:59 -> Day (Obsidian Gold Armillary)
        public const int NightStartHour = 18; // 18:00 - 05:59 -> Night (Amethyst Crystal Crescent)

        private static readonly Dictionary<string, DrawingImage> _folderIconCache = new Dictionary<string, DrawingImage>();
        private static readonly Dictionary<string, DrawingImage> _miniEmblemCache = new Dictionary<string, DrawingImage>();
        private static readonly Dictionary<string, DrawingImage> _staticHoverCache = new Dictionary<string, DrawingImage>();

        // Precomputed 3D triangles for the faceted amethyst crystal crescent moon (in normalized unit space [-1, 1])
        private struct CrystalFacet
        {
            public double X1, Y1, X2, Y2, X3, Y3;
            public double Nx, Ny, Nz;
            public double HueBias; // 0=deep violet, 0.5=lavender, 1.0=rose pink
            public double SparklePhase;
        }

        private static CrystalFacet[] _crescentFacets;
        private static PathGeometry _unitCrescentClip;

        public static string NormalizePhaseOverride(string mode)
        {
            if (string.Equals(mode, "day", StringComparison.OrdinalIgnoreCase)) return "day";
            if (string.Equals(mode, "night", StringComparison.OrdinalIgnoreCase)) return "night";
            return "auto";
        }

        public static bool ResolveIsDay(FestivalSettings cfg, DateTime localNow)
        {
            string ov = (cfg != null) ? NormalizePhaseOverride(cfg.StarryPhaseOverride) : "auto";
            if (ov == "day") return true;
            if (ov == "night") return false;
            int h = localNow.Hour;
            return h >= DayStartHour && h < NightStartHour;
        }

        public static bool IsCurrentDay()
        {
            return ResolveIsDay(FestivalEngine.EffectiveSettings, DateTime.Now);
        }

        public static bool IsStarryKey(string key)
        {
            return string.Equals(key, ThemeKey, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsStarryActive()
        {
            return IsStarryKey(FestivalEngine.GetCurrentActiveKey());
        }

        public static string GetEffectivePhaseTag()
        {
            return IsCurrentDay() ? "starry_day" : "starry_night";
        }

        public static FestivalPalette CreatePalette(bool isDay)
        {
            if (isDay)
            {
                // Obsidian Gold Armillary (Daytime — Image 1)
                return new FestivalPalette
                {
                    Key = ThemeKey,
                    BaseR = 20, BaseG = 20, BaseB = 25,
                    TopR = 38, TopG = 35, TopB = 34,
                    BorderR = 240, BorderG = 206, BorderB = 132,
                    AccentR = 216, AccentG = 170, AccentB = 82,
                    PrimaryText = MediaColor.FromArgb(250, 252, 246, 232),
                    SecondaryText = MediaColor.FromArgb(220, 224, 202, 158)
                };
            }
            // Amethyst Crystal Crescent & Nebula (Nighttime — Image 2)
            return new FestivalPalette
            {
                Key = ThemeKey,
                BaseR = 29, BaseG = 18, BaseB = 46,
                TopR = 54, TopG = 32, TopB = 84,
                BorderR = 220, BorderG = 176, BorderB = 255,
                AccentR = 176, AccentG = 112, AccentB = 248,
                PrimaryText = MediaColor.FromArgb(250, 248, 242, 255),
                SecondaryText = MediaColor.FromArgb(224, 218, 194, 248)
            };
        }

        // ==================== HELPERS ====================

        private static SolidColorBrush MakeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static MediaPen MakePen(MediaBrush brush, double thickness, bool roundCap)
        {
            MediaPen pen = new MediaPen(brush, thickness);
            if (roundCap)
            {
                pen.StartLineCap = PenLineCap.Round;
                pen.EndLineCap = PenLineCap.Round;
                pen.LineJoin = PenLineJoin.Round;
            }
            pen.Freeze();
            return pen;
        }

        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)Math.Round(v);
        }

        private static MediaColor LerpColor(MediaColor a, MediaColor b, double t)
        {
            if (t <= 0.0) return a;
            if (t >= 1.0) return b;
            return MediaColor.FromArgb(
                ClampByte(a.A + (b.A - a.A) * t),
                ClampByte(a.R + (b.R - a.R) * t),
                ClampByte(a.G + (b.G - a.G) * t),
                ClampByte(a.B + (b.B - a.B) * t));
        }

        public static void DrawFourPointStar(
            DrawingContext dc, double cx, double cy, double rx, double ry,
            double innerRatio, MediaColor coreColor, MediaColor rimColor, double rotationDeg, bool faceted)
        {
            if (rx <= 0.4 || ry <= 0.4) return;
            dc.PushTransform(new RotateTransform(rotationDeg, cx, cy));
            try
            {
                // Soft radial halo behind star
                double haloR = Math.Max(rx, ry) * 1.45;
                RadialGradientBrush halo = new RadialGradientBrush(
                    MediaColor.FromArgb(ClampByte(rimColor.A * 0.62), rimColor.R, rimColor.G, rimColor.B),
                    MediaColor.FromArgb(0, rimColor.R, rimColor.G, rimColor.B));
                halo.Freeze();
                dc.DrawEllipse(halo, null, new MediaPoint(cx, cy), haloR, haloR);

                double ix = rx * innerRatio;
                double iy = ry * innerRatio;
                MediaPoint top = new MediaPoint(cx, cy - ry);
                MediaPoint right = new MediaPoint(cx + rx, cy);
                MediaPoint bottom = new MediaPoint(cx, cy + ry);
                MediaPoint left = new MediaPoint(cx - rx, cy);
                MediaPoint tr = new MediaPoint(cx + ix, cy - iy);
                MediaPoint br = new MediaPoint(cx + ix, cy + iy);
                MediaPoint bl = new MediaPoint(cx - ix, cy + iy);
                MediaPoint tl = new MediaPoint(cx - ix, cy - iy);

                if (faceted)
                {
                    // Diamond-cut 8-triangle alternating light/shadow star (matches close-up starbursts!)
                    MediaPoint center = new MediaPoint(cx, cy);
                    MediaBrush brightBr = MakeBrush(coreColor.A, coreColor.R, coreColor.G, coreColor.B);
                    MediaColor mid = LerpColor(coreColor, rimColor, 0.58);
                    MediaBrush midBr = MakeBrush(coreColor.A, mid.R, mid.G, mid.B);
                    MediaColor shade = LerpColor(rimColor, MediaColor.FromArgb(rimColor.A, 48, 28, 72), 0.22);
                    MediaBrush shadeBr = MakeBrush(coreColor.A, shade.R, shade.G, shade.B);

                    DrawTriangle(dc, center, tl, top, brightBr);
                    DrawTriangle(dc, center, top, tr, midBr);
                    DrawTriangle(dc, center, tr, right, brightBr);
                    DrawTriangle(dc, center, right, br, shadeBr);
                    DrawTriangle(dc, center, br, bottom, midBr);
                    DrawTriangle(dc, center, bottom, bl, shadeBr);
                    DrawTriangle(dc, center, bl, left, midBr);
                    DrawTriangle(dc, center, left, tl, brightBr);
                }
                else
                {
                    StreamGeometry sg = new StreamGeometry();
                    using (StreamGeometryContext ctx = sg.Open())
                    {
                        ctx.BeginFigure(top, true, true);
                        ctx.QuadraticBezierTo(tr, right, true, false);
                        ctx.QuadraticBezierTo(br, bottom, true, false);
                        ctx.QuadraticBezierTo(bl, left, true, false);
                        ctx.QuadraticBezierTo(tl, top, true, false);
                    }
                    sg.Freeze();
                    RadialGradientBrush fill = new RadialGradientBrush(coreColor, rimColor);
                    fill.Freeze();
                    dc.DrawGeometry(fill, null, sg);
                }

                // Hot central pinprick sparkle
                dc.DrawEllipse(MakeBrush(ClampByte(coreColor.A * 0.96), 255, 255, 255), null,
                    new MediaPoint(cx, cy), Math.Max(0.8, ix * 0.9), Math.Max(0.8, iy * 0.9));
            }
            finally
            {
                dc.Pop();
            }
        }

        private static void DrawTriangle(DrawingContext dc, MediaPoint p1, MediaPoint p2, MediaPoint p3, MediaBrush fill)
        {
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(p1, true, true);
                ctx.LineTo(p2, false, false);
                ctx.LineTo(p3, false, false);
            }
            sg.Freeze();
            dc.DrawGeometry(fill, null, sg);
        }

        // ==================== DAY: INVERTED-CHAMFER ASTROLABE FRAME GEOMETRY ====================

        public static Geometry CreateAstrolabeFrameGeometry(double x, double y, double w, double h, double notch)
        {
            double maxN = Math.Min(w, h) * 0.24;
            double n = Math.Max(4.0, Math.Min(notch, maxN));
            double r = n * 1.02;

            // Classic Baroque / astrolabe concave notched corners matching Image 1
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(new MediaPoint(x + n, y), true, true);
                ctx.LineTo(new MediaPoint(x + w - n, y), true, false);
                ctx.ArcTo(new MediaPoint(x + w, y + n), new System.Windows.Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                ctx.LineTo(new MediaPoint(x + w, y + h - n), true, false);
                ctx.ArcTo(new MediaPoint(x + w - n, y + h), new System.Windows.Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                ctx.LineTo(new MediaPoint(x + n, y + h), true, false);
                ctx.ArcTo(new MediaPoint(x, y + h - n), new System.Windows.Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                ctx.LineTo(new MediaPoint(x, y + n), true, false);
                ctx.ArcTo(new MediaPoint(x + n, y), new System.Windows.Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            sg.Freeze();
            return sg;
        }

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
            _crescentFacets = list.ToArray();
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

                        StreamGeometry tri = new StreamGeometry();
                        using (StreamGeometryContext ctx = tri.Open())
                        {
                            ctx.BeginFigure(new MediaPoint(f.X1, f.Y1), true, true);
                            ctx.LineTo(new MediaPoint(f.X2, f.Y2), true, false);
                            ctx.LineTo(new MediaPoint(f.X3, f.Y3), true, false);
                        }
                        tri.Freeze();
                        dc.DrawGeometry(MakeBrush(238, col.R, col.G, col.B), ridgePen, tri);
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

        // ==================== FULL FRAME BORDER OVERLAYS (FOR OUTER DECOR WINDOW) ====================

        public static void DrawStarryFrameDecor(
            DrawingContext dc, double ox, double oy, double w, double h, double cornerRadius,
            bool isDay, double elapsed, double topScale, double clickBoost, bool isBox)
        {
            DrawStarryFrameDecor(dc, ox, oy, w, h, cornerRadius, isDay, elapsed, topScale, clickBoost, isBox, 1.0);
        }

        public static void DrawStarryFrameDecor(
            DrawingContext dc, double ox, double oy, double w, double h, double cornerRadius,
            bool isDay, double elapsed, double topScale, double clickBoost, bool isBox, double decorScale)
        {
            if (w < 40 || h < 28) return;
            double ds = Math.Max(0.60, Math.Min(1.50, decorScale));
            if (isDay)
            {
                DrawDayAstrolabeOuterDecor(dc, ox, oy, w, h, elapsed, topScale, clickBoost, isBox, ds);
            }
            else
            {
                DrawNightNebulaOuterDecor(dc, ox, oy, w, h, cornerRadius, elapsed, topScale, clickBoost, isBox, ds);
            }
        }

        private static void DrawDiamondStud(DrawingContext dc, double cx, double cy, double rx, double ry, MediaColor fillCol, MediaColor rimCol)
        {
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(new MediaPoint(cx, cy - ry), true, true);
                ctx.LineTo(new MediaPoint(cx + rx, cy), true, false);
                ctx.LineTo(new MediaPoint(cx, cy + ry), true, false);
                ctx.LineTo(new MediaPoint(cx - rx, cy), true, false);
            }
            sg.Freeze();
            dc.DrawGeometry(MakeBrush(fillCol.A, fillCol.R, fillCol.G, fillCol.B),
                MakePen(MakeBrush(rimCol.A, rimCol.R, rimCol.G, rimCol.B), 0.65, true), sg);
        }

        private static void DrawCompassFinial(DrawingContext dc, double cx, double cy, bool horizontal, double scale, byte alpha)
        {
            MediaColor core = MediaColor.FromArgb(alpha, 255, 250, 230);
            MediaColor gold = MediaColor.FromArgb(ClampByte(alpha * 0.85), 240, 198, 114);
            double span = 18.0 * scale;
            MediaPen whisk = MakePen(MakeBrush(ClampByte(alpha * 0.72), 255, 228, 158), 0.85, true);
            if (horizontal)
            {
                dc.DrawLine(whisk, new MediaPoint(cx - span, cy), new MediaPoint(cx + span, cy));
                DrawDiamondStud(dc, cx, cy, 5.2 * scale, 2.7 * scale, core, gold);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx - 9.2 * scale, cy), 1.35 * scale, 1.35 * scale);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx + 9.2 * scale, cy), 1.35 * scale, 1.35 * scale);
                dc.DrawEllipse(MakeBrush(ClampByte(alpha * 0.75), 248, 212, 134), null, new MediaPoint(cx - 14.5 * scale, cy), 0.9 * scale, 0.9 * scale);
                dc.DrawEllipse(MakeBrush(ClampByte(alpha * 0.75), 248, 212, 134), null, new MediaPoint(cx + 14.5 * scale, cy), 0.9 * scale, 0.9 * scale);
            }
            else
            {
                dc.DrawLine(whisk, new MediaPoint(cx, cy - span), new MediaPoint(cx, cy + span));
                DrawDiamondStud(dc, cx, cy, 2.7 * scale, 5.2 * scale, core, gold);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx, cy - 9.2 * scale), 1.35 * scale, 1.35 * scale);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx, cy + 9.2 * scale), 1.35 * scale, 1.35 * scale);
            }
        }

        private static void DrawAstrolabeArcWithTicks(
            DrawingContext dc, double x0, double y0, double ctrlX, double ctrlY, double x1, double y1,
            int ticks, double tickDirY, double tickScale, double alphaScale)
        {
            StreamGeometry arcG = new StreamGeometry();
            using (StreamGeometryContext ctx = arcG.Open())
            {
                ctx.BeginFigure(new MediaPoint(x0, y0), false, false);
                ctx.QuadraticBezierTo(new MediaPoint(ctrlX, ctrlY), new MediaPoint(x1, y1), true, false);
            }
            arcG.Freeze();
            dc.DrawGeometry(null, MakePen(MakeBrush(ClampByte(55 * alphaScale), 255, 212, 120), 3.0, true), arcG);
            dc.DrawGeometry(null, MakePen(MakeBrush(ClampByte(165 * alphaScale), 248, 212, 134), 0.95, true), arcG);

            for (int i = 2; i < ticks; i++)
            {
                double t = (double)i / ticks;
                double omt = 1.0 - t;
                double px = omt * omt * x0 + 2 * omt * t * ctrlX + t * t * x1;
                double py = omt * omt * y0 + 2 * omt * t * ctrlY + t * t * y1;
                double tl = (i % 5 == 0) ? 5.6 : 2.7;
                double env = Math.Sin(t * Math.PI);
                byte ta = ClampByte(env * 168.0 * alphaScale);
                if (ta > 14)
                {
                    dc.DrawLine(MakePen(MakeBrush(ta, 252, 224, 154), (i % 5 == 0) ? 0.8 : 0.55, true),
                        new MediaPoint(px, py), new MediaPoint(px, py + tickDirY * tl * tickScale));
                }
            }
        }

        private static void DrawBokehOrb(DrawingContext dc, double cx, double cy, double r, byte a, byte cr, byte cg, byte cb)
        {
            if (a < 8 || r < 0.8) return;
            RadialGradientBrush rb = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.5),
                GradientOrigin = new MediaPoint(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(a, 255, 252, 245), 0.0));
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(a * 0.58), cr, cg, cb), 0.42));
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, cr, cg, cb), 1.0));
            rb.Freeze();
            dc.DrawEllipse(rb, null, new MediaPoint(cx, cy), r, r);
        }

        private static void DrawShootingStar(
            DrawingContext dc, double headX, double headY, double dxTail, double dyTail,
            double env, MediaColor tailCol, MediaColor headCol, double thickness)
        {
            if (env <= 0.02) return;
            LinearGradientBrush sb = new LinearGradientBrush(
                MediaColor.FromArgb(0, tailCol.R, tailCol.G, tailCol.B),
                MediaColor.FromArgb(ClampByte(205 * env), headCol.R, headCol.G, headCol.B),
                new MediaPoint(dxTail > 0 ? 1 : 0, dyTail > 0 ? 1 : 0),
                new MediaPoint(dxTail > 0 ? 0 : 1, dyTail > 0 ? 0 : 1));
            sb.Freeze();
            dc.DrawLine(MakePen(MakeBrush(ClampByte(55 * env), tailCol.R, tailCol.G, tailCol.B), thickness * 3.0, true),
                new MediaPoint(headX + dxTail * 0.65, headY + dyTail * 0.65), new MediaPoint(headX, headY));
            dc.DrawLine(MakePen(sb, thickness, true),
                new MediaPoint(headX + dxTail, headY + dyTail), new MediaPoint(headX, headY));
            // Trailing micro-spark droplets
            for (int k = 1; k <= 3; k++)
            {
                double tf = k * 0.24;
                double jx = Math.Sin(k * 5.1) * 2.2;
                double jy = Math.Cos(k * 4.3) * 2.2;
                dc.DrawEllipse(MakeBrush(ClampByte((150 - k * 36) * env), headCol.R, headCol.G, headCol.B), null,
                    new MediaPoint(headX + dxTail * tf + jx, headY + dyTail * tf + jy), 1.15 - k * 0.2, 1.15 - k * 0.2);
            }
            DrawBokehOrb(dc, headX, headY, thickness * 4.2, ClampByte(175 * env), tailCol.R, tailCol.G, tailCol.B);
            dc.DrawEllipse(MakeBrush(ClampByte(245 * env), 255, 253, 248), null, new MediaPoint(headX, headY), thickness * 1.15, thickness * 1.15);
        }

        private static void DrawDayAstrolabeOuterDecor(
            DrawingContext dc, double ox, double oy, double w, double h,
            double elapsed, double topScale, double clickBoost, bool isBox, double decorScale)
        {
            double notch = isBox ? 14.0 : Math.Max(9.0, Math.Min(15.0, h * 0.20));
            Geometry glowG = CreateAstrolabeFrameGeometry(ox - 2.4, oy - 2.4, w + 4.8, h + 4.8, notch + 1.5);
            Geometry outerG = CreateAstrolabeFrameGeometry(ox - 1.5, oy - 1.5, w + 3.0, h + 3.0, notch + 1.0);
            Geometry midG = CreateAstrolabeFrameGeometry(ox, oy, w, h, notch);

            // Multi-layered soft outer obsidian-gold halo around the astrolabe edge
            dc.DrawGeometry(null, MakePen(MakeBrush(38, 255, 206, 108), 8.5, true), glowG);
            dc.DrawGeometry(null, MakePen(MakeBrush(74, 255, 222, 140), 3.6, true), outerG);
            // Delicate recessed bronze filigree outer hairline
            dc.DrawGeometry(null, MakePen(MakeBrush(135, 198, 152, 78), 0.9, true), glowG);

            // Primary metallic champagne-gold perimeter sweep
            LinearGradientBrush goldRim = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0.0, 0.0),
                EndPoint = new MediaPoint(1.0, 1.0)
            };
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(248, 255, 244, 204), 0.00));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(228, 194, 148, 72), 0.24));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 250, 228), 0.48));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(222, 182, 134, 62), 0.72));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(248, 255, 238, 184), 1.00));
            goldRim.Freeze();
            dc.DrawGeometry(null, MakePen(goldRim, 1.65, true), midG);

            // Ornamental corner filigree: bright beads on all 8 notch vertices + nested diamond studs outside all 4 concave notches!
            double[] vx = new double[] { ox + notch, ox + w - notch, ox + notch, ox + w - notch, ox, ox + w, ox, ox + w };
            double[] vy = new double[] { oy, oy, oy + h, oy + h, oy + notch, oy + notch, oy + h - notch, oy + h - notch };
            for (int i = 0; i < 8; i++)
            {
                dc.DrawEllipse(MakeBrush(235, 255, 248, 218), null, new MediaPoint(vx[i], vy[i]), 1.65, 1.65);
            }
            double cOff = notch * 0.24;
            MediaColor studFill = MediaColor.FromArgb(240, 255, 246, 208);
            MediaColor studRim = MediaColor.FromArgb(220, 188, 138, 58);
            DrawDiamondStud(dc, ox + cOff, oy + cOff, 2.9, 2.9, studFill, studRim);
            DrawDiamondStud(dc, ox + w - cOff, oy + cOff, 2.9, 2.9, studFill, studRim);
            DrawDiamondStud(dc, ox + cOff, oy + h - cOff, 2.9, 2.9, studFill, studRim);
            DrawDiamondStud(dc, ox + w - cOff, oy + h - cOff, 2.9, 2.9, studFill, studRim);

            // Symmetrical mid-span filigree compass crests (top & bottom center; plus left & right on tall FileBox)
            if (w >= 180.0)
            {
                DrawCompassFinial(dc, ox + w * 0.5, oy - 1.2, true, isBox ? 1.05 : 1.15, 232);
                DrawCompassFinial(dc, ox + w * 0.5, oy + h + 1.2, true, isBox ? 1.0 : 1.05, 215);
            }
            if (isBox && h >= 200.0)
            {
                DrawCompassFinial(dc, ox - 1.2, oy + h * 0.5, false, 0.95, 212);
                DrawCompassFinial(dc, ox + w + 1.2, oy + h * 0.5, false, 0.95, 212);
            }

            // Moving metallic specular sheen gliding gently across the top rim like polished jewelry
            double topGlintT = (elapsed * 0.085 + 0.18) % 1.0;
            double gx = ox + notch + 18.0 + topGlintT * Math.Max(20.0, w - notch * 2.0 - 36.0);
            double gSpan = Math.Min(92.0, w * 0.16);
            LinearGradientBrush glintBr = CreateRibbonGradient(220, 255, 252, 236);
            dc.DrawLine(MakePen(glintBr, 2.1, true),
                new MediaPoint(Math.Max(ox + notch, gx - gSpan * 0.5), oy),
                new MediaPoint(Math.Min(ox + w - notch, gx + gSpan * 0.5), oy));

            if (!isBox)
            {
                double starScale = 0.78 + 0.24 * decorScale;
                double arcScale = topScale * Math.Min(1.25, 0.45 + 0.55 * decorScale);

                // Left sweeping golden astrolabe graduation arc (refined compact supporting arc)
                if (topScale > 0.05)
                {
                    double arcX0 = ox + 38.0;
                    double arcX1 = ox + Math.Min(w * 0.44, 285.0);
                    double arcCtrlX = (arcX0 + arcX1) * 0.46;
                    double leftPeak = Math.Min(oy - 10.0, 24.0 * arcScale);
                    double arcPeakY = oy - leftPeak;
                    DrawAstrolabeArcWithTicks(dc, arcX0, oy + 1.0, arcCtrlX, arcPeakY, arcX1, oy + 0.5, 24, -1.0, Math.Min(1.20, Math.Max(0.45, arcScale)), 1.0);

                    // Sliding gold planet bead + companion bead on left arc
                    double bt = 0.22 + 0.58 * (0.5 + 0.5 * Math.Sin(elapsed * 0.36));
                    double bomt = 1.0 - bt;
                    double bpx = bomt * bomt * arcX0 + 2 * bomt * bt * arcCtrlX + bt * bt * arcX1;
                    double bpy = bomt * bomt * (oy + 1.0) + 2 * bomt * bt * arcPeakY + bt * bt * (oy + 0.5);
                    DrawGoldOrb(dc, bpx, bpy, 3.1 * Math.Max(0.58, topScale) * starScale, 0.78);
                    DrawGoldOrb(dc, ox + Math.Min(w * 0.30, 196.0), oy - Math.Min(oy - 14.0, 12.0 * arcScale), 2.2 * Math.Max(0.58, topScale) * starScale, 0.58);
                }

                // Balancing right-side delicate astrolabe counter-arc + orbiting micro-bead + 4-point star
                if (topScale > 0.05 && w >= 440.0)
                {
                    double rx0 = ox + w - Math.Min(w * 0.34, 235.0);
                    double rx1 = ox + w - 26.0;
                    double rCtrlX = (rx0 + rx1) * 0.54;
                    double rightPeak = Math.Min(oy - 12.0, 17.5 * arcScale);
                    double rPeakY = oy - rightPeak;
                    DrawAstrolabeArcWithTicks(dc, rx0, oy + 0.5, rCtrlX, rPeakY, rx1, oy + 1.0, 16, -1.0, Math.Min(1.15, Math.Max(0.42, arcScale * 0.85)), 0.82);

                    double rbt = 0.25 + 0.55 * (0.5 + 0.5 * Math.Cos(elapsed * 0.31 + 1.2));
                    double romt = 1.0 - rbt;
                    double rbx = romt * romt * rx0 + 2 * romt * rbt * rCtrlX + rbt * rbt * rx1;
                    double rby = romt * romt * (oy + 0.5) + 2 * romt * rbt * rPeakY + rbt * rbt * (oy + 1.0);
                    DrawGoldOrb(dc, rbx, rby, 2.35 * Math.Max(0.55, topScale) * starScale, 0.65);

                    double rp = 0.70 + 0.30 * Math.Sin(elapsed * 2.1 + 0.8);
                    DrawFourPointStar(dc, ox + w - 54.0, oy - Math.Min(oy - 16.0, 10.5 * arcScale), 6.2 * rp * Math.Max(0.45, topScale) * starScale, 7.6 * rp * Math.Max(0.45, topScale) * starScale, 0.21,
                        MediaColor.FromArgb(245, 255, 252, 236), MediaColor.FromArgb(205, 255, 208, 112), 0, true);
                }

                // Bottom twin delicate interlaced golden orbital curves hugging the lower rim
                StreamGeometry bArc1 = new StreamGeometry();
                using (StreamGeometryContext ctx = bArc1.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + notch + 18.0, oy + h + 0.5), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.35, oy + h + 11.5), new MediaPoint(ox + w * 0.74, oy + h + 0.5), true, false);
                }
                bArc1.Freeze();
                dc.DrawGeometry(null, MakePen(CreateRibbonGradient(115, 248, 208, 126), 0.9, true), bArc1);

                StreamGeometry bArc2 = new StreamGeometry();
                using (StreamGeometryContext ctx = bArc2.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + w * 0.28, oy + h + 0.5), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.68, oy + h + 9.5), new MediaPoint(ox + w - notch - 14.0, oy + h + 0.5), true, false);
                }
                bArc2.Freeze();
                dc.DrawGeometry(null, MakePen(CreateRibbonGradient(95, 255, 232, 168), 0.75, true), bArc2);

                // Animated primary golden comet tail gliding along bottom edge + micro-spark trail!
                double cometT = (elapsed * 0.11 + 0.68) % 1.0;
                double headX = ox + notch + 24.0 + cometT * Math.Max(40.0, w - notch * 2.0 - 48.0);
                double headY = oy + h + 1.0;
                double tailLen = Math.Min(235.0, w * 0.36);
                double tailX = Math.Max(ox + notch, headX - tailLen);
                LinearGradientBrush tailBr = new LinearGradientBrush(
                    MediaColor.FromArgb(0, 255, 210, 110),
                    MediaColor.FromArgb(245, 255, 248, 214),
                    new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
                tailBr.Freeze();
                dc.DrawLine(MakePen(MakeBrush(65, 255, 206, 104), 5.2, true),
                    new MediaPoint(tailX + (headX - tailX) * 0.45, headY + 1.6), new MediaPoint(headX, headY));
                dc.DrawLine(MakePen(tailBr, 2.3, true), new MediaPoint(tailX, headY + 2.4), new MediaPoint(headX, headY));
                for (int sp = 0; sp < 9; sp++)
                {
                    double st = (sp + 0.5) / 9.0;
                    double sx = headX - st * (headX - tailX) * 0.88;
                    double sy = headY + st * 2.4 + Math.Sin(elapsed * 4.5 + sp * 2.3) * 4.8;
                    byte sa = ClampByte((1.0 - st) * 205.0);
                    dc.DrawEllipse(MakeBrush(sa, 255, 240, 188), null, new MediaPoint(sx, sy), (sp % 3 == 0) ? 1.3 : 0.8, (sp % 3 == 0) ? 1.3 : 0.8);
                }
                DrawBokehOrb(dc, headX, headY, 16.0, 178, 255, 218, 128);
                dc.DrawEllipse(MakeBrush(252, 255, 253, 238), null, new MediaPoint(headX, headY), 3.6, 2.1);

                // Floating golden star motes & subtle bokeh around outer conveyor perimeter (rich atmospheric depth!)
                for (int i = 0; i < 14; i++)
                {
                    double frac = (i + 0.45) / 14.0;
                    bool topSide = (i % 2 == 0);
                    double fx = ox + 16.0 + frac * Math.Max(20.0, w - 32.0) + Math.Sin(elapsed * 0.45 + i * 1.9) * 6.0;
                    double fy = topSide
                        ? (oy - (6.0 + (i % 4) * 5.2) * topScale + Math.Cos(elapsed * 0.8 + i) * 2.5)
                        : (oy + h + 5.0 + (i % 3) * 4.8 + Math.Sin(elapsed * 0.75 + i) * 2.2);
                    double tw = 0.42 + 0.58 * Math.Sin(elapsed * (1.7 + (i % 4) * 0.4) + i * 1.43);
                    if (i == 3 || i == 8 || i == 11)
                    {
                        double sr = (i == 8 ? 7.6 : 5.8) * tw * starScale * (topSide ? Math.Max(0.45, topScale) : 1.0);
                        DrawFourPointStar(dc, fx, fy, sr * 0.82, sr, 0.22,
                            MediaColor.FromArgb(ClampByte(235 * tw), 255, 251, 234),
                            MediaColor.FromArgb(ClampByte(185 * tw), 255, 206, 110), 0, i == 8);
                    }
                    else if (i % 5 == 0)
                    {
                        DrawBokehOrb(dc, fx, fy, (4.8 + (i % 2) * 2.0) * starScale, ClampByte(115 * tw), 255, 214, 130);
                    }
                    else
                    {
                        byte da = ClampByte(185 * tw);
                        MediaColor mc = (i % 4 == 1) ? MediaColor.FromArgb(da, 245, 190, 146)
                            : ((i % 6 == 2) ? MediaColor.FromArgb(da, 224, 236, 255) : MediaColor.FromArgb(da, 255, 236, 178));
                        double mr = ((i % 3 == 0) ? 1.55 : 1.05) * starScale;
                        dc.DrawEllipse(MakeBrush(mc.A, mc.R, mc.G, mc.B), null, new MediaPoint(fx, fy), mr, mr);
                    }
                }

                // Hero 3D Rotating Gold Armillary Sphere (~1.4x hero emphasis; compact supporting rim!)
                if (topScale > 0.05)
                {
                    double armScale = Math.Max(0.38, topScale) * decorScale;
                    double armR = Math.Min(60.0, 38.0 * armScale);
                    double armX = ox + 46.0;
                    double armY = oy - armR * 0.40;
                    DrawGoldArmillarySphere(dc, armX, armY, armR, elapsed + clickBoost * 2.8, false, clickBoost);
                }
            }
            else
            {
                double starScale = 0.78 + 0.24 * decorScale;
                // FileBox top delicate astrolabe tiara arc with ticks + gliding bead (compact)
                if (topScale > 0.25)
                {
                    double tx0 = ox + 34.0, tx1 = ox + w - 34.0;
                    double tPeak = oy - Math.Min(oy - 12.0, 14.0 * topScale * starScale);
                    DrawAstrolabeArcWithTicks(dc, tx0, oy, ox + w * 0.5, tPeak, tx1, oy, 20, -1.0, Math.Min(1.15, topScale * starScale * 0.85), 0.82);
                    double tbt = 0.2 + 0.6 * (0.5 + 0.5 * Math.Sin(elapsed * 0.34));
                    double omt = 1.0 - tbt;
                    double tbx = omt * omt * tx0 + 2 * omt * tbt * (ox + w * 0.5) + tbt * tbt * tx1;
                    double tby = omt * omt * oy + 2 * omt * tbt * tPeak + tbt * tbt * oy;
                    DrawGoldOrb(dc, tbx, tby, 2.4 * Math.Max(0.65, topScale) * starScale, 0.68);
                }

                // FileBox bottom twin interlaced orbital curves + sparkling stardust
                double arcY = oy + h + 2.0;
                StreamGeometry botArc = new StreamGeometry();
                using (StreamGeometryContext ctx = botArc.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + 20.0, arcY), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.48, arcY + 13.0), new MediaPoint(ox + w - 18.0, arcY - 2.0), true, false);
                }
                botArc.Freeze();
                dc.DrawGeometry(null, MakePen(MakeBrush(160, 248, 212, 134), 1.05, true), botArc);

                StreamGeometry botArc2 = new StreamGeometry();
                using (StreamGeometryContext ctx = botArc2.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + 56.0, arcY - 0.5), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.62, arcY + 8.5), new MediaPoint(ox + w - 28.0, arcY - 1.0), true, false);
                }
                botArc2.Freeze();
                dc.DrawGeometry(null, MakePen(MakeBrush(102, 255, 232, 172), 0.75, true), botArc2);

                // Subtle floating golden motes around FileBox top/bottom/sides
                for (int i = 0; i < 12; i++)
                {
                    double tw = 0.45 + 0.55 * Math.Sin(elapsed * (1.6 + (i % 3) * 0.45) + i * 1.7);
                    double mx, my;
                    if (i < 4) { mx = ox - 7.0 - (i % 2) * 5.0; my = oy + h * (0.20 + i * 0.20) + Math.Sin(elapsed + i) * 4.0; }
                    else if (i < 8) { mx = ox + w + 7.0 + (i % 2) * 5.0; my = oy + h * (0.18 + (i - 4) * 0.20) + Math.Cos(elapsed + i) * 4.0; }
                    else { mx = ox + 32.0 + (i - 8) * ((w - 64.0) / 3.0); my = oy + h + 8.0 + (i % 2) * 4.5; }
                    if (i % 4 == 1) DrawBokehOrb(dc, mx, my, 4.0, ClampByte(112 * tw), 255, 216, 132);
                    else dc.DrawEllipse(MakeBrush(ClampByte(188 * tw), 255, 238, 184), null, new MediaPoint(mx, my), 1.2, 1.2);
                }

                // Crisply pulsing 4-point golden starbursts framing FileBox corners
                double p = 0.76 + 0.24 * Math.Sin(elapsed * 2.0);
                double p2 = 0.72 + 0.28 * Math.Sin(elapsed * 2.4 + 1.4);
                DrawFourPointStar(dc, ox + w * 0.66, oy + h + 2.0, 9.6 * p * starScale, 11.4 * p * starScale, 0.20,
                    MediaColor.FromArgb(248, 255, 252, 234), MediaColor.FromArgb(215, 255, 206, 108), 0, true);
                DrawFourPointStar(dc, ox + w * 0.22, oy + h + 4.5, 5.8 * p2 * starScale, 7.0 * p2 * starScale, 0.22,
                    MediaColor.FromArgb(220, 255, 248, 224), MediaColor.FromArgb(180, 248, 204, 114), 0, false);
                DrawFourPointStar(dc, ox + 26.0, oy - 4.0 * topScale, 6.6 * p2 * starScale, 8.0 * p2 * starScale, 0.20,
                    MediaColor.FromArgb(230, 255, 250, 228), MediaColor.FromArgb(185, 250, 208, 116), 0, true);

                // Bottom-right perched hero 3D Gold Armillary Sphere (~1.4x emphasis)
                double boxArmR = Math.Min(48.0, 30.0 * decorScale);
                DrawGoldArmillarySphere(dc, ox + w - 1.0, oy + h - 1.0, boxArmR, elapsed + clickBoost * 2.8, false, clickBoost);
            }
        }

        private static void DrawNightNebulaOuterDecor(
            DrawingContext dc, double ox, double oy, double w, double h, double cornerRadius,
            double elapsed, double topScale, double clickBoost, bool isBox, double decorScale)
        {
            double r = isBox ? 14.0 : Math.Max(14.0, Math.Min(cornerRadius, h * 0.5));

            // Soft layered amethyst-violet outer nebula glow hugging the border
            Rect frameRect = new Rect(ox, oy, w, h);
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(46, 168, 92, 255), 12.0, true), frameRect, r, r);
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(92, 208, 150, 255), 4.8, true), frameRect, r, r);
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(234, 246, 230, 255), 1.45, true), frameRect, r, r);

            // Moving crystal specular highlight gliding along top neon rim
            double glintT = (elapsed * 0.095 + 0.42) % 1.0;
            double gx = ox + r + glintT * Math.Max(16.0, w - r * 2.0);
            double gSpan = Math.Min(88.0, w * 0.16);
            dc.DrawLine(MakePen(CreateRibbonGradient(230, 255, 250, 255), 2.2, true),
                new MediaPoint(Math.Max(ox + r, gx - gSpan * 0.5), oy),
                new MediaPoint(Math.Min(ox + w - r, gx + gSpan * 0.5), oy));

            // Flowing translucent silk nebula ribbons undulating along top & bottom edges (refined compact supporting ribbons)
            double waveBoost = Math.Min(1.18, 0.55 + 0.45 * decorScale);
            double starScale = 0.78 + 0.24 * decorScale;
            double maxWaveTop = (isBox ? 9.5 : 16.5) * Math.Max(0.45, topScale) * waveBoost;
            double maxWaveBot = (isBox ? 10.5 : 12.0) * waveBoost;

            DrawSilkNebulaRibbon(dc, ox - 8.0, ox + w + 8.0, oy - 3.5 * topScale, maxWaveTop, 2.2, elapsed * 0.85, 0.0, 1.0);
            DrawSilkNebulaRibbon(dc, ox + 6.0, ox + w - 4.0, oy - 1.8 * topScale, maxWaveTop * 0.72, 2.9, -elapsed * 0.65, 1.8, 0.82);
            DrawSilkNebulaRibbon(dc, ox - 4.0, ox + w + 6.0, oy + h + 2.0, maxWaveBot, 2.4, elapsed * 0.72, 2.7, 0.92);
            DrawSilkNebulaRibbon(dc, ox + 16.0, ox + w - 16.0, oy + h + 1.0, maxWaveBot * 0.62, 3.2, -elapsed * 0.58, 0.9, isBox ? 0.55 : 0.70);

            // Denser twinkling faceted 4-point crystal stars along the perimeter
            int starCount = isBox ? 11 : 16;
            for (int i = 0; i < starCount; i++)
            {
                double frac = (i + 0.45) / starCount;
                bool topSide = (i % 2 == 0);
                double sx = ox + 16.0 + frac * Math.Max(20.0, w - 32.0);
                double sy = topSide
                    ? (oy - (6.5 + (i % 4) * 5.6) * topScale * waveBoost)
                    : (oy + h + 4.5 + (i % 3) * 5.2 * waveBoost);
                double pulse = 0.55 + 0.45 * Math.Sin(elapsed * (1.8 + (i % 5) * 0.42) + i * 1.29);
                double sz = ((i % 5 == 2) ? 9.6 : ((i % 3 == 0) ? 6.8 : 4.8)) * starScale;
                MediaColor rimC = (i % 4 == 1)
                    ? MediaColor.FromArgb(ClampByte(205 * pulse), 255, 166, 240)
                    : ((i % 5 == 0) ? MediaColor.FromArgb(ClampByte(195 * pulse), 162, 218, 255)
                        : MediaColor.FromArgb(ClampByte(208 * pulse), 210, 148, 255));
                DrawFourPointStar(dc, sx, sy, sz * 0.75 * pulse, sz * pulse, 0.22,
                    MediaColor.FromArgb(ClampByte(245 * pulse), 255, 250, 255), rimC, 0, sz >= 6.0);
            }

            // Extra outer floating cosmic bokeh orbs & drifting stardust around left/right/top/bottom aura
            int outerMotes = isBox ? 16 : 18;
            for (int m = 0; m < outerMotes; m++)
            {
                double tw = 0.38 + 0.62 * Math.Sin(elapsed * (1.4 + (m % 4) * 0.45) + m * 2.13);
                double mx, my;
                if (isBox && m < 8)
                {
                    bool leftS = (m < 4);
                    mx = leftS ? (ox - 8.0 - (m % 3) * 5.0) : (ox + w + 8.0 + (m % 3) * 5.0);
                    my = oy + h * (0.16 + (m % 4) * 0.22) + Math.Sin(elapsed * 0.7 + m) * 5.5;
                }
                else
                {
                    double f = ((m * 37 + 13) % 100) / 100.0;
                    bool topS = (m % 2 == 0);
                    mx = ox - 6.0 + f * (w + 12.0) + Math.Sin(elapsed * 0.42 + m) * 5.0;
                    my = topS
                        ? (oy - (10.0 + (m % 4) * 6.0) * topScale)
                        : (oy + h + 8.0 + (m % 3) * 5.5);
                }
                if (m % 3 == 0)
                {
                    byte cr = (m % 6 == 0) ? (byte)248 : (byte)176;
                    byte cg = (m % 6 == 0) ? (byte)154 : (byte)204;
                    byte cb = (byte)255;
                    DrawBokehOrb(dc, mx, my, 4.4 + (m % 3) * 1.4, ClampByte(118 * tw), cr, cg, cb);
                }
                else
                {
                    byte da = ClampByte(205 * tw);
                    MediaColor mc = (m % 4 == 1) ? MediaColor.FromArgb(da, 255, 192, 248)
                        : ((m % 4 == 2) ? MediaColor.FromArgb(da, 174, 224, 255) : MediaColor.FromArgb(da, 255, 250, 255));
                    dc.DrawEllipse(MakeBrush(mc.A, mc.R, mc.G, mc.B), null, new MediaPoint(mx, my), (m % 2 == 0) ? 1.3 : 0.85, (m % 2 == 0) ? 1.3 : 0.85);
                }
            }

            // Hero Multi-Faceted Amethyst Crystal Crescent Moon (~1.4x hero emphasis)
            if (!isBox)
            {
                if (topScale > 0.05)
                {
                    double moonScale = Math.Max(0.38, topScale) * decorScale;
                    double moonR = Math.Min(56.0, 35.0 * moonScale);
                    DrawCrystalCrescentMoon(dc, ox + 34.0, oy - moonR * 0.38, moonR, elapsed, false, false, clickBoost);
                }
            }
            else
            {
                // Bottom-right mirrored hero crystal crescent matching Image 2 FileBox (~1.4x emphasis)
                double boxMoonR = Math.Min(48.0, 31.0 * decorScale);
                DrawCrystalCrescentMoon(dc, ox + w - 1.0, oy + h - 3.0, boxMoonR, elapsed, true, false, clickBoost);
            }
        }

        private static void DrawSilkNebulaRibbon(
            DrawingContext dc, double x0, double x1, double baseY, double amp, double cycles,
            double phase, double seedOffset, double alphaScale)
        {
            double span = x1 - x0;
            if (span < 20.0) return;
            int segs = 36;
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                for (int i = 0; i <= segs; i++)
                {
                    double t = (double)i / segs;
                    double env = Math.Sin(t * Math.PI); // taper smoothly at ends
                    double y = baseY
                        - Math.Sin(t * Math.PI * 2.0 * cycles + phase + seedOffset) * amp * env
                        - Math.Cos(t * Math.PI * 2.0 * (cycles * 0.55) - phase * 0.7 + seedOffset) * (amp * 0.38) * env;
                    MediaPoint pt = new MediaPoint(x0 + t * span, y);
                    if (i == 0) ctx.BeginFigure(pt, false, false);
                    else ctx.LineTo(pt, true, false);
                }
            }
            sg.Freeze();

            // Multi-pass additive-look silk veil: diffuse violet fog -> orchid glow -> bright lilac -> razor white filament
            LinearGradientBrush fogBr = CreateRibbonGradient(ClampByte(46 * alphaScale), 168, 92, 255);
            LinearGradientBrush midBr = CreateRibbonGradient(ClampByte(98 * alphaScale), 214, 146, 255);
            LinearGradientBrush coreBr = CreateRibbonGradient(ClampByte(185 * alphaScale), 248, 224, 255);
            LinearGradientBrush wireBr = CreateRibbonGradient(ClampByte(235 * alphaScale), 255, 252, 255);

            dc.DrawGeometry(null, MakePen(fogBr, 8.5, true), sg);
            dc.DrawGeometry(null, MakePen(midBr, 3.8, true), sg);
            dc.DrawGeometry(null, MakePen(coreBr, 1.5, true), sg);
            dc.DrawGeometry(null, MakePen(wireBr, 0.65, true), sg);

            // Denser multi-hue glowing stardust specks clinging around the silk wave
            int dust = 26;
            for (int d = 1; d < dust; d++)
            {
                double t = (double)d / dust;
                double env = Math.Sin(t * Math.PI);
                double y = baseY
                    - Math.Sin(t * Math.PI * 2.0 * cycles + phase + seedOffset) * amp * env
                    - Math.Cos(t * Math.PI * 2.0 * (cycles * 0.55) - phase * 0.7 + seedOffset) * (amp * 0.38) * env;
                double dy = Math.Sin(d * 7.3 + seedOffset) * 8.5 * env;
                double tw = 0.40 + 0.60 * Math.Sin(phase * 2.4 + d * 1.65);
                byte da = ClampByte(232 * alphaScale * env * tw);
                if (da > 18)
                {
                    double dr = (d % 4 == 0) ? 1.55 : ((d % 2 == 0) ? 1.05 : 0.75);
                    MediaColor dcCol = (d % 5 == 0) ? MediaColor.FromArgb(da, 255, 186, 246)
                        : ((d % 5 == 2) ? MediaColor.FromArgb(da, 174, 226, 255) : MediaColor.FromArgb(da, 255, 250, 255));
                    dc.DrawEllipse(MakeBrush(dcCol.A, dcCol.R, dcCol.G, dcCol.B), null, new MediaPoint(x0 + t * span, y + dy), dr, dr);
                }
            }
        }

        private static LinearGradientBrush CreateRibbonGradient(byte peakA, byte r, byte g, byte b)
        {
            LinearGradientBrush lg = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0.0, 0.5),
                EndPoint = new MediaPoint(1.0, 0.5)
            };
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, r, g, b), 0.0));
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(peakA, r, g, b), 0.16));
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(peakA, r, g, b), 0.84));
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, r, g, b), 1.0));
            lg.Freeze();
            return lg;
        }

        // ==================== INNER GLASS BORDER OVERLAY (SHARP DOUBLE BEVEL) ====================

        public static DrawingImage BuildInnerStarryBorderDrawing(double w, double h, double cornerRadius, bool isDay, bool isBox)
        {
            if (w < 24 || h < 20) return null;
            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                if (isDay)
                {
                    // Triple-tier precision Baroque astrolabe inner frame with engraved astronomical scale ticks!
                    double notch = isBox ? 14.0 : Math.Max(9.0, Math.Min(15.0, h * 0.20));
                    Geometry outer = CreateAstrolabeFrameGeometry(0.8, 0.8, w - 1.6, h - 1.6, notch);
                    Geometry groove = CreateAstrolabeFrameGeometry(2.7, 2.7, Math.Max(4.0, w - 5.4), Math.Max(4.0, h - 5.4), Math.Max(3.0, notch - 1.2));
                    Geometry inner = CreateAstrolabeFrameGeometry(5.0, 5.0, Math.Max(4.0, w - 10.0), Math.Max(4.0, h - 10.0), Math.Max(3.0, notch - 2.6));

                    // Top & bottom subtle warm metallic sheen gradients for luxury depth
                    LinearGradientBrush topSheen = new LinearGradientBrush(
                        MediaColor.FromArgb(42, 255, 236, 186),
                        MediaColor.FromArgb(0, 255, 224, 156), 90);
                    topSheen.Freeze();
                    dc.DrawGeometry(topSheen, null, CreateAstrolabeFrameGeometry(1.0, 1.0, w - 2.0, Math.Min(h * 0.44, 34.0), Math.Min(notch, 10.0)));

                    LinearGradientBrush botSheen = new LinearGradientBrush(
                        MediaColor.FromArgb(0, 255, 214, 132),
                        MediaColor.FromArgb(26, 255, 214, 132), 90);
                    botSheen.Freeze();
                    dc.DrawRectangle(botSheen, null, new Rect(notch, Math.Max(1.0, h - 18.0), Math.Max(2.0, w - notch * 2.0), 17.0));

                    LinearGradientBrush outerBr = new LinearGradientBrush
                    {
                        StartPoint = new MediaPoint(0, 0),
                        EndPoint = new MediaPoint(1, 1)
                    };
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(250, 255, 244, 206), 0.00));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(222, 194, 148, 76), 0.30));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(252, 255, 248, 226), 0.56));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(218, 180, 136, 66), 0.82));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(248, 255, 238, 186), 1.00));
                    outerBr.Freeze();

                    dc.DrawGeometry(null, MakePen(outerBr, 1.6, true), outer);
                    dc.DrawGeometry(null, MakePen(MakeBrush(135, 62, 42, 16), 1.25, true), groove);
                    dc.DrawGeometry(null, MakePen(MakeBrush(132, 255, 236, 182), 0.82, true), inner);

                    // Fine etched watchmaker astronomical degree ticks inside the top & bottom straight rails
                    double txStart = notch + 14.0;
                    double txEnd = w - notch - 14.0;
                    if (txEnd > txStart + 40.0)
                    {
                        double step = 9.0;
                        int idx = 0;
                        MediaPen minorTick = MakePen(MakeBrush(54, 255, 228, 160), 0.55, false);
                        MediaPen majorTick = MakePen(MakeBrush(112, 255, 240, 192), 0.78, false);
                        for (double tx = txStart; tx <= txEnd; tx += step)
                        {
                            // Leave clean breathing gap around top/bottom center compass crest
                            if (Math.Abs(tx - w * 0.5) < 20.0) { idx++; continue; }
                            bool major = (idx % 4 == 0);
                            double tl = major ? 4.2 : 2.1;
                            MediaPen tp = major ? majorTick : minorTick;
                            dc.DrawLine(tp, new MediaPoint(tx, 1.6), new MediaPoint(tx, 1.6 + tl));
                            dc.DrawLine(tp, new MediaPoint(tx, h - 1.6), new MediaPoint(tx, h - 1.6 - tl));
                            idx++;
                        }
                    }

                    // On tall FileBox/Popup: delicate vertical side graduation ticks too
                    if (isBox && h > 160.0)
                    {
                        double tyStart = notch + 18.0;
                        double tyEnd = h - notch - 18.0;
                        MediaPen sMinor = MakePen(MakeBrush(46, 255, 228, 160), 0.55, false);
                        MediaPen sMajor = MakePen(MakeBrush(96, 255, 240, 192), 0.75, false);
                        int syIdx = 0;
                        for (double ty = tyStart; ty <= tyEnd; ty += 11.0)
                        {
                            if (Math.Abs(ty - h * 0.5) < 20.0) { syIdx++; continue; }
                            bool maj = (syIdx % 4 == 0);
                            double tl = maj ? 3.8 : 1.9;
                            dc.DrawLine(maj ? sMajor : sMinor, new MediaPoint(1.6, ty), new MediaPoint(1.6 + tl, ty));
                            dc.DrawLine(maj ? sMajor : sMinor, new MediaPoint(w - 1.6, ty), new MediaPoint(w - 1.6 - tl, ty));
                            syIdx++;
                        }
                    }

                    // Delicate inner corner diamond pins accenting the 4 concave notches
                    double pinOff = notch + 2.5;
                    MediaColor pFill = MediaColor.FromArgb(215, 255, 246, 212);
                    MediaColor pRim = MediaColor.FromArgb(165, 212, 166, 82);
                    DrawDiamondStud(dc, pinOff, 5.0, 2.2, 1.5, pFill, pRim);
                    DrawDiamondStud(dc, w - pinOff, 5.0, 2.2, 1.5, pFill, pRim);
                    DrawDiamondStud(dc, pinOff, h - 5.0, 2.2, 1.5, pFill, pRim);
                    DrawDiamondStud(dc, w - pinOff, h - 5.0, 2.2, 1.5, pFill, pRim);

                    // Subtle side-rail gold micro accent caps (conveyor left & right vertical faces)
                    if (!isBox && h >= 52.0)
                    {
                        DrawDiamondStud(dc, 5.0, h * 0.5, 1.6, 3.2, pFill, pRim);
                        DrawDiamondStud(dc, w - 5.0, h * 0.5, 1.6, 3.2, pFill, pRim);
                    }
                }
                else
                {
                    double r = isBox ? 14.0 : Math.Max(14.0, Math.Min(cornerRadius, h * 0.5));
                    Rect ro = new Rect(0.8, 0.8, w - 1.6, h - 1.6);
                    Rect ri = new Rect(3.4, 3.4, Math.Max(4.0, w - 6.8), Math.Max(4.0, h - 6.8));

                    // Luminous lilac-violet inner rim bloom + double crystalline hairline
                    dc.DrawRoundedRectangle(null, MakePen(MakeBrush(78, 198, 132, 255), 4.4, true), ro, r, r);
                    LinearGradientBrush neon = new LinearGradientBrush(
                        MediaColor.FromArgb(248, 255, 248, 255),
                        MediaColor.FromArgb(222, 198, 140, 255), 35);
                    neon.Freeze();
                    dc.DrawRoundedRectangle(null, MakePen(neon, 1.45, true), ro, r, r);
                    dc.DrawRoundedRectangle(null, MakePen(MakeBrush(100, 242, 212, 255), 0.78, true), ri, Math.Max(2.0, r - 2.6), Math.Max(2.0, r - 2.6));
                }
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            return di;
        }

        // ==================== SIGNATURE SPECIAL HOVER GLOW FRAME ====================

        public static DrawingImage GetStarryHoverDrawing(double w, double h, bool isDay, bool isFolder)
        {
            int iw = Math.Max(24, (int)Math.Round(w));
            int ih = Math.Max(24, (int)Math.Round(h));
            string key = string.Format("{0}|{1}|{2}|{3}", iw, ih, isDay ? "D" : "N", isFolder ? "F" : "A");
            DrawingImage cached;
            if (_staticHoverCache.TryGetValue(key, out cached)) return cached;

            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                DrawStarryHoverEffect(dc, 0, 0, iw, ih, isDay, isFolder, 0.0);
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            if (_staticHoverCache.Count > 48) _staticHoverCache.Clear();
            _staticHoverCache[key] = di;
            return di;
        }

        public static void DrawStarryHoverEffect(
            DrawingContext dc, double x, double y, double w, double h, bool isDay, bool isFolder, double phaseRad)
        {
            double cr = Math.Max(9.0, Math.Min(13.0, Math.Min(w, h) * 0.22));
            Rect r = new Rect(x, y, w, h);
            double pulse = 0.88 + 0.12 * Math.Sin(phaseRad * 3.0);

            if (isDay)
            {
                // ---- DAY HOVER: Obsidian Gold double frame + 4 crisp white-gold L-brackets + orbital dust + bottom starburst (Image 1!) ----
                RadialGradientBrush backGlow = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.56),
                    GradientOrigin = new MediaPoint(0.5, 0.72),
                    RadiusX = 0.78,
                    RadiusY = 0.78
                };
                backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(118, 255, 212, 122), 0.0));
                backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(46, 212, 158, 66), 0.62));
                backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, 120, 86, 36), 1.0));
                backGlow.Freeze();
                dc.DrawRoundedRectangle(backGlow, null, r, cr, cr);

                // Multi-pass warm champagne-gold glowing frame
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(62, 255, 206, 108), 5.6, true), r, cr, cr);
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(135, 255, 224, 146), 2.8, true), r, cr, cr);

                LinearGradientBrush rimGrad = new LinearGradientBrush(
                    MediaColor.FromArgb(250, 255, 246, 212),
                    MediaColor.FromArgb(230, 220, 174, 88), 45);
                rimGrad.Freeze();
                dc.DrawRoundedRectangle(null, MakePen(rimGrad, 1.35, true), r, cr, cr);

                // Recessed inner fine metallic ring
                Rect rIn = new Rect(x + 2.8, y + 2.8, Math.Max(4.0, w - 5.6), Math.Max(4.0, h - 5.6));
                double crIn = Math.Max(6.0, cr - 2.6);
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(120, 255, 236, 184), 0.7, true), rIn, crIn, crIn);

                // 4 signature razor-sharp white-gold inner corner L-bracket accents (Image 1 VS Code close-up!)
                double ins = Math.Max(4.0, Math.Min(7.0, Math.Min(w, h) * 0.055));
                double arm = Math.Max(9.0, Math.Min(22.0, Math.Min(w, h) * 0.18));
                double br = Math.Max(4.0, cr - ins);
                MediaPen bracketPen = MakePen(MakeBrush(244, 255, 251, 234), Math.Max(1.25, Math.Min(2.2, Math.Min(w, h) * 0.018)), true);
                DrawCornerBracket(dc, x + ins, y + ins, arm, br, 1, 1, bracketPen);
                DrawCornerBracket(dc, x + w - ins, y + ins, arm, br, -1, 1, bracketPen);
                DrawCornerBracket(dc, x + ins, y + h - ins, arm, br, 1, -1, bracketPen);
                DrawCornerBracket(dc, x + w - ins, y + h - ins, arm, br, -1, -1, bracketPen);

                // Twin sweeping golden orbital ellipses + tiny planet beads + gold dust at bottom edge
                double cx = x + w * 0.5;
                double by = y + h + 0.5;
                double orbRy = Math.Max(5.2, Math.Min(11.0, h * 0.075));
                dc.DrawEllipse(null, MakePen(MakeBrush(145, 255, 222, 142), 0.85, true), new MediaPoint(cx, by), w * 0.56, orbRy);
                dc.DrawEllipse(null, MakePen(MakeBrush(92, 255, 206, 118), 0.65, true), new MediaPoint(cx, by + 1.2), w * 0.68, orbRy * 1.38);

                double o1 = phaseRad * 1.15 + 0.35;
                double o2 = -phaseRad * 0.85 + 2.55;
                double beadBase = Math.Max(1.9, Math.Min(3.4, Math.Min(w, h) * 0.025));
                DrawGoldOrb(dc, cx + Math.Cos(o1) * (w * 0.52), by + Math.Sin(o1) * (orbRy * 0.92), beadBase, 0.78);
                DrawGoldOrb(dc, cx + Math.Cos(o2) * (w * 0.62), by + 1.2 + Math.Sin(o2) * (orbRy * 1.22), beadBase * 0.76, 0.62);

                // Glittering fine gold dust speckles under the frame
                for (int d = 0; d < 16; d++)
                {
                    double dt = (d - 7.5) / 7.5;
                    double dx = cx + dt * (w * 0.60);
                    double dy = by - 2.0 + Math.Sin(d * 2.4 + phaseRad) * (orbRy * 0.92) + (1.0 - Math.Abs(dt)) * 1.5;
                    byte da = ClampByte((1.0 - Math.Abs(dt) * 0.62) * 212.0);
                    double dr = (d % 3 == 0) ? 1.2 : 0.75;
                    dc.DrawEllipse(MakeBrush(da, 255, 238, 186), null, new MediaPoint(dx, dy), dr, dr);
                }

                // Bottom-center blazing golden 4-point faceted starburst (+ micro diagonal spikes!)
                double srBase = Math.Max(8.6, Math.Min(21.0, Math.Min(w, h) * (isFolder ? 0.115 : 0.145)));
                double sr = srBase * pulse;
                DrawFourPointStar(dc, cx, by - 0.5, sr * 0.50, sr * 0.50, 0.25,
                    MediaColor.FromArgb(215, 255, 246, 208), MediaColor.FromArgb(175, 255, 198, 92), 45, false);
                DrawFourPointStar(dc, cx, by - 0.5, sr * 0.96, sr * 1.14, 0.22,
                    MediaColor.FromArgb(255, 255, 253, 242), MediaColor.FromArgb(242, 255, 206, 104), 0, true);
            }
            else
            {
                // ---- NIGHT HOVER: Amethyst-white double neon frame + upward stardust wing arcs + bottom diamond star (Image 2!) ----
                RadialGradientBrush backGlow = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.54),
                    GradientOrigin = new MediaPoint(0.5, 0.66),
                    RadiusX = 0.80,
                    RadiusY = 0.80
                };
                if (isFolder)
                {
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(132, 238, 138, 255), 0.0));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(62, 166, 92, 246), 0.60));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(22, 92, 46, 178), 1.0));
                }
                else
                {
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(118, 204, 136, 255), 0.0));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 146, 82, 240), 0.60));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, 86, 42, 166), 1.0));
                }
                backGlow.Freeze();
                dc.DrawRoundedRectangle(backGlow, null, r, cr, cr);

                // Multi-pass luminous lilac-white neon border
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(68, 186, 108, 255), 6.2, true), r, cr, cr);
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(142, 224, 172, 255), 2.9, true), r, cr, cr);

                LinearGradientBrush rimGrad = new LinearGradientBrush
                {
                    StartPoint = new MediaPoint(0.0, 0.0),
                    EndPoint = new MediaPoint(1.0, 1.0)
                };
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(252, 255, 250, 255), 0.00));
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(215, 206, 146, 255), 0.35));
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(250, 255, 232, 255), 0.70));
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 252, 255), 1.00));
                rimGrad.Freeze();
                dc.DrawRoundedRectangle(null, MakePen(rimGrad, 1.45, true), r, cr, cr);

                // Subtle inner crystal bevel
                Rect rIn = new Rect(x + 2.4, y + 2.4, Math.Max(4.0, w - 4.8), Math.Max(4.0, h - 4.8));
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(110, 255, 240, 255), 0.7, true), rIn, Math.Max(6.0, cr - 2.2), Math.Max(6.0, cr - 2.2));

                // Sweeping upward twin translucent stardust wing arcs hugging bottom edge (Image 2 close-up!)
                double cx = x + w * 0.5;
                double by = y + h + 0.5;
                StreamGeometry leftWing = new StreamGeometry();
                using (StreamGeometryContext ctx = leftWing.Open())
                {
                    ctx.BeginFigure(new MediaPoint(cx, by + 1.0), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(x + 2.0, by + 4.5), new MediaPoint(x - 7.0, y + h - 10.0), true, false);
                }
                leftWing.Freeze();
                StreamGeometry rightWing = new StreamGeometry();
                using (StreamGeometryContext ctx = rightWing.Open())
                {
                    ctx.BeginFigure(new MediaPoint(cx, by + 1.0), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(x + w - 2.0, by + 4.5), new MediaPoint(x + w + 7.0, y + h - 10.0), true, false);
                }
                rightWing.Freeze();
                MediaPen wingGlow = MakePen(MakeBrush(90, 220, 152, 255), 3.0, true);
                MediaPen wingCore = MakePen(MakeBrush(195, 255, 242, 255), 0.9, true);
                dc.DrawGeometry(null, wingGlow, leftWing);
                dc.DrawGeometry(null, wingCore, leftWing);
                dc.DrawGeometry(null, wingGlow, rightWing);
                dc.DrawGeometry(null, wingCore, rightWing);

                // Swirling lilac-pink micro-sparkles around bottom stardust wings
                for (int d = 0; d < 14; d++)
                {
                    double dt = (d - 6.5) / 6.5;
                    double dx = cx + dt * (w * 0.62);
                    double lift = dt * dt * 10.5;
                    double dy = by + 2.5 - lift + Math.Sin(d * 3.1 + phaseRad) * 3.2;
                    byte da = ClampByte((1.0 - Math.Abs(dt) * 0.55) * 215.0);
                    double dr = (d % 3 == 0) ? 1.15 : 0.72;
                    MediaColor sc = (d % 2 == 0) ? MediaColor.FromArgb(da, 255, 248, 255) : MediaColor.FromArgb(da, 242, 168, 255);
                    dc.DrawEllipse(MakeBrush(sc.A, sc.R, sc.G, sc.B), null, new MediaPoint(dx, dy), dr, dr);
                }

                // Bottom-center radiant faceted diamond 4-point star
                double srBase = Math.Max(8.6, Math.Min(22.0, Math.Min(w, h) * (isFolder ? 0.11 : 0.145)));
                double sr = srBase * pulse;
                DrawFourPointStar(dc, cx, by, sr * 0.78, sr * 1.18, 0.24,
                    MediaColor.FromArgb(255, 255, 252, 255), MediaColor.FromArgb(242, 208, 138, 255), 0, true);

                // Extra crisp top-right corner sparkle glint on hovered FileBox folder (matches "设计" in Image 2!)
                if (isFolder)
                {
                    double topS = Math.Max(4.8, Math.Min(9.0, Math.Min(w, h) * 0.055)) * pulse;
                    DrawFourPointStar(dc, x + w - 9.0, y + 8.0, topS * 0.80, topS * 1.08, 0.20,
                        MediaColor.FromArgb(255, 255, 252, 255), MediaColor.FromArgb(232, 248, 172, 255), 0, true);
                }
            }
        }

        private static void DrawCornerBracket(DrawingContext dc, double cx, double cy, double arm, double r, double sx, double sy, MediaPen pen)
        {
            double rr = Math.Min(r, arm * 0.85);
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(new MediaPoint(cx + sx * arm, cy), false, false);
                ctx.LineTo(new MediaPoint(cx + sx * rr, cy), true, false);
                SweepDirection sweep = (sx * sy > 0) ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
                ctx.ArcTo(new MediaPoint(cx, cy + sy * rr), new System.Windows.Size(rr, rr), 0, false, sweep, true, false);
                ctx.LineTo(new MediaPoint(cx, cy + sy * arm), true, false);
            }
            sg.Freeze();
            dc.DrawGeometry(null, pen, sg);
        }

        // ==================== CUSTOM THEMED GLASS FOLDER ICONS (FILEBOX) ====================

        public static ImageSource GetStarryFolderIcon(bool isDay, int variantIndex, bool hovered)
        {
            int v = Math.Abs(variantIndex) % 3;
            string key = string.Format("{0}|{1}|{2}", isDay ? "D" : "N", v, hovered ? "H" : "R");
            DrawingImage cached;
            if (_folderIconCache.TryGetValue(key, out cached)) return cached;

            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                // Draw on normalized 64x64 coordinate canvas
                DrawGlassFolderIcon(dc, 64.0, isDay, v, hovered);
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            _folderIconCache[key] = di;
            return di;
        }

        private static void DrawGlassFolderIcon(DrawingContext dc, double s, bool isDay, int variant, bool hovered)
        {
            // Back tab silhouette
            StreamGeometry backGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = backGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(s * 0.08, s * 0.24), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.08, s * 0.16), new MediaPoint(s * 0.16, s * 0.16), true, false);
                ctx.LineTo(new MediaPoint(s * 0.36, s * 0.16), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.42, s * 0.16), new MediaPoint(s * 0.45, s * 0.22), true, false);
                ctx.LineTo(new MediaPoint(s * 0.48, s * 0.26), true, false);
                ctx.LineTo(new MediaPoint(s * 0.84, s * 0.26), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.92, s * 0.26), new MediaPoint(s * 0.92, s * 0.34), true, false);
                ctx.LineTo(new MediaPoint(s * 0.92, s * 0.78), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.92, s * 0.86), new MediaPoint(s * 0.84, s * 0.86), true, false);
                ctx.LineTo(new MediaPoint(s * 0.16, s * 0.86), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.08, s * 0.86), new MediaPoint(s * 0.08, s * 0.78), true, false);
            }
            backGeo.Freeze();

            Rect frontRect = new Rect(s * 0.08, s * 0.32, s * 0.84, s * 0.54);
            double fr = s * 0.085;
            RectangleGeometry frontClip = new RectangleGeometry(frontRect, fr, fr);
            frontClip.Freeze();

            MediaColor topC, botC, backC, rimC, accentC;
            if (isDay)
            {
                if (variant == 0)
                {
                    // Smoked Obsidian-Gold ("学习")
                    backC = MediaColor.FromArgb(205, 86, 68, 42);
                    topC = MediaColor.FromArgb(195, 138, 108, 64);
                    botC = MediaColor.FromArgb(215, 58, 46, 30);
                    rimC = MediaColor.FromArgb(235, 244, 212, 148);
                    accentC = MediaColor.FromArgb(230, 255, 224, 148);
                }
                else if (variant == 1)
                {
                    // Warm Imperial Champagne Gold ("设计")
                    backC = MediaColor.FromArgb(220, 178, 128, 56);
                    topC = MediaColor.FromArgb(228, 245, 198, 112);
                    botC = MediaColor.FromArgb(228, 146, 98, 38);
                    rimC = MediaColor.FromArgb(250, 255, 244, 206);
                    accentC = MediaColor.FromArgb(245, 255, 242, 194);
                }
                else
                {
                    // Champagne Rose-Platinum ("项目")
                    backC = MediaColor.FromArgb(205, 136, 116, 96);
                    topC = MediaColor.FromArgb(212, 222, 198, 168);
                    botC = MediaColor.FromArgb(212, 118, 98, 82);
                    rimC = MediaColor.FromArgb(242, 255, 240, 218);
                    accentC = MediaColor.FromArgb(235, 255, 232, 190);
                }
                if (hovered)
                {
                    topC = LerpColor(topC, MediaColor.FromArgb(245, 255, 224, 148), 0.42);
                    botC = LerpColor(botC, MediaColor.FromArgb(238, 186, 132, 56), 0.35);
                    rimC = MediaColor.FromArgb(255, 255, 250, 228);
                }
            }
            else
            {
                if (variant == 0)
                {
                    // Amethyst Violet Galaxy ("学习")
                    backC = MediaColor.FromArgb(210, 128, 84, 226);
                    topC = MediaColor.FromArgb(214, 174, 122, 255);
                    botC = MediaColor.FromArgb(222, 92, 48, 186);
                    rimC = MediaColor.FromArgb(245, 242, 222, 255);
                    accentC = MediaColor.FromArgb(240, 234, 198, 255);
                }
                else if (variant == 1)
                {
                    // Rose-Crystal Pink Galaxy ("设计")
                    backC = MediaColor.FromArgb(218, 202, 98, 196);
                    topC = MediaColor.FromArgb(228, 252, 164, 232);
                    botC = MediaColor.FromArgb(226, 164, 66, 168);
                    rimC = MediaColor.FromArgb(252, 255, 236, 252);
                    accentC = MediaColor.FromArgb(248, 255, 224, 250);
                }
                else
                {
                    // Starlight Sapphire Blue Galaxy ("项目")
                    backC = MediaColor.FromArgb(210, 86, 114, 224);
                    topC = MediaColor.FromArgb(216, 142, 178, 255);
                    botC = MediaColor.FromArgb(222, 62, 82, 184);
                    rimC = MediaColor.FromArgb(245, 224, 238, 255);
                    accentC = MediaColor.FromArgb(240, 210, 232, 255);
                }
                if (hovered)
                {
                    topC = LerpColor(topC, MediaColor.FromArgb(245, 255, 206, 250), 0.35);
                    rimC = MediaColor.FromArgb(255, 255, 252, 255);
                }
            }

            // Soft aura behind hovered folder
            if (hovered)
            {
                RadialGradientBrush hg = new RadialGradientBrush(
                    MediaColor.FromArgb(105, rimC.R, rimC.G, rimC.B),
                    MediaColor.FromArgb(0, rimC.R, rimC.G, rimC.B));
                hg.Freeze();
                dc.DrawEllipse(hg, null, new MediaPoint(s * 0.5, s * 0.56), s * 0.54, s * 0.44);
            }

            // Back plate
            LinearGradientBrush backBr = new LinearGradientBrush(
                LerpColor(backC, MediaColor.FromArgb(backC.A, 255, 255, 255), 0.18), backC, 90);
            backBr.Freeze();
            dc.DrawGeometry(backBr, MakePen(MakeBrush(195, rimC.R, rimC.G, rimC.B), 1.05, true), backGeo);

            // Subtle inner glass document peek bar
            dc.DrawRoundedRectangle(MakeBrush(70, 255, 252, 248), null,
                new Rect(s * 0.14, s * 0.285, s * 0.72, s * 0.06), 2.0, 2.0);

            // Front translucent glass flap
            LinearGradientBrush frontBr = new LinearGradientBrush(topC, botC, 75);
            frontBr.Freeze();
            dc.DrawRoundedRectangle(frontBr, null, frontRect, fr, fr);

            dc.PushClip(frontClip);
            try
            {
                // Top glossy glass reflection sweep
                LinearGradientBrush topGlass = new LinearGradientBrush(
                    MediaColor.FromArgb(hovered ? (byte)115 : (byte)80, 255, 255, 255),
                    MediaColor.FromArgb(0, 255, 255, 255), 90);
                topGlass.Freeze();
                dc.DrawRectangle(topGlass, null, new Rect(frontRect.X, frontRect.Y, frontRect.Width, frontRect.Height * 0.45));

                if (isDay)
                {
                    // Twin delicate intersecting golden orbital wire arcs + tiny planet beads (Image 1 folders!)
                    dc.PushTransform(new RotateTransform(-16, s * 0.5, s * 0.62));
                    dc.DrawEllipse(null, MakePen(MakeBrush(185, accentC.R, accentC.G, accentC.B), 0.85, true),
                        new MediaPoint(s * 0.5, s * 0.62), s * 0.36, s * 0.11);
                    dc.Pop();

                    dc.PushTransform(new RotateTransform(14, s * 0.52, s * 0.64));
                    dc.DrawEllipse(null, MakePen(MakeBrush(125, accentC.R, accentC.G, accentC.B), 0.65, true),
                        new MediaPoint(s * 0.52, s * 0.64), s * 0.31, s * 0.085);
                    dc.Pop();

                    dc.DrawEllipse(MakeBrush(245, 255, 248, 224), null, new MediaPoint(s * 0.26, s * 0.68), 2.0, 2.0);
                    dc.DrawEllipse(MakeBrush(240, 255, 232, 168), null, new MediaPoint(s * 0.72, s * 0.53), 1.65, 1.65);
                    dc.DrawEllipse(MakeBrush(215, 255, 236, 182), null, new MediaPoint(s * 0.49, s * 0.70), 1.3, 1.3);
                    // Micro gold dust
                    double[] dx = new double[] { 0.20, 0.35, 0.42, 0.58, 0.66, 0.80, 0.31, 0.62 };
                    double[] dy = new double[] { 0.55, 0.74, 0.56, 0.66, 0.48, 0.60, 0.62, 0.76 };
                    for (int k = 0; k < dx.Length; k++)
                    {
                        dc.DrawEllipse(MakeBrush(155, 255, 240, 198), null, new MediaPoint(s * dx[k], s * dy[k]), 0.8, 0.8);
                    }
                }
                else
                {
                    // Diagonal luminous Milky Way stardust ribbon (Image 2 folders!)
                    StreamGeometry mw = new StreamGeometry();
                    using (StreamGeometryContext ctx = mw.Open())
                    {
                        ctx.BeginFigure(new MediaPoint(s * 0.04, s * 0.78), false, false);
                        ctx.QuadraticBezierTo(new MediaPoint(s * 0.48, s * 0.58), new MediaPoint(s * 0.96, s * 0.42), true, false);
                    }
                    mw.Freeze();
                    dc.DrawGeometry(null, MakePen(MakeBrush(75, 255, 224, 255), 8.5, true), mw);
                    dc.DrawGeometry(null, MakePen(MakeBrush(135, 255, 240, 255), 3.4, true), mw);
                    dc.DrawGeometry(null, MakePen(MakeBrush(195, 255, 252, 255), 1.0, true), mw);

                    // Twinkling white galaxy specks + tiny 4-point star
                    double[] sx = new double[] { 0.18, 0.28, 0.36, 0.44, 0.54, 0.63, 0.71, 0.80, 0.32, 0.59, 0.76, 0.23 };
                    double[] sy = new double[] { 0.71, 0.63, 0.68, 0.58, 0.62, 0.52, 0.56, 0.48, 0.52, 0.72, 0.66, 0.77 };
                    for (int k = 0; k < sx.Length; k++)
                    {
                        double rDot = (k % 3 == 0) ? 1.25 : 0.75;
                        dc.DrawEllipse(MakeBrush(225, 255, 250, 255), null, new MediaPoint(s * sx[k], s * sy[k]), rDot, rDot);
                    }
                    DrawFourPointStar(dc, s * 0.68, s * 0.51, 3.6, 4.4, 0.22,
                        MediaColor.FromArgb(245, 255, 252, 255), MediaColor.FromArgb(200, accentC.R, accentC.G, accentC.B), 0, false);
                }
            }
            finally
            {
                dc.Pop();
            }

            // Crisp specular rim on front glass flap + bright top crease line
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(rimC.A, rimC.R, rimC.G, rimC.B), hovered ? 1.55 : 1.2, true), frontRect, fr, fr);
            dc.DrawLine(MakePen(MakeBrush(215, 255, 252, 248), 0.9, true),
                new MediaPoint(s * 0.16, s * 0.325), new MediaPoint(s * 0.84, s * 0.325));
        }

        // ==================== MINI EMBLEMS (FILEBOX HEADER & SETTINGS LIVE PREVIEW) ====================

        public static ImageSource GetMiniEmblem(bool isDay, bool secondary)
        {
            string key = (isDay ? "D" : "N") + (secondary ? "2" : "1");
            DrawingImage cached;
            if (_miniEmblemCache.TryGetValue(key, out cached)) return cached;

            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                // Transparent bounds so Viewbox/Image centers accurately
                dc.DrawRectangle(MediaBrushes.Transparent, null, new Rect(0, 0, 32, 32));
                if (isDay)
                {
                    if (secondary)
                    {
                        DrawFourPointStar(dc, 16, 16, 10.5, 11.5, 0.22,
                            MediaColor.FromRgb(255, 252, 236), MediaColor.FromRgb(255, 206, 104), 0, true);
                    }
                    else
                    {
                        DrawGoldArmillarySphere(dc, 16, 16, 11.2, 0.65, true, 0.15);
                    }
                }
                else
                {
                    if (secondary)
                    {
                        DrawFourPointStar(dc, 16, 16, 9.5, 12.0, 0.22,
                            MediaColor.FromRgb(255, 250, 255), MediaColor.FromRgb(206, 142, 255), 0, true);
                    }
                    else
                    {
                        DrawCrystalCrescentMoon(dc, 16, 16, 10.8, 0.8, false, true, 0.15);
                    }
                }
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            _miniEmblemCache[key] = di;
            return di;
        }

        // ==================== INSIDE-GLASS COSMIC AMBIENT SCENE (BELOW APP ICONS) ====================

        public static void DrawCosmicAmbientScene(
            DrawingContext dc, double w, double h, bool isDay, double elapsed)
        {
            if (w < 40 || h < 28) return;

            if (isDay)
            {
                // Multi-tone warm obsidian-gold, subtle rose-bronze & soft amber atmospheric washes
                double d1 = Math.Sin(elapsed * 0.24) * 14.0;
                double d2 = Math.Cos(elapsed * 0.19) * 10.0;
                RadialGradientBrush gWarm = new RadialGradientBrush(
                    MediaColor.FromArgb(56, 255, 212, 122), MediaColor.FromArgb(0, 255, 196, 92));
                gWarm.Freeze();
                RadialGradientBrush gCopper = new RadialGradientBrush(
                    MediaColor.FromArgb(36, 242, 168, 118), MediaColor.FromArgb(0, 212, 128, 72));
                gCopper.Freeze();
                RadialGradientBrush gPlat = new RadialGradientBrush(
                    MediaColor.FromArgb(24, 214, 228, 255), MediaColor.FromArgb(0, 162, 182, 232));
                gPlat.Freeze();

                dc.DrawEllipse(gWarm, null, new MediaPoint(w * 0.12 + d1 * 0.5, h * 0.22), Math.Min(155, w * 0.30), Math.Max(48, h * 0.62));
                dc.DrawEllipse(gCopper, null, new MediaPoint(w * 0.52 + d2, h * 0.74), Math.Min(180, w * 0.32), Math.Max(44, h * 0.56));
                dc.DrawEllipse(gWarm, null, new MediaPoint(w * 0.86 - d1 * 0.4, h * 0.76), Math.Min(165, w * 0.30), Math.Max(46, h * 0.58));
                dc.DrawEllipse(gPlat, null, new MediaPoint(w * 0.72, h * 0.20), Math.Min(110, w * 0.22), Math.Max(34, h * 0.45));

                // Faint slowly rotating engraved celestial astrolabe compass rings inside the glass
                double dialR = (h > 140) ? Math.Min(w, h) * 0.28 : h * 0.62;
                double dialCx = (h > 140) ? (w * 0.52) : (w * 0.34);
                double dialCy = (h > 140) ? (h * 0.48) : (h * 0.58);
                dc.PushTransform(new RotateTransform(elapsed * 2.2, dialCx, dialCy));
                dc.DrawEllipse(null, MakePen(MakeBrush(26, 255, 224, 152), 0.75, true), new MediaPoint(dialCx, dialCy), dialR, dialR);
                dc.DrawEllipse(null, MakePen(MakeBrush(18, 255, 214, 134), 0.65, true), new MediaPoint(dialCx, dialCy), dialR * 0.74, dialR * 0.74);
                for (int t = 0; t < 16; t++)
                {
                    double a = t * (Math.PI * 2.0 / 16.0);
                    double r0 = dialR * ((t % 4 == 0) ? 0.84 : 0.92);
                    dc.DrawLine(MakePen(MakeBrush(t % 4 == 0 ? (byte)32 : (byte)18, 255, 228, 162), 0.6, false),
                        new MediaPoint(dialCx + Math.Cos(a) * r0, dialCy + Math.Sin(a) * r0),
                        new MediaPoint(dialCx + Math.Cos(a) * dialR, dialCy + Math.Sin(a) * dialR));
                }
                dc.Pop();

                // Secondary subtle partial meridian arc on right flank (balances wide conveyor)
                if (w > 420.0)
                {
                    double rx = w * 0.78, ry = h * 0.52, rr = dialR * 0.82;
                    dc.PushTransform(new RotateTransform(-elapsed * 1.6, rx, ry));
                    dc.DrawEllipse(null, MakePen(MakeBrush(20, 255, 222, 148), 0.65, true), new MediaPoint(rx, ry), rr, rr);
                    dc.Pop();
                }

                // Multi-branch refined constellations (with subtle node halos + varied star brightness)
                double[,] cPts = new double[,]
                {
                    { 0.13, 0.30 }, { 0.20, 0.58 }, { 0.27, 0.34 }, { 0.34, 0.60 }, { 0.41, 0.38 },
                    { 0.60, 0.28 }, { 0.67, 0.52 }, { 0.74, 0.30 }, { 0.82, 0.54 }, { 0.89, 0.26 }
                };
                MediaPen linePen = MakePen(MakeBrush(42, 255, 224, 152), 0.75, true);
                for (int c = 0; c < 4; c++)
                {
                    dc.DrawLine(linePen,
                        new MediaPoint(w * cPts[c, 0], h * cPts[c, 1]),
                        new MediaPoint(w * cPts[c + 1, 0], h * cPts[c + 1, 1]));
                    dc.DrawLine(linePen,
                        new MediaPoint(w * cPts[c + 5, 0], h * cPts[c + 5, 1]),
                        new MediaPoint(w * cPts[c + 6, 0], h * cPts[c + 6, 1]));
                }
                // Delicate cross-branch line for authentic star-chart character
                dc.DrawLine(MakePen(MakeBrush(26, 255, 220, 148), 0.6, true),
                    new MediaPoint(w * cPts[2, 0], h * cPts[2, 1]), new MediaPoint(w * cPts[4, 0], h * cPts[4, 1]));
                dc.DrawLine(MakePen(MakeBrush(26, 255, 220, 148), 0.6, true),
                    new MediaPoint(w * cPts[6, 0], h * cPts[6, 1]), new MediaPoint(w * cPts[9, 0], h * cPts[9, 1]));

                for (int i = 0; i < 10; i++)
                {
                    double tw = 0.45 + 0.55 * Math.Sin(elapsed * (1.35 + (i % 3) * 0.35) + i * 1.13);
                    double nx = w * cPts[i, 0], ny = h * cPts[i, 1];
                    DrawBokehOrb(dc, nx, ny, 4.4, ClampByte(95 * tw), 255, 222, 142);
                    dc.DrawEllipse(MakeBrush(ClampByte(195 * tw), 255, 246, 212), null, new MediaPoint(nx, ny), 1.45, 1.45);
                }

                // Distant golden ringed Saturn + miniature orbiting moonlet
                double px = w * 0.84, py = h * 0.34;
                double pr = Math.Min(9.5, Math.Max(4.8, Math.Min(w, h) * 0.085));
                DrawBokehOrb(dc, px, py, pr * 2.4, 52, 255, 214, 128);
                dc.DrawEllipse(MakeBrush(58, 255, 220, 142), null, new MediaPoint(px, py), pr, pr);
                dc.PushTransform(new RotateTransform(-22, px, py));
                dc.DrawEllipse(null, MakePen(MakeBrush(92, 255, 232, 168), 0.95, true), new MediaPoint(px, py), pr * 2.2, pr * 0.52);
                dc.DrawEllipse(null, MakePen(MakeBrush(46, 255, 218, 140), 0.55, true), new MediaPoint(px, py), pr * 2.65, pr * 0.64);
                double ma = elapsed * 0.65;
                dc.DrawEllipse(MakeBrush(195, 255, 248, 218), null,
                    new MediaPoint(px + Math.Cos(ma) * pr * 2.45, py + Math.Sin(ma) * pr * 0.60), 1.35, 1.35);
                dc.Pop();

                // Tiny subtle distant solar-eclipse ring on left flank
                double ex = w * 0.14, ey = h * 0.68;
                double er = Math.Min(6.5, Math.Max(3.6, Math.Min(w, h) * 0.055));
                dc.DrawEllipse(null, MakePen(MakeBrush(62, 255, 228, 162), 0.9, true), new MediaPoint(ex, ey), er, er);
                dc.DrawEllipse(MakeBrush(28, 255, 214, 128), null, new MediaPoint(ex, ey), er * 0.72, er * 0.72);

                // Rich 3-layer parallax particle field: bokeh orbs, twinkling 4-point stars, diamond specks & multi-tone gold dust!
                int nDust = (h > 140) ? 58 : 36;
                for (int i = 0; i < nDust; i++)
                {
                    double seedX = ((i * 73 + 19) % 100) / 100.0;
                    double seedY = ((i * 41 + 11) % 100) / 100.0;
                    int layer = i % 3; // 0=far slow, 1=mid, 2=near faster
                    double spd = (layer == 0) ? 0.005 : ((layer == 1) ? 0.010 : 0.017);
                    double dx = ((seedX + elapsed * (spd + (i % 5) * 0.0012)) % 1.0) * w;
                    double dy = ((seedY - elapsed * (layer == 2 ? 0.0045 : 0.0018) + 10.0) % 1.0) * h
                        + Math.Sin(elapsed * (0.75 + layer * 0.3) + i * 1.73) * (3.5 + layer * 1.6);
                    double tw = 0.32 + 0.68 * Math.Sin(elapsed * (1.45 + (i % 4) * 0.52) + i * 2.17);

                    if (i % 6 == 0)
                    {
                        // Twinkling miniature golden/cream 4-point star
                        double sr = (layer == 2 ? 4.4 : 3.1) * (0.65 + 0.35 * tw);
                        byte sa = ClampByte(205 * tw);
                        DrawFourPointStar(dc, dx, dy, sr * 0.82, sr * 1.05, 0.22,
                            MediaColor.FromArgb(sa, 255, 252, 238),
                            MediaColor.FromArgb(ClampByte(sa * 0.8), 255, 206, 108), (i % 12 == 0) ? 45 : 0, layer == 2);
                    }
                    else if (i % 7 == 2)
                    {
                        // Dreamy warm soft-glow golden/rose-copper bokeh orb
                        bool rose = (i % 14 == 2);
                        DrawBokehOrb(dc, dx, dy, 3.6 + layer * 1.6, ClampByte(92 * tw),
                            255, rose ? (byte)192 : (byte)220, rose ? (byte)146 : (byte)132);
                    }
                    else if (i % 9 == 4)
                    {
                        // Tiny gleaming rotated diamond fleck
                        byte da = ClampByte(168 * tw);
                        DrawDiamondStud(dc, dx, dy, 1.5, 2.0,
                            MediaColor.FromArgb(da, 255, 248, 224), MediaColor.FromArgb(ClampByte(da * 0.7), 245, 198, 108));
                    }
                    else
                    {
                        // Harmonious 4-tone astronomical dust: cream-white, champagne gold, rose-copper, faint platinum-blue
                        byte a = ClampByte((125 + layer * 30) * tw);
                        MediaColor col;
                        int tone = i % 5;
                        if (tone == 0) col = MediaColor.FromArgb(a, 255, 252, 238);
                        else if (tone == 1 || tone == 2) col = MediaColor.FromArgb(a, 255, 226, 152);
                        else if (tone == 3) col = MediaColor.FromArgb(a, 246, 186, 142);
                        else col = MediaColor.FromArgb(ClampByte(a * 0.88), 220, 234, 255);
                        double r = (layer == 2) ? 1.45 : ((layer == 1) ? 1.05 : 0.72);
                        dc.DrawEllipse(MakeBrush(col.A, col.R, col.G, col.B), null, new MediaPoint(dx, dy), r, r);
                    }
                }

                // 2 staggered golden shooting-star comets (delicate meteor glides across every ~3.4s!)
                double c1 = (elapsed * 0.145 + 0.35) % 1.0;
                if (c1 < 0.18)
                {
                    double st = c1 / 0.18;
                    DrawShootingStar(dc, w * (0.18 + st * 0.44), h * (0.12 + st * 0.68), -44.0, -18.0,
                        Math.Sin(st * Math.PI), MediaColor.FromRgb(255, 208, 112), MediaColor.FromRgb(255, 250, 224), 1.55);
                }
                double c2 = (elapsed * 0.132 + 0.82) % 1.0;
                if (c2 < 0.16)
                {
                    double st = c2 / 0.16;
                    DrawShootingStar(dc, w * (0.82 - st * 0.38), h * (0.16 + st * 0.58), 36.0, -14.0,
                        Math.Sin(st * Math.PI) * 0.85, MediaColor.FromRgb(246, 186, 138), MediaColor.FromRgb(255, 248, 228), 1.25);
                }
            }
            else
            {
                // 4 drifting overlapping multi-hue deep-space nebula clouds (amethyst / rose / indigo / aurora cyan)
                double drift1 = Math.Sin(elapsed * 0.25) * 16.0;
                double drift2 = Math.Cos(elapsed * 0.21) * 14.0;
                RadialGradientBrush neb1 = new RadialGradientBrush(
                    MediaColor.FromArgb(62, 168, 92, 255), MediaColor.FromArgb(0, 128, 56, 224));
                neb1.Freeze();
                RadialGradientBrush neb2 = new RadialGradientBrush(
                    MediaColor.FromArgb(46, 242, 118, 228), MediaColor.FromArgb(0, 186, 68, 198));
                neb2.Freeze();
                RadialGradientBrush neb3 = new RadialGradientBrush(
                    MediaColor.FromArgb(42, 98, 152, 255), MediaColor.FromArgb(0, 62, 92, 212));
                neb3.Freeze();
                RadialGradientBrush neb4 = new RadialGradientBrush(
                    MediaColor.FromArgb(28, 126, 222, 255), MediaColor.FromArgb(0, 82, 164, 232));
                neb4.Freeze();

                dc.DrawEllipse(neb1, null, new MediaPoint(w * 0.20 + drift1, h * 0.36), Math.Max(78, w * 0.29), Math.Max(46, h * 0.68));
                dc.DrawEllipse(neb2, null, new MediaPoint(w * 0.54 + drift2, h * 0.64), Math.Max(86, w * 0.28), Math.Max(44, h * 0.64));
                dc.DrawEllipse(neb3, null, new MediaPoint(w * 0.84 - drift1 * 0.6, h * 0.32), Math.Max(74, w * 0.26), Math.Max(42, h * 0.60));
                dc.DrawEllipse(neb4, null, new MediaPoint(w * 0.38 - drift2 * 0.5, h * 0.22), Math.Max(62, w * 0.20), Math.Max(34, h * 0.48));

                // Faint dreamy amethyst-silver constellation thread weaving through deep space
                double[,] nPts = new double[,]
                {
                    { 0.16, 0.32 }, { 0.26, 0.56 }, { 0.37, 0.28 }, { 0.48, 0.52 },
                    { 0.64, 0.36 }, { 0.75, 0.58 }, { 0.87, 0.28 }
                };
                MediaPen nPen = MakePen(MakeBrush(28, 222, 192, 255), 0.68, true);
                for (int c = 0; c < 3; c++)
                {
                    dc.DrawLine(nPen, new MediaPoint(w * nPts[c, 0], h * nPts[c, 1]), new MediaPoint(w * nPts[c + 1, 0], h * nPts[c + 1, 1]));
                }
                for (int c = 4; c < 6; c++)
                {
                    dc.DrawLine(nPen, new MediaPoint(w * nPts[c, 0], h * nPts[c, 1]), new MediaPoint(w * nPts[c + 1, 0], h * nPts[c + 1, 1]));
                }

                // Distant violet ringed Saturn + orbiting icy-white crystal moonlet
                double px = w * 0.78, py = h * 0.32;
                double pr = Math.Min(9.2, Math.Max(4.5, Math.Min(w, h) * 0.08));
                DrawBokehOrb(dc, px, py, pr * 2.5, 58, 196, 134, 255);
                dc.DrawEllipse(MakeBrush(56, 208, 156, 255), null, new MediaPoint(px, py), pr, pr);
                dc.PushTransform(new RotateTransform(18, px, py));
                dc.DrawEllipse(null, MakePen(MakeBrush(92, 238, 200, 255), 0.92, true), new MediaPoint(px, py), pr * 2.2, pr * 0.50);
                double ma = -elapsed * 0.58 + 1.1;
                dc.DrawEllipse(MakeBrush(215, 255, 250, 255), null,
                    new MediaPoint(px + Math.Cos(ma) * pr * 2.35, py + Math.Sin(ma) * pr * 0.56), 1.3, 1.3);
                dc.Pop();

                // Denser 3-layer parallax cosmic stardust, bokeh orbs & twinkling 4-point mini crystal stars!
                int nDust = (h > 140) ? 72 : 42;
                for (int i = 0; i < nDust; i++)
                {
                    double seedX = ((i * 67 + 23) % 100) / 100.0;
                    double seedY = ((i * 53 + 7) % 100) / 100.0;
                    int layer = i % 3;
                    double spd = (layer == 0) ? 0.0045 : ((layer == 1) ? 0.009 : 0.015);
                    double dx = ((seedX + elapsed * (spd + (i % 4) * 0.0014)) % 1.0) * w;
                    double dy = ((seedY - elapsed * (layer == 2 ? 0.0038 : 0.0014) + 10.0) % 1.0) * h
                        + Math.Sin(elapsed * (0.8 + layer * 0.25) + i * 1.47) * (3.8 + layer * 1.8);
                    double tw = 0.30 + 0.70 * Math.Sin(elapsed * (1.65 + (i % 5) * 0.45) + i * 1.93);

                    if (i % 5 == 0)
                    {
                        byte a = ClampByte(218 * tw);
                        double sr = (layer == 2 ? 4.3 : 3.0) * (0.62 + 0.38 * tw);
                        MediaColor rCol = (i % 10 == 0) ? MediaColor.FromArgb(ClampByte(a * 0.85), 255, 168, 242)
                            : ((i % 15 == 5) ? MediaColor.FromArgb(ClampByte(a * 0.85), 162, 224, 255)
                                : MediaColor.FromArgb(ClampByte(a * 0.85), 212, 148, 255));
                        DrawFourPointStar(dc, dx, dy, sr * 0.76, sr * 1.08, 0.22,
                            MediaColor.FromArgb(a, 255, 250, 255), rCol, 0, layer == 2);
                    }
                    else if (i % 8 == 3)
                    {
                        // Soft dreamy lilac / rose / aurora-cyan nebula bokeh orb
                        int bt = (i / 8) % 3;
                        byte br = (bt == 0) ? (byte)214 : ((bt == 1) ? (byte)255 : (byte)154);
                        byte bg = (bt == 0) ? (byte)148 : ((bt == 1) ? (byte)162 : (byte)218);
                        DrawBokehOrb(dc, dx, dy, 3.8 + layer * 1.8, ClampByte(96 * tw), br, bg, 255);
                    }
                    else
                    {
                        byte a = ClampByte((138 + layer * 32) * tw);
                        int tone = i % 5;
                        MediaColor sc = (tone == 0) ? MediaColor.FromArgb(a, 255, 250, 255)
                            : ((tone == 1) ? MediaColor.FromArgb(a, 252, 182, 248)
                            : ((tone == 2) ? MediaColor.FromArgb(a, 214, 168, 255)
                            : ((tone == 3) ? MediaColor.FromArgb(a, 168, 224, 255)
                            : MediaColor.FromArgb(a, 194, 212, 255))));
                        double r = (layer == 2) ? 1.48 : ((layer == 1) ? 1.05 : 0.72);
                        dc.DrawEllipse(MakeBrush(sc.A, sc.R, sc.G, sc.B), null, new MediaPoint(dx, dy), r, r);
                    }
                }

                // 2 staggered glowing cosmic shooting stars (lavender-white + rose-pink, ~2.9s cadence!)
                double c1 = (elapsed * 0.165 + 0.12) % 1.0;
                if (c1 < 0.18)
                {
                    double st = c1 / 0.18;
                    DrawShootingStar(dc, w * (0.80 - st * 0.46), h * (0.12 + st * 0.64), 46.0, -18.0,
                        Math.Sin(st * Math.PI), MediaColor.FromRgb(198, 134, 255), MediaColor.FromRgb(255, 248, 255), 1.6);
                }
                double c2 = (elapsed * 0.148 + 0.62) % 1.0;
                if (c2 < 0.16)
                {
                    double st = c2 / 0.16;
                    DrawShootingStar(dc, w * (0.20 + st * 0.40), h * (0.16 + st * 0.56), -38.0, -15.0,
                        Math.Sin(st * Math.PI) * 0.88, MediaColor.FromRgb(255, 152, 238), MediaColor.FromRgb(255, 246, 255), 1.3);
                }
            }
        }
    }

    // Lightweight OnRender host for real-time animated outer starry frame (armillary 3D spin / crystal shimmer / silk ribbons)
    internal sealed class StarryDecorHostElement : FrameworkElement
    {
        private double _ox, _oy, _w, _h, _corner, _topScale, _decorScale = 1.0, _elapsed, _clickBoost;
        private bool _isDay, _isBox;

        public StarryDecorHostElement()
        {
            IsHitTestVisible = false;
        }

        public void Configure(double ox, double oy, double w, double h, double corner, bool isDay, double topScale, bool isBox, double decorScale)
        {
            _ox = ox; _oy = oy; _w = w; _h = h; _corner = corner;
            _isDay = isDay; _topScale = topScale; _isBox = isBox;
            _decorScale = Math.Max(0.60, Math.Min(1.50, decorScale));
            Width = w + ox * 2.0;
            Height = h + oy + 100.0;
            InvalidateVisual();
        }

        public void UpdateFrame(double elapsed, double clickBoost)
        {
            _elapsed = elapsed;
            _clickBoost = clickBoost;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            StarryThemeRenderer.DrawStarryFrameDecor(dc, _ox, _oy, _w, _h, _corner, _isDay, _elapsed, _topScale, _clickBoost, _isBox, _decorScale);
        }
    }

    // Lightweight OnRender host for inside-glass cosmic ambient particles (drawn strictly below icons)
    internal sealed class StarryAmbientHostElement : FrameworkElement
    {
        private double _w, _h, _elapsed;
        private bool _isDay;

        public StarryAmbientHostElement()
        {
            IsHitTestVisible = false;
        }

        public void Configure(double w, double h, bool isDay)
        {
            _w = w; _h = h; _isDay = isDay;
            Width = w;
            Height = h;
            InvalidateVisual();
        }

        public void UpdateFrame(double elapsed)
        {
            _elapsed = elapsed;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            StarryThemeRenderer.DrawCosmicAmbientScene(dc, _w, _h, _isDay, _elapsed);
        }
    }

    // Reusable signature hover glow overlay for Conveyor slots, 9-dot tile, AllIconsPopup tiles, and FileBox tiles
    internal sealed class StarryHoverOverlayElement : FrameworkElement
    {
        private bool _isDay;
        private bool _isFolder;
        private bool _active;

        public StarryHoverOverlayElement()
        {
            IsHitTestVisible = false;
            ClipToBounds = false;
            Visibility = Visibility.Collapsed;
        }

        public void SetState(bool active, bool isDay, bool isFolder)
        {
            bool changed = (_active != active) || (_isDay != isDay) || (_isFolder != isFolder);
            _active = active;
            _isDay = isDay;
            _isFolder = isFolder;
            Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active && changed) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!_active) return;
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 16 || h < 16) return;
            StarryThemeRenderer.DrawStarryHoverEffect(dc, 0.0, 0.0, w, h, _isDay, _isFolder, 0.0);
        }
    }
}
