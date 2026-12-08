using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// Sleek G2 frosted glass mini window picker anchored near the clicked Conveyor icon
    /// whenever an application has 2 or more open windows.
    /// </summary>
    public sealed class AppWindowPickerPopup : Window
    {
        private readonly Action<TrackedAppWindow> _onSelectWindow;
        private readonly Action _onNewInstance;
        private readonly Action _onMinimizeAll;
        private readonly UiPalette _pal;
        private bool _closing;

        public AppWindowPickerPopup(
            string appName,
            BitmapSource appIcon,
            List<TrackedAppWindow> windows,
            Rect anchorIconDip,
            Visual dpiReference,
            Action<TrackedAppWindow> onSelectWindow,
            Action onNewInstance,
            Action onMinimizeAll)
        {
            _onSelectWindow = onSelectWindow;
            _onNewInstance = onNewInstance;
            _onMinimizeAll = onMinimizeAll;
            _pal = DesignTokens.GetCurrentUiPalette();

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;

            int count = (windows != null) ? windows.Count : 0;
            int cols = Math.Max(1, Math.Min(3, count));
            double cardW = 176.0;
            double popupMaxW = cols * (cardW + 10.0) + 32.0;

            Color bgBase = _pal.SurfaceColor;
            Color glassBg = Color.FromArgb(_pal.IsHighContrast ? (byte)255 : (byte)238, bgBase.R, bgBase.G, bgBase.B);

            Border outer = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(glassBg),
                BorderBrush = _pal.Border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(10),
                MaxWidth = Math.Max(340.0, popupMaxW),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    Opacity = _pal.IsDark ? 0.52 : 0.24,
                    BlurRadius = 18,
                    ShadowDepth = 4
                }
            };

            StackPanel rootStack = new StackPanel { Orientation = Orientation.Vertical };

            // Header row: App icon + Title
            DockPanel header = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
            if (appIcon != null)
            {
                Image hdrIcon = new Image
                {
                    Source = appIcon,
                    Width = 18,
                    Height = 18,
                    Margin = new Thickness(0, 0, 7, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(hdrIcon, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(hdrIcon, Dock.Left);
                header.Children.Add(hdrIcon);
            }
            TextBlock hdrTitle = new TextBlock
            {
                Text = L.F("win_picker_title", appName ?? "", count),
                FontFamily = L.GetUiFontFamily(),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _pal.Text,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            header.Children.Add(hdrTitle);
            rootStack.Children.Add(header);

            // Window preview cards
            WrapPanel cardsWrap = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                MaxWidth = cols * (cardW + 10.0) + 2.0
            };

            if (windows != null)
            {
                int maxShown = Math.Min(windows.Count, 9);
                for (int i = 0; i < maxShown; i++)
                {
                    TrackedAppWindow w = windows[i];
                    cardsWrap.Children.Add(BuildWindowCard(w, appIcon, cardW));
                }
            }

            if (count > 6)
            {
                ScrollViewer sv = new ScrollViewer
                {
                    MaxHeight = 310,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = cardsWrap
                };
                rootStack.Children.Add(sv);
            }
            else
            {
                rootStack.Children.Add(cardsWrap);
            }

            // Divider
            rootStack.Children.Add(new Border
            {
                Height = 1,
                Background = _pal.Border,
                Margin = new Thickness(0, 8, 0, 8)
            });

            // Footer action buttons
            StackPanel actionsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Border newBtn = BuildActionPill(L.T("win_picker_new_instance"), true, delegate
            {
                CloseSafely();
                if (_onNewInstance != null) _onNewInstance();
            });
            newBtn.Margin = new Thickness(0, 0, 8, 0);
            actionsRow.Children.Add(newBtn);

            bool anyVisible = false;
            if (windows != null)
            {
                for (int i = 0; i < windows.Count; i++)
                {
                    if (!windows[i].IsMinimized) { anyVisible = true; break; }
                }
            }
            if (anyVisible)
            {
                Border minAllBtn = BuildActionPill(L.T("win_picker_min_all"), false, delegate
                {
                    CloseSafely();
                    if (_onMinimizeAll != null) _onMinimizeAll();
                });
                actionsRow.Children.Add(minAllBtn);
            }
            rootStack.Children.Add(actionsRow);

            // Shift+Click tip
            rootStack.Children.Add(new TextBlock
            {
                Text = L.T("win_picker_shift_tip"),
                FontFamily = L.GetUiFontFamily(),
                FontSize = 10.2,
                Foreground = _pal.TextSub,
                Margin = new Thickness(2, 6, 2, 0),
                TextWrapping = TextWrapping.Wrap
            });

            outer.Child = rootStack;
            Content = outer;

            Loaded += delegate
            {
                PositionNearIcon(anchorIconDip, dpiReference);
                try { Activate(); Focus(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowPicker"); }
            };
            Deactivated += delegate { CloseSafely(); };
            PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Escape)
                {
                    ev.Handled = true;
                    CloseSafely();
                }
            };
        }

        private Border BuildWindowCard(TrackedAppWindow win, BitmapSource appIcon, double cardW)
        {
            BitmapSource thumb = null;
            if (!win.IsMinimized)
            {
                Rect unusedPx;
                thumb = AppWindowTracker.CaptureWindowBitmap(win.Hwnd, 240, out unusedPx);
            }
            if (thumb == null)
            {
                thumb = AppWindowTracker.TryGetCachedWindowSnapshot(win.Hwnd);
            }
            if (thumb == null)
            {
                thumb = AppWindowTracker.CreateFallbackCardBitmap(appIcon, win.Title, 240, 148);
            }

            Border card = new Border
            {
                Width = cardW,
                CornerRadius = new CornerRadius(10),
                Background = win.IsForeground ? _pal.AccentSoft : _pal.SurfaceAlt,
                BorderBrush = win.IsForeground ? _pal.Accent : _pal.Border,
                BorderThickness = new Thickness(win.IsForeground ? 1.4 : 1.0),
                Padding = new Thickness(6),
                Margin = new Thickness(4),
                Cursor = Cursors.Hand
            };

            StackPanel sp = new StackPanel { Orientation = Orientation.Vertical };

            // Thumbnail frame
            Border thumbFrame = new Border
            {
                Height = 96,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.FromArgb(255, 22, 26, 36)),
                ClipToBounds = true
            };
            Grid thumbGrid = new Grid();
            Image thumbImg = new Image
            {
                Source = thumb,
                Stretch = Stretch.UniformToFill,
                Opacity = win.IsMinimized ? 0.72 : 1.0
            };
            RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
            thumbGrid.Children.Add(thumbImg);

            // Status tag badge overlay
            if (win.IsForeground || win.IsMinimized)
            {
                Border tag = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5, 1.5, 5, 1.5),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(5, 5, 0, 0),
                    Background = win.IsForeground
                        ? _pal.Accent
                        : new SolidColorBrush(Color.FromArgb(205, 30, 34, 46)),
                    Child = new TextBlock
                    {
                        Text = win.IsForeground ? L.T("win_picker_active_tag") : L.T("win_picker_minimized_tag"),
                        FontFamily = L.GetUiFontFamily(),
                        FontSize = 9.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = win.IsForeground ? _pal.OnAccent : Brushes.White
                    }
                };
                thumbGrid.Children.Add(tag);
            }

            thumbFrame.Child = thumbGrid;
            sp.Children.Add(thumbFrame);

            // Window title
            TextBlock titleLbl = new TextBlock
            {
                Text = string.IsNullOrEmpty(win.Title) ? (win.ProcessName ?? "") : win.Title,
                FontFamily = L.GetUiFontFamily(),
                FontSize = 11.0,
                FontWeight = win.IsForeground ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = _pal.Text,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 6, 2, 1),
                ToolTip = win.Title
            };
            sp.Children.Add(titleLbl);

            card.Child = sp;

            card.MouseEnter += delegate
            {
                card.Background = win.IsForeground ? _pal.AccentSoft : _pal.BgHover;
                card.BorderBrush = _pal.Accent;
            };
            card.MouseLeave += delegate
            {
                card.Background = win.IsForeground ? _pal.AccentSoft : _pal.SurfaceAlt;
                card.BorderBrush = win.IsForeground ? _pal.Accent : _pal.Border;
            };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                CloseSafely();
                if (_onSelectWindow != null) _onSelectWindow(win);
            };

            return card;
        }

        private Border BuildActionPill(string text, bool primary, Action onClick)
        {
            Border btn = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 5, 10, 5),
                Background = primary ? _pal.Accent : _pal.SurfaceAlt,
                BorderBrush = primary ? _pal.Accent : _pal.Border,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = L.GetUiFontFamily(),
                    FontSize = 11.2,
                    FontWeight = FontWeights.Medium,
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

        private void PositionNearIcon(Rect anchorIconDip, Visual dpiReference)
        {
            UpdateLayout();
            double w = ActualWidth > 1 ? ActualWidth : 340.0;
            double h = ActualHeight > 1 ? ActualHeight : 210.0;

            double centerX = anchorIconDip.Left + anchorIconDip.Width * 0.5;
            double targetLeft = centerX - w * 0.5;

            // Place cleanly below Conveyor if Conveyor is in upper half of work area; else above it!
            Rect wa = NativeMethods.GetPrimaryWorkAreaDip(dpiReference);
            List<Rect> areas = NativeMethods.GetAllScreenWorkAreasDip(dpiReference);
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].Contains(new Point(centerX, anchorIconDip.Top + anchorIconDip.Height * 0.5)))
                {
                    wa = areas[i];
                    break;
                }
            }

            bool placeBelow = (anchorIconDip.Top + anchorIconDip.Height * 0.5) < (wa.Top + wa.Height * 0.55);
            double targetTop = placeBelow
                ? (anchorIconDip.Bottom + 4.0)
                : (anchorIconDip.Top - h - 4.0);

            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(targetLeft, targetTop, w, h, dpiReference, Math.Min(w, h));
            Left = clamped.Left;
            Top = clamped.Top;
        }

        public void CloseSafely()
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowPicker"); }
        }
    }
}
