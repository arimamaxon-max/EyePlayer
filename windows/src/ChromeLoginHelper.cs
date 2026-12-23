using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FrostEyePlayer
{
    public class ChromeLoginResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }

    public static class ChromeLoginHelper
    {
        private class CapturedYouTubeSession
        {
            public Dictionary<string, string> Cookies = new Dictionary<string, string>(StringComparer.Ordinal);
            public string AuthUser = "0";
            public string PageId = string.Empty;
        }

        private static readonly object _procLock = new object();
        private static readonly SemaphoreSlim _silentRefreshLock = new SemaphoreSlim(1, 1);
        private static DateTime _lastSilentAttemptUtc = DateTime.MinValue;
        private static Process _activeLoginProc;
        private static int _activeSilentPort;
        private static Process _activeSilentProc;

        public static bool HasSavedLoginProfile(string baseDir)
        {
            try
            {
                string dataDir = SettingsStore.GetDataDirectory(baseDir);
                string profileDir = Path.Combine(dataDir, "yt_login_profile");
                string cookiesNet = Path.Combine(profileDir, @"Default\Network\Cookies");
                if (File.Exists(cookiesNet) && new FileInfo(cookiesNet).Length > 0) return true;
                string cookiesOld = Path.Combine(profileDir, @"Default\Cookies");
                if (File.Exists(cookiesOld) && new FileInfo(cookiesOld).Length > 0) return true;
            }
            catch { }
            return false;
        }

        private static void CleanupStaleFreshProfiles(string dataDir)
        {
            try
            {
                if (string.IsNullOrEmpty(dataDir) || !Directory.Exists(dataDir)) return;
                string[] dirs = Directory.GetDirectories(dataDir, "yt_login_profile_fresh_*");
                for (int i = 0; i < dirs.Length; i++)
                {
                    try { Directory.Delete(dirs[i], true); } catch { }
                }
            }
            catch { }
        }

        private static void RemoveStaleProfileLocks(string profileDir)
        {
            try
            {
                if (string.IsNullOrEmpty(profileDir) || !Directory.Exists(profileDir)) return;
                string[] names = new string[] { "SingletonLock", "SingletonCookie", "SingletonSocket", "lockfile" };
                for (int i = 0; i < names.Length; i++)
                {
                    string p = Path.Combine(profileDir, names[i]);
                    if (File.Exists(p))
                    {
                        try { File.Delete(p); } catch { }
                    }
                }
            }
            catch { }
        }

        public static string FindBrowserExecutable()
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            string[] candidates = new string[]
            {
                Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(localApp, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (!string.IsNullOrEmpty(candidates[i]) && File.Exists(candidates[i]))
                {
                    return candidates[i];
                }
            }
            return string.Empty;
        }

        private static int GetFreeTcpPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            try
            {
                listener.Start();
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        private static Process StartLoginBrowser(string browserPath, string loginUrl, int port, string profileDir, bool headless)
        {
            if (!Directory.Exists(profileDir))
            {
                Directory.CreateDirectory(profileDir);
            }

            string args = headless
                ? string.Format(
                    "--headless=new --disable-gpu --disable-background-mode --remote-debugging-port={0} --remote-allow-origins=* --user-data-dir=\"{1}\" --no-first-run --no-default-browser-check \"{2}\"",
                    port, profileDir, loginUrl)
                : string.Format(
                    "--app=\"{0}\" --new-window --window-size=520,740 --disable-background-mode --remote-debugging-port={1} --remote-allow-origins=* --user-data-dir=\"{2}\" --no-first-run --no-default-browser-check",
                    loginUrl, port, profileDir);

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = browserPath;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            if (headless)
            {
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
            }

            Process proc = Process.Start(psi);
            if (!headless)
            {
                lock (_procLock)
                {
                    _activeLoginProc = proc;
                }
            }
            return proc;
        }

        private static bool IsYouTubePageUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            return url.StartsWith("https://www.youtube.com", StringComparison.OrdinalIgnoreCase) ||
                   url.StartsWith("https://m.youtube.com", StringComparison.OrdinalIgnoreCase) ||
                   url.StartsWith("https://music.youtube.com", StringComparison.OrdinalIgnoreCase);
        }

        public static async Task<bool> TrySilentRefreshAsync(string baseDir, YouTubeAuth auth, CancellationToken ct)
        {
            if (auth == null || !HasSavedLoginProfile(baseDir)) return false;
            string browserPath = FindBrowserExecutable();
            if (string.IsNullOrEmpty(browserPath)) return false;

            if ((DateTime.UtcNow - _lastSilentAttemptUtc).TotalSeconds < 45 && !auth.IsSessionExpired && auth.IsAuthenticated)
            {
                return true;
            }

            await _silentRefreshLock.WaitAsync(ct).ConfigureAwait(false);
            Process proc = null;
            try
            {
                if ((DateTime.UtcNow - _lastSilentAttemptUtc).TotalSeconds < 45)
                {
                    return auth.IsAuthenticated && !auth.IsSessionExpired;
                }
                _lastSilentAttemptUtc = DateTime.UtcNow;

                lock (_procLock)
                {
                    if (_activeLoginProc != null)
                    {
                        try
                        {
                            if (!_activeLoginProc.HasExited) return false;
                        }
                        catch { }
                    }
                }

                string dataDir = SettingsStore.GetDataDirectory(baseDir);
                CleanupStaleFreshProfiles(dataDir);
                string profileDir = Path.Combine(dataDir, "yt_login_profile");
                KillProfileBrowsers(profileDir, _activeSilentPort);
                RemoveStaleProfileLocks(profileDir);

                int port = GetFreeTcpPort();
                proc = StartLoginBrowser(browserPath, "https://www.youtube.com/", port, profileDir, true);
                lock (_procLock)
                {
                    _activeSilentPort = port;
                    _activeSilentProc = proc;
                }

                using (HttpClient http = new HttpClient())
                {
                    http.Timeout = TimeSpan.FromSeconds(3);
                    JavaScriptSerializer serializer = SettingsStore.CreateSerializer();

                    DateTime deadline = DateTime.UtcNow.AddSeconds(14);
                    while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
                    {
                        await Task.Delay(600, ct).ConfigureAwait(false);

                        List<string> ytWsUrls = new List<string>();
                        try
                        {
                            string targetsJson = await http.GetStringAsync(string.Format("http://127.0.0.1:{0}/json", port)).ConfigureAwait(false);
                            IList targets = serializer.DeserializeObject(targetsJson) as IList;
                            if (targets != null)
                            {
                                for (int i = 0; i < targets.Count; i++)
                                {
                                    Dictionary<string, object> t = targets[i] as Dictionary<string, object>;
                                    if (t == null) continue;
                                    string type = t.ContainsKey("type") ? Convert.ToString(t["type"]) : string.Empty;
                                    string url = t.ContainsKey("url") ? Convert.ToString(t["url"]) : string.Empty;
                                    string ws = t.ContainsKey("webSocketDebuggerUrl") ? Convert.ToString(t["webSocketDebuggerUrl"]) : string.Empty;
                                    if (type == "page" && !string.IsNullOrEmpty(ws) && IsYouTubePageUrl(url))
                                    {
                                        ytWsUrls.Add(ws);
                                    }
                                }
                            }
                        }
                        catch
                        {
                            if (proc == null || proc.HasExited) return false;
                            continue;
                        }

                        for (int u = 0; u < ytWsUrls.Count; u++)
                        {
                            CapturedYouTubeSession captured = null;
                            try
                            {
                                captured = await TryCaptureYouTubeSessionOverCdpAsync(ytWsUrls[u], serializer, ct).ConfigureAwait(false);
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch
                            {
                            }

                            if (captured != null && HasYouTubeAuthCookies(captured.Cookies))
                            {
                                string msg;
                                auth.ImportFromDictionary(captured.Cookies, out msg);
                                auth.SetSessionMeta(captured.AuthUser, captured.PageId);
                                return auth.IsAuthenticated;
                            }
                        }
                    }
                }
                return false;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                int silentPort;
                lock (_procLock)
                {
                    silentPort = _activeSilentPort;
                    _activeSilentPort = 0;
                    if (object.ReferenceEquals(_activeSilentProc, proc))
                    {
                        _activeSilentProc = null;
                    }
                }
                CloseBrowserCleanly(proc, silentPort);
                try
                {
                    string dataDir = SettingsStore.GetDataDirectory(baseDir);
                    string profileDir = Path.Combine(dataDir, "yt_login_profile");
                    KillProfileBrowsers(profileDir, silentPort);
                    RemoveStaleProfileLocks(profileDir);
                }
                catch { }
                if (proc != null)
                {
                    try { proc.Dispose(); } catch { }
                }
                _silentRefreshLock.Release();
            }
        }

        public static async Task<ChromeLoginResult> LoginAsync(string baseDir, YouTubeAuth auth, Action<string> onProgress, CancellationToken ct)
        {
            ChromeLoginResult result = new ChromeLoginResult();
            string browserPath = FindBrowserExecutable();
            if (string.IsNullOrEmpty(browserPath))
            {
                result.Success = false;
                result.Message = "Не найден Google Chrome или Microsoft Edge.";
                return result;
            }

            if (HasSavedLoginProfile(baseDir) && auth != null && !auth.IsSessionExpired)
            {
                if (onProgress != null)
                {
                    onProgress("Обновляем сессию YouTube...");
                }
                _lastSilentAttemptUtc = DateTime.MinValue;
                bool silentOk = await TrySilentRefreshAsync(baseDir, auth, ct).ConfigureAwait(false);
                if (silentOk)
                {
                    result.Success = true;
                    result.Message = "Сессия YouTube обновлена!";
                    return result;
                }
            }

            string dataDir = SettingsStore.GetDataDirectory(baseDir);
            CleanupStaleFreshProfiles(dataDir);
            string profileDir = Path.Combine(dataDir, "yt_login_profile");

            int staleSilentPort;
            Process staleLoginProc;
            Process staleSilentProc;
            lock (_procLock)
            {
                staleLoginProc = _activeLoginProc;
                _activeLoginProc = null;
                staleSilentProc = _activeSilentProc;
                _activeSilentProc = null;
                staleSilentPort = _activeSilentPort;
                _activeSilentPort = 0;
            }
            if (staleLoginProc != null)
            {
                CloseBrowserCleanly(staleLoginProc, 0);
                try { staleLoginProc.Dispose(); } catch { }
            }
            if (staleSilentProc != null)
            {
                CloseBrowserCleanly(staleSilentProc, staleSilentPort);
                try { staleSilentProc.Dispose(); } catch { }
            }

            // Guarantee no lingering headless/background browser holds yt_login_profile
            KillProfileBrowsers(profileDir, staleSilentPort);
            RemoveStaleProfileLocks(profileDir);

            int port = GetFreeTcpPort();
            string loginUrl = "https://accounts.google.com/ServiceLogin?service=youtube&continue=https%3A%2F%2Fwww.youtube.com%2F";

            Process proc = null;
            try
            {
                proc = StartLoginBrowser(browserPath, loginUrl, port, profileDir, false);
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "Не удалось запустить браузер: " + ex.Message;
                return result;
            }

            if (onProgress != null)
            {
                onProgress("Войди в аккаунт Google / YouTube в открывшемся окне...");
            }

            Stopwatch startWatch = Stopwatch.StartNew();
            int cdpFailStreak = 0;
            int emptyPageChecks = 0;
            bool retriedLaunch = false;

            try
            {
                using (HttpClient http = new HttpClient())
                {
                    http.Timeout = TimeSpan.FromSeconds(3);
                    JavaScriptSerializer serializer = SettingsStore.CreateSerializer();

                    DateTime deadline = DateTime.UtcNow.AddMinutes(5);
                    while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
                    {
                        await Task.Delay(900, ct).ConfigureAwait(false);

                        List<string> ytWsUrls = new List<string>();
                        try
                        {
                            string targetsJson = await http.GetStringAsync(string.Format("http://127.0.0.1:{0}/json", port)).ConfigureAwait(false);
                            object targetsObj = serializer.DeserializeObject(targetsJson);
                            IList targets = targetsObj as IList;
                            if (targets != null)
                            {
                                cdpFailStreak = 0;
                                bool hasPage = false;
                                for (int i = 0; i < targets.Count; i++)
                                {
                                    Dictionary<string, object> t = targets[i] as Dictionary<string, object>;
                                    if (t == null) continue;
                                    string type = t.ContainsKey("type") ? Convert.ToString(t["type"]) : string.Empty;
                                    string url = t.ContainsKey("url") ? Convert.ToString(t["url"]) : string.Empty;
                                    string ws = t.ContainsKey("webSocketDebuggerUrl") ? Convert.ToString(t["webSocketDebuggerUrl"]) : string.Empty;
                                    if (type == "page") hasPage = true;
                                    if (type == "page" && !string.IsNullOrEmpty(ws) && IsYouTubePageUrl(url))
                                    {
                                        ytWsUrls.Add(ws);
                                    }
                                }
                                emptyPageChecks = hasPage ? 0 : emptyPageChecks + 1;
                                if (emptyPageChecks >= 3 && startWatch.ElapsedMilliseconds >= 3500)
                                {
                                    result.Success = false;
                                    result.Message = "Окно входа закрыто до завершения авторизации.";
                                    return result;
                                }
                            }
                        }
                        catch
                        {
                            cdpFailStreak++;
                            if ((proc == null || proc.HasExited) && startWatch.ElapsedMilliseconds >= 3500 && cdpFailStreak >= 3)
                            {
                                if (!retriedLaunch && startWatch.ElapsedMilliseconds < 12000)
                                {
                                    retriedLaunch = true;
                                    cdpFailStreak = 0;
                                    emptyPageChecks = 0;
                                    KillProfileBrowsers(profileDir, port);
                                    RemoveStaleProfileLocks(profileDir);
                                    port = GetFreeTcpPort();
                                    try { proc = StartLoginBrowser(browserPath, loginUrl, port, profileDir, false); } catch { }
                                    startWatch.Restart();
                                    continue;
                                }
                                result.Success = false;
                                result.Message = "Окно входа закрыто до завершения авторизации.";
                                return result;
                            }
                            continue;
                        }

                        if ((proc == null || proc.HasExited) && startWatch.ElapsedMilliseconds >= 3500 && cdpFailStreak >= 3)
                        {
                            result.Success = false;
                            result.Message = "Окно входа закрыто до завершения авторизации.";
                            return result;
                        }

                        for (int u = 0; u < ytWsUrls.Count; u++)
                        {
                            CapturedYouTubeSession captured = null;
                            try
                            {
                                captured = await TryCaptureYouTubeSessionOverCdpAsync(ytWsUrls[u], serializer, ct).ConfigureAwait(false);
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch
                            {
                                continue;
                            }

                            if (captured != null && HasYouTubeAuthCookies(captured.Cookies))
                            {
                                string msg;
                                auth.ImportFromDictionary(captured.Cookies, out msg);
                                auth.SetSessionMeta(captured.AuthUser, captured.PageId);
                                CloseBrowserCleanly(proc, port);
                                result.Success = auth.IsAuthenticated;
                                result.Message = msg;
                                return result;
                            }
                        }
                    }
                }

                result.Success = false;
                result.Message = ct.IsCancellationRequested ? "Вход отменён." : "Истекло время ожидания входа.";
                return result;
            }
            catch (OperationCanceledException)
            {
                result.Success = false;
                result.Message = "Вход отменён.";
                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = "Ошибка входа: " + ex.Message;
                return result;
            }
            finally
            {
                if (result.Success || ct.IsCancellationRequested)
                {
                    CloseBrowserCleanly(proc, port);
                    KillProfileBrowsers(profileDir, port);
                }
                lock (_procLock)
                {
                    if (object.ReferenceEquals(_activeLoginProc, proc))
                    {
                        _activeLoginProc = null;
                    }
                }
                if (proc != null)
                {
                    try { proc.Dispose(); } catch { }
                }
            }
        }

        private static bool HasYouTubeAuthCookies(Dictionary<string, string> cookies)
        {
            if (cookies == null || cookies.Count == 0) return false;
            string val;
            bool hasSapisid = (cookies.TryGetValue("SAPISID", out val) && !string.IsNullOrEmpty(val)) ||
                              (cookies.TryGetValue("__Secure-3PAPISID", out val) && !string.IsNullOrEmpty(val)) ||
                              (cookies.TryGetValue("__Secure-1PAPISID", out val) && !string.IsNullOrEmpty(val));
            if (!hasSapisid) return false;

            return (cookies.TryGetValue("SID", out val) && !string.IsNullOrEmpty(val)) ||
                   (cookies.TryGetValue("__Secure-1PSID", out val) && !string.IsNullOrEmpty(val)) ||
                   (cookies.TryGetValue("__Secure-3PSID", out val) && !string.IsNullOrEmpty(val)) ||
                   (cookies.TryGetValue("LOGIN_INFO", out val) && !string.IsNullOrEmpty(val));
        }

        private static async Task<string> SendCdpCommandAsync(ClientWebSocket ws, int id, string jsonPayload, CancellationToken ct)
        {
            byte[] reqBytes = Encoding.UTF8.GetBytes(jsonPayload);
            await ws.SendAsync(new ArraySegment<byte>(reqBytes), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);

            string idTokA = "\"id\":" + id.ToString(CultureInfo.InvariantCulture);
            string idTokB = "\"id\": " + id.ToString(CultureInfo.InvariantCulture);
            byte[] buffer = new byte[32768];

            while (!ct.IsCancellationRequested)
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    while (true)
                    {
                        WebSocketReceiveResult recv = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
                        if (recv.MessageType == WebSocketMessageType.Close) return string.Empty;
                        if (recv.Count > 0) ms.Write(buffer, 0, recv.Count);
                        if (recv.EndOfMessage) break;
                    }

                    string txt = Encoding.UTF8.GetString(ms.ToArray());
                    if (txt.IndexOf(idTokA, StringComparison.Ordinal) >= 0 || txt.IndexOf(idTokB, StringComparison.Ordinal) >= 0)
                    {
                        return txt;
                    }
                }
            }
            return string.Empty;
        }

        private static async Task<CapturedYouTubeSession> TryCaptureYouTubeSessionOverCdpAsync(string wsUrl, JavaScriptSerializer serializer, CancellationToken ct)
        {
            using (CancellationTokenSource stepCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                stepCts.CancelAfter(12000);
                CancellationToken stepCt = stepCts.Token;

                using (ClientWebSocket ws = new ClientWebSocket())
                {
                    await ws.ConnectAsync(new Uri(wsUrl), stepCt).ConfigureAwait(false);

                    string evalCmd = "{\"id\":1,\"method\":\"Runtime.evaluate\",\"params\":{\"expression\":\"JSON.stringify({li:Boolean(window.ytcfg&&typeof window.ytcfg.get==='function'&&window.ytcfg.get('LOGGED_IN')===true),idx:String((window.ytcfg&&typeof window.ytcfg.get==='function'&&window.ytcfg.get('SESSION_INDEX'))||'0'),pid:String((window.ytcfg&&typeof window.ytcfg.get==='function'&&window.ytcfg.get('DELEGATED_SESSION_ID'))||'')})\",\"returnByValue\":true}}";
                    string evalJson = await SendCdpCommandAsync(ws, 1, evalCmd, stepCt).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(evalJson)) return null;

                    Dictionary<string, object> evalRoot = serializer.DeserializeObject(evalJson) as Dictionary<string, object>;
                    Dictionary<string, object> evalRes = evalRoot != null && evalRoot.ContainsKey("result") ? evalRoot["result"] as Dictionary<string, object> : null;
                    Dictionary<string, object> evalInner = evalRes != null && evalRes.ContainsKey("result") ? evalRes["result"] as Dictionary<string, object> : null;
                    string metaStr = evalInner != null && evalInner.ContainsKey("value") ? Convert.ToString(evalInner["value"]) : string.Empty;
                    if (string.IsNullOrEmpty(metaStr)) return null;

                    Dictionary<string, object> metaObj = serializer.DeserializeObject(metaStr) as Dictionary<string, object>;
                    bool loggedIn = metaObj != null && metaObj.ContainsKey("li") && metaObj["li"] is bool && (bool)metaObj["li"];
                    if (!loggedIn) return null;

                    await Task.Delay(700, stepCt).ConfigureAwait(false);

                    string cookiesJson = await SendCdpCommandAsync(ws, 2, "{\"id\":2,\"method\":\"Network.getCookies\",\"params\":{\"urls\":[\"https://www.youtube.com/\"]}}", stepCt).ConfigureAwait(false);
                    IList list = ExtractCookiesArray(serializer, cookiesJson);
                    if (list == null || list.Count == 0)
                    {
                        cookiesJson = await SendCdpCommandAsync(ws, 3, "{\"id\":3,\"method\":\"Storage.getCookies\"}", stepCt).ConfigureAwait(false);
                        list = ExtractCookiesArray(serializer, cookiesJson);
                    }
                    if (list == null || list.Count == 0) return null;

                    CapturedYouTubeSession session = new CapturedYouTubeSession();
                    session.AuthUser = metaObj.ContainsKey("idx") && metaObj["idx"] != null ? Convert.ToString(metaObj["idx"]) : "0";
                    if (string.IsNullOrWhiteSpace(session.AuthUser)) session.AuthUser = "0";
                    session.PageId = metaObj.ContainsKey("pid") && metaObj["pid"] != null ? Convert.ToString(metaObj["pid"]) : string.Empty;

                    double nowUnix = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                    for (int i = 0; i < list.Count; i++)
                    {
                        Dictionary<string, object> c = list[i] as Dictionary<string, object>;
                        if (c == null) continue;

                        string domain = c.ContainsKey("domain") ? Convert.ToString(c["domain"]).ToLowerInvariant() : string.Empty;
                        if (!domain.Contains("youtube.com")) continue;

                        object partObj;
                        if (c.TryGetValue("partitionKey", out partObj) && partObj != null) continue;

                        if (c.ContainsKey("expires") && c["expires"] != null)
                        {
                            double exp;
                            if (double.TryParse(Convert.ToString(c["expires"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out exp))
                            {
                                if (exp > 0 && exp < nowUnix) continue;
                            }
                        }

                        string name = c.ContainsKey("name") ? Convert.ToString(c["name"]) : string.Empty;
                        string value = c.ContainsKey("value") ? Convert.ToString(c["value"]) : string.Empty;
                        if (!string.IsNullOrEmpty(name))
                        {
                            session.Cookies[name] = value;
                        }
                    }

                    try
                    {
                        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", stepCt).ConfigureAwait(false);
                    }
                    catch { }

                    return session;
                }
            }
        }

        private static IList ExtractCookiesArray(JavaScriptSerializer serializer, string cdpJson)
        {
            if (string.IsNullOrEmpty(cdpJson)) return null;
            Dictionary<string, object> root = serializer.DeserializeObject(cdpJson) as Dictionary<string, object>;
            Dictionary<string, object> resDict = root != null && root.ContainsKey("result") ? root["result"] as Dictionary<string, object> : null;
            return resDict != null && resDict.ContainsKey("cookies") ? resDict["cookies"] as IList : null;
        }

        public static void CleanupActiveBrowsers(string baseDir)
        {
            try
            {
                string dataDir = SettingsStore.GetDataDirectory(baseDir);
                string profileDir = Path.Combine(dataDir, "yt_login_profile");
                int silentPort;
                Process loginProc;
                Process silentProc;
                lock (_procLock)
                {
                    silentPort = _activeSilentPort;
                    _activeSilentPort = 0;
                    loginProc = _activeLoginProc;
                    _activeLoginProc = null;
                    silentProc = _activeSilentProc;
                    _activeSilentProc = null;
                }
                if (loginProc != null)
                {
                    CloseBrowserCleanly(loginProc, 0);
                    try { loginProc.Dispose(); } catch { }
                }
                if (silentProc != null)
                {
                    CloseBrowserCleanly(silentProc, silentPort);
                    try { silentProc.Dispose(); } catch { }
                }
                if (loginProc != null || silentProc != null || silentPort > 0)
                {
                    KillProfileBrowsers(profileDir, silentPort);
                }
            }
            catch { }
        }

        public static void ClearLoginProfile(string baseDir)
        {
            try
            {
                string dataDir = SettingsStore.GetDataDirectory(baseDir);
                string profileDir = Path.Combine(dataDir, "yt_login_profile");

                int silentPort;
                lock (_procLock)
                {
                    silentPort = _activeSilentPort;
                    _activeSilentPort = 0;
                    if (_activeLoginProc != null)
                    {
                        CloseBrowserCleanly(_activeLoginProc, 0);
                        try { _activeLoginProc.Dispose(); } catch { }
                        _activeLoginProc = null;
                    }
                    if (_activeSilentProc != null)
                    {
                        CloseBrowserCleanly(_activeSilentProc, silentPort);
                        try { _activeSilentProc.Dispose(); } catch { }
                        _activeSilentProc = null;
                    }
                }

                KillProfileBrowsers(profileDir, silentPort);

                if (!Directory.Exists(dataDir)) return;
                string[] dirs = Directory.GetDirectories(dataDir, "yt_login_profile*");
                for (int i = 0; i < dirs.Length; i++)
                {
                    try { Directory.Delete(dirs[i], true); } catch { }
                }
            }
            catch
            {
            }
        }

        private static bool TryCloseBrowserViaCdp(int port)
        {
            if (port <= 0) return false;
            try
            {
                using (CancellationTokenSource cts = new CancellationTokenSource(1800))
                using (HttpClient http = new HttpClient())
                {
                    http.Timeout = TimeSpan.FromMilliseconds(900);
                    string json = http.GetStringAsync(string.Format("http://127.0.0.1:{0}/json/version", port)).GetAwaiter().GetResult();
                    JavaScriptSerializer ser = SettingsStore.CreateSerializer();
                    Dictionary<string, object> dict = ser.DeserializeObject(json) as Dictionary<string, object>;
                    string wsUrl = dict != null && dict.ContainsKey("webSocketDebuggerUrl") ? Convert.ToString(dict["webSocketDebuggerUrl"]) : string.Empty;
                    if (string.IsNullOrEmpty(wsUrl)) return false;
                    using (ClientWebSocket ws = new ClientWebSocket())
                    {
                        ws.ConnectAsync(new Uri(wsUrl), cts.Token).GetAwaiter().GetResult();
                        byte[] payload = Encoding.UTF8.GetBytes("{\"id\":99,\"method\":\"Browser.close\"}");
                        ws.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void KillProfileBrowsers(string profileDir, int cdpPort)
        {
            try
            {
                if (cdpPort > 0)
                {
                    TryCloseBrowserViaCdp(cdpPort);
                    Thread.Sleep(250);
                }

                string matchToken = string.IsNullOrEmpty(profileDir) ? "yt_login_profile" : Path.GetFileName(profileDir);
                if (string.IsNullOrEmpty(matchToken)) matchToken = "yt_login_profile";
                string safeToken = matchToken.Replace("'", "''");
                string psCmd = string.Format(
                    "Get-CimInstance Win32_Process -Filter \"Name='chrome.exe' OR Name='msedge.exe'\" -ErrorAction SilentlyContinue | Where-Object {{ $_.CommandLine -like '*{0}*' }} | ForEach-Object {{ Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }}",
                    safeToken);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + psCmd.Replace("\"", "\\\"") + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(3500);
                }
            }
            catch
            {
            }
        }

        private static void CloseBrowserCleanly(Process proc, int cdpPort)
        {
            if (cdpPort > 0)
            {
                TryCloseBrowserViaCdp(cdpPort);
                if (proc != null)
                {
                    try { if (proc.WaitForExit(900)) return; } catch { }
                }
            }
            if (proc == null) return;
            try
            {
                if (!proc.HasExited)
                {
                    proc.CloseMainWindow();
                    if (!proc.WaitForExit(1200))
                    {
                        try
                        {
                            ProcessStartInfo tk = new ProcessStartInfo("taskkill", "/T /F /PID " + proc.Id);
                            tk.UseShellExecute = false;
                            tk.CreateNoWindow = true;
                            using (Process p = Process.Start(tk))
                            {
                                if (p != null) p.WaitForExit(1500);
                            }
                        }
                        catch
                        {
                            try { proc.Kill(); } catch { }
                        }
                    }
                }
            }
            catch { }
        }
    }
}
