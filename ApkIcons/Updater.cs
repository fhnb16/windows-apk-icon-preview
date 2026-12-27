using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace ApkIcons
{
    /// <summary>Проверка и установка обновлений из GitHub Releases.</summary>
    static class Updater
    {
        const string Repository = "fhnb16/windows-apk-icon-preview";
        const string AssetName = "ApkIcons.exe";
        public const string PageUrl = "https://github.com/" + Repository;

        public static readonly Version Current = Short(typeof(Updater).Assembly.GetName().Version);

        /// <summary>Сборка с компьютера разработчика, а не из Releases.</summary>
        public static bool IsLocalBuild => Current == new Version(0, 0, 0);

        public sealed class Update
        {
            public Version Version;
            public string Url, Sha256;
        }

        /// <summary>Более новая версия или null, если установлена последняя (или релизов ещё нет).</summary>
        public static async Task<Update> Check()
        {
            using (var http = NewClient())
            using (var response = await http.GetAsync("https://api.github.com/repos/" + Repository + "/releases/latest"))
            {
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                response.EnsureSuccessStatusCode();
                var update = Parse(await response.Content.ReadAsStreamAsync());
                return update.Version > Current ? update : null;
            }
        }

        public static Update Parse(Stream json)
        {
            var release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(json);
            var asset = release.Assets?.FirstOrDefault(a => a.Name == AssetName);
            if (asset == null || !asset.Url.StartsWith(PageUrl + "/releases/download/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("В релизе " + release.Tag + " нет файла " + AssetName);

            const string prefix = "sha256:";
            return new Update
            {
                Version = Short(Version.Parse(release.Tag.TrimStart('v'))),
                Url = asset.Url,
                Sha256 = asset.Digest != null && asset.Digest.StartsWith(prefix) ? asset.Digest.Substring(prefix.Length) : null
            };
        }

        /// <summary>Скачивает новую версию и запускает её: она закроет эту программу и встанет на её место.</summary>
        public static async Task Install(Update update)
        {
            byte[] data;
            using (var http = NewClient()) data = await http.GetByteArrayAsync(update.Url);
            Verify(data, update.Sha256);

            Directory.CreateDirectory(Installer.UpdateFolder);
            string exe = Path.Combine(Installer.UpdateFolder, "ApkIcons-" + update.Version + ".exe");
            File.WriteAllBytes(exe, data);
            Process.Start(new ProcessStartInfo(exe, "/update") { UseShellExecute = false });
        }

        public static void Verify(byte[] data, string sha256)
        {
            if (sha256 == null) throw new InvalidDataException("GitHub не сообщил контрольную сумму файла, обновление отменено.");
            using (var sha = SHA256.Create())
            {
                var actual = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
                if (!actual.Equals(sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Контрольная сумма скачанного файла не совпала, обновление отменено.");
            }
        }

        static HttpClient NewClient()
        {
            var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ApkIcons/" + Current);    // без него GitHub отвечает 403
            return http;
        }

        static Version Short(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));

        [DataContract]
        sealed class Release
        {
            [DataMember(Name = "tag_name")] public string Tag = null;
            [DataMember(Name = "assets")] public Asset[] Assets = null;
        }

        [DataContract]
        sealed class Asset
        {
            [DataMember(Name = "name")] public string Name = null;
            [DataMember(Name = "browser_download_url")] public string Url = null;
            [DataMember(Name = "digest")] public string Digest = null;
        }
    }
}
