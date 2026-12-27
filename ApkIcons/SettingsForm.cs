using System;
using System.Drawing;
using System.Windows.Forms;

namespace ApkIcons
{
    /// <summary>Окно параметров. Каждый флажок применяется сразу.</summary>
    sealed class SettingsForm : Form
    {
        readonly TrayApp _app;
        bool _minimized;
        readonly ThemedCheckBox _icons = new ThemedCheckBox(Localization.Text("ShowIcons"));
        readonly ThemedCheckBox _small = new ThemedCheckBox(Localization.Text("SmallIcons")) { Margin = Indent(4, 4) };
        readonly ThemedCheckBox _autostart = new ThemedCheckBox(Localization.Text("Autostart"));
        readonly ThemedCheckBox _closeToTray = new ThemedCheckBox(Localization.Text("CloseToTray"));
        readonly ThemedCheckBox _autoUpdate = new ThemedCheckBox(Localization.Text("AutoUpdate"));
        readonly Label _hint = NewLabel(Localization.Text("OtherProgram"), Indent(0, 6));
        readonly LinkLabel _open = NewLink("");
        readonly Button _update = NewButton(Localization.Text("CheckUpdates"));
        readonly Button _cache = NewButton(Localization.Text("ClearCache"));

        public SettingsForm(TrayApp app)
        {
            _app = app;
            Text = "APK Icons";
            Icon = TrayApp.LoadIcon(new Size(32, 32));
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);

            var note = NewLabel(Localization.Text("Note"), new Padding(3, 0, 3, 8));
            var version = NewLabel(Updater.IsLocalBuild ? Localization.Text("LocalBuild") : Localization.Text("Version", Updater.Current), new Padding(3, 0, 12, 0));
            var github = NewLink(Localization.Text("GitHub"));
            var language = NewLink(Localization.Text("LanguageMenu") + ": " + Localization.Text("Language") + " ▾");

            var layout = NewPanel(FlowDirection.TopDown);
            layout.Dock = DockStyle.Fill;
            layout.Controls.AddRange(new Control[]
            {
                _icons, _small, _open, _hint, _autostart, _closeToTray, _autoUpdate, note,
                NewPanel(FlowDirection.LeftToRight, _update, _cache),
                NewPanel(FlowDirection.LeftToRight, version, github, language)
            });
            Controls.Add(layout);
            if (Localization.RightToLeft) Mirror(layout);

            _icons.Click += (s, e) => _app.ToggleIcons();
            _small.Click += (s, e) => _app.ToggleSmallIcons();
            _autostart.Click += (s, e) => _app.ToggleAutostart();
            _closeToTray.Click += (s, e) => _app.ToggleCloseToTray();
            _autoUpdate.Click += (s, e) => _app.ToggleAutoUpdate();
            _update.Click += (s, e) => _app.CheckUpdates(true);
            _cache.Click += (s, e) => _app.ClearCache();
            language.LinkClicked += (s, e) => _app.ShowLanguageMenu(language);
            github.LinkClicked += (s, e) => _app.OpenGitHub();

            _open.Margin = Indent(4, 8);
            _open.LinkClicked += (s, e) => _app.ShowOpenMenu(_open);

            Theme.Attach(this);
            ShowState();
        }

        public void ShowState()
        {
            bool on = Installer.IsEnabled;
            _icons.Checked = _small.Enabled = _open.Enabled = on;
            _open.Text = Localization.Text("DoubleClick") + ": " + OpenActionForm.Title(OpenAction.Mode) + " ▾";
            _small.Checked = Installer.SmallIcons;
            _autostart.Checked = Installer.Autostart;
            _closeToTray.Checked = AppSettings.CloseToTray;
            _autoUpdate.Checked = AppSettings.AutoUpdate;
            _update.Enabled = _cache.Enabled = !_app.Busy;
            _hint.Visible = on && Installer.OtherProgramChosen;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState != FormWindowState.Minimized || !IsHandleCreated) return;
            _minimized = true;
            BeginInvoke((Action)Close);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && e.CloseReason == CloseReason.UserClosing) _app.WindowClosed(_minimized);
        }

        public static FlowLayoutPanel NewPanel(FlowDirection direction, params Control[] controls)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = direction, WrapContents = false, Margin = new Padding(0, 4, 0, 4) };
            panel.Controls.AddRange(controls);
            return panel;
        }

        public static Label NewLabel(string text, Padding margin) =>
            new Label { Text = text, AutoSize = true, MaximumSize = new Size(400, 0), Margin = margin, Tag = "muted", UseMnemonic = false };

        /// <summary>
        /// Раскладка справа налево. Панели зеркалим сами, а направление письма задаём только элементам с текстом:
        /// так порядок не зависит от того, как WinForms переворачивает отступы.
        /// </summary>
        public static void Mirror(FlowLayoutPanel panel)
        {
            if (panel.FlowDirection == FlowDirection.LeftToRight) panel.FlowDirection = FlowDirection.RightToLeft;
            foreach (Control c in panel.Controls)
            {
                if (panel.FlowDirection == FlowDirection.TopDown) c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                if (c is FlowLayoutPanel inner) Mirror(inner);
                else c.RightToLeft = RightToLeft.Yes;
            }
        }

        static LinkLabel NewLink(string text) => new LinkLabel { Text = text, AutoSize = true, Margin = new Padding(0, 0, 12, 0) };

        /// <summary>Отступ с той стороны, откуда начинается строка.</summary>
        static Padding Indent(int top, int bottom) =>
            Localization.RightToLeft ? new Padding(3, top, 24, bottom) : new Padding(24, top, 3, bottom);

        public static Button NewButton(string text) =>
            new Button { Text = text, AutoSize = true, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(3, 3, 6, 3) };
    }
}
