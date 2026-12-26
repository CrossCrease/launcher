using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace CrossCrease
{
    // How a profile's game can be installed from the player's own package files.
    public sealed class PackageInstallOptions
    {
        // "ps4_pkg": PS4 .pkg files (see Ps4Package).
        public string format { get; set; }
        // Accepted title IDs, for example CUSA04326. Empty accepts any game.
        public string[] title_ids { get; set; }
        // Accepted package titles as a regular expression (case-insensitive), for example "^NHL\W*15$",
        // for games whose title IDs are not all known. Checked together with title_ids.
        public string title_pattern { get; set; }
        // Default parent folder. The game goes into <folder>\<title id>.
        public string folder { get; set; }
    }

    // Installing a game by unpacking the player's .pkg files: pick the files, check them, confirm the folder, unpack.
    public sealed partial class MainForm
    {
        FlatButton cancelInstallButton;

        bool CanInstallFromPackage(GameProfile profile)
        {
            return profile.package_install != null && string.Equals(profile.package_install.format, "ps4_pkg", StringComparison.OrdinalIgnoreCase);
        }

        string DefaultInstallFolder(GameProfile profile)
        {
            string folder = profile.package_install != null ? profile.package_install.folder : null;
            if (string.IsNullOrWhiteSpace(folder))
                folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CrossCrease", profile.name);
            return Environment.ExpandEnvironmentVariables(folder.Replace("{launcher}", baseDirectory.TrimEnd(Path.DirectorySeparatorChar)));
        }

        // First step of Set up for games that can be installed from a .pkg: ask how the player has the game.
        void ChooseGameSource(LibraryItem item)
        {
            using (var dialog = new GameSourceDialog(item.Profile.name, GameFileRelative(item.Profile), item.Accent))
            {
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
                if (dialog.FromPackage) { InstallFromPackage(item); return; }
            }
            if (!ChooseGameFile(item)) return;
            item = ItemById(item.Profile.id);
            if (item != null && item.MissingPackages.Count > 0) DownloadButtonClicked(item);
        }

        // Returns true when an installation was started.
        bool InstallFromPackage(LibraryItem item)
        {
            if (item == null || installing != null || !CanInstallFromPackage(item.Profile)) return false;
            var profile = item.Profile;
            string path;
            using (var dialog = new OpenFileDialog {
                Title = "Choose your " + profile.name + " base game fPKG",
                Filter = "PS4 game packages (*.pkg)|*.pkg|All files (*.*)|*.*",
                Multiselect = false, CheckFileExists = true, RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return false;
                path = dialog.FileName;
            }

            Ps4PackageInfo game;
            Cursor previous = Cursor.Current;
            Cursor.Current = Cursors.WaitCursor;
            try { game = Ps4Package.Inspect(path); }
            finally { Cursor.Current = previous; }

            string problem = PackageProblem(profile, game);
            if (problem != null)
            {
                PackageMessage(profile, Path.GetFileName(path), problem);
                return false;
            }

            string gameRoot;
            using (var confirm = new PackageInstallDialog(profile.name, game, DefaultInstallFolder(profile), item.Accent))
            {
                if (confirm.ShowDialog(DialogOwner) != DialogResult.OK) return false;
                gameRoot = Path.Combine(confirm.Folder, game.TitleId);
            }
            if (Directory.Exists(gameRoot) && Directory.GetFileSystemEntries(gameRoot).Length > 0 &&
                MessageBox.Show(DialogOwner, profile.name + " is already installed here:\n" + gameRoot +
                    "\n\nReplace it? Your saves and settings are kept, because CrossCrease stores them separately.",
                    "Replace " + profile.name + "?", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return false;
            RunPackageInstall(item, game, gameRoot);
            return true;
        }

        static string PackageProblem(GameProfile profile, Ps4PackageInfo info)
        {
            if (info.Problem != null) return info.Problem;
            var ids = profile.package_install.title_ids;
            bool idWrong = ids != null && ids.Length > 0 && Array.IndexOf(ids, (info.TitleId ?? "").ToUpperInvariant()) < 0;
            string pattern = profile.package_install.title_pattern;
            bool titleWrong = false;
            if (!string.IsNullOrWhiteSpace(pattern))
            {
                try { titleWrong = !System.Text.RegularExpressions.Regex.IsMatch(info.Title ?? "", pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
                catch (ArgumentException) { }
            }
            if (idWrong || titleWrong)
                return "This package is " + (string.IsNullOrWhiteSpace(info.Title) ? "another game" : info.Title) +
                    (string.IsNullOrWhiteSpace(info.TitleId) ? "" : " (" + info.TitleId + ")") + ", not " + profile.name + ".";
            return null;
        }

        void PackageMessage(GameProfile profile, string fileName, string message)
        {
            MessageBox.Show(DialogOwner, (fileName != null ? fileName + "\n\n" : "") + message, "Can't install " + profile.name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void RunPackageInstall(LibraryItem item, Ps4PackageInfo game, string gameRoot)
        {
            var job = new InstallJob { ProfileId = item.Profile.id, CanCancel = true, Phase = "Installing…" };
            installing = job;
            string profileId = item.Profile.id, gameName = item.Profile.name;
            UpdateHero();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                bool cancelled = false;
                string partial = null;
                try
                {
                    var lastPaint = DateTime.MinValue;
                    partial = gameRoot + ".partial";
                    if (Directory.Exists(partial)) Directory.Delete(partial, true);
                    Ps4Package.Extract(game.Path, partial, delegate(long done, long total)
                    {
                        if ((DateTime.UtcNow - lastPaint).TotalMilliseconds < 100 && done < total) return;
                        lastPaint = DateTime.UtcNow;
                        job.Fraction = Math.Min(1f, done / (float)Math.Max(1L, total));
                        job.Phase = job.CancelRequested ? "Cancelling…" : "Installing " + (int)Math.Round(job.Fraction * 100) + "%";
                        job.Detail = "Unpacking the game · " + PackageStore.FormatSize(done) + " of " + PackageStore.FormatSize(total) +
                            " · you can keep using your PC";
                        SafeInvoke(ShowProgress);
                    }, delegate { return job.CancelRequested; });
                    if (Directory.Exists(gameRoot)) Directory.Delete(gameRoot, true);
                    Directory.Move(partial, gameRoot);
                    partial = null;
                }
                catch (OperationCanceledException) { cancelled = true; }
                catch (Ps4PackageException ex) { failure = ex.Message; }
                catch (IOException ex) { failure = "The game files could not be written: " + ex.Message; }
                catch (UnauthorizedAccessException ex) { failure = "The game files could not be written: " + ex.Message; }
                catch (Exception ex) { failure = ex.Message; }
                if (partial != null) try { if (Directory.Exists(partial)) Directory.Delete(partial, true); } catch { }

                SafeInvoke(delegate
                {
                    installing = null;
                    if (failure == null && !cancelled) profileLocations[profileId] = gameRoot;
                    if (failure == null && !cancelled) SaveLocations();
                    LoadProfiles(profileId);
                    if (cancelled) return;
                    if (failure != null)
                    {
                        MessageBox.Show(DialogOwner, failure, "Could not install " + gameName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    var done = ItemById(profileId);
                    bool needsRuntime = done != null && done.MissingPackages.Count > 0;
                    MessageBox.Show(DialogOwner, gameName + " is installed in\n" + gameRoot + "\n\n" +
                        "Your .pkg files were not changed. You no longer need them to play, so you can delete them to free up " +
                        PackageStore.FormatSize(game.PackageSize) + "." + (needsRuntime ? "\n\nNext, CrossCrease downloads the files it needs to run the game." : ""),
                        gameName + " installed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    if (needsRuntime) DownloadButtonClicked(done);
                    else OfferShortcut(profileId);
                });
            });
        }

        // Shown next to the progress while a cancellable installation runs.
        FlatButton CancelInstallButton()
        {
            // The selection bar disposes it when an install ends, so the next install needs a new one.
            if (cancelInstallButton == null || cancelInstallButton.IsDisposed)
            {
                cancelInstallButton = new FlatButton { Kind = ButtonKind.Secondary, Text = "Cancel" };
                cancelInstallButton.Click += delegate
                {
                    var job = installing;
                    if (job == null || !job.CanCancel || job.CancelRequested) return;
                    if (MessageBox.Show(this, "Stop installing? The files unpacked so far are removed. Your .pkg files are not changed.",
                            "Stop installing", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    job.CancelRequested = true;
                    job.Phase = "Cancelling…";
                    UpdateHero();
                };
            }
            cancelInstallButton.Enabled = installing != null && !installing.CancelRequested;
            return cancelInstallButton;
        }

        // Quitting while a game installs: asks first (false: the player keeps the launcher open). Called by
        // OnFormClosing (Looking.cs) when the launcher really quits, not when it goes to the tray.
        bool InstallAllowsClose(FormClosingEventArgs e)
        {
            var job = installing;
            if (job != null && job.CanCancel && e.CloseReason == CloseReason.UserClosing)
            {
                if (MessageBox.Show(this, "A game is still being installed. Close CrossCrease and stop the installation?\n\nYou can start it again later.",
                        "Installation in progress", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return false;
                job.CancelRequested = true;
            }
            return true;
        }
    }

    // "Where is your copy of <game>?" with two large choices.
    sealed class GameSourceDialog : Form
    {
        public bool FromPackage;

        public GameSourceDialog(string gameName, string requiredFile, Color accent)
            : this("Set up " + gameName, "How do you have " + gameName + "?",
                "Install from .pkg files",
                "Choose your base game fPKG. CrossCrease unpacks it into a game folder. Local update packages cannot be installed.",
                string.IsNullOrWhiteSpace(requiredFile) ? "Select the game folder…" : "Select " + Path.GetFileName(requiredFile) + "…",
                "The game is already unpacked into a folder" + (string.IsNullOrWhiteSpace(requiredFile) ? "" : " that contains " + Path.GetFileName(requiredFile)) + ".",
                accent)
        {
        }

        // Two large choices: the first (FromPackage = true) is the primary one.
        public GameSourceDialog(string title, string question, string primaryText, string primaryNote, string secondaryText, string secondaryNote, Color accent)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            if (Ui.AppIcon != null) Icon = Ui.AppIcon;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(24, 27, 33);
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            int pad = Ui.S(24), width = Ui.S(460), y = pad, h = Ui.S(42);
            var heading = new Label { Text = question, Font = Ui.HeavyFont(14f), AutoSize = true, MaximumSize = new Size(width, 0), Location = new Point(pad - Ui.S(2), y) };
            Controls.Add(heading);
            y += Math.Max(Ui.S(42), heading.PreferredHeight + Ui.S(14));

            var package = new FlatButton { Kind = ButtonKind.Primary, Accent = accent, Text = primaryText };
            package.SetBounds(pad, y, width, h);
            package.Click += delegate { FromPackage = true; DialogResult = DialogResult.OK; };
            Controls.Add(package);
            y += h + Ui.S(6);
            y = AddNote(pad, y, width, primaryNote);

            var folder = new FlatButton { Kind = ButtonKind.Secondary, Text = secondaryText };
            folder.SetBounds(pad, y, width, h);
            folder.Click += delegate { FromPackage = false; DialogResult = DialogResult.OK; };
            Controls.Add(folder);
            y += h + Ui.S(6);
            y = AddNote(pad, y, width, secondaryNote);

            var cancel = new FlatButton { Kind = ButtonKind.Ghost, Text = "Cancel" };
            int cancelWidth = cancel.PreferredWidth();
            cancel.SetBounds(pad + width - cancelWidth, y, cancelWidth, Ui.S(36));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Controls.Add(cancel);
            ClientSize = new Size(width + pad * 2, y + Ui.S(36) + pad);
        }

        int AddNote(int x, int y, int width, string text)
        {
            var note = new Label { Text = text, ForeColor = Ui.Muted, Location = new Point(x, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(note);
            return y + note.PreferredHeight + Ui.S(20);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessDialogKey(keyData);
        }
    }

    // Shows what will be installed, where, and whether it fits; lets the player pick another folder.
    sealed class PackageInstallDialog : Form
    {
        public string Folder;
        readonly long needed;
        readonly Label folderLabel, spaceLabel;
        readonly FlatButton install;

        public PackageInstallDialog(string gameName, Ps4PackageInfo game, string folder, Color accent)
        {
            Folder = folder;
            needed = game.InstallSize;
            Text = "Install " + gameName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            if (Ui.AppIcon != null) Icon = Ui.AppIcon;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(24, 27, 33);
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            int pad = Ui.S(24), width = Ui.S(480), y = pad;
            Controls.Add(new Label { Text = "Install " + gameName, Font = Ui.HeavyFont(14f), AutoSize = true, Location = new Point(pad - Ui.S(2), y) });
            y += Ui.S(44);
            y = Line(pad, y, width, "Game", Describe(game));
            y += Ui.S(6);

            Controls.Add(new Label { Text = "Install to", Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold), AutoSize = true, Location = new Point(pad, y) });
            y += Ui.S(24);
            folderLabel = new Label { ForeColor = Ui.Text, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(folderLabel);
            y += Ui.S(26);
            var change = new FlatButton { Kind = ButtonKind.Secondary, Text = "Choose another folder…" };
            change.SetBounds(pad, y, change.PreferredWidth(), Ui.S(34));
            change.Click += delegate { ChangeFolder(); };
            Controls.Add(change);
            y += Ui.S(46);
            spaceLabel = new Label { Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(spaceLabel);
            y += Ui.S(30);
            var note = new Label {
                Text = "This takes a few minutes. Your .pkg files are not changed, and you can keep using your PC while CrossCrease works.",
                ForeColor = Ui.Muted, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true
            };
            Controls.Add(note);
            y += note.PreferredHeight + Ui.S(22);

            install = new FlatButton { Kind = ButtonKind.Primary, Accent = accent, Text = "Install" };
            var cancel = new FlatButton { Kind = ButtonKind.Secondary, Text = "Cancel" };
            int h = Ui.S(38), installWidth = Math.Max(Ui.S(120), install.PreferredWidth()), cancelWidth = cancel.PreferredWidth();
            install.SetBounds(pad + width - installWidth, y, installWidth, h);
            cancel.SetBounds(install.Left - Ui.S(10) - cancelWidth, y, cancelWidth, h);
            install.Click += delegate { if (install.Enabled) DialogResult = DialogResult.OK; };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Controls.Add(install);
            Controls.Add(cancel);
            ClientSize = new Size(width + pad * 2, y + h + pad);
            Refresh(Folder);
            ActiveControl = install;
        }

        static string Describe(Ps4PackageInfo info)
        {
            string title = string.IsNullOrWhiteSpace(info.Title) ? info.TitleId : info.Title + " (" + info.TitleId + ")";
            return title + (string.IsNullOrWhiteSpace(info.AppVersion) ? "" : " · version " + info.AppVersion) + " · " + PackageStore.FormatSize(info.InstallSize);
        }

        int Line(int x, int y, int width, string label, string text)
        {
            Controls.Add(new Label { Text = label, ForeColor = Ui.Muted, AutoSize = true, Location = new Point(x, y) });
            var value = new Label { Text = text, Location = new Point(x + Ui.S(70), y), MaximumSize = new Size(width - Ui.S(70), 0), AutoSize = true };
            Controls.Add(value);
            return y + Math.Max(Ui.S(24), value.PreferredHeight + Ui.S(6));
        }

        void ChangeFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Choose where to install the game. CrossCrease creates a game folder inside it.", ShowNewFolderButton = true })
            {
                try { if (Directory.Exists(Folder)) dialog.SelectedPath = Folder; } catch { }
                if (dialog.ShowDialog(this) == DialogResult.OK) Refresh(dialog.SelectedPath);
            }
        }

        void Refresh(string folder)
        {
            Folder = folder;
            folderLabel.Text = folder;
            long free = -1;
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(folder));
                if (!string.IsNullOrEmpty(root)) free = new DriveInfo(root).AvailableFreeSpace;
            }
            catch { }
            const long margin = 512L * 1024 * 1024;
            bool fits = free < 0 || free >= needed + margin;
            spaceLabel.Text = "Needs " + PackageStore.FormatSize(needed) + (free >= 0 ? " · " + PackageStore.FormatSize(free) + " free on this drive" : "") +
                (fits ? "" : ". Not enough space: free up space or choose a folder on another drive.");
            spaceLabel.ForeColor = fits ? Ui.Muted : Ui.Amber;
            install.Enabled = fits;
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            if (keyData == Keys.Enter && install.Enabled) { DialogResult = DialogResult.OK; return true; }
            return base.ProcessDialogKey(keyData);
        }
    }
}
