#if PREVIEW
using System;
using System.Windows.Forms;
using System.IO;
using System.Drawing;
class Preview {
    [STAThread] static int Main(){
        try{
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var w=new CompatWindow()){w.Mock();}
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
internal sealed partial class CompatWindow {
    internal void Mock(){
        StartPosition=FormStartPosition.Manual;Location=new Point(-25000,-25000);ShowInTaskbar=false;
        Show();Application.DoEvents();
        string fake=@"Z:\SteamLibrary\steamapps\common\Wandering Sword";
        game.Text=root=fake;
        media.Text=@"Z:\Downloads\逸剑国语配音-语音库-0.1.7-标准版.zip";
        foreach(var item in new[]{"ready","upgrade","normal","manual","progress"}){
            state=item=="ready"?null:new Compat.State{Tier=item=="manual"?"lossless":"standard",Mode=item=="manual"?"manual":"normal",Code=item=="upgrade"?"0.1.8":Compat.Version,Voices="0.1.7"};
            if(item=="progress"){Begin("更新语音");reported=shown=46;Message("正在核对文件，请勿启动游戏。");}
            else Hint();
            foreach(int dpi in new[]{96,120,144,192}){
                Fit(dpi/96f);Commands();Application.DoEvents();
                if((install.Visible!=(!busy && state==null)) || (settings.Visible!=(!busy && state!=null && state.Ready)) ||
                    (update.Visible!=(!busy && state!=null && !state.Ready)))throw new Exception("command visibility");
                foreach(Control c in Controls){
                    if(!c.Visible)continue;
                    if(!ClientRectangle.Contains(c.Bounds))throw new Exception("outside "+c.Text);
                    foreach(Control other in Controls)if(other!=c&&other.Visible&&c.Bounds.IntersectsWith(other.Bounds))throw new Exception("overlap "+c.Text+" / "+other.Text);
                }
                using(var bmp=new Bitmap(ClientSize.Width,ClientSize.Height)){
                    using(var g=Graphics.FromImage(bmp)){g.Clear(BackColor);OnPaint(new PaintEventArgs(g,ClientRectangle));}
                    foreach(Control c in Controls)if(c.Visible)c.DrawToBitmap(bmp,c.Bounds);
                    bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,item+"-"+dpi+".png"));
                }
            }
            Console.WriteLine("PASS "+item+" x4");
        }
        End();Hide();
    }
}
#endif
