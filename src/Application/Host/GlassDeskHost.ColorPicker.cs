using System;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void OpenLiveCustomColorPicker(bool fromDock)
        {
            OpenLiveCustomColorPickerInternal(fromDock, fromDock ? DockWin : null);
        }

        public void OpenLiveCustomColorPickerForDock(ConveyorWindow targetDock)
        {
            OpenLiveCustomColorPickerInternal(true, targetDock);
        }

        private void OpenLiveCustomColorPickerInternal(bool fromDock, ConveyorWindow targetDock)
        {
            bool singleCustomDock = (targetDock != null && targetDock.DockCfg.UseCustomStyle);
            bool syncAll = !singleCustomDock && Config.GlobalTheme.SyncAll;
            bool syncTb = !singleCustomDock && Config.GlobalTheme.SyncTaskbar;

            ThemeSettings origGlobal = Config.GlobalTheme.Clone();
            ThemeSettings[] origDocks = new ThemeSettings[Config.Docks.Count];
            for (int i = 0; i < Config.Docks.Count; i++) origDocks[i] = Config.Docks[i].LocalTheme.Clone();
            ThemeSettings origBox = Config.FileBox.LocalTheme.Clone();

            ThemeSettings active = singleCustomDock
                ? targetDock.DockCfg.LocalTheme
                : (syncAll ? Config.GlobalTheme : (fromDock && targetDock != null ? targetDock.DockCfg.LocalTheme : Config.FileBox.LocalTheme));
            byte initR, initG, initB;
            ThemeEngine.ResolveRgb(active.ColorPreset, active.CustomHex, out initR, out initG, out initB);

            int effPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            byte previewAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round(effPct * 2.55)));
            byte tbAlpha = previewAlpha;

            if (singleCustomDock)
            {
                targetDock.BeginLiveColorPreview();
            }
            else if (syncAll)
            {
                for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].BeginLiveColorPreview();
                if (_boxWin != null) _boxWin.BeginLiveColorPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.BeginLiveColorPreview();
                if (_musicWin != null) _musicWin.BeginLiveColorPreview();
                if (_clockWin != null) _clockWin.BeginLiveColorPreview();
                if (_sysMonWin != null) _sysMonWin.BeginLiveColorPreview();
            }
            else if (fromDock && targetDock != null)
            {
                targetDock.BeginLiveColorPreview();
            }
            else
            {
                if (_boxWin != null) _boxWin.BeginLiveColorPreview();
            }

            if (_taskbarDebounceTimer == null)
            {
                _taskbarDebounceTimer = new System.Windows.Threading.DispatcherTimer();
                _taskbarDebounceTimer.Interval = TimeSpan.FromMilliseconds(280);
                _taskbarDebounceTimer.Tick += delegate
                {
                    _taskbarDebounceTimer.Stop();
                    string hexToWrite = _pendingTaskbarHex;
                    if (!string.IsNullOrEmpty(hexToWrite))
                    {
                        ThemeEngine.SyncTaskbarFromRgbaAsync(hexToWrite, Config.GlobalTheme, true);
                    }
                };
            }

            Action<byte, byte, byte> pushLiveColor = delegate(byte r, byte g, byte b)
            {
                bool isDark = (previewAlpha <= 56) || ((0.299 * r + 0.587 * g + 0.114 * b) < 118.0);
                if (singleCustomDock)
                {
                    targetDock.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
                else if (syncAll)
                {
                    for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_boxWin != null) _boxWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_aiQuotaWin != null) _aiQuotaWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_musicWin != null) _musicWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_clockWin != null) _clockWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_sysMonWin != null) _sysMonWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (syncTb)
                    {
                        _pendingTaskbarHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, tbAlpha);
                        _taskbarDebounceTimer.Stop();
                        _taskbarDebounceTimer.Start();
                    }
                }
                else if (fromDock && targetDock != null)
                {
                    targetDock.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
                else
                {
                    if (_boxWin != null) _boxWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
            };

            LiveColorPickerWindow picker = new LiveColorPickerWindow(initR, initG, initB, pushLiveColor);
            pushLiveColor(initR, initG, initB);

            bool? res = picker.ShowDialog();

            if (_taskbarDebounceTimer != null) _taskbarDebounceTimer.Stop();
            _pendingTaskbarHex = null;

            if (res == true && picker.Confirmed)
            {
                ThemeSettings committed = active.Clone();
                committed.ColorPreset = "custom";
                committed.CustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);

                if (singleCustomDock)
                {
                    targetDock.DockCfg.LocalTheme = committed.Clone();
                }
                else if (syncAll)
                {
                    Config.GlobalTheme.ColorPreset = committed.ColorPreset;
                    Config.GlobalTheme.CustomHex = committed.CustomHex;
                    for (int i = 0; i < Config.Docks.Count; i++) if (!Config.Docks[i].UseCustomStyle) Config.Docks[i].LocalTheme = committed.Clone();
                    Config.FileBox.LocalTheme = committed.Clone();
                }
                else if (fromDock && targetDock != null) targetDock.DockCfg.LocalTheme = committed.Clone();
                else Config.FileBox.LocalTheme = committed.Clone();

                AppDataStore.Save(Config);
                for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].EndLiveColorPreview();
                if (_boxWin != null) _boxWin.EndLiveColorPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.EndLiveColorPreview();
                if (_musicWin != null) _musicWin.EndLiveColorPreview();
                if (_clockWin != null) _clockWin.EndLiveColorPreview();
                if (_sysMonWin != null) _sysMonWin.EndLiveColorPreview();
                if (syncAll && syncTb)
                {
                    ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                }
                UpdateTrayIconColor();
                NotifySettingsChanged();
            }
            else
            {
                Config.GlobalTheme = origGlobal;
                for (int i = 0; i < origDocks.Length && i < Config.Docks.Count; i++) Config.Docks[i].LocalTheme = origDocks[i];
                Config.FileBox.LocalTheme = origBox;
                for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].EndLiveColorPreview();
                if (_boxWin != null) _boxWin.EndLiveColorPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.EndLiveColorPreview();
                if (_musicWin != null) _musicWin.EndLiveColorPreview();
                if (_clockWin != null) _clockWin.EndLiveColorPreview();
                if (_sysMonWin != null) _sysMonWin.EndLiveColorPreview();
                if (syncAll && syncTb)
                {
                    ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                }
                UpdateTrayIconColor();
            }
        }

        public void OpenLiveCustomBorderPicker(bool fromDock)
        {
            OpenLiveCustomBorderPickerInternal(fromDock, fromDock ? DockWin : null);
        }

        public void OpenLiveCustomBorderPickerForDock(ConveyorWindow targetDock)
        {
            OpenLiveCustomBorderPickerInternal(true, targetDock);
        }

        private void OpenLiveCustomBorderPickerInternal(bool fromDock, ConveyorWindow targetDock)
        {
            bool singleCustomDock = (targetDock != null && targetDock.DockCfg.UseCustomStyle);
            bool syncAll = !singleCustomDock && Config.GlobalTheme.SyncAll;

            ThemeSettings active = singleCustomDock
                ? targetDock.DockCfg.LocalTheme
                : (syncAll ? Config.GlobalTheme : (fromDock && targetDock != null ? targetDock.DockCfg.LocalTheme : Config.FileBox.LocalTheme));
            byte initR, initG, initB;
            if (!ThemeEngine.TryParseHexRgb(active.BorderCustomHex, out initR, out initG, out initB))
            {
                initR = 255; initG = 255; initB = 255;
            }

            if (singleCustomDock) targetDock.BeginLiveBorderPreview();
            else if (syncAll)
            {
                for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].BeginLiveBorderPreview();
                if (_boxWin != null) _boxWin.BeginLiveBorderPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.BeginLiveBorderPreview();
                if (_musicWin != null) _musicWin.BeginLiveBorderPreview();
                if (_clockWin != null) _clockWin.BeginLiveBorderPreview();
                if (_sysMonWin != null) _sysMonWin.BeginLiveBorderPreview();
            }
            else if (fromDock && targetDock != null) targetDock.BeginLiveBorderPreview();
            else if (_boxWin != null) _boxWin.BeginLiveBorderPreview();

            Action<byte, byte, byte> pushLiveBorder = delegate(byte r, byte g, byte b)
            {
                if (singleCustomDock) targetDock.UpdateLiveBorderPreview(r, g, b);
                else if (syncAll)
                {
                    for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].UpdateLiveBorderPreview(r, g, b);
                    if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(r, g, b);
                    if (_aiQuotaWin != null) _aiQuotaWin.UpdateLiveBorderPreview(r, g, b);
                    if (_musicWin != null) _musicWin.UpdateLiveBorderPreview(r, g, b);
                    if (_clockWin != null) _clockWin.UpdateLiveBorderPreview(r, g, b);
                    if (_sysMonWin != null) _sysMonWin.UpdateLiveBorderPreview(r, g, b);
                }
                else if (fromDock && targetDock != null) targetDock.UpdateLiveBorderPreview(r, g, b);
                else if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(r, g, b);
            };

            LiveColorPickerWindow picker = new LiveColorPickerWindow(
                initR, initG, initB,
                pushLiveBorder,
                L.T("picker_border_title"),
                L.T("picker_border_sub"));

            pushLiveBorder(initR, initG, initB);

            bool? res = picker.ShowDialog();
            if (res == true && picker.Confirmed)
            {
                ThemeSettings committed = active.Clone();
                committed.BorderMode = ThemeEngine.IsLaceBorder(active) ? "lace" : "custom";
                committed.BorderCustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);

                if (singleCustomDock) targetDock.DockCfg.LocalTheme = committed.Clone();
                else if (syncAll)
                {
                    Config.GlobalTheme.BorderMode = committed.BorderMode;
                    Config.GlobalTheme.BorderCustomHex = committed.BorderCustomHex;
                    for (int i = 0; i < Config.Docks.Count; i++) if (!Config.Docks[i].UseCustomStyle) Config.Docks[i].LocalTheme = committed.Clone();
                    Config.FileBox.LocalTheme = committed.Clone();
                }
                else if (fromDock && targetDock != null) targetDock.DockCfg.LocalTheme = committed.Clone();
                else Config.FileBox.LocalTheme = committed.Clone();

                AppDataStore.Save(Config);
                NotifySettingsChanged();
            }

            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].EndLiveBorderPreview();
            if (_boxWin != null) _boxWin.EndLiveBorderPreview();
            if (_aiQuotaWin != null) _aiQuotaWin.EndLiveBorderPreview();
            if (_musicWin != null) _musicWin.EndLiveBorderPreview();
            if (_clockWin != null) _clockWin.EndLiveBorderPreview();
            if (_sysMonWin != null) _sysMonWin.EndLiveBorderPreview();
        }
    }
}
