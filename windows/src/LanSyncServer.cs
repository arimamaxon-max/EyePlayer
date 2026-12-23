using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FrostEyePlayer
{
    public sealed class LanSyncServer : IDisposable
    {
        public const int DiscoveryPort = 48721;

        private readonly AppSettings _settings;
        private string _snapshot;
        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private int _port;
        private string _lanIp = "127.0.0.1";
        private string _pin = "000000";

        public event Action<string> StatusChanged;

        public string LanIp { get { return _lanIp; } }
        public int Port { get { return _port; } }
        public string Pin { get { return _pin; } }
        public string HostPort { get { return string.Format("{0}:{1}", _lanIp, _port); } }

        public LanSyncServer(AppSettings settings, YouTubeAuth auth)
        {
            _settings = settings;
            
        }

        public bool Start()
        {
            try
            {
                _snapshot = BuildSyncPayloadJson();
                _lanIp = DetectLocalIpv4();
                Random rng = new Random();
                _pin = rng.Next(100000, 999999).ToString();

                _listener = new TcpListener(IPAddress.Any, 0);
                _listener.Start();
                _port = ((IPEndPoint)_listener.LocalEndpoint).Port;

                _cts = new CancellationTokenSource();
                CancellationToken ct = _cts.Token;
                Forget(Task.Run(() => AcceptLoopAsync(ct)));
                Forget(Task.Run(() => BroadcastLoopAsync(ct)));
                return true;
            }
            catch
            {
                return false;
            }
        }

        private async Task BroadcastLoopAsync(CancellationToken ct)
        {
            using (UdpClient udp = new UdpClient())
            {
                udp.EnableBroadcast = true;
                IPEndPoint ep = new IPEndPoint(IPAddress.Broadcast, DiscoveryPort);
                string msg = string.Format("EYESYNC|{0}|{1}|{2}", _lanIp, _port, _pin);
                byte[] bytes = Encoding.UTF8.GetBytes(msg);
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        await udp.SendAsync(bytes, bytes.Length, ep).ConfigureAwait(false);
                    }
                    catch { }
                    try { await Task.Delay(450, ct).ConfigureAwait(false); }
                    catch { break; }
                }
            }
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                TcpClient client = null;
                try
                {
                    client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    Forget(Task.Run(() => HandleClient(client)));
                }
                catch
                {
                    if (client != null) { try { client.Close(); } catch { } }
                    if (ct.IsCancellationRequested) break;
                }
            }
        }

        private static async void Forget(Task task)
        {
            try { await task.ConfigureAwait(false); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 8000;
                    NetworkStream stream = client.GetStream();
                    byte[] buf = new byte[4096];
                    int read = stream.Read(buf, 0, buf.Length);
                    if (read <= 0) return;

                    string reqText = Encoding.UTF8.GetString(buf, 0, read);
                    int nl = reqText.IndexOf('\n');
                    string reqLine = nl > 0 ? reqText.Substring(0, nl).Trim() : reqText.Trim();
                    string[] parts = reqLine.Split(' ');
                    string path = parts.Length >= 2 ? parts[1] : "/";

                    if (path.StartsWith("/sync", StringComparison.OrdinalIgnoreCase))
                    {
                        string providedPin = ExtractQueryParam(path, "pin");
                        if (!string.Equals(providedPin, _pin, StringComparison.Ordinal))
                        {
                            WriteHttpResponse(stream, "403 Forbidden", "application/json; charset=utf-8", "{\"error\":\"Неверный PIN\"}");
                            RaiseStatus("Отклонён запрос (неверный PIN)");
                            return;
                        }

                        string payloadJson = _snapshot;
                        WriteHttpResponse(stream, "200 OK", "application/json; charset=utf-8", payloadJson);
                        RaiseStatus("Синхронизация с телефоном выполнена!");
                        return;
                    }

                    string infoJson = string.Format("{{\"app\":\"Eye\",\"host\":\"{0}\",\"port\":{1}}}", _lanIp, _port);
                    WriteHttpResponse(stream, "200 OK", "application/json; charset=utf-8", infoJson);
                }
                catch
                {
                }
            }
        }

        private string BuildSyncPayloadJson()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            if (_settings != null)
            {
                root["theme"] = _settings.Theme ?? "obsidian";
                root["autoEq"] = _settings.AutoEqEnabled;
                root["studioSound"] = _settings.StudioSoundEnabled;
                root["crossfadeSec"] = _settings.CrossfadeSeconds;
                root["eqGains"] = _settings.EqGains ?? new double[5];
                root["playHistory"] = _settings.PlayHistory ?? new List<TrackItem>();
                root["savedTracks"] = _settings.SavedTracks ?? new List<TrackItem>();
                root["savedMixes"] = _settings.SavedMixes ?? new List<MixCard>();
                root["localPlaylists"] = _settings.LocalPlaylists ?? new List<LocalPlaylist>();
            }
            JavaScriptSerializer ser = SettingsStore.CreateSerializer();
            return ser.Serialize(root);
        }

        private static void WriteHttpResponse(NetworkStream stream, string status, string contentType, string body)
        {
            byte[] bodyBytes = Encoding.UTF8.GetBytes(body ?? string.Empty);
            string header = string.Format(
                "HTTP/1.1 {0}\r\nContent-Type: {1}\r\nContent-Length: {2}\r\nConnection: close\r\nAccess-Control-Allow-Origin: *\r\n\r\n",
                status, contentType, bodyBytes.Length);
            byte[] headBytes = Encoding.ASCII.GetBytes(header);
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(bodyBytes, 0, bodyBytes.Length);
            stream.Flush();
        }

        private static string ExtractQueryParam(string path, string key)
        {
            int q = path.IndexOf('?');
            if (q < 0) return string.Empty;
            string qs = path.Substring(q + 1);
            string[] pairs = qs.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                int eq = pairs[i].IndexOf('=');
                if (eq > 0)
                {
                    string k = pairs[i].Substring(0, eq);
                    if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                    {
                        return Uri.UnescapeDataString(pairs[i].Substring(eq + 1));
                    }
                }
            }
            return string.Empty;
        }

        private static string DetectLocalIpv4()
        {
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback || nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    string desc = (nic.Description ?? string.Empty).ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vpn") || desc.Contains("tap") || desc.Contains("tun") || desc.Contains("vmware") || desc.Contains("hyper-v")) continue;
                    IPInterfaceProperties props = nic.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            string ip = ua.Address.ToString();
                            if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172."))
                            {
                                return ip;
                            }
                        }
                    }
                }
            }
            catch { }
            return "127.0.0.1";
        }

        private void RaiseStatus(string msg)
        {
            Action<string> h = StatusChanged;
            if (h != null) h(msg);
        }

        public void Dispose()
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); _cts.Dispose(); } catch { }
                _cts = null;
            }
            if (_listener != null)
            {
                try { _listener.Stop(); } catch { }
                _listener = null;
            }
        }

        public static void ShowSyncDialog(IWin32Window owner, AppSettings settings, YouTubeAuth auth, string theme)
        {
            using (LanSyncServer server = new LanSyncServer(settings, auth))
            {
                if (!server.Start())
                {
                    MessageBox.Show(owner, "Не удалось запустить сервер синхронизации Wi-Fi.", "Eye", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                using (Form dlg = new Form())
                {
                    dlg.Text = "Синхронизация Eye с телефоном (Wi-Fi)";
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.StartPosition = FormStartPosition.CenterParent;
                    dlg.ClientSize = new Size(420, 265);
                    dlg.BackColor = Color.FromArgb(14, 15, 20);
                    dlg.ForeColor = Color.FromArgb(240, 244, 250);
                    dlg.Font = new Font("Segoe UI", 9.5f);

                    Label titleLbl = new Label();
                    titleLbl.Text = "Синхронизация ПК → Xiaomi / Android";
                    titleLbl.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
                    titleLbl.Location = new Point(20, 16);
                    titleLbl.Size = new Size(380, 24);
                    dlg.Controls.Add(titleLbl);

                    Label hintLbl = new Label();
                    hintLbl.Text = "Открой на телефоне: Настройки → «Синхронизация с ПК».\nТелефон сам найдёт ПК в общей сети Wi-Fi и перенесёт плейлисты, избранное, историю и настройки.";
                    hintLbl.ForeColor = Color.FromArgb(165, 175, 192);
                    hintLbl.Location = new Point(20, 44);
                    hintLbl.Size = new Size(380, 50);
                    dlg.Controls.Add(hintLbl);

                    Label addrLbl = new Label();
                    addrLbl.Text = "Адрес:  " + server.HostPort;
                    addrLbl.Font = new Font("Consolas", 11f, FontStyle.Bold);
                    addrLbl.Location = new Point(20, 102);
                    addrLbl.Size = new Size(380, 24);
                    dlg.Controls.Add(addrLbl);

                    Label pinLbl = new Label();
                    pinLbl.Text = "PIN:  " + server.Pin;
                    pinLbl.Font = new Font("Consolas", 18f, FontStyle.Bold);
                    pinLbl.ForeColor = FrostPalette.Accent(theme);
                    pinLbl.Location = new Point(20, 128);
                    pinLbl.Size = new Size(380, 34);
                    dlg.Controls.Add(pinLbl);

                    Label statusLbl = new Label();
                    statusLbl.Text = "Ожидание подключения телефона по Wi-Fi...";
                    statusLbl.ForeColor = Color.FromArgb(110, 231, 183);
                    statusLbl.Location = new Point(20, 172);
                    statusLbl.Size = new Size(380, 24);
                    dlg.Controls.Add(statusLbl);

                    Button copyBtn = new Button();
                    copyBtn.Text = "Копировать адрес";
                    copyBtn.FlatStyle = FlatStyle.Flat;
                    copyBtn.BackColor = Color.FromArgb(30, 34, 44);
                    copyBtn.ForeColor = Color.White;
                    copyBtn.Location = new Point(20, 212);
                    copyBtn.Size = new Size(160, 32);
                    copyBtn.Click += delegate
                    {
                        try { Clipboard.SetText(server.HostPort + " PIN " + server.Pin); } catch { }
                        statusLbl.Text = "Адрес и PIN скопированы в буфер!";
                    };
                    dlg.Controls.Add(copyBtn);

                    Button closeBtn = new Button();
                    closeBtn.Text = "Закрыть";
                    closeBtn.FlatStyle = FlatStyle.Flat;
                    closeBtn.BackColor = Color.FromArgb(44, 48, 60);
                    closeBtn.ForeColor = Color.White;
                    closeBtn.Location = new Point(280, 212);
                    closeBtn.Size = new Size(120, 32);
                    closeBtn.Click += delegate { dlg.Close(); };
                    dlg.Controls.Add(closeBtn);

                    server.StatusChanged += delegate(string s)
                    {
                        try
                        {
                            if (!dlg.IsDisposed && dlg.IsHandleCreated)
                            {
                                dlg.BeginInvoke(new Action(delegate { statusLbl.Text = s; }));
                            }
                        }
                        catch { }
                    };

                    dlg.ShowDialog(owner);
                }
            }
        }
    }
}
