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
        private void BuildRecoveryPage()
        {
            // Card 6: Recovery & Wizards (Row-style with clear descriptions)
            StackPanel recCard = AddCard(L.T("set_card_recovery"));
            AddActionRow(recCard, L.T("tray_setup_wizard"), L.T("set_row_setup_wiz_desc"), L.T("tray_setup_wizard"), false, false, IconShield, delegate { _host.OpenSetupWizardDialog(false); });
            AddActionRow(recCard, L.T("set_dock_wizard_btn"), L.T("set_row_import_wiz_desc"), L.T("set_dock_wizard_btn"), false, false, IconDownload, delegate { _host.RunDesktopShortcutImportWizard(false); });
            AddActionRow(recCard, L.T("set_dock_restore_btn"), L.T("set_row_restore_all_desc"), L.T("set_dock_restore_btn"), false, false, IconReset, delegate { _host.RestoreAllHiddenDesktopShortcuts(); });
            AddActionRow(recCard, L.T("tray_recovery_mgr"), L.T("set_row_rec_mgr_desc"), L.T("tray_recovery_mgr"), false, false, IconShield, delegate { _host.OpenRecoveryManagerDialog(); });
            AddActionRow(recCard, L.T("layout_capture_btn"), L.T("set_row_pin_layout_desc"), L.T("layout_capture_btn"), false, false, IconPin, delegate { _host.CaptureAndPinDesktopLayoutInteractive(); });

            // Card 7: Danger Zone (Danger stroke, non-default focus, Warning + No default confirm)
            StackPanel dangerCard = AddCard(L.T("set_card_danger"), L.T("set_card_danger_sub"), true);
            AddActionRow(dangerCard, L.T("settings_reset_defaults"), L.T("set_row_reset_desc"), L.T("settings_reset_defaults"), false, true, IconReset, delegate
            {
                if (MessageBox.Show(L.T("set_gen_reset_confirm_msg"), L.T("set_gen_reset_confirm_title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    FestivalEngine.PreviewSettings = null;
                    ClearDesktopVisualPreviewOnly();
                    _host.ResetPreferencesToDefaults();
                    _draft.ResetFromConfig(_host.Config);
                    _sysSnap.CaptureFrom(_host.Config, _draftStartupEnabled);
                    RefreshFromExternalChange();
                }
            });
            AddActionRow(dangerCard, L.T("tray_uninstall"), L.T("set_row_uninst_desc"), L.T("tray_uninstall"), false, true, IconTrash, delegate { _host.OpenUninstallDialog(); });
        }
    }
}
