using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class SettingsWindow
    {
        private readonly Dictionary<int, SolidColorBrush> _tones = new Dictionary<int, SolidColorBrush>();
        private SolidColorBrush Tone(SolidColorBrush highContrast, int light, int dark)
        {
            if (_pal.IsHighContrast) return highContrast;
            int key = _pal.IsDark ? dark : light;
            SolidColorBrush brush;
            if (!_tones.TryGetValue(key, out brush))
            {
                brush = CreateFrozenBrush(255, (byte)(key >> 16), (byte)(key >> 8), (byte)key);
                _tones.Add(key, brush);
            }
            return brush;
        }

        private SolidColorBrush BgWindow            { get { return Tone(_pal.SurfaceAlt, 0xF5F8FC, 0x0F1724); } }
        private SolidColorBrush BgSidebar           { get { return Tone(_pal.Sidebar, 0xEAF0F8, 0x141F30); } }
        private SolidColorBrush BgCard              { get { return Tone(_pal.Surface, 0xFFFFFF, 0x1B283A); } }
        private SolidColorBrush BgFooter            { get { return Tone(_pal.Footer, 0xFFFFFF, 0x1B283A); } }
        private SolidColorBrush BorderSubtle        { get { return Tone(_pal.Border, 0xDCE4EE, 0x30425A); } }
        private SolidColorBrush BorderHoverBrush    { get { return Tone(_pal.BorderHover, 0xA8BCD5, 0x617F9D); } }
        private SolidColorBrush BgHoverBrush        { get { return Tone(_pal.BgHover, 0xF1F6FC, 0x25374E); } }
        private SolidColorBrush AccentBrush         { get { return Tone(_pal.Accent, 0x175CC6, 0x81BAFF); } }
        private SolidColorBrush AccentHoverBrush    { get { return Tone(_pal.AccentHover, 0x11499E, 0xA6CFFF); } }
        private SolidColorBrush AccentSoftBg        { get { return Tone(_pal.AccentSoft, 0xE6F0FF, 0x203C60); } }
        private SolidColorBrush OnAccentBrush       { get { return Tone(_pal.OnAccent, 0xFFFFFF, 0x091F39); } }
        private SolidColorBrush SecondaryHoverBrush { get { return Tone(_pal.BgHover, 0xF1F6FC, 0x25374E); } }
        private SolidColorBrush TextPrimary         { get { return Tone(_pal.Text, 0x172C46, 0xE9F3FF); } }
        private SolidColorBrush TextSecondary       { get { return Tone(_pal.TextSub, 0x536880, 0xABC0D7); } }
        private SolidColorBrush ToggleOffBg         { get { return Tone(_pal.ToggleOff, 0x94A6BB, 0x60738C); } }
        private SolidColorBrush NavHoverBg          { get { return Tone(_pal.NavHover, 0xF5F9FF, 0x1D3048); } }
        private SolidColorBrush LiveChipBg          { get { return _pal.LiveBg; } }
        private SolidColorBrush LiveChipBorder      { get { return _pal.LiveBorder; } }
        private SolidColorBrush LiveChipText        { get { return _pal.LiveText; } }
        private SolidColorBrush DraftChipBg         { get { return _pal.DraftBg; } }
        private SolidColorBrush DraftChipBorder     { get { return _pal.DraftBorder; } }
        private SolidColorBrush DraftChipText       { get { return _pal.DraftText; } }
        private SolidColorBrush WarnBannerBg        { get { return _pal.WarnBg; } }
        private SolidColorBrush WarnBannerBorder    { get { return _pal.WarnBorder; } }
        private SolidColorBrush WarnBannerText      { get { return _pal.WarnText; } }
        private SolidColorBrush DangerBrush         { get { return Tone(_pal.Danger, 0xB1333F, 0xFF9EA4); } }
        private SolidColorBrush DangerBorderBrush   { get { return _pal.DangerBorder; } }
        private SolidColorBrush DangerSoftBrush     { get { return _pal.DangerSoft; } }
        private SolidColorBrush SwatchBorder        { get { return _pal.SwatchBorder; } }
        private System.Windows.Media.FontFamily UiFont   { get { return L.GetUiFontFamily(); } }
        private static readonly System.Windows.Media.FontFamily MonoFont = new System.Windows.Media.FontFamily("Consolas");

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            return DesignTokens.FrozenBrush(MediaColor.FromArgb(a, r, g, b));
        }
    }
}
