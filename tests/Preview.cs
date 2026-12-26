using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Threading;
using System.Reflection;

namespace LightPaste
{
    class Preview
    {
        [STAThread]
        static void Main()
        {
            try
            {
                var app = new Application();
                var desk = new Desktop("preview");
                var win = desk.Win;
                win.ShowInTaskbar = false;
                win.ShowActivated = false;
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = -10000;
                win.Top = -10000;
                win.Show();
                if (win.WindowStyle != WindowStyle.SingleBorderWindow || win.ResizeMode != ResizeMode.CanResize || System.Windows.Shell.WindowChrome.GetWindowChrome(win) != null || win.FindName("TitleArea") != null)
                    throw new Exception("Native frame required");
                Console.WriteLine("PASS native resizable window");
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(Desktop);
                type.GetField("local", flags).SetValue(desk, new Dictionary<string, System.Net.IPAddress> { { "192.168.1.22", System.Net.IPAddress.Broadcast }, { "100.78.3.20", null } });
                ((System.Windows.Controls.TextBlock)win.FindName("MyName")).Text = "Office-PC";
                type.GetMethod("DrawLocal", flags).Invoke(desk, null);
                Render(win, "empty");
                bool checkedHelp = false;
                win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    Window dialog = win.OwnedWindows[0];
                    var body = (System.Windows.Controls.StackPanel)dialog.Content;
                    string help = ((System.Windows.Controls.TextBlock)body.Children[1]).Text;
                    checkedHelp = help.Contains("Ctrl + V") && help.Contains("42836") && !help.Contains("本机 IPv4") && !help.Contains("192.168.1.22") && !help.Contains("100.78.3.20") && !help.Contains("传输监听") && !help.Contains("局域网发现");
                    Render(dialog, "help");
                    dialog.Close();
                }));
                type.GetMethod("Help", flags).Invoke(desk, null);
                if (!checkedHelp)
                    throw new Exception("Unexpected help content");
                Console.WriteLine("PASS help omits device addresses and listener status");
                var peers = (Dictionary<string, Peer>)type.GetField("peers", flags).GetValue(desk);
                peers.Add("1", new Peer("100.87.90.12", "LAPTOP-A01"));
                peers.Add("2", new Peer("192.168.1.9", "工作室电脑", "2") { Online = true });
                type.GetMethod("DrawPeers", flags).Invoke(desk, null);
                Render(win, "peers");
                var outgoing = Parcel.FromText("按 Ctrl + V 在电脑之间传递剪贴板内容。\r\nHello Windows 👋");
                type.GetField("outgoing", flags).SetValue(desk, outgoing);
                type.GetMethod("UpdateOut", flags).Invoke(desk, null);
                type.GetMethod("Receive", flags).Invoke(desk, new object[] { peers["2"], Parcel.FromFiles(new[] { "Check.cs", "Check.exe" }) });
                Render(win, "full");
                win.Width = 815;
                win.Height = 600;
                ((UIElement)win.FindName("FirewallStatus")).Visibility = Visibility.Visible;
                ((System.Windows.Controls.TextBlock)win.FindName("State")).Text = "本机接收受限";
                Render(win, "small");
                win.Close();
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                Environment.Exit(1);
            }
        }

        static void Render(Window w, string name)
        {
            w.UpdateLayout();
            w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
            }));
            var root = (FrameworkElement)VisualTreeHelper.GetChild(w, 0);
            var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = File.Create(name + ".png"))
                enc.Save(stream);
        }
    }
}
