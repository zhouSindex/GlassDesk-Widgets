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
        private void BuildWidgetsPage()
        {
            GlassDeskConfig cfg = _host.Config;
            if (cfg.MusicWidget == null) cfg.MusicWidget = MusicWidgetSettings.CreateDefault();
            if (cfg.ClockWidget == null) cfg.ClockWidget = ClockWidgetSettings.CreateDefault();

            StackPanel widgetsCard = AddCard(L.T("studio_music"));
            AddToggleRow(widgetsCard,
                L.T("set_music_enable_title"),
                L.T("set_music_enable_desc"),
                cfg.MusicWidget.Enabled,
                delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { _host.SetMusicWidgetEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                    RebuildActivePage(true);
                });
            if (cfg.MusicWidget.Enabled)
            {
                string[] mModes = new string[] { "bars", "wave", "ring" };
                int curMIdx = (cfg.MusicWidget.VisualMode == "wave") ? 1 : ((cfg.MusicWidget.VisualMode == "ring") ? 2 : 0);
                AddPillGroupRow(widgetsCard, L.T("music_menu_mode"),
                    new string[] { L.T("music_mode_bars"), L.T("music_mode_wave"), L.T("music_mode_ring") },
                    curMIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.MusicWin != null) _host.MusicWin.SetVisualMode(mModes[Math.Max(0, Math.Min(2, idx))]); }
                    finally { _inInternalLivePreview = false; }
                });

                string[] mCols = new string[] { "auto", "cyber", "btth", "aurora" };
                int curCIdx = 0;
                for (int i = 0; i < mCols.Length; i++) if (string.Equals(cfg.MusicWidget.ColorScheme, mCols[i], StringComparison.OrdinalIgnoreCase)) curCIdx = i;
                AddPillGroupRow(widgetsCard, L.T("music_menu_color"),
                    new string[] { L.T("music_color_auto"), L.T("music_color_cyber"), L.T("music_color_btth"), L.T("music_color_aurora") },
                    curCIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.MusicWin != null) _host.MusicWin.SetColorScheme(mCols[Math.Max(0, Math.Min(3, idx))]); }
                    finally { _inInternalLivePreview = false; }
                });
            }


            widgetsCard = AddCard(L.T("studio_clock"));
            AddToggleRow(widgetsCard,
                L.T("set_clock_enable_title"),
                L.T("set_clock_enable_desc"),
                cfg.ClockWidget.Enabled,
                delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { _host.SetClockWidgetEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                    RebuildActivePage(true);
                });
            if (cfg.ClockWidget.Enabled)
            {
                string[] cStyles = new string[] { "glass", "neon", "minimal" };
                int curSIdx = (cfg.ClockWidget.Style == "neon") ? 1 : ((cfg.ClockWidget.Style == "minimal") ? 2 : 0);
                AddPillGroupRow(widgetsCard, L.T("clock_menu_style"),
                    new string[] { L.T("clock_style_glass"), L.T("clock_style_neon"), L.T("clock_style_minimal") },
                    curSIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.ClockWin != null) _host.ClockWin.SetStyle(cStyles[Math.Max(0, Math.Min(2, idx))]); }
                    finally { _inInternalLivePreview = false; }
                });
                AddToggleRow(widgetsCard, L.T("clock_opt_24h"), L.T("clock_opt_24h_desc"), cfg.ClockWidget.Use24Hour, delegate(bool v)
                {
                    cfg.ClockWidget.Use24Hour = v;
                    if (_host.ClockWin != null) _host.ClockWin.ApplyLanguage();
                    AppDataStore.Save(cfg);
                });
                AddToggleRow(widgetsCard, L.T("clock_opt_seconds"), L.T("clock_opt_seconds_desc"), cfg.ClockWidget.ShowSeconds, delegate(bool v)
                {
                    cfg.ClockWidget.ShowSeconds = v;
                    if (_host.ClockWin != null) _host.ClockWin.ApplyLanguage();
                    AppDataStore.Save(cfg);
                });
                AddToggleRow(widgetsCard, L.T("clock_opt_lunar"), L.T("clock_opt_lunar_desc"), cfg.ClockWidget.ShowLunar, delegate(bool v)
                {
                    cfg.ClockWidget.ShowLunar = v;
                    if (_host.ClockWin != null) _host.ClockWin.ApplyLanguage();
                    AppDataStore.Save(cfg);
                });
            }


            widgetsCard = AddCard(L.T("studio_quota"));
            if (cfg.AiQuotaWidget == null) cfg.AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            AddToggleRow(widgetsCard,
                L.T("set_aiq_enable_title"),
                L.T("set_aiq_enable_desc"),
                cfg.AiQuotaWidget.Enabled,
                delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { _host.SetAiQuotaWidgetEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                    RebuildActivePage(true);
                });
            if (cfg.AiQuotaWidget.Enabled)
            {
                AddToggleRow(widgetsCard, L.T("set_aiq_autocli_title"), L.T("set_aiq_autocli_desc"), cfg.AiQuotaWidget.AutoSyncLocalCli, delegate(bool v)
                {
                    cfg.AiQuotaWidget.AutoSyncLocalCli = v;
                    AppDataStore.Save(cfg);
                    if (_host.AiQuotaWin != null)
                    {
                        _host.AiQuotaWin.UpdatePolling();
                        if (v) _host.AiQuotaWin.TriggerPollNow();
                    }
                });
                int[] pollOpts = new int[] { 1, 3, 5, 15 };
                int pollIdx = 1;
                for (int pi = 0; pi < pollOpts.Length; pi++) if (cfg.AiQuotaWidget.RefreshIntervalMinutes == pollOpts[pi]) pollIdx = pi;
                AddPillGroupRow(widgetsCard, L.T("set_aiq_poll_label"),
                    new string[] { "1m", "3m", "5m", "15m" },
                    pollIdx, delegate(int idx)
                {
                    cfg.AiQuotaWidget.RefreshIntervalMinutes = pollOpts[Math.Max(0, Math.Min(3, idx))];
                    if (_host.AiQuotaWin != null) _host.AiQuotaWin.UpdatePolling();
                    AppDataStore.Save(cfg);
                });
                AddToggleRow(widgetsCard, L.T("aiq_menu_compact"), L.T("set_aiq_compact_desc"), cfg.AiQuotaWidget.CompactMode, delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.AiQuotaWin != null) _host.AiQuotaWin.SetCompactMode(v); }
                    finally { _inInternalLivePreview = false; }
                });
                int curDispIdx = (AiQuotaWidgetSettings.NormalizeDisplayMode(cfg.AiQuotaWidget.DisplayMode) == "tabs") ? 1 : 0;
                AddPillGroupRow(widgetsCard, L.T("aiq_menu_display_mode"),
                    new string[] { L.T("aiq_mode_all"), L.T("aiq_mode_tabs") },
                    curDispIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.AiQuotaWin != null) _host.AiQuotaWin.SetDisplayMode(idx == 1 ? "tabs" : "all"); }
                    finally { _inInternalLivePreview = false; }
                });
                AddActionRow(widgetsCard, L.T("aiq_menu_accounts"), L.T("set_aiq_mgr_desc"), L.T("aiq_btn_accounts"), true, false, IconTarget, delegate
                {
                    if (_host.AiQuotaWin != null) _host.AiQuotaWin.OpenAccountManagerDialog("");
                });
            }

            widgetsCard = AddCard(L.T("studio_sysmon"));
            if (cfg.SystemMonitorWidget == null) cfg.SystemMonitorWidget = SystemMonitorWidgetSettings.CreateDefault();
            AddToggleRow(widgetsCard,
                L.T("set_sysmon_enable_title"),
                L.T("set_sysmon_enable_desc"),
                cfg.SystemMonitorWidget.Enabled,
                delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { _host.SetSystemMonitorWidgetEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                    RebuildActivePage(true);
                });
            if (cfg.SystemMonitorWidget.Enabled)
            {
                string[] gpuModes = new string[] { "auto", "discrete", "integrated" };
                string curGpuMode = SystemMonitorWidgetSettings.NormalizeGpuSelectionMode(cfg.SystemMonitorWidget.GpuSelectionMode);
                int curGpuIdx = (curGpuMode == "discrete") ? 1 : ((curGpuMode == "integrated") ? 2 : 0);
                AddPillGroupRow(widgetsCard, L.T("sysmon_menu_gpu_mode"),
                    new string[] { L.T("sysmon_gpu_auto"), L.T("sysmon_gpu_discrete"), L.T("sysmon_gpu_integrated") },
                    curGpuIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.SystemMonitorWin != null) _host.SystemMonitorWin.SetGpuSelectionMode(gpuModes[Math.Max(0, Math.Min(2, idx))]); }
                    finally { _inInternalLivePreview = false; }
                });
                AddToggleRow(widgetsCard, L.T("sysmon_opt_curves"), L.T("set_sysmon_curves_desc"), cfg.SystemMonitorWidget.ShowSparklines, delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.SystemMonitorWin != null) _host.SystemMonitorWin.SetShowSparklines(v); }
                    finally { _inInternalLivePreview = false; }
                });
                AddToggleRow(widgetsCard, L.T("sysmon_opt_vram"), L.T("set_sysmon_vram_desc"), cfg.SystemMonitorWidget.ShowVram, delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.SystemMonitorWin != null) _host.SystemMonitorWin.SetShowVram(v); }
                    finally { _inInternalLivePreview = false; }
                });
                AddToggleRow(widgetsCard, L.T("sysmon_opt_alerts"), L.T("set_sysmon_alerts_desc"), cfg.SystemMonitorWidget.SmartAlertsEnabled, delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.SystemMonitorWin != null) _host.SystemMonitorWin.SetSmartAlertsEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                });
                AddToggleRow(widgetsCard, L.T("sysmon_menu_compact"), L.T("set_sysmon_compact_desc"), cfg.SystemMonitorWidget.CompactMode, delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.SystemMonitorWin != null) _host.SystemMonitorWin.SetCompactMode(v); }
                    finally { _inInternalLivePreview = false; }
                });
                AddActionRow(widgetsCard, L.T("sysmon_menu_opt_light"), L.T("set_sysmon_opt_light_desc"), L.T("sysmon_opt_light_short"), true, false, IconPulse, delegate
                {
                    if (_host.SystemMonitorWin != null) _host.SystemMonitorWin.TriggerLightOptimize();
                });
                AddActionRow(widgetsCard, L.T("sysmon_menu_opt_std"), L.T("set_sysmon_opt_std_desc"), L.T("sysmon_opt_std_short"), true, false, IconTarget, delegate
                {
                    if (_host.SystemMonitorWin != null) _host.SystemMonitorWin.OpenStandardOptimizeDialog();
                });
            }
        }
    }
}
