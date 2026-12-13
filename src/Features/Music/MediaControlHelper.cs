using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace GlassDesk
{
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
                    if (!procNames.TryGetValue(pid, out proc))
                    {
                        proc = AppWindowTracker.NameForTitledWindow(pid).ToLowerInvariant();
                        procNames[pid] = proc;
                    }
                    if (string.IsNullOrEmpty(proc)) return true;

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
