using System;
using System.IO;
using System.Text;

// No game data or audio device. The decoder must reject bad inputs before
// trying to load the optional native DLL.
internal static class TestVoice {
    static void Check(bool ok, string what) {
        if (!ok) throw new InvalidOperationException(what);
    }
    static void Reject(int bytes, int count) {
        try { OpusVoice.Decode(new byte[bytes], count); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid Opus data accepted");
    }
    static void Main() {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "levels");
        string legacy = Path.Combine(dir, "dialogue-volume.txt");
        string current = Path.Combine(dir, "dialogue-volume-v2.txt");
        Check(!Directory.Exists(dir), "Fixture already exists");
        Directory.CreateDirectory(dir);
        try {
            var level = new VoiceLevel(dir);
            Check(level.Read() == 100, "Default level");
            File.WriteAllText(legacy, "70", Encoding.ASCII);
            Check(level.Read() == 100 && !File.Exists(current), "Read-only migration");
            File.WriteAllText(legacy, "200", Encoding.ASCII);
            Check(level.Read() == 200, "Migration upper bound");
            level.Save(105);
            Check(new VoiceLevel(dir).Read() == 105, "Current level takes precedence");
            Check(File.ReadAllText(legacy) == "200", "Preserve legacy value");
        } finally {
            File.Delete(current);
            File.Delete(legacy);
            Directory.Delete(dir, false);
        }
        short[] s = { 10000, -10000 };
        new VoiceGain(100).Apply(s, 2, 2, 100);
        Check(s[0] == 7000 && s[1] == -7000, "100% = 70% PCM gain");
        Reject(27, 0);
        Reject(27, OpusVoice.MaxFrames + 1);
        Reject(0, 48000);
        Console.WriteLine("PASS level migration, PCM gain, invalid Opus bounds");
    }
}
