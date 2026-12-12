using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PowerAuto
{
    internal enum Mode { Saver = 0, Balanced = 1, Performance = 2 }

    internal sealed class Sample
    {
        public DateTime At;
        public double Cpu;
        public double Gpu;
        public double VideoDecode;
        public double IdleSeconds;
        public bool Fullscreen;
        public string ForegroundExe = "";
        public string ForegroundTitle = "";
        public bool GameWhitelisted;
        public bool OnAc = true;
        public Guid ActivePlan;
    }

    internal sealed class Decision
    {
        public Mode Target;
        public string Reason = "";
        public bool WantSwitch;
        public bool Override;
    }

    internal sealed class AutoEngine
    {
        private readonly Config cfg;
        private readonly List<Sample> history = new List<Sample>();
        private readonly object sync = new object();
        private readonly DateTime startedUtc = DateTime.UtcNow;

        private DateTime? quietSinceUtc;
        private DateTime? hotSinceUtc;

        public Mode CurrentMode = Mode.Balanced;
        public DateTime LastSwitchUtc = DateTime.MinValue;
        public string LastReason = "启动";
        public DateTime OverrideUntilUtc = DateTime.MinValue;
        public Guid ExpectedPlan = Guid.Empty;
        public Guid PinnedPlan = Guid.Empty;

        public AutoEngine(Config config)
        {
            cfg = config;
            ExpectedPlan = PowerPlans.GetActive();
        }

        /// <summary>按当前实际生效的计划来初始化状态，避免一启动就抢着切。</summary>
        public void AdoptActivePlan(Guid active)
        {
            if (active == Guid.Empty) return;
            if (active == cfg.SaverGuid) CurrentMode = Mode.Saver;
            else if (active == cfg.PerfGuid || active == PowerPlans.HighPerformance || active == PowerPlans.UltimatePerformance)
                CurrentMode = Mode.Performance;
            else if (active == cfg.BalancedGuid) CurrentMode = Mode.Balanced;
            else
            {
                // 用户用了别的（比如 PowerSwitcher 里选的自建计划） -> 先当手动接管
                NoteExternalChange(active);
                return;
            }
            ExpectedPlan = active;
            LastReason = "启动时沿用的计划：" + AutoEngine.ModeName(CurrentMode);
        }

        public void Add(Sample s)
        {
            lock (sync)
            {
                history.Add(s);
                int max = Math.Max(60, 1800 / Math.Max(1, cfg.PollSeconds)); // 保留约 30 分钟
                while (history.Count > max) history.RemoveAt(0);
            }
        }

        private List<Sample> Snapshot()
        {
            lock (sync) return new List<Sample>(history);
        }

        private double Avg(List<Sample> list, int count, Func<Sample, double> sel)
        {
            if (list.Count == 0) return 0;
            int start = Math.Max(0, list.Count - count);
            double sum = 0; int n = 0;
            for (int i = start; i < list.Count; i++) { sum += sel(list[i]); n++; }
            return n == 0 ? 0 : sum / n;
        }

        private double Max(List<Sample> list, int count, Func<Sample, double> sel)
        {
            if (list.Count == 0) return 0;
            int start = Math.Max(0, list.Count - count);
            double m = 0;
            for (int i = start; i < list.Count; i++) if (sel(list[i]) > m) m = sel(list[i]);
            return m;
        }

        public bool InOverride { get { return DateTime.UtcNow < OverrideUntilUtc; } }

        public void NoteExternalChange(Guid plan)
        {
            PinnedPlan = plan;
            OverrideUntilUtc = DateTime.UtcNow.AddMinutes(cfg.ManualOverrideMinutes);
            Log.Write("检测到外部手动切换电源计划 -> " + PowerPlans.NameOf(plan) +
                      "，自动接管暂停 " + cfg.ManualOverrideMinutes + " 分钟");
        }

        public void ClearOverride()
        {
            OverrideUntilUtc = DateTime.MinValue;
            PinnedPlan = Guid.Empty;
            ExpectedPlan = PowerPlans.GetActive();
            quietSinceUtc = null;
            hotSinceUtc = null;
            Log.Write("恢复自动切换");
        }

        public double CpuAvg(int seconds) { lock (sync) return Avg(history, Math.Max(1, seconds / cfg.PollSeconds), x => x.Cpu); }
        public double GpuAvg(int seconds) { lock (sync) return Avg(history, Math.Max(1, seconds / cfg.PollSeconds), x => x.Gpu); }

        public Decision Evaluate(Sample s)
        {
            var d = new Decision();
            var list = Snapshot();

            int winPerf = Math.Max(1, cfg.PerfHoldSeconds / Math.Max(1, cfg.PollSeconds));
            int win10 = Math.Max(1, 10 / Math.Max(1, cfg.PollSeconds));
            int winLong = Math.Max(1, 60 / Math.Max(1, cfg.PollSeconds));

            double cpuShort = Avg(list, Math.Max(2, winPerf), x => x.Cpu);
            double gpuShort = Avg(list, Math.Max(2, winPerf), x => x.Gpu);
            double cpuPeak = Max(list, win10, x => x.Cpu);
            double gpuPeak = Max(list, win10, x => x.Gpu);
            double cpu60 = Avg(list, winLong, x => x.Cpu);
            double gpu60 = Avg(list, winLong, x => x.Gpu);
            double video10 = Avg(list, win10, x => x.VideoDecode);

            // ================= 高性能条件 =================
            bool gpuHot = gpuShort >= cfg.PerfGpuPercent || gpuPeak >= cfg.PerfGpuPercent * 1.15;
            bool cpuHot = cpuShort >= cfg.PerfCpuPercent || cpuPeak >= cfg.PerfCpuPercent * 1.15;
            // 全屏 + 3D 占用才算游戏；全屏放视频（解码器忙、3D 不高）不算
            bool gameByFullscreen = cfg.DetectFullscreenGames && s.Fullscreen
                                    && gpuShort >= cfg.FullscreenGpuPercent && video10 < 2.0;
            bool gameByList = s.GameWhitelisted;

            bool perfWanted = cpuHot || gpuHot || gameByFullscreen || gameByList;
            bool perfInstant = s.Cpu >= cfg.PerfInstantCpuPercent || gpuPeak >= 85 || gameByList;

            if (perfWanted) hotSinceUtc = hotSinceUtc ?? DateTime.UtcNow;
            else hotSinceUtc = null;

            // ================= 节能条件 =================
            bool quiet = s.IdleSeconds >= cfg.IdleSecondsToSaver
                         && cpu60 <= cfg.SaverCpuPercent
                         && gpu60 <= cfg.SaverGpuPercent
                         && video10 < 2.0
                         && !perfWanted;

            if (quiet) quietSinceUtc = quietSinceUtc ?? DateTime.UtcNow;
            else quietSinceUtc = null;

            // ================= 判定 =================
            Mode target;
            string reason;

            if (perfWanted)
            {
                target = Mode.Performance;
                if (gameByList) reason = "白名单程序在运行";
                else if (gameByFullscreen) reason = string.Format("全屏 {0} · GPU {1:F0}%", s.ForegroundExe, gpuShort);
                else if (gpuHot) reason = string.Format("GPU {0:F0}% 高负载", gpuShort);
                else reason = string.Format("CPU {0:F0}% 高负载", cpuShort);
            }
            else if (CurrentMode == Mode.Performance &&
                     (DateTime.UtcNow - LastSwitchUtc).TotalSeconds < cfg.PerfReleaseSeconds)
            {
                target = Mode.Performance;
                reason = "高性能保持期（负载刚回落）";
            }
            else if (quiet)
            {
                target = Mode.Saver;
                reason = string.Format("空闲 {0:F0}s · CPU {1:F0}% · GPU {2:F0}%", s.IdleSeconds, cpu60, gpu60);
            }
            else
            {
                target = Mode.Balanced;
                if (s.IdleSeconds < cfg.IdleSecondsToSaver && !quiet)
                    reason = string.Format("使用中（空闲 {0:F0}s，CPU {1:F0}%）", s.IdleSeconds, cpuShort);
                else
                    reason = string.Format("低负载但未达节能条件（CPU {0:F0}% / GPU {1:F0}%）", cpu60, gpu60);
            }

            d.Target = target;
            d.Reason = reason;

            // 手动接管：什么都不做
            if (InOverride)
            {
                d.Override = true;
                d.Target = CurrentMode;
                d.Reason = LastReason;
                return d;
            }

            // 启动静默期（让传感器预热，别在开机瞬间抢切换）
            if ((DateTime.UtcNow - startedUtc).TotalSeconds < cfg.StartupGraceSeconds)
            {
                d.Reason = reason + "（启动静默期内）";
                return d;
            }

            if (target == CurrentMode) return d;

            // 高性能需要持续确认（瞬时爆破 / 白名单 / 全屏游戏 例外）
            if (target == Mode.Performance && !perfInstant && !gameByList && !gameByFullscreen)
            {
                if (hotSinceUtc == null || (DateTime.UtcNow - hotSinceUtc.Value).TotalSeconds < cfg.PerfHoldSeconds)
                {
                    d.Reason = reason + "（确认持续负载中）";
                    return d;
                }
            }

            // 节能需要安静持续
            if (target == Mode.Saver)
            {
                if (quietSinceUtc == null || (DateTime.UtcNow - quietSinceUtc.Value).TotalSeconds < cfg.SaverHoldSeconds)
                {
                    d.Reason = reason + "（等待静默保持）";
                    return d;
                }
            }

            // 切换节流；从节能唤醒、或拉高性能 不受节流限制
            double sinceSwitch = LastSwitchUtc == DateTime.MinValue ? 1e9 : (DateTime.UtcNow - LastSwitchUtc).TotalSeconds;
            bool wakeFromSaver = CurrentMode == Mode.Saver && s.IdleSeconds < 3;
            if (sinceSwitch < cfg.MinSecondsBetweenSwitches && !wakeFromSaver && target != Mode.Performance)
            {
                d.Reason = reason + "（切换节流）";
                return d;
            }

            d.WantSwitch = true;
            return d;
        }

        public bool Apply(Mode m, string reason)
        {
            Guid g = cfg.GuidFor(m);
            bool ok = PowerPlans.SetActive(g);
            if (ok)
            {
                CurrentMode = m;
                LastSwitchUtc = DateTime.UtcNow;
                LastReason = reason;
                ExpectedPlan = g;
                Log.Write(string.Format("[切换] -> {0}   {1}", ModeName(m), reason));
            }
            else
            {
                Log.Write("[错误] 切换电源计划失败: " + g);
                ExpectedPlan = PowerPlans.GetActive();
            }
            return ok;
        }

        public static string ModeName(Mode m)
        {
            switch (m)
            {
                case Mode.Saver: return "节能";
                case Mode.Performance: return "高性能";
                default: return "均衡";
            }
        }
    }

    internal static class Log
    {
        private static readonly object sync = new object();
        private static bool enabled = true;

        public static void SetEnabled(bool on) { enabled = on; }

        public static string FilePath { get { return Path.Combine(Config.Dir, "powerauto.log"); } }

        public static void Write(string msg)
        {
            if (!enabled) return;
            try
            {
                lock (sync)
                {
                    Directory.CreateDirectory(Config.Dir);
                    if (File.Exists(FilePath))
                    {
                        var fi = new FileInfo(FilePath);
                        if (fi.Length > 1024 * 512)
                        {
                            string old = FilePath + ".1";
                            try { if (File.Exists(old)) File.Delete(old); } catch { }
                            try { File.Move(FilePath, old); } catch { }
                        }
                    }
                    using (var w = new StreamWriter(FilePath, true, new UTF8Encoding(false)))
                    {
                        w.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg);
                    }
                }
            }
            catch { }
        }
    }
}
