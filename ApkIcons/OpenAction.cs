using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace ApkIcons
{
    enum OpenMode { Preview, Program, Cmd, PowerShell }

    /// <summary>
    /// Что делать по двойному щелчку: показать своё окно или передать файл программе либо команде.
    /// %1 в команде означает путь к APK.
    /// </summary>
    static class OpenAction
    {
        /// <summary>
        /// Командам путь передаётся через переменную окружения, а не вставляется в их текст:
        /// иначе файл с именем вроде «a&amp;calc.apk» мог бы выполнить постороннюю команду.
        /// </summary>
        const string Variable = "APK_FILE";

        public static OpenMode Mode
        {
            get => AppSettings.Get("OpenMode") is int m && Enum.IsDefined(typeof(OpenMode), m) ? (OpenMode)m : OpenMode.Preview;
            set => AppSettings.Set("OpenMode", (int)value);
        }

        // У каждого режима своя строка: при переключении туда и обратно она не теряется.
        public static string GetCommand(OpenMode mode) => AppSettings.Get("Open" + mode) as string ?? "";
        public static void SetCommand(OpenMode mode, string command) => AppSettings.Set("Open" + mode, command);

        public static bool KeepWindow
        {
            get => AppSettings.Get("OpenKeepWindow") is int keep && keep != 0;
            set => AppSettings.Set("OpenKeepWindow", value ? 1 : 0);
        }

        /// <summary>Выполняет выбранное действие. false — нужно показать окно просмотра.</summary>
        public static bool Run(string path)
        {
            var mode = Mode;
            var command = GetCommand(mode).Trim();
            if (mode == OpenMode.Preview || command == "" || !File.Exists(path)) return false;

            path = Path.GetFullPath(path);
            // Команда сама открыла этот же файл через Проводник (например, start "" %1) — не запускаем её по кругу.
            if (string.Equals(Environment.GetEnvironmentVariable(Variable), path, StringComparison.OrdinalIgnoreCase)) return false;

            Environment.SetEnvironmentVariable(Variable, path);     // её унаследует запускаемый процесс
            using (Process.Start(Build(mode, command, path, KeepWindow))) return true;
        }

        public static ProcessStartInfo Build(OpenMode mode, string command, string path, bool keepWindow)
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            ProcessStartInfo info;
            switch (mode)
            {
                case OpenMode.Cmd:
                    info = new ProcessStartInfo(Path.Combine(system, "cmd.exe"),
                        "/d /v:off /s " + (keepWindow ? "/k" : "/c") + " \"" + Insert(command, "\"%" + Variable + "%\"", "%" + Variable + "%") + "\"")
                    {
                        UseShellExecute = false
                    };
                    break;

                case OpenMode.PowerShell:
                    string value = "${env:" + Variable + "}";
                    string script = Insert(command.Replace("'%1'", "%1"), value, value);
                    info = new ProcessStartInfo(Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe"),
                        "-NoLogo " + (keepWindow ? "-NoExit " : "") + "-EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
                    {
                        UseShellExecute = false
                    };
                    break;

                default:
                    SplitProgram(command, out var program, out var arguments);
                    info = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(program), Insert(arguments, "\"" + path + "\"", path).Trim())
                    {
                        UseShellExecute = true      // чтобы работали и .lnk, и .bat
                    };
                    break;
            }
            // Не папка с APK: иначе вместо adb из PATH мог бы запуститься adb.exe, лежащий рядом с файлом в «Загрузках».
            info.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return info;
        }

        /// <summary>Подставляет путь вместо %1 (с учётом того, стоит ли %1 внутри кавычек) или добавляет его в конец.</summary>
        static string Insert(string command, string quoted, string bare)
        {
            var result = new StringBuilder();
            bool inQuotes = false, found = command.IndexOf(Variable, StringComparison.OrdinalIgnoreCase) >= 0;
            for (int i = 0; i < command.Length; i++)
            {
                if (command[i] == '%' && i + 1 < command.Length && command[i + 1] == '1')
                {
                    result.Append(inQuotes ? bare : quoted);
                    found = true;
                    i++;
                    continue;
                }
                if (command[i] == '"') inQuotes = !inQuotes;
                result.Append(command[i]);
            }
            if (!found) result.Append(' ').Append(quoted);
            return result.ToString();
        }

        static void SplitProgram(string command, out string program, out string arguments)
        {
            int end;
            if (command[0] == '"')
            {
                end = command.IndexOf('"', 1);
                program = end < 0 ? command.Substring(1) : command.Substring(1, end - 1);
                arguments = end < 0 ? "" : command.Substring(end + 1);
                return;
            }
            // Путь с пробелами без кавычек и без параметров
            end = File.Exists(Environment.ExpandEnvironmentVariables(command)) ? -1 : command.IndexOf(' ');
            program = end < 0 ? command : command.Substring(0, end);
            arguments = end < 0 ? "" : command.Substring(end);
        }
    }
}
