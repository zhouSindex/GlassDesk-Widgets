using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private void BuildUI()
        {
            _outerGlassBorder = new Border();
            _outerGlassBorder.CornerRadius = new CornerRadius(10);
            _outerGlassBorder.BorderThickness = new Thickness(1);
            _outerGlassBorder.ClipToBounds = true;

            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _headerBar = new Border();
            _headerBar.BorderThickness = new Thickness(0, 0, 0, 1);
            _headerBar.Padding = new Thickness(12, 0, 8, 0);
            _headerBar.Cursor = _boxCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
            _headerBar.ToolTip = L.T("box_header_tip");
            _headerBar.MouseLeftButtonDown += OnHeaderMouseDown;

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _starryHeaderEmblem = new MediaImage
            {
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_starryHeaderEmblem, BitmapScalingMode.HighQuality);
            titleLeft.Children.Add(_starryHeaderEmblem);

            _titleLabel = new TextBlock
            {
                Text = L.T("box_title"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                VerticalAlignment = VerticalAlignment.Center
            };
            titleLeft.Children.Add(_titleLabel);

            _badgePill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countBadge = new TextBlock
            {
                Text = "0",
                FontSize = 10.5,
                FontFamily = L.GetUiFontFamily()
            };
            TextStyles.Role(_countBadge, 2);
            _badgePill.Child = _countBadge;
            titleLeft.Children.Add(_badgePill);

            Grid.SetColumn(titleLeft, 0);
            headerGrid.Children.Add(titleLeft);

            StackPanel headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _newFolderBtn = CreateHeaderIconButton("+", L.T("box_btn_new_folder"), delegate { CreateNewFolderPrompt(); }, false);
            _settingsBtn = CreateHeaderIconButton("⚙", L.T("btn_settings_tip"), delegate { _host.OpenSettingsWindow(SettingsWindow.TabFileBox); }, false);
            _settingsBtn.Margin = new Thickness(4, 0, 0, 0);
            _menuBtn = CreateHeaderIconButton("···", L.T("box_btn_menu"), delegate { ShowContextMenu(null); }, false);
            _menuBtn.Margin = new Thickness(4, 0, 0, 0);
            _collapseBtn = CreateHeaderIconButton(IsRightSidebar ? "›" : "‹", L.T("box_btn_collapse"), delegate { CollapseSidebar(); }, false);
            _collapseBtn.Margin = new Thickness(4, 0, 0, 0);
            _collapseBtn.Visibility = _boxCfg.SidebarMode ? Visibility.Visible : Visibility.Collapsed;
            _collapseBtnText = _collapseBtn.Child as TextBlock;
            _closeBtn = CreateHeaderIconButton("×", L.T("box_btn_close"), delegate { _host.SetFileBoxVisible(false); }, true);
            _closeBtn.Margin = new Thickness(4, 0, 0, 0);

            headerActions.Children.Add(_newFolderBtn);
            headerActions.Children.Add(_settingsBtn);
            headerActions.Children.Add(_menuBtn);
            headerActions.Children.Add(_collapseBtn);
            headerActions.Children.Add(_closeBtn);
            Grid.SetColumn(headerActions, 1);
            headerGrid.Children.Add(headerActions);

            _headerBar.Child = headerGrid;
            Grid.SetRow(_headerBar, 0);
            _rootGrid.Children.Add(_headerBar);

            // Row 1: Crisp real-time file search bar
            Border searchWrap = new Border
            {
                Padding = new Thickness(8, 4, 8, 2),
                Background = MediaBrushes.Transparent
            };
            _searchBarBorder = new Border
            {
                Height = 26,
                CornerRadius = new CornerRadius(9),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(1.0),
                Padding = new Thickness(7, 0, 5, 0)
            };
            _searchBarBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (_searchBox != null) _searchBox.Focus();
            };

            Grid searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _searchIconLbl = new TextBlock
            {
                Text = "🔍",
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                IsHitTestVisible = false
            };
            Grid.SetColumn(_searchIconLbl, 0);
            searchGrid.Children.Add(_searchIconLbl);

            Grid inputHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _searchPlaceholder = new TextBlock
            {
                Text = L.T("box_search_placeholder"),
                FontSize = 11.5,
                FontFamily = L.GetUiFontFamily(),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.72,
                IsHitTestVisible = false
            };
            _searchBox = new TextBox
            {
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily(),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0)
            };
            _searchBox.TextChanged += delegate
            {
                _queryTimer.Stop();
                bool hasText = !string.IsNullOrEmpty(_searchBox.Text);
                _searchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
                _searchClearBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
                if (hasText) _queryTimer.Start(); else ApplyQuery();
            };
            _searchBox.PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Enter) { ApplyQuery(); ev.Handled = true; return; }
                if (ev.Key == Key.Escape && !string.IsNullOrEmpty(_searchBox.Text))
                {
                    _searchBox.Text = "";
                    ev.Handled = true;
                }
            };
            inputHost.Children.Add(_searchPlaceholder);
            inputHost.Children.Add(_searchBox);
            Grid.SetColumn(inputHost, 1);
            searchGrid.Children.Add(inputHost);

            _searchClearBtn = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(MediaColor.FromArgb(45, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                ToolTip = L.T("box_search_clear_tip"),
                Margin = new Thickness(4, 0, 0, 0)
            };
            _searchClearText = new TextBlock
            {
                Text = "×",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            _searchClearBtn.Child = _searchClearText;
            _searchClearBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _searchClearBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                _searchBox.Text = "";
                _searchBox.Focus();
            };
            Grid.SetColumn(_searchClearBtn, 2);
            searchGrid.Children.Add(_searchClearBtn);

            _searchBarBorder.Child = searchGrid;
            searchWrap.Child = _searchBarBorder;
            Grid.SetRow(searchWrap, 1);
            _rootGrid.Children.Add(searchWrap);

            _bodyHost = new Grid { Background = MediaBrushes.Transparent };
            _bodyHost.MouseLeftButtonDown += OnHeaderMouseDown;

            _scrollViewer = new ScrollViewer();
            _scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _scrollViewer.PanningMode = PanningMode.VerticalOnly;
            _scrollViewer.Padding = new Thickness(7, 6, 4, 6);
            _scrollViewer.Background = MediaBrushes.Transparent;
            _scrollViewer.PreviewMouseWheel += OnScrollPreviewMouseWheel;
            _scrollViewer.ScrollChanged += OnScrollViewerScrollChanged;
            ApplyThinScrollBarStyle(_scrollViewer);

            _gridPanel = new Canvas();
            _gridPanel.SizeChanged += delegate { RenderViewport(false); };
            _gridPanel.VerticalAlignment = VerticalAlignment.Top;
            _gridPanel.Background = MediaBrushes.Transparent;
            _scrollViewer.Content = _gridPanel;
            _bodyHost.Children.Add(_scrollViewer);

            _emptyPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _emptyIconLbl = new TextBlock
            {
                Text = "＋",
                FontSize = 26,
                FontWeight = FontWeights.Light,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _emptyLine1Lbl = new TextBlock
            {
                Text = L.T("box_empty_1"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _emptyLine2Lbl = new TextBlock
            {
                Text = L.T("box_empty_2"),
                FontSize = 11,
                FontFamily = L.GetUiFontFamily(),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            _emptyPanel.Children.Add(_emptyIconLbl);
            _emptyPanel.Children.Add(_emptyLine1Lbl);
            _emptyPanel.Children.Add(_emptyLine2Lbl);
            _bodyHost.Children.Add(_emptyPanel);

            Grid.SetRow(_bodyHost, 2);
            _rootGrid.Children.Add(_bodyHost);

            _dropOverlay = new Border();
            _dropOverlay.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(230, 255, 255, 255));
            _dropOverlay.BorderThickness = new Thickness(2);
            _dropOverlay.CornerRadius = new CornerRadius(8);
            _dropOverlay.Margin = new Thickness(6);
            _dropOverlay.Visibility = Visibility.Collapsed;
            _dropOverlay.IsHitTestVisible = false;

            StackPanel dropStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 10, 14, 10)
            };
            _dropHintText = new TextBlock
            {
                Text = L.T("box_drop_ask_hint"),
                Foreground = MediaBrushes.White,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            dropStack.Children.Add(_dropHintText);

            WrapPanel pillRow = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 8)
            };
            _dropPillMove = MakeDropModePill(L.T("box_drop_btn_move"));
            _dropPillCopy = MakeDropModePill(L.T("box_drop_btn_copy"));
            _dropPillLink = MakeDropModePill(L.T("box_drop_btn_link"));
            pillRow.Children.Add(_dropPillMove);
            pillRow.Children.Add(_dropPillCopy);
            pillRow.Children.Add(_dropPillLink);
            dropStack.Children.Add(pillRow);

            dropStack.Children.Add(new TextBlock
            {
                Text = L.T("box_drop_mod_hint"),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(218, 240, 236, 255)),
                FontSize = 10.5,
                FontFamily = L.GetUiFontFamily(),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            });

            _dropTargetText = new TextBlock
            {
                Foreground = new SolidColorBrush(MediaColor.FromArgb(205, 224, 220, 246)),
                FontSize = 10.2,
                FontFamily = L.GetUiFontFamily(),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 260,
                Margin = new Thickness(0, 6, 0, 0)
            };
            dropStack.Children.Add(_dropTargetText);

            _dropOverlay.Child = dropStack;
            Grid.SetRowSpan(_dropOverlay, 3);
            _rootGrid.Children.Add(_dropOverlay);

            Grid outerStack = new Grid();
            _liquidGlintCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            _liquidGlintTf = new TranslateTransform(0, 0);
            _liquidGlintSpot = new Border
            {
                Width = 260,
                Height = 240,
                IsHitTestVisible = false,
                Opacity = 0.0,
                RenderTransform = _liquidGlintTf
            };
            _liquidGlintCanvas.Children.Add(_liquidGlintSpot);
            outerStack.Children.Add(_liquidGlintCanvas);
            _btthBackingTint = new Border
            {
                IsHitTestVisible = false,
                Background = MediaBrushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            outerStack.Children.Add(_btthBackingTint);
            // Place ALL festival ambient layers STRICTLY BELOW _rootGrid so file tiles are never occluded!
            outerStack.Children.Add(_festivalLayer.BgCanvas);
            outerStack.Children.Add(_festivalLayer.FgCanvas);

            _laceBorderImg = new System.Windows.Controls.Image
            {
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            outerStack.Children.Add(_laceBorderImg);

            _btthDecor = new BtthFileBoxDecorElement();
            outerStack.Children.Add(_btthDecor);

            IsVisibleChanged += delegate
            {
                if (_btthDecor != null)
                {
                    if (IsVisible && FestivalEngine.IsBtthActive()) _btthDecor.TriggerOpenSeam();
                    else if (!IsVisible) _btthDecor.StopSeamImmediately();
                }
            };

            outerStack.Children.Add(_rootGrid);
            outerStack.Children.Add(_festivalLayer.InteractiveCanvas);
            _outerGlassBorder.Child = outerStack;
            Content = _outerGlassBorder;
        }

        private Border CreateHeaderIconButton(string text, string tooltip, Action onClick, bool isDangerHover)
        {
            Border btn = new Border
            {
                Width = 24,
                Height = 23,
                CornerRadius = new CornerRadius(7),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(0.9),
                Cursor = Cursors.Hand,
                ToolTip = tooltip
            };
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = isDangerHover ? 14 : 13,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            btn.Child = tb;
            _headerBtnLabels.Add(tb);
            _headerBtns.Add(btn);

            btn.MouseEnter += delegate
            {
                btn.Background = isDangerHover
                    ? new SolidColorBrush(MediaColor.FromArgb(205, 232, 72, 86))
                    : new SolidColorBrush(MediaColor.FromArgb(195, 255, 255, 255));
            };
            btn.MouseLeave += delegate { btn.Background = _btnRestBg; };
            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            btn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; onClick(); };
            return btn;
        }

        private void ApplyThinScrollBarStyle(ScrollViewer sv)
        {
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='Width' Value='5'/>" +
                "<Setter Property='MinWidth' Value='5'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Grid Background='Transparent' Margin='0,4,2,4'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border CornerRadius='2.5' Background='#78706880'/>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";

            try
            {
                Style sbStyle = XamlReader.Parse(xaml) as Style;
                if (sbStyle != null) sv.Resources.Add(typeof(ScrollBar), sbStyle);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
        }
    }
}
