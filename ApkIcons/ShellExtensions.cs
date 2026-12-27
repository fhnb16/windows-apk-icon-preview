using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace ApkIcons
{
    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInitializeWithStream
    {
        [PreserveSig] int Initialize(IStream stream, uint mode);
    }

    [ComImport, Guid("e357fccd-a995-4576-b01f-234630154e96"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IThumbnailProvider
    {
        [PreserveSig] int GetThumbnail(uint size, out IntPtr hbitmap, out int alphaType);
    }

    [ComImport, Guid("000214fa-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IExtractIconW
    {
        [PreserveSig] int GetIconLocation(uint flags, IntPtr file, uint fileChars, out int index, out uint resultFlags);
        [PreserveSig] int Extract([MarshalAs(UnmanagedType.LPWStr)] string file, uint index, IntPtr large, IntPtr small, uint sizes);
    }

    /// <summary>
    /// Эскизы: режимы «Обычные значки» и крупнее, область просмотра.
    /// Windows запускает этот класс в отдельном процессе dllhost.exe, а не в самом Проводнике.
    /// </summary>
    [ComVisible(true), Guid(Id), ClassInterface(ClassInterfaceType.None)]
    public sealed class ApkThumbnailProvider : IInitializeWithStream, IThumbnailProvider
    {
        public const string Id = "7D1C9A52-3E0B-4C5E-9B0F-0C1F6A2E8D11";
        const int Fail = unchecked((int)0x80004005), AlphaArgb = 2;

        IStream _stream;

        public int Initialize(IStream stream, uint mode)
        {
            _stream = stream;
            return 0;
        }

        public int GetThumbnail(uint size, out IntPtr hbitmap, out int alphaType)
        {
            hbitmap = IntPtr.Zero;
            alphaType = AlphaArgb;
            try
            {
                using (var apk = new ApkFile(new BufferedStream(new ComStream(_stream), 65536)))
                using (var icon = apk.GetIcon((int)Math.Max(16, Math.Min(1024, size))))
                {
                    if (icon == null) return Fail;      // Проводник покажет обычный значок типа файла
                    hbitmap = Native.ToHBitmap(icon);
                    return hbitmap == IntPtr.Zero ? Fail : 0;
                }
            }
            catch (Exception)
            {
                return Fail;
            }
            finally
            {
                if (_stream != null) Marshal.ReleaseComObject(_stream);
                _stream = null;
            }
        }
    }

    /// <summary>
    /// Мелкие значки: режимы «Таблица», «Список», «Мелкие значки», рабочий стол.
    /// Загружается прямо в процесс Проводника, поэтому наружу не выпускает ни одного исключения.
    /// </summary>
    [ComVisible(true), Guid(Id), ClassInterface(ClassInterfaceType.None)]
    public sealed class ApkIconHandler : IPersistFile, IExtractIconW
    {
        public const string Id = "7D1C9A52-3E0B-4C5E-9B0F-0C1F6A2E8D12";
        const int Ok = 0, False = 1, NotImplemented = unchecked((int)0x80004001);
        const uint NotFileName = 8, PerInstance = 2;
        const int OfflineAttributes = 0x1000 | 0x40000 | 0x400000;     // файл только в облаке

        string _path;

        public void GetClassID(out Guid id) => id = new Guid(Id);
        public int IsDirty() => False;
        public void Load(string file, int mode) => _path = file;
        public void Save(string file, bool remember) => throw new COMException(null, NotImplemented);
        public void SaveCompleted(string file) { }
        public void GetCurFile(out string file) => file = _path;

        public int GetIconLocation(uint flags, IntPtr file, uint fileChars, out int index, out uint resultFlags)
        {
            index = 0;
            resultFlags = NotFileName | PerInstance;
            try
            {
                var info = new FileInfo(_path);
                if (!info.Exists || ((int)info.Attributes & OfflineAttributes) != 0) return False;

                // Ключ кэша значков: изменился файл — изменился и ключ.
                ulong hash = 14695981039346656037;
                foreach (char c in _path + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks)
                    hash = unchecked((hash ^ c) * 1099511628211);
                string key = "ApkIcons:" + hash.ToString("x16") + "\0";
                if (fileChars < key.Length) return False;
                Marshal.Copy(key.ToCharArray(), 0, file, key.Length);
                return Ok;
            }
            catch (Exception)
            {
                return False;
            }
        }

        public int Extract(string file, uint index, IntPtr large, IntPtr small, uint sizes)
        {
            try
            {
                Bitmap source = null;
                int largeSize = Limit(sizes & 0xffff, 32), smallSize = Limit(sizes >> 16, 16);
                try
                {
                    using (var apk = new ApkFile(_path)) source = apk.GetIcon(Math.Max(largeSize, smallSize));
                }
                catch (Exception) { }

                using (source = source ?? Placeholder(largeSize))
                {
                    if (large != IntPtr.Zero) Marshal.WriteIntPtr(large, Native.ToHIcon(source, largeSize));
                    if (small != IntPtr.Zero) Marshal.WriteIntPtr(small, Native.ToHIcon(source, smallSize));
                }
                return Ok;
            }
            catch (Exception)
            {
                return False;
            }
        }

        static int Limit(uint size, int fallback) => size == 0 ? fallback : (int)Math.Min(size, 256);

        /// <summary>Для APK без значка — значок самой программы.</summary>
        static Bitmap Placeholder(int size)
        {
            using (var icon = Icon.ExtractAssociatedIcon(typeof(ApkIconHandler).Assembly.Location))
            using (var bitmap = icon.ToBitmap())
                return new Bitmap(bitmap, size, size);
        }
    }

    /// <summary>Обёртка над COM-потоком, который передаёт Проводник.</summary>
    sealed class ComStream : Stream
    {
        readonly IStream _s;
        readonly IntPtr _result = Marshal.AllocCoTaskMem(8);
        readonly long _length;
        long _position;

        public ComStream(IStream s)
        {
            _s = s;
            s.Stat(out var stat, 1);
            _length = stat.cbSize;
            s.Seek(0, 0, IntPtr.Zero);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var target = offset == 0 ? buffer : new byte[count];
            Marshal.WriteInt64(_result, 0);
            _s.Read(target, count, _result);
            int read = Marshal.ReadInt32(_result);
            if (offset != 0) Buffer.BlockCopy(target, 0, buffer, offset, read);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? _position + offset : _length + offset;
            if (target < 0) throw new IOException("Недопустимая позиция");
            _s.Seek(target, 0, IntPtr.Zero);
            return _position = target;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;
        public override long Position { get => _position; set => Seek(value, SeekOrigin.Begin); }
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) Marshal.FreeCoTaskMem(_result);
            base.Dispose(disposing);
        }
    }

    static class Native
    {
        /// <summary>32-битный DIB с premultiplied alpha — в таком виде эскизы ждёт Проводник.</summary>
        public static IntPtr ToHBitmap(Bitmap source)
        {
            int w = source.Width, h = source.Height;
            var header = new BitmapInfoHeader { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
            IntPtr hbitmap = CreateDIBSection(IntPtr.Zero, ref header, 0, out IntPtr pixels, IntPtr.Zero, 0);
            if (hbitmap == IntPtr.Zero) return hbitmap;

            var bits = source.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(bits.Scan0 + y * bits.Stride, row, 0, row.Length);
                Marshal.Copy(row, 0, pixels + y * row.Length, row.Length);
            }
            source.UnlockBits(bits);
            return hbitmap;
        }

        public static IntPtr ToHIcon(Bitmap source, int size)
        {
            using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, size, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
                }
                return bitmap.GetHicon();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfoHeader
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
        }

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    }
}
