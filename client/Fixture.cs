#if FIXTURE
using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Diagnostics;
using System.Linq;
using System.Text;

internal static partial class Compat {
    static readonly Stopwatch timer=Stopwatch.StartNew();
    static void Log(string s){Console.WriteLine("{0:F1}s {1}",timer.Elapsed.TotalSeconds,s);}
    static string NewRoot(bool normal){
        string root=At(AppDomain.CurrentDomain.BaseDirectory,@"sandbox\语音 "+Guid.NewGuid().ToString("N").Substring(0,6));
        Require(!Exists(root),"existing path");
        string bin=At(root,Preferences.Tail);
        Directory.CreateDirectory(bin);
        byte[] x=new byte[4096];
        x[0]=77;x[1]=90;x[60]=128;x[128]=80;x[129]=69;x[132]=100;x[133]=134;x[134]=1;x[150]=2;x[152]=11;x[153]=2;
        if(normal)x[4095]=1;
        File.WriteAllBytes(Game(bin),x);
        return root;
    }
    static void FinishRoot(string root){
        string bin=Bin(root);
        Require(Directory.GetFileSystemEntries(bin).Length==1&&File.Exists(Game(bin)),"residue");
        File.Delete(Game(bin));
        for(string dir=bin;dir!=Path.GetDirectoryName(root);dir=Path.GetDirectoryName(dir))Directory.Delete(dir,false);
    }
    static void CheckPlayer(string bin){
        Settings(Normalize(bin));
        using(var p=Process.Start(new ProcessStartInfo(At(bin,Player),"--check"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=At(bin,Voice)})){
            Require(p.WaitForExit(90000)&&p.ExitCode==0,"player --check failed");
        }
        Log("PASS production player inventory, routes and settings digest");
    }
    static void Refuse(Action act,string why){
        try{act();}catch(InvalidDataException){Log("PASS refusal "+why);return;}
        throw new Exception("not rejected: "+why);
    }
    static void CheckManual(string bin){
        foreach(string key in new[]{Guard,OldSwitch,OldAck})Require(!Exists(At(bin,key)),"legacy component "+key);
        Require(File.ReadAllText(At(bin,Stamp)).Contains("guard_sha256\t-\n"),"runtime stamp");
        string script=File.ReadAllText(At(bin,Lua));
        Require(script.Contains("TextBlock:SetText")&&script.Contains("RichTextBlock:SetText"),"subtitle bridge");
        foreach(string marker in new[]{"auto.txt","RegisterKeyBind","voice_state.tsv","YJ-AUTO","__YJ_ANSI_BIN__"})
            Require(!script.Contains(marker),"unexpected script field "+marker);
    }
    static void LegacyTest(string[] args){
        var noop=new Action<int>(i=>{});var ct=CancellationToken.None;
        bool manual=args[1]=="manual";
        string root=NewRoot(!manual),bin=Bin(root),code=Code(bin);
        bool split=args[0]=="split";
        string before=split?Receipt:manual?ManualReceipt:Original;
        string dir=args[2],legacy=args[3];
        var bytes=File.ReadAllBytes(Path.Combine(dir,"catalog.tsv"));
        if(split){
            var lib=Library.FromOriginal(bytes);
            File.WriteAllBytes(PathFor(bin,Index),lib.Manifest);
            File.WriteAllBytes(PathFor(bin,Stamp),lib.StampData(manual));
            File.WriteAllText(PathFor(bin,before),"YJVoiceSplit\t0.1.8\t"+args[1]+"\t"+args[4]+"\n"+lib.Name+"\n"+lib.DigestValue+"\n",Utf);
            using(var zip=ZipFile.OpenRead(Path.Combine(args[5],"localbuild/software.bin"))){
                string k="catalog/0.1.8-"+args[1]+"-"+args[4]+".tsv";
                foreach(var line in Utf.GetString(Read(zip.GetEntry(k),65536)).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
                    var row=new FileRow(line);
                    var data=Read(zip.GetEntry("payload/"+row.Hash),32*1024*1024);
                    if(row.Key==Lua)data=Utf.GetBytes(Utf.GetString(data).Replace(Placeholder,code));
                    File.WriteAllBytes(PathFor(bin,row.Key),data);
                }
            }
        }else File.WriteAllBytes(PathFor(bin,before),bytes);
        foreach(var f in Utf.GetString(bytes).Split('\n').Skip(1)){
            if(f==""||f.Contains("YijianVoice/audio/"))continue;
            var r=new FileRow(f);
            if(split&&!IsData(r.Key))continue;
            if(manual&&r.Key==Guard)continue;
            string src=Path.Combine(dir,"core",r.Key);
            if(manual){
                if(r.Key==Player)src=Path.Combine(legacy,"player",args[4],"Player.exe");
                if(r.Key==Control)src=Path.Combine(legacy,"localbuild/Settings.exe");
                if(r.Key==Ini || r.Key==Lua)src=Path.Combine(legacy,"bridge",Path.GetFileName(r.Key));
            }
            if(r.Key==Lua)File.WriteAllText(PathFor(bin,Lua),File.ReadAllText(src).Replace(Placeholder,code),Utf);
            else File.Copy(src,PathFor(bin,r.Key));
        }
        if(!manual){
            File.WriteAllText(PathFor(bin,OldSwitch),"1",Utf);
            File.WriteAllText(PathFor(bin,OldAck),"889-ab-12-4-1\t"+new string('a',32)+"\t3\t1234567890\tDONE\tM12345\tM12346",Utf);
        }
        string sentinel=PathFor(bin,"YijianVoice/audio/00/unrelated.tmp");
        File.WriteAllText(sentinel,"untouched");
        DateTime stamp=File.GetLastWriteTimeUtc(sentinel);
        State state=InspectInstall(root);
        Require(!state.Ready&&state.Tier==args[4]&&state.Mode==args[1],"old state");
        var prog=At(bin,Player);
        string oldHash=Sum(File.ReadAllBytes(prog));
        var bridge=At(bin,Lua);
        var originalBridge=File.ReadAllBytes(bridge);
        File.AppendAllText(bridge,"--changed");
        Refuse(()=>Run(root,state,Job.Upgrade,null,null,noop,ct),"modified old bridge");
        File.WriteAllBytes(bridge,originalBridge);
        File.AppendAllText(prog,"changed");Refuse(()=>Run(root,state,Job.Upgrade,null,null,noop,ct),"modified legacy file");
        using(var f=new FileStream(prog,FileMode.Open,FileAccess.Write))f.SetLength(f.Length-7);
        FailAt=manual?3:8;
        try{Run(root,state,Job.Upgrade,null,null,noop,ct);throw new Exception("rollback missed");}
        catch(IOException e){Require(e.Message=="simulate move failure","unexpected failure");}
        FailAt=0;
        Require(Sum(File.ReadAllBytes(prog))==oldHash && File.Exists(At(bin,before))&&File.Exists(At(bin,Receipt))==split&&
            File.ReadAllBytes(bridge).SequenceEqual(originalBridge)&&InspectInstall(root).Id==state.Id,"rollback");
        if(!manual)Require(Exists(At(bin,Guard))&&File.ReadAllText(At(bin,OldSwitch))=="1"&&Exists(At(bin,OldAck)),"old state rollback");
        Run(root,state,Job.Upgrade,null,null,noop,ct);
        state=InspectInstall(root);
        CheckManual(bin);
        Require(state.Ready&&state.Tier==args[4]&&state.Mode==args[1]&&(split||!Exists(At(bin,before)))&&
            stamp==File.GetLastWriteTimeUtc(sentinel)&&File.ReadAllText(sentinel)=="untouched","app-only");
        Settings(root);
        Refuse(()=>Run(root,state,Job.Remove,null,null,noop,ct),"unknown file");
        File.Delete(sentinel);
        Run(root,state,Job.Remove,null,null,noop,ct);
        FinishRoot(root);
        Log("PASS "+(split?"0.1.8":"0.1.7")+" migration, rollback, no voice rewrites, uninstall "+args[1]+" "+args[4]);
    }
    static string PathFor(string bin,string k){string path=At(bin,k);EnsureParent(path);return path;}
    static void UpdateTest(string root){
        var state=InspectInstall(root);
        string bin=Bin(root);
        string z=Path.Combine(root,"delta.zip");
        string sentinel=At(bin,Player);
        var date=File.GetLastWriteTimeUtc(sentinel);
        string raw=File.ReadAllText(At(bin,Index));
        string prior=File.ReadAllText(At(bin,Qing));
        byte[] body=Utf.GetBytes(prior.TrimEnd('\n')+"\n\n");
        var orig=raw.Split('\n').Single(l=>l.EndsWith("\t"+Qing));
        string target=raw.Replace("YijianVoiceData\t0.1.7\t","YijianVoiceData\t0.1.7-qa\t")
            .Replace(orig,Sum(body)+"\t"+body.Length+"\t"+Qing);
        using(var f=ZipFile.Open(z,ZipArchiveMode.Create)){
            using(var u=f.CreateEntry("voice.tsv").Open()){var b=Utf.GetBytes(target);u.Write(b,0,b.Length);}
            using(var u=f.CreateEntry(Qing).Open())u.Write(body,0,body.Length);
        }
        var ct=CancellationToken.None;
        FailAt=3;
        try{Run(root,state,Job.Replace,z,null,i=>{},ct);throw new Exception("rollback missed");}
        catch(IOException e){Require(e.Message=="simulate move failure","unexpected fail");}
        FailAt=0;
        Require(File.ReadAllText(At(bin,Index))==raw&&File.ReadAllText(At(bin,Qing))==prior,"rollback changed voice");
        Run(root,state,Job.Replace,z,null,i=>{},ct);
        Require(date==File.GetLastWriteTimeUtc(sentinel)&&File.ReadAllText(At(bin,Index))==target,"delta affected player");
        Require(InspectInstall(root).Voices=="0.1.7-qa","version");
        File.Delete(z);Log("PASS sparse voice update, rollback, executable untouched");
    }
    static void AudioDelta(string[] args){
        string root=NewRoot(true),bin=Bin(root);var ct=CancellationToken.None;
        Run(root,null,Job.Install,args[1],Preflight(root),i=>{},ct);
        string code=Sum(File.ReadAllBytes(At(bin,Player)));
        DateTime time=File.GetLastWriteTimeUtc(At(bin,Player));
        string first=Directory.EnumerateFiles(At(bin,"YijianVoice/audio"),"*",SearchOption.AllDirectories).Single();
        var origin=File.GetLastWriteTimeUtc(first);
        for(int i=2;i<=3;i++){
            var state=InspectInstall(root);
            var digest=Sum(File.ReadAllBytes(At(bin,Index)));
            foreach(int point in new[]{1,4,6}){
                FailAt=point;
                try{Run(root,state,Job.Replace,args[i],null,p=>{},ct);throw new Exception("expected rollback "+point);}
                catch(IOException e){Require(e.Message=="simulate move failure",e.Message);}
                finally{FailAt=0;}
                Require(InspectInstall(root).Voices==state.Voices && digest==Sum(File.ReadAllBytes(At(bin,Index))),"metadata rollback");
                Require(Directory.GetFiles(At(bin,"YijianVoice/audio"),"*",SearchOption.AllDirectories).Length==i-1,"voice rollback");
            }
            Run(root,state,Job.Replace,args[i],null,p=>{},ct);
            Require(Directory.GetFiles(At(bin,"YijianVoice/audio"),"*",SearchOption.AllDirectories).Length==4-i,"voice count");
            Require(Sum(File.ReadAllBytes(At(bin,Player)))==code&&File.GetLastWriteTimeUtc(At(bin,Player))==time&&
                File.GetLastWriteTimeUtc(first)==origin,"unchanged content was touched");
            CheckPlayer(bin);
        }
        Run(root,InspectInstall(root),Job.Remove,null,null,p=>{},ct);
        FinishRoot(root);Log("PASS audio patches in both directions, six forced rollback points, unchanged media and application");
    }
    static int Main(string[] args){
        try{
            if(args[0]=="legacy"||args[0]=="split"){LegacyTest(args);return 0;}
            if(args[0]=="patch"){AudioDelta(args);return 0;}
            var ct=CancellationToken.None;
            if(args[0]=="lib"){
                using(var sw=new Software())using(var m=new Bundle(args[1],sw,ct)){
                    m.Send(new[]{m.Lib.Rows[Routes]},(r,input)=>{using(var f=new MemoryStream()){input.CopyTo(f);m.Lib.CheckRoutes(f.ToArray());}});
                    Log("PASS "+m.Lib.Tier+" ZIP "+m.Lib.DigestValue);
                }
                return 0;
            }
            bool normal=args[0]=="normal";
            string root=NewRoot(normal),bin=Bin(root);
            Log("test "+root);
            string hash=Preflight(root);
            var progress=new Action<int>(n=>{if(n%10==0||n>96)Log(n+"%");});
            Refuse(()=>Run(root,null,Job.Install,args[1],"wrong",progress,ct),"changed game");
            if(normal){
                using(var src=new CancellationTokenSource()){
                    try{Run(root,null,Job.Install,args[1],hash,n=>{if(n>=7)src.Cancel();},src.Token);throw new Exception("cancellation");}
                    catch(OperationCanceledException){}
                }
                Require(Directory.GetFileSystemEntries(bin).Length==1,"cancel residue");
                Log("PASS cancelled install");
            }
            Run(root,null,Job.Install,args[1],hash,progress,ct);
            var state=InspectInstall(root);
            Require(state.Ready&&state.Mode==args[0]&&state.Tier==args[2],"wrong state");
            CheckManual(bin);
            CheckPlayer(bin);
            UpdateTest(root);CheckPlayer(bin);
            Run(root,InspectInstall(root),Job.Remove,null,null,progress,ct);
            Require(Preflight(root)==hash,"game changed");FinishRoot(root);
            Log("PASS "+args[0]+" "+args[2]+" install + change + uninstall");return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
#endif
