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

        public static string Str(Dictionary<string, object> doc, string key)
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

        // register (name; no password: a one-click ID), signin_code (a code from a signed-in PC) or
        // signin (name and password): returns null and the new ID, or a message for the player.
        public static string Join(Dictionary<string, object> body, out CrossCreaseId id)
        {
            id = null;
            Dictionary<string, object> answer;
            int status = Post(body, out answer);
            if (status == 200)
            {
                id = new CrossCreaseId { Id = Str(answer, "id"), Name = Str(answer, "name"), Secret = Str(answer, "secret") };
                try { id.Save(); }
                catch (Exception ex) { id = null; return "Your CrossCrease ID could not be saved on this PC: " + ex.Message; }
                return null;
            }
            return Problem(status, answer);
        }

        // A request signed with this PC's secret (state, make_code, password).
        public int Call(Dictionary<string, object> data, out Dictionary<string, object> answer)
        {
            return Post(Signed(data), out answer);
        }

        public static string Problem(int status, Dictionary<string, object> answer)
        {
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
        static readonly Color Amber = Color.FromArgb(240, 190, 90);
        enum Mode { Create, Code, Password }
        readonly int pad = Ui.S(24), width = Ui.S(400);
        Mode mode = Mode.Create;
        bool busy;
        // Join / sign in
        FlatButton createTab, signInTab, action, switchWay;
        SettingTextBox nameBox, codeBox, passwordBox;
        Label nameLabel, codeLabel, passwordLabel, message, hint;
        // Signed in
        CrossCreaseId current;
        bool? hasPassword;
        Label warning, codeText, codeHint, passwordTitle, passwordHint, accountMessage, oldLabel;
        FlatButton makeCode, savePassword, done, signOut;
        SettingTextBox oldBox, newBox, repeatBox;
        Control afterCode;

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

        void Run(Func<string> work, Action<string> finished)
        {
            busy = true;
            var worker = new Thread(delegate()
            {
                string error;
                try { error = work(); }
                catch (Exception ex) { error = ex.Message; }
                try { BeginInvoke((MethodInvoker)delegate { busy = false; finished(error); }); }
                catch (InvalidOperationException) { } // dialog closed meanwhile
            }) { IsBackground = true };
            worker.Start();
        }

        // --- signed in: Your ID ------------------------------------------------------------------

        void BuildSignedIn(CrossCreaseId id)
        {
            current = id;
            int y = Title("CrossCreaseNet", pad);
            var who = AddText(y, "This PC is signed in as " + current.Name + ".", Ui.Text);
            y += who.PreferredHeight + Ui.S(4);
            var about = AddText(y, "Every CrossCrease game uses this ID: press F3 in a game for your friends, chat and where your friends are playing.", Ui.Muted);
            y += about.PreferredHeight + Ui.S(12);
            warning = AddText(y, "No password yet. Your ID lives on this PC: add a password or sign in on another PC, so you keep it if this PC is lost.", Amber);
            warning.Visible = false;

            var codeTitle = new Label { Text = "Sign in on another PC", Font = Ui.HeavyFont(11f), AutoSize = true };
            Controls.Add(codeTitle);
            codeHint = new Label { Text = "Make a code here, then choose Sign in on the other PC (in the launcher or in any CrossCrease game). It works once, for 10 minutes.", ForeColor = Ui.Muted, MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(codeHint);
            codeText = new Label { Font = Ui.HeavyFont(20f), AutoSize = true, Visible = false };
            Controls.Add(codeText);
            makeCode = new FlatButton { Kind = ButtonKind.Secondary, Text = "Make a sign-in code" };
            makeCode.Click += delegate { MakeCode(); };
            Controls.Add(makeCode);

            passwordTitle = new Label { Font = Ui.HeavyFont(11f), AutoSize = true };
            Controls.Add(passwordTitle);
            passwordHint = new Label { ForeColor = Ui.Muted, MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(passwordHint);
            oldLabel = new Label();
            int dummy = 0;
            oldBox = Field("Current password", ref dummy, true, oldLabel);
            var newLabel = new Label();
            newBox = Field("New password", ref dummy, true, newLabel);
            var repeatLabel = new Label();
            repeatBox = Field("Repeat new password", ref dummy, true, repeatLabel);
            foreach (var box in new[] { oldBox, newBox, repeatBox }) { box.MaxLength = 128; box.Tag = "password"; }
            savePassword = new FlatButton { Kind = ButtonKind.Secondary };
            savePassword.Click += delegate { SavePassword(); };
            Controls.Add(savePassword);
            accountMessage = new Label { ForeColor = Amber, MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(accountMessage);

            done = new FlatButton { Kind = ButtonKind.Primary, Accent = Crease, Text = "Done" };
            done.Click += delegate { DialogResult = DialogResult.OK; };
            Controls.Add(done);
            signOut = new FlatButton { Kind = ButtonKind.Ghost, Text = "Sign out on this PC" };
            signOut.Click += delegate
            {
                if (MessageBox.Show(this, "Sign out of " + current.Name + " on this PC? Your games stay linked to it; sign in again to use friends here." +
                    (hasPassword == false ? " Your ID has no password: make a sign-in code on another PC first, or add a password, or you cannot sign in again." : ""),
                    "Sign out", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                Cursor = Cursors.WaitCursor;
                current.SignOut();
                DialogResult = DialogResult.OK;
            };
            Controls.Add(signOut);
            Layout(y, codeTitle, oldLabel, newLabel, repeatLabel);

            // Whether the ID has a password yet (the add / change form and the warning depend on it).
            Run(delegate
            {
                Dictionary<string, object> answer;
                int status = current.Call(new Dictionary<string, object> { { "op", "state" } }, out answer);
                if (status != 200) return CrossCreaseId.Problem(status, answer);
                object self;
                if (answer.TryGetValue("self", out self) && self is Dictionary<string, object>)
                {
                    object value;
                    hasPassword = !((Dictionary<string, object>)self).TryGetValue("hasPassword", out value) || !(value is bool) || (bool)value;
                }
                return null;
            }, delegate(string error)
            {
                if (error != null) accountMessage.Text = error;
                Layout(y, codeTitle, oldLabel, newLabel, repeatLabel);
            });
        }

        // Places the signed-in view's parts from top to bottom; the password form follows hasPassword.
        void Layout(int top, Label codeTitle, Label oldLabel, Label newLabel, Label repeatLabel)
        {
            int y = top;
            warning.Visible = hasPassword == false;
            if (warning.Visible) { warning.Top = y; y += warning.PreferredHeight + Ui.S(14); }
            codeTitle.Location = new Point(pad, y); y += codeTitle.PreferredHeight + Ui.S(4);
            codeHint.Location = new Point(pad, y); y += codeHint.PreferredHeight + Ui.S(8);
            if (codeText.Visible) { codeText.Location = new Point(pad - Ui.S(2), y); y += codeText.PreferredHeight + Ui.S(6); }
            makeCode.SetBounds(pad, y, width, Ui.S(34)); y += Ui.S(34) + Ui.S(18);

            bool known = hasPassword.HasValue, has = hasPassword == true;
            passwordTitle.Text = has ? "Change password" : "Add a password";
            passwordHint.Text = has ? "Changing it signs out your other PCs." : "Then you can also sign in with your name and password.";
            foreach (Control c in new Control[] { passwordTitle, passwordHint, newLabel, newBox, repeatLabel, repeatBox, savePassword }) c.Visible = known;
            oldLabel.Visible = oldBox.Visible = has;
            if (known)
            {
                passwordTitle.Location = new Point(pad, y); y += passwordTitle.PreferredHeight + Ui.S(4);
                passwordHint.Location = new Point(pad, y); y += passwordHint.PreferredHeight + Ui.S(8);
                foreach (var pair in has ? new[] { Tuple.Create(oldLabel, oldBox), Tuple.Create(newLabel, newBox), Tuple.Create(repeatLabel, repeatBox) }
                                         : new[] { Tuple.Create(newLabel, newBox), Tuple.Create(repeatLabel, repeatBox) })
                {
                    pair.Item1.Location = new Point(pad, y); y += pair.Item1.PreferredHeight + Ui.S(4);
                    pair.Item2.Top = y; y += pair.Item2.Height + Ui.S(10);
                }
                savePassword.Text = has ? "Change password" : "Add password";
                savePassword.SetBounds(pad, y, width, Ui.S(34)); y += Ui.S(34) + Ui.S(10);
            }
            accountMessage.Location = new Point(pad, y);
            if (accountMessage.Text.Length > 0) y += accountMessage.PreferredHeight + Ui.S(10);
            y += Ui.S(8);
            done.SetBounds(pad, y, width, Ui.S(38)); y += Ui.S(38) + Ui.S(10);
            int w = signOut.PreferredWidth();
            signOut.SetBounds(pad + width - w, y, w, Ui.S(34));
            ClientSize = new Size(width + pad * 2, y + Ui.S(34) + pad);
            relayout = delegate { Layout(top, codeTitle, oldLabel, newLabel, repeatLabel); };
        }

        MethodInvoker relayout;

        void MakeCode()
        {
            if (busy) return;
            makeCode.Enabled = false;
            accountMessage.ForeColor = Amber;
            accountMessage.Text = "";
            string code = null;
            Run(delegate
            {
                Dictionary<string, object> answer;
                int status = current.Call(new Dictionary<string, object> { { "op", "make_code" } }, out answer);
                if (status != 200) return CrossCreaseId.Problem(status, answer);
                code = CrossCreaseId.Str(answer, "code");
                return null;
            }, delegate(string error)
            {
                makeCode.Enabled = true;
                if (error == null)
                {
                    codeText.Text = code;
                    codeText.Visible = true;
                    codeHint.Text = "Type this code under Sign in on the other PC. It works once, for 10 minutes.";
                    makeCode.Text = "Make a new code";
                    makeCode.Kind = ButtonKind.Ghost;
                }
                else accountMessage.Text = error;
                relayout();
            });
        }

        void SavePassword()
        {
            if (busy) return;
            bool first = hasPassword != true;
            string old = first ? "" : oldBox.Text, password = newBox.Text;
            string problem = null;
            if (password != repeatBox.Text) problem = "The two passwords are different.";
            else if (password.Length < 8) problem = "A password has at least 8 characters.";
            else if (!first && old.Length == 0) problem = "Enter your current password.";
            accountMessage.ForeColor = Amber;
            if (problem != null) { accountMessage.Text = problem; relayout(); return; }
            savePassword.Enabled = false;
            oldBox.Text = newBox.Text = repeatBox.Text = "";
            Run(delegate
            {
                Dictionary<string, object> answer;
                int status = current.Call(new Dictionary<string, object> { { "op", "password" }, { "old", old }, { "new", password } }, out answer);
                if (status != 200) return CrossCreaseId.Problem(status, answer);
                current.Secret = CrossCreaseId.Str(answer, "secret"); // a change signs the other PCs out
                current.Save();
                return null;
            }, delegate(string error)
            {
                savePassword.Enabled = true;
                if (error == null)
                {
                    hasPassword = true;
                    accountMessage.ForeColor = Ui.Muted;
                    accountMessage.Text = first ? "Password saved. You can now also sign in with your name and password."
                                                : "Password changed. Your other PCs were signed out.";
                }
                else accountMessage.Text = error;
                relayout();
            });
        }

        // --- join / sign in ----------------------------------------------------------------------

        void BuildJoin()
        {
            int y = Title("Join CrossCreaseNet", pad);
            var about = AddText(y, "One friends list for every CrossCrease game. See who plays NHL 17, NHL 20 and NHL 27, chat and challenge them. Your ID works here and in every game (F3).", Ui.Muted);
            y += about.PreferredHeight + Ui.S(14);

            int half = (width - Ui.S(6)) / 2, h = Ui.S(34);
            createTab = new FlatButton { Text = "Join" };
            createTab.SetBounds(pad, y, half, h);
            createTab.Click += delegate { SetMode(Mode.Create); };
            signInTab = new FlatButton { Text = "Sign in" };
            signInTab.SetBounds(pad + half + Ui.S(6), y, half, h);
            signInTab.Click += delegate { SetMode(Mode.Code); };
            Controls.Add(createTab);
            Controls.Add(signInTab);
            y += h + Ui.S(14);

            int fields = y;
            nameLabel = new Label();
            nameBox = Field("CrossCrease name", ref y, false, nameLabel);
            nameBox.MaxLength = 16;
            int afterName = y;
            passwordLabel = new Label();
            passwordBox = Field("Password", ref y, true, passwordLabel);
            passwordBox.MaxLength = 128;
            int code = fields;
            codeLabel = new Label();
            codeBox = Field("Sign-in code", ref code, false, codeLabel);
            codeBox.MaxLength = 12;
            codeBox.CharacterCasing = CharacterCasing.Upper;

            action = new FlatButton { Kind = ButtonKind.Primary, Accent = Crease };
            action.Click += delegate { Submit(); };
            Controls.Add(action);
            message = new Label { ForeColor = Amber, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(message);
            hint = new Label { ForeColor = Ui.Muted, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(hint);
            switchWay = new FlatButton { Kind = ButtonKind.Ghost };
            switchWay.Click += delegate { SetMode(mode == Mode.Code ? Mode.Password : Mode.Code); };
            Controls.Add(switchWay);
            SetMode(Mode.Create);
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
            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                if ((string)box.Tag == "password") SavePassword(); else Submit();
            };
            Controls.Add(box);
            y += box.Height + Ui.S(10);
            return box;
        }

        void SetMode(Mode to)
        {
            mode = to;
            bool create = mode == Mode.Create;
            createTab.Kind = create ? ButtonKind.Secondary : ButtonKind.Ghost;
            signInTab.Kind = create ? ButtonKind.Ghost : ButtonKind.Secondary;
            createTab.Invalidate();
            signInTab.Invalidate();
            nameLabel.Visible = nameBox.Visible = mode != Mode.Code;
            passwordLabel.Visible = passwordBox.Visible = mode == Mode.Password;
            codeLabel.Visible = codeBox.Visible = mode == Mode.Code;
            switchWay.Visible = !create;
            switchWay.Text = mode == Mode.Code ? "Use name and password instead" : "Use a sign-in code instead";
            action.Text = create ? "Join CrossCreaseNet" : "Sign in";
            message.Text = "";
            Layout2();
            (mode == Mode.Code ? codeBox : nameBox).Focus();
        }

        // Places the action button, message, hint and the other way to sign in under the last field.
        void Layout2()
        {
            int y = (mode == Mode.Code ? codeBox.Bottom : mode == Mode.Password ? passwordBox.Bottom : nameBox.Bottom) + Ui.S(16);
            action.SetBounds(pad, y, width, Ui.S(38));
            y = action.Bottom + Ui.S(10);
            message.Top = y;
            if (message.Text.Length > 0) y += message.PreferredHeight + Ui.S(6);
            hint.Text = mode == Mode.Create
                ? "3 to 16 letters, numbers, - or _. No password needed: this PC keeps your ID, and the launcher and every CrossCrease game on it use it. To play on another PC, make a sign-in code here later, or add a password."
                : mode == Mode.Code
                    ? "On a PC that is signed in, open CrossCreaseNet in the launcher (or Your ID, the person icon in any game's F3 panel) and make a sign-in code. It works once, for 10 minutes."
                    : "For an ID that has a password.";
            hint.Top = y;
            y += hint.PreferredHeight;
            if (switchWay.Visible)
            {
                int w = switchWay.PreferredWidth();
                switchWay.SetBounds(pad - Ui.S(8), y + Ui.S(8), w, Ui.S(32));
                y = switchWay.Bottom;
            }
            ClientSize = new Size(width + pad * 2, y + pad);
        }

        void Submit()
        {
            if (busy) return;
            string name = nameBox.Text.Trim(), password = passwordBox.Text, code = codeBox.Text.Trim();
            string problem = null;
            Dictionary<string, object> body;
            if (mode == Mode.Create)
            {
                if (name.Length == 0) problem = "Choose your CrossCrease name.";
                body = new Dictionary<string, object> { { "op", "register" }, { "name", name } };
            }
            else if (mode == Mode.Code)
            {
                if (code.Length == 0) problem = "Enter the sign-in code from your other PC.";
                body = new Dictionary<string, object> { { "op", "signin_code" }, { "code", code } };
            }
            else
            {
                if (name.Length == 0 || password.Length == 0) problem = "Enter your CrossCrease name and password.";
                body = new Dictionary<string, object> { { "op", "signin" }, { "name", name }, { "password", password } };
            }
            if (problem != null) { ShowMessage(problem); return; }

            string idle = action.Text;
            action.Text = mode == Mode.Create ? "Joining..." : "Signing in...";
            action.Enabled = false;
            passwordBox.Text = "";
            Run(delegate
            {
                CrossCreaseId id;
                return CrossCreaseId.Join(body, out id);
            }, delegate(string error)
            {
                action.Enabled = true;
                if (error == null) { DialogResult = DialogResult.OK; return; }
                action.Text = idle;
                ShowMessage(error);
            });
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
