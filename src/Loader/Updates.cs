using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace WinterTogether.Setup
{
    // Every release descriptor binds an exact version and hash. The package name
    // comes from the parsed version, never an executable path supplied by a server.
    internal sealed class Updates
    {
        internal readonly string Root;
        internal Updates(string root) { Root = root; }

        internal static Version Verify(string text, out string hash)
        {
            string[] lines = text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            if (lines.Length != 4 || lines[0] != "WT1" || !Regex.IsMatch(lines[1], @"^[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$")
                || !Regex.IsMatch(lines[2], "^[0-9a-f]{64}$")) throw new InvalidDataException("Malformed update descriptor.");
            byte[] signature;
            try { signature = Convert.FromBase64String(lines[3]); }
            catch (FormatException e) { throw new InvalidDataException("Malformed update signature.", e); }
            byte[] signed = Encoding.ASCII.GetBytes("WT1\n" + lines[1] + "\n" + lines[2] + "\n");
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(Encoding.UTF8.GetString(Install.Resource("public-key")));
                if (signature.Length != rsa.KeySize / 8 || !rsa.VerifyData(signed, "SHA256", signature))
                    throw new InvalidDataException("Update signature verification failed.");
            }
            hash = lines[2];
            return new Version(lines[1] + ".0");
        }

        private static byte[] Read(string feed, string name, int limit)
        {
            if (feed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return Install.Fetch(feed.TrimEnd('/') + "/" + name, limit);
            if (!Regex.IsMatch(feed, @"^[A-Za-z]:[\\/]")) throw new InvalidDataException("Expected a local drive path or HTTPS feed.");
            string path = Path.Combine(feed, name);
            if (new FileInfo(path).Length > limit) throw new InvalidDataException("Oversized release.");
            return File.ReadAllBytes(path);
        }

        internal string Check(string feed)
        {
            byte[] descriptor = Read(feed, "latest.txt", 4096);
            string hash;
            Version version = Verify(Encoding.ASCII.GetString(descriptor), out hash);
            if (version <= Install.Version) return null;
            string name = "WinterTogether-" + version.ToString(3) + ".exe";
            string path = Path.Combine(Root, name);
            byte[] package = File.Exists(path) ? File.ReadAllBytes(path) : null;
            if (package == null || Install.Hash(package) != hash)
            {
                // The latest release can change between the two downloads.
                // Pin the second request to the version in the signed descriptor.
                const string latest = "/releases/latest/download";
                string source = feed.TrimEnd('/');
                if (source.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) &&
                    source.EndsWith(latest, StringComparison.OrdinalIgnoreCase))
                    source = source.Substring(0, source.Length - latest.Length) + "/releases/download/v" + version.ToString(3);
                package = Read(source, name, 16 * 1024 * 1024);
                if (Install.Hash(package) != hash) throw new InvalidDataException("Update package hash mismatch.");
                Install.Atomic(path, package);
            }
            Install.Atomic(Path.Combine(Root, "latest.txt"), descriptor);
            return path;
        }

        internal static string SelectFeed(string configured, string embedded)
        {
            // Prior development installers saved an absolute path to dist\updates.
            // Migrate that automatic default without losing an explicit HTTPS override.
            if (string.IsNullOrEmpty(configured) || (!string.IsNullOrEmpty(embedded) &&
                Regex.IsMatch(configured, @"^[A-Za-z]:[\\/].*[\\/]dist[\\/]updates[\\/]?$", RegexOptions.IgnoreCase)))
                return embedded;
            return configured;
        }

        internal string Next()
        {
            string local = Path.Combine(Root, "latest.txt");
            if (File.Exists(local))
            {
                try
                {
                    string known = Check(Root);
                    if (known != null) return known;
                }
                catch (Exception e)
                {
                    // A missing or damaged cached update must not permanently block a valid release.
                    if (!(e is IOException || e is InvalidDataException || e is FormatException || e is CryptographicException)) throw;
                }
            }
            string config = Path.Combine(Root, "feed.txt");
            string embedded = Encoding.UTF8.GetString(Install.Resource("feed")).Trim();
            string configured = File.Exists(config) ? File.ReadAllText(config).Trim() : "";
            string feed = SelectFeed(configured, embedded);
            if (configured.Length > 0 && configured != feed)
                Install.Atomic(config, Encoding.UTF8.GetBytes(feed));
            if (string.IsNullOrEmpty(feed))
            {
                // A local build can keep receiving newly published, signed builds
                // from its original distribution folder, even without a web host.
                string sibling = Path.Combine(Path.GetDirectoryName(Install.Self), "updates");
                if (!File.Exists(Path.Combine(sibling, "latest.txt"))) return null;
                feed = sibling;
                File.WriteAllText(config, feed);
            }
            return Check(feed);
        }
    }
}
