using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    public sealed partial class AiQuotaWidgetWindow
    {
        private static MediaColor GetBrandColor(string providerKey)
        {
            string pk = AiQuotaAccountConfig.NormalizeProviderKey(providerKey);
            if (pk == AiQuotaMonitorService.KeyGemini) return MediaColor.FromRgb(76, 172, 255);
            if (pk == AiQuotaMonitorService.KeyChatGpt) return MediaColor.FromRgb(42, 214, 158);
            return MediaColor.FromRgb(242, 138, 92);
        }

        private string GetEffectiveAccountDisplayAlias(AiQuotaAccountConfig acc, int sameProviderCount)
        {
            if (acc == null) return "";
            if (!string.IsNullOrWhiteSpace(acc.Label)) return acc.Label.Trim();
            if (sameProviderCount > 1) return acc.IsDefaultProfile ? L.T("aiq_acct_default_lbl") : acc.Id;
            return "";
        }

        /// <summary>
        /// Computes which accounts are actively rendered as cards according to DisplayMode ("all" vs "tabs").
        /// Pure helper used by both layout and visual preview!
        /// </summary>
        private List<AiQuotaAccountConfig> ResolveRenderedAccounts(out Dictionary<string, List<AiQuotaAccountConfig>> tabsByProvider)
        {
            _cfg.EnsureAccountsInitialized();
            tabsByProvider = new Dictionary<string, List<AiQuotaAccountConfig>>(StringComparer.OrdinalIgnoreCase);

            List<AiQuotaAccountConfig> visible = new List<AiQuotaAccountConfig>();
            for (int i = 0; i < _cfg.Accounts.Count; i++)
            {
                AiQuotaAccountConfig a = _cfg.Accounts[i];
                if (a != null && a.Visible) visible.Add(a);
            }
            if (visible.Count == 0 && _cfg.Accounts.Count > 0) visible.Add(_cfg.Accounts[0]);

            for (int i = 0; i < visible.Count; i++)
            {
                string pk = visible[i].ProviderKey;
                List<AiQuotaAccountConfig> grp;
                if (!tabsByProvider.TryGetValue(pk, out grp))
                {
                    grp = new List<AiQuotaAccountConfig>();
                    tabsByProvider[pk] = grp;
                }
                grp.Add(visible[i]);
            }

            if (AiQuotaWidgetSettings.NormalizeDisplayMode(_cfg.DisplayMode) == "tabs")
            {
                List<AiQuotaAccountConfig> singlePerProvider = new List<AiQuotaAccountConfig>();
                string[] order = new string[] { AiQuotaMonitorService.KeyClaude, AiQuotaMonitorService.KeyGemini, AiQuotaMonitorService.KeyChatGpt };
                for (int i = 0; i < order.Length; i++)
                {
                    List<AiQuotaAccountConfig> grp;
                    if (!tabsByProvider.TryGetValue(order[i], out grp) || grp.Count == 0) continue;
                    string selId = _cfg.GetSelectedAccountId(order[i]);
                    AiQuotaAccountConfig chosen = grp[0];
                    for (int j = 0; j < grp.Count; j++)
                    {
                        if (string.Equals(grp[j].Id, selId, StringComparison.OrdinalIgnoreCase)) { chosen = grp[j]; break; }
                    }
                    singlePerProvider.Add(chosen);
                }
                return singlePerProvider;
            }
            return visible;
        }

        private void ApplyScaledDimensions()
        {
            double sc = Math.Max(0.75, Math.Min(1.40, _cfg.ScalePercent / 100.0));
            Width = Math.Round(BaseWidth * sc);
            if (_cfg.CompactMode)
            {
                Height = Math.Round(BaseCompactH * sc);
            }
            else
            {
                double bodyH = 14.0;
                for (int i = 0; i < _cards.Count; i++)
                {
                    bool hasTabs = (_cards[i].TabsRow != null && _cards[i].TabsRow.Visibility == Visibility.Visible);
                    bodyH += hasTabs ? BaseTabCardH : BaseCardH;
                }
                if (bodyH < BaseCardH + 14.0) bodyH = BaseCardH + 14.0;
                bodyH = Math.Min(MaxBodyHeight, bodyH);
                Height = Math.Round((BaseHeaderH + bodyH) * sc);
            }
            if (_rootGrid != null)
            {
                _rootGrid.LayoutTransform = (Math.Abs(sc - 1.0) > 0.01) ? (Transform)new ScaleTransform(sc, sc) : Transform.Identity;
            }
        }

        private void BuildUi()
        {
            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BaseHeaderH) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _headerBar = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 0, 8, 0),
                Cursor = _cfg.Locked ? Cursors.Arrow : Cursors.SizeAll
            };

            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _themeEmblem = new MediaImage
            {
                Width = 17, Height = 17, Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_themeEmblem, BitmapScalingMode.HighQuality);
            leftTitle.Children.Add(_themeEmblem);

            _titleLabel = new TextBlock
            {
                Text = L.T("aiq_title"),
                FontSize = 12.6,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                VerticalAlignment = VerticalAlignment.Center
            };
            leftTitle.Children.Add(_titleLabel);

            _compactSummaryTxt = new TextBlock
            {
                Text = "",
                FontSize = 10.6,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI, Consolas"),
                Margin = new Thickness(8, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            TextStyles.Role(_compactSummaryTxt, 2);
            leftTitle.Children.Add(_compactSummaryTxt);

            Grid.SetColumn(leftTitle, 0);
            hdr.Children.Add(leftTitle);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // '+' Manage & Add Multi-Account / One-Click Login
            _btnAddAcct = CreateIconBtn("M 6,2.0 L 6,10.0 M 2.0,6 L 10.0,6", L.T("aiq_tip_accounts"), delegate { OpenAccountManagerDialog(""); });
            // Grid / Tabs display mode switch
            _btnMode = CreateIconBtn("M 1.8,2.0 L 5.2,2.0 L 5.2,5.2 L 1.8,5.2 Z M 6.8,2.0 L 10.2,2.0 L 10.2,5.2 L 6.8,5.2 Z M 1.8,6.8 L 10.2,6.8 L 10.2,10.0 L 1.8,10.0 Z", L.T("aiq_tip_mode"), delegate
            {
                string next = (AiQuotaWidgetSettings.NormalizeDisplayMode(_cfg.DisplayMode) == "tabs") ? "all" : "tabs";
                SetDisplayMode(next);
            });
            // Refresh all accounts
            _btnRefresh = CreateIconBtn("M 10,3.2 A 4.4,4.4 0 1 0 10.6,7.2 M 10,1.4 L 10,4.2 L 7.2,4.2", L.T("aiq_tip_refresh"), delegate { TriggerPollNow(true); });
            // Compact fold chevron
            _btnFold = CreateIconBtn("M 2.5,4.2 L 6.0,7.8 L 9.5,4.2", L.T("aiq_tip_compact"), delegate { SetCompactMode(!_cfg.CompactMode); });
            btns.Children.Add(_btnAddAcct);
            btns.Children.Add(_btnMode);
            btns.Children.Add(_btnRefresh);
            btns.Children.Add(_btnFold);
            Grid.SetColumn(btns, 1);
            hdr.Children.Add(btns);

            _headerBar.Child = hdr;
            Grid.SetRow(_headerBar, 0);
            _rootGrid.Children.Add(_headerBar);

            _cardsStack = new StackPanel { Margin = new Thickness(10, 6, 10, 8) };
            _cardsScroller = new ScrollViewer
            {
                Content = _cardsStack,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Grid.SetRow(_cardsScroller, 1);
            _rootGrid.Children.Add(_cardsScroller);

            _chrome = new GlassWidgetChrome(_rootGrid, ResolveCornerRadius());
            _chrome.FestivalLayer.Surface = OceanSurface.Quota;
            Content = _chrome.OuterBorder;

            MouseLeftButtonDown += OnWindowMouseLeftButtonDown;
            MouseRightButtonUp += OnWindowRightClick;
        }

        private Button CreateIconBtn(string strokePathData, string tooltip, Action onClick)
        {
            System.Windows.Shapes.Path ico = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(strokePathData),
                Stroke = MediaBrushes.White,
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 11.5,
                Height = 11.5,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false
            };
            Button b = new Button
            {
                Content = ico,
                Width = 23, Height = 22,
                Margin = new Thickness(3, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                BorderThickness = new Thickness(0.8),
                Focusable = false
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            b.Click += delegate(object s, RoutedEventArgs ev) { ev.Handled = true; if (onClick != null) onClick(); };
            _headerBtns.Add(b);
            return b;
        }

        private void RebuildCardsIfNeeded(bool force)
        {
            Dictionary<string, List<AiQuotaAccountConfig>> tabsByProvider;
            List<AiQuotaAccountConfig> rendered = ResolveRenderedAccounts(out tabsByProvider);
            bool isTabsMode = (AiQuotaWidgetSettings.NormalizeDisplayMode(_cfg.DisplayMode) == "tabs");

            System.Text.StringBuilder sig = new System.Text.StringBuilder();
            sig.Append(isTabsMode ? "T|" : "A|");
            for (int i = 0; i < rendered.Count; i++)
            {
                AiQuotaAccountConfig a = rendered[i];
                int grpCnt = tabsByProvider.ContainsKey(a.ProviderKey) ? tabsByProvider[a.ProviderKey].Count : 1;
                sig.Append(a.Id).Append(':').Append(a.Label).Append(':').Append(grpCnt).Append(';');
            }
            string nextSig = sig.ToString();
            if (!force && nextSig == _lastTopologySignature) return;
            _lastTopologySignature = nextSig;

            _cards.Clear();
            _cardsStack.Children.Clear();

            for (int i = 0; i < rendered.Count; i++)
            {
                AiQuotaAccountConfig acc = rendered[i];
                List<AiQuotaAccountConfig> grp = tabsByProvider.ContainsKey(acc.ProviderKey) ? tabsByProvider[acc.ProviderKey] : null;
                int grpCount = (grp != null) ? grp.Count : 1;
                AccountCardUi cardUi = BuildAccountCard(acc, isTabsMode && grpCount > 1 ? grp : null, grpCount);
                _cards.Add(cardUi);
                _cardsStack.Children.Add(cardUi.Card);
            }
        }

        private AccountCardUi BuildAccountCard(AiQuotaAccountConfig acc, List<AiQuotaAccountConfig> tabGroup, int sameProviderCount)
        {
            MediaColor brand = GetBrandColor(acc.ProviderKey);
            AccountCardUi ui = new AccountCardUi
            {
                AccountId = acc.Id,
                ProviderKey = acc.ProviderKey,
                BrandColor = brand
            };

            Border card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(0.9),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand
            };
            string capturedId = acc.Id;
            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (IsInsideButton(ev.OriginalSource as DependencyObject)) return;
                if (ev.ClickCount == 2)
                {
                    ev.Handled = true;
                    OpenAccountManagerDialog(capturedId);
                }
            };

            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // top header
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // optional tab pills
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 5h bar
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 7d bar

            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 4.5) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border dot = new Border
            {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(brand),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            Grid.SetColumn(dot, 0);
            top.Children.Add(dot);

            StackPanel nameAndAlias = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ui.NameLbl = new TextBlock
            {
                Text = AiQuotaMonitorService.GetDefaultDisplayName(acc.ProviderKey),
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                VerticalAlignment = VerticalAlignment.Center
            };
            nameAndAlias.Children.Add(ui.NameLbl);

            string alias = GetEffectiveAccountDisplayAlias(acc, sameProviderCount);
            ui.AliasPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 0.5, 5, 0.5),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = string.IsNullOrEmpty(alias) ? Visibility.Collapsed : Visibility.Visible
            };
            ui.AliasLbl = new TextBlock
            {
                Text = alias,
                FontSize = 9.5,
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily(),
                MaxWidth = 105,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            ui.AliasPill.Child = ui.AliasLbl;
            nameAndAlias.Children.Add(ui.AliasPill);

            Grid.SetColumn(nameAndAlias, 1);
            top.Children.Add(nameAndAlias);

            ui.StatusPill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                VerticalAlignment = VerticalAlignment.Center
            };
            ui.StatusLbl = new TextBlock
            {
                Text = "",
                FontSize = 9.5,
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily()
            };
            ui.StatusPill.Child = ui.StatusLbl;
            Grid.SetColumn(ui.StatusPill, 2);
            top.Children.Add(ui.StatusPill);

            Grid.SetRow(top, 0);
            g.Children.Add(top);

            // Optional interactive multi-account pill switcher row (when DisplayMode == "tabs" and provider has 2+ accounts)
            ui.TabsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 5), Visibility = (tabGroup != null && tabGroup.Count > 1) ? Visibility.Visible : Visibility.Collapsed };
            if (tabGroup != null && tabGroup.Count > 1)
            {
                for (int t = 0; t < tabGroup.Count; t++)
                {
                    AiQuotaAccountConfig tabAcc = tabGroup[t];
                    bool selected = string.Equals(tabAcc.Id, acc.Id, StringComparison.OrdinalIgnoreCase);
                    string tabText = !string.IsNullOrWhiteSpace(tabAcc.Label) ? tabAcc.Label.Trim() : (tabAcc.IsDefaultProfile ? L.T("aiq_acct_default_lbl") : ("#" + (t + 1)));
                    Button tabBtn = CreateAccountTabPill(tabText, brand, selected, tabAcc.ProviderKey, tabAcc.Id);
                    ui.TabsRow.Children.Add(tabBtn);
                }
            }
            Grid.SetRow(ui.TabsRow, 1);
            g.Children.Add(ui.TabsRow);

            Grid r5 = BuildMeterRow(L.T("aiq_win_5h"), brand, out ui.FiveLbl, out ui.FivePctLbl, out ui.FiveResetLbl, out ui.FiveTrack, out ui.FiveFill);
            r5.Margin = new Thickness(0, 0, 0, 4);
            Grid.SetRow(r5, 2);
            g.Children.Add(r5);

            Grid r7 = BuildMeterRow(L.T("aiq_win_7d"), brand, out ui.SevenLbl, out ui.SevenPctLbl, out ui.SevenResetLbl, out ui.SevenTrack, out ui.SevenFill);
            Grid.SetRow(r7, 3);
            g.Children.Add(r7);

            card.Child = g;
            ui.Card = card;
            return ui;
        }

        private Button CreateAccountTabPill(string text, MediaColor brand, bool selected, string providerKey, string accountId)
        {
            Button b = new Button
            {
                Content = text,
                Height = 19,
                Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(0, 0, 4, 2),
                FontSize = 9.5,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                FontFamily = L.GetUiFontFamily(),
                Cursor = Cursors.Hand,
                Focusable = false,
                Foreground = selected ? MediaBrushes.White : new SolidColorBrush(MediaColor.FromArgb(205, 214, 224, 240)),
                Background = selected
                    ? new SolidColorBrush(MediaColor.FromArgb(145, brand.R, brand.G, brand.B))
                    : new SolidColorBrush(MediaColor.FromArgb(34, 255, 255, 255)),
                BorderBrush = selected
                    ? new SolidColorBrush(MediaColor.FromArgb(220, brand.R, brand.G, brand.B))
                    : new SolidColorBrush(MediaColor.FromArgb(62, 255, 255, 255)),
                BorderThickness = new Thickness(0.8)
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            string pk = providerKey;
            string aid = accountId;
            b.Click += delegate(object s, RoutedEventArgs ev)
            {
                ev.Handled = true;
                _cfg.SetSelectedAccountId(pk, aid);
                RebuildAndRelayout(true);
                SaveAndNotify();
            };
            return b;
        }

        private Grid BuildMeterRow(
            string tagText,
            MediaColor brand,
            out TextBlock tagLbl,
            out TextBlock pctLbl,
            out TextBlock resetLbl,
            out Border track,
            out Border fill)
        {
            Grid row = new Grid();
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid info = new Grid { Margin = new Thickness(0, 0, 0, 2.5) };
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            tagLbl = new TextBlock
            {
                Text = tagText,
                FontSize = 10.0,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                Width = 48,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(tagLbl, 0);
            info.Children.Add(tagLbl);

            pctLbl = new TextBlock
            {
                Text = "--%",
                FontSize = 10.6,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Segoe UI, Consolas"),
                Width = 44,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pctLbl, 1);
            TextStyles.Role(pctLbl, 2);
            info.Children.Add(pctLbl);

            resetLbl = new TextBlock
            {
                Text = "",
                FontSize = 9.8,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(resetLbl, 2);
            TextStyles.Role(resetLbl, 2);
            info.Children.Add(resetLbl);

            Grid.SetRow(info, 0);
            row.Children.Add(info);

            track = new Border
            {
                Height = 5.0,
                CornerRadius = new CornerRadius(2.5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ClipToBounds = true
            };
            fill = new Border
            {
                Height = 5.0,
                Width = 0.0,
                CornerRadius = new CornerRadius(2.5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(brand)
            };
            Border activeFill = fill;
            track.SizeChanged += delegate(object sender, SizeChangedEventArgs args)
            {
                if (activeFill.Tag is double) activeFill.Width = args.NewSize.Width * (double)activeFill.Tag;
            };
            track.Child = fill;
            Grid.SetRow(track, 1);
            row.Children.Add(track);
            return row;
        }
    }
}
