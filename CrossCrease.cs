using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("CrossCrease Launcher")]
[assembly: AssemblyDescription("Game-agnostic CrossCrease launcher")]
[assembly: AssemblyCompany("CrossCrease")]
[assembly: AssemblyProduct("CrossCrease")]
[assembly: AssemblyVersion(CrossCrease.BuildInfo.Version + ".0")]
[assembly: AssemblyFileVersion(CrossCrease.BuildInfo.Version + ".0")]
[assembly: AssemblyInformationalVersion(CrossCrease.BuildInfo.Version)]

namespace CrossCrease
{
    public static class BuildInfo
    {
        // Version source of truth for the launcher. Keep CHANGELOG.md in sync.
        public const string Version = "0.27.0";
        // Launcher release feed (same format as game package feeds) checked at startup.
        public const string UpdateFeed = "https://github.com/CrossCrease/launcher/releases/latest/download/crosscrease-launcher-feed.json";
        public const string ReleasesPage = "https://github.com/CrossCrease/launcher/releases/latest";
        // Where crash and problem reports go (the CrossCrease website; see Reports.cs).
        public const string ReportUrl = "https://crosscrease.com/dashboard/api/public/report";
    }

    public sealed class GameProfile
    {
        public string session_process { get; set; }
        public string session_pid { get; set; }
        public string required_game_version { get; set; }
        public Dictionary<string, string> optional_update_regions { get; set; }
        public LaunchToggle optional_update_toggle { get; set; }
        internal bool HasOptionalUpdate;
        public string id { get; set; }
        public string name { get; set; }
        public string system { get; set; }
        public string description { get; set; }
        public string status { get; set; }
        public string executable { get; set; }
        public string arguments { get; set; }
        public string working_directory { get; set; }
        public string required_file { get; set; }
        public string executable_relative { get; set; }
        public string arguments_template { get; set; }
        public string working_directory_relative { get; set; }
        public string required_file_relative { get; set; }
        public string[] search_roots { get; set; }
        public string accent { get; set; }
        // A logo for the foot of the cover (relative to the profile file) when the profile has no credits badge.
        public string cover_badge { get; set; }
        public string cover { get; set; }
        // Where the official cover is downloaded from on the player's PC (never bundled).
        public CoverDownload cover_download { get; set; }
        // The game's own wide wallpaper inside its folder (relative to the game's root), first found wins:
        // for PS4 games "sce_sys/pic1.png", the picture the console's home screen shows. Read from the
        // player's own copy; never downloaded or shipped.
        public List<string> wallpaper_relative { get; set; }
        // Downloadable packages (runtime, online files, ...) published by the game project.
        public string package_feed { get; set; }
        // Format of package_feed: empty for a CrossCrease feed, "faceoff_release" for a Faceoff release file.
        public string package_feed_format { get; set; }
        // What the setup steps call the downloaded runtime (default "CrossCrease runtime").
        public string runtime_name { get; set; }
        // The game's page in the public changelog (https only), linked from What's new.
        public string changelog_url { get; set; }
        public string[] packages { get; set; }
        // Oldest installed version of a package this profile can launch with ({ "runtime": "0.2.0" }).
        // An older installed version counts as missing, so the player is asked to download the current one.
        public Dictionary<string, string> minimum_versions { get; set; }
        public LaunchOption[] launch_options { get; set; }
        public LaunchToggle[] toggles { get; set; }
        // Choices between several values, shown under "Game options" in Game settings.
        public LaunchChoice[] choices { get; set; }
        public ProfileSetting[] settings { get; set; }
        // Settings the main Play button asks for once before the first launch (for example an online ID).
        public string[] play_settings { get; set; }
        // Lets players install the game from their own package files (for example PS4 .pkg).
        public PackageInstallOptions package_install { get; set; }
        // Where the game leaves a crash file and its logs, so the launcher can offer to send a report.
        public CrashReportOptions crash_reports { get; set; }
        // Who makes the runtime and who runs the online service, when that is not (only) CrossCrease.
        public ProfileCredits credits { get; set; }
        // A partner's own launcher or app that CrossCrease can download for the player (see Setup.cs, AppInstall).
        public AppInstallOptions app_install { get; set; }
        // Text of the main button (default "Play"), for example "Open Faceoff".
        public string play_label { get; set; }
        // What the located files are called in Game settings (default "Game files") and the line under it.
        public string location_title { get; set; }
        public string location_description { get; set; }
        // A version shown in the selection bar, read from a JSON file in the located folder.
        public VersionFileOptions version_file { get; set; }
        public string SourceFile { get; set; }
    }

    // Shown in the selection bar (logo) and in Game settings ("Runtime and online").
    public sealed class ProfileCredits
    {
        // An image relative to the profile file, for example a partner lockup.
        public string logo { get; set; }
        // A taller (for example stacked) version for the foot of the cover; the logo is used when missing.
        public string badge { get; set; }
        // One short line, for example "Faceoff runtime by Puck Peak · Online by CrossCrease".
        public string summary { get; set; }
        public CreditLine[] lines { get; set; }
    }

    // A partner's app (for example Faceoff, the NHL 27 launcher by Puck Peak) that CrossCrease downloads once from
    // the partner's own releases into a folder of the player's; from then on the app updates itself.
    public sealed class AppInstallOptions
    {
        public string name { get; set; }
        // Release file to read, in the same formats as package_feed (package_feed_format).
        public string feed { get; set; }
        public string feed_format { get; set; }
        // Suggested folder; environment variables and {launcher} work.
        public string folder { get; set; }
        // One line for the setup dialog, for example who makes the app.
        public string description { get; set; }
        // Free space the app needs to run well, in MB (a warning only).
        public long free_space_mb { get; set; }
    }

    public sealed class VersionFileOptions
    {
        // File relative to the located folder, and a top-level string key in it.
        public string file { get; set; }
        public string key { get; set; }
        // Shown before the version, for example "Faceoff".
        public string label { get; set; }
    }

    public sealed class CreditLine
    {
        public string label { get; set; }
        public string text { get; set; }
        // Optional https link, shown as a button with the text in "link".
        public string link { get; set; }
        public string url { get; set; }
    }

    // An additional way to start the game, shown as a button next to Play.
    public sealed class LaunchOption
    {
        public string id { get; set; }
        public string label { get; set; }
        public string[] packages { get; set; }
        public string[] settings { get; set; }
        public string executable { get; set; }
        public string arguments_template { get; set; }
        public string working_directory { get; set; }
    }

    // A per-player value asked for once in a small dialog (for example an online ID).
    public sealed class ProfileSetting
    {
        public string id { get; set; }
        public string label { get; set; }
        public string description { get; set; }
        public string pattern { get; set; }
        public string @default { get; set; }
        // A password or other secret: typed into a masked box and stored encrypted for the
        // Windows user (DPAPI) in the game's settings.json.
        public bool secret { get; set; }
        // Rarely changed (for example the server address): Game settings keeps it under "Advanced".
        public bool advanced { get; set; }
        // Offered when the player changes a saved value (for example renaming an online ID on the server).
        public SettingChange on_change { get; set; }
    }

    // A program the launcher can run when a saved setting changes. Labels and notes may use {previous}
    // and {value}; arguments_template may also use the usual tokens ({package:<id>}, {setting:<id>}, ...),
    // which see the values being saved. Secret settings reach the program as CROSSCREASE_SETTING_<ID>.
    // Exit code 0 means success; the program's last line of output is shown to the player.
    public sealed class SettingChange
    {
        public string title { get; set; }
        public string action_label { get; set; }
        public string action_note { get; set; }
        public string skip_label { get; set; }
        public string skip_note { get; set; }
        public string executable { get; set; }
        public string arguments_template { get; set; }
    }

    public enum GameState { Ready, Missing, NeedsDownload, Planned }

    public sealed class LibraryItem
    {
        public GameProfile Profile;
        public GameState State;
        public Color Accent;
        public string Executable;
        public string Root;
        public bool GameFound;
        public bool NeedsGameUpdate;
        public List<string> MissingPackages = new List<string>();
        public List<FeedPackage> Updates = new List<FeedPackage>();
    }

    public sealed class ItemEventArgs : EventArgs
    {
        public LibraryItem Item;
        public Point ScreenLocation;
    }

    static class Ui
    {
        public static float Scale = 1f;

        // Shared fonts for the drawn pages, made once (never dispose them). Pages used to make several fonts
        // for every row on every frame, and each font's Height opens a screen device context.
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static readonly Dictionary<Font, int> fontHeights = new Dictionary<Font, int>();
        public static Font Font(string family, float size, FontStyle style = FontStyle.Regular)
        {
            string key = family + "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style;
            Font font;
            if (!fonts.TryGetValue(key, out font)) fonts[key] = font = new Font(family, size, style);
            return font;
        }
        public static int FontHeight(Font font)
        {
            int height;
            if (!fontHeights.TryGetValue(font, out height)) fontHeights[font] = height = font.Height;
            return height;
        }

        public static readonly Color Background = Color.FromArgb(14, 16, 21);
        public static readonly Color Text = Color.FromArgb(240, 243, 247);
        public static readonly Color Muted = Color.FromArgb(158, 166, 178);
        public static readonly Color Dim = Color.FromArgb(108, 115, 127);
        public static readonly Color Brand = Color.FromArgb(39, 201, 179);
        public static readonly Color Green = Color.FromArgb(78, 210, 138);
        public static readonly Color Amber = Color.FromArgb(245, 176, 70);
        public static readonly Color Red = Color.FromArgb(229, 72, 79);
        public static readonly Color Grey = Color.FromArgb(96, 103, 115);
        public static readonly Color GreyCaption = Color.FromArgb(25, 27, 32);

        // Colour of the selected cover; the window tints toward it. Animated by MainForm.
        public static Color Theme = Color.FromArgb(39, 201, 179);

        // Surfaces use a deepened version of the theme so even bright cover colours keep white text readable.
        static Color Deep { get { return Mix(Theme, Color.Black, 0.18f); } }
        public static Color TopBarColor { get { return Mix(Background, Deep, 0.30f); } }
        public static Color BarColor { get { return Mix(Background, Deep, 0.40f); } }
        public static Color LibraryTop { get { return Mix(Background, Deep, 0.36f); } }

        public static Color FromHsl(float hue, float saturation, float lightness)
        {
            float c = (1f - Math.Abs(2f * lightness - 1f)) * saturation;
            float hp = (hue % 360f) / 60f;
            float x = c * (1f - Math.Abs(hp % 2f - 1f));
            float r = 0, g = 0, b = 0;
            if (hp < 1) { r = c; g = x; } else if (hp < 2) { r = x; g = c; } else if (hp < 3) { g = c; b = x; }
            else if (hp < 4) { g = x; b = c; } else if (hp < 5) { r = x; b = c; } else { r = c; b = x; }
            float m = lightness - c / 2f;
            return Color.FromArgb(Clamp255((r + m) * 255f), Clamp255((g + m) * 255f), Clamp255((b + m) * 255f));
        }

        static int Clamp255(float v) { return (int)Math.Max(0, Math.Min(255, Math.Round(v))); }

        // Fraction of a cover taken by a platform banner (PS4 blue bar, PS5 white/black bar) at the top.
        // Detected as the first strong horizontal colour edge in the top fifth; 0 when there is none.
        static float BannerFraction(Bitmap column)
        {
            int h = column.Height, limit = h / 5;
            var rows = new Color[limit + 1];
            for (int y = 0; y <= limit; y++)
            {
                int r = 0, g = 0, b = 0;
                for (int x = 0; x < column.Width; x++) { var c = column.GetPixel(x, y); r += c.R; g += c.G; b += c.B; }
                rows[y] = Color.FromArgb(r / column.Width, g / column.Width, b / column.Width);
            }
            int bestRow = -1; float bestEdge = 0f;
            for (int y = h / 25; y < limit; y++)
            {
                float edge = Math.Abs(rows[y].R - rows[y + 1].R) + Math.Abs(rows[y].G - rows[y + 1].G) + Math.Abs(rows[y].B - rows[y + 1].B);
                if (edge > bestEdge) { bestEdge = edge; bestRow = y; }
            }
            return bestEdge > 90f ? (bestRow + 2) / (float)h : 0f;
        }

        // Picks the main colour of the cover art itself: the platform banner and the rating/legal strip
        // are skipped, saturated pixels near the centre (usually the jersey) count most, and the result
        // keeps the cover's own hue at full strength. Returns null for colourless artwork.
        public static Color? Dominant(Image image)
        {
            const int sw = 48, sh = 64, bins = 36;
            float top;
            using (var column = new Bitmap(16, 200, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(column))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(image, new Rectangle(0, 0, 16, 200), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
                }
                top = BannerFraction(column);
            }
            float bottom = 0.88f;
            var weight = new float[bins];
            var rs = new float[bins]; var gs = new float[bins]; var bs = new float[bins];
            using (var sample = new Bitmap(sw, sh, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(sample))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(image, new Rectangle(0, 0, sw, sh), 0, image.Height * top, image.Width, image.Height * (bottom - top), GraphicsUnit.Pixel);
                }
                for (int y = 0; y < sh; y++)
                    for (int x = 0; x < sw; x++)
                    {
                        var c = sample.GetPixel(x, y);
                        float max = Math.Max(c.R, Math.Max(c.G, c.B)) / 255f, min = Math.Min(c.R, Math.Min(c.G, c.B)) / 255f;
                        float chroma = max - min, light = (max + min) / 2f;
                        if (chroma < 0.14f || light < 0.07f || light > 0.93f) continue;
                        float dx = Math.Abs(x / (float)(sw - 1) - 0.5f), dy = Math.Abs(y / (float)(sh - 1) - 0.55f);
                        float centre = 1f - 0.9f * Math.Min(1f, (dx * dx + dy * dy) * 2.2f);
                        float w = chroma * chroma * centre;
                        int bin = (int)(c.GetHue() / 360f * bins) % bins;
                        weight[bin] += w; rs[bin] += c.R * w; gs[bin] += c.G * w; bs[bin] += c.B * w;
                    }
            }
            int best = -1; float bestWeight = 0;
            for (int i = 0; i < bins; i++)
            {
                float around = weight[i] + 0.6f * (weight[(i + 1) % bins] + weight[(i + bins - 1) % bins]) +
                    0.25f * (weight[(i + 2) % bins] + weight[(i + bins - 2) % bins]);
                if (around > bestWeight) { bestWeight = around; best = i; }
            }
            if (best < 0 || bestWeight < 3f) return null;
            float sw2 = 0, r = 0, gr = 0, b = 0;
            for (int k = -1; k <= 1; k++)
            {
                int i = (best + k + bins) % bins;
                sw2 += weight[i]; r += rs[i]; gr += gs[i]; b += bs[i];
            }
            var avg = Color.FromArgb(Clamp255(r / sw2), Clamp255(gr / sw2), Clamp255(b / sw2));
            return FromHsl(avg.GetHue(), Math.Max(0.6f, Math.Min(0.95f, avg.GetSaturation() * 1.15f)), Math.Max(0.44f, Math.Min(0.58f, avg.GetBrightness())));
        }

        static Image textLogo;
        static bool textLogoLoaded;

        static Icon appIcon;
        static bool appIconLoaded;

        // The CrossCrease "CC" logo icon with every size (16-256 px), embedded in the executable; null if it cannot be read.
        public static Icon AppIcon
        {
            get
            {
                if (!appIconLoaded)
                {
                    appIconLoaded = true;
                    try
                    {
                        using (var stream = typeof(Ui).Assembly.GetManifestResourceStream("CrossCrease.Icon.ico"))
                            if (stream != null) appIcon = new Icon(stream);
                    }
                    catch { appIcon = null; }
                }
                return appIcon;
            }
        }

        // The CrossCrease text logo embedded in the executable; null if it cannot be read.
        public static Image TextLogo
        {
            get
            {
                if (!textLogoLoaded)
                {
                    textLogoLoaded = true;
                    try
                    {
                        using (var stream = typeof(Ui).Assembly.GetManifestResourceStream("CrossCrease.TextLogo.png"))
                            if (stream != null) using (var raw = Image.FromStream(stream)) textLogo = new Bitmap(raw);
                    }
                    catch { textLogo = null; }
                }
                return textLogo;
            }
        }

