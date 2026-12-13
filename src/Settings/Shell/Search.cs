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
        private sealed class Anchor
        {
            internal string Label;
            internal FrameworkElement Element;
        }

        private readonly List<Anchor> _anchors = new List<Anchor>();
        private TextBox _search;
        private TextBlock _searchHint;
        private Button _clear;
        private StackPanel _results;
        private ScrollViewer _resultView;
        private bool Searching { get { return _search != null && !string.IsNullOrWhiteSpace(_search.Text); } }

        private FrameworkElement CreateSearchBox()
        {
            var frame = new Border {
                BorderBrush = BorderSubtle, BorderThickness = new Thickness(1), Background = BgCard,
                CornerRadius = new CornerRadius(9), Padding = new Thickness(10,0,7,0),
                Margin = new Thickness(1,0,1,0), Height = 37
            };
            var bar = new DockPanel();
            frame.Child = bar;
            var glass = CreateLinearIcon(IconFind,TextSecondary,14);
            glass.Margin = new Thickness(0,0,7,0);
            bar.Children.Add(glass);
            var shortcut = Txt("Ctrl K",10.5,TextSecondary,1);
            shortcut.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(shortcut,Dock.Right);
            bar.Children.Add(shortcut);
            _clear = new Button {
                Visibility = Visibility.Collapsed, Content = CreateLinearIcon(IconClose,TextSecondary,12),
                Template = BareTemplate(typeof(Button)), Width = 22, Height = 24, Cursor = Cursors.Hand
            };
            _clear.Click += delegate { ClearSearch(); _search.Focus(); };
            DockPanel.SetDock(_clear,Dock.Right);
            bar.Children.Add(_clear);
            var box = new Grid { VerticalAlignment = VerticalAlignment.Center };
            bar.Children.Add(box);
            _searchHint = Txt("",12.5,TextSecondary,1);
            _searchHint.IsHitTestVisible = false;
            _searchHint.VerticalAlignment = VerticalAlignment.Center;
            box.Children.Add(_searchHint);
            _search = new TextBox {
                FontFamily = UiFont, FontSize = 13, MaxLength = 100,
                Background = MediaBrushes.Transparent, Foreground = TextPrimary,
                BorderThickness = new Thickness(0), Padding = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center, CaretBrush = AccentBrush
            };
            box.Children.Add(_search);
            _search.GotKeyboardFocus += delegate { frame.BorderBrush = AccentBrush; };
            _search.LostKeyboardFocus += delegate { frame.BorderBrush = BorderSubtle; };
            _search.TextChanged += delegate {
                bool empty = _search.Text.Length == 0;
                shortcut.Visibility = _searchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                _clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                ShowMatches();
            };
            _search.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (!Searching || _results.Children.Count==0) return;
                var first = _results.Children[0] as Button;
                if (first == null) return;
                if (e.Key == Key.Enter) { e.Handled = true; first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                else if (e.Key == Key.Down) { e.Handled = true; first.Focus(); }
            };
            return frame;
        }

        private void OnSettingsKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && (Searching || _search.IsKeyboardFocused))
            {
                e.Handled = true;
                ClearSearch();
                for (int i=0; i<_sections.Length; i++) if (_sections[i].Id == _activeTab) _navRadios[i].Focus();
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.K || e.Key == Key.F)
            {
                e.Handled = true;
                _search.Focus();
                _search.SelectAll();
            }
            if (e.Key == Key.S && _applyBtn != null)
            {
                e.Handled = true;
                FlushPendingSliderCommit();
                if (HasAnyDirtyChanges()) _applyBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }

        private void ClearSearch()
        {
            if (_search != null && _search.Text.Length != 0) _search.Clear();
        }

        private void IndexRow(string label,FrameworkElement row)
        {
            if (!string.IsNullOrWhiteSpace(label)) _anchors.Add(new Anchor { Label = label, Element = row });
        }

        private static bool Matches(string text, string query)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(query,StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void ShowMatches()
        {
            if (_results == null) return;
            _results.Children.Clear();
            _resultView.Visibility = Searching ? Visibility.Visible : Visibility.Collapsed;
            _contentScroll.Visibility = Searching ? Visibility.Hidden : Visibility.Visible;
            UpdateNavVisuals();
            UpdatePreviewVisibility();
            if (!Searching) return;
            _resultView.ScrollToTop();
            string query = _search.Text.Trim();
            // Enter activates the first result. Exact page names outrank exact rows,
            // then partial matches retain navigation order. Translate each row once.
            var seen = new HashSet<string>();
            var partialMatches = new List<KeyValuePair<Section,string>>();
            foreach (var section in _sections)
                if (string.Equals(section.Title,query,StringComparison.CurrentCultureIgnoreCase) ||
                    string.Equals(section.Key,query,StringComparison.OrdinalIgnoreCase))
                    AddResult(section,section.Title,seen);
            foreach (var section in _sections)
            {
                if (Matches(section.Title,query) || Matches(section.Key,query))
                    partialMatches.Add(new KeyValuePair<Section,string>(section,section.Title));
                foreach (string key in section.Keywords)
                {
                    string label = L.T(key);
                    if (string.Equals(label,query,StringComparison.CurrentCultureIgnoreCase))
                        AddResult(section,label,seen);
                    else if (Matches(label,query))
                        partialMatches.Add(new KeyValuePair<Section,string>(section,label));
                }
                if (Matches(section.Hint,query))
                    partialMatches.Add(new KeyValuePair<Section,string>(section,section.Title));
            }
            foreach (var match in partialMatches) AddResult(match.Key,match.Value,seen);
            if (_results.Children.Count == 0)
            {
                var notice = AddHeading(L.T("studio_empty"), L.T("studio_none"), false);
                notice.Margin = new Thickness(6,24,6,8);
                _results.Children.Add(notice);
            }
        }

        // Opened by search and by widget menus. A subsequent navigation cancels
        // deferred scrolling so it cannot move an unrelated page.
        internal void RevealSetting(string text)
        {
            int generation = _pageGeneration;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_closed || generation != _pageGeneration || Searching) return;
                foreach (Anchor a in _anchors)
                {
                    if (!a.Element.IsVisible || !Matches(a.Label,text)) continue;
                    _contentScroll.ScrollToVerticalOffset(Math.Max(0, a.Element.TranslatePoint(new Point(),_contentHost).Y-12));
                    if (a.Element.Focusable) a.Element.Focus();
                    return;
                }
            }), DispatcherPriority.Loaded);
        }

        private void AddResult(Section section,string text,HashSet<string> seen)
        {
            if (!seen.Add(section.Key + "/" + text)) return;
            var row = new DockPanel();
            var next = CreateLinearIcon(IconNext,TextSecondary,12);
            DockPanel.SetDock(next,Dock.Right);
            row.Children.Add(next);
            bool isPage = text == section.Title;
            row.Children.Add(AddHeading(text, isPage ? section.Hint : section.Title, false));
            var bg = new Border {
                Child = row, Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(17,12,17,12)
            };
            var button = new Button {
                Template = BareTemplate(typeof(Button)), Content = bg, Cursor = Cursors.Hand,
                Margin = new Thickness(0,0,0,8)
            };
            AutomationProperties.SetName(button,isPage ? text : section.Title + " · " + text);
            button.MouseEnter += delegate { bg.BorderBrush = AccentBrush; };
            button.MouseLeave += delegate { bg.BorderBrush = BorderSubtle; };
            button.Click += delegate
            {
                Navigate(section.Id,false);
                if (!isPage) RevealSetting(text);
            };
            _results.Children.Add(button);
        }
    }
}
