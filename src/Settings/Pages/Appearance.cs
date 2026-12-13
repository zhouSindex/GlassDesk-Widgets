using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class SettingsWindow
    {
        private void BuildAppearancePage()
        {
            GlassDeskConfig cfg = _host.Config;
            _draft.SyncDockTopology(cfg);
            bool isGlobal = string.Equals(_themeTargetKey, "global", StringComparison.OrdinalIgnoreCase);
            bool isFileBox = string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase);
            DockSettings editDock = GetEditingDockConfig();
            if (_themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase) && editDock == null)
            {
                _themeTargetKey = "global";
                isGlobal = true;
            }
            DockSettings visualDock = editDock ?? GetSelectedDockCfg() ?? cfg.Dock;
            DockVisualDraft dv = (visualDock != null) ? _draft.GetOrCreateDockDraft(visualDock) : null;
            ThemeSettings active = GetEditingThemeDraft();

            // Style Card 1: Scope & Independent Style Control (explicit opt-in checkbox, zero popup!)
            StackPanel scopeCard = AddCard(L.T("set_app_scope_card"));
            if (editDock != null && dv != null)
            {
                AddToggleRow(scopeCard, L.F("set_app_custom_dock_title", editDock.Name),
                    L.T("set_app_custom_dock_draft_desc"), dv.UseCustomStyle, delegate(bool v)
                {
                    dv.UseCustomStyle = v;
                    if (v) dv.LocalTheme = _draft.GlobalTheme.Clone();
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                });
            }
            else if (isFileBox)
            {
                bool boxCustom = !_draft.GlobalTheme.SyncAll;
                AddToggleRow(scopeCard, L.T("set_app_custom_box_title"),
                    L.T("set_app_custom_box_desc"), boxCustom, delegate(bool v)
                {
                    _draft.GlobalTheme.SyncAll = !v;
                    if (v) _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                });
            }
            else
            {
                AddToggleRow(scopeCard, L.T("set_app_sync_box_title"), L.T("set_app_sync_box_desc"), _draft.GlobalTheme.SyncAll, delegate(bool v)
                {
                    _draft.GlobalTheme.SyncAll = v;
                    if (v) _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    UpdateLivePreviewStrip(false);
                    RefreshDraftIndicators();
                    RebuildActivePage();
                });

                List<string> customNames = _draft.GetIndependentWidgetNames(cfg);
                if (customNames.Count > 0)
                {
                    Border ovBox = new Border
                    {
                        Background = WarnBannerBg,
                        BorderBrush = WarnBannerBorder,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(10, 7, 10, 7),
                        Margin = new Thickness(0, 4, 0, 8)
                    };
                    CheckBox ovChk = new CheckBox
                    {
                        IsChecked = _draft.OverwriteIndependentOnGlobalApply,
                        Content = new TextBlock
                        {
                            Text = L.F("set_app_overwrite_custom_chk", customNames.Count, string.Join("、", customNames.ToArray())),
                            FontSize = 11.4,
                            FontFamily = UiFont,
                            Foreground = WarnBannerText,
                            TextWrapping = TextWrapping.Wrap
                        },
                        VerticalContentAlignment = VerticalAlignment.Center
                    };
                    ovChk.Checked += delegate { _draft.OverwriteIndependentOnGlobalApply = true; PushLiveDesktopPreview(false); RefreshDraftIndicators(); };
                    ovChk.Unchecked += delegate { _draft.OverwriteIndependentOnGlobalApply = false; PushLiveDesktopPreview(false); RefreshDraftIndicators(); };
                    ovBox.Child = ovChk;
                    scopeCard.Children.Add(ovBox);
                }

                // One-click Recommended Minimal Liquid Preset (stages into draft — never bypasses Apply!)
                Grid recRow = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                recRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                recRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                recRow.Children.Add(new TextBlock
                {
                    Text = L.T("set_preview_rec_desc"),
                    FontSize = 11.2, FontFamily = UiFont, Foreground = TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 12, 0)
                });
                Button recBtn = CreateActionButton(L.T("set_preview_rec_draft_btn"), false, IconSparkle);
                recBtn.Click += delegate
                {
                    bool keepTb = _draft.GlobalTheme.SyncTaskbar;
                    bool keepSyncAll = _draft.GlobalTheme.SyncAll;
                    ThemeSettings rec = ThemeSettings.CreateDefault();
                    rec.SyncTaskbar = keepTb;
                    rec.SyncAll = keepSyncAll;
                    _draft.GlobalTheme = rec.Clone();
                    if (keepSyncAll) _draft.FileBoxTheme = rec.Clone();
                    _draft.Festival.Enabled = false;
                    EnsureSingleDockFollowsGlobalDraft();
                    if (cfg.Docks != null)
                    {
                        bool single = (cfg.Docks.Count == 1);
                        for (int i = 0; i < cfg.Docks.Count; i++)
                        {
                            DockVisualDraft ddv = _draft.GetOrCreateDockDraft(cfg.Docks[i]);
                            if (!ddv.UseCustomStyle || _draft.OverwriteIndependentOnGlobalApply || single)
                            {
                                ddv.CornerRadius = 23.0;
                                ddv.WaterReflection = false;
                            }
                        }
                    }
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                };
                Grid.SetColumn(recBtn, 1);
                recRow.Children.Add(recBtn);
                scopeCard.Children.Add(recRow);
            }

            // Card 2: Glass Material
            StackPanel matCard = AddCard(L.T("mat_card_title"));
            bool isLiq = ThemeEngine.IsLiquidMaterial(active);
            AddPillGroupRow(matCard, L.T("mat_label"),
                new string[] { L.T("mat_frosted"), L.T("mat_liquid") },
                isLiq ? 1 : 0, delegate(int idx)
            {
                MutateEditingThemeDraft(delegate(ThemeSettings t)
                {
                    t.GlassMaterial = (idx == 1) ? "liquid" : "frosted";
                }, false, false);
            });
            matCard.Children.Add(new TextBlock
            {
                Text = L.T("mat_desc"),
                FontSize = 11.0, FontFamily = UiFont, Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -2, 0, 0)
            });

            // Card 3: Color & Opacity
            StackPanel colorCard = AddCard(L.T("set_grp_color_opacity"));
            AddToggleRow(colorCard, L.T("set_follow_sys_title"), L.T("set_follow_sys_desc"), active.FollowSystemTheme, delegate(bool v)
            {
                MutateEditingThemeDraft(delegate(ThemeSettings t)
                {
                    t.FollowSystemTheme = v;
                }, false, true);
            });

            WrapPanel swatches = new WrapPanel { Margin = new Thickness(0, 4, 0, 8), Opacity = active.FollowSystemTheme ? 0.55 : 1.0 };
            for (int i = 0; i < ThemeEngine.Presets.Length; i++)
            {
                ColorPresetDef preset = ThemeEngine.Presets[i];
                bool selected = !active.FollowSystemTheme && string.Equals(active.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 6, 12, 6),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = selected ? AccentSoftBg : BgWindow,
                    BorderBrush = selected ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(selected ? 1.6 : 1.0)
                };
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new Border
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
                    Background = CreateFrozenBrush(255, preset.R, preset.G, preset.B),
                    BorderBrush = SwatchBorder, BorderThickness = new Thickness(0.8),
                    Margin = new Thickness(0, 0, 7, 0)
                });
                row.Children.Add(new TextBlock
                {
                    Text = L.T("preset_" + preset.Key),
                    FontSize = 12, FontFamily = UiFont,
                    Foreground = selected ? AccentBrush : TextPrimary,
                    FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal
                });
                chip.Child = row;
                string pKey = preset.Key;
                var presetButton = SurfaceButton(chip, L.T("preset_" + preset.Key));
                presetButton.Click += delegate
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.FollowSystemTheme = false;
                        t.ColorPreset = pKey;
                    }, false, true);
                };
                swatches.Children.Add(presetButton);
            }
            colorCard.Children.Add(swatches);

            Button customColorBtn = CreateActionButton(L.T("set_app_color_picker_btn"), false, IconPalette);
            customColorBtn.HorizontalAlignment = HorizontalAlignment.Left;
            customColorBtn.Margin = new Thickness(0, 0, 0, 10);
            customColorBtn.Click += delegate { OpenDraftColorPicker(false); };
            colorCard.Children.Add(customColorBtn);

            int curOp = ThemeEngine.GetEffectiveOpacityPercent(active);
            AddLiveSliderWithPills(
                colorCard, L.T("set_app_opacity_label"),
                0, 100, curOp, "%",
                new int[] { 0, 18, 27, 43, 68, 100 },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.FrostLevel = "custom";
                        t.CustomOpacity = v;
                    }, true, false);
                },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.FrostLevel = "custom";
                        t.CustomOpacity = v;
                    }, false, false);
                });

            // Card 4: Border & Size
            StackPanel borderCard = AddCard(L.T("set_grp_border_size"));
            string curBMode = active.BorderMode ?? "normal";
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLace = ThemeEngine.IsLaceBorder(active);
            int bIdx = string.Equals(curBMode, "custom", StringComparison.OrdinalIgnoreCase) ? 1
                : (string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase) ? 2
                : (isSideless ? 3 : (isLace ? 4 : 0)));
            AddPillGroupRow(borderCard, L.T("set_app_border_label"),
                new string[] { L.T("set_app_border_normal"), L.T("set_app_border_custom"), L.T("set_app_border_feather"), L.T("border_sideless"), L.T("border_lace") },
                bIdx, delegate(int idx)
            {
                string nextMode = (idx == 1) ? "custom"
                    : ((idx == 2) ? "feather"
                    : ((idx == 3) ? "sideless"
                    : ((idx == 4) ? "lace" : "normal")));
                MutateEditingThemeDraft(delegate(ThemeSettings t) { t.BorderMode = nextMode; }, false, true);
            });

            if (bIdx == 1)
            {
                Button borderColBtn = CreateActionButton(L.T("set_app_border_pick_btn"), false, IconDrop);
                borderColBtn.HorizontalAlignment = HorizontalAlignment.Left;
                borderColBtn.Margin = new Thickness(0, 2, 0, 8);
                borderColBtn.Click += delegate { OpenDraftColorPicker(true); };
                borderCard.Children.Add(borderColBtn);
            }
            else if (bIdx == 4)
            {
                string curLace = ThemeEngine.NormalizeLaceStyle(active.BorderLaceStyle);
                string[] laceLabels = new string[ThemeEngine.AllLaceStyleKeys.Length];
                int laceIdx = 0;
                for (int li = 0; li < ThemeEngine.AllLaceStyleKeys.Length; li++)
                {
                    string lk = ThemeEngine.AllLaceStyleKeys[li];
                    laceLabels[li] = L.T("lace_" + lk);
                    if (string.Equals(curLace, lk, StringComparison.OrdinalIgnoreCase)) laceIdx = li;
                }
                AddPillGroupRow(borderCard, L.T("border_lace_menu"), laceLabels, laceIdx, delegate(int li)
                {
                    string lk = ThemeEngine.AllLaceStyleKeys[Math.Max(0, Math.Min(ThemeEngine.AllLaceStyleKeys.Length - 1, li))];
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.BorderMode = "lace";
                        t.BorderLaceStyle = lk;
                    }, false, false);
                });

                WrapPanel laceActions = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
                Button laceColBtn = CreateActionButton(L.T("border_lace_color"), false, IconDrop);
                laceColBtn.Margin = new Thickness(0, 0, 8, 4);
                laceColBtn.Click += delegate { OpenDraftColorPicker(true); };
                laceActions.Children.Add(laceColBtn);

                Button laceAutoBtn = CreateActionButton(L.T("border_lace_auto_color"), false, IconReset);
                laceAutoBtn.Click += delegate
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.BorderMode = "lace";
                        t.BorderCustomHex = "#FFFFFF";
                    }, false, false);
                };
                laceActions.Children.Add(laceAutoBtn);
                borderCard.Children.Add(laceActions);
            }

            AddLiveSliderWithPills(
                borderCard,
                isSideless ? L.T("blend_slider_sideless") : L.T("set_app_feather_label"),
                0, 100, Math.Max(0, Math.Min(100, active.FeatherBlend)), "%",
                new int[] { 0, 25, 50, 75, 100 },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        if (!ThemeEngine.IsSidelessBorder(t)) t.BorderMode = "feather";
                        t.FeatherBlend = v;
                    }, true, false);
                },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        if (!ThemeEngine.IsSidelessBorder(t)) t.BorderMode = "feather";
                        t.FeatherBlend = v;
                    }, false, false);
                });

            if (!isFileBox && dv != null)
            {
                int maxScreenW = Math.Max(600, (int)Math.Round(NativeMethods.GetPrimaryWorkAreaDip(this).Width - 40));
                AddLiveSliderWithPills(
                    borderCard, L.T("set_dock_width_label"),
                    300, maxScreenW, Math.Max(300, Math.Min(maxScreenW, (int)Math.Round(dv.Width))), " px",
                    new int[] { 480, 680, 820, 1040, Math.Min(1280, maxScreenW) },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, v, null);
                        UpdateLivePreviewStrip(true);
                        PushLiveDesktopPreview(true);
                        RefreshDraftIndicators();
                    },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, v, null);
                        UpdateLivePreviewStrip(false);
                        PushLiveDesktopPreview(false);
                        RebuildTargetPills();
                        RefreshDraftIndicators();
                    });

                double refH = (visualDock != null && visualDock.HideAppNames)
                    ? (dv.WaterReflection ? 94.0 : 74.0)
                    : (dv.WaterReflection ? 110.0 : 92.0);
                int maxR = Math.Max(20, (int)Math.Floor(refH * 0.5));
                AddLiveSliderWithPills(
                    borderCard, L.T("set_dock_radius_label"),
                    0, maxR, (int)Math.Round(Math.Min(maxR, dv.CornerRadius)), " px",
                    new int[] { 0, 12, Math.Min(23, maxR), maxR },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, null, v);
                        UpdateLivePreviewStrip(true);
                        PushLiveDesktopPreview(true);
                        RefreshDraftIndicators();
                    },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, null, v);
                        UpdateLivePreviewStrip(false);
                        PushLiveDesktopPreview(false);
                        RebuildTargetPills();
                        RefreshDraftIndicators();
                    });
            }

            // Card 5: Reflection (live desktop preview, saved only on Apply)
            if (!isFileBox && dv != null)
            {
                StackPanel reflCard = AddCard(L.T("set_grp_reflection"));
                AddToggleRow(reflCard, L.T("set_dock_refl_title"), L.T("set_dock_refl_desc"), dv.WaterReflection, delegate(bool v)
                {
                    SetDockReflectionDraft(isGlobal, dv, v, dv.ReflectionQuality);
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                });
                if (dv.WaterReflection)
                {
                    string q = dv.ReflectionQuality ?? "medium";
                    int qIdx = string.Equals(q, "low", StringComparison.OrdinalIgnoreCase) ? 0
                        : (string.Equals(q, "high", StringComparison.OrdinalIgnoreCase) ? 2 : 1);
                    AddPillGroupRow(reflCard, L.T("set_dock_refl_quality"),
                        new string[] { L.T("set_dock_refl_low"), L.T("set_dock_refl_med"), L.T("set_dock_refl_high") },
                        qIdx, delegate(int idx)
                    {
                        string qk = (idx == 0) ? "low" : ((idx == 2) ? "high" : "medium");
                        SetDockReflectionDraft(isGlobal, dv, true, qk);
                        PushLiveDesktopPreview(false);
                        RebuildTargetPills();
                        RefreshDraftIndicators();
                    });
                    if (!RenderPerformance.AllowDynamicReflection)
                    {
                        reflCard.Children.Add(new TextBlock
                        {
                            Text = L.F("set_refl_capped_note", GetTierDisplayName(RenderPerformance.EffectiveTier)),
                            FontSize = 10.8, FontFamily = UiFont, Foreground = DraftChipText,
                            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                        });
                    }
                }
            }

            // Card 6: System Taskbar Sync (strictly draft-only until Apply!)
            StackPanel tbCard = AddCard(L.T("set_grp_taskbar"));
            string tbEngine = ThemeEngine.GetTaskbarEngineMode();
            string tbDescKey = "set_app_sync_tb_desc_win11";
            if (string.Equals(tbEngine, "ttb", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_ttb";
            else if (string.Equals(tbEngine, "win10_swca", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_win10";
            else if (string.Equals(tbEngine, "win11_ttb_stopped", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_ttb_stopped";

            AddToggleRow(tbCard, L.T("set_app_sync_tb_title"), L.T(tbDescKey), _draft.GlobalTheme.SyncTaskbar, delegate(bool v)
            {
                _draft.GlobalTheme.SyncTaskbar = v;
                RebuildTargetPills();
                RefreshDraftIndicators();
            });
            if (string.Equals(tbEngine, "win11_accent", StringComparison.Ordinal))
            {
                Button getTtbBtn = CreateActionButton(L.T("set_app_get_ttb_btn"), false, IconDownload);
                getTtbBtn.HorizontalAlignment = HorizontalAlignment.Left;
                getTtbBtn.Margin = new Thickness(0, 4, 0, 0);
                getTtbBtn.Click += delegate { ThemeEngine.LaunchTranslucentTBDownload(); };
                tbCard.Children.Add(getTtbBtn);
            }
        }
    }
}
