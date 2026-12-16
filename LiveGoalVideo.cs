using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Controls;

namespace CrossCrease
{
    sealed partial class Rink
    {
        public readonly List<Tuple<long, string, string>> Clips = new List<Tuple<long, string, string>>();
        readonly HashSet<string> shown = new HashSet<string>();
        bool joined;

        void ReadClips(Dictionary<string, object> match)
        {
            Clips.Clear();
            foreach (var value in Web.Arr(match, "videos"))
            {
                var row = Web.Arr(value);
                if (row.Count != 3 || !(row[2] is string)) continue;
                string hash = (string)row[2];
                if (hash.Length != 64 || !System.Text.RegularExpressions.Regex.IsMatch(hash, "^[a-f0-9]+$")) continue;
                int p, ticks;
                if (!int.TryParse(Convert.ToString(row[0]), out p) || !int.TryParse(Convert.ToString(row[1]), out ticks)
                    || p < 0 || p > 9 || ticks < 0 || ticks > 36000) continue;
                var matches = goals.FindAll(g => Convert.ToInt32(g[1]) == p && Convert.ToInt32(g[2]) == ticks);
                if (matches.Count != 1) continue;
                string time = "P" + (p + 1) + " " + (ticks / 1800) + ":" + ((ticks / 30) % 60).ToString("00");
                Clips.Add(Tuple.Create((long)matches[0][0], time, hash));
                if (!joined) shown.Add(hash);
            }
            Clips.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            joined = true;
        }

        public string NextClip(long now, bool enabled)
        {
            foreach (var clip in Clips)
            {
                long age = now + offset - clip.Item1;
                if (!enabled || age > 60000) shown.Add(clip.Item3);
                else if (age >= Delay && shown.Add(clip.Item3)) return clip.Item3;
            }
            return null;
        }
    }

    sealed partial class OnlineView
    {
        ElementHost clipHost;
        MediaElement clipPlayer;
        Rink playingRink;
        string playingDigest;
        long clipStarted;
        bool automatic = true;

        void StopClip()
        {
            if (clipHost == null) return;
            var video = clipPlayer;
            var host = clipHost;
            playingRink = null;
            playingDigest = null;
            clipHost = null;
            clipPlayer = null;
            video.Close();
            host.Child = null;
            Controls.Remove(host);
            host.Dispose();
            if (!Disposing) Invalidate();
        }

        void PlayClip(Rink rink, string digest)
        {
            StopClip();
            if (!active || !rinks.ContainsValue(rink) || !rink.Clips.Exists(c => c.Item3 == digest)) return;
            playingRink = rink;
            playingDigest = digest;
            clipStarted = Rink.LocalMs();
            var video = clipPlayer = new MediaElement { LoadedBehavior = MediaState.Manual, IsMuted = true };
            clipHost = new ElementHost { Visible = false, Child = video, BackColor = Color.Black, TabStop = false };
            Controls.Add(clipHost);
            Action close = delegate { Post(delegate { if (clipPlayer == video) StopClip(); }); };
            video.MediaEnded += delegate { close(); };
            video.MediaFailed += delegate { close(); };
            video.Source = new Uri(Web.Base + "goal-video?" + digest);
            video.Play();
            Invalidate();
        }

        void UpdateClip(long now)
        {
            if (playingRink != null && (!rinks.ContainsValue(playingRink) || playingRink.Area.IsEmpty
                || !playingRink.Clips.Exists(c => c.Item3 == playingDigest) || now - clipStarted > 30000))
                StopClip();
            foreach (var rink in rinks.Values)
            {
                if (clipHost != null && automatic) break;
                string digest = rink.NextClip(now, automatic && ClientRectangle.IntersectsWith(rink.Area));
                if (digest != null) PlayClip(rink, digest);
            }
        }

        int ClipHeight(Rink rink, int width, int ice)
        {
            if (rink.Clips.Count == 0) return 0;
            return Ui.S(42) + (playingRink == rink && width == ice ? Math.Min(width, Ui.S(360)) * 9 / 16 : 0);
        }

        void DrawClips(Graphics g, Rink rink, Rectangle area, int ice)
        {
            if (rink.Clips.Count == 0) return;
            var latest = rink.Clips[rink.Clips.Count - 1];
            int y = area.Bottom + Ui.S(5);
            int right = area.Right;
            if (playingRink == rink && clipHost != null)
            {
                bool side = area.Width > ice;
                int width = Math.Min(Ui.S(360), side ? area.Width - ice - Ui.S(28) : area.Width);
                int height = width * 9 / 16;
                if (!side) y = area.Y + Ui.S(42) + ice * 85 / 200;
                var target = new Rectangle(side ? area.X + ice + Ui.S(28) : area.X + (area.Width - width) / 2,
                    side ? area.Y + Ui.S(34) : y, width, height);
                clipHost.Bounds = target;
                clipHost.Visible = ClientRectangle.IntersectsWith(target);
                if (!side) { y += height + Ui.S(4); right = target.Right; }
                right -= SmallButton(g, "Close replay", right, y, StopClip) + Ui.S(10);
            }
            else
                right -= SmallButton(g, "Replay " + latest.Item2, right, y, delegate { PlayClip(rink, latest.Item3); }) + Ui.S(10);
            SmallButton(g, automatic ? "Auto-play on" : "Auto-play off", right, y, delegate
            {
                automatic = !automatic;
                if (!automatic) StopClip();
                Invalidate();
            });
        }
    }
}
