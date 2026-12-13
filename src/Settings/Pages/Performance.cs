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
        private void BuildPerformancePage()
        {
            GlassDeskConfig cfg = _host.Config;
            if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();
            // Card 2: Performance (4-Tier RadioButton Presets + Fixed-Width Mono FPS)
            PerformanceSettings perf = cfg.Performance;
            StackPanel perfCard = AddCard(L.T("set_grp_perf_title"));

            _perfRuntimeBanner = new Border
            {
                Background = WarnBannerBg,
                BorderBrush = WarnBannerBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                Margin = new Thickness(0, 0, 0, DesignTokens.Space3),
                Visibility = Visibility.Collapsed
            };
            Grid bannerGrid = new Grid();
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _perfRuntimeText = Txt("", DesignTokens.FontCaption, WarnBannerText, 3);
            _perfRuntimeText.VerticalAlignment = VerticalAlignment.Center;
            _perfRuntimeText.Margin = new Thickness(0, 0, DesignTokens.Space3, 0);
            Grid.SetColumn(_perfRuntimeText, 0);
            bannerGrid.Children.Add(_perfRuntimeText);
            _perfRuntimeActionBtn = CreateActionButton("", false, null);
            _perfRuntimeActionBtn.Padding = new Thickness(12, 4, 12, 4);
            _perfRuntimeActionBtn.VerticalAlignment = VerticalAlignment.Center;
            _perfRuntimeActionBtn.Click += delegate
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(RenderPerformance.IsTemporaryBatteryLowPowerActive);
                UpdatePerfRuntimeBanner();
            };
            Grid.SetColumn(_perfRuntimeActionBtn, 1);
            bannerGrid.Children.Add(_perfRuntimeActionBtn);
            _perfRuntimeBanner.Child = bannerGrid;
            perfCard.Children.Add(_perfRuntimeBanner);
            UpdatePerfRuntimeBanner();

            string curPreset = RenderPerformance.NormalizePreset(perf.Preset);
            if (string.IsNullOrEmpty(curPreset))
                curPreset = RenderPerformance.InferPresetFromLegacy(perf.TargetFps, perf.SmoothMode);
            bool isCustomPreset = string.Equals(curPreset, RenderPerformance.TierCustom, StringComparison.OrdinalIgnoreCase);

            _perfTierGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, DesignTokens.Space3) };
            KeyboardNavigation.SetTabNavigation(_perfTierGrid, KeyboardNavigationMode.Once);
            string[] tierKeys = new string[] { RenderPerformance.TierLow, RenderPerformance.TierBalanced, RenderPerformance.TierHigh, RenderPerformance.TierUltra };
            string[] tierTitles = new string[] { L.T("perf_tier_low"), L.T("perf_tier_balanced"), L.T("perf_tier_high"), L.T("perf_tier_ultra") };
            string[] tierFpsTags = new string[] { "30 FPS", "60 FPS", "≤120 FPS", L.T("perf_tier_ultra_fps") };
            string[] tierShort = new string[] { L.T("perf_tier_low_short"), L.T("perf_tier_balanced_short"), L.T("perf_tier_high_short"), L.T("perf_tier_ultra_short") };

            RadioButton[] tierRadios = new RadioButton[tierKeys.Length];
            for (int i = 0; i < tierKeys.Length; i++)
            {
                int tierIdx = i;
                string tk = tierKeys[i];
                bool selected = string.Equals(curPreset, tk, StringComparison.OrdinalIgnoreCase);
                bool isBase = isCustomPreset && string.Equals(perf.CustomBasePreset, tk, StringComparison.OrdinalIgnoreCase);

                // Constant 2px border prevents sub-pixel layout jitter at 125%/150% DPI!
                Border tc = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusCard),
                    Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                    Margin = new Thickness(DesignTokens.Space1),
                    MinHeight = DesignTokens.RowLg,
                    Background = selected ? AccentSoftBg : BgWindow,
                    BorderBrush = selected ? AccentBrush : (isBase ? DraftChipBorder : BorderSubtle),
                    BorderThickness = new Thickness(2),
                    SnapsToDevicePixels = true
                };
                StackPanel tsp = new StackPanel();
                WrapPanel head = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock tt = Txt(tierTitles[i], DesignTokens.FontBody, selected ? AccentBrush : TextPrimary, 1);
                tt.FontWeight = FontWeights.SemiBold;
                head.Children.Add(tt);
                if (tk == RenderPerformance.TierBalanced)
                {
                    Border recTag = new Border
                    {
                        CornerRadius = new CornerRadius(7),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(4, 0, 0, 0),
                        Background = AccentBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = L.T("perf_rec_badge"),
                            FontSize = DesignTokens.FontCaption,
                            Foreground = OnAccentBrush,
                            FontWeight = FontWeights.SemiBold
                        }
                    };
                    head.Children.Add(recTag);
                }
                tsp.Children.Add(head);
                TextBlock fpsLbl = new TextBlock
                {
                    Text = tierFpsTags[i],
                    FontSize = DesignTokens.FontCaption,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = MonoFont,
                    Foreground = selected ? AccentBrush : TextSecondary,
                    Margin = new Thickness(0, 4, 0, 2)
                };
                tsp.Children.Add(fpsLbl);
                tsp.Children.Add(Txt(tierShort[i], DesignTokens.FontCaption, TextSecondary, 4));
                tc.Child = tsp;

                RadioButton trb = new RadioButton
                {
                    GroupName = "SettingsPerfTier",
                    Content = tc,
                    Template = BareTemplate(typeof(RadioButton)),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    IsChecked = selected
                };
                AutomationProperties.SetName(trb, tierTitles[i] + " " + tierFpsTags[i]);
                trb.MouseEnter += delegate { if (!selected) tc.Background = BgHoverBrush; };
                trb.MouseLeave += delegate { if (!selected) tc.Background = BgWindow; };
                trb.GotKeyboardFocus += delegate { tc.BorderBrush = AccentBrush; };
                trb.LostKeyboardFocus += delegate { tc.BorderBrush = selected ? AccentBrush : (isBase ? DraftChipBorder : BorderSubtle); };
                trb.Checked += delegate
                {
                    if (!string.Equals(RenderPerformance.NormalizePreset(perf.Preset), tk, StringComparison.OrdinalIgnoreCase))
                    {
                        RunSystemLivePreview(delegate { _host.ApplyPerformancePreset(tk); });
                        RebuildActivePage(true);
                    }
                };
                trb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    int to = -1;
                    if (e.Key == Key.Right) to = (tierIdx + 1) % tierRadios.Length;
                    else if (e.Key == Key.Left) to = (tierIdx + tierRadios.Length - 1) % tierRadios.Length;
                    if (to >= 0)
                    {
                        tierRadios[to].IsChecked = true;
                        tierRadios[to].Focus();
                        e.Handled = true;
                    }
                };
                tierRadios[i] = trb;
                _perfTierGrid.Children.Add(trb);
            }
            perfCard.Children.Add(_perfTierGrid);

            // Impact summary box (SurfaceAlt)
            string displayTier = isCustomPreset ? RenderPerformance.NormalizeBaseTier(perf.CustomBasePreset) : curPreset;
            Border impactBox = new Border
            {
                Background = BgWindow,
                BorderBrush = isCustomPreset ? DraftChipBorder : BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                Margin = new Thickness(0, 0, 0, DesignTokens.Space3)
            };
            StackPanel impSp = new StackPanel();
            string curBadgeTitle = isCustomPreset
                ? L.F("perf_impact_custom_hdr", GetTierDisplayName(displayTier))
                : L.F("perf_impact_hdr", GetTierDisplayName(displayTier));
            TextBlock impHdr = Txt(curBadgeTitle, DesignTokens.FontCaption, isCustomPreset ? DraftChipText : TextPrimary, 4);
            impHdr.FontWeight = FontWeights.SemiBold;
            impHdr.Margin = new Thickness(0, 0, 0, 2);
            impSp.Children.Add(impHdr);
            impSp.Children.Add(Txt(L.T("perf_impact_" + displayTier), DesignTokens.FontCaption, TextSecondary, 9));
            impactBox.Child = impSp;
            perfCard.Children.Add(impactBox);

            BuildFpsControl(perfCard, perf);

            AddToggleRow(perfCard, L.T("perf_lock_pause_title"), L.T("perf_lock_pause_desc"), perf.PauseOnLockScreen, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdatePerformanceFlags(v, perf.AvoidFullscreenFocus, perf.BatteryAutoLowPower); });
            });
            AddToggleRow(perfCard, L.T("perf_fs_avoid_title"), L.T("perf_fs_avoid_desc"), perf.AvoidFullscreenFocus, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdatePerformanceFlags(perf.PauseOnLockScreen, v, perf.BatteryAutoLowPower); });
            });
            AddToggleRow(perfCard, L.T("perf_batt_low_title"), L.T("perf_batt_low_desc"), perf.BatteryAutoLowPower, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdatePerformanceFlags(perf.PauseOnLockScreen, perf.AvoidFullscreenFocus, v); });
                UpdatePerfRuntimeBanner();
            });

            // Card 4: Sound (Mute disables Volume slider cleanly in place!)
            StackPanel soundCard = AddCard(L.T("set_card_sound"));
            StackPanel volSliderHost = null;
            AddToggleRow(soundCard, L.T("set_audio_mute_title"), L.T("set_audio_mute_desc"), perf.SoundMuted, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdateAudioSettings(perf.AudioVolumePercent, v, false); });
                if (volSliderHost != null)
                {
                    volSliderHost.IsEnabled = !v;
                    volSliderHost.Opacity = v ? 0.45 : 1.0;
                }
            });
            volSliderHost = AddLiveSliderWithPills(
                soundCard, L.T("set_audio_vol_label"),
                0, 100, Math.Max(0, Math.Min(100, perf.AudioVolumePercent)), "%",
                new int[] { 0, 35, 70, 100 },
                delegate(int v) { RunSystemLivePreview(delegate { _host.UpdateAudioSettings(v, perf.SoundMuted, true); }); },
                delegate(int v) { RunSystemLivePreview(delegate { _host.UpdateAudioSettings(v, perf.SoundMuted, false); }); },
                1);
            if (perf.SoundMuted)
            {
                volSliderHost.IsEnabled = false;
                volSliderHost.Opacity = 0.45;
            }
        }
        private string GetTierDisplayName(string tier)
        {
            string t = RenderPerformance.NormalizeBaseTier(tier);
            return L.T("perf_tier_" + t);
        }

        private void UpdatePerfRuntimeBanner()
        {
            if (_perfRuntimeBanner == null || _perfRuntimeText == null) return;
            string savedName = GetTierDisplayName(
                RenderPerformance.ConfiguredPreset == RenderPerformance.TierCustom
                    ? RenderPerformance.CustomBasePreset
                    : RenderPerformance.ConfiguredPreset);
            if (RenderPerformance.IsTemporaryBatteryLowPowerActive)
            {
                _perfRuntimeBanner.Background = WarnBannerBg;
                _perfRuntimeBanner.BorderBrush = WarnBannerBorder;
                _perfRuntimeText.Foreground = WarnBannerText;
                _perfRuntimeText.Text = L.F("perf_batt_active_banner", savedName);
                if (_perfRuntimeActionBtn != null)
                {
                    SetActionButtonLabel(_perfRuntimeActionBtn, L.F("perf_batt_btn_override", savedName));
                    _perfRuntimeActionBtn.Visibility = Visibility.Visible;
                }
                _perfRuntimeBanner.Visibility = Visibility.Visible;
            }
            else if (RenderPerformance.IsBatteryLowPowerBypassedForSession)
            {
                _perfRuntimeBanner.Background = AccentSoftBg;
                _perfRuntimeBanner.BorderBrush = BorderSubtle;
                _perfRuntimeText.Foreground = TextPrimary;
                _perfRuntimeText.Text = L.F("perf_batt_bypassed_banner", savedName);
                if (_perfRuntimeActionBtn != null)
                {
                    SetActionButtonLabel(_perfRuntimeActionBtn, L.T("perf_batt_btn_resume_low"));
                    _perfRuntimeActionBtn.Visibility = Visibility.Visible;
                }
                _perfRuntimeBanner.Visibility = Visibility.Visible;
            }
            else
            {
                _perfRuntimeBanner.Visibility = Visibility.Collapsed;
            }
        }

        private void BuildFpsControl(StackPanel parent, PerformanceSettings perf)
        {
            const int UnlimitedSliderVal = 250;
            int initSliderVal = (perf.TargetFps <= 0) ? UnlimitedSliderVal : Math.Max(30, Math.Min(240, perf.TargetFps));

            StackPanel block = new StackPanel { Margin = new Thickness(0, 4, 0, DesignTokens.Space3), MinHeight = DesignTokens.RowLg };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Txt(L.T("perf_fps_label"), DesignTokens.FontBody, TextPrimary, 2));

            TextBlock valText = new TextBlock
            {
                Text = L.T("perf_fps_unlimited_long"),
                FontSize = DesignTokens.FontBody,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(DesignTokens.Space3, 0, 0, 0)
            };
            valText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            valText.MinWidth = Math.Max(78.0, valText.DesiredSize.Width);
            valText.Text = (perf.TargetFps <= 0) ? L.T("perf_fps_unlimited_long") : (perf.TargetFps + " fps");
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = 30, Maximum = UnlimitedSliderVal, Value = initSliderVal,
                TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 0, 6)
            };
            AttachWheelPassThrough(slider);

            int[] presetVals = new int[] { 30, 60, 90, 120, 144, 240, 0 };
            Border[] chips = new Border[presetVals.Length];
            TextBlock[] chipLabels = new TextBlock[presetVals.Length];
            Action<int> syncChipHighlights = delegate(int activeFps)
            {
                for (int i = 0; i < presetVals.Length; i++)
                {
                    bool sel = (presetVals[i] == activeFps);
                    chips[i].Background = sel ? AccentBrush : BgWindow;
                    chips[i].BorderBrush = sel ? AccentBrush : BorderSubtle;
                    chipLabels[i].Foreground = sel ? OnAccentBrush : TextPrimary;
                }
            };

            WrapPanel pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            for (int i = 0; i < presetVals.Length; i++)
            {
                int pv = presetVals[i];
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
                TextBlock ct = Txt((pv <= 0) ? L.T("perf_fps_unlimited") : (pv + " fps"), DesignTokens.FontCaption, TextPrimary, 1);
                chip.Child = ct;
                var presetButton = SurfaceButton(chip, ct.Text);
                presetButton.Click += delegate { slider.Value = (pv <= 0) ? UnlimitedSliderVal : pv; };
                chips[i] = chip;
                chipLabels[i] = ct;
                pills.Children.Add(presetButton);
            }
            syncChipHighlights(perf.TargetFps);

            slider.ValueChanged += delegate
            {
                int raw = (int)Math.Round(slider.Value);
                int effectiveFps = (raw > 240) ? 0 : Math.Max(30, raw);
                valText.Text = (effectiveFps <= 0) ? L.T("perf_fps_unlimited_long") : (effectiveFps + " fps");
                syncChipHighlights(effectiveFps);
                ScheduleSliderUpdate(
                    delegate { RunSystemLivePreview(delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, true); }); },
                    delegate { RunSystemLivePreview(delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, false); }); RebuildActivePage(true); });
            };

            IndexRow(L.T("perf_fps_label"),slider);
            block.Children.Add(slider);
            block.Children.Add(pills);
            block.Children.Add(Txt(L.T("perf_manual_custom_hint"), DesignTokens.FontCaption, TextSecondary, 2));
            parent.Children.Add(block);
        }
    }
}
