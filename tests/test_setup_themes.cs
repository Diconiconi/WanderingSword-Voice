#if !THEME_TEST
#error Use THEME_TEST to keep the user profile untouched
#endif
using System;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.Reflection;

static class VerifySetupThemes {
    const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    static int checks=0;
    static void Check(bool p,string why){checks++; if(!p) throw new Exception(why);}
    static object Call(SetupWindow w,string name,params object[] args){return typeof(SetupWindow).GetMethod(name,Private).Invoke(w,args);}
    static void Click(Control c){typeof(Button).GetMethod("OnClick",Private).Invoke(c,new object[]{EventArgs.Empty});}
    [STAThread] public static int Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            string dummy=@"C:\Example\中文\SteamLibrary\this is a really very long test string that is not a real game path\steamapps\common\Wandering Sword";
            string err=new string('长',450);
            int calls=0;
            foreach(string action in new[]{"安装","更新","卸载"})
            using(var w=new SetupWindow(dummy,action,(root,p)=>{calls++;})){
                ThemePicker themes=(ThemePicker)w.Controls["themes"];
                Call(w,"Fail",err);
                foreach(int dpi in new[]{96,120,144,192}){
                    Call(w,"Fit",(float)dpi,new Rectangle(0,0,3840,2160));
                    foreach(char c in "BADA"){
                        themes.SelectTheme(c);
                        Check(!w.Visible && calls==0,"headless & no install");
                        Check(themes.Skin==c && File.ReadAllText(ThemePicker.FileName)==c.ToString(),"saved selection");
                        Check(w.Controls["gamePath"].Text==dummy && w.Controls["directory"].Text==dummy,"directory");
                        Check(w.Controls["primary"].Text=="一键"+action,"verb");
                        var errBox=(TextBox)w.Controls["message"];
                        Check(errBox.Text==err && errBox.ScrollBars==ScrollBars.Vertical,"error persists");
                        Check(!themes.Bounds.IntersectsWith(w.Controls["dismiss"].Bounds),"theme and dismiss");
                        foreach(Control ctl in w.Controls)Check(w.ClientRectangle.Contains(ctl.Bounds),"clipped "+ctl.Name);
                        Check(!w.Controls["primary"].Bounds.IntersectsWith(errBox.Bounds),"message");
                        Check(!w.Controls["primary"].Bounds.IntersectsWith(w.Controls["directory"].Bounds),"primary");
                        Check(!w.Controls["browse"].Bounds.IntersectsWith(w.Controls["directory"].Bounds),"browse");
                        if(dpi==120 && action=="更新"){
                            foreach(Control ctl in w.Controls)GC.KeepAlive(ctl.Handle);
                            using(var b=new Bitmap(w.Width,w.Height)){
                                w.DrawToBitmap(b,w.ClientRectangle);b.Save(Path.Combine(dir,c+"-error125.png"),System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                    }
                }
                var path=(TextBox)w.Controls["gamePath"];
                Click(w.Controls["directory"]);
                Check(path.SelectedText==dummy,"editable path");
                path.Text=@"C:\Foo & Bar\Test";
                Check(w.Controls["directory"].Text==path.Text && w.Controls["message"].Text=="","edited path");
                foreach(char c in "DBA"){
                    themes.SelectTheme(c);
                    Check(w.Controls["gamePath"].Text==@"C:\Foo & Bar\Test","retain path");
                }
                Check(calls==0,"no callback");
            }
            Console.WriteLine("PASS "+checks+" theme, DPI, path, state checks");
            return 0;
        }catch(Exception ex){Console.WriteLine("FAIL "+ex);return 1;}
    }
}
