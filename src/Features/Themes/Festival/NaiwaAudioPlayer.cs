using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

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
}
