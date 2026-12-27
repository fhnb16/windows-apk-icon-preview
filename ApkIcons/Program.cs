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
                Localization.Apply();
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
                        try
                        {
                            if (OpenAction.Run(args[0])) break;
                        }
                        catch (Exception e)
                        {
                            TrayApp.Show(null, Localization.Text("RunFailed") + "\n\n" + e.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        PreviewForm preview;
                        try { preview = new PreviewForm(args[0]); }
                        catch (Exception) { throw new Exception(Localization.Text("OpenFailed", args[0])); }
                        Application.Run(preview);
                        break;
                }
                return 0;
            }
            catch (Exception e)
            {
                TrayApp.Show(null, e.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static void Start(string exe) => Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
    }
}
