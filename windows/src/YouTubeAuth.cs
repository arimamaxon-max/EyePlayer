using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FrostEyePlayer
{
    public class YouTubeAuth
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, string> _cookies = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly string _cookiesFilePath;
        private volatile bool _sessionExpired = false;
        private string _authUser = "0";
        private string _delegatedPageId = string.Empty;

        private static readonly HashSet<string> GoogleOnlyCookieNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OTZ", "ACCOUNT_CHOOSER", "LSID", "__Host-1PLSID", "__Host-3PLSID",
            "__Host-GAPSTS", "__Host-GAPS", "NID"
        };

        private static readonly HashSet<string> TrackedSessionCookies = new HashSet<string>(StringComparer.Ordinal)
        {
            "SID", "HSID", "SSID", "APISID", "SAPISID", "LOGIN_INFO", "SIDCC", "PREF", "VISITOR_INFO1_LIVE",
            "__Secure-1PSID", "__Secure-3PSID", "__Secure-1PAPISID", "__Secure-3PAPISID",
            "__Secure-1PSIDCC", "__Secure-3PSIDCC", "__Secure-1PSIDTS", "__Secure-3PSIDTS",
            "__Secure-1PSIDRTS", "__Secure-3PSIDRTS"
        };

        private static bool IsGoogleOnlyCookie(string name)
        {
            return !string.IsNullOrEmpty(name) && GoogleOnlyCookieNames.Contains(name);
        }

        public YouTubeAuth(string baseDir)
        {
            string dataDir = SettingsStore.GetDataDirectory(baseDir);
            _cookiesFilePath = Path.Combine(dataDir, "cookies.txt");
            LoadFromDisk();
        }

        public string CookiesFilePath
        {
            get { return _cookiesFilePath; }
        }

        public bool IsAuthenticated
        {
            get
            {
                lock (_sync)
                {
                    return _cookies.Count > 0 && !string.IsNullOrEmpty(GetSapisidLocked());
                }
            }
        }

        public bool IsSessionExpired
        {
            get { return _sessionExpired; }
        }

        public void MarkSessionExpired(bool expired)
        {
            _sessionExpired = expired;
        }

        public void SetSessionMeta(string authUser, string delegatedPageId)
        {
            lock (_sync)
            {
                _authUser = string.IsNullOrWhiteSpace(authUser) ? "0" : authUser.Trim();
                _delegatedPageId = (delegatedPageId ?? string.Empty).Trim();
                if (_cookies.Count > 0)
                {
                    SaveNetscapeCookiesLocked();
                }
            }
        }

        public bool HasAnyCookies
        {
            get
            {
                lock (_sync)
                {
                    return _cookies.Count > 0;
                }
            }
        }

        public int CookieCount
        {
            get
            {
                lock (_sync)
                {
                    return _cookies.Count;
                }
            }
        }

        public void LoadFromDisk()
        {
            lock (_sync)
            {
                _cookies.Clear();
                _sessionExpired = false;
                _authUser = "0";
                _delegatedPageId = string.Empty;
                try
                {
                    if (File.Exists(_cookiesFilePath))
                    {
                        string content = File.ReadAllText(_cookiesFilePath, Encoding.UTF8);
                        string[] metaLines = content.Replace("\r\n", "\n").Split('\n');
                        for (int i = 0; i < metaLines.Length; i++)
                        {
                            string ml = metaLines[i].Trim();
                            if (ml.StartsWith("# FrostEye-AuthUser:", StringComparison.OrdinalIgnoreCase))
                            {
                                string v = ml.Substring("# FrostEye-AuthUser:".Length).Trim();
                                if (!string.IsNullOrEmpty(v)) _authUser = v;
                            }
                            else if (ml.StartsWith("# FrostEye-PageId:", StringComparison.OrdinalIgnoreCase))
                            {
                                _delegatedPageId = ml.Substring("# FrostEye-PageId:".Length).Trim();
                            }
                        }

                        Dictionary<string, string> parsed = ParseCookies(content);
                        foreach (KeyValuePair<string, string> kv in parsed)
                        {
                            if (!IsGoogleOnlyCookie(kv.Key))
                            {
                                _cookies[kv.Key] = kv.Value;
                            }
                        }
                    }
                }
                catch
                {
                    _cookies.Clear();
                }
            }
        }

        public bool ImportFromText(string rawInput, out string statusMessage)
        {
            statusMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(rawInput))
            {
                statusMessage = "Вставь Cookie, Copy as cURL или выбери файл cookies.txt.";
                return false;
            }

            Dictionary<string, string> parsed = ParseCookies(rawInput);
            if (parsed.Count == 0)
            {
                statusMessage = "Не удалось распознать cookies YouTube. Проверь формат.";
                return false;
            }

            lock (_sync)
            {
                _cookies.Clear();
                _sessionExpired = false;
                foreach (KeyValuePair<string, string> kv in parsed)
                {
                    if (!IsGoogleOnlyCookie(kv.Key))
                    {
                        _cookies[kv.Key] = kv.Value;
                    }
                }
                SaveNetscapeCookiesLocked();
            }

            if (IsAuthenticated)
            {
                statusMessage = string.Format("Подключено ({0} cookies, SAPISID найден).", parsed.Count);
            }
            else
            {
                statusMessage = string.Format("Сохранено {0} cookies, но SAPISID не найден — персональные джемы могут требовать полный Cookie.", parsed.Count);
            }
            return true;
        }

        public bool ImportFromDictionary(Dictionary<string, string> cookies, out string statusMessage)
        {
            statusMessage = string.Empty;
            if (cookies == null || cookies.Count == 0)
            {
                statusMessage = "Не получены cookies YouTube.";
                return false;
            }

            lock (_sync)
            {
                _cookies.Clear();
                _sessionExpired = false;
                foreach (KeyValuePair<string, string> kv in cookies)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && !IsGoogleOnlyCookie(kv.Key))
                    {
                        _cookies[kv.Key] = kv.Value ?? string.Empty;
                    }
                }
                SaveNetscapeCookiesLocked();
            }

            if (IsAuthenticated)
            {
                statusMessage = string.Format("Аккаунт YouTube подключён ({0} cookies).", cookies.Count);
            }
            else
            {
                statusMessage = string.Format("Получено {0} cookies, но авторизация не завершена.", cookies.Count);
            }
            return true;
        }

        public bool ImportFromFile(string filePath, out string statusMessage)
        {
            statusMessage = string.Empty;
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    statusMessage = "Файл cookies.txt не найден.";
                    return false;
                }
                string content = File.ReadAllText(filePath, Encoding.UTF8);
                return ImportFromText(content, out statusMessage);
            }
            catch (Exception ex)
            {
                statusMessage = string.Format("Ошибка чтения файла: {0}", ex.Message);
                return false;
            }
        }

        public void Clear()
        {
            lock (_sync)
            {
                _cookies.Clear();
                _sessionExpired = false;
                _authUser = "0";
                _delegatedPageId = string.Empty;
                try
                {
                    if (File.Exists(_cookiesFilePath))
                    {
                        File.Delete(_cookiesFilePath);
                    }
                }
                catch
                {
                }
            }
        }

        public void ApplyAuthHeaders(HttpRequestMessage req)
        {
            if (req == null) return;

            string cookieHeader;
            string authHeader;
            string authUser;
            string pageId;
            long unixTs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            lock (_sync)
            {
                if (_cookies.Count == 0) return;
                cookieHeader = BuildCookieHeaderLocked();
                authHeader = BuildAuthorizationHeader(_cookies, "https://www.youtube.com", unixTs);
                authUser = string.IsNullOrWhiteSpace(_authUser) ? "0" : _authUser;
                pageId = _delegatedPageId ?? string.Empty;
            }

            if (!string.IsNullOrEmpty(cookieHeader))
            {
                req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
            }
            if (!string.IsNullOrEmpty(authHeader))
            {
                req.Headers.TryAddWithoutValidation("Authorization", authHeader);
                req.Headers.TryAddWithoutValidation("X-Origin", "https://www.youtube.com");
                req.Headers.TryAddWithoutValidation("X-Goog-AuthUser", authUser);
                if (!string.IsNullOrEmpty(pageId))
                {
                    req.Headers.TryAddWithoutValidation("X-Goog-PageId", pageId);
                }
            }
            req.Headers.TryAddWithoutValidation("Origin", "https://www.youtube.com");
            req.Headers.TryAddWithoutValidation("Referer", "https://www.youtube.com/");
        }

        public static string BuildAuthorizationHeader(Dictionary<string, string> cookies, string origin, long unixTs)
        {
            if (cookies == null || cookies.Count == 0) return string.Empty;
            List<string> parts = new List<string>();
            string val;
            if (cookies.TryGetValue("SAPISID", out val) && !string.IsNullOrEmpty(val))
            {
                parts.Add(ComputeTaggedSapisidHashAt("SAPISIDHASH", val, origin, unixTs));
            }
            if (cookies.TryGetValue("__Secure-1PAPISID", out val) && !string.IsNullOrEmpty(val))
            {
                parts.Add(ComputeTaggedSapisidHashAt("SAPISID1PHASH", val, origin, unixTs));
            }
            if (cookies.TryGetValue("__Secure-3PAPISID", out val) && !string.IsNullOrEmpty(val))
            {
                parts.Add(ComputeTaggedSapisidHashAt("SAPISID3PHASH", val, origin, unixTs));
            }
            return parts.Count > 0 ? string.Join(" ", parts.ToArray()) : string.Empty;
        }

        public void UpdateCookiesFromResponse(HttpResponseMessage resp)
        {
            if (resp == null || resp.Headers == null) return;
            IEnumerable<string> setCookies;
            if (!resp.Headers.TryGetValues("Set-Cookie", out setCookies) || setCookies == null) return;

            bool changed = false;
            lock (_sync)
            {
                foreach (string rawHeader in setCookies)
                {
                    if (string.IsNullOrWhiteSpace(rawHeader)) continue;
                    int semi = rawHeader.IndexOf(';');
                    string nv = semi >= 0 ? rawHeader.Substring(0, semi).Trim() : rawHeader.Trim();
                    int eq = nv.IndexOf('=');
                    if (eq <= 0) continue;

                    string name = nv.Substring(0, eq).Trim();
                    string value = nv.Substring(eq + 1).Trim();
                    if (string.IsNullOrEmpty(name) || IsGoogleOnlyCookie(name)) continue;
                    if (string.IsNullOrEmpty(value) || string.Equals(value, "EXPIRED", StringComparison.OrdinalIgnoreCase)) continue;

                    if (_cookies.ContainsKey(name) || TrackedSessionCookies.Contains(name))
                    {
                        string prev;
                        if (!_cookies.TryGetValue(name, out prev) || !string.Equals(prev, value, StringComparison.Ordinal))
                        {
                            _cookies[name] = value;
                            changed = true;
                        }
                    }
                }

                if (changed)
                {
                    SaveNetscapeCookiesLocked();
                }
            }
        }

        public static string ComputeSapisidHash(string sapisid, string origin)
        {
            long unixTs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            return ComputeSapisidHashAt(sapisid, origin, unixTs);
        }

        public static string ComputeSapisidHashAt(string sapisid, string origin, long unixTs)
        {
            return ComputeTaggedSapisidHashAt("SAPISIDHASH", sapisid, origin, unixTs);
        }

        private static string ComputeTaggedSapisidHashAt(string tag, string sapisid, string origin, long unixTs)
        {
            string payload = string.Format("{0} {1} {2}", unixTs, sapisid, origin);
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(payload);
                byte[] hash = sha1.ComputeHash(bytes);
                StringBuilder hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    hex.Append(hash[i].ToString("x2"));
                }
                return string.Format("{0} {1}_{2}", tag, unixTs, hex.ToString());
            }
        }

        public static Dictionary<string, string> ParseCookies(string input)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(input)) return result;

            string normalized = input.Replace("\r\n", "\n").Replace("\r", "\n").Trim();

            // 1. Check Netscape cookies.txt lines (tab-separated)
            string[] lines = normalized.Split('\n');
            int netscapeCount = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase))
                {
                    line = line.Substring("#HttpOnly_".Length);
                }
                else if (line.StartsWith("#"))
                {
                    continue;
                }

                string[] parts = line.Split('\t');
                if (parts.Length >= 7)
                {
                    string domain = parts[0].Trim().ToLowerInvariant();
                    if (domain.Contains("youtube.com") || domain.Contains("google.com") || domain.Contains("youtu.be"))
                    {
                        string name = parts[5].Trim();
                        string value = parts[6].Trim();
                        if (!string.IsNullOrEmpty(name))
                        {
                            result[name] = value;
                            netscapeCount++;
                        }
                    }
                }
            }
            if (netscapeCount > 0)
            {
                return result;
            }

            // 2. Clean cmd / bash line continuations from Copy as cURL
            string cleaned = normalized
                .Replace("^\n", " ")
                .Replace("\\\n", " ")
                .Replace("^\"", "\"")
                .Replace("^'", "'")
                .Replace("^%", "%")
                .Replace("^&", "&")
                .Replace("^^", "^");

            // 3. Look for cURL -b / --cookie or -H "cookie: ..." or fetch "cookie": "..."
            string cookieString = ExtractCookiePayload(cleaned);
            if (string.IsNullOrWhiteSpace(cookieString))
            {
                cookieString = cleaned;
            }

            // Strip surrounding quotes if any
            cookieString = cookieString.Trim();
            if ((cookieString.StartsWith("\"") && cookieString.EndsWith("\"")) ||
                (cookieString.StartsWith("'") && cookieString.EndsWith("'")))
            {
                if (cookieString.Length >= 2)
                {
                    cookieString = cookieString.Substring(1, cookieString.Length - 2);
                }
            }

            string[] pairs = cookieString.Split(';');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i].Trim();
                if (pair.Length == 0) continue;
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;

                string name = pair.Substring(0, eq).Trim();
                string value = pair.Substring(eq + 1).Trim();

                // Ignore common HTTP header prefixes if raw header leaked into first token
                if (name.IndexOf(':') >= 0)
                {
                    int colon = name.LastIndexOf(':');
                    name = name.Substring(colon + 1).Trim();
                }

                if (IsValidCookieName(name))
                {
                    result[name] = value;
                }
            }

            return result;
        }

        private static string ExtractCookiePayload(string text)
        {
            // Match -H 'cookie: ...' or -H "cookie: ..."
            Match m1 = Regex.Match(text, @"-H\s+(['""])cookie\s*:\s*([\s\S]*?)\1", RegexOptions.IgnoreCase);
            if (m1.Success && m1.Groups.Count >= 3)
            {
                return m1.Groups[2].Value;
            }

            // Match -b '...' or --cookie '...'
            Match m2 = Regex.Match(text, @"(?:-b|--cookie)\s+(['""])([\s\S]*?)\1", RegexOptions.IgnoreCase);
            if (m2.Success && m2.Groups.Count >= 3)
            {
                return m2.Groups[2].Value;
            }

            // Match JSON-style "cookie": "..." from Copy as fetch
            Match m3 = Regex.Match(text, @"['""]cookie['""]\s*:\s*(['""])([\s\S]*?)\1", RegexOptions.IgnoreCase);
            if (m3.Success && m3.Groups.Count >= 3)
            {
                return m3.Groups[2].Value;
            }

            // Match raw header line Cookie: ...
            Match m4 = Regex.Match(text, @"(?:^|\n)\s*cookie\s*:\s*([^\n]+)", RegexOptions.IgnoreCase);
            if (m4.Success && m4.Groups.Count >= 2)
            {
                return m4.Groups[1].Value;
            }

            return string.Empty;
        }

        private static bool IsValidCookieName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.Contains(" ") || name.Contains("\t") || name.Contains("\n")) return false;
            return true;
        }

        private string GetSapisidLocked()
        {
            string val;
            if (_cookies.TryGetValue("SAPISID", out val) && !string.IsNullOrEmpty(val)) return val;
            if (_cookies.TryGetValue("__Secure-3PAPISID", out val) && !string.IsNullOrEmpty(val)) return val;
            if (_cookies.TryGetValue("__Secure-1PAPISID", out val) && !string.IsNullOrEmpty(val)) return val;
            return string.Empty;
        }

        private string BuildCookieHeaderLocked()
        {
            StringBuilder sb = new StringBuilder();
            bool first = true;
            foreach (KeyValuePair<string, string> kv in _cookies)
            {
                if (IsGoogleOnlyCookie(kv.Key)) continue;
                if (!first) sb.Append("; ");
                sb.Append(kv.Key);
                sb.Append('=');
                sb.Append(kv.Value);
                first = false;
            }
            return sb.ToString();
        }

        private void SaveNetscapeCookiesLocked()
        {
            try
            {
                string dir = Path.GetDirectoryName(_cookiesFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# Netscape HTTP Cookie File");
                sb.AppendLine("# FrostEyePlayer YouTube Cookies");
                sb.AppendLine("# FrostEye-AuthUser: " + (string.IsNullOrWhiteSpace(_authUser) ? "0" : _authUser));
                if (!string.IsNullOrEmpty(_delegatedPageId))
                {
                    sb.AppendLine("# FrostEye-PageId: " + _delegatedPageId);
                }
                foreach (KeyValuePair<string, string> kv in _cookies)
                {
                    sb.Append(".youtube.com\tTRUE\t/\tTRUE\t2147483647\t");
                    sb.Append(kv.Key);
                    sb.Append('\t');
                    sb.AppendLine(kv.Value);
                }
                File.WriteAllText(_cookiesFilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }
}
