using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    /// <summary>
    /// Group E2: Streamlined 3-step skippable First-Run Wizard (Style -> Desktop Shortcuts -> Taskbar Sync).
    /// Uses DesignTokens (G3 readable panel, Light/Dark/HighContrast), preserves 1-click access to the full 7-step
    /// SetupWizardWindow for power users needing custom install directories or per-item shortcut selection.
    /// </summary>
    public sealed class QuickFirstRunWizardWindow : Window
    {
        private readonly GlassDeskConfig _cfg;
        private readonly UiPalette _pal;
        private int _step = 0; // 0 = Style, 1 = Shortcuts, 2 = Taskbar Sync

        private string _selectedStyle = "liquid"; // "liquid" | "frosted" | "starry" | "skip_preset"
        private string _shortcutMode = "keep";    // "keep" | "move" | "none"
        private bool _autoCollectFuture = false;
        private bool _syncTaskbar = false;        // Default OFF per explicit-consent policy
        private bool _styleSkipped = false;
        private bool _shortcutsSkipped = false;
        private bool _taskbarSkipped = false;

        private Border[] _stepDots;
        private TextBlock _stepTitleText;
        private TextBlock _stepDescText;
        private StackPanel _bodyHost;
        private Button _backBtn;
        private Button _skipBtn;
        private Button _nextBtn;

        public bool CompletedSuccessfully { get; private set; }
        public bool RequestedFullWizard { get; private set; }
        public string SelectedStyle { get { return _selectedStyle; } }
        public string SelectedShortcutMode { get { return _shortcutMode; } }
        public bool SelectedSyncTaskbar { get { return _syncTaskbar; } }

        public QuickFirstRunWizardWindow(GlassDeskConfig cfg)
        {
            _cfg = cfg ?? GlassDeskConfig.CreateDefault();
            _pal = DesignTokens.GetCurrentUiPalette();

            Title = L.T("wiz3_title");
            Width = 680;
            Height = 520;
            MinWidth = 620;
            MinHeight = 460;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = _pal.SurfaceAlt;
            FontFamily = L.GetUiFontFamily();
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Topmost = true;

            BuildShell();
            RenderStep();
        }

        private void BuildShell()
        {
            DockPanel root = new DockPanel { LastChildFill = true };

            // Header with 3-step progress indicator
            Border header = new Border
            {
                Background = _pal.Surface,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(DesignTokens.Space6, DesignTokens.Space4, DesignTokens.Space6, DesignTokens.Space4)
            };
            StackPanel hsp = new StackPanel();
            StackPanel dotsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, DesignTokens.Space3) };
            _stepDots = new Border[3];
            for (int i = 0; i < 3; i++)
            {
                Border d = new Border
                {
                    Height = 6,
                    Width = 44,
                    CornerRadius = new CornerRadius(3),
                    Margin = new Thickness(0, 0, 8, 0),
                    Background = _pal.Border
                };
                _stepDots[i] = d;
                dotsRow.Children.Add(d);
            }
            hsp.Children.Add(dotsRow);

            _stepTitleText = new TextBlock
            {
                FontSize = DesignTokens.FontDisplay,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                Foreground = _pal.Text,
                TextWrapping = TextWrapping.Wrap
            };
            _stepDescText = new TextBlock
            {
                FontSize = DesignTokens.FontBody,
                FontFamily = L.GetUiFontFamily(),
                Foreground = _pal.TextSub,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            hsp.Children.Add(_stepTitleText);
            hsp.Children.Add(_stepDescText);
            header.Child = hsp;
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Footer: Back | Skip | Next/Finish
            Border footer = new Border
            {
                Background = _pal.Footer,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(DesignTokens.Space6, DesignTokens.Space3, DesignTokens.Space6, DesignTokens.Space3)
            };
            Grid fg = new Grid();
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _backBtn = MakeButton(L.T("setup_btn_back"), false);
            _backBtn.Click += delegate
            {
                if (_step > 0) { _step--; RenderStep(); }
            };
            Grid.SetColumn(_backBtn, 0);
            fg.Children.Add(_backBtn);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _skipBtn = MakeButton(L.T("wiz3_skip_btn"), false);
            _skipBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, 0);
            _skipBtn.Click += delegate
            {
                if (_step == 0)
                {
                    _styleSkipped = true;
                    _selectedStyle = "skip_preset";
                }
                else if (_step == 1)
                {
                    _shortcutsSkipped = true;
                    _shortcutMode = "none";
                }
                else if (_step == 2)
                {
                    _taskbarSkipped = true;
                }
                AdvanceOrFinish();
            };
            rightBtns.Children.Add(_skipBtn);

            _nextBtn = MakeButton(L.T("setup_btn_next"), true);
            _nextBtn.Click += delegate { AdvanceOrFinish(); };
            rightBtns.Children.Add(_nextBtn);
            Grid.SetColumn(rightBtns, 2);
            fg.Children.Add(rightBtns);
            footer.Child = fg;
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            _bodyHost = new StackPanel { Margin = new Thickness(DesignTokens.Space6, DesignTokens.Space4, DesignTokens.Space6, DesignTokens.Space4) };
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _bodyHost
            };
            root.Children.Add(sv);
            Content = root;
        }

        private void RenderStep()
        {
            for (int i = 0; i < _stepDots.Length; i++)
            {
                _stepDots[i].Background = (i <= _step) ? _pal.Accent : _pal.Border;
            }
            _backBtn.Visibility = (_step > 0) ? Visibility.Visible : Visibility.Collapsed;
            _nextBtn.Content = (_step == 2) ? L.T("wiz3_finish_btn") : L.T("setup_btn_next");
            _bodyHost.Children.Clear();

            if (_step == 0)
            {
                _stepTitleText.Text = L.T("wiz3_step1_title");
                _stepDescText.Text = L.T("wiz3_step1_desc");
                BuildStep1StyleCards();
            }
            else if (_step == 1)
            {
                _stepTitleText.Text = L.T("wiz3_step2_title");
                _stepDescText.Text = L.T("wiz3_step2_desc");
                BuildStep2Shortcuts();
            }
            else
            {
                _stepTitleText.Text = L.T("wiz3_step3_title");
                _stepDescText.Text = L.T("wiz3_step3_desc");
                BuildStep3Taskbar();
            }
        }

        private void BuildStep1StyleCards()
        {
            UniformGrid grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 6, 0, 8) };
            string[,] specs = new string[,]
            {
                { "liquid",  L.T("wiz3_style_liquid_title"),  L.T("wiz3_style_liquid_desc"),  "#5B5BD6", "#E8EEFF" },
                { "frosted", L.T("wiz3_style_frosted_title"), L.T("wiz3_style_frosted_desc"), "#3E6AE1", "#DCE4F5" },
                { "starry",  L.T("wiz3_style_starry_title"),  L.T("wiz3_style_starry_desc"),  "#704EE0", "#211B40" }
            };
            for (int i = 0; i < 3; i++)
            {
                string key = specs[i, 0];
                string title = specs[i, 1];
                string desc = specs[i, 2];
                bool sel = string.Equals(_selectedStyle, key, StringComparison.OrdinalIgnoreCase);

                Border card = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusCard),
                    Padding = new Thickness(DesignTokens.Space3),
                    Margin = new Thickness(DesignTokens.Space1),
                    Background = sel ? _pal.AccentSoft : _pal.Surface,
                    BorderBrush = sel ? _pal.Accent : _pal.Border,
                    BorderThickness = new Thickness(2),
                    Cursor = Cursors.Hand
                };
                StackPanel sp = new StackPanel();
                // Mini visual preview strip
                Border prev = new Border
                {
                    Height = 76,
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Margin = new Thickness(0, 0, 0, DesignTokens.Space3),
                    Background = BuildStylePreviewBrush(key)
                };
                Border miniDock = new Border
                {
                    Width = 112,
                    Height = 24,
                    CornerRadius = new CornerRadius(12),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = (key == "starry")
                        ? DesignTokens.FrozenBrush(MediaColor.FromArgb(170, 38, 28, 72))
                        : ((key == "frosted")
                            ? DesignTokens.FrozenBrush(MediaColor.FromArgb(165, 240, 244, 255))
                            : DesignTokens.FrozenBrush(MediaColor.FromArgb(90, 255, 255, 255))),
                    BorderBrush = DesignTokens.FrozenBrush(MediaColor.FromArgb(170, 255, 255, 255)),
                    BorderThickness = new Thickness(1)
                };
                prev.Child = miniDock;
                sp.Children.Add(prev);

                sp.Children.Add(new TextBlock
                {
                    Text = title,
                    FontSize = DesignTokens.FontLabel,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = sel ? _pal.Accent : _pal.Text
                });
                sp.Children.Add(new TextBlock
                {
                    Text = desc,
                    FontSize = DesignTokens.FontCaption,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = _pal.TextSub,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                card.Child = sp;

                RadioButton rb = new RadioButton
                {
                    GroupName = "Wiz3StyleGroup",
                    IsChecked = sel,
                    Content = card,
                    Template = BareRadioTemplate(),
                    FocusVisualStyle = null
                };
                AutomationProperties.SetName(rb, title);
                rb.Checked += delegate { _styleSkipped = false; _selectedStyle = key; RenderStep(); };
                grid.Children.Add(rb);
            }
            _bodyHost.Children.Add(grid);
        }

        private void BuildStep2Shortcuts()
        {
            // Explicit safety assurance banner
            Border banner = new Border
            {
                Background = _pal.LiveBg,
                BorderBrush = _pal.LiveBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                Margin = new Thickness(0, 0, 0, DesignTokens.Space3)
            };
            banner.Child = new TextBlock
            {
                Text = L.T("wiz3_step2_assurance"),
                FontSize = DesignTokens.FontCaption,
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily(),
                Foreground = _pal.LiveText,
                TextWrapping = TextWrapping.Wrap
            };
            _bodyHost.Children.Add(banner);

            string[,] modes = new string[,]
            {
                { "keep", L.T("setup_s2_keep"), L.T("setup_s2_keep_desc") },
                { "move", L.T("setup_s2_move"), L.T("setup_s2_move_desc") },
                { "none", L.T("setup_s2_none"), L.T("setup_s2_none_desc") }
            };
            for (int i = 0; i < 3; i++)
            {
                string mk = modes[i, 0];
                string mt = modes[i, 1];
                string md = modes[i, 2];
                bool sel = string.Equals(_shortcutMode, mk, StringComparison.OrdinalIgnoreCase);
                Border opt = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                    Margin = new Thickness(0, 0, 0, DesignTokens.Space2),
                    Background = sel ? _pal.AccentSoft : _pal.Surface,
                    BorderBrush = sel ? _pal.Accent : _pal.Border,
                    BorderThickness = new Thickness(sel ? 2 : 1),
                    Cursor = Cursors.Hand
                };
                StackPanel sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = mt,
                    FontSize = DesignTokens.FontLabel,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = sel ? _pal.Accent : _pal.Text
                });
                sp.Children.Add(new TextBlock
                {
                    Text = md,
                    FontSize = DesignTokens.FontCaption,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = _pal.TextSub,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                opt.Child = sp;

                RadioButton rb = new RadioButton
                {
                    GroupName = "Wiz3ShortcutMode",
                    IsChecked = sel,
                    Content = opt,
                    Template = BareRadioTemplate(),
                    FocusVisualStyle = null
                };
                AutomationProperties.SetName(rb, mt);
                rb.Checked += delegate { _shortcutsSkipped = false; _shortcutMode = mk; RenderStep(); };
                _bodyHost.Children.Add(rb);
            }

            CheckBox autoChk = new CheckBox
            {
                IsChecked = _autoCollectFuture,
                Margin = new Thickness(2, DesignTokens.Space2, 0, 0),
                Content = new TextBlock
                {
                    Text = L.T("setup_s2_autocollect"),
                    FontSize = DesignTokens.FontBody,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = _pal.Text,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            autoChk.Checked += delegate { _autoCollectFuture = true; };
            autoChk.Unchecked += delegate { _autoCollectFuture = false; };
            _bodyHost.Children.Add(autoChk);
        }

        private void BuildStep3Taskbar()
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(DesignTokens.RadiusCard),
                Padding = new Thickness(DesignTokens.Space4),
                Background = _pal.Surface,
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 4, 0, DesignTokens.Space4)
            };
            CheckBox tbChk = new CheckBox
            {
                IsChecked = _syncTaskbar,
                VerticalContentAlignment = VerticalAlignment.Top,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Text = L.T("wiz3_tb_title"),
                            FontSize = DesignTokens.FontLabel,
                            FontWeight = FontWeights.SemiBold,
                            FontFamily = L.GetUiFontFamily(),
                            Foreground = _pal.Text,
                            TextWrapping = TextWrapping.Wrap
                        },
                        new TextBlock
                        {
                            Text = L.T("wiz3_tb_desc"),
                            FontSize = DesignTokens.FontCaption,
                            FontFamily = L.GetUiFontFamily(),
                            Foreground = _pal.TextSub,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 4, 0, 0)
                        }
                    }
                }
            };
            tbChk.Checked += delegate { _taskbarSkipped = false; _syncTaskbar = true; };
            tbChk.Unchecked += delegate { _taskbarSkipped = false; _syncTaskbar = false; };
            card.Child = tbChk;
            _bodyHost.Children.Add(card);

            // Power-user link to full 7-step SetupWizardWindow (custom install dir / per-item checklist / perf tier)
            TextBlock linkTb = new TextBlock
            {
                FontSize = DesignTokens.FontCaption,
                FontFamily = L.GetUiFontFamily(),
                Foreground = _pal.TextSub,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, DesignTokens.Space2, 0, 0)
            };
            Hyperlink hl = new Hyperlink(new Run(L.T("wiz3_full_opts_link"))) { Foreground = _pal.Accent };
            hl.Click += delegate
            {
                RequestedFullWizard = true;
                DialogResult = false;
                Close();
            };
            linkTb.Inlines.Add(hl);
            _bodyHost.Children.Add(linkTb);
        }

        private void AdvanceOrFinish()
        {
            if (_step < 2)
            {
                _step++;
                RenderStep();
                return;
            }
            if (_styleSkipped && _shortcutsSkipped && _taskbarSkipped)
            {
                ApplySkippedDefaultPreset(_cfg);
                AppDataStore.Save(_cfg);
            }
            else
            {
                ApplyChoicesToConfig(_cfg, _selectedStyle, _shortcutMode, _autoCollectFuture, _taskbarSkipped ? (bool?)null : (bool?)_syncTaskbar);
            }
            CompletedSuccessfully = true;
            DialogResult = true;
            Close();
        }

        /// <summary>
        /// Applies the curated flagship default preset (BTTH Flame Lotus + dark obsidian glass,
        /// frosted 29% paged Conveyor with water reflection at 75% scale bottom-center,
        /// right-side liquid 82% FileBox, auto-hide Windows taskbar, High 120 FPS performance)
        /// whenever a first-time user skips or closes the welcome setup wizard.
        /// Never injects personal shortcuts, personal exclusions, or user-specific paths.
        /// </summary>
        public static void ApplySkippedDefaultPreset(GlassDeskConfig cfg)
        {
            if (cfg == null) return;
            if (cfg.GlobalTheme == null) cfg.GlobalTheme = ThemeSettings.CreateDefault();
            if (cfg.Festival == null) cfg.Festival = FestivalSettings.CreateDefault();
            if (cfg.Dock == null) cfg.Dock = DockSettings.CreateDefault();
            if (cfg.Docks == null || cfg.Docks.Count == 0) cfg.Docks = new List<DockSettings> { cfg.Dock };
            if (cfg.FileBox == null) cfg.FileBox = FileBoxSettings.CreateDefault();
            if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();

            // Global / Conveyor theme: BTTH Flame Lotus + obsidian dark frosted glass (29%), keeping UseCustomStyle = false so BTTH & theme switches always work!
            ThemeSettings gt = cfg.GlobalTheme;
            gt.ActiveStorePackId = "btth_flame_lotus";
            gt.ColorPreset = "obsidian_dark";
            gt.CustomHex = "#1B2839";
            gt.BorderCustomHex = "#728DA2";
            gt.BorderLaceStyle = "none";
            gt.BorderMode = "normal";
            gt.CustomOpacity = 29;
            gt.FeatherBlend = 8;
            gt.FollowSystemTheme = false;
            gt.FrostLevel = "custom";
            gt.GlassMaterial = "frosted";
            gt.SyncAll = false; // FileBox keeps independent 82% liquid glass while Conveyor stays synced to GlobalTheme & BTTH!
            gt.SyncTaskbar = true;

            DockSettings d = cfg.Dock;
            d.UseCustomStyle = false;
            d.LocalTheme = gt.Clone();
            d.CornerRadius = 25.0;
            d.HideAppNames = true;
            d.StaticPagedMode = true;
            d.LoopScrolling = false;
            d.WaterReflection = true;
            d.ReflectionQuality = "medium";
            d.AutoScaleToScreen = false;
            d.ScalePercent = 75;
            d.Width = 1185;
            d.Speed = 48.0;
            d.Direction = 1;
            d.PinToDesktop = true;
            d.Locked = false;
            d.ShowNameBadge = false;
            d.DrawerMode = false;
            d.Visible = true;
            d.WatchdogRestoreOnKill = true;
            d.AutoCollectAndRestoreDesktop = false;
            d.Left = -99999;
            d.Top = -99999;
            d.RelWorkX = 0.50;
            d.RelWorkY = 0.916;

            ThemeSettings boxTheme = gt.Clone();
            boxTheme.GlassMaterial = "liquid";
            boxTheme.CustomOpacity = 82;
            cfg.FileBox.Visible = true;
            cfg.FileBox.SidebarMode = true;
            cfg.FileBox.SidebarSide = "right";
            cfg.FileBox.SortMode = "name_asc";
            cfg.FileBox.DropActionDefault = "ask";
            cfg.FileBox.PinToDesktop = true;
            cfg.FileBox.Locked = false;
            cfg.FileBox.LocalTheme = boxTheme;

            cfg.Festival.Enabled = true;
            cfg.Festival.Mode = "btth";
            cfg.Festival.DecorScalePercent = 100;
            cfg.Festival.EasterEggsEnabled = true;
            cfg.Festival.ReducedFlashMode = false;
            cfg.Festival.RegionOverride = "auto";
            cfg.Festival.StarryPhaseOverride = "auto";
            cfg.Festival.BtthIntroSeen = false;

            cfg.PerformancePreset = "high";
            cfg.Performance.Preset = "high";
            cfg.Performance.CustomBasePreset = "high";
            cfg.Performance.TargetFps = 120;
            cfg.Performance.AudioVolumePercent = 100;
            cfg.Performance.AvoidFullscreenFocus = true;
            cfg.Performance.BatteryAutoLowPower = true;
            cfg.Performance.PauseOnLockScreen = true;
            cfg.Performance.SmoothMode = false;
            cfg.Performance.SoundMuted = false;

            cfg.SystemTaskbarMode = SystemTaskbarManager.ModeAutoHide;
            cfg.WindowGenieAnimationEnabled = true;
            cfg.StartExpandedOnBoot = true;
            cfg.Initialized = true;
        }

        /// <summary>
        /// Pure testable helper applying the 3-step wizard selections onto a GlassDeskConfig.
        /// </summary>
        public static void ApplyChoicesToConfig(
            GlassDeskConfig cfg,
            string style,
            string shortcutMode,
            bool autoCollectFuture,
            bool syncTaskbar)
        {
            ApplyChoicesToConfig(cfg, style, shortcutMode, autoCollectFuture, (bool?)syncTaskbar);
        }

        public static void ApplyChoicesToConfig(
            GlassDeskConfig cfg,
            string style,
            string shortcutMode,
            bool autoCollectFuture,
            bool? syncTaskbar)
        {
            if (cfg == null) return;
            if (cfg.GlobalTheme == null) cfg.GlobalTheme = ThemeSettings.CreateDefault();
            if (cfg.Festival == null) cfg.Festival = FestivalSettings.CreateDefault();
            if (cfg.Dock == null) cfg.Dock = DockSettings.CreateDefault();
            if (cfg.Docks == null || cfg.Docks.Count == 0) cfg.Docks = new List<DockSettings> { cfg.Dock };

            if (string.Equals(style, "skip_preset", StringComparison.OrdinalIgnoreCase))
            {
                ApplySkippedDefaultPreset(cfg);
            }
            else if (string.Equals(style, "frosted", StringComparison.OrdinalIgnoreCase))
            {
                cfg.GlobalTheme.GlassMaterial = "frosted";
                cfg.GlobalTheme.CustomOpacity = 38;
                cfg.Festival.Enabled = false;
            }
            else if (string.Equals(style, "starry", StringComparison.OrdinalIgnoreCase))
            {
                cfg.GlobalTheme.GlassMaterial = "frosted";
                cfg.Festival.Enabled = true;
                cfg.Festival.Mode = "starry";
            }
            else
            {
                cfg.GlobalTheme.GlassMaterial = "liquid";
                cfg.GlobalTheme.CustomOpacity = 27;
                cfg.Festival.Enabled = false;
            }

            if (syncTaskbar.HasValue)
            {
                cfg.GlobalTheme.SyncTaskbar = syncTaskbar.Value;
                if (cfg.Dock.LocalTheme != null) cfg.Dock.LocalTheme.SyncTaskbar = syncTaskbar.Value;
                if (cfg.FileBox != null && cfg.FileBox.LocalTheme != null) cfg.FileBox.LocalTheme.SyncTaskbar = syncTaskbar.Value;
            }
            cfg.Dock.AutoCollectAndRestoreDesktop = autoCollectFuture;

            // Optional desktop shortcut import (keep or move)
            if (string.Equals(shortcutMode, "keep", StringComparison.OrdinalIgnoreCase)
                || string.Equals(shortcutMode, "move", StringComparison.OrdinalIgnoreCase))
            {
                bool removeFromDesktop = string.Equals(shortcutMode, "move", StringComparison.OrdinalIgnoreCase);
                try
                {
                    string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    if (!string.IsNullOrEmpty(userDesktop) && Directory.Exists(userDesktop))
                    {
                        string[] files = Directory.GetFiles(userDesktop);
                        for (int i = 0; i < files.Length; i++)
                        {
                            string fp = files[i];
                            if (!DesktopLayoutManager.IsShortcutExtension(fp)) continue;
                            if (!AppDataStore.VerifyShortcutUsable(fp)) continue;
                            DockItemConfig item = ImportShortcutSafe(fp, removeFromDesktop);
                            if (item != null) cfg.Dock.Items.Add(item);
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Warn("Wiz3.Import", "Desktop shortcut import partially failed", ex);
                }
            }

            cfg.Initialized = true;
            AppDataStore.Save(cfg);
        }

        private static DockItemConfig ImportShortcutSafe(string srcPath, bool removeFromDesktop)
        {
            try
            {
                string managedDir = AppDataStore.ManagedShortcutsDir;
                AppDataStore.EnsureDirectory(managedDir);
                string fileName = Path.GetFileName(srcPath);
                string dstPath = Path.Combine(managedDir, fileName);
                int idx = 1;
                while (File.Exists(dstPath))
                {
                    dstPath = Path.Combine(managedDir, Path.GetFileNameWithoutExtension(fileName) + "_" + idx + Path.GetExtension(fileName));
                    idx++;
                }
                File.Copy(srcPath, dstPath, false);
                string copyId;
                if (!AppDataStore.VerifyManagedCopyIntegrity(srcPath, dstPath, out copyId))
                {
                    try { File.Delete(dstPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "QuickFirstRunWizardWindow"); }
                    return null;
                }
                bool removed = false;
                if (removeFromDesktop)
                {
                    try { File.Delete(srcPath); removed = true; }
                    catch (Exception ex) { AppLog.Warn("Wiz3.RemoveSrc", "Kept original desktop shortcut", ex); }
                }
                DockItemConfig it = new DockItemConfig();
                it.Name = Path.GetFileNameWithoutExtension(srcPath);
                it.Path = dstPath;
                it.SourceFullPath = srcPath;
                it.OriginalDesktopPath = srcPath;
                it.SourceOriginKind = AppDataStore.ClassifySourceOrigin(srcPath);
                it.CopyId = copyId;
                it.RemovedFromDesktop = removed;
                it.ImportMode = removed ? "move_to_dock" : "keep_on_desktop";
                it.RestoreStatus = removed ? "managed" : "kept";
                return it;
            }
            catch (Exception ex)
            {
                AppLog.Warn("Wiz3.ImportOne", "Skipped shortcut import", ex);
                return null;
            }
        }

        private static MediaBrush BuildStylePreviewBrush(string key)
        {
            LinearGradientBrush lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            if (key == "starry")
            {
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(22, 20, 52), 0.0));
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(94, 62, 168), 0.55));
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(224, 166, 92), 1.0));
            }
            else if (key == "frosted")
            {
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(186, 204, 236), 0.0));
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(226, 224, 242), 1.0));
            }
            else
            {
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(106, 134, 224), 0.0));
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(166, 128, 226), 0.52));
                lg.GradientStops.Add(new GradientStop(MediaColor.FromRgb(116, 198, 214), 1.0));
            }
            lg.Freeze();
            return lg;
        }

        private Button MakeButton(string text, bool primary)
        {
            Button b = new Button
            {
                Content = text,
                MinWidth = 96,
                Padding = new Thickness(16, 8, 16, 8),
                FontSize = DesignTokens.FontBody,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                FontFamily = L.GetUiFontFamily(),
                Background = primary ? _pal.Accent : _pal.Surface,
                Foreground = primary ? _pal.OnAccent : _pal.Text,
                BorderBrush = primary ? _pal.Accent : _pal.Border,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            AutomationProperties.SetName(b, text ?? "");
            return b;
        }

        private static ControlTemplate BareRadioTemplate()
        {
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, MediaBrushes.Transparent);
            bd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            ControlTemplate tpl = new ControlTemplate(typeof(RadioButton)) { VisualTree = bd };
            tpl.Seal();
            return tpl;
        }
    }
}
