using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CrossCrease
{
    // Only the delivery address can change remotely. Package identity is pinned at build time.
    internal sealed class GameUpdate
    {
        public string game { get; set; }
        public string title { get; set; }
        public string content { get; set; }
        public string version { get; set; }
        public Dictionary<string, string[]> patch_notes { get; set; }
        public string notice { get; set; }
        public long size { get; set; }
        public string sha256 { get; set; }

        internal List<KeyValuePair<string, string[]>> NotesSince(Version installed)
        {
            return NotesBetween(installed, new Version(version));
        }

        List<KeyValuePair<string, string[]>> NotesBetween(Version after, Version through)
        {
            return (patch_notes ?? new Dictionary<string, string[]>())
                .Select(entry => new { Version = new Version(entry.Key), Entry = entry })
                .Where(note => note.Version > after && note.Version <= through)
                .OrderByDescending(note => note.Version).Select(note => note.Entry).ToList();
        }

        internal string OrbisUrl
        {
            get { return "https://orbispatches.com/" + Uri.EscapeDataString(title) + "?v=" + Uri.EscapeDataString(version); }
        }

        internal static readonly GameUpdate[] Catalog = ReadCatalog();

        static GameUpdate[] ReadCatalog()
        {
            using (var stream = typeof(GameUpdate).Assembly.GetManifestResourceStream("CrossCrease.GameUpdates.json"))
            using (var reader = new StreamReader(stream))
                return new JavaScriptSerializer().Deserialize<GameUpdate[]>(reader.ReadToEnd());
        }

        bool Matches(Dictionary<string, string> sfo, string category)
        {
            return sfo != null && sfo.ContainsKey("TITLE_ID") && sfo["TITLE_ID"] == title &&
                sfo.ContainsKey("CONTENT_ID") && sfo["CONTENT_ID"] == content &&
                sfo.ContainsKey("CATEGORY") && sfo["CATEGORY"] == category && sfo.ContainsKey("APP_VER");
        }

        internal static bool Required(LibraryItem item)
        {
            string target = item.Profile.required_game_version;
            if (!item.GameFound || string.IsNullOrEmpty(target)) return false;
            if (string.IsNullOrWhiteSpace(item.Root)) return true;
            string root = item.Root.TrimEnd(Path.DirectorySeparatorChar);
            var info = MainForm.ReadParamSfo(Path.Combine(root, "sce_sys", "param.sfo"));
            string id, cid;
            var options = item.Profile.package_install;
            if (info == null || !info.TryGetValue("TITLE_ID", out id) ||
                !info.TryGetValue("CONTENT_ID", out cid) || string.IsNullOrWhiteSpace(cid) ||
                options == null || options.title_ids == null || Array.IndexOf(options.title_ids, id) < 0)
                return true;

            var expected = new GameUpdate { title = id, content = cid };
            Version installed, required;
            if (!expected.Matches(info, "gd") || !Version.TryParse(info["APP_VER"], out installed) ||
                !Version.TryParse(target, out required)) return true;
            string regionalContent = null;
            var regions = item.Profile.optional_update_regions;
            bool optional = regions != null && regions.TryGetValue(id, out regionalContent);
            if (optional && cid != regionalContent) return true;
            string folder = Directory.Exists(root + "-UPDATE") ? root + "-UPDATE" : root + "-patch";
            if (!Directory.Exists(folder)) return !optional && installed != required;
            var patch = MainForm.ReadParamSfo(Path.Combine(folder, "sce_sys", "param.sfo"));
            Version patched;
            if (!expected.Matches(patch, "gp") || !File.Exists(Path.Combine(folder, "eboot.bin")) ||
                !Version.TryParse(patch["APP_VER"], out patched) || patched < installed) return true;
            return !optional && patch["APP_VER"] != target;
        }

        internal bool CanInstall(string root)
        {
            Version installed;
            return CanInstall(root, out installed);
        }

        internal bool CanInstall(string root, out Version installed)
        {
            installed = null;
            return !Directory.Exists(root + "-patch") && ReadVersion(root, out installed) &&
                installed < new Version(version);
        }

        bool ReadVersion(string root, out Version installed, bool verifyExecutable = false)
        {
            installed = null;
            var current = MainForm.ReadParamSfo(Path.Combine(root, "sce_sys", "param.sfo"));
            if (!Matches(current, "gd") || !Version.TryParse(current["APP_VER"], out installed) ||
                !File.Exists(Path.Combine(root, "eboot.bin"))) return false;
            string folder = Directory.Exists(root + "-UPDATE") ? root + "-UPDATE" : root + "-patch";
            if (Directory.Exists(folder))
            {
                if (verifyExecutable && !File.Exists(Path.Combine(folder, "eboot.bin"))) return false;
                var old = MainForm.ReadParamSfo(Path.Combine(folder, "sce_sys", "param.sfo"));
                Version previous;
                if (!Matches(old, "gp") || !Version.TryParse(old["APP_VER"], out previous) || previous < installed)
                    return false;
                installed = previous;
            }
            return true;
        }

        internal static List<KeyValuePair<string, string[]>> InstalledNotes(LibraryItem item)
        {
            if (item.GameFound && !string.IsNullOrWhiteSpace(item.Root))
            {
                string root = item.Root.TrimEnd(Path.DirectorySeparatorChar);
                foreach (var update in Catalog)
                {
                    Version installed;
                    if (update.game == item.Profile.id && update.ReadVersion(root, out installed, verifyExecutable: true))
                        return update.NotesBetween(new Version(0, 0), installed);
                }
            }
            return new List<KeyValuePair<string, string[]>>();
        }

        internal void ValidatePackage(string id, Dictionary<string, string> sfo)
        {
            if (id != content || !Matches(sfo, "gp") || sfo["APP_VER"] != version)
                throw new PackageException("The update does not match your game and version.");
        }

        internal static bool GoFileHost(Uri uri)
        {
            return uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
                uri.IdnHost.EndsWith(".gofile.io", StringComparison.OrdinalIgnoreCase);
        }

        Uri Resolve()
        {
#if PRIVATE_UPDATE_TEST
            var endpoint = new Uri("http://127.0.0.1:18729/game-updates/" + sha256 + ".json");
#else
            var endpoint = new Uri("https://crosscrease.com/game-updates/" + sha256 + ".json");
#endif
            Uri ignored, link;
            var bytes = PackageStore.Download(endpoint, out ignored, u => u == endpoint);
            var data = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(bytes));
            string url, expiry;
            long expires;
            if (data == null || !data.TryGetValue("directLink", out url) ||
                !data.TryGetValue("expireTime", out expiry) || !long.TryParse(expiry, out expires) ||
                expires <= (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds + 300 ||
                !Uri.TryCreate(url, UriKind.Absolute, out link) || !GoFileHost(link) ||
                !link.AbsolutePath.StartsWith("/download/direct/", StringComparison.Ordinal))
                throw new PackageException("The game update is unavailable. Try again later.");
            return link;
        }

        internal void Install(string root, PackageStore.ProgressHandler progress, Func<bool> cancelled, Func<bool> running)
        {
            if (!CanInstall(root) || running()) throw new PackageException("Check the installed game and close it before updating.");
            var link = Resolve();
            string target = root + "-UPDATE";
            string work = target + ".partial-" + Guid.NewGuid().ToString("N");
            string file = Path.Combine(work, "update.pkg");
            string stage = Path.Combine(work, "unpacked");
            Directory.CreateDirectory(work);
            try
            {
                if (cancelled()) throw new OperationCanceledException();
                PackageStore.DownloadVerified(link, file, new FeedPackage { size = size, sha256 = sha256 },
                    progress, GoFileHost, delegate
                    {
                        if (cancelled()) throw new OperationCanceledException();
                        Ps4Package.Extract(file, stage, (done, total) => progress(done, total, "Installing"), cancelled, this);
                    });
                ValidatePackage(content, MainForm.ReadParamSfo(Path.Combine(stage, "sce_sys", "param.sfo")));
                if (cancelled()) throw new OperationCanceledException();
                if (running() || !CanInstall(root)) throw new PackageException("The game is running or its files have changed. Close it and retry.");
                string backup = target + ".previous-" + Guid.NewGuid().ToString("N");
                bool replace = Directory.Exists(target);
                if (replace) Directory.Move(target, backup);
                try { Directory.Move(stage, target); }
                catch
                {
                    if (replace && !Directory.Exists(target)) Directory.Move(backup, target);
                    throw;
                }
            }
            finally
            {
                try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }

    public sealed partial class MainForm
    {
        static string MissingGameUpdate(LibraryItem item)
        {
            return item.Profile.name + " requires " + item.Profile.required_game_version +
                ". Check your game folder. No matching download is available for this installation.";
        }

        GameUpdate AvailableGameUpdate(LibraryItem item)
        {
            Version installed;
            return AvailableGameUpdate(item, out installed);
        }

        GameUpdate AvailableGameUpdate(LibraryItem item, out Version installed)
        {
            installed = null;
            if (!item.GameFound || !CanInstallFromPackage(item.Profile) || string.IsNullOrEmpty(item.Root)) return null;
            foreach (var update in GameUpdate.Catalog)
                if (update.game == item.Profile.id &&
                    (string.IsNullOrEmpty(item.Profile.required_game_version) || update.version == item.Profile.required_game_version) &&
                    update.CanInstall(item.Root.TrimEnd(Path.DirectorySeparatorChar), out installed)) return update;
            return null;
        }

        bool BeginGameUpdate(LibraryItem item)
        {
            Version installed;
            var update = AvailableGameUpdate(item, out installed);
            if (update == null || installing != null) return false;
            string root = item.Root.TrimEnd(Path.DirectorySeparatorChar);
            string caption = item.Profile.name + " " + update.version;
            string summary = GameVersionText(item) + " → " + update.version + " (" + PackageStore.FormatSize(update.size) +
                "). Your base game, saves and launch settings will stay in place.";
            if (!string.IsNullOrWhiteSpace(update.notice)) summary += Environment.NewLine + update.notice;
            using (var dialog = new UpdateBeforePlayDialog(item.Profile.name, summary, update, installed, item.Accent, string.IsNullOrEmpty(item.Profile.required_game_version)))
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return false;
            var job = new InstallJob { ProfileId = item.Profile.id, CanCancel = true, Phase = "Checking game update…" };
            installing = job;
            UpdateHero();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error = null;
                bool stopped = false;
                var last = DateTime.MinValue;
                try
                {
                    update.Install(root, delegate(long done, long total, string phase)
                    {
                        if (job.CancelRequested) throw new OperationCanceledException();
                        if ((DateTime.UtcNow - last).TotalMilliseconds < 100 && done < total) return;
                        last = DateTime.UtcNow;
                        job.Fraction = done / (float)Math.Max(1L, total);
                        job.Phase = phase == "Verifying" ? "Verifying…" : phase + " " + (int)Math.Round(job.Fraction * 100) + "%";
                        job.Detail = caption + " · " + PackageStore.FormatSize(done) + " of " + PackageStore.FormatSize(total);
                        SafeInvoke(ShowProgress);
                    }, () => job.CancelRequested, () => GameRunningFrom(item.Profile));
                }
                catch (OperationCanceledException) { stopped = true; }
                catch (PackageException ex) { error = ex.Message; }
                catch (WebException) { error = "The game update is unavailable. Check your connection and try again later."; }
                catch (Ps4PackageException) { error = "The game update package is incompatible. Your game was left unchanged."; }
                catch (Exception) { error = "Could not install this update. Check free space and folder permissions."; }
                SafeInvoke(delegate
                {
                    installing = null;
                    playVersions.Remove(item.Profile.id + "|" + item.Root);
                    LoadProfiles(item.Profile.id);
                    if (!stopped) MessageBox.Show(DialogOwner, error ?? (caption + (UpdateToggle(item.Profile) == null ? " installed." : " installed. Check Game settings to enable it.")),
                        "CrossCrease game update", MessageBoxButtons.OK, error == null ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                });
            });
            return true;
        }
    }
}
