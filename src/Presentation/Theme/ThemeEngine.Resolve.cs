using System;
using System.Windows;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        public static ResolvedGlassStyle Resolve(ThemeSettings state)
        {
            return Resolve(state, true, null);
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state, bool allowFestival)
        {
            return Resolve(state, allowFestival, null);
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state, bool allowFestival, FestivalSettings previewFestivalOverride)
        {
            if (state == null) state = ThemeSettings.CreateDefault();

            byte r, g, b;
            FestivalPalette festPal = null;
            string festKey = "";
            bool isStarryDay = false;
            if (allowFestival)
            {
                if (previewFestivalOverride != null)
                {
                    string rawKey = FestivalEngine.ResolveActiveFestivalKey(previewFestivalOverride) ?? "";
                    bool pDay = StarryThemeRenderer.ResolveIsDay(previewFestivalOverride, DateTime.Now);
                    festPal = FestivalEngine.GetPalette(rawKey, pDay);
                    if (festPal != null)
                    {
                        festKey = StarryThemeRenderer.IsStarryKey(rawKey)
                            ? (pDay ? "starry_day" : "starry_night")
                            : rawKey;
                        isStarryDay = StarryThemeRenderer.IsStarryKey(rawKey) && pDay;
                    }
                }
                else
                {
                    festPal = FestivalEngine.GetCurrentActivePalette();
                    festKey = (festPal != null) ? (FestivalEngine.GetCurrentActiveKey() ?? "") : "";
                    if (StarryThemeRenderer.IsStarryKey(festKey))
                    {
                        isStarryDay = StarryThemeRenderer.IsCurrentDay();
                        festKey = StarryThemeRenderer.GetEffectivePhaseTag();
                    }
                }
            }
            if (festPal != null)
            {
                r = festPal.BaseR;
                g = festPal.BaseG;
                b = festPal.BaseB;
            }
            else if (state.FollowSystemTheme)
            {
                string sysPreset = IsSystemDarkMode() ? "obsidian_dark" : "lavender";
                ResolveRgb(sysPreset, state.CustomHex, out r, out g, out b);
            }
            else
            {
                ResolveRgb(state.ColorPreset, state.CustomHex, out r, out g, out b);
            }

            int pct = GetEffectiveOpacityPercent(state);
            bool highContrast = false;
            try { highContrast = SystemParameters.HighContrast; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            if (highContrast)
            {
                MediaColor hcBg = System.Windows.SystemColors.WindowColor;
                r = hcBg.R; g = hcBg.G; b = hcBg.B;
                pct = 100;
            }
            string borderMode = state.BorderMode ?? "normal";
            string borderHex = state.BorderCustomHex ?? "#FFFFFF";
            int featherBlend = Math.Max(0, Math.Min(100, state.FeatherBlend));
            bool isLiquid = !highContrast && IsLiquidMaterial(state);
            bool smoothMode = RenderPerformance.AllowStaticGlassOnly;

            string cacheKey = string.Concat(
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", borderMode, "|", borderHex, "|",
                featherBlend.ToString(), "|", festKey, "|", isLiquid ? "L" : "F", "|", smoothMode ? "1" : "0",
                highContrast ? "|HC" : "");

            ResolvedGlassStyle cached;
            if (_styleCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            bool isNone = (pct <= 0);
            byte wpfAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round(pct * 2.55)));
            byte tbAlpha = wpfAlpha;
            byte borderAlpha = isNone ? (byte)0 : (byte)Math.Min(220, 52 + Math.Round(pct * 1.55));

            bool isFeather = string.Equals(borderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = IsSidelessBorder(borderMode);
            bool isLace = IsLaceBorder(borderMode);
            bool isCustomBorder = string.Equals(borderMode, "custom", StringComparison.OrdinalIgnoreCase);

            // Disable hard rectangular DWM backdrop for 0% opacity, feather, sideless open-ribbon,
            // liquid crystal glass, Low Power static mode, or Starry Day concave astrolabe notched frame so Windows 11 NEVER casts a faint rectangular outer frame!
            bool disableDwmBackdrop = isNone || isFeather || isSideless || isLiquid || smoothMode || isStarryDay;

            double luma = 0.299 * r + 0.587 * g + 0.114 * b;
            bool isDark = (pct <= (isLiquid ? 28 : 22)) || (luma < 118.0);

            ResolvedGlassStyle res = new ResolvedGlassStyle();
            res.R = r; res.G = g; res.B = b;
            res.IsTransparentMode = disableDwmBackdrop;
            res.IsDarkBackground = isDark;
            res.IsLiquidGlass = isLiquid;
            res.UseDwmRoundCorner = !disableDwmBackdrop;

            // Neutral backdrop blur (ACCENT_ENABLE_BLURBEHIND, GradientColor=0) avoids Windows 11's
            // low-alpha acrylic dark/black fallback bug, while WPF OuterBackground drives crisp tint & all 5 opacity tiers!
            res.DwmAbgrColor = 0x00000000u;

            if (isNone)
            {
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                // 1/255 alpha is invisible to the human eye while keeping AllowsTransparency=true windows 100% hit-testable!
                res.OuterBackground = HitTestTransparentBrush;
                res.OuterBorderBrush = MediaBrushes.Transparent;
            }
            else if (isFeather || isSideless)
            {
                // Exact per-window SDF feathered / sideless ribbon brush is generated dynamically
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                res.OuterBorderBrush = MediaBrushes.Transparent;
                res.OuterBackground = MediaBrushes.Transparent;
            }
            else if (isCustomBorder)
            {
                byte brC, bgC, bbC;
                if (!TryParseHexRgb(borderHex, out brC, out bgC, out bbC))
                {
                    brC = 255; bgC = 255; bbC = 255;
                }
                res.DwmBorderBgr = ((uint)bbC << 16) | ((uint)bgC << 8) | (uint)brC;
                res.OuterBorderThickness = new Thickness(1.5);
                res.OuterBorderBrush = CreateFrozenBrush(225, brC, bgC, bbC);

                byte hiR = (byte)Math.Min(255, r + 28);
                byte hiG = (byte)Math.Min(255, g + 28);
                byte hiB = (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
            }
            else if (isLace)
            {
                // Vector ornamental lace overlay supplies the crisp decorative border; keep outer frame clean & double-line free
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                res.OuterBorderBrush = MediaBrushes.Transparent;

                byte hiR = (festPal != null) ? festPal.TopR : (byte)Math.Min(255, r + 28);
                byte hiG = (festPal != null) ? festPal.TopG : (byte)Math.Min(255, g + 28);
                byte hiB = (festPal != null) ? festPal.TopB : (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
            }
            else
            {
                // Normal refined glass hairline border (or festive gold hairline when a festival theme is active)
                byte br = (festPal != null) ? festPal.BorderR : (byte)Math.Min(255, r + 35);
                byte bg = (festPal != null) ? festPal.BorderG : (byte)Math.Min(255, g + 35);
                byte bb = (festPal != null) ? festPal.BorderB : (byte)Math.Min(255, b + 35);
                res.DwmBorderBgr = ((uint)bb << 16) | ((uint)bg << 8) | (uint)br;
                res.OuterBorderThickness = new Thickness(1);

                byte hiR = (festPal != null) ? festPal.TopR : (byte)Math.Min(255, r + 28);
                byte hiG = (festPal != null) ? festPal.TopG : (byte)Math.Min(255, g + 28);
                byte hiB = (festPal != null) ? festPal.TopB : (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
                MediaColor bc = (festPal != null)
                    ? MediaColor.FromArgb((byte)Math.Min(205, (int)borderAlpha + 50), festPal.BorderR, festPal.BorderG, festPal.BorderB)
                    : (isDark
                        ? MediaColor.FromArgb((byte)Math.Min(110, (int)borderAlpha), 255, 255, 255)
                        : MediaColor.FromArgb(borderAlpha, 255, 255, 255));
                res.OuterBorderBrush = CreateFrozenBrush(bc.A, bc.R, bc.G, bc.B);
            }

            bool useLightTextShadow = false;
            if (festPal != null)
            {
                double festLuma = 0.299 * festPal.PrimaryText.R + 0.587 * festPal.PrimaryText.G + 0.114 * festPal.PrimaryText.B;
                useLightTextShadow = (festLuma >= 150.0);
                res.PrimaryTextBrush = CreateFrozenBrush(255, festPal.PrimaryText.R, festPal.PrimaryText.G, festPal.PrimaryText.B);
                res.SecondaryTextBrush = CreateFrozenBrush(240, festPal.SecondaryText.R, festPal.SecondaryText.G, festPal.SecondaryText.B);
                res.HeaderBgBrush = CreateFrozenBrush(36, festPal.BorderR, festPal.BorderG, festPal.BorderB);
                res.HeaderBorderBrush = CreateFrozenBrush(95, festPal.BorderR, festPal.BorderG, festPal.BorderB);
                res.BadgeBgBrush = CreateFrozenBrush(155, festPal.AccentR, festPal.AccentG, festPal.AccentB);
            }
            else if (isDark)
            {
                useLightTextShadow = true;
                res.PrimaryTextBrush = CreateFrozenBrush(255, 255, 255, 255);
                res.SecondaryTextBrush = CreateFrozenBrush(238, 236, 236, 246);
                res.HeaderBgBrush = CreateFrozenBrush(38, 255, 255, 255);
                res.HeaderBorderBrush = CreateFrozenBrush(72, 255, 255, 255);
                res.BadgeBgBrush = CreateFrozenBrush(140, 32, 30, 48);
            }
            else
            {
                useLightTextShadow = false;
                byte tr = (byte)(r * 0.16);
                byte tg = (byte)(g * 0.14);
                byte tb = (byte)(b * 0.18);
                res.PrimaryTextBrush = CreateFrozenBrush(255, tr, tg, tb);
                res.SecondaryTextBrush = CreateFrozenBrush(238, (byte)Math.Min(255, tr + 24), (byte)Math.Min(255, tg + 20), (byte)Math.Min(255, tb + 26));
                res.HeaderBgBrush = CreateFrozenBrush(36, 255, 255, 255);
                res.HeaderBorderBrush = CreateFrozenBrush(88, 255, 255, 255);
                res.BadgeBgBrush = CreateFrozenBrush(165, 255, 255, 255);
            }

            if (useLightTextShadow)
            {
                res.ButtonRestBgBrush = isLiquid
                    ? CreateFrozenBrush(smoothMode ? (byte)138 : (byte)96, 30, 34, 52)
                    : CreateFrozenBrush(smoothMode ? (byte)155 : (byte)120, 22, 20, 34);
                res.ButtonRestBorderBrush = isLiquid
                    ? CreateFrozenBrush(215, 240, 250, 255)
                    : CreateFrozenBrush(165, 255, 255, 255);
                // Keep crisp shared shadow in standard mode (or when very transparent even in smooth mode so 0% stays legible)
                res.TextShadowEffect = (smoothMode && pct > 18) ? null : SharedDarkTextShadow;
            }
            else
            {
                res.ButtonRestBgBrush = isLiquid
                    ? CreateFrozenBrush(smoothMode ? (byte)158 : (byte)118, 255, 255, 255)
                    : CreateFrozenBrush(smoothMode ? (byte)165 : (byte)135, 255, 255, 255);
                res.ButtonRestBorderBrush = isLiquid
                    ? CreateFrozenBrush(225, 255, 255, 255)
                    : CreateFrozenBrush(175, 110, 96, 145);
                res.TextShadowEffect = smoothMode ? null : SharedLightTextShadow;
            }

            res.AccentSolidBrush = CreateFrozenBrush(210, r, g, b);
            res.DropOverlayBgBrush = CreateFrozenBrush(160, r, g, b);
            res.TaskbarRgbaHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, tbAlpha);

            if (_styleCache.Count >= 24)
            {
                _styleCache.Clear();
            }
            _styleCache[cacheKey] = res;
            return res;
        }
    }
}
