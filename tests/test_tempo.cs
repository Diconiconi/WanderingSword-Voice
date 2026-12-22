// C# 5, compile with src/Tempo.cs and the unchanged Qingxu110.cs.
// All waveforms are in-memory numerical arrays. No audio device or game access.
using System;
using System.Diagnostics;
using System.Globalization;

internal static class TestTempo {
    static int checks;
    const int Offset = 53;
    static readonly int[] Speeds = {75,90,100,110,125,150};
    static readonly bool[] Flags = {false,true};
    static void Require(bool condition, string note) {
        if (!condition) throw new Exception(note);
        checks++;
    }
    static void Reject(Action action) {
        try { action(); } catch (ArgumentException) { checks++; return; }
        throw new Exception("Invalid parameters accepted");
    }
    static int Expected(int frames, bool fast, int speed) {
        if (frames == 0) return 0;
        return Math.Max(1, (int)Math.Round(frames * 100m / (fast ? 1.1m : 1m) / speed,
            MidpointRounding.AwayFromZero));
    }
    static byte[] Pack(short[] pcm) {
        var result = new byte[Offset + pcm.Length * 2 + 125];
        for (int i=0;i<result.Length;i++) result[i]=0x70;
        Buffer.BlockCopy(pcm,0,result,Offset,pcm.Length*2);
        return result;
    }
    static bool Equal(short[] a,short[] b) {
        if (a.Length != b.Length) return false;
        for (int i=0;i<a.Length;i++) if (a[i]!=b[i]) return false;
        return true;
    }
    static short[] Harmonic(int count, int channels, double hz) {
        var x=new short[count*channels];
        for (int i=0;i<count;i++) {
            double phase = i * 2 * Math.PI * hz / 44100.0;
            short v=(short)Math.Round(12000*Math.Sin(phase)+2100*Math.Sin(2*phase)+850*Math.Sin(3*phase));
            x[i*channels]=v;
            if (channels==2) x[2*i+1]=(short)-v;
        }
        return x;
    }
    static void Edge(int n,int channels,bool fast,int speed) {
        var input=Harmonic(n,channels,192.7);
        var data=Pack(input);
        var y=Tempo.Render(data,Offset,n,channels,fast,speed);
        int expected=Expected(n,fast,speed);
        Require(y.Length==expected*channels && Tempo.Frames(n,fast,speed)==expected,"frame count");
        if (n>0) Require(y[0]==input[0],"onset");
        if (expected>1) Require(y[y.Length-1]==input[input.Length-1],"tail");
        for(int i=0;i<y.Length;i+=channels) {
            if (Math.Abs((int)y[i])>14950) throw new Exception("bleed");
            if (channels==2 && y[i]!=-y[i+1]) throw new Exception("channel phase");
        }
        if(speed==100 && !fast) Require(Equal(input,y),"unity changed");
        if(speed==100 && fast && n>=10000)
            Require(Equal(Qingxu110.Stretch(data,Offset,n,channels),y),"legacy changed");
        var original=Pack(input);
        for (int i=0;i<data.Length;i++) if (original[i]!=data[i]) throw new Exception("mutated source");
    }
    static double Pitch(short[] samples,int channels) {
        int start=-1,finish=-1,cycles=0;
        for (int i=channels;i<samples.Length;i+=channels) {
            if (samples[i-channels]<0 && samples[i]>=0) {
                if (start<0) start=i/channels;
                else { finish=i/channels;cycles++; }
            }
        }
        return cycles*44100.0/(finish-start);
    }
    static void Main() {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        foreach (var fast in Flags) foreach (int p in Speeds) {
            foreach (int n in new[]{0,1,2,3,4,5,6,7,8,9,10,11,12,19,31,44,63,75,128,223,440,441,
                 795,881,882,883,1300,1470,1660,2048,2351,2646,2812,2952,2953,3171,3391,3550,3936,
                 3937,3938,4200,5519,9999,10000,10001,13317,30003}) {
                Edge(n,1,fast,p);
                Edge(n,2,fast,p);
            }
        }
        var rng=new Random(4031);
        for(int t=0;t<300;t++) Edge(rng.Next(1,17500),1+rng.Next(2),rng.Next(2)==1,rng.Next(75,151));
        Console.WriteLine("PASS short arrays, single/shared clip bounds, exact edges, opposing stereo, legacy equality");
        foreach (int p in Speeds) foreach (var fast in Flags) {
            int n=350122;
            var data=Pack(Harmonic(n,1,181.5));
            Stopwatch sw=Stopwatch.StartNew();
            var pcm=Tempo.Render(data,Offset,n,1,fast,p);
            sw.Stop();
            double hz=Pitch(pcm,1);
            Require(pcm.Length==Expected(n,fast,p),"duration");
            Require(Math.Abs(hz-181.5)<1.5,"pitch");
            Console.WriteLine("speed={0} oldQX={1} frames={2} f0={3:F2} Hz render={4:F2} ms",
                p,fast,pcm.Length,hz,sw.Elapsed.TotalMilliseconds);
            foreach(double tone in new[]{87.0,251.3,375.2}) {
                var stereo=Pack(Harmonic(88200,2,tone));
                double measured=Pitch(Tempo.Render(stereo,Offset,88200,2,fast,p),2);
                if (!fast || p!=100) Require(Math.Abs(tone-measured)<2.5,"stereo pitch "+tone+" "+measured);
                // Legacy anti-phase stereo uses its own channel sum; equality is tested separately.
            }
            int length=17823;
            var zeros=Tempo.Render(Pack(new short[length]),Offset,length,1,fast,p);
            Require(Equal(zeros,new short[Expected(length,fast,p)]),"silence");
            var extremes=new short[length*2];
            for (int i=0;i<length;i++) { extremes[2*i]=short.MinValue;extremes[2*i+1]=short.MaxValue; }
            var rails=Tempo.Render(Pack(extremes),Offset,length,2,fast,p);
            for(int i=0;i<rails.Length;i+=2)
                if(rails[i]!=short.MinValue || rails[i+1]!=short.MaxValue) throw new Exception("clipping");
        }
        Reject(()=>Tempo.Frames(-1,false,100));
        Reject(()=>Tempo.Frames(500,false,74));
        Reject(()=>Tempo.Frames(500,false,151));
        Reject(()=>Tempo.Render(null,0,0,1,false,100));
        Reject(()=>Tempo.Render(new byte[50],0,26,1,false,100));
        Reject(()=>Tempo.Render(new byte[50],-1,10,2,false,100));
        Reject(()=>Tempo.Render(new byte[50],11,10,2,false,100));
        Reject(()=>Tempo.Render(new byte[64],0,10,3,false,100));
        Console.WriteLine("PASS {0} assertions, no playback or audio files",checks);
    }
}
