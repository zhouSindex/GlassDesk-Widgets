using System.Windows;
using MediaBrush = System.Windows.Media.Brush;

namespace GlassDesk
{
    public class ResolvedGlassStyle
    {
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }
        public bool IsTransparentMode { get; set; }
        public bool IsDarkBackground { get; set; }
        public bool IsLiquidGlass { get; set; }
        public bool UseDwmRoundCorner { get; set; }
        public uint DwmAbgrColor { get; set; }
        public uint DwmBorderBgr { get; set; }
        public Thickness OuterBorderThickness { get; set; }
        public MediaBrush OuterBackground { get; set; }
        public MediaBrush OuterBorderBrush { get; set; }
        public MediaBrush PrimaryTextBrush { get; set; }
        public MediaBrush SecondaryTextBrush { get; set; }
        public MediaBrush AccentSolidBrush { get; set; }
        public MediaBrush HeaderBgBrush { get; set; }
        public MediaBrush HeaderBorderBrush { get; set; }
        public MediaBrush BadgeBgBrush { get; set; }
        public MediaBrush DropOverlayBgBrush { get; set; }
        public MediaBrush ButtonRestBgBrush { get; set; }
        public MediaBrush ButtonRestBorderBrush { get; set; }
        public System.Windows.Media.Effects.Effect TextShadowEffect { get; set; }
        public string TaskbarRgbaHex { get; set; }
    }
}
