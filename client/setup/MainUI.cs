using System;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class CompatWindow {
    const int W=666,H=418;
    readonly PathField game=new PathField("游戏目录","选择 Wandering Sword 或 Win64 文件夹",0);
    readonly PathField media=new PathField("语音库","拖入语音库 ZIP，无需解压",2);
    readonly Command browse=new Command("选择目录",1),archive=new Command("选择 ZIP",3),folder=new Command("资源目录",4);
    readonly Command install=new Command("安装配音",5,true),update=new Command("更新软件",6,true),
        remove=new Command("卸载配音",9),change=new Command("更新语音",8),settings=new Command("配音设置",7,true),
        stop=new Command("取消",10),wait=new Command("正在检查",11,true);
    readonly TextBox note=new TextBox{ReadOnly=true,TabStop=false,BorderStyle=BorderStyle.None,
        Multiline=true,BackColor=Ink,ForeColor=Muted,AccessibleName="操作提示"};
    readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=110};
    readonly Bitmap moon;
    readonly Icon icon;
    readonly string sans,serif;
    float scale=1;
    string root,action;
    Compat.State state;
    bool busy;
    int shown,reported;
    CancellationTokenSource cancel;
    internal CompatWindow(){
        Text="逸剑风云决 · 配音管理器";
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;DoubleBuffered=true;
        BackColor=Ink;ForeColor=Paper;
        try{icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);Icon=icon;}catch{}
        sans=Family("Microsoft YaHei UI",SystemFonts.MessageBoxFont.Name);
        serif=Family("Noto Serif SC SemiBold",Family("SimSun",sans));
        using(var stream=typeof(CompatWindow).Assembly.GetManifestResourceStream("moon.png"))
            if(stream!=null)using(var image=new Bitmap(stream))moon=new Bitmap(image);
        Controls.AddRange(new Control[]{game,browse,media,archive,folder,install,update,remove,change,settings,stop,wait,note});
        game.Edited=Lookup;media.Edited=SelectMedia;
        browse.Click+=(o,e)=>ChooseFolder(true);
        folder.Click+=(o,e)=>ChooseFolder(false);
        archive.Click+=(o,e)=>ChooseZip(false);
        install.Click+=(o,e)=>Start(Compat.Job.Install,media.Text);
        update.Click+=(o,e)=>Start(Compat.Job.Upgrade,null);
        remove.Click+=(o,e)=>Start(Compat.Job.Remove,null);
        change.Click+=(o,e)=>ChooseZip(true);
        settings.Click+=(o,e)=>{
            if(!busy&&state!=null&&state.Ready)try{Compat.Settings(root);}catch(Exception ex){Failure(ex);}
        };
        stop.Click+=(o,e)=>{
            if(cancel==null||Volatile.Read(ref reported)>=99)return;
            cancel.Cancel();Message("取消中，请等待清理完成。");Commands();
        };
        DragEnter+=(o,e)=>e.Effect=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
        DragDrop+=(o,e)=>{
            if(busy)return;
            try{
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths==null||paths.Length!=1)return;
                var p=paths[0];
                if(p.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||IsFolder(p)){
                    if(state==null)SelectMedia(p);else if(state.Ready)Start(Compat.Job.Replace,p);
                }else Lookup(p);
            }catch(Exception ex){Failure(ex);}
        };
        tick.Tick+=(o,e)=>{int value=Volatile.Read(ref reported);if(value!=shown){shown=value;Commands();Invalidate();}};
        FormClosing+=(o,e)=>{
            if(busy&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Message("请等待完成，或在收尾前点击取消。");}
        };
        using(var g=CreateGraphics())Fit(g.DpiX/96f);
#if !PREVIEW
        Shown+=(o,e)=>Lookup(null);
