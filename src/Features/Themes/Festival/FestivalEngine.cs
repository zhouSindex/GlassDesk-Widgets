using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public class FestivalPalette
    {
        public string Key { get; set; }
        public byte BaseR { get; set; }
        public byte BaseG { get; set; }
        public byte BaseB { get; set; }
        public byte TopR { get; set; }
        public byte TopG { get; set; }
        public byte TopB { get; set; }
        public byte BorderR { get; set; }
        public byte BorderG { get; set; }
        public byte BorderB { get; set; }
        public byte AccentR { get; set; }
        public byte AccentG { get; set; }
        public byte AccentB { get; set; }
        public MediaColor PrimaryText { get; set; }
        public MediaColor SecondaryText { get; set; }
    }

    public static class FestivalEngine
    {
        public static readonly string[] AllFestivalKeys = new string[]
        {
            "ocean",
            "starry",
            "spring_festival",
            "new_year",
            "valentine",
            "sakura",
            "mid_autumn",
            "halloween",
            "christmas",
            "naiwa",
            "minecraft"
        };

        public static FestivalSettings ActiveSettings { get; set; }

        /// <summary>
        /// Non-persisted live preview override while SettingsWindow is previewing theme edits on desktop.
        /// </summary>
        public static FestivalSettings PreviewSettings { get; set; }

        public static FestivalSettings EffectiveSettings
        {
            get { return PreviewSettings ?? ActiveSettings; }
        }

        public static int NormalizeDecorScalePercent(int pct)
        {
            if (pct <= 0) return 60;
            if (pct < 60) return 60;
            if (pct > 150) return 150;
            return pct;
        }

        public static double GetDecorScaleFactor()
        {
            FestivalSettings eff = EffectiveSettings;
            int pct = (eff != null) ? NormalizeDecorScalePercent(eff.DecorScalePercent) : 60;
            return pct / 100.0;
        }

        public static string DetectEffectiveRegion(FestivalSettings cfg)
        {
            if (cfg != null && !string.IsNullOrEmpty(cfg.RegionOverride) &&
                !string.Equals(cfg.RegionOverride, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return cfg.RegionOverride.ToUpperInvariant();
            }
            try
            {
                string iso = RegionInfo.CurrentRegion.TwoLetterISORegionName;
                if (!string.IsNullOrEmpty(iso)) return iso.ToUpperInvariant();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEngine"); }
            return "GLOBAL";
        }

        private static bool IsEastOrSEAsiaRegion(string region)
        {
            if (string.IsNullOrEmpty(region)) return false;
            return region == "CN" || region == "TW" || region == "HK" || region == "MO" ||
                   region == "SG" || region == "MY" || region == "VN" || region == "KR";
        }

        private static bool TryGetChineseLunarMonthDay(DateTime dt, out int lunarMonth, out int lunarDay, out bool isLeapMonth)
        {
            lunarMonth = 0;
            lunarDay = 0;
            isLeapMonth = false;
            try
            {
                ChineseLunisolarCalendar cal = new ChineseLunisolarCalendar();
                int y = cal.GetYear(dt);
                int rawMonth = cal.GetMonth(dt);
                int day = cal.GetDayOfMonth(dt);
                int leap = cal.GetLeapMonth(y);
                if (leap > 0)
                {
                    if (rawMonth == leap)
                    {
                        isLeapMonth = true;
                        lunarMonth = rawMonth - 1;
                    }
                    else if (rawMonth > leap)
                    {
                        lunarMonth = rawMonth - 1;
                    }
                    else
                    {
                        lunarMonth = rawMonth;
                    }
                }
                else
                {
                    lunarMonth = rawMonth;
                }
                lunarDay = day;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string DetectAutoFestivalKey(DateTime now, string regionCode)
        {
            int month = now.Month;
            int day = now.Day;
            bool eastAsia = IsEastOrSEAsiaRegion(regionCode);
            bool japanOrKorea = (regionCode == "JP" || regionCode == "KR");

            int lm, ld;
            bool isLeap;
            if ((eastAsia || japanOrKorea) && TryGetChineseLunarMonthDay(now, out lm, out ld, out isLeap) && !isLeap)
            {
                if (eastAsia && ((lm == 12 && ld >= 23) || (lm == 1 && ld <= 15)))
                {
                    return "spring_festival";
                }
                if (lm == 8 && ld >= 10 && ld <= 17)
                {
                    return "mid_autumn";
                }
            }

            if ((month == 12 && day >= 29) || (month == 1 && day <= 4)) return "new_year";
            if (month == 2 && day >= 11 && day <= 16) return "valentine";
            if ((month == 3 && day >= 20) || (month == 4 && day <= 22)) return "sakura";
            if ((month == 10 && day >= 24) || (month == 11 && day <= 2)) return "halloween";
            if (month == 12 && day >= 1 && day <= 28) return "christmas";

            return "none";
        }

        public static bool IsBtthKey(string key)
        {
            return string.Equals(key, "btth", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsBtthActive()
        {
            return IsBtthKey(GetCurrentActiveKey());
        }

        public static string ResolveActiveFestivalKey(FestivalSettings cfg)
        {
            if (cfg == null || !cfg.Enabled) return "none";
            string mode = cfg.Mode ?? "auto";
            if (string.Equals(mode, "auto", StringComparison.OrdinalIgnoreCase))
            {
                string region = DetectEffectiveRegion(cfg);
                return DetectAutoFestivalKey(DateTime.Now, region);
            }
            // Dedicated Theme Store flagship engine key (intentionally excluded from the 10-item Festival dropdown)
            if (IsBtthKey(mode)) return "btth";
            for (int i = 0; i < AllFestivalKeys.Length; i++)
            {
                if (string.Equals(mode, AllFestivalKeys[i], StringComparison.OrdinalIgnoreCase))
                {
                    return AllFestivalKeys[i];
                }
            }
            return "none";
        }

        public static string GetCurrentActiveKey()
        {
            return ResolveActiveFestivalKey(EffectiveSettings);
        }

        public static FestivalPalette GetCurrentActivePalette()
        {
            return GetPalette(GetCurrentActiveKey());
        }

        public static FestivalPalette GetPalette(string key)
        {
            return GetPalette(key, null);
        }

        public static FestivalPalette GetPalette(string key, bool? starryIsDayOverride)
        {
            if (string.IsNullOrEmpty(key) || string.Equals(key, "none", StringComparison.OrdinalIgnoreCase)) return null;

            if (OceanTheme.Is(key))
                return MakePalette("ocean", 4, 22, 52, 9, 78, 106, 116, 231, 239, 84, 242, 219,
                    MediaColor.FromRgb(241, 255, 255), MediaColor.FromRgb(190, 230, 248));
            if (StarryThemeRenderer.IsStarryKey(key))
            {
                bool isDay = starryIsDayOverride.HasValue ? starryIsDayOverride.Value : StarryThemeRenderer.IsCurrentDay();
                return StarryThemeRenderer.CreatePalette(isDay);
            }
            if (IsBtthKey(key))
            {
                // BTTH Flame Lotus cold-indigo glass (#1B2839 / #101926) + #728DA2 border + #99A7FF accent + #E8F0F8 / #B7C8D9 text
                return MakePalette("btth", 16, 25, 38, 27, 40, 57, 114, 141, 162, 153, 167, 255,
                    MediaColor.FromArgb(250, 232, 240, 248), MediaColor.FromArgb(228, 183, 200, 217));
            }
            if (string.Equals(key, "christmas", StringComparison.OrdinalIgnoreCase))
            {
                return MakePalette("christmas", 16, 60, 46, 32, 92, 68, 240, 202, 114, 204, 46, 58,
                    MediaColor.FromArgb(248, 255, 253, 245), MediaColor.FromArgb(215, 248, 224, 168));
            }
            if (string.Equals(key, "spring_festival", StringComparison.OrdinalIgnoreCase))
            {
                return MakePalette("spring_festival", 132, 20, 26, 174, 34, 38, 254, 212, 98, 232, 162, 36,
                    MediaColor.FromArgb(250, 255, 248, 226), MediaColor.FromArgb(225, 255, 222, 138));
            }
            if (string.Equals(key, "new_year", StringComparison.OrdinalIgnoreCase))
            {
                return MakePalette("new_year", 20, 30, 70, 38, 54, 114, 248, 218, 134, 232, 184, 78,
                    MediaColor.FromArgb(248, 252, 252, 255), MediaColor.FromArgb(220, 248, 222, 152));
            }
            if (string.Equals(key, "valentine", StringComparison.OrdinalIgnoreCase))
            {
                return MakePalette("valentine", 118, 28, 66, 162, 48, 94, 255, 190, 214, 236, 86, 138,
                    MediaColor.FromArgb(250, 255, 246, 250), MediaColor.FromArgb(222, 255, 206, 224));
            }
            if (string.Equals(key, "sakura", StringComparison.OrdinalIgnoreCase))
            {
                return MakePalette("sakura", 116, 54, 92, 162, 86, 130, 255, 206, 228, 246, 148, 188,
                    MediaColor.FromArgb(250, 255, 248, 252), MediaColor.FromArgb(225, 255, 218, 234));
            }
            if (string.Equals(key, "mid_autumn", StringComparison.OrdinalIgnoreCase))
            {
                return MakePalette("mid_autumn", 18, 38, 72, 32, 60, 108, 250, 220, 136, 238, 184, 72,
                    MediaColor.FromArgb(248, 255, 251, 238), MediaColor.FromArgb(220, 250, 224, 152));
            }
            if (string.Equals(key, "halloween", StringComparison.OrdinalIgnoreCase))
            {
                return MakePalette("halloween", 42, 20, 70, 68, 32, 106, 255, 150, 44, 238, 114, 28,
                    MediaColor.FromArgb(248, 255, 244, 228), MediaColor.FromArgb(225, 255, 186, 104));
            }
            if (string.Equals(key, "naiwa", StringComparison.OrdinalIgnoreCase))
            {
                // Electric Naiwa butter-gold & frog-lime meme palette
                return MakePalette("naiwa", 136, 104, 18, 184, 148, 28, 246, 255, 110, 134, 232, 74,
                    MediaColor.FromArgb(250, 255, 253, 242), MediaColor.FromArgb(225, 242, 255, 154));
            }
            if (string.Equals(key, "minecraft", StringComparison.OrdinalIgnoreCase))
            {
                // Minecraft Overworld grass green + diamond cyan border + XP orb neon lime
                return MakePalette("minecraft", 34, 66, 36, 56, 108, 48, 86, 234, 226, 156, 246, 74,
                    MediaColor.FromArgb(250, 255, 255, 255), MediaColor.FromArgb(225, 186, 255, 116));
            }
            return null;
        }

        private static FestivalPalette MakePalette(
            string key,
            byte baseR, byte baseG, byte baseB,
            byte topR, byte topG, byte topB,
            byte borderR, byte borderG, byte borderB,
            byte accR, byte accG, byte accB,
            MediaColor primaryText, MediaColor secondaryText)
        {
            FestivalPalette p = new FestivalPalette();
            p.Key = key;
            p.BaseR = baseR; p.BaseG = baseG; p.BaseB = baseB;
            p.TopR = topR; p.TopG = topG; p.TopB = topB;
            p.BorderR = borderR; p.BorderG = borderG; p.BorderB = borderB;
            p.AccentR = accR; p.AccentG = accG; p.AccentB = accB;
            p.PrimaryText = primaryText;
            p.SecondaryText = secondaryText;
            return p;
        }

        public static string GetAutoDetectionSummary(FestivalSettings cfg)
        {
            string region = DetectEffectiveRegion(cfg);
            string autoKey = DetectAutoFestivalKey(DateTime.Now, region);
            string festName = L.T("fest_name_" + autoKey);
            return string.Format("{0} · {1}", region, festName);
        }

        public static void PopulateWpfFestivalMenu(
            MenuItem festivalMenu,
            FestivalSettings cfg,
            Action<bool, string> onChange)
        {
            festivalMenu.Items.Clear();
            bool enabled = (cfg != null && cfg.Enabled);
            string mode = (cfg != null && !string.IsNullOrEmpty(cfg.Mode)) ? cfg.Mode : "auto";

            MenuItem enableMi = new MenuItem
            {
                Header = L.T("fest_enable"),
                IsCheckable = true,
                IsChecked = enabled
            };
            enableMi.Click += delegate { if (onChange != null) onChange(!enabled, mode); };
            festivalMenu.Items.Add(enableMi);

            festivalMenu.Items.Add(new Separator());

            MenuItem autoMi = new MenuItem
            {
                Header = L.F("fest_mode_auto", GetAutoDetectionSummary(cfg)),
                IsCheckable = true,
                IsChecked = enabled && string.Equals(mode, "auto", StringComparison.OrdinalIgnoreCase)
            };
            autoMi.Click += delegate { if (onChange != null) onChange(true, "auto"); };
            festivalMenu.Items.Add(autoMi);

            festivalMenu.Items.Add(new Separator());

            for (int i = 0; i < AllFestivalKeys.Length; i++)
            {
                string fk = AllFestivalKeys[i];
                if (i == 7) festivalMenu.Items.Add(new Separator());
                FestivalPalette pal = GetPalette(fk);
                MenuItem mi = new MenuItem
                {
                    Header = L.T("fest_mode_" + fk),
                    IsCheckable = true,
                    IsChecked = enabled && string.Equals(mode, fk, StringComparison.OrdinalIgnoreCase)
                };
                if (pal != null)
                {
                    mi.Icon = CreateMiniSwatch(pal.BaseR, pal.BaseG, pal.BaseB, pal.BorderR, pal.BorderG, pal.BorderB);
                }
                mi.Click += delegate { if (onChange != null) onChange(true, fk); };
                festivalMenu.Items.Add(mi);
            }

            if (enabled && string.Equals(mode, "naiwa", StringComparison.OrdinalIgnoreCase))
            {
                festivalMenu.Items.Add(new Separator());
                MenuItem laughNowMi = new MenuItem { Header = L.T("fest_naiwa_trigger") };
                laughNowMi.Click += delegate { NaiwaAudioPlayer.PlayThunderLaugh(); };
                festivalMenu.Items.Add(laughNowMi);

                MenuItem packSub = new MenuItem { Header = L.T("fest_naiwa_pack") };
                for (int c = 0; c < NaiwaAudioPlayer.Clips.Length; c++)
                {
                    int clipIdx = c;
                    MenuItem clipMi = new MenuItem { Header = NaiwaAudioPlayer.Clips[c].Label };
                    clipMi.Click += delegate { NaiwaAudioPlayer.PlayClipByIndex(clipIdx); };
                    packSub.Items.Add(clipMi);
                }
                festivalMenu.Items.Add(packSub);
            }

            festivalMenu.Items.Add(new Separator());

            MenuItem noteMi = new MenuItem
            {
                Header = L.T("fest_note_opacity"),
                IsEnabled = false
            };
            festivalMenu.Items.Add(noteMi);
        }

        private static Border CreateMiniSwatch(byte r, byte g, byte b, byte br, byte bg, byte bb)
        {
            return new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(MediaColor.FromRgb(r, g, b)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(br, bg, bb)),
                BorderThickness = new Thickness(1.2)
            };
        }
    }
}
