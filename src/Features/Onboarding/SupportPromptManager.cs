using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    #region GitHub Star Support Prompt Manager & Dialog (PRD §07)

    public static class SupportPromptManager
    {
        public const string RepoUrl = "https://github.com/zhouSindex/GlassDesk-Widgets";
        public const int MilestoneInterval = 500;

        public const string StateNone = "";
        public const string StateLater = "later";
        public const string StateSupported = "supported";
        public const string StateDismissed = "dismissed";

        public static bool IsPermanentOptOut(GlassDeskConfig cfg)
        {
            if (cfg == null || string.IsNullOrEmpty(cfg.SupportPromptState)) return false;
            return string.Equals(cfg.SupportPromptState, StateSupported, StringComparison.OrdinalIgnoreCase)
                || string.Equals(cfg.SupportPromptState, StateDismissed, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Evaluates whether the polite GitHub Star invite should be displayed on this main session launch.
        /// Rules:
        /// - Existing "supported" or "dismissed" users NEVER receive prompts again (including upgrades).
        /// - Repair installs and update restarts NEVER trigger prompts or increment session counts.
        /// - Successful first installation prompts ONCE (skipped on silent autostart).
        /// - Every 500 main interactive sessions triggers once; if silent autostart or fullscreen app is active,
        ///   defers via PendingSupportPrompt until the next normal interactive launch.
        /// </summary>
        public static bool EvaluateLaunchPrompt(
            GlassDeskConfig cfg,
            bool isFirstInstallDone,
            bool isRepair,
            bool isUpdateRestart,
            bool isSilentAutostart,
            bool isFullscreenOccupied,
            out string triggerReason)
        {
            triggerReason = "";
            if (cfg == null) return false;

            if (IsPermanentOptOut(cfg))
            {
                cfg.PendingSupportPrompt = false;
                return false;
            }

            if (isRepair || isUpdateRestart)
            {
                return false;
            }

            if (isFirstInstallDone)
            {
                if (cfg.SessionLaunchCount < 1) cfg.SessionLaunchCount = 1;
                if (!isSilentAutostart && !cfg.FirstInstallPromptShown)
                {
                    cfg.FirstInstallPromptShown = true;
                    triggerReason = "first_install";
                    return true;
                }
                return false;
            }

            cfg.SessionLaunchCount = Math.Max(0, cfg.SessionLaunchCount) + 1;

            bool hitMilestone = (cfg.SessionLaunchCount >= MilestoneInterval)
                && (cfg.SessionLaunchCount % MilestoneInterval == 0)
                && (cfg.SessionLaunchCount > cfg.LastPromptedMilestone);

            if (hitMilestone)
            {
                cfg.LastPromptedMilestone = cfg.SessionLaunchCount;
                if (isSilentAutostart || isFullscreenOccupied)
                {
                    cfg.PendingSupportPrompt = true;
                    return false;
                }
                cfg.PendingSupportPrompt = false;
                triggerReason = "milestone";
                return true;
            }

            if (cfg.PendingSupportPrompt)
            {
                if (!isSilentAutostart && !isFullscreenOccupied)
                {
                    cfg.PendingSupportPrompt = false;
                    triggerReason = "milestone_deferred";
                    return true;
                }
            }

            return false;
        }

        public static void ApplyUserChoice(GlassDeskConfig cfg, string state)
        {
            if (cfg == null) return;
            cfg.SupportPromptState = state ?? StateLater;
            cfg.PendingSupportPrompt = false;
        }

        public static bool CopyRepoLinkToClipboard()
        {
            try
            {
                Clipboard.SetText(RepoUrl);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void OpenRepoOrCopyLink(out bool openedBrowser, out bool copiedToClipboard)
        {
            openedBrowser = false;
            copiedToClipboard = false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(RepoUrl);
                psi.UseShellExecute = true;
                Process.Start(psi);
                openedBrowser = true;
                return;
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }

            copiedToClipboard = CopyRepoLinkToClipboard();
        }
    }

    public class SupportInviteDialog : Window
    {
        private static readonly MediaFontFamily UiFont = new MediaFontFamily("Microsoft YaHei UI");
        private static readonly MediaBrush BgWin = FreezeBrush(255, 248, 247, 253);
        private static readonly MediaBrush BgCard = FreezeBrush(255, 255, 255, 255);
        private static readonly MediaBrush BorderSoft = FreezeBrush(255, 224, 218, 240);
        private static readonly MediaBrush Accent = FreezeBrush(255, 118, 80, 216);
        private static readonly MediaBrush AccentSoft = FreezeBrush(255, 240, 234, 255);
        private static readonly MediaBrush TextMain = FreezeBrush(255, 34, 24, 62);
        private static readonly MediaBrush TextSub = FreezeBrush(255, 102, 92, 130);
        private static readonly MediaBrush WarmGold = FreezeBrush(255, 238, 166, 36);

        public string SelectedState { get; private set; }
        private TextBlock _fallbackHint;

        public SupportInviteDialog(string triggerReason, int sessionCount)
        {
            SelectedState = SupportPromptManager.StateLater;
            Title = L.T("star_dlg_title");
            Width = 468;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = BgWin;

            BuildUI(triggerReason, sessionCount);
        }

        private static MediaBrush FreezeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private void BuildUI(string triggerReason, int sessionCount)
        {
            StackPanel root = new StackPanel { Margin = new Thickness(22, 20, 22, 20) };

            // Top badge & headline
            StackPanel headRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
            Border starCircle = new Border
            {
                Width = 42,
                Height = 42,
                CornerRadius = new CornerRadius(21),
                Background = AccentSoft,
                BorderBrush = BorderSoft,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 12, 0)
            };
            starCircle.Child = new TextBlock
            {
                Text = "\u2605",
                FontSize = 21,
                Foreground = WarmGold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            headRow.Children.Add(starCircle);

            StackPanel titleSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            bool isMilestone = string.Equals(triggerReason, "milestone", StringComparison.OrdinalIgnoreCase)
                || string.Equals(triggerReason, "milestone_deferred", StringComparison.OrdinalIgnoreCase);
            titleSp.Children.Add(new TextBlock
            {
                Text = isMilestone ? L.F("star_dlg_h1_milestone", Math.Max(SupportPromptManager.MilestoneInterval, sessionCount)) : L.T("star_dlg_h1_install"),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextMain,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 365
            });
            titleSp.Children.Add(new TextBlock
            {
                Text = L.T("star_dlg_sub"),
                FontSize = 11.8,
                FontFamily = UiFont,
                Foreground = TextSub,
                Margin = new Thickness(0, 3, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 365
            });
            headRow.Children.Add(titleSp);
            root.Children.Add(headRow);

            // Repo URL + zero-telemetry assurance card
            Border infoCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSoft,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(13, 10, 13, 10),
                Margin = new Thickness(0, 0, 0, 14)
            };
            StackPanel infoSp = new StackPanel();
            infoSp.Children.Add(new TextBlock
            {
                Text = SupportPromptManager.RepoUrl,
                FontSize = 11.6,
                FontFamily = new MediaFontFamily("Consolas"),
                Foreground = Accent,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            infoSp.Children.Add(new TextBlock
            {
                Text = L.T("star_dlg_privacy"),
                FontSize = 11.0,
                FontFamily = UiFont,
                Foreground = TextSub,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            });
            _fallbackHint = new TextBlock
            {
                Text = "",
                FontSize = 11.0,
                FontFamily = UiFont,
                Foreground = FreezeBrush(255, 168, 92, 16),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
                Visibility = Visibility.Collapsed
            };
            infoSp.Children.Add(_fallbackHint);
            infoCard.Child = infoSp;
            root.Children.Add(infoCard);

            // Three clear PRD §07 choices
            Grid btnGrid = new Grid();
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button dismissBtn = CreateFlatBtn(L.T("star_btn_never"), false);
            dismissBtn.Click += delegate
            {
                SelectedState = SupportPromptManager.StateDismissed;
                DialogResult = true;
                Close();
            };
            Grid.SetColumn(dismissBtn, 0);
            btnGrid.Children.Add(dismissBtn);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button laterBtn = CreateFlatBtn(L.T("star_btn_later"), false);
            laterBtn.Margin = new Thickness(0, 0, 8, 0);
            laterBtn.Click += delegate
            {
                SelectedState = SupportPromptManager.StateLater;
                DialogResult = false;
                Close();
            };
            rightBtns.Children.Add(laterBtn);

            Button goBtn = CreateFlatBtn(L.T("star_btn_github"), true);
            goBtn.IsDefault = true;
            goBtn.Click += delegate
            {
                SelectedState = SupportPromptManager.StateSupported;
                bool opened;
                bool copied;
                SupportPromptManager.OpenRepoOrCopyLink(out opened, out copied);
                if (!opened)
                {
                    _fallbackHint.Text = copied ? L.T("star_dlg_copied_fallback") : L.F("star_dlg_manual_fallback", SupportPromptManager.RepoUrl);
                    _fallbackHint.Visibility = Visibility.Visible;
                    return;
                }
                DialogResult = true;
                Close();
            };
            rightBtns.Children.Add(goBtn);

            Grid.SetColumn(rightBtns, 2);
            btnGrid.Children.Add(rightBtns);
            root.Children.Add(btnGrid);

            Content = root;
        }

        private static Button CreateFlatBtn(string text, bool primary)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = 12.2,
                FontFamily = UiFont,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = new Thickness(14, 7, 14, 7),
                Background = primary ? Accent : BgCard,
                Foreground = primary ? MediaBrushes.White : TextMain,
                BorderBrush = primary ? Accent : BorderSoft,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            return btn;
        }
    }

    #endregion
}
