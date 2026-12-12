using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PowerAuto
{
    internal static class Program
    {
        [DllImport("kernel32.dll")] private static extern bool AttachConsole(int dwProcessId);
        private const int ATTACH_PARENT_PROCESS = -1;

        internal static bool DryRun;
        internal static bool ShowFlyoutOnStart;

        [STAThread]
        private static int Main(string[] args)
        {
            string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            DryRun = Array.IndexOf(args, "--dryrun") >= 0;
            ShowFlyoutOnStart = Array.IndexOf(args, "--show-flyout") >= 0;

            if (cmd == "--selftest" || cmd == "--status" || cmd == "--set" || cmd == "--help" || cmd == "-h"
                || cmd == "--install" || cmd == "--uninstall")
            {
                AttachConsole(ATTACH_PARENT_PROCESS);
                try { Console.OutputEncoding = Encoding.UTF8; } catch { }
                return RunConsole(cmd, args);
            }

            if (cmd == "--preview")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new PreviewHost(args.Length > 1 ? args[1].ToLowerInvariant() : "flyout"));
                return 0;
            }

            bool created;
            using (var mutex = new Mutex(true, @"Local\PowerAuto_SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("PowerAuto 已经在运行（看右下角托盘图标）。", "PowerAuto",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
            }
            return 0;
        }

        private static int RunConsole(string cmd, string[] args)
        {
            if (cmd == "--help" || cmd == "-h")
            {
                Console.WriteLine("PowerAuto —— 按负载自动切换 Windows 电源计划");
                Console.WriteLine();
                Console.WriteLine("  PowerAuto.exe                 启动托盘自动切换");
                Console.WriteLine("  PowerAuto.exe --status        打印当前计划和实时传感器");
                Console.WriteLine("  PowerAuto.exe --selftest [n]  采样 n 秒（默认 20）并打印每次判定，不切换");
                Console.WriteLine("  PowerAuto.exe --set saver|balanced|performance|ultimate   立即切换");
                Console.WriteLine("  PowerAuto.exe --install       安装到 %LOCALAPPDATA%\\Programs\\PowerAuto 并设开机自启");
                Console.WriteLine("  PowerAuto.exe --uninstall     卸载（移除自启、快捷方式和程序目录）");
                return 0;
            }

            if (cmd == "--install") return Installer.Install();
            if (cmd == "--uninstall") return Installer.Uninstall();

            var cfg = Config.Load();

            if (cmd == "--status")
            {
                PrintPlans(cfg);
                return 0;
            }

            if (cmd == "--set")
            {
                if (args.Length < 2) { Console.WriteLine("用法: --set saver|balanced|performance|ultimate"); return 2; }
                Guid g;
                switch (args[1].ToLowerInvariant())
                {
                    case "saver": case "节能": g = cfg.SaverGuid; break;
                    case "balanced": case "均衡": g = cfg.BalancedGuid; break;
                    case "performance": case "高性能": g = cfg.PerfGuid; break;
                    case "ultimate": case "卓越": g = PowerPlans.UltimatePerformance; break;
                    default: Console.WriteLine("未知计划: " + args[1]); return 2;
                }
                bool ok = PowerPlans.SetActive(g);
                Console.WriteLine((ok ? "已切换到 " : "切换失败: ") + PowerPlans.NameOf(g));
                return ok ? 0 : 1;
            }

            // --selftest
            int seconds = 20;
            if (args.Length > 1) int.TryParse(args[1], out seconds);
            if (seconds < 5) seconds = 5;

            PrintPlans(cfg);

            cfg.StartupGraceSeconds = 0;   // 自检时立即开始判定
            var engine = new AutoEngine(cfg);
            var cpuMeter = new Native.CpuMeter();
            var gpuMeter = new Native.GpuMeter();
            bool gpuOk = gpuMeter.Open();
            Console.WriteLine(gpuOk ? "GPU 计数器: OK" : "GPU 计数器: 不可用（只靠 CPU/全屏）");
            Console.WriteLine();
            Console.WriteLine(string.Format("{0,-8} {1,6} {2,6} {3,6} {4,8} {5,-16} {6}", "时间", "CPU%", "GPU%", "解码%", "空闲s", "前台", "判定"));
            Console.WriteLine(new string('-', 100));

            var end = DateTime.UtcNow.AddSeconds(seconds);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double lastPrint = -10;

            while (DateTime.UtcNow < end)
            {
                var s = new Sample();
                s.At = DateTime.Now;
                s.Cpu = cpuMeter.Sample();
                double g3 = 0, gv = 0;
                if (gpuOk) gpuMeter.Sample(out g3, out gv);
                s.Gpu = g3; s.VideoDecode = gv;
                s.IdleSeconds = Native.IdleSeconds();
                var fg = Native.GetForeground();
                s.Fullscreen = fg.Fullscreen;
                s.ForegroundExe = fg.ProcessName;
                s.ForegroundTitle = fg.Title;
                s.OnAc = Native.IsOnAcPower();
                foreach (var p in cfg.GameProcesses)
                    if (Native.IsProcessRunning(p)) { s.GameWhitelisted = true; break; }
                s.ActivePlan = PowerPlans.GetActive();

                engine.Add(s);
                if (s.ActivePlan != Guid.Empty && engine.ExpectedPlan != Guid.Empty && s.ActivePlan != engine.ExpectedPlan)
                {
                    engine.NoteExternalChange(s.ActivePlan);
                    engine.ExpectedPlan = s.ActivePlan;
                }

                var d = engine.Evaluate(s);

                if (sw.Elapsed.TotalSeconds - lastPrint >= 2.0 || d.WantSwitch)
                {
                    lastPrint = sw.Elapsed.TotalSeconds;
                    string fgText = string.IsNullOrEmpty(s.ForegroundExe) ? "-" : s.ForegroundExe + (s.Fullscreen ? "[全屏]" : "");
                    if (fgText.Length > 16) fgText = fgText.Substring(0, 16);
                    Console.WriteLine(string.Format("{0,-8} {1,6:F0} {2,6:F0} {3,6:F0} {4,8:F0} {5,-16} {6}",
                        s.At.ToString("HH:mm:ss"), s.Cpu, s.Gpu, s.VideoDecode, s.IdleSeconds, fgText,
                        AutoEngine.ModeName(d.Target) + " · " + d.Reason));
                }

                if (d.WantSwitch)
                {
                    Console.WriteLine("   >> dry-run: 会切到 " + AutoEngine.ModeName(d.Target) + "（" + d.Reason + "）");
                    engine.CurrentMode = d.Target;      // emulate so state machine keeps moving
                    engine.LastSwitchUtc = DateTime.UtcNow;
                    engine.LastReason = d.Reason;
                }

                Thread.Sleep(cfg.PollSeconds * 1000);
            }

            Console.WriteLine();
            Console.WriteLine("自检结束（dry-run，未改动任何电源计划）。");
            return 0;
        }

        private static void PrintPlans(Config cfg)
        {
            Console.WriteLine("PowerAuto  " + (Assembly.GetExecutingAssembly().GetName().Version));
            Console.WriteLine("配置: " + Config.FilePath);
            Console.WriteLine();

            Guid active = PowerPlans.GetActive();
            foreach (var p in PowerPlans.List())
            {
                string mark = p.Guid == active ? " *" : "  ";
                string role = "";
                if (p.Guid == cfg.SaverGuid) role = "  <- 节能";
                else if (p.Guid == cfg.BalancedGuid) role = "  <- 均衡";
                else if (p.Guid == cfg.PerformanceGuidSafe()) role = "  <- 高性能";
                Console.WriteLine(mark + " " + p.Name.PadRight(12) + " " + p.Guid + role);
            }
            Console.WriteLine();
            Console.WriteLine("当前活动计划: " + PowerPlans.NameOf(active) + "  (" + active + ")");
            Console.WriteLine("空闲判定: " + cfg.IdleSecondsToSaver + "s   CPU阈值(节能<)" + cfg.SaverCpuPercent +
                              "%   GPU阈值(节能<)" + cfg.SaverGpuPercent + "%   高性能 CPU>" + cfg.PerfCpuPercent +
                              "% GPU>" + cfg.PerfGpuPercent + "%");
            Console.WriteLine();
        }

        private static Guid PerformanceGuidSafe(this Config cfg)
        {
            Guid g;
            return Guid.TryParse(cfg.PerformancePlanGuid, out g) ? g : PowerPlans.HighPerformance;
        }
    }
}
