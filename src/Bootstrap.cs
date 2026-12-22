using System;
using System.IO;
using System.Windows.Forms;
class Bootstrap {
#if EASY_MEDIA
    static void StartSteamGame(string installed){
        string steam=SteamLocator.Find();
        if(steam==null || !Preferences.SamePath(installed,steam))
            throw new IOException("请在 Steam 中确认游戏库。");
        using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "steam://rungameid/1876890"){UseShellExecute=true})){}
    }
#endif
    static bool NeedsRuntime(string root){
        string game=Path.Combine(root,Preferences.Tail);
        foreach(string dll in new[]{"MSVCP140.dll","MSVCP140_ATOMIC_WAIT.dll","MSVCP140_CODECVT_IDS.dll","VCRUNTIME140.dll","VCRUNTIME140_1.dll"})
            if(!File.Exists(Path.Combine(Environment.SystemDirectory,dll)) && !File.Exists(Path.Combine(game,dll)))return true;
        return false;
    }
    [STAThread]static void Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
            var receipt=Install.Embedded("catalog");
            var previous=Install.Embedded("previous");
#if REMOVE
            bool remove=true;
#else
            bool remove=false;
#endif
            string saved=SteamLocator.Normalize(Preferences.Get(Preferences.Location));
            string root=remove?(saved ?? SteamLocator.Find()):(SteamLocator.Find() ?? saved);
            string action=remove?"卸载":previous!=null?"更新":"安装";
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"资源");
            using(var win=new SetupWindow(root,action,(path,progress)=>{
                try {Install.Run(path,dir,receipt,previous,remove,progress);}
                catch(UnauthorizedAccessException){throw new IOException("没有写入权限。请检查 Steam 游戏库目录权限后重试。");}
                catch(PathTooLongException){throw new IOException("路径过长。请将安装包解压到较短路径，或在 Steam 中选择较短的游戏库路径。");}
            })){
                if(!remove)win.CheckRuntime=NeedsRuntime;
#if EASY_MEDIA
                if(!remove)win.LaunchGame=StartSteamGame;
#endif
                Application.Run(win);
            }
        }catch(Exception e){MessageBox.Show(e.Message,"国语配音",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
