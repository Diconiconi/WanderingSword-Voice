using System;
using System.IO;
using System.Runtime.InteropServices;

// Single-threaded owner. The driver can access the unmanaged block until unprepare.
sealed class VoiceOutput : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format
    {
        public ushort Tag, Channels;
        public uint Rate, BytesPerSecond;
        public ushort Align, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr Data;
        public uint Length, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential, Size = 12)]
    struct Position { public uint Type, Value; } // MMTIME has an 8-byte union.

    const string WinMM = "winmm.dll";
    [DllImport(WinMM)] static extern uint waveOutOpen(out IntPtr output, uint id,
        ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport(WinMM)] static extern uint waveOutPrepareHeader(IntPtr output, IntPtr header, uint size);
    [DllImport(WinMM)] static extern uint waveOutWrite(IntPtr output, IntPtr header, uint size);
    [DllImport(WinMM)] static extern uint waveOutGetPosition(IntPtr output, ref Position pos, uint size);
    [DllImport(WinMM)] static extern uint waveOutReset(IntPtr output);
    [DllImport(WinMM)] static extern uint waveOutUnprepareHeader(IntPtr output, IntPtr header, uint size);
    [DllImport(WinMM)] static extern uint waveOutClose(IntPtr output);

    static readonly uint Size = (uint)Marshal.SizeOf(typeof(Header));
    static readonly int FlagOffset = Marshal.OffsetOf(typeof(Header), "Flags").ToInt32();
    const int Chunk=1764; // 40 ms, up to 160 ms queued
    sealed class Slot {
        internal IntPtr ptr;
        internal bool prepared, queued;
        internal bool Returned {
            get {return queued && (Marshal.ReadInt32(ptr,FlagOffset)&1)!=0;}
        }
    }
    readonly Slot[] slots={new Slot(),new Slot(),new Slot(),new Slot()};
    readonly short[] scratch=new short[Chunk*2];
    readonly VoiceLevel settings;
    int cursor, submitted, frames, align;
    IntPtr output;
    VoiceGain gain;
    short[] source;
    public VoiceOutput():this(new VoiceLevel()){}
    public VoiceOutput(VoiceLevel levels){settings=levels;}

    static void Check(uint result, string operation)
    {
        if (result != 0) throw new InvalidOperationException(operation + " MMRESULT=" + result);
    }

    static Format Parse(byte[] file, out int data, out int length)
    {
        if (file == null || file.Length < 12 || BitConverter.ToUInt32(file, 0) != 0x46464952 ||
            BitConverter.ToUInt32(file, 8) != 0x45564157)
            throw new InvalidDataException("Expected RIFF/WAVE");
        uint declared = BitConverter.ToUInt32(file, 4);
        if (declared < 4 || declared > file.Length - 8) throw new InvalidDataException("Invalid RIFF size");
        int end = (int)declared + 8;
        Format fmt = new Format();
        data = length = 0;
        for (int p = 12; p < end; )
        {
            if (end - p < 8) throw new InvalidDataException("Truncated chunk header");
            uint id = BitConverter.ToUInt32(file, p);
            uint size = BitConverter.ToUInt32(file, p + 4);
            p += 8;
            if (size > end - p) throw new InvalidDataException("Truncated WAV chunk");
            if (id == 0x20746D66) // fmt
            {
                if (size < 16 || fmt.Tag != 0) throw new InvalidDataException("Invalid fmt chunk");
                fmt.Tag = BitConverter.ToUInt16(file, p);
                fmt.Channels = BitConverter.ToUInt16(file, p + 2);
                fmt.Rate = BitConverter.ToUInt32(file, p + 4);
                fmt.BytesPerSecond = BitConverter.ToUInt32(file, p + 8);
                fmt.Align = BitConverter.ToUInt16(file, p + 12);
                fmt.Bits = BitConverter.ToUInt16(file, p + 14);
                if (fmt.Tag != 1 || (fmt.Channels != 1 && fmt.Channels != 2) ||
                    fmt.Rate != 44100 || fmt.Bits != 16 || fmt.Align != fmt.Channels * 2 ||
                    fmt.BytesPerSecond != fmt.Rate * fmt.Align)
                    throw new InvalidDataException("Expected PCM16 44100 Hz mono/stereo");
            }
            else if (id == 0x61746164) // data
            {
                if (data != 0) throw new InvalidDataException("Multiple data chunks");
                data = p;
                length = (int)size;
            }
            p += (int)size;
            if ((size & 1) != 0 && p < end) ++p; // RIFF chunks are word aligned.
        }
        if (fmt.Tag == 0 || length == 0 || length % fmt.Align != 0)
            throw new InvalidDataException("Missing format or incomplete PCM data");
        return fmt;
    }

    // Frames are [startFrame, endFrame). An end of zero selects the rest of the file.
    public void Play(byte[] file, int startFrame, int endFrame, bool fast = false, int percent = 100)
    {
        Stop();
        int data, length;
        Format fmt = Parse(file, out data, out length);
        int total = length / fmt.Align;
        if (endFrame == 0) endFrame = total;
        if (startFrame < 0 || startFrame >= total) throw new ArgumentOutOfRangeException("startFrame");
        if (endFrame <= startFrame || endFrame > total) throw new ArgumentOutOfRangeException("endFrame");
        align = fmt.Align;
        frames = endFrame - startFrame;
        int offset=checked(data+startFrame*align);
        if(fast || percent!=100) {
            source=Tempo.Render(file,offset,frames,fmt.Channels,fast,percent);
            frames=source.Length/fmt.Channels;
        } else {
            source=new short[checked(frames*fmt.Channels)];
            Buffer.BlockCopy(file,offset,source,0,frames*align);
        }
        gain=new VoiceGain(settings.Read());
        cursor=submitted=0;
        try
        {
            IntPtr device;
            Check(waveOutOpen(out device, uint.MaxValue, ref fmt, IntPtr.Zero, IntPtr.Zero, 0), "waveOutOpen");
            output = device;
            foreach(var s in slots)s.ptr=Marshal.AllocHGlobal((int)Size+Chunk*align);
            Pump();
        }
        catch
        {
            Stop();
            throw;
        }
    }

    void Release(Slot slot) {
        if(slot.prepared){
            Check(waveOutUnprepareHeader(output,slot.ptr,Size),"waveOutUnprepareHeader");
            slot.prepared=slot.queued=false;
        }
    }
    public void Pump() {
        if(output==IntPtr.Zero || submitted>=frames)return;
        int percent=-1;
        // Only recycle returned headers. The source, including any tempo
        // adjustment, stays immutable while the user changes the gain.
        while(submitted<frames){
            Slot s=slots[cursor];
            if(s.queued && !s.Returned)break;
            Release(s);
            if(percent<0)percent=settings.Read();
            int n=Math.Min(Chunk,frames-submitted);
            int count=n*(align/2);
            Array.Copy(source,submitted*(align/2),scratch,0,count);
            gain.Apply(scratch,count,align/2,percent);
            IntPtr data=IntPtr.Add(s.ptr,(int)Size);
            Marshal.Copy(scratch,0,data,count);
            Marshal.StructureToPtr(new Header{Data=data,Length=(uint)(n*align)},s.ptr,false);
            Check(waveOutPrepareHeader(output,s.ptr,Size),"waveOutPrepareHeader");
            s.prepared=true;
            Check(waveOutWrite(output,s.ptr,Size),"waveOutWrite");
            s.queued=true;
            submitted+=n;
            cursor=(cursor+1)%slots.Length;
        }
    }
    public bool Done {
        get {
            if(output==IntPtr.Zero)return true;
            if(submitted!=frames)return false;
            foreach(var s in slots)if(s.queued && !s.Returned)return false;
            return true;
        }
    }

    public int PlayedFrames
    {
        get
        {
            if (output==IntPtr.Zero) return 0;
            Position pos = new Position { Type = 2 }; // TIME_SAMPLES
            Check(waveOutGetPosition(output, ref pos, (uint)Marshal.SizeOf(typeof(Position))), "waveOutGetPosition");
            long value = pos.Value;
            switch (pos.Type)
            {
                case 2: break;
                case 4: value /= align; break; // TIME_BYTES
                case 1: value = value * 44100 / 1000; break; // TIME_MS
                default: throw new InvalidOperationException("Unsupported MMTIME type " + pos.Type);
            }
            return (int)Math.Min(value, frames);
        }
    }

    public void Stop()
    {
        if(output!=IntPtr.Zero && !Done)Check(waveOutReset(output),"waveOutReset");
        foreach(var s in slots){
            Release(s);
            if(s.ptr!=IntPtr.Zero){Marshal.FreeHGlobal(s.ptr);s.ptr=IntPtr.Zero;}
        }
        if (output != IntPtr.Zero)
        {
            Check(waveOutClose(output), "waveOutClose");
            output = IntPtr.Zero;
        }
        source=null;
    }

    public void Dispose() { Stop(); }
}