#endif
    }
    void Fit(float zoom){
        var desk=Screen.FromControl(this).WorkingArea;
        scale=Math.Max(.65f,Math.Min(zoom,Math.Min((desk.Width-24f)/W,(desk.Height-74f)/H)));
        SuspendLayout();
        ClientSize=new Size(S(W),S(H));
        game.Bounds=Box(34,166,472,36);browse.Bounds=Box(522,161,110,38);
        media.Bounds=Box(34,241,353,36);folder.Bounds=Box(522,236,110,38);archive.Bounds=Box(403,236,108,38);
        note.Bounds=Box(34,289,598,39);
        install.Bounds=update.Bounds=Box(34,343,598,48);
        remove.Bounds=Box(34,343,132,48);change.Bounds=Box(178,343,147,48);settings.Bounds=Box(337,343,295,48);
        stop.Bounds=Box(34,343,145,48);wait.Bounds=Box(191,343,441,48);
        foreach(Control c in Controls)c.Font=Face(15);
        install.Font=settings.Font=update.Font=wait.Font=Face(17,true);note.Font=Face(14);
        Commands();ResumeLayout();Invalidate(true);
    }
    void Commands(){
        bool ready=state!=null&&state.Ready;
        game.Enabled=browse.Enabled=!busy;
        media.Visible=archive.Visible=folder.Visible=state==null;
        media.Enabled=archive.Enabled=folder.Enabled=!busy;
        install.Visible=!busy&&state==null;
        install.Enabled=!busy&&state==null&&root!=null&&media.Text.Length>0;
        update.Visible=!busy&&state!=null&&!ready;
        remove.Visible=change.Visible=settings.Visible=!busy&&ready;
        stop.Visible=wait.Visible=busy;
        stop.Enabled=cancel!=null&&!cancel.IsCancellationRequested&&shown<99;
        stop.Text=shown>=99?"正在收尾":cancel!=null&&cancel.IsCancellationRequested?"正在取消":"取消";
        wait.Enabled=false;wait.Text=action+(shown>0?"   "+shown+"%":"");
        tip.SetToolTip(game,game.Text);tip.SetToolTip(media,media.Text);
    }
    void Hint(){
        if(state!=null)Message(!state.Ready?"保留已安装的语音库和个人设置，无需重新下载语音。":"Ctrl + Shift + F8    开关宇文逸配音");
        else Message("首次安装请选择标准版或无损版语音库，任选一份即可。");
    }
    static bool IsFolder(string dir){
        return Directory.Exists(dir)&&(File.Exists(Path.Combine(dir,"voice.tsv"))||File.Exists(Path.Combine(dir,"core.bin"))
            ||File.Exists(Path.Combine(dir,@"资源\core.bin")));
    }
    void Begin(string what){
        busy=true;action=what;shown=reported=0;Commands();tick.Start();Invalidate();
    }
    void End(){
        tick.Stop();busy=false;
        if(cancel!=null){cancel.Dispose();cancel=null;}
        if(!IsDisposed){Commands();Invalidate();}
    }
    async void Lookup(string input){
        if(busy)return;
        try{
            Begin("正在检测");
            root=null;state=null;
            if(input==null){
                try{AllowDrop=true;}catch(InvalidOperationException){}
                string dir=AppDomain.CurrentDomain.BaseDirectory;
                if(IsFolder(dir))media.Text=dir;
                else{
                    var z=Directory.GetFiles(dir,"*语音库*.zip");if(z.Length==1)media.Text=z[0];
                }
                input=await Task.Run(()=>Compat.Detect());
            }
            game.Text=input??"";
            if(!String.IsNullOrWhiteSpace(input)){
                var resolved=Compat.Normalize(input);
                if(resolved==null)throw new IOException("请选择包含游戏本体的游戏目录或 Win64 文件夹。");
                state=await Task.Run(()=>Compat.InspectInstall(resolved));
                root=resolved;game.Text=resolved;
            }
            Hint();
        }catch(Exception e){Failure(e);}finally{End();}
    }
    void SelectMedia(string path){
        if(busy||state!=null)return;
        media.Text=(path??"").Trim().Trim('"');Hint();Commands();
    }
    void ChooseZip(bool replace){
        if(busy)return;
        try{
            using(var dlg=new OpenFileDialog{Title=replace?"选择同音质的语音库或语音补丁":"选择语音库 ZIP 或原始完整包",Filter="配音 ZIP|*.zip"}){
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                if(replace)Start(Compat.Job.Replace,dlg.FileName);else SelectMedia(dlg.FileName);
            }
        }catch(Exception e){Failure(e);}
    }
    void ChooseFolder(bool target){
        if(busy)return;
        try{
            using(var dlg=new FolderBrowserDialog{ShowNewFolderButton=false,
                Description=target?"选择游戏根目录或 Win64":"选择语音库解压目录或原 0.1.7 的资源文件夹"}){
                if(dlg.ShowDialog(this)!=DialogResult.OK)return;
                if(target)Lookup(dlg.SelectedPath);else SelectMedia(dlg.SelectedPath);
            }
        }catch(Exception e){Failure(e);}
    }
    async void Start(Compat.Job job,string src){
        if(busy||root==null)return;
        string dest=root;
        var old=state;
        if((job==Compat.Job.Install)!=(old==null))return;
        if(job==Compat.Job.Remove&&!Confirm("卸载配音","移除本目录的配音软件和语音库，保留个人设置？\r\n\r\n"+dest))return;
        if(job==Compat.Job.Replace&&!Confirm("更新语音","仅更新语音数据，保留现有软件和设置？\r\n\r\n"+Path.GetFileName(src)))return;
        string name=job==Compat.Job.Install?"安装配音":job==Compat.Job.Upgrade?"更新软件":job==Compat.Job.Remove?"卸载配音":"更新语音";
        cancel=new CancellationTokenSource();
        var ct=cancel.Token;
        Begin(name);
        try{
            Message("正在核对文件，请勿启动游戏。");
            string hash=null;
            if(job==Compat.Job.Install){
                hash=await Task.Run(()=>Compat.Preflight(dest),ct);
                ct.ThrowIfCancellationRequested();
                if(hash!=Compat.KnownHash&&!Confirm("未验证的游戏版本","此构建尚未实测，将安装手动切句兼容版。可能出现启动、操作或配音异常。\r\n\r\n"+
                    dest+"\r\n\r\n安装 UE4SS 和配音组件？游戏本体保持原样。")){
                    Message("已放弃安装。");return;
                }
            }
            await Task.Run(()=>Compat.Run(dest,old,job,src,hash,k=>Interlocked.Exchange(ref reported,k),ct),ct);
            state=await Task.Run(()=>Compat.InspectInstall(dest));
            if(state==null)Message("配音已卸载。");
            else if(NeedsRuntime(dest))Message("操作完成。未检测到完整的 Microsoft Visual C++ x64 运行库。",true);
            else Message(name+"完成。游戏中按 Ctrl + Shift + F8 开关宇文逸配音。");
        }catch(OperationCanceledException){Message("已取消。");}
        catch(Exception ex){
            Failure(ex);
            try{state=Compat.InspectInstall(dest);}catch{root=null;state=null;}
        }finally{End();}
    }
}
