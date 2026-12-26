using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CrossCrease
{
    // Only these three display values may leave the launcher. No device IDs or log files.
    internal static class HardwareReport
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Display
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string name, int index, ref Display display, int flags);
        [DllImport("kernel32.dll")]
        static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);

        internal static string Model(string text)
        {
            string model = Regex.Replace(text ?? "", @"\s+", " ").Trim();
            return Regex.IsMatch(model, @"\A[A-Za-z0-9 .()+,_@\u2122\u00AE-]{1,112}\z") ? model : "";
        }

        internal static Dictionary<string, object> Read(string game)
        {
            string cpu = "", gpu = "";
            int ram = 0;
            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    if (key != null) cpu = Model(key.GetValue("ProcessorNameString") as string);
            }
            catch { }
            try
            {
                for (int i = 0; i < 32; ++i)
                {
                    var d = new Display { Size = Marshal.SizeOf(typeof(Display)) };
                    if (!EnumDisplayDevices(null, i, ref d, 0)) break;
                    if ((d.Flags & 5) != 5) continue; // Active primary display. The game may use a different GPU.
                    gpu = Model(d.Description);
                    break;
                }
            }
            catch { }
            try
            {
                ulong kib;
                if (GetPhysicallyInstalledSystemMemory(out kib) && kib >= 256UL * 1024 && kib <= 16777216UL * 1024)
                    ram = (int)(kib / 1024);
            }
            catch { }
            return new Dictionary<string, object> {
                { "op", "hardware" }, { "game", game }, { "cpu", cpu }, { "gpu", gpu }, { "ramMiB", ram }
            };
        }

        internal static void Send(CrossCreaseId id, Dictionary<string, object> data)
        {
            if (id == null || data == null) return;
            try
            {
                var thread = new Thread(delegate()
                {
                    try
                    {
                        Dictionary<string, object> answer;
                        id.Call(data, out answer);
                    }
                    catch { } // A failed diagnostic request must never prevent play.
                });
                // Finish the bounded request even if a game shortcut closes the launcher.
                thread.IsBackground = false;
                thread.Start();
            }
            catch { }
        }
    }

    public sealed partial class MainForm
    {
        void SetHardwareSharing(CrossCreaseId id, bool enabled)
        {
            SetLauncherSetting("share_hardware_" + id.Id, enabled);
            if (!enabled)
                HardwareReport.Send(id, new Dictionary<string, object> { { "op", "hardware" }, { "clear", true } });
        }

        bool AskHardware(CrossCreaseId id, Dictionary<string, object> info)
        {
            string cpu = (string)info["cpu"], gpu = (string)info["gpu"];
            int ram = (int)info["ramMiB"];
            string text = "Help CrossCrease diagnose problems and chart the PCs used for each game?\n\n"
                + "CPU   " + (cpu == "" ? "Unavailable" : cpu) + "\n"
                + "Primary display GPU   " + (gpu == "" ? "Unavailable" : gpu) + "\n"
                + "Installed RAM   " + (ram == 0 ? "Unavailable" : (ram / 1024.0).ToString("0.##") + " GiB")
                + "\n\nIf you choose Yes, this PC sends these details and the game name when you launch a game as "
                + id.Name + ". CrossCrease admins can see the latest report beside your game name for up to 30 days."
                + "\n\nOptional. Change this in the profile menu under Share PC hardware.";
            return MessageBox.Show(this, text, "CrossCrease - Share PC hardware?", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        Action PrepareHardwareReport(string game)
        {
            try
            {
                var id = CrossCreaseId.Load();
                if (id == null) return null;
                object setting = LauncherSetting("share_hardware_" + id.Id);
                if (setting is bool && !(bool)setting) return null;
                if (!(setting is bool) && shortcutGame != null) return null;
                var info = HardwareReport.Read(game);
                if (!(setting is bool))
                {
                    bool consent = AskHardware(id, info);
                    SetLauncherSetting("share_hardware_" + id.Id, consent);
                    if (!consent) return null;
                }
                return delegate { HardwareReport.Send(id, info); };
            }
            catch { return null; }
        }

        void AddHardwareSetting(ContextMenuStrip target)
        {
            var id = CrossCreaseId.Load();
            if (id == null) return;
            bool enabled = object.Equals(LauncherSetting("share_hardware_" + id.Id), true);
            target.Items.Add(new ToolStripMenuItem("Share PC hardware", null, delegate {
                if (enabled)
                {
                    if (MessageBox.Show(this, "Stop sharing on this PC and request deletion of all hardware reports for "
                        + id.Name + "? Other PCs have their own sharing settings.", "CrossCrease",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        SetHardwareSharing(id, false);
                }
                else if (AskHardware(id, HardwareReport.Read("")))
                    SetHardwareSharing(id, true);
            }) { Checked = enabled, ForeColor = Ui.Text });
        }
    }
}
