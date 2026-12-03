using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace CrossCrease
{
    // One place for everything a player may want to change for a game: where its files are, the
    // CrossCrease downloads, player settings such as the online ID, and the cover image.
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

        void ShowGameSettings(LibraryItem item)
        {
            if (item == null || item.State == GameState.Planned || settingsWindow != null) return;
            using (settingsWindow = new GameSettingsWindow(this, item.Profile.id))
                settingsWindow.ShowDialog(this);
            settingsWindow = null;
            UpdateHero();
        }

        sealed class GameSettingsWindow : Form
        {
            readonly MainForm owner;
            readonly string profileId;
            readonly Panel content;
            readonly Timer watcher = new Timer { Interval = 250 };
            readonly Dictionary<string, TextBox> settingBoxes = new Dictionary<string, TextBox>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, string> typed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string signature, settingsMessage;
            bool settingsMessageIsError;
            int y;

            int Pad { get { return Ui.S(28); } }
            int ContentWidth { get { return Ui.S(600); } }

            public GameSettingsWindow(MainForm owner, string profileId)
            {
                this.owner = owner;
                this.profileId = profileId;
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
                Controls.Add(content);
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
                if (disposing) watcher.Dispose();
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
                return string.Join("|", parts.ToArray());
            }

            void Rebuild()
            {
                var item = Item;
                if (item == null) { Close(); return; }
                foreach (var pair in settingBoxes) typed[pair.Key] = pair.Value.Text;
                settingBoxes.Clear();
                signature = Signature();
                int scroll = -content.AutoScrollPosition.Y;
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

                AddHeader(item);
                if (item.Profile.credits != null) AddCredits(item);
                AddGameFiles(item);
                if (owner.FeedUrl(item.Profile) != null) AddDownloads(item);
                if (item.Profile.settings != null && item.Profile.settings.Length > 0) AddPlayerSettings(item);
                if (owner.Choices(item.Profile).Any()) AddChoices(item);
                AddCover(item);
                if (item.State != GameState.Planned) AddShortcut(item);
                if (item.State != GameState.Planned) AddReport(item);

                var close = new FlatButton { Kind = ButtonKind.Primary, Accent = item.Accent, Text = "Done" };
                PlaceButtons(new[] { close }, true);
                close.Click += delegate { Close(); };
                y += Pad;

                var screen = Screen.FromControl(owner).WorkingArea;
                ClientSize = new Size(ContentWidth + Pad * 2 + SystemInformation.VerticalScrollBarWidth, Math.Min(y, screen.Height * 85 / 100));
                content.ResumeLayout();
                content.AutoScrollPosition = new Point(0, scroll);
            }

            // ----- Sections ------------------------------------------------------------------

            void AddHeader(LibraryItem item)
            {
                int h = Ui.S(84), w = h * 2 / 3;
                // A private copy: the launcher's poster cache is cleared whenever the library reloads.
                var poster = new Bitmap(owner.Poster(item, w, h, false));
                var picture = new PictureBox { Image = poster, SizeMode = PictureBoxSizeMode.StretchImage, Bounds = new Rectangle(Pad, y, w, h) };
                content.Controls.Add(picture);
                int x = Pad + w + Ui.S(18);
                content.Controls.Add(new Label { Text = item.Profile.name, Font = Ui.HeavyFont(17f), AutoSize = true, Location = new Point(x - Ui.S(3), y + Ui.S(8)), BackColor = Color.Transparent });
                var state = new Label {
                    Text = (string.IsNullOrWhiteSpace(item.Profile.system) ? "" : item.Profile.system.ToUpperInvariant() + "   ") + "● " + Ui.StateTitle(item),
                    ForeColor = Ui.Muted, AutoSize = true, Location = new Point(x, y + Ui.S(46)), Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold)
                };
                content.Controls.Add(state);
                y += h + Ui.S(10);
            }

            // Who makes the runtime and who runs the online service ("credits" in the profile).
            void AddCredits(LibraryItem item)
            {
                var credits = item.Profile.credits;
                Heading("Runtime and online", credits.summary);
                var logo = owner.CreditsLogo(item.Profile);
                if (logo != null && logo.Height > 0)
                {
                    int h = Ui.S(30), w = Math.Min(ContentWidth, h * logo.Width / logo.Height);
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
                        ? "Where your copy of " + item.Profile.name + " is. CrossCrease never downloads game files." : item.Profile.location_description);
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
                AddToggles(item);
                // Only for games where the update is optional (a toggle chooses whether to start with it).
                if (owner.Toggles(item.Profile).Any(t => string.Equals(t.requires, "game_update", StringComparison.OrdinalIgnoreCase)) || owner.CanInstallFromPackage(item.Profile))
                Note("The base game is enough to play. An update is optional: put it next to the game in a folder with the same name plus \"-UPDATE\"" +
                    (owner.CanInstallFromPackage(item.Profile) ? ", or install it from its .pkg file." : "."));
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
                    y += box.PreferredSize.Height + Ui.S(4);
                    string description = toggle.description ?? "";
                    if (!available && string.Equals(toggle.requires, "game_update", StringComparison.OrdinalIgnoreCase))
                        description = "No update was found next to the game, so the base game is used." + (description.Length > 0 ? " " + description : "");
                    if (description.Length > 0) Note(description);
                    y += Ui.S(4);
                }
            }

            void AddDownloads(LibraryItem item)
            {
                var profile = item.Profile;
                Heading(profile.credits != null ? "Downloads" : "CrossCrease downloads", "The runtime and other files CrossCrease installs for this game. Updating keeps your saves.");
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
            }

            void AddPlayerSettings(LibraryItem item)
            {
                var profile = item.Profile;
                Heading("Player settings", "Used when you play, for example to connect online.");
                var saved = owner.LoadSettings(profile);
                foreach (var setting in profile.settings)
                {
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
                PlaceButtons(new[] { Button("Save player settings", ButtonKind.Secondary, item.Accent, delegate { SavePlayerSettings(); }) }, false);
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
                Heading("Game options", "Applied each time you press Play.");
                foreach (var choice in owner.Choices(item.Profile))
                {
                    string problem = owner.ChoiceProblem(item, choice);
                    content.Controls.Add(new Label { Text = choice.label ?? choice.id, Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold), AutoSize = true,
                        Location = new Point(Pad, y), ForeColor = problem == null ? Ui.Text : Ui.Dim });
                    y += Ui.S(26);
                    var current = owner.EffectiveChoice(item, choice);
                    var box = new ComboBox {
                        DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Location = new Point(Pad, y), Width = Ui.S(320),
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
                    y += box.Height + Ui.S(6);
                    if (!string.IsNullOrWhiteSpace(choice.description)) Note(choice.description);
                    if (problem != null) Value(problem, Ui.Amber);
                    foreach (var text in unavailable) Value(text, Ui.Amber);
                    y += Ui.S(6);
                }
            }

            void AddCover(LibraryItem item)
            {
                bool custom = owner.UserCoverPath(item.Profile) != null;
                string downloaded = owner.DownloadedCoverDescription(item.Profile);
                Heading("Cover", "The cover shown in the library. Covers are downloaded to and kept on this PC only.");
                Value(custom ? "Using your own image." : downloaded != null ? "Using " + downloaded + "." : "Using the CrossCrease cover.", Ui.Muted);
                var buttons = new List<FlatButton> { Button("Choose image…", ButtonKind.Secondary, item.Accent, delegate { owner.ChooseCover(Item); }) };
                if (custom) buttons.Add(Button("Reset cover", ButtonKind.Secondary, item.Accent, delegate { owner.ResetCover(Item); }));
                PlaceButtons(buttons.ToArray(), false);
            }

            void AddShortcut(LibraryItem item)
            {
                var existing = owner.ExistingShortcuts(item.Profile);
                Heading("Shortcut", "Start " + item.Profile.name + " from the desktop or the Start menu. The shortcut shows the game's cover.");
                if (existing.Count > 0) foreach (var link in existing) Value(link, Ui.Muted);
                else Value("No shortcut yet.", Ui.Muted);
                PlaceButtons(new[] { Button(existing.Count > 0 ? "Update shortcut…" : "Create shortcut…", ButtonKind.Secondary, item.Accent,
                    delegate { owner.ShowShortcutDialog(Item, false); Rebuild(); }) }, false);
            }

            void AddReport(LibraryItem item)
            {
                Heading("Report a problem", "Something not working in " + item.Profile.name + "? Send a short report to the CrossCrease team. You see everything before it is sent.");
                PlaceButtons(new[] { Button("Report a problem…", ButtonKind.Secondary, item.Accent, delegate { owner.ShowReportDialog(Item, null, null); }) }, false);
            }

            // ----- Layout helpers --------------------------------------------------------------

            void Heading(string title, string description)
            {
                y += Ui.S(14);
                content.Controls.Add(new Panel { BackColor = Color.FromArgb(40, 45, 54), Bounds = new Rectangle(Pad, y, ContentWidth, Math.Max(1, Ui.S(1))) });
                y += Ui.S(16);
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
}
