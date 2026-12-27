using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ApkIcons
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                if (args.Length == 0) Application.Run(new SetupForm());
                else if (args[0] == "/install") Installer.Install(true);
                else if (args[0] == "/uninstall") Installer.Uninstall();
                else Application.Run(new PreviewForm(args[0]));
                return 0;
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "APK Icons", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }

    /// <summary>Окно при запуске без аргументов: включить или выключить значки.</summary>
    sealed class SetupForm : Form
    {
        readonly Label _status = new Label { AutoSize = true, MaximumSize = new Size(400, 0), Margin = new Padding(3, 3, 3, 12) };
        readonly CheckBox _small = new CheckBox
        {
            AutoSize = true, Checked = true, Margin = new Padding(3, 3, 3, 12),
            Text = "Также в режимах «Таблица», «Список» и «Мелкие значки»"
        };
        readonly Button _install = new Button { AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
        readonly Button _uninstall = new Button { AutoSize = true, Padding = new Padding(8, 3, 8, 3), Text = "Выключить" };

        public SetupForm()
        {
            Text = "APK Icons";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);

            var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
            buttons.Controls.AddRange(new Control[] { _install, _uninstall });
            var layout = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill };
            layout.Controls.AddRange(new Control[] { _status, _small, buttons });
            Controls.Add(layout);

            _install.Click += (s, e) => Do(() => Installer.Install(_small.Checked));
            _uninstall.Click += (s, e) => Do(Installer.Uninstall);
            ShowState();
        }

        void Do(Action action)
        {
            try { action(); }
            catch (Exception e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            ShowState();
        }

        void ShowState()
        {
            bool on = Installer.IsInstalled;
            _install.Text = on ? "Обновить" : "Включить";
            _uninstall.Enabled = on;
            _status.Text = !on ? "Значки APK в Проводнике выключены."
                : Installer.OtherProgramChosen
                    ? "Эскизы включены. Для мелких значков нужно ещё связать .apk с этой программой: правый клик по файлу → «Открыть с помощью» → «Выбрать другое приложение» → APK Icons → «Всегда»."
                    : "Значки APK в Проводнике включены.";
        }
    }

    /// <summary>Окно при открытии APK двойным щелчком.</summary>
    sealed class PreviewForm : Form
    {
        public PreviewForm(string path)
        {
            Text = Path.GetFileName(path);
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(440, 160);

            using (var apk = new ApkFile(path))
            {
                var picture = new PictureBox
                {
                    Bounds = new Rectangle(16, 16, 128, 128), SizeMode = PictureBoxSizeMode.Zoom,
                    Image = apk.GetIcon(256) ?? Icon.ExtractAssociatedIcon(Application.ExecutablePath).ToBitmap()
                };
                var title = new Label
                {
                    Bounds = new Rectangle(160, 16, 264, 56), Text = apk.Label, AutoEllipsis = true, UseMnemonic = false,
                    Font = new Font(Font.FontFamily, Font.Size * 1.5f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft
                };
                var details = new TextBox
                {
                    Bounds = new Rectangle(163, 80, 261, 64), Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, TabStop = false,
                    Text = apk.Package + Environment.NewLine + "Версия " + (apk.Version ?? "не указана") + Environment.NewLine +
                           (new FileInfo(path).Length / 1048576.0).ToString("0.0") + " МБ"
                };
                Controls.AddRange(new Control[] { picture, title, details });
            }
        }
    }
}
