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
        private void OnUpdaterStatusChanged()
        {
            RefreshUpdaterControls();
        }

        private void RefreshUpdaterControls()
        {
            if (_updMetaText == null && _updStatusText == null && _updCheckBtn == null) return;
            UpdateSettings u = (_host != null && _host.Config != null) ? _host.Config.Update : null;
            string lastStr = AutoUpdater.FormatLastCheckLocal(u != null ? u.LastCheckUtc : "");
            if (_updMetaText != null)
            {
                _updMetaText.Text = L.F("upd_meta_line", AppInfo.Version, lastStr);
            }
            bool busy = (_host != null && _host.Updater != null && _host.Updater.IsChecking);
            if (_updStatusText != null)
            {
                string st = (_host != null && _host.Updater != null) ? _host.Updater.StatusText : "";
                _updStatusText.Text = st;
                _updStatusText.Visibility = string.IsNullOrEmpty(st) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_updCheckBtn != null)
            {
                _updCheckBtn.IsEnabled = !busy;
                _updCheckBtn.Opacity = busy ? 0.65 : 1.0;
                SetActionButtonLabel(_updCheckBtn, busy ? L.T("upd_btn_checking") : L.T("upd_btn_check"));
            }
        }

        private void BuildUpdatesPage()
        {
            GlassDeskConfig cfg = _host.Config;
            if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
            // Card 5: Updates (Fixed status placeholder preventing layout jump)
            UpdateSettings upd = cfg.Update;
            StackPanel updCard = AddCard(L.T("set_card_update"));
            AddToggleRow(updCard, L.T("upd_auto_title"), L.T("upd_auto_desc"), upd.AutoUpdateEnabled, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdateAutoUpdateSettings(v, upd.CheckIntervalHours, upd.UseMirrorFallback); });
            });
            int[] intVals = new int[] { 24, 48, 168 };
            int curIntIdx = (upd.CheckIntervalHours >= 120) ? 2 : ((upd.CheckIntervalHours >= 36) ? 1 : 0);
            AddPillGroupRow(updCard, L.T("upd_interval_label"),
                new string[] { L.T("upd_int_24"), L.T("upd_int_48"), L.T("upd_int_168") },
                curIntIdx, delegate(int idx)
            {
                RunSystemLivePreview(delegate { _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, intVals[idx], upd.UseMirrorFallback); });
            });
            AddToggleRow(updCard, L.T("upd_mirror_title"), L.T("upd_mirror_desc"), upd.UseMirrorFallback, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, upd.CheckIntervalHours, v); });
            });
            _updMetaText = Txt("", DesignTokens.FontCaption, TextSecondary, 2);
            _updMetaText.Margin = new Thickness(0, 4, 0, 2);
            updCard.Children.Add(_updMetaText);
            _updStatusText = Txt("", DesignTokens.FontCaption, AccentBrush, 2);
            _updStatusText.FontWeight = FontWeights.Medium;
            _updStatusText.MinHeight = 18;
            _updStatusText.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);
            updCard.Children.Add(_updStatusText);
            StackPanel updBtnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            _updCheckBtn = CreateActionButton(L.T("upd_btn_check"), false, IconRefresh);
            _updCheckBtn.Click += delegate
            {
                if (_host.Updater != null) _host.Updater.CheckNowAsync(true);
                RefreshUpdaterControls();
            };
            updBtnRow.Children.Add(_updCheckBtn);

            Button whatsNewBtn = CreateActionButton(L.T("upd_btn_whats_new"), false, IconSparkle);
            whatsNewBtn.Margin = new Thickness(8, 0, 0, 0);
            whatsNewBtn.Click += delegate { _host.OpenWhatsNewDialog(); };
            updBtnRow.Children.Add(whatsNewBtn);

            updCard.Children.Add(updBtnRow);
            RefreshUpdaterControls();

            // Card 8: About & Support (Star saves ONLY support state — never commits pending drafts!)
            StackPanel aboutCard = AddCard(L.T("set_card_about"));
            TextBlock modeTb = Txt(
                cfg.InstalledMode
                    ? L.F("set_install_mode_installed_fmt", string.IsNullOrEmpty(cfg.InstallDir) ? SetupInstallerEngine.GetDefaultInstallDir() : cfg.InstallDir)
                    : L.T("set_install_mode_portable_fmt"),
                DesignTokens.FontCaption, TextSecondary, 2);
            modeTb.Margin = new Thickness(0, 0, 0, DesignTokens.Space3);
            aboutCard.Children.Add(modeTb);

            WrapPanel supportRow = new WrapPanel { Margin = new Thickness(0, 0, 0, DesignTokens.Space2) };
            Button starBtn = CreateActionButton(L.T("star_btn_github"), true, IconSparkle);
            starBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space1);
            TextBlock copyStatus = Txt("", DesignTokens.FontCaption, LiveChipText, 1);
            copyStatus.VerticalAlignment = VerticalAlignment.Center;
            copyStatus.Margin = new Thickness(DesignTokens.Space1, 0, 0, DesignTokens.Space1);
            copyStatus.Visibility = Visibility.Collapsed;
            starBtn.Click += delegate
            {
                bool opened;
                bool copied;
                SupportPromptManager.OpenRepoOrCopyLink(out opened, out copied);
                SupportPromptManager.ApplyUserChoice(_host.Config, SupportPromptManager.StateSupported);
                // Persist ONLY support prompt state without flushing unrelated pending Settings drafts!
                AppDataStore.SaveSupportStateOnly(SupportPromptManager.StateSupported);
                if (!opened)
                {
                    copyStatus.Text = copied ? L.T("star_dlg_copied_fallback") : SupportPromptManager.RepoUrl;
                    copyStatus.Visibility = Visibility.Visible;
                }
            };
            supportRow.Children.Add(starBtn);

            Button copyUrlBtn = CreateActionButton(L.T("star_btn_copy_link"), false, IconList);
            copyUrlBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space1);
            copyUrlBtn.Click += delegate
            {
                bool ok = SupportPromptManager.CopyRepoLinkToClipboard();
                copyStatus.Text = ok ? L.T("star_copied_short") : SupportPromptManager.RepoUrl;
                copyStatus.Visibility = Visibility.Visible;
            };
            supportRow.Children.Add(copyUrlBtn);
            supportRow.Children.Add(copyStatus);
            aboutCard.Children.Add(supportRow);

            // Accessible Hyperlink for Icons8 attribution
            TextBlock creditTb = new TextBlock
            {
                FontSize = DesignTokens.FontCaption,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, DesignTokens.Space2, 0, 0)
            };
            Hyperlink iconsLink = new Hyperlink(new Run(L.F("set_gen_credit", AppInfo.ShortVersion)))
            {
                Foreground = TextSecondary,
                ToolTip = L.T("set_gen_credit_tip")
            };
            iconsLink.Click += delegate { try { Process.Start("https://icons8.com"); } catch (Exception ex) { AppLog.Swallow(ex, "UI.CreditLink"); } };
            creditTb.Inlines.Add(iconsLink);
            aboutCard.Children.Add(creditTb);
        }
    }
}
