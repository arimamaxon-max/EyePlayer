using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;

namespace FrostEyePlayer
{
    public class TrackCoverCache : IDisposable
    {
        private const int MaxEntries = 72;
        private const int ThumbSize = 96;

        private readonly object _sync = new object();
        private readonly Dictionary<string, Bitmap> _cache = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
        private readonly LinkedList<string> _lru = new LinkedList<string>();
        private readonly HashSet<string> _inFlight = new HashSet<string>(StringComparer.Ordinal);
        private readonly HttpClient _http;
        private readonly Dictionary<string, Color> _colors = new Dictionary<string, Color>();
        private readonly Dictionary<string, DateTime> _failed = new Dictionary<string, DateTime>();
        private readonly Queue<Bitmap> _retired = new Queue<Bitmap>();
        public void ReleaseRetired()
        {
            lock (_sync) while (_retired.Count > 0) _retired.Dequeue().Dispose();
        }
        public Color AccentFor(string id)
        {
            Color value;
            lock (_sync) return id != null && _colors.TryGetValue(id, out value) ? value : FrostPalette.Accent("frost");
        }
        private static Color ExtractAccent(Bitmap image)
        {
            var weights = new double[24];
            var colors = new Color[24];
            var peak = new double[24];
            int best = 0;
            for (int y = 0; y < image.Height; y += 3)
                for (int x = 0; x < image.Width; x += 3)
                {
                    Color c = image.GetPixel(x, y);
                    double score = c.GetSaturation() * (1 - Math.Abs(c.GetBrightness() - 0.55));
                    if (score < 0.28 || c.GetBrightness() < 0.2 || c.GetBrightness() > 0.85) continue;
                    int bin = (int)(c.GetHue() / 15) % 24;
                    weights[bin] += score;
                    if (score > peak[bin]) { peak[bin] = score; colors[bin] = c; }
                    if (weights[bin] > weights[best]) best = bin;
                }
            Color pick = colors[best];
            if (pick.IsEmpty) return FrostPalette.Accent("frost");
            return Color.FromArgb(52 + pick.R * 203 / 255, 52 + pick.G * 203 / 255, 52 + pick.B * 203 / 255);
        }

        private volatile bool _disposed = false;

        public TrackCoverCache()
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.UseCookies = false;
            _http = new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(8);
        }

        public Bitmap TryGet(string videoId)
        {
            if (_disposed || string.IsNullOrWhiteSpace(videoId)) return null;
            lock (_sync)
            {
                Bitmap bmp;
                if (_cache.TryGetValue(videoId, out bmp))
                {
                    if (_lru.First.Value != videoId)
                    {
                        var node = _lru.Find(videoId);
                        _lru.Remove(node);
                        _lru.AddFirst(node);
                    }
                    return bmp;
                }
                return null;
            }
        }

        public void RequestCover(TrackItem track, Action<string> onReady)
        {
            if (track == null || track.Source == "local") return;
            string videoId = track.VideoId;
            if (_disposed || string.IsNullOrWhiteSpace(videoId)) return;
            string id = videoId.Trim();

            lock (_sync)
            {
                if (_cache.ContainsKey(id) || _inFlight.Contains(id)) return;
                DateTime until;
                if (_inFlight.Count >= 6 || (_failed.TryGetValue(id, out until) && until > DateTime.UtcNow)) return;
                _inFlight.Add(id);
            }

            Task.Run(async delegate
            {
                Bitmap processed = null;
                Color accent = Color.Empty;
                try
                {
                    string url = track.ThumbnailUrl;
                    Uri uri;
                    if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https") return;
                    byte[] bytes = await _http.GetByteArrayAsync(url).ConfigureAwait(false);
                    if (_disposed || bytes == null || bytes.Length < 100) return;

                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image raw = Image.FromStream(ms))
                    {
                        processed = CropSquare(raw, ThumbSize);
                        accent = ExtractAccent(processed);
                    }
                }
                catch
                {
                    if (processed != null) { processed.Dispose(); processed = null; }
                }
                finally
                {
                    lock (_sync)
                    {
                        _inFlight.Remove(id);
                        if (_failed.Count >= 256) _failed.Clear();
                        if (processed == null) _failed[id] = DateTime.UtcNow.AddMinutes(2);
                        if (processed != null)
                        {
                            if (_disposed)
                            {
                                processed.Dispose();
                                processed = null;
                            }
                            else
                            {
                                Bitmap old;
                                if (_cache.TryGetValue(id, out old))
                                {
                                    _cache.Remove(id);
                                    _lru.Remove(id);
                                    if (old != null) old.Dispose();
                                }

                                while (_lru.Count >= MaxEntries)
                                {
                                    string oldest = _lru.Last.Value;
                                    _lru.RemoveLast();
                                    Bitmap evict;
                                    if (_cache.TryGetValue(oldest, out evict))
                                    {
                                        _cache.Remove(oldest);
                                        _colors.Remove(oldest);
                                        if (evict != null) _retired.Enqueue(evict);
                                    }
                                }

                                _colors[id] = accent;
                                _cache[id] = processed;
                                _lru.AddFirst(id);
                            }
                        }
                    }

                    if (processed != null && !_disposed && onReady != null)
                    {
                        try { onReady(id); } catch { }
                    }
                }
            });
        }

        private static Bitmap CropSquare(Image src, int targetSize)
        {
            int side = Math.Min(src.Width, src.Height);
            int sx = Math.Max(0, (src.Width - side) / 2);
            int sy = Math.Max(0, (src.Height - side) / 2);

            Bitmap dest = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dest))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, targetSize, targetSize), sx, sy, side, side, GraphicsUnit.Pixel);
            }
            return dest;
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_sync)
            {
                foreach (Bitmap b in _cache.Values)
                {
                    try { if (b != null) b.Dispose(); } catch { }
                }
                _cache.Clear();
                ReleaseRetired();
                _lru.Clear();
                _inFlight.Clear();
            }
            try { _http.Dispose(); } catch { }
        }
    }
}
