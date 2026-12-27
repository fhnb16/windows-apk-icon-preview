using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ApkIcons
{
    /// <summary>Значок в трее и все действия, общие для его меню и окна параметров.</summary>
    sealed class TrayApp : ApplicationContext
    {
        const string Title = "APK Icons";

        readonly Control _ui = new Control();       // через него другие потоки обращаются к потоку интерфейса
        readonly NotifyIcon _tray;
        readonly Timer _timer = new Timer { Interval = 30 * 1000 };
        SettingsForm _window;
        Updater.Update _found;
        bool _busy;

        /// <summary>Идёт проверка обновлений, загрузка или очистка кэша.</summary>
        public bool Busy
        {
            get => _busy;
            private set { _busy = value; _window?.ShowState(); }
        }

        public TrayApp(bool showWindow)
        {
            _ui.CreateControl();
            var handle = _ui.Handle;

            _tray = new NotifyIcon { Icon = LoadIcon(SystemInformation.SmallIconSize), Text = Title, ContextMenuStrip = BuildMenu(), Visible = true };
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
            _tray.BalloonTipClicked += (s, e) =>
            {
                if (_found != null) OfferUpdate(_found);
                else ShowWindow();
            };

            _timer.Tick += (s, e) =>
            {
                _timer.Interval = 60 * 60 * 1000;
                if (AppSettings.AutoUpdate && !Updater.IsLocalBuild && !Busy &&
                    DateTime.UtcNow.Ticks - AppSettings.LastUpdateCheck > TimeSpan.TicksPerDay)
                    CheckUpdates(false);
            };
            _timer.Start();

            SingleInstance.OnExitRequested(() => _ui.BeginInvoke((Action)Exit));
            if (showWindow) ShowWindow();
        }

        public static Icon LoadIcon(Size size)
        {
            using (var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico")) return new Icon(stream, size);
        }

        ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            ToolStripMenuItem Item(string text, Action action)
            {
                var item = new ToolStripMenuItem(text, null, (s, e) => action());
                menu.Items.Add(item);
                return item;
            }

            var settings = Item("Параметры", ShowWindow);
            settings.Font = new Font(settings.Font, FontStyle.Bold);
            menu.Items.Add(new ToolStripSeparator());
            var icons = Item("Значки APK в Проводнике", ToggleIcons);
            var small = Item("Мелкие значки", ToggleSmallIcons);
            var autostart = Item("Запускать вместе с Windows", ToggleAutostart);
            menu.Items.Add(new ToolStripSeparator());
            var update = Item("Проверить обновления", () => CheckUpdates(true));
            var cache = Item("Очистить кэш значков…", ClearCache);
            Item("Страница на GitHub", OpenGitHub);
            menu.Items.Add(new ToolStripSeparator());
            Item("Выход", Exit);

            menu.Opening += (s, e) =>
            {
                menu.Renderer = new ThemedMenuRenderer(Theme.Current);
                icons.Checked = small.Enabled = Installer.IsEnabled;
                small.Checked = Installer.SmallIcons;
                autostart.Checked = Installer.Autostart;
                update.Enabled = cache.Enabled = !Busy;
            };
            return menu;
        }

        // ---------- окно ----------

        void ShowWindow()
        {
            if (_window == null)
            {
                _window = new SettingsForm(this);
                _window.FormClosed += (s, e) => _window = null;
                _window.Show();
            }
            _window.Activate();
        }

        /// <summary>Окно закрывают или сворачивают: остаёмся в трее либо выходим.</summary>
        public void WindowClosed(bool minimized)
        {
            if (!minimized && !AppSettings.CloseToTray) { Exit(); return; }
            if (AppSettings.TrayHintShown) return;
            AppSettings.TrayHintShown = true;
            Balloon("Программа свёрнута в трей. Значки в Проводнике работают и без неё.");
        }

        // ---------- настройки ----------

        public void ToggleIcons() => Apply(() =>
        {
            if (Installer.IsEnabled) Installer.Disable();
            else Installer.Enable(true);
        });

        public void ToggleSmallIcons() => Apply(() => Installer.Enable(!Installer.SmallIcons));

        public void ToggleAutostart() => Apply(() => Installer.Autostart = !Installer.Autostart);

        public void ToggleAutoUpdate() => Apply(() => AppSettings.AutoUpdate = !AppSettings.AutoUpdate);

        public void ToggleCloseToTray() => Apply(() => AppSettings.CloseToTray = !AppSettings.CloseToTray);

        void Apply(Action action)
        {
            try { action(); }
            catch (Exception e) { Error(e.Message); }
            _window?.ShowState();
        }

        // ---------- действия ----------

        public async void CheckUpdates(bool manual)
        {
            if (Busy) return;
            Busy = true;
            try
            {
                _found = await Updater.Check();
                AppSettings.LastUpdateCheck = DateTime.UtcNow.Ticks;
            }
            catch (Exception e)
            {
                if (manual) Error("Не удалось проверить обновления.\n\n" + e.GetBaseException().Message);
                return;
            }
            finally { Busy = false; }

            if (manual && _found != null) OfferUpdate(_found);
            else if (manual) Message("Установлена последняя версия.");
            else if (_found != null) Balloon("Доступна версия " + _found.Version + ". Нажмите, чтобы обновить.");
        }

        async void OfferUpdate(Updater.Update update)
        {
            if (Busy || !Ask("Доступна версия " + update.Version + ", у вас " + Updater.Current + ".\n\nСкачать и установить?")) return;
            Busy = true;
            try { await Updater.Install(update); }      // новая версия сама попросит эту закрыться
            catch (Exception e) { Error("Не удалось обновить программу.\n\n" + e.GetBaseException().Message); }
            finally { Busy = false; }
        }

        public async void ClearCache()
        {
            if (Busy || !Ask("Значки хранятся в общем кэше Windows, поэтому очистятся эскизы и значки всех файлов. " +
                             "Windows создаст их заново.\n\nПроводник перезапустится, открытые папки закроются. Продолжить?")) return;
            Busy = true;
            try
            {
                long freed = await Task.Run(() => IconCache.Clear());
                Balloon("Кэш значков очищен: " + (freed / 1048576.0).ToString("0.0") + " МБ.");
            }
            catch (Exception e) { Error("Не удалось очистить кэш.\n\n" + e.Message); }
            finally { Busy = false; }
        }

        public void OpenGitHub() => Apply(() => Process.Start(new ProcessStartInfo(Updater.PageUrl) { UseShellExecute = true }));

        void Exit()
        {
            _tray.Visible = false;
            _tray.Dispose();
            Environment.Exit(0);        // даже если открыто диалоговое окно
        }

        // ---------- сообщения ----------

        void Balloon(string text) => _tray.ShowBalloonTip(5000, Title, text, ToolTipIcon.None);

        void Message(string text) => MessageBox.Show(_window, text, Title, MessageBoxButtons.OK, MessageBoxIcon.Information);

        void Error(string text) => MessageBox.Show(_window, text, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);

        bool Ask(string text) => MessageBox.Show(_window, text, Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }
}
