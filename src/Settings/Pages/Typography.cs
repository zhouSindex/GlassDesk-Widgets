using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GlassDesk
{
    public partial class SettingsWindow
    {
        private int _fontRole;
        private List<string> _installedFonts;
        private void BuildTypographyCard()
        {
            var settings = _draft.Typography;
            var names = new[] { L.T("type_body"), L.T("type_icons"), L.T("type_numbers") };
            var preview = AddCard(L.T("studio_preview"), L.T("type_hint"));
            var samplePane = new Border {
                Background = BgWindow, CornerRadius = new CornerRadius(11),
                Padding = new Thickness(20,13,20,13), Margin = new Thickness(0,0,0,3)
            };
            var specimen = new DockPanel();
            var glyphs = new TextBlock { Foreground = AccentBrush, VerticalAlignment = VerticalAlignment.Center,
                Text = _fontRole == 2 ? "09" : "Aa", Margin = new Thickness(0,0,24,0) };
            TextStyles.Role(glyphs,-1);
            specimen.Children.Add(glyphs);
            var sample = new TextBlock {
                Foreground = TextPrimary, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Text = _fontRole == 2 ? "12:08    09:45:36    99%    123,456.78" :
                    _fontRole == 1 ? L.T("sys_computer") + "     " + L.T("sys_bin") + "     GlassDesk.pdf" :
                    L.T("set_brand_title") + "   ·   " + L.T("studio_hint_widgets") + "\nGlassDesk    0123456789"
            };
            TextStyles.Role(sample,-1);
            specimen.Children.Add(sample);
            samplePane.Child = specimen;
            preview.Children.Add(samplePane);
            var card = AddCard(L.T("type_title"));
            AddPillGroupRow(card,L.T("studio_role"),names,_fontRole,delegate(int index) {
                _fontRole = index;
                RebuildActivePage(true);
            });
            if (_fontRole != 0)
            {
                AddToggleRow(card,L.T("type_link"),null,(_fontRole == 1 ? settings.Icons : settings.Numbers) == null,
                    delegate(bool link) {
                        var choice = link ? null : settings.Body.Copy();
                        if (_fontRole == 1) settings.Icons = choice; else settings.Numbers = choice;
                        RebuildActivePage(true);
                        RefreshDraftIndicators();
                    });
            }
            var reset = CreateActionButton(L.T("type_reset"), false, IconReset);
            reset.Click += delegate
            {
                _draft.Typography = new TypographySettings();
                _fontRole = 0;
                RebuildActivePage(true);
                RefreshDraftIndicators();
            };
            IndexRow(L.T("type_reset"),reset);
            var active = settings.For(_fontRole);
            var editor = new StackPanel { IsEnabled = _fontRole == 0 || active != settings.Body };
            if (!editor.IsEnabled) editor.Opacity = .56;
            card.Children.Add(editor);
            var selection = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) };
            editor.Children.Add(selection);
            var choose = CreateActionButton("", false, IconList);
            var system = CreateActionButton(L.T("type_system"), false, null);
            system.Margin = new Thickness(8, 0, 8, 0);
            selection.Children.Add(choose);
            selection.Children.Add(system);
            choose.MaxWidth = 248;
            IndexRow(L.T("type_choose"),choose);
            IndexRow(L.T("type_system"),system);
            var weights = new StackPanel { Margin = new Thickness(0,7,0,0) };
            var picker = new StackPanel { Visibility = Visibility.Collapsed };
            var search = new TextBox { Padding = new Thickness(8), ToolTip = L.T("type_search"),
                BorderBrush = BorderSubtle, Background = BgWindow, Foreground = TextPrimary, CaretBrush = AccentBrush };
            System.Windows.Automation.AutomationProperties.SetName(search,L.T("type_search"));
            var list = new ListBox { Height = 145, BorderBrush = BorderSubtle, Background = BgWindow, Foreground = TextPrimary, Margin = new Thickness(0, 4, 0, 8) };
            VirtualizingStackPanel.SetIsVirtualizing(list, true);
            VirtualizingStackPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(list, true);
            picker.Children.Add(new TextBlock { Foreground = TextSecondary, Text = L.T("type_search"), Margin = new Thickness(0, 4, 0, 4) });
            picker.Children.Add(search);
            picker.Children.Add(list);
            var noFonts = Txt(L.T("studio_empty"),13,TextSecondary,3);
            noFonts.Visibility = Visibility.Collapsed;
            noFonts.Margin = new Thickness(0,6,0,8);
            picker.Children.Add(noFonts);
            IndexRow(L.T("type_search"),choose);
            editor.Children.Add(picker);
            choose.Click += delegate
            {
                if (picker.Visibility == Visibility.Visible) { picker.Visibility = Visibility.Collapsed; return; }
                if (_installedFonts == null)
                {
                    _installedFonts = new List<string>();
                    foreach (var font in Fonts.SystemFontFamilies) _installedFonts.Add(font.Source);
                    _installedFonts.Sort(StringComparer.CurrentCultureIgnoreCase);
                }
                search.Text = "";
                list.ItemsSource = _installedFonts;
                picker.Visibility = Visibility.Visible;
                search.Focus();
            };
            search.TextChanged += delegate
            {
                if (_installedFonts == null) return;
                string query = search.Text.Trim();
                var filtered = _installedFonts.FindAll(delegate(string name)
                    { return name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0; });
                list.ItemsSource = filtered;
                list.Visibility = filtered.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                noFonts.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            };

            editor.Children.Add(weights);
            editor.Children.Add(Txt(L.T("studio_size"),13,TextPrimary,2));
            var scaleRow = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            var percent = new TextBlock { Foreground = TextPrimary, FontFamily = MonoFont, Width = 60, TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(percent, Dock.Right);
            scaleRow.Children.Add(percent);
            var scale = new Slider { Minimum = 85, Maximum = 130, Value = active.Scale, TickFrequency = 1, IsSnapToTickEnabled = true };
            scaleRow.Children.Add(scale);
            editor.Children.Add(scaleRow);
            System.Windows.Automation.AutomationProperties.SetName(scale,L.T("studio_size"));
            IndexRow(L.T("studio_size"),scale);
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Margin = new Thickness(0,10,0,4);
            card.Children.Add(reset);
            var warning = new TextBlock { Foreground = WarnBannerText, TextWrapping = TextWrapping.Wrap };
            card.Children.Add(warning);
            Action draw = delegate
            {
                SetActionButtonLabel(choose, string.IsNullOrEmpty(active.Family) ? L.T("type_choose") : active.Family);
                percent.Text = active.Scale + "%";
                sample.FontFamily = TextStyles.Resolve(active, _fontRole);
                sample.FontWeight = FontWeight.FromOpenTypeWeight(active.Weight);
                sample.FontSize = 16 * active.Scale / 100.0;
                glyphs.FontFamily = sample.FontFamily;
                glyphs.FontWeight = sample.FontWeight;
                glyphs.FontSize = 46 * active.Scale / 100.0;
                warning.Text = !string.IsNullOrEmpty(active.Family) && sample.FontFamily == L.GetFontFamilyFor(L.CurrentLanguage)
                    ? L.T("type_missing") : "";
                warning.Visibility = warning.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            };
            draw();
            list.SelectionChanged += delegate
            {
                if (list.SelectedItem == null) return;
                active.Family = (string)list.SelectedItem;
                picker.Visibility = Visibility.Collapsed;
                draw(); RefreshDraftIndicators();
            };
            system.Click += delegate { active.Family = ""; list.SelectedIndex = -1; draw(); RefreshDraftIndicators(); };
            scale.ValueChanged += delegate { active.Scale = (int)Math.Round(scale.Value); draw(); RefreshDraftIndicators(); };
            AddPillGroupRow(weights,L.T("studio_weight"),
                new[] { L.T("type_normal"), L.T("type_medium"), L.T("type_semibold") },
                (active.Weight-400)/100,delegate(int index)
            {
                active.Weight = 400 + index*100;
                draw(); RefreshDraftIndicators();
            });
        }
    }
}
