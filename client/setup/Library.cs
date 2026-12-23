using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Globalization;

internal static partial class Compat {
    internal const string Version="0.1.9";
    const string StdOld="8fc9f22251f4b971bb5e62ac284acb196d62c06a03ad4c008fbfbd5fb668f8f3",
        HdOld="bc033b0a651bee59edddfb4f9f081ace78b895db1fbf82ac94be915e5ab37003",
        StdData="8d40d6f2346af43336c6345783af99fe3be552b6e47c92100dd64595e34fdfd7",
        HdData="62d2625bb71cdfb6d2f11730c52bd74b4e8915e93483a1ee560c57fc9c38f56d",
        GuardDigest="2b421ad162d7cfc9543fa26bc62f9634f2818b0b2b46b2e5422404c17ed896c4",
        LayoutDigest="2b4a1c5d2fe79870940c4e493827765bc8e4df51eff3d10a143f3d4de8d9426b";
    static readonly Regex Digest=new Regex(@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant);
    static readonly Regex Tag=new Regex(@"\A[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}(?:-[a-z0-9]{1,16})?\z");
    static string AudioPath(string h,bool opus){return "YijianVoice/audio/"+h.Substring(0,2)+"/"+h+(opus?".opus":".wav");}
    static bool IsData(string path){return path==Guard || path==Routes || path==Qing || path.StartsWith("YijianVoice/audio/",StringComparison.Ordinal);}
    static byte[] Read(ZipArchiveEntry e,int limit){
        Require(e!=null&&e.Length<=limit&&e.Length>=0,"压缩包中的清单或组件缺失，或长度异常。");
        using(var r=new BinaryReader(e.Open())){
            byte[] b=r.ReadBytes((int)e.Length);
            Require(b.Length==e.Length && r.BaseStream.ReadByte()==-1,"压缩包长度不符。");return b;
        }
    }
    static byte[] Disk(string bin,string key,int limit){
        string file=At(bin,key);Safe(file);
        using(var f=File.OpenRead(file)){
            Require(f.Length<=limit,"已有安装记录长度异常。");
            using(var r=new BinaryReader(f)){return r.ReadBytes((int)f.Length);}
        }
    }
    sealed class FileRow{
        internal string Hash,Key,LegacyAnsi;
        internal long Size;
        internal byte[] Payload;
        internal FileRow(string key,byte[] data){Key=key;Payload=data;Size=data.LongLength;Hash=Sum(data);}
        internal FileRow(string line){
            string[] f=line.Split('\t');
            Require(f.Length==3 && Digest.IsMatch(f[0]) && Int64.TryParse(f[1],NumberStyles.None,CultureInfo.InvariantCulture,out Size)
                && Size>=0 && Size<536870912,"清单中存在无效记录。");
            Hash=f[0];Key=f[2];
        }
    }
    sealed class Software:IDisposable {
        readonly ZipArchive zip;
        internal Software(){zip=new ZipArchive(new MemoryStream(Data("program")),ZipArchiveMode.Read);}
        internal byte[] Get(string key){return Read(zip.GetEntry(key),32*1024*1024);}
        internal byte[] Payload(FileRow row){
            var b=Get("payload/"+row.Hash);
            Require(b.Length==row.Size&&Sum(b)==row.Hash,"软件组件校验失败。");
            return b;
        }
        public void Dispose(){zip.Dispose();}
    }
    sealed class Library {
        internal readonly string Tier,Name,DigestValue;
        internal readonly byte[] Manifest;
        internal readonly Dictionary<string,FileRow> Rows=new Dictionary<string,FileRow>(StringComparer.Ordinal);
        internal Library(byte[] index){
            Manifest=index;DigestValue=Sum(index);
            var lines=Utf.GetString(index).Split('\n');
            var header=lines[0].Split('\t');
            Require(header.Length==3 && header[0]=="YijianVoiceData" && Tag.IsMatch(header[1]) &&
                (header[2]=="standard"||header[2]=="lossless"),"请选择逸剑国语配音语音库。");
            Name=header[1];Tier=header[2];
            if(Name=="0.1.7")Require(DigestValue==(Tier=="standard"?StdData:HdData),"0.1.7 语音清单与核准版本不符。");
            foreach(var line in lines.Skip(1)){
                if(line=="")continue;
                var r=new FileRow(line);
                Require(r.Key==Routes || r.Key==Qing || r.Key==Guard || (r.Size>0&&
                        (r.Key==AudioPath(r.Hash,false) || (Tier=="standard" && r.Key==AudioPath(r.Hash,true)))),"语音包内包含未许可的文件。");
                Rows.Add(r.Key,r);
            }
            // Original manifests list a legacy table. It is never installed in 0.1.9.
            Require(Rows.ContainsKey(Routes)&&Rows.ContainsKey(Qing)&&(!Rows.ContainsKey(Guard)||Rows[Guard].Hash==GuardDigest)&&
                Rows[Routes].Size<32*1024*1024 && Rows[Qing].Size<1024*1024 && Rows.Count<=44189 && Rows.Count>=3,
                "语音库与本版的剧情映射不匹配。");
        }
        internal static Library FromOriginal(byte[] catalog){
            string h=Sum(catalog);Require(h==StdOld||h==HdOld,"仅可从原版 0.1.7 正式版或独立兼容版升级，请使用相应安装器核对。");
            return FromLines(h==StdOld,Utf.GetString(catalog).Split('\n').Skip(1).Where(l=>l!=""));
        }
        internal static Library FromLines(bool lite,IEnumerable<string> lines){
            string text="YijianVoiceData\t0.1.7\t"+(lite?"standard":"lossless")+"\n"+
                String.Join("\n",lines.Where(l=>IsData(l.Split('\t')[2])).OrderBy(l=>l,StringComparer.Ordinal))+"\n";
            return new Library(Utf.GetBytes(text));
        }
        internal byte[] StampData(bool omitGuard){
            return Utf.GetBytes("routes_sha256\t"+Rows[Routes].Hash+"\nguard_sha256\t"+(omitGuard?"-":Rows[Guard].Hash)+
                "\nqingxu_sha256\t"+Rows[Qing].Hash+"\nowners\t44186\nroutes\t87087\n");
        }
        // Data-only revisions may replace clips/intervals, never redirect owners or change the scene graph.
        internal void CheckRoutes(byte[] raw){
            Require(Sum(raw)==Rows[Routes].Hash,"字幕映射校验失败。");
            var keys=new List<string>();
            var owners=new Dictionary<string,string>();
            var used=new HashSet<string>();
            using(var input=new StringReader(Utf.GetString(raw))){
                string line;
                while((line=input.ReadLine())!=null){
                    string[] f=line.Split('\t');
                    Require(keys.Count<87087 && (f.Length==1 || f.Length==7)&&Digest.IsMatch(f[0]),"字幕格式无效。");
                    if(f.Length==1){keys.Add(f[0]+"\n");continue;}
                    keys.Add(f[0]+"\t"+f[1]+"\t"+f[2]+"\n");
                    int start=0,end=0;
                    string path="YijianVoice/"+f[3];
                    Require(Digest.IsMatch(f[6]) && Rows.ContainsKey(path) && Rows[path].Hash==f[6] &&
                        path==AudioPath(f[6],f[3].EndsWith(".opus",StringComparison.Ordinal)) &&
                        Int32.TryParse(f[4],out start) && Int32.TryParse(f[5],out end) &&
                        start>=0 && start<end && (!path.EndsWith(".opus")||(start==0&&end<=120*44100)),"字幕引用了无效音频或切片。");
                    string prior,range=f[6]+"\t"+f[4]+"\t"+f[5];
                    Require(!owners.TryGetValue(f[2],out prior)||prior==range,"同一编号有冲突的音频区间。");
                    owners[f[2]]=range;used.Add(path);
                }
            }
            keys.Sort(StringComparer.Ordinal);
            Require(owners.Count==44186 && keys.Count==87087 && used.Count==Rows.Count-(Rows.ContainsKey(Guard)?3:2) &&
                Sum(Utf.GetBytes(String.Concat(keys)))==LayoutDigest,"这份语音库需要配套的新版软件。");
        }
    }
    sealed class Bundle:IDisposable{
        internal Library Lib;
        readonly Media old;
        readonly ZipArchive zip;
        readonly string folder;
        readonly Dictionary<string,ZipArchiveEntry> entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);
        readonly CancellationToken token;
        internal Bundle(string path, Software sw,CancellationToken cancel){
            token=cancel;token.ThrowIfCancellationRequested();
            try{
                Require(!String.IsNullOrWhiteSpace(path),"请先选择语音库。");
                path=Path.GetFullPath(path.Trim().Trim('"'));
                Require(Regex.IsMatch(path,@"\A[A-Za-z]:\\")&&path.IndexOf(':',2)<0,"请选择本地文件。");
                Safe(path);
                if(File.Exists(path) && path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)){
                    zip=ZipFile.OpenRead(path);
                    var e=zip.GetEntry("voice.tsv");
                    if(e!=null){
                        Lib=new Library(Read(e,12*1024*1024));
                        Require(zip.Entries.Count<=Lib.Rows.Count+1,"语音包文件数量异常。");
                        foreach(var f in zip.Entries){
                            if(f==e)continue;
                            Require(Lib.Rows.ContainsKey(f.FullName)&&Lib.Rows[f.FullName].Size==f.Length,"压缩包包含无关或损坏文件。");
                            entries.Add(f.FullName,f);
                        }
                    }else {zip.Dispose();zip=null;}
                }else if(Directory.Exists(path)&&File.Exists(At(path,"voice.tsv"))){
                    folder=path;Lib=new Library(Disk(path,"voice.tsv",12*1024*1024));
                }
                if(Lib==null){
                    old=new Media(path,null,cancel);
                    var lines=Utf.GetString(sw.Get(old.Lite?"STD.core":"HD.core")).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).ToList();
                    Action<string,ZipArchiveEntry> add=delegate(string k,ZipArchiveEntry f){
                        if(k=="core.bin")return;
                        string h=Path.GetFileNameWithoutExtension(f.FullName);
                        Require(Digest.IsMatch(h),"原包音频名称无效。");
                        lines.Add(h+"\t"+f.Length.ToString(CultureInfo.InvariantCulture)+"\t"+f.FullName);
                    };
                    ScanOriginal(add);
                    Lib=Library.FromLines(old.Lite,lines);
                }
            }catch{Dispose();throw;}
        }
        void ScanOriginal(Action<string,ZipArchiveEntry> act){
            foreach(var n in new[]{"core.bin"}.Concat("0123456789abcdef".Select(c=>"voices-"+c+".bin"))){
                using(var z=old.Open(n))foreach(var e in z.Entries){token.ThrowIfCancellationRequested();act(n,e);}
            }
        }
        internal void Send(IEnumerable<FileRow> need,Action<FileRow,Stream> process){
            var todo=need.ToDictionary(r=>r.Key,StringComparer.Ordinal);
            if(old!=null){
                ScanOriginal(delegate(string name,ZipArchiveEntry e){
                    FileRow r;
                    if(!todo.TryGetValue(e.FullName,out r))return;
                    Require(e.Length==r.Size,"原版分包校验失败。");
                    using(var stream=e.Open())process(r,stream);
                    todo.Remove(e.FullName);
                });
            }else{
                foreach(var r in todo.Values.ToArray()){
                    token.ThrowIfCancellationRequested();
                    if(folder!=null){
                        string p=At(folder,r.Key);Safe(p);
                        using(var f=File.OpenRead(p))process(r,f);
                    }else{
                        ZipArchiveEntry e;
                        Require(entries.TryGetValue(r.Key,out e),"缺少所需语音。初装请选择完整语音库，增量包请核对起始版本。");
                        using(var f=e.Open())process(r,f);
                    }
                    todo.Remove(r.Key);
                }
            }
            Require(todo.Count==0,"语音包缺少所需文件。");
        }
        public void Dispose(){if(zip!=null)zip.Dispose();if(old!=null)old.Dispose();}
    }
}
