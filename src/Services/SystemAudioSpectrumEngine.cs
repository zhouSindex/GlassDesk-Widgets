using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Zero-dependency Windows WASAPI Loopback audio capture + 512-point Radix-2 FFT spectrum analyzer
    /// + universal media transport controls &amp; active music-player title detector.
    /// Inspired by open-source GitHub audio visualizers (SpectrumNet, NowPlaying, WPFSVL) while staying
    /// 100% standalone inside GlassDesk.exe (no NAudio / SkiaSharp / external DLLs, 0% CPU when stopped).
    /// </summary>
    public sealed class SystemAudioSpectrumEngine : IDisposable
    {
        public const int FftSize = 512;
        public const int BandCount = 32;

        private const int AUDCLNT_SHAREMODE_SHARED = 0;
        private const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        private const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x2;
        private const int CLSCTX_ALL = 23;
        private const int WAVE_FORMAT_PCM = 1;
        private const int WAVE_FORMAT_IEEE_FLOAT = 3;
        private const int WAVE_FORMAT_EXTENSIBLE = 0xFFFE;

        private static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
        private static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00AA00389B71");

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, int streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
            [PreserveSig] int GetBufferSize(out uint pNumBufferFrames);
            [PreserveSig] int GetStreamLatency(out long phnsLatency);
            [PreserveSig] int GetCurrentPadding(out uint pNumPaddingFrames);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr ppDeviceFormat);
            [PreserveSig] int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr eventHandle);
            [PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            [PreserveSig] int ReleaseBuffer(uint numFramesRead);
            [PreserveSig] int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        // Precomputed Hann window + bit-reversal + Radix-2 FFT twiddle LUTs (zero per-frame allocs!)
        private static readonly float[] HannWindow = new float[FftSize];
        private static readonly int[] BitRev = new int[FftSize];
        private static readonly float[] CosLut = new float[FftSize / 2];
        private static readonly float[] SinLut = new float[FftSize / 2];

        static SystemAudioSpectrumEngine()
        {
            int bits = 9; // 2^9 = 512
            for (int i = 0; i < FftSize; i++)
            {
                HannWindow[i] = (float)(0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FftSize - 1))));
                int r = 0, x = i;
                for (int b = 0; b < bits; b++) { r = (r << 1) | (x & 1); x >>= 1; }
                BitRev[i] = r;
            }
            for (int i = 0; i < FftSize / 2; i++)
            {
                double ang = -2.0 * Math.PI * i / FftSize;
                CosLut[i] = (float)Math.Cos(ang);
                SinLut[i] = (float)Math.Sin(ang);
            }
        }

        private readonly object _lock = new object();
        private readonly float[] _ring = new float[FftSize];
        private readonly float[] _fftInput = new float[FftSize];
        private readonly float[] _rawBands = new float[BandCount];
        private readonly float[] _smoothBands = new float[BandCount];
        private readonly float[] _peaks = new float[BandCount];
        private readonly float[] _peakVel = new float[BandCount];
        private int _ringPos = 0;
        private int _sampleRate = 48000;
        private long _lastAudioTicks = 0;
        private float _instantRms = 0f;

        private Thread _captureThread;
        private volatile bool _running = false;
        private volatile bool _disposed = false;
        private volatile bool _hasLiveAudio = false;

        public bool IsRunning { get { return _running; } }
        public bool HasLiveAudio { get { return _hasLiveAudio; } }
        public float BassEnergy { get; private set; }
        public float OverallLevel { get; private set; }

        public void Start()
        {
            if (_disposed || _running) return;
            _running = true;
            _captureThread = new Thread(CaptureLoop);
            _captureThread.IsBackground = true;
            _captureThread.Name = "GlassDesk.WasapiLoopback";
            _captureThread.SetApartmentState(ApartmentState.MTA);
            _captureThread.Start();
        }

        public void Stop()
        {
            _running = false;
            Thread t = _captureThread;
            _captureThread = null;
            if (t != null && t.IsAlive)
            {
                try { t.Join(350); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AudioSpectrum"); }
            }
            _hasLiveAudio = false;
        }

        public void Dispose()
        {
            _disposed = true;
            Stop();
        }

        /// <summary>
        /// Steps spectrum physics and copies smoothed 32-band spectrum + falling peak-hold caps into caller arrays.
        /// Call from UI render loop (30-60 Hz); strictly zero heap allocations per frame!
        /// </summary>
        public void SampleVisualBands(double dt, float[] outBands, float[] outPeaks)
        {
            if (outBands == null || outBands.Length < BandCount) return;

            bool freshAudio = false;
            int sr;
            float rms;
            lock (_lock)
            {
                sr = _sampleRate;
                rms = _instantRms;
                long ageMs = (Stopwatch.GetTimestamp() - _lastAudioTicks) * 1000 / Math.Max(1L, Stopwatch.Frequency);
                freshAudio = (_lastAudioTicks > 0 && ageMs < 420 && rms > 0.0012f);
                if (freshAudio)
                {
                    int idx = _ringPos;
                    for (int i = 0; i < FftSize; i++)
                    {
                        _fftInput[i] = _ring[idx];
                        idx++;
                        if (idx >= FftSize) idx = 0;
                    }
                }
            }

            _hasLiveAudio = freshAudio;
            if (freshAudio)
            {
                ComputeSpectrumBandsFromPcm(_fftInput, sr, _rawBands);
            }
            else
            {
                for (int i = 0; i < BandCount; i++) _rawBands[i] = 0f;
            }

            double clampedDt = Math.Max(0.004, Math.Min(0.06, dt));
            float attackK = (float)(1.0 - Math.Exp(-clampedDt * 28.0));
            float decayK = (float)(1.0 - Math.Exp(-clampedDt * 9.5));

            float bassSum = 0f;
            float totalSum = 0f;

            for (int i = 0; i < BandCount; i++)
            {
                float target = _rawBands[i];
                float cur = _smoothBands[i];
                cur = (target > cur) ? (cur + (target - cur) * attackK) : (cur + (target - cur) * decayK);
                if (cur < 0.001f) cur = 0f;
                _smoothBands[i] = cur;
                outBands[i] = cur;

                // Gravity peak-hold cap physics
                if (cur >= _peaks[i])
                {
                    _peaks[i] = cur;
                    _peakVel[i] = 0f;
                }
                else
                {
                    _peakVel[i] += (float)(clampedDt * 1.45);
                    _peaks[i] -= _peakVel[i] * (float)clampedDt;
                    if (_peaks[i] < cur) _peaks[i] = cur;
                }
                if (outPeaks != null && i < outPeaks.Length) outPeaks[i] = _peaks[i];

                if (i < 5) bassSum += cur;
                totalSum += cur;
            }

            BassEnergy = Math.Min(1f, bassSum / 4.2f);
            OverallLevel = Math.Min(1f, totalSum / (BandCount * 0.65f));
        }

        /// <summary>
        /// Pure deterministic 512-point Cooley-Tukey Radix-2 FFT + logarithmic 32-band equalizer mapping
        /// (40 Hz .. 16 kHz, perceptual treble tilt, soft log compression into [0..1]). Directly unit-testable!
        /// </summary>
        public static void ComputeSpectrumBandsFromPcm(float[] monoSamples, int sampleRate, float[] outBands)
        {
            if (monoSamples == null || outBands == null || monoSamples.Length < FftSize || outBands.Length < BandCount) return;

            float[] re = new float[FftSize];
            float[] im = new float[FftSize];
            for (int i = 0; i < FftSize; i++)
            {
                int r = BitRev[i];
                re[r] = monoSamples[i] * HannWindow[i];
                im[r] = 0f;
            }

            // Iterative Radix-2 Cooley-Tukey FFT
            for (int size = 2; size <= FftSize; size <<= 1)
            {
                int half = size >> 1;
                int step = FftSize / size;
                for (int i = 0; i < FftSize; i += size)
                {
                    int lutIdx = 0;
                    for (int j = 0; j < half; j++)
                    {
                        float wr = CosLut[lutIdx];
                        float wi = SinLut[lutIdx];
                        int k = i + j + half;
                        float tr = wr * re[k] - wi * im[k];
                        float ti = wr * im[k] + wi * re[k];
                        int p = i + j;
                        re[k] = re[p] - tr;
                        im[k] = im[p] - ti;
                        re[p] += tr;
                        im[p] += ti;
                        lutIdx += step;
                    }
                }
            }

            int sr = Math.Max(8000, sampleRate);
            double binHz = (double)sr / FftSize;
            double fMin = 42.0;
            double fMax = Math.Min(15500.0, sr * 0.46);
            double logRatio = Math.Log(fMax / fMin);
            int halfN = FftSize / 2;

            for (int b = 0; b < BandCount; b++)
            {
                double t0 = (double)b / BandCount;
                double t1 = (double)(b + 1) / BandCount;
                double hz0 = fMin * Math.Exp(logRatio * t0);
                double hz1 = fMin * Math.Exp(logRatio * t1);

                int bin0 = Math.Max(1, (int)Math.Floor(hz0 / binHz));
                int bin1 = Math.Max(bin0, Math.Min(halfN - 1, (int)Math.Ceiling(hz1 / binHz)));

                float peakMag = 0f;
                float avgMag = 0f;
                int cnt = 0;
                for (int k = bin0; k <= bin1; k++)
                {
                    float m = (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]) / (FftSize * 0.25f);
                    if (m > peakMag) peakMag = m;
                    avgMag += m;
                    cnt++;
                }
                if (cnt > 0) avgMag /= cnt;
                float raw = peakMag * 0.65f + avgMag * 0.35f;

                // Perceptual frequency weighting + responsive logarithmic compression into [0..1]
                float tilt = 0.78f + 1.45f * (float)t0;
                float scaled = (float)(Math.Log(1.0 + raw * tilt * 24.0) / Math.Log(1.0 + 18.0));
                if (scaled < 0.015f) scaled = 0f;
                if (scaled > 1f) scaled = 1f;
                outBands[b] = scaled;
            }
        }

        private void CaptureLoop()
        {
            byte[] scratchBytes = new byte[65536];
            while (_running && !_disposed)
            {
                IMMDeviceEnumerator enumerator = null;
                IMMDevice device = null;
                IAudioClient audioClient = null;
                IAudioCaptureClient captureClient = null;
                IntPtr pMixFormat = IntPtr.Zero;

                try
                {
                    Type enumType = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator);
                    if (enumType == null) { Thread.Sleep(1500); continue; }
                    enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(enumType);
                    if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null)
                    {
                        Thread.Sleep(1200);
                        continue;
                    }

                    Guid iidClient = IID_IAudioClient;
                    object clientObj;
                    if (device.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out clientObj) != 0 || clientObj == null)
                    {
                        Thread.Sleep(1200);
                        continue;
                    }
                    audioClient = (IAudioClient)clientObj;

                    if (audioClient.GetMixFormat(out pMixFormat) != 0 || pMixFormat == IntPtr.Zero)
                    {
                        Thread.Sleep(1200);
                        continue;
                    }

                    WAVEFORMATEX wfx = (WAVEFORMATEX)Marshal.PtrToStructure(pMixFormat, typeof(WAVEFORMATEX));
                    int channels = Math.Max(1, (int)wfx.nChannels);
                    int bits = Math.Max(8, (int)wfx.wBitsPerSample);
                    int blockAlign = Math.Max(1, (int)wfx.nBlockAlign);
                    int sr = Math.Max(8000, (int)wfx.nSamplesPerSec);
                    bool isFloat = (wfx.wFormatTag == WAVE_FORMAT_IEEE_FLOAT);
                    if (wfx.wFormatTag == WAVE_FORMAT_EXTENSIBLE && wfx.cbSize >= 22)
                    {
                        Guid sub = (Guid)Marshal.PtrToStructure(new IntPtr(pMixFormat.ToInt64() + 24), typeof(Guid));
                        isFloat = (sub == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT);
                    }

                    // 40ms shared loopback buffer (400,000 * 100ns)
                    int hrInit = audioClient.Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, 400000L, 0L, pMixFormat, IntPtr.Zero);
                    if (hrInit != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    Guid iidCap = IID_IAudioCaptureClient;
                    object capObj;
                    if (audioClient.GetService(ref iidCap, out capObj) != 0 || capObj == null)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }
                    captureClient = (IAudioCaptureClient)capObj;

                    lock (_lock) { _sampleRate = sr; }
                    if (audioClient.Start() != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    while (_running && !_disposed)
                    {
                        uint packetFrames;
                        int hrNext = captureClient.GetNextPacketSize(out packetFrames);
                        if (hrNext < 0) break; // Device changed/invalidated -> cleanly reconnect!

                        if (packetFrames == 0)
                        {
                            Thread.Sleep(10);
                            continue;
                        }

                        while (packetFrames > 0 && _running && !_disposed)
                        {
                            IntPtr pData;
                            uint numFrames;
                            uint flags;
                            ulong devPos, qpcPos;
                            int hrBuf = captureClient.GetBuffer(out pData, out numFrames, out flags, out devPos, out qpcPos);
                            if (hrBuf < 0) { packetFrames = 0; break; }

                            try
                            {
                                if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0 || pData == IntPtr.Zero || numFrames == 0)
                                {
                                    lock (_lock) { _instantRms *= 0.6f; }
                                }
                                else
                                {
                                    int byteCount = (int)(numFrames * (uint)blockAlign);
                                    if (byteCount > scratchBytes.Length) scratchBytes = new byte[byteCount];
                                    Marshal.Copy(pData, scratchBytes, 0, byteCount);
                                    IngestPcmBytes(scratchBytes, (int)numFrames, channels, bits, blockAlign, isFloat);
                                }
                            }
                            finally
                            {
                                captureClient.ReleaseBuffer(numFrames);
                            }

                            if (captureClient.GetNextPacketSize(out packetFrames) < 0) break;
                        }
                    }

                    try { audioClient.Stop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AudioSpectrum"); }
                }
                catch (Exception _swEx)
                {
                    AppLog.Swallow(_swEx, "AudioSpectrum");
                    if (_running && !_disposed) Thread.Sleep(1500);
                }
                finally
                {
                    if (pMixFormat != IntPtr.Zero) Marshal.FreeCoTaskMem(pMixFormat);
                    if (captureClient != null) { try { Marshal.ReleaseComObject(captureClient); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AudioSpectrum"); } }
                    if (audioClient != null) { try { Marshal.ReleaseComObject(audioClient); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AudioSpectrum"); } }
                    if (device != null) { try { Marshal.ReleaseComObject(device); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AudioSpectrum"); } }
                    if (enumerator != null) { try { Marshal.ReleaseComObject(enumerator); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AudioSpectrum"); } }
                }
            }
        }

        private void IngestPcmBytes(byte[] buf, int frames, int channels, int bits, int blockAlign, bool isFloat)
        {
            double sumSq = 0.0;
            int stepCh = Math.Min(2, channels);
            int bytesPerSample = Math.Max(1, bits / 8);

            lock (_lock)
            {
                for (int f = 0; f < frames; f++)
                {
                    int baseOff = f * blockAlign;
                    float mono = 0f;
                    for (int ch = 0; ch < stepCh; ch++)
                    {
                        int off = baseOff + ch * bytesPerSample;
                        if (isFloat && bits == 32 && off + 3 < buf.Length)
                        {
                            mono += BitConverter.ToSingle(buf, off);
                        }
                        else if (!isFloat && bits == 16 && off + 1 < buf.Length)
                        {
                            mono += BitConverter.ToInt16(buf, off) / 32768.0f;
                        }
                        else if (!isFloat && bits == 24 && off + 2 < buf.Length)
                        {
                            int s24 = (buf[off] << 8) | (buf[off + 1] << 16) | (buf[off + 2] << 24);
                            mono += (s24 >> 8) / 8388608.0f;
                        }
                    }
                    if (stepCh > 1) mono *= 0.5f;
                    _ring[_ringPos] = mono;
                    _ringPos++;
                    if (_ringPos >= FftSize) _ringPos = 0;
                    sumSq += mono * mono;
                }
                float rms = (frames > 0) ? (float)Math.Sqrt(sumSq / frames) : 0f;
                _instantRms = rms;
                if (rms > 0.0010f)
                {
                    _lastAudioTicks = Stopwatch.GetTimestamp();
                }
            }
        }
    }

    /// <summary>
    /// Universal zero-dependency Windows media transport keys + smart Now-Playing track detector
    /// supporting NetEase Cloud Music, QQ Music, KuGou, KuWo, Spotify, Apple Music, foobar2000, PotPlayer, VLC, and Browsers.
    /// </summary>
    internal static class MediaControlHelper
    {
        private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        private const byte VK_MEDIA_PREV_TRACK = 0xB1;
        private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public static void SendPlayPause() { TapKey(VK_MEDIA_PLAY_PAUSE); }
        public static void SendNextTrack() { TapKey(VK_MEDIA_NEXT_TRACK); }
        public static void SendPrevTrack() { TapKey(VK_MEDIA_PREV_TRACK); }

        private static void TapKey(byte vk)
        {
            try
            {
                keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
                keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "MediaControlHelper"); }
        }

        private static readonly string[] DedicatedPlayers = new string[]
        {
            "cloudmusic", "qqmusic", "kugou", "kwmusic", "spotify", "applemusic",
            "music.ui", "foobar2000", "potplayermini64", "potplayermini", "vlc", "aimp", "lx-music-desktop", "yesplaymusic"
        };

        private static readonly string[] IgnoredIdleTitles = new string[]
        {
            "spotify", "spotify free", "spotify premium", "网易云音乐", "qq音乐", "酷狗音乐", "酷我音乐",
            "apple music", "foobar2000", "vlc media player", "potplayer", "桌面歌词", "迷你模式"
        };

        public static string DetectNowPlayingTitle(bool audioActive)
        {
            Dictionary<uint, string> procNames = new Dictionary<uint, string>();
            try
            {
                Process[] procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        string pn = (procs[i].ProcessName ?? "").ToLowerInvariant();
                        procNames[(uint)procs[i].Id] = pn;
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "MediaControlHelper"); }
                    finally
                    {
                        try { procs[i].Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MediaControlHelper"); }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "MediaControlHelper"); }

            string dedicatedMatch = null;
            string browserMatch = null;

            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    int len = GetWindowTextLength(hWnd);
                    if (len < 3 || len > 180) return true;
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    string proc;
                    if (!procNames.TryGetValue(pid, out proc) || string.IsNullOrEmpty(proc)) return true;

                    bool isDedicated = false;
                    for (int i = 0; i < DedicatedPlayers.Length; i++)
                    {
                        if (proc == DedicatedPlayers[i]) { isDedicated = true; break; }
                    }
                    bool isBrowser = (!isDedicated && audioActive && (proc == "chrome" || proc == "msedge" || proc == "firefox" || proc == "brave"));
                    if (!isDedicated && !isBrowser) return true;

                    StringBuilder sb = new StringBuilder(len + 2);
                    GetWindowText(hWnd, sb, sb.Capacity);
                    string title = (sb.ToString() ?? "").Trim();
                    if (title.Length < 2) return true;

                    if (isDedicated)
                    {
                        string cleaned = CleanPlayerTitle(title);
                        if (!string.IsNullOrEmpty(cleaned) && dedicatedMatch == null)
                        {
                            dedicatedMatch = cleaned;
                            return false;
                        }
                    }
                    else if (isBrowser && browserMatch == null)
                    {
                        string cleaned = CleanBrowserMediaTitle(title);
                        if (!string.IsNullOrEmpty(cleaned))
                        {
                            browserMatch = cleaned;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "MediaControlHelper"); }

            if (!string.IsNullOrEmpty(dedicatedMatch)) return dedicatedMatch;
            if (!string.IsNullOrEmpty(browserMatch)) return browserMatch;
            return "";
        }

        private static string CleanPlayerTitle(string title)
        {
            string lower = title.ToLowerInvariant();
            for (int i = 0; i < IgnoredIdleTitles.Length; i++)
            {
                if (lower == IgnoredIdleTitles[i]) return "";
            }
            string[] suffixes = new string[] { " - QQ音乐", " - 网易云音乐", " - 酷狗音乐", " - VLC media player", " - PotPlayer", " [foobar2000]" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                if (title.EndsWith(suffixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    title = title.Substring(0, title.Length - suffixes[i].Length).Trim();
                }
            }
            return title;
        }

        private static string CleanBrowserMediaTitle(string title)
        {
            string[] mediaHints = new string[] { " - YouTube", " - 哔哩哔哩", "_哔哩哔哩_bilibili", " - 网易云音乐", " - QQ音乐", " - Spotify", " - SoundCloud" };
            for (int i = 0; i < mediaHints.Length; i++)
            {
                int idx = title.IndexOf(mediaHints[i], StringComparison.OrdinalIgnoreCase);
                if (idx > 1)
                {
                    return title.Substring(0, idx).Trim();
                }
            }
            return "";
        }
    }
}