        public static int S(float value) { return (int)Math.Round(value * Scale); }
        public static float F(float value) { return value * Scale; }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static float Luma(Color c) { return (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f; }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void HighQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.AssumeLinear;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        static FontFamily heavyFamily;
        static FontStyle heavyStyle;

        // "Segoe UI Black" when installed, otherwise bold Segoe UI.
        public static FontFamily Heavy(out FontStyle style)
        {
            if (heavyFamily == null)
            {
                try { heavyFamily = new FontFamily("Segoe UI Black"); heavyStyle = FontStyle.Regular; }
                catch (ArgumentException) { heavyFamily = new FontFamily("Segoe UI"); heavyStyle = FontStyle.Bold; }
            }
            style = heavyStyle;
            return heavyFamily;
        }

        public static Font HeavyFont(float points)
        {
            FontStyle style;
            var family = Heavy(out style);
            return new Font(family, points, style);
        }

        public static readonly Color Blue = Color.FromArgb(92, 170, 255);

        // A player's round avatar: their initial on a colour of their own (from the id), tinted toward the theme.
        // A player's round letter badge. Drawn once per player and size, then reused: pages show
        // dozens of them and each used to cost a font and a text draw on every frame.
        static readonly Dictionary<string, Bitmap> avatars = new Dictionary<string, Bitmap>();

        public static void DrawAvatar(Graphics g, Rectangle a, string id, string name)
        {
            if (a.Width <= 0 || a.Height <= 0 || !g.IsVisible(a)) return;
            string letter = !string.IsNullOrEmpty(name) ? name.Substring(0, 1).ToUpperInvariant() : "?";
            string key = (id ?? name ?? "") + "|" + letter + "|" + a.Width + "x" + a.Height + "|" + Theme.ToArgb();
            Bitmap picture;
            if (!avatars.TryGetValue(key, out picture))
            {
                if (avatars.Count > 600) { foreach (var old in avatars.Values) old.Dispose(); avatars.Clear(); }
                int hash = 0;
                foreach (char c in id ?? name ?? "") hash = hash * 31 + c;
                var color = Mix(FromHsl(Math.Abs(hash % 360), 0.38f, 0.40f), Theme, 0.15f);
                picture = new Bitmap(a.Width, a.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                // The letter is drawn on the solid circle colour, then the circle is cut out with smooth edges.
                using (var face = new Bitmap(a.Width, a.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var fg = Graphics.FromImage(face))
                    {
                        fg.Clear(color);
                        // Grey-scale smoothing hinted to the pixel grid: on the solid colour it is as crisp as
                        // Windows text and has no colour fringes (ClearType needs the screen's pixel layout).
                        fg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        // (GDI+ draws a font a little smaller than Windows text did: 0.37 matches the earlier 0.34.)
                        using (var font = new Font("Segoe UI", Math.Max(7.5f, a.Height / Scale * 0.37f), FontStyle.Bold))
                        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var white = new SolidBrush(Color.White))
                            fg.DrawString(letter, font, white, new RectangleF(0, 0, a.Width, a.Height + F(0.5f)), format);
                    }
                    using (var pg = Graphics.FromImage(picture))
                    using (var brush = new TextureBrush(face))
                    {
                        pg.SmoothingMode = SmoothingMode.AntiAlias;
                        pg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        pg.FillEllipse(brush, 0, 0, a.Width, a.Height);
                    }
                }
                avatars[key] = picture;
            }
            g.DrawImageUnscaled(picture, a.X, a.Y);
        }

        // Two people (the friends icon), drawn as lines so it stays sharp at every scale.
        public static void DrawPeople(Graphics g, Rectangle r, Color color)
        {
            float w = r.Width;
            using (var pen = new Pen(color, F(1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawEllipse(pen, r.X + w * 0.12f, r.Y + w * 0.08f, w * 0.38f, w * 0.38f);
                g.DrawArc(pen, r.X - w * 0.02f, r.Y + w * 0.56f, w * 0.66f, w * 0.7f, 195, 150);
                g.DrawArc(pen, r.X + w * 0.56f, r.Y + w * 0.12f, w * 0.3f, w * 0.3f, 270, 220);
                g.DrawArc(pen, r.X + w * 0.5f, r.Y + w * 0.6f, w * 0.52f, w * 0.6f, 230, 110);
            }
        }

        public static string StateCaption(LibraryItem item)
        {
            if (item.State == GameState.Ready && (item.NeedsGameUpdate || item.Updates.Count > 0)) return "Update required";
            switch (item.State)
            {
                case GameState.Ready: return "Ready to play";
                case GameState.Missing: return "Set up";
                case GameState.NeedsDownload: return "Set up";
                default: return "Coming soon";
            }
        }

        public static string StateTitle(LibraryItem item)
        {
            if (item.State == GameState.Ready && (item.NeedsGameUpdate || item.Updates.Count > 0)) return "Update required";
            switch (item.State)
            {
                case GameState.Ready: return "Ready to play";
                case GameState.Missing: return "Ready to set up";
                case GameState.NeedsDownload: return "Ready to set up";
                default: return "Coming soon";
            }
        }

        public static Color StateColor(LibraryItem item)
        {
            if (item.State == GameState.Ready && (item.NeedsGameUpdate || item.Updates.Count > 0)) return Blue;
            switch (item.State)
            {
                case GameState.Ready: return Green;
                case GameState.Missing: return Blue;
                case GameState.NeedsDownload: return Blue;
                default: return Dim;
            }
        }
    }

    // Generates CrossCrease-branded poster artwork, or frames a user-supplied cover image.
    static class CoverArt
    {
        public static Bitmap Render(LibraryItem item, Image custom, int w, int h, bool grey, Color? fadeTo)
        {
            var art = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(art))
            {
                Ui.HighQuality(g);
                if (custom != null) DrawCustom(g, custom, w, h);
                else DrawGenerated(g, item, w, h);
            }
            if (grey) art = Desaturate(art, 0.5f);
            if (fadeTo.HasValue)
            {
                using (var g = Graphics.FromImage(art))
                {
                    float top = h * 0.72f;
                    var fill = new RectangleF(0, top, w, h - top);
                    using (var brush = new LinearGradientBrush(new RectangleF(0, top - 1, w, h - top + 2),
                        Color.FromArgb(0, fadeTo.Value), fadeTo.Value, 90f))
                        g.FillRectangle(brush, fill);
                }
            }
            return art;
        }

        // Box art is usually wider than the 2:3 poster. Rather than cropping its sides, fit it to the
        // poster width at the top and fill the remaining strip with a blurred extension of the image.
        static void DrawCustom(Graphics g, Image image, int w, int h)
        {
            float imageAspect = image.Width / (float)image.Height;
            float posterAspect = w / (float)h;
            if (imageAspect <= posterAspect * 1.04f)
            {
                DrawFill(g, image, new Rectangle(0, 0, w, h));
                return;
            }
            using (var tiny = new Bitmap(8, 12, PixelFormat.Format32bppPArgb))
            {
                using (var tg = Graphics.FromImage(tiny))
                {
                    tg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    // Sample the lower part of the cover so the extension continues its colours.
                    tg.DrawImage(image, new Rectangle(0, 0, 8, 12),
                        0, image.Height * 0.55f, image.Width, image.Height * 0.45f, GraphicsUnit.Pixel);
                }
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    var previous = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(tiny, new Rectangle(0, 0, w, h), 0, 0, 8, 12, GraphicsUnit.Pixel, attributes);
                    g.InterpolationMode = previous;
                }
            }
            float fittedHeight = w / imageAspect;
            g.DrawImage(image, 0f, 0f, (float)w, fittedHeight);
            // Soften the seam between the artwork and the blurred extension.
            float seam = Math.Min(h * 0.06f, fittedHeight * 0.2f);
            var seamRect = new RectangleF(0, fittedHeight - seam, w, seam * 2f);
            using (var brush = new LinearGradientBrush(new RectangleF(0, seamRect.Y - 1, w, seamRect.Height + 2),
                Color.FromArgb(0, 0, 0, 0), Color.FromArgb(70, 0, 0, 0), 90f))
                g.FillRectangle(brush, seamRect);
        }

        static void DrawFill(Graphics g, Image image, Rectangle area)
        {
            float scale = Math.Max(area.Width / (float)image.Width, area.Height / (float)image.Height);
            float dw = image.Width * scale, dh = image.Height * scale;
            g.DrawImage(image, area.X + (area.Width - dw) / 2f, area.Y + (area.Height - dh) / 2f, dw, dh);
        }

        static void DrawGenerated(Graphics g, LibraryItem item, int w, int h)
        {
            Color accent = item.Accent;
            using (var background = new LinearGradientBrush(new Rectangle(0, -1, w, h + 2), Color.Black, Color.Black, 90f))
            {
                var blend = new ColorBlend(3);
                blend.Colors = new[] { Ui.Mix(accent, Color.White, 0.2f), accent, Ui.Mix(accent, Color.Black, 0.8f) };
                blend.Positions = new[] { 0f, 0.42f, 1f };
                background.InterpolationColors = blend;
                g.FillRectangle(background, 0, 0, w, h);
            }

            using (var glowPath = new GraphicsPath())
            {
                glowPath.AddEllipse(w * 0.78f - w * 0.95f, h * 0.08f - w * 0.95f, w * 1.9f, w * 1.9f);
                using (var glow = new PathGradientBrush(glowPath))
                {
                    glow.CenterColor = Color.FromArgb(85, 255, 255, 255);
                    glow.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                    g.FillPath(glow, glowPath);
                }
            }

            // Ice markings: a faceoff circle behind the number and the goal crease at the bottom.
            float cx = w / 2f, cy = h * 0.53f;
            using (var sticks = new Pen(Color.FromArgb(16, 255, 255, 255), w * 0.045f))
            {
                sticks.StartCap = LineCap.Round;
                sticks.EndCap = LineCap.Round;
                g.DrawLine(sticks, w * 0.06f, h * 0.14f, w * 0.88f, h * 0.86f);
                g.DrawLine(sticks, w * 0.94f, h * 0.14f, w * 0.12f, h * 0.86f);
            }
            using (var line = new Pen(Color.FromArgb(42, 255, 255, 255), Math.Max(1f, w * 0.012f)))
            {
                float r = w * 0.4f;
                g.DrawEllipse(line, cx - r, cy - r, r * 2, r * 2);
                g.DrawLine(line, cx - r - w * 0.06f, cy - r * 0.35f, cx - r, cy - r * 0.35f);
                g.DrawLine(line, cx - r - w * 0.06f, cy + r * 0.35f, cx - r, cy + r * 0.35f);
                g.DrawLine(line, cx + r, cy - r * 0.35f, cx + r + w * 0.06f, cy - r * 0.35f);
                g.DrawLine(line, cx + r, cy + r * 0.35f, cx + r + w * 0.06f, cy + r * 0.35f);

                float goal = h * 0.92f, crease = w * 0.19f;
                using (var creaseFill = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                    g.FillPie(creaseFill, cx - crease, goal - crease, crease * 2, crease * 2, 180, 180);
                g.DrawArc(line, cx - crease, goal - crease, crease * 2, crease * 2, 180, 180);
                g.DrawLine(line, 0, goal, w, goal);
            }

            string prefix, token;
            SplitName(item.Profile.name, out prefix, out token);
            FontStyle heavyStyle;
            var heavy = Ui.Heavy(out heavyStyle);
            FillText(g, token, heavy, heavyStyle, new RectangleF(w * 0.12f, h * 0.415f, w * 0.76f, h * 0.25f), Color.White, h * 0.012f);
            if (prefix.Length > 0)
                FillText(g, prefix.ToUpperInvariant(), heavy, heavyStyle, new RectangleF(w * 0.24f, h * 0.30f, w * 0.52f, h * 0.075f), Color.FromArgb(240, 255, 255, 255), h * 0.008f);

            using (var small = new Font("Segoe UI", Math.Max(6f, h * 0.031f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var white = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
            {
                g.DrawString("CROSSCREASE", small, white, w * 0.06f, h * 0.035f);
                string platform = Platform(item.Profile);
                if (platform.Length > 0)
                {
                    var size = g.MeasureString(platform, small);
                    var badge = new RectangleF(w * 0.94f - size.Width - h * 0.012f, h * 0.035f - h * 0.004f, size.Width + h * 0.012f, size.Height + h * 0.006f);
                    using (var path = Ui.Rounded(badge, h * 0.012f))
                    using (var pen = new Pen(Color.FromArgb(170, 255, 255, 255), Math.Max(1f, h * 0.004f)))
                        g.DrawPath(pen, path);
                    g.DrawString(platform, small, white, badge.X + h * 0.006f, badge.Y + h * 0.003f);
                }
            }
        }

        static void FillText(Graphics g, string text, FontFamily family, FontStyle style, RectangleF box, Color color, float shadow)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (var path = new GraphicsPath())
            {
                path.AddString(text, family, (int)style, 100f, PointF.Empty, StringFormat.GenericTypographic);
                var bounds = path.GetBounds();
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                float scale = Math.Min(box.Width / bounds.Width, box.Height / bounds.Height);
                using (var matrix = new Matrix())
                {
                    matrix.Translate(box.X + box.Width / 2f, box.Y + box.Height / 2f);
                    matrix.Scale(scale, scale);
                    matrix.Translate(-(bounds.X + bounds.Width / 2f), -(bounds.Y + bounds.Height / 2f));
                    path.Transform(matrix);
                }
                using (var offset = new Matrix())
                using (var shadowPath = (GraphicsPath)path.Clone())
                using (var shadowBrush = new SolidBrush(Color.FromArgb(80, 0, 0, 0)))
                {
                    offset.Translate(0, shadow);
                    shadowPath.Transform(offset);
                    g.FillPath(shadowBrush, shadowPath);
                }
                using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
            }
        }

        static Bitmap Desaturate(Bitmap source, float brightness)
        {
            var result = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
            float r = 0.299f * brightness, gr = 0.587f * brightness, b = 0.114f * brightness;
            var matrix = new ColorMatrix(new[] {
                new[] { r, r, r, 0f, 0f },
                new[] { gr, gr, gr, 0f, 0f },
                new[] { b, b, b, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0.02f, 0.022f, 0.028f, 0f, 1f }
            });
            using (var attributes = new ImageAttributes())
            using (var g = Graphics.FromImage(result))
            {
                attributes.SetColorMatrix(matrix);
                g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }
            source.Dispose();
            return result;
        }

        public static void SplitName(string name, out string prefix, out string token)
        {
            name = (name ?? "").Trim();
            token = MainForm.ProfileToken(name);
            int number;
            int index = name.LastIndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (int.TryParse(token, out number) && index >= 0)
                prefix = name.Remove(index, token.Length).Trim();
            else
                prefix = "";
        }

        public static string Platform(GameProfile profile)
        {
            string system = profile.system ?? "";
            if (Contains(system, "PlayStation 5") || Contains(system, "PS5")) return "PS5";
            if (Contains(system, "PlayStation 4") || Contains(system, "PS4")) return "PS4";
            if (Contains(system, "Xbox Series")) return "XSX";
            if (Contains(system, "Xbox One")) return "XB1";
            if (Contains(system, "Windows") || Contains(system, "PC")) return "PC";
            return "";
        }

        static bool Contains(string value, string part) { return value.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }
    }

    public enum ButtonKind { Primary, Secondary, Ghost }

    // A text box for profile settings. For a secret setting the text is masked and other programs
    // cannot read it: the window text is withheld from requests sent by other threads (other
    // processes, accessibility tools), as Windows does for its own password boxes.
    public sealed class SettingTextBox : TextBox
    {
        const int WM_GETTEXT = 0x000D, WM_GETTEXTLENGTH = 0x000E, ISMEX_SEND = 0x1;
        [DllImport("user32.dll")] static extern int InSendMessageEx(IntPtr reserved);

        bool secret;
        public bool Secret
        {
            get { return secret; }
            set { secret = value; UseSystemPasswordChar = value; }
        }

        protected override void WndProc(ref Message m)
        {
            if (secret && (m.Msg == WM_GETTEXT || m.Msg == WM_GETTEXTLENGTH) && (InSendMessageEx(IntPtr.Zero) & ISMEX_SEND) != 0)
            {
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }
    }

    public sealed class FlatButton : Control
    {
        ButtonKind kind = ButtonKind.Secondary;
        Color accent = Ui.Brand;
        bool playIcon, hover, pressed, keyPressed;
        ButtonMark mark;

        public ButtonKind Kind { get { return kind; } set { kind = value; Invalidate(); } }
        public Color Accent { get { return accent; } set { accent = value; Invalidate(); } }
        public bool ShowPlayIcon { get { return playIcon; } set { playIcon = value; Invalidate(); } }
        // A brand mark left of the text (sign-in buttons): the CrossCrease CC or the Discord logo.
        public ButtonMark Mark { get { return mark; } set { mark = value; Invalidate(); } }

        public FlatButton()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            BackColor = Color.Transparent;
            ForeColor = Ui.Text;
            Cursor = Cursors.Hand;
            TabStop = true;
            Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold);
        }

        public int PreferredWidth()
        {
            int text = TextRenderer.MeasureText(Text, Font).Width;
            int pad = kind == ButtonKind.Ghost ? Ui.S(14) : Ui.S(24);
            return text + pad * 2 + (playIcon ? Ui.S(22) : 0) + (mark != ButtonMark.None ? MarkSize().Width + MarkGap() : 0);
        }

        // The mark in whole pixels, a little over the font's em height (the Discord mark a little more: it is narrower).
        Size MarkSize(float dpi)
        {
            float em = Font.SizeInPoints * dpi / 72f;
            return Marks.Measure(mark, (int)Math.Round(em * (mark == ButtonMark.Discord ? 1.2f : 1.1f)));
        }

        Size MarkSize()
        {
            using (var g = CreateGraphics()) return MarkSize(g.DpiY);
        }

        int MarkGap() { return mark == ButtonMark.Discord ? Ui.S(9) : Ui.S(8); }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled) { hover = false; pressed = false; }
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return (keyData & Keys.KeyCode) == Keys.Enter || base.IsInputKey(keyData);
        }

        // A key released here only counts when it was also pressed here, so the Enter that closed another
        // dialog does not click the button that has focus in the next one.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) keyPressed = true;
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            bool mine = keyPressed;
            keyPressed = false;
            if (mine && Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyUp(e);
        }

        protected override void OnLeave(EventArgs e) { keyPressed = false; base.OnLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Color fill, fore;
            if (kind == ButtonKind.Primary)
            {
                if (!Enabled) { fill = Color.FromArgb(40, 255, 255, 255); fore = Color.FromArgb(125, 255, 255, 255); }
                else
                {
                    fill = pressed ? Ui.Mix(accent, Color.Black, 0.18f) : hover ? Ui.Mix(accent, Color.White, 0.16f) : accent;
                    fore = Ui.Luma(accent) > 0.55f ? Color.FromArgb(12, 14, 18) : Color.White;
                }
            }
            else if (kind == ButtonKind.Secondary)
            {
                fill = Color.FromArgb(!Enabled ? 18 : pressed ? 28 : hover ? 60 : 38, 255, 255, 255);
                fore = Enabled ? Ui.Text : Color.FromArgb(115, 255, 255, 255);
            }
            else
            {
                fill = Color.FromArgb(!Enabled ? 0 : pressed ? 22 : hover ? 34 : 0, 255, 255, 255);
                fore = !Enabled ? Ui.Dim : hover ? Ui.Text : Ui.Muted;
            }

            if (fill.A > 0)
                using (var path = Ui.Rounded(rect, Ui.F(8)))
                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);
            if (Focused && ShowFocusCues)
            {
                var ring = rect;
                ring.Inflate(-Ui.F(2.5f), -Ui.F(2.5f));
                using (var path = Ui.Rounded(ring, Ui.F(6)))
                using (var pen = new Pen(Color.FromArgb(170, fore), Ui.F(1.5f)))
                    g.DrawPath(pen, path);
            }

            var size = g.MeasureString(Text, Font);
            float icon = playIcon ? Ui.F(13) : 0f, iconGap = playIcon ? Ui.F(10) : 0f;
            Size markSize = Size.Empty;
            if (mark != ButtonMark.None)
            {
                markSize = MarkSize(g.DpiY);
                icon = markSize.Width;
                iconGap = MarkGap();
            }
            float x = (Width - (icon + iconGap + size.Width)) / 2f, cy = Height / 2f;
            if (mark != ButtonMark.None) x = (float)Math.Round(x);
            using (var brush = new SolidBrush(fore))
            {
                if (mark != ButtonMark.None)
                {
                    Marks.Draw(g, mark, new Point((int)x, (int)Math.Round(cy - markSize.Height / 2f)), markSize.Height, Enabled ? 1f : 0.45f);
                    x += icon + iconGap;
                }
                if (playIcon)
                {
                    g.FillPolygon(brush, new[] {
                        new PointF(x, cy - icon * 0.6f), new PointF(x + icon, cy), new PointF(x, cy + icon * 0.6f)
                    });
                    x += icon + iconGap;
                }
                g.DrawString(Text, Font, brush, x, cy - size.Height / 2f);
            }
        }
    }

    public enum LauncherPage { Library, Online, Stats, Leaderboards }

    // The top bar: logo, the page tabs (Library, Online, Stats), and on the right a launcher update
    // when there is one, the support heart (Support.cs), the player's CrossCreaseNet chip (avatar and
    // name, or Join) and the friends button. The chip opens a menu that also holds the rarely needed tools (reload games, import a
    // profile, the profiles folder).
    sealed class TopBar : Control
    {
        // Shown when a newer launcher release exists.
        public readonly FlatButton UpdateButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Launcher update", Visible = false };

        public event EventHandler<PageEventArgs> PageChosen;
        public event EventHandler<PointEventArgs> ProfileClicked;
        public event EventHandler FriendsClicked;
        public event EventHandler SupportClicked, SupportHover; // SupportHover: the mouse came or went (SupportHot)

        LauncherPage page = LauncherPage.Library;
        string profileName, profileId; // null: not signed in to CrossCreaseNet
        int requests;
        bool friendsOpen;
        object hot; // the tab (LauncherPage), "profile", "friends" or "support" under the mouse
        readonly Dictionary<LauncherPage, Rectangle> tabs = new Dictionary<LauncherPage, Rectangle>();
        Rectangle profileBox, friendsBox, supportBox;
        float supportBeat; // 0..1: how full the heart is while it beats once by itself

        public LauncherPage Page { get { return page; } set { page = value; Invalidate(); } }
        public void SetProfile(string id, string name) { profileId = id; profileName = name; PerformLayout(); Invalidate(); }
        // incoming: friend requests (amber badge); online: friends online now, shown beside the icon.
        public void SetFriends(bool open, int incoming, int online)
        {
            bool relayout = (online > 0) != (friendsOnline > 0) || online.ToString().Length != friendsOnline.ToString().Length;
            friendsOpen = open; requests = incoming; friendsOnline = online;
            if (relayout) PerformLayout();
            Invalidate();
        }
        int friendsOnline;

        public Rectangle SupportBox { get { return supportBox; } }
        public bool SupportHot { get { return "support".Equals(hot); } }

        // The heart fills and empties once, in a little over a second.
        public void BeatSupport()
        {
            var clock = Stopwatch.StartNew();
            Animator.Run(delegate
            {
                float t = (float)clock.Elapsed.TotalSeconds;
                float level = IsDisposed ? 0f : Math.Max(0f, Math.Min(1f, Math.Min(t / 0.25f, (1.4f - t) / 0.45f)));
                supportBeat = level * level * (3f - 2f * level);
                if (!IsDisposed) Invalidate(supportBox);
                return !IsDisposed && t < 1.4f;
            });
        }

        static Font CountFont() { return new Font("Segoe UI Semibold", 10f, FontStyle.Bold); }

        public TopBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = Ui.S(54);
            BackColor = Ui.Background;
            UpdateButton.Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            Controls.Add(UpdateButton);
        }

        static Font TabFont() { return new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Ui.S(36), cy = Height / 2, x = Width - Ui.S(22);
            int friendsWidth = h;
            if (friendsOnline > 0)
                using (var font = CountFont()) friendsWidth = h + Ui.S(12) + TextRenderer.MeasureText(friendsOnline.ToString(), font).Width;
            friendsBox = new Rectangle(x - friendsWidth, cy - h / 2, friendsWidth, h);
            x = friendsBox.X - Ui.S(8);
            int chipWidth;
            using (var font = TabFont())
            {
                if (profileName != null) chipWidth = Ui.S(8) + Ui.S(26) + Ui.S(9) + TextRenderer.MeasureText(profileName, font).Width + Ui.S(14);
                else chipWidth = Ui.S(14) + Marks.Measure(ButtonMark.CrossCrease, Ui.S(16)).Width + Ui.S(9) + TextRenderer.MeasureText("Join CrossCreaseNet", font).Width + Ui.S(16);
                profileBox = new Rectangle(x - chipWidth, cy - h / 2, chipWidth, h);
                supportBox = new Rectangle(profileBox.X - Ui.S(6) - h, cy - h / 2, h, h);
                x = supportBox.X - Ui.S(6);
                if (UpdateButton.Visible)
                {
                    int w = UpdateButton.PreferredWidth();
                    UpdateButton.SetBounds(x - w, cy - h / 2, w, h);
                }
                // Tabs in the middle of the bar; on a narrow window they keep clear of the logo and of
                // what sits on the right.
                var order = new[] { LauncherPage.Library, LauncherPage.Online, LauncherPage.Stats, LauncherPage.Leaderboards };
                var widths = new int[order.Length];
                int total = 0;
                for (int i = 0; i < order.Length; i++) { widths[i] = TextRenderer.MeasureText(TabLabel(order[i]), font).Width + Ui.S(24); total += widths[i]; }
                int leftLimit = BrandRight() + Ui.S(26), rightLimit = (UpdateButton.Visible ? UpdateButton.Left : supportBox.X) - Ui.S(16);
                int tx = (Width - total) / 2;
                if (tx + total > rightLimit) tx = rightLimit - total;
                if (tx < leftLimit) tx = leftLimit;
                int needed = leftLimit + total + (Width - rightLimit);
                if (needed != NeededWidth) { NeededWidth = needed; if (NeededWidthChanged != null) NeededWidthChanged(this, EventArgs.Empty); }
                tabs.Clear();
                for (int i = 0; i < order.Length; i++)
                {
                    tabs[order[i]] = new Rectangle(tx, 0, widths[i], Height);
                    tx += widths[i];
                }
            }
        }

        // How wide the bar must be for the logo, the tabs and what sits on the right, side by side.
        public int NeededWidth { get; private set; }
        public event EventHandler NeededWidthChanged;

        // The Stats page is called Players: it is where players and their numbers are.
        static string TabLabel(LauncherPage page) { return page == LauncherPage.Stats ? "Players" : page.ToString(); }

        // Right edge of the logo and version text.
        int BrandRight()
        {
            float right = Ui.F(32);
            var logo = Ui.TextLogo;
            right += logo != null ? Ui.F(20) * logo.Width / logo.Height : TextRenderer.MeasureText("CROSSCREASE", Font).Width * 1.6f;
            using (var versionFont = new Font("Segoe UI", 8.5f))
                right += Ui.F(8) + TextRenderer.MeasureText("v" + BuildInfo.Version, versionFont).Width;
            return (int)Math.Ceiling(right);
        }

        object HitAt(Point p)
        {
            foreach (var pair in tabs) if (pair.Value.Contains(p)) return pair.Key;
            if (profileBox.Contains(p)) return "profile";
            if (friendsBox.Contains(p)) return "friends";
            if (supportBox.Contains(p)) return "support";
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var now = HitAt(e.Location);
            if (!Equals(now, hot)) { Cursor = now != null ? Cursors.Hand : Cursors.Default; SetHot(now); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHot(null); }

        void SetHot(object now)
        {
            bool before = SupportHot;
            hot = now;
            Invalidate();
            if (before != SupportHot && SupportHover != null) SupportHover(this, EventArgs.Empty);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            var hit = HitAt(e.Location);
            if (hit is LauncherPage) { if (PageChosen != null) PageChosen(this, new PageEventArgs { Page = (LauncherPage)hit }); }
            else if ("profile".Equals(hit)) { if (ProfileClicked != null) ProfileClicked(this, new PointEventArgs { Screen = PointToScreen(new Point(profileBox.Left, profileBox.Bottom + Ui.S(4))) }); }
            else if ("friends".Equals(hit)) { if (FriendsClicked != null) FriendsClicked(this, EventArgs.Empty); }
            else if ("support".Equals(hit)) { if (SupportClicked != null) SupportClicked(this, EventArgs.Empty); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            g.Clear(Ui.TopBarColor);
            float x = Ui.F(32), cy = Height / 2f, right;
            var logo = Ui.TextLogo;
            if (logo != null)
            {
                float lh = Ui.F(20), lw = lh * logo.Width / logo.Height;
                g.DrawImage(logo, x, cy - lh / 2f, lw, lh);
                right = x + lw;
            }
            else
            {
                using (var font = Ui.HeavyFont(14f))
                using (var text = new SolidBrush(Ui.Text))
                {
                    var size = g.MeasureString("CROSSCREASE", font);
                    g.DrawString("CROSSCREASE", font, text, x, cy - size.Height / 2f);
                    right = x + size.Width;
                }
            }
            using (var versionFont = new Font("Segoe UI", 8.5f))
            using (var dim = new SolidBrush(Ui.Dim))
            {
                string version = "v" + BuildInfo.Version;
                var versionSize = g.MeasureString(version, versionFont);
                g.DrawString(version, versionFont, dim, right + Ui.F(8), cy - versionSize.Height / 2f + Ui.F(4));
            }

            using (var font = TabFont())
            {
                // Tabs: the chosen one in full white with a line in the theme colour under it.
                foreach (var pair in tabs)
                {
                    bool chosen = pair.Key == page, over = Equals(hot, pair.Key);
                    TextRenderer.DrawText(g, TabLabel(pair.Key), font, pair.Value, chosen || over ? Ui.Text : Ui.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    if (chosen)
                    {
                        int w = pair.Value.Width - Ui.S(24), h = Math.Max(2, Ui.S(3));
                        using (var path = Ui.Rounded(new RectangleF(pair.Value.X + Ui.S(12), Height - h, w, h + Ui.F(3)), Ui.F(1.5f)))
                        using (var brush = new SolidBrush(Ui.Mix(Ui.Theme, Color.White, 0.3f)))
                            g.FillPath(brush, path);
                    }
                }

                // The player's chip.
                bool overProfile = Equals(hot, "profile");
                using (var path = Ui.Rounded(profileBox, profileBox.Height / 2f))
                using (var brush = new SolidBrush(Color.FromArgb(overProfile ? 52 : 30, 255, 255, 255)))
                    g.FillPath(brush, path);
                if (profileName != null)
                {
                    int a = Ui.S(26);
                    var avatar = new Rectangle(profileBox.X + Ui.S(5), profileBox.Y + (profileBox.Height - a) / 2, a, a);
                    Ui.DrawAvatar(g, avatar, profileId, profileName);
                    TextRenderer.DrawText(g, profileName, font, new Rectangle(avatar.Right + Ui.S(9), profileBox.Y, profileBox.Right - avatar.Right - Ui.S(9), profileBox.Height),
                        Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                }
                else
                {
                    // The CC mark is wider than tall: the text starts after its real width.
                    int m = Ui.S(16), mw = Marks.Measure(ButtonMark.CrossCrease, m).Width;
                    Marks.Draw(g, ButtonMark.CrossCrease, new Point(profileBox.X + Ui.S(14), profileBox.Y + (profileBox.Height - m) / 2), m, 1f);
                    int tx = profileBox.X + Ui.S(14) + mw + Ui.S(9);
                    TextRenderer.DrawText(g, "Join CrossCreaseNet", font, new Rectangle(tx, profileBox.Y, profileBox.Right - tx, profileBox.Height),
                        Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }

            // Support: a grey outline heart that fills under the mouse.
            float full = SupportHot ? 1f : supportBeat;
            Color pink = Color.FromArgb(255, 120, 150);
            if (full > 0f)
                using (var path = Ui.Rounded(supportBox, supportBox.Height / 2f))
                using (var brush = new SolidBrush(Color.FromArgb((int)(46 * full), pink)))
                    g.FillPath(brush, path);
            using (var heart = new Font("Segoe MDL2 Assets", 12f))
            {
                const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
                if (full > 0f) TextRenderer.DrawText(g, "\uEB52", heart, supportBox, Ui.Mix(Ui.TopBarColor, pink, full), center);
                if (full < 1f) TextRenderer.DrawText(g, "\uEB51", heart, supportBox, Ui.Mix(Ui.Muted, pink, full), center);
            }

            // Friends: a round icon button, filled while the list is open, with a badge for requests.
            bool overFriends = Equals(hot, "friends");
            using (var path = Ui.Rounded(friendsBox, friendsBox.Height / 2f))
            using (var brush = new SolidBrush(Color.FromArgb(friendsOpen ? (overFriends ? 70 : 52) : (overFriends ? 40 : 0), 255, 255, 255)))
                g.FillPath(brush, path);
            var icon = new Rectangle(friendsBox.X, friendsBox.Y, friendsBox.Height, friendsBox.Height);
            if (friendsOnline > 0)
            {
                // A pill: the icon, a green dot and how many friends are online.
                icon.X += Ui.S(2);
                using (var path = Ui.Rounded(friendsBox, friendsBox.Height / 2f))
                using (var ring = new Pen(Color.FromArgb(friendsOpen || overFriends ? 0 : 26, 255, 255, 255), Math.Max(1f, Ui.F(1))))
                    g.DrawPath(ring, path);
                int dot = Ui.S(8), dx = icon.Right - Ui.S(6), dy = friendsBox.Y + (friendsBox.Height - dot) / 2;
                using (var green = new SolidBrush(Ui.Green)) g.FillEllipse(green, dx, dy, dot, dot);
                using (var font = CountFont())
                    TextRenderer.DrawText(g, friendsOnline.ToString(), font, new Rectangle(dx + dot + Ui.S(5), friendsBox.Y, friendsBox.Right - dx - dot - Ui.S(5), friendsBox.Height),
                        Ui.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            Ui.DrawPeople(g, Rectangle.Inflate(icon, -Ui.S(9), -Ui.S(9)), friendsOpen || overFriends || friendsOnline > 0 ? Ui.Text : Ui.Muted);
            if (requests > 0)
            {
                string count = requests > 9 ? "9+" : requests.ToString();
                using (var small = new Font("Segoe UI", 7.5f, FontStyle.Bold))
                {
                    int bw = Math.Max(Ui.S(16), TextRenderer.MeasureText(count, small).Width + Ui.S(6)), bh = Ui.S(16);
                    var badge = new Rectangle(icon.Right - bw + Ui.S(4), friendsBox.Y - Ui.S(2), bw, bh);
                    using (var path = Ui.Rounded(badge, bh / 2f))
                    using (var brush = new SolidBrush(Ui.Amber))
                    using (var ring = new Pen(Ui.TopBarColor, Ui.F(2)))
                    {
                        g.FillPath(brush, path);
                        g.DrawPath(ring, path);
                    }
                    TextRenderer.DrawText(g, count, small, badge, Color.FromArgb(20, 16, 8),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
        }
    }

    public sealed class PageEventArgs : EventArgs { public LauncherPage Page; }
    public sealed class PointEventArgs : EventArgs { public Point Screen; }

    // Raises the system timer resolution only while something is animating, so frame timers tick
    // at a steady ~120 Hz instead of the default 15.6 ms granularity.
    static class FrameClock
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
        static int users;

        public static void Acquire()
        {
            if (users++ == 0) try { timeBeginPeriod(1); } catch { }
        }

        public static void Release()
        {
            if (users > 0 && --users == 0) try { timeEndPeriod(1); } catch { }
        }

        // Exact critically damped spring step: frame-rate independent and keeps its velocity when
        // the target changes mid-flight, so interrupted animations never jump.
        public static void Spring(ref float value, ref float velocity, float target, float omega, float dt)
        {
            float y = value - target;
            float e = (float)Math.Exp(-omega * dt);
            float k = (velocity + omega * y) * dt;
            value = target + (y + k) * e;
            velocity = (velocity - omega * k) * e;
        }
    }

    // Runs animations in step with the display: one step per screen refresh, right after the
    // display shows a frame (DwmFlush), then the window paints. A WinForms timer fires at most every
    // 10-16 ms and out of step with the screen, which shows as uneven, stuttering motion.
    static class Animator
    {
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool PeekMessage(out NativeMessage message, IntPtr window, uint first, uint last, uint remove);
        [StructLayout(LayoutKind.Sequential)]
        struct NativeMessage { public IntPtr Window; public uint Message; public IntPtr WParam; public IntPtr LParam; public uint Time; public int X, Y; }

        static readonly List<Func<bool>> steps = new List<Func<bool>>();
        static bool hooked;

        // Calls step once a frame until it returns false.
        public static void Run(Func<bool> step)
        {
            if (!steps.Contains(step)) steps.Add(step);
            if (hooked) return;
            hooked = true;
            FrameClock.Acquire();
            Application.Idle += OnIdle;
        }

        public static void Stop(Func<bool> step) { steps.Remove(step); }

        static void OnIdle(object sender, EventArgs e)
        {
            NativeMessage message;
            while (steps.Count > 0)
            {
                // Wait for the display's next frame; without the desktop compositor, about 8 ms.
                try { if (DwmFlush() != 0) System.Threading.Thread.Sleep(8); }
                catch { System.Threading.Thread.Sleep(8); }
                foreach (var step in steps.ToArray())
                {
                    bool more;
                    try { more = step(); } catch { more = false; }
                    if (!more) steps.Remove(step);
                }
                // Paint (and handle input) before the next frame.
                if (PeekMessage(out message, IntPtr.Zero, 0, 0, 0)) return;
            }
            Application.Idle -= OnIdle;
            hooked = false;
            FrameClock.Release();
        }
    }

    sealed class LibraryView : Control
    {
        const float LiftScale = 0.06f;
        const float HoverOmega = 19f;   // settles in ~0.2 s
        const float ScrollOmega = 22f;

        readonly List<LibraryItem> items = new List<LibraryItem>();
        Func<bool> frameStep;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long lastTicks;
        bool animating;
        float[] lift = new float[0], liftVelocity = new float[0];
        Bitmap[] restCards = new Bitmap[0], liftedCards = new Bitmap[0];
        Bitmap glowMask;
        int selected = -1, hover = -1, scroll;
        float scrollPos, scrollTarget, scrollVelocity;
        bool draggingThumb, thumbHover;
        int dragOriginY, dragOriginScroll;

        public Func<LibraryItem, int, int, Bitmap> PosterProvider;
        // A partner logo drawn on a band at the foot of the cover (profile "credits": { "logo": ... }).
        public Func<LibraryItem, Image> BadgeProvider;
        public Func<LibraryItem, Color> CaptionColorProvider;
        public event EventHandler SelectionChanged;
        public event EventHandler<ItemEventArgs> ItemActivated;
        public event EventHandler<ItemEventArgs> ItemMenuRequested;
        // The small settings button on a hovered cover: opens that game's Game settings.
        public event EventHandler<ItemEventArgs> ItemSettingsRequested;
        bool gearHover;

        public LibraryView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Ui.Background;
            frameStep = delegate { StepAnimation(); return animating; };
        }

        // The selected game's spotlight sits at the top of the library and scrolls with the covers
        // (one page, one scrollbar). It is a child control placed at -scroll.
        Control topPanel;
        int topHeight;
        public Action<Rectangle, int> TopThumb; // shows the scrollbar thumb where the spotlight covers it
        public Control TopPanel
        {
            set
            {
                topPanel = value;
                topHeight = value.Height;
                Controls.Add(value);
                value.SizeChanged += delegate
                {
                    if (topPanel.Height == topHeight) return;
                    topHeight = topPanel.Height;
                    Layout(Width, true);
                    JumpScroll(scrollTarget);
                    Invalidate();
                };
                PlaceTop();
            }
        }
        int Lead { get { return topPanel != null ? topHeight : 0; } }

        // From the top panel's bottom to below the first row of covers: what must stay in view under it.
        public int FirstRowSpan { get { return HeaderHeight + (shelvesShown ? ShelfHeadHeight : 0) + CardHeight + Ui.S(14); } }
        bool shelvesShown;

        void PlaceTop()
        {
            if (topPanel == null) return;
            if (topPanel.Width != Width) topPanel.Width = Width;
            if (topPanel.Location != new Point(0, -scroll)) topPanel.Location = new Point(0, -scroll);
        }

        public int CardWidth { get { return Ui.S(172); } }
        public int PosterHeight { get { return CardWidth * 3 / 2; } }
        int CaptionHeight { get { return Ui.S(42); } }
        int CardHeight { get { return PosterHeight + CaptionHeight; } }
        int GapX { get { return Ui.S(20); } }
        int GapY { get { return Ui.S(22); } }
        int PadX { get { return Ui.S(32); } }
        int HeaderHeight { get { return Ui.S(60); } }
        int ShelfHeadHeight { get { return Ui.S(36); } }
        int GlowMargin { get { return Ui.S(36); } }
        int Columns { get { return Math.Max(1, (Width - PadX * 2 + GapX) / (CardWidth + GapX)); } }
        int ContentHeight { get { return contentHeight; } }
        // Width that shows the given number of covers in one row.
        public int WidthFor(int columns) { columns = Math.Max(1, columns); return PadX * 2 + columns * CardWidth + (columns - 1) * GapX; }
        // Height that shows the given number of covers without scrolling, at the given width.
        public int HeightFor(int count, int width) { return Layout(width, false); }

        // ----- Shelves: games ready to play, then games to set up; a filter shows one group -------

        sealed class Shelf { public string Title; public int Count, Y; }
        static readonly string[] FilterKeys = { "all", "ready", "setup" };
        string filter = "all";
        Point[] slots = new Point[0];      // each cover's place, in content coordinates
        bool[] shown = new bool[0];
        readonly List<int> order = new List<int>(); // covers in the order they are shown
        readonly List<Shelf> shelves = new List<Shelf>();
        Rectangle[] chipRects = new Rectangle[0];   // content coordinates
        int contentHeight, chipHover = -1;

        static bool IsReady(LibraryItem item) { return item.State == GameState.Ready; }

        int FilterCount(string key)
        {
            int n = 0;
            foreach (var item in items) if (key == "all" || (key == "ready") == IsReady(item)) n++;
            return n;
        }

        static string FilterLabel(string key) { return key == "ready" ? "Ready to play" : key == "setup" ? "Needs setup" : "All"; }

        // Places every cover for the given width; returns the content height. apply = false only measures.
        int Layout(int width, bool apply)
        {
            int columns = Math.Max(1, (width - PadX * 2 + GapX) / (CardWidth + GapX));
            var newSlots = new Point[items.Count];
            var newShown = new bool[items.Count];
            var newOrder = new List<int>();
            var newShelves = new List<Shelf>();
            var ready = new List<int>();
            var setup = new List<int>();
            for (int i = 0; i < items.Count; i++) (IsReady(items[i]) ? ready : setup).Add(i);
            var groups = new List<KeyValuePair<Shelf, List<int>>>();
            if (filter == "all" && ready.Count > 0 && setup.Count > 0)
            {
                groups.Add(new KeyValuePair<Shelf, List<int>>(new Shelf { Title = "Ready to play", Count = ready.Count }, ready));
                groups.Add(new KeyValuePair<Shelf, List<int>>(new Shelf { Title = "Set up to play", Count = setup.Count }, setup));
            }
            else
            {
                var all = new List<int>();
                for (int i = 0; i < items.Count; i++) if (filter == "all" || (filter == "ready") == IsReady(items[i])) all.Add(i);
                groups.Add(new KeyValuePair<Shelf, List<int>>(null, all));
            }
            int y = Lead + HeaderHeight;
            if (apply) shelvesShown = groups.Count > 0 && groups[0].Key != null;
            foreach (var group in groups)
            {
                if (group.Key != null) { group.Key.Y = y; newShelves.Add(group.Key); y += ShelfHeadHeight; }
                for (int k = 0; k < group.Value.Count; k++)
                {
                    int index = group.Value[k];
                    newSlots[index] = new Point(PadX + (k % columns) * (CardWidth + GapX), y + (k / columns) * (CardHeight + GapY));
                    newShown[index] = true;
                    newOrder.Add(index);
                }
                int rows = (group.Value.Count + columns - 1) / columns;
                y += rows * (CardHeight + GapY) + (group.Key != null ? Ui.S(10) : 0);
            }
            int height = y + Ui.S(8);
            if (apply)
            {
                slots = newSlots; shown = newShown; contentHeight = height;
                order.Clear(); order.AddRange(newOrder);
                shelves.Clear(); shelves.AddRange(newShelves);
            }
            return height;
        }

        void SetFilter(string key)
        {
            if (key == filter) return;
            filter = key;
            hover = -1;
            Layout(Width, true);
            JumpScroll(0);
            if (selected >= 0 && selected < shown.Length && !shown[selected] && order.Count > 0) Select(order[0]);
            Invalidate();
        }
        int MaxScroll { get { return Math.Max(0, ContentHeight - Height); } }

        public LibraryItem SelectedItem { get { return selected >= 0 && selected < items.Count ? items[selected] : null; } }

        public void SetItems(IList<LibraryItem> source, int selectIndex)
        {
            DisposeCards();
            items.Clear();
            items.AddRange(source);
            lift = new float[items.Count];
            liftVelocity = new float[items.Count];
            restCards = new Bitmap[items.Count];
            liftedCards = new Bitmap[items.Count];
            hover = -1;
            selected = items.Count == 0 ? -1 : Math.Max(0, Math.Min(selectIndex, items.Count - 1));
            if (FilterCount(filter) == 0 || !ShowFilter) filter = "all";
            Layout(Width, true);
            JumpScroll(scrollTarget);
            // With the spotlight on top, the page opens at the top: the spotlight shows the selected game.
            if (selected >= 0 && topPanel == null) EnsureVisible(selected, false);
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        // reveal: scroll the card fully into view (keyboard). A click selects in place: the card is already in
        // view, and the spotlight changing height must not make the page follow the card down.
        void Select(int index, bool reveal = true)
        {
            if (index < 0 || index >= items.Count) return;
            if (index != selected)
            {
                InvalidateCard(selected);
                selected = index;
                InvalidateCard(selected);
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
            if (reveal) EnsureVisible(index, true);
        }

        int ContentTop(int index) { return index >= 0 && index < slots.Length ? slots[index].Y : HeaderHeight; }

        Rectangle CardRect(int index)
        {
            if (index < 0 || index >= slots.Length || !shown[index]) return new Rectangle(-10000, -10000, CardWidth, CardHeight);
            return new Rectangle(slots[index].X, slots[index].Y - scroll, CardWidth, CardHeight);
        }

        void InvalidateCard(int index)
        {
            if (index < 0 || index >= items.Count) return;
            var rect = CardRect(index);
            rect.Inflate(GlowMargin + Ui.S(8), GlowMargin + Ui.S(16));
            Invalidate(rect);
        }

        void EnsureVisible(int index, bool animate)
        {
            if (Height <= 0) return;
            int top = ContentTop(index), bottom = top + CardHeight, margin = Ui.S(12);
            float target = scrollTarget;
            if (order.Count > 0 && top <= ContentTop(order[0])) target = 0;
            else if (top - margin < target) target = top - margin;
            else if (bottom + margin > target + Height) target = bottom + margin - Height;
            if (animate) ScrollTo(target); else JumpScroll(target);
        }

        void ScrollTo(float value)
        {
            scrollTarget = Math.Max(0, Math.Min(value, MaxScroll));
            if (scrollTarget != scrollPos) StartAnimation();
        }

        void JumpScroll(float value)
        {
            scrollTarget = scrollPos = Math.Max(0, Math.Min(value, MaxScroll));
            scrollVelocity = 0;
            SetScrollPixels((int)Math.Round(scrollPos));
        }

        void SetScrollPixels(int value)
        {
            if (value == scroll) return;
            scroll = value;
            PlaceTop();
            Invalidate();
            if (IsHandleCreated && !draggingThumb) UpdateHover(PointToClient(MousePosition));
        }

        // Where the settings button sits on a cover, following the cover as it lifts.
        RectangleF GearRect(int index)
        {
            var rect = CardRect(index);
            float t = index < lift.Length ? lift[index] : 0f;
            float scale = 1f + LiftScale * t, w = rect.Width * scale, h = rect.Height * scale;
            float left = rect.X + (rect.Width - w) / 2f, top = rect.Y + (rect.Height - h) / 2f - Ui.F(8) * t;
            float d = Ui.F(34);
            return new RectangleF(left + w - d - Ui.F(8), top + Ui.F(8), d, d);
        }

        bool HasGear(int index) { return index >= 0 && index < items.Count && index == hover && items[index].State != GameState.Planned && ItemSettingsRequested != null; }

        int ChipAt(Point point)
        {
            for (int i = 0; i < chipRects.Length; i++)
            {
                var r = chipRects[i];
                r.Offset(0, -scroll);
                if (r.Contains(point)) return i;
            }
            return -1;
        }

        int HitTest(Point point)
        {
            foreach (int i in order)
                if (CardRect(i).Contains(point)) return i;
            return -1;
        }

        Rectangle ThumbRect()
        {
            if (MaxScroll <= 0) return Rectangle.Empty;
            int track = Height - Ui.S(16);
            int thumb = Math.Max(Ui.S(40), (int)((long)track * Height / ContentHeight));
            int y = Ui.S(8) + (int)((long)(track - thumb) * Math.Min(scroll, MaxScroll) / MaxScroll);
            return new Rectangle(Width - Ui.S(12), y, Ui.S(6), thumb);
        }

        void UpdateHover(Point point)
        {
            var thumb = ThumbRect();
            thumb.Inflate(Ui.S(4), 0);
            bool overThumb = !thumb.IsEmpty && thumb.Contains(point);
            if (overThumb != thumbHover) { thumbHover = overThumb; Invalidate(new Rectangle(Width - Ui.S(20), 0, Ui.S(20), Height)); }
            int index = overThumb || !ClientRectangle.Contains(point) ? -1 : HitTest(point);
            int chip = ChipAt(point);
            if (chip != chipHover) { chipHover = chip; Invalidate(new Rectangle(0, 0, Width, HeaderHeight)); }
            if (index != hover)
            {
                hover = index;
                StartAnimation();
            }
            Cursor = index >= 0 || chip >= 0 ? Cursors.Hand : Cursors.Default;
            bool overGear = HasGear(index) && GearRect(index).Contains(point);
            if (overGear != gearHover) { gearHover = overGear; InvalidateCard(index); }
        }

        // ----- Animation -----------------------------------------------------------------

        void StartAnimation()
        {
            if (animating) return;
            animating = true;
            lastTicks = clock.ElapsedTicks;
            Animator.Run(frameStep);
        }

        void StopAnimation()
        {
            if (!animating) return;
            animating = false;
        }

        void StepAnimation()
        {
            long now = clock.ElapsedTicks;
            float dt = Math.Min(0.05f, (float)((now - lastTicks) / (double)Stopwatch.Frequency));
            lastTicks = now;
            if (dt <= 0f) return;
            bool moving = false;

            if (scrollPos != scrollTarget || scrollVelocity != 0f)
            {
                FrameClock.Spring(ref scrollPos, ref scrollVelocity, scrollTarget, ScrollOmega, dt);
                if (Math.Abs(scrollPos - scrollTarget) < 0.5f && Math.Abs(scrollVelocity) < 8f) { scrollPos = scrollTarget; scrollVelocity = 0f; }
                else moving = true;
                SetScrollPixels((int)Math.Round(scrollPos));
            }

            for (int i = 0; i < lift.Length; i++)
            {
                float target = i == hover ? 1f : 0f;
                if (lift[i] == target && liftVelocity[i] == 0f) continue;
                InvalidateCard(i);
                FrameClock.Spring(ref lift[i], ref liftVelocity[i], target, HoverOmega, dt);
                if (Math.Abs(lift[i] - target) < 0.002f && Math.Abs(liftVelocity[i]) < 0.02f) { lift[i] = target; liftVelocity[i] = 0f; }
                else moving = true;
            }
            if (!moving) StopAnimation();
        }

        // ----- Input ---------------------------------------------------------------------

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlaceTop();
            Layout(Width, true);
            JumpScroll(scrollTarget);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                var thumb = ThumbRect();
                int travel = Math.Max(1, Height - Ui.S(16) - thumb.Height);
                JumpScroll(dragOriginScroll + (float)(e.Y - dragOriginY) * MaxScroll / travel);
                return;
            }
            UpdateHover(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (draggingThumb) return;
            UpdateHover(new Point(-1, -1));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            var thumb = ThumbRect();
            thumb.Inflate(Ui.S(4), 0);
            if (e.Button == MouseButtons.Left && !thumb.IsEmpty && thumb.Contains(e.Location))
            {
                draggingThumb = true;
                dragOriginY = e.Y;
                dragOriginScroll = scroll;
                return;
            }
            int chip = ChipAt(e.Location);
            if (chip >= 0 && e.Button == MouseButtons.Left) { SetFilter(FilterKeys[chip]); return; }
            int index = HitTest(e.Location);
            if (index < 0) return;
            Select(index, false);
            if (e.Button == MouseButtons.Left && HasGear(index) && GearRect(index).Contains(e.Location))
            {
                ItemSettingsRequested(this, new ItemEventArgs { Item = items[index] });
                return;
            }
            if (e.Button == MouseButtons.Right && ItemMenuRequested != null)
                ItemMenuRequested(this, new ItemEventArgs { Item = items[index], ScreenLocation = PointToScreen(e.Location) });
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (draggingThumb) { draggingThumb = false; Invalidate(); UpdateHover(e.Location); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            int index = HitTest(e.Location);
            if (index >= 0 && ItemActivated != null) ItemActivated(this, new ItemEventArgs { Item = items[index] });
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(scrollTarget - e.Delta * Ui.S(150) / 120f);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Enter:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (items.Count == 0) return;
            int position = order.IndexOf(selected), next = selected;
            switch (e.KeyCode)
            {
                case Keys.Left: next = position > 0 ? order[position - 1] : -1; break;
                case Keys.Right: next = position >= 0 && position + 1 < order.Count ? order[position + 1] : -1; break;
                case Keys.Up: next = Nearest(-1); break;
                case Keys.Down: next = Nearest(1); break;
                case Keys.Home: next = order.Count > 0 ? order[0] : -1; break;
                case Keys.End: next = order.Count > 0 ? order[order.Count - 1] : -1; break;
                case Keys.Enter:
                    if (SelectedItem != null && ItemActivated != null) ItemActivated(this, new ItemEventArgs { Item = SelectedItem });
                    e.Handled = true;
                    return;
                case Keys.Apps:
                    if (SelectedItem != null && ItemMenuRequested != null)
                    {
                        var rect = CardRect(selected);
                        ItemMenuRequested(this, new ItemEventArgs { Item = SelectedItem, ScreenLocation = PointToScreen(new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2)) });
                    }
                    e.Handled = true;
                    return;
                default:
                    return;
            }
            if (next >= 0 && next < items.Count) Select(next);
            e.Handled = true;
        }

        // The cover in the row above (direction -1) or below (1) closest to the selected one's column.
        int Nearest(int direction)
        {
            if (selected < 0 || selected >= slots.Length) return order.Count > 0 ? order[0] : -1;
            var from = slots[selected];
            int best = -1, bestRow = 0, bestDx = 0;
            foreach (int i in order)
            {
                int dy = (slots[i].Y - from.Y) * direction;
                if (dy <= 0) continue;
                int dx = Math.Abs(slots[i].X - from.X);
                if (best < 0 || dy < bestRow || (dy == bestRow && dx < bestDx)) { best = i; bestRow = dy; bestDx = dx; }
            }
            return best;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); InvalidateCard(selected); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); InvalidateCard(selected); }

        // ----- Painting ------------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.HighQuality(g);
            // Gamma-corrected compositing is several times slower and invisible on these dark surfaces.
            g.CompositingQuality = CompositingQuality.AssumeLinear;
            g.Clear(Ui.Background);
            // A wash of the theme colour that fades into the background. It starts where the spotlight
            // ends (the spotlight fades into the same colour) and scrolls with it.
            int washTop = Lead > 0 ? Lead - scroll : 0;
            int washHeight = Math.Max(1, Math.Min(Height, Math.Max(Ui.S(460), Height * 3 / 4)));
            if (washTop > 0)
                using (var top = new SolidBrush(Ui.LibraryTop)) g.FillRectangle(top, 0, 0, Width, washTop);
            if (washTop + washHeight > 0)
                using (var wash = new LinearGradientBrush(new Rectangle(0, washTop - 1, Math.Max(1, Width), washHeight + 2), Ui.LibraryTop, Ui.Background, 90f))
                {
                    var blend = new Blend(3);
                    blend.Factors = new[] { 0f, 0.55f, 1f };
                    blend.Positions = new[] { 0f, 0.4f, 1f };
                    wash.Blend = blend;
                    g.FillRectangle(wash, 0, washTop, Width, washHeight);
                }

            if (items.Count == 0)
            {
                using (var metaFont = new Font("Segoe UI", 10f))
                using (var muted = new SolidBrush(Ui.Muted))
                using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("No game profiles found.\nUse Import profile to add one.", metaFont, muted, ClientRectangle, center);
                return;
            }
            DrawHeader(g);
            DrawShelves(g);

            var lifted = new List<int>();
            foreach (int i in order)
            {
                if (lift[i] > 0.0005f) lifted.Add(i);
                else DrawCard(g, i, 0f, e.ClipRectangle);
            }
            lifted.Sort(delegate(int a, int b) { return lift[a].CompareTo(lift[b]); });
            foreach (int i in lifted) DrawCard(g, i, lift[i], e.ClipRectangle);

            var thumb = ThumbRect();
            if (!thumb.IsEmpty)
                using (var path = Ui.Rounded(thumb, thumb.Width / 2f))
                using (var brush = new SolidBrush(Color.FromArgb(thumbHover || draggingThumb ? 110 : 50, 255, 255, 255)))
                    g.FillPath(brush, path);
            // The spotlight is a child control on top: it draws the part of the thumb it covers.
            if (TopThumb != null)
            {
                var onTop = thumb;
                if (!onTop.IsEmpty) onTop.Offset(0, scroll);
                TopThumb(onTop, thumbHover || draggingThumb ? 110 : 50);
            }
        }

        // "Library" and the filter: All, Ready to play, Needs setup, each with its count.
        // The filter only helps in a larger library; a few games are all in view anyway.
        bool ShowFilter { get { return items.Count > 6; } }

        void DrawHeader(Graphics g)
        {
            int top = Lead + Ui.S(14) - scroll;
            if (top < -HeaderHeight) return;
            using (var titleFont = new Font("Segoe UI", 15f, FontStyle.Bold))
            using (var chipFont = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold))
            using (var countFont = new Font("Segoe UI", 9f))
            {
                var titleSize = g.MeasureString("Library", titleFont);
                using (var text = new SolidBrush(Ui.Text))
                    g.DrawString("Library", titleFont, text, PadX - Ui.S(3), top);
                if (!ShowFilter) { chipRects = new Rectangle[0]; return; }
                int h = Ui.S(32), x = PadX + (int)titleSize.Width + Ui.S(16), y = top + ((int)titleSize.Height - h) / 2 + Ui.S(1);
                var rects = new Rectangle[FilterKeys.Length];
                int[] widths = new int[FilterKeys.Length];
                int total = Ui.S(4);
                for (int i = 0; i < FilterKeys.Length; i++)
                {
                    widths[i] = (int)Math.Ceiling(g.MeasureString(FilterLabel(FilterKeys[i]), chipFont).Width + g.MeasureString(FilterCount(FilterKeys[i]).ToString(), countFont).Width) + Ui.S(29);
                    total += widths[i];
                }
                var group = new Rectangle(x, y, total + Ui.S(4), h);
                using (var path = Ui.Rounded(group, h / 2f))
                {
                    using (var fill = new SolidBrush(Color.FromArgb(12, 255, 255, 255))) g.FillPath(fill, path);
                    using (var pen = new Pen(Color.FromArgb(22, 255, 255, 255), Math.Max(1f, Ui.Scale))) g.DrawPath(pen, path);
                }
                int cx = x + Ui.S(4);
                for (int i = 0; i < FilterKeys.Length; i++)
                {
                    var r = new Rectangle(cx, y + Ui.S(3), widths[i], h - Ui.S(6));
                    rects[i] = new Rectangle(r.X, r.Y + scroll, r.Width, r.Height);
                    bool on = FilterKeys[i] == filter;
                    if (on || i == chipHover)
                        using (var path = Ui.Rounded(r, r.Height / 2f))
                        using (var fill = new SolidBrush(on ? Color.FromArgb(44, 255, 255, 255) : Color.FromArgb(18, 255, 255, 255))) g.FillPath(fill, path);
                    string label = FilterLabel(FilterKeys[i]);
                    var labelSize = g.MeasureString(label, chipFont);
                    int tx = r.X + Ui.S(12), ty = r.Y + (r.Height - (int)labelSize.Height) / 2;
                    using (var brush = new SolidBrush(on ? Ui.Text : Ui.Muted)) g.DrawString(label, chipFont, brush, tx, ty);
                    var countSize = g.MeasureString(FilterCount(FilterKeys[i]).ToString(), countFont);
                    using (var brush = new SolidBrush(on ? Ui.Muted : Ui.Dim))
                        g.DrawString(FilterCount(FilterKeys[i]).ToString(), countFont, brush, tx + (int)labelSize.Width + Ui.S(3), r.Y + (r.Height - (int)countSize.Height) / 2);
                    cx += widths[i];
                }
                chipRects = rects;
            }
        }

        void DrawShelves(Graphics g)
        {
            if (shelves.Count == 0) return;
            using (var titleFont = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold))
            using (var countFont = new Font("Segoe UI", 10f))
            using (var text = new SolidBrush(Ui.Text))
            using (var dim = new SolidBrush(Ui.Dim))
            {
                foreach (var shelf in shelves)
                {
                    int y = shelf.Y - scroll;
                    if (y > Height || y + ShelfHeadHeight < 0) continue;
                    g.DrawString(shelf.Title, titleFont, text, PadX - Ui.S(2), y);
                    var size = g.MeasureString(shelf.Title, titleFont);
                    g.DrawString(shelf.Count.ToString(), countFont, dim, PadX + (int)size.Width, y + Ui.S(2));
                }
            }
        }

        void DrawCard(Graphics g, int index, float t, Rectangle clip)
        {
            var rect = CardRect(index);
            int margin = GlowMargin + Ui.S(16);
            if (rect.Bottom + margin < clip.Top || rect.Top - margin > clip.Bottom ||
                rect.Right + margin < clip.Left || rect.Left - margin > clip.Right) return;
            var item = items[index];
            bool isSelected = index == selected;

            // Lifted cards scale and rise with sub-pixel precision; resting cards are blitted 1:1.
            float scale = 1f + LiftScale * t;
            float w = rect.Width * scale, h = rect.Height * scale;
            var card = t > 0f
                ? new RectangleF(rect.X + (rect.Width - w) / 2f, rect.Y + (rect.Height - h) / 2f - Ui.F(8) * t, w, h)
                : new RectangleF(rect.X, rect.Y, rect.Width, rect.Height);
            float radius = Ui.F(12) * scale;

            if (t > 0f)
            {
                DrawGlow(g, index, card, t);
                var bitmap = CardBitmap(index, true);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(bitmap, card, new RectangleF(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            }
            else
            {
                var bitmap = CardBitmap(index, false);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(bitmap, new Rectangle(rect.X, rect.Y, bitmap.Width, bitmap.Height), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            }

            using (var path = Ui.Rounded(card, radius))
            using (var border = new Pen(Color.FromArgb((int)(26 + 64 * t), Ui.Mix(Color.White, item.Accent, 0.45f * t)), Math.Max(1f, Ui.Scale)))
                g.DrawPath(border, path);

            if (HasGear(index) && t > 0.05f)
            {
                // Fades in with the lift; a gear glyph from Windows' own icon font.
                var gear = GearRect(index);
                int alpha = (int)(255 * Math.Min(1f, t * 1.6f));
                using (var fill = new SolidBrush(Color.FromArgb(alpha * (gearHover ? 235 : 190) / 255, gearHover ? Color.FromArgb(46, 52, 63) : Color.FromArgb(14, 16, 21))))
                    g.FillEllipse(fill, gear);
                using (var ring = new Pen(Color.FromArgb(alpha * 90 / 255, 255, 255, 255), Math.Max(1f, Ui.Scale)))
                    g.DrawEllipse(ring, gear);
                using (var icon = new Font("Segoe MDL2 Assets", 11f))
                    TextRenderer.DrawText(g, "\uE713", icon, Rectangle.Round(gear), Color.FromArgb(alpha, Ui.Text),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            if (isSelected)
            {
                var ring = card;
                float inset = Ui.F(4);
                ring.Inflate(inset, inset);
                Color ringColor = Ui.Mix(item.Accent, Color.White, 0.15f);
                if (!Focused) ringColor = Color.FromArgb(190, ringColor);
                using (var path = Ui.Rounded(ring, radius + inset))
                using (var pen = new Pen(ringColor, Ui.F(2.5f)))
                    g.DrawPath(pen, path);
            }
        }

        // Drop shadow plus a glow in the cover's colour. Colour-matrix blending is far too slow to run
        // every frame, so each hovered card's glow is baked once at GlowSteps opacities and then blitted.
        const int GlowSteps = 12;
        sealed class GlowSet { public int Index; public Bitmap[] Levels; public int DropOffset; }
        readonly List<GlowSet> glowSets = new List<GlowSet>();

        void DrawGlow(Graphics g, int index, RectangleF card, float t)
        {
            int level = (int)Math.Round(Math.Min(1f, t) * GlowSteps);
            if (level <= 0) return;
            var set = GlowFor(index);
            var bitmap = set.Levels[level - 1];
            float cx = card.X + card.Width / 2f, cy = card.Y + card.Height / 2f;
            int x = (int)Math.Round(cx - bitmap.Width / 2f), y = (int)Math.Round(cy - (bitmap.Height - set.DropOffset) / 2f);
            var previous = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(bitmap, new Rectangle(x, y, bitmap.Width, bitmap.Height), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
            g.InterpolationMode = previous;
        }

        GlowSet GlowFor(int index)
        {
            for (int i = 0; i < glowSets.Count; i++)
                if (glowSets[i].Index == index)
                {
                    var found = glowSets[i];
                    glowSets.RemoveAt(i);
                    glowSets.Insert(0, found);
                    return found;
                }
            var set = BuildGlow(index);
            glowSets.Insert(0, set);
            while (glowSets.Count > 3)
            {
                foreach (var bitmap in glowSets[glowSets.Count - 1].Levels) bitmap.Dispose();
                glowSets.RemoveAt(glowSets.Count - 1);
            }
            return set;
        }

        GlowSet BuildGlow(int index)
        {
            float s = 1f + LiftScale, m = GlowMargin * s;
            float w = CardWidth * s + m * 2f, h = CardHeight * s + m * 2f;
            int drop = Ui.S(12);
            int bw = (int)Math.Ceiling(w), bh = (int)Math.Ceiling(h) + drop;
            var levels = new Bitmap[GlowSteps];
            using (var full = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(full))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    TintMask(g, new RectangleF(0, drop, w, h), Color.Black, 0.75f);
                    TintMask(g, new RectangleF(0, 0, w, h), Ui.Mix(items[index].Accent, Color.White, 0.15f), 0.9f);
                }
                var area = new Rectangle(0, 0, bw, bh);
                var data = full.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                var source = new byte[data.Stride * bh];
                Marshal.Copy(data.Scan0, source, 0, source.Length);
                int stride = data.Stride;
                full.UnlockBits(data);
                var scaled = new byte[source.Length];
                for (int level = 1; level <= GlowSteps; level++)
                {
                    // Premultiplied pixels fade correctly by scaling every channel.
                    int factor = level * 256 / GlowSteps;
                    for (int i = 0; i < source.Length; i++) scaled[i] = (byte)((source[i] * factor) >> 8);
                    var bitmap = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                    var target = bitmap.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                    if (target.Stride == stride) Marshal.Copy(scaled, 0, target.Scan0, scaled.Length);
                    bitmap.UnlockBits(target);
                    levels[level - 1] = bitmap;
                }
            }
            return new GlowSet { Index = index, Levels = levels, DropOffset = drop };
        }

        void TintMask(Graphics g, RectangleF dest, Color color, float opacity)
        {
            var mask = GlowMask();
            var matrix = new ColorMatrix(new[] {
                new[] { 0f, 0f, 0f, 0f, 0f },
                new[] { 0f, 0f, 0f, 0f, 0f },
                new[] { 0f, 0f, 0f, 0f, 0f },
                new[] { 0f, 0f, 0f, Math.Min(1f, opacity), 0f },
                new[] { color.R / 255f, color.G / 255f, color.B / 255f, 0f, 1f }
            });
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(matrix);
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                g.InterpolationMode = InterpolationMode.Bilinear;
                var corners = new[] { dest.Location, new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom) };
                g.DrawImage(mask, corners, new RectangleF(0, 0, mask.Width, mask.Height), GraphicsUnit.Pixel, attributes);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            }
        }

        Bitmap GlowMask()
        {
            if (glowMask != null) return glowMask;
            int m = GlowMargin, w = CardWidth + m * 2, h = CardHeight + m * 2;
            const int factor = 10;
            using (var small = new Bitmap(Math.Max(1, w / factor), Math.Max(1, h / factor), PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(small))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float s = 1f / factor;
                    var body = new RectangleF((m - Ui.F(4)) * s, (m - Ui.F(4)) * s, (CardWidth + Ui.F(8)) * s, (CardHeight + Ui.F(8)) * s);
                    using (var path = Ui.Rounded(body, Ui.F(14) * s))
                    using (var brush = new SolidBrush(Color.White))
                        g.FillPath(brush, path);
                }
                glowMask = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(glowMask))
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(small, new Rectangle(0, 0, w, h), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, attributes);
                }
            }
            return glowMask;
        }

        Bitmap CardBitmap(int index, bool lifted)
        {
            var cache = lifted ? liftedCards : restCards;
            if (cache[index] == null) cache[index] = RenderCard(items[index], lifted ? 1f + LiftScale : 1f);
            return cache[index];
        }

        // Poster, fade and caption composited once per card at the exact size it will be shown.
        Bitmap RenderCard(LibraryItem item, float scale)
        {
            int w = (int)Math.Round(CardWidth * scale), h = (int)Math.Round(CardHeight * scale);
            int posterH = (int)Math.Round(PosterHeight * scale);
            var bitmap = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                Ui.HighQuality(g);
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                var bounds = new RectangleF(0, 0, w, h);
                Color caption = CaptionColorProvider != null ? CaptionColorProvider(item) : Ui.GreyCaption;
                using (var path = Ui.Rounded(bounds, Ui.F(12) * scale))
                {
                    using (var brush = new SolidBrush(caption)) g.FillPath(brush, path);
                    var poster = PosterProvider != null ? PosterProvider(item, w, posterH) : null;
                    if (poster != null)
                        using (var texture = new TextureBrush(poster, WrapMode.Clamp))
                        {
                            texture.ScaleTransform(w / (float)poster.Width, posterH / (float)poster.Height);
                            g.FillPath(texture, path);
                        }
                }

                var badge = BadgeProvider != null ? BadgeProvider(item) : null;
                if (badge != null && badge.Width > 0 && badge.Height > 0)
                {
                    // Wide logos fill the card's width; tall (stacked) badges are capped at about a third of the poster.
                    float bw = w * 0.86f, bh = bw * badge.Height / badge.Width;
                    if (bh > posterH * 0.34f) { bh = posterH * 0.34f; bw = bh * badge.Width / badge.Height; }
                    float pad = Ui.F(10) * scale, band = bh + pad * 2f, fade = Ui.F(28) * scale;
                    float top = posterH - band;
                    using (var shade = new LinearGradientBrush(new RectangleF(0, top - fade, w, fade + 1),
                        Color.FromArgb(0, 8, 10, 14), Color.FromArgb(225, 8, 10, 14), 90f))
                        g.FillRectangle(shade, 0, top - fade, w, fade);
                    using (var solid = new SolidBrush(Color.FromArgb(225, 8, 10, 14)))
                        g.FillRectangle(solid, 0, top, w, band);
                    // The partnership stays in colour; a cover that is not set up yet shows it slightly dimmed.
                    float alpha = item.State == GameState.Ready ? 1f : 0.72f;
                    var matrix = new ColorMatrix { Matrix33 = alpha };
                    using (var attributes = new ImageAttributes())
                    {
                        attributes.SetColorMatrix(matrix);
                        g.DrawImage(badge, Rectangle.Round(new RectangleF((w - bw) / 2f, top + pad, bw, bh)),
                            0, 0, badge.Width, badge.Height, GraphicsUnit.Pixel, attributes);
                    }
                }

                var captionRect = new RectangleF(0, posterH, w, h - posterH);
                string label = Ui.StateCaption(item);
                using (var font = new Font("Segoe UI", 9.5f * 96f / 72f * Ui.Scale * scale, GraphicsUnit.Pixel))
                using (var textBrush = new SolidBrush(item.State == GameState.Ready ? Ui.Muted : Ui.Dim))
                using (var dotBrush = new SolidBrush(Ui.StateColor(item)))
                {
                    var size = g.MeasureString(label, font);
                    float dot = Ui.F(7) * scale, gap = Ui.F(7) * scale;
                    float x = captionRect.X + (captionRect.Width - (dot + gap + size.Width)) / 2f;
                    float cy = captionRect.Y + captionRect.Height / 2f - Ui.F(2) * scale;
                    g.FillEllipse(dotBrush, x, cy - dot / 2f, dot, dot);
                    g.DrawString(label, font, textBrush, x + dot + gap, cy - size.Height / 2f);
                }
            }
            return bitmap;
        }

        void DisposeCards()
        {
            foreach (var cache in new[] { restCards, liftedCards })
                for (int i = 0; i < cache.Length; i++)
                    if (cache[i] != null) { cache[i].Dispose(); cache[i] = null; }
            foreach (var set in glowSets)
                foreach (var bitmap in set.Levels) bitmap.Dispose();
            glowSets.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopAnimation();
                Animator.Stop(frameStep);
                DisposeCards();
                if (glowMask != null) glowMask.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    sealed class DarkMenuColors : ProfessionalColorTable
    {
        static readonly Color Back = Color.FromArgb(28, 31, 38);
        static readonly Color Highlight = Color.FromArgb(50, 55, 66);
        static readonly Color Border = Color.FromArgb(56, 62, 74);
        public override Color ToolStripDropDownBackground { get { return Back; } }
        public override Color MenuBorder { get { return Border; } }
        public override Color MenuItemBorder { get { return Highlight; } }
        public override Color MenuItemSelected { get { return Highlight; } }
        public override Color MenuItemSelectedGradientBegin { get { return Highlight; } }
        public override Color MenuItemSelectedGradientEnd { get { return Highlight; } }
        public override Color ImageMarginGradientBegin { get { return Back; } }
        public override Color ImageMarginGradientMiddle { get { return Back; } }
        public override Color ImageMarginGradientEnd { get { return Back; } }
        public override Color SeparatorDark { get { return Border; } }
        public override Color SeparatorLight { get { return Back; } }
    }

    public sealed partial class MainForm : Form
    {
        static readonly string[] CoverExtensions = { ".png", ".jpg", ".jpeg", ".bmp" };

        readonly string baseDirectory;
        readonly string profilesDirectory;
        readonly string dataDirectory;
        readonly string locationsFile;
        readonly string coversDirectory;
        readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        readonly List<LibraryItem> items = new List<LibraryItem>();
        readonly Dictionary<string, Bitmap> posterCache = new Dictionary<string, Bitmap>();
        readonly Dictionary<string, Image> customCovers = new Dictionary<string, Image>();
        Dictionary<string, string> profileLocations = new Dictionary<string, string>();

        TopBar topBar;
        HeroPanel hero;
        LibraryView library;
        ContextMenuStrip menu;
        // Set when started from a game shortcut ("--play <id>"): play that game and close again.
        readonly string shortcutGame;

        // CROSSCREASE_DATA_DIRECTORY is for automated tests and portable developer setups only.
        static string DataDirectory()
        {
            string over = Environment.GetEnvironmentVariable("CROSSCREASE_DATA_DIRECTORY");
            return !string.IsNullOrWhiteSpace(over) ? Path.GetFullPath(over)
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrossCrease");
        }

        public MainForm() : this(null) { }

        public MainForm(string shortcutGame)
        {
            this.shortcutGame = string.IsNullOrWhiteSpace(shortcutGame) ? null : shortcutGame.Trim();
            baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            profilesDirectory = Path.Combine(baseDirectory, "profiles");
            dataDirectory = DataDirectory();
            locationsFile = Path.Combine(dataDirectory, "locations.json");
            coversDirectory = Path.Combine(dataDirectory, "covers");
            packages = new PackageStore(dataDirectory);
            LoadLocations();
            LoadFeedOverrides();
            CleanUpPreviousLauncher();

            Text = "CrossCrease";
            AutoScaleMode = AutoScaleMode.None;
            var workArea = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Ui.S(1240), workArea.Width * 9 / 10), Math.Min(Ui.S(820), workArea.Height * 9 / 10));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Ui.Background;
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            KeyPreview = true;
            if (Ui.AppIcon != null) Icon = Ui.AppIcon;
            else try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            themeStep = delegate { return StepTheme(); };
            BuildInterface();
            LoadProfiles(this.shortcutGame);
            FitWindowToLibrary(workArea);
            StartWebLibrary();
            // Stay out of sight while a shortcut starts its game; the window appears if it cannot.
            if (this.shortcutGame != null && ItemById(this.shortcutGame) != null && ItemById(this.shortcutGame).State == GameState.Ready) Opacity = 0;
        }

        // Opens only as large as the library needs: a few games get a compact window, a long
        // library the usual large one. The player can still resize it.
        void FitWindowToLibrary(Rectangle workArea)
        {
            int count = Math.Max(1, items.Count);
            int width = Math.Max(Ui.S(1100), Math.Min(Ui.S(1240), library.WidthFor(count)));
            if (friends.Visible) width += friends.OpenWidth;
            int height = topBar.Height + library.HeightFor(count, width) + Ui.S(12); // the spotlight is part of the library
            height = Math.Max(Ui.S(500), Math.Min(Ui.S(820), height));
            ClientSize = new Size(Math.Min(width, workArea.Width * 9 / 10), Math.Min(height, workArea.Height * 9 / 10));
            UpdateMinimumSize();
        }

        // The window may not get so narrow that the spotlight's buttons or the top bar's tabs are cut
        // off: its smallest width follows what they need (with the friends list beside the library when
        // it is open), but never more than the screen.
        void UpdateMinimumSize()
        {
            if (hero == null || topBar == null) return;
            var workArea = Screen.FromControl(this).WorkingArea;
            int client = Math.Max(Ui.S(760), Math.Max(topBar.NeededWidth, hero.NeededWidth + (friends != null && friends.Visible ? friends.OpenWidth : 0)));
            int frame = Width - ClientSize.Width, caption = Height - ClientSize.Height;
            var size = new Size(Math.Min(client + frame, workArea.Width), Math.Min(Ui.S(480) + caption, workArea.Height));
            if (size == MinimumSize) return;
            MinimumSize = size; // a smaller window grows to it, to the right
            if (WindowState == FormWindowState.Normal && Right > workArea.Right) Left = Math.Max(workArea.Left, workArea.Right - Width);
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
            }
            catch { }
            ApplyCaptionColor();
        }

        void ApplyCaptionColor()
        {
            if (!IsHandleCreated) return;
            try
            {
                int caption = ColorTranslator.ToWin32(Ui.TopBarColor);
                DwmSetWindowAttribute(Handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR (Windows 11)
            }
            catch { }
        }

        // ----- Theme colour --------------------------------------------------------------

        Func<bool> themeStep;
        bool themeRunning;
        readonly Stopwatch themeClock = new Stopwatch();
        Color themeFrom, themeTo;
        const double ThemeSeconds = 0.38;

        // Every game uses the colour of its full-colour cover, even when the card itself is greyed out.
        Color ThemeFor(LibraryItem item)
        {
            return item == null ? Ui.Brand : item.Accent;
        }

        void SetTheme(Color target, bool animate)
        {
            if (themeRunning) { themeRunning = false; Animator.Stop(themeStep); }
            if (!animate || !Visible)
            {
                Ui.Theme = target;
                RepaintTheme();
                return;
            }
            themeFrom = Ui.Theme;
            themeTo = target;
            themeClock.Restart();
            themeRunning = true;
            Animator.Run(themeStep);
        }

        bool StepTheme()
        {
            if (!themeRunning) return false;
            float t = (float)Math.Min(1.0, themeClock.Elapsed.TotalSeconds / ThemeSeconds);
            float eased = t < 0.5f ? 4f * t * t * t : 1f - (float)Math.Pow(-2f * t + 2f, 3) / 2f; // ease in-out
            Ui.Theme = Ui.Mix(themeFrom, themeTo, eased);
            RepaintTheme(t >= 1f);
            if (t >= 1f) themeRunning = false;
            return themeRunning;
        }

        // last: the colour has arrived; the spotlight then redraws its text too (during the change only its
        // colour wash is redrawn over its stored pictures).
        void RepaintTheme(bool last = true)
        {
            topBar.Invalidate(true);
            if (last) hero.SetContent(); else hero.ThemeChanged();
            library.Invalidate();
            if (friends != null) friends.Invalidate();
            if (onlinePage != null) { onlinePage.Invalidate(true); statsPage.Invalidate(true); leaderboardsPage.Invalidate(true); }
            ApplyCaptionColor();
        }

        // Shortly after start, makes each game's spotlight pictures ahead of time, one game every 60 ms,
        // so switching to a game for the first time is as quick as switching back.
        // Runs again whenever the library is rebuilt (the covers are made anew then).
        List<LibraryItem> prepareQueue;
        Timer prepareTimer;
        void PrepareSpotlights()
        {
            prepareQueue = new List<LibraryItem>(items);
            if (prepareTimer != null) return;
            prepareTimer = new Timer { Interval = 60 };
            prepareTimer.Tick += delegate
            {
                var queue = prepareQueue;
                if (queue == null || queue.Count == 0 || IsDisposed) { prepareTimer.Stop(); prepareTimer.Dispose(); prepareTimer = null; prepareQueue = null; return; }
                var item = queue[0];
                queue.RemoveAt(0);
                try
                {
                    var size = hero.PosterSize;
                    hero.Prepare(Poster(item, size.Width, size.Height, false), Wallpaper(item), CreditsBadge(item.Profile), CreditsLogo(item.Profile));
                }
                catch { }
            };
            prepareTimer.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SingleInstance.Listen(this, HandleSecondStart);
            library.Focus();
            PrepareSpotlights();
            // "--page online" / "stats" / "leaderboards": open on that page (for a desktop shortcut).
            var args = Environment.GetCommandLineArgs();
            for (int i = 1; i + 1 < args.Length; i++)
                if (args[i] == "--page") ShowPageNamed(args[i + 1]);
            if (shortcutGame != null)
            {
                var item = ItemById(shortcutGame);
                if (item != null && item.State == GameState.Ready)
                {
                    PlayFromShortcut(shortcutGame, delegate
                    {
                        if (!openedByPlayer) BeginInvoke(new MethodInvoker(CloseAfterLaunch));
                    }, delegate
                    {
                        ShowFromShortcut();
                        OfferCrashReports(null);
                    });
                    return;
                }
                ShowFromShortcut();
            }
            BeginSupportFirstLook();
            BeginUpdateCheck();
            BeginInvoke(new MethodInvoker(delegate { OfferCrashReports(null); }));
        }

        // Starts a game from a shortcut once the update check is in, so an available update is offered
        // first. Without an answer within a few seconds (slow or no connection) the game starts.
        void PlayFromShortcut(string game, MethodInvoker launched, MethodInvoker notLaunched)
        {
            bool started = false;
            var wait = new System.Windows.Forms.Timer { Interval = 6000 };
            MethodInvoker start = delegate
            {
                if (started) return;
                started = true;
                wait.Stop();
                wait.Dispose();
                var ready = ItemById(game);
                if (ready != null && ready.State == GameState.Ready && LaunchGame(ready, null)) launched();
                else notLaunched();
            };
            wait.Tick += delegate { start(); };
            afterFeedCheck = start;
            BeginUpdateCheck();
            wait.Start();
        }

        // Set when the launcher was started again while a shortcut's game was starting out of sight:
        // the player wants the window, so it stays.
        bool openedByPlayer;

        // The launcher was started again while this one runs (SingleInstance.cs): "open", "play <id>" or "page <name>".
        void HandleSecondStart(string request)
        {
            if (IsDisposed) return;
            string game = request.StartsWith("play ", StringComparison.Ordinal) ? request.Substring(5).Trim() : null;
            bool dialogOpen = Visible && !CanFocus;
            if (game != null && !dialogOpen && installing == null)
            {
                var item = ItemById(game);
                if (item != null && item.State == GameState.Ready)
                {
                    PlayFromShortcut(game, delegate { }, delegate { ShowFromTray(); });
                    return;
                }
                if (item != null) LoadProfiles(game); // selects it, with its next step
            }
            openedByPlayer = true;
            ShowFromTray();
            if (!dialogOpen && request.StartsWith("page ", StringComparison.Ordinal)) ShowPageNamed(request.Substring(5));
        }

        void ShowPageNamed(string page)
        {
            if (page == "online") ShowPage(LauncherPage.Online);
            else if (page == "stats") ShowPage(LauncherPage.Stats);
            else if (page == "leaderboards") ShowPage(LauncherPage.Leaderboards);
        }

        void ShowFromShortcut()
        {
            Opacity = 1;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        // Coming back to the launcher after a game closed: offer a report if it crashed.
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (Opacity > 0 && IsHandleCreated) BeginInvoke(new MethodInvoker(delegate { OfferCrashReports(null); }));
            if (friends != null && friends.Visible) friends.Wake();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            friends.SignOffLauncher(); // friends stop seeing "in the launcher" at once
            base.OnFormClosed(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.F5) { e.Handled = true; ReloadProfiles(); }
        }

        void BuildInterface()
        {
            library = new LibraryView { Dock = DockStyle.Fill, TabIndex = 0 };
            library.PosterProvider = CardPoster;
            library.BadgeProvider = delegate(LibraryItem item) { return CreditsBadge(item.Profile); };
            library.CaptionColorProvider = CaptionColor;
            library.SelectionChanged += delegate { UpdateHero(); };
            library.ItemActivated += delegate(object sender, ItemEventArgs args) { ActivateItem(args.Item); };
            library.ItemMenuRequested += delegate(object sender, ItemEventArgs args) { ShowItemMenu(args.Item, args.ScreenLocation); };

            hero = new HeroPanel { TabIndex = 1 };
            hero.PrimaryButton.Click += delegate { ActivateItem(library.SelectedItem); };
            hero.SettingsButton.Click += delegate { ShowGameSettings(library.SelectedItem); };
            library.ItemSettingsRequested += delegate(object sender, ItemEventArgs e) { ShowGameSettings(e.Item); };
            hero.FolderButton.Click += delegate { OpenGameFolder(library.SelectedItem); };
            hero.LiveClicked += delegate { OpenOnline(); };
            hero.ResultsClicked += delegate { OpenOnline(); };
            hero.NewsClicked += delegate { ShowGameSettings(library.SelectedItem, "news"); };
            library.TopPanel = hero; // scrolls with the covers
            hero.Room = () => library.Height - library.FirstRowSpan;
            int roomHeight = -1;
            library.SizeChanged += delegate { if (library.Height != roomHeight) { roomHeight = library.Height; hero.RoomChanged(); } };
            library.TopThumb = hero.SetThumb;
            hero.NeededWidthChanged += delegate { UpdateMinimumSize(); };

            topBar = new TopBar { Dock = DockStyle.Top, TabIndex = 2 };
            topBar.NeededWidthChanged += delegate { UpdateMinimumSize(); };
            topBar.UpdateButton.Click += delegate { UpdateLauncher(); };
            RefreshCrossCreaseNetButton();

            BuildFriends();
            BuildPages();

            // Docking runs from the last added: the top bar spans the window, the friends list takes
            // the right side below it, the selection bar and the library the rest.
            Controls.Add(library);
            Controls.Add(onlinePage);
            Controls.Add(statsPage);
            Controls.Add(leaderboardsPage);
            Controls.Add(friends);
            Controls.Add(topBar);
            BuildSupport();

            menu = new ContextMenuStrip {
                Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
                ShowImageMargin = false, BackColor = Color.FromArgb(28, 31, 38), ForeColor = Ui.Text,
                Font = new Font("Segoe UI", 10f)
            };
        }

        // ----- Library state -----------------------------------------------------------------

        void ReloadProfiles()
        {
            var current = library.SelectedItem;
            LoadProfiles(current == null ? null : current.Profile.id);
            BeginUpdateCheck();
        }

        void LoadProfiles(string preferredId)
        {
            Directory.CreateDirectory(profilesDirectory);
            ClearArtwork();
            items.Clear();

            var profiles = new List<GameProfile>();
            foreach (var file in Directory.GetFiles(profilesDirectory, "*.json"))
            {
                try
                {
                    var profile = serializer.Deserialize<GameProfile>(File.ReadAllText(file));
                    if (!ProfileUsable(profile)) continue;
                    // Planned ("Coming soon") titles stay in profiles\ but are left out of the
                    // library until their profile becomes supported; their id and saved data carry over.
                    if (IsPlanned(profile)) continue;
                    profile.SourceFile = file;
                    if (string.IsNullOrWhiteSpace(profile.id)) profile.id = Path.GetFileNameWithoutExtension(file);
                    profiles.Add(profile);
                }
                catch { }
            }
            profiles.Sort(delegate(GameProfile left, GameProfile right) { return NaturalCompare(left.name, right.name); });

            foreach (var profile in profiles) items.Add(BuildItem(profile));

            int index = -1;
            if (!string.IsNullOrWhiteSpace(preferredId)) index = items.FindIndex(delegate(LibraryItem item) { return item.Profile.id == preferredId; });
            if (index < 0) index = items.FindIndex(delegate(LibraryItem item) { return item.State == GameState.Ready; });
            if (index < 0) index = 0;
            library.SetItems(items, index);
            if (prepareQueue != null || IsHandleCreated) PrepareSpotlights();
            foreach (var item in items) Games.Set(item.Profile.id, item.Profile.name, item.Accent); // names and colours on Online and Stats
            RefreshShortcutIcons();
        }

        static bool IsPlanned(GameProfile profile)
        {
            return string.Equals(profile.status, "planned", StringComparison.OrdinalIgnoreCase);
        }

        static bool ProfileUsable(GameProfile profile)
        {
            if (profile == null || string.IsNullOrWhiteSpace(profile.name)) return false;
            return IsPlanned(profile) || !string.IsNullOrWhiteSpace(profile.executable) || !string.IsNullOrWhiteSpace(profile.executable_relative);
        }

        LibraryItem BuildItem(GameProfile profile)
        {
            var item = new LibraryItem { Profile = profile, Accent = CoverColor(profile) };
            if (IsPlanned(profile))
            {
                item.State = GameState.Planned;
                return item;
            }
            item.Root = ProfileRoot(profile);
            profile.HasOptionalUpdate = GameUpdate.IsOptionalRegion(profile, item.Root);
            item.Executable = ProfileExecutable(profile);
            item.GameFound = ProfileAvailable(profile);
            item.NeedsGameUpdate = GameUpdate.Required(item);
            ApplyPackageState(item);
            if (item.MissingPackages.Count > 0) item.State = GameState.NeedsDownload;
            else item.State = item.GameFound ? GameState.Ready : GameState.Missing;
            return item;
        }

        // Accent taken from the cover image when one exists, otherwise the profile's accent.
        Color CoverColor(GameProfile profile)
        {
            var cover = CustomCover(profile);
            if (cover != null)
            {
                try
                {
                    var dominant = Ui.Dominant(cover);
                    if (dominant.HasValue) return dominant.Value;
                }
                catch { }
            }
            return ProfileColor(profile);
        }

        void UpdateHero()
        {
            var item = library.SelectedItem;
            SetTheme(ThemeFor(item), true);
            hero.Item = item;
            hero.Info = SpotFor(item);
            hero.News = null;
            var primary = hero.PrimaryButton;
            primary.ShowPlayIcon = false;
            primary.Accent = Ui.Brand;
            if (item == null)
            {
                hero.Poster = null;
                hero.Art = null;
                hero.CreditsLogo = null;
                hero.Badge = null;
                hero.Detail = "";
                primary.Text = "Import profile";
                primary.Enabled = true;
                hero.SetButtons();
                hero.SetContent();
                return;
            }

            var size = hero.PosterSize;
            hero.Poster = Poster(item, size.Width, size.Height, false);
            hero.Art = Wallpaper(item);
            hero.CreditsLogo = CreditsLogo(item.Profile);
            hero.Badge = CreditsBadge(item.Profile);
            bool busy = IsInstalling(item);
            hero.Progress = busy ? installing.Fraction : -1f;
            if (busy)
            {
                primary.Text = installing.Phase;
                primary.Enabled = false;
                hero.Detail = installing.Detail;
                if (installing.CanCancel) hero.SetButtons(primary, CancelInstallButton());
                else hero.SetButtons(primary);
                hero.SetContent();
                return;
            }
            switch (item.State)
            {
                case GameState.Ready:
                    primary.Text = string.IsNullOrWhiteSpace(item.Profile.play_label) ? "Play" : item.Profile.play_label;
                    primary.ShowPlayIcon = true;
                    primary.Accent = item.Accent;
                    primary.Enabled = true;
                    // Just the version: the folder is under Game settings, Game files.
                    hero.Detail = GameVersionText(item) ?? "";
                    var notes = ReleaseNotesFor(item);
                    if (notes.Count > 0) hero.News = (item.Profile.app_install == null ? "Runtime notes " : "What's new in ") + notes[0].version;
                    var buttons = new List<FlatButton> { primary };
                    buttons.AddRange(LaunchOptionButtons(item));
                    if (UpdateRequired(item))
                    {
                        long updateSize = 0;
                        foreach (var package in item.Updates) updateSize += package.size;
                        primary.Text = WithSize("Update…", updateSize);
                        hero.Detail = UpdateSummary(item);
                    }
                    else if (item.NeedsGameUpdate)
                    {
                        var update = AvailableGameUpdate(item);
                        primary.Text = update == null ? "Update required" : WithSize("Update and play", update.size);
                        hero.Detail = update == null ? MissingGameUpdate(item) : "Installs " + update.version + " and starts the game";
                    }
                    else
                    {
                        var update = UpdateButton(item);
                        if (update != null) { buttons.Add(update); hero.Detail = UpdateSummary(item); }
                        var gameUpdate = GameUpdateButton(item);
                        if (gameUpdate != null) buttons.Add(gameUpdate);
                    }
                    var look = LookButton(item);
                    if (look != null) buttons.Add(look);
                    buttons.Add(hero.SettingsButton);
                    hero.SetButtons(buttons.ToArray());
                    break;
                case GameState.NeedsDownload:
                case GameState.Missing:
                    ShowSetupHero(item);
                    break;
                default:
                    primary.Text = "Coming soon";
                    primary.Enabled = false;
                    hero.Detail = "Planned for a future CrossCrease release.";
                    hero.SetButtons(primary);
                    break;
            }
            hero.SetContent();
        }

        void ActivateItem(LibraryItem item)
        {
            if (item == null) { ImportProfile(); return; }
            if (item.State == GameState.Ready) LaunchGame(item, null);
            else if (item.State == GameState.Missing || item.State == GameState.NeedsDownload) RunSetup(item);
        }

        void ShowItemMenu(LibraryItem item, Point screen)
        {
            menu.Items.Clear();
            if (item.State != GameState.Planned)
            {
                var settings = AddMenuItem("Game settings…", delegate { ShowGameSettings(item); });
                settings.Font = new Font(menu.Font, FontStyle.Bold);
            }
            if (item.State == GameState.Ready)
            {
                var play = AddMenuItem(item.NeedsGameUpdate ? "Update and play " + item.Profile.name : UpdateRequired(item) ? "Update " + item.Profile.name + "…"
                    : string.IsNullOrWhiteSpace(item.Profile.play_label) ? "Play " + item.Profile.name : item.Profile.play_label,
                    delegate { LaunchGame(item, null); });
                play.Font = new Font(menu.Font, FontStyle.Bold);
            }
            if (item.State != GameState.Planned)
            {
                var files = new ToolStripMenuItem(item.GameFound ? "Game files" : "Locate game") { ForeColor = Ui.Text, Padding = new Padding(4, 3, 4, 3) };
                files.DropDown.BackColor = menu.BackColor;
                ((ToolStripDropDownMenu)files.DropDown).ShowImageMargin = false;
                files.DropDownItems.AddRange(GameFilesMenuItems(item).ToArray());
                menu.Items.Add(files);
                AddMenuItem("Open game folder", delegate { OpenGameFolder(item); }).Enabled = Directory.Exists(GameFolder(item));
                AddPackageMenuItems(item);
                AddToggleMenuItems(item);
                AddChoiceMenuItems(item);
                if (HasReleaseNotes(item.Profile)) AddMenuItem(item.Profile.app_install == null ? "Runtime notes…" : "What's new…", delegate { ShowGameSettings(item, "news"); });
                AddMenuItem(ExistingShortcuts(item.Profile).Count > 0 ? "Update shortcut…" : "Create shortcut…", delegate { ShowShortcutDialog(item, false); });
                AddMenuItem("Report a problem…", delegate { ShowReportDialog(item, null, null); });
                menu.Items.Add(new ToolStripSeparator());
            }
            AddMenuItem("Choose cover image…", delegate { ChooseCover(item); });
            AddMenuItem("Reset cover image", delegate { ResetCover(item); }).Enabled = UserCoverPath(item.Profile) != null;
            menu.Show(screen);
        }

        ToolStripMenuItem AddMenuItem(string text, EventHandler handler)
        {
            var entry = new ToolStripMenuItem(text) { ForeColor = Ui.Text, Padding = new Padding(4, 3, 4, 3) };
            entry.Click += handler;
            menu.Items.Add(entry);
            return entry;
        }

        // ----- Artwork ---------------------------------------------------------------------

        Color CaptionColor(LibraryItem item)
        {
            return item.State == GameState.Ready ? Ui.Mix(item.Accent, Ui.Background, 0.84f) : Ui.GreyCaption;
        }

        Bitmap CardPoster(LibraryItem item, int width, int height)
        {
            return Poster(item, width, height, true);
        }

        Bitmap Poster(LibraryItem item, int width, int height, bool fade)
        {
            string key = item.Profile.id + "|" + width + "x" + height + "|" + item.State + "|" + fade;
            Bitmap bitmap;
            if (posterCache.TryGetValue(key, out bitmap)) return bitmap;
            Color? fadeTo = null;
            if (fade) fadeTo = CaptionColor(item);
            bitmap = CoverArt.Render(item, CustomCover(item.Profile), width, height, item.State != GameState.Ready, fadeTo);
            posterCache[key] = bitmap;
            return bitmap;
        }

        Image CustomCover(GameProfile profile)
        {
            Image image;
            if (customCovers.TryGetValue(profile.id, out image)) return image;
            image = null;
            string path = UserCoverPath(profile) ?? DownloadedCoverPath(profile) ?? ProfileCoverPath(profile);
            if (path != null)
            {
                try
                {
                    using (var stream = new MemoryStream(File.ReadAllBytes(path)))
                    using (var loaded = Image.FromStream(stream))
                        image = new Bitmap(loaded);
                }
                catch { image = null; }
            }
            customCovers[profile.id] = image;
            return image;
        }

        string UserCoverPath(GameProfile profile)
        {
            foreach (var extension in CoverExtensions)
            {
                string candidate = Path.Combine(coversDirectory, SafeFileName(profile.id) + extension);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        string ProfileCoverPath(GameProfile profile)
        {
            if (string.IsNullOrWhiteSpace(profile.cover)) return null;
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(profile.cover.Replace("{launcher}", baseDirectory.TrimEnd(Path.DirectorySeparatorChar)));
                string folder = string.IsNullOrWhiteSpace(profile.SourceFile) ? profilesDirectory : Path.GetDirectoryName(profile.SourceFile);
                string full = Path.GetFullPath(Path.IsPathRooted(expanded) ? expanded : Path.Combine(folder, expanded));
                return File.Exists(full) ? full : null;
            }
            catch { return null; }
        }

        static string SafeFileName(string value)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
            return value;
        }

        void ClearArtwork()
        {
            foreach (var bitmap in posterCache.Values) bitmap.Dispose();
            posterCache.Clear();
            foreach (var image in customCovers.Values) if (image != null) image.Dispose();
            customCovers.Clear();
        }

        void ChooseCover(LibraryItem item)
        {
            using (var dialog = new OpenFileDialog {
                Title = "Choose a cover image for " + item.Profile.name,
                Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
            })
            {
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
                try
                {
                    using (var stream = new MemoryStream(File.ReadAllBytes(dialog.FileName)))
                    using (Image.FromStream(stream)) { }
                    Directory.CreateDirectory(coversDirectory);
                    ClearArtwork();
                    RemoveUserCovers(item.Profile);
                    string extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
                    File.Copy(dialog.FileName, Path.Combine(coversDirectory, SafeFileName(item.Profile.id) + extension), true);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(DialogOwner, ex.Message, "Could not use that image", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                LoadProfiles(item.Profile.id);
            }
        }

        void ResetCover(LibraryItem item)
        {
            ClearArtwork();
            try { RemoveUserCovers(item.Profile); }
            catch (Exception ex) { MessageBox.Show(DialogOwner, ex.Message, "Could not reset cover", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            LoadProfiles(item.Profile.id);
            BeginCoverSync(false);
        }

        void RemoveUserCovers(GameProfile profile)
        {
            foreach (var extension in CoverExtensions)
            {
                string existing = Path.Combine(coversDirectory, SafeFileName(profile.id) + extension);
                if (File.Exists(existing)) File.Delete(existing);
            }
        }

        // ----- Profile resolution ----------------------------------------------------------

        // Paths may use environment variables, {launcher}, {data}, {package:<id>} and {setting:<id>}.
        // A path that refers to a package that is not installed resolves to "".
        string ResolvePath(GameProfile profile, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string expanded = ExpandTokens(profile, value);
            if (expanded == null) return "";
            try
            {
                expanded = Environment.ExpandEnvironmentVariables(expanded);
                return Path.IsPathRooted(expanded) ? Path.GetFullPath(expanded) : Path.GetFullPath(Path.Combine(baseDirectory, expanded));
            }
            catch { return ""; }
        }

        string ProfileRoot(GameProfile profile)
        {
            string saved;
            // A saved location is used only while it still matches the profile, so a profile whose layout
            // changed falls back to discovery instead of pointing at an outdated folder.
            if (profileLocations.TryGetValue(profile.id, out saved) && ProfileValidAtRoot(profile, saved)) return saved;
            if (profile.search_roots != null)
            {
                foreach (var candidateValue in profile.search_roots)
                {
                    string candidate = ResolvePath(profile, candidateValue);
                    if (ProfileValidAtRoot(profile, candidate)) return candidate;
                }
            }
            return "";
        }

        string ProfileExecutable(GameProfile profile)
        {
            if (!string.IsNullOrWhiteSpace(profile.executable_relative))
            {
                string root = ProfileRoot(profile);
                return string.IsNullOrWhiteSpace(root) ? "" : Path.GetFullPath(Path.Combine(root, profile.executable_relative));
            }
            return ResolvePath(profile, profile.executable);
        }

        string ProfileRequiredFile(GameProfile profile)
        {
            if (!string.IsNullOrWhiteSpace(profile.required_file_relative))
            {
                string root = ProfileRoot(profile);
                return string.IsNullOrWhiteSpace(root) ? "" : Path.GetFullPath(Path.Combine(root, profile.required_file_relative));
            }
            string required = ResolvePath(profile, profile.required_file);
            return string.IsNullOrWhiteSpace(required) ? ProfileExecutable(profile) : required;
        }

        bool ProfileValidAtRoot(GameProfile profile, string root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return false;
            string executable = string.IsNullOrWhiteSpace(profile.executable_relative)
                ? ResolvePath(profile, profile.executable) : Path.GetFullPath(Path.Combine(root, profile.executable_relative));
            string required = string.IsNullOrWhiteSpace(profile.required_file_relative)
                ? ResolvePath(profile, profile.required_file) : Path.GetFullPath(Path.Combine(root, profile.required_file_relative));
            if (string.IsNullOrWhiteSpace(required)) required = executable;
            return ExecutableFound(profile, executable) && File.Exists(required);
        }

        bool ProfileAvailable(GameProfile profile)
        {
            if (IsPlanned(profile)) return false;
            string executable = ProfileExecutable(profile);
            string required = ProfileRequiredFile(profile);
            return ExecutableFound(profile, executable) && File.Exists(required);
        }

        // A program that comes with a package ({package:<id>} in "executable") is checked by the package
        // step (MissingPackages), so finding the game does not depend on the package being installed.
        static bool ExecutableFound(GameProfile profile, string executable)
        {
            if (string.IsNullOrWhiteSpace(profile.executable_relative) && PackageToken.IsMatch(profile.executable ?? "")) return true;
            return File.Exists(executable);
        }

        readonly Dictionary<string, Bitmap> wallpapers = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        // The game's own wide wallpaper (profile "wallpaper_relative") from the player's installed copy, for the
        // spotlight's art; null when the game is not found or has none (then the spotlight shows only its
        // colour wash, never the cover a second time). Loaded once from a copy in memory, so the file is never
        // locked, and kept at most 1920 x 1080.
        internal Bitmap Wallpaper(LibraryItem item)
        {
            if (item == null || !item.GameFound || item.Profile.wallpaper_relative == null) return null;
            string root = ProfileRoot(item.Profile);
            if (string.IsNullOrWhiteSpace(root)) return null;
            foreach (var relative in item.Profile.wallpaper_relative)
            {
                if (string.IsNullOrWhiteSpace(relative)) continue;
                string file;
                try { file = Path.GetFullPath(Path.Combine(root, relative)); }
                catch { continue; }
                Bitmap cached;
                if (wallpapers.TryGetValue(file, out cached)) { if (cached != null) return cached; continue; }
                Bitmap result = null;
                try
                {
                    if (File.Exists(file))
                        using (var stream = new MemoryStream(File.ReadAllBytes(file)))
                        using (var image = Image.FromStream(stream))
                        {
                            float scale = Math.Min(1f, Math.Min(1920f / image.Width, 1080f / image.Height));
                            int w = Math.Max(1, (int)Math.Round(image.Width * scale)), h = Math.Max(1, (int)Math.Round(image.Height * scale));
                            result = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                            using (var g = Graphics.FromImage(result))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.DrawImage(image, new Rectangle(0, 0, w, h));
                            }
                        }
                }
                catch { if (result != null) { result.Dispose(); result = null; } }
                wallpapers[file] = result;
                if (result != null) return result;
            }
            return null;
        }

        readonly Dictionary<string, Image> creditLogos = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        // The credits logo of a profile ("credits": { "logo": ... }, relative to the profile file), or null.
        // Loaded once from a copy in memory, so the file is never locked.
        internal Image CreditsLogo(GameProfile profile)
        {
            return profile == null || profile.credits == null ? null : CreditsImage(profile, profile.credits.logo);
        }

        // The cover badge ("credits": { "badge": ... }), the credits logo when there is no badge, else "cover_badge".
        internal Image CreditsBadge(GameProfile profile)
        {
            if (profile == null) return null;
            if (profile.credits == null) return CreditsImage(profile, profile.cover_badge);
            return CreditsImage(profile, profile.credits.badge) ?? CreditsLogo(profile) ?? CreditsImage(profile, profile.cover_badge);
        }

        Image CreditsImage(GameProfile profile, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || string.IsNullOrWhiteSpace(profile.SourceFile)) return null;
            string file;
            try { file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(profile.SourceFile), Environment.ExpandEnvironmentVariables(relative))); }
            catch { return null; }
            Image image;
            if (creditLogos.TryGetValue(file, out image)) return image;
            try { image = File.Exists(file) ? Image.FromStream(new MemoryStream(File.ReadAllBytes(file))) : null; }
            catch { image = null; }
            creditLogos[file] = image;
            return image;
        }

        Color ProfileColor(GameProfile profile)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(profile.accent)) return ColorTranslator.FromHtml(profile.accent);
            }
            catch { }
            return Ui.Brand;
        }

        public static string ProfileToken(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "CC";
            var pieces = name.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = pieces.Length - 1; i >= 0; i--)
            {
                int value;
                if (int.TryParse(pieces[i], out value)) return pieces[i];
            }
            return name.Length <= 2 ? name.ToUpperInvariant() : name.Substring(0, 2).ToUpperInvariant();
        }

        internal static int NaturalCompare(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int numeric = string.CompareOrdinal(na, nb);
                    if (numeric != 0) return numeric;
                }
                else
                {
                    int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }

        string ResolveWorkingDirectory(GameProfile profile)
        {
            if (!string.IsNullOrWhiteSpace(profile.working_directory_relative))
            {
                string root = ProfileRoot(profile);
                if (!string.IsNullOrWhiteSpace(root)) return Path.GetFullPath(Path.Combine(root, profile.working_directory_relative));
            }
            string configured = ResolvePath(profile, profile.working_directory);
            if (!string.IsNullOrWhiteSpace(configured)) return configured;
            string executable = ProfileExecutable(profile);
            return string.IsNullOrWhiteSpace(executable) ? "" : Path.GetDirectoryName(executable);
        }

        string ProfileArguments(GameProfile profile, string template)
        {
            if (template == null)
                template = string.IsNullOrWhiteSpace(profile.arguments_template) ? (profile.arguments ?? "") : profile.arguments_template;
            string root = ProfileRoot(profile);
            string executable = ProfileExecutable(profile);
            return (ExpandTokens(profile, Environment.ExpandEnvironmentVariables(template)) ?? "")
                .Replace("{root}", root)
                .Replace("{required_file}", ProfileRequiredFile(profile))
                .Replace("{executable_dir}", string.IsNullOrWhiteSpace(executable) ? "" : Path.GetDirectoryName(executable));
        }

        // ----- Actions ---------------------------------------------------------------------

        bool LaunchGame(LibraryItem item, LaunchOption option)
        {
            if (item == null || item.State != GameState.Ready || installing != null) return false;
            var profile = item.Profile;
            // A crash from the last session is offered before its log is replaced by the new one.
            OfferCrashReports(item);
            if (!OfferUpdateBeforePlay(item)) return false;
            if (GameUpdate.Required(item))
            {
                if (AvailableGameUpdate(item) != null) BeginGameUpdate(item, true, option);
                else MessageBox.Show(DialogOwner, MissingGameUpdate(item), "CrossCrease game update",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (option != null ? !PrepareLaunchOption(item, option) : !EnsureSettings(item, profile.play_settings, null)) return false;
            string executable = option != null && !string.IsNullOrWhiteSpace(option.executable)
                ? ResolvePath(profile, option.executable) : ProfileExecutable(profile);
            if (!File.Exists(executable))
            {
                LoadProfiles(profile.id);
                return false;
            }
            string workingDirectory = option != null && !string.IsNullOrWhiteSpace(option.working_directory)
                ? ResolvePath(profile, option.working_directory) : ResolveWorkingDirectory(profile);
            try
            {
                if (!string.IsNullOrWhiteSpace(workingDirectory)) Directory.CreateDirectory(workingDirectory);
                var startInfo = new ProcessStartInfo(executable) {
                    Arguments = ProfileArguments(profile, option != null ? option.arguments_template : null) + ToggleArguments(item, option != null ? option.id : "play")
                        + ChoiceArguments(item, option != null ? option.id : "play"),
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false
                };
                AddSecretEnvironment(profile, startInfo);
                // Settings dialogs can stay open while the installation changes.
                if (GameUpdate.Required(item))
                {
                    LoadProfiles(profile.id);
                    return false;
                }
                var migration = GameUpdate.ForInstalledGame(item);
                if (migration != null)
                    migration.BackUpProfiles(packages.GameDirectory(profile.id), () => GameRunningFrom(profile));
                var report = PrepareHardwareReport(profile.id);
                var watch = PrepareSession(item, executable);
                using (var process = Process.Start(startInfo))
                    if (watch != null) watch.Start(process);
                if (report != null) report();
                WindowState = FormWindowState.Minimized;
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(DialogOwner, ex.Message, "Could not start " + profile.name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        void ImportProfile()
        {
            using (var dialog = new OpenFileDialog { Title = "Import a CrossCrease game profile", Filter = "JSON profile (*.json)|*.json" })
            {
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
                try
                {
                    var profile = serializer.Deserialize<GameProfile>(File.ReadAllText(dialog.FileName));
                    if (!ProfileUsable(profile))
                        throw new InvalidDataException("The profile needs a name and an executable or executable_relative field (or \"status\": \"planned\").");
                    Directory.CreateDirectory(profilesDirectory);
                    string destination = Path.Combine(profilesDirectory, Path.GetFileName(dialog.FileName));
                    if (!string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                        File.Copy(dialog.FileName, destination, true);
                    LoadProfiles(string.IsNullOrWhiteSpace(profile.id) ? Path.GetFileNameWithoutExtension(destination) : profile.id);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(DialogOwner, ex.Message, "Could not import profile", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        void OpenGameFolder(LibraryItem item)
        {
            if (item == null) return;
            string folder = GameFolder(item);
            if (Directory.Exists(folder)) Process.Start("explorer.exe", "\"" + folder + "\"");
        }

        void LoadLocations()
        {
            try
            {
                if (File.Exists(locationsFile))
                    profileLocations = serializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(locationsFile));
            }
            catch { profileLocations = new Dictionary<string, string>(); }
            if (profileLocations == null) profileLocations = new Dictionary<string, string>();
        }

        void SaveLocations()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(locationsFile));
            File.WriteAllText(locationsFile, serializer.Serialize(profileLocations));
        }

        void OpenProfilesFolder()
        {
            Directory.CreateDirectory(profilesDirectory);
            Process.Start("explorer.exe", "\"" + profilesDirectory + "\"");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClearArtwork();
            base.Dispose(disposing);
        }

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--watch-session") { SessionMonitor.Run(); return; }
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Ui.Scale = Math.Max(1f, g.DpiX / 96f);
            // "--play <game id>" comes from a game shortcut (see Shortcuts.cs).
            string play = null, page = null;
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], PlayArgument, StringComparison.OrdinalIgnoreCase)) play = args[i + 1];
                else if (args[i] == "--page") page = args[i + 1];
            if (!SingleInstance.Claim(DataDirectory(), play != null ? "play " + play : page != null ? "page " + page : "open")) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { SessionMonitor.Flush(DataDirectory()); });
            Application.Run(new MainForm(play));
        }
    }
}
