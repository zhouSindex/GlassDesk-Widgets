using System;
using System.Collections.Generic;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public ConveyorWindow CreateNewConveyor(string name)
        {
            string cleanName = string.IsNullOrEmpty(name) ? L.F("set_dock_fallback_name", Config.Docks.Count + 1) : name.Trim();
            if (string.IsNullOrEmpty(cleanName)) cleanName = L.F("set_dock_fallback_name", Config.Docks.Count + 1);

            Rect wa = SystemParameters.WorkArea;
            DockSettings dCfg = DockSettings.CreateDefault();
            dCfg.Id = "dock-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            dCfg.Name = cleanName;
            dCfg.ShowNameBadge = true;
            dCfg.UseCustomStyle = false;
            dCfg.AutoCollectAndRestoreDesktop = false;
            dCfg.Width = 680;
            dCfg.Left = Math.Round(wa.Left + (wa.Width - dCfg.Width) * 0.5);
            dCfg.Top = Math.Round(wa.Top + 14.0 + ((Config.Docks.Count % 5) * 112.0));
            if (dCfg.Top + 104.0 > wa.Bottom) dCfg.Top = wa.Top + 120.0;
            dCfg.LocalTheme = Config.GlobalTheme.Clone();

            Config.Docks.Add(dCfg);
            AppDataStore.Save(Config);

            ConveyorWindow win = new ConveyorWindow(this, dCfg);
            _dockWins.Add(win);
            win.Show();
            win.ApplyLanguage();
            win.ApplyTheme();
            win.ApplyPinMode();
            NotifySettingsChanged();
            return win;
        }

        public ConveyorWindow PromptCreateNewConveyor()
        {
            SetExternalGuardAllDocks(true);
            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            try
            {
                string defName = L.F("set_dock_fallback_name", Config.Docks.Count + 1);
                SimpleInputDialog dlg = new SimpleInputDialog(L.T("dlg_new_dock_title"), L.T("dlg_new_dock_prompt"), defName);
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
                {
                    return CreateNewConveyor(dlg.InputText);
                }
            }
            finally
            {
                SetExternalGuardAllDocks(false);
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
            }
            return null;
        }

        public void PromptRenameConveyor(ConveyorWindow win)
        {
            if (win == null) return;
            SetExternalGuardAllDocks(true);
            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            try
            {
                SimpleInputDialog dlg = new SimpleInputDialog(L.T("dlg_rename_dock_title"), L.T("dlg_rename_dock_prompt"), win.DockCfg.Name ?? L.T("dock_default_name"));
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
                {
                    string nm = dlg.InputText.Trim();
                    if (!string.IsNullOrEmpty(nm))
                    {
                        win.DockCfg.Name = nm;
                        win.RefreshNameBadge();
                        AppDataStore.Save(Config);
                        NotifySettingsChanged();
                    }
                }
            }
            finally
            {
                SetExternalGuardAllDocks(false);
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
            }
        }

        public bool DeleteConveyor(ConveyorWindow win, bool promptUser)
        {
            if (win == null || Config.Docks.Count <= 1)
            {
                if (promptUser)
                {
                    MessageBox.Show(L.T("dlg_del_dock_min_msg"), L.T("msg_tip"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                return false;
            }

            List<DockItemConfig> desktopItems = new List<DockItemConfig>();
            if (win.DockCfg.Items != null)
            {
                for (int i = 0; i < win.DockCfg.Items.Count; i++)
                {
                    if (win.DockCfg.Items[i].IsFileSystem && win.DockCfg.Items[i].RemovedFromDesktop) desktopItems.Add(win.DockCfg.Items[i]);
                }
            }

            if (promptUser)
            {
                string msg = (desktopItems.Count > 0)
                    ? L.F("dlg_del_dock_msg_items", win.DockCfg.Name, desktopItems.Count)
                    : L.F("dlg_del_dock_msg", win.DockCfg.Name);
                if (MessageBox.Show(msg, L.T("dlg_del_dock_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    return false;
                }
            }

            if (desktopItems.Count > 0)
            {
                List<DockItemConfig> restored = new List<DockItemConfig>();
                List<string> restoredPaths = new List<string>();
                int failedCount = 0;
                for (int i = 0; i < desktopItems.Count; i++)
                {
                    string wp;
                    if (DockShortcuts.HasOtherOwner(Config, desktopItems[i], win.DockCfg)) continue;
                    if (AppDataStore.RestoreShortcutToDesktop(desktopItems[i], out wp))
                    {
                        restored.Add(desktopItems[i]);
                        restoredPaths.Add(wp);
                    }
                    else
                    {
                        failedCount++;
                    }
                }
                if (restored.Count > 0)
                {
                    DesktopIconPositioner.RestorePositionsOnDesktop(restored, restoredPaths);
                }
                if (failedCount > 0)
                {
                    AppDataStore.Save(Config);
                    MessageBox.Show(
                        L.F("restore_fail_delete_dock", failedCount),
                        L.T("msg_warn_title"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return false;
                }
            }

            win.ForceClose();
            _dockWins.Remove(win);
            Config.Docks.Remove(win.DockCfg);
            if (Config.Docks.Count > 0)
            {
                Config.Dock = Config.Docks[0];
                foreach (var removed in desktopItems)
                {
                    string name = AppDataStore.CleanDisplayName(removed.OriginalDesktopPath);
                    if (!string.IsNullOrEmpty(name) && !Config.Dock.ExcludedShortcutNames.Contains(name))
                        Config.Dock.ExcludedShortcutNames.Add(name);
                }
            }
            AppDataStore.Save(Config);
            SyncWatchdogState();
            NotifySettingsChanged();
            return true;
        }

        public void ToggleConveyorCustomStyle(ConveyorWindow win, bool useCustom)
        {
            if (win == null) return;
            if (useCustom && !win.DockCfg.UseCustomStyle)
            {
                win.DockCfg.LocalTheme = Config.GlobalTheme.Clone();
            }
            win.DockCfg.UseCustomStyle = useCustom;
            AppDataStore.Save(Config);
            win.ApplyTheme();
            NotifySettingsChanged();
        }
    }
}
