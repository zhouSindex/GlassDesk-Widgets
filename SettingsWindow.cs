using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public class SettingsWindow : Window
    {
        private GlassDeskHost _host;
        private int _activeTab = 0;
        private string _selectedDockId = null;
        private string _themeTargetKey = "global"; // "global", "filebox", or "dock:<id>"

        private Border[] _navButtons;
        private TextBlock[] _navLabels;
        private StackPanel _contentHost;
        private ScrollViewer _contentScroll;
        private TextBlock _headerTitle;
        private TextBlock _liveBadgeText;

        private DispatcherTimer _tbDebounceTimer;
        private string _pendingTbHex;
        private DispatcherTimer _sliderFrameTimer;
        private DispatcherTimer _sliderSettleTimer;
        private Action _pendingSliderDraft;
        private Action _pendingSliderCommit;
        private TextBlock _updMetaText;
        private TextBlock _updStatusText;
        private Button _updCheckBtn;

        private static readonly SolidColorBrush BgWindow = CreateFrozenBrush(255, 246, 244, 251);
        private static readonly SolidColorBrush BgSidebar = CreateFrozenBrush(255, 239, 235, 248);
        private static readonly SolidColorBrush BgCard = CreateFrozenBrush(255, 255, 255, 255);
        private static readonly SolidColorBrush BorderSubtle = CreateFrozenBrush(255, 228, 222, 240);
        private static readonly SolidColorBrush AccentBrush = CreateFrozenBrush(255, 126, 86, 212);
        private static readonly SolidColorBrush AccentSoftBg = CreateFrozenBrush(255, 237, 230, 255);
        private static readonly SolidColorBrush TextPrimary = CreateFrozenBrush(255, 36, 26, 60);
        private static readonly SolidColorBrush TextSecondary = CreateFrozenBrush(255, 112, 102, 136);
        private static readonly SolidColorBrush ToggleOffBg = CreateFrozenBrush(255, 204, 198, 218);
        private static readonly SolidColorBrush NavHoverBg = CreateFrozenBrush(115, 255, 255, 255);
        private static readonly SolidColorBrush LiveChipBg = CreateFrozenBrush(255, 231, 245, 236);
        private static readonly SolidColorBrush LiveChipBorder = CreateFrozenBrush(255, 186, 228, 202);
        private static readonly SolidColorBrush LiveChipText = CreateFrozenBrush(255, 32, 114, 68);
        private static readonly SolidColorBrush SwatchBorder = CreateFrozenBrush(120, 0, 0, 0);
        private static readonly System.Windows.Media.FontFamily UiFont = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        private static readonly System.Windows.Media.FontFamily MonoFont = new System.Windows.Media.FontFamily("Consolas");

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public SettingsWindow(GlassDeskHost host, int initialTab, string initialDockId)
        {
            _host = host;
            _activeTab = Math.Max(0, Math.Min(4, initialTab));
            _selectedDockId = initialDockId;
            EnsureValidSelectedDock();

            Title = L.T("settings_title");
            Width = 780;
            Height = 580;
            MinWidth = 720;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgWindow;
            Topmost = true;
            ShowInTaskbar = true;

            _tbDebounceTimer = new DispatcherTimer(DispatcherPriority.Background);
            _tbDebounceTimer.Interval = TimeSpan.FromMilliseconds(260);
            _tbDebounceTimer.Tick += delegate
            {
                _tbDebounceTimer.Stop();
                string hex = _pendingTbHex;
                if (!string.IsNullOrEmpty(hex))
                {
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate { ThemeEngine.SyncTranslucentTB(hex); });
                }
            };

            // Coalesce high-frequency 125-1000Hz mouse slider events into smooth frame-paced draft updates
            _sliderFrameTimer = new DispatcherTimer(DispatcherPriority.Render);
            _sliderFrameTimer.Interval = TimeSpan.FromMilliseconds(16);
            _sliderFrameTimer.Tick += delegate
            {
                _sliderFrameTimer.Stop();
                Action draft = _pendingSliderDraft;
                _pendingSliderDraft = null;
                if (draft != null) draft();
            };

            // Run final full-resolution crisp pass once the user pauses dragging a slider
            _sliderSettleTimer = new DispatcherTimer(DispatcherPriority.Background);
            _sliderSettleTimer.Interval = TimeSpan.FromMilliseconds(170);
            _sliderSettleTimer.Tick += delegate
            {
                _sliderSettleTimer.Stop();
                FlushPendingSliderCommit();
            };

            if (_host.Updater != null)
            {
                _host.Updater.StatusChanged += OnUpdaterStatusChanged;
            }
            Closing += delegate
            {
                if (_sliderFrameTimer != null) _sliderFrameTimer.Stop();
                if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
                FlushPendingSliderCommit();
                if (_host.Updater != null)
                {
                    _host.Updater.StatusChanged -= OnUpdaterStatusChanged;
                }
                AppDataStore.FlushSave();
            };

            BuildShellUI();
            SelectTab(_activeTab);
        }

        private void ScheduleSliderUpdate(Action draftAction, Action commitAction)
        {
            _pendingSliderDraft = draftAction;
            _pendingSliderCommit = commitAction;
            if (!_sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Start();
            }
            _sliderSettleTimer.Stop();
            _sliderSettleTimer.Start();
        }

        private void FlushPendingSliderCommit()
        {
            if (_sliderFrameTimer != null && _sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Stop();
            }
            _pendingSliderDraft = null;
            Action commit = _pendingSliderCommit;
            _pendingSliderCommit = null;
            if (commit != null)
            {
                try { commit(); } catch { }
            }
        }

        private void OnUpdaterStatusChanged()
        {
            RefreshUpdaterControls();
        }

        private void RefreshUpdaterControls()
        {
            if (_updMetaText == null && _updStatusText == null && _updCheckBtn == null) return;
            UpdateSettings u = (_host.Config != null) ? _host.Config.Update : null;
            string lastStr = AutoUpdater.FormatLastCheckLocal(u != null ? u.LastCheckUtc : "");
            if (_updMetaText != null)
            {
                _updMetaText.Text = L.F("upd_meta_line", AppInfo.Version, lastStr);
            }
            bool busy = (_host.Updater != null && _host.Updater.IsChecking);
            if (_updStatusText != null)
            {
                string st = (_host.Updater != null) ? _host.Updater.StatusText : "";
                _updStatusText.Text = st;
                _updStatusText.Visibility = string.IsNullOrEmpty(st) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_updCheckBtn != null)
            {
                _updCheckBtn.IsEnabled = !busy;
                _updCheckBtn.Opacity = busy ? 0.65 : 1.0;
                _updCheckBtn.Content = busy ? L.T("upd_btn_checking") : L.T("upd_btn_check");
            }
        }

        public void SelectDockById(string dockId)
        {
            _selectedDockId = dockId;
            EnsureValidSelectedDock();
        }

        private void EnsureValidSelectedDock()
        {
            ConveyorWindow found = _host.FindDockById(_selectedDockId);
            if (found != null) _selectedDockId = found.DockCfg.Id;
        }

        private ConveyorWindow GetSelectedDockWin()
        {
            EnsureValidSelectedDock();
            return _host.FindDockById(_selectedDockId);
        }

        public void SelectTab(int idx)
        {
            _activeTab = Math.Max(0, Math.Min(4, idx));
            UpdateNavVisuals();
            RebuildActivePage();
            if (_contentScroll != null) _contentScroll.ScrollToTop();
        }

        public void RefreshFromExternalChange()
        {
            Title = L.T("settings_title");
            if (_liveBadgeText != null) _liveBadgeText.Text = L.T("settings_live_badge");
            string[] navTitles = GetNavTitles();
            for (int i = 0; i < _navLabels.Length && i < navTitles.Length; i++)
            {
                _navLabels[i].Text = navTitles[i];
            }
            UpdateNavVisuals();
            RebuildActivePage();
        }

        private string[] GetNavTitles()
        {
            return new string[]
            {
                "🎨  " + L.T("settings_nav_appearance"),
                "🚀  " + L.T("settings_nav_dock"),
                "📂  " + L.T("settings_nav_box"),
                "🎄  " + L.T("settings_nav_festival"),
                "⚙  " + L.T("settings_nav_general")
            };
        }

        private void BuildShellUI()
        {
            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(184) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left sidebar
            Border sideBorder = new Border
            {
                Background = BgSidebar,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(12, 18, 12, 14)
            };
            DockPanel sideDock = new DockPanel { LastChildFill = true };

            // Top brand header
            StackPanel brandPanel = new StackPanel { Margin = new Thickness(6, 0, 6, 18) };
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brandRow.Children.Add(new TextBlock
            {
                Text = "琉璃桌面",
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                FontFamily = UiFont,
                Foreground = TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });
            Border verBadge = new Border
            {
                Background = AccentBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            verBadge.Child = new TextBlock
            {
                Text = AppInfo.ShortVersion,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = MediaBrushes.White
            };
            brandRow.Children.Add(verBadge);
            brandPanel.Children.Add(brandRow);
            brandPanel.Children.Add(new TextBlock
            {
                Text = "GlassDesk Widgets",
                FontSize = 11,
                Foreground = TextSecondary,
                Margin = new Thickness(0, 2, 0, 0)
            });
            DockPanel.SetDock(brandPanel, Dock.Top);
            sideDock.Children.Add(brandPanel);

            // Bottom live-save status chip
            Border liveChip = new Border
            {
                Background = LiveChipBg,
                BorderBrush = LiveChipBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(2, 10, 2, 0)
            };
            _liveBadgeText = new TextBlock
            {
                Text = L.T("settings_live_badge"),
                FontSize = 11,
                FontFamily = UiFont,
                Foreground = LiveChipText,
                TextWrapping = TextWrapping.Wrap
            };
            liveChip.Child = _liveBadgeText;
            DockPanel.SetDock(liveChip, Dock.Bottom);
            sideDock.Children.Add(liveChip);

            // Nav list
            StackPanel navStack = new StackPanel();
            string[] titles = GetNavTitles();
            _navButtons = new Border[titles.Length];
            _navLabels = new TextBlock[titles.Length];
            for (int i = 0; i < titles.Length; i++)
            {
                int idx = i;
                Border nb = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 5),
                    Cursor = Cursors.Hand,
                    Background = MediaBrushes.Transparent
                };
                TextBlock nl = new TextBlock
                {
                    Text = titles[i],
                    FontSize = 13,
                    FontFamily = UiFont,
                    Foreground = TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center
                };
                nb.Child = nl;
                nb.MouseEnter += delegate
                {
                    if (_activeTab != idx) nb.Background = NavHoverBg;
                };
                nb.MouseLeave += delegate
                {
                    if (_activeTab != idx) nb.Background = MediaBrushes.Transparent;
                };
                nb.MouseLeftButtonUp += delegate { SelectTab(idx); };
                _navButtons[i] = nb;
                _navLabels[i] = nl;
                navStack.Children.Add(nb);
            }
            sideDock.Children.Add(navStack);
            sideBorder.Child = sideDock;
            Grid.SetColumn(sideBorder, 0);
            root.Children.Add(sideBorder);

            // Right content area
            DockPanel rightDock = new DockPanel { LastChildFill = true };

            Border topBar = new Border
            {
                Background = BgWindow,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(24, 15, 24, 13)
            };
            _headerTitle = new TextBlock
            {
                Text = "",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextPrimary
            };
            topBar.Child = _headerTitle;
            DockPanel.SetDock(topBar, Dock.Top);
            rightDock.Children.Add(topBar);

            _contentHost = new StackPanel { Margin = new Thickness(22, 16, 22, 24) };
            _contentScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _contentHost
            };
            rightDock.Children.Add(_contentScroll);

            Grid.SetColumn(rightDock, 1);
            root.Children.Add(rightDock);

            Content = root;
        }

        private void UpdateNavVisuals()
        {
            string[] titles = GetNavTitles();
            for (int i = 0; i < _navButtons.Length; i++)
            {
                bool active = (i == _activeTab);
                _navButtons[i].Background = active ? AccentBrush : MediaBrushes.Transparent;
                _navLabels[i].Foreground = active ? MediaBrushes.White : TextPrimary;
                _navLabels[i].FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
            if (_headerTitle != null && _activeTab >= 0 && _activeTab < titles.Length)
            {
                _headerTitle.Text = titles[_activeTab];
            }
        }

        private void RebuildActivePage()
        {
            if (_contentHost == null) return;
            FlushPendingSliderCommit();
            _updMetaText = null;
            _updStatusText = null;
            _updCheckBtn = null;
            _contentHost.Children.Clear();
            if (_activeTab == 0) BuildAppearancePage();
            else if (_activeTab == 1) BuildDockPage();
            else if (_activeTab == 2) BuildFileBoxPage();
            else if (_activeTab == 3) BuildFestivalPage();
            else BuildGeneralPage();
        }

        private ThemeSettings GetEditingTheme()
        {
            GlassDeskConfig cfg = _host.Config;
            if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                return cfg.FileBox.LocalTheme;
            }
            if (!string.IsNullOrEmpty(_themeTargetKey) && _themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                ConveyorWindow dw = _host.FindDockById(_themeTargetKey.Substring(5));
                if (dw != null) return dw.DockCfg.LocalTheme;
            }
            return cfg.GlobalTheme;
        }

        private ConveyorWindow GetEditingCustomDock()
        {
            if (!string.IsNullOrEmpty(_themeTargetKey) && _themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                return _host.FindDockById(_themeTargetKey.Substring(5));
            }
            return null;
        }

        private void ApplyThemeChange(ThemeSettings next, bool syncAll, bool syncTb, bool debounceTaskbar)
        {
            ApplyThemeChange(next, syncAll, syncTb, debounceTaskbar, false);
        }

        private void ApplyThemeChange(ThemeSettings next, bool syncAll, bool syncTb, bool debounceTaskbar, bool fastDraft)
        {
            GlassDeskConfig cfg = _host.Config;
            ConveyorWindow customDock = GetEditingCustomDock();
            if (customDock != null)
            {
                customDock.DockCfg.UseCustomStyle = true;
                customDock.DockCfg.LocalTheme = next.Clone();
                AppDataStore.SaveDeferred(cfg, 300);
                customDock.ApplyTheme(fastDraft);
                return;
            }

            if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                cfg.GlobalTheme.SyncAll = false;
                cfg.FileBox.LocalTheme = next.Clone();
                AppDataStore.SaveDeferred(cfg, 300);
                if (_host.BoxWin != null) _host.BoxWin.ApplyTheme(fastDraft);
                return;
            }

            cfg.GlobalTheme.SyncAll = syncAll;
            cfg.GlobalTheme.SyncTaskbar = syncTb;
            cfg.GlobalTheme.ColorPreset = next.ColorPreset;
            cfg.GlobalTheme.CustomHex = next.CustomHex;
            cfg.GlobalTheme.FrostLevel = next.FrostLevel;
            cfg.GlobalTheme.CustomOpacity = next.CustomOpacity;
            cfg.GlobalTheme.BorderMode = next.BorderMode;
            cfg.GlobalTheme.BorderCustomHex = next.BorderCustomHex;
            cfg.GlobalTheme.FeatherBlend = next.FeatherBlend;
            cfg.GlobalTheme.GlassMaterial = string.IsNullOrEmpty(next.GlassMaterial) ? "frosted" : next.GlassMaterial;

            for (int i = 0; i < cfg.Docks.Count; i++)
            {
                if (!cfg.Docks[i].UseCustomStyle)
                {
                    cfg.Docks[i].LocalTheme = next.Clone();
                }
            }
            if (syncAll)
            {
                cfg.FileBox.LocalTheme = next.Clone();
            }

            AppDataStore.SaveDeferred(cfg, fastDraft ? 350 : 200);
            for (int i = 0; i < _host.DockWins.Count; i++) _host.DockWins[i].ApplyTheme(fastDraft);
            if (_host.BoxWin != null) _host.BoxWin.ApplyTheme(fastDraft);
            if (!fastDraft) _host.RefreshTrayIconPublic();

            if (syncAll && syncTb)
            {
                string hex = ThemeEngine.Resolve(cfg.GlobalTheme).TaskbarRgbaHex;
                if (debounceTaskbar || fastDraft)
                {
                    _pendingTbHex = hex;
                    _tbDebounceTimer.Stop();
                    _tbDebounceTimer.Start();
                }
                else
                {
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate { ThemeEngine.SyncTranslucentTB(hex); });
                }
            }
        }

        // ==================== PAGE 0: APPEARANCE ====================
        private void BuildAppearancePage()
        {
            GlassDeskConfig cfg = _host.Config;
            ConveyorWindow customDock = GetEditingCustomDock();
            if (_themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase) && customDock == null)
            {
                _themeTargetKey = "global";
            }
            ThemeSettings active = GetEditingTheme();

            // Card 1: Scope & Target selector (Global / FileBox / Individual Conveyor Custom Style)
            StackPanel scopeCard = AddCard("配色目标与多组件联动");
            System.Collections.Generic.List<string> targetLabels = new System.Collections.Generic.List<string>();
            System.Collections.Generic.List<string> targetKeys = new System.Collections.Generic.List<string>();
            targetLabels.Add("🌐 全局统一主题");
            targetKeys.Add("global");
            targetLabels.Add("📂 文件收纳箱独立样式");
            targetKeys.Add("filebox");
            for (int i = 0; i < _host.DockWins.Count; i++)
            {
                DockSettings dc = _host.DockWins[i].DockCfg;
                targetLabels.Add((dc.UseCustomStyle ? "★ " : "🚀 ") + dc.Name);
                targetKeys.Add("dock:" + dc.Id);
            }
            int curTargetIdx = 0;
            for (int i = 0; i < targetKeys.Count; i++)
            {
                if (string.Equals(targetKeys[i], _themeTargetKey, StringComparison.OrdinalIgnoreCase)) { curTargetIdx = i; break; }
            }
            AddPillGroupRow(scopeCard, "当前编辑的外观对象", targetLabels.ToArray(), curTargetIdx, delegate(int idx)
            {
                _themeTargetKey = targetKeys[idx];
                ConveyorWindow picked = GetEditingCustomDock();
                if (picked != null && !picked.DockCfg.UseCustomStyle)
                {
                    _host.ToggleConveyorCustomStyle(picked, true);
                }
                RebuildActivePage();
            });

            if (customDock != null)
            {
                AddToggleRow(scopeCard, "为「" + customDock.DockCfg.Name + "」启用独立自定义样式", "关闭后该传送带将恢复跟随全局主题与节日氛围", customDock.DockCfg.UseCustomStyle, delegate(bool v)
                {
                    _host.ToggleConveyorCustomStyle(customDock, v);
                    if (!v) _themeTargetKey = "global";
                    RebuildActivePage();
                });
            }
            else if (string.Equals(_themeTargetKey, "global", StringComparison.OrdinalIgnoreCase))
            {
                AddToggleRow(scopeCard, "文件收纳箱同步跟随全局主题", "未启用独立样式的传送带始终自动跟随全局主题", cfg.GlobalTheme.SyncAll, delegate(bool v)
                {
                    ApplyThemeChange(active.Clone(), v, cfg.GlobalTheme.SyncTaskbar, false);
                    RebuildActivePage();
                });
                if (ThemeEngine.IsTranslucentTBInstalled())
                {
                    AddToggleRow(scopeCard, "同步 TranslucentTB 任务栏颜色", "跟随全局配色自动写入 TranslucentTB 透明任务栏", cfg.GlobalTheme.SyncTaskbar && cfg.GlobalTheme.SyncAll, delegate(bool v)
                    {
                        ApplyThemeChange(active.Clone(), cfg.GlobalTheme.SyncAll, v, false);
                        RebuildActivePage();
                    });
                }
            }

            // Card 1.5: Glass Material (Frosted Glass vs Apple-style Liquid Glass)
            StackPanel matCard = AddCard(L.T("mat_card_title"));
            bool isLiq = ThemeEngine.IsLiquidMaterial(active);
            AddPillGroupRow(
                matCard,
                L.T("mat_label"),
                new string[] { "❄  " + L.T("mat_frosted"), "💧  " + L.T("mat_liquid") },
                isLiq ? 1 : 0,
                delegate(int idx)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.GlassMaterial = (idx == 1) ? "liquid" : "frosted";
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false, false);
                });
            matCard.Children.Add(new TextBlock
            {
                Text = L.T("mat_desc"),
                FontSize = 11,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, -2, 0, 0)
            });

            // Card 2: Color Presets + Live Color Picker
            StackPanel colorCard = AddCard("玻璃主题色（节日开启时节日专属色优先）");
            WrapPanel swatches = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            for (int i = 0; i < ThemeEngine.Presets.Length; i++)
            {
                ColorPresetDef preset = ThemeEngine.Presets[i];
                bool selected = string.Equals(active.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 6, 12, 6),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = selected ? AccentSoftBg : BgWindow,
                    BorderBrush = selected ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(selected ? 1.6 : 1.0)
                };
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new Border
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
                    Background = CreateFrozenBrush(255, preset.R, preset.G, preset.B),
                    BorderBrush = SwatchBorder,
                    BorderThickness = new Thickness(0.8),
                    Margin = new Thickness(0, 0, 7, 0)
                });
                row.Children.Add(new TextBlock
                {
                    Text = L.T("preset_" + preset.Key),
                    FontSize = 12,
                    FontFamily = UiFont,
                    Foreground = selected ? AccentBrush : TextPrimary,
                    FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal
                });
                chip.Child = row;
                string pKey = preset.Key;
                chip.MouseLeftButtonUp += delegate
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.ColorPreset = pKey;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false);
                    RebuildActivePage();
                };
                swatches.Children.Add(chip);
            }
            colorCard.Children.Add(swatches);

            Button customColorBtn = CreateActionButton("🎨 打开实时自定义调色盘...", true);
            customColorBtn.Click += delegate
            {
                ConveyorWindow cd = GetEditingCustomDock();
                if (cd != null) _host.OpenLiveCustomColorPickerForDock(cd);
                else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase)) _host.OpenLiveCustomColorPicker(false);
                else _host.OpenLiveCustomColorPicker(true);
                RebuildActivePage();
            };
            colorCard.Children.Add(customColorBtn);

            // Card 3: Live 0-100% Opacity Slider (frame-coalesced draft + crisp commit)
            StackPanel opCard = AddCard("磨砂透明度（0% 完全透明 ~ 100% 浓郁玻璃）");
            int curOp = ThemeEngine.GetEffectiveOpacityPercent(active);
            AddLiveSliderWithPills(
                opCard,
                "当前透明度",
                0, 100, curOp, "%",
                new int[] { 0, 18, 32, 50, 75, 100 },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.FrostLevel = "custom";
                    next.CustomOpacity = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, true);
                },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    next.FrostLevel = "custom";
                    next.CustomOpacity = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, false);
                });

            // Card 4: Border Mode + Live 0-100% Feather / Sideless Blend Slider
            StackPanel borderCard = AddCard("描边样式、雾化与无侧边玻璃带");
            string curBMode = active.BorderMode ?? "normal";
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            int bIdx = string.Equals(curBMode, "custom", StringComparison.OrdinalIgnoreCase) ? 1
                : (string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase) ? 2
                : (isSideless ? 3 : 0));
            AddPillGroupRow(borderCard, "描边模式", new string[] { "正常细描边", "自定义彩色描边", "雾化无边框融合", L.T("border_sideless") }, bIdx, delegate(int idx)
            {
                ThemeSettings next = GetEditingTheme().Clone();
                next.BorderMode = (idx == 1) ? "custom" : ((idx == 2) ? "feather" : ((idx == 3) ? "sideless" : "normal"));
                ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, false);
                RebuildActivePage();
            });

            if (bIdx == 1)
            {
                Button borderColBtn = CreateActionButton("🖌 选择自定义描边颜色...", false);
                borderColBtn.Margin = new Thickness(0, 4, 0, 8);
                borderColBtn.Click += delegate
                {
                    ConveyorWindow cd = GetEditingCustomDock();
                    if (cd != null) _host.OpenLiveCustomBorderPickerForDock(cd);
                    else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase)) _host.OpenLiveCustomBorderPicker(false);
                    else _host.OpenLiveCustomBorderPicker(true);
                    RebuildActivePage();
                };
                borderCard.Children.Add(borderColBtn);
            }

            AddLiveSliderWithPills(
                borderCard,
                isSideless ? L.T("blend_slider_sideless") : "雾化边缘融合度（拖动自动切换雾化预览）",
                0, 100, Math.Max(0, Math.Min(100, active.FeatherBlend)), "%",
                new int[] { 0, 25, 50, 75, 100 },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    if (!ThemeEngine.IsSidelessBorder(next)) next.BorderMode = "feather";
                    next.FeatherBlend = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, true);
                },
                delegate(int v)
                {
                    ThemeSettings next = GetEditingTheme().Clone();
                    if (!ThemeEngine.IsSidelessBorder(next)) next.BorderMode = "feather";
                    next.FeatherBlend = v;
                    ApplyThemeChange(next, cfg.GlobalTheme.SyncAll, cfg.GlobalTheme.SyncTaskbar, true, false);
                });
        }

        // ==================== PAGE 1: CONVEYOR DOCK ====================
        private void BuildDockPage()
        {
            ConveyorWindow dockWin = GetSelectedDockWin();
            if (dockWin == null) return;
            DockSettings d = dockWin.DockCfg;

            // Card 0: Multi-Conveyor Switcher & Manager (Create / Rename / Delete / Nameplate / Custom Style)
            StackPanel mgrCard = AddCard(string.Format("多传送带管理（当前共 {0} 条 · 最少保留 1 条）", _host.DockWins.Count));
            string[] dockNames = new string[_host.DockWins.Count];
            int selIdx = 0;
            for (int i = 0; i < _host.DockWins.Count; i++)
            {
                DockSettings dc = _host.DockWins[i].DockCfg;
                dockNames[i] = (dc.UseCustomStyle ? "★ " : "") + (dc.Name ?? ("传送带 " + (i + 1)));
                if (string.Equals(dc.Id, d.Id, StringComparison.OrdinalIgnoreCase)) selIdx = i;
            }
            AddPillGroupRow(mgrCard, "选择要配置的传送带", dockNames, selIdx, delegate(int idx)
            {
                if (idx >= 0 && idx < _host.DockWins.Count)
                {
                    _selectedDockId = _host.DockWins[idx].DockCfg.Id;
                    RebuildActivePage();
                }
            });

            WrapPanel crudRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
            Button newBtn = CreateActionButton("＋ 新建传送带...", true);
            newBtn.Margin = new Thickness(0, 0, 8, 6);
            newBtn.Click += delegate
            {
                ConveyorWindow created = _host.PromptCreateNewConveyor();
                if (created != null)
                {
                    _selectedDockId = created.DockCfg.Id;
                    RebuildActivePage();
                }
            };
            crudRow.Children.Add(newBtn);

            Button renBtn = CreateActionButton("✎ 重命名「" + d.Name + "」...", false);
            renBtn.Margin = new Thickness(0, 0, 8, 6);
            renBtn.Click += delegate
            {
                _host.PromptRenameConveyor(dockWin);
                RebuildActivePage();
            };
            crudRow.Children.Add(renBtn);

            Button delBtn = CreateActionButton("🗑 删除此传送带", false);
            delBtn.Margin = new Thickness(0, 0, 8, 6);
            delBtn.IsEnabled = (_host.DockWins.Count > 1);
            delBtn.Opacity = delBtn.IsEnabled ? 1.0 : 0.45;
            delBtn.Click += delegate
            {
                if (_host.DeleteConveyor(dockWin, true))
                {
                    EnsureValidSelectedDock();
                    RebuildActivePage();
                }
            };
            crudRow.Children.Add(delBtn);
            mgrCard.Children.Add(crudRow);

            AddToggleRow(mgrCard, "显示左上角名称标签", "在传送带左上角显示极简名牌（双击名牌也可直接重命名）", d.ShowNameBadge, delegate(bool v)
            {
                dockWin.SetShowNameBadge(v);
            });
            AddToggleRow(mgrCard, "使用独立自定义样式", "开启后此传送带可单独设置颜色、透明度与雾化，不跟随全局主题", d.UseCustomStyle, delegate(bool v)
            {
                _host.ToggleConveyorCustomStyle(dockWin, v);
                RebuildActivePage();
            });
            if (d.UseCustomStyle)
            {
                Button editStyleBtn = CreateActionButton("🎨 前往定制「" + d.Name + "」的专属配色与雾化...", true);
                editStyleBtn.Margin = new Thickness(0, 2, 0, 2);
                editStyleBtn.Click += delegate
                {
                    _themeTargetKey = "dock:" + d.Id;
                    SelectTab(0);
                };
                mgrCard.Children.Add(editStyleBtn);
            }

            StackPanel basicCard = AddCard("显示与窗口行为（" + d.Name + "）");
            AddToggleRow(basicCard, "显示此传送带", "关闭后可随时从系统托盘或设置中心重新开启", d.Visible, delegate(bool v)
            {
                _host.SetDockVisible(dockWin, v);
            });
            AddPillGroupRow(basicCard, "显示模式", new string[] { "桌面自由悬浮", "顶部抽屉模式（悬停弹出）" }, d.DrawerMode ? 1 : 0, delegate(int idx)
            {
                dockWin.SetDrawerMode(idx == 1, idx == 1);
                RebuildActivePage();
            });
            AddPillGroupRow(basicCard, "窗口层级", new string[] { "固定在桌面底层", "始终悬浮置顶" }, d.PinToDesktop ? 0 : 1, delegate(int idx)
            {
                d.PinToDesktop = (idx == 0);
                AppDataStore.Save(_host.Config);
                dockWin.ApplyPinMode();
            });
            AddToggleRow(basicCard, "锁定传送带位置", "防止误拖动改变自由悬浮位置（仍可拖左右边缘调宽度）", d.Locked, delegate(bool v)
            {
                dockWin.SetLocked(v);
            });

            StackPanel scrollCard = AddCard("滚动、分页与速度");
            int sMode = d.LoopScrolling ? 0 : (d.StaticPagedMode ? 2 : 1);
            AddPillGroupRow(scrollCard, "运行模式", new string[] { "无限循环滚动", "静止滚轮浏览", "循环分页模式" }, sMode, delegate(int idx)
            {
                dockWin.SetScrollMode(idx == 0, idx == 2);
                RebuildActivePage();
            });
            if (d.LoopScrolling)
            {
                AddToggleRow(scrollCard, "暂停循环滚动", "保持图标静止，随时恢复流动", d.Paused, delegate(bool v)
                {
                    d.Paused = v;
                    AppDataStore.SaveDeferred(_host.Config, 200);
                    dockWin.UpdateRenderingLoopState();
                });
                AddLiveSliderWithPills(
                    scrollCard,
                    "滚动速度",
                    10, 180, (int)Math.Round(d.Speed), " px/s",
                    new int[] { 22, 48, 85, 140 },
                    delegate(int v)
                    {
                        d.Speed = v;
                    },
                    delegate(int v)
                    {
                        d.Speed = v;
                        AppDataStore.SaveDeferred(_host.Config, 250);
                    });
                AddPillGroupRow(scrollCard, "流动方向", new string[] { "← 向左滚动", "向右滚动 →" }, d.Direction >= 0 ? 0 : 1, delegate(int idx)
                {
                    d.Direction = (idx == 0) ? 1 : -1;
                    AppDataStore.Save(_host.Config);
                });
            }

            StackPanel visualCard = AddCard("尺寸、圆角与水面倒影（也可直接拖传送带左/右边缘调宽度）");
            int maxScreenW = Math.Max(600, (int)Math.Round(SystemParameters.WorkArea.Width - 40));
            AddLiveSliderWithPills(
                visualCard,
                "传送带长度",
                300, maxScreenW, Math.Max(300, Math.Min(maxScreenW, (int)Math.Round(d.Width))), " px",
                new int[] { 480, 680, 820, 1040, Math.Min(1280, maxScreenW) },
                delegate(int v)
                {
                    dockWin.SetDockWidthLive(v, false);
                },
                delegate(int v)
                {
                    dockWin.SetDockWidthLive(v, true);
                });

            int maxR = (int)Math.Floor(dockWin.CurrentDockHeightPublic * 0.5);
            AddLiveSliderWithPills(
                visualCard,
                "圆角半径",
                0, maxR, (int)Math.Round(Math.Min(maxR, d.CornerRadius)), " px",
                new int[] { 0, 10, 20, maxR },
                delegate(int v)
                {
                    dockWin.SetCornerRadius(v, false, true);
                },
                delegate(int v)
                {
                    dockWin.SetCornerRadius(v, true, false);
                });

            AddToggleRow(visualCard, L.T("dock_hide_names_title"), L.T("dock_hide_names_desc"), d.HideAppNames, delegate(bool v)
            {
                dockWin.SetHideAppNames(v);
                RebuildActivePage();
            });

            AddToggleRow(visualCard, "图标水面倒影", "底部生成动态波纹倒影（支持高中低三档画质）", d.WaterReflection, delegate(bool v)
            {
                dockWin.ApplyReflectionSettings(v, d.ReflectionQuality);
                RebuildActivePage();
            });
            if (d.WaterReflection)
            {
                string q = d.ReflectionQuality ?? "medium";
                int qIdx = string.Equals(q, "low", StringComparison.OrdinalIgnoreCase) ? 0
                    : (string.Equals(q, "high", StringComparison.OrdinalIgnoreCase) ? 2 : 1);
                AddPillGroupRow(visualCard, "倒影画质", new string[] { "低 · 极省电", "中 · 柔波", "高 · 丝滑水波" }, qIdx, delegate(int idx)
                {
                    string qk = (idx == 0) ? "low" : ((idx == 2) ? "high" : "medium");
                    dockWin.ApplyReflectionSettings(true, qk);
                });
            }

            StackPanel desktopCard = AddCard("快捷方式收纳与管理工具");
            if (dockWin == _host.DockWin)
            {
                AddToggleRow(desktopCard, "启动自动收纳桌面图标，退出原位还原", "保持桌面清爽，完全退出软件后按精确原位还原并自动刷新图标缓存（若桌面开了自动排列将自动关闭）", d.AutoCollectAndRestoreDesktop, delegate(bool v)
                {
                    d.AutoCollectAndRestoreDesktop = v;
                    _host.SyncWatchdogState();
                    AppDataStore.Save(_host.Config);
                });
                AddToggleRow(desktopCard, L.T("watchdog_title"), L.T("watchdog_desc"), d.WatchdogRestoreOnKill, delegate(bool v)
                {
                    d.WatchdogRestoreOnKill = v;
                    _host.SyncWatchdogState();
                    AppDataStore.Save(_host.Config);
                });
            }

            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            Button orderBtn = CreateActionButton("📋 管理此传送带图标排序...", true);
            orderBtn.Margin = new Thickness(0, 0, 8, 8);
            orderBtn.Click += delegate { dockWin.OpenOrderManager(); };
            actions.Children.Add(orderBtn);

            Button wizardBtn = CreateActionButton("📥 桌面快捷方式导入向导...", false);
            wizardBtn.Margin = new Thickness(0, 0, 8, 8);
            wizardBtn.Click += delegate { _host.RunDesktopShortcutImportWizard(false); };
            actions.Children.Add(wizardBtn);

            Button restoreBtn = CreateActionButton("↩ 立即还原桌面图标", false);
            restoreBtn.Margin = new Thickness(0, 0, 8, 8);
            restoreBtn.Click += delegate { _host.RestoreAllHiddenDesktopShortcuts(); };
            actions.Children.Add(restoreBtn);

            Button pinLayoutBtn = CreateActionButton(L.T("layout_capture_btn"), false);
            pinLayoutBtn.Margin = new Thickness(0, 0, 8, 8);
            pinLayoutBtn.Click += delegate { _host.CaptureAndPinDesktopLayoutInteractive(); };
            actions.Children.Add(pinLayoutBtn);

            Button resetDockPosBtn = CreateActionButton("⌖ 此传送带归位顶部居中", false);
            resetDockPosBtn.Margin = new Thickness(0, 0, 8, 8);
            resetDockPosBtn.Click += delegate { dockWin.ResetPositionToTopCenter(); RebuildActivePage(); };
            actions.Children.Add(resetDockPosBtn);

            desktopCard.Children.Add(actions);
        }

        // ==================== PAGE 2: FILE BOX ====================
        private void BuildFileBoxPage()
        {
            FileBoxSettings f = _host.Config.FileBox;

            StackPanel basicCard = AddCard("收纳箱显示与侧边栏抽屉");
            AddToggleRow(basicCard, "显示文件收纳箱", "集中管理桌面普通文件与文件夹（不混淆应用快捷方式）", f.Visible, delegate(bool v)
            {
                _host.SetFileBoxVisible(v);
            });

            bool isRight = !string.Equals(f.SidebarSide, "left", StringComparison.OrdinalIgnoreCase);
            int modeIdx = !f.SidebarMode ? 0 : (isRight ? 1 : 2);
            AddPillGroupRow(basicCard, "显示模式", new string[] { "桌面独立卡片", "右侧边栏抽屉", "左侧边栏抽屉" }, modeIdx, delegate(int idx)
            {
                if (_host.BoxWin != null)
                {
                    if (idx == 0) _host.BoxWin.SetSidebarMode(false, f.SidebarSide, false);
                    else if (idx == 1) _host.BoxWin.SetSidebarMode(true, "right", true);
                    else _host.BoxWin.SetSidebarMode(true, "left", true);
                }
                RebuildActivePage();
            });

            AddPillGroupRow(basicCard, "窗口层级", new string[] { "固定在桌面底层", "始终悬浮置顶" }, f.PinToDesktop ? 0 : 1, delegate(int idx)
            {
                f.PinToDesktop = (idx == 0);
                AppDataStore.Save(_host.Config);
                if (_host.BoxWin != null) _host.BoxWin.ApplyPinMode();
            });
            AddToggleRow(basicCard, "锁定卡片位置", "桌面卡片模式下防止误拖动", f.Locked, delegate(bool v)
            {
                if (_host.BoxWin != null) _host.BoxWin.SetLocked(v);
            });

            StackPanel sortCard = AddCard("文件排序与快捷目录");
            string[] sortKeys = new string[] { "folders_recent", "name_asc", "size_desc", "type" };
            int sIdx = 0;
            for (int i = 0; i < sortKeys.Length; i++) if (string.Equals(f.SortMode, sortKeys[i], StringComparison.OrdinalIgnoreCase)) { sIdx = i; break; }
            AddPillGroupRow(sortCard, "排序规则", new string[] { "文件夹优先·最新修改", "按名称 A→Z", "按体积从大到小", "按文件类型" }, sIdx, delegate(int idx)
            {
                if (_host.BoxWin != null) _host.BoxWin.SetSortMode(sortKeys[idx]);
            });

            TextBlock pathLbl = new TextBlock
            {
                Text = "收纳目录：" + (f.StoragePath ?? ""),
                FontSize = 11.5,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 8)
            };
            sortCard.Children.Add(pathLbl);

            WrapPanel actions = new WrapPanel();
            Button openDirBtn = CreateActionButton("📁 打开收纳箱所在文件夹", true);
            openDirBtn.Margin = new Thickness(0, 0, 8, 6);
            openDirBtn.Click += delegate
            {
                try
                {
                    AppDataStore.EnsureDirectory(f.StoragePath);
                    Process.Start("explorer.exe", f.StoragePath);
                }
                catch { }
            };
            actions.Children.Add(openDirBtn);

            Button snapBtn = CreateActionButton("⌖ 归位到右上角", false);
            snapBtn.Margin = new Thickness(0, 0, 8, 6);
            snapBtn.Click += delegate { if (_host.BoxWin != null) _host.BoxWin.SnapToTopRight(); RebuildActivePage(); };
            actions.Children.Add(snapBtn);
            sortCard.Children.Add(actions);
        }

        // ==================== PAGE 3: FESTIVALS & FUN ====================
        private void BuildFestivalPage()
        {
            if (_host.Config.Festival == null) _host.Config.Festival = FestivalSettings.CreateDefault();
            FestivalSettings fest = _host.Config.Festival;

            StackPanel ctrlCard = AddCard("节日氛围总控（独立配色 · 跟随全局透明度）");
            AddToggleRow(ctrlCard, "开启节日 / 趣味主题系统", "启用跨边框立体装饰、粒子动画与专属节日气氛", fest.Enabled, delegate(bool v)
            {
                _host.UpdateFestivalSettings(v, fest.Mode);
                RebuildActivePage();
            });

            string[] regionKeys = new string[] { "auto", "CN", "TW", "JP", "KR", "US" };
            string[] regionNames = new string[] { "自动识别", "中国大陆", "中国港澳台", "日本", "韩国", "欧美通用" };
            int rIdx = 0;
            for (int i = 0; i < regionKeys.Length; i++)
                if (string.Equals(fest.RegionOverride, regionKeys[i], StringComparison.OrdinalIgnoreCase)) { rIdx = i; break; }
            AddPillGroupRow(ctrlCard, "日期与地区规则", regionNames, rIdx, delegate(int idx)
            {
                _host.UpdateFestivalRegion(regionKeys[idx]);
                RebuildActivePage();
            });

            // All 9 themes + Auto card grid
            StackPanel themeCard = AddCard("选择节日与趣味主题（点击即刻切换）");
            WrapPanel grid = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };

            string[,] items = new string[,]
            {
                { "auto",            "✨ 智能日历自动切换",  "" },
                { "christmas",       "圣诞节 · 积雪雪人树",  "GlassDesk.fest.xmas_snowman.png" },
                { "spring_festival", "春节 · 宫灯祥龙春联",  "GlassDesk.fest.sf_lantern.png" },
                { "new_year",        "元旦 · 礼花星芒气球",  "GlassDesk.fest.ny_popper.png" },
                { "valentine",       "情人节 · 爱心玫瑰花",  "GlassDesk.fest.val_heart.png" },
                { "sakura",          "樱花季 · 樱枝风铃",    "GlassDesk.fest.sakura_flower.png" },
                { "mid_autumn",      "中秋节 · 满月玉兔",    "GlassDesk.fest.ma_rabbit.png" },
                { "halloween",       "万圣节 · 南瓜幽灵蝠",  "GlassDesk.fest.hw_pumpkin.png" },
                { "naiwa",           "雷霆奶蛙 · 互动原声",  "GlassDesk.naiwa_cut_heart.png" },
                { "minecraft",       "我的世界 · 立体像素",  "GlassDesk.fest.mc_creeper.png" }
            };

            for (int i = 0; i < items.GetLength(0); i++)
            {
                string key = items[i, 0];
                string label = items[i, 1];
                string spriteRes = items[i, 2];
                bool isSel = fest.Enabled && string.Equals(fest.Mode, key, StringComparison.OrdinalIgnoreCase);

                Border tile = new Border
                {
                    Width = 166,
                    Height = 52,
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = isSel ? AccentSoftBg : BgWindow,
                    BorderBrush = isSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(isSel ? 1.8 : 1.0)
                };
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (!string.IsNullOrEmpty(spriteRes))
                {
                    BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(spriteRes);
                    if (bmp != null)
                    {
                        System.Windows.Controls.Image im = new System.Windows.Controls.Image
                        {
                            Source = bmp,
                            Width = 28,
                            Height = 28,
                            Stretch = Stretch.Uniform,
                            Margin = new Thickness(0, 0, 8, 0)
                        };
                        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                        sp.Children.Add(im);
                    }
                }
                sp.Children.Add(new TextBlock
                {
                    Text = label,
                    FontSize = 12,
                    FontFamily = UiFont,
                    Foreground = isSel ? AccentBrush : TextPrimary,
                    FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap
                });
                tile.Child = sp;
                tile.MouseLeftButtonUp += delegate
                {
                    _host.UpdateFestivalSettings(true, key);
                    RebuildActivePage();
                };
                grid.Children.Add(tile);
            }
            themeCard.Children.Add(grid);

            // Naiwa 8-clip soundboard
            StackPanel audioCard = AddCard("🐸 雷霆奶蛙 · 8 款原声大笑音效包试听");
            Button rndBtn = CreateActionButton("⚡ 随机触发雷霆奶蛙暴笑！", true);
            rndBtn.Margin = new Thickness(0, 0, 0, 8);
            rndBtn.Click += delegate { NaiwaAudioPlayer.PlayThunderLaugh(); };
            audioCard.Children.Add(rndBtn);

            WrapPanel clipWrap = new WrapPanel();
            for (int i = 0; i < NaiwaAudioPlayer.Clips.Length; i++)
            {
                int clipIdx = i;
                Button cb = CreateActionButton("▶ " + NaiwaAudioPlayer.Clips[i].Label, false);
                cb.Margin = new Thickness(0, 0, 6, 6);
                cb.Click += delegate { NaiwaAudioPlayer.PlayClipByIndex(clipIdx); };
                clipWrap.Children.Add(cb);
            }
            audioCard.Children.Add(clipWrap);
        }

        // ==================== PAGE 4: GENERAL, PERFORMANCE & AUTO-UPDATE ====================
        private void BuildGeneralPage()
        {
            if (_host.Config.Performance == null) _host.Config.Performance = PerformanceSettings.CreateDefault();
            if (_host.Config.Update == null) _host.Config.Update = UpdateSettings.CreateDefault();
            PerformanceSettings perf = _host.Config.Performance;
            UpdateSettings upd = _host.Config.Update;

            // Card 1: Performance & Frame Rate Limit (30 ~ 240 fps + Unlimited)
            StackPanel perfCard = AddCard(L.T("perf_card_title"));
            BuildFpsControl(perfCard, perf);
            AddToggleRow(
                perfCard,
                L.T("perf_smooth_title"),
                L.T("perf_smooth_desc"),
                perf.SmoothMode,
                delegate(bool v)
                {
                    _host.UpdatePerformanceSettings(perf.TargetFps, v, true);
                });

            // Card 2: Automatic Update (GitHub Releases + mirror fallback)
            StackPanel updCard = AddCard(L.T("upd_card_title"));
            AddToggleRow(
                updCard,
                L.T("upd_auto_title"),
                L.T("upd_auto_desc"),
                upd.AutoUpdateEnabled,
                delegate(bool v)
                {
                    _host.UpdateAutoUpdateSettings(v, upd.CheckIntervalHours, upd.UseMirrorFallback);
                });

            int[] intVals = new int[] { 24, 48, 168 };
            int curIntIdx = 0;
            if (upd.CheckIntervalHours >= 120) curIntIdx = 2;
            else if (upd.CheckIntervalHours >= 36) curIntIdx = 1;
            AddPillGroupRow(
                updCard,
                L.T("upd_interval_label"),
                new string[] { L.T("upd_int_24"), L.T("upd_int_48"), L.T("upd_int_168") },
                curIntIdx,
                delegate(int idx)
                {
                    _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, intVals[idx], upd.UseMirrorFallback);
                });

            AddToggleRow(
                updCard,
                L.T("upd_mirror_title"),
                L.T("upd_mirror_desc"),
                upd.UseMirrorFallback,
                delegate(bool v)
                {
                    _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, upd.CheckIntervalHours, v);
                });

            _updMetaText = new TextBlock
            {
                FontSize = 11.5,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                Margin = new Thickness(0, 4, 0, 4)
            };
            updCard.Children.Add(_updMetaText);

            _updStatusText = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                FontFamily = UiFont,
                Foreground = AccentBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            updCard.Children.Add(_updStatusText);

            _updCheckBtn = CreateActionButton(L.T("upd_btn_check"), true);
            _updCheckBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _updCheckBtn.Margin = new Thickness(0, 2, 0, 0);
            _updCheckBtn.Click += delegate
            {
                if (_host.Updater != null) _host.Updater.CheckNowAsync(true);
                RefreshUpdaterControls();
            };
            updCard.Children.Add(_updCheckBtn);
            RefreshUpdaterControls();

            // Card 3: Language
            StackPanel langCard = AddCard("界面语言（实时切换全部菜单与窗口）");
            WrapPanel langGrid = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            for (int i = 0; i < L.Languages.Length; i++)
            {
                LanguageDef ld = L.Languages[i];
                bool isSel = string.Equals(L.CurrentLanguage, ld.Code, StringComparison.OrdinalIgnoreCase);
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 7, 12, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = isSel ? AccentBrush : BgWindow,
                    BorderBrush = isSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(1)
                };
                chip.Child = new TextBlock
                {
                    Text = ld.NativeName,
                    FontSize = 12,
                    FontFamily = UiFont,
                    Foreground = isSel ? MediaBrushes.White : TextPrimary,
                    FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Normal
                };
                string code = ld.Code;
                chip.MouseLeftButtonUp += delegate
                {
                    _host.ChangeLanguage(code);
                    RefreshFromExternalChange();
                };
                langGrid.Children.Add(chip);
            }
            langCard.Children.Add(langGrid);

            StackPanel sysCard = AddCard("系统启动与重置维护");
            AddToggleRow(sysCard, "开机自动启动琉璃桌面", "写入当前用户启动项，登录桌面后静默加载小组件", StartupHelper.IsEnabled(), delegate(bool v)
            {
                StartupHelper.SetEnabled(v);
            });

            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Button resetPosBtn = CreateActionButton("⌖ 全部组件重置默认位置", false);
            resetPosBtn.Margin = new Thickness(0, 0, 8, 6);
            resetPosBtn.Click += delegate { _host.ResetAllPositions(); };
            actions.Children.Add(resetPosBtn);

            Button resetDefBtn = CreateActionButton("↺ " + L.T("settings_reset_defaults"), false);
            resetDefBtn.Margin = new Thickness(0, 0, 8, 6);
            resetDefBtn.Click += delegate
            {
                if (MessageBox.Show("确定将外观颜色、透明度、描边、节日及显示偏好恢复为默认值吗？（不会删除你收纳的文件和应用图标）", "恢复默认配置", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _host.ResetPreferencesToDefaults();
                    RefreshFromExternalChange();
                }
            };
            actions.Children.Add(resetDefBtn);
            sysCard.Children.Add(actions);
        }

        private void BuildFpsControl(StackPanel parent, PerformanceSettings perf)
        {
            const int UnlimitedSliderVal = 250;
            int initSliderVal = (perf.TargetFps <= 0) ? UnlimitedSliderVal : Math.Max(30, Math.Min(240, perf.TargetFps));

            StackPanel block = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock
            {
                Text = L.T("perf_fps_label"),
                FontSize = 12.5,
                FontFamily = UiFont,
                Foreground = TextPrimary
            });

            TextBlock valText = new TextBlock
            {
                Text = (perf.TargetFps <= 0) ? L.T("perf_fps_unlimited_long") : (perf.TargetFps + " fps"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush
            };
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = 30,
                Maximum = UnlimitedSliderVal,
                Value = initSliderVal,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 0, 0, 7)
            };

            int[] presetVals = new int[] { 30, 60, 90, 120, 144, 240, 0 };
            Border[] chips = new Border[presetVals.Length];
            TextBlock[] chipLabels = new TextBlock[presetVals.Length];

            Action<int> syncChipHighlights = delegate(int activeFps)
            {
                for (int i = 0; i < presetVals.Length; i++)
                {
                    bool sel = (presetVals[i] == activeFps);
                    chips[i].Background = sel ? AccentBrush : BgWindow;
                    chips[i].BorderBrush = sel ? AccentBrush : BorderSubtle;
                    chipLabels[i].Foreground = sel ? MediaBrushes.White : TextPrimary;
                    chipLabels[i].FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
                }
            };

            WrapPanel pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            for (int i = 0; i < presetVals.Length; i++)
            {
                int pv = presetVals[i];
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 6, 4),
                    Background = BgWindow,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                TextBlock ct = new TextBlock
                {
                    Text = (pv <= 0) ? L.T("perf_fps_unlimited") : (pv + " fps"),
                    FontSize = 11.2,
                    FontFamily = UiFont,
                    Foreground = TextPrimary
                };
                chip.Child = ct;
                chip.MouseLeftButtonUp += delegate
                {
                    slider.Value = (pv <= 0) ? UnlimitedSliderVal : pv;
                };
                chips[i] = chip;
                chipLabels[i] = ct;
                pills.Children.Add(chip);
            }
            syncChipHighlights(perf.TargetFps);

            slider.ValueChanged += delegate
            {
                int raw = (int)Math.Round(slider.Value);
                // Any drag into top snap zone (>240) activates Unlimited mode (TargetFps = 0)
                int effectiveFps = (raw > 240) ? 0 : Math.Max(30, raw);
                valText.Text = (effectiveFps <= 0) ? L.T("perf_fps_unlimited_long") : (effectiveFps + " fps");
                syncChipHighlights(effectiveFps);
                ScheduleSliderUpdate(
                    delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, true); },
                    delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, true); });
            };

            block.Children.Add(slider);
            block.Children.Add(pills);
            block.Children.Add(new TextBlock
            {
                Text = L.T("perf_fps_desc"),
                FontSize = 11,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            });
            parent.Children.Add(block);
        }

        // ==================== REUSABLE FLUENT UI BUILDERS ====================

        private StackPanel AddCard(string title)
        {
            Border card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 14)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextPrimary,
                Margin = new Thickness(0, 0, 0, 10)
            });
            card.Child = sp;
            _contentHost.Children.Add(card);
            return sp;
        }

        private void AddToggleRow(StackPanel parent, string label, string desc, bool initial, Action<bool> onChanged)
        {
            Grid row = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(new TextBlock { Text = label, FontSize = 12.5, FontFamily = UiFont, Foreground = TextPrimary });
            if (!string.IsNullOrEmpty(desc))
            {
                left.Children.Add(new TextBlock { Text = desc, FontSize = 11, FontFamily = UiFont, Foreground = TextSecondary, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            }
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            bool state = initial;
            Border track = new Border
            {
                Width = 44, Height = 24, CornerRadius = new CornerRadius(12),
                Background = state ? AccentBrush : ToggleOffBg,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            Border thumb = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
                Background = MediaBrushes.White,
                HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0)
            };
            track.Child = thumb;
            track.MouseLeftButtonUp += delegate
            {
                state = !state;
                track.Background = state ? AccentBrush : ToggleOffBg;
                thumb.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                onChanged(state);
            };
            Grid.SetColumn(track, 1);
            row.Children.Add(track);
            parent.Children.Add(row);
        }

        private void AddPillGroupRow(StackPanel parent, string label, string[] options, int selectedIdx, Action<int> onSelected)
        {
            StackPanel block = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            block.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                FontFamily = UiFont,
                Foreground = TextPrimary,
                Margin = new Thickness(0, 0, 0, 6)
            });

            WrapPanel wrap = new WrapPanel();
            Border[] pills = new Border[options.Length];
            TextBlock[] texts = new TextBlock[options.Length];
            int cur = selectedIdx;

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                bool active = (i == cur);
                Border b = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, 7, 6),
                    Cursor = Cursors.Hand,
                    Background = active ? AccentBrush : BgWindow,
                    BorderBrush = active ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(1)
                };
                TextBlock t = new TextBlock
                {
                    Text = options[i],
                    FontSize = 12,
                    FontFamily = UiFont,
                    Foreground = active ? MediaBrushes.White : TextPrimary,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                };
                b.Child = t;
                b.MouseLeftButtonUp += delegate
                {
                    cur = idx;
                    for (int k = 0; k < pills.Length; k++)
                    {
                        bool sel = (k == cur);
                        pills[k].Background = sel ? AccentBrush : BgWindow;
                        pills[k].BorderBrush = sel ? AccentBrush : BorderSubtle;
                        texts[k].Foreground = sel ? MediaBrushes.White : TextPrimary;
                        texts[k].FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                    onSelected(idx);
                };
                pills[i] = b;
                texts[i] = t;
                wrap.Children.Add(b);
            }
            block.Children.Add(wrap);
            parent.Children.Add(block);
        }

        private void AddLiveSliderWithPills(
            StackPanel parent,
            string label,
            int minVal,
            int maxVal,
            int initVal,
            string unit,
            int[] quickValues,
            Action<int> onChanged)
        {
            AddLiveSliderWithPills(parent, label, minVal, maxVal, initVal, unit, quickValues, onChanged, onChanged);
        }

        private void AddLiveSliderWithPills(
            StackPanel parent,
            string label,
            int minVal,
            int maxVal,
            int initVal,
            string unit,
            int[] quickValues,
            Action<int> onDraftChanged,
            Action<int> onCommitFinal)
        {
            StackPanel block = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock { Text = label, FontSize = 12.5, FontFamily = UiFont, Foreground = TextPrimary });

            TextBlock valText = new TextBlock
            {
                Text = initVal + unit,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush
            };
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = minVal,
                Maximum = maxVal,
                Value = Math.Max(minVal, Math.Min(maxVal, initVal)),
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 0, 0, 6)
            };
            bool suppressCoalesce = false;
            slider.ValueChanged += delegate
            {
                int v = (int)Math.Round(slider.Value);
                valText.Text = v + unit;
                if (suppressCoalesce)
                {
                    if (onCommitFinal != null) onCommitFinal(v);
                    return;
                }
                ScheduleSliderUpdate(
                    delegate { if (onDraftChanged != null) onDraftChanged(v); },
                    delegate { if (onCommitFinal != null) onCommitFinal(v); });
            };
            slider.PreviewMouseLeftButtonUp += delegate
            {
                if (_pendingSliderCommit != null)
                {
                    if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
                    FlushPendingSliderCommit();
                }
            };
            block.Children.Add(slider);

            if (quickValues != null && quickValues.Length > 0)
            {
                WrapPanel pills = new WrapPanel();
                for (int i = 0; i < quickValues.Length; i++)
                {
                    int qv = quickValues[i];
                    Border chip = new Border
                    {
                        CornerRadius = new CornerRadius(10),
                        Padding = new Thickness(9, 3, 9, 3),
                        Margin = new Thickness(0, 0, 6, 4),
                        Background = BgWindow,
                        BorderBrush = BorderSubtle,
                        BorderThickness = new Thickness(1),
                        Cursor = Cursors.Hand
                    };
                    chip.Child = new TextBlock { Text = qv + unit, FontSize = 11, FontFamily = UiFont, Foreground = TextPrimary };
                    chip.MouseLeftButtonUp += delegate
                    {
                        suppressCoalesce = true;
                        try
                        {
                            if ((int)Math.Round(slider.Value) == qv)
                            {
                                if (onCommitFinal != null) onCommitFinal(qv);
                            }
                            else
                            {
                                slider.Value = qv;
                            }
                        }
                        finally
                        {
                            suppressCoalesce = false;
                        }
                    };
                    pills.Children.Add(chip);
                }
                block.Children.Add(pills);
            }

            parent.Children.Add(block);
        }

        private Button CreateActionButton(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                Padding = new Thickness(13, 6, 13, 6),
                FontSize = 12,
                FontFamily = UiFont,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Background = primary ? AccentBrush : BgWindow,
                Foreground = primary ? MediaBrushes.White : TextPrimary,
                BorderBrush = primary ? AccentBrush : BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
        }
    }
}
