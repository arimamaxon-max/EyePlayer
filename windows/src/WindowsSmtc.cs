using System;
using System.Runtime.InteropServices;

#if HAS_WINRT
using Windows.Media;
using Windows.Storage.Streams;
#endif

namespace FrostEyePlayer
{
    public class WindowsSmtc : IDisposable
    {
        public event Action PlayRequested;
        public event Action PauseRequested;
        public event Action NextRequested;
        public event Action PrevRequested;

        public bool IsAvailable { get; private set; }

#if HAS_WINRT
        [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll", CharSet = CharSet.Unicode)]
        private static extern int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

        [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")]
        private static extern int WindowsDeleteString(IntPtr hstring);

        [DllImport("api-ms-win-core-winrt-l1-1-0.dll")]
        private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, [MarshalAs(UnmanagedType.IInspectable)] out object factory);

        [ComImport]
        [Guid("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a")]
        [InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        private interface ISystemMediaTransportControlsInterop
        {
            [PreserveSig]
            int GetForWindow([In] IntPtr appWindow, [In] ref Guid riid, [MarshalAs(UnmanagedType.IInspectable)] out object mediaTransportControl);
        }

        private SystemMediaTransportControls _smtc;
        private string _lastVideoId = string.Empty;
        private bool _enabled = true;
        private bool _disposed = false;

        public void Initialize(IntPtr hwnd)
        {
            if (_disposed || hwnd == IntPtr.Zero || _smtc != null) return;
            IntPtr hClass = IntPtr.Zero;
            try
            {
                const string className = "Windows.Media.SystemMediaTransportControls";
                if (WindowsCreateString(className, className.Length, out hClass) != 0) return;

                Guid iidInterop = new Guid("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a");
                object factoryObj = null;
                if (RoGetActivationFactory(hClass, ref iidInterop, out factoryObj) != 0) return;

                ISystemMediaTransportControlsInterop interop = factoryObj as ISystemMediaTransportControlsInterop;
                if (interop == null) return;

                Guid iidSmtc = new Guid("99FA3FF4-1742-42A6-902E-087D41F965EC");
                object smtcObj = null;
                int hr = interop.GetForWindow(hwnd, ref iidSmtc, out smtcObj);
                if (hr != 0) return;

                _smtc = smtcObj as SystemMediaTransportControls;
                if (_smtc == null) return;

                _smtc.IsEnabled = _enabled;
                _smtc.IsPlayEnabled = true;
                _smtc.IsPauseEnabled = true;
                _smtc.IsNextEnabled = true;
                _smtc.IsPreviousEnabled = true;
                _smtc.PlaybackStatus = MediaPlaybackStatus.Closed;
                _smtc.ButtonPressed += OnSmtcButtonPressed;

                IsAvailable = true;
            }
            catch
            {
                IsAvailable = false;
                _smtc = null;
            }
            finally
            {
                if (hClass != IntPtr.Zero)
                {
                    try { WindowsDeleteString(hClass); } catch { }
                }
            }
        }

        private void OnSmtcButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            try
            {
                if (args.Button == SystemMediaTransportControlsButton.Play)
                {
                    Action h = PlayRequested;
                    if (h != null) h();
                }
                else if (args.Button == SystemMediaTransportControlsButton.Pause)
                {
                    Action h = PauseRequested;
                    if (h != null) h();
                }
                else if (args.Button == SystemMediaTransportControlsButton.Next)
                {
                    Action h = NextRequested;
                    if (h != null) h();
                }
                else if (args.Button == SystemMediaTransportControlsButton.Previous)
                {
                    Action h = PrevRequested;
                    if (h != null) h();
                }
            }
            catch { }
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (_smtc == null) return;
            try
            {
                _smtc.IsEnabled = enabled;
                if (!enabled)
                {
                    _smtc.DisplayUpdater.ClearAll();
                    _smtc.DisplayUpdater.Update();
                }
            }
            catch { }
        }

        public void UpdateTrack(TrackItem track, bool isPlaying, bool isPaused)
        {
            if (_disposed || _smtc == null || !_enabled) return;
            try
            {
                if (track == null || !isPlaying)
                {
                    _smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
                    if (track == null)
                    {
                        _smtc.DisplayUpdater.ClearAll();
                        _smtc.DisplayUpdater.Update();
                        _lastVideoId = string.Empty;
                        return;
                    }
                }
                else
                {
                    _smtc.PlaybackStatus = isPaused ? MediaPlaybackStatus.Paused : MediaPlaybackStatus.Playing;
                }

                SystemMediaTransportControlsDisplayUpdater updater = _smtc.DisplayUpdater;
                updater.Type = MediaPlaybackType.Music;
                updater.MusicProperties.Title = track.Title ?? string.Empty;
                updater.MusicProperties.Artist = string.IsNullOrEmpty(track.Author) ? "YouTube Audio" : track.Author;
                updater.MusicProperties.AlbumTitle = "Eye Player";

                if (!string.Equals(_lastVideoId, track.VideoId, StringComparison.Ordinal))
                {
                    _lastVideoId = track.VideoId ?? string.Empty;
                    if (!string.IsNullOrEmpty(_lastVideoId))
                    {
                        try
                        {
                            Uri thumbUri = new Uri("https://i.ytimg.com/vi/" + _lastVideoId + "/mqdefault.jpg");
                            updater.Thumbnail = RandomAccessStreamReference.CreateFromUri(thumbUri);
                        }
                        catch { }
                    }
                }
                updater.Update();
            }
            catch { }
        }

        public void Dispose()
        {
            _disposed = true;
            if (_smtc != null)
            {
                try
                {
                    _smtc.ButtonPressed -= OnSmtcButtonPressed;
                    _smtc.DisplayUpdater.ClearAll();
                    _smtc.DisplayUpdater.Update();
                    _smtc.IsEnabled = false;
                }
                catch { }
                _smtc = null;
            }
            IsAvailable = false;
        }
#else
        public void Initialize(IntPtr hwnd) { IsAvailable = false; }
        public void SetEnabled(bool enabled) { }
        public void UpdateTrack(TrackItem track, bool isPlaying, bool isPaused) { }
        public void Dispose() { IsAvailable = false; }
#endif
    }
}
