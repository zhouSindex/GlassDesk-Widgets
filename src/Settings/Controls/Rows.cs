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
        private TextBlock Txt(string s, double size, MediaBrush fg, int maxLines)
        {
            string safe = s ?? "";
            double lh = Math.Ceiling(size * 1.4);
            TextBlock tb = new TextBlock
            {
                Text = safe,
                FontSize = size,
                FontFamily = UiFont,
                Foreground = fg,
                TextWrapping = (maxLines > 1) ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineHeight = lh,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                MaxHeight = 1 + lh * Math.Max(1, maxLines)
            };
            if (!string.IsNullOrEmpty(safe)) tb.ToolTip = safe;
            return tb;
        }

        private static ControlTemplate BareTemplate(Type targetType)
        {
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, MediaBrushes.Transparent);
            bd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            ControlTemplate tpl = new ControlTemplate(targetType) { VisualTree = bd };
            tpl.Seal();
            return tpl;
        }

        private void AttachWheelPassThrough(UIElement element)
        {
            if (element == null) return;
            element.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (_contentScroll == null) return;
                e.Handled = true;
                _contentScroll.ScrollToVerticalOffset(_contentScroll.VerticalOffset - e.Delta * 0.45);
            };
        }

        private StackPanel AddCard(string title)
        {
            return AddCard(title, null, false);
        }

        private StackPanel AddCard(string title, string subtitle, bool isDanger = false)
        {
            var card = new Border {
                Background = isDanger ? DangerSoftBrush : BgCard,
                BorderBrush = isDanger ? DangerBorderBrush : BorderSubtle,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15),
                Padding = new Thickness(21,17,21,14), Margin = new Thickness(0,0,0,15)
            };
            IndexRow(title,card);
            var root = new StackPanel();
            var header = AddHeading(title,subtitle,isDanger);
            root.Children.Add(header);
            var body = new StackPanel { Margin = new Thickness(0,11,0,0) };
            root.Children.Add(body);
            card.Child = root;
            _contentHost.Children.Add(card);
            return body;
        }

        private StackPanel AddHeading(string title,string subtitle,bool danger)
        {
            var heading = new StackPanel();
            var label = Txt(title,16,danger ? DangerBrush : TextPrimary,3);
            label.FontWeight = FontWeights.SemiBold;
            heading.Children.Add(label);
            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var sub = Txt(subtitle,12.5,TextSecondary,4);
                sub.Margin = new Thickness(0,3,0,0);
                heading.Children.Add(sub);
            }
            return heading;
        }

        private Button AddActionRow(StackPanel parent, string label, string desc, string btnText, bool primary, bool danger, string iconPath, Action onClick)
        {
            if (string.Equals(label,btnText,StringComparison.Ordinal))
            {
                var panel = new DockPanel { Margin = new Thickness(10,8,11,8), MinHeight = 27 };
                var icon = CreateLinearIcon(iconPath ?? IconNext, danger ? DangerBrush : AccentBrush, 16);
                icon.Margin = new Thickness(0,0,13,0);
                panel.Children.Add(icon);
                var arrow = CreateLinearIcon(IconNext, danger ? DangerBrush : TextSecondary, 11);
                DockPanel.SetDock(arrow,Dock.Right);
                panel.Children.Add(arrow);
                var info = AddHeading(label,desc,danger);
                ((TextBlock)info.Children[0]).FontSize = 14;
                info.VerticalAlignment = VerticalAlignment.Center;
                info.Margin = new Thickness(0,0,12,0);
                panel.Children.Add(info);
                var surface = new Border {
                    CornerRadius = new CornerRadius(8), Child = panel, Background = MediaBrushes.Transparent,
                    BorderThickness = new Thickness(1), BorderBrush = MediaBrushes.Transparent
                };
                var link = new Button { Content = surface, Template = BareTemplate(typeof(Button)),
                    Margin = new Thickness(-8,0,-8,0), Cursor = Cursors.Hand };
                AutomationProperties.SetName(link,label);
                link.MouseEnter += delegate { surface.Background = danger ? DangerSoftBrush : BgHoverBrush; };
                link.MouseLeave += delegate { surface.Background = MediaBrushes.Transparent; };
                link.GotKeyboardFocus += delegate { surface.BorderBrush = AccentBrush; };
                link.LostKeyboardFocus += delegate { surface.BorderBrush = MediaBrushes.Transparent; };
                if (onClick != null) link.Click += delegate { onClick(); };
                link.IsEnabledChanged += delegate { panel.Opacity = link.IsEnabled ? 1 : .52; };
                IndexRow(label,link);
                parent.Children.Add(link);
                return link;
            }
            Grid row = new Grid
            {
                MinHeight = string.IsNullOrEmpty(desc) ? DesignTokens.RowSm : DesignTokens.RowMd,
                Margin = new Thickness(0, 2, 0, DesignTokens.Space2)
            };
            IndexRow(label,row);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, DesignTokens.Space3, 0) };
            TextBlock lbl = Txt(label, DesignTokens.FontLabel, TextPrimary, 2);
            lbl.FontWeight = FontWeights.Medium;
            left.Children.Add(lbl);
            if (!string.IsNullOrEmpty(desc))
            {
                TextBlock d = Txt(desc, 12.5, TextSecondary, 5);
                d.Margin = new Thickness(0, 2, 0, 0);
                left.Children.Add(d);
            }
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            Button btn = CreateActionButton(btnText, primary, iconPath, danger);
            btn.VerticalAlignment = VerticalAlignment.Center;
            btn.MinWidth = 88;
            if (onClick != null) btn.Click += delegate { onClick(); };
            Grid.SetColumn(btn, 1);
            row.Children.Add(btn);
            parent.Children.Add(row);
            return btn;
        }

        private ToggleButton AddToggleRow(StackPanel parent, string label, string desc, bool initial, Action<bool> onChanged)
        {
            Border focusWrap = new Border
            {
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                BorderBrush = MediaBrushes.Transparent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 4, 6, 4),
                SnapsToDevicePixels = true
            };

            Grid row = new Grid { MinHeight = string.IsNullOrEmpty(desc) ? DesignTokens.RowSm : DesignTokens.RowMd };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, DesignTokens.Space3, 0) };
            TextBlock lbl = Txt(label, DesignTokens.FontLabel, TextPrimary, 2);
            lbl.FontWeight = FontWeights.Medium;
            left.Children.Add(lbl);
            if (!string.IsNullOrEmpty(desc))
            {
                TextBlock d = Txt(desc, 12.5, TextSecondary, 5);
                d.Margin = new Thickness(0, 2, 0, 0);
                left.Children.Add(d);
            }
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            Border track = new Border
            {
                Width = 40, Height = 22, CornerRadius = new CornerRadius(12),
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            Border thumb = new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(9),
                Background = OnAccentBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0)
            };
            track.Child = thumb;
            Grid.SetColumn(track, 1);
            row.Children.Add(track);
            focusWrap.Child = row;

            ToggleButton tb = new ToggleButton
            {
                Content = focusWrap,
                IsChecked = initial,
                Cursor = Cursors.Hand,
                Template = BareTemplate(typeof(ToggleButton)),
                FocusVisualStyle = null,
                Margin = new Thickness(-8,0,-8,0)
            };
            IndexRow(label,tb);
            AutomationProperties.SetName(tb, label);
            if (!string.IsNullOrEmpty(desc)) AutomationProperties.SetHelpText(tb,desc);

            Action paint = delegate
            {
                bool on = (tb.IsChecked == true);
                track.Background = on ? AccentBrush : ToggleOffBg;
                focusWrap.Background = tb.IsEnabled && tb.IsMouseOver ? BgHoverBrush : MediaBrushes.Transparent;
                thumb.Background = on ? OnAccentBrush : MediaBrushes.White;
                thumb.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                row.Opacity = tb.IsEnabled ? 1.0 : 0.45;
            };
            tb.Checked += delegate { paint(); if (onChanged != null) onChanged(true); };
            tb.Unchecked += delegate { paint(); if (onChanged != null) onChanged(false); };
            tb.MouseEnter += delegate { paint(); };
            tb.MouseLeave += delegate { paint(); };
            tb.IsEnabledChanged += delegate { paint(); };
            tb.GotKeyboardFocus += delegate { focusWrap.BorderBrush = AccentBrush; };
            tb.LostKeyboardFocus += delegate { focusWrap.BorderBrush = MediaBrushes.Transparent; };
            paint();
            parent.Children.Add(tb);
            return tb;
        }

        private static ControlTemplate GetRoundedButtonTemplate()
        {
            if (_roundedBtnTemplate != null) return _roundedBtnTemplate;
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(DesignTokens.RadiusInput));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            tpl.Seal();
            _roundedBtnTemplate = tpl;
            return tpl;
        }

        private static void SetActionButtonLabel(Button btn, string text)
        {
            if (btn == null) return;
            AutomationProperties.SetName(btn, text ?? "");
            TextBlock tb = btn.Tag as TextBlock;
            if (tb != null) { tb.Text = text; tb.ToolTip = text; }
            else btn.Content = text;
        }

        private Button CreateActionButton(string text, bool primary, string iconPath, bool danger = false)
        {
            MediaBrush restBg = primary ? AccentBrush : (danger ? DangerSoftBrush : BgCard);
            MediaBrush hoverBg = primary ? AccentHoverBrush : (danger ? DangerBorderBrush : SecondaryHoverBrush);
            MediaBrush fg = primary ? OnAccentBrush : (danger ? DangerBrush : TextPrimary);
            MediaBrush restBorder = primary ? AccentBrush : (danger ? DangerBorderBrush : BorderSubtle);
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(iconPath))
            {
                System.Windows.Shapes.Path ic = CreateLinearIcon(iconPath, fg, 14.0);
                ic.Margin = new Thickness(0, 0, 6, 0);
                content.Children.Add(ic);
            }
            TextBlock lbl = Txt(text, DesignTokens.FontBody, fg, 1);
            lbl.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal;
            lbl.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(lbl);

            Button btn = new Button
            {
                Content = content,
                Tag = lbl,
                Template = GetRoundedButtonTemplate(),
                Padding = new Thickness(13, 7, 13, 7),
                MinWidth = 88,
                Background = restBg,
                Foreground = fg,
                BorderBrush = restBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            AutomationProperties.SetName(btn, text ?? "");
            btn.MouseEnter += delegate { if (btn.IsEnabled) btn.Background = hoverBg; };
            btn.MouseLeave += delegate { btn.Background = restBg; };
            btn.GotKeyboardFocus += delegate { btn.BorderBrush = AccentBrush; btn.BorderThickness = new Thickness(2); };
            btn.LostKeyboardFocus += delegate { btn.BorderBrush = restBorder; btn.BorderThickness = new Thickness(1); };
            return btn;
        }
    }
}
