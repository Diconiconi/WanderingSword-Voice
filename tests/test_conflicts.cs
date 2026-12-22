#if !CONFLICT_TEST
#error Do not compile these tests against the production guard.
#endif
using System;
using System.IO;
using System.Linq;

// All fixture paths are relative to a private test executable, never to Steam.
// Use tiny, inert files. Capture the exact tree (including empty folders) and
// contents to check that unrelated files survive both success and failure.
sealed class TestConflicts {
    const string Proxy = "dwmapi.dll", Mods = "ue4ss", Backup = "YJVoice-Backup";
    const string Game = Preferences.Game + ".exe";
    readonly string root, bin;
    static int checks;

    static void Check(bool ok, string reason) {
        if (!ok) throw new Exception(reason);
        checks++;
    }

    string At(string key) { return Path.Combine(bin, key); }
    void Put(string key, string data) {
        Directory.CreateDirectory(Path.GetDirectoryName(At(key)));
        File.WriteAllText(At(key), data);
    }

    TestConflicts(string name, int mask) {
        root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sandbox", name);
        bin = Path.Combine(root, Preferences.Tail);
        if (Directory.Exists(root)) throw new Exception("Fixture already exists.");
        Put(Game, "ISOLATED TEST");
        Put("turbojpeg.dll", "unchanged library");
        Put("other/my-mod.ini", "untouched");
        if ((mask & 1) != 0) File.WriteAllBytes(At(Proxy), new byte[] { 0, 254, 255, 127, 1 });
        if ((mask & 2) != 0) {
            Put("ue4ss/UE4SS.dll", "external loader");
            Put("ue4ss/Mods/旧 模组/Scripts/main.lua", "original mod");
            Put("ue4ss/Mods/mods.txt", "旧 模组 : 1");
            Directory.CreateDirectory(At("ue4ss/空文件夹"));
        }
    }

