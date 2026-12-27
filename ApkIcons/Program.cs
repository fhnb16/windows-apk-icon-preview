using System;
using System.Diagnostics;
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
                switch (args.Length == 0 ? "" : args[0])
                {
                    case "":
                        // Запустили старый exe, хотя программа уже обновилась: открываем новую версию.
                        if (!Updater.IsLocalBuild && Installer.InstalledVersion > Updater.Current)
                        {
                            Start(Installer.InstalledExe);
                            break;
                        }
                        SingleInstance.TakeOver();
                        if (Installer.IsOutdated) Installer.Update();
                        Application.Run(new TrayApp(true));
                        break;

                    case "/tray":
                        if (SingleInstance.TryAcquire()) Application.Run(new TrayApp(false));
                        break;

                    case "/update":
                        SingleInstance.TakeOver();
                        Start(Installer.Update());
                        break;

                    case "/install":
                        Installer.Enable(true);
                        break;

                    case "/uninstall":
                        SingleInstance.TakeOver();
                        Installer.Uninstall();
                        break;

                    default:
                        Application.Run(new PreviewForm(args[0]));
                        break;
                }
                return 0;
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "APK Icons", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static void Start(string exe) => Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
    }
}
