using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FrostEyePlayer
{
    public class VSyncFramePacer : IDisposable
    {
        public const uint WM_FROSTEYE_FRAME = 0x802A; // WM_APP + 42

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint uPeriod);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
        }

        private readonly IntPtr _hwnd;
        private readonly ManualResetEventSlim _activeGate = new ManualResetEventSlim(false);
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Thread _thread;
        private volatile bool _disposing = false;
        private volatile bool _ecoMode = false;
        private int _framePending = 0;
        private long _pendingSinceMs = 0;
        private bool _timerPeriodActive = false;
        private int _monitorRefreshHz = 60;
        private string _lastMonitorDevice = null;

        public int MonitorRefreshHz
        {
            get { return _monitorRefreshHz; }
        }

        public VSyncFramePacer(IntPtr hwnd)
        {
            _hwnd = hwnd;
            RefreshMonitorHz(hwnd);
            _thread = new Thread(PacerLoop);
            _thread.IsBackground = true;
            _thread.Priority = ThreadPriority.AboveNormal;
            _thread.Name = "EyePlayerVSyncPacer";
            _thread.Start();
        }

        public void RefreshMonitorHz(IntPtr hwnd)
        {
            try
            {
                string devName = null;
                if (hwnd != IntPtr.Zero)
                {
                    Screen scr = Screen.FromHandle(hwnd);
                    if (scr != null && !string.IsNullOrEmpty(scr.DeviceName))
                    {
                        devName = scr.DeviceName;
                    }
                }
                if (devName != null && string.Equals(devName, _lastMonitorDevice, StringComparison.Ordinal) && _monitorRefreshHz >= 60)
                {
                    return;
                }
                _lastMonitorDevice = devName;
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(devName, -1, ref dm) && dm.dmDisplayFrequency >= 60 && dm.dmDisplayFrequency <= 360)
                {
                    _monitorRefreshHz = dm.dmDisplayFrequency;
                    return;
                }
                if (devName != null)
                {
                    dm = new DEVMODE();
                    dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                    if (EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency >= 60 && dm.dmDisplayFrequency <= 360)
                    {
                        _monitorRefreshHz = dm.dmDisplayFrequency;
                        return;
                    }
                }
            }
            catch { }
            if (_monitorRefreshHz < 60) _monitorRefreshHz = 60;
        }

        public void SetEcoMode(bool eco)
        {
            _ecoMode = eco;
        }

        public void SetActive(bool active)
        {
            if (_disposing) return;
            if (active)
            {
                if (!_timerPeriodActive)
                {
                    try { timeBeginPeriod(1); } catch { }
                    _timerPeriodActive = true;
                }
                _activeGate.Set();
            }
            else
            {
                _activeGate.Reset();
                if (_timerPeriodActive)
                {
                    try { timeEndPeriod(1); } catch { }
                    _timerPeriodActive = false;
                }
            }
        }

        public void AcknowledgeFrame()
        {
            Interlocked.Exchange(ref _framePending, 0);
        }

        private void PacerLoop()
        {
            double lastPostMs = -1000.0;

            while (!_disposing)
            {
                try
                {
                    _activeGate.Wait();
                }
                catch
                {
                    break;
                }
                if (_disposing) break;

                // Wait for the previous frame's OnPaint to finish BEFORE asking for another,
                // giving Windows input queue clean breathing room so clicks/drags NEVER starve.
                if (Interlocked.CompareExchange(ref _framePending, 1, 1) != 0)
                {
                    long pendingAge = _clock.ElapsedMilliseconds - Interlocked.Read(ref _pendingSinceMs);
                    if (pendingAge > 250)
                    {
                        Interlocked.Exchange(ref _framePending, 0);
                    }
                    else
                    {
                        Thread.Sleep(2);
                        continue;
                    }
                }

                int hr = -1;
                try
                {
                    hr = DwmFlush();
                }
                catch
                {
                    hr = -1;
                }

                if (_disposing) break;

                double minFrameMs = _ecoMode ? 33.0 : (1000.0 / Math.Max(60, _monitorRefreshHz));
                double nowMs = _clock.Elapsed.TotalMilliseconds;
                double elapsed = nowMs - lastPostMs;
                if (hr != 0)
                {
                    int sleepMs = Math.Max(2, (int)Math.Floor(minFrameMs - elapsed));
                    Thread.Sleep(sleepMs);
                }
                else if (_ecoMode && elapsed < 32.0)
                {
                    int sleepMs = Math.Max(2, (int)Math.Floor(33.0 - elapsed));
                    Thread.Sleep(sleepMs);
                }
                else if (elapsed < (minFrameMs * 0.70))
                {
                    // Guard against rapid spurious DWM wakeups AND always yield to input queue!
                    Thread.Sleep(2);
                    continue;
                }

                if (_disposing || !_activeGate.IsSet) continue;

                // Small 1ms yield so UI thread drains queued mouse/click/scroll events cleanly.
                Thread.Sleep(1);

                if (_hwnd != IntPtr.Zero && Interlocked.CompareExchange(ref _framePending, 1, 0) == 0)
                {
                    long curMs = _clock.ElapsedMilliseconds;
                    Interlocked.Exchange(ref _pendingSinceMs, curMs);
                    lastPostMs = _clock.Elapsed.TotalMilliseconds;
                    if (!PostMessage(_hwnd, WM_FROSTEYE_FRAME, IntPtr.Zero, IntPtr.Zero))
                    {
                        Interlocked.Exchange(ref _framePending, 0);
                    }
                }
            }
        }

        public void Dispose()
        {
            _disposing = true;
            _activeGate.Set();
            try
            {
                if (_thread != null && _thread.IsAlive)
                {
                    _thread.Join(250);
                }
            }
            catch { }
            if (_timerPeriodActive)
            {
                try { timeEndPeriod(1); } catch { }
                _timerPeriodActive = false;
            }
            try { _activeGate.Dispose(); } catch { }
        }
    }
}
