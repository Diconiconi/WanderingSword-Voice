using System;
using System.IO;
using System.Collections.Generic;

// Only known old recordings, including the exact interval for a shared dialogue WAV.
// Never send the rest of a Seed scene through the tempo shifter.
static class Qingxu110 {
    private static readonly HashSet<string> allow = new HashSet<string>(StringComparer.Ordinal);
    static string Key(string[] r) { return r[2]+"\t"+r[4]+"\t"+r[5]+"\t"+r[6]; }
    public static void Load(string home) {
        string rule=Path.Combine(home,"build","Qingxu110.tsv");
        if(File.Exists(rule)) foreach(string line in File.ReadLines(rule)) allow.Add(line);
    }
    public static bool Use(string[] r) {return r!=null && allow.Contains(Key(r));}
    // WSOLA. Align a new grain to the existing tail, using a single lag for both channels.
    // Candidate shifts are centred on the exact 11:10 timeline, so errors cannot accumulate.
    static int Best(short[] source, int prev, int ideal, int limit, int n, int channels) {
        const int rad=355;
        int lo=Math.Max(0,ideal-rad), hi=Math.Min(limit,ideal+rad), best=ideal;
        for(int pass=0;pass<2;pass++) {
            int hop=pass==0 ? 5:1;
            int stride=pass==0 ? 9:3;
            int l=pass==0?lo:Math.Max(lo,best-5),h=pass==0?hi:Math.Min(hi,best+5);
            double score=-3;
            for(int q=l;q<=h;q+=hop) {
                double aa=1,bb=1,ab=0;
                int a=prev*channels, b=q*channels, step=stride*channels;
                for(int j=0;j<n;j+=stride,a+=step,b+=step) {
                    int x=source[a],z=source[b];
                    if(channels==2) {x+=source[a+1];z+=source[b+1];}
                    aa+=(double)x*x;bb+=(double)z*z;ab+=(double)x*z;
                }
                double dev=(double)(q-ideal)/rad;
                double fit=2*ab/(aa+bb) - 0.08*dev*dev;
                if(fit>score) {score=fit;best=q;}
            }
        }
        return best;
    }
    const int overlap=1102;
    static readonly double[] blend=Window();
    static double[] Window() {
        var w=new double[overlap];
        for(int j=0;j<w.Length;j++) w[j]=0.5-0.5*Math.Cos(Math.PI*j/(overlap-1));
        return w;
    }
    public static short[] Stretch(byte[] wav, int offset, int frames, int channels) {
        if(frames<10000 || (channels!=1 && channels!=2)) throw new InvalidDataException("Unsupported QX clip");
        int m=checked((frames*10+5)/11), skip=frames-m;
        var src=new short[checked(frames*channels)];var dst=new short[checked(m*channels)];
        Buffer.BlockCopy(wav,offset,src,0,src.Length*2);
        int anchor=m-overlap-500;
        int steps=Math.Max(2,(int)Math.Round(anchor/2536.0));
        int old=0, previousShift=0;
        for(int i=1;i<=steps;i++) {
            int pos=(int)((long)anchor*i/steps);
            int q=(i==steps) ? pos+skip : Best(src,pos+previousShift,pos+(int)Math.Round((double)skip*i/steps),pos+skip,overlap,channels);
            int nn=(pos-old)*channels;
            if(nn>0) Array.Copy(src,(old+previousShift)*channels,dst,old*channels,nn);
            int k=(pos+previousShift)*channels,l=q*channels,u=pos*channels;
            for(int j=0;j<overlap;j++) {
                double wt=blend[j];
                for(int c=0;c<channels;c++,k++,l++,u++) {
                    dst[u]=(short)Math.Round((1-wt)*src[k]+wt*src[l]);
                }
            }
            previousShift=q-pos;old=pos+overlap;
        }
        Array.Copy(src,(old+skip)*channels,dst,old*channels,(m-old)*channels);
        return dst;
    }
}