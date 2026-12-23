using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

internal static partial class Compat {
    internal enum Job { Install, Upgrade, Replace, Remove }
    internal sealed class State{
        internal string Code,Mode,Tier,Voices;
        internal bool Ready{get{return Code==Version;}}
        internal bool Manual{get{return Mode=="manual";}}
        internal string Caption{get{return (Tier=="standard"?"标准版":"无损版")+(Manual?"   ·   兼容模式":"");}}
        internal bool LegacyGuard{get{return !Manual && (Code=="0.1.7" || Code=="0.1.8");}}
        internal string Id{get{return Code+"\t"+Mode+"\t"+Tier;}}
    }
    static readonly string ManualLocation=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"YijianVoiceCompat017","location.txt");
    static readonly string Preferred=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"YijianVoiceManager","last.txt");
    internal static string Detect(){
#if !FIXTURE
        foreach(var candidate in new[]{Preferred,Preferences.Location,ManualLocation}){
            try{string root=Normalize(Preferences.Get(candidate));if(root!=null && Marker(At(root,Preferences.Tail))!=null)return root;}catch{}
        }
        return SteamLocator.Find();
#else
        return null;
#endif
    }
    static string Marker(string bin){
        string[] found=new[]{Receipt,Original,ManualReceipt}.Where(k=>Exists(At(bin,k))).ToArray();
        Require(found.Length<=1,"检测到多种安装记录。请先用原安装工具核对，未改动文件。");
        return found.FirstOrDefault();
    }
    static State Legacy(string key,byte[] raw){
        string hash=Sum(raw);
        Require(hash==StdOld || hash==HdOld,"仅能升级 0.1.7 正式版或本地兼容版，请核对已有版本。");
        return new State{Code="0.1.7",Mode=key==ManualReceipt?"manual":"normal",Tier=hash==StdOld?"standard":"lossless",Voices="0.1.7"};
    }
    static State ParseHead(byte[] raw){
        var lines=Utf.GetString(raw).Split('\n');
        var f=lines[0].Split('\t');
        Require(lines.Length==4&&f.Length==4&&f[0]=="YJVoiceSplit"&&(f[1]=="0.1.8"||f[1]==Version)&&(f[2]=="normal"||f[2]=="manual")&&
            (f[3]=="standard"||f[3]=="lossless")&&Tag.IsMatch(lines[1])&&Digest.IsMatch(lines[2]),"配音安装记录不完整，或此版本需要更新的配音管理器。");
        return new State{Code=f[1],Mode=f[2],Tier=f[3],Voices=lines[1]};
    }
    internal static State InspectInstall(string root){
        var bin=Bin(root);var k=Marker(bin);
        if(k==null)return null;
        if(k==Receipt)return ParseHead(Disk(bin,k,1024));
        return Legacy(k,Disk(bin,k,12*1024*1024));
    }
    internal static string Preflight(string root){
        string bin=Bin(root);Idle(bin);Empty(bin);Code(bin);return Inspect(bin);
    }
    internal static void Settings(string root){
        string bin=Bin(root);
        var state=InspectInstall(root);
        Require(state!=null&&state.Ready,"请先更新软件。");
        using(var sw=new Software()){
            var code=AppRows(sw,state,Code(bin));
            var path=At(bin,Control);Safe(path);
            using(var stream=File.OpenRead(path))using(var sha=SHA256.Create()){
                Require(Hex(sha.ComputeHash(stream))==code[Control].Hash,"配音设置校验失败，未启动。");
#if !FIXTURE
                using(var p=Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false})){}
#endif
            }
        }
    }
    static Dictionary<string,FileRow> AppRows(Software sw,State s,string ansi){
        string key="catalog/"+s.Code+"-"+s.Mode+"-"+s.Tier+".tsv";
        var rows=new Dictionary<string,FileRow>(StringComparer.Ordinal);
        foreach(string line in Utf.GetString(sw.Get(key)).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
            var r=new FileRow(line);
            if(r.Key==Lua && ansi!=Placeholder){
                if(s.Ready)r=new FileRow(Lua,Utf.GetBytes(Utf.GetString(sw.Payload(r)).Replace(Placeholder,ansi)));
                else r.LegacyAnsi=ansi;
            }
            rows.Add(r.Key,r);
        }
        Require(rows.ContainsKey(Proxy)&&rows.ContainsKey(Player)&&rows.ContainsKey(Control)&&rows.ContainsKey(Lua),"软件包不完整。");
        return rows;
    }
    sealed class Plan {
        internal readonly Dictionary<string,FileRow> Files;
        internal readonly State State;
        internal readonly Library Lib;
        internal Plan(Software sw,State state,Library library,string ansi,byte[] legacy=null){
            Lib=library;State=state;
            Require(state.Voices==library.Name&&state.Tier==library.Tier,"软件和语音记录不匹配。");
            Files=AppRows(sw,state,ansi);
            if(state.LegacyGuard)Require(library.Rows.ContainsKey(Guard),"旧版安装记录不全。");
            foreach(var r in library.Rows.Values)if(r.Key!=Guard||state.LegacyGuard)Files.Add(r.Key,r);
            if(legacy!=null){
                string k=state.Manual?ManualReceipt:Original;
                Files.Add(k,new FileRow(k,legacy));
            }else{
                Files.Add(Index,new FileRow(Index,Lib.Manifest));
                Files.Add(Stamp,new FileRow(Stamp,library.StampData(!state.LegacyGuard)));
                Files.Add(Receipt,new FileRow(Receipt,Utf.GetBytes("YJVoiceSplit\t"+state.Id+"\n"+library.Name+"\n"+library.DigestValue+"\n")));
            }
        }
    }
    static Plan Previous(string bin,Software sw,string ansi){
        string marker=Marker(bin);
        if(marker==null)return null;
        var data=Disk(bin,marker,marker==Receipt?1024:12*1024*1024);
        if(marker!=Receipt)return new Plan(sw,Legacy(marker,data),Library.FromOriginal(data),ansi,data);
        State state=ParseHead(data);
        var lib=new Library(Disk(bin,Index,12*1024*1024));
        var plan=new Plan(sw,state,lib,ansi);
        Require(plan.Files[Receipt].Hash==Sum(data),"语音库记录已变更。");
        return plan;
    }
    static void CheckChoice(Plan old,Job job,State expected){
        if(job==Job.Install){Require(old==null&&expected==null,"检测到原有安装。");return;}
        Require(old!=null&&expected!=null&&old.State.Id==expected.Id&&old.State.Voices==expected.Voices,"所选目标的安装状态已变化，请重新选择。");
        if(job==Job.Upgrade)Require(!old.State.Ready,"已安装此版本的软件。");
        else Require(old.State.Ready,"请先更新软件。");
    }
    internal static void Run(string root,State expected,Job job,string source,string checkedHash,Action<int> progress,CancellationToken token){
        string bin=Bin(root);Idle(bin);
        bool fresh=job==Job.Install,withVoice=fresh||job==Job.Replace;
        if(fresh){Empty(bin);Require(Inspect(bin)==checkedHash,"游戏版本与先前确认的版本不符。");}
        token.ThrowIfCancellationRequested();
        string ansi=Code(bin);
        using(var sw=new Software()){
            var old=Previous(bin,sw,ansi);
            CheckChoice(old,job,expected);
            if(job==Job.Upgrade&&!old.State.Manual)Require(Inspect(bin)==KnownHash,"游戏版本已变化，请核对游戏目录和版本。");
            progress(2);
            using(var package=withVoice?new Bundle(source,sw,token):null){
                Plan next=null;
                if(job!=Job.Remove){
                    var lib=withVoice?package.Lib:old.Lib;
                    if(!fresh)Require(old.State.Tier==lib.Tier,"请选择与已安装音质一致的语音库。更换音质需先卸载。");
                    if(job==Job.Replace){
                        Require(lib.DigestValue!=old.Lib.DigestValue,"当前已是这份语音库，无需重复更新。");
                        Require(lib.Name!=old.Lib.Name,"不同的语音库使用了相同版本号，请检查语音库。");
                    }
                    var state=new State{Code=Version,Tier=lib.Tier,Mode=fresh?(checkedHash==KnownHash?"normal":"manual"):old.State.Mode,Voices=lib.Name};
                    next=new Plan(sw,state,lib,ansi);
                }
                progress(4);
                InstallTransaction(bin,old,next,sw,package,job,checkedHash,ansi,progress,token);
#if !FIXTURE
                try{
                    if(next==null){
                        string mode=old.State.Manual?ManualLocation:Preferences.Location;
                        foreach(string p in new[]{Preferred,mode})if(CI.Equals(Preferences.Get(p),root))File.Delete(p);
                    }else{
                        Preferences.Put(Preferred,root);
                        Preferences.Put(next.State.Manual?ManualLocation:Preferences.Location,root);
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
#endif
            }
        }
        progress(100);
    }
}
