using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace FrostEyePlayer
{
    /// <summary>
    /// Attaches child processes (mpv.exe, yt-dlp.exe) to a Windows Job Object
    /// configured with JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE so they always exit
    /// immediately with EyePlayer and never keep playing music in the background.
    /// </summary>
    public static class ChildProcessJob
    {
        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string name);

        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr job, int infoType, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        private static readonly object _sync = new object();
        private static IntPtr _jobHandle = IntPtr.Zero;

        private static IntPtr EnsureJob()
        {
            lock (_sync)
            {
                if (_jobHandle != IntPtr.Zero) return _jobHandle;
                try
                {
                    IntPtr h = CreateJobObject(IntPtr.Zero, null);
                    if (h == IntPtr.Zero) return IntPtr.Zero;

                    JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;

                    int length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                    IntPtr ptr = Marshal.AllocHGlobal(length);
                    try
                    {
                        Marshal.StructureToPtr(info, ptr, false);
                        if (!SetInformationJobObject(h, JobObjectExtendedLimitInformation, ptr, (uint)length))
                        {
                            CloseHandle(h);
                            return IntPtr.Zero;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(ptr);
                    }
                    _jobHandle = h;
                }
                catch
                {
                    _jobHandle = IntPtr.Zero;
                }
                return _jobHandle;
            }
        }

        public static void Attach(Process proc)
        {
            if (proc == null) return;
            try
            {
                if (proc.HasExited) return;
                IntPtr job = EnsureJob();
                if (job == IntPtr.Zero) return;
                AssignProcessToJobObject(job, proc.Handle);
            }
            catch { }
        }

        public static void CleanupOrphans(string baseDir)
        {
            if (string.IsNullOrEmpty(baseDir)) return;
            string expectedMpv = string.Empty;
            string expectedYtdlp = string.Empty;
            try
            {
                expectedMpv = Path.GetFullPath(Path.Combine(baseDir, "bin", "mpv.exe"));
                expectedYtdlp = Path.GetFullPath(Path.Combine(baseDir, "bin", "yt-dlp.exe"));
            }
            catch { return; }

            foreach (string name in new string[] { "mpv", "yt-dlp" })
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName(name);
                    for (int i = 0; i < procs.Length; i++)
                    {
                        Process p = procs[i];
                        try
                        {
                            string path = p.MainModule != null ? Path.GetFullPath(p.MainModule.FileName) : string.Empty;
                            if (string.Equals(path, expectedMpv, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(path, expectedYtdlp, StringComparison.OrdinalIgnoreCase))
                            {
                                p.Kill();
                            }
                        }
                        catch { }
                        finally
                        {
                            try { p.Dispose(); } catch { }
                        }
                    }
                }
                catch { }
            }
        }

        public static void CloseJob()
        {
            lock (_sync)
            {
                if (_jobHandle != IntPtr.Zero)
                {
                    try { CloseHandle(_jobHandle); } catch { }
                    _jobHandle = IntPtr.Zero;
                }
            }
        }
    }
}
