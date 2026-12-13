using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static partial class StarryThemeRenderer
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
            public StreamGeometry Shape;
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

        // Exact ARGB keys, no palette quantization. Collision replaces one slot, never flushes a frame.
        [ThreadStatic] private static SolidColorBrush[] _swatches;
        [ThreadStatic] private static MediaPen[] _strokes;
        [ThreadStatic] private static Dictionary<uint,LinearGradientBrush> _ribbons;
        private static SolidColorBrush MakeBrush(byte a, byte r, byte g, byte b)
        {
            if (_swatches == null) _swatches = new SolidColorBrush[2048];
            uint key = (uint)(a << 24 | r << 16 | g << 8 | b);
            uint index = unchecked(key * 2654435761u) >> 21;
            var br = _swatches[index];
            if (br != null)
            {
                var color = br.Color;
                if (color.A == a && color.R == r && color.G == g && color.B == b) return br;
            }
            _swatches[index] = br = new SolidColorBrush(MediaColor.FromArgb(a,r,g,b));
            br.Freeze();
            return br;
        }

        private static MediaPen MakePen(MediaBrush brush, double thickness, bool roundCap)
        {
            if (_strokes == null) _strokes = new MediaPen[1024];
            int slot = (brush.GetHashCode() ^ thickness.GetHashCode() ^ (roundCap ? 731 : 0)) & 1023;
            var pen = _strokes[slot];
            if (pen != null && ReferenceEquals(pen.Brush,brush) && pen.Thickness == thickness
                && (pen.StartLineCap == PenLineCap.Round) == roundCap) return pen;
            pen = new MediaPen(brush, thickness);
            if (brush.IsFrozen) _strokes[slot] = pen;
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
    }
}
