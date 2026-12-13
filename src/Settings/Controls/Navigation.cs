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
        private Button SurfaceButton(Border surface, string label)
        {
            var button = new Button
            {
                Content = surface, Template = BareTemplate(typeof(Button)),
                Cursor = Cursors.Hand, ToolTip = label
            };
            AutomationProperties.SetName(button,label);
            button.GotKeyboardFocus += delegate { button.BringIntoView(); };
            return button;
        }

        private void BuildDockPicker(StackPanel parent, GlassDeskConfig cfg, DockSettings current)
        {
            if (cfg.Docks == null || cfg.Docks.Count < 2) return;
            var list = new List<DockSettings>();
            var names = new List<string>();
            foreach (var item in cfg.Docks)
            {
                if (item == null) continue;
                list.Add(item);
                names.Add(string.IsNullOrEmpty(item.Name) ? L.F("set_dock_fallback_name",list.Count) : item.Name);
            }
            if (list.Count < 2) return;
            AddPillGroupRow(parent, L.T("set_pinned_target_lbl"), names.ToArray(), list.IndexOf(current),
                delegate(int index)
                {
                    FlushPendingSliderCommit();
                    _selectedDockId = list[index].Id;
                    if (_themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
                        _themeTargetKey = "dock:" + _selectedDockId;
                    RebuildTargetPills();
                    RebuildActivePage(false);
                });
        }

        private static FrameworkElement GlassMark()
        {
            var badge = new Grid { Width = 40, Height = 42 };
            for (int i=0; i<3; i++)
            {
                var shape = new System.Windows.Shapes.Path {
                    Data = Geometry.Parse("M2,11 Q0,10 2,8 L17,1 Q20,-0.5 23,1 L38,8 Q40,10 38,11 L22,19 Q20,20 18,19 Z"),
                    Fill = new LinearGradientBrush(
                        i == 0 ? MediaColor.FromRgb(52,135,248) : i == 1 ? MediaColor.FromRgb(24,196,239) : MediaColor.FromRgb(156,244,254),
                        i == 0 ? MediaColor.FromRgb(38,59,178) : i == 1 ? MediaColor.FromRgb(24,99,216) : MediaColor.FromRgb(27,136,238), 50),
                    Stroke = CreateFrozenBrush(199,242,253,255), StrokeThickness = 1,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0,20-i*9,0,0)
                };
                badge.Children.Add(shape);
            }
            return badge;
        }
    }
}
