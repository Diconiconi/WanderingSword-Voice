using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;

static class Settings {
    [STAThread]
    static void Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try {
            string root=null;
            foreach(string candidate in new[]{Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."),
                Preferences.Get(Preferences.Location),SteamLocator.Find()}){
                var path=SteamLocator.Normalize(candidate);
                if(path!=null && File.Exists(Path.Combine(path,Preferences.Tail,@"YijianVoice\installed.tsv"))){root=path;break;}
            }
            if(root==null)throw new IOException("请先安装国语配音。");
            string bin=Path.Combine(root,Preferences.Tail);
            string auto=Path.Combine(bin,Preferences.Bridge,"auto.txt");
            // A manual recovery path for hosts that suppress the Lua launch.
            if(Preferences.GameRunning(bin)){
                System.Threading.Mutex m;
                if(System.Threading.Mutex.TryOpenExisting(@"Local\YijianAudition_1876890",out m))m.Dispose();
                else {
                    string exe=Path.Combine(bin,@"YijianVoice\Player.exe");
                    using(var h=System.Security.Cryptography.SHA256.Create())
                    using(var f=File.OpenRead(exe)){
                        if(BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant()!=PlayerBuild.SHA)
                            throw new IOException("请使用当前安装包的配音设置。");
                        using(var p=Process.Start(new ProcessStartInfo(exe,"--game"){UseShellExecute=false,WorkingDirectory=bin})){}
                    }
                }
            }
            var level=new VoiceLevel();
            using(var form=new PanelWindow(level.Read,level.Save,Preferences.Speed,Preferences.SaveSpeed,
                ()=>Preferences.Get(auto)=="1",b=>Preferences.Put(auto,b?"1":"0"))) Application.Run(form);
        }catch(Exception e){MessageBox.Show(e.Message,"国语配音",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    }
}
