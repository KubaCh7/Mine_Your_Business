using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MineYourBusiness.Core;

namespace MineYourBusiness.Installer
{
    internal static class Program
    {
        // No arguments: the window. /quiet: installs without a window, exit code 1 when it failed.
        // /uninstall: asks and removes. /uninstall /quiet: removes.
        [STAThread]
        private static int Main(string[] args)
        {
            bool quiet = Array.IndexOf(args, "/quiet") >= 0, remove = Array.IndexOf(args, "/uninstall") >= 0;
            using var only = new Mutex(true, "MineYourBusinessSetup", out bool first);
            if (!first) return 1;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (remove)
                {
                    if (!quiet && MessageBox.Show("Remove Mine Your Business from this computer?\n\nYour saves and settings stay.", "Mine Your Business",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
                    Install.Remove();
                    if (!quiet) MessageBox.Show("Mine Your Business is gone.", "Mine Your Business");
                    return 0;
                }
                if (quiet) { Install.Run(false, (what, k) => { }, CancellationToken.None); return 0; }
            }
            catch (Exception e)
            {
                if (quiet) { Console.Error.WriteLine(e); File.WriteAllText(Path.Combine(Path.GetTempPath(), "myb-setup-error.txt"), e.ToString()); }
                else MessageBox.Show(Window.Explain(e), "Mine Your Business", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
            Application.Run(new Window());
            return 0;
        }
    }

    // One window in the colours of the game's menu: a button, then a bar, then PLAY.
    internal sealed class Window : Form
    {
        private enum Step { Ready, Working, Done, Failed }

        private static readonly Color Cream = Color.FromArgb(245, 230, 200), Gold = Color.FromArgb(255, 168, 60), Dark = Color.FromArgb(20, 15, 11),
            Brown = Color.FromArgb(84, 70, 56), Dim = Color.FromArgb(160, 145, 120);

        private readonly PrivateFontCollection fonts = new PrivateFontCollection();
        private readonly Image icon;
        private readonly FontFamily title, text;
        private readonly float scale;
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private Step step;
        private string line = "About 100 MB to download. No administrator needed.";
        private float done;
        private bool desktop = true, over;

        public Window()
        {
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            Text = "Mine Your Business Setup";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size((int)(620 * scale), (int)(330 * scale));
            DoubleBuffered = true;
            KeyPreview = true;
            Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            using (var stream = Resource("picture")) using (var image = Image.FromStream(stream)) icon = new Bitmap(image);
            title = Face("title.ttf");
            text = Face("text.ttf");
        }

        private static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name);

        // The memory has to stay for as long as the font is used, so it is never freed.
        private FontFamily Face(string name)
        {
            using var stream = Resource(name);
            var bytes = new byte[stream.Length];
            stream.Read(bytes, 0, bytes.Length);
            IntPtr memory = Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            using var one = new PrivateFontCollection();
            one.AddMemoryFont(memory, bytes.Length);
            string family = one.Families[0].Name;
            fonts.AddMemoryFont(memory, bytes.Length);
            foreach (var f in fonts.Families) if (f.Name == family) return f;
            return FontFamily.GenericSansSerif;
        }

        private static readonly RectangleF Button = new RectangleF(250, 222, 330, 62), Box = new RectangleF(252, 182, 22, 22), BoxLine = new RectangleF(250, 178, 330, 30);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var all = new RectangleF(0, 0, 620, 330);
            using (var back = new LinearGradientBrush(all, Dark, Brown, 0f)) g.FillRectangle(back, all);
            g.DrawImage(icon, 30, 62, 190, 190);
            Write(g, title, 38, "MINE YOUR", Cream, 246, 26);
            Write(g, title, 38, "BUSINESS", Gold, 246, 70);
            Write(g, text, 18, line, step == Step.Failed ? Gold : Cream, 250, 128, 340);
            if (step == Step.Ready)
            {
                using (var edge = new Pen(Dim, 2)) g.DrawRectangle(edge, Box.X, Box.Y, Box.Width, Box.Height);
                if (desktop) using (var tick = new Pen(Gold, 3)) g.DrawLines(tick, new[] { new PointF(257, 193), new PointF(262, 199), new PointF(270, 187) });
                Write(g, text, 18, "Shortcut on the desktop too", Dim, 284, 181);
            }
            if (step == Step.Working)
            {
                using (var empty = new SolidBrush(Dark)) g.FillRectangle(empty, Button.X, 236, Button.Width, 26);
                using (var full = new SolidBrush(Gold)) g.FillRectangle(full, Button.X + 3, 239, (Button.Width - 6) * done, 20);
                return;
            }
            using (var shape = Stone(Button))
            using (var fill = new LinearGradientBrush(Button, over ? Color.FromArgb(255, 196, 92) : Gold, Color.FromArgb(214, 120, 24), 90f)) g.FillPath(fill, shape);
            string label = step == Step.Ready ? "INSTALL" : step == Step.Done ? "PLAY" : "TRY AGAIN";
            using (var font = new Font(title, 26, GraphicsUnit.Pixel))
            using (var ink = new SolidBrush(Dark))
            using (var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(label, font, ink, Button, middle);
        }

        private static GraphicsPath Stone(RectangleF r)
        {
            var path = new GraphicsPath();
            path.AddPolygon(new[] { new PointF(r.X + 9, r.Y), new PointF(r.Right - 14, r.Y + 2), new PointF(r.Right, r.Y + 12), new PointF(r.Right - 3, r.Bottom - 9),
                new PointF(r.Right - 12, r.Bottom), new PointF(r.X + 14, r.Bottom - 2), new PointF(r.X, r.Bottom - 13), new PointF(r.X + 2, r.Y + 10) });
            return path;
        }

        private static void Write(Graphics g, FontFamily family, float size, string what, Color color, float x, float y, float width = 400)
        {
            using var font = new Font(family, size, family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(color);
            g.DrawString(what, font, ink, new RectangleF(x, y, width, 90));
        }

        private PointF At(MouseEventArgs e) => new PointF(e.X / scale, e.Y / scale);

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool button = step != Step.Working && Button.Contains(At(e));
            Cursor = button || step == Step.Ready && BoxLine.Contains(At(e)) ? Cursors.Hand : Cursors.Default;
            if (button != over) { over = button; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (step == Step.Ready && BoxLine.Contains(At(e))) { desktop = !desktop; Invalidate(); }
            else if (Button.Contains(At(e))) Go();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) Go();
            else if (e.KeyCode == Keys.Space && step == Step.Ready) { desktop = !desktop; Invalidate(); }
            else if (e.KeyCode == Keys.Escape) Close();
        }

        private async void Go()
        {
            if (step == Step.Working) return;
            if (step == Step.Done)
            {
                Process.Start(new ProcessStartInfo(Install.Game) { WorkingDirectory = Install.Home });
                Close();
                return;
            }
            step = Step.Working;
            Cursor = Cursors.Default;
            Say("Starting", 0f);
            int shown = 0;
            try
            {
                await Task.Run(() => Install.Run(desktop, (what, k) =>
                {
                    int now = Environment.TickCount;
                    if (k < 1f && now - shown < 50) return;
                    shown = now;
                    try { BeginInvoke((Action)(() => Say(what, k))); } catch (InvalidOperationException) { }
                }, stop.Token));
                if (IsDisposed) return;
                step = Step.Done;
                Say("Ready. From now on, type its name in Windows search to find the game.", 1f);
            }
            catch (Exception e)
            {
                if (IsDisposed) return;
                step = Step.Failed;
                Say(Explain(e), 0f);
            }
            finally { if (closing) Close(); }
        }

        private void Say(string what, float k) { line = what; done = k; Invalidate(); }

        public static string Explain(Exception e)
        {
            if (e is UpdateFiles.Problem) return e.Message;
            if (e is WebException) return "No connection to GitHub, where the game is. Check your internet and try again.";
            if (e is UnauthorizedAccessException) return "Windows does not let Setup write its files. An antivirus may be blocking it.";
            return "That did not work: " + e.Message;
        }

        // Closing while files are on their way: stop first, tidy up, then close.
        private bool closing;
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (step == Step.Working && !closing) { closing = true; stop.Cancel(); Say("Stopping", done); e.Cancel = true; }
            else if (step == Step.Working) e.Cancel = true;
            base.OnFormClosing(e);
        }
    }
}
