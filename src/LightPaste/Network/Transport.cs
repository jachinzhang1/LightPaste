using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace LightPaste
{
    internal sealed class Transport : IDisposable
    {
        public const int Port = 42836;
        const int Magic = 0x31504C51;
        readonly Identity me;
        readonly TcpListener listener;
        readonly int port;
        volatile bool stopped;
        int slots, receiving;
        public Func<Peer, string, bool, bool> Confirm;
        public Action<Peer, Parcel> Incoming;
        public Action<Peer> Seen;
        public Transport(Identity identity, int port = Port, IPAddress bind = null)
        {
            this.port = port;
            me = identity;
            listener = new TcpListener(bind ?? IPAddress.Any, port);
            listener.Server.ExclusiveAddressUse = true;
        }

        public void Start()
        {
            listener.Start(24);
            Task.Run((Func<Task>)AcceptLoop);
        }

        async Task AcceptLoop()
        {
            while (!stopped)
                try
                {
                    TcpClient c = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    if (Interlocked.Increment(ref slots) > 12)
                    {
                        Interlocked.Decrement(ref slots);
                        c.Close();
                        continue;
                    }

                    Handle(c);
                }
                catch
                {
                    if (!stopped)
                        Thread.Sleep(300);
                }
        }

        void Handle(TcpClient c)
        {
            Task.Run(() =>
            {
                try
                {
                    using (c)
                    using (var link = new Wire(c, me, true, null))
                    {
                        var r = link.R;
                        var w = link.W;
                        if (r.ReadInt32() != Magic)
                            return;
                        var op = r.ReadByte();
                        var p = new Peer(((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(), Identity.Clean(Wire.Get(r)), link.RemoteId);
                        w.Write(Magic);
                        Wire.Put(w, me.Name);
                        w.Flush();
                        if (Seen != null)
                            Seen(p);
                        if (op != 1)
                            return;
                        if (Interlocked.CompareExchange(ref receiving, 1, 0) != 0)
                        {
                            w.Write((byte)3);
                            return;
                        }

                        try
                        {
                            bool local = me.Knows(p.Id);
                            w.Write((byte)(local ? 1 : 0));
                            w.Flush();
                            link.Timeout(95000);
                            bool pair = r.ReadBoolean() || !local;
                            if (pair)
                            {
                                bool accepted = Confirm != null && Confirm(p, me.Code(p.Id), false);
                                w.Write(accepted);
                                w.Flush();
                                if (!accepted || !r.ReadBoolean())
                                    return;
                                me.Remember(p.Id, true);
                            }

                            if (!me.Knows(p.Id))
                                return;
                            w.Write((byte)2);
                            w.Flush();
                            link.Timeout(30000);
                            var item = Parcel.Read(r);
                            if (!me.Knows(p.Id))
                                return;
                            Incoming(p, item);
                            w.Write((byte)4);
                            w.Flush();
                        }
                        finally
                        {
                            Interlocked.Exchange(ref receiving, 0);
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex.GetType().Name);
                }
                finally
                {
                    Interlocked.Decrement(ref slots);
                }
            });
        }

        public Peer Contact(Peer dest, Parcel item = null, Action<int> progress = null)
        {
            using (var c = new TcpClient(AddressFamily.InterNetwork))
            {
                var result = c.BeginConnect(IPAddress.Parse(dest.IP), port, null, null);
                using (var done = result.AsyncWaitHandle)
                {
                    if (!done.WaitOne(item == null ? 1500 : 4500))
                        throw new TimeoutException();
                    c.EndConnect(result);
                }

                using (var link = new Wire(c, me, false, item == null ? null : dest.Id))
                {
                    var r = link.R;
                    var w = link.W;
                    w.Write(Magic);
                    w.Write((byte)(item == null ? 0 : 1));
                    Wire.Put(w, me.Name);
                    w.Flush();
                    if (r.ReadInt32() != Magic)
                        throw new InvalidDataException();
                    var p = new Peer(dest.IP, Identity.Clean(Wire.Get(r)), link.RemoteId)
                    {
                        Online = true
                    };
                    if (item == null)
                        return p;
                    int status = r.ReadByte();
                    if (status == 3)
                        throw new Notice("对方正在接收其他内容，请稍后再试");
                    if (status > 1)
                        throw new InvalidDataException();
                    bool pair = status == 0 || !me.Knows(p.Id);
                    link.Timeout(95000);
                    w.Write(pair);
                    w.Flush();
                    if (pair)
                    {
                        bool accepted = Confirm != null && Confirm(p, me.Code(p.Id), true);
                        if (!accepted)
                        {
                            w.Write(false);
                            w.Flush();
                            throw new Notice("已取消配对，未发送内容");
                        }

                        if (!r.ReadBoolean())
                            throw new Notice("对方未同意配对");
                        w.Write(true);
                        w.Flush();
                    }

                    if (r.ReadByte() != 2)
                        throw new IOException();
                    if (pair)
                        me.Remember(p.Id, true);
                    if (!me.Knows(p.Id))
                        throw new Notice("配对已解除");
                    link.Timeout(30000);
                    item.Write(w, progress);
                    w.Flush();
                    if (r.ReadByte() != 4)
                        throw new IOException();
                    return p;
                }
            }
        }

        public void Dispose()
        {
            stopped = true;
            listener.Stop();
        }
    }
}
