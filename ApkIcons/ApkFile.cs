using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;

namespace ApkIcons
{
    /// <summary>APK-файл: название, версия и значок приложения.</summary>
    sealed class ApkFile : IDisposable
    {
        const int MaxEntrySize = 128 * 1024 * 1024;

        readonly ZipArchive _zip;
        readonly XmlNode _application;

        public ResourceTable Resources { get; }
        public string Package { get; }
        public string Version { get; }
        public string Label { get; }

        public ApkFile(string path)
            : this(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { }

        public ApkFile(Stream stream)
        {
            _zip = new ZipArchive(stream, ZipArchiveMode.Read);
            try
            {
                var manifest = XmlNode.Parse(Read("AndroidManifest.xml") ?? throw new InvalidDataException("В архиве нет AndroidManifest.xml"));
                _application = manifest.Child("application") ?? new XmlNode();
                var table = Read("resources.arsc");
                if (table != null) Resources = new ResourceTable(table);

                Package = Text(manifest, "package");
                Version = Text(manifest, "versionName");
                Label = Text(_application, "label") ?? Package;
            }
            catch
            {
                _zip.Dispose();
                throw;
            }
        }

        /// <summary>Значок размером size×size. Если достать его не удалось — null.</summary>
        public Bitmap GetIcon(int size)
        {
            foreach (var name in new[] { "icon", "roundIcon" })
            {
                if (!_application.Attributes.TryGetValue(name, out var icon)) continue;
                var bitmap = new IconRenderer(this).Render(icon, size);
                if (bitmap != null) return bitmap;
            }
            return null;
        }

        public byte[] Read(string name)
        {
            var entry = _zip.GetEntry(name);
            if (entry == null) return null;
            if (entry.Length > MaxEntrySize) throw new InvalidDataException("Слишком большой файл внутри APK: " + name);
            using (var s = entry.Open())
            using (var m = new MemoryStream((int)entry.Length))
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        string Text(XmlNode node, string attribute)
        {
            if (!node.Attributes.TryGetValue(attribute, out var v)) return null;
            if (v.Type == ResValue.String) return v.Text;
            return Resources?.FindString(v, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        }

        public void Dispose() => _zip.Dispose();
    }
}
