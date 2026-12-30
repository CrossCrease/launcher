using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // Looking for a match (crosscrease-id/LOOKING-FOR-MATCH.md): a player says "I'm up for NHL X Online
    // Versus now"; everyone who can play that game sees it at the top of the friends list (and in every
    // game's F3 panel) and can answer "I'll play". An answer is a challenge: the poster accepts it, both
    // start the game (the launcher offers it), and the game server pairs the two in Online Versus.
    // Online Versus only for now: the ID service says which games and activities are offered.
    sealed class LookPost
    {
        public string Id = "", Name = "", GameName = "", Game = "", Version = "", Activity = "versus", Note = "", Status = "", Answered = "";
        public List<string> Modes = new List<string>();
        public long Since;
        public int Age, Expires;
        public bool Friend, SameVersion = true, InGame;
    }

    sealed class LookGame
    {
        public string Game = "";
        public List<string> Activities = new List<string>(), Modes = new List<string>();
    }

    // An open challenge this player is part of: a friend's challenge or an answer to a post.
    sealed class LookChallenge
    {
        public string Id = "", Peer = "", Name = "", Game = "", Mode = "", State = "";
        public bool Incoming;
        public int Expires;
    }

    public sealed class LookEventArgs : EventArgs
    {
        public string Kind = "", Title = "", Text = "", Game = "";
    }

    sealed partial class FriendsPanel
    {
        // The games installed on this PC with the version each runs (from the library), sent with the
        // launcher's heartbeat. Called on the UI thread.
        public Func<Dictionary<string, string>> InstalledGames;
        // "everyone", "friends" or "off": which new posts raise a notice (answers to this player's own
        // post, and a match being on, always do).
        public string MatchNotices = "everyone";
        // A notice for the window: a new post, an answer to this player's post, a match that is on.
        public event EventHandler<LookEventArgs> LookNotice;
        // Start this game (a match is on and the player is not in it yet).
        public event EventHandler<LookEventArgs> PlayRequested;
        // This player's post or the games they can look in changed (the spotlight's button follows).
        public event EventHandler LookingChanged;

        public LookPost MyPost { get { return snap == null ? null : snap.MyPost; } }

        // A match notice was clicked: the list from the top, where the posts and answers are.
        public void ShowLookingTop()
        {
            if (chatPeer != null) CloseChat();
            scroll = 0;
            Wake();
            Invalidate();
        }
        public List<LookGame> LookGames { get { return snap == null ? new List<LookGame>() : snap.LookGames; } }
        public bool CanLook(string game) { return LookGame(game) != null; }

        LookGame LookGame(string game)
        {
            foreach (var g in LookGames) if (g.Game == game) return g;
            return null;
        }

        // ----- reading state ---------------------------------------------------------------------

        static void ReadLooking(Dictionary<string, object> answer, FriendsSnapshot snap)
        {
            foreach (var item in Items(answer, "looking")) snap.Looking.Add(Post(item));
            object mine;
            if (answer.TryGetValue("myPost", out mine) && mine is Dictionary<string, object>) snap.MyPost = Post((Dictionary<string, object>)mine);
            foreach (var item in Items(answer, "lookGames"))
                snap.LookGames.Add(new LookGame { Game = CrossCreaseId.Str(item, "game"), Activities = Strings(item, "activities"), Modes = Strings(item, "modes") });
            foreach (var item in Items(answer, "challenges"))
                snap.Challenges.Add(new LookChallenge
                {
                    Id = CrossCreaseId.Str(item, "id"), Peer = CrossCreaseId.Str(item, "peer"), Name = CrossCreaseId.Str(item, "name"),
                    Game = CrossCreaseId.Str(item, "game"), Mode = CrossCreaseId.Str(item, "mode"), State = CrossCreaseId.Str(item, "state"),
                    Incoming = Flag(item, "incoming"), Expires = Int(item, "expires")
                });
        }

        static LookPost Post(Dictionary<string, object> item)
        {
            object same;
            return new LookPost
            {
                Id = CrossCreaseId.Str(item, "id"), Name = CrossCreaseId.Str(item, "name"), GameName = CrossCreaseId.Str(item, "gameName"),
                Game = CrossCreaseId.Str(item, "game"), Version = CrossCreaseId.Str(item, "version"), Activity = CrossCreaseId.Str(item, "activity"),
                Note = CrossCreaseId.Str(item, "note"), Status = CrossCreaseId.Str(item, "status"), Answered = CrossCreaseId.Str(item, "answered"),
                Modes = Strings(item, "modes"), Since = Long(item, "since"), Age = Int(item, "age"), Expires = Int(item, "expires"),
                Friend = Flag(item, "friend"), InGame = Flag(item, "inGame"),
                SameVersion = !item.TryGetValue("sameVersion", out same) || !(same is bool) || (bool)same
            };
        }

        static List<string> Strings(Dictionary<string, object> item, string key)
        {
            var list = new List<string>();
            object value;
            if (item.TryGetValue(key, out value) && value is IEnumerable && !(value is string))
                foreach (var entry in (IEnumerable)value) if (entry is string) list.Add((string)entry);
            return list;
        }

        // ----- notices ---------------------------------------------------------------------------

        // Posts and challenges already known (the first load after a start only learns them), and when
        // each poster last raised a notice (at most one per poster per half hour).
        readonly Dictionary<string, long> heardPosts = new Dictionary<string, long>();
        readonly Dictionary<string, string> heardChallenges = new Dictionary<string, string>();
        readonly Dictionary<string, DateTime> lastPostNotice = new Dictionary<string, DateTime>();
        bool lookHeardOnce;
        string lastLookKey = "";
        DateTime lastRenew = DateTime.MinValue;

        void ResetLooking()
        {
            heardPosts.Clear(); heardChallenges.Clear(); lookHeardOnce = false; lastLookKey = "";
        }

        void HeardLooking()
        {
            if (snap == null) return;
            bool first = !lookHeardOnce;
            lookHeardOnce = true;
            bool busy = snap.SelfStatus == "match";
            foreach (var post in snap.Looking)
            {
                long since;
                bool known = heardPosts.TryGetValue(post.Id, out since) && since == post.Since;
                heardPosts[post.Id] = post.Since;
                if (first || known || busy || !post.SameVersion || post.Answered.Length > 0) continue;
                if (MatchNotices == "off" || (MatchNotices == "friends" && !post.Friend)) continue;
                DateTime last;
                if (lastPostNotice.TryGetValue(post.Id, out last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(30)) continue;
                lastPostNotice[post.Id] = DateTime.UtcNow;
                RaiseLook("post", post.Name + " is looking for a match", Games.Name(post.Game) + " " + ActivityText(post.Activity) + ModesSuffix(post.Game, post.Modes) + " · I'll play", post.Game);
            }
            foreach (var c in snap.Challenges)
            {
                string state;
                bool known = heardChallenges.TryGetValue(c.Id, out state) && state == c.State;
                heardChallenges[c.Id] = c.State;
                if (first || known) continue;
                if (c.Incoming && c.State == "pending")
                    RaiseLook("answer", c.Name + " wants to play", Games.Name(c.Game) + " " + ModeText(c.Mode) + " · Accept or decline in the friends list", c.Game);
                else if (c.State == "accepted")
                    RaiseLook("match", "Match with " + c.Name + " is on",
                        snap.SelfGame == c.Game && snap.SelfStatus != "launcher" ? "Go to Online Versus in " + Games.Name(c.Game) : "Start " + Games.Name(c.Game) + " and go to Online Versus", c.Game);
                else if (!c.Incoming && (c.State == "declined" || c.State == "taken"))
                {
                    notice = c.State == "taken" ? c.Name + " is already playing someone else." : c.Name + " can't play right now.";
                    noticeIsError = false;
                }
            }
            // Renew this player's own post while it is on (the service ends it 30 minutes after the last renewal).
            var mine = snap.MyPost;
            if (mine != null && mine.Expires < 20 * 60 && DateTime.UtcNow - lastRenew > TimeSpan.FromMinutes(2))
            {
                lastRenew = DateTime.UtcNow;
                Look(mine.Game, mine.Modes, true);
            }
            string key = (mine == null ? "" : mine.Game) + "|" + string.Join(",", LookGames.ConvertAll(g => g.Game).ToArray());
            if (key != lastLookKey) { lastLookKey = key; if (LookingChanged != null) LookingChanged(this, EventArgs.Empty); }
        }

        void RaiseLook(string kind, string title, string text, string game)
        {
            if (LookNotice != null) LookNotice(this, new LookEventArgs { Kind = kind, Title = title, Text = text, Game = game });
        }

        // ----- actions ---------------------------------------------------------------------------

        // Starts (or renews) this player's post for a game: Online Versus in the given modes (empty: any).
        public void Look(string game, List<string> modes, bool quiet)
        {
            var request = new Dictionary<string, object> { { "op", "look" }, { "game", game }, { "activity", "versus" }, { "modes", modes ?? new List<string>() } };
            Dictionary<string, string> installed = InstalledGames != null ? InstalledGames() : null;
            string version;
            if (installed != null && installed.TryGetValue(game, out version) && version.Length > 0) request["version"] = version;
            Act(request, quiet ? null : "You are looking for a " + Games.Name(game) + " match. Players who have the game can see it now.");
        }

        public void StopLooking()
        {
            Act(new Dictionary<string, object> { { "op", "look_stop" } }, null);
        }

        // Online Versus in which mode: a menu when the game has more than one.
        public void ShowLookMenu(string game, Point screen)
        {
            var g = LookGame(game);
            if (g == null) return;
            if (g.Modes.Count <= 1) { Look(game, new List<string>(), false); return; }
            menu.Items.Clear();
            menu.Items.Add("Any mode", null, delegate { Look(game, new List<string>(), false); });
            foreach (var mode in g.Modes)
            {
                string m = mode;
                menu.Items.Add(ModeText(m) + " only", null, delegate { Look(game, new List<string> { m }, false); });
            }
            menu.Show(screen);
        }

        // The friends list's "Look for a match" row: which game (and mode).
        void ShowGamesMenu(Point screen)
        {
            menu.Items.Clear();
            foreach (var g in LookGames)
            {
                var game = g;
                if (game.Modes.Count <= 1)
                {
                    menu.Items.Add(Games.Name(game.Game) + " Online Versus", null, delegate { Look(game.Game, new List<string>(), false); });
                    continue;
                }
                var parent = new ToolStripMenuItem(Games.Name(game.Game) + " Online Versus") { ForeColor = Ui.Text };
                parent.DropDown.BackColor = menu.BackColor;
                parent.DropDownItems.Add(new ToolStripMenuItem("Any mode", null, delegate { Look(game.Game, new List<string>(), false); }) { ForeColor = Ui.Text });
                foreach (var mode in game.Modes)
                {
                    string m = mode;
                    parent.DropDownItems.Add(new ToolStripMenuItem(ModeText(m) + " only", null, delegate { Look(game.Game, new List<string> { m }, false); }) { ForeColor = Ui.Text });
                }
                menu.Items.Add(parent);
            }
            menu.Show(screen);
        }

        void Answer(LookPost post)
        {
            Act(new Dictionary<string, object> { { "op", "answer" }, { "peer", post.Id } },
                "You asked " + post.Name + " to play. When they accept, start " + Games.Name(post.Game) + " and go to Online Versus.");
        }

        void RespondChallenge(LookChallenge c, bool accept)
        {
            Act(new Dictionary<string, object> { { "op", "challenge_respond" }, { "id", c.Id }, { "accept", accept } },
                accept ? "Match with " + c.Name + " is on: start " + Games.Name(c.Game) + " and go to Online Versus." : null);
        }

        // ----- rows ------------------------------------------------------------------------------

        // At the very top of the list: matches that are on, answers waiting for this player, their own
        // post, everyone else's posts, and "Look for a match" when they have none.
        void AddLookingRows()
        {
            var on = snap.Challenges.FindAll(c => c.State == "accepted");
            var waiting = snap.Challenges.FindAll(c => c.Incoming && c.State == "pending");
            int count = snap.Looking.Count + (snap.MyPost != null ? 1 : 0);
            if (on.Count == 0 && waiting.Count == 0 && count == 0 && snap.LookGames.Count == 0) return;
            AddHeader("Looking for a match", count.ToString());
            foreach (var c in on) rows.Add(new Row { Kind = RowKind.Person, Person = ChallengePerson(c), Section = "matchon", Tag = c });
            foreach (var c in waiting) rows.Add(new Row { Kind = RowKind.Person, Person = ChallengePerson(c), Section = "answer", Tag = c });
            if (snap.MyPost != null)
            {
                var me = new FriendPerson { Id = snap.MyPost.Id, Name = snap.SelfName, Status = snap.SelfStatus, Self = true };
                rows.Add(new Row { Kind = RowKind.Person, Person = me, Section = "mypost", Tag = snap.MyPost });
            }
            foreach (var post in snap.Looking)
            {
                var p = new FriendPerson { Id = post.Id, Name = post.Name, Status = post.Status, Game = post.Game, GameName = post.GameName, Relation = post.Friend ? "friend" : "none" };
                rows.Add(new Row { Kind = RowKind.Person, Person = p, Section = "post", Tag = post });
            }
            if (snap.MyPost == null && snap.LookGames.Count > 0)
                rows.Add(new Row { Kind = RowKind.Button, Text = "Look for a match", Click = delegate { ShowGamesMenu(Cursor.Position); } });
            else if (count == 0) AddText("Nobody is looking for a match right now.");
        }

        FriendPerson ChallengePerson(LookChallenge c)
        {
            FriendPerson friend = snap.Friends.Find(f => f.Id == c.Peer);
            return new FriendPerson { Id = c.Peer, Name = c.Name, Status = friend != null ? friend.Status : "online", Game = c.Game, Relation = friend != null ? "friend" : "none" };
        }

        static string LookSubtitle(Row row)
        {
            var post = row.Tag as LookPost;
            var c = row.Tag as LookChallenge;
            switch (row.Section)
            {
                case "post":
                    if (!post.SameVersion) return Games.Name(post.Game) + " " + post.Version + " · another version than yours";
                    if (post.Answered == "pending") return "You asked to play · waiting for " + post.Name;
                    return Games.Name(post.Game) + (post.GameName.Length > 0 && post.GameName != post.Name ? " as " + post.GameName : "")
                        + ModesSuffix(post.Game, post.Modes) + (post.Note.Length > 0 ? " · “" + post.Note + "”" : "") + " · " + Ago(post.Age);
                case "mypost":
                    return "You · " + Games.Name(post.Game) + " " + ActivityText(post.Activity) + ModesSuffix(post.Game, post.Modes)
                        + " · " + Math.Max(1, post.Expires / 60) + " min left";
                case "answer":
                    return "Wants to play " + Games.Name(c.Game) + " " + ModeText(c.Mode);
                case "matchon":
                    return "Match is on · " + Games.Name(c.Game) + " " + ModeText(c.Mode) + " · go to Online Versus";
            }
            return null;
        }

        // The round buttons of the "looking" rows; false for every other row.
        bool LookButtons(Row row, List<KeyValuePair<HitKind, Rectangle>> list, int x, int y, int s)
        {
            switch (row.Section)
            {
                case "post":
                    var post = (LookPost)row.Tag;
                    if (post.SameVersion && post.Answered.Length == 0) list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Play, new Rectangle(x, y, s, s)));
                    return true;
                case "mypost":
                    list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Cancel, new Rectangle(x, y, s, s)));
                    return true;
                case "answer":
                    list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Decline, new Rectangle(x, y, s, s)));
                    list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Accept, new Rectangle(x - s - Ui.S(6), y, s, s)));
                    return true;
                case "matchon":
                    var c = (LookChallenge)row.Tag;
                    // Not in that game yet: start it from here.
                    if (snap == null || snap.SelfGame != c.Game || snap.SelfStatus == "launcher")
                        list.Add(new KeyValuePair<HitKind, Rectangle>(HitKind.Play, new Rectangle(x, y, s, s)));
                    return true;
            }
            return false;
        }

        // Clicks on the "looking" rows; false when the row is not one of them.
        bool LookClick(Row row, HitKind hit, Point screen)
        {
            switch (row.Section)
            {
                case "post":
                    if (hit == HitKind.Play) { Answer((LookPost)row.Tag); return true; }
                    return false; // the row itself: the person's menu, as elsewhere
                case "mypost":
                    if (hit == HitKind.Cancel) StopLooking();
                    else if (hit == HitKind.Row) ShowLookMenu(((LookPost)row.Tag).Game, screen);
                    return true;
                case "answer":
                    if (hit == HitKind.Accept) RespondChallenge((LookChallenge)row.Tag, true);
                    else if (hit == HitKind.Decline) RespondChallenge((LookChallenge)row.Tag, false);
                    return hit == HitKind.Accept || hit == HitKind.Decline;
                case "matchon":
                    if (hit == HitKind.Play && PlayRequested != null) { PlayRequested(this, new LookEventArgs { Game = ((LookChallenge)row.Tag).Game }); return true; }
                    return false;
            }
            return false;
        }

        // ----- words -----------------------------------------------------------------------------

        static string ActivityText(string activity)
        {
            return activity == "chel" ? "World of CHEL" : activity == "eashl" ? "EASHL" : "Online Versus";
        }

        static string ModeText(string mode)
        {
            if (mode == "competitive") return "Competitive";
            if (mode == "casual") return "Casual";
            if (mode == "unranked") return "Unranked";
            return "Online Versus";
        }

        // " · Competitive" for one mode of a game that has several; nothing for "any" or a single-mode game.
        static string ModesSuffix(string game, List<string> modes)
        {
            if (modes == null || modes.Count != 1 || modes[0] == "versus") return "";
            return " · " + ModeText(modes[0]);
        }

        static string Ago(int seconds)
        {
            if (seconds < 60) return "just now";
            if (seconds < 3600) return (seconds / 60) + " min ago";
            return (seconds / 3600) + " h ago";
        }
    }

    public sealed partial class MainForm
    {
        // ----- the games this PC can play, for the ID service --------------------------------------

        readonly Dictionary<string, KeyValuePair<DateTime, string>> playVersions = new Dictionary<string, KeyValuePair<DateTime, string>>();

        // Every game found here, with the version it runs ("1.00", "1.08"; empty when unknown, as for
        // NHL 27, whose version Faceoff keeps).
        Dictionary<string, string> InstalledGamesForNet()
        {
            var games = new Dictionary<string, string>();
            foreach (var item in items)
                if (item.GameFound && item.State != GameState.Planned && !string.IsNullOrWhiteSpace(item.Profile.id))
                    games[item.Profile.id] = PlayVersion(item);
            return games;
        }

        // The version a PS4 game runs (the update when it is on, else the base game), as the game servers
        // report it: "01.08" -> "1.08". Read at most once a minute per game.
        string PlayVersion(LibraryItem item)
        {
            if (string.IsNullOrWhiteSpace(item.Root) || item.Profile.version_file != null) return "";
            KeyValuePair<DateTime, string> cached;
            string key = item.Profile.id + "|" + item.Root;
            if (playVersions.TryGetValue(key, out cached) && DateTime.UtcNow - cached.Key < TimeSpan.FromMinutes(1)) return cached.Value;
            string version = "";
            try
            {
                var info = ReadParamSfo(Path.Combine(item.Root, "sce_sys", "param.sfo"));
                string baseVersion;
                if (info != null && info.TryGetValue("APP_VER", out baseVersion)) version = baseVersion ?? "";
                string update = GameUpdateVersion(item.Root);
                var toggle = UpdateToggle(item.Profile);
                if (update != null && (toggle == null || ToggleValue(item.Profile, toggle))) version = update;
                var m = Regex.Match(version.Trim(), @"^0*(\d+)\.(\d+)$");
                version = m.Success ? m.Groups[1].Value + "." + m.Groups[2].Value : "";
            }
            catch { version = ""; }
            playVersions[key] = new KeyValuePair<DateTime, string>(DateTime.UtcNow, version);
            return version;
        }

        // ----- wiring ------------------------------------------------------------------------------

        void BuildLooking()
        {
            friends.InstalledGames = InstalledGamesForNet;
            friends.MatchNotices = LauncherSetting("match_notices") as string ?? "everyone";
            friends.LookNotice += delegate(object sender, LookEventArgs e) { NoticeLook(e); };
            friends.PlayRequested += delegate(object sender, LookEventArgs e) { PlayForMatch(e.Game); };
            friends.LookingChanged += delegate { if (library.SelectedItem != null && library.SelectedItem.State == GameState.Ready) UpdateHero(); };
            var lookButton = hero.LookButton;
            lookButton.Click += delegate
            {
                var item = library.SelectedItem;
                if (item == null) return;
                var mine = friends.MyPost;
                if (mine != null && mine.Game == item.Profile.id) friends.StopLooking();
                else friends.ShowLookMenu(item.Profile.id, lookButton.PointToScreen(new Point(0, lookButton.Height + Ui.S(4))));
            };
            BuildTray();
        }

        // The spotlight's "Look for a match" button, for a game that is ready and offers it.
        FlatButton LookButton(LibraryItem item)
        {
            if (friends == null || item == null || !friends.CanLook(item.Profile.id)) return null;
            var mine = friends.MyPost;
            hero.LookButton.Text = mine != null && mine.Game == item.Profile.id ? "Looking for a match · Stop" : "Look for a match";
            return hero.LookButton;
        }

        void PlayForMatch(string game)
        {
            var item = ItemById(game);
            if (item == null) return;
            if (item.State == GameState.Ready) LaunchGame(item, null);
            else { ShowFromTray(); ActivateItem(item); }
        }

        // A notice about matches, like a chat notice: inside the window when it is in front, else a Windows
        // notification (and a flashing taskbar button when the window is open).
        void NoticeLook(LookEventArgs e)
        {
            if (doNotDisturb) return;
            ShowNotice(e.Title, e.Text, "look:" + e.Game);
        }

        void ShowLookingFromNotice()
        {
            ShowFromTray();
            if (!friends.Visible) SetFriendsOpen(true);
            friends.ShowLookingTop();
        }

        // ----- launcher settings (%LOCALAPPDATA%\CrossCrease\launcher.json) ---------------------------

        object LauncherSetting(string key)
        {
            try
            {
                string file = Path.Combine(dataDirectory, "launcher.json");
                if (!File.Exists(file)) return null;
                var settings = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                object value;
                return settings != null && settings.TryGetValue(key, out value) ? value : null;
            }
            catch { return null; }
        }

        void SetLauncherSetting(string key, object value)
        {
            try
            {
                string file = Path.Combine(dataDirectory, "launcher.json");
                Dictionary<string, object> settings = null;
                if (File.Exists(file)) settings = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                if (settings == null) settings = new Dictionary<string, object>();
                settings[key] = value;
                Directory.CreateDirectory(dataDirectory);
                string temp = file + ".tmp";
                File.WriteAllText(temp, serializer.Serialize(settings));
                if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
            }
            catch { }
        }

        // null: not decided yet (the first close asks).
        bool? CloseToTray
        {
            get { var value = LauncherSetting("close_to_tray"); return value is bool ? (bool?)(bool)value : null; }
            set { SetLauncherSetting("close_to_tray", value); }
        }

        // The settings in the menu under the player's name.
        void AddLauncherSettingsItems(ContextMenuStrip target)
        {
            var close = new ToolStripMenuItem("When I close the window") { ForeColor = Ui.Text };
            close.DropDown.BackColor = target.BackColor;
            bool? tray = CloseToTray;
            close.DropDownItems.Add(new ToolStripMenuItem("Keep CrossCrease running in the tray", null, delegate { CloseToTray = true; UpdateTrayIcon(); }) { ForeColor = Ui.Text, Checked = tray == true });
            close.DropDownItems.Add(new ToolStripMenuItem("Quit CrossCrease", null, delegate { CloseToTray = false; UpdateTrayIcon(); }) { ForeColor = Ui.Text, Checked = tray == false });
            target.Items.Add(close);
            var notices = new ToolStripMenuItem("Match notices") { ForeColor = Ui.Text };
            notices.DropDown.BackColor = target.BackColor;
            foreach (var choice in new[] { new[] { "everyone", "From everyone" }, new[] { "friends", "From friends only" }, new[] { "off", "Off" } })
            {
                string value = choice[0];
                notices.DropDownItems.Add(new ToolStripMenuItem(choice[1], null, delegate { SetLauncherSetting("match_notices", value); friends.MatchNotices = value; })
                    { ForeColor = Ui.Text, Checked = friends.MatchNotices == value });
            }
            target.Items.Add(notices);
            AddHardwareSetting(target);
            AddSessionSetting(target);
        }

        // ----- the tray ----------------------------------------------------------------------------

        NotifyIcon trayIcon;
        ContextMenuStrip trayMenu;
        string trayNoticeKey = "";
        DateTime trayNoticeTime = DateTime.MinValue;
        bool quitting, doNotDisturb, trayHintShown;

        void BuildTray()
        {
            trayMenu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false, BackColor = Color.FromArgb(28, 31, 38), ForeColor = Ui.Text, Font = new Font("Segoe UI", 10f)
            };
            // Filled now as well: a menu that is still empty when it is asked to open is cancelled, which
            // made the first right-click do nothing.
            FillTrayMenu();
            trayMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) { FillTrayMenu(); e.Cancel = false; };
            trayIcon = new NotifyIcon { Icon = Icon ?? SystemIcons.Application, Text = "CrossCrease", ContextMenuStrip = trayMenu };
            // Windows 11 does not tell the launcher when its notification is clicked (tested 2026-12-13), so the
            // tray icon opens what the last notice was about, for ten minutes after it.
            trayIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                string key = DateTime.UtcNow - trayNoticeTime < TimeSpan.FromMinutes(10) ? trayNoticeKey : "";
                trayNoticeKey = "";
                OpenFromNotice(key);
            };
            trayIcon.BalloonTipClicked += delegate { string key = trayNoticeKey; trayNoticeKey = ""; OpenFromNotice(key); };
            trayIcon.BalloonTipClosed += delegate { UpdateTrayIcon(); };
            FormClosed += delegate { trayIcon.Visible = false; trayIcon.Dispose(); trayMenu.Dispose(); };
            UpdateTrayIcon();
        }

        // In the tray whenever "keep running in the tray" is chosen; otherwise only to show a notification.
        void UpdateTrayIcon()
        {
            if (trayIcon != null) trayIcon.Visible = CloseToTray == true || !Visible;
        }

        void FillTrayMenu()
        {
            trayMenu.Items.Clear();
            var open = trayMenu.Items.Add("Open CrossCrease", null, delegate { ShowFromTray(); });
            open.Font = new Font(trayMenu.Font, FontStyle.Bold);
            var mine = friends.MyPost;
            if (mine != null) trayMenu.Items.Add("Stop looking for a " + Games.Name(mine.Game) + " match", null, delegate { friends.StopLooking(); });
            else if (friends.LookGames.Count > 0)
            {
                var look = new ToolStripMenuItem("Look for a match") { ForeColor = Ui.Text };
                look.DropDown.BackColor = trayMenu.BackColor;
                foreach (var g in friends.LookGames)
                {
                    string game = g.Game;
                    look.DropDownItems.Add(new ToolStripMenuItem(Games.Name(game) + " Online Versus", null, delegate { friends.Look(game, new List<string>(), false); }) { ForeColor = Ui.Text });
                }
                trayMenu.Items.Add(look);
            }
            trayMenu.Items.Add(new ToolStripMenuItem("Do not disturb", null, delegate { doNotDisturb = !doNotDisturb; }) { ForeColor = Ui.Text, Checked = doNotDisturb });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Quit CrossCrease", null, delegate { QuitLauncher(); });
        }

        void QuitLauncher()
        {
            quitting = true;
            Close();
        }

        public void ShowFromTray()
        {
            if (!Visible) Show();
            Opacity = 1;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            UpdateTrayIcon();
        }

        void HideToTray()
        {
            Hide();
            UpdateTrayIcon();
            if (!trayHintShown && trayIcon != null)
            {
                trayHintShown = true;
                trayNoticeKey = "";
                trayIcon.ShowBalloonTip(6000, "CrossCrease is still running",
                    "You still get messages and see players looking for a match (Online Versus for now). Right-click the icon to quit.", ToolTipIcon.None);
            }
        }

        // After a desktop shortcut started a game: to the tray when the player chose it, else quit as before.
        void CloseAfterLaunch()
        {
            if (CloseToTray == true) HideToTray();
            else QuitLauncher();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing)
            {
                bool? tray = CloseToTray;
                if (tray == null)
                {
                    tray = AskCloseToTray();
                    if (tray == null) { e.Cancel = true; return; }
                    CloseToTray = tray;
                }
                if (tray == true) { e.Cancel = true; HideToTray(); return; }
            }
            if (!InstallAllowsClose(e)) { e.Cancel = true; quitting = false; return; }
            base.OnFormClosing(e);
        }

        // The first close: keep running in the tray or quit (null: the player went back).
        bool? AskCloseToTray()
        {
            using (var dialog = new CloseChoiceDialog())
            {
                var result = dialog.ShowDialog(this);
                if (result == DialogResult.Yes) return true;
                if (result == DialogResult.No) return false;
                return null;
            }
        }

        // ----- notices (chat and matches share them) -------------------------------------------------

        // In front: a notice inside the window. Hidden, minimised or behind another window (a game): a
        // Windows notification, and a flashing taskbar button while the window is open.
        // key: "chat:<friend id>" or "look:<game>", what clicking the notice opens.
        void ShowNotice(string title, string text, string key)
        {
            bool front = Visible && Form.ActiveForm == this && WindowState != FormWindowState.Minimized;
            if (front)
            {
                if (chatToast == null)
                {
                    chatToast = new ChatToast();
                    chatToast.Opened += delegate { OpenFromNotice(chatToast.FriendId); };
                }
                chatToast.ShowFor(this, friends.Visible ? friends.Width : 0, key, title, text);
                return;
            }
            if (Visible)
            {
                var flash = new FlashInfo { Window = Handle, Flags = 3 | 12, Count = 0, Timeout = 0 }; // FLASHW_ALL | FLASHW_TIMERNOFG
                flash.Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(flash);
                try { FlashWindowEx(ref flash); } catch { }
            }
            if (trayIcon == null) return;
            trayNoticeKey = key;
            trayNoticeTime = DateTime.UtcNow;
            trayIcon.Visible = true;
            trayIcon.ShowBalloonTip(8000, title, text, ToolTipIcon.None);
        }

        void OpenFromNotice(string key)
        {
            if (key.StartsWith("chat:", StringComparison.Ordinal)) OpenChatFromNotice(key.Substring(5));
            else if (key.StartsWith("look:", StringComparison.Ordinal)) ShowLookingFromNotice();
            else if (key.Length == 0) ShowFromTray();
        }
    }

    // The first time the window is closed: keep CrossCrease in the tray (messages and match notices keep
    // coming) or quit it. The choice can be changed later in the menu under the player's name.
    sealed class CloseChoiceDialog : Form
    {
        public CloseChoiceDialog()
        {
            Text = "Close CrossCrease";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(24, 27, 34);
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Ui.S(460), Ui.S(214));
            var title = new Label { Text = "Keep CrossCrease running in the tray?", Font = new Font("Segoe UI Semibold", 12f, FontStyle.Bold), AutoSize = false,
                Bounds = new Rectangle(Ui.S(24), Ui.S(20), Ui.S(412), Ui.S(30)), ForeColor = Ui.Text };
            var text = new Label
            {
                Text = "In the tray you still get messages from friends and see players looking for a match (Online Versus for now). " +
                       "You can change this later in the menu under your name.",
                AutoSize = false, Bounds = new Rectangle(Ui.S(24), Ui.S(56), Ui.S(412), Ui.S(70)), ForeColor = Ui.Muted
            };
            var keep = new FlatButton { Kind = ButtonKind.Primary, Text = "Keep running in the tray", Accent = Ui.Brand, Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold) };
            var quit = new FlatButton { Kind = ButtonKind.Secondary, Text = "Quit CrossCrease", Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold) };
            int kw = keep.PreferredWidth() + Ui.S(16), qw = quit.PreferredWidth() + Ui.S(16);
            keep.SetBounds(Ui.S(24), Ui.S(146), kw, Ui.S(44));
            quit.SetBounds(Ui.S(24) + kw + Ui.S(12), Ui.S(146), qw, Ui.S(44));
            keep.Click += delegate { DialogResult = DialogResult.Yes; };
            quit.Click += delegate { DialogResult = DialogResult.No; };
            Controls.AddRange(new Control[] { title, text, keep, quit });
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessDialogKey(keyData);
        }
    }
}
