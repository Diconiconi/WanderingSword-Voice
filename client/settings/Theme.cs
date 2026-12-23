using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Private family subsets are only needed on Windows installations missing the
// corresponding CJK families. Their bytes stay pinned for the lifetime of GDI+.
internal static class DisplaySupport {
    [DllImport("gdi32.dll")]
    static extern IntPtr AddFontMemResourceEx(IntPtr data,uint length,IntPtr reserved,ref uint count);
    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hwnd);
    internal static float Dpi(Form w){
        try {uint n=GetDpiForWindow(w.Handle);if(n>=48 && n<=960)return n;}
        catch(EntryPointNotFoundException){}
        using(var g=w.CreateGraphics())return g.DpiX;
    }
    internal static Icon AppIcon(){
        try {return Icon.ExtractAssociatedIcon(Application.ExecutablePath);}
        catch(Exception){return null;}
    }
    static readonly PrivateFontCollection fonts=new PrivateFontCollection();
    static readonly System.Collections.Generic.Dictionary<string,FontFamily> local=
        new System.Collections.Generic.Dictionary<string,FontFamily>();
    internal static string Choose(string installed,string embedded,string fallback){
#if !FORCE_PRIVATE_FONTS
        try{using(var f=new FontFamily(installed))return f.Name;}catch(ArgumentException){}
#endif
        if(embedded==null)return fallback;
        string name="YJ Voice "+embedded;
        if(local.ContainsKey(name))return name;
        using(var file=typeof(DisplaySupport).Assembly.GetManifestResourceStream("Font."+embedded)){
            if(file==null)return fallback;
            using(var bytes=new MemoryStream()){
                file.CopyTo(bytes);
                byte[] data=bytes.ToArray();
                var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try{
                    uint count=0;
                    AddFontMemResourceEx(pin.AddrOfPinnedObject(),(uint)data.Length,IntPtr.Zero,ref count);
                    fonts.AddMemoryFont(pin.AddrOfPinnedObject(),data.Length);
                    foreach(var f in fonts.Families){
                        if(f.Name==name)local[name]=f;
                        else f.Dispose();
                    }
                }catch(ArgumentException){return fallback;}
                catch(ExternalException){return fallback;}
            }
        }
        return local.ContainsKey(name)?name:fallback;
    }
    internal static Font FontFor(string face,float size,FontStyle style){
        FontFamily family;
        if(local.TryGetValue(face,out family))
            return new Font(family,size,family.IsStyleAvailable(style)?style:FontStyle.Regular,GraphicsUnit.Pixel);
        try{return new Font(face,size,style,GraphicsUnit.Pixel);}
        catch(ArgumentException){return new Font(FontFamily.GenericSansSerif,size,FontStyle.Regular,GraphicsUnit.Pixel);}
    }
}

