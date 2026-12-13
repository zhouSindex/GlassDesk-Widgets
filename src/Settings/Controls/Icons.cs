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
        private const string IconPalette  = "M 12,2 A 10,10 0 1 0 12,22 A 2.2,2.2 0 0 0 14.2,19.8 C 14.2,19.2 14,18.7 13.7,18.3 A 2.1,2.1 0 0 1 15.3,14.8 L 17.6,14.8 A 4.4,4.4 0 0 0 22,10.4 C 22,5.6 17.5,2 12,2 Z";
        private const string IconFolder   = "M 3,6 A 2,2 0 0 1 5,4 L 9.5,4 L 11.5,6.5 L 19,6.5 A 2,2 0 0 1 21,8.5 L 21,18 A 2,2 0 0 1 19,20 L 5,20 A 2,2 0 0 1 3,18 Z";
        private const string IconSparkle  = "M 12,2 L 14.4,9.6 L 22,12 L 14.4,14.4 L 12,22 L 9.6,14.4 L 2,12 L 9.6,9.6 Z";
        private const string IconGear     = "M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 1 0 12,15 Z M 19.4,15 A 1.65,1.65 0 0 0 19.73,16.82 L 19.79,16.88 A 2,2 0 1 1 16.96,19.71 L 16.9,19.65 A 1.65,1.65 0 0 0 15.08,19.32 A 1.65,1.65 0 0 0 14,20.85 L 14,21 A 2,2 0 1 1 10,21 L 10,20.91 A 1.65,1.65 0 0 0 8.92,19.38 A 1.65,1.65 0 0 0 7.1,19.71 L 7.04,19.77 A 2,2 0 1 1 4.21,16.94 L 4.27,16.88 A 1.65,1.65 0 0 0 4.6,15.06 A 1.65,1.65 0 0 0 3.07,14 L 3,14 A 2,2 0 1 1 3,10 L 3.09,10 A 1.65,1.65 0 0 0 4.62,8.92 A 1.65,1.65 0 0 0 4.29,7.1 L 4.23,7.04 A 2,2 0 1 1 7.06,4.21 L 7.12,4.27 A 1.65,1.65 0 0 0 8.94,4.6 L 9,4.6 A 1.65,1.65 0 0 0 10,3.09 L 10,3 A 2,2 0 1 1 14,3 L 14,3.09 A 1.65,1.65 0 0 0 15,4.6 A 1.65,1.65 0 0 0 16.82,4.27 L 16.88,4.21 A 2,2 0 1 1 19.71,7.04 L 19.65,7.1 A 1.65,1.65 0 0 0 19.32,8.92 L 19.32,9 A 1.65,1.65 0 0 0 20.85,10 L 21,10 A 2,2 0 1 1 21,14 L 20.91,14 A 1.65,1.65 0 0 0 19.4,15 Z";
        private const string IconPlus     = "M 12,5 L 12,19 M 5,12 L 19,12";
        private const string IconEdit     = "M 16.5,3.5 L 20.5,7.5 L 8,20 L 3,21 L 4,16 Z";
        private const string IconTrash    = "M 4,7 L 20,7 M 10,11 L 10,17 M 14,11 L 14,17 M 6,7 L 7,20 L 17,20 L 18,7 M 9,7 L 9,4 L 15,4 L 15,7";
        private const string IconRefresh  = "M 20,12 A 8,8 0 1 1 17.6,6.3 L 20,8.5 M 20,4 L 20,8.5 L 15.5,8.5";
        private const string IconReset    = "M 4,12 A 8,8 0 1 0 6.4,6.3 L 4,8.5 M 4,4 L 4,8.5 L 8.5,8.5";
        private const string IconList     = "M 8,6 L 20,6 M 8,12 L 20,12 M 8,18 L 20,18 M 4,6 L 4.01,6 M 4,12 L 4.01,12 M 4,18 L 4.01,18";
        private const string IconDownload = "M 12,3 L 12,15 M 7,10 L 12,15 L 17,10 M 4,19 L 20,19";
        private const string IconPin      = "M 12,21 L 12,13 M 7,4 L 17,4 L 15,10 L 18,13 L 6,13 L 9,10 Z";
        private const string IconTarget   = "M 12,21 A 9,9 0 1 0 12,3 A 9,9 0 1 0 12,21 Z M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 1 0 12,15 Z";
        private const string IconPlay     = "M 7,5 L 19,12 L 7,19 Z";
        private const string IconDrop     = "M 12,2.5 C 12,2.5 5.5,10 5.5,14.5 A 6.5,6.5 0 0 0 18.5,14.5 C 18.5,10 12,2.5 12,2.5 Z";
        private const string IconCheck    = "M 4,12.5 L 9.5,18 L 20,6";
        private const string IconShield   = "M 12,2.5 L 19.5,5.5 L 19.5,11.5 C 19.5,16.2 16.3,19.8 12,21.5 C 7.7,19.8 4.5,16.2 4.5,11.5 L 4.5,5.5 Z";
        private const string IconGlobe    = "M 12,2 A 10,10 0 1 0 12,22 A 10,10 0 1 0 12,2 Z M 2,12 L 22,12 M 12,2 C 14.8,5 16.2,8.4 16.2,12 C 16.2,15.6 14.8,19 12,22 C 9.2,19 7.8,15.6 7.8,12 C 7.8,8.4 9.2,5 12,2 Z";
        private static System.Windows.Shapes.Path CreateLinearIcon(string pathData, MediaBrush stroke, double size)
        {
            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };
        }

        private const string IconDock = "M5,5 H19 Q22,5 22,8 V16 Q22,19 19,19 H5 Q2,19 2,16 V8 Q2,5 5,5 Z M6,10 V14 M12,10 V14 M18,10 V14";
        private const string IconWidgets = "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z";
        private const string IconType = "M2,6 V3 H17 V6 M9.5,4 V21 M5,21 H14 M16,11 H23 M19.5,11 V21 M17,21 H22";
        private const string IconPulse = "M2,13 H6 L10,3 L14,21 L18,11 H22";
        private const string IconInfo = "M12,22 A10,10 0 1 0 12,2 A10,10 0 1 0 12,22 M11,11 H12 V17 H14 M11.9,7 H12.1";
        private const string IconFind = "M10,18 A8,8 0 1 1 10,2 A8,8 0 0 1 10,18 M16,16 L22,22";
        private const string IconClose = "M5,5 L19,19 M19,5 L5,19";
        private const string IconNext = "M8,5 L15,12 L8,19";
    }
}
