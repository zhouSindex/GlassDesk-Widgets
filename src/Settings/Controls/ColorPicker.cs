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
        private void OpenDraftColorPicker(bool isBorderColor)
        {
            ThemeSettings active = GetEditingThemeDraft().Clone();
            byte initR, initG, initB;
            if (isBorderColor)
            {
                if (!ThemeEngine.TryParseHexRgb(active.BorderCustomHex, out initR, out initG, out initB))
                {
                    initR = 255; initG = 255; initB = 255;
                }
            }
            else
            {
                ThemeEngine.ResolveRgb(active.ColorPreset, active.CustomHex, out initR, out initG, out initB);
            }

            ThemeSettings backup = GetEditingThemeDraft().Clone();
            ThemeSettings backupGlobal = _draft.GlobalTheme.Clone();
            ThemeSettings backupBox = _draft.FileBoxTheme.Clone();
            bool backupSyncAll = _draft.GlobalTheme.SyncAll;
            DockSettings dc = GetEditingDockConfig();
            bool backupDockCustom = (dc != null) && _draft.GetOrCreateDockDraft(dc).UseCustomStyle;

            LiveColorPickerWindow picker = new LiveColorPickerWindow(
                initR, initG, initB,
                delegate(byte pr, byte pg, byte pb)
                {
                    // Pure draft preview callback — NEVER touches live windows or system taskbar!
                    string hex = string.Format("#{0:X2}{1:X2}{2:X2}", pr, pg, pb);
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        if (isBorderColor)
                        {
                            if (!ThemeEngine.IsLaceBorder(t)) t.BorderMode = "custom";
                            t.BorderCustomHex = hex;
                        }
                        else
                        {
                            t.FollowSystemTheme = false;
                            t.ColorPreset = "custom";
                            t.CustomHex = hex;
                        }
                    }, true, false);
                },
                isBorderColor ? L.T("picker_border_title") : L.T("picker_color_title"),
                L.T("set_picker_draft_sub"));
            try { if (IsLoaded && IsVisible) picker.Owner = this; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            picker.ShowDialog();

            if (picker.Confirmed)
            {
                string hex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);
                MutateEditingThemeDraft(delegate(ThemeSettings t)
                {
                    if (isBorderColor)
                    {
                        if (!ThemeEngine.IsLaceBorder(t)) t.BorderMode = "custom";
                        t.BorderCustomHex = hex;
                    }
                    else
                    {
                        t.FollowSystemTheme = false;
                        t.ColorPreset = "custom";
                        t.CustomHex = hex;
                    }
                }, false, true);
            }
            else
            {
                // Restore draft state to right before opening picker
                if (dc != null)
                {
                    DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                    dv.UseCustomStyle = backupDockCustom;
                    dv.LocalTheme = backup;
                    _draft.GlobalTheme = backupGlobal;
                    _draft.FileBoxTheme = backupBox;
                }
                else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
                {
                    _draft.GlobalTheme.SyncAll = backupSyncAll;
                    _draft.FileBoxTheme = backup;
                }
                else
                {
                    _draft.GlobalTheme = backupGlobal;
                    _draft.FileBoxTheme = backupBox;
                    if (IsSingleDockMode())
                    {
                        DockSettings onlyDock = _host.Config.Docks[0];
                        if (onlyDock != null)
                        {
                            DockVisualDraft dv0 = _draft.GetOrCreateDockDraft(onlyDock);
                            dv0.LocalTheme = backupGlobal.Clone();
                        }
                    }
                }
                RebuildTargetPills();
                UpdateLivePreviewStrip(false);
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            }
        }
    }
}
