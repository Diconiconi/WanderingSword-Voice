using System;
using System.Drawing;
using System.Windows.Forms;

// ThemePicker shares the real panel's interface, but this process has no
// preference store, Steam locator, audio player or game bridge.
internal static class Preferences {
    static string theme = "B";
    internal static string Get(string unused) { return theme; }
    internal static void Put(string unused, string value) { theme = value; }
}

internal static class Demo {
    sealed class DemoMark : Control {
        internal DemoMark() {
            AccessibleName = "离线演示";
            BackColor = Color.FromArgb(31, 46, 55);
            ForeColor = Color.FromArgb(255, 233, 187);
            TabStop = false;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e) {
            using (var font = new Font("Segoe UI", Height * 0.6f, FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(e.Graphics, "DEMO", font, ClientRectangle, ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        internal void Fit(Form window) {
            float k = window.ClientSize.Width / 720f;
            SetBounds((int)(630 * k), (int)(379 * k), (int)(66 * k), (int)(21 * k));
        }
    }

    [STAThread]
    static void Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        int volume = 100, speed = 100;
        bool autoplay = false;
        using (var panel = new PanelWindow(
            () => volume, value => volume = value,
            () => speed, value => speed = value,
            () => autoplay, value => autoplay = value)) {
            panel.Text = panel.AccessibleName = "逸剑风云决 · 配音设置 · 离线演示";
            var mark = new DemoMark();
            panel.Controls.Add(mark);
            mark.Fit(panel);
            panel.ClientSizeChanged += (sender, args) => mark.Fit(panel);
            Application.Run(panel);
        }
    }
}
