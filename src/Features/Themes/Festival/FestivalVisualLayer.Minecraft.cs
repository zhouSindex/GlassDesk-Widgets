using System;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    public partial class FestivalVisualLayer
    {
        // ==================== 9. MINECRAFT THEME (我的世界 · 草方块像素顶边、闪烁像素火把、苦力怕与钻石矿、经验球) ====================

        private void BuildMinecraftScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(4.0, cornerRadius * 0.45));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(72, 128, 232, 92),
                MediaColor.FromArgb(30, 74, 224, 214),
                MediaColor.FromArgb(0, 34, 66, 36));

            // 1. Stepped Minecraft Grass-Block Pixel Overhang along the top edge (草方块像素锯齿顶边)!
            double pxSz = 6.0;
            MediaColor[] grassCols = new MediaColor[]
            {
                MediaColor.FromArgb(205, 92, 196, 62),
                MediaColor.FromArgb(195, 76, 172, 48),
                MediaColor.FromArgb(215, 114, 218, 78),
                MediaColor.FromArgb(185, 62, 146, 40)
            };
            int colsCount = Math.Max(4, (int)Math.Floor((w - edgeInset * 2.0) / pxSz));
            int[] stepPattern = new int[] { 2, 1, 2, 3, 1, 2, 2, 1, 3, 2, 1, 2 };
            double startGX = edgeInset;
            double topGY = isFeathered ? 4.0 : 0.0;

            for (int c = 0; c < colsCount; c++)
            {
                int depth = stepPattern[c % stepPattern.Length];
                for (int r = 0; r < depth; r++)
                {
                    Rectangle block = new Rectangle
                    {
                        Width = pxSz,
                        Height = pxSz,
                        Fill = new SolidColorBrush(grassCols[(c * 3 + r) % grassCols.Length]),
                        SnapsToDevicePixels = true,
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(block, startGX + c * pxSz);
                    Canvas.SetTop(block, topGY + r * pxSz);
                    BgCanvas.Children.Add(block);
                }
            }

            // 2. Bottom Pixel Stone + Shimmering Diamond Ore & Redstone Ore strip (底部钻石/红石矿层)!
            if (!isFeathered)
            {
                int bCols = Math.Max(4, (int)Math.Ceiling(w / pxSz));
                for (int c = 0; c < bCols; c++)
                {
                    int rows = (c % 4 == 0 || c % 7 == 0) ? 2 : 1;
                    for (int r = 0; r < rows; r++)
                    {
                        bool isDiamond = ((c * 7 + r * 3) % 13 == 0);
                        bool isRedstone = (!isDiamond && (c * 5 + r * 2) % 17 == 0);
                        MediaColor bc = isDiamond
                            ? MediaColor.FromArgb(220, 82, 242, 234)
                            : (isRedstone
                                ? MediaColor.FromArgb(210, 242, 56, 56)
                                : MediaColor.FromArgb(115, (byte)(88 + (c % 3) * 14), (byte)(94 + (c % 2) * 12), 98));
                        Rectangle st = new Rectangle { Width = pxSz, Height = pxSz, Fill = new SolidColorBrush(bc), SnapsToDevicePixels = true, IsHitTestVisible = false };
                        Canvas.SetLeft(st, c * pxSz);
                        Canvas.SetTop(st, h - (r + 1) * pxSz);
                        BgCanvas.Children.Add(st);
                    }
                }
            }

            // 3. Mounted Flickering Pixel Torches along the top (闪烁像素火把 + 暖橘光晕)!
            int torchCount = isTallBox ? 2 : Math.Max(3, (int)Math.Round((w - edgeInset * 2.0) / 230.0));
            for (int i = 0; i < torchCount; i++)
            {
                double u = (i + 1.0) / (torchCount + 1.0);
                double tx = edgeInset + u * Math.Max(60.0, w - edgeInset * 2.0);
                AddMinecraftTorch(tx, topGY + 5.0, i);
            }

            // 4. Authentic 3D Isometric Minecraft Creeper Watermark on FileBox!
            if (isTallBox)
            {
                BitmapSource crBmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.fest.mc_creeper.png");
                if (crBmp != null)
                {
                    MediaImage creeperImg = new MediaImage
                    {
                        Source = crBmp,
                        Width = 42,
                        Height = 84,
                        Stretch = Stretch.Uniform,
                        Opacity = 0.34,
                        IsHitTestVisible = false
                    };
                    RenderOptions.SetBitmapScalingMode(creeperImg, BitmapScalingMode.HighQuality);
                    Canvas.SetLeft(creeperImg, w - 54.0);
                    Canvas.SetTop(creeperImg, h - 92.0);
                    BgCanvas.Children.Add(creeperImg);
                    _watermarkGlow = creeperImg;
                    _watermarkBaseOp = 0.34;
                }
            }

            // 5. Authentic Minecraft Particles: Glowing XP Orbs (经验球) + Pixel Enchanting/Diamond/Nether Cubes!
            int xpCount = isTallBox ? 11 : Math.Max(9, (int)(w / 90.0));
            for (int i = 0; i < xpCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(245, 224, 255, 92), MediaColor.FromArgb(145, 96, 240, 72), true);

            MediaColor[] cubeCols = new MediaColor[]
            {
                MediaColor.FromArgb(230, 86, 242, 234),  // Diamond cyan
                MediaColor.FromArgb(225, 196, 108, 255), // Nether portal purple
                MediaColor.FromArgb(230, 255, 174, 56),  // Torch ember amber
                MediaColor.FromArgb(225, 118, 232, 82)   // Emerald green
            };
            int cubeCount = isTallBox ? 14 : Math.Max(12, (int)(w / 72.0));
            for (int i = 0; i < cubeCount; i++) AddPixelCubeParticle(w, h, cubeCols[i % cubeCols.Length]);
        }

        private void AddMinecraftTorch(double cx, double topY, int idx)
        {
            // Warm flickering torchlight radial halo
            Ellipse halo = new Ellipse { Width = 46, Height = 46, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(150, 255, 178, 52), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 255, 118, 24), 0.45));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 118, 24), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - 23); Canvas.SetTop(halo, topY - 16);
            FgCanvas.Children.Add(halo);

            // Authentic Minecraft pixel torch sprite
            BitmapSource torchBmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.fest.mc_torch.png");
            if (torchBmp != null)
            {
                MediaImage tImg = new MediaImage
                {
                    Source = torchBmp,
                    Width = 22,
                    Height = 22,
                    Stretch = Stretch.Uniform,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(tImg, BitmapScalingMode.NearestNeighbor);
                Canvas.SetLeft(tImg, cx - 11); Canvas.SetTop(tImg, topY - 2);
                FgCanvas.Children.Add(tImg);
            }

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo;
            node.Phase = idx * 1.9 + _rng.NextDouble(); node.Speed = 3.8 + (idx % 3) * 0.9;
            node.BaseHaloOpacity = 0.78;
            _nodes.Add(node);
        }

        private void AddPixelCubeParticle(double w, double h, MediaColor color)
        {
            double sz = 4.0 + _rng.Next(4); // crisp 4-7px square pixel!
            Rectangle sq = new Rectangle
            {
                Width = sz, Height = sz,
                Fill = new SolidColorBrush(color),
                Stroke = new SolidColorBrush(MediaColor.FromArgb(145, 255, 255, 255)),
                StrokeThickness = 0.6,
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            sq.RenderTransform = tg;

            double px = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.42;
            sq.Opacity = baseOp;
            FgCanvas.Children.Add(sq);

            ParticleNode p = new ParticleNode();
            p.Visual = sq; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(8.0 + _rng.NextDouble() * 12.0);
            p.DriftAmp = 4.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.8; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (24.0 + _rng.NextDouble() * 38.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }
    }
}
