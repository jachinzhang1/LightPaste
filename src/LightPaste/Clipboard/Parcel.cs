using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LightPaste
{
    internal enum Kind : byte
    {
        Text = 1,
        Picture = 2,
        Files = 3
    }

    internal sealed class Part
    {
        public readonly string Name;
        public readonly byte[] Data;
        public Part(string name, byte[] data)
        {
            Name = name;
            Data = data;
        }
    }

    internal sealed class Parcel
    {
        public const int MaxSize = 64 * 1024 * 1024, MaxFiles = 64, MaxText = 4 * 1024 * 1024;
        const long Pixels = 32000000;
        public readonly Kind Type;
        public readonly Part[] Parts;
        public readonly int Size;
        public readonly BitmapSource Preview;
        public readonly string Description, Content;
        public static string Units(long n)
        {
            if (n < 1024)
                return n + " B";
            if (n < 1048576)
                return (n / 1024.0).ToString("0.#") + " KB";
            return (n / 1048576.0).ToString("0.##") + " MB";
        }

        public Parcel(Kind kind, params Part[] parts)
        {
            Type = kind;
            Parts = parts;
            Size = parts.Sum(p => p.Data.Length);
            if (Size > MaxSize)
                throw new Notice("单次最多发送 64 MB");
            if (kind == Kind.Files)
            {
                if (parts.Length < 1 || parts.Length > MaxFiles)
                    throw new Notice("单次最多发送 64 个文件");
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in parts)
                {
                    var n = p.Name;
                    if (n.Length == 0 || n.Length > 255 || n.Trim() != n || n.EndsWith(".") || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Regex.IsMatch(n, @"[\u202A-\u202E\u2066-\u2069]|^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(?:\.|$)", RegexOptions.IgnoreCase))
                        throw new Notice("包含不受支持的文件名");
                    if (!names.Add(n))
                        throw new Notice("请先移除重名的文件");
                }

                Description = parts.Length + " 个文件";
            }
            else if (kind == Kind.Text)
            {
                if (Size > MaxText)
                    throw new Notice("文本最多 4 MB");
                Content = new UTF8Encoding(false, true).GetString(parts[0].Data);
                if (Content.Length == 0 || Content.Contains('\0'))
                    throw new Notice("无法读取这段文本");
                Description = "文本 · " + Content.Length.ToString("N0") + " 字符";
            }
            else if (kind == Kind.Picture)
            {
                var data = parts[0].Data;
                if (data.Length < 33 || BitConverter.ToUInt64(data, 0) != 0x0A1A0A0D474E5089UL || Encoding.ASCII.GetString(data, 12, 4) != "IHDR")
                    throw new InvalidDataException();
                int width = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(data, 16));
                int height = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(data, 20));
                CheckPixels(width, height);
                Preview = Decode(data, true);
                Description = "图片 · " + width + " × " + height;
            }
            else
                throw new InvalidDataException();
        }

        static void CheckPixels(int w, int h)
        {
            if (w < 1 || h < 1 || w > 32768 || h > 32768 || (long)w * h > Pixels)
                throw new Notice("图片过大，最多支持 3200 万像素");
        }

        public static BitmapSource Decode(byte[] bytes, bool small)
        {
            using (var ms = new MemoryStream(bytes, false))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.StreamSource = ms;
                if (small)
                {
                    int w = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 16));
                    int h = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(bytes, 20));
                    if (w >= h && w > 1200)
                        bmp.DecodePixelWidth = 1200;
                    else if (h > w && h > 1200)
                        bmp.DecodePixelHeight = 1200;
                }

                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
        }

        public static Parcel FromText(string text)
        {
            return new Parcel(Kind.Text, new Part("", Encoding.UTF8.GetBytes(text)));
        }

        public static Parcel FromImage(BitmapSource bitmap)
        {
            CheckPixels(bitmap.PixelWidth, bitmap.PixelHeight);
            byte[] png;
            using (var buffer = new MemoryStream())
            {
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bitmap));
                enc.Save(buffer);
                png = buffer.ToArray();
            }

            return new Parcel(Kind.Picture, new Part("", png));
        }

        public static Parcel FromFiles(string[] paths)
        {
            if (paths.Length > MaxFiles)
                throw new Notice("单次最多发送 64 个文件");
            var parts = new List<Part>();
            int remain = MaxSize;
            foreach (var path in paths)
            {
                if (Directory.Exists(path))
                    throw new Notice("暂不支持文件夹，请选择文件");
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (f.Length > remain)
                        throw new Notice("文件总大小不能超过 64 MB");
                    byte[] bytes = new byte[(int)f.Length];
                    for (int pos = 0; pos < bytes.Length;)
                    {
                        int n = f.Read(bytes, pos, bytes.Length - pos);
                        if (n == 0)
                            throw new EndOfStreamException();
                        pos += n;
                    }

                    remain -= bytes.Length;
                    parts.Add(new Part(Path.GetFileName(path), bytes));
                }
            }

            return new Parcel(Kind.Files, parts.ToArray());
        }

        public void Write(BinaryWriter w, Action<int> progress)
        {
            w.Write((byte)Type);
            w.Write((byte)Parts.Length);
            int total = 0, last = -1;
            foreach (var p in Parts)
            {
                Wire.Put(w, p.Name);
                w.Write(p.Data.Length);
                for (int i = 0; i < p.Data.Length;)
                {
                    int n = Math.Min(65536, p.Data.Length - i);
                    w.Write(p.Data, i, n);
                    i += n;
                    total += n;
                    int pc = (int)(100L * total / Size);
                    if (pc != last && progress != null)
                        progress(pc);
                    last = pc;
                }
            }
        }

        public static Parcel Read(BinaryReader r)
        {
            var kind = (Kind)r.ReadByte();
            int count = r.ReadByte();
            if (count < 1 || count > MaxFiles || (kind != Kind.Files && count != 1) || !Enum.IsDefined(typeof(Kind), kind))
                throw new InvalidDataException();
            int remaining = kind == Kind.Text ? MaxText : MaxSize;
            var parts = new List<Part>();
            for (int k = 0; k < count; k++)
            {
                string name = Wire.Get(r, 1024);
                int n = r.ReadInt32();
                if (n < 0 || n > remaining)
                    throw new InvalidDataException();
                remaining -= n;
                var data = new byte[n];
                for (int pos = 0; pos < n;)
                {
                    int len = r.Read(data, pos, Math.Min(n - pos, 65536));
                    if (len == 0)
                        throw new EndOfStreamException();
                    pos += len;
                }

                parts.Add(new Part(name, data));
            }

            return new Parcel(kind, parts.ToArray());
        }
    }
}
