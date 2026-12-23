using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Security.Cryptography;

[assembly:AssemblyTitle("逸剑风云决 · 国语配音设置")]
[assembly:AssemblyFileVersion("0.1.9.0")]
[assembly:AssemblyVersion("0.1.9.0")]

internal static class SplitSettings {
    static readonly string Home=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Bin=Path.GetFullPath(Path.Combine(Home,".."));
    static readonly string VoiceFile=Path.Combine(Preferences.Local,"yuwen-voice.txt");
    // A brief sharing violation should not visually flip an already muted voice.
    static bool voice=true;
    internal static bool VoiceOn(){
        string value=Preferences.Get(VoiceFile);
        if(value=="0")voice=false;
        else if(value=="1" || !File.Exists(VoiceFile))voice=true;
        return voice;
    }
    internal static void SaveVoice(bool value){
        Preferences.Put(VoiceFile,value?"1":"0");voice=value;
    }
#if COMPAT_PROFILE
    internal const string Mode="manual";
#else
    internal const string Mode="normal";
#endif

    internal static string ExpectedHash(string dir){
        string receipt=Path.Combine(dir,"split-018.tsv");
        if(!File.Exists(receipt) || (File.GetAttributes(receipt)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("未找到 0.1.9 安装记录。请从配音安装器打开设置。");
        using(var f=new FileStream(receipt,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var reader=new StreamReader(f)){
            var line=new System.Text.StringBuilder(64);
            while(line.Length<64){
                int c=reader.Read();
                if(c<0 || c==10 || c==13)break;
                line.Append((char)c);
            }
            const string header="YJVoiceSplit\t0.1.9\t"+Mode+"\t";
            if(line.ToString()==header+"standard")return Players.Lite;
            if(line.ToString()==header+"lossless")return Players.Full;
            throw new IOException("安装记录与此设置程序不匹配，请核对配音版本。");
        }
    }
    internal static void VerifyPlayer(Stream file,string expected){
        using(var sha=SHA256.Create()){
            string actual=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
            if(!String.Equals(actual,expected,StringComparison.OrdinalIgnoreCase))
                throw new IOException("播放器与安装记录不符，已停止启动。请核对配音版本。");
        }
    }
#if !THEME_TEST
    static void Recover(string expected){
        if(!Preferences.GameRunning(Bin))return;
        Mutex existing;
        if(Mutex.TryOpenExisting(@"Local\YijianAudition_1876890",out existing)){
            existing.Dispose();return;
        }
        string player=Path.Combine(Home,"Player.exe");
        if((File.GetAttributes(player)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("请检查播放器的安装位置。");
        using(var f=File.OpenRead(player)){
            VerifyPlayer(f,expected);
            using(var process=Process.Start(new ProcessStartInfo(player,"--game"){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Bin})){
                if(process==null)throw new IOException("未能启动配音播放器。");
            }
        }
    }
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
            Recover(ExpectedHash(Home));
            var level=new VoiceLevel(Preferences.Local);
            using(var w=new PanelWindow(level.Read,level.Save,Preferences.Speed,Preferences.SaveSpeed))
                Application.Run(w);
        }catch(Exception e){MessageBox.Show(e.Message,"配音设置",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    }
#endif
}
