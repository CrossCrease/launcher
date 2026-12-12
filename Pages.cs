using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CrossCrease
{
    // The header of the Online and Stats pages: the selection bar's surface, a title and a label like
    // the selected game's, and chips on the right (a game switch). Same height as the selection bar
    // and the friends list's band, so the three read as one bar across the window.
    sealed class PageBand : Control
    {
        public string Title = "", Label = "";
        public List<KeyValuePair<string, string>> Chips = new List<KeyValuePair<string, string>>(); // key, text
        public string Chosen;
        public event EventHandler<ChipEventArgs> ChipChosen;
        readonly List<KeyValuePair<string, Rectangle>> boxes = new List<KeyValuePair<string, Rectangle>>();
        string hot;

        public PageBand()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Ui.S(80);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            g.Clear(Ui.BarColor);
            int w = Width, h = Height;
            using (var glow = new LinearGradientBrush(new Rectangle(-1, 0, Math.Max(2, w * 2 / 3 + 2), h), Color.FromArgb(60, Ui.Theme), Color.FromArgb(0, Ui.Theme), 0f))
                g.FillRectangle(glow, 0, 0, w * 2 / 3, h);
            using (var line = new Pen(Color.FromArgb(16, 255, 255, 255), Math.Max(1f, Ui.F(1))))
            {
                g.DrawLine(line, 0, 0, w, 0);
                g.DrawLine(line, 0, h - 1, w, h - 1);
            }
            int pad = Ui.S(32);
            using (var title = Ui.HeavyFont(17f))
            using (var label = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
            {
                int th = TextRenderer.MeasureText(g, "Ag", title, Size.Empty, TextFormatFlags.NoPadding).Height;
                int top = (h - th - label.Height - Ui.S(2)) / 2;
                TextRenderer.DrawText(g, Title, title, new Point(pad - Ui.S(1), top), Ui.Text, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Label.ToUpperInvariant(), label, new Point(pad, top + th + Ui.S(2)), Ui.Muted, TextFormatFlags.NoPadding);
            }
            boxes.Clear();
            using (var font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            {
                int x = w - pad, ch = Ui.S(36);
                for (int i = Chips.Count - 1; i >= 0; i--)
                {
                    var chip = Chips[i];
                    int cw = TextRenderer.MeasureText(chip.Value, font).Width + Ui.S(32);
                    var r = new Rectangle(x - cw, (h - ch) / 2, cw, ch);
                    boxes.Add(new KeyValuePair<string, Rectangle>(chip.Key, r));
                    bool chosen = chip.Key == Chosen, over = chip.Key == hot;
                    int alpha = chosen ? (over ? 70 : 52) : over ? 34 : 0;
                    if (alpha > 0)
                        using (var path = Ui.Rounded(r, Ui.F(8)))
                        using (var brush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                            g.FillPath(brush, path);
                    TextRenderer.DrawText(g, chip.Value, font, r, chosen || over ? Ui.Text : Ui.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    x = r.X - Ui.S(6);
                }
            }
        }

        string ChipAt(Point p) { foreach (var b in boxes) if (b.Value.Contains(p)) return b.Key; return null; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var now = ChipAt(e.Location);
            if (now != hot) { hot = now; Cursor = now != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = null; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var chip = ChipAt(e.Location);
            if (chip != null && e.Button == MouseButtons.Left && ChipChosen != null) ChipChosen(this, new ChipEventArgs { Key = chip });
        }
    }

    public sealed class ChipEventArgs : EventArgs { public string Key; }

    // A scrolling, custom-drawn page body on the library's theme wash. Pages draw their content in
    // PaintContent (immediate mode) and register clickable areas with Hit; hover and the scroll bar
    // are handled here.
    abstract class Canvas : Control
    {
        protected int scroll;
        int contentHeight;
        Point mouse = new Point(-1, -1);
        sealed class HitArea { public Rectangle Rect; public Action Click; public Action<Point> Menu; }
        readonly List<HitArea> hits = new List<HitArea>();
        HitArea hovered;

        protected float RecordingPulse;
        protected readonly List<Rectangle> RecordingAreas = new List<Rectangle>();

        protected Canvas()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Ui.Background;
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
        }

        // Area at the top that does not scroll (a search field); content is clipped below it.
        protected virtual int FixedTop { get { return 0; } }
        protected virtual void PaintFixed(Graphics g) { }
        // Draws the content from y (already scrolled) and returns the bottom of what it drew.
        protected abstract int PaintContent(Graphics g, int y);

        protected void Hit(Rectangle r, Action click, Action<Point> menu = null)
        {
            hits.Add(new HitArea { Rect = r, Click = click, Menu = menu });
        }

        protected bool Hot(Rectangle r) { return r.Contains(mouse); }

        // The library's wash (LibraryView.OnPaint), from this control's top.
        public Color WashAt(int y)
        {
            int height = Math.Max(1, Height);
            int wash = Math.Max(1, Math.Min(height, Math.Max(Ui.S(460), height * 3 / 4)));
            float t = Math.Max(0f, Math.Min(1f, y / (float)wash));
            float factor = t < 0.4f ? t / 0.4f * 0.55f : 0.55f + (t - 0.4f) / 0.6f * 0.45f;
            return Ui.Mix(Ui.LibraryTop, Ui.Background, factor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            g.CompositingQuality = CompositingQuality.AssumeLinear;
            g.Clear(Ui.Background);
            int washHeight = Math.Max(1, Math.Min(Height, Math.Max(Ui.S(460), Height * 3 / 4)));
            using (var wash = new LinearGradientBrush(new Rectangle(0, -1, Math.Max(1, Width), washHeight + 2), Ui.LibraryTop, Ui.Background, 90f))
            {
                var blend = new Blend(3);
                blend.Factors = new[] { 0f, 0.55f, 1f };
                blend.Positions = new[] { 0f, 0.4f, 1f };
                wash.Blend = blend;
                wash.WrapMode = WrapMode.TileFlipXY; // no seam of the start colour at the far edge
                g.FillRectangle(wash, 0, 0, Width, washHeight);
            }
            hits.Clear();
            RecordingAreas.Clear();
            PaintFixed(g);
            int top = FixedTop;
            var state = g.Save();
            g.SetClip(new Rectangle(0, top, Width, Math.Max(0, Height - top)));
            int bottom = PaintContent(g, top - scroll);
            g.Restore(state);
            contentHeight = bottom + scroll - top + Ui.S(28);
            int max = Math.Max(0, contentHeight - (Height - top));
            if (scroll > max) { scroll = max; Invalidate(); }
            int view = Height - top;
            if (contentHeight > view && view > 0)
            {
                int thumb = Math.Max(Ui.S(30), view * view / contentHeight);
                int y = top + (view - thumb) * scroll / Math.Max(1, contentHeight - view);
                using (var path = Ui.Rounded(new RectangleF(Width - Ui.S(7), y, Ui.S(4), thumb), Ui.F(2)))
                using (var brush = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                    g.FillPath(brush, path);
            }
            hovered = Find(mouse);
        }

        HitArea Find(Point p)
        {
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].Rect.Contains(p)) return hits[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            var now = Find(mouse);
            Cursor = now != null && now.Click != null ? Cursors.Hand : Cursors.Default;
            if (now != hovered) { hovered = now; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouse = new Point(-1, -1); hovered = null; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (!ContainsFocus) Focus(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var hit = Find(e.Location);
            if (hit == null) return;
            if (e.Button == MouseButtons.Left && hit.Click != null) hit.Click();
            else if (e.Button == MouseButtons.Right && hit.Menu != null) hit.Menu(PointToScreen(e.Location));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            scroll = Math.Max(0, scroll - e.Delta * Ui.S(60) / 120);
            Invalidate();
        }

        public void ScrollToTop() { scroll = 0; Invalidate(); }

        // ----- drawing helpers ------------------------------------------------------------------

        public const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;

        public static new void Text(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags extra = TextFormatFlags.Default)
        {
            TextRenderer.DrawText(g, text ?? "", font, r, color, Flags | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | extra);
        }

        public static int Measure(Graphics g, string text, Font font)
        {
            return TextRenderer.MeasureText(g, text ?? "", font, Size.Empty, Flags).Width;
        }

        public static void Card(Graphics g, Rectangle r, bool hot, int alpha = 12)
        {
            using (var path = Ui.Rounded(r, Ui.F(10)))
            using (var brush = new SolidBrush(Color.FromArgb(hot ? alpha + 8 : alpha, 255, 255, 255)))
                g.FillPath(brush, path);
        }

        // A section heading: "Playing now  2", the library heading's pattern.
        public static int Heading(Graphics g, int x, int y, string title, string count)
        {
            using (var font = new Font("Segoe UI", 13f, FontStyle.Bold))
            using (var small = new Font("Segoe UI", 10f))
            {
                TextRenderer.DrawText(g, title, font, new Point(x, y), Ui.Text, Flags);
                if (!string.IsNullOrEmpty(count))
                {
                    int w = Measure(g, title, font);
                    TextRenderer.DrawText(g, count, small, new Point(x + w + Ui.S(6), y + font.Height - small.Height - Ui.S(2)), Ui.Muted, Flags);
                }
                return y + font.Height + Ui.S(12);
            }
        }

        // A small tag in the game's colour ("NHL 27"); returns its width.
        public static int GameTag(Graphics g, string game, int x, int y)
        {
            string text = Games.Name(game);
            using (var font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold))
            {
                int w = Measure(g, text, font) + Ui.S(14), h = Ui.S(20);
                var r = new Rectangle(x, y, w, h);
                var color = Games.Color(game);
                using (var path = Ui.Rounded(r, Ui.F(5)))
                using (var brush = new SolidBrush(Color.FromArgb(70, color)))
                    g.FillPath(brush, path);
                TextRenderer.DrawText(g, text, font, r, Ui.Mix(color, Color.White, 0.65f), Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return w;
            }
        }

        // A small action button drawn on the canvas (registered as a hit); returns its width.
        // recording: a red "live" dot before the text, its halo pulsing with RecordingPulse (0..1).
        public int SmallButton(Graphics g, string text, int right, int y, Action click, bool primary = false, bool recording = false)
        {
            using (var font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            {
                int dot = recording ? Ui.S(8) : 0, dotGap = recording ? Ui.S(9) : 0;
                int w = Measure(g, text, font) + Ui.S(28) + dot + dotGap, h = Ui.S(32);
                var r = new Rectangle(right - w, y, w, h);
                bool hot = Hot(r);
                Color fill = primary ? (hot ? Ui.Mix(Ui.Theme, Color.White, 0.16f) : Ui.Theme) : Color.FromArgb(hot ? 60 : 38, 255, 255, 255);
                using (var path = Ui.Rounded(r, Ui.F(8)))
                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
                Color fore = primary && Ui.Luma(Ui.Theme) > 0.55f ? Color.FromArgb(12, 14, 18) : Ui.Text;
                var textArea = r;
                if (recording)
                {
                    float cx = r.X + Ui.S(14) + dot / 2f, cy = r.Y + h / 2f, halo = dot / 2f + Ui.F(5) * RecordingPulse;
                    using (var ring = new SolidBrush(Color.FromArgb((int)(110 * (1 - RecordingPulse)), 255, 70, 70)))
                        g.FillEllipse(ring, cx - halo, cy - halo, halo * 2, halo * 2);
                    using (var red = new SolidBrush(Color.FromArgb(255, 72, 72)))
                        g.FillEllipse(red, cx - dot / 2f, cy - dot / 2f, dot, dot);
                    textArea = new Rectangle(r.X + Ui.S(14) + dot + dotGap, r.Y, r.Width - Ui.S(28) - dot - dotGap, h);
                    RecordingAreas.Add(r);
                }
                TextRenderer.DrawText(g, text, font, textArea, fore, Flags | (recording ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter);
                Hit(r, click);
                return w;
            }
        }

        // ----- a finished game's saved stats (the website's "Game stats"), on the Players and Online pages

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

        protected int BoxScoreHeight(Graphics g, Dictionary<string, object> saved)
        {
            int rows = StatRows(Web.Obj(saved, "values") ?? new Dictionary<string, object>()).Count;
            int goals = Web.Arr(saved, "goals").Count;
            bool beside = Width - Ui.S(64) >= Ui.S(620);
            int statsH = rows > 0 ? Ui.S(30) + rows * Ui.S(26) : 0;
            int goalsH = goals > 0 ? Ui.S(30) + goals * Ui.S(24) : 0;
            return Ui.S(8) + (beside ? Math.Max(statsH, goalsH) : statsH + (statsH > 0 && goalsH > 0 ? Ui.S(14) : 0) + goalsH) + Ui.S(16);
        }

        protected void BoxScore(Graphics g, Dictionary<string, object> saved, Rectangle area, string home, string away)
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

    public sealed partial class MainForm
    {
        LauncherPage currentPage = LauncherPage.Library;
        OnlinePage onlinePage;
        StatsPage statsPage;
        LeaderboardsPage leaderboardsPage;
        ContextMenuStrip profileMenu;

        void BuildPages()
        {
            onlinePage = new OnlinePage { Dock = DockStyle.Fill, Visible = false };
            statsPage = new StatsPage { Dock = DockStyle.Fill, Visible = false };
            leaderboardsPage = new LeaderboardsPage { Dock = DockStyle.Fill, Visible = false };
            leaderboardsPage.PlayerClicked += delegate(object sender, StatsEventArgs e) { ShowStats(e.Game, e.Name); };
            onlinePage.WatchStats += delegate(object sender, StatsEventArgs e) { ShowStats(e.Game, e.Name); };
            statsPage.OwnNames = OwnNames;
            topBar.PageChosen += delegate(object sender, PageEventArgs e)
            {
                ShowPage(e.Page);
                if (e.Page == LauncherPage.Stats) statsPage.OpenOwn(); // the Stats tab opens on your own profile
            };
            topBar.ProfileClicked += delegate(object sender, PointEventArgs e) { ShowProfileMenu(e.Screen); };
            topBar.FriendsClicked += delegate { SetFriendsOpen(!friends.Visible); };
            profileMenu = new ContextMenuStrip
            {
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false, BackColor = Color.FromArgb(28, 31, 38), ForeColor = Ui.Text, Font = new Font("Segoe UI", 10f)
            };
        }

        // This player's name in each game: the names their CrossCreaseNet ID uses there, and else the
        // online ID set in the game's profile (NHL 17's "online_id").
        Dictionary<string, string> OwnNames()
        {
            var names = new Dictionary<string, string>(friends.SelfLinks);
            foreach (var item in items)
            {
                string id = item.Profile.id;
                if (string.IsNullOrEmpty(id) || names.ContainsKey(id) || FindSetting(item.Profile, "online_id") == null) continue;
                string value = SettingValue(item.Profile, "online_id");
                if (!string.IsNullOrWhiteSpace(value)) names[id] = value.Trim();
            }
            return names;
        }

        void ShowPage(LauncherPage page)
        {
            currentPage = page;
            topBar.Page = page;
            SuspendLayout();
            hero.Visible = library.Visible = page == LauncherPage.Library;
            onlinePage.Visible = page == LauncherPage.Online;
            statsPage.Visible = page == LauncherPage.Stats;
            leaderboardsPage.Visible = page == LauncherPage.Leaderboards;
            // A page fills what the top bar and the friends list leave: docked last, so first in z-order.
            if (page == LauncherPage.Online) onlinePage.BringToFront();
            if (page == LauncherPage.Stats) statsPage.BringToFront();
            if (page == LauncherPage.Leaderboards) leaderboardsPage.BringToFront();
            ResumeLayout(true);
            onlinePage.Active = page == LauncherPage.Online;
            statsPage.Active = page == LauncherPage.Stats;
            leaderboardsPage.Active = page == LauncherPage.Leaderboards;
            if (page == LauncherPage.Library) library.Focus();
        }

        // Stats of one player in one game (null name: this player's own, null game: the first game).
        void ShowStats(string game, string name)
        {
            ShowPage(LauncherPage.Stats);
            if (name == null) statsPage.OpenOwn();
            else statsPage.Open(game, name);
        }

        void ShowProfileMenu(Point screen)
        {
            profileMenu.Items.Clear();
            var id = CrossCreaseId.Load();
            if (id == null)
            {
                var join = profileMenu.Items.Add("Join CrossCreaseNet...", null, delegate { ShowCrossCreaseNet(); });
                join.Font = new Font(profileMenu.Font, FontStyle.Bold);
            }
            else
            {
                profileMenu.Items.Add("My stats", null, delegate { ShowStats(null, null); });
                profileMenu.Items.Add("CrossCreaseNet account...", null, delegate { ShowCrossCreaseNet(); });
            }
            profileMenu.Items.Add(new ToolStripSeparator());
            profileMenu.Items.Add("Reload games (F5)", null, delegate { ReloadProfiles(); });
            profileMenu.Items.Add("Import game profile...", null, delegate { ImportProfile(); });
            profileMenu.Items.Add("Open profiles folder", null, delegate { OpenProfilesFolder(); });
            profileMenu.Show(screen);
        }
    }

    public sealed class StatsEventArgs : EventArgs { public string Game, Name; }
}
