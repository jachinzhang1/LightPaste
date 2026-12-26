using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Shapes;

namespace LightPaste
{
    internal partial class Desktop
    {
        readonly Discovery discovery = new Discovery();
        readonly DispatcherTimer poll = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(6)
        };
        readonly Dictionary<string, Peer> peers = new Dictionary<string, Peer>();
        readonly Dictionary<string, DateTime> last = new Dictionary<string, DateTime>();
        readonly SemaphoreSlim throttle = new SemaphoreSlim(5);
        readonly HashSet<string> busy = new HashSet<string>();
        Dictionary<string, System.Net.IPAddress> local = new Dictionary<string, System.Net.IPAddress>();
        int tick;
        bool loading, prompting;
        string requested, chosenId;
        string PeerPath
        {
            get
            {
                return System.IO.Path.Combine(folder, "devices.tsv");
            }
        }

        void LoadPeers()
        {
            try
            {
                if (!File.Exists(PeerPath))
                    return;
                foreach (var line in File.ReadLines(PeerPath).Take(256))
                {
                    var f = line.Split('\t');
                    if (f.Length == 4 && Discovery.Valid(f[0]))
                        peers[f[0]] = new Peer(f[0], Identity.Clean(f[1]), f[2])
                        {
                            Manual = f[3] == "1"
                        };
                }
            }
            catch
            {
                Toast("无法读取上次的设备列表");
            }
        }

        void SavePeers()
        {
            try
            {
                File.WriteAllLines(PeerPath, peers.Values.Where(p => p.Manual || !string.IsNullOrEmpty(p.Id)).Select(p => string.Join("\t", p.IP, p.Name, p.Id, p.Manual ? "1" : "0")));
            }
            catch
            {
                Toast("无法保存设备列表");
            }
        }

        void Tick()
        {
            if (++tick == 1)
                CheckFirewall();
            if (tick % 5 == 0)
            {
                Refresh();
                return;
            }

            BroadcastAsync();
            foreach (var p in peers.Values.ToArray())
                if (p.Online || p.Manual || !p.Mesh || tick % 2 == 0)
                    Probe(p.IP);
        }

        void BroadcastAsync()
        {
            Task.Run(() => discovery.Broadcast());
        }

        async void Refresh()
        {
            if (loading || closed)
                return;
            loading = true;
            CheckFirewall();
            local = Discovery.Addresses();
            DrawLocal();
            foreach (var addr in local.Keys)
                peers.Remove(addr);
            BroadcastAsync();
            foreach (var p in peers.Values.ToArray())
                Probe(p.IP);
            DrawPeers();
            var mesh = await Task.Run(() => Discovery.MeshPeers());
            loading = false;
            if (closed)
                return;
            foreach (var p in mesh)
            {
                if (local.ContainsKey(p.IP))
                    continue;
                if (!peers.ContainsKey(p.IP))
                {
                    peers[p.IP] = p;
                    Probe(p.IP);
                }
                else
                    peers[p.IP].Mesh = true;
            }

            DrawPeers();
        }

        void ProbeAddress(string ip)
        {
            if (closed || local.ContainsKey(ip) || !Discovery.Valid(ip))
                return;
            DateTime when;
            if (last.TryGetValue(ip, out when) && (DateTime.UtcNow - when).TotalSeconds < 4)
                return;
            Probe(ip);
        }

        void Observe(Peer p)
        {
            if (closed || !Discovery.Valid(p.IP))
                return;
            Peer existing;
            if (!peers.TryGetValue(p.IP, out existing) || !existing.Online)
                ProbeAddress(p.IP);
        }

        async void Probe(string ip)
        {
            if (closed || local.ContainsKey(ip) || busy.Count > 255 || !busy.Add(ip))
                return;
            last[ip] = DateTime.UtcNow;
            await throttle.WaitAsync();
            Peer result = null;
            try
            {
                if (!closed)
                    result = await Task.Run(() => transport.Contact(new Peer(ip, ip)));
            }
            catch
            {
            }
            finally
            {
                busy.Remove(ip);
                throttle.Release();
            }

            if (closed)
                return;
            Peer p;
            peers.TryGetValue(ip, out p);
            if (result != null)
            {
                if (p == null)
                {
                    if (peers.Count >= 256)
                        return;
                    p = new Peer(ip, result.Name);
                    peers[ip] = p;
                }

                bool change = p.Id != result.Id || p.Name != result.Name;
                bool redraw = change || !p.Online;
                if (target == p && p.Id != result.Id)
                    target = null;
                p.Online = true;
                p.Name = result.Name;
                p.Id = result.Id;
                if (ip == requested)
                {
                    requested = null;
                    chosenId = p.Id;
                    redraw = true;
                    Toast("已连接 " + p.Name);
                }

                if (change)
                    SavePeers();
                if (redraw)
                    DrawPeers();
            }
            else if (p != null)
            {
                if (ip == requested)
                {
                    requested = null;
                    Toast("暂未连通，已保留地址并会自动重试");
                }

                if (p.Online)
                {
                    p.Online = false;
                    DrawPeers();
                }
            }
        }

