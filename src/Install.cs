using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;

// No wildcard copying/deletion. Only the embedded manifests determine the files.
static class Install {
    const string Proxy="dwmapi.dll", Receipt="YijianVoice/installed.tsv";
    const string Lua="ue4ss/Mods/YijianAudition/Scripts/main.lua", Placeholder="__YJ_ANSI_BIN__";
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint GetShortPathNameW(string path,StringBuilder result,uint capacity);
    internal static string VerifiedAlias(string bin){
        var text=new StringBuilder(512);
        uint n=GetShortPathNameW(bin,text,(uint)text.Capacity);
        if(n==0 || n>127 || n>=text.Capacity)return null;
        string alias=text.ToString();
        // An alias must already exist. Never enable short names, create links,
        // transliterate paths, or trust a different target with similar spelling.
        if(!Regex.IsMatch(alias,@"\A[A-Za-z]:\\") || !alias.All(c=>c>=32 && c<127) ||
           alias.IndexOfAny(new[]{'%','!','"','<','>','|'})>=0 || !Directory.Exists(alias) ||
           !Preferences.SamePath(bin,alias))return null;
        CheckPath(alias);
        return Hex(Encoding.ASCII.GetBytes(alias));
    }
    internal static string EncodedPath(string bin){return PathForCodePage(bin,Encoding.Default);}
    internal static string PathForCodePage(string bin,Encoding ansi){
        if(bin.All(c=>c<128))return Placeholder;
        byte[] bytes=ansi.GetBytes(bin);
        if(ansi.GetString(bytes)==bin)return Hex(bytes); // exact historical 0.1.3 representation
        string alias=VerifiedAlias(bin);
        Require(alias!=null,"当前系统无法表示游戏路径，且没有可验证的短路径。请通过 Steam 将游戏移至英文目录。");
        return alias;
    }
    static bool Matches(string file,Row row,string encoded){
        if(!File.Exists(file))return false;
        if(row.Key!=Lua || encoded==Placeholder)
            return new FileInfo(file).Length==row.Size && Sum(file)==row.Hash;
        if(new FileInfo(file).Length!=row.Size+encoded.Length-Placeholder.Length)return false;
        byte[] raw=File.ReadAllBytes(file);
        var strict=new UTF8Encoding(false,true);
        return Sum(strict.GetBytes(strict.GetString(raw).Replace(encoded,Placeholder)))==row.Hash;
    }
    const string GameHash="946bba89314d1f614a43485856f6e00beb265fbbbdf9d256a7e96c80e745c76c";
    static readonly string[] Transient={"ue4ss/UE4SS.log","ue4ss/Mods/YijianAudition/auto.txt",
        "ue4ss/Mods/YijianAudition/voice_state.tsv","ue4ss/Mods/YijianAudition/dialogue_events.jsonl"};
    static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    sealed class Row {
        internal string Key,Hash;
        internal long Size;
        internal string Bundle {get{return Key.StartsWith("YijianVoice/audio/")?"voices-"+Hash[0]+".bin":"core.bin";}}
    }
    static void Require(bool ok,string msg){if(!ok)throw new InvalidDataException(msg);}
    static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();}
    static string Sum(byte[] data){using(var h=SHA256.Create())return Hex(h.ComputeHash(data));}
    static string Sum(string path){using(var h=SHA256.Create())using(var s=File.OpenRead(path))return Hex(h.ComputeHash(s));}
    static string PathAt(string dir,string key){
        string result=Path.GetFullPath(Path.Combine(dir,key.Replace('/','\\')));
        Require(result.StartsWith(dir.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase),"目录无效");
        return result;
    }
    static bool Exists(string p){return File.Exists(p)||Directory.Exists(p);}
    static void CheckLink(string path){
        if(Exists(path))Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"遇到目录链接，操作已取消");
    }
    static void CheckPath(string path){
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)) CheckLink(p);
    }
    static Dictionary<string,Row> Parse(byte[] data){
        var rows=new Dictionary<string,Row>(CI);
        if(data==null)return rows;
        string[] lines=Encoding.UTF8.GetString(data).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
        Require(lines.Length>3 && lines[0].StartsWith("YijianVoice\t"),"资源版本清单无效");
        foreach(string l in lines.Skip(1)){
            string[] f=l.Split('\t');
            Require(f.Length==3 && Regex.IsMatch(f[0],"^[a-f0-9]{64}$") && Regex.IsMatch(f[2],
                @"^(dwmapi\.dll|(?:ue4ss|YijianVoice)/(?:[a-zA-Z0-9_-]+/)*[a-zA-Z0-9_-]+\.[a-zA-Z0-9_-]+|ue4ss/LICENSE)$"),"文件清单异常");
            var item=new Row{Key=f[2],Size=Int64.Parse(f[1]),Hash=f[0]};
            Require(item.Size>=0 && item.Size<=536870912 && item.Key!=Receipt,"文件清单大小异常");
            rows.Add(item.Key,item);
        }
        Require(rows.ContainsKey(Proxy) && rows.ContainsKey("YijianVoice/Player.exe") && rows.ContainsKey("ue4ss/Mods/YijianAudition/Scripts/main.lua"),"组件缺失");
        rows.Add(Receipt,new Row{Key=Receipt,Hash=Sum(data),Size=data.LongLength});
        return rows;
    }
    internal static byte[] Embedded(string name){
        using(Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){
            if(s==null)return null;
            using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}
        }
    }
    internal static bool RunningAt(string exe){
        bool found=false;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))using(p){
            try {if(Preferences.SamePath(exe,p.MainModule.FileName))found=true;}
            catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        return found;
    }
    static void NoGame(string bin){
#if !TEST
        if(RunningAt(PathAt(bin,"YijianVoice/Settings.exe")))
            throw new IOException("请先关闭这个游戏目录的配音设置窗口，再重试。");
        if(RunningAt(PathAt(bin,"YijianVoice/Player.exe")))
            throw new IOException("请先退出游戏，等待配音播放器关闭后再重试。");
        foreach(var name in new[]{Preferences.Game,"JH","YijianVoice-Auto","YijianVoice-Auto2","YijianVoice-Auto21"}){
            var found=Process.GetProcessesByName(name);foreach(var p in found)p.Dispose();
            if(found.Length!=0)throw new IOException("请先退出游戏和配音播放器。");
        }
#endif
    }
    static void MakeParent(string target) {
        Directory.CreateDirectory(Path.GetDirectoryName(target));
    }
    static void Move(string from,string to){
        MakeParent(to);File.Move(from,to);
    }
    static void Unpack(ZipArchiveEntry entry,Row row,string file) {
        Require(entry.Length==row.Size,"文件大小不符，请重新解压测试包。");
        MakeParent(file);
        using(var input=entry.Open())
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536))
        using(var hash=SHA256.Create()){
            var b=new byte[65536];int n;long total=0;
            while((n=input.Read(b,0,b.Length))>0){
                total+=n;Require(total<=row.Size,"解压数据超出预期");
                hash.TransformBlock(b,0,n,b,0);
                output.Write(b,0,n);
            }
            hash.TransformFinalBlock(b,0,0);
            Require(total==row.Size && Hex(hash.Hash)==row.Hash,"资源校验失败，请重新下载。");
        }
    }
    static void Prune(string baseDir,IEnumerable<string> paths) {
        var folders=new HashSet<string>(CI);
        foreach(string key in paths) {
            string d=Path.GetDirectoryName(PathAt(baseDir,key));
            while(d!=null && !CI.Equals(d,baseDir) && d.StartsWith(baseDir+"\\",StringComparison.OrdinalIgnoreCase)){
                folders.Add(d);d=Path.GetDirectoryName(d);
            }
        }
        foreach(string folder in folders.OrderByDescending(p=>p.Length)){
            try {
                if(Directory.Exists(folder) && (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0)Directory.Delete(folder,false);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    static void Clean(string dir,IEnumerable<string> files) {
        if(!Directory.Exists(dir))return;
        foreach(string k in files){
            string p=PathAt(dir,k);
            if(File.Exists(p)){CheckPath(p);File.Delete(p);}
        }
        Prune(dir,files);
        Directory.Delete(dir,false);
    }
    static bool Same(Dictionary<string,Row> other, Row r){
        Row x;return other.TryGetValue(r.Key,out x) && x.Hash==r.Hash && x.Size==r.Size;
    }
    internal static void Run(string root,string media,byte[] manifest,byte[] previous,bool remove,Action<int> progress,byte[] compatible=null){
        bool owner;
        using(var mutex=new Mutex(true,@"Local\YijianVoiceSetup_1876890",out owner)){
            if(!owner)throw new IOException("另一项安装操作尚未结束。");
            Apply(root,media,manifest,previous,remove,progress,compatible??Embedded("compatible"));
            GC.KeepAlive(mutex);
        }
    }
    static void Apply(string root,string media,byte[] manifest,byte[] previous,bool remove,Action<int> progress,byte[] compatible){
        string bin=Path.GetFullPath(Path.Combine(root,Preferences.Tail));
        string game=PathAt(bin,Preferences.Game+".exe");
        CheckPath(game);
        NoGame(bin);
        Require(File.Exists(game),"没有找到游戏，请重新选择目录。");
#if TEST
        Require(bin.StartsWith(Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sandbox"))+"\\",StringComparison.OrdinalIgnoreCase) &&
            File.ReadAllText(game)=="ISOLATED TEST","只准在测试副本执行");
#else
        if(!remove)Require(Sum(game)==GameHash,"当前游戏版本未经验证。请使用与 Steam 1.24.32 测试版本匹配的安装包。");
#endif
        Require(bin.Length<=127 && bin.IndexOfAny(new[]{'%','!','\r','\n'})<0,"请使用路径较短且不含 % 或 ! 的游戏库。");
        string encoded=EncodedPath(bin);
        var current=Parse(manifest);
        var baseline=Parse(previous);
        var empty=new Dictionary<string,Row>(CI);
        var next=remove?empty:current;
        string receipt=PathAt(bin,Receipt);
        CheckPath(receipt);
        bool installed=File.Exists(receipt);
        string digest=installed?Sum(receipt):"";
        // Only a second complete, build-verified embedded receipt can select a different baseline.
        if(installed && !remove && previous!=null && compatible!=null && digest==Sum(compatible))
            baseline=Parse(compatible);
        if(installed && digest==current[Receipt].Hash)baseline=current;
#if STANDARD
        else if(installed)Require(!remove && baseline.Count>0 && digest==baseline[Receipt].Hash,"版本不匹配。此程序仅适用于 "+Edition.Version.Replace("-lite","")+" 标准版。切换版本前，请用当前已安装版本的卸载程序移除原配音。");
#else
        else if(installed)Require(!remove && baseline.Count>0 && digest==baseline[Receipt].Hash,"版本不匹配，请使用对应版本的更新或卸载程序。");
#endif
        else {
            if(remove)throw new IOException("本目录没有此版本的安装记录。");
            Require(baseline.Count==0,"未找到所需基础版本，请先安装完整包。");
            foreach(var key in new[]{Proxy,Proxy+".YijianAudition-off","ue4ss","YijianVoice"})
                Require(!Exists(PathAt(bin,key)),"已有其他配音桥或 UE4SS，请先处理冲突。未覆盖现有文件。");
        }
        // Check the installed bridge before walking the audio tree. After a
        // locale change accept only our own verified alias of this very folder.
        string installedCode=encoded;
        if(baseline.ContainsKey(Lua)){
            string path=PathAt(bin,Lua);
            CheckPath(path);
            if(!Matches(path,baseline[Lua],encoded)){
                string alias=encoded==Placeholder?null:VerifiedAlias(bin);
                Require(alias!=null && alias!=encoded && Matches(path,baseline[Lua],alias),
                    "配音桥或游戏路径与安装记录不符，已保留原件。\n"+Lua);
                installedCode=alias;
            }
        }
        var changed=next.Values.Where(x=>!Same(baseline,x)).ToList();
#if EASY_MEDIA
        var source=new PackMedia(media);
#endif
        if(!remove && changed.Count>0){
            foreach(string bundle in changed.Where(x=>x.Key!=Receipt).Select(x=>x.Bundle).Distinct(CI))
#if EASY_MEDIA
                source.Check(bundle);
#else
                Require(File.Exists(Path.Combine(media,bundle)),"请先完整解压压缩包，保留“资源”目录。缺少 "+bundle);
#endif
            Require(new DriveInfo(Path.GetPathRoot(bin)).AvailableFreeSpace>changed.Sum(r=>r.Size)+128L*1024*1024,"游戏盘可用空间不足。");
        }
        // A small update spends most of its time verifying the existing WAVs.
        int verified=remove?58:!installed?0:changed.Count<100?74:22;
        var all=baseline.Keys.Union(next.Keys,CI).Concat(Transient).ToArray();
        var dirs=new HashSet<string>(CI);
        foreach(var k in all) {
            string path=PathAt(bin,k);
            if(dirs.Add(Path.GetDirectoryName(path)))CheckPath(Path.GetDirectoryName(path));
            CheckLink(path);
            if(next.ContainsKey(k) && !baseline.ContainsKey(k))Require(!Exists(path),"发现同名文件，安装已取消。");
        }
        int counter=0;
        foreach(var r in baseline.Values) {
            string p=PathAt(bin,r.Key);
            Require(Matches(p,r,installedCode),
                "已安装文件被改动，已停止以保留原件。\n"+r.Key);
            if((++counter%100)==0)progress(counter*verified/baseline.Count);
        }
        if(!remove && installed && digest==current[Receipt].Hash){progress(100);return;}
        if(verified>0)progress(verified);
        var old=baseline.Values.Where(x=>!Same(next,x)).Select(x=>x.Key).ToList();
        if(remove)old.AddRange(Transient.Where(x=>File.Exists(PathAt(bin,x))));
        if(!remove)Require(new DriveInfo(Path.GetPathRoot(bin)).AvailableFreeSpace>changed.Sum(r=>r.Size)+128L*1024*1024,"游戏盘可用空间不足。");
        string stage=PathAt(bin,".yj-"+Guid.NewGuid().ToString("N").Substring(0,12));
        string fresh=Path.Combine(stage,"n"),stash=Path.Combine(stage,"b");
        Require(!Exists(stage),"临时目录冲突");
        var saved=new List<string>();var added=new List<string>();
        bool commit=false,rollbackOk=true;
        int start=verified;
        try {
            Directory.CreateDirectory(stage);
            if(!remove) {
                int count=0;
                foreach(var bundle in changed.Where(x=>x.Key!=Receipt).GroupBy(x=>x.Bundle)){
                    var expected=bundle.ToDictionary(x=>x.Key,CI);
#if EASY_MEDIA
                    using(var zip=source.Open(bundle.Key)){
#else
                    string file=Path.Combine(media,bundle.Key);
                    Require(File.Exists(file),"请完整解压下载包，保留“资源”文件夹。");
                    using(var zip=ZipFile.OpenRead(file)){
#endif
                        Require(zip.Entries.Count==expected.Count,"资源分包与版本不符。");
                        foreach(var entry in zip.Entries){
                            Row row;
                            if(!expected.TryGetValue(entry.FullName,out row) || !expected.Remove(entry.FullName))throw new InvalidDataException("资源包内有未知文件。");
                            Unpack(entry,row,PathAt(fresh,row.Key));
                            if(row.Key==Lua && encoded!=Placeholder){
                                string script=PathAt(fresh,row.Key);
                                File.WriteAllText(script,File.ReadAllText(script).Replace(Placeholder,encoded),new UTF8Encoding(false));
                                Require(Matches(script,row,encoded),"游戏路径适配失败");
                            }
                            if(++count%40==0)progress(start+count*(78-start)/changed.Count);
                        }
                        Require(expected.Count==0,"分包缺少资源");
                    }
                }
                MakeParent(PathAt(fresh,Receipt));
                File.WriteAllBytes(PathAt(fresh,Receipt),manifest);
            }
            NoGame(bin);
            CheckPath(game);
            Require(EncodedPath(bin)==encoded && (installedCode==encoded || VerifiedAlias(bin)==installedCode),
                "游戏目录或短路径已变更，操作已停止。");
            int step=0,lower=remove?58:78;
            Action pulse=()=>{if(++step%80==0)progress(lower+(99-lower)*step/Math.Max(1,changed.Count+old.Count));};
            foreach(string k in old.OrderBy(k=>k==Proxy?0:k==Receipt?2:1)){
                Move(PathAt(bin,k),PathAt(stash,k));saved.Add(k);pulse();
            }
            foreach(Row r in changed.OrderBy(r=>r.Key==Proxy?2:r.Key==Receipt?1:0)){
                Move(PathAt(fresh,r.Key),PathAt(bin,r.Key));added.Add(r.Key);pulse();
            }
            commit=true;
        } catch {
            try {
                for(int i=added.Count-1;i>=0;i--)Move(PathAt(bin,added[i]),PathAt(fresh,added[i]));
                for(int i=saved.Count-1;i>=0;i--)Move(PathAt(stash,saved[i]),PathAt(bin,saved[i]));
                Prune(bin,added);
            } catch(Exception e){rollbackOk=false;throw new IOException("文件被占用，已保留恢复副本。\n"+stage,e);}
            throw;
        } finally {
            if(commit || rollbackOk){
                Clean(fresh,changed.Select(x=>x.Key));
                Clean(stash,old);
                if(Directory.Exists(stage))Directory.Delete(stage,false);
            }
        }
        Prune(bin,old);
#if !TEST
        try {
            Directory.CreateDirectory(Preferences.Local);
            if(!remove)Preferences.Put(Preferences.Location,root);
            else if(CI.Equals(Preferences.Get(Preferences.Location),root)){
                foreach(string leaf in new[]{"location.txt","dialogue-volume.txt","dialogue-volume-v2.txt","speed.txt","theme.txt","player.log"})File.Delete(Path.Combine(Preferences.Local,leaf));
                if(!Directory.EnumerateFileSystemEntries(Preferences.Local).Any())Directory.Delete(Preferences.Local,false);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
#endif
        progress(100);
    }
}
