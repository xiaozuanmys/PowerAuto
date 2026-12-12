using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PowerAuto
{
    /// <summary>开关。</summary>
    internal sealed class ToggleSwitch : Control
    {
        private bool on;
        private float anim;          // 0..1
        private readonly Timer animTimer;

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(46, 26);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            animTimer = new Timer { Interval = 15 };
            animTimer.Tick += (s, e) =>
            {
                float target = on ? 1f : 0f;
                float step = 0.18f;
                if (Math.Abs(anim - target) <= step) { anim = target; animTimer.Stop(); }
                else anim += anim < target ? step : -step;
                Invalidate();
            };
        }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                animTimer.Start();
                Invalidate();
                var h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public Color OnColor = Theme.Accent;

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = on ? OnColor : Color.FromArgb(64, 64, 72);
            Theme.FillRound(g, track, Height / 2, bg);

            int pad = 3;
            int knob = Height - pad * 2;
            float x = pad + anim * (Width - knob - pad * 2 - 1);
            var kr = new Rectangle((int)Math.Round(x), pad, knob, knob);
            using (var b = new SolidBrush(Color.FromArgb(on ? 255 : 220, 255, 255, 255)))
                g.FillEllipse(b, kr);
        }
    }

    /// <summary>数值步进器：− 值 + </summary>
    internal sealed class Stepper : Control
    {
        public decimal Min = 0, Max = 100, Value = 0, Step = 1;
        public string Unit = "";
        private bool hoverMinus, hoverPlus;

        public event EventHandler ValueChanged;

        public Stepper()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(126, 30);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        private Rectangle MinusRect { get { return new Rectangle(0, 0, 30, Height); } }
        private Rectangle PlusRect { get { return new Rectangle(Width - 30, 0, 30, Height); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool a = MinusRect.Contains(e.Location), b = PlusRect.Contains(e.Location);
            if (a != hoverMinus || b != hoverPlus) { hoverMinus = a; hoverPlus = b; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverMinus = hoverPlus = false;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            decimal before = Value;
            if (MinusRect.Contains(e.Location)) Value = Math.Max(Min, Value - Step);
            else if (PlusRect.Contains(e.Location)) Value = Math.Min(Max, Value + Step);
            else Value = Math.Min(Max, Value + Step);
            if (before != Value)
            {
                Invalidate();
                var h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, r, 8, Theme.BgAlt);
            Theme.StrokeRound(g, r, 8, Theme.Border);

            if (hoverMinus) Theme.FillRound(g, new Rectangle(r.X + 1, r.Y + 1, 28, r.Height - 2), 7, Theme.Hover);
            if (hoverPlus) Theme.FillRound(g, new Rectangle(r.Right - 29, r.Y + 1, 28, r.Height - 2), 7, Theme.Hover);

            using (var p = new Pen(Theme.TextDim, 1.6f))
            {
                int cy = Height / 2;
                g.DrawLine(p, 10, cy, 20, cy);
                g.DrawLine(p, Width - 20, cy, Width - 10, cy);
                g.DrawLine(p, Width - 15, cy - 5, Width - 15, cy + 5);
            }

            string text = Value.ToString("0") + Unit;
            using (var b = new SolidBrush(Theme.Text))
            using (var f = Theme.F(9f))
            {
                var sz = g.MeasureString(text, f);
                g.DrawString(text, f, b, (Width - sz.Width) / 2f, (Height - sz.Height) / 2f);
            }
        }
    }

    /// <summary>分段选择器。</summary>
    internal sealed class Segmented : Control
    {
        public string[] Items = new string[0];
        private int selected;
        private int hoverIndex = -1;
        public Color SelectedColor = Theme.Accent;

        public event EventHandler SelectedChanged;

        public Segmented()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Height = 36;
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                if (selected == value) return;
                selected = value;
                Invalidate();
                var h = SelectedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        private int IndexAt(Point p)
        {
            if (Items.Length == 0) return -1;
            int w = Width / Items.Length;
            int i = p.X / Math.Max(1, w);
            return i >= 0 && i < Items.Length ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Location);
            if (i != hoverIndex) { hoverIndex = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = IndexAt(e.Location);
            if (i >= 0) Selected = i;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, r, 9, Theme.BgAlt);
            Theme.StrokeRound(g, r, 9, Theme.Border);

            if (Items.Length == 0) return;
            int w = Width / Items.Length;

            for (int i = 0; i < Items.Length; i++)
            {
                var cell = new Rectangle(i * w + 3, 3, w - 6, Height - 7);
                if (i == selected)
                {
                    using (var b = new SolidBrush(Color.FromArgb(48, SelectedColor.R, SelectedColor.G, SelectedColor.B)))
                        using (var path = Theme.Round(cell, 7))
                            g.FillPath(b, path);
                    using (var p = new Pen(Color.FromArgb(120, SelectedColor.R, SelectedColor.G, SelectedColor.B), 1f))
                        using (var path = Theme.Round(cell, 7))
                            g.DrawPath(p, path);
                }
                else if (i == hoverIndex)
                {
                    Theme.FillRound(g, cell, 7, Theme.Hover);
                }

                using (var b = new SolidBrush(i == selected ? Theme.Text : Theme.TextDim))
                using (var f = Theme.F(9f, i == selected))
                {
                    var sz = g.MeasureString(Items[i], f);
                    g.DrawString(Items[i], f, b, cell.X + (cell.Width - sz.Width) / 2f,
                                 cell.Y + (cell.Height - sz.Height) / 2f);
                }
            }
        }
    }

    /// <summary>扁平按钮。</summary>
    internal sealed class FlatButton : Control
    {
        private bool hover, down;
        public bool Primary;
        public Color AccentColor = Theme.Accent;

        public FlatButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(96, 34);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);

            if (Primary)
            {
                Color c = down ? ControlPaint.Dark(AccentColor, 0.1f) : (hover ? ControlPaint.Light(AccentColor, 0.05f) : AccentColor);
                Theme.FillRound(g, r, 8, c);
                using (var b = new SolidBrush(Color.White))
                using (var f = Theme.F(9f, true))
                {
                    var sz = g.MeasureString(Text, f);
                    g.DrawString(Text, f, b, (Width - sz.Width) / 2f, (Height - sz.Height) / 2f);
                }
            }
            else
            {
                Color bg = down ? Theme.Pressed : (hover ? Theme.Hover : Theme.BgAlt);
                Theme.FillRound(g, r, 8, bg);
                Theme.StrokeRound(g, r, 8, Theme.Border);
                using (var b = new SolidBrush(Theme.Text))
                using (var f = Theme.F(9f))
                {
                    var sz = g.MeasureString(Text, f);
                    g.DrawString(Text, f, b, (Width - sz.Width) / 2f, (Height - sz.Height) / 2f);
                }
            }
        }
    }
}
