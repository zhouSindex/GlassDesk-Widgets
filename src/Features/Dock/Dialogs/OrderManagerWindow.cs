using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public class OrderManagerWindow : Window
    {
        private List<DockItemConfig> _items;
        private Action _onOrderChanged;
        private Action<DockItemConfig> _onRemoveItem;
        private readonly Func<DockItemConfig, BitmapSource> _systemIcon;
        private ListBox _listBox;
        private Dictionary<string, BitmapSource> _icons = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        private MediaPoint _dragStart;
        private int _dragIndex = -1;

        public OrderManagerWindow(List<DockItemConfig> items, Action onOrderChanged, Action<DockItemConfig> onRemoveItem,
            Func<DockItemConfig, BitmapSource> systemIcon = null)
        {
            _items = items;
            _onOrderChanged = onOrderChanged;
            _onRemoveItem = onRemoveItem;
            _systemIcon = systemIcon;

            Title = L.T("order_title");
            Width = 460;
            Height = 500;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush(MediaColor.FromRgb(250, 248, 255));

            BuildUI();
            RefreshList(0);
        }

        private void BuildUI()
        {
            Grid root = new Grid { Margin = new Thickness(18, 16, 18, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            header.Children.Add(new TextBlock
            {
                Text = L.T("order_title"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 24, 78))
            });
            header.Children.Add(new TextBlock
            {
                Text = L.T("order_sub"),
                FontSize = 11.5,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(112, 94, 146)),
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });

            _listBox = new ListBox
            {
                Background = MediaBrushes.White,
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(220, 208, 244)),
                BorderThickness = new Thickness(1),
                AllowDrop = true,
                Padding = new Thickness(4)
            };
            _listBox.PreviewMouseLeftButtonDown += OnListMouseDown;
            _listBox.PreviewMouseMove += OnListMouseMove;
            _listBox.DragOver += OnListDragOver;
            _listBox.Drop += OnListDrop;
            Grid.SetColumn(_listBox, 0);
            body.Children.Add(_listBox);

            StackPanel sideBtns = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            sideBtns.Children.Add(MakeSideBtn(L.T("order_top"), MoveSelectedToTop));
            sideBtns.Children.Add(MakeSideBtn(L.T("order_up"), delegate { MoveSelectedBy(-1); }));
            sideBtns.Children.Add(MakeSideBtn(L.T("order_down"), delegate { MoveSelectedBy(1); }));
            sideBtns.Children.Add(MakeSideBtn(L.T("order_bottom"), MoveSelectedToBottom));
            sideBtns.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 8) });
            sideBtns.Children.Add(MakeSideBtn(L.T("order_sort_az"), SortAlphabetically));
            sideBtns.Children.Add(MakeSideBtn(L.T("order_remove"), RemoveSelected));
            Grid.SetColumn(sideBtns, 1);
            body.Children.Add(sideBtns);

            Grid.SetRow(body, 1);
            root.Children.Add(body);

            StackPanel footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };
            Button doneBtn = new Button
            {
                Content = L.T("order_done"),
                Width = 96,
                Height = 32,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = new SolidColorBrush(MediaColor.FromRgb(138, 96, 224)),
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                IsDefault = true
            };
            doneBtn.Click += delegate { Close(); };
            footer.Children.Add(doneBtn);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Content = root;
        }

        private Button MakeSideBtn(string text, Action onClick)
        {
            Button b = new Button
            {
                Content = text,
                Height = 30,
                Margin = new Thickness(0, 0, 0, 7),
                FontSize = 12,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = MediaBrushes.White,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(68, 48, 112)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(212, 198, 240)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            b.Click += delegate { onClick(); };
            return b;
        }

        private BitmapSource GetIcon(string path)
        {
            BitmapSource bmp;
            if (_icons.TryGetValue(path ?? "", out bmp)) return bmp;
            bmp = NativeMethods.ExtractVisual(path, 48, true, false);
            _icons[path ?? ""] = bmp;
            return bmp;
        }

        private void RefreshList(int selectIdx)
        {
            _listBox.Items.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                DockItemConfig it = _items[i];
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 3, 2, 3), IsEnabled = it.CanOperate };
                TextStyles.Role(row, 1);
                row.Children.Add(new TextBlock
                {
                    Text = string.Format("{0,2}.", i + 1),
                    Width = 26,
                    FontSize = 11.5,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    Foreground = new SolidColorBrush(MediaColor.FromRgb(140, 122, 174)),
                    VerticalAlignment = VerticalAlignment.Center
                });
                MediaImage img = new MediaImage
                {
                    Width = 22,
                    Height = 22,
                    Source = it.IsFileSystem ? GetIcon(it.Path) :
                        (_systemIcon != null ? _systemIcon(it) : SystemItems.Icon(it.Kind, 1, false)),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                row.Children.Add(img);
                row.Children.Add(new TextBlock
                {
                    Text = it.DisplayName,
                    FontSize = 12.5,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 26, 74)),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 220
                });
                ListBoxItem lbi = new ListBoxItem { Content = row, Tag = i, Cursor = Cursors.SizeAll };
                _listBox.Items.Add(lbi);
            }

            if (_items.Count > 0)
            {
                int safe = Math.Max(0, Math.Min(_items.Count - 1, selectIdx));
                _listBox.SelectedIndex = safe;
                _listBox.ScrollIntoView(_listBox.SelectedItem);
            }
        }

        private void NotifyChanged(int newSel)
        {
            RefreshList(newSel);
            if (_onOrderChanged != null) _onOrderChanged();
        }

        private void MoveSelectedBy(int delta)
        {
            int idx = _listBox.SelectedIndex;
            if (idx < 0 || idx >= _items.Count) return;
            int target = idx + delta;
            if (target < 0 || target >= _items.Count) return;
            DockItemConfig item = _items[idx];
            _items.RemoveAt(idx);
            _items.Insert(target, item);
            NotifyChanged(target);
        }

        private void MoveSelectedToTop()
        {
            int idx = _listBox.SelectedIndex;
            if (idx <= 0 || idx >= _items.Count) return;
            DockItemConfig item = _items[idx];
            _items.RemoveAt(idx);
            _items.Insert(0, item);
            NotifyChanged(0);
        }

        private void MoveSelectedToBottom()
        {
            int idx = _listBox.SelectedIndex;
            if (idx < 0 || idx >= _items.Count - 1) return;
            DockItemConfig item = _items[idx];
            _items.RemoveAt(idx);
            _items.Add(item);
            NotifyChanged(_items.Count - 1);
        }

        private void SortAlphabetically()
        {
            if (_items.Count <= 1) return;
            _items.Sort(delegate(DockItemConfig a, DockItemConfig b)
            {
                return StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayName, b.DisplayName);
            });
            NotifyChanged(0);
        }

        private void RemoveSelected()
        {
            int idx = _listBox.SelectedIndex;
            if (idx < 0 || idx >= _items.Count) return;
            DockItemConfig item = _items[idx];
            if (_onRemoveItem != null) _onRemoveItem(item);
            else _items.RemoveAt(idx);
            NotifyChanged(Math.Min(idx, _items.Count - 1));
        }

        private void OnListMouseDown(object sender, MouseButtonEventArgs e)
        {
            _dragStart = e.GetPosition(_listBox);
            _dragIndex = GetItemIndexAt(_dragStart);
        }

        private void OnListMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && _dragIndex >= 0 && _dragIndex < _items.Count)
            {
                MediaPoint cur = e.GetPosition(_listBox);
                if (Math.Abs(cur.Y - _dragStart.Y) > 6)
                {
                    int srcIdx = _dragIndex;
                    _dragIndex = -1;
                    DragDrop.DoDragDrop(_listBox, srcIdx, DragDropEffects.Move);
                }
            }
        }

        private void OnListDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(typeof(int)) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnListDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(typeof(int))) return;
            int srcIdx = (int)e.Data.GetData(typeof(int));
            int dstIdx = GetItemIndexAt(e.GetPosition(_listBox));
            if (dstIdx < 0) dstIdx = _items.Count - 1;
            if (srcIdx >= 0 && srcIdx < _items.Count && dstIdx >= 0 && dstIdx < _items.Count && srcIdx != dstIdx)
            {
                DockItemConfig item = _items[srcIdx];
                _items.RemoveAt(srcIdx);
                _items.Insert(dstIdx, item);
                NotifyChanged(dstIdx);
            }
            e.Handled = true;
        }

        private int GetItemIndexAt(MediaPoint pt)
        {
            DependencyObject hit = _listBox.InputHitTest(pt) as DependencyObject;
            while (hit != null && !(hit is ListBoxItem))
            {
                hit = VisualTreeHelper.GetParent(hit);
            }
            ListBoxItem lbi = hit as ListBoxItem;
            return (lbi != null) ? _listBox.ItemContainerGenerator.IndexFromContainer(lbi) : -1;
        }
    }
}
