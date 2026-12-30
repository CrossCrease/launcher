using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CrossCrease
{
    public sealed partial class MainForm
    {
        const string Sharing = "anonymous_sessions";

        static Form SessionQuestion()
        {
            var form = new Form {
                Text = "CrossCrease", StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, ShowIcon = false, AutoScaleMode = AutoScaleMode.None,
                BackColor = Ui.Background, ForeColor = Ui.Text, Font = Ui.Font("Segoe UI", 10)
            };
            int pad = Ui.S(24), width = Ui.S(464), y = pad;
            foreach (string line in new[] {
                "Share anonymous play statistics?",
                "Help CrossCrease find crashes in each game and runtime version. After you play, the launcher sends the game, runtime version, time played and how the session ended.",
                "A UTC date and a one-time receipt prevent repeat counts. Your account, device ID, hardware and logs stay out of these statistics. You can change this anytime in the profile menu."
            })
            {
                var label = new Label { Text = line, AutoSize = true, MaximumSize = new Size(width, 0),
                    Font = y == pad ? Ui.Font("Segoe UI", 15, FontStyle.Bold) : form.Font,
                    Location = new Point(pad, y) };
                form.Controls.Add(label);
                y += label.GetPreferredSize(new Size(width, 0)).Height + Ui.S(14);
            }
            y += Ui.S(6);
            int w = Ui.S(126), h = Ui.S(38);
            foreach (bool allow in new[] { false, true })
            {
                var button = new Button { Text = allow ? "Yes, share" : "No thanks",
                    DialogResult = allow ? DialogResult.Yes : DialogResult.No, FlatStyle = FlatStyle.Flat,
                    Bounds = new Rectangle(pad + width - w - (allow ? 0 : w + Ui.S(12)), y, w, h),
                    BackColor = allow ? Ui.Theme : Ui.BarColor, ForeColor = allow ? Color.Black : Ui.Text };
                button.FlatAppearance.BorderSize = 0;
                form.Controls.Add(button);
                if (!allow) form.CancelButton = button;
            }
            form.ClientSize = new Size(width + 2*pad, y + h + pad);
            return form;
        }

        void ChangeSessions(bool ask)
        {
            bool yes = false;
            if (ask)
                using (var form = SessionQuestion()) yes = form.ShowDialog(DialogOwner) == DialogResult.Yes;
            // Each opt-in replaces this local generation. A watcher from before opt-out stays disabled.
            string value = yes ? Guid.NewGuid().ToString("N") : "off";
            SetLauncherSetting(Sharing, value);
            if (!object.Equals(LauncherSetting(Sharing), value))
                MessageBox.Show(DialogOwner, "Could not save your sharing preference. Check Launcher settings.", "CrossCrease");
            if (!yes) SessionMonitor.Clear(dataDirectory);
        }

        void AddSessionSetting(ContextMenuStrip target)
        {
            bool enabled = SessionMonitor.Consent(dataDirectory) != null;
            target.Items.Add(new ToolStripMenuItem("Share anonymous play statistics", null,
                delegate { ChangeSessions(!enabled); }) { Checked = enabled, ForeColor = Ui.Text });
        }

        SessionMonitor PrepareSession(LibraryItem item, string executable)
        {
            try
            {
                var p = item.Profile;
                if (string.IsNullOrEmpty(p.session_process)) return null;
                if (LauncherSetting(Sharing) == null && shortcutGame == null && Visible && Opacity > 0) ChangeSessions(true);
                string consent = SessionMonitor.Consent(dataDirectory);
                if (consent == null) return null;
                var watch = new SessionMonitor { Game = p.id, Generation = consent, Root = Path.GetDirectoryName(executable),
                    Runtime = p.session_process, Folder = dataDirectory };
                if (p.session_pid != null)
                {
                    string package = packages.InstalledPath(p.id, p.packages[0]);
                    if (!Path.GetFullPath(executable).StartsWith(package + "\\", StringComparison.OrdinalIgnoreCase)) return null;
                    watch.Build = Path.GetFileName(package);
                    watch.Runtime = Path.GetFullPath(Path.Combine(package, p.session_process));
                    watch.PidFile = ResolvePath(p, p.session_pid);
                    watch.Marker = CrashFile(item);
                }
                return watch;
            }
            catch { return null; }
        }

        // Separate process so closing CrossCrease or using a shortcut doesn't lose the end of a game.
        internal sealed class SessionMonitor
        {
            public string Game, Generation, Folder, Root, Runtime, Build, PidFile, Marker;
            public int Wrapper;
            public long Started;
            static readonly Regex Version = new Regex(@"\A[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,5}(-rc[0-9]{1,4})?\z");

            public static string Consent(string folder)
            {
                try
                {
                    var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                        File.ReadAllText(Path.Combine(folder, "launcher.json")));
                    string value = data[Sharing] as string;
                    return value != null && Regex.IsMatch(value, @"\A[a-f0-9]{32}\z") ? value : null;
                }
                catch { return null; }
            }

            public void Start(Process wrapper)
            {
                try
                {
                    Wrapper = wrapper.Id;
                    Started = wrapper.StartTime.ToUniversalTime().Ticks;
                    using (var helper = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--watch-session") {
                        CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true }))
                    using (var input = new StreamWriter(helper.StandardInput.BaseStream, new UTF8Encoding(false)))
                        input.Write(new JavaScriptSerializer().Serialize(this));
                }
                catch { }
            }

            public static void Run()
            {
                try
                {
                    string json;
                    using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8)) json = input.ReadToEnd();
                    var watch = new JavaScriptSerializer().Deserialize<SessionMonitor>(json);
                    if (watch.Folder != DataDirectory() || watch.Generation == null ||
                        watch.Generation != Consent(watch.Folder)) return;
                    Process parent;
                    try { parent = Process.GetProcessById(watch.Wrapper); }
                    catch (ArgumentException) { watch.EarlyExit(); return; }
                    using (var wrapper = parent)
                    {
                        if (wrapper.StartTime.ToUniversalTime().Ticks != watch.Started) return;
                        if (watch.PidFile == null) watch.WatchBuilds(wrapper);
                        else watch.WatchPackage(wrapper);
                    }
                }
                catch { } // Optional measurement must never interfere with a game.
            }

            void WatchPackage(Process wrapper)
            {
                if (!Version.IsMatch(Build)) return;
                DateTime until = DateTime.UtcNow.AddMinutes(15);
                do
                {
                    try
                    {
                        int id;
                        if (File.GetLastWriteTimeUtc(PidFile).Ticks >= Started &&
                            int.TryParse(File.ReadAllText(PidFile).Trim(), out id))
                        using (var game = Process.GetProcessById(id))
                        {
                            if (game.StartTime.ToUniversalTime().Ticks >= Started &&
                                string.Equals(game.MainModule.FileName, Runtime, StringComparison.OrdinalIgnoreCase))
                            {
                                Observe(game, Build);
                                return;
                            }
                        }
                    }
                    catch { } // PID file may be in the middle of a write.
                } while (!wrapper.WaitForExit(100) && DateTime.UtcNow < until);
                if (wrapper.HasExited) EarlyExit();
            }

            // A startup crash may precede the first poll. Require this run's PID, runtime,
            // and the wrapper's explicit child exit line. A setup failure produces none.
            void EarlyExit()
            {
                if (PidFile == null || !Version.IsMatch(Build) || Generation != Consent(Folder)) return;
                string dir = Path.GetDirectoryName(PidFile);
                var run = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                    File.ReadAllText(Path.Combine(dir, "online.run.json")));
                DateTime start = DateTime.Parse((string)run["StartedUtc"], CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind).ToUniversalTime();
                int pid = (int)run["ProcessId"];
                if (start.Ticks < Started || !object.Equals(run["Executable"], Path.GetFileName(Runtime))
                    || File.GetLastWriteTimeUtc(PidFile).Ticks < Started ||
                    pid != int.Parse(File.ReadAllText(PidFile).Trim(), CultureInfo.InvariantCulture)) return;
                foreach (string folder in Directory.GetDirectories(dir, "online-????????-??????"))
                {
                    string log = Path.Combine(folder, "launch.log");
                    DateTime end = File.GetLastWriteTimeUtc(log);
                    if (end < start || end > start.AddSeconds(30) || File.GetCreationTimeUtc(log).Ticks < Started) continue;
                    bool matches = false;
                    foreach (string line in File.ReadLines(log))
                    {
                        if (line.EndsWith("Game process " + pid + " started; waiting for it to close.", StringComparison.Ordinal))
                            matches = true;
                        var exit = Regex.Match(line, @"Game closed with exit code 0x([0-9a-f]{8})\.$");
                        if (!matches || !exit.Success) continue;
                        Complete(Build, start, end, int.Parse(exit.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        return;
                    }
                }
            }

            // The partner front end can start different installed builds. Read the one actually run.
            void WatchBuilds(Process wrapper)
            {
                DateTime last = new DateTime(Started, DateTimeKind.Utc);
                string builds = Path.GetFullPath(Path.Combine(Root, "builds"));
                do
                {
                    if (Consent(Folder) != Generation) return;
                    foreach (var game in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Runtime)))
                    using (game)
                    {
                        try
                        {
                            DateTime start = game.StartTime.ToUniversalTime();
                            if (start < last) continue;
                            var dir = new DirectoryInfo(Path.GetDirectoryName(game.MainModule.FileName));
                            if (dir.Parent == null || !string.Equals(dir.Parent.FullName, builds, StringComparison.OrdinalIgnoreCase)
                                || !Regex.IsMatch(dir.Name, @"\Arc[0-9]{1,4}\z")) continue;
                            var info = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(
                                File.ReadAllText(Path.Combine(dir.FullName, "build.json")));
                            if (!object.Equals(info["id"], dir.Name)) continue;
                            string version = ((string)info["tag"]).TrimStart('v') + "-" + dir.Name;
                            if (!Version.IsMatch(version)) continue;
                            last = start.AddTicks(1);
                            Observe(game, version);
                        }
                        catch { }
                    }
                } while (!wrapper.WaitForExit(750));
            }

            bool FreshCrash(DateTime start, DateTime end)
            {
                if (string.IsNullOrEmpty(Marker)) return false;
                try
                {
                    var written = File.GetLastWriteTimeUtc(Marker);
                    if (written < start || written < end.AddSeconds(-10) || written > end.AddSeconds(1)) return false;
                    using (var file = File.OpenText(Marker))
                    {
                        if (file.ReadLine() != "format=1") return false;
                        string kind = file.ReadLine();
                        return kind == "kind=exception" || kind == "kind=assert";
                    }
                }
                catch { return false; }
            }

            static string Outcome(int code, bool caught)
            {
                switch (unchecked((uint)code))
                {
                    case 0xc0000005: case 0xc000001d: case 0xc0000094: case 0xc00000fd:
                    case 0xc0000374: case 0xc0000409: case 0xe06d7363:
                        return "crash";
                    default: return caught ? "crash" : code == 0 ? "normal" : "unknown";
                }
            }

            void Observe(Process game, string version)
            {
                bool first;
                using (var guard = new Mutex(true, @"Local\CrossCreaseSession-" + game.Id, out first))
                {
                    if (!first) return;
                    try
                    {
                        // Retain a handle until we have the process exit code and both OS timestamps.
                        IntPtr handle = game.Handle;
                        DateTime start = game.StartTime.ToUniversalTime();
                        while (!game.WaitForExit(5000)) if (Consent(Folder) != Generation) return;
                        DateTime end = game.ExitTime.ToUniversalTime();
                        Complete(version, start, end, game.ExitCode);
                    }
                    finally { guard.ReleaseMutex(); }
                }
            }

            void Complete(string version, DateTime start, DateTime end, int code)
            {
                var elapsed = (end - start).TotalSeconds;
                if (elapsed < 0 || elapsed > 604800 || Generation != Consent(Folder)) return;
                var item = new Completion {
                    game = Game, build = version, seconds = (int)Math.Round(elapsed),
                    outcome = Outcome(code, FreshCrash(start, end)),
                    day = end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    nonce = Guid.NewGuid().ToString("N")
                };
                string dir = Queue(Folder, Generation);
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, item.nonce + ".json");
                File.WriteAllText(path, new JavaScriptSerializer().Serialize(item));
                if (Generation != Consent(Folder)) { File.Delete(path); return; }
                Flush(Folder);
            }

            sealed class Completion
            {
                public string game, build, outcome, day, nonce;
                public int seconds;

                public bool Valid()
                {
                    DateTime date;
                    return Regex.IsMatch(game, @"\Anhl[0-9]{2}\z") && Version.IsMatch(build) &&
                        Regex.IsMatch(nonce, @"\A[a-f0-9]{32}\z") &&
                        (outcome == "normal" || outcome == "unknown" || outcome == "crash") &&
                        seconds >= 0 && seconds <= 604800 &&
                        DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
                        && date >= DateTime.UtcNow.Date.AddDays(-6) && date <= DateTime.UtcNow.Date;
                }
            }

            static string Queue(string folder, string id)
            {
                return Path.Combine(folder, "session-outbox", id);
            }

            public static void Clear(string folder)
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(Path.Combine(folder, "session-outbox")))
                    {
                        if (!Regex.IsMatch(Path.GetFileName(dir), @"\A[a-f0-9]{32}\z")
                            || (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
                        foreach (string file in Directory.GetFiles(dir, "*.json")) File.Delete(file);
                        Directory.Delete(dir);
                    }
                }
                catch { }
            }

            public static void Flush(string folder)
            {
                try
                {
                    string generation = Consent(folder);
                    if (generation == null || !Directory.Exists(Queue(folder, generation))) return;
                    var json = new JavaScriptSerializer { MaxJsonLength = 512 };
                    foreach (string file in Directory.GetFiles(Queue(folder, generation), "*.json"))
                    {
                        if (generation != Consent(folder)) break;
                        Completion item;
                        try { item = json.Deserialize<Completion>(File.ReadAllText(file)); }
                        catch { continue; }
                        if (item == null || !item.Valid()) { File.Delete(file); continue; }
                        // Re-serialize the strict wire type. No profile, account, log or local generation.
                        byte[] body = Encoding.UTF8.GetBytes(json.Serialize(item));
                        if (generation != Consent(folder)) return;
                        if (!Send(body)) break;
                        File.Delete(file);
                    }
                }
                catch { }
            }

            static bool Send(byte[] body)
            {
#if PRIVATE_UPDATE_TEST
                const string url = "http://127.0.0.1:18746/dashboard/api/public/playtime";
#else
                const string url = "https://crosscrease.com/dashboard/api/public/playtime";
#endif
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2 in the standalone watcher
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.AllowAutoRedirect = false;
                req.Method = "POST";
                req.Timeout = req.ReadWriteTimeout = 5000;
                req.ContentType = "application/json";
                req.Headers["X-CrossCrease-Session"] = "1";
                req.ContentLength = body.Length;
                using (var stream = req.GetRequestStream()) stream.Write(body, 0, body.Length);
                using (var response = (HttpWebResponse)req.GetResponse()) return response.StatusCode == HttpStatusCode.OK;
            }
        }
    }
}
