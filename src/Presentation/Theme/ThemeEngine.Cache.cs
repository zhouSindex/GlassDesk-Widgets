using System;
using System.Collections.Generic;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        private static readonly Dictionary<string, ResolvedGlassStyle> _styleCache = new Dictionary<string, ResolvedGlassStyle>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MediaBrush> _featherBrushCache = new Dictionary<string, MediaBrush>(StringComparer.Ordinal);
        private static readonly Queue<string> _featherCacheOrder = new Queue<string>();
        private static readonly Dictionary<string, MediaBrush> _liquidBrushCache = new Dictionary<string, MediaBrush>(StringComparer.Ordinal);
        private static readonly Queue<string> _liquidCacheOrder = new Queue<string>();
        private static readonly RadialGradientBrush SharedLiquidGlintLight = CreateFrozenLiquidGlint(false);
        private static readonly RadialGradientBrush SharedLiquidGlintDark = CreateFrozenLiquidGlint(true);
        private static readonly SolidColorBrush HitTestTransparentBrush = CreateFrozenBrush(1, 128, 128, 128);
        private static readonly System.Windows.Media.Effects.DropShadowEffect SharedDarkTextShadow = CreateFrozenShadow(MediaColor.FromRgb(0, 0, 0), 1.0, 4.5, 0.88);
        private static readonly System.Windows.Media.Effects.DropShadowEffect SharedLightTextShadow = CreateFrozenShadow(MediaColor.FromRgb(255, 255, 255), 0.0, 4.0, 0.85);

        private static RadialGradientBrush CreateFrozenLiquidGlint(bool isDark)
        {
            RadialGradientBrush rg = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.5),
                GradientOrigin = new MediaPoint(0.5, 0.36),
                RadiusX = 0.52,
                RadiusY = 0.52
            };
            if (isDark)
            {
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(62, 255, 255, 255), 0.0));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(44, 214, 244, 255), 0.32));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, 236, 216, 255), 0.66));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            }
            else
            {
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(78, 255, 255, 255), 0.0));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 220, 248, 255), 0.34));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(20, 244, 224, 255), 0.68));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            }
            rg.Freeze();
            return rg;
        }

        public static RadialGradientBrush GetLiquidGlintBrush(bool isDark)
        {
            return isDark ? SharedLiquidGlintDark : SharedLiquidGlintLight;
        }

        private static readonly Dictionary<string, DrawingImage> _laceDrawingCache =
            new Dictionary<string, DrawingImage>(StringComparer.Ordinal);

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static System.Windows.Media.Effects.DropShadowEffect CreateFrozenShadow(MediaColor color, double depth, double blur, double opacity)
        {
            System.Windows.Media.Effects.DropShadowEffect ds = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = color,
                Direction = 270,
                ShadowDepth = depth,
                BlurRadius = blur,
                Opacity = opacity
            };
            ds.Freeze();
            return ds;
        }

        public static void ClearStyleCache()
        {
            _styleCache.Clear();
            _laceDrawingCache.Clear();
        }

        public static void ClearAllBrushCaches()
        {
            _styleCache.Clear();
            _laceDrawingCache.Clear();
            _featherBrushCache.Clear();
            _featherCacheOrder.Clear();
            _liquidBrushCache.Clear();
            _liquidCacheOrder.Clear();
        }

        public static void GetCacheCounts(out int styleCount, out int laceCount, out int featherCount, out int liquidCount)
        {
            styleCount = _styleCache.Count;
            laceCount = _laceDrawingCache.Count;
            featherCount = _featherBrushCache.Count;
            liquidCount = _liquidBrushCache.Count;
        }

        private static ImageBrush _cachedNoiseBrush;
    }
}
