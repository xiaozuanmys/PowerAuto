using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PowerAuto
{
    internal static class Native
    {
        // ---------- idle ----------
        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        public static double IdleSeconds()
        {
            var li = new LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref li)) return 0;
            uint now = (uint)Environment.TickCount;
            uint diff = now - li.dwTime;   // unsigned arithmetic: wrap-safe
            if (diff > 3600u * 1000u * 24u * 7u) diff = 0; // bogus value guard
            return diff / 1000.0;
        }

        // ---------- cpu ----------
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
            public ulong Value { get { return ((ulong)dwHighDateTime << 32) | dwLowDateTime; } }
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        internal sealed class CpuMeter
        {
            private ulong prevIdle, prevBusy;

            public double Sample()
            {
                FILETIME idle, kernel, user;
                if (!GetSystemTimes(out idle, out kernel, out user)) return 0;

                ulong i = idle.Value;
                ulong total = kernel.Value + user.Value;     // kernel includes idle
                ulong busy = total - i;

                if (prevBusy == 0 && prevIdle == 0)
                {
                    prevIdle = i; prevBusy = busy;
                    return 0;
                }

                ulong di = i - prevIdle;
                ulong db = busy - prevBusy;
                prevIdle = i; prevBusy = busy;

                ulong d = di + db;
                if (d == 0) return 0;
                double pct = 100.0 * db / d;
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                return pct;
            }
        }

        // ---------- gpu (PDH) ----------
        private const uint PDH_FMT_DOUBLE = 0x00000200;
        private const uint PDH_MORE_DATA = 0x800007D2;

        [StructLayout(LayoutKind.Sequential)]
        private struct PDH_FMT_COUNTERVALUE
        {
            public uint CStatus;
            public double doubleValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PDH_FMT_COUNTERVALUE_ITEM_W
        {
            public IntPtr szName;
            public PDH_FMT_COUNTERVALUE FmtValue;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string szDataSource, IntPtr dwUserData, out IntPtr phQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr hQuery);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr hQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize,
                                                              out uint lpdwItemCount, IntPtr ItemBuffer);

        internal sealed class GpuMeter
        {
            private IntPtr query = IntPtr.Zero;
            private IntPtr counter = IntPtr.Zero;

            public bool Open()
            {
                if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) return false;
                // English counter path works on localized Windows too
                uint rc = PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter);
                if (rc != 0) { Close(); return false; }
                PdhCollectQueryData(query); // first sample, array counters need 2
                return true;
            }

            public void Close()
            {
                if (query != IntPtr.Zero) { try { PdhCloseQuery(query); } catch { } }
                query = IntPtr.Zero; counter = IntPtr.Zero;
            }

            /// <summary>returns [gpu3d, videoDecode], both 0..100</summary>
            public void Sample(out double gpu3d, out double videoDecode)
            {
                gpu3d = 0; videoDecode = 0;
                if (query == IntPtr.Zero) return;
                if (PdhCollectQueryData(query) != 0) return;

                uint size = 0, count = 0;
                uint rc = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, out count, IntPtr.Zero);
                if (rc != PDH_MORE_DATA || size == 0) return;

                IntPtr buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    rc = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, out count, buf);
                    if (rc != 0) return;

                    int itemSize = Marshal.SizeOf(typeof(PDH_FMT_COUNTERVALUE_ITEM_W));
                    double sum3d = 0, sumVideo = 0;

                    for (int n = 0; n < (int)count; n++)
                    {
                        IntPtr itemPtr = new IntPtr(buf.ToInt64() + (long)n * itemSize);
                        PDH_FMT_COUNTERVALUE_ITEM_W item =
                            (PDH_FMT_COUNTERVALUE_ITEM_W)Marshal.PtrToStructure(itemPtr, typeof(PDH_FMT_COUNTERVALUE_ITEM_W));

                        if (item.szName == IntPtr.Zero) continue;
                        string name = Marshal.PtrToStringUni(item.szName) ?? "";
                        double v = item.FmtValue.doubleValue;
                        if (v < 0 || double.IsNaN(v)) v = 0;

                        if (name.IndexOf("engtype_3d", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("engtype_compute", StringComparison.OrdinalIgnoreCase) >= 0)
                            sum3d += v;
                        else if (name.IndexOf("engtype_videodecode", StringComparison.OrdinalIgnoreCase) >= 0)
                            sumVideo += v;
                    }

                    gpu3d = Math.Min(100, sum3d);
                    videoDecode = Math.Min(100, sumVideo);
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
        }

        // ---------- foreground window ----------
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO mi);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hWnd, StringBuilder sb, int max);

        internal const uint MONITOR_DEFAULTTONEAREST = 2;

        internal sealed class ForegroundInfo
        {
            public string ProcessName = "";
            public string WindowClass = "";
            public string Title = "";
            public bool Fullscreen;
        }

        public static ForegroundInfo GetForeground()
        {
            var info = new ForegroundInfo();
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return info;

            var sb = new StringBuilder(256);
            GetClassNameW(h, sb, sb.Capacity);
            info.WindowClass = sb.ToString();
            if (info.WindowClass == "Progman" || info.WindowClass == "WorkerW" || info.WindowClass == "Shell_TrayWnd")
                return info;

            RECT wr;
            if (GetWindowRect(h, out wr))
            {
                IntPtr mon = MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST);
                var mi = new MONITORINFO();
                mi.cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO));
                if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
                {
                    RECT mr = mi.rcMonitor;
                    bool sameSize = Math.Abs(wr.Left - mr.Left) <= 2 && Math.Abs(wr.Top - mr.Top) <= 2 &&
                                    Math.Abs(wr.Right - mr.Right) <= 2 && Math.Abs(wr.Bottom - mr.Bottom) <= 2;
                    info.Fullscreen = sameSize;
                }
            }

            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid != 0)
            {
                try
                {
                    using (var p = Process.GetProcessById((int)pid))
                    {
                        info.ProcessName = p.ProcessName + ".exe";
                        info.Title = p.MainWindowTitle ?? "";
                    }
                }
                catch { }
            }
            return info;
        }

        public static bool IsProcessRunning(string exeName)
        {
            if (string.IsNullOrWhiteSpace(exeName)) return false;
            string n = exeName.Trim();
            if (!n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n += ".exe";
            n = n.Substring(0, n.Length - 4);
            try
            {
                var arr = Process.GetProcessesByName(n);
                bool any = arr.Length > 0;
                foreach (var p in arr) p.Dispose();
                return any;
            }
            catch { return false; }
        }

        public static bool IsOnAcPower()
        {
            PowerStatus ps = SystemInformation.PowerStatus;
            if (ps.BatteryChargeStatus == BatteryChargeStatus.NoSystemBattery) return true;
            return ps.PowerLineStatus == PowerLineStatus.Online;
        }
    }
}
