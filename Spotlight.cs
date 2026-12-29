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
    // A game being played now: the players on each side (and the teams they play as), the score so far.
    public sealed class SpotLive { public string Score, Detail, Home, Away, HomeTeam, AwayTeam; public int HomeScore, AwayScore; public bool Scored, Starting; }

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
        // The link after the version ("What's new in 0.4.17"), or null.
        public string News;
        public SpotInfo Info;
        // Download/install progress (0..1), or a negative value when nothing is running.
        public float Progress = -1f;
        public readonly FlatButton PrimaryButton = new FlatButton { Kind = ButtonKind.Primary, Text = "Play" };
        public readonly FlatButton SettingsButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Game settings" };
        public readonly FlatButton FolderButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Open folder" };
        public readonly FlatButton LookButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Look for a match" };
        public event EventHandler LiveClicked;
        // A latest result was clicked (the Online page lists them).
        public event EventHandler ResultsClicked;
        public event EventHandler NewsClicked;
        Rectangle newsRect;
        bool hoverNews;
        FlatButton[] shownButtons = new FlatButton[0];
        readonly ToolTip tips = new ToolTip { InitialDelay = 250, AutoPopDelay = 15000 };
        Bitmap cache;

        // Layout, worked out in OnLayout and used by painting and the mouse.
        Rectangle coverRect;
        int infoX, infoRight;
        enum CardKind { Live, Result }
        // One line of the activity list under the spotlight: a game being played or a finished one.
        sealed class ActivityCard { public CardKind Kind; public int Index; public Rectangle Rect; public bool Compact; }
        readonly List<ActivityCard> cards = new List<ActivityCard>();
        int hoverCard = -1, hoverClip = -1;
        // Text drawn shorter than it is (ending in "..."): where, and the whole text, shown on hover.
        readonly List<KeyValuePair<Rectangle, string>> clipped = new List<KeyValuePair<Rectangle, string>>();

        public HeroPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = SpotHeight;
            BackColor = Ui.Background;
            foreach (var button in new[] { PrimaryButton, SettingsButton, FolderButton, LookButton })
            {
                button.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
                Controls.Add(button);
            }
        }

        int PadX { get { return Ui.S(32); } }
        int PadY { get { return Ui.S(28); } }
        // The spotlight itself (taller when the description needs it); the scoreboard adds rows under it.
        int BaseHeight { get { return Ui.S(330); } }
        int spotHeight;
        int SpotHeight { get { return Math.Max(BaseHeight, spotHeight); } }
        int AboutTop { get { return PadY + Ui.S(118) + Ui.S(46) + Ui.S(18); } }
        int AboutWidth { get { return Math.Max(Ui.S(120), Math.Min(infoRight - infoX, Ui.S(640))); } }
        string About
        {
            get
            {
                if (Item == null) return null;
                // The live website may still describe a different release's game version.
                if (!string.IsNullOrEmpty(Item.Profile.required_game_version) &&
                    !string.IsNullOrWhiteSpace(Item.Profile.description)) return Item.Profile.description;
                return Info != null && !string.IsNullOrWhiteSpace(Info.About) ? Info.About : Item.Profile.description;
            }
        }
        static Font aboutFont;
        static Font AboutFont { get { return aboutFont ?? (aboutFont = new Font("Segoe UI", 10.5f)); } }

        // The description's full height at the current width (it is never cut short).
        int AboutHeight()
        {
            string about = About;
            if (string.IsNullOrWhiteSpace(about)) return 0;
            using (var bitmap = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bitmap))
            {
                Ui.HighQuality(g);
                return (int)Math.Ceiling(g.MeasureString(about, AboutFont, AboutWidth).Height);
            }
        }
        int RowHeight { get { return Ui.S(36); } }
        const int ActivityRows = 4;
        int ActivityHeight { get { return Ui.S(34) + Math.Max(1, cards.Count) * RowHeight + Ui.S(22); } }
        bool HasActivity { get { return Server && rowsRoom > 0; } }
        int rowsRoom = ActivityRows;

        // How tall the spotlight may be so the library's first row of covers stays in view (set by the
        // library; null: no limit). The scoreboard shows as many rows as fit, none when even one does not.
        public Func<int> Room;
        // The game's own wide wallpaper for the art behind the spotlight's right side, or null (only the wash).
        public Bitmap Art;
        public Size PosterSize { get { int h = BaseHeight - PadY * 2; return new Size(h * 2 / 3, h); } }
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
            var keep = new[] { PrimaryButton, SettingsButton, FolderButton, LookButton };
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

        // The theme colour moved (while it fades to the next game's): only the picture is redrawn, from
        // its stored layers.
        public void ThemeChanged()
        {
            DisposeCache();
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            var poster = PosterSize;
            coverRect = new Rectangle(PadX, PadY, poster.Width, poster.Height);
            infoX = coverRect.Right + Ui.S(32);

            infoRight = Width - PadX;
            int about = AboutHeight();
            spotHeight = about > 0 ? AboutTop + about + Ui.S(26) : 0;

            // Actions: Play (or Set up) and Game settings.
            int h = Ui.S(46), gap = Ui.S(12), bx = infoX, by = PadY + Ui.S(118);
            var order = new List<FlatButton>(shownButtons);
            foreach (Control control in Controls) control.Visible = false;
            foreach (var button in order)
            {
                int width = Math.Max(Ui.S(button == PrimaryButton ? 176 : 0), button.PreferredWidth() + Ui.S(8));
                button.SetBounds(bx, by, width, h);
                button.Visible = true;
                bx += width + gap;
            }
            // The narrowest width that still shows every action button: the window may not shrink past it.
            SetNeededWidth((order.Count > 0 ? bx - gap : infoX + Ui.S(200)) + PadX);

            // Under the spotlight, a short scoreboard: games being played, then the latest results.
            cards.Clear();
            rowsRoom = ActivityRows;
            if (Server && Room != null)
            {
                int room = Room() - SpotHeight - Ui.S(34) - Ui.S(22);
                rowsRoom = Math.Max(0, Math.Min(ActivityRows, room / RowHeight));
            }
            if (HasActivity)
            {
                int width = Math.Min(Width - PadX * 2, Ui.S(760)), y = SpotHeight + Ui.S(34);
                for (int i = 0; i < Info.Live.Count && cards.Count < rowsRoom; i++)
                    cards.Add(new ActivityCard { Kind = CardKind.Live, Index = i });
                for (int i = 0; i < Info.Results.Count && cards.Count < rowsRoom; i++)
                    cards.Add(new ActivityCard { Kind = CardKind.Result, Index = i });
                foreach (var card in cards) { card.Rect = new Rectangle(PadX, y, width, RowHeight); y += RowHeight; }
            }
            else if (Server && Info != null)
            {
                // No room for the scoreboard under the spotlight: one line in the spotlight itself, under the
                // description (players online and the live or latest game), when it fits there.
                int top = AboutTop + (about > 0 ? about + Ui.S(12) : 0), lineHeight = Ui.S(28);
                if (top + lineHeight <= SpotHeight - Ui.S(4))
                {
                    var card = new ActivityCard { Compact = true, Rect = new Rectangle(infoX, top, Math.Min(infoRight - infoX, Ui.S(640)), lineHeight) };
                    card.Kind = Info.Live.Count > 0 ? CardKind.Live : CardKind.Result;
                    if (Info.Live.Count > 0 || Info.Results.Count > 0 || Info.Online > 0) cards.Add(card);
                }
            }
            int height = SpotHeight + (HasActivity ? ActivityHeight : 0);
            laidOutWidth = Width;
            // The stored picture is for one size: a new width (the window or the friends list) needs a new one,
            // or the uncovered strip stays unpainted (black).
            if (naturalHeight != height || cache != null && (cache.Height != height || cache.Width != Width)) DisposeCache();
            naturalHeight = height;
            GlideTo(height);
        }

        // ----- the height glides from one game's to the next (the covers below move with it) -----------

        int naturalHeight, laidOutWidth = -1;

        // How wide the spotlight must be for its buttons (they would be cut off or hidden below it).
        public int NeededWidth { get; private set; }
        public event EventHandler NeededWidthChanged;
        void SetNeededWidth(int width)
        {
            if (width == NeededWidth) return;
            NeededWidth = width;
            if (NeededWidthChanged != null) NeededWidthChanged(this, EventArgs.Empty);
        }
        float shownHeight, heightSpeed;
        bool gliding;
        long lastGlide;
        readonly System.Diagnostics.Stopwatch glideClock = System.Diagnostics.Stopwatch.StartNew();
        Func<bool> glideStep;

        void GlideTo(int height)
        {
            bool resized = laidOutWidthChanged;
            laidOutWidthChanged = false;
            if (Height == height && !gliding) return;
            // At start, hidden, or after a window resize: straight to the new height.
            if (!IsHandleCreated || !Visible || Height <= 1 || resized)
            {
                gliding = false;
                shownHeight = height; heightSpeed = 0;
                Height = height;
                return;
            }
            if (!gliding)
            {
                shownHeight = Height; heightSpeed = 0;
                lastGlide = glideClock.ElapsedTicks;
                gliding = true;
                if (glideStep == null) glideStep = StepGlide;
                Animator.Run(glideStep);
            }
        }

        bool StepGlide()
        {
            if (!gliding || IsDisposed) return gliding = false;
            long now = glideClock.ElapsedTicks;
            float dt = Math.Min(0.05f, (now - lastGlide) / (float)System.Diagnostics.Stopwatch.Frequency);
            lastGlide = now;
            if (dt <= 0f) return true;
            FrameClock.Spring(ref shownHeight, ref heightSpeed, naturalHeight, 20f, dt);
            if (Math.Abs(shownHeight - naturalHeight) < 0.5f && Math.Abs(heightSpeed) < 8f) { shownHeight = naturalHeight; heightSpeed = 0; gliding = false; }
            int h = (int)Math.Round(shownHeight);
            if (Height != h) Height = h;
            return gliding;
        }

        bool laidOutWidthChanged;

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width != laidOutWidth)
            {
                // A new width lays everything out again (and the height follows at once).
                laidOutWidthChanged = laidOutWidth >= 0;
                PerformLayout();
                Invalidate(true);
            }
            else Invalidate(); // only the height moved: the stored picture is shown at the new height
        }

        // The library's room changed (window height): fit the scoreboard again.
        public void RoomChanged()
        {
            int before = naturalHeight;
            laidOutWidthChanged = true;
            PerformLayout();
            if (naturalHeight != before) Invalidate(true);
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
                // The hover band is drawn over the stored picture: only its rows repaint.
                if (hoverCard >= 0 && hoverCard < cards.Count) Invalidate(HoverRect(cards[hoverCard].Rect));
                hoverCard = card;
                if (card >= 0) Invalidate(HoverRect(cards[card].Rect));
                tips.Hide(this);
                hoverClip = -1;
            }
            bool news = newsRect.Contains(e.Location);
            if (news != hoverNews) { hoverNews = news; Invalidate(newsRect); }
            Cursor = card >= 0 || news ? Cursors.Hand : Cursors.Default;
            if (card >= 0) return;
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
            if (hoverNews) { hoverNews = false; Invalidate(newsRect); }
            if (hoverCard >= 0) { if (hoverCard < cards.Count) Invalidate(HoverRect(cards[hoverCard].Rect)); hoverCard = -1; }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (newsRect.Contains(e.Location)) { if (NewsClicked != null) NewsClicked(this, EventArgs.Empty); return; }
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
            if (cache != null && cache.Width != Width) DisposeCache();
            if (cache == null) cache = Render();
            e.Graphics.DrawImageUnscaled(cache, 0, 0);
            if (Height > cache.Height)
                // Shrinking towards a shorter spotlight: below the picture is the library's colour, which the
                // picture already fades into.
                using (var below = new SolidBrush(Ui.LibraryTop)) e.Graphics.FillRectangle(below, 0, cache.Height, Width, Height - cache.Height);
            else if (Height < cache.Height)
            {
                // Growing (the scoreboard opening): the cut edge fades into the library.
                int fade = Math.Min(Height, Ui.S(48));
                using (var down = new LinearGradientBrush(new Rectangle(0, Height - fade - 1, Width, fade + 2), Color.FromArgb(0, Ui.LibraryTop), Ui.LibraryTop, 90f))
                    e.Graphics.FillRectangle(down, 0, Height - fade, Width, fade);
            }
            if (hoverCard >= 0 && hoverCard < cards.Count)
                using (var path = Ui.Rounded(HoverRect(cards[hoverCard].Rect), Ui.F(6)))
                using (var hover = new SolidBrush(Color.FromArgb(14, 255, 255, 255)))
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.FillPath(hover, path);
                }
            if (hoverNews && !newsRect.IsEmpty)
                using (var line = new Pen(Color.FromArgb(150, 255, 255, 255), Math.Max(1f, Ui.F(1))))
                    e.Graphics.DrawLine(line, newsRect.X + Ui.F(3), newsRect.Bottom - Ui.F(2), newsRect.Right - Ui.F(3), newsRect.Bottom - Ui.F(2));
            if (!thumb.IsEmpty && thumb.Y < Height)
                using (var path = Ui.Rounded(thumb, thumb.Width / 2f))
                using (var brush = new SolidBrush(Color.FromArgb(thumbAlpha, 255, 255, 255)))
                {
                    Ui.HighQuality(e.Graphics);
                    e.Graphics.FillPath(brush, path);
                }
        }

        // The library's scrollbar thumb, in this panel's coordinates: the spotlight scrolls inside the
        // library and covers its top, so it draws the part of the thumb that falls on it.
        Rectangle thumb;
        int thumbAlpha;
        public void SetThumb(Rectangle rect, int alpha)
        {
            if (rect == thumb && alpha == thumbAlpha) return;
            var old = thumb;
            thumb = rect; thumbAlpha = alpha;
            if (!old.IsEmpty) Invalidate(Rectangle.Inflate(old, 2, 2));
            if (!rect.IsEmpty) Invalidate(Rectangle.Inflate(rect, 2, 2));
        }

        Bitmap Render()
        {
            int w = Width, h = Math.Max(1, naturalHeight > 0 ? naturalHeight : Height);
            var bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            clipped.Clear();
            newsRect = Rectangle.Empty;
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
                DrawCards(g);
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
                g.DrawImageUnscaled(Layer("blur", Poster, w, LayerHeight, () => BlurLayer(Poster, w, LayerHeight)), 0, 0);
            else
            {
                using (var glow = new LinearGradientBrush(new Rectangle(-1, 0, w * 2 / 3 + 2, h), Color.FromArgb(70, Ui.Theme), Color.FromArgb(0, Ui.Theme), 0f))
                    g.FillRectangle(glow, 0, 0, w * 2 / 3, h);
            }
            DrawWashAndArt(g, w, h);
        }

        // ----- stored layers: the parts of the picture that only change with the game or the size -----
        // (redrawing them took most of the 15-35 ms a spotlight redraw cost, on every frame of the
        // colour fade after a game switch)

        readonly Dictionary<string, Bitmap> layers = new Dictionary<string, Bitmap>();

        Bitmap Layer(string kind, object source, int w, int h, Func<Bitmap> make)
        {
            string key = kind + "|" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(source) + "|" + w + "x" + h;
            Bitmap layer;
            if (layers.TryGetValue(key, out layer)) return layer;
            if (layers.Count >= 24) { foreach (var old in layers.Values) old.Dispose(); layers.Clear(); }
            layer = make();
            layers[key] = layer;
            return layer;
        }

        // The stored layers are made for the tallest spotlight and drawn from the top, so one set fits
        // every game whatever its description and scoreboard add.
        int LayerHeight { get { return Ui.S(760); } }

        // Makes a game's layers ahead of time (shortly after start), so even the first switch to it is quick.
        public void Prepare(Bitmap poster, Bitmap art, Image badge, Image logo)
        {
            int w = Width;
            if (w <= 0) return;
            if (logo != null && logo.Height > 0) LogoLayer(logo);
            if (poster != null) Layer("blur", poster, w, LayerHeight, () => BlurLayer(poster, w, LayerHeight));
            if (art != null && w > Ui.S(700)) ArtLayer(art, w, Height);
            if (poster != null) CoverLayer(poster, badge);
        }

        // The partner logo beside the title, scaled once (and decoded once: images load lazily).
        Bitmap LogoLayer(Image logo)
        {
            int lh = (int)Math.Round(Ui.F(30)), lw = Math.Max(1, (int)Math.Round(lh * (float)logo.Width / logo.Height));
            return Layer("logo", logo, lw, lh, () =>
            {
                var bitmap = new Bitmap(lw, lh, PixelFormat.Format32bppPArgb);
                using (var lg = Graphics.FromImage(bitmap))
                {
                    lg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    lg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    lg.DrawImage(logo, new Rectangle(0, 0, lw, lh));
                }
                return bitmap;
            });
        }

        // The cover, tiny and stretched (a cheap strong blur), darkened.
        Bitmap BlurLayer(Bitmap poster, int w, int h)
        {
            var bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                using (var tiny = new Bitmap(14, 21, PixelFormat.Format32bppPArgb))
                {
                    using (var tg = Graphics.FromImage(tiny))
                    {
                        tg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        tg.DrawImage(poster, new Rectangle(0, 0, tiny.Width, tiny.Height));
                    }
                    float bw = w + Ui.F(160), bh = bw * 1.5f;
                    var dest = new RectangleF(-Ui.F(80), BaseHeight * 0.35f - bh * 0.3f, bw, bh);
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
            return bitmap;
        }

        void DrawWashAndArt(Graphics g, int w, int h)
        {
            // Washed in the library's own colour (the selected cover's tint), so it reads as one surface
            // with the library below.
            var bg = Ui.LibraryTop;
            using (var wash = new SolidBrush(Color.FromArgb(175, bg))) g.FillRectangle(wash, 0, 0, w, h);
            // The game's art, large and soft, on the right, fading into the page towards the text and
            // the bottom (the picture itself fades, so there is no edge).
            if (Art != null && w > Ui.S(700))
            {
                Point at;
                var layer = ArtLayer(Art, w, h, out at);
                g.DrawImageUnscaled(layer, at.X, at.Y);
            }
            int fade = h * 45 / 100;
            using (var down = new LinearGradientBrush(new Rectangle(0, h - fade - 1, w, fade + 2), Color.FromArgb(0, bg), bg, 90f))
                g.FillRectangle(down, 0, h - fade, w, fade);
        }

        // The game's art beside the spotlight's text, sized to the whole panel.
        Bitmap ArtLayer(Bitmap art, int w, int h) { Point at; return ArtLayer(art, w, h, out at); }
        Bitmap ArtLayer(Bitmap art, int w, int h, out Point at)
        {
            // A wide wallpaper fills the right side to the edge: as tall as the panel, and at least 62 % of its
            // width, so a short spotlight (no results below the title) gets as wide a picture as a tall one; a
            // picture taller than the panel is cut at the bottom (it fades out there), keeping the faces at the
            // top. A tall picture (a cover from an older profile) stands larger, past the right edge.
            bool wide = art.Width > art.Height * 1.2f;
            float aspect = art.Width / (float)art.Height;
            float ph = wide ? Math.Max(h * 1.04f, w * 0.62f / aspect) : h * 1.2f, pw = ph * aspect;
            var rect = Rectangle.Round(wide ? new RectangleF(w - pw, -Math.Max(h * 0.02f, (ph - h) * 0.2f), pw, ph)
                : new RectangleF(w - pw * 0.9f, -h * 0.06f, pw, ph));
            at = rect.Location;
            return Layer("art", art, rect.Width, h * 10000 + w, () => FadedArt(art, rect.Width, rect.Height, h - rect.Y, wide ? 0.5f : 0.7f, wide ? 0.6f : 0.42f));
        }

        // The art at the given size with its alpha faded: in from the left over the given share of its width,
        // out towards the given bottom, and at most the given strength.
        static Bitmap FadedArt(Bitmap source, int w, int h, int visibleBottom, float fadeIn, float strength)
        {
            var layer = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(layer))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, layer.Width, layer.Height));
            }
            var data = layer.LockBits(new Rectangle(0, 0, layer.Width, layer.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[data.Stride];
                var across = new float[layer.Width];
                for (int x = 0; x < layer.Width; x++)
                {
                    float t = Math.Min(1f, x / (layer.Width * fadeIn));
                    across[x] = t * t * (3f - 2f * t) * strength;
                }
                int bottom = Math.Min(layer.Height, Math.Max(1, visibleBottom)), fade = Math.Max(1, bottom * 35 / 100);
                for (int y = 0; y < layer.Height; y++)
                {
                    float down = y >= bottom ? 0f : Math.Min(1f, (bottom - y) / (float)fade);
                    down = down * down * (3f - 2f * down);
                    IntPtr line = new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride);
                    System.Runtime.InteropServices.Marshal.Copy(line, row, 0, row.Length);
                    for (int x = 0; x < layer.Width; x++) row[x * 4 + 3] = (byte)(row[x * 4 + 3] * across[x] * down);
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, line, row.Length);
                }
            }
            finally { layer.UnlockBits(data); }
            return layer;
        }

        void DrawCover(Graphics g)
        {
            // Drawn once per game and size (with room for its shadow), then reused.
            int margin = Ui.S(24);
            g.DrawImageUnscaled(CoverLayer(Poster, Badge), coverRect.X - margin, coverRect.Y - margin);
        }

        Bitmap CoverLayer(Bitmap poster, Image badge)
        {
            int margin = Ui.S(24);
            var size = PosterSize;
            object source = (object)poster ?? (object)this;
            return Layer("cover" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(badge ?? (object)this), source,
                size.Width + margin * 2, size.Height + margin * 2, () =>
                {
                    var bitmap = new Bitmap(size.Width + margin * 2, size.Height + margin * 2, PixelFormat.Format32bppPArgb);
                    using (var lg = Graphics.FromImage(bitmap))
                    {
                        Ui.HighQuality(lg);
                        DrawCoverAt(lg, new Rectangle(margin, margin, size.Width, size.Height), poster, badge);
                    }
                    return bitmap;
                });
        }

        static void DrawCoverAt(Graphics g, Rectangle rect, Bitmap poster, Image badge)
        {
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
                if (poster != null)
                    using (var texture = new TextureBrush(poster, WrapMode.Clamp))
                    {
                        texture.TranslateTransform(rect.X, rect.Y);
                        texture.ScaleTransform(rect.Width / (float)poster.Width, rect.Height / (float)poster.Height);
                        g.FillPath(texture, path);
                    }
                if (badge != null && badge.Width > 0 && badge.Height > 0)
                {
                    var clip = g.Clip;
                    g.SetClip(path);
                    float bw = rect.Width * 0.86f, bh = bw * badge.Height / badge.Width;
                    if (bh > rect.Height * 0.34f) { bh = rect.Height * 0.34f; bw = bh * badge.Width / badge.Height; }
                    float pad = Ui.F(10), band = bh + pad * 2f, fade = Ui.F(28), top = rect.Bottom - band;
                    using (var shade = new LinearGradientBrush(new RectangleF(rect.X, top - fade, rect.Width, fade + 1), Color.FromArgb(0, 8, 10, 14), Color.FromArgb(225, 8, 10, 14), 90f))
                        g.FillRectangle(shade, rect.X, top - fade, rect.Width, fade);
                    using (var solid = new SolidBrush(Color.FromArgb(225, 8, 10, 14)))
                        g.FillRectangle(solid, rect.X, top, rect.Width, band + 1);
                    g.DrawImage(badge, Rectangle.Round(new RectangleF(rect.X + (rect.Width - bw) / 2f, top + pad, bw, bh)));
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
                        g.DrawImageUnscaled(LogoLayer(CreditsLogo), (int)Math.Round(lx), (int)Math.Round(mid - lh / 2f));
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
                // The link to the release notes follows the detail, which is cut short to leave it room.
                float newsWidth = string.IsNullOrWhiteSpace(News) ? 0 : g.MeasureString(News, detailFont).Width;
                float after = sx + Ui.F(12);
                if (!string.IsNullOrWhiteSpace(Detail) && right - sx - newsWidth > Ui.F(80))
                    using (var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = Item.State == GameState.Ready && Item.Updates.Count == 0 ? StringTrimming.EllipsisPath : StringTrimming.EllipsisCharacter })
                    using (var brush = new SolidBrush(Ui.Dim))
                    {
                        float room = right - after - (newsWidth > 0 ? newsWidth + Ui.F(14) : 0);
                        var area = new RectangleF((int)after, (int)(y + Ui.F(2)), room, Ui.F(20));
                        g.DrawString(Detail, detailFont, brush, area, format);
                        NoteClip(g, Detail, detailFont, area, false);
                        after += Math.Min(room, g.MeasureString(Detail, detailFont).Width) + Ui.F(14);
                    }
                if (newsWidth > 0 && after + newsWidth <= right)
                {
                    newsRect = new Rectangle((int)after, (int)(y + Ui.F(2)), (int)Math.Ceiling(newsWidth), (int)Math.Ceiling(Ui.F(20)));
                    using (var brush = new SolidBrush(Ui.Mix(Item.Accent, Color.White, 0.55f)))
                        g.DrawString(News, detailFont, brush, newsRect.X, newsRect.Y);
                }

                // About, under the buttons, in full (the spotlight grows to fit it).
                string about = About;
                if (!string.IsNullOrWhiteSpace(about))
                    using (var brush = new SolidBrush(Color.FromArgb(204, 214, 227)))
                        g.DrawString(about, AboutFont, brush, new RectangleF(x, AboutTop, AboutWidth, SpotHeight - AboutTop));
            }
        }

        Rectangle HoverRect(Rectangle r) { return new Rectangle(r.X - Ui.S(8), r.Y + 1, r.Width + Ui.S(16), r.Height - 1); }

        // The activity under the spotlight as a plain scoreboard: a heading with how many are online,
        // then one line a game: Live or Final, the players either side of the score, mode and time.
        // The one-line summary: "● 4 players online  ·  Final  Toast 1 – 2 WetBread  ·  Online Versus · 2 h ago".
        void DrawCompact(Graphics g, ActivityCard card)
        {
            var r = card.Rect;
            using (var font = new Font("Segoe UI", 9.5f))
            using (var bold = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                float x = r.X, right = r.Right;
                // One baseline for every part (both fonts are the same size).
                float top = r.Y + (r.Height - font.GetHeight(g)) / 2f;
                Func<string, Font, Color, bool> part = (text, f, color) =>
                {
                    float w = g.MeasureString(text, f, int.MaxValue, format).Width;
                    if (x + w > right) return false;
                    using (var brush = new SolidBrush(color)) g.DrawString(text, f, brush, (float)Math.Round(x), (float)Math.Round(top), format);
                    x += w;
                    return true;
                };
                Func<bool> gap = () =>
                {
                    float d = Ui.F(3);
                    if (x + Ui.F(24) > right) return false;
                    x += Ui.F(10);
                    using (var dim = new SolidBrush(Ui.Dim)) g.FillEllipse(dim, x, r.Y + r.Height / 2f - d / 2f, d, d);
                    x += d + Ui.F(10);
                    return true;
                };
                Action<Color> dot = color =>
                {
                    float d = Ui.F(7);
                    using (var brush = new SolidBrush(color)) g.FillEllipse(brush, x, r.Y + r.Height / 2f - d / 2f, d, d);
                    x += d + Ui.F(7);
                };
                if (Info.Online > 0)
                {
                    dot(Ui.Green);
                    part(Info.Online == 1 ? "1 player online" : Info.Online.ToString("N0", CultureInfo.InvariantCulture) + " players online", font, Ui.Mix(Ui.Green, Ui.Text, 0.35f));
                }
                else part("On the server", font, Ui.Muted);
                string home = null, away = null, detail = null; int hs = 0, aws = 0; bool scored = false, live = false, starting = false;
                if (Info.Live.Count > 0) { var m = Info.Live[0]; home = m.Home; away = m.Away; detail = m.Detail; hs = m.HomeScore; aws = m.AwayScore; scored = m.Scored; starting = m.Starting; live = true; }
                else if (Info.Results.Count > 0) { var m = Info.Results[0]; home = m.Home; away = m.Away; detail = m.Detail; hs = m.HomeScore; aws = m.AwayScore; scored = m.Scored; }
                if (home == null || !gap()) return;
                if (live) { dot(Color.FromArgb(235, 84, 84)); if (!part("Live  ", font, Color.FromArgb(255, 140, 140))) return; }
                else if (!part("Latest  ", font, Ui.Muted)) return;
                if (!part(starting ? "game starting" : home + "  " + (scored ? hs + " \u2013 " + aws : "v") + "  " + away, bold, Ui.Text)) return;
                if (!string.IsNullOrEmpty(detail) && gap()) part(detail, font, Ui.Muted);
            }
        }

        void DrawCards(Graphics g)
        {
            if (cards.Count == 1 && cards[0].Compact) { DrawCompact(g, cards[0]); return; }
            if (!HasActivity) return;
            using (var headFont = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
            using (var countFont = new Font("Segoe UI", 9.5f))
            using (var tagFont = new Font("Segoe UI Semibold", 9f, FontStyle.Bold))
            using (var nameFont = new Font("Segoe UI", 10.5f))
            using (var winFont = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold))
            using (var scoreFont = new Font("Segoe UI Semibold", 11f, FontStyle.Bold))
            using (var smallFont = new Font("Segoe UI", 9f))
            {
                int top = SpotHeight + Ui.S(4);
                float hx = Draw(g, "On the server", headFont, Ui.Text, PadX, top);
                // How many are online, after the heading: a green dot when anyone is.
                float cx = hx + Ui.F(12), mid = top + headFont.Height / 2f;
                if (Info.Online > 0)
                {
                    float dot = Ui.F(7);
                    using (var green = new SolidBrush(Ui.Green)) g.FillEllipse(green, cx, mid - dot / 2f, dot, dot);
                    cx += dot + Ui.F(6);
                }
                string online = Info.Online == 0 ? "nobody online right now" : Info.Online == 1 ? "1 player online" : Info.Online.ToString("N0", CultureInfo.InvariantCulture) + " players online";
                Draw(g, online, countFont, Info.Online > 0 ? Ui.Mix(Ui.Green, Ui.Text, 0.35f) : Ui.Muted, cx, mid - countFont.Height / 2f);
                if (cards.Count == 0)
                {
                    Draw(g, "No games yet.", smallFont, Ui.Dim, PadX, top + Ui.S(36));
                    return;
                }
                using (var line = new Pen(Color.FromArgb(22, 255, 255, 255), 1f))
                    for (int i = 0; i < cards.Count; i++)
                    {
                        var card = cards[i];
                        var r = card.Rect;
                        if (i > 0) g.DrawLine(line, r.X, r.Y, r.Right, r.Y);
                        int y = r.Y, h = r.Height;
                        string home, away, detail; int hs, aws; bool scored, live = card.Kind == CardKind.Live, starting = false;
                        if (live)
                        {
                            var x = Info.Live[card.Index];
                            home = x.Home; away = x.Away; detail = x.Detail; hs = x.HomeScore; aws = x.AwayScore; scored = x.Scored; starting = x.Starting;
                        }
                        else
                        {
                            var x = Info.Results[card.Index];
                            home = x.Home; away = x.Away; detail = x.Detail; hs = x.HomeScore; aws = x.AwayScore; scored = x.Scored;
                        }
                        // Status: a red dot and Live, or Final.
                        int sx = r.X;
                        if (live)
                        {
                            float dot = Ui.F(7);
                            using (var red = new SolidBrush(Color.FromArgb(235, 84, 84))) g.FillEllipse(red, sx, y + (h - dot) / 2f, dot, dot);
                            Clip(g, "Live", tagFont, Color.FromArgb(255, 140, 140), new Rectangle(sx + Ui.S(13), y, Ui.S(50), h), false, true);
                        }
                        else Clip(g, "Final", tagFont, Ui.Dim, new Rectangle(sx, y, Ui.S(60), h), false, true);
                        // Players either side of the score, the winner stronger.
                        int nameW = Ui.S(170), scoreW = Ui.S(64), nx = r.X + Ui.S(64);
                        if (starting)
                            Clip(g, "Game starting", nameFont, Ui.Text, new Rectangle(nx, y, nameW * 2 + scoreW, h), false, true);
                        else
                        {
                            bool homeWon = !live && scored && hs > aws, awayWon = !live && scored && aws > hs;
                            Clip(g, home, homeWon ? winFont : nameFont, live || homeWon || !scored ? Ui.Text : Ui.Muted, new Rectangle(nx, y, nameW, h), true, true);
                            string score = scored ? hs + " \u2013 " + aws : "v";
                            Clip(g, score, scoreFont, Ui.Text, new Rectangle(nx + nameW, y, scoreW, h), false, true, true);
                            Clip(g, away, awayWon ? winFont : nameFont, live || awayWon || !scored ? Ui.Text : Ui.Muted, new Rectangle(nx + nameW + scoreW, y, nameW, h), false, true);
                        }
                        // Mode and when, on the right.
                        int dx = nx + nameW * 2 + scoreW + Ui.S(16);
                        if (r.Right - dx > Ui.S(60))
                            Clip(g, detail, smallFont, Ui.Muted, new Rectangle(dx, y, r.Right - dx, h), true, true);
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
                    Func<Dictionary<string, object>, string> names = side =>
                    {
                        var list = new List<string>();
                        foreach (var p in Web.Arr(side, "players")) if (p is string) list.Add((string)p);
                        return string.Join(", ", list.ToArray());
                    };
                    string hp = names(home), ap = names(away);
                    info.Live.Add(new SpotLive {
                        Score = score, Detail = detail,
                        Home = hp != "" ? hp : ht != "" ? ht : "Home", Away = ap != "" ? ap : at != "" ? at : "Away",
                        HomeTeam = ht, AwayTeam = at,
                        HomeScore = Web.Int(home, "score"), AwayScore = Web.Int(away, "score"), Scored = scored,
                        Starting = hp == "" && ap == "" && ht == "" && at == "" && !scored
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
