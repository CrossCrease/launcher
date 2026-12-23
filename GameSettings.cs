using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CrossCrease
{
    // One place for everything a player may want to change for a game. Split into short pages with a
    // menu on the left (Play, Player, Game files, Downloads, Official patch notes, Runtime notes, Cover & shortcut, Help) so it never opens
    // as one long list; each menu entry shows where things stand, and it opens on the page that needs
    // attention (game not found, download waiting) or else on Play.
    public sealed partial class MainForm
    {
        GameSettingsWindow settingsWindow;

        // Dialogs opened from the settings window must belong to it, not to the (disabled) main window.
        IWin32Window DialogOwner
        {
            get { return settingsWindow != null && !settingsWindow.IsDisposed && settingsWindow.Visible ? (IWin32Window)settingsWindow : this; }
        }

        LibraryItem ItemById(string id)
        {
            return items.Find(delegate(LibraryItem item) { return item.Profile.id == id; });
        }

        // page: "play", "player", "files", "downloads", "patches", "news", "library" or "help"; null opens the one that matters.
        void ShowGameSettings(LibraryItem item, string page = null)
        {
            if (item == null || item.State == GameState.Planned || settingsWindow != null) return;
            using (settingsWindow = new GameSettingsWindow(this, item.Profile.id, page))
                settingsWindow.ShowDialog(this);
            settingsWindow = null;
            UpdateHero();
        }

        sealed class GameSettingsWindow : Form
        {
            readonly MainForm owner;
            readonly string profileId;
            readonly Panel content, header, footer;
            readonly SettingsMenu menu = new SettingsMenu { Dock = DockStyle.Left };
            string page;
            readonly Timer watcher = new Timer { Interval = 250 };
            readonly Dictionary<string, TextBox> settingBoxes = new Dictionary<string, TextBox>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, string> typed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string latestPatch;
            readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 300 };
            string signature, settingsMessage;
            bool settingsMessageIsError;
            int y;

            int Pad { get { return Ui.S(28); } }
            int ContentWidth { get { return Ui.S(540); } }

            public GameSettingsWindow(MainForm owner, string profileId, string page)
            {
                this.owner = owner;
                this.profileId = profileId;
                this.page = page;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = MinimizeBox = false;
                ShowInTaskbar = false;
                if (Ui.AppIcon != null) Icon = Ui.AppIcon;
                StartPosition = FormStartPosition.CenterParent;
                AutoScaleMode = AutoScaleMode.None;
                BackColor = Color.FromArgb(22, 25, 31);
                ForeColor = Ui.Text;
                Font = new Font("Segoe UI", 10f);
                KeyPreview = true;
                content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BackColor };
                header = new Panel { Dock = DockStyle.Top, Height = Ui.S(104), BackColor = Color.FromArgb(17, 20, 25) };
                footer = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(64), BackColor = Color.FromArgb(17, 20, 25) };
                menu.Width = Ui.S(210);
                menu.BackColor = Color.FromArgb(17, 20, 25);
                menu.Chosen += delegate(string key) { if (key == this.page) return; this.page = key; settingsMessage = null; Rebuild(true); };
                // Docked in reverse order: the header across the top, the Done bar at the bottom, the menu
                // on the left and the page filling the rest.
                Controls.Add(content);
                Controls.Add(menu);
                Controls.Add(footer);
                Controls.Add(header);

                var done = new FlatButton { Kind = ButtonKind.Primary, Text = "Done", Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold) };
                done.Click += delegate { Close(); };
                footer.Controls.Add(done);
                footer.Resize += delegate
                {
                    int w = Math.Max(Ui.S(110), done.PreferredWidth()), h = Ui.S(36);
                    done.SetBounds(footer.Width - Pad - w, (footer.Height - h) / 2, w, h);
                };
                footer.Paint += delegate(object s, PaintEventArgs e) { using (var line = new Pen(Color.FromArgb(40, 45, 54))) e.Graphics.DrawLine(line, 0, 0, footer.Width, 0); };
                header.Paint += delegate(object s, PaintEventArgs e) { using (var line = new Pen(Color.FromArgb(40, 45, 54))) e.Graphics.DrawLine(line, 0, header.Height - 1, header.Width, header.Height - 1); };

                // One size for every page, so switching pages never moves the window.
                var screen = Screen.FromControl(owner).WorkingArea;
                ClientSize = new Size(menu.Width + ContentWidth + Pad * 2 + SystemInformation.VerticalScrollBarWidth,
                    Math.Min(Ui.S(640), screen.Height * 85 / 100));
                watcher.Tick += delegate { if (Signature() != signature) Rebuild(); };
                Rebuild();
                watcher.Start();
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                try { int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (e.KeyCode == Keys.Escape) { e.Handled = true; Close(); }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { watcher.Dispose(); tips.Dispose(); }
                base.Dispose(disposing);
            }

            LibraryItem Item { get { return owner.ItemById(profileId); } }

            // Rebuilds only when something the window shows has changed (install progress, location, ...).
            string Signature()
            {
                var item = Item;
                if (item == null) return "gone";
                var parts = new List<string> { item.State.ToString(), item.Root ?? "", owner.HasSavedLocation(item.Profile).ToString(),
                    owner.checkingFeeds ? "checking" : "idle", owner.UserCoverPath(item.Profile) ?? "", owner.DownloadedCoverPath(item.Profile) ?? "" };
                if (owner.IsInstalling(item)) { parts.Add(owner.installing.Phase); parts.Add(owner.installing.Detail); }
                foreach (var id in owner.AllPackageIds(item.Profile))
                    parts.Add(id + "=" + owner.packages.InstalledVersion(item.Profile.id, id) + "/" + owner.packages.PreviousVersion(item.Profile.id, id));
                foreach (var toggle in owner.Toggles(item.Profile)) parts.Add(toggle.id + "=" + (owner.ToggleValue(item.Profile, toggle) ? "on" : "off"));
                foreach (var choice in owner.Choices(item.Profile)) parts.Add(choice.id + "=" + owner.ChoiceValue(item.Profile, choice).value);
                PackageFeed feed;
                if (owner.feeds.TryGetValue(item.Profile.id, out feed)) parts.Add(feed.release);
                string error;
                if (owner.feedErrors.TryGetValue(item.Profile.id, out error)) parts.Add(error);
                foreach (var note in owner.ReleaseNotesFor(item)) parts.Add(note.version);
                return string.Join("|", parts.ToArray());
            }

            // ----- Pages -----------------------------------------------------------------------

            List<SettingsMenu.Entry> Pages(LibraryItem item, List<KeyValuePair<string, string[]>> patches)
            {
                var profile = item.Profile;
                var pages = new List<SettingsMenu.Entry>();
                var choices = owner.Choices(profile).ToList();
                var toggles = owner.Toggles(profile).ToList();
                if (choices.Count > 0 || toggles.Count > 0)
                {
                    var parts = new List<string>();
                    foreach (var choice in choices)
                    {
                        var current = owner.EffectiveChoice(item, choice);
                        if (current == null) continue;
                        string label = current.label ?? current.value; // "900p (1600x900, original)" -> "900p"
                        int cut = label.IndexOf(" (", StringComparison.Ordinal);
                        parts.Add(cut > 0 ? label.Substring(0, cut) : label);
                    }
                    if (parts.Count == 0)
                        foreach (var toggle in toggles) parts.Add(owner.ToggleValue(profile, toggle) ? (toggle.label ?? toggle.id) : "");
                    pages.Add(new SettingsMenu.Entry("play", "Play", string.Join(" · ", parts.Where(t => t.Length > 0).ToArray())));
                }
                if (profile.settings != null && profile.settings.Length > 0)
                {
                    var saved = owner.LoadSettings(profile);
                    // The first plain setting (NHL 17: the online ID) says who you are.
                    var first = profile.settings.FirstOrDefault(t => !t.secret);
                    string name = null;
                    if (first != null) saved.TryGetValue(first.id, out name);
                    string detail = first == null ? "" : !string.IsNullOrWhiteSpace(name) ? name : (first.label ?? first.id) + " not set";
                    pages.Add(new SettingsMenu.Entry("player", "Player", detail));
                }
                pages.Add(new SettingsMenu.Entry("files", string.IsNullOrWhiteSpace(profile.location_title) ? "Game files" : profile.location_title,
                    item.GameFound ? "Found on this PC" : "Not found yet") { Attention = !item.GameFound });
                if (owner.FeedUrl(profile) != null)
                {
                    List<string> missing, updates;
                    DownloadState(item, out missing, out updates);
                    bool available = updates.Count > 0 || owner.AvailableGameUpdate(item) != null;
                    string detail = owner.IsInstalling(item) ? "Installing…" : missing.Count > 0 ? "Download needed" : item.NeedsGameUpdate ? "Update required" : available ? "Update available" : "Up to date";
                    pages.Add(new SettingsMenu.Entry("downloads", "Downloads", detail) { Attention = missing.Count > 0 || item.NeedsGameUpdate || available });
                }
                if (patches.Count > 0)
                    pages.Add(new SettingsMenu.Entry("patches", "Official patch notes", "Through " + patches[0].Key));
                if (owner.HasReleaseNotes(profile))
                {
                    var notes = owner.ReleaseNotesFor(item);
                    pages.Add(new SettingsMenu.Entry("news", profile.app_install == null ? "Runtime notes" : "What's new", notes.Count > 0 ? "Latest: " + notes[0].version : "Release notes"));
                }
                pages.Add(new SettingsMenu.Entry("library", "Cover & shortcut", owner.UserCoverPath(profile) != null ? "Your own cover" : "Cover, desktop shortcut"));
                pages.Add(new SettingsMenu.Entry("help", "Help", profile.credits != null ? "Report a problem, credits" : "Report a problem"));
                return pages;
            }

            // The page to open on: what needs attention first (game files, then downloads), else Play.
            string FirstPage(List<SettingsMenu.Entry> pages)
            {
                foreach (var key in new[] { "files", "downloads", "player" })
                {
                    var entry = pages.Find(e => e.Key == key);
                    if (entry != null && entry.Attention) return key;
                }
                return pages[0].Key;
            }

            void DownloadState(LibraryItem item, out List<string> missing, out List<string> updates)
            {
                missing = new List<string>();
                updates = new List<string>();
                PackageFeed feed;
                owner.feeds.TryGetValue(item.Profile.id, out feed);
                foreach (var id in owner.AllPackageIds(item.Profile))
                {
                    string installed = owner.packages.InstalledVersion(item.Profile.id, id);
                    var offered = feed != null ? feed.Find(id) : null;
                    if (installed == null || !MainForm.MeetsMinimum(item.Profile, id, installed)) missing.Add(id);
                    else if (offered != null && PackageStore.CompareVersions(offered.version, installed) > 0) updates.Add(id);
                }
            }

            void Rebuild(bool pageChanged = false)
            {
                var item = Item;
                if (item == null) { Close(); return; }
                var patches = GameUpdate.InstalledNotes(item);
                var pages = Pages(item, patches);
                if (page == null || !pages.Exists(e => e.Key == page)) page = FirstPage(pages);
                menu.Entries = pages;
                menu.Selected = page;
                menu.Accent = item.Accent;
                menu.Invalidate();
                BuildHeader(item);
                foreach (var pair in settingBoxes) typed[pair.Key] = pair.Value.Text;
                settingBoxes.Clear();
                signature = Signature();
                int scroll = pageChanged ? 0 : -content.AutoScrollPosition.Y;
                // Controls are placed at unscrolled positions, and a focused control that goes away would
                // make the panel scroll to the next one; the old position is restored at the end.
                ActiveControl = null;
                content.AutoScrollPosition = Point.Empty;
                content.SuspendLayout();
                var old = new Control[content.Controls.Count];
                content.Controls.CopyTo(old, 0);
                content.Controls.Clear();
                foreach (var control in old)
                {
                    var picture = control as PictureBox;
                    if (picture != null && picture.Image != null) picture.Image.Dispose();
                    control.Dispose();
                }
                Text = item.Profile.name + " · Game settings";
                y = Pad;

                switch (page)
                {
                    case "play": AddPlay(item); break;
                    case "player": AddPlayerSettings(item); break;
                    case "files": AddGameFiles(item); break;
                    case "downloads": AddDownloads(item); break;
                    case "patches": AddPatchNotes(item, patches); break;
                    case "news": AddNews(item); break;
                    case "library": AddCover(item); AddShortcut(item); break;
                    default: AddReport(item); if (item.Profile.credits != null) AddCredits(item); break;
                }
                // Room under the last section; a dummy control makes the panel scroll that far.
                content.Controls.Add(new Panel { Bounds = new Rectangle(Pad, y, 1, Pad), BackColor = content.BackColor });
                content.ResumeLayout();
                content.AutoScrollPosition = new Point(0, scroll);
            }

            // ----- Sections ------------------------------------------------------------------

            void BuildHeader(LibraryItem item)
            {
                var old = new Control[header.Controls.Count];
                header.Controls.CopyTo(old, 0);
                header.Controls.Clear();
                foreach (var control in old)
                {
                    var picture = control as PictureBox;
                    if (picture != null && picture.Image != null) picture.Image.Dispose();
                    control.Dispose();
                }
                int h = Ui.S(72), w = h * 2 / 3, top = (header.Height - h) / 2, x = Ui.S(20);
                // A private copy: the launcher's poster cache is cleared whenever the library reloads.
                var poster = new Bitmap(owner.Poster(item, w, h, false));
                header.Controls.Add(new PictureBox { Image = poster, SizeMode = PictureBoxSizeMode.StretchImage, Bounds = new Rectangle(x, top, w, h) });
                x += w + Ui.S(16);
                header.Controls.Add(new Label { Text = item.Profile.name, Font = Ui.HeavyFont(16f), AutoSize = true, Location = new Point(x - Ui.S(3), top + Ui.S(6)), BackColor = Color.Transparent });
                header.Controls.Add(new Label {
                    Text = (string.IsNullOrWhiteSpace(item.Profile.system) ? "" : item.Profile.system.ToUpperInvariant() + "   ") + "● " + Ui.StateTitle(item),
                    ForeColor = item.State == GameState.Ready ? Ui.Green : Ui.Amber, AutoSize = true, Location = new Point(x, top + Ui.S(42)),
                    Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold), BackColor = Color.Transparent
                });
            }

            // Play: how the game starts (resolution, frame rate, with or without the update).
            void AddPlay(LibraryItem item)
            {
                Heading("Play", "Used every time you press Play. Change them any time.");
                // A choice that needs a newer download says so once, with the way there.
                var problems = owner.Choices(item.Profile).Select(c => owner.ChoiceProblem(item, c)).Where(t => t != null).Distinct().ToList();
                foreach (var problem in problems) Value(problem, Ui.Amber);
                if (problems.Count > 0 && owner.FeedUrl(item.Profile) != null)
                    PlaceButtons(new[] { Button("Go to Downloads", ButtonKind.Secondary, item.Accent, delegate { page = "downloads"; Rebuild(true); }) }, false);
                if (problems.Count > 0) y += Ui.S(8);
                if (owner.Choices(item.Profile).Any()) AddChoices(item);
                if (owner.Toggles(item.Profile).Any()) { y += Ui.S(6); AddToggles(item); }
            }

            // Who makes the runtime and who runs the online service ("credits" in the profile).
            void AddCredits(LibraryItem item)
            {
                var credits = item.Profile.credits;
                Heading("Who makes it", credits.summary);
                var logo = owner.CreditsLogo(item.Profile);
                if (logo != null && logo.Height > 0)
                {
                    int h = Ui.S(46), w = Math.Min(ContentWidth, h * logo.Width / logo.Height);
                    h = w * logo.Height / logo.Width;
                    content.Controls.Add(new PictureBox { Image = new Bitmap(logo), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(Pad, y, w, h), BackColor = Color.Transparent });
                    y += h + Ui.S(12);
                }
                var links = new List<FlatButton>();
                if (credits.lines != null)
                    foreach (var line in credits.lines)
                    {
                        if (line == null) continue;
                        if (!string.IsNullOrWhiteSpace(line.text))
                            Value((string.IsNullOrWhiteSpace(line.label) ? "" : line.label + ": ") + line.text, Ui.Muted);
                        string url = line.url;
                        if (!string.IsNullOrWhiteSpace(url) && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                            links.Add(Button(string.IsNullOrWhiteSpace(line.link) ? url : line.link, ButtonKind.Ghost, item.Accent,
                                delegate { try { System.Diagnostics.Process.Start(url); } catch { } }));
                    }
                PlaceButtons(links.ToArray(), false);
            }

            void AddGameFiles(LibraryItem item)
            {
                var app = item.Profile.app_install;
                Heading(string.IsNullOrWhiteSpace(item.Profile.location_title) ? "Game files" : item.Profile.location_title,
                    string.IsNullOrWhiteSpace(item.Profile.location_description)
                        ? "Where your copy of " + item.Profile.name + " is. You supply the base game." : item.Profile.location_description);
                string relative = MainForm.GameFileRelative(item.Profile);
                if (item.GameFound)
                {
                    Value(item.Root, Ui.Text);
                    string version = owner.GameVersionText(item);
                    if (version != null) Value(version, Ui.Muted);
                    Value(owner.HasSavedLocation(item.Profile) ? "Chosen by you." : "Found automatically.", Ui.Dim);
                }
                else
                {
                    if (app != null)
                        Value("Not found yet. Install " + app.name + ", or select" +
                            (relative != null ? " " + Path.GetFileName(relative) + " or the folder that contains it." : " its folder."), Ui.Amber);
                    else
                    Value("Not found yet." + (owner.CanInstallFromPackage(item.Profile) ? " Install it from your .pkg files, or select" : " Select") +
                        (relative != null ? " the game's " + Path.GetFileName(relative) + " or the folder that contains it." : " the game folder."), Ui.Amber);
                }
                var buttons = new List<FlatButton>();
                if (app != null && !item.GameFound)
                {
                    var install = Button("Install " + app.name + "…", ButtonKind.Primary, item.Accent, delegate { if (owner.InstallApp(Item)) Close(); });
                    install.Enabled = owner.installing == null;
                    buttons.Add(install);
                }
                if (owner.CanInstallFromPackage(item.Profile))
                {
                    var install = Button("Install from .pkg files…", item.GameFound ? ButtonKind.Secondary : ButtonKind.Primary, item.Accent,
                        delegate { if (owner.InstallFromPackage(Item)) Close(); });
                    install.Enabled = owner.installing == null;
                    buttons.Add(install);
                }
                if (relative != null)
                    buttons.Add(Button("Select " + Path.GetFileName(relative) + "…", item.GameFound || owner.CanInstallFromPackage(item.Profile) || app != null ? ButtonKind.Secondary : ButtonKind.Primary, item.Accent,
                        delegate { owner.ChooseGameFile(Item); }));
                buttons.Add(Button("Select folder…", ButtonKind.Secondary, item.Accent, delegate { owner.ChooseGameFolder(Item); }));
                if (owner.HasSavedLocation(item.Profile))
                    buttons.Add(Button("Use automatic detection", ButtonKind.Secondary, item.Accent, delegate { owner.ResetGameLocation(Item); }));
                if (item.GameFound)
                    buttons.Add(Button("Open folder", ButtonKind.Ghost, item.Accent, delegate { owner.OpenGameFolder(Item); }));
                PlaceButtons(buttons.ToArray(), false);
            }

            void AddToggles(LibraryItem item)
            {
                foreach (var toggle in owner.Toggles(item.Profile))
                {
                    bool available = owner.ToggleAvailable(item, toggle);
                    var captured = toggle;
                    var box = new CheckBox {
                        Text = toggle.label ?? toggle.id, Checked = owner.ToggleValue(item.Profile, toggle), Enabled = available,
                        AutoSize = true, Location = new Point(Pad, y), ForeColor = available ? Ui.Text : Ui.Dim,
                        FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold)
                    };
                    box.CheckedChanged += delegate { owner.SetToggle(Item, captured, box.Checked); };
                    content.Controls.Add(box);
                    bool update = string.Equals(toggle.requires, "game_update", StringComparison.OrdinalIgnoreCase);
                    string description = toggle.description ?? "";
                    if (update)
                        description += (description.Length > 0 ? " " : "") + "The base game is enough to play. To use an update, put it next to the game in a folder with the same name plus \"-UPDATE\"" +
                            (owner.CanInstallFromPackage(item.Profile) ? ", or install it from its .pkg file under Game files." : ".");
                    InfoMark("toggle:" + toggle.id, description, box);
                    if (description.Length > 0) tips.SetToolTip(box, description);
                    y += box.PreferredSize.Height + Ui.S(4);
                    if (!available && update) Value("No update was found next to the game, so the base game is used.", Ui.Muted);
                    if (expanded.Contains("toggle:" + toggle.id) && description.Length > 0) Note(description);
                    y += Ui.S(6);
                }
            }

            bool checkingPreview;
            string previewStatus;

            List<string> previewTags = new List<string>();
            string previewStable, selectedPreview;

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                if (page == "downloads") Rebuild();
            }

            void OpenPreview(GameProfile profile, PackageFeed stable, string runtime)
            {
                using (var dialog = new OpenFileDialog {
                    Title = "Choose a trusted CrossCrease prerelease feed",
                    Filter = "CrossCrease feed (*-feed.json)|*-feed.json",
                    InitialDirectory = AppDomain.CurrentDomain.BaseDirectory
                })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        CheckPreview(profile, stable, runtime, null, dialog.FileName);
            }

            void CheckPreview(GameProfile profile, PackageFeed stable, string runtime, string tag = null, string path = null)
            {
                checkingPreview = true;
                previewStatus = null;
                if (tag == null && path == null) previewStable = stable.release;
                Rebuild();
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    PackageFeed preview = null;
                    string failure = null;
                    List<string> tags = null;
                    try
                    {
                        if (path != null) preview = owner.packages.LocalPreview(path, profile.id, runtime);
                        else if (tag != null) preview = owner.packages.FetchPreview(profile.package_feed, profile.id, tag);
                        else tags = owner.packages.FetchPreviewTags(profile.package_feed);
                    }
                    catch (Exception ex) { failure = FriendlyError(ex); }
                    owner.SafeInvoke(delegate
                    {
                        if (IsDisposed || !Visible) return;
                        checkingPreview = false;
                        PackageFeed current;
                        if (!owner.feeds.TryGetValue(profile.id, out current) || current.release != stable.release)
                            previewStatus = "The release list changed. Check again.";
                        else if (failure != null) previewStatus = "Could not check prereleases. " + failure;
                        else if (tags != null)
                        {
                            previewTags = tags.FindAll(delegate(string version) {
                                return MeetsMinimum(profile, runtime, version.Substring(1));
                            });
                            if (!previewTags.Contains(selectedPreview)) selectedPreview = previewTags.FirstOrDefault();
                        }
                        else if (path != null && PackageStore.CompareVersions(preview.release, stable.release) <= 0)
                            previewStatus = "This test build has been superseded by stable " + stable.release + ".";
                        else if (owner.LauncherTooOld(preview))
                            previewStatus = "Update the launcher to " + preview.minimum_launcher + " or later to try this prerelease.";
                        else if (preview.Find(runtime) == null || preview.Find(runtime).version != preview.release ||
                                 !MeetsMinimum(profile, runtime, preview.release))
                            previewStatus = "This prerelease has no compatible runtime.";
                        else if (PackageStore.CompareVersions(preview.release, owner.packages.InstalledVersion(profile.id, runtime)) == 0)
                            previewStatus = "This prerelease is already installed.";
                        else if (owner.installing == null && Item != null)
                        {
                            string older = PackageStore.CompareVersions(preview.release, stable.release) < 0
                                ? "This build predates stable " + stable.release + " and may lack recent fixes.\n\n" : "";
                            string message = older + (path == null ? "" : "Only install local builds from a source you trust.\n" + path + "\n\n") +
                                "Install " + profile.name + " runtime " + preview.release + " for testing?\n\n" +
                                "Prereleases may crash or have online compatibility issues. You can return to stable here. Your saves and settings are kept.";
                            if (MessageBox.Show(this, message, "Try prerelease", MessageBoxButtons.YesNo,
                                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                                owner.InstallPackages(Item, new[] { runtime }, preview);
                        }
                        if (!IsDisposed) Rebuild();
                    });
                });
            }

            void AddDownloads(LibraryItem item)
            {
                var profile = item.Profile;
                Heading("Downloads", "What CrossCrease installs to run the game. Updating keeps your saves.");
                PackageFeed feed;
                owner.feeds.TryGetValue(profile.id, out feed);
                var missing = new List<string>();
                var updates = new List<string>();
                var rollbacks = new List<KeyValuePair<string, string>>();
                foreach (var id in owner.AllPackageIds(profile))
                {
                    var offered = feed != null ? feed.Find(id) : null;
                    string name = offered != null && !string.IsNullOrWhiteSpace(offered.name) ? offered.name : id;
                    string installed = owner.packages.InstalledVersion(profile.id, id);
                    string line;
                    Color color = Ui.Text;
                    if (installed == null)
                    {
                        missing.Add(id);
                        line = name + ": not installed";
                        color = Ui.Muted;
                    }
                    else if (offered != null && PackageStore.CompareVersions(offered.version, installed) > 0)
                    {
                        updates.Add(id);
                        line = name + ": " + installed + " installed, " + offered.version + " available";
                        color = Ui.Blue;
                    }
                    else if (installed.Contains("-")) line = name + ": " + installed + " installed (prerelease)";
                    else line = name + ": " + installed + " installed" + (offered != null ? " (latest)" : "");
                    string kept = owner.packages.PreviousVersion(profile.id, id);
                    if (installed != null && kept != null && MainForm.MeetsMinimum(profile, id, kept))
                    {
                        line += " · " + kept + " kept for rollback";
                        rollbacks.Add(new KeyValuePair<string, string>(id, name + " " + kept));
                    }
                    Value(line, color);
                }

                string error;
                if (owner.IsInstalling(item)) Value(owner.installing.Phase + "  " + owner.installing.Detail, Ui.Blue);
                else if (owner.checkingFeeds) Value("Checking for updates…", Ui.Dim);
                else if (owner.feedErrors.TryGetValue(profile.id, out error)) Value(error, Ui.Amber);
                else if (feed != null) Value("Latest release: " + feed.release + (string.IsNullOrWhiteSpace(feed.published) ? "" : " (" + feed.published + ")"), Ui.Dim);

                bool busy = owner.installing != null;
                var buttons = new List<FlatButton>();
                if (feed != null && missing.Count > 0)
                {
                    var b = Button(MainForm.WithSize("Download", owner.DownloadSize(feed, missing)), ButtonKind.Primary, item.Accent,
                        delegate { owner.InstallPackages(Item, missing); });
                    b.Enabled = !busy;
                    buttons.Add(b);
                }
                if (feed != null && updates.Count > 0)
                {
                    var b = Button(MainForm.WithSize("Update", owner.DownloadSize(feed, updates)), ButtonKind.Primary, item.Accent,
                        delegate { owner.InstallPackages(Item, updates); });
                    b.Enabled = !busy;
                    buttons.Add(b);
                }
                foreach (var rollback in rollbacks)
                {
                    var target = rollback;
                    var b = Button("Roll back to " + target.Value.Substring(target.Value.LastIndexOf(' ') + 1), ButtonKind.Secondary, item.Accent,
                        delegate { owner.RollBackPackage(Item, target.Key); });
                    b.Enabled = !busy;
                    buttons.Add(b);
                }
                var check = Button("Check for updates", ButtonKind.Secondary, item.Accent, delegate { owner.BeginUpdateCheck(); });
                check.Enabled = !busy && !owner.checkingFeeds;
                buttons.Add(check);
                if (owner.packages.HasPackages(profile.id))
                {
                    var remove = Button("Remove downloads…", ButtonKind.Secondary, item.Accent, delegate { owner.RemoveDownloads(Item); });
                    remove.Enabled = !busy;
                    buttons.Add(remove);
                }
                string dataFolder = owner.packages.GameDirectory(profile.id);
                if (Directory.Exists(dataFolder))
                    buttons.Add(Button("Open saves & data folder", ButtonKind.Ghost, item.Accent, delegate { owner.OpenFolder(dataFolder); }));
                PlaceButtons(buttons.ToArray(), false);

                var gameUpdate = owner.AvailableGameUpdate(item);
                if (gameUpdate == null && item.NeedsGameUpdate) Heading("Game update required", MissingGameUpdate(item));
                if (gameUpdate != null)
                {
                    Heading("Game update", owner.GameVersionText(item) + " → " + gameUpdate.version);
                    var download = Button(MainForm.WithSize("Update game…", gameUpdate.size), ButtonKind.Primary, item.Accent,
                        delegate { if (owner.BeginGameUpdate(Item)) Close(); });
                    download.Enabled = !busy;
                    PlaceButtons(new[] { download }, false);
                }

                var token = PackageToken.Match(profile.executable ?? "");
                if (!token.Success || !PackageStore.SupportsPreviews(profile.package_feed) ||
                    !string.IsNullOrWhiteSpace(profile.package_feed_format) || owner.FeedUrl(profile) != profile.package_feed) return;
                string runtime = token.Groups[1].Value;
                string active = owner.packages.InstalledVersion(profile.id, runtime);
                Heading("Runtime prereleases", "Try a test build for this game only. Normal update checks still follow stable releases.");
                bool ready = !busy && !owner.checkingFeeds && !checkingPreview && feed != null && !feed.prerelease &&
                    feed.game == profile.id && feed.Find(runtime) != null && !string.IsNullOrWhiteSpace(feed.release);
                var versions = new ComboBox {
                    DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                    Location = new Point(Pad, y + Ui.S(4)), Width = ContentWidth,
                    BackColor = Color.FromArgb(38, 42, 50), ForeColor = Ui.Text,
                    AccessibleName = "Runtime prerelease", MaxDropDownItems = 10, IntegralHeight = true
                };
                foreach (var tag in previewTags)
                    versions.Items.Add(tag + (tag.Substring(1) == active ? " (installed)" : ""));
                if (versions.Items.Count == 0)
                    versions.Items.Add(checkingPreview ? "Checking prereleases…" :
                        feed == null ? "Waiting for stable release information…" :
                        previewStatus != null ? "Prereleases unavailable" : "No compatible prereleases");
                versions.Enabled = ready && previewTags.Count > 0;
                versions.SelectedIndex = Math.Max(0, previewTags.IndexOf(selectedPreview));
                selectedPreview = previewTags.Count == 0 ? null : previewTags[versions.SelectedIndex];
                content.Controls.Add(versions);
                y = versions.Bottom + Ui.S(4);
                var install = Button("Install selected", ButtonKind.Primary, item.Accent,
                    delegate { CheckPreview(profile, feed, runtime, selectedPreview); });
                install.Enabled = ready && selectedPreview != null && selectedPreview.Substring(1) != active;
                versions.SelectedIndexChanged += delegate {
                    if (versions.SelectedIndex < 0 || versions.SelectedIndex >= previewTags.Count) return;
                    selectedPreview = previewTags[versions.SelectedIndex];
                    install.Enabled = ready && selectedPreview.Substring(1) != active;
                };
                var preview = Button("Refresh list", ButtonKind.Secondary,
                    item.Accent, delegate { CheckPreview(profile, feed, runtime); });
                preview.Enabled = ready;
                var local = Button("Open local feed…", ButtonKind.Secondary, item.Accent,
                    delegate { OpenPreview(profile, feed, runtime); });
                local.Enabled = ready;
                var actions = new List<FlatButton> { install, preview, local };
                if (active != null && active.Contains("-") && feed != null && feed.Find(runtime) != null && !feed.prerelease)
                {
                    var restore = Button("Return to stable " + feed.Find(runtime).version, ButtonKind.Secondary, item.Accent,
                        delegate { owner.InstallPackages(Item, new[] { runtime }, feed); });
                    restore.Enabled = ready && MeetsMinimum(profile, runtime, feed.Find(runtime).version);
                    actions.Add(restore);
                }
                PlaceButtons(actions.ToArray(), false);
                if (Visible && ready && previewStable != feed.release)
                {
                    previewStable = feed.release;
                    BeginInvoke(new MethodInvoker(delegate {
                        if (!IsDisposed && Visible && page == "downloads" && !checkingPreview)
                            CheckPreview(profile, feed, runtime);
                        else if (!checkingPreview) previewStable = null;
                    }));
                }
                if (previewStatus != null) Value(previewStatus, Ui.Dim);
            }

            void AddPatchNotes(LibraryItem item, List<KeyValuePair<string, string[]>> patches)
            {
                Heading("Official PS4 game patch notes", owner.GameVersionText(item));
                if (latestPatch != patches[0].Key)
                {
                    latestPatch = patches[0].Key;
                    expanded.Add("patch:" + latestPatch);
                }
                foreach (var entry in patches)
                {
                    string key = "patch:" + entry.Key;
                    bool open = expanded.Contains(key);
                    string title = "Version " + entry.Key;
                    var row = new System.Windows.Forms.Button {
                        Name = key, Text = (open ? "−    " : "+    ") + title,
                        AccessibleName = title + (open ? ", expanded" : ", collapsed"),
                        TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat,
                        ForeColor = Ui.Text, BackColor = open ? Color.FromArgb(43, 50, 62) : Color.FromArgb(32, 37, 46),
                        Padding = new Padding(Ui.S(10), 0, 0, 0), Cursor = Cursors.Hand,
                        Bounds = new Rectangle(Pad, y, ContentWidth, Ui.S(32))
                    };
                    row.FlatAppearance.BorderSize = 0;
                    row.FlatAppearance.MouseOverBackColor = Color.FromArgb(53, 61, 75);
                    row.Click += delegate
                    {
                        if (!expanded.Remove(key)) expanded.Add(key);
                        Rebuild();
                        var current = content.Controls[key];
                        if (current == null) return;
                        current.Focus();
                        if (!open && current.Top > content.ClientSize.Height / 2)
                            content.AutoScrollPosition = new Point(0, current.Top - content.AutoScrollPosition.Y - Ui.S(8));
                    };
                    content.Controls.Add(row);
                    y += row.Height + Ui.S(4);
                    if (open)
                    {
                        Value(string.Join(Environment.NewLine, entry.Value), Ui.Muted);
                        y += Ui.S(6);
                    }
                }
            }

            // What's new: every listed release of the game's runtime, newest first, with the installed one marked.
            void AddNews(LibraryItem item)
            {
                var profile = item.Profile;
                var app = profile.app_install;
                string runtime = app != null ? app.name : string.IsNullOrWhiteSpace(profile.runtime_name) ? profile.name + " runtime" : profile.runtime_name;
                Heading(app == null ? "CrossCrease runtime notes" : "What's new", "What each release of " + (app != null ? runtime : "the " + runtime) + " changed.");
                var notes = owner.ReleaseNotesFor(item);
                string releases = ReleaseNotes.ReleasesPage(MainForm.RuntimeFeed(profile));
                string installed = owner.InstalledRuntimeVersion(item);
                if (notes.Count == 0)
                    Value(owner.checkingFeeds ? "Loading…" : "The release notes could not be loaded. Check your internet connection, then open this page again.", Ui.Muted);

                foreach (var note in notes)
                {
                    int order = installed == null ? 0 : PackageStore.CompareVersions(note.version, installed);
                    var version = new Label { Text = note.version, Font = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold), AutoSize = true,
                        Location = new Point(Pad, y), UseMnemonic = false };
                    content.Controls.Add(version);
                    int x = Pad + version.PreferredWidth + Ui.S(6);
                    if (installed != null && order >= 0)
                        x = Mark(order == 0 ? "● Installed" : "● Not installed yet", order == 0 ? Ui.Green : Ui.Blue, x);
                    string date = ReleaseNotes.DateText(note.date);
                    if (date.Length > 0) Mark(date, Ui.Dim, x);
                    if (releases != null)
                    {
                        string url = releases + "/tag/v" + Uri.EscapeDataString(note.version);
                        var details = new LinkLabel { Text = "Details ↗", AutoSize = true, Font = new Font("Segoe UI", 9f), LinkColor = Ui.Dim,
                            ActiveLinkColor = Ui.Text, LinkBehavior = LinkBehavior.HoverUnderline, AccessibleName = "Details of release " + note.version };
                        details.Location = new Point(Pad + ContentWidth - details.PreferredWidth, y + Ui.S(2));
                        details.LinkClicked += delegate { Open(url); };
                        content.Controls.Add(details);
                    }
                    y += version.PreferredHeight + Ui.S(2);
                    Value(note.summary.Trim(), order > 0 && installed != null ? Ui.Text : Ui.Muted);
                    y += Ui.S(10);
                }

                var buttons = new List<FlatButton>();
                if (releases != null) buttons.Add(Button("All releases on GitHub", ButtonKind.Ghost, item.Accent, delegate { Open(releases); }));
                string changelog = profile.changelog_url;
                if (!string.IsNullOrWhiteSpace(changelog) && changelog.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    buttons.Add(Button("Server and launcher changes", ButtonKind.Ghost, item.Accent, delegate { Open(changelog); }));
                PlaceButtons(buttons.ToArray(), false);
            }

            // A small coloured note after a release's version; returns where the next one starts.
            int Mark(string text, Color color, int x)
            {
                var label = new Label { Text = text, ForeColor = color, AutoSize = true, Font = new Font("Segoe UI", 9f), Location = new Point(x, y + Ui.S(2)) };
                content.Controls.Add(label);
                return x + label.PreferredWidth + Ui.S(8);
            }

            static void Open(string url) { try { System.Diagnostics.Process.Start(url); } catch { } }

            void AddPlayerSettings(LibraryItem item)
            {
                var profile = item.Profile;
                Heading("Player", "Who you are when you play online.");
                var saved = owner.LoadSettings(profile);
                bool showAdvanced = expanded.Contains("advanced"), advancedShown = false;
                foreach (var setting in profile.settings)
                {
                    if (setting.advanced && !advancedShown)
                    {
                        // Rarely changed values sit behind one quiet line.
                        advancedShown = true;
                        var toggle = new Label { Text = (showAdvanced ? "▾ " : "▸ ") + "Advanced", AutoSize = true, Cursor = Cursors.Hand, ForeColor = Ui.Muted,
                            Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold), Location = new Point(Pad, y), BackColor = Color.Transparent };
                        toggle.MouseEnter += delegate { toggle.ForeColor = Ui.Text; };
                        toggle.MouseLeave += delegate { toggle.ForeColor = Ui.Muted; };
                        toggle.Click += delegate { if (!expanded.Remove("advanced")) expanded.Add("advanced"); Rebuild(); };
                        content.Controls.Add(toggle);
                        y += Ui.S(30);
                    }
                    if (setting.advanced && !showAdvanced) continue;
                    content.Controls.Add(new Label { Text = setting.label ?? setting.id, Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold), AutoSize = true, Location = new Point(Pad, y) });
                    y += Ui.S(24);
                    if (!string.IsNullOrWhiteSpace(setting.description)) Value(setting.description, Ui.Muted);
                    string value;
                    if (!typed.TryGetValue(setting.id, out value) && !saved.TryGetValue(setting.id, out value)) value = setting.@default ?? "";
                    var box = new SettingTextBox {
                        Text = value, Location = new Point(Pad, y), Width = Ui.S(320),
                        BackColor = Color.FromArgb(38, 42, 50), ForeColor = Ui.Text, BorderStyle = BorderStyle.FixedSingle,
                        Secret = setting.secret,
                        AccessibleName = setting.label ?? setting.id
                    };
                    settingBoxes[setting.id] = box;
                    content.Controls.Add(box);
                    y += box.Height + Ui.S(14);
                }
                if (settingsMessage != null) Value(settingsMessage, settingsMessageIsError ? Ui.Amber : Ui.Green);
                PlaceButtons(new[] { Button("Save", ButtonKind.Primary, item.Accent, delegate { SavePlayerSettings(); }) }, false);
            }

            void SavePlayerSettings()
            {
                var item = Item;
                if (item == null) return;
                var before = owner.LoadSettings(item.Profile);
                var values = owner.LoadSettings(item.Profile);
                foreach (var setting in item.Profile.settings)
                {
                    TextBox box;
                    if (!settingBoxes.TryGetValue(setting.id, out box)) continue;
                    string value = setting.secret ? box.Text : box.Text.Trim();
                    if (!MainForm.SettingValid(setting, value))
                    {
                        settingsMessage = (setting.label ?? setting.id) + " is not valid." + (string.IsNullOrWhiteSpace(setting.description) ? "" : " " + setting.description);
                        settingsMessageIsError = true;
                        Rebuild();
                        return;
                    }
                    values[setting.id] = value;
                }
                string changeMessage;
                if (!owner.ConfirmSettingChanges(item, before, values, out changeMessage)) return;
                try
                {
                    owner.SaveSettings(item.Profile, values);
                    typed.Clear();
                    foreach (var pair in settingBoxes) typed[pair.Key] = pair.Value.Text.Trim();
                    settingsMessage = changeMessage != null ? changeMessage + " Saved." : "Saved.";
                    settingsMessageIsError = false;
                }
                catch (Exception ex) { settingsMessage = ex.Message; settingsMessageIsError = true; }
                Rebuild();
            }

            void AddChoices(LibraryItem item)
            {
                foreach (var choice in owner.Choices(item.Profile))
                {
                    string problem = owner.ChoiceProblem(item, choice);
                    // One row: the name (with ⓘ for its explanation) on the left, the menu on the right.
                    int rowTop = y + Ui.S(4);
                    var name = new Label { Text = choice.label ?? choice.id, Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold), AutoSize = true,
                        Location = new Point(Pad, rowTop + Ui.S(3)), ForeColor = problem == null ? Ui.Text : Ui.Dim };
                    content.Controls.Add(name);
                    InfoMark(choice.id, choice.description, name);
                    var current = owner.EffectiveChoice(item, choice);
                    var box = new ComboBox {
                        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Location = new Point(Pad + Ui.S(210), rowTop), Width = ContentWidth - Ui.S(210),
                        BackColor = Color.FromArgb(38, 42, 50), ForeColor = Ui.Text, Enabled = problem == null, AccessibleName = choice.label ?? choice.id
                    };
                    var shown = new List<LaunchChoiceOption>();
                    var unavailable = new List<string>();
                    foreach (var option in choice.options)
                    {
                        if (option == null || string.IsNullOrWhiteSpace(option.value)) continue;
                        string optionProblem = problem == null ? owner.OptionProblem(item, option) : null;
                        if (optionProblem != null) { unavailable.Add(optionProblem); continue; }
                        shown.Add(option);
                        box.Items.Add(option.label ?? option.value);
                        if (option == current) box.SelectedIndex = box.Items.Count - 1;
                    }
                    var captured = choice;
                    box.SelectionChangeCommitted += delegate
                    {
                        if (box.SelectedIndex < 0) return;
                        owner.SetChoice(Item, captured, shown[box.SelectedIndex]);
                    };
                    content.Controls.Add(box);
                    if (!string.IsNullOrWhiteSpace(choice.description)) tips.SetToolTip(box, choice.description);
                    y = rowTop + box.Height + Ui.S(8);
                    if (expanded.Contains(choice.id) && !string.IsNullOrWhiteSpace(choice.description)) { Note(choice.description); y += Ui.S(4); }
                    foreach (var text in unavailable.Distinct()) Value(text, Ui.Amber);
                    y += Ui.S(4);
                }
            }

            void AddCover(LibraryItem item)
            {
                bool custom = owner.UserCoverPath(item.Profile) != null;
                string downloaded = owner.DownloadedCoverDescription(item.Profile);
                Heading("Cover", "The picture shown in your library. Kept on this PC only.");
                Value(custom ? "Using your own image." : downloaded != null ? "Using " + downloaded + "." : "Using the CrossCrease cover.", Ui.Muted);
                var buttons = new List<FlatButton> { Button("Choose image…", ButtonKind.Secondary, item.Accent, delegate { owner.ChooseCover(Item); }) };
                if (custom) buttons.Add(Button("Reset cover", ButtonKind.Secondary, item.Accent, delegate { owner.ResetCover(Item); }));
                PlaceButtons(buttons.ToArray(), false);
            }

            void AddShortcut(LibraryItem item)
            {
                var existing = owner.ExistingShortcuts(item.Profile);
                Heading("Shortcut", "Start " + item.Profile.name + " straight from the desktop or the Start menu.");
                if (existing.Count > 0) foreach (var link in existing) Value(link, Ui.Muted);
                else Value("No shortcut yet.", Ui.Muted);
                PlaceButtons(new[] { Button(existing.Count > 0 ? "Update shortcut…" : "Create shortcut…", ButtonKind.Secondary, item.Accent,
                    delegate { owner.ShowShortcutDialog(Item, false); Rebuild(); }) }, false);
            }

            void AddReport(LibraryItem item)
            {
                Heading("Help", "Something not working in " + item.Profile.name + "? Send the CrossCrease team a short report. You see everything before it is sent.");
                PlaceButtons(new[] { Button("Report a problem…", ButtonKind.Secondary, item.Accent, delegate { owner.ShowReportDialog(Item, null, null); }) }, false);
            }

            // ----- Layout helpers --------------------------------------------------------------

            // A small ⓘ after a label: hover shows the explanation, a click opens it under the row.
            void InfoMark(string key, string description, Control after)
            {
                if (string.IsNullOrWhiteSpace(description)) return;
                bool open = expanded.Contains(key);
                var mark = new Label {
                    Text = open ? "ⓘ Hide" : "ⓘ", AutoSize = true, Cursor = Cursors.Hand, BackColor = Color.Transparent,
                    ForeColor = open ? Ui.Muted : Ui.Dim, Font = new Font("Segoe UI", 10f),
                    Location = new Point(after.Left + after.PreferredSize.Width + Ui.S(4), after.Top + (after.PreferredSize.Height - Ui.S(20)) / 2), AccessibleName = "About this"
                };
                tips.SetToolTip(mark, open ? "Hide the explanation" : description);
                mark.MouseEnter += delegate { mark.ForeColor = Ui.Text; };
                mark.MouseLeave += delegate { mark.ForeColor = open ? Ui.Muted : Ui.Dim; };
                mark.Click += delegate { if (!expanded.Remove(key)) expanded.Add(key); Rebuild(); };
                content.Controls.Add(mark);
                tips.SetToolTip(after, description);
            }

            void Heading(string title, string description)
            {
                if (y > Pad)
                {
                    y += Ui.S(14);
                    content.Controls.Add(new Panel { BackColor = Color.FromArgb(40, 45, 54), Bounds = new Rectangle(Pad, y, ContentWidth, Math.Max(1, Ui.S(1))) });
                    y += Ui.S(16);
                }
                else y = Ui.S(22);
                content.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI", 12.5f, FontStyle.Bold), AutoSize = true, Location = new Point(Pad - Ui.S(2), y) });
                y += Ui.S(30);
                if (!string.IsNullOrWhiteSpace(description)) Value(description, Ui.Dim);
                y += Ui.S(4);
            }

            void Value(string text, Color color)
            {
                var label = new Label { Text = text, ForeColor = color, AutoSize = true, MaximumSize = new Size(ContentWidth, 0), Location = new Point(Pad, y), UseMnemonic = false };
                content.Controls.Add(label);
                y += label.PreferredHeight + Ui.S(4);
            }

            void Note(string text)
            {
                var label = new Label { Text = text, ForeColor = Ui.Dim, Font = new Font("Segoe UI", 9f), AutoSize = true, MaximumSize = new Size(ContentWidth, 0), Location = new Point(Pad, y) };
                content.Controls.Add(label);
                y += label.PreferredHeight + Ui.S(4);
            }

            FlatButton Button(string text, ButtonKind kind, Color accent, EventHandler click)
            {
                var button = new FlatButton { Kind = kind, Accent = accent, Text = text, Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold) };
                button.Click += click;
                return button;
            }

            void PlaceButtons(FlatButton[] buttons, bool alignRight)
            {
                if (buttons.Length == 0) return;
                y += Ui.S(6);
                int h = Ui.S(36), gap = Ui.S(8), x = Pad;
                if (alignRight)
                {
                    int total = 0;
                    foreach (var b in buttons) total += Math.Max(Ui.S(110), b.PreferredWidth()) + gap;
                    x = Pad + ContentWidth - total + gap;
                }
                foreach (var button in buttons)
                {
                    int w = Math.Max(alignRight ? Ui.S(110) : 0, button.PreferredWidth());
                    if (!alignRight && x > Pad && x + w > Pad + ContentWidth) { x = Pad; y += h + gap; }
                    button.SetBounds(x, y, w, h);
                    content.Controls.Add(button);
                    x += w + gap;
                }
                y += h + Ui.S(10);
            }
        }
    }

    // The menu on the left of Game settings: one row per page with where it stands ("Found on this
    // PC", "Up to date", the chosen resolution) and an amber dot when it needs attention.
    sealed class SettingsMenu : Control
    {
        public sealed class Entry
        {
            public readonly string Key, Title, Detail;
            public bool Attention;
            public Entry(string key, string title, string detail) { Key = key; Title = title; Detail = detail ?? ""; }
        }

        public List<Entry> Entries = new List<Entry>();
        public string Selected;
        public Color Accent = Ui.Theme;
        public event Action<string> Chosen;
        int hovered = -1;
        readonly Font titleFont = new Font("Segoe UI Semibold", 10f, FontStyle.Bold), detailFont = new Font("Segoe UI", 8.5f);

        public SettingsMenu()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
        }

        // Fit all pages on short displays. Drop subtitles only when two lines cannot fit.
        int RowHeight
        {
            get
            {
                int available = (Height - Top0 * 2) / Math.Max(1, Entries.Count) - Ui.S(2);
                return Math.Max(1, Math.Min(Ui.S(54), available));
            }
        }
        int Top0 { get { return Ui.S(14); } }

        Rectangle Row(int i) { return new Rectangle(Ui.S(10), Top0 + i * (RowHeight + Ui.S(2)), Width - Ui.S(20), RowHeight); }

        int At(Point p)
        {
            for (int i = 0; i < Entries.Count; i++) if (Row(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            using (var line = new Pen(Color.FromArgb(40, 45, 54))) g.DrawLine(line, Width - 1, 0, Width - 1, Height);
            for (int i = 0; i < Entries.Count; i++)
            {
                var entry = Entries[i];
                var r = Row(i);
                bool selected = entry.Key == Selected;
                if (selected || i == hovered)
                    using (var fill = new SolidBrush(selected ? Color.FromArgb(34, 39, 48) : Color.FromArgb(26, 30, 37))) g.FillRectangle(fill, r);
                bool detail = r.Height >= Ui.S(42);
                int inset = Math.Min(Ui.S(10), r.Height / 4);
                if (selected)
                    using (var bar = new SolidBrush(Accent)) g.FillRectangle(bar, r.X, r.Y + inset, Ui.S(3), r.Height - 2 * inset);
                int x = r.X + Ui.S(16), right = r.Right - Ui.S(22);
                int titleY = r.Y + (r.Height - (detail ? Ui.S(38) : titleFont.Height)) / 2;
                TextRenderer.DrawText(g, entry.Title, titleFont, new Rectangle(x, titleY, right - x, Ui.S(22)), selected ? Ui.Text : Color.FromArgb(214, 219, 227),
                    TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (detail)
                    TextRenderer.DrawText(g, entry.Detail, detailFont, new Rectangle(x, titleY + Ui.S(21), right - x, Ui.S(18)), entry.Attention ? Ui.Amber : Ui.Dim,
                        TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (entry.Attention)
                {
                    int d = Ui.S(8);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    using (var dot = new SolidBrush(Ui.Amber)) g.FillEllipse(dot, r.Right - Ui.S(14) - d / 2, detail ? titleY + Ui.S(7) : r.Y + (r.Height - d) / 2, d, d);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                }
            }
            if (Focused)
            {
                int i = Entries.FindIndex(en => en.Key == Selected);
                if (i >= 0) ControlPaint.DrawFocusRectangle(g, Row(i));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = At(e.Location);
            if (i != hovered) { hovered = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int i = At(e.Location);
            if (i >= 0 && Chosen != null) Chosen(Entries[i].Key);
        }

        // Up and down move between pages when the menu has the keyboard (Tab to it).
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int i = Entries.FindIndex(en => en.Key == Selected);
            int next = e.KeyCode == Keys.Down ? i + 1 : e.KeyCode == Keys.Up ? i - 1 : i;
            if (next != i && next >= 0 && next < Entries.Count && Chosen != null) { e.Handled = true; Chosen(Entries[next].Key); }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { titleFont.Dispose(); detailFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
