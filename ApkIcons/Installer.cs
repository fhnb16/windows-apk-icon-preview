using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ApkIcons
{
    /// <summary>Регистрация в Проводнике. Всё пишется в HKEY_CURRENT_USER, права администратора не нужны.</summary>
    static class Installer
    {
        const string Classes = @"Software\Classes\";
        const string Settings = @"Software\ApkIcons";
        const string ProgId = "ApkIcons.File";
        const string ThumbnailKey = @"\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}";
        const string SystemAssociation = Classes + @"SystemFileAssociations\.apk";

        static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ApkIcons");

        public static bool IsInstalled
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(Settings)) return key != null; }
        }

        /// <summary>Пользователь явно выбрал для .apk другую программу (такой выбор меняет только он сам).</summary>
        public static bool OtherProgramChosen
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.apk\UserChoice"))
                    return key?.GetValue("ProgId") is string chosen && chosen != ProgId;
            }
        }

        public static void Install(bool smallIcons)
        {
            // Каждая установка идёт в новую папку: старый exe может быть занят Проводником.
            string folder = Path.Combine(Folder, DateTime.Now.ToString("yyyyMMddHHmmss"));
            string exe = Path.Combine(folder, "ApkIcons.exe");
            Directory.CreateDirectory(folder);
            // Копируем только содержимое: с меткой «загружено из интернета» .NET не загрузит сборку в Проводник.
            File.WriteAllBytes(exe, File.ReadAllBytes(typeof(Installer).Assembly.Location));

            RegisterClass(typeof(ApkThumbnailProvider), exe);
            Set(SystemAssociation + ThumbnailKey, null, Braces(ApkThumbnailProvider.Id));

            string type = Classes + ProgId;
            Set(type, null, "Приложение Android");
            Set(type, "TypeOverlay", "");       // без значка программы в углу эскиза
            Set(type + @"\shell\open\command", null, "\"" + exe + "\" \"%1\"");
            Set(type + ThumbnailKey, null, Braces(ApkThumbnailProvider.Id));
            if (smallIcons)
            {
                RegisterClass(typeof(ApkIconHandler), exe);
                Set(type + @"\DefaultIcon", null, "%1");
                Set(type + @"\ShellEx\IconHandler", null, Braces(ApkIconHandler.Id));
            }
            else
            {
                Registry.CurrentUser.DeleteSubKeyTree(Classes + @"CLSID\" + Braces(ApkIconHandler.Id), false);
                Registry.CurrentUser.DeleteSubKeyTree(type + @"\ShellEx\IconHandler", false);
                Set(type + @"\DefaultIcon", null, "\"" + exe + "\",0");
            }

            using (var ext = Registry.CurrentUser.CreateSubKey(Classes + ".apk"))
            {
                var previous = ext.GetValue(null) as string;
                if (previous != ProgId) Set(Settings, "PreviousProgId", previous ?? "");
                ext.SetValue(null, ProgId);
                using (var open = ext.CreateSubKey("OpenWithProgids")) open.SetValue(ProgId, "");
            }

            RemoveCopies(folder);
            Refresh();
        }

        public static void Uninstall()
        {
            var root = Registry.CurrentUser;
            using (var settings = root.OpenSubKey(Settings))
            using (var ext = root.OpenSubKey(Classes + ".apk", true))
            {
                if (ext != null)
                {
                    if (ext.GetValue(null) as string == ProgId)
                    {
                        var previous = settings?.GetValue("PreviousProgId") as string;
                        if (string.IsNullOrEmpty(previous)) ext.DeleteValue("", false);
                        else ext.SetValue(null, previous);
                    }
                    using (var open = ext.OpenSubKey("OpenWithProgids", true)) open?.DeleteValue(ProgId, false);
                }
            }
            root.DeleteSubKeyTree(SystemAssociation + ThumbnailKey, false);
            root.DeleteSubKeyTree(Classes + ProgId, false);
            root.DeleteSubKeyTree(Classes + @"CLSID\" + Braces(ApkThumbnailProvider.Id), false);
            root.DeleteSubKeyTree(Classes + @"CLSID\" + Braces(ApkIconHandler.Id), false);
            root.DeleteSubKeyTree(Settings, false);
            RemoveCopies(null);
            Refresh();
        }

        /// <summary>То же, что делает regasm /codebase, но для текущего пользователя.</summary>
        static void RegisterClass(Type type, string exe)
        {
            string key = Classes + @"CLSID\" + type.GUID.ToString("B");
            string server = key + @"\InprocServer32";
            Set(key, null, type.FullName);
            Set(server, null, "mscoree.dll");
            Set(server, "ThreadingModel", "Both");
            Set(server, "Class", type.FullName);
            Set(server, "Assembly", type.Assembly.FullName);
            Set(server, "RuntimeVersion", "v4.0.30319");
            Set(server, "CodeBase", new Uri(exe).AbsoluteUri);
        }

        static string Braces(string id) => new Guid(id).ToString("B");

        static void Set(string path, string name, string value)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(path)) key.SetValue(name, value);
        }

        static void RemoveCopies(string except)
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var dir in Directory.GetDirectories(Folder))
            {
                if (dir == except) continue;
                try { Directory.Delete(dir, true); }
                catch (Exception) { }       // занято Проводником — удалится при следующей установке
            }
        }

        static void Refresh() => SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
    }
}
