#if THEME_TEST
using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Reflection;
using System.Text;
internal static class Preview {
    static int count,pages;
    static readonly string home=AppDomain.CurrentDomain.BaseDirectory;
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static object Read(PanelWindow f,string name){return typeof(PanelWindow).GetField(name,Private).GetValue(f);}
    static int At(PanelWindow f,string name){return (int)typeof(PanelWindow).GetProperty(name,Private).GetValue(f,null);}
    static object Call(PanelWindow f,string name,params object[] args){return typeof(PanelWindow).GetMethod(name,Private).Invoke(f,args);}
    static void Assert(bool ok,string label){if(!ok)throw new Exception(label);count++;}
    static void Fail(Action action,string label){
        try{action();}catch(IOException){count++;return;}
        throw new Exception(label);
    }
    static void Verify(){
        string fixture=Path.Combine(home,"fixture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        string receipt=Path.Combine(fixture,"split-018.tsv");
        foreach(string edition in new[]{"standard","lossless"}){
            string expected=edition=="standard"?Players.Lite:Players.Full;
            File.WriteAllText(receipt,"YJVoiceSplit\t0.1.9\t"+SplitSettings.Mode+"\t"+edition+"\nOther fields do not matter\n");
            Assert(SplitSettings.ExpectedHash(fixture)==expected,edition);
            using(var good=new MemoryStream(Encoding.ASCII.GetBytes(edition)))SplitSettings.VerifyPlayer(good,expected);
            using(var bad=new MemoryStream(Encoding.ASCII.GetBytes(edition+"!")))
                Fail(()=>SplitSettings.VerifyPlayer(bad,expected),"bad player");
        }
        File.WriteAllText(receipt,"YJVoiceSplit\t0.1.9\t"+(SplitSettings.Mode=="normal"?"manual":"normal")+"\tstandard\n");
        Fail(()=>SplitSettings.ExpectedHash(fixture),"wrong mode");
        File.WriteAllText(receipt,"YJVoiceSplit\t0.1.9\t"+SplitSettings.Mode+"\tother\n");
        Fail(()=>SplitSettings.ExpectedHash(fixture),"unknown edition");
        File.WriteAllText(receipt,"YJVoiceSplit\t0.1.8\t"+SplitSettings.Mode+"\tstandard\n");
        Fail(()=>SplitSettings.ExpectedHash(fixture),"wrong version");
        File.Delete(receipt);
        Fail(()=>SplitSettings.ExpectedHash(fixture),"missing receipt");
        Directory.Delete(fixture);
    }
    static void Render(PanelWindow form,string skin,int dpi){
        Call(form,"Fit",(float)dpi,new Rectangle(0,0,3000,2000));
        float scale=dpi/96f;
        int x=At(form,"R")-22;
        Func<string,int> hit=name=>(int)Call(form,"Hit",new Point((int)(scale*x),(int)(scale*At(form,name))));
        Assert(hit("VoiceY")==9,"voice hit");
        Assert(At(form,"VoiceY")-At(form,"SpeedY")>43,"voice/speed spacing");
        using(var bmp=new Bitmap(form.Width,form.Height)){
            form.DrawToBitmap(bmp,form.ClientRectangle);
            bmp.Save(Path.Combine(home,"skin-"+skin+"-"+dpi+".png"),System.Drawing.Imaging.ImageFormat.Png);pages++;
        }
    }
    static void Press(PanelWindow f,Keys k){Call(f,"ProcessCmdKey",new Message(),k);}
    static void Test(){
        if(!Preferences.Local.StartsWith(home,StringComparison.OrdinalIgnoreCase))throw new Exception("No fixture location");
        var here=new DirectoryInfo(home);
        if(here.Parent==null || here.Parent.Name!="preview" ||
            (here.Name!=SplitSettings.Mode && here.Name!="private-"+SplitSettings.Mode))
            throw new Exception("Run this test through build.ps1 -Preview.");
        Verify();
        Directory.CreateDirectory(Preferences.Local);
        string oldState=Path.GetFullPath(Path.Combine(home,"..",Preferences.Bridge,"auto.txt"));
        if(!oldState.StartsWith(Path.GetDirectoryName(home.TrimEnd('\\'))+"\\",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Sentinel must stay in preview folder");
        Directory.CreateDirectory(Path.GetDirectoryName(oldState));
        if(File.Exists(oldState))throw new Exception("Unrecognized prior fixture");
        File.WriteAllText(oldState,"1");
        DateTime stamp=File.GetLastWriteTimeUtc(oldState);
        string file=Path.Combine(Preferences.Local,"yuwen-voice.txt");
        File.Delete(file);
        Assert(SplitSettings.VoiceOn(),"default");
        Preferences.Put(file,"invalid");
        Assert(SplitSettings.VoiceOn(),"invalid setting");
        var level=new VoiceLevel(Preferences.Local);
        foreach(string theme in new[]{"B","A","D"}){
            File.WriteAllText(ThemePicker.FileName,theme);
            SplitSettings.SaveVoice(true);
            level.Save(100);
            using(var form=new PanelWindow(level.Read,level.Save,Preferences.Speed,Preferences.SaveSpeed)){
                form.CreateControl();form.PerformLayout();
                for(int i=0;i<6;i++){
                    Call(form,"Act",3+i);
                    Assert(Preferences.Speed()==new int[]{75,90,100,110,125,150}[i],"rate");
                }
                Call(form,"Act",5);Call(form,"Act",0);Assert(level.Read()==95,"lower");
                Call(form,"Act",2);Assert(level.Read()==100,"higher");
                int groups=5;
                for(int i=1;i<=groups;i++){
                    Press(form,Keys.Tab);
                    Assert((int)Read(form,"focusGroup")==i%groups,"tab order");
                }
                Call(form,"Act",9);Assert(Preferences.Get(file)=="0","save muted");
                using(var locked=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                    Assert(!SplitSettings.VoiceOn(),"retain mute while busy");
                Preferences.Put(file,"1");
                for(int n=0;n<3;n++)Call(form,"Tick",form,EventArgs.Empty);
                Assert((bool)Read(form,"voiced"),"live reload");
                Press(form,Keys.Control|Keys.Shift|Keys.F8);
                Assert(!SplitSettings.VoiceOn(),"local hotkey");
                Press(form,Keys.Space);
                Assert(SplitSettings.VoiceOn(),"keyboard");
                Call(form,"Act",11);
                Assert(!(bool)Call(form,"ProcessCmdKey",new Message(),Keys.Control|Keys.F8),"Ctrl+F8 unhandled");
                Assert(SplitSettings.VoiceOn() && level.Read()==100 && Preferences.Speed()==100,"no change");
                Assert(File.ReadAllText(oldState)=="1" && File.GetLastWriteTimeUtc(oldState)==stamp,"legacy state untouched");
                Call(form,"Hover",-1);
                typeof(PanelWindow).GetField("keyboard",Private).SetValue(form,false);
                foreach(int dpi in new[]{96,120,144,192})Render(form,theme,dpi);
                Call(form,"Act",9);
                Call(form,"Act",11);
                level.Save(200);
                Call(form,"Reload");
                Call(form,"Fit",96f,new Rectangle(0,0,3000,2000));
                using(var bmp=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(bmp,form.ClientRectangle);
                    bmp.Save(Path.Combine(home,"muted-"+theme+".png"),System.Drawing.Imaging.ImageFormat.Png);pages++;
                }
            }
        }
        File.Delete(oldState);
        Console.WriteLine("PASS "+SplitSettings.Mode+" "+count+" checks, "+pages+" views");
    }
    [STAThread]static int Main(){
        try{Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Test();return 0;}
        catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
#endif
