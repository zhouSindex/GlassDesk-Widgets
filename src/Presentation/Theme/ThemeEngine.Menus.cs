using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        public static void PopulateWpfThemeMenus(
            MenuItem colorMenu,
            MenuItem frostMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply,
            Action onOpenCustomPicker,
            Action onOpenCustomOpacitySlider)
        {
            colorMenu.Items.Clear();
            frostMenu.Items.Clear();

            for (int i = 0; i < Presets.Length; i++)
            {
                ColorPresetDef preset = Presets[i];
                MenuItem mi = new MenuItem();
                mi.Header = L.T("preset_" + preset.Key);
                mi.IsCheckable = true;
                mi.IsChecked = string.Equals(activeTheme.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                mi.Icon = CreateSwatchIcon(preset.R, preset.G, preset.B);
                mi.Click += delegate
                {
                    ThemeSettings next = activeTheme.Clone();
                    next.ColorPreset = preset.Key;
                    onApply(next, syncAll, syncTaskbar);
                };
                colorMenu.Items.Add(mi);
            }

            colorMenu.Items.Add(new Separator());

            byte cr, cg, cb;
            TryParseHexRgb(activeTheme.CustomHex, out cr, out cg, out cb);
            MenuItem customMi = new MenuItem();
            customMi.Header = L.T("custom_color");
            customMi.IsCheckable = true;
            customMi.IsChecked = string.Equals(activeTheme.ColorPreset, "custom", StringComparison.OrdinalIgnoreCase);
            customMi.Icon = CreateSwatchIcon(cr, cg, cb);
            customMi.Click += delegate
            {
                if (onOpenCustomPicker != null)
                {
                    onOpenCustomPicker();
                    return;
                }
            };
            colorMenu.Items.Add(customMi);

            colorMenu.Items.Add(new Separator());

            MenuItem syncAllMi = new MenuItem();
            syncAllMi.Header = L.T("sync_all");
            syncAllMi.IsCheckable = true;
            syncAllMi.IsChecked = syncAll;
            syncAllMi.Click += delegate { onApply(activeTheme.Clone(), !syncAll, syncTaskbar); };
            colorMenu.Items.Add(syncAllMi);

            MenuItem syncTbMi = new MenuItem();
            syncTbMi.Header = L.T("sync_taskbar");
            syncTbMi.IsCheckable = true;
            syncTbMi.IsChecked = syncTaskbar;
            syncTbMi.Click += delegate { onApply(activeTheme.Clone(), syncAll, !syncTaskbar); };
            colorMenu.Items.Add(syncTbMi);

            AddFrostOption(frostMenu, L.T("frost_ice"), "ice", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_clear"), "clear", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_soft"), "soft", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_rich"), "rich", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_none"), "none", activeTheme, syncAll, syncTaskbar, onApply);
            if (onOpenCustomOpacitySlider != null)
            {
                frostMenu.Items.Add(new Separator());
                int curPct = GetEffectiveOpacityPercent(activeTheme);
                MenuItem custOpMi = new MenuItem
                {
                    Header = L.F("frost_custom_slider", curPct),
                    IsCheckable = true,
                    IsChecked = string.Equals(activeTheme.FrostLevel, "custom", StringComparison.OrdinalIgnoreCase)
                };
                custOpMi.Click += delegate { onOpenCustomOpacitySlider(); };
                frostMenu.Items.Add(custOpMi);
            }
        }

        public static void PopulateWpfBorderMenu(
            MenuItem borderMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply,
            Action onOpenCustomBorderPicker,
            Action onOpenCustomFeatherSlider)
        {
            borderMenu.Items.Clear();
            string curMode = activeTheme.BorderMode ?? "normal";

            MenuItem normalMi = new MenuItem
            {
                Header = L.T("border_normal"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "normal", StringComparison.OrdinalIgnoreCase)
            };
            normalMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "normal";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(normalMi);

            byte bcr, bcg, bcb;
            if (!TryParseHexRgb(activeTheme.BorderCustomHex, out bcr, out bcg, out bcb))
            {
                bcr = 255; bcg = 255; bcb = 255;
            }
            MenuItem customBorderMi = new MenuItem
            {
                Header = L.T("border_custom"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "custom", StringComparison.OrdinalIgnoreCase),
                Icon = CreateSwatchIcon(bcr, bcg, bcb)
            };
            customBorderMi.Click += delegate
            {
                if (onOpenCustomBorderPicker != null) onOpenCustomBorderPicker();
            };
            borderMenu.Items.Add(customBorderMi);

            MenuItem featherMi = new MenuItem
            {
                Header = L.T("border_feather"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "feather", StringComparison.OrdinalIgnoreCase)
            };
            featherMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "feather";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(featherMi);

            MenuItem sidelessMi = new MenuItem
            {
                Header = L.T("border_sideless"),
                IsCheckable = true,
                IsChecked = IsSidelessBorder(curMode)
            };
            sidelessMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "sideless";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(sidelessMi);

            MenuItem laceSub = new MenuItem { Header = L.T("border_lace_menu") };
            bool isLaceActive = IsLaceBorder(curMode);
            string curLace = NormalizeLaceStyle(activeTheme.BorderLaceStyle);
            for (int li = 0; li < AllLaceStyleKeys.Length; li++)
            {
                string lk = AllLaceStyleKeys[li];
                MenuItem lmi = new MenuItem
                {
                    Header = L.T("lace_" + lk),
                    IsCheckable = true,
                    IsChecked = isLaceActive && string.Equals(curLace, lk, StringComparison.OrdinalIgnoreCase)
                };
                lmi.Click += delegate
                {
                    ThemeSettings next = activeTheme.Clone();
                    next.BorderMode = "lace";
                    next.BorderLaceStyle = lk;
                    onApply(next, syncAll, syncTaskbar);
                };
                laceSub.Items.Add(lmi);
            }
            if (onOpenCustomBorderPicker != null)
            {
                laceSub.Items.Add(new Separator());
                MenuItem laceColMi = new MenuItem
                {
                    Header = L.T("border_lace_color"),
                    Icon = CreateSwatchIcon(bcr, bcg, bcb)
                };
                laceColMi.Click += delegate
                {
                    if (!IsLaceBorder(activeTheme.BorderMode))
                    {
                        ThemeSettings next = activeTheme.Clone();
                        next.BorderMode = "lace";
                        onApply(next, syncAll, syncTaskbar);
                    }
                    onOpenCustomBorderPicker();
                };
                laceSub.Items.Add(laceColMi);

                MenuItem laceAutoMi = new MenuItem { Header = L.T("border_lace_auto_color") };
                laceAutoMi.Click += delegate
                {
                    ThemeSettings next = activeTheme.Clone();
                    next.BorderMode = "lace";
                    next.BorderCustomHex = "#FFFFFF";
                    onApply(next, syncAll, syncTaskbar);
                };
                laceSub.Items.Add(laceAutoMi);
            }
            borderMenu.Items.Add(laceSub);

            borderMenu.Items.Add(new Separator());

            MenuItem blendSub = new MenuItem { Header = L.T("border_blend_menu") };
            AddFeatherBlendOption(blendSub, L.T("blend_30"), 30, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_55"), 55, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_80"), 80, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_100"), 100, activeTheme, syncAll, syncTaskbar, onApply);
            if (onOpenCustomFeatherSlider != null)
            {
                blendSub.Items.Add(new Separator());
                MenuItem sliderMi = new MenuItem
                {
                    Header = L.F("blend_custom_slider", Math.Max(0, Math.Min(100, activeTheme.FeatherBlend))),
                    IsCheckable = true,
                    IsChecked = string.Equals(curMode, "feather", StringComparison.OrdinalIgnoreCase) || IsSidelessBorder(curMode)
                };
                sliderMi.Click += delegate { onOpenCustomFeatherSlider(); };
                blendSub.Items.Add(sliderMi);
            }
            borderMenu.Items.Add(blendSub);
        }

        public static void PopulateWpfMaterialMenu(
            MenuItem materialMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            materialMenu.Items.Clear();
            bool isLiquid = IsLiquidMaterial(activeTheme);

            MenuItem frostedMi = new MenuItem
            {
                Header = L.T("mat_frosted"),
                IsCheckable = true,
                IsChecked = !isLiquid
            };
            frostedMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.GlassMaterial = "frosted";
                onApply(next, syncAll, syncTaskbar);
            };
            materialMenu.Items.Add(frostedMi);

            MenuItem liquidMi = new MenuItem
            {
                Header = L.T("mat_liquid"),
                IsCheckable = true,
                IsChecked = isLiquid
            };
            liquidMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.GlassMaterial = "liquid";
                onApply(next, syncAll, syncTaskbar);
            };
            materialMenu.Items.Add(liquidMi);
        }

        public static void PopulateWpfLanguageMenu(MenuItem langMenu, Action<string> onSelectLang)
        {
            langMenu.Items.Clear();
            for (int i = 0; i < L.Languages.Length; i++)
            {
                LanguageDef lang = L.Languages[i];
                MenuItem mi = new MenuItem
                {
                    Header = lang.NativeName,
                    IsCheckable = true,
                    IsChecked = string.Equals(L.CurrentLanguage, lang.Code, StringComparison.OrdinalIgnoreCase)
                };
                mi.Click += delegate
                {
                    if (onSelectLang != null) onSelectLang(lang.Code);
                };
                langMenu.Items.Add(mi);
            }
        }

        private static void AddFeatherBlendOption(
            MenuItem parent,
            string label,
            int blend,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            bool isFeatherOrSideless = string.Equals(activeTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase) || IsSidelessBorder(activeTheme.BorderMode);
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = isFeatherOrSideless && activeTheme.FeatherBlend == blend
            };
            mi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                if (!IsSidelessBorder(next.BorderMode)) next.BorderMode = "feather";
                next.FeatherBlend = blend;
                onApply(next, syncAll, syncTaskbar);
            };
            parent.Items.Add(mi);
        }

        private static void AddFrostOption(
            MenuItem parent,
            string label,
            string key,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = string.Equals(activeTheme.FrostLevel, key, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.FrostLevel = key;
                onApply(next, syncAll, syncTaskbar);
            };
            parent.Items.Add(mi);
        }

        private static UIElement CreateSwatchIcon(byte r, byte g, byte b)
        {
            Border bdr = new Border();
            bdr.Width = 14;
            bdr.Height = 14;
            bdr.CornerRadius = new CornerRadius(4);
            bdr.Background = new SolidColorBrush(MediaColor.FromRgb(r, g, b));
            bdr.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(140, 120, 120, 130));
            bdr.BorderThickness = new Thickness(1);
            return bdr;
        }
    }
}
