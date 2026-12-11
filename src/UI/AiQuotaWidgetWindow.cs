using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Flagship Multi-Account GlassDesk AI Quota Remaining Widget for Claude, Gemini, and ChatGPT (Codex).
    /// Features:
    /// - Multi-account isolated profiles (`CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `GEMINI_CLI_HOME`) with in-widget One-Click Official Login
    /// - 2 display modes: Tiled All Accounts (`all`) OR Per-Provider Interactive Pill Switcher (`tabs`)
    /// - 100% honest remaining-quota energy bars (5h &amp; 7d + live exact recovery countdowns, zero guessed numbers)
    /// - Full Conveyor/FileBox theme, border, lace, Liquid Glass glint, festival particle, and mini-charm inheritance via GlassWidgetChrome.
    /// </summary>
    public sealed class AiQuotaWidgetWindow : Window
    {
        private const double BaseWidth = 356.0;
        private const double BaseHeaderH = 38.0;
        private const double BaseCardH = 94.0;
        private const double BaseTabCardH = 120.0;
        private const double BaseCompactH = 40.0;
        private const double MaxBodyHeight = 520.0;

        private sealed class AccountCardUi
        {
            public string AccountId;
            public string ProviderKey;
            public MediaColor BrandColor;
            public Border Card;
            public TextBlock NameLbl;
            public Border AliasPill;
            public TextBlock AliasLbl;
            public Border StatusPill;
            public TextBlock StatusLbl;
            public WrapPanel TabsRow;
            public TextBlock FiveLbl;
            public TextBlock FivePctLbl;
            public TextBlock FiveResetLbl;
            public Border FiveTrack;
            public Border FiveFill;
            public TextBlock SevenLbl;
            public TextBlock SevenPctLbl;
            public TextBlock SevenResetLbl;
            public Border SevenTrack;
            public Border SevenFill;
        }

        private readonly GlassDeskHost _host;
        private readonly AiQuotaWidgetSettings _cfg;
        private readonly AiQuotaMonitorService _service = new AiQuotaMonitorService();
        private readonly List<AccountCardUi> _cards = new List<AccountCardUi>();
        private readonly List<Button> _headerBtns = new List<Button>();

        private GlassWidgetChrome _chrome;
        private Grid _rootGrid;
        private Border _headerBar;
        private MediaImage _themeEmblem;
        private TextBlock _titleLabel;
        private TextBlock _compactSummaryTxt;
        private ScrollViewer _cardsScroller;
        private StackPanel _cardsStack;
        private Button _btnAddAcct;
        private Button _btnMode;
        private Button _btnRefresh;
        private Button _btnFold;

        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private DispatcherTimer _secondTimer;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _zOrderTimer;
        private bool _allowClose = false;
        private bool _isDragging = false;
        private bool _isFullscreenSuppressed = false;
        private bool _renderingHooked = false;
        private double _lastFrameSec = 0.0;
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private List<AiProviderSnapshot> _previewOverrideSnapshots = null;
        private bool _lastIsDark = true;
        private ThemeSettings _previewThemeDraft = null;
        private string _lastTopologySignature = "";

        public IntPtr WindowHandlePublic { get { return _hwnd; } }

        public AiQuotaWidgetWindow(GlassDeskHost host)
        {
            _host = host;
            _cfg = (_host != null && _host.Config != null && _host.Config.AiQuotaWidget != null)
                ? _host.Config.AiQuotaWidget
                : AiQuotaWidgetSettings.CreateDefault();
            _cfg.EnsureAccountsInitialized();

            Title = "GlassDesk AI Quota Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = false;

            BuildUi();
            RebuildCardsIfNeeded(true);
            ApplyScaledDimensions();
            PositionFromConfig(false);

            SourceInitialized += OnSourceInitialized;
            Loaded += delegate
            {
                ApplyTheme(false);
                ApplyLanguage();
                RefreshUiFromSnapshots(DateTime.UtcNow);
                SyncTimersAndLoop();
                if (_cfg.Enabled && _cfg.AutoSyncLocalCli) TriggerPollNow();
            };
            IsVisibleChanged += delegate
            {
                if (_chrome != null) _chrome.OnVisibilityChanged(IsVisible);
                SyncTimersAndLoop();
                if (IsVisible) ApplyTheme(false);
            };
            LocationChanged += delegate
            {
                if (_chrome != null && !_isDragging) _chrome.SyncPositionOnly(this);
            };
            MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_chrome != null) _chrome.OnMouseMove(ev.GetPosition(this));
                SyncRenderLoopOnly();
            };
            MouseLeave += delegate
            {
                if (_chrome != null) _chrome.OnMouseLeave();
                SyncRenderLoopOnly();
            };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs ev)
            {
                if (!_allowClose)
                {
                    ev.Cancel = true;
                    if (_host != null) _host.SetAiQuotaWidgetEnabled(false);
                }
            };
        }

        private ThemeSettings ActiveTheme
        {
            get
            {
                if (_previewThemeDraft != null) return _previewThemeDraft;
                return (_host != null && _host.Config != null && _host.Config.GlobalTheme != null)
                    ? _host.Config.GlobalTheme
                    : ThemeSettings.CreateDefault();
            }
        }

        public void SetLivePreviewDraft(ThemeSettings draftTheme, bool fastDraft)
        {
            _previewThemeDraft = (draftTheme != null) ? draftTheme.Clone() : null;
            ApplyTheme(fastDraft);
        }

        public void ClearLivePreviewDraft()
        {
            _previewThemeDraft = null;
            ApplyTheme(false);
        }

        private double ResolveCornerRadius()
        {
            if (_cfg.CornerRadius >= 0.0) return _cfg.CornerRadius;
            if (_host != null && _host.Config != null && _host.Config.Dock != null)
            {
                return Math.Max(0.0, Math.Min(22.0, _host.Config.Dock.CornerRadius));
            }
            return 14.0;
        }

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
            _btnRefresh = CreateIconBtn("M 10,3.2 A 4.4,4.4 0 1 0 10.6,7.2 M 10,1.4 L 10,4.2 L 7.2,4.2", L.T("aiq_tip_refresh"), delegate { TriggerPollNow(); });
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
            track.Child = fill;
            Grid.SetRow(track, 1);
            row.Children.Add(track);
            return row;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            if (_hwndSource != null)
            {
                _hwnd = _hwndSource.Handle;
                _hwndSource.AddHook(WndProc);
                int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
                exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
                exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
                ApplyZOrder();
            }
            if (_zOrderTimer == null)
            {
                _zOrderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };
                _zOrderTimer.Tick += delegate { if (IsVisible && !_isDragging && _cfg.PinToDesktop) ApplyZOrder(); };
                _zOrderTimer.Start();
            }
            ApplyTheme(false);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _cfg.PinToDesktop)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0)
                {
                    IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                    IntPtr insertAfter = (defHost != IntPtr.Zero)
                        ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                        : NativeMethods.HWND_NOTOPMOST;
                    if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) pos.flags |= NativeMethods.SWP_NOZORDER;
                    else pos.hwndInsertAfter = insertAfter;
                    Marshal.StructureToPtr(pos, lParam, true);
                }
            }
            else if (msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE) handled = true;
            }
            return IntPtr.Zero;
        }

        public void ApplyPinMode()
        {
            ApplyZOrder();
            if (_chrome != null) _chrome.SyncFrameDecor(this, _hwnd, ActiveTheme, _cfg.PinToDesktop, _isDragging);
        }

        private void ApplyZOrder()
        {
            if (_hwnd == IntPtr.Zero) return;
            if (_cfg.PinToDesktop)
            {
                Topmost = false;
                IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                IntPtr insertAfter = (defHost != IntPtr.Zero)
                    ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                    : NativeMethods.HWND_NOTOPMOST;
                if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) insertAfter = NativeMethods.HWND_NOTOPMOST;
                NativeMethods.SetWindowPos(_hwnd, insertAfter, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
            else
            {
                Topmost = true;
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private static bool IsInsideButton(DependencyObject src)
        {
            DependencyObject cur = src;
            while (cur != null)
            {
                if (cur is Button) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _cfg.Locked) return;
            if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
            _isDragging = true;
            try
            {
                if (_chrome != null) _chrome.HideDecor();
                if (_hwnd != IntPtr.Zero) NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                DragMove();
                Rect wa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this);
                bool shiftBypass = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double sL, sT;
                DisplayPositionHelper.SnapToWorkAreaEdges(Left, Top, Width, Height, wa, shiftBypass, DisplayPositionHelper.IsTaskbarAutoHideEnabled(), out sL, out sT);
                Left = sL; Top = sT;
                _cfg.Left = Left; _cfg.Top = Top;
                double rx, ry;
                DisplayPositionHelper.ComputeRelativePosition(Left, Top, Width, Height, wa, out rx, out ry);
                _cfg.MonitorDeviceName = DisplayPositionHelper.GetMonitorDeviceNameForRect(Left, Top, Width, Height, this);
                _cfg.RelWorkX = rx; _cfg.RelWorkY = ry;
                if (_host != null) AppDataStore.SaveDeferred(_host.Config, 150);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
            finally
            {
                _isDragging = false;
                ApplyTheme(false);
            }
        }

        private void OnWindowRightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            _cfg.EnsureAccountsInitialized();
            ContextMenu cm = new ContextMenu();

            MenuItem miAccts = new MenuItem { Header = L.T("aiq_menu_accounts"), FontWeight = FontWeights.SemiBold };
            miAccts.Click += delegate { OpenAccountManagerDialog(""); };
            cm.Items.Add(miAccts);

            MenuItem miRefresh = new MenuItem { Header = L.T("aiq_menu_refresh") };
            miRefresh.Click += delegate { TriggerPollNow(); };
            cm.Items.Add(miRefresh);

            MenuItem modeSub = new MenuItem { Header = L.T("aiq_menu_display_mode") };
            bool isTabs = (AiQuotaWidgetSettings.NormalizeDisplayMode(_cfg.DisplayMode) == "tabs");
            MenuItem mAll = new MenuItem { Header = L.T("aiq_mode_all"), IsChecked = !isTabs };
            mAll.Click += delegate { SetDisplayMode("all"); };
            MenuItem mTabs = new MenuItem { Header = L.T("aiq_mode_tabs"), IsChecked = isTabs };
            mTabs.Click += delegate { SetDisplayMode("tabs"); };
            modeSub.Items.Add(mAll);
            modeSub.Items.Add(mTabs);
            cm.Items.Add(modeSub);

            MenuItem miCompact = new MenuItem { Header = L.T("aiq_menu_compact"), IsChecked = _cfg.CompactMode };
            miCompact.Click += delegate { SetCompactMode(!_cfg.CompactMode); };
            cm.Items.Add(miCompact);

            cm.Items.Add(new Separator());

            // Show/Hide individual configured accounts
            MenuItem provSub = new MenuItem { Header = L.T("aiq_menu_providers") };
            for (int i = 0; i < _cfg.Accounts.Count; i++)
            {
                AiQuotaAccountConfig acc = _cfg.Accounts[i];
                if (acc == null) continue;
                string lbl = AiQuotaMonitorService.GetDefaultDisplayName(acc.ProviderKey);
                if (!string.IsNullOrWhiteSpace(acc.Label)) lbl += " · " + acc.Label.Trim();
                MenuItem ai = new MenuItem { Header = lbl, IsChecked = acc.Visible };
                ai.Click += delegate
                {
                    acc.Visible = !acc.Visible;
                    RebuildAndRelayout(true);
                    SaveAndNotify();
                };
                provSub.Items.Add(ai);
            }
            cm.Items.Add(provSub);

            // Corner radius (inherited from Conveyor)
            MenuItem crSub = new MenuItem { Header = L.T("menu_tray_corner") };
            MenuItem crFollow = new MenuItem { Header = L.T("aiq_corner_follow"), IsChecked = (_cfg.CornerRadius < 0.0) };
            crFollow.Click += delegate { SetCornerRadius(-1.0); };
            crSub.Items.Add(crFollow);
            double[] radii = new double[] { 0, 6, 14, 22 };
            for (int i = 0; i < radii.Length; i++)
            {
                double rv = radii[i];
                MenuItem ri = new MenuItem { Header = ((int)rv) + " px", IsChecked = (Math.Abs(_cfg.CornerRadius - rv) < 0.5) };
                ri.Click += delegate { SetCornerRadius(rv); };
                crSub.Items.Add(ri);
            }
            cm.Items.Add(crSub);

            MenuItem scaleSub = new MenuItem { Header = L.T("widget_menu_scale") };
            int[] scales = new int[] { 80, 100, 115, 130 };
            for (int i = 0; i < scales.Length; i++)
            {
                int pct = scales[i];
                MenuItem si = new MenuItem { Header = pct + "%", IsChecked = (_cfg.ScalePercent == pct) };
                si.Click += delegate { SetScalePercent(pct); };
                scaleSub.Items.Add(si);
            }
            cm.Items.Add(scaleSub);

            MenuItem themeSub = new MenuItem { Header = L.T("aiq_menu_appearance") };
            MenuItem miCol = new MenuItem { Header = L.T("custom_color") };
            miCol.Click += delegate { if (_host != null) _host.OpenLiveCustomColorPicker(true); };
            MenuItem miBrd = new MenuItem { Header = L.T("border_custom") };
            miBrd.Click += delegate { if (_host != null) _host.OpenLiveCustomBorderPicker(true); };
            MenuItem miOp = new MenuItem { Header = L.T("menu_frost") };
            miOp.Click += delegate { if (_host != null) _host.OpenCustomOpacitySliderDialog(true); };
            themeSub.Items.Add(miCol); themeSub.Items.Add(miBrd); themeSub.Items.Add(miOp);
            cm.Items.Add(themeSub);

            cm.Items.Add(new Separator());
            MenuItem pinDesk = new MenuItem { Header = L.T("pin_desktop"), IsChecked = _cfg.PinToDesktop };
            pinDesk.Click += delegate { _cfg.PinToDesktop = true; ApplyPinMode(); SaveAndNotify(); };
            MenuItem pinTop = new MenuItem { Header = L.T("pin_top"), IsChecked = !_cfg.PinToDesktop };
            pinTop.Click += delegate { _cfg.PinToDesktop = false; ApplyPinMode(); SaveAndNotify(); };
            cm.Items.Add(pinDesk);
            cm.Items.Add(pinTop);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsChecked = _cfg.Locked };
            lockMi.Click += delegate
            {
                _cfg.Locked = !_cfg.Locked;
                if (_headerBar != null) _headerBar.Cursor = _cfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
                SaveAndNotify();
            };
            cm.Items.Add(lockMi);

            MenuItem hideMi = new MenuItem { Header = L.T("aiq_menu_hide") };
            hideMi.Click += delegate { if (_host != null) _host.SetAiQuotaWidgetEnabled(false); };
            cm.Items.Add(hideMi);

            MenuItem setMi = new MenuItem { Header = L.T("tray_open_settings") };
            setMi.Click += delegate { if (_host != null) _host.OpenSettingsWindow(0); };
            cm.Items.Add(setMi);

            cm.IsOpen = true;
        }

        public void SetDisplayMode(string mode)
        {
            _cfg.DisplayMode = AiQuotaWidgetSettings.NormalizeDisplayMode(mode);
            RebuildAndRelayout(true);
            SaveAndNotify();
        }

        public void SetCompactMode(bool compact)
        {
            _cfg.CompactMode = compact;
            if (_cardsScroller != null) _cardsScroller.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            if (_compactSummaryTxt != null) _compactSummaryTxt.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            if (_btnFold != null)
            {
                System.Windows.Shapes.Path p = _btnFold.Content as System.Windows.Shapes.Path;
                if (p != null) p.Data = Geometry.Parse(compact ? "M 2.5,7.8 L 6.0,4.2 L 9.5,7.8" : "M 2.5,4.2 L 6.0,7.8 L 9.5,4.2");
            }
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme(false);
            RefreshUiFromSnapshots(DateTime.UtcNow);
            SaveAndNotify();
        }

        public void SetCornerRadius(double r)
        {
            _cfg.CornerRadius = r;
            ApplyTheme(false);
            SaveAndNotify();
        }

        public void SetScalePercent(int pct)
        {
            _cfg.ScalePercent = Math.Max(75, Math.Min(140, pct));
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme(false);
            RefreshUiFromSnapshots(DateTime.UtcNow);
            SaveAndNotify();
        }

        public void RebuildAndRelayout(bool forceCards)
        {
            RebuildCardsIfNeeded(forceCards);
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme(false);
            RefreshUiFromSnapshots(DateTime.UtcNow);
        }

        private void SaveAndNotify()
        {
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void PositionFromConfig(bool forceDefault)
        {
            Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (!forceDefault && _cfg.Left > -50000 && _cfg.Top > -50000)
            {
                Left = _cfg.Left;
                Top = _cfg.Top;
                EnsureVisibleOnConnectedMonitors(false);
            }
            else
            {
                Left = Math.Round(wa.Left + 28.0);
                Top = Math.Round(Math.Min(wa.Bottom - Height - 28.0, wa.Top + 314.0));
                _cfg.Left = Left;
                _cfg.Top = Top;
            }
        }

        public void EnsureVisibleOnConnectedMonitors(bool forcePrimary)
        {
            if (forcePrimary)
            {
                PositionFromConfig(true);
                return;
            }
            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(Left, Top, Width, Height, this, 64.0);
            if (Math.Abs(clamped.Left - Left) > 1.0 || Math.Abs(clamped.Top - Top) > 1.0)
            {
                Left = clamped.Left; Top = clamped.Top;
                _cfg.Left = Left; _cfg.Top = Top;
                if (_chrome != null) _chrome.SyncPositionOnly(this);
            }
        }

        public void SetFullscreenSuppressed(bool suppressed)
        {
            if (_isFullscreenSuppressed == suppressed) return;
            _isFullscreenSuppressed = suppressed;
            if (suppressed)
            {
                if (IsVisible) Hide();
                if (_chrome != null) _chrome.HideDecor();
            }
            else if (_cfg.Enabled && !IsVisible)
            {
                Show();
                ApplyTheme(false);
            }
            SyncTimersAndLoop();
        }

        public void ApplyLanguage()
        {
            if (_titleLabel != null) _titleLabel.Text = L.T("aiq_title");
            if (_btnAddAcct != null) _btnAddAcct.ToolTip = L.T("aiq_tip_accounts");
            if (_btnMode != null) _btnMode.ToolTip = L.T("aiq_tip_mode");
            if (_btnRefresh != null) _btnRefresh.ToolTip = L.T("aiq_tip_refresh");
            if (_btnFold != null) _btnFold.ToolTip = L.T("aiq_tip_compact");
            for (int i = 0; i < _cards.Count; i++)
            {
                _cards[i].FiveLbl.Text = L.T("aiq_win_5h");
                _cards[i].SevenLbl.Text = L.T("aiq_win_7d");
            }
            RefreshUiFromSnapshots(DateTime.UtcNow);
        }

        public void ApplyTheme()
        {
            ApplyTheme(false);
        }

        public void ApplyTheme(bool fastDraft)
        {
            if (_chrome == null) return;
            ThemeSettings active = ActiveTheme;
            bool isStarry, isStarryDay, isBtth;
            ResolvedGlassStyle style = _chrome.ApplyTheme(
                this, _hwnd, active, _cfg.PinToDesktop, ResolveCornerRadius(),
                _isDragging, false, fastDraft,
                out isStarry, out isStarryDay, out isBtth);
            bool dark = style.IsDarkBackground || isBtth;
            _lastIsDark = dark;

            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);

            if (_themeEmblem != null)
            {
                if (isStarry)
                {
                    _themeEmblem.Source = StarryThemeRenderer.GetMiniEmblem(isStarryDay, false);
                    _themeEmblem.Visibility = Visibility.Visible;
                }
                else if (isBtth)
                {
                    _themeEmblem.Source = BtthFlameBorderRenderer.GetMiniEmblemImage();
                    _themeEmblem.Visibility = Visibility.Visible;
                }
                else
                {
                    _themeEmblem.Visibility = Visibility.Collapsed;
                    _themeEmblem.Source = null;
                }
            }

            if (_headerBar != null)
            {
                _headerBar.Background = (isFeather || isSideless || isLiquid) ? MediaBrushes.Transparent : style.HeaderBgBrush;
                _headerBar.BorderBrush = (isFeather || isSideless || _cfg.CompactMode) ? MediaBrushes.Transparent : style.HeaderBorderBrush;
                _headerBar.Cursor = _cfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
            }

            MediaBrush primaryFg = isBtth ? new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)) : style.PrimaryTextBrush;
            MediaBrush secondaryFg = isBtth ? new SolidColorBrush(MediaColor.FromArgb(205, 198, 214, 236)) : style.SecondaryTextBrush;
            if (_titleLabel != null) { _titleLabel.Foreground = primaryFg; _titleLabel.Effect = style.TextShadowEffect; }
            if (_compactSummaryTxt != null) { _compactSummaryTxt.Foreground = primaryFg; _compactSummaryTxt.Effect = style.TextShadowEffect; }

            for (int i = 0; i < _headerBtns.Count; i++)
            {
                Button b = _headerBtns[i];
                b.Background = style.ButtonRestBgBrush;
                b.BorderBrush = style.ButtonRestBorderBrush;
                System.Windows.Shapes.Path ico = b.Content as System.Windows.Shapes.Path;
                if (ico != null) ico.Stroke = primaryFg;
            }

            ApplyCardColors(primaryFg, secondaryFg, dark, isBtth);

            if (_cardsScroller != null) _cardsScroller.Visibility = _cfg.CompactMode ? Visibility.Collapsed : Visibility.Visible;
            if (_compactSummaryTxt != null) _compactSummaryTxt.Visibility = _cfg.CompactMode ? Visibility.Visible : Visibility.Collapsed;
            SyncRenderLoopOnly();
        }

        private void ApplyCardColors(MediaBrush primaryFg, MediaBrush secondaryFg, bool dark, bool isBtth)
        {
            MediaBrush cardBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isBtth ? (byte)92 : (byte)64, 14, 18, 30))
                : new SolidColorBrush(MediaColor.FromArgb(82, 255, 255, 255));
            MediaBrush cardBorder = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isBtth ? (byte)86 : (byte)54, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(95, 34, 42, 66));
            MediaBrush trackBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(52, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(46, 24, 34, 58));
            MediaBrush pillBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(42, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(36, 22, 34, 58));

            for (int i = 0; i < _cards.Count; i++)
            {
                AccountCardUi u = _cards[i];
                u.Card.Background = cardBg;
                u.Card.BorderBrush = cardBorder;
                u.NameLbl.Foreground = primaryFg;
                u.AliasPill.Background = pillBg;
                u.AliasLbl.Foreground = primaryFg;
                u.FiveLbl.Foreground = secondaryFg;
                u.FivePctLbl.Foreground = primaryFg;
                u.FiveResetLbl.Foreground = secondaryFg;
                u.FiveTrack.Background = trackBg;
                u.SevenLbl.Foreground = secondaryFg;
                u.SevenPctLbl.Foreground = primaryFg;
                u.SevenResetLbl.Foreground = secondaryFg;
                u.SevenTrack.Background = trackBg;
                u.StatusPill.Background = pillBg;
                u.StatusLbl.Foreground = secondaryFg;
            }
        }

        // ==================== LIVE 60FPS COLOR & BORDER PREVIEW ====================

        public void BeginLiveColorPreview() { if (_chrome != null) _chrome.BeginLiveColorPreview(ActiveTheme); }
        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark) { if (_chrome != null) _chrome.UpdateLiveColorPreview(this, ActiveTheme, r, g, b, previewAlpha, isDark); }
        public void EndLiveColorPreview() { if (_chrome != null) _chrome.EndLiveColorPreview(); ApplyTheme(false); }
        public void BeginLiveBorderPreview() { if (_chrome != null) _chrome.BeginLiveBorderPreview(ActiveTheme, _hwnd); }
        public void UpdateLiveBorderPreview(byte r, byte g, byte b) { if (_chrome != null) _chrome.UpdateLiveBorderPreview(this, ActiveTheme, r, g, b); }
        public void EndLiveBorderPreview() { if (_chrome != null) _chrome.EndLiveBorderPreview(); ApplyTheme(false); }

        // ==================== POLLING, 1-SECOND COUNTDOWN & ANIMATION ====================

        public void TriggerPollNow()
        {
            _service.RefreshAllAsync(_cfg, delegate
            {
                try
                {
                    if (Dispatcher != null)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { RefreshUiFromSnapshots(DateTime.UtcNow); }));
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
            }, delegate
            {
                try
                {
                    if (Dispatcher != null && _host != null)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { AppDataStore.SaveDeferred(_host.Config, 400); }));
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
            });
        }

        private void SyncTimersAndLoop()
        {
            bool active = IsVisible && _cfg.Enabled && !_isFullscreenSuppressed;
            if (active)
            {
                if (_secondTimer == null)
                {
                    _secondTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
                    _secondTimer.Tick += delegate { if (!RenderPerformance.IsPausedForLock) RefreshUiFromSnapshots(DateTime.UtcNow); };
                }
                if (!_secondTimer.IsEnabled) _secondTimer.Start();

                if (_pollTimer == null)
                {
                    _pollTimer = new DispatcherTimer();
                    _pollTimer.Tick += delegate { if (_cfg.AutoSyncLocalCli && !RenderPerformance.IsPausedForLock) TriggerPollNow(); };
                }
                _pollTimer.Interval = TimeSpan.FromMinutes(Math.Max(1, Math.Min(30, _cfg.RefreshIntervalMinutes)));
                if (!_pollTimer.IsEnabled) _pollTimer.Start();
            }
            else
            {
                if (_secondTimer != null && _secondTimer.IsEnabled) _secondTimer.Stop();
                if (_pollTimer != null && _pollTimer.IsEnabled) _pollTimer.Stop();
            }
            SyncRenderLoopOnly();
        }

        private void SyncRenderLoopOnly()
        {
            bool need = (_chrome != null) && _chrome.NeedsAnimationTick(IsVisible && _cfg.Enabled, _isFullscreenSuppressed, IsMouseOver);
            if (need && !_renderingHooked)
            {
                _lastFrameSec = _sw.Elapsed.TotalSeconds;
                FrameClock.Request(this, OnRenderTick);
                _renderingHooked = true;
            }
            else if (!need && _renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isDragging || RenderPerformance.IsPausedForLock) { SyncRenderLoopOnly(); return; }
            double now = _sw.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameSec, out dt)) return;
            if (_chrome != null) _chrome.Tick(dt, now, IsMouseOver);
            SyncRenderLoopOnly();
        }

        internal void SetSimulatedPreview(List<AiProviderSnapshot> snapshots, DateTime refNowUtc)
        {
            _previewOverrideSnapshots = snapshots;
            if (snapshots != null && snapshots.Count > 0)
            {
                _cfg.Accounts = new List<AiQuotaAccountConfig>();
                for (int i = 0; i < snapshots.Count; i++)
                {
                    AiProviderSnapshot s = snapshots[i];
                    _cfg.Accounts.Add(new AiQuotaAccountConfig
                    {
                        Id = string.IsNullOrEmpty(s.AccountId) ? ("sim-" + i) : s.AccountId,
                        ProviderKey = s.ProviderKey,
                        Label = s.AccountLabel ?? "",
                        Visible = true
                    });
                }
            }
            RebuildCardsIfNeeded(true);
            ApplyScaledDimensions();
            ApplyTheme(false);
            RefreshUiFromSnapshots(refNowUtc);
        }

        private void RefreshUiFromSnapshots(DateTime nowUtc)
        {
            List<AiProviderSnapshot> snaps = _previewOverrideSnapshots ?? _service.GetEffectiveSnapshots(_cfg, nowUtc);
            Dictionary<string, AiProviderSnapshot> byId = new Dictionary<string, AiProviderSnapshot>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < snaps.Count; i++)
            {
                if (!string.IsNullOrEmpty(snaps[i].AccountId)) byId[snaps[i].AccountId] = snaps[i];
            }

            bool isZh = (L.CurrentLanguage != null && L.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            List<string> compactParts = new List<string>();
            double trackW = Math.Max(120.0, BaseWidth - 44.0);

            for (int i = 0; i < _cards.Count; i++)
            {
                AccountCardUi ui = _cards[i];
                AiProviderSnapshot s;
                if (!byId.TryGetValue(ui.AccountId, out s)) continue;

                string srcTxt;
                MediaColor badgeColor;
                if (s.SourceKind == "live_api") { srcTxt = L.T("aiq_src_api"); badgeColor = MediaColor.FromRgb(42, 226, 174); }
                else if (s.SourceKind == "cached_snapshot") { srcTxt = L.T("aiq_src_cached"); badgeColor = MediaColor.FromRgb(124, 196, 255); }
                else if (s.SourceKind == "local_log") { srcTxt = L.T("aiq_src_log"); badgeColor = MediaColor.FromRgb(94, 194, 255); }
                else if (s.SourceKind == "manual") { srcTxt = L.T("aiq_src_manual"); badgeColor = MediaColor.FromRgb(255, 198, 92); }
                else { srcTxt = L.T("aiq_src_unlinked"); badgeColor = MediaColor.FromRgb(166, 176, 196); }

                ui.StatusLbl.Text = srcTxt;
                ui.StatusLbl.Foreground = new SolidColorBrush(_lastIsDark ? badgeColor : MediaColor.FromRgb(40, 52, 76));
                ui.Card.ToolTip = !string.IsNullOrEmpty(s.DetailNote) ? s.DetailNote : L.T("aiq_tip_accounts");

                double rem5 = AiQuotaMonitorService.ComputeRemainingPercent(s.FiveHourPercent);
                ui.FivePctLbl.Text = (rem5 >= 0.0) ? string.Format("{0:0}%", Math.Round(rem5)) : "--%";
                ui.FiveResetLbl.Text = (rem5 >= 0.0)
                    ? AiQuotaMonitorService.FormatResetSummary(s.FiveHourResetUtc, nowUtc, isZh)
                    : L.T("aiq_reset_unlinked");
                double w5 = (ui.FiveTrack.ActualWidth > 20.0) ? ui.FiveTrack.ActualWidth : trackW;
                ui.FiveFill.Width = (rem5 >= 0.0) ? Math.Max(rem5 > 0.5 ? 4.0 : 0.0, w5 * (rem5 / 100.0)) : 0.0;
                ui.FiveFill.Background = BuildRemainingGaugeBrush(ui.BrandColor, rem5);

                double rem7 = AiQuotaMonitorService.ComputeRemainingPercent(s.SevenDayPercent);
                ui.SevenPctLbl.Text = (rem7 >= 0.0) ? string.Format("{0:0}%", Math.Round(rem7)) : "--%";
                ui.SevenResetLbl.Text = (rem7 >= 0.0)
                    ? AiQuotaMonitorService.FormatResetSummary(s.SevenDayResetUtc, nowUtc, isZh)
                    : L.T("aiq_reset_unlinked");
                double w7 = (ui.SevenTrack.ActualWidth > 20.0) ? ui.SevenTrack.ActualWidth : trackW;
                ui.SevenFill.Width = (rem7 >= 0.0) ? Math.Max(rem7 > 0.5 ? 4.0 : 0.0, w7 * (rem7 / 100.0)) : 0.0;
                ui.SevenFill.Background = BuildRemainingGaugeBrush(ui.BrandColor, rem7);

                string shortTag = (s.ProviderKey == AiQuotaMonitorService.KeyClaude) ? "C" : ((s.ProviderKey == AiQuotaMonitorService.KeyGemini) ? "G" : "O");
                if (!string.IsNullOrWhiteSpace(s.AccountLabel) && s.AccountLabel.Trim().Length <= 3) shortTag += s.AccountLabel.Trim();
                compactParts.Add(shortTag + " " + (isZh ? "余" : "") + ui.FivePctLbl.Text);
            }

            if (_compactSummaryTxt != null)
            {
                _compactSummaryTxt.Text = string.Join(" · ", compactParts.ToArray());
            }
        }

        private static MediaBrush BuildRemainingGaugeBrush(MediaColor brand, double remainingPct)
        {
            MediaColor c1, c2;
            if (remainingPct >= 0.0 && remainingPct <= 10.0)
            {
                c1 = MediaColor.FromRgb(255, 118, 64);
                c2 = MediaColor.FromRgb(255, 58, 92);
            }
            else if (remainingPct >= 0.0 && remainingPct <= 28.0)
            {
                c1 = MediaColor.FromRgb(255, 206, 76);
                c2 = MediaColor.FromRgb(255, 134, 58);
            }
            else
            {
                c1 = MediaColor.FromRgb(
                    (byte)Math.Min(255, brand.R + 28),
                    (byte)Math.Min(255, brand.G + 28),
                    (byte)Math.Min(255, brand.B + 28));
                c2 = brand;
            }
            LinearGradientBrush lg = new LinearGradientBrush(c1, c2, new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
            lg.Freeze();
            return lg;
        }

        // ==================== MULTI-ACCOUNT MANAGER & ONE-CLICK OFFICIAL LOGIN DIALOG ====================

        public void OpenCalibrationDialog(string providerOrAccountHint)
        {
            _cfg.EnsureAccountsInitialized();
            string targetId = "";
            if (!string.IsNullOrEmpty(providerOrAccountHint))
            {
                AiQuotaAccountConfig byId = _cfg.FindAccountById(providerOrAccountHint);
                if (byId != null) targetId = byId.Id;
                else
                {
                    for (int i = 0; i < _cfg.Accounts.Count; i++)
                    {
                        if (string.Equals(_cfg.Accounts[i].ProviderKey, providerOrAccountHint, StringComparison.OrdinalIgnoreCase))
                        {
                            targetId = _cfg.Accounts[i].Id;
                            break;
                        }
                    }
                }
            }
            OpenAccountManagerDialog(targetId);
        }

        public void OpenAccountManagerDialog(string initialAccountId)
        {
            _cfg.EnsureAccountsInitialized();

            Window dlg = new Window
            {
                Title = L.T("aiq_mgr_title"),
                Width = 650,
                Height = 492,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(MediaColor.FromRgb(18, 22, 36)),
                Foreground = MediaBrushes.White,
                FontFamily = L.GetUiFontFamily(),
                Topmost = true
            };

            Grid outer = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // LEFT PANE: Account list + "+ Add Account" buttons
            Grid leftPane = new Grid();
            leftPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftPane.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            leftPane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock listHdr = new TextBlock
            {
                Text = L.T("aiq_mgr_list_hdr"),
                FontSize = 13, FontWeight = FontWeights.SemiBold,
                Foreground = MediaBrushes.White, Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(listHdr, 0);
            leftPane.Children.Add(listHdr);

            ListBox acctList = new ListBox
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(26, 31, 48)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(75, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Foreground = MediaBrushes.White,
                Padding = new Thickness(3)
            };
            Grid.SetRow(acctList, 1);
            leftPane.Children.Add(acctList);

            StackPanel addBtns = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            TextBlock addLbl = new TextBlock { Text = L.T("aiq_mgr_add_lbl"), FontSize = 10.8, Foreground = new SolidColorBrush(MediaColor.FromRgb(166, 186, 214)), Margin = new Thickness(0, 0, 0, 4) };
            addBtns.Children.Add(addLbl);
            WrapPanel addRow = new WrapPanel();
            Grid.SetRow(addBtns, 2);
            addBtns.Children.Add(addRow);
            leftPane.Children.Add(addBtns);

            Grid.SetColumn(leftPane, 0);
            outer.Children.Add(leftPane);

            // RIGHT PANE: Account detail editor + One-Click Isolated Login + Manual Timer
            ScrollViewer rightScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel rightPane = new StackPanel();
            rightScroll.Content = rightPane;
            Grid.SetColumn(rightScroll, 2);
            outer.Children.Add(rightScroll);

            TextBlock detailTitle = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = MediaBrushes.White, Margin = new Thickness(0, 0, 0, 8) };
            rightPane.Children.Add(detailTitle);

            TextBox txtAlias = MakeCalRow(rightPane, L.T("aiq_mgr_alias"), "");
            CheckBox chkVisible = new CheckBox { Content = L.T("aiq_mgr_visible"), Foreground = MediaBrushes.White, Margin = new Thickness(0, 2, 0, 10) };
            rightPane.Children.Add(chkVisible);

            // Official Isolated Login Section
            Border loginCard = new Border
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(26, 34, 54)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(88, 72, 186, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 9, 11, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel loginSp = new StackPanel();
            TextBlock credStatusTxt = new TextBlock { FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(MediaColor.FromRgb(126, 224, 255)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
            TextBlock profPathTxt = new TextBlock { FontSize = 10.0, Foreground = new SolidColorBrush(MediaColor.FromRgb(158, 174, 200)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            loginSp.Children.Add(credStatusTxt);
            loginSp.Children.Add(profPathTxt);

            WrapPanel loginActRow = new WrapPanel();
            Button btnLogin = new Button
            {
                Content = L.T("aiq_mgr_btn_login"),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 4),
                Background = new SolidColorBrush(MediaColor.FromRgb(34, 134, 232)),
                Foreground = MediaBrushes.White,
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(82, 178, 255)),
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            Button btnRefreshOne = new Button
            {
                Content = L.T("aiq_mgr_btn_refresh_one"),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 8, 4),
                Cursor = Cursors.Hand
            };
            Button btnDelete = new Button
            {
                Content = L.T("aiq_mgr_btn_delete"),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand
            };
            loginActRow.Children.Add(btnLogin);
            loginActRow.Children.Add(btnRefreshOne);
            loginActRow.Children.Add(btnDelete);
            loginSp.Children.Add(loginActRow);
            loginCard.Child = loginSp;
            rightPane.Children.Add(loginCard);

            // Manual Calibration / Web / Antigravity Timer Section
            Border manCard = new Border
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(24, 29, 46)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(62, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 9, 11, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel manSp = new StackPanel();
            CheckBox chkManual = new CheckBox { Content = L.T("aiq_cal_use_manual"), Foreground = MediaBrushes.White, Margin = new Thickness(0, 0, 0, 6) };
            manSp.Children.Add(chkManual);
            manSp.Children.Add(new TextBlock
            {
                Text = L.T("aiq_cal_desc"),
                FontSize = 10.6, Foreground = new SolidColorBrush(MediaColor.FromRgb(166, 184, 210)),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
            });
            TextBox txt5Pct = MakeCalRow(manSp, L.T("aiq_cal_5h_pct"), "100");
            TextBox txt5Min = MakeCalRow(manSp, L.T("aiq_cal_5h_mins"), "300");
            TextBox txt7Pct = MakeCalRow(manSp, L.T("aiq_cal_7d_pct"), "100");
            TextBox txt7Hrs = MakeCalRow(manSp, L.T("aiq_cal_7d_hrs"), "168");
            Button btnStart5h = new Button { Content = L.T("aiq_cal_start_now"), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 2, 0, 0), Cursor = Cursors.Hand };
            btnStart5h.Click += delegate
            {
                chkManual.IsChecked = true;
                txt5Min.Text = "300";
                double curRem;
                if (!double.TryParse(txt5Pct.Text, out curRem) || curRem >= 100.0) txt5Pct.Text = "95";
            };
            manSp.Children.Add(btnStart5h);
            manCard.Child = manSp;
            rightPane.Children.Add(manCard);

            // Footer Save / Close buttons
            StackPanel foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnSave = new Button
            {
                Content = L.T("aiq_btn_save"),
                Width = 92, Height = 30, Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(MediaColor.FromRgb(34, 152, 118)),
                Foreground = MediaBrushes.White, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand
            };
            Button btnClose = new Button { Content = L.T("btn_cancel"), Width = 78, Height = 30, Cursor = Cursors.Hand };
            btnClose.Click += delegate { dlg.Close(); };
            foot.Children.Add(btnSave);
            foot.Children.Add(btnClose);
            rightPane.Children.Add(foot);

            AiQuotaAccountConfig currentAcc = null;

            Action<string> repopulateList = null;
            Action loadSelectedIntoForm = delegate
            {
                int idx = acctList.SelectedIndex;
                if (idx < 0 || idx >= _cfg.Accounts.Count) { currentAcc = null; return; }
                currentAcc = _cfg.Accounts[idx];
                string provName = AiQuotaMonitorService.GetDefaultDisplayName(currentAcc.ProviderKey);
                detailTitle.Text = provName + (string.IsNullOrWhiteSpace(currentAcc.Label) ? "" : (" · " + currentAcc.Label.Trim()));
                txtAlias.Text = currentAcc.Label ?? "";
                chkVisible.IsChecked = currentAcc.Visible;

                AiProviderSnapshot cachedSnap = _service.GetCachedSnapshot(currentAcc.Id);
                bool liveOk = (cachedSnap != null && (cachedSnap.SourceKind == "live_api" || cachedSnap.SourceKind == "local_log"));
                bool cachedOk = (cachedSnap != null && cachedSnap.SourceKind == "cached_snapshot") || currentAcc.HasCachedSnapshot;
                bool hasCred = liveOk || cachedOk || AiQuotaMonitorService.HasCredentialsForAccount(currentAcc);
                if (liveOk && cachedSnap != null && !string.IsNullOrEmpty(cachedSnap.DetailNote))
                {
                    credStatusTxt.Text = cachedSnap.DetailNote;
                    credStatusTxt.Foreground = new SolidColorBrush(MediaColor.FromRgb(74, 232, 174));
                }
                else if (cachedOk && cachedSnap != null && !string.IsNullOrEmpty(cachedSnap.DetailNote))
                {
                    credStatusTxt.Text = cachedSnap.DetailNote;
                    credStatusTxt.Foreground = new SolidColorBrush(MediaColor.FromRgb(124, 206, 255));
                }
                else if (cachedSnap != null && !string.IsNullOrEmpty(cachedSnap.DetailNote) && cachedSnap.SourceKind == "unlinked")
                {
                    credStatusTxt.Text = cachedSnap.DetailNote;
                    credStatusTxt.Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 206, 112));
                }
                else
                {
                    credStatusTxt.Text = hasCred ? L.T("aiq_mgr_cred_ok") : L.T("aiq_mgr_cred_missing");
                    credStatusTxt.Foreground = new SolidColorBrush(hasCred ? MediaColor.FromRgb(74, 232, 174) : MediaColor.FromRgb(255, 206, 112));
                }

                if (string.Equals(currentAcc.ProviderKey, AiQuotaMonitorService.KeyGemini, StringComparison.OrdinalIgnoreCase))
                {
                    profPathTxt.Text = !string.IsNullOrEmpty(currentAcc.BoundEmail)
                        ? L.F("aiq_mgr_prof_agy_bound", currentAcc.BoundEmail)
                        : L.T("aiq_mgr_prof_agy_unbound");
                }
                else
                {
                    profPathTxt.Text = currentAcc.IsDefaultProfile
                        ? L.T("aiq_mgr_prof_default")
                        : L.F("aiq_mgr_prof_isolated", currentAcc.ProfileDir);
                }
                btnDelete.IsEnabled = (_cfg.Accounts.Count > 1);

                DateTime nowUtc = DateTime.UtcNow;
                chkManual.IsChecked = currentAcc.UseManualOverride;
                double rem5 = AiQuotaMonitorService.ComputeRemainingPercent(currentAcc.FiveHourPercent);
                txt5Pct.Text = Math.Round(rem5 < 0.0 ? 100.0 : rem5).ToString(CultureInfo.InvariantCulture);
                DateTime? r5 = AiQuotaMonitorService.ParseIsoUtc(currentAcc.FiveHourResetIsoUtc);
                int m5 = (r5.HasValue && r5.Value > nowUtc) ? (int)Math.Round((r5.Value - nowUtc).TotalMinutes) : 300;
                txt5Min.Text = m5.ToString(CultureInfo.InvariantCulture);

                double rem7 = AiQuotaMonitorService.ComputeRemainingPercent(currentAcc.SevenDayPercent);
                txt7Pct.Text = Math.Round(rem7 < 0.0 ? 100.0 : rem7).ToString(CultureInfo.InvariantCulture);
                DateTime? r7 = AiQuotaMonitorService.ParseIsoUtc(currentAcc.SevenDayResetIsoUtc);
                int h7 = (r7.HasValue && r7.Value > nowUtc) ? (int)Math.Round((r7.Value - nowUtc).TotalHours) : 168;
                txt7Hrs.Text = h7.ToString(CultureInfo.InvariantCulture);
            };

            repopulateList = delegate(string selectId)
            {
                acctList.Items.Clear();
                int selIdx = 0;
                for (int i = 0; i < _cfg.Accounts.Count; i++)
                {
                    AiQuotaAccountConfig a = _cfg.Accounts[i];
                    if (string.Equals(a.Id, selectId, StringComparison.OrdinalIgnoreCase)) selIdx = i;
                    MediaColor bc = GetBrandColor(a.ProviderKey);
                    AiProviderSnapshot rowSnap = _service.GetCachedSnapshot(a.Id);
                    bool rowLive = (rowSnap != null && (rowSnap.SourceKind == "live_api" || rowSnap.SourceKind == "local_log" || rowSnap.SourceKind == "cached_snapshot"));
                    bool linked = a.UseManualOverride || a.HasCachedSnapshot || rowLive || AiQuotaMonitorService.HasCredentialsForAccount(a);

                    StackPanel rowSp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 2, 3) };
                    rowSp.Children.Add(new Border
                    {
                        Width = 8, Height = 8, CornerRadius = new CornerRadius(4),
                        Background = new SolidColorBrush(bc), VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 7, 0)
                    });
                    string mainTxt = AiQuotaMonitorService.GetDefaultDisplayName(a.ProviderKey);
                    if (!string.IsNullOrWhiteSpace(a.Label)) mainTxt += " · " + a.Label.Trim();
                    else if (a.IsDefaultProfile) mainTxt += " (" + L.T("aiq_acct_default_lbl") + ")";
                    if (!a.Visible) mainTxt += " [" + L.T("aiq_mgr_hidden_tag") + "]";
                    rowSp.Children.Add(new TextBlock
                    {
                        Text = mainTxt, FontSize = 11.4,
                        Foreground = a.Visible ? MediaBrushes.White : new SolidColorBrush(MediaColor.FromRgb(136, 146, 166)),
                        VerticalAlignment = VerticalAlignment.Center, MaxWidth = 152, TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    rowSp.Children.Add(new Border
                    {
                        Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                        Background = new SolidColorBrush(linked ? MediaColor.FromRgb(56, 224, 162) : MediaColor.FromRgb(110, 120, 142)),
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0)
                    });
                    acctList.Items.Add(rowSp);
                }
                if (acctList.Items.Count > 0) acctList.SelectedIndex = Math.Max(0, Math.Min(acctList.Items.Count - 1, selIdx));
            };

            acctList.SelectionChanged += delegate { loadSelectedIntoForm(); };

            // Quick "+ ChatGPT" / "+ Claude" / "+ Gemini" isolated account buttons!
            string[,] addDefs = new string[,]
            {
                { AiQuotaMonitorService.KeyChatGpt, "+ ChatGPT" },
                { AiQuotaMonitorService.KeyClaude,  "+ Claude" },
                { AiQuotaMonitorService.KeyGemini,  "+ Gemini" }
            };
            for (int k = 0; k < 3; k++)
            {
                string pk = addDefs[k, 0];
                string btnTxt = addDefs[k, 1];
                Button ab = new Button
                {
                    Content = btnTxt, Padding = new Thickness(7, 4, 7, 4),
                    Margin = new Thickness(0, 0, 5, 4), FontSize = 11, Cursor = Cursors.Hand
                };
                ab.Click += delegate
                {
                    int sameCnt = 1;
                    for (int m = 0; m < _cfg.Accounts.Count; m++)
                        if (string.Equals(_cfg.Accounts[m].ProviderKey, pk, StringComparison.OrdinalIgnoreCase)) sameCnt++;
                    string defLabel = L.F("aiq_mgr_new_alias_fmt", sameCnt);
                    AiQuotaAccountConfig created = AiQuotaAccountConfig.CreateIsolatedAccount(pk, defLabel, AiQuotaMonitorService.ProfilesRootDir);
                    _cfg.Accounts.Add(created);
                    if (_host != null) AppDataStore.Save(_host.Config);
                    RebuildAndRelayout(true);
                    repopulateList(created.Id);
                };
                addRow.Children.Add(ab);
            }

            Action saveCurrentForm = delegate
            {
                if (currentAcc == null) return;
                currentAcc.Label = (txtAlias.Text ?? "").Trim();
                currentAcc.Visible = (chkVisible.IsChecked == true);
                currentAcc.UseManualOverride = (chkManual.IsChecked == true);
                if (currentAcc.UseManualOverride)
                {
                    double rem5 = 100.0, rem7 = 100.0;
                    double.TryParse(txt5Pct.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out rem5);
                    double.TryParse(txt7Pct.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out rem7);
                    rem5 = Math.Max(0.0, Math.Min(100.0, rem5));
                    rem7 = Math.Max(0.0, Math.Min(100.0, rem7));
                    DateTime nowUtc = DateTime.UtcNow;
                    DateTime? r5Utc = AiQuotaMonitorService.ParseFlexibleResetInput(txt5Min.Text, false, 300.0, nowUtc);
                    DateTime? r7Utc = AiQuotaMonitorService.ParseFlexibleResetInput(txt7Hrs.Text, true, 168.0, nowUtc);
                    currentAcc.FiveHourPercent = Math.Round(100.0 - rem5, 1);
                    currentAcc.FiveHourResetIsoUtc = r5Utc.HasValue ? r5Utc.Value.ToString("o", CultureInfo.InvariantCulture) : "";
                    currentAcc.SevenDayPercent = Math.Round(100.0 - rem7, 1);
                    currentAcc.SevenDayResetIsoUtc = r7Utc.HasValue ? r7Utc.Value.ToString("o", CultureInfo.InvariantCulture) : "";
                }
                else
                {
                    currentAcc.FiveHourPercent = 0.0;
                    currentAcc.FiveHourResetIsoUtc = "";
                    currentAcc.SevenDayPercent = 0.0;
                    currentAcc.SevenDayResetIsoUtc = "";
                }
                if (_host != null) AppDataStore.Save(_host.Config);
                RebuildAndRelayout(true);
                repopulateList(currentAcc.Id);
            };

            btnSave.Click += delegate { saveCurrentForm(); };

            btnLogin.Click += delegate
            {
                if (currentAcc == null) return;
                saveCurrentForm();
                AiQuotaAccountConfig target = currentAcc;
                if (string.Equals(target.ProviderKey, AiQuotaMonitorService.KeyGemini, StringComparison.OrdinalIgnoreCase) && !target.IsDefaultProfile)
                {
                    MessageBoxResult confirm = MessageBox.Show(
                        L.T("aiq_mgr_agy_switch_confirm"),
                        L.T("aiq_mgr_title"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);
                    if (confirm != MessageBoxResult.Yes) return;
                }
                string err;
                bool ok = AiQuotaMonitorService.LaunchOfficialAccountLogin(target, delegate
                {
                    _service.RefreshSingleAccountAsync(target, _cfg, true, delegate
                    {
                        try
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                RefreshUiFromSnapshots(DateTime.UtcNow);
                                if (dlg.IsVisible) { repopulateList(target.Id); loadSelectedIntoForm(); }
                            }));
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                    }, delegate
                    {
                        try
                        {
                            if (_host != null) Dispatcher.BeginInvoke(new Action(delegate { AppDataStore.SaveDeferred(_host.Config, 300); }));
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                    });
                }, out err);
                if (!ok && !string.IsNullOrEmpty(err))
                {
                    MessageBox.Show(err, L.T("aiq_mgr_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };

            btnRefreshOne.Click += delegate
            {
                if (currentAcc == null) return;
                saveCurrentForm();
                AiQuotaAccountConfig target = currentAcc;
                _service.RefreshSingleAccountAsync(target, _cfg, false, delegate
                {
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            RefreshUiFromSnapshots(DateTime.UtcNow);
                            if (dlg.IsVisible) { repopulateList(target.Id); loadSelectedIntoForm(); }
                        }));
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                }, delegate
                {
                    try
                    {
                        if (_host != null) Dispatcher.BeginInvoke(new Action(delegate { AppDataStore.SaveDeferred(_host.Config, 300); }));
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
                });
            };

            btnDelete.Click += delegate
            {
                if (currentAcc == null || _cfg.Accounts.Count <= 1) return;
                AiQuotaAccountConfig remTarget = currentAcc;
                _cfg.Accounts.Remove(remTarget);
                if (_host != null) AppDataStore.Save(_host.Config);
                RebuildAndRelayout(true);
                repopulateList(_cfg.Accounts.Count > 0 ? _cfg.Accounts[0].Id : "");
            };

            repopulateList(string.IsNullOrEmpty(initialAccountId) && _cfg.Accounts.Count > 0 ? _cfg.Accounts[0].Id : initialAccountId);
            dlg.Content = outer;
            dlg.ShowDialog();
        }

        private static TextBox MakeCalRow(StackPanel parent, string label, string defVal)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
            TextBlock tb = new TextBlock { Text = label, FontSize = 11.4, VerticalAlignment = VerticalAlignment.Center, Foreground = MediaBrushes.White };
            Grid.SetColumn(tb, 0);
            g.Children.Add(tb);
            TextBox box = new TextBox { Text = defVal, Padding = new Thickness(6, 3, 6, 3), FontSize = 11.8 };
            Grid.SetColumn(box, 1);
            g.Children.Add(box);
            parent.Children.Add(g);
            return box;
        }

        public void ForceClose()
        {
            _allowClose = true;
            if (_renderingHooked) { FrameClock.Release(this); _renderingHooked = false; }
            if (_secondTimer != null) { _secondTimer.Stop(); _secondTimer = null; }
            if (_pollTimer != null) { _pollTimer.Stop(); _pollTimer = null; }
            if (_zOrderTimer != null) { _zOrderTimer.Stop(); _zOrderTimer = null; }
            if (_chrome != null) { _chrome.Dispose(); }
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaWidgetWindow"); }
        }
    }
}
