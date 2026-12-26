using System;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace LightPaste
{
    internal static class IsolatedDesktop
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr CreateWindowStation(string name, int flags, uint access, IntPtr security);
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetProcessWindowStation(IntPtr handle);
        [DllImport("user32.dll")]
        static extern IntPtr GetProcessWindowStation();
        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr CreateDesktop(string name, IntPtr dev, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool SetThreadDesktop(IntPtr desktop);
        [DllImport("ole32.dll")]
        static extern int OleInitialize(IntPtr ptr);
        [DllImport("ole32.dll")]
        internal static extern int OleGetClipboard(out IDataObject obj);
        [DllImport("ole32.dll")]
        internal static extern void ReleaseStgMedium(ref STGMEDIUM m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetUserObjectInformation(IntPtr h, int type, StringBuilder name, int len, out int needed);
        static string ObjectName(IntPtr h)
        {
            int size;
            var s = new StringBuilder(256);
            if (!GetUserObjectInformation(h, 2, s, 512, out size))
                throw new Exception("name");
            return s.ToString();
        }


        internal static int Run(Action test)
        {
            try
            {
                var old = GetProcessWindowStation();
                var station = CreateWindowStation(null, 0, 0x2000000, IntPtr.Zero);
                if (station == IntPtr.Zero)
                    throw new Exception("Create failed " + Marshal.GetLastWin32Error());
                if (!SetProcessWindowStation(station) || GetProcessWindowStation() == old)
                    throw new Exception("Cannot isolate clipboard " + Marshal.GetLastWin32Error());

                if (ObjectName(old) == ObjectName(station) || ObjectName(station).ToLower() == "winsta0")
                    throw new Exception("not isolated");
                var desk = CreateDesktop("Private", IntPtr.Zero, IntPtr.Zero, 0, 0x2000000, IntPtr.Zero);
                var thread = new Thread(() =>
                {
                    if (!SetThreadDesktop(desk))
                        throw new Exception("SetThreadDesktop " + Marshal.GetLastWin32Error());
                    Marshal.ThrowExceptionForHR(OleInitialize(IntPtr.Zero));
                    Console.WriteLine("Isolated station active");
                    try
                    {
                        test();
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine(e.GetType().FullName);
                        Console.WriteLine(e.Message);
                        Console.WriteLine(e.StackTrace);
                        Environment.Exit(1);
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                return 1;
            }
        }
    }
}
