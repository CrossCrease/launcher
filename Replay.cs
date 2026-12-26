using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CrossCrease
{
    // A finished game's saved live rink, as crosscrease.com keeps it: every frame of the puck and the
    // players (about ten a second), the goals, the periods and the team stats. Times are milliseconds
    // on the server's clock. The format is described in the website's replay.py.
    sealed class ReplayData
    {
        const int MaxInflated = 64 << 20;

        public long Start, End;
        public readonly List<long[]> Puck = new List<long[]>();   // ms, x, z, clock (-1 unknown)
        public readonly List<Tuple<long, int[], int[]>> Skaters = new List<Tuple<long, int[], int[]>>();
        public readonly Dictionary<Tuple<int, int>, Tuple<int, string>> Credits = new Dictionary<Tuple<int, int>, Tuple<int, string>>();
        public readonly Dictionary<Tuple<int, int>, string> Videos = new Dictionary<Tuple<int, int>, string>();
        public readonly List<object[]> Goals = new List<object[]>();                  // ms, period, clock, net
        public readonly List<Tuple<long, int, string>> Periods = new List<Tuple<long, int, string>>(); // ms, period, home defends
        public readonly List<Tuple<long, Dictionary<string, int[]>>> Stats = new List<Tuple<long, Dictionary<string, int[]>>>();

        byte[] bytes;
        int pos;

        // Reads a downloaded replay; throws InvalidDataException when it is not one.
        public static ReplayData Read(byte[] compressed)
        {
            var data = new ReplayData { bytes = Inflate(compressed) };
            try { data.Parse(); }
            catch (InvalidDataException) { throw; }
            catch (Exception ex) { throw new InvalidDataException("The replay is damaged.", ex); }
            data.bytes = null;
            return data;
        }

        static byte[] Inflate(byte[] compressed)
        {
            if (compressed == null || compressed.Length < 6) throw new InvalidDataException("The replay is empty.");
            using (var source = new MemoryStream(compressed, 2, compressed.Length - 2)) // zlib: two bytes before the deflate data
            using (var inflater = new DeflateStream(source, CompressionMode.Decompress))
            using (var target = new MemoryStream())
            {
                var part = new byte[65536];
                int n;
                while ((n = inflater.Read(part, 0, part.Length)) > 0)
                {
                    target.Write(part, 0, n);
                    if (target.Length > MaxInflated) throw new InvalidDataException("The replay is too large.");
                }
                return target.ToArray();
            }
        }

        long Varint()
        {
            long value = 0;
            for (int shift = 0; shift < 63; shift += 7)
            {
                byte b = bytes[pos++];
                value |= (long)(b & 0x7F) << shift;
                if (b < 0x80) return value;
            }
            throw new InvalidDataException("The replay is damaged.");
        }

        long Zigzag() { long v = Varint(); return (v & 1) == 0 ? v >> 1 : -((v + 1) >> 1); }

        void Parse()
        {
            if (bytes.Length < 5 || Encoding.ASCII.GetString(bytes, 0, 4) != "CCR1") throw new InvalidDataException("Not a replay.");
            pos = 4;
            int size = (int)Varint();
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };
            var head = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes, pos, size));
            pos += size;
            Start = (long)(Web.Num(head, "start") ?? 0);
            End = (long)(Web.Num(head, "end") ?? Start);

            foreach (var v in Frames(false)) Puck.Add(new[] { v.Item1, v.Item3[0], v.Item3[1], v.Item3[2] - 1 });
            foreach (var v in Frames(true))
            {
                var all = Array.ConvertAll(v.Item3, n => (int)n);
                var home = new int[v.Item2 * 2];
                var away = new int[all.Length - home.Length];
                Array.Copy(all, home, home.Length);
                Array.Copy(all, home.Length, away, 0, away.Length);
                Skaters.Add(Tuple.Create(v.Item1, home, away));
            }
            if (Puck.Count > 0) End = Math.Max(End, Puck[Puck.Count - 1][0]);

            foreach (var item in Web.Arr(head, "periods"))
            {
                var p = Web.Arr(item);
                if (p.Count == 3) Periods.Add(Tuple.Create(Start + Convert.ToInt64(p[0]), Convert.ToInt32(p[1]), p[2] as string ?? ""));
            }
            foreach (var item in Web.Arr(head, "videos"))
            {
                var row = Web.Arr(item);
                if (row.Count != 3 || !(row[2] is string)) continue;
                string digest = (string)row[2];
                if (digest.Length == 64 && System.Text.RegularExpressions.Regex.IsMatch(digest, "^[a-f0-9]+$"))
                    Videos[Tuple.Create(Convert.ToInt32(row[0]), Convert.ToInt32(row[1]))] = digest;
            }
            foreach (var item in Web.Arr(head, "credits"))
            {
                var row = Web.Arr(item);
                if (row.Count != 5) continue;
                var when = Tuple.Create(Convert.ToInt32(row[0]), Convert.ToInt32(row[1]));
                string player = "#" + row[3] + (row[4] == null ? "" : " " + row[4]);
                Credits[when] = Tuple.Create(Convert.ToInt32(row[2]), player);
            }
            foreach (var item in Web.Arr(head, "goals"))
            {
                var a = Web.Arr(item);
                if (a.Count == 4) Goals.Add(new object[] { Start + Convert.ToInt64(a[0]), Convert.ToInt32(a[1]), Convert.ToInt32(a[2]), a[3] as string });
            }
            // The file keeps only the values that changed; here each entry holds all of them.
            var values = new Dictionary<string, int[]>();
            foreach (var item in Web.Arr(head, "stats"))
            {
                var a = Web.Arr(item);
                var changed = a.Count == 2 ? a[1] as Dictionary<string, object> : null;
                if (changed == null) continue;
                values = new Dictionary<string, int[]>(values);
                Merge(values, changed, null);
                Stats.Add(Tuple.Create(Start + Convert.ToInt64(a[0]), values));
            }
        }

        // Adds the [home, away] pairs of "more" to the values (not the ones already in "except").
        public static void Merge(Dictionary<string, int[]> values, Dictionary<string, object> more, Dictionary<string, int[]> except)
        {
            foreach (var pair in more)
            {
                var v = Web.Arr(pair.Value);
                if (v.Count == 2 && (except == null || !except.ContainsKey(pair.Key))) values[pair.Key] = new[] { Convert.ToInt32(v[0]), Convert.ToInt32(v[1]) };
            }
        }

        // One list of frames: time, number of home players, values. Each value is stored as the difference
        // from where it was heading (the previous move repeated).
        IEnumerable<Tuple<long, int, long[]>> Frames(bool players)
        {
            long ms = Start;
            long[] a = null, b = null; // the last frame and the one before it
            int shape = -1;
            for (long n = Varint(); n > 0; n--)
            {
                ms += Varint();
                int count = 3, home = 0;
                if (players)
                {
                    int now = bytes[pos++];
                    if (now != shape) a = b = null;
                    shape = now;
                    home = now & 15;
                    count = 2 * (home + (now >> 4));
                }
                var values = new long[count];
                for (int i = 0; i < count; i++) values[i] = Zigzag() + (a == null ? 0 : b == null ? a[i] : 2 * a[i] - b[i]);
                b = a;
                a = values;
                yield return Tuple.Create(ms, home, values);
            }
        }

        // The period at a moment, and the end the home team defends in it.
        public Tuple<long, int, string> PeriodAt(long at)
        {
            var found = Periods.Count > 0 ? Periods[0] : Tuple.Create(Start, 0, "");
            foreach (var p in Periods) if (p.Item1 <= at) found = p;
            return found;
        }
    }

    // Playing a replay: the rink shows the game at PlayAt instead of following the live game.
    sealed partial class Rink
    {
        ReplayData replay;
        Dictionary<string, object> finalStats; // the game's saved final values
        public bool Playback;
        public long PlayAt;
        public string Note = "Loading the replay...";

        public void Show(ReplayData data, Dictionary<string, object> final)
        {
            replay = data;
            finalStats = final;
            PlayAt = data.Start;
            puck.Clear(); puck.AddRange(data.Puck);
            skaters.Clear(); skaters.AddRange(data.Skaters);
            goals.Clear(); goals.AddRange(data.Goals);
        }

        // The period and team stats as they were at this moment.
        void SetMoment(long at)
        {
            if (replay == null) return;
            var p = replay.PeriodAt(at);
            period = p.Item2;
            homeDefends = p.Item3;
            var stats = replay.Stats;
            var values = stats.Count > 0 ? stats[0].Item2 : new Dictionary<string, int[]>();
            foreach (var entry in stats) { if (entry.Item1 > at) break; values = entry.Item2; }
            if (at >= replay.End && finalStats != null)
            {
                // Stats this game's runtime did not send while playing: their final values at the end.
                var recorded = stats.Count > 0 ? stats[stats.Count - 1].Item2 : null;
                values = new Dictionary<string, int[]>(values);
                ReplayData.Merge(values, finalStats, recorded);
            }
            teamStats = values;
            int[] s;
            Score = values.TryGetValue("score", out s) ? s : null;
        }
    }

    // The open replay on the Online page: its rink and, under it, play/pause, speed, a position bar and
    // a button per goal.
    sealed class ReplayPlayer
    {
        static readonly int[] Speeds = { 1, 2, 4, 8 };
        const int GoalLead = 6000; // a goal button starts this long before the goal

        public readonly string Key;
        public readonly Rink Rink = new Rink { Playback = true };
        public Rectangle Area, Track;  // where it was drawn (empty: not on the page now), and its position bar
        public bool Dragging;
        ReplayData data;
        double position;               // ms since the start
        int speed = 1;
        bool playing;

        public ReplayPlayer(string key) { Key = key; }

        double Length { get { return data == null ? 0 : data.End - data.Start; } }
        public bool Running { get { return playing && data != null; } }

        public void Start(ReplayData loaded, Dictionary<string, object> final)
        {
            data = loaded;
            Rink.Show(loaded, final);
            playing = true;
        }

        public void Fail() { Rink.Note = "The replay could not be loaded."; }

        public void Advance(long ms)
        {
            if (!Running || Dragging) return;
            position += ms * speed;
            if (position >= Length) { position = Length; playing = false; }
        }

        public void SeekTo(int x)
        {
            if (data == null || Track.Width <= 0) return;
            position = Length * Math.Max(0, Math.Min(1, (x - Track.X) / (double)Track.Width));
        }

        void Toggle()
        {
            if (!playing && position >= Length) position = 0;
            playing = !playing;
        }

        static string Time(double ms) { int s = (int)(ms / 1000); return s / 60 + ":" + (s % 60).ToString("00"); }

        static int ButtonWidth(Graphics g, string text) { return Canvas.Measure(g, text, Ui.Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)) + Ui.S(28); }

        // The goal buttons, in rows as wide as the rink: text, place (from the first row's corner), time.
        List<Tuple<string, Point, long, string>> GoalButtons(Graphics g, int width, string home, string away)
        {
            var list = new List<Tuple<string, Point, long, string>>();
            if (data == null) return list;
            int x = 0, y = 0;
            foreach (var goal in data.Goals)
            {
                long ms = (long)goal[0];
                string defends = data.PeriodAt(ms).Item3, net = goal[3] as string;
                string team = defends.Length == 0 || net == null ? "" : " · " + (net == defends ? away : home);
                Tuple<int, string> credit;
                if (data.Credits.TryGetValue(Tuple.Create((int)goal[1], (int)goal[2]), out credit))
                    team = " - " + (credit.Item1 == 0 ? home : away) + " " + credit.Item2;
                string text = Canvas.Period((int)goal[1]) + " " + Canvas.GameClock((int)goal[2]) + team;
                string digest;
                data.Videos.TryGetValue(Tuple.Create((int)goal[1], (int)goal[2]), out digest);
                foreach (string clip in digest == null ? new string[] { null } : new[] { null, digest })
                {
                    string caption = clip == null ? text : "Video " + Canvas.Period((int)goal[1]) + " " + Canvas.GameClock((int)goal[2]);
                    int w = ButtonWidth(g, caption);
                    if (x > 0 && x + w > width) { x = 0; y += Ui.S(40); }
                    list.Add(Tuple.Create(caption, new Point(x, y), ms, clip));
                    x += w + Ui.S(8);
                }
            }
            return list;
        }

        public int Height(Graphics g, int width, string home, string away)
        {
            int rinkWidth, height = Rink.Size(width, out rinkWidth) + Ui.S(8) + Ui.S(32);
            var buttons = GoalButtons(g, rinkWidth, home, away);
            if (buttons.Count > 0) height += Ui.S(8) + buttons[buttons.Count - 1].Item2.Y + Ui.S(32);
            return height + Ui.S(18);
        }

        public void Draw(Canvas page, Graphics g, Rectangle area, string home, string away, Action changed)
        {
            Area = area;
            int rinkWidth, y = area.Y + Rink.Size(area.Width, out rinkWidth) + Ui.S(8), h = Ui.S(32);
            if (data != null) Rink.PlayAt = data.Start + (long)position;
            Rink.Draw(g, area, rinkWidth, home, away);
            Track = Rectangle.Empty;
            if (data == null) return;

            // Play, speed, the position bar and the time.
            string play = playing ? "Pause" : position >= Length ? "Replay" : "Play", rate = speed + "×";
            int x = area.X, slot = Math.Max(ButtonWidth(g, "Replay"), ButtonWidth(g, "Pause"));
            page.SmallButton(g, play, x + ButtonWidth(g, play), y, delegate { Toggle(); changed(); }, true);
            x += slot + Ui.S(8);
            page.SmallButton(g, rate, x + ButtonWidth(g, rate), y, delegate { speed = Speeds[(Array.IndexOf(Speeds, speed) + 1) % Speeds.Length]; changed(); });
            x += ButtonWidth(g, "8×") + Ui.S(18);
            var small = Ui.Font("Segoe UI", 9f);
            string time = Time(position) + " / " + Time(Length);
            int right = area.X + rinkWidth, tw = Canvas.Measure(g, Time(Length) + " / " + Time(Length), small) + Ui.S(4);
            Canvas.Text(g, time, small, new Rectangle(right - tw, y, tw, h), Ui.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            Track = new Rectangle(x, y, Math.Max(Ui.S(40), right - tw - Ui.S(16) - x), h);
            int bar = Ui.S(4), by = y + (h - bar) / 2;
            float done = Length > 0 ? (float)(position / Length) : 0;
            using (var back = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) g.FillRectangle(back, Track.X, by, Track.Width, bar);
            using (var front = new SolidBrush(Ui.Theme)) g.FillRectangle(front, Track.X, by, Track.Width * done, bar);
            using (var mark = new SolidBrush(Color.FromArgb(235, 90, 90))) // the goals
                foreach (var goal in data.Goals)
                    if (Length > 0) g.FillRectangle(mark, Track.X + (float)(((long)goal[0] - data.Start) / Length * Track.Width) - Ui.F(1), by - Ui.S(3), Ui.F(2), bar + Ui.S(6));
            float knob = Ui.F(7);
            using (var white = new SolidBrush(Ui.Text)) g.FillEllipse(white, Track.X + Track.Width * done - knob, y + h / 2f - knob, knob * 2, knob * 2);
            page.Hit(Track, delegate { }); // the hand pointer; the page moves the position while the button is down

            y += h + Ui.S(8);
            foreach (var b in GoalButtons(g, rinkWidth, home, away))
            {
                long at = b.Item3;
                page.SmallButton(g, b.Item1, area.X + b.Item2.X + ButtonWidth(g, b.Item1), y + b.Item2.Y,
                    delegate
                    {
                        if (b.Item4 != null)
                        {
                            position = Math.Min(Length, at - data.Start + 1);
                            playing = false;
                            changed();
                            GoalVideo.Show(page, b.Item4);
                            return;
                        }
                        position = Math.Max(0, at - data.Start - GoalLead);
                        playing = true;
                        changed();
                    });
            }
        }
    }
}
