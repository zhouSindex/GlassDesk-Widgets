using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();

            Forms.ToolStripMenuItem openSettings = new Forms.ToolStripMenuItem(L.T("tray_open_settings"));
            openSettings.Font = new Font(openSettings.Font, System.Drawing.FontStyle.Bold);
            openSettings.Click += delegate { InvokeUI(delegate { OpenSettingsWindow(0); }); };
            _trayMenu.Items.Add(openSettings);
            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                string dLabel = (_dockWins.Count == 1)
                    ? L.T("tray_show_dock")
                    : (dw.DockCfg.Name ?? L.F("set_dock_fallback_name", i + 1));
                Forms.ToolStripMenuItem dVis = new Forms.ToolStripMenuItem(dLabel);
                dVis.Checked = dw.DockCfg.Visible;
                dVis.Click += delegate { InvokeUI(delegate { SetDockVisible(dw, !dw.DockCfg.Visible); }); };
                _trayMenu.Items.Add(dVis);
            }

            Forms.ToolStripMenuItem newDockTray = new Forms.ToolStripMenuItem(L.T("dock_new"));
            newDockTray.Click += delegate { InvokeUI(delegate { PromptCreateNewConveyor(); }); };
            _trayMenu.Items.Add(newDockTray);

            Forms.ToolStripMenuItem dockModeSub = new Forms.ToolStripMenuItem(L.T("dock_display_menu"));
            Forms.ToolStripMenuItem dmNormal = new Forms.ToolStripMenuItem(L.T("dock_mode_normal"));
            dmNormal.Checked = !Config.Dock.DrawerMode;
            dmNormal.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetDrawerMode(false, false); }); };
            Forms.ToolStripMenuItem dmDrawer = new Forms.ToolStripMenuItem(L.T("dock_mode_drawer"));
            dmDrawer.Checked = Config.Dock.DrawerMode;
            dmDrawer.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetDrawerMode(true, true); }); };
            dockModeSub.DropDownItems.Add(dmNormal);
            dockModeSub.DropDownItems.Add(dmDrawer);
            _trayMenu.Items.Add(dockModeSub);

            Forms.ToolStripMenuItem boxVis = new Forms.ToolStripMenuItem(L.T("tray_show_box"));
            boxVis.Checked = Config.FileBox.Visible;
            boxVis.Click += delegate { InvokeUI(delegate { SetFileBoxVisible(!Config.FileBox.Visible); }); };
            _trayMenu.Items.Add(boxVis);

            Forms.ToolStripMenuItem boxModeSub = new Forms.ToolStripMenuItem(L.T("box_mode_menu"));
            bool boxIsRight = !string.Equals(Config.FileBox.SidebarSide, "left", StringComparison.OrdinalIgnoreCase);
            Forms.ToolStripMenuItem bmCard = new Forms.ToolStripMenuItem(L.T("box_mode_card"));
            bmCard.Checked = !Config.FileBox.SidebarMode;
            bmCard.Click += delegate { InvokeUI(delegate { if (_boxWin != null) _boxWin.SetSidebarMode(false, Config.FileBox.SidebarSide, false); }); };
            Forms.ToolStripMenuItem bmRight = new Forms.ToolStripMenuItem(L.T("box_mode_sidebar_right"));
            bmRight.Checked = Config.FileBox.SidebarMode && boxIsRight;
            bmRight.Click += delegate { InvokeUI(delegate { if (_boxWin != null) _boxWin.SetSidebarMode(true, "right", true); }); };
            Forms.ToolStripMenuItem bmLeft = new Forms.ToolStripMenuItem(L.T("box_mode_sidebar_left"));
            bmLeft.Checked = Config.FileBox.SidebarMode && !boxIsRight;
            bmLeft.Click += delegate { InvokeUI(delegate { if (_boxWin != null) _boxWin.SetSidebarMode(true, "left", true); }); };
            boxModeSub.DropDownItems.Add(bmCard);
            boxModeSub.DropDownItems.Add(bmRight);
            boxModeSub.DropDownItems.Add(bmLeft);
            _trayMenu.Items.Add(boxModeSub);

            Forms.ToolStripMenuItem musicVis = new Forms.ToolStripMenuItem(L.T("tray_show_music"));
            musicVis.Checked = (Config.MusicWidget != null && Config.MusicWidget.Enabled);
            musicVis.Click += delegate { InvokeUI(delegate { SetMusicWidgetEnabled(!(Config.MusicWidget != null && Config.MusicWidget.Enabled)); }); };
            _trayMenu.Items.Add(musicVis);

            Forms.ToolStripMenuItem clockVis = new Forms.ToolStripMenuItem(L.T("tray_show_clock"));
            clockVis.Checked = (Config.ClockWidget != null && Config.ClockWidget.Enabled);
            clockVis.Click += delegate { InvokeUI(delegate { SetClockWidgetEnabled(!(Config.ClockWidget != null && Config.ClockWidget.Enabled)); }); };
            _trayMenu.Items.Add(clockVis);

            Forms.ToolStripMenuItem aiqVis = new Forms.ToolStripMenuItem(L.T("tray_show_aiq"));
            aiqVis.Checked = (Config.AiQuotaWidget != null && Config.AiQuotaWidget.Enabled);
            aiqVis.Click += delegate { InvokeUI(delegate { SetAiQuotaWidgetEnabled(!(Config.AiQuotaWidget != null && Config.AiQuotaWidget.Enabled)); }); };
            _trayMenu.Items.Add(aiqVis);

            Forms.ToolStripMenuItem sysMonVis = new Forms.ToolStripMenuItem(L.T("tray_show_sysmon"));
            sysMonVis.Checked = (Config.SystemMonitorWidget != null && Config.SystemMonitorWidget.Enabled);
            sysMonVis.Click += delegate { InvokeUI(delegate { SetSystemMonitorWidgetEnabled(!(Config.SystemMonitorWidget != null && Config.SystemMonitorWidget.Enabled)); }); };
            _trayMenu.Items.Add(sysMonVis);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            // Scroll mode + App order manager
            Forms.ToolStripMenuItem scrollSub = new Forms.ToolStripMenuItem(L.T("menu_scroll_mode"));
            Forms.ToolStripMenuItem modeLoop = new Forms.ToolStripMenuItem(L.T("mode_loop"));
            modeLoop.Checked = Config.Dock.LoopScrolling;
            modeLoop.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetScrollMode(true, false); }); };
            Forms.ToolStripMenuItem modeStatic = new Forms.ToolStripMenuItem(L.T("mode_static"));
            modeStatic.Checked = !Config.Dock.LoopScrolling && !Config.Dock.StaticPagedMode;
            modeStatic.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetScrollMode(false, false); }); };
            Forms.ToolStripMenuItem modePaged = new Forms.ToolStripMenuItem(L.T("mode_paged"));
            modePaged.Checked = !Config.Dock.LoopScrolling && Config.Dock.StaticPagedMode;
            modePaged.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetScrollMode(false, true); }); };
            scrollSub.DropDownItems.Add(modeLoop);
            scrollSub.DropDownItems.Add(modeStatic);
            scrollSub.DropDownItems.Add(modePaged);
            _trayMenu.Items.Add(scrollSub);

            Forms.ToolStripMenuItem orderMi = new Forms.ToolStripMenuItem(L.T("menu_manage_order"));
            orderMi.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.OpenOrderManager(); }); };
            _trayMenu.Items.Add(orderMi);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            // Color submenu (direct immediate switch from tray menu)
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
                        next.FollowSystemTheme = false;
                        next.ColorPreset = preset.Key;
                        UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                        NotifySettingsChanged();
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
            colorSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem syncTbTray = new Forms.ToolStripMenuItem(L.T("sync_taskbar"));
            syncTbTray.Checked = Config.GlobalTheme.SyncTaskbar;
            syncTbTray.Click += delegate
            {
                InvokeUI(delegate
                {
                    UpdateTheme(true, Config.GlobalTheme.Clone(), Config.GlobalTheme.SyncAll, !Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            colorSub.DropDownItems.Add(syncTbTray);
            _trayMenu.Items.Add(colorSub);

            // Frost submenu (direct immediate switch)
            Forms.ToolStripMenuItem frostSub = new Forms.ToolStripMenuItem(L.T("menu_frost"));
            AddTrayFrostItem(frostSub, L.T("frost_ice"), "ice");
            AddTrayFrostItem(frostSub, L.T("frost_clear"), "clear");
            AddTrayFrostItem(frostSub, L.T("frost_soft"), "soft");
            AddTrayFrostItem(frostSub, L.T("frost_rich"), "rich");
            AddTrayFrostItem(frostSub, L.T("frost_none"), "none");
            frostSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem customOpMi = new Forms.ToolStripMenuItem(
                L.F("frost_custom_slider", ThemeEngine.GetEffectiveOpacityPercent(Config.GlobalTheme)));
            customOpMi.Checked = string.Equals(Config.GlobalTheme.FrostLevel, "custom", StringComparison.OrdinalIgnoreCase);
            customOpMi.Click += delegate { InvokeUI(delegate { OpenCustomOpacitySliderDialog(true); }); };
            frostSub.DropDownItems.Add(customOpMi);
            _trayMenu.Items.Add(frostSub);

            // Border style submenu (direct immediate switch)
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
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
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
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            borderSub.DropDownItems.Add(bFeather);

            Forms.ToolStripMenuItem bSideless = new Forms.ToolStripMenuItem(L.T("border_sideless"));
            bSideless.Checked = ThemeEngine.IsSidelessBorder(Config.GlobalTheme);
            bSideless.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "sideless";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            borderSub.DropDownItems.Add(bSideless);

            Forms.ToolStripMenuItem bLaceSub = new Forms.ToolStripMenuItem(L.T("border_lace_menu"));
            bool isLaceTray = ThemeEngine.IsLaceBorder(Config.GlobalTheme);
            string curLaceTray = ThemeEngine.NormalizeLaceStyle(Config.GlobalTheme.BorderLaceStyle);
            for (int li = 0; li < ThemeEngine.AllLaceStyleKeys.Length; li++)
            {
                string lk = ThemeEngine.AllLaceStyleKeys[li];
                Forms.ToolStripMenuItem lItem = new Forms.ToolStripMenuItem(L.T("lace_" + lk));
                lItem.Checked = isLaceTray && string.Equals(curLaceTray, lk, StringComparison.OrdinalIgnoreCase);
                lItem.Click += delegate
                {
                    InvokeUI(delegate
                    {
                        ThemeSettings next = Config.GlobalTheme.Clone();
                        next.BorderMode = "lace";
                        next.BorderLaceStyle = lk;
                        UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                        NotifySettingsChanged();
                    });
                };
                bLaceSub.DropDownItems.Add(lItem);
            }
            bLaceSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem lCol = new Forms.ToolStripMenuItem(L.T("border_lace_color"));
            lCol.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (!ThemeEngine.IsLaceBorder(Config.GlobalTheme))
                    {
                        ThemeSettings next = Config.GlobalTheme.Clone();
                        next.BorderMode = "lace";
                        UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    }
                    OpenLiveCustomBorderPicker(true);
                });
            };
            bLaceSub.DropDownItems.Add(lCol);
            Forms.ToolStripMenuItem lAuto = new Forms.ToolStripMenuItem(L.T("border_lace_auto_color"));
            lAuto.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "lace";
                    next.BorderCustomHex = "#FFFFFF";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            bLaceSub.DropDownItems.Add(lAuto);
            borderSub.DropDownItems.Add(bLaceSub);

            borderSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            AddTrayFeatherItem(borderSub, L.T("blend_30"), 30);
            AddTrayFeatherItem(borderSub, L.T("blend_55"), 55);
            AddTrayFeatherItem(borderSub, L.T("blend_80"), 80);
            AddTrayFeatherItem(borderSub, L.T("blend_100"), 100);
            borderSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem customBlendMi = new Forms.ToolStripMenuItem(
                L.F("blend_custom_slider", Math.Max(0, Math.Min(100, Config.GlobalTheme.FeatherBlend))));
            customBlendMi.Checked = string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase)
                || ThemeEngine.IsSidelessBorder(Config.GlobalTheme);
            customBlendMi.Click += delegate { InvokeUI(delegate { OpenCustomFeatherSliderDialog(true); }); };
            borderSub.DropDownItems.Add(customBlendMi);
            _trayMenu.Items.Add(borderSub);

            // Glass Material submenu (direct immediate switch)
            Forms.ToolStripMenuItem matSub = new Forms.ToolStripMenuItem(L.T("menu_material"));
            bool isLiq = ThemeEngine.IsLiquidMaterial(Config.GlobalTheme);
            Forms.ToolStripMenuItem mFrosted = new Forms.ToolStripMenuItem(L.T("mat_frosted"));
            mFrosted.Checked = !isLiq;
            mFrosted.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.GlassMaterial = "frosted";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            Forms.ToolStripMenuItem mLiquid = new Forms.ToolStripMenuItem(L.T("mat_liquid"));
            mLiquid.Checked = isLiq;
            mLiquid.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.GlassMaterial = "liquid";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            matSub.DropDownItems.Add(mFrosted);
            matSub.DropDownItems.Add(mLiquid);
            _trayMenu.Items.Add(matSub);

            // Festival atmosphere theme submenu (direct immediate switch)
            Forms.ToolStripMenuItem festSub = new Forms.ToolStripMenuItem(L.T("menu_festival"));
            bool festEn = (Config.Festival != null && Config.Festival.Enabled);
            string festMode = (Config.Festival != null && !string.IsNullOrEmpty(Config.Festival.Mode)) ? Config.Festival.Mode : "auto";

            Forms.ToolStripMenuItem fEnable = new Forms.ToolStripMenuItem(L.T("fest_enable"));
            fEnable.Checked = festEn;
            fEnable.Click += delegate { InvokeUI(delegate { UpdateFestivalSettings(!festEn, festMode); }); };
            festSub.DropDownItems.Add(fEnable);

            festSub.DropDownItems.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem fAuto = new Forms.ToolStripMenuItem(L.F("fest_mode_auto", FestivalEngine.GetAutoDetectionSummary(Config.Festival)));
            fAuto.Checked = festEn && string.Equals(festMode, "auto", StringComparison.OrdinalIgnoreCase);
            fAuto.Click += delegate { InvokeUI(delegate { UpdateFestivalSettings(true, "auto"); }); };
            festSub.DropDownItems.Add(fAuto);

            festSub.DropDownItems.Add(new Forms.ToolStripSeparator());

            for (int i = 0; i < FestivalEngine.AllFestivalKeys.Length; i++)
            {
                string fk = FestivalEngine.AllFestivalKeys[i];
                if (i == 7) festSub.DropDownItems.Add(new Forms.ToolStripSeparator());
                FestivalPalette fp = FestivalEngine.GetPalette(fk);
                Forms.ToolStripMenuItem fItem = new Forms.ToolStripMenuItem(L.T("fest_mode_" + fk));
                fItem.Checked = festEn && string.Equals(festMode, fk, StringComparison.OrdinalIgnoreCase);
                if (fp != null) fItem.Image = CreateSwatchBitmap(fp.BaseR, fp.BaseG, fp.BaseB);
                fItem.Click += delegate { InvokeUI(delegate { UpdateFestivalSettings(true, fk); }); };
                festSub.DropDownItems.Add(fItem);
            }

            if (festEn && string.Equals(festMode, "naiwa", StringComparison.OrdinalIgnoreCase))
            {
                festSub.DropDownItems.Add(new Forms.ToolStripSeparator());
                Forms.ToolStripMenuItem fLaugh = new Forms.ToolStripMenuItem(L.T("fest_naiwa_trigger"));
                fLaugh.Click += delegate { InvokeUI(delegate { NaiwaAudioPlayer.PlayThunderLaugh(); }); };
                festSub.DropDownItems.Add(fLaugh);

                Forms.ToolStripMenuItem packSub = new Forms.ToolStripMenuItem(L.T("fest_naiwa_pack"));
                for (int c = 0; c < NaiwaAudioPlayer.Clips.Length; c++)
                {
                    int clipIdx = c;
                    Forms.ToolStripMenuItem cItem = new Forms.ToolStripMenuItem(NaiwaAudioPlayer.Clips[c].Label);
                    cItem.Click += delegate { InvokeUI(delegate { NaiwaAudioPlayer.PlayClipByIndex(clipIdx); }); };
                    packSub.DropDownItems.Add(cItem);
                }
                festSub.DropDownItems.Add(packSub);
            }

            festSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem fNote = new Forms.ToolStripMenuItem(L.T("fest_note_opacity"));
            fNote.Enabled = false;
            festSub.DropDownItems.Add(fNote);
            _trayMenu.Items.Add(festSub);

            // Water reflection submenu (direct immediate switch)
            Forms.ToolStripMenuItem reflSub = new Forms.ToolStripMenuItem(L.T("menu_tray_refl"));
            Forms.ToolStripMenuItem reflOn = new Forms.ToolStripMenuItem(L.T("refl_enable"));
            reflOn.Checked = Config.Dock.WaterReflection;
            reflOn.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.ApplyReflectionSettings(!Config.Dock.WaterReflection, Config.Dock.ReflectionQuality); }); };
            reflSub.DropDownItems.Add(reflOn);
            reflSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            AddTrayReflItem(reflSub, L.T("refl_low"), "low");
            AddTrayReflItem(reflSub, L.T("refl_med"), "medium");
            AddTrayReflItem(reflSub, L.T("refl_high"), "high");
            _trayMenu.Items.Add(reflSub);

            // Conveyor corner radius submenu (direct immediate switch)
            Forms.ToolStripMenuItem cornerSub = new Forms.ToolStripMenuItem(L.T("menu_tray_corner"));
            double pillR = (DockWin != null)
                ? Math.Floor(DockWin.CurrentDockHeightPublic * 0.5)
                : (Config.Dock.HideAppNames ? (Config.Dock.WaterReflection ? 47.0 : 37.0) : (Config.Dock.WaterReflection ? 55.0 : 46.0));
            AddTrayCornerItem(cornerSub, L.T("corner_0"), 0);
            AddTrayCornerItem(cornerSub, L.T("corner_4"), 4);
            AddTrayCornerItem(cornerSub, L.T("corner_10"), 10);
            AddTrayCornerItem(cornerSub, L.T("corner_20"), 20);
            AddTrayCornerItem(cornerSub, L.T("corner_32"), 32);
            AddTrayCornerItem(cornerSub, L.T("corner_pill"), pillR);
            cornerSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem cornerSliderMi = new Forms.ToolStripMenuItem(L.T("corner_slider"));
            cornerSliderMi.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.OpenCornerRadiusSliderDialog(); }); };
            cornerSub.DropDownItems.Add(cornerSliderMi);
            _trayMenu.Items.Add(cornerSub);

            // Windows System Taskbar mode submenu (keep / autohide / hide)
            Forms.ToolStripMenuItem sysTbSub = new Forms.ToolStripMenuItem(L.T("menu_sys_tb_mode"));
            string curSysTb = SystemTaskbarManager.NormalizeMode(Config.SystemTaskbarMode);
            string[,] sysTbOpts = new string[,]
            {
                { SystemTaskbarManager.ModeKeep, L.T("set_sys_tb_keep") },
                { SystemTaskbarManager.ModeAutoHide, L.T("set_sys_tb_autohide") },
                { SystemTaskbarManager.ModeHide, L.T("set_sys_tb_hide") }
            };
            for (int ti = 0; ti < 3; ti++)
            {
                string mk = sysTbOpts[ti, 0];
                Forms.ToolStripMenuItem tmi = new Forms.ToolStripMenuItem(sysTbOpts[ti, 1]);
                tmi.Checked = string.Equals(curSysTb, mk, StringComparison.OrdinalIgnoreCase);
                tmi.Click += delegate
                {
                    InvokeUI(delegate
                    {
                        SetSystemTaskbarMode(mk, true, true);
                        NotifySettingsChanged();
                    });
                };
                sysTbSub.DropDownItems.Add(tmi);
            }
            _trayMenu.Items.Add(sysTbSub);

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

            Forms.ToolStripMenuItem movePrimary = new Forms.ToolStripMenuItem(L.T("tray_move_to_primary"));
            movePrimary.Click += delegate { InvokeUI(MoveAllWidgetsToPrimaryScreen); };
            _trayMenu.Items.Add(movePrimary);

            Forms.ToolStripMenuItem resetPos = new Forms.ToolStripMenuItem(L.T("tray_reset_all"));
            resetPos.Click += delegate { InvokeUI(ResetAllPositions); };
            _trayMenu.Items.Add(resetPos);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem openBoxDir = new Forms.ToolStripMenuItem(L.T("open_storage_dir"));
            openBoxDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Config.FileBox.StoragePath + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            };
            _trayMenu.Items.Add(openBoxDir);

            Forms.ToolStripMenuItem autoCollectMi = new Forms.ToolStripMenuItem(L.T("auto_collect"));
            autoCollectMi.Checked = Config.Dock.AutoCollectAndRestoreDesktop;
            autoCollectMi.Click += delegate
            {
                InvokeUI(delegate
                {
                    Config.Dock.AutoCollectAndRestoreDesktop = !Config.Dock.AutoCollectAndRestoreDesktop;
                    SyncWatchdogState();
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

            Forms.ToolStripMenuItem recMgrMi = new Forms.ToolStripMenuItem(L.T("tray_recovery_mgr"));
            recMgrMi.Click += delegate { InvokeUI(OpenRecoveryManagerDialog); };
            _trayMenu.Items.Add(recMgrMi);

            Forms.ToolStripMenuItem setupWizMi = new Forms.ToolStripMenuItem(L.T("tray_setup_wizard"));
            setupWizMi.Click += delegate { InvokeUI(delegate { OpenSetupWizardDialog(false); }); };
            _trayMenu.Items.Add(setupWizMi);

            Forms.ToolStripMenuItem pinLayoutMi = new Forms.ToolStripMenuItem(L.T("layout_capture_menu"));
            pinLayoutMi.Click += delegate { InvokeUI(CaptureAndPinDesktopLayoutInteractive); };
            _trayMenu.Items.Add(pinLayoutMi);

            Forms.ToolStripMenuItem openCfgDir = new Forms.ToolStripMenuItem(L.T("tray_open_cfg"));
            openCfgDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + AppDataStore.DataDir + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            };
            _trayMenu.Items.Add(openCfgDir);

            Forms.ToolStripMenuItem startupMi = new Forms.ToolStripMenuItem(L.T("startup"));
            startupMi.Checked = StartupHelper.IsEnabled();
            startupMi.Click += delegate { if (!StartupHelper.SetEnabled(!StartupHelper.IsEnabled())) MessageBox.Show(L.T("commit_startup")); };
            _trayMenu.Items.Add(startupMi);

            Forms.ToolStripMenuItem checkUpdMi = new Forms.ToolStripMenuItem(L.T("tray_check_update"));
            checkUpdMi.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (Updater != null) Updater.CheckNowAsync(true);
                });
            };
            _trayMenu.Items.Add(checkUpdMi);

            Forms.ToolStripMenuItem whatsNewMi = new Forms.ToolStripMenuItem(L.T("tray_whats_new"));
            whatsNewMi.Click += delegate
            {
                InvokeUI(OpenWhatsNewDialog);
            };
            _trayMenu.Items.Add(whatsNewMi);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem uninstallMi = new Forms.ToolStripMenuItem(L.T("tray_uninstall"));
            uninstallMi.Click += delegate { InvokeUI(OpenUninstallDialog); };
            _trayMenu.Items.Add(uninstallMi);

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
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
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
                    if (DockWin != null) DockWin.ApplyReflectionSettings(true, qualityKey);
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void AddTrayFeatherItem(Forms.ToolStripMenuItem parent, string label, int blend)
        {
            bool isFeather = string.Equals(Config.GlobalTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(Config.GlobalTheme);
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = (isFeather || isSideless) && Config.GlobalTheme.FeatherBlend == blend;
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    if (!ThemeEngine.IsSidelessBorder(next)) next.BorderMode = "feather";
                    next.FeatherBlend = blend;
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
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
                    if (DockWin != null) DockWin.SetCornerRadius(targetRadius, true);
                });
            };
            parent.DropDownItems.Add(mi);
        }
    }
}
