using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

internal static partial class Compat {
    static readonly string[] Transient={"ue4ss/UE4SS.log","ue4ss/Mods/YijianAudition/dialogue_events.jsonl"};
    const string OldAck="ue4ss/Mods/YijianAudition/voice_state.tsv",OldSwitch="ue4ss/Mods/YijianAudition/auto.txt";
    // Only migrate exact app-owned v0.1.7/8 records. Unknown files stay in place.
    static IEnumerable<FileRow> RetiredFiles(string bin){
        foreach(var k in new[]{OldAck,OldSwitch}){
            string p=At(bin,k);
            if(!Exists(p))continue;
            Safe(p);
            if(Directory.Exists(p)||new FileInfo(p).Length>512)continue;
            byte[] b=Disk(bin,k,512);
            string text=System.Text.Encoding.ASCII.GetString(b);
            if(k==OldSwitch ? (text=="1"||text=="0") :
                Regex.IsMatch(text,@"\A[0-9a-f]+-[0-9a-f]+-[0-9a-f]+-[0-9]+-[0-9]+\t[0-9a-f]{32}\t[0-9]+\t[0-9]+\t(?:PLAY|DONE|BLOCK|CANCEL)\t[\w.-]+\t[\w.-]+\z"))
                yield return new FileRow(k,b);
        }
    }
    static void CheckStream(Stream f,Stream output,FileRow r,byte[] buffer,CancellationToken token){
        using(var h=SHA256.Create()){
            int n;long size=0;
            while((n=f.Read(buffer,0,buffer.Length))>0){
                token.ThrowIfCancellationRequested();
                size+=n;Require(size<=r.Size,"文件超出清单大小。");
                h.TransformBlock(buffer,0,n,buffer,0);
                if(output!=null)output.Write(buffer,0,n);
            }
            h.TransformFinalBlock(buffer,0,0);
            Require(size==r.Size&&Hex(h.Hash)==r.Hash,"校验失败，已保留原件。\r\n"+r.Key);
        }
    }
    static void Verify(string bin,FileRow r,byte[] buffer,CancellationToken token){
        var path=At(bin,r.Key);
        Safe(path);
        if(r.LegacyAnsi!=null){
            // Only normalize the one installation-specific path field, then require the approved digest.
            string text=Utf.GetString(Disk(bin,r.Key,65536));
            string prefix="local encoded_bin = \"", field=prefix+r.LegacyAnsi+"\"";
            int i=text.IndexOf(field,StringComparison.Ordinal);
            Require(i>=0 && i==text.LastIndexOf(field,StringComparison.Ordinal),"旧字幕脚本路径与当前安装不符。");
            byte[] normalized=Utf.GetBytes(text.Replace(field,prefix+Placeholder+"\""));
            using(var f=new MemoryStream(normalized))CheckStream(f,null,r,buffer,token);
            return;
        }
        using(var f=File.OpenRead(path))CheckStream(f,null,r,buffer,token);
    }
    static bool Same(FileRow r,Plan other){
        FileRow x;return other!=null && other.Files.TryGetValue(r.Key,out x) && x.Hash==r.Hash && x.Size==r.Size;
    }
    static void EnsureParent(string file){
        string p=Path.GetDirectoryName(file);
        var pending=new Stack<string>();
        while(!Exists(p)){pending.Push(p);p=Path.GetDirectoryName(p);}
        Safe(p);
        while(pending.Count!=0){p=pending.Pop();Directory.CreateDirectory(p);Regular(p);}
    }
    static void MoveOne(string a,string b){
        Regular(a);Require(!Exists(b),"存在同名文件，已取消覆盖。");
        EnsureParent(b);
        if(Directory.Exists(a))Directory.Move(a,b);else File.Move(a,b);
    }
    static void Prune(string bin,IEnumerable<string> keys){
        var dirs=new HashSet<string>(CI);
        foreach(var key in keys){
            string path=Path.GetDirectoryName(At(bin,key));
            while(!CI.Equals(path,bin)&&dirs.Add(path))path=Path.GetDirectoryName(path);
        }
        foreach(string p in dirs.OrderByDescending(x=>x.Length)){
            try{if(Directory.Exists(p)){Safe(p);Directory.Delete(p,false);}}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    // Only clean our random staging tree. Do not follow links or remove unexpected files.
    static void Clean(string root,string dir,HashSet<string> paths){
        Safe(dir);
        foreach(string p in Directory.EnumerateFileSystemEntries(dir)){
            Regular(p);
            if(Directory.Exists(p))Clean(root,p,paths);
            else{
                string rel=p.Substring(root.Length+1).Replace('\\','/');
                Require((rel.StartsWith("n/")||rel.StartsWith("b/"))&&paths.Contains(rel.Substring(2)),
                    "暂存目录包含其他文件，已停止清理。");
                File.Delete(p);
            }
        }
        Directory.Delete(dir,false);
    }
    static void CheckOwned(string bin,string path,HashSet<string> owned,CancellationToken token){
        token.ThrowIfCancellationRequested();
        Regular(path);
        string key=path.Substring(bin.Length+1).Replace('\\','/');
        if(Directory.Exists(path)){
            Require(!owned.Contains(key)&&!key.Contains("."),"出现同名目录，已停止。");
            foreach(string p in Directory.EnumerateFileSystemEntries(path))CheckOwned(bin,p,owned,token);
        }else Require(owned.Contains(key),"检测到其他文件，已保留。请先移出该文件。\r\n"+key);
    }
    sealed class Tx {
        readonly Stack<KeyValuePair<string,string>> log=new Stack<KeyValuePair<string,string>>();
        internal void Move(string src,string dest){
            MoveOne(src,dest);log.Push(new KeyValuePair<string,string>(dest,src));
#if FIXTURE
            if(log.Count==FailAt)throw new IOException("simulate move failure");
#endif
        }
        internal void Revert(){while(log.Count!=0){var e=log.Pop();MoveOne(e.Key,e.Value);}}
    }
#if FIXTURE
    internal static int FailAt;
#endif
    static void InstallTransaction(string bin,Plan old,Plan next,Software sw,Bundle source,Job job,string checkedHash,
        string ansi,Action<int> progress,CancellationToken token){
        bool fresh=old==null, remove=next==null,voice=job==Job.Replace;
        var before=fresh?new List<FileRow>():old.Files.Values.Where(x=>!Same(x,next)).ToList();
        var after=remove?new List<FileRow>():next.Files.Values.Where(x=>!Same(x,old)).ToList();
        if(voice)Require(before.Concat(after).All(x=>IsData(x.Key)||x.Key==Receipt||x.Key==Stamp||x.Key==Index),"语音更新不能修改软件。");
        if(job==Job.Upgrade){
            Require(!before.Any(x=>IsData(x.Key)&&x.Key!=Guard)&&!after.Any(x=>IsData(x.Key)),"单独升级软件不能替换语音。");
            if(old.State.LegacyGuard)before.AddRange(RetiredFiles(bin));
        }
        var owned=new HashSet<string>(before.Concat(after).Select(r=>r.Key),CI);
        if(remove)owned.UnionWith(Transient);
        long bytes=after.Sum(r=>r.Size);
        if(!remove)Require(new DriveInfo(Path.GetPathRoot(bin)).AvailableFreeSpace>bytes+384L*1024*1024,
            "游戏盘可用空间不足，请至少预留 "+Math.Ceiling((bytes+384L*1024*1024)/1073741824.0)+" GB。");
        byte[] buf=new byte[65536];
        if(!fresh){
            int count=0,last=4;
            var check=old.Files.Values.Where(r=>remove||!r.Key.StartsWith("YijianVoice/audio/",StringComparison.Ordinal)||!Same(r,next)).ToList();
            if(remove)foreach(string root in Roots)if(Exists(At(bin,root)))CheckOwned(bin,At(bin,root),owned,token);
            foreach(var r in check){
                token.ThrowIfCancellationRequested();
                if(!remove || Exists(At(bin,r.Key)))Verify(bin,r,buf,token);
                int now=4+(++count)*(remove?92:16)/check.Count;
                if(now!=last){progress(now);last=now;}
            }
        }
        token.ThrowIfCancellationRequested();
        string stage=At(bin,".ys"+Guid.NewGuid().ToString("N").Substring(0,12)),n=At(stage,"n"),b=At(stage,"b");
        Require(!Exists(stage),"暂存目录冲突，请重试。");
        var tx=new Tx();
        bool keep=false,committed=false;
        Directory.CreateDirectory(stage);
        try{
            Safe(stage);
            if(!remove){
                int from=fresh?4:20,last=from;
                long done=0;
                var dirs=new HashSet<string>(CI);
                Action<FileRow,Stream> write=(r,input)=>{
                    token.ThrowIfCancellationRequested();
                    string p=At(n,r.Key);
                    if(dirs.Add(Path.GetDirectoryName(p)))EnsureParent(p);
                    using(var dest=new FileStream(p,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536))CheckStream(input,dest,r,buf,token);
                    done+=r.Size;
                    int now=from+(int)(done*(94-from)/Math.Max(bytes,1));
                    if(last!=now){last=now;progress(now);}
                };
                foreach(var r in after.Where(r=>!IsData(r.Key))){
                    using(var input=new MemoryStream(r.Payload??sw.Payload(r)))write(r,input);
                }
                if(source!=null)source.Send(after.Where(r=>IsData(r.Key)),write);
                next.Lib.CheckRoutes(Disk(after.Any(r=>r.Key==Routes)?n:bin,Routes,32*1024*1024));
                if(!fresh)foreach(var r in after)if(!old.Files.ContainsKey(r.Key))
                    Require(!Exists(At(bin,r.Key)),"发现同名文件，请先核对。\r\n"+r.Key);
            }
            progress(97);token.ThrowIfCancellationRequested();
            Safe(bin);Idle(bin);
            Require(Code(bin)==ansi,"游戏路径已变化。");
            if(fresh){Empty(bin);Require(Inspect(bin)==checkedHash,"安装期间游戏版本已变化。");}
            else foreach(var r in before.Where(r=>!r.Key.StartsWith("YijianVoice/audio/",StringComparison.Ordinal)))
                if(!remove||Exists(At(bin,r.Key)))Verify(bin,r,buf,token);
            token.ThrowIfCancellationRequested();
            progress(99);
            if(fresh)foreach(string root in Roots)tx.Move(At(n,root),At(bin,root));
            else if(remove){
                foreach(string root in Roots.Reverse()){
                    if(Exists(At(bin,root)))tx.Move(At(bin,root),At(b,root));
                }
            }else{
                foreach(var r in before.OrderBy(x=>x.Key==Proxy?0:1))tx.Move(At(bin,r.Key),At(b,r.Key));
                foreach(var r in after.OrderBy(x=>x.Key==Proxy?2:x.Key==Receipt?1:0))tx.Move(At(n,r.Key),At(bin,r.Key));
            }
            committed=true;
        }catch{
            try{tx.Revert();}
            catch(Exception e){keep=true;throw new IOException("文件占用，已保留恢复目录。\r\n"+stage,e);}
            throw;
        }finally{
            if(!keep){
                if(committed && !remove)Prune(bin,before.Where(r=>!next.Files.ContainsKey(r.Key)).Select(r=>r.Key));
                try{Clean(stage,stage,owned);}catch(Exception ex){
                    throw new IOException((committed?"变更已经生效，":"操作中止，")+"暂存目录需要检查。\r\n"+stage,ex);
                }
            }
        }
    }
}
