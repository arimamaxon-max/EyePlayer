using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FrostEyePlayer
{
    public enum HotkeyAction
    {
        PlayPause = 1,
        NextTrack = 2,
        PrevTrack = 3,
        VolumeUp = 4,
        VolumeDown = 5,
        MuteToggle = 6
    }

    public class GlobalHotkeys : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_NOREPEAT = 0x4000;

        private const uint VK_MEDIA_NEXT_TRACK = 0xB0;
        private const uint VK_MEDIA_PREV_TRACK = 0xB1;
        private const uint VK_MEDIA_PLAY_PAUSE = 0xB3;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly IntPtr _hwnd;
        private readonly Dictionary<int, HotkeyAction> _idToAction = new Dictionary<int, HotkeyAction>();
        private bool _registered = false;

        public event Action<HotkeyAction> HotkeyPressed;

        public GlobalHotkeys(IntPtr hwnd)
        {
            _hwnd = hwnd;
        }

        public void RegisterAll()
        {
            RegisterAll(null, true);
        }

        public void RegisterAll(Dictionary<string, HotkeyBinding> bindings, bool registerHardwareMediaKeys)
        {
            if (_hwnd == IntPtr.Zero) return;
            if (_registered) UnregisterAll();

            if (bindings != null)
            {
                RegisterCustom(101, bindings, "PlayPause", HotkeyAction.PlayPause);
                RegisterCustom(102, bindings, "NextTrack", HotkeyAction.NextTrack);
                RegisterCustom(103, bindings, "PrevTrack", HotkeyAction.PrevTrack);
                RegisterCustom(104, bindings, "VolumeUp", HotkeyAction.VolumeUp);
                RegisterCustom(105, bindings, "VolumeDown", HotkeyAction.VolumeDown);
                RegisterCustom(106, bindings, "MuteToggle", HotkeyAction.MuteToggle);
            }
            else
            {
                TryRegister(101, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Space, HotkeyAction.PlayPause);
                TryRegister(102, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Right, HotkeyAction.NextTrack);
                TryRegister(103, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Left, HotkeyAction.PrevTrack);
                TryRegister(104, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Up, HotkeyAction.VolumeUp);
                TryRegister(105, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Down, HotkeyAction.VolumeDown);
                TryRegister(106, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.M, HotkeyAction.MuteToggle);
            }

            if (registerHardwareMediaKeys)
            {
                TryRegister(201, MOD_NOREPEAT, VK_MEDIA_PLAY_PAUSE, HotkeyAction.PlayPause);
                TryRegister(202, MOD_NOREPEAT, VK_MEDIA_NEXT_TRACK, HotkeyAction.NextTrack);
                TryRegister(203, MOD_NOREPEAT, VK_MEDIA_PREV_TRACK, HotkeyAction.PrevTrack);
            }

            _registered = true;
        }

        private void RegisterCustom(int id, Dictionary<string, HotkeyBinding> bindings, string key, HotkeyAction action)
        {
            HotkeyBinding b;
            if (bindings.TryGetValue(key, out b) && b != null && b.KeyCode != 0)
            {
                TryRegister(id, ((uint)b.Modifiers) | MOD_NOREPEAT, (uint)b.KeyCode, action);
            }
        }

        public void UnregisterAll()
        {
            if (_hwnd == IntPtr.Zero) return;
            foreach (int id in _idToAction.Keys)
            {
                try { UnregisterHotKey(_hwnd, id); } catch { }
            }
            _idToAction.Clear();
            _registered = false;
        }

        public bool ProcessMessage(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                HotkeyAction action;
                if (_idToAction.TryGetValue(id, out action))
                {
                    Action<HotkeyAction> handler = HotkeyPressed;
                    if (handler != null)
                    {
                        handler(action);
                    }
                    return true;
                }
            }
            return false;
        }

        private void TryRegister(int id, uint modifiers, uint vk, HotkeyAction action)
        {
            try
            {
                if (RegisterHotKey(_hwnd, id, modifiers, vk))
                {
                    _idToAction[id] = action;
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            UnregisterAll();
        }
    }
}
