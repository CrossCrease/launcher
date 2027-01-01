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
    // player as "in the launcher" to others while the launcher is open). Clicking a friend opens the
    // private chat with them (Chat.cs); challenges stay in the games' F3 panel.
    sealed class FriendPerson
    {
        public string Id = "", Name = "", Status = "offline", Game = "", GameName = "", Where = "", Relation = "none";
        // The names this player uses in each game (game id -> name), to open their stats.
        public Dictionary<string, string> Links = new Dictionary<string, string>();
        // A player of a game's server who has no CrossCreaseNet ID yet (from crosscrease.com's player
        // list): shown so the list is complete, but nobody can add them until they join.
        public bool NoId;
        public bool Self; // this player (their own "looking for a match" post)
        // In Do not disturb: takes no invites to play from anyone. Shown with a red status dot.
        public bool Dnd;
        // When they were last online, and the game whose server saw them last (empty: not known).
        public DateTime? LastSeen;
        public string LastGame = "";
        // Chat: unread messages from them, and the newest message between the two.
        public int Unread;
        public long LastId;
        public bool LastMine;
        public string LastText = "";
        public bool Online { get { return Status != "offline" && Status.Length > 0; } }
    }

    sealed class FriendsSnapshot
    {
        public List<FriendPerson> Friends = new List<FriendPerson>();
        // Chats with players who are not friends (the ID service's "others"), newest first.
        public List<FriendPerson> Chats = new List<FriendPerson>();
        // Players who are not friends may message this player (null: an older ID service, no setting).
        public bool? OpenChat;
        public List<FriendPerson> Incoming = new List<FriendPerson>();
        public List<FriendPerson> Outgoing = new List<FriendPerson>();
        public List<FriendPerson> OnlineNow = new List<FriendPerson>();
        public List<FriendPerson> Everyone = new List<FriendPerson>();
        public Dictionary<string, string> SelfLinks = new Dictionary<string, string>();
        public string SelfName = "";
        // Every game account linked to any CrossCreaseNet ID ("game\nname"), from the ID service; null
        // from an older service, which does not send it.
        public HashSet<string> Linked;
        public int OnlineCount, EveryoneTotal, Registered;
        // Looking for a match (Looking.cs): open posts, this player's own, the games they can look in,
        // and the challenges (answers) this player is part of.
        public List<LookPost> Looking = new List<LookPost>();
        public LookPost MyPost;
        public List<LookGame> LookGames = new List<LookGame>();
        public List<LookChallenge> Challenges = new List<LookChallenge>();
        public string SelfStatus = "offline", SelfGame = "";
    }

    sealed partial class FriendsPanel : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        const int EM_SETCUEBANNER = 0x1501, EM_SETMARGINS = 0xD3;
        // The list updates itself: every 5 s while it is on screen in the active window, every 15 s
        // otherwise (still often enough for "in the launcher", which the ID service keeps 45 s).
        const int FastSeconds = 5, SlowSeconds = 15;
        static readonly Color Crease = Color.FromArgb(140, 192, 242); // CrossCreaseNet blue
        // The panel has no colours of its own: its top band continues the selection bar (HeroPanel)
        // and the list sits on the library's theme wash, so it reads as part of the window.
        static readonly Color Hairline = Color.FromArgb(16, 255, 255, 255); // the bars' edge lines

        // Raised on the UI thread when the panel wants the CrossCreaseNet dialog (Join, Your ID) or its
        // collapse button was clicked.
        public event EventHandler JoinRequested, CloseRequested, SignedOut;
        // Incoming friend requests changed (the top bar's Friends button shows the count).
        public event EventHandler CountsChanged;
        // "View stats" on a player: their name in a game.
        public event EventHandler<StatsEventArgs> StatsRequested;
        // This player's own names per game (from CrossCreaseNet), for "My stats".
        public Dictionary<string, string> SelfLinks { get { return snap != null ? snap.SelfLinks : new Dictionary<string, string>(); } }

        readonly TextBox search = new TextBox();
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = SlowSeconds * 1000 };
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
        bool closeHover;
        // The profile card of the person under the pointer, after a short rest (or at once while one shows).
        readonly ProfileCard card = new ProfileCard();
        readonly System.Windows.Forms.Timer cardDelay = new System.Windows.Forms.Timer { Interval = 450 };

        enum RowKind { Header, Person, Text, Button }
        enum HitKind { None, Row, Add, Accept, Decline, Cancel, Action, Play }
        sealed class Row
        {
            public RowKind Kind;
            public string Text = "", Count = "";
            public FriendPerson Person;
            public string Section = ""; // friend, incoming, outgoing, other
            public Action Click;
            public object Tag; // the post or challenge of a "looking for a match" row
            public int Top, Height;
        }

        public int OpenWidth { get { return Ui.S(316); } }

        public FriendsPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Background;
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            cardDelay.Tick += delegate { cardDelay.Stop(); ShowCard(); };
            VisibleChanged += delegate { if (!Visible) HideCard(); };
            Width = OpenWidth;
            search.BorderStyle = BorderStyle.None;
            search.BackColor = Ui.Background;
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
            search.GotFocus += delegate { Invalidate(); };
            search.LostFocus += delegate { Invalidate(); };
            Controls.Add(search);
            searchDelay.Tick += delegate { searchDelay.Stop(); RunSearch(); };
            poll.Tick += delegate { poll.Interval = (Watched ? FastSeconds : SlowSeconds) * 1000; Reload(false); };
            menu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false, BackColor = Color.FromArgb(28, 31, 38), ForeColor = Ui.Text, Font = new Font("Segoe UI", 10f)
            };
            InitChat();
        }

        // ----- data -------------------------------------------------------------------------------

        // Starts (or restarts, after sign-in or sign-out) with this PC's CrossCrease ID.
        public void Start()
        {
            id = CrossCreaseId.Load();
            generation++;
            ResetChat();
            ResetLooking();
            snap = null;
            results = null;
            notice = "";
            everyoneLimit = 50;
            search.Enabled = id != null;
            poll.Stop();
            if (id != null) { poll.Start(); Reload(true); }
            Rebuild();
        }

        // On screen in the window the player is using.
        bool Watched
        {
            get
            {
                var form = FindForm();
                return Visible && form != null && form == Form.ActiveForm && form.WindowState != FormWindowState.Minimized;
            }
        }

        // The window came to the front or the list was opened: update now, then at the fast pace.
        public void Wake()
        {
            if (id == null) return;
            poll.Interval = FastSeconds * 1000;
            Reload(false);
            if (chatPeer != null) LoadChat();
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
            var games = InstalledGames != null ? InstalledGames() : null;
            var worker = new Thread(delegate()
            {
                string error = null;
                bool signedOut = false;
                FriendsSnapshot result = null;
                try { result = Load(me, limit, games, out error, out signedOut); }
                catch (Exception ex) { error = ex.Message; }
                Post(delegate
                {
                    loading = false;
                    if (gen != generation) return;
                    if (signedOut) { CrossCreaseId.Remove(); Start(); if (SignedOut != null) SignedOut(this, EventArgs.Empty); return; }
                    if (result != null)
                    {
                        snap = result;
                        if (notice.Length > 0 && !noticeIsError) { } else notice = "";
                        SyncChatPeer();
                        HeardMessages(Contacts());
                        HeardLooking();
                        if (chatPeer != null) LayoutChat();
                    }
                    if (error != null) { notice = error; noticeIsError = true; }
                    Rebuild();
                    if (CountsChanged != null) CountsChanged(this, EventArgs.Empty);
                    // The game servers' players (kept a minute): the list shows them once loaded.
                    PlayerDirectory.Refresh(this, delegate { if (snap != null) Rebuild(); });
                    if (again) { again = false; Reload(false); }
                });
            }) { IsBackground = true };
            worker.Start();
        }

        static FriendsSnapshot Load(CrossCreaseId me, int limit, Dictionary<string, string> games, out string error, out bool signedOut)
        {
            error = null;
            signedOut = false;
            Dictionary<string, object> answer;
            int status = me.Call(new Dictionary<string, object> { { "op", "state" } }, out answer);
            if (status != 200) { signedOut = status == 401 && Flag(answer, "signedOut"); error = CrossCreaseId.Problem(status, answer); return null; }
            var snap = new FriendsSnapshot();
            object self;
            if (answer.TryGetValue("self", out self) && self is Dictionary<string, object>) snap.SelfName = CrossCreaseId.Str((Dictionary<string, object>)self, "name");
            if (self is Dictionary<string, object>)
            {
                var selfItem = (Dictionary<string, object>)self;
                foreach (var link in Items(selfItem, "links")) snap.SelfLinks[CrossCreaseId.Str(link, "game")] = CrossCreaseId.Str(link, "name");
                snap.SelfStatus = CrossCreaseId.Str(selfItem, "status");
                snap.SelfGame = CrossCreaseId.Str(selfItem, "game");
                object open;
                if (selfItem.TryGetValue("openChat", out open) && open is bool) snap.OpenChat = (bool)open;
            }
            ReadLooking(answer, snap);
            foreach (var f in Items(answer, "friends")) snap.Friends.Add(Person(f, "friend"));
            foreach (var f in Items(answer, "others")) snap.Chats.Add(Person(f, null));
            foreach (var f in Items(answer, "incoming")) snap.Incoming.Add(Person(f, "received"));
            foreach (var f in Items(answer, "outgoing")) snap.Outgoing.Add(Person(f, "sent"));
            SortFriends(snap.Friends);
            for (int offset = 0; offset < limit; offset += 50)
            {
                var request = new Dictionary<string, object> { { "op", "players" }, { "launcher", true }, { "offset", offset } };
                // The games installed here and the version each runs, so this player sees (and may answer)
                // posts of those games before starting one.
                if (offset == 0 && games != null) request["games"] = games;
                status = me.Call(request, out answer);
                if (status == 400 && request.ContainsKey("games"))
                {
                    // An ID service from before "looking for a match" refuses the field: ask again without it.
                    request.Remove("games");
                    status = me.Call(request, out answer);
                }
                if (status != 200) { signedOut = status == 401 && Flag(answer, "signedOut"); error = CrossCreaseId.Problem(status, answer); return snap; }
                if (offset == 0)
                {
                    foreach (var p in Items(answer, "online")) snap.OnlineNow.Add(Person(p, null));
                    snap.OnlineCount = Int(answer, "onlineCount");
                    if (answer.ContainsKey("linked"))
                    {
                        snap.Linked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var l in Items(answer, "linked")) snap.Linked.Add(CrossCreaseId.Str(l, "game") + "\n" + CrossCreaseId.Str(l, "name"));
                    }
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
            object dnd;
            p.Dnd = item.TryGetValue("dnd", out dnd) && dnd is bool && (bool)dnd;
            object where;
            if (item.TryGetValue("where", out where)) p.Where = WhereText(where as Dictionary<string, object>);
            foreach (var link in Items(item, "links")) p.Links[CrossCreaseId.Str(link, "game")] = CrossCreaseId.Str(link, "name");
            long seen = Long(item, "lastSeen");
            if (seen > 0) p.LastSeen = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seen);
            p.Unread = Int(item, "unread");
            object last;
            if (item.TryGetValue("last", out last) && last is Dictionary<string, object>)
            {
                var l = (Dictionary<string, object>)last;
                p.LastId = Long(l, "id"); p.LastMine = Flag(l, "mine"); p.LastText = CrossCreaseId.Str(l, "text");
            }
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
            if (!p.Online) return p.LastSeen.HasValue ? LastOn(p) : "Offline";
            if (p.Dnd) return "Do not disturb · " + Doing(p);
            return Doing(p);
        }

        static string Doing(FriendPerson p)
        {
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

        // An offline player: "NHL 17 · last on 2 h ago", or "Last on 2 h ago" without a game.
        static string LastOn(FriendPerson p)
        {
            string game = p.NoId ? p.Game : p.LastGame, ago = p.LastSeen.HasValue ? "last on " + Web.Ago(p.LastSeen) : "";
            if (game.Length > 0) return GameLabel(game) + (ago.Length > 0 ? " \u00B7 " + ago : "");
            return ago.Length > 0 ? "L" + ago.Substring(1) : "";
        }

        // Completes the ID service's last-seen times with the game servers' (crosscrease.com's player list),
        // through the accounts linked to each ID: the newer time counts, and the last game played is shown.
        void FillLastSeen()
        {
            if (snap == null) return;
            var times = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var game in PlayerDirectory.Games())
                foreach (var entry in game.Value)
                {
                    var t = Web.Time(entry, "lastSeen");
                    if (t.HasValue) times[game.Key + "\n" + Web.Str(entry, "name")] = t.Value;
                }
            var groups = new List<List<FriendPerson>> { snap.Friends, snap.Chats, snap.Incoming, snap.Outgoing, snap.Everyone };
            if (results != null) groups.Add(results);
            foreach (var group in groups)
                foreach (var p in group)
                {
                    DateTime last = DateTime.MinValue, t;
                    foreach (var link in p.Links)
                        if (times.TryGetValue(link.Key + "\n" + link.Value, out t) && t > last) { last = t; p.LastGame = link.Key; }
                    if (last > DateTime.MinValue && (!p.LastSeen.HasValue || last > p.LastSeen.Value)) p.LastSeen = last;
                }
        }

        static Color StatusColor(FriendPerson p)
        {
            if (!p.Online) return Ui.Grey;
            if (p.Dnd) return Ui.Red; // Do not disturb, whatever they are doing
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
            // Stats per game the player has a name in; the game they are playing first.
            var games = new List<string>(p.Links.Keys);
            games.Sort((a, b) => (b == p.Game).CompareTo(a == p.Game) != 0 ? (b == p.Game).CompareTo(a == p.Game) : Games.Compare(a, b));
            foreach (var game in games)
            {
                string g = game, n = p.Links[game];
                menu.Items.Add("View " + Games.Name(g) + " stats" + (n != p.Name ? " (" + n + ")" : ""), null,
                    delegate { if (StatsRequested != null) StatsRequested(this, new StatsEventArgs { Game = g, Name = n }); });
            }
            if (p.NoId) { menu.Show(screen); return; } // no ID: nothing to add or block yet
            if (games.Count > 0) menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Send a message", null, delegate { OpenChat(p); });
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

        // The top band is as tall as the selection bar beside it; the list starts under the search box.
        static int Band { get { return Ui.S(80); } }
        int Pad { get { return Ui.S(24); } }
        int Top0 { get { return Band + Ui.S(78); } }

        // The library's wash (LibraryView.OnPaint), measured from the top of the list area: the panel
        // paints the same gradient, so library and friends share one background.
        Color WashAt(int y)
        {
            int height = Math.Max(1, Height - Band);
            int wash = Math.Max(1, Math.Min(height, Math.Max(Ui.S(460), height * 3 / 4)));
            float t = Math.Max(0f, Math.Min(1f, (y - Band) / (float)wash));
            float factor = t < 0.4f ? t / 0.4f * 0.55f : 0.55f + (t - 0.4f) / 0.6f * 0.45f;
            return Ui.Mix(Ui.LibraryTop, Ui.Background, factor);
        }

        // The search field: a Secondary-button surface on the wash, opaque for the text box in it.
        Color FieldColor { get { var field = SearchField; return Ui.Mix(WashAt(field.Y + field.Height / 2), Color.White, search.Focused ? 0.11f : 0.075f); } }

        void Rebuild()
        {
            rows.Clear();
            FillLastSeen();
            if (id == null)
            {
                AddText("Join CrossCreaseNet to add friends, see who is online and what they are playing, in every CrossCrease game.");
                rows.Add(new Row { Kind = RowKind.Button, Text = "Join CrossCreaseNet", Click = delegate { if (JoinRequested != null) JoinRequested(this, EventArgs.Empty); } });
            }
            else
            {
                if (notice.Length > 0) AddText(notice);
                if (results == null && snap != null) AddLookingRows();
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
                    // Chats with players who are not friends (a friend's chat is on their own row).
                    if (snap.Chats.Count > 0)
                    {
                        AddHeader("Messages", snap.Chats.Count.ToString());
                        foreach (var p in snap.Chats) AddPerson(p, "chat");
                    }
                    var online = snap.Friends.FindAll(f => f.Online);
                    var offline = snap.Friends.FindAll(f => !f.Online);
                    // Order (owner, 2026-12-14): looking for a match, friend requests, (messages,) friends
                    // online, the other players online, then everyone offline by name, friends sorted in with the friends icon.
                    // Then the players who are not on CrossCreaseNet yet, then requests sent.
                    AddHeader("Friends online", online.Count.ToString());
                    if (snap.Friends.Count == 0) AddText("No friends yet. Add players below, or type a name above.");
                    else if (online.Count == 0) AddText("None of your friends are online right now.");
                    foreach (var p in online) AddPerson(p, "friend");
                    if (snap.OnlineCount > 0)
                    {
                        AddHeader("Online now", snap.OnlineCount.ToString());
                        foreach (var p in snap.OnlineNow) AddPerson(p, "other");
                    }
                    if (offline.Count + snap.EveryoneTotal > 0)
                    {
                        AddHeader("Offline", (offline.Count + snap.EveryoneTotal).ToString());
                        // One list by name: friends sorted in among the others, marked by the friends icon.
                        var all = new List<KeyValuePair<FriendPerson, string>>();
                        foreach (var p in offline) all.Add(new KeyValuePair<FriendPerson, string>(p, "friend"));
                        foreach (var p in snap.Everyone) all.Add(new KeyValuePair<FriendPerson, string>(p, "other"));
                        all.Sort((a, b) => string.Compare(a.Key.Name, b.Key.Name, StringComparison.OrdinalIgnoreCase));
                        foreach (var entry in all) AddPerson(entry.Key, entry.Value);
                        if (snap.Everyone.Count < snap.EveryoneTotal)
                            rows.Add(new Row { Kind = RowKind.Button, Text = "Show more players", Click = delegate { everyoneLimit += 50; Reload(false); } });
                    }
                    var noId = WithoutId();
                    if (noId.Count > 0)
                    {
                        AddHeader("Not on CrossCreaseNet yet", noId.Count.ToString());
                        for (int i = 0; i < noId.Count && i < noIdLimit; i++) AddPerson(noId[i], "server");
                        if (noId.Count > noIdLimit)
                            rows.Add(new Row { Kind = RowKind.Button, Text = "Show more players", Click = delegate { noIdLimit += 50; Rebuild(); } });
                    }
                    if (snap.Outgoing.Count > 0)
                    {
                        AddHeader("Requests sent", snap.Outgoing.Count.ToString());
                        foreach (var p in snap.Outgoing) AddPerson(p, "outgoing");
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
                        var size = TextRenderer.MeasureText(g, row.Text, Font, new Size(Width - Pad * 2, 0), TextFormatFlags.WordBreak);
                        row.Height = size.Height + Ui.S(12);
                    }
                    else row.Height = row.Kind == RowKind.Header ? Ui.S(42) : row.Kind == RowKind.Person ? Ui.S(54) : Ui.S(52);
                    y += row.Height;
                }
            contentHeight = y - Top0 + Ui.S(16);
            ClampScroll();
            Invalidate();
        }

        int noIdLimit = 20;

        // The game servers' players whose name there belongs to no CrossCreaseNet ID that is listed:
        // online first, then the most recently seen.
        List<FriendPerson> WithoutId()
        {
            var list = new List<FriendPerson>();
            if (snap == null) return list;
            // The ID service's list of every linked account; an older service sends none, and then the
            // accounts of the IDs loaded so far stand in.
            var taken = new HashSet<string>(snap.Linked ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
            Action<Dictionary<string, string>> take = links => { foreach (var l in links) taken.Add(l.Key + "\n" + l.Value); };
            take(snap.SelfLinks);
            foreach (var group in new[] { snap.Friends, snap.Incoming, snap.Outgoing, snap.OnlineNow, snap.Everyone })
                foreach (var p in group) take(p.Links);
            foreach (var game in PlayerDirectory.Games())
                foreach (var entry in game.Value)
                {
                    string name = Web.Str(entry, "name");
                    // This player's own accounts, also the ones not linked to the ID yet.
                    if (name.Length == 0 || taken.Contains(game.Key + "\n" + name) || string.Equals(name, snap.SelfName, StringComparison.OrdinalIgnoreCase)) continue;
                    var p = new FriendPerson { Name = name, Game = game.Key, NoId = true, Status = Web.Bool(entry, "online") ? "online" : "offline", LastSeen = Web.Time(entry, "lastSeen") };
                    p.Links[game.Key] = name;
                    list.Add(p);
                }
            list.Sort(delegate(FriendPerson a, FriendPerson b)
            {
                if (a.Online != b.Online) return a.Online ? -1 : 1;
                int c = Nullable.Compare(b.LastSeen, a.LastSeen);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        void AddHeader(string text, string count) { rows.Add(new Row { Kind = RowKind.Header, Text = text, Count = count }); }
        void AddText(string text) { rows.Add(new Row { Kind = RowKind.Text, Text = text }); }
        void AddPerson(FriendPerson p, string section) { rows.Add(new Row { Kind = RowKind.Person, Person = p, Section = section }); }

        void ClampScroll()
        {
            int view = Height - Top0;
            scroll = Math.Max(0, Math.Min(scroll, Math.Max(0, contentHeight - view)));
        }

        // ----- layout and drawing -----------------------------------------------------------------

        Rectangle SearchField { get { return new Rectangle(Pad, Band + Ui.S(20), Width - Pad * 2, Ui.S(40)); } }
        Rectangle CloseBox { get { return new Rectangle(Width - Pad - Ui.S(36), (Band - Ui.S(36)) / 2, Ui.S(36), Ui.S(36)); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var field = SearchField;
            int h = search.PreferredHeight;
            search.SetBounds(field.X + Ui.S(38), field.Y + (field.Height - h) / 2, field.Width - Ui.S(50), h);
            LayoutComposer();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (rows.Count > 0) Rebuild(); if (chatPeer != null) LayoutChat(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            g.CompositingQuality = CompositingQuality.AssumeLinear;

            // The list area: the library's wash, continued.
            using (var wash = new LinearGradientBrush(new Rectangle(0, Band - 1, Math.Max(1, Width), Math.Max(2, Height - Band + 2)), Ui.LibraryTop, Ui.Background, 90f))
            {
                int height = Math.Max(1, Height - Band);
                float washShare = Math.Max(1, Math.Min(height, Math.Max(Ui.S(460), height * 3 / 4))) / (float)height;
                var blend = new Blend(4);
                blend.Factors = new[] { 0f, 0.55f, 1f, 1f };
                blend.Positions = new[] { 0f, 0.4f * washShare, washShare, 1f };
                wash.Blend = blend;
                g.FillRectangle(wash, 0, Band, Width, Height - Band);
            }
            // A hairline between library and friends, as faint as the bars' own edges.
            using (var line = new Pen(Hairline, Math.Max(1f, Ui.F(1)))) g.DrawLine(line, 0, Band, 0, Height);
            if (chatPeer != null) { PaintChat(g); return; }

            // The top band: the selection bar's surface, edge lines and type.
            using (var bar = new SolidBrush(Ui.BarColor)) g.FillRectangle(bar, 0, 0, Width, Band);
            using (var line = new Pen(Hairline, Math.Max(1f, Ui.F(1))))
            {
                g.DrawLine(line, 0, 0, Width, 0);
                g.DrawLine(line, 0, Band - 1, Width, Band - 1);
            }
            string summary = id == null ? "CROSSCREASENET"
                : snap == null ? (loading ? "LOADING" : "CROSSCREASENET")
                : (FriendsOnline + " OF " + snap.Friends.Count + " FRIENDS ONLINE");
            using (var title = Ui.HeavyFont(17f))
            using (var label = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            {
                int titleHeight = TextRenderer.MeasureText(g, "Friends", title, Size.Empty, TextFormatFlags.NoPadding).Height;
                int top = (Band - titleHeight - label.Height - Ui.S(2)) / 2;
                TextRenderer.DrawText(g, "Friends", title, new Point(Pad - Ui.S(1), top), Ui.Text, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, summary, label, new Rectangle(Pad, top + titleHeight + Ui.S(2), CloseBox.X - Pad - Ui.S(6), label.Height),
                    Ui.Muted, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
            DrawCollapse(g, CloseBox, closeHover);

            // Search field.
            var field = SearchField;
            var fieldColor = FieldColor;
            if (search.BackColor != fieldColor) search.BackColor = fieldColor;
            using (var path = Ui.Rounded(field, Ui.F(8)))
            using (var fill = new SolidBrush(fieldColor))
                g.FillPath(fill, path);
            DrawPersonIcon(g, new Rectangle(field.X + Ui.S(13), field.Y + (field.Height - Ui.S(16)) / 2, Ui.S(16), Ui.S(16)), Ui.Muted);

            // List.
            var clip = new Rectangle(0, Top0 - Ui.S(6), Width, Height - Top0 + Ui.S(6));
            g.SetClip(clip);
            foreach (var row in rows)
            {
                int top = row.Top - scroll;
                if (top + row.Height < clip.Top || top > Height) continue;
                var r = new Rectangle(Pad - Ui.S(10), top, Width - Pad * 2 + Ui.S(20), row.Height);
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

        // "Friends online  3": the library heading's pattern (bold title, muted count), at list size.
        void DrawHeader(Graphics g, Row row, Rectangle r)
        {
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;
            using (var font = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (var count = new Font("Segoe UI", 9.5f))
            {
                int y = r.Bottom - Ui.S(8) - font.Height;
                int x = r.X + Ui.S(10);
                TextRenderer.DrawText(g, row.Text, font, new Point(x, y), Ui.Text, flags);
                int w = TextRenderer.MeasureText(g, row.Text, font, Size.Empty, flags).Width;
                TextRenderer.DrawText(g, row.Count, count, new Point(x + w + Ui.S(6), y + font.Height - count.Height - Ui.S(1)), Ui.Muted, flags);
            }
        }

        void DrawText(Graphics g, Row row, Rectangle r)
        {
            var color = row.Text == notice && noticeIsError ? Ui.Amber : Ui.Muted;
            TextRenderer.DrawText(g, row.Text, Font, new Rectangle(r.X + Ui.S(10), r.Y + Ui.S(6), r.Width - Ui.S(20), r.Height), color, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
        }

        void DrawButtonRow(Graphics g, Row row, Rectangle r)
        {
            var b = new Rectangle(r.X + Ui.S(10), r.Y + Ui.S(6), r.Width - Ui.S(20), Ui.S(40));
            bool hot = hoverRow == row;
            bool join = id == null;
            Color fill = join ? (hot ? Ui.Mix(Crease, Color.White, 0.16f) : Crease) : Color.FromArgb(hot ? 60 : 38, 255, 255, 255);
            using (var path = Ui.Rounded(b, Ui.F(8)))
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, path);
            using (var font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
                TextRenderer.DrawText(g, row.Text, font, b, join ? (Ui.Luma(Crease) > 0.55f ? Color.FromArgb(12, 14, 18) : Color.White) : Ui.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
        }

        void DrawPerson(Graphics g, Row row, Rectangle r)
        {
            var p = row.Person;
            if (hoverRow == row)
                using (var path = Ui.Rounded(r, Ui.F(8)))
                using (var brush = new SolidBrush(Color.FromArgb(20, 255, 255, 255)))
                    g.FillPath(brush, path);
            int size = Ui.S(36);
            var avatar = new Rectangle(r.X + Ui.S(10), r.Y + (r.Height - size) / 2, size, size);
            DrawAvatar(g, p, avatar);

            // Buttons on the right decide how much room the name gets.
            var buttons = Buttons(row, r);
            int right = r.Right - Ui.S(8);
            foreach (var b in buttons) right = Math.Min(right, b.Value.X - Ui.S(6));
            bool unread = p.Unread > 0 && (row.Section == "friend" || row.Section == "chat" || p.Relation == "friend");
            if (unread)
            {
                string count = p.Unread > 99 ? "99+" : p.Unread.ToString();
                using (var font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
                {
                    int bh = Ui.S(20), bw = Math.Max(bh, TextRenderer.MeasureText(g, count, font, Size.Empty, TextFormatFlags.NoPadding).Width + Ui.S(12));
                    var badge = new Rectangle(r.Right - Ui.S(10) - bw, r.Y + (r.Height - bh) / 2, bw, bh);
                    using (var path = Ui.Rounded(badge, bh / 2f)) using (var brush = new SolidBrush(Crease)) g.FillPath(brush, path);
                    TextRenderer.DrawText(g, count, font, badge, Color.FromArgb(12, 14, 18),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
                    right = Math.Min(right, badge.X - Ui.S(8));
                }
            }
            int x = avatar.Right + Ui.S(12);
            var nameFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
            using (nameFont)
            using (var small = new Font("Segoe UI", 9f))
            {
                bool two = Subtitle(row).Length > 0 || (unread && p.LastText.Length > 0);
                int total = nameFont.Height + (two ? small.Height : 0);
                int y = r.Y + (r.Height - total) / 2;
                bool dim = row.Section == "friend" && !p.Online;
                // A friend: the friends icon (as on the top bar) right after the name.
                bool friend = row.Section == "friend" || p.Relation == "friend";
                int mark = friend ? Ui.S(16) : 0, nameRoom = right - x - (friend ? mark + Ui.S(6) : 0);
                TextRenderer.DrawText(g, p.Name, nameFont, new Rectangle(x, y, nameRoom, nameFont.Height), dim ? Ui.Muted : Ui.Text,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.SingleLine);
                if (friend && nameRoom > 0)
                {
                    int nameWidth = Math.Min(nameRoom, TextRenderer.MeasureText(g, p.Name, nameFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width);
                    var icon = new Rectangle(x + nameWidth + Ui.S(6), y + (nameFont.Height - mark) / 2, mark, mark);
                    Ui.DrawPeople(g, icon, dim ? Ui.Dim : Ui.Muted);
                }
                // A friend with unread messages: their newest message instead of where they are.
                string line = unread && p.LastText.Length > 0 && !p.LastMine ? p.LastText : Subtitle(row);
                if (line.Length > 0)
                    TextRenderer.DrawText(g, line, small, new Rectangle(x, y + nameFont.Height, right - x, small.Height),
                        unread ? Ui.Text : p.Online && row.Section != "incoming" && row.Section != "outgoing" ? Ui.Mix(StatusColor(p), Ui.Muted, 0.35f) : Ui.Dim,
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
            foreach (var b in buttons) DrawRoundButton(g, b.Value, b.Key, hoverRow == row && hoverHit == b.Key);
        }

        // The second line of a person row.
        static string Subtitle(Row row)
        {
            var p = row.Person;
            string looking = LookSubtitle(row);
            if (looking != null) return looking;
            string ago = !p.Online && p.LastSeen.HasValue ? " \u00B7 last on " + Web.Ago(p.LastSeen) : "";
            if (row.Section == "incoming") return "Wants to be your friend" + ago;
            if (row.Section == "outgoing") return "Request sent" + ago;
            if (row.Section == "friend") return StatusText(p);
            if (row.Section == "chat") return (p.LastMine ? "You: " : "") + p.LastText;
            if (p.NoId) return p.Online ? StatusText(p) : LastOn(p);
            if (p.Relation == "received") return "Wants to be your friend" + ago;
            if (p.Relation == "sent") return p.Online ? StatusText(p) + " \u00B7 request sent" : "Request sent" + ago;
            if (p.Relation == "friend") return p.Online || p.LastSeen.HasValue ? StatusText(p) : "Friend";
            return p.Online ? StatusText(p) : LastOn(p);
        }

        // The round buttons of a person row: + (add), ✓/✕ (accept, decline), ✕ (cancel a sent request).
        List<KeyValuePair<HitKind, Rectangle>> Buttons(Row row, Rectangle r)
        {
            var list = new List<KeyValuePair<HitKind, Rectangle>>();
            var p = row.Person;
            int s = Ui.S(30), y = r.Y + (r.Height - s) / 2, x = r.Right - Ui.S(8) - s;
            if (LookButtons(row, list, x, y, s)) return list;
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
            Color fill = kind == HitKind.Accept ? Color.FromArgb(hot ? 90 : 55, Ui.Green)
                : kind == HitKind.Play ? (hot ? Ui.Mix(Crease, Color.White, 0.18f) : Crease)
                : Color.FromArgb(hot ? 50 : 22, 255, 255, 255);
            using (var brush = new SolidBrush(fill)) g.FillEllipse(brush, b);
            Color fore = kind == HitKind.Accept ? Ui.Green : hot ? Ui.Text : Ui.Muted;
            float cx = b.X + b.Width / 2f, cy = b.Y + b.Height / 2f, a = Ui.F(5.5f);
            if (kind == HitKind.Play)
            {
                // A play triangle, a little right of centre so it looks centred.
                using (var dark = new SolidBrush(Color.FromArgb(12, 14, 18)))
                    g.FillPolygon(dark, new[] { new PointF(cx - a * 0.55f, cy - a * 0.85f), new PointF(cx + a * 0.95f, cy), new PointF(cx - a * 0.55f, cy + a * 0.85f) });
                return;
            }
            using (var pen = new Pen(fore, Ui.F(1.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (kind == HitKind.Add) { g.DrawLine(pen, cx - a, cy, cx + a, cy); g.DrawLine(pen, cx, cy - a, cx, cy + a); }
                else if (kind == HitKind.Accept) g.DrawLines(pen, new[] { new PointF(cx - a, cy), new PointF(cx - a / 3f, cy + a * 0.7f), new PointF(cx + a, cy - a * 0.7f) });
                else { float d = a * 0.8f; g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d); g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d); }
            }
        }

        void DrawAvatar(Graphics g, FriendPerson p, Rectangle a)
        {
            int hash = 0;
            foreach (char c in p.Id) hash = hash * 31 + c;
            var color = Ui.Mix(Ui.FromHsl(Math.Abs(hash % 360), 0.38f, 0.40f), Ui.Theme, 0.15f);
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, a);
            string letter = p.Name.Length > 0 ? p.Name.Substring(0, 1).ToUpperInvariant() : "?";
            using (var font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
                TextRenderer.DrawText(g, letter, font, a, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
            // Presence dot.
            int d = Ui.S(12);
            var dot = new Rectangle(a.Right - d + Ui.S(1), a.Bottom - d + Ui.S(1), d, d);
            var under = WashAt(dot.Y + dot.Height / 2);
            if (hoverRow != null && hoverRow.Person == p) under = Ui.Mix(under, Color.White, 20 / 255f);
            using (var ring = new SolidBrush(under)) g.FillEllipse(ring, Rectangle.Inflate(dot, Ui.S(2), Ui.S(2)));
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

        static void DrawCollapse(Graphics g, Rectangle r, bool hot)
        {
            using (var path = Ui.Rounded(r, Ui.F(8))) using (var brush = new SolidBrush(Color.FromArgb(hot ? 60 : 38, 255, 255, 255))) g.FillPath(brush, path);
            var box = new RectangleF(r.X + Ui.F(8), r.Y + Ui.F(9), r.Width - Ui.F(16), r.Height - Ui.F(18));
            using (var pen = new Pen(Ui.Text, Ui.F(1.5f)))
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
                var r = new Rectangle(Pad - Ui.S(10), top, Width - Pad * 2 + Ui.S(20), row.Height);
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
            if (chatPeer != null) { ChatMouseMove(e.Location); return; }
            HitKind hit;
            var row = RowAt(e.Location, out hit);
            bool c = CloseBox.Contains(e.Location);
            if (row != hoverRow || hit != hoverHit || c != closeHover)
            {
                bool personChanged = (row == null ? null : row.Person) != (hoverRow == null ? null : hoverRow.Person);
                hoverRow = row; hoverHit = hit; closeHover = c;
                if (personChanged)
                {
                    cardDelay.Stop();
                    if (row == null || row.Person == null) HideCard();
                    else if (card.Visible) ShowCard();
                    else cardDelay.Start();
                }
                Cursor = c || hit == HitKind.Action || hit == HitKind.Add || hit == HitKind.Accept || hit == HitKind.Decline || hit == HitKind.Cancel || hit == HitKind.Play ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverRow = null; hoverHit = HitKind.None; closeHover = false;
            backHover = sendHover = false; hoverLine = null;
            HideCard();
            Invalidate();
        }

        void ShowCard()
        {
            var row = hoverRow;
            var form = FindForm();
            if (row == null || row.Person == null || form == null || !form.ContainsFocus && Form.ActiveForm != form) return;
            var p = row.Person;
            string relation = row.Section == "incoming" || p.Relation == "received" ? "Wants to be your friend"
                : row.Section == "outgoing" || p.Relation == "sent" ? "Request sent"
                : row.Section == "friend" || p.Relation == "friend" ? "Friend"
                : p.NoId ? "Not on CrossCreaseNet yet" : "";
            var r = new Rectangle(Pad - Ui.S(10), row.Top - scroll, Width - Pad * 2 + Ui.S(20), row.Height);
            card.ShowFor(form, p, StatusText(p), StatusColor(p), relation, RectangleToScreen(r));
        }

        public void HideCard() { cardDelay.Stop(); if (card.Visible) card.Hide(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            HideCard();
            if (chatPeer != null) return;
            if (e.Button == MouseButtons.Left && !search.Focused) Focus();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (chatPeer != null) { ChatMouseUp(e); return; }
            if (CloseBox.Contains(e.Location) && e.Button == MouseButtons.Left) { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); return; }
            if (SearchField.Contains(e.Location)) { search.Focus(); return; }
            HitKind hit;
            var row = RowAt(e.Location, out hit);
            if (row == null) return;
            if (e.Button == MouseButtons.Right && row.Person != null && !row.Person.Self) { ShowPersonMenu(row.Person, PointToScreen(e.Location)); return; }
            if (e.Button != MouseButtons.Left) return;
            if (LookClick(row, hit, PointToScreen(e.Location))) return;
            switch (hit)
            {
                case HitKind.Action: row.Click(); break;
                case HitKind.Add: AddFriend(row.Person); break;
                case HitKind.Accept: if (row.Section == "incoming" || row.Person.Relation == "received") Respond(row.Person, true); break;
                case HitKind.Decline: Respond(row.Person, false); break;
                case HitKind.Cancel: CancelRequest(row.Person); break;
                case HitKind.Row:
                    // A player on CrossCreaseNet: the conversation with them (players who are not friends
                    // may turn messages from them off; the chat then says so). Not on it yet: the menu.
                    if (!row.Person.NoId && !row.Person.Self && row.Person.Id.Length > 0) OpenChat(row.Person);
                    else ShowPersonMenu(row.Person, PointToScreen(e.Location));
                    break;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            HideCard();
            if (chatPeer != null) { ChatMouseWheel(e); return; }
            scroll -= e.Delta * Ui.S(54) / 120;
            ClampScroll();
            HitKind hit;
            hoverRow = RowAt(e.Location, out hit);
            hoverHit = hit;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { poll.Dispose(); searchDelay.Dispose(); menu.Dispose(); cardDelay.Dispose(); card.Dispose(); chatPoll.Dispose(); }
            base.Dispose(disposing);
        }
    }

    public sealed partial class MainForm
    {
        FriendsPanel friends;

        void BuildFriends()
        {
            // The friends list is open at every start; closing it lasts until the launcher closes.
            friends = new FriendsPanel { Dock = DockStyle.Right, TabIndex = 3, Visible = true };
            friends.JoinRequested += delegate { ShowCrossCreaseNet(); };
            friends.CloseRequested += delegate { SetFriendsOpen(false); };
            friends.SignedOut += delegate { RefreshCrossCreaseNetButton(); };
            friends.CountsChanged += delegate { UpdateFriendsButton(); };
            friends.StatsRequested += delegate(object sender, StatsEventArgs e) { ShowStats(e.Game, e.Name); };
            friends.Start();
            BuildChatNotices();
            BuildLooking();
            UpdateFriendsButton();
        }

        // A profile card belongs to the window in front: it goes when the launcher loses focus or moves.
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (friends != null) friends.HideCard(); }
        protected override void OnMove(EventArgs e) { base.OnMove(e); if (friends != null) friends.HideCard(); }

        void SetFriendsOpen(bool open)
        {
            // The window keeps its size and place: the list takes its room from the library and gives
            // it back when closed (growing the window on every open walked it off to the right).
            friends.Visible = open;
            UpdateMinimumSize();
            UpdateFriendsButton();
            if (open) friends.Wake();
        }

        void UpdateFriendsButton()
        {
            // The badge counts what waits for the player: friend requests and unread messages.
            topBar.SetFriends(friends.Visible, friends.IncomingCount + friends.UnreadTotal, friends.FriendsOnline);
        }
    }
}
