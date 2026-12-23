using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

static class Preferences {
#if COMPAT_PROFILE
    const string Profile="YijianVoiceCompat017";
#else
    const string Profile="YijianVoiceBeta";
#endif
#if THEME_TEST
    internal static readonly string Local=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Profile);
#else
    internal static readonly string Local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Profile);
#endif
    internal static readonly string Location=Path.Combine(Local,"location.txt");
    internal const string Tail=@"Wandering_Sword\Binaries\Win64";
    internal const string Game="JH-Win64-Shipping";
    internal const string Bridge=@"ue4ss\Mods\YijianAudition";
    static string Rate {get{return Path.Combine(Local,"speed.txt");}}
    static readonly int[] Speeds={75,90,100,110,125,150};
    // A player started by Lua through an 8.3 alias can see a different path
    // from the game's full Unicode module path. Check both name and file ID.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint GetLongPathNameW(string path,StringBuilder result,uint capacity);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,
        uint disposition,uint flags,IntPtr template);
    [StructLayout(LayoutKind.Sequential)]
    struct FileId {
        public uint Attributes,CreatedLow,CreatedHigh,AccessedLow,AccessedHigh,ModifiedLow,ModifiedHigh;
        public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out FileId id);
    static string LongName(string path){
        var text=new StringBuilder(512);
        uint n=GetLongPathNameW(path,text,(uint)text.Capacity);
        return n==0 || n>=text.Capacity ? null:text.ToString();
    }
    internal static bool SamePath(string a,string b){
        if(String.IsNullOrEmpty(a) || String.IsNullOrEmpty(b))return false;
        if(String.Equals(a,b,StringComparison.Ordinal))return true;
        string first=LongName(a),second=LongName(b);
        if(first==null || !String.Equals(first,second,StringComparison.OrdinalIgnoreCase))return false;
        // OPEN_EXISTING only, no data access, allow other handles including deletes.
        const uint flags=0x02000000|0x00200000; // directories allowed, don't follow final reparse points
        using(var x=CreateFileW(a,0,7,IntPtr.Zero,3,flags,IntPtr.Zero))
        using(var y=CreateFileW(b,0,7,IntPtr.Zero,3,flags,IntPtr.Zero)){
            FileId i,j;
            return !x.IsInvalid && !y.IsInvalid && GetFileInformationByHandle(x,out i) &&
                GetFileInformationByHandle(y,out j) && ((i.Attributes|j.Attributes)&(uint)FileAttributes.ReparsePoint)==0 &&
                (i.IndexHigh|i.IndexLow)!=0 && i.Volume==j.Volume && i.IndexHigh==j.IndexHigh && i.IndexLow==j.IndexLow;
        }
    }
    internal static bool GameRunning(string bin) {
        bool found=false;
        foreach(var p in Process.GetProcessesByName(Game))using(p){
            try {if(SamePath(Path.GetFullPath(Path.Combine(bin,Game+".exe")),p.MainModule.FileName))found=true;}
            catch(InvalidOperationException){} catch(System.ComponentModel.Win32Exception){}
        }
        return found;
    }
    internal static string Get(string path) {
        try {
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var r=new StreamReader(f,Encoding.UTF8,true,512)){
                return f.Length>1500?"":r.ReadToEnd().Trim();
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return "";
    }
    internal static void Put(string path,string value){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,value,new UTF8Encoding(false));
            for(int n=0;;n++){
                try {if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);break;}
                catch(IOException e){if(n>=6 || (e.HResult&65535)!=32)throw;Thread.Sleep(9);}
            }
        } finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static int Speed(){
        int n;return Int32.TryParse(Get(Rate),out n) && Array.IndexOf(Speeds,n)>=0 ? n:100;
    }
    internal static void SaveSpeed(int n){
        if(Array.IndexOf(Speeds,n)<0)throw new ArgumentOutOfRangeException("n");
        Put(Rate,n.ToString());
    }
}