// One local UI preference shared by the standalone tools. No game paths or playback writes.
internal sealed class ThemePicker : Button {
#if THEME_TEST
    internal static readonly string FileName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-theme.txt");
#else
    internal static readonly string FileName=Path.Combine(Preferences.Local,"theme.txt");
#endif
    internal event EventHandler Changed;
    internal char Skin {get;private set;}
    internal static Color RGB(int rgb){return Color.FromArgb(unchecked((int)0xff000000)|rgb);}
    internal Color Ink {get{return RGB(Skin=='B'?0xf0e4ca:Skin=='D'?0x231f1b:0x282923);}}
    internal Color Accent {get{return RGB(Skin=='B'?0xe6be7b:Skin=='D'?0xb42c1a:0xa43520);}}
    internal Color Paper {get{return RGB(Skin=='B'?0x0b1a23:Skin=='D'?0xf4eddf:0xf5f1e6);}}
    internal Color Rule {get{return RGB(Skin=='B'?0x495044:Skin=='D'?0xcac1af:0xd6cfbd);}}
    internal Color Muted {get{return RGB(Skin=='B'?0xc4c3b7:Skin=='D'?0x574f42:0x696357);}}
    internal Color OnAccent {get{return Skin=='B'?RGB(0x14202a):RGB(0xfffcf3);}}
    internal static readonly string Sans=DisplaySupport.Choose("Microsoft YaHei UI","Sans","Segoe UI");
    internal static readonly string Serif=DisplaySupport.Choose("Noto Serif SC SemiBold","Serif",Sans);
    internal static readonly string Kai=DisplaySupport.Choose("KaiTi",null,Serif);
    static string Title(char k){return k=='A'?"松壑":k=='D'?"燕影":"月渡";}
    static char ReadSkin(){
        string result=Preferences.Get(FileName);
        return result=="A"?'A':result=="D"?'D':'B';
    }
    Bitmap art;
    float artScale;
    float scale=1;
    bool hover;
    Form owner;
    ContextMenuStrip popup;
    readonly ToolTip tip=new ToolTip();
    internal ThemePicker(){
        SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|
            ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
        SetStyle(ControlStyles.SupportsTransparentBackColor,false);
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        Cursor=Cursors.Hand;
        AccessibleDescription="切换主题";
        tip.SetToolTip(this,"切换主题");
        Apply(ReadSkin());
    }
    protected override void OnParentChanged(EventArgs e){
        if(owner!=null)owner.Activated-=RefreshSelection;
        base.OnParentChanged(e);
        owner=FindForm();
        if(owner!=null)owner.Activated+=RefreshSelection;
    }
    void RefreshSelection(object sender,EventArgs e){Apply(ReadSkin());}
    void ClearArt(){if(art!=null){art.Dispose();art=null;}}
    protected override void Dispose(bool disposing){
        if(disposing){
            if(owner!=null)owner.Activated-=RefreshSelection;
            if(popup!=null)popup.Dispose();
            ClearArt();tip.Dispose();
        }
        base.Dispose(disposing);
    }
    void Apply(char key){
        if(Skin==key)return;
        ClearArt();
        Skin=key;Text=Title(key);BackColor=Paper;
        AccessibleName="切换主题，当前"+Text;
        if(Changed!=null)Changed(this,EventArgs.Empty);
        if(Parent!=null)Parent.Invalidate(true);
    }
    internal void SelectTheme(char key){
        if(key!='A' && key!='B' && key!='D')throw new ArgumentOutOfRangeException("key");
        try { Preferences.Put(FileName,key.ToString()); }
        catch(IOException){SaveError();return;}
        catch(UnauthorizedAccessException){SaveError();return;}
        Apply(key);
    }
    void SaveError(){if(Visible)tip.Show("主题未能保存，请重试",this,0,Height,2000);}
    internal void Place(float factor){
        scale=factor;
        SetBounds((int)Math.Round(585*scale),(int)Math.Round(12*scale),
            (int)Math.Round(72*scale),(int)Math.Round(33*scale));
        Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        PaintSlice(g,this,scale);
        var state=g.Save();
        try { DrawPicker(g); } finally {g.Restore(state);}
    }
    void DrawPicker(Graphics g){
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        bool hot=hover || (popup!=null && popup.Visible);
        if(hot)using(var fill=new SolidBrush(Color.FromArgb(30,Ink)))g.FillRectangle(fill,1,2,70,29);
        using(var p=new Pen(Color.FromArgb(180,Ink),1.3f)){
            g.DrawLines(p,new[]{new PointF(53,15),new PointF(57,19),new PointF(61,15)});
            if(ShowFocusCues && Focused)g.DrawRectangle(p,1,2,69,28);
        }
        Draw(g,Text,Serif,15,hot?Accent:Ink,28,16);
    }
    // Owner-drawn items retain native keyboard navigation, focus and dismissal.
    sealed class Choice : ToolStripMenuItem {
        readonly ThemePicker themes;
        readonly char key;
        internal Choice(ThemePicker picker,char value){
            themes=picker;key=value;Text=Title(key);AccessibleName=Text;
            AutoSize=false;Size=new Size((int)Math.Round(128*themes.scale),(int)Math.Round(38*themes.scale));
            Padding=Margin=Padding.Empty;
        }
        protected override void OnClick(EventArgs e){
            base.OnClick(e);
            themes.SelectTheme(key);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            var state=g.Save();
            using(var fill=new SolidBrush(Selected?Blend(themes.Paper,themes.Ink):themes.Paper))
                g.FillRectangle(fill,0,0,Width,Height);
            g.ScaleTransform(themes.scale,themes.scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            using(var s=new SolidBrush(RGB(key=='B'?0x18374a:key=='A'?0xe1d6bd:0xb5331b)))
            using(var p=new Pen(Color.FromArgb(94,themes.Ink))){
                g.FillEllipse(s,15,12,13,13);g.DrawEllipse(p,15,12,13,13);
            }
            Draw(g,Text,Serif,16,themes.Ink,61,19);
            if(themes.Skin==key)using(var p=new Pen(themes.Accent,1.7f))
                g.DrawLines(p,new[]{new PointF(98,18),new PointF(103,23),new PointF(112,14)});
            g.Restore(state);
        }
        static Color Blend(Color bg,Color fg){
            return Color.FromArgb((bg.R*9+fg.R)/10,(bg.G*9+fg.G)/10,(bg.B*9+fg.B)/10);
        }
    }
    internal ContextMenuStrip BuildMenu(){
        var m=new ContextMenuStrip {ShowImageMargin=false,ShowCheckMargin=false,BackColor=Paper,
            AutoSize=false,RenderMode=ToolStripRenderMode.System,Padding=new Padding(2),AccessibleName="主题"};
        foreach(char key in "ABD")m.Items.Add(new Choice(this,key));
        m.Size=new Size(m.Items[0].Width+4,m.Items[0].Height*3+4);
        m.Closed+=(s,e)=>Invalidate();
        return m;
    }
    protected override void OnClick(EventArgs e){
        base.OnClick(e);
        if(popup!=null)popup.Dispose();
        popup=BuildMenu();
        popup.Show(this,new Point(Width,Height),ToolStripDropDownDirection.BelowLeft);
        if(ShowFocusCues)popup.Items["ABD".IndexOf(Skin)].Select();
        Invalidate();
    }
    internal static void Draw(Graphics g,string text,string face,float size,Color color,float x,float y,
                              FontStyle style=FontStyle.Regular,StringAlignment align=StringAlignment.Center){
        using(var f=DisplaySupport.FontFor(face,size,style))
        using(var b=new SolidBrush(color))
        using(var sf=new StringFormat(StringFormat.GenericTypographic)){
            sf.LineAlignment=StringAlignment.Center;sf.Alignment=align;
            sf.FormatFlags|=StringFormatFlags.NoWrap;
            g.DrawString(text,f,b,new PointF(x,y),sf);
        }
    }
    internal static void Spaced(Graphics g,string text,string face,float size,Color c,float x,float y,float step,
                                FontStyle style=FontStyle.Regular){
        for(int i=0;i<text.Length;i++)Draw(g,text.Substring(i,1),face,size,c,x+i*step,y,style);
    }
    void Seal(Graphics g,float x,float y,float angle){
        var state=g.Save();
        g.TranslateTransform(x,y);g.RotateTransform(angle);
        using(var pen=new Pen(Accent,1)){
            if(Skin=='A')using(var brush=new SolidBrush(Accent))g.FillRectangle(brush,-15,-15,30,30);
            else g.DrawRectangle(pen,-14.5f,-14.5f,29,29);
            g.DrawRectangle(pen,-17,-17,34,34);
        }
        Color c=Skin=='A'?Paper:Accent;
        Spaced(g,"国语",Kai,13,c,-6.5f,-6.5f,13);
        Spaced(g,"配音",Kai,13,c,-6.5f,6.5f,13);
        g.Restore(state);
    }
    void Brand(Graphics g){
        const string title="逸剑风云决";
        if(Skin=='A'){
            int[] xs={74,81,76,81,80},rot={3,-6,0,4,-9};
            for(int i=0;i<5;i++){
                var state=g.Save();
                g.TranslateTransform(xs[i],52+i*44);g.RotateTransform(rot[i]);
                Draw(g,title.Substring(i,1),Kai,44,Ink,0,0,FontStyle.Bold);
                g.Restore(state);
            }
            Seal(g,131,52,4);
        }else if(Skin=='B'){
            Spaced(g,title,Serif,30,RGB(0xf6deb1),62,53,35);
            using(var pen=new Pen(Color.FromArgb(152,Accent)))g.DrawLine(pen,237,42,237,65);
            Spaced(g,"国语配音",Serif,15,Accent,260,53,18);
            using(var p=new Pen(Color.FromArgb(90,Accent)))g.DrawRectangle(p,9,9,702,398);
            using(var p=new Pen(Accent,2)){
                g.DrawLines(p,new[]{new Point(9,27),new Point(9,9),new Point(27,9)});
                g.DrawLines(p,new[]{new Point(693,407),new Point(711,407),new Point(711,389)});
            }
        }else{
            var state=g.Save();
            g.TranslateTransform(329,69);g.RotateTransform(-5);
            Spaced(g,title,Kai,42,Ink,0,0,42,FontStyle.Bold|FontStyle.Italic);
            g.Restore(state);
            Seal(g,550,60,-6);
        }
    }
    void PrepareArt(Size size,float factor){
        if(size.Width<=0 || size.Height<=0)return;
        if(art==null || art.Size!=size || factor!=artScale){
            ClearArt();
            artScale=factor;
            art=new Bitmap(size.Width,size.Height);
            using(var g=Graphics.FromImage(art))
            using(var stream=typeof(ThemePicker).Assembly.GetManifestResourceStream("Theme."+Skin))
            using(var picture=Image.FromStream(stream)){
                g.Clear(Paper);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(picture,new Rectangle(Point.Empty,size));
                using(var p=new Pen(Color.FromArgb(Skin=='B'?70:40,Ink)))
                    g.DrawRectangle(p,0,0,size.Width-1,size.Height-1);
                g.ScaleTransform(factor,factor);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                Brand(g);
            }
        }
    }
    internal void PaintArt(Graphics canvas,Size size,float factor){
        PrepareArt(size,factor);
        if(art!=null)canvas.DrawImageUnscaled(art,0,0);
    }
    // A WinForms child's buffer can be recycled from another button. Give every
    // dirty region its own physical-pixel background, even for WM_PRINTCLIENT.
    internal void PaintSlice(Graphics canvas,Control child,float factor){
        var parent=child.Parent;
        if(parent==null || parent.IsDisposed || parent.Disposing){canvas.Clear(Paper);return;}
        PrepareArt(parent.ClientSize,factor);
        var state=canvas.Save();
        try{
            canvas.SetClip(child.ClientRectangle,CombineMode.Intersect);
            using(var b=new SolidBrush(Paper))canvas.FillRectangle(b,child.ClientRectangle);
            if(art!=null)canvas.DrawImageUnscaled(art,-child.Left,-child.Top);
        }finally{canvas.Restore(state);}
    }
}
