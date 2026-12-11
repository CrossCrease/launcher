using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // What crosscrease.com knows about the selected game: its text and modes from the website's games
    // list, its server's numbers, and the games running on it right now.
    public sealed class SpotLive { public string Score, Detail, Home, Away; public int HomeScore, AwayScore; public bool Scored, Starting; }

    // A finished online game: teams, score, who played, and when.
    public sealed class SpotResult { public string Home, Away, HomeTeam, AwayTeam, Detail; public int HomeScore, AwayScore; public bool Scored; }

    public sealed class SpotInfo
    {
        public string About, Tag;
        public bool HasServer;
        public int Online;
        public readonly List<SpotLive> Live = new List<SpotLive>();
        public readonly List<SpotResult> Results = new List<SpotResult>();
    }

    // The library page under the tile row (LibraryView, its child at the top): the selected game's
    // art across the whole page, its name, state and actions, its description, and a row of activity
    // cards (games running now, players online, the latest results), in the manner of a console home
    // screen.
    sealed class HeroPanel : Control
    {
        public LibraryItem Item;
        public Bitmap Poster;
        // The profile's credits logo (for example CrossCrease x Puck Peak), drawn after the title when there is room.
        public Image CreditsLogo;
        // The partner band of the cover; the page shows the credits logo instead.
        public Image Badge;
        public string Detail = "";
        public SpotInfo Info;
        // Download/install progress (0..1), or a negative value when nothing is running.
        public float Progress = -1f;
        // Where the cover's own picture ends in Poster (0..1): wide box art leaves a blurred strip below.
        public float PictureBottom = 1f;
        public readonly FlatButton PrimaryButton = new FlatButton { Kind = ButtonKind.Primary, Text = "Play" };
        public readonly FlatButton SettingsButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "•••" };
        public readonly FlatButton FolderButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Open folder" };
        public event EventHandler LiveClicked;
        // A latest result was clicked (the Online page lists them).
        public event EventHandler ResultsClicked;
        FlatButton[] shownButtons = new FlatButton[0];
        readonly ToolTip tips = new ToolTip { InitialDelay = 250, AutoPopDelay = 15000 };
        Bitmap cache;

        // Layout, worked out in OnLayout and used by painting and the mouse.
        int contentTop, buttonsTop, aboutTop, cardsTop;
        enum CardKind { Live, Online, Result }
        sealed class ActivityCard { public CardKind Kind; public int Index; public Rectangle Rect; }
        readonly List<ActivityCard> cards = new List<ActivityCard>();
        int hoverCard = -1, hoverClip = -1;
        // Text drawn shorter than it is (ending in "..."): where, and the whole text, shown on hover.
        readonly List<KeyValuePair<Rectangle, string>> clipped = new List<KeyValuePair<Rectangle, string>>();

        public HeroPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Background;
            foreach (var button in new[] { PrimaryButton, SettingsButton, FolderButton }) Prepare(button);
            tips.SetToolTip(SettingsButton, "Game settings");
        }

        static void Prepare(FlatButton button)
        {
            button.Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
        }

        int PadX { get { return Ui.S(40); } }
        int ButtonHeight { get { return Ui.S(48); } }
        int CardWidth { get { return Ui.S(250); } }
        int CardHeight { get { return Ui.S(118); } }
        public Size PosterSize { get { return new Size(Ui.S(520), Ui.S(780)); } }
        bool Server { get { return Info != null && Info.HasServer && Item != null; } }
        // The tile row at the top, when there is one.
        Control Row { get { foreach (Control c in Controls) if (c is LibraryView) return c; return null; } }
        int RowBottom { get { var row = Row; return row != null && row.Visible ? row.Bottom : 0; } }
        // How tall the page wants to be: tile row, game, and a row of cards.
        public int PreferredHeight { get { return (Row != null ? ((LibraryView)Row).RowHeight : 0) + Ui.S(214) + Ui.S(70) + CardHeight + Ui.S(40); } }

        public void SetButtons(params FlatButton[] buttons)
        {
            shownButtons = buttons;
            foreach (var button in buttons)
                if (!Controls.Contains(button)) { Prepare(button); Controls.Add(button); }
            var keep = new[] { PrimaryButton, SettingsButton, FolderButton };
            var stale = new List<Control>();
            foreach (Control control in Controls)
                if (control is FlatButton && Array.IndexOf(buttons, control) < 0 && Array.IndexOf(keep, control) < 0) stale.Add(control);
            foreach (var control in stale) { Controls.Remove(control); control.Dispose(); }
            PerformLayout();
        }

        public void SetContent()
        {
            DisposeCache();
            PerformLayout();
            Invalidate(true);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            contentTop = RowBottom + Ui.S(10);
            // Name block: eyebrow, title, state line; then the actions.
            buttonsTop = contentTop + Ui.S(132);
            int bx = PadX, gap = Ui.S(12), h = ButtonHeight;
            foreach (Control control in Controls) if (control is FlatButton) control.Visible = false;
            foreach (var button in shownButtons)
            {
                // The settings button is a square "..." like a console's options button.
                int width = button == SettingsButton ? h : Math.Max(Ui.S(button == PrimaryButton ? 190 : 0), button.PreferredWidth() + Ui.S(8));
                button.SetBounds(bx, buttonsTop, width, h);
                button.Visible = true;
                bx += width + gap;
            }
            aboutTop = buttonsTop + h + Ui.S(22);
            cardsTop = aboutTop + Ui.S(70);

            // Activity cards: games running now, players online, then the latest results; as many as fit.
            cards.Clear();
            if (Server)
            {
                var wanted = new List<ActivityCard>();
                for (int i = 0; i < Info.Live.Count; i++) wanted.Add(new ActivityCard { Kind = CardKind.Live, Index = i });
                wanted.Add(new ActivityCard { Kind = CardKind.Online });
                for (int i = 0; i < Info.Results.Count; i++) wanted.Add(new ActivityCard { Kind = CardKind.Result, Index = i });
                int cx = PadX, cg = Ui.S(14);
                foreach (var card in wanted)
                {
                    if (cx + CardWidth > Width - PadX) break;
                    card.Rect = new Rectangle(cx, cardsTop + Ui.S(28), CardWidth, CardHeight);
                    cards.Add(card);
                    cx += CardWidth + cg;
                }
            }
            DisposeCache();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PerformLayout();
            Invalidate(true);
        }

        void DisposeCache()
        {
            if (cache != null) { cache.Dispose(); cache = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { DisposeCache(); tips.Dispose(); }
            base.Dispose(disposing);
        }

        // ----- mouse: cards open the Online page; cut-off text shows in full -------------------------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int card = cards.FindIndex(delegate(ActivityCard c) { return c.Rect.Contains(e.Location); });
            if (card != hoverCard)
            {
                hoverCard = card;
                DisposeCache();
                Invalidate();
                tips.Hide(this);
                hoverClip = -1;
                if (card >= 0 && cards[card].Kind == CardKind.Result)
                {
                    var x = Info.Results[cards[card].Index];
                    // The players are on the card; the tip adds the teams they played as.
                    string tip = x.Home + " (" + x.HomeTeam + ")  " + (x.Scored ? x.HomeScore + " – " + x.AwayScore : "v") + "  " + x.Away + " (" + x.AwayTeam + ")\n" + x.Detail;
                    tips.Show(tip, this, cards[card].Rect.Left, cards[card].Rect.Bottom + Ui.S(4));
                }
            }
            Cursor = card >= 0 && cards[card].Kind != CardKind.Online ? Cursors.Hand : Cursors.Default;
            if (card >= 0 && cards[card].Kind == CardKind.Result) return;
            int clip = clipped.FindIndex(delegate(KeyValuePair<Rectangle, string> c) { return c.Key.Contains(e.Location); });
            if (clip != hoverClip)
            {
                hoverClip = clip;
                tips.Hide(this);
                if (clip >= 0) tips.Show(Wrap(clipped[clip].Value, 72), this, clipped[clip].Key.Left, clipped[clip].Key.Bottom + Ui.S(4));
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            tips.Hide(this);
            hoverClip = -1;
            if (hoverCard >= 0) { hoverCard = -1; DisposeCache(); Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            var card = cards.Find(delegate(ActivityCard c) { return c.Rect.Contains(e.Location); });
            if (card == null) return;
            if (card.Kind == CardKind.Live && LiveClicked != null) LiveClicked(this, EventArgs.Empty);
            if (card.Kind == CardKind.Result && ResultsClicked != null) ResultsClicked(this, EventArgs.Empty);
        }

        // ----- painting ------------------------------------------------------------------------------

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            if (cache == null) cache = Render();
            e.Graphics.DrawImageUnscaled(cache, 0, 0);
        }

        Bitmap Render()
        {
            int w = Width, h = Height;
            var bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            clipped.Clear();
            using (var g = Graphics.FromImage(bitmap))
            {
                Ui.HighQuality(g);
                g.Clear(Ui.LibraryTop);
                DrawBackdrop(g, w, h);
                if (Item == null)
                {
                    using (var titleFont = Ui.HeavyFont(30f))
                    using (var font = new Font("Segoe UI", 11f))
                    {
                        Draw(g, "No games yet", titleFont, Ui.Text, PadX, contentTop + Ui.S(10));
                        Draw(g, "Import a game profile to build your library.", font, Ui.Muted, PadX, contentTop + Ui.S(66));
                    }
                    return bitmap;
                }
                DrawInfo(g);
                DrawCards(g);
                if (Progress >= 0f)
                {
                    // Under the actions, the width of the main button and a bit.
                    var track = new RectangleF(PadX, buttonsTop + ButtonHeight + Ui.F(8), Ui.F(320), Math.Max(3f, Ui.F(4)));
                    using (var path = Ui.Rounded(track, track.Height / 2f))
                    using (var brush = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillPath(brush, path);
                    var fill = new RectangleF(track.X, track.Y, Math.Max(track.Height, track.Width * Math.Min(1f, Progress)), track.Height);
                    using (var path = Ui.Rounded(fill, track.Height / 2f))
                    using (var brush = new SolidBrush(Color.White)) g.FillPath(brush, path);
                }
            }
            return bitmap;
        }

        // The game's art behind the whole page: a soft wash of the cover's colours everywhere, and the
        // cover itself large on the right, fading into the page towards the text and the bottom.
        void DrawBackdrop(Graphics g, int w, int h)
        {
            var bg = Ui.LibraryTop;
            if (Poster != null)
            {
                using (var tiny = new Bitmap(14, 21, PixelFormat.Format32bppPArgb))
                {
                    using (var tg = Graphics.FromImage(tiny))
                    {
                        tg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        tg.DrawImage(Poster, new Rectangle(0, 0, tiny.Width, tiny.Height));
                    }
                    float bw = w + Ui.F(160), bh = bw * 1.5f;
                    var dest = new RectangleF(-Ui.F(80), h * 0.3f - bh * 0.3f, bw, bh);
                    var matrix = new ColorMatrix(new[] {
                        new[] { 0.6f, 0f, 0f, 0f, 0f }, new[] { 0f, 0.6f, 0f, 0f, 0f }, new[] { 0f, 0f, 0.6f, 0f, 0f },
                        new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } });
                    using (var attributes = new ImageAttributes())
                    {
                        attributes.SetColorMatrix(matrix);
                        attributes.SetWrapMode(WrapMode.TileFlipXY);
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(tiny, new[] { dest.Location, new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom) },
                            new RectangleF(0, 0, tiny.Width, tiny.Height), GraphicsUnit.Pixel, attributes);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    }
                }
                using (var wash = new SolidBrush(Color.FromArgb(150, bg))) g.FillRectangle(wash, 0, 0, w, h);

                // The cover, large, on the right.
                float ph = h * 1.04f, pw = ph * Poster.Width / Poster.Height;
                float px = w - pw * 0.86f, py = -h * 0.02f;
                var art = new RectangleF(px, py, pw, ph);
                var matrix2 = new ColorMatrix(new[] {
                    new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f },
                    new[] { 0f, 0f, 0f, 0.55f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } });
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetColorMatrix(matrix2);
                    g.DrawImage(Poster, new[] { art.Location, new PointF(art.Right, art.Top), new PointF(art.Left, art.Bottom) },
                        new RectangleF(0, 0, Poster.Width, Poster.Height), GraphicsUnit.Pixel, attributes);
                }
                // Fade its left side into the page.
                float fadeW = pw * 0.7f;
                using (var fade = new LinearGradientBrush(new RectangleF(px - 1, 0, fadeW + 2, h), bg, Color.FromArgb(0, bg), 0f))
                {
                    fade.Blend = new Blend(3) { Factors = new[] { 0f, 0.75f, 1f }, Positions = new[] { 0f, 0.45f, 1f } };
                    g.FillRectangle(fade, px, 0, fadeW, h);
                }
                using (var left = new SolidBrush(bg)) g.FillRectangle(left, 0, 0, (int)Math.Ceiling(px), h);
                // And its bottom (the rating marks) into the page, whatever the window's height.
                float artBottom = art.Top + art.Height * PictureBottom;
                float bottomFade = ph * 0.32f, fadeTop = artBottom - bottomFade;
                using (var down = new LinearGradientBrush(new RectangleF(0, fadeTop - 1, w, bottomFade + 2), Color.FromArgb(0, bg), bg, 90f))
                    g.FillRectangle(down, px, fadeTop, w - px, bottomFade);
                if (artBottom < h) using (var below = new SolidBrush(bg)) g.FillRectangle(below, px, artBottom - 1, w - px, h - artBottom + 1);
            }
            else
            {
                using (var glow = new LinearGradientBrush(new Rectangle(-1, 0, w * 2 / 3 + 2, h), Color.FromArgb(70, Ui.Theme), Color.FromArgb(0, Ui.Theme), 0f))
                    g.FillRectangle(glow, 0, 0, w * 2 / 3, h);
            }
            // The top behind the tiles and the bottom behind the cards settle into the page colour.
            int top = Math.Max(1, RowBottom);
            using (var band = new LinearGradientBrush(new Rectangle(0, -1, w, top + 2), Color.FromArgb(120, bg), Color.FromArgb(0, bg), 90f))
                g.FillRectangle(band, 0, 0, w, top);
            int fadeH = h * 40 / 100;
            using (var down = new LinearGradientBrush(new Rectangle(0, h - fadeH - 1, w, fadeH + 2), Color.FromArgb(0, bg), Color.FromArgb(235, bg), 90f))
                g.FillRectangle(down, 0, h - fadeH, w, fadeH);
        }

        void DrawInfo(Graphics g)
        {
            int x = PadX, right = Width - PadX, y = contentTop;
            using (var eyebrowFont = new Font("Segoe UI Semibold", 9f, FontStyle.Bold))
            using (var tagFont = new Font("Segoe UI Semibold", 8f, FontStyle.Bold))
            using (var titleFont = Ui.HeavyFont(34f))
            using (var stateFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
            using (var detailFont = new Font("Segoe UI", 9.5f))
            using (var aboutFont = new Font("Segoe UI", 11f))
            {
                // Eyebrow: system, season, the website's word for how far the game is.
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(Item.Profile.system)) parts.Add(Item.Profile.system.ToUpperInvariant());
                string season = Season(Item.Profile.name);
                if (season != null) parts.Add(season.ToUpperInvariant() + " SEASON");
                float cursor = Draw(g, string.Join("  ·  ", parts.ToArray()), eyebrowFont, Ui.Muted, x, y);
                if (Info != null && !string.IsNullOrWhiteSpace(Info.Tag)) Pill(g, Info.Tag, tagFont, cursor + Ui.F(12), y, Ui.Mix(Ui.Theme, Color.White, 0.45f));

                // Title, then the partner logo when there is room.
                y += Ui.S(20);
                var titleSize = g.MeasureString(Item.Profile.name, titleFont);
                using (var single = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                using (var brush = new SolidBrush(Ui.Text))
                    g.DrawString(Item.Profile.name, titleFont, brush, new RectangleF(x - Ui.F(3), y, right - x, titleSize.Height), single);
                NoteClip(g, Item.Profile.name, titleFont, new RectangleF(x - Ui.F(3), y, right - x, titleSize.Height), false);
                if (CreditsLogo != null && CreditsLogo.Height > 0)
                {
                    float lh = Ui.F(32), lw = lh * CreditsLogo.Width / CreditsLogo.Height;
                    float divider = x + titleSize.Width + Ui.F(8), lx = divider + Ui.F(16), mid = (int)(y + titleSize.Height / 2f);
                    if (lx + lw <= right)
                    {
                        using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, Ui.F(1))))
                            g.DrawLine(pen, divider, mid - Ui.F(16), divider, mid + Ui.F(16));
                        g.DrawImage(CreditsLogo, lx, mid - lh / 2f, lw, lh);
                    }
                }

                // State: a dot, the state, and the detail (version, or what is downloading).
                y += (int)titleSize.Height + Ui.S(4);
                float dot = Ui.F(9);
                var stateSize = g.MeasureString(Ui.StateTitle(Item), stateFont);
                float mid2 = y + stateSize.Height / 2f;
                using (var glow = new SolidBrush(Color.FromArgb(60, Ui.StateColor(Item))))
                    g.FillEllipse(glow, x - Ui.F(3), mid2 - dot / 2f - Ui.F(3), dot + Ui.F(6), dot + Ui.F(6));
                using (var dotBrush = new SolidBrush(Ui.StateColor(Item)))
                    g.FillEllipse(dotBrush, x, mid2 - dot / 2f, dot, dot);
                float sx = Draw(g, Ui.StateTitle(Item), stateFont, Ui.Text, x + dot + Ui.F(8), y);
                if (!string.IsNullOrWhiteSpace(Detail) && right - sx > Ui.F(80))
                    using (var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                    using (var brush = new SolidBrush(Ui.Muted))
                    {
                        var area = new RectangleF((int)(sx + Ui.F(12)), (int)(y + Ui.F(1)), Math.Min(right - sx - Ui.F(12), Ui.F(520)), Ui.F(20));
                        g.DrawString(Detail, detailFont, brush, area, format);
                        NoteClip(g, Detail, detailFont, area, false);
                    }

                // About, under the buttons: up to two lines.
                string about = Info != null && !string.IsNullOrWhiteSpace(Info.About) ? Info.About : Item.Profile.description;
                if (!string.IsNullOrWhiteSpace(about))
                {
                    int lineHeight = (int)Math.Ceiling(aboutFont.GetHeight(g));
                    int width = Math.Min(right - x, Ui.S(600));
                    using (var format = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
                    using (var brush = new SolidBrush(Color.FromArgb(214, 222, 233)))
                    {
                        var area = new RectangleF(x, aboutTop, width, lineHeight * 2 + 1);
                        g.DrawString(about, aboutFont, brush, area, format);
                        NoteClip(g, about, aboutFont, area, true);
                    }
                }
            }
        }

        // The activity cards, glass panels over the art like a console's activity row.
        void DrawCards(Graphics g)
        {
            if (cards.Count == 0) return;
            using (var headFont = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            using (var labelFont = new Font("Segoe UI Semibold", 8f, FontStyle.Bold))
            using (var bigFont = new Font("Segoe UI", 22f, FontStyle.Bold))
            using (var nameFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
            using (var scoreFont = new Font("Segoe UI", 12f, FontStyle.Bold))
            using (var smallFont = new Font("Segoe UI", 9f))
            {
                Draw(g, "Activity", headFont, Ui.Text, PadX, cardsTop);
                for (int i = 0; i < cards.Count; i++)
                {
                    var card = cards[i];
                    var r = card.Rect;
                    bool hot = i == hoverCard && card.Kind != CardKind.Online;
                    using (var path = Ui.Rounded(r, Ui.F(14)))
                    {
                        using (var fill = new SolidBrush(Color.FromArgb(hot ? 150 : 120, 10, 12, 18))) g.FillPath(fill, path);
                        if (hot) using (var lift = new SolidBrush(Color.FromArgb(16, 255, 255, 255))) g.FillPath(lift, path);
                        using (var pen = new Pen(Color.FromArgb(hot ? 60 : 26, 255, 255, 255), Math.Max(1f, Ui.F(1)))) g.DrawPath(pen, path);
                    }
                    int ix = r.X + Ui.S(16), iw = r.Width - Ui.S(32), iy = r.Y + Ui.S(14);
                    if (card.Kind == CardKind.Live)
                    {
                        var live = Info.Live[card.Index];
                        float dot = Ui.F(8);
                        using (var red = new SolidBrush(Color.FromArgb(240, 84, 84))) g.FillEllipse(red, ix, iy + Ui.F(3), dot, dot);
                        float lx = Draw(g, "LIVE", labelFont, Color.FromArgb(255, 150, 150), ix + Ui.S(14), iy);
                        Clip(g, live.Detail, labelFont, Ui.Muted, new Rectangle((int)lx + Ui.S(8), iy, r.Right - Ui.S(16) - (int)lx - Ui.S(8), Ui.S(16)));
                        if (live.Starting)
                            Clip(g, "Game starting", nameFont, Ui.Text, new Rectangle(ix, iy + Ui.S(24), iw, Ui.S(22)));
                        else
                        {
                            // One team a line, the score on the right, as on the result cards.
                            int sw = Ui.S(30);
                            Clip(g, live.Home, nameFont, Ui.Text, new Rectangle(ix, iy + Ui.S(24), iw - sw, Ui.S(22)));
                            Clip(g, live.Away, nameFont, Ui.Text, new Rectangle(ix, iy + Ui.S(48), iw - sw, Ui.S(22)));
                            NoteClip(g, live.Score, nameFont, new RectangleF(ix, iy + Ui.S(24), iw - sw, Ui.S(46)), true, live.Home + "\n" + live.Away);
                            Clip(g, live.Scored ? live.HomeScore.ToString(CultureInfo.InvariantCulture) : "", scoreFont, Ui.Text, new Rectangle(r.Right - Ui.S(16) - sw, iy + Ui.S(22), sw, Ui.S(24)), true);
                            Clip(g, live.Scored ? live.AwayScore.ToString(CultureInfo.InvariantCulture) : "", scoreFont, Ui.Text, new Rectangle(r.Right - Ui.S(16) - sw, iy + Ui.S(46), sw, Ui.S(24)), true);
                        }
                        Draw(g, "Watch on the Online page", smallFont, Ui.Dim, ix, r.Bottom - Ui.S(28));
                    }
                    else if (card.Kind == CardKind.Online)
                    {
                        Draw(g, "ONLINE NOW", labelFont, Ui.Muted, ix, iy);
                        float vx = ix;
                        if (Info.Online > 0)
                        {
                            float dot = Ui.F(10);
                            using (var halo = new SolidBrush(Color.FromArgb(70, Ui.Green))) g.FillEllipse(halo, vx - Ui.F(3), iy + Ui.F(40) - Ui.F(3), dot + Ui.F(6), dot + Ui.F(6));
                            using (var green = new SolidBrush(Ui.Green)) g.FillEllipse(green, vx, iy + Ui.F(40), dot, dot);
                            vx += dot + Ui.F(10);
                        }
                        Draw(g, Info.Online.ToString("N0", CultureInfo.InvariantCulture), bigFont, Ui.Text, vx - Ui.F(3), iy + Ui.S(24));
                        Draw(g, Info.Online == 1 ? "player in " + Item.Profile.name : "players in " + Item.Profile.name, smallFont, Ui.Dim, ix, r.Bottom - Ui.S(28));
                    }
                    else
                    {
                        var x = Info.Results[card.Index];
                        Draw(g, "RESULT", labelFont, Ui.Muted, ix, iy);
                        bool homeWon = x.Scored && x.HomeScore > x.AwayScore, awayWon = x.Scored && x.AwayScore > x.HomeScore;
                        int sw = Ui.S(30);
                        Clip(g, x.Home, nameFont, homeWon || !x.Scored ? Ui.Text : Ui.Muted, new Rectangle(ix, iy + Ui.S(24), iw - sw, Ui.S(22)));
                        Clip(g, x.Away, nameFont, awayWon || !x.Scored ? Ui.Text : Ui.Muted, new Rectangle(ix, iy + Ui.S(48), iw - sw, Ui.S(22)));
                        if (x.Scored)
                        {
                            Clip(g, x.HomeScore.ToString(CultureInfo.InvariantCulture), scoreFont, homeWon ? Ui.Text : Ui.Muted, new Rectangle(r.Right - Ui.S(16) - sw, iy + Ui.S(22), sw, Ui.S(24)), true);
                            Clip(g, x.AwayScore.ToString(CultureInfo.InvariantCulture), scoreFont, awayWon ? Ui.Text : Ui.Muted, new Rectangle(r.Right - Ui.S(16) - sw, iy + Ui.S(46), sw, Ui.S(24)), true);
                        }
                        Clip(g, x.Detail, smallFont, Ui.Dim, new Rectangle(ix, r.Bottom - Ui.S(28), iw, Ui.S(18)));
                    }
                }
            }
        }

        // ----- small drawing helpers -----------------------------------------------------------------

        static void Tile(Graphics g, Rectangle r, Color border, bool hover)
        {
            using (var path = Ui.Rounded(r, Ui.F(10)))
            {
                using (var fill = new SolidBrush(Color.FromArgb(hover ? 26 : 14, 255, 255, 255))) g.FillPath(fill, path);
                using (var pen = new Pen(border.IsEmpty ? Color.FromArgb(20, 255, 255, 255) : border, Math.Max(1f, Ui.F(1)))) g.DrawPath(pen, path);
            }
        }

        static void Pill(Graphics g, string text, Font font, float x, float y, Color tone)
        {
            var size = g.MeasureString(text, font);
            float h = Ui.F(18), w = size.Width + Ui.F(10);
            var rect = new RectangleF((int)x, (int)(y + Ui.F(1)), (int)w, (int)h);
            using (var path = Ui.Rounded(rect, h / 2f))
            using (var fill = new SolidBrush(Color.FromArgb(46, tone))) g.FillPath(fill, path);
            Draw(g, text, font, tone, rect.X + Ui.F(5), rect.Y + (h - size.Height) / 2f);
        }

        // Draws text at a whole-pixel position and returns where it ends.
        static float Draw(Graphics g, string text, Font font, Color color, float x, float y)
        {
            if (string.IsNullOrEmpty(text)) return x;
            using (var brush = new SolidBrush(color)) g.DrawString(text, font, brush, (int)Math.Round(x), (int)Math.Round(y));
            return x + g.MeasureString(text, font).Width;
        }

        // Remembers text that did not fit its area, so hovering it shows all of it. measure: the part
        // drawn in the area (when the tip says more); hover: the area that shows the tip.
        void NoteClip(Graphics g, string text, Font font, RectangleF area, bool wrap, string measure = null, Rectangle? hover = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            string drawn = measure ?? text;
            bool cut = wrap
                ? g.MeasureString(drawn, font, (int)area.Width).Height > area.Height + 1
                : g.MeasureString(drawn, font).Width > area.Width + 1;
            if (cut) clipped.Add(new KeyValuePair<Rectangle, string>(hover ?? Rectangle.Round(area), text));
        }

        // Breaks a long text into lines of about the given length for a tooltip.
        static string Wrap(string text, int width)
        {
            var lines = new List<string>();
            foreach (var paragraph in text.Split('\n'))
            {
                string line = "";
                foreach (var word in paragraph.Split(' '))
                {
                    if (line.Length > 0 && line.Length + 1 + word.Length > width) { lines.Add(line); line = word; }
                    else line = line.Length == 0 ? word : line + " " + word;
                }
                lines.Add(line);
            }
            return string.Join("\n", lines.ToArray());
        }

        static void Clip(Graphics g, string text, Font font, Color color, Rectangle area, bool alignRight = false, bool center = false, bool middle = false)
        {
            if (string.IsNullOrEmpty(text) || area.Width <= 0) return;
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (alignRight) format.Alignment = StringAlignment.Far;
                if (center) format.LineAlignment = StringAlignment.Center;
                if (middle) format.Alignment = StringAlignment.Center;
                g.DrawString(text, font, brush, area, format);
            }
        }

        // "NHL 17" ends the 2016-17 season: the season a game is named after.
        public static string Season(string name)
        {
            var match = Regex.Match(name ?? "", @"\bNHL\s*(\d{2})\b");
            if (!match.Success) return null;
            int n = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return (2000 + n - 1) + "–" + n.ToString("00", CultureInfo.InvariantCulture);
        }
    }

    // ----- MainForm: the website's facts for the spotlight and the library's totals ------------------

    public sealed partial class MainForm
    {
        const string GamesListUrl = "https://crosscrease.com/assets/games.json";
        readonly Dictionary<string, Dictionary<string, object>> webGames = new Dictionary<string, Dictionary<string, object>>();
        readonly Dictionary<string, Dictionary<string, object>> webServers = new Dictionary<string, Dictionary<string, object>>();
        readonly Dictionary<string, List<Dictionary<string, object>>> webLive = new Dictionary<string, List<Dictionary<string, object>>>();
        List<Dictionary<string, object>> webResults = new List<Dictionary<string, object>>(); // newest first, every game
        System.Windows.Forms.Timer webPoll;
        bool webLoading;

        void StartWebLibrary()
        {
            webPoll = new System.Windows.Forms.Timer { Interval = 30000 };
            webPoll.Tick += delegate { if (currentPage == LauncherPage.Library && WindowState != FormWindowState.Minimized) LoadWebLibrary(); };
            webPoll.Start();
            LoadWebLibrary();
        }

        void LoadWebLibrary()
        {
            if (webLoading) return;
            webLoading = true;
            var worker = new Thread(delegate()
            {
                string e1, e2, e3;
                var list = Web.GetUrl(GamesListUrl, out e1);
                var stats = Web.Get("stats", out e2);
                var matches = Web.Get("matches?page=0", out e3);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        webLoading = false;
                        if (list != null)
                        {
                            webGames.Clear();
                            foreach (var game in Web.Items(list, "games")) webGames[Web.Str(game, "id")] = game;
                        }
                        if (stats != null)
                        {
                            webServers.Clear();
                            foreach (var server in Web.Items(stats, "servers")) webServers[Web.Str(server, "game")] = server;
                        }
                        if (matches != null)
                        {
                            webLive.Clear();
                            foreach (var game in Web.Items(matches, "games")) webLive[Web.Str(game, "game")] = Web.Items(game, "live");
                            webResults = Web.Items(matches, "results");
                        }
                        RefreshSpotlight();
                    });
                }
                catch (InvalidOperationException) { }
            }) { IsBackground = true };
            worker.Start();
        }

        void OpenOnline()
        {
            var item = library.SelectedItem;
            ShowPage(LauncherPage.Online);
            if (item != null) onlinePage.ShowGame(item.Profile.id);
        }

        void RefreshSpotlight()
        {
            hero.Info = SpotFor(hero.Item);
            hero.SetContent();
        }

        SpotInfo SpotFor(LibraryItem item)
        {
            if (item == null) return null;
            var info = new SpotInfo();
            string id = item.Profile.id ?? "";
            Dictionary<string, object> game;
            if (webGames.TryGetValue(id, out game))
            {
                info.About = Web.Str(game, "about");
                info.Tag = Web.Str(game, "stateLabel");
            }
            Dictionary<string, object> server;
            if (webServers.TryGetValue(id, out server))
            {
                info.HasServer = true;
                info.Online = Web.Int(server, "playersOnline");
            }
            List<Dictionary<string, object>> live;
            if (webLive.TryGetValue(id, out live))
                foreach (var m in live)
                {
                    var sides = Web.Items(m, "sides");
                    var home = sides.Count > 0 ? sides[0] : null;
                    var away = sides.Count > 1 ? sides[1] : null;
                    // Teams and score as far as the server knows them yet: a game that has just started may
                    // have neither.
                    string ht = Web.Str(home, "team"), at = Web.Str(away, "team");
                    bool scored = Web.Has(home, "score") && Web.Has(away, "score");
                    string score = ht == "" && at == "" && !scored ? "Game starting"
                        : (ht == "" ? "Home" : ht) + "  " + (scored ? Web.Int(home, "score") + "\u2013" + Web.Int(away, "score") : "v") + "  " + (at == "" ? "Away" : at);
                    string detail = Web.Str(m, "mode");
                    if (Web.Has(m, "period"))
                    {
                        int p = Web.Int(m, "period");
                        detail += (detail.Length > 0 ? " · " : "") + (p == 0 ? "1st" : p == 1 ? "2nd" : p == 2 ? "3rd" : "OT");
                    }
                    info.Live.Add(new SpotLive {
                        Score = score, Detail = detail, Home = ht == "" ? "Home" : ht, Away = at == "" ? "Away" : at,
                        HomeScore = Web.Int(home, "score"), AwayScore = Web.Int(away, "score"), Scored = scored,
                        Starting = ht == "" && at == "" && !scored
                    });
                }
            foreach (var m in webResults)
            {
                if (Web.Str(m, "game") != id) continue;
                if (info.Results.Count >= 4) break;
                var sides = Web.Items(m, "sides");
                var home = sides.Count > 0 ? sides[0] : null;
                var away = sides.Count > 1 ? sides[1] : null;
                var players = new List<string>();
                foreach (var side in sides)
                {
                    var names = new List<string>();
                    foreach (var p in Web.Arr(side, "players")) if (p is string) names.Add((string)p);
                    players.Add(names.Count > 0 ? string.Join(", ", names.ToArray()) : "?");
                }
                string detail = Web.Str(m, "mode");
                if (Web.Bool(m, "shootout")) detail += " \u00B7 shootout";
                else if (Web.Bool(m, "overtime")) detail += " \u00B7 overtime";
                string when = Web.Ago(Web.Time(m, "endedAt") ?? Web.Time(m, "startedAt"));
                if (when.Length > 0) detail += (detail.Length > 0 ? " \u00B7 " : "") + when;
                info.Results.Add(new SpotResult {
                    Home = players.Count > 0 ? players[0] : "?",
                    Away = players.Count > 1 ? players[1] : "?",
                    HomeTeam = Web.Str(home, "team") == "" ? "Home" : Web.Str(home, "team"),
                    AwayTeam = Web.Str(away, "team") == "" ? "Away" : Web.Str(away, "team"),
                    HomeScore = Web.Int(home, "score"), AwayScore = Web.Int(away, "score"),
                    Scored = Web.Has(home, "score") && Web.Has(away, "score"),
                    Detail = detail
                });
            }
            return info;
        }
    }
}
