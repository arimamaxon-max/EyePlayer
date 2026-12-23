using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FrostEyePlayer
{
    public class SystemAudioMeter : IDisposable
    {
        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, [MarshalAs(UnmanagedType.IUnknown)] out object ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

            [PreserveSig]
            int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);

            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            [PreserveSig]
            int GetPeakValue(out float pfPeak);

            [PreserveSig]
            int GetMeteringChannelCount(out int pnChannelCount);

            [PreserveSig]
            int GetChannelsPeakValues(int u32ChannelCount, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] afPeakValues);
        }

        private static readonly Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        private const int CLSCTX_ALL = 23;

        private IMMDeviceEnumerator _enumerator;
        private IMMDevice _device;
        private IAudioMeterInformation _meter;
        private readonly float[] _channelBuf = new float[8];
        private readonly float[] _bands = new float[5];
        private readonly Stopwatch _reacquireWatch = new Stopwatch();
        private long _lastAcquireMs = -10000;
        private long _lastDevicePollMs = -10000;
        private string _currentDeviceId = string.Empty;
        private bool _disposed = false;

        public event Action<string, string> DefaultDeviceChanged;

        private float _level = 0f;
        private float _slowAvg = 0f;
        private float _bassPulse = 0f;
        private float _phase = 0f;
        private bool _meterActive = false;

        public float Level { get { return _level; } }
        public float BassPulse { get { return _bassPulse; } }
        public float Phase { get { return _phase; } }
        public bool IsMeterActive { get { return _meterActive; } }

        public float GetBand(int index)
        {
            if (index < 0 || index >= _bands.Length) return 0f;
            return _bands[index];
        }

        public SystemAudioMeter()
        {
            _reacquireWatch.Start();
            TryAcquireEndpoint(true);
        }

        private void TryAcquireEndpoint(bool force)
        {
            if (_disposed) return;
            long nowMs = _reacquireWatch.ElapsedMilliseconds;
            if (!force && (nowMs - _lastAcquireMs) < 3000) return;
            _lastAcquireMs = nowMs;

            ReleaseEndpoint();
            try
            {
                if (_enumerator == null)
                {
                    _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                }

                IMMDevice dev = null;
                int hr = _enumerator.GetDefaultAudioEndpoint(0, 1, out dev); // eRender (0), eMultimedia (1)
                if (hr != 0 || dev == null)
                {
                    if (dev != null) Marshal.ReleaseComObject(dev);
                    _meterActive = false;
                    return;
                }

                object iface = null;
                Guid iid = IID_IAudioMeterInformation;
                hr = dev.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out iface);
                if (hr != 0 || !(iface is IAudioMeterInformation))
                {
                    if (iface != null) Marshal.ReleaseComObject(iface);
                    Marshal.ReleaseComObject(dev);
                    _meterActive = false;
                    return;
                }

                _device = dev;
                _meter = (IAudioMeterInformation)iface;
                _meterActive = true;

                try
                {
                    string devId;
                    if (dev.GetId(out devId) == 0 && !string.IsNullOrEmpty(devId))
                    {
                        _currentDeviceId = devId;
                    }
                }
                catch
                {
                }
            }
            catch
            {
                ReleaseEndpoint();
                _meterActive = false;
            }
        }

        private void ReleaseEndpoint()
        {
            if (_meter != null)
            {
                try { Marshal.ReleaseComObject(_meter); } catch { }
                _meter = null;
            }
            if (_device != null)
            {
                try { Marshal.ReleaseComObject(_device); } catch { }
                _device = null;
            }
        }

        private void CheckDefaultDeviceChanged()
        {
            long nowMs = _reacquireWatch.ElapsedMilliseconds;
            if (nowMs - _lastDevicePollMs < 1200) return;
            _lastDevicePollMs = nowMs;

            try
            {
                if (_enumerator == null)
                {
                    _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                }

                IMMDevice dev = null;
                int hr = _enumerator.GetDefaultAudioEndpoint(0, 1, out dev);
                if (hr == 0 && dev != null)
                {
                    string newId = string.Empty;
                    int idHr = -1;
                    try
                    {
                        idHr = dev.GetId(out newId);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(dev);
                    }

                    if (idHr == 0 && !string.IsNullOrEmpty(newId))
                    {
                        if (string.IsNullOrEmpty(_currentDeviceId))
                        {
                            _currentDeviceId = newId;
                        }
                        else if (!string.Equals(_currentDeviceId, newId, StringComparison.OrdinalIgnoreCase))
                        {
                            string oldId = _currentDeviceId;
                            _currentDeviceId = newId;
                            TryAcquireEndpoint(true);
                            Action<string, string> handler = DefaultDeviceChanged;
                            if (handler != null) handler(oldId, newId);
                        }
                    }
                }
                else
                {
                    if (dev != null) Marshal.ReleaseComObject(dev);
                    if (!string.IsNullOrEmpty(_currentDeviceId))
                    {
                        string oldId = _currentDeviceId;
                        _currentDeviceId = string.Empty;
                        ReleaseEndpoint();
                        _meterActive = false;
                        Action<string, string> handler = DefaultDeviceChanged;
                        if (handler != null) handler(oldId, string.Empty);
                    }
                }
            }
            catch
            {
            }
        }

        public void Sample(float dt, bool isPlaying)
        {
            if (_disposed) return;
            if (dt <= 0.0001f || dt > 0.2f) dt = 0.016f;
            _phase += dt;

            CheckDefaultDeviceChanged();

            if (!isPlaying)
            {
                float decay = Math.Min(1f, dt * 10f);
                _level += (0f - _level) * decay;
                _slowAvg += (0f - _slowAvg) * decay;
                _bassPulse += (0f - _bassPulse) * decay;
                for (int i = 0; i < 5; i++)
                {
                    _bands[i] += (0f - _bands[i]) * decay;
                }
                return;
            }

            float peak = 0f;
            float left = 0f;
            float right = 0f;
            bool gotReading = false;

            if (_meter == null)
            {
                TryAcquireEndpoint(false);
            }

            if (_meter != null)
            {
                try
                {
                    int hr = _meter.GetPeakValue(out peak);
                    if (hr != 0)
                    {
                        TryAcquireEndpoint(true);
                    }
                    else
                    {
                        gotReading = true;
                        int chCount = 0;
                        if (_meter.GetMeteringChannelCount(out chCount) == 0 && chCount >= 2)
                        {
                            int readCh = Math.Min(chCount, _channelBuf.Length);
                            if (_meter.GetChannelsPeakValues(readCh, _channelBuf) == 0)
                            {
                                left = _channelBuf[0];
                                right = _channelBuf[1];
                            }
                            else
                            {
                                left = peak;
                                right = peak;
                            }
                        }
                        else
                        {
                            left = peak;
                            right = peak;
                        }
                    }
                }
                catch
                {
                    TryAcquireEndpoint(true);
                    gotReading = false;
                }
            }

            if (!gotReading)
            {
                // Reacquire periodically if endpoint changed or audio paused
                _meterActive = false;
                float fallback = (float)(Math.Sin(_phase * 4.8f) * 0.25 + 0.45);
                peak = fallback * 0.5f;
                left = peak;
                right = peak;
            }
            else
            {
                _meterActive = true;
            }

            float curvedPeak = Clamp01((float)Math.Pow(Clamp01(peak), 0.72));
            float curvedL = Clamp01((float)Math.Pow(Clamp01(left), 0.72));
            float curvedR = Clamp01((float)Math.Pow(Clamp01(right), 0.72));

            float rate = curvedPeak > _level ? Math.Min(1f, dt * 26f) : Math.Min(1f, dt * 9f);
            _level += (curvedPeak - _level) * rate;
            _slowAvg += (curvedPeak - _slowAvg) * Math.Min(1f, dt * 3.5f);

            float diff = Math.Max(0f, curvedPeak - _slowAvg) * 2.4f;
            float targetPulse = Clamp01(diff);
            float pulseRate = targetPulse > _bassPulse ? Math.Min(1f, dt * 30f) : Math.Min(1f, dt * 11f);
            _bassPulse += (targetPulse - _bassPulse) * pulseRate;

            float stereoDiff = Math.Abs(curvedL - curvedR);
            float mid = (curvedL + curvedR) * 0.5f;

            float[] targetBands = new float[5];
            targetBands[0] = Clamp01(curvedL * 0.65f + _bassPulse * 0.55f);
            targetBands[1] = Clamp01(mid * 0.80f + _bassPulse * 0.35f + (float)Math.Sin(_phase * 7.2f) * 0.06f * mid);
            targetBands[2] = Clamp01(_level * 0.92f + _bassPulse * 0.25f);
            targetBands[3] = Clamp01(mid * 0.72f + stereoDiff * 0.65f + (float)Math.Cos(_phase * 8.4f) * 0.06f * mid);
            targetBands[4] = Clamp01(curvedR * 0.65f + stereoDiff * 0.50f + _bassPulse * 0.22f);

            for (int i = 0; i < 5; i++)
            {
                float br = targetBands[i] > _bands[i] ? Math.Min(1f, dt * 28f) : Math.Min(1f, dt * 12f);
                _bands[i] += (targetBands[i] - _bands[i]) * br;
            }
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        public void Dispose()
        {
            _disposed = true;
            ReleaseEndpoint();
            if (_enumerator != null)
            {
                try { Marshal.ReleaseComObject(_enumerator); } catch { }
                _enumerator = null;
            }
        }
    }
}
