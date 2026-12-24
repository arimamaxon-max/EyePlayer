using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FrostEyePlayer
{
    public class AudioDeviceInfo
    {
        public string Name { get; set; }
        public string Description { get; set; }

        public AudioDeviceInfo()
        {
            Name = string.Empty;
            Description = string.Empty;
        }
    }

    public class MpvAudioEngine : IDisposable
    {
        private readonly string _mpvPath;
        private readonly object _procSync = new object();
        private readonly object _writeSync = new object();
        private readonly JavaScriptSerializer _writeSerializer = SettingsStore.CreateSerializer();
        private readonly object _pendingSync = new object();
        private readonly object _fadeSync = new object();
        private readonly Dictionary<int, ManualResetEventSlim> _pendingWaiters = new Dictionary<int, ManualResetEventSlim>();
        private readonly Dictionary<int, Dictionary<string, object>> _pendingResponses = new Dictionary<int, Dictionary<string, object>>();

        private Process _process;
        private NamedPipeClientStream _pipe;
        private Thread _readerThread;
        private string _pipeName = string.Empty;
        private volatile bool _disposing = false;
        private volatile bool _running = false;
        private volatile bool _paused = false;
        private int _nextRequestId = 100;

        private int _volume = 70;
        private bool _muted = false;
        private bool _normalize = false;
        private string _audioPreset = "normal";
        private double _speed = 1.0;
        private bool _smoothFade = true;
        private string _audioDevice = "auto";
        private readonly double[] _eqGains = new double[5];
        private readonly double[] _autoEqGains = new double[5];
        private bool _studio = false;
        private CancellationTokenSource _fadeCts;

        public event Action<double> PositionChanged;
        public event Action<double> DurationChanged;
        public event Action<double> CacheTimeChanged;
        public event Action<bool> PauseChanged;
        public event Action<bool> BufferingChanged;
        public event Action TrackEnded;
        public event Action<string> PlaybackError;

        public MpvAudioEngine(string baseDir)
        {
            string root = string.IsNullOrEmpty(baseDir) ? AppDomain.CurrentDomain.BaseDirectory : baseDir;
            _mpvPath = Path.Combine(root, "bin", "mpv.exe");
        }

        public string MpvPath
        {
            get { return _mpvPath; }
        }

        public bool IsRunning
        {
            get { return _running && _process != null && !_process.HasExited; }
        }

        public bool HasVisibleWindow()
        {
            if (_process == null || _process.HasExited) return false;
            try
            {
                _process.Refresh();
                return _process.MainWindowHandle != IntPtr.Zero;
            }
            catch
            {
                return false;
            }
        }

        public bool Start()
        {
            lock (_procSync)
            {
                if (_disposing) return false;
                if (IsRunning && _pipe != null && _pipe.IsConnected) return true;

                CleanupProcessLocked();

                if (!File.Exists(_mpvPath))
                {
                    return false;
                }

                int myPid = Process.GetCurrentProcess().Id;
                _pipeName = string.Format("eyeplayer_mpv_{0}_{1}", myPid, Environment.TickCount & 0xFFFF);
                string fullPipe = @"\\.\pipe\" + _pipeName;

                StringBuilder args = new StringBuilder();
                args.Append("--player-operation-mode=cplayer --force-window=no --vid=no --no-video --no-osc --no-osd-bar ");
                args.Append("--no-terminal --audio-display=no --idle=yes --keep-open=no --ytdl=no ");
                args.Append("--cache=yes --demuxer-max-bytes=16M --demuxer-max-back-bytes=4M --demuxer-readahead-secs=6 --cache-secs=4 ");
                args.Append("--network-timeout=8 --demuxer-lavf-o=reconnect=1,reconnect_streamed=1,reconnect_delay_max=2,rw_timeout=8000000 ");
                args.AppendFormat(CultureInfo.InvariantCulture, "--volume={0} ", _volume);
                if (_muted)
                {
                    args.Append("--mute=yes ");
                }
                args.Append("--input-ipc-server=\"");
                args.Append(fullPipe);
                args.Append("\"");

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = _mpvPath;
                psi.Arguments = args.ToString();
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = false;
                psi.RedirectStandardError = false;

                _process = new Process();
                _process.StartInfo = psi;
                _process.Start();
                ChildProcessJob.Attach(_process);

                NamedPipeClientStream client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                bool connected = false;
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3500)
                {
                    if (_process.HasExited) break;
                    try
                    {
                        client.Connect(150);
                        if (client.IsConnected)
                        {
                            connected = true;
                            break;
                        }
                    }
                    catch
                    {
                        Thread.Sleep(60);
                    }
                }

                if (!connected)
                {
                    try { client.Dispose(); } catch { }
                    CleanupProcessLocked();
                    return false;
                }

                _pipe = client;
                _running = true;

                _readerThread = new Thread(ReaderLoop);
                _readerThread.IsBackground = true;
                _readerThread.Name = "MpvIpcReader";
                _readerThread.Start(client);

                SendCommand(new object[] { "observe_property", 1, "time-pos" });
                SendCommand(new object[] { "observe_property", 2, "duration" });
                SendCommand(new object[] { "observe_property", 3, "pause" });
                SendCommand(new object[] { "observe_property", 4, "paused-for-cache" });
                SendCommand(new object[] { "observe_property", 5, "demuxer-cache-time" });

                if (!string.IsNullOrEmpty(_audioDevice) && !string.Equals(_audioDevice, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    SendCommand(new object[] { "set_property", "audio-device", _audioDevice });
                }

                ApplyAudioChain();
                return true;
            }
        }

        public bool PlayUrl(string url, string title, string userAgent = null, string proxy = null)
        {
            if (string.IsNullOrEmpty(url)) return false;
            CancelFade();
            if (!EnsureRunning()) return false;

            SendCommand(new object[] { "set_property", "volume", _volume });
            ApplyAudioChain();

            string ua = string.IsNullOrEmpty(userAgent)
                ? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
                : userAgent;
            SendCommand(new object[] { "set_property", "user-agent", ua });
            SendCommand(new object[] { "set_property", "http-proxy", NetProxy.IsHttp(proxy) ? proxy.Trim() : string.Empty });

            if (!string.IsNullOrEmpty(title))
            {
                SendCommand(new object[] { "set_property", "force-media-title", title });
            }
            SendCommand(new object[] { "loadfile", url, "replace" });
            SendCommand(new object[] { "set_property", "pause", false });
            _paused = false;
            return true;
        }

        public void SetPause(bool pause)
        {
            CancelFade();
            _paused = pause;
            if (!IsRunning) return;
            SendCommand(new object[] { "set_property", "pause", pause });
        }

        public void TogglePause()
        {
            TogglePauseSmooth();
        }

        public void TogglePauseSmooth()
        {
            SetPauseSmooth(!_paused);
        }

        public void SetPauseSmooth(bool targetPause)
        {
            if (!IsRunning) return;
            if (!_smoothFade || _muted || _volume <= 2)
            {
                SetPause(targetPause);
                return;
            }

            CancellationTokenSource newCts = CancelAndCreateFadeCts();
            CancellationToken ct = newCts.Token;
            int targetVol = _volume;
            _paused = targetPause;

            Task.Run(delegate
            {
                try
                {
                    if (targetPause)
                    {
                        for (int step = 5; step >= 0; step--)
                        {
                            if (ct.IsCancellationRequested || !IsRunning) return;
                            int v = (int)Math.Round(targetVol * (step / 6.0));
                            SendCommand(new object[] { "set_property", "volume", v });
                            Thread.Sleep(28);
                        }
                        if (ct.IsCancellationRequested || !IsRunning) return;
                        SendCommand(new object[] { "set_property", "pause", true });
                        Thread.Sleep(25);
                        if (!ct.IsCancellationRequested && IsRunning)
                        {
                            SendCommand(new object[] { "set_property", "volume", targetVol });
                        }
                    }
                    else
                    {
                        if (ct.IsCancellationRequested || !IsRunning) return;
                        SendCommand(new object[] { "set_property", "volume", 0 });
                        SendCommand(new object[] { "set_property", "pause", false });
                        for (int step = 1; step <= 6; step++)
                        {
                            if (ct.IsCancellationRequested || !IsRunning) return;
                            int v = (int)Math.Round(targetVol * (step / 6.0));
                            SendCommand(new object[] { "set_property", "volume", v });
                            Thread.Sleep(28);
                        }
                    }
                }
                catch { }
            });
        }

        private CancellationTokenSource CancelAndCreateFadeCts()
        {
            lock (_fadeSync)
            {
                if (_fadeCts != null)
                {
                    try { _fadeCts.Cancel(); _fadeCts.Dispose(); } catch { }
                }
                _fadeCts = new CancellationTokenSource();
                return _fadeCts;
            }
        }

        private void CancelFade()
        {
            lock (_fadeSync)
            {
                if (_fadeCts != null)
                {
                    try { _fadeCts.Cancel(); _fadeCts.Dispose(); } catch { }
                    _fadeCts = null;
                }
            }
        }

        public void Stop()
        {
            CancelFade();
            _paused = false;
            if (!IsRunning) return;
            SendCommand(new object[] { "stop" });
        }

        public void SeekAbsolute(double seconds)
        {
            if (!IsRunning) return;
            if (seconds < 0) seconds = 0;
            SendCommand(new object[] { "seek", seconds, "absolute" });
        }

        public void SetVolume(int volume)
        {
            CancelFade();
            if (volume < 0) volume = 0;
            if (volume > 100) volume = 100;
            _volume = volume;
            if (IsRunning)
            {
                SendCommand(new object[] { "set_property", "volume", volume });
            }
        }

        public void SetVolumeTemporary(int volume)
        {
            if (volume < 0) volume = 0;
            if (volume > 100) volume = 100;
            if (IsRunning)
            {
                SendCommand(new object[] { "set_property", "volume", volume });
            }
        }

        public void SetMute(bool muted)
        {
            _muted = muted;
            if (IsRunning)
            {
                SendCommand(new object[] { "set_property", "mute", muted });
            }
        }

        public void SetSmoothFade(bool enabled)
        {
            _smoothFade = enabled;
        }

        public void SetNormalize(bool enabled)
        {
            _normalize = enabled;
            ApplyAudioChain();
        }

        public void SetAudioPreset(string preset)
        {
            if (preset != "normal" && preset != "bass" && preset != "slowed" && preset != "nightcore")
            {
                preset = "normal";
            }
            _audioPreset = preset;
            ApplyAudioChain();
        }

        public void SetPlaybackSpeed(double speed)
        {
            if (double.IsNaN(speed) || speed < 0.75) speed = 0.75;
            if (speed > 1.50) speed = 1.50;
            _speed = speed;
            ApplyAudioChain();
        }

        public void SetAudioDevice(string deviceName)
        {
            _audioDevice = string.IsNullOrWhiteSpace(deviceName) ? "auto" : deviceName.Trim();
            if (IsRunning)
            {
                SendCommand(new object[] { "set_property", "audio-device", _audioDevice });
            }
        }

        public void SetEqGains(double[] gains)
        {
            for (int i = 0; i < 5; i++)
            {
                double val = (gains != null && i < gains.Length) ? gains[i] : 0.0;
                if (double.IsNaN(val)) val = 0.0;
                if (val < -12.0) val = -12.0;
                if (val > 12.0) val = 12.0;
                _eqGains[i] = val;
            }
            ApplyAudioChain();
        }

        public void SetAutoEqGains(double[] gains)
        {
            for (int i = 0; i < 5; i++)
            {
                double val = (gains != null && i < gains.Length) ? gains[i] : 0.0;
                if (double.IsNaN(val)) val = 0.0;
                if (val < -12.0) val = -12.0;
                if (val > 12.0) val = 12.0;
                _autoEqGains[i] = val;
            }
            ApplyAudioChain();
        }

        public void SetStudioMode(bool enabled)
        {
            _studio = enabled;
            ApplyAudioChain();
        }

        public static string BuildAudioFilterChain(string audioPreset, bool normalize, double[] eqGains)
        {
            return BuildAudioFilterChain(audioPreset, normalize, eqGains, null, false);
        }

        public static string BuildAudioFilterChain(string audioPreset, bool normalize, double[] eqGains, double[] autoGains, bool studio)
        {
            double[] combined = new double[5];
            bool anyBoost = false;
            for (int i = 0; i < 5; i++)
            {
                double g1 = (eqGains != null && i < eqGains.Length && !double.IsNaN(eqGains[i])) ? eqGains[i] : 0.0;
                double g2 = (autoGains != null && i < autoGains.Length && !double.IsNaN(autoGains[i])) ? autoGains[i] : 0.0;
                double sum = g1 + g2;
                if (sum < -12.0) sum = -12.0;
                if (sum > 12.0) sum = 12.0;
                combined[i] = sum;
                if (sum >= 0.15) anyBoost = true;
            }

            List<string> lavfiNodes = new List<string>();
            if (anyBoost || studio)
            {
                lavfiNodes.Add("volume=-2dB");
            }
            if (audioPreset == "bass")
            {
                lavfiNodes.Add("bass=g=7:f=100:w=0.6");
            }
            else if (audioPreset == "slowed")
            {
                lavfiNodes.Add("aecho=0.8:0.88:55|85:0.35|0.25");
            }

            int[] freqs = new int[] { 60, 230, 910, 3600, 14000 };
            for (int i = 0; i < freqs.Length; i++)
            {
                double g = combined[i];
                if (Math.Abs(g) >= 0.15)
                {
                    lavfiNodes.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "equalizer=f={0}:t=o:w=1.1:g={1:0.0}",
                        freqs[i],
                        g));
                }
            }

            if (studio)
            {
                lavfiNodes.Add("acompressor=threshold=0.125:ratio=2.5:attack=15:release=180:makeup=1.6");
                lavfiNodes.Add("extrastereo=m=1.3");
                lavfiNodes.Add("crystalizer=i=1.0");
            }

            if (anyBoost || studio)
            {
                lavfiNodes.Add("alimiter=limit=0.95:level=0");
            }

            List<string> filters = new List<string>();
            if (lavfiNodes.Count > 0)
            {
                filters.Add("lavfi=[" + string.Join(",", lavfiNodes.ToArray()) + "]");
            }

            if (normalize)
            {
                filters.Add("dynaudnorm");
            }

            return filters.Count > 0 ? string.Join(",", filters.ToArray()) : string.Empty;
        }

        private void ApplyAudioChain()
        {
            if (!IsRunning) return;

            bool pitchCorrect = true;
            double effectiveSpeed = _speed;

            if (_audioPreset == "slowed")
            {
                pitchCorrect = false;
                effectiveSpeed = 0.84;
            }
            else if (_audioPreset == "nightcore")
            {
                pitchCorrect = false;
                effectiveSpeed = 1.18;
            }

            string afValue = BuildAudioFilterChain(_audioPreset, _normalize, _eqGains, _autoEqGains, _studio);
            SendCommand(new object[] { "set_property", "af", afValue });
            SendCommand(new object[] { "set_property", "audio-pitch-correction", pitchCorrect });
            SendCommand(new object[] { "set_property", "speed", effectiveSpeed });
        }

        public List<AudioDeviceInfo> GetAudioDevices(int timeoutMs = 1500)
        {
            List<AudioDeviceInfo> result = new List<AudioDeviceInfo>();
            AudioDeviceInfo autoDev = new AudioDeviceInfo();
            autoDev.Name = "auto";
            autoDev.Description = "Авто (системный выход)";
            result.Add(autoDev);

            if (!IsRunning) return result;

            int reqId = Interlocked.Increment(ref _nextRequestId);
            ManualResetEventSlim waiter = new ManualResetEventSlim(false);
            lock (_pendingSync)
            {
                _pendingWaiters[reqId] = waiter;
            }

            try
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["command"] = new object[] { "get_property", "audio-device-list" };
                payload["request_id"] = reqId;
                if (!SendRawDictionary(payload) || !waiter.Wait(timeoutMs))
                {
                    return result;
                }

                Dictionary<string, object> resp;
                lock (_pendingSync)
                {
                    if (!_pendingResponses.TryGetValue(reqId, out resp)) return result;
                    _pendingResponses.Remove(reqId);
                }

                if (resp == null) return result;
                object errObj;
                if (!resp.TryGetValue("error", out errObj) || Convert.ToString(errObj) != "success") return result;

                object dataObj;
                if (!resp.TryGetValue("data", out dataObj) || dataObj == null) return result;

                System.Collections.IList items = dataObj as System.Collections.IList;
                if (items == null) return result;

                for (int i = 0; i < items.Count; i++)
                {
                    Dictionary<string, object> map = items[i] as Dictionary<string, object>;
                    if (map == null) continue;
                    string name = map.ContainsKey("name") && map["name"] != null ? Convert.ToString(map["name"]) : string.Empty;
                    string desc = map.ContainsKey("description") && map["description"] != null ? Convert.ToString(map["description"]) : name;
                    if (string.IsNullOrEmpty(name) || string.Equals(name, "auto", StringComparison.OrdinalIgnoreCase)) continue;

                    AudioDeviceInfo info = new AudioDeviceInfo();
                    info.Name = name;
                    info.Description = string.IsNullOrWhiteSpace(desc) ? name : desc;
                    result.Add(info);
                }
            }
            catch
            {
            }
            finally
            {
                lock (_pendingSync)
                {
                    _pendingWaiters.Remove(reqId);
                    _pendingResponses.Remove(reqId);
                }
                waiter.Dispose();
            }

            return result;
        }

        public bool TrySetProperty(string propertyName, object value, int timeoutMs)
        {
            if (!IsRunning) return false;

            int reqId = Interlocked.Increment(ref _nextRequestId);
            ManualResetEventSlim waiter = new ManualResetEventSlim(false);
            lock (_pendingSync) { _pendingWaiters[reqId] = waiter; }

            try
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["command"] = new object[] { "set_property", propertyName, value };
                payload["request_id"] = reqId;
                if (!SendRawDictionary(payload)) return false;
                if (!waiter.Wait(timeoutMs)) return false;

                Dictionary<string, object> resp;
                lock (_pendingSync)
                {
                    if (!_pendingResponses.TryGetValue(reqId, out resp)) return false;
                    _pendingResponses.Remove(reqId);
                }
                if (resp != null)
                {
                    object errObj;
                    if (resp.TryGetValue("error", out errObj) && Convert.ToString(errObj) == "success")
                    {
                        return true;
                    }
                }
                return false;
            }
            finally
            {
                lock (_pendingSync)
                {
                    _pendingWaiters.Remove(reqId);
                    _pendingResponses.Remove(reqId);
                }
                waiter.Dispose();
            }
        }

        public bool TryGetDoubleProperty(string propertyName, int timeoutMs, out double value)
        {
            value = 0;
            if (!IsRunning) return false;

            int reqId = Interlocked.Increment(ref _nextRequestId);
            ManualResetEventSlim waiter = new ManualResetEventSlim(false);

            lock (_pendingSync)
            {
                _pendingWaiters[reqId] = waiter;
            }

            try
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["command"] = new object[] { "get_property", propertyName };
                payload["request_id"] = reqId;
                if (!SendRawDictionary(payload))
                {
                    return false;
                }

                if (!waiter.Wait(timeoutMs))
                {
                    return false;
                }

                Dictionary<string, object> resp;
                lock (_pendingSync)
                {
                    if (!_pendingResponses.TryGetValue(reqId, out resp))
                    {
                        return false;
                    }
                    _pendingResponses.Remove(reqId);
                }

                if (resp != null)
                {
                    object errObj;
                    if (resp.TryGetValue("error", out errObj) && Convert.ToString(errObj) == "success")
                    {
                        object dataObj;
                        if (resp.TryGetValue("data", out dataObj) && dataObj != null)
                        {
                            double parsed;
                            if (double.TryParse(Convert.ToString(dataObj, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
                            {
                                value = parsed;
                                return true;
                            }
                        }
                    }
                }
                return false;
            }
            finally
            {
                lock (_pendingSync)
                {
                    _pendingWaiters.Remove(reqId);
                    _pendingResponses.Remove(reqId);
                }
                waiter.Dispose();
            }
        }

        private bool EnsureRunning()
        {
            if (IsRunning && _pipe != null && _pipe.IsConnected) return true;
            return Start();
        }

        private void SendCommand(object[] commandArgs)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["command"] = commandArgs;
            SendRawDictionary(payload);
        }

        private bool SendRawDictionary(Dictionary<string, object> payload)
        {
            try
            {
                NamedPipeClientStream pipe = _pipe;
                if (pipe == null || !pipe.IsConnected) return false;

                lock (_writeSync)
                {
                    if (!pipe.IsConnected) return false;
                    string json = _writeSerializer.Serialize(payload) + "\n";
                    byte[] bytes = Encoding.UTF8.GetBytes(json);
                    pipe.Write(bytes, 0, bytes.Length);
                    pipe.Flush();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ReaderLoop(object state)
        {
            NamedPipeClientStream pipe = state as NamedPipeClientStream;
            if (pipe == null) return;

            JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
            List<byte> lineBuffer = new List<byte>(512);
            byte[] readBuf = new byte[4096];

            try
            {
                while (!_disposing && pipe.IsConnected)
                {
                    int bytesRead = pipe.Read(readBuf, 0, readBuf.Length);
                    if (bytesRead <= 0) break;

                    for (int i = 0; i < bytesRead; i++)
                    {
                        byte b = readBuf[i];
                        if (b == (byte)'\n')
                        {
                            if (lineBuffer.Count > 0)
                            {
                                string line = Encoding.UTF8.GetString(lineBuffer.ToArray()).Trim();
                                lineBuffer.Clear();
                                if (!string.IsNullOrEmpty(line))
                                {
                                    HandleIpcMessage(serializer, line);
                                }
                            }
                        }
                        else if (b != (byte)'\r')
                        {
                            lineBuffer.Add(b);
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                _running = false;
            }
        }

        private void HandleIpcMessage(JavaScriptSerializer serializer, string jsonLine)
        {
            try
            {
                Dictionary<string, object> msg = serializer.DeserializeObject(jsonLine) as Dictionary<string, object>;
                if (msg == null) return;

                object reqIdObj;
                if (msg.TryGetValue("request_id", out reqIdObj) && reqIdObj != null)
                {
                    int reqId;
                    if (int.TryParse(Convert.ToString(reqIdObj, CultureInfo.InvariantCulture), out reqId))
                    {
                        ManualResetEventSlim waiter = null;
                        lock (_pendingSync)
                        {
                            if (_pendingWaiters.TryGetValue(reqId, out waiter))
                            {
                                _pendingResponses[reqId] = msg;
                            }
                        }
                        if (waiter != null)
                        {
                            waiter.Set();
                            return;
                        }
                    }
                }

                object eventObj;
                if (!msg.TryGetValue("event", out eventObj) || eventObj == null) return;
                string evName = Convert.ToString(eventObj);

                if (string.Equals(evName, "property-change", StringComparison.Ordinal))
                {
                    string name = msg.ContainsKey("name") ? Convert.ToString(msg["name"]) : string.Empty;
                    object dataObj;
                    msg.TryGetValue("data", out dataObj);

                    if (string.Equals(name, "time-pos", StringComparison.Ordinal))
                    {
                        double pos;
                        if (TryToDouble(dataObj, out pos))
                        {
                            Action<double> handler = PositionChanged;
                            if (handler != null) handler(pos);
                        }
                    }
                    else if (string.Equals(name, "duration", StringComparison.Ordinal))
                    {
                        double dur;
                        if (TryToDouble(dataObj, out dur))
                        {
                            Action<double> handler = DurationChanged;
                            if (handler != null) handler(dur);
                        }
                    }
                    else if (string.Equals(name, "demuxer-cache-time", StringComparison.Ordinal))
                    {
                        double ct;
                        if (TryToDouble(dataObj, out ct))
                        {
                            Action<double> handler = CacheTimeChanged;
                            if (handler != null) handler(ct);
                        }
                    }
                    else if (string.Equals(name, "pause", StringComparison.Ordinal))
                    {
                        if (dataObj is bool)
                        {
                            _paused = (bool)dataObj;
                            Action<bool> handler = PauseChanged;
                            if (handler != null) handler((bool)dataObj);
                        }
                    }
                    else if (string.Equals(name, "paused-for-cache", StringComparison.Ordinal))
                    {
                        if (dataObj is bool)
                        {
                            Action<bool> handler = BufferingChanged;
                            if (handler != null) handler((bool)dataObj);
                        }
                    }
                }
                else if (string.Equals(evName, "end-file", StringComparison.Ordinal))
                {
                    string reason = msg.ContainsKey("reason") ? Convert.ToString(msg["reason"]) : string.Empty;
                    if (string.Equals(reason, "eof", StringComparison.Ordinal))
                    {
                        Action handler = TrackEnded;
                        if (handler != null) handler();
                    }
                    else if (string.Equals(reason, "error", StringComparison.Ordinal))
                    {
                        string fileErr = msg.ContainsKey("file_error") ? Convert.ToString(msg["file_error"]) : "Ошибка воспроизведения mpv";
                        Action<string> errHandler = PlaybackError;
                        if (errHandler != null) errHandler(fileErr);
                    }
                }
            }
            catch
            {
            }
        }

        private static bool TryToDouble(object obj, out double val)
        {
            val = 0;
            if (obj == null) return false;
            return double.TryParse(Convert.ToString(obj, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out val);
        }

        private void CleanupProcessLocked()
        {
            _running = false;
            _paused = false;

            if (_pipe != null)
            {
                try
                {
                    if (_pipe.IsConnected)
                    {
                        byte[] quitBytes = Encoding.UTF8.GetBytes("{\"command\":[\"quit\"]}\n");
                        _pipe.Write(quitBytes, 0, quitBytes.Length);
                        _pipe.Flush();
                    }
                }
                catch { }
                try { _pipe.Dispose(); } catch { }
                _pipe = null;
            }

            if (_process != null)
            {
                try
                {
                    if (!_process.HasExited)
                    {
                        if (!_process.WaitForExit(600))
                        {
                            _process.Kill();
                            _process.WaitForExit(500);
                        }
                    }
                }
                catch { }
                try { _process.Dispose(); } catch { }
                _process = null;
            }
        }

        public void Dispose()
        {
            _disposing = true;
            CancelFade();
            lock (_procSync)
            {
                CleanupProcessLocked();
            }
        }
    }
}
