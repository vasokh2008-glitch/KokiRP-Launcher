using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace KokiRP
{
    // Problems the player can fix. The message is shown as is.
    public class PlayerException : Exception { public PlayerException(string m) : base(m) { } }

    public class Download { public string url, sha256; }
    public class SampClient : Download { public string dllSha256; }
    public class PackFile : Download { public string path, keepIfContains; }
    public class Manifest
    {
        public string server;
        public SampClient samp;
        public Download launcher;
        public List<PackFile> files, testFiles;

        // The test version is the normal files with the test ones on top.
        public List<PackFile> FilesFor(bool test)
        {
            if (!test) return files;
            return files.Where(f => !testFiles.Any(t => t.path.Equals(f.path, StringComparison.OrdinalIgnoreCase))).Concat(testFiles).ToList();
        }
    }

    public class Installer
    {
        const string ListName = "kokirp-installed.txt", BackupSuffix = ".before-kokirp";
        readonly Action<string, int> report;

        public Installer(Action<string, int> report)
        {
            this.report = report;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        public async Task<Manifest> GetManifest(string url)
        {
            var tmp = Path.GetTempFileName();
            try
            {
                await Fetch(url, tmp, null);
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Manifest>(File.ReadAllText(tmp));
            }
            catch (WebException) { throw new PlayerException("Can't reach the KokiRP update server. Check your internet connection and try again."); }
            finally { File.Delete(tmp); }
        }

        // SA-MP only works with GTA SA 1.0 US. These bytes differ in every other version.
        public static bool IsGame10US(string folder)
        {
            var exe = Path.Combine(folder, "gta_sa.exe");
            if (!File.Exists(exe)) return false;
            using (var f = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                const int offset = 0x42457C - 0x1000 + 0x400; // address 0x82457C
                var b = new byte[4];
                f.Position = offset;
                return f.Read(b, 0, 4) == 4 && BitConverter.ToUInt32(b, 0) == 0x94BF;
            }
        }

        // Goes on samp.exe's command line, so only a plain host and port get through.
        public static string ServerAddress(string text)
        {
            var m = Regex.Match(text.Trim(), @"^([A-Za-z0-9][A-Za-z0-9.-]*)(?::(\d{1,5}))?\z");
            var port = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 7777;
            if (!m.Success || port < 1 || port > 65535) throw new PlayerException("That server address doesn't look right. It should be like 203.0.113.5:7777.");
            return m.Groups[1].Value + ":" + port;
        }

        public static string Sha256(string file)
        {
            using (var h = SHA256.Create())
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                return BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        static bool Matches(string file, string sha256)
        {
            return File.Exists(file) && Sha256(file) == sha256;
        }

        // Finds plain and UTF-16 text in a program file.
        static bool Contains(string file, string text)
        {
            return File.Exists(file) && File.ReadAllText(file, Encoding.GetEncoding(28591)).Replace("\0", "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool HasOtherSamp(string folder, Manifest m)
        {
            var dll = Path.Combine(folder, "samp.dll");
            return File.Exists(dll) && Sha256(dll) != m.samp.dllSha256;
        }

        public async Task InstallSamp(string folder, SampClient samp)
        {
            var dll = Path.Combine(folder, "samp.dll");
            if (Matches(dll, samp.dllSha256)) return;
            var setup = Path.Combine(Path.GetTempPath(), "kokirp-samp-install.exe");
            try
            {
                await Fetch(samp, setup, "Downloading SA-MP");
                report("Installing SA-MP", 100);
                // NSIS needs /D last and without quotes, even when the path has spaces.
                using (var p = Process.Start(new ProcessStartInfo(setup, "/S /D=" + folder) { UseShellExecute = true, Verb = "runas" }))
                    await Task.Run(() => p.WaitForExit());
            }
            finally { File.Delete(setup); }
            if (!Matches(dll, samp.dllSha256)) throw new PlayerException("SA-MP didn't install. Try again and choose Yes when Windows asks for permission.");
        }

        public async Task SyncPack(string folder, List<PackFile> files)
        {
            var root = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var list = Path.Combine(root, ListName);
            var ours = new HashSet<string>(File.Exists(list) ? File.ReadAllLines(list) : new string[0], StringComparer.OrdinalIgnoreCase);

            // shortcut: hashes every pack file on each start, cache by size and date if the pack grows past a few GB
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                var target = Inside(root, file.path);
                report("Checking files", 100 * i / files.Count);
                if (await Task.Run(() => Matches(target, file.sha256))) continue;
                if (file.keepIfContains != null && !ours.Contains(file.path) && Contains(target, file.keepIfContains)) continue;

                Directory.CreateDirectory(Path.GetDirectoryName(target));
                var part = target + ".part";
                await Fetch(file, part, "Downloading " + Path.GetFileName(file.path) + " (" + (i + 1) + " of " + files.Count + ")");
                if (File.Exists(target) && !ours.Contains(file.path) && !File.Exists(target + BackupSuffix))
                    File.Move(target, target + BackupSuffix);
                // Listed before it lands, so a crash here can't leave a file we never clean up.
                if (ours.Add(file.path)) File.WriteAllLines(list, ours);
                File.Delete(target);
                File.Move(part, target);
            }

            var wanted = new HashSet<string>(files.Select(f => f.path), StringComparer.OrdinalIgnoreCase);
            foreach (var old in ours.Where(p => !wanted.Contains(p)).ToList())
            {
                var target = Inside(root, old);
                if (File.Exists(target)) File.Delete(target);
                if (File.Exists(target + BackupSuffix)) File.Move(target + BackupSuffix, target);
                ours.Remove(old);
                File.WriteAllLines(list, ours);
            }
        }

        // Returns true when a newer launcher now sits at exe and should be started instead.
        public async Task<bool> UpdateLauncher(string exe, Download latest)
        {
            if (Matches(exe, latest.sha256)) return false;
            await Fetch(latest, exe + ".new", "Updating the launcher");
            File.Delete(exe + ".old");
            File.Move(exe, exe + ".old"); // Windows lets a running exe be renamed, not overwritten
            try { File.Move(exe + ".new", exe); }
            catch { File.Move(exe + ".old", exe); throw; }
            return true;
        }

        static string Inside(string root, string path)
        {
            var full = Path.GetFullPath(Path.Combine(root, path));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Bad path in the file list: " + path);
            return full;
        }

        async Task Fetch(Download d, string to, string label)
        {
            await Fetch(d.url, to, label);
            if (Matches(to, d.sha256)) return;
            File.Delete(to);
            throw new PlayerException("A download was damaged. Try again in a few minutes.");
        }

        async Task Fetch(string url, string to, string label)
        {
            var uri = new Uri(url);
            if (uri.Scheme != "https" && !uri.IsLoopback) throw new InvalidDataException("Download address isn't secure: " + url);
            using (var web = new WebClient())
            {
                web.Headers["User-Agent"] = "KokiRP-Launcher";
                if (label != null) web.DownloadProgressChanged += (s, e) => report(label, e.ProgressPercentage);
                await web.DownloadFileTaskAsync(uri, to);
            }
        }
    }
}
