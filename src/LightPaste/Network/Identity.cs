using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Collections.Generic;

namespace LightPaste
{
    // Only the device identity, peer directory and trust decisions survive a restart.
    internal sealed class Identity : IDisposable
    {
        readonly string folder;
        readonly HashSet<string> trusted = new HashSet<string>();
        public readonly X509Certificate2 Cert;
        public readonly string Id, Name;
        public Identity(string folder, string name)
        {
            this.folder = folder;
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "identity.bin");
            if (!File.Exists(path))
            {
                using (RSA key = RSA.Create())
                {
                    key.KeySize = 2048;
                    var req = new CertificateRequest("CN=LightPaste", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    using (var c = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(15)))
                    {
                        var bytes = ProtectedData.Protect(c.Export(X509ContentType.Pfx), null, DataProtectionScope.CurrentUser);
                        File.WriteAllBytes(path, bytes);
                    }
                }
            }

            Cert = new X509Certificate2(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser), (string)null, X509KeyStorageFlags.UserKeySet);
            Id = Fingerprint(Cert);
            Name = Clean(name);
            path = Path.Combine(folder, "paired.txt");
            if (File.Exists(path))
                foreach (var id in File.ReadAllLines(path))
                    if (id.Length == 64)
                        trusted.Add(id);
        }

        public static string Clean(string s)
        {
            var n = new string (s.Where(c => char.IsLetterOrDigit(c) || " -_.".Contains(c)).Take(48).ToArray()).Trim();
            return n.Length == 0 ? "Windows" : n;
        }

        public static string Fingerprint(X509Certificate c)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(c.GetRawCertData())).Replace("-", "");
        }

        public string Code(string other)
        {
            string pair = string.CompareOrdinal(Id, other) < 0 ? Id + other : other + Id;
            using (var sha = SHA256.Create())
            {
                var s = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(pair))).Replace("-", "");
                return s.Substring(0, 4) + "  " + s.Substring(4, 4) + "  " + s.Substring(8, 4);
            }
        }

        public bool Knows(string id)
        {
            lock (trusted)
                return trusted.Contains(id);
        }

        public void Remember(string id, bool value)
        {
            lock (trusted)
            {
                if (value)
                    trusted.Add(id);
                else
                    trusted.Remove(id);
                File.WriteAllLines(Path.Combine(folder, "paired.txt"), trusted);
            }
        }

        public void Dispose()
        {
            Cert.Dispose();
        }
    }
}
