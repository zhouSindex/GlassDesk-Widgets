using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

namespace GlassDesk
{
    // Zero-dependency procedural 16-bit PCM WAV synthesizer for crisp tactile Easter egg audio.
    // All sounds are lazily cached in memory and fail silently on muted/headless systems.
    internal static class EasterEggSoundSynth
    {
        private const int SampleRate = 22050;
        private static readonly Dictionary<string, byte[]> _cache = new Dictionary<string, byte[]>();
        private static SoundPlayer _player;

        public static void PlayCreeperHiss() { PlayCached("hiss", BuildCreeperHiss); }
        public static void PlayCreeperBoom() { PlayCached("boom", BuildCreeperBoom); }
        public static void PlayIconReturnPop() { PlayCached("pop", BuildReturnPop); }
        public static void PlayChristmasChime() { PlayCached("xmas", BuildChristmasChime); }
        public static void PlayDragonFirework() { PlayCached("dragon", BuildDragonFirework); }
        public static void PlayStarryDayChord() { PlayCached("sday", BuildStarryDayChord); }
        public static void PlayStarryNightChord() { PlayCached("snight", BuildStarryNightChord); }
        public static void PlayMiniSparkle() { PlayCached("spark", BuildMiniSparkle); }

        public static void StopAll()
        {
            try
            {
                if (_player != null) _player.Stop();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private static void PlayCached(string key, Func<byte[]> builder)
        {
            try
            {
                if (ShellNotificationGuard.IsUserBusyOrFullscreen()) return;
                double vol = RenderPerformance.EffectiveAudioVolume;
                if (vol <= 0.001) return;
                byte[] wav;
                if (!_cache.TryGetValue(key, out wav))
                {
                    wav = builder();
                    _cache[key] = wav;
                }
                byte[] playBuf = wav;
                if (vol < 0.995 && wav != null && wav.Length > 44)
                {
                    playBuf = new byte[wav.Length];
                    Buffer.BlockCopy(wav, 0, playBuf, 0, 44);
                    for (int i = 44; i + 1 < wav.Length; i += 2)
                    {
                        short s = (short)(wav[i] | (wav[i + 1] << 8));
                        int scaled = (int)Math.Round(s * vol);
                        if (scaled > 32767) scaled = 32767;
                        else if (scaled < -32768) scaled = -32768;
                        playBuf[i] = (byte)(scaled & 0xFF);
                        playBuf[i + 1] = (byte)((scaled >> 8) & 0xFF);
                    }
                }
                MemoryStream ms = new MemoryStream(playBuf, false);
                if (_player != null)
                {
                    try { _player.Stop(); _player.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
                }
                _player = new SoundPlayer(ms);
                _player.Play();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private static byte[] EncodeWav(short[] samples)
        {
            int dataBytes = samples.Length * 2;
            byte[] buf = new byte[44 + dataBytes];
            using (MemoryStream ms = new MemoryStream(buf))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new char[] { 'W', 'A', 'V', 'E' });
                bw.Write(new char[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(SampleRate);
                bw.Write(SampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new char[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++) bw.Write(samples[i]);
            }
            return buf;
        }

        private static short ClampSample(double v)
        {
            if (v > 0.98) v = 0.98;
            if (v < -0.98) v = -0.98;
            return (short)(v * 32000.0);
        }

        private static byte[] BuildCreeperHiss()
        {
            int n = (int)(SampleRate * 0.68);
            short[] s = new short[n];
            Random rng = new Random(1337);
            double prev = 0.0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double white = rng.NextDouble() * 2.0 - 1.0;
                // High-pass emphasis for iconic sibilant "Tssss..."
                double hp = white - prev * 0.62;
                prev = white;
                double env = Math.Pow(t, 0.55) * (1.0 - Math.Pow(Math.Max(0.0, (t - 0.90) / 0.10), 2.0));
                double crackle = Math.Sin(i * 0.19 + t * 42.0) * 0.08;
                s[i] = ClampSample((hp * 0.24 + crackle) * env);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildCreeperBoom()
        {
            int n = (int)(SampleRate * 0.92);
            short[] s = new short[n];
            Random rng = new Random(4049);
            double lp = 0.0;
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double t = (double)i / n;
                double freq = 135.0 * Math.Exp(-sec * 5.4) + 26.0;
                phase += (Math.PI * 2.0 * freq) / SampleRate;
                double sub = Math.Sin(phase) * Math.Exp(-sec * 3.8) * 0.58;

                double white = rng.NextDouble() * 2.0 - 1.0;
                double alpha = 0.18 * Math.Exp(-sec * 2.4) + 0.035;
                lp += (white - lp) * alpha;
                double roar = lp * Math.Exp(-sec * 2.7) * 1.35;
                double crack = (sec < 0.045) ? (white * (1.0 - sec / 0.045) * 0.42) : 0.0;
                double tail = (t > 0.85) ? (1.0 - (t - 0.85) / 0.15) : 1.0;
                s[i] = ClampSample((sub + roar + crack) * 0.62 * tail);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildReturnPop()
        {
            int n = (int)(SampleRate * 0.22);
            short[] s = new short[n];
            double[] freqs = new double[] { 440.0, 587.33, 880.0 };
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double v = 0.0;
                for (int k = 0; k < freqs.Length; k++)
                {
                    double dt = sec - k * 0.042;
                    if (dt < 0) continue;
                    double env = Math.Exp(-dt * 24.0) * Math.Min(1.0, dt * 260.0);
                    v += Math.Sin(Math.PI * 2.0 * freqs[k] * dt) * env * 0.18;
                }
                s[i] = ClampSample(v);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildBellArpeggio(double[] freqs, double stepSec, double totalSec, double decay, double vol)
        {
            int n = (int)(SampleRate * totalSec);
            short[] s = new short[n];
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double v = 0.0;
                for (int k = 0; k < freqs.Length; k++)
                {
                    double dt = sec - k * stepSec;
                    if (dt < 0) continue;
                    double attack = Math.Min(1.0, dt * 180.0);
                    double env = Math.Exp(-dt * decay) * attack;
                    double f = freqs[k];
                    // Celesta/bell partials (fundamental + 2nd + soft 3rd harmonic shimmer)
                    v += (Math.Sin(Math.PI * 2.0 * f * dt) * 0.68
                        + Math.Sin(Math.PI * 2.0 * f * 2.0 * dt) * Math.Exp(-dt * decay * 1.4) * 0.22
                        + Math.Sin(Math.PI * 2.0 * f * 3.0 * dt) * Math.Exp(-dt * decay * 2.1) * 0.10) * env;
                }
                double fade = (sec > totalSec - 0.12) ? Math.Max(0.0, (totalSec - sec) / 0.12) : 1.0;
                s[i] = ClampSample(v * vol * fade);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildChristmasChime()
        {
            // Shimmering C-major-9 music box arpeggio
            return BuildBellArpeggio(new double[] { 523.25, 659.25, 783.99, 987.77, 1174.66, 1567.98 }, 0.075, 1.35, 3.1, 0.15);
        }

        private static byte[] BuildStarryDayChord()
        {
            // Warm celestial D-major golden fifths
            return BuildBellArpeggio(new double[] { 293.66, 440.00, 587.33, 739.99, 880.00, 1174.66 }, 0.068, 1.35, 2.7, 0.14);
        }

        private static byte[] BuildStarryNightChord()
        {
            // Dreamy crystalline E-minor-9 harp shimmer
            return BuildBellArpeggio(new double[] { 329.63, 493.88, 783.99, 1174.66, 1479.98, 1975.53 }, 0.072, 1.40, 2.6, 0.13);
        }

        private static byte[] BuildDragonFirework()
        {
            int n = (int)(SampleRate * 1.25);
            short[] s = new short[n];
            Random rng = new Random(8888);
            double phase = 0.0;
            double lp = 0.0;
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double v = 0.0;
                // 0.00 - 0.32s: rising rocket whistle
                if (sec < 0.34)
                {
                    double wt = sec / 0.34;
                    double wf = 360.0 + wt * wt * 1120.0;
                    phase += (Math.PI * 2.0 * wf) / SampleRate;
                    double wenv = Math.Sin(wt * Math.PI) * 0.14;
                    v += Math.Sin(phase) * wenv;
                }
                // 0.30s onward: festive firework boom + sparkling golden crackles
                if (sec >= 0.30)
                {
                    double bt = sec - 0.30;
                    double white = rng.NextDouble() * 2.0 - 1.0;
                    lp += (white - lp) * 0.14;
                    double boom = Math.Sin(bt * Math.PI * 2.0 * (96.0 * Math.Exp(-bt * 5.0) + 32.0)) * Math.Exp(-bt * 4.5) * 0.36;
                    double burst = lp * Math.Exp(-bt * 3.8) * 0.55;
                    double sparkle = (bt > 0.14 && ((i % 780) < 34)) ? (white * Math.Exp(-bt * 2.1) * 0.16) : 0.0;
                    v += boom + burst + sparkle;
                }
                // Festive pentatonic gong chime at burst
                if (sec >= 0.31)
                {
                    double ct = sec - 0.31;
                    v += (Math.Sin(Math.PI * 2.0 * 523.25 * ct) * 0.10
                        + Math.Sin(Math.PI * 2.0 * 659.25 * ct) * 0.08
                        + Math.Sin(Math.PI * 2.0 * 783.99 * ct) * 0.07) * Math.Exp(-ct * 3.0);
                }
                double fade = (sec > 1.12) ? Math.Max(0.0, (1.25 - sec) / 0.13) : 1.0;
                s[i] = ClampSample(v * fade * 0.72);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildMiniSparkle()
        {
            return BuildBellArpeggio(new double[] { 987.77, 1318.51, 1975.53 }, 0.028, 0.24, 16.0, 0.11);
        }
    }
}
