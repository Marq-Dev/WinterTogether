using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinterTogether.Setup
{
    internal static class Program
    {
        private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinterTogether");
        private static readonly string Log = Path.Combine(Root, "install.log");

        [STAThread]
        public static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            bool prepare = args.Length == 1 && args[0] == "--install-only";
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 2 && args[0] == "--preview")
            {
                using (var window = new Splash())
                using (var preview = new Bitmap(580, 290))
                {
                    window.SetProgress(65, "Preparing the co-op world");
                    window.DrawToBitmap(preview, new Rectangle(0, 0, 580, 290));
                    preview.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                }
                return 0;
            }
            using (var mutex = new Mutex(false, @"Local\WinterTogetherSetup"))
            {
                // A prior version may still have an open handle while it waits
                // for the update process. Ownership, not creation, is the lock.
                try { if (!mutex.WaitOne(0)) return 1; }
                catch (AbandonedMutexException) { }
                try
                {
                    Directory.CreateDirectory(Root);
                    Write("Starting " + Install.Version);
                    string upgrade = null;
                    try { upgrade = new Updates(Root).Next(); }
                    catch (Exception e) { Write("Update skipped: " + e.Message); }
                    if (upgrade != null)
                    {
                        Write("Starting verified update " + upgrade);
                        mutex.ReleaseMutex();
                        using (var next = Process.Start(upgrade, prepare ? "--install-only" : ""))
                        {
                            if (!prepare) return 0;
                            next.WaitForExit();
                            return next.ExitCode;
                        }
                    }
                    if (Process.GetProcessesByName("mywintercar").Length != 0 || Process.GetProcessesByName("MWCoop").Length != 0)
                        throw new InvalidOperationException("Close My Winter Car and the multiplayer lobby before updating Winter Together.");

                    string source = Install.Locate();
                    if (!Install.ValidGame(source) && File.Exists(Path.Combine(Root, "source.txt")))
                        source = File.ReadAllText(Path.Combine(Root, "source.txt"));
                    if (!Install.ValidGame(source) && !prepare)
                    {
                        using (var browse = new OpenFileDialog { Title = "Select your Steam copy of My Winter Car", Filter = "My Winter Car|mywintercar.exe" })
                        {
                            if (browse.ShowDialog() != DialogResult.OK) return 1;
                            source = Path.GetDirectoryName(browse.FileName);
                        }
                    }
                    using (var splash = new Splash())
                    {
                        var setup = new Install(Root, (n, line) =>
                        {
                            Write(line);
                            if (!prepare) splash.Invoke((Action)(() => splash.SetProgress(n, line)));
                        });
                        setup.Detect(source);
                        Write("Steam game " + setup.Patch + " (" + setup.Build + ")");
                        if (setup.Build != Install.TargetBuild)
                        {
                            string text = "This release was tested on Steam build " + Install.TargetBuild + ". Your build is " + setup.Build +
                                ". Some game events may differ. Continue with the private game copy?";
                            if (prepare || MessageBox.Show(text, "New game build", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                                return 1;
                        }
                        Action work = () =>
                        {
                            setup.Progress(10, "Preparing your private game copy");
                            setup.CopyGame(source);
                            setup.Dependencies();
                            setup.Progress(88, "Setting up multiplayer and checking the co-op save");
                            setup.Configure();
                            Install.Atomic(Path.Combine(Root, "source.txt"), System.Text.Encoding.UTF8.GetBytes(source));
                            string target = Path.Combine(Root, Install.ReleaseName);
                            if (!string.Equals(Install.Self, target, StringComparison.OrdinalIgnoreCase))
                                Install.Atomic(target, File.ReadAllBytes(Install.Self));
                            setup.Progress(100, "Ready to host or join");
                        };
                        if (prepare) work();
                        else
                        {
                            Exception error = null;
                            splash.Shown += async delegate
                            {
                                try { await Task.Run(work); await Task.Delay(550); }
                                catch (Exception e) { error = e; }
                                finally { splash.Finish(); }
                            };
                            Application.Run(splash);
                            if (error != null) throw error;
                        }
                        CreateShortcut();
                        Write("Winter Together ready");
                        if (!prepare) Process.Start(setup.LaunchInfo());
                    }
                    return 0;
                }
                catch (Exception error)
                {
                    try { Write(error.ToString()); } catch { }
                    if (!prepare) MessageBox.Show(error.Message + "\n\nDetails in " + Log, "Winter Together", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
        }

        private static void CreateShortcut()
        {
            string exe = Path.Combine(Root, Install.ReleaseName);
            string link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Winter Together.lnk");
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut = shell.CreateShortcut(link);
                if (File.Exists(link) && !string.Equals(Path.GetDirectoryName((string)shortcut.TargetPath), Root, StringComparison.OrdinalIgnoreCase))
                {
                    Write("Kept the existing unrelated desktop shortcut.");
                    return;
                }
                shortcut.TargetPath = exe;
                shortcut.WorkingDirectory = Root;
                shortcut.Description = "Launch My Winter Car co-op with Winter Together";
                shortcut.Save();
            }
            catch (Exception e) { Write("Shortcut unavailable: " + e.Message); }
        }

        private static void Write(string message)
        {
            File.AppendAllText(Log, DateTime.Now.ToString("s") + " " + message + Environment.NewLine);
        }
    }

    internal sealed class Splash : Form
    {
        private int value;
        private string status = "Locating My Winter Car";
        private bool finished;
        internal Splash()
        {
            Text = "Winter Together";
            DoubleBuffered = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(580, 290);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.FromArgb(16, 30, 45);
        }

        internal void SetProgress(int amount, string line) { value = amount; status = line; Invalidate(); }
        internal void Finish() { finished = true; Close(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!finished && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var sky = new LinearGradientBrush(new Rectangle(0, 0, Width, 202), Color.FromArgb(19, 42, 72), Color.FromArgb(75, 146, 167), 70f))
                g.FillRectangle(sky, 0, 0, Width, 200);
            using (var sun = new SolidBrush(Color.FromArgb(255, 214, 162))) g.FillEllipse(sun, 437, 60, 70, 70);
            var random = new Random(25);
            for (int i = 0; i < 88; i++)
            {
                int x = random.Next(580), y = random.Next(154);
                if (x < 358 && y < 120) continue;
                g.FillEllipse(Brushes.AliceBlue, x, y, 1.4f, 1.4f);
            }
            for (int layer = 0; layer < 3; layer++)
            {
                using (var ink = new SolidBrush(new[] { Color.FromArgb(54, 105, 129), Color.FromArgb(31, 68, 91), BackColor }[layer]))
                {
                    for (int x = -12; x < 600; x += 4)
                    {
                        int y = (int)(152 + layer * 18 + Math.Sin(x / 73.0 + layer) * 13 - Math.Max(0, x - 380) * 0.13);
                        g.FillRectangle(ink, x, y, 6, 201 - y);
                        int h = random.Next(6, 17 + layer * 6);
                        if (layer == 2 && x > 492 && random.Next(4) == 0) h += 48;
                        for (int b = 0; b < 3; b++)
                        {
                            int baseY = y + 3 - b * h / 5, w = h * (5 - b) / 22;
                            g.FillPolygon(ink, new[] { new Point(x, baseY - h * 3 / 5), new Point(x - w, baseY), new Point(x + w, baseY) });
                        }
                    }
                }
            }
            using (var big = new Font("Segoe UI", 32f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var small = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var label = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var accent = new SolidBrush(Color.FromArgb(134, 235, 220)))
            {
                g.DrawString("MY WINTER CAR     /     CO-OP", label, accent, 31, 37);
                g.DrawString("Winter Together", big, Brushes.White, 28, 54);
                g.DrawString("ALPHA    " + Install.Version.ToString(3), label, Brushes.AliceBlue, 32, 106);
                g.DrawString(status, small, Brushes.White, 31, 215);
                g.DrawString(value + "%", label, accent, 510, 217);
                using (var bar = new SolidBrush(Color.FromArgb(57, 80, 99))) g.FillRectangle(bar, 33, 247, 514, 4);
                g.FillRectangle(accent, 33, 247, 514 * value / 100, 4);
            }
        }
    }
}
