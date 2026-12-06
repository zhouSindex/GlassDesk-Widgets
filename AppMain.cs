using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public class GlassDeskHost
    {
        public GlassDeskConfig Config { get; private set; }
        private ConveyorWindow _dockWin;
        private FileBoxWindow _boxWin;
        private Forms.NotifyIcon _trayIcon;
        private Forms.ContextMenuStrip _trayMenu;
        private System.Windows.Threading.DispatcherTimer _taskbarDebounceTimer;
        private string _pendingTaskbarHex = null;

        private bool _hasRestoredOnExit = false;

        public void Start()
        {
            Config = AppDataStore.Load();

            if (!Config.Initialized)
            {
                RunDesktopShortcutImportWizard(true);
                Config.Initialized = true;
                AppDataStore.Save(Config);
            }
            else if (Config.Dock.AutoCollectAndRestoreDesktop)
            {
                AutoCollectDesktopShortcutsOnStartup();
            }

            if (Application.Current != null)
            {
                Application.Current.SessionEnding += delegate
                {
                    RestoreCollectedShortcutsOnExit();
                };
                Application.Current.Exit += delegate
                {
                    RestoreCollectedShortcutsOnExit();
                };
            }

            _dockWin = new ConveyorWindow(this);
            _boxWin = new FileBoxWindow(this);

            if (Config.Dock.Visible) _dockWin.Show();
            if (Config.FileBox.Visible) _boxWin.Show();

            if (_dockWin != null) _dockWin.ApplyLanguage();
            if (_boxWin != null) _boxWin.ApplyLanguage();

            SetupTrayIcon();

            // Helpful subtle balloon tip so a friend immediately knows where the widgets live
            try
            {
                _trayIcon.BalloonTipTitle = L.T("balloon_title");
                _trayIcon.BalloonTipText = L.T("balloon_text");
                _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
                _trayIcon.ShowBalloonTip(4000);
            }
            catch
            {
            }
        }

        private void AutoCollectDesktopShortcutsOnStartup()
        {
            List<DesktopShortcutCandidate> candidates = AppDataStore.ScanRawDesktopShortcuts();
            if (candidates.Count == 0) return;

            Dictionary<string, System.Drawing.Point> posMap = DesktopIconPositioner.CaptureAllDesktopIconPositions();
            HashSet<string> excluded = new HashSet<string>(
                Config.Dock.ExcludedShortcutNames ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            List<string> verifiedPathsToHide = new List<string>();
            Dictionary<string, DockItemConfig> byOrigPath = new Dictionary<string, DockItemConfig>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < candidates.Count; i++)
            {
                DesktopShortcutCandidate cand = candidates[i];
                if (excluded.Contains(cand.Name)) continue;

                string managedPath = AppDataStore.ImportIfShortcut(cand.SourcePath);
                bool usable = AppDataStore.VerifyShortcutUsable(managedPath);

                DockItemConfig entry = null;
                for (int j = 0; j < Config.Dock.Items.Count; j++)
                {
                    if (string.Equals(Config.Dock.Items[j].Path, managedPath, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Config.Dock.Items[j].Name, cand.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = Config.Dock.Items[j];
                        break;
                    }
                }

                if (entry == null)
                {
                    entry = new DockItemConfig();
                    entry.Name = cand.Name;
                    entry.Path = managedPath;
                    Config.Dock.Items.Add(entry);
                }
                else
                {
                    entry.Path = managedPath;
                }

                entry.OriginalDesktopPath = cand.SourcePath;
                System.Drawing.Point pt;
                if (TryFindIconPos(posMap, cand.Name, cand.SourcePath, out pt))
                {
                    entry.OrigDesktopX = pt.X;
                    entry.OrigDesktopY = pt.Y;
                    entry.HasOrigPos = true;
                }

                if (usable && !string.Equals(managedPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase))
                {
                    verifiedPathsToHide.Add(cand.SourcePath);
                    byOrigPath[cand.SourcePath] = entry;
                }
            }

            if (verifiedPathsToHide.Count > 0)
            {
                AppDataStore.RemoveDesktopShortcutsSafely(verifiedPathsToHide);
                for (int i = 0; i < verifiedPathsToHide.Count; i++)
                {
                    string orig = verifiedPathsToHide[i];
                    if (!File.Exists(orig))
                    {
                        DockItemConfig entry;
                        if (byOrigPath.TryGetValue(orig, out entry))
                        {
                            entry.RemovedFromDesktop = true;
                        }
                    }
                }
            }

            AppDataStore.Save(Config);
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
            if (_hasRestoredOnExit) return;
            _hasRestoredOnExit = true;
            if (!Config.Dock.AutoCollectAndRestoreDesktop) return;

            List<DockItemConfig> restoredList = new List<DockItemConfig>();
            for (int i = 0; i < Config.Dock.Items.Count; i++)
            {
                DockItemConfig item = Config.Dock.Items[i];
                if (item.RemovedFromDesktop)
                {
                    if (AppDataStore.RestoreShortcutToDesktop(item))
                    {
                        restoredList.Add(item);
                    }
                }
            }

            if (restoredList.Count > 0)
            {
                AppDataStore.Save(Config);
                DesktopIconPositioner.RestorePositionsOnDesktop(restoredList);
            }
        }

        public void RunDesktopShortcutImportWizard(bool isFirstRun)
        {
            List<DesktopShortcutCandidate> candidates = AppDataStore.ScanRawDesktopShortcuts();
            if (candidates.Count == 0)
            {
                if (!isFirstRun)
                {
                    MessageBox.Show("当前桌面上没有找到新的应用快捷方式（.lnk / .url）。", "选择桌面快捷方式", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                return;
            }

            // Capture current exact desktop icon coordinates before hiding anything
            Dictionary<string, System.Drawing.Point> posMap = DesktopIconPositioner.CaptureAllDesktopIconPositions();

            FirstRunPickerWindow picker = new FirstRunPickerWindow(candidates);
            bool? res = picker.ShowDialog();
            if (res != true || !picker.Confirmed) return;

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

            List<string> verifiedPathsToHide = new List<string>();
            Dictionary<string, DockItemConfig> addedByOrigPath = new Dictionary<string, DockItemConfig>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < picker.SelectedCandidates.Count; i++)
            {
                DesktopShortcutCandidate cand = picker.SelectedCandidates[i];
                string managedPath = AppDataStore.ImportIfShortcut(cand.SourcePath);

                // Verify the managed copy is genuinely usable before adding/hiding desktop original
                bool usable = AppDataStore.VerifyShortcutUsable(managedPath);

                DockItemConfig existing = null;
                for (int j = 0; j < Config.Dock.Items.Count; j++)
                {
                    if (string.Equals(Config.Dock.Items[j].Path, managedPath, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Config.Dock.Items[j].Name, cand.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        existing = Config.Dock.Items[j];
                        break;
                    }
                }

                DockItemConfig entry;
                if (existing != null)
                {
                    existing.Path = managedPath;
                    existing.OriginalDesktopPath = cand.SourcePath;
                    entry = existing;
                }
                else
                {
                    entry = new DockItemConfig();
                    entry.Name = cand.Name;
                    entry.Path = managedPath;
                    entry.OriginalDesktopPath = cand.SourcePath;
                    entry.RemovedFromDesktop = false;
                    Config.Dock.Items.Add(entry);
                }

                System.Drawing.Point pt;
                if (TryFindIconPos(posMap, cand.Name, cand.SourcePath, out pt))
                {
                    entry.OrigDesktopX = pt.X;
                    entry.OrigDesktopY = pt.Y;
                    entry.HasOrigPos = true;
                }

                if (picker.HideSelectedFromDesktop && usable &&
                    !string.Equals(managedPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase))
                {
                    verifiedPathsToHide.Add(cand.SourcePath);
                    addedByOrigPath[cand.SourcePath] = entry;
                }
            }

            if (verifiedPathsToHide.Count > 0)
            {
                AppDataStore.RemoveDesktopShortcutsSafely(verifiedPathsToHide);
                for (int i = 0; i < verifiedPathsToHide.Count; i++)
                {
                    string orig = verifiedPathsToHide[i];
                    if (!File.Exists(orig))
                    {
                        DockItemConfig entry;
                        if (addedByOrigPath.TryGetValue(orig, out entry))
                        {
                            entry.RemovedFromDesktop = true;
                        }
                    }
                }
            }

            AppDataStore.Save(Config);
            if (_dockWin != null) _dockWin.ReloadDockItems();
        }

        public void RestoreAllHiddenDesktopShortcuts()
        {
            List<DockItemConfig> restoredList = new List<DockItemConfig>();
            for (int i = 0; i < Config.Dock.Items.Count; i++)
            {
                DockItemConfig item = Config.Dock.Items[i];
                if (item.RemovedFromDesktop || !string.IsNullOrEmpty(item.OriginalDesktopPath))
                {
                    if (AppDataStore.RestoreShortcutToDesktop(item))
                    {
                        restoredList.Add(item);
                    }
                }
            }
            AppDataStore.Save(Config);
            if (restoredList.Count > 0)
            {
                DesktopIconPositioner.RestorePositionsOnDesktop(restoredList);
                MessageBox.Show(string.Format("已将 {0} 个快捷方式还原到桌面原位（若原位已被占据则已按顺序摆放）！", restoredList.Count), "还原完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("当前没有需要还原的桌面快捷方式。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        public void ChangeLanguage(string langCode)
        {
            L.CurrentLanguage = langCode;
            Config.Language = L.CurrentLanguage;
            AppDataStore.Save(Config);

            if (_dockWin != null) _dockWin.ApplyLanguage();
            if (_boxWin != null) _boxWin.ApplyLanguage();
            if (_trayIcon != null)
            {
                string tip = L.T("tray_tip");
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _trayIcon.Text = tip;
            }
        }

        public void UpdateTheme(bool fromDock, ThemeSettings nextTheme, bool syncAll, bool syncTaskbar)
        {
            Config.GlobalTheme.SyncAll = syncAll;
            Config.GlobalTheme.SyncTaskbar = syncTaskbar;

            if (syncAll)
            {
                Config.GlobalTheme.ColorPreset = nextTheme.ColorPreset;
                Config.GlobalTheme.CustomHex = nextTheme.CustomHex;
                Config.GlobalTheme.FrostLevel = nextTheme.FrostLevel;
                Config.GlobalTheme.BorderMode = nextTheme.BorderMode;
                Config.GlobalTheme.BorderCustomHex = nextTheme.BorderCustomHex;
                Config.GlobalTheme.FeatherBlend = nextTheme.FeatherBlend;

                Config.Dock.LocalTheme = nextTheme.Clone();
                Config.FileBox.LocalTheme = nextTheme.Clone();

                if (syncTaskbar)
                {
                    ResolvedGlassStyle resolved = ThemeEngine.Resolve(Config.GlobalTheme);
                    ThemeEngine.SyncTranslucentTB(resolved.TaskbarRgbaHex);
                }
            }
            else
            {
                if (fromDock) Config.Dock.LocalTheme = nextTheme.Clone();
                else Config.FileBox.LocalTheme = nextTheme.Clone();
            }

            AppDataStore.Save(Config);

            if (_dockWin != null) _dockWin.ApplyTheme();
            if (_boxWin != null) _boxWin.ApplyTheme();
            UpdateTrayIconColor();
        }

        public void OpenLiveCustomColorPicker(bool fromDock)
        {
            bool syncAll = Config.GlobalTheme.SyncAll;
            bool syncTb = Config.GlobalTheme.SyncTaskbar;

            ThemeSettings origGlobal = Config.GlobalTheme.Clone();
            ThemeSettings origDock = Config.Dock.LocalTheme.Clone();
            ThemeSettings origBox = Config.FileBox.LocalTheme.Clone();

            ThemeSettings active = syncAll ? Config.GlobalTheme : (fromDock ? Config.Dock.LocalTheme : Config.FileBox.LocalTheme);
            byte initR, initG, initB;
            ThemeEngine.ResolveRgb(active.ColorPreset, active.CustomHex, out initR, out initG, out initB);

            // Compute fast WPF preview alpha matching the user's selected frost level
            byte previewAlpha;
            byte tbAlpha;
            string frost = active.FrostLevel ?? "clear";
            if (string.Equals(frost, "none", StringComparison.OrdinalIgnoreCase)) { previewAlpha = 0; tbAlpha = 0x00; }
            else if (string.Equals(frost, "ice", StringComparison.OrdinalIgnoreCase)) { previewAlpha = 46; tbAlpha = 0x30; }
            else if (string.Equals(frost, "soft", StringComparison.OrdinalIgnoreCase)) { previewAlpha = 126; tbAlpha = 0x78; }
            else if (string.Equals(frost, "rich", StringComparison.OrdinalIgnoreCase)) { previewAlpha = 178; tbAlpha = 0xA6; }
            else { previewAlpha = 82; tbAlpha = 0x52; }

            // Put target widget(s) into zero-DWM-rebuild GPU preview mode ONCE
            if (syncAll)
            {
                if (_dockWin != null) _dockWin.BeginLiveColorPreview();
                if (_boxWin != null) _boxWin.BeginLiveColorPreview();
            }
            else if (fromDock)
            {
                if (_dockWin != null) _dockWin.BeginLiveColorPreview();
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
                        ThreadPool.QueueUserWorkItem(delegate { ThemeEngine.SyncTranslucentTB(hexToWrite); });
                    }
                };
            }

            LiveColorPickerWindow picker = new LiveColorPickerWindow(initR, initG, initB, delegate(byte r, byte g, byte b)
            {
                bool isDark = (previewAlpha == 0) || ((0.299 * r + 0.587 * g + 0.114 * b) < 118.0);
                if (syncAll)
                {
                    if (_dockWin != null) _dockWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_boxWin != null) _boxWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (syncTb)
                    {
                        _pendingTaskbarHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, tbAlpha);
                        _taskbarDebounceTimer.Stop();
                        _taskbarDebounceTimer.Start();
                    }
                }
                else if (fromDock)
                {
                    if (_dockWin != null) _dockWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
                else
                {
                    if (_boxWin != null) _boxWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
            });

            // Initialize preview tint immediately so the transition is seamless
            bool initDark = (previewAlpha == 0) || ((0.299 * initR + 0.587 * initG + 0.114 * initB) < 118.0);
            if (syncAll)
            {
                if (_dockWin != null) _dockWin.UpdateLiveColorPreview(initR, initG, initB, previewAlpha, initDark);
                if (_boxWin != null) _boxWin.UpdateLiveColorPreview(initR, initG, initB, previewAlpha, initDark);
            }
            else if (fromDock)
            {
                if (_dockWin != null) _dockWin.UpdateLiveColorPreview(initR, initG, initB, previewAlpha, initDark);
            }
            else
            {
                if (_boxWin != null) _boxWin.UpdateLiveColorPreview(initR, initG, initB, previewAlpha, initDark);
            }

            bool? res = picker.ShowDialog();

            if (_taskbarDebounceTimer != null) _taskbarDebounceTimer.Stop();
            _pendingTaskbarHex = null;

            if (res == true && picker.Confirmed)
            {
                ThemeSettings committed = active.Clone();
                committed.ColorPreset = "custom";
                committed.CustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);

                if (syncAll)
                {
                    Config.GlobalTheme.ColorPreset = committed.ColorPreset;
                    Config.GlobalTheme.CustomHex = committed.CustomHex;
                    Config.Dock.LocalTheme = committed.Clone();
                    Config.FileBox.LocalTheme = committed.Clone();
                }
                else if (fromDock) Config.Dock.LocalTheme = committed.Clone();
                else Config.FileBox.LocalTheme = committed.Clone();

                AppDataStore.Save(Config);
                if (_dockWin != null) _dockWin.EndLiveColorPreview();
                if (_boxWin != null) _boxWin.EndLiveColorPreview();
                if (syncAll && syncTb)
                {
                    string finalTbHex = ThemeEngine.Resolve(Config.GlobalTheme).TaskbarRgbaHex;
                    ThreadPool.QueueUserWorkItem(delegate { ThemeEngine.SyncTranslucentTB(finalTbHex); });
                }
                UpdateTrayIconColor();
            }
            else
            {
                Config.GlobalTheme = origGlobal;
                Config.Dock.LocalTheme = origDock;
                Config.FileBox.LocalTheme = origBox;
                if (_dockWin != null) _dockWin.EndLiveColorPreview();
                if (_boxWin != null) _boxWin.EndLiveColorPreview();
                if (syncAll && syncTb)
                {
                    string origTbHex = ThemeEngine.Resolve(Config.GlobalTheme).TaskbarRgbaHex;
                    ThreadPool.QueueUserWorkItem(delegate { ThemeEngine.SyncTranslucentTB(origTbHex); });
                }
                UpdateTrayIconColor();
            }
        }

        public void OpenLiveCustomBorderPicker(bool fromDock)
        {
            bool syncAll = Config.GlobalTheme.SyncAll;
            bool syncTb = Config.GlobalTheme.SyncTaskbar;

            ThemeSettings active = syncAll ? Config.GlobalTheme : (fromDock ? Config.Dock.LocalTheme : Config.FileBox.LocalTheme);
            byte initR, initG, initB;
            if (!ThemeEngine.TryParseHexRgb(active.BorderCustomHex, out initR, out initG, out initB))
            {
                initR = 255; initG = 255; initB = 255;
            }

            if (syncAll)
            {
                if (_dockWin != null) _dockWin.BeginLiveBorderPreview();
                if (_boxWin != null) _boxWin.BeginLiveBorderPreview();
            }
            else if (fromDock)
            {
                if (_dockWin != null) _dockWin.BeginLiveBorderPreview();
            }
            else
            {
                if (_boxWin != null) _boxWin.BeginLiveBorderPreview();
            }

            LiveColorPickerWindow picker = new LiveColorPickerWindow(
                initR, initG, initB,
                delegate(byte r, byte g, byte b)
                {
                    if (syncAll)
                    {
                        if (_dockWin != null) _dockWin.UpdateLiveBorderPreview(r, g, b);
                        if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(r, g, b);
                    }
                    else if (fromDock)
                    {
                        if (_dockWin != null) _dockWin.UpdateLiveBorderPreview(r, g, b);
                    }
                    else
                    {
                        if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(r, g, b);
                    }
                },
                L.T("picker_border_title"),
                L.T("picker_border_sub"));

            if (syncAll)
            {
                if (_dockWin != null) _dockWin.UpdateLiveBorderPreview(initR, initG, initB);
                if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(initR, initG, initB);
            }
            else if (fromDock)
            {
                if (_dockWin != null) _dockWin.UpdateLiveBorderPreview(initR, initG, initB);
            }
            else
            {
                if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(initR, initG, initB);
            }

            bool? res = picker.ShowDialog();
            if (res == true && picker.Confirmed)
            {
                ThemeSettings committed = active.Clone();
                committed.BorderMode = "custom";
                committed.BorderCustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);

                if (syncAll)
                {
                    Config.GlobalTheme.BorderMode = committed.BorderMode;
                    Config.GlobalTheme.BorderCustomHex = committed.BorderCustomHex;
                    Config.Dock.LocalTheme = committed.Clone();
                    Config.FileBox.LocalTheme = committed.Clone();
                }
                else if (fromDock) Config.Dock.LocalTheme = committed.Clone();
                else Config.FileBox.LocalTheme = committed.Clone();

                AppDataStore.Save(Config);
            }

            if (_dockWin != null) _dockWin.EndLiveBorderPreview();
            if (_boxWin != null) _boxWin.EndLiveBorderPreview();
        }

        public void SetDockVisible(bool visible)
        {
            Config.Dock.Visible = visible;
            AppDataStore.Save(Config);
            if (_dockWin == null) return;
            if (visible)
            {
                _dockWin.Show();
                _dockWin.ApplyTheme();
                _dockWin.ApplyPinMode();
            }
            else
            {
                _dockWin.Hide();
            }
        }

        public void SetFileBoxVisible(bool visible)
        {
            Config.FileBox.Visible = visible;
            AppDataStore.Save(Config);
            if (_boxWin == null) return;
            if (visible)
            {
                _boxWin.Show();
                _boxWin.ApplyTheme();
                _boxWin.ApplyPinMode();
            }
            else
            {
                _boxWin.Hide();
            }
        }

        public void SetAllPinMode(bool pinToDesktop)
        {
            Config.Dock.PinToDesktop = pinToDesktop;
            Config.FileBox.PinToDesktop = pinToDesktop;
            AppDataStore.Save(Config);
            if (_dockWin != null) _dockWin.ApplyPinMode();
            if (_boxWin != null) _boxWin.ApplyPinMode();
        }

        public void ResetAllPositions()
        {
            if (_dockWin != null) _dockWin.ResetPositionToTopCenter();
            if (_boxWin != null) _boxWin.SnapToTopRight();
        }

        public void BringVisibleToFrontTemporarily()
        {
            SetAllPinMode(false);
            if (Config.Dock.Visible && _dockWin != null)
            {
                _dockWin.Show();
                _dockWin.Activate();
            }
            if (Config.FileBox.Visible && _boxWin != null)
            {
                _boxWin.Show();
                _boxWin.Activate();
            }
        }

        public void ExitAll()
        {
            if (_dockWin != null) _dockWin.Hide();
            if (_boxWin != null) _boxWin.Hide();
            RestoreCollectedShortcutsOnExit();
            AppDataStore.Save(Config);
            if (_dockWin != null) _dockWin.ForceClose();
            if (_boxWin != null) _boxWin.ForceClose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            Application.Current.Shutdown();
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            string trayTip = L.T("tray_tip");
            if (trayTip.Length > 63) trayTip = trayTip.Substring(0, 63);
            _trayIcon.Text = trayTip;
            _trayIcon.Icon = CreateTrayIcon(Config.GlobalTheme);
            _trayIcon.Visible = true;

            _trayMenu = new Forms.ContextMenuStrip();
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };
            _trayIcon.ContextMenuStrip = _trayMenu;

            _trayIcon.DoubleClick += delegate
            {
                Application.Current.Dispatcher.Invoke(new Action(BringVisibleToFrontTemporarily));
            };
        }

        private void UpdateTrayIconColor()
        {
            if (_trayIcon == null) return;
            try
            {
                Icon old = _trayIcon.Icon;
                _trayIcon.Icon = CreateTrayIcon(Config.GlobalTheme);
                if (old != null) old.Dispose();
            }
            catch
            {
            }
        }

        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();

            Forms.ToolStripMenuItem dockVis = new Forms.ToolStripMenuItem(L.T("tray_show_dock"));
            dockVis.Checked = Config.Dock.Visible;
            dockVis.Click += delegate { InvokeUI(delegate { SetDockVisible(!Config.Dock.Visible); }); };
            _trayMenu.Items.Add(dockVis);

            Forms.ToolStripMenuItem boxVis = new Forms.ToolStripMenuItem(L.T("tray_show_box"));
            boxVis.Checked = Config.FileBox.Visible;
            boxVis.Click += delegate { InvokeUI(delegate { SetFileBoxVisible(!Config.FileBox.Visible); }); };
            _trayMenu.Items.Add(boxVis);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            // Scroll mode + App order manager
            Forms.ToolStripMenuItem scrollSub = new Forms.ToolStripMenuItem(L.T("menu_scroll_mode"));
            Forms.ToolStripMenuItem modeLoop = new Forms.ToolStripMenuItem(L.T("mode_loop"));
            modeLoop.Checked = Config.Dock.LoopScrolling;
            modeLoop.Click += delegate { InvokeUI(delegate { if (_dockWin != null) _dockWin.SetScrollMode(true, false); }); };
            Forms.ToolStripMenuItem modeStatic = new Forms.ToolStripMenuItem(L.T("mode_static"));
            modeStatic.Checked = !Config.Dock.LoopScrolling && !Config.Dock.StaticPagedMode;
            modeStatic.Click += delegate { InvokeUI(delegate { if (_dockWin != null) _dockWin.SetScrollMode(false, false); }); };
            Forms.ToolStripMenuItem modePaged = new Forms.ToolStripMenuItem(L.T("mode_paged"));
            modePaged.Checked = !Config.Dock.LoopScrolling && Config.Dock.StaticPagedMode;
            modePaged.Click += delegate { InvokeUI(delegate { if (_dockWin != null) _dockWin.SetScrollMode(false, true); }); };
            scrollSub.DropDownItems.Add(modeLoop);
            scrollSub.DropDownItems.Add(modeStatic);
            scrollSub.DropDownItems.Add(modePaged);
            _trayMenu.Items.Add(scrollSub);

            Forms.ToolStripMenuItem orderMi = new Forms.ToolStripMenuItem(L.T("menu_manage_order"));
            orderMi.Click += delegate { InvokeUI(delegate { if (_dockWin != null) _dockWin.OpenOrderManager(); }); };
            _trayMenu.Items.Add(orderMi);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            // Color submenu
            Forms.ToolStripMenuItem colorSub = new Forms.ToolStripMenuItem(L.T("menu_color"));
            for (int i = 0; i < ThemeEngine.Presets.Length; i++)
            {
                ColorPresetDef preset = ThemeEngine.Presets[i];
                Forms.ToolStripMenuItem ci = new Forms.ToolStripMenuItem(L.T("preset_" + preset.Key));
                ci.Checked = string.Equals(Config.GlobalTheme.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                ci.Image = CreateSwatchBitmap(preset.R, preset.G, preset.B);
                ci.Click += delegate
                {
                    InvokeUI(delegate
                    {
                        ThemeSettings next = Config.GlobalTheme.Clone();
                        next.ColorPreset = preset.Key;
                        UpdateTheme(true, next, true, Config.GlobalTheme.SyncTaskbar);
                    });
                };
                colorSub.DropDownItems.Add(ci);
            }
            colorSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem customCi = new Forms.ToolStripMenuItem(L.T("custom_color"));
            customCi.Checked = string.Equals(Config.GlobalTheme.ColorPreset, "custom", StringComparison.OrdinalIgnoreCase);
            customCi.Click += delegate
            {
                InvokeUI(delegate { OpenLiveCustomColorPicker(true); });
            };
            colorSub.DropDownItems.Add(customCi);
            _trayMenu.Items.Add(colorSub);

            // Frost submenu
            Forms.ToolStripMenuItem frostSub = new Forms.ToolStripMenuItem(L.T("menu_frost"));
            AddTrayFrostItem(frostSub, L.T("frost_ice"), "ice");
            AddTrayFrostItem(frostSub, L.T("frost_clear"), "clear");
            AddTrayFrostItem(frostSub, L.T("frost_soft"), "soft");
            AddTrayFrostItem(frostSub, L.T("frost_rich"), "rich");
            AddTrayFrostItem(frostSub, L.T("frost_none"), "none");
            _trayMenu.Items.Add(frostSub);

            // Border style submenu
            Forms.ToolStripMenuItem borderSub = new Forms.ToolStripMenuItem(L.T("menu_border"));
            string curBMode = Config.GlobalTheme.BorderMode ?? "normal";

            Forms.ToolStripMenuItem bNormal = new Forms.ToolStripMenuItem(L.T("border_normal"));
            bNormal.Checked = string.Equals(curBMode, "normal", StringComparison.OrdinalIgnoreCase);
            bNormal.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "normal";
                    UpdateTheme(true, next, true, Config.GlobalTheme.SyncTaskbar);
                });
            };
            borderSub.DropDownItems.Add(bNormal);

            Forms.ToolStripMenuItem bCustom = new Forms.ToolStripMenuItem(L.T("border_custom"));
            bCustom.Checked = string.Equals(curBMode, "custom", StringComparison.OrdinalIgnoreCase);
            bCustom.Click += delegate { InvokeUI(delegate { OpenLiveCustomBorderPicker(true); }); };
            borderSub.DropDownItems.Add(bCustom);

            Forms.ToolStripMenuItem bFeather = new Forms.ToolStripMenuItem(L.T("border_feather"));
            bFeather.Checked = string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase);
            bFeather.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "feather";
                    UpdateTheme(true, next, true, Config.GlobalTheme.SyncTaskbar);
                });
            };
            borderSub.DropDownItems.Add(bFeather);

            borderSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            AddTrayFeatherItem(borderSub, L.T("blend_30"), 30);
            AddTrayFeatherItem(borderSub, L.T("blend_55"), 55);
            AddTrayFeatherItem(borderSub, L.T("blend_80"), 80);
            AddTrayFeatherItem(borderSub, L.T("blend_100"), 100);
            _trayMenu.Items.Add(borderSub);

            // Water reflection submenu
            Forms.ToolStripMenuItem reflSub = new Forms.ToolStripMenuItem(L.T("menu_tray_refl"));
            Forms.ToolStripMenuItem reflOn = new Forms.ToolStripMenuItem(L.T("refl_enable"));
            reflOn.Checked = Config.Dock.WaterReflection;
            reflOn.Click += delegate { InvokeUI(delegate { if (_dockWin != null) _dockWin.ApplyReflectionSettings(!Config.Dock.WaterReflection, Config.Dock.ReflectionQuality); }); };
            reflSub.DropDownItems.Add(reflOn);
            reflSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            AddTrayReflItem(reflSub, L.T("refl_low"), "low");
            AddTrayReflItem(reflSub, L.T("refl_med"), "medium");
            AddTrayReflItem(reflSub, L.T("refl_high"), "high");
            _trayMenu.Items.Add(reflSub);

            // Conveyor corner radius submenu
            Forms.ToolStripMenuItem cornerSub = new Forms.ToolStripMenuItem(L.T("menu_tray_corner"));
            double pillR = Config.Dock.WaterReflection ? 52.0 : 46.0;
            AddTrayCornerItem(cornerSub, L.T("corner_0"), 0);
            AddTrayCornerItem(cornerSub, L.T("corner_4"), 4);
            AddTrayCornerItem(cornerSub, L.T("corner_10"), 10);
            AddTrayCornerItem(cornerSub, L.T("corner_20"), 20);
            AddTrayCornerItem(cornerSub, L.T("corner_32"), 32);
            AddTrayCornerItem(cornerSub, L.T("corner_pill"), pillR);
            cornerSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem cornerSliderMi = new Forms.ToolStripMenuItem(L.T("corner_slider"));
            cornerSliderMi.Click += delegate { InvokeUI(delegate { if (_dockWin != null) _dockWin.OpenCornerRadiusSliderDialog(); }); };
            cornerSub.DropDownItems.Add(cornerSliderMi);
            _trayMenu.Items.Add(cornerSub);

            // Language submenu (12 languages)
            Forms.ToolStripMenuItem langSub = new Forms.ToolStripMenuItem(L.T("menu_language"));
            for (int i = 0; i < L.Languages.Length; i++)
            {
                LanguageDef lang = L.Languages[i];
                Forms.ToolStripMenuItem lmi = new Forms.ToolStripMenuItem(lang.NativeName);
                lmi.Checked = string.Equals(L.CurrentLanguage, lang.Code, StringComparison.OrdinalIgnoreCase);
                lmi.Click += delegate { InvokeUI(delegate { ChangeLanguage(lang.Code); }); };
                langSub.DropDownItems.Add(lmi);
            }
            _trayMenu.Items.Add(langSub);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem pinDesk = new Forms.ToolStripMenuItem(L.T("tray_pin_all_desk"));
            pinDesk.Checked = Config.Dock.PinToDesktop && Config.FileBox.PinToDesktop;
            pinDesk.Click += delegate { InvokeUI(delegate { SetAllPinMode(true); }); };
            _trayMenu.Items.Add(pinDesk);

            Forms.ToolStripMenuItem pinTop = new Forms.ToolStripMenuItem(L.T("tray_pin_all_top"));
            pinTop.Checked = !Config.Dock.PinToDesktop && !Config.FileBox.PinToDesktop;
            pinTop.Click += delegate { InvokeUI(delegate { SetAllPinMode(false); }); };
            _trayMenu.Items.Add(pinTop);

            Forms.ToolStripMenuItem resetPos = new Forms.ToolStripMenuItem(L.T("tray_reset_all"));
            resetPos.Click += delegate { InvokeUI(ResetAllPositions); };
            _trayMenu.Items.Add(resetPos);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem openBoxDir = new Forms.ToolStripMenuItem(L.T("open_storage_dir"));
            openBoxDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Config.FileBox.StoragePath + "\""); } catch { }
            };
            _trayMenu.Items.Add(openBoxDir);

            Forms.ToolStripMenuItem autoCollectMi = new Forms.ToolStripMenuItem(L.T("auto_collect"));
            autoCollectMi.Checked = Config.Dock.AutoCollectAndRestoreDesktop;
            autoCollectMi.Click += delegate
            {
                InvokeUI(delegate
                {
                    Config.Dock.AutoCollectAndRestoreDesktop = !Config.Dock.AutoCollectAndRestoreDesktop;
                    AppDataStore.Save(Config);
                });
            };
            _trayMenu.Items.Add(autoCollectMi);

            Forms.ToolStripMenuItem importShortcuts = new Forms.ToolStripMenuItem(L.T("import_wizard"));
            importShortcuts.Click += delegate { InvokeUI(delegate { RunDesktopShortcutImportWizard(false); }); };
            _trayMenu.Items.Add(importShortcuts);

            Forms.ToolStripMenuItem restoreShortcuts = new Forms.ToolStripMenuItem(L.T("restore_all"));
            restoreShortcuts.Click += delegate { InvokeUI(RestoreAllHiddenDesktopShortcuts); };
            _trayMenu.Items.Add(restoreShortcuts);

            Forms.ToolStripMenuItem openCfgDir = new Forms.ToolStripMenuItem(L.T("tray_open_cfg"));
            openCfgDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + AppDataStore.DataDir + "\""); } catch { }
            };
            _trayMenu.Items.Add(openCfgDir);

            Forms.ToolStripMenuItem startupMi = new Forms.ToolStripMenuItem(L.T("startup"));
            startupMi.Checked = StartupHelper.IsEnabled();
            startupMi.Click += delegate { StartupHelper.SetEnabled(!StartupHelper.IsEnabled()); };
            _trayMenu.Items.Add(startupMi);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem exitMi = new Forms.ToolStripMenuItem(L.T("exit_app"));
            exitMi.Click += delegate { InvokeUI(ExitAll); };
            _trayMenu.Items.Add(exitMi);
        }

        private void AddTrayFrostItem(Forms.ToolStripMenuItem parent, string label, string key)
        {
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = string.Equals(Config.GlobalTheme.FrostLevel, key, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.FrostLevel = key;
                    UpdateTheme(true, next, true, Config.GlobalTheme.SyncTaskbar);
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void AddTrayReflItem(Forms.ToolStripMenuItem parent, string label, string qualityKey)
        {
            string cur = Config.Dock.ReflectionQuality ?? "medium";
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = Config.Dock.WaterReflection && string.Equals(cur, qualityKey, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (_dockWin != null) _dockWin.ApplyReflectionSettings(true, qualityKey);
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void AddTrayFeatherItem(Forms.ToolStripMenuItem parent, string label, int blend)
        {
            bool isFeather = string.Equals(Config.GlobalTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = isFeather && Config.GlobalTheme.FeatherBlend == blend;
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "feather";
                    next.FeatherBlend = blend;
                    UpdateTheme(true, next, true, Config.GlobalTheme.SyncTaskbar);
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void AddTrayCornerItem(Forms.ToolStripMenuItem parent, string label, double targetRadius)
        {
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = Math.Abs(Config.Dock.CornerRadius - targetRadius) < 1.5;
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (_dockWin != null) _dockWin.SetCornerRadius(targetRadius, true);
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void InvokeUI(Action action)
        {
            if (Application.Current != null)
            {
                Application.Current.Dispatcher.Invoke(action);
            }
        }

        private static Bitmap CreateSwatchBitmap(byte r, byte g, byte b)
        {
            Bitmap bmp = new Bitmap(14, 14);
            using (Graphics gr = Graphics.FromImage(bmp))
            {
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(r, g, b)))
                {
                    gr.FillRectangle(br, 1, 1, 12, 12);
                }
                using (Pen pen = new Pen(Color.FromArgb(140, 110, 110, 120), 1f))
                {
                    gr.DrawRectangle(pen, 1, 1, 11, 11);
                }
            }
            return bmp;
        }

        private static Icon CreateTrayIcon(ThemeSettings theme)
        {
            byte r, g, b;
            ThemeEngine.ResolveRgb(theme.ColorPreset, theme.CustomHex, out r, out g, out b);
            Color c1 = Color.FromArgb(245, Math.Min(255, r + 28), Math.Min(255, g + 28), Math.Min(255, b + 28));
            Color c2 = Color.FromArgb(255, Math.Max(0, r - 30), Math.Max(0, g - 30), Math.Max(0, b - 30));

            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics gr = Graphics.FromImage(bmp))
                {
                    gr.SmoothingMode = SmoothingMode.AntiAlias;
                    using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(2, 2, 28, 28), c1, c2, 45f))
                    {
                        gr.FillRectangle(br, 2, 2, 28, 28);
                    }
                    using (SolidBrush w = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                    {
                        gr.FillRectangle(w, 6, 7, 20, 4);
                        for (int row = 0; row < 2; row++)
                        {
                            for (int col = 0; col < 3; col++)
                            {
                                gr.FillRectangle(w, 7 + col * 7, 15 + row * 6, 4, 4);
                            }
                        }
                    }
                }
                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }

    public static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "GlassDesk_AllInOne_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                return;
            }

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                GlassDeskHost host = new GlassDeskHost();
                host.Start();
                app.Run();
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    _singleInstanceMutex.ReleaseMutex();
                    _singleInstanceMutex.Dispose();
                }
            }
        }
    }
}
