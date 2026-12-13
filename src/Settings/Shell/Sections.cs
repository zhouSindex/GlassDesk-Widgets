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
        // Keep the original numeric entry points. Only the display order is defined below.
        public const int TabSystem = 0, TabAppearance = 1, TabLanguage = 2;
        public const int TabWidgets = 3, TabFileBox = 4, TabDock = 5;
        public const int TabThemes = 6, TabFonts = 7, TabPerformance = 8, TabRecovery = 9, TabUpdates = 10;

        private sealed class Section
        {
            internal readonly int Id, Group;
            internal readonly string Key, Icon;
            internal readonly Action Build;
            internal readonly string[] Keywords;
            internal string Title { get { return L.T("studio_" + Key); } }
            internal string Hint { get { return L.T("studio_hint_" + Key); } }

            internal Section(int id, int group, string key, string icon, Action build, string keywords)
            {
                Id = id; Group = group; Key = key; Icon = icon; Build = build;
                Keywords = keywords.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            }
        }

        private Section[] _sections;
        private Section CurrentSection { get { return Lookup(_activeTab); } }

        private Section Lookup(int id)
        {
            foreach (Section item in _sections) if (item.Id == id) return item;
            return _sections[0];
        }

        // Building the directory must never construct hidden controls, change configuration
        // or fetch a catalog. Search uses the same localization keys as the actual rows.
        private void InitializeSections()
        {
            _sections = new Section[] {
                new Section(TabSystem, 0, "general", IconGear, BuildGeneralPage,
                    "studio_position set_card_startup set_gen_startup_title setup_s3_expand_title set_dock_autocollect_title " +
                    "watchdog_title set_grp_display_title set_sys_tb_mode_label tray_move_to_primary " +
                    "set_dock_center_btn set_box_snap_btn set_gen_reset_pos_btn"),
                new Section(TabDock, 0, "dock", IconDock, BuildDockPage,
                    "set_card_dock_mgr set_card_dock_disp set_dock_vis_title dock_hide_names_title " +
                    "set_dock_badge_title set_display_mode set_zorder_label set_dock_lock_title " +
                    "set_dock_autoscale_title set_dock_scale_label set_dock_genie_title set_card_dock_motion " +
                    "set_dock_run_mode set_dock_pause_title set_dock_speed_label set_dock_dir_label " +
                    "sys_computer sys_bin set_dock_new_btn set_dock_rename_short " +
                    "set_dock_order_btn menu_undo_reorder set_dock_delete_btn"),
                new Section(TabFileBox, 0, "box", IconFolder, BuildFileBoxPage,
                    "set_card_box_disp set_box_vis_title set_display_mode set_zorder_label " +
                    "set_box_lock_title set_card_box_behavior set_box_sort_label set_box_drop_default_label " +
                    "set_box_open_dir_btn"),
                new Section(TabWidgets, 0, "widgets", IconWidgets, BuildWidgetsPage,
                    "studio_music set_music_enable_title music_menu_mode music_menu_color " +
                    "studio_clock set_clock_enable_title clock_menu_style clock_opt_24h " +
                    "clock_opt_seconds clock_opt_lunar studio_quota set_aiq_enable_title " +
                    "set_aiq_autocli_title set_aiq_poll_label aiq_menu_compact aiq_menu_display_mode " +
                    "aiq_menu_accounts studio_sysmon set_sysmon_enable_title sysmon_menu_gpu_mode " +
                    "sysmon_opt_curves sysmon_opt_vram sysmon_opt_alerts sysmon_menu_compact " +
                    "sysmon_menu_opt_light sysmon_menu_opt_std"),
                new Section(TabAppearance, 1, "appearance", IconPalette, BuildAppearancePage,
                    "set_app_scope_card set_app_custom_box_title set_app_sync_box_title mat_card_title " +
                    "mat_label set_grp_color_opacity set_follow_sys_title set_app_opacity_label " +
                    "set_grp_border_size set_app_border_label border_lace_menu set_dock_width_label " +
                    "set_dock_radius_label set_grp_reflection set_dock_refl_title set_dock_refl_quality " +
                    "set_grp_taskbar set_app_sync_tb_title mat_liquid mat_frosted"),
                new Section(TabThemes, 1, "themes", IconSparkle, BuildThemesAndStorePage,
                    "set_grp_theme_basic set_fest_enable_title set_fest_region_label ocean_encounters " +
                    "set_starry_phase_label set_fest_scale_label set_easter_enable_title set_easter_reduce_flash_title " +
                    "set_grp_theme_downloaded set_fest_audio_card ocean_play set_grp_theme_store"),
                new Section(TabFonts, 1, "font", IconType, BuildTypographyCard,
                    "type_body type_icons type_numbers type_reset studio_weight studio_size type_choose " +
                    "type_system type_search"),
                new Section(TabPerformance, 2, "performance", IconPulse, BuildPerformancePage,
                    "set_grp_perf_title perf_lock_pause_title perf_fs_avoid_title perf_batt_low_title " +
                    "set_card_sound set_audio_mute_title set_audio_vol_label perf_fps_label"),
                new Section(TabLanguage, 2, "language", IconGlobe, BuildLanguagePage,
                    "set_card_lang_ui set_card_lang_info set_lang_contribute_btn"),
                new Section(TabRecovery, 2, "recovery", IconShield, BuildRecoveryPage,
                    "set_card_recovery tray_setup_wizard set_dock_wizard_btn set_dock_restore_btn " +
                    "tray_recovery_mgr layout_capture_btn set_card_danger settings_reset_defaults " +
                    "tray_uninstall"),
                new Section(TabUpdates, 2, "updates", IconInfo, BuildUpdatesPage,
                    "set_card_update upd_auto_title upd_interval_label upd_mirror_title " +
                    "set_card_about"),
            };
        }

        public void SelectAppearanceSubTab(int subTab)
        {
            SelectTab(subTab == 1 ? TabThemes : TabAppearance);
        }

        public void SelectTab(int idx) { Navigate(idx, true); }

        private int _pageGeneration;
        private bool _closed;
        private readonly Dictionary<int, double> _offsets = new Dictionary<int, double>();

        private void Navigate(int id, bool remember)
        {
            FlushPendingSliderCommit();
            if (remember && _contentScroll != null) _offsets[_activeTab] = _contentScroll.VerticalOffset;
            ClearSearch();
            _activeTab = Lookup(id).Id;
            UpdateNavVisuals();
            RebuildTargetPills();
            UpdatePreviewVisibility();
            RebuildActivePage(false);
            RefreshDraftIndicators();
            double offset;
            if (remember && _offsets.TryGetValue(_activeTab, out offset)) RestorePosition(offset);
        }

        private void RestorePosition(double offset)
        {
            if (_contentScroll == null) return;
            int generation = _pageGeneration;
            var viewer = _contentScroll;
            viewer.ScrollToVerticalOffset(offset);
            if (offset < .5) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!_closed && generation == _pageGeneration && viewer == _contentScroll)
                    viewer.ScrollToVerticalOffset(offset);
            }), DispatcherPriority.Loaded);
        }

        private void RebuildActivePage()
        {
            RebuildActivePage(true);
        }

        private void RebuildActivePage(bool preserveScroll)
        {
            if (_contentHost == null) return;
            double savedOffset = (preserveScroll && _contentScroll != null) ? _contentScroll.VerticalOffset : 0.0;
            FlushPendingSliderCommit();
            _updMetaText = null;
            _updStatusText = null;
            _updCheckBtn = null;
            _perfRuntimeBanner = null;
            _perfRuntimeText = null;
            _perfRuntimeActionBtn = null;
            _perfTierGrid = null;
            _pageGeneration++;
            _contentHost.Children.Clear();
            _anchors.Clear();
            CurrentSection.Build();
            if (_activeTab == TabAppearance || _activeTab == TabThemes) UpdateLivePreviewStrip(false);
            UpdateResponsiveGrids();
            RestorePosition(savedOffset);
        }
    }
}
