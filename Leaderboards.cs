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
    // same public answers): what all online games added up to, the Online Versus rank ladder with every
    // ranked player on it, the server's top lists as leader cards, club hockey and Online Team Play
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

        public void ShowGame(string game) { if (string.IsNullOrEmpty(game)) return; view.Game = game; band.Chosen = game; view.ScrollToTop(); band.Invalidate(); }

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
                        if (Game == null || !seen.Contains(Game))
                        {
                            // Start on the game with the most to show: Online Versus first.
                            Game = seen.Count > 0 ? seen[0] : null;
                            foreach (var server in Web.Items(stats, "servers"))
                                if (Web.Obj(server, "versus") != null) { Game = Web.Str(server, "game"); break; }
                        }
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
            if (versus != null) { any = true; y = Versus(g, versus, x, y, w); }
            else y = Records(g, x, y, w, ref any);
            foreach (var block in new[] { "chel", "otp" })
            {
                var club = Web.Obj(server, block);
                if (club == null) continue;
                bool has = Web.Items(club, "leaders").Count > 0 || Web.Items(club, "clubs").Count > 0;
                foreach (var b in Web.Items(Web.Obj(club, "ranks"), "boards")) has |= Web.Items(b, "leaders").Count > 0;
                if (!has) continue;
                any = true;
                y = Club(g, block, club, x, y, w);
            }
            y = Activity(g, x, y, w, ref any);
            if (!any) { Text(g, "No leaderboards yet for " + Games.Name(Game) + ".", Font, new Rectangle(x, y, w, Ui.S(24)), Ui.Muted); y += Ui.S(30); }

            using (var small = new Font("Segoe UI", 9f))
            {
                string linkText = "These leaderboards on crosscrease.com ↗";
                var link = new Rectangle(x, y, Measure(g, linkText, small), small.Height);
                Text(g, linkText, small, link, Hot(link) ? Ui.Text : Ui.Muted);
                string url = Web.Site + "/leaderboards/?game=" + Web.Escape(Game);
                Hit(link, delegate { try { Process.Start(url); } catch { } });
                y += small.Height;
            }
            return y;
        }

        // What every finished online game added up to: a strip of big numbers.
        int AllTime(Graphics g, Dictionary<string, object> server, int x, int y, int w)
        {
            var t = Web.Obj(server, "totals");
            int games = Web.Int(t, "gamesReported");
            var items = new List<KeyValuePair<string, string>>();
            if (games > 0)
            {
                items.Add(new KeyValuePair<string, string>(N(games), "finished games"));
                if (Web.Has(t, "goals")) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "goals")), N(Web.Int(t, "goals") / (double)games, "0.0") + " goals a game"));
                if (Web.Int(t, "overtimeGames") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "overtimeGames")), "went to overtime"));
                if (Web.Int(t, "shootouts") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "shootouts")), Web.Int(t, "shootouts") == 1 ? "shootout" : "shootouts"));
                if (Web.Int(t, "shots") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "shots")), "shots"));
                if (Web.Int(t, "saves") > 0 && Web.Int(t, "shots") > 0) items.Add(new KeyValuePair<string, string>(N(Web.Int(t, "saves") / (double)Web.Int(t, "shots"), ".000").TrimStart('0'), "save percentage"));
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
            using (var value = new Font("Segoe UI", 15f, FontStyle.Bold))
            using (var label = new Font("Segoe UI", 8.5f))
            {
                int h = Ui.S(22) + value.Height + label.Height;
                for (int i = 0; i < items.Count; i++)
                {
                    var r = new Rectangle(x + (i % columns) * (tw + gap), y + (i / columns) * (h + gap), tw, h);
                    Card(g, r, false, 9);
                    Text(g, items[i].Key, value, new Rectangle(r.X + Ui.S(14), r.Y + Ui.S(10), r.Width - Ui.S(24), value.Height), Ui.Text);
                    Text(g, items[i].Value, label, new Rectangle(r.X + Ui.S(15), r.Y + Ui.S(10) + value.Height, r.Width - Ui.S(24), label.Height), Ui.Muted);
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
            y = Heading(g, x, y, title, ranked + " ranked · " + all + (all == 1 ? " player" : " players") + " · " + N(Web.Int(versus, "ratedGames")) + " competitive games");
            var ladder = Web.Obj(versus, "ladder");
            var board = Web.Items(versus, "leaderboard");
            using (var small = new Font("Segoe UI", 9f))
                if (ladder != null)
                {
                    string intro = "Competitive games give a rating: everyone starts at " + N(Web.Int(ladder, "start")) + ", a win against an equal opponent is worth about 8 points, and a rank shows after " + Web.Int(ladder, "placementGames") + " Competitive games.";
                    var size = TextRenderer.MeasureText(g, intro, small, new Size(w, int.MaxValue), Flags | TextFormatFlags.WordBreak);
                    TextRenderer.DrawText(g, intro, small, new Rectangle(x, y - Ui.S(4), w, size.Height + 2), Ui.Muted, Flags | TextFormatFlags.WordBreak);
                    y += size.Height + Ui.S(14);
                    y = Ladder(g, ladder, board, x, y, w) + Ui.S(22);
                }

            // Leader cards: the rating ladder's top, then every top list the server sends.
            var cards = new List<LeaderCard>();
            if (board.Count > 0)
            {
                var card = new LeaderCard { Title = "Rating" };
                foreach (var r in board) card.Rows.Add(new LeaderRow { Name = Web.Str(r, "player"), Value = N(Web.Int(r, "rating")), Sub = TierName(r) });
                cards.Add(card);
            }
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
            if (cards.Count == 0)
            {
                Text(g, "No finished Online Versus games yet.", Font, new Rectangle(x, y, w, Ui.S(22)), Ui.Muted);
                return y + Ui.S(44);
            }
            y = Cards(g, cards, x, y, w) + Ui.S(26);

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
                    new Column("tier", "Rank", r => TierOrder(r), r => TierName(r)) { Width = 1.7f },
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
                y = Table(g, Game + "-versus", "Every Online Versus player", rows, columns, "tier", x, y, w) + Ui.S(34);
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
                foreach (var name in names)
                {
                    string ignored;
                    var answer = Web.Get("player?game=" + Web.Escape(game) + "&name=" + Web.Escape(name), out ignored);
                    var record = Web.Obj(answer, "record");
                    if (record != null && Web.Int(record, "games") > 0) found[name] = record;
                }
                try
                {
                    if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate
                    {
                        recordsLoading = false;
                        records[game] = found;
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

        // The rank ladder from the lowest rank to the highest: one segment per rank, the ranked players
        // as markers at their rating, and how many players hold each rank.
        int Ladder(Graphics g, Dictionary<string, object> ladder, List<Dictionary<string, object>> board, int x, int y, int w)
        {
            var tiers = Web.Items(ladder, "tiers");
            if (tiers.Count == 0) return y;
            tiers.Sort((a, b) => Web.Int(a, "min").CompareTo(Web.Int(b, "min")));
            int n = tiers.Count, segment = w / n, barH = Ui.S(12);
            int labelH;
            using (var f = new Font("Segoe UI", 8f)) labelH = f.Height;
            int barY = y + labelH * 2 + Ui.S(16); // two rows of names above the bar
            var counts = new int[n];
            Func<double, double> pos = rating =>
            {
                for (int i = n - 1; i >= 0; i--)
                {
                    int lo = Web.Int(tiers[i], "min");
                    if (rating < lo && i > 0) continue;
                    int hi = i + 1 < n ? Web.Int(tiers[i + 1], "min") : lo + 100;
                    if (i == 0) lo = Math.Min(lo, hi - 100); // the bottom rank starts at 0: draw its last 100 points
                    double t = Math.Max(0, Math.Min(1, (rating - lo) / (double)Math.Max(1, hi - lo)));
                    return x + i * segment + t * segment;
                }
                return x;
            };
            using (var small = new Font("Segoe UI", 8f))
            using (var tierFont = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            {
                // Segments, colder to warmer.
                for (int i = 0; i < n; i++)
                {
                    float t = n == 1 ? 1 : i / (float)(n - 1);
                    var color = Ui.Mix(Color.FromArgb(70, 84, 104), Ui.Mix(Ui.Theme, Color.FromArgb(245, 190, 70), 0.55f), t);
                    var r = new Rectangle(x + i * segment + (i > 0 ? Ui.S(1) : 0), barY, segment - (i > 0 ? Ui.S(1) : 0), barH);
                    using (var path = Ui.Rounded(r, Ui.F(3)))
                    using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
                    Text(g, Web.Str(tiers[i], "name"), tierFont, new Rectangle(x + i * segment, barY + barH + Ui.S(6), segment, tierFont.Height), Ui.Muted, TextFormatFlags.HorizontalCenter);
                    string from = Web.Int(tiers[i], "min") > 0 ? N(Web.Int(tiers[i], "min")) + "+" : "";
                    Text(g, from, small, new Rectangle(x + i * segment, barY + barH + Ui.S(6) + tierFont.Height, segment, small.Height), Ui.Dim, TextFormatFlags.HorizontalCenter);
                }
                foreach (var r in board)
                {
                    var tier = Web.Obj(r, "tier");
                    int index = tiers.FindIndex(t => Web.Str(t, "id") == Web.Str(tier, "id"));
                    if (index >= 0) counts[index]++;
                }
                for (int i = 0; i < n; i++)
                    if (counts[i] > 0)
                        Text(g, counts[i] + (counts[i] == 1 ? " player" : " players"), small,
                            new Rectangle(x + i * segment, barY + barH + Ui.S(6) + tierFont.Height + small.Height + Ui.S(2), segment, small.Height), Ui.Text, TextFormatFlags.HorizontalCenter);

                // Markers: an avatar on the bar per ranked player; names above where they fit.
                int a = Ui.S(22);
                var placed = new List<Rectangle>();
                var sorted = new List<Dictionary<string, object>>(board);
                sorted.Sort((p, q) => Web.Int(q, "rating").CompareTo(Web.Int(p, "rating")));
                foreach (var r in sorted)
                {
                    string name = Web.Str(r, "player");
                    int cx = (int)Math.Round(pos(Web.Int(r, "rating")));
                    var av = new Rectangle(cx - a / 2, barY + barH / 2 - a / 2, a, a);
                    using (var ring = new SolidBrush(Ui.Background)) g.FillEllipse(ring, Rectangle.Inflate(av, Ui.S(2), Ui.S(2)));
                    Ui.DrawAvatar(g, av, name, name);
                    string label = name + " " + N(Web.Int(r, "rating"));
                    int lw = Measure(g, label, small) + Ui.S(4);
                    // The row next to the bar first, the upper row when that place is taken.
                    var lr = new Rectangle(Math.Max(x, Math.Min(x + w - lw, cx - lw / 2)), y + labelH + Ui.S(6), lw, small.Height);
                    bool free = !placed.Exists(p => p.IntersectsWith(Rectangle.Inflate(lr, Ui.S(4), 0)));
                    if (!free)
                    {
                        lr.Y = y + Ui.S(2);
                        free = !placed.Exists(p => p.IntersectsWith(Rectangle.Inflate(lr, Ui.S(4), 0)));
                    }
                    if (free)
                    {
                        using (var tick = new Pen(Color.FromArgb(50, 255, 255, 255))) g.DrawLine(tick, cx, lr.Bottom + Ui.S(1), cx, av.Top - Ui.S(2));
                        placed.Add(lr);
                        Text(g, label, small, lr, Hot(av) || Hot(lr) ? Ui.Text : Ui.Muted, TextFormatFlags.HorizontalCenter);
                        Hit(lr, delegate { Open(name); });
                    }
                    Hit(av, delegate { Open(name); });
                }
                return barY + barH + Ui.S(6) + tierFont.Height + small.Height * 2 + Ui.S(4);
            }
        }

        // ----- club hockey -------------------------------------------------------------------------

        int Club(Graphics g, string block, Dictionary<string, object> club, int x, int y, int w)
        {
            string title = Web.Str(club, "title").Length > 0 ? Web.Str(club, "title") : block == "chel" ? "Club hockey" : "Online Team Play";
            var leaders = Web.Items(club, "leaders");
            var clubs = Web.Items(club, "clubs");
            y = Heading(g, x, y, title, leaders.Count + (leaders.Count == 1 ? " player" : " players") + (clubs.Count > 0 ? " · " + clubs.Count + (clubs.Count == 1 ? " club" : " clubs") : ""));
            var cards = new List<LeaderCard>();
            Action<string, string> stat = delegate(string field, string cardTitle)
            {
                var rows = leaders.FindAll(r => Web.Int(r, field) > 0);
                if (rows.Count == 0) return;
                rows.Sort((a, b) => Web.Int(b, field).CompareTo(Web.Int(a, field)));
                var card = new LeaderCard { Title = cardTitle };
                foreach (var r in rows) card.Rows.Add(new LeaderRow { Name = Web.Str(r, "player"), Value = N(Web.Int(r, field)), Sub = Web.Int(r, "games") + " GP" });
                cards.Add(card);
            };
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
                        Value = Web.Int(c, "games") > 0 ? Web.Int(c, "wins") + "-" + Web.Int(c, "losses") + "-" + Web.Int(c, "overtimeLosses") : Web.Int(c, "members") + (Web.Int(c, "members") == 1 ? " member" : " members"),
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
                y = Table(g, Game + "-" + block, "Every player", leaders, columns, "points", x, y, w) + Ui.S(34);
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

        int Cards(Graphics g, List<LeaderCard> cards, int x, int y, int w)
        {
            const int shown = 5;
            int gap = Ui.S(12), min = Ui.S(250);
            int columns = Math.Max(1, (w + gap) / (min + gap));
            int cw = (w - gap * (columns - 1)) / columns;
            using (var title = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            using (var name = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            using (var sub = new Font("Segoe UI", 8.5f))
            using (var value = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (var place = new Font("Segoe UI", 8.5f, FontStyle.Bold))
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
                    lineTop[l + 1] = lineTop[l] + head + rowH * most + Ui.S(10) + gap;
                }
                for (int i = 0; i < cards.Count; i++)
                {
                    var card = cards[i];
                    int line = i / columns;
                    var r = new Rectangle(x + (i % columns) * (cw + gap), lineTop[line], cw, lineTop[line + 1] - lineTop[line] - gap);
                    if (r.Bottom < 0 || r.Top > Height) continue;
                    Card(g, r, false, 10);
                    Text(g, card.Title.ToUpperInvariant(), title, new Rectangle(r.X + Ui.S(16), r.Y + Ui.S(15), r.Width - Ui.S(32), title.Height), Ui.Muted);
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
                        TextRenderer.DrawText(g, (k + 1).ToString(), place, pr, k < 3 && !card.Plain ? Ui.Mix(Medals[k], Color.White, 0.25f) : Ui.Dim, Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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
                        int ty = rr.Y + (rowH - name.Height - (two ? sub.Height : 0)) / 2;
                        Text(g, row.Name, name, new Rectangle(ax, ty, nameW, name.Height), Ui.Text);
                        if (two) Text(g, row.Sub, sub, new Rectangle(ax, ty + name.Height, nameW, sub.Height), Ui.Dim);
                        Text(g, row.Value, value, new Rectangle(rr.Right - Ui.S(10) - vw, rr.Y + (rowH - value.Height) / 2, vw, value.Height), k == 0 && !card.Plain ? Ui.Mix(Medals[0], Color.White, 0.2f) : Ui.Text, TextFormatFlags.Right);
                        if (!card.Clubs) { string n = row.Name; Hit(rr, delegate { Open(n); }); }
                    }
                    if (card.Rows.Count == 0)
                        Text(g, "Nobody yet.", sub, new Rectangle(r.X + Ui.S(16), r.Y + head, r.Width - Ui.S(32), sub.Height), Ui.Dim);
                }
                return lineTop[lines] - gap;
            }
        }

        // ----- sortable tables -------------------------------------------------------------------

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

        int Table(Graphics g, string id, string title, List<Dictionary<string, object>> rows, List<Column> columns, string defaultKey, int x, int y, int w)
        {
            KeyValuePair<string, bool> sort;
            if (!sorts.TryGetValue(id, out sort)) sort = new KeyValuePair<string, bool>(defaultKey, true);
            var by = columns.Find(c => c.Key == sort.Key) ?? columns[0];
            var sorted = new List<Dictionary<string, object>>(rows);
            sorted.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
            {
                int d = by.Value(a).CompareTo(by.Value(b));
                if (sort.Value) d = -d;
                return d != 0 ? d : string.Compare(Web.Str(a, "player"), Web.Str(b, "player"), StringComparison.OrdinalIgnoreCase);
            });
            using (var head = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            using (var cell = new Font("Segoe UI", 9.5f))
            using (var bold = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            using (var heading = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
            {
                Text(g, title, heading, new Rectangle(x, y, w, heading.Height), Ui.Text);
                Text(g, "Click a column to sort", head, new Rectangle(x, y + Ui.S(3), w, head.Height), Ui.Dim, TextFormatFlags.Right);
                y += heading.Height + Ui.S(10);
                int placeW = Ui.S(34), nameW = Ui.S(170), colW = Ui.S(58);
                // Columns that do not fit are left out from the right; the website has them all.
                int room = w - placeW - nameW - Ui.S(12);
                var shown = new List<Column>();
                float units = 0;
                foreach (var c in columns) { if ((units + c.Width) * colW > room) break; shown.Add(c); units += c.Width; }
                if (shown.Count == 0) { shown.Add(columns[0]); units = columns[0].Width; }
                if (!shown.Contains(by)) { units += by.Width - shown[shown.Count - 1].Width; shown[shown.Count - 1] = by; }
                colW = (int)Math.Min(Ui.S(84), room / Math.Max(1f, units));
                int rowH = Ui.S(34);
                var box = new Rectangle(x, y, w, rowH * (1 + Math.Min(sorted.Count, expanded.Contains(id) ? sorted.Count : TableRows)) + Ui.S(6));
                Card(g, box, false, 7);
                // Header.
                int cx = x + placeW + nameW;
                Text(g, "#", head, new Rectangle(x + Ui.S(12), y, placeW, rowH), Ui.Dim, TextFormatFlags.VerticalCenter);
                Text(g, "Player", head, new Rectangle(x + placeW, y, nameW, rowH), Ui.Muted, TextFormatFlags.VerticalCenter);
                foreach (var c in shown)
                {
                    int cw = (int)(colW * c.Width);
                    var hr = new Rectangle(cx, y, cw, rowH);
                    bool active = c == by;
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
                        string name = Web.Str(row, "player");
                        int a = Ui.S(22);
                        Ui.DrawAvatar(g, new Rectangle(x + placeW, y + (rowH - a) / 2, a, a), name, name);
                        Text(g, name, bold, new Rectangle(x + placeW + a + Ui.S(8), y, nameW - a - Ui.S(14), rowH), Ui.Text, TextFormatFlags.VerticalCenter);
                        cx = x + placeW + nameW;
                        foreach (var c in shown)
                        {
                            int cw = (int)(colW * c.Width);
                            Text(g, c.Show(row), c == by ? bold : cell, new Rectangle(cx, y, cw - Ui.S(10), rowH), c == by ? Ui.Text : Ui.Mix(Ui.Text, Ui.Muted, 0.4f), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                            cx += cw;
                        }
                        Hit(rr, delegate { Open(name); });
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
                    Text(g, (columns.Count - shown.Count) + " more columns on a wider window", head, new Rectangle(x, y + Ui.S(8), w / 2, head.Height), Ui.Dim);
                if (columns.Count > shown.Count) y += Ui.S(8) + head.Height;
            }
            return y;
        }

        protected override void Dispose(bool disposing) { if (disposing) poll.Dispose(); base.Dispose(disposing); }
    }
}
