using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_boxCfg.SidebarMode) return;
            if (e.LeftButton == MouseButtonState.Pressed && !_boxCfg.Locked)
            {
                _isDraggingBox = true;
                try
                {
                    if (_hwnd != IntPtr.Zero)
                    {
                        NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                    }
                    DragMove();
                    _boxCfg.Left = Left;
                    _boxCfg.Top = Top;
                    AppDataStore.SaveDeferred(_config, 150);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
                finally
                {
                    _isDraggingBox = false;
                    ApplyTheme(false);
                    if (_boxCfg.PinToDesktop) ApplyPinMode();
                }
                e.Handled = true;
            }
        }

        private void OnBoxLocationChanged(object sender, EventArgs e)
        {
            if (IsLoaded && !_boxCfg.SidebarMode)
            {
                _boxCfg.Left = Left;
                _boxCfg.Top = Top;
            }
            if (_frameDecor != null)
            {
                _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
            }
        }

        private void OnBoxRightClick(object sender, MouseButtonEventArgs e)
        {
            ShowContextMenu(null);
            e.Handled = true;
        }

        private void ShowContextMenu(StoredEntry target)
        {
            ContextMenu menu = new ContextMenu();
            menu.Closed += delegate { _isContextMenuOpen = false; };
            _isContextMenuOpen = true;

            if (target != null)
            {
                MenuItem openMi = new MenuItem { Header = L.F("menu_open_item", target.Name) };
                openMi.Click += delegate { OpenEntry(target); };
                menu.Items.Add(openMi);

                MenuItem revealMi = new MenuItem { Header = L.T("reveal_explorer") };
                revealMi.Click += delegate { try { Process.Start("explorer.exe", "/select,\"" + target.FullPath + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); } };
                menu.Items.Add(revealMi);

                MenuItem renameMi = new MenuItem { Header = L.T("rename") };
                renameMi.Click += delegate { RenameEntryPrompt(target); };
                menu.Items.Add(renameMi);

                MenuItem moveBackMi = new MenuItem { Header = L.T("move_desktop") };
                moveBackMi.Click += delegate { MoveEntryBackToDesktop(target); };
                menu.Items.Add(moveBackMi);

                MenuItem deleteMi = new MenuItem { Header = L.T("recycle") };
                deleteMi.Click += delegate { RecycleEntry(target); };
                menu.Items.Add(deleteMi);

                menu.Items.Add(new Separator());
            }

            MenuItem newFolderMi = new MenuItem { Header = L.T("new_folder_menu") };
            newFolderMi.Click += delegate { CreateNewFolderPrompt(); };
            menu.Items.Add(newFolderMi);

            MenuItem sweepMi = new MenuItem { Header = L.T("sweep_desktop") };
            sweepMi.Click += delegate { SweepDesktopFilesIntoBox(); };
            menu.Items.Add(sweepMi);

            MenuItem openRootMi = new MenuItem { Header = L.T("open_storage_dir") };
            openRootMi.Click += delegate { try { Process.Start("explorer.exe", "\"" + _boxCfg.StoragePath + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); } };
            menu.Items.Add(openRootMi);

            menu.Items.Add(new Separator());

            MenuItem sortMenu = new MenuItem { Header = L.T("sort_mode") };
            AddSortChoice(sortMenu, L.T("sort_folders_recent"), "folders_recent");
            AddSortChoice(sortMenu, L.T("sort_recent"), "recent");
            AddSortChoice(sortMenu, L.T("sort_name"), "name");
            menu.Items.Add(sortMenu);

            MenuItem boxModeMenu = new MenuItem { Header = L.T("box_mode_menu") };
            MenuItem modeCardMi = new MenuItem
            {
                Header = L.T("box_mode_card"),
                IsCheckable = true,
                IsChecked = !_boxCfg.SidebarMode
            };
            modeCardMi.Click += delegate { SetSidebarMode(false, _boxCfg.SidebarSide, false); };
            MenuItem modeSideRightMi = new MenuItem
            {
                Header = L.T("box_mode_sidebar_right"),
                IsCheckable = true,
                IsChecked = _boxCfg.SidebarMode && IsRightSidebar
            };
            modeSideRightMi.Click += delegate { SetSidebarMode(true, "right", true); };
            MenuItem modeSideLeftMi = new MenuItem
            {
                Header = L.T("box_mode_sidebar_left"),
                IsCheckable = true,
                IsChecked = _boxCfg.SidebarMode && !IsRightSidebar
            };
            modeSideLeftMi.Click += delegate { SetSidebarMode(true, "left", true); };
            boxModeMenu.Items.Add(modeCardMi);
            boxModeMenu.Items.Add(modeSideRightMi);
            boxModeMenu.Items.Add(modeSideLeftMi);
            menu.Items.Add(boxModeMenu);

            MenuItem colorMenu = new MenuItem { Header = L.T("menu_color") };
            MenuItem frostMenu = new MenuItem { Header = L.T("menu_frost") };
            MenuItem borderMenu = new MenuItem { Header = L.T("menu_border") };
            ThemeEngine.PopulateWpfThemeMenus(
                colorMenu, frostMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomColorPicker(false);
                },
                delegate
                {
                    _host.OpenCustomOpacitySliderDialog(false);
                });
            ThemeEngine.PopulateWpfBorderMenu(
                borderMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomBorderPicker(false);
                },
                delegate
                {
                    _host.OpenCustomFeatherSliderDialog(false);
                });
            MenuItem materialMenu = new MenuItem { Header = L.T("menu_material") };
            ThemeEngine.PopulateWpfMaterialMenu(
                materialMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                });
            menu.Items.Add(materialMenu);
            menu.Items.Add(colorMenu);
            menu.Items.Add(frostMenu);
            menu.Items.Add(borderMenu);

            MenuItem festMenu = new MenuItem { Header = L.T("menu_festival") };
            FestivalEngine.PopulateWpfFestivalMenu(festMenu, _config.Festival, delegate(bool en, string mode)
            {
                _host.UpdateFestivalSettings(en, mode);
            });
            menu.Items.Add(festMenu);

            menu.Items.Add(new Separator());

            MenuItem pinDesktopMi = new MenuItem { Header = L.T("pin_desktop"), IsCheckable = true, IsChecked = _boxCfg.PinToDesktop };
            pinDesktopMi.Click += delegate { _boxCfg.PinToDesktop = true; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(pinDesktopMi);

            MenuItem topmostMi = new MenuItem { Header = L.T("pin_top"), IsCheckable = true, IsChecked = !_boxCfg.PinToDesktop };
            topmostMi.Click += delegate { _boxCfg.PinToDesktop = false; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(topmostMi);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsCheckable = true, IsChecked = _boxCfg.Locked };
            lockMi.Click += delegate
            {
                _boxCfg.Locked = !_boxCfg.Locked;
                _headerBar.Cursor = _boxCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
                AppDataStore.Save(_config);
            };
            menu.Items.Add(lockMi);

            MenuItem snapMi = new MenuItem { Header = L.T("reset_box_pos") };
            snapMi.Click += delegate { SnapToTopRight(); };
            menu.Items.Add(snapMi);

            MenuItem hideMi = new MenuItem { Header = L.T("close_filebox_hint") };
            hideMi.Click += delegate { _host.SetFileBoxVisible(false); };
            menu.Items.Add(hideMi);

            MenuItem langMenu = new MenuItem { Header = L.T("menu_language") };
            ThemeEngine.PopulateWpfLanguageMenu(langMenu, delegate(string code) { _host.ChangeLanguage(code); });
            menu.Items.Add(langMenu);

            MenuItem startupMi = new MenuItem { Header = L.T("startup"), IsCheckable = true, IsChecked = StartupHelper.IsEnabled() };
            startupMi.Click += delegate { if (!StartupHelper.SetEnabled(!StartupHelper.IsEnabled())) MessageBox.Show(L.T("commit_startup")); };
            menu.Items.Add(startupMi);

            MenuItem refreshMi = new MenuItem { Header = L.T("refresh") };
            refreshMi.Click += delegate { _iconCache.Clear(); _tiles.Clear(); _gridPanel.Children.Clear(); ReloadItems(); };
            menu.Items.Add(refreshMi);

            menu.Items.Add(new Separator());

            MenuItem settingsMi = new MenuItem { Header = L.T("tray_open_settings") };
            settingsMi.Click += delegate { _host.OpenSettingsWindow(SettingsWindow.TabFileBox); };
            menu.Items.Add(settingsMi);

            MenuItem exitMi = new MenuItem { Header = L.T("exit_app") };
            exitMi.Click += delegate { _host.ExitAll(); };
            menu.Items.Add(exitMi);

            menu.PlacementTarget = IsVisible ? (UIElement)this : null;
            menu.IsOpen = true;
        }

        public void SetLocked(bool locked)
        {
            _boxCfg.Locked = locked;
            if (_headerBar != null) _headerBar.Cursor = (_boxCfg.SidebarMode || _boxCfg.Locked) ? Cursors.Arrow : Cursors.SizeAll;
            AppDataStore.Save(_config);
        }

        public void SetSortMode(string mode)
        {
            _boxCfg.SortMode = mode;
            AppDataStore.Save(_config);
            ReloadItems();
        }

        private void AddSortChoice(MenuItem parent, string label, string mode)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = string.Equals(_boxCfg.SortMode, mode, StringComparison.OrdinalIgnoreCase) };
            mi.Click += delegate { SetSortMode(mode); };
            parent.Items.Add(mi);
        }
    }
}
