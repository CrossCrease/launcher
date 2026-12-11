// CrossCrease app: the window around the Laravel launcher.
//
// It starts the bundled PHP on a free port of this PC, shows the app in a WebView2 window (the
// browser engine that comes with Windows; no browser window, no address bar) and stops PHP again
// when the window closes. Every request from the window carries a secret made for this session
// only, and the Laravel app refuses requests without it, so nothing else on the PC (a browser, a
// website) can use the app. Links to other places open in the player's own browser.
//
// Written for the C# compiler that comes with Windows (.NET Framework 4, C# 5), like CrossCrease.exe.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CrossCrease.App
{
    internal static class Program
    {
        public const string Name = "CrossCrease";

        [STAThread]
        private static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, @"Local\CrossCrease.App", out first))
            {
                if (!first)
                {
                    BringOtherToFront();
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainWindow());
            }
        }

        private static void BringOtherToFront()
        {
            var me = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(me.ProcessName))
            {
                if (p.Id == me.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                Native.ShowWindow(p.MainWindowHandle, 9); // SW_RESTORE
                Native.SetForegroundWindow(p.MainWindowHandle);
                return;
            }
        }
    }

    // Where things are. Packaged: CrossCreaseApp.exe, php\, app\ (Laravel), profiles\, assets\ side by
    // side. From the repository: the exe in laravel\desktop\bin, Laravel two folders up, PHP from
    // CROSSCREASE_PHP or PATH.
    internal static class Paths
    {
        public static readonly string ExeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

        public static readonly string Data = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrossCrease", "app");

        public static string Laravel()
        {
            var packaged = Path.Combine(ExeDir, "app");
            if (File.Exists(Path.Combine(packaged, "artisan"))) return packaged;
            var dir = new DirectoryInfo(ExeDir);
            for (var i = 0; dir != null && i < 4; i++, dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "artisan"))) return dir.FullName;
            return null;
        }

        public static string Php()
        {
            var packaged = Path.Combine(ExeDir, "php", "php.exe");
            if (File.Exists(packaged)) return packaged;
            var env = Environment.GetEnvironmentVariable("CROSSCREASE_PHP");
            if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    var candidate = Path.Combine(dir.Trim().Trim('"'), "php.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException) { }
            }
            return null;
        }
    }

    // The Laravel app, served by PHP's own small web server on 127.0.0.1 only.
    internal sealed class Server : IDisposable
    {
        public readonly int Port;
        public readonly string Token;
        public readonly string Origin;
        private readonly Process process;
        private readonly IntPtr job;
        private readonly Queue<string> lastLines = new Queue<string>();

        public Server(string php, string laravel, bool dev)
        {
            Port = FreePort();
            Token = RandomHex(32);
            Origin = "http://127.0.0.1:" + Port;

            var storage = Path.Combine(Paths.Data, "storage");
            foreach (var sub in new[] { @"framework\cache\data", @"framework\sessions", @"framework\views", "logs", @"bootstrap\cache" })
                Directory.CreateDirectory(Path.Combine(storage, sub));
            // Laravel's lists of packages and services are made again on every start (it takes milliseconds), so an
            // updated or moved app never uses the lists of another copy.
            foreach (var file in Directory.GetFiles(Path.Combine(storage, @"bootstrap\cache"), "*.php"))
            {
                try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            var router = Path.Combine(laravel, @"vendor\laravel\framework\src\Illuminate\Foundation\resources\server.php");
            var info = new ProcessStartInfo(php,
                "-S 127.0.0.1:" + Port + " -t \"" + Path.Combine(laravel, "public") + "\" \"" + router + "\"")
            {
                WorkingDirectory = Path.Combine(laravel, "public"),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            var env = info.EnvironmentVariables;
            env["APP_ENV"] = dev ? "local" : "production";
            env["APP_DEBUG"] = dev ? "true" : "false";
            env["APP_KEY"] = AppKey();
            env["APP_URL"] = Origin;
            env["LARAVEL_STORAGE_PATH"] = storage;
            env["CROSSCREASE_APP_TOKEN"] = Token;
            env["SESSION_DRIVER"] = "file";
            env["CACHE_STORE"] = "file";
            env["LOG_CHANNEL"] = "single";

            job = KillWithThisApp();
            process = Process.Start(info);
            if (job != IntPtr.Zero) Native.AssignProcessToJobObject(job, process.Handle);
            process.OutputDataReceived += (s, e) => Remember(e.Data);
            process.ErrorDataReceived += (s, e) => Remember(e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        public bool Exited { get { return process.HasExited; } }

        public string LastOutput
        {
            get { lock (lastLines) return string.Join(Environment.NewLine, lastLines.ToArray()); }
        }

        // Waits until Laravel answers (its /up page), or PHP stops, or time runs out.
        public bool WaitUntilReady(TimeSpan limit)
        {
            var until = DateTime.UtcNow + limit;
            while (DateTime.UtcNow < until && !process.HasExited)
            {
                try
                {
                    var request = (HttpWebRequest)WebRequest.Create(Origin + "/up");
                    request.Timeout = 2000;
                    request.Proxy = null;
                    request.Headers["X-CrossCrease-App"] = Token;
                    using (var response = (HttpWebResponse)request.GetResponse())
                        if ((int)response.StatusCode == 200) return true;
                }
                catch (WebException) { }
                Thread.Sleep(150);
            }
            return false;
        }

        public void Dispose()
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            if (job != IntPtr.Zero) Native.CloseHandle(job);
        }

        private void Remember(string line)
        {
            if (line == null) return;
            lock (lastLines)
            {
                lastLines.Enqueue(line);
                while (lastLines.Count > 40) lastLines.Dequeue();
            }
        }

        private static int FreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static string RandomHex(int bytes)
        {
            var data = new byte[bytes];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(data);
            var text = new StringBuilder(bytes * 2);
            foreach (var b in data) text.Append(b.ToString("x2"));
            return text.ToString();
        }

        // Laravel's encryption key for this PC, made once and kept with the app's data.
        private static string AppKey()
        {
            var file = Path.Combine(Paths.Data, "app.key");
            if (File.Exists(file))
            {
                var saved = File.ReadAllText(file).Trim();
                if (saved.StartsWith("base64:", StringComparison.Ordinal)) return saved;
            }
            var key = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(key);
            var text = "base64:" + Convert.ToBase64String(key);
            Directory.CreateDirectory(Paths.Data);
            File.WriteAllText(file, text);
            return text;
        }

        // A job object that ends PHP when this app ends, even after a crash. Programs PHP starts
        // (CrossCrease.exe for Play, and the game) break away from it and keep running.
        private static IntPtr KillWithThisApp()
        {
            var handle = Native.CreateJobObject(IntPtr.Zero, null);
            if (handle == IntPtr.Zero) return IntPtr.Zero;
            var info = new Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = Native.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE | Native.JOB_OBJECT_LIMIT_SILENT_BREAKAWAY_OK;
            var size = Marshal.SizeOf(typeof(Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(info, buffer, false);
                if (!Native.SetInformationJobObject(handle, 9 /* JobObjectExtendedLimitInformation */, buffer, (uint)size))
                {
                    Native.CloseHandle(handle);
                    return IntPtr.Zero;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return handle;
        }
    }

    internal sealed class MainWindow : Form
    {
        private static readonly Color Background = Color.FromArgb(8, 13, 24);
        private readonly bool dev = Environment.GetEnvironmentVariable("CROSSCREASE_APP_DEV") == "1";
        private readonly Label status;
        private WebView2 view;
        private Server server;
        private bool shown;

        public MainWindow()
        {
            Text = Program.Name;
            BackColor = Background;
            ForeColor = Color.FromArgb(150, 165, 190);
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(Scale(960), Scale(620));
            try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch (ArgumentException) { }
            WindowPlacement.Restore(this, new Size(Scale(1440), Scale(900)));

            status = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 11f),
                Text = "Starting CrossCrease…",
            };
            Controls.Add(status);
        }

        private int Scale(int value)
        {
            using (var g = CreateGraphics()) return (int)Math.Round(value * g.DpiX / 96f);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var laravel = Paths.Laravel();
            var php = Paths.Php();
            if (laravel == null || php == null)
            {
                Fail(laravel == null
                    ? "The app's files are missing next to CrossCreaseApp.exe (the \"app\" folder). Reinstall CrossCrease."
                    : "PHP is missing next to CrossCreaseApp.exe (the \"php\" folder). Reinstall CrossCrease.");
                return;
            }

            try { server = new Server(php, laravel, dev); }
            catch (Exception ex) { Fail("PHP could not be started: " + ex.Message); return; }

            var ready = await Task.Run(() => server.WaitUntilReady(TimeSpan.FromSeconds(30)));
            if (!ready)
            {
                Fail("CrossCrease could not start.\n\n" + server.LastOutput);
                return;
            }

            try
            {
                Directory.CreateDirectory(Paths.Data);
                var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Paths.Data, "webview"));
                view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Background, Visible = false };
                Controls.Add(view);
                await view.EnsureCoreWebView2Async(environment);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                Fail("CrossCrease needs Microsoft Edge WebView2, which comes with Windows 11 and current Windows 10.\n" +
                     "Install it from microsoft.com (search for \"WebView2 Runtime\") and start CrossCrease again.");
                return;
            }

            var core = view.CoreWebView2;
            var settings = core.Settings;
            settings.AreDevToolsEnabled = dev;
            settings.AreDefaultContextMenusEnabled = dev;
            settings.AreBrowserAcceleratorKeysEnabled = dev;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsSwipeNavigationEnabled = false;

            // The session secret goes with every request to the app, and only to the app.
            core.AddWebResourceRequestedFilter(server.Origin + "/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (s, args) =>
            {
                if (IsApp(args.Request.Uri)) args.Request.Headers.SetHeader("X-CrossCrease-App", server.Token);
            };

            // Anything that is not the app opens in the player's own browser.
            core.NavigationStarting += (s, args) =>
            {
                if (IsApp(args.Uri)) return;
                args.Cancel = true;
                OpenOutside(args.Uri);
            };
            core.NewWindowRequested += (s, args) =>
            {
                args.Handled = true;
                if (IsApp(args.Uri)) core.Navigate(args.Uri);
                else OpenOutside(args.Uri);
            };
            core.DocumentTitleChanged += (s, args) =>
            {
                var title = core.DocumentTitle;
                Text = string.IsNullOrEmpty(title) || title.StartsWith("127.0.0.1", StringComparison.Ordinal) ? Program.Name : title;
            };
            core.NavigationCompleted += (s, args) =>
            {
                if (shown) return;
                shown = true;
                view.Visible = true;
                status.Visible = false;
                view.Focus();
            };

            core.Navigate(server.Origin + "/");
        }

        private bool IsApp(string uri)
        {
            return uri == server.Origin || uri.StartsWith(server.Origin + "/", StringComparison.Ordinal);
        }

        private static void OpenOutside(string uri)
        {
            Uri parsed;
            if (!Uri.TryCreate(uri, UriKind.Absolute, out parsed)) return;
            if (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp) return;
            try { Process.Start(new ProcessStartInfo(parsed.AbsoluteUri) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { }
        }

        private void Fail(string message)
        {
            status.Text = message;
            status.Padding = new Padding(Scale(40));
            if (view != null) view.Visible = false;
            status.Visible = true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            WindowPlacement.Save(this);
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (view != null) view.Dispose();
            if (server != null) server.Dispose();
            base.OnFormClosed(e);
        }
    }

    // The window's size and place, kept with the app's data.
    internal static class WindowPlacement
    {
        private static readonly string File_ = Path.Combine(Paths.Data, "window.txt");

        public static void Restore(Form form, Size fallback)
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            var bounds = new Rectangle(
                area.Left + Math.Max(0, (area.Width - fallback.Width) / 2),
                area.Top + Math.Max(0, (area.Height - fallback.Height) / 2),
                Math.Min(fallback.Width, area.Width), Math.Min(fallback.Height, area.Height));
            var maximized = false;
            try
            {
                if (File.Exists(File_))
                {
                    var parts = File.ReadAllText(File_).Split(',');
                    var saved = new Rectangle(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]));
                    foreach (var screen in Screen.AllScreens)
                        if (screen.WorkingArea.IntersectsWith(saved) && saved.Width >= 400 && saved.Height >= 300) { bounds = saved; break; }
                    maximized = parts.Length > 4 && parts[4] == "max";
                }
            }
            catch (Exception) { }
            form.Bounds = bounds;
            if (maximized) form.WindowState = FormWindowState.Maximized;
        }

        public static void Save(Form form)
        {
            var b = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
            try
            {
                Directory.CreateDirectory(Paths.Data);
                File.WriteAllText(File_, b.X + "," + b.Y + "," + b.Width + "," + b.Height +
                    (form.WindowState == FormWindowState.Maximized ? ",max" : ""));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static class Native
    {
        public const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;
        public const uint JOB_OBJECT_LIMIT_SILENT_BREAKAWAY_OK = 0x1000;

        [StructLayout(LayoutKind.Sequential)]
        public struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
            public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr CreateJobObject(IntPtr attributes, string name);

        [DllImport("kernel32.dll")]
        public static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

        [DllImport("kernel32.dll")]
        public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr window);
    }
}
