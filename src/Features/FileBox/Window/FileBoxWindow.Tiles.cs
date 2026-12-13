using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private sealed class TileParts
        {
            internal MediaImage Icon;
            internal TextBlock Label;
        }

        private UIElement CreateTileVisual(StoredEntry entry, MediaBrush labelFg, int folderVariant)
        {
            bool isStarry = StarryThemeRenderer.IsStarryActive();
            bool isStarryDay = isStarry && StarryThemeRenderer.IsCurrentDay();
            bool isOcean = OceanTheme.Active;
            bool useGlassFolder = (isStarry || isOcean) && entry.IsDirectory;

            Border tile = new Border
            {
                Height = 92,
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ClipToBounds = false,
                Cursor = Cursors.Hand,
                ToolTip = entry.IsDirectory
                    ? L.F("box_tile_tip_dir", entry.Name, entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm"))
                    : L.F("box_tile_tip_file", entry.Name, FormatFileSize(entry.FileSize), entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm"))
            };

            Grid tileHost = new Grid { ClipToBounds = false };
            StarryHoverOverlayElement starryHover = new StarryHoverOverlayElement
            {
                Margin = new Thickness(1, 1, 1, 2)
            };
            tileHost.Children.Add(starryHover);

            BtthHoverRingElement btthHover = new BtthHoverRingElement
            {
                Margin = new Thickness(1, 1, 1, 2)
            };
            tileHost.Children.Add(btthHover);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 4, 3, 2)
            };

            ImageSource restIcon = useGlassFolder
                ? (isOcean ? (ImageSource)OceanTheme.Folder(false) : StarryThemeRenderer.GetStarryFolderIcon(isStarryDay, folderVariant, false))
                : null;
            MediaImage img = new MediaImage
            {
                Width = useGlassFolder ? 48 : 44,
                Height = useGlassFolder ? 48 : 44,
                Margin = useGlassFolder ? new Thickness(0, 0, 0, 2) : new Thickness(0, 2, 0, 4),
                Source = restIcon,
                RenderTransformOrigin = new MediaPoint(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ScaleTransform scale = new ScaleTransform(1.0, 1.0);
            img.RenderTransform = scale;
            sp.Children.Add(img);

            TextBlock lbl = new TextBlock
            {
                Text = entry.Name,
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily(),
                Foreground = labelFg,
                Effect = ThemeEngine.Resolve(ActiveTheme).TextShadowEffect,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 80,
                MaxHeight = 30,
                LineHeight = 14.5,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            tile.Tag = new TileParts { Label = lbl, Icon = img };
            TextStyles.Role(lbl, 1);
            lbl.ToolTip = lbl.Text;
            sp.Children.Add(lbl);
            tileHost.Children.Add(sp);
            tile.Child = tileHost;

            if (string.Equals(_selectedPath, entry.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                ApplySelectedVisual(tile, true);
                _selectedTileBorder = tile;
            }

            tile.MouseEnter += delegate
            {
                AnimateScale(scale, 1.12, 130);
                if (FestivalEngine.IsBtthActive())
                {
                    starryHover.SetState(false, false, false);
                    FestivalSettings fset = FestivalEngine.EffectiveSettings;
                    btthHover.SetActive(true, fset != null && fset.ReducedFlashMode);
                    if (_selectedTileBorder != tile)
                    {
                        tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                        tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                    }
                }
                else if (StarryThemeRenderer.IsStarryActive() || OceanTheme.Active)
                {
                    btthHover.SetActive(false, false);
                    bool curDay = StarryThemeRenderer.IsCurrentDay();
                    if (useGlassFolder) img.Source = isOcean ? (ImageSource)OceanTheme.Folder(true) : StarryThemeRenderer.GetStarryFolderIcon(curDay, folderVariant, true);
                    starryHover.SetState(true, curDay, entry.IsDirectory);
                    if (_selectedTileBorder != tile)
                    {
                        tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                        tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                    }
                }
                else if (_selectedTileBorder != tile)
                {
                    btthHover.SetActive(false, false);
                    tile.Background = new SolidColorBrush(MediaColor.FromArgb(72, 255, 255, 255));
                    tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(120, 255, 255, 255));
                }
            };

            tile.MouseLeave += delegate
            {
                AnimateScale(scale, 1.0, 150);
                btthHover.SetActive(false, false);
                starryHover.SetState(false, false, false);
                if (useGlassFolder) img.Source = restIcon;
                if (_selectedTileBorder != tile)
                {
                    tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                    tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                }
            };

            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                SelectTile(tile, entry.FullPath);
                if (FestivalEngine.IsBtthActive()) btthHover.TriggerClickBurst();
                if (ev.ClickCount == 2)
                {
                    _isPotentialDragOut = false;
                    OpenEntry(entry);
                    ev.Handled = true;
                    return;
                }
                _dragStartPoint = ev.GetPosition(this);
                _isPotentialDragOut = true;
                _dragOutEntry = entry;
                ev.Handled = true;
            };

            tile.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_isPotentialDragOut && ev.LeftButton == MouseButtonState.Pressed && _dragOutEntry == entry)
                {
                    MediaPoint cur = ev.GetPosition(this);
                    if (Math.Abs(cur.X - _dragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(cur.Y - _dragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
                    {
                        _isPotentialDragOut = false;
                        _isDraggingOut = true;
                        try
                        {
                            DataObject dobj = new DataObject(DataFormats.FileDrop, new string[] { entry.FullPath });
                            DragDrop.DoDragDrop(tile, dobj, DragDropEffects.Copy | DragDropEffects.Move);
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
                        finally
                        {
                            _isDraggingOut = false;
                        }
                    }
                }
            };

            tile.MouseLeftButtonUp += delegate
            {
                _isPotentialDragOut = false;
                _dragOutEntry = null;
            };

            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                SelectTile(tile, entry.FullPath);
                ev.Handled = true;
                ShowContextMenu(entry);
            };

            return tile;
        }

        private void SelectTile(Border tile, string fullPath)
        {
            if (_selectedTileBorder != null && _selectedTileBorder != tile)
            {
                ApplySelectedVisual(_selectedTileBorder, false);
            }
            _selectedTileBorder = tile;
            _selectedPath = fullPath;
            ApplySelectedVisual(tile, true);
        }

        private void ApplySelectedVisual(Border tile, bool selected)
        {
            if (selected)
            {
                tile.Background = new SolidColorBrush(MediaColor.FromArgb(105, 255, 255, 255));
                tile.BorderBrush = _currentAccentBrush ?? new SolidColorBrush(MediaColor.FromArgb(185, 168, 126, 240));
            }
            else
            {
                tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
            }
        }

        private void AnimateScale(ScaleTransform transform, double target, int durationMs)
        {
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedBoxEaseOut };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedBoxEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(ax);
            RenderPerformance.ApplyAnimationFrameRate(ay);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
        }
    }
}
