// Build with /main:TestSteam and SteamLocator.cs. No real Steam file is
// inspected unless --verify-install is passed; no binaries are launched.
using System;
using System.IO;
using System.Text;

internal static class TestSteam
{
    const string Tail = @"Wandering_Sword\Binaries\Win64\JH-Win64-Shipping.exe";
    const string Acf = @"steamapps\appmanifest_1876890.acf";
    static int tests;

    static void Expect(string input, string output, string reason)
    {
        string actual = SteamLocator.Normalize(input);
        if (!String.Equals(actual, output, StringComparison.OrdinalIgnoreCase))
            throw new Exception(reason + ": expected " + output + ", got " + actual);
        tests++;
    }
    static void Write(string file, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, value, new UTF8Encoding(false));
    }
    static string Quote(string s)
    {
        return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
    static string Manifest(string leaf)
    {
        return "\"AppState\"\r\n{\r\n\t\"appid\" \"1876890\"\r\n\t\"installdir\" " +
               Quote(leaf) + "\r\n\t\"MountedDepots\" { 32 { manifest 4 } }\r\n}";
    }

    static void Run(string temp)
    {
        string steam = Path.Combine(temp, "客户端 Steam");
        string lib1 = Path.Combine(temp, "游戏库 甲");
        string lib2 = Path.Combine(temp, "β 文庫 {2}");
        string leaf = "逸剑·风云决 Wandering Sword";
        string root = Path.Combine(lib2, "steamapps", "common", leaf);
        string game = Path.Combine(root, Tail);
        string acf = Path.Combine(lib2, Acf);
        string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
        string otherVdf = Path.Combine(steam, @"config\libraryfolders.vdf");
        string exe = Path.Combine(steam, "steam.exe");
        string stale = Path.Combine(lib1, @"steamapps\common\Wandering Sword");
        string modern = "// library index\r\n\"libraryfolders\"\r\n{\r\n" +
            "  \"0\" { \"path\" " + Quote(steam) + " }\r\n" +
            "  \"1\" { \"path\" " + Quote(lib1) + " // stale copy here\r\n }\r\n" +
            "  \"2\" { \"path\" " + Quote(lib2) + " \"label\" " + Quote("盘符 \"B\"") +
            " \"apps\" { \"1876890\" \"456\" } }\r\n}";
        Write(vdf, modern);
        Write(exe, "");
        Write(acf, Manifest(leaf));
        Expect(steam, null, "manifest alone is insufficient");
        Write(game, "");
        Write(Path.Combine(stale, Tail), "");
        Write(Path.Combine(lib1, Acf), Manifest("Wandering Sword"));
        Expect(steam, root, "prefer library listing the app");
        Expect(exe, root, "Steam executable");
        Expect(vdf, root, "library index");
        Expect(lib2, root, "individual library");
        Expect(acf, root, "manifest location");
        Expect(Path.Combine(lib2, "steamapps"), root, "steamapps");
        Expect(Path.Combine(lib2, "steamapps", "common"), root, "common");
        Expect(root, root, "root");
        Expect(root + "\\Wandering_Sword", root, "inner folder");
        Expect(root + "\\Wandering_Sword\\Binaries", root, "binaries");
        Expect(Path.GetDirectoryName(game), root, "Win64");
        Expect(" \"" + game.Replace('\\', '/') + "\" ", root, "quoted EXE using slashes");
        Expect(root + "\\", root, "trailing separator");
        Expect("", null, "empty");
        Expect(null, null, "null");
        Expect("..\\..\\Steam", null, "relative");
        Expect("C:x", null, "drive relative");
        Expect(@"\\invalid\path\unreachable", null, "UNC rejected before probing");
        Expect("C:\\|bad\0", null, "invalid path");
        Expect(Path.Combine(temp, "unrelated"), null, "unrelated folder");
        Write(vdf, "LibraryFolders { \"1\" " + Quote(lib2) + " }");
        Expect(steam, root, "legacy flat syntax");
        Write(vdf, "\"LibraryFolders\" { 1 { \"path\" \"" + lib2 + "\" } }");
        Expect(steam, root, "single backslashes");
        Write(vdf, "LibraryFolders{ \"1\" { path " + Quote(lib2.Replace('\\', '/')) + "} }");
        Expect(steam, root, "slashes and unquoted keys");
        Write(otherVdf, modern);
        Write(vdf, "broken { 1 { \"unterminated");
        Expect(steam, root, "recover via secondary config");
        Expect(otherVdf, root, "config index");
        File.Delete(otherVdf);
        Expect(steam, null, "truncated VDF");
        Write(vdf, new string(' ', 4194305));
        Expect(steam, null, "oversized VDF");
        Write(vdf, modern);
        using (File.Open(acf, FileMode.Open, FileAccess.Read, FileShare.None))
            Expect(steam, stale, "locked manifest does not block other libraries");
        Expect(steam, root, "unlocked");
        Write(acf, Manifest(leaf).Replace("1876890", "1234"));
        Expect(lib2, null, "wrong app ID");
        Expect(steam, stale, "keep scanning after invalid app ID");
        Write(acf, "AppState { appid 1876890 installdir " + Quote(leaf));
        Expect(lib2, null, "truncated ACF");
        Write(acf, Manifest(stale));
        Expect(lib2, null, "absolute installdir rejected");
        string outside = Path.Combine(lib2, @"steamapps\outside");
        Write(Path.Combine(outside, Tail), "");
        Write(acf, Manifest(@"..\outside"));
        Expect(lib2, null, "traversal rejected");
        Write(acf, Manifest(leaf));
        Expect(lib2, root, "restored manifest");
        File.Delete(Path.Combine(lib1, Acf));
        Expect(lib1, stale, "standard location without manifest");
        File.Delete(game);
        Expect(root, null, "missing shipping executable");
        Expect(steam, stale, "missing executable in preferred library");
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string folder = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        string temp = Path.GetFullPath(Path.Combine(folder, "fixture-" + Guid.NewGuid().ToString("N")));
        if (!String.Equals(Path.GetDirectoryName(temp), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            || Directory.Exists(temp)) throw new Exception("invalid fixture path");
        Directory.CreateDirectory(temp);
        try
        {
            Run(temp);
            Console.WriteLine("PASS {0} isolated Steam paths and manifest cases", tests);
            if (args.Length == 1 && args[0] == "--verify-install")
            {
                string local = SteamLocator.Find();
                if (local == null || SteamLocator.Normalize(local) != local)
                    throw new Exception("existing install not found");
                Console.WriteLine("PASS read-only live path detection: " + local);
            }
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        finally { Directory.Delete(temp, true); }
    }
}
