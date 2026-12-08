using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // Setting up a game that runs through a partner's own launcher ("app_install" in the profile), for example
    // NHL 27 through Faceoff by Puck Peak. CrossCrease either finds the app the player already has, or downloads
    // the partner's official release once, unchanged, into a folder of the player's. From then on the app is
    // the partner's: it updates itself and keeps its own saves and settings, and CrossCrease only starts it.
    public sealed partial class MainForm
    {
        string DefaultAppFolder(GameProfile profile)
        {
            var app = profile.app_install;
            string folder = app != null ? app.folder : null;
            if (string.IsNullOrWhiteSpace(folder))
                folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CrossCrease", app != null && !string.IsNullOrWhiteSpace(app.name) ? app.name : profile.name);
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder.Replace("{launcher}", baseDirectory.TrimEnd(Path.DirectorySeparatorChar))));
        }

        // First step of Set up: install the app, or select the one the player already has.
        void ChooseAppSource(LibraryItem item)
        {
            var profile = item.Profile;
            var app = profile.app_install;
            string fileName = GameFileRelative(profile) != null ? Path.GetFileName(GameFileRelative(profile)) : app.name;
            using (var dialog = new GameSourceDialog("Set up " + profile.name, "Do you have " + app.name + "?",
                "Install " + app.name,
                "CrossCrease downloads the latest " + app.name + " from its makers' official releases, unchanged, and puts it in a folder you choose. " +
                    (string.IsNullOrWhiteSpace(app.description) ? "" : app.description + " ") + "From then on " + app.name + " updates itself.",
                "I have " + app.name + ": select " + fileName + "…",
                "Use the " + app.name + " folder you already play with. Your saves, settings and online ID stay where they are.",
                item.Accent))
            {
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
                if (dialog.FromPackage) { InstallApp(item); return; }
            }
            ChooseGameFile(item);
        }

        // Returns true when a download was started (or an existing install was found in the chosen place).
        bool InstallApp(LibraryItem item)
        {
            if (item == null || installing != null || item.Profile.app_install == null) return false;
            var profile = item.Profile;
            var app = profile.app_install;
            if (string.IsNullOrWhiteSpace(app.feed)) return false;

            string suggested = DefaultAppFolder(profile);
            string folderName = Path.GetFileName(suggested.TrimEnd(Path.DirectorySeparatorChar));
            string target;
            using (var dialog = new FolderBrowserDialog {
                Description = "Choose where to install " + app.name + ". CrossCrease puts it in a \"" + folderName + "\" folder there. Pick a folder you can write to, not Program Files.",
                ShowNewFolderButton = true
            })
            {
                string parent = Path.GetDirectoryName(suggested);
                try { Directory.CreateDirectory(parent); dialog.SelectedPath = parent; } catch { }
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return false;
                string chosen = dialog.SelectedPath;
                // The chosen folder itself may already be (or be named like) the app's folder.
                target = string.Equals(Path.GetFileName(chosen.TrimEnd(Path.DirectorySeparatorChar)), folderName, StringComparison.OrdinalIgnoreCase)
                    ? chosen : Path.Combine(chosen, folderName);
            }

            if (ProfileValidAtRoot(profile, target))
            {
                MessageBox.Show(DialogOwner, app.name + " is already installed in\n" + target + "\n\nCrossCrease uses that one.", "Set up " + profile.name,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                SaveGameLocation(item, target);
                return true;
            }
            if (Directory.Exists(target) && Directory.GetFileSystemEntries(target).Length > 0)
            {
                MessageBox.Show(DialogOwner, "The folder\n" + target + "\nalready contains other files. Choose another place.", "Set up " + profile.name,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (app.free_space_mb > 0)
            {
                try
                {
                    var drive = new DriveInfo(Path.GetPathRoot(target));
                    if (drive.AvailableFreeSpace < app.free_space_mb * 1024L * 1024L &&
                        MessageBox.Show(DialogOwner, app.name + " needs about " + PackageStore.FormatSize(app.free_space_mb * 1024L * 1024L) + " of free space on " + drive.Name +
                            " (there are " + PackageStore.FormatSize(drive.AvailableFreeSpace) + "). Install anyway?", "Set up " + profile.name,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                        return false;
                }
                catch { }
            }

            var job = new InstallJob { ProfileId = profile.id, Phase = "Preparing…", Detail = app.name };
            installing = job;
            string profileId = profile.id, staging = target + ".crosscrease-download";
            string feedUrl = app.feed, format = app.feed_format;
            UpdateHero();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                try
                {
                    var feed = packages.FetchFeed(feedUrl, format);
                    if (feed.packages == null || feed.packages.Count == 0) throw new PackageException("The " + app.name + " release has no download.");
                    var package = feed.packages[0];
                    packages.DownloadAndExtract(feed, package, staging, delegate(long done, long total, string phase)
                    {
                        float part = total > 0 ? Math.Min(1f, done / (float)total) : 0f;
                        job.Fraction = phase == "Downloading" ? part * 0.92f : phase == "Verifying" ? 0.94f : 0.97f;
                        job.Phase = phase == "Downloading" ? "Downloading " + (int)Math.Round(job.Fraction * 100) + "%" : phase + "…";
                        job.Detail = app.name + " " + package.version +
                            (phase == "Downloading" && total > 0 ? " · " + PackageStore.FormatSize(done) + " of " + PackageStore.FormatSize(total) : "");
                        SafeInvoke(ShowProgress);
                    });
                    if (Directory.Exists(target)) Directory.Delete(target, false); // empty, checked above
                    Directory.Move(staging, target);
                }
                catch (Exception ex) { failure = FriendlyError(ex); }
                finally { try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { } }
                SafeInvoke(delegate
                {
                    installing = null;
                    var current = ItemById(profileId);
                    if (failure != null || current == null)
                    {
                        LoadProfiles(profileId);
                        if (failure != null) MessageBox.Show(DialogOwner, failure, "Could not install " + app.name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    SaveGameLocation(current, target);
                });
            });
            return true;
        }
    }
}
