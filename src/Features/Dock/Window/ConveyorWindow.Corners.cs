using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        public void SetCornerRadius(double radius, bool persist)
        {
            SetCornerRadius(radius, persist, false);
        }

        public void SetCornerRadius(double radius, bool persist, bool fastDraft)
        {
            double maxR = CurrentDockHeight * 0.5;
            _dockCfg.CornerRadius = Math.Max(0.0, Math.Min(maxR, radius));
            if (persist)
            {
                if (fastDraft) AppDataStore.SaveDeferred(_config, 300);
                else AppDataStore.Save(_config);
            }
            ApplyTheme(fastDraft);
            LayoutSlots();
        }

        public void ApplyCornerRadius()
        {
            double maxR = CurrentDockHeight * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, EffectiveCornerRadius));
            ThemeSettings activeT = ActiveTheme;
            bool isFeather = string.Equals(activeT.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(activeT);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(activeT);
            double visualR = isSideless ? 0.0 : r;

            bool isStarry = FollowsFestival && StarryThemeRenderer.IsStarryActive();
            bool isStarryDay = isStarry && StarryThemeRenderer.IsCurrentDay();

            if (_outerGlassBorder != null)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(isStarryDay ? 0.0 : visualR);
                // Clip outer border cleanly to exact geometry (astrolabe notch for Starry Day, rounded for normal/custom/feather)
                if (isStarryDay && Width > 20.0 && CurrentDockHeight > 20.0)
                {
                    double notch = Math.Max(9.0, Math.Min(15.0, CurrentDockHeight * 0.20));
                    _outerGlassBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, Width, CurrentDockHeight, notch);
                }
                else if (!isSideless && visualR > 0.5 && Width > 2.0 && CurrentDockHeight > 2.0)
                {
                    RectangleGeometry outerClip = new RectangleGeometry(new Rect(0, 0, Width, CurrentDockHeight), visualR, visualR);
                    outerClip.Freeze();
                    _outerGlassBorder.Clip = outerClip;
                }
                else
                {
                    _outerGlassBorder.Clip = null;
                }
            }
            if (_liquidGlintCanvas != null && Width > 4.0 && CurrentDockHeight > 4.0)
            {
                double inset = 1.4;
                double gw = Math.Max(1.0, Width - inset * 2.0);
                double gh = Math.Max(1.0, CurrentDockHeight - inset * 2.0);
                if (isSideless)
                {
                    RectangleGeometry sc = new RectangleGeometry(new Rect(0, inset, Width, gh));
                    sc.Freeze();
                    _liquidGlintCanvas.Clip = sc;
                    _liquidGlintCanvas.OpacityMask = ThemeEngine.BuildSidelessHorizontalFadeMask(activeT.FeatherBlend);
                }
                else
                {
                    double gr = Math.Max(0.0, Math.Min(Math.Min(gw, gh) * 0.5, visualR));
                    RectangleGeometry rc = new RectangleGeometry(new Rect(inset, inset, gw, gh), gr, gr);
                    rc.Freeze();
                    _liquidGlintCanvas.Clip = rc;
                    _liquidGlintCanvas.OpacityMask = null;
                }
                if (_liquidCausticTf != null)
                {
                    _liquidCausticTf.Y = inset + 0.2;
                }
            }
            if (_noiseLayer != null)
            {
                _noiseLayer.CornerRadius = new CornerRadius(visualR);
            }
            if (_dropOverlay != null)
            {
                _dropOverlay.CornerRadius = new CornerRadius(Math.Max(0.0, visualR - 3.0));
            }
            if (_leftGripCol != null && _rightPadCol != null)
            {
                // Left column matches a full normal app slot (40px/46px Launchpad icon + subtle divider + corner cushion)
                double extraLeft = isSideless ? 8.0 : Math.Max(4.0, Math.Round(visualR * 0.34));
                double gripW = Math.Round(SlotPitch + extraLeft);
                _leftGripCol.Width = new GridLength(gripW);
                _rightPadCol.Width = isSideless
                    ? new GridLength(14.0)
                    : new GridLength(Math.Max(10.0, Math.Round(6.0 + visualR * 0.40)));
            }
            if (_laceBorderImg != null)
            {
                bool isLace = ThemeEngine.IsLaceBorder(activeT);
                if (isStarry && Width > 20.0 && CurrentDockHeight > 20.0)
                {
                    _laceBorderImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(
                        Width, CurrentDockHeight, visualR, isStarryDay, false);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else if (isLace && Width > 20.0 && CurrentDockHeight > 20.0)
                {
                    ResolvedGlassStyle lStyle = ThemeEngine.Resolve(activeT, FollowsFestival);
                    MediaColor lCol = ThemeEngine.ResolveLaceColor(activeT, lStyle, FollowsFestival);
                    int opPct = ThemeEngine.GetEffectiveOpacityPercent(activeT);
                    _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                        Width, CurrentDockHeight, visualR, activeT.BorderLaceStyle, lCol, lStyle.IsDarkBackground, opPct);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else
                {
                    _laceBorderImg.Visibility = Visibility.Collapsed;
                    _laceBorderImg.Source = null;
                }
            }
            double rightBtnMargin = isSideless ? 12.0 : Math.Max(7.0, Math.Round(4.0 + visualR * 0.42));
            if (_settingsBtn != null)
            {
                _settingsBtn.Margin = new Thickness(0, 5, rightBtnMargin, 0);
            }
            if (_collapseDrawerBtn != null)
            {
                _collapseDrawerBtn.Margin = new Thickness(0, 5, rightBtnMargin + 27.0, 0);
            }
            if (_nameBadgeBorder != null)
            {
                double badgeLeft = (_leftGripCol != null) ? (_leftGripCol.Width.Value + 4.0) : 78.0;
                _nameBadgeBorder.Margin = new Thickness(badgeLeft, 4, 0, 0);
            }

            if (_hwnd != IntPtr.Zero)
            {
                double dpiX = 1.0, dpiY = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11;
                    dpiY = src.CompositionTarget.TransformToDevice.M22;
                }
                ResolvedGlassStyle style = ThemeEngine.Resolve(activeT, FollowsFestival);
                bool useDwm = !isFeather && !isSideless && !isLiquid && !style.IsTransparentMode && visualR <= 10.5;
                NativeMethods.ApplyWindowCornerRadius(_hwnd, visualR, Width, CurrentDockHeight, dpiX, dpiY, useDwm);
            }
        }

        public void OpenCornerRadiusSliderDialog()
        {
            double origR = _dockCfg.CornerRadius;
            double maxR = Math.Floor(CurrentDockHeight * 0.5);
            bool confirmed = false;

            Window dlg = new Window
            {
                Title = L.T("corner_dlg_title"),
                Width = 340,
                Height = 200,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
                Background = new SolidColorBrush(MediaColor.FromRgb(250, 248, 255))
            };

            StackPanel root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            Grid topRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            topRow.Children.Add(new TextBlock
            {
                Text = L.T("corner_dlg_label"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 26, 74)),
                VerticalAlignment = VerticalAlignment.Center
            });

            TextBlock valText = new TextBlock
            {
                Text = string.Format("{0:0} px", Math.Min(maxR, origR)),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(126, 86, 212)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(valText, 1);
            topRow.Children.Add(valText);
            root.Children.Add(topRow);

            Slider slider = new Slider
            {
                Minimum = 0,
                Maximum = maxR,
                Value = Math.Max(0, Math.Min(maxR, origR)),
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Margin = new Thickness(0, 4, 0, 12)
            };
            slider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> ev)
            {
                double v = Math.Round(ev.NewValue);
                valText.Text = (v >= maxR - 0.5) ? string.Format("{0:0} px ({1})", v, L.T("pill_tag")) : string.Format("{0:0} px", v);
                SetCornerRadius(v, false, true);
            };
            root.Children.Add(slider);

            // Quick preset pills
            StackPanel pills = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) };
            double[] quickVals = new double[] { 0, 4, 10, 22, maxR };
            string[] quickNames = new string[] { L.T("quick_square"), L.T("quick_micro"), L.T("quick_std"), L.T("quick_round"), L.T("quick_pill") };
            for (int i = 0; i < quickVals.Length; i++)
            {
                double qv = quickVals[i];
                Button qb = new Button
                {
                    Content = quickNames[i],
                    Padding = new Thickness(10, 3, 10, 3),
                    Margin = new Thickness(3, 0, 3, 0),
                    FontSize = 11.5,
                    FontFamily = L.GetUiFontFamily(),
                    Background = MediaBrushes.White,
                    Foreground = new SolidColorBrush(MediaColor.FromRgb(82, 62, 122)),
                    BorderBrush = new SolidColorBrush(MediaColor.FromRgb(210, 198, 236)),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                qb.Click += delegate { slider.Value = qv; };
                pills.Children.Add(qb);
            }
            root.Children.Add(pills);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button cancelBtn = new Button
            {
                Content = L.T("cancel_restore"),
                Width = 84,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                Background = MediaBrushes.White,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(90, 74, 120)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(210, 198, 232)),
                BorderThickness = new Thickness(1),
                IsCancel = true,
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += delegate { confirmed = false; dlg.Close(); };

            Button okBtn = new Button
            {
                Content = L.T("apply"),
                Width = 96,
                Height = 30,
                FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(MediaColor.FromRgb(138, 96, 224)),
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0),
                IsDefault = true,
                Cursor = Cursors.Hand
            };
            okBtn.Click += delegate
            {
                confirmed = true;
                SetCornerRadius(Math.Round(slider.Value), true);
                dlg.Close();
            };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(okBtn);
            root.Children.Add(btnRow);
            dlg.Content = root;

            dlg.Closed += delegate
            {
                if (!confirmed)
                {
                    SetCornerRadius(origR, false);
                }
            };

            _isModalDialogOpen = true;
            try
            {
                dlg.ShowDialog();
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }
    }
}
