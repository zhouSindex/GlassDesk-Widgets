using System;
using System.Windows;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static partial class StarryThemeRenderer
    {
        // ==================== CUSTOM THEMED GLASS FOLDER ICONS (FILEBOX) ====================

        public static ImageSource GetStarryFolderIcon(bool isDay, int variantIndex, bool hovered)
        {
            int v = Math.Abs(variantIndex) % 3;
            string key = string.Format("{0}|{1}|{2}", isDay ? "D" : "N", v, hovered ? "H" : "R");
            DrawingImage cached;
            if (_folderIconCache.TryGetValue(key, out cached)) return cached;

            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                // Draw on normalized 64x64 coordinate canvas
                DrawGlassFolderIcon(dc, 64.0, isDay, v, hovered);
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            _folderIconCache[key] = di;
            return di;
        }

        private static void DrawGlassFolderIcon(DrawingContext dc, double s, bool isDay, int variant, bool hovered)
        {
            // Back tab silhouette
            StreamGeometry backGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = backGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(s * 0.08, s * 0.24), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.08, s * 0.16), new MediaPoint(s * 0.16, s * 0.16), true, false);
                ctx.LineTo(new MediaPoint(s * 0.36, s * 0.16), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.42, s * 0.16), new MediaPoint(s * 0.45, s * 0.22), true, false);
                ctx.LineTo(new MediaPoint(s * 0.48, s * 0.26), true, false);
                ctx.LineTo(new MediaPoint(s * 0.84, s * 0.26), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.92, s * 0.26), new MediaPoint(s * 0.92, s * 0.34), true, false);
                ctx.LineTo(new MediaPoint(s * 0.92, s * 0.78), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.92, s * 0.86), new MediaPoint(s * 0.84, s * 0.86), true, false);
                ctx.LineTo(new MediaPoint(s * 0.16, s * 0.86), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(s * 0.08, s * 0.86), new MediaPoint(s * 0.08, s * 0.78), true, false);
            }
            backGeo.Freeze();

            Rect frontRect = new Rect(s * 0.08, s * 0.32, s * 0.84, s * 0.54);
            double fr = s * 0.085;
            RectangleGeometry frontClip = new RectangleGeometry(frontRect, fr, fr);
            frontClip.Freeze();

            MediaColor topC, botC, backC, rimC, accentC;
            if (isDay)
            {
                if (variant == 0)
                {
                    // Smoked Obsidian-Gold ("学习")
                    backC = MediaColor.FromArgb(205, 86, 68, 42);
                    topC = MediaColor.FromArgb(195, 138, 108, 64);
                    botC = MediaColor.FromArgb(215, 58, 46, 30);
                    rimC = MediaColor.FromArgb(235, 244, 212, 148);
                    accentC = MediaColor.FromArgb(230, 255, 224, 148);
                }
                else if (variant == 1)
                {
                    // Warm Imperial Champagne Gold ("设计")
                    backC = MediaColor.FromArgb(220, 178, 128, 56);
                    topC = MediaColor.FromArgb(228, 245, 198, 112);
                    botC = MediaColor.FromArgb(228, 146, 98, 38);
                    rimC = MediaColor.FromArgb(250, 255, 244, 206);
                    accentC = MediaColor.FromArgb(245, 255, 242, 194);
                }
                else
                {
                    // Champagne Rose-Platinum ("项目")
                    backC = MediaColor.FromArgb(205, 136, 116, 96);
                    topC = MediaColor.FromArgb(212, 222, 198, 168);
                    botC = MediaColor.FromArgb(212, 118, 98, 82);
                    rimC = MediaColor.FromArgb(242, 255, 240, 218);
                    accentC = MediaColor.FromArgb(235, 255, 232, 190);
                }
                if (hovered)
                {
                    topC = LerpColor(topC, MediaColor.FromArgb(245, 255, 224, 148), 0.42);
                    botC = LerpColor(botC, MediaColor.FromArgb(238, 186, 132, 56), 0.35);
                    rimC = MediaColor.FromArgb(255, 255, 250, 228);
                }
            }
            else
            {
                if (variant == 0)
                {
                    // Amethyst Violet Galaxy ("学习")
                    backC = MediaColor.FromArgb(210, 128, 84, 226);
                    topC = MediaColor.FromArgb(214, 174, 122, 255);
                    botC = MediaColor.FromArgb(222, 92, 48, 186);
                    rimC = MediaColor.FromArgb(245, 242, 222, 255);
                    accentC = MediaColor.FromArgb(240, 234, 198, 255);
                }
                else if (variant == 1)
                {
                    // Rose-Crystal Pink Galaxy ("设计")
                    backC = MediaColor.FromArgb(218, 202, 98, 196);
                    topC = MediaColor.FromArgb(228, 252, 164, 232);
                    botC = MediaColor.FromArgb(226, 164, 66, 168);
                    rimC = MediaColor.FromArgb(252, 255, 236, 252);
                    accentC = MediaColor.FromArgb(248, 255, 224, 250);
                }
                else
                {
                    // Starlight Sapphire Blue Galaxy ("项目")
                    backC = MediaColor.FromArgb(210, 86, 114, 224);
                    topC = MediaColor.FromArgb(216, 142, 178, 255);
                    botC = MediaColor.FromArgb(222, 62, 82, 184);
                    rimC = MediaColor.FromArgb(245, 224, 238, 255);
                    accentC = MediaColor.FromArgb(240, 210, 232, 255);
                }
                if (hovered)
                {
                    topC = LerpColor(topC, MediaColor.FromArgb(245, 255, 206, 250), 0.35);
                    rimC = MediaColor.FromArgb(255, 255, 252, 255);
                }
            }

            // Soft aura behind hovered folder
            if (hovered)
            {
                RadialGradientBrush hg = new RadialGradientBrush(
                    MediaColor.FromArgb(105, rimC.R, rimC.G, rimC.B),
                    MediaColor.FromArgb(0, rimC.R, rimC.G, rimC.B));
                hg.Freeze();
                dc.DrawEllipse(hg, null, new MediaPoint(s * 0.5, s * 0.56), s * 0.54, s * 0.44);
            }

            // Back plate
            LinearGradientBrush backBr = new LinearGradientBrush(
                LerpColor(backC, MediaColor.FromArgb(backC.A, 255, 255, 255), 0.18), backC, 90);
            backBr.Freeze();
            dc.DrawGeometry(backBr, MakePen(MakeBrush(195, rimC.R, rimC.G, rimC.B), 1.05, true), backGeo);

            // Subtle inner glass document peek bar
            dc.DrawRoundedRectangle(MakeBrush(70, 255, 252, 248), null,
                new Rect(s * 0.14, s * 0.285, s * 0.72, s * 0.06), 2.0, 2.0);

            // Front translucent glass flap
            LinearGradientBrush frontBr = new LinearGradientBrush(topC, botC, 75);
            frontBr.Freeze();
            dc.DrawRoundedRectangle(frontBr, null, frontRect, fr, fr);

            dc.PushClip(frontClip);
            try
            {
                // Top glossy glass reflection sweep
                LinearGradientBrush topGlass = new LinearGradientBrush(
                    MediaColor.FromArgb(hovered ? (byte)115 : (byte)80, 255, 255, 255),
                    MediaColor.FromArgb(0, 255, 255, 255), 90);
                topGlass.Freeze();
                dc.DrawRectangle(topGlass, null, new Rect(frontRect.X, frontRect.Y, frontRect.Width, frontRect.Height * 0.45));

                if (isDay)
                {
                    // Twin delicate intersecting golden orbital wire arcs + tiny planet beads (Image 1 folders!)
                    dc.PushTransform(new RotateTransform(-16, s * 0.5, s * 0.62));
                    dc.DrawEllipse(null, MakePen(MakeBrush(185, accentC.R, accentC.G, accentC.B), 0.85, true),
                        new MediaPoint(s * 0.5, s * 0.62), s * 0.36, s * 0.11);
                    dc.Pop();

                    dc.PushTransform(new RotateTransform(14, s * 0.52, s * 0.64));
                    dc.DrawEllipse(null, MakePen(MakeBrush(125, accentC.R, accentC.G, accentC.B), 0.65, true),
                        new MediaPoint(s * 0.52, s * 0.64), s * 0.31, s * 0.085);
                    dc.Pop();

                    dc.DrawEllipse(MakeBrush(245, 255, 248, 224), null, new MediaPoint(s * 0.26, s * 0.68), 2.0, 2.0);
                    dc.DrawEllipse(MakeBrush(240, 255, 232, 168), null, new MediaPoint(s * 0.72, s * 0.53), 1.65, 1.65);
                    dc.DrawEllipse(MakeBrush(215, 255, 236, 182), null, new MediaPoint(s * 0.49, s * 0.70), 1.3, 1.3);
                    // Micro gold dust
                    double[] dx = new double[] { 0.20, 0.35, 0.42, 0.58, 0.66, 0.80, 0.31, 0.62 };
                    double[] dy = new double[] { 0.55, 0.74, 0.56, 0.66, 0.48, 0.60, 0.62, 0.76 };
                    for (int k = 0; k < dx.Length; k++)
                    {
                        dc.DrawEllipse(MakeBrush(155, 255, 240, 198), null, new MediaPoint(s * dx[k], s * dy[k]), 0.8, 0.8);
                    }
                }
                else
                {
                    // Diagonal luminous Milky Way stardust ribbon (Image 2 folders!)
                    StreamGeometry mw = new StreamGeometry();
                    using (StreamGeometryContext ctx = mw.Open())
                    {
                        ctx.BeginFigure(new MediaPoint(s * 0.04, s * 0.78), false, false);
                        ctx.QuadraticBezierTo(new MediaPoint(s * 0.48, s * 0.58), new MediaPoint(s * 0.96, s * 0.42), true, false);
                    }
                    mw.Freeze();
                    dc.DrawGeometry(null, MakePen(MakeBrush(75, 255, 224, 255), 8.5, true), mw);
                    dc.DrawGeometry(null, MakePen(MakeBrush(135, 255, 240, 255), 3.4, true), mw);
                    dc.DrawGeometry(null, MakePen(MakeBrush(195, 255, 252, 255), 1.0, true), mw);

                    // Twinkling white galaxy specks + tiny 4-point star
                    double[] sx = new double[] { 0.18, 0.28, 0.36, 0.44, 0.54, 0.63, 0.71, 0.80, 0.32, 0.59, 0.76, 0.23 };
                    double[] sy = new double[] { 0.71, 0.63, 0.68, 0.58, 0.62, 0.52, 0.56, 0.48, 0.52, 0.72, 0.66, 0.77 };
                    for (int k = 0; k < sx.Length; k++)
                    {
                        double rDot = (k % 3 == 0) ? 1.25 : 0.75;
                        dc.DrawEllipse(MakeBrush(225, 255, 250, 255), null, new MediaPoint(s * sx[k], s * sy[k]), rDot, rDot);
                    }
                    DrawFourPointStar(dc, s * 0.68, s * 0.51, 3.6, 4.4, 0.22,
                        MediaColor.FromArgb(245, 255, 252, 255), MediaColor.FromArgb(200, accentC.R, accentC.G, accentC.B), 0, false);
                }
            }
            finally
            {
                dc.Pop();
            }

            // Crisp specular rim on front glass flap + bright top crease line
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(rimC.A, rimC.R, rimC.G, rimC.B), hovered ? 1.55 : 1.2, true), frontRect, fr, fr);
            dc.DrawLine(MakePen(MakeBrush(215, 255, 252, 248), 0.9, true),
                new MediaPoint(s * 0.16, s * 0.325), new MediaPoint(s * 0.84, s * 0.325));
        }

        // ==================== MINI EMBLEMS (FILEBOX HEADER & SETTINGS LIVE PREVIEW) ====================

        public static ImageSource GetMiniEmblem(bool isDay, bool secondary)
        {
            string key = (isDay ? "D" : "N") + (secondary ? "2" : "1");
            DrawingImage cached;
            if (_miniEmblemCache.TryGetValue(key, out cached)) return cached;

            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                // Transparent bounds so Viewbox/Image centers accurately
                dc.DrawRectangle(MediaBrushes.Transparent, null, new Rect(0, 0, 32, 32));
                if (isDay)
                {
                    if (secondary)
                    {
                        DrawFourPointStar(dc, 16, 16, 10.5, 11.5, 0.22,
                            MediaColor.FromRgb(255, 252, 236), MediaColor.FromRgb(255, 206, 104), 0, true);
                    }
                    else
                    {
                        DrawGoldArmillarySphere(dc, 16, 16, 11.2, 0.65, true, 0.15);
                    }
                }
                else
                {
                    if (secondary)
                    {
                        DrawFourPointStar(dc, 16, 16, 9.5, 12.0, 0.22,
                            MediaColor.FromRgb(255, 250, 255), MediaColor.FromRgb(206, 142, 255), 0, true);
                    }
                    else
                    {
                        DrawCrystalCrescentMoon(dc, 16, 16, 10.8, 0.8, false, true, 0.15);
                    }
                }
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            _miniEmblemCache[key] = di;
            return di;
        }
    }
}
