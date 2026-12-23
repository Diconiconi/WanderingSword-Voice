using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class CompatWindow : Form
{
    static readonly Color Ink=Color.FromArgb(11,26,35),Gold=Color.FromArgb(235,203,144),
        Paper=Color.FromArgb(246,239,222),Muted=Color.FromArgb(170,190,194),
        Edge=Color.FromArgb(64,85,91),Warning=Color.FromArgb(255,176,146);
    static readonly TextFormatFlags Single=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
        TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
    readonly ToolTip tip=new ToolTip{ShowAlways=true,AutoPopDelay=12000};
    readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    static string Family(string name,string fallback){
        try{using(var f=new FontFamily(name))return f.Name;}catch(ArgumentException){return fallback;}
    }
    Font Face(int size,bool bold=false,bool title=false){
        int px=Math.Max(9,S(size)),key=title?1000+px:bold?-px:px;
        Font f;
        if(!fonts.TryGetValue(key,out f)){
            f=new Font(title?serif:sans,px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            fonts.Add(key,f);
        }
        return f;
    }
    int S(int n){return (int)Math.Round(scale*n);}
    Rectangle Box(int x,int y,int w,int h){return new Rectangle(S(x),S(y),S(x+w)-S(x),S(y+h)-S(y));}
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg==0x02e0 && fonts.Count!=0 && !IsDisposed)Fit((m.WParam.ToInt32()&65535)/96f);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(sans==null)return;
        Graphics g=e.Graphics;
        if(moon!=null){
            var restore=g.Save();
            g.SetClip(Box(0,0,W,128),CombineMode.Intersect);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(moon,Box(316,-24,350,202));
            using(var fade=new LinearGradientBrush(Box(316,105,350,25),Color.FromArgb(0,Ink),Ink,90f))
                g.FillRectangle(fade,Box(316,105,350,25));
            g.Restore(restore);
        }
        TextRenderer.DrawText(g,"逸剑风云决",Face(31,true,true),Box(32,23,184,48),Paper,Single);
        TextRenderer.DrawText(g,"国语配音",Face(18,false,true),Box(220,25,148,46),Gold,Single);

        TextRenderer.DrawText(g,"配音管理器     ·     "+Compat.Version,Face(14),Box(35,74,315,26),Muted,Single);
        using(var p=new Pen(Edge))g.DrawLine(p,S(34),S(128),S(632),S(128));
        using(var p=new Pen(Color.FromArgb(134,Gold)))g.DrawLine(p,S(202),S(36),S(202),S(60));
        TextRenderer.DrawText(g,"游戏目录",Face(14),Box(34,143,200,24),Muted,Single);
        string label=state==null?"语音库":state.Ready?"当前版本":"已安装";
        TextRenderer.DrawText(g,label,Face(14),Box(34,219,200,24),Muted,Single);
        if(state!=null){
            TextRenderer.DrawText(g,"软件  "+state.Code+"      语音库  "+state.Voices+"      "+state.Caption,Face(16),Box(34,243,598,36),Paper,Single);
            using(var p=new Pen(Edge))g.DrawLine(p,S(34),S(279),S(632),S(279));
        }
        if(busy){
            using(var bar=new SolidBrush(Edge))g.FillRectangle(bar,Box(34,329,598,3));
            if(shown>0)using(var bar=new SolidBrush(Gold))g.FillRectangle(bar,Box(34,329,598*shown/100,3));
        }
    }
    void Message(string text,bool error=false){
        note.ForeColor=error?Warning:Muted;
        note.Text=text??"";
        var m=TextRenderer.MeasureText(note.Text,note.Font,new Size(note.Width-5,Int32.MaxValue),
            TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl|TextFormatFlags.NoPrefix);
        note.ScrollBars=m.Height>note.Height?ScrollBars.Vertical:ScrollBars.None;
        note.Select(0,0);note.ScrollToCaret();
        tip.SetToolTip(note,note.Text);
    }
    void Failure(Exception ex){Message(String.IsNullOrWhiteSpace(ex.Message)?"操作未完成，请重试。":ex.Message,true);}
    bool Confirm(string title,string text){
        return MessageBox.Show(this,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    static bool NeedsRuntime(string target){
        string bin=Path.Combine(target,@"Wandering_Sword\Binaries\Win64");
        foreach(var f in new[]{"MSVCP140.dll","MSVCP140_ATOMIC_WAIT.dll","MSVCP140_CODECVT_IDS.dll","VCRUNTIME140.dll","VCRUNTIME140_1.dll"})
            if(!File.Exists(Path.Combine(Environment.SystemDirectory,f)) &&
                !File.Exists(Path.Combine(bin,f)))return true;
        return false;
    }
    protected override void Dispose(bool disposing){
        base.Dispose(disposing);
        if(disposing){
            tick.Dispose();tip.Dispose();
            foreach(var f in fonts.Values)f.Dispose();
            fonts.Clear();
            if(moon!=null)moon.Dispose();
            if(icon!=null)icon.Dispose();
        }
    }

    sealed class Command:Button {
        readonly bool filled;
        internal Command(string text,int index,bool main=false){
            Text=text;TabIndex=index;filled=main;Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.DoubleBuffer|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            bool hover=Enabled&&ClientRectangle.Contains(PointToClient(Cursor.Position));
            Color bg=filled?(Enabled?(hover?Color.FromArgb(251,224,171):Gold):Color.FromArgb(163,153,128)):
                hover?Color.FromArgb(27,49,60):Ink;
            Color fg=filled?Ink:Enabled?Paper:Muted;
            g.Clear(bg);
            if(!filled)using(var p=new Pen(hover?Gold:Edge))g.DrawRectangle(p,0,0,Width-1,Height-1);
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,fg,Single|TextFormatFlags.HorizontalCenter);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),fg,bg);
        }
    }
    sealed class PathField:Control {
        internal Action<string> Edited;
        readonly string placeholder;
        readonly TextBox editor;
        internal PathField(string name,string prompt,int index){
            TabStop=true;TabIndex=index;AccessibleName=name;placeholder=prompt;
            Cursor=Cursors.IBeam;SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw|ControlStyles.OptimizedDoubleBuffer,true);
            editor=new TextBox{Visible=false,TabStop=false,BorderStyle=BorderStyle.None,AccessibleName=name,
                BackColor=Ink,ForeColor=Paper,ShortcutsEnabled=true};
            Controls.Add(editor);
            editor.Leave+=(s,e)=>{
                editor.Visible=false;Invalidate();
                if(editor.Text!=Text && Edited!=null)Edited(editor.Text);
            };
            editor.KeyDown+=(s,e)=>{
                if(e.KeyCode!=Keys.Enter && e.KeyCode!=Keys.Escape)return;
                e.SuppressKeyPress=true;
                if(e.KeyCode==Keys.Escape)editor.Text=Text;
                var form=FindForm();if(form!=null)form.SelectNextControl(this,true,true,true,true);
            };
        }
        void Edit(){
            editor.Text=Text;editor.Visible=true;editor.Focus();editor.SelectAll();Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left)Edit();
        }
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e);
            if(e.KeyCode==Keys.Enter || e.KeyCode==Keys.Space || e.KeyCode==Keys.F2 ||
                (e.Control && e.KeyCode==Keys.V)){
                e.SuppressKeyPress=true;
                Edit();
                if(e.Control && e.KeyCode==Keys.V)editor.Paste();
            }
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnTextChanged(EventArgs e){
            base.OnTextChanged(e);
            if(editor!=null && editor.Visible)editor.Text=Text;
            Invalidate();
        }
        protected override void OnLayout(LayoutEventArgs e){
            base.OnLayout(e);
            if(editor==null)return;
            editor.SetBounds(0,(Height-editor.PreferredHeight)/2,Width,editor.PreferredHeight);
        }
        string ShortPath(){
            if(Text.Length==0)return placeholder;
            if(TextRenderer.MeasureText(Text,Font,Size.Empty,Single).Width<=Width-4)return Text;
            int lo=0,hi=Math.Min(Text.Length,160);
            string result="…";
            while(lo<=hi){
                int n=(lo+hi)/2,first=n*2/5,last=Text.Length-(n-first);
                if(first>0 && Char.IsHighSurrogate(Text[first-1]))first--;
                if(last<Text.Length && Char.IsLowSurrogate(Text[last]))last++;
                string candidate=Text.Substring(0,first)+"…"+Text.Substring(last);
                if(TextRenderer.MeasureText(candidate,Font,Size.Empty,Single).Width<=Width-4){
                    result=candidate;lo=n+1;
                }else hi=n-1;
            }
            return result;
        }
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(Ink);
            if(!editor.Visible)
                TextRenderer.DrawText(e.Graphics,ShortPath(),Font,ClientRectangle,
                    Text.Length==0?Muted:Paper,Single|TextFormatFlags.EndEllipsis);
            using(var p=new Pen(ContainsFocus?Gold:Edge))e.Graphics.DrawLine(p,0,Height-1,Width-1,Height-1);
        }
    }
}
