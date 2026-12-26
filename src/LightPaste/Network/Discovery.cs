using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Diagnostics;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text;

namespace LightPaste
{
    internal sealed class Discovery : IDisposable
    {
        static readonly byte[] Query = Encoding.ASCII.GetBytes("LightPaste/1 ?");
        static readonly byte[] Answer = Encoding.ASCII.GetBytes("LightPaste/1 !");
        UdpClient udp;
        volatile bool stopped;
        public Action<string> Found;
        public static bool Valid(string ip)
        {
            IPAddress a;
            if (!IPAddress.TryParse(ip, out a) || a.AddressFamily != AddressFamily.InterNetwork || a.ToString() != ip)
                return false;
            var b = a.GetAddressBytes();
            return b[0] > 0 && b[0] < 224 && b[0] != 127 && b[0] != 169;
        }

        public static bool IsMesh(string ip)
        {
            int n;
            return ip.StartsWith("100.") && int.TryParse(ip.Split('.')[1], out n) && n >= 64 && n <= 127;
        }

        public static Dictionary<string, IPAddress> Addresses()
        {
            var result = new Dictionary<string, IPAddress>();
            try
            {
                foreach (var a in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback).OrderBy(x => x.Name.StartsWith("vEthernet") ? 2 : x.GetIPProperties().GatewayAddresses.Count == 0 ? 1 : 0))
                {
                    foreach (var u in a.GetIPProperties().UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork || !Valid(u.Address.ToString()))
                            continue;
                        var bytes = u.Address.GetAddressBytes();
                        var mask = u.IPv4Mask.GetAddressBytes();
                        if (mask[3] >= 254 || IsMesh(u.Address.ToString()))
                        {
                            result[u.Address.ToString()] = null;
                            continue;
                        }

                        for (int i = 0; i < 4; i++)
                            bytes[i] |= (byte)~mask[i];
                        result[u.Address.ToString()] = new IPAddress(bytes);
                    }
                }
            }
            catch (NetworkInformationException)
            {
            }

            return result;
        }

        public void Start()
        {
            udp = new UdpClient(Transport.Port, AddressFamily.InterNetwork);
            udp.EnableBroadcast = true;
            Task.Run((Func<Task>)Listen);
        }

        public void Broadcast()
        {
            if (udp == null)
                return;
            foreach (var addr in Addresses().Values.Where(x => x != null).Distinct())
            {
                try
                {
                    udp.Send(Query, Query.Length, new IPEndPoint(addr, Transport.Port));
                }
                catch
                {
                }
            }
        }

        async Task Listen()
        {
            while (!stopped)
                try
                {
                    var packet = await udp.ReceiveAsync().ConfigureAwait(false);
                    var ep = packet.RemoteEndPoint;
                    if (ep.Port != Transport.Port || !Valid(ep.Address.ToString()))
                        continue;
                    bool request = packet.Buffer.SequenceEqual(Query);
                    if (!request && !packet.Buffer.SequenceEqual(Answer))
                        continue;
                    if (request)
                        udp.Send(Answer, Answer.Length, ep);
                    Found(ep.Address.ToString());
                }
                catch
                {
                    if (!stopped)
                        System.Threading.Thread.Sleep(300);
                }
        }

        public void Dispose()
        {
            stopped = true;
            if (udp != null)
                udp.Close();
        }

        public sealed class MeshData
        {
            public string BackendState { get; set; }
            public Dictionary<string, MeshPeer> Peer { get; set; }
        }

        public sealed class MeshPeer
        {
            public string HostName { get; set; }
            public string[] TailscaleIPs { get; set; }
            public bool Online { get; set; }
        }

        public static List<Peer> MeshPeers()
        {
            var list = new List<Peer>();
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe");
            if (!File.Exists(path))
                return list;
            try
            {
                using (var proc = Process.Start(new ProcessStartInfo(path, "status --json") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 }))
                {
                    var data = proc.StandardOutput.ReadToEndAsync();
                    if (!proc.WaitForExit(4500))
                    {
                        proc.Kill();
                        return list;
                    }

                    if (proc.ExitCode != 0 || !data.Wait(1500))
                        return list;
                    var state = new JavaScriptSerializer
                    {
                        MaxJsonLength = 8388608
                    }.Deserialize<MeshData>(data.Result);
                    if (state == null || state.BackendState != "Running" || state.Peer == null)
                        return list;
                    foreach (var peer in state.Peer.Values.OrderByDescending(x => x.Online))
                    {
                        var ip = (peer.TailscaleIPs ?? new string[0]).FirstOrDefault(Valid);
                        if (ip != null)
                            list.Add(new Peer(ip, Identity.Clean(peer.HostName ?? ip)) { Mesh = true });
                        if (list.Count >= 128)
                            break;
                    }
                }
            }
            catch
            {
            }

            return list;
        }
    }
}
