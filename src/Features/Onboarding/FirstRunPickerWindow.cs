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
        private RadioButton _keepDesktopRadio;
        private RadioButton _moveToDockRadio;
        private CheckBox _autoCollectNewCheck;
        private Button _confirmBtn;

        public List<DesktopShortcutCandidate> SelectedCandidates { get; private set; }
        public bool HideSelectedFromDesktop { get; private set; }
        public bool AutoCollectNewShortcuts { get; private set; }
        public bool Confirmed { get; private set; }

        public FirstRunPickerWindow(List<DesktopShortcutCandidate> candidates)
        {
            _candidates = candidates ?? new List<DesktopShortcutCandidate>();
            SelectedCandidates = new List<DesktopShortcutCandidate>();
            HideSelectedFromDesktop = true; // Reversible hiding for explicitly selected personal shortcuts.
            AutoCollectNewShortcuts = false; // Separate opt-in checkbox
            Confirmed = false;

            Title = L.T("wizard_title");
            Width = 576;
            Height = 568;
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
                Text = L.T("wizard_h1"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 24, 78))
            });
            header.Children.Add(new TextBlock
            {
                Text = L.T("wizard_sub"),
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
            Button selectAllBtn = CreateSmallGhostButton(L.T("wizard_sel_all"), delegate { SetAllChecked(true); });
            Button deselectAllBtn = CreateSmallGhostButton(L.T("wizard_desel_all"), delegate { SetAllChecked(false); });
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
            _keepDesktopRadio = new RadioButton
            {
                GroupName = "ImportMode",
                IsChecked = false,
                Content = L.T("wizard_mode_keep"),
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 24, 78))
            };
            _moveToDockRadio = new RadioButton
            {
                GroupName = "ImportMode",
                IsChecked = true,
                Content = L.T("wizard_mode_move"),
                FontSize = 12.0,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(68, 46, 114)),
                Margin = new Thickness(0, 5, 0, 0)
            };
            _autoCollectNewCheck = new CheckBox
            {
                IsChecked = false,
                Content = L.T("wizard_auto_new_cb"),
                FontSize = 11.4,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(94, 72, 134)),
                Margin = new Thickness(0, 8, 0, 0)
            };
            optStack.Children.Add(_keepDesktopRadio);
            optStack.Children.Add(_moveToDockRadio);
            optStack.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(MediaColor.FromRgb(218, 202, 244)),
                Margin = new Thickness(0, 7, 0, 0)
            });
            optStack.Children.Add(_autoCollectNewCheck);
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
                Content = L.T("wizard_skip"),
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
                Content = L.T("picker_confirm_launch"),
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
                HideSelectedFromDesktop = (_moveToDockRadio.IsChecked == true);
                AutoCollectNewShortcuts = (_autoCollectNewCheck.IsChecked == true);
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
                    Text = L.T("picker_public_desktop"),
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
            _countText.Text = L.F("wizard_count", selected, _candidates.Count);
            if (_confirmBtn != null)
            {
                _confirmBtn.Content = selected > 0 ? L.F("wizard_confirm_n", selected) : L.T("wizard_confirm_0");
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
