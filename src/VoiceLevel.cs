using System;
using System.Globalization;
using System.Text;
using System.IO;

// Per-user preference, independent of the Steam library, saves and dialogue IPC.
internal sealed class VoiceLevel {
    readonly string directory, path, legacyPath;
    int good=100;
    public VoiceLevel():this(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"YijianVoiceBeta")) {}
    public VoiceLevel(string directory) {
        this.directory=directory;
        path=Path.Combine(directory,"dialogue-volume-v2.txt");
        legacyPath=Path.Combine(directory,"dialogue-volume.txt");
    }
    public int Read() {
        try {
            // Retain the previous audible level on upgrade. Only deliberate changes write v2.
            bool legacy=!File.Exists(path);
            if(legacy && !File.Exists(legacyPath)) return good;
            using(var f=new FileStream(legacy ? legacyPath : path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                if(f.Length<1 || f.Length>24)return good;
                using(var r=new StreamReader(f,Encoding.ASCII,false,64)) {
                    int v;
                    if(int.TryParse(r.ReadToEnd().Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out v) && v>=0 && v<=200)
                        good=legacy ? Math.Min(200,(v*100+VoiceGain.ReferencePercent/2)/VoiceGain.ReferencePercent) : v;
                }
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        return good;
    }
    public void Save(int value) {
        if(value<0 || value>200)throw new ArgumentOutOfRangeException("value");
        Directory.CreateDirectory(directory);
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                byte[] b=Encoding.ASCII.GetBytes(value.ToString(CultureInfo.InvariantCulture)+"\r\n");
                f.Write(b,0,b.Length);
            }
            if(File.Exists(path)) File.Replace(tmp,path,null);
            else File.Move(tmp,path);
            good=value;
        } finally {
            try {File.Delete(tmp);} catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
}

// Only applies to the next private PCM buffer, never to source files or the OS mixer.
internal sealed class VoiceGain {
    // 100 on the panel now corresponds to the old 70% PCM gain.
    internal const int ReferencePercent=70;
    const int RampFrames=441;
    int remaining;
    double level,step,target;
    static double GainPercent(int slider){return slider*ReferencePercent/100.0;}
    public VoiceGain(int initialPercent){
        if(initialPercent<0 || initialPercent>200)throw new ArgumentOutOfRangeException("initialPercent");
        target=level=GainPercent(initialPercent);
    }
    static short Scale(short s,double amount) {
        if(amount==100)return s;
        if(amount==0)return 0;
        double x=s*amount*0.01;
        if(amount>100) {
            // Soft knee shrinks continuously to zero width at unity.
            double knee=32767.0-(amount-100)*80.0;
            double peak=Math.Abs(x);
            if(peak>knee) {
                double span=32767.0-knee;
                x=Math.Sign(x)*(knee+span*Math.Tanh((peak-knee)/span));
            }
        }
        return (short)Math.Round(x,MidpointRounding.AwayFromZero);
    }
    public void Apply(short[] samples,int count,int channels,int percent) {
        if(samples==null || (channels!=1 && channels!=2) || count<0 || count>samples.Length || count%channels!=0)
            throw new ArgumentException("Bad PCM interval");
        if(percent<0 || percent>200)throw new ArgumentOutOfRangeException("percent");
        double desired=GainPercent(percent);
        if(desired!=target) {
            target=desired;
            remaining=RampFrames;
            step=(target-level)/RampFrames;
        }
        if(remaining==0 && target==100)return;
        if(remaining==0 && target==0){Array.Clear(samples,0,count);return;}
        for(int i=0;i<count;i+=channels) {
            if(remaining>0){
                level+=step;
                if(--remaining==0)level=target;
            }
            samples[i]=Scale(samples[i],level);
            if(channels==2)samples[i+1]=Scale(samples[i+1],level);
        }
    }
}
