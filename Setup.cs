using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace CrossCrease
{
    // A per-game on/off choice that adds launch arguments, for example "use the game update".
    public sealed class LaunchToggle
    {
        public string id { get; set; }
        public string label { get; set; }
        public string description { get; set; }
        public bool @default { get; set; }
        // Raise it to reset everyone's saved choice to the default once (for example when the default changes).
        // A saved value counts only if it was saved under the same revision.
        public int revision { get; set; }
        // "game_update": only offered when an update ("<game folder>-UPDATE" / "-patch") is next to the game.
        public string requires { get; set; }
        public string arguments_on { get; set; }
        public string arguments_off { get; set; }
        // Launches it applies to: "play" is the main Play button, other values are launch_options ids.
        public string[] launches { get; set; }
    }

    // A per-game choice between several values that adds launch arguments, for example a render resolution.
    // Saved as "choice:<id>" in the game's settings.json.
    public sealed class LaunchChoice
    {
        public string id { get; set; }
        public string label { get; set; }
        public string description { get; set; }
        // The value of the option used until the player picks another one.
        public string @default { get; set; }
        // As for toggles: raise it to reset everyone's saved choice to the default once.
        public int revision { get; set; }
        public LaunchChoiceOption[] options { get; set; }
        // Launches it applies to: "play" is the main Play button, other values are launch_options ids.
        public string[] launches { get; set; }
        // Oldest installed package versions that understand the arguments ({ "runtime": "0.4.9" }). With an
        // older package the choice is shown disabled and the default option's arguments are used.
        public Dictionary<string, string> minimum_versions { get; set; }
    }

    public sealed class LaunchChoiceOption
    {
        public string value { get; set; }
        public string label { get; set; }
        public string arguments { get; set; }
        // Optional, for an option added after the choice itself ({ "runtime": "0.4.11" }). With an older
        // package the option cannot be picked and the default option is used instead.
        public Dictionary<string, string> minimum_versions { get; set; }
    }

    // Setting a game up (your game files first, then the CrossCrease downloads) and per-game toggles.
    public sealed partial class MainForm
    {
        // ----- Set up ----------------------------------------------------------------------------

        void ShowSetupHero(LibraryItem item)
        {
            var primary = hero.PrimaryButton;
            primary.Accent = item.Accent;
            primary.Enabled = true;
            bool needFiles = !item.GameFound, needDownload = item.MissingPackages.Count > 0;

            PackageFeed feed = null;
            string downloadProblem = null;
            bool checking = false, launcherTooOld = false;
            if (needDownload)
            {
                string error;
                if (FeedUrl(item.Profile) == null) downloadProblem = "not available for this profile";
                else if (!feeds.TryGetValue(item.Profile.id, out feed))
                {
                    if (checkingFeeds) checking = true;
                    else downloadProblem = feedErrors.TryGetValue(item.Profile.id, out error) ? error : "the download list is not available";
                }
                else if (LauncherTooOld(feed)) { launcherTooOld = true; downloadProblem = "needs CrossCrease launcher " + feed.minimum_launcher + " or newer"; }
                else if (!FeedMeetsMinimums(item.Profile, feed, item.MissingPackages)) downloadProblem = "the published release is older than this launcher needs; check again later";
            }
            long size = feed != null ? DownloadSize(feed, item.MissingPackages) : 0;

            var app = item.Profile.app_install;
            if (app != null && !needDownload)
            {
                // Only one step: the partner's app, downloaded by CrossCrease or one the player already has.
                hero.Detail = "Install " + app.name + ", or select the " + app.name + " you already have." +
                    (string.IsNullOrWhiteSpace(app.description) ? "" : " " + app.description);
                primary.Text = "Set up " + item.Profile.name;
                hero.SetButtons(primary, hero.SettingsButton);
                return;
            }
            string filesStep = item.GameFound ? "Game files found" : CanInstallFromPackage(item.Profile) ? "Install or select your game" : "Select your game files";
            string runtime = string.IsNullOrWhiteSpace(item.Profile.runtime_name) ? "CrossCrease runtime" : item.Profile.runtime_name;
            string runtimeStep = !needDownload ? runtime + " installed"
                : checking ? runtime + ": checking for the download…"
                : downloadProblem != null ? runtime + ": " + downloadProblem
                : WithSize("Download the " + runtime, size);
            hero.Detail = "1. " + filesStep + "    2. " + runtimeStep;

            if (needFiles) primary.Text = "Set up " + item.Profile.name;
            else if (checking) { primary.Text = "Checking…"; primary.Enabled = false; }
            else if (launcherTooOld) primary.Text = "Get launcher update";
            else if (downloadProblem != null) { primary.Text = FeedUrl(item.Profile) == null ? "Download unavailable" : "Try again"; primary.Enabled = FeedUrl(item.Profile) != null; }
            else primary.Text = WithSize("Download runtime", size);
            var gameUpdate = GameUpdateButton(item);
            if (gameUpdate == null) hero.SetButtons(primary, hero.SettingsButton);
            else hero.SetButtons(primary, gameUpdate, hero.SettingsButton);
        }

        // Game files first (skipped when they were found automatically), then the downloads.
        void RunSetup(LibraryItem item)
        {
            if (item == null || installing != null) return;
            string id = item.Profile.id;
            if (!item.GameFound)
            {
                if (item.Profile.app_install != null) { ChooseAppSource(item); return; }
                if (CanInstallFromPackage(item.Profile)) { ChooseGameSource(item); return; }
                if (!ChooseGameFile(item)) return;
                item = ItemById(id);
                if (item == null) return;
            }
            if (item.MissingPackages.Count > 0) DownloadButtonClicked(item);
        }

        // ----- Toggles ---------------------------------------------------------------------------

        IEnumerable<LaunchToggle> Toggles(GameProfile profile)
        {
            if (profile.HasOptionalUpdate && profile.optional_update_toggle != null)
                yield return profile.optional_update_toggle;
            if (profile.toggles == null) yield break;
            foreach (var toggle in profile.toggles)
                if (toggle != null && !string.IsNullOrWhiteSpace(toggle.id)) yield return toggle;
        }

        bool ToggleValue(GameProfile profile, LaunchToggle toggle)
        {
            var values = LoadSettings(profile);
            string value, savedRevision;
            int revision = 0;
            if (values.TryGetValue("toggle:" + toggle.id + ":revision", out savedRevision)) int.TryParse(savedRevision, out revision);
            if (revision == toggle.revision && values.TryGetValue("toggle:" + toggle.id, out value))
            {
                bool parsed;
                if (bool.TryParse(value, out parsed)) return parsed;
            }
            return toggle.@default;
        }

        void SetToggle(LibraryItem item, LaunchToggle toggle, bool value)
        {
            var values = LoadSettings(item.Profile);
            values["toggle:" + toggle.id] = value ? "true" : "false";
            if (toggle.revision != 0) values["toggle:" + toggle.id + ":revision"] = toggle.revision.ToString();
            else values.Remove("toggle:" + toggle.id + ":revision");
            try { SaveSettings(item.Profile, values); }
            catch (Exception ex) { MessageBox.Show(DialogOwner, ex.Message, "Could not save setting", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            UpdateHero();
        }

        bool ToggleAvailable(LibraryItem item, LaunchToggle toggle)
        {
            if (string.Equals(toggle.requires, "game_update", StringComparison.OrdinalIgnoreCase))
                return item.GameFound && GameUpdateVersion(item.Root) != null;
            return true;
        }

        string ToggleArguments(LibraryItem item, string launchId)
        {
            var parts = new List<string>();
            foreach (var toggle in Toggles(item.Profile))
            {
                bool applies = toggle.launches == null || toggle.launches.Length == 0
                    ? launchId == "play" : Array.IndexOf(toggle.launches, launchId) >= 0;
                if (!applies || !ToggleAvailable(item, toggle)) continue;
                string arguments = ToggleValue(item.Profile, toggle) ? toggle.arguments_on : toggle.arguments_off;
                if (!string.IsNullOrWhiteSpace(arguments)) parts.Add(arguments.Trim());
            }
            return parts.Count == 0 ? "" : " " + string.Join(" ", parts.ToArray());
        }

        LaunchToggle UpdateToggle(GameProfile profile)
        {
            foreach (var toggle in Toggles(profile))
                if (string.Equals(toggle.requires, "game_update", StringComparison.OrdinalIgnoreCase)) return toggle;
            return null;
        }

        void AddToggleMenuItems(LibraryItem item)
        {
            foreach (var toggle in Toggles(item.Profile))
            {
                if (!ToggleAvailable(item, toggle)) continue;
                var captured = toggle;
                bool value = ToggleValue(item.Profile, toggle);
                var entry = AddMenuItem(toggle.label ?? toggle.id, delegate { SetToggle(item, captured, !value); });
                entry.Checked = value;
            }
        }

        // ----- Choices ---------------------------------------------------------------------------

        IEnumerable<LaunchChoice> Choices(GameProfile profile)
        {
            if (profile.choices == null) yield break;
            foreach (var choice in profile.choices)
                if (choice != null && !string.IsNullOrWhiteSpace(choice.id) && choice.options != null && choice.options.Length > 0) yield return choice;
        }

        static LaunchChoiceOption FindChoiceOption(LaunchChoice choice, string value)
        {
            if (value == null) return null;
            foreach (var option in choice.options)
                if (option != null && string.Equals(option.value, value, StringComparison.OrdinalIgnoreCase)) return option;
            return null;
        }

        LaunchChoiceOption DefaultChoiceOption(LaunchChoice choice)
        {
            return FindChoiceOption(choice, choice.@default) ?? choice.options[0];
        }

        LaunchChoiceOption ChoiceValue(GameProfile profile, LaunchChoice choice)
        {
            var values = LoadSettings(profile);
            string value, savedRevision;
            int revision = 0;
            if (values.TryGetValue("choice:" + choice.id + ":revision", out savedRevision)) int.TryParse(savedRevision, out revision);
            if (revision == choice.revision && values.TryGetValue("choice:" + choice.id, out value))
            {
                var saved = FindChoiceOption(choice, value);
                if (saved != null) return saved;
            }
            return DefaultChoiceOption(choice);
        }

        void SetChoice(LibraryItem item, LaunchChoice choice, LaunchChoiceOption option)
        {
            var values = LoadSettings(item.Profile);
            values["choice:" + choice.id] = option.value;
            if (choice.revision != 0) values["choice:" + choice.id + ":revision"] = choice.revision.ToString();
            else values.Remove("choice:" + choice.id + ":revision");
            try { SaveSettings(item.Profile, values); }
            catch (Exception ex) { MessageBox.Show(DialogOwner, ex.Message, "Could not save setting", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            UpdateHero();
        }

        // Null when the choice can be used; otherwise why not (an installed package is too old).
        string ChoiceProblem(LibraryItem item, LaunchChoice choice)
        {
            return VersionProblem(item, choice.minimum_versions, "Needs");
        }

        // Null when the option can be picked; otherwise why not (an installed package is too old).
        string OptionProblem(LibraryItem item, LaunchChoiceOption option)
        {
            return VersionProblem(item, option.minimum_versions, (option.label ?? option.value) + " needs");
        }

        string VersionProblem(LibraryItem item, Dictionary<string, string> minimum, string lead)
        {
            if (minimum == null) return null;
            foreach (var pair in minimum)
            {
                string installed = packages.InstalledVersion(item.Profile.id, pair.Key);
                if (installed == null || string.IsNullOrWhiteSpace(pair.Value)) continue;
                if (PackageStore.CompareVersions(installed, pair.Value) < 0)
                    return lead + " CrossCrease " + pair.Key + " " + pair.Value + " or newer (installed: " + installed + "). Update it under CrossCrease downloads.";
            }
            return null;
        }

        // The option the next launch uses: the saved one if the installed packages understand it, else the default.
        LaunchChoiceOption EffectiveChoice(LibraryItem item, LaunchChoice choice)
        {
            if (ChoiceProblem(item, choice) != null) return DefaultChoiceOption(choice);
            var option = ChoiceValue(item.Profile, choice);
            return OptionProblem(item, option) == null ? option : DefaultChoiceOption(choice);
        }

        string ChoiceArguments(LibraryItem item, string launchId)
        {
            var parts = new List<string>();
            foreach (var choice in Choices(item.Profile))
            {
                bool applies = choice.launches == null || choice.launches.Length == 0
                    ? launchId == "play" : Array.IndexOf(choice.launches, launchId) >= 0;
                if (!applies) continue;
                var option = EffectiveChoice(item, choice);
                if (option != null && !string.IsNullOrWhiteSpace(option.arguments)) parts.Add(option.arguments.Trim());
            }
            return parts.Count == 0 ? "" : " " + string.Join(" ", parts.ToArray());
        }

        void AddChoiceMenuItems(LibraryItem item)
        {
            foreach (var choice in Choices(item.Profile))
            {
                if (ChoiceProblem(item, choice) != null) continue;
                var current = EffectiveChoice(item, choice);
                var parent = new ToolStripMenuItem(choice.label ?? choice.id) { ForeColor = Ui.Text, Padding = new Padding(4, 3, 4, 3) };
                parent.DropDown.BackColor = menu.BackColor;
                foreach (var option in choice.options)
                {
                    if (option == null || string.IsNullOrWhiteSpace(option.value) || OptionProblem(item, option) != null) continue;
                    var capturedChoice = choice;
                    var capturedOption = option;
                    var entry = new ToolStripMenuItem(option.label ?? option.value) { ForeColor = Ui.Text, Padding = new Padding(4, 3, 4, 3), Checked = option == current };
                    entry.Click += delegate { SetChoice(item, capturedChoice, capturedOption); };
                    parent.DropDownItems.Add(entry);
                }
                menu.Items.Add(parent);
            }
        }

        // ----- Game version (PS4 param.sfo) ------------------------------------------------------

        // Version of the update that shadPS4 would apply: "<game folder>-UPDATE" or "<game folder>-patch".
        static string GameUpdateVersion(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            string trimmed = root.TrimEnd(Path.DirectorySeparatorChar);
            foreach (var suffix in new[] { "-UPDATE", "-patch" })
            {
                var update = ReadParamSfo(Path.Combine(trimmed + suffix, "sce_sys", "param.sfo"));
                string version;
                if (update != null && update.TryGetValue("APP_VER", out version) && !string.IsNullOrWhiteSpace(version)) return version;
            }
            return null;
        }

        // e.g. "CUSA04326 · version 01.08 (update)" or "CUSA04326 · base game 01.00". The update is optional.
        string GameVersionText(LibraryItem item)
        {
            if (string.IsNullOrWhiteSpace(item.Root)) return null;
            var versionFile = item.Profile.version_file;
            if (versionFile != null && !string.IsNullOrWhiteSpace(versionFile.file) && !string.IsNullOrWhiteSpace(versionFile.key))
            {
                try
                {
                    string file = Path.GetFullPath(Path.Combine(item.Root, versionFile.file));
                    if (!File.Exists(file) || new FileInfo(file).Length > 4 * 1024 * 1024) return null;
                    var values = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
                    object value;
                    string text = values != null && values.TryGetValue(versionFile.key, out value) ? value as string : null;
                    if (string.IsNullOrWhiteSpace(text)) return null;
                    return (string.IsNullOrWhiteSpace(versionFile.label) ? "" : versionFile.label + " ") + text.Trim();
                }
                catch { return null; }
            }
            var info = ReadParamSfo(Path.Combine(item.Root, "sce_sys", "param.sfo"));
            if (info == null) return null;
            string titleId, baseVersion;
            info.TryGetValue("TITLE_ID", out titleId);
            info.TryGetValue("APP_VER", out baseVersion);
            string baseText = "base game" + (string.IsNullOrWhiteSpace(baseVersion) ? "" : " " + baseVersion);
            string update = GameUpdateVersion(item.Root);
            if (update == null) return Join(titleId, baseText);
            var toggle = UpdateToggle(item.Profile);
            bool useUpdate = toggle == null || ToggleValue(item.Profile, toggle);
            return Join(titleId, useUpdate ? "version " + update + " (update)" : baseText + " (update " + update + " turned off)");
        }
    }
}
