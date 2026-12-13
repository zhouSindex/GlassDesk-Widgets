using System;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void UpdateTheme(bool fromDock, ThemeSettings nextTheme, bool syncAll, bool syncTaskbar)
        {
            bool wasSyncTaskbar = Config.GlobalTheme.SyncTaskbar;
            Config.GlobalTheme.SyncAll = syncAll;
            Config.GlobalTheme.SyncTaskbar = syncTaskbar;

            if (syncAll)
            {
                Config.GlobalTheme.ColorPreset = nextTheme.ColorPreset;
                Config.GlobalTheme.CustomHex = nextTheme.CustomHex;
                Config.GlobalTheme.FrostLevel = nextTheme.FrostLevel;
                Config.GlobalTheme.CustomOpacity = nextTheme.CustomOpacity;
                Config.GlobalTheme.BorderMode = nextTheme.BorderMode;
                Config.GlobalTheme.BorderCustomHex = nextTheme.BorderCustomHex;
                Config.GlobalTheme.BorderLaceStyle = ThemeEngine.NormalizeLaceStyle(nextTheme.BorderLaceStyle);
                Config.GlobalTheme.FeatherBlend = nextTheme.FeatherBlend;
                Config.GlobalTheme.GlassMaterial = string.IsNullOrEmpty(nextTheme.GlassMaterial) ? "frosted" : nextTheme.GlassMaterial;

                for (int i = 0; i < Config.Docks.Count; i++)
                {
                    if (!Config.Docks[i].UseCustomStyle)
                    {
                        Config.Docks[i].LocalTheme = nextTheme.Clone();
                    }
                }
                Config.FileBox.LocalTheme = nextTheme.Clone();
            }
            else
            {
                if (fromDock)
                {
                    Config.Dock.LocalTheme = nextTheme.Clone();
                    Config.GlobalTheme.ColorPreset = nextTheme.ColorPreset;
                    Config.GlobalTheme.CustomHex = nextTheme.CustomHex;
                    Config.GlobalTheme.FrostLevel = nextTheme.FrostLevel;
                    Config.GlobalTheme.CustomOpacity = nextTheme.CustomOpacity;
                    Config.GlobalTheme.BorderMode = nextTheme.BorderMode;
                    Config.GlobalTheme.BorderCustomHex = nextTheme.BorderCustomHex;
                    Config.GlobalTheme.BorderLaceStyle = ThemeEngine.NormalizeLaceStyle(nextTheme.BorderLaceStyle);
                    Config.GlobalTheme.FeatherBlend = nextTheme.FeatherBlend;
                    Config.GlobalTheme.GlassMaterial = string.IsNullOrEmpty(nextTheme.GlassMaterial) ? "frosted" : nextTheme.GlassMaterial;
                }
                else
                {
                    Config.FileBox.LocalTheme = nextTheme.Clone();
                }
            }

            if (syncTaskbar && (syncAll || fromDock || !wasSyncTaskbar))
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            else if (wasSyncTaskbar && !syncTaskbar)
            {
                ThemeEngine.RestoreTaskbarAsync(true);
            }

            AppDataStore.Save(Config);

            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            UpdateTrayIconColor();
        }

        public void UpdateDockTheme(ConveyorWindow targetDock, ThemeSettings nextTheme, bool syncAll, bool syncTaskbar)
        {
            if (targetDock != null && targetDock.DockCfg.UseCustomStyle)
            {
                if (Config.Docks != null && Config.Docks.Count <= 1)
                {
                    targetDock.DockCfg.UseCustomStyle = false;
                    UpdateTheme(true, nextTheme, syncAll, syncTaskbar);
                    NotifySettingsChanged();
                    return;
                }
                targetDock.DockCfg.LocalTheme = nextTheme.Clone();
                AppDataStore.Save(Config);
                targetDock.ApplyTheme();
                NotifySettingsChanged();
                return;
            }
            UpdateTheme(true, nextTheme, syncAll, syncTaskbar);
            NotifySettingsChanged();
        }

        public void UpdateFestivalSettings(bool enabled, string mode)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            Config.Festival.Enabled = enabled;
            if (!string.IsNullOrEmpty(mode)) Config.Festival.Mode = mode;
            FestivalEngine.ActiveSettings = Config.Festival;

            AppDataStore.Save(Config);

            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
        }

        public void UpdateFestivalRegion(string regionCode)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            Config.Festival.RegionOverride = string.IsNullOrEmpty(regionCode) ? "auto" : regionCode;
            FestivalEngine.ActiveSettings = Config.Festival;
            AppDataStore.Save(Config);
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
        }

        public void UpdateStarryPhaseOverride(string phaseOverride)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            Config.Festival.StarryPhaseOverride = StarryThemeRenderer.NormalizePhaseOverride(phaseOverride);
            FestivalEngine.ActiveSettings = Config.Festival;
            _lastObservedStarryDay = StarryThemeRenderer.IsCurrentDay();
            ThemeEngine.ClearStyleCache();
            AppDataStore.Save(Config);
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
            NotifySettingsChanged();
        }

        public void UpdateFestivalDecorScale(int percent, bool deferredSave)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            int normalized = FestivalEngine.NormalizeDecorScalePercent(percent);
            if (Config.Festival.DecorScalePercent == normalized && deferredSave) return;
            Config.Festival.DecorScalePercent = normalized;
            FestivalEngine.ActiveSettings = Config.Festival;
            if (deferredSave) AppDataStore.SaveDeferred(Config, 250);
            else AppDataStore.Save(Config);
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
        }

        private void StartStarryPhaseMonitor()
        {
            _lastObservedStarryDay = StarryThemeRenderer.IsCurrentDay();
            _lastObservedAutoFestKey = FestivalEngine.ResolveActiveFestivalKey(Config != null ? Config.Festival : null) ?? "none";
            // Group E5: Exact 06:00 / 18:00 wall-clock alarm via unified AppScheduler (replaces 60s polling!)
            ScheduleNextDayNightCheck();
        }

        private void ScheduleNextDayNightCheck()
        {
            TimeSpan delay = AppScheduler.ComputeNextDayNightDelay(DateTime.Now);
            AppScheduler.ScheduleOnce("starry_day_night", delay, delegate
            {
                EvaluateStarryAndFestivalBoundary();
                ScheduleNextDayNightCheck();
            });
        }

        private void EvaluateStarryAndFestivalBoundary()
        {
            if (Config == null || FestivalEngine.PreviewSettings != null) return;
            FestivalEngine.ActiveSettings = Config.Festival;
            bool changed = false;
            if (StarryThemeRenderer.IsStarryActive())
            {
                bool nowDay = StarryThemeRenderer.IsCurrentDay();
                if (nowDay != _lastObservedStarryDay)
                {
                    _lastObservedStarryDay = nowDay;
                    changed = true;
                }
            }
            string curAutoKey = FestivalEngine.ResolveActiveFestivalKey(Config.Festival) ?? "none";
            if (!string.Equals(curAutoKey, _lastObservedAutoFestKey, StringComparison.OrdinalIgnoreCase))
            {
                _lastObservedAutoFestKey = curAutoKey;
                changed = true;
            }
            if (!changed) return;
            ThemeEngine.ClearStyleCache();
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme != null && Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
            if (_settingsWin != null && _settingsWin.IsVisible) _settingsWin.RefreshRuntimeStatusOnly();
        }
    }
}
