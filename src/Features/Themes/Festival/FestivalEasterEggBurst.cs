using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    internal class FestivalBurstParticle
    {
        public UIElement Visual;
        public TranslateTransform Pos;
        public RotateTransform Rot;
        public ScaleTransform Scale;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Gravity;
        public double Drag;
        public double Angle;
        public double Spin;
        public double Life;
        public double MaxLife;
        public bool IsText;
        public bool IsRing;
    }

    internal static class FestivalEasterEggBurst
    {
        private static readonly Random Rng = new Random();

        public static string GetPrimaryEmblemResource(string festivalKey, bool secondary)
        {
            string k = (festivalKey ?? "").ToLowerInvariant();
            if (k == "spring_festival") return secondary ? "GlassDesk.fest.sf_pagoda.png" : "GlassDesk.fest.sf_lantern.png";
            if (k == "christmas")       return secondary ? "GlassDesk.fest.xmas_snowman.png" : "GlassDesk.fest.xmas_tree.png";
            if (k == "sakura")          return secondary ? "GlassDesk.fest.sakura_chime.png" : "GlassDesk.fest.sakura_branch.png";
            if (k == "mid_autumn")      return secondary ? "GlassDesk.fest.ma_rabbit.png" : "GlassDesk.fest.ma_moon.png";
            if (k == "valentine")       return secondary ? "GlassDesk.fest.val_balloon.png" : "GlassDesk.fest.val_rose.png";
            if (k == "new_year")        return secondary ? "GlassDesk.fest.ny_crown.png" : "GlassDesk.fest.ny_popper.png";
            if (k == "halloween")       return secondary ? "GlassDesk.fest.hw_cat.png" : "GlassDesk.fest.hw_pumpkin.png";
            if (k == "minecraft")       return secondary ? "GlassDesk.fest.mc_bee.png" : "GlassDesk.fest.mc_diamond.png";
            if (k == "naiwa")           return secondary ? "GlassDesk.naiwa_cut_laugh.png" : "GlassDesk.naiwa_cut_heart.png";
            return null;
        }

        public static void Spawn(
            Canvas hostCanvas,
            List<FestivalBurstParticle> pool,
            string festivalKey,
            double originX,
            double originY,
            string tagHint,
            bool compact)
        {
            if (hostCanvas == null || pool == null) return;
            string k = (festivalKey ?? "none").ToLowerInvariant();
            if (k == "naiwa")
            {
                NaiwaAudioPlayer.PlayThunderLaugh();
            }

            // Cap active particle pool so rapid spam-clicking stays silky smooth
            while (pool.Count > 75)
            {
                hostCanvas.Children.Remove(pool[0].Visual);
                pool.RemoveAt(0);
            }

            MediaColor[] colors;
            string[] words;
            string[] glyphs;
            double gravity = 165.0;

            if (k == "spring_festival")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 214, 72),
                    MediaColor.FromRgb(255, 76, 68),
                    MediaColor.FromRgb(255, 240, 148),
                    MediaColor.FromRgb(255, 148, 52)
                };
                words = new string[] { "福", "大吉", "旺!", "暴富", "如意" };
                glyphs = new string[] { "✦", "●", "◆", "福" };
            }
            else if (k == "christmas")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 255, 255),
                    MediaColor.FromRgb(142, 224, 255),
                    MediaColor.FromRgb(255, 216, 88),
                    MediaColor.FromRgb(255, 92, 108)
                };
                words = new string[] { "Merry!", "❄", "HoHo!", "Jingle♪" };
                glyphs = new string[] { "❄", "✦", "★", "●" };
                gravity = 88.0;
            }
            else if (k == "sakura")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 186, 212),
                    MediaColor.FromRgb(255, 224, 236),
                    MediaColor.FromRgb(255, 142, 184),
                    MediaColor.FromRgb(255, 244, 248)
                };
                words = new string[] { "满开 ✿", "叮铃♪", "春风", "❀" };
                glyphs = new string[] { "✿", "❀", "✦", "●" };
                gravity = 62.0;
            }
            else if (k == "mid_autumn")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 224, 112),
                    MediaColor.FromRgb(255, 246, 192),
                    MediaColor.FromRgb(255, 186, 142),
                    MediaColor.FromRgb(255, 162, 198)
                };
                words = new string[] { "团圆", "赏月✦", "玉兔♪", "桂香" };
                glyphs = new string[] { "✦", "★", "●", "✿" };
                gravity = 76.0;
            }
            else if (k == "valentine")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 86, 132),
                    MediaColor.FromRgb(255, 152, 186),
                    MediaColor.FromRgb(255, 220, 232),
                    MediaColor.FromRgb(255, 206, 118)
                };
                words = new string[] { "Love ♥", "Sweet!", "心动♥", "♥♥" };
                glyphs = new string[] { "♥", "♡", "✦", "✿" };
                gravity = 58.0;
            }
            else if (k == "new_year")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 220, 82),
                    MediaColor.FromRgb(108, 218, 255),
                    MediaColor.FromRgb(255, 118, 178),
                    MediaColor.FromRgb(168, 255, 132)
                };
                words = new string[] { "Happy!", "干杯✨", "好运+", "BOOM!" };
                glyphs = new string[] { "★", "✦", "◆", "●" };
                gravity = 148.0;
            }
            else if (k == "halloween")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 154, 42),
                    MediaColor.FromRgb(194, 128, 255),
                    MediaColor.FromRgb(112, 242, 218),
                    MediaColor.FromRgb(255, 224, 108)
                };
                words = new string[] { "Boo!", "Treat!", "喵~✦", "Trick!" };
                glyphs = new string[] { "✦", "★", "◆", "●" };
                gravity = 92.0;
            }
            else if (k == "minecraft")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(126, 255, 78),
                    MediaColor.FromRgb(238, 255, 96),
                    MediaColor.FromRgb(78, 240, 255),
                    MediaColor.FromRgb(92, 222, 118)
                };
                words = string.Equals(tagHint, "creeper", StringComparison.OrdinalIgnoreCase)
                    ? new string[] { "Tsss... +XP!", "SAFE BOOM!" }
                    : new string[] { "+10 XP", "Buzz♪", "Diamond!", "✦ +XP" };
                glyphs = new string[] { "■", "◆", "●", "✦" };
                gravity = 160.0;
            }
            else if (k == "btth")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(60, 232, 214),
                    MediaColor.FromRgb(102, 191, 255),
                    MediaColor.FromRgb(181, 120, 255),
                    MediaColor.FromRgb(255, 115, 198),
                    MediaColor.FromRgb(255, 155, 61),
                    MediaColor.FromRgb(255, 232, 158)
                };
                words = new string[] { "异火!", "佛怒火莲", "青莲地心火", "帝炎 ✦" };
                glyphs = new string[] { "✦", "◆", "●", "✧" };
                gravity = -48.0; // Embers rise naturally!
            }
            else if (k == "starry")
            {
                bool isDay = StarryThemeRenderer.IsCurrentDay();
                if (isDay)
                {
                    colors = new MediaColor[]
                    {
                        MediaColor.FromRgb(255, 244, 204),
                        MediaColor.FromRgb(255, 212, 114),
                        MediaColor.FromRgb(224, 174, 78),
                        MediaColor.FromRgb(255, 252, 238)
                    };
                    words = new string[] { "✦", "Solstice", "Orbit ✦", "✧" };
                    glyphs = new string[] { "✦", "✧", "●", "◆" };
                    gravity = 42.0;
                }
                else
                {
                    colors = new MediaColor[]
                    {
                        MediaColor.FromRgb(255, 248, 255),
                        MediaColor.FromRgb(214, 152, 255),
                        MediaColor.FromRgb(252, 168, 242),
                        MediaColor.FromRgb(166, 198, 255)
                    };
                    words = new string[] { "✦", "Nebula", "Lunar ☾", "✧" };
                    glyphs = new string[] { "✦", "✧", "◆", "●" };
                    gravity = 36.0;
                }
            }
            else
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 234, 72),
                    MediaColor.FromRgb(82, 236, 255),
                    MediaColor.FromRgb(255, 148, 82)
                };
                words = new string[] { "哈哈哈⚡", "雷霆!", "嘎嘎嘎!" };
                glyphs = new string[] { "⚡", "★", "✦", "●" };
                gravity = 135.0;
            }

            int count = compact ? 11 : 16;
            double speedScale = compact ? 0.72 : 1.0;
            for (int i = 0; i < count; i++)
            {
                double ang = -Math.PI + (Rng.NextDouble() * Math.PI * 1.45 - Math.PI * 0.22);
                double spd = (55.0 + Rng.NextDouble() * 115.0) * speedScale;
                MediaColor col = colors[Rng.Next(colors.Length)];
                SolidColorBrush br = new SolidColorBrush(col);
                br.Freeze();

                UIElement vis;
                if (i % 3 == 0)
                {
                    double sz = compact ? (4.5 + Rng.NextDouble() * 3.0) : (5.0 + Rng.NextDouble() * 4.0);
                    vis = new Ellipse
                    {
                        Width = sz,
                        Height = sz,
                        Fill = br,
                        IsHitTestVisible = false
                    };
                }
                else
                {
                    string gl = glyphs[Rng.Next(glyphs.Length)];
                    vis = new TextBlock
                    {
                        Text = gl,
                        FontSize = (compact ? 9.5 : 11.5) + Rng.NextDouble() * 4.0,
                        FontWeight = FontWeights.Bold,
                        Foreground = br,
                        IsHitTestVisible = false
                    };
                }

                TranslateTransform pos = new TranslateTransform(originX, originY);
                RotateTransform rot = new RotateTransform(Rng.NextDouble() * 360.0, 5, 5);
                ScaleTransform sc = new ScaleTransform(1.0, 1.0, 5, 5);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(sc);
                tg.Children.Add(rot);
                tg.Children.Add(pos);
                vis.RenderTransform = tg;
                hostCanvas.Children.Add(vis);

                double maxLife = 0.78 + Rng.NextDouble() * 0.62;
                pool.Add(new FestivalBurstParticle
                {
                    Visual = vis,
                    Pos = pos,
                    Rot = rot,
                    Scale = sc,
                    X = originX,
                    Y = originY,
                    Vx = Math.Cos(ang) * spd,
                    Vy = Math.Sin(ang) * spd - (compact ? 18.0 : 32.0),
                    Gravity = gravity,
                    Drag = 0.96,
                    Angle = rot.Angle,
                    Spin = (Rng.NextDouble() - 0.5) * 320.0,
                    Life = maxLife,
                    MaxLife = maxLife,
                    IsText = false
                });
            }

            bool isFlagshipHero =
                (string.Equals(k, "christmas", StringComparison.OrdinalIgnoreCase) && string.Equals(tagHint, "tree", StringComparison.OrdinalIgnoreCase)) ||
                (string.Equals(k, "spring_festival", StringComparison.OrdinalIgnoreCase) && string.Equals(tagHint, "dragon", StringComparison.OrdinalIgnoreCase)) ||
                (string.Equals(k, "minecraft", StringComparison.OrdinalIgnoreCase) && string.Equals(tagHint, "creeper", StringComparison.OrdinalIgnoreCase)) ||
                string.Equals(k, "starry", StringComparison.OrdinalIgnoreCase);

            if (isFlagshipHero)
            {
                // Luminous expanding shockwave ring + extra glowing sparks (NO plain text pill bubble!)
                double ringSz = compact ? 38.0 : 54.0;
                MediaColor ringCol = colors[0];
                Ellipse ring = new Ellipse
                {
                    Width = ringSz,
                    Height = ringSz,
                    Stroke = new SolidColorBrush(MediaColor.FromArgb(230, ringCol.R, ringCol.G, ringCol.B)),
                    StrokeThickness = compact ? 2.2 : 3.0,
                    Fill = null,
                    IsHitTestVisible = false
                };
                TranslateTransform rPos = new TranslateTransform(originX - ringSz * 0.5, originY - ringSz * 0.5);
                ScaleTransform rSc = new ScaleTransform(0.28, 0.28, ringSz * 0.5, ringSz * 0.5);
                TransformGroup rTg = new TransformGroup();
                rTg.Children.Add(rSc);
                rTg.Children.Add(rPos);
                ring.RenderTransform = rTg;
                hostCanvas.Children.Add(ring);
                pool.Add(new FestivalBurstParticle
                {
                    Visual = ring,
                    Pos = rPos,
                    Scale = rSc,
                    X = originX - ringSz * 0.5,
                    Y = originY - ringSz * 0.5,
                    Life = 0.52,
                    MaxLife = 0.52,
                    IsRing = true
                });

                // Second delicate inner star-halo burst for richer visual flair
                int extra = compact ? 6 : 12;
                for (int e = 0; e < extra; e++)
                {
                    double ang = (e / (double)extra) * Math.PI * 2.0 + Rng.NextDouble() * 0.25;
                    double spd = (42.0 + Rng.NextDouble() * 98.0) * speedScale;
                    MediaColor ec = colors[e % colors.Length];
                    double rDot = 4.0 + Rng.NextDouble() * 4.5;
                    RadialGradientBrush orbBr = new RadialGradientBrush(
                        MediaColor.FromArgb(245, 255, 252, 246),
                        MediaColor.FromArgb(0, ec.R, ec.G, ec.B));
                    orbBr.Freeze();
                    Ellipse orb = new Ellipse { Width = rDot * 2.2, Height = rDot * 2.2, Fill = orbBr, IsHitTestVisible = false };
                    TranslateTransform ep = new TranslateTransform(originX - rDot, originY - rDot);
                    ScaleTransform es = new ScaleTransform(1.0, 1.0, rDot, rDot);
                    TransformGroup etg = new TransformGroup();
                    etg.Children.Add(es); etg.Children.Add(ep);
                    orb.RenderTransform = etg;
                    hostCanvas.Children.Add(orb);
                    double ml = 0.65 + Rng.NextDouble() * 0.45;
                    pool.Add(new FestivalBurstParticle
                    {
                        Visual = orb,
                        Pos = ep,
                        Scale = es,
                        X = originX - rDot,
                        Y = originY - rDot,
                        Vx = Math.Cos(ang) * spd,
                        Vy = Math.Sin(ang) * spd - 16.0,
                        Gravity = gravity * 0.45,
                        Drag = 0.95,
                        Life = ml,
                        MaxLife = ml
                    });
                }
                return;
            }

            // Cute rising floating caption toast for secondary/supporting props
            string caption = words[Rng.Next(words.Length)];
            MediaColor txtCol = colors[0];
            SolidColorBrush txtBr = new SolidColorBrush(txtCol);
            txtBr.Freeze();
            SolidColorBrush pillBg = new SolidColorBrush(MediaColor.FromArgb(165, 22, 18, 36));
            pillBg.Freeze();
            Border toast = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Background = pillBg,
                BorderBrush = txtBr,
                BorderThickness = new Thickness(0.9),
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = caption,
                    FontSize = compact ? 10.0 : 11.0,
                    FontWeight = FontWeights.Bold,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    Foreground = txtBr
                }
            };
            TranslateTransform tPos = new TranslateTransform(originX - 22.0, originY - 16.0);
            ScaleTransform tSc = new ScaleTransform(0.75, 0.75, 22, 10);
            TransformGroup tTg = new TransformGroup();
            tTg.Children.Add(tSc);
            tTg.Children.Add(tPos);
            toast.RenderTransform = tTg;
            hostCanvas.Children.Add(toast);

            pool.Add(new FestivalBurstParticle
            {
                Visual = toast,
                Pos = tPos,
                Rot = null,
                Scale = tSc,
                X = originX - 22.0,
                Y = originY - 16.0,
                Vx = (Rng.NextDouble() - 0.5) * 14.0,
                Vy = compact ? -28.0 : -36.0,
                Gravity = -6.0,
                Drag = 0.985,
                Life = 1.25,
                MaxLife = 1.25,
                IsText = true
            });
        }

        public static bool TickPool(Canvas hostCanvas, List<FestivalBurstParticle> pool, double dt)
        {
            if (pool == null || pool.Count == 0) return false;
            double dragStep = Math.Pow(0.96, dt * 60.0);
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                FestivalBurstParticle p = pool[i];
                p.Life -= dt;
                if (p.Life <= 0.0)
                {
                    if (hostCanvas != null) hostCanvas.Children.Remove(p.Visual);
                    pool.RemoveAt(i);
                    continue;
                }
                double frac = p.Life / p.MaxLife;
                if (p.IsRing)
                {
                    double prog = 1.0 - frac;
                    double rs = 0.28 + (1.0 - (1.0 - prog) * (1.0 - prog)) * 2.15;
                    p.Scale.ScaleX = rs;
                    p.Scale.ScaleY = rs;
                    p.Visual.Opacity = frac * frac * 0.92;
                    continue;
                }
                p.Vy += p.Gravity * dt;
                if (!p.IsText)
                {
                    p.Vx *= dragStep;
                    p.Vy *= dragStep;
                }
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Pos.X = p.X;
                p.Pos.Y = p.Y;

                if (p.Rot != null)
                {
                    p.Angle += p.Spin * dt;
                    p.Rot.Angle = p.Angle;
                }
                if (p.IsText)
                {
                    double pop = (frac > 0.82) ? (0.75 + (1.0 - frac) / 0.18 * 0.35) : 1.05;
                    p.Scale.ScaleX = pop;
                    p.Scale.ScaleY = pop;
                    p.Visual.Opacity = (frac < 0.35) ? (frac / 0.35) : 1.0;
                }
                else
                {
                    double s = 0.55 + 0.55 * Math.Min(1.0, frac * 1.4);
                    p.Scale.ScaleX = s;
                    p.Scale.ScaleY = s;
                    p.Visual.Opacity = (frac < 0.45) ? (frac / 0.45) : 1.0;
                }
            }
            return pool.Count > 0;
        }
    }
}
