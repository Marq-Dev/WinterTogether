using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using WinterTogether.Setup;

internal static class LoaderTests
{
    private static int checks;
    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
        checks++;
    }
    private static void Invalid(Action action, string name)
    {
        try { action(); }
        catch (InvalidDataException) { checks++; return; }
        throw new Exception("Unexpected success: " + name);
    }
    private static void Main(string[] args)
    {
        string stage = Path.Combine(Path.GetTempPath(), "WT-test-" + Guid.NewGuid().ToString("N"));
        string feed = Path.Combine(stage, "feed");
        string root = Path.Combine(stage, "root");
        Directory.CreateDirectory(feed);
        Directory.CreateDirectory(root);
        try
        {
            string desc = File.ReadAllText(Path.Combine(args[0], "latest.txt"));
            string hash;
            Version v = Updates.Verify(desc, out hash);
            string name = "WinterTogether-" + v.ToString(3) + ".exe";
            Assert(hash == Install.Hash(File.ReadAllBytes(Path.Combine(args[0], name))), "release hash");
            Assert(Updates.Verify(desc.Replace("\n", "\r\n"), out hash) == v, "Windows line endings");
            Invalid(() => Updates.Verify(desc + "extra", out hash), "extra data");
            Invalid(() => Updates.Verify(desc.Replace(hash, new string('0', 64)), out hash), "altered digest");
            Invalid(() => Updates.Verify(desc.Substring(0, desc.LastIndexOf('\n', desc.Length - 2)) + "\n?", out hash), "broken base64");
            Invalid(() => Updates.Verify(desc.Substring(0, desc.LastIndexOf('\n', desc.Length - 2)) + "\nAAAA", out hash), "truncated signature");
            Invalid(() => Updates.Verify(desc.Replace(v.ToString(3), "7.8.9"), out hash), "unsigned version");
            File.WriteAllText(Path.Combine(feed, "latest.txt"), desc);
            string package = Path.Combine(feed, name);
            File.WriteAllText(package, "corrupt");
            var updates = new Updates(root);
            Invalid(() => updates.Check("http://example.invalid"), "HTTP blocked");
            Invalid(() => updates.Check(@"\\example.invalid\update"), "network share blocked");
            const string github = "https://github.com/Marq-Dev/WinterTogether/releases/latest/download";
            Assert(Updates.SelectFeed("", github) == github, "default public feed");
            Assert(Updates.SelectFeed(@"D:\Old\dist\updates", github) == github, "development feed migration");
            Assert(Updates.SelectFeed(feed, github) == feed, "preserve custom feed");
            Invalid(() => updates.Check(feed), "altered binary");
            Assert(!File.Exists(Path.Combine(root, name)), "no activation of bad payload");
            File.Copy(Path.Combine(args[0], name), package, true);
            var path = updates.Check(feed);
            Assert(path == Path.Combine(root, name) && File.Exists(path), "accepted newer release");
            Assert(updates.Check(root) == path, "verified cached update");
            File.WriteAllText(Path.Combine(root, "feed.txt"), feed);
            File.WriteAllText(path, "corrupt cache");
            Assert(updates.Next() == path && Install.Hash(File.ReadAllBytes(path)) == hash, "repair bad cache");
            File.WriteAllText(Path.Combine(root, "latest.txt"), "broken");
            Assert(updates.Next() == path && File.ReadAllText(Path.Combine(root, "latest.txt")) == desc, "repair bad descriptor");
            File.WriteAllText(Path.Combine(feed, "latest.txt"), new string('x', 4097));
            Invalid(() => updates.Check(feed), "oversize update manifest");
            Assert(updates.Next() == path, "offline verified cache");
            using (var stream = new MemoryStream())
            {
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true)) archive.CreateEntry("../escape.dll");
                Invalid(() => Install.Unpack(stream.ToArray(), root), "unsafe ZIP");
                Assert(!File.Exists(Path.Combine(stage, "escape.dll")), "ZIP cannot escape staging");
            }
            if (args[1] == "Portable")
            {
                Console.WriteLine("Loader passed {0} portable checks.", checks);
                return;
            }
            var setup = new Install(root, (n, s) => {});
            string source = Install.Locate();
            Assert(Install.ValidGame(source), "Steam detection");
            setup.Detect(source);
            Assert(setup.Game.StartsWith(root + "\\") && !setup.Game.StartsWith(source), "private copy");
            Assert(setup.LaunchInfo().EnvironmentVariables["LOCALAPPDATA"] == root, "launcher isolation");
            Console.WriteLine("Loader passed {0} checks. Detected Steam {1} ({2}).", checks, setup.Patch, setup.Build);
        }
        finally { Directory.Delete(stage, true); }
    }
}
