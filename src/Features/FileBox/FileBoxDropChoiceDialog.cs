using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;

namespace GlassDesk
{
    // Compact 3-way drop choice dialog so users never accidentally move real documents into FileBox!
    public sealed class FileBoxDropChoiceDialog : Window
    {
        public string ChosenAction { get; private set; } // "" (cancel) | "move" | "copy" | "shortcut"
        public bool RememberChoice { get; private set; }

        private CheckBox _rememberCb;

        public FileBoxDropChoiceDialog(string[] droppedPaths, string targetFolder)
        {
            ChosenAction = "";
            RememberChoice = false;
            int count = (droppedPaths != null) ? droppedPaths.Length : 0;

            Title = L.T("box_drop_dlg_title");
            Width = 456;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = SafetyUiFactory.BgWindow;

            StackPanel root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            root.Children.Add(new TextBlock
            {
                Text = L.F("box_drop_dlg_h1", count),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextPrimary
            });
            root.Children.Add(new TextBlock
            {
                Text = L.T("box_drop_dlg_note"),
                FontSize = 11.8,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 12)
            });

            // Sample filenames + exact target directory card
            Border infoCard = new Border
            {
                Background = SafetyUiFactory.CardBg,
                BorderBrush = SafetyUiFactory.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel infoStack = new StackPanel();
            if (count > 0)
            {
                StringBuilder sample = new StringBuilder();
                int show = Math.Min(3, count);
                for (int i = 0; i < show; i++)
                {
                    if (i > 0) sample.Append(" · ");
                    sample.Append(Path.GetFileName((droppedPaths[i] ?? "").TrimEnd('\\', '/')));
                }
                if (count > show) sample.Append(" ...");
                infoStack.Children.Add(new TextBlock
                {
                    Text = sample.ToString(),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = SafetyUiFactory.UiFont,
                    Foreground = SafetyUiFactory.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            infoStack.Children.Add(new TextBlock
            {
                Text = L.F("box_drop_target_fmt", targetFolder ?? ""),
                FontSize = 11.2,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            infoCard.Child = infoStack;
            root.Children.Add(infoCard);

            // 3 prominent action buttons
            Grid btnGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bCopy = SafetyUiFactory.MakeRoundedButton(L.T("box_drop_btn_copy"), SafetyUiFactory.Accent, MediaBrushes.White, null, 36, 8, delegate { Pick("copy"); });
            Button bMove = SafetyUiFactory.MakeRoundedButton(L.T("box_drop_btn_move"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 36, 8, delegate { Pick("move"); });
            Button bLink = SafetyUiFactory.MakeRoundedButton(L.T("box_drop_btn_link"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 36, 8, delegate { Pick("shortcut"); });
            bCopy.IsDefault = true;
            Grid.SetColumn(bCopy, 0);
            Grid.SetColumn(bMove, 2);
            Grid.SetColumn(bLink, 4);
            btnGrid.Children.Add(bCopy);
            btnGrid.Children.Add(bMove);
            btnGrid.Children.Add(bLink);
            root.Children.Add(btnGrid);

            Grid foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _rememberCb = new CheckBox
            {
                Content = L.T("box_drop_remember_cb"),
                FontSize = 11.2,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Button bCancel = SafetyUiFactory.MakeRoundedButton(L.T("btn_cancel"), SafetyUiFactory.CardBg, SafetyUiFactory.TextSecondary, SafetyUiFactory.CardBorder, 28, 14, delegate
            {
                ChosenAction = "";
                DialogResult = false;
                Close();
            });
            bCancel.IsCancel = true;
            Grid.SetColumn(_rememberCb, 0);
            Grid.SetColumn(bCancel, 1);
            foot.Children.Add(_rememberCb);
            foot.Children.Add(bCancel);
            root.Children.Add(foot);

            Content = root;
        }

        private void Pick(string action)
        {
            ChosenAction = action;
            RememberChoice = (_rememberCb != null && _rememberCb.IsChecked == true);
            DialogResult = true;
            Close();
        }
    }
}
