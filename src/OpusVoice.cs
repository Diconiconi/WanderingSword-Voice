using System;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

// Decoder for the standard edition's single-stream, single-channel 20 ms Ogg Opus files.
// The route supplies the exact 44.1 kHz sample count, not the padded packet duration.
// No device, mixer, game or preference access. PCM lives in memory only.
internal static class OpusVoice
{
    internal const int MaxFrames = 120 * 44100;
    internal const int MaxBytes = 8 * 1024 * 1024;
    const int Packet = 960, Skip = 312, Taps = 96, Left = Taps/2-1;
    static readonly Lazy<Api> Native = new Lazy<Api>(() => new Api());
    static readonly uint[] Checksums = MakeCrc();
    static readonly float[][] Filter = MakeFilter();

    // Load the exact installer-pinned library from beside Player.exe. Keep the
    // file open, without write/delete sharing, from digest check through load.
    // Dependencies of this standalone x64 build come only from System32.
    sealed class Api
    {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
        static extern IntPtr LoadLibraryExW(string name, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", CharSet=CharSet.Ansi, ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate IntPtr CreateFn(int rate, int channels, out int error);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int DecodeFn(IntPtr decoder, IntPtr packet, int bytes,
                                       IntPtr pcm, int frameSize, int fec);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void DestroyFn(IntPtr decoder);
        readonly IntPtr module; // Single reference held for the player's lifetime.
        readonly CreateFn create;
        internal readonly DecodeFn Decode;
        internal readonly DestroyFn Destroy;

