using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly:AssemblyTitle("逸剑风云决 · 国语配音管理器")]
[assembly:AssemblyProduct("逸剑风云决 · 0.1.9 国语配音")]
[assembly:AssemblyVersion("0.1.9.0")]

internal static partial class Compat {
    internal const string KnownHash="946bba89314d1f614a43485856f6e00beb265fbbbdf9d256a7e96c80e745c76c";
    const string Proxy="dwmapi.dll",Voice="YijianVoice",Frame="ue4ss";
    const string Receipt="YijianVoice/split-018.tsv",Index="YijianVoice/voice.tsv",Stamp="YijianVoice/build/voice-pack.tsv",Routes="YijianVoice/build/routes.tsv",Qing="YijianVoice/build/Qingxu110.tsv",Original="YijianVoice/installed.tsv",ManualReceipt="YijianVoice/compat-017.tsv",Control="YijianVoice/Settings.exe",
        Player="YijianVoice/Player.exe",Lua="ue4ss/Mods/YijianAudition/Scripts/main.lua",Ini="ue4ss/UE4SS-settings.ini",
        Guard="YijianVoice/tools/AutoDialogue/guard.tsv",Placeholder="__YJ_ANSI_BIN__";
    static readonly string[] Roots={Voice,Frame,Proxy};
    static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    static readonly Encoding Utf=new UTF8Encoding(false,true);

    static void Require(bool ok,string msg){if(!ok)throw new InvalidDataException(msg);}
    static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
    static string Sum(byte[] b){using(var sha=SHA256.Create())return Hex(sha.ComputeHash(b));}
    static byte[] Data(string key){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(key)){
            Require(s!=null,"兼容版组件缺失。");
            using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}
        }
    }
    static string At(string parent,string sub) {
        string path=Path.GetFullPath(Path.Combine(parent,sub.Replace('/','\\')));
        Require(path.StartsWith(parent.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase),"子目录无效。");
        return path;
    }
    static bool Exists(string p){
        try{File.GetAttributes(p);return true;}
        catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
    }
    static void Regular(string p){
        Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"检测到链接目录或文件，已保留原件。");
    }
    static void Safe(string path){
        for(string p=path;p!=null;p=Path.GetDirectoryName(p))Regular(p);
    }
    static string Game(string bin){return At(bin,Preferences.Game+".exe");}
    internal static string Normalize(string path){
        if(String.IsNullOrWhiteSpace(path))return null;
        path=path.Trim().Trim('"').Replace('/','\\');
        if(!Regex.IsMatch(path,@"\A[A-Za-z]:\\")||path.IndexOf(':',2)>=0)return null;
        string p=Path.GetFullPath(path);
        if(new DriveInfo(p.Substring(0,3)).DriveType==DriveType.Network)return null;
        if(File.Exists(p))p=Path.GetDirectoryName(p);
        for(int i=0;i<4 && !String.IsNullOrEmpty(p);i++){
            p=p.TrimEnd('\\');if(p.Length<3)return null;
            string bin=At(p,Preferences.Tail);
            if(File.Exists(Game(bin)) || File.Exists(At(bin,Receipt)) || File.Exists(At(bin,Original)) || File.Exists(At(bin,ManualReceipt)))return p;
            if(!CI.Equals(Path.GetFileName(p),new[]{"Win64","Binaries","Wandering_Sword"}[i<3?i:2]))break;
            p=Path.GetDirectoryName(p);
        }
        return null;
    }
    static string Bin(string root){
        Require(!String.IsNullOrWhiteSpace(root)&&CI.Equals(root,Normalize(root)),"请选择《逸剑风云决》游戏根目录或对应的 Win64 文件夹。");
        string bin=At(root,Preferences.Tail);
#if FIXTURE
        Require(bin.StartsWith(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sandbox") + @"\",StringComparison.OrdinalIgnoreCase),"隔离测试仅限模拟目录。");
#endif
        Safe(bin);
        return bin;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint GetShortPathNameW(string path,StringBuilder result,uint capacity);
    static string Code(string bin){
        Require(bin.Length<=127 && bin.IndexOfAny(new[]{'%','!','\r','\n'})<0,"请选择较短的游戏路径，避免 % 和 !。");
        if(bin.All(c=>c<128))return Placeholder;
        byte[] bytes=Encoding.Default.GetBytes(bin);
        if(Encoding.Default.GetString(bytes)==bin)return Hex(bytes);
        var sb=new StringBuilder(512);
        uint n=GetShortPathNameW(bin,sb,512);
        string shortName=sb.ToString();
        Require(n>0&&n<=127&&shortName.All(c=>c>=32&&c<127)&&shortName.IndexOfAny(new[]{'%','!'})<0&&Preferences.SamePath(shortName,bin),
            "系统无法准确表示游戏路径，请使用较短的英文游戏目录。");
        Safe(shortName);
        return Hex(Encoding.ASCII.GetBytes(shortName));
    }
    static void Idle(string bin){
#if !FIXTURE
        foreach(string name in new[]{Preferences.Game,"JH","YijianVoice-Auto","YijianVoice-Auto2","YijianVoice-Auto21"}){
            var running=Process.GetProcessesByName(name);
            foreach(var p in running)p.Dispose();
            Require(running.Length==0,"请先退出游戏。管理器不会关闭游戏。");
        }
        foreach(string leaf in new[]{Player,Control}){
            foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(leaf)))using(p){
                try { Require(!Preferences.SamePath(At(bin,leaf),p.MainModule.FileName),"请关闭配音设置和播放器后重试。"); }
                catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            }
        }
#endif
    }
    static void Empty(string bin){
        foreach(var k in new[]{Proxy,Proxy+".YijianAudition-off",Frame,Voice,"UE4SS.dll","UE4SS-settings.ini"})
            Require(!Exists(At(bin,k)),"已存在配音组件或 UE4SS，未覆盖任何文件。请先用对应的工具卸载或还原。\r\n"+k);
    }
    // Verify only the executable format and identity here. No client or game code is loaded.
    static string Inspect(string bin){
        string exe=Game(bin);Safe(exe);
        using(var f=new FileStream(exe,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var r=new BinaryReader(f)){
            const string error="请选择含 64 位 JH-Win64-Shipping.exe 的原游戏目录。";
            Require(f.Length>=1024 && r.ReadUInt16()==0x5a4d,error);
            f.Position=60;long pe=r.ReadUInt32();
            Require(pe>=64 && pe<=f.Length-128,error);
            f.Position=pe;
            Require(r.ReadUInt32()==0x4550 && r.ReadUInt16()==0x8664 && r.ReadUInt16()>0,error);
            f.Position=pe+22;
            Require((r.ReadUInt16()&0x2002)==2&&r.ReadUInt16()==0x20b,error);
#if FIXTURE
            if(f.Length==4096){f.Position=4095;if(r.ReadByte()==1)return KnownHash;}
#endif
            f.Position=0;
            using(var sha=SHA256.Create())return Hex(sha.ComputeHash(f));
        }
    }
#if !FIXTURE
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool unique;
        using(var mutex=new Mutex(true,@"Local\YijianVoiceManager018",out unique)){
            if(!unique){MessageBox.Show("配音管理器已打开。","逸剑国语配音");return;}
            try{using(var window=new CompatWindow())Application.Run(window);}
            catch(Exception e){MessageBox.Show(e.Message,"逸剑国语配音",MessageBoxButtons.OK,MessageBoxIcon.Information);}
        }
    }
#endif
}
