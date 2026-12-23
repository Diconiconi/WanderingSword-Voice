using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// All dimensions are in 96 dpi logical pixels. Preferences belong to the host.
internal sealed class PanelWindow : Form {
    const int W=720,H=416,HeaderH=85;
    readonly ThemePicker themes=new ThemePicker {Name="themes",TabStop=false};
    bool night {get{return themes.Skin=='B';}}
    bool red {get{return themes.Skin=='D';}}
    int L {get{return night?48:red?312:320;}}
    int R {get{return night?387:red?669:670;}}
    int VolY {get{return night?162:red?188:123;}}
    int VolumeLabel {get{return night?125:red?151:76;}}
    int SpeedY {get{return night?272:red?290:252;}}
    int SpeedLabel {get{return night?230:red?249:203;}}
    int VoiceY {get{return night?347:red?354:342;}}
    int TopRule {get{return night?197:red?219:163;}}
    int BottomRule {get{return night?310:red?322:297;}}
    const int DismissGroup=3;
    const int ThemeGroup=DismissGroup+1,GroupCount=ThemeGroup+1;
    int MinusX {get{return L+10;}}
    int PlusX {get{return R-10;}}
    int TrackX {get{return L+38;}}
    int TrackEnd {get{return R-38;}}
    float Step {get{return (R-L)/6f;}}
    const int None=-1,Down=0,Slide=1,Up=2,Options=3,Voice=9,Dismiss=10;
    static readonly int[] Speeds={75,90,100,110,125,150};
    static readonly string[] RateText={"0.75×","0.9×","1×","1.1×","1.25×","1.5×"};
    Color Ink {get{return themes.Ink;}}
    Color Accent {get{return themes.Accent;}}
    readonly Func<int> getVol,getSpeed;
    readonly Action<int> setVol,setSpeed;
    readonly Timer refresh=new Timer {Interval=90};
    readonly ToolTip error=new ToolTip {IsBalloon=false};
    int volume=100,speed=100,over=None,pressed=None,focusGroup,polls;
    bool voiced=true,volumeDirty,keyboard,ready;
    float scale=1;
    public PanelWindow(Func<int> readVolume,Action<int> writeVolume,
            Func<int> readSpeed,Action<int> writeSpeed){
        getVol=readVolume;setVol=writeVolume;getSpeed=readSpeed;setSpeed=writeSpeed;
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;
        MinimizeBox=false;
        Text="逸剑风云决 · 国语配音";
        Icon=DisplaySupport.AppIcon();
        AccessibleName=Text;
        DoubleBuffered=true;
        BackColor=themes.Paper;
        Controls.Add(themes);
        themes.Enter+=(s,e)=>{focusGroup=ThemeGroup;Invalidate();};
        themes.Changed+=(s,e)=>{
            pressed=None;Capture=false;Hover(None);
            BackColor=themes.Paper;
            Invalidate(true);
        };
        SetStyle(ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
        Fit(DisplaySupport.Dpi(this),Screen.FromControl(this).WorkingArea);
        Reload();
        refresh.Tick+=Tick;
        ready=true;
    }
    protected override void OnLoad(EventArgs e){
        if(StartPosition==FormStartPosition.CenterScreen){
            Rectangle work=Screen.FromControl(this).WorkingArea;
            Location=new Point(work.Left+Math.Max(0,(work.Width-Width)/2),
                work.Top+Math.Max(0,(work.Height-Height)/2));
        }
        base.OnLoad(e);
    }
    protected override void OnVisibleChanged(EventArgs e){
        base.OnVisibleChanged(e);
        if(!ready)return;
        if(Visible){Reload();refresh.Start();}
        else refresh.Stop();
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        CommitVolume();base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            ready=false;
            refresh.Dispose();error.Dispose();
        }
        base.Dispose(disposing);
    }
    void Fit(float dpi,Rectangle work){
        scale=Math.Max(.5f,Math.Min(dpi/96f,Math.Min((work.Width-12f)/W,(work.Height-12f)/H)));
        ClientSize=new Size((int)Math.Round(W*scale),(int)Math.Round(H*scale));
        themes.Place(scale);
        Invalidate();
    }
    protected override void WndProc(ref Message m){
        if(ready && m.Msg==0x02E0 && m.LParam!=IntPtr.Zero){ // WM_DPICHANGED
            int x=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,0);
            int y=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,4);
            Rectangle work=Screen.FromPoint(new Point(x,y)).WorkingArea;
            Fit((int)(m.WParam.ToInt64()&65535),work);
            Location=new Point(Math.Max(work.Left,Math.Min(x,work.Right-Width)),
                               Math.Max(work.Top,Math.Min(y,work.Bottom-Height)));
            m.Result=IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
        if(ready && m.Msg==0x84 && m.Result==(IntPtr)1){ // Native drag on the landscape, never on close.
            long xy=m.LParam.ToInt64();
            Point p=PointToClient(new Point(unchecked((short)xy),unchecked((short)(xy>>16))));
            if(p.Y<HeaderH*scale && !themes.Bounds.Contains(p) && Hit(p)==None)m.Result=(IntPtr)2;
        }
    }
    static int Clamp(int n){return Math.Max(0,Math.Min(200,n));}
    void Reload(){
        if(pressed!=None || volumeDirty)return;
        try {
            int v=Clamp(getVol()),s=getSpeed();
            if(Array.IndexOf(Speeds,s)<0)s=100;
            bool readVoice=SplitSettings.VoiceOn();
            bool changed=volume!=v || speed!=s || voiced!=readVoice;
            if(changed){volume=v;speed=s;voiced=readVoice;Invalidate();}
        }catch(Exception){ /* a transient read failure retains the displayed state */ }
    }
    void Tick(object sender,EventArgs e){
        CommitVolume();
        if(++polls>=3){polls=0;Reload();}
    }
    void Publish(Action write){
        try { write(); }
        catch(Exception){
            pressed=None;Capture=false;
            Reload();
            if(Visible)error.Show("未能保存，请重试",this,Width/2,Height/2,2200);
        }
        Invalidate();
    }
    void CommitVolume(){
        if(!volumeDirty)return;
        volumeDirty=false;
        Publish(()=>setVol(volume));
    }
    void Volume(int n,bool defer){
        n=Clamp(n);
        if(n!=volume){volume=n;volumeDirty=true;Invalidate();}
        if(!defer)CommitVolume();
    }
    void SelectSpeed(int index){
        index=Math.Max(0,Math.Min(index,Speeds.Length-1));
        if(speed==Speeds[index])return;
        speed=Speeds[index];Publish(()=>setSpeed(speed));
    }
    void ChangeVoice(bool value){
        if(value==voiced)return;
        voiced=value;Publish(()=>SplitSettings.SaveVoice(voiced));
    }
    void Act(int item){
        if(item==Dismiss)Close();
        else if(item==Voice)ChangeVoice(!voiced);
        else if(item>=Options && item<Options+Speeds.Length)SelectSpeed(item-Options);
        else if(item==Down || item==Up)Volume(volume+(item==Down?-5:5),false);
    }
    int Hit(Point point){
        float x=point.X/scale,y=point.Y/scale;
        if(x>=666 && x<=706 && y>=9 && y<=49)return Dismiss;
        if(Math.Abs(y-VolY)<=20){
            if(Math.Abs(x-MinusX)<=15)return Down;
            if(Math.Abs(x-PlusX)<=15)return Up;
            if(x>=TrackX-12 && x<=TrackEnd+12)return Slide;
        }
        if(Math.Abs(y-SpeedY)<=21 && x>=L && x<R)return Options+(int)((x-L)/Step);
        if(x>=L-3 && x<=R+8){
            if(Math.Abs(y-VoiceY)<=20)return Voice;
        }
        return None;
    }
    void SlideTo(int x){
        float at=x/scale;
        int v=at<=TrackX+.8f?0:at>=TrackEnd-.8f?200:
            (int)Math.Round(200f*(at-TrackX)/(TrackEnd-TrackX));
        Volume(v,true);
    }
    static int Group(int item){
        return item==Dismiss?DismissGroup:item==Voice?2:item>=Options?1:0;
    }
    void Hover(int next){
        if(over==next)return;
        over=next;Cursor=next==None?Cursors.Default:Cursors.Hand;Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        int item=Hit(e.Location);
        if(item==None)return;
        Reload();
        ActiveControl=null;
        keyboard=false;pressed=item;focusGroup=Group(item);Capture=true;
        if(item==Slide)SlideTo(e.X);
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(pressed==Slide){SlideTo(e.X);Hover(Slide);}
        else Hover(Hit(e.Location));
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hover(None);}
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(!Capture && pressed!=None){pressed=None;CommitVolume();Invalidate();}
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);if(e.Button!=MouseButtons.Left)return;
        int item=pressed;
        pressed=None;Capture=false;
        int target=Hit(e.Location);Hover(target);
        if(item==Slide){SlideTo(e.X);CommitVolume();}
        else if(item==target && item!=None)Act(item);
        if(!IsDisposed)Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);
        int h=Hit(e.Location);
        if(h==None || Group(h)>1 || e.Delta==0)return;
        int d=Math.Sign(e.Delta);
        if(Group(h)==0)Volume(volume+d*5,false);
        else SelectSpeed(Array.IndexOf(Speeds,speed)+d);
    }
    protected override bool ProcessCmdKey(ref Message m,Keys keyData){
        if(keyData==Keys.Escape){Close();return true;}
        if(keyData==Keys.Tab || keyData==(Keys.Tab|Keys.Shift)){
            focusGroup=(focusGroup+(keyData==Keys.Tab?1:GroupCount-1))%GroupCount;
            if(focusGroup==ThemeGroup)themes.Focus();else ActiveControl=null;
            keyboard=true;Invalidate();return true;
        }
        if(keyData==(Keys.Alt|Keys.T) || (focusGroup==ThemeGroup && (keyData==Keys.Space || keyData==Keys.Enter || keyData==Keys.Down))){
            themes.PerformClick();return true;
        }
        // Local focus only. The player owns the in-game shortcut.
        if(keyData==(Keys.Control|Keys.Shift|Keys.F8)){
            if((m.LParam.ToInt64() & 0x40000000L)==0){
                Reload();keyboard=true;focusGroup=2;Act(Voice);
            }
            return true;
        }
        if(keyData==(Keys.Shift|Keys.Oemplus))keyData=Keys.Oemplus;
        if((keyData&Keys.Modifiers)!=0)return base.ProcessCmdKey(ref m,keyData);
        if(keyData==Keys.Oemplus || keyData==Keys.Add || keyData==Keys.OemMinus || keyData==Keys.Subtract){
            focusGroup=0;keyboard=true;Act(keyData==Keys.Oemplus || keyData==Keys.Add?Up:Down);return true;
        }
        if((keyData==Keys.Enter || keyData==Keys.Space) && focusGroup>=2){
            keyboard=true;Reload();
            if(focusGroup==2)Act(Voice);
            else if(focusGroup==DismissGroup)Act(Dismiss);
            return true;
        }
        int adjust=keyData==Keys.Left || keyData==Keys.Down?-1:keyData==Keys.Right || keyData==Keys.Up?1:0;
        bool home=keyData==Keys.Home,end=keyData==Keys.End;
        if(focusGroup<DismissGroup && (adjust!=0 || home || end)){
            keyboard=true;
            if(focusGroup==0)Volume(home?0:end?200:volume+adjust,false);
            if(focusGroup==1)SelectSpeed(home?0:end?5:Array.IndexOf(Speeds,speed)+adjust);
            if(focusGroup==2)ChangeVoice(end || adjust>0);
            Invalidate();return true;
        }
        return base.ProcessCmdKey(ref m,keyData);
    }

    static void Line(Graphics g,Color color,float width,float x1,float y1,float x2,float y2){
        using(var p=new Pen(color,width))g.DrawLine(p,x1,y1,x2,y2);
    }
    static void Disc(Graphics g,Color color,float x,float y,float radius){
        using(var b=new SolidBrush(color))g.FillEllipse(b,x-radius,y-radius,2*radius,2*radius);
    }
    // A straight, angled or rounded control face depending on the chosen illustration.
    static void Face(Graphics g,Color color,Color border,float x,float y,float w,float h,float skew=0,float radius=0){
        using(var p=new GraphicsPath()){
            if(radius>0){
                float d=radius*2;
                p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
                p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();
            }else{
                p.AddPolygon(new[]{new PointF(x+skew,y),new PointF(x+w+skew,y),
                    new PointF(x+w-skew,y+h),new PointF(x-skew,y+h)});
            }
            if(color.A!=0)using(var b=new SolidBrush(color))g.FillPath(b,p);
            if(border.A!=0)using(var pen=new Pen(border))g.DrawPath(pen,p);
        }
    }
    int Active(int h){return over!=h?0:pressed==h?2:1;}
    void FocusRing(Graphics g,int group,float x,float y,float w,float h){
        if(keyboard && focusGroup==group)
            using(var p=new Pen(Accent,1.2f){DashStyle=DashStyle.Dot})g.DrawRectangle(p,x,y,w,h);
    }
    void Label(Graphics g,string label,float y){
        float size=red?17:night?18:19;
        ThemePicker.Spaced(g,label,red?ThemePicker.Sans:ThemePicker.Serif,
            size,Ink,L+size/2,y,red?18.5f:size+2,red?FontStyle.Bold:FontStyle.Regular);
    }
    void Sign(Graphics g,bool plus){
        float x=plus?PlusX:MinusX,y=VolY;
        int hot=Active(plus?Up:Down);
        if(hot>0)Disc(g,Color.FromArgb(26*hot,Accent),x,y,14);
        var c=hot>0?Accent:Ink;
        Line(g,c,1.25f,x-8.5f,y,x+8.5f,y);
        if(plus)Line(g,c,1.25f,x,y-8.5f,x,y+8.5f);
    }
    void VolumeRow(Graphics g){
        float y=VolY,labelY=VolumeLabel;
        Label(g,"对白音量",labelY);
        Shortcut(g,"Ctrl + Shift + F9 / F10",labelY);
        ThemePicker.Draw(g,volume+"%","Georgia",night?21:red?25:24,red?Ink:Accent,R,labelY-1,
            red?FontStyle.Bold|FontStyle.Italic:FontStyle.Regular,StringAlignment.Far);
        Sign(g,false);Sign(g,true);
        float at=TrackX+volume*(TrackEnd-TrackX)/200f;
        float thickness=red?4:2;
        Line(g,night?ThemePicker.RGB(0x49595b):ThemePicker.RGB(0xc9c3b5),thickness,TrackX,y,TrackEnd,y);
        if(volume>0)Line(g,Accent,thickness,TrackX,y,at,y);
        if(!red)Line(g,Color.FromArgb(114,themes.Muted),1,(L+R)/2f,y-4,(L+R)/2f,y+4);
        if(Active(Slide)>0 || pressed==Slide)Disc(g,Color.FromArgb(35,Accent),at,y,16);
        if(night){
            var state=g.Save();g.TranslateTransform(at,y);g.RotateTransform(45);
            Face(g,themes.Paper,Accent,-9,-9,18,18);Face(g,Accent,Color.Empty,-5.5f,-5.5f,11,11);
            g.Restore(state);
        }else if(red)Face(g,Ink,Color.Empty,at-3.5f,y-11,7,22,2);
        else{
            Disc(g,Accent,at,y,10);Disc(g,themes.Paper,at,y,9);Disc(g,Accent,at,y,6);
        }
        FocusRing(g,0,at-15,y-15,30,30);
    }
    void SpeedRow(Graphics g){
        Label(g,"播放倍速",SpeedLabel);
        int y=SpeedY;
        for(int i=0;i<Speeds.Length;i++){
            bool selected=speed==Speeds[i];
            float center=L+(i+.5f)*Step;
            int hot=Active(Options+i);
            Color text=red?themes.Muted:Ink;
            if(red && i!=0 && !selected && speed!=Speeds[i-1])
                Line(g,themes.Rule,1,center-Step/2,y-14,center-Step/2,y+14);
            if(selected){
                if(night){
                    float x=center-Step/2+5,w=Step-10;
                    Face(g,Color.FromArgb(24,Accent),Accent,x,y-16,w,32);
                    using(var brush=new SolidBrush(Accent))g.FillPolygon(brush,new[]{
                        new PointF(x+w-6,y+16),new PointF(x+w,y+10),new PointF(x+w,y+16)});
                    text=Accent;
                }else if(red){
                    Face(g,Ink,Color.Empty,center-Step/2,y-15,Step,30,2);
                    text=themes.Paper;
                }else{
                    Face(g,Color.Empty,Accent,center-Step/2+2.5f,y-19,Step-5,38,0,2.5f);
                    Face(g,Accent,Color.Empty,center-Step/2+4,y-17.5f,Step-8,35,0,1.5f);
                    text=themes.OnAccent;
                }
                FocusRing(g,1,center-Step/2+1,y-22,Step-2,44);
            }else if(hot!=0){
                Face(g,Color.FromArgb(19*hot,Accent),Color.Empty,center-Step/2+2,y-16,Step-4,32);
                text=Accent;
            }
            ThemePicker.Draw(g,RateText[i],red?"Segoe UI Semibold":"Georgia",red?15:17.5f,
                text,center,y,red && selected?FontStyle.Italic:FontStyle.Regular);
        }
    }
    void Shortcut(Graphics g,string keys,float y){
        ThemePicker.Draw(g,keys,"Segoe UI",13,night?themes.Muted:ThemePicker.RGB(red?0x675749:0x726858),
            R-87,y,FontStyle.Regular,StringAlignment.Far);
    }
    void SwitchRow(Graphics g,int id,int y,bool enabled,string title,string keys){
        Label(g,title,y);
        Shortcut(g,keys,y);
        Color c=enabled?Accent:ThemePicker.RGB(0xbeb9ad);
        if(over==id)Face(g,Color.FromArgb(32,Accent),Color.Empty,R-61,y-19,67,38,0,4);
        if(night){
            Face(g,enabled?ThemePicker.RGB(0x453e31):themes.Paper,
                enabled?Accent:themes.Muted,R-55,y-11,54,22,3);
            Face(g,enabled?Accent:ThemePicker.RGB(0x7e8d8c),Color.Empty,
                R-(enabled?26:51),y-7.5f,21,15,2);
        }else if(red){
            Face(g,c,Color.Empty,R-51,y-12,51,24,2);
            Face(g,themes.Paper,Color.Empty,R-(enabled?23:47),y-8,19,16,1.3f);
        }else{
            Face(g,c,Color.Empty,R-51,y-13.5f,51,27,0,13);
            Disc(g,Color.White,R-(enabled?13.5f:37.5f),y,9.5f);
        }
        FocusRing(g,Group(id),R-60,y-18,65,36);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(!ready)return;
        var g=e.Graphics;
        var saved=g.Save();
        themes.PaintArt(g,ClientSize,scale);
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        int top=TopRule,bottom=BottomRule;
        if(red)Line(g,Ink,3,L,113,R,113);
        Line(g,themes.Rule,1,L,top,R,top);Line(g,themes.Rule,1,L,bottom,R,bottom);
        if(over==Dismiss)Disc(g,Color.FromArgb(28*Active(Dismiss),Ink),686,29,14);
        Line(g,Ink,1.15f,680,23,692,35);Line(g,Ink,1.15f,692,23,680,35);
        FocusRing(g,DismissGroup,672,15,28,28);
        VolumeRow(g);SpeedRow(g);
        SwitchRow(g,Voice,VoiceY,voiced,"宇文逸配音","Ctrl + Shift + F8");
        g.Restore(saved);
    }
}
