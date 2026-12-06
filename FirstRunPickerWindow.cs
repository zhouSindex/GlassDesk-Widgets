using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    internal class PickerRowBinding
    {
        public DesktopShortcutCandidate Candidate { get; set; }
        public Border Card { get; set; }
        public CheckBox Box { get; set; }
    }

    public class FirstRunPickerWindow : Window
    {
        private List<DesktopShortcutCandidate> _candidates;
        private List<PickerRowBinding> _bindings = new List<PickerRowBinding>();
        private TextBlock _countText;
        private CheckBox _hideDesktopCheck;
        private Button _confirmBtn;

        public List<DesktopShortcutCandidate> SelectedCandidates { get; private set; }
        public bool HideSelectedFromDesktop { get; private set; }
        public bool Confirmed { get; private set; }

        public FirstRunPickerWindow(List<DesktopShortcutCandidate> candidates)
        {
            _candidates = candidates ?? new List<DesktopShortcutCandidate>();
            SelectedCandidates = new List<DesktopShortcutCandidate>();
            HideSelectedFromDesktop = true;
            Confirmed = false;

            Title = "琉璃桌面 · 选择放入传送带的应用";
            Width = 560;
            Height = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush(MediaColor.FromRgb(250, 247, 255));

            BuildUI();
            UpdateSelectionCount();
        }

        private void BuildUI()
        {
            Grid root = new Grid { Margin = new Thickness(20, 18, 20, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            StackPanel header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            header.Children.Add(new TextBlock
            {
                Text = "欢迎使用琉璃桌面 · 选择应用快捷方式",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 24, 78))
            });
            header.Children.Add(new TextBlock
            {
                Text = "默认已全选桌面上的应用快捷方式，你可以取消不需要的项，确认后立即放入顶部传送带。",
                FontSize = 12,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(106, 86, 142)),
                Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Toolbar
            Grid toolbar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _countText = new TextBlock
            {
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(118, 78, 198)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_countText, 0);
            toolbar.Children.Add(_countText);

            StackPanel quickBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button selectAllBtn = CreateSmallGhostButton("全选", delegate { SetAllChecked(true); });
            Button deselectAllBtn = CreateSmallGhostButton("取消全选", delegate { SetAllChecked(false); });
            deselectAllBtn.Margin = new Thickness(8, 0, 0, 0);
            quickBtns.Children.Add(selectAllBtn);
            quickBtns.Children.Add(deselectAllBtn);
            Grid.SetColumn(quickBtns, 1);
            toolbar.Children.Add(quickBtns);

            Grid.SetRow(toolbar, 1);
            root.Children.Add(toolbar);

            // Scrollable 2-column app checklist
            Border listFrame = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = MediaBrushes.White,
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(226, 214, 246)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8)
            };

            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            UniformGrid grid = new UniformGrid
            {
                Columns = 2,
                VerticalAlignment = VerticalAlignment.Top
            };

            for (int i = 0; i < _candidates.Count; i++)
            {
                DesktopShortcutCandidate cand = _candidates[i];
                grid.Children.Add(CreateCandidateCard(cand));
            }

            sv.Content = grid;
            listFrame.Child = sv;
            Grid.SetRow(listFrame, 2);
            root.Children.Add(listFrame);

            // Hide desktop option box
            Border optionBox = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(MediaColor.FromRgb(240, 232, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(214, 196, 246)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 12, 0, 12)
            };

            StackPanel optStack = new StackPanel();
            _hideDesktopCheck = new CheckBox
            {
                IsChecked = true,
                Content = "验证传送带可正常启动后，自动从桌面隐藏已选中的快捷方式",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(56, 32, 102))
            };
            optStack.Children.Add(_hideDesktopCheck);
            optStack.Children.Add(new TextBlock
            {
                Text = "安全保障：先完整复制并校验目标程序有效再隐藏桌面原图标；日后右键随时可一键还原回桌面。",
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(108, 86, 146)),
                Margin = new Thickness(20, 3, 0, 0)
            });
            optionBox.Child = optStack;
            Grid.SetRow(optionBox, 3);
            root.Children.Add(optionBox);

            // Footer buttons
            StackPanel footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button skipBtn = new Button
            {
                Content = "暂不导入",
                Width = 92,
                Height = 34,
                FontSize = 13,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = MediaBrushes.White,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(92, 74, 128)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(214, 200, 240)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 10, 0)
            };
            skipBtn.Click += delegate
            {
                Confirmed = false;
                DialogResult = false;
                Close();
            };

            _confirmBtn = new Button
            {
                Content = "确认并启动",
                Width = 128,
                Height = 34,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = new SolidColorBrush(MediaColor.FromRgb(138, 96, 224)),
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                IsDefault = true
            };
            _confirmBtn.Click += delegate
            {
                SelectedCandidates.Clear();
                for (int i = 0; i < _bindings.Count; i++)
                {
                    if (_bindings[i].Candidate.IsSelected)
                    {
                        SelectedCandidates.Add(_bindings[i].Candidate);
                    }
                }
                HideSelectedFromDesktop = (_hideDesktopCheck.IsChecked == true);
                Confirmed = true;
                DialogResult = true;
                Close();
            };

            footer.Children.Add(skipBtn);
            footer.Children.Add(_confirmBtn);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            Content = root;
        }

        private UIElement CreateCandidateCard(DesktopShortcutCandidate cand)
        {
            Border card = new Border
            {
                Margin = new Thickness(4),
                Padding = new Thickness(8, 7, 8, 7),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            CheckBox cb = new CheckBox
            {
                IsChecked = cand.IsSelected,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(cb, 0);
            row.Children.Add(cb);

            BitmapSource iconBmp = NativeMethods.ExtractVisual(cand.SourcePath, 64, true, false);
            MediaImage img = new MediaImage
            {
                Width = 28,
                Height = 28,
                Source = iconBmp,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            Grid.SetColumn(img, 1);
            row.Children.Add(img);

            StackPanel textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            textCol.Children.Add(new TextBlock
            {
                Text = cand.Name,
                FontSize = 12.5,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 26, 74)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (cand.IsPublicDesktop)
            {
                textCol.Children.Add(new TextBlock
                {
                    Text = "公共桌面",
                    FontSize = 10,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    Foreground = new SolidColorBrush(MediaColor.FromRgb(142, 122, 178))
                });
            }
            Grid.SetColumn(textCol, 2);
            row.Children.Add(textCol);

            card.Child = row;

            PickerRowBinding binding = new PickerRowBinding { Candidate = cand, Card = card, Box = cb };
            _bindings.Add(binding);

            ApplyCardVisual(card, cand.IsSelected);

            cb.Checked += delegate
            {
                cand.IsSelected = true;
                ApplyCardVisual(card, true);
                UpdateSelectionCount();
            };
            cb.Unchecked += delegate
            {
                cand.IsSelected = false;
                ApplyCardVisual(card, false);
                UpdateSelectionCount();
            };

            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                if (ev.OriginalSource is CheckBox) return;
                cb.IsChecked = !(cb.IsChecked == true);
                ev.Handled = true;
            };

            return card;
        }

        private void ApplyCardVisual(Border card, bool selected)
        {
            if (selected)
            {
                card.Background = new SolidColorBrush(MediaColor.FromRgb(245, 240, 255));
                card.BorderBrush = new SolidColorBrush(MediaColor.FromRgb(184, 148, 242));
            }
            else
            {
                card.Background = new SolidColorBrush(MediaColor.FromRgb(250, 250, 252));
                card.BorderBrush = new SolidColorBrush(MediaColor.FromRgb(232, 230, 238));
            }
        }

        private void SetAllChecked(bool isChecked)
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                _bindings[i].Candidate.IsSelected = isChecked;
                _bindings[i].Box.IsChecked = isChecked;
                ApplyCardVisual(_bindings[i].Card, isChecked);
            }
            UpdateSelectionCount();
        }

        private void UpdateSelectionCount()
        {
            int selected = 0;
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].Candidate.IsSelected) selected++;
            }
            _countText.Text = string.Format("已选择 {0} / {1} 个桌面应用", selected, _candidates.Count);
            if (_confirmBtn != null)
            {
                _confirmBtn.Content = selected > 0 ? string.Format("确认导入 ({0})", selected) : "不导入并启动";
            }
        }

        private Button CreateSmallGhostButton(string text, Action onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Padding = new Thickness(10, 3, 10, 3),
                FontSize = 12,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = MediaBrushes.White,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(106, 70, 186)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(210, 192, 242)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            btn.Click += delegate { onClick(); };
            return btn;
        }
    }
}
