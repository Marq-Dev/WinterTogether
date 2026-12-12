using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinterTogether.Setup
{
    internal sealed class Install
    {
        internal readonly string Root, Home;
        internal readonly Action<int, string> Progress;
        internal string Game, Build, Patch;
        internal const string TargetBuild = "27330002";
        internal static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;
        internal static readonly string Self = Assembly.GetExecutingAssembly().Location;
        internal static readonly string ReleaseName = "WinterTogether-" + Version.ToString(3) + ".exe";

        internal Install(string root, Action<int, string> progress)
        {
            Root = Path.GetFullPath(root);
            Home = Path.Combine(Root, "MWCoop");
            Progress = progress;
        }

        internal static byte[] Resource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var data = new MemoryStream())
            {
                if (stream == null) throw new InvalidOperationException("Missing resource " + name);
                stream.CopyTo(data);
                return data.ToArray();
            }
        }

        internal static string Hash(byte[] bytes)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        internal static byte[] Fetch(string url, int limit)
        {
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Only HTTPS downloads are supported.");
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "WinterTogether/" + Version.ToString(3);
            request.Timeout = 15000; request.ReadWriteTimeout = 30000;
            using (var response = request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                if (response.ResponseUri.Scheme != "https") throw new InvalidDataException("Insecure redirect.");
                byte[] buffer = new byte[65536];
                int n;
                while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (ms.Length + n > limit) throw new InvalidDataException("Download exceeds the size limit.");
                    ms.Write(buffer, 0, n);
                }
                return ms.ToArray();
            }
        }

        internal static void Atomic(string path, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, data);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static string Locate()
        {
            string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            if (string.IsNullOrEmpty(steam)) steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            string text = File.Exists(vdf) ? File.ReadAllText(vdf) : "";
            foreach (Match match in Regex.Matches(text, "\"path\"\\s*\"([^\"]+)\""))
            {
                string folder = Path.Combine(match.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\common\My Winter Car");
                if (ValidGame(folder)) return folder;
            }
            return Path.Combine(steam, @"steamapps\common\My Winter Car");
        }

        internal static bool ValidGame(string path)
        {
            return File.Exists(Path.Combine(path, "mywintercar.exe")) && File.Exists(Path.Combine(path, "steam_api64.dll"))
                && File.Exists(Path.Combine(path, @"mywintercar_Data\Managed\PlayMaker.dll"))
                && File.Exists(Path.Combine(path, @"mywintercar_Data\Managed\Assembly-CSharp.dll"))
                && File.Exists(Path.Combine(path, @"mywintercar_Data\level2")) && File.Exists(Path.Combine(path, "changelog.txt"));
        }

        internal void Detect(string source)
        {
            if (!ValidGame(source)) throw new FileNotFoundException("Choose the Steam folder containing mywintercar.exe.");
            string manifest = Path.GetFullPath(Path.Combine(source, @"..\..\appmanifest_4164420.acf"));
            string acf = File.Exists(manifest) ? File.ReadAllText(manifest) : "";
            Build = Regex.Match(acf, "\"buildid\"\\s*\"(\\d+)\"", RegexOptions.IgnoreCase).Groups[1].Value;
            using (var reader = File.OpenText(Path.Combine(source, "changelog.txt"))) Patch = (reader.ReadLine() ?? "").Trim();
            if (Build == "") Build = "local-" + Hash(File.ReadAllBytes(Path.Combine(source, @"mywintercar_Data\Managed\Assembly-CSharp.dll"))).Substring(0, 12);
            Game = Path.Combine(Root, "Game", Build, "My Winter Car");
        }

        // Keep writable Unity data physically separate, including mainData and Managed.
        // New Steam builds get their own directory. Older copies are left untouched.
        internal void CopyGame(string source)
        {
            if (ValidGame(Game) && File.Exists(Path.Combine(Game, ".complete"))) return;
            string temp = Game + ".staging-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(temp);
            foreach (string file in new[] { "mywintercar.exe", "steam_api64.dll", "changelog.txt" })
                File.Copy(Path.Combine(source, file), Path.Combine(temp, file));
            foreach (string sub in new[] { "mywintercar_Data", "CD1", "CD2", "CD3", "Extra", "Images", "Radio" })
            {
                string src = Path.Combine(source, sub);
                if (Directory.Exists(src)) CopyTree(src, Path.Combine(temp, sub));
            }
            if (!ValidGame(temp)) throw new IOException("The private game copy is incomplete.");
            File.WriteAllText(Path.Combine(temp, ".complete"), Build);
            if (Directory.Exists(Game)) Directory.Move(Game, Game + ".previous-" + Guid.NewGuid().ToString("N"));
            Directory.Move(temp, Game);
        }

        private static void CopyTree(string src, string dest)
        {
            if ((File.GetAttributes(src) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot copy a linked game directory. Verify Steam files first.\n" + src);
            Directory.CreateDirectory(dest);
            foreach (string file in Directory.GetFiles(src))
            {
                string name = Path.GetFileName(file);
                if (name.Equals("output_log.txt", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked game file: " + file);
                File.Copy(file, Path.Combine(dest, name));
            }
            foreach (string child in Directory.GetDirectories(src))
                CopyTree(child, Path.Combine(dest, Path.GetFileName(child)));
        }

        internal static void Unpack(byte[] bytes, string folder)
        {
            string root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            using (var ms = new MemoryStream(bytes, false))
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                long total = 0;
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('/', '\\');
                    if (name.Contains(":") || Path.IsPathRooted(name) || name.Contains("..\\"))
                        throw new InvalidDataException("Unsafe archive entry.");
                    string path = Path.GetFullPath(Path.Combine(root, name));
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || entry.Length > 128 * 1024 * 1024 ||
                        (total += entry.Length) > 512 * 1024 * 1024)
                        throw new InvalidDataException("Invalid archive entry.");
                    if (name.EndsWith("\\")) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var input = entry.Open())
                    using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                        input.CopyTo(file);
                }
            }
        }

        private static void Loader(byte[] archive, string stage, string home)
        {
            string pack = Path.Combine(stage, "loader");
            Unpack(archive, pack);
            string core = Path.Combine(pack, "core");
            string edition = Path.Combine(pack, "game");
            string runtime = Path.Combine(home, "mscloader-mwcoop");
            string managed = Path.Combine(runtime, "Managed");
            string mods = Path.Combine(home, "mods-coop-mwc");
            Unpack(File.ReadAllBytes(Path.Combine(pack, "core64.pack")), core);
            Unpack(File.ReadAllBytes(Path.Combine(pack, "main_mwc.pack")), edition);
            Unpack(File.ReadAllBytes(Path.Combine(pack, "main_ref.pack")), managed);
            Unpack(File.ReadAllBytes(Path.Combine(edition, "Managed.zip")), managed);
            Unpack(File.ReadAllBytes(Path.Combine(edition, "Mods.zip")), mods);
            File.Copy(Path.Combine(core, "winhttp.dll"), Path.Combine(runtime, "winhttp.dll"));
            File.Copy(Path.Combine(pack, "License.txt"), Path.Combine(runtime, "License.txt"));
            File.WriteAllText(Path.Combine(runtime, "version.txt"), "v1.4.2");
            Directory.CreateDirectory(Path.Combine(mods, "References"));
            Directory.CreateDirectory(Path.Combine(mods, "Config"));
        }

        internal static bool Complete(string home)
        {
            foreach (string file in new[] { "MWCoop.exe", @"MWC\MWCoop\MWCoop.dll", @"MWC\MWCoop\version.txt",
                @"mscloader-mwcoop\winhttp.dll", @"mscloader-mwcoop\Managed\MSCLoader.dll",
                @"mscloader-mwcoop\Managed\0Harmony.dll", @"mscloader-mwcoop\Managed\Ionic.Zip.Reduced.dll",
                @"mscloader-mwcoop\Managed\MSCLoader.Preloader.dll", @"mods-coop-mwc\Assets\MSCLoader_Settings\settingsui.unity3d" })
                if (!File.Exists(Path.Combine(home, file))) return false;
            return true;
        }

        internal void Dependencies()
        {
            if (Complete(Home)) return;
            string stage = Path.Combine(Root, "stage-" + Guid.NewGuid().ToString("N"));
            string home = Path.Combine(stage, "MWCoop");
            Directory.CreateDirectory(home);
            try
            {
                int step = 0;
                foreach (string line in Encoding.ASCII.GetString(Resource("dependencies")).Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] spec = line.Split('|');
                    string component = spec[0] == "MSCLoader.zip" ? "the mod loader" :
                        spec[0].EndsWith(".lanceur") ? "the multiplayer lobby" : "co-op support";
                    Progress(25 + 20 * step++, "Downloading and verifying " + component);
                    byte[] bytes = Fetch(spec[2], 128 * 1024 * 1024);
                    if (Hash(bytes) != spec[1]) throw new InvalidDataException("SHA-256 mismatch for " + spec[0]);
                    if (spec[0] == "MSCLoader.zip") Loader(bytes, stage, home);
                    else if (spec[0].EndsWith(".lanceur")) Unpack(bytes, home);
                    else Unpack(bytes, Path.Combine(home, "MWC"));
                }
                if (!Complete(home)) throw new InvalidDataException("The co-op installation is incomplete.");
                if (!Directory.Exists(Home)) Directory.Move(home, Home);
                else
                {
                    // Repair missing package files only. Keep saves, preferences and newer upstream versions.
                    foreach (var file in Directory.GetFiles(home, "*", SearchOption.AllDirectories))
                    {
                        string path = Path.Combine(Home, file.Substring(home.Length + 1));
                        if (!File.Exists(path)) Atomic(path, File.ReadAllBytes(file));
                    }
                }
            }
            finally
            {
                // Only this fresh staging tree, never the live installation with game junctions.
                if (Directory.Exists(stage)) Directory.Delete(stage, true);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WritePrivateProfileString(string section, string key, string value, string file);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetPrivateProfileString(string section, string key, string fallback, StringBuilder output, int size, string file);

        internal void Configure()
        {
            // MSCLoader checks file versions in the game's Managed folder as well as
            // loading its own runtime. These writes only target the private copy.
            foreach (string dll in Directory.GetFiles(Path.Combine(Home, @"mscloader-mwcoop\Managed"), "*.dll"))
            {
                string target = Path.Combine(Game, @"mywintercar_Data\Managed", Path.GetFileName(dll));
                byte[] data = File.ReadAllBytes(dll);
                if (!File.Exists(target) || Hash(File.ReadAllBytes(target)) != Hash(data)) Atomic(target, data);
            }
            string ini = Path.Combine(Home, "mwcoop-lanceur.ini");
            if (!File.Exists(ini))
                File.WriteAllText(ini, "[Lanceur]\r\nLangue=en\r\nReseau=steam\r\nSalonPrive=1\r\nSauvegarde=partie-1\r\nUsagePrincipale=solo\r\nMajAuto=1\r\n", Encoding.Unicode);
            var profileId = new StringBuilder(64);
            GetPrivateProfileString("Lanceur", "Sauvegarde", "", profileId, 64, ini);
            string current = profileId.ToString();
            if (!Regex.IsMatch(current, "^partie-[0-9]+$") || !Directory.Exists(Path.Combine(Home, @"MWC\MWCoop\profils", current)))
            {
                // The base launcher falls back to the user's solo game for a missing slot.
                string slot = Path.Combine(Home, @"MWC\MWCoop\profils\partie-1");
                Directory.CreateDirectory(Path.Combine(slot, @"LocalLow\Amistech\My Winter Car"));
                if (!File.Exists(Path.Combine(slot, "nom.txt"))) File.WriteAllText(Path.Combine(slot, "nom.txt"), "Winter Together");
                File.WriteAllText(Path.Combine(slot, "usage.txt"), "coop");
                if (!WritePrivateProfileString("Lanceur", "Sauvegarde", "partie-1", ini)) throw new IOException("Cannot select the co-op profile.");
            }
            foreach (string setting in new[] { "JeuChoisi=mwc", "Jeu=" + Game, "DansLeJeu=0", "MSCLoader=1", "MSCLoaderMWCoop=1", "ModsAPartMWC=1" })
            {
                int eq = setting.IndexOf('=');
                if (!WritePrivateProfileString("Lanceur", setting.Substring(0, eq), setting.Substring(eq + 1), ini))
                    throw new IOException("Cannot configure " + ini);
            }
            string plugin = Path.Combine(Home, @"mods-coop-mwc\WinterTogether.dll");
            byte[] bytes = Resource("plugin");
            if (!File.Exists(plugin) || Hash(File.ReadAllBytes(plugin)) != Hash(bytes)) Atomic(plugin, bytes);
        }

        internal ProcessStartInfo LaunchInfo()
        {
            var info = new ProcessStartInfo(Path.Combine(Home, "MWCoop.exe"));
            info.WorkingDirectory = Home;
            info.UseShellExecute = false;
            info.EnvironmentVariables["LOCALAPPDATA"] = Root;
            return info;
        }
    }
}
