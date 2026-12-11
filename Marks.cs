using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace CrossCrease
{
    public enum ButtonMark { None, CrossCrease, Discord }

    // The marks on the sign-in buttons, drawn as vectors so they stay sharp at every display scale. The
    // Discord mark is Discord's own logo, unchanged (from its brand kit); the CC mark is traced from the
    // CrossCrease logo (assets/crosscrease-cc-logo.png): white letters with a dark outline. The friends
    // panel (CrossCreaseNet) draws the same shapes.
    static class Marks
    {
        // Discord mark, viewBox 0 0 127.14 96.36. Body plus the two eyes (holes).
        static readonly float[] DISCORD_BODY = { 111.44f, 13.88f, 114.82f, 19.82f, 117.81f, 25.90f, 120.40f, 32.14f, 122.60f, 38.52f, 124.37f, 45.06f, 125.72f, 51.75f, 126.63f, 58.61f, 127.08f, 65.64f, 127.08f, 72.84f, 126.60f, 80.22f, 116.51f, 86.82f, 105.73f, 92.22f, 94.41f, 96.36f, 90.73f, 90.96f, 87.52f, 85.26f, 93.07f, 82.90f, 98.39f, 80.07f, 97.49f, 79.44f, 96.61f, 78.77f, 95.73f, 78.07f, 83.27f, 82.64f, 70.21f, 84.96f, 56.93f, 84.96f, 43.87f, 82.64f, 31.41f, 78.07f, 30.54f, 78.74f, 29.65f, 79.40f, 28.75f, 80.07f, 34.06f, 82.90f, 39.60f, 85.25f, 36.39f, 90.95f, 32.71f, 96.36f, 21.39f, 92.21f, 10.62f, 86.81f, 0.54f, 80.21f, 0.10f, 73.76f, 0.01f, 67.30f, 0.31f, 60.81f, 1.02f, 54.31f, 2.16f, 47.78f, 3.75f, 41.23f, 5.82f, 34.65f, 8.40f, 28.05f, 11.50f, 21.43f, 15.16f, 14.77f, 19.39f, 8.09f, 32.25f, 3.19f, 45.64f, 0.00f, 47.41f, 3.37f, 49.00f, 6.83f, 63.56f, 5.74f, 78.11f, 6.83f, 79.70f, 3.37f, 81.47f, 0.00f, 94.85f, 3.18f, 107.70f, 8.07f };
        static readonly float[] DISCORD_EYE_L = { 45.51f, 65.24f, 48.23f, 63.96f, 50.52f, 61.97f, 52.30f, 59.40f, 53.45f, 56.37f, 53.89f, 53.00f, 53.53f, 49.63f, 52.40f, 46.59f, 50.61f, 44.00f, 48.28f, 42.01f, 45.52f, 40.72f, 42.43f, 40.26f, 39.35f, 40.72f, 36.61f, 42.01f, 34.30f, 44.00f, 32.53f, 46.59f, 31.40f, 49.63f, 31.00f, 53.00f, 31.41f, 56.37f, 32.58f, 59.40f, 34.37f, 61.97f, 36.69f, 63.96f, 39.42f, 65.24f, 42.45f, 65.69f };
        static readonly float[] DISCORD_EYE_R = { 87.75f, 65.24f, 90.47f, 63.96f, 92.76f, 61.97f, 94.53f, 59.40f, 95.68f, 56.37f, 96.12f, 53.00f, 95.76f, 49.63f, 94.64f, 46.59f, 92.86f, 44.00f, 90.54f, 42.01f, 87.78f, 40.72f, 84.69f, 40.26f, 81.61f, 40.72f, 78.86f, 42.01f, 76.56f, 44.00f, 74.78f, 46.59f, 73.65f, 49.63f, 73.25f, 53.00f, 73.66f, 56.37f, 74.82f, 59.40f, 76.61f, 61.97f, 78.93f, 63.96f, 81.66f, 65.24f, 84.69f, 65.69f };
        static readonly float[] CC_OUTLINE_1 = { 106.20f, 0.00f, 336.81f, 0.00f, 262.20f, 88.00f, 146.37f, 88.00f, 119.20f, 152.00f, 261.28f, 152.00f, 191.28f, 250.00f, 39.63f, 250.00f, 0.00f, 194.22f, 51.43f, 51.12f };
        static readonly float[] CC_LETTER_1 = { 114.47f, 21.00f, 291.47f, 21.00f, 252.47f, 67.00f, 132.47f, 67.00f, 87.47f, 173.00f, 220.47f, 173.00f, 180.47f, 229.00f, 50.47f, 229.00f, 23.47f, 191.00f, 69.47f, 63.00f };
        static readonly float[] CC_OUTLINE_2 = { 287.91f, 40.00f, 514.88f, 40.00f, 443.63f, 130.00f, 327.64f, 130.00f, 302.60f, 192.00f, 472.31f, 192.00f, 397.31f, 282.00f, 220.15f, 282.00f, 183.05f, 225.61f, 232.46f, 94.25f };
        static readonly float[] CC_LETTER_2 = { 296.47f, 61.00f, 471.47f, 61.00f, 433.47f, 109.00f, 313.47f, 109.00f, 271.47f, 213.00f, 427.47f, 213.00f, 387.47f, 261.00f, 231.47f, 261.00f, 206.47f, 223.00f, 250.47f, 106.00f };
        const float DiscordW = 127.14f, DiscordH = 96.36f;
        const float CcW = 514.88f, CcH = 282f;
        static readonly Color Dark = Color.FromArgb(10, 12, 14);

        // The mark's size in whole pixels for a mark this many pixels high.
        public static Size Measure(ButtonMark mark, int height)
        {
            if (mark == ButtonMark.None) return Size.Empty;
            float aspect = mark == ButtonMark.Discord ? DiscordW / DiscordH : CcW / CcH;
            return new Size((int)Math.Round(height * aspect), height);
        }

        // Draws the mark with its top-left corner at a whole pixel; opacity below 1 for a disabled button.
        public static void Draw(Graphics g, ButtonMark mark, Point at, int height, float opacity)
        {
            if (mark == ButtonMark.None || height <= 0) return;
            var size = Measure(mark, height);
            // Drawn once at full opacity into a bitmap of the exact size, then copied 1:1 (never scaled), so a
            // dimmed CC mark does not show its outline through the letters.
            using (var bitmap = new Bitmap(size.Width + 2, size.Height + 2, PixelFormat.Format32bppPArgb))
            {
                using (var b = Graphics.FromImage(bitmap))
                {
                    b.SmoothingMode = SmoothingMode.AntiAlias;
                    b.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    b.TranslateTransform(1, 1); // room for the anti-aliased edge
                    if (mark == ButtonMark.Discord)
                    {
                        float s = height / DiscordH;
                        using (var path = new GraphicsPath(FillMode.Alternate))
                        {
                            path.AddPolygon(Points(DISCORD_BODY, s));
                            path.AddPolygon(Points(DISCORD_EYE_L, s));
                            path.AddPolygon(Points(DISCORD_EYE_R, s));
                            b.FillPath(Brushes.White, path);
                        }
                    }
                    else
                    {
                        float s = height / CcH;
                        using (var dark = new SolidBrush(Dark))
                        {
                            b.FillPolygon(dark, Points(CC_OUTLINE_1, s));
                            b.FillPolygon(Brushes.White, Points(CC_LETTER_1, s));
                            b.FillPolygon(dark, Points(CC_OUTLINE_2, s));
                            b.FillPolygon(Brushes.White, Points(CC_LETTER_2, s));
                        }
                    }
                }
                if (opacity >= 1f)
                {
                    g.DrawImageUnscaled(bitmap, at.X - 1, at.Y - 1);
                    return;
                }
                var matrix = new ColorMatrix { Matrix33 = opacity };
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetColorMatrix(matrix);
                    g.DrawImage(bitmap, new Rectangle(at.X - 1, at.Y - 1, bitmap.Width, bitmap.Height), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, attributes);
                }
            }
        }

        static PointF[] Points(float[] xy, float scale)
        {
            var points = new PointF[xy.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new PointF(xy[i * 2] * scale, xy[i * 2 + 1] * scale);
            return points;
        }
    }
}
