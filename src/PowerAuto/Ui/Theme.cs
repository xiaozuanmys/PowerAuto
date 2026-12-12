using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace PowerAuto
{
    internal static class Theme
    {
        // 深色底（跟随系统深色模式）
        public static readonly Color Bg = Color.FromArgb(28, 28, 30);
        public static readonly Color BgAlt = Color.FromArgb(36, 36, 39);
        public static readonly Color Hover = Color.FromArgb(46, 46, 50);
        public static readonly Color Pressed = Color.FromArgb(56, 56, 61);
        public static readonly Color Border = Color.FromArgb(58, 58, 64);
        public static readonly Color Text = Color.FromArgb(244, 244, 246);
        public static readonly Color TextDim = Color.FromArgb(168, 168, 176);
        public static readonly Color TextFaint = Color.FromArgb(132, 132, 140);
        public static readonly Color Accent = Color.FromArgb(0, 120, 215);

        public static readonly Color Saver = Color.FromArgb(52, 199, 123);
        public static readonly Color Balanced = Color.FromArgb(74, 158, 255);
        public static readonly Color Performance = Color.FromArgb(255, 90, 95);
        public static readonly Color Paused = Color.FromArgb(140, 140, 148);

        public static Color ColorFor(Mode m)
        {
            switch (m)
            {
                case Mode.Saver: return Saver;
                case Mode.Performance: return Performance;
                default: return Balanced;
            }
        }

        public static Font F(float size, bool bold = false)
        {
            return new Font("Microsoft YaHei UI", size,
                bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Rectangle r, int radius, Color c)
        {
            using (var path = Round(r, radius))
            using (var b = new SolidBrush(c))
                g.FillPath(b, path);
        }

        public static void StrokeRound(Graphics g, Rectangle r, int radius, Color c, float w = 1f)
        {
            var rr = new Rectangle(r.X, r.Y, Math.Max(0, r.Width - 1), Math.Max(0, r.Height - 1));
            using (var path = Round(rr, radius))
            using (var p = new Pen(c, w))
                g.DrawPath(p, path);
        }

        public static string Short(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, Math.Max(0, max - 1)) + "…";
        }
    }
}
