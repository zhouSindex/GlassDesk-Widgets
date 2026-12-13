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
        private void BuildFileBoxPage()
        {
            GlassDeskConfig cfg = _host.Config;
            // Widget Card 4 & 5: FileBox Display & Behavior (null-safe + inline folder-open error!)
            FileBoxSettings f = cfg.FileBox;
            StackPanel boxDispCard = AddCard(L.T("set_card_box_disp"));
            if (f == null)
            {
                boxDispCard.Children.Add(Txt(L.T("set_box_null_hint"), DesignTokens.FontBody, TextSecondary, 2));
            }
            else
            {
                AddToggleRow(boxDispCard, L.T("set_box_vis_title"), L.T("set_box_vis_desc"), f.Visible, delegate(bool v)
                {
                    RunSystemLivePreview(delegate { _host.SetFileBoxVisible(v); });
                });
                bool isRight = !string.Equals(f.SidebarSide, "left", StringComparison.OrdinalIgnoreCase);
                int modeIdx = !f.SidebarMode ? 0 : (isRight ? 1 : 2);
                AddPillGroupRow(boxDispCard, L.T("set_display_mode"),
                    new string[] { L.T("set_box_mode_card"), L.T("set_box_mode_right"), L.T("set_box_mode_left") },
                    modeIdx, delegate(int idx)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (_host.BoxWin != null)
                        {
                            if (idx == 0) _host.BoxWin.SetSidebarMode(false, f.SidebarSide, false);
                            else if (idx == 1) _host.BoxWin.SetSidebarMode(true, "right", true);
                            else _host.BoxWin.SetSidebarMode(true, "left", true);
                        }
                        else
                        {
                            f.SidebarMode = (idx != 0);
                            if (idx == 1) f.SidebarSide = "right";
                            else if (idx == 2) f.SidebarSide = "left";
                        }
                    });
                });
                AddPillGroupRow(boxDispCard, L.T("set_zorder_label"),
                    new string[] { L.T("set_zorder_desk"), L.T("set_zorder_top") },
                    f.PinToDesktop ? 0 : 1, delegate(int idx)
                {
                    RunSystemLivePreview(delegate
                    {
                        f.PinToDesktop = (idx == 0);
                        if (_host.BoxWin != null) _host.BoxWin.ApplyPinMode();
                    });
                });
                AddToggleRow(boxDispCard, L.T("set_box_lock_title"), L.T("set_box_lock_desc"), f.Locked, delegate(bool v)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (_host.BoxWin != null) _host.BoxWin.SetLocked(v);
                        else f.Locked = v;
                    });
                });

                StackPanel boxBehCard = AddCard(L.T("set_card_box_behavior"));
                string[] sortKeys = new string[] { "folders_recent", "name_asc", "size_desc", "type" };
                int sIdx = 0;
                for (int i = 0; i < sortKeys.Length; i++)
                    if (string.Equals(f.SortMode, sortKeys[i], StringComparison.OrdinalIgnoreCase)) { sIdx = i; break; }
                AddPillGroupRow(boxBehCard, L.T("set_box_sort_label"),
                    new string[] { L.T("set_box_sort_fr"), L.T("set_box_sort_name"), L.T("set_box_sort_size"), L.T("set_box_sort_type") },
                    sIdx, delegate(int idx)
                {
                    RunSystemLivePreview(delegate
                    {
                        if (_host.BoxWin != null) _host.BoxWin.SetSortMode(sortKeys[idx]);
                        else f.SortMode = sortKeys[idx];
                    });
                });

                string[] dropKeys = new string[] { "ask", "copy", "move", "shortcut" };
                int dropIdx = 0;
                for (int i = 0; i < dropKeys.Length; i++)
                    if (string.Equals(f.DropActionDefault, dropKeys[i], StringComparison.OrdinalIgnoreCase)) { dropIdx = i; break; }
                AddPillGroupRow(boxBehCard, L.T("set_box_drop_default_label"),
                    new string[] { L.T("set_box_drop_ask"), L.T("drop_mode_copy"), L.T("drop_mode_move"), L.T("drop_mode_shortcut") },
                    dropIdx, delegate(int idx)
                {
                    RunSystemLivePreview(delegate { f.DropActionDefault = dropKeys[idx]; });
                });

                TextBlock openErrText = Txt("", DesignTokens.FontCaption, DangerBrush, 2);
                openErrText.Visibility = Visibility.Collapsed;
                openErrText.Margin = new Thickness(0, 4, 0, 0);
                AddActionRow(boxBehCard,
                    L.T("set_box_open_dir_btn"),
                    L.F("set_box_path_prefix", f.StoragePath ?? ""),
                    L.T("set_box_open_dir_btn"),
                    false, false, IconFolder,
                    delegate
                    {
                        try
                        {
                            openErrText.Visibility = Visibility.Collapsed;
                            AppDataStore.EnsureDirectory(f.StoragePath);
                            Process.Start("explorer.exe", f.StoragePath);
                        }
                        catch (Exception ex)
                        {
                            AppLog.Warn("FileBox.OpenDir", "Failed to open FileBox folder", ex);
                            openErrText.Text = L.F("set_box_open_err", ex.Message);
                            openErrText.Visibility = Visibility.Visible;
                        }
                    });
                boxBehCard.Children.Add(openErrText);
            }
        }
    }
}
