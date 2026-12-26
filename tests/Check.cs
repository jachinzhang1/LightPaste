using System;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.IO;
using System.Net;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices.ComTypes;

namespace LightPaste
{
    class Check
    {
        [STAThread]
        static int Main(string[] args)
        {
            return IsolatedDesktop.Run(RunTest);
        }

        static void Assert(bool condition, string label)
        {
            if (!condition)
                throw new Exception(label);
            Console.WriteLine("PASS " + label);
        }

        static void RunTest()
        {
            var window = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("memory") { Width = 2, Height = 2, WindowStyle = 0 });
            var a = new Identity("client", "A");
            var b = new Identity("server", "B");
            using (var server = new Transport(b, 44382, IPAddress.Loopback))
            using (var client = new Transport(a, 44382))
            {
                Parcel received = null;
                string k1 = null, k2 = null;
                int calls = 0;
                server.Confirm = (p, k, d) =>
                {
                    k1 = k;
                    calls++;
                    return true;
                };
                client.Confirm = (p, k, d) =>
                {
                    k2 = k;
                    return true;
                };
                a.Remember(b.Id, false);
                b.Remember(a.Id, false);
                server.Incoming = (p, i) => received = i;
                server.Start();
                var peer = client.Contact(new Peer("127.0.0.1", "b"));
                Assert(peer.Name == "B" && peer.Id == b.Id, "live peer");
                var txt = Parcel.FromText("剪贴板🤔\r\n hello!");
                client.Contact(peer, txt);
                Assert(k1 != null && k1 == k2, "pairing match");
                ClipboardBridge.Publish(window.Handle, received);
                Assert(ClipboardBridge.Capture().Result.Content == txt.Content, "clipboard text roundtrip");
                var bitmap = BitmapSource.Create(3, 2, 96, 96, PixelFormats.Bgra32, null, Enumerable.Range(0, 24).Select(x => (byte)(10 * x)).ToArray(), 12);
                var pic = Parcel.FromImage(bitmap);
                client.Contact(peer, pic);
                ClipboardBridge.Publish(window.Handle, received);
                var copy = ClipboardBridge.Capture().Result;
                Assert(copy.Preview.PixelWidth == 3 && pic.Parts[0].Data.SequenceEqual(copy.Parts[0].Data), "PNG roundtrip");
                Console.WriteLine("Formats: " + String.Join(" ", System.Windows.Clipboard.GetDataObject().GetFormats()));
                Assert(System.Windows.Clipboard.GetImage().PixelHeight == 2, "Windows bitmap fallback");
                System.Windows.Clipboard.SetImage(bitmap);
                Assert(ClipboardBridge.Capture().Result.Preview.PixelWidth == 3, "Windows screenshot import");
                var originals = new System.Collections.Specialized.StringCollection();
                originals.Add(Path.GetFullPath("Check.cs"));
                System.Windows.Clipboard.SetFileDropList(originals);
                Assert(ClipboardBridge.Capture().Result.Parts[0].Data.SequenceEqual(File.ReadAllBytes("Check.cs")), "file drop clipboard import");
                byte[] big = new byte[Parcel.MaxSize];
                new Random(8828).NextBytes(big);
                var progress = 0;
                client.Contact(peer, new Parcel(Kind.Files, new Part("边界 ✨.bin", big), new Part("empty", new byte[0])), v => progress = v);
                Assert(progress == 100 && received.Parts[0].Data.SequenceEqual(big) && received.Parts[1].Data.Length == 0, "64 MiB and empty file");
                var files = Parcel.FromFiles(new[] { "Check.exe", "Check.cs" });
                client.Contact(peer, files);
                Assert(calls == 1, "pinned reconnect");
                ClipboardBridge.Publish(window.Handle, received);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Assert(ClipboardBridge.HoldsFiles, "clipboard owner");
                IDataObject obj;
                Marshal.ThrowExceptionForHR(IsolatedDesktop.OleGetClipboard(out obj));
                STGMEDIUM m;
                var f = VirtualFiles.Format(VirtualFiles.Descriptors);
                obj.GetData(ref f, out m);
                var ptr = ClipboardBridge.GlobalLock(m.unionmember);
                Assert(Marshal.ReadInt32(ptr) == 2 && Marshal.PtrToStringUni(IntPtr.Add(ptr, 4 + 592 + 72)) == "Check.cs" && Marshal.ReadInt32(ptr, 4 + 68) == files.Parts[0].Data.Length, "virtual file names and sizes");
                ClipboardBridge.GlobalUnlock(m.unionmember);
                IsolatedDesktop.ReleaseStgMedium(ref m);
                for (int i = 0; i < 2; i++)
                {
                    f = VirtualFiles.Format(VirtualFiles.Contents, i);
                    obj.GetData(ref f, out m);
                    var data = new byte[files.Parts[i].Data.Length];
                    ((IStream)Marshal.GetObjectForIUnknown(m.unionmember)).Read(data, data.Length, IntPtr.Zero);
                    Assert(data.SequenceEqual(files.Parts[i].Data), "virtual file content " + i);
                    IsolatedDesktop.ReleaseStgMedium(ref m);
                }

                ClipboardBridge.OleSetClipboard(null);
                b.Remember(a.Id, false);
                received = null;
                server.Confirm = (p, k, d) => false;
                try
                {
                    client.Contact(peer, txt);
                }
                catch (Notice)
                {
                }

                Assert(received == null && !b.Knows(a.Id), "declined sender");
                try
                {
                    new Parcel(Kind.Files, new Part("..\\test", new byte[0]));
                    throw new Exception("accepted path traversal");
                }
                catch (Notice)
                {
                    Console.WriteLine("PASS rejected path");
                }
            }
        }
    }
}
