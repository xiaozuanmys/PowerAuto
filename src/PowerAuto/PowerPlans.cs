using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PowerAuto
{
    internal sealed class PowerPlan
    {
        public Guid Guid;
        public string Name;
        public override string ToString() { return Name; }
    }

    internal static class PowerPlans
    {
        private const uint ACCESS_SCHEME = 16;
        private const uint ERROR_MORE_DATA = 234;

        [DllImport("powrprof.dll")]
        private static extern uint PowerEnumerate(IntPtr RootPowerKey, IntPtr SchemeGuid, IntPtr SubGroupOfPowerSettingsGuid,
                                                 uint AccessFlags, uint Index, IntPtr Buffer, ref uint BufferSize);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadFriendlyName(IntPtr RootPowerKey, ref Guid SchemeGuid,
                                                        IntPtr SubGroupOfPowerSettingsGuid, IntPtr PowerSettingGuid,
                                                        IntPtr Buffer, ref uint BufferSize);

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr UserRootPowerKey, out IntPtr ActivePolicyGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr UserRootPowerKey, ref Guid SchemeGuid);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        public static Guid GetActive()
        {
            IntPtr p;
            if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0 || p == IntPtr.Zero) return Guid.Empty;
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); }
            finally { LocalFree(p); }
        }

        public static bool SetActive(Guid guid)
        {
            Guid g = guid;
            return PowerSetActiveScheme(IntPtr.Zero, ref g) == 0;
        }

        public static List<PowerPlan> List()
        {
            var result = new List<PowerPlan>();
            uint index = 0;
            while (true)
            {
                uint size = 16;
                IntPtr buf = Marshal.AllocHGlobal(16);
                uint rc;
                try
                {
                    rc = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ACCESS_SCHEME, index, buf, ref size);
                    if (rc == ERROR_MORE_DATA)
                    {
                        Marshal.FreeHGlobal(buf);
                        buf = Marshal.AllocHGlobal((int)size);
                        rc = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ACCESS_SCHEME, index, buf, ref size);
                    }
                    if (rc != 0) break;

                    Guid g = (Guid)Marshal.PtrToStructure(buf, typeof(Guid));
                    result.Add(new PowerPlan { Guid = g, Name = FriendlyName(g) });
                }
                finally { Marshal.FreeHGlobal(buf); }
                index++;
                if (index > 64) break;
            }
            return result;
        }

        private static string FriendlyName(Guid g)
        {
            try
            {
                uint size = 0;
                Guid gg = g;
                if (PowerReadFriendlyName(IntPtr.Zero, ref gg, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, ref size) != 0)
                    return g.ToString();

                IntPtr buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    if (PowerReadFriendlyName(IntPtr.Zero, ref gg, IntPtr.Zero, IntPtr.Zero, buf, ref size) != 0)
                        return g.ToString();
                    return Marshal.PtrToStringUni(buf) ?? g.ToString();
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { return g.ToString(); }
        }

        public static readonly Guid Saver = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a");
        public static readonly Guid Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        public static readonly Guid HighPerformance = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        public static readonly Guid UltimatePerformance = new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61");

        public static string NameOf(Guid g)
        {
            var list = List();
            foreach (var p in list) if (p.Guid == g) return p.Name;
            return g.ToString();
        }
    }
}
