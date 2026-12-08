using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    public enum GlassTier
    {
        G1Persistent, // Conveyor, Drawer Handle (user opacity applies)
        G2Overlay,    // FileBox, AllIconsPopup (user opacity applies)
        G3Panel,      // Settings, Wizard, DataSafety (fixed readable opacity)
        G4Toast       // Toast, Page Pill, Tooltip (fixed high contrast)
    }

    public sealed class GlassTierSpec
    {
        public readonly GlassTier Tier;
        public readonly double BlurRadius;
        public readonly double TintOpacity;
        public readonly double StrokeAlpha;
        public readonly double CornerRadius;
        public readonly bool RespectsUserOpacitySlider;

        public GlassTierSpec(GlassTier tier, double blur, double tintOpacity, double strokeAlpha, double radius, bool respectsSlider)
        {
            Tier = tier;
            BlurRadius = blur;
            TintOpacity = tintOpacity;
            StrokeAlpha = strokeAlpha;
            CornerRadius = radius;
            RespectsUserOpacitySlider = respectsSlider;
        }
    }

    public sealed class ThemeSemanticPalette
    {
        public readonly string Id;          // family.variant e.g. starry.day
        public readonly string DisplayKey;  // localization key
        public readonly MediaColor Accent;
        public readonly MediaColor OnAccent;
        public readonly MediaColor GlassTint;
        public readonly MediaColor Stroke;
        public readonly MediaColor Glow;
        public readonly MediaColor Danger;

        public MediaColor AccentHover { get { return DesignTokens.ShiftLightness(Accent, 0.08); } }
        public MediaColor AccentPressed { get { return DesignTokens.ShiftLightness(Accent, -0.08); } }

        public ThemeSemanticPalette(
            string id, string displayKey,
            MediaColor accent, MediaColor onAccent, MediaColor glassTint,
            MediaColor stroke, MediaColor glow, MediaColor danger)
        {
            Id = id;
            DisplayKey = displayKey;
            Accent = accent;
            OnAccent = onAccent;
            GlassTint = glassTint;
            Stroke = stroke;
            Glow = glow;
            Danger = danger;
        }
    }

    public sealed class UiPalette
    {
        public bool IsDark;
        public bool IsHighContrast;

        public MediaColor SurfaceColor;
        public MediaColor SurfaceAltColor;
        public MediaColor SidebarColor;
        public MediaColor FooterColor;
        public MediaColor BorderColor;
        public MediaColor BorderHoverColor;
        public MediaColor BgHoverColor;
        public MediaColor AccentColor;
        public MediaColor AccentHoverColor;
        public MediaColor AccentSoftColor;
        public MediaColor OnAccentColor;
        public MediaColor DangerColor;
        public MediaColor DangerBorderColor;
        public MediaColor DangerSoftColor;
        public MediaColor TextColor;
        public MediaColor TextSubColor;
        public MediaColor ToggleOffColor;

        public SolidColorBrush Surface;
        public SolidColorBrush SurfaceAlt;
        public SolidColorBrush Sidebar;
        public SolidColorBrush Footer;
        public SolidColorBrush Border;
        public SolidColorBrush BorderHover;
        public SolidColorBrush BgHover;
        public SolidColorBrush Accent;
        public SolidColorBrush AccentHover;
        public SolidColorBrush AccentSoft;
        public SolidColorBrush OnAccent;
        public SolidColorBrush Danger;
        public SolidColorBrush DangerBorder;
        public SolidColorBrush DangerSoft;
        public SolidColorBrush Text;
        public SolidColorBrush TextSub;
        public SolidColorBrush ToggleOff;
        public SolidColorBrush NavHover;
        public SolidColorBrush LiveBg;
        public SolidColorBrush LiveBorder;
        public SolidColorBrush LiveText;
        public SolidColorBrush DraftBg;
        public SolidColorBrush DraftBorder;
        public SolidColorBrush DraftText;
        public SolidColorBrush WarnBg;
        public SolidColorBrush WarnBorder;
        public SolidColorBrush WarnText;
        public SolidColorBrush SwatchBorder;
    }

    /// <summary>
    /// Single source of truth for GlassDesk typography, spacing, radii, 4-tier glass,
    /// 4-tier motion durations/easings, light/dark/high-contrast UI palettes, and 6-semantic-color theme registry.
    /// </summary>
    public static class DesignTokens
    {
        // ==================== Typography Scale (5 strict tiers) ====================
        public const double FontCaption = 12.0;
        public const double FontBody    = 13.0;
        public const double FontLabel   = 14.0;
        public const double FontTitle   = 16.0;
        public const double FontDisplay = 20.0;

        // ==================== Spacing Scale (4px multiples) ====================
        public const double Space1 = 4.0;
        public const double Space2 = 8.0;
        public const double Space3 = 12.0;
        public const double Space4 = 16.0;
        public const double Space6 = 24.0;
        public const double Space8 = 32.0;

        // ==================== Corner Radii & Row Heights ====================
        public const double RadiusCard  = 12.0;
        public const double RadiusInput = 8.0;
        public const double RadiusPill  = 999.0;

        public const double RowSm = 44.0;
        public const double RowMd = 56.0;
        public const double RowLg = 64.0;

        public const double ContentMaxWidth = 760.0;
        public const double SidebarWidth    = 220.0;
        public const double SidebarMinWidth = 200.0;
        public const double SidebarMaxWidth = 240.0;

        public const double HeroScale = 1.4;

        // ==================== 4-Tier Motion Tokens ====================
        public const int MotionFastMs = 120;
        public const int MotionBaseMs = 200;
        public const int MotionSlowMs = 320;
        public const int MotionHeroMs = 500;

        public const int AutoHideDelayMs  = 2000;
        public const int TooltipDelayMs   = 400;
        public const int LongPressDelayMs = 550;
        public const double IconReturnBackAmplitude = 0.3;

        public static Duration GetMotionDuration(int baseMs)
        {
            try
            {
                if (!SystemParameters.ClientAreaAnimation)
                {
                    return TimeSpan.FromMilliseconds(Math.Min(baseMs, MotionFastMs));
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
            return TimeSpan.FromMilliseconds(baseMs);
        }

        public static KeySpline CreateEnterSpline()
        {
            return new KeySpline(0.2, 0.0, 0.0, 1.0);
        }

        public static KeySpline CreateExitSpline()
        {
            return new KeySpline(0.4, 0.0, 1.0, 1.0);
        }

        // ==================== 4-Tier Glass Specifications ====================
        private static readonly GlassTierSpec _g1 = new GlassTierSpec(GlassTier.G1Persistent, 24.0, 0.27, 0.18, 24.0, true);
        private static readonly GlassTierSpec _g2 = new GlassTierSpec(GlassTier.G2Overlay,    32.0, 0.40, 0.22, 20.0, true);
        private static readonly GlassTierSpec _g3 = new GlassTierSpec(GlassTier.G3Panel,      48.0, 0.72, 0.12, 16.0, false);
        private static readonly GlassTierSpec _g4 = new GlassTierSpec(GlassTier.G4Toast,      16.0, 0.88, 0.00, 12.0, false);

        public static GlassTierSpec GetGlassTier(GlassTier tier)
        {
            GlassTierSpec spec;
            switch (tier)
            {
                case GlassTier.G1Persistent: spec = _g1; break;
                case GlassTier.G2Overlay:    spec = _g2; break;
                case GlassTier.G3Panel:      spec = _g3; break;
                default:                     spec = _g4; break;
            }
            bool hc = false;
            try { hc = SystemParameters.HighContrast; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
            if (hc && tier != GlassTier.G4Toast)
            {
                return new GlassTierSpec(spec.Tier, 0.0, 1.0, 1.0, spec.CornerRadius, false);
            }
            return spec;
        }

        public static double ResolveEffectiveGlassOpacity(GlassTier tier, double userSlider01)
        {
            GlassTierSpec spec = GetGlassTier(tier);
            if (!spec.RespectsUserOpacitySlider) return spec.TintOpacity;
            double clamped = Math.Max(0.06, Math.Min(0.95, userSlider01));
            return clamped;
        }

        // ==================== Light / Dark / High-Contrast UI Palettes ====================
        public static readonly UiPalette LightPalette = BuildLightPalette();
        public static readonly UiPalette DarkPalette  = BuildDarkPalette();

        public static UiPalette GetCurrentUiPalette()
        {
            try
            {
                if (SystemParameters.HighContrast) return BuildHighContrastPalette();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
            return ThemeEngine.IsSystemDarkMode() ? DarkPalette : LightPalette;
        }

        public static UiPalette GetPaletteForMode(bool dark)
        {
            return dark ? DarkPalette : LightPalette;
        }

        public static SolidColorBrush FrozenBrush(MediaColor c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static MediaColor C(byte a, byte r, byte g, byte b)
        {
            return MediaColor.FromArgb(a, r, g, b);
        }

        private static UiPalette BuildLightPalette()
        {
            UiPalette p = new UiPalette();
            p.IsDark = false;
            p.SurfaceColor      = C(255, 255, 255, 255); // #FFFFFF
            p.SurfaceAltColor   = C(255, 244, 244, 247); // #F4F4F7
            p.SidebarColor      = C(255, 239, 238, 246); // subtle neutral-lavender sidebar
            p.FooterColor       = C(255, 252, 252, 254);
            p.BorderColor       = C(255, 227, 227, 232); // #E3E3E8
            p.BorderHoverColor  = C(255, 194, 194, 212);
            p.BgHoverColor      = C(255, 235, 235, 244);
            p.AccentColor       = C(255, 91,  91,  214); // #5B5BD6 (5.28:1 vs #FFFFFF)
            p.AccentHoverColor  = C(255, 76,  76,  196);
            p.AccentSoftColor   = C(255, 236, 236, 252);
            p.OnAccentColor     = C(255, 255, 255, 255); // #FFFFFF
            p.DangerColor       = C(255, 217, 45,  32);  // #D92D20 (5.02:1 vs #FFFFFF)
            p.DangerBorderColor = C(255, 242, 180, 174);
            p.DangerSoftColor   = C(255, 254, 242, 241);
            p.TextColor         = C(255, 27,  27,  31);  // #1B1B1F (17.4:1 vs #FFFFFF)
            p.TextSubColor      = C(255, 95,  95,  107); // #5F5F6B (6.3:1 vs #FFFFFF, 5.7:1 vs #F4F4F7)
            p.ToggleOffColor    = C(255, 198, 198, 212);

            BindBrushes(p,
                C(140, 255, 255, 255),
                C(255, 232, 246, 237), C(255, 180, 224, 196), C(255, 22, 108, 60),
                C(255, 255, 246, 226), C(255, 235, 195, 112), C(255, 134, 82, 10),
                C(255, 255, 248, 230), C(255, 235, 198, 118), C(255, 130, 80, 10),
                C(120, 0, 0, 0));
            return p;
        }

        private static UiPalette BuildDarkPalette()
        {
            UiPalette p = new UiPalette();
            p.IsDark = true;
            p.SurfaceColor      = C(255, 32,  32,  36);  // #202024
            p.SurfaceAltColor   = C(255, 24,  24,  28);  // #18181C
            p.SidebarColor      = C(255, 28,  28,  34);
            p.FooterColor       = C(255, 34,  34,  40);
            p.BorderColor       = C(255, 58,  58,  66);  // #3A3A42
            p.BorderHoverColor  = C(255, 92,  92,  108);
            p.BgHoverColor      = C(255, 44,  44,  52);
            p.AccentColor       = C(255, 158, 158, 255); // #9E9EFF (8.4:1 vs #121218)
            p.AccentHoverColor  = C(255, 178, 178, 255);
            p.AccentSoftColor   = C(255, 42,  42,  64);
            p.OnAccentColor     = C(255, 18,  18,  24);  // #121218
            p.DangerColor       = C(255, 255, 107, 96);  // #FF6B60 (5.8:1 vs #202024)
            p.DangerBorderColor = C(255, 128, 54,  50);
            p.DangerSoftColor   = C(255, 56,  32,  32);
            p.TextColor         = C(255, 242, 242, 245); // #F2F2F5 (14.6:1 vs #202024)
            p.TextSubColor      = C(255, 165, 165, 176); // #A5A5B0 (6.6:1 vs #202024)
            p.ToggleOffColor    = C(255, 78,  78,  92);

            BindBrushes(p,
                C(36, 255, 255, 255),
                C(255, 26, 52, 38),  C(255, 56, 118, 82),  C(255, 126, 228, 166),
                C(255, 56, 44, 22),  C(255, 146, 110, 44), C(255, 252, 206, 114),
                C(255, 56, 44, 22),  C(255, 146, 110, 44), C(255, 252, 206, 114),
                C(140, 255, 255, 255));
            return p;
        }

        private static UiPalette BuildHighContrastPalette()
        {
            UiPalette p = new UiPalette();
            p.IsHighContrast = true;
            MediaColor winBg = SystemColors.WindowColor;
            MediaColor winFg = SystemColors.WindowTextColor;
            MediaColor hiBg  = SystemColors.HighlightColor;
            MediaColor hiFg  = SystemColors.HighlightTextColor;
            p.IsDark = RelativeLuminance(winBg) < 0.3;

            p.SurfaceColor      = winBg;
            p.SurfaceAltColor   = winBg;
            p.SidebarColor      = winBg;
            p.FooterColor       = winBg;
            p.BorderColor       = winFg;
            p.BorderHoverColor  = hiBg;
            p.BgHoverColor      = hiBg;
            p.AccentColor       = hiBg;
            p.AccentHoverColor  = hiBg;
            p.AccentSoftColor   = winBg;
            p.OnAccentColor     = hiFg;
            p.DangerColor       = p.IsDark ? C(255, 255, 120, 120) : C(255, 180, 0, 0);
            p.DangerBorderColor = p.DangerColor;
            p.DangerSoftColor   = winBg;
            p.TextColor         = winFg;
            p.TextSubColor      = winFg;
            p.ToggleOffColor    = SystemColors.GrayTextColor;

            BindBrushes(p, winBg,
                winBg, winFg, winFg,
                winBg, hiBg, winFg,
                winBg, hiBg, winFg,
                winFg);
            return p;
        }

        private static void BindBrushes(
            UiPalette p,
            MediaColor navHover,
            MediaColor liveBg, MediaColor liveBd, MediaColor liveTx,
            MediaColor draftBg, MediaColor draftBd, MediaColor draftTx,
            MediaColor warnBg, MediaColor warnBd, MediaColor warnTx,
            MediaColor swatchBd)
        {
            p.Surface      = FrozenBrush(p.SurfaceColor);
            p.SurfaceAlt   = FrozenBrush(p.SurfaceAltColor);
            p.Sidebar      = FrozenBrush(p.SidebarColor);
            p.Footer       = FrozenBrush(p.FooterColor);
            p.Border       = FrozenBrush(p.BorderColor);
            p.BorderHover  = FrozenBrush(p.BorderHoverColor);
            p.BgHover      = FrozenBrush(p.BgHoverColor);
            p.Accent       = FrozenBrush(p.AccentColor);
            p.AccentHover  = FrozenBrush(p.AccentHoverColor);
            p.AccentSoft   = FrozenBrush(p.AccentSoftColor);
            p.OnAccent     = FrozenBrush(p.OnAccentColor);
            p.Danger       = FrozenBrush(p.DangerColor);
            p.DangerBorder = FrozenBrush(p.DangerBorderColor);
            p.DangerSoft   = FrozenBrush(p.DangerSoftColor);
            p.Text         = FrozenBrush(p.TextColor);
            p.TextSub      = FrozenBrush(p.TextSubColor);
            p.ToggleOff    = FrozenBrush(p.ToggleOffColor);
            p.NavHover     = FrozenBrush(navHover);
            p.LiveBg       = FrozenBrush(liveBg);
            p.LiveBorder   = FrozenBrush(liveBd);
            p.LiveText     = FrozenBrush(liveTx);
            p.DraftBg      = FrozenBrush(draftBg);
            p.DraftBorder  = FrozenBrush(draftBd);
            p.DraftText    = FrozenBrush(draftTx);
            p.WarnBg       = FrozenBrush(warnBg);
            p.WarnBorder   = FrozenBrush(warnBd);
            p.WarnText     = FrozenBrush(warnTx);
            p.SwatchBorder = FrozenBrush(swatchBd);
        }

        // ==================== WCAG 2.1 Contrast & Color Derivation ====================
        public static double RelativeLuminance(MediaColor c)
        {
            double r = LinearizeChannel(c.R / 255.0);
            double g = LinearizeChannel(c.G / 255.0);
            double b = LinearizeChannel(c.B / 255.0);
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        private static double LinearizeChannel(double v)
        {
            return (v <= 0.03928) ? (v / 12.92) : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        public static double ComputeContrastRatio(MediaColor fg, MediaColor bg)
        {
            double l1 = RelativeLuminance(fg);
            double l2 = RelativeLuminance(bg);
            if (l1 < l2) { double t = l1; l1 = l2; l2 = t; }
            return (l1 + 0.05) / (l2 + 0.05);
        }

        public static MediaColor ShiftLightness(MediaColor c, double delta)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            if (delta >= 0)
            {
                r += (1.0 - r) * delta;
                g += (1.0 - g) * delta;
                b += (1.0 - b) * delta;
            }
            else
            {
                double f = 1.0 + delta;
                r *= f; g *= f; b *= f;
            }
            return MediaColor.FromArgb(
                c.A,
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(r * 255.0))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(g * 255.0))),
                (byte)Math.Max(0, Math.Min(255, (int)Math.Round(b * 255.0))));
        }

        // ==================== 6-Semantic-Color Theme Registry (family.variant) ====================
        public static readonly ThemeSemanticPalette[] ThemePalettes = new ThemeSemanticPalette[]
        {
            new ThemeSemanticPalette("starry.day",          "fest_name_starry_day",    C(255,156,96,0),   C(255,255,255,255), C(255,252,240,214), C(255,232,188,108), C(255,255,214,120), C(255,217,45,32)),
            new ThemeSemanticPalette("starry.night",        "fest_name_starry_night",  C(255,112,78,224), C(255,255,255,255), C(255,28,22,52),    C(255,168,132,255), C(255,196,158,255), C(255,255,107,96)),
            new ThemeSemanticPalette("festival.spring",     "fest_name_spring_festival", C(255,186,32,32), C(255,255,255,255), C(255,76,18,20),   C(255,248,196,92),  C(255,255,210,96),  C(255,217,45,32)),
            new ThemeSemanticPalette("festival.christmas",  "fest_name_christmas",     C(255,22,126,74),  C(255,255,255,255), C(255,22,48,38),    C(255,146,232,184), C(255,255,222,118), C(255,217,45,32)),
            new ThemeSemanticPalette("festival.sakura",     "fest_name_sakura",        C(255,176,56,112), C(255,255,255,255), C(255,255,240,246), C(255,244,174,204), C(255,255,196,222), C(255,217,45,32)),
            new ThemeSemanticPalette("festival.mid_autumn", "fest_name_mid_autumn",    C(255,148,92,16),  C(255,255,255,255), C(255,34,30,54),    C(255,244,202,116), C(255,255,226,144), C(255,255,107,96)),
            new ThemeSemanticPalette("festival.halloween",  "fest_name_halloween",     C(255,184,74,14),  C(255,255,255,255), C(255,36,24,48),    C(255,248,144,64),  C(255,255,164,82),  C(255,255,107,96)),
            new ThemeSemanticPalette("festival.valentine",  "fest_name_valentine",     C(255,186,36,88),  C(255,255,255,255), C(255,255,238,244), C(255,244,148,182), C(255,255,172,202), C(255,217,45,32)),
            new ThemeSemanticPalette("festival.new_year",   "fest_name_new_year",      C(255,76,84,210),  C(255,255,255,255), C(255,26,30,54),    C(255,240,204,126), C(255,255,224,148), C(255,255,107,96)),
            new ThemeSemanticPalette("pixel.minecraft",     "fest_name_minecraft",     C(255,44,124,48),  C(255,255,255,255), C(255,36,52,32),    C(255,126,214,104), C(255,168,242,126), C(255,217,45,32)),
            new ThemeSemanticPalette("fun.naiwa",           "fest_name_naiwa",         C(255,46,124,78),  C(255,255,255,255), C(255,236,250,238), C(255,128,214,148), C(255,178,244,158), C(255,217,45,32)),
            new ThemeSemanticPalette("glass.minimal",       "set_brand_title",         C(255,91,91,214),  C(255,255,255,255), C(255,244,244,247), C(255,227,227,232), C(255,158,158,255), C(255,217,45,32))
        };

        public static ThemeSemanticPalette FindThemePalette(string id)
        {
            if (string.IsNullOrEmpty(id)) return ThemePalettes[ThemePalettes.Length - 1];
            for (int i = 0; i < ThemePalettes.Length; i++)
            {
                if (string.Equals(ThemePalettes[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return ThemePalettes[i];
            }
            return ThemePalettes[ThemePalettes.Length - 1];
        }

        // ==================== Shared G4 Status & Undo Toast ====================
        private static GlassToastWindow _activeToast;

        public static void ShowToast(string message, string actionText, Action onAction, int durationMs)
        {
            if (string.IsNullOrEmpty(message)) return;
            try
            {
                Application app = Application.Current;
                if (app == null || app.Dispatcher == null) return;
                app.Dispatcher.BeginInvoke(new Action(delegate
                {
                    try
                    {
                        if (_activeToast != null)
                        {
                            try { _activeToast.Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
                            _activeToast = null;
                        }
                        GlassToastWindow w = new GlassToastWindow(message, actionText, onAction, durationMs > 0 ? durationMs : 5000);
                        w.Closed += delegate { if (_activeToast == w) _activeToast = null; };
                        _activeToast = w;
                        w.Show();
                    }
                    catch (Exception ex) { AppLog.Swallow(ex, "UI.Toast"); }
                }), DispatcherPriority.Normal);
            }
            catch (Exception ex) { AppLog.Swallow(ex, "UI.ToastDispatch"); }
        }
    }

    internal sealed class GlassToastWindow : Window
    {
        private readonly DispatcherTimer _timer;

        public GlassToastWindow(string message, string actionText, Action onAction, int durationMs)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            GlassTierSpec g4 = DesignTokens.GetGlassTier(GlassTier.G4Toast);
            UiPalette pal = DesignTokens.GetCurrentUiPalette();
            MediaColor bgCol = pal.IsDark
                ? MediaColor.FromArgb((byte)Math.Round(g4.TintOpacity * 255.0), 26, 26, 34)
                : MediaColor.FromArgb((byte)Math.Round(g4.TintOpacity * 255.0), 30, 30, 38);

            Border card = new Border
            {
                Background = DesignTokens.FrozenBrush(bgCol),
                CornerRadius = new CornerRadius(g4.CornerRadius),
                Padding = new Thickness(16, 10, 16, 10),
                MaxWidth = 460
            };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock tb = new TextBlock
            {
                Text = message,
                FontSize = DesignTokens.FontBody,
                FontFamily = L.GetUiFontFamily(),
                Foreground = MediaBrushes.White,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = string.IsNullOrEmpty(actionText) ? 420 : 320,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(tb);

            if (!string.IsNullOrEmpty(actionText) && onAction != null)
            {
                Button btn = new Button
                {
                    Content = actionText,
                    FontSize = DesignTokens.FontBody,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = DesignTokens.FrozenBrush(DesignTokens.DarkPalette.AccentColor),
                    Background = MediaBrushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(12, 4, 4, 4),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center
                };
                btn.Click += delegate
                {
                    try { _timer.Stop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
                    try { onAction(); } catch (Exception ex) { AppLog.Swallow(ex, "UI.ToastAction"); }
                    try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
                };
                row.Children.Add(btn);
            }

            card.Child = row;
            Content = card;

            Loaded += delegate
            {
                try
                {
                    Rect wa = SystemParameters.WorkArea;
                    Left = wa.Left + (wa.Width - ActualWidth) * 0.5;
                    Top = wa.Bottom - ActualHeight - 28.0;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
            };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1500, durationMs)) };
            _timer.Tick += delegate
            {
                _timer.Stop();
                try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
            };
            _timer.Start();
        }
    }
}
