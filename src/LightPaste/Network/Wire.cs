using System;
using System.IO;
using System.Net.Sockets;
using System.Net.Security;
using System.Text;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace LightPaste
{
    internal sealed class Wire : IDisposable
    {
        public readonly BinaryReader R;
        public readonly BinaryWriter W;
        readonly SslStream ssl;
        public readonly string RemoteId;
        public Wire(TcpClient client, Identity me, bool server, string expected)
        {
            client.NoDelay = true;
            client.ReceiveTimeout = client.SendTimeout = 4500;
            // Discovery may read an unverified peer's name. Payloads require a pinned
            // certificate plus mutual approval on the same authenticated TLS channel.
            ssl = new SslStream(client.GetStream(), false, (s, cert, chain, errors) => cert != null && (string.IsNullOrEmpty(expected) || Identity.Fingerprint(cert) == expected), (s, host, local, remote, issuers) => me.Cert);
            try
            {
                if (server)
                    ssl.AuthenticateAsServer(me.Cert, true, SslProtocols.Tls12, false);
                else
                    ssl.AuthenticateAsClient("LightPaste", new X509CertificateCollection { me.Cert }, SslProtocols.Tls12, false);
                if (!ssl.IsMutuallyAuthenticated || !ssl.IsEncrypted)
                    throw new AuthenticationException();
                RemoteId = Identity.Fingerprint(ssl.RemoteCertificate);
                if (RemoteId == me.Id || (!string.IsNullOrEmpty(expected) && RemoteId != expected))
                    throw new AuthenticationException();
                R = new BinaryReader(ssl, Encoding.UTF8, true);
                W = new BinaryWriter(ssl, Encoding.UTF8, true);
            }
            catch
            {
                ssl.Dispose();
                throw;
            }
        }

        public void Timeout(int ms)
        {
            ssl.ReadTimeout = ssl.WriteTimeout = ms;
        }

        public void Dispose()
        {
            ssl.Dispose();
        }

        public static void Put(BinaryWriter w, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            w.Write((ushort)bytes.Length);
            w.Write(bytes);
        }

        public static string Get(BinaryReader r, int max = 200)
        {
            int len = r.ReadUInt16();
            if (len > max)
                throw new InvalidDataException();
            var bytes = r.ReadBytes(len);
            if (bytes.Length != len)
                throw new EndOfStreamException();
            return new UTF8Encoding(false, true).GetString(bytes);
        }
    }
}
