using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ApkIcons
{
    /// <summary>
    /// Тексты интерфейса из встроенных файлов Languages\*.txt.
    /// Чтобы добавить язык, достаточно положить рядом файл с его двухбуквенным кодом.
    /// </summary>
    static class Localization
    {
        const string Prefix = "lang.", Fallback = "en";

        static readonly CultureInfo System = CultureInfo.CurrentUICulture;
        static readonly Dictionary<string, string> English = Load(Fallback);
        static Dictionary<string, string> _current = English;

        /// <summary>Код языка, который сейчас используется.</summary>
        public static string Code { get; private set; } = Fallback;

        public static bool RightToLeft => new CultureInfo(Code).TextInfo.IsRightToLeft;

        /// <summary>Выбранный пользователем язык; пустая строка — как в Windows.</summary>
        public static string Selected => AppSettings.Get("Language") as string ?? "";

        /// <summary>Доступные языки: код и собственное название.</summary>
        public static readonly List<KeyValuePair<string, string>> Languages =
            typeof(Localization).Assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith(Prefix)).Select(n => n.Substring(Prefix.Length))
                .Select(code => new KeyValuePair<string, string>(code, Load(code)["Language"]))
                .OrderBy(l => l.Value, StringComparer.InvariantCultureIgnoreCase).ToList();

        public static void Select(string code)
        {
            AppSettings.Set("Language", code);
            Apply();
        }

        /// <summary>Включает язык из настроек, а если он не выбран — язык Windows (или английский, если перевода нет).</summary>
        public static void Apply()
        {
            var code = new[] { Selected, System.TwoLetterISOLanguageName, Fallback }.First(c => Languages.Any(l => l.Key == c));
            Code = code;
            _current = Load(code);
            // От этой настройки зависит и язык, на котором показывается название приложения из APK.
            CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = code == System.TwoLetterISOLanguageName ? System : new CultureInfo(code);
        }

        public static string Text(string key, params object[] args)
        {
            if (!_current.TryGetValue(key, out var text) && !English.TryGetValue(key, out text)) return key;
            return args.Length == 0 ? text : string.Format(text, args);
        }

        static Dictionary<string, string> Load(string code)
        {
            using (var reader = new StreamReader(typeof(Localization).Assembly.GetManifestResourceStream(Prefix + code)))
                return reader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r').Split(new[] { '=' }, 2))
                    .Where(pair => pair.Length == 2).ToDictionary(pair => pair[0], pair => pair[1].Replace(@"\n", "\n"));
        }
    }
}
