using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace LightPaste
{
    internal partial class Desktop
    {
        Window Dialog(string title, string info, out StackPanel body)
        {
            var dialog = new Window
            {
                Owner = Win,
                Icon = Win.Icon,
                Title = title,
                Background = Brushes.White,
                FontFamily = Win.FontFamily,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 446,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize
            };
            body = new StackPanel
            {
                Margin = new Thickness(25, 20, 25, 22)
            };
            dialog.Content = body;
            var h = Label(title, 18, "#23304C");
            h.FontWeight = FontWeights.Bold;
            body.Children.Add(h);
            var t = Label(info, 13, "#51607B");
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = 23;
            t.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(t);
            return dialog;
        }

        void Actions(Window dlg, StackPanel body, string ok, string cancel = null)
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 22, 0, 0)
            };
            if (cancel != null)
            {
                var no = new Button
                {
                    IsCancel = true,
                    Content = cancel,
                    Style = (Style)Win.FindResource("Action"),
                    Background = ColorOf("#F1F3F9"),
                    Foreground = ColorOf("#52607A"),
                    Margin = new Thickness(0, 0, 10, 0)
                };
                actions.Children.Add(no);
            }

            var yes = new Button
            {
                Content = ok,
                Style = (Style)Win.FindResource("Action"),
                Padding = new Thickness(16, 5, 16, 5)
            };
            yes.Click += (s, e) => dlg.DialogResult = true;
            actions.Children.Add(yes);
            body.Children.Add(actions);
            dlg.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                    dlg.DialogResult = false;
            };
        }

        void AddDevice()
        {
            StackPanel body;
            var dlg = Dialog("添加设备", "输入对方的局域网或 Tailscale IPv4 地址。跨子网时，请使用当前网络能访问的地址。", out body);
            var address = new TextBox
            {
                FontSize = 15,
                Margin = new Thickness(0, 15, 0, 0),
                Padding = new Thickness(10, 8, 10, 8),
                MaxLength = 15,
                BorderBrush = ColorOf("#C8D1EC")
            };
            body.Children.Add(address);
            Actions(dlg, body, "添加", "取消");
            dlg.Loaded += (s, e) => address.Focus();
            address.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                    dlg.DialogResult = true;
            };
            if (dlg.ShowDialog() != true)
                return;
            var ip = address.Text.Trim();
            if (!Discovery.Valid(ip) || local.ContainsKey(ip))
            {
                Toast("请输入对方有效的 IPv4 地址");
                return;
            }

            Peer p;
            if (!peers.TryGetValue(ip, out p))
            {
                p = new Peer(ip, "手动添加");
                peers[ip] = p;
            }

            requested = ip;
            p.Manual = true;
            SavePeers();
            DrawPeers();
            Probe(ip);
        }

        bool Confirm(Peer peer, string key, bool sender)
        {
            return ui.Invoke<bool>(() =>
            {
                if (closed || prompting)
                    return false;
                prompting = true;
                try
                {
                    if (Win.WindowState == WindowState.Minimized)
                        Win.WindowState = WindowState.Normal;
                    StackPanel body;
                    var dlg = Dialog(sender ? "与对方确认配对" : "收到配对请求", peer.Name + "  ·  " + peer.IP + "\n请核对两台电脑上的配对码。仅在配对码相同且你认识对方时同意。配对后可相互发送内容，右键设备可解除。", out body);
                    var code = Label(key, 26, "#505CDD");
                    code.HorizontalAlignment = HorizontalAlignment.Center;
                    code.FontFamily = new FontFamily("Consolas");
                    code.FontWeight = FontWeights.Bold;
                    body.Children.Add(new Border { Child = code, CornerRadius = new CornerRadius(9), Background = ColorOf("#F1F3FF"), Padding = new Thickness(16), Margin = new Thickness(0, 16, 0, 0) });
                    Actions(dlg, body, sender ? "一致并发送" : "一致并允许", sender ? "取消" : "拒绝");
                    var timer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromSeconds(75)
                    };
                    timer.Tick += (s, e) => dlg.DialogResult = false;
                    timer.Start();
                    try
                    {
                        return dlg.ShowDialog() == true;
                    }
                    finally
                    {
                        timer.Stop();
                    }
                }
                finally
                {
                    prompting = false;
                }
            });
        }

        void Help()
        {
            StackPanel body;
            var dlg = Dialog("轻贴使用帮助", "1. 两台电脑都打开轻贴，在左侧选择在线设备。首次发送需在两端核对配对码。右键设备可解除配对。\n\n" +
                "2. 复制好内容后，在轻贴按 Ctrl + V，点击发送或按 Ctrl + Enter。接收方点击复制，再到目标应用粘贴。\n\n" +
                "3. 图片和文件在内存中传输。粘贴文件前请保持轻贴打开。单次支持 64 MB、64 个文件，不含文件夹。文本上限 4 MB。关闭后清空收发记录。\n\n" +
                "连接问题\n请在受信任的网络允许轻贴通过防火墙。自动发现使用 UDP 42836，传输使用 TCP 42836。跨子网时可手动添加 IP。", out body);
            Actions(dlg, body, "知道了");
            dlg.ShowDialog();
        }
    }
}
