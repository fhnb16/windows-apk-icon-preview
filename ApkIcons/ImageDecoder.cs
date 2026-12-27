using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace ApkIcons
{
    /// <summary>PNG/JPEG/GIF декодирует GDI+, WebP — кодек Windows (WIC, есть в Windows 10 1809 и новее).</summary>
    static class ImageDecoder
    {
        public static Bitmap Decode(byte[] data)
        {
            if (data.Length > 12 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' && data[8] == 'W')
                return DecodeWithWic(data);

            using (var stream = new MemoryStream(data))
            using (var image = Image.FromStream(stream))
                return new Bitmap(image, image.Width, image.Height);
        }

        static Bitmap DecodeWithWic(byte[] data)
        {
            IntPtr stream = IntPtr.Zero, factory = IntPtr.Zero, decoder = IntPtr.Zero, frame = IntPtr.Zero, converted = IntPtr.Zero;
            try
            {
                stream = SHCreateMemStream(data, (uint)data.Length);
                if (stream == IntPtr.Zero) throw new OutOfMemoryException();

                Check(WICCreateImagingFactory_Proxy(0x236, out factory));
                Check(IWICImagingFactory_CreateDecoderFromStream_Proxy(factory, stream, IntPtr.Zero, 0, out decoder));
                Check(IWICBitmapDecoder_GetFrame_Proxy(decoder, 0, out frame));
                var bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f");    // GUID_WICPixelFormat32bppBGRA
                Check(WICConvertBitmapSource(ref bgra, frame, out converted));
                Check(IWICBitmapSource_GetSize_Proxy(converted, out uint w, out uint h));
                if (w == 0 || h == 0 || w > 8192 || h > 8192) throw new InvalidDataException("Недопустимый размер картинки");

                var bitmap = new Bitmap((int)w, (int)h, PixelFormat.Format32bppArgb);
                var bits = bitmap.LockBits(new Rectangle(0, 0, (int)w, (int)h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int hr = IWICBitmapSource_CopyPixels_Proxy(converted, IntPtr.Zero, (uint)bits.Stride, (uint)bits.Stride * h, bits.Scan0);
                bitmap.UnlockBits(bits);
                if (hr < 0) bitmap.Dispose();
                Check(hr);
                return bitmap;
            }
            finally
            {
                foreach (var p in new[] { converted, frame, decoder, factory, stream })
                    if (p != IntPtr.Zero) Marshal.Release(p);
            }
        }

        static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

        [DllImport("shlwapi.dll")]
        static extern IntPtr SHCreateMemStream(byte[] data, uint size);

        [DllImport("windowscodecs.dll")]
        static extern int WICCreateImagingFactory_Proxy(uint sdkVersion, out IntPtr factory);

        [DllImport("windowscodecs.dll")]
        static extern int IWICImagingFactory_CreateDecoderFromStream_Proxy(IntPtr factory, IntPtr stream, IntPtr vendor, uint options, out IntPtr decoder);

        [DllImport("windowscodecs.dll")]
        static extern int IWICBitmapDecoder_GetFrame_Proxy(IntPtr decoder, uint index, out IntPtr frame);

        [DllImport("windowscodecs.dll")]
        static extern int WICConvertBitmapSource(ref Guid format, IntPtr source, out IntPtr result);

        [DllImport("windowscodecs.dll")]
        static extern int IWICBitmapSource_GetSize_Proxy(IntPtr source, out uint width, out uint height);

        [DllImport("windowscodecs.dll")]
        static extern int IWICBitmapSource_CopyPixels_Proxy(IntPtr source, IntPtr rect, uint stride, uint size, IntPtr buffer);
    }
}
