// Headless fixture with local delegates. No player, game, settings or keyboard hooks.
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
class PanelTest {
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static PanelWindow f;
    static int v=100,rate=100,writes;
    static bool auto=true,reject;
    static void Check(bool test,string why){if(!test)throw new Exception(why);}
    static object Invoke(string name,params object[] args){
        return typeof(PanelWindow).GetMethod(name,Flags).Invoke(f,args);
    }
    static T Value<T>(string name){return (T)typeof(PanelWindow).GetField(name,Flags).GetValue(f);}
    static void SetDpi(int dpi){
        Invoke("Fit",(float)dpi,new Rectangle(0,0,2600,1600));
        Check(f.ClientSize.Width==(int)Math.Round(720*dpi/96.0),"scaled width");
    }
    static void Mouse(string what,int x,int y){
        double scale=Value<float>("scale");
        Invoke("OnMouse"+what,new MouseEventArgs(MouseButtons.Left,1,(int)(x*scale),(int)(y*scale),0));
    }
    static void Click(int x,int y){Mouse("Down",x,y);Mouse("Up",x,y);}
    static void Key(Keys k){Check((bool)Invoke("ProcessCmdKey",new Message(),k),"key "+k);}
    static void Render(string path){
        Check(!f.Visible,"headless");
        foreach(Control c in f.Controls)GC.KeepAlive(c.Handle);
        using(var b=new Bitmap(f.ClientSize.Width,f.ClientSize.Height)){
            f.DrawToBitmap(b,f.ClientRectangle);
            b.Save(path,System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static PanelWindow Create(){
        return new PanelWindow(()=>v,n=>{if(reject)throw new IOException();v=n;writes++;},
                    ()=>rate,n=>{rate=n;writes++;},()=>auto,n=>{auto=n;writes++;});
    }
    static void Pick(char key){
        var p=(ThemePicker)f.Controls["themes"];
        int before=writes;
        using(var menu=p.BuildMenu()){
            Check(menu.Items.Count==3 && menu.Items[0].Text=="松壑" &&
                menu.Items[1].Text=="月渡" && menu.Items[2].Text=="燕影","three choices");
            GC.KeepAlive(menu.Handle);
            menu.PerformLayout();
            foreach(ToolStripItem entry in menu.Items)
                Check(menu.ClientRectangle.Contains(entry.Bounds) && entry.Width>=120*Value<float>("scale"),"menu clipped");
            using(var b=new Bitmap(menu.Width,menu.Height)){
                menu.DrawToBitmap(b,menu.ClientRectangle);
                b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"menu-"+p.Skin+".png"),
                    System.Drawing.Imaging.ImageFormat.Png);
            }
            menu.Items["ABD".IndexOf(key)].PerformClick();
        }
        Check(p.Skin==key && writes==before,"theme isolated");
    }
    [STAThread] static int Main(string[] args){
#if !THEME_TEST
        throw new InvalidOperationException("Use THEME_TEST for an isolated profile.");
#else
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
            File.WriteAllText(ThemePicker.FileName,"unexpected choice");
            using(f=Create()){
                Check(!f.Visible && writes==0 && Value<bool>("automatic"),"initial read");
                Check(((ThemePicker)f.Controls["themes"]).Skin=='B',"fallback default");
                SetDpi(96);
                Key(Keys.Right);Check(v==101,"vol key");
                Key(Keys.Home);Check(v==0,"vol min");
                Key(Keys.End);Check(v==200,"vol max");
                Key(Keys.Tab);Key(Keys.Right);Check(rate==110,"speed key");
                Key(Keys.Tab);Key(Keys.Space);Check(!auto,"switch key");
                Click(100,162);
                Console.WriteLine("PASS hidden startup, fallback and keyboard");
                foreach(char skin in "ABD"){
                    SetDpi(skin=='A'?96:skin=='B'?144:192);
                    Pick(skin);
                    int lx=skin=='A'?320:skin=='B'?48:312,rx=skin=='A'?670:skin=='B'?387:669;
                    int vy=skin=='A'?123:skin=='B'?162:188;
                    int sy=skin=='A'?252:skin=='B'?272:290;
                    int ay=skin=='A'?342:skin=='B'?347:354;
                    int left=lx+38,right=rx-38,mid=(left+right)/2;
                    foreach(int dpi in new[]{96,120,144,192}){
                        SetDpi(dpi);
                        v=100;rate=100;auto=true;Invoke("Reload");
                        Render(Path.Combine(args[0],skin+"-"+dpi+".png"));
                        Click(left,vy);Check(v==0,"track minimum");
                        Click(right,vy);Check(v==200,"track maximum");
                        Click(lx+10,vy);Check(v==195,"minus");
                        Click(rx-10,vy);Check(v==200,"plus");
                        Mouse("Down",left+20,vy);Mouse("Move",mid,vy);
                        Invoke("Tick",null,EventArgs.Empty);
                        Check(Math.Abs(v-100)<=1,"drag publish");
                        Mouse("Up",mid,vy);
                        Click(rx-24,ay);Check(!auto,"auto off");Click(rx-24,ay);Check(auto,"auto on");
                        int i=0;
                        foreach(int speed in new[]{75,90,100,110,125,150}){
                            Click(lx+(rx-lx)*(2*i+1)/12,sy);Check(rate==speed,"rate click");i++;
                        }
                        Mouse("Down",rx-24,ay);Mouse("Up",rx-30,sy);Check(auto,"cancel");
                        v=85;rate=90;auto=false;
                        for(i=0;i<3;i++)Invoke("Tick",null,EventArgs.Empty);
                        Check(Value<int>("volume")==85 && Value<int>("speed")==90 && !Value<bool>("automatic"),"external");
                        if(dpi==144)Render(Path.Combine(args[0],skin+"-off.png"));
                        auto=false;v=200;rate=150;Invoke("Reload");
                        reject=true;Click(lx+10,vy);reject=false;
                        Check(v==200 && Value<int>("volume")==200,"failed save");
                        Console.WriteLine("PASS "+skin+" dpi {0} controls, drag, cancel, sync, save failure",dpi);
                    }
                    using(var copy=Create())Check(((ThemePicker)copy.Controls["themes"]).Skin==skin,"persistence");
                }
                Check(!f.Visible,"no visible form");
                File.WriteAllText(ThemePicker.FileName,"B");
                int count=writes;
                Invoke("OnActivated",EventArgs.Empty);
                Check(((ThemePicker)f.Controls["themes"]).Skin=='B' && writes==count,"reactivation");
            }
            Console.WriteLine("PASS separate UI preference, all 3 themes survive restart, activation sync; no game");
            return 0;
        }catch(Exception e){Console.WriteLine("FAIL "+e);return 1;}
#endif
    }
}
