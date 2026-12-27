using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ApkIcons
{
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

            Icon = TrayApp.LoadIcon(new Size(32, 32));
            using (var apk = new ApkFile(path))
            {
                var picture = new PictureBox
                {
                    Bounds = new Rectangle(16, 16, 128, 128), SizeMode = PictureBoxSizeMode.Zoom,
                    Image = apk.GetIcon(256) ?? TrayApp.LoadIcon(new Size(256, 256)).ToBitmap()
                };
                var title = new Label
                {
                    Bounds = new Rectangle(160, 16, 264, 56), Text = apk.Label, AutoEllipsis = true, UseMnemonic = false,
                    Font = new Font(Font.FontFamily, Font.Size * 1.5f, FontStyle.Bold), TextAlign = ContentAlignment.BottomLeft
                };
                var details = new TextBox
                {
                    Bounds = new Rectangle(163, 80, 261, 64), Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, TabStop = false,
                    Text = apk.Package + Environment.NewLine +
                           (apk.Version == null ? Localization.Text("VersionUnknown") : Localization.Text("Version", apk.Version)) + Environment.NewLine +
                           Localization.Text("Size", (new FileInfo(path).Length / 1048576.0).ToString("0.0"))
                };
                Controls.AddRange(new Control[] { picture, title, details });
            }
            Theme.Attach(this);
        }
    }
}
