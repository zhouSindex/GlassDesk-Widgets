using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private void OnDockRightClick(object sender, MouseButtonEventArgs e)
        {
            ShowContextMenu(null);
            e.Handled = true;
        }

        private void ShowContextMenu(DockItemConfig targetItem)
        {
            ContextMenu menu = new ContextMenu();
            menu.Closed += delegate { _isContextMenuOpen = false; UpdateRenderingLoopState(); };
            _isContextMenuOpen = true;

            if (targetItem != null && targetItem.CanOperate)
            {
                MenuItem openItem = new MenuItem { Header = L.F("menu_open_item", targetItem.DisplayName) };
                openItem.Click += delegate { LaunchItem(targetItem); };
                menu.Items.Add(openItem);
                AddLaunchActions(menu,targetItem,null);

                MenuItem pinAppItem = new MenuItem
                {
                    Header = targetItem.IsPinned ? L.T("menu_unpin_item") : L.T("menu_pin_item"),
                    IsCheckable = true,
                    IsChecked = targetItem.IsPinned
                };
                pinAppItem.Click += delegate { ToggleItemPinned(targetItem); };
                menu.Items.Add(pinAppItem);

                MenuItem restoreOneItem = new MenuItem { Header = L.F("menu_restore_one", targetItem.DisplayName) };
                restoreOneItem.Click += delegate { RestoreSingleItemFromPopup(targetItem); };
                if (targetItem.IsFileSystem && DesktopLayoutManager.IsShortcutExtension(targetItem.Path))
                    menu.Items.Add(restoreOneItem);

                MenuItem removeItem = new MenuItem { Header = L.F("menu_remove_one", targetItem.DisplayName) };
                removeItem.Click += delegate
                {
                    if (!targetItem.IsFileSystem) { SetSystemItem(targetItem.Kind, false); return; }
                    if (!TryRestoreBeforeRemove(targetItem)) return;
                    int removedIdx = _dockCfg.Items.IndexOf(targetItem);
                    string removedName = targetItem.DisplayName ?? "";
                    bool addedExcluded = !_dockCfg.ExcludedShortcutNames.Contains(removedName);
                    if (addedExcluded)
                    {
                        _dockCfg.ExcludedShortcutNames.Add(removedName);
                    }
                    _dockCfg.Items.Remove(targetItem);
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();

                    // Group E3: 5-second G4 Undo Toast after removing an icon from Conveyor!
                    DesignTokens.ShowToast(
                        L.F("undo_toast_removed", removedName),
                        L.T("undo_toast_btn"),
                        delegate
                        {
                            if (!_dockCfg.Items.Contains(targetItem))
                            {
                                int ins = Math.Max(0, Math.Min(_dockCfg.Items.Count, removedIdx));
                                _dockCfg.Items.Insert(ins, targetItem);
                                if (addedExcluded) _dockCfg.ExcludedShortcutNames.Remove(removedName);
                                if (targetItem.ImportMode == DockShortcuts.HiddenMode && !targetItem.RemovedFromDesktop)
                                    DockShortcuts.Resume(_config);
                                AppDataStore.Save(_config);
                                _host.SyncWatchdogState();
                                RebuildTrackPreservingScroll();
                            }
                        },
                        5000);
                };
                menu.Items.Add(removeItem);
                menu.Items.Add(new Separator());
            }

            // Multi-conveyor management submenu
            MenuItem manageDockMenu = new MenuItem { Header = L.F("dock_manage_menu", _dockCfg.Name ?? L.T("dock_default_name")) };
            MenuItem newDockMi = new MenuItem { Header = L.T("dock_new") };
            newDockMi.Click += delegate { _host.PromptCreateNewConveyor(); };
            MenuItem renameDockMi = new MenuItem { Header = L.T("dock_rename") };
            renameDockMi.Click += delegate { _host.PromptRenameConveyor(this); };
            MenuItem badgeMi = new MenuItem { Header = L.T("dock_show_name_badge"), IsCheckable = true, IsChecked = _dockCfg.ShowNameBadge };
            badgeMi.Click += delegate { SetShowNameBadge(!_dockCfg.ShowNameBadge); _host.NotifySettingsChanged(); };
            MenuItem customStyleMi = new MenuItem { Header = L.T("dock_use_custom_style"), IsCheckable = true, IsChecked = _dockCfg.UseCustomStyle };
            customStyleMi.Click += delegate { _host.ToggleConveyorCustomStyle(this, !_dockCfg.UseCustomStyle); };
            MenuItem delDockMi = new MenuItem { Header = L.T("dock_delete"), IsEnabled = (_config.Docks != null && _config.Docks.Count > 1) };
            delDockMi.Click += delegate { _host.DeleteConveyor(this, true); };
            manageDockMenu.Items.Add(newDockMi);
            manageDockMenu.Items.Add(renameDockMi);
            manageDockMenu.Items.Add(new Separator());
            manageDockMenu.Items.Add(badgeMi);
            manageDockMenu.Items.Add(customStyleMi);
            manageDockMenu.Items.Add(new Separator());
            manageDockMenu.Items.Add(delDockMi);
            menu.Items.Add(manageDockMenu);
            menu.Items.Add(new Separator());

            // Scroll mode (Looping conveyor vs Static wheel scroll vs Cyclic paged mode)
            MenuItem modeMenu = new MenuItem { Header = L.T("menu_scroll_mode") };
            MenuItem modeLoop = new MenuItem { Header = L.T("mode_loop"), IsCheckable = true, IsChecked = _dockCfg.LoopScrolling };
            modeLoop.Click += delegate { SetScrollMode(true, false); };
            MenuItem modeStatic = new MenuItem { Header = L.T("mode_static"), IsCheckable = true, IsChecked = !_dockCfg.LoopScrolling && !_dockCfg.StaticPagedMode };
            modeStatic.Click += delegate { SetScrollMode(false, false); };
            MenuItem modePaged = new MenuItem { Header = L.T("mode_paged"), IsCheckable = true, IsChecked = !_dockCfg.LoopScrolling && _dockCfg.StaticPagedMode };
            modePaged.Click += delegate { SetScrollMode(false, true); };
            modeMenu.Items.Add(modeLoop);
            modeMenu.Items.Add(modeStatic);
            modeMenu.Items.Add(modePaged);
            menu.Items.Add(modeMenu);

            if (_dockCfg.LoopScrolling)
            {
                MenuItem pauseItem = new MenuItem { Header = _dockCfg.Paused ? L.T("menu_resume") : L.T("menu_pause") };
                pauseItem.Click += delegate { _dockCfg.Paused = !_dockCfg.Paused; AppDataStore.Save(_config); UpdateRenderingLoopState(); };
                menu.Items.Add(pauseItem);

                MenuItem speedMenu = new MenuItem { Header = L.T("menu_speed") };
                AddSpeedChoice(speedMenu, L.T("menu_speed_slow"), 22.0);
                AddSpeedChoice(speedMenu, L.T("menu_speed_med"), 48.0);
                AddSpeedChoice(speedMenu, L.T("menu_speed_fast"), 85.0);
                AddSpeedChoice(speedMenu, L.T("menu_speed_turbo"), 140.0);
                menu.Items.Add(speedMenu);

                MenuItem dirMenu = new MenuItem { Header = L.T("menu_direction") };
                MenuItem dirLeft = new MenuItem { Header = L.T("menu_dir_left"), IsCheckable = true, IsChecked = (_dockCfg.Direction == 1) };
                dirLeft.Click += delegate { _dockCfg.Direction = 1; AppDataStore.Save(_config); };
                MenuItem dirRight = new MenuItem { Header = L.T("menu_dir_right"), IsCheckable = true, IsChecked = (_dockCfg.Direction == -1) };
                dirRight.Click += delegate { _dockCfg.Direction = -1; AppDataStore.Save(_config); };
                dirMenu.Items.Add(dirLeft);
                dirMenu.Items.Add(dirRight);
                menu.Items.Add(dirMenu);
            }

            if (FollowsFestival && FestivalEngine.IsBtthActive())
            {
                MenuItem btthReplayMi = new MenuItem { Header = L.T("btth_menu_replay") };
                btthReplayMi.Click += delegate { LaunchBtthEntrance(false, null); };
                menu.Items.Add(btthReplayMi);
            }

            MenuItem orderMenu = new MenuItem { Header = L.T("menu_manage_order") };
            orderMenu.Click += delegate { OpenOrderManager(); };
            menu.Items.Add(orderMenu);

            // Proportional overall scale submenu (Auto-Fit Screen + 60%..150% instant switch)
            MenuItem scaleMenu = new MenuItem { Header = L.T("menu_dock_scale") };
            int autoPct = ComputeAdaptiveScaleForCurrentScreen();
            MenuItem autoScaleMi = new MenuItem
            {
                Header = L.F("menu_dock_scale_auto", autoPct),
                IsCheckable = true,
                IsChecked = _dockCfg.AutoScaleToScreen
            };
            autoScaleMi.Click += delegate
            {
                SetScaleSettings(true, _dockCfg.ScalePercent, false);
                AppDataStore.Save(_config);
                _host.NotifySettingsChanged();
            };
            scaleMenu.Items.Add(autoScaleMi);
            scaleMenu.Items.Add(new Separator());
            int[] quickScales = new int[] { 70, 85, 100, 115, 130, 150 };
            for (int qi = 0; qi < quickScales.Length; qi++)
            {
                int qs = quickScales[qi];
                MenuItem smi = new MenuItem
                {
                    Header = qs + "%",
                    IsCheckable = true,
                    IsChecked = (!_dockCfg.AutoScaleToScreen && _dockCfg.ScalePercent == qs)
                };
                smi.Click += delegate
                {
                    SetScaleSettings(false, qs, false);
                    AppDataStore.Save(_config);
                    _host.NotifySettingsChanged();
                };
                scaleMenu.Items.Add(smi);
            }
            menu.Items.Add(scaleMenu);

            // Windows System Taskbar mode submenu (Keep / Auto-Hide / Fully Off — instant save)
            MenuItem sysTbMenu = new MenuItem { Header = L.T("menu_sys_tb_mode") };
            string curSysTb = SystemTaskbarManager.NormalizeMode(_config != null ? _config.SystemTaskbarMode : "keep");
            string[,] tbOpts = new string[,]
            {
                { SystemTaskbarManager.ModeKeep,     L.T("set_sys_tb_keep") },
                { SystemTaskbarManager.ModeAutoHide, L.T("set_sys_tb_autohide") },
                { SystemTaskbarManager.ModeHide,     L.T("set_sys_tb_hide") }
            };
            for (int ti = 0; ti < 3; ti++)
            {
                string mk = tbOpts[ti, 0];
                MenuItem tmi = new MenuItem
                {
                    Header = tbOpts[ti, 1],
                    IsCheckable = true,
                    IsChecked = string.Equals(curSysTb, mk, StringComparison.OrdinalIgnoreCase)
                };
                tmi.Click += delegate
                {
                    _host.SetSystemTaskbarMode(mk, true, true);
                    _host.NotifySettingsChanged();
                };
                sysTbMenu.Items.Add(tmi);
            }
            menu.Items.Add(sysTbMenu);

            if (CanUndoReorder)
            {
                MenuItem undoOrderMi = new MenuItem { Header = L.T("menu_undo_reorder") };
                undoOrderMi.Click += delegate { UndoLastReorder(); };
                menu.Items.Add(undoOrderMi);
            }

            MenuItem hideNamesMi = new MenuItem
            {
                Header = L.T("dock_hide_names"),
                IsCheckable = true,
                IsChecked = _dockCfg.HideAppNames
            };
            hideNamesMi.Click += delegate
            {
                SetHideAppNames(!_dockCfg.HideAppNames);
                _host.NotifySettingsChanged();
            };
            menu.Items.Add(hideNamesMi);

            MenuItem displayMenu = new MenuItem { Header = L.T("dock_display_menu") };
            MenuItem modeNormal = new MenuItem { Header = L.T("dock_mode_normal"), IsCheckable = true, IsChecked = !_dockCfg.DrawerMode };
            modeNormal.Click += delegate { SetDrawerMode(false, false); };
            MenuItem modeDrawer = new MenuItem { Header = L.T("dock_mode_drawer"), IsCheckable = true, IsChecked = _dockCfg.DrawerMode };
            modeDrawer.Click += delegate { SetDrawerMode(true, true); };
            displayMenu.Items.Add(modeNormal);
            displayMenu.Items.Add(modeDrawer);
            menu.Items.Add(displayMenu);

            menu.Items.Add(new Separator());

            MenuItem colorMenu = new MenuItem { Header = L.T("menu_color") };
            MenuItem frostMenu = new MenuItem { Header = L.T("menu_frost") };
            MenuItem borderMenu = new MenuItem { Header = L.T("menu_border") };
            bool effectiveSyncAll = !_dockCfg.UseCustomStyle && _config.GlobalTheme.SyncAll;
            ThemeEngine.PopulateWpfThemeMenus(
                colorMenu, frostMenu, ActiveTheme, effectiveSyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateDockTheme(this, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomColorPickerForDock(this);
                },
                delegate
                {
                    _host.OpenCustomOpacitySliderDialogForDock(this);
                });
            ThemeEngine.PopulateWpfBorderMenu(
                borderMenu, ActiveTheme, effectiveSyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateDockTheme(this, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomBorderPickerForDock(this);
                },
                delegate
                {
                    _host.OpenCustomFeatherSliderDialogForDock(this);
                });
            MenuItem materialMenu = new MenuItem { Header = L.T("menu_material") };
            ThemeEngine.PopulateWpfMaterialMenu(
                materialMenu, ActiveTheme, effectiveSyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateDockTheme(this, next, syncAll, syncTb);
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
            if (FollowsFestival && OceanTheme.CanPlay)
            {
                var play = new MenuItem { Header = L.T("ocean_play") };
                play.Click += delegate { OceanTheme.Play(this); };
                menu.Items.Add(play);
            }

            MenuItem widthMenu = new MenuItem { Header = L.T("menu_width") };
            AddWidthChoice(widthMenu, L.T("menu_width_s"), 580);
            AddWidthChoice(widthMenu, L.T("menu_width_m"), 820);
            AddWidthChoice(widthMenu, L.T("menu_width_l"), 1040);
            AddWidthChoice(widthMenu, L.T("menu_width_xl"), 1280);
            menu.Items.Add(widthMenu);

            MenuItem cornerMenu = new MenuItem { Header = L.T("menu_corner") };
            double pillR = Math.Floor(CurrentDockHeight * 0.5);
            AddCornerChoice(cornerMenu, L.T("corner_0"), 0);
            AddCornerChoice(cornerMenu, L.T("corner_4"), 4);
            AddCornerChoice(cornerMenu, L.T("corner_10"), 10);
            AddCornerChoice(cornerMenu, L.T("corner_20"), 20);
            AddCornerChoice(cornerMenu, L.T("corner_32"), 32);
            AddCornerChoice(cornerMenu, L.T("corner_pill"), pillR);
            cornerMenu.Items.Add(new Separator());
            MenuItem customCornerMi = new MenuItem { Header = L.T("corner_slider") };
            customCornerMi.Click += delegate { OpenCornerRadiusSliderDialog(); };
            cornerMenu.Items.Add(customCornerMi);
            menu.Items.Add(cornerMenu);

            MenuItem reflMenu = new MenuItem { Header = L.T("menu_reflection") };
            MenuItem reflToggle = new MenuItem
            {
                Header = L.T("refl_enable"),
                IsCheckable = true,
                IsChecked = _dockCfg.WaterReflection
            };
            reflToggle.Click += delegate { ApplyReflectionSettings(!_dockCfg.WaterReflection, _dockCfg.ReflectionQuality); };
            reflMenu.Items.Add(reflToggle);
            reflMenu.Items.Add(new Separator());
            AddReflectionQualityChoice(reflMenu, L.T("refl_low"), "low");
            AddReflectionQualityChoice(reflMenu, L.T("refl_med"), "medium");
            AddReflectionQualityChoice(reflMenu, L.T("refl_high"), "high");
            menu.Items.Add(reflMenu);

            menu.Items.Add(new Separator());

            MenuItem pinDesktopItem = new MenuItem { Header = L.T("pin_desktop"), IsCheckable = true, IsChecked = _dockCfg.PinToDesktop };
            pinDesktopItem.Click += delegate { _dockCfg.PinToDesktop = true; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(pinDesktopItem);

            MenuItem topmostItem = new MenuItem { Header = L.T("pin_top"), IsCheckable = true, IsChecked = !_dockCfg.PinToDesktop };
            topmostItem.Click += delegate { _dockCfg.PinToDesktop = false; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(topmostItem);

            MenuItem lockItem = new MenuItem { Header = L.T("lock_pos"), IsCheckable = true, IsChecked = _dockCfg.Locked };
            lockItem.Click += delegate
            {
                _dockCfg.Locked = !_dockCfg.Locked;
                UpdateLeftGripModeVisual();
                AppDataStore.Save(_config);
            };
            menu.Items.Add(lockItem);

            menu.Items.Add(new Separator());

            MenuItem addItem = new MenuItem { Header = L.T("add_app") };
            addItem.Click += delegate { BrowseAndAddItem(); };
            menu.Items.Add(addItem);
            var systems = new MenuItem { Header = L.T("sys_add") };
            foreach (string value in SystemItems.Kinds)
            {
                string kind = value;
                var choice = new MenuItem { Header = SystemItems.Label(kind), IsEnabled = !SystemItems.Has(_dockCfg, kind) };
                choice.Click += delegate { SetSystemItem(kind, true); };
                systems.Items.Add(choice);
            }
            menu.Items.Add(systems);

            MenuItem autoSyncDesktopItem = new MenuItem
            {
                Header = L.T("auto_collect"),
                IsCheckable = true,
                IsChecked = _dockCfg.AutoCollectAndRestoreDesktop
            };
            autoSyncDesktopItem.Click += delegate
            {
                _dockCfg.AutoCollectAndRestoreDesktop = !_dockCfg.AutoCollectAndRestoreDesktop;
                _host.SyncWatchdogState();
                AppDataStore.Save(_config);
            };
            menu.Items.Add(autoSyncDesktopItem);

            MenuItem rescanItem = new MenuItem { Header = L.T("import_wizard") };
            rescanItem.Click += delegate { _host.RunDesktopShortcutImportWizard(false, _dockCfg); };
            menu.Items.Add(rescanItem);

            MenuItem restoreAllItem = new MenuItem { Header = L.T("restore_all") };
            restoreAllItem.Click += delegate { _host.RestoreAllHiddenDesktopShortcuts(); };
            menu.Items.Add(restoreAllItem);

            MenuItem pinLayoutItem = new MenuItem { Header = L.T("layout_capture_menu") };
            pinLayoutItem.Click += delegate { _host.CaptureAndPinDesktopLayoutInteractive(); };
            menu.Items.Add(pinLayoutItem);

            MenuItem resetPosItem = new MenuItem { Header = L.T("reset_dock_pos") };
            resetPosItem.Click += delegate { ResetPositionToTopCenter(); };
            menu.Items.Add(resetPosItem);

            MenuItem toggleFileBoxItem = new MenuItem
            {
                Header = _config.FileBox.Visible ? L.T("close_filebox") : L.T("open_filebox")
            };
            toggleFileBoxItem.Click += delegate { _host.SetFileBoxVisible(!_config.FileBox.Visible); };
            menu.Items.Add(toggleFileBoxItem);

            MenuItem hideItem = new MenuItem { Header = L.T("hide_dock") };
            hideItem.Click += delegate { _host.SetDockVisible(this, false); };
            menu.Items.Add(hideItem);

            MenuItem langMenu = new MenuItem { Header = L.T("menu_language") };
            ThemeEngine.PopulateWpfLanguageMenu(langMenu, delegate(string code) { _host.ChangeLanguage(code); });
            menu.Items.Add(langMenu);

            MenuItem startupItem = new MenuItem { Header = L.T("startup"), IsCheckable = true, IsChecked = StartupHelper.IsEnabled() };
            startupItem.Click += delegate { if (!StartupHelper.SetEnabled(!StartupHelper.IsEnabled())) MessageBox.Show(L.T("commit_startup")); };
            menu.Items.Add(startupItem);

            menu.Items.Add(new Separator());

            MenuItem settingsAllItem = new MenuItem { Header = L.T("tray_open_settings") };
            settingsAllItem.Click += delegate { _host.OpenSettingsWindow(SettingsWindow.TabDock, _dockCfg.Id); };
            menu.Items.Add(settingsAllItem);

            MenuItem exitItem = new MenuItem { Header = L.T("exit_app") };
            exitItem.Click += delegate { _host.ExitAll(); };
            menu.Items.Add(exitItem);

            menu.PlacementTarget = IsVisible ? (UIElement)this : null;
            menu.IsOpen = true;
        }

        private void AddSpeedChoice(MenuItem parent, string label, double speed)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = Math.Abs(_dockCfg.Speed - speed) < 1.0 };
            mi.Click += delegate { _dockCfg.Speed = speed; AppDataStore.Save(_config); };
            parent.Items.Add(mi);
        }

        private void AddReflectionQualityChoice(MenuItem parent, string label, string qualityKey)
        {
            string cur = _dockCfg.ReflectionQuality ?? "medium";
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = _dockCfg.WaterReflection && string.Equals(cur, qualityKey, StringComparison.OrdinalIgnoreCase)
            };
            mi.Click += delegate { ApplyReflectionSettings(true, qualityKey); };
            parent.Items.Add(mi);
        }

        private void AddWidthChoice(MenuItem parent, string label, double newWidth)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = Math.Abs(Width - newWidth) < 10 };
            mi.Click += delegate { SetDockWidth(newWidth); };
            parent.Items.Add(mi);
        }

        private void AddCornerChoice(MenuItem parent, string label, double targetRadius)
        {
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = Math.Abs(_dockCfg.CornerRadius - targetRadius) < 1.5
            };
            mi.Click += delegate { SetCornerRadius(targetRadius, true); };
            parent.Items.Add(mi);
        }
    }
}
