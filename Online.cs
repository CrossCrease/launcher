using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // The Online page: what is happening on the CrossCrease game servers right now, from the same
    // answers as crosscrease.com's Matches page: each server's state, the games being played (with
    // the live rink where the game sends positions), the players looking for a game, and the latest
    // results.
    sealed class OnlinePage : Control
    {
        readonly PageBand band = new PageBand { Dock = DockStyle.Top, Title = "Online", Label = "Live from the CrossCrease servers" };
        readonly OnlineView view = new OnlineView { Dock = DockStyle.Fill };
        public event EventHandler<StatsEventArgs> WatchStats;

        public OnlinePage()
        {
            Controls.Add(view);
            Controls.Add(band);
            band.Chips.Add(new KeyValuePair<string, string>("", "All games"));
            band.Chosen = "";
            band.ChipChosen += delegate(object s, ChipEventArgs e) { band.Chosen = e.Key; band.Invalidate(); view.Filter = e.Key; view.ScrollToTop(); };
            view.GamesSeen += delegate
            {
                // A chip per game server the website knows.
                band.Chips.RemoveRange(1, band.Chips.Count - 1);
                foreach (var game in view.GameIds) band.Chips.Add(new KeyValuePair<string, string>(game, Games.Name(game)));
                band.Invalidate();
            };
            view.PlayerClicked += delegate(object s, StatsEventArgs e) { if (WatchStats != null) WatchStats(this, e); };
        }

        public bool Active { set { view.Active = value; if (value) band.Invalidate(); } }

        // Opens on one game (from the library's spotlight).
        public void ShowGame(string game) { band.Chosen = game ?? ""; view.Filter = game ?? ""; view.ScrollToTop(); band.Invalidate(); }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Ui.Background); }
    }

    sealed partial class OnlineView : Canvas
    {
        readonly HashSet<string> openResults = new HashSet<string>(); // finished games whose saved stats are open
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 10000 };   // the website keeps answers 10 s
        readonly System.Windows.Forms.Timer livePoll = new System.Windows.Forms.Timer { Interval = 500 }; // open rinks, like the website
        readonly System.Windows.Forms.Timer frame = new System.Windows.Forms.Timer { Interval = 33 };     // rink playback
        Dictionary<string, object> stats, matches;
        string error;
        bool loading, active;
        int generation;
        public string Filter = "";
        public readonly List<string> GameIds = new List<string>();
        public event EventHandler GamesSeen;
        public event EventHandler<StatsEventArgs> PlayerClicked;
        readonly Dictionary<string, Rink> rinks = new Dictionary<string, Rink>(); // "game:match" -> open rink
        bool liveBusy;
        ReplayPlayer replay; // the open replay of a finished game (one at a time)
        long lastFrame;
        // The red dot on "Watch live rink" pulses while the page is on screen.
        readonly System.Windows.Forms.Timer pulse = new System.Windows.Forms.Timer { Interval = 50 };

        public OnlineView()
        {
            poll.Tick += delegate { Load(); };
            livePoll.Tick += delegate { PollRinks(); };
            pulse.Tick += delegate
            {
                if (Scrolling) return;
                RecordingPulse = (float)((Environment.TickCount % 1600) / 1600.0);
                foreach (var r in RecordingAreas) Invalidate(Rectangle.Inflate(r, 2, 2));
            };
            frame.Tick += delegate
            {
                long now = Rink.LocalMs(), step = lastFrame > 0 ? Math.Max(0, Math.Min(1000, now - lastFrame)) : 0;
                lastFrame = now;
                bool moving = replay != null && replay.Running && !replay.Area.IsEmpty;
                if (moving) replay.Advance(step);
                UpdateClip(now);
                if (Scrolling) return;
                foreach (var rink in rinks.Values) if (!rink.Area.IsEmpty) Invalidate(rink.Area);
                if (moving) { Invalidate(replay.Area); if (!replay.Running) RunTimers(); }
            };
        }

        public bool Active
        {
            set
            {
                active = value;
                if (value) { Load(); poll.Start(); pulse.Start(); }
                else { poll.Stop(); pulse.Stop(); StopClip(); }
                RunTimers();
            }
        }

        void Load()
        {
            if (loading) return;
            loading = true;
            int gen = ++generation;
            var worker = new Thread(delegate()
            {
                string e1, e2;
                var s = Web.Get("stats", out e1);
                var m = Web.Get("matches?page=0", out e2);
                Post(delegate
                {
                    loading = false;
                    if (gen != generation) return;
                    if (s != null) stats = s;
                    if (m != null) matches = m;
                    error = e1 ?? e2;
                    var seen = new List<string>();
                    foreach (var server in Web.Items(stats, "servers")) seen.Add(Web.Str(server, "game"));
                    seen = Games.Sorted(seen);
                    if (string.Join(",", seen) != string.Join(",", GameIds))
                    {
                        GameIds.Clear();
                        GameIds.AddRange(seen);
                        if (GamesSeen != null) GamesSeen(this, EventArgs.Empty);
                    }
                    // A rink whose game ended closes.
                    var liveKeys = new HashSet<string>();
                    foreach (var g in Web.Items(matches, "games"))
                        foreach (var l in Web.Items(g, "live")) liveKeys.Add(Web.Str(g, "game") + ":" + Web.Str(l, "id"));
                    foreach (var key in new List<string>(rinks.Keys)) if (!liveKeys.Contains(key)) rinks.Remove(key);
                    RunTimers();
                    Invalidate();
                });
            }) { IsBackground = true };
            worker.Start();
        }

        void Post(MethodInvoker work)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(work); }
            catch (InvalidOperationException) { }
        }

        // ----- live rinks -------------------------------------------------------------------------

        void ToggleRink(string game, string match)
        {
            string key = game + ":" + match;
            if (rinks.ContainsKey(key)) rinks.Remove(key);
            else
            {
                if (rinks.Count >= 4) return; // the website answers for at most four at a time
                rinks[key] = new Rink { Game = game, Match = match };
            }
            RunTimers();
            if (rinks.Count > 0 && active) PollRinks();
            Invalidate();
        }

        // Live rinks are asked for and drawn, and a playing replay moves, only while the page is shown.
        void RunTimers()
        {
            livePoll.Enabled = active && rinks.Count > 0;
            bool run = active && (rinks.Count > 0 || replay != null && replay.Running);
            if (run && !frame.Enabled) lastFrame = 0;
            frame.Enabled = run;
        }

        // ----- replays ----------------------------------------------------------------------------

        void ToggleReplay(string game, string match, Dictionary<string, object> finalStats)
        {
            string key = game + ":" + match;
            bool close = replay != null && replay.Key == key;
            replay = null;
            if (!close)
            {
                var opened = replay = new ReplayPlayer(key);
                new Thread(delegate()
                {
                    ReplayData data = null;
                    try
                    {
                        var got = Web.GetBytes("replay?game=" + Web.Escape(game) + "&match=" + Web.Escape(match), 16 << 20);
                        if (got != null) data = ReplayData.Read(got);
                    }
                    catch (InvalidDataException) { }
                    Post(delegate
                    {
                        if (replay != opened) return;
                        if (data != null && data.Puck.Count > 0) opened.Start(data, finalStats); else opened.Fail();
                        RunTimers();
                        Invalidate();
                    });
                }) { IsBackground = true }.Start();
            }
            RunTimers();
            Invalidate();
        }

        // Dragging the replay's position bar.
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || replay == null || replay.Area.IsEmpty || !replay.Track.Contains(e.Location)) return;
            replay.Dragging = true;
            replay.SeekTo(e.X);
            Invalidate(replay.Area);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (replay == null || !replay.Dragging) { base.OnMouseMove(e); return; }
            replay.SeekTo(e.X);
            Invalidate(replay.Area);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (replay != null && replay.Dragging) { replay.Dragging = false; return; }
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (replay != null && !Capture) replay.Dragging = false;
        }

        void PollRinks()
        {
            if (liveBusy || rinks.Count == 0) return;
            liveBusy = true;
            // One request per game, naming its open matches, with the oldest "since" among them.
            var byGame = new Dictionary<string, List<Rink>>();
            foreach (var rink in rinks.Values)
            {
                if (!byGame.ContainsKey(rink.Game)) byGame[rink.Game] = new List<Rink>();
                byGame[rink.Game].Add(rink);
            }
            var worker = new Thread(delegate()
            {
                var answers = new List<Tuple<List<Rink>, Dictionary<string, object>, long>>();
                foreach (var pair in byGame)
                {
                    long since = long.MaxValue;
                    string path = "live?game=" + Web.Escape(pair.Key);
                    foreach (var rink in pair.Value) { path += "&match=" + Web.Escape(rink.Match); since = Math.Min(since, rink.Since); }
                    if (since > 0 && since != long.MaxValue) path += "&since=" + since;
                    string ignored;
                    var answer = Web.Get(path, out ignored);
                    answers.Add(Tuple.Create(pair.Value, answer, Rink.LocalMs()));
                }
                Post(delegate
                {
                    liveBusy = false;
                    foreach (var a in answers)
                    {
                        if (a.Item2 == null) continue;
                        var found = Web.Obj(a.Item2, "matches");
                        long now = Web.Num(a.Item2, "now").HasValue ? (long)Web.Num(a.Item2, "now").Value : 0;
                        foreach (var rink in a.Item1)
                            if (rinks.ContainsValue(rink)) rink.Take(found != null ? Web.Obj(found, rink.Match) : null, now, a.Item3);
                    }
                });
            }) { IsBackground = true };
            worker.Start();
        }

        // ----- drawing ----------------------------------------------------------------------------

        protected override int PaintContent(Graphics g, int y)
        {
            int pad = Ui.S(32), x = pad, w = Width - pad * 2;
            y += Ui.S(22);
            foreach (var rink in rinks.Values) rink.Area = Rectangle.Empty;
            if (replay != null) replay.Area = Rectangle.Empty;
            if (stats == null && matches == null)
            {
                Text(g, error ?? "Loading...", Font, new Rectangle(x, y, w, Ui.S(24)), error != null ? Ui.Amber : Ui.Muted);
                return y + Ui.S(24);
            }
            if (error != null) { Text(g, error, Font, new Rectangle(x, y, w, Ui.S(24)), Ui.Amber); y += Ui.S(32); }

            // Servers: one tile each.
            var servers = Games.Sorted(Web.Items(stats, "servers")).FindAll(s => Filter == "" || Web.Str(s, "game") == Filter);
            if (servers.Count > 0)
            {
                int gap = Ui.S(12), tw = Math.Max(Ui.S(220), (w - gap * (servers.Count - 1)) / servers.Count), th = Ui.S(76);
                int tx = x;
                foreach (var server in servers)
                {
                    if (tx + tw > x + w + 1) { tx = x; y += th + gap; }
                    DrawServer(g, server, new Rectangle(tx, y, tw, th));
                    tx += tw + gap;
                }
                y += th + Ui.S(30);
            }

            // Playing now.
            var live = new List<Tuple<string, Dictionary<string, object>>>();
            var searching = new List<Tuple<string, Dictionary<string, object>>>();
            foreach (var game in Games.Sorted(Web.Items(matches, "games")))
            {
                string id = Web.Str(game, "game");
                if (Filter != "" && id != Filter) continue;
                foreach (var l in Web.Items(game, "live")) live.Add(Tuple.Create(id, l));
                foreach (var s in Web.Items(game, "searching")) searching.Add(Tuple.Create(id, s));
            }
            y = Heading(g, x, y, "Playing now", live.Count.ToString());
            if (live.Count == 0) { y = Empty(g, x, y, w, "Nobody is playing an online game right now."); }
            foreach (var l in live) y = DrawLive(g, l.Item1, l.Item2, new Rectangle(x, y, w, 0)) + Ui.S(10);
            y += Ui.S(20);

            // Looking for a game: the open lobbies.
            int waitingPlayers = 0;
            foreach (var s in searching) waitingPlayers += Web.Arr(s.Item2, "players").Count;
            y = Heading(g, x, y, "Looking for a game", waitingPlayers.ToString());
            if (searching.Count == 0) y = Empty(g, x, y, w, "Nobody is searching for a game. Start one and others will see you here.");
            foreach (var s in searching) y = DrawSearching(g, s.Item1, s.Item2, new Rectangle(x, y, w, Ui.S(56))) + Ui.S(8);
            y += Ui.S(22);

            // Latest results.
            var results = Web.Items(matches, "results").FindAll(r => Filter == "" || Web.Str(r, "game") == Filter);
            y = Heading(g, x, y, "Latest results", "");
            if (results.Count == 0) y = Empty(g, x, y, w, "No results yet.");
            int shown = 0;
            foreach (var r in results)
            {
                if (++shown > 25) break;
                y = DrawResult(g, r, new Rectangle(x, y, w, Ui.S(58))) + Ui.S(6);
            }
            var small = Ui.Font("Segoe UI", 9f);
            {
                y += Ui.S(10);
                var link = new Rectangle(x, y, Measure(g, "Every match on crosscrease.com â†’", small), Ui.FontHeight(small));
                Text(g, "Every match on crosscrease.com â†’", small, link, Hot(link) ? Ui.Text : Ui.Muted);
                Hit(link, delegate { Open(Web.Site + "/matches/"); });
                y += Ui.FontHeight(small);
            }
            return y;
        }

        static void Open(string url) { try { Process.Start(url); } catch { } }

        int Empty(Graphics g, int x, int y, int w, string text)
        {
            Text(g, text, Font, new Rectangle(x, y, w, Ui.S(22)), Ui.Muted);
            return y + Ui.S(30);
        }

        void DrawServer(Graphics g, Dictionary<string, object> s, Rectangle r)
        {
            string game = Web.Str(s, "game");
            Card(g, r, false);
            // The game's colour as a strip on the left.
            using (var path = Ui.Rounded(new Rectangle(r.X, r.Y, Ui.S(4), r.Height), Ui.F(2)))
            using (var brush = new SolidBrush(Games.Color(game)))
                g.FillPath(brush, path);
            bool up = Web.Bool(s, "online");
            var title = Ui.Font("Segoe UI", 12f, FontStyle.Bold);
            var small = Ui.Font("Segoe UI", 9f);
            {
                int tx = r.X + Ui.S(18);
                Text(g, Games.Name(game), title, new Rectangle(tx, r.Y + Ui.S(12), r.Width - Ui.S(130), Ui.FontHeight(title)), Ui.Text);
                int dot = Ui.S(8);
                var status = up ? "Online" : "Offline";
                int sw = Measure(g, status, small);
                int sx = r.Right - Ui.S(16) - sw;
                using (var brush = new SolidBrush(up ? Ui.Green : Ui.Grey))
                    g.FillEllipse(brush, sx - dot - Ui.S(6), r.Y + Ui.S(12) + (Ui.FontHeight(small) - dot) / 2 + Ui.S(3), dot, dot);
                Text(g, status, small, new Rectangle(sx, r.Y + Ui.S(15), sw + 2, Ui.FontHeight(small)), up ? Ui.Text : Ui.Muted);
                int players = Web.Int(s, "playersOnline"), games = Web.Int(s, "activeGames");
                string line = up ? players + (players == 1 ? " player" : " players") + " online Â· " + games + (games == 1 ? " game" : " games") + " on"
                                 : "Not reachable right now";
                Text(g, line, small, new Rectangle(tx, r.Y + Ui.S(44), r.Width - Ui.S(36), Ui.FontHeight(small)), Ui.Muted);
            }
        }

        static string SideName(Dictionary<string, object> side, string fallback)
        {
            string team = Web.Str(side, "team");
            return team.Length > 0 ? team : fallback;
        }

        static string Players(Dictionary<string, object> side)
        {
            var names = new List<string>();
            foreach (var p in Web.Arr(side, "players")) if (p is string) names.Add((string)p);
            return string.Join(", ", names);
        }

        // Clicks on a player name open their stats: the first player of a side.
        void PlayersHit(Rectangle r, string game, Dictionary<string, object> side)
        {
            var list = Web.Arr(side, "players");
            if (list.Count > 0 && list[0] is string)
            {
                string name = (string)list[0];
                Hit(r, delegate { if (PlayerClicked != null) PlayerClicked(this, new StatsEventArgs { Game = game, Name = name }); });
            }
        }

        int DrawLive(Graphics g, string game, Dictionary<string, object> m, Rectangle area)
        {
            string id = Web.Str(m, "id"), key = game + ":" + id;
            Rink rink;
            rinks.TryGetValue(key, out rink);
            var sides = Web.Items(m, "sides");
            var home = sides.Count > 0 ? sides[0] : null;
            var away = sides.Count > 1 ? sides[1] : null;
            int head = Ui.S(70);
            int rinkHeight = 0, rinkWidth = 0;
            if (rink != null) rinkHeight = Rink.Size(area.Width - Ui.S(36), out rinkWidth);
            var r = new Rectangle(area.X, area.Y, area.Width, head + (rink != null ? rinkHeight + Ui.S(18) + ClipHeight(rink, area.Width - Ui.S(36), rinkWidth) : 0));
            Card(g, r, false);
            var bold = Ui.Font("Segoe UI Semibold", 11f, FontStyle.Bold);
            var small = Ui.Font("Segoe UI", 9f);
            var score = Ui.Font("Segoe UI", 16f, FontStyle.Bold);
            {
                int x = r.X + Ui.S(18), top = r.Y + Ui.S(14);
                int tagW = GameTag(g, game, x, top);
                string mode = Web.Str(m, "mode");
                bool starting = Web.Str(m, "state") == "starting";
                string when = starting ? "Starting" : "Playing Â· " + Web.Minutes(Web.Time(m, "startedAt"));
                Text(g, mode + "  Â·  " + when, small, new Rectangle(x + tagW + Ui.S(10), top + Ui.S(2), Ui.S(320), Ui.FontHeight(small)), Ui.Muted);
                // Live dot, unless the rink button carries it.
                if (!Web.Bool(m, "rink") || rink != null)
                using (var brush = new SolidBrush(starting ? Ui.Amber : Color.FromArgb(235, 80, 80)))
                    g.FillEllipse(brush, x + tagW + Ui.S(10) + Measure(g, mode + "  Â·  " + when, small) + Ui.S(8), top + Ui.S(7), Ui.S(7), Ui.S(7));

                // Home vs Away on one line under it.
                int ly = top + Ui.S(26);
                int colW = (r.Width - Ui.S(36) - Ui.S(200)) / 2;
                string homeName = SideName(home, "Home"), awayName = SideName(away, "Away");
                string homePlayers = Players(home), awayPlayers = Players(away);
                var hr = new Rectangle(x, ly, colW, Ui.FontHeight(bold));
                Text(g, homeName + (homePlayers.Length > 0 && homePlayers != homeName ? "  " : ""), bold, hr, Ui.Text);
                int hn = Measure(g, homeName + "  ", bold);
                var hpr = new Rectangle(x + hn, ly + Ui.S(2), Math.Max(0, colW - hn), Ui.FontHeight(small));
                if (homePlayers != homeName) { Text(g, homePlayers, small, hpr, Hot(hpr) ? Ui.Text : Ui.Muted); PlayersHit(hpr, game, home); }
                string vs = (Web.Has(home, "score") ? Web.Int(home, "score").ToString() : "â€“") + "  :  " + (Web.Has(away, "score") ? Web.Int(away, "score").ToString() : "â€“");
                if (rink != null && rink.Score != null) vs = rink.Score[0] + "  :  " + rink.Score[1];
                int vw = Measure(g, vs, score);
                int vx = x + colW + Ui.S(10);
                Text(g, vs, score, new Rectangle(vx, ly - Ui.S(6), vw + 2, Ui.FontHeight(score)), Ui.Text);
                int ax = vx + vw + Ui.S(14);
                var ar = new Rectangle(ax, ly, colW, Ui.FontHeight(bold));
                Text(g, awayName, bold, ar, Ui.Text);
                int an = Measure(g, awayName + "  ", bold);
                var apr = new Rectangle(ax + an, ly + Ui.S(2), Math.Max(0, r.Right - Ui.S(170) - ax - an), Ui.FontHeight(small));
                if (awayPlayers != awayName) { Text(g, awayPlayers, small, apr, Hot(apr) ? Ui.Text : Ui.Muted); PlayersHit(apr, game, away); }

                if (Web.Bool(m, "rink"))
                    SmallButton(g, rink != null ? "Hide rink" : "Watch live rink", r.Right - Ui.S(16), r.Y + Ui.S(18), delegate { ToggleRink(game, id); }, rink == null, rink == null);
            }
            if (rink != null)
            {
                var rr = new Rectangle(r.X + Ui.S(18), r.Y + head, r.Width - Ui.S(36), rinkHeight);
                rink.Area = rr;
                rink.Draw(g, rr, rinkWidth, SideName(home, "Home"), SideName(away, "Away"), playingRink == rink);
                DrawClips(g, rink, rr, rinkWidth);
            }
            return r.Bottom;
        }

        int DrawSearching(Graphics g, string game, Dictionary<string, object> s, Rectangle r)
        {
            Card(g, r, false);
            var bold = Ui.Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
            var small = Ui.Font("Segoe UI", 9f);
            {
                int x = r.X + Ui.S(18), cy = r.Y + r.Height / 2;
                int tagW = GameTag(g, game, x, cy - Ui.S(10));
                x += tagW + Ui.S(12);
                string mode = Web.Str(s, "mode");
                int mw = Math.Min(Ui.S(220), Measure(g, mode, bold) + 2);
                Text(g, mode, bold, new Rectangle(x, cy - Ui.FontHeight(bold) / 2, mw, Ui.FontHeight(bold)), Ui.Text);
                x += mw + Ui.S(16);
                // Each player as a small chip with their avatar; a click opens their stats.
                foreach (var p in Web.Arr(s, "players"))
                {
                    string name = p as string;
                    if (name == null) continue;
                    int a = Ui.S(22), nw = Measure(g, name, small);
                    var chip = new Rectangle(x, cy - Ui.S(14), a + nw + Ui.S(16), Ui.S(28));
                    if (chip.Right > r.Right - Ui.S(130)) break;
                    using (var path = Ui.Rounded(chip, chip.Height / 2f))
                    using (var brush = new SolidBrush(Color.FromArgb(Hot(chip) ? 40 : 22, 255, 255, 255)))
                        g.FillPath(brush, path);
                    Ui.DrawAvatar(g, new Rectangle(chip.X + Ui.S(3), chip.Y + Ui.S(3), a, a), name, name);
                    Text(g, name, small, new Rectangle(chip.X + a + Ui.S(9), chip.Y, nw + 2, chip.Height), Ui.Text, TextFormatFlags.VerticalCenter);
                    string n = name;
                    Hit(chip, delegate { if (PlayerClicked != null) PlayerClicked(this, new StatsEventArgs { Game = game, Name = n }); });
                    x = chip.Right + Ui.S(8);
                }
                string wait = "Waiting " + Web.Minutes(Web.Time(s, "since"));
                int ww = Measure(g, wait, small);
                Text(g, wait, small, new Rectangle(r.Right - Ui.S(18) - ww, cy - Ui.FontHeight(small) / 2, ww + 2, Ui.FontHeight(small)), Ui.Muted);
            }
            return r.Bottom;
        }

        // A finished game: the teams and players either side of the score, mode and when; a Game stats
        // button opens the stats the game saved (team stats and goals) under it, and Watch replay the game's
        // saved rink, as on crosscrease.com.
        int DrawResult(Graphics g, Dictionary<string, object> m, Rectangle r)
        {
            string game = Web.Str(m, "game");
            var saved = Web.Obj(m, "teamStats");
            bool hasStats = saved != null && (Web.Obj(saved, "values") != null && Web.Obj(saved, "values").Count > 0 || Web.Arr(saved, "goals").Count > 0);
            string key = game + ":" + Web.Str(m, "id");
            bool open = hasStats && openResults.Contains(key);
            var head = r;
            var sides = Web.Items(m, "sides");
            var home = sides.Count > 0 ? sides[0] : null;
            var away = sides.Count > 1 ? sides[1] : null;
            bool hasReplay = Web.Bool(m, "replay"), watching = hasReplay && replay != null && replay.Key == key;
            int replayHeight = watching ? replay.Height(g, r.Width - Ui.S(36), SideName(home, "Home"), SideName(away, "Away")) : 0;
            r = new Rectangle(r.X, r.Y, r.Width, r.Height + replayHeight + (open ? BoxScoreHeight(g, saved) : 0));
            Card(g, r, false, 8);
            string outcome = Web.Str(m, "outcome");
            bool hasScore = Web.Has(home, "score") && Web.Has(away, "score");
            int hs = Web.Int(home, "score"), aws = Web.Int(away, "score");
            bool homeWon = hasScore ? hs > aws : Web.Bool(home, "winner"), awayWon = hasScore ? aws > hs : Web.Bool(away, "winner");
            var bold = Ui.Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
            var regular = Ui.Font("Segoe UI", 10.5f);
            var small = Ui.Font("Segoe UI", 9f);
            var score = Ui.Font("Segoe UI", 13f, FontStyle.Bold);
            {
                int x = r.X + Ui.S(18), cy = head.Y + head.Height / 2;
                int tagW = GameTag(g, game, x, cy - Ui.S(10));
                int left = x + Math.Max(tagW, Ui.S(62)) + Ui.S(14);
                // Room for both buttons on every row, so the scores line up; a narrow page has a short replay button.
                bool narrow = r.Width < Ui.S(860);
                string replayText = narrow ? (watching ? "Hide" : "Replay") : watching ? "Hide replay" : "Watch replay";
                int replayRoom = Measure(g, narrow ? "Replay" : "Watch replay", Ui.Font("Segoe UI Semibold", 9.5f, FontStyle.Bold)) + Ui.S(28) + Ui.S(8);
                int right = r.Right - Ui.S(294) - replayRoom;
                int mid = left + (right - left) / 2;
                string s = hasScore ? hs + " â€“ " + aws : outcome == "forfeit" ? "Forfeit" : "No result";
                int sw = Measure(g, s, score);
                Text(g, s, score, new Rectangle(mid - sw / 2, cy - Ui.FontHeight(score) / 2, sw + 2, Ui.FontHeight(score)), hasScore ? Ui.Text : Ui.Muted);
                // Home on the left of the score (right-aligned), away on the right.
                int colW = mid - sw / 2 - Ui.S(16) - left;
                var hn = new Rectangle(left, r.Y + Ui.S(10), colW, Ui.FontHeight(bold));
                Text(g, SideName(home, "Home"), homeWon ? bold : regular, hn, homeWon ? Ui.Text : Ui.Muted, TextFormatFlags.Right);
                var hp = new Rectangle(left, r.Y + Ui.S(10) + Ui.FontHeight(bold), colW, Ui.FontHeight(small));
                Text(g, Players(home), small, hp, Hot(hp) ? Ui.Text : Ui.Dim, TextFormatFlags.Right);
                PlayersHit(hp, game, home);
                int ax = mid + sw / 2 + Ui.S(16);
                var an = new Rectangle(ax, r.Y + Ui.S(10), right - ax, Ui.FontHeight(bold));
                Text(g, SideName(away, "Away"), awayWon ? bold : regular, an, awayWon ? Ui.Text : Ui.Muted);
                var ap = new Rectangle(ax, r.Y + Ui.S(10) + Ui.FontHeight(bold), right - ax, Ui.FontHeight(small));
                Text(g, Players(away), small, ap, Hot(ap) ? Ui.Text : Ui.Dim);
                PlayersHit(ap, game, away);
                // Mode, extra time and when, on the right.
                string extra = Web.Bool(m, "shootout") ? "SO" : Web.Bool(m, "overtime") ? "OT" : "";
                string when = Web.Ago(Web.Time(m, "endedAt") ?? Web.Time(m, "startedAt"));
                int infoRight = r.Right - Ui.S(16);
                if (hasStats)
                {
                    int bw = SmallButton(g, open ? "Hide stats" : "Game stats", infoRight, head.Y + (head.Height - Ui.S(32)) / 2,
                        delegate { if (!openResults.Remove(key)) openResults.Add(key); Invalidate(); });
                    infoRight -= bw + Ui.S(hasReplay ? 8 : 14);
                }
                if (hasReplay)
                {
                    string id = Web.Str(m, "id");
                    var final = saved != null ? Web.Obj(saved, "values") : null;
                    infoRight -= SmallButton(g, replayText, infoRight, head.Y + (head.Height - Ui.S(32)) / 2, delegate { ToggleReplay(game, id, final); }) + Ui.S(14);
                }
                Text(g, Web.Str(m, "mode"), small, new Rectangle(right + Ui.S(12), r.Y + Ui.S(12), infoRight - right - Ui.S(12), Ui.FontHeight(small)), Ui.Muted, TextFormatFlags.Right);
                Text(g, (extra.Length > 0 ? extra + " Â· " : "") + when, small, new Rectangle(right + Ui.S(12), r.Y + Ui.S(12) + Ui.FontHeight(small) + Ui.S(2), infoRight - right - Ui.S(12), Ui.FontHeight(small)), Ui.Dim, TextFormatFlags.Right);
            }
            if (watching)
                replay.Draw(this, g, new Rectangle(r.X + Ui.S(18), head.Bottom, r.Width - Ui.S(36), replayHeight), SideName(home, "Home"), SideName(away, "Away"),
                    delegate { RunTimers(); Invalidate(); });
            if (open) BoxScore(g, saved, new Rectangle(r.X + Ui.S(18), head.Bottom + replayHeight, r.Width - Ui.S(36), r.Bottom - head.Bottom - replayHeight - Ui.S(14)), SideName(home, "Home"), SideName(away, "Away"));
            return r.Bottom;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { StopClip(); poll.Dispose(); livePoll.Dispose(); frame.Dispose(); pulse.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // One open live rink: the frames the website sent, played back slightly behind real time like
    // the website's Matches page, and drawn from above (positions in decimetres, X across the rink,
    // Z along it; the rink drawn in feet, 200 x 85, as matches.js and share.py draw it).
    sealed partial class Rink
    {
        public string Game, Match;
        public Rectangle Area;
        public long Since;
        readonly List<long[]> puck = new List<long[]>();          // ms, x, z, clock (-1 unknown)
        readonly List<Tuple<long, int[], int[]>> skaters = new List<Tuple<long, int[], int[]>>();
        readonly List<object[]> goals = new List<object[]>();     // ms, period, clock, net
        public int[] Score;
        Dictionary<string, int[]> teamStats = new Dictionary<string, int[]>();
        int period, clock;
        string homeDefends;
        long offset;     // server ms - local ms
        bool synced;
        const long Delay = 1500;

        public static long LocalMs() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

        public void Take(Dictionary<string, object> m, long serverNow, long received)
        {
            if (serverNow > 0)
            {
                long o = serverNow - received;
                offset = synced ? (offset * 7 + o) / 8 : o;
                synced = true;
            }
            if (m == null) { Clips.Clear(); return; }
            period = Web.Int(m, "period");
            clock = Web.Int(m, "clock");
            homeDefends = Web.Str(m, "homeDefends");
            long last = puck.Count > 0 ? puck[puck.Count - 1][0] : 0;
            foreach (var f in Web.Arr(m, "puck"))
            {
                var a = Web.Arr(f);
                if (a.Count < 3) continue;
                long ms = Convert.ToInt64(a[0]);
                if (ms <= last) continue;
                puck.Add(new[] { ms, Convert.ToInt64(a[1]), Convert.ToInt64(a[2]), a.Count > 3 ? Convert.ToInt64(a[3]) : -1 });
                last = ms;
            }
            long lastS = skaters.Count > 0 ? skaters[skaters.Count - 1].Item1 : 0;
            foreach (var f in Web.Arr(m, "skaters"))
            {
                var a = Web.Arr(f);
                if (a.Count != 3) continue;
                long ms = Convert.ToInt64(a[0]);
                if (ms <= lastS) continue;
                skaters.Add(Tuple.Create(ms, Ints(a[1]), Ints(a[2])));
                lastS = ms;
            }
            goals.Clear();
            foreach (var f in Web.Arr(m, "goals")) { var a = Web.Arr(f); if (a.Count == 4) goals.Add(new object[] { Convert.ToInt64(a[0]), a[1], a[2], a[3] as string }); }
            ReadClips(m);
            var stats = Web.Arr(m, "stats");
            if (stats.Count > 0)
            {
                var latest = Web.Arr(stats[stats.Count - 1]);
                var values = latest.Count == 2 ? latest[1] as Dictionary<string, object> : null;
                if (values != null)
                {
                    teamStats = new Dictionary<string, int[]>();
                    foreach (var pair in values) { var v = Web.Arr(pair.Value); if (v.Count == 2) teamStats[pair.Key] = new[] { Convert.ToInt32(v[0]), Convert.ToInt32(v[1]) }; }
                    int[] s;
                    if (teamStats.TryGetValue("score", out s)) Score = s;
                }
            }
            // Keep about 20 seconds.
            long keep = Math.Max(last, lastS) - 20000;
            puck.RemoveAll(f => f[0] < keep);
            skaters.RemoveAll(f => f.Item1 < keep);
            Since = Math.Max(0, Math.Min(last, lastS));
        }

        static int[] Ints(object value)
        {
            var list = Web.Arr(value);
            var result = new int[list.Count];
            for (int i = 0; i < list.Count; i++) result[i] = Convert.ToInt32(list[i]);
            return result;
        }

        // ----- drawing -----

        static readonly Color Ice = Color.White;
        static readonly Color RedLine = Color.FromArgb(215, 250, 25, 60);
        static readonly Color BlueLine = Color.FromArgb(205, 66, 133, 237);

        // The height a rink takes in a width, with the team stats beside it or, on a narrow page, under it.
        public static int Size(int width, out int rinkWidth)
        {
            rinkWidth = Math.Min(width, Ui.S(720));
            bool beside = width - rinkWidth >= Ui.S(230);
            if (!beside) rinkWidth = width;
            return rinkWidth * 85 / 200 + Ui.S(40) + (beside ? 0 : Ui.S(150));
        }

        public void Draw(Graphics g, Rectangle area, int rinkWidth, string homeName, string awayName, bool showVideo = false)
        {
            long at = Playback ? PlayAt : LocalMs() + offset - Delay;
            if (Playback) SetMoment(at);
            int rinkHeight = rinkWidth * 85 / 200;
            var rink = new Rectangle(area.X, area.Y + Ui.S(34), rinkWidth, rinkHeight);
            float s = rink.Width / 200f;
            Func<float, float, PointF> P = (fx, fy) => new PointF(rink.X + fx * s, rink.Y + fy * s);

            // Top line: score, period and clock.
            int ticks = clock;
            long[] pk = PuckAt(at);
            if (pk != null && pk[3] >= 0) ticks = (int)pk[3];
            string time = PeriodName(period) + " \u00B7 " + (ticks / 30 / 60) + ":" + (ticks / 30 % 60).ToString("00");
            if (Playback) time = replay == null ? "" : (Score != null ? Score[0] + " \u2013 " + Score[1] + "  \u00B7  " : "") + time;
            var bold = Ui.Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
            var small = Ui.Font("Segoe UI", 9f);
            {
                Canvas.Text(g, time, bold, new Rectangle(area.X, area.Y + Ui.S(4), rinkWidth, Ui.FontHeight(bold)), Ui.Text, TextFormatFlags.HorizontalCenter);
                Canvas.Text(g, homeName, small, new Rectangle(area.X, area.Y + Ui.S(7), rinkWidth / 2 - Ui.S(60), Ui.FontHeight(small)), Ui.Muted);
                Canvas.Text(g, awayName, small, new Rectangle(area.X + rinkWidth / 2 + Ui.S(60), area.Y + Ui.S(7), rinkWidth / 2 - Ui.S(60), Ui.FontHeight(small)), Ui.Muted, TextFormatFlags.Right);
            }

            var sk = SkatersAt(at);
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Rounded(new RectangleF(rink.X, rink.Y, rink.Width, rink.Height), 19 * s))
            {
                using (var ice = new SolidBrush(Ice)) g.FillPath(ice, path);
                g.SetClip(path, CombineMode.Intersect);
                float fine = Math.Max(.7f, .22f * s);
                using (var red = new Pen(RedLine, fine))
                using (var faint = new Pen(Color.FromArgb(115, RedLine), fine))
                using (var blue = new Pen(Color.FromArgb(115, BlueLine), fine))
                using (var centre = new Pen(BlueLine, fine))
                using (var redSpot = new SolidBrush(RedLine))
                using (var blueSpot = new SolidBrush(BlueLine))
                using (var crease = new SolidBrush(Color.FromArgb(164, 199, 230)))
                {
                    g.DrawLine(faint, P(100, 0), P(100, 41));
                    g.DrawLine(faint, P(100, 44), P(100, 85));
                    var middle = P(100, 42.5f);
                    g.DrawEllipse(centre, middle.X - 15*s, middle.Y - 15*s, 30*s, 30*s);
                    g.FillEllipse(blueSpot, middle.X - .6f*s, middle.Y - .6f*s, 1.2f*s, 1.2f*s);
                    foreach (int side in new[] { 1, -1 })
                    {
                        float end = side == 1 ? 0 : 200;
                        Func<float, float, PointF> point = (x, y) => P(end + side*x, y);
                        g.DrawLine(blue, point(73, 0), point(73, 85));
                        g.DrawLine(faint, point(11, 0), point(11, 85));
                        g.DrawLine(faint, point(0, 24), point(11, 27.5f));
                        g.DrawLine(faint, point(0, 61), point(11, 57.5f));
                        using (var arc = new GraphicsPath())
                        {
                            arc.AddLine(point(11, 38.5f), point(15, 38.5f));
                            arc.AddBezier(point(15, 38.5f), point(17.33f, 41.17f), point(17.33f, 43.83f), point(15, 46.5f));
                            arc.AddLine(point(15, 46.5f), point(11, 46.5f));
                            arc.CloseFigure();
                            g.FillPath(crease, arc);
                            g.DrawPath(red, arc);
                        }
                        foreach (float cy in new[] { 22.5f, 62.5f })
                        {
                            var c = point(35, cy);
                            g.DrawEllipse(red, c.X - 14.5f*s, c.Y - 14.5f*s, 29*s, 29*s);
                            g.FillEllipse(redSpot, c.X - s, c.Y - s, 2*s, 2*s);
                            foreach (int dx in new[] { -1, 1 })
                            foreach (int dy in new[] { -1, 1 })
                            {
                                float x = 35 + dx*2;
                                g.DrawLine(red, point(x, cy + dy*14.5f), point(x, cy + dy*16.5f));
                                g.DrawLines(red, new[] { point(x, cy + dy*3), point(x, cy + dy), point(35 + dx*5, cy + dy) });
                            }
                        }
                    }
                }
                // A goal: the net lights up for six seconds.
                var goal = RecentGoal(at);
                if (goal != null)
                {
                    float gx = (string)goal[3] == "+z" ? 189 : 11 - 3.33f;
                    using (var glow = new SolidBrush(Color.FromArgb(160, 235, 70, 70))) g.FillRectangle(glow, P(gx, 39.5f).X, P(0, 39.5f).Y, 3.33f * s, 6 * s);
                }

                // Skaters: home filled, away as rings; the puck on top.
                if (sk != null)
                {
                    float rad = 2.1f * s;
                    // Contrast behind the original pale markers on white ice.
                    using (var edge = new Pen(Color.FromArgb(41, 52, 69), Math.Max(2.5f, 1.18f * s)))
                        foreach (var team in new[] { sk.Item1, sk.Item2 })
                            for (int j = 0; j + 1 < team.Length; j += 2)
                            {
                                var pt = Spot(team[j], team[j + 1], P);
                                g.DrawEllipse(edge, pt.X - rad, pt.Y - rad, rad * 2, rad * 2);
                            }
                    using (var homeBrush = new SolidBrush(Color.FromArgb(235, 240, 243, 247)))
                        for (int i = 0; i + 1 < sk.Item1.Length; i += 2) { var p = Spot(sk.Item1[i], sk.Item1[i + 1], P); g.FillEllipse(homeBrush, p.X - rad, p.Y - rad, rad * 2, rad * 2); }
                    using (var awayPen = new Pen(Color.FromArgb(235, 240, 243, 247), Math.Max(1.2f, 0.55f * s)))
                        for (int i = 0; i + 1 < sk.Item2.Length; i += 2) { var p = Spot(sk.Item2[i], sk.Item2[i + 1], P); g.DrawEllipse(awayPen, p.X - rad, p.Y - rad, rad * 2, rad * 2); }
                }
                if (pk != null)
                {
                    var p = Spot(pk[1], pk[2], P);
                    float rad = Math.Max(Ui.F(3f), 1.3f * s);
                    using (var ring = new SolidBrush(Color.FromArgb(240, 250, 210, 80))) g.FillEllipse(ring, p.X - rad - Ui.F(1.5f), p.Y - rad - Ui.F(1.5f), (rad + Ui.F(1.5f)) * 2, (rad + Ui.F(1.5f)) * 2);
                    using (var dark = new SolidBrush(Color.FromArgb(12, 14, 18))) g.FillEllipse(dark, p.X - rad, p.Y - rad, rad * 2, rad * 2);
                }
                if (goal != null)
                {
                    // Which team scored: the one that does not defend that net this period.
                    string scorer = homeDefends == "+z" || homeDefends == "-z" ? ((string)goal[3] == homeDefends ? awayName : homeName) : "";
                    using (var big = Ui.HeavyFont(18f))
                    {
                        string text = scorer.Length > 0 ? "GOAL Â· " + scorer.ToUpperInvariant() : "GOAL";
                        int w = Canvas.Measure(g, text, big) + Ui.S(30), h = big.Height + Ui.S(12);
                        var banner = new Rectangle(rink.X + (rink.Width - w) / 2, rink.Y + (rink.Height - h) / 2, w, h);
                        using (var bp = Ui.Rounded(banner, Ui.F(8)))
                        using (var bb = new SolidBrush(Color.FromArgb(225, 200, 45, 50))) g.FillPath(bb, bp);
                        Canvas.DrawText(g, text, big, banner, Color.White, Canvas.Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }
            }
            g.Restore(state);
            using (var boards = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, 0.6f * s)))
            using (var path = Ui.Rounded(new RectangleF(rink.X, rink.Y, rink.Width, rink.Height), 19 * s))
                g.DrawPath(boards, path);
            if (pk == null && sk == null && goals.Count == 0)
                    Canvas.Text(g, Playback ? Note : synced ? "Waiting for positions from the game..." : "Connecting...", Ui.Font("Segoe UI", 9f), rink, Color.DarkSlateGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            if (!showVideo || area.Width == rinkWidth)
            {
                int extra = showVideo ? Math.Min(area.Width, Ui.S(360)) * 9 / 16 + Ui.S(42) : 0;
                DrawTeamStats(g, area, rinkWidth, rink.Bottom + extra, homeName, awayName);
            }
        }

        static string PenaltyMinutes(int seconds) { return seconds % 60 == 0 ? (seconds / 60).ToString() : seconds / 60 + ":" + (seconds % 60).ToString("00"); }

        static PointF Spot(long x, long z, Func<float, float, PointF> P) { return P(100 + z / 3.048f, 42.5f - x / 3.048f); }

        static string PeriodName(int p) { return p == 0 ? "1st" : p == 1 ? "2nd" : p == 2 ? "3rd" : p == 3 ? "OT" : "OT" + (p - 2); } // as matches.js

        // The last frame at or before a time, -1 when there is none (a replay holds thousands of frames).
        static int LastAt(int count, Func<int, long> time, long at)
        {
            int low = -1, high = count - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (time(middle) <= at) low = middle; else high = middle - 1;
            }
            return low;
        }

        Tuple<int[], int[]> SkatersAt(long at)
        {
            if (skaters.Count == 0) return null;
            int i = LastAt(skaters.Count, n => skaters[n].Item1, at);
            if (i < 0) return Tuple.Create(skaters[0].Item2, skaters[0].Item3);
            if (i == skaters.Count - 1) return Tuple.Create(skaters[i].Item2, skaters[i].Item3);
            var a = skaters[i]; var b = skaters[i + 1];
            float t = (at - a.Item1) / (float)Math.Max(1, b.Item1 - a.Item1);
            return Tuple.Create(Lerp(a.Item2, b.Item2, t), Lerp(a.Item3, b.Item3, t));
        }

        static int[] Lerp(int[] a, int[] b, float t)
        {
            if (a.Length != b.Length) return t < 0.5f ? a : b;
            var r = new int[a.Length];
            for (int i = 0; i + 1 < a.Length; i += 2)
            {
                // More than 10 m between two frames is a faceoff reset, not movement.
                long dx = b[i] - a[i], dz = b[i + 1] - a[i + 1];
                bool jump = dx * dx + dz * dz > 10000;
                r[i] = jump ? (t < 0.5f ? a[i] : b[i]) : (int)Math.Round(a[i] + dx * t);
                r[i + 1] = jump ? (t < 0.5f ? a[i + 1] : b[i + 1]) : (int)Math.Round(a[i + 1] + dz * t);
            }
            return r;
        }

        long[] PuckAt(long at)
        {
            if (puck.Count == 0) return null;
            int i = LastAt(puck.Count, n => puck[n][0], at);
            if (i < 0) return puck[0];
            if (i == puck.Count - 1) return puck[i];
            var a = puck[i]; var b = puck[i + 1];
            float t = (at - a[0]) / (float)Math.Max(1, b[0] - a[0]);
            long dx = b[1] - a[1], dz = b[2] - a[2];
            if (dx * dx + dz * dz > 10000) return t < 0.5f ? a : b;
            return new[] { at, a[1] + (long)(dx * t), a[2] + (long)(dz * t), a[3] };
        }

        object[] RecentGoal(long at)
        {
            foreach (var goal in goals) { long ms = (long)goal[0]; if (ms <= at && at - ms < 6000) return goal; }
            return null;
        }

        void DrawTeamStats(Graphics g, Rectangle area, int rinkWidth, int rinkBottom, string homeName, string awayName)
        {
            bool beside = area.Width - rinkWidth >= Ui.S(230);
            var box = beside ? new Rectangle(area.X + rinkWidth + Ui.S(28), area.Y + Ui.S(34), Math.Min(Ui.S(340), area.Width - rinkWidth - Ui.S(28)), rinkWidth * 85 / 200)
                             : new Rectangle(area.X, rinkBottom + Ui.S(14), Math.Min(area.Width, Ui.S(720)), Ui.S(140));
            var rows = new List<Tuple<string, string, string>>();
            Action<string, string> add = delegate(string label, string key)
            {
                int[] v;
                if (teamStats.TryGetValue(key, out v)) rows.Add(Tuple.Create(label, v[0].ToString(), v[1].ToString()));
            };
            add("Shots", "shots"); add("Hits", "hits"); add("Blocked shots", "blocked"); add("Faceoffs won", "faceoffs");
            int[] pa, pd, pg, pc;
            if (teamStats.TryGetValue("passes", out pa) && teamStats.TryGetValue("passesDone", out pd))
                rows.Add(Tuple.Create("Passing", pd[0] + "/" + pa[0], pd[1] + "/" + pa[1]));
            int[] pim;
            if (teamStats.TryGetValue("pim", out pim)) // seconds: a minor is 120
                rows.Add(Tuple.Create("Penalty minutes", PenaltyMinutes(pim[0]), PenaltyMinutes(pim[1])));
            if (teamStats.TryGetValue("ppGoals", out pg) && teamStats.TryGetValue("ppChances", out pc))
                rows.Add(Tuple.Create("Power plays", pg[0] + "/" + pc[0], pg[1] + "/" + pc[1]));
            var small = Ui.Font("Segoe UI", 9f);
            var bold = Ui.Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            {
                if (rows.Count == 0 && Playback) return;
                if (rows.Count == 0) { Canvas.Text(g, "Team stats appear once the game reports them.", small, new Rectangle(box.X, box.Y, box.Width, Ui.FontHeight(small)), Ui.Dim); return; }
                int columns = beside ? 1 : 2, colW = (box.Width - (columns - 1) * Ui.S(24)) / columns, rowH = Ui.S(24);
                int perColumn = (rows.Count + columns - 1) / columns;
                for (int i = 0; i < rows.Count; i++)
                {
                    int cx = box.X + (i / perColumn) * (colW + Ui.S(24)), cy = box.Y + (i % perColumn) * rowH;
                    Canvas.Text(g, rows[i].Item2, bold, new Rectangle(cx, cy, Ui.S(56), Ui.FontHeight(bold)), Ui.Text);
                    Canvas.Text(g, rows[i].Item1, small, new Rectangle(cx + Ui.S(56), cy + Ui.S(1), colW - Ui.S(112), Ui.FontHeight(small)), Ui.Muted, TextFormatFlags.HorizontalCenter);
                    Canvas.Text(g, rows[i].Item3, bold, new Rectangle(cx + colW - Ui.S(56), cy, Ui.S(56), Ui.FontHeight(bold)), Ui.Text, TextFormatFlags.Right);
                }
            }
        }
    }
}
