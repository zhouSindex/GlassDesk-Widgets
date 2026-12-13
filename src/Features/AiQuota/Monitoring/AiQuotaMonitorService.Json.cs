using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            return d[key] as string;
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double fallback)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            object v = d[key];
            if (v is double) return (double)v;
            if (v is long) return (double)(long)v;
            if (v is int) return (double)(int)v;
            double parsed;
            if (v is string && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
            return fallback;
        }

        internal static class MiniJson
        {
            public static object Parse(string json)
            {
                if (string.IsNullOrWhiteSpace(json)) return null;
                int idx = 0;
                try
                {
                    object val = ParseValue(json, ref idx, 0);
                    SkipWs(json, ref idx);
                    return idx == json.Length ? val : null;
                }
                catch (FormatException) { return null; }
            }

            private static void SkipWs(string s, ref int i)
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
            }

            private static object ParseValue(string s, ref int i, int depth)
            {
                SkipWs(s, ref i);
                if (depth > 96 || i >= s.Length) throw new FormatException();
                char c = s[i];
                if (c == '{') return ParseObject(s, ref i, depth + 1);
                if (c == '[') return ParseArray(s, ref i, depth + 1);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't' && i + 3 < s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
                if (c == 'f' && i + 4 < s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
                if (c == 'n' && i + 3 < s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i, int depth)
            {
                Dictionary<string, object> obj = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                i++;
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return obj; }
                while (i < s.Length)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != '"') break;
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != ':') break;
                    i++;
                    object val = ParseValue(s, ref i, depth + 1);
                    obj[key] = val;
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return obj; }
                    break;
                }
                throw new FormatException();
            }

            private static List<object> ParseArray(string s, ref int i, int depth)
            {
                List<object> list = new List<object>();
                i++;
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return list; }
                while (i < s.Length)
                {
                    list.Add(ParseValue(s, ref i, depth + 1));
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return list; }
                    break;
                }
                throw new FormatException();
            }

            private static string ParseString(string s, ref int i)
            {
                StringBuilder sb = new StringBuilder();
                i++;
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        if (esc == '"' || esc == '\\' || esc == '/') sb.Append(esc);
                        else if (esc == 'b') sb.Append('\b');
                        else if (esc == 'f') sb.Append('\f');
                        else if (esc == 'n') sb.Append('\n');
                        else if (esc == 'r') sb.Append('\r');
                        else if (esc == 't') sb.Append('\t');
                        else if (esc == 'u' && i + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            i += 4;
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            private static object ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && ((s[i] >= '0' && s[i] <= '9') || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
                string token = s.Substring(start, i - start);
                double d;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                throw new FormatException();
            }
        }
    }
}