        void DrawLocal()
        {
            var panel = Get<StackPanel>("IPs");
            panel.Children.Clear();
            var addrs = new[]
            {
                local.Keys.FirstOrDefault(x => local[x] != null),
                local.Keys.FirstOrDefault(Discovery.IsMesh)
            };
            foreach (var addr in addrs.Where(x => x != null))
            {
                var ip = addr;
                var row = new DockPanel
                {
                    Height = 23
                };
                var copy = new Button
                {
                    Padding = new Thickness(6, 4, 6, 4),
                    Content = Icon("\uE8C8", 12, "#7584A0"),
                    ToolTip = "复制 " + ip
                };
                copy.Click += (s, e) =>
                {
                    try
                    {
                        ClipboardBridge.Publish(Handle, Parcel.FromText(ip));
                        Toast("已复制 " + ip);
                    }
                    catch
                    {
                        Toast("剪贴板正忙");
                    }
                };
                DockPanel.SetDock(copy, Dock.Right);
                row.Children.Add(copy);
                row.Children.Add(Label((Discovery.IsMesh(ip) ? "Tailscale  " : "局域网   ") + ip, 12, "#687893"));
                panel.Children.Add(row);
            }

            if (panel.Children.Count == 0)
                panel.Children.Add(Label("未找到网络地址", 12, "#8791A5"));
        }

        void DrawPeers()
        {
            var list = peers.Values.OrderByDescending(p => p.Online).ThenBy(p => Discovery.IsMesh(p.IP)).ThenBy(p => p.Name).GroupBy(p => string.IsNullOrEmpty(p.Id) ? p.IP : p.Id).Select(g => g.First()).ToList();
            var devices = Get<StackPanel>("Devices");
            devices.Children.Clear();
            int count = list.Count(p => p.Online);
            Txt("Count").Text = count + " 在线";
            // Never silently switch an existing selection to a different recipient.
            if (chosenId == null && count == 1 && outgoing == null)
                chosenId = list.First(p => p.Online).Id;
            target = list.FirstOrDefault(p => p.Online && p.Id == chosenId);
            Show("NoDevice", list.Count == 0);
            foreach (var p in list)
            {
                bool active = p == target;
                var grid = new Grid
                {
                    Height = 49
                };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
                var circle = new Border
                {
                    Background = ColorOf(active ? "#DDE2FF" : "#F1F4F9"),
                    Width = 35,
                    Height = 35,
                    CornerRadius = new CornerRadius(11),
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                circle.Child = Icon("\uE7F4", 18, p.Online ? "#5863E4" : "#8492AB");
                grid.Children.Add(circle);
                var labels = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center
                };
                var name = Label(p.Name, 13, p.Online ? "#222E50" : "#64708A");
                name.FontWeight = FontWeights.SemiBold;
                labels.Children.Add(name);
                var address = Label(p.IP, 11.5, "#78849A");
                address.Margin = new Thickness(0, 3, 0, 0);
                labels.Children.Add(address);
                Grid.SetColumn(labels, 1);
                grid.Children.Add(labels);
                var state = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                state.Children.Add(new Ellipse { Fill = ColorOf(p.Online ? "#1BBC89" : "#BCC5D4"), Width = 7, Height = 7 });
                var hint = Label(p.Online ? "在线" : "离线", 10.5, p.Online ? "#13916F" : "#8591A5");
                hint.Margin = new Thickness(0, 5, 0, 0);
                state.Children.Add(hint);
                Grid.SetColumn(state, 2);
                grid.Children.Add(state);
                var button = new Button
                {
                    Content = grid,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(0, 0, 0, 5),
                    Padding = new Thickness(9, 6, 10, 6),
                    Background = active ? ColorOf("#EEF0FF") : Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    BorderBrush = active ? ColorOf("#D3D8FF") : Brushes.Transparent,
                    ToolTip = p.Name + "  ·  " + (Discovery.IsMesh(p.IP) ? "Tailscale" : "局域网") + "  ·  " + p.IP + (me.Knows(p.Id) ? "  ·  已配对" : "") + "\n右键管理设备"
                };
                button.Click += (s, e) =>
                {
                    if (!p.Online)
                    {
                        Probe(ip: p.IP);
                        Toast("正在重试，请确认对方已打开轻贴");
                        return;
                    }

                    chosenId = p.Id;
                    DrawPeers();
                };
                var menu = new ContextMenu();
                var retry = new MenuItem
                {
                    Header = "重新检测"
                };
                retry.Click += (s, e) => Probe(p.IP);
                menu.Items.Add(retry);
                if (me.Knows(p.Id))
                {
                    var unpair = new MenuItem
                    {
                        Header = "解除配对"
                    };
                    unpair.Click += (s, e) =>
                    {
                        try
                        {
                            me.Remember(p.Id, false);
                            DrawPeers();
                            Toast("已解除配对");
                        }
                        catch
                        {
                            Toast("无法保存设置");
                        }
                    };
                    menu.Items.Add(unpair);
                }

                var remove = new MenuItem
                {
                    Header = "移除记录"
                };
                remove.Click += (s, e) =>
                {
                    if (chosenId == p.Id)
                        chosenId = null;
                    if (!string.IsNullOrEmpty(p.Id) && me.Knows(p.Id))
                        try
                        {
                            me.Remember(p.Id, false);
                        }
                        catch
                        {
                            Toast("无法保存设置");
                        }

                    foreach (var old in peers.Values.Where(q => q == p || (!string.IsNullOrEmpty(p.Id) && p.Id == q.Id)).ToArray())
                        peers.Remove(old.IP);
                    SavePeers();
                    DrawPeers();
                    Toast("已移除记录，自动发现的设备可能再次出现");
                };
                menu.Items.Add(remove);
                button.ContextMenu = menu;
                devices.Children.Add(button);
            }

            UpdateButtons();
        }
    }
}
