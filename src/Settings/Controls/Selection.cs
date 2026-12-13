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
        private Panel AddPillGroupRow(StackPanel parent, string label, string[] options, int selectedIdx, Action<int> onSelected)
        {
            StackPanel block = new StackPanel { Margin = new Thickness(0, DesignTokens.Space1, 0, DesignTokens.Space3) };
            TextBlock lbl = Txt(label, DesignTokens.FontBody, TextPrimary, 2);
            lbl.FontWeight = FontWeights.Medium;
            lbl.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);
            block.Children.Add(lbl);

            Panel host = new WrapPanel();
            host.Focusable = true;
            host.FocusVisualStyle = null;
            host.Background = MediaBrushes.Transparent;
            AutomationProperties.SetName(host, label);

            Border focusFrame = new Border
            {
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                BorderBrush = MediaBrushes.Transparent,
                BorderThickness = new Thickness(2),
                Padding = new Thickness(2)
            };

            Border[] pills = new Border[options.Length];
            TextBlock[] texts = new TextBlock[options.Length];
            int cur = Math.Max(0, Math.Min(options.Length - 1, selectedIdx));

            Action<int, bool> select = delegate(int to, bool notify)
            {
                if (to < 0 || to >= pills.Length) return;
                cur = to;
                for (int k = 0; k < pills.Length; k++)
                {
                    bool sel = (k == cur);
                    pills[k].Background = sel ? AccentSoftBg : BgWindow;
                    pills[k].BorderBrush = sel ? AccentBrush : MediaBrushes.Transparent;
                    texts[k].Foreground = sel ? AccentBrush : TextPrimary;
                }
                if (notify)
                {
                    pills[cur].BringIntoView();
                    if (onSelected != null) onSelected(cur);
                }
            };

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                Border b = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space1),
                    MaxWidth = 200,
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1),
                    SnapsToDevicePixels = true
                };
                // Constant FontWeight avoids WrapPanel reflow jitter when selection changes!
                TextBlock t = Txt(options[i], DesignTokens.FontBody, TextPrimary, 3);
                b.Child = t;
                b.MouseEnter += delegate { if (cur != idx) b.Background = BgHoverBrush; };
                b.MouseLeave += delegate { if (cur != idx) b.Background = BgWindow; };
                b.MouseLeftButtonUp += delegate { host.Focus(); select(idx, true); };
                pills[i] = b;
                texts[i] = t;
                host.Children.Add(b);
            }

            host.GotKeyboardFocus += delegate { focusFrame.BorderBrush = AccentBrush; };
            host.LostKeyboardFocus += delegate { focusFrame.BorderBrush = MediaBrushes.Transparent; };
            host.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                int n = pills.Length;
                if (n == 0) return;
                int to = (e.Key == Key.Right) ? ((cur + 1) % n)
                    : (e.Key == Key.Left) ? ((cur + n - 1) % n)
                    : (e.Key == Key.Home) ? 0
                    : (e.Key == Key.End) ? (n - 1) : -1;
                if (to >= 0)
                {
                    select(to, true);
                    e.Handled = true;
                }
            };
            host.IsEnabledChanged += delegate { host.Opacity = host.IsEnabled ? 1.0 : 0.45; };

            select(cur, false);
            focusFrame.Child = host;
            block.Children.Add(focusFrame);
            IndexRow(label,host);
            parent.Children.Add(block);
            return host;
        }
    }
}
