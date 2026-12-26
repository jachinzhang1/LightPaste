using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace LightPaste
{
    internal partial class Desktop
    {
        public readonly Window Win;
        readonly Assembly asm = Assembly.GetExecutingAssembly();
        readonly DispatcherTimer toastTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3.2)
        };
        readonly string folder;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        Transport transport;
        readonly Identity me;
        Peer target;
        Parcel outgoing;
        bool sending, capturing, closed, connected;
        readonly List<Tuple<Parcel, string>> inbox = new List<Tuple<Parcel, string>>();
        int cursor;
        [DllImport("ole32.dll")]
        static extern int OleInitialize(IntPtr reserved);
        [DllImport("ole32.dll")]
        static extern void OleUninitialize();
        [DllImport("user32.dll")]
        static extern bool FlashWindow(IntPtr hwnd, bool invert);
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--configure-inbound")
            {
                Environment.ExitCode = Firewall.Configure();
                return;
            }

            bool first;
            using (var mutex = new Mutex(true, @"Local\LightPaste_42836", out first))
            {
                if (!first)
                {
                    MessageBox.Show("轻贴已经在运行，请切换到已打开的窗口。", "轻贴");
                    return;
                }

                OleInitialize(IntPtr.Zero);
                try
                {
                    var app = new Application();
                    var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightPaste");
                    var desk = new Desktop(root);
                    desk.Win.Loaded += (s, e) => desk.Start();
                    app.Run(desk.Win);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("启动失败。" + ex.GetBaseException().Message, "轻贴", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    OleUninitialize();
                }
            }
        }

        T Get<T>(string name)
            where T : class
        {
            return (T)Win.FindName(name);
        }

        Button Btn(string key)
        {
            return Get<Button>(key);
        }

        TextBlock Txt(string key)
        {
            return Get<TextBlock>(key);
        }

        void Show(string name, bool value)
        {
            Get<UIElement>(name).Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        static SolidColorBrush ColorOf(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        static TextBlock Label(string text, double size, string color)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = ColorOf(color),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
        }

        static TextBlock Icon(string text, double size, string color)
        {
            var t = Label(text, size, color);
            t.FontFamily = new FontFamily("Segoe MDL2 Assets");
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return t;
        }

        IntPtr Handle
        {
            get
            {
                return new WindowInteropHelper(Win).Handle;
            }
        }

        void Toast(string text)
        {
            Txt("ToastText").Text = text;
            Show("Toast", true);
            toastTimer.Stop();
            toastTimer.Start();
        }

        public Desktop(string dir)
        {
            folder = dir;
            using (var s = asm.GetManifestResourceStream("Main"))
                Win = (Window)XamlReader.Load(s);
            using (var s = asm.GetManifestResourceStream("Logo"))
            {
                var icons = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Win.Icon = icons.Frames.Last();
            }

            me = new Identity(folder, Environment.MachineName);
            Win.MinHeight = Math.Min(Win.MinHeight, SystemParameters.WorkArea.Height);
            Win.MinWidth = Math.Min(Win.MinWidth, SystemParameters.WorkArea.Width);
            Win.Height = Math.Min(Win.Height, SystemParameters.WorkArea.Height);
            Win.Width = Math.Min(Win.Width, SystemParameters.WorkArea.Width);
            Txt("MyName").Text = me.Name;
            toastTimer.Tick += (s, e) =>
            {
                Show("Toast", false);
                toastTimer.Stop();
            };
            Btn("FirewallStatus").Click += (s, e) => Allow();
            Btn("Help").Click += (s, e) => Help();
            Btn("Add").Click += (s, e) => AddDevice();
            Btn("Refresh").Click += (s, e) =>
            {
                Refresh();
                Toast("正在刷新设备列表");
            };
            Get<Grid>("Put").MouseLeftButtonUp += (s, e) => Capture();
            Get<Grid>("Put").MouseEnter += (s, e) => Get<System.Windows.Shapes.Rectangle>("DropOutline").Fill = ColorOf("#EEF1FF");
            Get<Grid>("Put").MouseLeave += (s, e) => Get<System.Windows.Shapes.Rectangle>("DropOutline").Fill = ColorOf("#F8F9FF");
            Btn("Replace").Click += (s, e) => Capture();
            Btn("ClearOut").Click += (s, e) =>
            {
                outgoing = null;
                UpdateOut();
            };
            Btn("Send").Click += (s, e) => Send();
            Btn("Copy").Click += (s, e) => Copy();
            Btn("Prev").Click += (s, e) =>
            {
                if (cursor > 0)
                    cursor--;
                UpdateIn();
            };
            Btn("Next").Click += (s, e) =>
            {
                if (cursor < inbox.Count - 1)
                    cursor++;
                UpdateIn();
            };
            Btn("ClearIn").Click += (s, e) =>
            {
                inbox.RemoveAt(cursor);
                cursor = Math.Max(0, Math.Min(inbox.Count - 1, cursor));
                UpdateIn();
            };
            Win.PreviewKeyDown += (s, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control)
                    return;
                if (e.Key == Key.V)
                {
                    e.Handled = true;
                    Capture();
                }

                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    Send();
                }

                if (e.Key == Key.C && !(Keyboard.FocusedElement is TextBox && ((TextBox)Keyboard.FocusedElement).SelectionLength != 0))
                {
                    e.Handled = true;
                    Copy();
                }
            };
            Win.Closing += (s, e) =>
            {
                if ((sending || ClipboardBridge.HoldsFiles) && MessageBox.Show(Win, sending ? "仍在发送，确定中止并关闭吗？" : "剪贴板里的文件由轻贴提供。退出后将无法再粘贴这些文件，确定关闭吗？", "轻贴", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }

                closed = true;
                poll.Stop();
                toastTimer.Stop();
                discovery.Dispose();
                if (transport != null)
                    transport.Dispose();
                if (ClipboardBridge.HoldsFiles)
                    ClipboardBridge.OleSetClipboard(null);
            };
        }

        void Start()
        {
            transport = new Transport(me);
            transport.Confirm = Confirm;
            transport.Incoming = (p, item) => ui.Invoke(() => Receive(p, item));
            transport.Seen = p => ui.BeginInvoke(new Action(() => Observe(p)));
            try
            {
                transport.Start();
                connected = true;
            }
            catch (SocketException)
            {
                Txt("State").Text = "监听失败 · TCP 42836";
                Get<System.Windows.Shapes.Ellipse>("LocalDot").Fill = ColorOf("#F58056");
                Toast("无法监听 TCP 42836，请关闭占用该端口的程序并重启轻贴");
            }

            discovery.Found = ip => ui.BeginInvoke(new Action(() => ProbeAddress(ip)));
            try
            {
                discovery.Start();
            }
            catch (SocketException)
            {
                Toast("自动发现不可用，可手动添加 IP");
            }

            LoadPeers();
            Refresh();
            poll.Tick += (s, e) => Tick();
            poll.Start();
        }

        async void Capture()
        {
            if (capturing || sending)
                return;
            capturing = true;
            UpdateButtons();
            try
            {
                outgoing = await ClipboardBridge.Capture();
                UpdateOut();
            }
            catch (Notice ex)
            {
                Toast(ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                Toast("没有读取该文件的权限");
            }
            catch (IOException)
            {
                Toast("无法读取内容，请检查文件是否存在或重新复制");
            }
            catch (Exception)
            {
                Toast("无法读取剪贴板，请重新复制后再试");
            }
            finally
            {
                capturing = false;
                UpdateButtons();
            }
        }

        void Copy()
        {
            if (inbox.Count == 0)
                return;
            var item = inbox[cursor].Item1;
            try
            {
                ClipboardBridge.Publish(Handle, item);
                Toast(item.Type == Kind.Files ? "已复制文件，请保持轻贴打开，在文件夹中按 Ctrl + V" : "已复制，可以按 Ctrl + V 粘贴");
            }
            catch (Notice ex)
            {
                Toast(ex.Message);
            }
            catch
            {
                Toast("无法写入剪贴板，请稍后重试");
            }
        }

        async void Send()
        {
            if (capturing || sending)
                return;
            if (outgoing == null)
            {
                Toast("请先放入剪贴板内容");
                return;
            }

            if (target == null || !target.Online)
            {
                Toast("请先选择一台在线设备");
                return;
            }

            sending = true;
            UpdateButtons();
            var peer = new Peer(target.IP, target.Name, target.Id);
            var item = outgoing;
            Txt("SendTitle").Text = "连接中";
            try
            {
                var progress = new Progress<int>(n =>
                {
                    if (sending)
                        Txt("SendTitle").Text = n + "%";
                });
                await Task.Run(() => transport.Contact(peer, item, ((IProgress<int>)progress).Report));
                Toast("已送达 " + peer.Name);
                DrawPeers();
            }
            catch (Notice ex)
            {
                Toast(ex.Message);
            }
            catch (System.Security.Authentication.AuthenticationException)
            {
                Toast("设备身份已变化，请刷新并核对后重试");
            }
            catch (Exception)
            {
                Toast("未收到送达确认，请检查对方程序、网络和防火墙");
            }
            finally
            {
                sending = false;
                Txt("SendTitle").Text = "发送";
                UpdateButtons();
            }
        }

        void Receive(Peer p, Parcel item)
        {
            if (closed)
                throw new OperationCanceledException();
            inbox.Insert(0, Tuple.Create(item, p.Name + "  ·  " + DateTime.Now.ToString("HH:mm")));
            while (inbox.Count > 10 || inbox.Sum(x => (long)x.Item1.Size) > 96 * 1024 * 1024)
                inbox.RemoveAt(inbox.Count - 1);
            cursor = 0;
            UpdateIn();
            Toast("收到来自 " + p.Name + " 的内容");
            if (!Win.IsActive)
                FlashWindow(Handle, true);
            DrawPeers();
        }

        void UpdateButtons()
        {
            Btn("Send").IsEnabled = outgoing != null && target != null && target.Online && !sending && !capturing;
            Btn("Replace").IsEnabled = Btn("ClearOut").IsEnabled = !sending && !capturing;
            Btn("Copy").IsEnabled = inbox.Count != 0;
            var info = Txt("OutInfo");
            info.Text = capturing ? "正在读取剪贴板…" : outgoing == null ? "支持文本、图片和文件" : outgoing.Description + "  ·  " + Parcel.Units(outgoing.Size) + (target == null ? "    请先选择在线设备" : "    →    " + target.Name);
            info.ToolTip = info.Text;
        }

        void UpdateOut()
        {
            Show("Put", outgoing == null);
            Show("Replace", outgoing != null);
            Show("ClearOut", outgoing != null);
            Display("Out", outgoing);
            UpdateButtons();
        }

        void UpdateIn()
        {
            var item = inbox.Count == 0 ? null : inbox[cursor];
            Show("Wait", item == null);
            Show("ClearIn", item != null);
            Show("Paging", inbox.Count > 1);
            Btn("Prev").IsEnabled = cursor > 0;
            Btn("Next").IsEnabled = cursor < inbox.Count - 1;
            Txt("Page").Text = (cursor + 1) + " / " + inbox.Count;
            var t = Txt("InInfo");
            t.Text = item == null ? "收到内容后，点击复制即可粘贴" : "来自 " + item.Item2 + "    " + item.Item1.Description + "  ·  " + Parcel.Units(item.Item1.Size);
            t.ToolTip = t.Text;
            Display("In", item == null ? null : item.Item1);
            UpdateButtons();
        }

        void Display(string prefix, Parcel item)
        {
            Show(prefix + "View", item != null);
            var text = Get<TextBox>(prefix + "Text");
            text.Text = "";
            text.ScrollToHome();
            var image = Get<Image>(prefix + "Image");
            image.Source = null;
            var stack = Get<StackPanel>(prefix + "Files");
            stack.Children.Clear();
            if (item == null)
                return;
            Show(prefix + "Text", item.Type == Kind.Text);
            Show(prefix + "Image", item.Type == Kind.Picture);
            Show(prefix + "Scroll", item.Type == Kind.Files);
            if (item.Type == Kind.Text)
            {
                text.Text = item.Content.Length > 12000 ? item.Content.Substring(0, 12000) + "\r\n…（仅预览前 12000 个字符，发送和复制均为完整内容）" : item.Content;
                text.ScrollToHome();
            }

            if (item.Type == Kind.Picture)
                image.Source = item.Preview;
            if (item.Type == Kind.Files)
            {
                Get<ScrollViewer>(prefix + "Scroll").ScrollToHome();
                foreach (var part in item.Parts)
                {
                    var row = new DockPanel
                    {
                        Height = 34,
                        Margin = new Thickness(6, 1, 6, 1)
                    };
                    var size = Label(Parcel.Units(part.Data.Length), 12, "#78849F");
                    DockPanel.SetDock(size, Dock.Right);
                    row.Children.Add(size);
                    row.Children.Add(Icon("\uE8A5", 17, "#606BE7"));
                    var name = Label(part.Name, 13, "#2E3855");
                    name.Margin = new Thickness(10, 0, 10, 0);
                    name.ToolTip = part.Name;
                    row.Children.Add(name);
                    stack.Children.Add(row);
                }
            }
        }
    }
}
