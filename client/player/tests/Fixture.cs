using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

// None of these tests instantiate a device, start software, or register OS keys.
sealed class VoiceOutput:IDisposable {
    public static int Plays,Stops,First,Last,Speed;
    public static bool Finished,Active;
    public bool Done {get{return Finished;}}
    public int PlayedFrames {get{return Finished?Tempo.Frames(Last-First,false,Speed):1;}}
    public void Play(byte[] data,int start,int end,bool fast,int speed){
        if(Active || fast)throw new Exception("Unexpected overlap or old Qingxu treatment");
        ++Plays;Active=true;Finished=false;First=start;Last=end;Speed=speed;
    }
    public void Stop(){++Stops;Active=false;}
    public void Pump(){}
    public void Dispose(){}
}
#if STANDARD
static class OpusVoice {
    internal const int MaxFrames=120*44100, MaxBytes=8*1024*1024;
    internal static int Checks,Decodes;
    public static void CheckDecoder(){++Checks;}
    public static byte[] Decode(byte[] data,int end){++Decodes;return data;}
}
#endif

class Fixture {
    const BindingFlags Hidden=BindingFlags.Static|BindingFlags.NonPublic;
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    static readonly string Here=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Build=Path.Combine(Here,"build");
    static readonly string Routes=Path.Combine(Build,"routes.tsv");
    static readonly string Rule=Path.Combine(Build,"Qingxu110.tsv");
    static readonly string Guard=Path.Combine(Here,@"tools\AutoDialogue\guard.tsv");
    static readonly string Pack=Path.Combine(Build,"voice-pack.tsv");
    static readonly string Events=(string)typeof(Player).GetField("Events",Hidden).GetValue(null);
    static readonly string Reply=Path.Combine(Path.GetDirectoryName(Events),"voice_state.tsv");
    static readonly string Switch=Path.Combine(Preferences.Local,"yuwen-voice.txt");
    static readonly MethodInfo Tick=typeof(Player).GetMethod("Tick",Hidden);
    static readonly MemoryStream Pending=new MemoryStream();
    static string Hash(byte[] data){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
    }
    static string Key(string who){return Hash(Utf8.GetBytes(who+"\0TEST"));}
    static void Assert(bool condition,string reason){if(!condition)throw new Exception(reason);}
    static Dictionary<string,string[]> Index(string name){
        return (Dictionary<string,string[]>)typeof(Player).GetField(name,Hidden).GetValue(null);
    }
    static int Check(string arg="--check"){
        Index("Routes").Clear();Index("Owners").Clear();
        return (int)typeof(Player).GetMethod("Main",Hidden).Invoke(null,new object[]{new string[]{arg}});
    }
    static void Manifest(int owners,int routes){
        File.WriteAllText(Pack,"routes_sha256\t"+Hash(File.ReadAllBytes(Routes))+
            "\nguard_sha256\t-\nqingxu_sha256\t"+Hash(File.ReadAllBytes(Rule))+
            "\nowners\t"+owners+"\nroutes\t"+routes+"\n",Utf8);
    }
    static void CheckInputs(){
        Assert(Check("--game")==3,"Game required");
        Assert(Check()==1,"No manifest");
        File.WriteAllText(Rule,"",Utf8);
        File.WriteAllText(Routes,Key("甲")+"\n",Utf8);
        Manifest(1,1);
        Assert(Check()==1,"Incorrect owner count");
        File.WriteAllText(Pack,File.ReadAllText(Pack).Replace("guard_sha256\t-","guard_sha256\t"+Hash(new byte[]{1})),Utf8);
        bool rejected=false;
        try { new VoicePack(Here); } catch(InvalidDataException){ rejected=true; }
        Assert(rejected,"Old metadata rejected");
        Console.WriteLine("PASS missing files, invalid counts and stale metadata");
    }
    static void SwitchPack(){
        // Deliberately share one source and three different intervals. Do not use
        // a runtime speaker or owner list derived from a particular package.
        byte[] bytes={1,2,3,4};
        string hash=Hash(bytes),relative="audio/"+hash.Substring(0,2)+"/"+hash+".wav";
        string path=Path.Combine(Here,relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,bytes);
        var q=new StringBuilder();
        string[] names={"宇文逸","甲","宇文逸之父"};
        for(int i=0;i<names.Length;i++)
            q.AppendLine(Key(names[i])+"\tL2\tM00"+i+"\t"+relative+"\t"+(i*1000)+"\t"+(i*1000+900)+"\t"+hash);
        File.WriteAllText(Routes,q.ToString(),Utf8);
        File.WriteAllText(Rule,"",Utf8);
        Manifest(3,3);
        Assert(Check()==0,"Replacement manifest");
        Directory.CreateDirectory(Path.GetDirectoryName(Events));
        Assert(Player.IsYuwen("  <b>宇文逸</> ") && !Player.IsYuwen("宇文逸之父") && !Player.IsYuwen("小逸"),"Exact normalized name");
        File.Delete(path);
        Assert(Check()==1,"Missing asset");
        File.WriteAllBytes(path,bytes);
        File.AppendAllText(Rule,"\n",Utf8);
        Assert(Check()==1,"Tampered rule");
        File.WriteAllText(Rule,"",Utf8);
        File.AppendAllText(Routes,"\n",Utf8);
        Assert(Check()==1,"Tampered routes");
        File.WriteAllText(Routes,q.ToString(),Utf8);
        Assert(Check()==0 && Index("Owners").Count==3 && Index("Routes").Count==3,"Restored manifest");
        Console.WriteLine("PASS synthetic pack, missing assets, rule and route integrity");
    }
    static void Send(string line=""){
        if(line.Length>0)File.AppendAllText(Events,line,Utf8);
        Tick.Invoke(null,new object[]{Events,Pending});
    }
    static void Show(string name){
        Send("{\"event\":\"dialogue\",\"source\":\"dialogue\",\"speaker\":\""+name+"\",\"text\":\"<i>TEST</>\"}\n");
    }
    static void Finish(){
        VoiceOutput.Finished=true; Send();
        Assert(!File.Exists(Reply) && !VoiceOutput.Active,"Finished locally");
    }
    static void Toggle(VoiceKeys keys){
        VoiceKeys.Pending=0x6133;keys.Poll();
    }
    static void TestSwitch(){
#if COMPAT_PROFILE
        string directory="YijianVoiceCompat017";
#else
        string directory="YijianVoiceBeta";
#endif
        Assert(Preferences.Local==Path.Combine(Here,directory),"Preference directory");
        Assert(YuwenVoice.Enabled && !File.Exists(Switch),"Default audible");
        short[] pcm={10000,-10000};
        new VoiceGain(100).Apply(pcm,2,1,100);
        Assert(pcm[0]==7000 && pcm[1]==-7000,"Volume reference");
        Action mute=(Action)Delegate.CreateDelegate(typeof(Action),typeof(Player).GetMethod("InterruptYuwen",Hidden));
        using(var keys=new VoiceKeys(delegate(string ignored){},mute)){
            VoiceKeys.Foreground=99;keys.Poll();Toggle(keys);
            Assert(VoiceKeys.Registered.Count==0 && YuwenVoice.Enabled,"Background must ignore hotkeys");
            VoiceKeys.Foreground=17;keys.Poll();
            Assert(VoiceKeys.Registered.SetEquals(new int[]{0x77,0x78,0x79}),"Three Ctrl+Shift hotkeys");
            var volume=new VoiceLevel();
            VoiceKeys.Pending=0x6131;keys.Poll();Assert(volume.Read()==95,"Volume down");
            VoiceKeys.Pending=0x6132;keys.Poll();Assert(volume.Read()==100,"Volume up");
            Show("宇文逸");Assert(VoiceOutput.Active && VoiceOutput.First==0,"Hero plays");
            Toggle(keys);
            Assert(!VoiceOutput.Active && File.ReadAllText(Switch)=="0","Immediate stop");
            int n=VoiceOutput.Plays;Toggle(keys);Send();
            Assert(YuwenVoice.Enabled && VoiceOutput.Plays==n && !VoiceOutput.Active,"No replay on unmute");
            Show("宇文逸");Finish();
            Show("甲");Toggle(keys);
            Assert(VoiceOutput.Active && VoiceOutput.First==1000 && VoiceOutput.Last==1900,"Other speaker not interrupted");Finish();
            n=VoiceOutput.Plays;Show("宇文逸");Send();
            Assert(VoiceOutput.Plays==n && !VoiceOutput.Active,"Initially muted never plays");
            Show("宇文逸之父");Assert(VoiceOutput.First==2000 && VoiceOutput.Active,"Similar name spared");
            Show("宇文逸");Assert(!VoiceOutput.Active,"Muted manual cut stops previous speaker");
            Preferences.Put(Switch,"1");Send();Assert(!VoiceOutput.Active,"External unmute deferred");
            Show("  宇文逸  ");Preferences.Put(Switch,"0");VoiceOutput.Finished=true;Send();
            Assert(!VoiceOutput.Active,"Mute racing the device completion");
            Toggle(keys);Show("宇文逸");
            Finish();
            foreach(int speed in new[]{75,90,100,110,125,150}){
                Preferences.SaveSpeed(speed);Show("甲");
                Assert(VoiceOutput.Speed==speed && VoiceOutput.Active,"Playback speed");
                Send("{\"event\":\"stop\"}\n");Assert(!VoiceOutput.Active,"Manual stop");
            }
            Show("甲");Show("缺音");Assert(!VoiceOutput.Active,"Missing role muted");
            VoiceKeys.Foreground=99;Toggle(keys);
            Assert(VoiceKeys.Registered.Count==0 && YuwenVoice.Enabled,"Remove hotkeys on blur");
        }
        Assert(!VoiceOutput.Active && VoiceOutput.Plays==VoiceOutput.Stops && VoiceKeys.Registered.Count==0,"Cleanup");
        Console.WriteLine("PASS mute, unmute, handoff, audio intervals, no reply files, simulated Ctrl+Shift+F8/F9/F10, profile and speed");
    }
    static void TestManual(){
        Assert(!File.Exists(Guard) && !File.Exists(Reply),"No bridge state");
        string cfg=Path.Combine(Preferences.Local,"auto.txt");
        File.WriteAllText(cfg,"1");
        Directory.CreateDirectory(Path.GetDirectoryName(Guard));
        File.WriteAllText(Guard,"legacy");
        using(var locked=File.Open(Guard,FileMode.Open,FileAccess.Read,FileShare.None))
        using(var blocked=File.Open(cfg,FileMode.Open,FileAccess.Read,FileShare.None)){
            Assert(Check()==0,"Stale locked files must not be required");
            Show("甲");
            int count=VoiceOutput.Plays;
            Send("{\"event\":\"auto_log\",\"message\":\"x\"}\n");
            Assert(VoiceOutput.Active && VoiceOutput.Plays==count,"Ignore non-speech events");
            Finish();
            for(int i=0;i<500;i++) Send();
            Assert(!VoiceOutput.Active && VoiceOutput.Plays==count && !File.Exists(Reply),"Never continue after completion");
            string legacy="{\"event\":\"dialogue\",\"speaker\":\"甲\",\"text\":\"TEST\",\"display\":\"ignored\"}\n";
            Send(legacy);Send(legacy);
            Assert(VoiceOutput.Active && VoiceOutput.Plays==count+2,"Manual repeats without display semantics");
            Send("{\"event\":\"bridge_started\"}\n");
            Assert(!VoiceOutput.Active && !File.Exists(Reply),"Bridge reset stays local");
            Send("{\"event\":\"dialogue\",\"speaker\":\"甲\",");
            Assert(!VoiceOutput.Active,"No partial event");
            Send("\"text\":\"TEST\"}\n");
            Assert(VoiceOutput.Active,"Completed event");
            Finish();
        }
        string path=Index("Owners")["M000"][3];
        byte[] old=File.ReadAllBytes(path);
        File.WriteAllBytes(path,new byte[]{1,2});
        int n=VoiceOutput.Plays;
        Show("宇文逸");Assert(!VoiceOutput.Active && VoiceOutput.Plays==n,"Tampered audio skipped");
        File.WriteAllBytes(path,old);Show("甲");Finish();
        Assert(VoiceOutput.Plays==n+1,"Restored audio available");
#if STANDARD
        string opus=Path.ChangeExtension(path,".opus");
        File.Copy(path,opus);
        Index("Owners")["M000"][3]=opus;
        typeof(Player).GetField("opusReady",Hidden).SetValue(null,true);
        Show("宇文逸");
        Assert(VoiceOutput.Active && OpusVoice.Decodes==1 && VoiceOutput.First==0 && VoiceOutput.Last==900,"Compressed audio dispatch");
        Finish();
#endif
        Assert(File.ReadAllText(cfg)=="1" && File.ReadAllText(Guard)=="legacy","No legacy file writes");
        Assert(!File.Exists(Reply) && Directory.GetFiles(Path.GetDirectoryName(Events)).Length==1,"No control files");
        Assert(VoiceOutput.Plays==VoiceOutput.Stops,"All manual voices stopped");
        Console.WriteLine("PASS manual repeats, late events, no advance after 500 polls, no receipts, stale locked files, asset integrity");
    }
    public static int Main(){
        try { CheckInputs();SwitchPack();TestSwitch();TestManual();return 0; }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
