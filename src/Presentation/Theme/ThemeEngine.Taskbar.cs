using System;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        public sealed class TaskbarStyleSpec
        {
            public byte R;
            public byte G;
            public byte B;
            public int OpacityPercent;
            public byte Alpha;
            public bool IsLiquid;
            public string BorderMode;
            public string RgbaHex;
            public string TtbAccent;
            public string TtbColor;
            public double TtbBlurRadius;
            public bool TtbShowLine;
        }

        public static TaskbarStyleSpec BuildTaskbarSpec(ThemeSettings state)
        {
            ThemeSettings effective = (state != null) ? state : ThemeSettings.CreateDefault();
            ResolvedGlassStyle resolved = Resolve(effective, true);
            int pct = GetEffectiveOpacityPercent(effective);
            bool isLiquid = IsLiquidMaterial(effective);
            string borderMode = effective.BorderMode ?? "normal";
            byte alpha = (byte)Math.Max(0, Math.Min(255, Math.Round(pct * 2.55)));
            return CreateTaskbarSpecCore(resolved.R, resolved.G, resolved.B, pct, alpha, isLiquid, borderMode);
        }

        private static TaskbarStyleSpec CreateTaskbarSpecCore(
            byte r, byte g, byte b, int pct, byte alpha, bool isLiquid, string borderMode)
        {
            TaskbarStyleSpec spec = new TaskbarStyleSpec();
            spec.R = r;
            spec.G = g;
            spec.B = b;
            spec.OpacityPercent = Math.Max(0, Math.Min(100, pct));
            spec.Alpha = alpha;
            spec.IsLiquid = isLiquid;
            spec.BorderMode = borderMode ?? "normal";
            spec.RgbaHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, alpha);

            if (spec.OpacityPercent <= 2)
            {
                spec.TtbAccent = "clear";
                spec.TtbColor = "#00000000";
                spec.TtbBlurRadius = 0.0;
            }
            else if (spec.OpacityPercent >= 98)
            {
                spec.TtbAccent = "opaque";
                spec.TtbColor = string.Format("#{0:X2}{1:X2}{2:X2}FF", r, g, b);
                spec.TtbBlurRadius = 9.0;
            }
            else if (isLiquid)
            {
                // Smooth Gaussian blur without acrylic noise matches Liquid Glass aesthetic
                spec.TtbAccent = "blur";
                spec.TtbColor = spec.RgbaHex;
                spec.TtbBlurRadius = (spec.OpacityPercent <= 35) ? 9.0 : 12.0;
            }
            else
            {
                // Fluent Acrylic grain + tint matches Frosted Glass aesthetic
                spec.TtbAccent = "acrylic";
                spec.TtbColor = spec.RgbaHex;
                spec.TtbBlurRadius = 18.0;
            }

            bool hideTopLine = (spec.OpacityPercent <= 2)
                || string.Equals(spec.BorderMode, "feather", StringComparison.OrdinalIgnoreCase)
                || IsSidelessBorder(spec.BorderMode);
            spec.TtbShowLine = !hideTopLine;
            return spec;
        }

        private static bool TryParseRgbaHex(string rgbaHex, out byte r, out byte g, out byte b, out byte a)
        {
            r = 184; g = 146; b = 240; a = 69;
            if (string.IsNullOrEmpty(rgbaHex)) return false;
            string s = rgbaHex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 6) s = s + "FF";
            if (s.Length != 8) return false;
            uint v;
            if (!uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                return false;
            }
            r = (byte)((v >> 24) & 0xFF);
            g = (byte)((v >> 16) & 0xFF);
            b = (byte)((v >> 8) & 0xFF);
            a = (byte)(v & 0xFF);
            return true;
        }

        public static string PatchTranslucentTBJson(string content, TaskbarStyleSpec spec)
        {
            return TranslucentTBJson.Patch(content, spec);
        }

        public static byte[] BuildWin11AccentPalette(
            byte r, byte g, byte b, int opacityPct, byte[] origPalette,
            out uint accentMenuAbgr, out uint startMenuAbgr, out uint dwmColorArgb)
        {
            return TaskbarPalette.Build(r, g, b, opacityPct, origPalette,
                out accentMenuAbgr, out startMenuAbgr, out dwmColorArgb);
        }
    }
}
