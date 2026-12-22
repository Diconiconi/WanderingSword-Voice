using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

internal sealed class SetupWindow : Form
{
    const int W=720, H=416, Header=104;
    readonly string action;
    readonly Action<string,Action<int>> run;
    internal Func<string,bool> CheckRuntime {get;set;}
    // The optional Steam action is armed only after a successful install/update.
    internal Action<string> LaunchGame {get;set;}
    string installedRoot;
    bool launching;
    bool CanLaunch {get{return done && installedRoot!=null && action!="卸载" && LaunchGame!=null;}}
    readonly ThemePicker themes = new ThemePicker { Name="themes", TabIndex=4 };
    readonly TextBox path = new TextBox { Name="gamePath", BorderStyle=BorderStyle.None,
        Visible=false, AccessibleName="游戏目录", TabIndex=0 };
    readonly TextBox error = new TextBox { Name="message", BorderStyle=BorderStyle.None,
        Multiline=true, ReadOnly=true, Visible=false, TabStop=false, AccessibleName="操作提示" };
    readonly SetupButton preview = new SetupButton(3) { Name="directory", AccessibleName="编辑游戏目录",
        TabIndex=0, Cursor=Cursors.IBeam };
    readonly SetupButton browse = new SetupButton(1) { Name="browse", Text="浏览", AccessibleName="浏览游戏目录", TabIndex=1 };
    readonly SetupButton primary = new SetupButton(2) { Name="primary", TabIndex=2 };
    readonly SetupButton dismiss = new SetupButton(0) { Name="dismiss", AccessibleName="关闭", TabIndex=3 };
    readonly ToolTip tip=new ToolTip();
    bool ready, busy, done, changing;
    int progress, operation;
    float scale=1f;
    Font editFont, infoFont;
    int left, width, ruleY, buttonY;
    bool moon { get { return themes.Skin=='B'; } }
    bool poster { get { return themes.Skin=='D'; } }

    public SetupWindow(string initialGamePath, string action, Action<string,Action<int>> run)
    {
        if(action!="安装" && action!="卸载" && action!="更新")throw new ArgumentException("action");
        if(run==null)throw new ArgumentNullException("run");
        this.action=action; this.run=run;
        Text="逸剑风云决 · 国语配音";
        Icon=DisplaySupport.AppIcon();
        AccessibleName=Text+" "+action;
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        DoubleBuffered=true;
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false; MinimizeBox=false;
        SetStyle(ControlStyles.ResizeRedraw,true);
        primary.Text="一键"+action;
        Controls.AddRange(new Control[]{path,preview,browse,primary,dismiss,error,themes});
        AcceptButton=primary;
        browse.Click+=(s,e)=>Choose();
        primary.Click+=(s,e)=>StartAction();
        dismiss.Click+=(s,e)=>{if(!busy)Close();};
        themes.Changed+=(s,e)=>Arrange();
        tip.SetToolTip(browse,"浏览游戏目录");
        // Render two tidy lines at rest. Editing always uses the unabridged, single-line path.
        preview.Click+=(s,e)=>{
            if(busy || done)return;
            path.Visible=true;
            path.Focus();
            path.SelectAll();
            preview.Visible=false;
            Invalidate();
        };
        path.Leave+=(s,e)=>{
            if(!ready)return;
            preview.Visible=true;path.Visible=false;
            Invalidate();
        };
        path.TextChanged+=(s,e)=>{
            preview.Text=path.Text;
            tip.SetToolTip(preview,path.Text);
            if(!changing && !busy && !done) {error.Visible=false;error.Clear();Invalidate();}
        };
        path.Text=initialGamePath??"";
        Fit(DisplaySupport.Dpi(this),Screen.FromControl(this).WorkingArea);
        ActiveControl=String.IsNullOrEmpty(initialGamePath)?browse:primary;
        ready=true;
    }

