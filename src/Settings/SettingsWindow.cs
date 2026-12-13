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
    public partial class SettingsWindow : Window
    {
        private GlassDeskHost _host;
        private UiPalette _pal = DesignTokens.GetCurrentUiPalette();
        private int _activeTab = 0;
        private string _selectedDockId = null;
        private string _themeTargetKey = "global"; // "global", "filebox", or "dock:<id>"
        private string _previewWallpaperMode = "twilight"; // "twilight" | "light" | "dark"
        private bool _previewUseMyLayout = true;
        private bool _forceCloseWithoutPrompt = false;
        private bool _inInternalLivePreview = false;
        private bool _draftStartupEnabled = false;
        private readonly AppearanceDraftBasket _draft = new AppearanceDraftBasket();
        private readonly SystemSettingsSnapshot _sysSnap = new SystemSettingsSnapshot();

        private RadioButton[] _navRadios;
        private Border[] _navButtons;
        private TextBlock[] _navLabels;
        private System.Windows.Shapes.Path[] _navIcons;
        private StackPanel _contentHost;
        private ScrollViewer _contentScroll;
        private TextBlock _headerTitle;
        private TextBlock _headerSubTitle;

        // The appearance and theme pages share a pinned target selector and draft preview.
        private Border _previewStripBorder;
        private WrapPanel _targetPillsWrap;
        private Border _previewStage;
        private TextBlock _previewCaptionText;
        private TextBlock _previewMetaText;
        private TextBlock _previewDraftPillText;
        private Border _previewDraftPill;
        private Border _previewDockBorder;
        private System.Windows.Controls.Image _previewLaceImg;
        private StackPanel _previewIconsRow;
        private Border _previewBoxCard;
        private System.Windows.Controls.Image _previewFestL;
        private System.Windows.Controls.Image _previewFestR;
        private Border[] _wallChips;
        private TextBlock[] _wallChipTexts;

        // On-Demand Bottom Bar (Collapsed when dirty == 0; Visible ONLY when dirty > 0!)
        private Border _footerBar;
        private Border _footerStatusPill;
        private TextBlock _footerStatusText;
        private Button _revertBtn;
        private Button _applyBtn;
        private UniformGrid _perfTierGrid;

        private DispatcherTimer _sliderFrameTimer;
        private DispatcherTimer _sliderSettleTimer;
        private Action _pendingSliderDraft;
        private Action _pendingSliderCommit;
        private TextBlock _updMetaText;
        private TextBlock _updStatusText;
        private Button _updCheckBtn;
        private Border _perfRuntimeBanner;
        private TextBlock _perfRuntimeText;
        private Button _perfRuntimeActionBtn;

        // Phase 3 Official Theme Store state
        private List<ThemePackManifest> _storeCatalog = ThemeStoreManager.GetFallbackOfficialCatalog();
        private bool _storeCatalogFetched = false;
        private bool _storeCatalogLoading = false;
        private bool _storeCatalogOnline = false;
        private string _storeStatusHint = "";
        private string _storeFilterMode = "all"; // "all" | "available" | "downloaded"
        public void SetPaletteModeForTesting(bool dark)
        {
            _pal = DesignTokens.GetPaletteForMode(dark);
            Background = BgWindow;
            FontFamily = UiFont;
            BuildShellUI();
            Navigate(_activeTab, false);
        }

        public AppearanceDraftBasket DraftBasket
        {
            get { return _draft; }
        }

        public SystemSettingsSnapshot SystemSnapshot
        {
            get { return _sysSnap; }
        }

        public SettingsWindow(GlassDeskHost host, int initialTab, string initialDockId)
        {
            _host = host;
            _pal = DesignTokens.GetCurrentUiPalette();
            _activeTab = initialTab;
            _selectedDockId = initialDockId;
            EnsureValidSelectedDock();
            _draft.ResetFromConfig(_host != null ? _host.Config : null);
            try { _draftStartupEnabled = StartupHelper.IsEnabled(); } catch { _draftStartupEnabled = false; }
            _sysSnap.CaptureFrom(_host != null ? _host.Config : null, _draftStartupEnabled);

            Title = L.T("settings_title");
            Rect workArea = SystemParameters.WorkArea;
            MinWidth = Math.Min(760, workArea.Width);
            MinHeight = Math.Min(500, workArea.Height);
            Width = Math.Min(1096, Math.Max(MinWidth, workArea.Width - 56));
            Height = Math.Min(796, Math.Max(MinHeight, workArea.Height - 56));
            InitializeSections();
            PreviewKeyDown += OnSettingsKey;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgWindow;
            FontFamily = UiFont;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Topmost = true;
            ShowInTaskbar = true;
            SizeChanged += delegate { UpdateResponsiveGrids(); };

            _sliderFrameTimer = new DispatcherTimer(DispatcherPriority.Render);
            _sliderFrameTimer.Interval = TimeSpan.FromMilliseconds(16);
            _sliderFrameTimer.Tick += delegate
            {
                _sliderFrameTimer.Stop();
                Action draft = _pendingSliderDraft;
                _pendingSliderDraft = null;
                if (draft != null) draft();
            };

            _sliderSettleTimer = new DispatcherTimer(DispatcherPriority.Background);
            _sliderSettleTimer.Interval = TimeSpan.FromMilliseconds(150);
            _sliderSettleTimer.Tick += delegate
            {
                _sliderSettleTimer.Stop();
                FlushPendingSliderCommit();
            };

            if (_host != null && _host.Updater != null)
            {
                _host.Updater.StatusChanged += OnUpdaterStatusChanged;
            }

            AppDataStore.HasSystemPreview = false;
            AppDataStore.EditingConfig = _host.Config;
            AppDataStore.EditingBaseline = _sysSnap;
            Closing += OnSettingsClosing;
            Closed += delegate
            {
                if (AppDataStore.EditingBaseline == _sysSnap)
                {
                    AppDataStore.HasSystemPreview = false;
                    AppDataStore.EditingConfig = null;
                    AppDataStore.EditingBaseline = null;
                }
                _closed = true;
                if (_sliderFrameTimer != null) _sliderFrameTimer.Stop();
                if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
                if (_host != null && _host.Updater != null)
                {
                    _host.Updater.StatusChanged -= OnUpdaterStatusChanged;
                }
            };

            BuildShellUI();
            Navigate(_activeTab, false);
        }

        public void RefreshRuntimeStatusOnly()
        {
            UpdatePerfRuntimeBanner();
            UpdateLivePreviewStrip(false);
        }

        private DockSettings FindLiveDockConfig(string dockId)
        {
            if (_host == null || _host.Config == null || _host.Config.Docks == null) return null;
            if (!string.IsNullOrEmpty(dockId))
            {
                for (int i = 0; i < _host.Config.Docks.Count; i++)
                {
                    if (string.Equals(_host.Config.Docks[i].Id, dockId, StringComparison.OrdinalIgnoreCase))
                    {
                        return _host.Config.Docks[i];
                    }
                }
            }
            return _host.Config.Docks.Count > 0 ? _host.Config.Docks[0] : _host.Config.Dock;
        }

        private void EnsureValidSelectedDock()
        {
            if (_host == null) return;
            ConveyorWindow found = _host.FindDockById(_selectedDockId);
            if (found != null)
            {
                _selectedDockId = found.DockCfg.Id;
                return;
            }
            DockSettings dc = FindLiveDockConfig(_selectedDockId);
            if (dc != null) _selectedDockId = dc.Id;
        }

        private ConveyorWindow GetSelectedDockWin()
        {
            if (_host == null) return null;
            EnsureValidSelectedDock();
            return _host.FindDockById(_selectedDockId);
        }

        private DockSettings GetSelectedDockCfg()
        {
            ConveyorWindow w = GetSelectedDockWin();
            if (w != null) return w.DockCfg;
            return FindLiveDockConfig(_selectedDockId);
        }
    }
}
