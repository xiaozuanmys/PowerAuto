using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PowerAuto
{
    /// <summary>无边框、圆角、带系统投影的深色窗口基类。</summary>
    internal class ShadowForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

        public ShadowForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg;
            Font = Theme.F(9f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;   // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);
            Theme.StrokeRound(g, new Rectangle(0, 0, Width, Height), 14, Theme.Border);
            base.OnPaint(e);
        }

        // 拖动：把某个区域设为可拖动
        private Point dragOffset;
        private bool dragging;

        protected void EnableDrag(Control c)
        {
            c.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) { dragging = true; dragOffset = e.Location; }
            };
            c.MouseMove += (s, e) =>
            {
                if (dragging)
                {
                    var p = c.PointToScreen(e.Location);
                    Location = new Point(p.X - dragOffset.X, p.Y - dragOffset.Y);
                }
            };
            c.MouseUp += (s, e) => dragging = false;
        }

        // 淡入
        protected void FadeIn(int ms = 120)
        {
            Opacity = 0;
            var t = new Timer { Interval = 15 };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            t.Tick += (s, e) =>
            {
                double k = Math.Min(1.0, sw.ElapsedMilliseconds / (double)ms);
                Opacity = k;
                if (k >= 1.0) { t.Stop(); t.Dispose(); }
            };
            t.Start();
        }
    }
}
