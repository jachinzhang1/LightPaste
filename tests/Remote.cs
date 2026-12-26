using System;
using System.Threading;
using System.Linq;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Threading;
using System.Text;

namespace LightPaste
{
    class Remote
    {
        [STAThread]
        static int Main(string[] args)
        {
            return IsolatedDesktop.Run(args.Length == 0 ? (Action)Parent : Child);
        }

        static void Assert(bool valid, string name)
        {
            if (!valid)
                throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }

        static void Child()
        {
            var a = new Identity("client", "A");
            using (var client = new Transport(a, 44382))
            {
                client.Confirm = (p, k, d) => true;
                var peer = client.Contact(new Peer("127.0.0.1", "B"));
                Assert(peer.Online && peer.Name == "B", "online");
                var files = Parcel.FromFiles(new[] { "Check.cs", "Remote.exe", "Remote.cs" });
                client.Contact(peer, files);
                Thread.Sleep(250);
                IDataObject obj;
                Marshal.ThrowExceptionForHR(IsolatedDesktop.OleGetClipboard(out obj));
                STGMEDIUM m;
                var f = VirtualFiles.Format(VirtualFiles.Descriptors);
                obj.GetData(ref f, out m);
                var ptr = ClipboardBridge.GlobalLock(m.unionmember);
                Assert(Marshal.ReadInt32(ptr) == 3 && Marshal.PtrToStringUni(IntPtr.Add(ptr, 4 + 592 + 72)) == "Remote.exe", "cross-process descriptors");
                ClipboardBridge.GlobalUnlock(m.unionmember);
                IsolatedDesktop.ReleaseStgMedium(ref m);
                for (int i = 0; i < 3; i++)
                {
                    f = VirtualFiles.Format(VirtualFiles.Contents, i);
                    obj.GetData(ref f, out m);
                    var data = new byte[files.Parts[i].Data.Length];
                    ((IStream)Marshal.GetObjectForIUnknown(m.unionmember)).Read(data, data.Length, IntPtr.Zero);
                    Assert(data.SequenceEqual(files.Parts[i].Data), "cross-process stream " + i);
                    IsolatedDesktop.ReleaseStgMedium(ref m);
                }

                client.Contact(peer, Parcel.FromText("shutdown"));
                bool failed = false;
                try
                {
                    client.Contact(peer);
                }
                catch
                {
                    failed = true;
                }

                Assert(failed, "offline");
            }
        }

        static void Parent()
        {
            var b = new Identity("server", "B");
            var ui = Dispatcher.CurrentDispatcher;
            using (var server = new Transport(b, 44382, IPAddress.Loopback))
            {
                server.Confirm = (p, k, d) => true;
                server.Incoming = (p, item) => ui.Invoke(new Action(() =>
                {
                    if (item.Type == Kind.Files)
                        ClipboardBridge.Publish(IntPtr.Zero, item);
                    else
                        server.Dispose();
                }));
                server.Start();
                var frame = new DispatcherFrame();
                using (var proc = Process.Start(new ProcessStartInfo("Remote.exe", "child") { UseShellExecute = false }))
                {
                    var timer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(200)
                    };
                    var start = DateTime.Now;
                    timer.Tick += (s, e) =>
                    {
                        if (proc.HasExited)
                            frame.Continue = false;
                        else if ((DateTime.Now - start).TotalSeconds > 15)
                        {
                            proc.Kill();
                            frame.Continue = false;
                        }
                    };
                    timer.Start();
                    Dispatcher.PushFrame(frame);
                    timer.Stop();
                    proc.WaitForExit();
                    Assert(proc.ExitCode == 0, "separate-process transfer");
                }

                ClipboardBridge.OleSetClipboard(null);
            }
        }
    }
}
