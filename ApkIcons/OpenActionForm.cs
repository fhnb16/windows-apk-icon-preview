using System;
using System.Drawing;
using System.Windows.Forms;

namespace ApkIcons
{
    /// <summary>Ввод программы или команды, которой передаётся APK.</summary>
    sealed class OpenActionForm : Form
    {
        readonly TextBox _command = new TextBox { Width = 440, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 4, 3, 8) };
        readonly ThemedCheckBox _keep = new ThemedCheckBox(Localization.Text("KeepWindow"));

        public string Command => _command.Text.Trim();
        public bool KeepWindow => _keep.Checked;

        public OpenActionForm(OpenMode mode)
        {
            Text = Title(mode);
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(16);

            var ok = SettingsForm.NewButton("OK");
            var cancel = SettingsForm.NewButton(Localization.Text("Cancel"));
            var browse = SettingsForm.NewButton(Localization.Text("Browse"));
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;

            string example = mode == OpenMode.Program ? "\"C:\\Program Files\\App\\app.exe\" %1"
                : mode == OpenMode.Cmd ? "adb install -r %1 & pause" : "adb install -r %1; pause";
            var layout = SettingsForm.NewPanel(FlowDirection.TopDown,
                _command,
                SettingsForm.NewLabel(Localization.Text("OpenHint"), new Padding(3, 0, 3, 4)),
                SettingsForm.NewLabel(Localization.Text("Example", example), new Padding(3, 0, 3, 8)));
            if (mode == OpenMode.Program) layout.Controls.Add(SettingsForm.NewPanel(FlowDirection.LeftToRight, browse, ok, cancel));
            else layout.Controls.AddRange(new Control[] { _keep, SettingsForm.NewPanel(FlowDirection.LeftToRight, ok, cancel) });
            layout.Dock = DockStyle.Fill;
            Controls.Add(layout);
            if (Localization.RightToLeft) SettingsForm.Mirror(layout);
            _command.RightToLeft = RightToLeft.No;      // команды всегда пишутся слева направо

            _command.TextChanged += (s, e) => ok.Enabled = Command != "";
            _command.Text = OpenAction.GetCommand(mode);
            ok.Enabled = Command != "";
            _keep.Checked = OpenAction.KeepWindow;
            _keep.Click += (s, e) => _keep.Checked = !_keep.Checked;
            browse.Click += (s, e) =>
            {
                using (var dialog = new OpenFileDialog { Filter = Localization.Text("OpenProgram") + "|*.exe;*.bat;*.cmd" })
                    if (dialog.ShowDialog(this) == DialogResult.OK) _command.Text = "\"" + dialog.FileName + "\" %1";
            };
            Theme.Attach(this);
        }

        public static string Title(OpenMode mode) => Localization.Text("Open" + mode);
    }
}
