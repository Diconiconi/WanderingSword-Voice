using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;

// Detection only. The installer must still verify the game version and the
// destination before writing. Do not search drives or inspect user profiles.
internal static class SteamLocator
{
    const string App = "1876890";
    const string Manifest = "appmanifest_" + App + ".acf";
    const string Shipping = "JH-Win64-Shipping.exe";
    const string Tail = @"Wandering_Sword\Binaries\Win64\" + Shipping;
    static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;

    static bool Recoverable(Exception e)
    {
        return e is IOException || e is UnauthorizedAccessException ||
               e is ArgumentException || e is NotSupportedException ||
               e is SecurityException || e is InvalidDataException;
    }

    // Only try known, fully qualified drive paths. Never follow UNC or
    // device names injected into a library configuration.
    static string Full(string s)
    {
        if (String.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
            s = s.Substring(1, s.Length - 2);
        s = s.Replace('/', '\\');
        if (s.Length < 3 || s[1] != ':' || s[2] != '\\' ||
            s.IndexOf(':', 2) >= 0 || s.IndexOf('"') >= 0) return null;
        try
        {
            string path = Path.GetFullPath(s);
            return path.Length > 3 ? path.TrimEnd('\\') : path;
        }
        catch (Exception e) { if (!Recoverable(e)) throw; return null; }
    }

    static string Registered(RegistryHive hive, RegistryView view, string key, string name)
    {
        try
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey sub = root.OpenSubKey(key, false))
                return sub == null ? null : sub.GetValue(name) as string;
        }
        catch (Exception e) { if (!Recoverable(e)) throw; return null; }
    }

    public static string Find()
    {
        var paths = new List<string>();
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            const string valve = @"SOFTWARE\Valve\Steam";
            paths.Add(Registered(RegistryHive.CurrentUser, view, valve, "SteamPath"));
            paths.Add(Registered(RegistryHive.CurrentUser, view, valve, "SteamExe"));
            paths.Add(Registered(RegistryHive.LocalMachine, view, valve, "InstallPath"));
            paths.Add(Registered(RegistryHive.LocalMachine, view,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + App, "InstallLocation"));
        }
        foreach (var dir in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
            paths.Add(Path.Combine(Environment.GetFolderPath(dir), "Steam"));
        var seen = new HashSet<string>(CI);
        foreach (string path in paths)
        {
            if (String.IsNullOrWhiteSpace(path) || !seen.Add(path)) continue;
            string result = Normalize(path);
            if (result != null) return result;
        }
        return null;
    }

    static string Game(string root)
    {
        return root != null && File.Exists(Path.Combine(root, Tail)) ? root : null;
    }

    public static string Normalize(string selected)
    {
        string path = Full(selected);
        if (path == null) return null;
        try
        {
            if (File.Exists(path))
            {
                string file = Path.GetFileName(path);
                if (!CI.Equals(file, Shipping) && !CI.Equals(file, "Steam.exe") &&
                    !CI.Equals(file, "JH.exe") && !CI.Equals(file, Manifest) &&
                    !CI.Equals(file, "libraryfolders.vdf")) return null;
                path = Path.GetDirectoryName(path);
            }
            if (path == null || !Directory.Exists(path)) return null;
            if (Game(path) != null) return path;
            string candidate = path;
            foreach (string part in new[] { "Win64", "Binaries", "Wandering_Sword" })
            {
                if (candidate != null && CI.Equals(Path.GetFileName(candidate), part))
                    candidate = Path.GetDirectoryName(candidate);
            }
            if (candidate != path && Game(candidate) != null) return candidate;
            if (CI.Equals(Path.GetFileName(path), "common") &&
                CI.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "steamapps"))
                path = Path.GetDirectoryName(path);
            if (CI.Equals(Path.GetFileName(path), "steamapps") ||
                (CI.Equals(Path.GetFileName(path), "config") &&
                 File.Exists(Path.Combine(path, "libraryfolders.vdf"))))
                path = Path.GetDirectoryName(path);
            if (path == null) return null;

            var preferred = new List<string>();
            var others = new List<string> { path };
            foreach (string section in new[] { "steamapps", "config" })
            {
                Node folders = Read(Path.Combine(path, section, "libraryfolders.vdf"))["libraryfolders"];
                if (folders.Items == null) continue;
                foreach (var item in folders.Items)
                {
                    uint number;
                    if (!UInt32.TryParse(item.Key, out number)) continue;
                    Node library = item.Value;
                    // Older Steam versions stored a flat string per numbered key.
                    string dir = Full(library.Value ?? library["path"].Value);
                    if (dir == null) continue;
                    (library["apps"][App].Value != null ? preferred : others).Add(dir);
                }
            }
            var seen = new HashSet<string>(CI);
            string fallback = null;
            preferred.AddRange(others);
            foreach (string dir in preferred)
            {
                if (!seen.Add(dir)) continue;
                string apps = Path.Combine(dir, "steamapps");
                string manifest = Path.Combine(apps, Manifest);
                if (!File.Exists(manifest))
                {
                    if (fallback == null)
                        fallback = Game(Path.Combine(apps, "common", "Wandering Sword"));
                    continue;
                }
                Node state = Read(manifest)["AppState"];
                string leaf = state["installdir"].Value;
                if (state["appid"].Value != App || String.IsNullOrWhiteSpace(leaf) ||
                    leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    leaf.Trim() != leaf || leaf.EndsWith(".", StringComparison.Ordinal)) continue;
                string root = Game(Path.Combine(apps, "common", leaf));
                if (root != null) return root;
            }
            return fallback;
        }
        catch (Exception e) { if (!Recoverable(e)) throw; return null; }
    }

    // Small bounded KeyValues reader for Steam's text VDF and ACF files.
    // Only quoted strings decode escaped backslashes. Unknown escapes keep
    // their slash so an unescaped Windows path does not acquire tabs or LF.
    sealed class Node
    {
        public string Value;
        public Dictionary<string, Node> Items;
        public static readonly Node Empty = new Node();
        public Node this[string key]
        {
            get
            {
                Node child;
                return Items != null && Items.TryGetValue(key, out child) ? child : Empty;
            }
        }
    }

    sealed class Reader
    {
        readonly string text;
        int i;
        public Reader(string text) { this.text = text; }
        char Peek()
        {
            while (i < text.Length)
            {
                if (Char.IsWhiteSpace(text[i])) { i++; continue; }
                if (text[i] != '/' || i + 1 >= text.Length || text[i + 1] != '/') return text[i];
                while (i < text.Length && text[i] != '\n' && text[i] != '\r') i++;
            }
            return '\0';
        }
        string Token()
        {
            char c = Peek();
            if (c == '\0' || c == '{' || c == '}') throw new InvalidDataException();
            int begin = i++;
            if (c != '"')
            {
                while (i < text.Length && !Char.IsWhiteSpace(text[i]) &&
                       text[i] != '{' && text[i] != '}') i++;
                return text.Substring(begin, i - begin);
            }
            var value = new StringBuilder();
            while (i < text.Length)
            {
                c = text[i++];
                if (c == '"') return value.ToString();
                if (c == '\\' && i < text.Length && (text[i] == '\\' || text[i] == '"'))
                    c = text[i++];
                value.Append(c);
            }
            throw new InvalidDataException();
        }
        public Node Section(int depth)
        {
            if (depth > 48) throw new InvalidDataException();
            var node = new Node { Items = new Dictionary<string, Node>(CI) };
            for (;;)
            {
                char c = Peek();
                if (c == '\0' && i == text.Length && depth == 0) return node;
                if (c == '}' && depth > 0) { i++; return node; }
                string key = Token();
                if (Peek() == '{') { i++; node.Items[key] = Section(depth + 1); }
                else node.Items[key] = new Node { Value = Token() };
            }
        }
    }

    static Node Read(string file)
    {
        try
        {
            if (!File.Exists(file)) return Node.Empty;
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (f.Length > 4 * 1024 * 1024) return Node.Empty;
                using (var reader = new StreamReader(f, Encoding.UTF8, true))
                    return new Reader(reader.ReadToEnd()).Section(0);
            }
        }
        catch (Exception e) { if (!Recoverable(e)) throw; return Node.Empty; }
    }
}
