using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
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
            var menu = new ContextMenuStrip { RightToLeft = Localization.RightToLeft ? RightToLeft.Yes : RightToLeft.No };
            ToolStripMenuItem Item(string text, Action action)
            {
                var item = new ToolStripMenuItem(text, null, (s, e) => action());
                menu.Items.Add(item);
                return item;
            }

            var settings = Item(Localization.Text("Settings"), ShowWindow);
            settings.Font = new Font(settings.Font, FontStyle.Bold);
            menu.Items.Add(new ToolStripSeparator());
            var icons = Item(Localization.Text("ShowIcons"), ToggleIcons);
            var small = Item(Localization.Text("SmallIconsShort"), ToggleSmallIcons);
            var autostart = Item(Localization.Text("AutostartShort"), ToggleAutostart);
            menu.Items.Add(new ToolStripSeparator());
            var update = Item(Localization.Text("CheckUpdates"), () => CheckUpdates(true));
            var cache = Item(Localization.Text("ClearCache"), ClearCache);
            Item(Localization.Text("GitHub"), OpenGitHub);
            menu.Items.Add(new ToolStripSeparator());
            var language = new ToolStripMenuItem(Localization.Text("LanguageMenu"));
            language.DropDownItems.AddRange(LanguageItems());
            menu.Items.Add(language);
            menu.Items.Add(new ToolStripSeparator());
            Item(Localization.Text("Exit"), Exit);

            menu.Opening += (s, e) =>
            {
                menu.Renderer = language.DropDown.Renderer = new ThemedMenuRenderer(Theme.Current);
                icons.Checked = small.Enabled = Installer.IsEnabled;
                small.Checked = Installer.SmallIcons;
                autostart.Checked = Installer.Autostart;
                update.Enabled = cache.Enabled = !Busy;
            };
            return menu;
        }

        // ---------- язык ----------

        ToolStripItem[] LanguageItems()
        {
            ToolStripMenuItem Item(string code, string name) =>
                new ToolStripMenuItem(name, null, (s, e) => SelectLanguage(code)) { Checked = Localization.Selected == code };

            return new ToolStripItem[] { Item("", Localization.Text("SystemLanguage")), new ToolStripSeparator() }
                .Concat(Localization.Languages.Select(l => Item(l.Key, l.Value))).ToArray();
        }

        public void ShowLanguageMenu(Control link) => ShowMenu(link, LanguageItems());

        void ShowMenu(Control link, ToolStripItem[] items)
        {
            var menu = new ContextMenuStrip { Renderer = new ThemedMenuRenderer(Theme.Current), RightToLeft = link.RightToLeft };
            menu.Items.AddRange(items);
            menu.Closed += (s, e) => _ui.BeginInvoke((Action)menu.Dispose);
            menu.Show(link, new Point(0, link.Height));
        }

        // Меню и окно создаются заново, но уже после того, как закроется меню, в котором выбрали язык.
        void SelectLanguage(string code) => _ui.BeginInvoke((Action)(() => Apply(() =>
        {
            Localization.Select(code);
            Installer.UpdateLanguage();

            var old = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = BuildMenu();
            old.Dispose();

            if (_window == null) return;
            var location = _window.Location;
            _window.Dispose();
            _window = null;
            ShowWindow();
            _window.Location = location;
        })));

        // ---------- двойной щелчок ----------

        public void ShowOpenMenu(Control link)
        {
            ToolStripMenuItem Item(OpenMode mode) =>
                new ToolStripMenuItem(OpenActionForm.Title(mode) + (mode == OpenMode.Preview ? "" : "…"), null,
                    (s, e) => _ui.BeginInvoke((Action)(() => SelectOpenMode(mode)))) { Checked = OpenAction.Mode == mode };

            ShowMenu(link, new ToolStripItem[]
            {
                Item(OpenMode.Preview), new ToolStripSeparator(), Item(OpenMode.Program), Item(OpenMode.Cmd), Item(OpenMode.PowerShell)
            });
        }

        void SelectOpenMode(OpenMode mode) => Apply(() =>
        {
            if (mode != OpenMode.Preview)
                using (var form = new OpenActionForm(mode))
                {
                    if (form.ShowDialog(_window) != DialogResult.OK) return;
                    OpenAction.SetCommand(mode, form.Command);
                    if (mode != OpenMode.Program) OpenAction.KeepWindow = form.KeepWindow;
                }
            OpenAction.Mode = mode;
        });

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
            Balloon(Localization.Text("TrayHint"));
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
                if (manual) Error(Localization.Text("CheckFailed") + "\n\n" + e.GetBaseException().Message);
                return;
            }
            finally { Busy = false; }

            if (manual && _found != null) OfferUpdate(_found);
            else if (manual) Message(Localization.Text("UpToDate"));
            else if (_found != null) Balloon(Localization.Text("UpdateBalloon", _found.Version));
        }

        async void OfferUpdate(Updater.Update update)
        {
            if (Busy || !Ask(Localization.Text("UpdateQuestion", update.Version, Updater.Current))) return;
            Busy = true;
            try { await Updater.Install(update); }      // новая версия сама попросит эту закрыться
            catch (Exception e) { Error(Localization.Text("UpdateFailed") + "\n\n" + e.GetBaseException().Message); }
            finally { Busy = false; }
        }

        public async void ClearCache()
        {
            if (Busy || !Ask(Localization.Text("CacheQuestion"))) return;
            Busy = true;
            try
            {
                long freed = await Task.Run(() => IconCache.Clear());
                Balloon(Localization.Text("CacheDone", (freed / 1048576.0).ToString("0.0")));
            }
            catch (Exception e) { Error(Localization.Text("CacheFailed") + "\n\n" + e.Message); }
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

        public static DialogResult Show(IWin32Window owner, string text, MessageBoxButtons buttons, MessageBoxIcon icon) =>
            MessageBox.Show(owner, text, Title, buttons, icon, MessageBoxDefaultButton.Button1,
                Localization.RightToLeft ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);

        void Balloon(string text) => _tray.ShowBalloonTip(5000, Title, text, ToolTipIcon.None);

        void Message(string text) => Show(_window, text, MessageBoxButtons.OK, MessageBoxIcon.Information);

        void Error(string text) => Show(_window, text, MessageBoxButtons.OK, MessageBoxIcon.Error);

        bool Ask(string text) => Show(_window, text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }
}
