using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Web.Script.Serialization;

class Player {
    static AutoLink link;
    static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Root = Home;
    static readonly string Build = Path.Combine(Home, "build");
    static readonly string Bin = Path.GetFullPath(Path.Combine(Home,".."));
    static readonly string Events = Path.Combine(Bin, @"ue4ss\Mods\YijianAudition\dialogue_events.jsonl");
    static readonly Dictionary<string,string[]> Routes = new Dictionary<string,string[]>();
    static readonly Dictionary<string,string[]> Owners = new Dictionary<string,string[]>();
    static readonly HashSet<string> Displays = new HashSet<string>(StringComparer.Ordinal);
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    static readonly SHA256 SHA = SHA256.Create();
    static readonly VoiceOutput Audio = new VoiceOutput();
    static volatile bool exit;
    static long pos;
    static string playing;
    static int total;
    static StreamWriter log;
#if STANDARD
    static bool opusReady;
    static bool Compressed(string path) {
        return path.EndsWith(".opus",StringComparison.Ordinal);
    }
    static bool Available(string path) {
        return !Compressed(path) || (opusReady && new FileInfo(path).Length<=OpusVoice.MaxBytes);
    }
#endif
    static void Report(string s) {
        string l=DateTime.Now.ToString("HH:mm:ss.fff")+" "+s;
#if TEST
        Console.WriteLine(l);
#endif
        if (log!=null) log.WriteLine(l);
    }
    static string Hash(byte[] bytes) {
        return BitConverter.ToString(SHA.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    static string Clean(string s, NormalizationForm form) {
        s=Regex.Replace(s,@"<[^>]*>","").Replace("#nl","\n").Replace("\\n","\n");
        s=s.Normalize(form).Replace("\r\n","\n").Replace("\r","\n");
        return Regex.Replace(Regex.Replace(s,@"[ \t\f\v]+"," ")," *\n *","\n").Trim();
    }
    static string[] Match(string speaker,string text) {
        foreach(var form in new[]{NormalizationForm.FormC,NormalizationForm.FormKC}) {
            string key=Hash(Encoding.UTF8.GetBytes(Clean(speaker,form)+"\0"+Clean(text,form)));
            string[] r;
            if(Routes.TryGetValue(key,out r)) return r;
        }
        return null;
    }
    static void Finish(bool natural=false) {
        if(!natural) link.Cancel();
        if(playing==null) return;
        bool done=Audio.Done;
        int played=Audio.PlayedFrames;
        Audio.Stop();
        Report((done?"[完成] ":"[切句] ")+playing+" "+played+"/"+total+" 帧");
        playing=null;
        if(natural) link.Complete(done,played,true);
    }
    static void Handle(string line) {
        var row=Json.Deserialize<Dictionary<string,string>>(line);
        string kind=row["event"];
        if(kind=="auto_log"){
            string msg=row["text"];
            if(msg.StartsWith("暂停",StringComparison.Ordinal)) link.Cancel();
            Report("[连播] "+msg);return;
        }
        string display;
        row.TryGetValue("display",out display);
        if(kind=="dialogue" && !String.IsNullOrEmpty(display) && !Displays.Add(display)) {
            link.Cancel();
            Report("[连播] 重复显示序号，取消推进 "+display);return;
        }
        Finish();
        if(kind=="bridge_started") { Report("[连接] 对话桥已启动"); return; }
        if(kind!="dialogue") return;
        string who=row["speaker"], text=row["text"];
        if(String.IsNullOrWhiteSpace(who)) who="旁白";
        var r=Match(who,text);
        string message=who+"　"+text.Replace("\n"," ");
        if(r==null) { link.Begin(display,null,0); Report("[留空] "+message); return; }
#if STANDARD
        if(!Available(r[3])) throw new InvalidDataException("标准版解码器或文件不可用 "+r[2]);
#endif
        byte[] bytes=File.ReadAllBytes(r[3]);
        if(Hash(bytes)!=r[6]) throw new InvalidDataException("原件已变更，已跳过 "+r[2]);
        int start=int.Parse(r[4]),end=int.Parse(r[5]);
#if STANDARD
        if(Compressed(r[3])) bytes=OpusVoice.Decode(bytes,end);
#endif
        bool fast=Qingxu110.Use(r);
        bool ready=true;
        if(!String.IsNullOrEmpty(display)) {
            var next=link.Next(r);
            string[] nr;
            if(next!=null) {
                ready=false;
                try {
#if STANDARD
                    if(Owners.TryGetValue(next,out nr) && File.Exists(nr[3]) && Available(nr[3])) {
#else
                    if(Owners.TryGetValue(next,out nr) && File.Exists(nr[3])) {
#endif
                        ready=(nr[3]==r[3]) ? nr[6]==r[6] : Hash(File.ReadAllBytes(nr[3]))==nr[6];
                    }
                } catch(IOException) {} catch(UnauthorizedAccessException) {}
                if(!ready) Report("[连播] 下句原件缺失或已更改，保留手动 "+next);
            }
        }
        int speed=Preferences.Speed();
        Audio.Play(bytes,start,end,fast,speed);
        playing=r[1]+" "+r[2];
        total=Tempo.Frames(end-start,fast,speed);
        if(!String.IsNullOrEmpty(display))link.Begin(display,r,ready?total:0);
        Report("[播放] "+playing+" "+speed+"%"+(fast?" ×1.1":""));
    }
    static void Check() {
        int n=0, ok=0;var accelerated=new HashSet<string>();
        var unique = new HashSet<string>();
        foreach(var line in File.ReadLines(Path.Combine(Build,"checks.jsonl"))) {
            var x=Json.Deserialize<Dictionary<string,string>>(line);
            string[] r=Match(x["speaker"],x["text"]);
            if((r==null?"":r[2])!=x["expected"]) throw new Exception("匹配不一致 "+line);
            if(Qingxu110.Use(r)) accelerated.Add(r[2]);
            n++;
            if(r!=null) {ok++; unique.Add(r[2]);}
        }
        Report("清虚旧音 1.1x　"+accelerated.Count+" 条独立音频");
        Report("原游戏对白 "+n+"，可播放 "+ok+"，独立编号 "+unique.Count+"，留空 "+(n-ok)+"，错配 0");
    }
    static bool GameRunning() {return Preferences.GameRunning(Bin);}
    static bool Current(string path) {
        try {return !exit && new FileInfo(path).Length==pos;}
        catch(IOException) {return false;}
        catch(UnauthorizedAccessException) {return false;}
    }
    // Always drain events first, also after the device is closed. Pending DONE
    // is revocable until the actual atomic replacement on this same thread.
    static void Tick(string path,MemoryStream partial) {
        bool drained=false;
        try {
            if(File.Exists(path)) using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                if(f.Length<pos) {pos=0; partial.SetLength(0); Finish();}
                f.Position=pos;
                int b;
                while((b=f.ReadByte())!=-1 && !exit) {
                    pos++;
                    if(b!=10) {if(partial.Length<65536) partial.WriteByte((byte)b);else link.Cancel();continue;}
                    string line=Encoding.UTF8.GetString(partial.ToArray()).Trim();
                    partial.SetLength(0);
                    if(line.Length==0) continue;
                    try { Handle(line); }
                    catch(Exception ex){ link.Cancel();Report("[跳过] "+ex.Message); }
                }
                drained=partial.Length==0 && f.Length==pos;
            }
        } catch(IOException) {drained=false;}
          catch(UnauthorizedAccessException) {drained=false;}
        if(!drained || exit) link.Cancel();
        if(exit) return;
        if(playing!=null) {
            try { Audio.Pump(); }
            catch(Exception ex) {
                link.Cancel();
                Audio.Stop();playing=null;
                Report("[播放中断] "+ex.Message);
                return;
            }
        }
        if(playing!=null && Audio.Done) {
            Finish(drained && Current(path));
        } else if(link.NeedsPump) {
            if(!drained || !Current(path)) link.Cancel();
            link.Pulse();
        }
    }
    static void Listen(long start) {
        Directory.CreateDirectory(Preferences.Local);
        log=new StreamWriter(Path.Combine(Preferences.Local,"player.log"),false,new UTF8Encoding(false));
        log.AutoFlush=true;
        if(!File.Exists(Path.Combine(Bin,"dwmapi.dll")) ||
           !File.Exists(Path.Combine(Path.GetDirectoryName(Events),@"Scripts\main.lua")))
            throw new IOException("未找到配音桥");
        pos=File.Exists(Events)?new FileInfo(Events).Length:0;
        if(start>=0 && start<=pos)pos=start;
        bool seen=GameRunning();
#if STANDARD
        try { OpusVoice.CheckDecoder(); opusReady=true; }
        catch(Exception ex) { Report("[解码器不可用] "+ex.Message+"，仅播放无损原音"); }
        Report("[就绪] 国语配音 "+Edition.Version+" 标准版  倍速 "+Preferences.Speed()+"%");
#else
        Report("[就绪] 国语配音 "+Edition.Version+"  倍速 "+Preferences.Speed()+"%");
#endif
        Report("[音量] 对白 "+new VoiceLevel().Read()+"%　游戏前台 Ctrl+Shift+F9 降低 / F10 提高　每次 5%");
        Console.CancelKeyPress+=(sender,e)=>{e.Cancel=true;exit=true;};
        int ticks=0, absent=0;
        using(var keys=new VoiceKeys(Report))
        using(var partial=new MemoryStream()) {
            while(!exit) {
                keys.Poll();
                Tick(Events,partial);
                if(++ticks%40==0) {
                    if(GameRunning()) {seen=true; absent=0;}
                    else if(++absent>=(seen?2:15)) break;
                }
                Thread.Sleep(25);
            }
        }
        Finish();
        Report("[结束] 监听已停止");
    }
    static int Main(string[] args) {
#if TEST
        Console.OutputEncoding=new UTF8Encoding(false);
#endif
        bool check=Array.IndexOf(args,"--check")>=0;
        long index=-1;
        if(!check) {
            if(args.Length<1 || args[0]!="--game" || !GameRunning())return 3;
            if(args.Length==2 && (!Int64.TryParse(args[1],out index) || index<0))return 3;
        }
        bool created;
        using(var mutex=new Mutex(true,check?null:@"Local\YijianAudition_1876890",out created)) {
            try {
                if(!created)return 2;
                Qingxu110.Load(Home);
                foreach(string line in File.ReadLines(Path.Combine(Build,"routes.tsv"))) {
                    string[] r=line.Split('\t');
                    if(r.Length==1 && r[0].Length==64) {Routes.Add(r[0],null);continue;}
                    if(r.Length!=7) throw new InvalidDataException("索引损坏");
                    r[3]=Path.GetFullPath(Path.Combine(Root,r[3]));
#if STANDARD
                    bool compressed=Compressed(r[3]);
                    if(!Regex.IsMatch(r[6],"^[0-9a-f]{64}$") || r[3]!=Path.Combine(Root,"audio",r[6].Substring(0,2),r[6]+(compressed?".opus":".wav"))) throw new InvalidDataException("路径不符");
                    int frames;
                    if(compressed && (r[4]!="0" || !int.TryParse(r[5],out frames) || frames<1 || frames>OpusVoice.MaxFrames)) throw new InvalidDataException("标准版音频区间不符");
#else
                    if(!Regex.IsMatch(r[6],"^[0-9a-f]{64}$") || r[3]!=Path.Combine(Root,"audio",r[6].Substring(0,2),r[6]+".wav")) throw new InvalidDataException("路径不符");
#endif
                    Routes.Add(r[0],r);
                    Owners[r[2]]=r;
                }
                link=new AutoLink(Home,Path.GetDirectoryName(Events),Report,()=>Current(Events));
                if(check && !link.Healthy) throw new Exception("过场白名单与路径不一致");
                if(check) {
#if STANDARD
                    OpusVoice.CheckDecoder();
#endif
                    if(Owners.Count!=Edition.Lines || Routes.Count!=87087)throw new InvalidDataException("数量不符");
                    foreach(var r in Owners.Values)if(!File.Exists(r[3]))throw new FileNotFoundException(r[2]);
#if TEST
                    Check();
#endif
                } else Listen(index);
                return 0;
            } catch(Exception ex) {Report("[错误] "+ex.Message);return 1;}
            finally {Audio.Dispose(); if(log!=null) log.Dispose();GC.KeepAlive(mutex);}
        }
    }
}
