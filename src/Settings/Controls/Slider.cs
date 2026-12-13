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
        private StackPanel AddLiveSliderWithPills(
            StackPanel parent, string label, int minVal, int maxVal, int initVal, string unit,
            int[] quickValues, Action<int> onDraftChanged, Action<int> onCommitFinal, int step = 1)
        {
            if (step < 1) step = 1;
            string safeUnit = unit ?? "";
            Func<double, int> snap = delegate(double x)
            {
                int snapped = minVal + (int)Math.Round((x - minVal) / step) * step;
                if (snapped < minVal) snapped = minVal;
                if (snapped > maxVal) snapped = maxVal;
                return snapped;
            };

            StackPanel block = new StackPanel { Margin = new Thickness(0, DesignTokens.Space1, 0, DesignTokens.Space3), MinHeight = DesignTokens.RowLg };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Txt(label, DesignTokens.FontBody, TextPrimary, 2));

            // Pre-measure widest numeric string once so Auto column NEVER jitters during drag!
            int digits = Math.Max(minVal.ToString().Length, maxVal.ToString().Length);
            TextBlock valText = new TextBlock
            {
                Text = new string('0', digits) + safeUnit,
                FontSize = DesignTokens.FontBody,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(DesignTokens.Space3, 0, 0, 0)
            };
            valText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            valText.MinWidth = valText.DesiredSize.Width;

            int last = snap(initVal);
            int sent = last;
            bool dragging = false;
            bool suppressCoalesce = false;
            valText.Text = last + safeUnit;
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = minVal,
                Maximum = maxVal,
                Value = last,
                TickFrequency = step,
                SmallChange = step,
                LargeChange = step * 5,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 0, 0, 6)
            };
            AutomationProperties.SetName(slider, label);
            AttachWheelPassThrough(slider);

            DispatcherTimer dragTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            dragTick.Tick += delegate
            {
                if (sent != last)
                {
                    sent = last;
                    if (onDraftChanged != null) onDraftChanged(last);
                }
            };

            slider.ValueChanged += delegate
            {
                int v = snap(slider.Value);
                if (v == last) return;
                last = v;
                valText.Text = v + safeUnit;
                if (dragging) return;
                if (suppressCoalesce)
                {
                    sent = v;
                    if (onCommitFinal != null) onCommitFinal(v);
                    return;
                }
                ScheduleSliderUpdate(
                    delegate { if (onDraftChanged != null) onDraftChanged(v); },
                    delegate { if (onCommitFinal != null) onCommitFinal(v); });
            };
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(delegate
            {
                dragging = true;
                dragTick.Start();
            }));
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(delegate
            {
                dragging = false;
                dragTick.Stop();
                sent = last;
                if (onCommitFinal != null) onCommitFinal(last);
            }));
            block.Children.Add(slider);

            if (quickValues != null && quickValues.Length > 0)
            {
                WrapPanel pills = new WrapPanel();
                for (int i = 0; i < quickValues.Length; i++)
                {
                    int qv = snap(quickValues[i]);
                    Border chip = new Border
                    {
                        CornerRadius = new CornerRadius(7),
                        Padding = new Thickness(10, 3, 10, 3),
                        Margin = new Thickness(0, 0, 6, 4),
                        Background = BgWindow,
                        BorderBrush = BorderSubtle,
                        BorderThickness = new Thickness(1),
                        Cursor = Cursors.Hand
                    };
                    chip.Child = Txt(qv + safeUnit, DesignTokens.FontCaption, TextPrimary, 1);
                    chip.MouseEnter += delegate { chip.Background = BgHoverBrush; };
                    chip.MouseLeave += delegate { chip.Background = BgWindow; };
                    var presetButton = SurfaceButton(chip, qv + safeUnit);
                presetButton.Click += delegate
                    {
                        suppressCoalesce = true;
                        try
                        {
                            if (last == qv)
                            {
                                if (onCommitFinal != null) onCommitFinal(qv);
                            }
                            else
                            {
                                slider.Value = qv;
                            }
                        }
                        finally { suppressCoalesce = false; }
                    };
                    pills.Children.Add(presetButton);
                }
                block.Children.Add(pills);
            }
            IndexRow(label,block);
            parent.Children.Add(block);
            return block;
        }

        private static ControlTemplate _roundedBtnTemplate;
    }
}
