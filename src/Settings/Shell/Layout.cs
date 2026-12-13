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
        private ColumnDefinition _railWidth;
        private Border _header, _previewTray;
        private TextBlock _brand, _targetLabel;
        private readonly TextBlock[] _groups = new TextBlock[3];
        private Button _previewToggle;
        private bool _previewCollapsed;
        private ScrollViewer _targetScroller;

        private void BuildShellUI()
        {
            var root = new Grid { Background = BgWindow };
            InstallControlStyles(root);
            _railWidth = new ColumnDefinition { Width = new GridLength(216) };
            root.ColumnDefinitions.Add(_railWidth);
            root.ColumnDefinitions.Add(new ColumnDefinition());
            var rail = new DockPanel { LastChildFill = true };
            root.Children.Add(new Border
            {
                Background = BgSidebar, Child = rail, BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0,0,1,0), Padding = new Thickness(13,0,13,10)
            });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6,20,0,18) };
            brand.Children.Add(GlassMark());
            var product = new StackPanel { Margin = new Thickness(10,0,0,0), VerticalAlignment = VerticalAlignment.Center };
            _brand = Txt(L.T("set_brand_title"), 16, TextPrimary, 1);
            _brand.FontWeight = FontWeights.Bold;
            product.Children.Add(_brand);
            product.Children.Add(Txt("GlassDesk   " + AppInfo.ShortVersion, 11.5, TextSecondary, 1));
            brand.Children.Add(product);
            DockPanel.SetDock(brand, Dock.Top);
            rail.Children.Add(brand);
            var search = CreateSearchBox();
            DockPanel.SetDock(search, Dock.Top);
            rail.Children.Add(search);
            rail.Children.Add(new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = Navigation(), Focusable = false, PanningMode = PanningMode.VerticalOnly
            });

            var main = new DockPanel();
            Grid.SetColumn(main, 1);
            root.Children.Add(main);
            _header = BuildHeader();
            DockPanel.SetDock(_header, Dock.Top);
            main.Children.Add(_header);

            _footerBar = BuildPinnedFooterBar();
            _footerBar.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_footerBar, Dock.Bottom);
            main.Children.Add(_footerBar);

            _previewStripBorder = BuildPinnedTargetAndPreviewStrip();
            _previewTray = new Border { Child = _previewStripBorder, MaxWidth = 1040 };
            DockPanel.SetDock(_previewTray, Dock.Top);
            main.Children.Add(_previewTray);

            _contentHost = new StackPanel { MaxWidth = 1040, Margin = new Thickness(30,0,30,30) };
            _contentScroll = new ScrollViewer {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Focusable = false, PanningMode = PanningMode.VerticalOnly, Content = _contentHost
            };
            _results = new StackPanel { MaxWidth = 1040, Margin = new Thickness(30,0,30,26) };
            _resultView = new ScrollViewer {
                Background = BgWindow, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _results, Visibility = Visibility.Collapsed, Focusable = false
            };
            // Share the page viewport, so closing search restores the actual in-progress editor.
            var area = new Grid();
            area.Children.Add(_contentScroll);
            area.Children.Add(_resultView);
            main.Children.Add(area);
            Content = root;
            RefreshLabels();
            UpdateResponsiveGrids();
        }

        private FrameworkElement Navigation()
        {
            int n = _sections.Length;
            _navRadios = new RadioButton[n];
            _navButtons = new Border[n];
            _navLabels = new TextBlock[n];
            _navIcons = new System.Windows.Shapes.Path[n];
            var list = new StackPanel();
            int group = -1;
            for (int j=0; j<n; j++)
            {
                int index = j;
                Section item = _sections[j];
                if (group != item.Group)
                {
                    group = item.Group;
                    var caption = _groups[group] = Txt("",11.5, TextSecondary,1);
                    caption.FontWeight = FontWeights.SemiBold;
                    caption.Margin = new Thickness(12,group==0 ? 16 : 13,0,6);
                    list.Children.Add(caption);
                }
                var row = new DockPanel();
                var ic = _navIcons[j] = CreateLinearIcon(item.Icon, TextSecondary, 16);
                ic.Margin = new Thickness(0,0,12,0);
                row.Children.Add(ic);
                var label = _navLabels[j] = Txt(item.Title,14,TextPrimary,2);
                label.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(label);
                var bg = _navButtons[j] = new Border {
                    MinHeight = 38, Padding = new Thickness(10,6,6,6), Child = row,
                    BorderBrush = MediaBrushes.Transparent, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9)
                };
                var rb = _navRadios[j] = new RadioButton {
                    Content = bg, Template = BareTemplate(typeof(RadioButton)), GroupName = "GlassDeskSettings",
                    IsChecked = item.Id == _activeTab, Cursor = Cursors.Hand,
                    Margin = new Thickness(1,1,1,1), FocusVisualStyle = null
                };
                rb.MouseEnter += delegate { PaintNav(index); };
                rb.MouseLeave += delegate { PaintNav(index); };
                rb.GotKeyboardFocus += delegate { PaintNav(index); rb.BringIntoView(); };
                rb.LostKeyboardFocus += delegate { PaintNav(index); };
                rb.Click += delegate { SelectTab(item.Id); };
                rb.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    int next = e.Key==Key.Up ? (index+n-1)%n : e.Key==Key.Down ? (index+1)%n :
                        e.Key==Key.Home ? 0 : e.Key==Key.End ? n-1 : e.Key==Key.Enter ? index : -1;
                    if (next<0) return;
                    e.Handled = true;
                    SelectTab(_sections[next].Id);
                    _navRadios[next].Focus();
                };
                list.Children.Add(rb);
            }
            return list;
        }

        private void PaintNav(int i)
        {
            bool active = _sections[i].Id == _activeTab && !Searching;
            RadioButton rb = _navRadios[i];
            _navButtons[i].Background = active ? BgCard : rb.IsMouseOver ? NavHoverBg : MediaBrushes.Transparent;
            _navButtons[i].BorderBrush = rb.IsKeyboardFocused ? AccentBrush : active ? BorderSubtle : MediaBrushes.Transparent;
            _navLabels[i].FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            _navLabels[i].Foreground = active ? AccentBrush : TextPrimary;
            _navIcons[i].Stroke = active ? AccentBrush : TextSecondary;
            rb.IsChecked = active;
        }
        private Border BuildHeader()
        {
            var row = new DockPanel();
            _previewToggle = CreateActionButton("", false, IconPalette);
            _previewToggle.VerticalAlignment = VerticalAlignment.Center;
            _previewToggle.Margin = new Thickness(12,0,0,0);
            _previewToggle.Click += delegate
            {
                _previewCollapsed = !_previewCollapsed;
                UpdatePreviewVisibility();
            };
            DockPanel.SetDock(_previewToggle,Dock.Right);
            row.Children.Add(_previewToggle);
            _hero = DesktopVignette();
            DockPanel.SetDock(_hero,Dock.Right);
            row.Children.Add(_hero);
            var stack = new StackPanel();
            _headerTitle = Txt("",25,TextPrimary,2);
            _headerTitle.FontWeight = FontWeights.Bold;
            _headerSubTitle = Txt("",13,TextSecondary,2);
            _headerSubTitle.Margin = new Thickness(0,3,0,0);
            stack.Children.Add(_headerTitle);
            stack.Children.Add(_headerSubTitle);
            row.Children.Add(stack);
            return new Border { Child = row, MaxWidth = 1040, Padding = new Thickness(30,22,30,20) };
        }

        private void RefreshLabels()
        {
            _brand.Text = L.T("set_brand_title");
            _brand.ToolTip = _brand.Text;
            SetActionButtonLabel(_revertBtn,L.T("set_btn_revert"));
            SetActionButtonLabel(_applyBtn,L.T("set_btn_apply"));
            _targetLabel.Text = L.T("set_pinned_target_lbl");
            _previewCaptionText.Text = L.T("set_preview_label");
            _wallChipTexts[0].Text = L.T("set_wall_twilight");
            _wallChipTexts[1].Text = L.T("set_wall_light");
            _wallChipTexts[2].Text = L.T("set_wall_dark");
            _searchHint.Text = L.T("studio_search");
            AutomationProperties.SetName(_search, _searchHint.Text);
            AutomationProperties.SetName(_clear, L.T("studio_clear"));
            _clear.ToolTip = L.T("studio_clear");
            _groups[0].Text = L.T("studio_workspace");
            _groups[1].Text = L.T("studio_personalize");
            _groups[2].Text = L.T("studio_system");
            for (int i=0; i<_sections.Length; i++)
            {
                _navLabels[i].Text = _sections[i].Title;
                _navRadios[i].ToolTip = _sections[i].Hint;
                AutomationProperties.SetName(_navRadios[i], _sections[i].Title);
            }
            UpdateNavVisuals();
            UpdatePreviewVisibility();
        }

        private void UpdateNavVisuals()
        {
            for (int i=0; i<_sections.Length; i++) PaintNav(i);
            _headerTitle.Text = Searching ? L.T("studio_results") : CurrentSection.Title;
            _headerSubTitle.Text = Searching ? _search.Text.Trim() :
                (_activeTab == TabWidgets ? L.T("studio_instant") : CurrentSection.Hint);
            _hero.Visibility = !Searching && _activeTab == TabSystem && !_pal.IsHighContrast
                ? Visibility.Visible : Visibility.Collapsed;
            _headerTitle.ToolTip = _headerTitle.Text;
            _headerSubTitle.ToolTip = _headerSubTitle.Text;
        }

        private void UpdatePreviewVisibility()
        {
            bool visual = !Searching && (_activeTab==TabAppearance || _activeTab==TabThemes);
            _previewToggle.Visibility = visual ? Visibility.Visible : Visibility.Collapsed;
            _previewTray.Visibility = visual && !_previewCollapsed ? Visibility.Visible : Visibility.Collapsed;
            SetActionButtonLabel(_previewToggle,L.T(_previewCollapsed ? "studio_show" : "studio_hide"));
            _targetScroller.MaxHeight = ActualHeight > 690 ? 64 : 32;
        }

        private void UpdateResponsiveGrids()
        {
            if (_railWidth == null) return;
            double width = ActualWidth > 0 ? ActualWidth : Width;
            bool compact = width < 940 || (ActualHeight > 0 && ActualHeight < 666);
            double gutter = compact ? 17 : 30;
            _railWidth.Width = new GridLength(width < 940 ? 185 : 216);
            _previewMetaText.MaxWidth = Math.Max(180,width-_railWidth.Width.Value-276);
            _hero.Width = compact ? 134 : 213;
            _hero.Height = compact ? 54 : 76;
            _hero.Margin = compact ? new Thickness(10,-6,0,-5) : new Thickness(10,-13,0,-11);
            _header.Padding = new Thickness(gutter,compact ? 11 : 22,gutter,compact ? 12 : 20);
            _contentHost.Margin = _results.Margin = new Thickness(gutter,0,gutter,24);
            _previewStripBorder.Padding = new Thickness(gutter,0,gutter,14);
            if (_perfTierGrid != null) _perfTierGrid.Columns = width < 995 ? 2 : 4;
            UpdatePreviewVisibility();
        }
    }
}
