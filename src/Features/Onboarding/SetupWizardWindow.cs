using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    #region 7-Step Setup & Migration Wizard Window (PRD §02)

    public class SetupWizardWindow : Window
    {
        private static readonly MediaFontFamily UiFont = new MediaFontFamily("Microsoft YaHei UI");
        private static readonly MediaFontFamily MonoFont = new MediaFontFamily("Consolas");

        private static readonly MediaBrush BgWindow = FreezeBrush(255, 246, 246, 251);
        private static readonly MediaBrush BgSidebar = FreezeBrush(255, 252, 252, 255);
        private static readonly MediaBrush BgCard = FreezeBrush(255, 255, 255, 255);
        private static readonly MediaBrush BorderSubtle = FreezeBrush(255, 224, 222, 238);
        private static readonly MediaBrush Accent = FreezeBrush(255, 118, 80, 216);
        private static readonly MediaBrush AccentSoft = FreezeBrush(255, 240, 234, 255);
        private static readonly MediaBrush TextMain = FreezeBrush(255, 32, 26, 56);
        private static readonly MediaBrush TextSub = FreezeBrush(255, 102, 96, 128);
        private static readonly MediaBrush OkBg = FreezeBrush(255, 236, 250, 242);
        private static readonly MediaBrush OkText = FreezeBrush(255, 26, 128, 74);
        private static readonly MediaBrush ErrBg = FreezeBrush(255, 254, 240, 242);
        private static readonly MediaBrush ErrText = FreezeBrush(255, 188, 42, 62);
        private static readonly MediaBrush WarnBg = FreezeBrush(255, 255, 248, 234);
        private static readonly MediaBrush WarnText = FreezeBrush(255, 166, 98, 16);

        private readonly GlassDeskConfig _baseCfg;
        private readonly string _sourceExePath;
        private readonly SetupWizardDraft _draft;

        private int _step = 0; // 0..6 (Steps 1..7)
        private bool _isInstalling = false;
        private volatile bool _cancelRequested = false;
        private bool _previewDarkWallpaper = true;

        private StackPanel _sidebarStepsHost;
        private TextBlock _stepTitleText;
        private TextBlock _stepSubText;
        private StackPanel _pageHost;
        private Button _backBtn;
        private Button _secondaryBtn;
        private Button _primaryBtn;
        private TextBlock _footerHintText;

        // Step 4 simulated scroll vs paged live demo timer
        private DispatcherTimer _layoutDemoTimer;
        private Canvas _loopDemoCanvas;
        private double _loopOffset = 0.0;
        private StackPanel _pagedDemoRow;
        private TextBlock _pagedDotsText;
        private int _pagedDemoTick = 0;
        private int _pagedDemoPage = 0;

        // Step 7 install progress controls
        private ProgressBar _installProgBar;
        private TextBlock _installStatusText;
        private Border _installErrorBox;
        private TextBlock _installErrorText;

        public bool CompletedSuccessfully { get; private set; }
        public bool ShouldLaunchInstalledTarget { get; private set; }
        public string InstalledTargetExePath { get; private set; }
        public SetupWizardDraft Draft { get { return _draft; } }

        public SetupWizardWindow(GlassDeskConfig baseCfg, string sourceExePath, bool defaultInstalledMode, bool isRepair)
        {
            _baseCfg = baseCfg ?? GlassDeskConfig.CreateDefault();
            _sourceExePath = sourceExePath ?? "";
            _draft = SetupWizardDraft.CreateFromContext(_baseCfg, defaultInstalledMode, isRepair);
            _draft.Candidates = AppDataStore.ScanRawDesktopShortcuts();

            Title = L.T("setup_win_title");
            Width = 820;
            Height = 604;
            MinWidth = 760;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = BgWindow;

            BuildShell();
            RenderStep();

            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                StopLayoutDemoTimer();
                if (_isInstalling)
                {
                    _cancelRequested = true;
                    e.Cancel = true;
                }
            };
        }

        private static MediaBrush FreezeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public void NavigateToStepForTest(int zeroBasedStep)
        {
            _step = Math.Max(0, Math.Min(6, zeroBasedStep));
            RenderStep();
        }

        private void StopLayoutDemoTimer()
        {
            if (_layoutDemoTimer != null)
            {
                _layoutDemoTimer.Stop();
                _layoutDemoTimer = null;
            }
            _loopDemoCanvas = null;
            _pagedDemoRow = null;
            _pagedDotsText = null;
        }

        private void BuildShell()
        {
            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Step Navigation Sidebar
            Border sidebar = new Border
            {
                Background = BgSidebar,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(16, 20, 14, 16)
            };
            DockPanel sideDock = new DockPanel();

            StackPanel brand = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
            brand.Children.Add(new TextBlock
            {
                Text = L.T("setup_brand_title"),
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                FontFamily = UiFont,
                Foreground = Accent
            });
            brand.Children.Add(new TextBlock
            {
                Text = _draft.IsUpgrade ? L.F("setup_brand_upgrade", AppInfo.ShortVersion) : L.F("setup_brand_fresh", AppInfo.ShortVersion),
                FontSize = 11.2,
                FontFamily = UiFont,
                Foreground = TextSub,
                Margin = new Thickness(0, 3, 0, 0)
            });
            DockPanel.SetDock(brand, Dock.Top);
            sideDock.Children.Add(brand);

            TextBlock footNote = new TextBlock
            {
                Text = L.T("setup_side_safe_note"),
                FontSize = 10.5,
                FontFamily = UiFont,
                Foreground = TextSub,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 15.0
            };
            DockPanel.SetDock(footNote, Dock.Bottom);
            sideDock.Children.Add(footNote);

            _sidebarStepsHost = new StackPanel();
            sideDock.Children.Add(_sidebarStepsHost);
            sidebar.Child = sideDock;
            Grid.SetColumn(sidebar, 0);
            root.Children.Add(sidebar);

            // Right Main Content Area (Header + Scrollable Body + Pinned Footer)
            Grid right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Border head = new Border
            {
                Padding = new Thickness(24, 18, 24, 12),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Background = BgCard
            };
            StackPanel headSp = new StackPanel();
            _stepTitleText = new TextBlock
            {
                FontSize = 16.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextMain
            };
            _stepSubText = new TextBlock
            {
                FontSize = 11.8,
                FontFamily = UiFont,
                Foreground = TextSub,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            headSp.Children.Add(_stepTitleText);
            headSp.Children.Add(_stepSubText);
            head.Child = headSp;
            Grid.SetRow(head, 0);
            right.Children.Add(head);

            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(24, 16, 24, 14)
            };
            _pageHost = new StackPanel();
            sv.Content = _pageHost;
            Grid.SetRow(sv, 1);
            right.Children.Add(sv);

            // Pinned Footer
            Border footer = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(20, 12, 20, 12)
            };
            Grid fg = new Grid();
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _footerHintText = new TextBlock
            {
                FontSize = 11.2,
                FontFamily = UiFont,
                Foreground = TextSub,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(_footerHintText, 0);
            fg.Children.Add(_footerHintText);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            _backBtn = CreateBtn(L.T("setup_btn_back"), false);
            _backBtn.Margin = new Thickness(0, 0, 8, 0);
            _backBtn.Click += delegate
            {
                if (_isInstalling) return;
                if (_step > 0) { _step--; RenderStep(); }
            };
            btns.Children.Add(_backBtn);

            _secondaryBtn = CreateBtn("", false);
            _secondaryBtn.Margin = new Thickness(0, 0, 8, 0);
            _secondaryBtn.Click += delegate { HandleSecondaryAction(); };
            btns.Children.Add(_secondaryBtn);

            _primaryBtn = CreateBtn("", true);
            _primaryBtn.Click += delegate { HandlePrimaryAction(); };
            btns.Children.Add(_primaryBtn);

            Grid.SetColumn(btns, 1);
            fg.Children.Add(btns);
            footer.Child = fg;
            Grid.SetRow(footer, 2);
            right.Children.Add(footer);

            Grid.SetColumn(right, 1);
            root.Children.Add(right);
            Content = root;
        }

        private string[] GetStepTitles()
        {
            return new string[]
            {
                L.T("setup_step1_title"),
                L.T("setup_step2_title"),
                L.T("setup_step3_title"),
                L.T("setup_step4_title"),
                L.T("setup_step5_title"),
                L.T("setup_step6_title"),
                L.T("setup_step7_title")
            };
        }

        private void RebuildSidebar()
        {
            _sidebarStepsHost.Children.Clear();
            string[] titles = GetStepTitles();
            for (int i = 0; i < titles.Length; i++)
            {
                int idx = i;
                bool active = (i == _step);
                bool passed = (i < _step);
                Border item = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(9, 7, 9, 7),
                    Margin = new Thickness(0, 0, 0, 4),
                    Background = active ? AccentSoft : MediaBrushes.Transparent,
                    Cursor = _isInstalling ? Cursors.Arrow : Cursors.Hand
                };
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Border badge = new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(10),
                    Background = active ? Accent : (passed ? OkBg : BgWindow),
                    BorderBrush = active ? Accent : BorderSubtle,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 9, 0)
                };
                badge.Child = new TextBlock
                {
                    Text = passed ? "\u2713" : (i + 1).ToString(),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = UiFont,
                    Foreground = active ? MediaBrushes.White : (passed ? OkText : TextSub),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                sp.Children.Add(badge);
                sp.Children.Add(new TextBlock
                {
                    Text = titles[i],
                    FontSize = 12.0,
                    FontFamily = UiFont,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? Accent : TextMain,
                    VerticalAlignment = VerticalAlignment.Center
                });
                item.Child = sp;
                item.MouseLeftButtonUp += delegate
                {
                    if (_isInstalling) return;
                    if (idx != _step && CanLeaveCurrentStep())
                    {
                        _step = idx;
                        RenderStep();
                    }
                };
                _sidebarStepsHost.Children.Add(item);
            }
        }

        private bool CanLeaveCurrentStep()
        {
            if (_step == 0 && _draft.UseInstalledMode)
            {
                string err;
                if (!SetupInstallerEngine.TryProbeDirectoryWritable(_draft.InstallDir, out err))
                {
                    MessageBox.Show(err, L.T("setup_win_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
            }
            return true;
        }

        private void HandleSecondaryAction()
        {
            if (_isInstalling)
            {
                _cancelRequested = true;
                if (_installStatusText != null) _installStatusText.Text = L.T("setup_prog_cancelling");
                return;
            }
            if (_step == 0)
            {
                // Custom step-by-step path (shares the exact same _draft!)
                if (!CanLeaveCurrentStep()) return;
                _step = 1;
                RenderStep();
            }
            else if (_step == 6)
            {
                // Return to edit from summary
                _step = 0;
                RenderStep();
            }
            else
            {
                // Jump straight to summary
                if (!CanLeaveCurrentStep()) return;
                _step = 6;
                RenderStep();
            }
        }

        private void HandlePrimaryAction()
        {
            if (_isInstalling) return;
            if (_step == 0)
            {
                // Recommended install: skip straight to Summary with shared draft defaults!
                if (!CanLeaveCurrentStep()) return;
                _step = 6;
                RenderStep();
            }
            else if (_step < 6)
            {
                if (!CanLeaveCurrentStep()) return;
                _step++;
                RenderStep();
            }
            else
            {
                StartSafeInstallAsync();
            }
        }

        private void RenderStep()
        {
            StopLayoutDemoTimer();
            RebuildSidebar();
            _pageHost.Children.Clear();
            _installProgBar = null;
            _installStatusText = null;
            _installErrorBox = null;
            _installErrorText = null;

            string[] titles = GetStepTitles();
            _stepTitleText.Text = string.Format("{0}/7 · {1}", _step + 1, titles[_step]);
            _stepSubText.Text = L.T("setup_step" + (_step + 1) + "_sub");

            if (_step == 0) BuildStep1Location();
            else if (_step == 1) BuildStep2Shortcuts();
            else if (_step == 2) BuildStep3Startup();
            else if (_step == 3) BuildStep4Layout();
            else if (_step == 4) BuildStep5Performance();
            else if (_step == 5) BuildStep6Style();
            else BuildStep7Summary();

            UpdateFooterButtons();
        }

        private void UpdateFooterButtons()
        {
            _backBtn.Visibility = (_step > 0 && !_isInstalling) ? Visibility.Visible : Visibility.Collapsed;
            _footerHintText.Text = _draft.UseInstalledMode
                ? L.F("setup_footer_installed", _draft.InstallDir)
                : L.T("setup_footer_portable");

            if (_isInstalling)
            {
                _secondaryBtn.Visibility = Visibility.Visible;
                _secondaryBtn.Content = L.T("cancel");
                _primaryBtn.IsEnabled = false;
                _primaryBtn.Opacity = 0.55;
                return;
            }

            _primaryBtn.IsEnabled = true;
            _primaryBtn.Opacity = 1.0;

            if (_step == 0)
            {
                _secondaryBtn.Visibility = Visibility.Visible;
                _secondaryBtn.Content = L.T("setup_btn_custom_flow");
                _primaryBtn.Content = L.T("setup_btn_recommended_flow");
            }
            else if (_step < 6)
            {
                _secondaryBtn.Visibility = Visibility.Visible;
                _secondaryBtn.Content = L.T("setup_btn_jump_summary");
                _primaryBtn.Content = L.T("setup_btn_next");
            }
            else
            {
                _secondaryBtn.Visibility = Visibility.Visible;
                _secondaryBtn.Content = L.T("setup_btn_edit_back");
                _primaryBtn.Content = _draft.UseInstalledMode ? L.T("setup_btn_install_now") : L.T("setup_btn_finish_portable");
            }
        }

        // -------------------- Step 1: Install Path & Mode --------------------
        private void BuildStep1Location()
        {
            StackPanel modeCard = AddCard(L.T("setup_s1_mode_card"));
            Grid modeGrid = new Grid();
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            modeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border instTile = BuildSelectCard(
                L.T("setup_s1_installed_title"),
                L.T("setup_s1_installed_desc"),
                _draft.UseInstalledMode,
                delegate
                {
                    _draft.UseInstalledMode = true;
                    _draft.CreateDesktopEntry = true;
                    _draft.CreateStartMenuShortcut = true;
                    RenderStep();
                });
            Grid.SetColumn(instTile, 0);
            modeGrid.Children.Add(instTile);

            Border portTile = BuildSelectCard(
                L.T("setup_s1_portable_title"),
                L.T("setup_s1_portable_desc"),
                !_draft.UseInstalledMode,
                delegate
                {
                    _draft.UseInstalledMode = false;
                    _draft.CreateDesktopEntry = false;
                    _draft.CreateStartMenuShortcut = false;
                    RenderStep();
                });
            Grid.SetColumn(portTile, 2);
            modeGrid.Children.Add(portTile);
            modeCard.Children.Add(modeGrid);

            if (_draft.UseInstalledMode)
            {
                StackPanel pathCard = AddCard(L.T("setup_s1_path_card"));
                Grid row = new Grid { Margin = new Thickness(0, 2, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBox pathBox = new TextBox
                {
                    Text = _draft.InstallDir ?? SetupInstallerEngine.GetDefaultInstallDir(),
                    FontSize = 12.2,
                    FontFamily = MonoFont,
                    Padding = new Thickness(9, 6, 9, 6),
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(pathBox, 0);
                row.Children.Add(pathBox);

                Button browseBtn = CreateBtn(L.T("setup_s1_browse"), false);
                Grid.SetColumn(browseBtn, 1);
                row.Children.Add(browseBtn);
                pathCard.Children.Add(row);

                Border statusBadge = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 6, 10, 6) };
                TextBlock statusTxt = new TextBlock { FontSize = 11.4, FontFamily = UiFont, TextWrapping = TextWrapping.Wrap };
                statusBadge.Child = statusTxt;
                pathCard.Children.Add(statusBadge);

                Action validatePath = delegate
                {
                    _draft.InstallDir = (pathBox.Text ?? "").Trim();
                    string err;
                    bool ok = SetupInstallerEngine.TryProbeDirectoryWritable(_draft.InstallDir, out err);
                    long freeBytes;
                    bool hasFree = SetupInstallerEngine.TryGetFreeDiskSpaceBytes(_draft.InstallDir, out freeBytes);
                    if (ok)
                    {
                        statusBadge.Background = OkBg;
                        statusTxt.Foreground = OkText;
                        statusTxt.Text = hasFree
                            ? L.F("setup_s1_path_ok_space", SetupInstallerEngine.FormatBytes(freeBytes))
                            : L.T("setup_s1_path_ok");
                    }
                    else
                    {
                        statusBadge.Background = ErrBg;
                        statusTxt.Foreground = ErrText;
                        statusTxt.Text = err;
                    }
                    _footerHintText.Text = L.F("setup_footer_installed", _draft.InstallDir);
                };

                pathBox.TextChanged += delegate { validatePath(); };
                browseBtn.Click += delegate
                {
                    using (Forms.FolderBrowserDialog fbd = new Forms.FolderBrowserDialog())
                    {
                        fbd.Description = L.T("setup_s1_path_card");
                        fbd.SelectedPath = Directory.Exists(_draft.InstallDir) ? _draft.InstallDir : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                        if (fbd.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                        {
                            string picked = fbd.SelectedPath;
                            if (!picked.EndsWith("GlassDesk", StringComparison.OrdinalIgnoreCase))
                            {
                                picked = Path.Combine(picked, "GlassDesk");
                            }
                            pathBox.Text = picked;
                        }
                    }
                };
                validatePath();
            }
            else
            {
                StackPanel pCard = AddCard(L.T("setup_s1_portable_info_title"));
                pCard.Children.Add(new TextBlock
                {
                    Text = L.F("setup_s1_portable_info_body", string.IsNullOrEmpty(_sourceExePath) ? "GlassDesk.exe" : _sourceExePath),
                    FontSize = 11.8,
                    FontFamily = UiFont,
                    Foreground = TextSub,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 17.5
                });
            }

            if (_draft.IsUpgrade)
            {
                Border upBanner = new Border
                {
                    Background = OkBg,
                    BorderBrush = FreezeBrush(255, 168, 224, 190),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(12, 9, 12, 9)
                };
                upBanner.Child = new TextBlock
                {
                    Text = L.F("setup_s1_upgrade_keep_note",
                        _baseCfg.Docks != null ? _baseCfg.Docks.Count : 1,
                        _baseCfg.FileBox != null ? _baseCfg.FileBox.StoragePath : ""),
                    FontSize = 11.4,
                    FontFamily = UiFont,
                    Foreground = OkText,
                    TextWrapping = TextWrapping.Wrap
                };
                _pageHost.Children.Add(upBanner);
            }
        }

        // -------------------- Step 2: Desktop Shortcuts --------------------
        private void BuildStep2Shortcuts()
        {
            StackPanel modeCard = AddCard(L.T("setup_s2_mode_card"));
            string[,] modes = new string[,]
            {
                { "keep", L.T("setup_s2_keep_title"), L.T("setup_s2_keep_desc") },
                { "move", L.T("setup_s2_move_title"), L.T("setup_s2_move_desc") },
                { "skip", L.T("setup_s2_skip_title"), L.T("setup_s2_skip_desc") }
            };
            for (int i = 0; i < 3; i++)
            {
                string mk = modes[i, 0];
                Border b = BuildSelectCard(modes[i, 1], modes[i, 2],
                    string.Equals(_draft.ShortcutMode, mk, StringComparison.OrdinalIgnoreCase),
                    delegate { _draft.ShortcutMode = mk; RenderStep(); });
                b.Margin = new Thickness(0, 0, 0, 7);
                modeCard.Children.Add(b);
            }

            if (!string.Equals(_draft.ShortcutMode, "skip", StringComparison.OrdinalIgnoreCase))
            {
                StackPanel listCard = AddCard(L.F("setup_s2_list_title", CountSelectedCandidates(), _draft.Candidates.Count));
                if (_draft.Candidates.Count == 0)
                {
                    listCard.Children.Add(new TextBlock
                    {
                        Text = L.T("setup_s2_list_empty"),
                        FontSize = 11.6, FontFamily = UiFont, Foreground = TextSub
                    });
                }
                else
                {
                    StackPanel toolRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                    Button allBtn = CreateBtn(L.T("wizard_sel_all"), false);
                    allBtn.Padding = new Thickness(10, 4, 10, 4);
                    allBtn.Margin = new Thickness(0, 0, 6, 0);
                    allBtn.Click += delegate
                    {
                        for (int i = 0; i < _draft.Candidates.Count; i++) _draft.Candidates[i].IsSelected = true;
                        RenderStep();
                    };
                    Button noneBtn = CreateBtn(L.T("wizard_desel_all"), false);
                    noneBtn.Padding = new Thickness(10, 4, 10, 4);
                    noneBtn.Click += delegate
                    {
                        for (int i = 0; i < _draft.Candidates.Count; i++) _draft.Candidates[i].IsSelected = false;
                        RenderStep();
                    };
                    toolRow.Children.Add(allBtn);
                    toolRow.Children.Add(noneBtn);
                    listCard.Children.Add(toolRow);

                    Expander exp = new Expander
                    {
                        Header = L.F("setup_s2_expand_hdr", CountSelectedCandidates(), _draft.Candidates.Count),
                        FontSize = 11.8,
                        FontFamily = UiFont,
                        Foreground = Accent,
                        IsExpanded = false
                    };
                    ScrollViewer sv = new ScrollViewer { MaxHeight = 148, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 0) };
                    UniformGrid ug = new UniformGrid { Columns = 2 };
                    for (int i = 0; i < _draft.Candidates.Count; i++)
                    {
                        DesktopShortcutCandidate c = _draft.Candidates[i];
                        CheckBox cb = new CheckBox
                        {
                            IsChecked = c.IsSelected,
                            Margin = new Thickness(2, 3, 8, 3),
                            Content = new TextBlock
                            {
                                Text = c.IsPublicDesktop ? (c.Name + " (" + L.T("wizard_pub_badge") + ")") : c.Name,
                                FontSize = 11.4,
                                FontFamily = UiFont,
                                Foreground = c.IsPublicDesktop ? WarnText : TextMain,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            }
                        };
                        cb.Checked += delegate { c.IsSelected = true; exp.Header = L.F("setup_s2_expand_hdr", CountSelectedCandidates(), _draft.Candidates.Count); };
                        cb.Unchecked += delegate { c.IsSelected = false; exp.Header = L.F("setup_s2_expand_hdr", CountSelectedCandidates(), _draft.Candidates.Count); };
                        ug.Children.Add(cb);
                    }
                    sv.Content = ug;
                    exp.Content = sv;
                    listCard.Children.Add(exp);
                }
            }

            StackPanel extraCard = AddCard(L.T("setup_s2_extra_card"));
            CheckBox autoCb = new CheckBox
            {
                IsChecked = _draft.AutoCollectNewShortcuts,
                Content = new TextBlock { Text = L.T("setup_s2_auto_collect"), FontSize = 12.0, FontFamily = UiFont, Foreground = TextMain, TextWrapping = TextWrapping.Wrap },
                Margin = new Thickness(0, 0, 0, 8)
            };
            autoCb.Checked += delegate { _draft.AutoCollectNewShortcuts = true; };
            autoCb.Unchecked += delegate { _draft.AutoCollectNewShortcuts = false; };
            extraCard.Children.Add(autoCb);

            if (_draft.UseInstalledMode)
            {
                CheckBox deskEntryCb = new CheckBox
                {
                    IsChecked = _draft.CreateDesktopEntry,
                    Content = new TextBlock { Text = L.T("setup_s2_create_entry"), FontSize = 12.0, FontFamily = UiFont, Foreground = TextMain },
                    Margin = new Thickness(0, 0, 0, 6)
                };
                deskEntryCb.Checked += delegate { _draft.CreateDesktopEntry = true; };
                deskEntryCb.Unchecked += delegate { _draft.CreateDesktopEntry = false; };
                extraCard.Children.Add(deskEntryCb);

                CheckBox smCb = new CheckBox
                {
                    IsChecked = _draft.CreateStartMenuShortcut,
                    Content = new TextBlock { Text = L.T("setup_s2_create_startmenu"), FontSize = 12.0, FontFamily = UiFont, Foreground = TextMain }
                };
                smCb.Checked += delegate { _draft.CreateStartMenuShortcut = true; };
                smCb.Unchecked += delegate { _draft.CreateStartMenuShortcut = false; };
                extraCard.Children.Add(smCb);
            }
        }

        private int CountSelectedCandidates()
        {
            if (string.Equals(_draft.ShortcutMode, "skip", StringComparison.OrdinalIgnoreCase)) return 0;
            int n = 0;
            for (int i = 0; i < _draft.Candidates.Count; i++) if (_draft.Candidates[i].IsSelected) n++;
            return n;
        }

        // -------------------- Step 3: Startup --------------------
        private void BuildStep3Startup()
        {
            StackPanel card = AddCard(L.T("setup_s3_card"));
            CheckBox bootCb = new CheckBox
            {
                IsChecked = _draft.EnableStartup,
                Content = new TextBlock
                {
                    Text = L.T("setup_s3_enable_title"),
                    FontSize = 12.6, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, Foreground = TextMain
                },
                Margin = new Thickness(0, 0, 0, 4)
            };
            bootCb.Checked += delegate { _draft.EnableStartup = true; RenderStep(); };
            bootCb.Unchecked += delegate { _draft.EnableStartup = false; RenderStep(); };
            card.Children.Add(bootCb);
            card.Children.Add(new TextBlock
            {
                Text = _draft.IsUpgrade ? L.T("setup_s3_upgrade_hint") : L.T("setup_s3_fresh_hint"),
                FontSize = 11.4, FontFamily = UiFont, Foreground = TextSub, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(22, 0, 0, 12)
            });

            CheckBox expCb = new CheckBox
            {
                IsChecked = _draft.StartExpandedOnBoot,
                Content = new TextBlock
                {
                    Text = L.T("setup_s3_expand_title"),
                    FontSize = 12.2, FontFamily = UiFont, Foreground = TextMain
                },
                Margin = new Thickness(0, 0, 0, 4)
            };
            expCb.Checked += delegate { _draft.StartExpandedOnBoot = true; };
            expCb.Unchecked += delegate { _draft.StartExpandedOnBoot = false; };
            card.Children.Add(expCb);
            card.Children.Add(new TextBlock
            {
                Text = L.T("setup_s3_expand_desc"),
                FontSize = 11.2, FontFamily = UiFont, Foreground = TextSub, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(22, 0, 0, 0)
            });
        }

        // -------------------- Step 4: Layout (Live Animated Scroll vs Paged Demo) & FileBox --------------------
        private void BuildStep4Layout()
        {
            StackPanel scrollCard = AddCard(L.T("setup_s4_scroll_card"));
            Grid demoGrid = new Grid();
            demoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            demoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            demoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            bool isLoop = !string.Equals(_draft.ScrollStyle, "paged", StringComparison.OrdinalIgnoreCase);

            // Card A: Loop scrolling animated mini-conveyor
            Border loopCard = BuildSelectCard(L.T("setup_s4_loop_title"), L.T("setup_s4_loop_desc"), isLoop, delegate
            {
                _draft.ScrollStyle = "loop";
                RenderStep();
            });
            StackPanel loopSp = loopCard.Child as StackPanel;
            Border loopTrack = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = FreezeBrush(255, 232, 224, 250),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 8, 0, 0),
                ClipToBounds = true
            };
            _loopDemoCanvas = new Canvas { Height = 38 };
            MediaColor[] demoCols = new MediaColor[]
            {
                MediaColor.FromRgb(82, 158, 255), MediaColor.FromRgb(255, 118, 146),
                MediaColor.FromRgb(76, 208, 152), MediaColor.FromRgb(255, 188, 72),
                MediaColor.FromRgb(162, 116, 252), MediaColor.FromRgb(64, 206, 224),
                MediaColor.FromRgb(244, 146, 86), MediaColor.FromRgb(120, 178, 248)
            };
            for (int i = 0; i < demoCols.Length; i++)
            {
                Border ic = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(6),
                    Background = FreezeBrush(255, demoCols[i].R, demoCols[i].G, demoCols[i].B),
                    Tag = i
                };
                Canvas.SetLeft(ic, i * 32.0);
                Canvas.SetTop(ic, 8.0);
                _loopDemoCanvas.Children.Add(ic);
            }
            loopTrack.Child = _loopDemoCanvas;
            if (loopSp != null) loopSp.Children.Add(loopTrack);
            Grid.SetColumn(loopCard, 0);
            demoGrid.Children.Add(loopCard);

            // Card B: Paged mode animated mini-conveyor
            Border pagedCard = BuildSelectCard(L.T("setup_s4_paged_title"), L.T("setup_s4_paged_desc"), !isLoop, delegate
            {
                _draft.ScrollStyle = "paged";
                RenderStep();
            });
            StackPanel pagedSp = pagedCard.Child as StackPanel;
            Border pagedTrack = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = FreezeBrush(255, 232, 224, 250),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(10, 4, 10, 4)
            };
            Grid pgInner = new Grid();
            pgInner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            pgInner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _pagedDemoRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(_pagedDemoRow, 0);
            pgInner.Children.Add(_pagedDemoRow);
            _pagedDotsText = new TextBlock
            {
                FontSize = 8.5, FontFamily = UiFont, Foreground = Accent,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 0)
            };
            Grid.SetRow(_pagedDotsText, 1);
            pgInner.Children.Add(_pagedDotsText);
            pagedTrack.Child = pgInner;
            if (pagedSp != null) pagedSp.Children.Add(pagedTrack);
            Grid.SetColumn(pagedCard, 2);
            demoGrid.Children.Add(pagedCard);
            scrollCard.Children.Add(demoGrid);

            RenderPagedDemoPage();
            _layoutDemoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
            _layoutDemoTimer.Tick += delegate
            {
                if (_loopDemoCanvas != null)
                {
                    _loopOffset = (_loopOffset + 1.2) % (8 * 32.0);
                    for (int i = 0; i < _loopDemoCanvas.Children.Count; i++)
                    {
                        double x = (i * 32.0 - _loopOffset);
                        if (x < -28.0) x += 8 * 32.0;
                        Canvas.SetLeft(_loopDemoCanvas.Children[i], x);
                    }
                }
                _pagedDemoTick++;
                if (_pagedDemoTick >= 48)
                {
                    _pagedDemoTick = 0;
                    _pagedDemoPage = (_pagedDemoPage + 1) % 2;
                    RenderPagedDemoPage();
                }
            };
            _layoutDemoTimer.Start();

            // FileBox mode & real storage path
            StackPanel boxCard = AddCard(L.T("setup_s4_box_card"));
            Grid bGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            string[,] bModes = new string[,]
            {
                { "drawer", L.T("setup_s4_box_drawer"), L.T("setup_s4_box_drawer_desc") },
                { "pinned", L.T("setup_s4_box_pinned"), L.T("setup_s4_box_pinned_desc") },
                { "off",    L.T("setup_s4_box_off"),    L.T("setup_s4_box_off_desc") }
            };
            for (int i = 0; i < 3; i++)
            {
                string bk = bModes[i, 0];
                Border bt = BuildSelectCard(bModes[i, 1], bModes[i, 2],
                    string.Equals(_draft.FileBoxMode, bk, StringComparison.OrdinalIgnoreCase),
                    delegate { _draft.FileBoxMode = bk; RenderStep(); });
                Grid.SetColumn(bt, i * 2);
                bGrid.Children.Add(bt);
            }
            boxCard.Children.Add(bGrid);

            Grid dirRow = new Grid();
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBox dirTb = new TextBox
            {
                Text = _draft.FileBoxStoragePath ?? "",
                FontSize = 11.4, FontFamily = MonoFont,
                Padding = new Thickness(8, 5, 8, 5),
                BorderBrush = BorderSubtle, BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0),
                IsReadOnly = true, Background = BgWindow
            };
            Grid.SetColumn(dirTb, 0);
            dirRow.Children.Add(dirTb);

            Button pickDir = CreateBtn(L.T("setup_s1_browse"), false);
            pickDir.Click += delegate
            {
                using (Forms.FolderBrowserDialog fbd = new Forms.FolderBrowserDialog())
                {
                    fbd.SelectedPath = Directory.Exists(_draft.FileBoxStoragePath) ? _draft.FileBoxStoragePath : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (fbd.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                    {
                        _draft.FileBoxStoragePath = fbd.SelectedPath;
                        dirTb.Text = _draft.FileBoxStoragePath;
                    }
                }
            };
            Grid.SetColumn(pickDir, 1);
            dirRow.Children.Add(pickDir);
            boxCard.Children.Add(dirRow);

            boxCard.Children.Add(new TextBlock
            {
                Text = L.T("setup_s4_box_safe_note"),
                FontSize = 11.0, FontFamily = UiFont, Foreground = OkText,
                Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap
            });
        }

        private void RenderPagedDemoPage()
        {
            if (_pagedDemoRow == null || _pagedDotsText == null) return;
            _pagedDemoRow.Children.Clear();
            MediaColor[] cols = (_pagedDemoPage == 0)
                ? new MediaColor[] { MediaColor.FromRgb(82, 158, 255), MediaColor.FromRgb(255, 118, 146), MediaColor.FromRgb(76, 208, 152), MediaColor.FromRgb(255, 188, 72) }
                : new MediaColor[] { MediaColor.FromRgb(162, 116, 252), MediaColor.FromRgb(64, 206, 224), MediaColor.FromRgb(244, 146, 86), MediaColor.FromRgb(120, 178, 248) };
            for (int i = 0; i < cols.Length; i++)
            {
                _pagedDemoRow.Children.Add(new Border
                {
                    Width = 20, Height = 20, CornerRadius = new CornerRadius(5),
                    Background = FreezeBrush(255, cols[i].R, cols[i].G, cols[i].B),
                    Margin = new Thickness(5, 0, 5, 0)
                });
            }
            _pagedDotsText.Text = (_pagedDemoPage == 0) ? "\u25CF  \u25CB" : "\u25CB  \u25CF";
        }

        // -------------------- Step 5: Performance Presets --------------------
        private void BuildStep5Performance()
        {
            StackPanel card = AddCard(L.T("setup_s5_card"));
            UniformGrid ug = new UniformGrid { Columns = 2 };
            string[,] tiers = new string[,]
            {
                { RenderPerformance.TierLow,      L.T("perf_tier_low") + " · 30 FPS",                                          L.T("perf_tier_low_short") },
                { RenderPerformance.TierBalanced, L.T("perf_tier_balanced") + " · 60 FPS · " + L.T("setup_recommended_tag"),   L.T("perf_tier_balanced_short") },
                { RenderPerformance.TierHigh,     L.T("perf_tier_high") + " · 120 FPS",                                        L.T("perf_tier_high_short") },
                { RenderPerformance.TierUltra,    L.T("perf_tier_ultra") + " · " + L.T("perf_tier_ultra_fps"),                 L.T("perf_tier_ultra_short") }
            };
            for (int i = 0; i < 4; i++)
            {
                string tk = tiers[i, 0];
                Border b = BuildSelectCard(tiers[i, 1], tiers[i, 2],
                    string.Equals(_draft.PerformancePreset, tk, StringComparison.OrdinalIgnoreCase),
                    delegate { _draft.PerformancePreset = tk; RenderStep(); });
                b.Margin = new Thickness(0, 0, 8, 8);
                ug.Children.Add(b);
            }
            card.Children.Add(ug);
            card.Children.Add(new TextBlock
            {
                Text = L.T("setup_s5_later_hint"),
                FontSize = 11.2, FontFamily = UiFont, Foreground = TextSub, Margin = new Thickness(0, 4, 0, 0)
            });
        }

        // -------------------- Step 6: Style & Live Preview --------------------
        private void BuildStep6Style()
        {
            // Mini wallpaper preview strip
            StackPanel prevCard = AddCard(L.T("setup_s6_preview_card"));
            StackPanel wallToggle = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -28, 0, 8) };
            Button lightBtn = CreateBtn(L.T("set_wall_light"), !_previewDarkWallpaper);
            lightBtn.Padding = new Thickness(9, 3, 9, 3);
            lightBtn.Margin = new Thickness(0, 0, 6, 0);
            lightBtn.Click += delegate { _previewDarkWallpaper = false; RenderStep(); };
            Button darkBtn = CreateBtn(L.T("set_wall_dark"), _previewDarkWallpaper);
            darkBtn.Padding = new Thickness(9, 3, 9, 3);
            darkBtn.Click += delegate { _previewDarkWallpaper = true; RenderStep(); };
            wallToggle.Children.Add(lightBtn);
            wallToggle.Children.Add(darkBtn);
            prevCard.Children.Add(wallToggle);

            ThemeSettings previewTheme = BuildPreviewThemeForChoice(_draft.StyleChoice);
            FestivalSettings previewFest = BuildPreviewFestForChoice(_draft.StyleChoice);
            ResolvedGlassStyle resolved = ThemeEngine.Resolve(previewTheme, true, previewFest);

            Border wall = new Border
            {
                Height = 68,
                CornerRadius = new CornerRadius(10),
                Background = _previewDarkWallpaper
                    ? new LinearGradientBrush(MediaColor.FromRgb(22, 28, 52), MediaColor.FromRgb(48, 36, 78), 25)
                    : new LinearGradientBrush(MediaColor.FromRgb(218, 232, 250), MediaColor.FromRgb(242, 224, 244), 25),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1)
            };
            Border miniDock = new Border
            {
                Width = 300,
                Height = 40,
                CornerRadius = new CornerRadius(12),
                Background = resolved.OuterBackground,
                BorderBrush = resolved.OuterBorderBrush,
                BorderThickness = resolved.OuterBorderThickness,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel icons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            MediaColor[] cols = new MediaColor[]
            {
                MediaColor.FromRgb(78, 158, 255), MediaColor.FromRgb(255, 118, 146),
                MediaColor.FromRgb(82, 212, 154), MediaColor.FromRgb(255, 190, 76),
                MediaColor.FromRgb(166, 124, 255)
            };
            for (int i = 0; i < cols.Length; i++)
            {
                icons.Children.Add(new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(6),
                    Background = FreezeBrush(245, cols[i].R, cols[i].G, cols[i].B),
                    Margin = new Thickness(6, 0, 6, 0)
                });
            }
            miniDock.Child = icons;
            wall.Child = miniDock;
            prevCard.Children.Add(wall);

            StackPanel choicesCard = AddCard(L.T("setup_s6_choices_card"));
            UniformGrid ug = new UniformGrid { Columns = 2 };
            List<string[]> opts = new List<string[]>();
            if (_draft.IsUpgrade)
            {
                opts.Add(new string[] { "keep_existing", L.T("setup_s6_keep_title"), L.T("setup_s6_keep_desc") });
            }
            opts.Add(new string[] { "follow_system",   L.T("setup_s6_sys_title"),      L.T("setup_s6_sys_desc") });
            opts.Add(new string[] { "minimal_liquid",  L.T("setup_s6_liquid_title"),   L.T("setup_s6_liquid_desc") });
            opts.Add(new string[] { "sakura_frosted",  L.T("setup_s6_sakura_title"),   L.T("setup_s6_sakura_desc") });
            opts.Add(new string[] { "obsidian_glass",  L.T("setup_s6_obsidian_title"), L.T("setup_s6_obsidian_desc") });
            opts.Add(new string[] { "starry_daynight", L.T("setup_s6_starry_title"),   L.T("setup_s6_starry_desc") });

            for (int i = 0; i < opts.Count; i++)
            {
                string sk = opts[i][0];
                Border b = BuildSelectCard(opts[i][1], opts[i][2],
                    string.Equals(_draft.StyleChoice, sk, StringComparison.OrdinalIgnoreCase),
                    delegate { _draft.StyleChoice = sk; RenderStep(); });
                b.Margin = new Thickness(0, 0, 8, 8);
                ug.Children.Add(b);
            }
            choicesCard.Children.Add(ug);
        }

        private ThemeSettings BuildPreviewThemeForChoice(string choice)
        {
            if (string.Equals(choice, "keep_existing", StringComparison.OrdinalIgnoreCase) && _baseCfg.GlobalTheme != null)
            {
                return _baseCfg.GlobalTheme.Clone();
            }
            ThemeSettings t = ThemeSettings.CreateDefault();
            if (string.Equals(choice, "follow_system", StringComparison.OrdinalIgnoreCase)) t.FollowSystemTheme = true;
            else if (string.Equals(choice, "sakura_frosted", StringComparison.OrdinalIgnoreCase)) { t.ColorPreset = "sakura_pink"; t.GlassMaterial = "frosted"; t.CustomOpacity = 34; }
            else if (string.Equals(choice, "obsidian_glass", StringComparison.OrdinalIgnoreCase)) { t.ColorPreset = "obsidian_dark"; t.CustomOpacity = 42; }
            return t;
        }

        private FestivalSettings BuildPreviewFestForChoice(string choice)
        {
            if (string.Equals(choice, "keep_existing", StringComparison.OrdinalIgnoreCase) && _baseCfg.Festival != null)
            {
                return _baseCfg.Festival.Clone();
            }
            FestivalSettings f = FestivalSettings.CreateDefault();
            if (string.Equals(choice, "starry_daynight", StringComparison.OrdinalIgnoreCase))
            {
                f.Enabled = true;
                f.Mode = "starry";
            }
            return f;
        }

        // -------------------- Step 7: Change Summary & Safe Execution --------------------
        private void BuildStep7Summary()
        {
            StackPanel sumCard = AddCard(L.T("setup_s7_summary_card"));

            long exeBytes = 0;
            try { if (_draft.UseInstalledMode && !string.IsNullOrEmpty(_sourceExePath) && File.Exists(_sourceExePath)) exeBytes = new FileInfo(_sourceExePath).Length; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }

            AddSummaryRow(sumCard, L.T("setup_s7_row_mode"),
                _draft.UseInstalledMode ? L.F("setup_s7_val_installed", _draft.InstallDir) : L.T("setup_s7_val_portable"));

            string scDesc = string.Equals(_draft.ShortcutMode, "skip", StringComparison.OrdinalIgnoreCase)
                ? L.T("setup_s2_skip_title")
                : L.F("setup_s7_val_shortcuts",
                    CountSelectedCandidates(),
                    string.Equals(_draft.ShortcutMode, "move", StringComparison.OrdinalIgnoreCase) ? L.T("setup_s2_move_title") : L.T("setup_s2_keep_title"),
                    _draft.AutoCollectNewShortcuts ? L.T("setup_yes") : L.T("setup_no"));
            AddSummaryRow(sumCard, L.T("setup_s7_row_shortcuts"), scDesc);

            AddSummaryRow(sumCard, L.T("setup_s7_row_startup"),
                (_draft.EnableStartup ? L.T("setup_yes") : L.T("setup_no")) + " · "
                + (_draft.StartExpandedOnBoot ? L.T("setup_s7_boot_expand") : L.T("setup_s7_boot_fold")));

            string boxLabel = string.Equals(_draft.FileBoxMode, "off", StringComparison.OrdinalIgnoreCase)
                ? L.T("setup_s4_box_off")
                : (string.Equals(_draft.FileBoxMode, "pinned", StringComparison.OrdinalIgnoreCase) ? L.T("setup_s4_box_pinned") : L.T("setup_s4_box_drawer"));
            string scrollLabel = string.Equals(_draft.ScrollStyle, "paged", StringComparison.OrdinalIgnoreCase) ? L.T("setup_s4_paged_title") : L.T("setup_s4_loop_title");
            AddSummaryRow(sumCard, L.T("setup_s7_row_layout"), scrollLabel + " · " + boxLabel + " (" + _draft.FileBoxStoragePath + ")");

            AddSummaryRow(sumCard, L.T("setup_s7_row_perf_style"),
                L.T("perf_tier_" + RenderPerformance.NormalizeBaseTier(_draft.PerformancePreset)) + " · " + GetStyleChoiceLabel(_draft.StyleChoice));

            AddSummaryRow(sumCard, L.T("setup_s7_row_size"),
                _draft.UseInstalledMode ? SetupInstallerEngine.FormatBytes(exeBytes) : L.T("setup_s7_size_zero"));

            Border safeBanner = new Border
            {
                Background = OkBg,
                BorderBrush = FreezeBrush(255, 168, 224, 190),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12)
            };
            safeBanner.Child = new TextBlock
            {
                Text = L.T("setup_s7_atomic_note"),
                FontSize = 11.4, FontFamily = UiFont, Foreground = OkText, TextWrapping = TextWrapping.Wrap
            };
            _pageHost.Children.Add(safeBanner);

            _installProgBar = new ProgressBar
            {
                Height = 8, Minimum = 0, Maximum = 100, Value = 0,
                Foreground = Accent, Background = BorderSubtle,
                Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6)
            };
            _pageHost.Children.Add(_installProgBar);

            _installStatusText = new TextBlock
            {
                FontSize = 11.6, FontFamily = UiFont, Foreground = Accent,
                Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6)
            };
            _pageHost.Children.Add(_installStatusText);

            _installErrorBox = new Border
            {
                Background = ErrBg,
                BorderBrush = FreezeBrush(255, 232, 174, 182),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 8, 11, 8),
                Visibility = Visibility.Collapsed
            };
            _installErrorText = new TextBlock
            {
                FontSize = 11.4, FontFamily = UiFont, Foreground = ErrText, TextWrapping = TextWrapping.Wrap
            };
            _installErrorBox.Child = _installErrorText;
            _pageHost.Children.Add(_installErrorBox);
        }

        private static string GetStyleChoiceLabel(string choice)
        {
            if (string.Equals(choice, "keep_existing", StringComparison.OrdinalIgnoreCase)) return L.T("setup_s6_keep_title");
            if (string.Equals(choice, "minimal_liquid", StringComparison.OrdinalIgnoreCase)) return L.T("setup_s6_liquid_title");
            if (string.Equals(choice, "sakura_frosted", StringComparison.OrdinalIgnoreCase)) return L.T("setup_s6_sakura_title");
            if (string.Equals(choice, "obsidian_glass", StringComparison.OrdinalIgnoreCase)) return L.T("setup_s6_obsidian_title");
            if (string.Equals(choice, "starry_daynight", StringComparison.OrdinalIgnoreCase)) return L.T("setup_s6_starry_title");
            return L.T("setup_s6_sys_title");
        }

        private void StartSafeInstallAsync()
        {
            _isInstalling = true;
            _cancelRequested = false;
            if (_installErrorBox != null) _installErrorBox.Visibility = Visibility.Collapsed;
            if (_installProgBar != null) { _installProgBar.Visibility = Visibility.Visible; _installProgBar.Value = 5; }
            if (_installStatusText != null) { _installStatusText.Visibility = Visibility.Visible; _installStatusText.Text = L.T("setup_prog_check"); }
            UpdateFooterButtons();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string finalExe;
                string err;
                bool ok = SetupInstallerEngine.ExecuteSafeInstall(
                    _draft,
                    _baseCfg,
                    _sourceExePath,
                    true,
                    delegate { return _cancelRequested; },
                    delegate(string msg, int pct)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_installProgBar != null) _installProgBar.Value = pct;
                            if (_installStatusText != null) _installStatusText.Text = msg;
                        }));
                    },
                    out finalExe,
                    out err);

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isInstalling = false;
                    if (ok)
                    {
                        CompletedSuccessfully = true;
                        InstalledTargetExePath = finalExe;
                        ShouldLaunchInstalledTarget = _draft.UseInstalledMode
                            && !string.IsNullOrEmpty(finalExe)
                            && !string.IsNullOrEmpty(_sourceExePath)
                            && !string.Equals(Path.GetFullPath(finalExe), Path.GetFullPath(_sourceExePath), StringComparison.OrdinalIgnoreCase);
                        DialogResult = true;
                        Close();
                    }
                    else
                    {
                        if (_installProgBar != null) _installProgBar.Value = 0;
                        if (_installStatusText != null) _installStatusText.Visibility = Visibility.Collapsed;
                        if (_installErrorBox != null && _installErrorText != null)
                        {
                            _installErrorText.Text = L.F("setup_err_rolled_back", err);
                            _installErrorBox.Visibility = Visibility.Visible;
                        }
                        UpdateFooterButtons();
                    }
                }));
            });
        }

        // -------------------- Reusable UI Builders --------------------
        private StackPanel AddCard(string title)
        {
            Border card = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(15, 12, 15, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13.0,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextMain,
                Margin = new Thickness(0, 0, 0, 9)
            });
            card.Child = sp;
            _pageHost.Children.Add(card);
            return sp;
        }

        private Border BuildSelectCard(string title, string desc, bool selected, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(11, 9, 11, 9),
                Background = selected ? AccentSoft : BgWindow,
                BorderBrush = selected ? Accent : BorderSubtle,
                BorderThickness = new Thickness(selected ? 1.8 : 1.0),
                Cursor = Cursors.Hand
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = selected ? Accent : TextMain
            });
            if (!string.IsNullOrEmpty(desc))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = desc,
                    FontSize = 10.8,
                    FontFamily = UiFont,
                    Foreground = TextSub,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0),
                    LineHeight = 15.0
                });
            }
            b.Child = sp;
            b.MouseLeftButtonUp += delegate { if (!_isInstalling && onClick != null) onClick(); };
            return b;
        }

        private static void AddSummaryRow(StackPanel parent, string label, string val)
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(122) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.6, FontFamily = UiFont, Foreground = TextSub, VerticalAlignment = VerticalAlignment.Top
            });
            TextBlock vt = new TextBlock
            {
                Text = val ?? "",
                FontSize = 11.8, FontWeight = FontWeights.Medium, FontFamily = UiFont, Foreground = TextMain,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(vt, 1);
            g.Children.Add(vt);
            parent.Children.Add(g);
        }

        private static Button CreateBtn(string text, bool primary)
        {
            return new Button
            {
                Content = text,
                FontSize = 12.0,
                FontFamily = UiFont,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(14, 7, 14, 7),
                Background = primary ? Accent : BgCard,
                Foreground = primary ? MediaBrushes.White : TextMain,
                BorderBrush = primary ? Accent : BorderSubtle,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
        }
    }

    #endregion
}
