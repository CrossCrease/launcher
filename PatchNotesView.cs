using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CrossCrease
{
    // One expansion state per window. Both callers supply the relevant versions newest first.
    sealed class PatchNotesView
    {
        readonly HashSet<string> expanded = new HashSet<string>();
        string latestPatch;

        public int AddRows(Panel content, IList<KeyValuePair<string, string[]>> patches,
            int left, int y, int width, Action refresh)
        {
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
                var row = new Button {
                    Name = key, Text = (open ? "−    " : "+    ") + title,
                    AccessibleName = title + (open ? ", expanded" : ", collapsed"),
                    TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat,
                    ForeColor = Ui.Text, BackColor = open ? Color.FromArgb(43, 50, 62) : Color.FromArgb(32, 37, 46),
                    Padding = new Padding(Ui.S(10), 0, 0, 0), Cursor = Cursors.Hand,
                    Bounds = new Rectangle(left, y, width, Ui.S(32))
                };
                row.FlatAppearance.BorderSize = 0;
                row.FlatAppearance.MouseOverBackColor = Color.FromArgb(53, 61, 75);
                row.Click += delegate
                {
                    if (!expanded.Remove(key)) expanded.Add(key);
                    refresh();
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
                    var label = new Label {
                        Text = string.Join(Environment.NewLine, entry.Value), UseMnemonic = false,
                        AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = Ui.Muted,
                        Location = new Point(left, y)
                    };
                    content.Controls.Add(label);
                    y += label.PreferredHeight + Ui.S(10);
                }
            }
            return y;
        }
    }
}
