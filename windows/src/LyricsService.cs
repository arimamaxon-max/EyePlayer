using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FrostEyePlayer
{
    public class LyricLine
    {
        public double TimeSeconds { get; set; }
        public string Text { get; set; }

        public LyricLine()
        {
            TimeSeconds = -1;
            Text = string.Empty;
        }
    }

    public class LyricsResult
    {
        public bool Found { get; set; }
        public bool IsSynced { get; set; }
        public string Source { get; set; }
        public List<LyricLine> Lines { get; set; }

        public LyricsResult()
        {
            Found = false;
            IsSynced = false;
            Source = string.Empty;
            Lines = new List<LyricLine>();
        }
    }

    public class LyricsService : IDisposable
    {
        private static readonly Regex NoiseBracketsRx = new Regex(
            @"\s*[\(\[](?:official\s*(?:music\s*)?video|official\s*audio|lyric\s*video|lyrics?|audio|hd|4k|hq|mv|m/v|feat\.?[^\)\]]*|ft\.?[^\)\]]*|prod\.?[^\)\]]*|slowed[^\)\]]*|reverb[^\)\]]*|bass\s*boosted[^\)\]]*)[\)\]]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex FeatTailRx = new Regex(
            @"\s+(?:feat\.?|ft\.?|featuring)\s+.*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LrcTagRx = new Regex(
            @"\[(\d{1,3}):(\d{1,2})(?:[\.:](\d{1,3}))?\]",
            RegexOptions.Compiled);

        private static readonly Regex MetaLineRx = new Regex(
            @"^\[[a-zA-Z]+:.*\]$",
            RegexOptions.Compiled);

        private readonly HttpClient _http;
        private readonly object _cacheSync = new object();
        private readonly Dictionary<string, LyricsResult> _cache = new Dictionary<string, LyricsResult>(StringComparer.OrdinalIgnoreCase);

        public LyricsService()
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate;
            _http = new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(10);
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("EyePlayer/1.7.4 (https://github.com/arimamaxon-max/EyePlayer)");
        }

        public static void CleanTrackMeta(string rawTitle, string rawAuthor, out string cleanTitle, out string cleanArtist)
        {
            string title = (rawTitle ?? string.Empty).Trim();
            string artist = (rawAuthor ?? string.Empty).Trim();

            title = NoiseBracketsRx.Replace(title, string.Empty).Trim();
            artist = Regex.Replace(artist, @"\s*-\s*Topic$", string.Empty, RegexOptions.IgnoreCase).Trim();
            artist = Regex.Replace(artist, @"\s+VEVO$", string.Empty, RegexOptions.IgnoreCase).Trim();

            int dashIdx = title.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIdx <= 0) dashIdx = title.IndexOf(" — ", StringComparison.Ordinal);
            if (dashIdx <= 0) dashIdx = title.IndexOf(" – ", StringComparison.Ordinal);

            if (dashIdx > 0 && dashIdx < title.Length - 3)
            {
                string left = title.Substring(0, dashIdx).Trim();
                string right = title.Substring(dashIdx + 3).Trim();
                if (!string.IsNullOrEmpty(left) && !string.IsNullOrEmpty(right))
                {
                    if (string.IsNullOrEmpty(artist) ||
                        title.IndexOf(artist, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        left.Length <= 42)
                    {
                        artist = left;
                        title = right;
                    }
                }
            }

            title = NoiseBracketsRx.Replace(title, string.Empty).Trim();
            title = FeatTailRx.Replace(title, string.Empty).Trim();
            artist = FeatTailRx.Replace(artist, string.Empty).Trim();

            if (title.Length > 120) title = title.Substring(0, 120).Trim();
            if (artist.Length > 80) artist = artist.Substring(0, 80).Trim();

            cleanTitle = title;
            cleanArtist = artist;
        }

        public static List<LyricLine> ParseLrc(string lrcText)
        {
            List<LyricLine> lines = new List<LyricLine>();
            if (string.IsNullOrWhiteSpace(lrcText)) return lines;

            string[] rawLines = lrcText.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < rawLines.Length; i++)
            {
                string raw = rawLines[i].Trim();
                if (string.IsNullOrEmpty(raw)) continue;

                MatchCollection matches = LrcTagRx.Matches(raw);
                if (matches.Count == 0)
                {
                    if (MetaLineRx.IsMatch(raw)) continue;
                    continue;
                }

                string lyricBody = LrcTagRx.Replace(raw, string.Empty).Trim();
                for (int m = 0; m < matches.Count; m++)
                {
                    Match match = matches[m];
                    int mins = 0;
                    int secs = 0;
                    int frac = 0;
                    int.TryParse(match.Groups[1].Value, out mins);
                    int.TryParse(match.Groups[2].Value, out secs);
                    string fracStr = match.Groups[3].Value;
                    double fracSeconds = 0;
                    if (!string.IsNullOrEmpty(fracStr) && int.TryParse(fracStr, out frac))
                    {
                        if (fracStr.Length == 1) fracSeconds = frac * 0.1;
                        else if (fracStr.Length == 2) fracSeconds = frac * 0.01;
                        else fracSeconds = frac * 0.001;
                    }

                    double totalSeconds = mins * 60.0 + secs + fracSeconds;
                    LyricLine line = new LyricLine();
                    line.TimeSeconds = totalSeconds;
                    line.Text = string.IsNullOrEmpty(lyricBody) ? "♪" : lyricBody;
                    lines.Add(line);
                }
            }

            lines.Sort(delegate(LyricLine a, LyricLine b)
            {
                return a.TimeSeconds.CompareTo(b.TimeSeconds);
            });

            return lines;
        }

        public static List<LyricLine> ParsePlainLyrics(string plainText)
        {
            List<LyricLine> lines = new List<LyricLine>();
            if (string.IsNullOrWhiteSpace(plainText)) return lines;

            string[] rawLines = plainText.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < rawLines.Length; i++)
            {
                string line = rawLines[i].Trim();
                LyricLine entry = new LyricLine();
                entry.TimeSeconds = -1;
                entry.Text = line;
                lines.Add(entry);
            }
            return lines;
        }

        public bool TryGetCached(string key, out LyricsResult cached)
        {
            cached = null;
            if (string.IsNullOrEmpty(key)) return false;
            lock (_cacheSync)
            {
                return _cache.TryGetValue(key, out cached);
            }
        }

        public async Task<LyricsResult> GetLyricsAsync(TrackItem track, CancellationToken ct)
        {
            if (track == null) return new LyricsResult();

            string cacheKey = !string.IsNullOrEmpty(track.VideoId)
                ? track.VideoId
                : (!string.IsNullOrEmpty(track.LocalPath) ? track.LocalPath : (track.Title ?? string.Empty));

            LyricsResult existing;
            if (!string.IsNullOrEmpty(cacheKey))
            {
                lock (_cacheSync)
                {
                    if (_cache.TryGetValue(cacheKey, out existing))
                    {
                        return existing;
                    }
                }
            }

            string cleanTitle;
            string cleanArtist;
            CleanTrackMeta(track.Title, track.Author, out cleanTitle, out cleanArtist);
            if (string.IsNullOrEmpty(cleanTitle))
            {
                return new LyricsResult();
            }

            LyricsResult result = null;
            try
            {
                if (!string.IsNullOrEmpty(cleanArtist) && track.DurationSeconds > 0)
                {
                    string getUrl = string.Format(
                        CultureInfo.InvariantCulture,
                        "https://lrclib.net/api/get?track_name={0}&artist_name={1}&duration={2}",
                        Uri.EscapeDataString(cleanTitle),
                        Uri.EscapeDataString(cleanArtist),
                        track.DurationSeconds);
                    result = await QuerySingleObjectAsync(getUrl, ct).ConfigureAwait(false);
                }

                if ((result == null || !result.Found) && !ct.IsCancellationRequested)
                {
                    string q = string.IsNullOrEmpty(cleanArtist)
                        ? cleanTitle
                        : string.Format("{0} {1}", cleanArtist, cleanTitle);
                    string searchUrl = string.Format(
                        "https://lrclib.net/api/search?q={0}",
                        Uri.EscapeDataString(q));
                    result = await QuerySearchListAsync(searchUrl, track.DurationSeconds, ct).ConfigureAwait(false);
                }

                if ((result == null || !result.Found) && !string.IsNullOrEmpty(cleanArtist) && !ct.IsCancellationRequested)
                {
                    string titleOnlyUrl = string.Format(
                        "https://lrclib.net/api/search?track_name={0}",
                        Uri.EscapeDataString(cleanTitle));
                    result = await QuerySearchListAsync(titleOnlyUrl, track.DurationSeconds, ct).ConfigureAwait(false);
                }
            }
            catch
            {
                result = null;
            }

            if (result == null) result = new LyricsResult();

            if (!string.IsNullOrEmpty(cacheKey) && !ct.IsCancellationRequested)
            {
                lock (_cacheSync)
                {
                    if (_cache.Count > 150) _cache.Clear();
                    _cache[cacheKey] = result;
                }
            }

            return result;
        }

        private async Task<LyricsResult> QuerySingleObjectAsync(string url, CancellationToken ct)
        {
            using (HttpResponseMessage resp = await _http.GetAsync(url, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode) return null;
                string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(json)) return null;
                JavaScriptSerializer js = SettingsStore.CreateSerializer();
                Dictionary<string, object> obj = js.DeserializeObject(json) as Dictionary<string, object>;
                return ExtractResultFromItem(obj);
            }
        }

        private async Task<LyricsResult> QuerySearchListAsync(string url, int targetDuration, CancellationToken ct)
        {
            using (HttpResponseMessage resp = await _http.GetAsync(url, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode) return null;
                string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(json)) return null;
                JavaScriptSerializer js = SettingsStore.CreateSerializer();
                object[] list = js.DeserializeObject(json) as object[];
                if (list == null || list.Length == 0) return null;

                LyricsResult bestPlain = null;
                double bestScore = double.MinValue;
                LyricsResult bestSynced = null;

                for (int i = 0; i < list.Length; i++)
                {
                    Dictionary<string, object> item = list[i] as Dictionary<string, object>;
                    if (item == null) continue;
                    LyricsResult candidate = ExtractResultFromItem(item);
                    if (candidate == null || !candidate.Found) continue;

                    double itemDur = 0;
                    object durObj;
                    if (item.TryGetValue("duration", out durObj) && durObj != null)
                    {
                        double.TryParse(Convert.ToString(durObj, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out itemDur);
                    }

                    double score = candidate.IsSynced ? 100.0 : 10.0;
                    if (targetDuration > 0 && itemDur > 0)
                    {
                        double diff = Math.Abs(targetDuration - itemDur);
                        score -= Math.Min(40.0, diff * 1.2);
                    }

                    if (candidate.IsSynced)
                    {
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestSynced = candidate;
                        }
                    }
                    else if (bestPlain == null)
                    {
                        bestPlain = candidate;
                    }
                }

                return bestSynced ?? bestPlain;
            }
        }

        private static LyricsResult ExtractResultFromItem(Dictionary<string, object> item)
        {
            if (item == null) return null;

            string synced = item.ContainsKey("syncedLyrics") && item["syncedLyrics"] != null
                ? Convert.ToString(item["syncedLyrics"])
                : string.Empty;
            string plain = item.ContainsKey("plainLyrics") && item["plainLyrics"] != null
                ? Convert.ToString(item["plainLyrics"])
                : string.Empty;

            if (!string.IsNullOrWhiteSpace(synced))
            {
                List<LyricLine> parsed = ParseLrc(synced);
                if (parsed.Count > 0)
                {
                    LyricsResult res = new LyricsResult();
                    res.Found = true;
                    res.IsSynced = true;
                    res.Source = "LRCLIB";
                    res.Lines = parsed;
                    return res;
                }
            }

            if (!string.IsNullOrWhiteSpace(plain))
            {
                List<LyricLine> parsedPlain = ParsePlainLyrics(plain);
                if (parsedPlain.Count > 0)
                {
                    LyricsResult res = new LyricsResult();
                    res.Found = true;
                    res.IsSynced = false;
                    res.Source = "LRCLIB";
                    res.Lines = parsedPlain;
                    return res;
                }
            }

            return null;
        }

        public void Dispose()
        {
            try { _http.Dispose(); } catch { }
        }
    }
}
