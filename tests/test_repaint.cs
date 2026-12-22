#if !THEME_TEST
#error Requires THEME_TEST (preference writes are confined to the test executable directory).
#endif
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Hidden WinForms controls, no hooks, no capture of the desktop, no Install assembly.
// Whole-window DrawToBitmap alone misses transparent child controls reusing each other's buffers.
static class TestRepaint {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    const uint WM_PAINT=0x000F, WM_PRINTCLIENT=0x0318;
    static readonly string Dir=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string[] Buttons={"themes","dismiss","browse","directory","primary"};
    static int bad,checks;
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,uint msg,IntPtr wParam,IntPtr lParam);
    static object Call(Control c,string name,params object[] args){
        return c.GetType().GetMethod(name,Private).Invoke(c,args);
    }
    static void Save(Bitmap b,string name){b.Save(Path.Combine(Dir,name+".png"),ImageFormat.Png);}
    static void Check(bool pass,string name){
        checks++; if(pass)return;
        if(++bad<=6)Console.WriteLine("FAIL "+name);
    }
    static Bitmap Draw(Control c,Color fill,uint message) {
        var b=new Bitmap(c.Width,c.Height,PixelFormat.Format32bppRgb);
        using(var g=Graphics.FromImage(b)){
            g.Clear(fill);
            if(message==0){
                using(var e=new PaintEventArgs(g,c.ClientRectangle)){
                    var state=g.Save();
                    Call(c,"OnPaintBackground",e);
                    g.Restore(state);
                    Call(c,"OnPaint",e);
                }
            }else{
                var hdc=g.GetHdc();
                try {SendMessage(c.Handle,message,hdc,(IntPtr)(message==WM_PAINT?0:12));}
                finally{g.ReleaseHdc(hdc);}
            }
        }
        return b;
    }
    static int[] Pixels(Bitmap b,Rectangle r){
        var data=b.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            int[] pixels=new int[r.Width*r.Height];
            for(int row=0;row<r.Height;row++)
                Marshal.Copy(IntPtr.Add(data.Scan0,row*data.Stride),pixels,row*r.Width,r.Width);
            return pixels;
        }finally{b.UnlockBits(data);}
    }
    static int Diff(int[] a,int[] b,bool gradient=false){
        int n=0;
        for(int i=0;i<a.Length;i++)if(((a[i]^b[i])&0xffffff)!=0){
            // GDI+ interpolation of the gold gradient can round by one RGB level
            // when the canvas origin changes at fractional DPI. Stale-buffer checks
            // below are always strict, including for this button.
            if(gradient){
                int maximum=0;
                for(int z=0;z<24;z+=8)maximum=Math.Max(maximum,Math.Abs(((a[i]>>z)&255)-((b[i]>>z)&255)));
                if(maximum<=1)continue;
            }
            n++;
        }
        return n;
    }
    static void Busy(SetupWindow w,bool running,int progress){
        typeof(SetupWindow).GetField("busy",Private).SetValue(w,running);
        typeof(SetupWindow).GetField("progress",Private).SetValue(w,progress);
        Call(w,"ControlsForState");
    }
    static void Verify(Form w,int dpi,char skin,bool busy,bool capture){
        if(w.Visible)throw new InvalidOperationException("Hidden test required");
        Call(w,"Fit",(float)dpi,new Rectangle(0,0,2600,1600));
        var picker=(ThemePicker)w.Controls["themes"];
        bool setup=w is SetupWindow;
        if(setup)Busy((SetupWindow)w,busy,capture?1:65);
        foreach(Control c in w.Controls)GC.KeepAlive(c.Handle);
        // The small A button and the theme button share the WinForms buffered drawing pool.
        // No screenshot data or mock text is placed in these buffers.
        picker.SelectTheme(skin=='A'?'D':'A');
        using(var prior=Draw(w.Controls[setup?"primary":"themes"],Color.Black,WM_PAINT)){}
        picker.SelectTheme(skin);
        var key=w.GetType().Name+" dpi="+dpi+" "+skin+(busy?" busy ":" ");
        using(var bg=Draw(w,Color.Black,0))
        using(var full=new Bitmap(w.Width,w.Height,PixelFormat.Format32bppRgb))
        using(var actual=new Bitmap(w.Width,w.Height,PixelFormat.Format32bppRgb)){
            w.DrawToBitmap(full,w.ClientRectangle);
            using(var g=Graphics.FromImage(actual)){
                g.DrawImageUnscaled(bg,0,0);
                foreach(string name in setup?Buttons:new[]{"themes"}){
                    Control c=w.Controls[name];
                    using(var rendered=Draw(c,Color.Black,WM_PAINT))
                    using(var print1=Draw(c,Color.Magenta,WM_PRINTCLIENT))
                    using(var print2=Draw(c,Color.Lime,WM_PRINTCLIENT)){
                        g.DrawImageUnscaled(rendered,c.Location);
                        var first=Pixels(print1,c.ClientRectangle);
                        int stale=Diff(first,Pixels(print2,c.ClientRectangle));
                        var painted=Pixels(rendered,c.ClientRectangle);
                        int mismatch=Diff(painted,Pixels(full,c.Bounds),name=="primary" && skin=='B');
                        Check(stale==0,key+name+" WM_PRINTCLIENT stale pixels="+stale);
                        Check(mismatch==0,key+name+" WM_PAINT vs whole form mismatch="+mismatch);
                        if(name!="primary"){
                            int art=painted.Length-Diff(painted,Pixels(bg,c.Bounds));
                            Check(art>painted.Length/2,key+name+" missing original artwork");
                        }
                        if(capture)Console.WriteLine("{0}: {1} stale, {2} mismatch",name,stale,mismatch);
                    }
                }
            }
            if(capture){Save(full,"full");Save(actual,"ghost");}
        }
    }
    [STAThread] static int Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
            using(var w=new SetupWindow(@"F:\SteamLibrary\steamapps\common\Wandering Sword","更新",
                    (a,b)=>{throw new Exception("unexpected mock callback");}))
            using(var panel=new PanelWindow(()=>100,n=>{},()=>100,n=>{},()=>true,n=>{})){
                Verify(w,120,'B',true,true);
                foreach(int dpi in new[]{96,120,144,168,192})
                foreach(char theme in "ABD"){
                    Verify(w,dpi,theme,false,false);
                    Verify(w,dpi,theme,true,false);
                    Verify(panel,dpi,theme,false,false);
                }
                Busy(w,false,0);
            }
            Console.WriteLine("{0} hidden child repaint checks, failed {1}/{2}",bad==0?"PASS":"FAIL",bad,checks);
            return bad==0?0:1;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
