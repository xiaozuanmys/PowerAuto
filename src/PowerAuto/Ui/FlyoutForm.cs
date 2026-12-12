using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PowerAuto
{
    internal sealed class FlyoutState
    {
        public Mode Mode = Mode.Balanced;
        public bool AutoEnabled = true;
        public bool Paused;
        public bool Override;
        public string Reason = "";
        public double Cpu, Gpu, Idle;
        public string Preset = "standard";
    }

    internal interface IFlyoutHost
    {
        FlyoutState FxState();
        void FxSetMode(Mode m);
        void FxSetAuto(bool on);
        void FxSetPreset(string preset);
        void FxTogglePause();
        void FxOpenSettings();
        void FxOpenConfigDir();
        void FxOpenLog();
        void FxExit();
    }

    internal sealed class FlyoutForm : ShadowForm
    {
        private enum Hit { None, Toggle, ModeSaver, ModeBalanced, ModePerf, Preset0, Preset1, Preset2, Pause, Settings, ConfigDir, Log, Exit }
        private enum Ic { Pause, Gear, Folder, Page, Power }

        private const int W = 348;
        private const int H = 428;
        private const int Pad = 20;
        private const int RowPad = 12;
        private const int TextX = 68;      // 统一文字列

        private readonly IFlyoutHost host;
        private readonly Dictionary<Hit, Rectangle> regions = new Dictionary<Hit, Rectangle>();
        private Hit hover = Hit.None;
        private FlyoutState st = new FlyoutState();

        private static readonly string[] PresetNames = { "保守", "标准", "积极" };
        private static readonly string[] PresetKeys = { "conservative", "standard", "aggressive" };

        public bool Preview;

        public FlyoutForm(IFlyoutHost host)
        {
            this.host = host;
            ClientSize = new Size(W, H);
            KeyPreview = true;
        }

        public void RefreshState()
        {
            st = host.FxState();
            Invalidate();
        }

        public void ShowAtCursor()
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int x = Cursor.Position.X - Width + 24;
            int y = Cursor.Position.Y - Height - 8;
            if (y < wa.Top + 8) y = Cursor.Position.Y + 16;
            x = Math.Max(wa.Left + 8, Math.Min(x, wa.Right - Width - 8));
            y = Math.Max(wa.Top + 8, Math.Min(y, wa.Bottom - Height - 8));
            ShowAt(new Point(x, y));
        }

        public void ShowAt(Point p)
        {
            RefreshState();
            Location = p;
            Show();
            Activate();
            FadeIn(110);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!Preview) Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
        }

        // ---------------- paint ----------------
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            regions.Clear();

            bool neutral = st.Override || st.Paused || !st.AutoEnabled;
            Color accent = neutral ? Theme.Paused : Theme.ColorFor(st.Mode);

            // ---------- 头部 ----------
            var iconRect = new Rectangle(Pad, 16, 38, 38);
            using (var path = Theme.Round(iconRect, 11))
            using (var lg = new LinearGradientBrush(iconRect, ControlPaint.Light(accent, 0.16f), ControlPaint.Dark(accent, 0.2f), 55f))
                g.FillPath(lg, path);
            DrawBolt(g, iconRect, 0.56f);

            using (var f = Theme.F(14.5f, true))
            using (var b = new SolidBrush(Theme.Text))
                g.DrawString(AutoEngine.ModeName(st.Mode), f, b, TextX, 14);

            using (var f = Theme.F(8.5f))
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString(Theme.Short(SubLine(), 20), f, b, TextX, 42);

            var toggleRect = new Rectangle(W - Pad - 46, 28, 46, 26);
            DrawToggle(g, toggleRect, st.AutoEnabled, accent);
            regions[Hit.Toggle] = new Rectangle(toggleRect.X - 42, toggleRect.Y - 8, toggleRect.Width + 48, toggleRect.Height + 16);
            using (var f = Theme.F(8.5f))
            using (var b = new SolidBrush(Theme.TextDim))
            using (var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                g.DrawString("自动", f, b, new RectangleF(toggleRect.X - 78, toggleRect.Y, 70, toggleRect.Height), sf);

            using (var f = Theme.F(8.5f))
            using (var b = new SolidBrush(Theme.TextFaint))
            {
                string metric = string.Format("CPU {0:F0}%   ·   GPU {1:F0}%   ·   空闲 {2}",
                    st.Cpu, st.Gpu, st.Idle > 3600 ? ">1h" : ((int)st.Idle) + "s");
                g.DrawString(metric, f, b, TextX, 70);
            }

            Divider(g, 96);

            // ---------- 三档 ----------
            DrawSegment(g, new Rectangle(Pad, 108, W - Pad * 2, 38),
                        new[] { "节能", "均衡", "高性能" },
                        ModeIndex(st.Mode),
                        accent,
                        new[] { Hit.ModeSaver, Hit.ModeBalanced, Hit.ModePerf });

            // ---------- 灵敏度 ----------
            using (var f = Theme.F(8.5f))
            using (var b = new SolidBrush(Theme.TextFaint))
                g.DrawString("灵敏度", f, b, Pad, 160);

            int pi = st.Preset == "conservative" ? 0 : (st.Preset == "aggressive" ? 2 : 1);
            DrawSegment(g, new Rectangle(Pad, 180, W - Pad * 2, 34),
                        PresetNames, pi, accent,
                        new[] { Hit.Preset0, Hit.Preset1, Hit.Preset2 }, 8.5f);

            Divider(g, 228);

            // ---------- 行 ----------
            int y = 234;
            y = Row(g, y, st.Paused ? "恢复自动切换" : "暂停自动 30 分钟", Hit.Pause, Ic.Pause, false);
            y = Row(g, y, "设置…", Hit.Settings, Ic.Gear, false);
            y = Row(g, y, "打开配置目录", Hit.ConfigDir, Ic.Folder, false);
            y = Row(g, y, "查看日志", Hit.Log, Ic.Page, false);

            Divider(g, y + 6);
            Row(g, y + 12, "退出 PowerAuto", Hit.Exit, Ic.Power, true);
        }

        private static int ModeIndex(Mode m)
        {
            return m == Mode.Saver ? 0 : (m == Mode.Performance ? 2 : 1);
        }

        private string SubLine()
        {
            if (!st.AutoEnabled) return "自动已关闭，只手动";
            if (st.Paused) return "已暂停自动切换";
            if (st.Override) return "手动接管中，稍后自动恢复";

            string r = st.Reason ?? "";
            int cut = r.IndexOf('（');
            if (cut > 0) r = r.Substring(0, cut);
            if (r.Length == 0) r = "待判定";
            return r;
        }

        private int Row(Graphics g, int y, string text, Hit hit, Ic icon, bool danger)
        {
            var r = new Rectangle(RowPad, y, W - RowPad * 2, 34);
            bool h = hover == hit;
            if (h) Theme.FillRound(g, r, 7, danger ? Color.FromArgb(62, 229, 72, 77) : Theme.Hover);

            Color fg = danger
                ? (h ? Color.FromArgb(255, 130, 130) : Color.FromArgb(190, 190, 198))
                : Theme.Text;
            DrawIcon(g, new Rectangle(r.X + 10, r.Y + (r.Height - 18) / 2, 18, 18), icon, h ? Theme.Text : Theme.TextDim);

            using (var f = Theme.F(9.5f))
            using (var b = new SolidBrush(fg))
                g.DrawString(text, f, b, TextX, r.Y + (r.Height - 19) / 2f);

            regions[hit] = r;
            return y + 34;
        }

        private void DrawSegment(Graphics g, Rectangle r, string[] items, int selected, Color accent, Hit[] hits, float fontSize = 9.5f)
        {
            Theme.FillRound(g, r, 10, Theme.BgAlt);
            Theme.StrokeRound(g, r, 10, Theme.Border);

            int w = (r.Width - 6) / items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                var cell = new Rectangle(r.X + 3 + i * w, r.Y + 3, w - 2, r.Height - 7);
                bool on = i == selected;

                if (on)
                {
                    using (var b = new SolidBrush(Color.FromArgb(46, accent.R, accent.G, accent.B)))
                    using (var path = Theme.Round(cell, 8))
                        g.FillPath(b, path);
                    using (var p = new Pen(Color.FromArgb(120, accent.R, accent.G, accent.B)))
                    using (var path = Theme.Round(cell, 8))
                        g.DrawPath(p, path);
                }
                else if (hover == hits[i]) Theme.FillRound(g, cell, 8, Theme.Hover);

                using (var b = new SolidBrush(on ? Theme.Text : Theme.TextDim))
                using (var f = Theme.F(fontSize, on))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(items[i], f, b, cell, sf);

                regions[hits[i]] = cell;
            }
        }

        // ---------------- 矢量图标 ----------------
        private static void DrawIcon(Graphics g, Rectangle box, Ic kind, Color c)
        {
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;

            using (var p = new Pen(c, 1.4f))
            using (var b = new SolidBrush(c))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;

                switch (kind)
                {
                    case Ic.Pause:
                        g.FillRectangle(b, cx - 4f, cy - 5f, 2.6f, 10f);
                        g.FillRectangle(b, cx + 1.4f, cy - 5f, 2.6f, 10f);
                        break;

                    case Ic.Gear:
                        {
                            float r1 = 4.8f;
                            g.DrawEllipse(p, cx - r1, cy - r1, r1 * 2, r1 * 2);
                            g.DrawEllipse(p, cx - 1.8f, cy - 1.8f, 3.6f, 3.6f);
                            for (int i = 0; i < 6; i++)
                            {
                                double a = i * Math.PI / 3 + Math.PI / 6;
                                float x1 = cx + (float)Math.Cos(a) * (r1 + 0.4f);
                                float y1 = cy + (float)Math.Sin(a) * (r1 + 0.4f);
                                float x2 = cx + (float)Math.Cos(a) * (r1 + 2.3f);
                                float y2 = cy + (float)Math.Sin(a) * (r1 + 2.3f);
                                g.DrawLine(p, x1, y1, x2, y2);
                            }
                        }
                        break;

                    case Ic.Folder:
                        g.DrawLines(p, new[]
                        {
                            new PointF(cx - 6f, cy - 4.5f), new PointF(cx - 1.5f, cy - 4.5f),
                            new PointF(cx + 0.5f, cy - 2.5f), new PointF(cx + 6f, cy - 2.5f),
                            new PointF(cx + 6f, cy + 5f), new PointF(cx - 6f, cy + 5f),
                            new PointF(cx - 6f, cy - 4.5f)
                        });
                        break;

                    case Ic.Page:
                        g.DrawLines(p, new[]
                        {
                            new PointF(cx - 4.5f, cy - 6f), new PointF(cx + 1.5f, cy - 6f),
                            new PointF(cx + 4.5f, cy - 3f), new PointF(cx + 4.5f, cy + 6f),
                            new PointF(cx - 4.5f, cy + 6f), new PointF(cx - 4.5f, cy - 6f)
                        });
                        g.DrawLine(p, cx + 1.5f, cy - 6f, cx + 1.5f, cy - 3f);
                        g.DrawLine(p, cx + 1.5f, cy - 3f, cx + 4.5f, cy - 3f);
                        g.DrawLine(p, cx - 2f, cy, cx + 2.5f, cy);
                        g.DrawLine(p, cx - 2f, cy + 3f, cx + 2.5f, cy + 3f);
                        break;

                    case Ic.Power:
                        g.DrawArc(p, cx - 5.5f, cy - 5.5f, 11f, 11f, -60f, 300f);
                        g.DrawLine(p, cx, cy - 6.5f, cx, cy - 1f);
                        break;
                }
            }
        }

        private static void DrawToggle(Graphics g, Rectangle r, bool on, Color accent)
        {
            Color bg = on ? accent : Color.FromArgb(64, 64, 72);
            Theme.FillRound(g, r, r.Height / 2, bg);
            int pad = 3, knob = r.Height - pad * 2;
            int x = on ? r.Right - knob - pad - 1 : r.X + pad;
            using (var b = new SolidBrush(Color.FromArgb(on ? 255 : 210, 255, 255, 255)))
                g.FillEllipse(b, x, r.Y + pad, knob, knob);
        }

        private static void DrawBolt(Graphics g, Rectangle box, float scale)
        {
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            float h = box.Height * scale, w = h * 0.52f;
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

        private static void Divider(Graphics g, int y)
        {
            using (var p = new Pen(Color.FromArgb(46, 46, 52)))
                g.DrawLine(p, Pad, y, W - Pad, y);
        }

        // ---------------- interaction ----------------
        private Hit HitAt(Point p)
        {
            foreach (var kv in regions)
                if (kv.Value.Contains(p)) return kv.Key;
            return Hit.None;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var h = HitAt(e.Location);
            if (h != hover) { hover = h; Cursor = h == Hit.None ? Cursors.Default : Cursors.Hand; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = Hit.None;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HitAt(e.Location);

            switch (h)
            {
                case Hit.None: return;
                case Hit.Toggle: host.FxSetAuto(!st.AutoEnabled); RefreshState(); return;
                case Hit.ModeSaver: host.FxSetMode(Mode.Saver); Close(); return;
                case Hit.ModeBalanced: host.FxSetMode(Mode.Balanced); Close(); return;
                case Hit.ModePerf: host.FxSetMode(Mode.Performance); Close(); return;
                case Hit.Preset0: host.FxSetPreset("conservative"); RefreshState(); return;
                case Hit.Preset1: host.FxSetPreset("standard"); RefreshState(); return;
                case Hit.Preset2: host.FxSetPreset("aggressive"); RefreshState(); return;
                case Hit.Pause: host.FxTogglePause(); Close(); return;
                case Hit.Settings: Close(); host.FxOpenSettings(); return;
                case Hit.ConfigDir: Close(); host.FxOpenConfigDir(); return;
                case Hit.Log: Close(); host.FxOpenLog(); return;
                case Hit.Exit: Close(); host.FxExit(); return;
            }
        }
    }
}
