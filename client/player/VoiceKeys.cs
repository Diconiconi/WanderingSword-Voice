using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// No keyboard hook or input injection. Own only three hotkeys, only while the game is in front.
sealed class VoiceKeys : IDisposable {
    const int Down=0x6131,Up=0x6132,Yuwen=0x6133;
    const uint Hotkey=0x0312, CtrlShiftOnce=0x4006;
    [StructLayout(LayoutKind.Sequential)]
    struct Message {
        public IntPtr window;
        public uint message;
        public UIntPtr key;
        public IntPtr extra;
        public uint time;
        public int x,y;
        public uint other;
    }
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint vk);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll",EntryPoint="PeekMessageW")]static extern bool PeekMessage(
        out Message msg,IntPtr hwnd,uint min,uint max,uint remove);
    readonly VoiceLevel setting=new VoiceLevel();
    readonly Action<string> log;
    uint last;
    readonly Action mute;
    bool down,up,hero,warned;
    public VoiceKeys(Action<string> logger,Action onMuted){log=logger; mute=onMuted;}
    static uint Front(){
        uint id;
        return GetWindowThreadProcessId(GetForegroundWindow(),out id)==0 ? 0:id;
    }
    static bool IsGame(uint id){
        if(id==0)return false;
        try {
            using(var p=Process.GetProcessById((int)id))
                return string.Equals(p.ProcessName,Preferences.Game,StringComparison.OrdinalIgnoreCase) &&
                    Preferences.SamePath(System.IO.Path.GetFullPath(System.IO.Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,"..",Preferences.Game+".exe")),p.MainModule.FileName);
        } catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        return false;
    }
    static bool Next(out Message m){
        return PeekMessage(out m,new IntPtr(-1),Hotkey,Hotkey,1);
    }
    public void Poll(){
        uint id=Front();
        Message m;
        if(id!=last) {
            Dispose();
            while(Next(out m)){}
            last=id;
            if(IsGame(id)){
                down=RegisterHotKey(IntPtr.Zero,Down,CtrlShiftOnce,0x78);
                up=RegisterHotKey(IntPtr.Zero,Up,CtrlShiftOnce,0x79);
                hero=RegisterHotKey(IntPtr.Zero,Yuwen,CtrlShiftOnce,0x77);
                if(!(down && up && hero) && !warned) {
                    log("[设置] 部分快捷键已被占用，可在配音设置中调整");
                    warned=true;
                }
            }
        }
        if(!down && !up && !hero)return;
        while(Next(out m)){
            int delta=m.key.ToUInt64()==Down && down ? -5 : m.key.ToUInt64()==Up && up ? 5 : 0;
            if(Front()!=last)continue;
            try {
                if(m.key.ToUInt64()==Yuwen && hero){
                    bool active=YuwenVoice.Toggle();
                    if(!active)mute();
                    log(active?"[宇文逸] 配音已开启，从下一句生效":"[宇文逸] 配音已关闭");
                    continue;
                }
                if(delta==0)continue;
                int n=Math.Max(0,Math.Min(200,setting.Read()+delta));
                setting.Save(n);
                log("[音量] 对白 "+n+"%");
            } catch(System.IO.IOException){log("[设置] 配置忙，未保存，请重试");}
              catch(UnauthorizedAccessException){log("[设置] 无法保存到用户配置目录");}
        }
    }
    public void Dispose(){
        if(down)UnregisterHotKey(IntPtr.Zero,Down);
        if(up)UnregisterHotKey(IntPtr.Zero,Up);
        if(hero)UnregisterHotKey(IntPtr.Zero,Yuwen);
        down=up=hero=false;
    }
}
