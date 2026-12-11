using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CrossCrease
{
    // CrossCreaseNet: the player's CrossCrease ID, one for every CrossCrease game (friends, chat,
    // where friends are). The launcher creates one (name and password) or signs this PC in, exactly as
    // the friends panel (F3) does in every game, and keeps it in the same per-user file:
    // %APPDATA%\CrossCrease\crosscrease-id.json ({"schema", "id", "name", "secret"}; format in
    // CrossCreaseNet's README). Games read that file and link their account on their own, so one
    // sign-in covers the PC. Name and password go only to the ID service over HTTPS.
    sealed class CrossCreaseId
    {
        public string Id, Name, Secret;

        const string DefaultUrl = "https://id.crosscrease.com/v1";

        public static string FilePath
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("CROSSCREASE_ID_FILE");
                if (!string.IsNullOrEmpty(over)) return over;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CrossCrease", "crosscrease-id.json");
            }
        }

        // CROSSCREASE_ID_URL: a local test service only (http://127.0.0.1, localhost or [::1], any
        // port and path). Anything else is ignored, so a changed environment cannot send names and
        // passwords to another host.
        public static string ServiceUrl
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("CROSSCREASE_ID_URL") ?? "";
                if (Regex.IsMatch(over, @"^http://(127\.0\.0\.1|localhost|\[::1\])(:[0-9]{1,5})?(/[A-Za-z0-9/_.-]*)?$")) return over;
                return DefaultUrl;
            }
        }

        public static CrossCreaseId Load()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return null;
                var doc = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
                var id = new CrossCreaseId { Id = Str(doc, "id"), Name = Str(doc, "name"), Secret = Str(doc, "secret") };
                if (!Regex.IsMatch(id.Id, "^[0-9a-f]{32}$") || !Regex.IsMatch(id.Secret, "^[0-9a-f]{64}$") || id.Name.Length == 0) return null;
                return id;
            }
            catch { return null; }
        }

        public void Save()
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var doc = new Dictionary<string, object> { { "schema", 1 }, { "id", Id }, { "name", Name }, { "secret", Secret } };
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp"; // games may write it too
            File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(doc) + "\n", new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        public static void Remove()
        {
            try { File.Delete(FilePath); } catch { }
        }

        // Signs this PC out on the service too (its secret stops working), then forgets the ID here.
        public void SignOut()
        {
            Dictionary<string, object> answer;
            Post(Signed(new Dictionary<string, object> { { "op", "signout" } }), out answer);
            Remove();
        }

        // A player request: {"id", "time", "payload", "signature"}, HMAC-SHA256 with this PC's secret.
        Dictionary<string, object> Signed(Dictionary<string, object> data)
        {
            string payload = new JavaScriptSerializer().Serialize(data);
            long stamp = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string signature;
            using (var mac = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes(Secret)))
            {
                byte[] hash = mac.ComputeHash(Encoding.UTF8.GetBytes("crosscrease-id-v1\n" + stamp + "\n" + payload));
                var hex = new StringBuilder();
                foreach (byte b in hash) hex.Append(b.ToString("x2"));
                signature = hex.ToString();
            }
            return new Dictionary<string, object> { { "id", Id }, { "time", stamp }, { "payload", payload }, { "signature", signature } };
        }

        static string Str(Dictionary<string, object> doc, string key)
        {
            object value;
            return doc != null && doc.TryGetValue(key, out value) && value is string ? (string)value : "";
        }

        // POSTs to the ID service. Returns the HTTP status (0: not reached) and the answer.
        public static int Post(Dictionary<string, object> body, out Dictionary<string, object> answer)
        {
            answer = new Dictionary<string, object>();
            var serializer = new JavaScriptSerializer();
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
                byte[] data = Encoding.UTF8.GetBytes(serializer.Serialize(body));
                var request = (HttpWebRequest)WebRequest.Create(ServiceUrl);
                request.Method = "POST";
                request.ContentType = "application/json";
                request.UserAgent = PackageStore.UserAgent;
                request.Timeout = request.ReadWriteTimeout = 15000;
                request.ContentLength = data.Length;
                using (var stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    answer = serializer.Deserialize<Dictionary<string, object>>(reader.ReadToEnd()) ?? answer;
                    return (int)response.StatusCode;
                }
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response == null) return 0;
                try
                {
                    using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        answer = serializer.Deserialize<Dictionary<string, object>>(reader.ReadToEnd()) ?? answer;
                }
                catch { }
                return (int)response.StatusCode;
            }
            catch { return 0; }
        }

        // register (create) or signin: returns null and the new ID, or a message for the player.
        public static string Join(bool create, string name, string password, out CrossCreaseId id)
        {
            id = null;
            Dictionary<string, object> answer;
            int status = Post(new Dictionary<string, object> { { "op", create ? "register" : "signin" }, { "name", name }, { "password", password } }, out answer);
            if (status == 200)
            {
                id = new CrossCreaseId { Id = Str(answer, "id"), Name = Str(answer, "name"), Secret = Str(answer, "secret") };
                try { id.Save(); }
                catch (Exception ex) { id = null; return "Your CrossCrease ID could not be saved on this PC: " + ex.Message; }
                return null;
            }
            if (status == 0) return "CrossCreaseNet cannot be reached. Check your internet connection and try again.";
            string error = Str(answer, "error");
            return error.Length > 0 ? error : "That did not work (" + status + ").";
        }
    }

    public sealed partial class MainForm
    {
        // The top bar's CrossCreaseNet button: "Join CrossCreaseNet" or the signed-in name.
        void RefreshCrossCreaseNetButton()
        {
            var id = CrossCreaseId.Load();
            topBar.IdButton.Text = id == null ? "Join CrossCreaseNet" : id.Name;
            topBar.IdButton.Kind = id == null ? ButtonKind.Secondary : ButtonKind.Ghost;
            topBar.PerformLayout();
            topBar.Invalidate(true);
        }

        void ShowCrossCreaseNet()
        {
            using (var dialog = new CrossCreaseNetDialog(CrossCreaseId.Load())) dialog.ShowDialog(DialogOwner);
            RefreshCrossCreaseNetButton();
        }
    }

    sealed class CrossCreaseNetDialog : Form
    {
        const int EM_SETMARGINS = 0xD3; // wParam 3: left and right margin
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        static readonly Color Crease = Color.FromArgb(140, 192, 242); // CrossCreaseNet blue, as in the friends panel
        readonly int pad = Ui.S(24), width = Ui.S(400);
        bool create = true, busy;
        FlatButton createTab, signInTab, action;
        SettingTextBox nameBox, passwordBox, repeatBox;
        Label repeatLabel, message, hint;

        public CrossCreaseNetDialog(CrossCreaseId current)
        {
            Text = "CrossCreaseNet";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            if (Ui.AppIcon != null) Icon = Ui.AppIcon;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(24, 27, 33);
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 10f);
            if (current != null) BuildSignedIn(current);
            else BuildJoin();
        }

        int Title(string text, int y)
        {
            var title = new Label { Text = text, Font = Ui.HeavyFont(14f), AutoSize = true, MaximumSize = new Size(width, 0), Location = new Point(pad - Ui.S(2), y) };
            Controls.Add(title);
            return y + title.PreferredHeight + Ui.S(8);
        }

        Label AddText(int y, string text, Color color)
        {
            var label = new Label { Text = text, ForeColor = color, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(label);
            return label;
        }

        void BuildSignedIn(CrossCreaseId current)
        {
            int y = Title("CrossCreaseNet", pad);
            var who = AddText(y, "This PC is signed in as " + current.Name + ".", Ui.Text);
            y += who.PreferredHeight + Ui.S(4);
            var about = AddText(y, "Every CrossCrease game uses this ID: press F3 in a game for your friends, chat and where your friends are playing.", Ui.Muted);
            y += about.PreferredHeight + Ui.S(18);
            int h = Ui.S(38);
            var done = new FlatButton { Kind = ButtonKind.Primary, Accent = Crease, Text = "Done" };
            done.SetBounds(pad, y, width, h);
            done.Click += delegate { DialogResult = DialogResult.OK; };
            Controls.Add(done);
            y += h + Ui.S(10);
            var signOut = new FlatButton { Kind = ButtonKind.Ghost, Text = "Sign out on this PC" };
            int w = signOut.PreferredWidth();
            signOut.SetBounds(pad + width - w, y, w, Ui.S(34));
            signOut.Click += delegate
            {
                if (MessageBox.Show(this, "Sign out of " + current.Name + " on this PC? Your games stay linked to it; sign in again to use friends here.",
                    "Sign out", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                Cursor = Cursors.WaitCursor;
                current.SignOut();
                DialogResult = DialogResult.OK;
            };
            Controls.Add(signOut);
            ClientSize = new Size(width + pad * 2, y + Ui.S(34) + pad);
        }

        void BuildJoin()
        {
            int y = Title("Join CrossCreaseNet", pad);
            var about = AddText(y, "One friends list for every CrossCrease game. See who plays NHL 17, NHL 20 and NHL 27, chat and challenge them. The same name and password work here and in every game (F3).", Ui.Muted);
            y += about.PreferredHeight + Ui.S(14);

            int half = (width - Ui.S(6)) / 2, h = Ui.S(34);
            createTab = new FlatButton { Text = "Create ID" };
            createTab.SetBounds(pad, y, half, h);
            createTab.Click += delegate { SetMode(true); };
            signInTab = new FlatButton { Text = "Sign in" };
            signInTab.SetBounds(pad + half + Ui.S(6), y, half, h);
            signInTab.Click += delegate { SetMode(false); };
            Controls.Add(createTab);
            Controls.Add(signInTab);
            y += h + Ui.S(14);

            nameBox = Field("CrossCrease name", ref y, false);
            nameBox.MaxLength = 16;
            passwordBox = Field("Password", ref y, true);
            passwordBox.MaxLength = 128;
            repeatLabel = new Label();
            repeatBox = Field("Repeat password", ref y, true, repeatLabel);
            repeatBox.MaxLength = 128;
            y += Ui.S(6);

            action = new FlatButton { Kind = ButtonKind.Primary, Accent = Crease };
            action.SetBounds(pad, y, width, Ui.S(38));
            action.Click += delegate { Submit(); };
            Controls.Add(action);
            y += Ui.S(38) + Ui.S(10);

            message = new Label { ForeColor = Color.FromArgb(240, 190, 90), Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(message);
            hint = new Label { ForeColor = Ui.Muted, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(hint);
            SetMode(true);
        }

        SettingTextBox Field(string label, ref int y, bool secret, Label caption = null)
        {
            caption = caption ?? new Label();
            caption.Text = label;
            caption.ForeColor = Ui.Muted;
            caption.AutoSize = true;
            caption.Location = new Point(pad, y);
            Controls.Add(caption);
            y += caption.PreferredHeight + Ui.S(4);
            var box = new SettingTextBox { Secret = secret, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(34, 38, 46), ForeColor = Ui.Text };
            box.SetBounds(pad, y, width, Ui.S(30));
            box.HandleCreated += delegate { SendMessage(box.Handle, EM_SETMARGINS, (IntPtr)3, (IntPtr)((Ui.S(8) << 16) | Ui.S(8))); };
            box.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Submit(); } };
            Controls.Add(box);
            y += box.Height + Ui.S(10);
            return box;
        }

        void SetMode(bool toCreate)
        {
            create = toCreate;
            createTab.Kind = create ? ButtonKind.Secondary : ButtonKind.Ghost;
            signInTab.Kind = create ? ButtonKind.Ghost : ButtonKind.Secondary;
            createTab.Invalidate();
            signInTab.Invalidate();
            repeatLabel.Visible = repeatBox.Visible = create;
            action.Text = create ? "Create my CrossCrease ID" : "Sign in";
            message.Text = "";
            Layout2();
            nameBox.Focus();
        }

        // Places the action button, message and hint under the last visible field.
        void Layout2()
        {
            int y = (create ? repeatBox.Bottom : passwordBox.Bottom) + Ui.S(16);
            action.Top = y;
            y = action.Bottom + Ui.S(10);
            message.Top = y;
            if (message.Text.Length > 0) y += message.PreferredHeight + Ui.S(6);
            hint.Text = create
                ? "3 to 16 letters, numbers, - or _ for the name; at least 8 characters for the password."
                : "The name and password of your CrossCrease ID, from this launcher or any CrossCrease game.";
            hint.Top = y;
            ClientSize = new Size(width + pad * 2, y + hint.PreferredHeight + pad);
        }

        void Submit()
        {
            if (busy) return;
            string name = nameBox.Text.Trim(), password = passwordBox.Text;
            string problem = null;
            if (name.Length == 0 || password.Length == 0) problem = "Enter your CrossCrease name and password.";
            else if (create && password != repeatBox.Text) problem = "The two passwords are different.";
            else if (create && password.Length < 8) problem = "A password has at least 8 characters.";
            if (problem != null) { ShowMessage(problem); return; }

            busy = true;
            action.Text = create ? "Creating..." : "Signing in...";
            action.Enabled = false;
            bool creating = create;
            var worker = new Thread(delegate()
            {
                CrossCreaseId id;
                string error = CrossCreaseId.Join(creating, name, password, out id);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        action.Enabled = true;
                        if (error == null) { DialogResult = DialogResult.OK; return; }
                        action.Text = creating ? "Create my CrossCrease ID" : "Sign in";
                        ShowMessage(error);
                    });
                }
                catch (InvalidOperationException) { } // dialog closed meanwhile
            }) { IsBackground = true };
            worker.Start();
        }

        void ShowMessage(string text)
        {
            message.Text = text;
            Layout2();
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessDialogKey(keyData);
        }
    }
}
