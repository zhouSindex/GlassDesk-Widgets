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
        private int ShowDraftCloseConfirmDialog(int dirtyCount)
        {
            int result = 0;
            Window dlg = new Window
            {
                Title = L.T("set_close_draft_title"),
                Width = 430,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = BgWindow,
                Topmost = true,
                ShowInTaskbar = false
            };
            try { if (IsLoaded && IsVisible) dlg.Owner = this; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }

            StackPanel root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            root.Children.Add(new TextBlock
            {
                Text = L.T("set_close_draft_title"),
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                FontFamily = UiFont,
                Foreground = TextPrimary
            });
            root.Children.Add(new TextBlock
            {
                Text = L.F("set_close_draft_msg", dirtyCount),
                FontSize = 12.2,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 18)
            });

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button contBtn = CreateActionButton(L.T("set_close_draft_continue"), false, null);
            contBtn.IsCancel = true;
            contBtn.Margin = new Thickness(0, 0, 8, 0);
            contBtn.Click += delegate { result = 0; dlg.Close(); };

            Button discBtn = CreateActionButton(L.T("set_close_draft_discard"), false, null, true);
            discBtn.Margin = new Thickness(0, 0, 8, 0);
            discBtn.Click += delegate { result = 2; dlg.Close(); };

            Button applyBtn = CreateActionButton(L.T("set_btn_apply"), true, IconCheck);
            applyBtn.Click += delegate { result = 1; dlg.Close(); };

            btnRow.Children.Add(contBtn);
            btnRow.Children.Add(discBtn);
            btnRow.Children.Add(applyBtn);
            root.Children.Add(btnRow);

            dlg.PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Escape)
                {
                    result = 0;
                    dlg.Close();
                    ev.Handled = true;
                }
            };
            dlg.Content = root;
            dlg.ShowDialog();
            return result;
        }
    }
}
