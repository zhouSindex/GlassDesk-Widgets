using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    #region Theme Pack Detail & Light/Dark Preview Dialog (PRD §05)

    public class ThemePackDetailDialog : Window
    {
        private static readonly MediaFontFamily UiFont = new MediaFontFamily("Microsoft YaHei UI");
        private static readonly MediaBrush BgWin = FreezeBrush(255, 247, 247, 252);
        private static readonly MediaBrush BgCard = FreezeBrush(255, 255, 255, 255);
        private static readonly MediaBrush BorderSoft = FreezeBrush(255, 224, 222, 238);
        private static readonly MediaBrush Accent = FreezeBrush(255, 118, 80, 216);
        private static readonly MediaBrush AccentSoft = FreezeBrush(255, 240, 234, 255);
        private static readonly MediaBrush TextMain = FreezeBrush(255, 34, 26, 58);
        private static readonly MediaBrush TextSub = FreezeBrush(255, 102, 96, 128);
        private static readonly MediaBrush OkBg = FreezeBrush(255, 236, 250, 242);
        private static readonly MediaBrush OkFg = FreezeBrush(255, 26, 128, 74);
        private static readonly MediaBrush ErrBg = FreezeBrush(255, 254, 240, 242);
        private static readonly MediaBrush ErrFg = FreezeBrush(255, 188, 42, 62);

        private readonly GlassDeskHost _host;
        private readonly ThemePackManifest _pack;
        private readonly Action<ThemePackManifest> _onPreviewInSettings;
        private readonly Action<ThemePackManifest> _onApplyPack;
        private readonly Action _onStoreChanged;

        private bool _darkWall = true;
        private bool _useMyLayout = false;
        private bool _isDownloading = false;
        private volatile bool _cancelFlag = false;

        private Border _previewStage;
        private ProgressBar _progBar;
        private TextBlock _statusText;
        private Button _downloadBtn;
        private Button _applyBtn;
        private Button _deleteBtn;
        private Button _previewBtn;
        private Button _lightWallBtn;
        private Button _darkWallBtn;

        public ThemePackDetailDialog(
            GlassDeskHost host,
            ThemePackManifest pack,
            Action<ThemePackManifest> onPreviewInSettings,
            Action<ThemePackManifest> onApplyPack,
            Action onStoreChanged)
        {
            _host = host;
            _pack = pack;
            _onPreviewInSettings = onPreviewInSettings;
            _onApplyPack = onApplyPack;
            _onStoreChanged = onStoreChanged;

            Title = pack != null ? pack.GetLocalizedName() : L.T("set_grp_theme_store");
            Width = 580;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = BgWin;

            BuildUI();
            RefreshPreviewStage();
            RefreshActionButtons();

            Closing += delegate
            {
                _cancelFlag = true;
                // Release preview visuals cleanly upon closing dialog
                if (_previewStage != null) _previewStage.Child = null;
            };
        }

        private static MediaBrush FreezeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private void BuildUI()
        {
            StackPanel root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };

            // Header row: Name + Version + Compatibility badge
            Grid head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleSp = new StackPanel();
            titleSp.Children.Add(new TextBlock
            {
                Text = _pack.GetLocalizedName(),
                FontSize = 16.5, FontWeight = FontWeights.Bold, FontFamily = UiFont, Foreground = TextMain
            });
            titleSp.Children.Add(new TextBlock
            {
                Text = _pack.GetLocalizedDesc(),
                FontSize = 11.8, FontFamily = UiFont, Foreground = TextSub,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 12, 0)
            });
            Grid.SetColumn(titleSp, 0);
            head.Children.Add(titleSp);

            bool compat = ThemePackSecurityValidator.IsVersionCompatible(_pack.MinAppVersion, AppInfo.Version);
            Border compatBadge = new Border
            {
                Background = compat ? OkBg : ErrBg,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Top
            };
            compatBadge.Child = new TextBlock
            {
                Text = compat
                    ? L.F("store_compat_ok", _pack.MinAppVersion ?? "1.7.0")
                    : L.F("store_compat_fail", _pack.MinAppVersion ?? "?"),
                FontSize = 10.8, FontWeight = FontWeights.SemiBold, FontFamily = UiFont,
                Foreground = compat ? OkFg : ErrFg
            };
            Grid.SetColumn(compatBadge, 1);
            head.Children.Add(compatBadge);
            root.Children.Add(head);

            // Preview card with Light / Dark wallpaper toggle + "Use My Layout" checkbox
            Border prevCard = new Border
            {
                Background = BgCard, BorderBrush = BorderSoft, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11), Padding = new Thickness(13, 11, 13, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel prevSp = new StackPanel();

            Grid prevBar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            prevBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            prevBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            CheckBox myLayCb = new CheckBox
            {
                IsChecked = _useMyLayout,
                Content = new TextBlock { Text = L.T("set_theme_my_layout_chk"), FontSize = 11.4, FontFamily = UiFont, Foreground = TextMain },
                VerticalAlignment = VerticalAlignment.Center
            };
            myLayCb.Checked += delegate { _useMyLayout = true; RefreshPreviewStage(); };
            myLayCb.Unchecked += delegate { _useMyLayout = false; RefreshPreviewStage(); };
            Grid.SetColumn(myLayCb, 0);
            prevBar.Children.Add(myLayCb);

            StackPanel wallBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _lightWallBtn = CreateBtn(L.T("set_wall_light"), false);
            _lightWallBtn.Padding = new Thickness(9, 3.5, 9, 3.5);
            _lightWallBtn.Margin = new Thickness(0, 0, 6, 0);
            _lightWallBtn.Click += delegate { _darkWall = false; RefreshPreviewStage(); };
            _darkWallBtn = CreateBtn(L.T("set_wall_dark"), true);
            _darkWallBtn.Padding = new Thickness(9, 3.5, 9, 3.5);
            _darkWallBtn.Click += delegate { _darkWall = true; RefreshPreviewStage(); };
            wallBtns.Children.Add(_lightWallBtn);
            wallBtns.Children.Add(_darkWallBtn);
            Grid.SetColumn(wallBtns, 1);
            prevBar.Children.Add(wallBtns);
            prevSp.Children.Add(prevBar);

            _previewStage = new Border
            {
                Height = 96,
                CornerRadius = new CornerRadius(10),
                BorderBrush = BorderSoft,
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            prevSp.Children.Add(_previewStage);

            prevSp.Children.Add(new TextBlock
            {
                Text = L.T("store_local_preview_note"),
                FontSize = 10.4, FontFamily = UiFont, Foreground = TextSub, Margin = new Thickness(0, 6, 0, 0)
            });
            prevCard.Child = prevSp;
            root.Children.Add(prevCard);

            // Metadata & Scope Card
            Border metaCard = new Border
            {
                Background = BgCard, BorderBrush = BorderSoft, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11), Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel metaSp = new StackPanel();
            string loadKey = string.IsNullOrEmpty(_pack.AnimationLoad) ? "low" : _pack.AnimationLoad.ToLowerInvariant();
            string loadLblKey = (loadKey == "high") ? "set_theme_load_high" : ((loadKey == "medium" || loadKey == "med") ? "set_theme_load_med" : "set_theme_load_low");
            metaSp.Children.Add(new TextBlock
            {
                Text = L.F("store_detail_meta_line",
                    _pack.Version ?? "1.0.0",
                    SetupInstallerEngine.FormatBytes(Math.Max(1024, _pack.SizeBytes)),
                    L.T(loadLblKey),
                    _pack.Author ?? "GlassDesk Official"),
                FontSize = 11.4, FontFamily = UiFont, Foreground = TextMain
            });

            // Explicit scope chips (what the theme modifies: color / material / border / decor / animation / audio)
            WrapPanel scopeWrap = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            scopeWrap.Children.Add(new TextBlock
            {
                Text = L.T("store_detail_changes_lbl"),
                FontSize = 11.0, FontFamily = UiFont, Foreground = TextSub,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 3)
            });
            List<string> changes = (_pack.Changes != null && _pack.Changes.Count > 0) ? _pack.Changes : new List<string> { "color", "material" };
            for (int i = 0; i < changes.Count; i++)
            {
                Border chip = new Border
                {
                    Background = AccentSoft, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 5, 3)
                };
                chip.Child = new TextBlock
                {
                    Text = L.T("store_scope_" + changes[i].ToLowerInvariant()),
                    FontSize = 10.6, FontFamily = UiFont, Foreground = Accent
                };
                scopeWrap.Children.Add(chip);
            }
            metaSp.Children.Add(scopeWrap);
            metaCard.Child = metaSp;
            root.Children.Add(metaCard);

            // Progress & status feedback
            _progBar = new ProgressBar
            {
                Height = 6, Minimum = 0, Maximum = 100, Value = 0,
                Foreground = Accent, Background = BorderSoft,
                Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6)
            };
            root.Children.Add(_progBar);

            _statusText = new TextBlock
            {
                FontSize = 11.2, FontFamily = UiFont, Foreground = TextSub,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(_statusText);

            // Action Buttons Row (Download & Apply strictly separated!)
            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _deleteBtn = CreateBtn(L.T("store_btn_delete"), false);
            _deleteBtn.Foreground = ErrFg;
            _deleteBtn.Click += delegate
            {
                string msg;
                if (ThemeStoreManager.ConfirmAndDeletePackInteractive(this, _host, _pack, out msg))
                {
                    ShowStatus(msg, false);
                    RefreshActionButtons();
                    if (_onStoreChanged != null) _onStoreChanged();
                }
                else if (!string.IsNullOrEmpty(msg))
                {
                    ShowStatus(msg, true);
                }
            };
            Grid.SetColumn(_deleteBtn, 0);
            footer.Children.Add(_deleteBtn);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _previewBtn = CreateBtn(L.T("store_btn_preview_layout"), false);
            _previewBtn.Margin = new Thickness(0, 0, 8, 0);
            _previewBtn.Click += delegate
            {
                if (_onPreviewInSettings != null) _onPreviewInSettings(_pack);
                Close();
            };
            rightBtns.Children.Add(_previewBtn);

            _downloadBtn = CreateBtn(L.T("store_btn_download"), false);
            _downloadBtn.Margin = new Thickness(0, 0, 8, 0);
            _downloadBtn.Click += delegate
            {
                if (_isDownloading)
                {
                    _cancelFlag = true;
                    ShowStatus(L.T("store_status_cancelling"), false);
                    return;
                }
                StartDownload();
            };
            rightBtns.Children.Add(_downloadBtn);

            _applyBtn = CreateBtn(L.T("store_btn_apply"), true);
            _applyBtn.Click += delegate
            {
                if (_onApplyPack != null) _onApplyPack(_pack);
                Close();
            };
            rightBtns.Children.Add(_applyBtn);

            Grid.SetColumn(rightBtns, 2);
            footer.Children.Add(rightBtns);
            root.Children.Add(footer);

            Content = root;
        }

        private void RefreshPreviewStage()
        {
            if (_previewStage == null) return;
            _lightWallBtn.Background = !_darkWall ? Accent : BgCard;
            _lightWallBtn.Foreground = !_darkWall ? MediaBrushes.White : TextMain;
            _darkWallBtn.Background = _darkWall ? Accent : BgCard;
            _darkWallBtn.Foreground = _darkWall ? MediaBrushes.White : TextMain;

            _previewStage.Background = _darkWall
                ? new LinearGradientBrush(MediaColor.FromRgb(20, 26, 48), MediaColor.FromRgb(50, 34, 78), 22)
                : new LinearGradientBrush(MediaColor.FromRgb(214, 232, 250), MediaColor.FromRgb(242, 224, 244), 22);

            ThemeSettings t = ThemeStoreManager.BuildThemeSettingsFromPack(_pack, ThemeSettings.CreateDefault());
            FestivalSettings f = ThemeStoreManager.BuildFestivalSettingsFromPack(_pack, FestivalSettings.CreateDefault());
            ResolvedGlassStyle style = ThemeEngine.Resolve(t, true, f);

            bool isStarry = StarryThemeRenderer.IsStarryKey(f.Enabled ? f.Mode : "");
            bool starryDay = isStarry && StarryThemeRenderer.ResolveIsDay(f, DateTime.Now);
            int op = ThemeEngine.GetEffectiveOpacityPercent(t);

            Grid stage = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Border dock = new Border
            {
                Width = 368,
                Height = 52,
                CornerRadius = new CornerRadius(starryDay ? 0 : 14),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (starryDay)
            {
                dock.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, 368, 52, 9.0);
            }
            if (ThemeEngine.IsLiquidMaterial(t))
            {
                dock.BorderThickness = new Thickness(0);
                dock.Background = ThemeEngine.BuildLiquidGlassBrush(368, 52, 14, style.R, style.G, style.B, op, t.BorderMode, t.FeatherBlend, t.BorderCustomHex, false);
            }
            else if (string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase))
            {
                dock.BorderThickness = new Thickness(0);
                dock.Background = ThemeEngine.BuildFeatheredGlassBrush(368, 52, 14, style.R, style.G, style.B, op, t.FeatherBlend, false);
            }
            else
            {
                dock.BorderThickness = style.OuterBorderThickness;
                dock.BorderBrush = style.OuterBorderBrush;
                dock.Background = style.OuterBackground;
            }

            StackPanel iconsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            bool usedReal = false;
            if (_useMyLayout && _host != null && _host.DockWin != null && _host.DockWin.DockCfg != null && _host.DockWin.DockCfg.Items != null)
            {
                List<DockItemConfig> items = _host.DockWin.DockCfg.Items;
                int count = Math.Min(6, items.Count);
                for (int i = 0; i < count; i++)
                {
                    BitmapSource bmp = _host.DockWin.GetCachedIconPublic(items[i]);
                    if (bmp == null) continue;
                    usedReal = true;
                    System.Windows.Controls.Image im = new System.Windows.Controls.Image
                    {
                        Width = 24, Height = 24, Source = bmp, Stretch = Stretch.Uniform,
                        Margin = new Thickness(6, 0, 6, 0)
                    };
                    RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                    iconsRow.Children.Add(im);
                }
            }
            if (!usedReal)
            {
                MediaColor[] cols = new MediaColor[]
                {
                    MediaColor.FromRgb(78, 158, 255), MediaColor.FromRgb(255, 118, 146),
                    MediaColor.FromRgb(82, 212, 154), MediaColor.FromRgb(255, 190, 76),
                    MediaColor.FromRgb(166, 124, 255), MediaColor.FromRgb(72, 212, 226)
                };
                for (int i = 0; i < cols.Length; i++)
                {
                    iconsRow.Children.Add(new Border
                    {
                        Width = 24, Height = 24, CornerRadius = new CornerRadius(7),
                        Background = FreezeBrush(245, cols[i].R, cols[i].G, cols[i].B),
                        Margin = new Thickness(7, 0, 7, 0)
                    });
                }
            }
            dock.Child = iconsRow;
            stage.Children.Add(dock);

            if (ThemeEngine.IsLaceBorder(t) || isStarry)
            {
                System.Windows.Controls.Image ov = new System.Windows.Controls.Image
                {
                    Width = 368, Height = 52, IsHitTestVisible = false, Stretch = Stretch.Fill
                };
                if (isStarry)
                {
                    ov.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(368, 52, 14, starryDay, false);
                }
                else
                {
                    MediaColor lc = ThemeEngine.ResolveLaceColor(t, style, true, f);
                    ov.Source = ThemeEngine.BuildLaceBorderDrawing(368, 52, 14, t.BorderLaceStyle, lc, style.IsDarkBackground, op);
                }
                stage.Children.Add(ov);
            }

            _previewStage.Child = stage;
        }

        private void RefreshActionButtons()
        {
            bool downloaded = ThemeStoreManager.IsPackDownloaded(_pack.Id);
            bool compat = ThemePackSecurityValidator.IsVersionCompatible(_pack.MinAppVersion, AppInfo.Version);

            _deleteBtn.Visibility = (downloaded && !_isDownloading) ? Visibility.Visible : Visibility.Collapsed;
            _previewBtn.IsEnabled = compat && !_isDownloading;
            _previewBtn.Opacity = _previewBtn.IsEnabled ? 1.0 : 0.48;

            if (_isDownloading)
            {
                _downloadBtn.Content = L.T("store_btn_cancel_dl");
                _downloadBtn.IsEnabled = true;
                _applyBtn.IsEnabled = false;
                _applyBtn.Opacity = 0.45;
                return;
            }

            if (downloaded)
            {
                _downloadBtn.Visibility = Visibility.Collapsed;
                _applyBtn.IsEnabled = compat;
                _applyBtn.Opacity = compat ? 1.0 : 0.45;
            }
            else
            {
                _downloadBtn.Visibility = Visibility.Visible;
                _downloadBtn.Content = L.T("store_btn_download");
                _downloadBtn.IsEnabled = compat;
                _downloadBtn.Opacity = compat ? 1.0 : 0.45;
                // Strictly separate Download vs Apply!
                _applyBtn.IsEnabled = false;
                _applyBtn.Opacity = 0.45;
            }
        }

        private void StartDownload()
        {
            _isDownloading = true;
            _cancelFlag = false;
            _progBar.Visibility = Visibility.Visible;
            _progBar.Value = 10;
            ShowStatus(L.T("store_status_downloading"), false);
            RefreshActionButtons();

            bool useMirror = (_host == null || _host.Config == null || _host.Config.Update == null) ? true : _host.Config.Update.UseMirrorFallback;
            ThemeStoreManager.DownloadPackAsync(
                _pack,
                useMirror,
                delegate { return _cancelFlag; },
                delegate(int pct)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { _progBar.Value = pct; }));
                },
                delegate(bool ok, string err)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isDownloading = false;
                        _progBar.Visibility = Visibility.Collapsed;
                        if (ok)
                        {
                            ShowStatus(L.T("store_status_dl_done"), false);
                            if (_onStoreChanged != null) _onStoreChanged();
                        }
                        else
                        {
                            ShowStatus(L.F("store_status_dl_fail", err), true);
                        }
                        RefreshActionButtons();
                    }));
                });
        }

        private void ShowStatus(string msg, bool isError)
        {
            _statusText.Text = msg ?? "";
            _statusText.Foreground = isError ? ErrFg : OkFg;
            _statusText.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
        }

        private static Button CreateBtn(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                FontSize = 11.8,
                FontFamily = UiFont,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(13, 6.5, 13, 6.5),
                Background = primary ? Accent : BgCard,
                Foreground = primary ? MediaBrushes.White : TextMain,
                BorderBrush = primary ? Accent : BorderSoft,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
        }
    }

    #endregion
}
