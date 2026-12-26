using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Shapes;

namespace LightPaste
{
    internal partial class Desktop
    {
        bool checking, configuring;
        async void CheckFirewall()
        {
            if (checking || !connected || closed)
                return;
            checking = true;
            bool block = await Task.Run(() => Firewall.Check());
            checking = false;
            if (closed)
                return;
            Show("FirewallStatus", block);
            Txt("State").Text = block ? "本机接收受限" : "本机在线";
            Get<Ellipse>("LocalDot").Fill = ColorOf(block ? "#F0A03A" : "#18BA88");
        }

        async void Allow()
        {
            if (configuring)
                return;
            ConfirmFirewallChange();
            if (!configuring)
                return;
            try
            {
                var start = new ProcessStartInfo(Firewall.Program, "--configure-inbound")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                using (var proc = Process.Start(start))
                {
                    await Task.Run(() => proc.WaitForExit());
                    if (proc.ExitCode == 0)
                    {
                        Toast("已更新轻贴的入站规则");
                        Refresh();
                    }
                    else
                        MessageBox.Show(Win, "未能完成配置。请在 Windows 防火墙的入站规则中检查轻贴的 TCP 和 UDP 42836 权限。", "轻贴");
                }
            }
            catch (Win32Exception)
            {
                Toast("未获得管理员授权");
            }
            catch
            {
                Toast("请在 Windows 防火墙中检查轻贴的入站规则");
            }
            finally
            {
                configuring = false;
                CheckFirewall();
            }
        }

        void ConfirmFirewallChange()
        {
            System.Windows.Controls.StackPanel body;
            var dlg = Dialog("允许轻贴接收连接？", "Windows 正在拦截轻贴的入站连接，其他设备可能找不到本机。\n\n" +
                "继续将请求管理员授权，把 Windows 为此程序生成的阻止规则改为允许，仅限 TCP 和 UDP 42836、本地子网及 Tailscale 使用的 100.64.0.0/10 地址段。\n\n" +
                "规则会在原有的专用和公用网络配置下生效，包括以后加入的网络。请确认你信任这些网络。也可在 Windows 防火墙中手动设置更小的范围。", out body);
            Actions(dlg, body, "请求授权", "取消");
            configuring = dlg.ShowDialog() == true;
        }
    }
}
