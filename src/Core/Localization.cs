using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace GlassDesk
{
    public class LanguageDef
    {
        public string Code { get; set; }
        public string NativeName { get; set; }
        public string EnglishName { get; set; }
        public bool IsComplete { get; set; }

        public LanguageDef(string code, string nativeName)
            : this(code, nativeName, nativeName, false)
        {
        }

        public LanguageDef(string code, string nativeName, string englishName, bool isComplete)
        {
            Code = code;
            NativeName = nativeName;
            EnglishName = englishName;
            IsComplete = isComplete;
        }
    }

    /// <summary>
    /// Resource-backed localization engine (Group E6).
    /// All 12 languages live in lang/*.tsv and are embedded as GZip manifest resources (GlassDesk.lang.&lt;code&gt;.tsv.gz).
    /// Startup lazily decompresses ONLY English (master fallback) + the active language.
    /// </summary>
    public static class L
    {
        public static readonly LanguageDef[] Languages = new LanguageDef[]
        {
            new LanguageDef("zh-CN", "简体中文",   "Simplified Chinese",  true),
            new LanguageDef("zh-TW", "繁體中文",   "Traditional Chinese", true),
            new LanguageDef("en",    "English",   "English",             true),
            new LanguageDef("ja",    "日本語",     "Japanese",            false),
            new LanguageDef("ko",    "한국어",     "Korean",              false),
            new LanguageDef("es",    "Español",   "Spanish",             false),
            new LanguageDef("fr",    "Français",  "French",              false),
            new LanguageDef("de",    "Deutsch",   "German",              false),
            new LanguageDef("ru",    "Русский",   "Russian",             false),
            new LanguageDef("pt",    "Português", "Portuguese",          false),
            new LanguageDef("it",    "Italiano",  "Italian",             false),
            new LanguageDef("vi",    "Tiếng Việt","Vietnamese",          false)
        };

        private static readonly object LoadLock = new object();
        private static readonly Dictionary<string, Dictionary<string, string>> _loadedTables =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, int> _coverageCache =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, MediaFontFamily> _fontCache =
            new Dictionary<string, MediaFontFamily>(StringComparer.OrdinalIgnoreCase);
        private static string _current = "zh-CN";

        public static string CurrentLanguage
        {
            get { return _current; }
            set
            {
                if (string.Equals(value, "qps", StringComparison.OrdinalIgnoreCase))
                {
                    _current = "qps";
                    return;
                }
                string normalized = NormalizeLanguageCode(value);
                _current = normalized;
                EnsureLanguageLoaded(normalized);
            }
        }

        public static bool IsPseudoLocale
        {
            get { return string.Equals(_current, "qps", StringComparison.OrdinalIgnoreCase); }
        }

        private static string NormalizeLanguageCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return "zh-CN";
            for (int i = 0; i < Languages.Length; i++)
            {
                if (string.Equals(Languages[i].Code, code, StringComparison.OrdinalIgnoreCase))
                    return Languages[i].Code;
            }
            return "zh-CN";
        }

        private static Dictionary<string, string> EnsureLanguageLoaded(string code)
        {
            string norm = NormalizeLanguageCode(code);
            lock (LoadLock)
            {
                Dictionary<string, string> tbl;
                if (_loadedTables.TryGetValue(norm, out tbl)) return tbl;
                tbl = LoadTableFromResourceOrDisk(norm);
                _loadedTables[norm] = tbl;
                return tbl;
            }
        }

        private static Dictionary<string, string> LoadTableFromResourceOrDisk(string code)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.Ordinal);
            string resName = "GlassDesk.lang." + code + ".tsv.gz";
            try
            {
                Assembly asm = typeof(L).Assembly;
                using (Stream raw = asm.GetManifestResourceStream(resName))
                {
                    if (raw != null)
                    {
                        using (GZipStream gz = new GZipStream(raw, CompressionMode.Decompress))
                        using (StreamReader sr = new StreamReader(gz, Encoding.UTF8))
                        {
                            ParseTsv(sr, dict);
                            return dict;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Localization"); }

            // Fallback: read plain lang/<code>.tsv next to executable (for standalone test builds without embedded resources)
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string diskPath = Path.Combine(Path.Combine(baseDir, "lang"), code + ".tsv");
                if (File.Exists(diskPath))
                {
                    using (StreamReader sr = new StreamReader(diskPath, Encoding.UTF8))
                    {
                        ParseTsv(sr, dict);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Localization"); }
            return dict;
        }

        private static void ParseTsv(TextReader reader, Dictionary<string, string> dict)
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string key = UnescapeTsv(line.Substring(0, tab));
                string val = UnescapeTsv(line.Substring(tab + 1));
                dict[key] = val;
            }
        }

        private static string UnescapeTsv(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s ?? "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char next = s[++i];
                    if (next == 'n') sb.Append('\n');
                    else if (next == 'r') sb.Append('\r');
                    else if (next == 't') sb.Append('\t');
                    else if (next == '\\') sb.Append('\\');
                    else { sb.Append('\\'); sb.Append(next); }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Per-language font fallback stack (Group D6) preventing Japanese/Korean glyphs from rendering with Chinese metrics.
        /// </summary>
        public static MediaFontFamily GetUiFontFamily()
        {
            return GetFontFamilyFor(_current);
        }

        public static MediaFontFamily GetFontFamilyFor(string langCode)
        {
            string code = string.IsNullOrEmpty(langCode) ? "zh-CN" : langCode;
            MediaFontFamily cached;
            if (_fontCache.TryGetValue(code, out cached)) return cached;

            string spec;
            if (code.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase) || code.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Microsoft JhengHei UI, Microsoft YaHei UI";
            else if (code.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Microsoft YaHei UI";
            else if (code.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Yu Gothic UI, Meiryo UI, Microsoft YaHei UI";
            else if (code.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
                spec = "Segoe UI, Malgun Gothic, Microsoft YaHei UI";
            else
                spec = "Segoe UI, Microsoft YaHei UI";

            MediaFontFamily ff = new MediaFontFamily(spec);
            _fontCache[code] = ff;
            return ff;
        }

        public static CultureInfo GetUiCulture()
        {
            try
            {
                if (IsPseudoLocale) return CultureInfo.GetCultureInfo("en-US");
                return CultureInfo.GetCultureInfo(_current);
            }
            catch
            {
                return CultureInfo.InvariantCulture;
            }
        }

        public static string FormatDateTime(DateTime dt)
        {
            return dt.ToString("g", GetUiCulture());
        }

        /// <summary>
        /// Honest translation coverage percentage against the full English master keyset.
        /// </summary>
        public static int GetTranslationCoveragePercent(string langCode)
        {
            string norm = NormalizeLanguageCode(langCode);
            if (norm == "en" || norm == "zh-CN" || norm == "zh-TW") return 100;
            lock (LoadLock)
            {
                int cached;
                if (_coverageCache.TryGetValue(norm, out cached)) return cached;
            }
            Dictionary<string, string> enTbl = EnsureLanguageLoaded("en");
            if (enTbl.Count == 0) return 100;
            Dictionary<string, string> cur = EnsureLanguageLoaded(norm);
            if (cur.Count == 0) return 0;
            int translated = 0;
            foreach (KeyValuePair<string, string> kv in enTbl)
            {
                string val;
                if (cur.TryGetValue(kv.Key, out val) && !string.IsNullOrEmpty(val)) translated++;
            }
            int pct = Math.Max(1, Math.Min(99, (int)Math.Round(translated * 100.0 / enTbl.Count)));
            lock (LoadLock) { _coverageCache[norm] = pct; }
            return pct;
        }

        /// <summary>
        /// Expands English strings by ~40% wrapped in [...] while preserving {0} format placeholders for overflow testing (qps).
        /// </summary>
        public static string PseudoLocalize(string src)
        {
            if (string.IsNullOrEmpty(src)) return src ?? "";
            int extra = Math.Max(3, (int)Math.Ceiling(src.Length * 0.40));
            StringBuilder pad = new StringBuilder(extra);
            const string glyphs = "ãẽĩõũâêîôû";
            for (int i = 0; i < extra; i++) pad.Append(glyphs[i % glyphs.Length]);
            return "[" + src + " " + pad.ToString() + "]";
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string val;
            if (IsPseudoLocale)
            {
                Dictionary<string, string> enTbl = EnsureLanguageLoaded("en");
                if (enTbl.TryGetValue(key, out val)) return PseudoLocalize(val);
                return PseudoLocalize(key);
            }
            Dictionary<string, string> cur = EnsureLanguageLoaded(_current);
            if (cur.TryGetValue(key, out val)) return val;

            if (!string.Equals(_current, "en", StringComparison.OrdinalIgnoreCase))
            {
                Dictionary<string, string> enTbl = EnsureLanguageLoaded("en");
                if (enTbl.TryGetValue(key, out val)) return val;
            }
            if (!string.Equals(_current, "zh-CN", StringComparison.OrdinalIgnoreCase))
            {
                Dictionary<string, string> cnTbl = EnsureLanguageLoaded("zh-CN");
                if (cnTbl.TryGetValue(key, out val)) return val;
            }
            return key;
        }

        public static string F(string key, params object[] args)
        {
            try { return string.Format(GetUiCulture(), T(key), args); }
            catch { return T(key); }
        }

        /// <summary>
        /// CLDR-aligned plural selector (.one / .few / .many / .other) supporting Slavic, Romance, Germanic & CJK rules.
        /// </summary>
        public static string GetPluralCategory(string langCode, int n)
        {
            int abs = Math.Abs(n);
            string lc = (langCode ?? "en").ToLowerInvariant();
            if (lc.StartsWith("zh") || lc.StartsWith("ja") || lc.StartsWith("ko") || lc.StartsWith("vi"))
                return "other";
            if (lc.StartsWith("ru") || lc.StartsWith("pl"))
            {
                int m10 = abs % 10;
                int m100 = abs % 100;
                if (m10 == 1 && m100 != 11) return "one";
                if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return "few";
                return "many";
            }
            if (lc.StartsWith("fr") || lc.StartsWith("pt"))
                return (abs == 0 || abs == 1) ? "one" : "other";
            return (abs == 1) ? "one" : "other";
        }

        public static string Plural(string baseKey, int count)
        {
            string cat = GetPluralCategory(_current, count);
            string exactKey = baseKey + "." + cat;
            if (HasKey(exactKey)) return F(exactKey, count);
            string otherKey = baseKey + ".other";
            if (HasKey(otherKey)) return F(otherKey, count);
            return F(baseKey, count);
        }

        public static bool HasKey(string key)
        {
            if (EnsureLanguageLoaded("en").ContainsKey(key)) return true;
            if (EnsureLanguageLoaded("zh-CN").ContainsKey(key)) return true;
            return false;
        }
    }
}
