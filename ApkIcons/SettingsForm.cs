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
        readonly ThemedCheckBox _icons = new ThemedCheckBox("Показывать значки APK в Проводнике");
        readonly ThemedCheckBox _small = new ThemedCheckBox("Также в режимах «Таблица», «Список» и «Мелкие значки»") { Margin = new Padding(24, 4, 3, 4) };
        readonly ThemedCheckBox _autostart = new ThemedCheckBox("Запускать вместе с Windows (в трее)");
        readonly ThemedCheckBox _closeToTray = new ThemedCheckBox("Сворачивать в трей при закрытии окна");
        readonly ThemedCheckBox _autoUpdate = new ThemedCheckBox("Раз в день проверять обновления на GitHub");
        readonly Label _hint = NewLabel("", new Padding(24, 0, 3, 6));
        readonly Button _update = NewButton("Проверить обновления");
        readonly Button _cache = NewButton("Очистить кэш значков…");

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

            var note = NewLabel("Значки работают и без запущенной программы. В трее она нужна только для быстрых настроек и проверки обновлений.", new Padding(3, 0, 3, 8));
            var version = NewLabel(Updater.IsLocalBuild ? "Локальная сборка" : "Версия " + Updater.Current, new Padding(3, 0, 12, 0));
            var github = new LinkLabel { Text = "Страница на GitHub", AutoSize = true, Margin = new Padding(0) };

            var layout = NewPanel(FlowDirection.TopDown);
            layout.Dock = DockStyle.Fill;
            layout.Controls.AddRange(new Control[]
            {
                _icons, _small, _hint, _autostart, _closeToTray, _autoUpdate, note,
                NewPanel(FlowDirection.LeftToRight, _update, _cache),
                NewPanel(FlowDirection.LeftToRight, version, github)
            });
            Controls.Add(layout);

            _icons.Click += (s, e) => _app.ToggleIcons();
            _small.Click += (s, e) => _app.ToggleSmallIcons();
            _autostart.Click += (s, e) => _app.ToggleAutostart();
            _closeToTray.Click += (s, e) => _app.ToggleCloseToTray();
            _autoUpdate.Click += (s, e) => _app.ToggleAutoUpdate();
            _update.Click += (s, e) => _app.CheckUpdates(true);
            _cache.Click += (s, e) => _app.ClearCache();
            github.LinkClicked += (s, e) => _app.OpenGitHub();

            Theme.Attach(this);
            ShowState();
        }

        public void ShowState()
        {
            bool on = Installer.IsEnabled;
            _icons.Checked = _small.Enabled = on;
            _small.Checked = Installer.SmallIcons;
            _autostart.Checked = Installer.Autostart;
            _closeToTray.Checked = AppSettings.CloseToTray;
            _autoUpdate.Checked = AppSettings.AutoUpdate;
            _update.Enabled = _cache.Enabled = !_app.Busy;
            _hint.Visible = on && Installer.SmallIcons && Installer.OtherProgramChosen;
            _hint.Text = "Файлы .apk сейчас открывает другая программа, поэтому мелкие значки не появятся. " +
                         "Правый клик по файлу → «Открыть с помощью» → «Выбрать другое приложение» → APK Icons → «Всегда».";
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

        static FlowLayoutPanel NewPanel(FlowDirection direction, params Control[] controls)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = direction, WrapContents = false, Margin = new Padding(0, 4, 0, 4) };
            panel.Controls.AddRange(controls);
            return panel;
        }

        static Label NewLabel(string text, Padding margin) =>
            new Label { Text = text, AutoSize = true, MaximumSize = new Size(400, 0), Margin = margin, Tag = "muted" };

        static Button NewButton(string text) =>
            new Button { Text = text, AutoSize = true, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(3, 3, 6, 3) };
    }
}
