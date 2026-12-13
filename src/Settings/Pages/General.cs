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
        private void BuildGeneralPage()
        {
            GlassDeskConfig cfg = _host.Config;
            ConveyorWindow dockWin = GetSelectedDockWin();
            DockSettings primaryDock = (cfg.Docks != null && cfg.Docks.Count > 0) ? cfg.Docks[0] : cfg.Dock;
            // Card 1: Startup & Background
            StackPanel startupCard = AddCard(L.T("set_card_startup"));
            AddToggleRow(startupCard,
                L.T("set_gen_startup_title") + " · " + L.T("set_apply_effect_hint"),
                L.T("set_gen_startup_desc"),
                _draftStartupEnabled,
                delegate(bool v)
                {
                    _draftStartupEnabled = v;
                    RefreshDraftIndicators();
                });
            AddToggleRow(startupCard, L.T("setup_s3_expand_title"), L.T("setup_s3_expand_desc"), cfg.StartExpandedOnBoot, delegate(bool v)
            {
                RunSystemLivePreview(delegate { cfg.StartExpandedOnBoot = v; });
            });
            ToggleButton autoCollectTb = AddToggleRow(startupCard,
                L.T("set_dock_autocollect_title"),
                L.T("set_dock_autocollect_desc"),
                primaryDock != null && primaryDock.AutoCollectAndRestoreDesktop,
                delegate(bool v)
                {
                    if (primaryDock == null) return;
                    RunSystemLivePreview(delegate
                    {
                        primaryDock.AutoCollectAndRestoreDesktop = v;
                        if (cfg.Dock != null) cfg.Dock.AutoCollectAndRestoreDesktop = v;
                        _host.SyncWatchdogState();
                    });
                });
            ToggleButton watchdogTb = AddToggleRow(startupCard,
                L.T("watchdog_title"),
                L.T("watchdog_desc"),
                primaryDock != null && primaryDock.WatchdogRestoreOnKill,
                delegate(bool v)
                {
                    if (primaryDock == null) return;
                    RunSystemLivePreview(delegate
                    {
                        primaryDock.WatchdogRestoreOnKill = v;
                        if (cfg.Dock != null) cfg.Dock.WatchdogRestoreOnKill = v;
                        _host.SyncWatchdogState();
                    });
                });
            if (primaryDock == null)
            {
                autoCollectTb.IsEnabled = false;
                watchdogTb.IsEnabled = false;
            }

            // Card 3: Display & Position (including Windows System Taskbar Keep / Auto-Hide / Off + Multi-Monitor Recovery)
            int screenCount = 1;
            try { screenCount = Forms.Screen.AllScreens.Length; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            double dpiX, dpiY;
            NativeMethods.GetVisualDpiScale(this, out dpiX, out dpiY);
            Rect priWa = NativeMethods.GetPrimaryWorkAreaDip(this);
            string dispSummary = L.F("set_disp_summary", screenCount, (int)Math.Round(priWa.Width), (int)Math.Round(priWa.Height), (int)Math.Round(dpiX * 100.0));
            StackPanel dispCard = AddCard(L.T("set_grp_display_title"), dispSummary);

            string[] tbModeKeys = new string[] { SystemTaskbarManager.ModeKeep, SystemTaskbarManager.ModeAutoHide, SystemTaskbarManager.ModeHide };
            string curTbMode = SystemTaskbarManager.NormalizeMode(cfg.SystemTaskbarMode);
            int tbIdx = (curTbMode == SystemTaskbarManager.ModeAutoHide) ? 1 : ((curTbMode == SystemTaskbarManager.ModeHide) ? 2 : 0);
            AddPillGroupRow(dispCard, L.T("set_sys_tb_mode_label"),
                new string[] { L.T("set_sys_tb_keep"), L.T("set_sys_tb_autohide"), L.T("set_sys_tb_hide") },
                tbIdx, delegate(int idx)
            {
                string picked = tbModeKeys[Math.Max(0, Math.Min(2, idx))];
                RunSystemLivePreview(delegate
                {
                    _host.SetSystemTaskbarMode(picked, true, false);
                });
            });
            TextBlock tbHint = Txt(L.T("set_sys_tb_mode_desc") + "\n" + L.T("set_sys_tb_hotkey_hint"), DesignTokens.FontCaption, TextSecondary, 8);
            tbHint.Margin = new Thickness(0, 0, 0, DesignTokens.Space3);
            dispCard.Children.Add(tbHint);

            var positions = AddCard(L.T("studio_position"));
            AddActionRow(positions, L.T("tray_move_to_primary"), null, L.T("tray_move_to_primary"), true, false, IconTarget, delegate { _host.MoveAllWidgetsToPrimaryScreen(); });
            var center = AddActionRow(positions, L.T("set_dock_center_btn"), null, L.T("set_dock_center_btn"), false, false, IconTarget, delegate { if (dockWin != null) dockWin.ResetPositionToTopCenter(); });
            center.IsEnabled = dockWin != null;
            var snap = AddActionRow(positions, L.T("set_box_snap_btn"), null, L.T("set_box_snap_btn"), false, false, IconTarget, delegate { if (_host.BoxWin != null) _host.BoxWin.SnapToTopRight(); });
            snap.IsEnabled = _host.BoxWin != null;
            AddActionRow(positions, L.T("set_gen_reset_pos_btn"), null, L.T("set_gen_reset_pos_btn"), false, false, IconReset, delegate { _host.ResetAllPositions(); });
        }
    }
}
