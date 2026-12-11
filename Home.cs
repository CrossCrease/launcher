using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CrossCrease
{
    // The library as a home screen: one row of square game tiles along the top. The selected tile is
    // larger, framed, and has the game's name and state beside it; the rest of the page (HeroPanel)
    // shows that game. The row is see-through: the page's art shows behind it.
    sealed class LibraryView : Control
    {
        const float Speed = 14f; // how fast tiles grow and the row slides (per second, eased)

        readonly List<LibraryItem> items = new List<LibraryItem>();
        readonly Timer animation = new Timer { Interval = 10 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        long lastTicks;
        float[] grow = new float[0];
        float offset, offsetTarget;
        int selected = -1, hover = -1;

        public Func<LibraryItem, int, int, Bitmap> PosterProvider;
        // Kept for the profile's partner band and caption colour; the tiles show the cover alone.
        public Func<LibraryItem, Image> BadgeProvider;
        public Func<LibraryItem, Color> CaptionColorProvider;
        public event EventHandler SelectionChanged;
        public event EventHandler<ItemEventArgs> ItemActivated;
        public event EventHandler<ItemEventArgs> ItemMenuRequested;
#pragma warning disable 67
        // Game settings for a tile; the page's settings button does this now.
        public event EventHandler<ItemEventArgs> ItemSettingsRequested;
#pragma warning restore 67

        public LibraryView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.StandardDoubleClick, true);
            BackColor = Color.Transparent;
            TabStop = true;
            Height = RowHeight;
            animation.Tick += delegate { Step(); };
        }

        int TileSize { get { return Ui.S(92); } }
        int BigSize { get { return Ui.S(124); } }
        int Gap { get { return Ui.S(14); } }
        int PadX { get { return Ui.S(40); } }
        int TopY { get { return Ui.S(24); } }
        public int RowHeight { get { return TopY + BigSize + Ui.S(26); } }

        // Width that shows the given number of tiles and the selected game's name.
        public int WidthFor(int count) { count = Math.Max(1, count); return PadX * 2 + count * (TileSize + Gap) + (BigSize - TileSize) + Ui.S(240); }
        public int HeightFor(int count, int width) { return RowHeight; }

        public LibraryItem SelectedItem { get { return selected >= 0 && selected < items.Count ? items[selected] : null; } }

        public void SetItems(IList<LibraryItem> source, int selectIndex)
        {
            items.Clear();
            items.AddRange(source);
            grow = new float[items.Count];
            hover = -1;
            selected = items.Count == 0 ? -1 : Math.Max(0, Math.Min(selectIndex, items.Count - 1));
            if (selected >= 0) grow[selected] = 1f;
            nameWidth = -1;
            KeepInView(false);
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        void Select(int index)
        {
            if (index < 0 || index >= items.Count || index == selected) return;
            selected = index;
            nameWidth = -1;
            KeepInView(true);
            Start();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        // ----- layout ---------------------------------------------------------------------------------

        int nameWidth = -1;
        Font nameFont, stateFont;
        Font NameFont { get { return nameFont ?? (nameFont = new Font("Segoe UI Semibold", 13f, FontStyle.Bold)); } }
        Font StateFont { get { return stateFont ?? (stateFont = new Font("Segoe UI", 9.5f)); } }

        // Room for the selected game's name and state beside its tile.
        int NameWidth
        {
            get
            {
                if (nameWidth >= 0) return nameWidth;
                var item = SelectedItem;
                if (item == null) return nameWidth = 0;
                int name = TextRenderer.MeasureText(item.Profile.name, NameFont).Width;
                int state = Ui.S(16) + TextRenderer.MeasureText(Ui.StateTitle(item), StateFont).Width;
                return nameWidth = Math.Min(Ui.S(300), Math.Max(name, state)) + Ui.S(30);
            }
        }

        // Each tile's left edge and size for the given growth (null: the current one).
        float[] Lefts(float[] g, float scroll, out float[] sizes, out float right)
        {
            if (g == null) g = grow;
            var lefts = new float[items.Count];
            sizes = new float[items.Count];
            float x = PadX - scroll;
            int name = NameWidth;
            for (int i = 0; i < items.Count; i++)
            {
                float t = i < g.Length ? g[i] : 0f;
                sizes[i] = TileSize + (BigSize - TileSize) * t;
                lefts[i] = x;
                x += sizes[i] + Gap + (i == selected ? name * t : 0f);
            }
            right = x - Gap + PadX + scroll;
            return lefts;
        }

        void KeepInView(bool animate)
        {
            if (selected < 0) { offsetTarget = 0; if (!animate) offset = 0; return; }
            var settled = new float[items.Count];
            settled[selected] = 1f;
            float[] sizes; float right;
            var lefts = Lefts(settled, 0f, out sizes, out right);
            float left = lefts[selected] - PadX, end = lefts[selected] + sizes[selected] + NameWidth + PadX;
            float target = offsetTarget;
            if (left < target) target = left;
            else if (end > target + Width) target = end - Width;
            target = Math.Max(0f, Math.Min(target, Math.Max(0f, right - Width)));
            offsetTarget = target;
            if (!animate) offset = target;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            KeepInView(false);
            Invalidate();
        }

        // ----- animation ------------------------------------------------------------------------------

        void Start()
        {
            lastTicks = clock.ElapsedTicks;
            if (!animation.Enabled) animation.Start();
        }

        void Step()
        {
            long now = clock.ElapsedTicks;
            float dt = Math.Min(0.05f, (now - lastTicks) / (float)Stopwatch.Frequency);
            lastTicks = now;
            float k = 1f - (float)Math.Exp(-Speed * dt);
            bool moving = false;
            for (int i = 0; i < grow.Length; i++)
            {
                float target = i == selected ? 1f : 0f;
                grow[i] += (target - grow[i]) * k;
                if (Math.Abs(target - grow[i]) < 0.003f) grow[i] = target; else moving = true;
            }
            offset += (offsetTarget - offset) * k;
            if (Math.Abs(offsetTarget - offset) < 0.5f) offset = offsetTarget; else moving = true;
            if (!moving) animation.Stop();
            Invalidate();
        }

        // ----- input ----------------------------------------------------------------------------------

        int HitTest(Point p)
        {
            float[] sizes; float right;
            var lefts = Lefts(null, offset, out sizes, out right);
            for (int i = 0; i < items.Count; i++)
                if (new RectangleF(lefts[i], TopY, sizes[i], sizes[i]).Contains(p)) return i;
            return -1;
        }

        RectangleF TileRect(int index)
        {
            float[] sizes; float right;
            var lefts = Lefts(null, offset, out sizes, out right);
            return new RectangleF(lefts[index], TopY, sizes[index], sizes[index]);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int at = HitTest(e.Location);
            Cursor = at >= 0 ? Cursors.Hand : Cursors.Default;
            if (at != hover) { hover = at; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover >= 0) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            int at = HitTest(e.Location);
            if (at < 0) return;
            Select(at);
            if (e.Button == MouseButtons.Right && ItemMenuRequested != null)
                ItemMenuRequested(this, new ItemEventArgs { Item = items[at], ScreenLocation = PointToScreen(e.Location) });
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int at = HitTest(e.Location);
            if (e.Button == MouseButtons.Left && at >= 0 && ItemActivated != null) ItemActivated(this, new ItemEventArgs { Item = items[at] });
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float[] sizes; float right;
            Lefts(null, 0f, out sizes, out right);
            offsetTarget = Math.Max(0f, Math.Min(offsetTarget - e.Delta * Ui.S(120) / 120f, Math.Max(0f, right - Width)));
            Start();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: case Keys.Enter: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (items.Count == 0) return;
            switch (e.KeyCode)
            {
                case Keys.Left: Select(Math.Max(0, selected - 1)); e.Handled = true; break;
                case Keys.Right: Select(Math.Min(items.Count - 1, selected + 1)); e.Handled = true; break;
                case Keys.Home: Select(0); e.Handled = true; break;
                case Keys.End: Select(items.Count - 1); e.Handled = true; break;
                case Keys.Enter:
                    if (SelectedItem != null && ItemActivated != null) ItemActivated(this, new ItemEventArgs { Item = SelectedItem });
                    e.Handled = true;
                    break;
                case Keys.Apps:
                case Keys.F10:
                    if (e.KeyCode == Keys.F10 && !e.Shift) break;
                    if (SelectedItem != null && ItemMenuRequested != null)
                    {
                        var r = TileRect(selected);
                        ItemMenuRequested(this, new ItemEventArgs { Item = SelectedItem, ScreenLocation = PointToScreen(new Point((int)r.Right, (int)r.Bottom)) });
                    }
                    e.Handled = true;
                    break;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ----- painting -------------------------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            if (items.Count == 0) return;
            float[] sizes; float right;
            var lefts = Lefts(null, offset, out sizes, out right);
            for (int i = 0; i < items.Count; i++)
                if (i != selected) DrawTile(g, i, lefts[i], sizes[i]);
            if (selected >= 0)
            {
                DrawTile(g, selected, lefts[selected], sizes[selected]);
                DrawName(g, lefts[selected] + sizes[selected], grow[selected]);
            }
        }

        void DrawTile(Graphics g, int index, float left, float size)
        {
            if (left + size < -Ui.S(10) || left > Width + Ui.S(10)) return;
            // Whole pixels at rest, so a settled tile is sharp.
            var rect = new RectangleF((float)Math.Round(left), TopY, (float)Math.Round(size), (float)Math.Round(size));
            float t = grow[index], radius = Ui.F(10) + Ui.F(4) * t;
            var item = items[index];
            // Shadow for the selected one.
            if (t > 0.01f)
                for (int i = 3; i >= 1; i--)
                {
                    var shadow = new RectangleF(rect.X - i * Ui.F(2), rect.Y + Ui.F(6) + i * Ui.F(2), rect.Width + i * Ui.F(4), rect.Height);
                    using (var path = Ui.Rounded(shadow, radius + i * Ui.F(2)))
                    using (var brush = new SolidBrush(Color.FromArgb((int)(34 * t), 0, 0, 0))) g.FillPath(brush, path);
                }
            using (var path = Ui.Rounded(rect, radius))
            {
                var poster = PosterProvider != null ? PosterProvider(item, BigSize, BigSize * 3 / 2) : null;
                if (poster != null)
                {
                    // The cover's upper middle, square.
                    float side = poster.Width, top = (poster.Height - side) * 0.3f;
                    using (var texture = new TextureBrush(poster, WrapMode.Clamp))
                    {
                        texture.TranslateTransform(rect.X, rect.Y);
                        texture.ScaleTransform(rect.Width / side, rect.Height / side);
                        texture.TranslateTransform(0, -top);
                        g.FillPath(texture, path);
                    }
                }
                else
                    using (var fill = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillPath(fill, path);
                // Unselected tiles sit back a little; the hovered one comes forward.
                int dim = index == hover ? 0 : (int)(70 * (1f - t));
                if (dim > 0) using (var shade = new SolidBrush(Color.FromArgb(dim, 6, 8, 12))) g.FillPath(shade, path);
                if (index == hover && t < 0.99f) using (var lift = new SolidBrush(Color.FromArgb(18, 255, 255, 255))) g.FillPath(lift, path);
                using (var pen = new Pen(Color.FromArgb(30, 255, 255, 255), Math.Max(1f, Ui.F(1)))) g.DrawPath(pen, path);
            }
            // The focus frame: a white ring with a small gap, as on a console home screen.
            if (t > 0.01f)
            {
                float gap = Ui.F(4), width = Math.Max(2f, Ui.F(2.5f));
                var ring = RectangleF.Inflate(rect, gap, gap);
                int alpha = (int)((Focused ? 245 : 170) * t);
                using (var path = Ui.Rounded(ring, radius + gap))
                using (var pen = new Pen(Color.FromArgb(alpha, 255, 255, 255), width)) g.DrawPath(pen, path);
            }
        }

        void DrawName(Graphics g, float tileRight, float t)
        {
            var item = SelectedItem;
            if (item == null || t < 0.05f) return;
            int alpha = (int)(255 * Math.Min(1f, t * 1.4f));
            int x = (int)Math.Round(tileRight + Ui.S(22)), width = NameWidth - Ui.S(26);
            int nameH = NameFont.Height, stateH = StateFont.Height;
            int y = TopY + (BigSize - nameH - stateH - Ui.S(4)) / 2;
            TextRenderer.DrawText(g, item.Profile.name, NameFont, new Rectangle(x, y, width, nameH),
                Color.FromArgb(alpha, Ui.Text), TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            int sy = y + nameH + Ui.S(4), dot = Ui.S(8);
            using (var brush = new SolidBrush(Color.FromArgb(alpha, Ui.StateColor(item))))
                g.FillEllipse(brush, x + Ui.S(1), sy + (stateH - dot) / 2, dot, dot);
            TextRenderer.DrawText(g, Ui.StateTitle(item), StateFont, new Rectangle(x + Ui.S(15), sy, width - Ui.S(15), stateH),
                Color.FromArgb(alpha, Ui.Muted), TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animation.Dispose();
                if (nameFont != null) nameFont.Dispose();
                if (stateFont != null) stateFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