    void Choose()
    {
        if(busy || done)return;
        using(var dialog=new FolderBrowserDialog{Description="选择《逸剑风云决》游戏目录或 Steam 库",ShowNewFolderButton=false})
        {
            if(System.IO.Directory.Exists(path.Text))dialog.SelectedPath=path.Text;
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            SelectFolder(dialog.SelectedPath);
        }
    }
    string SelectFolder(string input)
    {
        string root=SteamLocator.Normalize(input);
        changing=true;
        path.Text=root??input??"";
        path.SelectionStart=0; path.SelectionLength=0;
        changing=false;
        if(root==null) Fail("未找到游戏程序，请重新选择游戏目录。");
        else { error.Visible=false;error.Clear(); Invalidate(); }
        return root;
    }
    void Fail(string message)
    {
        error.Text=String.IsNullOrWhiteSpace(message)?action+"失败，请重试。":message;
        MeasureError();
        error.SelectionStart=0; error.SelectionLength=0;
        error.Visible=true;
        Invalidate();
    }
    void MeasureError()
    {
        Size needed=TextRenderer.MeasureText(error.Text,infoFont,new Size(error.Width-4,Int32.MaxValue),
            TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl);
        error.ScrollBars=needed.Height>error.Height ? ScrollBars.Vertical : ScrollBars.None;
    }
    void ControlsForState()
    {
        preview.Enabled=browse.Enabled=path.Enabled=!busy && !done;
        dismiss.Enabled=primary.Enabled=!busy;
        primary.Text=done?(CanLaunch?"启动游戏":"完成"):busy?"正在"+action:"一键"+action;
        Invalidate();
    }
    void StartAction()
    {
        if(busy || launching)return;
        if(done){
            if(CanLaunch){
                launching=true;
                try { LaunchGame(installedRoot); }
                catch(Exception){
                    launching=false;
                    LaunchGame=null;
                    ControlsForState();
                    Fail("配音已就绪，请从 Steam 库启动游戏。");
                    return;
                }
            }
            Close();return;
        }
        string root=SelectFolder(path.Text);
        if(root==null)return;
        busy=true; progress=0;
        int ticket=++operation;
        ControlsForState();
        ThreadPool.QueueUserWorkItem(delegate {
            string failure=null;
            int last=0;
            try
            {
                run(root,delegate(int value) {
                    int next=Math.Min(100,value);
                    if(next<=last)return;
                    last=next;
                    Post(ticket,delegate {
                        if(next<=progress)return;
                        progress=next;
                        Invalidate(new Rectangle(Px(left-2),Px(buttonY+62),Px(width+6),Px(32)));
                    });
                });
            }
            catch(Exception e) {failure=String.IsNullOrWhiteSpace(e.Message)?action+"失败":e.Message;}
            Post(ticket,delegate {
                busy=false; done=failure==null; progress=done?100:0;
                installedRoot=done?root:null;
                ControlsForState();
                if(!done) Fail(failure);
                else if(CheckRuntime!=null && CheckRuntime(root)){
                    LaunchGame=null;
                    ControlsForState();
                    var answer=MessageBox.Show(this,action+"已完成。未检测到完整的 Microsoft Visual C++ x64 运行库。启动游戏前是否打开微软官方下载说明？",
                        "Visual C++ x64",MessageBoxButtons.YesNo,MessageBoxIcon.Information);
                    if(answer==DialogResult.Yes){
                        const string url="https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist";
                        try {System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});}
                        catch(Exception){MessageBox.Show(this,url,"Visual C++ x64");}
                    }
                }
            });
        });
    }
    void Post(int ticket,Action work)
    {
        try {BeginInvoke((MethodInvoker)delegate {if(busy && ticket==operation && !IsDisposed)work();});}
        catch(InvalidOperationException) { /* the window was disposed by the host */ }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if(busy)e.Cancel=true;
    }
    protected override bool ProcessCmdKey(ref Message m,Keys key)
    {
        if(key==Keys.Escape){if(!busy)Close();return true;}
        return base.ProcessCmdKey(ref m,key);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            ready=false;
            tip.Dispose();
            if(editFont!=null){editFont.Dispose();editFont=null;}
            if(infoFont!=null){infoFont.Dispose();infoFont=null;}
        }
        base.Dispose(disposing);
    }

    int Px(float x){return (int)Math.Round(x*scale);}
    void Fit(float dpi,Rectangle area)
    {
        float previousScale=scale;
        scale=Math.Max(.5f,Math.Min(dpi/96f,Math.Min((area.Width-10f)/W,(area.Height-10f)/H)));
        ClientSize=new Size(Px(W),Px(H));
        // WinForms keeps the old Font for an equal assignment. Disposing it would
        // leave hidden text boxes with an invalid font when their handles are created.
        if(editFont==null || previousScale!=scale)
        {
            Font old=editFont, oldInfo=infoFont;
            editFont=new Font("Segoe UI",15*scale,GraphicsUnit.Pixel);
            infoFont=DisplaySupport.FontFor(ThemePicker.Sans,13*scale,FontStyle.Regular);
            path.Font=editFont;error.Font=infoFont;
            if(old!=null)old.Dispose();
            if(oldInfo!=null)oldInfo.Dispose();
        }
        Arrange();
    }
    void Arrange()
    {
        SuspendLayout();
        left=moon?48:poster?312:320;
        width=moon?340:poster?357:350;
        ruleY=moon?258:poster?266:231;
        buttonY=moon?290:poster?297:272;
        BackColor=path.BackColor=error.BackColor=themes.Paper;
        path.ForeColor=themes.Ink;
        error.ForeColor=moon?Color.FromArgb(255,184,151):Color.FromArgb(151,49,29);
        path.SetBounds(Px(left),Px(ruleY-33)-path.PreferredHeight/2,Px(width-48),path.PreferredHeight);
        error.SetBounds(Px(left),Px(buttonY+65),Px(width),Px(398-buttonY-65));
        if(error.TextLength>0)MeasureError();
        preview.Place(themes,scale,left,ruleY-60,width-48,54);
        browse.Place(themes,scale,left+width-42,ruleY-55,42,44);
        if(moon)primary.Place(themes,scale,left-5,buttonY,width+10,59);
        else if(poster)primary.Place(themes,scale,left,buttonY,width,55);
        else primary.Place(themes,scale,left+width-165,buttonY,169,57);
        dismiss.Place(themes,scale,666,9,40,40);
        themes.Place(scale);
        ResumeLayout();
        Invalidate(true);
    }
    protected override void WndProc(ref Message m)
    {
        if(ready && m.Msg==0x02E0 && m.LParam!=IntPtr.Zero)
        {
            int x=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,0);
            int y=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,4);
            Rectangle work=Screen.FromPoint(new Point(x,y)).WorkingArea;
            Fit(m.WParam.ToInt32()&65535,work);
            Location=new Point(Math.Max(work.X,Math.Min(work.Right-Width,x)),
                               Math.Max(work.Y,Math.Min(work.Bottom-Height,y)));
            m.Result=IntPtr.Zero;return;
        }
        base.WndProc(ref m);
        if(ready && m.Msg==0x84 && m.Result==(IntPtr)1)
        {
            long xy=m.LParam.ToInt64();
            Point point=PointToClient(new Point(unchecked((short)xy),unchecked((short)(xy>>16))));
            if(point.Y<Px(Header) && !dismiss.Bounds.Contains(point) && !themes.Bounds.Contains(point))m.Result=(IntPtr)2;
        }
    }

    static void Stroke(Graphics g,Color c,float width,params float[] xy)
    {
        var p=new PointF[xy.Length/2];
        for(int j=0;j<p.Length;j++)p[j]=new PointF(xy[2*j],xy[2*j+1]);
        using(var pen=new Pen(c,width){LineJoin=LineJoin.Round})g.DrawLines(pen,p);
    }
    static void Frame(Graphics g,Color color,float x,float y,float w,float h)
    {
        using(var pen=new Pen(color))g.DrawRectangle(pen,x,y,w,h);
    }
    // Headings and button labels use optical spacing, independent of the path's Latin font.
    static void Caption(Graphics g,string text,bool sans,float x,float y,float size,float spacing,Color color,
                        bool bold=false,bool center=false)
    {
        float step=size+spacing;
        x+=center?-(text.Length-1)*step/2:size/2;
        ThemePicker.Spaced(g,text,sans?ThemePicker.Sans:ThemePicker.Serif,size,color,x,y,step,
            bold && (sans || ThemePicker.Serif=="SimSun")?FontStyle.Bold:FontStyle.Regular);
    }
    sealed class SetupButton : Button
    {
        readonly int type;
        bool hot,pressed;
        float scale;
        ThemePicker theme;
        public SetupButton(int kind)
        {
            type=kind;Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|
                     ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            SetStyle(ControlStyles.SupportsTransparentBackColor,false);
            UseMnemonic=false;
        }
        public void Place(ThemePicker picker,float s,int x,int y,int w,int h)
        {
            theme=picker;scale=s;BackColor=theme.Paper;
            SetBounds((int)Math.Round(x*s),(int)Math.Round(y*s),(int)Math.Round(w*s),(int)Math.Round(h*s));
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=pressed=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
        void DrawDirectory(Graphics g,float w,float h)
        {
            if(String.IsNullOrEmpty(Text)){
                Caption(g,"请选择游戏目录",true,0,h/2,15,1,theme.Muted);return;
            }
            using(var f=new Font("Segoe UI",15,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(theme.Ink))
            using(var sf=new StringFormat(StringFormat.GenericTypographic))
            {
                sf.LineAlignment=StringAlignment.Center;
                sf.FormatFlags|=StringFormatFlags.NoWrap;
                string value=Text;
                // Prefer a directory boundary. Ellipsis is for display only.
                if(g.MeasureString(value,f,Int32.MaxValue,sf).Width>w){
                    int split=-1;
                    for(int i=1;i<value.Length;i++){
                        if(value[i-1]!='\\' && value[i-1]!='/')continue;
                        if(split<0 || Math.Abs(2*i-value.Length)<Math.Abs(2*split-value.Length))split=i;
                    }
                    if(split>0){
                        sf.Trimming=StringTrimming.EllipsisPath;
                        g.DrawString(value.Substring(0,split),f,b,new RectangleF(0,h/2-23,w,23),sf);
                        g.DrawString(value.Substring(split),f,b,new RectangleF(0,h/2,w,23),sf);
                        return;
                    }
                }
                sf.Trimming=StringTrimming.EllipsisPath;
                g.DrawString(value,f,b,new RectangleF(0,0,w,h),sf);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            if(scale<=0 || theme==null){g.Clear(BackColor);return;}
            theme.PaintSlice(g,this,scale);
            var state=g.Save();
            try { PaintFace(g); } finally {g.Restore(state);}
        }
        void PaintFace(Graphics g)
        {
            g.ScaleTransform(scale,scale); g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            float w=Width/scale,h=Height/scale,x=w/2,y=h/2;
            bool hover=Enabled&&hot;
            Color ink=!Enabled?theme.Muted:hover?theme.Accent:theme.Ink;
            if(type==0 || type==1)
            {
                if(hover)using(var b=new SolidBrush(Color.FromArgb(pressed?45:22,theme.Accent)))
                    g.FillEllipse(b,x-16,y-16,32,32);
                if(type==0){
                    Stroke(g,ink,1.35f,x-6,y-6,x+6,y+6);
                    Stroke(g,ink,1.35f,x+6,y-6,x-6,y+6);
                }else{
                    Stroke(g,ink,1.45f,x-9,y+7,x-9,y-7,x-3,y-7,x-1,y-5,x+8,y-5,x+8,y-2);
                    Stroke(g,ink,1.45f,x-9,y+7,x-6,y-2,x+10,y-2,x+7,y+7,x-9,y+7);
                }
            }
            else if(type==3)DrawDirectory(g,w,h);
            else
            {
                bool moon=theme.Skin=='B',poster=theme.Skin=='D';
                if(poster)
                {
                    var shape=new[]{new PointF(5,3),new PointF(w,3),new PointF(w-5,h-3),new PointF(0,h-3)};
                    using(var b=new SolidBrush(theme.Accent))g.FillPolygon(b,shape);
                    if(hover)using(var b=new SolidBrush(pressed?Color.FromArgb(32,Color.Black):Color.FromArgb(22,Color.White)))g.FillPolygon(b,shape);
                }
                else
                {
                    Frame(g,theme.Accent,1,1,w-2,h-2);
                    if(moon){
                        using(var gold=new LinearGradientBrush(new PointF(0,0),new PointF(w,0),
                            Color.FromArgb(191,154,95),Color.FromArgb(203,170,110))){
                            gold.InterpolationColors=new ColorBlend{
                                Colors=new[]{Color.FromArgb(191,154,95),Color.FromArgb(247,216,151),Color.FromArgb(203,170,110)},
                                Positions=new[]{0f,.52f,1f}};
                            g.FillRectangle(gold,5,5,w-10,h-10);
                        }
                    }else using(var b=new SolidBrush(theme.Accent))g.FillRectangle(b,4,4,w-8,h-8);
                    if(hover)using(var b=new SolidBrush(pressed?Color.FromArgb(32,Color.Black):Color.FromArgb(22,Color.White)))
                        g.FillRectangle(b,4,4,w-8,h-8);
                }
                Caption(g,Text,poster,x,y+(hover&&pressed?1:0),19,4,theme.OnAccent,true,true);
            }
            if(Focused&&ShowFocusCues){
                int margin=type==2?8:1;
                Frame(g,type==2?theme.OnAccent:theme.Accent,margin,margin,w-2*margin,h-2*margin);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if(!ready)return;
        var g=e.Graphics;
        var state=g.Save();
        try { PaintBody(g); } finally {g.Restore(state);}
    }
    void PaintBody(Graphics g)
    {
        themes.PaintArt(g,ClientSize,scale);
        g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        if(poster)Stroke(g,themes.Ink,3,left,114,left+width,114);
        Caption(g,action+"配音",poster,left,moon?132:poster?151:90,moon?21:poster?20:27,
            poster?2:3,themes.Ink,true);
        Caption(g,"游戏目录",poster,left,ruleY-74,17,2,themes.Muted);
        Stroke(g,path.Focused?themes.Accent:themes.Rule,path.Focused?2:1,left,ruleY,left+width,ruleY);
        if(error.TextLength>0)return;
        if(busy){
            float y=buttonY+77;
            Stroke(g,themes.Rule,3,left,y,left+width-55,y);
            if(progress>0)Stroke(g,themes.Accent,3,left,y,left+(width-55)*progress/100f,y);
            ThemePicker.Draw(g,progress+"%","Segoe UI",15,themes.Ink,left+width,y,FontStyle.Regular,StringAlignment.Far);
        }else if(done || action=="卸载"){
            Caption(g,done?action+"完成":"将卸载此处的国语配音",true,left,buttonY+79,14,1,
                done?themes.Accent:themes.Muted);
        }
    }
}
