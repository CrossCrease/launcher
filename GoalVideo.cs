using System;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Controls;

namespace CrossCrease
{
    static class GoalVideo
    {
        public static void Show(System.Windows.Forms.Control owner, string digest)
        {
            using (var dialog = new Form { Text = "CrossCrease | Goal video", StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(Ui.S(800), Ui.S(490)), MinimumSize = new Size(Ui.S(360), Ui.S(260)),
                BackColor = Color.Black, ShowInTaskbar = false })
            {
                var video = new MediaElement { LoadedBehavior = MediaState.Manual, IsMuted = true };
                var host = new ElementHost { Dock = DockStyle.Fill, Child = video };
                var toggle = new System.Windows.Forms.Button { Dock = DockStyle.Bottom, Height = Ui.S(40),
                    Text = "Loading goal video...", Enabled = false, BackColor = SystemColors.Control };
                dialog.Controls.Add(host);
                dialog.Controls.Add(toggle);
                bool playing = false;
                video.MediaOpened += delegate { playing = true; toggle.Enabled = true; toggle.Text = "Pause"; };
                video.MediaEnded += delegate { playing = false; video.Stop(); toggle.Text = "Replay"; };
                video.MediaFailed += delegate { toggle.Enabled = false; toggle.Text = "Video unavailable"; };
                toggle.Click += delegate
                {
                    if (playing) video.Pause(); else video.Play();
                    playing = !playing;
                    toggle.Text = playing ? "Pause" : "Play";
                };
                dialog.Shown += delegate
                {
                    video.Source = new Uri(Web.Base + "goal-video?" + digest);
                    video.Play();
                };
                dialog.FormClosed += delegate { video.Close(); };
                dialog.ShowDialog(owner);
            }
        }
    }
}
