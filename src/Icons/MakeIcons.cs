// 128-unit original vector drawings, sized for Explorer's detail and tile views.
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Collections.Generic;

static class MakeIcons {
    static readonly int[] Sizes = {16,20,24,32,40,48,64,128,256};
    static readonly string[] Names = {"install","update","settings","remove","player"};
    static readonly string[] Titles = {"安装配音","更新配音","配音设置","卸载配音","配音播放"};
    static readonly int[] Sky = {0x1f9388,0x3474b5,0x36536b,0xb64830,0x5d577f};
    static readonly int[] Night = {0x05282d,0x081f47,0x081923,0x481e24,0x1f1d33};
    static readonly int[] Haze = {0x99ebc3,0x87cee5,0x91bfbf,0xffab60,0xd7ad98};
    static Color C(int rgb,int alpha=255) {
        return Color.FromArgb(alpha,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
    }
    static PointF[] Points(float[] xy) {
        var p=new PointF[xy.Length/2];
        for(int i=0;i<p.Length;i++)p[i]=new PointF(xy[2*i],xy[2*i+1]);
        return p;
    }
    static void Shape(Graphics g,Color color,params float[] xy) {
        using(var b=new SolidBrush(color))g.FillPolygon(b,Points(xy));
    }
    static void Path(Graphics g,Color color,float weight,params float[] xy) {
        using(var pen=new Pen(color,weight){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})
            g.DrawLines(pen,Points(xy));
    }
    static void Disc(Graphics g,Color c,float x,float y,float radius) {
        using(var b=new SolidBrush(c))g.FillEllipse(b,x-radius,y-radius,2*radius,2*radius);
    }
    static GraphicsPath Tile(float x,float y,float side,float r) {
        var p=new GraphicsPath();
        float d=2*r;
        p.AddArc(x,y,d,d,180,90);
        p.AddArc(x+side-d,y,d,d,270,90);
        p.AddArc(x+side-d,y+side-d,d,d,0,90);
        p.AddArc(x,y+side-d,d,d,90,90);
        p.CloseFigure();
        return p;
    }
    static void Scene(Graphics g,int key,int size) {
        bool small=size<=24;
        float trim=small?2:4,side=128-2*trim;
        var state=g.Save();
        using(var tile=Tile(trim,trim,side,small?27:24))
        using(var sky=new LinearGradientBrush(new PointF(94,2),new PointF(54,122),C(Sky[key]),C(Night[key]))) {
            sky.WrapMode=WrapMode.TileFlipXY;
            g.FillPath(sky,tile);g.SetClip(tile);
            if(!small) {
                for(int k=24;k>0;k--)Disc(g,C(0xffd892,5),103,25,11+k);
                Disc(g,C(0xffe3a0),103,25,10.5f);
                Shape(g,C(0xffedc2,180),112,20,102,22,113,22,120,21);
                Shape(g,C(0xffe3a0,168),117,26,98,28,107,28,119,27);
                Shape(g,C(Haze[key],128),0,43,17,55,35,59,52,68,64,62,77,60,88,44,95,46,108,30,117,39,128,35,128,120,0,120);
                Shape(g,C(Night[key],148),0,46,16,54,29,67,49,76,71,69,80,57,90,53,108,30,105,43,113,39,128,45,128,130,0,130);
                Shape(g,C(Night[key],186),0,64,10,59,22,72,31,71,41,83,68,97,90,74,102,70,125,49,128,53,128,130,0,130);
                Shape(g,C(Haze[key],86),36,86,127,83,128,88,97,93,128,100,128,120,18,115,0,97,5,86);
                Shape(g,C(Haze[key],125),60,87,105,88,75,89);
                Shape(g,C(0xffcf77),91,87,104,87,95,88);
                Shape(g,C(0xffdc91,174),95,89,106,90,84,90);
                Shape(g,C(Night[key]),0,70,15,86,40,99,74,110,100,96,108,93,128,64,128,128,0,128);
                if(size>=64) {
                    Path(g,C(0xffe092,174),1.6f,20,32,24,33,26,35,27,31,31,27);
                    Path(g,C(0xffe092,145),1,30,24,34,25,36,22);
                    Path(g,C(Haze[key],117),1,17,84,3,84);
                    Path(g,C(Haze[key],126),1,107,85,116,85);
                }
            } else {
                Shape(g,C(Night[key],180),0,58,20,74,55,105,90,94,128,53,128,128,0,128);
            }
            g.Restore(state);
            using(var p=new Pen(C(0x02141d,120),1.5f))g.DrawPath(p,tile);
        }
        if(!small)using(var edge=Tile(trim+1.8f,trim+1.8f,side-3.6f,22))
        using(var pen=new Pen(C(0xffde99,138),1.3f))g.DrawPath(pen,edge);
    }
    static void Symbol(Graphics g,int key,int size,Color ink,bool under) {
        bool tiny=size<=24;
        float sw=tiny?16:12;
        float dim=under?3:0;
        if(key==0) {
            Path(g,ink,sw+dim,64,29,64,76);
            Path(g,ink,sw+dim,42,56,64,78,86,56);
            Path(g,ink,(tiny?13:10)+dim,26,85,26,100,102,100,102,85);
        }
        if(key==1) {
            using(var p=new Pen(ink,sw+dim){StartCap=LineCap.Round})
                g.DrawArc(p,29,31,70,70,8,282);
            Shape(g,ink,62,49,96,56,89,19);
        }
        if(key==2) {
            float weight=(tiny?11:8)+dim;
            for(int i=0;i<3;i++){
                float x=i==1?82:46,y=tiny?37+i*28:42+i*26;
                Path(g,ink,weight,26,y,102,y);
                float r=(tiny?15:13)+dim/2;
                Shape(g,ink,x-r,y,x,y-r,x+r,y,x,y+r);
                if(!under && !tiny)Shape(g,C(Night[key]),x-5.4f,y,x,y-5.4f,x+5.4f,y,x,y+5.4f);
            }
        }
        if(key==3) {
            Path(g,ink,sw+dim,37,39,91,93);
            Path(g,ink,sw+dim,37,93,91,39);
        }
        if(key==4) {
            float w=(tiny?11:8.5f)+dim;
            Path(g,ink,w,24,59,24,73);Path(g,ink,w,43,45,43,86);
            Path(g,ink,w,85,45,85,86);Path(g,ink,w,104,59,104,73);
            Shape(g,ink,64,15,71+dim/2,40,69+dim/2,83,59-dim/2,83,57-dim/2,40);
            Path(g,ink,tiny?10:7,53,85,75,85);
            Path(g,ink,tiny?11:7,64,87,64,106);
            if(!tiny) {
                Disc(g,ink,64,106,5);
                if(!under)Shape(g,C(0xd39748),64,19,70.8f,40,69,81,64,81);
            }
        }
    }
    static Bitmap Render(int key,int size) {
        int big=size*(size<64?8:4);
        var b=new Bitmap(size,size,PixelFormat.Format32bppArgb);
        using(var high=new Bitmap(big,big,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(high)){
                g.ScaleTransform(big/128f,big/128f);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                Scene(g,key,size);
                var save=g.Save();
                g.TranslateTransform(0,2.5f);
                Symbol(g,key,size,C(0x03141d,149),true);
                g.Restore(save);
                Symbol(g,key,size,key==2 || key==4?C(0xffda86):C(0xfff8de),false);
            }
            using(var g=Graphics.FromImage(b)){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.CompositingMode=CompositingMode.SourceCopy;
                g.DrawImage(high,new Rectangle(0,0,size,size),0,0,big,big,GraphicsUnit.Pixel);
            }
        }
        return b;
    }
    // Standard 32-bit BGRA image followed by a DWORD-aligned 1-bit AND mask.
    static byte[] Frame(Bitmap bitmap) {
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream)){
            int side=bitmap.Width;
            if(side>=128){
                bitmap.Save(stream,ImageFormat.Png);
            }else{
                w.Write(40);w.Write(side);w.Write(2*side);
                w.Write((short)1);w.Write((short)32);
                w.Write(0);w.Write(side*side*4);
                w.Write(0);w.Write(0);w.Write(0);w.Write(0);
                int stride=((side+31)/32)*4;
                byte[] mask=new byte[stride*side];
                for(int y=0;y<side;y++)for(int x=0;x<side;x++){
                    Color p=bitmap.GetPixel(x,side-1-y);
                    if(p.A==0)mask[y*stride+x/8]|=(byte)(128>>(x%8));
                    w.Write(p.A==0?0:p.ToArgb());
                }
                w.Write(mask);
            }
            return stream.ToArray();
        }
    }
    static void Save(int index,string folder) {
        using(var w=new BinaryWriter(File.Create(System.IO.Path.Combine(folder,Names[index]+".ico")))){
            w.Write((short)0);w.Write((short)1);w.Write((short)Sizes.Length);
            var frames=new List<byte[]>();
            int pos=6+16*Sizes.Length;
            foreach(int side in Sizes)using(var b=Render(index,side)){
                byte[] image=Frame(b);frames.Add(image);
                w.Write((byte)(side%256));w.Write((byte)(side%256));w.Write((short)0);
                w.Write((short)1);w.Write((short)32);
                w.Write(image.Length);w.Write(pos);pos+=image.Length;
            }
            foreach(var image in frames)w.Write(image);
        }
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string path,int id,int width,int height,[Out] IntPtr[] icons,IntPtr ids,uint count,uint flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);
    static Bitmap Extract(string file,int side){
        var handles=new IntPtr[1];
        if(PrivateExtractIcons(file,0,side,side,handles,IntPtr.Zero,1,0)!=1 || handles[0]==IntPtr.Zero)
            throw new Exception("Win32 extraction failed "+file+" "+side);
        try{
            using(var icon=Icon.FromHandle(handles[0])){
                if(icon.Width!=side || icon.Height!=side)throw new Exception("Wrong native dimensions");
                return icon.ToBitmap();
            }
        }finally{DestroyIcon(handles[0]);}
    }
    static void Proof(string dir){
        using(var preview=new Bitmap(950,326))
        using(var g=Graphics.FromImage(preview))
        using(var font=new Font("Microsoft YaHei UI",15,GraphicsUnit.Pixel)){
            g.Clear(C(0xf7f6f2));
            using(var dark=new SolidBrush(C(0x232728)))g.FillRectangle(dark,0,236,950,90);
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for(int i=0;i<Names.Length;i++){
                int cx=95+190*i;
                using(var sf=new StringFormat(){Alignment=StringAlignment.Center})g.DrawString(Titles[i],font,Brushes.Black,new PointF(cx,164),sf);
                string file=System.IO.Path.Combine(dir,"test-"+Names[i]+".exe");
                foreach(int side in Sizes)using(var bitmap=Extract(file,side))
                using(var original=Render(i,side)){
                    long error=0;
                    for(int y=0;y<side;y++)for(int x=0;x<side;x++){
                        var a=original.GetPixel(x,y);var b=bitmap.GetPixel(x,y);
                        error+=Math.Abs(a.A-b.A);
                        if(a.A==255)error+=Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
                    }
                    if(error>side*side*3 || bitmap.GetPixel(0,0).A>10)
                        throw new Exception("Unexpected alpha or frame selected "+Names[i]+" "+side+" ("+error/(double)(side*side)+")");
                    if(side==128)g.DrawImageUnscaled(bitmap,cx-64,22);
                    if(side==16 || side==20 || side==24 || side==32){
                        int px=cx+(side==16?-56:side==20?-24:side==24?13:55)-side/2;
                        g.DrawImageUnscaled(bitmap,px,210-side/2);
                        g.DrawImageUnscaled(bitmap,px,280-side/2);
                    }
                }
                Console.WriteLine("PASS "+Names[i]+" 9 embedded Win32 frames, native size and alpha verified");
            }
            preview.Save(System.IO.Path.Combine(dir,"preview.png"),ImageFormat.Png);
        }
    }
    static int Main(string[] args) {
        try{
            if(args[0]=="render")for(int i=0;i<Names.Length;i++)Save(i,args[1]);
            else if(args[0]=="verify")Proof(args[1]);else return 2;
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
