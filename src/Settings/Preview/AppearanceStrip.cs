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
        private Border BuildPinnedTargetAndPreviewStrip()
        {
            Border outerWrap = new Border
            {
                Background = BgWindow,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(22, 8, 22, 9)
            };
            StackPanel wrapSp = new StackPanel();

            // Row 1: Editing Target pills (left) + Wallpaper switcher (right)
            Grid ctrlRow = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _targetLabel = new TextBlock
            {
                Text = L.T("set_pinned_target_lbl"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(_targetLabel, 0);
            ctrlRow.Children.Add(_targetLabel);

            _targetPillsWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            _targetScroller = new ScrollViewer {
                Content = _targetPillsWrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, MaxHeight = 72
            };
            Grid.SetColumn(_targetScroller, 1);
            ctrlRow.Children.Add(_targetScroller);

            StackPanel wallBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            string[] wallModes = new string[] { "twilight", "light", "dark" };
            string[] wallLabels = new string[] { L.T("set_wall_twilight"), L.T("set_wall_light"), L.T("set_wall_dark") };
            _wallChips = new Border[wallModes.Length];
            _wallChipTexts = new TextBlock[wallModes.Length];
            for (int i = 0; i < wallModes.Length; i++)
            {
                string wm = wallModes[i];
                Border wb = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 2.5, 7, 2.5),
                    Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1)
                };
                TextBlock wt = new TextBlock
                {
                    Text = wallLabels[i],
                    FontSize = 12,
                    FontFamily = UiFont
                };
                wb.Child = wt;
                var choice = SurfaceButton(wb,wallLabels[i]);
                choice.Click += delegate
                {
                    _previewWallpaperMode = wm;
                    ApplyPreviewWallpaperBrush();
                    UpdateLivePreviewStrip(false);
                };
                _wallChips[i] = wb;
                _wallChipTexts[i] = wt;
                wallBar.Children.Add(choice);
            }
            Grid.SetColumn(wallBar, 2);
            ctrlRow.Children.Add(wallBar);
            wrapSp.Children.Add(ctrlRow);

            // Row 2: Live preview stage
            _previewStage = new Border
            {
                Height = 86,
                CornerRadius = new CornerRadius(11),
                BorderBrush = CreateFrozenBrush(65, 255, 255, 255),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            Grid stageGrid = new Grid();

            stageGrid.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 170, Height = 112,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(56, -30, 0, 0),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(105, 255, 214, 165), MediaColor.FromArgb(0, 255, 214, 165))
            });
            stageGrid.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 190, Height = 112,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 44, -34),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(95, 126, 228, 255), MediaColor.FromArgb(0, 126, 228, 255))
            });

            StackPanel capRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10, 5, 0, 0),
                IsHitTestVisible = false
            };
            _previewCaptionText = new TextBlock
            {
                Text = L.T("set_preview_label"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = CreateFrozenBrush(225, 255, 255, 255),
                VerticalAlignment = VerticalAlignment.Center
            };
            capRow.Children.Add(_previewCaptionText);

            _previewDraftPillText = new TextBlock
            {
                Text = L.T("set_preview_draft_tag"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = CreateFrozenBrush(255, 92, 54, 4)
            };
            _previewDraftPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 0.5, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                Background = CreateFrozenBrush(235, 255, 224, 146),
                Visibility = Visibility.Collapsed,
                Child = _previewDraftPillText
            };
            capRow.Children.Add(_previewDraftPill);
            stageGrid.Children.Add(capRow);

            _previewMetaText = new TextBlock
            {
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontFamily = MonoFont,
                Foreground = CreateFrozenBrush(235, 255, 255, 255),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 10, 0),
                IsHitTestVisible = false
            };
            stageGrid.Children.Add(_previewMetaText);

            Grid centerHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            _previewFestL = new System.Windows.Controls.Image
            {
                Width = 22, Height = 22, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(-14, 0, 0, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            _previewFestR = new System.Windows.Controls.Image
            {
                Width = 22, Height = 22, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, -14, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_previewFestL, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_previewFestR, BitmapScalingMode.HighQuality);
            centerHost.Children.Add(_previewFestL);
            centerHost.Children.Add(_previewFestR);

            // Mini conveyor preview
            _previewDockBorder = new Border { Width = 368, Height = 48, CornerRadius = new CornerRadius(14), ClipToBounds = true };
            Grid dockLayers = new Grid();
            _previewLaceImg = new System.Windows.Controls.Image
            {
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            dockLayers.Children.Add(_previewLaceImg);
            _previewIconsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            dockLayers.Children.Add(_previewIconsRow);
            _previewDockBorder.Child = dockLayers;
            centerHost.Children.Add(_previewDockBorder);

            // Mini FileBox card preview (shown when editing target is "filebox")
            _previewBoxCard = new Border
            {
                Width = 216,
                Height = 58,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 5, 10, 5),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            centerHost.Children.Add(_previewBoxCard);

            stageGrid.Children.Add(centerHost);
            _previewStage.Child = stageGrid;
            wrapSp.Children.Add(_previewStage);

            ApplyPreviewWallpaperBrush();
            outerWrap.Child = wrapSp;
            return outerWrap;
        }

        private void ApplyPreviewWallpaperBrush()
        {
            if (_previewStage == null) return;
            LinearGradientBrush wall = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(1, 1)
            };
            bool isLightWall = string.Equals(_previewWallpaperMode, "light", StringComparison.OrdinalIgnoreCase);
            bool isDarkWall = string.Equals(_previewWallpaperMode, "dark", StringComparison.OrdinalIgnoreCase);
            if (isLightWall)
            {
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(220, 232, 248), 0.0));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(242, 232, 248), 0.48));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(214, 240, 238), 1.0));
            }
            else if (isDarkWall)
            {
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(16, 18, 28), 0.0));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(28, 24, 44), 0.52));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(18, 30, 46), 1.0));
            }
            else if (_draft != null && OceanTheme.Is(FestivalEngine.ResolveActiveFestivalKey(_draft.Festival)))
            {
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(4, 20, 53), 0.0));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(20, 103, 125), 0.41));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(8, 42, 73), 0.72));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(20, 74, 112), 1.0));
            }
            else
            {
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(42, 46, 86), 0.0));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(96, 76, 148), 0.36));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(178, 124, 168), 0.68));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(78, 136, 178), 1.0));
            }
            wall.Freeze();
            _previewStage.Background = wall;

            MediaBrush metaFg = isLightWall
                ? CreateFrozenBrush(215, 36, 30, 58)
                : CreateFrozenBrush(230, 255, 255, 255);
            if (_previewCaptionText != null) _previewCaptionText.Foreground = metaFg;
            if (_previewMetaText != null) _previewMetaText.Foreground = metaFg;

            string[] wallModes = new string[] { "twilight", "light", "dark" };
            if (_wallChips != null)
            {
                for (int i = 0; i < _wallChips.Length && i < wallModes.Length; i++)
                {
                    bool sel = string.Equals(_previewWallpaperMode, wallModes[i], StringComparison.OrdinalIgnoreCase);
                    _wallChips[i].Background = sel ? AccentSoftBg : BgCard;
                    _wallChips[i].BorderBrush = sel ? AccentBrush : BorderSubtle;
                    _wallChipTexts[i].Foreground = sel ? AccentBrush : TextSecondary;
                    _wallChipTexts[i].FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }
        }

        private void RebuildTargetPills()
        {
            if (_targetPillsWrap == null || _host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);
            _targetPillsWrap.Children.Clear();

            List<string> labels = new List<string>();
            List<string> keys = new List<string>();
            List<bool> dirtyFlags = new List<bool>();

            labels.Add(L.T("set_app_target_global"));
            keys.Add("global");
            dirtyFlags.Add(_draft.IsGlobalDirty(_host.Config));

            List<DockSettings> docks = _host.Config.Docks ?? new List<DockSettings>();
            for (int i = 0; i < docks.Count; i++)
            {
                DockSettings dc = docks[i];
                if (dc == null) continue;
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                string baseName = string.IsNullOrEmpty(dc.Name) ? L.F("set_dock_fallback_name", i + 1) : dc.Name;
                labels.Add(dv.UseCustomStyle ? (baseName + " · " + L.T("set_tag_custom")) : baseName);
                keys.Add("dock:" + dc.Id);
                dirtyFlags.Add(_draft.IsDockDirty(dc));
            }

            labels.Add(!_draft.GlobalTheme.SyncAll
                ? (L.T("set_grp_box_title") + " · " + L.T("set_tag_custom"))
                : L.T("set_grp_box_title"));
            keys.Add("filebox");
            dirtyFlags.Add(!_draft.GlobalTheme.SyncAll && _draft.IsFileBoxDirty(_host.Config));

            bool keyExists = false;
            for (int i = 0; i < keys.Count; i++)
            {
                if (string.Equals(keys[i], _themeTargetKey, StringComparison.OrdinalIgnoreCase)) { keyExists = true; break; }
            }
            if (!keyExists) _themeTargetKey = "global";

            for (int i = 0; i < keys.Count; i++)
            {
                string tk = keys[i];
                bool sel = string.Equals(tk, _themeTargetKey, StringComparison.OrdinalIgnoreCase);
                bool isDirty = dirtyFlags[i];
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(9, 3, 9, 3),
                    Margin = new Thickness(0, 0, 5, 2),
                    Cursor = Cursors.Hand,
                    Background = sel ? AccentBrush : BgCard,
                    BorderBrush = sel ? AccentBrush : (isDirty ? DraftChipBorder : BorderSubtle),
                    BorderThickness = new Thickness(1)
                };
                StackPanel pr = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (isDirty)
                {
                    pr.Children.Add(new Border
                    {
                        Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                        Background = sel ? OnAccentBrush : DraftChipText,
                        Margin = new Thickness(0, 0, 5, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                var name = Txt(labels[i], 12, sel ? OnAccentBrush : TextPrimary, 1);
                name.MaxWidth = 155;
                pr.Children.Add(name);
                pill.Child = pr;
                var target = SurfaceButton(pill,labels[i]);
                target.Click += delegate
                {
                    // Switching editing target NEVER silently applies draft OR forces UseCustomStyle until user edits!
                    FlushPendingSliderCommit();
                    _themeTargetKey = tk;
                    if (tk.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
                    {
                        _selectedDockId = tk.Substring(5);
                    }
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                };
                _targetPillsWrap.Children.Add(target);
            }
        }
    }
}
