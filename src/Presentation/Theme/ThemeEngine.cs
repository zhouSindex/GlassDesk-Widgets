using System;
using System.Windows.Media;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        public static readonly ColorPresetDef[] Presets = new ColorPresetDef[]
        {
            new ColorPresetDef("lavender",      "薰衣草淡紫", 184, 146, 240),
            new ColorPresetDef("sunset_orange", "落日暖橙",   244, 162,  97),
            new ColorPresetDef("cream_white",   "奶油米白",   245, 238, 219),
            new ColorPresetDef("sakura_pink",   "樱花粉桃",   244, 168, 200),
            new ColorPresetDef("ice_blue",      "海盐冰蓝",   138, 198, 242),
            new ColorPresetDef("mint_green",    "薄荷抹茶",   146, 223, 196),
            new ColorPresetDef("mist_gray",     "琉璃浅灰",   210, 214, 224),
            new ColorPresetDef("obsidian_dark", "曜石烟黑",    40,  42,  54)
        };

        public static void ResolveRgb(string presetKey, string customHex, out byte r, out byte g, out byte b)
        {
            if (string.Equals(presetKey, "custom", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseHexRgb(customHex, out r, out g, out b)) return;
            }
            for (int i = 0; i < Presets.Length; i++)
            {
                if (string.Equals(Presets[i].Key, presetKey, StringComparison.OrdinalIgnoreCase))
                {
                    r = Presets[i].R; g = Presets[i].G; b = Presets[i].B;
                    return;
                }
            }
            r = 184; g = 146; b = 240;
        }

        public static bool TryParseHexRgb(string hex, out byte r, out byte g, out byte b)
        {
            r = 184; g = 146; b = 240;
            if (string.IsNullOrEmpty(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6 && s.Length != 8) return false;
            try
            {
                r = Convert.ToByte(s.Substring(0, 2), 16);
                g = Convert.ToByte(s.Substring(2, 2), 16);
                b = Convert.ToByte(s.Substring(4, 2), 16);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static int GetEffectiveOpacityPercent(ThemeSettings state)
        {
            if (state == null) return 32;
            return GetEffectiveOpacityPercent(state.FrostLevel, state.CustomOpacity);
        }

        public static int GetEffectiveOpacityPercent(string frostLevel, int customOpacity)
        {
            string frost = frostLevel ?? "clear";
            if (string.Equals(frost, "custom", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Max(0, Math.Min(100, customOpacity));
            }
            if (string.Equals(frost, "none", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(frost, "ice", StringComparison.OrdinalIgnoreCase)) return 18;
            if (string.Equals(frost, "soft", StringComparison.OrdinalIgnoreCase)) return 50;
            if (string.Equals(frost, "rich", StringComparison.OrdinalIgnoreCase)) return 70;
            return 32; // default "clear"
        }

        public static bool IsLiquidMaterial(ThemeSettings state)
        {
            return state != null && string.Equals(state.GlassMaterial, "liquid", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSidelessBorder(ThemeSettings state)
        {
            return state != null && IsSidelessBorder(state.BorderMode);
        }

        public static bool IsSidelessBorder(string borderMode)
        {
            return string.Equals(borderMode, "sideless", StringComparison.OrdinalIgnoreCase);
        }

        public static double GetSidelessFadeFraction(int featherBlend)
        {
            int clamped = Math.Max(0, Math.Min(100, featherBlend));
            // 0% -> sleek 3.5% end taper; 9% -> ~6.2%; 50% -> ~19%; 100% -> dramatic 38% beam fade
            return 0.035 + (clamped / 100.0) * 0.345;
        }

        public static MediaBrush BuildSidelessHorizontalFadeMask(int featherBlend)
        {
            double frac = GetSidelessFadeFraction(featherBlend);
            if (frac > 0.46) frac = 0.46;
            LinearGradientBrush mask = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0.5),
                EndPoint = new MediaPoint(1, 0.5)
            };
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 0.0));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 255, 255), frac * 0.55));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 255, 255), frac));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 255, 255), 1.0 - frac));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 255, 255), 1.0 - frac * 0.55));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            mask.Freeze();
            return mask;
        }

        public static bool IsSystemDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int) return ((int)val) == 0;
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return false;
        }
    }
}
