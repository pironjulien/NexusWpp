using System;
using System.Drawing;
using System.Globalization;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using DesktopHtmlHost;

// Real settings window, drawn by the window itself and composited over a real dashboard render. Never read from the
// screen: on 2026-12-29 another window, on top for a moment, put a private conversation in a Store picture.
static class StoreSettingsShot
{
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT rect, int size);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    // Extended frame bounds: the window without its invisible borders.
    internal static Rectangle VisibleBounds(IntPtr window)
    {
        Marshal.ThrowExceptionForHR(DwmGetWindowAttribute(window, 9, out RECT r, Marshal.SizeOf<RECT>()));
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    // A visible button whose inside, near its corner, is not its own background color.
    internal static Button? UnpaintedButton(Control parent, Bitmap picture, Point origin)
    {
        foreach (Control control in parent.Controls)
        {
            if (!control.Visible) continue;
            if (control is Button button)
            {
                Point at = button.PointToScreen(new Point(6, 6));
                Color painted = picture.GetPixel(at.X - origin.X, at.Y - origin.Y), expected = button.BackColor;
                if (Math.Abs(painted.R - expected.R) + Math.Abs(painted.G - expected.G) + Math.Abs(painted.B - expected.B) > 30) return button;
            }
            if (UnpaintedButton(control, picture, origin) is { } inside) return inside;
        }
        return null;
    }

    // Run by HarnessTests on an STA thread, after the host's startup configuration (TestEntryPoint).
    internal static void Run(params string[] args)
    {
        string defaultLogo = args[0], background = args[1], output = args[2];
        // The window follows the Windows display language; pin it to the screenshot's language.
        Thread.CurrentThread.CurrentUICulture = new CultureInfo(args.Length > 3 && args[3] == "en" ? "en-US" : "fr-FR");
        // Shown away from the visible desktop and never activated: the user sees nothing and keeps the keyboard.
        using (var form = new SettingsForm(defaultLogo, () => { }, () => { }, ignoreCustomLogo: true) { ShowInactive = true })
        {
            // The app's own icon, which its executable gives it: the test runner has a generic one.
            using var icon = new Icon(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(defaultLogo)!, "icon.ico"));
            form.Icon = icon;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(SystemInformation.VirtualScreen.Left - 4000, SystemInformation.VirtualScreen.Top - 4000);
            form.Show();
            for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(30); }
            var bounds = VisibleBounds(form.Handle);
            if (!GetWindowRect(form.Handle, out RECT whole)) throw new InvalidOperationException("The settings window has no position.");
            using (var full = new Bitmap(whole.Right - whole.Left, whole.Bottom - whole.Top))
            {
                // Away from the desktop, a button may not be painted yet: it came out as a white rectangle (2026-12-29).
                for (int attempt = 0; ; attempt++)
                {
                    RedrawWindow(form.Handle, IntPtr.Zero, IntPtr.Zero, 0x185 /* invalidate, erase, all children, update now */);
                    Application.DoEvents();
                    using (var g = Graphics.FromImage(full))
                    {
                        IntPtr dc = g.GetHdc();
                        bool printed = PrintWindow(form.Handle, dc, 2 /* PW_RENDERFULLCONTENT */);
                        g.ReleaseHdc(dc);
                        if (!printed) throw new InvalidOperationException("The settings window could not be drawn.");
                    }
                    Button? blank = UnpaintedButton(form, full, new Point(whole.Left, whole.Top));
                    if (blank is null) break;
                    if (attempt == 20) throw new InvalidOperationException($"The button \"{blank.Text}\" was never painted.");
                    Thread.Sleep(100);
                }
                form.Close();
                using var window = full.Clone(new Rectangle(bounds.Left - whole.Left, bounds.Top - whole.Top, bounds.Width, bounds.Height), full.PixelFormat);
                using (var bg = new Bitmap(background))
                using (var canvas = new Bitmap(bg.Width, bg.Height, PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(canvas))
                {
                    g.DrawImage(bg, 0, 0, bg.Width, bg.Height);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float scale = bg.Height * 0.62f / window.Height;
                    int w = (int)(window.Width * scale), h = (int)(window.Height * scale);
                    int x = (bg.Width - w) / 2, y = (bg.Height - h) / 2;
                    using (var dim = new SolidBrush(Color.FromArgb(110, 0, 0, 0))) g.FillRectangle(dim, 0, 0, bg.Width, bg.Height);
                    for (int i = 24; i > 0; i -= 4)
                        using (var shadow = new SolidBrush(Color.FromArgb(10, 0, 0, 0))) g.FillRectangle(shadow, x - i, y - i + 12, w + 2 * i, h + 2 * i);
                    g.DrawImage(window, new Rectangle(x, y, w, h));
                    canvas.Save(output, ImageFormat.Png);
                }
            }
        }
        Console.WriteLine("SAVED " + output);
    }
}
