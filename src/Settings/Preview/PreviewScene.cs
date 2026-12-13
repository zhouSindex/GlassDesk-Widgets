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
        private void UpdateLivePreviewStrip(bool fastDraft)
        {
            if (_previewDockBorder == null || _previewIconsRow == null || _host == null || _host.Config == null) return;
            try
            {
                if (!fastDraft) ApplyPreviewWallpaperBrush();
                bool isFileBoxTarget = string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase);
                DockSettings dc = GetEditingDockConfig() ?? GetSelectedDockCfg() ?? _host.Config.Dock;
                DockVisualDraft dv = (dc != null) ? _draft.GetOrCreateDockDraft(dc) : null;
                ThemeSettings active = GetEditingThemeDraft();
                bool followsFest = isFileBoxTarget ? _draft.GlobalTheme.SyncAll : (dv == null || !dv.UseCustomStyle);

                // Resolve strictly against DRAFT FestivalSettings (never mutates global FestivalEngine.ActiveSettings!)
                ResolvedGlassStyle style = ThemeEngine.Resolve(active, followsFest, _draft.Festival);
                int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
                bool isLiquid = ThemeEngine.IsLiquidMaterial(active);
                bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
                bool isSideless = ThemeEngine.IsSidelessBorder(active);
                bool isLace = ThemeEngine.IsLaceBorder(active);

                string fKeyPreview = followsFest ? (FestivalEngine.ResolveActiveFestivalKey(_draft.Festival) ?? "none") : "none";
                bool isStarryPrev = StarryThemeRenderer.IsStarryKey(fKeyPreview);
                bool starryDayPrev = isStarryPrev && StarryThemeRenderer.ResolveIsDay(_draft.Festival, DateTime.Now);

                if (isFileBoxTarget && _previewBoxCard != null)
                {
                    _previewDockBorder.Visibility = Visibility.Collapsed;
                    _previewBoxCard.Visibility = Visibility.Visible;
                    _previewBoxCard.Width = 228;
                    _previewBoxCard.Height = 58;
                    _previewBoxCard.CornerRadius = new CornerRadius(starryDayPrev ? 0 : 10);
                    _previewBoxCard.Clip = starryDayPrev ? StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, 228, 58, 7.0) : null;

                    if (isLiquid)
                    {
                        _previewBoxCard.BorderThickness = new Thickness(0);
                        _previewBoxCard.Background = ThemeEngine.BuildLiquidGlassBrush(
                            228, 58, 10, style.R, style.G, style.B, opPct,
                            active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
                    }
                    else
                    {
                        _previewBoxCard.BorderThickness = style.OuterBorderThickness;
                        _previewBoxCard.BorderBrush = style.OuterBorderBrush;
                        _previewBoxCard.Background = style.OuterBackground;
                    }

                    StackPanel bsp = new StackPanel();
                    TextBlock bh = new TextBlock
                    {
                        Text = L.T("set_grp_box_title"),
                        FontSize = 9.2,
                        FontWeight = FontWeights.SemiBold,
                        FontFamily = UiFont,
                        Foreground = style.PrimaryTextBrush,
                        Margin = new Thickness(0, 0, 0, 4)
                    };
                    bsp.Children.Add(bh);
                    StackPanel tilesRow = new StackPanel { Orientation = Orientation.Horizontal };
                    MediaColor[] bCols = new MediaColor[]
                    {
                        MediaColor.FromRgb(242, 186, 84),
                        MediaColor.FromRgb(94, 166, 255),
                        MediaColor.FromRgb(236, 114, 134),
                        MediaColor.FromRgb(86, 206, 152),
                        MediaColor.FromRgb(176, 136, 252)
                    };
                    for (int i = 0; i < bCols.Length; i++)
                    {
                        tilesRow.Children.Add(new Border
                        {
                            Width = 28,
                            Height = 24,
                            CornerRadius = new CornerRadius(5),
                            Margin = new Thickness(0, 0, 7, 0),
                            Background = CreateFrozenBrush(215, bCols[i].R, bCols[i].G, bCols[i].B),
                            BorderBrush = CreateFrozenBrush(110, 255, 255, 255),
                            BorderThickness = new Thickness(0.6)
                        });
                    }
                    bsp.Children.Add(tilesRow);
                    _previewBoxCard.Child = bsp;
                }
                else
                {
                    if (_previewBoxCard != null) _previewBoxCard.Visibility = Visibility.Collapsed;
                    _previewDockBorder.Visibility = Visibility.Visible;

                    bool hideNames = (dc != null && dc.HideAppNames);
                    bool showRefl = (dv != null && dv.WaterReflection);
                    double realH = hideNames ? (showRefl ? 94.0 : 74.0) : (showRefl ? 110.0 : 92.0);
                    double pw = hideNames ? 344.0 : 386.0;
                    double ph = hideNames ? (showRefl ? 50.0 : 42.0) : (showRefl ? 56.0 : 49.0);
                    double realR = (dv != null) ? Math.Max(0.0, Math.Min(realH * 0.5, dv.CornerRadius)) : 23.0;
                    double pr = isSideless ? 0.0 : Math.Min(ph * 0.5, realR * (ph / Math.Max(1.0, realH)));

                    _previewDockBorder.Width = pw;
                    _previewDockBorder.Height = ph;
                    _previewDockBorder.CornerRadius = new CornerRadius(starryDayPrev ? 0 : pr);

                    if (starryDayPrev)
                    {
                        _previewDockBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, pw, ph, 8.5);
                    }
                    else if (!isSideless && pr > 0.5)
                    {
                        RectangleGeometry clip = new RectangleGeometry(new Rect(0, 0, pw, ph), pr, pr);
                        clip.Freeze();
                        _previewDockBorder.Clip = clip;
                    }
                    else
                    {
                        _previewDockBorder.Clip = null;
                    }

                    if (isLiquid)
                    {
                        _previewDockBorder.BorderThickness = new Thickness(0);
                        _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                        _previewDockBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                            pw, ph, pr, style.R, style.G, style.B, opPct,
                            active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
                    }
                    else if (isSideless)
                    {
                        _previewDockBorder.BorderThickness = new Thickness(0);
                        _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                        _previewDockBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                            pw, ph, style.R, style.G, style.B, opPct, active.FeatherBlend, style.IsDarkBackground, fastDraft);
                    }
                    else if (isFeather)
                    {
                        _previewDockBorder.BorderThickness = new Thickness(0);
                        _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                        _previewDockBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                            pw, ph, pr, style.R, style.G, style.B, opPct, active.FeatherBlend, fastDraft);
                    }
                    else
                    {
                        _previewDockBorder.BorderThickness = style.OuterBorderThickness;
                        _previewDockBorder.BorderBrush = style.OuterBorderBrush;
                        _previewDockBorder.Background = style.OuterBackground;
                    }

                    if (_previewLaceImg != null)
                    {
                        if (isStarryPrev)
                        {
                            _previewLaceImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(pw, ph, pr, starryDayPrev, false);
                            _previewLaceImg.Visibility = Visibility.Visible;
                        }
                        else if (isLace)
                        {
                            MediaColor lc = ThemeEngine.ResolveLaceColor(active, style, followsFest, _draft.Festival);
                            _previewLaceImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                                pw, ph, pr, active.BorderLaceStyle, lc, style.IsDarkBackground, opPct);
                            _previewLaceImg.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            _previewLaceImg.Visibility = Visibility.Collapsed;
                            _previewLaceImg.Source = null;
                        }
                    }

                    _previewIconsRow.Children.Clear();
                    double iconSz = hideNames ? 24.0 : 20.0;
                    double gapX = hideNames ? 11.0 : 15.0;

                    Border miniNine = new Border
                    {
                        Width = iconSz, Height = iconSz,
                        CornerRadius = new CornerRadius(iconSz * 0.28),
                        Background = style.ButtonRestBgBrush,
                        BorderBrush = style.ButtonRestBorderBrush,
                        BorderThickness = new Thickness(0.8)
                    };
                    Grid ng = new Grid { Width = 10, Height = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    for (int r = 0; r < 3; r++)
                        for (int c = 0; c < 3; c++)
                            ng.Children.Add(new Border
                            {
                                Width = 2.2, Height = 2.2, CornerRadius = new CornerRadius(0.8),
                                Background = style.PrimaryTextBrush,
                                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                                Margin = new Thickness(c * 3.8, r * 3.8, 0, 0)
                            });
                    miniNine.Child = ng;
                    _previewIconsRow.Children.Add(WrapMiniSlot(miniNine, iconSz, 0, hideNames, showRefl, style.PrimaryTextBrush, MediaColor.FromArgb(145, 255, 255, 255)));

                    _previewIconsRow.Children.Add(new Border
                    {
                        Width = 0.9, Height = Math.Max(14, ph - 16),
                        Margin = new Thickness(8, 0, 8, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = CreateFrozenBrush(95, 255, 255, 255)
                    });

                    ConveyorWindow srcWin = (dc != null) ? _host.FindDockById(dc.Id) : null;
                    bool usedRealIcons = false;
                    if (_previewUseMyLayout && srcWin != null && dc != null && dc.Items != null && dc.Items.Count > 0)
                    {
                        int count = Math.Min(6, dc.Items.Count);
                        for (int i = 0; i < count; i++)
                        {
                            DockItemConfig it = dc.Items[i];
                            BitmapSource bmp = srcWin.GetCachedIconPublic(it);
                            if (bmp == null) continue;
                            usedRealIcons = true;
                            System.Windows.Controls.Image im = new System.Windows.Controls.Image
                            {
                                Width = iconSz, Height = iconSz, Source = bmp, Stretch = Stretch.Uniform
                            };
                            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                            Border wrap = new Border { Width = iconSz, Height = iconSz, Child = im };
                            _previewIconsRow.Children.Add(WrapMiniSlot(wrap, iconSz, (i == count - 1) ? 0 : gapX, hideNames, showRefl, style.PrimaryTextBrush, MediaColor.FromRgb(180, 196, 255)));
                        }
                    }

                    if (!usedRealIcons)
                    {
                        MediaColor[] cols = new MediaColor[]
                        {
                            MediaColor.FromRgb(78, 158, 255),
                            MediaColor.FromRgb(255, 118, 146),
                            MediaColor.FromRgb(82, 212, 154),
                            MediaColor.FromRgb(255, 190, 76),
                            MediaColor.FromRgb(166, 124, 255),
                            MediaColor.FromRgb(72, 212, 226)
                        };
                        for (int i = 0; i < cols.Length; i++)
                        {
                            MediaColor c = cols[i];
                            Border tile = new Border
                            {
                                Width = iconSz, Height = iconSz,
                                CornerRadius = new CornerRadius(iconSz * 0.28),
                                Background = CreateFrozenBrush(245, c.R, c.G, c.B),
                                BorderBrush = CreateFrozenBrush(95, 255, 255, 255),
                                BorderThickness = new Thickness(0.7)
                            };
                            _previewIconsRow.Children.Add(WrapMiniSlot(tile, iconSz, (i == cols.Length - 1) ? 0 : gapX, hideNames, showRefl, style.PrimaryTextBrush, c));
                        }
                    }
                }

                // Side festival emblems strictly from draft FestivalSettings
                bool hasFest = !string.Equals(fKeyPreview, "none", StringComparison.OrdinalIgnoreCase);
                if (hasFest)
                {
                    if (OceanTheme.Is(fKeyPreview))
                    {
                        _previewFestL.Source = OceanTheme.Emblem(false);
                        _previewFestR.Source = OceanTheme.Emblem(true);
                    }
                    else if (isStarryPrev)
                    {
                        _previewFestL.Source = StarryThemeRenderer.GetMiniEmblem(starryDayPrev, false);
                        _previewFestR.Source = StarryThemeRenderer.GetMiniEmblem(starryDayPrev, true);
                    }
                    else
                    {
                        string r1 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKeyPreview, false);
                        string r2 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKeyPreview, true);
                        _previewFestL.Source = string.IsNullOrEmpty(r1) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r1);
                        _previewFestR.Source = string.IsNullOrEmpty(r2) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r2);
                    }
                    _previewFestL.Visibility = (_previewFestL.Source != null) ? Visibility.Visible : Visibility.Collapsed;
                    _previewFestR.Visibility = (_previewFestR.Source != null) ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    _previewFestL.Visibility = Visibility.Collapsed;
                    _previewFestR.Visibility = Visibility.Collapsed;
                }

                string matTxt = isLiquid ? L.T("mat_liquid") : L.T("mat_frosted");
                int parenIdx = matTxt.IndexOf('（');
                if (parenIdx < 0) parenIdx = matTxt.IndexOf('(');
                if (parenIdx > 0) matTxt = matTxt.Substring(0, parenIdx).Trim();
                string sysTag = active.FollowSystemTheme ? (" · " + L.T("set_tag_follow_sys")) : "";
                if (isFileBoxTarget)
                {
                    _previewMetaText.Text = string.Format("{0} · {1}%{2}", matTxt, opPct, sysTag);
                }
                else
                {
                    double showR = (dv != null) ? dv.CornerRadius : 23.0;
                    string reflTxt = (dv != null && dv.WaterReflection) ? (" · " + L.T("set_preview_refl_on")) : "";
                    _previewMetaText.Text = string.Format("{0} · {1}% · {2}{3}{4}",
                        matTxt, opPct, L.F("set_preview_radius", (int)Math.Round(showR)), reflTxt, sysTag);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
        }

        private static StackPanel WrapMiniSlot(Border tile, double iconSz, double rightMargin, bool hideNames, bool showRefl, MediaBrush textBrush, MediaColor reflCol)
        {
            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, rightMargin, 0)
            };
            sp.Children.Add(tile);
            if (showRefl)
            {
                LinearGradientBrush rf = new LinearGradientBrush(
                    MediaColor.FromArgb(135, reflCol.R, reflCol.G, reflCol.B),
                    MediaColor.FromArgb(0, reflCol.R, reflCol.G, reflCol.B),
                    90);
                rf.Freeze();
                sp.Children.Add(new Border
                {
                    Width = iconSz, Height = 6.5,
                    CornerRadius = new CornerRadius(2.5),
                    Margin = new Thickness(0, 0.5, 0, 0),
                    Background = rf
                });
            }
            if (!hideNames)
            {
                sp.Children.Add(new Border
                {
                    Width = iconSz * 0.85, Height = 2.8,
                    CornerRadius = new CornerRadius(1.4),
                    Margin = new Thickness(0, 2.8, 0, 0),
                    Opacity = 0.78,
                    Background = textBrush
                });
            }
            return sp;
        }
    }
}
