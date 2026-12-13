using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace GlassDesk
{
    public static class AppLog
    {
        private static readonly object LogLock = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private const long MaxLogFileBytes = 2L * 1024L * 1024L;

        public static string LogsDir
        {
            get
            {
                string dir = Path.Combine(AppDataStore.DataDir, "logs");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }

        public static string RedactUserPath(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(prof) && text.IndexOf(prof, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    text = Regex.Replace(text, Regex.Escape(prof), "%USERPROFILE%", RegexOptions.IgnoreCase);
                }
            }
            catch { }
            return text;
        }

        public static void Info(string area, string message)
        {
            Write("INFO", area, message, null);
        }

        public static void Warn(string area, string message, Exception ex)
        {
            Write("WARN", area, message, ex);
        }

        public static void Error(string area, string message, Exception ex)
        {
            Write("ERROR", area, message, ex);
        }

        private static readonly Dictionary<string, long> _swallowThrottleTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        // Category A cosmetic/audio non-fatal exception logger (rate-limited per area so hot paths never thrash disk!)
        public static void Swallow(Exception ex, string area)
        {
            if (ex == null) return;
            string key = area ?? "Swallow";
            long now = DateTime.UtcNow.Ticks;
            lock (LogLock)
            {
                long prev;
                if (_swallowThrottleTicks.TryGetValue(key, out prev) && (now - prev) < TimeSpan.TicksPerSecond * 3)
                {
                    return;
                }
                _swallowThrottleTicks[key] = now;
            }
            Write("DEBUG", key, "Non-fatal exception handled", ex);
        }

        private static void Write(string level, string area, string message, Exception ex)
        {
            try
            {
                string line = string.Format(
                    "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] [{2}] {3}{4}",
                    DateTime.Now,
                    level,
                    area ?? "App",
                    RedactUserPath(message ?? ""),
                    ex != null ? (" | " + ex.GetType().Name + ": " + RedactUserPath(ex.Message)) : "");
                lock (LogLock)
                {
                    string file = Path.Combine(LogsDir, "glassdesk-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                    if (File.Exists(file))
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(file);
                            if (fi.Length > MaxLogFileBytes)
                            {
                                string old = file + ".old";
                                if (File.Exists(old)) File.Delete(old);
                                File.Move(file, old);
                            }
                        }
                        catch { }
                    }
                    File.AppendAllText(file, line + Environment.NewLine, Utf8NoBom);
                }
            }
            catch { }
        }
    }
}
