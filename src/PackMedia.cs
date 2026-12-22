using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

// Both paths feed the same installer. Only offsets embedded at build time
// are used. Every inner file is still verified against the embedded catalog.
internal sealed class PackMedia {
    readonly string folder;
    readonly string archive;
    readonly Dictionary<string,long[]> spans=new Dictionary<string,long[]>(StringComparer.Ordinal);
    bool checkedArchive;
    internal PackMedia(string media) : this(media, Install.Embedded("pack.index")) {}
    internal PackMedia(string media,byte[] index){
        folder=media;
        if(index==null || Directory.Exists(folder))return;
        string[] lines=Encoding.UTF8.GetString(index).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
        string leaf=lines[0];
        if(leaf!=Path.GetFileName(leaf) || !leaf.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("压缩包名称无效。");
        archive=Path.Combine(Path.GetDirectoryName(folder),leaf);
        for(int i=1;i<lines.Length;i++){
            string[] row=lines[i].Split('\t');
            spans.Add(row[0],new long[]{long.Parse(row[1]),long.Parse(row[2])});
        }
    }
    internal void Check(string bundle){
        if(archive==null){
            if(!File.Exists(Path.Combine(folder,bundle)))throw new IOException("请完整解压压缩包，缺少 "+bundle);
            return;
        }
        if(!spans.ContainsKey(bundle))throw new InvalidDataException("资源与安装包版本不符。");
        if(checkedArchive)return;
        if(!File.Exists(archive))throw new IOException("请完整解压，或将本程序放在原名 ZIP 旁。");
        try{
            using(var zip=ZipFile.OpenRead(archive)){
                foreach(var it in spans){
                    var item=zip.GetEntry("资源/"+it.Key);
                    if(item==null || item.Length!=it.Value[1] || item.CompressedLength!=item.Length)
                        throw new InvalidDataException();
                }
            }
        }catch(InvalidDataException){throw new InvalidDataException("压缩包不完整或版本不符，请重新下载。");}
        checkedArchive=true;
    }
    internal ZipArchive Open(string bundle){
        Check(bundle);
        if(archive==null)return ZipFile.OpenRead(Path.Combine(folder,bundle));
        long[] part=spans[bundle];
        var window=new Slice(archive,part[0],part[1]);
        try {return new ZipArchive(window,ZipArchiveMode.Read,false);}
        catch {window.Dispose();throw;}
    }

    // A bounded, seekable view avoids a second 15 GB copy or loading a shard
    // into RAM. ZIP64 positions remain Int64 even on a 1 GB inner shard.
    sealed class Slice : Stream {
        readonly FileStream file;
        readonly long start,length;
        public Slice(string path,long offset,long count){
            file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536);
            try{
                if(offset<0 || count<=0 || offset>file.Length-count)throw new InvalidDataException("压缩包不完整。");
                start=offset;length=count;file.Position=start;
            }catch{file.Dispose();throw;}
        }
        public override bool CanRead {get{return file.CanRead;}}
        public override bool CanSeek {get{return file.CanSeek;}}
        public override bool CanWrite {get{return false;}}
        public override long Length {get{return length;}}
        public override long Position {get{return file.Position-start;}set{Seek(value,SeekOrigin.Begin);}}
        public override long Seek(long offset,SeekOrigin origin){
            long from;
            switch(origin){
                case SeekOrigin.Begin: from=0;break;
                case SeekOrigin.End: from=length;break;
                case SeekOrigin.Current: from=Position;break;
                default:throw new ArgumentException("origin");
            }
            if(offset < -from || offset > length-from)throw new IOException("压缩包边界无效。");
            file.Position=start+from+offset;return from+offset;
        }
        public override int Read(byte[] b,int offset,int count){
            return file.Read(b,offset,(int)Math.Min(count,length-Position));
        }
        protected override void Dispose(bool disposing){if(disposing)file.Dispose();base.Dispose(disposing);}
        public override void Flush(){}
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
    }
}
