using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FrostEyePlayer
{
    public class TrackItem
    {
        private string _id, _source, _url, _thumb;
        public string VideoId
        {
            get
            {
                if (!string.IsNullOrEmpty(_id) || string.IsNullOrEmpty(LocalPath)) return _id;
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    return _id = "local:" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(LocalPath.ToUpperInvariant()))).Replace("-", "");
            }
            set { _id = value; }
        }
        public string Source
        {
            get
            {
                if (_source == "sc" || _source == "yt" || _source == "local") return _source;
                if (SoundCloudService.IsSoundCloudTrackId(VideoId)) return "sc";
                return string.IsNullOrEmpty(VideoId) || VideoId.StartsWith("local:") ? "local" : "yt";
            }
            set { _source = value; }
        }
        public bool IsYouTube() { return Source == "yt"; }
        public bool IsSoundCloud() { return Source == "sc"; }
        public string SourceUrl
        {
            get { return !string.IsNullOrEmpty(_url) ? _url : IsYouTube() ? "https://www.youtube.com/watch?v=" + VideoId :
                IsSoundCloud() && SoundCloudService.IsSoundCloudTrackId(VideoId) ? "https://api.soundcloud.com/tracks/" + VideoId.Substring(3) : ""; }
            set { _url = value; }
        }
        public string ThumbnailUrl
        {
            get { return !string.IsNullOrEmpty(_thumb) ? _thumb : IsYouTube() ? "https://i.ytimg.com/vi/" + VideoId + "/hqdefault.jpg" :
                IsSoundCloud() ? SoundCloudService.GetArtworkUrl(VideoId) : ""; }
            set { _thumb = value; }
        }
        public string Title { get; set; }
        public string Author { get; set; }
        public string DurationText { get; set; }
        public int DurationSeconds { get; set; }
        public string PlaylistId { get; set; }
        public bool IsMixTrack { get; set; }
        public string LocalPath { get; set; }

        private static readonly System.Text.RegularExpressions.Regex Noise = new System.Text.RegularExpressions.Regex(
            @"\s*[\[(]\s*(?:official(?: music)? (?:video|audio)|out on all platforms|lyrics?|visualizer)\s*[\])]|(?: - Topic| · SC)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        private string _rawTitle, _rawArtist, _displayTitle, _displayArtist;
        private static string CleanDisplay(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            string n = s;
            try { n = s.Normalize(System.Text.NormalizationForm.FormKC); } catch { }
            return Noise.Replace(n, "").Trim();
        }
        public string DisplayTitle()
        {
            if (_rawTitle != Title) { _rawTitle = Title; _displayTitle = CleanDisplay(Title); }
            return string.IsNullOrEmpty(_displayTitle) ? Title : _displayTitle;
        }
        public string DisplayArtist()
        {
            if (_rawArtist != Author) { _rawArtist = Author; _displayArtist = CleanDisplay(Author); }
            return _displayArtist ?? "";
        }

        public TrackItem()
        {
            VideoId = string.Empty;
            Title = string.Empty;
            Author = string.Empty;
            DurationText = string.Empty;
            DurationSeconds = 0;
            PlaylistId = string.Empty;
            IsMixTrack = false;
            LocalPath = string.Empty;
        }

        public bool HasLocalFile()
        {
            return !string.IsNullOrEmpty(LocalPath) && File.Exists(LocalPath);
        }

        public TrackItem Clone()
        {
            TrackItem copy = new TrackItem();
            copy.Source = Source;
            copy.SourceUrl = SourceUrl;
            copy.ThumbnailUrl = ThumbnailUrl;
            copy.VideoId = VideoId ?? string.Empty;
            copy.Title = Title ?? string.Empty;
            copy.Author = Author ?? string.Empty;
            copy.DurationText = DurationText ?? string.Empty;
            copy.DurationSeconds = DurationSeconds;
            copy.PlaylistId = PlaylistId ?? string.Empty;
            copy.IsMixTrack = IsMixTrack;
            copy.LocalPath = LocalPath ?? string.Empty;
            return copy;
        }
    }

    public class MixCard
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string PlaylistId { get; set; }
        public string SeedVideoId { get; set; }
        public string Category { get; set; }

        public MixCard()
        {
            Id = string.Empty;
            Title = string.Empty;
            Subtitle = string.Empty;
            PlaylistId = string.Empty;
            SeedVideoId = string.Empty;
            Category = "starter";
        }

        public MixCard Clone()
        {
            MixCard copy = new MixCard();
            copy.Id = Id ?? string.Empty;
            copy.Title = Title ?? string.Empty;
            copy.Subtitle = Subtitle ?? string.Empty;
            copy.PlaylistId = PlaylistId ?? string.Empty;
            copy.SeedVideoId = SeedVideoId ?? string.Empty;
            copy.Category = Category ?? "starter";
            return copy;
        }
    }

    public class LocalPlaylist
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<TrackItem> Tracks { get; set; }

        public LocalPlaylist()
        {
            Id = string.Empty;
            Name = string.Empty;
            Tracks = new List<TrackItem>();
        }

        public LocalPlaylist Clone()
        {
            LocalPlaylist copy = new LocalPlaylist();
            copy.Id = Id ?? string.Empty;
            copy.Name = Name ?? string.Empty;
            copy.Tracks = new List<TrackItem>();
            if (Tracks != null)
            {
                for (int i = 0; i < Tracks.Count; i++)
                {
                    if (Tracks[i] != null) copy.Tracks.Add(Tracks[i].Clone());
                }
            }
            return copy;
        }
    }

    public class HotkeyBinding
    {
        public int Modifiers { get; set; } // Win32 bitmask: 1=Alt, 2=Ctrl, 4=Shift, 8=Win
        public int KeyCode { get; set; }   // System.Windows.Forms.Keys

        public HotkeyBinding()
        {
            Modifiers = 0;
            KeyCode = 0;
        }

        public HotkeyBinding(int modifiers, int keyCode)
        {
            Modifiers = modifiers;
            KeyCode = keyCode;
        }

        public HotkeyBinding Clone()
        {
            return new HotkeyBinding(Modifiers, KeyCode);
        }

        public static string Format(HotkeyBinding b)
        {
            if (b == null || b.KeyCode == 0) return "Не назначено";
            List<string> parts = new List<string>();
            if ((b.Modifiers & 2) != 0) parts.Add("Ctrl");
            if ((b.Modifiers & 1) != 0) parts.Add("Alt");
            if ((b.Modifiers & 4) != 0) parts.Add("Shift");
            if ((b.Modifiers & 8) != 0) parts.Add("Win");

            Keys k = (Keys)b.KeyCode;
            string keyName;
            if (k == Keys.Space) keyName = "Space";
            else if (k == Keys.Right) keyName = "→";
            else if (k == Keys.Left) keyName = "←";
            else if (k == Keys.Up) keyName = "↑";
            else if (k == Keys.Down) keyName = "↓";
            else if (k >= Keys.D0 && k <= Keys.D9) keyName = ((int)(k - Keys.D0)).ToString();
            else if (k == Keys.Oemtilde) keyName = "~";
            else if (k == Keys.Oemplus) keyName = "+";
            else if (k == Keys.OemMinus) keyName = "-";
            else keyName = k.ToString();

            parts.Add(keyName);
            return string.Join("+", parts.ToArray());
        }
    }

    public class AppSettings
    {
        public int Volume { get; set; }
        public bool Muted { get; set; }
        public string Theme { get; set; }
        public string AnimationMode { get; set; }
        public bool MinimizeToTray { get; set; }
        public bool GlobalHotkeys { get; set; }
        public bool NormalizeAudio { get; set; }
        public string ProxyUrl { get; set; }
        public List<MixCard> SavedMixes { get; set; }
        public List<TrackItem> SavedTracks { get; set; }
        public string LastQuery { get; set; }

        // New v2 settings
        public string AudioPreset { get; set; }
        public double PlaybackSpeed { get; set; }
        public bool SmoothFade { get; set; }
        public bool AutoStartMinimized { get; set; }
        public bool SmtcEnabled { get; set; }
        public bool DiscordRpcEnabled { get; set; }
        public string DiscordClientId { get; set; }
        public Dictionary<string, HotkeyBinding> CustomHotkeys { get; set; }
        public List<LocalPlaylist> LocalPlaylists { get; set; }
        public List<TrackItem> PlayHistory { get; set; }

        // Session resume
        public List<TrackItem> LastQueue { get; set; }
        public int LastQueueIndex { get; set; }
        public double LastPositionSeconds { get; set; }
        public bool LastIsInfiniteMix { get; set; }
        public string LastMixPlaylistId { get; set; }

        // Mini mode position
        public int MiniPosX { get; set; }
        public int MiniPosY { get; set; }

        // v3 audio device, visualizer & 5-band EQ
        public string AudioDevice { get; set; }
        public bool AutoPauseOnDeviceChange { get; set; }
        public bool EyeVisualizer { get; set; }
        public double[] EqGains { get; set; }
        public bool AutoEqEnabled { get; set; }
        public bool StudioSoundEnabled { get; set; }
        public int CrossfadeSeconds { get; set; }
        public List<string> SyncedYouTubeLikeIds { get; set; }
        public string FavoritesPlaylistId { get; set; }
        public int FavoritesSyncVersion { get; set; }
        public bool ShowStartupIntro { get; set; }
        public Dictionary<string, double> LongTrackPositions { get; set; }

        public AppSettings()
        {
            Volume = 70;
            Muted = false;
            Theme = "obsidian";
            AnimationMode = "full";
            MinimizeToTray = true;
            GlobalHotkeys = true;
            NormalizeAudio = false;
            ProxyUrl = string.Empty;
            SavedMixes = new List<MixCard>();
            SavedTracks = new List<TrackItem>();
            LastQuery = string.Empty;

            AudioPreset = "normal";
            PlaybackSpeed = 1.0;
            SmoothFade = true;
            AutoStartMinimized = false;
            SmtcEnabled = true;
            DiscordRpcEnabled = false;
            DiscordClientId = string.Empty;
            CustomHotkeys = new Dictionary<string, HotkeyBinding>(StringComparer.Ordinal);
            LocalPlaylists = new List<LocalPlaylist>();
            PlayHistory = new List<TrackItem>();

            LastQueue = new List<TrackItem>();
            LastQueueIndex = -1;
            LastPositionSeconds = 0.0;
            LastIsInfiniteMix = false;
            LastMixPlaylistId = string.Empty;

            MiniPosX = -1;
            MiniPosY = -1;
            AudioDevice = "auto";
            AutoPauseOnDeviceChange = true;
            EyeVisualizer = true;
            EqGains = new double[5];
            AutoEqEnabled = true;
            StudioSoundEnabled = true;
            CrossfadeSeconds = 3;
            SyncedYouTubeLikeIds = new List<string>();
            FavoritesPlaylistId = string.Empty;
            FavoritesSyncVersion = 0;
            ShowStartupIntro = true;
            LongTrackPositions = new Dictionary<string, double>(StringComparer.Ordinal);
            EnsureDefaultHotkeys();
        }

        public void EnsureDefaultHotkeys()
        {
            if (CustomHotkeys == null)
            {
                CustomHotkeys = new Dictionary<string, HotkeyBinding>(StringComparer.Ordinal);
            }
            EnsureHotkey("PlayPause", 3, (int)Keys.Space);
            EnsureHotkey("NextTrack", 3, (int)Keys.Right);
            EnsureHotkey("PrevTrack", 3, (int)Keys.Left);
            EnsureHotkey("VolumeUp", 3, (int)Keys.Up);
            EnsureHotkey("VolumeDown", 3, (int)Keys.Down);
            EnsureHotkey("MuteToggle", 3, (int)Keys.M);
        }

        public void ResetDefaultHotkeys()
        {
            CustomHotkeys = new Dictionary<string, HotkeyBinding>(StringComparer.Ordinal);
            EnsureDefaultHotkeys();
        }

        private void EnsureHotkey(string name, int mod, int keyCode)
        {
            if (!CustomHotkeys.ContainsKey(name) || CustomHotkeys[name] == null || CustomHotkeys[name].KeyCode == 0)
            {
                CustomHotkeys[name] = new HotkeyBinding(mod, keyCode);
            }
        }

        public void NormalizeDefaults()
        {
            if (Volume < 0) Volume = 0;
            if (Volume > 100) Volume = 100;
            if (Theme != "obsidian" && Theme != "frost" && Theme != "crimson" && Theme != "chameleon") Theme = "obsidian";
            if (AnimationMode != "full" && AnimationMode != "eco" && AnimationMode != "off") AnimationMode = "full";
            if (ProxyUrl == null) ProxyUrl = string.Empty;
            if (SavedMixes == null) SavedMixes = new List<MixCard>();
            if (SavedTracks == null) SavedTracks = new List<TrackItem>();
            if (SyncedYouTubeLikeIds == null) SyncedYouTubeLikeIds = new List<string>();
            if (FavoritesPlaylistId == null) FavoritesPlaylistId = string.Empty;
            if (LongTrackPositions == null) LongTrackPositions = new Dictionary<string, double>(StringComparer.Ordinal);
            if (LongTrackPositions.Count > 40)
            {
                List<string> keys = new List<string>(LongTrackPositions.Keys);
                for (int i = 0; i < keys.Count - 40; i++) LongTrackPositions.Remove(keys[i]);
            }
            if (LastQuery == null) LastQuery = string.Empty;

            if (AudioPreset != "normal" && AudioPreset != "bass" && AudioPreset != "slowed" && AudioPreset != "nightcore")
            {
                AudioPreset = "normal";
            }
            if (double.IsNaN(PlaybackSpeed) || PlaybackSpeed < 0.75) PlaybackSpeed = 1.0;
            if (PlaybackSpeed > 1.50) PlaybackSpeed = 1.50;
            if (DiscordClientId == null) DiscordClientId = string.Empty;
            if (LocalPlaylists == null) LocalPlaylists = new List<LocalPlaylist>();
            if (PlayHistory == null) PlayHistory = new List<TrackItem>();
            if (PlayHistory.Count > 60) PlayHistory.RemoveRange(60, PlayHistory.Count - 60);

            if (LastQueue == null) LastQueue = new List<TrackItem>();
            if (LastQueue.Count > 100) LastQueue.RemoveRange(100, LastQueue.Count - 100);
            if (LastMixPlaylistId == null) LastMixPlaylistId = string.Empty;
            if (LastPositionSeconds < 0) LastPositionSeconds = 0;

            if (string.IsNullOrWhiteSpace(AudioDevice)) AudioDevice = "auto";
            if (CrossfadeSeconds != 0 && CrossfadeSeconds != 3 && CrossfadeSeconds != 5 && CrossfadeSeconds != 8) CrossfadeSeconds = 3;
            if (EqGains == null || EqGains.Length != 5)
            {
                double[] cleanEq = new double[5];
                if (EqGains != null)
                {
                    int n = Math.Min(5, EqGains.Length);
                    for (int i = 0; i < n; i++) cleanEq[i] = EqGains[i];
                }
                EqGains = cleanEq;
            }
            for (int i = 0; i < 5; i++)
            {
                if (double.IsNaN(EqGains[i])) EqGains[i] = 0;
                if (EqGains[i] < -12) EqGains[i] = -12;
                if (EqGains[i] > 12) EqGains[i] = 12;
            }

            EnsureDefaultHotkeys();
        }
    }

    public static class SettingsStore
    {
        public static string GetDataDirectory(string baseDir)
        {
            string root = string.IsNullOrEmpty(baseDir) ? AppDomain.CurrentDomain.BaseDirectory : baseDir;
            return Path.Combine(root, "data");
        }

        public static string GetSettingsPath(string baseDir)
        {
            return Path.Combine(GetDataDirectory(baseDir), "settings.json");
        }

        public static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            serializer.RecursionLimit = 100;
            return serializer;
        }

        public static AppSettings Load(string baseDir)
        {
            string path = GetSettingsPath(baseDir);
            try
            {
                if (!File.Exists(path))
                {
                    AppSettings fresh = new AppSettings();
                    fresh.NormalizeDefaults();
                    return fresh;
                }
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                {
                    AppSettings empty = new AppSettings();
                    empty.NormalizeDefaults();
                    return empty;
                }
                JavaScriptSerializer serializer = CreateSerializer();
                AppSettings loaded = serializer.Deserialize<AppSettings>(json);
                if (loaded == null)
                {
                    loaded = new AppSettings();
                }
                loaded.NormalizeDefaults();
                return loaded;
            }
            catch
            {
                AppSettings fallback = new AppSettings();
                fallback.NormalizeDefaults();
                return fallback;
            }
        }

        public static bool Save(AppSettings settings, string baseDir)
        {
            if (settings == null) return false;
            try
            {
                settings.NormalizeDefaults();
                string dataDir = GetDataDirectory(baseDir);
                if (!Directory.Exists(dataDir))
                {
                    Directory.CreateDirectory(dataDir);
                }
                string path = GetSettingsPath(baseDir);
                JavaScriptSerializer serializer = CreateSerializer();
                string json = serializer.Serialize(settings);
                File.WriteAllText(path, json, new UTF8Encoding(false));
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
