using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly:AssemblyTitle("逸剑风云决 · 配音冲突助手")]
[assembly:AssemblyProduct("Wandering Sword Voice")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:AssemblyFileVersion("1.0.0.0")]

internal sealed class ConflictWindow : Form {
    static readonly Color Ink=Color.FromArgb(11,26,35),Gold=Color.FromArgb(240,204,138),
        Paper=Color.FromArgb(243,237,221),Muted=Color.FromArgb(179,195,195),Line=Color.FromArgb(62,84,90);
    readonly PictureBox banner=new PictureBox();
    readonly Label location=LabelOf("游戏目录",Muted),heading=LabelOf("",Gold),note=LabelOf("",Paper);
    readonly Button choose=ButtonOf("选择目录",false),check=ButtonOf("重新检测",false),
                    main=ButtonOf("正在检测",true);
    readonly ToolTip hint=new ToolTip();
    readonly Bitmap art;
    readonly Icon appIcon;
    readonly string family;
    Font normal,strong,display;
    float scale;
    string root;
    ConflictGuard.Result state;
    bool busy;

    static Label LabelOf(string caption,Color color){
        return new Label{Text=caption,ForeColor=color,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};
    }
    static Button ButtonOf(string text,bool primary){
        var button=new Button{Text=text,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
            BackColor=primary?Gold:Ink,ForeColor=primary?Ink:Paper,Cursor=Cursors.Hand};
        button.FlatAppearance.BorderColor=primary?Gold:Line;
        button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(255,223,167):Color.FromArgb(26,49,62);
        return button;
    }
    internal ConflictWindow(string initial){
        root=initial;
        Text="逸剑风云决 · 配音冲突助手";
        BackColor=Ink;ForeColor=Paper;
        StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
        DoubleBuffered=true;
        appIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);Icon=appIcon;
        try{using(var f=new FontFamily("Microsoft YaHei UI"))family=f.Name;}
        catch(ArgumentException){family=SystemFonts.MessageBoxFont.Name;}
        using(var image=typeof(ConflictWindow).Assembly.GetManifestResourceStream("moon.png"))
        using(var bitmap=new Bitmap(image))art=new Bitmap(bitmap);
        banner.Paint+=PaintHeader;
        note.AutoEllipsis=true;heading.AutoEllipsis=true;
        Controls.AddRange(new Control[]{banner,location,heading,note,choose,check,main});
        choose.TabIndex=0;check.TabIndex=1;main.TabIndex=2;
        choose.Click+=(s,e)=>Browse();
        check.Click+=(s,e)=>Detect();
        main.Click+=(s,e)=>Confirm();
        Shown+=(s,e)=>Detect();
        FormClosing+=(s,e)=>{if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        using(var g=CreateGraphics())LayoutAt(g.DpiX/96f);
    }
    protected override void Dispose(bool disposing){
        if(disposing){hint.Dispose();art.Dispose();if(appIcon!=null)appIcon.Dispose();FreeFonts();}
        base.Dispose(disposing);
    }
    void FreeFonts(){
        if(normal!=null){normal.Dispose();strong.Dispose();display.Dispose();normal=strong=display=null;}
    }
    int S(int n){return (int)Math.Round(n*scale);}
    Rectangle Box(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(w),S(h));}
    internal void LayoutAt(float zoom){
        var screen=Screen.FromControl(this).WorkingArea;
        scale=Math.Max(.75f,Math.Min(zoom,Math.Min((screen.Width-36)/620f,(screen.Height-80)/398f)));
        SuspendLayout();
        Font oldNormal=normal,oldStrong=strong,oldDisplay=display;
        if(normal==null || normal.Size!=S(15))normal=new Font(family,S(15),GraphicsUnit.Pixel);
        if(strong==null || strong.Size!=S(17))strong=new Font(family,S(17),FontStyle.Bold,GraphicsUnit.Pixel);
        if(display==null || display.Size!=S(26))display=new Font(family,S(26),FontStyle.Bold,GraphicsUnit.Pixel);
        ClientSize=new Size(S(620),S(398));
        banner.Bounds=Box(0,0,620,108);
        location.Bounds=Box(30,116,432,24);location.Font=normal;
        choose.Bounds=Box(482,132,108,38);choose.Font=normal;
        heading.Bounds=Box(30,207,560,31);heading.Font=strong;
        note.Bounds=Box(30,240,560,64);note.Font=normal;note.TextAlign=ContentAlignment.TopLeft;
        check.Bounds=Box(30,325,122,44);check.Font=normal;
        main.Bounds=Box(368,325,222,44);main.Font=strong;
        ResumeLayout();Invalidate(true);
        if(oldNormal!=null && normal!=oldNormal)oldNormal.Dispose();
        if(oldStrong!=null && strong!=oldStrong)oldStrong.Dispose();
        if(oldDisplay!=null && display!=oldDisplay)oldDisplay.Dispose();
    }
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg==0x02e0 && normal!=null && !IsDisposed)LayoutAt((m.WParam.ToInt32()&0xffff)/96f);
    }
    void PaintHeader(object sender,PaintEventArgs e){
        var g=e.Graphics;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(art,Box(320,-25,300,173));
        var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g,"逸剑风云决   ·   国语配音",normal,Box(32,19,310,24),Gold,flags);
        TextRenderer.DrawText(g,"配音冲突助手",display,Box(30,44,350,46),Paper,flags);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(normal==null)return;
        using(var p=new Pen(Line))foreach(int y in new[]{108,189,305})e.Graphics.DrawLine(p,S(30),S(y),S(590),S(y));
        TextRenderer.DrawText(e.Graphics,String.IsNullOrEmpty(root)?"请选择 Wandering Sword":root,
            normal,Box(30,142,432,34),Paper,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
            TextFormatFlags.PathEllipsis|TextFormatFlags.VerticalCenter);
    }
    void Browse(){
        using(var dialog=new FolderBrowserDialog{Description="选择 Wandering Sword 游戏目录，或其下的 Win64 文件夹",ShowNewFolderButton=false}){
            if(!String.IsNullOrEmpty(root))dialog.SelectedPath=root;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            root=SteamLocator.Normalize(dialog.SelectedPath)??dialog.SelectedPath;
            Detect();
        }
    }
    void LockUI(bool value){
        busy=value;choose.Enabled=check.Enabled=main.Enabled=!value;
        UseWaitCursor=value;
    }
    void Waiting(string message){
        LockUI(true);heading.Text=message;note.Text="";main.Text="请稍候";
        hint.SetToolTip(this,root??"");Invalidate();
    }
    async void Detect(){
        if(busy)return;
        Waiting("正在检测游戏目录…");
        var result=await Task.Run(()=>ConflictGuard.Scan(root));
        if(!IsDisposed)Display(result);
    }
    internal void Display(ConflictGuard.Result result){
        state=result;
        LockUI(false);
        switch(state.Action){
            case "backup":heading.Text="发现冲突    "+state.Items;main.Text="备份并停用原框架";break;
            case "restore":heading.Text="已有备份    "+state.Items;main.Text="恢复原框架";break;
            case "none":heading.Text="无需处理";main.Text="关闭";break;
            case "saved":heading.Text="备份完成";main.Text="完成";break;
            case "restored":heading.Text="已恢复原框架";main.Text="完成";break;
            default:heading.Text="暂时无法处理";main.Text="关闭";break;
        }
        heading.ForeColor=state.Action=="blocked"?Color.FromArgb(255,184,153):Gold;
        note.Text=state.Message;hint.SetToolTip(note,state.Message);
        hint.SetToolTip(this,root??"");Invalidate();
    }
    async void Confirm(){
        if(busy || state==null)return;
        bool backup=state.Action=="backup";
        if(!backup && state.Action!="restore"){Close();return;}
        string info=backup?"将原件移入 Win64\\YJVoice-Backup。依赖它们的其他 MOD 会暂时停用。\n卸载配音后，请再次打开本工具恢复原框架。":
            "将备份原件移回 Win64，重新启用原框架。请确认已卸载配音。";
        if(MessageBox.Show(this,root+"\n\n"+state.Items+"\n\n"+info+"\n\n是否继续？",main.Text,
            MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        Waiting(backup?"正在备份并校验…":"正在恢复并校验…");
        try{
            await Task.Run(()=>ConflictGuard.Run(root,state.Action,state.Fingerprint));
            if(!IsDisposed)Display(backup?
                new ConflictGuard.Result("saved","请运行原配音包中的「安装配音.exe」。保留 Win64\\YJVoice-Backup，卸载配音后再打开本助手恢复。"):
                new ConflictGuard.Result("restored","原件已放回 Win64，内容校验通过。"));
        }catch(Exception e){
            if(IsDisposed)return;
            Display(new ConflictGuard.Result("blocked",e.Message));
            MessageBox.Show(this,e.Message,"请重新检测",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
    }
#if !CONFLICT_TEST
    [STAThread]static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        try{
            string root=SteamLocator.Find();
            using(var window=new ConflictWindow(root))Application.Run(window);
        }catch(Exception e){MessageBox.Show(e.Message,"配音冲突助手",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
#endif
}
