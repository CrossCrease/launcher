using System.Diagnostics;
using System.Runtime.InteropServices;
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
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            // The page keeps its own picture (below), so Windows' double buffer would only copy it twice.
            SetStyle(ControlStyles.OptimizedDoubleBuffer, false);
            scrollStep = StepScroll;
            BackColor = Ui.Background;
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
        }

        // Area at the top that does not scroll (a search field); content is clipped below it.
        protected virtual int FixedTop { get { return 0; } }
        protected virtual void PaintFixed(Graphics g) { }
        // Draws the content from y (already scrolled) and returns the bottom of what it drew.
        protected abstract int PaintContent(Graphics g, int y);

        public void Hit(Rectangle r, Action click, Action<Point> menu = null)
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

        // ----- the page's picture --------------------------------------------------------------------
        // The page is drawn into a picture kept between paints (a screen-type buffer, where text draws
        // fast). A change marks part of it out of date ("stale") and only that part is drawn again. Scrolling
        // moves the picture and draws only the strip that comes into view, as a browser does, so even a
        // page of tables scrolls at the display's full rate.

        BufferedGraphicsContext bufferContext;
        BufferedGraphics buffer;
        Size bufferSize;
        Rectangle stale;
        bool ownInvalidate, columnStale;

        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sx, int sy, int rop);
        const int SrcCopy = 0x00CC0020;

        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            if (!ownInvalidate) stale = stale.IsEmpty ? e.InvalidRect : Rectangle.Union(stale, e.InvalidRect);
            base.OnInvalidated(e);
        }

        // Repaints the screen from the picture without drawing anything anew.
        void Show() { ownInvalidate = true; try { Invalidate(); } finally { ownInvalidate = false; } }

        // The picture covers the whole page: no separate clearing first. (Windows' own double buffer is off,
        // so a cleared background would reach the screen on its own and show as a dark flash.)
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            if (buffer == null || bufferSize != ClientSize)
            {
                if (buffer != null) buffer.Dispose();
                if (bufferContext == null) bufferContext = new BufferedGraphicsContext();
                bufferContext.MaximumBuffer = new Size(Math.Max(Width, 1) + 1, Math.Max(Height, 1) + 1);
                buffer = bufferContext.Allocate(e.Graphics, ClientRectangle);
                bufferSize = ClientSize;
                stale = ClientRectangle;
            }
            stale = Rectangle.Intersect(stale, ClientRectangle);
            if (!stale.IsEmpty)
            {
                var area = stale;
                stale = Rectangle.Empty;
                var g = buffer.Graphics;
                var outer = g.Save();
                g.SetClip(area);
                try { Render(g, area); }
                finally { g.Restore(outer); }
            }
            if (columnStale)
            {
                // The scroll bar's column holds only the wash (pages keep a margin there): redrawn on its own,
                // after the strip (which can change the page's height by a pixel).
                columnStale = false;
                var g = buffer.Graphics;
                var column = ThumbArea;
                var state = g.Save();
                g.SetClip(column);
                Ui.HighQuality(g);
                g.CompositingQuality = CompositingQuality.AssumeLinear;
                try { PaintWash(g, column); DrawThumb(g); }
                finally { g.Restore(state); }
            }
            buffer.Render(e.Graphics);
        }

        // Pages whose top stays put (FixedTop) draw their wash fixed; the others scroll it with the content,
        // as the library does, so the picture can simply be moved.
        bool WashScrolls { get { return FixedTop == 0; } }

        void Render(Graphics g, Rectangle area)
        {
            Ui.HighQuality(g);
            g.CompositingQuality = CompositingQuality.AssumeLinear;
            PaintWash(g, area);
            hits.Clear();
            RecordingAreas.Clear();
            PaintFixed(g);
            int top = FixedTop;
            var state = g.Save();
            var content = new Rectangle(0, top, Width, Math.Max(0, Height - top));
            g.IntersectClip(content);
            visibleArea = Rectangle.Intersect(content, area);
            if (visibleArea.IsEmpty) visibleArea = new Rectangle(-1, -1, 1, 1);
            int bottom;
            try { bottom = PaintContent(g, top - scroll); }
            finally { visibleArea = Rectangle.Empty; }
            g.Restore(state);
            contentHeight = bottom + scroll - top + Ui.S(28);
            int max = Math.Max(0, contentHeight - (Height - top));
            if (scroll > max) { scroll = max; scrollPos = scrollTarget = max; stale = ClientRectangle; Show(); }
            DrawThumb(g);
            hovered = Find(mouse);
        }

        void PaintWash(Graphics g, Rectangle area)
        {
            using (var background = new SolidBrush(Ui.Background)) g.FillRectangle(background, area);
            int washHeight = Math.Max(1, Math.Min(Height, Math.Max(Ui.S(460), Height * 3 / 4)));
            int washTop = WashScrolls ? -scroll : 0;
            if (washTop + washHeight > area.Top)
                using (var wash = new LinearGradientBrush(new Rectangle(0, washTop - 1, Math.Max(1, Width), washHeight + 2), Ui.LibraryTop, Ui.Background, 90f))
                {
                    var blend = new Blend(3);
                    blend.Factors = new[] { 0f, 0.55f, 1f };
                    blend.Positions = new[] { 0f, 0.4f, 1f };
                    wash.Blend = blend;
                    wash.WrapMode = WrapMode.TileFlipXY; // no seam of the start colour at the far edge
                    g.FillRectangle(wash, 0, Math.Max(washTop, area.Top), Width, washTop + washHeight - Math.Max(washTop, area.Top));
                }
        }


        Rectangle ThumbArea { get { return new Rectangle(Width - Ui.S(10), FixedTop, Ui.S(10), Math.Max(0, Height - FixedTop)); } }

        void DrawThumb(Graphics g)
        {
            int top = FixedTop, view = Height - top;
            if (contentHeight <= view || view <= 0) return;
            int thumb = Math.Max(Ui.S(30), view * view / contentHeight);
            int y = top + (int)((long)(view - thumb) * scroll / Math.Max(1, contentHeight - view));
            using (var path = Ui.Rounded(new RectangleF(Width - Ui.S(7), y, Ui.S(4), thumb), Ui.F(2)))
            using (var brush = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                g.FillPath(brush, path);
        }

        // ----- smooth scrolling ------------------------------------------------------------------------

        float scrollPos, scrollTarget, scrollSpeed;
        bool scrolling;
        // True while the page glides: pages hold back their own small repaints (pulsing dots, rinks) meanwhile,
        // so every frame of the glide only draws the newly shown strip.
        protected bool Scrolling { get { return scrolling; } }
        long lastStep;
        readonly Stopwatch scrollClock = Stopwatch.StartNew();
        readonly Func<bool> scrollStep;

        int MaxScroll { get { return Math.Max(0, contentHeight - (Height - FixedTop)); } }

        void ScrollTo(float target)
        {
            if (scroll != (int)Math.Round(scrollPos)) scrollPos = scroll; // moved by the page itself
            scrollTarget = Math.Max(0, Math.Min(MaxScroll, target));
            if (scrolling) return;
            scrolling = true;
            scrollSpeed = 0;
            lastStep = scrollClock.ElapsedTicks;
            Animator.Run(scrollStep);
        }

        bool StepScroll()
        {
            if (!scrolling || IsDisposed) return scrolling = false;
            if (scroll != (int)Math.Round(scrollPos)) { scrolling = false; return false; } // the page jumped
            long now = scrollClock.ElapsedTicks;
            float dt = Math.Min(0.05f, (now - lastStep) / (float)Stopwatch.Frequency);
            lastStep = now;
            if (dt <= 0f) return true;
            // The library's spring (exact, critically damped): quick start, soft landing, no overshoot.
            FrameClock.Spring(ref scrollPos, ref scrollSpeed, scrollTarget, 22f, dt);
            bool done = Math.Abs(scrollPos - scrollTarget) < 0.5f && Math.Abs(scrollSpeed) < 8f;
            if (done) scrollPos = scrollTarget;
            MoveTo((int)Math.Round(scrollPos));
            if (done)
            {
                scrolling = false;
                // The content moved under a still mouse: hover is checked again once it has settled.
                var now2 = Find(mouse);
                if (now2 != hovered) { hovered = now2; Invalidate(); }
                Cursor = now2 != null && now2.Click != null ? Cursors.Hand : Cursors.Default;
            }
            // Painted by the window's message loop right after this step, as the library is (painting here,
            // inside the frame loop, made every twentieth frame or so wait for one more screen refresh).
            return scrolling;
        }

        // Moves the page to the new scroll position: the picture is moved and only the newly shown strip
        // (and the scroll bar) is drawn.
        void MoveTo(int target)
        {
            int dy = target - scroll;
            if (dy == 0) return;
            scroll = target;
            int top = FixedTop, view = Height - top;
            // Something already waiting to be drawn moves with the page.
            var waiting = stale.IsEmpty ? Rectangle.Empty : Rectangle.Intersect(new Rectangle(stale.X, stale.Y - dy, stale.Width, stale.Height), new Rectangle(0, top, Width, view));
            if (buffer == null || !WashScrolls || Math.Abs(dy) >= view || waiting.Height > view / 3)
            {
                stale = ClientRectangle;
                Show();
                return;
            }
            var g = buffer.Graphics;
            IntPtr dc = g.GetHdc();
            try
            {
                if (dy > 0) BitBlt(dc, 0, top, Width, view - dy, dc, 0, top + dy, SrcCopy);
                else BitBlt(dc, 0, top - dy, Width, view + dy, dc, 0, top, SrcCopy);
            }
            finally { g.ReleaseHdc(dc); }
            var strip = dy > 0 ? new Rectangle(0, Height - dy, Width, dy) : new Rectangle(0, top, Width, -dy);
            stale = waiting.IsEmpty ? strip : Rectangle.Union(strip, waiting);
            columnStale = true;
            Show();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Animator.Stop(scrollStep);
                if (buffer != null) buffer.Dispose();
                if (bufferContext != null) bufferContext.Dispose();
            }
            base.Dispose(disposing);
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
            if (scrolling) return; // checked when the page stops moving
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
            ScrollTo((scrolling ? scrollTarget : scroll) - e.Delta * Ui.S(150) / 120f); // as far as the library goes
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int page = Math.Max(Ui.S(60), Height - FixedTop - Ui.S(80));
            float from = scrolling ? scrollTarget : scroll;
            if (e.KeyCode == Keys.PageDown || e.KeyCode == Keys.Space) ScrollTo(from + page);
            else if (e.KeyCode == Keys.PageUp) ScrollTo(from - page);
            else if (e.KeyCode == Keys.Down) ScrollTo(from + Ui.S(60));
            else if (e.KeyCode == Keys.Up) ScrollTo(from - Ui.S(60));
            else if (e.KeyCode == Keys.Home) ScrollTo(0);
            else if (e.KeyCode == Keys.End) ScrollTo(MaxScroll);
        }

        public void ScrollToTop() { scrolling = false; scroll = 0; scrollPos = scrollTarget = 0; Invalidate(); }

        // ----- drawing helpers ------------------------------------------------------------------

        public const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;

        public static new void Text(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags extra = TextFormatFlags.Default)
        {
            DrawText(g, text, font, r, color, Flags | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | extra);
        }

        // While a page paints: the part of it on screen. Text outside it is not drawn at all, and text
        // wholly inside it needs no clipping (keeping the page's clip costs Windows a region copy on
        // every call, which made a page of tables take 100 ms to draw).
        [ThreadStatic] static Rectangle visibleArea;

        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            var view = visibleArea;
            if (!view.IsEmpty)
            {
                if (!r.IntersectsWith(view)) return;
                if (view.Contains(r)) flags &= ~TextFormatFlags.PreserveGraphicsClipping;
            }
            TextRenderer.DrawText(g, text ?? "", font, r, color, flags);
        }

        // Measures without the page's graphics (same result for untransformed text, and much cheaper).
        public static int Measure(Graphics g, string text, Font font)
        {
            return TextRenderer.MeasureText(text ?? "", font, Size.Empty, TextFormatFlags.NoPadding).Width;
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
            var font = Ui.Font("Segoe UI", 13f, FontStyle.Bold);
            var small = Ui.Font("Segoe UI", 10f);
            {
                DrawText(g, title, font, new Rectangle(x, y, Measure(g, title, font) + Ui.S(4), Ui.FontHeight(font)), Ui.Text, Flags);
                if (!string.IsNullOrEmpty(count))
                {
                    int w = Measure(g, title, font);
                    int cy = y + Ui.FontHeight(font) - Ui.FontHeight(small) - Ui.S(2);
                    DrawText(g, count, small, new Rectangle(x + w + Ui.S(6), cy, Measure(g, count, small) + Ui.S(4), Ui.FontHeight(small)), Ui.Muted, Flags);
                }
                return y + Ui.FontHeight(font) + Ui.S(12);
            }
        }

        // A small tag in the game's colour ("NHL 27"); returns its width.
        public static int GameTag(Graphics g, string game, int x, int y)
        {
            string text = Games.Name(game);
            var font = Ui.Font("Segoe UI Semibold", 8f, FontStyle.Bold);
            {
                int w = Measure(g, text, font) + Ui.S(14), h = Ui.S(20);
                var r = new Rectangle(x, y, w, h);
                var color = Games.Color(game);
                using (var path = Ui.Rounded(r, Ui.F(5)))
                using (var brush = new SolidBrush(Color.FromArgb(70, color)))
                    g.FillPath(brush, path);
                DrawText(g, text, font, r, Ui.Mix(color, Color.White, 0.65f), Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return w;
            }
        }

        // A small action button drawn on the canvas (registered as a hit); returns its width.
        // recording: a red "live" dot before the text, its halo pulsing with RecordingPulse (0..1).
        public int SmallButton(Graphics g, string text, int right, int y, Action click, bool primary = false, bool recording = false)
        {
            var font = Ui.Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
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
                DrawText(g, text, font, textArea, fore, Flags | (recording ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter);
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
        public static string Period(int p) { return p == 0 ? "1st" : p == 1 ? "2nd" : p == 2 ? "3rd" : p == 3 ? "OT" : "OT" + (p - 2); }
        public static string GameClock(int ticks) { int sec = ticks / 30; return sec < 60 ? sec + "." + (ticks / 3 % 10) : sec / 60 + ":" + (sec % 60).ToString("00"); }

        string expandedPlayer;
        static string PlayerKey(System.Collections.IList p)
        {
            return p.Count == 7 ? p[0] + "/" + p[1] + "/" + p[2] + "/" + p[3] : null;
        }

        protected int BoxScoreHeight(Graphics g, Dictionary<string, object> saved)
        {
            int rows = StatRows(Web.Obj(saved, "values") ?? new Dictionary<string, object>()).Count;
            int goals = Web.Arr(saved, "goals").Count;
            bool beside = Width - Ui.S(64) >= Ui.S(620);
            int statsH = rows > 0 ? Ui.S(30) + rows * Ui.S(26) : 0;
            int goalsH = goals > 0 ? Ui.S(30) + goals * Ui.S(24) : 0;
            int players = Web.Arr(saved, "scoring").Count;
            int scoringH = players == 0 ? 0 : Ui.S(40) + players * Ui.S(24);
            if (expandedPlayer != null)
                foreach (var item in Web.Arr(saved, "scoring"))
                    if (PlayerKey(Web.Arr(item)) == expandedPlayer) scoringH += Ui.S(66);
            return scoringH + Ui.S(8) + (beside ? Math.Max(statsH, goalsH) : statsH + (statsH > 0 && goalsH > 0 ? Ui.S(14) : 0) + goalsH) + Ui.S(16);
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
                        var mid = new Rectangle(area.X + vw, ry, statsW - vw * 2, Ui.FontHeight(small));
                        Text(g, row.Item1, small, mid, Ui.Muted, TextFormatFlags.HorizontalCenter);
                        if (row.Item4 != null && row.Item4[0] + row.Item4[1] > 0)
                        {
                            // The home team's share, as the game's stats screen draws it.
                            var bar = new Rectangle(mid.X + mid.Width / 6, ry + Ui.FontHeight(small) + Ui.S(3), mid.Width * 2 / 3, Ui.S(3));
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
                        Text(g, Period(period) + " \u00B7 " + GameClock(ticks), small, new Rectangle(gx, gy, Ui.S(96), Ui.FontHeight(small)), Ui.Dim);
                        Text(g, side == "home" ? home : side == "away" ? away : "Team not known", cell, new Rectangle(gx + Ui.S(100), gy - Ui.S(1), gw - Ui.S(100), cell.Height), side == null ? Ui.Muted : Ui.Text);
                        gy += Ui.S(24);
                    }
                    statsBottom = Math.Max(statsBottom, gy);
                }
                var scoring = Web.Arr(saved, "scoring");
                if (scoring.Count > 0)
                {
                    int sy = statsBottom + Ui.S(10);
                    bool extended = false;
                    foreach (var item in scoring) if (Web.Arr(item).Count == 7) extended = true;
                    string[] labels = extended ? new[] { "G", "A", "PTS", "SOG", "+/-" } : new[] { "G", "A", "PTS" };
                    int col = Math.Min(Ui.S(48), area.Width / 9);
                    int right = area.Right - labels.Length * col;
                    Text(g, "PLAYER STATS", label, new Rectangle(area.X, sy, right - area.X, label.Height), Ui.Muted);
                    for (int i = 0; i < labels.Length; i++)
                        Text(g, labels[i], label, new Rectangle(right + i * col, sy, col, label.Height), Ui.Muted, TextFormatFlags.Right);
                    sy += Ui.S(30);
                    foreach (var item in scoring)
                    {
                        var player = Web.Arr(item);
                        if (player.Count != 6 && player.Count != 7) continue;
                        int goalsFor, assists;
                        if (!int.TryParse(Convert.ToString(player[4]), out goalsFor) ||
                            !int.TryParse(Convert.ToString(player[5]), out assists)) continue;
                        string team = Convert.ToString(player[0]) == "0" ? home : away;
                        string key = PlayerKey(player);
                        var d = Web.Arr(player.Count == 7 ? player[6] : null);
                        bool skater = d.Count == 12, details = skater || d.Count == 4;
                        bool open = details && expandedPlayer == key;
                        string who = (details ? (open ? "-  " : "+  ") : "") + "#" + player[2] + " " + player[3];
                        int split = (right - area.X) * 3 / 5;
                        Text(g, who, cell, new Rectangle(area.X, sy, split, cell.Height), details ? Ui.Theme : Ui.Text);
                        Text(g, team, small, new Rectangle(area.X + split, sy, right - area.X - split, small.Height), Ui.Muted);
                        object[] numbers = { goalsFor, assists, goalsFor + assists, skater ? d[2] : "-", skater ? d[3] : "-" };
                        for (int i = 0; i < labels.Length; i++)
                            Text(g, Convert.ToString(numbers[i]), cell, new Rectangle(right + i * col, sy, col, cell.Height),
                                 i == 2 ? Ui.Theme : Ui.Text, TextFormatFlags.Right);
                        if (details) Hit(new Rectangle(area.X, sy, area.Width, Ui.S(24)),
                            delegate { expandedPlayer = open ? null : key; Invalidate(); });
                        sy += Ui.S(24);
                        if (!open) continue;
                        string[] lines = {
                            "Ice time " + Clock(Convert.ToInt32(d[0])) + "     PIM " + d[1],
                            skater ? "Hits " + d[4] + "     Blocks " + d[5] + "     Giveaways " + d[6] + "     Takeaways " + d[7]
                                   : "Saves " + (Convert.ToInt32(d[2]) - Convert.ToInt32(d[3])) + "/" + d[2],
                            skater ? "Faceoffs " + d[8] + "/" + d[9] + "     Passes " + d[10] + "/" + d[11]
                                   : "Goals against " + d[3]
                        };
                        foreach (string line in lines)
                        {
                            Text(g, line, small, new Rectangle(area.X + Ui.S(12), sy, area.Width - Ui.S(12), small.Height), Ui.Muted);
                            sy += Ui.S(22);
                        }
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

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, int flags);
        const int SetRedraw = 0x000B, RedrawInvalidate = 0x1, RedrawAllChildren = 0x80, RedrawUpdateNow = 0x100;

        void ShowPage(LauncherPage page)
        {
            // The switch reaches the screen as one finished picture: drawing waits while pages are shown
            // and hidden, then everything paints at once (pages show their last picture straight away).
            // Shown piece by piece, the new page appeared as a dark frame first, then its parts.
            bool hold = IsHandleCreated && Visible;
            if (hold) SendMessage(Handle, SetRedraw, IntPtr.Zero, IntPtr.Zero);
            try { SwitchPage(page); }
            finally
            {
                if (hold)
                {
                    SendMessage(Handle, SetRedraw, (IntPtr)1, IntPtr.Zero);
                    RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, RedrawInvalidate | RedrawAllChildren | RedrawUpdateNow);
                }
            }
        }

        void SwitchPage(LauncherPage page)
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
            AddLauncherSettingsItems(profileMenu);
            profileMenu.Items.Add(new ToolStripSeparator());
            profileMenu.Items.Add("Reload games (F5)", null, delegate { ReloadProfiles(); });
            profileMenu.Items.Add("Import game profile...", null, delegate { ImportProfile(); });
            profileMenu.Items.Add("Open profiles folder", null, delegate { OpenProfilesFolder(); });
            profileMenu.Show(screen);
        }
    }

    public sealed class StatsEventArgs : EventArgs { public string Game, Name; }
}
