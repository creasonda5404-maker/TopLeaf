using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: AssemblyTitle("TopLeaf Setup")]
[assembly: AssemblyProduct("TopLeaf")]
[assembly: AssemblyDescription("Installs TopLeaf for the current user (no administrator rights)")]
[assembly: AssemblyCopyright("Copyright (c) 2026 TopLeaf contributors. MIT License.")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace TopLeaf.Setup
{
    /// <summary>
    /// Per-user installer and uninstaller for TopLeaf. Everything it does is listed on its first page:
    /// copy files to %LOCALAPPDATA%\Programs\TopLeaf, add a Start-menu shortcut and an "Installed apps" entry
    /// (HKCU), and only if you tick them: a desktop shortcut and launch-at-sign-in. Nothing is downloaded.
    ///   TopLeaf-Setup.exe [/silent] [/startup] [/desktop] [/nolaunch] [/dir=PATH]
    ///   "Uninstall TopLeaf.exe" /uninstall [/silent] [/keepsettings]
    /// </summary>
    internal static class Program
    {
        public const string Version = "1.0.0";
        public const string AppName = "TopLeaf";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TopLeaf";
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string UninstallerName = "Uninstall TopLeaf.exe";

        public static string DefaultDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName); } }
        public static string DataDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName); } }
        public static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"); } }
        public static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); } }

        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = Has(args, "/silent");
            string log = Arg(args, "/log=");
            try
            {
                if (Has(args, "/uninstall-stage2"))
                    return Uninstaller.Stage2(Arg(args, "/dir="), silent, Has(args, "/keepsettings"), log);
                if (Has(args, "/uninstall"))
                {
                    string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                    return Uninstaller.Start(dir, silent, Has(args, "/keepsettings"), log);
                }
                var opt = new Options
                {
                    Dir = Arg(args, "/dir=") ?? DefaultDir,
                    Startup = Has(args, "/startup"),
                    Desktop = Has(args, "/desktop"),
                    Launch = !Has(args, "/nolaunch"),
                };
                if (silent)
                {
                    Installer.Install(opt, s => Log(log, s));
                    if (opt.Launch) Installer.LaunchApp(opt.Dir);
                    return 0;
                }
                var app = new Application();
                Ui.Apply(app);
                return app.Run(new WizardWindow(opt));
            }
            catch (Exception ex)
            {
                Log(log, "ERROR " + ex);
                if (!silent) MessageBox.Show(ex.Message, "TopLeaf Setup", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        public static bool Has(string[] a, string s) { return a.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase)); }
        public static string Arg(string[] a, string p)
        {
            string x = a.FirstOrDefault(v => v.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            return x == null ? null : x.Substring(p.Length).Trim('"');
        }

        public static void Log(string path, string s)
        {
            if (path == null) return;
            try { File.AppendAllText(path, DateTime.Now.ToString("s") + " " + s + Environment.NewLine); } catch { }
        }
    }

    internal sealed class Options
    {
        public string Dir;
        public bool Startup, Desktop, Launch = true;
    }

    internal static class Installer
    {
        public static void Install(Options o, Action<string> step)
        {
            step("Checking requirements");
            if (Environment.OSVersion.Version.Build < 17763) throw new InvalidOperationException("TopLeaf needs Windows 10 version 1809 or later (Windows 11 recommended).");
            string exe = Path.Combine(o.Dir, "TopLeaf.exe");
            StopRunning(exe, step);

            step("Copying files to " + o.Dir);
            Directory.CreateDirectory(o.Dir);
            Extract("payload.TopLeaf.exe", exe);
            Extract("payload.TopLeaf.exe.config", exe + ".config");
            Extract("payload.LICENSE.txt", Path.Combine(o.Dir, "LICENSE.txt"));
            string self = Assembly.GetExecutingAssembly().Location;
            string uninst = Path.Combine(o.Dir, Program.UninstallerName);
            if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(uninst), StringComparison.OrdinalIgnoreCase)) File.Copy(self, uninst, true);

            step("Adding Start menu shortcut");
            Shortcut.Create(Program.StartMenuLink, exe, "", o.Dir, "TopLeaf status bar for Windows");
            if (o.Desktop) { step("Adding desktop shortcut"); Shortcut.Create(Program.DesktopLink, exe, "", o.Dir, "TopLeaf status bar for Windows"); }
            else if (File.Exists(Program.DesktopLink)) File.Delete(Program.DesktopLink);

            step("Registering in Installed apps");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Program.UninstallKey))
            {
                k.SetValue("DisplayName", "TopLeaf");
                k.SetValue("DisplayVersion", Program.Version);
                k.SetValue("Publisher", "TopLeaf contributors");
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", o.Dir);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("UninstallString", "\"" + uninst + "\" /uninstall");
                k.SetValue("QuietUninstallString", "\"" + uninst + "\" /uninstall /silent");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                long kb = new DirectoryInfo(o.Dir).GetFiles().Sum(f => f.Length) / 1024;
                k.SetValue("EstimatedSize", (int)Math.Max(1, kb), RegistryValueKind.DWord);
                k.SetValue("Comments", "iPhone/iPad-inspired top status bar and notification banners");
            }

            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(Program.RunKey))
            {
                if (o.Startup) { step("Turning on launch at sign-in"); run.SetValue("TopLeaf", "\"" + exe + "\" --startup"); }
                else if (run.GetValue("TopLeaf") != null) run.DeleteValue("TopLeaf");
            }
            step("Done");
        }

        private static void Extract(string resource, string target)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (s == null) throw new InvalidOperationException("Installer is damaged (missing " + resource + "). Please download it again.");
                string tmp = target + ".new";
                using (FileStream f = File.Create(tmp)) s.CopyTo(f);
                if (File.Exists(target)) File.Delete(target);
                File.Move(tmp, target);
            }
        }

        /// <summary>Asks a running TopLeaf to exit gracefully (so it gives back its reserved screen strip), then waits.</summary>
        public static void StopRunning(string exe, Action<string> step)
        {
            Process[] running = Process.GetProcessesByName("TopLeaf");
            if (running.Length == 0) return;
            step("Closing the running TopLeaf");
            string any = File.Exists(exe) ? exe : null;
            if (any == null) { try { any = running[0].MainModule.FileName; } catch { } }
            if (any != null && File.Exists(any))
            {
                try { using (Process p = Process.Start(new ProcessStartInfo(any, "--exit") { UseShellExecute = false })) p.WaitForExit(5000); } catch { }
            }
            foreach (Process p in running)
            {
                try { if (!p.WaitForExit(6000)) { p.Kill(); p.WaitForExit(3000); } } catch { }
                p.Dispose();
            }
        }

        public static void LaunchApp(string dir)
        {
            string exe = Path.Combine(dir, "TopLeaf.exe");
            if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = dir });
        }
    }

    internal static class Uninstaller
    {
        /// <summary>Stage 1 runs from the install folder: copy ourselves to %TEMP% so the folder can be deleted.</summary>
        public static int Start(string dir, bool silent, bool keep, string log)
        {
            if (!silent)
            {
                var app = new Application();
                Ui.Apply(app);
                var w = new UninstallWindow(dir);
                if (app.Run(w) != 0 || !w.Confirmed) return 2;
                keep = w.KeepSettings;
            }
            string tmp = Path.Combine(Path.GetTempPath(), "TopLeaf-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, tmp, true);
            string a = "/uninstall-stage2 \"/dir=" + dir + "\"" + (keep ? " /keepsettings" : "") + (silent ? " /silent" : "") + (log != null ? " \"/log=" + log + "\"" : "");
            // Exit right away (don't wait): stage 2 deletes this file once we have quit.
            Process.Start(new ProcessStartInfo(tmp, a) { UseShellExecute = false }).Dispose();
            return 0;
        }

        public static int Stage2(string dir, bool silent, bool keep, string log)
        {
            Thread.Sleep(600); // let stage 1 exit so its file in the install folder is unlocked
            Action<string> step = s => Program.Log(log, s);
            if (string.IsNullOrEmpty(dir)) dir = Program.DefaultDir;
            Remove(dir, keep, step);
            if (!silent)
            {
                var app = new Application();
                Ui.Apply(app);
                MessageBox.Show("TopLeaf has been removed." + (keep ? " Your settings were kept in " + Program.DataDir + "." : ""), "TopLeaf", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            // remove this temporary copy shortly after exit
            try
            {
                string me = Assembly.GetExecutingAssembly().Location;
                Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul & del /q \"" + me + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
            }
            catch { }
            return 0;
        }

        public static void Remove(string dir, bool keepSettings, Action<string> step)
        {
            string exe = Path.Combine(dir, "TopLeaf.exe");
            Installer.StopRunning(exe, step);
            step("Removing launch at sign-in (if set)");
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(Program.RunKey, true))
                if (run != null && run.GetValue("TopLeaf") != null) run.DeleteValue("TopLeaf");
            step("Removing shortcuts");
            foreach (string l in new[] { Program.StartMenuLink, Program.DesktopLink }) if (File.Exists(l)) File.Delete(l);
            step("Removing Installed apps entry");
            Registry.CurrentUser.DeleteSubKeyTree(Program.UninstallKey, false);
            step("Removing files");
            foreach (string f in new[] { "TopLeaf.exe", "TopLeaf.exe.config", "LICENSE.txt", Program.UninstallerName })
            {
                string p = Path.Combine(dir, f);
                for (int i = 0; i < 10 && File.Exists(p); i++) { try { File.Delete(p); } catch { Thread.Sleep(300); } }
            }
            try { if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
            if (!keepSettings && Directory.Exists(Program.DataDir)) { step("Removing settings"); try { Directory.Delete(Program.DataDir, true); } catch { } }
            step("Done");
        }
    }

    // ------------------------------------------------------------------ shortcut (IShellLink, documented COM API)

    internal static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr pfd, int flags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short k);
            void SetHotkey(short k);
            void GetShowCmd(out int c);
            void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch, out int i);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, int r);
            void Resolve(IntPtr hwnd, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        private interface IPersistFile
        {
            void GetClassID(out Guid c);
            [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string f, int mode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string f, [MarshalAs(UnmanagedType.Bool)] bool remember);
        }

        public static void Create(string lnk, string target, string args, string workDir, string description)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnk));
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(target);
            link.SetArguments(args ?? "");
            link.SetWorkingDirectory(workDir);
            link.SetDescription(description);
            link.SetIconLocation(target, 0);
            ((IPersistFile)link).Save(lnk, true);
            Marshal.ReleaseComObject(link);
        }
    }

    // ------------------------------------------------------------------ UI

    internal static class Ui
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI");

        public static void Apply(Application app)
        {
            app.Resources["Bg"] = new LinearGradientBrush(C("#0B120E"), C("#12211A"), 90);
            app.Resources["Text"] = new SolidColorBrush(C("#EEF3EA"));
            app.Resources["Muted"] = new SolidColorBrush(C("#9DB09A"));
            app.Resources["Sage"] = new SolidColorBrush(C("#A7D39F"));
            app.Resources["Surface"] = new SolidColorBrush(C("#17221B"));
        }

        public static Color C(string h) { return (Color)ColorConverter.ConvertFromString(h); }

        public static TextBlock T(string s, double size, string brush, FontWeight? w = null)
        {
            var t = new TextBlock { Text = s, FontSize = size, FontFamily = Font, TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            if (w.HasValue) t.FontWeight = w.Value;
            return t;
        }

        public static CheckBox Box(string label, bool on)
        {
            var c = new CheckBox { IsChecked = on, Margin = new Thickness(0, 6, 0, 6), VerticalContentAlignment = VerticalAlignment.Center };
            var t = T(label, 13.5, "Text");
            t.Margin = new Thickness(6, 0, 0, 0);
            c.Content = t;
            return c;
        }

        public static Button Btn(string label, bool primary)
        {
            var b = new Button { Content = label, MinWidth = 110, Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0), FontFamily = Font, FontSize = 13.5 };
            if (primary) { b.Background = new SolidColorBrush(C("#A7D39F")); b.Foreground = new SolidColorBrush(C("#0A130D")); b.FontWeight = FontWeights.SemiBold; b.IsDefault = true; }
            return b;
        }

        public static Window Frame(Window w, string title)
        {
            w.Title = title;
            w.Width = 560; w.Height = 470;
            w.ResizeMode = ResizeMode.CanMinimize;
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.SetResourceReference(Control.BackgroundProperty, "Bg");
            w.FontFamily = Font;
            return w;
        }
    }

    internal sealed class WizardWindow : Window
    {
        private readonly Options _o;
        private readonly ContentControl _page = new ContentControl();
        private readonly StackPanel _buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };

        public WizardWindow(Options o)
        {
            _o = o;
            Ui.Frame(this, "TopLeaf Setup");
            var root = new DockPanel { Margin = new Thickness(28, 22, 28, 20) };
            DockPanel.SetDock(_buttons, Dock.Bottom);
            root.Children.Add(_buttons);
            root.Children.Add(_page);
            Content = root;
            Welcome();
        }

        private void SetButtons(params Button[] b) { _buttons.Children.Clear(); foreach (Button x in b) _buttons.Children.Add(x); }

        private StackPanel Page(string title, string sub)
        {
            var sp = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            var leaf = Ui.T("\U0001F33F", 24, "Sage");
            leaf.FontFamily = new FontFamily("Segoe UI Emoji");
            leaf.Margin = new Thickness(0, 0, 10, 0);
            head.Children.Add(leaf);
            head.Children.Add(Ui.T(title, 22, "Text", FontWeights.SemiBold));
            sp.Children.Add(head);
            if (sub != null) { var s = Ui.T(sub, 13, "Muted"); s.Margin = new Thickness(0, 0, 0, 14); sp.Children.Add(s); }
            _page.Content = sp;
            return sp;
        }

        private void Welcome()
        {
            StackPanel p = Page("Install TopLeaf " + Program.Version, "An iPhone/iPad-inspired status bar for the top of every display: time and calendar on the left, battery, network, volume and notifications on the right.");
            var box = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10) };
            box.SetResourceReference(Border.BackgroundProperty, "Surface");
            var list = new StackPanel();
            list.Children.Add(Ui.T("What Setup will do", 13.5, "Text", FontWeights.SemiBold));
            foreach (string s in new[]
            {
                "• Copy TopLeaf to " + _o.Dir,
                "• Add TopLeaf to the Start menu and to Settings › Apps › Installed apps",
                "• For your Windows account only — no administrator rights needed",
                "• Nothing is downloaded, and no other software is included",
                "Requirements: Windows 11 (or Windows 10 1809+) with .NET Framework 4.8, which Windows already includes.",
            })
            { var t = Ui.T(s, 12.5, "Muted"); t.Margin = new Thickness(0, 4, 0, 0); list.Children.Add(t); }
            box.Child = list;
            p.Children.Add(box);
            var lic = Ui.T("TopLeaf is free, open-source software under the MIT License. By installing you accept its terms (a copy is installed as LICENSE.txt).", 12, "Muted");
            lic.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(lic);
            Button next = Ui.Btn("Next", true), cancel = Ui.Btn("Cancel", false);
            next.Click += (s, e) => OptionsPage();
            cancel.Click += (s, e) => Close();
            SetButtons(cancel, next);
        }

        private void OptionsPage()
        {
            StackPanel p = Page("Options", "You can change these later in TopLeaf's settings.");
            CheckBox startup = Ui.Box("Launch TopLeaf when I sign in to Windows", _o.Startup);
            CheckBox desktop = Ui.Box("Add a desktop shortcut", _o.Desktop);
            p.Children.Add(startup);
            p.Children.Add(desktop);
            var note = Ui.T("While TopLeaf runs it reserves a slim strip at the top of each display (like the taskbar does at the bottom), so maximized windows sit just below it. Your Windows taskbar is not changed.", 12, "Muted");
            note.Margin = new Thickness(0, 14, 0, 0);
            p.Children.Add(note);
            Button back = Ui.Btn("Back", false), install = Ui.Btn("Install", true);
            back.Click += (s, e) => Welcome();
            install.Click += (s, e) => { _o.Startup = startup.IsChecked == true; _o.Desktop = desktop.IsChecked == true; Run(); };
            SetButtons(back, install);
        }

        private void Run()
        {
            StackPanel p = Page("Installing…", null);
            var status = Ui.T("", 13, "Muted");
            var bar = new ProgressBar { IsIndeterminate = true, Height = 6, Margin = new Thickness(0, 16, 0, 10) };
            p.Children.Add(bar);
            p.Children.Add(status);
            SetButtons();
            var o = _o;
            var t = new Thread(() =>
            {
                string error = null;
                try { Installer.Install(o, s => Dispatcher.BeginInvoke(new Action(() => status.Text = s))); }
                catch (Exception ex) { error = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() => Done(error)));
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        private void Done(string error)
        {
            if (error != null)
            {
                StackPanel e = Page("Setup couldn't finish", error);
                Button close = Ui.Btn("Close", true);
                close.Click += (s, a) => Close();
                SetButtons(close);
                return;
            }
            StackPanel p = Page("TopLeaf is installed", "Find it any time in the Start menu. Remove it from Settings › Apps › Installed apps.");
            CheckBox launch = Ui.Box("Start TopLeaf now", _o.Launch);
            p.Children.Add(launch);
            var tip = Ui.T("Tip: click the time for the calendar, and the icons on the right for battery, network, volume and notifications. The leaf icon in the system tray opens Settings.", 12, "Muted");
            tip.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(tip);
            Button finish = Ui.Btn("Finish", true);
            finish.Click += (s, a) => { if (launch.IsChecked == true) Installer.LaunchApp(_o.Dir); Close(); };
            SetButtons(finish);
        }
    }

    internal sealed class UninstallWindow : Window
    {
        public bool Confirmed, KeepSettings;

        public UninstallWindow(string dir)
        {
            Ui.Frame(this, "Uninstall TopLeaf");
            Height = 360;
            var root = new DockPanel { Margin = new Thickness(28, 22, 28, 20) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);
            var sp = new StackPanel();
            sp.Children.Add(Ui.T("Remove TopLeaf?", 22, "Text", FontWeights.SemiBold));
            var t = Ui.T("This closes TopLeaf (giving back the strip it reserves at the top of your displays), and removes its files from " + dir + ", its Start-menu and desktop shortcuts, its Installed apps entry and its launch-at-sign-in entry.", 13, "Muted");
            t.Margin = new Thickness(0, 8, 0, 12);
            sp.Children.Add(t);
            CheckBox keep = Ui.Box("Keep my TopLeaf settings for a future reinstall", false);
            sp.Children.Add(keep);
            root.Children.Add(sp);
            Button cancel = Ui.Btn("Cancel", false), go = Ui.Btn("Uninstall", true);
            cancel.Click += (s, e) => Close();
            go.Click += (s, e) => { Confirmed = true; KeepSettings = keep.IsChecked == true; Close(); };
            buttons.Children.Add(cancel);
            buttons.Children.Add(go);
            Content = root;
        }
    }
}
