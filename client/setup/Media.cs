using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;

// A read-only view over release 0.1.7. The outer ZIP stores each bundle without
// compression, so every inner ZIP has the same bytes as its extracted .bin.
// No installer, code, path, or offset from the user's package is executed or trusted.
internal sealed class Media : IDisposable {
    sealed class Part {
        internal readonly string Name, Digest;
        internal readonly long Start;
        internal readonly int Length, CheckedBytes;
        internal Part(string name,long start,int length,int checkedBytes,string digest) {
            Name=name; Start=start; Length=length; CheckedBytes=checkedBytes; Digest=digest;
        }
    }
    sealed class Release {
        internal readonly long Length;
        internal readonly int DirectorySize;
        internal readonly string DirectoryDigest;
        internal readonly Part[] Parts;
        internal Release(long length,int size,string digest,params Part[] parts) {
            Length=length; DirectorySize=size; DirectoryDigest=digest; Parts=parts;
        }
    }
    // Offsets cross-checked with the original lite.idx and full.idx. Each SHA-256
    // covers the complete core or the shard central directory through EOCD.
    // The installer must still verify every extracted file against its own catalog.
    static readonly Release Standard = new Release(2932499240L, 1495,
        "531d57d9c8c55618316477ffe4d1a225c0e580923181ee932c8e0ce4edb0c57a",
        new Part("core.bin", 21342451L, 19964030, 19964030, "3037fcaadad82b3226130db8886932fe60efaf738dfe854dc507efc3e719f096"),
        new Part("voices-0.bin", 41306530L, 213622923, 378340, "882a2d8bace84bb6cbd817b8470d3246b5528f1f447d2ad71c623f78fbd546fa"),
        new Part("voices-1.bin", 254929502L, 181298047, 379439, "93396dc746086ed7570a8a5d69c380f627ec7209b0f61fd26a35c481c363b329"),
        new Part("voices-2.bin", 436227598L, 159343987, 369506, "f034bfd7c4dff72cfe24a44651fcc794c9f42c831a4edd0907d619ffcd13906c"),
        new Part("voices-3.bin", 595571634L, 161926708, 382975, "aa2cef4cfec84e630325686ac6e9b45f4ff3ce8da9881da9b7572dde52e0986c"),
        new Part("voices-4.bin", 757498391L, 187667382, 371682, "b010aac2b5ab74fce81f65f2f53618fdecf634adaeff7afa890a0356e17ad658"),
        new Part("voices-5.bin", 945165822L, 160153995, 375899, "c7349bc5520a0e359371c0ccae30bcc9b63af13a0c3c5d68190ae56798de1654"),
        new Part("voices-6.bin", 1105319866L, 153736710, 368966, "0f98cc6ff6dc10083bf87b96a0c2417a9d676672e353821bc53aa20a607b116b"),
        new Part("voices-7.bin", 1259056625L, 193993732, 369908, "bf94c52c2ea3fa64cb07630e8fb9a9f05e191cd1b0b38c1900fef50ebb001176"),
        new Part("voices-8.bin", 1453050406L, 157386350, 362715, "2a6770d55afab2e499b9695db7da1f7c22191128188740cf3b388948a5f087f1"),
        new Part("voices-9.bin", 1610436805L, 192848472, 360254, "d86b72206f2a866d68dd9cc74732f061308667008cdd7fe477728e84ab8c57cb"),
        new Part("voices-a.bin", 1803285326L, 197763139, 373450, "ca156d55fc0db3cce3ce422ce7435c10c7f5609ca860d45a90a2cb43956898c8"),
        new Part("voices-b.bin", 2001048514L, 213289838, 368551, "6df2e2f0007a173e327ee74028937f994f98aa07d03a085d943141beab398de5"),
        new Part("voices-c.bin", 2214338401L, 173850242, 368011, "b96b6b59f65a01124d69b62ed04edd6c9da4fcb4c4b3cc8d15f42d480a71b115"),
        new Part("voices-d.bin", 2388188692L, 181552234, 365289, "c547a93f23d1d6d8c7824b595fe35ff9c0e6e63ddf7551627db98b1c434fefb7"),
        new Part("voices-e.bin", 2569740975L, 210093733, 371412, "218314d87af36df80345db9f9b7dc85f156254921f3d5bda360372b128ec3e33"),
        new Part("voices-f.bin", 2779834757L, 152662988, 365569, "fb60541968696673a231f60d3a9f6f1859822977581fc063b06390e016a87e55"));
    static readonly Release Lossless = new Release(15772993615L, 1603,
        "5866f93a5882657b83904f636ec316cdf1ec9e61fd886a627462872c5c1cf8b5",
        new Part("core.bin", 21338381L, 19672503, 19672503, "5e65d723e51689bf73480b4aebb676e5dcd9140d805fb61f91bbd011adc98e26"),
        new Part("voices-0.bin", 41010933L, 1037878404, 370327, "43cc86367243276da5f7e1d7c0442a28fe55fbfb7b8f8329df30164d2fbc4b03"),
        new Part("voices-1.bin", 1078889386L, 984064656, 358042, "2b1dc5af9e54c5c864fc975b1d7c7ed7735b8833a53b56f18ad210e084cf23c4"),
        new Part("voices-2.bin", 2062954091L, 939631093, 363847, "8beaf40ba30bd944e1b01edcc727cc4cbcf57d9a1dc5df6a89bce944a8823ded"),
        new Part("voices-3.bin", 3002585233L, 945115605, 358582, "fa001f99cdca7b9e8d9f26c5b3612d6728aa7c650426f1b138b5474254d9d196"),
        new Part("voices-4.bin", 3947700887L, 966775312, 363442, "1a68d29b79ad1c56763e34bbf9d9ab85079575480eaed871837a7428f997a1f7"),
        new Part("voices-5.bin", 4914476248L, 917577922, 362902, "39b8b699002f65b014860ff8182d0f7ac2253c28353401781959f8a191f422ac"),
        new Part("voices-6.bin", 5832054219L, 1020862897, 387607, "8deaae5109d79a63952dd94e8a71d1a37b9517005631e4bd56ffc9afdbf81120"),
        new Part("voices-7.bin", 6852917165L, 998764386, 375322, "5b9ed4b5d3f78588a07303f61f8241a6aa23f6a61943a5ace99cd970017b6c16"),
        new Part("voices-8.bin", 7851681600L, 967801591, 364522, "982ff5650a02e22579659d512e60b904a20e368938ba37aa5d4f359a9d9bc6f9"),
        new Part("voices-9.bin", 8819483240L, 996362422, 370327, "20237a6c7092a3eb4fe343a3485bb9c18bc0bc5bb77e5119f4c7134befd1c36c"),
        new Part("voices-a.bin", 9815845711L, 1014925193, 374917, "b2b395d9064e197f8900c8dcee9fe4eb2584a6d799bdbaf31da4055be6dc21e0"),
        new Part("voices-b.bin", 10830770953L, 1037148657, 376402, "b72ea95501c3d4d2ebf3af5a49e9c203e55bd30e7f5440ae43ba5872187a127b"),
        new Part("voices-c.bin", 11867919659L, 994159639, 370597, "65ee647228f8998caa9d433de97569c24e8f1bcd0a1d7c7b099bb4ef4e33ca82"),
        new Part("voices-d.bin", 12862079347L, 981571420, 364657, "8f2ae1aa365f8d662fd37a37705371e32311d09a02ce850b54a49fdd712f8ad2"),
        new Part("voices-e.bin", 13843650816L, 1004277778, 369787, "e032a401a3edd6e3af1d585dcf9d2b6fea3dcadd2a16baa1961ab4f6d3e11e4d"),
        new Part("voices-f.bin", 14847928643L, 925063369, 357502, "d2339b798142b28f11e02ea7e35c96cfe760d67dd4340ed4fef87f5bb20478e5"));

