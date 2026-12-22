// Hidden forms only. No installer or game code is referenced.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class TestSetupUI
{
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static int tests;
    static T Value<T>(SetupWindow w,string key) { return (T)typeof(SetupWindow).GetField(key,Private).GetValue(w); }
    static void Check(bool pass,string name) { if(!pass)throw new Exception(name);tests++; }
    static object Call(SetupWindow w,string method,params object[] args)
    {
        return typeof(SetupWindow).GetMethod(method,Private).Invoke(w,args);
    }
    static void Click(SetupWindow w)
    {
        typeof(Button).GetMethod("OnClick",Private).Invoke(w.Controls["primary"],new object[]{EventArgs.Empty});
    }
    static void Wait(Func<bool> until)
    {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        while(!until())
        {
            Application.DoEvents();
            if(timer.ElapsedMilliseconds>5000)throw new Exception("timeout");
            Thread.Sleep(5);
        }
    }
    static void Save(SetupWindow w,string filename)
    {
        Check(!w.Visible,"must be hidden");
        foreach(Control c in w.Controls) GC.KeepAlive(c.Handle);
        using(var b=new Bitmap(w.Width,w.Height))
        {
            w.DrawToBitmap(b,w.ClientRectangle);
            b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,filename+".png"),ImageFormat.Png);
        }
    }
    static void Run(string root)
    {
        int ui=Thread.CurrentThread.ManagedThreadId;
        foreach(string verb in new[]{"安装","更新","卸载"})
        {
            int calls=0,worker=0;
            string supplied=null;
            using(var gate=new ManualResetEvent(false))
            using(var form=new SetupWindow(null,verb,(dir,p)=>{
                supplied=dir;worker=Thread.CurrentThread.ManagedThreadId;
                Interlocked.Increment(ref calls);p(-1);p(65);p(17);gate.WaitOne(5000);p(110);
            }))
            {
                Check(!form.Visible && form.Controls["primary"].Text=="一键"+verb,"hidden caption");
                Click(form);
                Check(calls==0 && form.Controls["message"].Text.Length>0,"no callback for empty path");
                Call(form,"SelectFolder",Path.Combine(root,@"Wandering_Sword\Binaries\Win64"));
                Check(form.Controls["gamePath"].Text==root,"normalize selected folder");
                Click(form);
                Wait(()=>Value<int>(form,"progress")==65);
                Check(worker!=ui && supplied==root,"worker and path");
                Check(!form.Controls["primary"].Enabled && !form.Controls["browse"].Enabled,"no edit while busy");
                if(verb=="更新")
                {
                    Call(form,"Fit",144f,new Rectangle(0,0,1920,1080));
                    form.Controls["gamePath"].Text=@"D:\SteamLibrary\steamapps\common\Wandering Sword";
                    Save(form,"updating");
                }
                Click(form);
                Check(calls==1,"no reentry");
                var closing=new FormClosingEventArgs(CloseReason.UserClosing,false);
                Call(form,"OnFormClosing",closing);
                Check(closing.Cancel,"cannot close worker");
                gate.Set();Wait(()=>!Value<bool>(form,"busy"));
                Check(Value<bool>(form,"done") && Value<int>(form,"progress")==100,"success");
                Check(form.Controls["primary"].Text=="完成","completion caption");
                Check(form.Controls["message"].Text.Length==0,"clear previous errors");
                if(verb=="更新")Save(form,"complete");
            }
        }
        int attempts=0;
        using(var w=new SetupWindow(root,"安装",(s,p)=>{
            attempts++;p(51);
            if(attempts==1)throw new IOException("模拟错误，请检查目录权限。");
        }))
        {
            Click(w);Wait(()=>!Value<bool>(w,"busy"));
            Check(!Value<bool>(w,"done") && w.Controls["message"].Text=="模拟错误，请检查目录权限。","message");
            Check(w.Controls["primary"].Enabled && w.Controls["browse"].Enabled,"retry controls");
            Call(w,"Fit",96f,new Rectangle(0,0,1920,1080));
            Save(w,"mock-error");
            Click(w);Wait(()=>!Value<bool>(w,"busy"));
            Check(attempts==2 && Value<bool>(w,"done"),"retry success");
        }
        using(var w=new SetupWindow(@"D:\SteamLibrary\steamapps\common\Wandering Sword","安装",
            (s,p)=>{throw new Exception("preview only");}))
        {
            Call(w,"Fit",96f,new Rectangle(0,0,1920,1080));Save(w,"setup");
            Call(w,"Fit",144f,new Rectangle(0,0,1920,1080));Save(w,"setup-150");
            Call(w,"Fail",new string('错',300));
            Check(((TextBox)w.Controls["message"]).ScrollBars==ScrollBars.Vertical,"scroll long error messages");
        }
    }
    [STAThread] public static int Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Control.CheckForIllegalCrossThreadCalls=true;
        string dir=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        string root=Path.GetFullPath(Path.Combine(dir,"mock-"+Guid.NewGuid().ToString("N")));
        if(Path.GetDirectoryName(root)!=dir.TrimEnd('\\') || Directory.Exists(root))throw new Exception("unsafe fixture");
        string file=Path.Combine(root,@"Wandering_Sword\Binaries\Win64\JH-Win64-Shipping.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllText(file,"");
        try {Run(root);Console.WriteLine("PASS {0} checks, hidden mock setup only.",tests);return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally {Directory.Delete(root,true);}
    }
}
