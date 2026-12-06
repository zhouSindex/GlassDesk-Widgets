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
        private DateTime _lastTaskbarPreviewSyncUtc = DateTime.MinValue;

        public void Start()
        {
            Config = AppDataStore.Load();

            if (!Config.Initialized)
            {
                RunDesktopShortcutImportWizard(true);
                Config.Initialized = true;
                AppDataStore.Save(Config);
            }

            _dockWin = new ConveyorWindow(this);
            _boxWin = new FileBoxWindow(this);

            if (Config.Dock.Visible) _dockWin.Show();
            if (Config.FileBox.Visible) _boxWin.Show();

            SetupTrayIcon();

            // Helpful subtle balloon tip so a friend immediately knows where the widgets live
            try
            {
                _trayIcon.BalloonTipTitle = "琉璃桌面 GlassDesk 已就绪";
                _trayIcon.BalloonTipText = "顶部应用传送带与右上角 3×3 文件收纳箱已浮现在壁纸上方（右键组件或本图标可随时换色、置顶与设置）。";
                _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
                _trayIcon.ShowBalloonTip(4000);
            }
            catch
            {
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

            FirstRunPickerWindow picker = new FirstRunPickerWindow(candidates);
            bool? res = picker.ShowDialog();
            if (res != true || !picker.Confirmed) return;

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
                    if (string.IsNullOrEmpty(existing.OriginalDesktopPath)) existing.OriginalDesktopPath = cand.SourcePath;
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
            int restored = 0;
            for (int i = 0; i < Config.Dock.Items.Count; i++)
            {
                DockItemConfig item = Config.Dock.Items[i];
                if (item.RemovedFromDesktop || !string.IsNullOrEmpty(item.OriginalDesktopPath))
                {
                    if (AppDataStore.RestoreShortcutToDesktop(item))
                    {
                        restored++;
                    }
                }
            }
            AppDataStore.Save(Config);
            if (restored > 0)
            {
                MessageBox.Show(string.Format("已将 {0} 个快捷方式还原到桌面！", restored), "还原完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("当前没有需要还原的桌面快捷方式。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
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

            LiveColorPickerWindow picker = new LiveColorPickerWindow(initR, initG, initB, delegate(byte r, byte g, byte b)
            {
                string hex = string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
                ApplyLivePreviewRgb(fromDock, hex, syncAll, syncTb);
            });

            bool? res = picker.ShowDialog();
            if (res == true && picker.Confirmed)
            {
                ThemeSettings committed = active.Clone();
                committed.ColorPreset = "custom";
                committed.CustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);
                UpdateTheme(fromDock, committed, syncAll, syncTb);
            }
            else
            {
                // Restore original themes cleanly if cancelled
                Config.GlobalTheme = origGlobal;
                Config.Dock.LocalTheme = origDock;
                Config.FileBox.LocalTheme = origBox;
                if (_dockWin != null) _dockWin.ApplyTheme();
                if (_boxWin != null) _boxWin.ApplyTheme();
                if (syncAll && syncTb)
                {
                    ResolvedGlassStyle origResolved = ThemeEngine.Resolve(Config.GlobalTheme);
                    ThemeEngine.SyncTranslucentTB(origResolved.TaskbarRgbaHex);
                }
                UpdateTrayIconColor();
            }
        }

        private void ApplyLivePreviewRgb(bool fromDock, string hex, bool syncAll, bool syncTaskbar)
        {
            if (syncAll)
            {
                Config.GlobalTheme.ColorPreset = "custom";
                Config.GlobalTheme.CustomHex = hex;
                Config.Dock.LocalTheme.ColorPreset = "custom";
                Config.Dock.LocalTheme.CustomHex = hex;
                Config.FileBox.LocalTheme.ColorPreset = "custom";
                Config.FileBox.LocalTheme.CustomHex = hex;

                if (_dockWin != null) _dockWin.ApplyTheme();
                if (_boxWin != null) _boxWin.ApplyTheme();

                if (syncTaskbar && (DateTime.UtcNow - _lastTaskbarPreviewSyncUtc).TotalMilliseconds >= 120)
                {
                    _lastTaskbarPreviewSyncUtc = DateTime.UtcNow;
                    ResolvedGlassStyle resolved = ThemeEngine.Resolve(Config.GlobalTheme);
                    ThemeEngine.SyncTranslucentTB(resolved.TaskbarRgbaHex);
                }
            }
            else
            {
                if (fromDock)
                {
                    Config.Dock.LocalTheme.ColorPreset = "custom";
                    Config.Dock.LocalTheme.CustomHex = hex;
                    if (_dockWin != null) _dockWin.ApplyTheme();
                }
                else
                {
                    Config.FileBox.LocalTheme.ColorPreset = "custom";
                    Config.FileBox.LocalTheme.CustomHex = hex;
                    if (_boxWin != null) _boxWin.ApplyTheme();
                }
            }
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
            _trayIcon.Text = "琉璃桌面 GlassDesk（右键管理 / 双击置顶查看）";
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

            Forms.ToolStripMenuItem dockVis = new Forms.ToolStripMenuItem("显示顶部应用传送带");
            dockVis.Checked = Config.Dock.Visible;
            dockVis.Click += delegate { InvokeUI(delegate { SetDockVisible(!Config.Dock.Visible); }); };
            _trayMenu.Items.Add(dockVis);

            Forms.ToolStripMenuItem boxVis = new Forms.ToolStripMenuItem("显示右上角 3×3 文件收纳箱");
            boxVis.Checked = Config.FileBox.Visible;
            boxVis.Click += delegate { InvokeUI(delegate { SetFileBoxVisible(!Config.FileBox.Visible); }); };
            _trayMenu.Items.Add(boxVis);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            // Color submenu
            Forms.ToolStripMenuItem colorSub = new Forms.ToolStripMenuItem("切换配色色系");
            for (int i = 0; i < ThemeEngine.Presets.Length; i++)
            {
                ColorPresetDef preset = ThemeEngine.Presets[i];
                Forms.ToolStripMenuItem ci = new Forms.ToolStripMenuItem(preset.DisplayName);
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
            Forms.ToolStripMenuItem customCi = new Forms.ToolStripMenuItem("自定义实时取色...");
            customCi.Checked = string.Equals(Config.GlobalTheme.ColorPreset, "custom", StringComparison.OrdinalIgnoreCase);
            customCi.Click += delegate
            {
                InvokeUI(delegate { OpenLiveCustomColorPicker(true); });
            };
            colorSub.DropDownItems.Add(customCi);
            _trayMenu.Items.Add(colorSub);

            // Frost submenu
            Forms.ToolStripMenuItem frostSub = new Forms.ToolStripMenuItem("磨砂透明度");
            AddTrayFrostItem(frostSub, "极透轻磨砂（~18%）", "ice");
            AddTrayFrostItem(frostSub, "清透磨砂（~30% 推荐）", "clear");
            AddTrayFrostItem(frostSub, "柔和磨砂（~45%）", "soft");
            AddTrayFrostItem(frostSub, "浓郁雾面（~65%）", "rich");
            AddTrayFrostItem(frostSub, "纯透明无背景（0%）", "none");
            _trayMenu.Items.Add(frostSub);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem pinDesk = new Forms.ToolStripMenuItem("全部贴在壁纸上方（不挡窗口）");
            pinDesk.Checked = Config.Dock.PinToDesktop && Config.FileBox.PinToDesktop;
            pinDesk.Click += delegate { InvokeUI(delegate { SetAllPinMode(true); }); };
            _trayMenu.Items.Add(pinDesk);

            Forms.ToolStripMenuItem pinTop = new Forms.ToolStripMenuItem("全部悬浮置顶（随时可见）");
            pinTop.Checked = !Config.Dock.PinToDesktop && !Config.FileBox.PinToDesktop;
            pinTop.Click += delegate { InvokeUI(delegate { SetAllPinMode(false); }); };
            _trayMenu.Items.Add(pinTop);

            Forms.ToolStripMenuItem resetPos = new Forms.ToolStripMenuItem("一键归位（顶部居中 + 右上角）");
            resetPos.Click += delegate { InvokeUI(ResetAllPositions); };
            _trayMenu.Items.Add(resetPos);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem openBoxDir = new Forms.ToolStripMenuItem("打开文件收纳箱目录");
            openBoxDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Config.FileBox.StoragePath + "\""); } catch { }
            };
            _trayMenu.Items.Add(openBoxDir);

            Forms.ToolStripMenuItem importShortcuts = new Forms.ToolStripMenuItem("从桌面选择导入快捷方式...");
            importShortcuts.Click += delegate { InvokeUI(delegate { RunDesktopShortcutImportWizard(false); }); };
            _trayMenu.Items.Add(importShortcuts);

            Forms.ToolStripMenuItem restoreShortcuts = new Forms.ToolStripMenuItem("还原已隐藏的桌面快捷方式");
            restoreShortcuts.Click += delegate { InvokeUI(RestoreAllHiddenDesktopShortcuts); };
            _trayMenu.Items.Add(restoreShortcuts);

            Forms.ToolStripMenuItem openCfgDir = new Forms.ToolStripMenuItem("打开软件配置与数据目录");
            openCfgDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + AppDataStore.DataDir + "\""); } catch { }
            };
            _trayMenu.Items.Add(openCfgDir);

            Forms.ToolStripMenuItem startupMi = new Forms.ToolStripMenuItem("开机自动启动");
            startupMi.Checked = StartupHelper.IsEnabled();
            startupMi.Click += delegate { StartupHelper.SetEnabled(!StartupHelper.IsEnabled()); };
            _trayMenu.Items.Add(startupMi);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem exitMi = new Forms.ToolStripMenuItem("退出琉璃桌面");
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
