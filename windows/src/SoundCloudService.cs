using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FrostEyePlayer
{
    public static class SoundCloudService
    {
        public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        private const string MobileUserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1";

        private static readonly SemaphoreSlim _clientIdLock = new SemaphoreSlim(1, 1);
        private static string _clientId = string.Empty;
        private static DateTime _clientIdExpiresUtc = DateTime.MinValue;

        private static readonly ConcurrentDictionary<string, string> _artworkMap = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, string> _transcodeMap = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, string> _trackAuthMap = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

        public static bool IsSoundCloudTrackId(string videoId)
        {
            return !string.IsNullOrEmpty(videoId) && videoId.StartsWith("sc:", StringComparison.OrdinalIgnoreCase);
        }

        public static bool LooksLikeSoundCloudUrl(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim().ToLowerInvariant();
            return s.Contains("soundcloud.com/") || s.Contains("on.soundcloud.com/");
        }

        public static string GetArtworkUrl(string videoId)
        {
            if (string.IsNullOrEmpty(videoId)) return string.Empty;
            string url;
            return _artworkMap.TryGetValue(videoId, out url) ? url : string.Empty;
        }

        private static HttpClient CreateClient()
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            HttpClient c = new HttpClient(handler);
            c.Timeout = TimeSpan.FromSeconds(7);
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            return c;
        }

        private static async Task<string> GetStringWithCtAsync(HttpClient http, string url, CancellationToken ct)
        {
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                if (url.StartsWith("https://m.soundcloud.com/", StringComparison.OrdinalIgnoreCase))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", MobileUserAgent);
                }
                using (HttpResponseMessage resp = await http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    return await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
        }

        private static async Task<string> EnsureClientIdAsync(HttpClient http, CancellationToken ct)
        {
            if (!string.IsNullOrEmpty(_clientId) && DateTime.UtcNow < _clientIdExpiresUtc)
            {
                return _clientId;
            }

            if (!await _clientIdLock.WaitAsync(3000, ct).ConfigureAwait(false))
            {
                return _clientId;
            }
            try
            {
                if (!string.IsNullOrEmpty(_clientId) && DateTime.UtcNow < _clientIdExpiresUtc)
                {
                    return _clientId;
                }

                // 1. Fast primary path: m.soundcloud.com embeds runtimeConfig.clientId directly in HTML
                try
                {
                    using (CancellationTokenSource mobCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        mobCts.CancelAfter(4000);
                        string mobHtml = await GetStringWithCtAsync(http, "https://m.soundcloud.com/", mobCts.Token).ConfigureAwait(false);
                        Match cm = Regex.Match(mobHtml, @"""clientId""\s*:\s*""([A-Za-z0-9]{24,40})""");
                        if (!cm.Success)
                        {
                            cm = Regex.Match(mobHtml, @"client_id""?\s*[:=]\s*""([A-Za-z0-9]{24,40})""");
                        }
                        if (cm.Success)
                        {
                            _clientId = cm.Groups[1].Value;
                            _clientIdExpiresUtc = DateTime.UtcNow.AddHours(10);
                            return _clientId;
                        }
                    }
                }
                catch (OperationCanceledException) { if (ct.IsCancellationRequested) throw; }
                catch { }

                // 2. Fallback: scrape desktop soundcloud.com JS bundles
                using (CancellationTokenSource scCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    scCts.CancelAfter(5000);
                    string html = await GetStringWithCtAsync(http, "https://soundcloud.com/", scCts.Token).ConfigureAwait(false);
                    MatchCollection matches = Regex.Matches(html, @"https://a-v2\.sndcdn\.com/assets/[^""]+\.js");
                    List<string> scripts = new List<string>();
                    for (int i = 0; i < matches.Count; i++)
                    {
                        string u = matches[i].Value;
                        if (!scripts.Contains(u)) scripts.Add(u);
                    }

                    for (int i = scripts.Count - 1; i >= 0; i--)
                    {
                        scCts.Token.ThrowIfCancellationRequested();
                        try
                        {
                            string js = await GetStringWithCtAsync(http, scripts[i], scCts.Token).ConfigureAwait(false);
                            Match m = Regex.Match(js, @"client_id\s*:\s*""([A-Za-z0-9]{24,40})""");
                            if (m.Success)
                            {
                                _clientId = m.Groups[1].Value;
                                _clientIdExpiresUtc = DateTime.UtcNow.AddHours(10);
                                return _clientId;
                            }
                        }
                        catch (OperationCanceledException) { break; }
                        catch { }
                    }
                }
            }
            catch { }
            finally
            {
                _clientIdLock.Release();
            }
            return _clientId;
        }

        private static void InvalidateClientId()
        {
            _clientId = string.Empty;
            _clientIdExpiresUtc = DateTime.MinValue;
        }

        public static Task<List<TrackItem>> RelatedAsync(string id, CancellationToken ct)
        {
            return SearchAsync(id.Substring(3), ct, true);
        }

        public static async Task<List<TrackItem>> SearchAsync(string query, CancellationToken ct, bool related = false)
        {
            List<TrackItem> results = new List<TrackItem>();
            if (string.IsNullOrWhiteSpace(query)) return results;

            using (HttpClient http = CreateClient())
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    string cid = await EnsureClientIdAsync(http, ct).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(cid)) break;

                    string url = string.Format(
                        related ? "https://api-v2.soundcloud.com/tracks/{0}/related?client_id={1}&limit=25" : "https://api-v2.soundcloud.com/search/tracks?q={0}&client_id={1}&limit=25",
                        Uri.EscapeDataString(query.Trim()),
                        Uri.EscapeDataString(cid));

                    try
                    {
                        using (HttpResponseMessage resp = await http.GetAsync(url, ct).ConfigureAwait(false))
                        {
                            if ((resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden) && attempt == 0)
                            {
                                InvalidateClientId();
                                continue;
                            }
                            if (!resp.IsSuccessStatusCode) break;
                            string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            JavaScriptSerializer ser = SettingsStore.CreateSerializer();
                            Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
                            if (root == null || !root.ContainsKey("collection")) return results;

                            IList col = root["collection"] as IList;
                            if (col == null) return results;

                            for (int i = 0; i < col.Count; i++)
                            {
                                TrackItem t = ParseTrackDict(col[i] as Dictionary<string, object>);
                                if (t != null) results.Add(t);
                            }
                            return results;
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { break; }
                }

                // Fallback search via m.soundcloud.com __NEXT_DATA__ (works without client_id)
                if (!related && results.Count == 0)
                {
                    try
                    {
                        string mobSearchUrl = "https://m.soundcloud.com/search/sounds?q=" + Uri.EscapeDataString(query.Trim());
                        string html = await GetStringWithCtAsync(http, mobSearchUrl, ct).ConfigureAwait(false);
                        ParseMobileSearchHtml(html, results);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }
            }
            return results;
        }

        private static void ParseMobileSearchHtml(string html, List<TrackItem> results)
        {
            if (string.IsNullOrEmpty(html)) return;
            Match m = Regex.Match(html, @"<script[^>]*id=""__NEXT_DATA__""[^>]*>([\s\S]*?)</script>", RegexOptions.IgnoreCase);
            if (!m.Success) return;
            JavaScriptSerializer ser = SettingsStore.CreateSerializer();
            Dictionary<string, object> root = ser.DeserializeObject(m.Groups[1].Value) as Dictionary<string, object>;
            if (root == null) return;

            Dictionary<string, object> runtime = root.ContainsKey("runtimeConfig") ? root["runtimeConfig"] as Dictionary<string, object> : null;
            if (runtime != null && runtime.ContainsKey("clientId"))
            {
                string cid = Convert.ToString(runtime["clientId"]);
                if (!string.IsNullOrEmpty(cid) && cid.Length >= 24)
                {
                    _clientId = cid;
                    _clientIdExpiresUtc = DateTime.UtcNow.AddHours(10);
                }
            }

            Dictionary<string, object> props = root.ContainsKey("props") ? root["props"] as Dictionary<string, object> : null;
            Dictionary<string, object> pageProps = props != null && props.ContainsKey("pageProps") ? props["pageProps"] as Dictionary<string, object> : null;
            Dictionary<string, object> store = pageProps != null && pageProps.ContainsKey("initialStoreState") ? pageProps["initialStoreState"] as Dictionary<string, object> : null;
            Dictionary<string, object> entities = store != null && store.ContainsKey("entities") ? store["entities"] as Dictionary<string, object> : null;
            Dictionary<string, object> tracksDict = entities != null && entities.ContainsKey("tracks") ? entities["tracks"] as Dictionary<string, object> : null;
            Dictionary<string, object> usersDict = entities != null && entities.ContainsKey("users") ? entities["users"] as Dictionary<string, object> : null;
            if (tracksDict == null) return;

            foreach (KeyValuePair<string, object> kv in tracksDict)
            {
                Dictionary<string, object> wrapper = kv.Value as Dictionary<string, object>;
                Dictionary<string, object> td = wrapper != null && wrapper.ContainsKey("data") ? wrapper["data"] as Dictionary<string, object> : null;
                if (td == null) continue;
                if (td.ContainsKey("user") && td["user"] is string && usersDict != null)
                {
                    string userUrn = Convert.ToString(td["user"]);
                    if (usersDict.ContainsKey(userUrn))
                    {
                        Dictionary<string, object> uw = usersDict[userUrn] as Dictionary<string, object>;
                        Dictionary<string, object> ud = uw != null && uw.ContainsKey("data") ? uw["data"] as Dictionary<string, object> : null;
                        if (ud != null) td["user"] = ud;
                    }
                }
                TrackItem item = ParseTrackDict(td);
                if (item != null) results.Add(item);
            }
        }

        public static async Task<List<TrackItem>> ResolveUrlAsync(string scUrl, CancellationToken ct)
        {
            List<TrackItem> results = new List<TrackItem>();
            if (string.IsNullOrWhiteSpace(scUrl)) return results;

            using (HttpClient http = CreateClient())
            {
                string cid = await EnsureClientIdAsync(http, ct).ConfigureAwait(false);
                if (string.IsNullOrEmpty(cid)) return results;

                string apiUrl = string.Format(
                    "https://api-v2.soundcloud.com/resolve?url={0}&client_id={1}",
                    Uri.EscapeDataString(scUrl.Trim()),
                    Uri.EscapeDataString(cid));

                string json = await GetStringWithCtAsync(http, apiUrl, ct).ConfigureAwait(false);
                JavaScriptSerializer ser = SettingsStore.CreateSerializer();
                Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) return results;

                string kind = obj.ContainsKey("kind") ? Convert.ToString(obj["kind"]) : string.Empty;
                if (string.Equals(kind, "playlist", StringComparison.OrdinalIgnoreCase) && obj.ContainsKey("tracks"))
                {
                    IList tracks = obj["tracks"] as IList;
                    if (tracks != null)
                    {
                        for (int i = 0; i < tracks.Count; i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var entry = tracks[i] as Dictionary<string, object>;
                            TrackItem t = ParseTrackDict(entry);
                            if (t == null && entry != null && entry.ContainsKey("id"))
                            {
                                try
                                {
                                    string detail = await GetStringWithCtAsync(http, "https://api-v2.soundcloud.com/tracks/" +
                                        Uri.EscapeDataString(Convert.ToString(entry["id"])) + "?client_id=" + Uri.EscapeDataString(cid), ct).ConfigureAwait(false);
                                    t = ParseTrackDict(ser.DeserializeObject(detail) as Dictionary<string, object>);
                                }
                                catch (HttpRequestException) { }
                            }
                            if (t != null) results.Add(t);
                        }
                    }
                }
                else
                {
                    TrackItem single = ParseTrackDict(obj);
                    if (single != null) results.Add(single);
                }
            }
            return results;
        }

        public static async Task<string> ResolveAudioUrlAsync(string scVideoId, CancellationToken ct)
        {
            if (!IsSoundCloudTrackId(scVideoId)) return string.Empty;
            string numericId = scVideoId.Substring(3).Trim();
            if (string.IsNullOrEmpty(numericId)) return string.Empty;

            using (HttpClient http = CreateClient())
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    string cid = await EnsureClientIdAsync(http, ct).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(cid))
                    {
                        throw new InvalidOperationException("Не удалось получить client_id SoundCloud.");
                    }

                    string transcodeUrl;
                    if (!_transcodeMap.TryGetValue(scVideoId, out transcodeUrl) || string.IsNullOrEmpty(transcodeUrl))
                    {
                        string metaUrl = string.Format("https://api-v2.soundcloud.com/tracks/{0}?client_id={1}", Uri.EscapeDataString(numericId), Uri.EscapeDataString(cid));
                        using (HttpResponseMessage metaResp = await http.GetAsync(metaUrl, ct).ConfigureAwait(false))
                        {
                            if ((metaResp.StatusCode == HttpStatusCode.Unauthorized || metaResp.StatusCode == HttpStatusCode.Forbidden) && attempt == 0)
                            {
                                InvalidateClientId();
                                continue;
                            }
                            metaResp.EnsureSuccessStatusCode();
                            string metaJson = await metaResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            JavaScriptSerializer ser = SettingsStore.CreateSerializer();
                            ParseTrackDict(ser.DeserializeObject(metaJson) as Dictionary<string, object>);
                            _transcodeMap.TryGetValue(scVideoId, out transcodeUrl);
                        }
                    }

                    if (string.IsNullOrEmpty(transcodeUrl))
                    {
                        throw new InvalidOperationException("SoundCloud не отдал аудиопоток для этого трека.");
                    }

                    string sep = transcodeUrl.Contains("?") ? "&" : "?";
                    string resolveUrl = transcodeUrl + sep + "client_id=" + Uri.EscapeDataString(cid);
                    string trackAuth;
                    if (_trackAuthMap.TryGetValue(scVideoId, out trackAuth) && !string.IsNullOrEmpty(trackAuth))
                    {
                        resolveUrl += "&track_authorization=" + Uri.EscapeDataString(trackAuth);
                    }
                    using (HttpResponseMessage resp = await http.GetAsync(resolveUrl, ct).ConfigureAwait(false))
                    {
                        if ((resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden) && attempt == 0)
                        {
                            InvalidateClientId();
                            continue;
                        }
                        resp.EnsureSuccessStatusCode();
                        string resolveJson = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
                        Dictionary<string, object> resObj = serializer.DeserializeObject(resolveJson) as Dictionary<string, object>;
                        string streamUrl = (resObj != null && resObj.ContainsKey("url")) ? Convert.ToString(resObj["url"]) : string.Empty;
                        if (string.IsNullOrEmpty(streamUrl))
                        {
                            throw new InvalidOperationException("Пустая ссылка потока SoundCloud.");
                        }
                        return streamUrl;
                    }
                }
                throw new InvalidOperationException("Не удалось авторизоваться в SoundCloud.");
            }
        }

        private static TrackItem ParseTrackDict(Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("id")) return null;
            string id = Convert.ToString(d["id"]);
            string title = d.ContainsKey("title") ? Convert.ToString(d["title"]) : string.Empty;
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title)) return null;

            string author = "SoundCloud";
            if (d.ContainsKey("user") && d["user"] is Dictionary<string, object>)
            {
                Dictionary<string, object> u = (Dictionary<string, object>)d["user"];
                if (u.ContainsKey("username") && u["username"] != null)
                {
                    string un = Convert.ToString(u["username"]).Trim();
                    if (!string.IsNullOrEmpty(un)) author = un;
                }
            }

            int durSec = 0;
            if (d.ContainsKey("duration") && d["duration"] != null)
            {
                long ms;
                if (long.TryParse(Convert.ToString(d["duration"]), out ms))
                {
                    durSec = (int)(ms / 1000L);
                }
            }

            string scId = "sc:" + id;
            string art = d.ContainsKey("artwork_url") && d["artwork_url"] != null ? Convert.ToString(d["artwork_url"]) : string.Empty;
            if (!string.IsNullOrEmpty(art))
            {
                art = art.Replace("-large.", "-t500x500.");
                _artworkMap[scId] = art;
            }

            string bestTranscode = PickBestTranscoding(d);
            if (!string.IsNullOrEmpty(bestTranscode))
            {
                _transcodeMap[scId] = bestTranscode;
            }
            else
            {
                return null;
            }
            if (d.ContainsKey("track_authorization") && d["track_authorization"] != null)
            {
                string ta = Convert.ToString(d["track_authorization"]).Trim();
                if (!string.IsNullOrEmpty(ta)) _trackAuthMap[scId] = ta;
            }

            TrackItem item = new TrackItem();
            item.VideoId = scId;
            item.Title = title;
            item.Author = author;
            item.Source = "sc";
            item.ThumbnailUrl = art;
            if (d.ContainsKey("permalink_url")) item.SourceUrl = Convert.ToString(d["permalink_url"]);
            item.DurationSeconds = durSec;
            item.DurationText = YouTubeService.FormatSeconds(durSec);
            return item;
        }

        private static string PickBestTranscoding(Dictionary<string, object> d)
        {
            if (!d.ContainsKey("media") || !(d["media"] is Dictionary<string, object>)) return string.Empty;
            Dictionary<string, object> media = (Dictionary<string, object>)d["media"];
            if (!media.ContainsKey("transcodings") || !(media["transcodings"] is IList)) return string.Empty;
            IList list = (IList)media["transcodings"];

            string progressive = string.Empty;
            string hls = string.Empty;
            for (int i = 0; i < list.Count; i++)
            {
                Dictionary<string, object> tr = list[i] as Dictionary<string, object>;
                if (tr == null) continue;
                string url = tr.ContainsKey("url") ? Convert.ToString(tr["url"]) : string.Empty;
                if (string.IsNullOrEmpty(url)) continue;
                string protocol = string.Empty;
                if (tr.ContainsKey("format") && tr["format"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> fmt = (Dictionary<string, object>)tr["format"];
                    if (fmt.ContainsKey("protocol")) protocol = Convert.ToString(fmt["protocol"]);
                }
                if (string.Equals(protocol, "progressive", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(progressive))
                {
                    progressive = url;
                }
                else if (string.Equals(protocol, "hls", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(hls))
                {
                    hls = url;
                }
            }
            return !string.IsNullOrEmpty(progressive) ? progressive : hls;
        }
    }
}
