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
        private Border BuildPinnedFooterBar()
        {
            Border bar = new Border
            {
                Background = BgFooter,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(22, 10, 22, 10)
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _footerStatusPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 5, 10, 5),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = LiveChipBg,
                BorderBrush = LiveChipBorder
            };
            _footerStatusText = new TextBlock
            {
                FontSize = 11.4,
                FontFamily = UiFont,
                Foreground = LiveChipText,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _footerStatusPill.Child = _footerStatusText;
            Grid.SetColumn(_footerStatusPill, 0);
            g.Children.Add(_footerStatusPill);

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            _revertBtn = CreateActionButton(L.T("set_btn_revert"), false, IconReset);
            _revertBtn.Margin = new Thickness(0, 0, 8, 0);
            _revertBtn.Click += delegate
            {
                FlushPendingSliderCommit();
                RevertAllChanges();
                RefreshLabels();
                RebuildTargetPills();
                RebuildActivePage();
                RefreshDraftIndicators();
            };

            _applyBtn = CreateActionButton(L.T("set_btn_apply"), true, IconCheck);
            _applyBtn.Click += delegate
            {
                FlushPendingSliderCommit();
                if (!ApplyAllChanges()) return;
                RebuildTargetPills();
                RebuildActivePage();
                RefreshDraftIndicators();
            };

            btnRow.Children.Add(_revertBtn);
            btnRow.Children.Add(_applyBtn);
            Grid.SetColumn(btnRow, 1);
            g.Children.Add(btnRow);

            bar.Child = g;
            return bar;
        }

        private void RefreshDraftIndicators()
        {
            if (_host == null || _host.Config == null) return;
            int sysDirtyCount = _sysSnap.CountDirtyItems(_host.Config, _draftStartupEnabled);
            int dirty = _draft.CountDirtyItems(_host.Config) + sysDirtyCount;
            bool hasDirty = dirty > 0;
            if (_previewDraftPill != null)
            {
                _previewDraftPill.Visibility = hasDirty ? Visibility.Visible : Visibility.Collapsed;
            }
            // Group D2/D5: On-demand footer bar — hidden when clean to maximize scroll viewport!
            if (_footerBar != null)
            {
                _footerBar.Visibility = hasDirty ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_footerStatusPill != null && _footerStatusText != null)
            {
                if (hasDirty)
                {
                    _footerStatusPill.Background = DraftChipBg;
                    _footerStatusPill.BorderBrush = DraftChipBorder;
                    _footerStatusText.Foreground = DraftChipText;
                    _footerStatusText.Text = L.F("studio_dirty", dirty);
                }
                else
                {
                    _footerStatusPill.Background = LiveChipBg;
                    _footerStatusPill.BorderBrush = LiveChipBorder;
                    _footerStatusText.Foreground = LiveChipText;
                    _footerStatusText.Text = L.T("set_footer_clean");
                }
            }
            if (_revertBtn != null)
            {
                _revertBtn.IsEnabled = hasDirty;
                _revertBtn.Opacity = hasDirty ? 1.0 : 0.45;
            }
            if (_applyBtn != null)
            {
                _applyBtn.IsEnabled = hasDirty;
                _applyBtn.Opacity = hasDirty ? 1.0 : 0.48;
            }
        }
    }
}
