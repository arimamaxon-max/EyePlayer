using System;
using System.Net;

namespace FrostEyePlayer
{
    internal static class NetProxy
    {
        public static string Effective(string configured)
        {
            if (!string.IsNullOrWhiteSpace(configured))
            {
                string trimmed = configured.Trim();
                if (trimmed.IndexOf("://", StringComparison.Ordinal) < 0)
                {
                    return "http://" + trimmed;
                }
                return trimmed;
            }

            try
            {
                IWebProxy sys = WebRequest.GetSystemWebProxy();
                if (sys != null)
                {
                    Uri target = new Uri("https://www.youtube.com/");
                    if (!sys.IsBypassed(target))
                    {
                        Uri p = sys.GetProxy(target);
                        if (p != null && !string.IsNullOrEmpty(p.Host) &&
                            !string.Equals(p.Host, target.Host, StringComparison.OrdinalIgnoreCase))
                        {
                            return "http://" + p.Host + ":" + p.Port;
                        }
                    }
                }
            }
            catch
            {
            }

            return string.Empty;
        }

        public static bool IsHttp(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return false;
            string s = p.Trim();
            return s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                   s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }
    }
}
