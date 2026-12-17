using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // The Leaderboards page: per game, everything crosscrease.com's Leaderboards page shows (from the
    // same public answers): what all online games added up to, the Online Versus rank leaderboard (a table of
    // the ranked players by rating), the server's top lists as leader cards, club hockey and Online Team Play
    // leaders, and full tables that sort by any column. A click on a player opens their stats.
    sealed class LeaderboardsPage : Control
    {
        readonly PageBand band = new PageBand { Dock = DockStyle.Top, Title = "Leaderboards", Label = "Synced with crosscrease.com" };
        readonly LeaderboardView view = new LeaderboardView { Dock = DockStyle.Fill };
        public event EventHandler<StatsEventArgs> PlayerClicked;

        public LeaderboardsPage()
        {
            Controls.Add(view);
            Controls.Add(band);
            band.ChipChosen += delegate(object s, ChipEventArgs e) { view.Game = e.Key; band.Chosen = e.Key; band.Invalidate(); view.ScrollToTop(); };
            view.GamesSeen += delegate
            {
                band.Chips.Clear();
                foreach (var game in view.GameIds) band.Chips.Add(new KeyValuePair<string, string>(game, Games.Name(game)));
                band.Chosen = view.Game;
                band.Invalidate();
            };
            view.PlayerClicked += delegate(object s, StatsEventArgs e) { if (PlayerClicked != null) PlayerClicked(this, e); };
        }

        public bool Active { set { view.Active = value; if (value) band.Invalidate(); } }

        protected override void OnPaintBackground(PaintEventArgs e) { e.Graphics.Clear(Ui.Background); }
    }

    sealed class LeaderboardView : Canvas
    {
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 30000 };
        Dictionary<string, object> stats, players;
        string error;
        bool loading;
        public string Game;
        public readonly List<string> GameIds = new List<string>();
        public event EventHandler GamesSeen;
        public event EventHandler<StatsEventArgs> PlayerClicked;
        // Per table: the column it is sorted by, and whether high values come first.
        readonly Dictionary<string, KeyValuePair<string, bool>> sorts = new Dictionary<string, KeyValuePair<string, bool>>();
        readonly HashSet<string> expanded = new HashSet<string>();
        // For a game whose server sends no Online Versus block: each player's record of online games
        // (public/player), fetched once a minute at most.
        readonly Dictionary<string, Dictionary<string, Dictionary<string, object>>> records = new Dictionary<string, Dictionary<string, Dictionary<string, object>>>();
        readonly Dictionary<string, DateTime> recordsLoaded = new Dictionary<string, DateTime>();
        bool recordsLoading;
        // Per game: every player's Online Versus block (with "player" added) once they have rating
        // points. The server's leaderboard lists only players past their placement games.
        readonly Dictionary<string, List<Dictionary<string, object>>> rated = new Dictionary<string, List<Dictionary<string, object>>>();
        readonly Dictionary<string, string> modes = new Dictionary<string, string>();
        readonly Dictionary<string, int> columnStarts = new Dictionary<string, int>();
        const int TableRows = 25;

        public LeaderboardView() { poll.Tick += delegate { Load(); }; }

        public bool Active { set { if (value) { Load(); poll.Start(); } else poll.Stop(); } }

        void Load()
        {
            if (loading) return;
            loading = true;
            new Thread(delegate()
            {
                string e1, e2;
                var s = Web.Get("stats", out e1);
                var p = Web.Get("players", out e2);
                try
                {
                    if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate
                    {
                        loading = false;
                        if (s != null) stats = s;
                        if (p != null) players = p;
                        error = s == null ? e1 : null;
                        var seen = new List<string>();
                        foreach (var server in Web.Items(stats, "servers")) seen.Add(Web.Str(server, "game"));
                        seen = Games.Sorted(seen);
                        if (Game == null || !seen.Contains(Game))
                        {
                            // Start on the game with the most to show: Online Versus first.
                            Game = seen.Count > 0 ? seen[0] : null;
                            foreach (var server in Games.Sorted(Web.Items(stats, "servers")))
                                if (Web.Obj(server, "versus") != null || Web.Obj(server, "versusRecords") != null) { Game = Web.Str(server, "game"); break; }
                        }
                        var current = Web.Items(stats, "servers").Find(sv => Web.Str(sv, "game") == Game);
                        if (current != null && players != null && Web.Obj(current, "versusRecords") == null)
                            LoadRecords(Game);
                        {
                            GameIds.Clear();
                            GameIds.AddRange(seen);
                            if (GamesSeen != null) GamesSeen(this, EventArgs.Empty);
                        }
                        Invalidate();
                    });
                }
                catch (InvalidOperationException) { }
            }) { IsBackground = true }.Start();
        }

        void Open(string name)
        {
            if (PlayerClicked != null && !string.IsNullOrEmpty(name)) PlayerClicked(this, new StatsEventArgs { Game = Game, Name = name });
        }

        static string N(int value) { return value.ToString("#,0", CultureInfo.InvariantCulture); }
        static string N(double value, string format) { return value.ToString(format, CultureInfo.InvariantCulture); }

        // ----- page ------------------------------------------------------------------------------

        protected override int PaintContent(Graphics g, int y)
        {
            int pad = Ui.S(32), x = pad, w = Width - pad * 2;
            y += Ui.S(22);
            var server = Web.Items(stats, "servers").Find(s => Web.Str(s, "game") == Game);
            if (server == null)
            {
                Text(g, error ?? "Loading...", Font, new Rectangle(x, y, w, Ui.S(24)), error != null ? Ui.Amber : Ui.Muted);
                return y + Ui.S(24);
            }
            bool any = false;
            y = AllTime(g, server, x, y, w);

            var versus = Web.Obj(server, "versus");
            var archive = versus == null ? Web.Obj(server, "versusRecords") : null;
            string mode = "";
            if (archive != null)
            {
                y = ModeBar(g, server, x, y, w, out mode);
                if (mode == "" || mode == "versus") y = ArchivedVersus(g, archive, x, y, w);
                any = true;
            }
            else if (versus != null) { any = true; y = Versus(g, versus, x, y, w); }
            else y = Records(g, x, y, w, ref any);
            foreach (var block in new[] { "chel", "otp" })
            {
                var club = Web.Obj(server, block);
                if (club == null || (mode != "" && mode != block)) continue;
                bool has = Web.Items(club, "leaders").Count > 0 || Web.Items(club, "clubs").Count > 0;
                foreach (var b in Web.Items(Web.Obj(club, "ranks"), "boards")) has |= Web.Items(b, "leaders").Count > 0;
                if (!has && Web.Str(club, "leagueRules").Length == 0)
                {
                    if (archive == null) continue;
                    y = Heading(g, x, y, Web.Str(club, "title"), TeamGames(club));
                    Text(g, "No public standings yet.", Font, new Rectangle(x, y, w, Ui.S(26)), Ui.Muted);
                    y += Ui.S(46);
                    continue;
                }
                any = true;
                y = Club(g, block, club, x, y, w);
            }
            if (mode == "") y = Activity(g, x, y, w, ref any);
            if (!any) { Text(g, "No leaderboards yet for " + Games.Name(Game) + ".", Font, new Rectangle(x, y, w, Ui.S(24)), Ui.Muted); y += Ui.S(30); }

            var small = Ui.Font("Segoe UI", 9f);
            {
                string linkText = "These leaderboards on crosscrease.com ↗";
                var link = new Rectangle(x, y, Measure(g, linkText, small), Ui.FontHeight(small));
                Text(g, linkText, small, link, Hot(link) ? Ui.Text : Ui.Muted);
                string url = Web.Site + "/leaderboards/?game=" + Web.Escape(Game);
                Hit(link, delegate { try { Process.Start(url); } catch { } });
                y += Ui.FontHeight(small);
            }
            return y;
        }

        int ModeBar(Graphics g, Dictionary<string, object> server, int x, int y, int w, out string mode)
        {
            if (!modes.TryGetValue(Game, out mode) || (mode != "versus" && Web.Obj(server, mode) == null)) mode = "";
            int left = x;
            var font = Ui.Font("Segoe UI Semibold", 10f, FontStyle.Bold);
            foreach (string key in new[] { "", "versus", "chel", "otp" })
            {
                string label = key == "" ? "All modes" : key == "versus" ? "Online Versus" : Web.Str(Web.Obj(server, key), "title");
                if (label.Length == 0) continue;
                int width = Math.Min(w, Measure(g, label, font) + Ui.S(32));
                if (left > x && left + width > x + w) { left = x; y += Ui.S(42); }
                var rect = new Rectangle(left, y, width, Ui.S(34));
                bool chosen = key == mode;
                using (var path = Ui.Rounded(rect, Ui.F(8)))
                using (var brush = new SolidBrush(chosen ? Ui.Theme : Color.FromArgb(Hot(rect) ? 48 : 22, Color.White)))
                    g.FillPath(brush, path);
                Text(g, label, font, rect, chosen && Ui.Luma(Ui.Theme) > 0.55f ? Ui.Background : Ui.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                string target = key;
                Hit(rect, delegate { modes[Game] = target; ScrollToTop(); });
                left += width + Ui.S(8);
            }
            return y + Ui.S(56);
        }

        int ArchivedVersus(Graphics g, Dictionary<string, object> data, int x, int y, int w)
        {
            var rows = Web.Items(data, "rows");
            int finals = Web.Int(data, "games"), count = Web.Int(data, "players");
            y = Heading(g, x, y, "Online Versus", N(finals) + (finals == 1 ? " final" : " finals") +
                " · " + N(count) + (count == 1 ? " player" : " players"));
            if (rows.Count == 0)
            {
                Text(g, "No public Online Versus records yet.", Font, new Rectangle(x, y, w, Ui.S(26)), Ui.Muted);
                return y + Ui.S(46);
            }
            var cards = new List<LeaderCard>();
            AddLeaders(cards, rows, "wins", "Wins");
            AddLeaders(cards, rows, "goalsFor", "Goals");
            AddLeaders(cards, rows, "shots", "Shots");
            AddLeaders(cards, rows, "hits", "Hits");
            AddLeaders(cards, rows, "games", "Games played");
            AddLeaders(cards, rows, "faceoffs", "Faceoffs won");
            AddLeaders(cards, rows, "blocked", "Blocked shots");
            AddLeaders(cards, rows, "passesDone", "Completed passes");
            if (cards.Count > 0) y = Cards(g, cards, x, y, w) + Ui.S(24);
            var columns = new List<Column> {
                Count("games", "GP"), Count("wins", "W"), Count("losses", "L"), Count("overtimeLosses", "OTL"),
                Count("goalsFor", "GF"), Count("goalsAgainst", "GA"),
                new Column("diff", "+/-", r => Web.Int(r, "goalsFor") - Web.Int(r, "goalsAgainst"),
                    r => Signed(Web.Int(r, "goalsFor") - Web.Int(r, "goalsAgainst"))),
                Count("shots", "SOG"), Count("hits", "Hits"), Count("blocked", "BS"), Count("faceoffs", "FOW"),
                Count("passesDone", "Passes")
            };
            columns.RemoveAll(c => c.Field != null && !rows.Exists(r => Web.Has(r, c.Field)));
            return Table(g, Game + "-records-vs", "Online Versus standings", rows, columns, "wins", x, y, w) + Ui.S(34);
        }

        int AllTime(Graphics g, Dictionary<string, object> server, int x, int y, int w)
        {
            var t = Web.Obj(server, "totals");
            int games = Web.Int(t, "gamesReported");
            var items = new List<KeyValuePair<string, string>>();
            if (Web.Has(server, "gamesPlayed"))
                items.Add(new KeyValuePair<string, string>(N(Web.Int(server, "gamesPlayed")), "games played"));
            if (Web.Has(t, "gamesReported"))
                items.Add(new KeyValuePair<string, string>(N(games), "finished games"));
            if (games > 0)
            {
                if (Web.Has(t, "goals"))
                {
                    items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "goals")), "goals"));
                    items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "goals") / (double)games, "0.0"), "goals per game"));
                }
                if (Web.Int(t, "overtimeGames") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "overtimeGames")), "went to overtime"));
                if (Web.Int(t, "shootouts") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "shootouts")), Web.Int(t, "shootouts") == 1 ? "shootout" : "shootouts"));
                if (Web.Int(t, "shots") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "shots")), "shots"));
                if (Web.Has(t, "saves")) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "saves")), "saves"));
                if (Web.Has(t, "faceoffsWon")) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "faceoffsWon")), "faceoffs won"));
                if (Web.Has(t, "saves") && Web.Int(t, "shots") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "saves") / (double)Web.Int(t, "shots"), "0.000"), "save percentage"));
                if (Web.Int(t, "hits") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "hits")), "hits"));
                if (Web.Int(t, "passes") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "passes")), "passes"));
            }
            if (Web.Int(server, "playersSeen") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(server, "playersSeen")), "players seen"));
            if (Web.Int(server, "peakPlayers") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(server, "peakPlayers")), "most online at once"));
            if (items.Count == 0) return y;
            y = Heading(g, x, y, "All time", Games.Name(Game));
            int gap = Ui.S(10), min = Ui.S(140);
            int columns = Math.Max(1, Math.Min(items.Count, (w + gap) / (min + gap)));
            int tw = (w - gap * (columns - 1)) / columns;
            var value = Ui.Font("Segoe UI", 15f, FontStyle.Bold);
            var label = Ui.Font("Segoe UI", 8.5f);
            {
                int h = Ui.S(22) + Ui.FontHeight(value) + Ui.FontHeight(label);
                for (int i = 0; i < items.Count; i++)
                {
                    var r = new Rectangle(x + (i % columns) * (tw + gap), y + (i / columns) * (h + gap), tw, h);
                    Card(g, r, false, 9);
                    Text(g, items[i].Key, value, new Rectangle(r.X + Ui.S(14), r.Y + Ui.S(10), r.Width - Ui.S(24), Ui.FontHeight(value)), Ui.Text);
                    Text(g, items[i].Value, label, new Rectangle(r.X + Ui.S(15), r.Y + Ui.S(10) + Ui.FontHeight(value), r.Width - Ui.S(24), Ui.FontHeight(label)), Ui.Muted);
                }
                y += ((items.Count + columns - 1) / columns) * (h + gap) - gap;
            }
            return y + Ui.S(34);
        }

        // ----- Online Versus ---------------------------------------------------------------------

        int Versus(Graphics g, Dictionary<string, object> versus, int x, int y, int w)
        {
            string title = Web.Str(versus, "title").Length > 0 ? Web.Str(versus, "title") : "Online Versus";
            int ranked = Web.Int(versus, "rankedPlayers"), all = Web.Int(versus, "players");
            var ladder = Web.Obj(versus, "ladder");
            var board = Web.Items(versus, "leaderboard");
            // A server may rate Online Versus games without a rank ladder: then there are no ranks (tiers),
            // only the rating.
            bool tiers = ladder != null || board.Exists(r => Web.Obj(r, "tier") != null);
            int ratedGames = Web.Int(versus, "ratedGames");
            y = Heading(g, x, y, title, tiers
                ? ranked + " ranked · " + all + (all == 1 ? " player" : " players") + " · " + N(ratedGames) + " competitive games"
                : all + (all == 1 ? " player" : " players") + " · " + N(ratedGames) + (ratedGames == 1 ? " rated game" : " rated games"));
            var small = Ui.Font("Segoe UI", 9f);
            {
                string intro = null;
                if (ladder != null)
                {
                    int k = Web.Int(ladder, "k");
                    intro = "Competitive games give a rating: everyone starts at " + N(Web.Int(ladder, "start"))
                        + (k > 0 ? ", a win against an equal opponent is worth about " + N(k / 2) + " points" : "")
                        + ", and a rank shows after " + Web.Int(ladder, "placementGames") + " Competitive games.";
                }
                else if (board.Count > 0)
                    intro = "Every finished Online Versus game changes both players' rating: a win adds points, a loss takes them away, and beating a higher-rated player is worth more.";
                if (intro != null)
                {
                    var size = TextRenderer.MeasureText(intro, small, new Size(w, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.WordBreak);
                    DrawText(g, intro, small, new Rectangle(x, y - Ui.S(4), w, size.Height + 2), Ui.Muted, Flags | TextFormatFlags.WordBreak);
                    y += size.Height + Ui.S(14);
                }
            }

            // The rank leaderboard: a regular table of every player with rating points, highest first
            // (sortable like the others); then every top list the server sends. The ranked players come
            // with the stats; the ones still in their placement games are looked up player by player.
            if (players != null) LoadRecords(Game);
            List<Dictionary<string, object>> extra;
            if (rated.TryGetValue(Game, out extra))
            {
                var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in board) listed.Add(Web.Str(row, "player"));
                board = new List<Dictionary<string, object>>(board);
                foreach (var row in extra) if (listed.Add(Web.Str(row, "player"))) board.Add(row);
            }
            if (board.Count > 0)
            {
                var columns = new List<Column>
                {
                    Count("rating", "Rating"),
                    Count("peakRating", "Best"),
                    Count("ratedGames", "GP"), Count("ratedWins", "W"), Count("ratedLosses", "L"), Count("ratedOvertimeLosses", "OTL"),
                    Count("goalsFor", "GF"), Count("goalsAgainst", "GA"),
                    new Column("streak", "Streak", r => Web.Int(r, "streak"), r => Streak(Web.Int(r, "streak"))),
                };
                if (tiers) columns.Insert(0, new Column("tier", "Rank", r => TierOrder(r), r => TierName(r)) { Width = 1.7f });
                y = Table(g, Game + "-ranks", tiers ? "Rank leaderboard" : "Rating leaderboard", board, columns, "rating", x, y, w) + Ui.S(26);
            }
            var cards = new List<LeaderCard>();
            foreach (var top in Web.Items(versus, "top"))
            {
                var list = Web.Items(top, "players");
                if (list.Count == 0) continue;
                string stat = Web.Str(top, "stat");
                var card = new LeaderCard { Title = Web.Str(top, "title") };
                foreach (var r in list)
                {
                    int games = Web.Int(r, "games");
                    card.Rows.Add(new LeaderRow { Name = Web.Str(r, "player"), Value = VersusValue(stat, Web.Num(r, "value")), Sub = games + (games == 1 ? " game" : " games") });
                }
                cards.Add(card);
            }
            if (cards.Count == 0 && board.Count == 0)
            {
                Text(g, "No finished Online Versus games yet.", Font, new Rectangle(x, y, w, Ui.S(22)), Ui.Muted);
                return y + Ui.S(44);
            }
            if (cards.Count > 0) y = Cards(g, cards, x, y, w) + Ui.S(14);
            y += Ui.S(12);

            // Every player with Online Versus games, from the website's player list.
            var rows = new List<Dictionary<string, object>>();
            var entry = Web.Items(players, "games").Find(gm => Web.Str(gm, "game") == Game);
            bool detailed = false;
            foreach (var p in Web.Items(entry, "players"))
            {
                var v = Web.Obj(p, "versus");
                if (v == null || Web.Int(v, "games") == 0) continue;
                var row = new Dictionary<string, object>(v);
                row["player"] = Web.Str(p, "name");
                rows.Add(row);
                detailed |= Web.Int(v, "detailedGames") > 0;
            }
            if (rows.Count > 0)
            {
                var columns = new List<Column>
                {
                    Count("rating", "Rating"), Count("peakRating", "Best"),
                    Count("games", "GP"), Count("wins", "W"), Count("losses", "L"), Count("overtimeLosses", "OTL"),
                    Rate("winPercent", "Win%", "0.#", "%"),
                    Count("goalsFor", "GF"), Count("goalsAgainst", "GA"),
                    new Column("goalDifference", "+/-", r => Web.Int(r, "goalDifference"), r => Signed(Web.Int(r, "goalDifference"))),
                    Rate("goalsPerGame", "GF/G", "0.00", ""),
                    Rate("goalsAgainstPerGame", "GA/G", "0.00", "", false),
                    Count("shutouts", "SO"), Count("bestWinStreak", "Best run"),
                    new Column("streak", "Streak", r => Web.Int(r, "streak"), r => Streak(Web.Int(r, "streak"))),
                };
                if (detailed)
                {
                    columns.Add(Count("shots", "S")); columns.Add(Rate("shotPercent", "S%", "0.#", "%"));
                    columns.Add(Count("hits", "Hits")); columns.Add(Count("blockedShots", "BS"));
                    columns.Add(Count("penaltyMinutes", "PIM")); columns.Add(Count("powerPlayGoals", "PPG"));
                    columns.Add(Rate("faceoffPercent", "FO%", "0.#", "%")); columns.Add(Rate("passPercent", "Pass%", "0.#", "%"));
                }
                if (tiers) columns.Insert(0, new Column("tier", "Rank", r => TierOrder(r), r => TierName(r)) { Width = 1.7f });
                y = Table(g, Game + "-versus", "Every Online Versus player", rows, columns, tiers ? "tier" : "rating", x, y, w) + Ui.S(34);
            }
            return y;
        }

        // ----- records of online games (games without an Online Versus block) ---------------------

        void LoadRecords(string game)
        {
            DateTime at;
            if (recordsLoading || recordsLoaded.TryGetValue(game, out at) && DateTime.UtcNow - at < TimeSpan.FromMinutes(1)) return;
            var entry = Web.Items(players, "games").Find(gm => Web.Str(gm, "game") == game);
            var names = new List<string>();
            foreach (var p in Web.Items(entry, "players")) if (Web.Int(p, "games") > 0 && names.Count < 60) names.Add(Web.Str(p, "name"));
            recordsLoading = true;
            new Thread(delegate()
            {
                var found = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                var withPoints = new List<Dictionary<string, object>>();
                // Looked up a few at a time, in parallel: a page of players takes about a second.
                var answers = new Dictionary<string, object>[names.Count];
                int next = -1;
                var workers = new List<Thread>();
                for (int t = 0; t < Math.Min(6, names.Count); t++)
                {
                    var worker = new Thread(delegate()
                    {
                        int i;
                        while ((i = Interlocked.Increment(ref next)) < names.Count)
                        {
                            string ignored;
                            answers[i] = Web.Get("player?game=" + Web.Escape(game) + "&name=" + Web.Escape(names[i]), out ignored);
                        }
                    }) { IsBackground = true };
                    workers.Add(worker);
                    worker.Start();
                }
                foreach (var worker in workers) worker.Join();
                for (int n = 0; n < names.Count; n++)
                {
                    string name = names[n];
                    var answer = answers[n];
                    var record = Web.Obj(answer, "record");
                    if (record != null && Web.Int(record, "games") > 0) found[name] = record;
                    var versus = Web.Obj(Web.Obj(answer, "player"), "versus");
                    if (versus != null && Web.Int(versus, "ratedGames") > 0)
                    {
                        var row = new Dictionary<string, object>(versus);
                        row["player"] = Web.Str(answer, "name").Length > 0 ? Web.Str(answer, "name") : name;
                        withPoints.Add(row);
                    }
                }
                try
                {
                    if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate
                    {
                        recordsLoading = false;
                        records[game] = found;
                        rated[game] = withPoints;
                        recordsLoaded[game] = DateTime.UtcNow;
                        Invalidate();
                    });
                }
                catch (InvalidOperationException) { }
            }) { IsBackground = true }.Start();
        }

        int Records(Graphics g, int x, int y, int w, ref bool any)
        {
            if (players == null) return y;
            LoadRecords(Game);
            Dictionary<string, Dictionary<string, object>> found;
            if (!records.TryGetValue(Game, out found)) return y;
            if (found.Count == 0) return y;
            any = true;
            var rows = new List<Dictionary<string, object>>();
            foreach (var pair in found)
            {
                var r = new Dictionary<string, object>(pair.Value);
                int games = Web.Int(r, "games"), gf = Web.Int(r, "goalsFor"), ga = Web.Int(r, "goalsAgainst");
                r["player"] = pair.Key;
                r["goalDifference"] = gf - ga;
                r["winPercent"] = games > 0 ? 100.0 * Web.Int(r, "wins") / games : 0.0;
                r["goalsPerGame"] = games > 0 ? gf / (double)games : 0.0;
                r["goalsAgainstPerGame"] = games > 0 ? ga / (double)games : 0.0;
                rows.Add(r);
            }
            y = Heading(g, x, y, "Online games", rows.Count + (rows.Count == 1 ? " player" : " players") + " with results");
            var cards = new List<LeaderCard>();
            Action<string, string, Func<Dictionary<string, object>, double>, Func<Dictionary<string, object>, string>, int> card = delegate(string title, string key, Func<Dictionary<string, object>, double> value, Func<Dictionary<string, object>, string> show, int minGames)
            {
                var list = rows.FindAll(r => Web.Int(r, "games") >= minGames);
                if (list.Count == 0) return;
                list.Sort((a, b) => value(b).CompareTo(value(a)));
                var c = new LeaderCard { Title = title };
                foreach (var r in list) { int games = Web.Int(r, "games"); c.Rows.Add(new LeaderRow { Name = Web.Str(r, "player"), Value = show(r), Sub = games + (games == 1 ? " game" : " games") }); }
                cards.Add(c);
            };
            card("Most wins", "wins", r => Web.Int(r, "wins"), r => N(Web.Int(r, "wins")), 1);
            card("Most goals", "goalsFor", r => Web.Int(r, "goalsFor"), r => N(Web.Int(r, "goalsFor")), 1);
            card("Best goal difference", "goalDifference", r => Web.Int(r, "goalDifference"), r => Signed(Web.Int(r, "goalDifference")), 1);
            card("Best win percentage", "winPercent", r => Web.Num(r, "winPercent") ?? 0, r => N(Web.Num(r, "winPercent") ?? 0, "0.#") + "%", 3);
            card("Most goals per game", "goalsPerGame", r => Web.Num(r, "goalsPerGame") ?? 0, r => N(Web.Num(r, "goalsPerGame") ?? 0, "0.00"), 3);
            card("Fewest goals against per game", "goalsAgainstPerGame", r => -(Web.Num(r, "goalsAgainstPerGame") ?? 0), r => N(Web.Num(r, "goalsAgainstPerGame") ?? 0, "0.00"), 3);
            y = Cards(g, cards, x, y, w) + Ui.S(26);
            var columns = new List<Column>
            {
                Count("games", "GP"), Count("wins", "W"), Count("losses", "L"), Count("overtimeLosses", "OTL"),
                Rate("winPercent", "Win%", "0.#", "%"),
                Count("goalsFor", "GF"), Count("goalsAgainst", "GA"),
                new Column("goalDifference", "+/-", r => Web.Int(r, "goalDifference"), r => Signed(Web.Int(r, "goalDifference"))),
                Rate("goalsPerGame", "GF/G", "0.00", ""), Rate("goalsAgainstPerGame", "GA/G", "0.00", "", false),
                Count("forfeits", "Forfeits"),
            };
            return Table(g, Game + "-records", "Every player with results", rows, columns, "wins", x, y, w) + Ui.S(34);
        }

        static string TierName(Dictionary<string, object> r)
        {
            var tier = Web.Obj(r, "tier");
            return tier != null ? Web.Str(tier, "name") : "";
        }

        // Ranked players by rating, then the unranked ones by rating.
        static double TierOrder(Dictionary<string, object> r)
        {
            var tier = Web.Obj(r, "tier");
            bool ranked = tier != null && Web.Str(tier, "id") != "unranked";
            return Web.Int(r, "rating") - (ranked ? 0 : 100000);
        }

        static string VersusValue(string stat, double? value)
        {
            if (value == null) return "–";
            if (stat.EndsWith("Percent", StringComparison.Ordinal)) return N(value.Value, "0.#") + "%";
            if (stat.EndsWith("PerGame", StringComparison.Ordinal)) return N(value.Value, "0.00");
            if (stat == "goalDifference") return Signed((int)value.Value);
            return N((int)Math.Round(value.Value));
        }

        static string Signed(int v) { return v > 0 ? "+" + v : v.ToString(CultureInfo.InvariantCulture); }
        static string Streak(int v) { return v > 0 ? "W" + v : v < 0 ? "L" + -v : "–"; }

        // ----- club hockey -------------------------------------------------------------------------

        static void AddLeaders(List<LeaderCard> cards, List<Dictionary<string, object>> leaders, string field, string cardTitle)
        {
            var rows = leaders.FindAll(r => Web.Int(r, field) > 0);
            if (rows.Count == 0) return;
            rows.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                int d = Web.Int(b, field).CompareTo(Web.Int(a, field));
                return d != 0 ? d : Web.Int(a, "rank").CompareTo(Web.Int(b, "rank"));
            });
            var card = new LeaderCard { Title = cardTitle };
            foreach (var r in rows) card.Rows.Add(new LeaderRow { Name = Web.Str(r, "player"), Value = N(Web.Int(r, field)), Sub = field == "games" ? Web.Int(r, "wins") + "-" + Web.Int(r, "losses") + "-" + Web.Int(r, "overtimeLosses")
                                    : Web.Int(r, "games") + " GP" });
            cards.Add(card);
        }

        static string TeamGames(Dictionary<string, object> club)
        {
            if (!Web.Has(club, "gamesPlayed") || !Web.Has(club, "gamesFinished")) return "";
            int played = Web.Int(club, "gamesPlayed");
            return N(played) + (played == 1 ? " game played" : " games played") + " \u00b7 " + N(Web.Int(club, "gamesFinished")) + " finished";
        }

        int Club(Graphics g, string block, Dictionary<string, object> club, int x, int y, int w)
        {
            string title = Web.Str(club, "title").Length > 0 ? Web.Str(club, "title") : block == "chel" ? "Club hockey" : "Online Team Play";
            var leaders = Web.Items(club, "leaders");
            var clubs = Web.Items(club, "clubs");
            string rules = Web.Str(club, "leagueRules");
            bool league = rules.Length > 0;
            int playerCount = league && Web.Has(club, "players") ? Web.Int(club, "players") : leaders.Count;
            int clubCount = league && Web.Has(club, "clubsCreated") ? Web.Int(club, "clubsCreated") : clubs.Count;
            y = Heading(g, x, y, title, playerCount + (playerCount == 1 ? " player" : " players") + (clubCount > 0 ? " · " + clubCount + (clubCount == 1 ? " club" : " clubs") : ""));
            string totals = TeamGames(club);
            if (totals.Length > 0)
            {
                Text(g, totals, Font, new Rectangle(x, y, w, Ui.FontHeight(Font)), Ui.Muted);
                y += Ui.FontHeight(Font) + Ui.S(12);
            }
            var cards = new List<LeaderCard>();
            Action<string, string> stat = (field, titleText) => AddLeaders(cards, leaders, field, titleText);
            if (league)
            {
                var lines = new List<string>();
                foreach (var m in Web.Items(club, "modes")) lines.Add(Web.Str(m, "mode") + " " + Web.Int(m, "finished"));
                string info = "CrossCrease League\n" + rules + "\nFinished games · " + string.Join("   ·   ", lines);
                if (leaders.Count == 0) info += "\nPlayer standings open after the first reported game.";
                if (clubs.Count == 0) info += "\nCreate a club in game to appear here.";
                var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                int height = TextRenderer.MeasureText(g, info, Font, new Size(w, int.MaxValue), flags).Height;
                TextRenderer.DrawText(g, info, Font, new Rectangle(x, y, w, height), Ui.Muted, flags);
                y += height + Ui.S(18);
                if (leaders.Count > 0)
                {
                    var ladder = new LeaderCard { Title = "Player standings" };
                    foreach (var r in leaders) ladder.Rows.Add(new LeaderRow { Name = Web.Str(r, "player"),
                        Value = N(Web.Int(r, "leaguePoints")) + " LP", Sub = Web.Str(r, "tierName") + (Web.Str(r, "currentClub").Length > 0 ? " · " + Web.Str(r, "currentClub") : "") });
                    cards.Add(ladder);
                }
                stat("blockedShots", "Blocked shots"); stat("shutouts", "Shutouts");
            }
            stat("points", "Points"); stat("goals", "Goals"); stat("assists", "Assists"); stat("wins", "Wins");
            stat("hits", "Hits"); stat("takeaways", "Takeaways"); stat("saves", "Saves"); stat("games", "Games played");
            foreach (var b in Web.Items(Web.Obj(club, "ranks"), "boards"))
            {
                var list = Web.Items(b, "leaders");
                if (list.Count == 0) continue;
                var card = new LeaderCard { Title = "Rank · " + Web.Str(b, "mode") };
                foreach (var r in list) card.Rows.Add(new LeaderRow { Name = Web.Str(r, "player"), Value = Web.Str(r, "tierName").Length > 0 ? Web.Str(r, "tierName") : N(Web.Int(r, "points")), Sub = N(Web.Int(r, "points")) + " pts" });
                cards.Add(card);
            }
            if (clubs.Count > 0)
            {
                var card = new LeaderCard { Title = "Clubs", Clubs = true };
                foreach (var c in clubs)
                    card.Rows.Add(new LeaderRow
                    {
                        Name = Web.Str(c, "club"),
                        Value = league ? N(Web.Int(c, "leaguePoints")) + " LP" : Web.Int(c, "games") > 0 ? Web.Int(c, "wins") + "-" + Web.Int(c, "losses") + "-" + Web.Int(c, "overtimeLosses") : Web.Int(c, "members") + (Web.Int(c, "members") == 1 ? " member" : " members"),
                        Sub = Web.Int(c, "games") > 0 ? Web.Int(c, "games") + " GP" : ""
                    });
                cards.Add(card);
            }
            if (cards.Count > 0) y = Cards(g, cards, x, y, w) + Ui.S(26);
            if (leaders.Count > 0)
            {
                var columns = new List<Column>
                {
                    Count("games", "GP"), Count("wins", "W"), Count("losses", "L"), Count("overtimeLosses", "OTL"),
                    Count("goals", "G"), Count("assists", "A"), Count("points", "P"),
                    new Column("ppg", "P/GP", r => PerGame(r, "points"), r => PerGame(r, "points") < 0 ? "–" : N(PerGame(r, "points"), "0.00")),
                    Count("shots", "S"),
                    new Column("shPct", "S%", r => Web.Int(r, "shots") > 0 ? 100.0 * Web.Int(r, "goals") / Web.Int(r, "shots") : -1, r => Web.Int(r, "shots") > 0 ? N(100.0 * Web.Int(r, "goals") / Web.Int(r, "shots"), "0.#") + "%" : "–"),
                    Count("hits", "Hits"), Count("blockedShots", "BS"), Count("takeaways", "TK"), Count("penaltyMinutes", "PIM"),
                    Count("hatTricks", "HT"),
                    new Column("foPct", "FO%", r => Web.Int(r, "faceoffsTaken") > 0 ? 100.0 * Web.Int(r, "faceoffsWon") / Web.Int(r, "faceoffsTaken") : -1, r => Web.Int(r, "faceoffsTaken") > 0 ? N(100.0 * Web.Int(r, "faceoffsWon") / Web.Int(r, "faceoffsTaken"), "0") + "%" : "–"),
                    new Column("toi", "TOI/GP", r => PerGame(r, "timeOnIce"), r => PerGame(r, "timeOnIce") < 0 ? "–" : Clock(PerGame(r, "timeOnIce"))),
                    new Column("svPct", "SV%", r => SavePct(r), r => SavePct(r) < 0 ? "–" : N(SavePct(r), ".000").TrimStart('0')),
                    Count("shutouts", "SO"), Count("proAmCleared", "Pro-Am"),
                };
                // A column shows when any row has its number.
                columns.RemoveAll(c => c.Field != null && !leaders.Exists(r => Web.Has(r, c.Field)));
                columns.RemoveAll(c => c.Key == "foPct" && !leaders.Exists(r => Web.Int(r, "faceoffsTaken") > 0));
                columns.RemoveAll(c => c.Key == "toi" && !leaders.Exists(r => Web.Int(r, "timeOnIce") > 0));
                columns.RemoveAll(c => c.Key == "svPct" && !leaders.Exists(r => Web.Int(r, "saves") > 0));
                columns.RemoveAll(c => c.Key == "shPct" && !leaders.Exists(r => Web.Has(r, "shots")));
                if (league) columns.InsertRange(0, LeagueColumns());
                y = Table(g, Game + "-" + block, league ? "Player standings" : "Every player", leaders, columns, league ? "leaguePoints" : "points", x, y, w) + Ui.S(34);
                var goalies = leaders.FindAll(r => Web.Int(r, "goalieGames") > 0 && Web.Has(r, "goalieSeconds"));
                if (goalies.Count > 0)
                {
                    var goalieStats = new List<Column> {
                        Count("goalieGames", "GP"), Count("goalieWins", "W"), Count("saves", "SV"), Count("goalsAgainst", "GA"),
                        new Column("sv", "SV%", r => SaveRate(r), r => SaveRate(r) < 0 ? "–" : N(SaveRate(r), "0.000")),
                        new Column("gaa", "GAA", r => AverageAgainst(r), r => Web.Int(r, "goalieSeconds") == 0 ? "–" : N(AverageAgainst(r), "0.00")) { HighFirst = false },
                        Count("shutouts", "SO") };
                    y = Table(g, Game + "-" + block + "-goalies", "Goalies", goalies, goalieStats, "saves", x, y, w) + Ui.S(30);
                }
            }
            if (clubs.Count > 0 && league)
            {
                var columns = LeagueColumns();
                columns.AddRange(new[] { Count("games", "GP"), Count("wins", "W"), Count("losses", "L"), Count("overtimeLosses", "OTL"),
                    Count("seasonPoints", "Pts"), Count("titles", "Titles"), Count("goalsFor", "GF"), Count("goalsAgainst", "GA"),
                    new Column("diff", "+/-", r => Web.Int(r, "goalsFor") - Web.Int(r, "goalsAgainst"), r => Signed(Web.Int(r, "goalsFor") - Web.Int(r, "goalsAgainst"))),
                    Count("members", "Size") });
                y = Table(g, Game + "-" + block + "-clubs", "Club standings", clubs, columns, "leaguePoints", x, y, w, true) + Ui.S(30);
            }
            return y;
        }

        static double PerGame(Dictionary<string, object> r, string field)
        {
            int games = Web.Int(r, "statGames") > 0 ? Web.Int(r, "statGames") : Web.Int(r, "games");
            return games > 0 && Web.Has(r, field) ? Web.Int(r, field) / (double)games : -1;
        }

        static double SavePct(Dictionary<string, object> r)
        {
            int shots = Web.Int(r, "saves") + Web.Int(r, "goalsAgainst");
            return shots > 0 && Web.Int(r, "saves") > 0 ? Web.Int(r, "saves") / (double)shots : -1;
        }

        static string Clock(double seconds) { int s = (int)Math.Round(seconds); return s / 60 + ":" + (s % 60).ToString("00"); }

        // The most active and the newest players, from the website's player list (every game has one).
        int Activity(Graphics g, int x, int y, int w, ref bool any)
        {
            var entry = Web.Items(players, "games").Find(gm => Web.Str(gm, "game") == Game);
            var list = Web.Items(entry, "players");
            if (list.Count == 0) return y;
            any = true;
            y = Heading(g, x, y, "Players", list.Count + " on the server");
            var cards = new List<LeaderCard>();
            var active = list.FindAll(p => Web.Int(p, "games") > 0);
            active.Sort((a, b) => Web.Int(b, "games").CompareTo(Web.Int(a, "games")));
            if (active.Count > 0)
            {
                var card = new LeaderCard { Title = "Most online games" };
                foreach (var p in active) card.Rows.Add(new LeaderRow { Name = Web.Str(p, "name"), Value = N(Web.Int(p, "games")), Sub = Web.Bool(p, "online") ? "online now" : "last on " + Web.Ago(Web.Time(p, "lastSeen")) });
                cards.Add(card);
            }
            var recent = new List<Dictionary<string, object>>(list);
            recent.Sort((a, b) => Nullable.Compare(Web.Time(b, "lastSeen"), Web.Time(a, "lastSeen")));
            var seen = new LeaderCard { Title = "Seen most recently", Plain = true };
            foreach (var p in recent) seen.Rows.Add(new LeaderRow { Name = Web.Str(p, "name"), Value = Web.Bool(p, "online") ? "now" : Web.Ago(Web.Time(p, "lastSeen")), Sub = Web.Int(p, "games") + " games" });
            cards.Add(seen);
            var newest = new List<Dictionary<string, object>>(list);
            newest.Sort((a, b) => Nullable.Compare(Web.Time(b, "joined"), Web.Time(a, "joined")));
            var joined = new LeaderCard { Title = "Newest players", Plain = true };
            foreach (var p in newest) joined.Rows.Add(new LeaderRow { Name = Web.Str(p, "name"), Value = Web.Ago(Web.Time(p, "joined")), Sub = Web.Int(p, "games") + " games" });
            cards.Add(joined);
            return Cards(g, cards, x, y, w) + Ui.S(34);
        }

        // ----- leader cards ----------------------------------------------------------------------

        sealed class LeaderRow { public string Name, Value, Sub; }
        sealed class LeaderCard
        {
            public string Title;
            public bool Clubs, Plain; // Clubs: names are clubs (no stats page); Plain: no medals
            public readonly List<LeaderRow> Rows = new List<LeaderRow>();
        }

        static readonly Color[] Medals = { Color.FromArgb(232, 190, 80), Color.FromArgb(190, 198, 210), Color.FromArgb(200, 130, 80) };

        int Cards(Graphics g, List<LeaderCard> cards, int x, int y, int w, int minHeight = 0)
        {
            const int shown = 5;
            int gap = Ui.S(12), min = Ui.S(250);
            int columns = Math.Max(1, (w + gap) / (min + gap));
            int cw = (w - gap * (columns - 1)) / columns;
            var title = Ui.Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
            var name = Ui.Font("Segoe UI Semibold", 10f, FontStyle.Bold);
            var sub = Ui.Font("Segoe UI", 8.5f);
            var value = Ui.Font("Segoe UI", 11f, FontStyle.Bold);
            var place = Ui.Font("Segoe UI", 8.5f, FontStyle.Bold);
            {
                int rowH = Ui.S(40), head = Ui.S(40);
                // Each line of cards is as tall as its longest list.
                int lines = (cards.Count + columns - 1) / columns;
                var lineTop = new int[lines + 1];
                lineTop[0] = y;
                for (int l = 0; l < lines; l++)
                {
                    int most = 1;
                    for (int i = l * columns; i < Math.Min(cards.Count, (l + 1) * columns); i++) most = Math.Max(most, Math.Min(shown, cards[i].Rows.Count));
                    lineTop[l + 1] = lineTop[l] + Math.Max(minHeight, head + rowH * most + Ui.S(10)) + gap;
                }
                for (int i = 0; i < cards.Count; i++)
                {
                    var card = cards[i];
                    int line = i / columns;
                    var r = new Rectangle(x + (i % columns) * (cw + gap), lineTop[line], cw, lineTop[line + 1] - lineTop[line] - gap);
                    if (r.Bottom < 0 || r.Top > Height) continue;
                    Card(g, r, false, 10);
                    Text(g, card.Title.ToUpperInvariant(), title, new Rectangle(r.X + Ui.S(16), r.Y + Ui.S(15), r.Width - Ui.S(32), Ui.FontHeight(title)), Ui.Muted);
                    for (int k = 0; k < Math.Min(shown, card.Rows.Count); k++)
                    {
                        var row = card.Rows[k];
                        var rr = new Rectangle(r.X + Ui.S(6), r.Y + head + k * rowH, r.Width - Ui.S(12), rowH);
                        bool hot = !card.Clubs && Hot(rr);
                        if (hot)
                            using (var path = Ui.Rounded(rr, Ui.F(7)))
                            using (var b = new SolidBrush(Color.FromArgb(16, 255, 255, 255))) g.FillPath(b, path);
                        // Place: gold, silver and bronze for the first three.
                        int pd = Ui.S(20);
                        var pr = new Rectangle(rr.X + Ui.S(8), rr.Y + (rowH - pd) / 2, pd, pd);
                        if (k < 3 && !card.Plain)
                            using (var b = new SolidBrush(Color.FromArgb(60, Medals[k]))) g.FillEllipse(b, pr);
                        DrawText(g, (k + 1).ToString(), place, pr, k < 3 && !card.Plain ? Ui.Mix(Medals[k], Color.White, 0.25f) : Ui.Dim, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        int ax = pr.Right + Ui.S(10);
                        if (!card.Clubs)
                        {
                            int a = Ui.S(26);
                            Ui.DrawAvatar(g, new Rectangle(ax, rr.Y + (rowH - a) / 2, a, a), row.Name, row.Name);
                            ax += a + Ui.S(10);
                        }
                        int vw = Math.Min(Measure(g, row.Value, value) + 2, rr.Width / 2);
                        int nameW = rr.Right - Ui.S(10) - vw - Ui.S(8) - ax;
                        bool two = !string.IsNullOrEmpty(row.Sub);
                        int ty = rr.Y + (rowH - Ui.FontHeight(name) - (two ? Ui.FontHeight(sub) : 0)) / 2;
                        Text(g, row.Name, name, new Rectangle(ax, ty, nameW, Ui.FontHeight(name)), Ui.Text);
                        if (two) Text(g, row.Sub, sub, new Rectangle(ax, ty + Ui.FontHeight(name), nameW, Ui.FontHeight(sub)), Ui.Dim);
                        Text(g, row.Value, value, new Rectangle(rr.Right - Ui.S(10) - vw, rr.Y + (rowH - Ui.FontHeight(value)) / 2, vw, Ui.FontHeight(value)), k == 0 && !card.Plain ? Ui.Mix(Medals[0], Color.White, 0.2f) : Ui.Text, TextFormatFlags.Right);
                        if (!card.Clubs) { string n = row.Name; Hit(rr, delegate { Open(n); }); }
                    }
                    if (card.Rows.Count == 0)
                        Text(g, "Nobody yet.", sub, new Rectangle(r.X + Ui.S(16), r.Y + head, r.Width - Ui.S(32), Ui.FontHeight(sub)), Ui.Dim);
                }
                return lineTop[lines] - gap;
            }
        }

        // ----- sortable tables -------------------------------------------------------------------

        static double SaveRate(Dictionary<string, object> r)
        {
            double shots = Web.Int(r, "saves") + Web.Int(r, "goalsAgainst");
            return shots > 0 ? Web.Int(r, "saves") / shots : -1;
        }

        static double AverageAgainst(Dictionary<string, object> r)
        {
            int seconds = Web.Int(r, "goalieSeconds");
            return seconds > 0 ? Web.Int(r, "goalsAgainst") * 3600.0 / seconds : double.MaxValue;
        }

        static List<Column> LeagueColumns()
        {
            return new List<Column> { Count("leaguePoints", "LP"),
                new Column("leagueTier", "Tier", r => Web.Int(r, "tier"), r => Web.Str(r, "tierName")) { Width = 1.4f } };
        }

        sealed class Column
        {
            public string Key, Head, Field;
            public Func<Dictionary<string, object>, double> Value;
            public Func<Dictionary<string, object>, string> Show;
            public bool HighFirst = true;
            public float Width = 1f;
            public Column(string key, string head, Func<Dictionary<string, object>, double> value, Func<Dictionary<string, object>, string> show)
            { Key = key; Head = head; Value = value; Show = show; }
        }

        static Column Count(string field, string head)
        {
            return new Column(field, head, r => Web.Has(r, field) ? Web.Int(r, field) : -1, r => Web.Has(r, field) ? N(Web.Int(r, field)) : "–") { Field = field };
        }

        static Column Rate(string field, string head, string format, string suffix, bool highFirst = true)
        {
            return new Column(field, head,
                r => { var v = Web.Num(r, field); return v.HasValue ? v.Value : (highFirst ? -1 : double.MaxValue); },
                r => { var v = Web.Num(r, field); return v.HasValue ? N(v.Value, format) + suffix : "–"; }) { HighFirst = highFirst };
        }

        int Table(Graphics g, string id, string title, List<Dictionary<string, object>> rows, List<Column> columns, string defaultKey, int x, int y, int w, bool clubs = false)
        {
            string labelKey = clubs ? "club" : "player";
            KeyValuePair<string, bool> sort;
            if (!sorts.TryGetValue(id, out sort)) sort = new KeyValuePair<string, bool>(defaultKey, true);
            bool byName = sort.Key == labelKey;
            var by = columns.Find(c => c.Key == sort.Key) ?? columns[0];
            var sorted = new List<Dictionary<string, object>>(rows);
            sorted.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                int d = byName ? string.Compare(Web.Str(a, labelKey), Web.Str(b, labelKey), StringComparison.OrdinalIgnoreCase)
                               : by.Value(a).CompareTo(by.Value(b));
                if (sort.Value) d = -d;
                if (d == 0 && (defaultKey == "leaguePoints" || id == Game + "-records-vs")) d = Web.Int(a, "rank").CompareTo(Web.Int(b, "rank"));
                return d != 0 ? d : string.Compare(Web.Str(a, labelKey), Web.Str(b, labelKey), StringComparison.OrdinalIgnoreCase);
            });
            var head = Ui.Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
            var cell = Ui.Font("Segoe UI", 9.5f);
            var bold = Ui.Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            var heading = Ui.Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
            {
                Text(g, title, heading, new Rectangle(x, y, w, Ui.FontHeight(heading)), Ui.Text);
                Text(g, "Click a column to sort", head, new Rectangle(x, y + Ui.S(3), w, Ui.FontHeight(head)), Ui.Dim, TextFormatFlags.Right);
                y += Ui.FontHeight(heading) + Ui.S(10);
                int placeW = Ui.S(34), nameW = Ui.S(170), colW = Ui.S(58);
                // Keep the player column fixed while paging through the remaining stats.
                int start;
                if (!columnStarts.TryGetValue(id, out start) || start >= columns.Count) start = 0;
                int room = w - placeW - nameW - Ui.S(12);
                var shown = new List<Column>();
                float units = 0;
                if (start > 0)
                {
                    float total = 0;
                    foreach (var col in columns) total += col.Width;
                    if (total * colW <= room) start = 0;
                }
                for (int i = start; i < columns.Count; i++)
                {
                    var c = columns[i];
                    if (shown.Count > 0 && (units + c.Width) * colW > room) break;
                    shown.Add(c);
                    units += c.Width;
                }
                colW = (int)Math.Min(Ui.S(84), room / Math.Max(1f, units));
                int rowH = Ui.S(34);
                var box = new Rectangle(x, y, w, rowH * (1 + Math.Min(sorted.Count, expanded.Contains(id) ? sorted.Count : TableRows)) + Ui.S(6));
                Card(g, box, false, 7);
                // Header.
                int cx = x + placeW + nameW;
                Text(g, "#", head, new Rectangle(x + Ui.S(12), y, placeW, rowH), Ui.Dim, TextFormatFlags.VerticalCenter);
                var nameHeader = new Rectangle(x + placeW, y, nameW, rowH);
                string nameLabel = clubs ? "Club" : "Player";
                Text(g, nameLabel + (byName ? (sort.Value ? " \u25be" : " \u25b4") : ""), head, nameHeader,
                    byName || Hot(nameHeader) ? Ui.Text : Ui.Muted, TextFormatFlags.VerticalCenter);
                Hit(nameHeader, delegate {
                    sorts[id] = new KeyValuePair<string, bool>(labelKey, byName && !sort.Value);
                    Invalidate();
                });
                foreach (var c in shown)
                {
                    int cw = (int)(colW * c.Width);
                    var hr = new Rectangle(cx, y, cw, rowH);
                    bool active = !byName && c == by;
                    if (active)
                        using (var b = new SolidBrush(Color.FromArgb(30, Ui.Theme))) g.FillRectangle(b, new Rectangle(cx, y + Ui.S(4), cw, box.Bottom - y - Ui.S(8)));
                    string label = c.Head + (active ? (sort.Value ? " ▾" : " ▴") : "");
                    Text(g, label, head, new Rectangle(cx, y, cw - Ui.S(10), rowH), active ? Ui.Text : Hot(hr) ? Ui.Text : Ui.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                    var col = c;
                    Hit(hr, delegate
                    {
                        // The same column again turns the order around; another starts with its best values.
                        bool down = sort.Key == col.Key ? !sort.Value : col.HighFirst;
                        sorts[id] = new KeyValuePair<string, bool>(col.Key, down);
                        Invalidate();
                    });
                    cx += cw;
                }
                using (var line = new Pen(Color.FromArgb(18, 255, 255, 255))) g.DrawLine(line, x + Ui.S(10), y + rowH, x + w - Ui.S(10), y + rowH);
                y += rowH;
                int count = expanded.Contains(id) ? sorted.Count : Math.Min(TableRows, sorted.Count);
                for (int i = 0; i < count; i++)
                {
                    var row = sorted[i];
                    var rr = new Rectangle(x + Ui.S(4), y, w - Ui.S(8), rowH);
                    if (rr.Bottom >= 0 && rr.Top <= Height)
                    {
                        if (Hot(rr))
                            using (var path = Ui.Rounded(rr, Ui.F(6)))
                            using (var b = new SolidBrush(Color.FromArgb(16, 255, 255, 255))) g.FillPath(b, path);
                        Text(g, (i + 1).ToString(), cell, new Rectangle(x + Ui.S(12), y, placeW, rowH), i < 3 ? Ui.Mix(Medals[i], Color.White, 0.25f) : Ui.Dim, TextFormatFlags.VerticalCenter);
                        string name = Web.Str(row, labelKey);
                        int a = clubs ? 0 : Ui.S(22);
                        if (!clubs) Ui.DrawAvatar(g, new Rectangle(x + placeW, y + (rowH - a) / 2, a, a), name, name);
                        Text(g, name, bold, new Rectangle(x + placeW + a + Ui.S(8), y, nameW - a - Ui.S(14), rowH), Ui.Text, TextFormatFlags.VerticalCenter);
                        cx = x + placeW + nameW;
                        foreach (var c in shown)
                        {
                            int cw = (int)(colW * c.Width);
                            Text(g, c.Show(row), c == by ? bold : cell, new Rectangle(cx, y, cw - Ui.S(10), rowH), c == by ? Ui.Text : Ui.Mix(Ui.Text, Ui.Muted, 0.4f), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                            cx += cw;
                        }
                        if (!clubs) Hit(rr, delegate { Open(name); });
                    }
                    y += rowH;
                }
                y += Ui.S(6);
                if (sorted.Count > TableRows)
                {
                    y += Ui.S(8);
                    bool open = expanded.Contains(id);
                    SmallButton(g, open ? "Show fewer" : "Show all " + sorted.Count, x + w, y, delegate { if (open) expanded.Remove(id); else expanded.Add(id); Invalidate(); });
                    y += Ui.S(32);
                }
                if (columns.Count > shown.Count)
                {
                    y += Ui.S(8);
                    int end = start + shown.Count;
                    Text(g, "Columns " + (start + 1) + "-" + end + " of " + columns.Count + "    Sorted by " + (byName ? nameLabel : by.Head),
                        head, new Rectangle(x, y, w - Ui.S(146), Ui.S(32)), Ui.Muted, TextFormatFlags.VerticalCenter);
                    SmallButton(g, end == columns.Count ? "First columns" : "More columns", x + w, y,
                        delegate { columnStarts[id] = end == columns.Count ? 0 : end; Invalidate(); });
                    y += Ui.S(32);
                }
            }
            return y;
        }

        protected override void Dispose(bool disposing) { if (disposing) poll.Dispose(); base.Dispose(disposing); }
    }
}
