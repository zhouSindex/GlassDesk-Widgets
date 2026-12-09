using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaPoint = System.Windows.Point;
using MediaPath = System.Windows.Shapes.Path;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    public class NaiwaClipDef
    {
        public string ResourceName { get; set; }
        public string FileName { get; set; }
        public string Label { get; set; }
        public int Weight { get; set; }

        public NaiwaClipDef(string resName, string fileName, string label, int weight)
        {
            ResourceName = resName;
            FileName = fileName;
            Label = label;
            Weight = weight;
        }
    }

    public static class NaiwaAudioPlayer
    {
        public static readonly NaiwaClipDef[] Clips = new NaiwaClipDef[]
        {
            new NaiwaClipDef("GlassDesk.naiwa_main.mp3",    "naiwa_main.mp3",    "祖传正版 · 雷霆奶蛙大笑", 3),
            new NaiwaClipDef("GlassDesk.naiwa_laugh01.mp3", "naiwa_laugh01.mp3", "进阶狂笑 · 魔性停不下来", 2),
            new NaiwaClipDef("GlassDesk.naiwa_extra.mp3",   "naiwa_extra.mp3",   "捧腹摇摆 · 经典短笑原声", 2),
            new NaiwaClipDef("GlassDesk.naiwa_clip02.mp3",  "naiwa_clip02.mp3",  "原声切片 · 咯咯怪笑 #1",  1),
            new NaiwaClipDef("GlassDesk.naiwa_clip03.mp3",  "naiwa_clip03.mp3",  "原声切片 · 蓄力狂笑 #2",  1),
            new NaiwaClipDef("GlassDesk.naiwa_clip04.mp3",  "naiwa_clip04.mp3",  "原声切片 · 高能爆发 #3",  1),
            new NaiwaClipDef("GlassDesk.naiwa_clip05.mp3",  "naiwa_clip05.mp3",  "原声切片 · 灵魂短笑 #4",  1),
            new NaiwaClipDef("GlassDesk.naiwa_clip13.mp3",  "naiwa_clip13.mp3",  "原声切片 · 终极暴走 #5",  1)
        };

        private static MediaPlayer _player;
        private static string _openedPath;
        private static int _lastClipIndex = -1;
        private static Random _rng = new Random();
        private static Dictionary<string, BitmapSource> _spriteCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private static Queue<string> _spriteCacheOrder = new Queue<string>();
        private const int MaxCachedSprites = 48;

        public static event Action OnThunderLaughTriggered;

        public static int SpriteCacheCount
        {
            get { return _spriteCache.Count; }
        }

        public static void ClearSpriteCache()
        {
            _spriteCache.Clear();
            _spriteCacheOrder.Clear();
        }

        public static BitmapSource LoadEmbeddedSprite(string resourceName)
        {
            BitmapSource cached;
            if (_spriteCache.TryGetValue(resourceName, out cached)) return cached;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[16384];
                        int r;
                        while ((r = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, r);
                        ms.Position = 0;
                        BitmapImage bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.StreamSource = ms;
                        bi.EndInit();
                        bi.Freeze();
                        while (_spriteCache.Count >= MaxCachedSprites && _spriteCacheOrder.Count > 0)
                        {
                            string oldest = _spriteCacheOrder.Dequeue();
                            _spriteCache.Remove(oldest);
                        }
                        _spriteCache[resourceName] = bi;
                        _spriteCacheOrder.Enqueue(resourceName);
                        return bi;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static string EnsureExtractedClip(NaiwaClipDef clip)
        {
            if (clip == null) return null;
            try
            {
                string audioDir = System.IO.Path.Combine(AppDataStore.DataDir, "audio");
                AppDataStore.EnsureDirectory(audioDir);
                string target = System.IO.Path.Combine(audioDir, clip.FileName);

                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream res = asm.GetManifestResourceStream(clip.ResourceName))
                {
                    if (res != null)
                    {
                        bool needWrite = !File.Exists(target) || (new FileInfo(target).Length != res.Length);
                        if (needWrite)
                        {
                            using (FileStream fs = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.Read))
                            {
                                byte[] buf = new byte[16384];
                                int read;
                                while ((read = res.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, read);
                            }
                        }
                        return target;
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEngine"); }
            return null;
        }

        public static void PlayThunderLaugh()
        {
            // Weighted random pick across all 8 authentic clips (avoid immediate repeat when possible)
            int totalWeight = 0;
            for (int i = 0; i < Clips.Length; i++) totalWeight += Clips[i].Weight;

            int chosenIdx = 0;
            for (int tries = 0; tries < 4; tries++)
            {
                int roll = _rng.Next(totalWeight);
                int acc = 0;
                for (int i = 0; i < Clips.Length; i++)
                {
                    acc += Clips[i].Weight;
                    if (roll < acc) { chosenIdx = i; break; }
                }
                if (chosenIdx != _lastClipIndex) break;
            }
            _lastClipIndex = chosenIdx;
            PlayClip(Clips[chosenIdx]);
        }

        public static void PlayClipByIndex(int index)
        {
            if (index < 0 || index >= Clips.Length) index = 0;
            _lastClipIndex = index;
            PlayClip(Clips[index]);
        }

        public static void ApplyVolumeLive()
        {
            try
            {
                if (_player != null)
                {
                    double vol = RenderPerformance.EffectiveAudioVolume;
                    _player.Volume = vol;
                    if (vol <= 0.001) _player.Stop();
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEngine"); }
        }

        private static void PlayClip(NaiwaClipDef clip)
        {
            try
            {
                double vol = RenderPerformance.EffectiveAudioVolume;
                if (vol <= 0.001) return;
                string mp3 = EnsureExtractedClip(clip);
                if (!string.IsNullOrEmpty(mp3) && File.Exists(mp3))
                {
                    if (_player == null)
                    {
                        _player = new MediaPlayer();
                        _player.MediaOpened += delegate
                        {
                            try
                            {
                                _player.Volume = RenderPerformance.EffectiveAudioVolume;
                                _player.Position = TimeSpan.Zero;
                                _player.Play();
                            }
                            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEngine"); }
                        };
                    }

                    if (!string.Equals(_openedPath, mp3, StringComparison.OrdinalIgnoreCase))
                    {
                        _openedPath = mp3;
                        _player.Stop();
                        _player.Open(new Uri(mp3, UriKind.Absolute));
                    }
                    else
                    {
                        _player.Volume = vol;
                        _player.Position = TimeSpan.Zero;
                        _player.Play();
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEngine"); }

            Action handler = OnThunderLaughTriggered;
            if (handler != null)
            {
                try { handler(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEngine"); }
            }
        }
    }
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

    public class FestivalVisualLayer
    {
        private class SwingGlowNode
        {
            public FrameworkElement Halo;
            public FrameworkElement InnerGlow;
            public FrameworkElement Core;
            public RotateTransform SwayTransform;
            public TranslateTransform BobTransform;
            public double Phase;
            public double Speed;
            public double BaseHaloOpacity;
            public double SwayAmp;
            public double BobAmp;
        }

        private class ParticleNode
        {
            public UIElement Visual;
            public TranslateTransform Translate;
            public RotateTransform Rotate;
            public ScaleTransform Scale;
            public double X;
            public double Y;
            public double Vx;
            public double Vy;
            public double DriftAmp;
            public double DriftFreq;
            public double DriftPhase;
            public double BaseX;
            public double RotSpeed;
            public double Angle;
            public double BaseOpacity;
            public double TwinklePhase;
            public double TwinkleSpeed;
            public double LifePhase;
            public double LifeSpeed;
            // 0=rotating vertical drift, 1=smooth vertical drift, 2=twinkle sparkle,
            // 3=blooming firework burst, 4=horizontal glider (bat/sleigh/butterfly/cloud), 5=fluttering confetti ribbon
            public int Kind;
        }

        public Canvas BgCanvas { get; private set; }
        public Canvas FgCanvas { get; private set; }
        public Canvas InteractiveCanvas { get; private set; }

        private List<SwingGlowNode> _nodes = new List<SwingGlowNode>();
        private List<ParticleNode> _particles = new List<ParticleNode>();
        private List<ParticleNode> _burstParticles = new List<ParticleNode>();
        private FrameworkElement _ambientGlow;
        private FrameworkElement _watermarkGlow;
        private double _watermarkBaseOp = 0.24;
        private RotateTransform _clockMinHand;
        private RotateTransform _clockSecHand;

        // Interactive Naiwa authentic sprite animation state
        private double _naiwaLaughTimer = 0.0;
        private ScaleTransform _naiwaScale;
        private TranslateTransform _naiwaShake;
        private MediaImage _naiwaSpriteImg;
        private bool _naiwaHovered = false;
        private int _naiwaLaughPoseToggle = 0;
        private FrameworkElement _naiwaLightningOverlay;
        private double _naiwaCenterX = 0;
        private double _naiwaCenterY = 0;

        private string _activeKey = "none";
        private bool _starryIsDay = false;
        private StarryAmbientHostElement _starryAmbient;
        private double _starryAmbientAccum = 0.0;
        private BtthAmbientFlameHostElement _btthAmbient;
        private double _btthAmbientAccum = 0.0;
        private double _width = 0;
        private double _height = 0;
        private double _cornerRadius = 10;
        private bool _isFeathered = false;
        private Random _rng = new Random(20261225);

        public bool IsActive
        {
            get { return !string.Equals(_activeKey, "none", StringComparison.OrdinalIgnoreCase); }
        }

        public FestivalVisualLayer()
        {
            BgCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            FgCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            // Background = null allows empty space clicks to pass right through to app icons,
            // while clickable mascots (e.g. Naiwa) inside InteractiveCanvas still receive clicks!
            InteractiveCanvas = new Canvas { Background = null, ClipToBounds = true, Visibility = Visibility.Collapsed };
            NaiwaAudioPlayer.OnThunderLaughTriggered += HandleNaiwaThunderLaughEvent;
        }

        private void HandleNaiwaThunderLaughEvent()
        {
            if (!string.Equals(_activeKey, "naiwa", StringComparison.OrdinalIgnoreCase)) return;
            if (BgCanvas.Visibility != Visibility.Visible) return;
            _naiwaLaughTimer = 4.2;
            _naiwaLaughPoseToggle = (_naiwaLaughPoseToggle + 1) % 2;
            UpdateNaiwaSpriteVisual();
            SpawnNaiwaLaughBurst();
        }

        private void UpdateNaiwaSpriteVisual()
        {
            if (_naiwaSpriteImg == null) return;
            string resName;
            if (_naiwaLaughTimer > 0.0)
            {
                resName = (_naiwaLaughPoseToggle == 0) ? "GlassDesk.naiwa_cut_belly.png" : "GlassDesk.naiwa_cut_laugh.png";
            }
            else if (_naiwaHovered)
            {
                resName = "GlassDesk.naiwa_cut_heart.png";
            }
            else
            {
                resName = "GlassDesk.naiwa_cut_idle.png";
            }
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(resName);
            if (bmp != null) _naiwaSpriteImg.Source = bmp;
        }

        public void Configure(string festivalKey, int opacityPercent, double width, double height, double cornerRadius, bool isFeathered)
        {
            string key = string.IsNullOrEmpty(festivalKey) ? "none" : festivalKey;
            bool curStarryDay = StarryThemeRenderer.IsCurrentDay();
            bool needRebuild =
                !string.Equals(key, _activeKey, StringComparison.OrdinalIgnoreCase) ||
                (StarryThemeRenderer.IsStarryKey(key) && curStarryDay != _starryIsDay) ||
                Math.Abs(width - _width) > 3.0 ||
                Math.Abs(height - _height) > 3.0 ||
                Math.Abs(cornerRadius - _cornerRadius) > 3.0 ||
                (isFeathered != _isFeathered);

            _activeKey = key;
            _starryIsDay = curStarryDay;
            _width = width;
            _height = height;
            _cornerRadius = cornerRadius;
            _isFeathered = isFeathered;

            if (!IsActive || width < 40 || height < 40)
            {
                BgCanvas.Visibility = Visibility.Collapsed;
                FgCanvas.Visibility = Visibility.Collapsed;
                InteractiveCanvas.Visibility = Visibility.Collapsed;
                if (needRebuild) ClearAll();
                return;
            }

            if (needRebuild)
            {
                BuildScene(key, width, height, cornerRadius, isFeathered);
            }

            ApplyOpacityPercent(opacityPercent);
            BgCanvas.Visibility = Visibility.Visible;
            FgCanvas.Visibility = Visibility.Visible;
            InteractiveCanvas.Visibility = (InteractiveCanvas.Children.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ApplyOpacityPercent(int opacityPercent)
        {
            double frac = Math.Max(0.0, Math.Min(100.0, opacityPercent)) / 100.0;
            // Smooth continuous scaling across 0%..100%
            BgCanvas.Opacity = 0.16 + 0.84 * frac;
            FgCanvas.Opacity = 0.48 + 0.52 * frac;
            InteractiveCanvas.Opacity = 0.72 + 0.28 * frac;
        }

        private void ClearAll()
        {
            BgCanvas.Children.Clear();
            FgCanvas.Children.Clear();
            InteractiveCanvas.Children.Clear();
            _nodes.Clear();
            _particles.Clear();
            _burstParticles.Clear();
            _ambientGlow = null;
            _watermarkGlow = null;
            _clockMinHand = null;
            _clockSecHand = null;
            _naiwaScale = null;
            _naiwaShake = null;
            _naiwaSpriteImg = null;
            _naiwaHovered = false;
            _naiwaLightningOverlay = null;
            _naiwaLaughTimer = 0.0;
            _starryAmbient = null;
            _starryAmbientAccum = 0.0;
            _btthAmbient = null;
            _btthAmbientAccum = 0.0;
        }

        private void BuildScene(string key, double w, double h, double cornerRadius, bool isFeathered)
        {
            ClearAll();
            if (StarryThemeRenderer.IsStarryKey(key))
            {
                StarryAmbientHostElement host = new StarryAmbientHostElement();
                host.Configure(w, h, StarryThemeRenderer.IsCurrentDay());
                BgCanvas.Children.Add(host);
                _starryAmbient = host;
            }
            else if (FestivalEngine.IsBtthKey(key))
            {
                BtthAmbientFlameHostElement btthHost = new BtthAmbientFlameHostElement();
                FestivalSettings fset = FestivalEngine.EffectiveSettings;
                bool redM = (fset != null && fset.ReducedFlashMode);
                btthHost.Configure(w, h, redM);
                BgCanvas.Children.Add(btthHost);
                _btthAmbient = btthHost;
            }
            else if (string.Equals(key, "christmas", StringComparison.OrdinalIgnoreCase))
                BuildChristmasScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "spring_festival", StringComparison.OrdinalIgnoreCase))
                BuildSpringFestivalScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "new_year", StringComparison.OrdinalIgnoreCase))
                BuildNewYearScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "valentine", StringComparison.OrdinalIgnoreCase))
                BuildValentineScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "sakura", StringComparison.OrdinalIgnoreCase))
                BuildSakuraScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "mid_autumn", StringComparison.OrdinalIgnoreCase))
                BuildMidAutumnScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "halloween", StringComparison.OrdinalIgnoreCase))
                BuildHalloweenScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "naiwa", StringComparison.OrdinalIgnoreCase))
                BuildNaiwaScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "minecraft", StringComparison.OrdinalIgnoreCase))
                BuildMinecraftScene(w, h, cornerRadius, isFeathered);
        }

        // ==================== SHARED PRIMITIVES ====================

        private void AddTopAmbientWash(double w, double h, bool isTallBox, MediaColor inner, MediaColor mid, MediaColor outer)
        {
            Rectangle ambient = new Rectangle
            {
                Width = w,
                Height = Math.Min(h, isTallBox ? 190.0 : h * 0.90),
                IsHitTestVisible = false
            };
            RadialGradientBrush ambBrush = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.0),
                GradientOrigin = new MediaPoint(0.5, 0.0),
                RadiusX = 0.72,
                RadiusY = 0.95
            };
            ambBrush.GradientStops.Add(new GradientStop(inner, 0.0));
            ambBrush.GradientStops.Add(new GradientStop(mid, 0.48));
            ambBrush.GradientStops.Add(new GradientStop(outer, 1.0));
            ambBrush.Freeze();
            ambient.Fill = ambBrush;
            BgCanvas.Children.Add(ambient);
            _ambientGlow = ambient;
        }

        private void AddFairyBulb(double cx, double cy, MediaColor color, int idx)
        {
            double haloSize = 34.0;
            Ellipse halo = new Ellipse { Width = haloSize, Height = haloSize, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, color.R, color.G, color.B), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(40, color.R, color.G, color.B), 0.45));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, color.R, color.G, color.B), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - haloSize * 0.5);
            Canvas.SetTop(halo, cy - haloSize * 0.5);
            FgCanvas.Children.Add(halo);

            double innerSize = 13.0;
            Ellipse inner = new Ellipse { Width = innerSize, Height = innerSize, IsHitTestVisible = false };
            RadialGradientBrush ib = new RadialGradientBrush();
            ib.GradientStops.Add(new GradientStop(MediaColor.FromArgb(240, 255, 255, 255), 0.0));
            ib.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, color.R, color.G, color.B), 0.55));
            ib.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, color.R, color.G, color.B), 1.0));
            ib.Freeze();
            inner.Fill = ib;
            Canvas.SetLeft(inner, cx - innerSize * 0.5);
            Canvas.SetTop(inner, cy - innerSize * 0.5);
            FgCanvas.Children.Add(inner);

            Ellipse bulb = new Ellipse
            {
                Width = 4.5,
                Height = 5.8,
                Fill = new SolidColorBrush(MediaColor.FromArgb(245,
                    (byte)Math.Min(255, color.R + 55),
                    (byte)Math.Min(255, color.G + 55),
                    (byte)Math.Min(255, color.B + 55))),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(bulb, cx - 2.25);
            Canvas.SetTop(bulb, cy - 2.4);
            FgCanvas.Children.Add(bulb);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.InnerGlow = inner; node.Core = bulb;
            node.Phase = idx * 1.17 + _rng.NextDouble() * 1.5;
            node.Speed = 1.65 + (idx % 3) * 0.5;
            node.BaseHaloOpacity = 0.72;
            _nodes.Add(node);
        }

        private void AddSparkleParticle(double w, double h, MediaColor color, bool rise)
        {
            double sz = 4.0 + _rng.NextDouble() * 4.8;
            TranslateTransform tf = new TranslateTransform();
            Polygon glint = new Polygon
            {
                Points = new PointCollection(new MediaPoint[]
                {
                    new MediaPoint(sz * 0.5, 0), new MediaPoint(sz * 0.64, sz * 0.36),
                    new MediaPoint(sz, sz * 0.5), new MediaPoint(sz * 0.64, sz * 0.64),
                    new MediaPoint(sz * 0.5, sz), new MediaPoint(sz * 0.36, sz * 0.64),
                    new MediaPoint(0, sz * 0.5), new MediaPoint(sz * 0.36, sz * 0.36)
                }),
                Fill = new SolidColorBrush(color),
                IsHitTestVisible = false,
                RenderTransform = tf
            };
            double bx = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.48;
            glint.Opacity = baseOp;
            FgCanvas.Children.Add(glint);

            ParticleNode p = new ParticleNode();
            p.Visual = glint; p.Translate = tf; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = rise ? -(5.5 + _rng.NextDouble() * 7.5) : (6.0 + _rng.NextDouble() * 8.5);
            p.DriftAmp = 4.0 + _rng.NextDouble() * 7.5;
            p.DriftFreq = 0.85 + _rng.NextDouble() * 0.85;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.BaseOpacity = baseOp;
            p.TwinklePhase = _rng.NextDouble() * Math.PI * 2.0;
            p.TwinkleSpeed = 2.2 + _rng.NextDouble() * 2.6;
            p.Kind = 2;
            _particles.Add(p);
        }

        private void AddFireworkBurstParticle(double w, double h, MediaColor color)
        {
            double sz = 30.0 + _rng.NextDouble() * 20.0;
            double c = sz * 0.5;
            Canvas fw = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };

            Ellipse coreGlow = new Ellipse { Width = sz * 0.72, Height = sz * 0.72 };
            RadialGradientBrush rg = new RadialGradientBrush();
            rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, color.R, color.G, color.B), 0.0));
            rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, color.R, color.G, color.B), 1.0));
            rg.Freeze();
            coreGlow.Fill = rg;
            Canvas.SetLeft(coreGlow, c - sz * 0.36); Canvas.SetTop(coreGlow, c - sz * 0.36);
            fw.Children.Add(coreGlow);

            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                for (int r = 0; r < 12; r++)
                {
                    double ang = r * (Math.PI * 2.0 / 12.0);
                    double r0 = sz * 0.12;
                    double r1 = sz * ((r % 2 == 0) ? 0.46 : 0.32);
                    ctx.BeginFigure(new MediaPoint(c + Math.Cos(ang) * r0, c + Math.Sin(ang) * r0), false, false);
                    ctx.LineTo(new MediaPoint(c + Math.Cos(ang) * r1, c + Math.Sin(ang) * r1), true, false);
                }
            }
            geo.Freeze();
            SolidColorBrush rayBrush = new SolidColorBrush(MediaColor.FromArgb(240,
                (byte)Math.Min(255, color.R + 45), (byte)Math.Min(255, color.G + 45), (byte)Math.Min(255, color.B + 45)));
            rayBrush.Freeze();
            fw.Children.Add(new MediaPath
            {
                Data = geo, Stroke = rayBrush, StrokeThickness = 1.25,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });

            TranslateTransform tf = new TranslateTransform();
            ScaleTransform sc = new ScaleTransform(0.3, 0.3, c, c);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(sc); tg.Children.Add(tf);
            fw.RenderTransform = tg;

            double bx = 22.0 + _rng.NextDouble() * Math.Max(20.0, w - 44.0 - sz);
            double by = 10.0 + _rng.NextDouble() * Math.Max(16.0, h * 0.65 - sz * 0.5);
            tf.X = bx; tf.Y = by;
            FgCanvas.Children.Add(fw);

            ParticleNode p = new ParticleNode();
            p.Visual = fw; p.Translate = tf; p.Scale = sc;
            p.BaseX = bx; p.X = bx; p.Y = by;
            p.LifePhase = _rng.NextDouble();
            p.LifeSpeed = 0.28 + _rng.NextDouble() * 0.18;
            p.BaseOpacity = 0.80;
            p.Kind = 3;
            _particles.Add(p);
        }

        private void AddSoftBokehOrb(double w, double h, MediaColor coreColor, MediaColor haloColor, bool rise)
        {
            double sz = 4.0 + _rng.NextDouble() * 6.5;
            TranslateTransform tf = new TranslateTransform();
            Ellipse orb = new Ellipse { Width = sz, Height = sz, IsHitTestVisible = false, RenderTransform = tf };
            RadialGradientBrush rb = new RadialGradientBrush();
            rb.GradientStops.Add(new GradientStop(coreColor, 0.0));
            rb.GradientStops.Add(new GradientStop(haloColor, 0.55));
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, haloColor.R, haloColor.G, haloColor.B), 1.0));
            rb.Freeze();
            orb.Fill = rb;

            double bx = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.32 + _rng.NextDouble() * 0.44;
            orb.Opacity = baseOp;
            FgCanvas.Children.Add(orb);

            ParticleNode p = new ParticleNode();
            p.Visual = orb; p.Translate = tf; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = rise ? -(8.0 + _rng.NextDouble() * 12.0) : (10.0 + _rng.NextDouble() * 16.0);
            p.DriftAmp = 4.0 + _rng.NextDouble() * 8.0;
            p.DriftFreq = 0.6 + _rng.NextDouble() * 0.85;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.BaseOpacity = baseOp;
            p.Kind = 1;
            _particles.Add(p);
        }

        // ==================== 1. CHRISTMAS (圣诞节：松枝金铃、拐杖糖、圣诞礼盒、圣诞雪橇、六瓣枝晶雪花) ====================

        private void BuildChristmasScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(74, 255, 206, 110),
                MediaColor.FromArgb(26, 232, 82, 92),
                MediaColor.FromArgb(0, 20, 68, 52));

            // Bottom snowbank + mini wrapped gift boxes perched on the snow!
            if (!isFeathered)
            {
                double snowH = isTallBox ? 34.0 : 18.0;
                PathFigure snowFig = new PathFigure { StartPoint = new MediaPoint(0, h) };
                snowFig.Segments.Add(new LineSegment(new MediaPoint(0, h - snowH * 0.55), true));
                snowFig.Segments.Add(new BezierSegment(
                    new MediaPoint(w * 0.25, h - snowH * 1.10),
                    new MediaPoint(w * 0.48, h - snowH * 0.22),
                    new MediaPoint(w * 0.72, h - snowH * 0.85), true));
                snowFig.Segments.Add(new QuadraticBezierSegment(
                    new MediaPoint(w * 0.88, h - snowH * 1.05),
                    new MediaPoint(w, h - snowH * 0.50), true));
                snowFig.Segments.Add(new LineSegment(new MediaPoint(w, h), true));
                snowFig.IsClosed = true;
                PathGeometry snowGeo = new PathGeometry(); snowGeo.Figures.Add(snowFig); snowGeo.Freeze();
                LinearGradientBrush snowBrush = new LinearGradientBrush(MediaColor.FromArgb(66, 245, 252, 255), MediaColor.FromArgb(14, 210, 235, 255), 90);
                snowBrush.Freeze();
                BgCanvas.Children.Add(new MediaPath { Data = snowGeo, Fill = snowBrush, IsHitTestVisible = false });

                // Mini gift boxes sitting in lower corner snow
                AddChristmasGiftBox(BgCanvas, edgeInset + 10.0, h - 20.0, 15.0, 13.0, MediaColor.FromRgb(222, 46, 58), MediaColor.FromRgb(255, 216, 102));
                AddChristmasGiftBox(BgCanvas, edgeInset + 27.0, h - 16.0, 11.0, 10.0, MediaColor.FromRgb(56, 168, 112), MediaColor.FromRgb(255, 224, 132));
            }

            // Striped Candy Cane + Holly accent on edges
            AddCandyCane(BgCanvas, edgeInset + 4.0, isTallBox ? 34.0 : 14.0, -18.0);
            if (!isTallBox) AddCandyCane(BgCanvas, w - edgeInset - 18.0, 14.0, 18.0);

            // FileBox pine tree + star watermark
            if (isTallBox)
            {
                Canvas treeGroup = new Canvas { Width = 68, Height = 98, Opacity = 0.25, IsHitTestVisible = false };
                Ellipse treeAura = new Ellipse { Width = 80, Height = 90 };
                RadialGradientBrush auraBrush = new RadialGradientBrush();
                auraBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 214, 110), 0.0));
                auraBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 214, 110), 1.0));
                auraBrush.Freeze();
                treeAura.Fill = auraBrush;
                Canvas.SetLeft(treeAura, -6); Canvas.SetTop(treeAura, 2);
                treeGroup.Children.Add(treeAura);

                LinearGradientBrush pineGrad = new LinearGradientBrush(MediaColor.FromArgb(230, 125, 238, 178), MediaColor.FromArgb(180, 42, 138, 92), 90);
                pineGrad.Freeze();
                treeGroup.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(34, 48), new MediaPoint(6, 86), new MediaPoint(62, 86) }), Fill = pineGrad });
                treeGroup.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(34, 30), new MediaPoint(11, 64), new MediaPoint(57, 64) }), Fill = pineGrad });
                treeGroup.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(34, 14), new MediaPoint(17, 42), new MediaPoint(51, 42) }), Fill = pineGrad });
                treeGroup.Children.Add(new Polygon
                {
                    Points = new PointCollection(new MediaPoint[]
                    {
                        new MediaPoint(34, 2), new MediaPoint(36.5, 9.5), new MediaPoint(44, 12),
                        new MediaPoint(36.5, 14.5), new MediaPoint(34, 22), new MediaPoint(31.5, 14.5),
                        new MediaPoint(24, 12), new MediaPoint(31.5, 9.5)
                    }),
                    Fill = new SolidColorBrush(MediaColor.FromArgb(255, 255, 226, 122))
                });
                MediaColor[] ornColors = new MediaColor[] { MediaColor.FromRgb(255, 92, 104), MediaColor.FromRgb(255, 218, 108), MediaColor.FromRgb(126, 226, 255) };
                double[,] ornPts = new double[,] { { 30, 36 }, { 39, 46 }, { 25, 56 }, { 37, 62 }, { 44, 74 }, { 24, 76 } };
                for (int o = 0; o < 6; o++)
                {
                    Ellipse orn = new Ellipse { Width = 4.2, Height = 4.2, Fill = new SolidColorBrush(ornColors[o % ornColors.Length]) };
                    Canvas.SetLeft(orn, ornPts[o, 0]); Canvas.SetTop(orn, ornPts[o, 1]);
                    treeGroup.Children.Add(orn);
                }
                Canvas.SetLeft(treeGroup, w - 72.0); Canvas.SetTop(treeGroup, h - 104.0);
                BgCanvas.Children.Add(treeGroup);
                _watermarkGlow = treeGroup;
                _watermarkBaseOp = 0.25;
            }

            // Top pine-garland wire + swaying golden jingle bells & red ribbon bows + twinkling fairy lights
            double startX = edgeInset + 4.0;
            double endX = w - edgeInset - 4.0;
            double span = Math.Max(40.0, endX - startX);
            int swagCount = Math.Max(2, (int)Math.Round(span / 130.0));
            double swagW = span / swagCount;
            double baseTopY = isFeathered ? 7.0 : 2.0;
            double swagSag = isTallBox ? 11.0 : 9.0;

            PathFigure wireFig = new PathFigure { StartPoint = new MediaPoint(startX, baseTopY) };
            for (int s = 0; s < swagCount; s++)
            {
                double x0 = startX + s * swagW;
                double x1 = x0 + swagW;
                wireFig.Segments.Add(new QuadraticBezierSegment(new MediaPoint((x0 + x1) * 0.5, baseTopY + swagSag * 2.0), new MediaPoint(x1, baseTopY), true));
            }
            PathGeometry wireGeo = new PathGeometry(); wireGeo.Figures.Add(wireFig); wireGeo.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = wireGeo, Stroke = new SolidColorBrush(MediaColor.FromArgb(180, 36, 128, 78)), StrokeThickness = 2.4, IsHitTestVisible = false });

            // Swaying golden jingle bells + red ribbon bows at each swag peak!
            for (int s = 1; s < swagCount; s++)
            {
                AddJingleBellCluster(startX + s * swagW, baseTopY + 1.0, s);
            }

            MediaColor[] bulbColors = new MediaColor[]
            {
                MediaColor.FromRgb(255, 214, 102), MediaColor.FromRgb(255, 78, 92),
                MediaColor.FromRgb(74, 232, 162), MediaColor.FromRgb(126, 226, 255), MediaColor.FromRgb(255, 242, 204)
            };
            int bulbCount = Math.Max(5, (int)Math.Round(span / 46.0));
            for (int i = 0; i < bulbCount; i++)
            {
                double u = (i + 0.5) / bulbCount;
                double bx = startX + u * span;
                double localPos = (bx - startX) / swagW;
                double t = localPos - Math.Floor(localPos);
                double wireY = (1.0 - t) * (1.0 - t) * baseTopY + 2.0 * (1.0 - t) * t * (baseTopY + swagSag * 2.0) + t * t * baseTopY;
                AddFairyBulb(bx, wireY + 3.8, bulbColors[i % bulbColors.Length], i);
            }

            // Gliding Santa Sleigh silhouette in the upper starry sky!
            AddSantaSleighGlider(w, h);

            // Branched dendrite crystal snowflakes + bokeh snow + golden stardust
            int flakeCount = isTallBox ? 11 : Math.Max(9, (int)(w / 85.0));
            int bokehCount = isTallBox ? 10 : Math.Max(8, (int)(w / 95.0));
            int dustCount = isTallBox ? 8 : Math.Max(6, (int)(w / 130.0));
            for (int i = 0; i < bokehCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(230, 255, 255, 255), MediaColor.FromArgb(105, 225, 245, 255), false);
            for (int i = 0; i < flakeCount; i++)
                AddDendriteSnowflake(w, h);
            for (int i = 0; i < dustCount; i++)
                AddSparkleParticle(w, h, MediaColor.FromArgb(245, 255, 228, 138), true);
        }

        private void AddChristmasGiftBox(Canvas target, double x, double y, double bw, double bh, MediaColor boxColor, MediaColor ribColor)
        {
            Canvas g = new Canvas { Width = bw, Height = bh + 4, Opacity = 0.52, IsHitTestVisible = false };
            Rectangle box = new Rectangle { Width = bw, Height = bh, RadiusX = 1.8, RadiusY = 1.8, Fill = new SolidColorBrush(boxColor) };
            Canvas.SetTop(box, 3);
            g.Children.Add(box);
            Rectangle vRib = new Rectangle { Width = 2.6, Height = bh, Fill = new SolidColorBrush(ribColor) };
            Canvas.SetLeft(vRib, (bw - 2.6) * 0.5); Canvas.SetTop(vRib, 3);
            g.Children.Add(vRib);
            Rectangle hRib = new Rectangle { Width = bw, Height = 2.4, Fill = new SolidColorBrush(ribColor) };
            Canvas.SetTop(hRib, 3 + (bh - 2.4) * 0.5);
            g.Children.Add(hRib);
            Ellipse bowL = new Ellipse { Width = 4.5, Height = 3.2, Stroke = new SolidColorBrush(ribColor), StrokeThickness = 1.1 };
            Ellipse bowR = new Ellipse { Width = 4.5, Height = 3.2, Stroke = new SolidColorBrush(ribColor), StrokeThickness = 1.1 };
            Canvas.SetLeft(bowL, bw * 0.5 - 4.2); Canvas.SetTop(bowL, 0.2);
            Canvas.SetLeft(bowR, bw * 0.5 - 0.3); Canvas.SetTop(bowR, 0.2);
            g.Children.Add(bowL); g.Children.Add(bowR);
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddCandyCane(Canvas target, double x, double y, double tiltDeg)
        {
            Canvas c = new Canvas { Width = 14, Height = 24, Opacity = 0.58, IsHitTestVisible = false, RenderTransform = new RotateTransform(tiltDeg, 7, 12) };
            StreamGeometry caneGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = caneGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(9, 22), false, false);
                ctx.LineTo(new MediaPoint(9, 7), true, false);
                ctx.ArcTo(new MediaPoint(2, 7), new Size(3.5, 3.8), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            caneGeo.Freeze();
            c.Children.Add(new MediaPath { Data = caneGeo, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 250, 245)), StrokeThickness = 3.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new MediaPath { Data = caneGeo, Stroke = new SolidColorBrush(MediaColor.FromRgb(232, 46, 58)), StrokeThickness = 3.0, StrokeDashArray = new DoubleCollection(new double[] { 1.1, 1.3 }), StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat });
            Canvas.SetLeft(c, x); Canvas.SetTop(c, y);
            target.Children.Add(c);
        }

        private void AddJingleBellCluster(double cx, double topY, int idx)
        {
            Canvas g = new Canvas { Width = 18, Height = 20, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 9, 2);
            g.RenderTransform = sway;

            // Tiny crimson ribbon bow
            SolidColorBrush bowB = new SolidColorBrush(MediaColor.FromRgb(236, 52, 66));
            Polygon bowL = new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(9, 4), new MediaPoint(3, 1), new MediaPoint(3, 7) }), Fill = bowB };
            Polygon bowR = new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(9, 4), new MediaPoint(15, 1), new MediaPoint(15, 7) }), Fill = bowB };
            g.Children.Add(bowL); g.Children.Add(bowR);

            // Golden bell dome
            LinearGradientBrush bellGrad = new LinearGradientBrush(MediaColor.FromRgb(255, 240, 162), MediaColor.FromRgb(226, 170, 56), 60);
            bellGrad.Freeze();
            Polygon bell = new Polygon
            {
                Points = new PointCollection(new MediaPoint[] { new MediaPoint(9, 5), new MediaPoint(5, 13), new MediaPoint(3.5, 15.5), new MediaPoint(14.5, 15.5), new MediaPoint(13, 13) }),
                Fill = bellGrad
            };
            Ellipse clapper = new Ellipse { Width = 3, Height = 3, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 232, 136)) };
            Canvas.SetLeft(clapper, 7.5); Canvas.SetTop(clapper, 15);
            g.Children.Add(bell); g.Children.Add(clapper);

            Canvas.SetLeft(g, cx - 9.0); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Core = g; node.SwayTransform = sway; node.SwayAmp = 6.5;
            node.Phase = idx * 1.4; node.Speed = 1.6;
            _nodes.Add(node);
        }

        private void AddSantaSleighGlider(double w, double h)
        {
            Canvas sl = new Canvas { Width = 34, Height = 14, Opacity = 0.36, IsHitTestVisible = false };
            SolidColorBrush goldSil = new SolidColorBrush(MediaColor.FromArgb(215, 255, 234, 168));
            goldSil.Freeze();

            // Sleigh runner + body
            StreamGeometry sleighGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = sleighGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(2, 11), false, false);
                ctx.LineTo(new MediaPoint(14, 11), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(16, 11), new MediaPoint(17, 9), true, false);
                ctx.BeginFigure(new MediaPoint(3, 9), true, true);
                ctx.LineTo(new MediaPoint(4, 5), true, false);
                ctx.LineTo(new MediaPoint(12, 6), true, false);
                ctx.LineTo(new MediaPoint(14, 9), true, false);
            }
            sleighGeo.Freeze();
            sl.Children.Add(new MediaPath { Data = sleighGeo, Stroke = goldSil, Fill = goldSil, StrokeThickness = 1.0 });

            // Reins + tiny reindeer silhouette + glowing red Rudolph nose!
            sl.Children.Add(new Line { X1 = 14, Y1 = 7, X2 = 25, Y2 = 6, Stroke = goldSil, StrokeThickness = 0.6 });
            Ellipse deer = new Ellipse { Width = 6, Height = 3.2, Fill = goldSil };
            Canvas.SetLeft(deer, 23); Canvas.SetTop(deer, 5);
            Ellipse nose = new Ellipse { Width = 2.4, Height = 2.4, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 72, 78)) };
            Canvas.SetLeft(nose, 29.2); Canvas.SetTop(nose, 4.4);
            sl.Children.Add(deer); sl.Children.Add(nose);

            TranslateTransform tf = new TranslateTransform();
            sl.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 18.0 + _rng.NextDouble() * Math.Min(36.0, h * 0.25);
            tf.X = sx; tf.Y = sy;
            BgCanvas.Children.Add(sl);

            ParticleNode p = new ParticleNode();
            p.Visual = sl; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = 22.0; p.DriftAmp = 3.5; p.DriftFreq = 1.6; p.DriftPhase = 0.5;
            p.BaseOpacity = 0.40; p.Kind = 4;
            _particles.Add(p);
        }

        private void AddDendriteSnowflake(double w, double h)
        {
            double sz = 7.5 + _rng.NextDouble() * 6.5;
            double c = sz * 0.5;
            double r = sz * 0.45;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                for (int i = 0; i < 6; i++)
                {
                    double ang = i * Math.PI / 3.0;
                    double ex = c + Math.Cos(ang) * r;
                    double ey = c + Math.Sin(ang) * r;
                    ctx.BeginFigure(new MediaPoint(c, c), false, false);
                    ctx.LineTo(new MediaPoint(ex, ey), true, false);
                    // Mini side crystal branches at 62% along each arm
                    double bx = c + Math.Cos(ang) * (r * 0.60);
                    double by = c + Math.Sin(ang) * (r * 0.60);
                    double br = r * 0.28;
                    ctx.BeginFigure(new MediaPoint(bx, by), false, false);
                    ctx.LineTo(new MediaPoint(bx + Math.Cos(ang + 0.72) * br, by + Math.Sin(ang + 0.72) * br), true, false);
                    ctx.BeginFigure(new MediaPoint(bx, by), false, false);
                    ctx.LineTo(new MediaPoint(bx + Math.Cos(ang - 0.72) * br, by + Math.Sin(ang - 0.72) * br), true, false);
                }
            }
            geo.Freeze();

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, c, c);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            MediaPath flake = new MediaPath
            {
                Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(235, 255, 255, 255)),
                StrokeThickness = 0.95, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Width = sz, Height = sz, IsHitTestVisible = false, RenderTransform = tg
            };
            double px = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.50 + _rng.NextDouble() * 0.38;
            flake.Opacity = baseOp;
            FgCanvas.Children.Add(flake);

            ParticleNode p = new ParticleNode();
            p.Visual = flake; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 13.0 + _rng.NextDouble() * 14.0;
            p.DriftAmp = 6.0 + _rng.NextDouble() * 10.0;
            p.DriftFreq = 0.75 + _rng.NextDouble() * 0.85;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (16.0 + _rng.NextDouble() * 26.0);
            p.Angle = _rng.NextDouble() * 360.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        // ==================== 2. SPRING FESTIVAL (春节：宫灯、红鞭炮、金元宝、古铜钱、中国结、窗花、礼花) ====================

        private void BuildSpringFestivalScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(8.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(88, 255, 198, 72),
                MediaColor.FromArgb(42, 232, 46, 46),
                MediaColor.FromArgb(0, 128, 18, 24));

            // Traditional golden fretwork corner lattice (回纹窗花) + auspicious cloud floor
            if (!isFeathered)
            {
                AddChineseFretCorner(BgCanvas, 5, h - 25, false);
                AddChineseFretCorner(BgCanvas, w - 25, h - 25, true);

                double ch = isTallBox ? 24.0 : 13.0;
                PathFigure cf = new PathFigure { StartPoint = new MediaPoint(0, h) };
                cf.Segments.Add(new LineSegment(new MediaPoint(0, h - ch * 0.42), true));
                cf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(w * 0.18, h - ch * 1.15), new MediaPoint(w * 0.36, h - ch * 0.52), true));
                cf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(w * 0.54, h - ch * 1.18), new MediaPoint(w * 0.72, h - ch * 0.48), true));
                cf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(w * 0.88, h - ch * 1.08), new MediaPoint(w, h - ch * 0.40), true));
                cf.Segments.Add(new LineSegment(new MediaPoint(w, h), true));
                cf.IsClosed = true;
                PathGeometry cg = new PathGeometry(); cg.Figures.Add(cf); cg.Freeze();
                LinearGradientBrush cb = new LinearGradientBrush(MediaColor.FromArgb(56, 255, 206, 92), MediaColor.FromArgb(12, 255, 174, 52), 90);
                cb.Freeze();
                BgCanvas.Children.Add(new MediaPath { Data = cg, Fill = cb, IsHitTestVisible = false });
            }

            // Hanging Firecracker string (红鞭炮串) on side!
            AddFirecrackerString(BgCanvas, edgeInset + 4.0, isTallBox ? 36.0 : 16.0, isTallBox ? 6 : 4);
            if (!isTallBox) AddChineseKnot(BgCanvas, w - edgeInset - 22.0, 16.0);

            if (isTallBox)
            {
                // Golden "福" diamond medallion + knot
                Canvas fu = new Canvas { Width = 78, Height = 82, Opacity = 0.24, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 90, Height = 90 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 204, 78), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 204, 78), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -6); Canvas.SetTop(aura, -4);
                fu.Children.Add(aura);

                Border diamond = new Border
                {
                    Width = 50, Height = 50, CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(MediaColor.FromArgb(190, 178, 22, 30)),
                    BorderBrush = new SolidColorBrush(MediaColor.FromArgb(245, 255, 214, 96)),
                    BorderThickness = new Thickness(1.8),
                    RenderTransform = new RotateTransform(45, 25, 25)
                };
                Canvas.SetLeft(diamond, 14); Canvas.SetTop(diamond, 14);
                fu.Children.Add(diamond);

                TextBlock fuChar = new TextBlock
                {
                    Text = "福", FontSize = 30, FontWeight = FontWeights.Bold,
                    FontFamily = new System.Windows.Media.FontFamily("KaiTi, Microsoft YaHei UI"),
                    Foreground = new SolidColorBrush(MediaColor.FromArgb(250, 255, 224, 114)),
                    Width = 78, TextAlignment = TextAlignment.Center
                };
                Canvas.SetLeft(fuChar, 0); Canvas.SetTop(fuChar, 19);
                fu.Children.Add(fuChar);

                Canvas.SetLeft(fu, w - 84.0); Canvas.SetTop(fu, h - 90.0);
                BgCanvas.Children.Add(fu);
                _watermarkGlow = fu;
                _watermarkBaseOp = 0.24;
            }

            // Golden cord + Swaying Palace Red Lanterns
            double startX = edgeInset + 6.0;
            double endX = w - edgeInset - 6.0;
            double span = Math.Max(60.0, endX - startX);
            double topY = isFeathered ? 6.0 : 2.0;

            PathFigure cordFig = new PathFigure { StartPoint = new MediaPoint(startX, topY) };
            cordFig.Segments.Add(new QuadraticBezierSegment(new MediaPoint((startX + endX) * 0.5, topY + 12.0), new MediaPoint(endX, topY), true));
            PathGeometry cordGeo = new PathGeometry(); cordGeo.Figures.Add(cordFig); cordGeo.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = cordGeo, Stroke = new SolidColorBrush(MediaColor.FromArgb(180, 255, 208, 92)), StrokeThickness = 1.25, IsHitTestVisible = false });

            int lanternCount = isTallBox ? 3 : Math.Max(4, (int)Math.Round(span / 135.0));
            for (int i = 0; i < lanternCount; i++)
            {
                double u = (i + 0.5) / lanternCount;
                double lx = startX + u * span;
                double ly = (1.0 - u) * (1.0 - u) * topY + 2.0 * (1.0 - u) * u * (topY + 12.0) + u * u * topY;
                AddRedLantern(lx, ly, i);
            }

            // Signature floating Golden Ingots (金元宝) & Ancient Copper Coins (古铜钱)!
            int ingotCount = isTallBox ? 5 : Math.Max(4, (int)(w / 180.0));
            for (int i = 0; i < ingotCount; i++) AddGoldIngotParticle(w, h);

            int coinCount = isTallBox ? 5 : Math.Max(4, (int)(w / 180.0));
            for (int i = 0; i < coinCount; i++) AddLuckyCoinParticle(w, h);

            // Celebratory Fireworks + Gold Foil Sparkles
            int fwCount = isTallBox ? 4 : Math.Max(4, (int)(w / 200.0));
            MediaColor[] fwColors = new MediaColor[] { MediaColor.FromRgb(255, 214, 88), MediaColor.FromRgb(255, 108, 92), MediaColor.FromRgb(255, 238, 158) };
            for (int i = 0; i < fwCount; i++) AddFireworkBurstParticle(w, h, fwColors[i % fwColors.Length]);

            int foilCount = isTallBox ? 10 : Math.Max(8, (int)(w / 100.0));
            for (int i = 0; i < foilCount; i++) AddSparkleParticle(w, h, MediaColor.FromArgb(245, 255, 218, 96), true);
        }

        private static void AddChineseFretCorner(Canvas target, double x, double y, bool mirror)
        {
            Canvas g = new Canvas { Width = 20, Height = 20, Opacity = 0.42, IsHitTestVisible = false };
            if (mirror) g.RenderTransform = new ScaleTransform(-1, 1, 10, 10);
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(2, 2), false, false);
                ctx.LineTo(new MediaPoint(2, 18), true, false);
                ctx.LineTo(new MediaPoint(18, 18), true, false);
                ctx.BeginFigure(new MediaPoint(6, 7), false, false);
                ctx.LineTo(new MediaPoint(6, 14), true, false);
                ctx.LineTo(new MediaPoint(13, 14), true, false);
                ctx.LineTo(new MediaPoint(13, 11), true, false);
                ctx.LineTo(new MediaPoint(9, 11), true, false);
            }
            geo.Freeze();
            g.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 214, 102)), StrokeThickness = 1.2 });
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddFirecrackerString(Canvas target, double x, double y, int count)
        {
            Canvas g = new Canvas { Width = 16, Height = count * 8 + 14, Opacity = 0.62, IsHitTestVisible = false };
            SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 216, 98));
            SolidColorBrush redB = new SolidColorBrush(MediaColor.FromRgb(236, 44, 52));
            g.Children.Add(new Line { X1 = 8, Y1 = 0, X2 = 8, Y2 = count * 8 + 4, Stroke = goldB, StrokeThickness = 1.0 });

            for (int i = 0; i < count; i++)
            {
                bool left = (i % 2 == 0);
                Rectangle cr = new Rectangle { Width = 7.5, Height = 3.2, RadiusX = 1, RadiusY = 1, Fill = redB, Stroke = goldB, StrokeThickness = 0.45, RenderTransform = new RotateTransform(left ? -24 : 24, 3.75, 1.6) };
                Canvas.SetLeft(cr, left ? 1.5 : 7.0);
                Canvas.SetTop(cr, 3 + i * 7.2);
                g.Children.Add(cr);
            }

            // Sparkling fuse glow at the bottom!
            Ellipse spark = new Ellipse { Width = 12, Height = 12 };
            RadialGradientBrush sb = new RadialGradientBrush();
            sb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(240, 255, 248, 175), 0.0));
            sb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 168, 42), 0.45));
            sb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 168, 42), 1.0));
            sb.Freeze();
            spark.Fill = sb;
            Canvas.SetLeft(spark, 2); Canvas.SetTop(spark, count * 7.2 + 1);
            g.Children.Add(spark);

            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = spark; node.Phase = 0.9; node.Speed = 5.5; node.BaseHaloOpacity = 0.85;
            _nodes.Add(node);
        }

        private static void AddChineseKnot(Canvas target, double x, double y)
        {
            Canvas g = new Canvas { Width = 18, Height = 28, Opacity = 0.56, IsHitTestVisible = false };
            SolidColorBrush redB = new SolidColorBrush(MediaColor.FromRgb(240, 48, 56));
            SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 214, 96));
            Border body = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(2), Background = redB, BorderBrush = goldB, BorderThickness = new Thickness(1.0), RenderTransform = new RotateTransform(45, 5, 5) };
            Canvas.SetLeft(body, 4); Canvas.SetTop(body, 4);
            g.Children.Add(body);
            g.Children.Add(new Line { X1 = 9, Y1 = 16, X2 = 9, Y2 = 26, Stroke = goldB, StrokeThickness = 1.6 });
            g.Children.Add(new Line { X1 = 7, Y1 = 18, X2 = 6, Y2 = 25, Stroke = redB, StrokeThickness = 1.0 });
            g.Children.Add(new Line { X1 = 11, Y1 = 18, X2 = 12, Y2 = 25, Stroke = redB, StrokeThickness = 1.0 });
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddGoldIngotParticle(double w, double h)
        {
            // Authentic curved golden Yuanbao (金元宝)
            double sz = 11.0 + _rng.NextDouble() * 4.5;
            Canvas ing = new Canvas { Width = sz, Height = sz * 0.65, IsHitTestVisible = false };
            LinearGradientBrush gb = new LinearGradientBrush(MediaColor.FromRgb(255, 244, 168), MediaColor.FromRgb(234, 174, 42), 90);
            gb.Freeze();

            Ellipse bump = new Ellipse { Width = sz * 0.48, Height = sz * 0.36, Fill = gb };
            Canvas.SetLeft(bump, sz * 0.26); Canvas.SetTop(bump, 0);
            ing.Children.Add(bump);

            StreamGeometry boat = new StreamGeometry();
            using (StreamGeometryContext ctx = boat.Open())
            {
                ctx.BeginFigure(new MediaPoint(0, sz * 0.16), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(sz * 0.5, sz * 0.36), new MediaPoint(sz, sz * 0.16), true, false);
                ctx.LineTo(new MediaPoint(sz * 0.78, sz * 0.62), true, false);
                ctx.LineTo(new MediaPoint(sz * 0.22, sz * 0.62), true, false);
            }
            boat.Freeze();
            ing.Children.Add(new MediaPath { Data = boat, Fill = gb, Stroke = new SolidColorBrush(MediaColor.FromArgb(165, 255, 248, 200)), StrokeThickness = 0.6 });

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.32);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            ing.RenderTransform = tg;

            double px = 12.0 + _rng.NextDouble() * Math.Max(20.0, w - 24.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.36;
            ing.Opacity = baseOp;
            FgCanvas.Children.Add(ing);

            ParticleNode p = new ParticleNode();
            p.Visual = ing; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(8.0 + _rng.NextDouble() * 9.0);
            p.DriftAmp = 5.0 + _rng.NextDouble() * 8.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (14.0 + _rng.NextDouble() * 18.0);
            p.Angle = -15.0 + _rng.NextDouble() * 30.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddLuckyCoinParticle(double w, double h)
        {
            // Ancient Chinese square-hole gold coin (方孔铜钱)
            double sz = 9.0 + _rng.NextDouble() * 4.0;
            Canvas coin = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            Ellipse outer = new Ellipse
            {
                Width = sz, Height = sz,
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 214, 96)),
                StrokeThickness = 1.6,
                Fill = new SolidColorBrush(MediaColor.FromArgb(75, 255, 208, 72))
            };
            Rectangle hole = new Rectangle
            {
                Width = sz * 0.32, Height = sz * 0.32,
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 232, 145)),
                StrokeThickness = 0.9
            };
            Canvas.SetLeft(hole, sz * 0.34); Canvas.SetTop(hole, sz * 0.34);
            coin.Children.Add(outer); coin.Children.Add(hole);

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            coin.RenderTransform = tg;

            double px = 12.0 + _rng.NextDouble() * Math.Max(20.0, w - 24.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.42 + _rng.NextDouble() * 0.36;
            coin.Opacity = baseOp;
            FgCanvas.Children.Add(coin);

            ParticleNode p = new ParticleNode();
            p.Visual = coin; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 11.0 + _rng.NextDouble() * 11.0;
            p.DriftAmp = 4.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 0.9 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (28.0 + _rng.NextDouble() * 34.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddRedLantern(double cx, double topY, int idx)
        {
            double haloSz = 48.0;
            Ellipse halo = new Ellipse { Width = haloSz, Height = haloSz, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(148, 255, 180, 62), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 240, 48, 48), 0.45));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 240, 48, 48), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - haloSz * 0.5); Canvas.SetTop(halo, topY - haloSz * 0.5 + 11.0);
            FgCanvas.Children.Add(halo);

            Canvas lantern = new Canvas { Width = 18, Height = 28, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 9, 0);
            lantern.RenderTransform = sway;

            Rectangle capTop = new Rectangle { Width = 7, Height = 2.2, RadiusX = 1, RadiusY = 1, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 212, 86)) };
            Canvas.SetLeft(capTop, 5.5); Canvas.SetTop(capTop, 2);
            lantern.Children.Add(capTop);

            Ellipse body = new Ellipse { Width = 14, Height = 12 };
            RadialGradientBrush bodyBrush = new RadialGradientBrush { Center = new MediaPoint(0.5, 0.5), GradientOrigin = new MediaPoint(0.5, 0.42) };
            bodyBrush.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 224, 118), 0.0));
            bodyBrush.GradientStops.Add(new GradientStop(MediaColor.FromRgb(242, 42, 46), 0.65));
            bodyBrush.GradientStops.Add(new GradientStop(MediaColor.FromRgb(166, 16, 22), 1.0));
            bodyBrush.Freeze();
            body.Fill = bodyBrush;
            body.Stroke = new SolidColorBrush(MediaColor.FromArgb(185, 255, 210, 92));
            body.StrokeThickness = 0.8;
            Canvas.SetLeft(body, 2); Canvas.SetTop(body, 4);
            lantern.Children.Add(body);

            Rectangle capBot = new Rectangle { Width = 6, Height = 2, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 212, 86)) };
            Canvas.SetLeft(capBot, 6); Canvas.SetTop(capBot, 15.5);
            lantern.Children.Add(capBot);

            Rectangle tassel = new Rectangle { Width = 1.6, Height = 7.5, RadiusX = 0.8, RadiusY = 0.8, Fill = new SolidColorBrush(MediaColor.FromArgb(225, 255, 198, 76)) };
            Canvas.SetLeft(tassel, 8.2); Canvas.SetTop(tassel, 17.5);
            lantern.Children.Add(tassel);

            Canvas.SetLeft(lantern, cx - 9.0); Canvas.SetTop(lantern, topY);
            FgCanvas.Children.Add(lantern);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.InnerGlow = body; node.Core = lantern; node.SwayTransform = sway;
            node.Phase = idx * 1.3 + _rng.NextDouble(); node.Speed = 1.45 + (idx % 3) * 0.35;
            node.BaseHaloOpacity = 0.74; node.SwayAmp = 4.8;
            _nodes.Add(node);
        }

        // ==================== 3. NEW YEAR (元旦跨年：庆典三角彩旗、动态午夜指针时钟、彩带纸屑、香槟杯流光、烟花) ====================

        private void BuildNewYearScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(80, 255, 224, 138),
                MediaColor.FromArgb(32, 118, 148, 255),
                MediaColor.FromArgb(0, 20, 30, 70));

            // Animated Midnight Gala Clockface (跨年指针时钟) on FileBox!
            if (isTallBox)
            {
                Canvas clk = new Canvas { Width = 74, Height = 74, Opacity = 0.26, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 84, Height = 84 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(140, 255, 224, 128), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 224, 128), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -5); Canvas.SetTop(aura, -5);
                clk.Children.Add(aura);

                SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 226, 138));
                Ellipse rim = new Ellipse { Width = 62, Height = 62, Stroke = goldB, StrokeThickness = 1.8 };
                Canvas.SetLeft(rim, 6); Canvas.SetTop(rim, 6);
                clk.Children.Add(rim);

                // 12 clock hour tick marks
                for (int t = 0; t < 12; t++)
                {
                    double ang = t * (Math.PI * 2.0 / 12.0);
                    double r0 = (t % 3 == 0) ? 23.0 : 25.5;
                    clk.Children.Add(new Line
                    {
                        X1 = 37 + Math.Cos(ang) * r0, Y1 = 37 + Math.Sin(ang) * r0,
                        X2 = 37 + Math.Cos(ang) * 28.5, Y2 = 37 + Math.Sin(ang) * 28.5,
                        Stroke = goldB, StrokeThickness = (t % 3 == 0) ? 1.8 : 1.0
                    });
                }

                // Hour hand near 12, animated minute & sweeping golden second hand!
                clk.Children.Add(new Line { X1 = 37, Y1 = 37, X2 = 37, Y2 = 21, Stroke = goldB, StrokeThickness = 2.2, StrokeEndLineCap = PenLineCap.Round });
                _clockMinHand = new RotateTransform(-12, 37, 37);
                clk.Children.Add(new Line { X1 = 37, Y1 = 37, X2 = 37, Y2 = 14, Stroke = goldB, StrokeThickness = 1.6, StrokeEndLineCap = PenLineCap.Round, RenderTransform = _clockMinHand });
                _clockSecHand = new RotateTransform(0, 37, 37);
                clk.Children.Add(new Line { X1 = 37, Y1 = 39, X2 = 37, Y2 = 12, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 138, 182)), StrokeThickness = 1.1, RenderTransform = _clockSecHand });
                Ellipse pin = new Ellipse { Width = 5, Height = 5, Fill = goldB };
                Canvas.SetLeft(pin, 34.5); Canvas.SetTop(pin, 34.5);
                clk.Children.Add(pin);

                Canvas.SetLeft(clk, w - 82.0); Canvas.SetTop(clk, h - 84.0);
                BgCanvas.Children.Add(clk);
                _watermarkGlow = clk;
                _watermarkBaseOp = 0.26;
            }

            // Gala Celebration Bunting Pennants (三角星光彩旗) draped across the top!
            double startX = edgeInset + 4.0;
            double endX = w - edgeInset - 4.0;
            double span = Math.Max(60.0, endX - startX);
            double topY = isFeathered ? 7.0 : 2.0;
            double sag = isTallBox ? 10.0 : 8.0;

            PathFigure cord = new PathFigure { StartPoint = new MediaPoint(startX, topY) };
            cord.Segments.Add(new QuadraticBezierSegment(new MediaPoint((startX + endX) * 0.5, topY + sag * 2.0), new MediaPoint(endX, topY), true));
            PathGeometry cg = new PathGeometry(); cg.Figures.Add(cord); cg.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = cg, Stroke = new SolidColorBrush(MediaColor.FromArgb(170, 255, 224, 132)), StrokeThickness = 1.1, IsHitTestVisible = false });

            MediaColor[] flagCols = new MediaColor[]
            {
                MediaColor.FromArgb(195, 255, 214, 96),
                MediaColor.FromArgb(185, 245, 248, 255),
                MediaColor.FromArgb(190, 255, 142, 186),
                MediaColor.FromArgb(190, 118, 214, 255)
            };
            int flagCount = Math.Max(6, (int)Math.Round(span / 26.0));
            for (int i = 0; i < flagCount; i++)
            {
                double u0 = (double)i / flagCount;
                double u1 = (double)(i + 1) / flagCount;
                double um = (u0 + u1) * 0.5;
                double x0 = startX + u0 * span;
                double x1 = startX + u1 * span;
                double xm = startX + um * span;
                double y0 = (1 - u0) * (1 - u0) * topY + 2 * (1 - u0) * u0 * (topY + sag * 2.0) + u0 * u0 * topY;
                double y1 = (1 - u1) * (1 - u1) * topY + 2 * (1 - u1) * u1 * (topY + sag * 2.0) + u1 * u1 * topY;
                double ym = (y0 + y1) * 0.5 + 10.5;

                Polygon flag = new Polygon
                {
                    Points = new PointCollection(new MediaPoint[] { new MediaPoint(x0 + 1.5, y0), new MediaPoint(x1 - 1.5, y1), new MediaPoint(xm, ym) }),
                    Fill = new SolidColorBrush(flagCols[i % flagCols.Length]),
                    Stroke = new SolidColorBrush(MediaColor.FromArgb(130, 255, 248, 220)),
                    StrokeThickness = 0.5,
                    IsHitTestVisible = false
                };
                FgCanvas.Children.Add(flag);

                if (i % 2 == 0)
                {
                    AddFairyBulb(xm, y0 + 2.5, MediaColor.FromRgb(255, 228, 146), i);
                }
            }

            // Multi-color radial New Year Firework bursts!
            MediaColor[] fwColors = new MediaColor[] { MediaColor.FromRgb(255, 220, 108), MediaColor.FromRgb(255, 136, 188), MediaColor.FromRgb(126, 224, 255), MediaColor.FromRgb(255, 244, 186) };
            int fwCount = isTallBox ? 5 : Math.Max(5, (int)(w / 165.0));
            for (int i = 0; i < fwCount; i++) AddFireworkBurstParticle(w, h, fwColors[i % fwColors.Length]);

            // Fluttering multi-color Confetti Ribbons (飘落彩带纸屑)!
            int confCount = isTallBox ? 14 : Math.Max(12, (int)(w / 68.0));
            for (int i = 0; i < confCount; i++) AddConfettiRibbonParticle(w, h, fwColors[i % fwColors.Length]);

            // Rising Champagne Bubbles
            int bubCount = isTallBox ? 9 : Math.Max(8, (int)(w / 110.0));
            for (int i = 0; i < bubCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(235, 255, 246, 210), MediaColor.FromArgb(120, 255, 212, 108), true);
        }

        private void AddConfettiRibbonParticle(double w, double h, MediaColor color)
        {
            double rw = 5.5 + _rng.NextDouble() * 4.5;
            double rh = 2.4 + _rng.NextDouble() * 1.8;
            Rectangle ribbon = new Rectangle { Width = rw, Height = rh, RadiusX = 0.8, RadiusY = 0.8, Fill = new SolidColorBrush(color), IsHitTestVisible = false };
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, rw * 0.5, rh * 0.5);
            ScaleTransform sc = new ScaleTransform(1.0, 1.0, rw * 0.5, rh * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(sc); tg.Children.Add(rot); tg.Children.Add(tf);
            ribbon.RenderTransform = tg;

            double px = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.55 + _rng.NextDouble() * 0.38;
            ribbon.Opacity = baseOp;
            FgCanvas.Children.Add(ribbon);

            ParticleNode p = new ParticleNode();
            p.Visual = ribbon; p.Translate = tf; p.Rotate = rot; p.Scale = sc;
            p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 14.0 + _rng.NextDouble() * 16.0;
            p.DriftAmp = 7.0 + _rng.NextDouble() * 10.0; p.DriftFreq = 1.0 + _rng.NextDouble() * 1.0; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (55.0 + _rng.NextDouble() * 85.0);
            p.TwinklePhase = _rng.NextDouble() * Math.PI * 2.0; p.TwinkleSpeed = 3.5 + _rng.NextDouble() * 3.0;
            p.BaseOpacity = baseOp; p.Kind = 5;
            _particles.Add(p);
        }

        // ==================== 4. VALENTINE'S DAY (情人节：水晶爱心挂饰、丘比特之箭、玫瑰花朵、情书信封、柔光爱心) ====================

        private void BuildValentineScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(84, 255, 148, 188),
                MediaColor.FromArgb(34, 232, 68, 122),
                MediaColor.FromArgb(0, 118, 28, 66));

            // Blooming layered Roses in corners!
            AddBloomingRose(BgCanvas, edgeInset + 4.0, isTallBox ? 36.0 : 14.0, 22.0);
            if (!isTallBox) AddBloomingRose(BgCanvas, w - edgeInset - 26.0, 14.0, 22.0);

            // FileBox Cupid's Arrow through Heart watermark!
            if (isTallBox)
            {
                Canvas cupid = new Canvas { Width = 86, Height = 76, Opacity = 0.25, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 92, Height = 84 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 138, 182), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 138, 182), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -3); Canvas.SetTop(aura, -4);
                cupid.Children.Add(aura);

                MediaPath bigHeart = CreateHeartPath(52.0, MediaColor.FromArgb(220, 255, 146, 188));
                Canvas.SetLeft(bigHeart, 17); Canvas.SetTop(bigHeart, 12);
                cupid.Children.Add(bigHeart);

                // Golden Cupid's arrow piercing diagonally!
                SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 226, 152));
                cupid.Children.Add(new Line { X1 = 6, Y1 = 62, X2 = 76, Y2 = 12, Stroke = goldB, StrokeThickness = 2.0 });
                cupid.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(79, 10), new MediaPoint(70, 11), new MediaPoint(75, 19) }), Fill = goldB });
                cupid.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(4, 63), new MediaPoint(11, 53), new MediaPoint(15, 58), new MediaPoint(12, 65) }), Fill = goldB });

                Canvas.SetLeft(cupid, w - 90.0); Canvas.SetTop(cupid, h - 84.0);
                BgCanvas.Children.Add(cupid);
                _watermarkGlow = cupid;
                _watermarkBaseOp = 0.25;
            }

            // Glowing Crystal Heart Garland along the top (heart pendulums instead of round bulbs!)
            double startX = edgeInset + 6.0;
            double endX = w - edgeInset - 6.0;
            double span = Math.Max(60.0, endX - startX);
            double topY = isFeathered ? 7.0 : 2.0;
            PathFigure chain = new PathFigure { StartPoint = new MediaPoint(startX, topY) };
            chain.Segments.Add(new QuadraticBezierSegment(new MediaPoint((startX + endX) * 0.5, topY + 14.0), new MediaPoint(endX, topY), true));
            PathGeometry cg = new PathGeometry(); cg.Figures.Add(chain); cg.Freeze();
            FgCanvas.Children.Add(new MediaPath { Data = cg, Stroke = new SolidColorBrush(MediaColor.FromArgb(145, 255, 192, 214)), StrokeThickness = 1.0, IsHitTestVisible = false });

            int hPendCount = Math.Max(4, (int)Math.Round(span / 68.0));
            for (int i = 0; i < hPendCount; i++)
            {
                double u = (i + 0.5) / hPendCount;
                double hx = startX + u * span;
                double hy = (1 - u) * (1 - u) * topY + 2 * (1 - u) * u * (topY + 14.0) + u * u * topY;
                AddHangingGlowHeart(hx, hy, i);
            }

            // Floating Love Letters (情书信封 with crimson wax seal)!
            int envCount = isTallBox ? 4 : Math.Max(3, (int)(w / 220.0));
            for (int i = 0; i < envCount; i++) AddLoveEnvelopeParticle(w, h);

            // Floating glowing hearts + rose petals + stardust
            int heartCount = isTallBox ? 8 : Math.Max(7, (int)(w / 105.0));
            for (int i = 0; i < heartCount; i++) AddFloatingHeartParticle(w, h);

            int petalCount = isTallBox ? 8 : Math.Max(7, (int)(w / 115.0));
            for (int i = 0; i < petalCount; i++) AddNotchedPetalParticle(w, h, MediaColor.FromArgb(225, 242, 78, 126), MediaColor.FromArgb(235, 255, 162, 194), false);

            int dustCount = isTallBox ? 6 : Math.Max(5, (int)(w / 150.0));
            for (int i = 0; i < dustCount; i++) AddSparkleParticle(w, h, MediaColor.FromArgb(240, 255, 214, 230), true);
        }

        private void AddHangingGlowHeart(double cx, double topY, int idx)
        {
            MediaColor col = (idx % 2 == 0) ? MediaColor.FromRgb(255, 118, 166) : MediaColor.FromRgb(255, 198, 218);
            Ellipse halo = new Ellipse { Width = 34, Height = 34, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, col.R, col.G, col.B), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, col.R, col.G, col.B), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - 17); Canvas.SetTop(halo, topY - 10);
            FgCanvas.Children.Add(halo);

            Canvas g = new Canvas { Width = 12, Height = 16, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 6, 0);
            g.RenderTransform = sway;
            g.Children.Add(new Line { X1 = 6, Y1 = 0, X2 = 6, Y2 = 4, Stroke = new SolidColorBrush(MediaColor.FromArgb(170, 255, 216, 228)), StrokeThickness = 0.8 });
            MediaPath h = CreateHeartPath(10.0, col);
            Canvas.SetLeft(h, 1); Canvas.SetTop(h, 3.5);
            g.Children.Add(h);
            Canvas.SetLeft(g, cx - 6); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.Core = g; node.SwayTransform = sway; node.SwayAmp = 5.5;
            node.Phase = idx * 1.2; node.Speed = 1.6; node.BaseHaloOpacity = 0.72;
            _nodes.Add(node);
        }

        private static void AddBloomingRose(Canvas target, double x, double y, double sz)
        {
            Canvas g = new Canvas { Width = sz, Height = sz, Opacity = 0.56, IsHitTestVisible = false };
            // Leaves
            SolidColorBrush leafB = new SolidColorBrush(MediaColor.FromRgb(64, 156, 102));
            Ellipse l1 = new Ellipse { Width = sz * 0.55, Height = sz * 0.24, Fill = leafB, RenderTransform = new RotateTransform(-35, sz * 0.27, sz * 0.12) };
            Ellipse l2 = new Ellipse { Width = sz * 0.55, Height = sz * 0.24, Fill = leafB, RenderTransform = new RotateTransform(32, sz * 0.27, sz * 0.12) };
            Canvas.SetLeft(l1, 0); Canvas.SetTop(l1, sz * 0.55);
            Canvas.SetLeft(l2, sz * 0.45); Canvas.SetTop(l2, sz * 0.55);
            g.Children.Add(l1); g.Children.Add(l2);

            // Layered rose petals
            Ellipse outer = new Ellipse { Width = sz * 0.72, Height = sz * 0.72, Fill = new SolidColorBrush(MediaColor.FromRgb(226, 46, 98)) };
            Ellipse mid = new Ellipse { Width = sz * 0.50, Height = sz * 0.50, Fill = new SolidColorBrush(MediaColor.FromRgb(252, 114, 156)) };
            Ellipse core = new Ellipse { Width = sz * 0.26, Height = sz * 0.26, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 198, 218)) };
            Canvas.SetLeft(outer, sz * 0.14); Canvas.SetTop(outer, sz * 0.08);
            Canvas.SetLeft(mid, sz * 0.25); Canvas.SetTop(mid, sz * 0.18);
            Canvas.SetLeft(core, sz * 0.37); Canvas.SetTop(core, sz * 0.28);
            g.Children.Add(outer); g.Children.Add(mid); g.Children.Add(core);
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddLoveEnvelopeParticle(double w, double h)
        {
            Canvas env = new Canvas { Width = 14, Height = 10, IsHitTestVisible = false };
            Rectangle body = new Rectangle
            {
                Width = 14, Height = 10, RadiusX = 1.5, RadiusY = 1.5,
                Fill = new SolidColorBrush(MediaColor.FromArgb(225, 255, 240, 246)),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 156, 192)), StrokeThickness = 0.8
            };
            env.Children.Add(body);
            Polyline flap = new Polyline
            {
                Points = new PointCollection(new MediaPoint[] { new MediaPoint(1, 1), new MediaPoint(7, 6), new MediaPoint(13, 1) }),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(242, 112, 154)), StrokeThickness = 0.85
            };
            env.Children.Add(flap);
            Ellipse seal = new Ellipse { Width = 3.2, Height = 3.2, Fill = new SolidColorBrush(MediaColor.FromRgb(236, 42, 84)) };
            Canvas.SetLeft(seal, 5.4); Canvas.SetTop(seal, 4.2);
            env.Children.Add(seal);

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, 7, 5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            env.RenderTransform = tg;

            double px = 14.0 + _rng.NextDouble() * Math.Max(20.0, w - 28.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.50 + _rng.NextDouble() * 0.35;
            env.Opacity = baseOp;
            FgCanvas.Children.Add(env);

            ParticleNode p = new ParticleNode();
            p.Visual = env; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(7.0 + _rng.NextDouble() * 8.0);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 9.0; p.DriftFreq = 0.75 + _rng.NextDouble() * 0.65; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (12.0 + _rng.NextDouble() * 14.0);
            p.Angle = -14 + _rng.NextDouble() * 28;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private static MediaPath CreateHeartPath(double size, MediaColor color)
        {
            double s = size / 24.0;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(12 * s, 21 * s), true, true);
                ctx.BezierTo(new MediaPoint(12 * s, 21 * s), new MediaPoint(2 * s, 14.5 * s), new MediaPoint(2 * s, 8.2 * s), true, false);
                ctx.BezierTo(new MediaPoint(2 * s, 4.4 * s), new MediaPoint(5.2 * s, 2 * s), new MediaPoint(8.5 * s, 2 * s), true, false);
                ctx.BezierTo(new MediaPoint(10.5 * s, 2 * s), new MediaPoint(11.6 * s, 3.2 * s), new MediaPoint(12 * s, 4.6 * s), true, false);
                ctx.BezierTo(new MediaPoint(12.4 * s, 3.2 * s), new MediaPoint(13.5 * s, 2 * s), new MediaPoint(15.5 * s, 2 * s), true, false);
                ctx.BezierTo(new MediaPoint(18.8 * s, 2 * s), new MediaPoint(22 * s, 4.4 * s), new MediaPoint(22 * s, 8.2 * s), true, false);
                ctx.BezierTo(new MediaPoint(22 * s, 14.5 * s), new MediaPoint(12 * s, 21 * s), new MediaPoint(12 * s, 21 * s), true, false);
            }
            geo.Freeze();
            SolidColorBrush b = new SolidColorBrush(color); b.Freeze();
            return new MediaPath { Data = geo, Fill = b, Width = size, Height = size, IsHitTestVisible = false };
        }

        private void AddFloatingHeartParticle(double w, double h)
        {
            double sz = 7.0 + _rng.NextDouble() * 6.0;
            MediaColor c = (_rng.Next(2) == 0) ? MediaColor.FromArgb(225, 255, 146, 188) : MediaColor.FromArgb(225, 255, 198, 222);
            MediaPath heart = CreateHeartPath(sz, c);
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            heart.RenderTransform = tg;

            double bx = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.42 + _rng.NextDouble() * 0.40;
            heart.Opacity = baseOp;
            FgCanvas.Children.Add(heart);

            ParticleNode p = new ParticleNode();
            p.Visual = heart; p.Translate = tf; p.Rotate = rot; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = -(10.0 + _rng.NextDouble() * 11.0);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 9.0; p.DriftFreq = 0.9 + _rng.NextDouble() * 0.8; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (10.0 + _rng.NextDouble() * 16.0);
            p.Angle = -12.0 + _rng.NextDouble() * 24.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        // ==================== 5. SAKURA SEASON (樱花季：垂枝五瓣樱、日式玻璃风铃+短册、翩飞粉蝶、缺口樱瓣) ====================

        private void BuildSakuraScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(84, 255, 198, 224),
                MediaColor.FromArgb(34, 240, 140, 188),
                MediaColor.FromArgb(0, 116, 54, 92));

            // Sweeping dark cherry boughs from upper corners with blooming 5-petal sakura clusters!
            AddSakuraBough(FgCanvas, edgeInset, isFeathered ? 8.0 : 2.0, false);
            AddSakuraBough(FgCanvas, w - edgeInset - 78.0, isFeathered ? 8.0 : 2.0, true);

            // Swaying Japanese Glass Wind Chimes (风铃 / Furin with swaying wish strip!)
            int chimeCount = isTallBox ? 2 : Math.Max(3, (int)Math.Round((w - edgeInset * 2) / 260.0));
            for (int i = 0; i < chimeCount; i++)
            {
                double u = (i + 1.0) / (chimeCount + 1.0);
                double cx = edgeInset + u * Math.Max(60.0, w - edgeInset * 2.0);
                AddFurinWindChime(cx, isFeathered ? 7.0 : 2.0, i);
            }

            // Minimalist Torii Gate + Sakura watermark on FileBox!
            if (isTallBox)
            {
                Canvas torii = new Canvas { Width = 78, Height = 76, Opacity = 0.24, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 86, Height = 82 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 196, 224), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 196, 224), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -4); Canvas.SetTop(aura, -3);
                torii.Children.Add(aura);

                SolidColorBrush toriiB = new SolidColorBrush(MediaColor.FromRgb(255, 162, 194));
                // Curved top lintel (kasagi) + lower crossbeam + two pillars
                PathFigure topF = new PathFigure { StartPoint = new MediaPoint(6, 18) };
                topF.Segments.Add(new QuadraticBezierSegment(new MediaPoint(39, 25), new MediaPoint(72, 18), true));
                PathGeometry tg = new PathGeometry(); tg.Figures.Add(topF); tg.Freeze();
                torii.Children.Add(new MediaPath { Data = tg, Stroke = toriiB, StrokeThickness = 5.0, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                Rectangle bar2 = new Rectangle { Width = 54, Height = 3.5, Fill = toriiB };
                Canvas.SetLeft(bar2, 12); Canvas.SetTop(bar2, 30);
                Rectangle p1 = new Rectangle { Width = 4.5, Height = 48, Fill = toriiB };
                Rectangle p2 = new Rectangle { Width = 4.5, Height = 48, Fill = toriiB };
                Canvas.SetLeft(p1, 20); Canvas.SetTop(p1, 22);
                Canvas.SetLeft(p2, 53.5); Canvas.SetTop(p2, 22);
                torii.Children.Add(bar2); torii.Children.Add(p1); torii.Children.Add(p2);

                Canvas.SetLeft(torii, w - 84.0); Canvas.SetTop(torii, h - 84.0);
                BgCanvas.Children.Add(torii);
                _watermarkGlow = torii;
                _watermarkBaseOp = 0.24;
            }

            // Gliding Spring Butterflies (翩飞粉蝶)!
            int bflyCount = isTallBox ? 3 : Math.Max(3, (int)(w / 240.0));
            for (int i = 0; i < bflyCount; i++) AddSpringButterflyGlider(w, h);

            // Authentic heart-notched Sakura petals + full 5-petal blossoms drifting on spring breeze!
            int petalCount = isTallBox ? 14 : Math.Max(12, (int)(w / 62.0));
            for (int i = 0; i < petalCount; i++)
                AddNotchedPetalParticle(w, h, MediaColor.FromArgb(235, 255, 168, 208), MediaColor.FromArgb(245, 255, 232, 244), true);

            int bloomCount = isTallBox ? 4 : Math.Max(3, (int)(w / 220.0));
            for (int i = 0; i < bloomCount; i++) AddFullSakuraBlossomParticle(w, h);
        }

        private static void AddSakuraBough(Canvas target, double x, double y, bool mirror)
        {
            Canvas g = new Canvas { Width = 78, Height = 36, Opacity = 0.72, IsHitTestVisible = false };
            if (mirror) g.RenderTransform = new ScaleTransform(-1, 1, 39, 18);

            PathFigure bf = new PathFigure { StartPoint = new MediaPoint(0, 4) };
            bf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(32, 16), new MediaPoint(72, 10), true));
            PathGeometry bg = new PathGeometry(); bg.Figures.Add(bf); bg.Freeze();
            g.Children.Add(new MediaPath { Data = bg, Stroke = new SolidColorBrush(MediaColor.FromRgb(86, 42, 62)), StrokeThickness = 2.0, StrokeEndLineCap = PenLineCap.Round });

            double[,] pts = new double[,] { { 14, 6 }, { 34, 11 }, { 52, 10 }, { 66, 7 }, { 24, 15 } };
            for (int i = 0; i < 5; i++)
            {
                Canvas flower = CreateFivePetalSakura(i % 2 == 0 ? 11.0 : 8.5);
                Canvas.SetLeft(flower, pts[i, 0] - 5); Canvas.SetTop(flower, pts[i, 1] - 5);
                g.Children.Add(flower);
            }
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private static Canvas CreateFivePetalSakura(double sz)
        {
            Canvas fl = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            double c = sz * 0.5;
            SolidColorBrush pBrush = new SolidColorBrush(MediaColor.FromArgb(238, 255, 214, 234));
            pBrush.Freeze();
            for (int i = 0; i < 5; i++)
            {
                Ellipse pet = new Ellipse
                {
                    Width = sz * 0.36, Height = sz * 0.52, Fill = pBrush,
                    RenderTransform = new RotateTransform(i * 72.0, sz * 0.18, sz * 0.48)
                };
                Canvas.SetLeft(pet, c - sz * 0.18); Canvas.SetTop(pet, c - sz * 0.48);
                fl.Children.Add(pet);
            }
            Ellipse center = new Ellipse { Width = sz * 0.22, Height = sz * 0.22, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 134, 174)) };
            Canvas.SetLeft(center, c - sz * 0.11); Canvas.SetTop(center, c - sz * 0.11);
            fl.Children.Add(center);
            return fl;
        }

        private void AddFurinWindChime(double cx, double topY, int idx)
        {
            Ellipse halo = new Ellipse { Width = 34, Height = 34, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(120, 255, 206, 230), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 206, 230), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - 17); Canvas.SetTop(halo, topY - 4);
            FgCanvas.Children.Add(halo);

            Canvas g = new Canvas { Width = 16, Height = 34, IsHitTestVisible = false };
            RotateTransform sway = new RotateTransform(0, 8, 0);
            g.RenderTransform = sway;

            // Translucent glass bell dome
            Border dome = new Border
            {
                Width = 12, Height = 10, CornerRadius = new CornerRadius(6, 6, 1.5, 1.5),
                Background = new LinearGradientBrush(MediaColor.FromArgb(185, 255, 238, 246), MediaColor.FromArgb(150, 255, 152, 198), 90),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(220, 255, 248, 252)),
                BorderThickness = new Thickness(0.9)
            };
            Canvas.SetLeft(dome, 2); Canvas.SetTop(dome, 3);
            g.Children.Add(dome);

            // Thread + swaying Tanzaku paper wish strip (短册)
            g.Children.Add(new Line { X1 = 8, Y1 = 13, X2 = 8, Y2 = 18, Stroke = new SolidColorBrush(MediaColor.FromArgb(180, 255, 236, 245)), StrokeThickness = 0.8 });
            Rectangle strip = new Rectangle
            {
                Width = 5.5, Height = 14.0, RadiusX = 1, RadiusY = 1,
                Fill = new LinearGradientBrush(MediaColor.FromArgb(220, 255, 236, 244), MediaColor.FromArgb(210, 255, 174, 210), 90)
            };
            Canvas.SetLeft(strip, 5.25); Canvas.SetTop(strip, 18);
            g.Children.Add(strip);

            Canvas.SetLeft(g, cx - 8); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo; node.Core = g; node.SwayTransform = sway; node.SwayAmp = 7.5;
            node.Phase = idx * 1.6; node.Speed = 1.4; node.BaseHaloOpacity = 0.65;
            _nodes.Add(node);
        }

        private void AddSpringButterflyGlider(double w, double h)
        {
            Canvas bf = new Canvas { Width = 14, Height = 12, IsHitTestVisible = false };
            SolidColorBrush wingB = new SolidColorBrush(MediaColor.FromArgb(220, 255, 218, 238));
            SolidColorBrush edgeB = new SolidColorBrush(MediaColor.FromArgb(190, 255, 140, 190));
            Ellipse wl = new Ellipse { Width = 7, Height = 9, Fill = wingB, Stroke = edgeB, StrokeThickness = 0.6, RenderTransform = new RotateTransform(-24, 3.5, 4.5) };
            Ellipse wr = new Ellipse { Width = 7, Height = 9, Fill = wingB, Stroke = edgeB, StrokeThickness = 0.6, RenderTransform = new RotateTransform(24, 3.5, 4.5) };
            Canvas.SetLeft(wl, 0.5); Canvas.SetTop(wl, 1);
            Canvas.SetLeft(wr, 6.5); Canvas.SetTop(wr, 1);
            bf.Children.Add(wl); bf.Children.Add(wr);

            TranslateTransform tf = new TranslateTransform();
            bf.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 16.0 + _rng.NextDouble() * Math.Max(20.0, h * 0.60);
            tf.X = sx; tf.Y = sy;
            double baseOp = 0.55 + _rng.NextDouble() * 0.35;
            bf.Opacity = baseOp;
            FgCanvas.Children.Add(bf);

            ParticleNode p = new ParticleNode();
            p.Visual = bf; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (14.0 + _rng.NextDouble() * 14.0);
            p.DriftAmp = 7.0 + _rng.NextDouble() * 8.0; p.DriftFreq = 2.4 + _rng.NextDouble() * 1.2; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.BaseOpacity = baseOp; p.Kind = 4;
            _particles.Add(p);
        }

        private void AddNotchedPetalParticle(double w, double h, MediaColor c1, MediaColor c2, bool breezeDiagonal)
        {
            double sz = 7.0 + _rng.NextDouble() * 5.0;
            double s = sz / 12.0;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                // Authentic heart-notched sakura/rose petal silhouette
                ctx.BeginFigure(new MediaPoint(6 * s, 11.5 * s), true, true);
                ctx.BezierTo(new MediaPoint(1 * s, 8 * s), new MediaPoint(1 * s, 2 * s), new MediaPoint(4.5 * s, 0.8 * s), true, false);
                ctx.LineTo(new MediaPoint(6 * s, 2.8 * s), true, false);
                ctx.LineTo(new MediaPoint(7.5 * s, 0.8 * s), true, false);
                ctx.BezierTo(new MediaPoint(11 * s, 2 * s), new MediaPoint(11 * s, 8 * s), new MediaPoint(6 * s, 11.5 * s), true, false);
            }
            geo.Freeze();
            LinearGradientBrush pb = new LinearGradientBrush(c2, c1, 60); pb.Freeze();

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            MediaPath petal = new MediaPath { Data = geo, Fill = pb, Width = sz, Height = sz, IsHitTestVisible = false, RenderTransform = tg };

            double bx = 6.0 + _rng.NextDouble() * Math.Max(20.0, w - 12.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.52 + _rng.NextDouble() * 0.40;
            petal.Opacity = baseOp;
            FgCanvas.Children.Add(petal);

            ParticleNode p = new ParticleNode();
            p.Visual = petal; p.Translate = tf; p.Rotate = rot; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vx = breezeDiagonal ? (10.0 + _rng.NextDouble() * 14.0) : 0.0;
            p.Vy = 11.0 + _rng.NextDouble() * 14.0;
            p.DriftAmp = 7.0 + _rng.NextDouble() * 11.0; p.DriftFreq = 0.9 + _rng.NextDouble() * 0.85; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (30.0 + _rng.NextDouble() * 44.0);
            p.Angle = _rng.NextDouble() * 360.0;
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddFullSakuraBlossomParticle(double w, double h)
        {
            double sz = 10.0 + _rng.NextDouble() * 4.5;
            Canvas fl = CreateFivePetalSakura(sz);
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            fl.RenderTransform = tg;

            double bx = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.48 + _rng.NextDouble() * 0.35;
            fl.Opacity = baseOp;
            FgCanvas.Children.Add(fl);

            ParticleNode p = new ParticleNode();
            p.Visual = fl; p.Translate = tf; p.Rotate = rot; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vx = 8.0 + _rng.NextDouble() * 10.0; p.Vy = 10.0 + _rng.NextDouble() * 10.0;
            p.DriftAmp = 6.0 + _rng.NextDouble() * 10.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (20.0 + _rng.NextDouble() * 28.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        // ==================== 6. MID-AUTUMN (中秋节：玉兔满月、流动月云、金桂枝、孔明灯、玉兔小花灯、四瓣金桂) ====================

        private void BuildMidAutumnScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(84, 255, 224, 134),
                MediaColor.FromArgb(30, 120, 168, 228),
                MediaColor.FromArgb(0, 18, 38, 72));

            // Glowing Full Golden Moon with Jade Rabbit silhouette (玉兔望月)!
            double moonSz = isTallBox ? 68.0 : 44.0;
            Canvas moonGroup = new Canvas { Width = moonSz + 30, Height = moonSz + 30, Opacity = isTallBox ? 0.38 : 0.30, IsHitTestVisible = false };
            Ellipse moonHalo = new Ellipse { Width = moonSz + 30, Height = moonSz + 30 };
            RadialGradientBrush mhb = new RadialGradientBrush();
            mhb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 228, 136), 0.0));
            mhb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(55, 255, 214, 108), 0.55));
            mhb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 214, 108), 1.0));
            mhb.Freeze();
            moonHalo.Fill = mhb;
            moonGroup.Children.Add(moonHalo);

            Ellipse moonDisc = new Ellipse { Width = moonSz, Height = moonSz };
            RadialGradientBrush mdb = new RadialGradientBrush { Center = new MediaPoint(0.4, 0.38), GradientOrigin = new MediaPoint(0.35, 0.35) };
            mdb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 252, 224), 0.0));
            mdb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(252, 216, 118), 0.85));
            mdb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(236, 186, 86), 1.0));
            mdb.Freeze();
            moonDisc.Fill = mdb;
            Canvas.SetLeft(moonDisc, 15); Canvas.SetTop(moonDisc, 15);
            moonGroup.Children.Add(moonDisc);

            // Jade Rabbit silhouette inside the moon!
            Canvas rabbit = CreateJadeRabbitSilhouette(moonSz * 0.44, MediaColor.FromArgb(155, 62, 74, 112));
            Canvas.SetLeft(rabbit, 15 + moonSz * 0.28);
            Canvas.SetTop(rabbit, 15 + moonSz * 0.36);
            moonGroup.Children.Add(rabbit);

            Canvas.SetLeft(moonGroup, isTallBox ? (w - moonSz - 34.0) : (w - edgeInset - moonSz - 28.0));
            Canvas.SetTop(moonGroup, isTallBox ? 32.0 : 4.0);
            BgCanvas.Children.Add(moonGroup);
            _watermarkGlow = moonGroup;
            _watermarkBaseOp = isTallBox ? 0.38 : 0.30;

            // Golden Osmanthus corner branch (金桂花枝)
            AddOsmanthusCornerBranch(BgCanvas, edgeInset + 4.0, isTallBox ? 36.0 : 10.0);

            // Drifting translucent moonlight cloud wisps gliding slowly across the sky!
            for (int i = 0; i < (isTallBox ? 3 : 4); i++) AddMoonCloudGlider(w, h);

            // Twinkling moonlight stars across upper canopy
            int starCount = Math.Max(6, (int)(w / 68.0));
            for (int i = 0; i < starCount; i++)
            {
                double sx = edgeInset + 14.0 + ((i + 0.5) / starCount) * Math.Max(30.0, w - edgeInset * 2.0 - 28.0);
                double sy = (isFeathered ? 12.0 : 6.0) + ((i % 3) * 5.0);
                AddFairyBulb(sx, sy, (i % 2 == 0) ? MediaColor.FromRgb(255, 232, 156) : MediaColor.FromRgb(210, 234, 255), i);
            }

            // Rising glowing Kongming Sky Lanterns (孔明灯)
            int lanternCount = isTallBox ? 6 : Math.Max(5, (int)(w / 145.0));
            for (int i = 0; i < lanternCount; i++) AddSkyLanternParticle(w, h);

            // Authentic 4-petal Golden Osmanthus flowers (四瓣金桂) drifting gently!
            int osmCount = isTallBox ? 11 : Math.Max(9, (int)(w / 95.0));
            for (int i = 0; i < osmCount; i++) AddOsmanthusFlowerParticle(w, h);
        }

        private static Canvas CreateJadeRabbitSilhouette(double sz, MediaColor color)
        {
            Canvas r = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            SolidColorBrush b = new SolidColorBrush(color); b.Freeze();
            // Sitting bunny body, head, two long ears & fluffy tail
            Ellipse body = new Ellipse { Width = sz * 0.56, Height = sz * 0.48, Fill = b };
            Canvas.SetLeft(body, sz * 0.24); Canvas.SetTop(body, sz * 0.44);
            Ellipse head = new Ellipse { Width = sz * 0.34, Height = sz * 0.32, Fill = b };
            Canvas.SetLeft(head, sz * 0.16); Canvas.SetTop(head, sz * 0.26);
            Ellipse ear1 = new Ellipse { Width = sz * 0.13, Height = sz * 0.36, Fill = b, RenderTransform = new RotateTransform(-16, sz * 0.06, sz * 0.34) };
            Ellipse ear2 = new Ellipse { Width = sz * 0.13, Height = sz * 0.34, Fill = b, RenderTransform = new RotateTransform(10, sz * 0.06, sz * 0.32) };
            Canvas.SetLeft(ear1, sz * 0.24); Canvas.SetTop(ear1, sz * 0.02);
            Canvas.SetLeft(ear2, sz * 0.34); Canvas.SetTop(ear2, sz * 0.05);
            Ellipse tail = new Ellipse { Width = sz * 0.18, Height = sz * 0.18, Fill = b };
            Canvas.SetLeft(tail, sz * 0.72); Canvas.SetTop(tail, sz * 0.64);
            r.Children.Add(body); r.Children.Add(head); r.Children.Add(ear1); r.Children.Add(ear2); r.Children.Add(tail);
            return r;
        }

        private static void AddOsmanthusCornerBranch(Canvas target, double x, double y)
        {
            Canvas g = new Canvas { Width = 66, Height = 30, Opacity = 0.62, IsHitTestVisible = false };
            PathFigure bf = new PathFigure { StartPoint = new MediaPoint(0, 6) };
            bf.Segments.Add(new QuadraticBezierSegment(new MediaPoint(28, 18), new MediaPoint(60, 12), true));
            PathGeometry bg = new PathGeometry(); bg.Figures.Add(bf); bg.Freeze();
            g.Children.Add(new MediaPath { Data = bg, Stroke = new SolidColorBrush(MediaColor.FromRgb(124, 96, 58)), StrokeThickness = 1.6 });

            SolidColorBrush goldB = new SolidColorBrush(MediaColor.FromRgb(255, 212, 86));
            double[,] pts = new double[,] { { 14, 10 }, { 19, 13 }, { 30, 14 }, { 36, 17 }, { 48, 13 }, { 54, 11 } };
            for (int i = 0; i < 6; i++)
            {
                Ellipse fl = new Ellipse { Width = 4.2, Height = 4.2, Fill = goldB };
                Canvas.SetLeft(fl, pts[i, 0]); Canvas.SetTop(fl, pts[i, 1]);
                g.Children.Add(fl);
            }
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddMoonCloudGlider(double w, double h)
        {
            double cw = 44.0 + _rng.NextDouble() * 28.0;
            Canvas cl = new Canvas { Width = cw, Height = 16, IsHitTestVisible = false };
            LinearGradientBrush cb = new LinearGradientBrush(MediaColor.FromArgb(110, 232, 240, 255), MediaColor.FromArgb(20, 180, 206, 255), 90);
            cb.Freeze();
            Ellipse c1 = new Ellipse { Width = cw * 0.52, Height = 11, Fill = cb };
            Ellipse c2 = new Ellipse { Width = cw * 0.46, Height = 13, Fill = cb };
            Ellipse c3 = new Ellipse { Width = cw * 0.42, Height = 9, Fill = cb };
            Canvas.SetLeft(c1, 0); Canvas.SetTop(c1, 4);
            Canvas.SetLeft(c2, cw * 0.28); Canvas.SetTop(c2, 1);
            Canvas.SetLeft(c3, cw * 0.56); Canvas.SetTop(c3, 5);
            cl.Children.Add(c1); cl.Children.Add(c2); cl.Children.Add(c3);

            TranslateTransform tf = new TranslateTransform();
            cl.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 14.0 + _rng.NextDouble() * Math.Min(70.0, h * 0.45);
            tf.X = sx; tf.Y = sy;
            double baseOp = 0.35 + _rng.NextDouble() * 0.25;
            cl.Opacity = baseOp;
            BgCanvas.Children.Add(cl);

            ParticleNode p = new ParticleNode();
            p.Visual = cl; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = 7.0 + _rng.NextDouble() * 7.0; p.DriftAmp = 1.5; p.DriftFreq = 0.5; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 4;
            _particles.Add(p);
        }

        private void AddOsmanthusFlowerParticle(double w, double h)
        {
            double sz = 6.5 + _rng.NextDouble() * 3.5;
            Canvas fl = new Canvas { Width = sz, Height = sz, IsHitTestVisible = false };
            SolidColorBrush gb = new SolidColorBrush(MediaColor.FromArgb(235, 255, 214, 92)); gb.Freeze();
            double c = sz * 0.5;
            for (int i = 0; i < 4; i++)
            {
                Ellipse pet = new Ellipse { Width = sz * 0.36, Height = sz * 0.48, Fill = gb, RenderTransform = new RotateTransform(i * 90.0, sz * 0.18, sz * 0.46) };
                Canvas.SetLeft(pet, c - sz * 0.18); Canvas.SetTop(pet, c - sz * 0.46);
                fl.Children.Add(pet);
            }
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, c, c);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            fl.RenderTransform = tg;

            double px = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.48 + _rng.NextDouble() * 0.38;
            fl.Opacity = baseOp;
            FgCanvas.Children.Add(fl);

            ParticleNode p = new ParticleNode();
            p.Visual = fl; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vx = 6.0 + _rng.NextDouble() * 8.0; p.Vy = 10.0 + _rng.NextDouble() * 10.0;
            p.DriftAmp = 6.0 + _rng.NextDouble() * 8.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (24.0 + _rng.NextDouble() * 32.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void AddSkyLanternParticle(double w, double h)
        {
            double scale = 0.72 + _rng.NextDouble() * 0.45;
            double lw = 14.0 * scale;
            double lh = 18.0 * scale;
            Canvas sky = new Canvas { Width = lw + 16, Height = lh + 16, IsHitTestVisible = false };

            Ellipse glow = new Ellipse { Width = lw + 16, Height = lh + 16 };
            RadialGradientBrush gb = new RadialGradientBrush();
            gb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 198, 84), 0.0));
            gb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 164, 52), 1.0));
            gb.Freeze();
            glow.Fill = gb;
            sky.Children.Add(glow);

            Border body = new Border
            {
                Width = lw, Height = lh,
                CornerRadius = new CornerRadius(lw * 0.42, lw * 0.42, 2, 2),
                Background = new LinearGradientBrush(MediaColor.FromArgb(220, 255, 186, 78), MediaColor.FromArgb(245, 255, 240, 170), 90),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(170, 255, 212, 112)), BorderThickness = new Thickness(0.8)
            };
            Canvas.SetLeft(body, 8); Canvas.SetTop(body, 8);
            sky.Children.Add(body);

            TranslateTransform tf = new TranslateTransform();
            sky.RenderTransform = tf;
            double bx = 14.0 + _rng.NextDouble() * Math.Max(20.0, w - 40.0);
            double py = _rng.NextDouble() * h;
            tf.X = bx; tf.Y = py;
            double baseOp = 0.56 + _rng.NextDouble() * 0.34;
            sky.Opacity = baseOp;
            FgCanvas.Children.Add(sky);

            ParticleNode p = new ParticleNode();
            p.Visual = sky; p.Translate = tf; p.BaseX = bx; p.X = bx; p.Y = py;
            p.Vy = -(7.0 + _rng.NextDouble() * 7.5);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 9.0; p.DriftFreq = 0.65 + _rng.NextDouble() * 0.55; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 1;
            _particles.Add(p);
        }

        // ==================== 7. HALLOWEEN (万圣节：双角蛛网+悬丝小蜘蛛、飘浮萌幽灵、女巫帽南瓜灯、蝙蝠群、玉米糖) ====================

        private void BuildHalloweenScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(6.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(80, 255, 138, 36),
                MediaColor.FromArgb(38, 152, 74, 246),
                MediaColor.FromArgb(0, 42, 20, 70));

            // Dual corner spiderwebs + bobbing little spider on a silk thread!
            if (!isFeathered)
            {
                AddCobwebCorner(BgCanvas, 0, 0, isTallBox ? 52.0 : 36.0, false);
                AddCobwebCorner(BgCanvas, w - (isTallBox ? 52.0 : 36.0), 0, isTallBox ? 52.0 : 36.0, true);
            }
            AddDanglingSpider(edgeInset + 22.0, isFeathered ? 8.0 : 2.0);

            // Jack-o'-Lantern wearing a pointed Witch Hat (戴女巫帽的南瓜灯) on FileBox!
            if (isTallBox)
            {
                Canvas pump = new Canvas { Width = 78, Height = 86, Opacity = 0.26, IsHitTestVisible = false };
                Ellipse aura = new Ellipse { Width = 88, Height = 88 };
                RadialGradientBrush ab = new RadialGradientBrush();
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 255, 142, 34), 0.0));
                ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 142, 34), 1.0));
                ab.Freeze();
                aura.Fill = ab;
                Canvas.SetLeft(aura, -5); Canvas.SetTop(aura, 2);
                pump.Children.Add(aura);

                // Pointed Witch Hat perched on the pumpkin!
                Polygon hatCone = new Polygon
                {
                    Points = new PointCollection(new MediaPoint[] { new MediaPoint(44, 2), new MediaPoint(22, 28), new MediaPoint(56, 28) }),
                    Fill = new SolidColorBrush(MediaColor.FromRgb(48, 22, 78))
                };
                Ellipse hatBrim = new Ellipse { Width = 54, Height = 10, Fill = new SolidColorBrush(MediaColor.FromRgb(64, 30, 102)) };
                Canvas.SetLeft(hatBrim, 12); Canvas.SetTop(hatBrim, 23);
                Rectangle hatBand = new Rectangle { Width = 28, Height = 3.5, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 152, 42)) };
                Canvas.SetLeft(hatBand, 25); Canvas.SetTop(hatBand, 23);
                pump.Children.Add(hatBrim); pump.Children.Add(hatCone); pump.Children.Add(hatBand);

                Ellipse body = new Ellipse { Width = 54, Height = 42, Fill = new SolidColorBrush(MediaColor.FromRgb(255, 132, 28)) };
                Canvas.SetLeft(body, 12); Canvas.SetTop(body, 30);
                pump.Children.Add(body);

                SolidColorBrush glowEye = new SolidColorBrush(MediaColor.FromRgb(255, 242, 150));
                pump.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(25, 46), new MediaPoint(30, 39), new MediaPoint(34, 46) }), Fill = glowEye });
                pump.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(44, 46), new MediaPoint(48, 39), new MediaPoint(53, 46) }), Fill = glowEye });
                pump.Children.Add(new Polygon { Points = new PointCollection(new MediaPoint[] { new MediaPoint(25, 54), new MediaPoint(33, 60), new MediaPoint(39, 57), new MediaPoint(45, 60), new MediaPoint(53, 54), new MediaPoint(47, 64), new MediaPoint(31, 64) }), Fill = glowEye });

                Canvas.SetLeft(pump, w - 82.0); Canvas.SetTop(pump, h - 90.0);
                BgCanvas.Children.Add(pump);
                _watermarkGlow = pump;
                _watermarkBaseOp = 0.26;
            }

            // Flickering spooky mini pumpkin & mystic lights
            MediaColor[] spookyCols = new MediaColor[] { MediaColor.FromRgb(255, 142, 34), MediaColor.FromRgb(184, 106, 255), MediaColor.FromRgb(82, 238, 152) };
            int lightCount = Math.Max(4, (int)((w - edgeInset * 2) / 72.0));
            for (int i = 0; i < lightCount; i++)
            {
                double lx = edgeInset + 20.0 + ((i + 0.5) / lightCount) * Math.Max(40.0, w - edgeInset * 2.0 - 40.0);
                AddFairyBulb(lx, (isFeathered ? 10.0 : 5.0) + ((i % 2) * 4.0), spookyCols[i % spookyCols.Length], i);
            }

            // Cute glowing translucent Ghosts floating upward (飘浮小幽灵)!
            int ghostCount = isTallBox ? 4 : Math.Max(4, (int)(w / 195.0));
            for (int i = 0; i < ghostCount; i++) AddCuteGhostParticle(w, h);

            // Floating Candy Corns (万圣三色玉米糖)!
            int candyCount = isTallBox ? 5 : Math.Max(4, (int)(w / 190.0));
            for (int i = 0; i < candyCount; i++) AddCandyCornParticle(w, h);

            // Gliding Bats across the night sky
            int batCount = isTallBox ? 4 : Math.Max(4, (int)(w / 185.0));
            for (int i = 0; i < batCount; i++) AddBatGliderParticle(w, h);

            // Mystic Wisps
            int wispCount = isTallBox ? 7 : Math.Max(6, (int)(w / 130.0));
            for (int i = 0; i < wispCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(235, 218, 166, 255), MediaColor.FromArgb(135, 158, 76, 245), true);
        }

        private void AddDanglingSpider(double cx, double topY)
        {
            Canvas g = new Canvas { Width = 14, Height = 30, Opacity = 0.72, IsHitTestVisible = false };
            TranslateTransform bob = new TranslateTransform(0, 0);
            g.RenderTransform = bob;

            SolidColorBrush webB = new SolidColorBrush(MediaColor.FromArgb(145, 232, 214, 255));
            SolidColorBrush spB = new SolidColorBrush(MediaColor.FromRgb(28, 14, 42));
            g.Children.Add(new Line { X1 = 7, Y1 = -12, X2 = 7, Y2 = 17, Stroke = webB, StrokeThickness = 0.7 });
            Ellipse body = new Ellipse { Width = 6.5, Height = 6.5, Fill = spB, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 156, 52)), StrokeThickness = 0.6 };
            Canvas.SetLeft(body, 3.75); Canvas.SetTop(body, 16);
            g.Children.Add(body);
            // Tiny spider legs
            for (int i = -1; i <= 1; i++)
            {
                g.Children.Add(new Line { X1 = 4, Y1 = 19 + i * 1.5, X2 = 0.5, Y2 = 17.5 + i * 2.5, Stroke = spB, StrokeThickness = 0.8 });
                g.Children.Add(new Line { X1 = 10, Y1 = 19 + i * 1.5, X2 = 13.5, Y2 = 17.5 + i * 2.5, Stroke = spB, StrokeThickness = 0.8 });
            }
            Canvas.SetLeft(g, cx); Canvas.SetTop(g, topY);
            FgCanvas.Children.Add(g);

            SwingGlowNode node = new SwingGlowNode();
            node.Core = g; node.BobTransform = bob; node.BobAmp = 6.0;
            node.Phase = 0.4; node.Speed = 1.25;
            _nodes.Add(node);
        }

        private void AddCuteGhostParticle(double w, double h)
        {
            double sz = 13.0 + _rng.NextDouble() * 5.0;
            double s = sz / 16.0;
            Canvas gh = new Canvas { Width = sz, Height = sz * 1.15, IsHitTestVisible = false };

            StreamGeometry bodyGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = bodyGeo.Open())
            {
                ctx.BeginFigure(new MediaPoint(2 * s, 15 * s), true, true);
                ctx.LineTo(new MediaPoint(2 * s, 7 * s), true, false);
                ctx.ArcTo(new MediaPoint(14 * s, 7 * s), new Size(6 * s, 6 * s), 0, false, SweepDirection.Clockwise, true, false);
                ctx.LineTo(new MediaPoint(14 * s, 15 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(11 * s, 13 * s), new MediaPoint(8 * s, 15 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(5 * s, 13 * s), new MediaPoint(2 * s, 15 * s), true, false);
            }
            bodyGeo.Freeze();
            gh.Children.Add(new MediaPath { Data = bodyGeo, Fill = new SolidColorBrush(MediaColor.FromArgb(205, 244, 236, 255)) });
            Ellipse e1 = new Ellipse { Width = 2.0 * s, Height = 2.4 * s, Fill = new SolidColorBrush(MediaColor.FromRgb(42, 18, 66)) };
            Ellipse e2 = new Ellipse { Width = 2.0 * s, Height = 2.4 * s, Fill = new SolidColorBrush(MediaColor.FromRgb(42, 18, 66)) };
            Canvas.SetLeft(e1, 5.2 * s); Canvas.SetTop(e1, 5.8 * s);
            Canvas.SetLeft(e2, 8.8 * s); Canvas.SetTop(e2, 5.8 * s);
            gh.Children.Add(e1); gh.Children.Add(e2);

            TranslateTransform tf = new TranslateTransform();
            gh.RenderTransform = tf;
            double px = 14.0 + _rng.NextDouble() * Math.Max(20.0, w - 28.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.48 + _rng.NextDouble() * 0.34;
            gh.Opacity = baseOp;
            FgCanvas.Children.Add(gh);

            ParticleNode p = new ParticleNode();
            p.Visual = gh; p.Translate = tf; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(8.0 + _rng.NextDouble() * 8.0);
            p.DriftAmp = 8.0 + _rng.NextDouble() * 10.0; p.DriftFreq = 1.0 + _rng.NextDouble() * 0.8; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 1;
            _particles.Add(p);
        }

        private void AddCandyCornParticle(double w, double h)
        {
            double sz = 9.0 + _rng.NextDouble() * 3.5;
            Polygon cc = new Polygon
            {
                Points = new PointCollection(new MediaPoint[] { new MediaPoint(sz * 0.5, 0), new MediaPoint(0, sz), new MediaPoint(sz, sz) }),
                IsHitTestVisible = false
            };
            LinearGradientBrush cb = new LinearGradientBrush { StartPoint = new MediaPoint(0.5, 0), EndPoint = new MediaPoint(0.5, 1) };
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 250, 240), 0.0));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 250, 240), 0.30));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 146, 32), 0.34));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 146, 32), 0.68));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 218, 62), 0.72));
            cb.GradientStops.Add(new GradientStop(MediaColor.FromRgb(255, 218, 62), 1.0));
            cb.Freeze();
            cc.Fill = cb;

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            cc.RenderTransform = tg;

            double px = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.34;
            cc.Opacity = baseOp;
            FgCanvas.Children.Add(cc);

            ParticleNode p = new ParticleNode();
            p.Visual = cc; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = 11.0 + _rng.NextDouble() * 11.0;
            p.DriftAmp = 5.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.7; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (26.0 + _rng.NextDouble() * 34.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private static void AddCobwebCorner(Canvas target, double x, double y, double sz, bool mirror)
        {
            Canvas g = new Canvas { Width = sz, Height = sz, Opacity = 0.50, IsHitTestVisible = false };
            if (mirror) g.RenderTransform = new ScaleTransform(-1, 1, sz * 0.5, sz * 0.5);
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                for (int i = 0; i < 4; i++)
                {
                    double ang = (i * 0.25 + 0.08) * Math.PI * 0.5;
                    ctx.BeginFigure(new MediaPoint(0, 0), false, false);
                    ctx.LineTo(new MediaPoint(Math.Cos(ang) * sz, Math.Sin(ang) * sz), true, false);
                }
                for (int r = 1; r <= 3; r++)
                {
                    double rad = sz * (r / 3.4);
                    ctx.BeginFigure(new MediaPoint(rad, 0), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(rad * 0.65, rad * 0.65), new MediaPoint(0, rad), true, false);
                }
            }
            geo.Freeze();
            g.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(135, 232, 214, 255)), StrokeThickness = 0.9 });
            Canvas.SetLeft(g, x); Canvas.SetTop(g, y);
            target.Children.Add(g);
        }

        private void AddBatGliderParticle(double w, double h)
        {
            double sz = 11.0 + _rng.NextDouble() * 5.0;
            double s = sz / 20.0;
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(10 * s, 9 * s), true, true);
                ctx.QuadraticBezierTo(new MediaPoint(5 * s, 2 * s), new MediaPoint(0, 7 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(4 * s, 9 * s), new MediaPoint(6 * s, 12 * s), true, false);
                ctx.LineTo(new MediaPoint(10 * s, 10.5 * s), true, false);
                ctx.LineTo(new MediaPoint(14 * s, 12 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(16 * s, 9 * s), new MediaPoint(20 * s, 7 * s), true, false);
                ctx.QuadraticBezierTo(new MediaPoint(15 * s, 2 * s), new MediaPoint(10 * s, 9 * s), true, false);
            }
            geo.Freeze();
            MediaPath bat = new MediaPath
            {
                Data = geo, Fill = new SolidColorBrush(MediaColor.FromArgb(195, 26, 12, 42)),
                Stroke = new SolidColorBrush(MediaColor.FromArgb(145, 255, 168, 72)), StrokeThickness = 0.6,
                Width = sz, Height = sz * 0.7, IsHitTestVisible = false
            };

            TranslateTransform tf = new TranslateTransform();
            bat.RenderTransform = tf;
            double sx = _rng.NextDouble() * w;
            double sy = 14.0 + _rng.NextDouble() * Math.Max(18.0, h * 0.55);
            tf.X = sx; tf.Y = sy;
            double baseOp = 0.58 + _rng.NextDouble() * 0.30;
            bat.Opacity = baseOp;
            FgCanvas.Children.Add(bat);

            ParticleNode p = new ParticleNode();
            p.Visual = bat; p.Translate = tf; p.X = sx; p.Y = sy; p.BaseX = sy;
            p.Vx = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (18.0 + _rng.NextDouble() * 18.0);
            p.DriftAmp = 5.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 2.6 + _rng.NextDouble() * 1.4; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.BaseOpacity = baseOp; p.Kind = 4;
            _particles.Add(p);
        }

        // ==================== 8. NAIWA FUN THEME (奶蛙趣味 · 雷霆大笑互动 + 原声播放) ====================

        private void BuildNaiwaScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(8.0, cornerRadius * 0.50));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(88, 255, 232, 76),
                MediaColor.FromArgb(40, 150, 240, 82),
                MediaColor.FromArgb(0, 136, 104, 18));

            // Thunder lightning bolts overlay (flashes dramatically during Thunder Laugh!)
            Canvas bolts = new Canvas { Width = w, Height = h, Opacity = 0.0, IsHitTestVisible = false };
            AddLightningBolt(bolts, w * 0.18, 0, h * 0.78, MediaColor.FromRgb(255, 248, 128));
            AddLightningBolt(bolts, w * 0.72, 0, h * 0.85, MediaColor.FromRgb(144, 255, 250));
            if (w > 450) AddLightningBolt(bolts, w * 0.46, 0, h * 0.72, MediaColor.FromRgb(255, 236, 98));
            BgCanvas.Children.Add(bolts);
            _naiwaLightningOverlay = bolts;

            // Top electric lightning-sparkle nodes
            MediaColor[] boltCols = new MediaColor[]
            {
                MediaColor.FromRgb(255, 236, 82),
                MediaColor.FromRgb(152, 248, 96),
                MediaColor.FromRgb(124, 242, 255)
            };
            int nodeCount = Math.Max(4, (int)((w - edgeInset * 2) / 76.0));
            for (int i = 0; i < nodeCount; i++)
            {
                double lx = edgeInset + 16.0 + ((i + 0.5) / nodeCount) * Math.Max(40.0, w - edgeInset * 2.0 - 32.0);
                AddFairyBulb(lx, (isFeathered ? 10.0 : 5.0) + ((i % 2) * 3.5), boltCols[i % boltCols.Length], i);
            }

            // Authentic Real-Meme Interactive Naiwa Sprite (idle zen -> hover heart -> roaring belly/closeup laugh!)
            double mw = isTallBox ? 76.0 : 56.0;
            double mh = isTallBox ? 84.0 : 62.0;
            Canvas mascot = CreateInteractiveNaiwaMascot(mw, mh);
            double mx = isTallBox ? (w - mw - 10.0) : (w - edgeInset - mw - 4.0);
            double my = h - mh - (isTallBox ? 8.0 : 2.0);
            Canvas.SetLeft(mascot, mx);
            Canvas.SetTop(mascot, my);
            InteractiveCanvas.Children.Add(mascot);
            _naiwaCenterX = mx + mw * 0.5;
            _naiwaCenterY = my + mh * 0.45;

            // Floating Mini Naiwa Sticker Particles (real authentic Naiwa sprites drifting & rotating across the glass!)
            string[] naiwaSprites = new string[]
            {
                "GlassDesk.naiwa_cut_idle.png",
                "GlassDesk.naiwa_cut_heart.png",
                "GlassDesk.naiwa_cut_belly.png",
                "GlassDesk.naiwa_cut_laugh.png"
            };
            int miniNaiwaCount = isTallBox ? 10 : Math.Max(9, (int)(w / 92.0));
            for (int i = 0; i < miniNaiwaCount; i++)
            {
                AddMiniNaiwaParticle(w, h, naiwaSprites[i % naiwaSprites.Length], i % 2 == 0);
            }

            int spCount = isTallBox ? 5 : Math.Max(4, (int)(w / 180.0));
            for (int i = 0; i < spCount; i++)
                AddSparkleParticle(w, h, MediaColor.FromArgb(245, 255, 242, 108), true);
        }

        private void AddMiniNaiwaParticle(double w, double h, string resName, bool rise)
        {
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(resName);
            if (bmp == null) return;

            double sz = 18.0 + _rng.NextDouble() * 14.0;
            MediaImage img = new MediaImage
            {
                Source = bmp,
                Width = sz,
                Height = sz,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(rot);
            tg.Children.Add(tf);
            img.RenderTransform = tg;

            double px = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - sz - 10.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.42 + _rng.NextDouble() * 0.34;
            img.Opacity = baseOp;
            FgCanvas.Children.Add(img);

            ParticleNode p = new ParticleNode();
            p.Visual = img; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = rise ? -(10.0 + _rng.NextDouble() * 12.0) : (10.0 + _rng.NextDouble() * 12.0);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 10.0;
            p.DriftFreq = 0.8 + _rng.NextDouble() * 0.9;
            p.DriftPhase = _rng.NextDouble() * Math.PI * 2.0;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (18.0 + _rng.NextDouble() * 30.0);
            p.Angle = -20.0 + _rng.NextDouble() * 40.0;
            p.BaseOpacity = baseOp;
            p.Kind = 0;
            _particles.Add(p);
        }

        private static void AddLightningBolt(Canvas target, double startX, double topY, double len, MediaColor color)
        {
            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(new MediaPoint(startX, topY), false, false);
                ctx.LineTo(new MediaPoint(startX - 10, topY + len * 0.32), true, false);
                ctx.LineTo(new MediaPoint(startX + 4, topY + len * 0.38), true, false);
                ctx.LineTo(new MediaPoint(startX - 14, topY + len * 0.72), true, false);
                ctx.LineTo(new MediaPoint(startX + 2, topY + len * 0.76), true, false);
                ctx.LineTo(new MediaPoint(startX - 8, topY + len), true, false);
            }
            geo.Freeze();
            target.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(140, color.R, color.G, color.B)), StrokeThickness = 5.5, StrokeLineJoin = PenLineJoin.Round });
            target.Children.Add(new MediaPath { Data = geo, Stroke = new SolidColorBrush(MediaColor.FromArgb(250, 255, 255, 245)), StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round });
        }

        private Canvas CreateInteractiveNaiwaMascot(double w, double h)
        {
            Canvas root = new Canvas
            {
                Width = w,
                Height = h,
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_naiwa_tip")
            };

            _naiwaScale = new ScaleTransform(1.0, 1.0, w * 0.5, h * 0.88);
            _naiwaShake = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_naiwaScale);
            tg.Children.Add(_naiwaShake);
            root.RenderTransform = tg;

            // Soft golden-lime electric aura behind the authentic Naiwa sticker
            Ellipse aura = new Ellipse { Width = w * 1.16, Height = h * 1.08, IsHitTestVisible = false };
            RadialGradientBrush ab = new RadialGradientBrush();
            ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(135, 255, 234, 82), 0.0));
            ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(40, 152, 248, 92), 0.55));
            ab.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 234, 82), 1.0));
            ab.Freeze();
            aura.Fill = ab;
            Canvas.SetLeft(aura, -w * 0.08); Canvas.SetTop(aura, -h * 0.04);
            root.Children.Add(aura);

            _naiwaSpriteImg = new MediaImage
            {
                Width = w,
                Height = h,
                Stretch = Stretch.Uniform,
                Source = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.naiwa_cut_idle.png")
            };
            RenderOptions.SetBitmapScalingMode(_naiwaSpriteImg, BitmapScalingMode.HighQuality);
            root.Children.Add(_naiwaSpriteImg);

            root.MouseEnter += delegate
            {
                _naiwaHovered = true;
                UpdateNaiwaSpriteVisual();
                if (_naiwaLaughTimer <= 0 && _naiwaScale != null)
                {
                    _naiwaScale.ScaleX = 1.12;
                    _naiwaScale.ScaleY = 1.12;
                }
            };
            root.MouseLeave += delegate
            {
                _naiwaHovered = false;
                UpdateNaiwaSpriteVisual();
                if (_naiwaLaughTimer <= 0 && _naiwaScale != null)
                {
                    _naiwaScale.ScaleX = 1.0;
                    _naiwaScale.ScaleY = 1.0;
                }
            };
            root.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs ev) { ev.Handled = true; };
            root.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                NaiwaAudioPlayer.PlayThunderLaugh();
            };

            return root;
        }

        private void AddComicTextParticle(double w, double h, string text)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 11 + _rng.Next(5),
                FontWeight = FontWeights.ExtraBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush((text == "⚡") ? MediaColor.FromRgb(255, 244, 102) : MediaColor.FromRgb(220, 255, 112)),
                IsHitTestVisible = false
            };
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, 6, 6);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            tb.RenderTransform = tg;

            double px = 12.0 + _rng.NextDouble() * Math.Max(20.0, w - 24.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.42 + _rng.NextDouble() * 0.38;
            tb.Opacity = baseOp;
            FgCanvas.Children.Add(tb);

            ParticleNode p = new ParticleNode();
            p.Visual = tb; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(10.0 + _rng.NextDouble() * 12.0);
            p.DriftAmp = 6.0 + _rng.NextDouble() * 8.0; p.DriftFreq = 1.1 + _rng.NextDouble() * 0.8; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (16.0 + _rng.NextDouble() * 20.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        private void SpawnNaiwaLaughBurst()
        {
            string[] burstSprites = new string[]
            {
                "GlassDesk.naiwa_cut_belly.png",
                "GlassDesk.naiwa_cut_laugh.png",
                "GlassDesk.naiwa_cut_heart.png",
                "GlassDesk.naiwa_cut_idle.png"
            };
            for (int i = 0; i < 12; i++)
            {
                UIElement vis;
                TranslateTransform tf = new TranslateTransform(_naiwaCenterX, _naiwaCenterY);
                if (i % 3 != 2)
                {
                    // Erupting mini laughing Naiwa stickers!
                    double sz = 20.0 + _rng.NextDouble() * 14.0;
                    MediaImage img = new MediaImage
                    {
                        Source = NaiwaAudioPlayer.LoadEmbeddedSprite(burstSprites[i % burstSprites.Length]),
                        Width = sz,
                        Height = sz,
                        Stretch = Stretch.Uniform,
                        IsHitTestVisible = false
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    RotateTransform rot = new RotateTransform(-18 + _rng.Next(36), sz * 0.5, sz * 0.5);
                    TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
                    img.RenderTransform = tg;
                    vis = img;
                }
                else
                {
                    TextBlock tb = new TextBlock
                    {
                        Text = (i % 6 == 2) ? "⚡" : "哈哈哈!",
                        FontSize = 13 + _rng.Next(5),
                        FontWeight = FontWeights.Black,
                        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                        Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 242, 92)),
                        IsHitTestVisible = false,
                        RenderTransform = tf
                    };
                    vis = tb;
                }
                FgCanvas.Children.Add(vis);

                double ang = -Math.PI * 0.12 - _rng.NextDouble() * Math.PI * 0.82;
                double spd = 62.0 + _rng.NextDouble() * 105.0;
                ParticleNode p = new ParticleNode();
                p.Visual = vis; p.Translate = tf;
                p.X = _naiwaCenterX; p.Y = _naiwaCenterY;
                p.Vx = Math.Cos(ang) * spd;
                p.Vy = Math.Sin(ang) * spd;
                p.LifePhase = 0.0;
                p.LifeSpeed = 0.52 + _rng.NextDouble() * 0.32;
                p.BaseOpacity = 0.96;
                _burstParticles.Add(p);
            }
        }

        // ==================== 9. MINECRAFT THEME (我的世界 · 草方块像素顶边、闪烁像素火把、苦力怕与钻石矿、经验球) ====================

        private void BuildMinecraftScene(double w, double h, double cornerRadius, bool isFeathered)
        {
            bool isTallBox = (h > 150.0);
            double edgeInset = isFeathered
                ? Math.Min(w * 0.12, Math.Max(14.0, cornerRadius * 0.55))
                : Math.Min(w * 0.14, Math.Max(4.0, cornerRadius * 0.45));

            AddTopAmbientWash(w, h, isTallBox,
                MediaColor.FromArgb(72, 128, 232, 92),
                MediaColor.FromArgb(30, 74, 224, 214),
                MediaColor.FromArgb(0, 34, 66, 36));

            // 1. Stepped Minecraft Grass-Block Pixel Overhang along the top edge (草方块像素锯齿顶边)!
            double pxSz = 6.0;
            MediaColor[] grassCols = new MediaColor[]
            {
                MediaColor.FromArgb(205, 92, 196, 62),
                MediaColor.FromArgb(195, 76, 172, 48),
                MediaColor.FromArgb(215, 114, 218, 78),
                MediaColor.FromArgb(185, 62, 146, 40)
            };
            int colsCount = Math.Max(4, (int)Math.Floor((w - edgeInset * 2.0) / pxSz));
            int[] stepPattern = new int[] { 2, 1, 2, 3, 1, 2, 2, 1, 3, 2, 1, 2 };
            double startGX = edgeInset;
            double topGY = isFeathered ? 4.0 : 0.0;

            for (int c = 0; c < colsCount; c++)
            {
                int depth = stepPattern[c % stepPattern.Length];
                for (int r = 0; r < depth; r++)
                {
                    Rectangle block = new Rectangle
                    {
                        Width = pxSz,
                        Height = pxSz,
                        Fill = new SolidColorBrush(grassCols[(c * 3 + r) % grassCols.Length]),
                        SnapsToDevicePixels = true,
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(block, startGX + c * pxSz);
                    Canvas.SetTop(block, topGY + r * pxSz);
                    BgCanvas.Children.Add(block);
                }
            }

            // 2. Bottom Pixel Stone + Shimmering Diamond Ore & Redstone Ore strip (底部钻石/红石矿层)!
            if (!isFeathered)
            {
                int bCols = Math.Max(4, (int)Math.Ceiling(w / pxSz));
                for (int c = 0; c < bCols; c++)
                {
                    int rows = (c % 4 == 0 || c % 7 == 0) ? 2 : 1;
                    for (int r = 0; r < rows; r++)
                    {
                        bool isDiamond = ((c * 7 + r * 3) % 13 == 0);
                        bool isRedstone = (!isDiamond && (c * 5 + r * 2) % 17 == 0);
                        MediaColor bc = isDiamond
                            ? MediaColor.FromArgb(220, 82, 242, 234)
                            : (isRedstone
                                ? MediaColor.FromArgb(210, 242, 56, 56)
                                : MediaColor.FromArgb(115, (byte)(88 + (c % 3) * 14), (byte)(94 + (c % 2) * 12), 98));
                        Rectangle st = new Rectangle { Width = pxSz, Height = pxSz, Fill = new SolidColorBrush(bc), SnapsToDevicePixels = true, IsHitTestVisible = false };
                        Canvas.SetLeft(st, c * pxSz);
                        Canvas.SetTop(st, h - (r + 1) * pxSz);
                        BgCanvas.Children.Add(st);
                    }
                }
            }

            // 3. Mounted Flickering Pixel Torches along the top (闪烁像素火把 + 暖橘光晕)!
            int torchCount = isTallBox ? 2 : Math.Max(3, (int)Math.Round((w - edgeInset * 2.0) / 230.0));
            for (int i = 0; i < torchCount; i++)
            {
                double u = (i + 1.0) / (torchCount + 1.0);
                double tx = edgeInset + u * Math.Max(60.0, w - edgeInset * 2.0);
                AddMinecraftTorch(tx, topGY + 5.0, i);
            }

            // 4. Authentic 3D Isometric Minecraft Creeper Watermark on FileBox!
            if (isTallBox)
            {
                BitmapSource crBmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.fest.mc_creeper.png");
                if (crBmp != null)
                {
                    MediaImage creeperImg = new MediaImage
                    {
                        Source = crBmp,
                        Width = 42,
                        Height = 84,
                        Stretch = Stretch.Uniform,
                        Opacity = 0.34,
                        IsHitTestVisible = false
                    };
                    RenderOptions.SetBitmapScalingMode(creeperImg, BitmapScalingMode.HighQuality);
                    Canvas.SetLeft(creeperImg, w - 54.0);
                    Canvas.SetTop(creeperImg, h - 92.0);
                    BgCanvas.Children.Add(creeperImg);
                    _watermarkGlow = creeperImg;
                    _watermarkBaseOp = 0.34;
                }
            }

            // 5. Authentic Minecraft Particles: Glowing XP Orbs (经验球) + Pixel Enchanting/Diamond/Nether Cubes!
            int xpCount = isTallBox ? 11 : Math.Max(9, (int)(w / 90.0));
            for (int i = 0; i < xpCount; i++)
                AddSoftBokehOrb(w, h, MediaColor.FromArgb(245, 224, 255, 92), MediaColor.FromArgb(145, 96, 240, 72), true);

            MediaColor[] cubeCols = new MediaColor[]
            {
                MediaColor.FromArgb(230, 86, 242, 234),  // Diamond cyan
                MediaColor.FromArgb(225, 196, 108, 255), // Nether portal purple
                MediaColor.FromArgb(230, 255, 174, 56),  // Torch ember amber
                MediaColor.FromArgb(225, 118, 232, 82)   // Emerald green
            };
            int cubeCount = isTallBox ? 14 : Math.Max(12, (int)(w / 72.0));
            for (int i = 0; i < cubeCount; i++) AddPixelCubeParticle(w, h, cubeCols[i % cubeCols.Length]);
        }

        private void AddMinecraftTorch(double cx, double topY, int idx)
        {
            // Warm flickering torchlight radial halo
            Ellipse halo = new Ellipse { Width = 46, Height = 46, IsHitTestVisible = false };
            RadialGradientBrush hb = new RadialGradientBrush();
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(150, 255, 178, 52), 0.0));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 255, 118, 24), 0.45));
            hb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 118, 24), 1.0));
            hb.Freeze();
            halo.Fill = hb;
            Canvas.SetLeft(halo, cx - 23); Canvas.SetTop(halo, topY - 16);
            FgCanvas.Children.Add(halo);

            // Authentic Minecraft pixel torch sprite
            BitmapSource torchBmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.fest.mc_torch.png");
            if (torchBmp != null)
            {
                MediaImage tImg = new MediaImage
                {
                    Source = torchBmp,
                    Width = 22,
                    Height = 22,
                    Stretch = Stretch.Uniform,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(tImg, BitmapScalingMode.NearestNeighbor);
                Canvas.SetLeft(tImg, cx - 11); Canvas.SetTop(tImg, topY - 2);
                FgCanvas.Children.Add(tImg);
            }

            SwingGlowNode node = new SwingGlowNode();
            node.Halo = halo;
            node.Phase = idx * 1.9 + _rng.NextDouble(); node.Speed = 3.8 + (idx % 3) * 0.9;
            node.BaseHaloOpacity = 0.78;
            _nodes.Add(node);
        }

        private static Canvas CreatePixelCreeperWatermark(double sz)
        {
            double u = sz / 8.0;
            Canvas g = new Canvas { Width = sz, Height = sz, Opacity = 0.28, SnapsToDevicePixels = true, IsHitTestVisible = false };
            // 8x8 pixel green Creeper head background
            Rectangle bg = new Rectangle
            {
                Width = sz, Height = sz,
                Fill = new SolidColorBrush(MediaColor.FromRgb(82, 186, 68)),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(152, 248, 128)),
                StrokeThickness = 1.2
            };
            g.Children.Add(bg);

            // Classic Minecraft Creeper face black pixel rectangles
            SolidColorBrush blk = new SolidColorBrush(MediaColor.FromRgb(18, 32, 18));
            double[,] rects = new double[,]
            {
                { 1, 2, 2, 2 }, // left eye
                { 5, 2, 2, 2 }, // right eye
                { 3, 4, 2, 2 }, // nose
                { 2, 5, 4, 2 }, // mouth top
                { 2, 6, 1, 2 }, // mouth left fang
                { 5, 6, 1, 2 }  // mouth right fang
            };
            for (int i = 0; i < 6; i++)
            {
                Rectangle r = new Rectangle { Width = rects[i, 2] * u, Height = rects[i, 3] * u, Fill = blk };
                Canvas.SetLeft(r, rects[i, 0] * u); Canvas.SetTop(r, rects[i, 1] * u);
                g.Children.Add(r);
            }
            return g;
        }

        private void AddPixelCubeParticle(double w, double h, MediaColor color)
        {
            double sz = 4.0 + _rng.Next(4); // crisp 4-7px square pixel!
            Rectangle sq = new Rectangle
            {
                Width = sz, Height = sz,
                Fill = new SolidColorBrush(color),
                Stroke = new SolidColorBrush(MediaColor.FromArgb(145, 255, 255, 255)),
                StrokeThickness = 0.6,
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
            TranslateTransform tf = new TranslateTransform();
            RotateTransform rot = new RotateTransform(0, sz * 0.5, sz * 0.5);
            TransformGroup tg = new TransformGroup(); tg.Children.Add(rot); tg.Children.Add(tf);
            sq.RenderTransform = tg;

            double px = 10.0 + _rng.NextDouble() * Math.Max(20.0, w - 20.0);
            double py = _rng.NextDouble() * h;
            tf.X = px; tf.Y = py;
            double baseOp = 0.45 + _rng.NextDouble() * 0.42;
            sq.Opacity = baseOp;
            FgCanvas.Children.Add(sq);

            ParticleNode p = new ParticleNode();
            p.Visual = sq; p.Translate = tf; p.Rotate = rot; p.BaseX = px; p.X = px; p.Y = py;
            p.Vy = -(8.0 + _rng.NextDouble() * 12.0);
            p.DriftAmp = 4.0 + _rng.NextDouble() * 7.0; p.DriftFreq = 0.8 + _rng.NextDouble() * 0.8; p.DriftPhase = _rng.NextDouble() * 6.28;
            p.RotSpeed = (_rng.Next(2) == 0 ? 1.0 : -1.0) * (24.0 + _rng.NextDouble() * 38.0);
            p.BaseOpacity = baseOp; p.Kind = 0;
            _particles.Add(p);
        }

        // ==================== 60FPS ANIMATION TICK ====================

        public void Tick(double dt, double elapsedSeconds)
        {
            if (!IsActive || BgCanvas.Visibility != Visibility.Visible) return;

            if (_starryAmbient != null)
            {
                _starryAmbientAccum += dt;
                if (_starryAmbientAccum >= 0.032)
                {
                    _starryAmbientAccum = 0.0;
                    _starryAmbient.UpdateFrame(elapsedSeconds);
                }
                return;
            }

            if (_btthAmbient != null)
            {
                _btthAmbientAccum += dt;
                if (_btthAmbientAccum >= 0.032)
                {
                    _btthAmbientAccum = 0.0;
                    FestivalSettings fset = FestivalEngine.EffectiveSettings;
                    bool redM = (fset != null && fset.ReducedFlashMode);
                    _btthAmbient.UpdateFrame(elapsedSeconds, redM);
                }
                return;
            }

            // Animate interactive Naiwa Thunder Laugh overdrive!
            if (_naiwaLaughTimer > 0.0)
            {
                _naiwaLaughTimer = Math.Max(0.0, _naiwaLaughTimer - dt);
                bool laughing = _naiwaLaughTimer > 0.0;

                if (laughing)
                {
                    double env = Math.Min(1.0, _naiwaLaughTimer / 0.65);
                    if (_naiwaScale != null)
                    {
                        double squash = Math.Sin(elapsedSeconds * 34.0) * 0.16 * env;
                        _naiwaScale.ScaleX = 1.14 - squash;
                        _naiwaScale.ScaleY = 1.14 + squash;
                    }
                    if (_naiwaShake != null)
                    {
                        _naiwaShake.X = Math.Sin(elapsedSeconds * 58.0) * 4.2 * env;
                        _naiwaShake.Y = -Math.Abs(Math.Sin(elapsedSeconds * 26.0)) * 5.5 * env;
                    }
                    if (_naiwaLightningOverlay != null)
                    {
                        double flash = Math.Pow(0.5 + 0.5 * Math.Sin(elapsedSeconds * 24.0), 4.0);
                        _naiwaLightningOverlay.Opacity = flash * 0.85 * env;
                    }
                }
                else
                {
                    UpdateNaiwaSpriteVisual();
                    if (_naiwaScale != null) { _naiwaScale.ScaleX = _naiwaHovered ? 1.12 : 1.0; _naiwaScale.ScaleY = _naiwaHovered ? 1.12 : 1.0; }
                    if (_naiwaShake != null) { _naiwaShake.X = 0; _naiwaShake.Y = 0; }
                    if (_naiwaLightningOverlay != null) _naiwaLightningOverlay.Opacity = 0.0;
                }
            }

            // Update temporary explosive comic laugh burst particles
            for (int i = _burstParticles.Count - 1; i >= 0; i--)
            {
                ParticleNode bp = _burstParticles[i];
                bp.LifePhase += bp.LifeSpeed * dt;
                if (bp.LifePhase >= 1.0)
                {
                    FgCanvas.Children.Remove(bp.Visual);
                    _burstParticles.RemoveAt(i);
                    continue;
                }
                bp.X += bp.Vx * dt;
                bp.Y += bp.Vy * dt;
                bp.Vy += 68.0 * dt; // subtle gravity arc
                bp.Translate.X = bp.X;
                bp.Translate.Y = bp.Y;
                bp.Visual.Opacity = bp.BaseOpacity * (1.0 - bp.LifePhase);
            }

            if (_ambientGlow != null)
            {
                _ambientGlow.Opacity = 0.80 + 0.20 * Math.Sin(elapsedSeconds * 1.45);
            }
            if (_watermarkGlow != null)
            {
                _watermarkGlow.Opacity = _watermarkBaseOp * (0.86 + 0.14 * Math.Sin(elapsedSeconds * 1.7 + 0.6));
            }
            if (_clockSecHand != null)
            {
                _clockSecHand.Angle = (elapsedSeconds * 24.0) % 360.0;
                if (_clockMinHand != null) _clockMinHand.Angle = -14.0 + Math.Sin(elapsedSeconds * 0.4) * 8.0;
            }

            for (int i = 0; i < _nodes.Count; i++)
            {
                SwingGlowNode b = _nodes[i];
                double wave = 0.5 + 0.5 * Math.Sin(elapsedSeconds * b.Speed + b.Phase);
                double sparkle = Math.Pow(wave, 1.5);
                if (b.Halo != null) b.Halo.Opacity = 0.22 + b.BaseHaloOpacity * sparkle;
                if (b.InnerGlow != null) b.InnerGlow.Opacity = 0.55 + 0.45 * sparkle;
                if (b.Core != null && b.SwayTransform == null && b.BobTransform == null) b.Core.Opacity = 0.72 + 0.28 * sparkle;
                if (b.SwayTransform != null) b.SwayTransform.Angle = Math.Sin(elapsedSeconds * 1.4 + b.Phase) * b.SwayAmp;
                if (b.BobTransform != null) b.BobTransform.Y = Math.Sin(elapsedSeconds * b.Speed + b.Phase) * b.BobAmp;
            }

            double w = _width;
            double h = _height;
            for (int i = 0; i < _particles.Count; i++)
            {
                ParticleNode p = _particles[i];
                if (p.Kind == 3)
                {
                    p.LifePhase += p.LifeSpeed * dt;
                    if (p.LifePhase >= 1.0)
                    {
                        p.LifePhase -= 1.0;
                        p.X = 22.0 + _rng.NextDouble() * Math.Max(20.0, w - 72.0);
                        p.Y = 10.0 + _rng.NextDouble() * Math.Max(16.0, h * 0.65 - 16.0);
                        p.Translate.X = p.X; p.Translate.Y = p.Y;
                    }
                    double ph = p.LifePhase;
                    double sc = 0.22 + 0.95 * (1.0 - Math.Pow(1.0 - ph, 2.2));
                    if (p.Scale != null) { p.Scale.ScaleX = sc; p.Scale.ScaleY = sc; }
                    double op = (ph < 0.22) ? (ph / 0.22) : Math.Max(0.0, 1.0 - (ph - 0.22) / 0.78);
                    p.Visual.Opacity = p.BaseOpacity * op;
                    continue;
                }
                if (p.Kind == 4)
                {
                    p.X += p.Vx * dt;
                    if (p.Vx > 0 && p.X > w + 38.0) p.X = -38.0;
                    else if (p.Vx < 0 && p.X < -38.0) p.X = w + 38.0;
                    double bob = Math.Sin(elapsedSeconds * p.DriftFreq + p.DriftPhase) * p.DriftAmp;
                    p.Translate.X = p.X; p.Translate.Y = p.BaseX + bob;
                    double edgeFade = 1.0;
                    if (p.X < 18.0) edgeFade = Math.Max(0.0, (p.X + 24.0) / 42.0);
                    else if (p.X > w - 22.0) edgeFade = Math.Max(0.0, (w + 22.0 - p.X) / 44.0);
                    p.Visual.Opacity = p.BaseOpacity * edgeFade;
                    continue;
                }

                p.Y += p.Vy * dt;
                if (Math.Abs(p.Vx) > 0.01)
                {
                    p.BaseX += p.Vx * dt;
                    if (p.BaseX > w + 14.0) p.BaseX = -14.0;
                    else if (p.BaseX < -14.0) p.BaseX = w + 14.0;
                }

                if (p.Vy > 0 && p.Y > h + 16.0)
                {
                    p.Y = -14.0;
                    p.BaseX = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
                }
                else if (p.Vy < 0 && p.Y < -22.0)
                {
                    p.Y = h + 12.0;
                    p.BaseX = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
                }

                double sway = Math.Sin(elapsedSeconds * p.DriftFreq + p.DriftPhase) * p.DriftAmp;
                p.Translate.X = p.BaseX + sway;
                p.Translate.Y = p.Y;

                if ((p.Kind == 0 || p.Kind == 5) && p.Rotate != null)
                {
                    p.Angle = (p.Angle + p.RotSpeed * dt) % 360.0;
                    p.Rotate.Angle = p.Angle;
                }
                if (p.Kind == 5 && p.Scale != null)
                {
                    // 3D-like fluttering confetti ribbon twist
                    p.Scale.ScaleY = 0.25 + 0.75 * Math.Abs(Math.Cos(elapsedSeconds * p.TwinkleSpeed + p.TwinklePhase));
                }

                if (p.Kind == 2)
                {
                    double tw = 0.28 + 0.72 * (0.5 + 0.5 * Math.Sin(elapsedSeconds * p.TwinkleSpeed + p.TwinklePhase));
                    p.Visual.Opacity = p.BaseOpacity * tw;
                }
                else
                {
                    double edgeFade = 1.0;
                    if (p.Y < 10.0) edgeFade = Math.Max(0.0, (p.Y + 12.0) / 22.0);
                    else if (p.Y > h - 14.0) edgeFade = Math.Max(0.0, (h + 8.0 - p.Y) / 22.0);
                    p.Visual.Opacity = p.BaseOpacity * edgeFade;
                }
            }
        }
    }
}
