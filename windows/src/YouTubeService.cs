using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FrostEyePlayer
{
    public class SearchResultBundle
    {
        public List<TrackItem> Tracks { get; set; }
        public List<MixCard> Mixes { get; set; }

        public SearchResultBundle()
        {
            Tracks = new List<TrackItem>();
            Mixes = new List<MixCard>();
        }
    }

    public class UrlResolveResult
    {
        public string StatusText { get; set; }
        public List<TrackItem> Tracks { get; set; }
        public string ActivePlaylistId { get; set; }
        public bool IsMix { get; set; }
        public int StartIndex { get; set; }

        public UrlResolveResult()
        {
            StatusText = string.Empty;
            Tracks = new List<TrackItem>();
            ActivePlaylistId = string.Empty;
            IsMix = false;
            StartIndex = 0;
        }
    }

    public class YouTubeService : IDisposable
    {
        public sealed class ResolvedStream
        {
            public string Url;
            public string UserAgent;
            public string Via;
        }

        private class CachedAudioUrl
        {
            public string AudioUrl;
            public string UserAgent;
            public string Via;
            public DateTime ExpiresAtUtc;
        }

        private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
        private const string ClientVersion = "2.20261206.00.00";
        private const string AndroidVrUa = "com.google.android.apps.youtube.vr.oculus/1.56.21 (Linux; U; Android 12L; eureka-user Build/SQ3A.220605.009.A1) gzip";
        private const string IosUa = "com.google.ios.youtube/20.11.6 (iPhone16,2; U; CPU iOS 18_3_2 like Mac OS X;)";
        private const string VisionOsUa = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Safari/605.1.15";

        private readonly string _baseDir;
        private readonly YouTubeAuth _auth;
        private readonly object _cacheSync = new object();
        private readonly Dictionary<string, CachedAudioUrl> _audioUrlCache = new Dictionary<string, CachedAudioUrl>(StringComparer.Ordinal);
        private readonly object _httpSync = new object();
        private readonly object _logSync = new object();

        private HttpClient _httpClient;
        private string _proxyUrl = string.Empty;
        private readonly SemaphoreSlim _visitorLock = new SemaphoreSlim(1, 1);
        private string _visitorData = string.Empty;
        private DateTime _visitorExpiresUtc = DateTime.MinValue;

        public string LastAttempts { get; private set; }

        public YouTubeService(string baseDir, YouTubeAuth auth)
        {
            _baseDir = string.IsNullOrEmpty(baseDir) ? AppDomain.CurrentDomain.BaseDirectory : baseDir;
            _auth = auth;
            LastAttempts = string.Empty;
            RebuildHttpClient(string.Empty);
        }

        private string ProxyForProcesses()
        {
            return NetProxy.Effective(_proxyUrl);
        }

        public string YtDlpPath
        {
            get { return Path.Combine(_baseDir, "bin", "yt-dlp.exe"); }
        }

        public void SetProxy(string proxyUrl)
        {
            string normalized = proxyUrl == null ? string.Empty : proxyUrl.Trim();
            if (!string.Equals(_proxyUrl, normalized, StringComparison.Ordinal))
            {
                RebuildHttpClient(normalized);
            }
        }

        private void RebuildHttpClient(string proxyUrl)
        {
            lock (_httpSync)
            {
                _proxyUrl = proxyUrl ?? string.Empty;
                if (_httpClient != null)
                {
                    try { _httpClient.Dispose(); } catch { }
                    _httpClient = null;
                }

                HttpClientHandler handler = new HttpClientHandler();
                handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                handler.UseCookies = false;

                if (!string.IsNullOrEmpty(_proxyUrl))
                {
                    try
                    {
                        handler.Proxy = new WebProxy(_proxyUrl);
                        handler.UseProxy = true;
                    }
                    catch
                    {
                        handler.UseProxy = false;
                    }
                }

                HttpClient client = new HttpClient(handler);
                client.Timeout = TimeSpan.FromSeconds(25);
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
                client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7");
                _httpClient = client;
            }
        }

        private HttpClient GetHttpClient()
        {
            lock (_httpSync)
            {
                return _httpClient;
            }
        }

        public List<MixCard> GetStarterMixes()
        {
            List<MixCard> list = new List<MixCard>();

            list.Add(CreateStarter("starter_lofi", "Зимний Lo-Fi / Уют", "Тёплый фоновый бит для отдыха", "lofi hip hop winter chill beats mix"));
            list.Add(CreateStarter("starter_phonk", "Фонк для каток", "Плотный бас и драйв в катку", "phonk gaming drift mix"));
            list.Add(CreateStarter("starter_synth", "Ночной Synthwave", "Неон, ретро и концентрация", "dark synthwave retrowave gaming mix"));
            list.Add(CreateStarter("starter_rock", "Драйв Rock / Metal", "Энергичный рок и метал микс", "alternative rock metal gaming mix"));
            list.Add(CreateStarter("starter_ambient", "Dark Ambient / Focus", "Глубокий атмосферный эмбиент", "dark ambient atmospheric winter focus mix"));
            list.Add(CreateStarter("starter_newyear", "Новогодний Вайб", "Зимние треки и уютный вечер", "new year winter cozy music playlist"));

            return list;
        }

        private static MixCard CreateStarter(string id, string title, string subtitle, string searchQuery)
        {
            MixCard card = new MixCard();
            card.Id = id;
            card.Title = title;
            card.Subtitle = subtitle;
            card.SeedVideoId = searchQuery;
            card.PlaylistId = string.Empty;
            card.Category = "starter";
            return card;
        }

        public async Task<SearchResultBundle> SearchAsync(string query, CancellationToken ct)
        {
            SearchResultBundle bundle = new SearchResultBundle();
            if (string.IsNullOrWhiteSpace(query)) return bundle;

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["query"] = query.Trim();

            Dictionary<string, object> root = await PostInnertubeAsync("search", body, ct).ConfigureAwait(false);
            if (root == null) return bundle;

            HashSet<string> seenVideos = new HashSet<string>(StringComparer.Ordinal);
            List<Dictionary<string, object>> videoNodes = new List<Dictionary<string, object>>();
            FindObjectsWithKey(root, "videoRenderer", videoNodes);
            for (int i = 0; i < videoNodes.Count; i++)
            {
                if (bundle.Tracks.Count >= 25) break;
                TrackItem item = ParseVideoRenderer(videoNodes[i]);
                if (item != null && !string.IsNullOrEmpty(item.VideoId) && seenVideos.Add(item.VideoId))
                {
                    bundle.Tracks.Add(item);
                }
            }

            HashSet<string> seenMixes = new HashSet<string>(StringComparer.Ordinal);
            ExtractMixesAndPlaylists(root, bundle.Mixes, seenMixes, "search", true);
            return bundle;
        }

        public async Task<List<TrackItem>> GetMixAsync(string seedVideoId, string playlistId, CancellationToken ct)
        {
            List<TrackItem> tracks = new List<TrackItem>();
            if (string.IsNullOrWhiteSpace(seedVideoId) && string.IsNullOrWhiteSpace(playlistId))
            {
                return tracks;
            }

            string targetPlaylist = string.IsNullOrWhiteSpace(playlistId) ? ("RD" + seedVideoId.Trim()) : playlistId.Trim();
            Dictionary<string, object> body = new Dictionary<string, object>();
            if (!string.IsNullOrWhiteSpace(seedVideoId))
            {
                body["videoId"] = seedVideoId.Trim();
            }
            body["playlistId"] = targetPlaylist;
            body["isAudioOnly"] = true;

            Dictionary<string, object> root = await PostInnertubeAsync("next", body, ct).ConfigureAwait(false);
            if (root != null)
            {
                tracks = ParsePlaylistPanelTracks(root, targetPlaylist);
            }

            if (tracks.Count == 0 && !string.IsNullOrWhiteSpace(seedVideoId))
            {
                // Retry with RD + seedVideoId if custom playlistId yielded nothing
                string fallbackRd = "RD" + seedVideoId.Trim();
                if (!string.Equals(fallbackRd, targetPlaylist, StringComparison.Ordinal))
                {
                    Dictionary<string, object> fallbackBody = new Dictionary<string, object>();
                    fallbackBody["videoId"] = seedVideoId.Trim();
                    fallbackBody["playlistId"] = fallbackRd;
                    Dictionary<string, object> fallbackRoot = await PostInnertubeAsync("next", fallbackBody, ct).ConfigureAwait(false);
                    if (fallbackRoot != null)
                    {
                        tracks = ParsePlaylistPanelTracks(fallbackRoot, fallbackRd);
                    }
                }
            }

            return tracks;
        }

        public async Task<List<TrackItem>> GetPersonalMyMixAsync(CancellationToken ct)
        {
            if (_auth == null || !_auth.IsAuthenticated)
            {
                return new List<TrackItem>();
            }
            return await GetMixAsync(string.Empty, "RDMM", ct).ConfigureAwait(false);
        }

        public async Task<List<MixCard>> GetHomeMixesAsync(CancellationToken ct)
        {
            List<MixCard> mixes = new List<MixCard>();
            if (_auth == null || !_auth.IsAuthenticated)
            {
                return mixes;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            seen.Add("RDMM");

            try
            {
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["browseId"] = "FEwhat_to_watch";
                Dictionary<string, object> root = await PostInnertubeAsync("browse", body, ct).ConfigureAwait(false);
                if (_auth.IsSessionExpired)
                {
                    return new List<MixCard>();
                }
                if (root != null)
                {
                    ExtractMixesAndPlaylists(root, mixes, seen, "home_mix", true);
                }
            }
            catch
            {
            }

            if (_auth.IsSessionExpired)
            {
                return new List<MixCard>();
            }

            // Include Personal My Mix (RDMM) first when session is active
            MixCard myMix = new MixCard();
            myMix.Id = "RDMM";
            myMix.Title = "Мой джем (My Mix)";
            myMix.Subtitle = "Персональный бесконечный микс YouTube";
            myMix.PlaylistId = "RDMM";
            myMix.SeedVideoId = string.Empty;
            myMix.Category = "my_mix";
            mixes.Insert(0, myMix);

            return mixes;
        }

        public async Task<List<MixCard>> GetUserPlaylistsAsync(CancellationToken ct)
        {
            List<MixCard> playlists = new List<MixCard>();
            if (_auth == null || !_auth.IsAuthenticated)
            {
                return playlists;
            }

            MixCard liked = new MixCard();
            liked.Id = "LL";
            liked.Title = "Понравившиеся видео";
            liked.Subtitle = "Твои лайки на YouTube";
            liked.PlaylistId = "LL";
            liked.Category = "playlist";
            playlists.Add(liked);

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            seen.Add("LL");

            string[] browseIds = new string[] { "FEplaylist_aggregation", "FElibrary" };
            for (int b = 0; b < browseIds.Length; b++)
            {
                try
                {
                    Dictionary<string, object> body = new Dictionary<string, object>();
                    body["browseId"] = browseIds[b];
                    Dictionary<string, object> root = await PostInnertubeAsync("browse", body, ct).ConfigureAwait(false);
                    if (root != null)
                    {
                        ExtractMixesAndPlaylists(root, playlists, seen, "playlist", false);
                    }
                }
                catch
                {
                }
            }

            return playlists;
        }

        public async Task<bool> SetVideoLikeAsync(string videoId, bool like, CancellationToken ct)
        {
            if (_auth == null || !_auth.IsAuthenticated || string.IsNullOrWhiteSpace(videoId)) return false;
            try
            {
                Dictionary<string, object> target = new Dictionary<string, object>();
                target["videoId"] = videoId.Trim();
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["target"] = target;
                Dictionary<string, object> root = await PostInnertubeAsync(like ? "like/like" : "like/removelike", body, ct).ConfigureAwait(false);
                return root != null && !_auth.IsSessionExpired;
            }
            catch
            {
                return false;
            }
        }

        public async Task<string> FindOrCreateFavoritesPlaylistAsync(CancellationToken ct)
        {
            if (_auth == null || !_auth.IsAuthenticated || _auth.IsSessionExpired) return string.Empty;
            try
            {
                List<MixCard> pls = await GetUserPlaylistsAsync(ct).ConfigureAwait(false);
                for (int i = 0; i < pls.Count; i++)
                {
                    MixCard p = pls[i];
                    if (p == null || string.IsNullOrEmpty(p.PlaylistId)) continue;
                    string t = (p.Title ?? string.Empty).Trim();
                    if (string.Equals(t, "EyePlayer Favorites", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(t, "Eye Favorites", StringComparison.OrdinalIgnoreCase))
                    {
                        return p.PlaylistId;
                    }
                }

                Dictionary<string, object> body = new Dictionary<string, object>();
                body["title"] = "EyePlayer Favorites";
                body["description"] = "Synced favorites between EyePlayer PC and Android";
                body["privacyStatus"] = "PRIVATE";
                Dictionary<string, object> root = await PostInnertubeAsync("playlist/create", body, ct).ConfigureAwait(false);
                if (root != null && root.ContainsKey("playlistId"))
                {
                    string pid = Convert.ToString(root["playlistId"]);
                    if (!string.IsNullOrWhiteSpace(pid)) return pid.Trim();
                }
            }
            catch { }
            return string.Empty;
        }

        public async Task<bool> AddVideoToPlaylistAsync(string playlistId, string videoId, CancellationToken ct)
        {
            if (_auth == null || !_auth.IsAuthenticated || string.IsNullOrWhiteSpace(playlistId) || string.IsNullOrWhiteSpace(videoId)) return false;
            try
            {
                Dictionary<string, object> action = new Dictionary<string, object>();
                action["action"] = "ACTION_ADD_VIDEO";
                action["addedVideoId"] = videoId.Trim();
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["playlistId"] = playlistId.Trim();
                body["actions"] = new object[] { action };
                Dictionary<string, object> root = await PostInnertubeAsync("browse/edit_playlist", body, ct).ConfigureAwait(false);
                return root != null && !_auth.IsSessionExpired;
            }
            catch { return false; }
        }

        public async Task<bool> RemoveVideoFromPlaylistAsync(string playlistId, string videoId, CancellationToken ct)
        {
            if (_auth == null || !_auth.IsAuthenticated || string.IsNullOrWhiteSpace(playlistId) || string.IsNullOrWhiteSpace(videoId)) return false;
            try
            {
                Dictionary<string, object> action = new Dictionary<string, object>();
                action["action"] = "ACTION_REMOVE_VIDEO_BY_VIDEO_ID";
                action["removedVideoId"] = videoId.Trim();
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["playlistId"] = playlistId.Trim();
                body["actions"] = new object[] { action };
                Dictionary<string, object> root = await PostInnertubeAsync("browse/edit_playlist", body, ct).ConfigureAwait(false);
                return root != null && !_auth.IsSessionExpired;
            }
            catch { return false; }
        }

        public Task<List<TrackItem>> GetPlaylistTracksAsync(string playlistId, CancellationToken ct)
        {
            return GetPlaylistTracksAsync(playlistId, ct, true);
        }

        public async Task<List<TrackItem>> GetPlaylistTracksAsync(string playlistId, CancellationToken ct, bool allowYtDlpFallback)
        {
            List<TrackItem> tracks = new List<TrackItem>();
            if (string.IsNullOrWhiteSpace(playlistId)) return tracks;

            string pid = playlistId.Trim();
            if (pid.StartsWith("RD", StringComparison.OrdinalIgnoreCase))
            {
                tracks = await GetMixAsync(string.Empty, pid, ct).ConfigureAwait(false);
                if (tracks.Count > 0) return tracks;
            }

            try
            {
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["browseId"] = pid.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ? pid : ("VL" + pid);
                Dictionary<string, object> root = await PostInnertubeAsync("browse", body, ct).ConfigureAwait(false);
                if (root != null)
                {
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                    HashSet<string> usedTokens = new HashSet<string>(StringComparer.Ordinal);
                    Dictionary<string, object> current = root;
                    for (int page = 0; page < 8 && current != null; page++)
                    {
                        ct.ThrowIfCancellationRequested();
                        int before = tracks.Count;
                        List<Dictionary<string, object>> nodes = new List<Dictionary<string, object>>();
                        FindObjectsWithKey(current, "playlistVideoRenderer", nodes);
                        for (int i = 0; i < nodes.Count; i++)
                        {
                            TrackItem item = ParsePlaylistVideoRenderer(nodes[i], pid);
                            if (item != null && !string.IsNullOrEmpty(item.VideoId) && seen.Add(item.VideoId))
                            {
                                tracks.Add(item);
                            }
                        }

                        if (tracks.Count == 0 && page == 0)
                        {
                            List<Dictionary<string, object>> panelNodes = new List<Dictionary<string, object>>();
                            FindObjectsWithKey(current, "playlistPanelVideoRenderer", panelNodes);
                            for (int i = 0; i < panelNodes.Count; i++)
                            {
                                TrackItem item = ParsePlaylistPanelVideoRenderer(panelNodes[i], pid);
                                if (item != null && !string.IsNullOrEmpty(item.VideoId) && seen.Add(item.VideoId))
                                {
                                    tracks.Add(item);
                                }
                            }
                        }

                        if (page > 0 && tracks.Count == before) break;
                        string nextToken = ExtractContinuationToken(current);
                        if (string.IsNullOrEmpty(nextToken) || !usedTokens.Add(nextToken)) break;
                        Dictionary<string, object> contBody = new Dictionary<string, object>();
                        contBody["continuation"] = nextToken;
                        current = await PostInnertubeAsync("browse", contBody, ct).ConfigureAwait(false);
                    }
                }
            }
            catch
            {
            }

            if (tracks.Count == 0 && allowYtDlpFallback)
            {
                string plUrl = "https://www.youtube.com/playlist?list=" + Uri.EscapeDataString(pid);
                tracks = await FetchPlaylistWithYtDlpAsync(plUrl, pid, ct).ConfigureAwait(false);
            }

            return tracks;
        }

        private static string ExtractContinuationToken(Dictionary<string, object> root)
        {
            if (root == null) return string.Empty;
            List<Dictionary<string, object>> contNodes = new List<Dictionary<string, object>>();
            FindObjectsWithKey(root, "continuationItemRenderer", contNodes);
            for (int i = contNodes.Count - 1; i >= 0; i--)
            {
                Dictionary<string, object> node = contNodes[i];
                Dictionary<string, object> ep = GetDict(node, "continuationEndpoint");
                Dictionary<string, object> cmd = ep != null ? GetDict(ep, "continuationCommand") : null;
                string tok = cmd != null ? GetString(cmd, "token") : string.Empty;
                if (!string.IsNullOrWhiteSpace(tok)) return tok.Trim();
            }
            return string.Empty;
        }

        public async Task<UrlResolveResult> ResolveUrlAsync(string inputUrl, CancellationToken ct)
        {
            UrlResolveResult result = new UrlResolveResult();
            if (string.IsNullOrWhiteSpace(inputUrl)) return result;

            string raw = inputUrl.Trim();
            if (SoundCloudService.LooksLikeSoundCloudUrl(raw))
            {
                List<TrackItem> scTracks = await SoundCloudService.ResolveUrlAsync(raw, ct).ConfigureAwait(false);
                result.Tracks = scTracks;
                result.StatusText = scTracks.Count > 0
                    ? string.Format("SoundCloud загружен ({0} треков)", scTracks.Count)
                    : "Не удалось загрузить ссылку SoundCloud.";
                return result;
            }
            string videoId = ExtractQueryParam(raw, "v");
            string listId = ExtractQueryParam(raw, "list");

            if (string.IsNullOrEmpty(videoId))
            {
                Match shortMatch = Regex.Match(raw, @"youtu\.be/([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase);
                if (shortMatch.Success)
                {
                    videoId = shortMatch.Groups[1].Value;
                }
                else
                {
                    Match shortsMatch = Regex.Match(raw, @"youtube\.com/(?:shorts|live)/([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase);
                    if (shortsMatch.Success)
                    {
                        videoId = shortsMatch.Groups[1].Value;
                    }
                }
            }

            if (!string.IsNullOrEmpty(listId) && listId.StartsWith("RD", StringComparison.OrdinalIgnoreCase))
            {
                result.IsMix = true;
                result.ActivePlaylistId = listId;
                result.Tracks = await GetMixAsync(videoId, listId, ct).ConfigureAwait(false);
                if (result.Tracks.Count > 0)
                {
                    if (!string.IsNullOrEmpty(videoId))
                    {
                        for (int i = 0; i < result.Tracks.Count; i++)
                        {
                            if (string.Equals(result.Tracks[i].VideoId, videoId, StringComparison.Ordinal))
                            {
                                result.StartIndex = i;
                                break;
                            }
                        }
                    }
                    result.StatusText = string.Format("Джем загружен ({0} треков)", result.Tracks.Count);
                    return result;
                }
            }

            if (!string.IsNullOrEmpty(listId))
            {
                result.IsMix = listId.StartsWith("RD", StringComparison.OrdinalIgnoreCase);
                result.ActivePlaylistId = listId;
                result.Tracks = await GetPlaylistTracksAsync(listId, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(videoId) && result.Tracks.Count > 0)
                {
                    for (int i = 0; i < result.Tracks.Count; i++)
                    {
                        if (string.Equals(result.Tracks[i].VideoId, videoId, StringComparison.Ordinal))
                        {
                            result.StartIndex = i;
                            break;
                        }
                    }
                }
                result.StatusText = string.Format("Плейлист загружен ({0} треков)", result.Tracks.Count);
                if (result.Tracks.Count > 0) return result;
            }

            if (!string.IsNullOrEmpty(videoId))
            {
                List<TrackItem> mixTracks = await GetMixAsync(videoId, "RD" + videoId, ct).ConfigureAwait(false);
                if (mixTracks.Count > 0)
                {
                    result.Tracks = mixTracks;
                    result.ActivePlaylistId = "RD" + videoId;
                    result.IsMix = true;
                    result.StartIndex = 0;
                    for (int i = 0; i < mixTracks.Count; i++)
                    {
                        if (string.Equals(mixTracks[i].VideoId, videoId, StringComparison.Ordinal))
                        {
                            result.StartIndex = i;
                            break;
                        }
                    }
                    result.StatusText = string.Format("Трек + Джем ({0} треков)", mixTracks.Count);
                    return result;
                }
            }

            // Fallback to yt-dlp --flat-playlist -J
            List<TrackItem> ytdlpTracks = await FetchPlaylistWithYtDlpAsync(raw, listId, ct).ConfigureAwait(false);
            result.Tracks = ytdlpTracks;
            result.ActivePlaylistId = listId ?? string.Empty;
            result.IsMix = !string.IsNullOrEmpty(listId) && listId.StartsWith("RD", StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(videoId) && ytdlpTracks.Count > 0)
            {
                for (int i = 0; i < ytdlpTracks.Count; i++)
                {
                    if (string.Equals(ytdlpTracks[i].VideoId, videoId, StringComparison.Ordinal))
                    {
                        result.StartIndex = i;
                        break;
                    }
                }
            }
            result.StatusText = ytdlpTracks.Count > 0
                ? string.Format("Загружено через yt-dlp ({0} треков)", ytdlpTracks.Count)
                : "Не удалось загрузить ссылку.";
            return result;
        }

        public static bool LooksLikeYouTubeUrl(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim().ToLowerInvariant();
            return s.StartsWith("http://") || s.StartsWith("https://") ||
                   s.Contains("youtube.com/") || s.Contains("youtu.be/") ||
                   s.Contains("soundcloud.com/");
        }

        public async Task PrewarmAsync()
        {
            try
            {
                await EnsureVisitorDataAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
            }
        }

        private async Task<string> EnsureVisitorDataAsync(CancellationToken ct, bool forceRefresh = false)
        {
            if (!forceRefresh && !string.IsNullOrEmpty(_visitorData) && DateTime.UtcNow < _visitorExpiresUtc)
            {
                return _visitorData;
            }

            await _visitorLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (!forceRefresh && !string.IsNullOrEmpty(_visitorData) && DateTime.UtcNow < _visitorExpiresUtc)
                {
                    return _visitorData;
                }

                Dictionary<string, object> clientObj = new Dictionary<string, object>();
                clientObj["clientName"] = "WEB";
                clientObj["clientVersion"] = ClientVersion;
                Dictionary<string, object> contextObj = new Dictionary<string, object>();
                contextObj["client"] = clientObj;
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["context"] = contextObj;

                JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
                string jsonBody = serializer.Serialize(payload);

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, "https://www.youtube.com/youtubei/v1/visitor_id?prettyPrint=false"))
                {
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                    HttpClient client = GetHttpClient();
                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        if (!resp.IsSuccessStatusCode) return string.Empty;
                        string respText = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        Dictionary<string, object> root = serializer.DeserializeObject(respText) as Dictionary<string, object>;
                        Dictionary<string, object> respCtx = GetDict(root, "responseContext");
                        string vd = GetString(respCtx, "visitorData");
                        if (!string.IsNullOrEmpty(vd))
                        {
                            _visitorData = vd;
                            _visitorExpiresUtc = DateTime.UtcNow.AddHours(3);
                        }
                        return _visitorData;
                    }
                }
            }
            catch
            {
                return _visitorData ?? string.Empty;
            }
            finally
            {
                _visitorLock.Release();
            }
        }

        private async Task<ResolvedStream> ResolveInnertubeAsync(string videoId, CancellationToken ct, List<string> log)
        {
            string vd = string.Empty;
            try
            {
                using (CancellationTokenSource vCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    vCts.CancelAfter(2500);
                    vd = await EnsureVisitorDataAsync(vCts.Token).ConfigureAwait(false);
                }
            }
            catch
            {
                ct.ThrowIfCancellationRequested();
            }

            Stopwatch totalSw = Stopwatch.StartNew();
            const int totalBudgetMs = 9500;
            const string playerEndpoint = "https://www.youtube.com/youtubei/v1/player?prettyPrint=false";

            // 1. VISIONOS 0.1 (fastest & works on bot-checked tracks with valid visitorData)
            ResolvedStream s = await TryInnertubeClientAsync(
                "VISIONOS",
                playerEndpoint,
                videoId, vd,
                "VISIONOS", "0.1", "Apple", "RealityDevice14,1", "visionOS", "1.3.21O771", 0,
                "101", VisionOsUa, false, totalSw, totalBudgetMs, ct, log).ConfigureAwait(false);
            if (s != null) return s;

            // Retry VISIONOS once with a freshly minted visitorData (recovers from HTTP 400 / stale token / TCP reset)
            string freshVd = string.Empty;
            try
            {
                using (CancellationTokenSource vCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    vCts.CancelAfter(2500);
                    freshVd = await EnsureVisitorDataAsync(vCts.Token, true).ConfigureAwait(false);
                }
            }
            catch
            {
                ct.ThrowIfCancellationRequested();
            }
            if (!string.IsNullOrEmpty(freshVd))
            {
                vd = freshVd;
            }
            s = await TryInnertubeClientAsync(
                "VISIONOS_RETRY",
                playerEndpoint,
                videoId, vd,
                "VISIONOS", "0.1", "Apple", "RealityDevice14,1", "visionOS", "1.3.21O771", 0,
                "101", VisionOsUa, false, totalSw, totalBudgetMs, ct, log).ConfigureAwait(false);
            if (s != null) return s;

            // 2. IOS 20.11.6 (fast on non-bot-checked tracks; probed for 403)
            s = await TryInnertubeClientAsync(
                "IOS",
                playerEndpoint,
                videoId, vd,
                "IOS", "20.11.6", "Apple", "iPhone16,2", "iOS", "18.3.2.22D82", 0,
                "5", IosUa, false, totalSw, totalBudgetMs, ct, log).ConfigureAwait(false);
            if (s != null) return s;

            // 3. ANDROID_VR 1.56.21 (1.65.10 returns poison-pill 403 URLs on all tracks)
            s = await TryInnertubeClientAsync(
                "ANDROID_VR",
                playerEndpoint,
                videoId, vd,
                "ANDROID_VR", "1.56.21", "Oculus", "Quest 3", "Android", "12L", 32,
                "28", AndroidVrUa, false, totalSw, totalBudgetMs, ct, log).ConfigureAwait(false);
            return s;
        }

        private async Task<ResolvedStream> TryInnertubeClientAsync(
            string tag,
            string endpointUrl,
            string videoId,
            string visitorData,
            string clientName,
            string clientVersion,
            string deviceMake,
            string deviceModel,
            string osName,
            string osVersion,
            int androidSdkVersion,
            string headerClientId,
            string clientUa,
            bool thirdPartyEmbed,
            Stopwatch totalSw,
            int totalBudgetMs,
            CancellationToken ct,
            List<string> log)
        {
            ct.ThrowIfCancellationRequested();
            int remaining = totalBudgetMs - (int)totalSw.ElapsedMilliseconds;
            if (remaining <= 200)
            {
                if (log != null) log.Add(tag + ":BudgetExceeded");
                return null;
            }
            int callTimeout = Math.Min(4000, remaining);

            try
            {
                Dictionary<string, object> clientObj = new Dictionary<string, object>();
                clientObj["clientName"] = clientName;
                clientObj["clientVersion"] = clientVersion;
                if (!string.IsNullOrEmpty(deviceMake)) clientObj["deviceMake"] = deviceMake;
                if (!string.IsNullOrEmpty(deviceModel)) clientObj["deviceModel"] = deviceModel;
                if (!string.IsNullOrEmpty(osName)) clientObj["osName"] = osName;
                if (!string.IsNullOrEmpty(osVersion)) clientObj["osVersion"] = osVersion;
                if (androidSdkVersion > 0) clientObj["androidSdkVersion"] = androidSdkVersion;
                if (!string.IsNullOrEmpty(visitorData)) clientObj["visitorData"] = visitorData;
                clientObj["hl"] = "en";
                clientObj["gl"] = "US";

                Dictionary<string, object> contextObj = new Dictionary<string, object>();
                contextObj["client"] = clientObj;
                if (thirdPartyEmbed)
                {
                    Dictionary<string, object> tp = new Dictionary<string, object>();
                    tp["embedUrl"] = "https://www.youtube.com/";
                    contextObj["thirdParty"] = tp;
                }

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["context"] = contextObj;
                payload["videoId"] = videoId;
                payload["contentCheckOk"] = true;
                payload["racyCheckOk"] = true;

                JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
                string jsonBody = serializer.Serialize(payload);

                using (CancellationTokenSource reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    reqCts.CancelAfter(callTimeout);
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpointUrl))
                    {
                        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                        req.Headers.Remove("User-Agent");
                        req.Headers.TryAddWithoutValidation("User-Agent", clientUa);
                        req.Headers.TryAddWithoutValidation("X-YouTube-Client-Name", headerClientId);
                        req.Headers.TryAddWithoutValidation("X-YouTube-Client-Version", clientVersion);
                        if (!string.IsNullOrEmpty(visitorData))
                        {
                            req.Headers.TryAddWithoutValidation("X-Goog-Visitor-Id", visitorData);
                        }

                        HttpClient client = GetHttpClient();
                        using (HttpResponseMessage resp = await client.SendAsync(req, reqCts.Token).ConfigureAwait(false))
                        {
                            if (!resp.IsSuccessStatusCode)
                            {
                                if (log != null) log.Add(string.Format("{0}:HTTP {1}", tag, (int)resp.StatusCode));
                                return null;
                            }

                            string respText = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            Dictionary<string, object> root = serializer.DeserializeObject(respText) as Dictionary<string, object>;
                            if (root == null)
                            {
                                if (log != null) log.Add(tag + ":empty-json");
                                return null;
                            }

                            Dictionary<string, object> playability = GetDict(root, "playabilityStatus");
                            string status = GetString(playability, "status");
                            if (!string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase))
                            {
                                string reason = GetString(playability, "reason");
                                if (reason.Length > 60) reason = reason.Substring(0, 60);
                                string statusTag = string.IsNullOrEmpty(status) ? "ERR" : status;
                                if (log != null)
                                {
                                    log.Add(string.IsNullOrEmpty(reason)
                                        ? string.Format("{0}:{1}", tag, statusTag)
                                        : string.Format("{0}:{1}({2})", tag, statusTag, reason));
                                }
                                return null;
                            }

                            Dictionary<string, object> streaming = GetDict(root, "streamingData");
                            if (streaming == null)
                            {
                                if (log != null) log.Add(tag + ":no-streamingData");
                                return null;
                            }

                            string bestUrl = string.Empty;
                            int bestScore = -1;
                            object adaptiveObj;
                            if (streaming.TryGetValue("adaptiveFormats", out adaptiveObj) && adaptiveObj is IList)
                            {
                                IList formats = (IList)adaptiveObj;
                                for (int i = 0; i < formats.Count; i++)
                                {
                                    Dictionary<string, object> fmt = formats[i] as Dictionary<string, object>;
                                    if (fmt == null) continue;
                                    string mime = GetString(fmt, "mimeType");
                                    if (!mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)) continue;
                                    string directUrl = GetString(fmt, "url");
                                    if (string.IsNullOrEmpty(directUrl)) continue;

                                    int bitrate = GetInt(fmt, "bitrate");
                                    int score = bitrate + (mime.IndexOf("opus", StringComparison.OrdinalIgnoreCase) >= 0 || mime.IndexOf("webm", StringComparison.OrdinalIgnoreCase) >= 0 ? 50000 : 0);
                                    if (score > bestScore)
                                    {
                                        bestScore = score;
                                        bestUrl = directUrl;
                                    }
                                }
                            }

                            if (string.IsNullOrEmpty(bestUrl))
                            {
                                string hlsUrl = GetString(streaming, "hlsManifestUrl");
                                if (!string.IsNullOrEmpty(hlsUrl)) bestUrl = hlsUrl;
                            }

                            if (string.IsNullOrEmpty(bestUrl))
                            {
                                if (log != null) log.Add(tag + ":no-direct-audio");
                                return null;
                            }

                            // Verify stream URL is actually playable (catches poison-pill 403/410 URLs before mpv opens them)
                            int probeStatus = await ProbeStreamUrlAsync(bestUrl, clientUa, ct).ConfigureAwait(false);
                            if (probeStatus == 401 || probeStatus == 403 || probeStatus == 404 || probeStatus == 410 || probeStatus == 429)
                            {
                                if (log != null) log.Add(string.Format("{0}:stream-HTTP-{1}", tag, probeStatus));
                                return null;
                            }

                            if (log != null) log.Add(tag + ":OK");
                            return new ResolvedStream
                            {
                                Url = bestUrl,
                                UserAgent = clientUa,
                                Via = tag
                            };
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested) throw;
                if (log != null) log.Add(tag + ":Timeout");
                return null;
            }
            catch (Exception ex)
            {
                if (log != null)
                {
                    string msg = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                    if (!string.IsNullOrEmpty(msg) && msg.Length > 60) msg = msg.Substring(0, 60);
                    log.Add(string.Format("{0}:{1}({2})", tag, ex.GetType().Name, msg ?? string.Empty));
                }
                return null;
            }
        }

        public bool TryGetCachedAudioUrl(string videoId, out string audioUrl)
        {
            ResolvedStream cached;
            if (TryGetCachedStream(videoId, out cached))
            {
                audioUrl = cached.Url;
                return true;
            }
            audioUrl = string.Empty;
            return false;
        }

        private bool TryGetCachedStream(string videoId, out ResolvedStream stream)
        {
            stream = null;
            if (string.IsNullOrWhiteSpace(videoId)) return false;
            string id = videoId.Trim();

            lock (_cacheSync)
            {
                CachedAudioUrl cached;
                if (_audioUrlCache.TryGetValue(id, out cached))
                {
                    if (cached != null && cached.ExpiresAtUtc > DateTime.UtcNow && !string.IsNullOrEmpty(cached.AudioUrl))
                    {
                        stream = new ResolvedStream
                        {
                            Url = cached.AudioUrl,
                            UserAgent = string.IsNullOrEmpty(cached.UserAgent) ? UserAgent : cached.UserAgent,
                            Via = string.IsNullOrEmpty(cached.Via) ? "cache" : ("cache:" + cached.Via)
                        };
                        return true;
                    }
                    _audioUrlCache.Remove(id);
                }
            }
            return false;
        }

        public void ForgetStream(string id)
        {
            if (!string.IsNullOrEmpty(id)) lock (_cacheSync) _audioUrlCache.Remove(id);
        }

        public void LogPlaybackError(string videoId, string stage, string detail)
        {
            WritePlaybackErrorLog(videoId, stage, LastAttempts, detail, null);
        }

        private void WritePlaybackErrorLog(string videoId, string stage, string attempts, string detail, ProcessOutput ytOut)
        {
            try
            {
                string dataDir = Path.Combine(_baseDir, "data");
                if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);
                string logPath = Path.Combine(dataDir, "last_playback_error.log");

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                sb.AppendLine("VideoId: " + (videoId ?? string.Empty));
                sb.AppendLine("Stage: " + (stage ?? string.Empty));
                string effProxy = ProxyForProcesses();
                sb.AppendLine("Proxy: " + (string.IsNullOrEmpty(effProxy) ? "system/none" : effProxy));
                if (!string.IsNullOrEmpty(attempts))
                {
                    sb.AppendLine("Attempts: " + attempts);
                }
                if (!string.IsNullOrEmpty(detail))
                {
                    sb.AppendLine("Detail: " + detail);
                }
                if (ytOut != null)
                {
                    sb.AppendLine("yt-dlp ExitCode: " + ytOut.ExitCode.ToString(CultureInfo.InvariantCulture));
                    string errText = (ytOut.StdErr ?? string.Empty).Trim();
                    if (errText.Length > 4000) errText = errText.Substring(0, 4000) + "...";
                    if (!string.IsNullOrEmpty(errText))
                    {
                        sb.AppendLine("yt-dlp StdErr:");
                        sb.AppendLine(errText);
                    }
                }

                string content = sb.ToString();
                if (content.Length > 4500) content = content.Substring(0, 4500);
                lock (_logSync)
                {
                    File.WriteAllText(logPath, content, new UTF8Encoding(false));
                }
            }
            catch
            {
            }
        }

        private async Task<int> ProbeStreamUrlAsync(string url, string userAgent, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(url)) return 0;
            try
            {
                using (CancellationTokenSource probeCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    probeCts.CancelAfter(2500);
                    using (HttpRequestMessage probeReq = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        probeReq.Headers.Remove("User-Agent");
                        probeReq.Headers.TryAddWithoutValidation("User-Agent", string.IsNullOrEmpty(userAgent) ? UserAgent : userAgent);
                        probeReq.Headers.TryAddWithoutValidation("Range", "bytes=0-0");
                        HttpClient client = GetHttpClient();
                        using (HttpResponseMessage resp = await client.SendAsync(probeReq, HttpCompletionOption.ResponseHeadersRead, probeCts.Token).ConfigureAwait(false))
                        {
                            return (int)resp.StatusCode;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested) throw;
                return 0;
            }
            catch
            {
                return 0;
            }
        }

        public async Task<string> ResolveAudioUrlAsync(string videoId, CancellationToken ct, bool retryPlayback = false)
        {
            ResolvedStream stream = await ResolveStreamAsync(videoId, ct, retryPlayback).ConfigureAwait(false);
            return stream != null ? stream.Url : string.Empty;
        }

        public async Task<ResolvedStream> ResolveStreamAsync(string videoId, CancellationToken ct, bool forceRefresh = false, bool preferYtDlp = false)
        {
            if (string.IsNullOrWhiteSpace(videoId)) return null;
            string id = videoId.Trim();

            ResolvedStream cachedStream;
            if (!forceRefresh && TryGetCachedStream(id, out cachedStream))
            {
                return cachedStream;
            }

            if (SoundCloudService.IsSoundCloudTrackId(id))
            {
                try
                {
                    string scUrl = await SoundCloudService.ResolveAudioUrlAsync(id, ct).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(scUrl))
                    {
                        lock (_cacheSync)
                        {
                            CachedAudioUrl entry = new CachedAudioUrl();
                            entry.AudioUrl = scUrl;
                            entry.UserAgent = UserAgent;
                            entry.Via = "soundcloud";
                            entry.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(15);
                            _audioUrlCache[id] = entry;
                        }
                        return new ResolvedStream { Url = scUrl, UserAgent = UserAgent, Via = "soundcloud" };
                    }
                    LastAttempts = "soundcloud:empty";
                    WritePlaybackErrorLog(id, "soundcloud-empty", LastAttempts, "SoundCloud вернул пустую ссылку потока", null);
                    return null;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    LastAttempts = "soundcloud:" + ex.GetType().Name;
                    WritePlaybackErrorLog(id, "soundcloud-resolve", LastAttempts, ex.Message, null);
                    throw;
                }
            }

            List<string> log = new List<string>();
            ResolvedStream resolved = null;
            ProcessOutput lastYtOut = null;

            // When retrying after an mpv playback error, try yt-dlp guest FIRST so we don't repeat a bad InnerTube stream
            if (preferYtDlp)
            {
                resolved = await ResolveViaYtDlpAsync(id, ct, log, delegate(ProcessOutput po) { lastYtOut = po; }).ConfigureAwait(false);
            }

            // 1. Fast guest InnerTube chain (VISIONOS 0.1 -> VISIONOS retry -> IOS 20.11.6 -> ANDROID_VR 1.56.21)
            if (resolved == null || string.IsNullOrEmpty(resolved.Url))
            {
                try
                {
                    resolved = await ResolveInnertubeAsync(id, ct, log).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) throw;
                }
                catch (Exception ex)
                {
                    log.Add("InnerTube:" + ex.GetType().Name);
                }
                ct.ThrowIfCancellationRequested();
            }

            // 2. Fallback to yt-dlp if InnerTube did not yield a playable direct audio URL
            if (!preferYtDlp && (resolved == null || string.IsNullOrEmpty(resolved.Url)))
            {
                resolved = await ResolveViaYtDlpAsync(id, ct, log, delegate(ProcessOutput po) { lastYtOut = po; }).ConfigureAwait(false);
            }

            LastAttempts = string.Join(" | ", log.ToArray());

            if (resolved == null || string.IsNullOrEmpty(resolved.Url))
            {
                string summary = BuildFriendlyResolveError(lastYtOut, LastAttempts);
                WritePlaybackErrorLog(id, "resolve-failed", LastAttempts, summary, lastYtOut);
                throw new InvalidOperationException(summary);
            }

            lock (_cacheSync)
            {
                CachedAudioUrl entry = new CachedAudioUrl();
                entry.AudioUrl = resolved.Url;
                entry.UserAgent = string.IsNullOrEmpty(resolved.UserAgent) ? UserAgent : resolved.UserAgent;
                entry.Via = resolved.Via;
                entry.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(15);
                _audioUrlCache[id] = entry;
            }

            return resolved;
        }

        private static ResolvedStream ParseYtDlpPrintOutput(ProcessOutput output, string via)
        {
            if (output == null || output.ExitCode != 0 || string.IsNullOrWhiteSpace(output.StdOut)) return null;
            string[] lines = output.StdOut.Replace("\r\n", "\n").Split('\n');
            string url = string.Empty;
            string ua = string.Empty;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line)) continue;
                if (string.IsNullOrEmpty(url))
                {
                    if (line.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        url = line;
                    }
                }
                else
                {
                    if (!line.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                        !line.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(line, "NA", StringComparison.OrdinalIgnoreCase))
                    {
                        ua = line;
                        break;
                    }
                }
            }
            if (string.IsNullOrEmpty(url)) return null;
            return new ResolvedStream
            {
                Url = url,
                UserAgent = string.IsNullOrEmpty(ua) ? UserAgent : ua,
                Via = via
            };
        }

        private static bool IsNetworkOrTimeoutError(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("Таймаут процесса", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Unable to connect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("getaddrinfo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("ConnectionReset", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("ConnectionRefused", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("TransportError", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsAuthOrRestrictionError(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("sign in", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("not a bot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("age", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("private", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("members", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string BuildFriendlyResolveError(ProcessOutput ytOut, string attempts)
        {
            string stderr = ytOut != null ? (ytOut.StdErr ?? string.Empty) : string.Empty;
            if (IsNetworkOrTimeoutError(stderr) ||
                (!string.IsNullOrEmpty(attempts) && attempts.IndexOf(":Timeout", StringComparison.OrdinalIgnoreCase) >= 0 && string.IsNullOrEmpty(stderr)))
            {
                return "нет соединения с YouTube (VPN/прокси?)";
            }
            if (IsAuthOrRestrictionError(stderr))
            {
                return "YouTube требует вход/проверку";
            }
            if (!string.IsNullOrWhiteSpace(stderr))
            {
                string[] lines = stderr.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string l = lines[i].Trim();
                    if (l.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                    {
                        if (l.Length > 120) l = l.Substring(0, 120).Trim() + "...";
                        return l;
                    }
                }
                string first = FirstNonEmptyLine(stderr);
                if (!string.IsNullOrEmpty(first))
                {
                    if (first.Length > 120) first = first.Substring(0, 120).Trim() + "...";
                    return first;
                }
            }
            return "yt-dlp не вернул аудиопоток";
        }

        private async Task<ResolvedStream> ResolveViaYtDlpAsync(string id, CancellationToken ct, List<string> log, Action<ProcessOutput> setLastOut)
        {
            string ytdlp = YtDlpPath;
            if (!File.Exists(ytdlp))
            {
                if (log != null) log.Add("yt-dlp:missing");
                return null;
            }

            // Attempt A: guest mode (no cookies; uses yt-dlp's working default client chain incl. visionos)
            ProcessOutput outGuest = await RunYtDlpGetUrlAsync(ytdlp, id, false, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (setLastOut != null) setLastOut(outGuest);
            ResolvedStream resolved = ParseYtDlpPrintOutput(outGuest, "yt-dlp:guest");

            if (resolved != null)
            {
                if (log != null) log.Add("yt-dlp:guest:OK");
                return resolved;
            }

            string errGuest = (outGuest.StdErr ?? string.Empty).Trim();
            if (log != null) log.Add("yt-dlp:guest:exit=" + outGuest.ExitCode.ToString(CultureInfo.InvariantCulture));

            bool isNetErr = IsNetworkOrTimeoutError(errGuest);
            bool needsAuth = !isNetErr && IsAuthOrRestrictionError(errGuest);
            bool hasCookies = _auth != null && _auth.HasAnyCookies && File.Exists(_auth.CookiesFilePath);

            // Attempt B: with cookies ONLY when guest failed specifically due to auth/bot/age/private
            if (needsAuth && hasCookies)
            {
                ProcessOutput outAuth = await RunYtDlpGetUrlAsync(ytdlp, id, true, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (setLastOut != null) setLastOut(outAuth);
                resolved = ParseYtDlpPrintOutput(outAuth, "yt-dlp:cookies");
                if (resolved != null)
                {
                    if (log != null) log.Add("yt-dlp:cookies:OK");
                    return resolved;
                }
                if (log != null) log.Add("yt-dlp:cookies:exit=" + outAuth.ExitCode.ToString(CultureInfo.InvariantCulture));
            }
            return null;
        }

        private Task<ProcessOutput> RunYtDlpGetUrlAsync(string ytdlp, string videoId, bool useCookies, CancellationToken ct)
        {
            StringBuilder args = new StringBuilder();
            args.Append("-f \"bestaudio/best\" ");
            args.Append("--no-playlist --no-warnings --force-ipv4 --socket-timeout 8 --retries 1 --extractor-retries 1 ");
            args.Append("--print \"%(url)s\" --print \"%(http_headers.User-Agent)s\" ");
            if (useCookies && _auth != null && _auth.HasAnyCookies && File.Exists(_auth.CookiesFilePath))
            {
                args.Append("--cookies \"");
                args.Append(_auth.CookiesFilePath);
                args.Append("\" ");
            }
            string effProxy = ProxyForProcesses();
            if (!string.IsNullOrEmpty(effProxy))
            {
                args.Append("--proxy \"");
                args.Append(effProxy);
                args.Append("\" ");
            }
            args.Append("\"https://www.youtube.com/watch?v=");
            args.Append(videoId);
            args.Append("\"");

            return RunProcessCaptureAsync(ytdlp, args.ToString(), ct, 15000);
        }

        private int _prefetchBusy;

        public void PrefetchAudioUrlAsync(string videoId)
        {
            if (string.IsNullOrWhiteSpace(videoId)) return;
            string id = videoId.Trim();
            lock (_cacheSync)
            {
                CachedAudioUrl cached;
                if (_audioUrlCache.TryGetValue(id, out cached) && cached.ExpiresAtUtc > DateTime.UtcNow)
                {
                    return;
                }
            }

            // Speculative loads must never launch extra yt-dlp processes.
            if (SoundCloudService.IsSoundCloudTrackId(id) || Interlocked.Exchange(ref _prefetchBusy, 1) != 0) return;
            Task.Run(async delegate
            {
                try
                {
                    using (var budget = new CancellationTokenSource(6000))
                    {
                        ResolvedStream stream = await ResolveInnertubeAsync(id, budget.Token, null).ConfigureAwait(false);
                        if (stream != null && !string.IsNullOrEmpty(stream.Url))
                        {
                            lock (_cacheSync)
                            {
                                if (!_audioUrlCache.ContainsKey(id))
                                {
                                    _audioUrlCache[id] = new CachedAudioUrl
                                    {
                                        AudioUrl = stream.Url,
                                        UserAgent = string.IsNullOrEmpty(stream.UserAgent) ? UserAgent : stream.UserAgent,
                                        Via = stream.Via,
                                        ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
                                    };
                                }
                            }
                        }
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _prefetchBusy, 0); }
            });
        }

        public async Task<int> UpdateYtDlpAsync(Action<string> onLog, CancellationToken ct)
        {
            string ytdlp = YtDlpPath;
            if (!File.Exists(ytdlp))
            {
                if (onLog != null) onLog("Файл bin\\yt-dlp.exe не найден.");
                return -1;
            }

            ProcessOutput output = await RunProcessCaptureAsync(ytdlp, "-U", ct, 60000).ConfigureAwait(false);
            if (onLog != null)
            {
                string combined = (output.StdOut + "\n" + output.StdErr).Trim();
                onLog(string.IsNullOrEmpty(combined) ? string.Format("Код выхода: {0}", output.ExitCode) : combined);
            }
            return output.ExitCode;
        }

        private async Task<List<TrackItem>> FetchPlaylistWithYtDlpAsync(string url, string playlistId, CancellationToken ct)
        {
            List<TrackItem> tracks = new List<TrackItem>();
            string ytdlp = YtDlpPath;
            if (!File.Exists(ytdlp) || string.IsNullOrWhiteSpace(url)) return tracks;

            bool hasCookies = _auth != null && _auth.HasAnyCookies && File.Exists(_auth.CookiesFilePath);
            string effProxy = ProxyForProcesses();

            Func<bool, string> buildArgs = delegate(bool withCookies)
            {
                StringBuilder args = new StringBuilder();
                args.Append("--flat-playlist --dump-single-json --no-warnings --force-ipv4 --no-check-certificates ");
                if (withCookies && hasCookies)
                {
                    args.Append("--cookies \"");
                    args.Append(_auth.CookiesFilePath);
                    args.Append("\" ");
                }
                if (!string.IsNullOrEmpty(effProxy))
                {
                    args.Append("--proxy \"");
                    args.Append(effProxy);
                    args.Append("\" ");
                }
                args.Append("\"");
                args.Append(url);
                args.Append("\"");
                return args.ToString();
            };

            try
            {
                ProcessOutput output = await RunProcessCaptureAsync(ytdlp, buildArgs(hasCookies), ct, 30000).ConfigureAwait(false);
                if (hasCookies && (output.ExitCode != 0 || string.IsNullOrWhiteSpace(output.StdOut)))
                {
                    ct.ThrowIfCancellationRequested();
                    output = await RunProcessCaptureAsync(ytdlp, buildArgs(false), ct, 30000).ConfigureAwait(false);
                }
                if (output.ExitCode != 0 || string.IsNullOrWhiteSpace(output.StdOut)) return tracks;

                JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
                Dictionary<string, object> root = serializer.DeserializeObject(output.StdOut) as Dictionary<string, object>;
                if (root == null) return tracks;

                object entriesObj;
                if (root.TryGetValue("entries", out entriesObj) && entriesObj is IList)
                {
                    IList entries = (IList)entriesObj;
                    for (int i = 0; i < entries.Count; i++)
                    {
                        Dictionary<string, object> entry = entries[i] as Dictionary<string, object>;
                        if (entry == null) continue;
                        string vid = GetString(entry, "id");
                        if (string.IsNullOrEmpty(vid)) continue;
                        TrackItem item = new TrackItem();
                        item.VideoId = vid;
                        item.Title = GetString(entry, "title");
                        if (string.IsNullOrEmpty(item.Title)) item.Title = vid;
                        item.Author = GetString(entry, "uploader");
                        if (string.IsNullOrEmpty(item.Author)) item.Author = GetString(entry, "channel");
                        int dur = GetInt(entry, "duration");
                        item.DurationSeconds = dur;
                        item.DurationText = dur > 0 ? FormatSeconds(dur) : string.Empty;
                        item.PlaylistId = playlistId ?? string.Empty;
                        tracks.Add(item);
                    }
                }
                else
                {
                    string singleId = GetString(root, "id");
                    if (!string.IsNullOrEmpty(singleId))
                    {
                        TrackItem single = new TrackItem();
                        single.VideoId = singleId;
                        single.Title = GetString(root, "title");
                        single.Author = GetString(root, "uploader");
                        int dur = GetInt(root, "duration");
                        single.DurationSeconds = dur;
                        single.DurationText = dur > 0 ? FormatSeconds(dur) : string.Empty;
                        tracks.Add(single);
                    }
                }
            }
            catch
            {
            }

            return tracks;
        }

        private Task<Dictionary<string, object>> PostInnertubeAsync(string endpoint, Dictionary<string, object> extraBody, CancellationToken ct)
        {
            return PostInnertubeInternalAsync(endpoint, extraBody, true, true, ct);
        }

        private async Task<Dictionary<string, object>> PostInnertubeInternalAsync(string endpoint, Dictionary<string, object> extraBody, bool allowSilentRefresh, bool allowAuth, CancellationToken ct)
        {
            string url = "https://www.youtube.com/youtubei/v1/" + endpoint + "?prettyPrint=false";

            Dictionary<string, object> clientObj = new Dictionary<string, object>();
            clientObj["clientName"] = "WEB";
            clientObj["clientVersion"] = ClientVersion;
            clientObj["hl"] = "ru";
            clientObj["gl"] = "RU";
            clientObj["utcOffsetMinutes"] = 180;

            Dictionary<string, object> contextObj = new Dictionary<string, object>();
            contextObj["client"] = clientObj;

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["context"] = contextObj;
            if (extraBody != null)
            {
                foreach (KeyValuePair<string, object> kv in extraBody)
                {
                    payload[kv.Key] = kv.Value;
                }
            }

            JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
            string jsonBody = serializer.Serialize(payload);
            Dictionary<string, object> root = null;
            bool needSilentRetry = false;
            bool needGuestRetry = false;
            bool appliedAuth = allowAuth && _auth != null && _auth.HasAnyCookies;

            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                    req.Headers.TryAddWithoutValidation("X-YouTube-Client-Name", "1");
                    req.Headers.TryAddWithoutValidation("X-YouTube-Client-Version", ClientVersion);
                    if (appliedAuth)
                    {
                        _auth.ApplyAuthHeaders(req);
                    }

                    HttpClient client = GetHttpClient();
                    using (HttpResponseMessage resp = await client.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        if (appliedAuth)
                        {
                            _auth.UpdateCookiesFromResponse(resp);
                        }
                        string respText = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            throw new HttpRequestException(string.Format("YouTube HTTP {0}", (int)resp.StatusCode));
                        }
                        root = serializer.DeserializeObject(respText) as Dictionary<string, object>;
                        if (appliedAuth && root != null && _auth != null && _auth.IsAuthenticated)
                        {
                            string loggedInFlag = CheckLoggedInFlag(root);
                            if (string.Equals(loggedInFlag, "0", StringComparison.Ordinal))
                            {
                                if (allowSilentRefresh)
                                {
                                    needSilentRetry = true;
                                }
                                else
                                {
                                    _auth.MarkSessionExpired(true);
                                }
                            }
                            else if (string.Equals(loggedInFlag, "1", StringComparison.Ordinal))
                            {
                                _auth.MarkSessionExpired(false);
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                if (appliedAuth)
                {
                    needGuestRetry = true;
                }
                else
                {
                    throw;
                }
            }

            if (needGuestRetry)
            {
                return await PostInnertubeInternalAsync(endpoint, extraBody, false, false, ct).ConfigureAwait(false);
            }

            if (needSilentRetry)
            {
                bool refreshed = await ChromeLoginHelper.TrySilentRefreshAsync(_baseDir, _auth, ct).ConfigureAwait(false);
                if (refreshed)
                {
                    return await PostInnertubeInternalAsync(endpoint, extraBody, false, true, ct).ConfigureAwait(false);
                }
                // Неудача обновления сама по себе не подтверждает истечение сессии.
                ct.ThrowIfCancellationRequested();
                return null;
            }

            return root;
        }

        private static string CheckLoggedInFlag(Dictionary<string, object> root)
        {
            if (root == null) return string.Empty;
            Dictionary<string, object> respCtx = GetDict(root, "responseContext");
            if (respCtx == null) return string.Empty;
            object stpObj;
            if (!respCtx.TryGetValue("serviceTrackingParams", out stpObj) || !(stpObj is IList)) return string.Empty;

            IList services = (IList)stpObj;
            for (int i = 0; i < services.Count; i++)
            {
                Dictionary<string, object> svc = services[i] as Dictionary<string, object>;
                if (svc == null) continue;
                object paramsObj;
                if (!svc.TryGetValue("params", out paramsObj) || !(paramsObj is IList)) continue;
                IList prms = (IList)paramsObj;
                for (int j = 0; j < prms.Count; j++)
                {
                    Dictionary<string, object> p = prms[j] as Dictionary<string, object>;
                    if (p == null) continue;
                    if (string.Equals(GetString(p, "key"), "logged_in", StringComparison.Ordinal))
                    {
                        return GetString(p, "value");
                    }
                }
            }
            return string.Empty;
        }

        private static List<TrackItem> ParsePlaylistPanelTracks(Dictionary<string, object> root, string playlistId)
        {
            List<TrackItem> list = new List<TrackItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<Dictionary<string, object>> nodes = new List<Dictionary<string, object>>();
            FindObjectsWithKey(root, "playlistPanelVideoRenderer", nodes);
            for (int i = 0; i < nodes.Count; i++)
            {
                TrackItem item = ParsePlaylistPanelVideoRenderer(nodes[i], playlistId);
                if (item != null && !string.IsNullOrEmpty(item.VideoId) && seen.Add(item.VideoId))
                {
                    item.IsMixTrack = true;
                    list.Add(item);
                }
            }
            return list;
        }

        private static TrackItem ParseVideoRenderer(Dictionary<string, object> node)
        {
            if (node == null) return null;
            string videoId = GetString(node, "videoId");
            if (string.IsNullOrEmpty(videoId)) return null;

            TrackItem item = new TrackItem();
            item.VideoId = videoId;
            item.Title = ExtractText(GetDict(node, "title"));
            item.Author = ExtractText(GetDict(node, "ownerText"));
            if (string.IsNullOrEmpty(item.Author))
            {
                item.Author = ExtractText(GetDict(node, "longBylineText"));
            }
            if (string.IsNullOrEmpty(item.Author))
            {
                item.Author = ExtractText(GetDict(node, "shortBylineText"));
            }
            item.DurationText = ExtractText(GetDict(node, "lengthText"));
            item.DurationSeconds = ParseDurationText(item.DurationText);

            if (string.IsNullOrEmpty(item.Title)) item.Title = videoId;
            if (string.IsNullOrEmpty(item.Author)) item.Author = "YouTube";
            return item;
        }

        private static TrackItem ParsePlaylistPanelVideoRenderer(Dictionary<string, object> node, string playlistId)
        {
            if (node == null) return null;
            string videoId = GetString(node, "videoId");
            if (string.IsNullOrEmpty(videoId)) return null;

            TrackItem item = new TrackItem();
            item.VideoId = videoId;
            item.PlaylistId = playlistId ?? string.Empty;
            item.IsMixTrack = true;
            item.Title = ExtractText(GetDict(node, "title"));
            item.Author = ExtractText(GetDict(node, "shortBylineText"));
            if (string.IsNullOrEmpty(item.Author))
            {
                item.Author = ExtractText(GetDict(node, "longBylineText"));
            }
            item.DurationText = ExtractText(GetDict(node, "lengthText"));
            item.DurationSeconds = ParseDurationText(item.DurationText);

            if (string.IsNullOrEmpty(item.Title)) item.Title = videoId;
            if (string.IsNullOrEmpty(item.Author)) item.Author = "YouTube";
            return item;
        }

        private static TrackItem ParsePlaylistVideoRenderer(Dictionary<string, object> node, string playlistId)
        {
            if (node == null) return null;
            string videoId = GetString(node, "videoId");
            if (string.IsNullOrEmpty(videoId)) return null;

            TrackItem item = new TrackItem();
            item.VideoId = videoId;
            item.PlaylistId = playlistId ?? string.Empty;
            item.Title = ExtractText(GetDict(node, "title"));
            item.Author = ExtractText(GetDict(node, "shortBylineText"));
            item.DurationText = ExtractText(GetDict(node, "lengthText"));
            item.DurationSeconds = ParseDurationText(item.DurationText);

            if (string.IsNullOrEmpty(item.Title)) item.Title = videoId;
            if (string.IsNullOrEmpty(item.Author)) item.Author = "YouTube";
            return item;
        }

        private static void ExtractMixesAndPlaylists(Dictionary<string, object> root, List<MixCard> target, HashSet<string> seenIds, string defaultCategory, bool onlyMixesWhenLockup)
        {
            // 1. radioRenderer (Classic YouTube Mixes)
            List<Dictionary<string, object>> radios = new List<Dictionary<string, object>>();
            FindObjectsWithKey(root, "radioRenderer", radios);
            for (int i = 0; i < radios.Count; i++)
            {
                Dictionary<string, object> r = radios[i];
                string pid = GetString(r, "playlistId");
                if (string.IsNullOrEmpty(pid) || !seenIds.Add(pid)) continue;

                MixCard card = new MixCard();
                card.Id = pid;
                card.PlaylistId = pid;
                card.Title = ExtractText(GetDict(r, "title"));
                card.Subtitle = ExtractText(GetDict(r, "longBylineText"));
                if (string.IsNullOrEmpty(card.Subtitle)) card.Subtitle = "Джем YouTube";
                card.SeedVideoId = ExtractWatchEndpointVideoId(r);
                card.Category = pid.StartsWith("RD", StringComparison.OrdinalIgnoreCase) ? defaultCategory : "playlist";
                if (!string.IsNullOrEmpty(card.Title))
                {
                    target.Add(card);
                }
            }

            // 2. lockupViewModel (Modern YouTube 2024-2026 Mixes & Playlists)
            List<Dictionary<string, object>> lockups = new List<Dictionary<string, object>>();
            FindObjectsWithKey(root, "lockupViewModel", lockups);
            for (int i = 0; i < lockups.Count; i++)
            {
                Dictionary<string, object> l = lockups[i];
                string contentId = GetString(l, "contentId");
                string contentType = GetString(l, "contentType");
                if (string.IsNullOrEmpty(contentId)) continue;

                bool isMix = contentId.StartsWith("RD", StringComparison.OrdinalIgnoreCase);
                bool isPlaylist = contentType.IndexOf("PLAYLIST", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  contentId.StartsWith("PL", StringComparison.OrdinalIgnoreCase) ||
                                  contentId.StartsWith("OL", StringComparison.OrdinalIgnoreCase) ||
                                  isMix;
                if (!isPlaylist) continue;
                if (onlyMixesWhenLockup && !isMix) continue;
                if (!seenIds.Add(contentId)) continue;

                string title = ExtractLockupTitle(l);
                if (string.IsNullOrEmpty(title)) continue;

                MixCard card = new MixCard();
                card.Id = contentId;
                card.PlaylistId = contentId;
                card.Title = title;
                card.Subtitle = ExtractLockupSubtitle(l);
                if (string.IsNullOrEmpty(card.Subtitle))
                {
                    card.Subtitle = isMix ? "Персональный джем" : "Плейлист YouTube";
                }
                card.SeedVideoId = ExtractWatchEndpointVideoId(l);
                card.Category = isMix ? defaultCategory : "playlist";
                target.Add(card);
            }

            if (onlyMixesWhenLockup) return;

            // 3. playlistRenderer & gridPlaylistRenderer
            string[] plKeys = new string[] { "playlistRenderer", "gridPlaylistRenderer" };
            for (int k = 0; k < plKeys.Length; k++)
            {
                List<Dictionary<string, object>> pls = new List<Dictionary<string, object>>();
                FindObjectsWithKey(root, plKeys[k], pls);
                for (int i = 0; i < pls.Count; i++)
                {
                    Dictionary<string, object> p = pls[i];
                    string pid = GetString(p, "playlistId");
                    if (string.IsNullOrEmpty(pid) || !seenIds.Add(pid)) continue;
                    string title = ExtractText(GetDict(p, "title"));
                    if (string.IsNullOrEmpty(title)) continue;

                    MixCard card = new MixCard();
                    card.Id = pid;
                    card.PlaylistId = pid;
                    card.Title = title;
                    string countText = ExtractText(GetDict(p, "videoCountShortText"));
                    if (string.IsNullOrEmpty(countText)) countText = ExtractText(GetDict(p, "videoCountText"));
                    card.Subtitle = string.IsNullOrEmpty(countText) ? "Плейлист YouTube" : (countText + " видео");
                    card.Category = "playlist";
                    target.Add(card);
                }
            }
        }

        private static string ExtractLockupTitle(Dictionary<string, object> lockup)
        {
            Dictionary<string, object> metadata = GetDict(lockup, "metadata");
            Dictionary<string, object> metaVm = GetDict(metadata, "lockupMetadataViewModel");
            if (metaVm == null) metaVm = lockup;
            Dictionary<string, object> titleObj = GetDict(metaVm, "title");
            if (titleObj != null)
            {
                string c = GetString(titleObj, "content");
                if (!string.IsNullOrEmpty(c)) return c;
                string t = ExtractText(titleObj);
                if (!string.IsNullOrEmpty(t)) return t;
            }
            return string.Empty;
        }

        private static string ExtractLockupSubtitle(Dictionary<string, object> lockup)
        {
            List<Dictionary<string, object>> textRows = new List<Dictionary<string, object>>();
            FindObjectsWithKey(lockup, "metadataParts", textRows);
            for (int i = 0; i < textRows.Count; i++)
            {
                object partsObj;
                if (textRows[i].TryGetValue("metadataParts", out partsObj) && partsObj is IList)
                {
                    IList arr = (IList)partsObj;
                    List<string> parts = new List<string>();
                    for (int j = 0; j < arr.Count; j++)
                    {
                        Dictionary<string, object> partDict = arr[j] as Dictionary<string, object>;
                        Dictionary<string, object> textDict = GetDict(partDict, "text");
                        if (textDict != null)
                        {
                            string s = GetString(textDict, "content");
                            if (!string.IsNullOrEmpty(s)) parts.Add(s);
                        }
                    }
                    if (parts.Count > 0) return string.Join(" • ", parts.ToArray());
                }
            }
            return string.Empty;
        }

        private static string ExtractWatchEndpointVideoId(Dictionary<string, object> node)
        {
            List<Dictionary<string, object>> eps = new List<Dictionary<string, object>>();
            FindObjectsWithKey(node, "watchEndpoint", eps);
            for (int i = 0; i < eps.Count; i++)
            {
                string vid = GetString(eps[i], "videoId");
                if (!string.IsNullOrEmpty(vid)) return vid;
            }
            return string.Empty;
        }

        private static void FindObjectsWithKey(object node, string targetKey, List<Dictionary<string, object>> results)
        {
            if (node == null) return;

            Dictionary<string, object> dict = node as Dictionary<string, object>;
            if (dict != null)
            {
                object childVal;
                if (dict.TryGetValue(targetKey, out childVal))
                {
                    Dictionary<string, object> childDict = childVal as Dictionary<string, object>;
                    if (childDict != null)
                    {
                        results.Add(childDict);
                    }
                    else
                    {
                        results.Add(dict);
                    }
                }
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    FindObjectsWithKey(kv.Value, targetKey, results);
                }
                return;
            }

            IList list = node as IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    FindObjectsWithKey(list[i], targetKey, results);
                }
            }
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (dict.TryGetValue(key, out val))
            {
                return val as Dictionary<string, object>;
            }
            return null;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return string.Empty;
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;
            }
            return string.Empty;
        }

        private static int GetInt(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return 0;
            object val;
            if (dict.TryGetValue(key, out val) && val != null)
            {
                int parsed;
                double d;
                if (val is int) return (int)val;
                if (double.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out d))
                {
                    return (int)Math.Round(d);
                }
                if (int.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out parsed))
                {
                    return parsed;
                }
            }
            return 0;
        }

        private static string ExtractText(Dictionary<string, object> textNode)
        {
            if (textNode == null) return string.Empty;
            string simple = GetString(textNode, "simpleText");
            if (!string.IsNullOrEmpty(simple)) return simple;

            string content = GetString(textNode, "content");
            if (!string.IsNullOrEmpty(content)) return content;

            object runsObj;
            if (textNode.TryGetValue("runs", out runsObj) && runsObj is IList)
            {
                IList runs = (IList)runsObj;
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < runs.Count; i++)
                {
                    Dictionary<string, object> run = runs[i] as Dictionary<string, object>;
                    if (run != null)
                    {
                        sb.Append(GetString(run, "text"));
                    }
                }
                return sb.ToString();
            }
            return string.Empty;
        }

        public static List<TrackItem> ParseSearchJsonForTest(string json)
        {
            JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
            Dictionary<string, object> root = serializer.DeserializeObject(json) as Dictionary<string, object>;
            List<TrackItem> tracks = new List<TrackItem>();
            if (root == null) return tracks;

            List<Dictionary<string, object>> videoNodes = new List<Dictionary<string, object>>();
            FindObjectsWithKey(root, "videoRenderer", videoNodes);
            for (int i = 0; i < videoNodes.Count; i++)
            {
                TrackItem item = ParseVideoRenderer(videoNodes[i]);
                if (item != null) tracks.Add(item);
            }
            List<Dictionary<string, object>> panelNodes = new List<Dictionary<string, object>>();
            FindObjectsWithKey(root, "playlistPanelVideoRenderer", panelNodes);
            for (int i = 0; i < panelNodes.Count; i++)
            {
                TrackItem item = ParsePlaylistPanelVideoRenderer(panelNodes[i], "RDTEST");
                if (item != null) tracks.Add(item);
            }
            return tracks;
        }

        public static int ParseDurationText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            string[] parts = text.Trim().Split(':');
            if (parts.Length == 2)
            {
                int m, s;
                if (int.TryParse(parts[0], out m) && int.TryParse(parts[1], out s))
                {
                    return m * 60 + s;
                }
            }
            else if (parts.Length == 3)
            {
                int h, m, s;
                if (int.TryParse(parts[0], out h) && int.TryParse(parts[1], out m) && int.TryParse(parts[2], out s))
                {
                    return h * 3600 + m * 60 + s;
                }
            }
            return 0;
        }

        public static string GetDownloadsFolder()
        {
            string music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (string.IsNullOrWhiteSpace(music))
            {
                music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FrostEyePlayer");
            }
            string dir = Path.Combine(music, "FrostEye");
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch
            {
            }
            return dir;
        }

        public static bool IsSupportedAudioFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return false;
            string lower = ext.ToLowerInvariant();
            return lower == ".mp3" || lower == ".m4a" || lower == ".webm" || lower == ".opus" ||
                   lower == ".ogg" || lower == ".flac" || lower == ".wav" || lower == ".aac";
        }

        public static TrackItem CreateLocalTrack(string filePath)
        {
            TrackItem item = new TrackItem();
            if (string.IsNullOrWhiteSpace(filePath)) return item;

            string rawName = Path.GetFileNameWithoutExtension(filePath) ?? string.Empty;
            string cleanName = Regex.Replace(rawName, @"\s*\[(?:[A-Za-z0-9_-]{11}|sc_\d+)\]\s*$", string.Empty).Trim();
            if (string.IsNullOrEmpty(cleanName)) cleanName = rawName;

            string title = cleanName;
            string author = "Локальный файл";

            int dashIdx = cleanName.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIdx <= 0) dashIdx = cleanName.IndexOf(" — ", StringComparison.Ordinal);
            if (dashIdx > 0 && dashIdx < cleanName.Length - 3)
            {
                string left = cleanName.Substring(0, dashIdx).Trim();
                string right = cleanName.Substring(dashIdx + 3).Trim();
                if (!string.IsNullOrEmpty(left) && !string.IsNullOrEmpty(right))
                {
                    author = left;
                    title = right;
                }
            }

            Match idMatch = Regex.Match(rawName, @"\[([A-Za-z0-9_-]{11})\]\s*$");
            if (idMatch.Success && idMatch.Groups.Count >= 2)
            {
                item.VideoId = idMatch.Groups[1].Value;
            }

            item.Title = title;
            item.Author = author;
            item.LocalPath = filePath;
            Match sc = Regex.Match(rawName, @"\[sc_(\d+)\]\s*$");
            if (sc.Success) item.VideoId = "sc:" + sc.Groups[1].Value;
            item.DurationText = "Офлайн";
            item.DurationSeconds = 0;
            return item;
        }

        public static List<TrackItem> ScanOfflineFolder()
        {
            List<TrackItem> list = new List<TrackItem>();
            string dir = GetDownloadsFolder();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;

            try
            {
                string[] files = Directory.GetFiles(dir);
                Array.Sort(files, delegate(string a, string b)
                {
                    try
                    {
                        return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                    }
                    catch
                    {
                        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    }
                });

                for (int i = 0; i < files.Length; i++)
                {
                    string f = files[i];
                    if (IsSupportedAudioFile(f))
                    {
                        list.Add(CreateLocalTrack(f));
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Track";
            string s = name.Trim();
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++)
            {
                s = s.Replace(bad[i], '_');
            }
            s = Regex.Replace(s, @"\s+", " ").Trim();
            if (s.Length > 90) s = s.Substring(0, 90).Trim();
            return string.IsNullOrEmpty(s) ? "Track" : s;
        }

        public async Task<string> DownloadAudioAsync(TrackItem track, CancellationToken ct)
        {
            if (track == null || string.IsNullOrWhiteSpace(track.VideoId))
            {
                throw new ArgumentException("У трека нет VideoId для скачивания.");
            }

            string ytdlp = YtDlpPath;
            if (string.IsNullOrEmpty(ytdlp) || !File.Exists(ytdlp))
            {
                throw new FileNotFoundException("yt-dlp.exe не найден в папке bin.", ytdlp ?? string.Empty);
            }

            string id = track.VideoId.Trim().Replace("sc:", "sc_");
            string target = track.SourceUrl;
            Uri uri;
            if (track.IsSoundCloud() && (!Uri.TryCreate(target, UriKind.Absolute, out uri) ||
                uri.Scheme != "https" || !(uri.Host == "soundcloud.com" || uri.Host.EndsWith(".soundcloud.com", StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Некорректная ссылка SoundCloud.");
            target = track.IsSoundCloud() ? new Uri(target).AbsoluteUri : "https://www.youtube.com/watch?v=" + Uri.EscapeDataString(id);
            string dir = GetDownloadsFolder();

            // Return already downloaded file if present
            try
            {
                string[] existing = Directory.GetFiles(dir, "*[" + id + "].*");
                for (int i = 0; i < existing.Length; i++)
                {
                    if (IsSupportedAudioFile(existing[i]))
                    {
                        track.LocalPath = existing[i];
                        return existing[i];
                    }
                }
            }
            catch
            {
            }

            string baseName = SanitizeFileName(string.IsNullOrEmpty(track.Author)
                ? track.Title
                : string.Format("{0} - {1}", track.Author, track.Title));
            string outTemplate = Path.Combine(dir, string.Format("{0} [{1}].%(ext)s", baseName, id));

            bool useCookies = _auth != null && _auth.HasAnyCookies && File.Exists(_auth.CookiesFilePath);
            ProcessOutput output = await RunYtDlpDownloadAsync(ytdlp, target, outTemplate, false, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            if (output.ExitCode != 0 && useCookies && track.IsYouTube())
            {
                ProcessOutput cookieOutput = await RunYtDlpDownloadAsync(ytdlp, target, outTemplate, true, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (cookieOutput.ExitCode == 0) output = cookieOutput;
            }

            if (output.ExitCode != 0)
            {
                string err = string.IsNullOrWhiteSpace(output.StdErr) ? "Не удалось скачать трек." : output.StdErr.Trim();
                throw new InvalidOperationException(err);
            }

            string[] downloaded = Directory.GetFiles(dir, "*[" + id + "].*");
            for (int i = 0; i < downloaded.Length; i++)
            {
                if (IsSupportedAudioFile(downloaded[i]))
                {
                    track.LocalPath = downloaded[i];
                    return downloaded[i];
                }
            }

            throw new FileNotFoundException("Скачанный файл не найден в " + dir);
        }

        private Task<ProcessOutput> RunYtDlpDownloadAsync(string ytdlp, string videoId, string outputTemplate, bool useCookies, CancellationToken ct)
        {
            StringBuilder args = new StringBuilder();
            args.Append("-f \"bestaudio[ext=m4a]/bestaudio[ext=webm]/bestaudio/best\" ");
            args.Append("--no-playlist --no-warnings --force-ipv4 --no-check-certificates ");
            if (useCookies && _auth != null && _auth.HasAnyCookies && File.Exists(_auth.CookiesFilePath))
            {
                args.Append("--cookies \"");
                args.Append(_auth.CookiesFilePath);
                args.Append("\" ");
            }
            string effProxy = ProxyForProcesses();
            if (!string.IsNullOrEmpty(effProxy))
            {
                args.Append("--proxy \"");
                args.Append(effProxy);
                args.Append("\" ");
            }
            args.Append("-o \"");
            args.Append(outputTemplate);
            args.Append("\" ");
            args.Append("\"");
            args.Append(videoId);
            args.Append("\"");

            return RunProcessCaptureAsync(ytdlp, args.ToString(), ct, 120000);
        }

        public static string FormatSeconds(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int h = totalSeconds / 3600;
            int m = (totalSeconds % 3600) / 60;
            int s = totalSeconds % 60;
            if (h > 0)
            {
                return string.Format("{0}:{1:D2}:{2:D2}", h, m, s);
            }
            return string.Format("{0}:{1:D2}", m, s);
        }

        private static string ExtractQueryParam(string url, string paramName)
        {
            if (string.IsNullOrEmpty(url)) return string.Empty;
            Match m = Regex.Match(url, @"[?&]" + Regex.Escape(paramName) + @"=([^&#\s]+)", RegexOptions.IgnoreCase);
            if (m.Success && m.Groups.Count >= 2)
            {
                return Uri.UnescapeDataString(m.Groups[1].Value);
            }
            return string.Empty;
        }

        private static string FirstNonEmptyLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (!string.IsNullOrEmpty(line)) return line;
            }
            return string.Empty;
        }

        private class ProcessOutput
        {
            public int ExitCode;
            public string StdOut;
            public string StdErr;
        }

        private static Task<ProcessOutput> RunProcessCaptureAsync(string fileName, string arguments, CancellationToken ct, int timeoutMs)
        {
            return Task.Run(delegate
            {
                ProcessOutput res = new ProcessOutput();
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                using (Process proc = new Process())
                {
                    proc.StartInfo = psi;
                    StringBuilder outSb = new StringBuilder();
                    StringBuilder errSb = new StringBuilder();

                    proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) outSb.AppendLine(e.Data);
                    };
                    proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) errSb.AppendLine(e.Data);
                    };

                    proc.Start();
                    ChildProcessJob.Attach(proc);
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    int waited = 0;
                    const int step = 100;
                    while (!proc.HasExited)
                    {
                        if (ct.IsCancellationRequested || waited >= timeoutMs)
                        {
                            try { proc.Kill(); } catch { }
                            res.ExitCode = -1;
                            res.StdOut = outSb.ToString();
                            res.StdErr = ct.IsCancellationRequested ? "Отменено" : "Таймаут процесса";
                            return res;
                        }
                        Thread.Sleep(step);
                        waited += step;
                    }

                    proc.WaitForExit(1000);
                    res.ExitCode = proc.ExitCode;
                    res.StdOut = outSb.ToString();
                    res.StdErr = errSb.ToString();
                    return res;
                }
            });
        }

        public void Dispose()
        {
            lock (_httpSync)
            {
                if (_httpClient != null)
                {
                    try { _httpClient.Dispose(); } catch { }
                    _httpClient = null;
                }
            }
            try { _visitorLock.Dispose(); } catch { }
        }
    }
}
