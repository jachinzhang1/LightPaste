using System;
using System.IO;
using System.Linq;
using System.Text;

namespace LightPaste
{
    // Headless tests for CI. Never access the clipboard, device list or network.
    internal static class Core
    {
        static void Assert(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
            Console.WriteLine("PASS " + message);
        }

        static Parcel RoundTrip(Parcel item)
        {
            using (var buffer = new MemoryStream())
            {
                item.Write(new BinaryWriter(buffer), null);
                buffer.Position = 0;
                return Parcel.Read(new BinaryReader(buffer));
            }
        }

        static void Reject<T>(Action action, string message) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                Console.WriteLine("PASS " + message);
                return;
            }
            throw new Exception(message);
        }

        [STAThread]
        static void Main()
        {
            const string text = "轻贴 · Clipboard 👋\r\n第二行";
            Assert(RoundTrip(Parcel.FromText(text)).Content == text, "UTF-8 text and line breaks");
            var bytes = Encoding.UTF8.GetBytes(text);
            var files = new Parcel(Kind.Files, new Part("测试.txt", bytes), new Part("empty.bin", new byte[0]));
            var copy = RoundTrip(files);
            Assert(copy.Parts.Length == 2 && copy.Parts[0].Data.SequenceEqual(bytes) &&
                copy.Parts[1].Data.Length == 0, "binary and empty files");
            Reject<Notice>(() => Parcel.FromText(new string('a', Parcel.MaxText + 1)), "oversized text");
            Reject<Notice>(() => new Parcel(Kind.Files, new Part("..\\x", bytes)), "nested path");
            Reject<Notice>(() => new Parcel(Kind.Files, new Part("NUL.txt", bytes)), "reserved name");
            Reject<Notice>(() => new Parcel(Kind.Files, new Part("a", bytes), new Part("A", bytes)), "duplicate file");
            Reject<InvalidDataException>(() => Parcel.Read(new BinaryReader(new MemoryStream(new byte[] { 255, 1 }))),
                "unknown payload type");
            Reject<EndOfStreamException>(() => Parcel.Read(new BinaryReader(new MemoryStream(
                new byte[] { (byte)Kind.Text, 1, 0, 0, 1, 0, 0, 0 }))), "truncated payload");
            Assert(Discovery.Valid("192.168.1.8") && !Discovery.Valid("127.0.0.1") &&
                !Discovery.Valid("not-an-ip"), "address parsing");
            Assert(Discovery.IsMesh("100.64.0.1") && !Discovery.IsMesh("100.128.0.1"), "mesh range");
        }
    }
}
