using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FrostEyePlayer
{
    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        public static readonly uint WM_FROSTEYE_SHOW = RegisterWindowMessage("EyePlayer_ShowWindow");

        [STAThread]
        public static int Main(string[] args)
        {
            EnableHighDpi();
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;

            if (args != null && args.Length > 0 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                return RunSelfTests(baseDir);
            }

            if (args != null && args.Length >= 2 && string.Equals(args[0], "--test-url", StringComparison.OrdinalIgnoreCase))
            {
                return RunTestUrl(baseDir, args[1]);
            }

            if (args != null && args.Length >= 2 && string.Equals(args[0], "--test-resolve", StringComparison.OrdinalIgnoreCase))
            {
                return RunTestResolve(baseDir, args[1]);
            }

            bool startMinimized = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                        break;
                    }
                }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\EyePlayer_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    PostMessage((IntPtr)0xFFFF, WM_FROSTEYE_SHOW, IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }

                // Kill any orphaned mpv.exe / yt-dlp.exe left over from an earlier crashed session
                ChildProcessJob.CleanupOrphans(baseDir);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    using (MainForm form = new MainForm(baseDir, startMinimized))
                    {
                        Application.Run(form);
                    }
                }
                finally
                {
                    ChildProcessJob.CloseJob();
                }
            }
            return 0;
        }

        private static void EnableHighDpi()
        {
            try
            {
                if (!SetProcessDpiAwarenessContext((IntPtr)(-4)))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }

        private static int RunTestResolve(string baseDir, string videoId)
        {
            string outPath = Path.Combine(baseDir, "data", "last_resolve_test.txt");
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                string dataDir = Path.Combine(baseDir, "data");
                if (!Directory.Exists(dataDir)) Directory.CreateDirectory(dataDir);

                AppSettings settings = SettingsStore.Load(baseDir);
                YouTubeAuth auth = new YouTubeAuth(baseDir);
                using (YouTubeService yt = new YouTubeService(baseDir, auth))
                {
                    yt.SetProxy(settings != null ? settings.ProxyUrl : string.Empty);
                    using (CancellationTokenSource cts = new CancellationTokenSource(45000))
                    {
                        YouTubeService.ResolvedStream stream = yt.ResolveStreamAsync(videoId, cts.Token, true).GetAwaiter().GetResult();
                        sw.Stop();
                        sb.AppendLine("Result: OK");
                        sb.AppendLine("ElapsedMs: " + sw.ElapsedMilliseconds);
                        sb.AppendLine("VideoId: " + videoId);
                        sb.AppendLine("Via: " + (stream != null ? stream.Via : string.Empty));
                        sb.AppendLine("UA: " + (stream != null ? stream.UserAgent : string.Empty));
                        string url = stream != null ? (stream.Url ?? string.Empty) : string.Empty;
                        sb.AppendLine("UrlPrefix: " + (url.Length > 120 ? url.Substring(0, 120) : url));
                        sb.AppendLine("LastAttempts: " + (yt.LastAttempts ?? string.Empty));
                        File.WriteAllText(outPath, sb.ToString(), new System.Text.UTF8Encoding(false));
                        return string.IsNullOrEmpty(url) ? 1 : 0;
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                sb.AppendLine("Result: FAIL");
                sb.AppendLine("ElapsedMs: " + sw.ElapsedMilliseconds);
                sb.AppendLine("VideoId: " + videoId);
                sb.AppendLine("Exception: " + ex.ToString());
                try { File.WriteAllText(outPath, sb.ToString(), new System.Text.UTF8Encoding(false)); } catch { }
                return 1;
            }
        }

        private static int RunTestUrl(string baseDir, string url)
        {
            Console.WriteLine("=== EyePlayer Live URL Test ===");
            Console.WriteLine("URL: " + url);
            try
            {
                YouTubeAuth auth = new YouTubeAuth(baseDir);
                using (YouTubeService yt = new YouTubeService(baseDir, auth))
                {
                    UrlResolveResult res = yt.ResolveUrlAsync(url, CancellationToken.None).GetAwaiter().GetResult();
                    Console.WriteLine("Status: " + res.StatusText);
                    Console.WriteLine("IsMix: " + res.IsMix + ", PlaylistId: " + res.ActivePlaylistId + ", StartIndex: " + res.StartIndex + ", Count: " + res.Tracks.Count);
                    for (int i = 0; i < Math.Min(5, res.Tracks.Count); i++)
                    {
                        TrackItem t = res.Tracks[i];
                        Console.WriteLine(string.Format("  [{0}] {1} | {2} ({3})", i, t.VideoId, t.Title, t.DurationText));
                    }
                    if (res.Tracks.Count == 0)
                    {
                        Console.WriteLine("[FAIL] 0 tracks resolved.");
                        return 1;
                    }
                    TrackItem startTrack = res.Tracks[Math.Max(0, Math.Min(res.StartIndex, res.Tracks.Count - 1))];
                    Console.WriteLine("Resolving audio stream for start track: " + startTrack.VideoId + " (" + startTrack.Title + ")");
                    Stopwatch swCold = Stopwatch.StartNew();
                    string audioUrl = yt.ResolveAudioUrlAsync(startTrack.VideoId, CancellationToken.None).GetAwaiter().GetResult();
                    swCold.Stop();
                    Console.WriteLine(string.Format("Audio URL resolved in {0} ms: {1}", swCold.ElapsedMilliseconds, !string.IsNullOrEmpty(audioUrl) && audioUrl.StartsWith("http")));
                    if (string.IsNullOrEmpty(audioUrl)) return 1;
                    Console.WriteLine("=== LIVE URL TEST PASSED ===");
                    return 0;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] " + ex.ToString());
                return 1;
            }
        }

        private static int RunSelfTests(string baseDir)
        {
            Console.WriteLine("=== EyePlayer Self-Test ===");
            bool allOk = true;

            // 1. AsciiEyeRenderer performance, pitch direction, Obsidian theme & audio reactivity
            try
            {
                using (AsciiEyeRenderer renderer = new AsciiEyeRenderer())
                {
                    renderer.RenderFrame(1040, 680, 0.04f, new PointF(0f, 0f), true, "obsidian", 0.7f, 0.4f, 0.8f);
                    Stopwatch sw = Stopwatch.StartNew();
                    string[] themes = new string[] { "obsidian", "frost", "crimson" };
                    for (int i = 0; i < 30; i++)
                    {
                        float x = (float)Math.Sin(i * 0.2) * 0.5f;
                        renderer.RenderFrame(1040, 680, 0.04f, new PointF(x, 0.1f), true, themes[i % 3], 0.7f, 0.4f, 0.6f);
                    }
                    sw.Stop();
                    double avgMs = sw.Elapsed.TotalMilliseconds / 30.0;
                    Console.WriteLine(string.Format("[PASS] AsciiEyeRenderer 1040x680 x30 avg: {0:F2} ms/frame (obsidian/frost/crimson)", avgMs));
                    if (avgMs > 20.0)
                    {
                        Console.WriteLine("[FAIL] AsciiEyeRenderer exceeded 20 ms/frame target.");
                        allOk = false;
                    }

                    for (int i = 0; i < 15; i++) renderer.RenderFrame(640, 480, 0.05f, new PointF(0f, -1.0f), false, "obsidian");
                    float yawUp, pitchUp, dxUp, dyUp;
                    renderer.GetCurrentLookAngles(out yawUp, out pitchUp);
                    renderer.GetPupilScreenDirection(out dxUp, out dyUp);

                    for (int i = 0; i < 25; i++) renderer.RenderFrame(640, 480, 0.05f, new PointF(0f, 1.0f), false, "obsidian");
                    float yawDown, pitchDown, dxDown, dyDown;
                    renderer.GetCurrentLookAngles(out yawDown, out pitchDown);
                    renderer.GetPupilScreenDirection(out dxDown, out dyDown);

                    if (pitchUp >= -0.1f || dyUp >= -0.1f || pitchDown <= 0.1f || dyDown <= 0.1f)
                    {
                        throw new Exception(string.Format("Vertical gaze sign wrong: up=({0:F2},{1:F2}) down=({2:F2},{3:F2})", pitchUp, dyUp, pitchDown, dyDown));
                    }
                    Console.WriteLine(string.Format("[PASS] Eye pitch tracking verified (UP dy={0:F2}, DOWN dy={1:F2})", dyUp, dyDown));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] AsciiEyeRenderer: " + ex.Message);
                allOk = false;
            }

            // 2. SystemAudioMeter WASAPI COM interop safety test
            try
            {
                using (SystemAudioMeter meter = new SystemAudioMeter())
                {
                    meter.Sample(0.016f, true);
                    meter.Sample(0.016f, false);
                    float b0 = meter.GetBand(0);
                    if (float.IsNaN(meter.Level) || float.IsNaN(b0)) throw new Exception("Audio meter produced NaN");
                    Console.WriteLine(string.Format("[PASS] SystemAudioMeter WASAPI interop (active={0}, lvl={1:F3})", meter.IsMeterActive, meter.Level));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] SystemAudioMeter: " + ex.Message);
                allOk = false;
            }

            // 3. YouTubeService Innertube object[] JSON parsing & cache lookup test
            try
            {
                string sampleJson =
                    "{\"contents\":{\"twoColumnWatchNextResults\":{\"playlist\":{\"playlist\":{\"contents\":[" +
                    "{\"playlistPanelVideoRenderer\":{\"videoId\":\"DZJnObIhAgE\",\"title\":{\"simpleText\":\"Took Her To The O\"},\"shortBylineText\":{\"runs\":[{\"text\":\"King Von\"}]},\"lengthText\":{\"simpleText\":\"3:16\"}}}," +
                    "{\"playlistPanelVideoRenderer\":{\"videoId\":\"hzt31eJTGxo\",\"title\":{\"runs\":[{\"text\":\"Took Her To The O (Official)\"}]},\"longBylineText\":{\"runs\":[{\"text\":\"King Von\"}]},\"lengthText\":{\"simpleText\":\"3:18\"}}}" +
                    "]}}}}}";
                List<TrackItem> parsed = YouTubeService.ParseSearchJsonForTest(sampleJson);
                if (parsed.Count != 2 || parsed[0].VideoId != "DZJnObIhAgE" || parsed[1].Title != "Took Her To The O (Official)" || parsed[1].Author != "King Von")
                {
                    throw new Exception("Parsed count/fields mismatch: " + parsed.Count);
                }
                using (YouTubeService yt = new YouTubeService(baseDir, new YouTubeAuth(baseDir)))
                {
                    string dummyUrl;
                    if (yt.TryGetCachedAudioUrl("nonexistent_id", out dummyUrl)) throw new Exception("Expected cache miss");
                }
                Console.WriteLine("[PASS] YouTubeService Innertube array parsing + audio URL cache");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] YouTubeService JSON: " + ex.Message);
                allOk = false;
            }

            // 4. YouTubeAuth parser & SAPISIDHASH test
            try
            {
                string curlSample = "curl 'https://www.youtube.com/youtubei/v1/browse' -H 'cookie: SID=abc123; SAPISID=my_secret_sapi; HSID=xyz'";
                Dictionary<string, string> c1 = YouTubeAuth.ParseCookies(curlSample);
                if (!c1.ContainsKey("SAPISID") || c1["SAPISID"] != "my_secret_sapi") throw new Exception("cURL parse mismatch");

                string rawSample = "PREF=tz=Europe.Moscow; __Secure-3PAPISID=sec_sapi_99; YSC=qwerty";
                Dictionary<string, string> c2 = YouTubeAuth.ParseCookies(rawSample);
                if (!c2.ContainsKey("__Secure-3PAPISID") || c2["__Secure-3PAPISID"] != "sec_sapi_99") throw new Exception("Raw cookie parse mismatch");

                string netscapeSample = "# Netscape HTTP Cookie File\n.youtube.com\tTRUE\t/\tTRUE\t2147483647\tSAPISID\tns_sapi_42\n";
                Dictionary<string, string> c3 = YouTubeAuth.ParseCookies(netscapeSample);
                if (!c3.ContainsKey("SAPISID") || c3["SAPISID"] != "ns_sapi_42") throw new Exception("Netscape cookies.txt parse mismatch");

                string hash = YouTubeAuth.ComputeSapisidHashAt("test_sapi", "https://www.youtube.com", 1700000000L);
                if (!hash.StartsWith("SAPISIDHASH 1700000000_") || hash.Length != ("SAPISIDHASH 1700000000_".Length + 40))
                {
                    throw new Exception("SAPISIDHASH format invalid");
                }

                Dictionary<string, string> multiMap = new Dictionary<string, string>(StringComparer.Ordinal);
                multiMap["SAPISID"] = "s0";
                multiMap["__Secure-1PAPISID"] = "s1";
                multiMap["__Secure-3PAPISID"] = "s3";
                string multiAuth = YouTubeAuth.BuildAuthorizationHeader(multiMap, "https://www.youtube.com", 1700000000L);
                if (!multiAuth.Contains("SAPISIDHASH ") || !multiAuth.Contains("SAPISID1PHASH ") || !multiAuth.Contains("SAPISID3PHASH "))
                {
                    throw new Exception("BuildAuthorizationHeader missing SAPISID1PHASH/3PHASH: " + multiAuth);
                }

                string tempAuthDir = Path.Combine(Path.GetTempPath(), "frosteye_auth_" + Process.GetCurrentProcess().Id);
                YouTubeAuth tempAuth = new YouTubeAuth(tempAuthDir);
                tempAuth.MarkSessionExpired(true);
                if (!tempAuth.IsSessionExpired) throw new Exception("Expected IsSessionExpired=true");
                string impMsg;
                tempAuth.ImportFromDictionary(multiMap, out impMsg);
                if (tempAuth.IsSessionExpired) throw new Exception("Expected IsSessionExpired reset after ImportFromDictionary");
                try { Directory.Delete(tempAuthDir, true); } catch { }

                Console.WriteLine("[PASS] YouTubeAuth cURL/Cookie/Netscape + multi-SAPISIDHASH + session state");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] YouTubeAuth: " + ex.Message);
                allOk = false;
            }

            // 5. SettingsStore v2 JSON round-trip test
            try
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "frosteye_selftest_" + Process.GetCurrentProcess().Id);
                AppSettings s = new AppSettings();
                s.Volume = 42;
                s.Theme = "obsidian";
                s.AnimationMode = "eco";
                s.NormalizeAudio = true;
                s.AudioPreset = "slowed";
                s.PlaybackSpeed = 0.85;
                s.SmoothFade = true;
                s.DiscordRpcEnabled = true;
                s.DiscordClientId = "123456789012345678";
                s.CustomHotkeys["PlayPause"] = new HotkeyBinding(1, (int)Keys.F8);
                s.AudioDevice = "wasapi/{test-guid}";
                s.AutoPauseOnDeviceChange = false;
                s.EyeVisualizer = false;
                s.EqGains = new double[] { 4.5, 0, -2.0, 3.0, -1.5 };

                LocalPlaylist lp = new LocalPlaylist();
                lp.Id = "local_1";
                lp.Name = "Катка";
                TrackItem t = new TrackItem();
                t.VideoId = "DZJnObIhAgE";
                t.Title = "Test Track";
                t.LocalPath = "C:\\Music\\Test.mp3";
                lp.Tracks.Add(t);
                s.LocalPlaylists.Add(lp);
                s.PlayHistory.Add(t.Clone());
                s.LastQueue.Add(t.Clone());
                s.LastQueueIndex = 0;

                if (!SettingsStore.Save(s, tempDir)) throw new Exception("Save returned false");
                AppSettings loaded = SettingsStore.Load(tempDir);
                if (loaded.Volume != 42 || loaded.Theme != "obsidian" || loaded.AudioPreset != "slowed" ||
                    Math.Abs(loaded.PlaybackSpeed - 0.85) > 0.01 || !loaded.SmoothFade ||
                    loaded.DiscordClientId != "123456789012345678" ||
                    loaded.AudioDevice != "wasapi/{test-guid}" ||
                    loaded.AutoPauseOnDeviceChange ||
                    loaded.EyeVisualizer ||
                    loaded.EqGains == null || loaded.EqGains.Length != 5 || Math.Abs(loaded.EqGains[0] - 4.5) > 0.01 ||
                    loaded.LocalPlaylists.Count != 1 || loaded.LocalPlaylists[0].Name != "Катка" ||
                    loaded.LocalPlaylists[0].Tracks[0].LocalPath != "C:\\Music\\Test.mp3" ||
                    loaded.PlayHistory.Count != 1 || loaded.LastQueue.Count != 1 ||
                    HotkeyBinding.Format(loaded.CustomHotkeys["PlayPause"]) != "Alt+F8")
                {
                    throw new Exception("Loaded v3 settings mismatch");
                }
                try { Directory.Delete(tempDir, true); } catch { }
                Console.WriteLine("[PASS] SettingsStore v3 JSON round-trip");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] SettingsStore: " + ex.Message);
                allOk = false;
            }

            // 6. MpvAudioEngine IPC handshake & audio filter presets test
            try
            {
                using (MpvAudioEngine mpv = new MpvAudioEngine(baseDir))
                {
                    mpv.SetVolume(70);
                    if (!File.Exists(mpv.MpvPath)) throw new FileNotFoundException("Missing bin\\mpv.exe", mpv.MpvPath);
                    if (!mpv.Start()) throw new Exception("mpv.Start() failed to connect IPC pipe");
                    if (mpv.HasVisibleWindow()) throw new Exception("mpv created a visible window!");
                    double vol;
                    if (!mpv.TryGetDoubleProperty("volume", 2000, out vol)) throw new Exception("get_property volume failed");
                    if (Math.Abs(vol - 70.0) > 0.5) throw new Exception("Expected volume 70, got " + vol);

                    if (!mpv.TrySetProperty("af", "lavfi=[bass=g=7:f=100:w=0.6]", 2000)) throw new Exception("mpv bass filter failed");
                    if (!mpv.TrySetProperty("af", "lavfi=[aecho=0.8:0.88:55|85:0.35|0.25]", 2000)) throw new Exception("mpv slowed aecho filter failed");
                    string eqAf = MpvAudioEngine.BuildAudioFilterChain("normal", false, new double[] { 4.0, 0.0, -2.5, 3.0, 1.5 });
                    if (string.IsNullOrEmpty(eqAf) || !eqAf.Contains("equalizer=f=60")) throw new Exception("EQ filter builder failed");
                    if (!mpv.TrySetProperty("af", eqAf, 2000)) throw new Exception("mpv 5-band EQ filter failed");
                    List<AudioDeviceInfo> devs = mpv.GetAudioDevices(1500);
                    if (devs == null || devs.Count == 0 || devs[0].Name != "auto") throw new Exception("GetAudioDevices missing auto entry");
                    mpv.SetAudioPreset("nightcore");
                    mpv.SetAudioPreset("normal");
                    if (!mpv.TrySetProperty("af", string.Empty, 2000)) throw new Exception("mpv clear af failed");

                    Console.WriteLine(string.Format("[PASS] MpvAudioEngine headless IPC + 5-band EQ + device list (volume={0:F0}, devs={1})", vol, devs.Count));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] MpvAudioEngine: " + ex.Message);
                allOk = false;
            }

            // 7. WindowsSmtc, DiscordRpcClient & TrackCoverCache lifecycle test
            try
            {
                using (WindowsSmtc smtc = new WindowsSmtc())
                using (DiscordRpcClient rpc = new DiscordRpcClient())
                using (TrackCoverCache covers = new TrackCoverCache())
                {
                    smtc.SetEnabled(false);
                    rpc.Configure(false, string.Empty);
                    if (covers.TryGet("nonexistent") != null) throw new Exception("Expected cover miss");
                }
                Console.WriteLine("[PASS] WindowsSmtc + DiscordRpcClient + TrackCoverCache safe lifecycle");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] Integrations lifecycle: " + ex.Message);
                allOk = false;
            }

            // 8. VSyncFramePacer lifecycle & monitor refresh rate detection
            try
            {
                using (VSyncFramePacer pacer = new VSyncFramePacer(IntPtr.Zero))
                {
                    int hz = pacer.MonitorRefreshHz;
                    if (hz < 60 || hz > 360) throw new Exception("Invalid MonitorRefreshHz: " + hz);
                    pacer.SetEcoMode(true);
                    pacer.SetEcoMode(false);
                    pacer.AcknowledgeFrame();
                    Console.WriteLine(string.Format("[PASS] VSyncFramePacer lifecycle (detected={0} Hz)", hz));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] VSyncFramePacer: " + ex.Message);
                allOk = false;
            }

            // 9. LyricsService LRC parser + CleanTrackMeta + local audio file parsing
            try
            {
                string cleanTitle;
                string cleanArtist;
                LyricsService.CleanTrackMeta("King Von - Took Her To The O (Official Video) [HD]", "King Von - Topic", out cleanTitle, out cleanArtist);
                if (cleanArtist != "King Von" || cleanTitle != "Took Her To The O")
                {
                    throw new Exception(string.Format("CleanTrackMeta mismatch: artist='{0}', title='{1}'", cleanArtist, cleanTitle));
                }

                string sampleLrc = "[00:12.50] First line\n[01:02.30][02:10.00] Chorus line\n";
                List<LyricLine> parsed = LyricsService.ParseLrc(sampleLrc);
                if (parsed.Count != 3 || Math.Abs(parsed[0].TimeSeconds - 12.5) > 0.01 || parsed[1].Text != "Chorus line")
                {
                    throw new Exception("ParseLrc count/timing mismatch: " + parsed.Count);
                }

                if (!YouTubeService.IsSupportedAudioFile("song.mp3") || !YouTubeService.IsSupportedAudioFile("track.FLAC") || YouTubeService.IsSupportedAudioFile("image.png"))
                {
                    throw new Exception("IsSupportedAudioFile mismatch");
                }

                TrackItem localTrack = YouTubeService.CreateLocalTrack(@"C:\Music\50 Cent - In Da Club [DZJnObIhAgE].m4a");
                if (localTrack.Author != "50 Cent" || localTrack.Title != "In Da Club" || localTrack.VideoId != "DZJnObIhAgE")
                {
                    throw new Exception("CreateLocalTrack mismatch: " + localTrack.Author + " / " + localTrack.Title);
                }

                Console.WriteLine("[PASS] LyricsService LRC/meta + offline file parser");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] LyricsService/Offline: " + ex.Message);
                allOk = false;
            }

            Console.WriteLine(allOk ? "=== ALL TESTS PASSED ===" : "=== TESTS FAILED ===");
            return allOk ? 0 : 1;
        }
    }
}