        Delegate Export(string key, Type type) {
            IntPtr p = GetProcAddress(module, key);
            if(p == IntPtr.Zero) throw new EntryPointNotFoundException(key);
            return Marshal.GetDelegateForFunctionPointer(p, type);
        }
        internal Api() {
            if(IntPtr.Size != 8) throw new PlatformNotSupportedException("标准版需要 64 位系统");
            string dll = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "opus.dll"));
            using(var file = new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.Read))
            using(var sha = SHA256.Create()) {
                var hash = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
                if(!String.Equals(hash, OpusBuild.SHA, StringComparison.Ordinal))
                    throw new InvalidDataException("标准版解码库校验未通过");
                module = LoadLibraryExW(dll, IntPtr.Zero, 0x800 /* LOAD_LIBRARY_SEARCH_SYSTEM32 */);
                if(module == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            create = (CreateFn)Export("opus_decoder_create", typeof(CreateFn));
            Decode = (DecodeFn)Export("opus_decode_float", typeof(DecodeFn));
            Destroy = (DestroyFn)Export("opus_decoder_destroy", typeof(DestroyFn));
        }
        internal IntPtr Create() {
            int error;
            var state = create(48000, 1, out error);
            if(state == IntPtr.Zero || error != 0) {
                if(state != IntPtr.Zero) Destroy(state);
                throw new InvalidDataException("无法创建 Opus 解码器 " + error);
            }
            return state;
        }
    }

    internal static void CheckDecoder() {
        Api api = Native.Value;
        api.Destroy(api.Create());
    }

    static uint[] MakeCrc() {
        var lut = new uint[256];
        for(int i=0; i<256; i++) {
            uint value = (uint)i << 24;
            for(int b=0; b<8; b++)
                value = (value << 1) ^ ((value >> 31) == 0 ? 0u : 0x04c11db7u);
            lut[i] = value;
        }
        return lut;
    }
    static uint PageCrc(byte[] data, int start, int end) {
        uint value=0;
        for(int i=start; i<end; i++) {
            byte b = (i >= start+22 && i < start+26) ? (byte)0 : data[i];
            value = (value << 8) ^ Checksums[(value >> 24) ^ b];
        }
        return value;
    }
    static void Require(bool ok, string part) {
        if(!ok) throw new InvalidDataException("标准版 Opus 数据无效：" + part);
    }
    static bool Magic(byte[] data, int offset, string s) {
        for(int i=0;i<s.Length;i++) if(data[offset+i] != (byte)s[i])return false;
        return true;
    }

    // Accept exactly one complete logical stream. No continuations, chained
    // streams, unbounded packets, metadata-driven allocations, or gap concealment.
    static void ReadPages(byte[] data, IntPtr bytes, IntPtr samples, int target, Api api, IntPtr decoder) {
        int p=0, decoded=0;
        uint serial=BitConverter.ToUInt32(data, 14), sequence=0;
        while(p < data.Length) {
            Require(data.Length-p>=27 && Magic(data,p,"OggS") && data[p+4]==0, "OggS");
            bool last = data[p+5]==4;
            Require((sequence==0 ? data[p+5]==2 : data[p+5]==0 || (last && sequence>=2)) &&
                    BitConverter.ToUInt32(data,p+14)==serial &&
                    BitConverter.ToUInt32(data,p+18)==sequence, "页序");
            long granule=BitConverter.ToInt64(data,p+6);
            int n=data[p+26], lace=p+27, body=lace+n;
            Require(n>0 && body<=data.Length && data[body-1]<255, "分段表");
            int end=body;
            for(int i=lace; i<body; i++) end+=data[i];
            Require(end<=data.Length && last==(end==data.Length), "页边界");
            Require(PageCrc(data,p,end)==BitConverter.ToUInt32(data,p+22), "页校验");
            if(sequence==0) {
                Require(n==1 && granule==0 && end-body==19 && Magic(data,body,"OpusHead") &&
                        data[body+8]==1 && data[body+9]==1 &&
                        BitConverter.ToUInt16(data,body+10)==Skip &&
                        BitConverter.ToUInt32(data,body+12)==44100 &&
                        BitConverter.ToUInt16(data,body+16)==0 && data[body+18]==0, "OpusHead");
            } else if(sequence==1) {
                Require(n==1 && granule==0 && end-body==27 && Magic(data,body,"OpusTags") &&
                        BitConverter.ToUInt32(data,body+8)==11 && Magic(data,body+12,"YijianVoice") &&
                        BitConverter.ToUInt32(data,body+23)==0, "OpusTags");
            } else {
                int offset=body, length=0, packets=0;
                for(int i=lace; i<body; i++) {
                    length+=data[i];
                    if(data[i]==255) continue;
                    Require(++packets<=50 && length>=1 && length<=1276 && decoded<target, "音频包");
                    int frames=api.Decode(decoder,IntPtr.Add(bytes,offset),length,
                                          IntPtr.Add(samples,decoded*4),Packet,0);
                    Require(frames==Packet, "解码帧数");
                    decoded+=Packet;
                    offset+=length;
                    length=0;
                }
                Require(last ? granule==target && decoded>=target && decoded-target<Packet
                             : granule==decoded && decoded<target, "样本位置");
            }
            sequence++;
            p=end;
        }
        Require(sequence>=3 && decoded>=target, "末页");
    }

    // 48 kHz -> 44.1 kHz. Each of the 147 fractional phases is a unit-DC
    // Blackman-windowed sinc low-pass. Directly center the FIR on the desired
    // sample to avoid adding group delay to short lines or to DONE timing.
    static float[][] MakeFilter() {
        var bank=new float[147][];
        const double cutoff=20850.0/24000.0;
        for(int p=0; p<bank.Length; p++) {
            double sum=0;
            var taps=new float[Taps];
            for(int j=0; j<Taps; j++) {
                double x=Math.PI*(j-Left-p/147.0);
                double w=0.42+0.5*Math.Cos(x/(Taps/2))+0.08*Math.Cos(2*x/(Taps/2));
                double v=w*(x==0 ? cutoff : Math.Sin(cutoff*x)/x);
                sum+=v;
                taps[j]=(float)v;
            }
            for(int j=0; j<Taps; j++) taps[j]=(float)(taps[j]/sum);
            bank[p]=taps;
        }
        return bank;
    }

    static byte[] Wave(float[] x, int frames) {
        var result=new byte[44+frames*2];
        using(var writer=new BinaryWriter(new MemoryStream(result))) {
            writer.Write(0x46464952); writer.Write(result.Length-8); writer.Write(0x45564157);
            writer.Write(0x20746D66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(44100); writer.Write(88200); writer.Write((short)2); writer.Write((short)16);
            writer.Write(0x61746164); writer.Write(frames*2);
        }
        int phase=0, a=Skip;
        for(int o=44; o<result.Length; o+=2) {
            float[] h=Filter[phase];
            float v=0;
            for(int k=0; k<Taps; k+=8) {
                int j=a+k;
                v+=(h[k]*x[j]+h[k+1]*x[j+1]+h[k+2]*x[j+2]+h[k+3]*x[j+3])+
                   (h[k+4]*x[j+4]+h[k+5]*x[j+5]+h[k+6]*x[j+6]+h[k+7]*x[j+7]);
            }
            int value=v>=1 ? 32767 : v<=-1 ? -32768 : (int)(v*32768f+(v<0 ? -0.5f : 0.5f));
            if(value>32767) value=32767;
            result[o]=unchecked((byte)value);
            result[o+1]=unchecked((byte)(value>>8));
            ++a;
            phase+=13; // step = 160 / 147
            if(phase>=147) { phase-=147; ++a; }
        }
        return result;
    }

    internal static byte[] Decode(byte[] encoded, int originalFrames) {
        Require(originalFrames>=1 && originalFrames<=MaxFrames, "原始帧数");
        Require(encoded!=null && encoded.Length>=27 && encoded.Length<=MaxBytes, "文件长度");
        int target=Skip+(originalFrames*160+73)/147;
        // Permit one padded final packet. FIR padding is zero outside playable data.
        float[] samples=new float[target+Packet+Taps];
        Api api=Native.Value;
        IntPtr decoder=api.Create();
        GCHandle input=default(GCHandle), output=default(GCHandle);
        try {
            input=GCHandle.Alloc(encoded,GCHandleType.Pinned);
            output=GCHandle.Alloc(samples,GCHandleType.Pinned);
            ReadPages(encoded,input.AddrOfPinnedObject(),
                      IntPtr.Add(output.AddrOfPinnedObject(),Left*4),target,api,decoder);
        } finally {
            if(output.IsAllocated) output.Free();
            if(input.IsAllocated) input.Free();
            api.Destroy(decoder);
        }
        Array.Clear(samples,Skip,Left);
        Array.Clear(samples,Left+target,Taps);
        return Wave(samples,originalFrames);
    }
}
