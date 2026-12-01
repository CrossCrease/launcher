using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace CrossCrease
{
    // Before a game starts on files that have a newer release, the player is asked to update first and
    // shown what the newer releases changed. They can still play the version they have.
    public sealed partial class MainForm
    {
        // "<game id>@<release>" the player chose to play without updating, for this launcher session only.
        readonly HashSet<string> updateDeclined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Returns true when the launch should go on now. Returns false when the player cancelled, or
        // chose "Update and play": the game then starts once the update is installed.
        bool OfferUpdateBeforePlay(LibraryItem item, LaunchOption option)
        {
            if (item.Updates.Count == 0) return true;
            PackageFeed feed;
            if (!feeds.TryGetValue(item.Profile.id, out feed) || LauncherTooOld(feed)) return true;
            string declinedKey = item.Profile.id + "@" + (feed.release ?? "");
            if (updateDeclined.Contains(declinedKey)) return true;

            var ids = new List<string>();
            var versions = new List<string>();
            string oldest = null;
            long size = 0;
            foreach (var package in item.Updates)
            {
                string installed = packages.InstalledVersion(item.Profile.id, package.id);
                ids.Add(package.id);
                size += package.size;
                versions.Add((package.name ?? package.id) + " " + installed + " → " + package.version);
                if (installed != null && (oldest == null || PackageStore.CompareVersions(installed, oldest) < 0)) oldest = installed;
            }

            var changes = new List<string>();
            if (feed.changes != null && oldest != null)
                foreach (var change in feed.changes)
                {
                    if (change == null || string.IsNullOrWhiteSpace(change.version) || string.IsNullOrWhiteSpace(change.summary)) continue;
                    if (PackageStore.CompareVersions(change.version, oldest) <= 0) continue;
                    if (!string.IsNullOrWhiteSpace(feed.release) && PackageStore.CompareVersions(change.version, feed.release) > 0) continue;
                    changes.Add(change.version + " — " + change.summary.Trim());
                }

            string notesUrl = feed.notes_url;
            if (string.IsNullOrWhiteSpace(notesUrl) || !notesUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) notesUrl = null;
            string sizeText = PackageStore.FormatSize(size);
            string summary = string.Join(", ", versions.ToArray()) + (sizeText.Length > 0 ? " (" + sizeText + ")" : "") +
                ". Saves and settings are kept.";

            UpdateChoice choice;
            using (var dialog = new UpdateBeforePlayDialog(item.Profile.name, summary, changes, notesUrl, item.Accent))
            {
                dialog.ShowDialog(DialogOwner);
                choice = dialog.Choice;
            }
            if (choice == UpdateChoice.PlayAnyway) { updateDeclined.Add(declinedKey); return true; }
            if (choice != UpdateChoice.Update) return false;

            string profileId = item.Profile.id, optionId = option != null ? option.id : null;
            InstallPackages(item, ids, delegate
            {
                var fresh = ItemById(profileId);
                if (fresh == null || fresh.State != GameState.Ready) return;
                LaunchOption freshOption = null;
                if (optionId != null && fresh.Profile.launch_options != null)
                    foreach (var candidate in fresh.Profile.launch_options)
                        if (string.Equals(candidate.id, optionId, StringComparison.OrdinalIgnoreCase)) freshOption = candidate;
                if (optionId != null && freshOption == null) return;
                LaunchGame(fresh, freshOption);
            });
            return false;
        }
    }

    enum UpdateChoice { Cancel, Update, PlayAnyway }

    sealed class UpdateBeforePlayDialog : Form
    {
        public UpdateChoice Choice = UpdateChoice.Cancel;

        public UpdateBeforePlayDialog(string gameName, string summary, IList<string> changes, string notesUrl, Color accent)
        {
            Text = "Update " + gameName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            if (Ui.AppIcon != null) Icon = Ui.AppIcon;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(24, 27, 33);
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            int pad = Ui.S(24), width = Ui.S(480), y = pad, h = Ui.S(42);

            var title = new Label { Text = "Update " + gameName + " before playing?", Font = Ui.HeavyFont(14f), AutoSize = true,
                MaximumSize = new Size(width, 0), Location = new Point(pad - Ui.S(2), y) };
            Controls.Add(title);
            y += title.PreferredHeight + Ui.S(10);
            y = AddText(pad, y, width, summary, Ui.Muted, 0);

            if (changes.Count > 0)
            {
                y = AddText(pad, y + Ui.S(6), width, changes.Count == 1 ? "What the update fixes and adds:" : "What the updates fix and add:", Ui.Text, 0);
                int shown = 0;
                foreach (var change in changes)
                {
                    if (shown == 8) { y = AddText(pad, y, width, "… and " + (changes.Count - shown) + " earlier releases.", Ui.Muted, Ui.S(14)); break; }
                    y = AddText(pad, y, width, "•  " + change, Ui.Text, Ui.S(14));
                    shown++;
                }
            }
            if (notesUrl != null)
            {
                var link = new LinkLabel { Text = changes.Count > 0 ? "Full release notes" : "See what the update fixes", AutoSize = true,
                    Location = new Point(pad, y + Ui.S(4)), LinkColor = accent, ActiveLinkColor = Ui.Text };
                link.LinkClicked += delegate { try { Process.Start(notesUrl); } catch { } };
                Controls.Add(link);
                y += link.PreferredHeight + Ui.S(8);
            }
            y += Ui.S(14);

            var update = new FlatButton { Kind = ButtonKind.Primary, Accent = accent, Text = "Update and play" };
            update.SetBounds(pad, y, width, h);
            update.Click += delegate { Choice = UpdateChoice.Update; DialogResult = DialogResult.OK; };
            Controls.Add(update);
            y += h + Ui.S(10);

            var play = new FlatButton { Kind = ButtonKind.Secondary, Text = "Play without updating" };
            play.SetBounds(pad, y, width, h);
            play.Click += delegate { Choice = UpdateChoice.PlayAnyway; DialogResult = DialogResult.OK; };
            Controls.Add(play);
            y += h + Ui.S(6);
            y = AddText(pad, y, width, "Your version may still have problems that the update fixes. CrossCrease asks again the next time it starts.", Ui.Muted, 0);
            y += Ui.S(10);

            var cancel = new FlatButton { Kind = ButtonKind.Ghost, Text = "Cancel" };
            int cancelWidth = cancel.PreferredWidth();
            cancel.SetBounds(pad + width - cancelWidth, y, cancelWidth, Ui.S(36));
            cancel.Click += delegate { Choice = UpdateChoice.Cancel; DialogResult = DialogResult.Cancel; };
            Controls.Add(cancel);
            ClientSize = new Size(width + pad * 2, y + Ui.S(36) + pad);
            AcceptButton = null;
        }

        int AddText(int x, int y, int width, string text, Color color, int indent)
        {
            var label = new Label { Text = text, ForeColor = color, Location = new Point(x + indent, y), MaximumSize = new Size(width - indent, 0), AutoSize = true };
            Controls.Add(label);
            return y + label.PreferredHeight + Ui.S(4);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { Choice = UpdateChoice.Cancel; DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessDialogKey(keyData);
        }
    }
}
