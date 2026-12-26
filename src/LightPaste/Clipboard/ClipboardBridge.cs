using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace LightPaste
{
    internal static class ClipboardBridge
    {
        [DllImport("ole32.dll")]
        internal static extern int OleSetClipboard([MarshalAs(UnmanagedType.Interface)] ComData obj);
        [DllImport("ole32.dll")]
        static extern int OleIsCurrentClipboard(ComData obj);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll")]
        static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")]
        static extern bool CloseClipboard();
        [DllImport("user32.dll")]
        static extern bool EmptyClipboard();
        [DllImport("user32.dll")]
        static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("user32.dll")]
        static extern IntPtr GetClipboardData(uint format);
        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
        [DllImport("kernel32.dll")]
        internal static extern IntPtr GlobalFree(IntPtr mem);
        [DllImport("kernel32.dll")]
        internal static extern IntPtr GlobalLock(IntPtr mem);
        [DllImport("kernel32.dll")]
        internal static extern bool GlobalUnlock(IntPtr mem);
        [DllImport("kernel32.dll")]
        static extern UIntPtr GlobalSize(IntPtr mem);
        static WeakReference current = new WeakReference(null);
        static uint Png
        {
            get
            {
                return RegisterClipboardFormat("PNG");
            }
        }

        internal static IntPtr Block(byte[] data)
        {
            IntPtr h = GlobalAlloc(0x42, (UIntPtr)(uint)Math.Max(1, data.Length));
            var ptr = GlobalLock(h);
            if (ptr == IntPtr.Zero)
            {
                GlobalFree(h);
                throw new OutOfMemoryException();
            }

            try
            {
                Marshal.Copy(data, 0, ptr, data.Length);
            }
            finally
            {
                GlobalUnlock(h);
            }

            return h;
        }

        static void Set(uint id, byte[] data)
        {
            IntPtr h = Block(data);
            if (SetClipboardData(id, h) == IntPtr.Zero)
            {
                GlobalFree(h);
                throw new Notice("剪贴板写入失败，请重试");
            }
        }

        public static bool HoldsFiles
        {
            get
            {
                var obj = current.Target as VirtualFiles;
                return obj != null && OleIsCurrentClipboard(obj) == 0;
            }
        }

        public static Task<Parcel> Capture()
        {
            var own = current.Target as VirtualFiles;
            if (own != null && OleIsCurrentClipboard(own) == 0)
                return Task.FromResult(own.Item);
            if (Clipboard.ContainsFileDropList())
            {
                var paths = Clipboard.GetFileDropList().Cast<string>().ToArray();
                if (paths.Length > 0)
                    return Task.Run(() => Parcel.FromFiles(paths));
            }

            byte[] png = null;
            if (OpenClipboard(IntPtr.Zero))
                try
                {
                    IntPtr h = GetClipboardData(Png);
                    if (h != IntPtr.Zero)
                    {
                        long n = (long)GlobalSize(h).ToUInt64();
                        if (n > Parcel.MaxSize)
                            throw new Notice("图片超出 64 MB");
                        IntPtr p = GlobalLock(h);
                        if (p != IntPtr.Zero)
                            try
                            {
                                png = new byte[n];
                                Marshal.Copy(p, png, 0, (int)n);
                            }
                            finally
                            {
                                GlobalUnlock(h);
                            }
                    }
                }
                finally
                {
                    CloseClipboard();
                }

            if (png != null && png.Length > 0)
                return Task.Run(() => new Parcel(Kind.Picture, new Part("", png)));
            if (Clipboard.ContainsImage())
            {
                var image = Clipboard.GetImage();
                if (image != null)
                {
                    // Legacy Windows bitmaps often contain an unused, zero alpha channel.
                    var solid = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
                    solid.Freeze();
                    return Task.Run(() => Parcel.FromImage(solid));
                }
            }

            if (Clipboard.ContainsText())
                return Task.FromResult(Parcel.FromText(Clipboard.GetText()));
            throw new Notice("请先复制文本、图片或文件");
        }

        public static void Publish(IntPtr owner, Parcel item)
        {
            if (item.Type == Kind.Files)
            {
                var obj = new VirtualFiles(item);
                Marshal.ThrowExceptionForHR(OleSetClipboard(obj));
                current.Target = obj;
                return;
            }

            byte[] dib = null;
            if (item.Type == Kind.Picture)
            {
                var src = Parcel.Decode(item.Parts[0].Data, false);
                var rgb = new FormatConvertedBitmap(src, PixelFormats.Bgr24, null, 0);
                int stride = ((src.PixelWidth * 3 + 3) / 4) * 4;
                dib = new byte[40 + stride * src.PixelHeight];
                using (var b = new BinaryWriter(new MemoryStream(dib)))
                {
                    b.Write(40);
                    b.Write(src.PixelWidth);
                    b.Write(src.PixelHeight);
                    b.Write((short)1);
                    b.Write((short)24);
                    b.Write(0);
                    b.Write(dib.Length - 40);
                }

                rgb.CopyPixels(Int32Rect.Empty, dib, stride, 40);
                byte[] row = new byte[stride];
                for (int y = 0; y < src.PixelHeight / 2; y++)
                {
                    int top = 40 + y * stride, bottom = 40 + (src.PixelHeight - 1 - y) * stride;
                    Buffer.BlockCopy(dib, top, row, 0, stride);
                    Buffer.BlockCopy(dib, bottom, dib, top, stride);
                    Buffer.BlockCopy(row, 0, dib, bottom, stride);
                }
            }

            if (!OpenClipboard(owner))
                throw new Notice("剪贴板正忙，请重试");
            try
            {
                if (!EmptyClipboard())
                    throw new Notice("剪贴板正忙，请重试");
                Set(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"), new byte[4]);
                if (item.Type == Kind.Text)
                    Set(13, Encoding.Unicode.GetBytes(item.Content + "\0"));
                else
                {
                    Set(Png, item.Parts[0].Data);
                    Set(8, dib);
                }
            }
            finally
            {
                CloseClipboard();
            }
        }
    }
}
