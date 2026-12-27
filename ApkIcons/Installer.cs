using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ApkIcons
{
    /// <summary>Регистрация в Проводнике. Всё пишется в HKEY_CURRENT_USER, права администратора не нужны.</summary>
    static class Installer
    {
        const string Classes = @"Software\Classes\";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "ApkIcons";
        const string ProgId = "ApkIcons.File";
        const string ThumbnailKey = @"\ShellEx\{e357fccd-a995-4576-b01f-234630154e96}";
        const string SystemAssociation = Classes + @"SystemFileAssociations\.apk";

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ApkIcons");
        public static string UpdateFolder => Path.Combine(Folder, "update");

        static string Self => typeof(Installer).Assembly.Location;

        /// <summary>Значки в Проводнике включены.</summary>
        public static bool IsEnabled => Exists(ClassKey(typeof(ApkThumbnailProvider)));

        /// <summary>Включены и мелкие значки.</summary>
        public static bool SmallIcons => Exists(ClassKey(typeof(ApkIconHandler)));

        /// <summary>Пользователь явно выбрал для .apk другую программу (такой выбор меняет только он сам).</summary>
        public static bool OtherProgramChosen
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.apk\UserChoice"))
                    return key?.GetValue("ProgId") is string chosen && chosen != ProgId;
            }
        }

        /// <summary>Установленная копия программы или null.</summary>
        public static string InstalledExe => AppSettings.Get("Exe") is string exe && File.Exists(exe) ? exe : null;

        public static bool Autostart
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key?.GetValue(RunName) != null; }
            set
            {
                if (value)
                {
                    SetAutostart(Deploy());
                    return;
                }
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true)) key?.DeleteValue(RunName, false);
            }
        }

        /// <summary>Файл — это запущенная сейчас программа или её точная копия.</summary>
        static bool IsSelf(string exe) => string.Equals(exe, Self, StringComparison.OrdinalIgnoreCase) ||
                                          File.ReadAllBytes(exe).SequenceEqual(File.ReadAllBytes(Self));

        static void SetAutostart(string exe) => Set(RunKey, RunName, "\"" + exe + "\" /tray");

        /// <summary>Копирует программу в %LOCALAPPDATA%\ApkIcons и возвращает путь к копии.</summary>
        static string Deploy()
        {
            var installed = InstalledExe;
            if (installed != null && IsSelf(installed)) return installed;

            // Каждая копия идёт в новую папку: старый exe может быть занят Проводником.
            string folder = Path.Combine(Folder, DateTime.Now.ToString("yyyyMMddHHmmssfff"));
            string exe = Path.Combine(folder, "ApkIcons.exe");
            Directory.CreateDirectory(folder);
            // Копируем только содержимое: с меткой «загружено из интернета» .NET не загрузит сборку в Проводник.
            File.WriteAllBytes(exe, File.ReadAllBytes(Self));
            AppSettings.Set("Exe", exe);
            if (Autostart) SetAutostart(exe);
            RemoveCopies(folder);
            return exe;
        }

        /// <summary>Ставит текущую версию вместо прежней, не меняя настроек. Возвращает путь к новой копии.</summary>
        public static string Update()
        {
            if (IsEnabled) Enable(SmallIcons);
            return Deploy();
        }

        public static void Enable(bool smallIcons)
        {
            string exe = Deploy();

            RegisterClass(typeof(ApkThumbnailProvider), exe);
            Set(SystemAssociation + ThumbnailKey, null, Braces(ApkThumbnailProvider.Id));

            string type = Classes + ProgId;
            Set(type, null, Localization.Text("FileType"));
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
                Registry.CurrentUser.DeleteSubKeyTree(ClassKey(typeof(ApkIconHandler)), false);
                Registry.CurrentUser.DeleteSubKeyTree(type + @"\ShellEx\IconHandler", false);
                Set(type + @"\DefaultIcon", null, "\"" + exe + "\",0");
            }

            using (var ext = Registry.CurrentUser.CreateSubKey(Classes + ".apk"))
            {
                var previous = ext.GetValue(null) as string;
                if (previous != ProgId) AppSettings.Set("PreviousProgId", previous ?? "");
                ext.SetValue(null, ProgId);
                using (var open = ext.CreateSubKey("OpenWithProgids")) open.SetValue(ProgId, "");
            }
            Refresh();
        }

        /// <summary>Обновляет название типа файла после смены языка.</summary>
        public static void UpdateLanguage()
        {
            if (!IsEnabled) return;
            Set(Classes + ProgId, null, Localization.Text("FileType"));
            Refresh();
        }

        public static void Disable()
        {
            var root = Registry.CurrentUser;
            using (var ext = root.OpenSubKey(Classes + ".apk", true))
            {
                if (ext != null)
                {
                    if (ext.GetValue(null) as string == ProgId)
                    {
                        var previous = AppSettings.Get("PreviousProgId") as string;
                        if (string.IsNullOrEmpty(previous)) ext.DeleteValue("", false);
                        else ext.SetValue(null, previous);
                    }
                    using (var open = ext.OpenSubKey("OpenWithProgids", true)) open?.DeleteValue(ProgId, false);
                }
            }
            root.DeleteSubKeyTree(SystemAssociation + ThumbnailKey, false);
            root.DeleteSubKeyTree(Classes + ProgId, false);
            root.DeleteSubKeyTree(ClassKey(typeof(ApkThumbnailProvider)), false);
            root.DeleteSubKeyTree(ClassKey(typeof(ApkIconHandler)), false);
            Refresh();
        }

        /// <summary>Полное удаление: значки, автозапуск, настройки и копии программы.</summary>
        public static void Uninstall()
        {
            Disable();
            Autostart = false;
            Registry.CurrentUser.DeleteSubKeyTree(AppSettings.Key, false);
            RemoveCopies(null);
        }

        /// <summary>Версия установленной копии; null, если копии нет.</summary>
        public static Version InstalledVersion
        {
            get
            {
                var exe = InstalledExe;
                if (exe == null) return null;
                var v = FileVersionInfo.GetVersionInfo(exe);
                return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
            }
        }

        /// <summary>
        /// Значки включены, но Проводник использует более старую копию, чем запущенная сейчас.
        /// У локальных сборок номер всегда одинаковый, поэтому их сравниваем по содержимому.
        /// </summary>
        public static bool IsOutdated => IsEnabled &&
            (InstalledExe == null || InstalledVersion < Updater.Current || Updater.IsLocalBuild && !IsSelf(InstalledExe));

        /// <summary>То же, что делает regasm /codebase, но для текущего пользователя.</summary>
        static void RegisterClass(Type type, string exe)
        {
            string key = ClassKey(type), server = key + @"\InprocServer32";
            Set(key, null, type.FullName);
            Set(server, null, "mscoree.dll");
            Set(server, "ThreadingModel", "Both");
            Set(server, "Class", type.FullName);
            Set(server, "Assembly", type.Assembly.FullName);
            Set(server, "RuntimeVersion", "v4.0.30319");
            Set(server, "CodeBase", new Uri(exe).AbsoluteUri);
        }

        static string ClassKey(Type type) => Classes + @"CLSID\" + type.GUID.ToString("B");

        static string Braces(string id) => new Guid(id).ToString("B");

        static bool Exists(string path)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(path)) return key != null;
        }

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
