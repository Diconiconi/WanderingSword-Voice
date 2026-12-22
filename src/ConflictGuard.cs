using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Optional, standalone companion to installer 0.1.7. No patching or merging.
// The only destinations are fixed siblings of the original files on the same volume.
internal static class ConflictGuard {
    const string Proxy="dwmapi.dll", Mods="ue4ss", Folder="YJVoice-Backup";
    const string Record="original.sha256", Magic="WanderingSword-Voice/backup-1";
    const string ShippingHash="946bba89314d1f614a43485856f6e00beb265fbbbdf9d256a7e96c80e745c76c";
    static readonly string[] Names={Proxy,Mods};
    static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    internal sealed class Result {
        internal string Action,Message,Items="",Fingerprint="",Bin="";
        internal List<string> Move=new List<string>();
        internal Result(string action,string message){Action=action;Message=message;}
    }
    static void Need(bool condition,string why){if(!condition)throw new IOException(why);}
    // Missing files are expected. Denied access, bad paths and reparse points are not.
    static bool Present(string path,bool? directory=null){
        FileAttributes attr;
        try{attr=File.GetAttributes(path);}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
        Need((attr&FileAttributes.ReparsePoint)==0,"发现链接或挂载点，已停止。请使用实际游戏目录。");
        if(directory.HasValue)
            Need(((attr&FileAttributes.Directory)!=0)==directory.Value,"文件类型异常，请检查 "+Path.GetFileName(path));
        return true;
    }
    static string Hash(string p){
        using(var stream=File.OpenRead(p))using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    // Include relative names and empty directories. Never interpret a backup as a list of paths.
    static void AppendTree(BinaryWriter writer,string path,string relative,int depth,int extra){
        Need(depth<=80,"UE4SS 子目录过深，已停止。");
        Need(Present(path),"读取时文件发生变化，请重新检测。");
        bool folder=(File.GetAttributes(path)&FileAttributes.Directory)!=0;
        Need(path.Length+extra<(folder?248:260),"原框架的文件路径过长，无法安全备份或恢复。");
        writer.Write(relative);writer.Write(folder);
        if(!folder){writer.Write(Hash(path));return;}
        foreach(string child in Directory.GetFileSystemEntries(path).OrderBy(x=>x,StringComparer.Ordinal))
            AppendTree(writer,child,relative+"\\"+Path.GetFileName(child),depth+1,extra);
    }
    static string Fingerprint(string path,string name,bool saving=false){
        Need(Present(path,name==Mods),"找不到 "+name);
        using(var sha=SHA256.Create())
        using(var sink=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write))
        using(var writer=new BinaryWriter(sink,Encoding.UTF8)){
            AppendTree(writer,path,name,0,saving?Folder.Length+1:0);writer.Flush();sink.FlushFinalBlock();
            return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
        }
    }
    static void Idle(){
#if !CONFLICT_TEST
        foreach(var name in new[]{Preferences.Game,"JH","YijianVoice-Auto","YijianVoice-Auto2","YijianVoice-Auto21"}){
            var list=Process.GetProcessesByName(name);
            foreach(var p in list)p.Dispose();
            Need(list.Length==0,"请先退出游戏和配音程序，再重新检测。");
        }
#endif
    }
    static string CheckGame(string root,bool verifyVersion){
        Need(!String.IsNullOrWhiteSpace(root) && Regex.IsMatch(root,@"\A[A-Za-z]:[\\/]"),"请选择本机的 Wandering Sword 游戏目录。");
        string bin=Path.GetFullPath(Path.Combine(root,Preferences.Tail));
        Need(bin.IndexOf(':',2)<0 && new DriveInfo(Path.GetPathRoot(bin)).DriveType!=DriveType.Network,"请使用本机游戏目录。");
        string game=Path.Combine(bin,Preferences.Game+".exe");
#if CONFLICT_TEST
        string sandbox=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sandbox"))+"\\";
        Need(bin.StartsWith(sandbox,StringComparison.OrdinalIgnoreCase),"测试仅限隔离目录。");
#endif
        for(string path=bin;!String.IsNullOrEmpty(path);path=Path.GetDirectoryName(path))
            Need(Present(path,true),"请选择包含 Wandering_Sword 的游戏目录。");
        Need(Present(game,false),"未找到游戏主程序，请确认所选目录。");
#if CONFLICT_TEST
        Need(File.ReadAllText(game)=="ISOLATED TEST","测试仅限模拟游戏。");
#else
        if(verifyVersion){
            Need(bin.Length<=127 && bin.IndexOfAny(new[]{'%','!','\r','\n'})<0,"游戏路径过长或有特殊字符，当前安装器无法使用。");
            Need(Hash(game)==ShippingHash,"游戏版本与配音包不符，已停止。0.1.7 适用 Steam 1.24.32。");
        }
#endif
        return bin;
    }
    static string ReadRecord(string dir){
        var allowed=new HashSet<string>(Names,StringComparer.Ordinal){Record};
        foreach(string child in Directory.GetFileSystemEntries(dir))
            Need(allowed.Contains(Path.GetFileName(child)),"备份目录中有额外文件，已保留原件。");
        string path=Path.Combine(dir,Record);
        Need(Present(path,false) && new FileInfo(path).Length<=256,"找不到有效备份清单，已保留原件。");
        string data=File.ReadAllText(path,Encoding.ASCII);
        string[] s=data.Split('\n');
        Need(s.Length==3 && s[0]==Magic && (s[1]!="-" || s[2]!="-") &&
            s.Skip(1).All(h=>Regex.IsMatch(h,@"\A(?:[a-f0-9]{64}|-)\z")),"备份清单异常，请保留备份。");
        return data;
    }
    static void NoVoice(string bin){
        if(Present(Path.Combine(bin,"YijianVoice"))){
            bool receipt=Present(Path.Combine(bin,@"YijianVoice\installed.tsv"),false);
            throw new IOException(receipt?"配音已安装。恢复原 MOD 前，请先用对应版本的「卸载配音」。":
                "发现未登记的 YijianVoice 目录，请先核对旧配音文件。");
        }
        Need(!Present(Path.Combine(bin,Proxy+".YijianAudition-off")),"发现旧配音的停用文件，请先检查旧版备份。");
        Need(!Directory.EnumerateDirectories(bin,".yj-*").Any(),"发现未完成的配音安装，请先检查原安装目录。");
    }
    static Result Inspect(string root){
        string bin=CheckGame(root,false);
        Idle();NoVoice(bin);
        string dir=Path.Combine(bin,Folder);
        bool restore=Present(dir,true);
        string data=restore?ReadRecord(dir):null;
        string[] fields=restore?data.Split('\n'):new[]{Magic,"-","-"};
        var plan=new Result(restore?"restore":"backup",""){Bin=bin};
        var all=new List<string>();
        for(int i=0;i<Names.Length;i++){
            string name=Names[i],original=Path.Combine(bin,name),held=Path.Combine(dir,name);
            bool live=Present(original,name==Mods),saved=restore && Present(held,name==Mods);
            if(!restore){
                if(!live)continue;
                fields[i+1]=Fingerprint(original,name,true);
                if(name==Mods)Need(!Present(Path.Combine(original,@"Mods\YijianAudition")),"发现旧配音桥，请先核对原配音版本。");
                plan.Move.Add(name);
            } else {
                Need(!live || !saved,"原位置已有 "+name+"。不会覆盖，请先卸载配音或核对新文件。");
                if(fields[i+1]=="-"){
                    Need(!live && !saved,"发现额外的 "+name+"，请先核对现有文件。");
                    continue;
                }
                Need((live || saved) && Fingerprint(saved?held:original,name)==fields[i+1],
                    name+" 缺失或内容已变化，未执行恢复。");
                if(saved)plan.Move.Add(name);
            }
            all.Add(name);
        }
        bool manual=Present(Path.Combine(bin,"ue4ss_backup")) || Present(Path.Combine(bin,"dwmapi.dll.bak"));
        if(!restore && all.Count==0){
            return new Result("none",manual?"检测到手动备份，助手不会改动。可直接运行「安装配音」。":"未发现框架冲突，可直接运行「安装配音」。");
        }
        if(!restore)CheckGame(root,true);
        plan.Fingerprint=String.Join("\n",fields);
        plan.Items=String.Join("  +  ",all);
        if(!restore)plan.Message="原件将移入 Win64\\YJVoice-Backup，依赖原框架的 MOD 会暂时停用。";
        else {
            plan.Move.Reverse(); // Re-enable the loader only after restoring the framework.
            plan.Message=plan.Move.Count==all.Count?"原框架已备份。可直接安装配音，或恢复原有 MOD。":"发现未完成的操作。请先将原件恢复到原位。";
        }
        if(manual)plan.Message+=" 手动备份仍需自行还原。";
        return plan;
    }
    internal static Result Scan(string root){
        try{return Inspect(root);}
        catch(Exception ex){return new Result("blocked",ex.Message);}
    }
    static void Move(string from,string to,string name){
        string original=Path.Combine(from,name),target=Path.Combine(to,name);
        Need(Present(from,true) && Present(to,true) && Present(original,name==Mods) && !Present(target),"文件已变化，已停止以免覆盖。");
        if(name==Mods)Directory.Move(original,target);else File.Move(original,target);
    }
    // Publish the recovery record before the first rename. After an interruption, Scan
    // can locate each original in exactly one of its two allowed locations.
    static void Prepare(string dir,string record){
        string stage=dir+"-"+Guid.NewGuid().ToString("N");
        Need(!Present(stage) && !Present(dir),"备份位置已存在。");
        Directory.CreateDirectory(stage);
        string file=Path.Combine(stage,Record);
        bool owned=false;
        try{
            using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                owned=true;
                byte[] bytes=Encoding.ASCII.GetBytes(record);
                stream.Write(bytes,0,bytes.Length);stream.Flush(true);
            }
            Directory.Move(stage,dir);
        }catch{
            if(owned)File.Delete(file);
            Directory.Delete(stage,false);throw;
        }
    }
    static void Finish(string dir,string expected){
        Need(Present(dir,true) && ReadRecord(dir)==expected && Names.All(n=>!Present(Path.Combine(dir,n))),
            "备份记录变化，已保留目录。");
        // A crash while cleaning metadata must not strand an empty reserved folder.
        string done=dir+"-done-"+Guid.NewGuid().ToString("N");
        Directory.Move(dir,done);
        try{
            if(ReadRecord(done)==expected){
                File.Delete(Path.Combine(done,Record));
                Directory.Delete(done,false);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
#if CONFLICT_TEST
    internal static Action<int> AfterMove=null;
#endif
    internal static void Run(string root,string expectedAction,string expectedFingerprint=null){
        bool owner;
#if CONFLICT_TEST
        string mutexName=@"Local\YijianVoiceTest_"+Process.GetCurrentProcess().Id;
#else
        string mutexName=@"Local\YijianVoiceSetup_1876890";
#endif
        using(var mutex=new Mutex(true,mutexName,out owner)){
            Need(owner,"安装器或另一项操作正在运行，请稍后重试。");
            try{
                var plan=Inspect(root);
                Need((plan.Action=="backup" || plan.Action=="restore") && plan.Action==expectedAction &&
                    (expectedFingerprint==null || expectedFingerprint==plan.Fingerprint),"状态已变化，请重新检测。");
                string bin=plan.Bin,dir=Path.Combine(bin,Folder);
                bool backup=plan.Action=="backup";
                string from=backup?bin:dir,to=backup?dir:bin;
                var moved=new List<string>();
                Idle();NoVoice(bin);
                if(backup)Prepare(dir,plan.Fingerprint);
                try{
                    foreach(string name in plan.Move){
                        Idle();NoVoice(bin);
                        Move(from,to,name);moved.Add(name);
#if CONFLICT_TEST
                        if(AfterMove!=null)AfterMove(moved.Count);
#endif
                    }
                    var verified=Inspect(root);
                    Need(verified.Action=="restore" && verified.Fingerprint==plan.Fingerprint &&
                        (backup?verified.Move.Count==moved.Count:verified.Move.Count==0),"复核失败，正在撤回更改。");
                } catch(Exception failure){
                    try{
                        moved.Reverse();
                        foreach(string name in moved)Move(to,from,name);
                        if(backup)Finish(dir,plan.Fingerprint);
                    }catch(Exception){
                        throw new IOException("操作中断，请保留 Win64\\YJVoice-Backup，关闭游戏后重新检测。",failure);
                    }
                    throw;
                }
                if(!backup)Finish(dir,plan.Fingerprint);
            } finally {mutex.ReleaseMutex();}
        }
    }
}
