using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TopLeaf.Core;

[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: AssemblyTitle("TopLeaf")]
[assembly: AssemblyProduct("TopLeaf")]
[assembly: AssemblyDescription("An iPhone/iPad-inspired top status bar and notification banners for Windows 11")]
[assembly: AssemblyCopyright("Copyright (c) 2026 TopLeaf contributors. MIT License.")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace TopLeaf.App
{
    internal static class Program
    {
        public const string Version = "1.0.0";
        private static string _logDir;

        [STAThread]
        private static int Main(string[] args)
        {
            // Switches: --exit (ask a running TopLeaf to quit), --settings, --notify "title" "body",
            // --render-preview=FILE.png [--light] (design image, then exit), --selftest (start, verify, exit).
            // Test-only: --data-dir=PATH (separate profile and instance).
            string dataDir = Arg(args, "--data-dir=");
            _logDir = dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TopLeaf");
            string preview = Arg(args, "--render-preview=");
            if (preview != null) return RenderPreview(preview, args.Contains("--light"));

            string suffix = dataDir == null ? "" : "." + (dataDir.ToLowerInvariant().GetHashCode() & 0x7fffffff);
            bool created;
            using (var mutex = new Mutex(true, @"Local\TopLeaf.SingleInstance.v1" + suffix, out created))
            using (var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TopLeaf.Settings.v1" + suffix))
            using (var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TopLeaf.Exit.v1" + suffix))
            using (var inboxSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TopLeaf.Inbox.v1" + suffix))
            {
                int ni = Array.IndexOf(args, "--notify");
                if (ni >= 0)
                {
                    WriteInbox(_logDir, ni + 1 < args.Length ? args[ni + 1] : "TopLeaf", ni + 2 < args.Length ? args[ni + 2] : "");
                    if (!created) { inboxSignal.Set(); return 0; }
                }
                if (!created)
                {
                    if (args.Contains("--exit")) exitSignal.Set(); else showSignal.Set();
                    return 0;
                }
                if (args.Contains("--exit")) return 0;

                // Software rendering: TopLeaf never creates a Direct3D device, so it can't affect GPU power states or
                // contribute to display-driver black screens. Animations are capped at 60 fps and nothing animates idle.
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(60));

                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Controller c = null;
                int errors = 0;
                app.DispatcherUnhandledException += (s, e) =>
                {
                    Log(e.Exception);
                    e.Handled = ++errors < 20;
                    if (!e.Handled && c != null) c.EmergencySave(); // gives the reserved top strip back before dying
                };
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Log(e.ExceptionObject as Exception);
                    AppBar.AllBars.ReleaseAll();
                };
                app.SessionEnding += (s, e) => { if (c != null) c.EmergencySave(); };
                app.Exit += (s, e) => AppBar.AllBars.ReleaseAll();

                c = new Controller(dataDir);
                RegisteredWaitHandle w1 = ThreadPool.RegisterWaitForSingleObject(showSignal, (st, t) => app.Dispatcher.BeginInvoke(new Action(c.OpenSettings)), null, -1, false);
                RegisteredWaitHandle w2 = ThreadPool.RegisterWaitForSingleObject(exitSignal, (st, t) => app.Dispatcher.BeginInvoke(new Action(c.Exit)), null, -1, true);
                RegisteredWaitHandle w3 = ThreadPool.RegisterWaitForSingleObject(inboxSignal, (st, t) => app.Dispatcher.BeginInvoke(new Action(c.HandleInbox)), null, -1, false);
                app.Startup += (s, e) =>
                {
                    c.Run();
                    c.HandleInbox();
                    if (args.Contains("--settings")) c.OpenSettings();
                    if (args.Contains("--selftest")) SelfTest(c);
                };
                app.Run();
                w1.Unregister(null); w2.Unregister(null); w3.Unregister(null);
                GC.KeepAlive(mutex);
            }
            return Environment.ExitCode;
        }

        private static void WriteInbox(string dir, string title, string body)
        {
            try
            {
                string inbox = Path.Combine(dir, "inbox");
                Directory.CreateDirectory(inbox);
                string t = (title ?? "").Replace("\r", " ").Replace("\n", " ");
                if (t.Length > 200) t = t.Substring(0, 200);
                string b = body ?? "";
                if (b.Length > 1000) b = b.Substring(0, 1000);
                File.WriteAllText(Path.Combine(inbox, DateTime.UtcNow.Ticks + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".txt"), t + "\n" + b, Encoding.UTF8);
            }
            catch { }
        }

        private static void SelfTest(Controller c)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                c.WriteStatus(true);
                bool ok = c.Bars.Count > 0 && c.Bars.All(b => b.Left.IsVisible || b.Right.IsVisible || b.HiddenForFullscreen);
                try { File.WriteAllText(Path.Combine(c.DataDir, "selftest.txt"), ok ? "PASS bars=" + c.Bars.Count : "FAIL bars=" + c.Bars.Count); } catch { }
                Environment.ExitCode = ok ? 0 : 3;
                c.Exit();
            };
            t.Start();
        }

        private static string Arg(string[] args, string prefix)
        {
            string a = args.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            return a == null ? null : a.Substring(prefix.Length).Trim('"');
        }

        public static void Log(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(_logDir);
                string path = Path.Combine(_logDir, "error.log");
                if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

        // ------------------------------------------------------------------ design preview (README images)

        /// <summary>Renders an original design illustration with sample data only (no personal information).</summary>
        private static int RenderPreview(string path, bool light)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Controller.LoadStyles(app);
            Theme.Apply(app.Resources, light ? "Light" : "Dark", 0.94);
            string tmp = Path.Combine(Path.GetTempPath(), "TopLeafPreview-" + Guid.NewGuid().ToString("N"));
            var c = new Controller(tmp);
            c.FixedNow = new DateTime(2026, 11, 14, 9, 41, 0);
            c.Battery = BatteryView.From(new PowerRaw { ACLineStatus = 1, BatteryFlag = 8, BatteryLifePercent = 80, BatteryLifeTime = -1 });
            c.Net = NetView.From(NetKind.Wifi, Connectivity.Internet, 4);
            c.Volume = new VolumeView { Available = true, Level = 0.6 };
            c.Notes.Post(new Note { Source = "TopLeaf", Title = "Charging", Body = "Battery at 80%" }, BannerSuppression.BannersOff);
            c.Notes.Post(new Note { Source = "Study timer", Title = "Time for an eye break", Body = "Look 20 feet away for 20 seconds." }, BannerSuppression.BannersOff);
            var d = new DisplayInfo { Name = "preview", Key = "preview", Bounds = new PxRect(0, 0, 1180, 700), Scale = 1 };
            c.Settings.Theme = light ? "Light" : "Dark"; // light preview = dark text on a light wallpaper
            var bar = new DisplayBar(c, d);
            bar.Left.Refresh(); bar.Left.ApplyLevel(0);
            bar.Right.Refresh(); bar.Right.ApplyLevel(0);

            const double W = 1180, H = 440, Band = 30;
            var canvas = new Canvas { Width = W, Height = H, ClipToBounds = true };
            canvas.Background = new LinearGradientBrush(light ? Theme.C("#B7B0A6") : Theme.C("#2A4436"), light ? Theme.C("#8F887F") : Theme.C("#0B1711"), 75);
            for (int i = 0; i < 5; i++)
            {
                var blob = new System.Windows.Shapes.Ellipse { Width = 420 + i * 90, Height = 420 + i * 90, Opacity = 0.08, Fill = new SolidColorBrush(light ? Colors.White : Theme.C("#A7D39F")) };
                Canvas.SetLeft(blob, 120 + i * 180); Canvas.SetTop(blob, 120 + (i % 2) * 60);
                canvas.Children.Add(blob);
            }
            ResourceDictionary tone = Theme.BarTone(light, c.Settings.BarTint);
            var strip = new Grid { Width = W, Height = Band, Resources = tone };
            var frost = new Border();
            frost.SetResourceReference(Border.BackgroundProperty, "BarTint");
            strip.Children.Add(frost);
            FrameworkElement left = bar.Left.DetachVisual(Band), right = bar.Right.DetachVisual(Band);
            left.HorizontalAlignment = HorizontalAlignment.Left; left.Margin = new Thickness(14, 0, 0, 0);
            right.HorizontalAlignment = HorizontalAlignment.Right; right.Margin = new Thickness(0, 0, 14, 0);
            strip.Children.Add(left);
            strip.Children.Add(right);
            // centre: generic placeholders for the user's own island apps (not any app's artwork)
            var islands = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0) };
            islands.Children.Add(new Border { Width = 70, Height = 19, CornerRadius = new CornerRadius(9.5), Background = Brushes.Black });
            var leaf = Ui.Glyph("\uE8BD", 8, "Sage");
            leaf.Foreground = new SolidColorBrush(Theme.C("#A7D39F"));
            islands.Children.Add(new Border { Width = 17, Height = 11, Margin = new Thickness(5, 4, 0, 0), CornerRadius = new CornerRadius(5.5), Background = Brushes.Black, Child = leaf });
            strip.Children.Add(islands);
            canvas.Children.Add(strip);
            var caption = Ui.Text("centre islands stay free", 11, "Muted");
            caption.Foreground = new SolidColorBrush(light ? Theme.C("#2E3B33") : Theme.C("#B9CFB4"));
            Canvas.SetLeft(caption, W / 2 - 62); Canvas.SetTop(caption, Band + 8);
            canvas.Children.Add(caption);

            Action r1;
            Border cal = Ui.Card(Panels.Calendar(c, out r1), 18, new Thickness(16, 14, 16, 14));
            cal.Width = 316;
            Canvas.SetLeft(cal, 10); Canvas.SetTop(cal, 46);
            canvas.Children.Add(cal);
            Border banner = Panels.NoteCard(c, c.Notes.History[0], true, () => { });
            banner.Width = 364;
            Canvas.SetLeft(banner, W - 10 - 364); Canvas.SetTop(banner, 46);
            canvas.Children.Add(banner);
            Border banner2 = Panels.NoteCard(c, c.Notes.History[1], true, () => { });
            banner2.Width = 364;
            Canvas.SetLeft(banner2, W - 10 - 364); Canvas.SetTop(banner2, 46 + 92);
            canvas.Children.Add(banner2);

            canvas.Measure(new Size(W, H));
            canvas.Arrange(new Rect(0, 0, W, H));
            canvas.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)(W * 2), (int)(H * 2), 192, 192, PixelFormats.Pbgra32);
            rtb.Render(canvas);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using (FileStream fs = File.Create(path)) enc.Save(fs);
            bar.Close();
            try { Directory.Delete(tmp, true); } catch { }
            return 0;
        }
    }
}
