using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // One running launcher per build: starting it again brings the running one back (also from the tray)
    // and hands it what the second start was asked to do ("--play <game>", "--page <page>").
    // Another build, or the same build with its own data folder or CrossCreaseNet ID file (see "Test
    // overrides" in DEVELOPERS.md), runs beside it.
    static class SingleInstance
    {
        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);

        static Mutex mutex;
        static string name;
        static volatile bool closing;

        static string Name(string dataDirectory)
        {
            string key = typeof(SingleInstance).Assembly.ManifestModule.ModuleVersionId + "|" + // new with every build
                Path.GetFullPath(dataDirectory).TrimEnd('\\').ToUpperInvariant() + "|" +
                (Environment.GetEnvironmentVariable("CROSSCREASE_ID_FILE") ?? "").Trim().ToUpperInvariant() + "|" +
                WindowsIdentity.GetCurrent().User + "|" + System.Diagnostics.Process.GetCurrentProcess().SessionId;
            using (var sha = SHA256.Create())
                return "CrossCrease-launcher-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key)), 0, 12).Replace("-", "");
        }

        // True: this is the one to run. False: the running launcher took over, so this one ends.
        // A launcher that does not answer (it is just closing, or hangs) never stops a new start for good.
        public static bool Claim(string dataDirectory, string request)
        {
            try
            {
                name = Name(dataDirectory);
                mutex = new Mutex(false, "Local\\" + name);
                DateTime giveUp = DateTime.UtcNow.AddSeconds(10);
                do
                {
                    try { if (mutex.WaitOne(0)) return true; }
                    catch (AbandonedMutexException) { return true; }
                    if (HandOver(request)) return false;
                    Thread.Sleep(100);
                } while (DateTime.UtcNow < giveUp);
            }
            catch { }
            name = null;
            return true;
        }

        static bool HandOver(string request)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut))
                {
                    pipe.Connect(500);
                    AllowSetForegroundWindow(-1); // this start came from the player, so the running window may come to the front
                    var writer = new StreamWriter(pipe) { AutoFlush = true };
                    writer.WriteLine(request);
                    return new StreamReader(pipe).ReadLine() == "ok";
                }
            }
            catch { return false; }
        }

        // Called once the window exists. handle runs on the window's thread.
        public static void Listen(Form window, Action<string> handle)
        {
            if (name == null) return;
            window.FormClosed += delegate { closing = true; };
            var thread = new Thread(delegate()
            {
                while (!closing)
                {
                    try
                    {
                        using (var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1))
                        {
                            pipe.WaitForConnection();
                            string request = new StreamReader(pipe).ReadLine();
                            if (request == null || closing) continue;
                            window.BeginInvoke(new MethodInvoker(delegate { handle(request); }));
                            var writer = new StreamWriter(pipe) { AutoFlush = true };
                            writer.WriteLine("ok");
                            pipe.WaitForPipeDrain();
                        }
                    }
                    catch { Thread.Sleep(200); }
                }
            }) { IsBackground = true, Name = "single instance" };
            thread.Start();
        }
    }
}
