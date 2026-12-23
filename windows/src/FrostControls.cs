using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace FrostEyePlayer
{
    public static class FrostPalette
    {
        public static bool IsCrimson(string theme)
        {
            return string.Equals(theme, "crimson", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsObsidian(string theme)
        {
            return string.Equals(theme, "obsidian", StringComparison.OrdinalIgnoreCase);
        }

        public static Color Accent(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(232, 236, 244);
            return IsCrimson(theme) ? Color.FromArgb(239, 68, 68) : Color.FromArgb(125, 211, 252);
        }

        public static Color AccentSoft(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(248, 250, 252);
            return IsCrimson(theme) ? Color.FromArgb(254, 202, 202) : Color.FromArgb(224, 242, 254);
        }

        public static Color FestiveGold(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(236, 228, 200);
            return IsCrimson(theme) ? Color.FromArgb(248, 113, 113) : Color.FromArgb(253, 224, 138);
        }

        public static Color TextPrimary
        {
            get { return Color.FromArgb(245, 247, 250); }
        }

        public static Color TextSecondary
        {
            get { return Color.FromArgb(138, 147, 165); }
        }

        public static Color GlassCardBg(string theme, int alpha)
        {
            if (IsObsidian(theme)) return Color.FromArgb(alpha, 12, 12, 15);
            return IsCrimson(theme) ? Color.FromArgb(alpha, 14, 10, 13) : Color.FromArgb(alpha, 12, 14, 20);
        }

        public static Color SearchBg(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(19, 19, 23);
            return IsCrimson(theme) ? Color.FromArgb(24, 17, 21) : Color.FromArgb(20, 23, 32);
        }

        public static Color WindowBg(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(6, 6, 8);
            return IsCrimson(theme) ? Color.FromArgb(5, 4, 6) : Color.FromArgb(5, 6, 9);
        }

        public static Color GlassCardBorder(int alpha)
        {
            return Color.FromArgb(alpha, 255, 255, 255);
        }
    }

    public static class FrostPaintHelper
    {
        public static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public static class StartupHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "FrostEyePlayer";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetAutoStartEnabled(bool enabled, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true) ?? Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null) return false;
                    if (enabled)
                    {
                        if (string.IsNullOrEmpty(exePath)) return false;
                        key.SetValue(ValueName, string.Format("\"{0}\" --minimized", exePath));
                    }
                    else
                    {
                        if (key.GetValue(ValueName) != null)
                        {
                            key.DeleteValue(ValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
