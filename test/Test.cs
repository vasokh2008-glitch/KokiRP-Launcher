using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using KokiRP;

static class Test
{
    static readonly string Dir = Path.Combine(Path.GetTempPath(), "kokirp-test-" + Guid.NewGuid().ToString("N"));
    static readonly string Web = Path.Combine(Dir, "web"), Game = Path.Combine(Dir, "my game");
    const string Url = "http://localhost:18777/";

    static void Check(bool ok, string what) { if (!ok) throw new Exception("FAILED: " + what); Console.WriteLine("ok  " + what); }
    static string Read(string p) { p = Path.Combine(Game, p); return File.Exists(p) ? File.ReadAllText(p) : null; }

    static PackFile Pack(string path, string content)
    {
        var blob = Path.Combine(Web, "blob");
        File.WriteAllText(blob, content);
        var sha = Installer.Sha256(blob);
        File.Copy(blob, Path.Combine(Web, sha), true);
        return new PackFile { path = path, sha256 = sha, url = Url + sha };
    }

    static async Task<bool> Throws<T>(Func<Task> f) where T : Exception { try { await f(); return false; } catch (T) { return true; } }

    static void Serve()
    {
        var l = new HttpListener();
        l.Prefixes.Add(Url);
        l.Start();
        Task.Run(() =>
        {
            while (true)
            {
                var c = l.GetContext();
                var f = Path.Combine(Web, c.Request.Url.AbsolutePath.TrimStart('/'));
                if (File.Exists(f)) { var b = File.ReadAllBytes(f); c.Response.OutputStream.Write(b, 0, b.Length); } else c.Response.StatusCode = 404;
                c.Response.Close();
            }
        });
    }

    static async Task Run()
    {
        var i = new Installer((t, p) => { });
        File.WriteAllText(Path.Combine(Game, "mine.txt"), "players own");
        var a = Pack("mine.txt", "from pack");
        var b = Pack("modloader/colt/colt.dff", "car v1");

        await i.SyncPack(Game, new List<PackFile> { a, b });
        Check(Read("mine.txt") == "from pack" && Read("modloader/colt/colt.dff") == "car v1", "installs files");
        Check(Read("mine.txt.before-kokirp") == "players own", "keeps the player's own file");

        File.WriteAllText(Path.Combine(Game, "modloader/colt/colt.dff"), "broken");
        await i.SyncPack(Game, new List<PackFile> { a, b });
        Check(Read("modloader/colt/colt.dff") == "car v1" && Read("modloader/colt/colt.dff.before-kokirp") == null, "repairs a changed file");

        await i.SyncPack(Game, new List<PackFile> { Pack("modloader/colt/colt.dff", "car v2") });
        Check(Read("modloader/colt/colt.dff") == "car v2", "updates a file");
        Check(Read("mine.txt") == "players own" && Read("mine.txt.before-kokirp") == null, "removes a dropped file and restores the player's own");

        var bad = Pack("new.txt", "x"); bad.sha256 = a.sha256;
        Check(await Throws<PlayerException>(() => i.SyncPack(Game, new List<PackFile> { bad })) && Read("new.txt") == null, "rejects a damaged download");
        Check(await Throws<InvalidDataException>(() => i.SyncPack(Game, new List<PackFile> { Pack("../out.txt", "x") })) && !File.Exists(Path.Combine(Dir, "out.txt")), "refuses to write outside the game folder");
        bad.url = "http://example.com/x";
        Check(await Throws<InvalidDataException>(() => i.SyncPack(Game, new List<PackFile> { bad })), "refuses insecure addresses");

        var loader = Pack("vorbisFile.dll", "our loader *.asi"); loader.keepIfContains = ".asi";
        var pack = new List<PackFile> { loader };
        File.WriteAllText(Path.Combine(Game, "vorbisFile.dll"), "their loader *\0.\0a\0s\0i\0");
        await i.SyncPack(Game, pack);
        Check(Read("vorbisFile.dll").StartsWith("their"), "keeps a mod loader the player already has");
        File.WriteAllText(Path.Combine(Game, "vorbisFile.dll"), "plain GTA sound file");
        await i.SyncPack(Game, pack);
        Check(Read("vorbisFile.dll").StartsWith("our") && Read("vorbisFile.dll.before-kokirp") == "plain GTA sound file", "adds the mod loader to a clean game");
        await i.SyncPack(Game, new List<PackFile> { Pack("vorbisFile.dll", "our loader 2 *.asi") });
        Check(Read("vorbisFile.dll") == "our loader 2 *.asi", "updates its own mod loader");

        var m = new Manifest { files = new List<PackFile> { Pack("vehskin.asi", "normal"), Pack("b.txt", "b") }, testFiles = new List<PackFile> { Pack("VEHSKIN.asi", "test"), Pack("extra.txt", "x") } };
        await i.SyncPack(Game, m.FilesFor(false));
        Check(Read("vehskin.asi") == "normal" && Read("extra.txt") == null, "normal players don't get test files");
        await i.SyncPack(Game, new List<PackFile>(m.FilesFor(true).ConvertAll(f => { f.path = f.path.ToLowerInvariant(); return f; })));
        Check(Read("vehskin.asi") == "test" && Read("b.txt") == "b" && Read("extra.txt") == "x", "the test version goes on top of the normal files");
        await i.SyncPack(Game, m.FilesFor(false));
        Check(Read("vehskin.asi") == "normal" && Read("extra.txt") == null, "leaving the test version puts the normal files back");

        var exe = Path.Combine(Dir, "launcher.exe");
        File.WriteAllText(exe, "old");
        var latest = Pack("", "new");
        Check(await i.UpdateLauncher(exe, latest) && File.ReadAllText(exe) == "new" && !await i.UpdateLauncher(exe, latest), "updates the launcher once");
        Check(Installer.ServerAddress(" 127.0.0.1 ") == "127.0.0.1:7777" && Installer.ServerAddress("play.example.com:7000") == "play.example.com:7000", "reads server addresses");
        foreach (var x in new[] { "", "1.2.3.4:99999", "1.2.3.4 -c", "-h", "1.2.3.4:7777\"" })
            Check(await Throws<PlayerException>(() => { Installer.ServerAddress(x); return Task.FromResult(0); }), "refuses server address '" + x + "'");
        Check(!Installer.IsGame10US(Game), "rejects a folder without the game");
    }

    static int Main()
    {
        Directory.CreateDirectory(Web); Directory.CreateDirectory(Game);
        try { Serve(); Run().GetAwaiter().GetResult(); return 0; }
        catch (Exception e) { Console.WriteLine(e); return 1; }
        finally { Directory.Delete(Dir, true); }
    }
}
