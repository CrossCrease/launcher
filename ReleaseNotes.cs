using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace CrossCrease
{
    // What each release of a game's runtime changed, for the What's new page in Game settings and the
    // link under the game's title. A CrossCrease feed lists this itself ("changes"). A partner runtime
    // whose feed does not (NHL 27: Faceoff) is read from its GitHub releases: the version, the date and
    // the headline each release opens with.
    static class ReleaseNotes
    {
        static readonly Regex GitHubFeed = new Regex(@"^https://github\.com/([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)/releases/", RegexOptions.IgnoreCase);

        // "https://github.com/<owner>/<repo>/releases" for a feed published as a release asset, or null.
        public static string ReleasesPage(string feedUrl)
        {
            var match = GitHubFeed.Match(feedUrl ?? "");
            return match.Success ? "https://github.com/" + match.Groups[1].Value + "/releases" : null;
        }

        // The last releases of a GitHub project, or null when they cannot be read.
        public static List<FeedChange> FromGitHub(string feedUrl)
        {
            var match = GitHubFeed.Match(feedUrl ?? "");
            if (!match.Success) return null;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + match.Groups[1].Value + "/releases?per_page=12");
                request.UserAgent = PackageStore.UserAgent;
                request.Accept = "application/vnd.github+json";
                request.Timeout = request.ReadWriteTimeout = 15000;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return Parse(reader.ReadToEnd());
            }
            catch { return null; } // offline, rate limited or changed: the page links to GitHub instead
        }

        public static List<FeedChange> Parse(string json)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024, RecursionLimit = 32 };
            var releases = serializer.DeserializeObject(json) as object[];
            if (releases == null) return null;
            var notes = new List<FeedChange>();
            foreach (var entry in releases)
            {
                var release = entry as Dictionary<string, object>;
                if (release == null || Flag(release, "draft") || Flag(release, "prerelease")) continue;
                string version = Text(release, "tag_name").TrimStart('v', 'V');
                if (version.Length == 0 || version.Length > 32) continue;
                string summary = Headline(Text(release, "body"));
                if (summary.Length == 0) summary = Plain(Text(release, "name"));
                if (summary.Length == 0) continue;
                string published = Text(release, "published_at");
                notes.Add(new FeedChange { version = version, summary = summary, date = published.Length >= 10 ? published.Substring(0, 10) : null });
            }
            return notes;
        }

        // The sentence a release opens with: its first bold paragraph, else its first line of text.
        static string Headline(string body)
        {
            body = (body ?? "").Replace("\r", "");
            var bold = Regex.Match(body, @"^\*\*(?!New here)([^*]{12,}?)\*\*[ \t]*$", RegexOptions.Multiline);
            if (bold.Success) return Plain(bold.Groups[1].Value);
            foreach (var paragraph in body.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string text = paragraph.Trim();
                if (text.Length == 0 || text.StartsWith("#") || text.StartsWith("**New here") || text.StartsWith("|") || text.StartsWith("```")) continue;
                return Plain(text);
            }
            return "";
        }

        // Markdown to one line of plain text, cut at a word when very long.
        static string Plain(string text)
        {
            text = Regex.Replace(text ?? "", @"\[([^\]]*)\]\([^)]*\)", "$1");
            text = Regex.Replace(text, @"\*\*|__|`|^\s*[-*>]\s+", "", RegexOptions.Multiline);
            text = Regex.Replace(text, @"\s+", " ").Trim();
            if (text.Length <= 240) return text;
            int cut = text.LastIndexOf(' ', 240);
            return text.Substring(0, cut > 0 ? cut : 240).TrimEnd(',', ';', ':') + "…";
        }

        static string Text(Dictionary<string, object> values, string key)
        {
            object value;
            return values.TryGetValue(key, out value) ? value as string ?? "" : "";
        }

        static bool Flag(Dictionary<string, object> values, string key)
        {
            object value;
            return values.TryGetValue(key, out value) && value is bool && (bool)value;
        }

        public static string DateText(string date)
        {
            DateTime day;
            return DateTime.TryParseExact(date ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)
                ? day.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "";
        }
    }

    public sealed partial class MainForm
    {
        // Notes of runtimes whose feed does not carry them, by profile id.
        readonly Dictionary<string, List<FeedChange>> partnerNotes = new Dictionary<string, List<FeedChange>>(StringComparer.OrdinalIgnoreCase);

        // The published feed of a game's runtime (not a test override): the package feed, or the feed of
        // the partner's app.
        static string RuntimeFeed(GameProfile profile)
        {
            if (!string.IsNullOrWhiteSpace(profile.package_feed)) return profile.package_feed;
            return profile.app_install != null ? profile.app_install.feed : null;
        }

        bool HasReleaseNotes(GameProfile profile)
        {
            return FeedUrl(profile) != null || ReleaseNotes.ReleasesPage(RuntimeFeed(profile)) != null;
        }

        // Newest first; empty while unknown.
        List<FeedChange> ReleaseNotesFor(LibraryItem item)
        {
            var list = new List<FeedChange>();
            if (item == null) return list;
            PackageFeed feed;
            List<FeedChange> notes = feeds.TryGetValue(item.Profile.id, out feed) ? feed.changes : null;
            if (notes == null || notes.Count == 0) partnerNotes.TryGetValue(item.Profile.id, out notes);
            if (notes != null)
                foreach (var note in notes)
                    if (note != null && !string.IsNullOrWhiteSpace(note.version) && !string.IsNullOrWhiteSpace(note.summary)) list.Add(note);
            list.Sort((a, b) => PackageStore.CompareVersions(b.version, a.version));
            return list;
        }

        // The runtime version on this PC: the installed package, or what a partner's app says it runs.
        string InstalledRuntimeVersion(LibraryItem item)
        {
            var file = item.Profile.version_file;
            if (item.Profile.app_install != null && file != null)
            {
                string text = GameVersionText(item);
                string label = string.IsNullOrWhiteSpace(file.label) ? "" : file.label + " ";
                return text != null && text.StartsWith(label, StringComparison.Ordinal) ? text.Substring(label.Length).TrimStart('v', 'V') : null;
            }
            foreach (var id in AllPackageIds(item.Profile)) return packages.InstalledVersion(item.Profile.id, id);
            return null;
        }

        // Fetched beside the update check, so a slow answer never holds up Play or an update.
        void BeginPartnerNotesCheck()
        {
            var wanted = new List<KeyValuePair<string, string>>();
            foreach (var item in items)
            {
                string url = RuntimeFeed(item.Profile);
                if (item.State == GameState.Planned || ReleaseNotes.ReleasesPage(url) == null) continue;
                // A CrossCrease feed carries its own notes; only other formats are read from GitHub.
                bool partner = !string.IsNullOrWhiteSpace(item.Profile.package_feed)
                    ? !string.IsNullOrWhiteSpace(item.Profile.package_feed_format)
                    : !string.IsNullOrWhiteSpace(item.Profile.app_install.feed_format);
                if (partner) wanted.Add(new KeyValuePair<string, string>(item.Profile.id, url));
            }
            if (wanted.Count == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (var target in wanted)
                {
                    var notes = ReleaseNotes.FromGitHub(target.Value);
                    if (notes == null || notes.Count == 0) continue; // keep what an earlier check found
                    string id = target.Key;
                    SafeInvoke(delegate
                    {
                        partnerNotes[id] = notes;
                        if (library.SelectedItem != null && library.SelectedItem.Profile.id == id) UpdateHero();
                    });
                }
            });
        }
    }
}
