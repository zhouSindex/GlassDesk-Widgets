using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaFontFamily = System.Windows.Media.FontFamily;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
        // ==================== Text Sampling & Pre-Baked Scrim/Shadow Mask (C2) ====================

        private void AssignTextTargets(
            string mainText, string subText, string fontName, FontStyle style,
            double mainSizeFrac, double subSizeFrac, bool preserveSunRoles01)
        {
            List<MediaPoint> pts = SampleTextPointsAndBakeMask(mainText, subText, fontName, style, mainSizeFrac, subSizeFrac);
            if (pts.Count == 0) return;

            for (int i = pts.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                MediaPoint tmp = pts[i];
                pts[i] = pts[j];
                pts[j] = tmp;
            }

            int pIdx = 0;
            for (int i = 0; i < _parts.Length; i++)
            {
                int role = _parts[i].Role;
                if (role == 9) continue;
                if (preserveSunRoles01 && (role == 0 || role == 1))
                {
                    _parts[i].HasTextTarget = false;
                    continue;
                }
                MediaPoint pt = pts[pIdx % pts.Count];
                double jx = (pIdx >= pts.Count) ? ((_rng.NextDouble() - 0.5) * 0.75) : 0.0;
                double jy = (pIdx >= pts.Count) ? ((_rng.NextDouble() - 0.5) * 0.75) : 0.0;
                _parts[i].Tx = pt.X + jx;
                _parts[i].Ty = pt.Y + jy;
                _parts[i].HasTextTarget = true;
                pIdx++;
            }
        }

        private List<MediaPoint> SampleTextPointsAndBakeMask(string mainText, string subText, string fontName, FontStyle style, double mainSizeFrac, double subSizeFrac)
        {
            List<MediaPoint> list = new List<MediaPoint>(2400);
            _textTopY = _bh * 0.36;
            _textBottomY = _bh * 0.64;
            try
            {
                Typeface tfMain = new Typeface(new MediaFontFamily(fontName), style, FontWeights.Bold, FontStretches.Normal);
                double mainPx = Math.Max(36.0, Math.Min(_bw * mainSizeFrac, _bh * 0.28));
                FormattedText ftMain = new FormattedText(
                    mainText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    tfMain, mainPx, MediaBrushes.White, 1.0);
                while (ftMain.Width > _bw * 0.84 && mainPx > 28.0)
                {
                    mainPx *= 0.90;
                    ftMain = new FormattedText(mainText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tfMain, mainPx, MediaBrushes.White, 1.0);
                }

                FormattedText ftSub = null;
                if (!string.IsNullOrEmpty(subText))
                {
                    Typeface tfSub = new Typeface(new MediaFontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                    double subPx = Math.Max(14.0, _bw * subSizeFrac);
                    ftSub = new FormattedText(subText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tfSub, subPx, MediaBrushes.White, 1.0);
                }

                double totalH = ftMain.Height + ((ftSub != null) ? (ftSub.Height + 18.0) : 0.0);
                // Shift CARPE DIEM slightly downward so backlit eclipsed sun hovers cleanly above!
                double topY = (_kind == EasterEggShowKind.StarryDayArmillary)
                    ? ((_bh - totalH) * 0.57)
                    : ((_bh - totalH) * 0.48);
                double leftX = (_bw - ftMain.Width) * 0.5;
                _textTopY = topY;
                _textBottomY = topY + totalH;

                DrawingVisual dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                {
                    dc.DrawText(ftMain, new MediaPoint(leftX, topY));
                    if (ftSub != null)
                    {
                        dc.DrawText(ftSub, new MediaPoint((_bw - ftSub.Width) * 0.5, topY + ftMain.Height + 16.0));
                    }
                }

                RenderTargetBitmap rtb = new RenderTargetBitmap(_bw, _bh, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                int stride = _bw * 4;
                byte[] bytes = new byte[stride * _bh];
                rtb.CopyPixels(bytes, stride, 0);

                int step = 3;
                int hits = 0;
                for (int y = 0; y < _bh; y += step)
                {
                    int row = y * stride;
                    for (int x = 0; x < _bw; x += step)
                    {
                        if (bytes[row + x * 4 + 3] >= 115) hits++;
                    }
                }
                if (hits > 4200) step = 4;
                else if (hits > 2900) step = 3;
                else if (hits < 1200) step = 2;

                int minX = _bw, maxX = 0, minY = _bh, maxY = 0;
                for (int y = 0; y < _bh; y += step)
                {
                    int row = y * stride;
                    for (int x = 0; x < _bw; x += step)
                    {
                        if (bytes[row + x * 4 + 3] >= 115)
                        {
                            list.Add(new MediaPoint(x, y));
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                // Bake feathered bounding scrim + 2px dark glyph outline + (0,+2) soft shadow into _textMask ONCE!
                if (maxX > minX && maxY > minY)
                {
                    int padX = 34, padY = 24;
                    double rx = (maxX - minX) * 0.5 + padX;
                    double ry = (maxY - minY) * 0.5 + padY;
                    double cx = (minX + maxX) * 0.5;
                    double cy = (minY + maxY) * 0.5;
                    int y0 = Math.Max(0, minY - padY - 16);
                    int y1 = Math.Min(_bh - 1, maxY + padY + 16);
                    int x0 = Math.Max(0, minX - padX - 16);
                    int x1 = Math.Min(_bw - 1, maxX + padX + 16);

                    for (int y = y0; y <= y1; y++)
                    {
                        double dy = (y - cy) / Math.Max(1.0, ry);
                        int rowOut = y * _bw;
                        int rowSrc = y * stride;
                        int rowUp2 = Math.Max(0, y - 2) * stride;
                        for (int x = x0; x <= x1; x++)
                        {
                            double dx = (x - cx) / Math.Max(1.0, rx);
                            double d = Math.Sqrt(dx * dx + dy * dy);
                            double scrim = (d < 1.35) ? (0.58 * (1.0 - Smoothstep(0.68, 1.35, d))) : 0.0;

                            // 2px dark glyph outline & +2px drop shadow baked in for crisp readability on bright wallpapers
                            int gA = bytes[rowSrc + x * 4 + 3];
                            int sA = bytes[rowUp2 + x * 4 + 3];
                            double outline = (gA > 40) ? 0.55 : ((sA > 60) ? 0.45 : 0.0);
                            double m = Math.Max(scrim, outline);
                            if (m > 0.004)
                            {
                                _textMask[rowOut + x] = (byte)Math.Min(255, (int)Math.Round(m * 255.0));
                            }
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
            return list;
        }
    }
}
