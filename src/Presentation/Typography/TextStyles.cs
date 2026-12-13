using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GlassDesk
{
    internal static class TextStyles
    {
        private class Original
        {
            public FontFamily Family;
            public double Size;
            public FontWeight Weight;
            public double Line;
            public TextWrapping Wrap;
        }

        private static readonly DependencyProperty RoleProperty = DependencyProperty.RegisterAttached("TextRole",
            typeof(int), typeof(TextStyles), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.Inherits));
        private static readonly DependencyProperty OriginalProperty = DependencyProperty.RegisterAttached("Original",
            typeof(Original), typeof(TextStyles));
        private static bool installed;
        private static TypographySettings current = new TypographySettings();
        private static readonly Dictionary<string, FontFamily> families = new Dictionary<string, FontFamily>();
        private static int revision;
        internal static void Role(DependencyObject obj, int role) { obj.SetValue(RoleProperty, role); }
        internal static bool Available(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            // Only simple installed family names. Do not allow font file URIs.
            if (name.Length > 128 || name.IndexOfAny(new[] { ':', '/', '\\', '#', ',', '\0' }) >= 0) return false;
            try
            {
                var family = new FontFamily(name);
                foreach (var face in family.GetTypefaces())
                {
                    GlyphTypeface glyph;
                    if (!face.TryGetGlyphTypeface(out glyph)) continue;
                    foreach (var value in glyph.FamilyNames.Values)
                        if (string.Equals(value, name, StringComparison.OrdinalIgnoreCase)) return true;
                    foreach (var value in glyph.Win32FamilyNames.Values)
                        if (string.Equals(value, name, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception ex) { AppLog.Swallow(ex, "Font.Resolve"); }
            return false;
        }

        internal static FontFamily Resolve(FontChoice choice, int role)
        {
            var fallback = L.GetFontFamilyFor(L.CurrentLanguage);
            if (string.IsNullOrEmpty(choice.Family)) return fallback;
            string key = revision + "|" + L.CurrentLanguage + "|" + role + "|" + choice.Family;
            FontFamily family;
            if (families.TryGetValue(key, out family)) return family;
            family = Available(choice.Family) ? new FontFamily(choice.Family + ", " + fallback.Source) : fallback;
            families[key] = family;
            return family;
        }

        internal static bool MissingFont
        {
            get
            {
                for (int role = 0; role < 3; role++)
                {
                    var choice = current.For(role);
                    if (!string.IsNullOrEmpty(choice.Family) && Resolve(choice, role) == L.GetFontFamilyFor(L.CurrentLanguage))
                        return true;
                }
                return false;
            }
        }

        internal static void Activate(TypographySettings settings)
        {
            if (!installed)
            {
                installed = true;
                RoutedEventHandler handler = delegate(object sender, RoutedEventArgs e) { Apply((FrameworkElement)sender); };
                EventManager.RegisterClassHandler(typeof(TextBlock), FrameworkElement.LoadedEvent, handler);
                EventManager.RegisterClassHandler(typeof(TextBox), FrameworkElement.LoadedEvent, handler);
                EventManager.RegisterClassHandler(typeof(PasswordBox), FrameworkElement.LoadedEvent, handler);
            }
            current = (settings ?? new TypographySettings()).Copy();
            revision++;
            families.Clear();
            if (Application.Current != null)
                foreach (Window window in Application.Current.Windows) Refresh(window);
        }

        private static void Refresh(DependencyObject obj)
        {
            if (obj is TextBlock || obj is TextBox || obj is PasswordBox) Apply((FrameworkElement)obj);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(obj); i++) Refresh(VisualTreeHelper.GetChild(obj, i));
        }

        internal static void BaseSize(TextBlock text, double size)
        {
            var original = text.GetValue(OriginalProperty) as Original;
            if (original != null) original.Size = size;
            text.FontSize = size;
            Apply(text);
        }

        internal static void Apply(FrameworkElement element)
        {
            int role = (int)element.GetValue(RoleProperty);
            if (role < 0) return;
            var text = element as TextBlock;
            var choice = current.For(role);
            var original = element.GetValue(OriginalProperty) as Original;
            bool plain = choice.Scale == 100 && choice.Weight == 400 && string.IsNullOrEmpty(choice.Family);
            if (original == null && plain) return;
            if (original == null)
            {
                var family = (FontFamily)element.GetValue(TextBlock.FontFamilyProperty);
                string spec = family.Source ?? "";
                if (spec.StartsWith("Consolas", StringComparison.OrdinalIgnoreCase) ||
                    spec.IndexOf("Mono", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    spec.Contains("Symbol") || spec.Contains("MDL2") || spec.Contains("Emoji") ||
                    spec.Contains("Wingdings") || spec.Contains("Fluent Icons")) return;
                original = new Original { Family = family, Size = (double)element.GetValue(TextBlock.FontSizeProperty),
                    Weight = (FontWeight)element.GetValue(TextBlock.FontWeightProperty) };
                if (text != null) { original.Wrap = text.TextWrapping; original.Line = text.LineHeight; }
                element.SetValue(OriginalProperty, original);
            }
            var font = plain ? original.Family : Resolve(choice, role);
            double target = original.Size * choice.Scale / 100.0;
            double line = Math.Ceiling(target * Math.Max(1.16, font.LineSpacing));
            if (text != null && role == 1)
            {
                if (!double.IsNaN(original.Line))
                {
                    text.LineHeight = plain ? original.Line : line;
                    text.TextWrapping = !plain && 2 * line > text.MaxHeight ? TextWrapping.NoWrap : original.Wrap;
                }
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                if (text.ToolTip == null) text.ToolTip = text.Text;
            }
            element.SetCurrentValue(TextBlock.FontFamilyProperty, font);
            element.SetCurrentValue(TextBlock.FontSizeProperty, target);
            element.SetCurrentValue(TextBlock.FontWeightProperty, plain ? original.Weight : FontWeight.FromOpenTypeWeight(choice.Weight));
        }
    }
}
