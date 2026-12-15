using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // crosscrease.com's player list (public/players), shared by the launcher's hover cards and kept for a
    // minute, so hovering over people does not ask the website each time.
    static class PlayerDirectory
    {
        static Dictionary<string, object> answer;
        static DateTime loaded = DateTime.MinValue;
        static bool loading;
        static readonly List<Action> waiting = new List<Action>();

        // The player's entry in a game, or null (not loaded yet, or never played online there).
        public static Dictionary<string, object> Find(string game, string name)
        {
            if (answer == null || string.IsNullOrEmpty(name)) return null;
            foreach (var g in Web.Items(answer, "games"))
                if (Web.Str(g, "game") == game)
                    foreach (var p in Web.Items(g, "players"))
                        if (string.Equals(Web.Str(p, "name"), name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        // Everyone who played online, per game (game id -> players), as last loaded; empty until then.
        public static List<KeyValuePair<string, List<Dictionary<string, object>>>> Games()
        {
            var list = new List<KeyValuePair<string, List<Dictionary<string, object>>>>();
            var got = answer;
            if (got != null)
                foreach (var g in Web.Items(got, "games")) list.Add(new KeyValuePair<string, List<Dictionary<string, object>>>(Web.Str(g, "game"), Web.Items(g, "players")));
            return list;
        }

        // Fetches the list when it is older than a minute; done runs on the UI thread of owner.
        public static void Refresh(Control owner, Action done)
        {
            if (answer != null && DateTime.UtcNow - loaded < TimeSpan.FromMinutes(1)) return;
            waiting.Add(delegate { try { if (!owner.IsDisposed && owner.IsHandleCreated) owner.BeginInvoke(done); } catch (InvalidOperationException) { } });
            if (loading) return;
            loading = true;
            new Thread(delegate()
            {
                string error;
                var got = Web.Get("players", out error);
                lock (waiting)
                {
                    if (got != null) { answer = got; loaded = DateTime.UtcNow; }
                    else loaded = DateTime.UtcNow - TimeSpan.FromSeconds(45); // try again in 15 s
                    loading = false;
                    var calls = waiting.ToArray();
                    waiting.Clear();
                    foreach (var call in calls) call();
                }
            }) { IsBackground = true }.Start();
        }
    }

    // A player's profile card, shown while the pointer rests on them in the friends list (like a chat
    // app's profile popup): their colour, name, the full line of what they are doing, the name they use
    // in each game with a short stat line from crosscrease.com, and how they relate to this player.
    // It never takes focus from the launcher.
    sealed class ProfileCard : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        FriendPerson person;
        string status, relation;
        Color statusColor;

        public ProfileCard()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Card;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        static readonly Color Card = Color.FromArgb(24, 27, 34);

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

        // The mouse goes through to the list underneath.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { m.Result = (IntPtr)(-1); return; } // WM_NCHITTEST: HTTRANSPARENT
            base.WndProc(ref m);
        }

        public FriendPerson Person { get { return person; } }

        // Shows the card for a person next to a row of the list (screen rectangle), on its left side.
        public void ShowFor(Form owner, FriendPerson p, string status, Color statusColor, string relation, Rectangle row)
        {
            person = p; this.status = status; this.statusColor = statusColor; this.relation = relation;
            int width = Ui.S(320);
            int height;
            using (var g = CreateGraphics()) height = Layout(g, width, false);
            var area = Screen.FromRectangle(row).WorkingArea;
            int x = row.Left - width - Ui.S(10);
            if (x < area.Left) x = Math.Min(row.Right + Ui.S(10), area.Right - width);
            int y = Math.Max(area.Top + Ui.S(8), Math.Min(row.Top - Ui.S(10), area.Bottom - height - Ui.S(8)));
            Bounds = new Rectangle(x, y, width, height);
            if (!Visible) { if (Owner != owner) Owner = owner; Show(owner); }
            Invalidate();
            PlayerDirectory.Refresh(this, delegate { if (Visible && person == p) Relayout(); });
        }

        void Relayout()
        {
            int height;
            using (var g = CreateGraphics()) height = Layout(g, Width, false);
            if (height != Height) Height = height;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e) { Layout(e.Graphics, Width, true); }

        // Measures (draw false) or draws the card; returns its height.
        int Layout(Graphics g, int width, bool draw)
        {
            if (person == null) return Ui.S(100);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;
            if (draw) { Ui.HighQuality(g); g.Clear(Card); }
            int pad = Ui.S(18), inner = width - pad * 2;
            int bannerH = Ui.S(62), avatar = Ui.S(72);
            int hash = 0;
            foreach (char c in person.Id) hash = hash * 31 + c;
            var color = Ui.Mix(Ui.FromHsl(Math.Abs(hash % 360), 0.38f, 0.40f), Ui.Theme, 0.15f);
            if (draw)
            {
                using (var banner = new LinearGradientBrush(new Rectangle(0, 0, width, bannerH + 1), Ui.Mix(color, Color.White, 0.08f), Ui.Mix(color, Card, 0.45f), 0f))
                    g.FillRectangle(banner, 0, 0, width, bannerH);
                var a = new Rectangle(pad - Ui.S(4), bannerH - avatar / 2, avatar, avatar);
                using (var ring = new SolidBrush(Card)) g.FillEllipse(ring, Rectangle.Inflate(a, Ui.S(5), Ui.S(5)));
                Ui.DrawAvatar(g, a, person.Id, person.Name);
                int d = Ui.S(18);
                var dot = new Rectangle(a.Right - d, a.Bottom - d, d, d);
                using (var ring = new SolidBrush(Card)) g.FillEllipse(ring, Rectangle.Inflate(dot, Ui.S(4), Ui.S(4)));
                using (var b = new SolidBrush(statusColor)) g.FillEllipse(b, dot);
                if (relation.Length > 0)
                    using (var font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
                    {
                        int tw = TextRenderer.MeasureText(g, relation, font, Size.Empty, flags).Width + Ui.S(16);
                        var tag = new Rectangle(width - pad - tw, bannerH + Ui.S(10), tw, Ui.S(22));
                        using (var path = Ui.Rounded(tag, Ui.F(11)))
                        using (var b = new SolidBrush(Color.FromArgb(28, 255, 255, 255))) g.FillPath(b, path);
                        TextRenderer.DrawText(g, relation, font, tag, Ui.Muted, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
            }
            int y = bannerH + avatar / 2 + Ui.S(12);
            using (var nameFont = Ui.HeavyFont(16f))
            using (var label = new Font("Segoe UI Semibold", 8f, FontStyle.Bold))
            using (var text = new Font("Segoe UI", 9.5f))
            using (var bold = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            using (var small = new Font("Segoe UI", 8.5f))
            {
                if (draw) TextRenderer.DrawText(g, person.Name, nameFont, new Rectangle(pad, y, inner, nameFont.Height), Ui.Text, flags | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                y += nameFont.Height;
                if (draw) TextRenderer.DrawText(g, "CrossCreaseNet", small, new Point(pad + Ui.S(1), y), Ui.Dim, flags);
                y += small.Height + Ui.S(14);

                // The section's panel: what they are doing, in full.
                Func<string, int, int> section = (title, top) =>
                {
                    if (draw)
                    {
                        TextRenderer.DrawText(g, title, label, new Point(pad, top), Ui.Muted, flags);
                    }
                    return top + label.Height + Ui.S(6);
                };
                if (draw) using (var line = new Pen(Color.FromArgb(22, 255, 255, 255))) g.DrawLine(line, pad, y - Ui.S(7), width - pad, y - Ui.S(7));
                y = section(person.Online ? "RIGHT NOW" : "STATUS", y);
                int dotSize = Ui.S(8);
                var size = TextRenderer.MeasureText(g, status, text, new Size(inner - dotSize - Ui.S(10), int.MaxValue), flags | TextFormatFlags.WordBreak);
                if (draw)
                {
                    using (var b = new SolidBrush(statusColor)) g.FillEllipse(b, pad, y + (text.Height - dotSize) / 2, dotSize, dotSize);
                    TextRenderer.DrawText(g, status, text, new Rectangle(pad + dotSize + Ui.S(10), y, inner - dotSize - Ui.S(10), size.Height + 2),
                        person.Online ? Ui.Text : Ui.Muted, flags | TextFormatFlags.WordBreak);
                }
                y += size.Height + Ui.S(16);

                // Their name in each game, with the website's short stat line.
                if (person.Links.Count > 0)
                {
                    y = section("IN GAMES", y);
                    var games = new List<string>(person.Links.Keys);
                    games.Sort(Games.Compare);
                    foreach (var game in games)
                    {
                        string name = person.Links[game];
                        string tagText = Games.Name(game);
                        int tagW = TextRenderer.MeasureText(g, tagText, label, Size.Empty, flags).Width + Ui.S(12);
                        if (draw)
                        {
                            var tag = new Rectangle(pad, y + Ui.S(1), tagW, Ui.S(19));
                            var gc = Games.Color(game);
                            using (var path = Ui.Rounded(tag, Ui.F(5)))
                            using (var b = new SolidBrush(Color.FromArgb(70, gc))) g.FillPath(b, path);
                            TextRenderer.DrawText(g, tagText, label, tag, Ui.Mix(gc, Color.White, 0.65f), flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                            TextRenderer.DrawText(g, name, bold, new Rectangle(pad + tagW + Ui.S(10), y + Ui.S(1), inner - tagW - Ui.S(10), bold.Height), Ui.Text, flags | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                        }
                        y += Ui.S(22);
                        string stats = StatLine(PlayerDirectory.Find(game, name));
                        if (stats.Length > 0)
                        {
                            if (draw) TextRenderer.DrawText(g, stats, small, new Rectangle(pad + tagW + Ui.S(10), y, inner - tagW - Ui.S(10), small.Height), Ui.Muted, flags | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                            y += small.Height;
                        }
                        y += Ui.S(8);
                    }
                    y += Ui.S(6);
                }
                if (draw) TextRenderer.DrawText(g, relation == "Friend" ? "Click to send a message, right-click for more" : "Click for stats and more", small, new Point(pad, y), Ui.Dim, flags);
                y += small.Height + pad;
            }
            if (draw)
                using (var edge = new Pen(Color.FromArgb(26, 255, 255, 255)))
                    g.DrawRectangle(edge, 0, 0, width - 1, y - 1);
            return y;
        }

        // "Gold II · 1240 · 12–4–1" (Online Versus) or "31 games · last on 2 h ago".
        static string StatLine(Dictionary<string, object> p)
        {
            if (p == null) return "";
            var v = Web.Obj(p, "versus");
            var parts = new List<string>();
            if (v != null && Web.Int(v, "games") > 0)
            {
                var tier = Web.Obj(v, "tier");
                if (tier != null && Web.Str(tier, "id") != "unranked") parts.Add(Web.Str(tier, "name") + " · " + Web.Int(v, "rating"));
                else if (tier == null && Web.Int(v, "ratedGames") > 0 && Web.Has(v, "rating")) parts.Add("Rating " + Web.Int(v, "rating")); // a game without ranks
                parts.Add(Web.Int(v, "wins") + "–" + Web.Int(v, "losses") + "–" + Web.Int(v, "overtimeLosses"));
                parts.Add(Web.Int(v, "goalsFor") + " goals");
            }
            else
            {
                int games = Web.Int(p, "games");
                parts.Add(games + (games == 1 ? " online game" : " online games"));
            }
            return string.Join(" · ", parts);
        }
    }
}
