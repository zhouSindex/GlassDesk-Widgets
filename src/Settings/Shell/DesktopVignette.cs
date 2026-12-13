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
        private FrameworkElement _hero;

        private static MediaColor Rgb(int hex)
        {
            return MediaColor.FromRgb((byte)(hex >> 16),(byte)(hex >> 8),(byte)hex);
        }

        private FrameworkElement DesktopVignette()
        {
            // A miniature desktop built from the same layered glass shapes as the sidebar mark.
            // There is no bitmap dependency or render loop in the settings window.
            var artwork = new DrawingGroup();
            var rim = new Pen(CreateFrozenBrush(194,226,248,255),1.3);
            var edge = new Pen(CreateFrozenBrush(116,90,156,223),1);
            var glass = new LinearGradientBrush(MediaColor.FromArgb(210,238,254,255), MediaColor.FromArgb(204,137,193,252),44);
            var blue = new LinearGradientBrush(Rgb(0x52d3f7),Rgb(0x2159d8),60);
            var navy = new LinearGradientBrush(Rgb(0x4389ec),Rgb(0x203794),47);
            var soft = new RadialGradientBrush(MediaColor.FromArgb(55,27,108,219),MediaColor.FromArgb(0,24,126,238));
            using (var d = artwork.Open())
            {
                d.DrawRectangle(MediaBrushes.Transparent,null,new Rect(0,0,245,88));
                d.DrawEllipse(soft,null,new Point(136,76),102,10);
                d.DrawEllipse(soft,null,new Point(146,46),100,39);
                for (int j=0; j<3; j++)
                {
                    var line = new Pen(CreateFrozenBrush((byte)(60+j*12),49,157,239),1);
                    d.DrawGeometry(null,line,Geometry.Parse("M3,68 C48,69 58,10 130,27 S211,76 243,28"));
                    d.PushTransform(new TranslateTransform(0,4));
                }
                d.Pop(); d.Pop(); d.Pop();
                d.DrawRoundedRectangle(glass,edge,new Rect(110,65,29,10),1,1);
                d.DrawRoundedRectangle(glass,edge,new Rect(96,74,57,3.7),2,2);
                d.DrawRoundedRectangle(glass,rim,new Rect(68,6,112,63),7,7);
                var monitor = new Rect(71,9,106,57);
                d.PushClip(new RectangleGeometry(monitor,5,5));
                d.DrawRectangle(new LinearGradientBrush(Rgb(0x2260D7),Rgb(0x82e7fc),84),null,monitor);
                d.DrawEllipse(CreateFrozenBrush(246,245,255,255),null,new Point(139,28),10.5,10.5);
                d.DrawGeometry(CreateFrozenBrush(162,164,235,255),null,Geometry.Parse("M65,47 Q83,30 101,38 T139,40 T181,22 V68 H65 Z"));
                d.DrawGeometry(blue,null,Geometry.Parse("M63,38 C108,70 138,24 184,36 V70 H63 Z"));
                d.DrawGeometry(navy,null,Geometry.Parse("M63,40 Q87,42 114,48 T184,43 V68 H63 Z"));
                d.DrawGeometry(CreateFrozenBrush(187,13,53,150),null,Geometry.Parse("M65,61 Q132,68 186,40 V68 H65 Z"));
                d.Pop();
                d.DrawRoundedRectangle(CreateFrozenBrush(156,221,249,255),rim,new Rect(99,51,52,11),5,5);
                for (int k=0; k<5; k++)
                    d.DrawRoundedRectangle(k==2 ? (MediaBrush)MediaBrushes.White : k%2==0 ? blue : navy,null,
                        new Rect(104+k*9,53.5,6,6),1.7,1.7);
                d.DrawRoundedRectangle(glass,rim,new Rect(49,32,41,32),6,6);
                d.DrawGeometry(blue,null,Geometry.Parse("M57,42 H66 L69,45 H82 V57 H57 Z"));
                d.DrawGeometry(navy,null,Geometry.Parse("M56,47 H79 L82,57 H58 Z"));
                d.DrawRoundedRectangle(glass,rim,new Rect(161,20,45,42),10,10);
                d.DrawEllipse(MediaBrushes.White,edge,new Point(183.5,41),14.5,14.5);
                var hand = new Pen(navy,2.7) { LineJoin = PenLineJoin.Round, EndLineCap = PenLineCap.Round, StartLineCap = PenLineCap.Round };
                d.DrawGeometry(null,hand,Geometry.Parse("M183.5,32.5 V41 L190,45"));
                d.DrawEllipse(blue,null,new Point(219,16),4,4);
                d.DrawEllipse(blue,null,new Point(30,39),2.5,2.5);
                d.DrawEllipse(glass,edge,new Point(212,63),2.8,2.8);
            }
            artwork.Freeze();
            return new System.Windows.Controls.Image { Source = new DrawingImage(artwork),
                Stretch = Stretch.Uniform, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
        }
    }
}
