using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // Private chat with a CrossCreaseNet player (a friend, or anyone who allows messages from players
    // who are not friends: on by default, off in the CrossCreaseNet window), inside the friends list. The messages belong to the two
    // CrossCrease IDs on the ID service (send, and state with peer/after), the same ones the games' F3
    // panel shows, so a conversation goes on between launcher and launcher, launcher and game, and game
    // and launcher. Design: crosscrease-id/CHAT.md (phase 1).
    sealed class ChatLine
    {
        public long Id;            // the service's message id; 0 while not sent
        public bool Mine;
        public string Text = "";
        public DateTime Time;      // local time
        public string Nonce;       // ours only: a retry with the same nonce cannot send twice
        public bool Pending, Failed;
        public string Error = "";
    }

    sealed class ChatMessageEventArgs : EventArgs
    {
        public FriendPerson Friend;
        public string Text = "";
    }

    sealed partial class FriendsPanel
    {
        // While a conversation is on screen in the active window it updates every 2 seconds.
        const int ChatSeconds = 2;
        const int MaxChatText = 240, MaxChatLines = 500;

        // A friend sent a message the player is not looking at (the main window shows a notice).
        public event EventHandler<ChatMessageEventArgs> MessageArrived;

        readonly TextBox compose = new TextBox();
        readonly System.Windows.Forms.Timer chatPoll = new System.Windows.Forms.Timer { Interval = ChatSeconds * 1000 };
        FriendPerson chatPeer;                                   // the open conversation, or null: the list
        readonly List<ChatLine> chatLines = new List<ChatLine>();    // from the service, oldest first
        readonly List<ChatLine> pendingLines = new List<ChatLine>(); // sent here, not yet back from the service
        readonly HashSet<long> chatIds = new HashSet<long>();
        long chatCursor;
        bool chatLoading, chatAgain, chatLoaded;
        bool chatCanSend = true;      // the ID service allows "send" to the open conversation
        int chatGeneration;
        string chatNotice = "";
        int chatScroll, chatContentHeight;
        bool chatStick = true;        // follow new messages (the view is at the bottom)
        bool backHover, sendHover;
        ChatLine hoverLine;
        readonly List<ChatItem> chatItems = new List<ChatItem>();

        // The newest message id heard from each friend, so only new ones make a notice.
        readonly Dictionary<string, long> lastHeard = new Dictionary<string, long>();
        bool heardOnce;

        enum ChatItemKind { Note, Bubble, State }
        sealed class ChatItem
        {
            public ChatItemKind Kind;
            public string Text = "";
            public string When = "";  // a bubble's time, and its size
            public Size WhenSize;
            public ChatLine Line;
            public Rectangle Box;     // content coordinates (y from 0)
            public Color Color;
        }

        public bool InChat { get { return chatPeer != null; } }

        // Unread messages from every friend (the top bar's friends button shows them with the requests).
        public int UnreadTotal
        {
            get
            {
                int n = 0;
                if (snap != null) foreach (var f in Contacts()) n += f.Unread;
                return n;
            }
        }

        void InitChat()
        {
            compose.BorderStyle = BorderStyle.None;
            compose.BackColor = Ui.Background;
            compose.ForeColor = Ui.Text;
            compose.Font = new Font("Segoe UI", 10.5f);
            compose.MaxLength = MaxChatText;
            compose.Visible = false;
            compose.HandleCreated += delegate { SetComposeCue(); SendMessage(compose.Handle, EM_SETMARGINS, (IntPtr)3, IntPtr.Zero); };
            compose.KeyDown += ComposeKeyDown;
            compose.GotFocus += delegate { Invalidate(); };
            compose.LostFocus += delegate { Invalidate(); };
            compose.TextChanged += delegate { Invalidate(SendBox); };
            Controls.Add(compose);
            chatPoll.Tick += delegate { if (chatPeer != null && Watched) LoadChat(); };
        }

        void SetComposeCue()
        {
            if (compose.IsHandleCreated)
                SendMessage(compose.Handle, EM_SETCUEBANNER, (IntPtr)1, chatPeer == null ? "Message" : "Message " + chatPeer.Name);
        }

        // ----- opening and closing ------------------------------------------------------------------

        // Opens the conversation with a player (by CrossCrease ID), for a notice that was clicked.
        public bool OpenChatWith(string friendId)
        {
            if (snap == null || id == null) return false;
            foreach (var group in new[] { snap.Friends, snap.Chats, snap.OnlineNow, snap.Everyone })
                foreach (var f in group)
                    if (f.Id == friendId) { OpenChat(f); return true; }
            return false;
        }

        // Everyone this player has a conversation with: friends and the chats with other players.
        List<FriendPerson> Contacts()
        {
            var all = new List<FriendPerson>();
            if (snap != null) { all.AddRange(snap.Friends); all.AddRange(snap.Chats); }
            return all;
        }

        void OpenChat(FriendPerson p)
        {
            HideCard();
            bool same = chatPeer != null && chatPeer.Id == p.Id;
            chatPeer = p;
            if (!same)
            {
                chatGeneration++;
                chatLines.Clear(); pendingLines.Clear(); chatIds.Clear();
                chatCursor = 0; chatLoaded = false; chatNotice = ""; chatCanSend = true;
                compose.ReadOnly = false;
                chatScroll = 0; chatStick = true;
                compose.Text = "";
            }
            search.Visible = false;
            compose.Visible = true;
            SetComposeCue();
            PerformLayout();
            compose.Focus();
            chatPoll.Start();
            LayoutChat();
            LoadChat();
        }

        void CloseChat()
        {
            if (chatPeer == null) return;
            chatGeneration++;
            chatPeer = null;
            chatPoll.Stop();
            chatLines.Clear(); pendingLines.Clear(); chatIds.Clear(); chatItems.Clear();
            compose.Text = "";
            compose.Visible = false;
            search.Visible = true;
            backHover = sendHover = false; hoverLine = null;
            PerformLayout();
            Rebuild();
            if (CountsChanged != null) CountsChanged(this, EventArgs.Empty);
        }

        void ResetChat()
        {
            if (chatPeer != null) CloseChat();
            lastHeard.Clear();
            heardOnce = false;
        }

        // ----- talking to the ID service -----------------------------------------------------------

        void LoadChat()
        {
            if (chatPeer == null || id == null || closing) return;
            if (chatLoading) { chatAgain = true; return; }
            chatLoading = true;
            var me = id;
            string peer = chatPeer.Id;
            long after = chatCursor;
            int gen = chatGeneration;
            var worker = new Thread(delegate()
            {
                Dictionary<string, object> answer = null;
                int status = 0;
                try { status = me.Call(new Dictionary<string, object> { { "op", "state" }, { "peer", peer }, { "after", after } }, out answer); }
                catch { }
                Post(delegate
                {
                    chatLoading = false;
                    bool rerun = chatAgain || gen != chatGeneration;
                    chatAgain = false;
                    if (gen == chatGeneration && chatPeer != null) ApplyChat(status, answer);
                    if (rerun) LoadChat();
                });
            }) { IsBackground = true };
            worker.Start();
        }

        void ApplyChat(int status, Dictionary<string, object> answer)
        {
            if (status != 200)
            {
                if (status == 401 && Flag(answer, "signedOut")) { CrossCreaseId.Remove(); Start(); if (SignedOut != null) SignedOut(this, EventArgs.Empty); return; }
                chatNotice = CrossCreaseId.Problem(status, answer);
                LayoutChat();
                return;
            }
            chatNotice = "";
            bool added = false;
            foreach (var m in Items(answer, "messages"))
            {
                long mid = Long(m, "id");
                if (mid <= 0 || chatIds.Contains(mid)) continue;
                chatIds.Add(mid);
                chatLines.Add(new ChatLine { Id = mid, Mine = Flag(m, "mine"), Text = CrossCreaseId.Str(m, "text"), Time = FromUnix(Long(m, "time")) });
                added = true;
            }
            if (added) chatLines.Sort((a, b) => a.Id.CompareTo(b.Id));
            if (chatLines.Count > MaxChatLines) { chatLines.RemoveRange(0, chatLines.Count - MaxChatLines); }
            chatCursor = Math.Max(chatCursor, Long(answer, "cursor"));
            pendingLines.RemoveAll(l => l.Id > 0 && chatIds.Contains(l.Id));
            chatLoaded = true;
            // The friends and other chats came with the conversation: unread counts and where they are.
            var friends = new List<FriendPerson>();
            foreach (var f in Items(answer, "friends")) friends.Add(Person(f, "friend"));
            var chats = new List<FriendPerson>();
            foreach (var f in Items(answer, "others")) chats.Add(Person(f, null));
            bool stillFriend = false;
            foreach (var f in friends) if (f.Id == chatPeer.Id) { stillFriend = true; f.Unread = 0; }
            foreach (var f in chats) if (f.Id == chatPeer.Id) f.Unread = 0;
            if (snap != null)
            {
                SortFriends(friends);
                snap.Friends = friends;
                if (answer.ContainsKey("others")) snap.Chats = chats;
                SyncChatPeer();
            }
            // peerCanSend: whether this player may write to the open conversation; an older ID service
            // does not send it and allows friends only.
            object canSend;
            if (answer.TryGetValue("peerCanSend", out canSend) && canSend is bool) chatCanSend = (bool)canSend;
            else chatCanSend = stillFriend;
            if (!chatCanSend)
                chatNotice = answer.ContainsKey("peerCanSend") ? chatPeer.Name + " only takes messages from friends. Add them as a friend to write."
                    : "You and " + chatPeer.Name + " are not friends. Messages cannot be sent.";
            compose.ReadOnly = !chatCanSend;
            HeardMessages(Contacts());
            LayoutChat();
            if (CountsChanged != null) CountsChanged(this, EventArgs.Empty);
        }

        void SendCompose()
        {
            string text = compose.Text.Trim();
            if (text.Length == 0 || chatPeer == null || id == null || !chatCanSend) return;
            var clean = new System.Text.StringBuilder();
            foreach (char c in text) if (c >= 32 && c != 127 && !char.IsSurrogate(c)) clean.Append(c);
            text = clean.ToString().Trim();
            if (text.Length == 0) { compose.Text = ""; return; }
            var bytes = new byte[12];
            using (var random = System.Security.Cryptography.RandomNumberGenerator.Create()) random.GetBytes(bytes);
            var line = new ChatLine { Mine = true, Text = text, Time = DateTime.Now, Nonce = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant() };
            pendingLines.Add(line);
            compose.Text = "";
            chatStick = true;
            SendLine(line);
        }

        void SendLine(ChatLine line)
        {
            if (chatPeer == null || id == null) return;
            line.Pending = true; line.Failed = false; line.Error = "";
            LayoutChat();
            var me = id;
            string peer = chatPeer.Id;
            int gen = chatGeneration;
            var worker = new Thread(delegate()
            {
                Dictionary<string, object> answer = null;
                int status = 0;
                try
                {
                    status = me.Call(new Dictionary<string, object> { { "op", "send" }, { "peer", peer }, { "text", line.Text }, { "nonce", line.Nonce } }, out answer);
                    // Not reached: try once more with the same nonce (the service keeps one copy).
                    if (status == 0) { Thread.Sleep(1500); status = me.Call(new Dictionary<string, object> { { "op", "send" }, { "peer", peer }, { "text", line.Text }, { "nonce", line.Nonce } }, out answer); }
                }
                catch { }
                Post(delegate
                {
                    if (gen != chatGeneration) return;
                    if (status == 401 && Flag(answer, "signedOut")) { CrossCreaseId.Remove(); Start(); if (SignedOut != null) SignedOut(this, EventArgs.Empty); return; }
                    line.Pending = false;
                    if (status == 200) { line.Id = Long(answer, "id"); LoadChat(); }
                    else { line.Failed = true; line.Error = CrossCreaseId.Problem(status, answer); }
                    LayoutChat();
                });
            }) { IsBackground = true };
            worker.Start();
        }

        // After every friends answer: the open conversation follows its friend's newest state, and a
        // message from a friend the player is not looking at raises MessageArrived (not on the first
        // answer, whose messages are not news).
        void HeardMessages(List<FriendPerson> friends)
        {
            foreach (var f in friends)
            {
                if (f.LastId <= 0) continue;
                long heard;
                bool known = lastHeard.TryGetValue(f.Id, out heard);
                if (known && f.LastId <= heard) continue;
                lastHeard[f.Id] = f.LastId;
                if (!heardOnce || f.LastMine || f.Unread == 0) continue;
                if (chatPeer != null && chatPeer.Id == f.Id && Watched) continue;
                if (MessageArrived != null) MessageArrived(this, new ChatMessageEventArgs { Friend = f, Text = f.LastText });
            }
            heardOnce = true;
        }

        void SyncChatPeer()
        {
            if (chatPeer == null || snap == null) return;
            foreach (var f in Contacts())
                if (f.Id == chatPeer.Id) { chatPeer = f; return; }
        }

        static void SortFriends(List<FriendPerson> friends)
        {
            friends.Sort(delegate(FriendPerson a, FriendPerson b)
            {
                if (a.Online != b.Online) return a.Online ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        static long Long(Dictionary<string, object> item, string key)
        {
            object value;
            if (item == null || !item.TryGetValue(key, out value) || value == null) return 0;
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            if (value is decimal) return (long)(decimal)value;
            if (value is double) return (long)(double)value;
            return 0;
        }

        static DateTime FromUnix(long seconds)
        {
            return seconds <= 0 ? DateTime.Now : new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds).ToLocalTime();
        }

        // ----- layout -----------------------------------------------------------------------------

        Rectangle BackBox { get { return new Rectangle(Pad - Ui.S(8), (Band - Ui.S(36)) / 2, Ui.S(36), Ui.S(36)); } }
        Rectangle ComposeField { get { return new Rectangle(Pad, Height - Ui.S(20) - Ui.S(44), Width - Pad * 2, Ui.S(44)); } }
        Rectangle SendBox { get { var f = ComposeField; int s = Ui.S(32); return new Rectangle(f.Right - s - Ui.S(6), f.Y + (f.Height - s) / 2, s, s); } }
        int ChatTop { get { return Band + Ui.S(4); } }
        int ChatBottom { get { return ComposeField.Y - Ui.S(10); } }
        int ChatView { get { return Math.Max(1, ChatBottom - ChatTop); } }

        const TextFormatFlags BubbleFlags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

        static Font ChatFont() { return new Font("Segoe UI", 10f); }
        static Font SmallFont() { return new Font("Segoe UI", 8.5f); }

        void LayoutComposer()
        {
            var field = ComposeField;
            int h = compose.PreferredHeight;
            compose.SetBounds(field.X + Ui.S(14), field.Y + (field.Height - h) / 2, field.Width - Ui.S(14) - Ui.S(46), h);
        }

        // Measures every message into bubbles (with their time) and notes (content coordinates).
        void LayoutChat()
        {
            chatItems.Clear();
            if (chatPeer == null) { Invalidate(); return; }
            int width = Width - Pad * 2;
            int maxBubble = Math.Max(Ui.S(120), width * 4 / 5);
            int padX = Ui.S(12), padY = Ui.S(7);
            int y = Ui.S(12);
            using (var g = CreateGraphics())
            using (var font = ChatFont())
            using (var small = SmallFont())
            {
                Action<string, Color> note = (text, color) =>
                {
                    var size = TextRenderer.MeasureText(g, text, small, new Size(width - Ui.S(20), 0), BubbleFlags);
                    chatItems.Add(new ChatItem { Kind = ChatItemKind.Note, Text = text, Color = color, Box = new Rectangle(Pad + Ui.S(10), y, width - Ui.S(20), size.Height) });
                    y += size.Height + Ui.S(12);
                };
                note("Messages reach " + chatPeer.Name + " in the launcher and in every CrossCrease game. They are kept for 7 days.", Ui.Dim);

                var lines = new List<ChatLine>(chatLines);
                foreach (var l in pendingLines) if (l.Id == 0 || !chatIds.Contains(l.Id)) lines.Add(l);
                if (!chatLoaded && lines.Count == 0) note("Loading...", Ui.Muted);
                else if (lines.Count == 0) note(chatCanSend ? "No messages yet. Say hello to " + chatPeer.Name + "." : "No messages yet.", Ui.Muted);

                ChatLine previous = null;
                foreach (var line in lines)
                {
                    if (previous != null && previous.Mine != line.Mine) y += Ui.S(6);
                    // Width first, then the height at exactly the width it is drawn with (so the wrap
                    // measured is the wrap drawn).
                    var text = TextRenderer.MeasureText(g, line.Text, font, new Size(maxBubble - padX * 2, 0), BubbleFlags);
                    int bw = Math.Min(maxBubble, text.Width + padX * 2 + Ui.S(4));
                    int th = TextRenderer.MeasureText(g, line.Text, font, new Size(bw - padX * 2, 0), BubbleFlags).Height;
                    // The time, small in the lower right corner: next to a short message, else below the text.
                    string when = TimeLabel(line.Time);
                    var stamp = TextRenderer.MeasureText(g, when, small, Size.Empty, BubbleFlags | TextFormatFlags.SingleLine);
                    bool beside = th < font.Height * 3 / 2 && bw + Ui.S(8) + stamp.Width <= maxBubble;
                    bw = beside ? bw + Ui.S(8) + stamp.Width : Math.Max(bw, Math.Min(maxBubble, stamp.Width + padX * 2));
                    int bh = th + padY * 2 + (beside ? 0 : stamp.Height + Ui.S(1));
                    int bx = line.Mine ? Pad + width - bw : Pad;
                    chatItems.Add(new ChatItem { Kind = ChatItemKind.Bubble, Text = line.Text, When = when, WhenSize = stamp, Line = line, Box = new Rectangle(bx, y, bw, bh) });
                    y += bh + Ui.S(4);
                    string state = line.Pending ? "Sending..." : line.Failed ? (line.Error.Length > 0 ? line.Error + " " : "Not sent. ") + "Click to try again." : "";
                    if (state.Length > 0)
                    {
                        var size = TextRenderer.MeasureText(g, state, small, new Size(maxBubble, 0), BubbleFlags);
                        int sx = line.Mine ? Pad + width - size.Width : Pad;
                        chatItems.Add(new ChatItem { Kind = ChatItemKind.State, Text = state, Line = line, Color = line.Failed ? Ui.Amber : Ui.Dim, Box = new Rectangle(sx, y, size.Width + Ui.S(1), size.Height) });
                        y += size.Height + Ui.S(6);
                    }
                    previous = line;
                }
                y += Ui.S(4);
                if (chatNotice.Length > 0) note(chatNotice, Ui.Amber);
                else if (chatLoaded && !chatPeer.Online)
                    note(chatPeer.Name + " is offline. They will see your messages the next time they are on CrossCreaseNet.", Ui.Muted);
            }
            chatContentHeight = y;
            ClampChatScroll();
            Invalidate();
        }

        // The time alone today, "Yesterday 21:40", and with the date before that.
        static string TimeLabel(DateTime t)
        {
            var today = DateTime.Now.Date;
            string clock = t.ToString("t");
            if (t.Date >= today) return clock;
            if (t.Date == today.AddDays(-1)) return "Yesterday " + clock;
            return t.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture) + " " + clock;
        }

        void ClampChatScroll()
        {
            int max = Math.Max(0, chatContentHeight - ChatView);
            if (chatStick) chatScroll = max;
            chatScroll = Math.Max(0, Math.Min(chatScroll, max));
        }

        // Content y 0 is drawn here: short conversations sit at the bottom, next to the message box.
        int ChatOrigin { get { return ChatTop + Math.Max(0, ChatView - chatContentHeight) - chatScroll; } }

        // ----- drawing ----------------------------------------------------------------------------

        void PaintChat(Graphics g)
        {
            // Top band: back, the friend's name and where they are, collapse.
            using (var bar = new SolidBrush(Ui.BarColor)) g.FillRectangle(bar, 0, 0, Width, Band);
            using (var line = new Pen(Hairline, Math.Max(1f, Ui.F(1))))
            {
                g.DrawLine(line, 0, 0, Width, 0);
                g.DrawLine(line, 0, Band - 1, Width, Band - 1);
            }
            var back = BackBox;
            using (var path = Ui.Rounded(back, Ui.F(8))) using (var brush = new SolidBrush(Color.FromArgb(backHover ? 60 : 38, 255, 255, 255))) g.FillPath(brush, path);
            using (var pen = new Pen(Ui.Text, Ui.F(1.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                float cx = back.X + back.Width / 2f, cy = back.Y + back.Height / 2f, a = Ui.F(5);
                g.DrawLines(pen, new[] { new PointF(cx + a * 0.4f, cy - a), new PointF(cx - a * 0.6f, cy), new PointF(cx + a * 0.4f, cy + a) });
            }
            int x = back.Right + Ui.S(12);
            int right = CloseBox.X - Ui.S(8);
            using (var title = Ui.HeavyFont(15f))
            using (var label = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            {
                int titleHeight = TextRenderer.MeasureText(g, "Ag", title, Size.Empty, TextFormatFlags.NoPadding).Height;
                int top = (Band - titleHeight - label.Height - Ui.S(2)) / 2;
                TextRenderer.DrawText(g, chatPeer.Name, title, new Rectangle(x, top, right - x, titleHeight), Ui.Text,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, StatusText(chatPeer).ToUpperInvariant(), label, new Rectangle(x, top + titleHeight + Ui.S(2), right - x, label.Height),
                    chatPeer.Online ? Ui.Mix(StatusColor(chatPeer), Ui.Muted, 0.35f) : Ui.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
            DrawCollapse(g, CloseBox, closeHover);

            // Messages.
            var clip = new Rectangle(0, ChatTop, Width, ChatBottom - ChatTop);
            g.SetClip(clip);
            int origin = ChatOrigin;
            using (var font = ChatFont())
            using (var small = SmallFont())
                foreach (var item in chatItems)
                {
                    var box = item.Box;
                    box.Y += origin;
                    if (item.Kind != ChatItemKind.Bubble) box.Height += Ui.S(8);
                    if (box.Bottom < clip.Top || box.Top > clip.Bottom) continue;
                    const TextFormatFlags flags = BubbleFlags | TextFormatFlags.PreserveGraphicsClipping;
                    switch (item.Kind)
                    {
                        case ChatItemKind.Note:
                            TextRenderer.DrawText(g, item.Text, small, box, item.Color, flags | TextFormatFlags.HorizontalCenter);
                            break;
                        case ChatItemKind.State:
                            TextRenderer.DrawText(g, item.Text, small, box, item.Color, flags);
                            break;
                        default:
                            var line = item.Line;
                            Color fill = line.Mine ? Ui.Mix(Crease, Ui.Background, line.Pending || line.Failed ? 0.72f : 0.6f)
                                : Ui.Mix(WashAt(box.Y + box.Height / 2), Color.White, 0.09f);
                            if (line.Failed && hoverLine == line) fill = Ui.Mix(fill, Color.White, 0.08f);
                            using (var path = Ui.Rounded(box, Ui.F(12)))
                            using (var brush = new SolidBrush(fill))
                                g.FillPath(brush, path);
                            // A little room below: the edit-control wrap leaves out a last line that does not
                            // fit its rectangle entirely.
                            var inner = new Rectangle(box.X + Ui.S(12), box.Y + Ui.S(7), box.Width - Ui.S(24), box.Height - Ui.S(14) + Ui.S(8));
                            TextRenderer.DrawText(g, item.Text, font, inner, line.Pending ? Ui.Muted : Ui.Text, flags);
                            TextRenderer.DrawText(g, item.When, small, new Rectangle(box.Right - Ui.S(12) - item.WhenSize.Width, box.Bottom - Ui.S(7) - item.WhenSize.Height,
                                item.WhenSize.Width + Ui.S(2), item.WhenSize.Height + Ui.S(4)), Ui.Muted, flags | TextFormatFlags.SingleLine);
                            break;
                    }
                }
            g.ResetClip();
            // Scroll bar.
            if (chatContentHeight > ChatView)
            {
                int view = ChatView;
                int thumb = Math.Max(Ui.S(30), view * view / chatContentHeight);
                int y = ChatTop + (view - thumb) * chatScroll / Math.Max(1, chatContentHeight - view);
                using (var path = Ui.Rounded(new RectangleF(Width - Ui.S(7), y, Ui.S(4), thumb), Ui.F(2)))
                using (var brush = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                    g.FillPath(brush, path);
            }

            // Message box with its send button.
            var field = ComposeField;
            var fieldColor = Ui.Mix(WashAt(field.Y + field.Height / 2), Color.White, compose.Focused ? 0.11f : 0.075f);
            if (compose.BackColor != fieldColor) compose.BackColor = fieldColor;
            using (var path = Ui.Rounded(field, Ui.F(10)))
            using (var fill = new SolidBrush(fieldColor))
                g.FillPath(fill, path);
            var send = SendBox;
            bool ready = compose.Text.Trim().Length > 0;
            Color sendFill = ready ? (sendHover ? Ui.Mix(Crease, Color.White, 0.16f) : Crease) : Color.FromArgb(sendHover ? 40 : 22, 255, 255, 255);
            using (var brush = new SolidBrush(sendFill)) g.FillEllipse(brush, send);
            using (var pen = new Pen(ready ? Color.FromArgb(12, 14, 18) : Ui.Muted, Ui.F(1.8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                float cx = send.X + send.Width / 2f, cy = send.Y + send.Height / 2f, a = Ui.F(5.5f);
                g.DrawLine(pen, cx, cy + a, cx, cy - a);
                g.DrawLines(pen, new[] { new PointF(cx - a * 0.8f, cy - a * 0.2f), new PointF(cx, cy - a), new PointF(cx + a * 0.8f, cy - a * 0.2f) });
            }
        }

        // ----- input ------------------------------------------------------------------------------

        void ComposeKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendCompose(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CloseChat(); }
        }

        ChatLine FailedLineAt(Point point)
        {
            int origin = ChatOrigin;
            if (point.Y < ChatTop || point.Y > ChatBottom) return null;
            foreach (var item in chatItems)
            {
                if (item.Line == null || !item.Line.Failed) continue;
                var box = item.Box;
                box.Y += origin;
                if (box.Contains(point)) return item.Line;
            }
            return null;
        }

        void ChatMouseMove(Point p)
        {
            bool b = BackBox.Contains(p), s = SendBox.Contains(p), c = CloseBox.Contains(p);
            var line = FailedLineAt(p);
            if (b != backHover || s != sendHover || c != closeHover || line != hoverLine)
            {
                backHover = b; sendHover = s; closeHover = c; hoverLine = line;
                Invalidate();
            }
            Cursor = b || s || c || line != null ? Cursors.Hand : ComposeField.Contains(p) ? Cursors.IBeam : Cursors.Default;
        }

        void ChatMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (CloseBox.Contains(e.Location)) { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); return; }
            if (BackBox.Contains(e.Location)) { CloseChat(); return; }
            if (SendBox.Contains(e.Location)) { SendCompose(); compose.Focus(); return; }
            if (ComposeField.Contains(e.Location)) { compose.Focus(); return; }
            var line = FailedLineAt(e.Location);
            if (line != null) SendLine(line);
        }

        void ChatMouseWheel(MouseEventArgs e)
        {
            chatScroll -= e.Delta * Ui.S(54) / 120;
            int max = Math.Max(0, chatContentHeight - ChatView);
            chatScroll = Math.Max(0, Math.Min(chatScroll, max));
            chatStick = chatScroll >= max - Ui.S(4);
            Invalidate();
        }
    }

    // A small notice in the launcher window for a new message: the friend and the text. Clicking it
    // opens the conversation; it goes by itself after a few seconds.
    sealed class ChatToast : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        static readonly Color Card = Color.FromArgb(24, 27, 34);
        static readonly Color Crease = Color.FromArgb(140, 192, 242);
        readonly System.Windows.Forms.Timer life = new System.Windows.Forms.Timer { Interval = 7000 };
        string name = "", text = "";
        bool hover;
        public string FriendId = "";
        public event EventHandler Opened;

        public ChatToast()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Card;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            life.Tick += delegate { life.Stop(); Hide(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
                cp.ClassStyle |= 0x00020000;          // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2; // DWMWCP_ROUND (Windows 11; ignored before)
            try { DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
        }

        // Shows the notice in the bottom right corner of the owner window, left of the friends list
        // (right: its width, 0 when it is closed) so it never covers the message box. friendId: what a
        // click opens ("chat:<id>" or "look:<game>").
        public void ShowFor(Form owner, int right, string friendId, string friendName, string message)
        {
            FriendId = friendId; name = friendName; text = message;
            var client = owner.RectangleToScreen(owner.ClientRectangle);
            Size = new Size(Ui.S(340), Ui.S(74));
            Location = new Point(client.Right - right - Width - Ui.S(24), client.Bottom - Height - Ui.S(24));
            if (!Visible) Show(owner);
            Invalidate();
            life.Stop(); life.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            int pad = Ui.S(16);
            using (var edge = new SolidBrush(Crease)) g.FillRectangle(edge, 0, 0, Ui.S(3), Height);
            using (var bold = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
            using (var body = new Font("Segoe UI", 10f))
            {
                int y = (Height - bold.Height - body.Height - Ui.S(2)) / 2;
                TextRenderer.DrawText(g, name, bold, new Rectangle(pad, y, Width - pad * 2, bold.Height), Ui.Text,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, text, body, new Rectangle(pad, y + bold.Height + Ui.S(2), Width - pad * 2, body.Height), hover ? Ui.Text : Ui.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; life.Stop(); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; life.Start(); Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            Hide();
            if (Opened != null) Opened(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) life.Dispose();
            base.Dispose(disposing);
        }
    }

    public sealed partial class MainForm
    {
        [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FlashInfo info);
        [StructLayout(LayoutKind.Sequential)]
        struct FlashInfo { public uint Size; public IntPtr Window; public uint Flags; public uint Count; public uint Timeout; }

        ChatToast chatToast;

        void BuildChatNotices()
        {
            friends.MessageArrived += delegate(object sender, ChatMessageEventArgs e) { NoticeMessage(e.Friend, e.Text); };
        }

        // A new message: a notice in the window, or a Windows notification (Looking.cs, ShowNotice).
        void NoticeMessage(FriendPerson friend, string text)
        {
            if (doNotDisturb) return;
            ShowNotice(friend.Name, text, "chat:" + friend.Id);
        }

        void OpenChatFromNotice(string friendId)
        {
            ShowFromTray();
            if (!friends.Visible) SetFriendsOpen(true);
            friends.OpenChatWith(friendId);
        }
    }
}
