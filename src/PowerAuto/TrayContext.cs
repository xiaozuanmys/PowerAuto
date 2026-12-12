using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace PowerAuto
{
    internal sealed class TrayContext : ApplicationContext, IFlyoutHost
    {
        private readonly NotifyIcon tray;
        private readonly System.Windows.Forms.Timer pollTimer;
        private readonly System.Windows.Forms.Timer fastTimer;
        private readonly AutoEngine engine;
        private readonly Config cfg;

        private readonly Native.CpuMeter cpu = new Native.CpuMeter();
        private readonly Native.GpuMeter gpu = new Native.GpuMeter();
        private Sample last = new Sample();
        private DateTime pausedUntil = DateTime.MinValue;
        private bool gpuOk;

        private Icon currentIcon;

        public TrayContext()
        {
            cfg = Config.Load();
            Log.SetEnabled(cfg.LogEnabled);
            engine = new AutoEngine(cfg);
            engine.AdoptActivePlan(PowerPlans.GetActive());

            tray = new NotifyIcon();
            tray.Visible = true;
            tray.Text = "PowerAuto";
            tray.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right) ShowFlyout();
            };

            gpuOk = gpu.Open();
            if (!gpuOk) Log.Write("[警告] GPU 计数器不可用，改用 CPU/全屏判断");

            pollTimer = new System.Windows.Forms.Timer { Interval = cfg.PollSeconds * 1000 };
            pollTimer.Tick += (s, e) => Tick();
            pollTimer.Start();

            fastTimer = new System.Windows.Forms.Timer { Interval = Config.FastIdleCheckMs };
            fastTimer.Tick += (s, e) => FastWakeCheck();
            fastTimer.Start();

            Tick();
            UpdateIcon();
            Log.Write("PowerAuto 启动，当前计划 " + PowerPlans.NameOf(PowerPlans.GetActive()));

            if (Program.ShowFlyoutOnStart)
            {
                var f = new FlyoutForm(this) { Preview = true };
                f.ShowAt(new Point(160, 160));
            }
        }

        private void ShowFlyout()
        {
            var f = new FlyoutForm(this);
            f.ShowAtCursor();
        }

        // ---------------- 运行时 ----------------
        private void Tick()
        {
            var s = new Sample();
            s.At = DateTime.Now;
            s.Cpu = cpu.Sample();
            double g3 = 0, gv = 0;
            if (gpuOk) gpu.Sample(out g3, out gv);
            s.Gpu = g3;
            s.VideoDecode = gv;
            s.IdleSeconds = Native.IdleSeconds();

            var fg = Native.GetForeground();
            s.Fullscreen = fg.Fullscreen;
            s.ForegroundExe = fg.ProcessName;
            s.ForegroundTitle = fg.Title;
            s.OnAc = Native.IsOnAcPower();

            if (cfg.GameProcesses.Count > 0)
            {
                foreach (var p in cfg.GameProcesses)
                {
                    if (Native.IsProcessRunning(p)) { s.GameWhitelisted = true; break; }
                }
            }

            s.ActivePlan = PowerPlans.GetActive();
            last = s;
            engine.Add(s);

            if (engine.ExpectedPlan != Guid.Empty && s.ActivePlan != Guid.Empty && s.ActivePlan != engine.ExpectedPlan)
            {
                engine.NoteExternalChange(s.ActivePlan);
                engine.ExpectedPlan = s.ActivePlan;
            }

            bool paused = DateTime.UtcNow < pausedUntil;
            if (cfg.AutoEnabled && !paused)
            {
                var d = engine.Evaluate(s);
                if (d.WantSwitch)
                {
                    if (Program.DryRun)
                    {
                        Log.Write("[dry-run] 会切到 " + AutoEngine.ModeName(d.Target) + "（" + d.Reason + "）");
                        engine.CurrentMode = d.Target;
                        engine.LastSwitchUtc = DateTime.UtcNow;
                        engine.LastReason = d.Reason;
                    }
                    else
                    {
                        engine.Apply(d.Target, d.Reason);
                    }
                }
                else if (d.Override)
                {
                    engine.LastReason = d.Reason;
                }
            }

            UpdateIcon();
            UpdateTooltip();
        }

        private void FastWakeCheck()
        {
            if (!cfg.AutoEnabled) return;
            if (DateTime.UtcNow < pausedUntil) return;
            if (engine.InOverride) return;
            if (engine.CurrentMode != Mode.Saver) return;
            if (Native.IdleSeconds() < 3)
            {
                if (Program.DryRun)
                {
                    Log.Write("[dry-run] 检测到键鼠输入，会立即退出节能");
                    engine.CurrentMode = Mode.Balanced;
                }
                else
                {
                    engine.Apply(Mode.Balanced, "检测到键鼠输入，立即退出节能");
                }
                UpdateIcon();
            }
        }

        private void UpdateTooltip()
        {
            string text = "PowerAuto · " + AutoEngine.ModeName(engine.CurrentMode);
            if (!string.IsNullOrEmpty(engine.LastReason)) text += "\n" + engine.LastReason;
            if (DateTime.UtcNow < pausedUntil) text = "PowerAuto · 已暂停";
            if (!cfg.AutoEnabled) text = "PowerAuto · 自动关闭";
            if (engine.InOverride) text = "PowerAuto · 手动接管中";
            if (text.Length > 125) text = text.Substring(0, 122) + "…";
            tray.Text = text;
        }

        private void UpdateIcon()
        {
            Color col;
            if (!cfg.AutoEnabled) col = Color.FromArgb(90, 90, 92);
            else if (DateTime.UtcNow < pausedUntil) col = Color.FromArgb(120, 120, 124);
            else if (engine.InOverride) col = Color.FromArgb(150, 120, 70);
            else col = Theme.ColorFor(engine.CurrentMode);

            var ic = MakeIcon(col);
            tray.Icon = ic;
            if (currentIcon != null) { try { currentIcon.Dispose(); } catch { } }
            currentIcon = ic;
        }

        private static Icon MakeIcon(Color col)
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    var box = new Rectangle(2, 2, 28, 28);
                    using (var path = Theme.Round(box, 8))
                    using (var lg = new LinearGradientBrush(box, ControlPaint.Light(col, 0.16f), ControlPaint.Dark(col, 0.2f), 55f))
                        g.FillPath(lg, path);

                    float cx = 16f, cy = 16f, h = 19f, w = h * 0.52f;
                    PointF[] pts =
                    {
                        new PointF(cx + w * 0.15f, cy - h / 2),
                        new PointF(cx - w / 2, cy + h * 0.08f),
                        new PointF(cx - w * 0.05f, cy + h * 0.08f),
                        new PointF(cx - w * 0.2f, cy + h / 2),
                        new PointF(cx + w / 2, cy - h * 0.12f),
                        new PointF(cx + w * 0.02f, cy - h * 0.12f)
                    };
                    using (var b = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                        g.FillPolygon(b, pts);
                }
                IntPtr h2 = bmp.GetHicon();
                using (var tmp = Icon.FromHandle(h2))
                {
                    var clone = (Icon)tmp.Clone();
                    Native2.DestroyIcon(h2);
                    return clone;
                }
            }
        }

        // ---------------- IFlyoutHost ----------------
        public FlyoutState FxState()
        {
            var st = new FlyoutState();
            st.Mode = engine.CurrentMode;
            st.AutoEnabled = cfg.AutoEnabled;
            st.Paused = DateTime.UtcNow < pausedUntil;
            st.Override = engine.InOverride;
            st.Reason = engine.LastReason;
            st.Cpu = last.Cpu;
            st.Gpu = last.Gpu;
            st.Idle = last.IdleSeconds;
            st.Preset = cfg.Preset;
            return st;
        }

        public void FxSetMode(Mode m)
        {
            Guid g = cfg.GuidFor(m);
            if (PowerPlans.SetActive(g))
            {
                engine.CurrentMode = m;
                engine.ExpectedPlan = g;
                engine.LastSwitchUtc = DateTime.UtcNow;
                engine.LastReason = "托盘手动切换";
                engine.OverrideUntilUtc = DateTime.UtcNow.AddMinutes(cfg.ManualOverrideMinutes);
                Log.Write("[手动] 托盘切换到 " + AutoEngine.ModeName(m) + "，自动暂停 " + cfg.ManualOverrideMinutes + " 分钟");
                UpdateIcon();
                UpdateTooltip();
            }
        }

        public void FxSetAuto(bool on)
        {
            cfg.AutoEnabled = on;
            cfg.Save();
            engine.ClearOverride();
            UpdateIcon();
            UpdateTooltip();
        }

        public void FxSetPreset(string preset)
        {
            cfg.ApplyPreset(preset);
            cfg.Preset = preset;
            cfg.Save();
            engine.ClearOverride();
            UpdateIcon();
        }

        public void FxTogglePause()
        {
            if (DateTime.UtcNow < pausedUntil)
            {
                pausedUntil = DateTime.MinValue;
                Log.Write("恢复自动切换");
            }
            else
            {
                pausedUntil = DateTime.UtcNow.AddMinutes(30);
                Log.Write("暂停自动切换 30 分钟");
            }
            UpdateIcon();
            UpdateTooltip();
        }

        public void FxOpenSettings()
        {
            using (var f = new SettingsForm(cfg))
            {
                if (f.ShowDialog() == DialogResult.OK)
                {
                    Log.SetEnabled(cfg.LogEnabled);
                    pollTimer.Interval = cfg.PollSeconds * 1000;
                    engine.ClearOverride();
                    UpdateIcon();
                    UpdateTooltip();
                }
            }
        }

        public void FxOpenConfigDir()
        {
            try { Process.Start("explorer.exe", Config.Dir); } catch { }
        }

        public void FxOpenLog()
        {
            try
            {
                if (File.Exists(Log.FilePath)) Process.Start("notepad.exe", Log.FilePath);
                else MessageBox.Show("还没有日志。", "PowerAuto");
            }
            catch { }
        }

        public void FxExit()
        {
            Log.Write("PowerAuto 退出");
            pollTimer.Stop();
            fastTimer.Stop();
            tray.Visible = false;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { tray.Visible = false; tray.Dispose(); } catch { }
                try { gpu.Close(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    internal static class Native2
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);
    }
}
