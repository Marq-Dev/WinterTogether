using System;
using System.IO;
using System.Net;
using System.Text;
using WinterTogether.Setup;

// Use the production signature and download logic with a checked-in public key.
// Neither public download is executed by this test.
internal static class ReleaseTests
{
    private static int Main(string[] args)
    {
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string source = args[0];
            bool web = source.StartsWith("https://", StringComparison.Ordinal);
            byte[] manifest = web ? Install.Fetch(source + "/latest.txt", 4096)
                : File.ReadAllBytes(Path.Combine(source, "updates", "latest.txt"));
            string hash;
            var version = Updates.Verify(Encoding.ASCII.GetString(manifest), out hash).ToString(3);
            if (args.Length > 1 && args[1] != "" && args[1] != "v" + version)
                throw new InvalidDataException("Tag does not match the signed version.");
            foreach (string name in new[] { "WinterTogether.exe", "WinterTogether-" + version + ".exe" })
            {
                byte[] bytes = web ? Install.Fetch(source + "/" + name, 16 * 1024 * 1024)
                    : File.ReadAllBytes(Path.Combine(source, name.Contains("-") ? "updates" : "", name));
                if (Install.Hash(bytes) != hash) throw new InvalidDataException("Incorrect hash for " + name);
            }
            if (web)
            {
                // Use the actual updater too. With the public latest URL its
                // second request must resolve via the versioned release tag.
                string folder = Path.Combine(Path.GetTempPath(), "WinterTogether-verify-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                try
                {
                    var updater = new Updates(folder);
                    string path = updater.Check(source);
                    if (path != Path.Combine(folder, "WinterTogether-" + version + ".exe") ||
                        Install.Hash(File.ReadAllBytes(path)) != hash || updater.Check(folder) != path)
                        throw new InvalidDataException("The production updater could not stage the signed package.");
                }
                finally { Directory.Delete(folder, true); }
            }
            Console.WriteLine("Verified Winter Together {0}, installer and update SHA-256 {1}", version, hash);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}
