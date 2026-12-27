using Microsoft.Win32;

namespace ApkIcons
{
    /// <summary>Настройки программы, HKEY_CURRENT_USER\Software\ApkIcons.</summary>
    static class AppSettings
    {
        public const string Key = @"Software\ApkIcons";

        public static bool CloseToTray { get => Flag("CloseToTray", true); set => Set("CloseToTray", value ? 1 : 0); }
        public static bool AutoUpdate { get => Flag("AutoUpdate", true); set => Set("AutoUpdate", value ? 1 : 0); }
        public static bool TrayHintShown { get => Flag("TrayHintShown", false); set => Set("TrayHintShown", value ? 1 : 0); }

        /// <summary>Время последней автоматической проверки обновлений (DateTime.Ticks, UTC).</summary>
        public static long LastUpdateCheck
        {
            get => long.TryParse(Get("LastUpdateCheck") as string, out var ticks) ? ticks : 0;
            set => Set("LastUpdateCheck", value.ToString());
        }

        public static object Get(string name)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Key)) return key?.GetValue(name);
        }

        public static void Set(string name, object value)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key)) key.SetValue(name, value);
        }

        static bool Flag(string name, bool fallback) => Get(name) is int value ? value != 0 : fallback;
    }
}
