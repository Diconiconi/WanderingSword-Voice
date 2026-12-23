using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// Hashes and counts belong to the currently installed voice data, not the app.
internal sealed class VoicePack {
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false,true);
    internal readonly int OwnerCount,RouteCount;
    readonly string home, routes, rule;
    static string Read(string line,string field) {
        string prefix=field+"\t";
        if(!line.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException("语音清单字段不符");
        return line.Substring(prefix.Length);
    }
    static string Digest(string value) {
        if(!Regex.IsMatch(value,@"\A[0-9a-fA-F]{64}\z"))throw new InvalidDataException("语音清单摘要不符");
        return value;
    }
    static int Count(string value) {
        int n;
        if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n) || n<=0)
            throw new InvalidDataException("语音清单数量不符");
        return n;
    }
    internal VoicePack(string root) {
        home=root;
        string path=Path.Combine(home,@"build\voice-pack.tsv");
        if(new FileInfo(path).Length>4096)throw new InvalidDataException("语音清单过长");
        string[] lines=File.ReadAllLines(path,Utf8);
        if(lines.Length!=5)throw new InvalidDataException("语音清单版本不匹配");
        routes=Digest(Read(lines[0],"routes_sha256"));
        if(Read(lines[1],"guard_sha256")!="-")throw new InvalidDataException("需要 0.1.9 格式的语音清单");
        rule=Digest(Read(lines[2],"qingxu_sha256"));
        OwnerCount=Count(Read(lines[3],"owners"));
        RouteCount=Count(Read(lines[4],"routes"));
        if(OwnerCount>RouteCount)throw new InvalidDataException("语音清单位置数量异常");
    }
    // Keep the stream locked for reading from verification through parsing.
    FileStream Verified(string relative,string hash) {
        FileStream f=File.Open(Path.Combine(home,relative),FileMode.Open,FileAccess.Read,FileShare.Read);
        try {
            using(var sha=SHA256.Create()) {
                string digest=BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
                if(!String.Equals(hash,digest,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("语音资料校验失败 "+Path.GetFileName(relative));
            }
            f.Position=0;
            return f;
        }catch { f.Dispose(); throw; }
    }
    internal void LoadRule(){
        using(Verified(@"build\Qingxu110.tsv",rule))Qingxu110.Load(home);
    }
    internal StreamReader Routes(){
        return new StreamReader(Verified(@"build\routes.tsv",routes),Utf8,true);
    }
}
