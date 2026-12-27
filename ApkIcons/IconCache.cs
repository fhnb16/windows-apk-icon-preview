using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace ApkIcons
{
    /// <summary>
    /// Своего кэша у программы нет: готовые значки хранит Windows в общих файлах thumbcache и iconcache.
    /// Проводник держит их открытыми, поэтому на время очистки его приходится закрывать.
    /// </summary>
    static class IconCache
    {
        /// <summary>Очищает кэш и возвращает освобождённый объём в байтах.</summary>
        public static long Clear()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string folder = Path.Combine(local, @"Microsoft\Windows\Explorer");
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            int session = Process.GetCurrentProcess().SessionId;
            long freed = 0;

            try
            {
                // Именно taskkill: после Process.Kill Windows сразу перезапускает Проводник, и файлы снова заняты.
                var kill = new ProcessStartInfo(Path.Combine(windows, @"System32\taskkill.exe"), "/f /im explorer.exe /fi \"SESSION eq " + session + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true
                };
                using (var p = Process.Start(kill)) p.WaitForExit(10000);

                for (int attempt = 0; attempt < 8; attempt++)
                {
                    var files = new[] { "thumbcache_*.db", "iconcache_*.db" }
                        .SelectMany(mask => Directory.Exists(folder) ? Directory.GetFiles(folder, mask) : new string[0])
                        .Concat(new[] { Path.Combine(local, "IconCache.db") }.Where(File.Exists)).ToList();
                    int busy = 0;
                    foreach (var file in files)
                    {
                        try
                        {
                            long size = new FileInfo(file).Length;
                            File.Delete(file);
                            freed += size;
                        }
                        catch (Exception) { busy++; }
                    }
                    if (busy == 0) break;
                    Thread.Sleep(300);
                }
            }
            finally
            {
                if (!Process.GetProcessesByName("explorer").Any(p => p.SessionId == session))
                    Process.Start(Path.Combine(windows, "explorer.exe"));
            }
            return freed;
        }
    }
}
