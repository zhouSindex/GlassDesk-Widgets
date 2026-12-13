using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace GlassDesk
{
    public sealed partial class AiQuotaMonitorService
    {
        private static string EscapeJsonString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "");
        }

        // ==================== STRICT ISOLATED LOCAL CREDENTIAL READERS ====================

        private static string GetHomeDir()
        {
            try { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? ""; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); return ""; }
        }

        private static bool TryHttpJson(string method, string url, string bearerToken, string accountId, string anthropicBeta, out string responseText)
        {
            return TryHttpJson(method, url, bearerToken, accountId, anthropicBeta, "{}", out responseText);
        }

        private static bool TryHttpJson(string method, string url, string bearerToken, string accountId, string anthropicBeta, string jsonBody, out string responseText)
        {
            responseText = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.Timeout = 6500;
                req.ReadWriteTimeout = 6500;
                req.UserAgent = "GlassDesk/" + AppInfo.Version;
                req.Accept = "application/json";
                if (!string.IsNullOrEmpty(bearerToken)) req.Headers["Authorization"] = "Bearer " + bearerToken;
                if (!string.IsNullOrEmpty(accountId)) req.Headers["ChatGPT-Account-Id"] = accountId;
                if (!string.IsNullOrEmpty(anthropicBeta)) req.Headers["anthropic-beta"] = anthropicBeta;
                if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    byte[] payload = Encoding.UTF8.GetBytes(string.IsNullOrEmpty(jsonBody) ? "{}" : jsonBody);
                    req.ContentType = "application/json";
                    req.ContentLength = payload.Length;
                    using (Stream rs = req.GetRequestStream()) rs.Write(payload, 0, payload.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    responseText = sr.ReadToEnd();
                    return !string.IsNullOrEmpty(responseText);
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "AiQuotaMonitorService");
                return false;
            }
        }

        private static List<string> SafeEnumFiles(string dir, string pattern, int maxDepth)
        {
            List<string> results = new List<string>();
            SafeEnumFilesRec(dir, pattern, maxDepth, results);
            return results;
        }

        private static void SafeEnumFilesRec(string dir, string pattern, int depthLeft, List<string> results)
        {
            if (results.Count > 400) return;
            try
            {
                string[] files = Directory.GetFiles(dir, pattern);
                for (int i = 0; i < files.Length && results.Count <= 400; i++) results.Add(files[i]);
                if (depthLeft > 0)
                {
                    string[] subs = Directory.GetDirectories(dir);
                    Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
                    Array.Reverse(subs);
                    for (int i = 0; i < subs.Length && results.Count <= 400; i++)
                    {
                        SafeEnumFilesRec(subs[i], pattern, depthLeft - 1, results);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AiQuotaMonitorService"); }
        }

        private static string ReadFileTailUtf8(string path, int maxBytes)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                long len = fs.Length;
                long start = Math.Max(0, len - maxBytes);
                fs.Seek(start, SeekOrigin.Begin);
                int toRead = (int)(len - start);
                byte[] buf = new byte[toRead];
                int got = fs.Read(buf, 0, toRead);
                return Encoding.UTF8.GetString(buf, 0, got);
            }
        }
    }
}
