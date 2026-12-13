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
        private void AddSystemIcons(StackPanel card, ConveyorWindow dock)
        {
            if (dock == null) return;
            var hint = Txt(L.T("sys_hint"),12.5,TextSecondary,3);
            hint.Margin = new Thickness(0,6,0,3);
            card.Children.Add(hint);
            foreach (string value in SystemItems.Kinds)
            {
                string kind = value;
                AddToggleRow(card, SystemItems.Label(kind), null,
                    SystemItems.Has(dock.DockCfg, kind), delegate(bool enabled)
                    {
                        if (!dock.SetSystemItem(kind, enabled)) RebuildActivePage(true);
                    });
            }
        }

        private void BuildDockPage()
        {
            GlassDeskConfig cfg = _host.Config;
            _draft.SyncDockTopology(cfg);

            EnsureValidSelectedDock();
            DockSettings visualDock = GetSelectedDockCfg() ?? cfg.Dock;
            ConveyorWindow activeDockWin = (visualDock != null && _host != null) ? _host.FindDockById(visualDock.Id) : GetSelectedDockWin();
            // Widget Card 1: Conveyor Management
            string dockTitleSub = (visualDock != null && (cfg.Docks == null || cfg.Docks.Count < 2))
                ? L.F("set_dock_current_prefix", string.IsNullOrEmpty(visualDock.Name) ? L.F("set_dock_fallback_name", 1) : visualDock.Name)
                : null;
            StackPanel dockMgrCard = AddCard(L.T("set_card_dock_mgr"), dockTitleSub);

            BuildDockPicker(dockMgrCard, cfg, visualDock);
            if (visualDock == null || cfg.Docks == null || cfg.Docks.Count == 0)
            {
                AddActionRow(dockMgrCard, L.T("set_dock_empty_hint"), null, L.T("set_dock_new_btn"), true, false, IconPlus, delegate
                {
                    ConveyorWindow created = _host.PromptCreateNewConveyor();
                    if (created != null)
                    {
                        _selectedDockId = created.DockCfg.Id;
                        _draft.SyncDockTopology(cfg);
                        _sysSnap.SyncDockTopology(cfg);
                        RebuildTargetPills();
                        RebuildActivePage(true);
                    }
                });
            }
            else
            {
                WrapPanel crudRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
                Button newBtn = CreateActionButton(L.T("set_dock_new_btn"), true, IconPlus);
                newBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                newBtn.Click += delegate
                {
                    ConveyorWindow created = _host.PromptCreateNewConveyor();
                    if (created != null)
                    {
                        _selectedDockId = created.DockCfg.Id;
                        _draft.SyncDockTopology(cfg);
                        _sysSnap.SyncDockTopology(cfg);
                        RebuildTargetPills();
                        RebuildActivePage(true);
                    }
                };
                crudRow.Children.Add(newBtn);

                Button renBtn = CreateActionButton(L.T("set_dock_rename_short"), false, IconEdit);
                renBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                renBtn.Click += delegate
                {
                    if (activeDockWin != null) _host.PromptRenameConveyor(activeDockWin);
                    RebuildTargetPills();
                    RebuildActivePage(true);
                };
                crudRow.Children.Add(renBtn);

                Button orderBtn = CreateActionButton(L.T("set_dock_order_btn"), false, IconList);
                orderBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                orderBtn.Click += delegate { if (activeDockWin != null) activeDockWin.OpenOrderManager(); };
                crudRow.Children.Add(orderBtn);

                if (activeDockWin != null && activeDockWin.CanUndoReorder)
                {
                    Button undoBtn = CreateActionButton(L.T("menu_undo_reorder"), false, IconReset);
                    undoBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                    undoBtn.Click += delegate { activeDockWin.UndoLastReorder(); RebuildActivePage(true); };
                    crudRow.Children.Add(undoBtn);
                }

                bool canDelete = (_host.DockWins.Count > 1);
                Button delBtn = CreateActionButton(L.T("set_dock_delete_btn"), false, IconTrash, true);
                delBtn.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);
                delBtn.IsEnabled = canDelete;
                delBtn.Opacity = canDelete ? 1.0 : 0.45;
                ToolTipService.SetShowOnDisabled(delBtn, true);
                if (!canDelete) delBtn.ToolTip = L.T("set_dock_del_last_tip");
                delBtn.Click += delegate
                {
                    if (activeDockWin != null && _host.DeleteConveyor(activeDockWin, true))
                    {
                        EnsureValidSelectedDock();
                        _draft.SyncDockTopology(cfg);
                        _sysSnap.SyncDockTopology(cfg);
                        RebuildTargetPills();
                        RebuildActivePage(true);
                    }
                };
                crudRow.Children.Add(delBtn);
                dockMgrCard.Children.Add(crudRow);
                var orderHint = Txt(L.T("set_dock_pin_tip"),12.5,TextSecondary,5);
                orderHint.Margin = new Thickness(0,2,0,6);
                dockMgrCard.Children.Add(orderHint);
                AddSystemIcons(dockMgrCard, activeDockWin);

                // Widget Card 2: Conveyor Display
                StackPanel dockDispCard = AddCard(L.T("set_card_dock_disp"));
                AddToggleRow(dockDispCard, L.T("set_dock_vis_title"), L.T("set_dock_vis_desc"), visualDock.Visible, delegate(bool v)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (activeDockWin != null) _host.SetDockVisible(activeDockWin, v);
                        else visualDock.Visible = v;
                    });
                });
                AddToggleRow(dockDispCard, L.T("dock_hide_names_title"), L.T("set_hide_names_focus_desc"), visualDock.HideAppNames, delegate(bool v)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (activeDockWin != null) activeDockWin.SetHideAppNames(v);
                        else visualDock.HideAppNames = v;
                        UpdateLivePreviewStrip(false);
                    });
                });
                AddToggleRow(dockDispCard, L.T("set_dock_badge_title"), L.T("set_dock_badge_desc"), visualDock.ShowNameBadge, delegate(bool v)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (activeDockWin != null) activeDockWin.SetShowNameBadge(v);
                        else visualDock.ShowNameBadge = v;
                    });
                });
                AddPillGroupRow(dockDispCard, L.T("set_display_mode"),
                    new string[] { L.T("set_dock_mode_float"), L.T("set_dock_mode_drawer") },
                    visualDock.DrawerMode ? 1 : 0, delegate(int idx)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (activeDockWin != null) activeDockWin.SetDrawerMode(idx == 1, idx == 1);
                        else visualDock.DrawerMode = (idx == 1);
                    });
                });
                AddPillGroupRow(dockDispCard, L.T("set_zorder_label"),
                    new string[] { L.T("set_zorder_desk"), L.T("set_zorder_top") },
                    visualDock.PinToDesktop ? 0 : 1, delegate(int idx)
                {
                    RunSystemLivePreview(delegate
                    {
                        visualDock.PinToDesktop = (idx == 0);
                        if (activeDockWin != null) activeDockWin.ApplyPinMode();
                    });
                });
                AddToggleRow(dockDispCard, L.T("set_dock_lock_title"), L.T("set_dock_lock_desc"), visualDock.Locked, delegate(bool v)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (activeDockWin != null) activeDockWin.SetLocked(v);
                        else visualDock.Locked = v;
                    });
                });

                // Adaptive Screen Scale + Manual 60%-150% Proportional Scaling
                int curAutoPct = (activeDockWin != null)
                    ? activeDockWin.ComputeAdaptiveScaleForCurrentScreen()
                    : DisplayPositionHelper.ComputeAdaptiveDockScalePercent(NativeMethods.GetPrimaryWorkAreaDip(this));
                TextBlock autoScaleHint = Txt(L.F("set_dock_scale_auto_fmt", curAutoPct), DesignTokens.FontCaption, TextSecondary, 2);
                autoScaleHint.Visibility = visualDock.AutoScaleToScreen ? Visibility.Visible : Visibility.Collapsed;
                autoScaleHint.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);

                AddToggleRow(dockDispCard, L.T("set_dock_autoscale_title"), L.T("set_dock_autoscale_desc"), visualDock.AutoScaleToScreen, delegate(bool v)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (activeDockWin != null) activeDockWin.SetScaleSettings(v, visualDock.ScalePercent, false);
                        else visualDock.AutoScaleToScreen = v;
                    });
                    autoScaleHint.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                });
                dockDispCard.Children.Add(autoScaleHint);

                AddLiveSliderWithPills(
                    dockDispCard, L.T("set_dock_scale_label"),
                    60, 150, visualDock.AutoScaleToScreen ? curAutoPct : visualDock.ScalePercent, "%",
                    new int[] { 75, 90, 100, 115, 130 },
                    delegate(int v)
                    {
                        autoScaleHint.Visibility = Visibility.Collapsed;
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetScaleSettings(false, v, true);
                            else { visualDock.AutoScaleToScreen = false; visualDock.ScalePercent = v; }
                        });
                    },
                    delegate(int v)
                    {
                        autoScaleHint.Visibility = Visibility.Collapsed;
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetScaleSettings(false, v, false);
                            else { visualDock.AutoScaleToScreen = false; visualDock.ScalePercent = v; }
                        });
                    },
                    5);

                AddToggleRow(dockDispCard, L.T("set_dock_genie_title"), L.T("set_dock_genie_desc"), cfg.WindowGenieAnimationEnabled, delegate(bool v)
                {
                    RunSystemLivePreview(delegate { cfg.WindowGenieAnimationEnabled = v; });
                });

                // Widget Card 3: Conveyor Motion (in-place collapsible loop panel — zero full-page rebuild!)
                StackPanel dockMotionCard = AddCard(L.T("set_card_dock_motion"));
                StackPanel loopDetailPanel = new StackPanel
                {
                    Visibility = visualDock.LoopScrolling ? Visibility.Visible : Visibility.Collapsed
                };
                int sMode = visualDock.LoopScrolling ? 0 : (visualDock.StaticPagedMode ? 2 : 1);
                AddPillGroupRow(dockMotionCard, L.T("set_dock_run_mode"),
                    new string[] { L.T("set_dock_run_loop"), L.T("set_dock_run_static"), L.T("set_dock_run_paged") },
                    sMode, delegate(int idx)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (activeDockWin != null) activeDockWin.SetScrollMode(idx == 0, idx == 2);
                        else { visualDock.LoopScrolling = (idx == 0); visualDock.StaticPagedMode = (idx == 2); }
                    });
                    loopDetailPanel.Visibility = (idx == 0) ? Visibility.Visible : Visibility.Collapsed;
                });
                AddToggleRow(loopDetailPanel, L.T("set_dock_pause_title"), L.T("set_dock_pause_desc"), visualDock.Paused, delegate(bool v)
                {
                    RunSystemLivePreview(delegate
                    {
                        visualDock.Paused = v;
                        if (activeDockWin != null) activeDockWin.UpdateRenderingLoopState();
                    });
                });
                AddLiveSliderWithPills(
                    loopDetailPanel, L.T("set_dock_speed_label"),
                    10, 180, (int)Math.Round(visualDock.Speed), " px/s",
                    new int[] { 22, 48, 85, 140 },
                    delegate(int v) { RunSystemLivePreview(delegate { visualDock.Speed = v; }); },
                    delegate(int v) { RunSystemLivePreview(delegate { visualDock.Speed = v; }); },
                    2);
                AddPillGroupRow(loopDetailPanel, L.T("set_dock_dir_label"),
                    new string[] { L.T("set_dock_dir_left"), L.T("set_dock_dir_right") },
                    visualDock.Direction >= 0 ? 0 : 1, delegate(int idx)
                {
                    RunSystemLivePreview(delegate { visualDock.Direction = (idx == 0) ? 1 : -1; });
                });
                dockMotionCard.Children.Add(loopDetailPanel);
            }
        }
    }
}
