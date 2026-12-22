using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace CrossCrease
{
    // The donation link: a quiet heart in the top bar. Pointing at it fills it and shows a small card that
    // says what it is and what donations pay for; a click opens the support page in the browser. Nothing
    // else asks for money: no window, no badge, and the heart fills by itself only once per player.
    sealed class SupportCard : Control
    {
        const string Heading = "Support CrossCrease";
        const string Body = "Playing is free. Donations help with development and server costs.";
        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;

        readonly Font title = new Font("Segoe UI Semibold", 10.5f, FontStyle.Bold), text = new Font("Segoe UI", 9f);

        public SupportCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Visible = false;
            BackColor = Color.FromArgb(28, 31, 38); // as the menus
            int pad = Ui.S(14), width = Ui.S(200);
            Size = new Size(width + pad * 2, BodyTop + TextRenderer.MeasureText(Body, text, new Size(width, int.MaxValue), Wrap).Height + Ui.S(13));
        }

        int BodyTop { get { return Ui.S(11) + title.Height + Ui.S(3); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            using (var pen = new Pen(Color.FromArgb(60, 66, 78))) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            int pad = Ui.S(14);
            TextRenderer.DrawText(g, Heading, title, new Point(pad, Ui.S(11)), Ui.Text, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Body, text, new Rectangle(pad, BodyTop, Width - pad * 2, Height - BodyTop), Ui.Muted, Wrap);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { title.Dispose(); text.Dispose(); }
            base.Dispose(disposing);
        }
    }

    public sealed partial class MainForm
    {
        // The website forwards this address to the donation page, so the service behind it can change
        // without a launcher release.
        const string SupportPage = Web.Site + "/support";
        const string SupportShownSetting = "support_heart_shown";

        SupportCard supportCard;
        Timer supportDelay, supportFirst;

        void BuildSupport()
        {
            supportCard = new SupportCard();
            Controls.Add(supportCard);
            // A short wait, so the card does not flash when the mouse only passes over the heart.
            supportDelay = new Timer { Interval = 150 };
            supportDelay.Tick += delegate { supportDelay.Stop(); ShowSupportCard(); };
            topBar.SupportHover += delegate { supportCard.Visible = false; supportDelay.Stop(); if (topBar.SupportHot) supportDelay.Start(); };
            topBar.SupportClicked += delegate
            {
                supportDelay.Stop();
                supportCard.Visible = false;
                try { Process.Start(SupportPage); } catch { }
            };
        }

        void ShowSupportCard()
        {
            if (!topBar.SupportHot) return;
            var heart = topBar.SupportBox;
            int margin = Ui.S(8), x = topBar.Left + heart.X + (heart.Width - supportCard.Width) / 2;
            x = Math.Max(margin, Math.Min(x, ClientSize.Width - supportCard.Width - margin));
            supportCard.Location = new Point(x, topBar.Bottom + Ui.S(4));
            supportCard.BringToFront();
            supportCard.Visible = true;
        }

        // Once per player: the heart fills for a moment, so it is noticed. It waits until the launcher is
        // the window in use, or it would play unseen (started to the tray, behind a game or a dialog).
        void BeginSupportFirstLook()
        {
            if (supportFirst != null || LauncherSetting(SupportShownSetting) is bool) return;
            supportFirst = new Timer { Interval = 2500 };
            supportFirst.Tick += delegate
            {
                if (Form.ActiveForm != this || !Visible || Opacity < 1 || WindowState == FormWindowState.Minimized) return;
                supportFirst.Stop();
                SetLauncherSetting(SupportShownSetting, true);
                topBar.BeatSupport();
            };
            supportFirst.Start();
        }
    }
}
