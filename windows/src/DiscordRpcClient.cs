using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace FrostEyePlayer
{
    public class DiscordRpcClient : IDisposable
    {
        private readonly object _pipeSync = new object();
        private NamedPipeClientStream _pipe;
        private string _connectedClientId = string.Empty;
        private bool _handshakeOk = false;
        private DateTime _nextConnectAttemptUtc = DateTime.MinValue;
        private volatile bool _disposed = false;
        private volatile bool _forceReconnect = false;
        private int _nonce = 1;

        private bool _enabled = false;
        private string _clientId = string.Empty;
        private string _statusText = "Выключен";

        private string _lastSentKey = string.Empty;
        private DateTime _lastSentUtc = DateTime.MinValue;
        private int _pendingSend = 0;

        private TrackItem _curTrack;
        private bool _curPlaying = false;
        private bool _curPaused = false;
        private double _curPos = 0;
        private double _curDur = 0;

        public event Action StatusChanged;

        public string StatusText
        {
            get { return _statusText; }
        }

        private void SetStatus(string text)
        {
            string next = text ?? string.Empty;
            if (!string.Equals(_statusText, next, StringComparison.Ordinal))
            {
                _statusText = next;
                Action handler = StatusChanged;
                if (handler != null)
                {
                    try { handler(); } catch { }
                }
            }
        }

        public void Configure(bool enabled, string clientId)
        {
            string cleanId = clientId == null ? string.Empty : clientId.Trim();
            bool changed = (_enabled != enabled) || !string.Equals(_clientId, cleanId, StringComparison.Ordinal);
            _enabled = enabled;
            _clientId = cleanId;

            if (!enabled)
            {
                SetStatus("Выключен");
                if (changed) DisconnectAsync(true);
                return;
            }

            if (string.IsNullOrEmpty(_clientId))
            {
                SetStatus("Укажи App ID");
                if (changed) DisconnectAsync(true);
                return;
            }

            if (changed)
            {
                _forceReconnect = true;
                _nextConnectAttemptUtc = DateTime.MinValue;
                _lastSentKey = string.Empty;
                SetStatus("Подключение...");
                TriggerSend();
            }
        }

        public void UpdateActivity(TrackItem track, bool isPlaying, bool isPaused, double posSec, double durSec)
        {
            if (_disposed) return;
            _curTrack = track != null ? track.Clone() : null;
            _curPlaying = isPlaying;
            _curPaused = isPaused;
            _curPos = posSec;
            _curDur = durSec;

            if (!_enabled)
            {
                SetStatus("Выключен");
                return;
            }
            if (string.IsNullOrEmpty(_clientId))
            {
                SetStatus("Укажи App ID");
                return;
            }

            bool active = _curTrack != null && _curPlaying && !_curPaused;
            string key = active
                ? string.Format("{0}|1|{1}", _curTrack.VideoId, (long)(_curPos / 5.0))
                : "IDLE";

            if (string.Equals(key, _lastSentKey, StringComparison.Ordinal) && (DateTime.UtcNow - _lastSentUtc).TotalSeconds < 25)
            {
                return;
            }
            if (active && _lastSentKey.StartsWith(_curTrack.VideoId + "|1|", StringComparison.Ordinal) && (DateTime.UtcNow - _lastSentUtc).TotalSeconds < 5)
            {
                return;
            }

            _lastSentKey = key;
            _lastSentUtc = DateTime.UtcNow;
            TriggerSend();
        }

        private void TriggerSend()
        {
            if (_disposed) return;
            // Lock-free guard so the UI thread NEVER waits on _pipeSync while connecting to Discord IPC!
            if (Interlocked.CompareExchange(ref _pendingSend, 1, 0) != 0) return;

            Task.Run(delegate
            {
                try
                {
                    ProcessSend();
                }
                finally
                {
                    Interlocked.Exchange(ref _pendingSend, 0);
                }
            });
        }

        private void ProcessSend()
        {
            if (_disposed || !_enabled || string.IsNullOrEmpty(_clientId)) return;

            lock (_pipeSync)
            {
                if (_disposed) return;

                if (_forceReconnect)
                {
                    _forceReconnect = false;
                    ClosePipeLocked();
                }

                if (!EnsureConnectedLocked()) return;

                bool active = _curTrack != null && _curPlaying && !_curPaused;
                Dictionary<string, object> args = new Dictionary<string, object>();
                args["pid"] = Process.GetCurrentProcess().Id;

                if (active)
                {
                    string title = ClampStr(_curTrack.Title, 120, "Eye Audio");
                    string author = ClampStr(_curTrack.Author, 120, "YouTube Audio");

                    Dictionary<string, object> activity = new Dictionary<string, object>();
                    activity["type"] = 2; // Listening
                    activity["details"] = title;
                    activity["state"] = author;

                    long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    long startUnix = nowUnix - Math.Max(0L, (long)_curPos);
                    Dictionary<string, object> ts = new Dictionary<string, object>();
                    ts["start"] = startUnix;
                    if (_curDur > _curPos + 1.0)
                    {
                        ts["end"] = startUnix + (long)_curDur;
                    }
                    activity["timestamps"] = ts;

                    if (!string.IsNullOrEmpty(_curTrack.VideoId))
                    {
                        Dictionary<string, object> assets = new Dictionary<string, object>();
                        assets["large_image"] = "https://i.ytimg.com/vi/" + _curTrack.VideoId + "/mqdefault.jpg";
                        assets["large_text"] = "EyePlayer";
                        activity["assets"] = assets;
                    }

                    args["activity"] = activity;
                }
                else
                {
                    args["activity"] = null;
                }

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["cmd"] = "SET_ACTIVITY";
                payload["args"] = args;
                payload["nonce"] = (_nonce++).ToString();

                if (!WriteFrameLocked(1, payload))
                {
                    ClosePipeLocked();
                    SetStatus("Discord не запущен");
                    return;
                }

                string resp = ReadFrameLocked();
                if (resp != null)
                {
                    if (resp.IndexOf("\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        SetStatus("Ошибка Discord RPC");
                    }
                    else
                    {
                        SetStatus("Подключён к Discord");
                    }
                }
            }
        }

        private bool EnsureConnectedLocked()
        {
            if (_pipe != null && _pipe.IsConnected && _handshakeOk &&
                string.Equals(_connectedClientId, _clientId, StringComparison.Ordinal))
            {
                return true;
            }

            if (DateTime.UtcNow < _nextConnectAttemptUtc)
            {
                return false;
            }
            _nextConnectAttemptUtc = DateTime.UtcNow.AddSeconds(12);
            ClosePipeLocked();

            bool sawAccessDenied = false;

            for (int i = 0; i < 10; i++)
            {
                if (_disposed) return false;
                NamedPipeClientStream pipe = null;
                try
                {
                    pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut);
                    pipe.Connect(80);
                    if (!pipe.IsConnected)
                    {
                        pipe.Dispose();
                        continue;
                    }

                    _pipe = pipe;
                    Dictionary<string, object> hs = new Dictionary<string, object>();
                    hs["v"] = 1;
                    hs["client_id"] = _clientId;
                    if (!WriteFrameLocked(0, hs))
                    {
                        ClosePipeLocked();
                        continue;
                    }

                    string reply = ReadFrameLocked();
                    if (!string.IsNullOrEmpty(reply) && reply.IndexOf("\"READY\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _handshakeOk = true;
                        _connectedClientId = _clientId;
                        SetStatus("Подключён к Discord");
                        return true;
                    }
                    if (!string.IsNullOrEmpty(reply) && reply.IndexOf("4000", StringComparison.Ordinal) >= 0)
                    {
                        SetStatus("Неверный App ID");
                        ClosePipeLocked();
                        return false;
                    }
                    ClosePipeLocked();
                }
                catch (UnauthorizedAccessException)
                {
                    sawAccessDenied = true;
                    if (pipe != null) { try { pipe.Dispose(); } catch { } }
                    _pipe = null;
                }
                catch
                {
                    if (pipe != null) { try { pipe.Dispose(); } catch { } }
                    _pipe = null;
                }
            }

            SetStatus(sawAccessDenied ? "Нет доступа (Discord от админа)" : "Discord не запущен");
            return false;
        }

        private bool WriteFrameLocked(int opcode, Dictionary<string, object> obj)
        {
            try
            {
                if (_pipe == null || !_pipe.IsConnected) return false;
                JavaScriptSerializer serializer = SettingsStore.CreateSerializer();
                string json = serializer.Serialize(obj);
                byte[] body = Encoding.UTF8.GetBytes(json);
                byte[] header = new byte[8];
                WriteInt32LE(header, 0, opcode);
                WriteInt32LE(header, 4, body.Length);
                _pipe.Write(header, 0, 8);
                _pipe.Write(body, 0, body.Length);
                _pipe.Flush();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private string ReadFrameLocked()
        {
            try
            {
                if (_pipe == null || !_pipe.IsConnected) return null;
                byte[] header = ReadExactLocked(8);
                if (header == null) return null;
                int len = ReadInt32LE(header, 4);
                if (len <= 0 || len > 1048576) return null;
                byte[] body = ReadExactLocked(len);
                if (body == null) return null;
                return Encoding.UTF8.GetString(body);
            }
            catch
            {
                return null;
            }
        }

        private byte[] ReadExactLocked(int count)
        {
            byte[] buf = new byte[count];
            int total = 0;
            while (total < count)
            {
                int n = _pipe.Read(buf, total, count - total);
                if (n <= 0) return null;
                total += n;
            }
            return buf;
        }

        private void DisconnectAsync(bool clearFirst)
        {
            Task.Run(delegate
            {
                lock (_pipeSync)
                {
                    if (clearFirst && _pipe != null && _pipe.IsConnected && _handshakeOk)
                    {
                        Dictionary<string, object> args = new Dictionary<string, object>();
                        args["pid"] = Process.GetCurrentProcess().Id;
                        args["activity"] = null;
                        Dictionary<string, object> payload = new Dictionary<string, object>();
                        payload["cmd"] = "SET_ACTIVITY";
                        payload["args"] = args;
                        payload["nonce"] = (_nonce++).ToString();
                        WriteFrameLocked(1, payload);
                    }
                    ClosePipeLocked();
                }
            });
        }

        private void ClosePipeLocked()
        {
            _handshakeOk = false;
            _connectedClientId = string.Empty;
            if (_pipe != null)
            {
                try { _pipe.Dispose(); } catch { }
                _pipe = null;
            }
        }

        private static string ClampStr(string raw, int maxLen, string fallback)
        {
            string s = string.IsNullOrWhiteSpace(raw) ? fallback : raw.Trim();
            if (s.Length < 2) s = s + " ";
            if (s.Length > maxLen) s = s.Substring(0, maxLen);
            return s;
        }

        private static void WriteInt32LE(byte[] buf, int offset, int val)
        {
            buf[offset] = (byte)(val & 0xFF);
            buf[offset + 1] = (byte)((val >> 8) & 0xFF);
            buf[offset + 2] = (byte)((val >> 16) & 0xFF);
            buf[offset + 3] = (byte)((val >> 24) & 0xFF);
        }

        private static int ReadInt32LE(byte[] buf, int offset)
        {
            return buf[offset] | (buf[offset + 1] << 8) | (buf[offset + 2] << 16) | (buf[offset + 3] << 24);
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_pipeSync)
            {
                if (_pipe != null && _pipe.IsConnected && _handshakeOk)
                {
                    Dictionary<string, object> args = new Dictionary<string, object>();
                    args["pid"] = Process.GetCurrentProcess().Id;
                    args["activity"] = null;
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    payload["cmd"] = "SET_ACTIVITY";
                    payload["args"] = args;
                    payload["nonce"] = (_nonce++).ToString();
                    WriteFrameLocked(1, payload);
                }
                ClosePipeLocked();
            }
        }
    }
}
