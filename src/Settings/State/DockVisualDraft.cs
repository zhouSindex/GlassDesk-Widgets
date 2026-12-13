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
    public sealed class DockVisualDraft
    {
        public string DockId;
        public bool UseCustomStyle;
        public ThemeSettings LocalTheme;
        public double CornerRadius;
        public double Width;
        public bool WaterReflection;
        public string ReflectionQuality;

        public static DockVisualDraft FromDock(DockSettings d, ThemeSettings fallbackGlobal)
        {
            DockVisualDraft dv = new DockVisualDraft();
            dv.DockId = d.Id;
            dv.UseCustomStyle = d.UseCustomStyle;
            dv.LocalTheme = (d.LocalTheme != null ? d.LocalTheme : fallbackGlobal).Clone();
            dv.CornerRadius = d.CornerRadius;
            dv.Width = d.Width;
            dv.WaterReflection = d.WaterReflection;
            dv.ReflectionQuality = string.IsNullOrEmpty(d.ReflectionQuality) ? "medium" : d.ReflectionQuality;
            return dv;
        }
    }

}
