using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerAuto
{
    /// <summary>深色设置窗口。</summary>
    internal sealed class SettingsForm : ShadowForm
    {
        private readonly Config cfg;

        private Stepper sIdle, sSaverCpu, sSaverGpu, sPerfCpu, sPerfGpu, sRelease, sOverride, sPoll;
        private ToggleSwitch tFullscreen, tUltimate, tLog, tStartup;
        private PlanPicker pSaver, pBalanced, pPerf;
        private TextBox tbGames;

        private const int CW = 760;
        private const int CH = 628;

        public SettingsForm(Config config)
        {
            cfg = config;
            ClientSize = new Size(CW, CH);
            Text = "PowerAuto 设置";
            KeyPreview = true;

            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - CW) / 2, wa.Top + (wa.Height - CH) / 2);

            BuildUi();
            LoadValues();
        }

        private void BuildUi()
        {
            var title = new Label
            {
                Text = "PowerAuto 设置",
                Left = 24, Top = 16, Width = 300, Height = 24,
                Font = Theme.F(11f, true),
                ForeColor = Theme.Text,
                BackColor = Color.Transparent
            };
            Controls.Add(title);
            EnableDrag(title);

            Controls.Add(new Label
            {
                Text = "阈值越低越容易触发，改完保存立即生效",
                Left = 24, Top = 40, Width = 380, Height = 18,
                Font = Theme.F(8.5f),
                ForeColor = Theme.TextFaint,
                BackColor = Color.Transparent
            });

            var closeBtn = new FlatButton { Text = "✕", Left = CW - 56, Top = 14, Width = 32, Height = 30 };
            closeBtn.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(closeBtn);

            // ---------- 左栏：阈值 ----------
            int x = 24, y = 78;
            AddHeader("判断阈值", x, y);
            y += 34;

            sIdle = AddStepper(x, y, "空闲多少秒后进入节能", 10, 7200, "s"); y += 42;
            sSaverCpu = AddStepper(x, y, "节能：CPU 平均低于", 1, 100, "%"); y += 42;
            sSaverGpu = AddStepper(x, y, "节能：GPU 平均低于", 1, 100, "%"); y += 42;
            sPerfCpu = AddStepper(x, y, "高性能：CPU 高于", 20, 100, "%"); y += 42;
            sPerfGpu = AddStepper(x, y, "高性能：GPU 高于", 20, 100, "%"); y += 42;
            sRelease = AddStepper(x, y, "高性能：回落保持", 0, 600, "s"); y += 42;
            sOverride = AddStepper(x, y, "手动切换后暂停自动", 0, 1440, "min"); y += 42;
            sPoll = AddStepper(x, y, "采样间隔", 1, 10, "s"); y += 42;

            // ---------- 右栏：行为 + 计划映射 ----------
            int rx = 404, ry = 78;
            AddHeader("行为", rx, ry); ry += 34;

            tFullscreen = AddToggle(rx, ry, "全屏程序 + GPU 占用 视为在跑游戏"); ry += 40;
            tUltimate = AddToggle(rx, ry, "「高性能」时改用「卓越性能」计划"); ry += 40;
            tLog = AddToggle(rx, ry, "写日志（powerauto.log）"); ry += 40;
            tStartup = AddToggle(rx, ry, "开机自启动"); ry += 56;

            AddHeader("计划映射", rx, ry); ry += 12;
            Controls.Add(new Label
            {
                Text = "本程序的档位 → Windows 里的电源计划",
                Left = rx, Top = ry, Width = 330, Height = 18,
                Font = Theme.F(8f), ForeColor = Theme.TextFaint, BackColor = Color.Transparent
            });
            ry += 24;

            var plans = PowerPlans.List();
            pSaver = AddPicker(rx, ry, "节能 →", plans); ry += 42;
            pBalanced = AddPicker(rx, ry, "均衡 →", plans); ry += 42;
            pPerf = AddPicker(rx, ry, "高性能 →", plans); ry += 42;

            // ---------- 底部：白名单（整行宽） ----------
            int by = 464;
            Controls.Add(new Label
            {
                Text = "强制高性能的程序（每行一个 exe，可留空）",
                Left = 24, Top = by, Width = 400, Height = 18,
                Font = Theme.F(8.5f), ForeColor = Theme.TextDim, BackColor = Color.Transparent
            });

            tbGames = new TextBox
            {
                Left = 24, Top = by + 22, Width = CW - 48, Height = 64,
                Multiline = true, ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.BgAlt, ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.F(9f)
            };
            Controls.Add(tbGames);

            // ---------- 底部按钮 ----------
            Controls.Add(new Panel { Left = 0, Top = CH - 62, Width = CW, Height = 1, BackColor = Theme.Border });

            var btnSave = new FlatButton { Text = "保存", Primary = true, Left = CW - 24 - 96, Top = CH - 48, Width = 96, Height = 34 };
            btnSave.Click += (s, e) =>
            {
                ApplyValues();
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnSave);

            var btnCancel = new FlatButton { Text = "取消", Left = CW - 24 - 96 - 10 - 96, Top = CH - 48, Width = 96, Height = 34 };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);
        }

        private void AddHeader(string text, int x, int y)
        {
            Controls.Add(new Label
            {
                Text = text,
                Left = x, Top = y, Width = 300, Height = 20,
                Font = Theme.F(9f, true),
                ForeColor = Theme.Text,
                BackColor = Color.Transparent
            });
        }

        private Stepper AddStepper(int x, int y, string label, int min, int max, string unit)
        {
            Controls.Add(new Label
            {
                Text = label,
                Left = x, Top = y + 7, Width = 200, Height = 20,
                Font = Theme.F(9f), ForeColor = Theme.TextDim, BackColor = Color.Transparent
            });

            var st = new Stepper { Left = x + 210, Top = y, Width = 126, Height = 30, Unit = unit };
            st.Min = min; st.Max = max;
            Controls.Add(st);
            return st;
        }

        private ToggleSwitch AddToggle(int x, int y, string label)
        {
            var t = new ToggleSwitch { Left = x + 288, Top = y + 2, Width = 46, Height = 26 };
            Controls.Add(t);

            Controls.Add(new Label
            {
                Text = label,
                Left = x, Top = y + 6, Width = 282, Height = 20,
                Font = Theme.F(9f), ForeColor = Theme.Text, BackColor = Color.Transparent
            });
            return t;
        }

        private PlanPicker AddPicker(int x, int y, string label, List<PowerPlan> plans)
        {
            Controls.Add(new Label
            {
                Text = label,
                Left = x, Top = y + 7, Width = 66, Height = 20,
                Font = Theme.F(9f), ForeColor = Theme.TextDim, BackColor = Color.Transparent
            });

            var pk = new PlanPicker { Left = x + 70, Top = y, Width = 262, Height = 32 };
            pk.SetPlans(plans);
            Controls.Add(pk);
            return pk;
        }

        private void LoadValues()
        {
            sIdle.Value = Clamp(cfg.IdleSecondsToSaver, 10, 7200);
            sSaverCpu.Value = Clamp((int)cfg.SaverCpuPercent, 1, 100);
            sSaverGpu.Value = Clamp((int)cfg.SaverGpuPercent, 1, 100);
            sPerfCpu.Value = Clamp((int)cfg.PerfCpuPercent, 20, 100);
            sPerfGpu.Value = Clamp((int)cfg.PerfGpuPercent, 20, 100);
            sRelease.Value = Clamp(cfg.PerfReleaseSeconds, 0, 600);
            sOverride.Value = Clamp(cfg.ManualOverrideMinutes, 0, 1440);
            sPoll.Value = Clamp(cfg.PollSeconds, 1, 10);

            tFullscreen.Checked = cfg.DetectFullscreenGames;
            tUltimate.Checked = cfg.UseUltimateForPerformance;
            tLog.Checked = cfg.LogEnabled;
            tStartup.Checked = Startup.IsEnabled();

            pSaver.SelectedGuid = cfg.SaverGuid;
            pBalanced.SelectedGuid = cfg.BalancedGuid;
            pPerf.SelectedGuid = ParseOr(cfg.PerformancePlanGuid, PowerPlans.HighPerformance);

            tbGames.Text = string.Join("\r\n", cfg.GameProcesses);
        }

        private void ApplyValues()
        {
            cfg.IdleSecondsToSaver = (int)sIdle.Value;
            cfg.SaverCpuPercent = (double)sSaverCpu.Value;
            cfg.SaverGpuPercent = (double)sSaverGpu.Value;
            cfg.PerfCpuPercent = (double)sPerfCpu.Value;
            cfg.PerfGpuPercent = (double)sPerfGpu.Value;
            cfg.PerfReleaseSeconds = (int)sRelease.Value;
            cfg.ManualOverrideMinutes = (int)sOverride.Value;
            cfg.PollSeconds = (int)sPoll.Value;
            cfg.DetectFullscreenGames = tFullscreen.Checked;
            cfg.UseUltimateForPerformance = tUltimate.Checked;
            cfg.LogEnabled = tLog.Checked;

            cfg.SaverPlanGuid = pSaver.SelectedGuid.ToString();
            cfg.BalancedPlanGuid = pBalanced.SelectedGuid.ToString();
            cfg.PerformancePlanGuid = pPerf.SelectedGuid.ToString();

            var list = new List<string>();
            foreach (var line in tbGames.Text.Replace("\r", "").Split('\n'))
            {
                string t = line.Trim();
                if (t.Length > 0) list.Add(t);
            }
            cfg.GameProcesses = list;

            Startup.Set(tStartup.Checked);
            cfg.Save();
        }

        private static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static Guid ParseOr(string s, Guid fallback)
        {
            Guid g;
            return Guid.TryParse(s, out g) ? g : fallback;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        }
    }

    /// <summary>点开一个小浮层选电源计划。</summary>
    internal sealed class PlanPicker : Control
    {
        private List<PowerPlan> plans = new List<PowerPlan>();
        private Guid selected;
        private bool hover;
        private string display = "…";

        public PlanPicker()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = Theme.F(9f);
        }

        public Guid SelectedGuid
        {
            get { return selected; }
            set
            {
                selected = value;
                display = NameOf(value);
                Invalidate();
            }
        }

        public void SetPlans(List<PowerPlan> list)
        {
            plans = list ?? new List<PowerPlan>();
            display = NameOf(selected);
            Invalidate();
        }

        private string NameOf(Guid g)
        {
            foreach (var p in plans) if (p.Guid == g) return p.Name;
            return g == Guid.Empty ? "（未选）" : g.ToString().Substring(0, 8);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;

            var popup = new PickerPopup(plans, selected);
            popup.Location = PointToScreen(new Point(0, Height + 4));
            popup.ShowDialog(this);
            if (popup.Picked != Guid.Empty) SelectedGuid = popup.Picked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, r, 8, hover ? Theme.Hover : Theme.BgAlt);
            Theme.StrokeRound(g, r, 8, Theme.Border);

            using (var f = Theme.F(9f))
            using (var b = new SolidBrush(Theme.Text))
                g.DrawString(display, f, b, 12, (Height - 19) / 2f);

            using (var p = new Pen(Theme.TextDim, 1.5f))
            {
                int cx = Width - 18, cy = Height / 2;
                g.DrawLines(p, new[] { new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2) });
            }
        }
    }

    internal sealed class PickerPopup : ShadowForm
    {
        private readonly List<PowerPlan> items;
        private readonly Guid current;
        private int hover = -1;
        public Guid Picked = Guid.Empty;

        public PickerPopup(List<PowerPlan> plans, Guid current)
        {
            items = plans;
            this.current = current;
            ClientSize = new Size(262, items.Count * 34 + 12);
            StartPosition = FormStartPosition.Manual;
        }

        private Rectangle RowRect(int i) { return new Rectangle(6, 6 + i * 34, Width - 12, 32); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            for (int i = 0; i < items.Count; i++)
            {
                var r = RowRect(i);
                if (i == hover) Theme.FillRound(g, r, 7, Theme.Hover);
                bool sel = items[i].Guid == current;
                if (sel) Theme.FillRound(g, r, 7, Color.FromArgb(38, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B));

                using (var f = Theme.F(9f, sel))
                using (var b = new SolidBrush(sel ? Theme.Text : Theme.TextDim))
                    g.DrawString(items[i].Name, f, b, r.X + 10, r.Y + (r.Height - 19) / 2f);

                if (sel)
                {
                    using (var p = new Pen(Theme.Accent, 1.8f))
                    {
                        int x = r.Right - 22, y = r.Y + r.Height / 2;
                        g.DrawLines(p, new[] { new PointF(x, y), new PointF(x + 4, y + 5), new PointF(x + 11, y - 5) });
                    }
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = (e.Y - 6) / 34;
            if (i < 0 || i >= items.Count) i = -1;
            if (i != hover) { hover = i; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = (e.Y - 6) / 34;
            if (i >= 0 && i < items.Count) { Picked = items[i].Guid; Close(); }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Close();
        }
    }

    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "PowerAuto";

        public static string ExePath
        {
            get { return System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName; }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k == null) return false;
                    var v = k.GetValue(ValueName) as string;
                    return !string.IsNullOrEmpty(v) &&
                           v.Trim('"').Equals(ExePath, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        public static void Set(bool on)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue(ValueName, "\"" + ExePath + "\"");
                    else if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName, false);
                }
            }
            catch { }
        }
    }
}
