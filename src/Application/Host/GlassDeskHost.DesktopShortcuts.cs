using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void CaptureAndPinDesktopLayoutInteractive()
        {
            int liveCount;
            DesktopLayoutSnapshot snap = DesktopLayoutManager.CaptureAndMergeSnapshot(true, out liveCount);
            if (snap == null)
            {
                MessageBox.Show(L.T("layout_not_saved"), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DesktopLayoutManager.SyncDockItemsFromSnapshot(Config, snap);
            AppDataStore.Save(Config);

            int hiddenCount = 0;
            for (int d = 0; d < Config.Docks.Count; d++)
            {
                List<DockItemConfig> items = Config.Docks[d].Items;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].IsFileSystem && items[i].RemovedFromDesktop) hiddenCount++;
                }
            }

            if (liveCount <= 0)
            {
                MessageBox.Show(L.T("layout_capture_empty"), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else if (hiddenCount > 0)
            {
                MessageBox.Show(L.F("layout_capture_partial", liveCount, hiddenCount), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(L.F("layout_capture_ok", liveCount), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void AutoCollectDesktopShortcutsOnStartup()
        {
            // Capture authoritative full-desktop layout snapshot via official IFolderView2 COM (SysListView32 fallback)
            int liveDesktopCount;
            DesktopLayoutSnapshot snap = DesktopLayoutManager.CaptureAndMergeSnapshot(false, out liveDesktopCount);
            if (snap == null)
            {
                DesignTokens.ShowToast(L.T("layout_not_saved"), null, null, 6000);
                return;
            }

            List<DesktopShortcutCandidate> candidates = AppDataStore.ScanRawDesktopShortcuts();
            if (candidates.Count == 0)
            {
                DesktopLayoutManager.SyncDockItemsFromSnapshot(Config, snap);
                return;
            }

            Dictionary<string, System.Drawing.Point> posMap = DesktopIconPositioner.CaptureAllDesktopIconPositions();
            HashSet<string> excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DockSettings dock in Config.Docks)
                if (dock != null && dock.ExcludedShortcutNames != null) excluded.UnionWith(dock.ExcludedShortcutNames);

            var sources = new List<string>();
            foreach (var candidate in candidates)
                if (!candidate.IsPublicDesktop && !excluded.Contains(candidate.Name)) sources.Add(candidate.SourcePath);
            DockShortcuts.Import(Config, Config.Dock, sources, true, true, delegate(DockItemConfig entry)
            {
                CaptureShortcutPosition(entry, snap, posMap);
            });

            DesktopLayoutManager.SyncDockItemsFromSnapshot(Config, snap);
            AppDataStore.Save(Config);
        }

        private static void CaptureShortcutPosition(DockItemConfig entry, DesktopLayoutSnapshot snap,
            Dictionary<string, System.Drawing.Point> posMap)
        {
            DesktopIconRecord rec = DesktopLayoutManager.FindRecordForDockItem(snap, entry);
            System.Drawing.Point pt;
            if (rec != null && rec.IsPinnedOriginal)
            {
                entry.OrigDesktopX = rec.X;
                entry.OrigDesktopY = rec.Y;
                entry.HasOrigPos = true;
            }
            else if (TryFindIconPos(posMap, entry.Name, entry.SourceFullPath, out pt))
            {
                entry.OrigDesktopX = pt.X;
                entry.OrigDesktopY = pt.Y;
                entry.HasOrigPos = true;
            }
        }

        private static bool TryFindIconPos(Dictionary<string, System.Drawing.Point> posMap, string cleanName, string fullPath, out System.Drawing.Point pt)
        {
            pt = new System.Drawing.Point();
            if (posMap == null || posMap.Count == 0) return false;
            if (!string.IsNullOrEmpty(cleanName) && posMap.TryGetValue(cleanName, out pt)) return true;
            if (!string.IsNullOrEmpty(cleanName) && posMap.TryGetValue(cleanName + ".exe", out pt)) return true;
            string rawNoExt = Path.GetFileNameWithoutExtension(fullPath ?? "");
            if (!string.IsNullOrEmpty(rawNoExt) && posMap.TryGetValue(rawNoExt, out pt)) return true;
            string rawFile = Path.GetFileName(fullPath ?? "");
            if (!string.IsNullOrEmpty(rawFile) && posMap.TryGetValue(rawFile, out pt)) return true;
            return false;
        }

        private void RestoreCollectedShortcutsOnExit()
        {
            if (_suppressRestoreOnExit) return;
            if (_hasRestoredOnExit) return;
            _hasRestoredOnExit = true;
            // IMPORTANT: Always restore already-collected shortcuts (RemovedFromDesktop == true)
            // even when the user later turned OFF "auto-collect new desktop shortcuts"!
            List<DockItemConfig> restoredList;
            List<string> actualPaths;
            List<DockItemConfig> failedList;
            DataSafetyManager.RestoreAllManagedShortcuts(Config, true, out restoredList, out actualPaths, out failedList, true);
        }

        public void RunDesktopShortcutImportWizard(bool isFirstRun, DockSettings targetDock = null)
        {
            List<DesktopShortcutCandidate> candidates = AppDataStore.ScanRawDesktopShortcuts();
            if (candidates.Count == 0)
            {
                if (!isFirstRun)
                {
                    MessageBox.Show(L.T("msg_no_new_shortcuts"), L.T("msg_pick_shortcuts_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                return;
            }

            // Capture current exact desktop icon coordinates before hiding anything (COM snapshot + fallback)
            int wizardLiveCount;
            DesktopLayoutSnapshot wizardSnap = DesktopLayoutManager.CaptureAndMergeSnapshot(false, out wizardLiveCount);
            if (wizardSnap == null)
            {
                MessageBox.Show(L.T("layout_not_saved"), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Dictionary<string, System.Drawing.Point> posMap = DesktopIconPositioner.CaptureAllDesktopIconPositions();

            FirstRunPickerWindow picker = new FirstRunPickerWindow(candidates);
            bool? res = picker.ShowDialog();
            if (res != true || !picker.Confirmed)
            {
                // Respect user's first-run "Skip / Do not import" decision on future launches!
                if (isFirstRun)
                {
                    Config.Dock.AutoCollectAndRestoreDesktop = false;
                    AppDataStore.Save(Config);
                    SyncWatchdogState();
                }
                return;
            }
            // Strictly respect the separate "auto-collect new desktop shortcuts" checkbox!
            if (isFirstRun || picker.AutoCollectNewShortcuts)
            {
                Config.Dock.AutoCollectAndRestoreDesktop = picker.AutoCollectNewShortcuts;
            }
            SyncWatchdogState();

            HashSet<string> selectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < picker.SelectedCandidates.Count; i++)
            {
                selectedNames.Add(picker.SelectedCandidates[i].Name);
            }

            // Remember explicitly unchecked items so startup auto-collect respects the user's choice
            if (Config.Dock.ExcludedShortcutNames == null) Config.Dock.ExcludedShortcutNames = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                string nm = candidates[i].Name;
                if (selectedNames.Contains(nm))
                {
                    Config.Dock.ExcludedShortcutNames.RemoveAll(delegate(string s) { return string.Equals(s, nm, StringComparison.OrdinalIgnoreCase); });
                }
                else
                {
                    bool alreadyExcl = false;
                    for (int k = 0; k < Config.Dock.ExcludedShortcutNames.Count; k++)
                    {
                        if (string.Equals(Config.Dock.ExcludedShortcutNames[k], nm, StringComparison.OrdinalIgnoreCase)) { alreadyExcl = true; break; }
                    }
                    if (!alreadyExcl) Config.Dock.ExcludedShortcutNames.Add(nm);
                }
            }

            var sources = new List<string>();
            foreach (var candidate in picker.SelectedCandidates) sources.Add(candidate.SourcePath);
            var result = DockShortcuts.Import(Config, targetDock ?? Config.Dock, sources, picker.HideSelectedFromDesktop,
                false, delegate(DockItemConfig entry) { CaptureShortcutPosition(entry, wizardSnap, posMap); });
            result.Notify();
            if (!result.Changed && string.IsNullOrEmpty(result.SaveError)) AppDataStore.Save(Config);
            SyncWatchdogState();
            foreach (var window in _dockWins) window.ReloadDockItems();
        }

        public void RestoreAllHiddenDesktopShortcuts()
        {
            List<DockItemConfig> restoredList;
            List<string> actualPaths;
            List<DockItemConfig> failedList;
            DataSafetyManager.RestoreAllManagedShortcuts(Config, true, out restoredList, out actualPaths, out failedList);
            SyncWatchdogState();

            if (failedList.Count > 0)
            {
                MessageBox.Show(L.F("rec_batch_partial", restoredList.Count, failedList.Count), L.T("rec_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                OpenRecoveryManagerDialog();
            }
            else if (restoredList.Count > 0)
            {
                MessageBox.Show(L.F("dlg_restore_done_msg", restoredList.Count), L.T("dlg_restore_done_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(L.T("dlg_restore_none_msg"), L.T("msg_tip"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }
}
