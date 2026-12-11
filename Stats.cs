using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // The Stats page: every player of a game with their stats, from crosscrease.com's public answers
    // (public/players, public/player, public/stats), so it always shows what the website's Players
    // page shows. A game switch in the band, the players on the left (search, online first), the
    // chosen player's profile on the right. It opens on the player's own name in that game (their
    // CrossCreaseNet links) and on any player clicked elsewhere in the launcher.
    sealed class StatsPage : Control
    {
        readonly PageBand band = new PageBand { Dock = DockStyle.Top, Title = "Players", Label = "Synced with crosscrease.com" };
        readonly PlayerList list = new PlayerList { Dock = DockStyle.Left };
        readonly ProfileView profile = new ProfileView { Dock = DockStyle.Fill };
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 30000 };
        public Func<Dictionary<string, string>> OwnNames; // game -> this player's name there
        Dictionary<string, object> players, stats;
        string game, chosen, wantedName;
        bool loading, active, ownWanted;

        public StatsPage()
        {
            Controls.Add(profile);
            Controls.Add(list);
            Controls.Add(band);
            list.Width = Ui.S(300);
            band.ChipChosen += delegate(object s, ChipEventArgs e) { SetGame(e.Key, null); };
            list.Chosen += delegate(object s, StatsEventArgs e) { Choose(e.Name); };
            poll.Tick += delegate { Load(); };
        }

        public bool Active
        {
            set
            {
                active = value;
                if (value) { band.Invalidate(); Load(); poll.Start(); if (chosen != null) profile.Reload(); }
                else poll.Stop();
            }
        }

        // Opens this player's own profile: in the shown game when they have a name there, else in the
        // first game where they have played online.
        public void OpenOwn()
        {
            ownWanted = true;
            if (players != null) ApplyOwn();
        }

        void ApplyOwn()
        {
            ownWanted = false;
            var own = OwnNames != null ? OwnNames() : null;
            if (own == null || own.Count == 0) return;
            var order = new List<string>();
            if (game != null) order.Add(game);
            foreach (var g in Web.Items(players, "games")) if (!order.Contains(Web.Str(g, "game"))) order.Add(Web.Str(g, "game"));
            foreach (var id in order)
            {
                string name;
                if (!own.TryGetValue(id, out name)) continue;
                var entry = Web.Items(players, "games").Find(g => Web.Str(g, "game") == id);
                if (entry != null && Web.Items(entry, "players").Exists(p => string.Equals(Web.Str(p, "name"), name, StringComparison.OrdinalIgnoreCase)))
                {
                    SetGame(id, name);
                    return;
                }
            }
            if (game != null && own.ContainsKey(game)) SetGame(game, own[game]);
        }

        // Opens a game and a player (null: this player's own name, or the first player).
        public void Open(string game, string name)
        {
            wantedName = name;
            if (game != null) this.game = game;
            if (players != null) Apply();
        }

        void Load()
        {
            if (loading) return;
            loading = true;
            var worker = new Thread(delegate()
            {
                string e1, e2;
                var p = Web.Get("players", out e1);
                var s = Web.Get("stats", out e2);
                Post(delegate
                {
                    loading = false;
                    if (p != null) players = p;
                    if (s != null) stats = s;
                    if (players == null) { list.Message = e1 ?? "Loading..."; list.Invalidate(); return; }
                    Apply();
                    if (ownWanted) ApplyOwn();
                });
            }) { IsBackground = true };
            worker.Start();
        }

        void Post(MethodInvoker work)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(work); }
            catch (InvalidOperationException) { }
        }

        // Fills the chips, the list and the profile from the newest answers.
        void Apply()
        {
            var gamesFound = Web.Items(players, "games");
            band.Chips.Clear();
            foreach (var g in gamesFound) band.Chips.Add(new KeyValuePair<string, string>(Web.Str(g, "game"), Games.Name(Web.Str(g, "game"))));
            if (game == null || !gamesFound.Exists(g => Web.Str(g, "game") == game))
            {
                // Start on a game the player has a name in, else the first.
                var own = OwnNames != null ? OwnNames() : null;
                game = gamesFound.Count > 0 ? Web.Str(gamesFound[0], "game") : null;
                if (own != null) foreach (var g in gamesFound) if (own.ContainsKey(Web.Str(g, "game"))) { game = Web.Str(g, "game"); break; }
            }
            band.Chosen = game;
            band.Invalidate();
            SetGame(game, wantedName);
        }

        void SetGame(string id, string name)
        {
            bool changed = id != game;
            game = id;
            band.Chosen = id;
            band.Invalidate();
            var entry = Web.Items(players, "games").Find(g => Web.Str(g, "game") == id);
            var own = OwnNames != null ? OwnNames() : null;
            string mine = own != null && id != null && own.ContainsKey(id) ? own[id] : null;
            list.Set(id, entry != null ? Web.Items(entry, "players") : new List<Dictionary<string, object>>(), mine);
            if (changed) list.ScrollToTop();
            string pick = name ?? (changed || chosen == null ? null : chosen);
            if (pick == null && wantedName == null) pick = mine;
            wantedName = null;
            if (pick == null && entry != null && Web.Items(entry, "players").Count > 0) pick = Web.Str(list.First, "name");
            if (pick != null) Choose(pick);
            else profile.Show(id, null, null, stats, mine);
        }

        void Choose(string name)
        {
            chosen = name;
            list.Selected = name;
            list.Invalidate();
            var entry = Web.Items(players, "games").Find(g => Web.Str(g, "game") == game);
            Dictionary<string, object> listed = null;
            if (entry != null) foreach (var p in Web.Items(entry, "players")) if (string.Equals(Web.Str(p, "name"), name, StringComparison.OrdinalIgnoreCase)) { listed = p; name = Web.Str(p, "name"); }
            var own = OwnNames != null ? OwnNames() : null;
            profile.Show(game, name, listed, stats, own != null && game != null && own.ContainsKey(game) ? own[game] : null);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Ui.Background); }

        protected override void Dispose(bool disposing) { if (disposing) poll.Dispose(); base.Dispose(disposing); }
    }

    // The players of one game: a search field and the list (online first).
    sealed class PlayerList : Canvas
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);
        readonly TextBox search = new TextBox { BorderStyle = BorderStyle.None, MaxLength = 32 };
        List<Dictionary<string, object>> all = new List<Dictionary<string, object>>(), shown = new List<Dictionary<string, object>>();
        public string Selected, Message = "Loading...";
        string mine, game;
        public event EventHandler<StatsEventArgs> Chosen;

        public PlayerList()
        {
            search.ForeColor = Ui.Text;
            search.Font = new Font("Segoe UI", 10.5f);
            search.HandleCreated += delegate { SendMessage(search.Handle, 0x1501, (IntPtr)1, "Search players"); };
            search.TextChanged += delegate { Filter(); scroll = 0; Invalidate(); };
            search.GotFocus += delegate { Invalidate(); };
            search.LostFocus += delegate { Invalidate(); };
            Controls.Add(search);
        }

        public Dictionary<string, object> First { get { return shown.Count > 0 ? shown[0] : null; } }

        public void Set(string game, List<Dictionary<string, object>> players, string mine)
        {
            this.game = game;
            this.mine = mine;
            // Online first, then the most games; the website's order within each.
            var ordered = new List<Dictionary<string, object>>(players);
            var index = new Dictionary<Dictionary<string, object>, int>();
            for (int i = 0; i < players.Count; i++) index[players[i]] = i;
            ordered.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                // You first, then everyone else.
                bool am = mine != null && string.Equals(Web.Str(a, "name"), mine, StringComparison.OrdinalIgnoreCase);
                bool bm = mine != null && string.Equals(Web.Str(b, "name"), mine, StringComparison.OrdinalIgnoreCase);
                if (am != bm) return am ? -1 : 1;
                bool ao = Web.Bool(a, "online"), bo = Web.Bool(b, "online");
                if (ao != bo) return ao ? -1 : 1;
                int c = Web.Int(b, "games").CompareTo(Web.Int(a, "games"));
                return c != 0 ? c : index[a].CompareTo(index[b]);
            });
            all = ordered;
            Message = players.Count == 0 ? "Nobody has played " + Games.Name(game) + " online yet." : "";
            Filter();
            Invalidate();
        }

        void Filter()
        {
            string q = search.Text.Trim();
            shown = q.Length == 0 ? all : all.FindAll(p => Web.Str(p, "name").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        Rectangle Field { get { return new Rectangle(Ui.S(32), Ui.S(22), Width - Ui.S(48), Ui.S(40)); } }
        protected override int FixedTop { get { return Ui.S(76); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var f = Field;
            int h = search.PreferredHeight;
            search.SetBounds(f.X + Ui.S(38), f.Y + (f.Height - h) / 2, f.Width - Ui.S(50), h);
        }

        protected override void PaintFixed(Graphics g)
        {
            var f = Field;
            var color = Ui.Mix(WashAt(f.Y + f.Height / 2), Color.White, search.Focused ? 0.11f : 0.075f);
            if (search.BackColor != color) search.BackColor = color;
            using (var path = Ui.Rounded(f, Ui.F(8)))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
            // A magnifier.
            using (var pen = new Pen(Ui.Muted, Ui.F(1.6f)))
            {
                float cx = f.X + Ui.F(20), cy = f.Y + f.Height / 2f, r = Ui.F(5.5f);
                g.DrawEllipse(pen, cx - r, cy - r - Ui.F(1), r * 2, r * 2);
                g.DrawLine(pen, cx + r * 0.7f, cy + r * 0.7f - Ui.F(1), cx + r * 1.6f, cy + r * 1.6f - Ui.F(1));
            }
            // The hairline to the profile.
            using (var line = new Pen(Color.FromArgb(16, 255, 255, 255), Math.Max(1f, Ui.F(1)))) g.DrawLine(line, Width - 1, 0, Width - 1, Height);
        }

        protected override int PaintContent(Graphics g, int y)
        {
            int x = Ui.S(22), w = Width - Ui.S(38);
            if (Message.Length > 0) { Text(g, Message, Font, new Rectangle(x + Ui.S(10), y + Ui.S(6), w, Ui.S(40)), Ui.Muted, TextFormatFlags.WordBreak); return y + Ui.S(40); }
            if (shown.Count == 0) { Text(g, "Nobody is called that.", Font, new Rectangle(x + Ui.S(10), y + Ui.S(6), w, Ui.S(22)), Ui.Muted); return y + Ui.S(30); }
            using (var name = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
            using (var small = new Font("Segoe UI", 9f))
                foreach (var p in shown)
                {
                    var r = new Rectangle(x, y, w, Ui.S(54));
                    y += r.Height;
                    if (r.Bottom < 0 || r.Top > Height) { Hit(r, MakeClick(Web.Str(p, "name"))); continue; }
                    string n = Web.Str(p, "name");
                    bool selected = string.Equals(n, Selected, StringComparison.OrdinalIgnoreCase);
                    if (selected || Hot(r))
                        using (var path = Ui.Rounded(r, Ui.F(8)))
                        using (var brush = new SolidBrush(Color.FromArgb(selected ? 34 : 18, 255, 255, 255)))
                            g.FillPath(brush, path);
                    int a = Ui.S(34);
                    var avatar = new Rectangle(r.X + Ui.S(10), r.Y + (r.Height - a) / 2, a, a);
                    Ui.DrawAvatar(g, avatar, n, n);
                    bool online = Web.Bool(p, "online");
                    if (online)
                    {
                        int d = Ui.S(11);
                        var dot = new Rectangle(avatar.Right - d + Ui.S(1), avatar.Bottom - d + Ui.S(1), d, d);
                        var under = Ui.Mix(WashAt(dot.Y), Color.White, selected ? 34 / 255f : Hot(r) ? 18 / 255f : 0f);
                        using (var ring = new SolidBrush(under)) g.FillEllipse(ring, Rectangle.Inflate(dot, Ui.S(2), Ui.S(2)));
                        using (var b = new SolidBrush(Ui.Green)) g.FillEllipse(b, dot);
                    }
                    int tx = avatar.Right + Ui.S(12);
                    int top = r.Y + (r.Height - name.Height - small.Height) / 2;
                    string you = string.Equals(n, mine, StringComparison.OrdinalIgnoreCase) ? "  (you)" : "";
                    Text(g, n + you, name, new Rectangle(tx, top, r.Right - tx - Ui.S(8), name.Height), Ui.Text);
                    int games = Web.Int(p, "games");
                    var versus = Web.Obj(p, "versus");
                    var tier = Web.Obj(versus, "tier");
                    string line = online ? "Online" : "Last on " + Web.Ago(Web.Time(p, "lastSeen"));
                    if (games > 0) line += " · " + games + (games == 1 ? " game" : " games");
                    if (tier != null && Web.Str(tier, "id") != "unranked" && Web.Str(tier, "name").Length > 0) line += " · " + Web.Str(tier, "name");
                    Text(g, line, small, new Rectangle(tx, top + name.Height, r.Right - tx - Ui.S(8), small.Height), online ? Ui.Mix(Ui.Green, Ui.Muted, 0.35f) : Ui.Dim);
                    Hit(r, MakeClick(n));
                }
            return y;
        }

        Action MakeClick(string name) { return delegate { if (Chosen != null) Chosen(this, new StatsEventArgs { Game = game, Name = name }); }; }
    }

    // One player's stats in one game.
    sealed class ProfileView : Canvas
    {
        string game, name, mine;
        Dictionary<string, object> listed, stats, page; // page: public/player
        string error;
        int generation;
        readonly Dictionary<string, Dictionary<string, object>> cache = new Dictionary<string, Dictionary<string, object>>();
        // The player's games from the website's match list (game=, player=, page=): every game, with the
        // saved team stats and goals of the ones that have them.
        readonly List<Dictionary<string, object>> matchList = new List<Dictionary<string, object>>();
        int gamesTotal, gamesPage;
        bool gamesMore, gamesLoading, showAllGames;
        readonly HashSet<string> openGames = new HashSet<string>(); // games whose full stats are open
        const int GamesShown = 5;
        // Each stats section shows one row of tiles; "More stats" opens the rest.
        readonly HashSet<string> openSections = new HashSet<string>();

        public void Show(string game, string name, Dictionary<string, object> listed, Dictionary<string, object> stats, string mine)
        {
            bool same = this.game == game && this.name == name;
            this.game = game; this.name = name; this.listed = listed; this.stats = stats; this.mine = mine;
            if (!same)
            {
                scroll = 0; error = null; Dictionary<string, object> kept; page = name != null && cache.TryGetValue(game + ":" + name, out kept) ? kept : null;
                matchList.Clear(); gamesTotal = 0; gamesPage = 0; gamesMore = false; showAllGames = false; openGames.Clear(); openSections.Clear();
            }
            Invalidate();
            if (!same) Reload();
        }

        public void Reload()
        {
            if (name == null || game == null) return;
            int gen = ++generation;
            string g = game, n = name;
            var worker = new Thread(delegate()
            {
                string e;
                var answer = Web.Get("player?game=" + Web.Escape(g) + "&name=" + Web.Escape(n), out e);
                Post(delegate
                {
                    if (gen != generation) return;
                    if (answer != null) { page = answer; cache[g + ":" + n] = answer; error = null; }
                    else if (page == null) error = e == "Not found." ? "No stats for " + n + " in " + Games.Name(g) + " yet." : e;
                    Invalidate();
                });
            }) { IsBackground = true };
            worker.Start();
            LoadGames(0);
        }

        // One page of the player's games; page 0 starts over.
        void LoadGames(int number)
        {
            if (name == null || game == null || gamesLoading) return;
            gamesLoading = true;
            int gen = generation;
            string g = game, n = name;
            new Thread(delegate()
            {
                string e;
                var answer = Web.Get("matches?game=" + Web.Escape(g) + "&player=" + Web.Escape(n) + "&page=" + number, out e);
                Post(delegate
                {
                    gamesLoading = false;
                    if (gen != generation || answer == null) { Invalidate(); return; }
                    if (number == 0) matchList.Clear();
                    // Only this game's results (the list may carry others when a filter is unknown).
                    foreach (var r in Web.Items(answer, "results")) if (Web.Str(r, "game") == g && !matchList.Exists(x => Web.Str(x, "id") == Web.Str(r, "id"))) matchList.Add(r);
                    gamesTotal = Web.Int(answer, "total");
                    gamesMore = Web.Bool(answer, "more");
                    gamesPage = number;
                    Invalidate();
                });
            }) { IsBackground = true }.Start();
        }

        void Post(MethodInvoker work)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(work); }
            catch (InvalidOperationException) { }
        }

        protected override int PaintContent(Graphics g, int y)
        {
            int pad = Ui.S(32), x = pad, w = Width - pad * 2;
            y += Ui.S(22);
            if (name == null)
            {
                Text(g, "Pick a player on the left.", Font, new Rectangle(x, y, w, Ui.S(24)), Ui.Muted);
                return y + Ui.S(24);
            }

            // Header: avatar, name, where and when.
            int a = Ui.S(64);
            Ui.DrawAvatar(g, new Rectangle(x, y, a, a), name, name);
            bool online = Web.Bool(listed, "online");
            using (var big = Ui.HeavyFont(20f))
            using (var small = new Font("Segoe UI", 9.5f))
            {
                int tx = x + a + Ui.S(18);
                string url = Web.Site + "/players/?player=" + Web.Escape(name) + "&server=" + Web.Escape(game);
                // The button on the right; in a narrow window it moves under the name.
                bool narrow = w < Ui.S(560);
                int bw = SmallButton(g, "crosscrease.com ↗", x + w, y + Ui.S(14), delegate { try { Process.Start(url); } catch { } });
                int textW = w - a - Ui.S(18) - bw - Ui.S(16);
                bool you = string.Equals(name, mine, StringComparison.OrdinalIgnoreCase);
                int nameW = Math.Min(Measure(g, name, big) + 2, textW - (you ? Ui.S(50) : 0));
                Text(g, name, big, new Rectangle(tx, y + Ui.S(2), nameW, big.Height), Ui.Text);
                var parts = new List<string> { Games.Name(game) };
                parts.Add(online ? "Online now" : listed != null ? "Last on " + Web.Ago(Web.Time(listed, "lastSeen")) : "");
                var joined = Web.Time(listed, "joined");
                if (joined != null && !narrow) parts.Add("Joined " + joined.Value.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture));
                parts.RemoveAll(s => s.Length == 0);
                Text(g, string.Join(" \u00B7 ", parts), small, new Rectangle(tx, y + Ui.S(2) + big.Height + Ui.S(2), textW, small.Height), online ? Ui.Mix(Ui.Green, Ui.Text, 0.3f) : Ui.Muted);
                if (you) GameTagText(g, "You", tx + nameW + Ui.S(10), y + Ui.S(10));
            }
            y += a + Ui.S(28);

            var record = Web.Obj(page, "record");
            var versus = Web.Obj(listed, "versus");
            if (page == null && error == null) { Text(g, "Loading...", Font, new Rectangle(x, y, w, Ui.S(22)), Ui.Muted); return y + Ui.S(30); }
            if (error != null && record == null) { Text(g, error, Font, new Rectangle(x, y, w, Ui.S(22)), Ui.Muted); y += Ui.S(36); }

            // Online games. Where the server rates Versus games, the website's Online Versus tiles
            // (players.js); otherwise the plain record of every game.
            if (versus != null)
            {
                y = Heading(g, x, y, "Online Versus", "");
                var tiles = new List<Tile>();
                var tier = Web.Obj(versus, "tier");
                bool ranked = tier != null && Web.Str(tier, "id") != "unranked";
                int detailed = Web.Int(versus, "detailedGames"), all = Web.Int(versus, "games");
                Func<string, string, string, string> rec = (kw, kl, ko) => Web.Int(versus, kw) + "\u2013" + Web.Int(versus, kl) + "\u2013" + Web.Int(versus, ko);
                Func<string, int, string> rate = (key, digits) => { var v = Web.Num(versus, key); return v.HasValue ? v.Value.ToString(digits == 2 ? "0.##" : "0.#", CultureInfo.InvariantCulture) : null; };
                tiles.Add(new Tile("Rank", tier != null ? Web.Str(tier, "name") : "Unranked",
                    ranked ? "rating " + Web.Int(versus, "rating") + " \u00B7 best " + Web.Int(versus, "peakRating") : Web.Int(versus, "ratedGames") + " of 5 Competitive games played", Ui.Mix(Ui.Theme, Color.White, 0.35f)));
                tiles.Add(new Tile("All games", all.ToString(), rec("wins", "losses", "overtimeLosses") + (rate("winPercent", 1) != null ? " \u00B7 " + rate("winPercent", 1) + "% wins" : "")));
                tiles.Add(new Tile("Goals", Web.Int(versus, "goalsFor") + "\u2013" + Web.Int(versus, "goalsAgainst"), "for \u2013 against" + (rate("goalsPerGame", 2) != null ? " \u00B7 " + rate("goalsPerGame", 2) + " a game" : "")));
                int streak = Web.Int(versus, "streak");
                tiles.Add(new Tile("Streak", streak > 0 ? "W" + streak : streak < 0 ? "L" + -streak : "\u2013", "best " + Web.Int(versus, "bestWinStreak") + " wins in a row"));
                tiles.Add(new Tile("Competitive", rec("ratedWins", "ratedLosses", "ratedOvertimeLosses"), "W\u2013L\u2013OTL"));
                tiles.Add(new Tile("Shutouts", Web.Int(versus, "shutouts").ToString(), null));
                if (detailed > 0)
                {
                    tiles.Add(new Tile("Shots", Web.Int(versus, "shots").ToString(), Web.Int(versus, "shotsAgainst") + " against" + (rate("shotPercent", 1) != null ? " \u00B7 " + rate("shotPercent", 1) + "% scored" : "")));
                    tiles.Add(new Tile("Hits", Web.Int(versus, "hits").ToString(), Web.Int(versus, "blockedShots") + " blocked shots"));
                    tiles.Add(new Tile("Penalty minutes", Web.Int(versus, "penaltyMinutes").ToString(), null));
                    tiles.Add(new Tile("Power play", Web.Int(versus, "powerPlayGoals") + " of " + Web.Int(versus, "powerPlays"), rate("powerPlayPercent", 1) != null ? rate("powerPlayPercent", 1) + "%" : null));
                }
                if (rate("faceoffPercent", 1) != null) tiles.Add(new Tile("Faceoffs", rate("faceoffPercent", 1) + "%", detailed > 0 ? Web.Int(versus, "faceoffsWon") + " won" : null));
                if (rate("passPercent", 1) != null) tiles.Add(new Tile("Passing", rate("passPercent", 1) + "%", detailed > 0 ? Web.Int(versus, "passesCompleted") + " of " + Web.Int(versus, "passes") : null));
                y = Section(g, "versus", x, y, w, tiles);
                if (openSections.Contains("versus") && all > 0 && detailed < all)
                    using (var small = new Font("Segoe UI", 9f))
                    {
                        string note = detailed > 0 ? "Team stats cover " + detailed + " of " + all + " games: older games have none." : "Team stats (shots, hits, penalties) start with the next games.";
                        Text(g, note, small, new Rectangle(x, y + Ui.S(10), w, small.Height), Ui.Dim);
                        y += Ui.S(10) + small.Height;
                    }
                y += Ui.S(30);
            }
            else if (record != null)
            {
                y = Heading(g, x, y, "Online games", "");
                int games = Web.Int(record, "games"), wins = Web.Int(record, "wins"), losses = Web.Int(record, "losses"), otl = Web.Int(record, "overtimeLosses");
                int gf = Web.Int(record, "goalsFor"), ga = Web.Int(record, "goalsAgainst"), forfeits = Web.Int(record, "forfeits");
                var tiles = new List<Tile>
                {
                    new Tile("Games", games.ToString(), (games > 0 ? Math.Round(100.0 * wins / games) + "% wins" : "") + (forfeits > 0 ? (games > 0 ? " \u00B7 " : "") + forfeits + (forfeits == 1 ? " forfeit" : " forfeits") : "")),
                    new Tile("Record", wins + "\u2013" + losses + "\u2013" + otl, "W\u2013L\u2013OTL"),
                    new Tile("Goals", gf + "\u2013" + ga, "for \u2013 against \u00B7 " + (gf - ga > 0 ? "+" : "") + (gf - ga)),
                };
                y = Tiles(g, x, y, w, tiles) + Ui.S(30);
            }

            // Club hockey: World of CHEL / EASHL, and Online Team Play, from the server's leaderboards.
            var server = Web.Items(stats, "servers").Find(s => Web.Str(s, "game") == game);
            foreach (var block in new[] { "chel", "otp" })
            {
                var section = Web.Obj(server, block);
                var row = Web.Items(section, "leaders").Find(l => string.Equals(Web.Str(l, "player"), name, StringComparison.OrdinalIgnoreCase));
                var ranks = new List<Tile>();
                foreach (var board in Web.Items(Web.Obj(section, "ranks"), "boards"))
                {
                    var entry = Web.Items(board, "leaders").Find(l => string.Equals(Web.Str(l, "player"), name, StringComparison.OrdinalIgnoreCase));
                    if (entry != null) ranks.Add(new Tile(Web.Str(board, "mode"), Web.Str(entry, "tierName"), Web.Int(entry, "points") + " rank points", Ui.Mix(Ui.Theme, Color.White, 0.35f)));
                }
                if (row == null && ranks.Count == 0) continue;
                y = Heading(g, x, y, Web.Str(section, "title").Length > 0 ? Web.Str(section, "title") : block == "chel" ? "Club hockey" : "Online Team Play", "");
                var tiles = new List<Tile>(ranks);
                if (row != null)
                {
                    // The website's club tiles (players.js), plus the other columns of the same row.
                    Func<string, string> n = key => Web.Has(row, key) ? Web.Int(row, key).ToString() : null;
                    Action<string, string, string> add = delegate(string label, string value, string sub) { if (value != null) tiles.Add(new Tile(label, value, sub)); };
                    add("Games", n("games"), null);
                    add("Record", Web.Has(row, "wins") ? Web.Int(row, "wins") + "\u2013" + Web.Int(row, "losses") + "\u2013" + Web.Int(row, "overtimeLosses") : null, "W\u2013L\u2013OTL");
                    add("Points", n("points"), Web.Has(row, "goals") ? Web.Int(row, "goals") + " G \u00B7 " + Web.Int(row, "assists") + " A" : null);
                    add("Shots", n("shots"), null);
                    add("Hits", n("hits"), Web.Has(row, "blockedShots") ? Web.Int(row, "blockedShots") + " blocked shots" : null);
                    int taken = Web.Int(row, "faceoffsTaken");
                    add("Faceoffs", taken > 0 ? Math.Round(100.0 * Web.Int(row, "faceoffsWon") / taken) + "%" : null, taken > 0 ? Web.Int(row, "faceoffsWon") + " of " + taken : null);
                    add("Penalty minutes", n("penaltyMinutes"), null);
                    add("Takeaways", n("takeaways"), null);
                    if (Web.Int(row, "saves") > 0 || Web.Int(row, "goalieGames") > 0)
                        add("Saves", n("saves"), Web.Int(row, "shutouts") > 0 ? Web.Int(row, "shutouts") + " shutouts" : null);
                    if (Web.Int(row, "timeOnIce") > 0 && Web.Int(row, "statGames") > 0)
                    {
                        int perGame = Web.Int(row, "timeOnIce") / Web.Int(row, "statGames");
                        add("Ice time", perGame / 60 + ":" + (perGame % 60).ToString("00"), "a game");
                    }
                    if (Web.Int(row, "proAmCleared") > 0) add("Pro-Am", n("proAmCleared"), "games cleared");
                    add("Rank", Web.Has(row, "rank") ? "#" + Web.Int(row, "rank") : null, "by points");
                }
                y = Section(g, block, x, y, w, tiles) + Ui.S(30);
            }

            // The newest games, each with its full stats on request; the website's player answer is
            // the fallback until the match list is in.
            var recent = matchList.Count > 0 ? matchList : Web.Items(page, "recent");
            if (recent.Count > 0)
            {
                int total = Math.Max(gamesTotal, recent.Count);
                y = Heading(g, x, y, "Latest games", total + (total == 1 ? " game" : " games"));
                int count = showAllGames ? recent.Count : Math.Min(GamesShown, recent.Count);
                for (int i = 0; i < count; i++) y = Game(g, recent[i], new Rectangle(x, y, w, Ui.S(50))) + Ui.S(6);
                bool hidden = count < recent.Count || gamesMore;
                if (hidden || showAllGames && recent.Count > GamesShown)
                {
                    y += Ui.S(6);
                    string label = !showAllGames ? "Show all " + total + " games" : gamesMore ? (gamesLoading ? "Loading..." : "Show more games") : "Show fewer games";
                    SmallButton(g, label, x + w, y, delegate
                    {
                        if (!showAllGames) { showAllGames = true; if (recent.Count <= GamesShown && gamesMore) LoadGames(gamesPage + 1); }
                        else if (gamesMore) LoadGames(gamesPage + 1);
                        else { showAllGames = false; }
                        Invalidate();
                    });
                    y += Ui.S(32);
                }
            }
            return y;
        }

        void GameTagText(Graphics g, string text, int x, int y)
        {
            using (var font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold))
            {
                var r = new Rectangle(x, y, Measure(g, text, font) + Ui.S(14), Ui.S(20));
                using (var path = Ui.Rounded(r, Ui.F(5)))
                using (var brush = new SolidBrush(Color.FromArgb(70, Ui.Theme)))
                    g.FillPath(brush, path);
                TextRenderer.DrawText(g, text, font, r, Ui.Text, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        sealed class Tile
        {
            public string Label, Value, Sub; public Color? Color;
            public Tile(string label, string value, string sub, Color? color = null) { Label = label; Value = value; Sub = sub; Color = color; }
        }

        // A section's tiles: the first row, and the rest behind "More stats".
        int Section(Graphics g, string key, int x, int y, int w, List<Tile> tiles)
        {
            int gap = Ui.S(10), TilesShown = Math.Max(1, (w + gap) / (Ui.S(170) + gap));
            bool open = openSections.Contains(key);
            y = Tiles(g, x, y, w, open || tiles.Count <= TilesShown + 1 ? tiles : tiles.GetRange(0, TilesShown));
            if (tiles.Count <= TilesShown + 1) return y;
            using (var font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            {
                string label = open ? "Fewer stats" : "More stats (" + (tiles.Count - TilesShown) + ")";
                var link = new Rectangle(x, y + Ui.S(8), Measure(g, label, font) + Ui.S(4), font.Height + Ui.S(4));
                Text(g, label, font, link, Hot(link) ? Ui.Text : Ui.Mix(Ui.Theme, Color.White, 0.45f));
                Hit(link, delegate { if (!openSections.Remove(key)) openSections.Add(key); Invalidate(); });
                return link.Bottom;
            }
        }

        // A grid of stat tiles like the website's: the name, the value large, a detail under it.
        int Tiles(Graphics g, int x, int y, int w, List<Tile> tiles)
        {
            int gap = Ui.S(10), min = Ui.S(170);
            int columns = Math.Max(1, (w + gap) / (min + gap));
            int tw = (w - gap * (columns - 1)) / columns;
            using (var value = new Font("Segoe UI", 16f, FontStyle.Bold))
            using (var label = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            using (var sub = new Font("Segoe UI", 9f))
            {
                int h = Ui.S(16) + label.Height + Ui.S(2) + value.Height + sub.Height + Ui.S(12);
                for (int i = 0; i < tiles.Count; i++)
                {
                    var t = tiles[i];
                    var r = new Rectangle(x + (i % columns) * (tw + gap), y + (i / columns) * (h + gap), tw, h);
                    Card(g, r, false, 10);
                    int ty = r.Y + Ui.S(14), inner = r.Width - Ui.S(30);
                    Text(g, t.Label.ToUpperInvariant(), label, new Rectangle(r.X + Ui.S(16), ty, inner, label.Height), Ui.Muted);
                    ty += label.Height + Ui.S(2);
                    Text(g, t.Value, value, new Rectangle(r.X + Ui.S(15), ty, inner, value.Height), t.Color ?? Ui.Text);
                    ty += value.Height;
                    if (!string.IsNullOrEmpty(t.Sub)) Text(g, t.Sub, sub, new Rectangle(r.X + Ui.S(16), ty, inner, sub.Height), Ui.Dim);
                }
                int rows = (tiles.Count + columns - 1) / columns;
                return y + rows * (h + gap) - gap;
            }
        }

        int Game(Graphics g, Dictionary<string, object> m, Rectangle r)
        {
            var saved = Web.Obj(m, "teamStats");
            bool hasStats = saved != null && (Web.Obj(saved, "values") != null && Web.Obj(saved, "values").Count > 0 || Web.Arr(saved, "goals").Count > 0);
            string id = Web.Str(m, "id");
            bool open = hasStats && openGames.Contains(id);
            var head = r;
            if (open) r = new Rectangle(r.X, r.Y, r.Width, r.Height + BoxScoreHeight(g, saved));
            Card(g, r, hasStats && Hot(head), 8);
            if (hasStats) Hit(head, delegate { if (!openGames.Remove(id)) openGames.Add(id); Invalidate(); });
            var sides = Web.Items(m, "sides");
            int me = sides.FindIndex(s => Web.Arr(s, "players").Exists(p => p is string && string.Equals((string)p, name, StringComparison.OrdinalIgnoreCase)));
            var mine = me >= 0 ? sides[me] : null;
            var them = me >= 0 && sides.Count > 1 ? sides[1 - me] : null;
            bool hasScore = Web.Has(mine, "score") && Web.Has(them, "score");
            int ms = Web.Int(mine, "score"), ts = Web.Int(them, "score");
            bool extra = Web.Bool(m, "overtime") || Web.Bool(m, "shootout");
            string outcome = Web.Str(m, "outcome");
            string mark; Color color;
            if (hasScore && ms > ts) { mark = "W"; color = Ui.Green; }
            else if (hasScore && ms < ts) { mark = extra ? "OTL" : "L"; color = extra ? Ui.Amber : Color.FromArgb(235, 110, 110); }
            else if (outcome == "forfeit") { bool won = Web.Bool(mine, "winner"); mark = won ? "W" : "L"; color = won ? Ui.Green : Color.FromArgb(235, 110, 110); }
            else { mark = "–"; color = Ui.Grey; }
            using (var bold = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
            using (var small = new Font("Segoe UI", 9f))
            using (var badgeFont = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                var badge = new Rectangle(r.X + Ui.S(14), head.Y + (head.Height - Ui.S(28)) / 2, Ui.S(44), Ui.S(28));
                using (var path = Ui.Rounded(badge, Ui.F(6)))
                using (var brush = new SolidBrush(Color.FromArgb(60, color)))
                    g.FillPath(brush, path);
                TextRenderer.DrawText(g, mark, badgeFont, badge, Ui.Mix(color, Color.White, 0.3f), Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                int tx = badge.Right + Ui.S(14);
                string score = hasScore ? ms + " – " + ts : outcome == "forfeit" ? "Forfeit" : "No result";
                var opp = new List<string>();
                foreach (var p in Web.Arr(them, "players")) if (p is string) opp.Add((string)p);
                string theirTeam = Web.Str(them, "team");
                string vs = "vs " + (opp.Count > 0 ? string.Join(", ", opp) : theirTeam.Length > 0 ? theirTeam : "?");
                int sw = Measure(g, score, bold);
                Text(g, score, bold, new Rectangle(tx, r.Y + Ui.S(8), sw + 2, bold.Height), Ui.Text);
                Text(g, vs, bold, new Rectangle(tx + sw + Ui.S(14), r.Y + Ui.S(8), r.Right - tx - sw - Ui.S(170), bold.Height), Ui.Text);
                string team = Web.Str(mine, "team");
                string teams = team.Length > 0 && theirTeam.Length > 0 ? team + " v " + theirTeam + " · " : team.Length > 0 ? "as " + team + " · " : "";
                string tail = teams + Web.Str(m, "mode") + (Web.Bool(m, "shootout") ? " · shootout" : Web.Bool(m, "overtime") ? " · overtime" : "");
                if (outcome == "no result" && Web.Str(m, "note").Length > 0) tail += " · " + Web.Str(m, "note");
                Text(g, tail, small, new Rectangle(tx, r.Y + Ui.S(8) + bold.Height, r.Right - tx - Ui.S(170), small.Height), Ui.Dim);
                string when = Web.Ago(Web.Time(m, "endedAt") ?? Web.Time(m, "startedAt"));
                int right = r.Right - Ui.S(14);
                if (hasStats)
                {
                    // A small arrow says the row opens; the whole row is the button.
                    var arrow = new Rectangle(right - Ui.S(16), head.Y, Ui.S(16), head.Height);
                    TextRenderer.DrawText(g, open ? "\u2303" : "\u2304", badgeFont, arrow, Hot(head) ? Ui.Text : Ui.Muted, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    right -= Ui.S(28);
                }
                Text(g, when, small, new Rectangle(right - Ui.S(120), head.Y + (head.Height - small.Height) / 2, Ui.S(120), small.Height), Ui.Muted, TextFormatFlags.Right);
            }
            if (open)
            {
                var sides2 = Web.Items(m, "sides");
                string home = sides2.Count > 0 && Web.Str(sides2[0], "team").Length > 0 ? Web.Str(sides2[0], "team") : "Home";
                string away = sides2.Count > 1 && Web.Str(sides2[1], "team").Length > 0 ? Web.Str(sides2[1], "team") : "Away";
                BoxScore(g, saved, new Rectangle(r.X + Ui.S(18), head.Bottom, r.Width - Ui.S(36), r.Bottom - head.Bottom - Ui.S(14)), home, away);
            }
            return r.Bottom;
        }

        // ----- a finished game's saved stats (the website's "Game stats") ---------------------------

        // The rows of the team stats: label and the two values as text, plus the raw pair for the share bar.
        static List<Tuple<string, string, string, double[]>> StatRows(Dictionary<string, object> values)
        {
            var rows = new List<Tuple<string, string, string, double[]>>();
            Func<string, double[]> pair = key => { var a = Web.Arr(values, key); return a.Count == 2 ? new[] { Convert.ToDouble(a[0], CultureInfo.InvariantCulture), Convert.ToDouble(a[1], CultureInfo.InvariantCulture) } : null; };
            Action<string, string, bool> count = delegate(string label, string key, bool share)
            {
                var v = pair(key);
                if (v != null) rows.Add(Tuple.Create(label, ((int)v[0]).ToString(), ((int)v[1]).ToString(), share ? v : null));
            };
            count("Shots", "shots", true);
            count("Hits", "hits", true);
            count("Blocked shots", "blocked", true);
            var passes = pair("passes"); var done = pair("passesDone");
            if (passes != null && done != null)
                rows.Add(Tuple.Create("Passing", Pct(done[0], passes[0]), Pct(done[1], passes[1]), (double[])null));
            count("Faceoffs won", "faceoffs", true);
            var attack = pair("attack");
            if (attack != null) rows.Add(Tuple.Create("Time on attack", Clock(attack[0]), Clock(attack[1]), attack));
            var pim = pair("pim"); // seconds: a minor is 120
            if (pim != null) rows.Add(Tuple.Create("Penalty minutes", Minutes(pim[0]), Minutes(pim[1]), (double[])null));
            var ppg = pair("ppGoals"); var ppc = pair("ppChances");
            if (ppg != null && ppc != null) rows.Add(Tuple.Create("Power plays", (int)ppg[0] + "/" + (int)ppc[0], (int)ppg[1] + "/" + (int)ppc[1], (double[])null));
            return rows;
        }

        static string Pct(double done, double tried) { return tried > 0 ? (Math.Round(1000 * done / tried) / 10).ToString(CultureInfo.InvariantCulture) + "%" : "\u2013"; }
        static string Clock(double seconds) { int s = (int)Math.Round(seconds); return s / 60 + ":" + (s % 60).ToString("00"); }
        static string Minutes(double seconds) { return seconds % 60 == 0 ? ((int)(seconds / 60)).ToString() : Clock(seconds); }
        static string Period(int p) { return p == 0 ? "1st" : p == 1 ? "2nd" : p == 2 ? "3rd" : p == 3 ? "OT" : "OT" + (p - 2); }
        static string GameClock(int ticks) { int sec = ticks / 30; return sec < 60 ? sec + "." + (ticks / 3 % 10) : sec / 60 + ":" + (sec % 60).ToString("00"); }

        int BoxScoreHeight(Graphics g, Dictionary<string, object> saved)
        {
            int rows = StatRows(Web.Obj(saved, "values") ?? new Dictionary<string, object>()).Count;
            int goals = Web.Arr(saved, "goals").Count;
            bool beside = Width - Ui.S(64) >= Ui.S(620);
            int statsH = rows > 0 ? Ui.S(30) + rows * Ui.S(26) : 0;
            int goalsH = goals > 0 ? Ui.S(30) + goals * Ui.S(24) : 0;
            return Ui.S(8) + (beside ? Math.Max(statsH, goalsH) : statsH + (statsH > 0 && goalsH > 0 ? Ui.S(14) : 0) + goalsH) + Ui.S(16);
        }

        void BoxScore(Graphics g, Dictionary<string, object> saved, Rectangle area, string home, string away)
        {
            using (var line = new Pen(Color.FromArgb(18, 255, 255, 255))) g.DrawLine(line, area.X, area.Y, area.Right, area.Y);
            var rows = StatRows(Web.Obj(saved, "values") ?? new Dictionary<string, object>());
            var goals = Web.Arr(saved, "goals");
            bool beside = area.Width >= Ui.S(620);
            int statsW = beside && goals.Count > 0 ? area.Width * 58 / 100 : area.Width;
            int y = area.Y + Ui.S(12);
            using (var label = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            using (var cell = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            using (var small = new Font("Segoe UI", 9f))
            {
                int statsBottom = y;
                if (rows.Count > 0)
                {
                    int vw = Ui.S(70);
                    Text(g, home.ToUpperInvariant(), label, new Rectangle(area.X, y, statsW / 2 - Ui.S(8), label.Height), Ui.Muted);
                    Text(g, away.ToUpperInvariant(), label, new Rectangle(area.X + statsW / 2 + Ui.S(8), y, statsW / 2 - Ui.S(8), label.Height), Ui.Muted, TextFormatFlags.Right);
                    int ry = y + Ui.S(30);
                    foreach (var row in rows)
                    {
                        Text(g, row.Item2, cell, new Rectangle(area.X, ry, vw, cell.Height), Ui.Text);
                        Text(g, row.Item3, cell, new Rectangle(area.X + statsW - vw, ry, vw, cell.Height), Ui.Text, TextFormatFlags.Right);
                        var mid = new Rectangle(area.X + vw, ry, statsW - vw * 2, small.Height);
                        Text(g, row.Item1, small, mid, Ui.Muted, TextFormatFlags.HorizontalCenter);
                        if (row.Item4 != null && row.Item4[0] + row.Item4[1] > 0)
                        {
                            // The home team's share, as the game's stats screen draws it.
                            var bar = new Rectangle(mid.X + mid.Width / 6, ry + small.Height + Ui.S(3), mid.Width * 2 / 3, Ui.S(3));
                            using (var back = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(back, bar);
                            int fill = (int)Math.Round(bar.Width * row.Item4[0] / (row.Item4[0] + row.Item4[1]));
                            using (var front = new SolidBrush(Ui.Theme)) g.FillRectangle(front, bar.X, bar.Y, fill, bar.Height);
                        }
                        ry += Ui.S(26);
                    }
                    statsBottom = ry;
                }
                if (goals.Count > 0)
                {
                    int gx = beside && rows.Count > 0 ? area.X + statsW + Ui.S(32) : area.X;
                    int gy = beside || rows.Count == 0 ? y : statsBottom + Ui.S(14);
                    int gw = area.Right - gx;
                    Text(g, "GOALS", label, new Rectangle(gx, gy, gw, label.Height), Ui.Muted);
                    gy += Ui.S(30);
                    foreach (var item in goals)
                    {
                        var goal = Web.Arr(item);
                        if (goal.Count < 2) continue;
                        int period = Convert.ToInt32(goal[0]), ticks = Convert.ToInt32(goal[1]);
                        string side = goal.Count > 2 ? goal[2] as string : null;
                        Text(g, Period(period) + " \u00B7 " + GameClock(ticks), small, new Rectangle(gx, gy, Ui.S(96), small.Height), Ui.Dim);
                        Text(g, side == "home" ? home : side == "away" ? away : "Team not known", cell, new Rectangle(gx + Ui.S(100), gy - Ui.S(1), gw - Ui.S(100), cell.Height), side == null ? Ui.Muted : Ui.Text);
                        gy += Ui.S(24);
                    }
                }
            }
        }
    }
}
