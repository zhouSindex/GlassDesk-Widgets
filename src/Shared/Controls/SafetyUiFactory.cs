using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    internal static class SafetyUiFactory
    {
        public static readonly MediaFontFamily UiFont = new MediaFontFamily("Microsoft YaHei UI");
        public static readonly SolidColorBrush BgWindow = new SolidColorBrush(MediaColor.FromRgb(248, 246, 253));
        public static readonly SolidColorBrush CardBg = new SolidColorBrush(MediaColor.FromRgb(255, 255, 255));
        public static readonly SolidColorBrush CardBorder = new SolidColorBrush(MediaColor.FromRgb(226, 218, 244));
        public static readonly SolidColorBrush Accent = new SolidColorBrush(MediaColor.FromRgb(126, 86, 216));
        public static readonly SolidColorBrush Danger = new SolidColorBrush(MediaColor.FromRgb(204, 62, 74));
        public static readonly SolidColorBrush TextPrimary = new SolidColorBrush(MediaColor.FromRgb(34, 24, 58));
        public static readonly SolidColorBrush TextSecondary = new SolidColorBrush(MediaColor.FromRgb(104, 92, 132));
        public static readonly SolidColorBrush WarnBg = new SolidColorBrush(MediaColor.FromRgb(255, 246, 224));
        public static readonly SolidColorBrush WarnBorder = new SolidColorBrush(MediaColor.FromRgb(236, 186, 84));
        public static readonly SolidColorBrush WarnText = new SolidColorBrush(MediaColor.FromRgb(128, 78, 12));
        public static readonly SolidColorBrush OkBg = new SolidColorBrush(MediaColor.FromRgb(232, 248, 238));
        public static readonly SolidColorBrush OkText = new SolidColorBrush(MediaColor.FromRgb(28, 124, 68));
        public static readonly SolidColorBrush ErrBg = new SolidColorBrush(MediaColor.FromRgb(254, 234, 236));
        public static readonly SolidColorBrush ErrText = new SolidColorBrush(MediaColor.FromRgb(178, 38, 52));

        public static Button MakeRoundedButton(string text, SolidColorBrush bg, SolidColorBrush fg, SolidColorBrush border, double height, double padX, RoutedEventHandler onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Height = height,
                Padding = new Thickness(padX, 0, padX, 0),
                FontSize = 12.5,
                FontWeight = (bg == Accent || bg == Danger) ? FontWeights.SemiBold : FontWeights.Normal,
                FontFamily = UiFont,
                Background = bg,
                Foreground = fg,
                BorderBrush = border ?? bg,
                BorderThickness = new Thickness(border != null ? 1 : 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            if (onClick != null) btn.Click += onClick;
            return btn;
        }
    }
}
