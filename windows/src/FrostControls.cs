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
            if (IsObsidian(theme)) return Color.FromArgb(228, 234, 244);
            return IsCrimson(theme) ? Color.FromArgb(225, 68, 102) : Color.FromArgb(108, 198, 250);
        }

        public static Color AccentSoft(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(248, 250, 252);
            return IsCrimson(theme) ? Color.FromArgb(251, 207, 218) : Color.FromArgb(224, 242, 254);
        }

        public static Color FestiveGold(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(240, 224, 178);
            return IsCrimson(theme) ? Color.FromArgb(251, 146, 165) : Color.FromArgb(253, 224, 138);
        }

        public static Color TextPrimary
        {
            get { return Color.FromArgb(248, 250, 254); }
        }

        public static Color TextSecondary
        {
            get { return Color.FromArgb(166, 176, 194); }
        }

        public static Color GlassCardBg(string theme, int alpha)
        {
            if (IsObsidian(theme)) return Color.FromArgb(alpha, 15, 16, 22);
            return IsCrimson(theme) ? Color.FromArgb(alpha, 20, 13, 17) : Color.FromArgb(alpha, 14, 17, 25);
        }

        public static Color SearchBg(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(26, 28, 34);
            return IsCrimson(theme) ? Color.FromArgb(32, 22, 28) : Color.FromArgb(24, 30, 42);
        }

        public static Color WindowBg(string theme)
        {
            if (IsObsidian(theme)) return Color.FromArgb(6, 6, 9);
            return IsCrimson(theme) ? Color.FromArgb(9, 5, 8) : Color.FromArgb(6, 8, 13);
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
        private const string ValueName = "EyePlayer";
        private const string LegacyValueName = "FrostEyePlayer";

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName) ?? key.GetValue(LegacyValueName);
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
                    if (key.GetValue(LegacyValueName) != null)
                    {
                        key.DeleteValue(LegacyValueName, false);
                    }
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
