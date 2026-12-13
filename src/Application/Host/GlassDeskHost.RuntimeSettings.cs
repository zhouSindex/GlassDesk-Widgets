using System;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void UpdatePerformanceSettings(int targetFps, bool smoothMode, bool deferredSave)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            Config.Performance.TargetFps = RenderPerformance.NormalizeTargetFps(targetFps);
            Config.Performance.SmoothMode = smoothMode;
            RenderPerformance.ApplyManualFpsToSettings(Config.Performance, Config.Performance.TargetFps);
            Config.PerformancePreset = Config.Performance.Preset;
            // Honor explicit manual FPS change during current battery session instead of leaving user stuck in 30 FPS
            if (RenderPerformance.IsOnBatteryPower && (Config.Performance.TargetFps == 0 || Config.Performance.TargetFps > 30))
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(true);
            }
            RenderPerformance.ApplySettings(Config.Performance);
            if (deferredSave) AppDataStore.SaveDeferred(Config, 300);
            else AppDataStore.Save(Config);
        }

        public void ApplyPerformancePreset(string presetKey)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            RenderPerformance.ApplyPresetToSettings(Config.Performance, presetKey);
            Config.PerformancePreset = Config.Performance.Preset;
            // Honor user's explicit tier click immediately on battery; re-arms automatically on next AC plug/unplug
            bool isLow = string.Equals(Config.Performance.Preset, RenderPerformance.TierLow, StringComparison.OrdinalIgnoreCase);
            if (RenderPerformance.IsOnBatteryPower)
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(!isLow);
            }
            RenderPerformance.ApplySettings(Config.Performance);
            AppDataStore.Save(Config);
        }

        public void UpdatePerformanceFlags(bool pauseOnLock, bool avoidFullscreen, bool batteryAutoLow)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            bool reEnabledBattery = !Config.Performance.BatteryAutoLowPower && batteryAutoLow;
            Config.Performance.PauseOnLockScreen = pauseOnLock;
            Config.Performance.AvoidFullscreenFocus = avoidFullscreen;
            Config.Performance.BatteryAutoLowPower = batteryAutoLow;
            if (reEnabledBattery || !batteryAutoLow)
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(false);
            }
            RenderPerformance.ApplySettings(Config.Performance);
            RenderPerformance.RefreshBatteryStatus();
            if (!avoidFullscreen)
            {
                for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].SetFullscreenSuppressed(false);
                if (_boxWin != null) _boxWin.SetFullscreenSuppressed(false);
                if (_musicWin != null) _musicWin.SetFullscreenSuppressed(false);
                if (_clockWin != null) _clockWin.SetFullscreenSuppressed(false);
                if (_aiQuotaWin != null) _aiQuotaWin.SetFullscreenSuppressed(false);
                if (_sysMonWin != null) _sysMonWin.SetFullscreenSuppressed(false);
            }
            AppDataStore.SaveDeferred(Config, 250);
        }

        public void UpdateAudioSettings(int volumePercent, bool muted, bool deferredSave)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            Config.Performance.AudioVolumePercent = Math.Max(0, Math.Min(100, volumePercent));
            Config.Performance.SoundMuted = muted;
            RenderPerformance.ApplySettings(Config.Performance);
            NaiwaAudioPlayer.ApplyVolumeLive();
            if (deferredSave) AppDataStore.SaveDeferred(Config, 250);
            else AppDataStore.Save(Config);
        }

        public void UpdateAutoUpdateSettings(bool enabled, int intervalHours, bool useMirror)
        {
            if (Config.Update == null) Config.Update = UpdateSettings.CreateDefault();
            Config.Update.AutoUpdateEnabled = enabled;
            Config.Update.CheckIntervalHours = Math.Max(1, Math.Min(720, intervalHours));
            Config.Update.UseMirrorFallback = useMirror;
            AppDataStore.SaveDeferred(Config, 250);
        }

        public void SetSystemTaskbarMode(string mode, bool showNoticeIfFirstHide, bool saveConfig)
        {
            string norm = SystemTaskbarManager.NormalizeMode(mode);
            if (Config != null)
            {
                Config.SystemTaskbarMode = norm;
            }
            SystemTaskbarManager.ApplyMode(norm);
            SyncWatchdogState();
            ScheduleMonitorRecovery();

            if (norm == SystemTaskbarManager.ModeHide && showNoticeIfFirstHide && Config != null && !Config.TaskbarHideNoticeShown)
            {
                Config.TaskbarHideNoticeShown = true;
                AppDataStore.Save(Config);
                BeginInvokeUI(delegate
                {
                    MessageBox.Show(
                        L.T("sys_tb_hide_notice_msg"),
                        L.T("sys_tb_hide_notice_title"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                });
            }
            else if (saveConfig && Config != null)
            {
                AppDataStore.Save(Config);
            }
        }

        public void ChangeLanguage(string langCode)
        {
            L.CurrentLanguage = langCode;
            Config.Language = L.CurrentLanguage;
            TextStyles.Activate(Config.Typography);
            AppDataStore.Save(Config);

            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyLanguage();
            if (_boxWin != null) _boxWin.ApplyLanguage();
            if (_clockWin != null) _clockWin.ApplyLanguage();
            if (_musicWin != null) _musicWin.ApplyLanguage();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyLanguage();
            if (_sysMonWin != null) _sysMonWin.ApplyLanguage();
            if (_settingsWin != null && _settingsWin.IsVisible) _settingsWin.RefreshFromExternalChange();
            if (_trayIcon != null)
            {
                string tip = L.T("tray_tip");
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _trayIcon.Text = tip;
            }
        }
    }
}