    string Snapshot() {
        return String.Join("\n", Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal).Select(p => p.Substring(root.Length) +
                (Directory.Exists(p) ? "/" : "=" + Convert.ToBase64String(File.ReadAllBytes(p)))));
    }

    string Scan() {
        string before = Snapshot();
        try {
            var plan = ConflictGuard.Scan(root);
            return plan.Action;
        } finally {
            Check(before == Snapshot(), "Scan modified " + root);
        }
    }

    static bool Denied(Action call) {
        try { call(); }
        catch (InvalidDataException) { return true; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
        catch (InvalidOperationException) { return true; }
        catch (ArgumentException) { return true; }
        return false;
    }

    void Refuse(string action) {
        string before = Snapshot();
        Check(Denied(() => ConflictGuard.Run(root, action)), "Accepted " + action + " at " + root);
        Check(before == Snapshot(), "A refused " + action + " modified " + root);
    }

    void Protected() {
        string action = null;
        bool refused = Denied(() => action = Scan());
        Check(refused || action == "blocked" || action == "none", "Unexpected " + action + " at " + root);
        Refuse("backup");
        Refuse("restore");
    }

    void RoundTrip() {
        string original = Snapshot();
        Check(Scan() == "backup", "Missing conflict");
        Refuse("restore");
        ConflictGuard.Run(root, "backup");
        Check(!File.Exists(At(Proxy)) && !Directory.Exists(At(Mods)) && Directory.Exists(At(Backup)),
            "Conflict still present after backup");
        Check(Scan() == "restore", "Missing restore option");
        Refuse("backup");
        ConflictGuard.Run(root, "restore");
        Check(original == Snapshot(), "Restore did not reproduce original tree");
        Refuse("restore");
    }

    static void TestDetection() {
        var clean = new TestConflicts("clean", 0);
        Check(clean.Scan() == "none", "Unexpected clean-directory action");
        clean.Refuse("backup");
        clean.Refuse("restore");
        clean.Put("dwmapi.dll.bak", "manual proxy backup");
        clean.Put("ue4ss_backup/Mods/data", "manual mod backup");
        Check(clean.Scan() == "none", "Manual backups must remain independent");
        clean.Refuse("backup");
        clean.Refuse("restore");
        for (int i = 1; i <= 3; i++) {
            var f = new TestConflicts("中文 游戏" + i, i);
            f.RoundTrip();
            f.RoundTrip();
        }
        Console.WriteLine("PASS clean, proxy only, UE4SS only, both, repeated byte-exact round trips");
    }

    static void TestProtected() {
        var wrong = new TestConflicts("wrong", 3);
        wrong.Put(Game, "NOT A GAME");
        wrong.Protected();
        File.Delete(wrong.At(Game));
        wrong.Protected();
        var foreign = new TestConflicts("foreign", 3);
        foreign.Put(Backup + "/other.txt", "do not reuse");
        foreign.Protected();
        var disabled = new TestConflicts("disabled", 3);
        disabled.Put(Proxy + ".YijianAudition-off", "disabled");
        disabled.Protected();
        var bridge = new TestConflicts("bridge", 3);
        bridge.Put("ue4ss/Mods/YijianAudition/Scripts/main.lua", "previous bridge");
        bridge.Protected();
        var unfinished = new TestConflicts("staging", 3);
        unfinished.Put(".yj-123456789abc/n/file", "installer in progress");
        unfinished.Protected();
        var previous = new TestConflicts("previous", 3);
        previous.Put("YijianVoice/Player.exe", "other voice");
        previous.Protected();
        previous.Put("YijianVoice/installed.tsv", "other receipt");
        previous.Protected();
        var file = new TestConflicts("file", 1);
        file.Put(Mods, "not a directory");
        file.Protected();
        var directory = new TestConflicts("dir", 2);
        Directory.CreateDirectory(directory.At(Proxy));
        directory.Protected();
        Console.WriteLine("PASS invalid game, unknown backups, disabled bridge, prior install, wrong types");
    }

    static void TestInterveningChanges() {
        var f = new TestConflicts("changed", 3);
        string original = f.Snapshot();
        ConflictGuard.Run(f.root, "backup");
        Check(f.Scan() == "restore", "Cannot offer restore");
        // A different installer creates files between detection and confirmation.
        f.Put(Proxy, "new proxy");
        f.Protected();
        f.Put("ue4ss/extra.txt", "new mod");
        f.Put("YijianVoice/installed.tsv", "installed");
        f.Protected();
        File.Delete(f.At(Proxy));
        File.Delete(f.At("YijianVoice/installed.tsv"));
        Directory.Delete(f.At("YijianVoice"));
        f.Protected();
        File.Delete(f.At("ue4ss/extra.txt"));
        Directory.Delete(f.At(Mods));
        ConflictGuard.Run(f.root, "restore");
        Check(f.Snapshot() == original, "Foreign files interfered with the backup");
        Console.WriteLine("PASS new proxy, active installation and leftover mods prevent restore");
    }

    static void TestIntegrity() {
        var f = new TestConflicts("integrity", 3);
        var prior = ConflictGuard.Scan(f.root);
        f.Put("ue4ss/Mods/mods.txt", "changed while confirming");
        string desired = f.Snapshot();
        Check(Denied(() => ConflictGuard.Run(f.root, "backup", prior.Fingerprint)),
            "Stale confirmation accepted");
        Check(f.Snapshot() == desired, "Stale confirmation changed files");
        var current = ConflictGuard.Scan(f.root);
        ConflictGuard.Run(f.root, current.Action, current.Fingerprint);
        var saved = ConflictGuard.Scan(f.root);
        Check(saved.Action == "restore", "Missing valid backup");
        string mods = Backup + "/ue4ss/Mods/mods.txt";
        f.Put(mods, "content changed in backup");
        f.Protected();
        f.Put(mods, "changed while confirming");
        string extra = Backup + "/my-notes.txt";
        f.Put(extra, "unmanaged");
        f.Protected();
        File.Delete(f.At(extra));
        string receipt = Backup + "/original.sha256";
        byte[] old = File.ReadAllBytes(f.At(receipt));
        f.Put(receipt, "malformed record");
        f.Protected();
        File.WriteAllBytes(f.At(receipt), old);
        ConflictGuard.Run(f.root, saved.Action, saved.Fingerprint);
        Check(f.Snapshot() == desired, "Verified backup failed to restore");
        Console.WriteLine("PASS stale confirmation, modified mod, extra file and damaged backup record");
    }

    static void TestLocks() {
        var f = new TestConflicts("lock", 3);
        string original = f.Snapshot();
        using (File.Open(f.At(Proxy), FileMode.Open, FileAccess.Read, FileShare.None))
            Check(Denied(() => ConflictGuard.Run(f.root, "backup")), "Locked proxy accepted");
        Check(original == f.Snapshot(), "Failed backup changed original files");
        ConflictGuard.Run(f.root, "backup");
        string backup = f.Snapshot();
        using (File.Open(f.At(Backup + "/" + Proxy), FileMode.Open, FileAccess.Read, FileShare.None))
            Check(Denied(() => ConflictGuard.Run(f.root, "restore")), "Locked backup accepted");
        Check(backup == f.Snapshot(), "Failed restore changed backup files");
        ConflictGuard.Run(f.root, "restore");
        Check(original == f.Snapshot(), "Retry could not restore original");
        f.RoundTrip();
        Console.WriteLine("PASS exclusive lock, safe failure and retry");
    }

    static void TestInterruption() {
        var f = new TestConflicts("interrupted", 3);
        string initial = f.Snapshot();
        foreach (string action in new[] { "backup", "restore" }) {
            string before = f.Snapshot();
            for (int step = 1; step <= 2; step++) {
                try {
                    ConflictGuard.AfterMove = n => { if (n == step) throw new IOException("simulated failure"); };
                    Check(Denied(() => ConflictGuard.Run(f.root, action)), "Missed failure");
                } finally { ConflictGuard.AfterMove = null; }
                Check(before == f.Snapshot(), "Failure did not roll back step " + step);
            }
            if (action == "backup") ConflictGuard.Run(f.root, "backup");
        }
        // Model process termination between the two renames, with the journal intact.
        Directory.Move(f.At(Backup + "/" + Mods), f.At(Mods));
        Check(f.Scan() == "restore", "Unrecoverable interruption");
        ConflictGuard.Run(f.root, "restore");
        Check(initial == f.Snapshot(), "Partial backup did not fully restore");
        ConflictGuard.Run(f.root, "backup");
        Directory.Move(f.At(Backup + "/" + Mods), f.At(Mods));
        File.Move(f.At(Backup + "/" + Proxy), f.At(Proxy));
        Check(f.Scan() == "restore", "Lost recovery metadata");
        ConflictGuard.Run(f.root, "restore");
        Check(initial == f.Snapshot(), "Record-only interruption");
        Console.WriteLine("PASS injected failures and interrupted backup/restore recovery");
    }

    static int Main() {
        try {
            TestDetection();
            TestProtected();
            TestInterveningChanges();
            TestIntegrity();
            TestLocks();
            TestInterruption();
            Console.WriteLine("PASS {0} conflict helper checks", checks);
            return 0;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
