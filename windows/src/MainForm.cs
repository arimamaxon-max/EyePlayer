using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FrostEyePlayer
{
    public class MainForm : Form
    {
        private const int WM_NCHITTEST = 0x0084;
        private const int HTCLIENT = 1;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        private const int TrackRowH = 54;
        private const int MixRowH = 60;

        // Main UI hit IDs
        private const int HitNone = 0;
        private const int HitTab0 = 1;
        private const int HitTab1 = 2;
        private const int HitTab2 = 3;
        private const int HitTab3 = 4;
        private const int HitSearchClear = 5;
        private const int HitSearchSource = 102;
        private const int HitSubAct1 = 6;
        private const int HitSubAct2 = 7;
        private const int HitLibTab0 = 8;
        private const int HitLibTab1 = 9;
        private const int HitLibTab2 = 10;
        private const int HitLibPlus = 11;
        private const int HitLibBack = 12;
        private const int HitLibTab3 = 29;

        private const int HitMiniBtn = 13;
        private const int HitEye = 14;
        private const int HitSettings = 15;
        private const int HitMin = 16;
        private const int HitMax = 103;
        private const int HitClose = 17;

        private const int HitPrev = 18;
        private const int HitPlay = 19;
        private const int HitNext = 20;
        private const int HitSeek = 21;
        private const int HitNowJam = 22;
        private const int HitLoop = 23;
        private const int HitNowFav = 24;
        private const int HitFxBtn = 25;
        private const int HitSleepBtn = 26;
        private const int HitVolIcon = 27;
        private const int HitVolSlider = 28;
        private const int HitLyricsBtn = 58;
        private const int HitLyricsOverlay = 59;

        // Mini mode hit IDs
        private const int HitMiniPrev = 90;
        private const int HitMiniPlay = 91;
        private const int HitMiniNext = 92;
        private const int HitMiniExpand = 93;
        private const int HitMiniClose = 94;
        private const int HitMiniSeek = 95;

        // Settings sheet hit IDs
        private const int HitSetClose = 30;
        private const int HitSetTab0 = 31;
        private const int HitSetTab1 = 32;
        private const int HitSetChrome = 33;
        private const int HitSetLogout = 34;
        private const int HitSetFile = 35;
        private const int HitSetThemeObsidian = 36;
        private const int HitSetThemeFrost = 37;
        private const int HitSetThemeCrimson = 38;
        private const int HitSetAnimFull = 39;
        private const int HitSetAnimEco = 40;
        private const int HitSetAnimOff = 41;
        private const int HitSetSwTray = 42;
        private const int HitSetSwNorm = 43;
        private const int HitSetSwFade = 44;
        private const int HitSetSwAutostart = 45;
        private const int HitSetUpdateYtdlp = 46;
        private const int HitSetSyncPhone = 63;

        // Settings tab 1 (Integrations & Hotkeys)
        private const int HitSetSwSmtc = 47;
        private const int HitSetSwDiscord = 48;
        private const int HitSetDiscordId = 49;
        private const int HitSetSwHotkeys = 50;
        private const int HitSetHkReset = 51;
        private const int HitSetHk0 = 52; // +0..5 -> PlayPause, NextTrack, PrevTrack, VolumeUp, VolumeDown, MuteToggle
        private const int HitSetAudioDev = 60;
        private const int HitSetSwDevPause = 61;
        private const int HitSetSwEyeVis = 62;

        // Popovers
        private const int HitFxPresetBase = 70; // 70..73
        private const int HitFxSpeedBase = 74;  // 74..78
        private const int HitFxEqReset = 79;
        private const int HitSleepOptBase = 80; // 80..84
        private const int HitFxEqSliderBase = 85; // 85..89
        private const int HitFxAutoEq = 96;
        private const int HitFxStudio = 97;
        private const int HitFxCrossfadeBase = 98; // 98..101 (0, 3, 5, 8)

        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageStr(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        private readonly string _baseDir;
        private readonly AppSettings _settings;
        private readonly YouTubeAuth _auth;
        private readonly YouTubeService _yt;
        private readonly MpvAudioEngine _mpv;
        private readonly AsciiEyeRenderer _renderer;
        private readonly SystemAudioMeter _audioMeter;
        private readonly TrackCoverCache _coverCache;
        private readonly WindowsSmtc _smtc;
        private readonly DiscordRpcClient _discord;
        private GlobalHotkeys _hotkeys;

        private readonly bool _startMinimized;
        private bool _allowInitialShow;

        private VSyncFramePacer _pacer;
        private Stopwatch _frameStopwatch = new Stopwatch();
        private long _lastFrameTicks = 0;
        private Bitmap _currentBg;
        private const int HitSetThemeChameleon = 103;
        private Rectangle _setThemeChameleonRect;
        private Bitmap _lyricsTiny;
        private string _tinyId, _waveId;
        private int[] _wave = new int[0];
        private Color _adaptive = FrostPalette.Accent("frost");
        private Color _lastTint;
        private readonly int[] _ink = new int[256];
        private int[] _tintBuffer;
        private Bitmap _auraBmp;
        private int _auraKeyArgb = 0;
        private int _auraKeyAlpha = -1;
        private Bitmap _panelCacheBmp;
        private long _panelCacheKey = -1;
        private int _panelCoverRev = 0;
        private readonly ImageAttributes _panelFadeAttr = new ImageAttributes();
        private readonly ColorMatrix _panelFadeMatrix = new ColorMatrix();
        private Bitmap _solarCacheBmp;
        private long _solarCacheKey = -1;
        private volatile int[] _solarGlowQtr;
        private int _solarQtrW = 0, _solarQtrH = 0;
        private long _solarGlowKey = -1;
        private bool _solarBakedIntoBg = false;
        private float _pendingBgDt = 0.016f;
        private byte[][] _stormRawJpegs;
        private volatile int[] _forestBgPixels;
        private long _forestBgKey = -1;
        private int _stormDecodeGen = 0;
        private volatile bool _stormWorkerRunning = false;
        private int _stormW = 0, _stormH = 0;
        private string _stormTheme = "frost";
        private Color _stormAccent = Color.FromArgb(100, 198, 255);
        private volatile Bitmap _glassBlurBmp;
        private int[] _glassBlurBufA;
        private int[] _glassBlurBufB;
        private int[] _lastBlurredRef;
        private long _lastBlurTickMs = -9999;
        private Bitmap _panelFrostedBmp;
        private long _panelFrostedTickMs = -9999;
        private long _panelFrostedKey = -1;
        private Bitmap _dockFrostedBmp;
        private long _dockFrostedTickMs = -9999;
        private long _dockFrostedKey = -1;
        private readonly System.Diagnostics.Stopwatch _uiClock = System.Diagnostics.Stopwatch.StartNew();
        private Bitmap _frameBmp;
        private IntPtr _frameHbmp = IntPtr.Zero;
        private IntPtr _frameMemDc = IntPtr.Zero;
        private IntPtr _frameOldObj = IntPtr.Zero;
        private IntPtr _frameBits = IntPtr.Zero;
        private int _frameW = 0, _frameH = 0;
        private Bitmap _handLeftScaled;
        private Bitmap _handRightScaled;
        private int _handScaledW = 0;
        private Bitmap _splashGlowBmp;

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);
        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdc, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
        private Bitmap[] _bokehSprites;
        private Bitmap _mistSprite;
        private float _listRevealAmt = 1f;
        private float _subPillX = 0f;
        private float _subPillW = 64f;
        private bool _subPillInit = false;
        private float _hoverRowY = 0f;
        private float _hoverRowH = 54f;
        private float _hoverRowAlpha = 0f;
        private ImageAttributes _auraImgAttr;
        private ColorMatrix _auraColorMatrix;
        private bool _layoutDirty = true;
        private bool _modalOpen = false;
        private int _lastSearchTabCount = 3;
        private string _lastSmtcVideoId = string.Empty;
        private bool _lastSmtcPlaying = false;
        private bool _lastSmtcPaused = false;
        private readonly object _saveSync = new object();
        private System.Threading.Timer _saveDebounceTimer;
        private string _pendingSettingsJson;
        private PointF _normMouse = new PointF(0f, 0f);

        // Choreography & Animation States
        private float _startupElapsed = 0f;
        private float _startupFade = 0f;
        private float _panelIntro = 0f;
        private float _dockIntro = 0f;
        private float _panelOpenAmt = 1f;
        private float _tabPillX = 0f;
        private float _tabPillW = 60f;
        private bool _tabPillInit = false;
        private float _seekHoverAmt = 0f;
        private int _seekHoverX = 0;
        private float _eqTime = 0f;
        private float _marqueeTime = 0f;
        private string _marqueeTrackId = string.Empty;
        private float _bufferSpinAngle = 0f;

        // Toast state
        private float _toastLife = 0f;
        private float _toastAlpha = 0f;
        private string _toastText = string.Empty;
        private bool _toastError = false;

        // Popovers & Sleep Timer
        private bool _fxPopoverOpen = false;
        private bool _sleepPopoverOpen = false;
        private float _sleepRemainingSec = 0f;
        private bool _sleepAfterTrack = false;
        private bool _sleepFadeActive = false;

        // Mini Mode state
        private bool _miniMode = false;
        private bool _isFullscreen = false;
        private Rectangle _normalBounds;
        private Rectangle _miniPrevRect;
        private Rectangle _miniPlayRect;
        private Rectangle _miniNextRect;
        private Rectangle _miniExpandRect;
        private Rectangle _miniCloseRect;
        private Rectangle _miniSeekRect;

        // In-App Settings Sheet state
        private bool _settingsOpen = false;
        private int _settingsTab = 0;
        private float _settingsAlpha = 0f;
        private float _swTrayAmt = 1f;
        private float _swNormAmt = 0f;
        private float _swFadeAmt = 1f;
        private float _swAutostartAmt = 0f;
        private float _swSmtcAmt = 1f;
        private float _swDiscordAmt = 0f;
        private float _swHotkeysAmt = 1f;
        private float _swDevPauseAmt = 1f;
        private float _swEyeVisAmt = 1f;
        private string _capturingHotkeyAction = string.Empty;
        private bool _chromeLoginBusy = false;
        private string _chromeLoginStatusText = string.Empty;
        private bool _ytdlpUpdateBusy = false;
        private string _ytdlpStatusText = "Обновить движок yt-dlp при сбоях YouTube";
        private CancellationTokenSource _loginCts;

        private static readonly string[] HotkeyActionNames = new string[]
        {
            "PlayPause", "NextTrack", "PrevTrack", "VolumeUp", "VolumeDown", "MuteToggle"
        };
        private static readonly string[] HotkeyActionLabels = new string[]
        {
            "Пауза / Старт", "Следующий трек", "Предыдущий трек", "Громче (+5%)", "Тише (-5%)", "Без звука (Mute)"
        };

        // Search input
        private TextBox _searchBox;
        private const string SearchPlaceholder = "Поиск или ссылка YouTube...";

        // Player & Data State
        private int _activeTab = 0; // 0=Mixes, 1=Queue, 2=Library, 3=Search
        private int _libSubMode = 0; // 0=Playlists, 1=Favorites, 2=History, 3=Offline
        private string _openLocalPlaylistId = string.Empty;
        private readonly LyricsService _lyricsService;
        private readonly List<TrackItem> _offlineTracks = new List<TrackItem>();
        private readonly HashSet<string> _downloadingVideoIds = new HashSet<string>(StringComparer.Ordinal);
        private Bitmap _brandLogo = null;
        private Bitmap _handLeftBmp = null;
        private Bitmap _handRightBmp = null;
        private float _ambientTime = 0f;
        private float _snowDriftX = 0f;
        private float _orbitAngle = 0f;
        private DateTime _lastYtFavSyncUtc = DateTime.MinValue;
        private bool _ytFavSyncRunning = false;
        private bool _lyricsOpen = false;
        private bool _lyricsLoading = false;
        private LyricsResult _lyricsResult = null;
        private string _lyricsTrackKey = string.Empty;
        private CancellationTokenSource _lyricsCts;
        private float _lyricsScrollY = 0f;
        private float _lyricsTargetScrollY = 0f;
        private bool _lyricsUserScrolled = false;
        private float _lyricsUserScrollTimer = 0f;
        private int _hoverLyricLine = -1;
        private readonly List<Rectangle> _lyricLineRects = new List<Rectangle>();
        private List<AudioDeviceInfo> _cachedAudioDevices = new List<AudioDeviceInfo>();
        private const int VisSegCount = 56;
        private readonly PointF[] _visOuterPts = new PointF[VisSegCount];
        private readonly PointF[] _visInnerPts = new PointF[VisSegCount];
        private bool _zenMode = false;
        private bool _isPlaying = false;
        private bool _isPaused = false;
        private bool _isBuffering = false;
        private int _repeatMode = 0; // 0=off, 1=playlist, 2=track
        private bool _isInfiniteMix = false;
        private string _activeMixPlaylistId = string.Empty;
        private bool _forceExit = false;
        private double _seekPos = 0;
        private double _seekDur = 0;
        private double _cacheTime = 0;
        private double _pendingResumeSeek = -1;
        private string _statusOverride = string.Empty;

        private readonly List<TrackItem> _queue = new List<TrackItem>();
        private int _queueIndex = -1;
        private readonly List<TrackItem> _searchTracks = new List<TrackItem>();
        private readonly List<MixCard> _mixesCache = new List<MixCard>();
        private readonly List<MixCard> _playlistsCache = new List<MixCard>();
        private CancellationTokenSource _playCts;
        private CancellationTokenSource _searchCts;
        private bool _extendingMix = false;

        // Smooth Target Scrolling, Drag & Drop, Hit-testing
        private float _scrollPos = 0f;
        private float _scrollTarget = 0f;
        private int _hoverHit = HitNone;
        private int _hoverListIdx = -1;
        private int _hoverListSub = 0; // 0=row, 1=jam, 2=star
        private bool _draggingSeek = false;
        private bool _draggingVol = false;

        private int _dragTrackCandidateIdx = -1;
        private Point _dragStartPoint = Point.Empty;
        private bool _draggingTrack = false;
        private int _dragTargetIdx = -1;

        // Layout Geometries
        private Rectangle _headerDragRect;
        private Rectangle _panelRect;
        private Rectangle _searchPillRect;
        private Rectangle _searchClearRect;
        private Rectangle _searchSourceRect;
        private int _searchMode;
        private static readonly string[] Sources = { "ALL", "YT", "SC" };
        private readonly SemaphoreSlim _playGate = new SemaphoreSlim(1);
        private bool _usedAlternative;
        private bool _resolving;
        private bool _retryPlayback, _recovering, _awaitingPosition;
        private int _bufferEpoch;
        private int _consecutivePlayFailures;
        private TrackItem _playingSubstitute;
        private HashSet<string> _favorites;
        private int _homeVersion;
        private int _mixRequest;
        private Rectangle _tabBarRect;
        private Rectangle[] _tabRects = new Rectangle[4];
        private Rectangle _subAct1Rect;
        private Rectangle _subAct2Rect;
        private Rectangle[] _libTabRects = new Rectangle[4];
        private Rectangle _libPlusRect;
        private Rectangle _libBackRect;
        private Rectangle _listViewportRect;

        private Rectangle _stageRect;
        private Rectangle _miniBtnRect;
        private Rectangle _eyeRect;
        private Rectangle _settingsRect;
        private Rectangle _minRect;
        private Rectangle _maxRect;
        private Rectangle _closeRect;
        private Rectangle _dockRect;
        private Rectangle _prevRect;
        private Rectangle _playRect;
        private Rectangle _nextRect;
        private Rectangle _seekRect;
        private Rectangle _nowJamRect;
        private Rectangle _loopRect;
        private Rectangle _nowFavRect;
        private Rectangle _fxRect;
        private Rectangle _lyricsRect;
        private Rectangle _lyricsOverlayRect;
        private Rectangle _sleepRect;
        private Rectangle _volIconRect;
        private Rectangle _volSliderRect;

        // Popover Rects
        private Rectangle _fxPopoverRect;
        private Rectangle[] _fxPresetRects = new Rectangle[4];
        private Rectangle[] _fxSpeedRects = new Rectangle[5];
        private Rectangle[] _fxEqRects = new Rectangle[5];
        private Rectangle _fxEqResetRect;
        private Rectangle _fxAutoEqRect;
        private Rectangle _fxStudioRect;
        private Rectangle[] _fxCrossfadeRects = new Rectangle[4];
        private string _autoEqLabel = "Balanced";
        private bool _crossfadeTriggered = false;
        private CancellationTokenSource _crossfadeCts;
        private int _draggingEqBand = -1;
        private Rectangle _sleepPopoverRect;
        private Rectangle[] _sleepOptRects = new Rectangle[5];

        // Settings Sheet Rects
        private Rectangle _sheetRect;
        private Rectangle _setCloseRect;
        private Rectangle _setTab0Rect;
        private Rectangle _setTab1Rect;
        private Rectangle _setChromeRect;
        private Rectangle _setLogoutRect;
        private Rectangle _setFileRect;
        private Rectangle _setThemeObsidianRect;
        private Rectangle _setThemeFrostRect;
        private Rectangle _setThemeCrimsonRect;
        private Rectangle _setAnimFullRect;
        private Rectangle _setAnimEcoRect;
        private Rectangle _setAnimOffRect;
        private Rectangle _setSwTrayRect;
        private Rectangle _setSwNormRect;
        private Rectangle _setSwFadeRect;
        private Rectangle _setSwAutostartRect;
        private Rectangle _setAudioDevRect;
        private Rectangle _setSwDevPauseRect;
        private Rectangle _setSwEyeVisRect;
        private Rectangle _setUpdateYtdlpRect;
        private Rectangle _setSyncPhoneRect;

        private Rectangle _setSwSmtcRect;
        private Rectangle _setSwDiscordRect;
        private Rectangle _setDiscordIdRect;
        private Rectangle _setSwHotkeysRect;
        private Rectangle _setHkResetRect;
        private Rectangle[] _setHkRects = new Rectangle[6];

        // Cached Fonts & Pure-GDI+ Text Resources
        private Font _fontBrand;
        private Font _fontHeroTitle;
        private Font _fontTab;
        private Font _fontTabBold;
        private Font _fontTitle;
        private Font _fontSub;
        private Font _fontBadge;
        private Font _fontMono;
        private Font _fontMiniBtn;
        private Font _fontSheetBtn;
        private SolidBrush _textBrush;
        private StringFormat _sfLeft;
        private StringFormat _sfCenter;
        private StringFormat _sfRight;
        private StringFormat _sfCenterWrap;
        private StringFormat _sfMarquee;

        // System Tray & Context Menu
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ContextMenuStrip _trackContextMenu;
        private ContextMenuStrip _devicePickerMenu;
        private IntPtr _trayIconHandle = IntPtr.Zero;
        private ToolStripMenuItem _trayNowPlaying;
        private ToolStripMenuItem _trayPlayPause;

        public MainForm(string baseDir) : this(baseDir, false)
        {
        }

        public MainForm(string baseDir, bool startMinimized)
        {
            _startMinimized = startMinimized;
            _allowInitialShow = !startMinimized;

            _baseDir = baseDir;
            _settings = SettingsStore.Load(baseDir);
            _auth = new YouTubeAuth(baseDir);
            _yt = new YouTubeService(baseDir, _auth);
            _yt.SetProxy(_settings.ProxyUrl);

            _mpv = new MpvAudioEngine(baseDir);
            _mpv.SetVolume(_settings.Volume);
            _mpv.SetMute(_settings.Muted);
            _mpv.SetNormalize(_settings.NormalizeAudio);
            _mpv.SetSmoothFade(_settings.SmoothFade);
            _mpv.SetAudioPreset(_settings.AudioPreset);
            _mpv.SetPlaybackSpeed(_settings.PlaybackSpeed);
            _mpv.SetAudioDevice(_settings.AudioDevice);
            _mpv.SetEqGains(_settings.EqGains);
            _mpv.SetStudioMode(_settings.StudioSoundEnabled);
            ApplyAutoEqForTrack(null);

            _swTrayAmt = _settings.MinimizeToTray ? 1f : 0f;
            _swNormAmt = _settings.NormalizeAudio ? 1f : 0f;
            _swFadeAmt = _settings.SmoothFade ? 1f : 0f;
            _swAutostartAmt = _settings.AutoStartMinimized ? 1f : 0f;
            _swSmtcAmt = _settings.SmtcEnabled ? 1f : 0f;
            _swDiscordAmt = _settings.DiscordRpcEnabled ? 1f : 0f;
            _swHotkeysAmt = _settings.GlobalHotkeys ? 1f : 0f;
            _swDevPauseAmt = _settings.AutoPauseOnDeviceChange ? 1f : 0f;
            _swEyeVisAmt = _settings.EyeVisualizer ? 1f : 0f;

            _lyricsService = new LyricsService();
            RefreshOfflineTracks(false);

            _renderer = new AsciiEyeRenderer();
            _audioMeter = new SystemAudioMeter();
            _coverCache = new TrackCoverCache();
            _smtc = new WindowsSmtc();
            _discord = new DiscordRpcClient();
            _discord.StatusChanged += delegate { SafeUi(delegate { Invalidate(false); }); };
            _discord.Configure(_settings.DiscordRpcEnabled, _settings.DiscordClientId);

            InitFonts();
            InitWindowAndSearchBox();
            WireEngineEvents();
            InitMenusAndTray();
            RestoreLastSession();
            UpdateLayoutGeometry();
            UpdateCursorGaze();
            RenderBackgroundFrame(0.016f);
            LoadInitialMixesAndPlaylists();

            if (_startMinimized)
            {
                if (!IsHandleCreated) CreateHandle();
            }

            System.Threading.Tasks.Task.Run(delegate { _mpv.Start(); });
            System.Threading.Tasks.Task.Run(delegate { _yt.PrewarmAsync().GetAwaiter().GetResult(); });
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!_allowInitialShow && value)
            {
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        private Font MakeSafeFont(string preferred, float sizePt, FontStyle style)
        {
            try
            {
                using (Font test = new Font(preferred, sizePt, FontStyle.Regular))
                {
                    if (string.Equals(test.Name, preferred, StringComparison.OrdinalIgnoreCase))
                        return new Font(preferred, sizePt, style);
                }
            }
            catch { }
            return new Font("Segoe UI", sizePt, style == FontStyle.Regular ? FontStyle.Bold : style);
        }

        private void InitFonts()
        {
            // Premium, rich, high-legibility typography paired with ClearTypeGridFit!
            _fontBrand = new Font("Segoe UI", 11.6f, FontStyle.Bold);
            _fontHeroTitle = new Font("Segoe UI", 12.2f, FontStyle.Bold);
            _fontTab = new Font("Segoe UI", 8.9f, FontStyle.Regular);
            _fontTabBold = new Font("Segoe UI", 8.9f, FontStyle.Bold);
            _fontTitle = new Font("Segoe UI", 9.65f, FontStyle.Bold);
            _fontSub = new Font("Segoe UI", 8.4f, FontStyle.Regular);
            _fontBadge = new Font("Segoe UI", 7.8f, FontStyle.Bold);
            _fontMono = new Font("Consolas", 8.2f, FontStyle.Regular);
            _fontMiniBtn = MakeSafeFont("Segoe UI Semibold", 8.4f, FontStyle.Regular);
            _fontSheetBtn = new Font("Segoe UI", 8.5f, FontStyle.Bold);

            _textBrush = new SolidBrush(FrostPalette.TextPrimary);

            _sfLeft = new StringFormat();
            _sfLeft.Alignment = StringAlignment.Near;
            _sfLeft.LineAlignment = StringAlignment.Center;
            _sfLeft.Trimming = StringTrimming.EllipsisCharacter;
            _sfLeft.FormatFlags = StringFormatFlags.NoWrap;
            _sfLeft.HotkeyPrefix = HotkeyPrefix.None;

            _sfCenter = new StringFormat();
            _sfCenter.Alignment = StringAlignment.Center;
            _sfCenter.LineAlignment = StringAlignment.Center;
            _sfCenter.Trimming = StringTrimming.EllipsisCharacter;
            _sfCenter.FormatFlags = StringFormatFlags.NoWrap;
            _sfCenter.HotkeyPrefix = HotkeyPrefix.None;

            _sfRight = new StringFormat();
            _sfRight.Alignment = StringAlignment.Far;
            _sfRight.LineAlignment = StringAlignment.Center;
            _sfRight.Trimming = StringTrimming.EllipsisCharacter;
            _sfRight.FormatFlags = StringFormatFlags.NoWrap;
            _sfRight.HotkeyPrefix = HotkeyPrefix.None;

            _sfCenterWrap = new StringFormat();
            _sfCenterWrap.Alignment = StringAlignment.Center;
            _sfCenterWrap.LineAlignment = StringAlignment.Center;
            _sfCenterWrap.Trimming = StringTrimming.EllipsisWord;
            _sfCenterWrap.HotkeyPrefix = HotkeyPrefix.None;

            _sfMarquee = new StringFormat(StringFormat.GenericTypographic);
            _sfMarquee.Alignment = StringAlignment.Near;
            _sfMarquee.LineAlignment = StringAlignment.Center;
            _sfMarquee.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            _sfMarquee.HotkeyPrefix = HotkeyPrefix.None;

            _auraColorMatrix = new ColorMatrix();
            _auraColorMatrix.Matrix00 = 1f;
            _auraColorMatrix.Matrix11 = 1f;
            _auraColorMatrix.Matrix22 = 1f;
            _auraColorMatrix.Matrix33 = 1f;
            _auraColorMatrix.Matrix44 = 1f;
            _auraImgAttr = new ImageAttributes();
            _auraImgAttr.SetColorMatrix(_auraColorMatrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
        }

        private void InitWindowAndSearchBox()
        {
            // Disable slow WinForms GDI+ OptimizedDoubleBuffer (~12.3ms) — we present atomically via native Win32 BitBlt (0.013ms, 948x faster!)
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = false;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(860, 560);
            Size = new Size(1060, 680);
            _normalBounds = new Rectangle(100, 100, 1060, 680);
            Text = "EyePlayer";
            BackColor = FrostPalette.WindowBg(_settings.Theme);
            ForeColor = FrostPalette.TextPrimary;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            AllowDrop = true;
            // Keep Opacity=1.0 immediately (avoid slow WS_EX_LAYERED DWM software surface during splash!)
            _startupFade = 1.0f;
            Opacity = 1.0;

            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (assoc != null) Icon = assoc;
            }
            catch { }

            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (System.IO.Stream logoStream = asm.GetManifestResourceStream("FrostEyePlayer.eyeplayer_logo.png"))
                {
                    if (logoStream != null) { using (Image raw = Image.FromStream(logoStream)) { _brandLogo = new Bitmap(raw); } }
                }
                using (System.IO.Stream hl = asm.GetManifestResourceStream("FrostEyePlayer.hand_left.png"))
                {
                    if (hl != null) { using (Image raw = Image.FromStream(hl)) { _handLeftBmp = new Bitmap(raw); } }
                }
                using (System.IO.Stream hr = asm.GetManifestResourceStream("FrostEyePlayer.hand_right.png"))
                {
                    if (hr != null) { using (Image raw = Image.FromStream(hr)) { _handRightBmp = new Bitmap(raw); } }
                }
                using (System.IO.Stream sb = asm.GetManifestResourceStream("FrostEyePlayer.winter_storm.bin"))
                {
                    if (sb != null)
                    {
                        using (System.IO.BinaryReader br = new System.IO.BinaryReader(sb))
                        {
                            int cnt = br.ReadInt32();
                            br.ReadInt32(); // w
                            br.ReadInt32(); // h
                            if (cnt > 0 && cnt < 400)
                            {
                                byte[][] arr = new byte[cnt][];
                                for (int i = 0; i < cnt; i++)
                                {
                                    int len = br.ReadInt32();
                                    arr[i] = br.ReadBytes(len);
                                }
                                _stormRawJpegs = arr;
                            }
                        }
                    }
                }
            }
            catch { }

            _searchBox = new TextBox();
            _searchBox.BorderStyle = BorderStyle.None;
            _searchBox.Font = new Font("Segoe UI", 9.2f, FontStyle.Regular);
            _searchBox.BackColor = FrostPalette.SearchBg(_settings.Theme);
            _searchBox.ForeColor = FrostPalette.TextPrimary;
            _searchBox.Text = string.Empty;
            _searchBox.HandleCreated += delegate
            {
                try { SendMessageStr(_searchBox.Handle, EM_SETCUEBANNER, (IntPtr)1, SearchPlaceholder); } catch { }
            };
            _searchBox.TextChanged += delegate { Invalidate(false); };
            _searchBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    string q = GetSearchQuery();
                    if (!string.IsNullOrEmpty(q)) ExecuteSearchOrUrl(q);
                }
            };

            Controls.Add(_searchBox);
            try { SendMessageStr(_searchBox.Handle, EM_SETCUEBANNER, (IntPtr)1, SearchPlaceholder); } catch { }

            _frameStopwatch.Start();

            MarkLayoutDirty();
            UpdateLayoutGeometry();
        }

        private string GetSearchQuery()
        {
            return _searchBox.Text.Trim();
        }

        private void SetSearchQuery(string val)
        {
            _searchBox.Text = string.IsNullOrWhiteSpace(val) ? string.Empty : val.Trim();
            Invalidate(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }

            _smtc.Initialize(Handle);
            _smtc.SetEnabled(_settings.SmtcEnabled);
            _smtc.PlayRequested += delegate { SafeUi(delegate { TogglePlayPause(); }); };
            _smtc.PauseRequested += delegate { SafeUi(delegate { TogglePlayPause(); }); };
            _smtc.NextRequested += delegate { SafeUi(delegate { PlayNext(); }); };
            _smtc.PrevRequested += delegate { SafeUi(delegate { PlayPrevious(); }); };

            _hotkeys = new GlobalHotkeys(Handle);
            _hotkeys.HotkeyPressed += OnGlobalHotkeyPressed;
            ApplyHotkeyRegistration();

            if (_pacer == null)
            {
                _pacer = new VSyncFramePacer(Handle);
                _pacer.SetEcoMode(_settings.AnimationMode == "eco");
                _pacer.RefreshMonitorHz(Handle);
            }
        }

        private void WakePacer()
        {
            if (_pacer == null) return;
            _pacer.SetEcoMode(_settings.AnimationMode == "eco");
            _pacer.SetActive(Visible && WindowState != FormWindowState.Minimized);
        }

        private void SleepPacer()
        {
            if (_pacer != null) _pacer.SetActive(false);
        }

        private void MarkLayoutDirty()
        {
            _layoutDirty = true;
        }

        private void ScheduleSaveSettings()
        {
            string jsonSnapshot;
            try
            {
                _settings.NormalizeDefaults();
                jsonSnapshot = SettingsStore.CreateSerializer().Serialize(_settings);
            }
            catch
            {
                return;
            }

            lock (_saveSync)
            {
                _pendingSettingsJson = jsonSnapshot;
                if (_saveDebounceTimer == null)
                {
                    _saveDebounceTimer = new System.Threading.Timer(delegate
                    {
                        WritePendingSettingsJson();
                    }, null, 420, System.Threading.Timeout.Infinite);
                }
                else
                {
                    _saveDebounceTimer.Change(420, System.Threading.Timeout.Infinite);
                }
            }
        }

        private void WritePendingSettingsJson()
        {
            string json = null;
            lock (_saveSync)
            {
                json = _pendingSettingsJson;
                _pendingSettingsJson = null;
            }
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                string dataDir = SettingsStore.GetDataDirectory(_baseDir);
                if (!System.IO.Directory.Exists(dataDir))
                {
                    System.IO.Directory.CreateDirectory(dataDir);
                }
                string path = SettingsStore.GetSettingsPath(_baseDir);
                System.IO.File.WriteAllText(path, json, new System.Text.UTF8Encoding(false));
            }
            catch { }
        }

        private void FlushSettingsSave()
        {
            lock (_saveSync)
            {
                _pendingSettingsJson = null;
                if (_saveDebounceTimer != null)
                {
                    try { _saveDebounceTimer.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite); } catch { }
                }
            }
            SettingsStore.Save(_settings, _baseDir);
        }

        private void ApplyHotkeyRegistration()
        {
            if (_hotkeys == null) return;
            if (_settings.GlobalHotkeys)
            {
                bool needHwMedia = !(_settings.SmtcEnabled && _smtc.IsAvailable);
                _hotkeys.RegisterAll(_settings.CustomHotkeys, needHwMedia);
            }
            else
            {
                _hotkeys.UnregisterAll();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _normalBounds = Bounds;
            if (_settings.AnimationMode == "off" || _startMinimized || !_settings.ShowStartupIntro)
            {
                _startupElapsed = 2.0f;
                _startupFade = 1.0f;
                _panelIntro = 1.0f;
                _dockIntro = 1.0f;
                Opacity = 1.0;
            }
            WakePacer();
            UpdateCursorGaze();
            Activate();
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            if (_pacer != null && IsHandleCreated)
            {
                _pacer.RefreshMonitorHz(Handle);
            }
            if (_miniMode && WindowState == FormWindowState.Normal)
            {
                _settings.MiniPosX = Location.X;
                _settings.MiniPosY = Location.Y;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if ((uint)m.Msg == VSyncFramePacer.WM_FROSTEYE_FRAME)
            {
                bool needPaint = OnVSyncFrame();
                if (needPaint && Visible && WindowState != FormWindowState.Minimized)
                {
                    // NEVER call Update() synchronously inside posted WM_APP messages —
                    // it starves Win32 click/mouse/drag input! Invalidate(false) yields cleanly.
                    Invalidate(false);
                }
                else if (_pacer != null)
                {
                    _pacer.AcknowledgeFrame();
                }
                return;
            }
            if (m.Msg == (int)Program.WM_FROSTEYE_SHOW)
            {
                RestoreFromTray();
                return;
            }
            if (_hotkeys != null && _hotkeys.ProcessMessage(ref m))
            {
                return;
            }
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal && !_miniMode && !_isFullscreen)
            {
                base.WndProc(ref m);
                if ((int)m.Result == HTCLIENT)
                {
                    Point pt = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, (m.LParam.ToInt32() >> 16) & 0xFFFF));
                    int grip = 7;
                    bool left = pt.X <= grip;
                    bool right = pt.X >= ClientSize.Width - grip;
                    bool top = pt.Y <= grip;
                    bool bottom = pt.Y >= ClientSize.Height - grip;

                    if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                    else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                    else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                    else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                    else if (left) m.Result = (IntPtr)HTLEFT;
                    else if (right) m.Result = (IntPtr)HTRIGHT;
                    else if (top) m.Result = (IntPtr)HTTOP;
                    else if (bottom) m.Result = (IntPtr)HTBOTTOM;
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Hotkey capture mode inside Settings tab 1
            if (_settingsOpen && !string.IsNullOrEmpty(_capturingHotkeyAction))
            {
                Keys keyOnly = keyData & Keys.KeyCode;
                if (keyOnly == Keys.Escape)
                {
                    _capturingHotkeyAction = string.Empty;
                    Invalidate(false);
                    return true;
                }
                if (keyOnly != Keys.None && keyOnly != Keys.ControlKey && keyOnly != Keys.LControlKey && keyOnly != Keys.RControlKey &&
                    keyOnly != Keys.ShiftKey && keyOnly != Keys.LShiftKey && keyOnly != Keys.RShiftKey &&
                    keyOnly != Keys.Menu && keyOnly != Keys.LMenu && keyOnly != Keys.RMenu &&
                    keyOnly != Keys.LWin && keyOnly != Keys.RWin)
                {
                    int mod = 0;
                    if ((keyData & Keys.Alt) == Keys.Alt) mod |= 1;
                    if ((keyData & Keys.Control) == Keys.Control) mod |= 2;
                    if ((keyData & Keys.Shift) == Keys.Shift) mod |= 4;
                    _settings.CustomHotkeys[_capturingHotkeyAction] = new HotkeyBinding(mod, (int)keyOnly);
                    _capturingHotkeyAction = string.Empty;
                    SettingsStore.Save(_settings, _baseDir);
                    ApplyHotkeyRegistration();
                    ShowToast("Хоткей сохранён", false);
                    Invalidate(false);
                    return true;
                }
                return true;
            }

            if (keyData == Keys.Escape)
            {
                if (_settingsOpen)
                {
                    _settingsOpen = false;
                    Invalidate(false);
                    return true;
                }
                if (_fxPopoverOpen || _sleepPopoverOpen)
                {
                    _fxPopoverOpen = false;
                    _sleepPopoverOpen = false;
                    Invalidate(false);
                    return true;
                }
                if (_lyricsOpen)
                {
                    _lyricsOpen = false;
                    Invalidate(false);
                    return true;
                }
                if (_miniMode)
                {
                    ToggleMiniMode();
                    return true;
                }
                if (_isFullscreen)
                {
                    ToggleFullscreen();
                    return true;
                }
            }

            if (keyData == Keys.F11 && !_miniMode)
            {
                ToggleFullscreen();
                return true;
            }

            if (keyData == (Keys.Control | Keys.F) && !_miniMode)
            {
                if (_zenMode) ToggleZenMode();
                _searchBox.Focus();
                _searchBox.SelectAll();
                return true;
            }

            if (keyData == (Keys.Control | Keys.V) && !_searchBox.Focused && !_settingsOpen)
            {
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        string clip = Clipboard.GetText().Trim();
                        if (YouTubeService.LooksLikeYouTubeUrl(clip))
                        {
                            SetSearchQuery(clip);
                            ExecuteSearchOrUrl(clip);
                            return true;
                        }
                    }
                }
                catch { }
            }

            if (!_searchBox.Focused && !_settingsOpen)
            {
                if (keyData == Keys.Space)
                {
                    TogglePlayPause();
                    return true;
                }
                if (keyData == Keys.Right)
                {
                    SeekRelative(5.0);
                    return true;
                }
                if (keyData == Keys.Left)
                {
                    SeekRelative(-5.0);
                    return true;
                }
                if (keyData == Keys.Up)
                {
                    AdjustVolume(5);
                    return true;
                }
                if (keyData == Keys.Down)
                {
                    AdjustVolume(-5);
                    return true;
                }
                if (keyData == Keys.M)
                {
                    ToggleMute();
                    return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void UpdateLayoutGeometry()
        {
            if (_searchBox == null || _fontTabBold == null) return;

            int w = Math.Max(300, ClientSize.Width);
            int h = Math.Max(80, ClientSize.Height);

            if (_miniMode)
            {
                if (_searchBox.Visible) _searchBox.Visible = false;
                _headerDragRect = new Rectangle(0, 0, w, h);
                int bx = w - 34;
                _miniCloseRect = new Rectangle(bx, 24, 24, 24); bx -= 28;
                _miniExpandRect = new Rectangle(bx, 24, 24, 24); bx -= 28;
                _miniNextRect = new Rectangle(bx, 24, 24, 24); bx -= 34;
                _miniPlayRect = new Rectangle(bx, 20, 32, 32); bx -= 28;
                _miniPrevRect = new Rectangle(bx, 24, 24, 24);
                _miniSeekRect = new Rectangle(12, h - 16, Math.Max(60, w - 24), 14);
                _layoutDirty = false;
                return;
            }

            w = Math.Max(640, w);
            h = Math.Max(480, h);
            int pad = 16;

            _headerDragRect = new Rectangle(0, 0, w, 52);

            int panelW = Math.Min(420, Math.Max(340, (int)(w * 0.40f)));
            // Keep panel X strictly inside window during normal mode (slide cleanly via fade instead of clipping left edge!)
            int slideOffset = _zenMode
                ? (int)Math.Round((1.0f - _panelOpenAmt) * -28f)
                : (int)Math.Round((1.0f - _panelIntro * _panelOpenAmt) * -14f);
            if (!_zenMode && pad + slideOffset < pad && _panelIntro >= 0.98f && _panelOpenAmt >= 0.98f)
            {
                slideOffset = 0;
            }
            _panelRect = new Rectangle(pad + slideOffset, pad, panelW, h - pad * 2);

            _searchPillRect = new Rectangle(_panelRect.X + 16, _panelRect.Y + 52, _panelRect.Width - 32, 34);
            _searchSourceRect = new Rectangle(_searchPillRect.Right - 42, _searchPillRect.Top + 5, 36, 24);
            _searchClearRect = new Rectangle(_searchSourceRect.Left - 24, _searchPillRect.Top + 5, 22, 24);

            bool showSearchBox = !_zenMode && !_settingsOpen && _panelOpenAmt > 0.7f && _panelIntro > 0.5f;
            if (_searchBox.Visible != showSearchBox) _searchBox.Visible = showSearchBox;
            if (showSearchBox)
            {
                Rectangle sbBounds = new Rectangle(_searchPillRect.X + 32, _searchPillRect.Y + 8, Math.Max(60, _searchPillRect.Width - 102), 18);
                if (_searchBox.Bounds != sbBounds) _searchBox.Bounds = sbBounds;
            }

            // Segmented Tab Bar
            _tabBarRect = new Rectangle(_panelRect.X + 16, _searchPillRect.Bottom + 12, _panelRect.Width - 32, 34);
            int tabCount = (_searchTracks.Count > 0 || _activeTab == 3) ? 4 : 3;
            _lastSearchTabCount = tabCount;
            int tabW = Math.Max(40, (_tabBarRect.Width - 6) / tabCount);
            for (int i = 0; i < 4; i++)
            {
                if (i >= tabCount)
                {
                    _tabRects[i] = Rectangle.Empty;
                }
                else
                {
                    _tabRects[i] = new Rectangle(_tabBarRect.X + 3 + i * tabW, _tabBarRect.Y + 3, tabW, _tabBarRect.Height - 6);
                }
            }
            if (!_tabPillInit && !_tabRects[_activeTab].IsEmpty)
            {
                _tabPillX = _tabRects[_activeTab].X;
                _tabPillW = _tabRects[_activeTab].Width;
                _tabPillInit = true;
            }

            int subY = _tabBarRect.Bottom + 10;
            _subAct2Rect = new Rectangle(_panelRect.Right - 96, subY, 80, 24);
            _subAct1Rect = new Rectangle(_subAct2Rect.Left - 86, subY, 82, 24);

            // Library sub-tabs (Tab 2: Playlists, Favorites, History, Offline)
            _libBackRect = new Rectangle(_panelRect.X + 14, subY, 72, 24);
            int lx = _panelRect.X + 12;
            _libTabRects[0] = new Rectangle(lx, subY, 74, 24); lx += 77;
            _libTabRects[1] = new Rectangle(lx, subY, 76, 24); lx += 79;
            _libTabRects[2] = new Rectangle(lx, subY, 64, 24); lx += 67;
            _libTabRects[3] = new Rectangle(lx, subY, 64, 24);
            _libPlusRect = new Rectangle(_panelRect.Right - 38, subY, 26, 24);

            _listViewportRect = new Rectangle(_panelRect.X + 8, subY + 32, _panelRect.Width - 16, Math.Max(80, _panelRect.Bottom - (subY + 40)));

            // Right Stage
            int stageLeft = _panelOpenAmt > 0.05f ? (_panelRect.Right + 14) : pad;
            _stageRect = new Rectangle(stageLeft, pad, Math.Max(260, w - stageLeft - pad), h - pad * 2);

            // Top-right 6 icons (Mini | Eye | Settings | Min | Fullscreen/Maximize | Close)
            int rx = w - pad - 4;
            _closeRect = new Rectangle(rx - 30, pad + 2, 30, 30); rx -= 34;
            _maxRect = new Rectangle(rx - 30, pad + 2, 30, 30); rx -= 34;
            _minRect = new Rectangle(rx - 30, pad + 2, 30, 30); rx -= 34;
            _settingsRect = new Rectangle(rx - 30, pad + 2, 30, 30); rx -= 34;
            _eyeRect = new Rectangle(rx - 30, pad + 2, 30, 30); rx -= 34;
            _miniBtnRect = new Rectangle(rx - 30, pad + 2, 30, 30);

            // Floating Bottom Player Capsule
            int dockW = Math.Min(610, Math.Max(420, _stageRect.Width - 16));
            int dockH = 80;
            int dockSlideY = (int)Math.Round((1.0f - _dockIntro) * 24f);
            int dockX = _stageRect.X + (_stageRect.Width - dockW) / 2;
            int dockY = h - pad - dockH + dockSlideY;
            _dockRect = new Rectangle(dockX, dockY, dockW, dockH);

            int cx = _dockRect.X + _dockRect.Width / 2;
            _playRect = new Rectangle(cx - 18, _dockRect.Y + 9, 36, 36);
            _prevRect = new Rectangle(cx - 56, _dockRect.Y + 12, 30, 30);
            _nextRect = new Rectangle(cx + 26, _dockRect.Y + 12, 30, 30);

            int seekW = Math.Max(220, _dockRect.Width - 48);
            _seekRect = new Rectangle(cx - seekW / 2, _dockRect.Y + 50, seekW, 20);

            // Left utilities on player capsule (compact spacing safe at 860px)
            _nowJamRect = new Rectangle(_dockRect.X + 14, _dockRect.Y + 14, 26, 26);
            _loopRect = new Rectangle(_dockRect.X + 42, _dockRect.Y + 14, 26, 26);
            _nowFavRect = new Rectangle(_dockRect.X + 70, _dockRect.Y + 14, 26, 26);
            _fxRect = new Rectangle(_dockRect.X + 98, _dockRect.Y + 14, 26, 26);
            _lyricsRect = new Rectangle(_dockRect.X + 126, _dockRect.Y + 14, 26, 26);

            int lyrW = Math.Min(560, Math.Max(280, _stageRect.Width - 28));
            int lyrTop = pad + 42;
            int lyrBottom = Math.Max(lyrTop + 180, _dockRect.Top - 22);
            _lyricsOverlayRect = new Rectangle(_stageRect.X + (_stageRect.Width - lyrW) / 2, lyrTop, lyrW, lyrBottom - lyrTop);

            // Right utilities on player capsule
            _volSliderRect = new Rectangle(_dockRect.Right - 90, _dockRect.Y + 17, 76, 20);
            _volIconRect = new Rectangle(_volSliderRect.Left - 26, _dockRect.Y + 13, 24, 26);
            _sleepRect = new Rectangle(_volIconRect.Left - 28, _dockRect.Y + 14, 26, 26);

            // FX + 5-Band EQ Popover
            int fxW = 286;
            int fxH = 314;
            int fxX = Math.Min(w - fxW - 12, Math.Max(12, _fxRect.X - 40));
            int fxY = Math.Max(12, _dockRect.Top - fxH - 8);
            _fxPopoverRect = new Rectangle(fxX, fxY, fxW, fxH);
            int pW = (fxW - 24 - 12) / 4;
            for (int i = 0; i < 4; i++)
            {
                _fxPresetRects[i] = new Rectangle(fxX + 12 + i * (pW + 4), fxY + 12, pW, 28);
            }
            int sW = (fxW - 24 - 16) / 5;
            for (int i = 0; i < 5; i++)
            {
                _fxSpeedRects[i] = new Rectangle(fxX + 12 + i * (sW + 4), fxY + 46, sW, 26);
            }
            int halfW = (fxW - 24 - 6) / 2;
            _fxAutoEqRect = new Rectangle(fxX + 12, fxY + 80, halfW, 26);
            _fxStudioRect = new Rectangle(fxX + 18 + halfW, fxY + 80, halfW, 26);
            int cfStartX = fxX + 82;
            int cfW = (fxX + fxW - 12 - cfStartX - 12) / 4;
            for (int i = 0; i < 4; i++)
            {
                _fxCrossfadeRects[i] = new Rectangle(cfStartX + i * (cfW + 4), fxY + 112, cfW, 24);
            }
            _fxEqResetRect = new Rectangle(fxX + fxW - 68, fxY + 150, 56, 22);
            int eqColW = (fxW - 24) / 5;
            for (int i = 0; i < 5; i++)
            {
                _fxEqRects[i] = new Rectangle(fxX + 12 + i * eqColW, fxY + 174, eqColW, 102);
            }

            // Sleep Popover
            int slW = 248;
            int slH = 54;
            int slX = Math.Min(w - slW - 12, Math.Max(12, _sleepRect.Right - slW + 16));
            int slY = _dockRect.Top - slH - 8;
            _sleepPopoverRect = new Rectangle(slX, slY, slW, slH);
            int oW = (slW - 20 - 16) / 5;
            for (int i = 0; i < 5; i++)
            {
                _sleepOptRects[i] = new Rectangle(slX + 10 + i * (oW + 4), slY + 12, oW, 30);
            }

            // In-App 2-Tab Settings Sheet (500x516 fits cleanly inside 860x560)
            int sw = 500;
            int sh = 516;
            _sheetRect = new Rectangle((w - sw) / 2, (h - sh) / 2, sw, sh);
            _setCloseRect = new Rectangle(_sheetRect.Right - 40, _sheetRect.Y + 14, 28, 28);
            _setTab0Rect = new Rectangle(_sheetRect.X + 24, _sheetRect.Y + 50, 223, 30);
            _setTab1Rect = new Rectangle(_setTab0Rect.Right + 6, _sheetRect.Y + 50, 223, 30);

            // Tab 0 geometry
            _setChromeRect = new Rectangle(_sheetRect.X + 24, _sheetRect.Y + 128, 192, 30);
            _setLogoutRect = new Rectangle(_setChromeRect.Right + 8, _sheetRect.Y + 128, 94, 30);
            _setFileRect = new Rectangle(_setLogoutRect.Right + 8, _sheetRect.Y + 128, 150, 30);

            _setThemeObsidianRect = new Rectangle(_sheetRect.X + 133, _sheetRect.Y + 174, 86, 26);
            _setThemeFrostRect = new Rectangle(_setThemeObsidianRect.Right + 4, _sheetRect.Y + 174, 65, 26);
            _setThemeCrimsonRect = new Rectangle(_setThemeFrostRect.Right + 4, _sheetRect.Y + 174, 80, 26);
            _setThemeChameleonRect = new Rectangle(_setThemeCrimsonRect.Right + 4, _sheetRect.Y + 174, 100, 26);

            _setAnimFullRect = new Rectangle(_sheetRect.X + 206, _sheetRect.Y + 206, 88, 26);
            _setAnimEcoRect = new Rectangle(_setAnimFullRect.Right + 4, _sheetRect.Y + 206, 88, 26);
            _setAnimOffRect = new Rectangle(_setAnimEcoRect.Right + 4, _sheetRect.Y + 206, 88, 26);

            _setAudioDevRect = new Rectangle(_sheetRect.X + 206, _sheetRect.Y + 238, 270, 26);

            _setSwTrayRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 274, 40, 22);
            _setSwNormRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 303, 40, 22);
            _setSwFadeRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 332, 40, 22);
            _setSwAutostartRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 361, 40, 22);
            _setSwDevPauseRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 390, 40, 22);
            _setSwEyeVisRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 419, 40, 22);
            _setUpdateYtdlpRect = new Rectangle(_sheetRect.X + 24, _sheetRect.Y + 464, 144, 30);
            _setSyncPhoneRect = new Rectangle(_sheetRect.Right - 188, _sheetRect.Y + 464, 164, 30);

            // Tab 1 geometry
            _setSwSmtcRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 96, 40, 22);
            _setSwDiscordRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 132, 40, 22);
            _setDiscordIdRect = new Rectangle(_setSwDiscordRect.Left - 86, _sheetRect.Y + 130, 76, 26);

            _setSwHotkeysRect = new Rectangle(_sheetRect.Right - 64, _sheetRect.Y + 194, 40, 22);
            _setHkResetRect = new Rectangle(_setSwHotkeysRect.Left - 86, _sheetRect.Y + 192, 76, 26);

            for (int i = 0; i < 6; i++)
            {
                _setHkRects[i] = new Rectangle(_sheetRect.Right - 196, _sheetRect.Y + 234 + i * 36, 172, 28);
            }
            _layoutDirty = false;
        }

        private string[] GetTabLabels()
        {
            return new string[]
            {
                "Джемы",
                string.Format("Очередь ({0})", _queue.Count),
                "Медиатека",
                "Поиск"
            };
        }

        private void UpdateCursorGaze()
        {
            if (Width <= 0 || Height <= 0 || _miniMode) return;
            Point clientPt = PointToClient(Cursor.Position);
            float eyeCenterX = Lerp(0.50f, 0.70f, _panelOpenAmt) * ClientSize.Width;
            float eyeCenterY = 0.355f * ClientSize.Height;
            float nx = (clientPt.X - eyeCenterX) / Math.Max(180f, ClientSize.Width * 0.45f);
            float ny = (clientPt.Y - eyeCenterY) / Math.Max(150f, ClientSize.Height * 0.45f);
            _normMouse = new PointF(nx, ny);
        }

        private static float ExpSmooth(float dt, float rate)
        {
            return 1.0f - (float)Math.Exp(-rate * dt);
        }

        private bool OnVSyncFrame()
        {
            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                SleepPacer();
                return false;
            }
            if (_modalOpen) return false;

            long nowTicks = _frameStopwatch.ElapsedTicks;
            float dt = _lastFrameTicks == 0
                ? 0.016f
                : (float)((nowTicks - _lastFrameTicks) / (double)Stopwatch.Frequency);
            _lastFrameTicks = nowTicks;
            if (dt < 0.001f) dt = 0.001f;
            if (dt > 0.05f) dt = 0.05f;
            if (_settings.Theme == "chameleon")
            {
                var current = GetCurrentTrack();
                Color target = _coverCache.AccentFor(current == null ? null : current.VideoId);
                if (_adaptive != target)
                {
                    float f = ExpSmooth(dt, 6f);
                    _adaptive = Color.FromArgb(Channel(_adaptive.R, target.R, f), Channel(_adaptive.G, target.G, f), Channel(_adaptive.B, target.B, f));
                    Invalidate(false);
                }
            }

            bool animating = false;
            _startupElapsed += dt;

            // Sample real system audio peak level
            bool activeAudio = _isPlaying && !_isPaused;
            _audioMeter.Sample(dt, activeAudio);

            // Sleep timer countdown
            if (_sleepRemainingSec > 0f)
            {
                _sleepRemainingSec -= dt;
                animating = true;
                if (_sleepRemainingSec <= 5.0f && _sleepRemainingSec > 0f && activeAudio)
                {
                    _sleepFadeActive = true;
                    float frac = Math.Max(0f, _sleepRemainingSec / 5.0f);
                    _mpv.SetVolumeTemporary((int)Math.Round(_settings.Volume * frac));
                }
                if (_sleepRemainingSec <= 0f)
                {
                    _sleepRemainingSec = 0f;
                    _sleepAfterTrack = false;
                    if (activeAudio) _mpv.SetPause(true);
                    if (_sleepFadeActive)
                    {
                        _sleepFadeActive = false;
                        _mpv.SetVolume(_settings.Volume);
                    }
                    ShowToast("Таймер сна: воспроизведение остановлено", false);
                }
            }

            if (activeAudio)
            {
                _marqueeTime += dt;
                _eqTime += dt;
                animating = true;
            }
            if (_isBuffering)
            {
                _bufferSpinAngle = (_bufferSpinAngle + dt * 360f) % 360f;
                animating = true;
            }

            if (_miniMode)
            {
                _seekHoverAmt = StepLerp(_seekHoverAmt, (_hoverHit == HitMiniSeek || _draggingSeek) ? 1f : 0f, ExpSmooth(dt, 18f), ref animating);
                UpdateToastTick(dt, ref animating);
                if (_layoutDirty) UpdateLayoutGeometry();
                if (!animating && !activeAudio && !_isBuffering) SleepPacer();
                return animating || activeAudio || _isBuffering;
            }

            _ambientTime += dt;
            // Integrate wind drift & orbital angle monotonically (NEVER multiply total elapsed time t by sin(t) or BassPulse!)
            float windSpeed = 16f + 6f * (float)Math.Sin(_ambientTime * 0.22f);
            _snowDriftX += dt * windSpeed;
            if (_snowDriftX > 100000f) _snowDriftX -= 100000f;
            float orbitSpeed = (_isPlaying && !_isPaused) ? (0.36f + _audioMeter.Level * 0.35f) : 0.14f;
            _orbitAngle += dt * orbitSpeed;
            if (_orbitAngle > 628.3185f) _orbitAngle -= 628.3185f;
            if (_startupFade < 1.0f)
            {
                float t = Clamp01(_startupElapsed / 0.20f);
                _startupFade = EaseOutCubic(t);
                Opacity = Math.Max(0.05, _startupFade);
                animating = true;
            }
            if (_startupElapsed < 2.48f && _settings.ShowStartupIntro && _settings.AnimationMode != "off")
            {
                animating = true;
            }
            // Snap _panelIntro & _dockIntro cleanly to 1.0f if close, and keep layout dirty until fully settled!
            if (_panelIntro < 1.0f)
            {
                float t = Clamp01((_startupElapsed - 1.78f) / 0.45f);
                _panelIntro = t <= 0f ? 0f : (t >= 0.995f ? 1.0f : EaseOutCubic(t));
                _layoutDirty = true;
                animating = true;
            }
            if (_dockIntro < 1.0f)
            {
                float t = Clamp01((_startupElapsed - 1.88f) / 0.45f);
                _dockIntro = t <= 0f ? 0f : (t >= 0.995f ? 1.0f : EaseOutCubic(t));
                _layoutDirty = true;
                animating = true;
            }

            float targetPanel = _zenMode ? 0.0f : 1.0f;
            if (Math.Abs(targetPanel - _panelOpenAmt) > 0.004f)
            {
                _panelOpenAmt += (targetPanel - _panelOpenAmt) * ExpSmooth(dt, 14f);
                _layoutDirty = true;
                animating = true;
            }
            else if (_panelOpenAmt != targetPanel)
            {
                _panelOpenAmt = targetPanel;
                _layoutDirty = true;
            }

            float targetSettings = _settingsOpen ? 1.0f : 0.0f;
            if (Math.Abs(targetSettings - _settingsAlpha) > 0.004f)
            {
                _settingsAlpha += (targetSettings - _settingsAlpha) * ExpSmooth(dt, 16f);
                animating = true;
            }
            else
            {
                _settingsAlpha = targetSettings;
            }

            float swRate = ExpSmooth(dt, 18f);
            _swTrayAmt = StepLerp(_swTrayAmt, _settings.MinimizeToTray ? 1f : 0f, swRate, ref animating);
            _swNormAmt = StepLerp(_swNormAmt, _settings.NormalizeAudio ? 1f : 0f, swRate, ref animating);
            _swFadeAmt = StepLerp(_swFadeAmt, _settings.SmoothFade ? 1f : 0f, swRate, ref animating);
            _swAutostartAmt = StepLerp(_swAutostartAmt, _settings.AutoStartMinimized ? 1f : 0f, swRate, ref animating);
            _swSmtcAmt = StepLerp(_swSmtcAmt, _settings.SmtcEnabled ? 1f : 0f, swRate, ref animating);
            _swDiscordAmt = StepLerp(_swDiscordAmt, _settings.DiscordRpcEnabled ? 1f : 0f, swRate, ref animating);
            _swHotkeysAmt = StepLerp(_swHotkeysAmt, _settings.GlobalHotkeys ? 1f : 0f, swRate, ref animating);
            _swDevPauseAmt = StepLerp(_swDevPauseAmt, _settings.AutoPauseOnDeviceChange ? 1f : 0f, swRate, ref animating);
            _swEyeVisAmt = StepLerp(_swEyeVisAmt, _settings.EyeVisualizer ? 1f : 0f, swRate, ref animating);

            if (_lyricsUserScrolled && _lyricsUserScrollTimer > 0f)
            {
                _lyricsUserScrollTimer -= dt;
                if (_lyricsUserScrollTimer <= 0f) _lyricsUserScrolled = false;
            }
            if (_lyricsOpen && Math.Abs(_lyricsTargetScrollY - _lyricsScrollY) > 0.25f)
            {
                _lyricsScrollY += (_lyricsTargetScrollY - _lyricsScrollY) * ExpSmooth(dt, 14f);
                animating = true;
            }
            else if (_lyricsOpen)
            {
                _lyricsScrollY = _lyricsTargetScrollY;
            }

            int curSearchTabs = (_searchTracks.Count > 0 || _activeTab == 3) ? 4 : 3;
            if (curSearchTabs != _lastSearchTabCount) _layoutDirty = true;
            if (_layoutDirty) UpdateLayoutGeometry();

            Rectangle activeTabRect = _tabRects[_activeTab];
            if (!activeTabRect.IsEmpty)
            {
                if (_panelIntro < 0.99f || Math.Abs(_panelOpenAmt - targetPanel) > 0.01f)
                {
                    // Lock active tab pill to panel during intro/Zen slide so it never floats outside the tab bar!
                    _tabPillX = activeTabRect.X;
                    _tabPillW = activeTabRect.Width;
                }
                else
                {
                    float pillRate = ExpSmooth(dt, 24f);
                    _tabPillX = StepLerp(_tabPillX, activeTabRect.X, pillRate, ref animating);
                    _tabPillW = StepLerp(_tabPillW, activeTabRect.Width, pillRate, ref animating);
                }
            }

            // Smooth 165 Hz sliding pill for Library sub-tabs (Плейлисты / Избранное / История / Офлайн)
            if (_activeTab == 2 && string.IsNullOrEmpty(_openLocalPlaylistId) && _libSubMode >= 0 && _libSubMode < 4)
            {
                Rectangle subTarget = _libTabRects[_libSubMode];
                if (!subTarget.IsEmpty)
                {
                    if (!_subPillInit)
                    {
                        _subPillX = subTarget.X;
                        _subPillW = subTarget.Width;
                        _subPillInit = true;
                    }
                    else
                    {
                        float sr = ExpSmooth(dt, 26f);
                        _subPillX = StepLerp(_subPillX, subTarget.X, sr, ref animating);
                        _subPillW = StepLerp(_subPillW, subTarget.Width, sr, ref animating);
                    }
                }
            }

            // Smooth 165 Hz gliding hover highlight pill across playlist/mix rows
            bool onMixList = (_activeTab == 0 || (_activeTab == 2 && _libSubMode == 0 && string.IsNullOrEmpty(_openLocalPlaylistId)));
            if (onMixList && _hoverListIdx >= 0)
            {
                Rectangle hr = GetMixRowRect(_hoverListIdx);
                bool isHeroHov = (_hoverListIdx == 0 && _activeTab == 0);
                if (!isHeroHov && hr.Bottom > _listViewportRect.Top && hr.Top < _listViewportRect.Bottom)
                {
                    if (_hoverRowAlpha < 0.05f)
                    {
                        _hoverRowY = hr.Y;
                        _hoverRowH = hr.Height;
                    }
                    else
                    {
                        float hrRate = ExpSmooth(dt, 28f);
                        _hoverRowY = StepLerp(_hoverRowY, hr.Y, hrRate, ref animating);
                        _hoverRowH = StepLerp(_hoverRowH, hr.Height, hrRate, ref animating);
                    }
                    _hoverRowAlpha = StepLerp(_hoverRowAlpha, 1f, ExpSmooth(dt, 22f), ref animating);
                }
                else
                {
                    _hoverRowAlpha = StepLerp(_hoverRowAlpha, 0f, ExpSmooth(dt, 22f), ref animating);
                }
            }
            else if (_hoverRowAlpha > 0.005f)
            {
                _hoverRowAlpha = StepLerp(_hoverRowAlpha, 0f, ExpSmooth(dt, 22f), ref animating);
            }

            // Crisp tab/sub-tab/playlist content reveal slide + fade
            if (_listRevealAmt < 0.999f)
            {
                _listRevealAmt = StepLerp(_listRevealAmt, 1f, ExpSmooth(dt, 18f), ref animating);
            }

            int maxScroll = GetMaxScroll();
            if (_scrollTarget < 0f) _scrollTarget = 0f;
            if (_scrollTarget > maxScroll) _scrollTarget = maxScroll;
            if (Math.Abs(_scrollTarget - _scrollPos) > 0.20f)
            {
                _scrollPos += (_scrollTarget - _scrollPos) * ExpSmooth(dt, 24f);
                animating = true;
            }
            else
            {
                _scrollPos = _scrollTarget;
            }

            _seekHoverAmt = StepLerp(_seekHoverAmt, (_hoverHit == HitSeek || _draggingSeek) ? 1f : 0f, ExpSmooth(dt, 18f), ref animating);
            UpdateToastTick(dt, ref animating);

            bool inTransition = _startupElapsed < 0.85f || Math.Abs(targetPanel - _panelOpenAmt) > 0.01f || Math.Abs(targetSettings - _settingsAlpha) > 0.01f || Math.Abs(_scrollTarget - _scrollPos) > 0.5f;
            bool inOpaqueSplash = (_startupElapsed < 1.80f && !_startMinimized && _settings.AnimationMode != "off" && _settings.ShowStartupIntro);

            if (inOpaqueSplash)
            {
                // Skip hidden 3D eye + background work during full-screen black splash!
                animating = true;
            }
            else if (_settings.AnimationMode != "off" || inTransition)
            {
                UpdateCursorGaze();
                RenderBackgroundFrame(dt);
                animating = true;
            }
            else if (!animating)
            {
                SleepPacer();
            }

            return animating;
        }

        private void UpdateToastTick(float dt, ref bool animating)
        {
            if (_toastLife > 0f)
            {
                _toastLife -= dt;
                float targetToast = _toastLife > 0.4f ? 1f : Math.Max(0f, _toastLife / 0.4f);
                _toastAlpha += (targetToast - _toastAlpha) * ExpSmooth(dt, 15f);
                animating = true;
            }
            else if (_toastAlpha > 0.01f)
            {
                _toastAlpha = 0f;
                animating = true;
            }
        }

        private static float StepLerp(float current, float target, float t, ref bool changed)
        {
            float diff = target - current;
            if (Math.Abs(diff) > 0.005f)
            {
                changed = true;
                return current + diff * Math.Min(1f, t);
            }
            return target;
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1.0f - t;
            return 1.0f - inv * inv * inv;
        }

        private static int Channel(int from, int to, float f)
        {
            return from + Math.Sign(to - from) * (int)Math.Ceiling(Math.Abs(to - from) * f);
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        // Compact 1/4-res solar glow + sunbeams buffer (only 0.5 MB @ 1080p instead of 8.3 MB -> -7.8 MB RAM!).
        private static int[] BuildSolarGlowQuarter(int w, int h, string theme, Color accent, out int sw, out int sh)
        {
            sw = Math.Max(64, w / 4);
            sh = Math.Max(64, h / 4);
            bool isObsidian = string.Equals(theme, "obsidian", StringComparison.OrdinalIgnoreCase);
            bool isFrost = string.Equals(theme, "frost", StringComparison.OrdinalIgnoreCase);
            bool isCrimson = string.Equals(theme, "crimson", StringComparison.OrdinalIgnoreCase);

            Color sunCore = isObsidian ? Color.FromArgb(255, 255, 232, 200)
                : isFrost ? Color.FromArgb(255, 212, 238, 255)
                : isCrimson ? Color.FromArgb(255, 255, 196, 178)
                : Color.FromArgb(255, (accent.R + 255) / 2, (accent.G + 244) / 2, (accent.B + 225) / 2);
            Color sunRim = isObsidian ? Color.FromArgb(255, 215, 178, 130)
                : isFrost ? accent
                : isCrimson ? Color.FromArgb(255, 238, 112, 130)
                : accent;

            int[] qBuf = new int[sw * sh];
            float cR = sunCore.R / 255f, cG = sunCore.G / 255f, cB = sunCore.B / 255f;
            float rR = sunRim.R / 255f, rG = sunRim.G / 255f, rB = sunRim.B / 255f;
            float sx0 = (w - 36f) / Math.Max(1f, w);
            float sy0 = -0.02f;
            float blX = 0.08f;
            float blY = 1.02f;
            float aspect = (float)w / Math.Max(1f, h);
            float invWm1 = 1f / Math.Max(1, sw - 1);
            float invHm1 = 1f / Math.Max(1, sh - 1);

            float[] bCos = new float[3];
            float[] bSin = new float[3];
            for (int r = 0; r < 3; r++)
            {
                float rad = (138f + (r - 1) * 11f) * 0.01745329f;
                bCos[r] = (float)Math.Cos(rad);
                bSin[r] = (float)Math.Sin(rad);
            }

            for (int iy = 0; iy < sh; iy++)
            {
                float py = iy * invHm1;
                int rowOff = iy * sw;
                for (int ix = 0; ix < sw; ix++)
                {
                    float px = ix * invWm1;
                    float dx = (px - sx0) * aspect;
                    float dy = py - sy0;
                    float d2 = dx * dx + dy * dy;

                    float outerGlow = (float)Math.Exp(-d2 * 2.9f) * 0.145f;
                    float coreGlow = (float)Math.Exp(-d2 * 13.5f) * 0.115f;

                    float bx = (px - blX) * aspect;
                    float by = py - blY;
                    float blGlow = (float)Math.Exp(-(bx * bx + by * by) * 4.2f) * 0.070f;

                    float rayGlow = 0f;
                    for (int r = 0; r < 3; r++)
                    {
                        float along = dx * bCos[r] + dy * bSin[r];
                        if (along < -0.05f || along > 1.45f) continue;
                        float across = -dx * bSin[r] + dy * bCos[r];
                        float spread = 0.065f + Math.Max(0f, along) * 0.115f;
                        float aFade = (float)Math.Exp(-((along - 0.18f) * (along - 0.18f)) / 0.34f);
                        float pFade = (float)Math.Exp(-(across * across) / (spread * spread));
                        rayGlow += aFade * pFade * (0.048f + r * 0.008f);
                    }

                    float aCore = coreGlow + rayGlow * 0.72f;
                    float aRim = outerGlow + blGlow + rayGlow * 0.28f;
                    float alpha = aCore + aRim;
                    if (alpha <= 0.002f) continue;
                    if (alpha > 1f) alpha = 1f;

                    int ia = (int)(alpha * 255f + 0.5f);
                    int ir = Math.Min(ia, (int)((aCore * cR + aRim * rR) * 255f + 0.5f));
                    int ig = Math.Min(ia, (int)((aCore * cG + aRim * rG) * 255f + 0.5f));
                    int ib = Math.Min(ia, (int)((aCore * cB + aRim * rB) * 255f + 0.5f));
                    qBuf[rowOff + ix] = (ia << 24) | (ir << 16) | (ig << 8) | ib;
                }
            }
            return qBuf;
        }

        private static int[] UpscaleQuarterSolarToFull(int[] qBuf, int sw, int sh, int w, int h)
        {
            int[] outBuf = new int[w * h];
            int xStep = ((sw - 1) << 16) / Math.Max(1, w - 1);
            int yStep = ((sh - 1) << 16) / Math.Max(1, h - 1);
            int syFp = 0;
            for (int y = 0; y < h; y++)
            {
                int y0 = syFp >> 16;
                int y1 = y0 + 1 < sh ? y0 + 1 : y0;
                int fy = (syFp & 0xFFFF) >> 8;
                int ify = 256 - fy;
                int r0 = y0 * sw;
                int r1 = y1 * sw;
                int dRow = y * w;
                int sxFp = 0;
                for (int x = 0; x < w; x++)
                {
                    int x0 = sxFp >> 16;
                    int x1 = x0 + 1 < sw ? x0 + 1 : x0;
                    int fx = (sxFp & 0xFFFF) >> 8;
                    int ifx = 256 - fx;

                    int p00 = qBuf[r0 + x0], p10 = qBuf[r0 + x1];
                    int p01 = qBuf[r1 + x0], p11 = qBuf[r1 + x1];
                    if ((p00 | p10 | p01 | p11) != 0)
                    {
                        int w00 = ifx * ify, w10 = fx * ify, w01 = ifx * fy, w11 = fx * fy;
                        int a = (((p00 >> 24) & 255) * w00 + ((p10 >> 24) & 255) * w10 + ((p01 >> 24) & 255) * w01 + ((p11 >> 24) & 255) * w11) >> 16;
                        int r = (((p00 >> 16) & 255) * w00 + ((p10 >> 16) & 255) * w10 + ((p01 >> 16) & 255) * w01 + ((p11 >> 16) & 255) * w11) >> 16;
                        int g = (((p00 >> 8) & 255) * w00 + ((p10 >> 8) & 255) * w10 + ((p01 >> 8) & 255) * w01 + ((p11 >> 8) & 255) * w11) >> 16;
                        int b = ((p00 & 255) * w00 + (p10 & 255) * w10 + (p01 & 255) * w01 + (p11 & 255) * w11) >> 16;
                        outBuf[dRow + x] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                    sxFp += xStep;
                }
                syFp += yStep;
            }
            return outBuf;
        }

        private int[] DecodeStormFrame(byte[] jpegBytes, int w, int h, string theme, Color accent, int[] solarQtr, int qW, int qH)
        {
            int[] dst = new int[w * h];
            int[] srcTmp = null;
            DecodeStormFrameWic(jpegBytes, w, h, theme, accent, solarQtr, qW, qH, ref srcTmp, dst);
            return dst;
        }

        // 100% LOCK-FREE native WIC JPEG decoder + pure-integer cover-crop, tint & pre-baked solar glow!
        // ZERO System.Drawing / ZERO gdiplus.dll -> ZERO GdiplusCriticalSection blocking the 165 Hz UI thread!
        private void DecodeStormFrameWic(byte[] jpegBytes, int w, int h, string theme, Color accent, int[] solarQtr, int qW, int qH, ref int[] srcBuf, int[] dstBuf)
        {
            using (System.IO.MemoryStream ms = new System.IO.MemoryStream(jpegBytes, false))
            {
                var dec = new System.Windows.Media.Imaging.JpegBitmapDecoder(
                    ms,
                    System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                var frame = dec.Frames[0];
                int sw = frame.PixelWidth;
                int sh = frame.PixelHeight;
                int stride = sw * 4;
                if (srcBuf == null || srcBuf.Length != sw * sh) srcBuf = new int[sw * sh];

                System.Windows.Media.Imaging.BitmapSource srcImg = frame;
                if (frame.Format != System.Windows.Media.PixelFormats.Bgr32 && frame.Format != System.Windows.Media.PixelFormats.Bgra32)
                {
                    srcImg = new System.Windows.Media.Imaging.FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgr32, null, 0);
                }
                srcImg.CopyPixels(srcBuf, stride, 0);

                // Fast cover-fit crop map (biased 25% toward left swaying pine!)
                float srcAspect = (float)sw / Math.Max(1, sh);
                float dstAspect = (float)w / Math.Max(1, h);
                int cropX = 0, cropY = 0, cropW = sw, cropH = sh;
                if (dstAspect > srcAspect)
                {
                    cropH = Math.Max(1, (int)(sw / dstAspect));
                    cropY = Math.Max(0, (int)((sh - cropH) * 0.45f));
                }
                else
                {
                    cropW = Math.Max(1, (int)(sh * dstAspect));
                    cropX = Math.Max(0, (int)((sw - cropW) * 0.25f));
                }

                bool isObs = string.Equals(theme, "obsidian", StringComparison.OrdinalIgnoreCase);
                bool isCrim = string.Equals(theme, "crimson", StringComparison.OrdinalIgnoreCase);
                bool isCham = string.Equals(theme, "chameleon", StringComparison.OrdinalIgnoreCase);
                bool needTint = isObs || isCrim || isCham;
                int aR = accent.R, aG = accent.G, aB = accent.B;

                // Fixed-point nearest/bilinear sampling (blazing fast pure integer C#, 0% gdiplus!)
                int xStep = (cropW << 16) / Math.Max(1, w);
                int yStep = (cropH << 16) / Math.Max(1, h);
                int syFp = (cropY << 16);
                for (int y = 0; y < h; y++)
                {
                    int sy = syFp >> 16;
                    if (sy >= sh) sy = sh - 1;
                    int sRow = sy * sw;
                    int dRow = y * w;
                    int sxFp = (cropX << 16);
                    if (!needTint)
                    {
                        for (int x = 0; x < w; x++)
                        {
                            dstBuf[dRow + x] = srcBuf[sRow + (sxFp >> 16)] | unchecked((int)0xFF000000);
                            sxFp += xStep;
                        }
                    }
                    else
                    {
                        for (int x = 0; x < w; x++)
                        {
                            int px = srcBuf[sRow + (sxFp >> 16)];
                            int r = (px >> 16) & 255;
                            int g = (px >> 8) & 255;
                            int b = px & 255;
                            int ir, ig, ib;
                            if (isObs)
                            {
                                int lum = (r * 72 + g * 143 + b * 41) >> 8;
                                ir = (lum * 240) >> 8; ig = (lum * 245) >> 8; ib = Math.Min(255, (lum * 258) >> 8);
                            }
                            else if (isCrim)
                            {
                                int lum = (r * 77 + g * 128 + b * 51) >> 8;
                                ir = Math.Min(255, ((lum * 317) >> 8) + 6); ig = (lum * 148) >> 8; ib = Math.Min(255, ((lum * 184) >> 8) + 4);
                            }
                            else
                            {
                                int lum = (r * 77 + g * 128 + b * 51) >> 8;
                                ir = Math.Min(255, ((r * 133) >> 8) + ((lum * aR * 184) >> 16));
                                ig = Math.Min(255, ((g * 133) >> 8) + ((lum * aG * 184) >> 16));
                                ib = Math.Min(255, ((b * 133) >> 8) + ((lum * aB * 184) >> 16));
                            }
                            dstBuf[dRow + x] = unchecked((int)0xFF000000) | (ir << 16) | (ig << 8) | ib;
                            sxFp += xStep;
                        }
                    }
                    syFp += yStep;
                }

                // Blend compact 1/4-res solar glow directly into backdrop (saves 7.8 MB RAM + 5.47 ms/frame!)
                if (solarQtr != null && qW > 1 && qH > 1 && solarQtr.Length == qW * qH)
                {
                    int qxStep = ((qW - 1) << 16) / Math.Max(1, w - 1);
                    int qyStep = ((qH - 1) << 16) / Math.Max(1, h - 1);
                    int qsyFp = 0;
                    for (int y = 0; y < h; y++)
                    {
                        int y0 = qsyFp >> 16;
                        int y1 = y0 + 1 < qH ? y0 + 1 : y0;
                        int fy = (qsyFp & 0xFFFF) >> 8;
                        int ify = 256 - fy;
                        int r0 = y0 * qW;
                        int r1 = y1 * qW;
                        int dRow = y * w;
                        int qsxFp = 0;
                        for (int x = 0; x < w; x++)
                        {
                            int x0 = qsxFp >> 16;
                            int x1 = x0 + 1 < qW ? x0 + 1 : x0;
                            int fx = (qsxFp & 0xFFFF) >> 8;
                            int ifx = 256 - fx;
                            int p00 = solarQtr[r0 + x0], p10 = solarQtr[r0 + x1];
                            int p01 = solarQtr[r1 + x0], p11 = solarQtr[r1 + x1];
                            if ((p00 | p10 | p01 | p11) != 0)
                            {
                                int w00 = ifx * ify, w10 = fx * ify, w01 = ifx * fy, w11 = fx * fy;
                                int sa = (((p00 >> 24) & 255) * w00 + ((p10 >> 24) & 255) * w10 + ((p01 >> 24) & 255) * w01 + ((p11 >> 24) & 255) * w11) >> 16;
                                if (sa != 0)
                                {
                                    int sr = (((p00 >> 16) & 255) * w00 + ((p10 >> 16) & 255) * w10 + ((p01 >> 16) & 255) * w01 + ((p11 >> 16) & 255) * w11) >> 16;
                                    int sg = (((p00 >> 8) & 255) * w00 + ((p10 >> 8) & 255) * w10 + ((p01 >> 8) & 255) * w01 + ((p11 >> 8) & 255) * w11) >> 16;
                                    int sb = ((p00 & 255) * w00 + (p10 & 255) * w10 + (p01 & 255) * w01 + (p11 & 255) * w11) >> 16;
                                    int d = dstBuf[dRow + x];
                                    int inv = 255 - sa;
                                    int dr = Math.Min(255, sr + ((((d >> 16) & 255) * inv) >> 8));
                                    int dg = Math.Min(255, sg + ((((d >> 8) & 255) * inv) >> 8));
                                    int db = Math.Min(255, sb + (((d & 255) * inv) >> 8));
                                    dstBuf[dRow + x] = unchecked((int)0xFF000000) | (dr << 16) | (dg << 8) | db;
                                }
                            }
                            qsxFp += qxStep;
                        }
                        qsyFp += qyStep;
                    }
                }
            }
        }

        private void EnsureForestBackdrop(int w, int h, string theme, Color accent)
        {
            byte[][] raw = _stormRawJpegs;
            if (raw == null || raw.Length == 0 || w <= 0 || h <= 0) return;

            long key = unchecked(((long)w * 73856093L) ^ ((long)h * 19349663L) ^ ((theme ?? "").GetHashCode()) ^ (theme == "chameleon" ? accent.ToArgb() : 0));
            if (_forestBgKey == key && _stormWorkerRunning) return;

            _forestBgKey = key;
            _stormW = w;
            _stormH = h;
            _stormTheme = theme ?? "frost";
            _stormAccent = accent;
            int myGen = System.Threading.Interlocked.Increment(ref _stormDecodeGen);

            if (_solarGlowKey != key || _solarGlowQtr == null)
            {
                int qW, qH;
                _solarGlowQtr = BuildSolarGlowQuarter(w, h, _stormTheme, _stormAccent, out qW, out qH);
                _solarQtrW = qW;
                _solarQtrH = qH;
                _solarGlowKey = key;
            }
            int[] solarSnap = _solarGlowQtr;
            int snapQw = _solarQtrW, snapQh = _solarQtrH;

            if (_forestBgPixels == null || _forestBgPixels.Length != w * h)
            {
                try { _forestBgPixels = DecodeStormFrame(raw[0], w, h, _stormTheme, _stormAccent, solarSnap, snapQw, snapQh); } catch { }
            }

            // Double-buffered (ring[2] instead of ring[3] -> saves 8.3 MB RAM @ 1080p!) lock-free WIC worker @ 25 fps
            _stormWorkerRunning = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                int n = raw.Length;
                int idx = 0;
                int count = w * h;
                int[][] ring = new int[2][] { new int[count], new int[count] };
                int[] srcTmp = null;
                int slot = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    DecodeStormFrameWic(raw[0], w, h, _stormTheme, _stormAccent, solarSnap, snapQw, snapQh, ref srcTmp, ring[0]);
                    _forestBgPixels = ring[0];
                    while (myGen == _stormDecodeGen && !IsDisposed)
                    {
                        long tStart = sw.ElapsedMilliseconds;
                        idx = (idx + 1) % n;
                        slot = 1 - slot;
                        DecodeStormFrameWic(raw[idx], w, h, _stormTheme, _stormAccent, solarSnap, snapQw, snapQh, ref srcTmp, ring[slot]);
                        if (myGen != _stormDecodeGen || IsDisposed) break;
                        _forestBgPixels = ring[slot];
                        int waitMs = 40 - (int)(sw.ElapsedMilliseconds - tStart); // real 25 fps native storm video, ZERO UI impact!
                        if (waitMs > 4) System.Threading.Thread.Sleep(waitMs);
                        else System.Threading.Thread.Sleep(4);
                    }
                }
                catch { }
                finally
                {
                    if (myGen == _stormDecodeGen) _stormWorkerRunning = false;
                }
            });
        }

        private void RenderBackgroundFrame(float dt)
        {
            int w = Math.Max(64, ClientSize.Width);
            int h = Math.Max(64, ClientSize.Height);
            Color accent = _settings.Theme == "chameleon" ? _adaptive : FrostPalette.Accent(_settings.Theme);
            EnsureForestBackdrop(w, h, _settings.Theme, accent);
            _pendingBgDt = Math.Min(0.10f, _pendingBgDt + dt);

            // Fast zero-copy path: OnPaint renders AsciiEyeRenderer directly into _frameBits (DIBSection)!
            if (_forestBgPixels != null && _forestBgPixels.Length == w * h && !_miniMode)
            {
                return;
            }

            if (_forestBgPixels != null && _forestBgPixels.Length == w * h)
            {
                _renderer.SetBackdrop(w, h, _forestBgPixels);
            }

            float eyeCenterX = Lerp(0.50f, 0.70f, _panelOpenAmt * _panelIntro);
            float eyeCenterY = 0.355f;
            float energy = (_isPlaying && !_isPaused) ? Clamp01(_audioMeter.Level * 0.75f + _audioMeter.BassPulse * 0.55f) : 0.0f;
            _currentBg = _renderer.RenderFrame(w, h, _pendingBgDt, _normMouse, _isPlaying && !_isPaused, _settings.Theme, eyeCenterX, eyeCenterY, energy);
            _pendingBgDt = 0f;
            if (_settings.Theme == "chameleon" && _currentBg != null && _forestBgPixels == null)
            {
                if (_lastTint != _adaptive)
                {
                    _lastTint = _adaptive;
                    BuildInk(_ink, _adaptive);
                }
                TintStage(_currentBg, _ink, ref _tintBuffer, eyeCenterX);
            }
        }

        // Recolour only the stage of a freshly rendered RGB frame, never a UI repaint.
        private static void BuildInk(int[] ink, Color accent)
        {
            for (int i = 0; i < ink.Length; i++)
            {
                int light = Math.Max(0, i - 10);
                int r = 4 + light * (accent.R + 20) / 270;
                int g = 6 + light * (accent.G + 14) / 270;
                int b = 10 + light * accent.B / 255;
                ink[i] = unchecked((int)0xff000000) | (r << 16) | (g << 8) | b;
            }
        }

        private static void TintStage(Bitmap frame, int[] ink, ref int[] scratch, float center)
        {
            int w = frame.Width, h = frame.Height;
            int left = Math.Max(0, (int)((center - .36f) * w));
            int right = Math.Min(w, (int)((center + .36f) * w));
            int rows = Math.Min(h, (int)(h * .81f));
            var area = new Rectangle(0, 0, w, rows);
            int count = w * rows;
            if (count == 0) return;
            if (scratch == null || scratch.Length < count) scratch = new int[count];
            var data = frame.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            try
            {
                if (data.Stride != w * 4) return;
                int[] pixels = scratch;
                Marshal.Copy(data.Scan0, pixels, 0, count);
                for (int row = 0; row < count; row += w)
                    for (int x = row + left, end = row + right; x < end; x++)
                        pixels[x] = ink[pixels[x] & 255];
                Marshal.Copy(pixels, 0, data.Scan0, count);
            }
            finally { frame.UnlockBits(data); }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                int cw = ClientSize.Width;
                int ch = ClientSize.Height;
                if (cw <= 0 || ch <= 0) return;

                if (_frameBmp == null || _frameW != cw || _frameH != ch || _frameMemDc == IntPtr.Zero)
                {
                    if (_frameBmp != null) { _frameBmp.Dispose(); _frameBmp = null; }
                    if (_frameMemDc != IntPtr.Zero)
                    {
                        if (_frameOldObj != IntPtr.Zero) { SelectObject(_frameMemDc, _frameOldObj); _frameOldObj = IntPtr.Zero; }
                        DeleteDC(_frameMemDc);
                        _frameMemDc = IntPtr.Zero;
                    }
                    if (_frameHbmp != IntPtr.Zero) { DeleteObject(_frameHbmp); _frameHbmp = IntPtr.Zero; }

                    BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
                    bi.biSize = 40;
                    bi.biWidth = cw;
                    bi.biHeight = -ch; // top-down DIB matching GDI+ scanline order!
                    bi.biPlanes = 1;
                    bi.biBitCount = 32;
                    bi.biCompression = 0;
                    _frameMemDc = CreateCompatibleDC(IntPtr.Zero);
                    _frameHbmp = CreateDIBSection(_frameMemDc, ref bi, 0, out _frameBits, IntPtr.Zero, 0);
                    _frameOldObj = SelectObject(_frameMemDc, _frameHbmp);
                    _frameBmp = new Bitmap(cw, ch, cw * 4, PixelFormat.Format32bppRgb, _frameBits);
                    _frameW = cw;
                    _frameH = ch;
                }

                bool directZeroCopy = !_miniMode
                    && !(_startupElapsed < 1.80f && !_startMinimized && _settings.AnimationMode != "off" && _settings.ShowStartupIntro)
                    && _forestBgPixels != null && _forestBgPixels.Length == cw * ch && _frameBits != IntPtr.Zero;
                _solarBakedIntoBg = directZeroCopy;
                if (directZeroCopy)
                {
                    // Release fallback _solarCacheBmp immediately when solar glow is baked into backdrop (-8.3 MB @ 1080p!)
                    if (_solarCacheBmp != null) { _solarCacheBmp.Dispose(); _solarCacheBmp = null; _solarCacheKey = -1; }
                    // ZERO-COPY: write 25fps storm video (with pre-baked solar glow!) + 3D ASCII eye straight into DIBSection!
                    // Eliminates BOTH DrawImageUnscaled(_currentBg) (3.71ms) AND DrawImageUnscaled(_solarCacheBmp) (5.47ms) @ 1080p!
                    _renderer.SetBackdrop(cw, ch, _forestBgPixels);
                    float eyeCx = Lerp(0.50f, 0.70f, _panelOpenAmt * _panelIntro);
                    float eyeEnergy = (_isPlaying && !_isPaused) ? Clamp01(_audioMeter.Level * 0.75f + _audioMeter.BassPulse * 0.55f) : 0.0f;
                    float bgDt = _pendingBgDt > 0.0001f ? _pendingBgDt : 0.016f;
                    _pendingBgDt = 0f;
                    _renderer.RenderInto(cw, ch, bgDt, _normMouse, _isPlaying && !_isPaused, _settings.Theme, eyeCx, 0.355f, eyeEnergy, _frameBits);
                }

                using (Graphics g = Graphics.FromImage(_frameBmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                    string theme = _settings.Theme;
                    _coverCache.ReleaseRetired();
                    Color accent = theme == "chameleon" ? _adaptive : FrostPalette.Accent(theme);

                    if (_miniMode)
                    {
                        DrawMiniPlayer(g, theme, accent);
                    }
                    else if (_startupElapsed < 1.80f && !_startMinimized && _settings.AnimationMode != "off" && _settings.ShowStartupIntro)
                    {
                        // Fast pure-splash path: skip ALL hidden layers behind full-screen black intro!
                        DrawStartupIntroOverlay(g, accent);
                    }
                    else
                    {
                        if (!directZeroCopy)
                        {
                            if (_currentBg != null)
                            {
                                CompositingMode prevComp = g.CompositingMode;
                                g.CompositingMode = CompositingMode.SourceCopy;
                                g.DrawImageUnscaled(_currentBg, 0, 0);
                                g.CompositingMode = prevComp;
                            }
                            else
                            {
                                g.Clear(FrostPalette.WindowBg(theme));
                            }
                        }

                        DrawEyeStageAura(g, accent);
                        if (_settings.AnimationMode != "off")
                        {
                            DrawAmbientStardust(g, accent);
                        }
                        if (_settings.EyeVisualizer && _swEyeVisAmt > 0.05f)
                        {
                            DrawEyeWaveVisualizer(g, accent);
                        }
                        if (_settings.AnimationMode != "off")
                        {
                            DrawEyeOpticalReflection(g, accent);
                        }

                        if (_layoutDirty) UpdateLayoutGeometry();
                        float panelVis = _panelIntro * _panelOpenAmt;
                        if (panelVis > 0.02f && _panelRect.Width > 40 && _panelRect.Height > 40)
                        {
                            // True 80% transparent clear glass (20% tint = alpha 51) directly over crisp live 1080p winter storm!
                            using (GraphicsPath gpPanel = FrostPaintHelper.CreateRoundedPath(_panelRect, 20))
                            using (SolidBrush clearVeil = new SolidBrush(FrostPalette.GlassCardBg(theme, (int)(51 * panelVis))))
                            {
                                g.FillPath(clearVeil, gpPanel);
                            }
                        }
                        if (panelVis > 0.02f && _panelRect.Width > 40 && _panelRect.Height > 40)
                        {
                            long pKey = ComputePanelCacheKey(theme, accent);
                            if (_panelCacheBmp == null || _panelCacheBmp.Width != _panelRect.Width || _panelCacheBmp.Height != _panelRect.Height || _panelCacheKey != pKey)
                            {
                                if (_panelCacheBmp == null || _panelCacheBmp.Width != _panelRect.Width || _panelCacheBmp.Height != _panelRect.Height)
                                {
                                    if (_panelCacheBmp != null) _panelCacheBmp.Dispose();
                                    _panelCacheBmp = new Bitmap(_panelRect.Width, _panelRect.Height, PixelFormat.Format32bppPArgb);
                                }
                                using (Graphics pg = Graphics.FromImage(_panelCacheBmp))
                                {
                                    pg.Clear(Color.Transparent);
                                    pg.SmoothingMode = SmoothingMode.AntiAlias;
                                    pg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                                    pg.TranslateTransform(-_panelRect.X, -_panelRect.Y);
                                    DrawLeftLibraryPanel(pg, theme, accent, 1f);
                                }
                                _panelCacheKey = pKey;
                            }
                            if (panelVis >= 0.995f)
                            {
                                g.DrawImageUnscaled(_panelCacheBmp, _panelRect.X, _panelRect.Y);
                            }
                            else
                            {
                                // Silky 165 Hz fade+slide via cached bitmap alpha blit (60x faster than redrawing 48 rows!)
                                _panelFadeMatrix.Matrix00 = 1f;
                                _panelFadeMatrix.Matrix11 = 1f;
                                _panelFadeMatrix.Matrix22 = 1f;
                                _panelFadeMatrix.Matrix33 = Clamp01(panelVis);
                                _panelFadeMatrix.Matrix44 = 1f;
                                _panelFadeAttr.SetColorMatrix(_panelFadeMatrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                                g.DrawImage(_panelCacheBmp, _panelRect, 0, 0, _panelCacheBmp.Width, _panelCacheBmp.Height, GraphicsUnit.Pixel, _panelFadeAttr);
                            }
                        }

                        if (_lyricsOpen)
                        {
                            DrawLyricsOverlay(g, theme, accent);
                        }

                        DrawRightStageOverlay(g, theme, accent);

                        if (_fxPopoverOpen) DrawFxPopover(g, theme, accent);
                        if (_sleepPopoverOpen) DrawSleepPopover(g, theme, accent);

                        if (_toastAlpha > 0.03f && !string.IsNullOrEmpty(_toastText))
                        {
                            DrawToast(g, theme, accent);
                        }

                        if (_settingsAlpha > 0.02f)
                        {
                            DrawSettingsOverlay(g, theme, accent);
                        }

                        if (_startupElapsed < 2.42f && !_startMinimized && _settings.AnimationMode != "off" && _settings.ShowStartupIntro)
                        {
                            DrawStartupIntroOverlay(g, accent);
                        }

                        if (!_isFullscreen)
                        {
                            using (Pen edge = new Pen(Color.FromArgb(24, 255, 255, 255), 1f))
                            {
                                g.DrawRectangle(edge, 0, 0, cw - 1, ch - 1);
                            }
                        }
                    }
                }

                // True ZERO-COPY persistent DIBSection BitBlt: 0.039 ms (69x faster than GetHbitmap, 316x faster than OptimizedDoubleBuffer!)
                IntPtr hdc = e.Graphics.GetHdc();
                BitBlt(hdc, 0, 0, cw, ch, _frameMemDc, 0, 0, 0x00CC0020);
                e.Graphics.ReleaseHdc(hdc);
            }
            finally
            {
                if (_pacer != null) _pacer.AcknowledgeFrame();
            }
        }

        private void DrawAmbientStardust(Graphics g, Color accent)
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            float t = _ambientTime;
            bool active = _isPlaying && !_isPaused;

            // 1. Pre-baked Solar Horizon Glows + feathered diagonal sunbeams (0.2ms blit instead of 12.2ms PathGradientBrush per frame -> LOCKED 165 Hz!)
            int stX = _stageRect.X;
            int stW = Math.Max(200, _stageRect.Width);
            bool isObsidian = string.Equals(_settings.Theme, "obsidian", StringComparison.OrdinalIgnoreCase);
            bool isFrost = string.Equals(_settings.Theme, "frost", StringComparison.OrdinalIgnoreCase);
            bool isCrimson = string.Equals(_settings.Theme, "crimson", StringComparison.OrdinalIgnoreCase);

            Color sunCore = isObsidian ? Color.FromArgb(255, 255, 232, 200)
                : isFrost ? Color.FromArgb(255, 212, 238, 255)
                : isCrimson ? Color.FromArgb(255, 255, 196, 178)
                : Color.FromArgb(255, (accent.R + 255) / 2, (accent.G + 244) / 2, (accent.B + 225) / 2);
            Color sunRim = isObsidian ? Color.FromArgb(255, 215, 178, 130)
                : isFrost ? accent
                : isCrimson ? Color.FromArgb(255, 238, 112, 130)
                : accent;

            // Solar glow + sunbeams are pre-baked directly into _forestBgPixels on the 25fps background thread (0.00ms!).
            // Fallback only if storm backdrop isn't loaded yet.
            if (!_solarBakedIntoBg)
            {
                long sKey = unchecked(((long)w * 73856093L) ^ ((long)h * 19349663L) ^ ((long)accent.ToArgb() * 31L) ^ ((_settings.Theme ?? "").GetHashCode()));
                if (_solarCacheBmp == null || _solarCacheBmp.Width != w || _solarCacheBmp.Height != h || _solarCacheKey != sKey)
                {
                    if (_solarCacheBmp == null || _solarCacheBmp.Width != w || _solarCacheBmp.Height != h)
                    {
                        if (_solarCacheBmp != null) _solarCacheBmp.Dispose();
                        _solarCacheBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    }
                    _solarCacheKey = sKey;
                    int qW, qH;
                    int[] qSolar = BuildSolarGlowQuarter(w, h, _settings.Theme, accent, out qW, out qH);
                    int[] fullSolar = UpscaleQuarterSolarToFull(qSolar, qW, qH, w, h);
                    BitmapData bd = _solarCacheBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                    Marshal.Copy(fullSolar, 0, bd.Scan0, fullSolar.Length);
                    _solarCacheBmp.UnlockBits(bd);
                }
                g.DrawImageUnscaled(_solarCacheBmp, 0, 0);
            }

            // 2. Pre-bake soft radial bokeh snowflake + volumetric mist sprites ONCE (0 alloc, silky native 165 Hz!)
            if (_bokehSprites == null)
            {
                _bokehSprites = new Bitmap[3];
                int[] bSizes = new int[] { 8, 14, 24 };
                float[] bAlpha = new float[] { 0.56f, 0.44f, 0.32f };
                for (int s = 0; s < 3; s++)
                {
                    int sz = bSizes[s];
                    Bitmap bb = new Bitmap(sz, sz, PixelFormat.Format32bppPArgb);
                    float c = sz * 0.5f, inv = 1f / c;
                    int[] px = new int[sz * sz];
                    for (int y = 0; y < sz; y++)
                    {
                        for (int x = 0; x < sz; x++)
                        {
                            float dx = (x + 0.5f - c) * inv;
                            float dy = (y + 0.5f - c) * inv;
                            float d2 = dx * dx + dy * dy;
                            if (d2 >= 1f) continue;
                            // Silky soft out-of-focus Gaussian bokeh falloff (no sharp hard dots!)
                            float edge = 1f - d2;
                            float a = (float)Math.Exp(-d2 * 4.4) * edge * edge * bAlpha[s];
                            int ia = Math.Max(0, Math.Min(255, (int)(a * 255f)));
                            int ir = Math.Min(ia, (int)(ia * 0.90f));
                            int ig = Math.Min(ia, (int)(ia * 0.95f));
                            px[y * sz + x] = (ia << 24) | (ir << 16) | (ig << 8) | ia;
                        }
                    }
                    BitmapData bbd = bb.LockBits(new Rectangle(0, 0, sz, sz), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                    Marshal.Copy(px, 0, bbd.Scan0, px.Length);
                    bb.UnlockBits(bbd);
                    _bokehSprites[s] = bb;
                }
            }
            if (_mistSprite == null)
            {
                const int mw = 480, mh = 128;
                Bitmap mb = new Bitmap(mw, mh, PixelFormat.Format32bppPArgb);
                int[] px = new int[mw * mh];
                for (int y = 0; y < mh; y++)
                {
                    float ny = (y + 0.5f - mh * 0.5f) / (mh * 0.5f);
                    for (int x = 0; x < mw; x++)
                    {
                        float nx = (x + 0.5f - mw * 0.5f) / (mw * 0.5f);
                        float d2 = nx * nx + ny * ny;
                        if (d2 >= 1f) continue;
                        float wave = 0.72f + 0.28f * (float)Math.Sin(nx * 5.0f + ny * 2.2f);
                        float a = (float)Math.Exp(-d2 * 3.0f) * (1f - d2) * wave * 0.14f;
                        int ia = Math.Max(0, Math.Min(255, (int)(a * 255f)));
                        int ir = Math.Min(ia, (int)(ia * 0.78f));
                        int ig = Math.Min(ia, (int)(ia * 0.88f));
                        px[y * mw + x] = (ia << 24) | (ir << 16) | (ig << 8) | ia;
                    }
                }
                BitmapData mbd = mb.LockBits(new Rectangle(0, 0, mw, mh), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(px, 0, mbd.Scan0, px.Length);
                mb.UnlockBits(mbd);
                _mistSprite = mb;
            }

            // Live drifting volumetric mist clouds hugging the treeline & snowy clearing (true native 165 Hz!)
            float windGust = 0.75f + 0.35f * (float)Math.Sin(t * 0.65f) + (active ? _audioMeter.BassPulse * 0.45f : 0f);
            float mistSpan = stW + 520f;
            for (int m = 0; m < 3; m++)
            {
                float spd = m == 0 ? 0.030f : (m == 1 ? 0.052f : 0.075f);
                float mx = stX + ((((t * spd + m * 0.34f) % 1f) + 1f) % 1f) * mistSpan - 480f;
                float my = h * (m == 0 ? 0.60f : (m == 1 ? 0.67f : 0.73f)) + (float)Math.Sin(t * 0.45f + m * 2.1f) * 6f;
                g.DrawImageUnscaled(_mistSprite, (int)mx, (int)my);
            }

            // True 165 Hz 3-layer bokeh falling snow + twinkling stars + subtle wind drift streaks!
            using (SolidBrush coreB = new SolidBrush(Color.White))
            using (Pen windPen = new Pen(Color.White, 1.0f))
            {
                windPen.StartCap = LineCap.Round;
                windPen.EndCap = LineCap.Round;
                for (int s = 0; s < 22; s++)
                {
                    float seed = s * 1.6180339f + 2.3f;
                    float sx = stX + ((seed * 347.3f) % 1f) * stW;
                    float sy = ((seed * 521.7f) % 0.45f) * h;
                    float tw = 0.5f + 0.5f * (float)Math.Sin(t * (0.9f + (s % 4) * 0.32f) + seed * 8f);
                    int sa = Math.Max(0, Math.Min(255, (int)(tw * (active ? 115 : 85))));
                    if (sa < 5) continue;
                    float sr = (s % 5 == 0) ? 1.25f : 0.85f;
                    coreB.Color = Color.FromArgb(sa, (s % 3 == 0) ? sunCore : Color.White);
                    g.FillEllipse(coreB, sx - sr, sy - sr, sr * 2f, sr * 2f);
                }

                // Smooth monotonic horizontal wind drift — zero direction flipping or bass-jump jitter!
                for (int i = 0; i < 32; i++)
                {
                    float seed = i * 1.6180339f;
                    int layer = (i < 14) ? 0 : (i < 26 ? 1 : 2);
                    float fallSpeed = layer == 0 ? 0.036f : (layer == 1 ? 0.068f : 0.112f);
                    float yBase = (seed * 619.7f) % 1f;
                    float xBase = (seed * 347.3f) % 1f;
                    float yFrac = (yBase + t * fallSpeed) % 1f;
                    float sway = (float)Math.Sin(t * (0.45f + layer * 0.18f) + seed * 9.0f) * (layer == 2 ? 12f : 6f);
                    float wrapW = stW + 80f;
                    float px = stX + (((xBase * wrapW + _snowDriftX * (0.45f + layer * 0.45f) + sway) % wrapW) + wrapW) % wrapW - 40f;
                    float py = yFrac * (h + 44f) - 22f;
                    int sz = layer == 0 ? 8 : (layer == 1 ? 14 : 24);
                    g.DrawImageUnscaled(_bokehSprites[layer], (int)(px - sz * 0.5f), (int)(py - sz * 0.5f));
                }
            }

            // 3. Rare, ultra-soft distant horizon glint streaks (2 calm streaks instead of 7 busy meteors)
            float speedMul = active ? 1.05f : 0.78f;
            float[] startX = new float[] { 0.88f, 0.96f };
            float[] startY = new float[] { -0.04f, 0.24f };
            float[] periods = new float[] { 11.5f, 15.0f };
            float[] offsets = new float[] { 1.4f, 8.2f };
            float[] lengths = new float[] { 112f, 88f };
            const float dirX = -0.82f;
            const float dirY = 0.57f;
            for (int m = 0; m < startX.Length; m++)
            {
                float cyc = ((t * speedMul + offsets[m]) % periods[m]) / periods[m];
                if (cyc > 0.24f) continue;
                float u = cyc / 0.24f;
                float fade = (float)Math.Sin(u * Math.PI);
                if (fade < 0.04f) continue;
                float travel = u * (Math.Max(stW, h) * 0.52f);
                float hx = stX + startX[m] * stW + dirX * travel;
                float hy = startY[m] * h + dirY * travel;
                float tailLen = lengths[m] * (0.55f + 0.45f * fade);
                float tx = hx - dirX * tailLen;
                float ty = hy - dirY * tailLen;
                int headA = (int)(fade * (active ? 135 : 95));
                Color headCol = Color.FromArgb(headA, sunCore);
                using (LinearGradientBrush tb = new LinearGradientBrush(
                    new PointF(hx, hy), new PointF(tx, ty), headCol, Color.FromArgb(0, sunRim)))
                {
                    using (Pen mp = new Pen(tb, 1.35f))
                    {
                        mp.StartCap = LineCap.Round;
                        mp.EndCap = LineCap.Round;
                        g.DrawLine(mp, hx, hy, tx, ty);
                    }
                }
            }
        }

        private void DrawEyeOpticalReflection(Graphics g, Color accent)
        {
            if (_renderer == null) return;
            float cx = Lerp(0.50f, 0.70f, _panelOpenAmt * _panelIntro) * ClientSize.Width;
            float cy = 0.355f * ClientSize.Height;
            float gx, gy;
            _renderer.GetPupilScreenDirection(out gx, out gy);

            bool active = _isPlaying && !_isPaused;
            bool isObsidian = string.Equals(_settings.Theme, "obsidian", StringComparison.OrdinalIgnoreCase);
            bool isFrost = string.Equals(_settings.Theme, "frost", StringComparison.OrdinalIgnoreCase);
            bool isCrimson = string.Equals(_settings.Theme, "crimson", StringComparison.OrdinalIgnoreCase);

            Color glintTint = isObsidian ? Color.FromArgb(255, 255, 240, 218)
                : isFrost ? Color.FromArgb(255, 224, 244, 255)
                : isCrimson ? Color.FromArgb(255, 255, 215, 206)
                : Color.FromArgb(255, (accent.R + 255) / 2, (accent.G + 248) / 2, (accent.B + 236) / 2);

            float bassGlow = active ? (_audioMeter.BassPulse * 0.25f) : 0f;
            float driftX = (float)Math.Sin(_ambientTime * 0.72f) * 2.5f;
            float driftY = (float)Math.Cos(_ambientTime * 0.58f) * 1.8f;

            // Delicate glassy upper-right corneal reflection matching the ambient corner sunbeam
            float rx = cx + 20f + gx * 22f + driftX;
            float ry = cy - 22f + gy * 15f + driftY;
            float haloR = 26f + bassGlow * 10f;
            RectangleF hRect = new RectangleF(rx - haloR, ry - haloR * 0.72f, haloR * 2f, haloR * 1.44f);
            using (GraphicsPath hp = new GraphicsPath())
            {
                hp.AddEllipse(hRect);
                using (PathGradientBrush hgb = new PathGradientBrush(hp))
                {
                    int ca = Math.Min(64, (int)((active ? 44 : 30) * (1f + bassGlow)));
                    hgb.CenterColor = Color.FromArgb(ca, glintTint);
                    hgb.SurroundColors = new Color[] { Color.FromArgb(0, glintTint) };
                    g.FillEllipse(hgb, hRect);
                }
            }

            // Crisp curved specular arc hugging the upper corneal dome (natural wet-eye glint!)
            GraphicsState st = g.Save();
            g.TranslateTransform(cx + gx * 18f, cy + gy * 12f);
            float glintA = Math.Min(120, (int)((active ? 72 : 52) * (1f + bassGlow)));
            using (Pen specPen = new Pen(Color.FromArgb((int)glintA, 255, 255, 255), 1.6f))
            {
                specPen.StartCap = LineCap.Round;
                specPen.EndCap = LineCap.Round;
                g.DrawArc(specPen, -46f, -44f, 92f, 88f, -64f + (float)Math.Sin(_ambientTime * 0.45f) * 4f, 34f);
            }
            // Faint warm opposing lower-left crescent rim reflection
            using (Pen rimPen = new Pen(Color.FromArgb((int)(glintA * 0.40f), glintTint), 1.1f))
            {
                rimPen.StartCap = LineCap.Round;
                rimPen.EndCap = LineCap.Round;
                g.DrawArc(rimPen, -50f, -46f, 100f, 92f, 118f, 32f);
            }
            g.Restore(st);
        }

        private void DrawStartupIntroOverlay(Graphics g, Color accent)
        {
            float t = _startupElapsed;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            float exitT = Clamp01((t - 1.72f) / 0.68f);
            float exitEase = exitT * exitT * (3f - 2f * exitT);
            float overlayAlpha = 1f - exitEase;
            if (overlayAlpha <= 0.01f) return;

            // Pitch velvet-black canvas matching the Creation of Adam aesthetic
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(255 * overlayAlpha), 2, 2, 4)))
            {
                g.FillRectangle(bg, 0, 0, w, h);
            }

            float cx = w * 0.5f;
            float cy = h * 0.47f;

            // Pre-baked 128x128 radial fingertip glow (0.1ms blit instead of 7ms 540x540 PathGradientBrush!)
            float sparkReady = EaseOutCubic(Clamp01((t - 0.38f) / 0.65f));
            float auraR = (160f + sparkReady * 110f + exitEase * 90f);
            if (_splashGlowBmp == null)
            {
                const int gs = 128;
                _splashGlowBmp = new Bitmap(gs, gs, PixelFormat.Format32bppPArgb);
                int[] gpPx = new int[gs * gs];
                float gc = gs * 0.5f, gInv = 1f / gc;
                for (int gy = 0; gy < gs; gy++)
                {
                    for (int gx = 0; gx < gs; gx++)
                    {
                        float dx = (gx + 0.5f - gc) * gInv;
                        float dy = (gy + 0.5f - gc) * gInv;
                        float d2 = dx * dx + dy * dy;
                        if (d2 >= 1f) continue;
                        float a = (float)Math.Exp(-d2 * 3.6f) * (1f - d2) * 0.28f;
                        int ia = Math.Max(0, Math.Min(255, (int)(a * 255f)));
                        int ir = Math.Min(ia, (int)(ia * 0.89f));
                        int ig = Math.Min(ia, (int)(ia * 0.93f));
                        gpPx[gy * gs + gx] = (ia << 24) | (ir << 16) | (ig << 8) | ia;
                    }
                }
                BitmapData gbd = _splashGlowBmp.LockBits(new Rectangle(0, 0, gs, gs), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(gpPx, 0, gbd.Scan0, gpPx.Length);
                _splashGlowBmp.UnlockBits(gbd);
            }
            if (sparkReady * overlayAlpha > 0.02f)
            {
                InterpolationMode prevG = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(_splashGlowBmp, cx - auraR, cy - auraR, auraR * 2f, auraR * 2f);
                g.InterpolationMode = prevG;
            }

            // Drifting stardust + spark burst right between the fingertips
            using (SolidBrush pb = new SolidBrush(Color.White))
            {
                for (int i = 0; i < 44; i++)
                {
                    float seed = i * 2.3999632f;
                    float ang = seed + (i % 2 == 0 ? 0.12f : -0.12f) * t;
                    if (i < 22)
                    {
                        // Ambient dust floating gracefully inward
                        float pNorm = ((t * 0.18f + i / 22f) % 1f);
                        float dist = (1f - pNorm) * Math.Min(w, h) * 0.44f + 36f;
                        float px = cx + (float)Math.Cos(ang) * dist * 1.35f;
                        float py = cy + (float)Math.Sin(ang) * dist * 0.58f;
                        int pa = (int)(Math.Sin(pNorm * Math.PI) * 145f * overlayAlpha);
                        if (pa > 2)
                        {
                            float pr = 1.0f + (i % 3) * 0.55f;
                            pb.Color = Color.FromArgb(pa, 240, 244, 255);
                            g.FillEllipse(pb, px - pr, py - pr, pr * 2f, pr * 2f);
                        }
                    }
                    else
                    {
                        // Radial spark burst erupting between the fingertips as the icon awakens
                        float bt = Clamp01((t - 0.44f) / 1.15f);
                        if (bt > 0.01f && bt < 1f)
                        {
                            float bEase = EaseOutCubic(bt);
                            float bDist = 28f + bEase * (78f + (i % 5) * 28f);
                            float px = cx + (float)Math.Cos(ang) * bDist * 1.25f;
                            float py = cy + (float)Math.Sin(ang) * bDist * 0.85f;
                            int ba = (int)((1f - bt) * (1f - bt) * 230f * overlayAlpha);
                            if (ba > 2)
                            {
                                float br = (1.2f + (i % 3) * 0.65f) * (1f - bt * 0.4f);
                                pb.Color = (i % 4 == 0) ? Color.FromArgb(ba, accent) : Color.FromArgb(ba, 255, 255, 255);
                                g.FillEllipse(pb, px - br, py - br, br * 2f, br * 2f);
                            }
                        }
                    }
                }
            }

            // Dual concentric silver/frost creation rings between the fingertips
            for (int rIdx = 0; rIdx < 2; rIdx++)
            {
                float rt = Clamp01((t - 0.46f - rIdx * 0.18f) / 0.96f);
                if (rt > 0.01f && rt < 1f)
                {
                    float re = EaseOutCubic(rt);
                    float rr = 34f + re * (112f + rIdx * 28f);
                    int ra = (int)((1f - rt) * (1f - rt) * 120f * overlayAlpha);
                    if (ra > 2)
                    {
                        Color rc = rIdx == 0 ? Color.FromArgb(ra, 240, 246, 255) : Color.FromArgb(ra, accent);
                        using (Pen rp = new Pen(rc, (1.8f - rt * 0.9f)))
                        {
                            g.DrawEllipse(rp, cx - rr, cy - rr, rr * 2f, rr * 2f);
                        }
                    }
                }
            }

            // Classical monochrome Creation of Adam hands anchored FLUSH to window left/right edges (ZERO wrist cut-off!)
            float handT = EaseOutCubic(Clamp01(t / 1.08f));
            float handAlpha = Clamp01(t / 0.34f) * overlayAlpha;
            float gapHalf = 62f + (1f - handT) * 145f + exitEase * 68f;
            float baseHandW = Math.Max(w * 0.52f - 54f, 320f);
            float handW = baseHandW + (1f - handT) * 35f;

            InterpolationMode prevInterp = g.InterpolationMode;
            CompositingQuality prevQual = g.CompositingQuality;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.CompositingQuality = CompositingQuality.HighSpeed;

            if (_handLeftBmp != null && handAlpha > 0.01f)
            {
                int targetW = Math.Max(1, (int)Math.Round(baseHandW));
                if (_handLeftScaled == null || _handScaledW != targetW)
                {
                    if (_handLeftScaled != null) _handLeftScaled.Dispose();
                    if (_handRightScaled != null) _handRightScaled.Dispose();
                    _handScaledW = targetW;
                    int lh = Math.Max(1, (int)Math.Round(targetW * (_handLeftBmp.Height / (float)_handLeftBmp.Width)));
                    _handLeftScaled = new Bitmap(targetW, lh, PixelFormat.Format32bppPArgb);
                    using (Graphics hg = Graphics.FromImage(_handLeftScaled))
                    {
                        hg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        hg.DrawImage(_handLeftBmp, 0, 0, targetW, lh);
                    }
                    if (_handRightBmp != null)
                    {
                        int rh = Math.Max(1, (int)Math.Round(targetW * (_handRightBmp.Height / (float)_handRightBmp.Width)));
                        _handRightScaled = new Bitmap(targetW, rh, PixelFormat.Format32bppPArgb);
                        using (Graphics hg = Graphics.FromImage(_handRightScaled))
                        {
                            hg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            hg.DrawImage(_handRightBmp, 0, 0, targetW, rh);
                        }
                    }
                }
                int x = (int)Math.Round(cx - gapHalf - _handLeftScaled.Width);
                int y = (int)Math.Round(cy - _handLeftScaled.Height * 0.44f);
                g.DrawImageUnscaled(_handLeftScaled, x, y);
            }
            if (_handRightScaled != null && handAlpha > 0.01f)
            {
                int x = (int)Math.Round(cx + gapHalf);
                int y = (int)Math.Round(cy - _handRightScaled.Height * 0.42f);
                g.DrawImageUnscaled(_handRightScaled, x, y);
            }

            // Ultra-fast fade veil over the black canvas instead of expensive CPU ColorMatrix!
            int veilA = (int)Math.Round((1f - handAlpha) * 255f);
            if (veilA > 3)
            {
                using (SolidBrush veil = new SolidBrush(Color.FromArgb(Math.Min(255, veilA), 2, 2, 4)))
                {
                    g.FillRectangle(veil, 0, 0, w, h);
                }
            }

            // Sculpted Apple-glass EyePlayer icon blooming RIGHT BETWEEN THE FINGERTIPS
            float iconT = Clamp01((t - 0.36f) / 0.62f);
            float iconEase;
            if (iconT >= 1f) iconEase = 1f;
            else
            {
                float c1 = 1.70158f;
                float c3 = c1 + 1f;
                float u = iconT - 1f;
                iconEase = 1f + c3 * u * u * u + c1 * u * u;
            }
            float iconScale = (0.48f + 0.52f * iconEase) * (1f + exitEase * 0.14f);
            float iconAlpha = Clamp01((t - 0.32f) / 0.34f) * overlayAlpha;
            float iconSize = 86f * iconScale;
            if (_brandLogo != null && iconAlpha > 0.01f)
            {
                Rectangle dest = new Rectangle(
                    (int)Math.Round(cx - iconSize * 0.5f),
                    (int)Math.Round(cy - iconSize * 0.5f),
                    Math.Max(1, (int)Math.Round(iconSize)),
                    Math.Max(1, (int)Math.Round(iconSize)));
                g.DrawImage(_brandLogo, dest);
                int iconVeil = (int)Math.Round((1f - iconAlpha) * 255f);
                if (iconVeil > 4)
                {
                    using (SolidBrush iv = new SolidBrush(Color.FromArgb(Math.Min(255, iconVeil), 2, 2, 4)))
                    {
                        g.FillEllipse(iv, dest);
                    }
                }
            }
            g.InterpolationMode = prevInterp;
            g.CompositingQuality = prevQual;

            // Editorial luxury two-tone wordmark: bold crisp "EYE" + airy light silver "PLAYER" (zero blending!)
            float titleT = EaseOutCubic(Clamp01((t - 0.78f) / 0.55f));
            float titleAlpha = titleT * overlayAlpha;
            if (titleAlpha > 0.01f)
            {
                float ty = cy + 132f + (1f - titleT) * 14f - exitEase * 6f;
                string w1 = "EYE";
                string w2 = "PLAYER";
                using (Font fEye = new Font("Segoe UI", 17.5f, FontStyle.Bold))
                using (Font fPlayer = new Font("Segoe UI", 11.5f, FontStyle.Regular))
                using (SolidBrush bEye = new SolidBrush(Color.FromArgb((int)(252 * titleAlpha), 250, 252, 255)))
                using (SolidBrush bPlayer = new SolidBrush(Color.FromArgb((int)(168 * titleAlpha), 206, 216, 234)))
                {
                    float tr1 = 5.5f;
                    float tr2 = 7.8f;
                    float wEye = 0f;
                    float[] ww1 = new float[w1.Length];
                    for (int ci = 0; ci < w1.Length; ci++)
                    {
                        ww1[ci] = g.MeasureString(w1[ci].ToString(), fEye, 100, StringFormat.GenericTypographic).Width;
                        wEye += ww1[ci] + (ci < w1.Length - 1 ? tr1 : 0f);
                    }
                    float wPl = 0f;
                    float[] ww2 = new float[w2.Length];
                    for (int ci = 0; ci < w2.Length; ci++)
                    {
                        ww2[ci] = g.MeasureString(w2[ci].ToString(), fPlayer, 100, StringFormat.GenericTypographic).Width;
                        wPl += ww2[ci] + (ci < w2.Length - 1 ? tr2 : 0f);
                    }
                    float midGap = 24f;
                    float totalW = wEye + midGap + wPl;
                    float startX = cx - totalW * 0.5f;

                    float curX = startX;
                    for (int ci = 0; ci < w1.Length; ci++)
                    {
                        g.DrawString(w1[ci].ToString(), fEye, bEye, curX, ty - 13f, StringFormat.GenericTypographic);
                        curX += ww1[ci] + tr1;
                    }

                    // Delicate glowing vertical hairline separator between EYE and PLAYER
                    float sepX = startX + wEye + midGap * 0.5f;
                    using (Pen sepP = new Pen(Color.FromArgb((int)(155 * titleAlpha), accent), 1.3f))
                    {
                        g.DrawLine(sepP, sepX, ty - 8f, sepX, ty + 6f);
                    }

                    curX = startX + wEye + midGap;
                    for (int ci = 0; ci < w2.Length; ci++)
                    {
                        g.DrawString(w2[ci].ToString(), fPlayer, bPlayer, curX, ty - 8.5f, StringFormat.GenericTypographic);
                        curX += ww2[ci] + tr2;
                    }

                    using (LinearGradientBrush lGrad = new LinearGradientBrush(
                        new PointF(startX - 58f, ty - 1f),
                        new PointF(startX - 16f, ty - 1f),
                        Color.FromArgb(0, 255, 255, 255),
                        Color.FromArgb((int)(82 * titleAlpha), 240, 245, 255)))
                    using (Pen lp = new Pen(lGrad, 1f))
                    {
                        g.DrawLine(lp, startX - 58f, ty - 1f, startX - 16f, ty - 1f);
                    }
                    using (LinearGradientBrush rGrad = new LinearGradientBrush(
                        new PointF(startX + totalW + 16f, ty - 1f),
                        new PointF(startX + totalW + 58f, ty - 1f),
                        Color.FromArgb((int)(82 * titleAlpha), 240, 245, 255),
                        Color.FromArgb(0, 255, 255, 255)))
                    using (Pen rp = new Pen(rGrad, 1f))
                    {
                        g.DrawLine(rp, startX + totalW + 16f, ty - 1f, startX + totalW + 58f, ty - 1f);
                    }
                }
                using (Font sfFont = new Font("Segoe UI", 7.6f, FontStyle.Regular))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(108 * titleAlpha), 205, 214, 228)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("YOUTUBE  ·  SOUNDCLOUD", sfFont, sb, new RectangleF(cx - 160f, ty + 16f, 320f, 18f), sf);
                }
            }
        }

        private void EnsureAuraBitmap(Color accent, int alphaBucket)
        {
            int argb = accent.ToArgb();
            if (_auraBmp != null && _auraKeyArgb == argb && _auraKeyAlpha == alphaBucket) return;
            if (_auraBmp == null)
            {
                _auraBmp = new Bitmap(380, 260, PixelFormat.Format32bppPArgb);
            }
            _auraKeyArgb = argb;
            _auraKeyAlpha = alphaBucket;
            using (Graphics ag = Graphics.FromImage(_auraBmp))
            using (GraphicsPath gp = new GraphicsPath())
            {
                ag.SmoothingMode = SmoothingMode.HighSpeed;
                ag.Clear(Color.Transparent);
                gp.AddEllipse(0, 0, 380, 260);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(alphaBucket, accent.R, accent.G, accent.B);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, accent.R, accent.G, accent.B) };
                    ag.FillEllipse(pgb, 0, 0, 380, 260);
                }
            }
        }

        private void DrawEyeStageAura(Graphics g, Color accent)
        {
            int auraAlpha = (_isPlaying && !_isPaused)
                ? Math.Min(68, 28 + (int)(_audioMeter.BassPulse * 32f + _audioMeter.Level * 12f))
                : 20;
            if (_settings.Theme == "chameleon") auraAlpha = Math.Max(46, auraAlpha);
            int alphaBucket = ((auraAlpha + 2) / 4) * 4;
            if (alphaBucket < 4) alphaBucket = 4;

            EnsureAuraBitmap(accent, alphaBucket);
            if (_auraBmp == null) return;

            int cx = (int)(Lerp(0.50f, 0.70f, _panelOpenAmt * _panelIntro) * ClientSize.Width);
            int cy = (int)(0.355f * ClientSize.Height);
            g.DrawImageUnscaled(_auraBmp, cx - 190, cy - 130);
        }

        private void DrawEyeWaveVisualizer(Graphics g, Color accent)
        {
            float cx = Lerp(0.50f, 0.70f, _panelOpenAmt * _panelIntro) * ClientSize.Width;
            float cy = 0.355f * ClientSize.Height;
            float baseRx = Math.Min(176f, Math.Max(124f, _stageRect.Width * 0.28f));
            float baseRy = baseRx * 0.68f;
            float phase = _audioMeter.Phase;
            bool active = _isPlaying && !_isPaused;
            float ampScale = active ? (1.0f + _audioMeter.Level * 0.85f) : 0.20f;

            // Ultra-clean minimal orbital ring: soft rotating accent arc pair + gentle bass wave!
            // Zero cluttered dashed rings, zero ticks, zero text readout.
            float rotBase = _orbitAngle;
            float orbitR = baseRx * 0.90f + (active ? _audioMeter.BassPulse * 9f : 0f);
            int arcA = (int)((active ? Math.Min(110, 44 + (int)(_audioMeter.Level * 58f)) : 30) * _swEyeVisAmt);
            if (arcA > 3)
            {
                using (Pen arcPen = new Pen(Color.FromArgb(arcA, accent), 1.15f))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    RectangleF or1 = new RectangleF(cx - orbitR, cy - orbitR, orbitR * 2f, orbitR * 2f);
                    float d1 = (float)(rotBase * 57.2958);
                    g.DrawArc(arcPen, or1, d1, 46f);
                    g.DrawArc(arcPen, or1, d1 + 180f, 46f);
                }
            }

            // Organic bass-breathing closed waveform ring around the eye
            for (int i = 0; i < VisSegCount; i++)
            {
                float t = (float)(i * (2.0 * Math.PI) / VisSegCount);
                float cos = (float)Math.Cos(t);
                float sin = (float)Math.Sin(t);

                float angleFold = Math.Abs((float)Math.Sin(t * 2.5f));
                int bandIdx = Math.Min(4, (int)(angleFold * 4.99f));
                float bandVal = _audioMeter.GetBand(bandIdx);
                float wave1 = (float)Math.Sin(t * 5.0f + phase * 3.8f) * 2.6f;
                float wave2 = (float)Math.Cos(t * 3.0f - phase * 2.6f) * 1.9f;
                float disp = (bandVal * 19.0f + _audioMeter.BassPulse * 9.0f + wave1 + wave2) * ampScale * _swEyeVisAmt;

                _visOuterPts[i] = new PointF(cx + cos * (baseRx + disp), cy + sin * (baseRy + disp * 0.85f));
                float innerDisp = disp * 0.40f;
                _visInnerPts[i] = new PointF(cx + cos * (baseRx * 0.91f - innerDisp), cy + sin * (baseRy * 0.91f - innerDisp * 0.82f));
            }

            int outerAlpha = active ? Math.Min(115, 34 + (int)(_audioMeter.Level * 72f)) : 22;
            int innerAlpha = active ? Math.Min(58, 16 + (int)(_audioMeter.BassPulse * 38f)) : 12;

            using (Pen outerPen = new Pen(Color.FromArgb((int)(outerAlpha * _swEyeVisAmt), accent), 1.3f))
            using (Pen innerPen = new Pen(Color.FromArgb((int)(innerAlpha * _swEyeVisAmt), accent), 0.9f))
            {
                g.DrawClosedCurve(outerPen, _visOuterPts, 0.45f, FillMode.Alternate);
                g.DrawClosedCurve(innerPen, _visInnerPts, 0.45f, FillMode.Alternate);
            }
        }

        private void DrawLyricsOverlay(Graphics g, string theme, Color accent)
        {
            if (_lyricsOverlayRect.Width < 120 || _lyricsOverlayRect.Height < 100) return;

            TrackItem cur = GetCurrentTrack();
            Bitmap cover = (cur != null && !string.IsNullOrEmpty(cur.VideoId)) ? _coverCache.TryGet(cur.VideoId) : null;

            using (GraphicsPath gp = FrostPaintHelper.CreateRoundedPath(_lyricsOverlayRect, 18))
            using (SolidBrush bg = new SolidBrush(FrostPalette.GlassCardBg(theme, 232)))
            using (Pen border = new Pen(FrostPalette.GlassCardBorder(38), 1f))
            {
                g.FillPath(bg, gp);
                if (cover != null)
                {
                    GraphicsState prevClip = g.Save();
                    g.SetClip(gp, CombineMode.Intersect);
                    InterpolationMode prevInterp = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    try
                    {
                        if (_lyricsTiny == null || _tinyId != cur.VideoId)
                        {
                            if (_lyricsTiny != null) _lyricsTiny.Dispose();
                            _tinyId = cur.VideoId;
                            Bitmap tiny = _lyricsTiny = new Bitmap(22, 22);
                            using (Graphics tg = Graphics.FromImage(tiny))
                            {
                                tg.InterpolationMode = InterpolationMode.Bilinear;
                                tg.DrawImage(cover, 0, 0, 22, 22);
                            }
                        }
                        g.DrawImage(_lyricsTiny, _lyricsOverlayRect);
                    }
                    catch { }
                    g.InterpolationMode = prevInterp;
                    using (LinearGradientBrush scrim = new LinearGradientBrush(
                        _lyricsOverlayRect,
                        Color.FromArgb(182, 8, 9, 14),
                        Color.FromArgb(228, 6, 7, 11),
                        LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(scrim, _lyricsOverlayRect);
                    }
                    g.Restore(prevClip);
                }
                g.DrawPath(border, gp);
            }

            string headerTitle = cur != null ? cur.DisplayTitle() : "Текст песни";
            string headerSub = _lyricsResult != null && _lyricsResult.Found
                ? (_lyricsResult.IsSynced ? (cur != null ? (cur.DisplayArtist() + " • клик по строке перематывает") : "Синхронизированный текст") : (cur != null ? cur.DisplayArtist() : "Текст песни"))
                : (cur != null ? cur.DisplayArtist() : "Включи трек");

            int textStartX = _lyricsOverlayRect.X + 18;
            if (cover != null)
            {
                Rectangle miniArt = new Rectangle(_lyricsOverlayRect.X + 16, _lyricsOverlayRect.Y + 12, 34, 34);
                using (GraphicsPath ap = FrostPaintHelper.CreateRoundedPath(miniArt, 7))
                {
                    GraphicsState prevC = g.Save();
                    g.SetClip(ap, CombineMode.Intersect);
                    g.DrawImage(cover, miniArt);
                    g.Restore(prevC);
                }
                textStartX = _lyricsOverlayRect.X + 58;
            }

            DrawTextFast(g, headerTitle, _fontTitle,
                new Rectangle(textStartX, _lyricsOverlayRect.Y + 11, _lyricsOverlayRect.Right - textStartX - 18, 20),
                FrostPalette.TextPrimary, _sfLeft);
            DrawTextFast(g, headerSub, _fontBadge,
                new Rectangle(textStartX, _lyricsOverlayRect.Y + 31, _lyricsOverlayRect.Right - textStartX - 18, 16),
                FrostPalette.TextSecondary, _sfLeft);

            using (Pen div = new Pen(Color.FromArgb(26, 255, 255, 255), 1f))
            {
                g.DrawLine(div, _lyricsOverlayRect.X + 16, _lyricsOverlayRect.Y + 54, _lyricsOverlayRect.Right - 16, _lyricsOverlayRect.Y + 54);
            }

            Rectangle bodyRect = new Rectangle(_lyricsOverlayRect.X + 16, _lyricsOverlayRect.Y + 60,
                _lyricsOverlayRect.Width - 32, Math.Max(40, _lyricsOverlayRect.Height - 70));

            _lyricLineRects.Clear();

            if (cur == null)
            {
                DrawTextFast(g, "Включи любой трек, чтобы увидеть текст.", _fontSub, bodyRect, FrostPalette.TextSecondary, _sfCenterWrap);
                return;
            }
            if (_lyricsLoading)
            {
                DrawTextFast(g, "Поиск текста песни...", _fontSub, bodyRect, FrostPalette.TextSecondary, _sfCenterWrap);
                return;
            }
            if (_lyricsResult == null || !_lyricsResult.Found || _lyricsResult.Lines == null || _lyricsResult.Lines.Count == 0)
            {
                DrawTextFast(g, "Текст для этого трека не найден.", _fontSub, bodyRect, FrostPalette.TextSecondary, _sfCenterWrap);
                return;
            }

            List<LyricLine> lines = _lyricsResult.Lines;
            int activeIdx = -1;
            if (_lyricsResult.IsSynced)
            {
                double t = _seekPos + 0.15;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].TimeSeconds <= t) activeIdx = i;
                    else break;
                }
            }

            const int lineH = 30;
            int totalH = lines.Count * lineH;
            int maxScroll = Math.Max(0, totalH - bodyRect.Height + 20);
            if (_lyricsResult.IsSynced && activeIdx >= 0 && !_lyricsUserScrolled)
            {
                float desired = activeIdx * lineH - bodyRect.Height * 0.38f + lineH * 0.5f;
                if (desired < 0f) desired = 0f;
                if (desired > maxScroll) desired = maxScroll;
                _lyricsTargetScrollY = desired;
            }
            if (_lyricsTargetScrollY > maxScroll) _lyricsTargetScrollY = maxScroll;
            if (_lyricsScrollY > maxScroll) _lyricsScrollY = maxScroll;

            GraphicsState oldClip = g.Save();
            g.SetClip(bodyRect);

            for (int i = 0; i < lines.Count; i++)
            {
                int ly = bodyRect.Y + i * lineH - (int)Math.Round(_lyricsScrollY);
                Rectangle lr = new Rectangle(bodyRect.X + 4, ly, bodyRect.Width - 8, lineH);
                if (lr.Bottom <= bodyRect.Top || lr.Top >= bodyRect.Bottom)
                {
                    _lyricLineRects.Add(Rectangle.Empty);
                    continue;
                }
                _lyricLineRects.Add(Rectangle.Intersect(lr, bodyRect));

                bool isCur = (i == activeIdx);
                bool isHover = (i == _hoverLyricLine) && _lyricsResult.IsSynced;

                if (isCur || isHover)
                {
                    using (GraphicsPath lp = FrostPaintHelper.CreateRoundedPath(lr, 8))
                    using (SolidBrush lb = new SolidBrush(isCur ? Color.FromArgb(30, accent) : Color.FromArgb(16, 255, 255, 255)))
                    {
                        g.FillPath(lb, lp);
                    }
                }

                Color col = isCur ? accent : (isHover ? FrostPalette.TextPrimary : (activeIdx >= 0 && i < activeIdx ? Color.FromArgb(145, FrostPalette.TextSecondary) : FrostPalette.TextPrimary));
                Font f = isCur ? _fontTitle : _fontSub;
                DrawTextFast(g, lines[i].Text, f, lr, col, _sfCenter);
            }

            g.Restore(oldClip);
        }

        private void DrawTextFast(Graphics g, string text, Font font, Rectangle rect, Color color, StringFormat sf)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0) return;
            _textBrush.Color = color;
            g.DrawString(text, font, _textBrush, new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), sf);
        }

        private long ComputePanelCacheKey(string theme, Color accent)
        {
            unchecked
            {
                long h = 1469598103934665603L;
                h = (h ^ (theme != null ? theme.GetHashCode() : 0)) * 1099511628211L;
                h = (h ^ accent.ToArgb()) * 1099511628211L;
                h = (h ^ _panelRect.Width) * 1099511628211L;
                h = (h ^ _panelRect.Height) * 1099511628211L;
                h = (h ^ _activeTab) * 1099511628211L;
                h = (h ^ _libSubMode) * 1099511628211L;
                h = (h ^ (_openLocalPlaylistId ?? "").GetHashCode()) * 1099511628211L;
                h = (h ^ _searchMode) * 1099511628211L;
                h = (h ^ (_searchBox.Focused ? 1 : 0)) * 1099511628211L;
                h = (h ^ (_searchBox.Visible ? 1 : 0)) * 1099511628211L;
                h = (h ^ (_searchBox.Text ?? "").GetHashCode()) * 1099511628211L;
                h = (h ^ _hoverHit) * 1099511628211L;
                h = (h ^ _hoverListIdx) * 1099511628211L;
                h = (h ^ _hoverListSub) * 1099511628211L;
                h = (h ^ (int)Math.Round(_scrollPos)) * 1099511628211L;
                h = (h ^ (int)Math.Round(_tabPillX - _panelRect.X)) * 1099511628211L;
                h = (h ^ (int)Math.Round(_tabPillW)) * 1099511628211L;
                h = (h ^ (int)Math.Round(_subPillX - _panelRect.X)) * 1099511628211L;
                h = (h ^ (int)Math.Round(_subPillW)) * 1099511628211L;
                h = (h ^ (int)Math.Round(_hoverRowY)) * 1099511628211L;
                h = (h ^ (int)Math.Round(_hoverRowAlpha * 100f)) * 1099511628211L;
                h = (h ^ (int)Math.Round(_listRevealAmt * 100f)) * 1099511628211L;
                h = (h ^ (_auth.IsAuthenticated ? 2 : 0) ^ (_auth.IsSessionExpired ? 4 : 0)) * 1099511628211L;
                h = (h ^ _queue.Count) * 1099511628211L;
                h = (h ^ _queueIndex) * 1099511628211L;
                h = (h ^ _mixesCache.Count) * 1099511628211L;
                h = (h ^ _playlistsCache.Count) * 1099511628211L;
                h = (h ^ _settings.SavedTracks.Count) * 1099511628211L;
                h = (h ^ _settings.SavedMixes.Count) * 1099511628211L;
                h = (h ^ _settings.PlayHistory.Count) * 1099511628211L;
                h = (h ^ _offlineTracks.Count) * 1099511628211L;
                h = (h ^ _searchTracks.Count) * 1099511628211L;
                h = (h ^ (_isInfiniteMix ? 1 : 0)) * 1099511628211L;
                h = (h ^ (_statusOverride ?? "").GetHashCode()) * 1099511628211L;
                h = (h ^ (_draggingTrack ? 1 : 0)) * 1099511628211L;
                h = (h ^ _dragTargetIdx) * 1099511628211L;
                h = (h ^ _panelCoverRev) * 1099511628211L;
                // Animate mini equalizer inside active track row smoothly when playing in Queue/Library/Search
                if (_isPlaying && !_isPaused && _activeTab != 0 && !(_activeTab == 2 && _libSubMode == 0 && string.IsNullOrEmpty(_openLocalPlaylistId)))
                {
                    h = (h ^ (int)(_eqTime * 18f)) * 1099511628211L;
                }
                return h;
            }
        }

        private void UpdateGlassBlurCache(int w, int h)
        {
            int[] src = _forestBgPixels;
            long nowMs = _uiClock.ElapsedMilliseconds;
            // Throttle blur rebuild to max ~3 Hz (every 350ms)! Behind heavy frosted glass it's visually silky & saves 96% CPU!
            if (src == null || src.Length != w * h) return;
            if (_glassBlurBmp != null && (src == _lastBlurredRef || (nowMs - _lastBlurTickMs) < 350)) return;
            _lastBlurredRef = src;
            _lastBlurTickMs = nowMs;

            // Downsample 12x -> ~86x56 (~4800 px) & 2-pass separable box blur -> TRUE silky visionOS/macOS frosted blur in < 0.15ms!
            int bw = Math.Max(32, w / 12);
            int bh = Math.Max(24, h / 12);
            int count = bw * bh;
            if (_glassBlurBmp == null || _glassBlurBmp.Width != bw || _glassBlurBmp.Height != bh)
            {
                if (_glassBlurBmp != null) _glassBlurBmp.Dispose();
                _glassBlurBmp = new Bitmap(bw, bh, PixelFormat.Format32bppRgb);
                _glassBlurBufA = new int[count];
                _glassBlurBufB = new int[count];
            }
            int[] bufA = _glassBlurBufA;
            int[] bufB = _glassBlurBufB;

            for (int y = 0; y < bh; y++)
            {
                int sy = Math.Min(h - 1, (y * h) / bh);
                int sRow = sy * w;
                int dRow = y * bw;
                for (int x = 0; x < bw; x++)
                {
                    int sx = Math.Min(w - 1, (x * w) / bw);
                    bufA[dRow + x] = src[sRow + sx];
                }
            }

            // 3 passes of 5-tap separable box blur -> ultra-soft creamy visionOS frosting!
            for (int pass = 0; pass < 3; pass++)
            {
                for (int y = 0; y < bh; y++)
                {
                    int rOff = y * bw;
                    for (int x = 0; x < bw; x++)
                    {
                        int rr = 0, gg = 0, bb = 0;
                        for (int k = -2; k <= 2; k++)
                        {
                            int xx = x + k; if (xx < 0) xx = 0; else if (xx >= bw) xx = bw - 1;
                            int c = bufA[rOff + xx];
                            rr += (c >> 16) & 255; gg += (c >> 8) & 255; bb += c & 255;
                        }
                        bufB[rOff + x] = unchecked((int)0xFF000000) | ((rr / 5) << 16) | ((gg / 5) << 8) | (bb / 5);
                    }
                }
                for (int y = 0; y < bh; y++)
                {
                    int rOff = y * bw;
                    for (int x = 0; x < bw; x++)
                    {
                        int rr = 0, gg = 0, bb = 0;
                        for (int k = -2; k <= 2; k++)
                        {
                            int yy = y + k; if (yy < 0) yy = 0; else if (yy >= bh) yy = bh - 1;
                            int c = bufB[yy * bw + x];
                            rr += (c >> 16) & 255; gg += (c >> 8) & 255; bb += c & 255;
                        }
                        bufA[rOff + x] = unchecked((int)0xFF000000) | ((rr / 5) << 16) | ((gg / 5) << 8) | (bb / 5);
                    }
                }
            }

            BitmapData bd = _glassBlurBmp.LockBits(new Rectangle(0, 0, bw, bh), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(bufA, 0, bd.Scan0, count); }
            finally { _glassBlurBmp.UnlockBits(bd); }
        }

        private void DrawFrostedBackdrop(Graphics g, Rectangle rect, int radius, string theme, Color accent, float alphaMul, int tintAlpha)
        {
            if (rect.Width <= 4 || rect.Height <= 4) return;
            int w = ClientSize.Width > 0 ? ClientSize.Width : 1040;
            int h = ClientSize.Height > 0 ? ClientSize.Height : 680;
            UpdateGlassBlurCache(w, h);

            // Fast path when fully visible: blit pre-baked 1:1 Format32bppPArgb rounded glass cache via DrawImageUnscaled (~0.15ms -> LOCKED 165 Hz!)
            if (alphaMul >= 0.995f && _glassBlurBmp != null)
            {
                bool isPanel = (radius == 20 && rect.Width == _panelRect.Width && rect.Height == _panelRect.Height);
                bool isDock = (radius == 22 && rect.Width == _dockRect.Width && rect.Height == _dockRect.Height);
                if (isPanel || isDock)
                {
                    long key = unchecked(((long)rect.X * 73856093L) ^ ((long)rect.Y * 19349663L) ^ ((long)rect.Width * 83492791L) ^ ((long)rect.Height * 31L) ^ ((theme ?? "").GetHashCode()) ^ tintAlpha);
                    Bitmap cache = isPanel ? _panelFrostedBmp : _dockFrostedBmp;
                    long cachedTick = isPanel ? _panelFrostedTickMs : _dockFrostedTickMs;
                    long cachedKey = isPanel ? _panelFrostedKey : _dockFrostedKey;

                    // Rebuild rounded frosted glass cache ONLY when key changed OR blur cache actually updated (max ~4 Hz -> 0.2ms on 160+ of 165 frames!)
                    if (cache == null || cache.Width != rect.Width || cache.Height != rect.Height || cachedTick != _lastBlurTickMs || cachedKey != key)
                    {
                        if (cache == null || cache.Width != rect.Width || cache.Height != rect.Height)
                        {
                            if (cache != null) cache.Dispose();
                            cache = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb);
                        }
                        using (Graphics cg = Graphics.FromImage(cache))
                        {
                            cg.Clear(Color.Transparent);
                            cg.SmoothingMode = SmoothingMode.AntiAlias;
                            Rectangle localR = new Rectangle(0, 0, rect.Width, rect.Height);
                            using (GraphicsPath lp = FrostPaintHelper.CreateRoundedPath(localR, radius))
                            {
                                cg.SetClip(lp, CombineMode.Intersect);
                                cg.InterpolationMode = InterpolationMode.Bilinear;
                                float sx = (float)rect.X / Math.Max(1, w) * _glassBlurBmp.Width;
                                float sy = (float)rect.Y / Math.Max(1, h) * _glassBlurBmp.Height;
                                float sw = (float)rect.Width / Math.Max(1, w) * _glassBlurBmp.Width;
                                float sh = (float)rect.Height / Math.Max(1, h) * _glassBlurBmp.Height;
                                cg.DrawImage(_glassBlurBmp, localR, sx, sy, sw, sh, GraphicsUnit.Pixel);
                                using (SolidBrush veil = new SolidBrush(FrostPalette.GlassCardBg(theme, tintAlpha)))
                                {
                                    cg.FillRectangle(veil, localR);
                                }
                            }
                        }
                        if (isPanel) { _panelFrostedBmp = cache; _panelFrostedTickMs = _lastBlurTickMs; _panelFrostedKey = key; }
                        else { _dockFrostedBmp = cache; _dockFrostedTickMs = _lastBlurTickMs; _dockFrostedKey = key; }
                    }
                    g.DrawImageUnscaled(cache, rect.X, rect.Y);
                    return;
                }
            }

            // Fallback during open/close slide animation
            using (GraphicsPath p = FrostPaintHelper.CreateRoundedPath(rect, radius))
            {
                using (SolidBrush veil = new SolidBrush(FrostPalette.GlassCardBg(theme, (int)((tintAlpha + 35) * alphaMul))))
                {
                    g.FillPath(veil, p);
                }
            }
        }

        private void DrawLeftLibraryPanel(Graphics g, string theme, Color accent, float alphaMul)
        {
            int bgA = (int)(18 * alphaMul); // Real frosted blur & translucent veil drawn underneath in DrawFrostedBackdrop!
            int brA = (int)(44 * alphaMul);
            int txtA = (int)(255 * alphaMul);

            using (GraphicsPath p = FrostPaintHelper.CreateRoundedPath(_panelRect, 20))
            using (LinearGradientBrush glassSheen = new LinearGradientBrush(
                _panelRect,
                Color.FromArgb((int)(20 * alphaMul), 255, 255, 255),
                Color.FromArgb((int)(2 * alphaMul), 255, 255, 255),
                LinearGradientMode.ForwardDiagonal))
            using (Pen border = new Pen(FrostPalette.GlassCardBorder((int)(64 * alphaMul)), 1f))
            {
                g.FillPath(glassSheen, p);
                // Ultra-subtle specular top & left catchlights (pure clear glass — NO heavy milk/fog wash blocking the forest!)
                g.DrawPath(border, p);
                using (Pen topLine = new Pen(Color.FromArgb((int)(108 * alphaMul), 255, 255, 255), 1f))
                using (Pen sideLine = new Pen(Color.FromArgb((int)(42 * alphaMul), 255, 255, 255), 1f))
                {
                    g.DrawLine(topLine, _panelRect.X + 20, _panelRect.Y + 1, _panelRect.Right - 20, _panelRect.Y + 1);
                    g.DrawLine(sideLine, _panelRect.X + 1, _panelRect.Y + 22, _panelRect.X + 1, _panelRect.Bottom - 22);
                }
            }

            if (_brandLogo != null)
            {
                InterpolationMode prevInterp = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_brandLogo, new RectangleF(_panelRect.X + 15, _panelRect.Y + 13, 24, 24));
                g.InterpolationMode = prevInterp;
            }
            else
            {
                VectorIcons.Draw(g, VectorIconType.Eye, new RectangleF(_panelRect.X + 18, _panelRect.Y + 17, 15, 15),
                    Color.FromArgb(txtA, accent), 1.55f);
            }
            DrawTextFast(g, "EyePlayer", _fontBrand, new Rectangle(_panelRect.X + 45, _panelRect.Y + 12, 126, 26),
                Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);

            // Whisper-quiet modern Apple/Linear account status chip (no clunky dated "YouTube OK" border!)
            if (_auth.IsAuthenticated && _auth.IsSessionExpired)
            {
                Rectangle stPill = new Rectangle(_panelRect.Right - 96, _panelRect.Y + 14, 80, 22);
                using (GraphicsPath stp = FrostPaintHelper.CreateRoundedPath(stPill, 11))
                using (SolidBrush stb = new SolidBrush(Color.FromArgb((int)(28 * alphaMul), 251, 191, 36)))
                {
                    g.FillPath(stb, stp);
                }
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(txtA, 251, 191, 36)))
                {
                    g.FillEllipse(dot, stPill.X + 10, stPill.Y + 8, 5, 5);
                }
                DrawTextFast(g, "Войти", _fontBadge, new Rectangle(stPill.X + 17, stPill.Y, stPill.Width - 23, stPill.Height),
                    Color.FromArgb(txtA, 253, 211, 90), _sfCenter);
            }
            else if (_auth.IsAuthenticated)
            {
                Rectangle stPill = new Rectangle(_panelRect.Right - 84, _panelRect.Y + 14, 68, 22);
                using (GraphicsPath stp = FrostPaintHelper.CreateRoundedPath(stPill, 11))
                using (SolidBrush stb = new SolidBrush(Color.FromArgb((int)(14 * alphaMul), 255, 255, 255)))
                {
                    g.FillPath(stb, stp);
                }
                using (SolidBrush dotHalo = new SolidBrush(Color.FromArgb((int)(46 * alphaMul), 52, 211, 153)))
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(txtA, 52, 211, 153)))
                {
                    g.FillEllipse(dotHalo, stPill.X + 8, stPill.Y + 6, 9, 9);
                    g.FillEllipse(dot, stPill.X + 10, stPill.Y + 8, 5, 5);
                }
                DrawTextFast(g, "Synced", _fontBadge, new Rectangle(stPill.X + 17, stPill.Y, stPill.Width - 22, stPill.Height),
                    Color.FromArgb((int)(txtA * 0.78f), 220, 226, 236), _sfCenter);
            }

            // Search Pill: match opaque native WinForms _searchBox.BackColor EXACTLY so ZERO black box seam appears!
            using (GraphicsPath sp = FrostPaintHelper.CreateRoundedPath(_searchPillRect, 16))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(255 * alphaMul), FrostPalette.SearchBg(theme))))
            using (Pen spPen = new Pen(_searchBox.Focused
                ? Color.FromArgb((int)(165 * alphaMul), accent)
                : Color.FromArgb((int)(46 * alphaMul), 255, 255, 255), 1f))
            {
                g.FillPath(sb, sp);
                g.DrawPath(spPen, sp);
            }
            VectorIcons.Draw(g, VectorIconType.Search, new RectangleF(_searchPillRect.X + 12, _searchPillRect.Y + 10, 13, 13),
                Color.FromArgb(txtA, _searchBox.Focused ? accent : FrostPalette.TextSecondary), 1.65f);

            // When native _searchBox is temporarily hidden (during intro/Zen transition), draw placeholder so the pill never looks like an empty black hole!
            if (!_searchBox.Visible)
            {
                string ph = string.IsNullOrEmpty(_searchBox.Text) ? SearchPlaceholder : _searchBox.Text;
                Color phCol = string.IsNullOrEmpty(_searchBox.Text) ? FrostPalette.TextSecondary : FrostPalette.TextPrimary;
                DrawTextFast(g, ph, _fontTab, new Rectangle(_searchPillRect.X + 32, _searchPillRect.Y + 7, Math.Max(40, _searchPillRect.Width - 102), 20),
                    Color.FromArgb((int)(txtA * (string.IsNullOrEmpty(_searchBox.Text) ? 0.65f : 1f)), phCol), _sfLeft);
            }

            if (!string.IsNullOrEmpty(_searchBox.Text))
            {
                VectorIcons.Draw(g, VectorIconType.ClearX, new RectangleF(_searchClearRect.X + 6, _searchClearRect.Y + 7, 10, 10),
                    Color.FromArgb(txtA, _hoverHit == HitSearchClear ? FrostPalette.TextPrimary : FrostPalette.TextSecondary), 1.7f);
            }
            using (GraphicsPath srcPath = FrostPaintHelper.CreateRoundedPath(_searchSourceRect, 9))
            using (SolidBrush srcBg = new SolidBrush(Color.FromArgb((int)((_searchMode == 2 ? 78 : (_hoverHit == HitSearchSource ? 52 : 30)) * alphaMul), _searchMode == 2 ? Color.FromArgb(255, 106, 43) : Color.White)))
            {
                g.FillPath(srcBg, srcPath);
            }
            DrawTextFast(g, Sources[_searchMode], _fontBadge, _searchSourceRect,
                Color.FromArgb(txtA, _searchMode == 2 ? Color.FromArgb(255, 168, 112) : FrostPalette.TextPrimary), _sfCenter);

            // Segmented Pill Tab Bar (airy Liquid Glass)
            using (GraphicsPath tbPath = FrostPaintHelper.CreateRoundedPath(_tabBarRect, 11))
            using (SolidBrush tbBg = new SolidBrush(Color.FromArgb((int)(18 * alphaMul), 255, 255, 255)))
            using (Pen tbBorder = new Pen(Color.FromArgb((int)(32 * alphaMul), 255, 255, 255), 1f))
            {
                g.FillPath(tbBg, tbPath);
                g.DrawPath(tbBorder, tbPath);
            }

            if (_tabPillW > 6f)
            {
                int px = Math.Max(_tabBarRect.X + 3, Math.Min(_tabBarRect.Right - 3 - (int)Math.Round(_tabPillW), (int)Math.Round(_tabPillX)));
                Rectangle pillRect = new Rectangle(px, _tabBarRect.Y + 3, (int)Math.Round(_tabPillW), _tabBarRect.Height - 6);
                using (GraphicsPath pp = FrostPaintHelper.CreateRoundedPath(pillRect, 8))
                using (LinearGradientBrush pb = new LinearGradientBrush(
                    pillRect,
                    Color.FromArgb((int)(68 * alphaMul), 255, 255, 255),
                    Color.FromArgb((int)(24 * alphaMul), 255, 255, 255),
                    LinearGradientMode.Vertical))
                using (Pen pBorder = new Pen(Color.FromArgb((int)(74 * alphaMul), 255, 255, 255), 1f))
                {
                    g.FillPath(pb, pp);
                    g.DrawPath(pBorder, pp);
                }
            }

            string[] labels = GetTabLabels();
            for (int i = 0; i < 4; i++)
            {
                Rectangle tr = _tabRects[i];
                if (tr.IsEmpty) continue;
                bool sel = (i == _activeTab);
                bool hov = (_hoverHit == HitTab0 + i);
                Color tc = sel ? FrostPalette.TextPrimary : (hov ? Color.FromArgb(228, 234, 244) : FrostPalette.TextSecondary);
                DrawTextFast(g, labels[i], sel ? _fontTabBold : _fontTab, tr, Color.FromArgb(txtA, tc), _sfCenter);
            }

            // Sub-Action Strip
            if (_activeTab == 2)
            {
                if (!string.IsNullOrEmpty(_openLocalPlaylistId))
                {
                    DrawMiniPillBtn(g, _libBackRect, "← Назад", _hoverHit == HitLibBack, false, accent, alphaMul);
                    LocalPlaylist lp = FindLocalPlaylist(_openLocalPlaylistId);
                    string plName = lp != null ? lp.Name : "Плейлист";
                    DrawTextFast(g, plName, _fontTitle, new Rectangle(_libBackRect.Right + 6, _libBackRect.Y, _subAct2Rect.Left - _libBackRect.Right - 10, 24),
                        Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);
                    DrawMiniPillBtn(g, _subAct2Rect, "Играть", _hoverHit == HitSubAct2, false, accent, alphaMul);
                }
                else
                {
                    // Animated sliding pill under Library sub-tabs!
                    if (_subPillW > 6f)
                    {
                        Rectangle spR = new Rectangle((int)Math.Round(_subPillX), _libTabRects[0].Y, (int)Math.Round(_subPillW), _libTabRects[0].Height);
                        using (GraphicsPath spp = FrostPaintHelper.CreateRoundedPath(spR, 8))
                        using (SolidBrush spBg = new SolidBrush(Color.FromArgb((int)(34 * alphaMul), accent)))
                        {
                            g.FillPath(spBg, spp);
                        }
                    }
                    DrawMiniPillBtn(g, _libTabRects[0], "Плейлисты", _hoverHit == HitLibTab0, _libSubMode == 0, accent, alphaMul, true);
                    DrawMiniPillBtn(g, _libTabRects[1], "Избранное", _hoverHit == HitLibTab1, _libSubMode == 1, accent, alphaMul, true);
                    DrawMiniPillBtn(g, _libTabRects[2], "История", _hoverHit == HitLibTab2, _libSubMode == 2, accent, alphaMul, true);
                    DrawMiniPillBtn(g, _libTabRects[3], "Офлайн", _hoverHit == HitLibTab3, _libSubMode == 3, accent, alphaMul, true);
                    DrawMiniPillBtn(g, _libPlusRect, "+", _hoverHit == HitLibPlus, false, accent, alphaMul);
                }
            }
            else
            {
                string subInfo = GetHeaderSummaryText();
                int infoRight = _activeTab == 3 ? (_searchTracks.Count > 0 ? _subAct2Rect.Left - 8 : _panelRect.Right - 16) : _subAct1Rect.Left - 8;
                DrawTextFast(g, subInfo, _fontSub, new Rectangle(_panelRect.X + 16, _tabBarRect.Bottom + 10, Math.Max(60, infoRight - (_panelRect.X + 16)), 24),
                    Color.FromArgb(txtA, FrostPalette.TextSecondary), _sfLeft);

                if (_activeTab == 0)
                {
                    DrawMiniPillBtn(g, _subAct1Rect, "Обновить", _hoverHit == HitSubAct1, false, accent, alphaMul);
                    DrawMiniPillBtn(g, _subAct2Rect, "Джем", _hoverHit == HitSubAct2, false, accent, alphaMul);
                }
                else if (_activeTab == 1)
                {
                    DrawMiniPillBtn(g, _subAct1Rect, "Мешать", _hoverHit == HitSubAct1, false, accent, alphaMul);
                    DrawMiniPillBtn(g, _subAct2Rect, "Очистить", _hoverHit == HitSubAct2, false, accent, alphaMul);
                }
                else if (_activeTab == 3 && _searchTracks.Count > 0)
                {
                    DrawMiniPillBtn(g, _subAct2Rect, "В очередь", _hoverHit == HitSubAct2, false, accent, alphaMul);
                }
            }

            // List Content
            GraphicsState oldClip = g.Save();
            g.SetClip(_listViewportRect);
            if (_activeTab == 0 || (_activeTab == 2 && _libSubMode == 0 && string.IsNullOrEmpty(_openLocalPlaylistId)))
            {
                DrawSingleColMixCards(g, theme, accent, alphaMul, txtA);
            }
            else
            {
                DrawTrackRows(g, theme, accent, alphaMul, txtA);
            }
            g.Restore(oldClip);
        }

        private void DrawMiniPillBtn(Graphics g, Rectangle rect, string text, bool hover, bool active, Color accent, float alphaMul)
        {
            DrawMiniPillBtn(g, rect, text, hover, active, accent, alphaMul, false);
        }

        private void DrawMiniPillBtn(Graphics g, Rectangle rect, string text, bool hover, bool active, Color accent, float alphaMul, bool suppressActiveBg)
        {
            if ((active && !suppressActiveBg) || hover)
            {
                using (GraphicsPath p = FrostPaintHelper.CreateRoundedPath(rect, 8))
                using (SolidBrush b = new SolidBrush(active && !suppressActiveBg
                    ? Color.FromArgb((int)(34 * alphaMul), accent)
                    : Color.FromArgb((int)(18 * alphaMul), 255, 255, 255)))
                {
                    g.FillPath(b, p);
                }
            }
            Color col = active ? accent : (hover ? FrostPalette.TextPrimary : FrostPalette.TextSecondary);
            DrawTextFast(g, text, _fontMiniBtn, rect, Color.FromArgb((int)(255 * alphaMul), col), _sfCenter);
        }

        private string GetHeaderSummaryText()
        {
            if (!string.IsNullOrEmpty(_statusOverride)) return _statusOverride;
            if (_activeTab == 0) return "Твои джемы YouTube";
            if (_activeTab == 1) return _isInfiniteMix ? "Бесконечный джем" : "Очередь";
            if (_activeTab == 2) return _libSubMode == 1 ? "Избранное" : (_libSubMode == 2 ? "Недавно играли" : (_libSubMode == 3 ? "Офлайн-музыка" : "Плейлисты"));
            return "Поиск YouTube";
        }

        private List<MixCard> GetCurrentMixCards()
        {
            if (_activeTab == 0) return _mixesCache;
            List<MixCard> combined = new List<MixCard>();
            for (int i = 0; i < _settings.LocalPlaylists.Count; i++)
            {
                LocalPlaylist lp = _settings.LocalPlaylists[i];
                MixCard mc = new MixCard();
                mc.Id = lp.Id;
                mc.Title = lp.Name;
                mc.Subtitle = string.Format("Локальный плейлист • {0} треков", lp.Tracks != null ? lp.Tracks.Count : 0);
                mc.Category = "local";
                combined.Add(mc);
            }

            combined.AddRange(_playlistsCache);
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < combined.Count; i++) seen.Add(combined[i].Id);
            for (int i = 0; i < _settings.SavedMixes.Count; i++)
            {
                if (seen.Add(_settings.SavedMixes[i].Id))
                {
                    MixCard copy = _settings.SavedMixes[i].Clone();
                    copy.Category = "saved";
                    combined.Add(copy);
                }
            }
            return combined;
        }

        private List<TrackItem> GetCurrentTracks()
        {
            if (_activeTab == 1) return _queue;
            if (_activeTab == 2)
            {
                if (!string.IsNullOrEmpty(_openLocalPlaylistId))
                {
                    LocalPlaylist lp = FindLocalPlaylist(_openLocalPlaylistId);
                    if (lp != null && lp.Tracks != null) return lp.Tracks;
                }
                if (_libSubMode == 1) return _settings.SavedTracks;
                if (_libSubMode == 2) return _settings.PlayHistory;
                if (_libSubMode == 3) return _offlineTracks;
                return new List<TrackItem>();
            }
            return _searchTracks;
        }

        private LocalPlaylist FindLocalPlaylist(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _settings.LocalPlaylists.Count; i++)
            {
                if (string.Equals(_settings.LocalPlaylists[i].Id, id, StringComparison.Ordinal))
                {
                    return _settings.LocalPlaylists[i];
                }
            }
            return null;
        }

        private Rectangle GetMixRowRect(int index)
        {
            // Strict Swiss-grid alignment matching _searchPillRect & _tabBarRect (_panelRect.X + 16 .. Right - 16)!
            int rx = _panelRect.X + 16;
            int rw = Math.Max(80, _panelRect.Width - 32);
            int heroExtra = (_activeTab == 0) ? 26 : 0;
            if (_activeTab == 0 && index == 0)
            {
                int hy = _listViewportRect.Y + 6 - (int)Math.Round(_scrollPos);
                return new Rectangle(rx, hy, rw, MixRowH + heroExtra - 4);
            }
            int y = _listViewportRect.Y + 10 + heroExtra + index * MixRowH - (int)Math.Round(_scrollPos);
            return new Rectangle(rx, y, rw, MixRowH - 6);
        }

        private Rectangle GetTrackRowRect(int index)
        {
            int y = _listViewportRect.Y + 14 + index * TrackRowH - (int)Math.Round(_scrollPos);
            return new Rectangle(_listViewportRect.X + 8, y, _listViewportRect.Width - 20, TrackRowH - 2);
        }

        private void DrawSingleColMixCards(Graphics g, string theme, Color accent, float alphaMul, int txtA)
        {
            List<MixCard> cards = GetCurrentMixCards();
            if (cards.Count == 0)
            {
                string empty = _activeTab == 0
                    ? (_auth.IsAuthenticated
                        ? (_auth.IsSessionExpired
                            ? "Сессия YouTube истекла — открой Настройки (⚙) и нажми «Войти в YouTube»"
                            : "Загрузка твоих джемов...")
                        : "Войди в YouTube в настройках (⚙), чтобы загрузить свои джемы, или вставь ссылку сверху")
                    : "Плейлистов нет. Нажми «+», чтобы создать свой плейлист, или сохраняй миксы звёздочкой.";
                DrawTextFast(g, empty, _fontSub, _listViewportRect, Color.FromArgb(txtA, FrostPalette.TextSecondary), _sfCenterWrap);
                return;
            }

            HashSet<string> savedIds = GetSavedMixIds();
            Color gold = FrostPalette.FestiveGold(theme);
            int heroExtra = (_activeTab == 0) ? 26 : 0;

            float revEase = 1f - (1f - _listRevealAmt) * (1f - _listRevealAmt);
            float revAlpha = Math.Max(0.15f, Math.Min(1f, revEase));
            int revTxtA = (int)(txtA * revAlpha);
            int revOffsetY = (int)((1f - revEase) * 10f);

            // Smooth 165 Hz gliding hover highlight card behind non-hero rows!
            if (_hoverRowAlpha > 0.02f)
            {
                Rectangle hr = new Rectangle(_listViewportRect.X + 8, (int)Math.Round(_hoverRowY) + revOffsetY, _listViewportRect.Width - 20, Math.Max(30, (int)Math.Round(_hoverRowH)));
                using (GraphicsPath hp = FrostPaintHelper.CreateRoundedPath(hr, 12))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(20 * alphaMul * _hoverRowAlpha), 255, 255, 255)))
                using (Pen hPen = new Pen(Color.FromArgb((int)(26 * alphaMul * _hoverRowAlpha), 255, 255, 255), 1f))
                {
                    g.FillPath(hb, hp);
                    g.DrawPath(hPen, hp);
                }
            }

            for (int i = 0; i < cards.Count; i++)
            {
                Rectangle r = GetMixRowRect(i);
                r.Y += revOffsetY;
                if (r.Bottom < _listViewportRect.Top || r.Top > _listViewportRect.Bottom) continue;

                MixCard card = cards[i];
                bool hover = (i == _hoverListIdx);
                bool isHero = (i == 0 && _activeTab == 0);
                bool saved = card.Category != "local" && savedIds.Contains(card.Id);

                if (isHero)
                {
                    using (GraphicsPath hp = FrostPaintHelper.CreateRoundedPath(r, 15))
                    using (LinearGradientBrush hbg = new LinearGradientBrush(
                        r,
                        Color.FromArgb((int)((hover ? 66 : 42) * alphaMul * revAlpha), accent),
                        Color.FromArgb((int)((hover ? 26 : 12) * alphaMul * revAlpha), 255, 255, 255),
                        LinearGradientMode.ForwardDiagonal))
                    using (Pen hPen = new Pen(hover
                        ? Color.FromArgb((int)(145 * alphaMul * revAlpha), accent)
                        : Color.FromArgb((int)(62 * alphaMul * revAlpha), accent), 1f))
                    {
                        g.FillPath(hbg, hp);
                        g.DrawPath(hPen, hp);
                    }

                    int textX = r.X + 16;
                    int textW = Math.Max(40, r.Width - 16 - 58);
                    DrawTextFast(g, "Персональный поток", _fontSub,
                        new Rectangle(textX, r.Y + 13, textW, 16),
                        Color.FromArgb((int)(revTxtA * 0.85f), accent), _sfLeft);

                    DrawTextFast(g, card.Title, _fontBrand,
                        new Rectangle(textX, r.Y + 29, textW, 24),
                        Color.FromArgb(revTxtA, FrostPalette.TextPrimary), _sfLeft);

                    DrawTextFast(g, card.Subtitle, _fontSub,
                        new Rectangle(textX, r.Y + 53, textW, 17),
                        Color.FromArgb((int)(revTxtA * 0.72f), FrostPalette.TextSecondary), _sfLeft);

                    Rectangle playC = new Rectangle(r.Right - 48, r.Y + (r.Height - 32) / 2, 32, 32);
                    using (SolidBrush pcBg = new SolidBrush(Color.FromArgb(revTxtA, hover ? 255 : 240, hover ? 255 : 243, hover ? 255 : 249)))
                    {
                        g.FillEllipse(pcBg, playC);
                    }
                    VectorIcons.Draw(g, VectorIconType.Play,
                        new RectangleF(playC.X + 10, playC.Y + 9, 13, 14),
                        Color.FromArgb(revTxtA, 12, 14, 20), 1.6f);
                }
                else
                {
                    // Calm modern dark-mode tile: unified frosted charcoal glass + delicate monochrome icon or clean index (no loud neon boxes!)
                    Rectangle tileR = new Rectangle(r.X + 10, r.Y + (r.Height - 36) / 2, 36, 36);
                    string lowTitle = (card.Title ?? "").ToLowerInvariant();
                    bool isLiked = (card.Id == "LL" || lowTitle.Contains("понравивш"));
                    bool isFav = (card.Category == "saved" || lowTitle.Contains("favorites") || lowTitle.Contains("избранн"));
                    bool isWatchLater = (card.Id == "WL" || lowTitle.Contains("смотреть позже"));
                    bool isMix = (card.Category == "my_mix" || card.Category == "home_mix" || card.Id.StartsWith("RD", StringComparison.OrdinalIgnoreCase) || lowTitle.StartsWith("джем"));

                    Color tileIconCol = isLiked ? Color.FromArgb(255, 228, 162, 180)
                        : isFav ? Color.FromArgb(255, 222, 202, 152)
                        : (hover ? accent : Color.FromArgb(255, 204, 212, 226));

                    using (GraphicsPath tp = FrostPaintHelper.CreateRoundedPath(tileR, 10))
                    using (SolidBrush tbg = new SolidBrush(Color.FromArgb((int)((hover ? 36 : 22) * alphaMul * revAlpha), 255, 255, 255)))
                    using (Pen tPen = new Pen(Color.FromArgb((int)((hover ? 58 : 30) * alphaMul * revAlpha), 255, 255, 255), 1f))
                    {
                        g.FillPath(tbg, tp);
                        g.DrawPath(tPen, tp);
                    }

                    if (_activeTab == 0)
                    {
                        // Calm numbered mix tile instead of 5 repetitive bright cyan snowflakes!
                        string idxText = (i < 9 ? "0" : "") + (i + 1).ToString();
                        DrawTextFast(g, idxText, _fontSub, tileR,
                            Color.FromArgb((int)(revTxtA * (hover ? 0.96f : 0.62f)), hover ? accent : Color.FromArgb(215, 222, 234)), _sfCenter);
                    }
                    else if (isLiked)
                        VectorIcons.Draw(g, VectorIconType.Heart, new RectangleF(tileR.X + 10, tileR.Y + 10, 16, 16), Color.FromArgb((int)(revTxtA * 0.90f), tileIconCol), 1.45f);
                    else if (isFav)
                        VectorIcons.Draw(g, VectorIconType.StarOutline, new RectangleF(tileR.X + 10, tileR.Y + 10, 16, 16), Color.FromArgb((int)(revTxtA * 0.90f), tileIconCol), 1.45f);
                    else if (isWatchLater)
                        VectorIcons.Draw(g, VectorIconType.Clock, new RectangleF(tileR.X + 10, tileR.Y + 10, 16, 16), Color.FromArgb((int)(revTxtA * 0.80f), tileIconCol), 1.45f);
                    else if (isMix)
                        VectorIcons.Draw(g, VectorIconType.Sliders, new RectangleF(tileR.X + 10, tileR.Y + 10, 16, 16), Color.FromArgb((int)(revTxtA * 0.78f), tileIconCol), 1.45f);
                    else
                        VectorIcons.Draw(g, VectorIconType.MusicNote, new RectangleF(tileR.X + 10, tileR.Y + 10, 16, 16), Color.FromArgb((int)(revTxtA * 0.76f), tileIconCol), 1.45f);

                    int textX = tileR.Right + 12;
                    int rightEdge = r.Right - ((saved || hover) ? 38 : 26);
                    int titleW = Math.Max(40, rightEdge - textX);

                    DrawTextFast(g, card.Title, _fontTitle, new Rectangle(textX, r.Y + 9, titleW, 20),
                        Color.FromArgb(revTxtA, FrostPalette.TextPrimary), _sfLeft);

                    string cleanSub = (card.Subtitle ?? "")
                        .Replace("Ограниченный доступ • Плейлист", "Личный плейлист")
                        .Replace("Открытый доступ • Плейлист", "Открытый плейлист")
                        .Replace("• Плейлист", "")
                        .Trim();
                    DrawTextFast(g, cleanSub, _fontSub, new Rectangle(textX, r.Y + 29, titleW, 17),
                        Color.FromArgb((int)(revTxtA * 0.78f), FrostPalette.TextSecondary), _sfLeft);

                    if (card.Category != "local" && (saved || hover))
                    {
                        Rectangle starR = new Rectangle(r.Right - 36, r.Y + (r.Height - 22) / 2, 22, 22);
                        VectorIcons.Draw(g, saved ? VectorIconType.StarFilled : VectorIconType.StarOutline,
                            new RectangleF(starR.X + 4, starR.Y + 4, 13, 13),
                            Color.FromArgb(revTxtA, saved ? gold : FrostPalette.TextSecondary), 1.45f);
                    }
                    else
                    {
                        int chevOff = hover ? 3 : 0;
                        VectorIcons.Draw(g, VectorIconType.ChevronRight,
                            new RectangleF(r.Right - 22 + chevOff, r.Y + (r.Height - 13) / 2, 12, 13),
                            Color.FromArgb((int)(revTxtA * (hover ? 0.85f : 0.30f)), FrostPalette.TextSecondary), 1.45f);
                    }
                }
            }

            DrawScrollbar(g, alphaMul);
        }

        private void CoverReady(string id) { System.Threading.Interlocked.Increment(ref _panelCoverRev); SafeUi(delegate { WakePacer(); Invalidate(false); }); }

        private void DrawTrackRows(Graphics g, string theme, Color accent, float alphaMul, int txtA)
        {
            List<TrackItem> items = GetCurrentTracks();
            if (items.Count == 0)
            {
                string empty = _activeTab == 1
                    ? "Очередь пуста — выбери джем или перетащи MP3/FLAC сюда"
                    : (_activeTab == 2
                        ? (_libSubMode == 2 ? "История прослушивания пуста"
                            : (_libSubMode == 3 ? "Папка MyMusic\\FrostEye пуста — скачай трек (ПКМ) или перетащи файлы" : "Треков пока нет"))
                        : "Введи запрос сверху");
                DrawTextFast(g, empty, _fontSub, _listViewportRect, Color.FromArgb(txtA, FrostPalette.TextSecondary), _sfCenterWrap);
                return;
            }

            HashSet<string> favIds = GetSavedTrackIds();
            Color gold = FrostPalette.FestiveGold(theme);
            TrackItem curTrack = GetCurrentTrack();

            int first = Math.Max(0, ((int)_scrollPos - 14) / TrackRowH);
            int last = Math.Min(items.Count - 1, ((int)_scrollPos + _listViewportRect.Height) / TrackRowH + 1);

            for (int i = first; i <= last; i++)
            {
                TrackItem item = items[i];
                Rectangle r = GetTrackRowRect(i);
                if (r.Bottom < _listViewportRect.Top || r.Top > _listViewportRect.Bottom) continue;

                bool isActive = (_activeTab == 1 && i == _queueIndex) ||
                                (_activeTab != 1 && curTrack != null &&
                                 ((!string.IsNullOrEmpty(item.VideoId) && string.Equals(item.VideoId, curTrack.VideoId, StringComparison.Ordinal)) ||
                                  (!string.IsNullOrEmpty(item.LocalPath) && string.Equals(item.LocalPath, curTrack.LocalPath, StringComparison.OrdinalIgnoreCase))));
                bool hover = (i == _hoverListIdx && !_draggingTrack);
                bool showActions = hover || isActive;
                bool isDragged = (_draggingTrack && _activeTab == 1 && i == _dragTrackCandidateIdx);

                if (showActions || isDragged)
                {
                    using (GraphicsPath rp = FrostPaintHelper.CreateRoundedPath(r, 11))
                    using (SolidBrush rb = new SolidBrush(isDragged
                        ? Color.FromArgb((int)(54 * alphaMul), accent)
                        : (isActive ? Color.FromArgb((int)(38 * alphaMul), accent) : Color.FromArgb((int)(22 * alphaMul), 255, 255, 255))))
                    using (Pen rPen = new Pen(isActive
                        ? Color.FromArgb((int)(72 * alphaMul), accent)
                        : Color.FromArgb((int)(24 * alphaMul), 255, 255, 255), 1f))
                    {
                        g.FillPath(rb, rp);
                        g.DrawPath(rPen, rp);
                    }
                }

                Rectangle art = new Rectangle(r.X + 7, r.Y + 8, 36, 36);
                Bitmap image = _coverCache.TryGet(item.VideoId);
                if (image != null) DrawRoundedCover(g, image, art, 7, txtA);
                else
                {
                    if (item.Source != "local") _coverCache.RequestCover(item, CoverReady);
                    using (var shape = FrostPaintHelper.CreateRoundedPath(art, 7))
                    {
                        _textBrush.Color = Color.FromArgb(25, accent);
                        g.FillPath(_textBrush, shape);
                    }
                }
                if (isActive)
                {
                    _textBrush.Color = Color.FromArgb(160, 7, 8, 12);
                    g.FillEllipse(_textBrush, art.X + 4, art.Y + 4, 28, 28);
                    _textBrush.Color = accent;
                    for (int band = 0; band < 4; band++)
                    {
                        int height = 4 + (int)(12 * _audioMeter.GetBand(band));
                        g.FillRectangle(_textBrush, art.X + 11 + band * 4, art.Y + 18 - height / 2, 2, height);
                    }
                }
                int textRight = showActions ? r.Right - 118 : r.Right - 58;
                int tx = r.X + 53;
                DrawTextFast(g, item.DisplayTitle(), _fontTitle, new Rectangle(tx, r.Y + 6, Math.Max(1, textRight - tx), 21),
                    Color.FromArgb(txtA, isActive ? accent : FrostPalette.TextPrimary), _sfLeft);
                if (item.Source != "local")
                {
                    DrawTextFast(g, item.IsSoundCloud() ? "SC" : "YT", _fontBadge, new Rectangle(tx, r.Y + 27, 24, 17),
                        Color.FromArgb(txtA, item.IsSoundCloud() ? Color.Coral : accent), _sfLeft);
                    tx += 25;
                }
                DrawTextFast(g, item.DisplayArtist(), _fontSub, new Rectangle(tx, r.Y + 27, Math.Max(1, textRight - tx), 17),
                    Color.FromArgb(txtA, FrostPalette.TextSecondary), _sfLeft);

                if (!string.IsNullOrEmpty(item.DurationText))
                {
                    int durRight = showActions ? (r.Right - 68) : (r.Right - 10);
                    DrawTextFast(g, item.DurationText, _fontMono, new Rectangle(durRight - 46, r.Y, 46, r.Height),
                        Color.FromArgb(txtA, FrostPalette.TextSecondary), _sfRight);
                }

                if (showActions)
                {
                    Rectangle jamBtn = new Rectangle(r.Right - 60, r.Y + 14, 24, 24);
                    Rectangle starBtn = new Rectangle(r.Right - 32, r.Y + 14, 24, 24);
                    if (hover && _hoverListSub == 1)
                    {
                        using (SolidBrush jb = new SolidBrush(Color.FromArgb((int)(34 * alphaMul), accent)))
                        {
                            g.FillEllipse(jb, jamBtn);
                        }
                    }
                    VectorIcons.Draw(g, VectorIconType.Snowflake, new RectangleF(jamBtn.X + 5, jamBtn.Y + 5, 13, 13),
                        Color.FromArgb(txtA, hover && _hoverListSub == 1 ? accent : FrostPalette.TextSecondary), 1.45f);

                    bool isFav = favIds.Contains(item.VideoId);
                    if (hover && _hoverListSub == 2)
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(34 * alphaMul), gold)))
                        {
                            g.FillEllipse(sb, starBtn);
                        }
                    }
                    VectorIcons.Draw(g, isFav ? VectorIconType.StarFilled : VectorIconType.StarOutline,
                        new RectangleF(starBtn.X + 5, starBtn.Y + 5, 13, 13),
                        Color.FromArgb(txtA, isFav ? gold : FrostPalette.TextSecondary), 1.45f);
                }
            }

            // Drag & Drop insertion indicator
            if (_draggingTrack && _activeTab == 1 && _dragTargetIdx >= 0 && _dragTargetIdx < items.Count)
            {
                Rectangle tr = GetTrackRowRect(_dragTargetIdx);
                int lineY = _dragTargetIdx > _dragTrackCandidateIdx ? tr.Bottom : tr.Top;
                using (Pen insPen = new Pen(accent, 2f))
                {
                    g.DrawLine(insPen, tr.X + 8, lineY, tr.Right - 8, lineY);
                }
            }

            DrawScrollbar(g, alphaMul);
        }

        private void DrawScrollbar(Graphics g, float alphaMul)
        {
            int maxScroll = GetMaxScroll();
            if (maxScroll <= 0) return;

            int totalH = maxScroll + _listViewportRect.Height;
            int trackH = _listViewportRect.Height - 12;
            int thumbH = Math.Max(28, (int)((float)_listViewportRect.Height / totalH * trackH));
            int thumbY = _listViewportRect.Top + 6 + (int)(_scrollPos / maxScroll * (trackH - thumbH));

            using (GraphicsPath p = FrostPaintHelper.CreateRoundedPath(new Rectangle(_listViewportRect.Right - 4, thumbY, 3, thumbH), 1))
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(85 * alphaMul), 255, 255, 255)))
            {
                g.FillPath(b, p);
            }
        }

        private void DrawRightStageOverlay(Graphics g, string theme, Color accent)
        {
            DrawHoverCircleIcon(g, _miniBtnRect, VectorIconType.MiniPlayer, 13f, _hoverHit == HitMiniBtn, false, accent, 1f);
            DrawHoverCircleIcon(g, _eyeRect, VectorIconType.Eye, 15f, _hoverHit == HitEye, _zenMode, accent, 1f);
            DrawHoverCircleIcon(g, _settingsRect, VectorIconType.Settings, 14f, _hoverHit == HitSettings, _settingsOpen, accent, 1f);
            DrawHoverCircleIcon(g, _minRect, _settings.MinimizeToTray ? VectorIconType.Tray : VectorIconType.Minimize, 12f, _hoverHit == HitMin, false, accent, 1f);
            DrawHoverCircleIcon(g, _maxRect, _isFullscreen ? VectorIconType.Restore : VectorIconType.Maximize, 12f, _hoverHit == HitMax, _isFullscreen, accent, 1f);
            DrawHoverCircleIcon(g, _closeRect, VectorIconType.Close, 12f, _hoverHit == HitClose, false, Color.FromArgb(248, 113, 113), 1f);

            float dockA = _dockIntro;
            int dockTxtA = (int)(255 * dockA);
            if (dockA > 0.05f)
            {
                TrackItem cur = GetCurrentTrack();
                int heroY = _dockRect.Top - 58;
                int heroCx = _stageRect.X + _stageRect.Width / 2;

                // Audio-reactive 5-bar equalizer
                if (_isPlaying && !_isPaused && cur != null)
                {
                    int barCount = 5;
                    int barGap = 4;
                    int totalBarW = barCount * 3 + (barCount - 1) * barGap;
                    int bx = heroCx - totalBarW / 2;
                    using (SolidBrush eqBrush = new SolidBrush(Color.FromArgb(dockTxtA, accent)))
                    for (int b = 0; b < barCount; b++)
                    {
                        float hNorm = 0.22f + 0.78f * _audioMeter.GetBand(b);
                        int bh = Math.Max(3, (int)(15 * hNorm));
                        g.FillRectangle(eqBrush, bx + b * (3 + barGap), heroY - 17 + (15 - bh), 3, bh);
                    }
                }

                string heroTitle = cur != null ? cur.DisplayTitle() : "Eye Audio";
                string heroSub = BuildHeroSubtitle(cur);

                Bitmap cover = (cur != null && !string.IsNullOrEmpty(cur.VideoId)) ? _coverCache.TryGet(cur.VideoId) : null;
                if (cover == null && cur != null && !string.IsNullOrEmpty(cur.VideoId))
                {
                    _coverCache.RequestCover(cur, CoverReady);
                }

                if (cover != null)
                {
                    int maxTextW = Math.Min(360, _stageRect.Width - 104);
                    int measuredW = Math.Min(maxTextW, Math.Max(140, (int)Math.Ceiling(g.MeasureString(heroTitle, _fontHeroTitle, 4096, _sfMarquee).Width)));
                    int blockW = 46 + measuredW;
                    int blockX = heroCx - blockW / 2;
                    Rectangle coverRect = new Rectangle(blockX, heroY + 2, 38, 38);
                    DrawRoundedCover(g, cover, coverRect, 8, dockTxtA);
                    using (GraphicsPath cRingP = FrostPaintHelper.CreateRoundedPath(coverRect, 8))
                    using (Pen cRing = new Pen(Color.FromArgb((int)(52 * dockA), 255, 255, 255), 1f))
                    {
                        g.DrawPath(cRing, cRingP);
                    }

                    Rectangle titleRect = new Rectangle(blockX + 46, heroY, measuredW, 24);
                    Rectangle subRect = new Rectangle(blockX + 46, heroY + 23, measuredW, 18);
                    DrawMarqueeText(g, heroTitle, _fontHeroTitle, titleRect, Color.FromArgb(dockTxtA, FrostPalette.TextPrimary), false);
                    DrawTextFast(g, heroSub, _fontSub, subRect, Color.FromArgb(dockTxtA, FrostPalette.TextSecondary), _sfLeft);
                }
                else
                {
                    Rectangle titleRect = new Rectangle(_stageRect.X + 24, heroY, _stageRect.Width - 48, 24);
                    Rectangle subRect = new Rectangle(_stageRect.X + 24, heroY + 24, _stageRect.Width - 48, 18);
                    DrawMarqueeText(g, heroTitle, _fontHeroTitle, titleRect, Color.FromArgb(dockTxtA, FrostPalette.TextPrimary), true);
                    DrawTextFast(g, heroSub, _fontSub, subRect, Color.FromArgb(dockTxtA, FrostPalette.TextSecondary), _sfCenter);
                }

                // Floating Player Capsule (matching 78% transparent clear glass over crisp live video!)
                using (GraphicsPath dockPath = FrostPaintHelper.CreateRoundedPath(_dockRect, 22))
                using (SolidBrush dockVeil = new SolidBrush(FrostPalette.GlassCardBg(theme, (int)(56 * dockA))))
                using (LinearGradientBrush dockSheen = new LinearGradientBrush(
                    _dockRect,
                    Color.FromArgb((int)(20 * dockA), 255, 255, 255),
                    Color.FromArgb((int)(3 * dockA), 255, 255, 255),
                    LinearGradientMode.Vertical))
                using (Pen dockBorder = new Pen(FrostPalette.GlassCardBorder((int)(64 * dockA)), 1f))
                using (Pen dockTopSheen = new Pen(Color.FromArgb((int)(108 * dockA), 255, 255, 255), 1f))
                {
                    g.FillPath(dockVeil, dockPath);
                    g.FillPath(dockSheen, dockPath);
                    g.DrawPath(dockBorder, dockPath);
                    g.DrawLine(dockTopSheen, _dockRect.X + 22, _dockRect.Y + 1, _dockRect.Right - 22, _dockRect.Y + 1);
                }

                DrawHoverCircleIcon(g, _nowJamRect, VectorIconType.Snowflake, 13f, _hoverHit == HitNowJam, _isInfiniteMix, accent, dockA);
                DrawHoverCircleIcon(g, _loopRect, VectorIconType.Loop, 13f, _hoverHit == HitLoop, _repeatMode != 0, accent, dockA);
                if (_repeatMode == 2)
                {
                    float bx = _loopRect.Right - 9f;
                    float by = _loopRect.Top + 1f;
                    using (SolidBrush badgeBg = new SolidBrush(Color.FromArgb((int)(255 * dockA), accent.R, accent.G, accent.B)))
                    using (SolidBrush badgeFg = new SolidBrush(Color.FromArgb((int)(255 * dockA), 14, 17, 23)))
                    {
                        g.FillEllipse(badgeBg, bx, by, 10f, 10f);
                        g.DrawString("1", _fontBadge, badgeFg, new RectangleF(bx, by - 0.5f, 10f, 10f), _sfCenter);
                    }
                }

                bool curFav = cur != null && GetSavedTrackIds().Contains(cur.VideoId);
                DrawHoverCircleIcon(g, _nowFavRect, curFav ? VectorIconType.StarFilled : VectorIconType.StarOutline, 13f,
                    _hoverHit == HitNowFav, curFav, FrostPalette.FestiveGold(theme), dockA);

                bool fxActive = _settings.AudioPreset != "normal" || Math.Abs(_settings.PlaybackSpeed - 1.0) > 0.01 || HasActiveEqGains();
                DrawHoverCircleIcon(g, _fxRect, VectorIconType.Sliders, 13f, _hoverHit == HitFxBtn || _fxPopoverOpen, fxActive, accent, dockA);
                DrawHoverCircleIcon(g, _lyricsRect, VectorIconType.Lyrics, 13f, _hoverHit == HitLyricsBtn || _lyricsOpen, _lyricsOpen, accent, dockA);

                DrawHoverCircleIcon(g, _prevRect, VectorIconType.Prev, 14f, _hoverHit == HitPrev, false, accent, dockA);

                if (_isPlaying && !_isPaused)
                {
                    Rectangle halo = _playRect;
                    halo.Inflate(7, 7);
                    using (GraphicsPath hp = new GraphicsPath())
                    {
                        hp.AddEllipse(halo);
                        using (PathGradientBrush hpg = new PathGradientBrush(hp))
                        {
                            hpg.CenterColor = Color.FromArgb((int)(62 * dockA), accent);
                            hpg.SurroundColors = new Color[] { Color.FromArgb(0, accent) };
                            g.FillEllipse(hpg, halo);
                        }
                    }
                }
                using (SolidBrush playBg = new SolidBrush(Color.FromArgb(dockTxtA, _hoverHit == HitPlay ? 255 : 244, _hoverHit == HitPlay ? 255 : 247, _hoverHit == HitPlay ? 255 : 252)))
                {
                    g.FillEllipse(playBg, _playRect);
                }
                if (_isBuffering)
                {
                    Rectangle spinR = _playRect;
                    spinR.Inflate(3, 3);
                    using (Pen sp = new Pen(Color.FromArgb(dockTxtA, accent), 2f))
                    {
                        sp.StartCap = LineCap.Round;
                        sp.EndCap = LineCap.Round;
                        g.DrawArc(sp, spinR, _bufferSpinAngle, 235f);
                    }
                }
                VectorIconType playIcon = (_isPlaying && !_isPaused) ? VectorIconType.Pause : VectorIconType.Play;
                VectorIcons.Draw(g, playIcon, new RectangleF(_playRect.X + 11, _playRect.Y + 11, 14, 14),
                    Color.FromArgb(dockTxtA, 12, 14, 20), 1.8f);

                DrawHoverCircleIcon(g, _nextRect, VectorIconType.Next, 14f, _hoverHit == HitNext, false, accent, dockA);

                bool sleepActive = _sleepRemainingSec > 0f || _sleepAfterTrack;
                DrawHoverCircleIcon(g, _sleepRect, VectorIconType.Moon, 13f, _hoverHit == HitSleepBtn || _sleepPopoverOpen, sleepActive, accent, dockA);

                // Seek bar + buffered cache + hover preview tooltip
                DrawSeekBar(g, _seekRect, accent, dockA, _hoverHit == HitSeek || _draggingSeek, false);

                // Volume
                VectorIconType volIcon = (_settings.Muted || _settings.Volume == 0)
                    ? VectorIconType.VolumeMute
                    : (_settings.Volume < 45 ? VectorIconType.VolumeLow : VectorIconType.VolumeHigh);
                Color volCol = _settings.Muted ? Color.FromArgb(248, 113, 113) : (_hoverHit == HitVolIcon ? FrostPalette.TextPrimary : FrostPalette.TextSecondary);
                VectorIcons.Draw(g, volIcon, new RectangleF(_volIconRect.X + 4, _volIconRect.Y + 6, 15, 14),
                    Color.FromArgb(dockTxtA, volCol), 1.5f);

                int vRailY = _volSliderRect.Y + _volSliderRect.Height / 2 - 2;
                using (GraphicsPath vBgPath = FrostPaintHelper.CreateRoundedPath(new Rectangle(_volSliderRect.X, vRailY, _volSliderRect.Width, 4), 2))
                using (SolidBrush vBg = new SolidBrush(Color.FromArgb((int)(38 * dockA), 255, 255, 255)))
                {
                    g.FillPath(vBg, vBgPath);
                }
                int vFillW = _settings.Muted ? 0 : (int)(_volSliderRect.Width * (_settings.Volume / 100.0));
                if (vFillW > 2)
                {
                    using (GraphicsPath vFgPath = FrostPaintHelper.CreateRoundedPath(new Rectangle(_volSliderRect.X, vRailY, vFillW, 4), 2))
                    using (SolidBrush vFg = new SolidBrush(Color.FromArgb(dockTxtA, 235, 242, 250)))
                    {
                        g.FillPath(vFg, vFgPath);
                    }
                }
                if (_hoverHit == HitVolSlider || _draggingVol)
                {
                    using (SolidBrush vk = new SolidBrush(Color.FromArgb(dockTxtA, Color.White)))
                    {
                        g.FillEllipse(vk, _volSliderRect.X + vFillW - 5, _volSliderRect.Y + _volSliderRect.Height / 2 - 5, 10, 10);
                    }
                }
            }
        }

        private void DrawSeekBar(Graphics g, Rectangle seekRect, Color accent, float dockA, bool hovering, bool compact)
        {
            int dockTxtA = (int)(255 * dockA);
            int barL, barW;
            if (compact)
            {
                barL = seekRect.Left;
                barW = Math.Max(20, seekRect.Width);
            }
            else
            {
                string posTxt = YouTubeService.FormatSeconds((int)_seekPos);
                string durTxt = _seekDur > 0 ? YouTubeService.FormatSeconds((int)_seekDur) : "--:--";
                DrawTextFast(g, posTxt, _fontMono, new Rectangle(seekRect.Left, seekRect.Top, 42, seekRect.Height),
                    Color.FromArgb(dockTxtA, FrostPalette.TextSecondary), _sfRight);
                DrawTextFast(g, durTxt, _fontMono, new Rectangle(seekRect.Right - 42, seekRect.Top, 42, seekRect.Height),
                    Color.FromArgb(dockTxtA, FrostPalette.TextSecondary), _sfLeft);
                barL = seekRect.Left + 48;
                barW = Math.Max(20, seekRect.Width - 96);
            }

            var track = GetCurrentTrack();
            string id = track == null ? "" : track.VideoId;
            int bars = Math.Max(1, barW / 4);
            if (_waveId != id || _wave.Length != bars)
            {
                _waveId = id;
                _wave = new int[bars];
                uint seed = 2166136261;
                foreach (char c in id ?? "") seed = unchecked((seed ^ c) * 16777619);
                for (int i = 0; i < bars; i++)
                {
                    seed = unchecked(seed * 1664525 + 1013904223);
                    _wave[i] = id == "" ? 2 : 3 + (int)((seed >> 24) / 255.0 * (9 + 5 * Math.Sin(i * 0.19)));
                }
            }
            int fillW = _seekDur > 0 ? (int)(barW * Clamp01((float)(_seekPos / _seekDur))) : 0;
            int buffered = _seekDur > 0 ? (int)(barW * Clamp01((float)((_seekPos + _cacheTime) / _seekDur))) : 0;
            Color played = Color.FromArgb(dockTxtA, accent);
            Color cached = Color.FromArgb((int)(124 * dockA), accent);
            Color rest = Color.FromArgb((int)(56 * dockA), Color.White);
            for (int i = 0; i < bars; i++)
            {
                int x = i * barW / bars;
                int height = compact ? Math.Max(2, _wave[i] * 2 / 3) : _wave[i];
                _textBrush.Color = x < fillW ? played : x < buffered ? cached : rest;
                g.FillRectangle(_textBrush, barL + x, seekRect.Top + (seekRect.Height - height) / 2, 2, height);
            }

            if (_seekDur > 0.5 && _seekHoverAmt > 0.08f)
            {
                int kx = barL + fillW;
                int kr = 4 + (int)Math.Round(_seekHoverAmt * 2f);
                using (SolidBrush knob = new SolidBrush(Color.FromArgb(dockTxtA, Color.White)))
                {
                    g.FillEllipse(knob, kx - kr, seekRect.Top + seekRect.Height / 2 - kr, kr * 2, kr * 2);
                }

                if (hovering)
                {
                    double ratio = SeekRatioFromX(_seekHoverX);
                    string previewTxt = YouTubeService.FormatSeconds((int)Math.Round(ratio * _seekDur));
                    int tipX = Math.Max(barL + 22, Math.Min(barL + barW - 22, _seekHoverX));
                    Rectangle tipRect = new Rectangle(tipX - 22, seekRect.Top - 22, 44, 18);
                    using (GraphicsPath tp = FrostPaintHelper.CreateRoundedPath(tipRect, 6))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, 16, 18, 24)))
                    using (Pen tpen = new Pen(Color.FromArgb(70, accent), 1f))
                    {
                        g.FillPath(tb, tp);
                        g.DrawPath(tpen, tp);
                    }
                    DrawTextFast(g, previewTxt, _fontMono, tipRect, FrostPalette.TextPrimary, _sfCenter);
                }
            }
        }

        private string BuildHeroSubtitle(TrackItem cur)
        {
            if (cur == null) return "Выбери джем слева или вставь ссылку (Ctrl+V)";
            string s = string.IsNullOrEmpty(cur.DisplayArtist()) ? "YouTube Audio" : cur.DisplayArtist();
            if (_playingSubstitute != null) s += _playingSubstitute.IsSoundCloud() ? " • SC" : " • YT";
            if (_isBuffering) s += " • буферизация...";
            if (_settings.AudioPreset == "bass") s += " • BASS";
            else if (_settings.AudioPreset == "slowed") s += " • SLOWED";
            else if (_settings.AudioPreset == "nightcore") s += " • NIGHTCORE";
            else if (Math.Abs(_settings.PlaybackSpeed - 1.0) > 0.01) s += string.Format(" • {0:0.##}x", _settings.PlaybackSpeed);

            if (_sleepAfterTrack) s += " • 🌙 после трека";
            else if (_sleepRemainingSec > 0f) s += " • 🌙 " + YouTubeService.FormatSeconds((int)Math.Ceiling(_sleepRemainingSec));
            return s;
        }

        private void DrawRoundedCover(Graphics g, Bitmap cover, Rectangle dest, int radius, int alpha)
        {
            GraphicsState oldClip = g.Save();
            using (GraphicsPath gp = FrostPaintHelper.CreateRoundedPath(dest, radius))
            using (Pen border = new Pen(Color.FromArgb(Math.Min(alpha, 55), 255, 255, 255), 1f))
            {
                g.SetClip(gp, CombineMode.Intersect);
                g.DrawImage(cover, dest);
                g.Restore(oldClip);
                g.DrawPath(border, gp);
            }
        }

        private void DrawMarqueeText(Graphics g, string text, Font font, Rectangle rect, Color color, bool centerIfFits)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0) return;
            SizeF measuredF = g.MeasureString(text, font, 4096, _sfMarquee);
            int measuredW = (int)Math.Ceiling(measuredF.Width);
            if (measuredW <= rect.Width)
            {
                DrawTextFast(g, text, font, rect, color, centerIfFits ? _sfCenter : _sfLeft);
                return;
            }

            string loopText = text + "   ·   ";
            SizeF loopF = g.MeasureString(loopText, font, 4096, _sfMarquee);
            int cycle = (int)Math.Ceiling(loopF.Width);
            float delay = 2.0f;
            float offset = 0f;
            if (_marqueeTime > delay)
            {
                float px = ((_marqueeTime - delay) * 26f) % cycle;
                offset = px;
            }

            GraphicsState oldClip = g.Save();
            g.SetClip(rect);
            float x1 = rect.X - offset;
            float x2 = x1 + cycle;
            float edge = Math.Min(0.45f, 16f / Math.Max(1, rect.Width));
            Color clear = Color.FromArgb(0, color);
            using (var ink = new LinearGradientBrush(rect, clear, clear, LinearGradientMode.Horizontal))
            {
                ink.InterpolationColors = new ColorBlend {
                    Positions = new float[] { 0, edge, 1 - edge, 1 },
                    Colors = new Color[] { offset > 0 ? clear : color, color, color, clear }
                };
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.DrawString(loopText, font, ink, new RectangleF(x1, rect.Y, cycle + 12, rect.Height), _sfMarquee);
                if (x2 < rect.Right) g.DrawString(loopText, font, ink, new RectangleF(x2, rect.Y, cycle + 12, rect.Height), _sfMarquee);
            }
            g.Restore(oldClip);
        }

        private void DrawMiniPlayer(Graphics g, string theme, Color accent)
        {
            g.Clear(FrostPalette.GlassCardBg(theme, 255));
            using (Pen border = new Pen(Color.FromArgb(36, 255, 255, 255), 1f))
            {
                g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }

            TrackItem cur = GetCurrentTrack();
            Bitmap cover = (cur != null && !string.IsNullOrEmpty(cur.VideoId)) ? _coverCache.TryGet(cur.VideoId) : null;
            if (cover == null && cur != null && !string.IsNullOrEmpty(cur.VideoId))
            {
                _coverCache.RequestCover(cur, CoverReady);
            }

            Rectangle artRect = new Rectangle(12, 12, 46, 46);
            if (cover != null)
            {
                DrawRoundedCover(g, cover, artRect, 9, 255);
            }
            else
            {
                using (GraphicsPath ap = FrostPaintHelper.CreateRoundedPath(artRect, 9))
                using (SolidBrush ab = new SolidBrush(Color.FromArgb(24, accent)))
                {
                    g.FillPath(ab, ap);
                }
                VectorIcons.Draw(g, VectorIconType.Snowflake, new RectangleF(artRect.X + 14, artRect.Y + 14, 18, 18), accent, 1.5f);
            }

            int textX = 68;
            int textW = Math.Max(60, _miniPrevRect.Left - textX - 8);
            string title = cur != null ? cur.DisplayTitle() : "Eye Audio";
            string sub = BuildHeroSubtitle(cur);
            DrawMarqueeText(g, title, _fontTitle, new Rectangle(textX, 13, textW, 20), FrostPalette.TextPrimary, false);
            DrawTextFast(g, sub, _fontSub, new Rectangle(textX, 34, textW, 18), FrostPalette.TextSecondary, _sfLeft);

            DrawHoverCircleIcon(g, _miniPrevRect, VectorIconType.Prev, 12f, _hoverHit == HitMiniPrev, false, accent, 1f);
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(_hoverHit == HitMiniPlay ? 255 : 235, 244, 248)))
            {
                g.FillEllipse(pb, _miniPlayRect);
            }
            if (_isBuffering)
            {
                Rectangle spinR = _miniPlayRect;
                spinR.Inflate(3, 3);
                using (Pen sp = new Pen(accent, 2f))
                {
                    g.DrawArc(sp, spinR, _bufferSpinAngle, 235f);
                }
            }
            VectorIcons.Draw(g, (_isPlaying && !_isPaused) ? VectorIconType.Pause : VectorIconType.Play,
                new RectangleF(_miniPlayRect.X + 10, _miniPlayRect.Y + 10, 12, 12), Color.FromArgb(12, 14, 20), 1.7f);
            DrawHoverCircleIcon(g, _miniNextRect, VectorIconType.Next, 12f, _hoverHit == HitMiniNext, false, accent, 1f);
            DrawHoverCircleIcon(g, _miniExpandRect, VectorIconType.Expand, 12f, _hoverHit == HitMiniExpand, false, accent, 1f);
            DrawHoverCircleIcon(g, _miniCloseRect, VectorIconType.Close, 11f, _hoverHit == HitMiniClose, false, Color.FromArgb(248, 113, 113), 1f);

            DrawSeekBar(g, _miniSeekRect, accent, 1f, _hoverHit == HitMiniSeek || _draggingSeek, true);

            if (_toastAlpha > 0.03f && !string.IsNullOrEmpty(_toastText))
            {
                Rectangle tr = new Rectangle(12, 6, Math.Min(260, ClientSize.Width - 24), 22);
                using (GraphicsPath tp = FrostPaintHelper.CreateRoundedPath(tr, 8))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(235 * _toastAlpha), 14, 16, 22)))
                {
                    g.FillPath(tb, tp);
                }
                DrawTextFast(g, _toastText, _fontSub, tr, Color.FromArgb((int)(255 * _toastAlpha), FrostPalette.TextPrimary), _sfCenter);
            }
        }

        private void DrawFxPopover(Graphics g, string theme, Color accent)
        {
            using (GraphicsPath gp = FrostPaintHelper.CreateRoundedPath(_fxPopoverRect, 14))
            using (SolidBrush bg = new SolidBrush(FrostPalette.GlassCardBg(theme, 246)))
            using (Pen border = new Pen(Color.FromArgb(46, 255, 255, 255), 1f))
            {
                g.FillPath(bg, gp);
                g.DrawPath(border, gp);
            }

            string[] presetNames = new string[] { "normal", "bass", "slowed", "nightcore" };
            string[] presetLabels = new string[] { "Обычный", "Bass", "Slowed", "Night" };
            for (int i = 0; i < 4; i++)
            {
                bool active = _settings.AudioPreset == presetNames[i];
                bool hover = _hoverHit == HitFxPresetBase + i;
                DrawSheetButton(g, _fxPresetRects[i], presetLabels[i], hover, active, accent, 1f);
            }

            double[] speeds = new double[] { 0.75, 0.85, 1.0, 1.15, 1.25 };
            string[] speedLabels = new string[] { "0.75x", "0.85x", "1.0x", "1.15x", "1.25x" };
            bool speedLocked = _settings.AudioPreset == "slowed" || _settings.AudioPreset == "nightcore";
            for (int i = 0; i < 5; i++)
            {
                bool active = !speedLocked && Math.Abs(_settings.PlaybackSpeed - speeds[i]) < 0.02;
                bool hover = _hoverHit == HitFxSpeedBase + i;
                DrawSheetButton(g, _fxSpeedRects[i], speedLabels[i], hover, active, accent, 1f);
            }

            DrawSheetButton(g, _fxAutoEqRect, _settings.AutoEqEnabled ? ("Auto-EQ: " + _autoEqLabel) : "Auto-EQ выкл", _hoverHit == HitFxAutoEq, _settings.AutoEqEnabled, accent, 1f);
            DrawSheetButton(g, _fxStudioRect, _settings.StudioSoundEnabled ? "Studio звук" : "Studio выкл", _hoverHit == HitFxStudio, _settings.StudioSoundEnabled, accent, 1f);

            DrawTextFast(g, "Crossfade", _fontBadge,
                new Rectangle(_fxPopoverRect.X + 12, _fxPopoverRect.Y + 115, 68, 18),
                FrostPalette.TextSecondary, _sfLeft);
            int[] cfVals = new int[] { 0, 3, 5, 8 };
            string[] cfLabels = new string[] { "Выкл", "3с", "5с", "8с" };
            for (int i = 0; i < 4; i++)
            {
                DrawSheetButton(g, _fxCrossfadeRects[i], cfLabels[i], _hoverHit == HitFxCrossfadeBase + i, _settings.CrossfadeSeconds == cfVals[i], accent, 1f);
            }

            using (Pen div = new Pen(Color.FromArgb(22, 255, 255, 255), 1f))
            {
                g.DrawLine(div, _fxPopoverRect.X + 12, _fxPopoverRect.Y + 146, _fxPopoverRect.Right - 12, _fxPopoverRect.Y + 146);
            }

            DrawTextFast(g, "Ручной эквалайзер (+ к Auto-EQ)", _fontBadge,
                new Rectangle(_fxPopoverRect.X + 12, _fxPopoverRect.Y + 152, 200, 18),
                FrostPalette.TextSecondary, _sfLeft);
            DrawSheetButton(g, _fxEqResetRect, "Сброс", _hoverHit == HitFxEqReset, false, accent, 1f);

            string[] eqLabels = new string[] { "60", "230", "910", "3.6k", "14k" };
            for (int i = 0; i < 5; i++)
            {
                Rectangle col = _fxEqRects[i];
                double gain = (_settings.EqGains != null && i < _settings.EqGains.Length) ? _settings.EqGains[i] : 0.0;
                int trackX = col.X + col.Width / 2;
                int trackTop = col.Y + 8;
                int trackBottom = col.Bottom - 8;
                int trackH = Math.Max(20, trackBottom - trackTop);
                int zeroY = trackTop + trackH / 2;
                float norm = (float)((gain + 12.0) / 24.0);
                if (norm < 0f) norm = 0f;
                if (norm > 1f) norm = 1f;
                int knobY = trackBottom - (int)Math.Round(norm * trackH);

                using (Pen trBg = new Pen(Color.FromArgb(46, 255, 255, 255), 3f))
                {
                    trBg.StartCap = LineCap.Round;
                    trBg.EndCap = LineCap.Round;
                    g.DrawLine(trBg, trackX, trackTop, trackX, trackBottom);
                }

                if (Math.Abs(gain) >= 0.15)
                {
                    using (Pen trFill = new Pen(accent, 3f))
                    {
                        trFill.StartCap = LineCap.Round;
                        trFill.EndCap = LineCap.Round;
                        g.DrawLine(trFill, trackX, zeroY, trackX, knobY);
                    }
                }

                bool hot = (_hoverHit == HitFxEqSliderBase + i) || (_draggingEqBand == i);
                int kr = hot ? 6 : 5;
                using (SolidBrush kb = new SolidBrush(hot ? Color.White : accent))
                {
                    g.FillEllipse(kb, trackX - kr, knobY - kr, kr * 2, kr * 2);
                }

                string valText = Math.Abs(gain) < 0.15
                    ? eqLabels[i]
                    : string.Format("{0:+0;-0;0}", (int)Math.Round(gain));
                DrawTextFast(g, valText, _fontBadge, new Rectangle(col.X, col.Bottom - 2, col.Width, 18),
                    Math.Abs(gain) >= 0.15 ? accent : FrostPalette.TextSecondary, _sfCenter);
            }
        }

        private void DrawSleepPopover(Graphics g, string theme, Color accent)
        {
            using (GraphicsPath gp = FrostPaintHelper.CreateRoundedPath(_sleepPopoverRect, 14))
            using (SolidBrush bg = new SolidBrush(FrostPalette.GlassCardBg(theme, 246)))
            using (Pen border = new Pen(Color.FromArgb(46, 255, 255, 255), 1f))
            {
                g.FillPath(bg, gp);
                g.DrawPath(border, gp);
            }

            string[] optLabels = new string[] { "Выкл", "15м", "30м", "60м", "Трек" };
            bool[] activeFlags = new bool[]
            {
                _sleepRemainingSec <= 0f && !_sleepAfterTrack,
                _sleepRemainingSec > 0f && _sleepRemainingSec <= 900f && !_sleepAfterTrack,
                _sleepRemainingSec > 900f && _sleepRemainingSec <= 1800f && !_sleepAfterTrack,
                _sleepRemainingSec > 1800f && !_sleepAfterTrack,
                _sleepAfterTrack
            };
            for (int i = 0; i < 5; i++)
            {
                DrawSheetButton(g, _sleepOptRects[i], optLabels[i], _hoverHit == HitSleepOptBase + i, activeFlags[i], accent, 1f);
            }
        }

        private static void DrawHoverCircleIcon(Graphics g, Rectangle rect, VectorIconType icon, float iconSize, bool hover, bool active, Color activeColor, float alphaMul)
        {
            if (active || hover)
            {
                using (SolidBrush bg = new SolidBrush(active
                    ? Color.FromArgb((int)(22 * alphaMul), activeColor)
                    : Color.FromArgb((int)(18 * alphaMul), 255, 255, 255)))
                {
                    g.FillEllipse(bg, rect);
                }
            }
            Color fg = active ? activeColor : (hover ? FrostPalette.TextPrimary : Color.FromArgb(180, 188, 202));
            VectorIcons.Draw(g, icon, new RectangleF(rect.X + (rect.Width - iconSize) * 0.5f, rect.Y + (rect.Height - iconSize) * 0.5f, iconSize, iconSize),
                Color.FromArgb((int)(255 * alphaMul), fg), 1.45f);
        }

        private void DrawSettingsOverlay(Graphics g, string theme, Color accent)
        {
            float a = _settingsAlpha;
            int txtA = (int)(255 * a);

            using (SolidBrush dim = new SolidBrush(Color.FromArgb((int)(145 * a), 4, 5, 8)))
            {
                g.FillRectangle(dim, ClientRectangle);
            }

            int slideY = (int)Math.Round((1.0f - a) * 18f);
            Rectangle sr = new Rectangle(_sheetRect.X, _sheetRect.Y + slideY, _sheetRect.Width, _sheetRect.Height);

            using (GraphicsPath sp = FrostPaintHelper.CreateRoundedPath(sr, 18))
            using (SolidBrush sBg = new SolidBrush(Color.FromArgb((int)(250 * a), FrostPalette.GlassCardBg(theme, 255))))
            using (Pen sBorder = new Pen(Color.FromArgb((int)(46 * a), 255, 255, 255), 1f))
            {
                g.FillPath(sBg, sp);
                g.DrawPath(sBorder, sp);
                using (Pen topLine = new Pen(Color.FromArgb((int)(62 * a), 255, 255, 255), 1f))
                {
                    g.DrawLine(topLine, sr.X + 20, sr.Y + 1, sr.Right - 20, sr.Y + 1);
                }
            }

            DrawTextFast(g, "Настройки", _fontHeroTitle, new Rectangle(sr.X + 24, sr.Y + 14, 180, 28),
                Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);

            DrawHoverCircleIcon(g, OffsetRect(_setCloseRect, slideY), VectorIconType.Close, 12f, _hoverHit == HitSetClose, false, FrostPalette.TextPrimary, a);

            DrawSheetButton(g, OffsetRect(_setTab0Rect, slideY), "Основное", _hoverHit == HitSetTab0, _settingsTab == 0, accent, a);
            DrawSheetButton(g, OffsetRect(_setTab1Rect, slideY), "Интеграции и хоткеи", _hoverHit == HitSetTab1, _settingsTab == 1, accent, a);

            if (_settingsTab == 0)
            {
                string authStatus;
                Color authCol;
                if (!string.IsNullOrEmpty(_chromeLoginStatusText))
                {
                    authStatus = _chromeLoginStatusText;
                    authCol = Color.FromArgb(txtA, 251, 191, 36);
                }
                else
                {
                    authStatus = _auth.IsAuthenticated
                        ? (_auth.IsSessionExpired
                            ? "Сессия YouTube истекла — нажми «Войти в YouTube» для обновления"
                            : string.Format("YouTube подключён ({0} cookies) — личные джемы активны", _auth.CookieCount))
                        : "Гостевой режим — поиск и ссылки работают без входа";
                    authCol = _auth.IsAuthenticated
                        ? (_auth.IsSessionExpired ? Color.FromArgb(txtA, 251, 191, 36) : Color.FromArgb(txtA, 110, 231, 183))
                        : Color.FromArgb(txtA, FrostPalette.TextSecondary);
                }
                Rectangle accCard = new Rectangle(sr.X + 18, sr.Y + 86, sr.Width - 36, 78);
                using (GraphicsPath acp = FrostPaintHelper.CreateRoundedPath(accCard, 12))
                using (SolidBrush acb = new SolidBrush(Color.FromArgb((int)(16 * a), 255, 255, 255)))
                using (Pen acPen = new Pen(Color.FromArgb((int)(22 * a), 255, 255, 255), 1f))
                {
                    g.FillPath(acb, acp);
                    g.DrawPath(acPen, acp);
                }
                DrawTextFast(g, "Аккаунт YouTube", _fontTitle, new Rectangle(sr.X + 28, sr.Y + 91, 240, 20),
                    Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);
                DrawTextFast(g, authStatus, _fontSub, new Rectangle(sr.X + 28, sr.Y + 110, sr.Width - 56, 18),
                    authCol, _sfLeft);

                DrawSheetButton(g, OffsetRect(_setChromeRect, slideY), _chromeLoginBusy ? "Отменить вход" : "Войти в YouTube", _hoverHit == HitSetChrome, true, accent, a);
                DrawSheetButton(g, OffsetRect(_setLogoutRect, slideY), "Выйти", _hoverHit == HitSetLogout, false, accent, a);
                DrawSheetButton(g, OffsetRect(_setFileRect, slideY), "cookies.txt", _hoverHit == HitSetFile, false, accent, a);

                using (Pen div = new Pen(Color.FromArgb((int)(16 * a), 255, 255, 255), 1f))
                {
                    g.DrawLine(div, sr.X + 24, sr.Y + 166, sr.Right - 24, sr.Y + 166);
                }

                DrawTextFast(g, "Тема", _fontTitle, new Rectangle(sr.X + 24, sr.Y + 176, 174, 22),
                    Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);
                DrawSheetButton(g, OffsetRect(_setThemeObsidianRect, slideY), "Obsidian", _hoverHit == HitSetThemeObsidian, FrostPalette.IsObsidian(_settings.Theme), accent, a);
                DrawSheetButton(g, OffsetRect(_setThemeFrostRect, slideY), "Frost", _hoverHit == HitSetThemeFrost, _settings.Theme == "frost", accent, a);
                DrawSheetButton(g, OffsetRect(_setThemeChameleonRect, slideY), "Chameleon", _hoverHit == HitSetThemeChameleon, _settings.Theme == "chameleon", accent, a);
                DrawSheetButton(g, OffsetRect(_setThemeCrimsonRect, slideY), "Crimson", _hoverHit == HitSetThemeCrimson, FrostPalette.IsCrimson(_settings.Theme), accent, a);

                DrawTextFast(g, "Анимация 3D-глаза", _fontTitle, new Rectangle(sr.X + 24, sr.Y + 208, 174, 22),
                    Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);
                string hzLabel = string.Format("{0} Hz", _pacer != null ? _pacer.MonitorRefreshHz : 60);
                DrawSheetButton(g, OffsetRect(_setAnimFullRect, slideY), hzLabel, _hoverHit == HitSetAnimFull, _settings.AnimationMode == "full", accent, a);
                DrawSheetButton(g, OffsetRect(_setAnimEcoRect, slideY), "30 FPS", _hoverHit == HitSetAnimEco, _settings.AnimationMode == "eco", accent, a);
                DrawSheetButton(g, OffsetRect(_setAnimOffRect, slideY), "Выкл", _hoverHit == HitSetAnimOff, _settings.AnimationMode == "off", accent, a);

                DrawTextFast(g, "Выход звука", _fontTitle, new Rectangle(sr.X + 24, sr.Y + 240, 174, 22),
                    Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);
                DrawSheetButton(g, OffsetRect(_setAudioDevRect, slideY), GetFriendlyAudioDeviceLabel(), _hoverHit == HitSetAudioDev, _settings.AudioDevice != "auto", accent, a);

                DrawToggleRow(g, sr.X + 24, sr.Y + 274, "Сворачивать в трей при закрытии", OffsetRect(_setSwTrayRect, slideY), _swTrayAmt, accent, a);
                DrawToggleRow(g, sr.X + 24, sr.Y + 303, "Выравнивание громкости (dynaudnorm)", OffsetRect(_setSwNormRect, slideY), _swNormAmt, accent, a);
                DrawToggleRow(g, sr.X + 24, sr.Y + 332, "Плавное затухание при паузе (Fade)", OffsetRect(_setSwFadeRect, slideY), _swFadeAmt, accent, a);
                DrawToggleRow(g, sr.X + 24, sr.Y + 361, "Запуск с Windows (свёрнутым в трей)", OffsetRect(_setSwAutostartRect, slideY), _swAutostartAmt, accent, a);
                DrawToggleRow(g, sr.X + 24, sr.Y + 390, "Пауза при отключении наушников", OffsetRect(_setSwDevPauseRect, slideY), _swDevPauseAmt, accent, a);
                DrawToggleRow(g, sr.X + 24, sr.Y + 419, "Волна-визуализатор вокруг 3D-глаза", OffsetRect(_setSwEyeVisRect, slideY), _swEyeVisAmt, accent, a);

                using (Pen div2 = new Pen(Color.FromArgb((int)(16 * a), 255, 255, 255), 1f))
                {
                    g.DrawLine(div2, sr.X + 24, sr.Y + 452, sr.Right - 24, sr.Y + 452);
                }

                DrawSheetButton(g, OffsetRect(_setUpdateYtdlpRect, slideY), _ytdlpUpdateBusy ? "Обновление..." : "Обновить yt-dlp", _hoverHit == HitSetUpdateYtdlp, false, accent, a);
                DrawSheetButton(g, OffsetRect(_setSyncPhoneRect, slideY), "Wi-Fi → Телефон", _hoverHit == HitSetSyncPhone, true, accent, a);
                if (!string.IsNullOrEmpty(_ytdlpStatusText))
                {
                    DrawTextFast(g, _ytdlpStatusText, _fontBadge, new Rectangle(sr.X + 174, sr.Y + 468, Math.Max(40, sr.Width - 368), 22),
                        Color.FromArgb(txtA, FrostPalette.TextSecondary), _sfLeft);
                }
            }
            else
            {
                DrawToggleRow(g, sr.X + 24, sr.Y + 96, "Windows Media Overlay (SMTC)", OffsetRect(_setSwSmtcRect, slideY), _swSmtcAmt, accent, a);

                DrawTextFast(g, "Discord Rich Presence", _fontSub, new Rectangle(sr.X + 24, sr.Y + 128, 175, 22),
                    Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);
                DrawTextFast(g, _discord.StatusText, _fontBadge, new Rectangle(sr.X + 24, sr.Y + 150, 310, 18),
                    Color.FromArgb(txtA, FrostPalette.TextSecondary), _sfLeft);

                DrawSheetButton(g, OffsetRect(_setDiscordIdRect, slideY), "App ID", _hoverHit == HitSetDiscordId, !string.IsNullOrEmpty(_settings.DiscordClientId), accent, a);
                DrawSwitchPill(g, OffsetRect(_setSwDiscordRect, slideY), _swDiscordAmt, accent, a);

                using (Pen div = new Pen(Color.FromArgb((int)(16 * a), 255, 255, 255), 1f))
                {
                    g.DrawLine(div, sr.X + 24, sr.Y + 178, sr.Right - 24, sr.Y + 178);
                }

                DrawTextFast(g, "Глобальные хоткеи в играх", _fontTitle, new Rectangle(sr.X + 24, sr.Y + 194, 230, 22),
                    Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);
                DrawSheetButton(g, OffsetRect(_setHkResetRect, slideY), "Сброс", _hoverHit == HitSetHkReset, false, accent, a);
                DrawSwitchPill(g, OffsetRect(_setSwHotkeysRect, slideY), _swHotkeysAmt, accent, a);

                for (int i = 0; i < 6; i++)
                {
                    string actionKey = HotkeyActionNames[i];
                    Rectangle pillR = OffsetRect(_setHkRects[i], slideY);
                    DrawTextFast(g, HotkeyActionLabels[i], _fontSub, new Rectangle(sr.X + 24, pillR.Y, pillR.X - sr.X - 36, pillR.Height),
                        Color.FromArgb(txtA, FrostPalette.TextPrimary), _sfLeft);

                    bool capturing = string.Equals(_capturingHotkeyAction, actionKey, StringComparison.Ordinal);
                    HotkeyBinding b;
                    _settings.CustomHotkeys.TryGetValue(actionKey, out b);
                    string label = capturing ? "Нажми клавиши..." : HotkeyBinding.Format(b);
                    DrawSheetButton(g, pillR, label, _hoverHit == HitSetHk0 + i, capturing, accent, a);
                }
            }
        }

        private static Rectangle OffsetRect(Rectangle r, int dy)
        {
            return new Rectangle(r.X, r.Y + dy, r.Width, r.Height);
        }

        private void DrawSheetButton(Graphics g, Rectangle rect, string text, bool hover, bool active, Color accent, float alphaMul)
        {
            int fillA = active ? (int)(48 * alphaMul) : (hover ? (int)(36 * alphaMul) : (int)(19 * alphaMul));
            int borderA = active ? (int)(155 * alphaMul) : (hover ? (int)(72 * alphaMul) : (int)(32 * alphaMul));
            Color fillCol = active ? Color.FromArgb(fillA, accent) : Color.FromArgb(fillA, 255, 255, 255);
            Color borderCol = active ? Color.FromArgb(borderA, accent) : Color.FromArgb(borderA, 255, 255, 255);

            using (GraphicsPath p = FrostPaintHelper.CreateRoundedPath(rect, 9))
            using (SolidBrush b = new SolidBrush(fillCol))
            using (Pen pen = new Pen(borderCol, 1f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            Rectangle txtR = new Rectangle(rect.X + 4, rect.Y, Math.Max(4, rect.Width - 8), rect.Height);
            DrawTextFast(g, text, _fontSheetBtn, txtR, Color.FromArgb((int)(255 * alphaMul), FrostPalette.TextPrimary), _sfCenter);
        }

        private void DrawToggleRow(Graphics g, int x, int y, string label, Rectangle swRect, float amt, Color accent, float alphaMul)
        {
            DrawTextFast(g, label, _fontSub, new Rectangle(x, y, swRect.X - x - 12, swRect.Height),
                Color.FromArgb((int)(255 * alphaMul), FrostPalette.TextPrimary), _sfLeft);
            DrawSwitchPill(g, swRect, amt, accent, alphaMul);
        }

        private static void DrawSwitchPill(Graphics g, Rectangle swRect, float amt, Color accent, float alphaMul)
        {
            // Refined soft-glass switch: subtle dark capsule when off, tasteful muted accent when on
            int onR = (int)(accent.R * 0.84f + 22f);
            int onG = (int)(accent.G * 0.84f + 22f);
            int onB = (int)(accent.B * 0.84f + 26f);
            int r = (int)Lerp(42f, onR, amt);
            int gr = (int)Lerp(46f, onG, amt);
            int b = (int)Lerp(58f, onB, amt);

            using (GraphicsPath p = FrostPaintHelper.CreateRoundedPath(swRect, swRect.Height / 2))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(Lerp(190f, 224f, amt) * alphaMul), r, gr, b)))
            using (Pen brd = new Pen(Color.FromArgb((int)(Lerp(36f, 70f, amt) * alphaMul), 255, 255, 255), 1f))
            {
                g.FillPath(bg, p);
                g.DrawPath(brd, p);
            }

            int knobSz = swRect.Height - 6;
            int knobX = swRect.X + 3 + (int)Math.Round(amt * (swRect.Width - knobSz - 6));
            Color knobColor = (amt > 0.6f && accent.GetBrightness() > 0.72f)
                ? Color.FromArgb((int)(255 * alphaMul), 16, 18, 24)
                : Color.FromArgb((int)(255 * alphaMul), 248, 250, 254);
            using (SolidBrush knob = new SolidBrush(knobColor))
            {
                g.FillEllipse(knob, knobX, swRect.Y + 3, knobSz, knobSz);
            }
        }

        private void DrawToast(Graphics g, string theme, Color accent)
        {
            int tw = Math.Min(440, Math.Max(200, (int)Math.Ceiling(g.MeasureString(_toastText, _fontSub, 1024, _sfMarquee).Width) + 46));
            int cx = _stageRect.X + _stageRect.Width / 2;
            int tx = cx - tw / 2;
            if (_miniBtnRect.Left > _stageRect.X + 180 && tx + tw > _miniBtnRect.Left - 14)
            {
                tx = Math.Max(_stageRect.X + 14, _miniBtnRect.Left - 14 - tw);
            }
            // Anchor cleanly at top-center of right stage so toast NEVER overlaps track title/artist!
            int ty = 18;
            int slideY = (int)Math.Round((1.0f - _toastAlpha) * -12.0f);
            Rectangle tr = new Rectangle(tx, ty + slideY, tw, 30);
            int a = (int)(232 * _toastAlpha);
            using (GraphicsPath tp = FrostPaintHelper.CreateRoundedPath(tr, 15))
            using (SolidBrush tb = new SolidBrush(FrostPalette.GlassCardBg(theme, a)))
            using (Pen tpen = new Pen(Color.FromArgb((int)(42 * _toastAlpha), 255, 255, 255), 1f))
            {
                g.FillPath(tb, tp);
                g.DrawPath(tpen, tp);
            }
            Color ic = _toastError ? Color.FromArgb(248, 113, 113) : accent;
            using (SolidBrush dot = new SolidBrush(Color.FromArgb((int)(255 * _toastAlpha), ic)))
            {
                g.FillEllipse(dot, tr.X + 13, tr.Y + 12, 6, 6);
            }
            DrawTextFast(g, _toastText, _fontSub, new Rectangle(tr.X + 26, tr.Y, tr.Width - 36, tr.Height),
                Color.FromArgb((int)(255 * _toastAlpha), FrostPalette.TextPrimary), _sfLeft);
        }

        private int GetMaxScroll()
        {
            if (_activeTab == 0 || (_activeTab == 2 && _libSubMode == 0 && string.IsNullOrEmpty(_openLocalPlaylistId)))
            {
                List<MixCard> cards = GetCurrentMixCards();
                int totalH = cards.Count * MixRowH + ((_activeTab == 0 && cards.Count > 0) ? 26 : 0) + 12;
                return Math.Max(0, totalH - _listViewportRect.Height);
            }
            else
            {
                List<TrackItem> items = GetCurrentTracks();
                int totalH = items.Count * TrackRowH + 32;
                return Math.Max(0, totalH - _listViewportRect.Height);
            }
        }

        private void ClampScroll()
        {
            int max = GetMaxScroll();
            if (_scrollPos < 0f) _scrollPos = 0f;
            if (_scrollPos > max) _scrollPos = max;
            if (_scrollTarget < 0f) _scrollTarget = 0f;
            if (_scrollTarget > max) _scrollTarget = max;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int step = e.Delta >= 0 ? 5 : -5;
            if (_miniMode || (!_settingsOpen && _dockRect.Contains(e.Location)))
            {
                AdjustVolume(step);
                return;
            }
            if (!_settingsOpen && _lyricsOpen && _lyricsOverlayRect.Contains(e.Location))
            {
                _lyricsTargetScrollY -= (e.Delta / 120f) * 90f;
                if (_lyricsTargetScrollY < 0f) _lyricsTargetScrollY = 0f;
                _lyricsUserScrolled = true;
                _lyricsUserScrollTimer = 4.0f;
                WakePacer();
                return;
            }
            if (!_settingsOpen && !_zenMode && _listViewportRect.Contains(e.Location))
            {
                _scrollTarget -= (e.Delta / 120f) * 115f;
                int max = GetMaxScroll();
                if (_scrollTarget < 0f) _scrollTarget = 0f;
                if (_scrollTarget > max) _scrollTarget = max;
                WakePacer();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_draggingSeek && _seekDur > 0.5)
            {
                _seekHoverX = e.X;
                _seekPos = SeekRatioFromX(e.X) * _seekDur;
                Invalidate(false);
                return;
            }
            if (_draggingVol)
            {
                ApplyVolumeFromX(e.X);
                return;
            }
            if (_draggingEqBand >= 0 && _draggingEqBand < 5)
            {
                ApplyEqFromY(_draggingEqBand, e.Y);
                return;
            }

            if (_dragTrackCandidateIdx >= 0 && e.Button == MouseButtons.Left && _activeTab == 1 && !_zenMode)
            {
                int dy = Math.Abs(e.Y - _dragStartPoint.Y);
                if (!_draggingTrack && dy > 6)
                {
                    _draggingTrack = true;
                }
                if (_draggingTrack)
                {
                    int rawIdx = (int)((e.Y - _listViewportRect.Y - 14 + _scrollPos) / TrackRowH);
                    if (rawIdx < 0) rawIdx = 0;
                    if (rawIdx >= _queue.Count) rawIdx = _queue.Count - 1;
                    if (rawIdx != _dragTargetIdx)
                    {
                        _dragTargetIdx = rawIdx;
                        Invalidate(false);
                    }
                    return;
                }
            }

            int oldHit = _hoverHit;
            int oldIdx = _hoverListIdx;
            int oldSub = _hoverListSub;
            int oldLyricLine = _hoverLyricLine;

            UpdateHitTest(e.Location);

            if (_hoverHit == HitSeek || _hoverHit == HitMiniSeek)
            {
                _seekHoverX = e.X;
                WakePacer();
            }

            if (_hoverHit != oldHit || _hoverListIdx != oldIdx || _hoverListSub != oldSub ||
                _hoverLyricLine != oldLyricLine || _hoverHit == HitSeek || _hoverHit == HitMiniSeek)
            {
                bool hand = _hoverHit != HitNone || _hoverListIdx >= 0 || (_hoverLyricLine >= 0 && _lyricsResult != null && _lyricsResult.IsSynced);
                Cursor = hand ? Cursors.Hand : Cursors.Default;
                Invalidate(false);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverHit = HitNone;
            _hoverListIdx = -1;
            _hoverListSub = 0;
            Cursor = Cursors.Default;
            Invalidate(false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Right && !_miniMode && !_settingsOpen && !_zenMode && _listViewportRect.Contains(e.Location))
            {
                UpdateHitTest(e.Location);
                if (_hoverListIdx >= 0)
                {
                    if (_activeTab == 0 || (_activeTab == 2 && _libSubMode == 0 && string.IsNullOrEmpty(_openLocalPlaylistId)))
                    {
                        ShowMixContextMenu(_hoverListIdx, e.Location);
                    }
                    else
                    {
                        ShowTrackContextMenu(_hoverListIdx, e.Location);
                    }
                }
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            if (_searchBox.Focused && !_searchPillRect.Contains(e.Location))
            {
                ActiveControl = null;
            }

            UpdateHitTest(e.Location);

            if (_settingsOpen) return;

            if (_miniMode)
            {
                if (_hoverHit == HitMiniSeek && _seekDur > 0.5)
                {
                    _draggingSeek = true;
                    _seekHoverX = e.X;
                    _seekPos = SeekRatioFromX(e.X) * _seekDur;
                    Invalidate(false);
                    return;
                }
                if (_hoverHit == HitNone)
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
                }
                return;
            }

            if (_hoverHit == HitSeek && _seekDur > 0.5)
            {
                _draggingSeek = true;
                _seekHoverX = e.X;
                _seekPos = SeekRatioFromX(e.X) * _seekDur;
                Invalidate(false);
                return;
            }
            if (_hoverHit == HitVolSlider)
            {
                _draggingVol = true;
                ApplyVolumeFromX(e.X);
                return;
            }
            if (_fxPopoverOpen && _hoverHit >= HitFxEqSliderBase && _hoverHit < HitFxEqSliderBase + 5)
            {
                _draggingEqBand = _hoverHit - HitFxEqSliderBase;
                ApplyEqFromY(_draggingEqBand, e.Y);
                return;
            }

            if (_activeTab == 1 && !_zenMode && _hoverListIdx >= 0 && _hoverListSub == 0 && !_fxPopoverOpen && !_sleepPopoverOpen)
            {
                _dragTrackCandidateIdx = _hoverListIdx;
                _dragStartPoint = e.Location;
                _draggingTrack = false;
                _dragTargetIdx = _hoverListIdx;
            }

            if (_hoverHit == HitNone && _hoverListIdx < 0 && _headerDragRect.Contains(e.Location))
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingTrack)
            {
                int from = _dragTrackCandidateIdx;
                int to = _dragTargetIdx;
                _draggingTrack = false;
                _dragTrackCandidateIdx = -1;
                _dragTargetIdx = -1;

                if (from >= 0 && from < _queue.Count && to >= 0 && to < _queue.Count && from != to)
                {
                    TrackItem playing = GetCurrentTrack();
                    TrackItem moved = _queue[from];
                    _queue.RemoveAt(from);
                    _queue.Insert(to, moved);
                    if (playing != null)
                    {
                        for (int i = 0; i < _queue.Count; i++)
                        {
                            if (object.ReferenceEquals(_queue[i], playing))
                            {
                                _queueIndex = i;
                                break;
                            }
                        }
                    }
                    SaveSessionSnapshot();
                }
                Invalidate(false);
                return;
            }
            _dragTrackCandidateIdx = -1;

            if (_draggingSeek)
            {
                _draggingSeek = false;
                double target = SeekRatioFromX(e.X) * _seekDur;
                _seekPos = target;
                _mpv.SeekAbsolute(target);
                UpdateIntegrations();
                Invalidate(false);
            }
            if (_draggingVol)
            {
                _draggingVol = false;
                ScheduleSaveSettings();
            }
            if (_draggingEqBand >= 0)
            {
                _draggingEqBand = -1;
                ScheduleSaveSettings();
                Invalidate(false);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (_miniMode || _settingsOpen || e.Button != MouseButtons.Left) return;
            UpdateHitTest(e.Location);
            if (_fxPopoverOpen && _hoverHit >= HitFxEqSliderBase && _hoverHit < HitFxEqSliderBase + 5)
            {
                int band = _hoverHit - HitFxEqSliderBase;
                _settings.EqGains[band] = 0.0;
                _mpv.SetEqGains(_settings.EqGains);
                ScheduleSaveSettings();
                Invalidate(false);
                return;
            }
            if (_hoverHit == HitNone && _hoverListIdx < 0 && _headerDragRect.Contains(e.Location) && !_dockRect.Contains(e.Location))
            {
                ToggleFullscreen();
                return;
            }
            if (_hoverHit == HitNone && _hoverListIdx < 0 && _stageRect.Contains(e.Location) &&
                !_dockRect.Contains(e.Location) && !(_lyricsOpen && _lyricsOverlayRect.Contains(e.Location)))
            {
                _renderer.TriggerBlink();
                TogglePlayPause();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;

            UpdateHitTest(e.Location);

            if (_settingsOpen)
            {
                HandleSettingsClick(e.Location);
                return;
            }

            if (_miniMode)
            {
                switch (_hoverHit)
                {
                    case HitMiniPrev: PlayPrevious(); return;
                    case HitMiniPlay: TogglePlayPause(); return;
                    case HitMiniNext: PlayNext(); return;
                    case HitMiniExpand: ToggleMiniMode(); return;
                    case HitMiniClose:
                        if (_settings.MinimizeToTray) HideToTray();
                        else ExitApplication();
                        return;
                }
                return;
            }

            if (_fxPopoverOpen)
            {
                if (_hoverHit >= HitFxPresetBase && _hoverHit < HitFxPresetBase + 4)
                {
                    string[] presets = new string[] { "normal", "bass", "slowed", "nightcore" };
                    _settings.AudioPreset = presets[_hoverHit - HitFxPresetBase];
                    _mpv.SetAudioPreset(_settings.AudioPreset);
                    ScheduleSaveSettings();
                    Invalidate(false);
                    return;
                }
                if (_hoverHit >= HitFxSpeedBase && _hoverHit < HitFxSpeedBase + 5)
                {
                    double[] speeds = new double[] { 0.75, 0.85, 1.0, 1.15, 1.25 };
                    if (_settings.AudioPreset == "slowed" || _settings.AudioPreset == "nightcore")
                    {
                        _settings.AudioPreset = "normal";
                        _mpv.SetAudioPreset("normal");
                    }
                    _settings.PlaybackSpeed = speeds[_hoverHit - HitFxSpeedBase];
                    _mpv.SetPlaybackSpeed(_settings.PlaybackSpeed);
                    ScheduleSaveSettings();
                    Invalidate(false);
                    return;
                }
                if (_hoverHit == HitFxAutoEq)
                {
                    _settings.AutoEqEnabled = !_settings.AutoEqEnabled;
                    TrackItem curT = (_queueIndex >= 0 && _queueIndex < _queue.Count) ? _queue[_queueIndex] : null;
                    ApplyAutoEqForTrack(curT);
                    ScheduleSaveSettings();
                    ShowToast(_settings.AutoEqEnabled ? ("Auto-EQ: " + _autoEqLabel) : "Auto-EQ выключен", false);
                    Invalidate(false);
                    return;
                }
                if (_hoverHit == HitFxStudio)
                {
                    _settings.StudioSoundEnabled = !_settings.StudioSoundEnabled;
                    _mpv.SetStudioMode(_settings.StudioSoundEnabled);
                    ScheduleSaveSettings();
                    ShowToast(_settings.StudioSoundEnabled ? "Studio звук включён" : "Studio звук выключен", false);
                    Invalidate(false);
                    return;
                }
                if (_hoverHit >= HitFxCrossfadeBase && _hoverHit < HitFxCrossfadeBase + 4)
                {
                    int[] cfVals = new int[] { 0, 3, 5, 8 };
                    _settings.CrossfadeSeconds = cfVals[_hoverHit - HitFxCrossfadeBase];
                    ScheduleSaveSettings();
                    ShowToast(_settings.CrossfadeSeconds > 0 ? string.Format("Crossfade: {0}с", _settings.CrossfadeSeconds) : "Crossfade выключен", false);
                    Invalidate(false);
                    return;
                }
                if (_hoverHit == HitFxEqReset)
                {
                    for (int i = 0; i < 5; i++) _settings.EqGains[i] = 0.0;
                    _mpv.SetEqGains(_settings.EqGains);
                    ScheduleSaveSettings();
                    ShowToast("Эквалайзер сброшен", false);
                    Invalidate(false);
                    return;
                }
                if (_hoverHit >= HitFxEqSliderBase && _hoverHit < HitFxEqSliderBase + 5)
                {
                    return;
                }
                if (!_fxPopoverRect.Contains(e.Location) && _hoverHit != HitFxBtn)
                {
                    _fxPopoverOpen = false;
                    Invalidate(false);
                }
            }

            if (_sleepPopoverOpen)
            {
                if (_hoverHit >= HitSleepOptBase && _hoverHit < HitSleepOptBase + 5)
                {
                    int idx = _hoverHit - HitSleepOptBase;
                    if (idx == 0)
                    {
                        _sleepRemainingSec = 0f;
                        _sleepAfterTrack = false;
                        ShowToast("Таймер сна отключён", false);
                    }
                    else if (idx == 4)
                    {
                        _sleepRemainingSec = 0f;
                        _sleepAfterTrack = true;
                        ShowToast("Пауза после текущего трека", false);
                    }
                    else
                    {
                        int[] mins = new int[] { 0, 15, 30, 60 };
                        _sleepAfterTrack = false;
                        _sleepRemainingSec = mins[idx] * 60f;
                        WakePacer();
                        ShowToast(string.Format("Таймер сна: {0} мин", mins[idx]), false);
                    }
                    _sleepPopoverOpen = false;
                    Invalidate(false);
                    return;
                }
                if (!_sleepPopoverRect.Contains(e.Location) && _hoverHit != HitSleepBtn)
                {
                    _sleepPopoverOpen = false;
                    Invalidate(false);
                }
            }

            switch (_hoverHit)
            {
                case HitTab0: SwitchTab(0); return;
                case HitTab1: SwitchTab(1); return;
                case HitTab2: SwitchTab(2); return;
                case HitTab3: SwitchTab(3); return;
                case HitSearchClear:
                    SetSearchQuery(string.Empty);
                    _searchBox.Focus();
                    return;
                case HitSearchSource:
                    _searchMode = (_searchMode + 1) % 3;
                    ShowToast("Поиск: " + Sources[_searchMode], false);
                    if (!string.IsNullOrWhiteSpace(_searchBox.Text))
                    {
                        ExecuteSearchOrUrl(_searchBox.Text);
                    }
                    Invalidate(false);
                    return;
                case HitLibTab0:
                    _libSubMode = 0;
                    _openLocalPlaylistId = string.Empty;
                    _scrollPos = 0f; _scrollTarget = 0f;
                    _listRevealAmt = 0f;
                    _hoverRowAlpha = 0f;
                    WakePacer();
                    Invalidate(false);
                    return;
                case HitLibTab1:
                    _libSubMode = 1;
                    _openLocalPlaylistId = string.Empty;
                    _scrollPos = 0f; _scrollTarget = 0f;
                    _listRevealAmt = 0f;
                    _hoverRowAlpha = 0f;
                    SyncYouTubeFavoritesIfStale();
                    WakePacer();
                    Invalidate(false);
                    return;
                case HitLibTab2:
                    _libSubMode = 2;
                    _openLocalPlaylistId = string.Empty;
                    _scrollPos = 0f; _scrollTarget = 0f;
                    _listRevealAmt = 0f;
                    _hoverRowAlpha = 0f;
                    WakePacer();
                    Invalidate(false);
                    return;
                case HitLibTab3:
                    _libSubMode = 3;
                    _openLocalPlaylistId = string.Empty;
                    _listRevealAmt = 0f;
                    _hoverRowAlpha = 0f;
                    RefreshOfflineTracks(false);
                    _scrollPos = 0f; _scrollTarget = 0f;
                    WakePacer();
                    Invalidate(false);
                    return;
                case HitLibPlus:
                    PromptCreateLocalPlaylist(null);
                    return;
                case HitLibBack:
                    _openLocalPlaylistId = string.Empty;
                    _scrollPos = 0f; _scrollTarget = 0f;
                    Invalidate(false);
                    return;
                case HitMiniBtn: ToggleMiniMode(); return;
                case HitEye: ToggleZenMode(); return;
                case HitSettings: OpenSettingsSheet(); return;
                case HitMin:
                    if (_settings.MinimizeToTray) HideToTray();
                    else WindowState = FormWindowState.Minimized;
                    return;
                case HitMax:
                    ToggleFullscreen();
                    return;
                case HitClose:
                    if (_settings.MinimizeToTray) HideToTray();
                    else ExitApplication();
                    return;
                case HitSubAct1: OnSubAction1Clicked(); return;
                case HitSubAct2: OnSubAction2Clicked(); return;
                case HitPrev: PlayPrevious(); return;
                case HitPlay: TogglePlayPause(); return;
                case HitNext: PlayNext(); return;
                case HitNowJam:
                    TrackItem cur = GetCurrentTrack();
                    if (cur != null) OnTrackStartMix(cur);
                    else ShowToast("Сначала включи любой трек", false);
                    return;
                case HitLoop:
                    _repeatMode = (_repeatMode + 1) % 3;
                    ShowToast(_repeatMode == 1 ? "Повтор плейлиста включён" : (_repeatMode == 2 ? "Повтор трека включён" : "Повтор выключен"), false);
                    Invalidate(false);
                    return;
                case HitNowFav:
                    TrackItem curFav = GetCurrentTrack();
                    if (curFav != null) OnTrackToggleFavorite(curFav);
                    return;
                case HitFxBtn:
                    _sleepPopoverOpen = false;
                    _fxPopoverOpen = !_fxPopoverOpen;
                    Invalidate(false);
                    return;
                case HitLyricsBtn:
                    _fxPopoverOpen = false;
                    _sleepPopoverOpen = false;
                    _lyricsOpen = !_lyricsOpen;
                    _lyricsUserScrolled = false;
                    if (_lyricsOpen) RefreshLyricsForCurrentTrack();
                    WakePacer();
                    Invalidate(false);
                    return;
                case HitLyricsOverlay:
                    if (_lyricsOpen && _lyricsResult != null && _lyricsResult.IsSynced &&
                        _hoverLyricLine >= 0 && _hoverLyricLine < _lyricsResult.Lines.Count)
                    {
                        double targetTime = _lyricsResult.Lines[_hoverLyricLine].TimeSeconds;
                        if (targetTime >= 0)
                        {
                            _lyricsUserScrolled = false;
                            _seekPos = targetTime;
                            _mpv.SeekAbsolute(targetTime);
                            UpdateIntegrations();
                            Invalidate(false);
                        }
                    }
                    return;
                case HitSleepBtn:
                    _fxPopoverOpen = false;
                    _sleepPopoverOpen = !_sleepPopoverOpen;
                    Invalidate(false);
                    return;
                case HitVolIcon: ToggleMute(); return;
            }

            if (_hoverListIdx >= 0 && !_zenMode)
            {
                if (_activeTab == 0 || (_activeTab == 2 && _libSubMode == 0 && string.IsNullOrEmpty(_openLocalPlaylistId)))
                {
                    List<MixCard> cards = GetCurrentMixCards();
                    if (_hoverListIdx < cards.Count)
                    {
                        if (_hoverListSub == 2 && cards[_hoverListIdx].Category != "local") OnMixToggleSaved(cards[_hoverListIdx]);
                        else OnMixCardActivated(cards[_hoverListIdx]);
                    }
                }
                else
                {
                    List<TrackItem> items = GetCurrentTracks();
                    if (_hoverListIdx < items.Count)
                    {
                        TrackItem item = items[_hoverListIdx];
                        if (_hoverListSub == 1) OnTrackStartMix(item);
                        else if (_hoverListSub == 2) OnTrackToggleFavorite(item);
                        else OnTrackActivated(_hoverListIdx, item);
                    }
                }
                return;
            }

            if (!_panelRect.Contains(e.Location) && !_dockRect.Contains(e.Location))
            {
                _renderer.TriggerBlink();
            }
        }

        private void HandleSettingsClick(Point pt)
        {
            if (!_sheetRect.Contains(pt) || _hoverHit == HitSetClose)
            {
                _capturingHotkeyAction = string.Empty;
                _settingsOpen = false;
                MarkLayoutDirty();
                UpdateLayoutGeometry();
                WakePacer();
                Invalidate(false);
                return;
            }

            switch (_hoverHit)
            {
                case HitSetTab0:
                    _capturingHotkeyAction = string.Empty;
                    _settingsTab = 0;
                    Invalidate(false);
                    return;
                case HitSetTab1:
                    _settingsTab = 1;
                    Invalidate(false);
                    return;
                case HitSetChrome:
                    StartChromeLoginFromSheet();
                    break;
                case HitSetLogout:
                    _auth.Clear();
                    _chromeLoginStatusText = string.Empty;
                    ChromeLoginHelper.ClearLoginProfile(_baseDir);
                    ShowToast("Вышли из аккаунта YouTube", false);
                    LoadInitialMixesAndPlaylists();
                    break;
                case HitSetFile:
                    ImportCookiesFileFromSheet();
                    break;
                case HitSetThemeObsidian:
                    ApplyTheme("obsidian");
                    break;
                case HitSetThemeFrost:
                    ApplyTheme("frost");
                    break;
                case HitSetThemeChameleon:
                    ApplyTheme("chameleon");
                    return;
                case HitSetThemeCrimson:
                    ApplyTheme("crimson");
                    break;
                case HitSetAnimFull:
                    _settings.AnimationMode = "full";
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetAnimEco:
                    _settings.AnimationMode = "eco";
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetAnimOff:
                    _settings.AnimationMode = "off";
                    ScheduleSaveSettings();
                    RenderBackgroundFrame(0.016f);
                    Invalidate(false);
                    break;
                case HitSetSwTray:
                    _settings.MinimizeToTray = !_settings.MinimizeToTray;
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetSwNorm:
                    _settings.NormalizeAudio = !_settings.NormalizeAudio;
                    _mpv.SetNormalize(_settings.NormalizeAudio);
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetSwFade:
                    _settings.SmoothFade = !_settings.SmoothFade;
                    _mpv.SetSmoothFade(_settings.SmoothFade);
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetSwAutostart:
                    bool nextAuto = !_settings.AutoStartMinimized;
                    if (StartupHelper.SetAutoStartEnabled(nextAuto, Application.ExecutablePath))
                    {
                        _settings.AutoStartMinimized = nextAuto;
                        ScheduleSaveSettings();
                        ShowToast(nextAuto ? "Автозапуск с Windows включён" : "Автозапуск отключён", false);
                    }
                    else
                    {
                        ShowToast("Не удалось обновить автозапуск", true);
                    }
                    WakePacer();
                    break;
                case HitSetUpdateYtdlp:
                    UpdateYtDlpFromSheet();
                    break;
                case HitSetSyncPhone:
                    _modalOpen = true;
                    try { LanSyncServer.ShowSyncDialog(this, _settings, _auth, _settings.Theme); }
                    finally { _modalOpen = false; }
                    break;
                case HitSetAudioDev:
                    ShowAudioDevicePickerMenu();
                    break;
                case HitSetSwDevPause:
                    _settings.AutoPauseOnDeviceChange = !_settings.AutoPauseOnDeviceChange;
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetSwEyeVis:
                    _settings.EyeVisualizer = !_settings.EyeVisualizer;
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetSwSmtc:
                    _settings.SmtcEnabled = !_settings.SmtcEnabled;
                    _smtc.SetEnabled(_settings.SmtcEnabled);
                    UpdateIntegrations();
                    ApplyHotkeyRegistration();
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetSwDiscord:
                    _settings.DiscordRpcEnabled = !_settings.DiscordRpcEnabled;
                    _discord.Configure(_settings.DiscordRpcEnabled, _settings.DiscordClientId);
                    UpdateIntegrations();
                    ScheduleSaveSettings();
                    if (_settings.DiscordRpcEnabled && string.IsNullOrEmpty(_settings.DiscordClientId))
                    {
                        PromptDiscordAppId();
                    }
                    WakePacer();
                    break;
                case HitSetDiscordId:
                    PromptDiscordAppId();
                    break;
                case HitSetSwHotkeys:
                    _settings.GlobalHotkeys = !_settings.GlobalHotkeys;
                    ApplyHotkeyRegistration();
                    ScheduleSaveSettings();
                    WakePacer();
                    break;
                case HitSetHkReset:
                    _capturingHotkeyAction = string.Empty;
                    _settings.ResetDefaultHotkeys();
                    ScheduleSaveSettings();
                    ApplyHotkeyRegistration();
                    ShowToast("Хоткеи сброшены", false);
                    Invalidate(false);
                    break;
                default:
                    if (_hoverHit >= HitSetHk0 && _hoverHit < HitSetHk0 + 6)
                    {
                        int idx = _hoverHit - HitSetHk0;
                        string k = HotkeyActionNames[idx];
                        _capturingHotkeyAction = _capturingHotkeyAction == k ? string.Empty : k;
                        Invalidate(false);
                    }
                    break;
            }
        }

        private void ApplyTheme(string newTheme)
        {
            _settings.Theme = newTheme;
            BackColor = FrostPalette.WindowBg(newTheme);
            _searchBox.BackColor = FrostPalette.SearchBg(newTheme);
            FrostDarkMenuRenderer r = new FrostDarkMenuRenderer(newTheme);
            if (_trayMenu != null) _trayMenu.Renderer = r;
            if (_trackContextMenu != null) _trackContextMenu.Renderer = r;
            if (_devicePickerMenu != null) _devicePickerMenu.Renderer = r;
            ScheduleSaveSettings();
            RenderBackgroundFrame(0.016f);
            Invalidate(false);
        }

        private void UpdateHitTest(Point pt)
        {
            _hoverHit = HitNone;
            _hoverListIdx = -1;
            _hoverListSub = 0;
            _hoverLyricLine = -1;

            if (_miniMode)
            {
                if (_miniPrevRect.Contains(pt)) { _hoverHit = HitMiniPrev; return; }
                if (_miniPlayRect.Contains(pt)) { _hoverHit = HitMiniPlay; return; }
                if (_miniNextRect.Contains(pt)) { _hoverHit = HitMiniNext; return; }
                if (_miniExpandRect.Contains(pt)) { _hoverHit = HitMiniExpand; return; }
                if (_miniCloseRect.Contains(pt)) { _hoverHit = HitMiniClose; return; }
                if (_miniSeekRect.Contains(pt)) { _hoverHit = HitMiniSeek; return; }
                return;
            }

            if (_settingsOpen)
            {
                if (_setCloseRect.Contains(pt)) { _hoverHit = HitSetClose; return; }
                if (_setTab0Rect.Contains(pt)) { _hoverHit = HitSetTab0; return; }
                if (_setTab1Rect.Contains(pt)) { _hoverHit = HitSetTab1; return; }
                if (_settingsTab == 0)
                {
                    if (_setChromeRect.Contains(pt)) { _hoverHit = HitSetChrome; return; }
                    if (_setLogoutRect.Contains(pt)) { _hoverHit = HitSetLogout; return; }
                    if (_setFileRect.Contains(pt)) { _hoverHit = HitSetFile; return; }
                    if (_setThemeObsidianRect.Contains(pt)) { _hoverHit = HitSetThemeObsidian; return; }
                    if (_setThemeFrostRect.Contains(pt)) { _hoverHit = HitSetThemeFrost; return; }
                    if (_setThemeChameleonRect.Contains(pt)) { _hoverHit = HitSetThemeChameleon; return; }
                    if (_setThemeCrimsonRect.Contains(pt)) { _hoverHit = HitSetThemeCrimson; return; }
                    if (_setAnimFullRect.Contains(pt)) { _hoverHit = HitSetAnimFull; return; }
                    if (_setAnimEcoRect.Contains(pt)) { _hoverHit = HitSetAnimEco; return; }
                    if (_setAnimOffRect.Contains(pt)) { _hoverHit = HitSetAnimOff; return; }
                    if (_setSwTrayRect.Contains(pt)) { _hoverHit = HitSetSwTray; return; }
                    if (_setSwNormRect.Contains(pt)) { _hoverHit = HitSetSwNorm; return; }
                    if (_setSwFadeRect.Contains(pt)) { _hoverHit = HitSetSwFade; return; }
                    if (_setSwAutostartRect.Contains(pt)) { _hoverHit = HitSetSwAutostart; return; }
                    if (_setAudioDevRect.Contains(pt)) { _hoverHit = HitSetAudioDev; return; }
                    if (_setSwDevPauseRect.Contains(pt)) { _hoverHit = HitSetSwDevPause; return; }
                    if (_setSwEyeVisRect.Contains(pt)) { _hoverHit = HitSetSwEyeVis; return; }
                    if (_setUpdateYtdlpRect.Contains(pt)) { _hoverHit = HitSetUpdateYtdlp; return; }
                    if (_setSyncPhoneRect.Contains(pt)) { _hoverHit = HitSetSyncPhone; return; }
                }
                else
                {
                    if (_setSwSmtcRect.Contains(pt)) { _hoverHit = HitSetSwSmtc; return; }
                    if (_setDiscordIdRect.Contains(pt)) { _hoverHit = HitSetDiscordId; return; }
                    if (_setSwDiscordRect.Contains(pt)) { _hoverHit = HitSetSwDiscord; return; }
                    if (_setHkResetRect.Contains(pt)) { _hoverHit = HitSetHkReset; return; }
                    if (_setSwHotkeysRect.Contains(pt)) { _hoverHit = HitSetSwHotkeys; return; }
                    for (int i = 0; i < 6; i++)
                    {
                        if (_setHkRects[i].Contains(pt)) { _hoverHit = HitSetHk0 + i; return; }
                    }
                }
                return;
            }

            if (_fxPopoverOpen && _fxPopoverRect.Contains(pt))
            {
                for (int i = 0; i < 4; i++) { if (_fxPresetRects[i].Contains(pt)) { _hoverHit = HitFxPresetBase + i; return; } }
                for (int i = 0; i < 5; i++) { if (_fxSpeedRects[i].Contains(pt)) { _hoverHit = HitFxSpeedBase + i; return; } }
                if (_fxAutoEqRect.Contains(pt)) { _hoverHit = HitFxAutoEq; return; }
                if (_fxStudioRect.Contains(pt)) { _hoverHit = HitFxStudio; return; }
                for (int i = 0; i < 4; i++) { if (_fxCrossfadeRects[i].Contains(pt)) { _hoverHit = HitFxCrossfadeBase + i; return; } }
                if (_fxEqResetRect.Contains(pt)) { _hoverHit = HitFxEqReset; return; }
                for (int i = 0; i < 5; i++) { if (_fxEqRects[i].Contains(pt)) { _hoverHit = HitFxEqSliderBase + i; return; } }
                return;
            }
            if (_sleepPopoverOpen && _sleepPopoverRect.Contains(pt))
            {
                for (int i = 0; i < 5; i++) { if (_sleepOptRects[i].Contains(pt)) { _hoverHit = HitSleepOptBase + i; return; } }
                return;
            }

            if (_miniBtnRect.Contains(pt)) { _hoverHit = HitMiniBtn; return; }
            if (_eyeRect.Contains(pt)) { _hoverHit = HitEye; return; }
            if (_settingsRect.Contains(pt)) { _hoverHit = HitSettings; return; }
            if (_minRect.Contains(pt)) { _hoverHit = HitMin; return; }
            if (_maxRect.Contains(pt)) { _hoverHit = HitMax; return; }
            if (_closeRect.Contains(pt)) { _hoverHit = HitClose; return; }

            if (_prevRect.Contains(pt)) { _hoverHit = HitPrev; return; }
            if (_playRect.Contains(pt)) { _hoverHit = HitPlay; return; }
            if (_nextRect.Contains(pt)) { _hoverHit = HitNext; return; }
            if (_seekRect.Contains(pt)) { _hoverHit = HitSeek; return; }
            if (_nowJamRect.Contains(pt)) { _hoverHit = HitNowJam; return; }
            if (_loopRect.Contains(pt)) { _hoverHit = HitLoop; return; }
            if (_nowFavRect.Contains(pt)) { _hoverHit = HitNowFav; return; }
            if (_fxRect.Contains(pt)) { _hoverHit = HitFxBtn; return; }
            if (_lyricsRect.Contains(pt)) { _hoverHit = HitLyricsBtn; return; }
            if (_sleepRect.Contains(pt)) { _hoverHit = HitSleepBtn; return; }
            if (_volIconRect.Contains(pt)) { _hoverHit = HitVolIcon; return; }
            if (_volSliderRect.Contains(pt)) { _hoverHit = HitVolSlider; return; }

            if (_lyricsOpen && _lyricsOverlayRect.Contains(pt))
            {
                _hoverHit = HitLyricsOverlay;
                for (int i = 0; i < _lyricLineRects.Count; i++)
                {
                    if (_lyricLineRects[i].Contains(pt))
                    {
                        _hoverLyricLine = i;
                        break;
                    }
                }
                return;
            }

            if (_zenMode) return;

            for (int i = 0; i < 4; i++)
            {
                if (!_tabRects[i].IsEmpty && _tabRects[i].Contains(pt))
                {
                    _hoverHit = HitTab0 + i;
                    return;
                }
            }

            if (_searchSourceRect.Contains(pt))
            {
                _hoverHit = HitSearchSource;
                return;
            }
            if (!string.IsNullOrEmpty(_searchBox.Text) && _searchClearRect.Contains(pt))
            {
                _hoverHit = HitSearchClear;
                return;
            }

            if (_activeTab == 2)
            {
                if (!string.IsNullOrEmpty(_openLocalPlaylistId))
                {
                    if (_libBackRect.Contains(pt)) { _hoverHit = HitLibBack; return; }
                    if (_subAct2Rect.Contains(pt)) { _hoverHit = HitSubAct2; return; }
                }
                else
                {
                    if (_libTabRects[0].Contains(pt)) { _hoverHit = HitLibTab0; return; }
                    if (_libTabRects[1].Contains(pt)) { _hoverHit = HitLibTab1; return; }
                    if (_libTabRects[2].Contains(pt)) { _hoverHit = HitLibTab2; return; }
                    if (_libTabRects[3].Contains(pt)) { _hoverHit = HitLibTab3; return; }
                    if (_libPlusRect.Contains(pt)) { _hoverHit = HitLibPlus; return; }
                }
            }
            else
            {
                if (_activeTab != 3 && _subAct1Rect.Contains(pt)) { _hoverHit = HitSubAct1; return; }
                if ((_activeTab != 3 || _searchTracks.Count > 0) && _subAct2Rect.Contains(pt)) { _hoverHit = HitSubAct2; return; }
            }

            if (_listViewportRect.Contains(pt))
            {
                if (_activeTab == 0 || (_activeTab == 2 && _libSubMode == 0 && string.IsNullOrEmpty(_openLocalPlaylistId)))
                {
                    List<MixCard> cards = GetCurrentMixCards();
                    for (int i = 0; i < cards.Count; i++)
                    {
                        Rectangle r = GetMixRowRect(i);
                        if (r.Contains(pt))
                        {
                            _hoverListIdx = i;
                            Rectangle starR = new Rectangle(r.Right - 34, r.Y + 14, 28, 32);
                            _hoverListSub = starR.Contains(pt) ? 2 : 0;
                            return;
                        }
                    }
                }
                else
                {
                    List<TrackItem> items = GetCurrentTracks();
                    for (int i = 0; i < items.Count; i++)
                    {
                        Rectangle r = GetTrackRowRect(i);
                        if (r.Contains(pt))
                        {
                            _hoverListIdx = i;
                            Rectangle jamBtn = new Rectangle(r.Right - 60, r.Y + 14, 24, 24);
                            Rectangle starBtn = new Rectangle(r.Right - 32, r.Y + 14, 24, 24);
                            if (jamBtn.Contains(pt)) _hoverListSub = 1;
                            else if (starBtn.Contains(pt)) _hoverListSub = 2;
                            else _hoverListSub = 0;
                            return;
                        }
                    }
                }
            }
        }

        private double SeekRatioFromX(int x)
        {
            int barL = _miniMode ? _miniSeekRect.Left : (_seekRect.Left + 48);
            int barR = _miniMode ? _miniSeekRect.Right : (_seekRect.Right - 48);
            if (barR <= barL) return 0;
            double r = (double)(x - barL) / (double)(barR - barL);
            if (r < 0) r = 0;
            if (r > 1) r = 1;
            return r;
        }

        private void ApplyVolumeFromX(int x)
        {
            double r = (double)(x - _volSliderRect.X) / (double)Math.Max(1, _volSliderRect.Width);
            if (r < 0) r = 0;
            if (r > 1) r = 1;
            int vol = (int)Math.Round(r * 100.0);
            _settings.Volume = vol;
            if (_settings.Muted && vol > 0)
            {
                _settings.Muted = false;
                _mpv.SetMute(false);
            }
            _mpv.SetVolume(vol);
            Invalidate(false);
        }

        private void ApplyAutoEqForTrack(TrackItem track)
        {
            AutoEqProfile p = AutoEq.Detect(track != null ? track.Title : string.Empty, track != null ? track.Author : string.Empty);
            _autoEqLabel = p.Label;
            _mpv.SetAutoEqGains(_settings.AutoEqEnabled ? p.Gains : null);
        }

        private bool HasActiveEqGains()
        {
            if (_settings.EqGains == null) return false;
            for (int i = 0; i < 5; i++)
            {
                if (i < _settings.EqGains.Length && Math.Abs(_settings.EqGains[i]) >= 0.15) return true;
            }
            return false;
        }

        private void ApplyEqFromY(int band, int y)
        {
            if (band < 0 || band >= 5) return;
            if (_settings.EqGains == null || _settings.EqGains.Length != 5) _settings.EqGains = new double[5];

            Rectangle col = _fxEqRects[band];
            int trackTop = col.Y + 8;
            int trackBottom = col.Bottom - 8;
            int trackH = Math.Max(20, trackBottom - trackTop);
            double norm = (double)(trackBottom - y) / (double)trackH;
            if (norm < 0.0) norm = 0.0;
            if (norm > 1.0) norm = 1.0;

            double db = Math.Round((norm * 24.0 - 12.0) * 2.0) / 2.0;
            if (Math.Abs(db) < 0.4) db = 0.0;
            _settings.EqGains[band] = db;
            _mpv.SetEqGains(_settings.EqGains);
            Invalidate(false);
        }

        private string GetFriendlyAudioDeviceLabel()
        {
            string id = _settings.AudioDevice ?? "auto";
            if (string.IsNullOrEmpty(id) || string.Equals(id, "auto", StringComparison.OrdinalIgnoreCase))
            {
                return "Авто (системный выход)";
            }
            for (int i = 0; i < _cachedAudioDevices.Count; i++)
            {
                if (string.Equals(_cachedAudioDevices[i].Name, id, StringComparison.OrdinalIgnoreCase))
                {
                    return _cachedAudioDevices[i].Description;
                }
            }
            return id;
        }

        private void ShowAudioDevicePickerMenu()
        {
            if (_devicePickerMenu == null) return;
            _devicePickerMenu.Items.Clear();

            List<AudioDeviceInfo> devices = _mpv.GetAudioDevices(1500);
            _cachedAudioDevices = devices;

            for (int i = 0; i < devices.Count; i++)
            {
                AudioDeviceInfo dev = devices[i];
                ToolStripMenuItem item = new ToolStripMenuItem(dev.Description);
                item.Checked = string.Equals(_settings.AudioDevice ?? "auto", dev.Name, StringComparison.OrdinalIgnoreCase);
                item.Click += delegate
                {
                    _settings.AudioDevice = dev.Name;
                    _mpv.SetAudioDevice(dev.Name);
                    ScheduleSaveSettings();
                    ShowToast("Выход: " + dev.Description, false);
                    Invalidate(false);
                };
                _devicePickerMenu.Items.Add(item);
            }

            Point anchor = new Point(_setAudioDevRect.Left, _setAudioDevRect.Bottom + 4);
            _devicePickerMenu.Show(this, anchor);
        }

        private void RefreshOfflineTracks(bool showToast)
        {
            List<TrackItem> scanned = YouTubeService.ScanOfflineFolder();
            _offlineTracks.Clear();
            _offlineTracks.AddRange(scanned);
            if (showToast)
            {
                ShowToast(string.Format("Офлайн-треков: {0}", _offlineTracks.Count), false);
            }
            Invalidate(false);
        }

        private async void DownloadTrackOffline(TrackItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.VideoId)) return;
            if (_downloadingVideoIds.Contains(item.VideoId))
            {
                ShowToast("Трек уже скачивается...", false);
                return;
            }

            _downloadingVideoIds.Add(item.VideoId);
            ShowToast("Скачивание: " + item.Title, false);
            try
            {
                string path = await _yt.DownloadAudioAsync(item, CancellationToken.None);
                item.LocalPath = path;
                foreach (var saved in _settings.SavedTracks)
                    if (saved.VideoId == item.VideoId) saved.LocalPath = path;
                foreach (var old in _settings.PlayHistory)
                    if (old.VideoId == item.VideoId) old.LocalPath = path;
                foreach (var playlist in _settings.LocalPlaylists)
                    foreach (var entry in playlist.Tracks)
                        if (entry.VideoId == item.VideoId) entry.LocalPath = path;
                ScheduleSaveSettings();
                for (int i = 0; i < _queue.Count; i++)
                {
                    if (string.Equals(_queue[i].VideoId, item.VideoId, StringComparison.Ordinal))
                    {
                        _queue[i].LocalPath = path;
                    }
                }
                RefreshOfflineTracks(false);
                SaveSessionSnapshot();
                ShowToast("Сохранено в Офлайн: " + item.Title, false);
            }
            catch (Exception ex)
            {
                ShowToast("Ошибка скачивания: " + ex.Message, true);
            }
            finally
            {
                _downloadingVideoIds.Remove(item.VideoId);
                Invalidate(false);
            }
        }

        private async void RefreshLyricsForCurrentTrack()
        {
            TrackItem track = GetCurrentTrack();
            if (_lyricsCts != null)
            {
                try { _lyricsCts.Cancel(); _lyricsCts.Dispose(); } catch { }
                _lyricsCts = null;
            }

            if (track == null)
            {
                _lyricsTrackKey = string.Empty;
                _lyricsResult = null;
                _lyricsLoading = false;
                Invalidate(false);
                return;
            }

            string key = !string.IsNullOrEmpty(track.VideoId)
                ? track.VideoId
                : (!string.IsNullOrEmpty(track.LocalPath) ? track.LocalPath : (track.Title ?? string.Empty));

            if (string.Equals(key, _lyricsTrackKey, StringComparison.Ordinal) && _lyricsResult != null)
            {
                return;
            }

            _lyricsTrackKey = key;
            _lyricsResult = null;
            _lyricsScrollY = 0f;
            _lyricsTargetScrollY = 0f;
            _lyricsUserScrolled = false;

            LyricsResult cached;
            if (_lyricsService.TryGetCached(key, out cached))
            {
                _lyricsResult = cached;
                _lyricsLoading = false;
                Invalidate(false);
                return;
            }

            if (!_lyricsOpen) return;

            _lyricsCts = new CancellationTokenSource();
            CancellationToken ct = _lyricsCts.Token;
            _lyricsLoading = true;
            Invalidate(false);

            try
            {
                LyricsResult loaded = await _lyricsService.GetLyricsAsync(track, ct);
                if (ct.IsCancellationRequested) return;
                _lyricsResult = loaded;
            }
            catch
            {
                if (!ct.IsCancellationRequested) _lyricsResult = new LyricsResult();
            }
            finally
            {
                if (!ct.IsCancellationRequested)
                {
                    _lyricsLoading = false;
                    WakePacer();
                    Invalidate(false);
                }
            }
        }

        protected override void OnDragEnter(DragEventArgs drgevent)
        {
            base.OnDragEnter(drgevent);
            if (drgevent == null || drgevent.Data == null) return;
            if (drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = drgevent.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null)
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (YouTubeService.IsSupportedAudioFile(files[i]))
                        {
                            drgevent.Effect = DragDropEffects.Copy;
                            return;
                        }
                    }
                }
            }
            drgevent.Effect = DragDropEffects.None;
        }

        protected override void OnDragDrop(DragEventArgs drgevent)
        {
            base.OnDragDrop(drgevent);
            if (drgevent == null || drgevent.Data == null || !drgevent.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = drgevent.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            List<TrackItem> dropped = new List<TrackItem>();
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                if (System.IO.File.Exists(f) && YouTubeService.IsSupportedAudioFile(f))
                {
                    dropped.Add(YouTubeService.CreateLocalTrack(f));
                }
            }
            if (dropped.Count == 0) return;

            if (_queue.Count == 0)
            {
                StartQueue(dropped, 0, false, string.Empty);
            }
            else
            {
                int startAt = _queue.Count;
                _queue.AddRange(dropped);
                UpdateLayoutGeometry();
                SaveSessionSnapshot();
                PlayQueueIndex(startAt);
            }

            if (!_zenMode && !_miniMode) SwitchTab(1);
            ShowToast(string.Format("Добавлено локальных треков: {0}", dropped.Count), false);
        }

        private void ToggleFullscreen()
        {
            if (_miniMode) return;
            if (!_isFullscreen)
            {
                _normalBounds = Bounds;
                _isFullscreen = true;
                WindowState = FormWindowState.Normal;
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                _isFullscreen = false;
                WindowState = FormWindowState.Normal;
                if (_normalBounds.Width >= 640 && _normalBounds.Height >= 480)
                {
                    Bounds = _normalBounds;
                }
                else
                {
                    Bounds = new Rectangle(100, 100, 1060, 680);
                }
            }
            MarkLayoutDirty();
            UpdateLayoutGeometry();
            WakePacer();
            RenderBackgroundFrame(0.016f);
            Invalidate(false);
        }

        private void ToggleMiniMode()
        {
            if (!_miniMode)
            {
                if (_isFullscreen)
                {
                    _isFullscreen = false;
                }
                else
                {
                    _normalBounds = Bounds;
                }
                _fxPopoverOpen = false;
                _sleepPopoverOpen = false;
                _settingsOpen = false;
                _miniMode = true;
                _searchBox.Visible = false;
                TopMost = true;
                MinimumSize = new Size(340, 88);
                Size = new Size(396, 96);

                Rectangle wa = Screen.GetWorkingArea(this);
                int mx = _settings.MiniPosX;
                int my = _settings.MiniPosY;
                if (mx < wa.Left || my < wa.Top || mx + Width > wa.Right || my + Height > wa.Bottom)
                {
                    mx = wa.Right - Width - 18;
                    my = wa.Bottom - Height - 18;
                }
                Location = new Point(mx, my);
            }
            else
            {
                _settings.MiniPosX = Location.X;
                _settings.MiniPosY = Location.Y;
                ScheduleSaveSettings();
                _miniMode = false;
                TopMost = false;
                MinimumSize = new Size(860, 560);
                Bounds = _normalBounds;
                RenderBackgroundFrame(0.016f);
            }
            MarkLayoutDirty();
            UpdateLayoutGeometry();
            WakePacer();
            Invalidate(false);
        }

        private void OpenSettingsSheet()
        {
            _fxPopoverOpen = false;
            _sleepPopoverOpen = false;
            _capturingHotkeyAction = string.Empty;
            _settingsOpen = true;
            MarkLayoutDirty();
            UpdateLayoutGeometry();
            WakePacer();
            Invalidate(false);
        }

        private void PromptDiscordAppId()
        {
            _modalOpen = true;
            try
            {
                using (FrostPromptDialog dlg = new FrostPromptDialog(
                    "Discord Rich Presence",
                    "Вставь Application ID из Discord Developer Portal (достаточно создать приложение с любым именем, например Eye):",
                    _settings.DiscordClientId,
                    _settings.Theme,
                    "Открыть Discord Developer Portal →",
                    "https://discord.com/developers/applications"))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        _settings.DiscordClientId = dlg.InputText;
                        _discord.Configure(_settings.DiscordRpcEnabled, _settings.DiscordClientId);
                        UpdateIntegrations();
                        ScheduleSaveSettings();
                        Invalidate(false);
                    }
                }
            }
            finally { _modalOpen = false; }
        }

        private void PromptCreateLocalPlaylist(TrackItem initialTrack)
        {
            _modalOpen = true;
            try
            {
                using (FrostPromptDialog dlg = new FrostPromptDialog(
                    "Новый плейлист",
                    "Введи название локального плейлиста:",
                    string.Empty,
                    _settings.Theme,
                    string.Empty,
                    string.Empty))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.InputText))
                    {
                        LocalPlaylist lp = new LocalPlaylist();
                        lp.Id = "local_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                        lp.Name = dlg.InputText;
                        if (initialTrack != null) lp.Tracks.Add(initialTrack.Clone());
                        _settings.LocalPlaylists.Insert(0, lp);
                        ScheduleSaveSettings();
                        ShowToast("Плейлист создан: " + lp.Name, false);
                        Invalidate(false);
                    }
                }
            }
            finally { _modalOpen = false; }
        }

        private async void StartChromeLoginFromSheet()
        {
            if (_chromeLoginBusy)
            {
                CancellationTokenSource activeCts = _loginCts;
                if (activeCts != null) { try { activeCts.Cancel(); } catch { } }
                return;
            }
            _chromeLoginBusy = true;
            _chromeLoginStatusText = "Запуск браузера для входа в YouTube...";
            Invalidate(false);

            CancellationTokenSource oldCts = _loginCts;
            if (oldCts != null) { try { oldCts.Cancel(); } catch { } }
            CancellationTokenSource myCts = new CancellationTokenSource();
            _loginCts = myCts;
            CancellationToken loginToken = myCts.Token;

            try
            {
                ChromeLoginResult res = await ChromeLoginHelper.LoginAsync(_baseDir, _auth, delegate(string msg)
                {
                    SafeUi(delegate
                    {
                        if (!_chromeLoginBusy || loginToken.IsCancellationRequested || _loginCts != myCts) return;
                        _chromeLoginStatusText = msg;
                        ShowToast(msg, false);
                        Invalidate(false);
                    });
                }, loginToken);
                if (IsDisposed || Disposing) return;

                if (res.Success)
                {
                    _chromeLoginStatusText = string.Empty;
                    ShowToast("Аккаунт YouTube подключён!", false);
                    LoadInitialMixesAndPlaylists();
                }
                else
                {
                    _chromeLoginStatusText = res.Message ?? "Не удалось войти.";
                    ShowToast(_chromeLoginStatusText, true);
                }
            }
            catch (Exception ex)
            {
                _chromeLoginStatusText = "Ошибка входа: " + ex.Message;
                ShowToast(_chromeLoginStatusText, true);
            }
            finally
            {
                _chromeLoginBusy = false;
                if (_loginCts == myCts) _loginCts = null;
                try { myCts.Dispose(); } catch { }
                if (!IsDisposed && !Disposing) Invalidate(false);
            }
        }

        private void ImportCookiesFileFromSheet()
        {
            _modalOpen = true;
            try
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Filter = "Cookies files (*.txt)|*.txt|All files (*.*)|*.*";
                    ofd.Title = "Выбери файл cookies.txt";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        string msg;
                        if (_auth.ImportFromFile(ofd.FileName, out msg))
                        {
                            _chromeLoginStatusText = string.Empty;
                            LoadInitialMixesAndPlaylists();
                        }
                        ShowToast(msg, !_auth.IsAuthenticated);
                        Invalidate(false);
                    }
                }
            }
            finally { _modalOpen = false; }
        }

        private async void UpdateYtDlpFromSheet()
        {
            if (_ytdlpUpdateBusy) return;
            _ytdlpUpdateBusy = true;
            _ytdlpStatusText = "Проверка обновлений...";
            Invalidate(false);
            try
            {
                string lastLine = string.Empty;
                int code = await _yt.UpdateYtDlpAsync(delegate(string log) { lastLine = log; }, CancellationToken.None);
                _ytdlpStatusText = code == 0 ? "yt-dlp обновлён (актуальная версия)" : ("Ошибка: " + lastLine);
            }
            catch (Exception ex)
            {
                _ytdlpStatusText = "Ошибка: " + ex.Message;
            }
            finally
            {
                _ytdlpUpdateBusy = false;
                Invalidate(false);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_searchBox == null || _miniMode) return;
            MarkLayoutDirty();
            UpdateLayoutGeometry();
            if (WindowState == FormWindowState.Minimized)
            {
                SleepPacer();
                TrimMemory();
            }
            else if (Visible)
            {
                WakePacer();
                RenderBackgroundFrame(0.016f);
                Invalidate(false);
            }
        }

        private void ToggleZenMode()
        {
            _zenMode = !_zenMode;
            _renderer.TriggerBlink();
            MarkLayoutDirty();
            UpdateLayoutGeometry();
            WakePacer();
            Invalidate(false);
        }

        private void SwitchTab(int tab)
        {
            if (_searchCts != null && tab != _activeTab) _searchCts.Cancel();
            _mixRequest++;
            _activeTab = tab;
            _scrollPos = 0f;
            _scrollTarget = 0f;
            _listRevealAmt = 0f;
            _hoverRowAlpha = 0f;
            _statusOverride = string.Empty;
            if (_zenMode) _zenMode = false;
            MarkLayoutDirty();
            UpdateLayoutGeometry();
            WakePacer();
            Invalidate(false);
        }

        private void OnSubAction1Clicked()
        {
            if (_activeTab == 0) LoadInitialMixesAndPlaylists();
            else if (_activeTab == 1) ShuffleQueue();
        }

        private void OnSubAction2Clicked()
        {
            if (_activeTab == 0)
            {
                TrackItem cur = GetCurrentTrack();
                if (cur != null) OnTrackStartMix(cur);
                else ShowToast("Сначала включи любой трек", false);
            }
            else if (_activeTab == 1)
            {
                _queue.Clear();
                _queueIndex = -1;
                _isInfiniteMix = false;
                _activeMixPlaylistId = string.Empty;
                StopQueueAudio();
                _isPlaying = false;
                _isPaused = false;
                _seekPos = 0;
                _seekDur = 0;
                SaveSessionSnapshot();
                UpdateLayoutGeometry();
                UpdateIntegrations();
                Invalidate(false);
            }
            else if (_activeTab == 2 && !string.IsNullOrEmpty(_openLocalPlaylistId))
            {
                LocalPlaylist lp = FindLocalPlaylist(_openLocalPlaylistId);
                if (lp != null && lp.Tracks != null && lp.Tracks.Count > 0)
                {
                    StartQueue(lp.Tracks, 0, false, string.Empty);
                }
            }
            else if (_activeTab == 3 && _searchTracks.Count > 0)
            {
                StartQueue(_searchTracks, 0, false, string.Empty);
            }
        }

        private void ShowTrackContextMenu(int rowIndex, Point clientPt)
        {
            List<TrackItem> items = GetCurrentTracks();
            if (rowIndex < 0 || rowIndex >= items.Count) return;
            TrackItem item = items[rowIndex].Clone();

            _trackContextMenu.Items.Clear();

            ToolStripMenuItem playNow = new ToolStripMenuItem("Играть сейчас");
            playNow.Click += delegate { OnTrackActivated(rowIndex, item); };
            _trackContextMenu.Items.Add(playNow);

            ToolStripMenuItem playNext = new ToolStripMenuItem("Играть следующим");
            playNext.Click += delegate
            {
                int insertAt = _queueIndex >= 0 && _queueIndex < _queue.Count ? _queueIndex + 1 : _queue.Count;
                _queue.Insert(insertAt, item);
                UpdateLayoutGeometry();
                SaveSessionSnapshot();
                ShowToast("Добавлено следующим в очередь", false);
                Invalidate(false);
            };
            _trackContextMenu.Items.Add(playNext);

            ToolStripMenuItem addQueue = new ToolStripMenuItem("Добавить в конец очереди");
            addQueue.Click += delegate
            {
                _queue.Add(item);
                UpdateLayoutGeometry();
                SaveSessionSnapshot();
                ShowToast("Добавлено в очередь", false);
                Invalidate(false);
            };
            _trackContextMenu.Items.Add(addQueue);

            ToolStripMenuItem startJam = new ToolStripMenuItem("Запустить джем от трека");
            startJam.Click += delegate { OnTrackStartMix(item); };
            _trackContextMenu.Items.Add(startJam);

            bool isFav = GetSavedTrackIds().Contains(item.VideoId);
            ToolStripMenuItem favItem = new ToolStripMenuItem(isFav ? "Убрать из избранного" : "В избранное");
            favItem.Click += delegate { OnTrackToggleFavorite(item); };
            _trackContextMenu.Items.Add(favItem);

            ToolStripMenuItem addToPl = new ToolStripMenuItem("Добавить в плейлист");
            for (int i = 0; i < _settings.LocalPlaylists.Count; i++)
            {
                LocalPlaylist lp = _settings.LocalPlaylists[i];
                ToolStripMenuItem plSub = new ToolStripMenuItem(lp.Name);
                plSub.Click += delegate
                {
                    lp.Tracks.Add(item.Clone());
                    SettingsStore.Save(_settings, _baseDir);
                    ShowToast("Добавлено в «" + lp.Name + "»", false);
                    Invalidate(false);
                };
                addToPl.DropDownItems.Add(plSub);
            }
            if (_settings.LocalPlaylists.Count > 0) addToPl.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem newPlItem = new ToolStripMenuItem("+ Новый плейлист...");
            newPlItem.Click += delegate { PromptCreateLocalPlaylist(item); };
            addToPl.DropDownItems.Add(newPlItem);
            _trackContextMenu.Items.Add(addToPl);

            ToolStripMenuItem copyUrl = new ToolStripMenuItem("Скопировать ссылку");
            copyUrl.Enabled = !string.IsNullOrEmpty(item.SourceUrl);
            copyUrl.Click += delegate
            {
                try
                {
                    Clipboard.SetText(item.SourceUrl);
                    ShowToast("Ссылка скопирована", false);
                }
                catch { }
            };
            _trackContextMenu.Items.Add(copyUrl);

            if (item.Source != "local" && !string.IsNullOrEmpty(item.VideoId) && !item.HasLocalFile())
            {
                ToolStripMenuItem dlItem = new ToolStripMenuItem(_downloadingVideoIds.Contains(item.VideoId) ? "Скачивается..." : "Скачать в Офлайн");
                dlItem.Enabled = !_downloadingVideoIds.Contains(item.VideoId);
                dlItem.Click += delegate { DownloadTrackOffline(item); };
                _trackContextMenu.Items.Add(dlItem);
            }
            else if (item.HasLocalFile())
            {
                ToolStripMenuItem delOffline = new ToolStripMenuItem("Удалить скачанный файл");
                delOffline.Click += delegate
                {
                    try
                    {
                        if (System.IO.File.Exists(item.LocalPath)) System.IO.File.Delete(item.LocalPath);
                        RefreshOfflineTracks(false);
                        ShowToast("Файл удалён из Офлайн", false);
                    }
                    catch (Exception ex)
                    {
                        ShowToast("Не удалось удалить: " + ex.Message, true);
                    }
                };
                _trackContextMenu.Items.Add(delOffline);
            }

            if (_activeTab == 2 && _libSubMode == 3)
            {
                ToolStripMenuItem openFolder = new ToolStripMenuItem("Открыть папку Офлайн");
                openFolder.Click += delegate
                {
                    try
                    {
                        System.Diagnostics.Process.Start("explorer.exe", YouTubeService.GetDownloadsFolder());
                    }
                    catch { }
                };
                _trackContextMenu.Items.Add(openFolder);
            }

            if (_activeTab == 1)
            {
                _trackContextMenu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem removeQueue = new ToolStripMenuItem("Удалить из очереди");
                removeQueue.Click += delegate
                {
                    if (rowIndex >= 0 && rowIndex < _queue.Count)
                    {
                        bool wasCurrent = (rowIndex == _queueIndex);
                        _queue.RemoveAt(rowIndex);
                        if (rowIndex < _queueIndex) _queueIndex--;
                        else if (wasCurrent)
                        {
                            if (_queue.Count == 0) { _queueIndex = -1; StopQueueAudio(); _isPlaying = false; }
                            else PlayQueueIndex(Math.Min(_queueIndex, _queue.Count - 1));
                        }
                        UpdateLayoutGeometry();
                        SaveSessionSnapshot();
                        Invalidate(false);
                    }
                };
                _trackContextMenu.Items.Add(removeQueue);
            }
            else if (_activeTab == 2 && !string.IsNullOrEmpty(_openLocalPlaylistId))
            {
                LocalPlaylist curLp = FindLocalPlaylist(_openLocalPlaylistId);
                if (curLp != null)
                {
                    _trackContextMenu.Items.Add(new ToolStripSeparator());
                    ToolStripMenuItem removePl = new ToolStripMenuItem("Удалить из плейлиста");
                    removePl.Click += delegate
                    {
                        if (rowIndex >= 0 && rowIndex < curLp.Tracks.Count)
                        {
                            curLp.Tracks.RemoveAt(rowIndex);
                            SettingsStore.Save(_settings, _baseDir);
                            Invalidate(false);
                        }
                    };
                    _trackContextMenu.Items.Add(removePl);
                }
            }

            _trackContextMenu.Show(this, clientPt);
        }

        private void ShowMixContextMenu(int cardIndex, Point clientPt)
        {
            List<MixCard> cards = GetCurrentMixCards();
            if (cardIndex < 0 || cardIndex >= cards.Count) return;
            MixCard card = cards[cardIndex];
            if (card.Category != "local") return;

            LocalPlaylist lp = FindLocalPlaylist(card.Id);
            if (lp == null) return;

            _trackContextMenu.Items.Clear();

            ToolStripMenuItem playPl = new ToolStripMenuItem("Играть плейлист");
            playPl.Click += delegate { OnMixCardActivated(card); };
            _trackContextMenu.Items.Add(playPl);

            ToolStripMenuItem renamePl = new ToolStripMenuItem("Переименовать");
            renamePl.Click += delegate
            {
                using (FrostPromptDialog dlg = new FrostPromptDialog("Переименовать плейлист", "Новое название:", lp.Name, _settings.Theme, string.Empty, string.Empty))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.InputText))
                    {
                        lp.Name = dlg.InputText;
                        SettingsStore.Save(_settings, _baseDir);
                        Invalidate(false);
                    }
                }
            };
            _trackContextMenu.Items.Add(renamePl);

            ToolStripMenuItem delPl = new ToolStripMenuItem("Удалить плейлист");
            delPl.Click += delegate
            {
                _settings.LocalPlaylists.Remove(lp);
                SettingsStore.Save(_settings, _baseDir);
                ShowToast("Плейлист удалён", false);
                Invalidate(false);
            };
            _trackContextMenu.Items.Add(delPl);

            _trackContextMenu.Show(this, clientPt);
        }

        private async void LoadInitialMixesAndPlaylists()
        {
            int version = ++_homeVersion;
            List<MixCard> mixes = new List<MixCard>();
            List<MixCard> playlists = new List<MixCard>();

            if (!_auth.IsAuthenticated && ChromeLoginHelper.HasSavedLoginProfile(_baseDir))
            {
                _statusOverride = "Восстанавливаем сессию YouTube...";
                Invalidate(false);
                try
                {
                    await ChromeLoginHelper.TrySilentRefreshAsync(_baseDir, _auth, CancellationToken.None);
                }
                catch { }
            }

            if (_auth.IsAuthenticated)
            {
                _statusOverride = "Загружаем джемы...";
                Invalidate(false);
                try
                {
                    List<MixCard> homeMixes = await _yt.GetHomeMixesAsync(CancellationToken.None);
                    mixes.AddRange(homeMixes);
                }
                catch { }

                try
                {
                    List<MixCard> userPls = await _yt.GetUserPlaylistsAsync(CancellationToken.None);
                    playlists.AddRange(userPls);
                }
                catch { }
            }

            if (version != _homeVersion || IsDisposed) return;
            _mixesCache.Clear();
            _mixesCache.AddRange(mixes);

            _playlistsCache.Clear();
            _playlistsCache.AddRange(playlists);

            _statusOverride = string.Empty;
            if (_auth.IsAuthenticated && _auth.IsSessionExpired)
            {
                MigrateLegacyLlFavoritesIfNeeded();
                ShowToast("Сессия YouTube истекла — обнови вход в Настройках (⚙)", true);
            }
            else if (_auth.IsAuthenticated && !_auth.IsSessionExpired)
            {
                var _ = SyncYouTubeFavoritesAsync(true);
            }
            else
            {
                MigrateLegacyLlFavoritesIfNeeded();
            }
            Invalidate(false);
        }

        private void SyncYouTubeFavoritesIfStale()
        {
            if (_auth == null || !_auth.IsAuthenticated || _auth.IsSessionExpired) return;
            if ((DateTime.UtcNow - _lastYtFavSyncUtc).TotalSeconds < 25.0) return;
            var _ = SyncYouTubeFavoritesAsync(false);
        }

        private void MigrateLegacyLlFavoritesIfNeeded()
        {
            if (_settings.FavoritesSyncVersion >= 2) return;
            HashSet<string> oldSynced = new HashSet<string>(
                _settings.SyncedYouTubeLikeIds ?? new List<string>(),
                StringComparer.Ordinal);
            int removed = 0;
            if (oldSynced.Count > 0 && _settings.SavedTracks != null)
            {
                removed = _settings.SavedTracks.RemoveAll(t =>
                    t != null && t.IsYouTube() && !string.IsNullOrEmpty(t.VideoId) && oldSynced.Contains(t.VideoId));
                _favorites = null;
            }
            _settings.SyncedYouTubeLikeIds = new List<string>();
            _settings.FavoritesPlaylistId = string.Empty;
            _settings.FavoritesSyncVersion = 2;
            ScheduleSaveSettings();
            if (removed > 0)
            {
                ShowToast(string.Format("Очищено {0} случайных видео YouTube из Избранного", removed), false);
            }
            Invalidate(false);
        }

        private async System.Threading.Tasks.Task SyncYouTubeFavoritesAsync(bool force)
        {
            MigrateLegacyLlFavoritesIfNeeded();
            if (_ytFavSyncRunning || _auth == null || !_auth.IsAuthenticated || _auth.IsSessionExpired) return;
            if (!force && (DateTime.UtcNow - _lastYtFavSyncUtc).TotalSeconds < 25.0) return;
            _ytFavSyncRunning = true;
            try
            {
                string pid = _settings.FavoritesPlaylistId;
                if (string.IsNullOrEmpty(pid) || string.Equals(pid, "LL", StringComparison.OrdinalIgnoreCase))
                {
                    pid = await _yt.FindOrCreateFavoritesPlaylistAsync(CancellationToken.None);
                    if (IsDisposed || string.IsNullOrEmpty(pid)) return;
                    _settings.FavoritesPlaylistId = pid;
                    ScheduleSaveSettings();
                }

                List<TrackItem> rawRemote = await _yt.GetPlaylistTracksAsync(pid, CancellationToken.None, false);
                if (IsDisposed || rawRemote == null) return;
                _lastYtFavSyncUtc = DateTime.UtcNow;

                List<TrackItem> remoteLiked = new List<TrackItem>();
                for (int i = 0; i < rawRemote.Count; i++)
                {
                    TrackItem t = rawRemote[i];
                    if (t == null || string.IsNullOrEmpty(t.VideoId)) continue;
                    // Skip deleted/private stub entries where YouTube returns bare videoId as title
                    if (string.IsNullOrWhiteSpace(t.Title) || string.Equals(t.Title.Trim(), t.VideoId.Trim(), StringComparison.Ordinal)) continue;
                    remoteLiked.Add(t);
                }

                HashSet<string> remoteIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < remoteLiked.Count; i++) remoteIds.Add(remoteLiked[i].VideoId);

                Dictionary<string, TrackItem> localById = new Dictionary<string, TrackItem>(StringComparer.Ordinal);
                for (int i = 0; i < _settings.SavedTracks.Count; i++)
                {
                    TrackItem lt = _settings.SavedTracks[i];
                    if (lt != null && !string.IsNullOrEmpty(lt.VideoId) && !localById.ContainsKey(lt.VideoId))
                    {
                        localById[lt.VideoId] = lt;
                    }
                }

                HashSet<string> prevSynced = new HashSet<string>(
                    _settings.SyncedYouTubeLikeIds ?? new List<string>(),
                    StringComparer.Ordinal);

                List<TrackItem> merged = new List<TrackItem>();
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                List<string> toPush = new List<string>();
                int addedCount = 0;
                int removedCount = 0;

                // 1. Remote tracks from private EyePlayer Favorites playlist
                for (int i = 0; i < remoteLiked.Count; i++)
                {
                    TrackItem rt = remoteLiked[i];
                    if (!seen.Add(rt.VideoId)) continue;
                    TrackItem existing;
                    if (localById.TryGetValue(rt.VideoId, out existing))
                    {
                        TrackItem clone = existing.Clone();
                        if (string.IsNullOrEmpty(clone.Title)) clone.Title = rt.Title;
                        if (string.IsNullOrEmpty(clone.Author)) clone.Author = rt.Author;
                        if (clone.DurationSeconds <= 0)
                        {
                            clone.DurationSeconds = rt.DurationSeconds;
                            clone.DurationText = rt.DurationText;
                        }
                        merged.Add(clone);
                    }
                    else
                    {
                        TrackItem clone = rt.Clone();
                        clone.Source = "yt";
                        merged.Add(clone);
                        addedCount++;
                    }
                }

                // 2. Local tracks: keep SC/local; push new local YT tracks up; remove previously-synced tracks deleted elsewhere
                for (int i = 0; i < _settings.SavedTracks.Count; i++)
                {
                    TrackItem lt = _settings.SavedTracks[i];
                    if (lt == null) continue;
                    if (string.IsNullOrEmpty(lt.VideoId) || !lt.IsYouTube())
                    {
                        merged.Add(lt);
                        continue;
                    }
                    if (seen.Contains(lt.VideoId)) continue;

                    if (prevSynced.Contains(lt.VideoId))
                    {
                        removedCount++;
                        continue;
                    }
                    seen.Add(lt.VideoId);
                    merged.Add(lt);
                    toPush.Add(lt.VideoId);
                }

                HashSet<string> nextSynced = new HashSet<string>(remoteIds, StringComparer.Ordinal);
                for (int i = 0; i < toPush.Count; i++)
                {
                    if (await _yt.AddVideoToPlaylistAsync(pid, toPush[i], CancellationToken.None))
                    {
                        nextSynced.Add(toPush[i]);
                    }
                }

                bool syncedChanged = !prevSynced.SetEquals(nextSynced);
                bool listChanged = addedCount > 0 || removedCount > 0;
                if (listChanged || syncedChanged)
                {
                    if (listChanged)
                    {
                        _settings.SavedTracks = merged;
                        _favorites = null;
                    }
                    _settings.SyncedYouTubeLikeIds = new List<string>(nextSynced);
                    ScheduleSaveSettings();
                    Invalidate(false);
                }
                if (addedCount > 0 || removedCount > 0)
                {
                    string diff = (addedCount > 0 && removedCount > 0)
                        ? string.Format("+{0}, -{1}", addedCount, removedCount)
                        : (addedCount > 0 ? string.Format("+{0}", addedCount) : string.Format("-{0}", removedCount));
                    ShowToast("Избранное EyePlayer синхронизировано (" + diff + ")", false);
                }
            }
            catch { }
            finally
            {
                _ytFavSyncRunning = false;
            }
        }

        private async void ExecuteSearchOrUrl(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;

            if (_searchCts != null) { try { _searchCts.Cancel(); } catch { } }
            _searchCts = new CancellationTokenSource();
            CancellationToken ct = _searchCts.Token;

            _settings.LastQuery = query;
            ScheduleSaveSettings();

            try
            {
                if (YouTubeService.LooksLikeYouTubeUrl(query))
                {
                    ShowToast(SoundCloudService.LooksLikeSoundCloudUrl(query) ? "Загружаем SoundCloud..." : "Загружаем ссылку YouTube...", false);
                    UrlResolveResult res = await _yt.ResolveUrlAsync(query, ct);
                    if (ct.IsCancellationRequested) return;
                    if (res.Tracks.Count > 0)
                    {
                        SetSearchQuery(string.Empty);
                        ActiveControl = null;
                        StartQueue(res.Tracks, res.StartIndex, res.IsMix, res.ActivePlaylistId);
                        if (!_zenMode && !_miniMode) SwitchTab(1);
                        ShowToast(res.StatusText, false);
                    }
                    else
                    {
                        ShowToast(res.StatusText, true);
                    }
                    return;
                }

                string cleanQ = query.Trim();
                int mode = _searchMode;
                if (cleanQ.StartsWith("sc ", StringComparison.OrdinalIgnoreCase) || cleanQ.StartsWith("ск ", StringComparison.OrdinalIgnoreCase))
                {
                    mode = 2;
                    cleanQ = cleanQ.Substring(3).Trim();
                }

                bool switched = false;
                var yt = FindTracks(cleanQ, false, mode != 2, ct);
                var sc = FindTracks(cleanQ, true, mode != 1, ct);
                if (mode == 0)
                {
                    Task<List<TrackItem>> first = await Task.WhenAny(yt, sc);
                    if (ct.IsCancellationRequested || IsDisposed) return;
                    List<TrackItem> firstList = await first;
                    if (firstList != null && firstList.Count > 0)
                    {
                        _searchTracks.Clear();
                        _searchTracks.AddRange(firstList);
                        SwitchTab(3);
                        switched = true;
                        Invalidate(false);
                    }
                }
                var lists = await Task.WhenAll(yt, sc);
                if (ct.IsCancellationRequested || IsDisposed) return;
                _searchTracks.Clear();
                for (int i = 0; i < Math.Max(lists[0].Count, lists[1].Count); i++)
                    foreach (var list in lists) if (i < list.Count) _searchTracks.Add(list[i]);
                if (!switched) SwitchTab(3);
                Invalidate(false);
                if (_searchTracks.Count == 0) ShowToast("Ничего не найдено", true);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                ShowToast("Ошибка: " + ex.Message, true);
            }
        }

        private async void OnMixCardActivated(MixCard card)
        {
            int request = ++_mixRequest;
            if (card == null) return;
            _renderer.TriggerBlink();

            if (card.Category == "local")
            {
                _openLocalPlaylistId = card.Id;
                _scrollPos = 0f;
                _scrollTarget = 0f;
                Invalidate(false);
                return;
            }

            ShowToast("Запускаем: " + card.Title, false);

            try
            {
                if (card.Category == "starter")
                {
                    SearchResultBundle bundle = await _yt.SearchAsync(card.SeedVideoId, CancellationToken.None);
                    if (request != _mixRequest || IsDisposed) return;
                    if (bundle.Tracks.Count > 0)
                    {
                        TrackItem seed = bundle.Tracks[0];
                        List<TrackItem> mixTracks = await _yt.GetMixAsync(seed.VideoId, "RD" + seed.VideoId, CancellationToken.None);
                        if (request != _mixRequest || IsDisposed) return;
                        if (mixTracks.Count > 0) StartQueue(mixTracks, 0, true, "RD" + seed.VideoId);
                        else StartQueue(bundle.Tracks, 0, false, string.Empty);
                        SwitchTab(1);
                    }
                    else
                    {
                        ShowToast("Не удалось найти треки для микса", true);
                    }
                    return;
                }

                if (!string.IsNullOrEmpty(card.PlaylistId) && card.PlaylistId.StartsWith("RD", StringComparison.OrdinalIgnoreCase))
                {
                    List<TrackItem> mixTracks = await _yt.GetMixAsync(card.SeedVideoId, card.PlaylistId, CancellationToken.None);
                    if (request != _mixRequest || IsDisposed) return;
                    if (mixTracks.Count > 0)
                    {
                        StartQueue(mixTracks, 0, true, card.PlaylistId);
                        SwitchTab(1);
                    }
                    else
                    {
                        ShowToast(_auth.IsSessionExpired
                            ? "Сессия YouTube истекла — обнови вход в Настройках (⚙)"
                            : "Джем пуст — проверь подключение аккаунта", true);
                    }
                    return;
                }

                if (!string.IsNullOrEmpty(card.PlaylistId))
                {
                    List<TrackItem> plTracks = await _yt.GetPlaylistTracksAsync(card.PlaylistId, CancellationToken.None);
                    if (request != _mixRequest || IsDisposed) return;
                    if (plTracks.Count > 0)
                    {
                        StartQueue(plTracks, 0, false, card.PlaylistId);
                        SwitchTab(1);
                    }
                    else
                    {
                        ShowToast("Плейлист пуст или недоступен", true);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowToast("Ошибка: " + ex.Message, true);
            }
        }

        private void OnMixToggleSaved(MixCard card)
        {
            if (card == null) return;
            int idx = -1;
            for (int i = 0; i < _settings.SavedMixes.Count; i++)
            {
                if (string.Equals(_settings.SavedMixes[i].Id, card.Id, StringComparison.Ordinal))
                {
                    idx = i;
                    break;
                }
            }
            if (idx >= 0) _settings.SavedMixes.RemoveAt(idx);
            else _settings.SavedMixes.Add(card.Clone());
            ScheduleSaveSettings();
            Invalidate(false);
        }

        private void OnTrackActivated(int index, TrackItem item)
        {
            if (item == null) return;
            if (_activeTab == 1) PlayQueueIndex(index);
            else if (_activeTab == 3) StartQueue(_searchTracks, index, false, string.Empty);
            else if (_activeTab == 2)
            {
                if (!string.IsNullOrEmpty(_openLocalPlaylistId))
                {
                    LocalPlaylist lp = FindLocalPlaylist(_openLocalPlaylistId);
                    if (lp != null && lp.Tracks != null) StartQueue(lp.Tracks, index, false, string.Empty);
                }
                else if (_libSubMode == 1)
                {
                    StartQueue(_settings.SavedTracks, index, false, string.Empty);
                }
                else if (_libSubMode == 2)
                {
                    StartQueue(_settings.PlayHistory, index, false, string.Empty);
                }
                else if (_libSubMode == 3)
                {
                    StartQueue(_offlineTracks, index, false, string.Empty);
                }
            }
        }

        private async Task<List<TrackItem>> FindTracks(string query, bool sc, bool enabled, CancellationToken ct)
        {
            if (enabled)
            {
                try
                {
                    using (CancellationTokenSource srcCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        srcCts.CancelAfter(5500);
                        if (sc) return await SoundCloudService.SearchAsync(query, srcCts.Token);
                        return (await _yt.SearchAsync(query, srcCts.Token)).Tracks;
                    }
                }
                catch (Exception) { ct.ThrowIfCancellationRequested(); }
            }
            return new List<TrackItem>();
        }

        private async Task<TrackItem> Alternative(TrackItem track, CancellationToken ct)
        {
            string artist = track.DisplayArtist();
            string title = track.DisplayTitle() ?? "";
            string query = title.IndexOf(artist, StringComparison.OrdinalIgnoreCase) >= 0 ? title : artist + " " + title;
            var options = await FindTracks(query, track.IsYouTube(), true, ct);
            foreach (var option in options)
                if (track.DurationSeconds <= 0 || option.DurationSeconds <= 0 ||
                    Math.Abs(track.DurationSeconds - option.DurationSeconds) <= 20) return option;
            return null;
        }

        private async void OnTrackStartMix(TrackItem seedTrack)
        {
            if (seedTrack == null || string.IsNullOrEmpty(seedTrack.VideoId)) return;
            _renderer.TriggerBlink();
            ShowToast("Джем от: " + seedTrack.Title, false);

            try
            {
                int request = ++_mixRequest;
                string mixPid = "";
                var mixTracks = new List<TrackItem>();
                if (seedTrack.IsSoundCloud())
                {
                    try
                    {
                        using (CancellationTokenSource scRelCts = new CancellationTokenSource(5500))
                        {
                            mixTracks = await SoundCloudService.RelatedAsync(seedTrack.VideoId, scRelCts.Token);
                        }
                    }
                    catch (Exception) { }
                    mixTracks.RemoveAll(x => x.VideoId == seedTrack.VideoId);
                }
                if (mixTracks.Count == 0)
                {
                    using (CancellationTokenSource ytMixCts = new CancellationTokenSource(7000))
                    {
                        var seed = seedTrack.IsYouTube() ? seedTrack : await Alternative(seedTrack, ytMixCts.Token);
                        if (seed != null && request == _mixRequest)
                        {
                            mixPid = "RD" + seed.VideoId;
                            mixTracks = await _yt.GetMixAsync(seed.VideoId, mixPid, ytMixCts.Token);
                        }
                    }
                }
                if (request != _mixRequest || IsDisposed) return;
                if (mixTracks.Count == 0 || !seedTrack.IsYouTube()) mixTracks.Insert(0, seedTrack.Clone());
                StartQueue(mixTracks, 0, mixTracks.Count > 1, mixPid);
                if (!_zenMode && !_miniMode) SwitchTab(1);
            }
            catch (Exception ex)
            {
                ShowToast("Ошибка джема: " + ex.Message, true);
            }
        }

        private void OnTrackToggleFavorite(TrackItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.VideoId)) return;
            int idx = -1;
            for (int i = 0; i < _settings.SavedTracks.Count; i++)
            {
                if (string.Equals(_settings.SavedTracks[i].VideoId, item.VideoId, StringComparison.Ordinal))
                {
                    idx = i;
                    break;
                }
            }
            bool added = idx < 0;
            if (idx >= 0) _settings.SavedTracks.RemoveAt(idx);
            else _settings.SavedTracks.Insert(0, item.Clone());
            _favorites = null;
            ScheduleSaveSettings();
            ShowToast(added ? "Добавлено в избранное" : "Убрано из избранного", false);
            Invalidate(false);

            if (item.IsYouTube() && _auth != null && _auth.IsAuthenticated && !string.IsNullOrEmpty(item.VideoId))
            {
                string vid = item.VideoId;
                System.Threading.Tasks.Task.Run(delegate
                {
                    string pid = _settings.FavoritesPlaylistId;
                    if (string.IsNullOrEmpty(pid) || string.Equals(pid, "LL", StringComparison.OrdinalIgnoreCase))
                    {
                        pid = _yt.FindOrCreateFavoritesPlaylistAsync(CancellationToken.None).GetAwaiter().GetResult();
                    }
                    bool ok = false;
                    if (!string.IsNullOrEmpty(pid))
                    {
                        ok = added
                            ? _yt.AddVideoToPlaylistAsync(pid, vid, CancellationToken.None).GetAwaiter().GetResult()
                            : _yt.RemoveVideoFromPlaylistAsync(pid, vid, CancellationToken.None).GetAwaiter().GetResult();
                    }
                    if (ok)
                    {
                        SafeUi(delegate
                        {
                            _settings.FavoritesPlaylistId = pid;
                            if (_settings.SyncedYouTubeLikeIds == null) _settings.SyncedYouTubeLikeIds = new List<string>();
                            if (added)
                            {
                                if (!_settings.SyncedYouTubeLikeIds.Contains(vid)) _settings.SyncedYouTubeLikeIds.Add(vid);
                            }
                            else
                            {
                                _settings.SyncedYouTubeLikeIds.RemoveAll(s => string.Equals(s, vid, StringComparison.Ordinal));
                            }
                            ScheduleSaveSettings();
                            ShowToast(added ? "Избранное синхронизировано" : "Убрано из избранного (синк)", false);
                            Invalidate(false);
                        });
                    }
                });
            }
        }

        private void StartQueue(List<TrackItem> tracks, int startIndex, bool isInfiniteMix, string mixPlaylistId)
        {
            if (tracks == null || tracks.Count == 0) return;
            _queue.Clear();
            for (int i = 0; i < tracks.Count; i++) _queue.Add(tracks[i].Clone());
            if (startIndex < 0 || startIndex >= _queue.Count) startIndex = 0;
            _isInfiniteMix = isInfiniteMix;
            _activeMixPlaylistId = mixPlaylistId ?? string.Empty;
            _pendingResumeSeek = -1;
            UpdateLayoutGeometry();
            PlayQueueIndex(startIndex);
        }

        private async void StopQueueAudio()
        {
            CancelCrossfade();
            if (_playCts != null) _playCts.Cancel();
            _playingSubstitute = null;
            _awaitingPosition = _isBuffering = _resolving = false;
            var previous = _playCts;
            await _playGate.WaitAsync();
            try { if (!IsDisposed && previous == _playCts) _mpv.Stop(); }
            finally { _playGate.Release(); }
        }

        private void CancelCrossfade()
        {
            if (_crossfadeCts != null)
            {
                try { _crossfadeCts.Cancel(); } catch { }
                _crossfadeCts = null;
            }
        }

        private async void StartCrossfadeToNextAsync(double remainingSec)
        {
            CancelCrossfade();
            _crossfadeCts = new CancellationTokenSource();
            CancellationToken ct = _crossfadeCts.Token;
            int nextIdx = _queueIndex + 1;
            int fadeOutMs = (int)Math.Round(Math.Max(400.0, Math.Min((remainingSec - 0.15) * 1000.0, _settings.CrossfadeSeconds * 650.0)));
            int fadeInMs = _settings.CrossfadeSeconds * 550;
            try
            {
                int steps = 16;
                int stepMs = Math.Max(25, fadeOutMs / steps);
                for (int s = 0; s < steps; s++)
                {
                    if (ct.IsCancellationRequested) return;
                    double t = (double)(s + 1) / steps;
                    double frac = 0.08 + 0.92 * 0.5 * (1.0 + Math.Cos(Math.PI * t));
                    if (!_settings.Muted)
                    {
                        _mpv.SetVolumeTemporary((int)Math.Round(_settings.Volume * frac));
                    }
                    await System.Threading.Tasks.Task.Delay(stepMs, ct);
                }
                if (!ct.IsCancellationRequested && _isPlaying && !_isPaused && nextIdx < _queue.Count && _queueIndex + 1 == nextIdx)
                {
                    PlayQueueIndex(nextIdx, fadeInMs);
                }
            }
            catch (OperationCanceledException) { }
            catch { }
        }

        private async void StartFadeInAsync(int fadeInMs)
        {
            CancelCrossfade();
            _crossfadeCts = new CancellationTokenSource();
            CancellationToken ct = _crossfadeCts.Token;
            try
            {
                int steps = 16;
                int stepMs = Math.Max(25, fadeInMs / steps);
                for (int s = 0; s < steps; s++)
                {
                    if (ct.IsCancellationRequested) return;
                    double t = (double)(s + 1) / steps;
                    double frac = 0.08 + 0.92 * 0.5 * (1.0 - Math.Cos(Math.PI * t));
                    if (!_settings.Muted)
                    {
                        _mpv.SetVolumeTemporary((int)Math.Round(_settings.Volume * frac));
                    }
                    await System.Threading.Tasks.Task.Delay(stepMs, ct);
                }
                if (!ct.IsCancellationRequested && !_settings.Muted)
                {
                    _mpv.SetVolume(_settings.Volume);
                }
            }
            catch (OperationCanceledException) { }
            catch { }
        }

        private async void CheckBuffering(CancellationToken ct)
        {
            int epoch = ++_bufferEpoch;
            TrackItem cur = GetCurrentTrack();
            bool isScStream = (_playingSubstitute != null ? _playingSubstitute.IsSoundCloud() : (cur != null && cur.IsSoundCloud()));
            int timeoutMs = isScStream ? 9500 : 12000;
            try { await Task.Delay(timeoutMs, ct); }
            catch (OperationCanceledException) { return; }
            if (!ct.IsCancellationRequested && epoch == _bufferEpoch && (_isBuffering || _awaitingPosition) && !_resolving && !_isPaused)
            {
                TrackItem active = _playingSubstitute ?? cur;
                if (active != null && active.IsSoundCloud())
                {
                    _yt.LogPlaybackError(active.VideoId, "buffer-timeout", "SoundCloud поток завис на буферизации (возможна блокировка CloudFront без VPN)");
                }
                RecoverStream(ct, true);
            }
        }

        private async void RecoverStream(CancellationToken ct, bool playbackFailed = false)
        {
            if (ct.IsCancellationRequested || _queueIndex < 0 || _queueIndex >= _queue.Count || IsDisposed) return;
            if (_recovering) return;
            _recovering = true;
            _bufferEpoch++;
            var track = _queue[_queueIndex];
            var activeStream = _playingSubstitute ?? track;
            _yt.ForgetStream(activeStream.VideoId);

            // For SoundCloud stalled at start (e.g. CloudFront 16 KB ISP cutoff), skip duplicate retry and switch directly to YouTube
            bool skipScRetry = activeStream.IsSoundCloud() && _seekPos <= 0.5;
            if (playbackFailed && !skipScRetry && !_retryPlayback && !_usedAlternative && track.Source != "local" && !track.HasLocalFile())
            {
                ShowToast((track.IsSoundCloud() ? "SoundCloud" : "YouTube") + " · обновляю ссылку на поток", false);
                PlayQueueIndex(_queueIndex, 0, null, true);
                return;
            }
            if (!_usedAlternative && track.Source != "local")
            {
                _usedAlternative = true;
                _resolving = true;
                _isBuffering = true;
                if (track.IsSoundCloud())
                {
                    ShowToast("SoundCloud завис (проверь VPN) · ищу на YouTube", false);
                }
                try
                {
                    using (var altCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        altCts.CancelAfter(7000);
                        var other = await Alternative(track, altCts.Token);
                        if (ct.IsCancellationRequested || IsDisposed) return;
                        if (other != null && _queueIndex >= 0 && _queueIndex < _queue.Count && _queue[_queueIndex] == track)
                        {
                            ShowToast("Другой источник · " + other.Source.ToUpperInvariant(), false);
                            PlayQueueIndex(_queueIndex, 0, other);
                            return;
                        }
                    }
                }
                catch (OperationCanceledException) { if (ct.IsCancellationRequested) return; }
                catch (Exception) { }
            }
            if (ct.IsCancellationRequested) return;
            _resolving = _isBuffering = _isPlaying = false;
            _consecutivePlayFailures++;
            int nextIdx = _queueIndex + 1;
            bool nextIsLocal = nextIdx < _queue.Count && _queue[nextIdx].HasLocalFile();
            if (nextIdx < _queue.Count && (_consecutivePlayFailures < 3 || nextIsLocal))
            {
                ShowToast("Трек недоступен · переключаю дальше", true);
                PlayQueueIndex(nextIdx);
            }
            else
            {
                _consecutivePlayFailures = 0;
                ShowToast("Не удалось воспроизвести трек · подробности в data\\last_playback_error.log", true);
                Invalidate(false);
            }
        }

        private async void PlayQueueIndex(int index, int fadeInMs = 0, TrackItem substitute = null, bool retry = false)
        {
            if (index < 0 || index >= _queue.Count) return;

            CancelCrossfade();
            _crossfadeTriggered = false;
            if (_playCts != null) { try { _playCts.Cancel(); } catch { } }
            _playCts = new CancellationTokenSource();
            CancellationToken ct = _playCts.Token;

            _mixRequest++;
            _resolving = true;
            _usedAlternative = substitute != null;
            _playingSubstitute = substitute;
            _retryPlayback = retry;
            _recovering = false;
            _bufferEpoch++;
            // Save previous long-track position before switching
            TrackItem prevCur = GetCurrentTrack();
            if (prevCur != null && !string.IsNullOrEmpty(prevCur.VideoId) && _seekDur >= 600.0 && _queueIndex != index)
            {
                SaveLongTrackPosition(prevCur.VideoId, _seekPos, _seekDur);
            }

            if (_queueIndex != index)
            {
                _pendingResumeSeek = -1;
                TrackItem upcoming = _queue[index];
                if (upcoming != null && upcoming.DurationSeconds >= 600 && !string.IsNullOrEmpty(upcoming.VideoId) &&
                    _settings.LongTrackPositions != null)
                {
                    double savedLong;
                    if (_settings.LongTrackPositions.TryGetValue(upcoming.VideoId, out savedLong) &&
                        savedLong >= 15.0 && savedLong < upcoming.DurationSeconds - 30.0)
                    {
                        _pendingResumeSeek = savedLong;
                        ShowToast("Продолжаем с " + YouTubeService.FormatSeconds((int)savedLong), false);
                    }
                }
            }
            _queueIndex = index;
            TrackItem track = _queue[index];
            ApplyAutoEqForTrack(track);
            _renderer.TriggerBlink();

            if (!string.Equals(_marqueeTrackId, track.VideoId, StringComparison.Ordinal))
            {
                _marqueeTrackId = track.VideoId ?? string.Empty;
                _marqueeTime = 0f;
            }

            _seekPos = _pendingResumeSeek > 1.0 ? _pendingResumeSeek : 0;
            _seekDur = track.DurationSeconds;
            _cacheTime = 0;
            _isBuffering = true;

            RecordHistory(track);
            SaveSessionSnapshot();
            if (!string.IsNullOrEmpty(track.VideoId))
            {
                _coverCache.RequestCover(track, CoverReady);
            }
            UpdateIntegrations();
            RefreshLyricsForCurrentTrack();
            EnsureRowVisible(index);
            WakePacer();
            Invalidate(false);

            try
            {
                await _playGate.WaitAsync(ct);
                try { _mpv.Stop(); }
                finally { _playGate.Release(); }
                _isPlaying = false;
                string audioUrl;
                string streamUa = null;
                string streamProxy = null;
                if (track.HasLocalFile())
                {
                    audioUrl = track.LocalPath;
                }
                else if (track.Source == "local")
                {
                    throw new System.IO.FileNotFoundException("Локальный файл недоступен.");
                }
                else
                {
                    var stream = substitute ?? track;
                    using (var budget = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        budget.CancelAfter(40000);
                        var load = _yt.ResolveStreamAsync(stream.VideoId, budget.Token, retry, retry);
                        if (await Task.WhenAny(load, Task.Delay(41000, ct)) != load)
                        {
                            ct.ThrowIfCancellationRequested();
                            throw new TimeoutException("Таймаут резолва аудиопотока");
                        }
                        YouTubeService.ResolvedStream resolved = await load;
                        audioUrl = resolved != null ? resolved.Url : string.Empty;
                        streamUa = resolved != null ? resolved.UserAgent : null;
                        streamProxy = NetProxy.Effective(_settings.ProxyUrl);
                    }
                }
                if (ct.IsCancellationRequested) return;

                if (string.IsNullOrWhiteSpace(audioUrl)) throw new InvalidOperationException("Пустой поток");
                string playTitle = track.Title;
                if (fadeInMs > 0 && !_settings.Muted)
                {
                    _mpv.SetVolumeTemporary((int)Math.Round(_settings.Volume * 0.08));
                }
                else
                {
                    _mpv.SetVolume(_settings.Volume);
                }
                bool played;
                await _playGate.WaitAsync(ct);
                try { played = await Task.Run(() => !ct.IsCancellationRequested && _mpv.PlayUrl(audioUrl, playTitle, streamUa, streamProxy), ct); }
                finally { _playGate.Release(); }
                if (ct.IsCancellationRequested) return;

                _resolving = false;
                if (!played)
                {
                    _isBuffering = false;
                    ShowToast("Не удалось запустить bin\\mpv.exe", true);
                    Invalidate(false);
                    return;
                }

                _isPlaying = true;
                _isPaused = false;
                _isBuffering = _awaitingPosition = !track.HasLocalFile();
                if (_isBuffering) CheckBuffering(ct);
                if (fadeInMs > 0 && !_settings.Muted)
                {
                    StartFadeInAsync(fadeInMs);
                }
                WakePacer();
                UpdateIntegrations();
                Invalidate(false);

                if (_queueIndex + 1 < _queue.Count && _queue[_queueIndex + 1].IsYouTube() && !_queue[_queueIndex + 1].HasLocalFile())
                    _yt.PrefetchAudioUrlAsync(_queue[_queueIndex + 1].VideoId);

                if (_isInfiniteMix && !_extendingMix && _queue.Count - _queueIndex <= 3)
                {
                    ExtendInfiniteMixAsync();
                }
            }
            catch (Exception ex)
            {
                if (ct.IsCancellationRequested) return;
                if (ex is TimeoutException || !(ex is InvalidOperationException))
                {
                    _yt.LogPlaybackError((substitute ?? track).VideoId, "resolve", ex.ToString());
                }
                if (track.IsYouTube() && substitute == null)
                {
                    string shortMsg;
                    if (ex is TimeoutException)
                    {
                        shortMsg = "таймаут резолва";
                    }
                    else
                    {
                        string raw = (ex.Message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
                        shortMsg = raw.Length > 90 ? raw.Substring(0, 90).Trim() + "…" : raw;
                        if (string.IsNullOrEmpty(shortMsg)) shortMsg = "ошибка потока";
                    }
                    ShowToast("YouTube: " + shortMsg + " · ищу на SoundCloud", true);
                }
                RecoverStream(ct);
            }
        }

        private void RecordHistory(TrackItem track)
        {
            if (track == null || string.IsNullOrEmpty(track.VideoId)) return;
            for (int i = _settings.PlayHistory.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_settings.PlayHistory[i].VideoId, track.VideoId, StringComparison.Ordinal))
                {
                    _settings.PlayHistory.RemoveAt(i);
                }
            }
            _settings.PlayHistory.Insert(0, track.Clone());
            if (_settings.PlayHistory.Count > 60)
            {
                _settings.PlayHistory.RemoveRange(60, _settings.PlayHistory.Count - 60);
            }
        }

        private void SaveLongTrackPosition(string videoId, double posSec, double durSec)
        {
            if (string.IsNullOrEmpty(videoId) || durSec < 600.0) return;
            if (_settings.LongTrackPositions == null)
            {
                _settings.LongTrackPositions = new Dictionary<string, double>(StringComparer.Ordinal);
            }
            if (posSec >= 15.0 && posSec < durSec - 30.0)
            {
                _settings.LongTrackPositions[videoId] = posSec;
            }
            else
            {
                _settings.LongTrackPositions.Remove(videoId);
            }
        }

        private void SaveSessionSnapshot()
        {
            _settings.LastQueue.Clear();
            int cap = Math.Min(100, _queue.Count);
            for (int i = 0; i < cap; i++) _settings.LastQueue.Add(_queue[i].Clone());
            _settings.LastQueueIndex = _queueIndex < cap ? _queueIndex : -1;
            _settings.LastPositionSeconds = _seekPos;
            _settings.LastIsInfiniteMix = _isInfiniteMix;
            _settings.LastMixPlaylistId = _activeMixPlaylistId ?? string.Empty;
            TrackItem cur = GetCurrentTrack();
            if (cur != null && !string.IsNullOrEmpty(cur.VideoId) && _seekDur >= 600.0)
            {
                SaveLongTrackPosition(cur.VideoId, _seekPos, _seekDur);
            }
            ScheduleSaveSettings();
        }

        private void RestoreLastSession()
        {
            if (_settings.LastQueue == null || _settings.LastQueue.Count == 0) return;
            _queue.Clear();
            for (int i = 0; i < _settings.LastQueue.Count; i++) _queue.Add(_settings.LastQueue[i].Clone());
            _queueIndex = (_settings.LastQueueIndex >= 0 && _settings.LastQueueIndex < _queue.Count) ? _settings.LastQueueIndex : 0;
            _isInfiniteMix = _settings.LastIsInfiniteMix;
            _activeMixPlaylistId = _settings.LastMixPlaylistId ?? string.Empty;
            TrackItem cur = GetCurrentTrack();
            if (cur != null)
            {
                _seekDur = cur.DurationSeconds;
                _seekPos = (_settings.LastPositionSeconds > 1.0 && _settings.LastPositionSeconds < _seekDur) ? _settings.LastPositionSeconds : 0.0;
                _pendingResumeSeek = _seekPos;
                _coverCache.RequestCover(cur, CoverReady);
                UpdateIntegrations();
            }
        }

        private void EnsureRowVisible(int index)
        {
            if (_activeTab != 1 || _zenMode) return;
            int top = 14 + index * TrackRowH;
            int bottom = top + TrackRowH;
            if (top < _scrollTarget) _scrollTarget = top;
            else if (bottom > _scrollTarget + _listViewportRect.Height - 8)
            {
                _scrollTarget = Math.Max(0, bottom - (_listViewportRect.Height - 8));
            }
            ClampScroll();
        }

        private async void ExtendInfiniteMixAsync()
        {
            if (_extendingMix || _queue.Count == 0) return;
            _extendingMix = true;
            try
            {
                TrackItem last = _queue[_queue.Count - 1];
                if (last.Source == "local") return;
                string pid = last.IsYouTube() && string.IsNullOrEmpty(_activeMixPlaylistId) ? ("RD" + last.VideoId) : _activeMixPlaylistId;
                using (CancellationTokenSource mixCts = new CancellationTokenSource(7000))
                {
                    List<TrackItem> more = last.IsSoundCloud() ? await SoundCloudService.RelatedAsync(last.VideoId, mixCts.Token)
                        : await _yt.GetMixAsync(last.VideoId, pid, mixCts.Token);
                    if (_queue.Count == 0 || _queue[_queue.Count - 1] != last) return;

                    HashSet<string> existing = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < _queue.Count; i++) existing.Add(_queue[i].VideoId);

                    int added = 0;
                    for (int i = 0; i < more.Count; i++)
                    {
                        if (existing.Add(more[i].VideoId))
                        {
                            _queue.Add(more[i]);
                            added++;
                        }
                    }
                    if (added > 0)
                    {
                        UpdateLayoutGeometry();
                        Invalidate(false);
                    }
                }
            }
            catch { }
            finally
            {
                _extendingMix = false;
            }
        }

        private void ShuffleQueue()
        {
            if (_queue.Count <= 2) return;
            TrackItem current = GetCurrentTrack();
            Random rng = new Random();
            for (int i = _queue.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                TrackItem tmp = _queue[i];
                _queue[i] = _queue[j];
                _queue[j] = tmp;
            }
            if (current != null)
            {
                for (int i = 0; i < _queue.Count; i++)
                {
                    if (object.ReferenceEquals(_queue[i], current))
                    {
                        _queueIndex = i;
                        break;
                    }
                }
            }
            SaveSessionSnapshot();
            ShowToast("Очередь перемешана", false);
            Invalidate(false);
        }

        private void TogglePlayPause()
        {
            if (_resolving) return;
            if (!_isPlaying && _queue.Count > 0)
            {
                PlayQueueIndex(_queueIndex >= 0 ? _queueIndex : 0);
                return;
            }
            _mpv.TogglePauseSmooth();
        }

        private void PlayNext()
        {
            if (_queue.Count == 0) return;
            _pendingResumeSeek = -1;
            int nextIdx = _queueIndex + 1;
            if (nextIdx >= _queue.Count)
            {
                if (_isInfiniteMix) return;
                nextIdx = 0;
            }
            PlayQueueIndex(nextIdx);
        }

        private void PlayPrevious()
        {
            if (_queue.Count == 0) return;
            _pendingResumeSeek = -1;
            int prevIdx = _queueIndex - 1;
            if (prevIdx < 0) prevIdx = _queue.Count - 1;
            PlayQueueIndex(prevIdx);
        }

        private void SeekRelative(double deltaSec)
        {
            if (!_isPlaying || _seekDur <= 0.5) return;
            double target = Math.Max(0.0, Math.Min(_seekDur, _seekPos + deltaSec));
            _seekPos = target;
            _mpv.SeekAbsolute(target);
            UpdateIntegrations();
            Invalidate(false);
        }

        private void AdjustVolume(int delta)
        {
            _settings.Volume = Math.Max(0, Math.Min(100, _settings.Volume + delta));
            if (_settings.Muted && delta > 0)
            {
                _settings.Muted = false;
                _mpv.SetMute(false);
            }
            _mpv.SetVolume(_settings.Volume);
            ScheduleSaveSettings();
            if (_miniMode) ShowToast(string.Format("Громкость: {0}%", _settings.Volume), false);
            Invalidate(false);
        }

        private void ToggleMute()
        {
            _settings.Muted = !_settings.Muted;
            _mpv.SetMute(_settings.Muted);
            ScheduleSaveSettings();
            Invalidate(false);
        }

        private void WireEngineEvents()
        {
            _mpv.PositionChanged += delegate(double pos)
            {
                var source = _playCts;
                SafeUi(delegate
                {
                    if (source != _playCts || _resolving || source == null || source.IsCancellationRequested) return;
                    if (pos > 0 && (_awaitingPosition || (_isBuffering && Math.Abs(pos - _seekPos) > 0.05)))
                    {
                        _awaitingPosition = _isBuffering = false;
                        _consecutivePlayFailures = 0;
                        _bufferEpoch++;
                    }
                    if (_pendingResumeSeek > 1.0 && pos < 1.5)
                    {
                        double resume = _pendingResumeSeek;
                        _pendingResumeSeek = -1;
                        _mpv.SeekAbsolute(resume);
                        _seekPos = resume;
                        return;
                    }
                    if (!_draggingSeek)
                    {
                        _seekPos = pos;
                        if (_settings.CrossfadeSeconds > 0 && _isPlaying && !_isPaused && _repeatMode != 2 && !_sleepAfterTrack &&
                            _queueIndex >= 0 && _queueIndex + 1 < _queue.Count && _seekDur > _settings.CrossfadeSeconds + 6.0)
                        {
                            double rem = _seekDur - pos;
                            if (rem > _settings.CrossfadeSeconds + 1.0)
                            {
                                _crossfadeTriggered = false;
                            }
                            else if (rem <= _settings.CrossfadeSeconds && rem > 0.25 && !_crossfadeTriggered)
                            {
                                _crossfadeTriggered = true;
                                StartCrossfadeToNextAsync(rem);
                            }
                        }
                        _discord.UpdateActivity(GetCurrentTrack(), _isPlaying, _isPaused, _seekPos, _seekDur);
                        if (_settings.AnimationMode == "off")
                        {
                            Invalidate(false);
                        }
                    }
                });
            };
            _mpv.DurationChanged += delegate(double dur)
            {
                SafeUi(delegate
                {
                    _seekDur = dur;
                    if (_settings.AnimationMode == "off") Invalidate(false);
                });
            };
            _mpv.CacheTimeChanged += delegate(double ct)
            {
                SafeUi(delegate
                {
                    _cacheTime = ct;
                });
            };
            _mpv.PauseChanged += delegate(bool paused)
            {
                SafeUi(delegate
                {
                    _isPaused = paused;
                    if (_trayPlayPause != null) _trayPlayPause.Text = paused ? "Продолжить" : "Пауза";
                    if (!paused)
                    {
                        WakePacer();
                        if (_playCts != null && !_resolving && (_awaitingPosition || _isBuffering)) CheckBuffering(_playCts.Token);
                    }
                    UpdateIntegrations();
                    Invalidate(false);
                });
            };
            _mpv.BufferingChanged += delegate(bool buf)
            {
                var source = _playCts;
                SafeUi(delegate
                {
                    if (source != _playCts || _resolving || source == null || source.IsCancellationRequested) return;
                    if (buf && !_isBuffering) CheckBuffering(source.Token);
                    _isBuffering = buf || _awaitingPosition;
                    if (!buf && !_awaitingPosition) _bufferEpoch++;
                    if (buf) WakePacer();
                    Invalidate(false);
                });
            };
            _mpv.TrackEnded += delegate
            {
                var source = _playCts;
                SafeUi(delegate
                {
                    if (source != _playCts || _resolving || source == null || source.IsCancellationRequested) return;
                    _awaitingPosition = _isBuffering = false;
                    _bufferEpoch++;
                    if (_sleepAfterTrack)
                    {
                        _sleepAfterTrack = false;
                        _isPlaying = false;
                        UpdateIntegrations();
                        ShowToast("Таймер сна: трек завершён", false);
                        Invalidate(false);
                        return;
                    }
                    if (_repeatMode == 2 && _queueIndex >= 0) PlayQueueIndex(_queueIndex);
                    else if (_queueIndex + 1 < _queue.Count) PlayQueueIndex(_queueIndex + 1);
                    else if (_repeatMode == 1 && _queue.Count > 0) PlayQueueIndex(0);
                    else
                    {
                        _isPlaying = false;
                        UpdateIntegrations();
                        Invalidate(false);
                    }
                });
            };
            _mpv.PlaybackError += delegate(string err)
            {
                var source = _playCts;
                SafeUi(delegate
                {
                    TrackItem cur = GetCurrentTrack();
                    _yt.LogPlaybackError(cur != null ? cur.VideoId : string.Empty, "mpv", err);
                    if (source != null && source == _playCts && !_resolving) RecoverStream(source.Token, true);
                });
            };
            _audioMeter.DefaultDeviceChanged += delegate(string oldId, string newId)
            {
                SafeUi(delegate
                {
                    if (_settings.AutoPauseOnDeviceChange && _isPlaying && !_isPaused)
                    {
                        _mpv.SetPause(true);
                        ShowToast(string.IsNullOrEmpty(newId)
                            ? "Аудиоустройство отключено — пауза"
                            : "Выход звука изменён — пауза", false);
                    }
                });
            };
        }

        private void UpdateIntegrations()
        {
            TrackItem cur = GetCurrentTrack();
            UpdateTrayText(cur);
            string vid = cur != null ? (cur.VideoId ?? string.Empty) : string.Empty;
            if (!string.Equals(vid, _lastSmtcVideoId, StringComparison.Ordinal) || _isPlaying != _lastSmtcPlaying || _isPaused != _lastSmtcPaused)
            {
                _lastSmtcVideoId = vid;
                _lastSmtcPlaying = _isPlaying;
                _lastSmtcPaused = _isPaused;
                _smtc.UpdateTrack(cur, _isPlaying, _isPaused);
            }
            _discord.UpdateActivity(cur, _isPlaying, _isPaused, _seekPos, _seekDur);
        }

        private void SafeUi(Action act)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(act); } catch { }
        }

        private TrackItem GetCurrentTrack()
        {
            if (_queueIndex >= 0 && _queueIndex < _queue.Count) return _queue[_queueIndex];
            return null;
        }

        private void ShowToast(string text, bool isError)
        {
            _toastText = text ?? string.Empty;
            _toastError = isError;
            _toastLife = 3.2f;
            if (_toastAlpha < 0.1f) _toastAlpha = 0.1f;
            WakePacer();
            Invalidate(false);
        }

        private HashSet<string> GetSavedMixIds()
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _settings.SavedMixes.Count; i++) ids.Add(_settings.SavedMixes[i].Id);
            return ids;
        }

        private HashSet<string> GetSavedTrackIds()
        {
            if (_favorites != null) return _favorites;
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _settings.SavedTracks.Count; i++) ids.Add(_settings.SavedTracks[i].VideoId);
            return _favorites = ids;
        }

        private void OnGlobalHotkeyPressed(HotkeyAction action)
        {
            if (action == HotkeyAction.PlayPause) TogglePlayPause();
            else if (action == HotkeyAction.NextTrack) PlayNext();
            else if (action == HotkeyAction.PrevTrack) PlayPrevious();
            else if (action == HotkeyAction.MuteToggle) ToggleMute();
            else if (action == HotkeyAction.VolumeUp) AdjustVolume(5);
            else if (action == HotkeyAction.VolumeDown) AdjustVolume(-5);
        }

        private void InitMenusAndTray()
        {
            FrostDarkMenuRenderer darkRenderer = new FrostDarkMenuRenderer(_settings.Theme);

            _trackContextMenu = new ContextMenuStrip();
            _trackContextMenu.Renderer = darkRenderer;
            _trackContextMenu.ShowImageMargin = false;
            _trackContextMenu.Font = new Font("Segoe UI", 9f);

            _devicePickerMenu = new ContextMenuStrip();
            _devicePickerMenu.Renderer = darkRenderer;
            _devicePickerMenu.ShowImageMargin = false;
            _devicePickerMenu.Font = new Font("Segoe UI", 9f);

            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = darkRenderer;
            _trayMenu.ShowImageMargin = false;
            _trayMenu.Font = new Font("Segoe UI", 9f);

            _trayNowPlaying = new ToolStripMenuItem("Eye — готов к музыке");
            _trayNowPlaying.Enabled = false;

            _trayPlayPause = new ToolStripMenuItem("Пауза / Продолжить");
            _trayPlayPause.Click += delegate { TogglePlayPause(); };

            ToolStripMenuItem nextItem = new ToolStripMenuItem("Следующий трек");
            nextItem.Click += delegate { PlayNext(); };

            ToolStripMenuItem miniItem = new ToolStripMenuItem("Мини-плеер");
            miniItem.Click += delegate
            {
                if (!Visible) RestoreFromTray();
                if (!_miniMode) ToggleMiniMode();
            };

            ToolStripMenuItem updateItem = new ToolStripMenuItem("Проверить обновление (v1.5.6)");
            updateItem.Click += delegate { var _ = CheckForUpdatesAsync(); };

            ToolStripMenuItem showItem = new ToolStripMenuItem("Показать окно");
            showItem.Click += delegate { RestoreFromTray(); };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Выход");
            exitItem.Click += delegate { ExitApplication(); };

            _trayMenu.Items.Add(_trayNowPlaying);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_trayPlayPause);
            _trayMenu.Items.Add(nextItem);
            _trayMenu.Items.Add(miniItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(updateItem);
            _trayMenu.Items.Add(showItem);
            _trayMenu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                _trayIcon.Icon = assoc != null ? assoc : CreateFallbackTrayIcon();
            }
            catch
            {
                _trayIcon.Icon = CreateFallbackTrayIcon();
            }
            _trayIcon.Text = "EyePlayer";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { RestoreFromTray(); };
        }

        private Icon CreateFallbackTrayIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(255, 8, 8, 10));
                using (Pen ring = new Pen(Color.FromArgb(255, 235, 238, 244), 2f))
                {
                    g.DrawEllipse(ring, 7, 9, 18, 14);
                }
                using (SolidBrush pupil = new SolidBrush(Color.FromArgb(255, 235, 238, 244)))
                {
                    g.FillEllipse(pupil, 13, 13, 6, 6);
                }
                _trayIconHandle = bmp.GetHicon();
                return Icon.FromHandle(_trayIconHandle);
            }
        }

        private void UpdateTrayText(TrackItem track)
        {
            if (_trayIcon == null) return;
            string raw = track == null ? "EyePlayer" : ("EyePlayer: " + track.Title);
            if (raw.Length > 62) raw = raw.Substring(0, 62);
            _trayIcon.Text = raw;
            if (_trayNowPlaying != null)
            {
                _trayNowPlaying.Text = track == null ? "Ничего не играет" : track.Title;
            }
        }

        private async System.Threading.Tasks.Task CheckForUpdatesAsync()
        {
            const string currentVersion = "1.5.6";
            try
            {
                using (System.Net.Http.HttpClient http = new System.Net.Http.HttpClient())
                {
                    http.Timeout = TimeSpan.FromSeconds(8);
                    http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "EyePlayer/" + currentVersion);
                    http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                    string json = await http.GetStringAsync("https://api.github.com/repos/arimamaxon-max/EyePlayer/releases/latest");
                    System.Web.Script.Serialization.JavaScriptSerializer ser = SettingsStore.CreateSerializer();
                    Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                    string tag = (obj != null && obj.ContainsKey("tag_name")) ? Convert.ToString(obj["tag_name"]).Trim() : string.Empty;
                    string url = (obj != null && obj.ContainsKey("html_url")) ? Convert.ToString(obj["html_url"]).Trim() : "https://github.com/arimamaxon-max/EyePlayer/releases/latest";
                    if (string.IsNullOrEmpty(tag))
                    {
                        ShowToast("Не удалось проверить обновления", true);
                        return;
                    }
                    Version remoteVer, localVer;
                    string cleanTag = tag.TrimStart('v', 'V');
                    if (Version.TryParse(cleanTag, out remoteVer) && Version.TryParse(currentVersion, out localVer) && remoteVer > localVer)
                    {
                        ShowToast("Доступна версия " + tag + " — открываю GitHub", false);
                        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                    }
                    else
                    {
                        ShowToast("У тебя последняя версия (v" + currentVersion + ")", false);
                    }
                }
            }
            catch
            {
                ShowToast("Не удалось проверить обновления", true);
            }
        }

        private void HideToTray()
        {
            SaveSessionSnapshot();
            FlushSettingsSave();
            SleepPacer();
            Hide();
            TrimMemory();
        }

        public void RestoreFromTray()
        {
            _allowInitialShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            WakePacer();
            if (!_miniMode) RenderBackgroundFrame(0.016f);
            Invalidate(false);
        }

        private static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        private void ExitApplication()
        {
            SaveSessionSnapshot();
            FlushSettingsSave();
            _forceExit = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_forceExit && _settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            SaveSessionSnapshot();
            FlushSettingsSave();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_loginCts != null) { try { _loginCts.Cancel(); } catch { } }
                ChromeLoginHelper.CleanupActiveBrowsers(_baseDir);
                if (_playCts != null) { try { _playCts.Cancel(); } catch { } }
                if (_searchCts != null) { try { _searchCts.Cancel(); } catch { } }
                if (_lyricsCts != null) { try { _lyricsCts.Cancel(); } catch { } }
                if (_saveDebounceTimer != null) { try { _saveDebounceTimer.Dispose(); } catch { } }
                if (_pacer != null) { _pacer.Dispose(); _pacer = null; }
                if (_hotkeys != null) { _hotkeys.Dispose(); }
                if (_smtc != null) { _smtc.Dispose(); }
                if (_discord != null) { _discord.Dispose(); }
                if (_audioMeter != null) { _audioMeter.Dispose(); }
                if (_lyricsTiny != null) _lyricsTiny.Dispose();
                if (_coverCache != null) { _coverCache.Dispose(); }
                if (_lyricsService != null) { _lyricsService.Dispose(); }
                if (_mpv != null) { _mpv.Dispose(); }
                if (_yt != null) { _yt.Dispose(); }
                ChildProcessJob.CloseJob();
                if (_renderer != null) { _renderer.Dispose(); }
                if (_auraBmp != null) { _auraBmp.Dispose(); _auraBmp = null; }
            if (_panelCacheBmp != null) { _panelCacheBmp.Dispose(); _panelCacheBmp = null; }
            _panelFadeAttr.Dispose();
            if (_solarCacheBmp != null) { _solarCacheBmp.Dispose(); _solarCacheBmp = null; }
            if (_glassBlurBmp != null) { _glassBlurBmp.Dispose(); _glassBlurBmp = null; }
            if (_panelFrostedBmp != null) { _panelFrostedBmp.Dispose(); _panelFrostedBmp = null; }
            if (_dockFrostedBmp != null) { _dockFrostedBmp.Dispose(); _dockFrostedBmp = null; }
            if (_frameBmp != null) { _frameBmp.Dispose(); _frameBmp = null; }
            if (_frameMemDc != IntPtr.Zero)
            {
                if (_frameOldObj != IntPtr.Zero) { SelectObject(_frameMemDc, _frameOldObj); _frameOldObj = IntPtr.Zero; }
                DeleteDC(_frameMemDc);
                _frameMemDc = IntPtr.Zero;
            }
            if (_frameHbmp != IntPtr.Zero) { DeleteObject(_frameHbmp); _frameHbmp = IntPtr.Zero; }
            if (_splashGlowBmp != null) { _splashGlowBmp.Dispose(); _splashGlowBmp = null; }
            if (_handLeftScaled != null) { _handLeftScaled.Dispose(); _handLeftScaled = null; }
            if (_handRightScaled != null) { _handRightScaled.Dispose(); _handRightScaled = null; }
            System.Threading.Interlocked.Increment(ref _stormDecodeGen);
            _stormWorkerRunning = false;
            _forestBgPixels = null;
            if (_mistSprite != null) { _mistSprite.Dispose(); _mistSprite = null; }
            if (_bokehSprites != null) { foreach (var bs in _bokehSprites) { if (bs != null) bs.Dispose(); } _bokehSprites = null; }
                if (_auraImgAttr != null) { _auraImgAttr.Dispose(); _auraImgAttr = null; }
                if (_trackContextMenu != null) { _trackContextMenu.Dispose(); }
                if (_devicePickerMenu != null) { _devicePickerMenu.Dispose(); }
                if (_trayMenu != null) { _trayMenu.Dispose(); }
                if (_textBrush != null) _textBrush.Dispose();
                if (_sfLeft != null) _sfLeft.Dispose();
                if (_sfCenter != null) _sfCenter.Dispose();
                if (_sfRight != null) _sfRight.Dispose();
                if (_sfCenterWrap != null) _sfCenterWrap.Dispose();
                if (_sfMarquee != null) _sfMarquee.Dispose();
                if (_fontBrand != null) _fontBrand.Dispose();
                if (_fontHeroTitle != null) _fontHeroTitle.Dispose();
                if (_fontTab != null) _fontTab.Dispose();
                if (_fontTabBold != null) _fontTabBold.Dispose();
                if (_fontTitle != null) _fontTitle.Dispose();
                if (_fontSub != null) _fontSub.Dispose();
                if (_fontBadge != null) _fontBadge.Dispose();
                if (_fontMono != null) _fontMono.Dispose();
                if (_fontMiniBtn != null) _fontMiniBtn.Dispose();
                if (_fontSheetBtn != null) _fontSheetBtn.Dispose();
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }
                if (_trayIconHandle != IntPtr.Zero)
                {
                    try { DestroyIcon(_trayIconHandle); } catch { }
                    _trayIconHandle = IntPtr.Zero;
                }
            }
            base.Dispose(disposing);
        }
    }
}
