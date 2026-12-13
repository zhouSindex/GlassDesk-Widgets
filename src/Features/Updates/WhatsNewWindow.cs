using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace GlassDesk
{
    public sealed class WhatsNewBullet
    {
        public string Badge { get; set; }
        public string Title { get; set; }
        public string Desc { get; set; }
    }

    /// <summary>
    /// Concise, plain-language "What's New" window designed so everyday users
    /// immediately grasp the key improvements without technical jargon.
    /// Supports both:
    /// 1) Current installed version highlights (auto-shown once after upgrading, or opened from Settings/Tray)
    /// 2) Incoming remote update preview before downloading a newer release
    /// </summary>
    public sealed class WhatsNewWindow : Window
    {
        private static WhatsNewWindow _openCurrentWin;

        private readonly UiPalette _pal;
        private readonly bool _isRemotePreview;
        private bool _userAcceptedUpdate;
        private StackPanel _bulletsHost;
        private Border _tab200;
        private Border _tab170;
        private TextBlock _tab200Txt;
        private TextBlock _tab170Txt;

        public bool UserAcceptedUpdate { get { return _userAcceptedUpdate; } }

        /// <summary>
        /// Pure testable rule deciding whether to auto-pop What's New on startup:
        /// - Never auto-pops on brand-new fresh installs (user already sees the welcome wizard).
        /// - Auto-pops once whenever an existing user upgrades from an older version.
        /// - Never repeats once LastSeenWhatsNewVersion matches or exceeds currentVersion.
        /// </summary>
        public static bool ShouldAutoShowOnStartup(GlassDeskConfig cfg, bool isFreshInstall, string currentVersion)
        {
            if (cfg == null || isFreshInstall) return false;
            string curVerStr = string.IsNullOrEmpty(currentVersion) ? AppInfo.Version : currentVersion;
            string seenStr = (cfg.Update != null) ? (cfg.Update.LastSeenWhatsNewVersion ?? "").Trim() : "";

            // Upgraded from v1.7.0 / v1.8.0 (field did not exist yet) on an existing config -> show once!
            if (string.IsNullOrEmpty(seenStr)) return true;

            Version curV, seenV;
            if (AutoUpdater.TryParseVersion(curVerStr, out curV) && AutoUpdater.TryParseVersion(seenStr, out seenV))
            {
                return curV > seenV;
            }
            return !string.Equals(seenStr, curVerStr, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Extracts clean, jargon-free bullet highlights from a GitHub Release markdown body.
        /// Prefers a dedicated &lt;!-- HIGHLIGHTS_START --&gt; ... &lt;!-- HIGHLIGHTS_END --&gt; section when present,
        /// stripping markdown formatting, code fences, and SHA-256 blocks automatically.
        /// </summary>
        public static List<WhatsNewBullet> ExtractConciseReleaseBullets(string markdownBody, int maxItems)
        {
            List<WhatsNewBullet> list = new List<WhatsNewBullet>();
            if (string.IsNullOrWhiteSpace(markdownBody)) return list;
            int cap = Math.Max(1, maxItems);

            string text = markdownBody.Replace("\r\n", "\n");
            int sIdx = text.IndexOf("<!-- HIGHLIGHTS_START -->", StringComparison.OrdinalIgnoreCase);
            int eIdx = text.IndexOf("<!-- HIGHLIGHTS_END -->", StringComparison.OrdinalIgnoreCase);
            if (sIdx >= 0 && eIdx > sIdx)
            {
                text = text.Substring(sIdx + "<!-- HIGHLIGHTS_START -->".Length, eIdx - (sIdx + "<!-- HIGHLIGHTS_START -->".Length));
            }
            else
            {
                // Strip fenced code blocks (such as SHA256SUMS blocks)
                text = Regex.Replace(text, "```[\\s\\S]*?```", "");
            }

            string[] lines = text.Split('\n');
            string[] defaultBadges = new string[] { "✦", "★", "◆", "●", "▸", "❖" };
            for (int i = 0; i < lines.Length && list.Count < cap; i++)
            {
                string raw = lines[i].Trim();
                if (raw.Length < 4) continue;
                if (!raw.StartsWith("- ") && !raw.StartsWith("* ") && !raw.StartsWith("• ")) continue;
                string item = raw.Substring(2).Trim();
                // Skip checksum / download asset lines
                if (item.IndexOf("SHA256", StringComparison.OrdinalIgnoreCase) >= 0
                    || item.IndexOf(".zip", StringComparison.OrdinalIgnoreCase) >= 0
                    || item.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                // Strip inline markdown decorators cleanly
                item = item.Replace("**", "").Replace("__", "").Replace("`", "");
                item = Regex.Replace(item, @"\[([^\]]+)\]\([^)]+\)", "$1").Trim();
                if (string.IsNullOrEmpty(item)) continue;

                string title = "";
                string desc = item;
                int sep = item.IndexOf('：');
                if (sep < 0) sep = item.IndexOf(':');
                if (sep < 0) sep = item.IndexOf(" - ");
                if (sep > 0 && sep <= 28)
                {
                    title = item.Substring(0, sep).Trim();
                    desc = item.Substring(sep + ((item[sep] == ' ') ? 3 : 1)).Trim();
                }
                else
                {
                    title = item;
                    desc = "";
                }

                list.Add(new WhatsNewBullet
                {
                    Badge = defaultBadges[list.Count % defaultBadges.Length],
                    Title = title,
                    Desc = desc
                });
            }
            return list;
        }

        private static List<WhatsNewBullet> CurrentBullets()
        {
            return new List<WhatsNewBullet>
            {
                new WhatsNewBullet { Badge = "⌕", Title = L.T("studio_search"), Desc = "Ctrl + K   ·   Esc" },
                new WhatsNewBullet { Badge = "▦", Title = L.T("studio_widgets"), Desc = L.T("studio_hint_widgets") },
                new WhatsNewBullet { Badge = "Aa", Title = L.T("studio_font"), Desc = L.T("studio_hint_font") },
                new WhatsNewBullet { Badge = "✓", Title = L.T("set_btn_apply"), Desc = L.T("studio_apply") + "   ·   Ctrl + S" }
            };
        }

        private static List<WhatsNewBullet> GetBuiltInV230Bullets()
        {
            return new List<WhatsNewBullet>
            {
                new WhatsNewBullet { Badge = "✨", Title = L.T("wn_v230_4_t"), Desc = L.T("wn_v230_4_d") },
                new WhatsNewBullet { Badge = "🔐", Title = L.T("wn_v230_1_t"), Desc = L.T("wn_v230_1_d") },
                new WhatsNewBullet { Badge = "⊞", Title = L.T("wn_v230_2_t"), Desc = L.T("wn_v230_2_d") },
                new WhatsNewBullet { Badge = "✓", Title = L.T("wn_v230_3_t"), Desc = L.T("wn_v230_3_d") }
            };
        }

        private static List<WhatsNewBullet> GetBuiltInV220Bullets()
        {
            return new List<WhatsNewBullet>
            {
                new WhatsNewBullet { Badge = "♪", Title = L.T("wn_v220_1_t"), Desc = L.T("wn_v220_1_d") },
                new WhatsNewBullet { Badge = "◷", Title = L.T("wn_v220_2_t"), Desc = L.T("wn_v220_2_d") },
                new WhatsNewBullet { Badge = "⚡", Title = L.T("wn_v220_3_t"), Desc = L.T("wn_v220_3_d") },
                new WhatsNewBullet { Badge = "✦", Title = L.T("wn_v220_4_t"), Desc = L.T("wn_v220_4_d") }
            };
        }

        private static List<WhatsNewBullet> GetBuiltInV210Bullets()
        {
            return new List<WhatsNewBullet>
            {
                new WhatsNewBullet { Badge = "✦", Title = L.T("wn_v210_1_t"), Desc = L.T("wn_v210_1_d") },
                new WhatsNewBullet { Badge = "❖", Title = L.T("wn_v210_2_t"), Desc = L.T("wn_v210_2_d") },
                new WhatsNewBullet { Badge = "★", Title = L.T("wn_v210_3_t"), Desc = L.T("wn_v210_3_d") },
                new WhatsNewBullet { Badge = "◈", Title = L.T("wn_v210_4_t"), Desc = L.T("wn_v210_4_d") }
            };
        }

        private static List<WhatsNewBullet> GetBuiltInV200Bullets()
        {
            return new List<WhatsNewBullet>
            {
                new WhatsNewBullet { Badge = "⤢", Title = L.T("wn_v200_1_t"), Desc = L.T("wn_v200_1_d") },
                new WhatsNewBullet { Badge = "▬", Title = L.T("wn_v200_2_t"), Desc = L.T("wn_v200_2_d") },
                new WhatsNewBullet { Badge = "◉", Title = L.T("wn_v200_3_t"), Desc = L.T("wn_v200_3_d") },
                new WhatsNewBullet { Badge = "✦", Title = L.T("wn_v200_4_t"), Desc = L.T("wn_v200_4_d") },
                new WhatsNewBullet { Badge = "♥", Title = L.T("wn_v200_5_t"), Desc = L.T("wn_v200_5_d") }
            };
        }

        private WhatsNewWindow(string versionLabel, string subtitle, List<WhatsNewBullet> bullets, bool isRemotePreview)
        {
            _pal = DesignTokens.GetCurrentUiPalette();
            _isRemotePreview = isRemotePreview;

            Title = L.T("wn_window_title");
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            Topmost = false;
            Width = 576;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 760;

            Color surf = _pal.SurfaceColor;
            Border frame = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(_pal.IsHighContrast ? (byte)255 : (byte)246, surf.R, surf.G, surf.B)),
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(14),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    Opacity = _pal.IsDark ? 0.50 : 0.22,
                    BlurRadius = 22,
                    ShadowDepth = 6
                }
            };

            Grid rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Body
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // ===== Header =====
            Border headerArea = new Border
            {
                Padding = new Thickness(22, 18, 18, 14),
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Background = Brushes.Transparent
            };
            headerArea.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (ev.LeftButton == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "WhatsNewWindow"); }
                }
            };

            DockPanel hdrDock = new DockPanel();
            Border closeBtn = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = "✕",
                    FontSize = 12,
                    Foreground = _pal.TextSub,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            closeBtn.MouseEnter += delegate { closeBtn.Background = _pal.BgHover; };
            closeBtn.MouseLeave += delegate { closeBtn.Background = Brushes.Transparent; };
            closeBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                Close();
            };
            DockPanel.SetDock(closeBtn, Dock.Right);
            hdrDock.Children.Add(closeBtn);

            StackPanel hdrLeft = new StackPanel { Orientation = Orientation.Vertical };
            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = isRemotePreview ? L.T("wn_remote_heading") : L.T("wn_heading"),
                FontFamily = L.GetUiFontFamily(),
                FontSize = 18.0,
                FontWeight = FontWeights.Bold,
                Foreground = _pal.Text,
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = _pal.AccentSoft,
                BorderBrush = _pal.Accent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = versionLabel,
                    FontFamily = L.GetUiFontFamily(),
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _pal.Accent
                }
            });
            hdrLeft.Children.Add(titleRow);

            hdrLeft.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontFamily = L.GetUiFontFamily(),
                FontSize = 12.2,
                Foreground = _pal.TextSub,
                Margin = new Thickness(0, 5, 16, 0),
                TextWrapping = TextWrapping.Wrap
            });

            // Optional clean version switcher pills when viewing built-in release notes
            if (!isRemotePreview)
            {
                StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
                _tab200 = BuildVersionTab(L.F("wn_tab_current", AppInfo.ShortVersion), true, out _tab200Txt, delegate { SelectVersionTab(0); });
                _tab200.Margin = new Thickness(0, 0, 8, 0);
                _tab170 = BuildVersionTab(L.T("wn_tab_prev_230"), false, out _tab170Txt, delegate { SelectVersionTab(1); });
                tabs.Children.Add(_tab200);
                tabs.Children.Add(_tab170);
                hdrLeft.Children.Add(tabs);
            }

            hdrDock.Children.Add(hdrLeft);
            headerArea.Child = hdrDock;
            Grid.SetRow(headerArea, 0);
            rootGrid.Children.Add(headerArea);

            // ===== Body =====
            _bulletsHost = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(20, 14, 20, 10)
            };
            PopulateBullets(bullets);

            ScrollViewer scroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 520,
                Content = _bulletsHost
            };
            Grid.SetRow(scroller, 1);
            rootGrid.Children.Add(scroller);

            // ===== Footer =====
            Border footer = new Border
            {
                Padding = new Thickness(20, 12, 20, 16),
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Background = _pal.Footer,
                CornerRadius = new CornerRadius(0, 0, 15, 15)
            };
            DockPanel footDock = new DockPanel();
            TextBlock tipTxt = new TextBlock
            {
                Text = L.T("wn_footer_tip"),
                FontFamily = L.GetUiFontFamily(),
                FontSize = 11.2,
                Foreground = _pal.TextSub,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 260
            };
            DockPanel.SetDock(tipTxt, Dock.Left);
            footDock.Children.Add(tipTxt);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (isRemotePreview)
            {
                Border laterBtn = BuildFooterButton(L.T("wn_btn_later"), false, delegate
                {
                    _userAcceptedUpdate = false;
                    Close();
                });
                laterBtn.Margin = new Thickness(0, 0, 8, 0);
                btnRow.Children.Add(laterBtn);

                Border updNowBtn = BuildFooterButton(L.T("wn_btn_update_now"), true, delegate
                {
                    _userAcceptedUpdate = true;
                    Close();
                });
                btnRow.Children.Add(updNowBtn);
            }
            else
            {
                Border okBtn = BuildFooterButton(L.T("wn_btn_got_it"), true, delegate
                {
                    Close();
                });
                btnRow.Children.Add(okBtn);
            }
            DockPanel.SetDock(btnRow, Dock.Right);
            footDock.Children.Add(btnRow);

            footer.Child = footDock;
            Grid.SetRow(footer, 2);
            rootGrid.Children.Add(footer);

            frame.Child = rootGrid;
            Content = frame;

            PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Escape)
                {
                    ev.Handled = true;
                    Close();
                }
            };
        }

        private Border BuildVersionTab(string label, bool active, out TextBlock txtOut, Action onClick)
        {
            TextBlock tb = new TextBlock
            {
                Text = label,
                FontFamily = L.GetUiFontFamily(),
                FontSize = 11.5,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = active ? _pal.OnAccent : _pal.TextSub
            };
            txtOut = tb;
            Border b = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(11, 4, 11, 4),
                Background = active ? _pal.Accent : _pal.SurfaceAlt,
                BorderBrush = active ? _pal.Accent : _pal.Border,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = tb
            };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private void SelectVersionTab(int idx)
        {
            bool cur = (idx == 0);
            if (_tab200 != null && _tab200Txt != null)
            {
                _tab200.Background = cur ? _pal.Accent : _pal.SurfaceAlt;
                _tab200.BorderBrush = cur ? _pal.Accent : _pal.Border;
                _tab200Txt.Foreground = cur ? _pal.OnAccent : _pal.TextSub;
                _tab200Txt.FontWeight = cur ? FontWeights.SemiBold : FontWeights.Normal;
            }
            if (_tab170 != null && _tab170Txt != null)
            {
                _tab170.Background = !cur ? _pal.Accent : _pal.SurfaceAlt;
                _tab170.BorderBrush = !cur ? _pal.Accent : _pal.Border;
                _tab170Txt.Foreground = !cur ? _pal.OnAccent : _pal.TextSub;
                _tab170Txt.FontWeight = !cur ? FontWeights.SemiBold : FontWeights.Normal;
            }
            PopulateBullets(cur ? CurrentBullets() : GetBuiltInV230Bullets());
        }

        private void PopulateBullets(List<WhatsNewBullet> bullets)
        {
            if (_bulletsHost == null) return;
            _bulletsHost.Children.Clear();
            if (bullets == null || bullets.Count == 0)
            {
                _bulletsHost.Children.Add(new TextBlock
                {
                    Text = L.T("wn_empty_fallback"),
                    FontFamily = L.GetUiFontFamily(),
                    FontSize = 12.8,
                    Foreground = _pal.TextSub,
                    Margin = new Thickness(4, 12, 4, 12)
                });
                return;
            }

            for (int i = 0; i < bullets.Count; i++)
            {
                WhatsNewBullet item = bullets[i];
                Border card = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Background = _pal.SurfaceAlt,
                    BorderBrush = _pal.Border,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, (i < bullets.Count - 1) ? 8 : 2)
                };

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                Border badge = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(9),
                    Background = _pal.AccentSoft,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 1, 11, 0),
                    Child = new TextBlock
                    {
                        Text = string.IsNullOrEmpty(item.Badge) ? "✦" : item.Badge,
                        FontSize = 14,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = _pal.Accent,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Grid.SetColumn(badge, 0);
                g.Children.Add(badge);

                StackPanel textCol = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
                textCol.Children.Add(new TextBlock
                {
                    Text = item.Title ?? "",
                    FontFamily = L.GetUiFontFamily(),
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _pal.Text,
                    TextWrapping = TextWrapping.Wrap
                });
                if (!string.IsNullOrEmpty(item.Desc))
                {
                    textCol.Children.Add(new TextBlock
                    {
                        Text = item.Desc,
                        FontFamily = L.GetUiFontFamily(),
                        FontSize = 12.0,
                        Foreground = _pal.TextSub,
                        Margin = new Thickness(0, 3, 0, 0),
                        LineHeight = 18.5,
                        TextWrapping = TextWrapping.Wrap
                    });
                }
                Grid.SetColumn(textCol, 1);
                g.Children.Add(textCol);

                card.Child = g;
                _bulletsHost.Children.Add(card);
            }
        }

        private Border BuildFooterButton(string label, bool primary, Action onClick)
        {
            Border btn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(16, 7, 16, 7),
                Background = primary ? _pal.Accent : _pal.SurfaceAlt,
                BorderBrush = primary ? _pal.Accent : _pal.Border,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    FontFamily = L.GetUiFontFamily(),
                    FontSize = 12.5,
                    FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium,
                    Foreground = primary ? _pal.OnAccent : _pal.Text
                }
            };
            btn.MouseEnter += delegate
            {
                btn.Background = primary ? _pal.AccentHover : _pal.BgHover;
                btn.BorderBrush = primary ? _pal.AccentHover : _pal.BorderHover;
            };
            btn.MouseLeave += delegate
            {
                btn.Background = primary ? _pal.Accent : _pal.SurfaceAlt;
                btn.BorderBrush = primary ? _pal.Accent : _pal.Border;
            };
            btn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (onClick != null) onClick();
            };
            return btn;
        }

        /// <summary>
        /// Opens (or activates if already open) the non-modal "What's New" window for the current installed version.
        /// </summary>
        public static void ShowCurrentVersion(GlassDeskConfig cfg)
        {
            if (cfg != null && cfg.Update != null && !string.Equals(cfg.Update.LastSeenWhatsNewVersion, AppInfo.Version, StringComparison.OrdinalIgnoreCase))
            {
                cfg.Update.LastSeenWhatsNewVersion = AppInfo.Version;
                AppDataStore.Save(cfg);
            }

            if (_openCurrentWin != null)
            {
                try
                {
                    if (_openCurrentWin.WindowState == WindowState.Minimized) _openCurrentWin.WindowState = WindowState.Normal;
                    _openCurrentWin.Activate();
                    return;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "WhatsNewWindow"); }
            }

            WhatsNewWindow win = new WhatsNewWindow(
                AppInfo.ShortVersion,
                L.T("wn_subtitle_current"),
                CurrentBullets(),
                false);
            _openCurrentWin = win;
            win.Closed += delegate
            {
                if (_openCurrentWin == win) _openCurrentWin = null;
            };
            win.Show();
            try { win.Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "WhatsNewWindow"); }
        }

        /// <summary>
        /// Shows a modal preview of a newly discovered remote version's concise release highlights
        /// before starting download, returning true if the user clicks "立即更新".
        /// </summary>
        public static bool ShowRemoteUpdatePreview(string newVersionStr, string markdownBody)
        {
            List<WhatsNewBullet> parsed = ExtractConciseReleaseBullets(markdownBody, 6);
            string tag = (newVersionStr ?? "").StartsWith("v", StringComparison.OrdinalIgnoreCase)
                ? newVersionStr
                : ("v" + newVersionStr);
            WhatsNewWindow win = new WhatsNewWindow(
                tag,
                L.F("wn_subtitle_remote", AppInfo.ShortVersion, tag),
                parsed,
                true);
            win.ShowDialog();
            return win.UserAcceptedUpdate;
        }

        public static void CloseIfOpen()
        {
            if (_openCurrentWin != null)
            {
                try { _openCurrentWin.Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "WhatsNewWindow"); }
                _openCurrentWin = null;
            }
        }
    }
}
