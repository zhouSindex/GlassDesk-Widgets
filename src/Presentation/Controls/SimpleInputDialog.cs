using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    internal class SimpleInputDialog : Window
    {
        private TextBox _textBox;
        public string InputText { get; private set; }

        public SimpleInputDialog(string title, string prompt, string defaultValue)
        {
            Title = title;
            Width = 340;
            Height = 160;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush(MediaColor.FromRgb(248, 245, 255));

            StackPanel sp = new StackPanel { Margin = new Thickness(16) };
            sp.Children.Add(new TextBlock
            {
                Text = prompt,
                FontSize = 13,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 24, 72)),
                Margin = new Thickness(0, 0, 0, 8)
            });

            _textBox = new TextBox
            {
                Text = defaultValue ?? "",
                FontSize = 13,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 14)
            };
            sp.Children.Add(_textBox);

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button okBtn = new Button
            {
                Content = L.T("ok"),
                Width = 74,
                Height = 28,
                IsDefault = true,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(MediaColor.FromRgb(148, 108, 224)),
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0)
            };
            okBtn.Click += delegate
            {
                InputText = (_textBox.Text ?? "").Trim();
                DialogResult = true;
                Close();
            };

            Button cancelBtn = new Button { Content = L.T("cancel"), Width = 74, Height = 28, IsCancel = true };
            btnRow.Children.Add(okBtn);
            btnRow.Children.Add(cancelBtn);
            sp.Children.Add(btnRow);

            Content = sp;
            Loaded += delegate { _textBox.Focus(); _textBox.SelectAll(); };
        }
    }
}
