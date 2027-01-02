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

        const string DefaultUrl = "https://net.crosscrease.com/v1";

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
            // A fresh request id: the ID service refuses a signature it has already seen (replay guard).
            var rid = new byte[16];
            using (var random = System.Security.Cryptography.RandomNumberGenerator.Create()) random.GetBytes(rid);
            data = new Dictionary<string, object>(data);
            data["rid"] = BitConverter.ToString(rid).Replace("-", "").ToLowerInvariant();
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

        // --- Sign in with Discord: the browser does the Discord part; this PC proves it started the
        // sign-in with a random secret whose SHA-256 went to the ID service first.

        public static string NewPollSecret(out string hash)
        {
            var bytes = new byte[32];
            using (var random = System.Security.Cryptography.RandomNumberGenerator.Create()) random.GetBytes(bytes);
            string secret = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            using (var sha = System.Security.Cryptography.SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(secret))).Replace("-", "").ToLowerInvariant();
            return secret;
        }

        // Opens Discord in the browser. Returns null and the sign-in's state, or a message.
        public static string StartDiscord(CrossCreaseId connectTo, string pollHash, out string state)
        {
            state = null;
            Dictionary<string, object> answer;
            var data = new Dictionary<string, object> { { "op", connectTo != null ? "discord_connect" : "discord_start" }, { "poll", pollHash } };
            int status = connectTo != null ? connectTo.Call(data, out answer) : Post(data, out answer);
            if (status != 200) return Problem(status, answer);
            string url = Str(answer, "url");
            if (!url.StartsWith("https://", StringComparison.Ordinal) && !url.StartsWith("http://127.0.0.1", StringComparison.Ordinal))
                return "Sign in with Discord did not start. Try again.";
            try { System.Diagnostics.Process.Start(url); }
            catch { return "Your web browser could not be opened."; }
            state = Str(answer, "state");
            return null;
        }

        public static int PollDiscord(string state, string secret, string name, out Dictionary<string, object> answer)
        {
            var body = new Dictionary<string, object> { { "op", "discord_poll" }, { "state", state }, { "poll", secret } };
            if (name != null) body["name"] = name;
            return Post(body, out answer);
        }

        // An ID from a Discord result: saved on this PC. Null and the ID, or a message.
        public static string Keep(Dictionary<string, object> answer, out CrossCreaseId id)
        {
            id = new CrossCreaseId { Id = Str(answer, "id"), Name = Str(answer, "name"), Secret = Str(answer, "secret") };
            try { id.Save(); return null; }
            catch (Exception ex) { id = null; return "Your CrossCrease ID could not be saved on this PC: " + ex.Message; }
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
            topBar.SetProfile(id == null ? null : id.Id, id == null ? null : id.Name);
        }

        void ShowCrossCreaseNet()
        {
            var before = CrossCreaseId.Load();
            using (var dialog = new CrossCreaseNetDialog(before)) dialog.ShowDialog(DialogOwner);
            RefreshCrossCreaseNetButton();
            var after = CrossCreaseId.Load();
            if ((before == null) != (after == null) || (before != null && before.Id != after.Id)) friends.Start(); // joined, signed in or out
            if (after != null && !friends.Visible) SetFriendsOpen(true);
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
        static readonly Color DiscordBlurple = Color.FromArgb(88, 101, 242);
        Mode mode = Mode.Create;
        bool busy;
        // Sign in with Discord: the running sign-in (state + secret), and its generation for Cancel.
        string discordState, discordSecret;
        int discordGeneration;
        bool discordNaming; // a new player from Discord chooses the CrossCrease name
        FlatButton discordButton, cancelDiscord;
        Label discordLabel, discordText;
        FlatButton connectDiscord, disconnectDiscord;
        string discordName = "";
        // Join / sign in
        FlatButton createTab, signInTab, action, switchWay;
        SettingTextBox nameBox, codeBox, passwordBox;
        Label nameLabel, codeLabel, passwordLabel, message, hint;
        // Signed in
        CrossCreaseId current;
        bool? hasPassword;
        // Messages from players who are not friends (null until the ID service answered, or an older
        // service without the setting).
        bool? openChat;
        Label messagesTitle;
        CheckBox openChatBox;
        // Invites to play: from players who are not friends (on by default), and Do not disturb
        // (nobody can invite; everyone sees a red status). Null like openChat.
        bool? openInvites, dnd;
        Label invitesTitle, dndHint;
        CheckBox openInvitesBox, dndBox;
        Label warning, codeText, codeHint, passwordTitle, passwordHint, accountMessage, oldLabel;
        FlatButton makeCode, makeWebCode, savePassword, done, signOut;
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

        // Polls the ID service every 2 seconds until Discord answered (or 10 minutes, or Cancel).
        void WaitForDiscord(string state, string secret, Action<int, Dictionary<string, object>> done)
        {
            int generation = ++discordGeneration;
            discordState = state;
            discordSecret = secret;
            var worker = new Thread(delegate()
            {
                var until = DateTime.UtcNow.AddMinutes(10);
                int status = 0;
                var answer = new Dictionary<string, object>();
                while (DateTime.UtcNow < until && generation == discordGeneration)
                {
                    Thread.Sleep(2000);
                    if (generation != discordGeneration) return;
                    status = CrossCreaseId.PollDiscord(state, secret, null, out answer);
                    object pending;
                    if (status == 0 || (status == 200 && answer.TryGetValue("pending", out pending) && pending is bool && (bool)pending)) continue;
                    break;
                }
                if (generation != discordGeneration) return;
                if (DateTime.UtcNow >= until) { status = 408; answer = new Dictionary<string, object> { { "error", "Discord sign-in took too long. Try again." } }; }
                int s2 = status; var a2 = answer;
                try { BeginInvoke((MethodInvoker)delegate { if (generation == discordGeneration) done(s2, a2); }); }
                catch (InvalidOperationException) { }
            }) { IsBackground = true };
            worker.Start();
        }

        static bool Flag(Dictionary<string, object> answer, string key)
        {
            object value;
            return answer.TryGetValue(key, out value) && value is bool && (bool)value;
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
            warning = AddText(y, "No password or Discord yet. Your ID lives on this PC: connect Discord, add a password or sign in on another PC, so you keep it if this PC is lost.", Amber);
            warning.Visible = false;

            var codeTitle = new Label { Text = "One-time sign-in codes", Font = Ui.HeavyFont(11f), AutoSize = true };
            Controls.Add(codeTitle);
            codeHint = new Label { Text = "Use a website code for crosscrease.com. Only use a PC code to sign in on another computer. Never share either code.", ForeColor = Ui.Muted, MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(codeHint);
            codeText = new Label { Font = Ui.HeavyFont(20f), AutoSize = true, Visible = false };
            Controls.Add(codeText);
            makeCode = new FlatButton { Kind = ButtonKind.Secondary, Text = "Make PC code" };
            makeCode.Click += delegate { MakeCode(false); };
            Controls.Add(makeCode);
            makeWebCode = new FlatButton { Kind = ButtonKind.Secondary, Text = "Make website code" };
            makeWebCode.Click += delegate { MakeCode(true); };
            Controls.Add(makeWebCode);

            discordLabel = new Label { Text = "Discord", Font = Ui.HeavyFont(11f), AutoSize = true };
            Controls.Add(discordLabel);
            discordText = new Label { ForeColor = Ui.Muted, MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(discordText);
            connectDiscord = new FlatButton { Kind = ButtonKind.Primary, Accent = DiscordBlurple, Text = "Connect Discord", Mark = ButtonMark.Discord };
            connectDiscord.Click += delegate { ConnectDiscord(); };
            Controls.Add(connectDiscord);
            disconnectDiscord = new FlatButton { Kind = ButtonKind.Ghost, Text = "Disconnect Discord" };
            disconnectDiscord.Click += delegate { DisconnectDiscord(); };
            Controls.Add(disconnectDiscord);

            messagesTitle = new Label { Text = "Messages", Font = Ui.HeavyFont(11f), AutoSize = true, Visible = false };
            Controls.Add(messagesTitle);
            openChatBox = new CheckBox { Text = "Players who are not my friends can message me", AutoSize = true, FlatStyle = FlatStyle.Flat, Visible = false };
            openChatBox.CheckedChanged += delegate { SaveOpenChat(); };
            Controls.Add(openChatBox);
            invitesTitle = new Label { Text = "Invites to play", Font = Ui.HeavyFont(11f), AutoSize = true, Visible = false };
            Controls.Add(invitesTitle);
            openInvitesBox = new CheckBox { Text = "Players who are not my friends can invite me", AutoSize = true, FlatStyle = FlatStyle.Flat, Visible = false };
            openInvitesBox.CheckedChanged += delegate { SaveInviteSetting(false); };
            Controls.Add(openInvitesBox);
            dndBox = new CheckBox { Text = "Do not disturb", AutoSize = true, FlatStyle = FlatStyle.Flat, Visible = false };
            dndBox.CheckedChanged += delegate { SaveInviteSetting(true); };
            Controls.Add(dndBox);
            dndHint = new Label { Text = "Stops every invite to play, from friends too. Players see a red dot on you and are told why.",
                                  ForeColor = Ui.Muted, MaximumSize = new Size(width, 0), AutoSize = true, Visible = false };
            Controls.Add(dndHint);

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
                    (hasPassword == false && discordName.Length == 0 ? " Your ID has no password or Discord: connect Discord, add a password or make a sign-in code on another PC first, or you cannot sign in again." : ""),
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
                    discordName = CrossCreaseId.Str((Dictionary<string, object>)self, "discord");
                    if (((Dictionary<string, object>)self).TryGetValue("openChat", out value) && value is bool) openChat = (bool)value;
                    if (((Dictionary<string, object>)self).TryGetValue("openInvites", out value) && value is bool) openInvites = (bool)value;
                    if (((Dictionary<string, object>)self).TryGetValue("dnd", out value) && value is bool) dnd = (bool)value;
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
            bool showWarning = hasPassword == false && discordName.Length == 0;
            warning.Visible = showWarning;
            if (showWarning) { warning.Top = y; y += warning.PreferredHeight + Ui.S(14); }
            codeTitle.Location = new Point(pad, y); y += codeTitle.PreferredHeight + Ui.S(4);
            codeHint.Location = new Point(pad, y); y += codeHint.PreferredHeight + Ui.S(8);
            if (codeText.Text.Length > 0) { codeText.Location = new Point(pad - Ui.S(2), y); y += codeText.PreferredHeight + Ui.S(6); }
            int codeWidth = (width - Ui.S(10)) / 2;
            makeCode.SetBounds(pad, y, codeWidth, Ui.S(34));
            makeWebCode.SetBounds(pad + width - codeWidth, y, codeWidth, Ui.S(34));
            y += Ui.S(34) + Ui.S(18);

            bool waiting = discordState != null;
            discordLabel.Visible = discordText.Visible = hasPassword.HasValue;
            bool showConnect = hasPassword.HasValue && discordName.Length == 0, showDisconnect = hasPassword.HasValue && discordName.Length > 0;
            connectDiscord.Visible = showConnect;
            disconnectDiscord.Visible = showDisconnect;
            if (hasPassword.HasValue)
            {
                discordLabel.Location = new Point(pad, y); y += discordLabel.PreferredHeight + Ui.S(4);
                discordText.Text = waiting ? "Finish in your web browser: log in to Discord if asked and choose Authorize."
                    : discordName.Length > 0 ? "Sign in with Discord as " + discordName + " opens this ID on any PC."
                    : "Then Sign in with Discord opens this ID on any PC, no code or password needed.";
                discordText.Location = new Point(pad, y); y += discordText.PreferredHeight + Ui.S(8);
                if (showConnect)
                {
                    connectDiscord.Text = waiting ? "Cancel" : "Connect Discord";
                    connectDiscord.Kind = waiting ? ButtonKind.Secondary : ButtonKind.Primary;
                    connectDiscord.Mark = waiting ? ButtonMark.None : ButtonMark.Discord;
                    connectDiscord.SetBounds(pad, y, width, Ui.S(38)); y += Ui.S(38) + Ui.S(18);
                }
                if (showDisconnect)
                {
                    int dw = disconnectDiscord.PreferredWidth();
                    disconnectDiscord.SetBounds(pad - Ui.S(8), y - Ui.S(4), dw, Ui.S(32)); y += Ui.S(28) + Ui.S(18);
                }
            }

            messagesTitle.Visible = openChatBox.Visible = openChat.HasValue;
            if (openChat.HasValue)
            {
                messagesTitle.Location = new Point(pad, y); y += messagesTitle.PreferredHeight + Ui.S(6);
                if (openChatBox.Checked != openChat.Value) { loadingOpenChat = true; openChatBox.Checked = openChat.Value; loadingOpenChat = false; }
                openChatBox.Location = new Point(pad, y); y += openChatBox.PreferredSize.Height + Ui.S(18);
            }

            invitesTitle.Visible = openInvites.HasValue || dnd.HasValue;
            openInvitesBox.Visible = openInvites.HasValue;
            dndBox.Visible = dndHint.Visible = dnd.HasValue;
            if (invitesTitle.Visible)
            {
                invitesTitle.Location = new Point(pad, y); y += invitesTitle.PreferredHeight + Ui.S(6);
                loadingInvites = true;
                if (openInvites.HasValue)
                {
                    openInvitesBox.Checked = openInvites.Value;
                    openInvitesBox.Location = new Point(pad, y); y += openInvitesBox.PreferredSize.Height + Ui.S(4);
                }
                if (dnd.HasValue)
                {
                    dndBox.Checked = dnd.Value;
                    dndBox.Location = new Point(pad, y); y += dndBox.PreferredSize.Height + Ui.S(2);
                    dndHint.Location = new Point(pad, y); y += dndHint.PreferredHeight;
                }
                loadingInvites = false;
                y += Ui.S(14);
            }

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
        bool loadingOpenChat, loadingInvites;

        // The two "Invites to play" boxes, saved on the ID service at once like the box above:
        // invites from players who are not friends, or Do not disturb (no invites from anyone).
        void SaveInviteSetting(bool forDnd)
        {
            CheckBox box = forDnd ? dndBox : openInvitesBox;
            bool? known = forDnd ? dnd : openInvites;
            if (loadingInvites || !known.HasValue) return;
            bool wanted = box.Checked;
            if (wanted == known.Value) return;
            box.Enabled = false;
            var me = current;
            var worker = new Thread(delegate()
            {
                Dictionary<string, object> answer = null;
                int status = 0;
                try { status = me.Call(new Dictionary<string, object> { { "op", "invite_settings" }, { forDnd ? "dnd" : "open", wanted } }, out answer); }
                catch { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        box.Enabled = true;
                        if (status == 200)
                        {
                            if (forDnd) dnd = wanted; else openInvites = wanted;
                            accountMessage.ForeColor = Ui.Muted;
                            accountMessage.Text = forDnd ? (wanted ? "Do not disturb is on. Nobody can invite you to play." : "Do not disturb is off.")
                                : wanted ? "Players who are not your friends can invite you to play." : "Only your friends can invite you to play now.";
                        }
                        else
                        {
                            accountMessage.ForeColor = Amber;
                            accountMessage.Text = CrossCreaseId.Problem(status, answer);
                        }
                        relayout();
                    });
                }
                catch (InvalidOperationException) { } // dialog closed meanwhile
            }) { IsBackground = true };
            worker.Start();
        }

        // The "messages from players who are not friends" box: saved on the ID service at once (every
        // PC and game panel follows it). Friends can always write.
        void SaveOpenChat()
        {
            if (loadingOpenChat || !openChat.HasValue) return;
            bool wanted = openChatBox.Checked;
            if (wanted == openChat.Value) return;
            openChatBox.Enabled = false;
            var me = current;
            var worker = new Thread(delegate()
            {
                Dictionary<string, object> answer = null;
                int status = 0;
                try { status = me.Call(new Dictionary<string, object> { { "op", "chat_settings" }, { "open", wanted } }, out answer); }
                catch { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        openChatBox.Enabled = true;
                        if (status == 200)
                        {
                            openChat = wanted;
                            accountMessage.ForeColor = Ui.Muted;
                            accountMessage.Text = wanted ? "Players who are not your friends can message you." : "Only your friends can message you now.";
                        }
                        else
                        {
                            accountMessage.ForeColor = Amber;
                            accountMessage.Text = CrossCreaseId.Problem(status, answer);
                            loadingOpenChat = true; openChatBox.Checked = openChat.Value; loadingOpenChat = false;
                        }
                        relayout();
                    });
                }
                catch (InvalidOperationException) { } // dialog closed meanwhile
            }) { IsBackground = true };
            worker.Start();
        }

        void ConnectDiscord()
        {
            if (discordState != null) { discordGeneration++; discordState = null; relayout(); return; } // Cancel
            if (busy) return;
            accountMessage.ForeColor = Amber;
            accountMessage.Text = "";
            string hash, secret = CrossCreaseId.NewPollSecret(out hash), state = null;
            connectDiscord.Enabled = false;
            Run(delegate { return CrossCreaseId.StartDiscord(current, hash, out state); }, delegate(string error)
            {
                connectDiscord.Enabled = true;
                if (error != null) { accountMessage.Text = error; relayout(); return; }
                discordState = state;
                relayout();
                WaitForDiscord(state, secret, delegate(int status, Dictionary<string, object> answer)
                {
                    discordState = null;
                    if (status == 200 && answer.ContainsKey("connected"))
                    {
                        discordName = CrossCreaseId.Str(answer, "connected");
                        accountMessage.ForeColor = Ui.Muted;
                        accountMessage.Text = "Discord connected: Sign in with Discord now works on any PC.";
                    }
                    else accountMessage.Text = CrossCreaseId.Problem(status, answer);
                    relayout();
                });
            });
        }

        void DisconnectDiscord()
        {
            if (busy) return;
            Run(delegate
            {
                Dictionary<string, object> answer;
                int status = current.Call(new Dictionary<string, object> { { "op", "discord_disconnect" } }, out answer);
                return status == 200 ? null : CrossCreaseId.Problem(status, answer);
            }, delegate(string error)
            {
                if (error == null) { discordName = ""; accountMessage.ForeColor = Ui.Muted; accountMessage.Text = "Discord no longer signs in to this ID."; }
                else { accountMessage.ForeColor = Amber; accountMessage.Text = error; }
                relayout();
            });
        }

        void MakeCode(bool website)
        {
            if (busy) return;
            makeCode.Enabled = makeWebCode.Enabled = false;
            codeText.Text = "";
            codeText.Visible = false;
            accountMessage.ForeColor = Amber;
            accountMessage.Text = "";
            string code = null;
            Run(delegate
            {
                Dictionary<string, object> answer;
                int status = current.Call(new Dictionary<string, object> { { "op", website ? "make_web_code" : "make_code" } }, out answer);
                if (status != 200) return CrossCreaseId.Problem(status, answer);
                code = CrossCreaseId.Str(answer, "code");
                return null;
            }, delegate(string error)
            {
                makeCode.Enabled = makeWebCode.Enabled = true;
                if (error == null)
                {
                    codeText.Text = code;
                    codeText.Visible = true;
                    codeHint.Text = website
                        ? "Enter this code only on crosscrease.com to comment. It works once and expires in 15 minutes."
                        : "Use this code on the other PC only. It works once and expires in 10 minutes. Never type it into a website.";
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
            var about = AddText(y, "One friends list for every NHL game on CrossCreaseNet. See who plays NHL 17, NHL 20, NHL 24 (ICEHOUSE) and NHL 27, chat and challenge them. Your ID works here and in every game (F3).", Ui.Muted);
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

            action = new FlatButton { Kind = ButtonKind.Primary, Accent = Crease, Mark = ButtonMark.CrossCrease };
            action.Click += delegate { Submit(); };
            Controls.Add(action);
            message = new Label { ForeColor = Amber, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(message);
            hint = new Label { ForeColor = Ui.Muted, Location = new Point(pad, y), MaximumSize = new Size(width, 0), AutoSize = true };
            Controls.Add(hint);
            switchWay = new FlatButton { Kind = ButtonKind.Ghost };
            switchWay.Click += delegate { SetMode(mode == Mode.Code ? Mode.Password : Mode.Code); };
            Controls.Add(switchWay);
            discordButton = new FlatButton { Kind = ButtonKind.Primary, Accent = DiscordBlurple, Mark = ButtonMark.Discord };
            discordButton.Click += delegate { SignInWithDiscord(); };
            Controls.Add(discordButton);
            cancelDiscord = new FlatButton { Kind = ButtonKind.Secondary, Text = "Cancel", Visible = false };
            cancelDiscord.Click += delegate { EndDiscord(); SetMode(Mode.Create); };
            Controls.Add(cancelDiscord);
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
            discordButton.Text = create ? "Join with Discord" : "Sign in with Discord";
            message.Text = "";
            Layout2();
            (mode == Mode.Code ? codeBox : nameBox).Focus();
        }

        // Places the action button, message, hint and the other way to sign in under the last field.
        void Layout2()
        {
            bool waiting = discordState != null && !discordNaming;
            createTab.Visible = signInTab.Visible = !waiting && !discordNaming;
            nameLabel.Visible = nameBox.Visible = !waiting && (discordNaming || mode != Mode.Code);
            codeLabel.Visible = codeBox.Visible = !waiting && !discordNaming && mode == Mode.Code;
            passwordLabel.Visible = passwordBox.Visible = !waiting && !discordNaming && mode == Mode.Password;
            // Control.Visible reads false until the window is shown: lay out from these, not from it.
            bool showAction = !waiting, showDiscord = !waiting && !discordNaming, showCancel = waiting || discordNaming;
            bool showSwitch = mode != Mode.Create && !waiting && !discordNaming;
            action.Visible = showAction;
            discordButton.Visible = showDiscord;
            cancelDiscord.Visible = showCancel;
            switchWay.Visible = showSwitch;
            int y = (waiting ? createTab.Top : mode == Mode.Code && !discordNaming ? codeBox.Bottom : mode == Mode.Password ? passwordBox.Bottom : nameBox.Bottom) + Ui.S(16);
            if (showAction)
            {
                action.SetBounds(pad, y, width, Ui.S(38));
                y = action.Bottom + Ui.S(8);
            }
            if (showDiscord)
            {
                discordButton.SetBounds(pad, y, width, Ui.S(38));
                y = discordButton.Bottom + Ui.S(10);
            }
            if (showCancel)
            {
                cancelDiscord.SetBounds(pad, y, width, Ui.S(34));
                y = cancelDiscord.Bottom + Ui.S(10);
            }
            message.Top = y;
            if (message.Text.Length > 0) y += message.PreferredHeight + Ui.S(6);
            hint.Text = waiting
                ? "Finish in your web browser: log in to Discord if asked and choose Authorize. This window continues on its own."
                : discordNaming
                ? "Signed in with Discord as " + discordName + ". Choose your CrossCrease name; Discord signs in to it from now on, on any PC."
                : mode == Mode.Create
                ? "3 to 16 letters, numbers, - or _, starting with a letter. No password needed: this PC keeps your ID, and the launcher and every CrossCrease game on it use it. To play on another PC, make a sign-in code here later, or add a password."
                : mode == Mode.Code
                    ? "On a PC that is signed in, open CrossCreaseNet in the launcher (or Your ID, the person icon in any game's F3 panel) and make a sign-in code. It works once, for 10 minutes."
                    : "For an ID that has a password.";
            hint.Top = y;
            y += hint.PreferredHeight;
            if (showSwitch)
            {
                int w = switchWay.PreferredWidth();
                switchWay.SetBounds(pad - Ui.S(8), y + Ui.S(8), w, Ui.S(32));
                y = switchWay.Bottom;
            }
            ClientSize = new Size(width + pad * 2, y + pad);
        }

        void EndDiscord()
        {
            discordGeneration++;
            discordState = discordSecret = null;
            discordNaming = false;
        }

        void SignInWithDiscord()
        {
            if (busy) return;
            string hash, secret = CrossCreaseId.NewPollSecret(out hash), state = null;
            discordButton.Enabled = false;
            Run(delegate { return CrossCreaseId.StartDiscord(null, hash, out state); }, delegate(string error)
            {
                discordButton.Enabled = true;
                if (error != null) { ShowMessage(error); return; }
                message.Text = "";
                discordState = state;
                Layout2();
                WaitForDiscord(state, secret, DiscordAnswered);
            });
        }

        void DiscordAnswered(int status, Dictionary<string, object> answer)
        {
            if (status == 200 && Flag(answer, "needName"))
            {
                discordNaming = true;
                discordName = CrossCreaseId.Str(answer, "discordName");
                nameBox.Text = CrossCreaseId.Str(answer, "suggested");
                action.Text = "Join CrossCreaseNet";
                message.Text = "";
                Layout2();
                nameBox.Focus();
                return;
            }
            if (status == 200 && CrossCreaseId.Str(answer, "secret").Length > 0)
            {
                CrossCreaseId id;
                string error = CrossCreaseId.Keep(answer, out id);
                EndDiscord();
                if (error == null) { DialogResult = DialogResult.OK; return; }
                Layout2();
                ShowMessage(error);
                return;
            }
            EndDiscord();
            Layout2();
            ShowMessage(CrossCreaseId.Problem(status, answer));
        }

        void Submit()
        {
            if (busy) return;
            if (discordNaming)
            {
                string chosen = nameBox.Text.Trim();
                if (chosen.Length == 0) { ShowMessage("Choose your CrossCrease name."); return; }
                string state = discordState, secret = discordSecret;
                action.Enabled = false;
                int status = 0;
                Dictionary<string, object> answer = null;
                Run(delegate { status = CrossCreaseId.PollDiscord(state, secret, chosen, out answer); return null; }, delegate(string ignored)
                {
                    action.Enabled = true;
                    if (status == 409 || status == 400) { ShowMessage(CrossCreaseId.Problem(status, answer)); return; }
                    DiscordAnswered(status, answer);
                });
                return;
            }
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
