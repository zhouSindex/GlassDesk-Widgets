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
        private void BuildLanguagePage()
        {
            StackPanel langCard = AddCard(L.T("set_card_lang_ui"));
            UniformGrid langGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 2) };
            KeyboardNavigation.SetTabNavigation(langGrid, KeyboardNavigationMode.Once);

            RadioButton[] radios = new RadioButton[L.Languages.Length];
            for (int i = 0; i < L.Languages.Length; i++)
            {
                int idx = i;
                LanguageDef ld = L.Languages[i];
                bool isSel = string.Equals(L.CurrentLanguage, ld.Code, StringComparison.OrdinalIgnoreCase);
                string badgeText = ld.IsComplete
                    ? L.T("set_lang_complete_badge")
                    : L.F("set_lang_community_badge", L.GetTranslationCoveragePercent(ld.Code));

                Border rowBd = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                    Margin = new Thickness(DesignTokens.Space1),
                    MinHeight = DesignTokens.RowSm,
                    Background = isSel ? AccentSoftBg : BgWindow,
                    BorderBrush = isSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(isSel ? 2 : 1),
                    SnapsToDevicePixels = true
                };
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock nat = Txt(ld.NativeName, DesignTokens.FontLabel, isSel ? AccentBrush : TextPrimary, 1);
                nat.FontFamily = L.GetFontFamilyFor(ld.Code);
                nat.FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Medium;
                left.Children.Add(nat);
                left.Children.Add(Txt(ld.EnglishName + " · " + badgeText, DesignTokens.FontCaption, TextSecondary, 1));
                Grid.SetColumn(left, 0);
                g.Children.Add(left);

                if (isSel)
                {
                    System.Windows.Shapes.Path chk = CreateLinearIcon(IconCheck, AccentBrush, 16.0);
                    chk.Margin = new Thickness(DesignTokens.Space2, 0, 0, 0);
                    Grid.SetColumn(chk, 1);
                    g.Children.Add(chk);
                }
                rowBd.Child = g;

                RadioButton rb = new RadioButton
                {
                    GroupName = "SettingsLanguageRadio",
                    Content = rowBd,
                    Template = BareTemplate(typeof(RadioButton)),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    IsChecked = isSel
                };
                AutomationProperties.SetName(rb, ld.NativeName + " (" + ld.EnglishName + ") " + badgeText);
                rb.MouseEnter += delegate { if (!isSel) rowBd.Background = BgHoverBrush; };
                rb.MouseLeave += delegate { if (!isSel) rowBd.Background = BgWindow; };
                rb.GotKeyboardFocus += delegate { rowBd.BorderBrush = AccentBrush; rowBd.BorderThickness = new Thickness(2); };
                rb.LostKeyboardFocus += delegate { rowBd.BorderBrush = isSel ? AccentBrush : BorderSubtle; rowBd.BorderThickness = new Thickness(isSel ? 2 : 1); };
                string code = ld.Code;
                rb.Checked += delegate
                {
                    if (!string.Equals(L.CurrentLanguage, code, StringComparison.OrdinalIgnoreCase))
                    {
                        RunSystemLivePreview(delegate { _host.ChangeLanguage(code); });
                    }
                };
                rb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    int to = -1;
                    if (e.Key == Key.Down) to = (idx + 2 < radios.Length) ? (idx + 2) : (idx % 2);
                    else if (e.Key == Key.Up) to = (idx - 2 >= 0) ? (idx - 2) : idx;
                    else if (e.Key == Key.Right) to = (idx + 1) % radios.Length;
                    else if (e.Key == Key.Left) to = (idx + radios.Length - 1) % radios.Length;
                    if (to >= 0 && to != idx)
                    {
                        radios[to].IsChecked = true;
                        radios[to].Focus();
                        e.Handled = true;
                    }
                };
                radios[i] = rb;
                langGrid.Children.Add(rb);
            }
            langCard.Children.Add(langGrid);

            StackPanel infoCard = AddCard(L.T("set_card_lang_info"));
            TextBlock hint = Txt(L.T("set_lang_instant_hint"), DesignTokens.FontBody, TextSecondary, 4);
            hint.Margin = new Thickness(0, 0, 0, DesignTokens.Space3);
            infoCard.Children.Add(hint);
            Button contribBtn = CreateActionButton(L.T("set_lang_contribute_btn"), false, IconGlobe);
            contribBtn.HorizontalAlignment = HorizontalAlignment.Left;
            contribBtn.Click += delegate
            {
                try { Process.Start("https://github.com/" + AppInfo.GitHubOwner + "/" + AppInfo.GitHubRepo); }
                catch (Exception ex) { AppLog.Swallow(ex, "UI.LangContribLink"); }
            };
            infoCard.Children.Add(contribBtn);
        }
    }
}
