using System;
using System.Drawing;
using System.Windows.Forms;

namespace PowerAuto
{
    /// <summary>只用来预览界面（截图/调色），不碰电源计划。</summary>
    internal sealed class PreviewHost : ApplicationContext, IFlyoutHost
    {
        private readonly Form window;

        public PreviewHost(string what)
        {
            if (what == "settings")
            {
                var s = new SettingsForm(Config.Load());
                window = s;
                s.Show();
                s.BringToFront();
            }
            else
            {
                var f = new FlyoutForm(this);
                f.Preview = true;
                window = f;
                f.ShowAt(new Point(160, 160));
                f.BringToFront();
            }
        }

        private static FlyoutState Demo()
        {
            return new FlyoutState
            {
                Mode = Mode.Balanced,
                AutoEnabled = true,
                Reason = "使用中（空闲 12s，CPU 14%）",
                Cpu = 14,
                Gpu = 6,
                Idle = 12,
                Preset = "standard"
            };
        }

        public FlyoutState FxState() { return Demo(); }
        public void FxSetMode(Mode m) { Demo().Mode = m; }
        public void FxSetAuto(bool on) { }
        public void FxSetPreset(string preset) { }
        public void FxTogglePause() { }
        public void FxOpenSettings() { }
        public void FxOpenConfigDir() { }
        public void FxOpenLog() { }
        public void FxExit() { }
    }
}
