using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace CrossCrease
{
    // Before a game starts on files that have a newer release, the player must update first and is
    // shown what the newer releases changed. Playing an older version is not offered: crash reports
    // from outdated runtimes repeat problems that are already fixed. When the update check could not
    // run (offline, feed unavailable) there are no known updates and the game starts as before.
    public sealed partial class MainForm
    {
        // True when Play must install the newer release first. The cover, the main button and the
        // right-click menu use this too, so they say "Update" instead of offering a plain Play.
        bool UpdateRequired(LibraryItem item)
        {
            if (item == null || item.Updates.Count == 0) return false;
            PackageFeed feed;
            return feeds.TryGetValue(item.Profile.id, out feed) && !LauncherTooOld(feed);
        }

        bool OfferUpdateBeforePlay(LibraryItem item)
        {
            if (!UpdateRequired(item)) return true;
            PackageFeed feed = feeds[item.Profile.id];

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

            using (var dialog = new UpdateBeforePlayDialog(item.Profile.name, summary, changes, notesUrl, item.Accent))
            {
                if (dialog.ShowDialog(DialogOwner) == DialogResult.OK)
                    InstallPackages(item, ids);
            }
            // This launch request ends here, including when it came from a shortcut.
            return false;
        }
    }

    sealed class UpdateBeforePlayDialog : Form
    {
        public UpdateBeforePlayDialog(string gameName, string summary, GameUpdate update, Version installed, Color accent, bool optional)
            : this(gameName, summary, new string[0], update.OrbisUrl, accent, optional, update.NotesSince(installed)) { }

        public UpdateBeforePlayDialog(string gameName, string summary, IList<string> changes, string notesUrl, Color accent)
            : this(gameName, summary, changes, notesUrl, accent, false, null) { }

        UpdateBeforePlayDialog(string gameName, string summary, IList<string> changes, string notesUrl, Color accent,
            bool optional, IList<KeyValuePair<string, string[]>> history)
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

            var title = new Label { Text = "Update " + gameName + (optional ? "" : " to play"), Font = Ui.HeavyFont(14f), AutoSize = true,
                MaximumSize = new Size(width, 0), Location = new Point(pad - Ui.S(2), y) };
            Controls.Add(title);
            y += title.PreferredHeight + Ui.S(10);
            y = AddText(pad, y, width, summary, Ui.Muted, 0);

            RichTextBox notes = null;
            if (history != null && history.Count > 0)
            {
                y = AddText(pad, y + Ui.S(6), width, "Official PS4 game patch notes", Ui.Text, 0);
                notes = new RichTextBox {
                    AccessibleName = "Official PS4 game patch notes", ReadOnly = true, DetectUrls = false,
                    BackColor = BackColor, ForeColor = Ui.Muted, BorderStyle = BorderStyle.None,
                    ScrollBars = RichTextBoxScrollBars.Vertical, WordWrap = true, Font = Font,
                    Location = new Point(pad, y), Width = width
                };
                Controls.Add(notes);
                using (var heading = new Font(Font, FontStyle.Bold))
                {
                    foreach (var entry in history)
                    {
                        notes.SelectionFont = heading;
                        notes.SelectionColor = Ui.Text;
                        notes.AppendText("Version " + entry.Key + Environment.NewLine);
                        notes.SelectionFont = Font;
                        notes.SelectionColor = Ui.Muted;
                        notes.AppendText(string.Join(Environment.NewLine, entry.Value) + Environment.NewLine + Environment.NewLine);
                    }
                }
                notes.Select(0, 0);
                notes.ScrollToCaret();
                int lines = notes.GetLineFromCharIndex(notes.TextLength) + 1;
                notes.Height = Math.Min(Ui.S(280), lines * (Font.Height + 2));
                y += notes.Height + Ui.S(4);
            }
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
                var link = new LinkLabel { Text = history != null ? "View patch on ORBISPatches" :
                    changes.Count > 0 ? "Full release notes" : "See what the update fixes", AutoSize = true,
                    Location = new Point(pad, y + Ui.S(4)), LinkColor = accent, ActiveLinkColor = Ui.Text };
                link.LinkClicked += delegate { try { Process.Start(notesUrl); } catch { } };
                Controls.Add(link);
                y += link.PreferredHeight + Ui.S(8);
            }
            y += Ui.S(14);

            var update = new FlatButton { Kind = ButtonKind.Primary, Accent = accent, Text = "Update only" };
            update.SetBounds(pad, y, width, h);
            update.Click += delegate { DialogResult = DialogResult.OK; };
            Controls.Add(update);
            y += h + Ui.S(10);

            y = AddText(pad, y, width, "The game will stay closed after the update. Select Play when you’re ready.", Ui.Muted, 0);
            y += Ui.S(10);

            var cancel = new FlatButton { Kind = ButtonKind.Ghost, Text = "Cancel" };
            int cancelWidth = cancel.PreferredWidth();
            cancel.SetBounds(pad + width - cancelWidth, y, cancelWidth, Ui.S(36));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Controls.Add(cancel);
            int height = y + Ui.S(36) + pad;
            if (notes != null)
            {
                int overflow = height + Ui.S(60) - Screen.FromPoint(Cursor.Position).WorkingArea.Height;
                int shrink = Math.Min(overflow, notes.Height - Ui.S(60));
                if (shrink > 0)
                {
                    foreach (Control control in Controls)
                        if (control.Top >= notes.Bottom) control.Top -= shrink;
                    notes.Height -= shrink;
                    height -= shrink;
                }
            }
            ClientSize = new Size(width + pad * 2, height);
            AcceptButton = null;
        }

        int AddText(int x, int y, int width, string text, Color color, int indent)
        {
            var label = new Label { Text = text, UseMnemonic = false, ForeColor = color, Location = new Point(x + indent, y), MaximumSize = new Size(width - indent, 0), AutoSize = true };
            Controls.Add(label);
            return y + label.PreferredHeight + Ui.S(4);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessDialogKey(keyData);
        }
    }
}
