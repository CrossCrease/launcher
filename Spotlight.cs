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
    public sealed class SpotLive { public string Score, Detail; }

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

    // The spotlight at the top of the library: the selected game with its cover, what state it is in,
    // its actions, what works in it and how busy its server is.
    sealed class HeroPanel : Control
    {
        public LibraryItem Item;
        public Bitmap Poster;
        // The profile's credits logo (for example CrossCrease x Puck Peak), drawn after the title when there is room.
        public Image CreditsLogo;
        // The CrossCrease (or partner) band at the foot of the cover, as on the library's cards.
        public Image Badge;
        public string Detail = "";
        public SpotInfo Info;
        // Download/install progress (0..1), or a negative value when nothing is running.
        public float Progress = -1f;
        public readonly FlatButton PrimaryButton = new FlatButton { Kind = ButtonKind.Primary, Text = "Play" };
        public readonly FlatButton SettingsButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Game settings" };
        public readonly FlatButton FolderButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Open folder" };
        public event EventHandler LiveClicked;
        // A latest result was clicked (the Online page lists them).
        public event EventHandler ResultsClicked;
        FlatButton[] shownButtons = new FlatButton[0];
        readonly ToolTip tips = new ToolTip { InitialDelay = 250, AutoPopDelay = 15000 };
        Bitmap cache;

        // Layout, worked out in OnLayout and used by painting and the mouse.
        Rectangle coverRect;
        int infoX, infoRight;
        readonly List<Rectangle> tileRects = new List<Rectangle>();
        readonly List<Rectangle> liveRects = new List<Rectangle>();
        int hoverLive = -1, hoverClip = -1, hoverResult = -1;
        // Text drawn shorter than it is (ending in "..."): where, and the whole text, shown on hover.
        readonly List<KeyValuePair<Rectangle, string>> clipped = new List<KeyValuePair<Rectangle, string>>();

        public HeroPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = SpotHeight;
            BackColor = Ui.Background;
            foreach (var button in new[] { PrimaryButton, SettingsButton, FolderButton })
            {
                button.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
                Controls.Add(button);
            }
        }

        int PadX { get { return Ui.S(32); } }
        int PadY { get { return Ui.S(28); } }
        // The spotlight itself; the latest results add a row under it.
        int SpotHeight { get { return Ui.S(344); } }
        int ResultsHeight { get { return Ui.S(104); } }
        bool HasResults { get { return Server && Info.Results.Count > 0; } }
        public Size PosterSize { get { int h = SpotHeight - PadY * 2; return new Size(h * 2 / 3, h); } }
        bool Server { get { return Info != null && Info.HasServer && Item != null; } }

        public void SetButtons(params FlatButton[] buttons)
        {
            shownButtons = buttons;
            foreach (var button in buttons)
                if (!Controls.Contains(button))
                {
                    button.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
                    Controls.Add(button);
                }
            var keep = new[] { PrimaryButton, SettingsButton, FolderButton };
            var stale = new List<Control>();
            foreach (Control control in Controls)
                if (Array.IndexOf(buttons, control) < 0 && Array.IndexOf(keep, control) < 0) stale.Add(control);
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
            var poster = PosterSize;
            coverRect = new Rectangle(PadX, PadY, poster.Width, poster.Height);
            infoX = coverRect.Right + Ui.S(32);

            infoRight = Width - PadX;

            // Actions: Play (or Set up) and Game settings.
            int h = Ui.S(40), gap = Ui.S(10), bx = infoX, by = PadY + Ui.S(118);
            var order = new List<FlatButton>(shownButtons);
            foreach (Control control in Controls) control.Visible = false;
            foreach (var button in order)
            {
                int width = Math.Max(Ui.S(button == PrimaryButton ? 140 : 0), button.PreferredWidth());
                button.SetBounds(bx, by, width, h);
                button.Visible = true;
                bx += width + gap;
            }

            // Along the bottom: running games, then how many are online. The other totals live on the
            // Online and Stats pages.
            tileRects.Clear();
            liveRects.Clear();
            if (Server)
            {
                int th = Ui.S(58), ty = SpotHeight - PadY - th, tx = infoX, tw = Ui.S(112), tg = Ui.S(8);
                foreach (var live in Info.Live)
                {
                    int lw = Ui.S(250);
                    if (tx + lw > infoRight) break;
                    liveRects.Add(new Rectangle(tx, ty, lw, th));
                    tx += lw + tg;
                }
                if (tx + tw <= infoRight) tileRects.Add(new Rectangle(tx, ty, tw, th));
            }
            // The latest results: one card each, as many as fit across.
            resultRects.Clear();
            int resultsTop = SpotHeight;
            if (HasResults)
            {
                int cw = Ui.S(236), ch = Ui.S(58), cg = Ui.S(10), cy = resultsTop + Ui.S(30), cx = PadX;
                for (int i = 0; i < Info.Results.Count; i++)
                {
                    if (cx + cw > Width - PadX) break;
                    resultRects.Add(new Rectangle(cx, cy, cw, ch));
                    cx += cw + cg;
                }
            }
            int height = resultsTop + (HasResults ? ResultsHeight : 0);
            if (Height != height) Height = height; // lays out again at the new height
            DisposeCache();
        }
        readonly List<Rectangle> resultRects = new List<Rectangle>();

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

        // ----- mouse: live games open the Online page, a mode shows its note -----------------------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int live = liveRects.FindIndex(delegate(Rectangle r) { return r.Contains(e.Location); });
            int result = resultRects.FindIndex(delegate(Rectangle r) { return r.Contains(e.Location); });
            if (result != hoverResult)
            {
                hoverResult = result;
                DisposeCache();
                Invalidate();
                tips.Hide(this);
                if (result >= 0 && result < Info.Results.Count)
                {
                    var x = Info.Results[result];
                    // The players are on the card; the tip adds the teams they played as.
                    string tip = x.Home + " (" + x.HomeTeam + ")  " + (x.Scored ? x.HomeScore + " \u2013 " + x.AwayScore : "v") + "  " + x.Away + " (" + x.AwayTeam + ")\n" + x.Detail;
                    tips.Show(tip, this, resultRects[result].Left, resultRects[result].Bottom + Ui.S(4));
                }
            }
            Cursor = live >= 0 || result >= 0 ? Cursors.Hand : Cursors.Default;
            if (live != hoverLive) { hoverLive = live; DisposeCache(); Invalidate(); }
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
            if (hoverLive >= 0 || hoverResult >= 0) { hoverLive = hoverResult = -1; DisposeCache(); Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && LiveClicked != null && liveRects.Exists(delegate(Rectangle r) { return r.Contains(e.Location); }))
                LiveClicked(this, EventArgs.Empty);
            if (e.Button == MouseButtons.Left && ResultsClicked != null && resultRects.Exists(delegate(Rectangle r) { return r.Contains(e.Location); }))
                ResultsClicked(this, EventArgs.Empty);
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
                    using (var titleFont = Ui.HeavyFont(26f))
                    using (var font = new Font("Segoe UI", 10.5f))
                    {
                        Draw(g, "No games yet", titleFont, Ui.Text, PadX, PadY + Ui.S(40));
                        Draw(g, "Import a game profile to build your library.", font, Ui.Muted, PadX, PadY + Ui.S(96));
                    }
                    return bitmap;
                }
                DrawCover(g);
                DrawInfo(g);
                if (Server) DrawStrip(g);
                if (HasResults) DrawResults(g);
                if (Progress >= 0f)
                {
                    float barHeight = Math.Max(2f, Ui.F(3));
                    using (var track = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
                        g.FillRectangle(track, 0, h - barHeight, w, barHeight);
                    using (var fill = new SolidBrush(Ui.Mix(Ui.Theme, Color.White, 0.25f)))
                        g.FillRectangle(fill, 0, h - barHeight, w * Math.Min(1f, Progress), barHeight);
                }
            }
            return bitmap;
        }

        // The cover, blurred and darkened, behind everything; it fades into the library below.
        void DrawBackdrop(Graphics g, int w, int h)
        {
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
                    var dest = new RectangleF(-Ui.F(80), h * 0.35f - bh * 0.3f, bw, bh);
                    var matrix = new ColorMatrix(new[] {
                        new[] { 0.55f, 0f, 0f, 0f, 0f }, new[] { 0f, 0.55f, 0f, 0f, 0f }, new[] { 0f, 0f, 0.55f, 0f, 0f },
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
            }
            else
            {
                using (var glow = new LinearGradientBrush(new Rectangle(-1, 0, w * 2 / 3 + 2, h), Color.FromArgb(70, Ui.Theme), Color.FromArgb(0, Ui.Theme), 0f))
                    g.FillRectangle(glow, 0, 0, w * 2 / 3, h);
            }
            // Washed in the library's own colour (the selected cover's tint), so it reads as one surface
            // with the library below: only a hint of the cover shows through on the left.
            var bg = Ui.LibraryTop;
            using (var across = new LinearGradientBrush(new Rectangle(-1, 0, w + 2, h), Color.FromArgb(150, bg), Color.FromArgb(245, bg), 0f))
            {
                var blend = new Blend(3) { Factors = new[] { 0f, 0.6f, 1f }, Positions = new[] { 0f, 0.55f, 1f } };
                across.Blend = blend;
                g.FillRectangle(across, 0, 0, w, h);
            }
            int fade = h * 45 / 100;
            using (var down = new LinearGradientBrush(new Rectangle(0, h - fade - 1, w, fade + 2), Color.FromArgb(0, bg), bg, 90f))
                g.FillRectangle(down, 0, h - fade, w, fade);
        }

        void DrawCover(Graphics g)
        {
            var rect = coverRect;
            float r = Ui.F(12);
            // A soft shadow below the cover.
            for (int i = 4; i >= 1; i--)
            {
                var shadow = new RectangleF(rect.X - i * Ui.F(2), rect.Y + Ui.F(10) + i * Ui.F(2), rect.Width + i * Ui.F(4), rect.Height);
                using (var path = Ui.Rounded(shadow, r + i * Ui.F(2)))
                using (var brush = new SolidBrush(Color.FromArgb(28, 0, 0, 0)))
                    g.FillPath(brush, path);
            }
            using (var path = Ui.Rounded(rect, r))
            {
                if (Poster != null)
                    using (var texture = new TextureBrush(Poster, WrapMode.Clamp))
                    {
                        texture.TranslateTransform(rect.X, rect.Y);
                        texture.ScaleTransform(rect.Width / (float)Poster.Width, rect.Height / (float)Poster.Height);
                        g.FillPath(texture, path);
                    }
                if (Badge != null && Badge.Width > 0 && Badge.Height > 0)
                {
                    var clip = g.Clip;
                    g.SetClip(path);
                    float bw = rect.Width * 0.86f, bh = bw * Badge.Height / Badge.Width;
                    if (bh > rect.Height * 0.34f) { bh = rect.Height * 0.34f; bw = bh * Badge.Width / Badge.Height; }
                    float pad = Ui.F(10), band = bh + pad * 2f, fade = Ui.F(28), top = rect.Bottom - band;
                    using (var shade = new LinearGradientBrush(new RectangleF(rect.X, top - fade, rect.Width, fade + 1), Color.FromArgb(0, 8, 10, 14), Color.FromArgb(225, 8, 10, 14), 90f))
                        g.FillRectangle(shade, rect.X, top - fade, rect.Width, fade);
                    using (var solid = new SolidBrush(Color.FromArgb(225, 8, 10, 14)))
                        g.FillRectangle(solid, rect.X, top, rect.Width, band + 1);
                    g.DrawImage(Badge, Rectangle.Round(new RectangleF(rect.X + (rect.Width - bw) / 2f, top + pad, bw, bh)));
                    g.Clip = clip;
                }
                using (var sheen = new LinearGradientBrush(rect, Color.FromArgb(34, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 70f))
                    g.FillPath(sheen, path);
                using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), Math.Max(1f, Ui.F(1))))
                    g.DrawPath(pen, path);
            }
        }

        void DrawInfo(Graphics g)
        {
            int x = infoX, right = infoRight, y = PadY + Ui.S(2);
            using (var eyebrowFont = new Font("Segoe UI Semibold", 9f, FontStyle.Bold))
            using (var tagFont = new Font("Segoe UI Semibold", 8f, FontStyle.Bold))
            using (var titleFont = Ui.HeavyFont(28f))
            using (var stateFont = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            using (var detailFont = new Font("Segoe UI", 9f))
            using (var aboutFont = new Font("Segoe UI", 10.5f))
            {
                // Eyebrow: system, season, the website's word for how far the game is.
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(Item.Profile.system)) parts.Add(Item.Profile.system.ToUpperInvariant());
                string season = Season(Item.Profile.name);
                if (season != null) parts.Add(season.ToUpperInvariant() + " SEASON");
                string eyebrow = string.Join("  ·  ", parts.ToArray());
                float cursor = Draw(g, eyebrow, eyebrowFont, Ui.Muted, x, y);
                if (Info != null && !string.IsNullOrWhiteSpace(Info.Tag)) Pill(g, Info.Tag, tagFont, cursor + Ui.F(12), y, Ui.Mix(Ui.Theme, Color.White, 0.35f));

                // Title, then the partner logo when there is room.
                y += Ui.S(20);
                var titleSize = g.MeasureString(Item.Profile.name, titleFont);
                using (var single = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                using (var brush = new SolidBrush(Ui.Text))
                    g.DrawString(Item.Profile.name, titleFont, brush, new RectangleF(x - Ui.F(3), y, right - x, titleSize.Height), single);
                NoteClip(g, Item.Profile.name, titleFont, new RectangleF(x - Ui.F(3), y, right - x, titleSize.Height), false);
                if (CreditsLogo != null && CreditsLogo.Height > 0)
                {
                    float lh = Ui.F(30), lw = lh * CreditsLogo.Width / CreditsLogo.Height;
                    float divider = x + titleSize.Width + Ui.F(8), lx = divider + Ui.F(14), mid = (int)(y + titleSize.Height / 2f);
                    if (lx + lw <= right)
                    {
                        using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, Ui.F(1))))
                            g.DrawLine(pen, divider, mid - Ui.F(15), divider, mid + Ui.F(15));
                        g.DrawImage(CreditsLogo, lx, mid - lh / 2f, lw, lh);
                    }
                }

                // State: a dot, the state, and the detail (version and folder, or what is downloading).
                y += (int)titleSize.Height + Ui.S(6);
                float dot = Ui.F(9);
                var stateSize = g.MeasureString(Ui.StateTitle(Item), stateFont);
                float mid2 = y + stateSize.Height / 2f;
                using (var glow = new SolidBrush(Color.FromArgb(60, Ui.StateColor(Item))))
                    g.FillEllipse(glow, x - Ui.F(3), mid2 - dot / 2f - Ui.F(3), dot + Ui.F(6), dot + Ui.F(6));
                using (var dotBrush = new SolidBrush(Ui.StateColor(Item)))
                    g.FillEllipse(dotBrush, x, mid2 - dot / 2f, dot, dot);
                float sx = Draw(g, Ui.StateTitle(Item), stateFont, Ui.Text, x + dot + Ui.F(8), y);
                if (!string.IsNullOrWhiteSpace(Detail) && right - sx > Ui.F(80))
                    using (var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = Item.State == GameState.Ready && Item.Updates.Count == 0 ? StringTrimming.EllipsisPath : StringTrimming.EllipsisCharacter })
                    using (var brush = new SolidBrush(Ui.Dim))
                    {
                        var area = new RectangleF((int)(sx + Ui.F(12)), (int)(y + Ui.F(2)), right - sx - Ui.F(12), Ui.F(20));
                        g.DrawString(Detail, detailFont, brush, area, format);
                        NoteClip(g, Detail, detailFont, area, false);
                    }

                // About, under the buttons: up to two lines (three when there is no numbers strip).
                string about = Info != null && !string.IsNullOrWhiteSpace(Info.About) ? Info.About : Item.Profile.description;
                if (!string.IsNullOrWhiteSpace(about))
                {
                    int top = PadY + Ui.S(118) + Ui.S(40) + Ui.S(18);
                    int lines = Server ? 2 : 3;
                    int lineHeight = (int)Math.Ceiling(aboutFont.GetHeight(g));
                    int width = Math.Min(right - x, Ui.S(640));
                    using (var format = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
                    using (var brush = new SolidBrush(Color.FromArgb(204, 214, 227)))
                    {
                        var area = new RectangleF(x, top, width, lineHeight * lines + 1);
                        g.DrawString(about, aboutFont, brush, area, format);
                        NoteClip(g, about, aboutFont, area, true);
                    }
                }
            }
        }

        void DrawStrip(Graphics g)
        {
            using (var labelFont = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold))
            using (var valueFont = new Font("Segoe UI", 15f, FontStyle.Bold))
            using (var liveFont = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            using (var smallFont = new Font("Segoe UI", 8.5f))
            {
                for (int i = 0; i < liveRects.Count && i < Info.Live.Count; i++)
                {
                    var r = liveRects[i];
                    Tile(g, r, Color.FromArgb(150, 236, 90, 90), i == hoverLive);
                    float dot = Ui.F(8);
                    using (var red = new SolidBrush(Color.FromArgb(240, 84, 84)))
                        g.FillEllipse(red, r.X + Ui.F(14), r.Y + Ui.F(15), dot, dot);
                    Draw(g, "LIVE", labelFont, Color.FromArgb(255, 150, 150), r.X + Ui.S(28), r.Y + Ui.S(10));
                    Clip(g, Info.Live[i].Score, liveFont, Ui.Text, new Rectangle(r.X + Ui.S(14), r.Y + Ui.S(24), r.Width - Ui.S(24), Ui.S(20)));
                    NoteClip(g, Info.Live[i].Score + (string.IsNullOrEmpty(Info.Live[i].Detail) ? "" : "\n" + Info.Live[i].Detail), liveFont, new RectangleF(r.X + Ui.S(14), r.Y + Ui.S(24), r.Width - Ui.S(24), Ui.S(20)), false, Info.Live[i].Score, r);
                    Clip(g, Info.Live[i].Detail, smallFont, Ui.Muted, new Rectangle(r.X + Ui.S(70), r.Y + Ui.S(9), r.Width - Ui.S(82), Ui.S(16)), true);
                }
                var tiles = new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>("ONLINE NOW", Info.Online) };
                for (int i = 0; i < tileRects.Count && i < tiles.Count; i++)
                {
                    var r = tileRects[i];
                    bool live = i == 0 && Info.Online > 0;
                    Tile(g, r, live ? Color.FromArgb(110, Ui.Green) : Color.Empty, false);
                    Draw(g, tiles[i].Key, labelFont, Ui.Muted, r.X + Ui.S(12), r.Y + Ui.S(9));
                    float vx = r.X + Ui.S(12);
                    if (live)
                    {
                        float dot = Ui.F(8);
                        using (var halo = new SolidBrush(Color.FromArgb(70, Ui.Green))) g.FillEllipse(halo, vx - Ui.F(3), r.Y + Ui.F(33) - Ui.F(3), dot + Ui.F(6), dot + Ui.F(6));
                        using (var green = new SolidBrush(Ui.Green)) g.FillEllipse(green, vx, r.Y + Ui.F(33), dot, dot);
                        vx += dot + Ui.F(7);
                    }
                    Draw(g, tiles[i].Value.ToString("N0", CultureInfo.InvariantCulture), valueFont, Ui.Text, vx - Ui.F(2), r.Y + Ui.S(22));
                }
            }
        }

        // "Latest results": the score in a box (the winner's side brighter), the teams, mode and when.
        void DrawResults(Graphics g)
        {
            using (var headFont = new Font("Segoe UI Semibold", 8f, FontStyle.Bold))
            using (var scoreFont = new Font("Segoe UI", 12f, FontStyle.Bold))
            using (var teamFont = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            using (var smallFont = new Font("Segoe UI", 8.5f))
            {
                Draw(g, "LATEST RESULTS", headFont, Ui.Muted, PadX, SpotHeight + Ui.S(6));
                for (int i = 0; i < resultRects.Count && i < Info.Results.Count; i++)
                {
                    var r = resultRects[i];
                    var x = Info.Results[i];
                    Tile(g, r, Color.Empty, i == hoverResult);
                    var box = new Rectangle(r.X + Ui.S(8), r.Y + Ui.S(8), Ui.S(56), r.Height - Ui.S(16));
                    using (var path = Ui.Rounded(box, Ui.F(7)))
                    using (var fill = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillPath(fill, path);
                    string score = x.Scored ? x.HomeScore + "\u2013" + x.AwayScore : "\u2013";
                    Clip(g, score, scoreFont, Ui.Text, box, false, true, true);
                    int tx = box.Right + Ui.S(10), tw = r.Right - tx - Ui.S(10);
                    bool homeWon = x.Scored && x.HomeScore > x.AwayScore, awayWon = x.Scored && x.AwayScore > x.HomeScore;
                    Clip(g, x.Home, teamFont, homeWon || !x.Scored ? Ui.Text : Ui.Muted, new Rectangle(tx, r.Y + Ui.S(6), tw, Ui.S(18)));
                    Clip(g, x.Away, teamFont, awayWon || !x.Scored ? Ui.Text : Ui.Muted, new Rectangle(tx, r.Y + Ui.S(22), tw, Ui.S(18)));
                    Clip(g, x.Detail, smallFont, Ui.Dim, new Rectangle(tx, r.Y + Ui.S(39), tw, Ui.S(16)));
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
                    info.Live.Add(new SpotLive { Score = score, Detail = detail });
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