    readonly CancellationToken cancel;
    readonly List<FileStream> pins=new List<FileStream>();
    readonly Dictionary<string,Slice> sources=new Dictionary<string,Slice>(StringComparer.Ordinal);
    bool disposed;
    internal bool Lite {get;private set;}

    internal Media(string path,Action<int> progress,CancellationToken token) {
        cancel=token;
        try {
            Report(progress,0);
            string media=LocalPath(path);
            bool folder=Directory.Exists(media);
            if(!folder && String.Equals(Path.GetFileName(media),"core.bin",StringComparison.OrdinalIgnoreCase)){
                media=Path.GetDirectoryName(media);folder=true;
            }
            Release edition;
            FileStream outer=null,core=null;
            if(folder) {
                if(!File.Exists(Path.Combine(media,"core.bin")) && Directory.Exists(Path.Combine(media,"资源")))
                    media=Path.Combine(media,"资源");
                core=Pin(Path.Combine(media,"core.bin"));
                edition=core.Length==Standard.Parts[0].Length?Standard:
                    core.Length==Lossless.Parts[0].Length?Lossless:null;
                if(edition==null)throw new InvalidDataException("此资源目录与 0.1.7 标准版或无损版不匹配。");
            } else {
                if(!String.Equals(Path.GetExtension(media),".zip",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("请选择 0.1.7 完整 ZIP 或已解压的资源目录。分卷请先合并。");
                outer=Pin(media);
                edition=outer.Length==Standard.Length?Standard:outer.Length==Lossless.Length?Lossless:null;
                if(edition==null || !Matches(outer,outer.Length,edition.DirectorySize,edition.DirectoryDigest))
                    throw new InvalidDataException("请选择 0.1.7 的原始完整 ZIP。重新压缩过的包请先解压，再选择资源目录。");
            }
            Lite=edition==Standard;
            for(int i=0;i<edition.Parts.Length;i++){
                cancel.ThrowIfCancellationRequested();
                Part part=edition.Parts[i];
                FileStream src=folder?(i==0?core:Pin(Path.Combine(media,part.Name))):outer;
                long start=folder?0:part.Start;
                if((folder && src.Length!=part.Length) || start>src.Length-part.Length ||
                    !Matches(src,start+part.Length,part.CheckedBytes,part.Digest))
                    throw new InvalidDataException("配音资源有损坏或版本混用，请核对 "+part.Name);
                sources.Add(part.Name,new Slice(src,start,part.Length,cancel));
                Report(progress,100*(i+1)/edition.Parts.Length);
            }
        }catch{ Dispose();throw; }
    }
    void Report(Action<int> progress,int percentage) {
        cancel.ThrowIfCancellationRequested();
        if(progress!=null)progress(percentage);
        cancel.ThrowIfCancellationRequested();
    }
    static string LocalPath(string input) {
        string path=(input??"").Trim().Trim('"').Replace('/','\\');
        if(path.Length<3 || path[1]!=':' || path[2]!='\\' || path.IndexOf(':',2)>=0)
            throw new InvalidDataException("请选择本地配音包或资源目录。");
        path=Path.GetFullPath(path);
        if(new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network)
            throw new InvalidDataException("请先将配音包下载至本地。");
        return path;
    }
    FileStream Pin(string path) {
        if(!File.Exists(path))throw new IOException("找不到 "+Path.GetFileName(path)+"，请选择完整压缩包或已解压的资源目录。");
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("请将配音包放到不含链接的本地目录后重试。");
        var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
        pins.Add(f);
        return f;
    }
    bool Matches(FileStream file,long end,int size,string expected) {
        using(var h=SHA256.Create())
        using(var s=new Slice(file,end-size,size,cancel)){
            string actual=BitConverter.ToString(h.ComputeHash(s)).Replace("-","");
            return String.Equals(actual,expected,StringComparison.OrdinalIgnoreCase);
        }
    }
    internal ZipArchive Open(string bundle) {
        if(disposed)throw new ObjectDisposedException("Media");
        cancel.ThrowIfCancellationRequested();
        Slice part;
        if(bundle==null || !sources.TryGetValue(bundle,out part))
            throw new InvalidDataException("安装清单与配音资源不匹配。");
        var view=part.NewView();
        try {return new ZipArchive(view,ZipArchiveMode.Read,false);}
        catch {view.Dispose();throw;}
    }
    public void Dispose() {
        if(disposed)return;
        disposed=true;
        foreach(var p in sources.Values)p.Dispose();
        sources.Clear();
        foreach(var f in pins)f.Dispose();
        pins.Clear();
    }

    // Keep one shared read-only handle pinned for each source. Each Open call
    // receives independent stream position and cannot seek into another part.
    sealed class Slice : Stream {
        readonly FileStream file;
        readonly long start,size;
        readonly CancellationToken token;
        long position;
        bool closed;
        internal Slice(FileStream src,long offset,long length,CancellationToken cancel) {
            file=src;start=offset;size=length;token=cancel;
            if(offset<0 || length<=0 || length>src.Length-offset)throw new InvalidDataException("配音分包范围无效。");
        }
        internal Slice NewView(){return new Slice(file,start,size,token);}
        public override bool CanSeek {get{return !closed && file.CanSeek;}}
        public override bool CanRead {get{return !closed && file.CanRead;}}
        public override bool CanWrite {get{return false;}}
        public override long Length {get{return size;}}
        public override long Position {get{return position;}set{Seek(value,SeekOrigin.Begin);}}
        public override long Seek(long offset,SeekOrigin origin) {
            if(closed)throw new ObjectDisposedException("Slice");
            long basis;
            switch(origin) {
                case SeekOrigin.Begin: basis=0;break;
                case SeekOrigin.Current: basis=position;break;
                case SeekOrigin.End: basis=size;break;
                default:throw new ArgumentException("origin");
            }
            if(offset < -basis || offset > size-basis)throw new IOException("资源分包超出边界。");
            return position=basis+offset;
        }
        public override int Read(byte[] buffer,int offset,int count) {
            if(closed)throw new ObjectDisposedException("Slice");
            token.ThrowIfCancellationRequested();
            lock(file) {
                if(file.Position!=start+position)file.Position=start+position;
                int n=file.Read(buffer,offset,(int)Math.Min(count,size-position));
                position+=n;
                return n;
            }
        }
        protected override void Dispose(bool disposing){closed=true;base.Dispose(disposing);}
        public override void Flush(){}
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Write(byte[] b,int offset,int count){throw new NotSupportedException();}
    }
}
