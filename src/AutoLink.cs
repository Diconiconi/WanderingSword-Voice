using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Only an in-process, naturally completed output can publish DONE.
// Lua grants the final decision, using the current game UI and this display token.
sealed class AutoLink {
    const string RoutesHash = Edition.Routes, GuardHash=Edition.Guard;
    readonly string dest, nonce=Guid.NewGuid().ToString("N");
    readonly Action<string> report;
    readonly Dictionary<string,string[]> allowed = new Dictionary<string,string[]>();
    string token, owner, next;
    int total;
    // Only the event loop owns this slot. No worker, timer or queue can replay
    // a completion after a manual step. Deadlines are monotonic, not UTC.
    const int HeartbeatMs=180, MaxBusyMs=500, MaxPlayGapMs=850;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Func<bool> canFinish;
    long serial,lastPlay,busySince,pendingStamp;
    int failures;
    bool sentPlay;
    string pending;
    bool healthy;
    public AutoLink(string home,string directory,Action<string> logger,Func<bool> validateFinish=null) {
        canFinish=validateFinish;
        report=logger; dest=Path.Combine(directory,"voice_state.tsv");
        try {
            var guard=Path.Combine(home,@"tools\AutoDialogue\guard.tsv");
            if(Hash(Path.Combine(home,@"build\routes.tsv"))!=RoutesHash || Hash(guard)!=GuardHash)
                throw new InvalidDataException("语音清单或过场表已变化，请重新核准");
            foreach(var line in File.ReadLines(guard)) {
                if(line.StartsWith("key\t")) continue;
                var f=line.Split('\t');
                if(f.Length!=5) throw new InvalidDataException();
                allowed.Add(f[0],f);
            }
            healthy=allowed.Count>0;
        } catch(Exception e){ report("[连播停用] "+e.Message); }
    }
    static string Hash(string path) {
        using(var h=SHA256.Create()) using(var s=File.OpenRead(path))
            return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();
    }
    public bool Healthy {get{return healthy;}}
    public bool Active {get{return token!=null && (pending==null || pending=="PLAY");}}
    public bool NeedsPump {get{return token!=null;}}
    public bool IsAllowed(string key,string id) {
        string[] f;
        return healthy && allowed.TryGetValue(key,out f) && id==f[3];
    }
    public string Next(string[] r) {
        return r!=null && IsAllowed(r[0],r[2]) ? allowed[r[0]][4] : null;
    }
    void Forget() {
        token=null; pending=null; failures=0; sentPlay=false;
    }
    string Label(string action) {
        return action+" "+owner+" → "+next+" display="+token;
    }
    bool Expired(long now) {
        return (failures!=0 && now-busySince>=MaxBusyMs) ||
            ((pending=="PLAY" || pending=="DONE") && now-lastPlay>=MaxPlayGapMs);
    }
    void Drop(string why) {
        string label=Label(pending);
        Forget();
        report("[回执放弃] "+label+" "+why+"，本句不推进");
    }
    void Publish(string status) {
        pending=status;
        pendingStamp=(DateTime.UtcNow.Ticks-621355968000000000L)/10000000;
        TryPublish();
    }
    // One attempt per loop. A retry keeps the original token, sequence and
    // timestamp. In particular it cannot turn a pending DONE back into PLAY.
    void TryPublish() {
        long now=clock.ElapsedMilliseconds;
        if(Expired(now)) { Drop("超过安全时限"); return; }
        string tmp=dest+"."+nonce+".tmp";
        string state=String.Join("\t",new[]{token,nonce,(serial+1).ToString(),pendingStamp.ToString(),pending,owner,next});
        bool committed=false;
        try {
            File.WriteAllText(tmp,state,new UTF8Encoding(false));
            bool exists=File.Exists(dest);
            if(pending=="DONE" && canFinish!=null && !canFinish()) {
                Drop("事件队列变化或正在退出");return;
            }
            if(Expired(clock.ElapsedMilliseconds)) { Drop("提交前已超时");return; }
            if(exists) File.Replace(tmp,dest,null);
            else File.Move(tmp,dest);
            committed=true;
        } catch(Exception e) {
            int error=e.HResult & 0xffff;
            if(!(e is IOException) || (error!=32 && error!=33)) {
                Drop("写入失败 "+error+" "+e.Message);return;
            }
            if(++failures==1) {
                busySince=now;
                report("[回执冲突] "+Label(pending)+" Windows="+error+"，限时重试");
            }
            return;
        } finally {
            if(!committed) {
                try {File.Delete(tmp);} catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
        }
        ++serial;
        long when=clock.ElapsedMilliseconds;
        bool play=pending=="PLAY";
        bool recovered=failures!=0;
        string message=null;
        if(!play || !sentPlay || recovered) {
            message=(recovered?"[回执恢复] ":"[回执] ")+Label(pending)+" 序号="+serial;
            if(pending=="DONE") message+=" 已核准帧="+total;
            if(recovered) message+=" 冲突次数="+failures+" 等待="+(when-busySince)+"ms";
        }
        if(play) {
            lastPlay=when; sentPlay=true; failures=0; pending=null;
        } else Forget();
        if(message!=null) report(message);
    }
    public void Begin(string id,string[] route,int frames) {
        Cancel();
        Forget(); // a failed CANCEL for an older display never follows a new one
        if(!healthy || id==null || !Regex.IsMatch(id,@"\A[0-9a-f-]{10,96}\z")) return;
        token=id; owner=route==null?"-":route[2]; next="-"; total=frames;
        lastPlay=clock.ElapsedMilliseconds;
        if(route==null || frames<=0 || !IsAllowed(route[0],owner)){
            Publish("BLOCK");return;
        }
        next=allowed[route[0]][4];
        Publish("PLAY");
    }
    public void Pulse(){
        if(token==null) return;
        if(pending!=null) TryPublish();
        else if(clock.ElapsedMilliseconds-lastPlay>=HeartbeatMs) Publish("PLAY");
    }
    public void Cancel() {
        if(Active || pending=="DONE") Publish("CANCEL");
    }
    public void Complete(bool deviceDone,int frames,bool queueEmpty) {
        if(!Active) return;
        bool ok=sentPlay && deviceDone && frames==total && total>0 && queueEmpty &&
            clock.ElapsedMilliseconds-lastPlay<MaxPlayGapMs;
        Publish(ok?"DONE":"CANCEL");
    }
}
