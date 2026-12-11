using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CrossCrease
{
    // The launcher's friends list (right side of the window): the player's CrossCreaseNet friends with
    // where each one is, friend requests, everyone online now, and every registered player, with one
    // click to add any of them. It talks to the CrossCrease ID service with this PC's CrossCrease ID
    // (CrossCreaseNet.cs): state (friends and requests) and players (everyone; it also shows this
    // player as "in the launcher" to others while the launcher is open). Chat and challenges stay in
    // the games' F3 panel.
    sealed class FriendPerson
    {
        public string Id = "", Name = "", Status = "offline", Game = "", GameName = "", Where = "", Relation = "none";
        public bool Online { get { return Status != "offline" && Status.Length > 0; } }
    }

    sealed class FriendsSnapshot
    {
        public List<FriendPerson> Friends = new List<FriendPerson>();
        public List<FriendPerson> Incoming = new List<FriendPerson>();
        public List<FriendPerson> Outgoing = new List<FriendPerson>();
        public List<FriendPerson> OnlineNow = new List<FriendPerson>();
        public List<FriendPerson> Everyone = new List<FriendPerson>();
        public int OnlineCount, EveryoneTotal, Registered;
    }

    sealed class FriendsPanel : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        const int EM_SETCUEBANNER = 0x1501, EM_SETMARGINS = 0xD3;
        const int PollSeconds = 15; // the ID service shows "in the launcher" for 45 s after each call
        static readonly Color Crease = Color.FromArgb(140, 192, 242); // CrossCreaseNet blue
        static readonly Color Panel = Color.FromArgb(19, 21, 27);
        static readonly Color Field = Color.FromArgb(30, 33, 41);
        static readonly Color Line = Color.FromArgb(38, 42, 51);

        // Raised on the UI thread when the panel wants the CrossCreaseNet dialog (Join, Your ID) or its
        // collapse button was clicked.
        public event EventHandler JoinRequested, CloseRequested, SignedOut;
        // Incoming friend requests changed (the top bar's Friends button shows the count).
        public event EventHandler CountsChanged;

        readonly TextBox search = new TextBox();
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = PollSeconds * 1000 };
        readonly System.Windows.Forms.Timer searchDelay = new System.Windows.Forms.Timer { Interval = 350 };
        readonly ContextMenuStrip menu;
        CrossCreaseId id;
        FriendsSnapshot snap;
        List<FriendPerson> results; // search results, or null without a search
        string searchedFor = "";
        string notice = "";         // the last problem, shown above the list
        bool noticeIsError;
        bool loading, again, closing;
        int everyoneLimit = 50, generation;
        int scroll, contentHeight;
        readonly List<Row> rows = new List<Row>();
        Row hoverRow; HitKind hoverHit;
        bool refreshHover, closeHover;

        enum RowKind { Header, Person, Text, Button }
        enum HitKind { None, Row, Add, Accept, Decline, Cancel, Action }
        sealed class Row
        {
            public RowKind Kind;
            public string Text = "", Count = "";
            public FriendPerson Person;
            public string Section = ""; // friend, incoming, outgoing, other
            public Action Click;
            public int Top, Height;
        }

        public int OpenWidth { get { return Ui.S(316); } }

        public FriendsPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Panel;
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            Width = OpenWidth;
            search.BorderStyle = BorderStyle.None;
            search.BackColor = Field;
            search.ForeColor = Ui.Text;
            search.Font = new Font("Segoe UI", 10.5f);
            search.MaxLength = 32;
            search.HandleCreated += delegate
            {
                SendMessage(search.Handle, EM_SETCUEBANNER, (IntPtr)1, "Add a friend by name");
                SendMessage(search.Handle, EM_SETMARGINS, (IntPtr)3, IntPtr.Zero);
            };
            search.TextChanged += delegate { searchDelay.Stop(); searchDelay.Start(); };
            search.KeyDown += SearchKeyDown;
            Controls.Add(search);
            searchDelay.Tick += delegate { searchDelay.Stop(); RunSearch(); };
            poll.Tick += delegate { Reload(false); };
            menu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false, BackColor = Color.FromArgb(28, 31, 38), ForeColor = Ui.Text, Font = new Font("Segoe UI", 10f)
            };
        }

        // ----- data -------------------------------------------------------------------------------

        // Starts (or restarts, after sign-in or sign-out) with this PC's CrossCrease ID.
        public void Start()
        {
            id = CrossCreaseId.Load();
            generation++;
            snap = null;
            results = null;
            notice = "";
            everyoneLimit = 50;
            search.Enabled = id != null;
            poll.Stop();
            if (id != null) { poll.Start(); Reload(true); }
            Rebuild();
        }

        public int IncomingCount { get { return snap == null ? 0 : snap.Incoming.Count; } }
        public int FriendsOnline { get { int n = 0; if (snap != null) foreach (var f in snap.Friends) if (f.Online) n++; return n; } }

        // Asks the service for friends, requests and everyone; repeats once if asked again meanwhile.
        public void Reload(bool showLoading)
        {
            if (id == null || closing) return;
            if (loading) { again = true; return; }
            loading = true;
            if (showLoading && snap == null) Invalidate();
            var me = id;
            int gen = generation, limit = everyoneLimit;
            var worker = new Thread(delegate()
            {
                string error = null;
                bool signedOut = false;
                FriendsSnapshot result = null;
                try { result = Load(me, limit, out error, out signedOut); }
                catch (Exception ex) { error = ex.Message; }
                Post(delegate
                {
                    loading = false;
                    if (gen != generation) return;
                    if (signedOut) { CrossCreaseId.Remove(); Start(); if (SignedOut != null) SignedOut(this, EventArgs.Empty); return; }
                    if (result != null) { snap = result; if (notice.Length > 0 && !noticeIsError) { } else notice = ""; }
                    if (error != null) { notice = error; noticeIsError = true; }
                    Rebuild();
                    if (CountsChanged != null) CountsChanged(this, EventArgs.Empty);
                    if (again) { again = false; Reload(false); }
                });
            }) { IsBackground = true };
            worker.Start();
        }

        static FriendsSnapshot Load(CrossCreaseId me, int limit, out string error, out bool signedOut)
        {
            error = null;
            signedOut = false;
            Dictionary<string, object> answer;
            int status = me.Call(new Dictionary<string, object> { { "op", "state" } }, out answer);
            if (status != 200) { signedOut = status == 401 && Flag(answer, "signedOut"); error = CrossCreaseId.Problem(status, answer); return null; }
            var snap = new FriendsSnapshot();
            foreach (var f in Items(answer, "friends")) snap.Friends.Add(Person(f, "friend"));
            foreach (var f in Items(answer, "incoming")) snap.Incoming.Add(Person(f, "received"));
            foreach (var f in Items(answer, "outgoing")) snap.Outgoing.Add(Person(f, "sent"));
            snap.Friends.Sort(delegate(FriendPerson a, FriendPerson b)
            {
                if (a.Online != b.Online) return a.Online ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            for (int offset = 0; offset < limit; offset += 50)
            {
                status = me.Call(new Dictionary<string, object> { { "op", "players" }, { "launcher", true }, { "offset", offset } }, out answer);
                if (status != 200) { signedOut = status == 401 && Flag(answer, "signedOut"); error = CrossCreaseId.Problem(status, answer); return snap; }
                if (offset == 0)
                {
                    foreach (var p in Items(answer, "online")) snap.OnlineNow.Add(Person(p, null));
                    snap.OnlineCount = Int(answer, "onlineCount");
                    snap.Registered = Int(answer, "registered");
                }
                var page = Items(answer, "players");
                foreach (var p in page) snap.Everyone.Add(Person(p, null));
                snap.EveryoneTotal = Int(answer, "total");
                if (page.Count < 50) break;
            }
            return snap;
        }

        // The launcher is closing: others stop seeing it at once (waits at most about a second).
        public void SignOffLauncher()
        {
            closing = true;
            poll.Stop();
            var me = id;
            if (me == null) return;
            var worker = new Thread(delegate()
            {
                Dictionary<string, object> answer;
                me.Call(new Dictionary<string, object> { { "op", "players" }, { "launcher", false } }, out answer);
            }) { IsBackground = true };
            worker.Start();
            worker.Join(1200);
        }

        static FriendPerson Person(Dictionary<string, object> item, string relation)
        {
            var p = new FriendPerson
            {
                Id = CrossCreaseId.Str(item, "id"), Name = CrossCreaseId.Str(item, "name"),
                Status = CrossCreaseId.Str(item, "status"), Game = CrossCreaseId.Str(item, "game"),
                GameName = CrossCreaseId.Str(item, "gameName"),
                Relation = relation ?? CrossCreaseId.Str(item, "relation")
            };
            if (p.Status.Length == 0) p.Status = "offline";
            object where;
            if (item.TryGetValue("where", out where)) p.Where = WhereText(where as Dictionary<string, object>);
            return p;
        }

        static List<Dictionary<string, object>> Items(Dictionary<string, object> answer, string key)
        {
            var list = new List<Dictionary<string, object>>();
            object value;
            if (answer != null && answer.TryGetValue(key, out value) && value is IEnumerable && !(value is string))
                foreach (var item in (IEnumerable)value)
                    if (item is Dictionary<string, object>) list.Add((Dictionary<string, object>)item);
            return list;
        }

        static int Int(Dictionary<string, object> answer, string key)
        {
            object value;
            return answer != null && answer.TryGetValue(key, out value) && value is int ? (int)value : 0;
        }

        static bool Flag(Dictionary<string, object> answer, string key)
        {
            object value;
            return answer != null && answer.TryGetValue(key, out value) && value is bool && (bool)value;
        }

        // "Online Versus match · TOR 2-1 MTL · 2nd 12:31", as the games' F3 panel writes it.
        static string WhereText(Dictionary<string, object> where)
        {
            if (where == null) return "";
            string label = CrossCreaseId.Str(where, "label");
            object home, away;
            if (where.TryGetValue("homeScore", out home) && home is int && where.TryGetValue("awayScore", out away) && away is int)
            {
                string h = CrossCreaseId.Str(where, "home"), a = CrossCreaseId.Str(where, "away");
                string score = (h.Length == 0 ? "Home" : h) + " " + home + "-" + away + " " + (a.Length == 0 ? "Away" : a);
                label += (label.Length == 0 ? "" : " · ") + score;
                string period = CrossCreaseId.Str(where, "period"), clock = CrossCreaseId.Str(where, "clock");
                if (period.Length > 0 || clock.Length > 0) label += " · " + (period + " " + clock).Trim();
            }
            return label;
        }

        static string GameLabel(string game)
        {
            return game.StartsWith("nhl", StringComparison.Ordinal) && game.Length > 3 ? "NHL " + game.Substring(3) : game;
        }

        // "In the launcher", "NHL 17 as IceQueen · Be A Pro", "Offline".
        static string StatusText(FriendPerson p)
        {
            if (!p.Online) return "Offline";
            if (p.Status == "launcher") return "In the launcher";
            string activity = p.Where.Length > 0 ? p.Where
                : p.Status == "match" ? "In a match"
                : p.Status == "searching" ? "Searching Online Versus"
                : p.Status == "versus" ? "In Online Versus"
                : p.Status == "chel" ? (p.Game == "nhl27" ? "In World of CHEL" : "In EASHL")
                : "Online";
            string text = GameLabel(p.Game);
            if (p.GameName.Length > 0 && !string.Equals(p.GameName, p.Name, StringComparison.Ordinal)) text += (text.Length == 0 ? "As " : " as ") + p.GameName;
            return text.Length == 0 ? activity : text + " · " + activity;
        }

        static Color StatusColor(FriendPerson p)
        {
            if (!p.Online) return Ui.Grey;
            if (p.Status == "match") return Ui.Amber;
            if (p.Status == "searching" || p.Status == "versus") return Crease;
            return Ui.Green;
        }

        // ----- actions ----------------------------------------------------------------------------

        void Act(Dictionary<string, object> request, string done)
        {
            var me = id;
            if (me == null) return;
            int gen = generation;
            var worker = new Thread(delegate()
            {
                Dictionary<string, object> answer;
                int status = me.Call(request, out answer);
                string error = status == 200 ? null : CrossCreaseId.Problem(status, answer);
                bool signedOut = status == 401 && Flag(answer, "signedOut");
                Post(delegate
                {
                    if (gen != generation) return;
                    if (signedOut) { CrossCreaseId.Remove(); Start(); if (SignedOut != null) SignedOut(this, EventArgs.Empty); return; }
                    notice = error ?? done ?? "";
                    noticeIsError = error != null;
                    if (error == null && results != null) RunSearch(); // the relation changed
                    Reload(false);
                    Rebuild();
                });
            }) { IsBackground = true };
            worker.Start();
        }

        void AddFriend(FriendPerson p)
        {
            Act(new Dictionary<string, object> { { "op", "request" }, { "peer", p.Id } },
                p.Relation == "received" ? "You and " + p.Name + " are friends now." : "Friend request sent to " + p.Name + ".");
        }

        void Respond(FriendPerson p, bool accept)
        {
            Act(new Dictionary<string, object> { { "op", "respond" }, { "peer", p.Id }, { "accept", accept } },
                accept ? "You and " + p.Name + " are friends now." : null);
        }

        void CancelRequest(FriendPerson p)
        {
            Act(new Dictionary<string, object> { { "op", "cancel_request" }, { "peer", p.Id } }, null);
        }

        void ShowPersonMenu(FriendPerson p, Point screen)
        {
            menu.Items.Clear();
            if (p.Relation == "friend")
            {
                menu.Items.Add("Remove " + p.Name + " from friends", null, delegate
                {
                    if (MessageBox.Show(FindForm(), "Remove " + p.Name + " from your friends?", "Remove friend", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                        Act(new Dictionary<string, object> { { "op", "remove" }, { "peer", p.Id } }, null);
                });
            }
            else if (p.Relation == "received")
            {
                menu.Items.Add("Accept friend request", null, delegate { Respond(p, true); });
                menu.Items.Add("Decline friend request", null, delegate { Respond(p, false); });
            }
            else if (p.Relation == "sent") menu.Items.Add("Cancel friend request", null, delegate { CancelRequest(p); });
            else menu.Items.Add("Add " + p.Name + " as a friend", null, delegate { AddFriend(p); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Block " + p.Name, null, delegate
            {
                if (MessageBox.Show(FindForm(), "Block " + p.Name + "? You stop seeing each other on CrossCreaseNet, and a friendship or request between you ends.",
                    "Block player", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                    Act(new Dictionary<string, object> { { "op", "block" }, { "peer", p.Id } }, p.Name + " is blocked.");
            });
            menu.Show(screen);
        }

        void SearchKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; search.Text = ""; return; }
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            // Enter adds the player whose name matches exactly.
            if (results != null && searchedFor == search.Text.Trim())
            {
                foreach (var p in results)
                    if (string.Equals(p.Name, searchedFor, StringComparison.OrdinalIgnoreCase) && (p.Relation == "none" || p.Relation == "received")) { AddFriend(p); return; }
            }
            searchDelay.Stop();
            RunSearch();
        }

        void RunSearch()
        {
            string query = search.Text.Trim();
            if (query.Length == 0 || id == null) { results = null; searchedFor = ""; Rebuild(); return; }
            var me = id;
            int gen = generation;
            var worker = new Thread(delegate()
            {
                Dictionary<string, object> answer;
                int status = me.Call(new Dictionary<string, object> { { "op", "search" }, { "query", query } }, out answer);
                var found = new List<FriendPerson>();
                foreach (var p in Items(answer, "players")) found.Add(Person(p, null));
                string error = status == 200 ? null : CrossCreaseId.Problem(status, answer);
                Post(delegate
                {
                    if (gen != generation || search.Text.Trim() != query) return;
                    if (error != null) { notice = error; noticeIsError = true; }
                    results = found;
                    searchedFor = query;
                    Rebuild();
                });
            }) { IsBackground = true };
            worker.Start();
        }

        void Post(MethodInvoker work)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(work); }
            catch (InvalidOperationException) { }
        }

        // ----- rows -------------------------------------------------------------------------------

        int Top0 { get { return Ui.S(150); } } // the list starts under the title and the search box

        void Rebuild()
        {
            rows.Clear();
            if (id == null)
            {
                AddText("Join CrossCreaseNet to add friends, see who is online and what they are playing, in every CrossCrease game.");
                rows.Add(new Row { Kind = RowKind.Button, Text = "Join CrossCreaseNet", Click = delegate { if (JoinRequested != null) JoinRequested(this, EventArgs.Empty); } });
            }
            else
            {
                if (notice.Length > 0) AddText(notice);
                if (results != null)
                {
                    AddHeader("Search results", results.Count.ToString());
                    if (results.Count == 0) AddText("Nobody is called “" + searchedFor + "”.");
                    foreach (var p in results) AddPerson(p, p.Relation == "friend" ? "friend" : "other");
                }
                if (snap == null) { if (results == null) AddText(loading ? "Loading..." : ""); }
                else
                {
                    if (snap.Incoming.Count > 0)
                    {
                        AddHeader("Friend requests", snap.Incoming.Count.ToString());
                        foreach (var p in snap.Incoming) AddPerson(p, "incoming");
                    }
                    var online = snap.Friends.FindAll(f => f.Online);
                    var offline = snap.Friends.FindAll(f => !f.Online);
                    if (snap.Friends.Count == 0) { AddHeader("Friends", "0"); AddText("No friends yet. Add players below, or type a name above."); }
                    if (online.Count > 0) { AddHeader("Friends online", online.Count.ToString()); foreach (var p in online) AddPerson(p, "friend"); }
                    if (offline.Count > 0) { AddHeader("Offline", offline.Count.ToString()); foreach (var p in offline) AddPerson(p, "friend"); }
                    if (snap.Outgoing.Count > 0)
                    {
                        AddHeader("Requests sent", snap.Outgoing.Count.ToString());
                        foreach (var p in snap.Outgoing) AddPerson(p, "outgoing");
                    }
                    AddHeader("Online now", snap.OnlineCount.ToString());
                    if (snap.OnlineNow.Count == 0) AddText("Nobody else is online right now.");
                    foreach (var p in snap.OnlineNow) AddPerson(p, "other");
                    if (snap.EveryoneTotal > 0)
                    {
                        AddHeader("All players", snap.EveryoneTotal.ToString());
                        foreach (var p in snap.Everyone) AddPerson(p, "other");
                        if (snap.Everyone.Count < snap.EveryoneTotal)
                            rows.Add(new Row { Kind = RowKind.Button, Text = "Show more players", Click = delegate { everyoneLimit += 50; Reload(false); } });
                    }
                }
            }
            int y = Top0;
            using (var g = CreateGraphics())
                foreach (var row in rows)
                {
                    row.Top = y;
                    if (row.Kind == RowKind.Text)
                    {
                        var size = TextRenderer.MeasureText(g, row.Text, Font, new Size(Width - Ui.S(48), 0), TextFormatFlags.WordBreak);
                        row.Height = size.Height + Ui.S(12);
                    }
                    else row.Height = row.Kind == RowKind.Header ? Ui.S(36) : row.Kind == RowKind.Person ? Ui.S(54) : Ui.S(52);
                    y += row.Height;
                }
            contentHeight = y - Top0 + Ui.S(16);
            ClampScroll();
            Invalidate();
        }

        void AddHeader(string text, string count) { rows.Add(new Row { Kind = RowKind.Header, Text = text.ToUpperInvariant(), Count = count }); }
        void AddText(string text) { rows.Add(new Row { Kind = RowKind.Text, Text = text }); }
        void AddPerson(FriendPerson p, string section) { rows.Add(new Row { Kind = RowKind.Person, Person = p, Section = section }); }

        void ClampScroll()
        {
            int view = Height - Top0;
            scroll = Math.Max(0, Math.Min(scroll, Math.Max(0, contentHeight - view)));
        }

        // ----- layout and drawing -----------------------------------------------------------------

        Rectangle SearchField { get { return new Rectangle(Ui.S(20), Ui.S(94), Width - Ui.S(40), Ui.S(38)); } }
        Rectangle RefreshBox { get { return new Rectangle(Width - Ui.S(86), Ui.S(26), Ui.S(32), Ui.S(32)); } }
        Rectangle CloseBox { get { return new Rectangle(Width - Ui.S(50), Ui.S(26), Ui.S(32), Ui.S(32)); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var field = SearchField;
            int h = search.PreferredHeight;
            search.SetBounds(field.X + Ui.S(36), field.Y + (field.Height - h) / 2, field.Width - Ui.S(44), h);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (rows.Count > 0) Rebuild(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            g.Clear(Panel);
            using (var line = new Pen(Line)) g.DrawLine(line, 0, 0, 0, Height);

            // Title and summary.
            using (var title = Ui.HeavyFont(18f))
            using (var text = new SolidBrush(Ui.Text))
                g.DrawString("Friends", title, text, Ui.S(18), Ui.S(20));
            string summary = id == null ? "CrossCreaseNet"
                : snap == null ? (loading ? "Loading..." : "")
                : FriendsOnline + " of " + snap.Friends.Count + " online · " + snap.OnlineCount + " online now";
            using (var small = new Font("Segoe UI", 9f))
                TextRenderer.DrawText(g, summary, small, new Point(Ui.S(22), Ui.S(60)), Ui.Muted, TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
            DrawRefresh(g, RefreshBox, refreshHover);
            DrawCollapse(g, CloseBox, closeHover);

            // Search field.
            var field = SearchField;
            using (var path = Ui.Rounded(field, Ui.F(9)))
            using (var fill = new SolidBrush(Field))
            using (var border = new Pen(search.Focused ? Color.FromArgb(90, Crease) : Line, Ui.F(1)))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
            DrawPersonIcon(g, new Rectangle(field.X + Ui.S(12), field.Y + (field.Height - Ui.S(16)) / 2, Ui.S(16), Ui.S(16)), Ui.Muted);

            // List.
            var clip = new Rectangle(0, Top0 - Ui.S(6), Width, Height - Top0 + Ui.S(6));
            g.SetClip(clip);
            foreach (var row in rows)
            {
                int top = row.Top - scroll;
                if (top + row.Height < clip.Top || top > Height) continue;
                var r = new Rectangle(Ui.S(10), top, Width - Ui.S(20), row.Height);
                switch (row.Kind)
                {
                    case RowKind.Header: DrawHeader(g, row, r); break;
                    case RowKind.Text: DrawText(g, row, r); break;
                    case RowKind.Button: DrawButtonRow(g, row, r); break;
                    default: DrawPerson(g, row, r); break;
                }
            }
            g.ResetClip();
            // Scroll bar.
            int view = Height - Top0;
            if (contentHeight > view && view > 0)
            {
                int thumb = Math.Max(Ui.S(30), view * view / contentHeight);
                int y = Top0 + (view - thumb) * scroll / Math.Max(1, contentHeight - view);
                using (var path = Ui.Rounded(new RectangleF(Width - Ui.S(7), y, Ui.S(4), thumb), Ui.F(2)))
                using (var brush = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                    g.FillPath(brush, path);
            }
        }

        void DrawHeader(Graphics g, Row row, Rectangle r)
        {
            using (var font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            {
                int y = r.Bottom - Ui.S(10) - font.Height;
                TextRenderer.DrawText(g, row.Text, font, new Point(r.X + Ui.S(10), y), Ui.Dim, TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
                var size = TextRenderer.MeasureText(g, row.Count, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
                TextRenderer.DrawText(g, row.Count, font, new Point(r.Right - Ui.S(10) - size.Width, y), Ui.Dim, TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
            }
        }

        void DrawText(Graphics g, Row row, Rectangle r)
        {
            var color = row.Text == notice && noticeIsError ? Ui.Amber : Ui.Muted;
            TextRenderer.DrawText(g, row.Text, Font, new Rectangle(r.X + Ui.S(14), r.Y + Ui.S(6), r.Width - Ui.S(28), r.Height), color, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
        }

        void DrawButtonRow(Graphics g, Row row, Rectangle r)
        {
            var b = new Rectangle(r.X + Ui.S(10), r.Y + Ui.S(8), r.Width - Ui.S(20), r.Height - Ui.S(16));
            bool hot = hoverRow == row;
            bool join = id == null;
            Color fill = join ? (hot ? Ui.Mix(Crease, Color.White, 0.16f) : Crease) : Color.FromArgb(hot ? 60 : 38, 255, 255, 255);
            using (var path = Ui.Rounded(b, Ui.F(8)))
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, path);
            using (var font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
                TextRenderer.DrawText(g, row.Text, font, b, join ? Color.FromArgb(12, 14, 18) : Ui.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
        }

        void DrawPerson(Graphics g, Row row, Rectangle r)
        {
            var p = row.Person;
            if (hoverRow == row)
                using (var path = Ui.Rounded(r, Ui.F(8)))
                using (var brush = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
                    g.FillPath(brush, path);
            int size = Ui.S(36);
            var avatar = new Rectangle(r.X + Ui.S(8), r.Y + (r.Height - size) / 2, size, size);
            DrawAvatar(g, p, avatar);

            // Buttons on the right decide how much room the name gets.
            var buttons = Buttons(row, r);
            int right = r.Right - Ui.S(8);
            foreach (var b in buttons) right = Math.Min(right, b.Value.X - Ui.S(6));
            int x = avatar.Right + Ui.S(12);
            var nameFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
            using (nameFont)
            using (var small = new Font("Segoe UI", 9f))
            {
                bool two = Subtitle(row).Length > 0;
                int total = nameFont.Height + (two ? small.Height : 0);
                int y = r.Y + (r.Height - total) / 2;
                bool dim = row.Section == "friend" && !p.Online;
                TextRenderer.DrawText(g, p.Name, nameFont, new Rectangle(x, y, right - x, nameFont.Height), dim ? Ui.Muted : Ui.Text,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.SingleLine);
                string line = Subtitle(row);
                if (line.Length > 0)
                    TextRenderer.DrawText(g, line, small, new Rectangle(x, y + nameFont.Height, right - x, small.Height),
                        p.Online && row.Section != "incoming" && row.Section != "outgoing" ? Ui.Mix(StatusColor(p), Ui.Muted, 0.35f) : Ui.Dim,
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.SingleLine);
            }
            foreach (var b in buttons) DrawRoundButton(g, b.Value, b.Key, hoverRow == row && hoverHit == b.Key);
        }

        // The second line of a person row.
        static string Subtitle(Row row)
        {
            var p = row.Person;
            if (row.Section == "incoming") return "Wants to be your friend";
            if (row.Section == "outgoing") return "Request sent";
            if (row.Section == "friend") return StatusText(p);
            if (p.Relation == "received") return "Wants to be your friend";
            if (p.Relation == "sent") return p.Online ? StatusText(p) + " \u00B7 request sent" : "Request sent";
            if (p.Relation == "friend") return p.Online ? StatusText(p) : "Friend";
            return p.Online ? StatusText(p) : "";
        }

        // The round buttons of a person row: + (add), ✓/✕ (accept, decline), ✕ (cancel a sent request).
        List<KeyValuePair<HitKind, Rectangle>> Buttons(Row row, Rectangle r)
        {
            var list = new List<KeyValuePair<HitKind, Rectangle>>();
            var p = row.Person;
            int s = Ui.S(30), y = r.Y + (r.Height - s) / 2, x = r.Right - Ui.S(8) - s;
            if (row.Section == "incoming" || (row.Section == "other" && p.Relation == "received"))
            {
                list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Decline, new Rectangle(x, y, s, s)));
                list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Accept, new Rectangle(x - s - Ui.S(6), y, s, s)));
            }
            else if (row.Section == "outgoing" || (row.Section == "other" && p.Relation == "sent"))
                list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Cancel, new Rectangle(x, y, s, s)));
            else if (row.Section == "other" && p.Relation == "none")
                list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Add, new Rectangle(x, y, s, s)));
            return list;
        }

        void DrawRoundButton(Graphics g, Rectangle b, HitKind kind, bool hot)
        {
            Color fill = kind == HitKind.Accept ? Color.FromArgb(hot ? 90 : 55, Ui.Green) : Color.FromArgb(hot ? 50 : 22, 255, 255, 255);
            using (var brush = new SolidBrush(fill)) g.FillEllipse(brush, b);
            Color fore = kind == HitKind.Accept ? Ui.Green : hot ? Ui.Text : Ui.Muted;
            float cx = b.X + b.Width / 2f, cy = b.Y + b.Height / 2f, a = Ui.F(5.5f);
            using (var pen = new Pen(fore, Ui.F(1.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (kind == HitKind.Add) { g.DrawLine(pen, cx - a, cy, cx + a, cy); g.DrawLine(pen, cx, cy - a, cx, cy + a); }
                else if (kind == HitKind.Accept) g.DrawLines(pen, new[] { new PointF(cx - a, cy), new PointF(cx - a / 3f, cy + a * 0.7f), new PointF(cx + a, cy - a * 0.7f) });
                else { float d = a * 0.8f; g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d); g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d); }
            }
        }

        static void DrawAvatar(Graphics g, FriendPerson p, Rectangle a)
        {
            int hash = 0;
            foreach (char c in p.Id) hash = hash * 31 + c;
            var color = Ui.FromHsl(Math.Abs(hash % 360), 0.45f, 0.42f);
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, a);
            string letter = p.Name.Length > 0 ? p.Name.Substring(0, 1).ToUpperInvariant() : "?";
            using (var font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
                TextRenderer.DrawText(g, letter, font, a, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
            // Presence dot.
            int d = Ui.S(12);
            var dot = new Rectangle(a.Right - d + Ui.S(1), a.Bottom - d + Ui.S(1), d, d);
            using (var ring = new SolidBrush(Panel)) g.FillEllipse(ring, Rectangle.Inflate(dot, Ui.S(2), Ui.S(2)));
            using (var brush = new SolidBrush(StatusColor(p))) g.FillEllipse(brush, dot);
        }

        static void DrawPersonIcon(Graphics g, Rectangle r, Color color)
        {
            using (var pen = new Pen(color, Ui.F(1.5f)))
            {
                float w = r.Width;
                g.DrawEllipse(pen, r.X + w * 0.3f, r.Y + w * 0.05f, w * 0.4f, w * 0.4f);
                g.DrawArc(pen, r.X + w * 0.1f, r.Y + w * 0.55f, w * 0.8f, w * 0.8f, 200, 140);
            }
        }

        static void DrawRefresh(Graphics g, Rectangle r, bool hot)
        {
            if (hot) using (var path = Ui.Rounded(r, Ui.F(8))) using (var brush = new SolidBrush(Color.FromArgb(34, 255, 255, 255))) g.FillPath(brush, path);
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, rad = Ui.F(7);
            using (var pen = new Pen(hot ? Ui.Text : Ui.Muted, Ui.F(1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(pen, cx - rad, cy - rad, rad * 2, rad * 2, -60, 300);
                // Arrow head at the arc's start (top right).
                double angle = -60 * Math.PI / 180;
                float ax = cx + rad * (float)Math.Cos(angle), ay = cy + rad * (float)Math.Sin(angle);
                g.DrawLine(pen, ax, ay, ax - Ui.F(4.5f), ay - Ui.F(0.5f));
                g.DrawLine(pen, ax, ay, ax + Ui.F(0.5f), ay + Ui.F(4.5f));
            }
        }

        static void DrawCollapse(Graphics g, Rectangle r, bool hot)
        {
            if (hot) using (var path = Ui.Rounded(r, Ui.F(8))) using (var brush = new SolidBrush(Color.FromArgb(34, 255, 255, 255))) g.FillPath(brush, path);
            var box = new RectangleF(r.X + Ui.F(8), r.Y + Ui.F(9), r.Width - Ui.F(16), r.Height - Ui.F(18));
            using (var pen = new Pen(hot ? Ui.Text : Ui.Muted, Ui.F(1.5f)))
            using (var path = Ui.Rounded(box, Ui.F(2.5f)))
            {
                g.DrawPath(pen, path);
                float x = box.Right - box.Width * 0.36f;
                g.DrawLine(pen, x, box.Y, x, box.Bottom);
            }
        }

        // ----- input ------------------------------------------------------------------------------

        Row RowAt(Point point, out HitKind hit)
        {
            hit = HitKind.None;
            if (point.Y < Top0 - Ui.S(6)) return null;
            foreach (var row in rows)
            {
                int top = row.Top - scroll;
                var r = new Rectangle(Ui.S(10), top, Width - Ui.S(20), row.Height);
                if (!r.Contains(point)) continue;
                if (row.Kind == RowKind.Button) { hit = HitKind.Action; return row; }
                if (row.Kind != RowKind.Person) return null;
                foreach (var b in Buttons(row, r)) if (Rectangle.Inflate(b.Value, Ui.S(2), Ui.S(2)).Contains(point)) { hit = b.Key; return row; }
                hit = HitKind.Row;
                return row;
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HitKind hit;
            var row = RowAt(e.Location, out hit);
            bool r = RefreshBox.Contains(e.Location), c = CloseBox.Contains(e.Location);
            if (row != hoverRow || hit != hoverHit || r != refreshHover || c != closeHover)
            {
                hoverRow = row; hoverHit = hit; refreshHover = r; closeHover = c;
                Cursor = r || c || hit == HitKind.Action || hit == HitKind.Add || hit == HitKind.Accept || hit == HitKind.Decline || hit == HitKind.Cancel ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverRow = null; hoverHit = HitKind.None; refreshHover = closeHover = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !search.Focused) Focus();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (RefreshBox.Contains(e.Location) && e.Button == MouseButtons.Left) { notice = ""; Reload(false); if (results != null) RunSearch(); return; }
            if (CloseBox.Contains(e.Location) && e.Button == MouseButtons.Left) { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); return; }
            if (SearchField.Contains(e.Location)) { search.Focus(); return; }
            HitKind hit;
            var row = RowAt(e.Location, out hit);
            if (row == null) return;
            if (e.Button == MouseButtons.Right && row.Person != null) { ShowPersonMenu(row.Person, PointToScreen(e.Location)); return; }
            if (e.Button != MouseButtons.Left) return;
            switch (hit)
            {
                case HitKind.Action: row.Click(); break;
                case HitKind.Add: AddFriend(row.Person); break;
                case HitKind.Accept: if (row.Section == "incoming" || row.Person.Relation == "received") Respond(row.Person, true); break;
                case HitKind.Decline: Respond(row.Person, false); break;
                case HitKind.Cancel: CancelRequest(row.Person); break;
                case HitKind.Row: ShowPersonMenu(row.Person, PointToScreen(e.Location)); break;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll -= e.Delta * Ui.S(54) / 120;
            ClampScroll();
            HitKind hit;
            hoverRow = RowAt(e.Location, out hit);
            hoverHit = hit;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { poll.Dispose(); searchDelay.Dispose(); menu.Dispose(); }
            base.Dispose(disposing);
        }
    }

    public sealed partial class MainForm
    {
        FriendsPanel friends;

        // %LOCALAPPDATA%\CrossCrease\launcher.json "friends_open": whether the friends list shows (default yes).
        bool FriendsOpenSetting()
        {
            try
            {
                string file = Path.Combine(dataDirectory, "launcher.json");
                if (!File.Exists(file)) return true;
                var settings = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                object value;
                return settings == null || !settings.TryGetValue("friends_open", out value) || !(value is bool) || (bool)value;
            }
            catch { return true; }
        }

        void SaveFriendsOpen(bool open)
        {
            try
            {
                string file = Path.Combine(dataDirectory, "launcher.json");
                var settings = File.Exists(file) ? serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file)) : null;
                settings = settings ?? new Dictionary<string, object>();
                settings["friends_open"] = open;
                Directory.CreateDirectory(dataDirectory);
                File.WriteAllText(file, serializer.Serialize(settings) + "\n");
            }
            catch { }
        }

        void BuildFriends()
        {
            friends = new FriendsPanel { Dock = DockStyle.Right, TabIndex = 3, Visible = FriendsOpenSetting() };
            friends.JoinRequested += delegate { ShowCrossCreaseNet(); };
            friends.CloseRequested += delegate { SetFriendsOpen(false); };
            friends.SignedOut += delegate { RefreshCrossCreaseNetButton(); };
            friends.CountsChanged += delegate { UpdateFriendsButton(); };
            topBar.FriendsButton.Click += delegate { SetFriendsOpen(!friends.Visible); };
            friends.Start();
            UpdateFriendsButton();
        }

        void SetFriendsOpen(bool open)
        {
            if (open && !friends.Visible && WindowState == FormWindowState.Normal)
            {
                // Make room instead of squeezing the library, as far as the screen allows.
                var area = Screen.FromControl(this).WorkingArea;
                int grow = Math.Min(friends.OpenWidth, Math.Max(0, area.Right - Right));
                if (grow > 0) Width += grow;
            }
            friends.Visible = open;
            SaveFriendsOpen(open);
            UpdateFriendsButton();
            if (open) friends.Reload(false);
        }

        void UpdateFriendsButton()
        {
            int incoming = friends.IncomingCount;
            topBar.FriendsButton.Text = incoming > 0 ? "Friends (" + incoming + ")" : "Friends";
            topBar.FriendsButton.Kind = friends.Visible ? ButtonKind.Secondary : ButtonKind.Ghost;
            topBar.PerformLayout();
            topBar.Invalidate(true);
        }
    }
}
