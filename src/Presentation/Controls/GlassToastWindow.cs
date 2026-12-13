using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    internal sealed class GlassToastWindow : Window
    {
        private readonly DispatcherTimer _timer;

        public GlassToastWindow(string message, string actionText, Action onAction, int durationMs)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            GlassTierSpec g4 = DesignTokens.GetGlassTier(GlassTier.G4Toast);
            UiPalette pal = DesignTokens.GetCurrentUiPalette();
            MediaColor bgCol = pal.IsDark
                ? MediaColor.FromArgb((byte)Math.Round(g4.TintOpacity * 255.0), 26, 26, 34)
                : MediaColor.FromArgb((byte)Math.Round(g4.TintOpacity * 255.0), 30, 30, 38);

            Border card = new Border
            {
                Background = DesignTokens.FrozenBrush(bgCol),
                CornerRadius = new CornerRadius(g4.CornerRadius),
                Padding = new Thickness(16, 10, 16, 10),
                MaxWidth = 460
            };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock tb = new TextBlock
            {
                Text = message,
                FontSize = DesignTokens.FontBody,
                FontFamily = L.GetUiFontFamily(),
                Foreground = MediaBrushes.White,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = string.IsNullOrEmpty(actionText) ? 420 : 320,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(tb);

            if (!string.IsNullOrEmpty(actionText) && onAction != null)
            {
                Button btn = new Button
                {
                    Content = actionText,
                    FontSize = DesignTokens.FontBody,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = L.GetUiFontFamily(),
                    Foreground = DesignTokens.FrozenBrush(DesignTokens.DarkPalette.AccentColor),
                    Background = MediaBrushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(12, 4, 4, 4),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center
                };
                btn.Click += delegate
                {
                    try { _timer.Stop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
                    try { onAction(); } catch (Exception ex) { AppLog.Swallow(ex, "UI.ToastAction"); }
                    try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
                };
                row.Children.Add(btn);
            }

            card.Child = row;
            Content = card;

            Loaded += delegate
            {
                try
                {
                    Rect wa = SystemParameters.WorkArea;
                    Left = wa.Left + (wa.Width - ActualWidth) * 0.5;
                    Top = wa.Bottom - ActualHeight - 28.0;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
            };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(1500, durationMs)) };
            _timer.Tick += delegate
            {
                _timer.Stop();
                try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesignTokens"); }
            };
            _timer.Start();
        }
    }
}
