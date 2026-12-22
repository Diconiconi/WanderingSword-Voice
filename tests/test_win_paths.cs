#if !TEST
#error Isolated fixtures only. Compile with /define:TEST
#endif
using System;
using System.IO;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;

static class TestWinPaths {
    static int n;
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        n++;
    }
    static string Hex(byte[] data){return BitConverter.ToString(data).Replace("-","").ToLowerInvariant();}
    static string Row(string name,string text){
        var b=Encoding.UTF8.GetBytes(text);
        using(var hash=SHA256.Create())return Hex(hash.ComputeHash(b))+"\t"+b.Length+"\t"+name+"\n";
    }
    static void Put(string file,string content){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file,content,new UTF8Encoding(false));
    }
    static void TestReceipt(string root,string bin,string encoding,string alias){
        const string key="ue4ss/Mods/YijianAudition/Scripts/main.lua",template="local encoded_bin = \"__YJ_ANSI_BIN__\"";
        string lua=Path.Combine(bin,key),receipt=Path.Combine(bin,"YijianVoice/installed.tsv");
        string rows=Row("YijianVoice/Player.exe","mock player")+Row("dwmapi.dll","mock proxy")+Row(key,template);
        var old=Encoding.UTF8.GetBytes("YijianVoice\t0.1.3\n"+rows);
        var next=Encoding.UTF8.GetBytes("YijianVoice\tfixture\n"+rows);
        Put(Path.Combine(bin,Preferences.Game+".exe"),"ISOLATED TEST");
        Put(Path.Combine(bin,"YijianVoice/Player.exe"),"mock player");
        Put(Path.Combine(bin,"dwmapi.dll"),"mock proxy");
        Put(receipt,Encoding.UTF8.GetString(old));
        // Invoke TEST Apply in our sandbox only. Do not touch the live install mutex.
        var apply=typeof(Install).GetMethod("Apply",BindingFlags.Static|BindingFlags.NonPublic);
        Action run=()=>apply.Invoke(null,new object[]{root,"",next,old,false,(Action<int>)(p=>{}),null});
        string changed=template.Replace("__YJ_ANSI_BIN__",encoding+"00");
        Put(lua,changed);
        bool stopped=false;
        try {run();}
        catch(TargetInvocationException e){stopped=e.InnerException is InvalidDataException;}
        Check(stopped && File.ReadAllText(lua)==changed && File.ReadAllText(receipt)==Encoding.UTF8.GetString(old),"preserve changed bridge");
        foreach(string code in alias==null?new[]{encoding}:new[]{encoding,alias}){
            string bridge=template.Replace("__YJ_ANSI_BIN__",code);
            Put(lua,bridge);Put(receipt,Encoding.UTF8.GetString(old));run();
            Check(File.ReadAllText(lua)==bridge && File.ReadAllText(receipt)==Encoding.UTF8.GetString(next),"accepted exact legacy or alias receipt");
        }
    }
    static string TestAlias(string bin,string other){
        string alias=Install.VerifiedAlias(bin);
        if(alias!=null){
            Check(Install.PathForCodePage(bin,Encoding.GetEncoding(1252))==alias,"1252 to real short name");
            var bytes=new byte[alias.Length/2];
            for(int i=0;i<bytes.Length;i++)bytes[i]=Convert.ToByte(alias.Substring(2*i,2),16);
            string narrow=Encoding.ASCII.GetString(bytes);
            Check(Preferences.SamePath(bin,narrow),"alias identity");
            Check(!Preferences.SamePath(other,narrow),"wrong alias target");
            string testFile=Path.Combine(bin,"mock.exe");Put(testFile,"fixture");
            Check(Preferences.SamePath(testFile,Path.Combine(narrow,"mock.exe")),"alias module identity");
            Console.WriteLine("PASS existing ASCII alias, canonical path and file-ID checks");
        }else{
            bool stopped=false;
            try {Install.PathForCodePage(bin,Encoding.GetEncoding(1252));}catch(InvalidDataException){stopped=true;}
            Check(stopped,"refuse lossy conversion");
            Console.WriteLine("No ASCII alias for this directory. PASS controlled refusal.");
        }
        return alias;
    }
    static void Run(string root){
        string bin=Path.Combine(root,Preferences.Tail);
        Directory.CreateDirectory(bin);
        string other=Directory.CreateDirectory(Path.Combine(root,"different")).FullName;
        Check(!Preferences.SamePath(bin,other),"different directories");
        Check(Preferences.SamePath(bin,bin.ToLowerInvariant()),"same directory, case");
        string own=Process.GetCurrentProcess().MainModule.FileName;
        Check(Install.RunningAt(own),"running test executable");
        Check(!Install.RunningAt(Path.Combine(other,Path.GetFileName(own))),"ignore name collision");
        Check(Install.EncodedPath(@"C:\Steam Games\Wandering Sword\Win64")=="__YJ_ANSI_BIN__","ASCII unchanged");
        string sample=@"C:\游戏库\Wandering Sword\Win64";
        var gb=Encoding.GetEncoding(936);
        Check(Install.PathForCodePage(sample,gb)==Hex(gb.GetBytes(sample)),"GBK unchanged");
        Check(Install.PathForCodePage(sample,Encoding.UTF8)==Hex(Encoding.UTF8.GetBytes(sample)),"UTF-8 unchanged");
        bool stopped=false;
        try {Install.PathForCodePage(Path.Combine(bin,"未创建"),Encoding.GetEncoding(1252));}
        catch(InvalidDataException){stopped=true;}
        Check(stopped,"no replacement for unavailable alias");
        string alias=TestAlias(bin,other);
        // Some workspaces have a CJK 8.3 name even on volumes supporting aliases.
        string temp=Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
        string scratch=Path.GetFullPath(Path.Combine(temp,"YijianMock-"+Guid.NewGuid().ToString("N")+"-武侠"));
        Check(Path.GetDirectoryName(scratch)==temp && !Directory.Exists(scratch),"isolated alias test root");
        Directory.CreateDirectory(scratch);
        try { TestAlias(scratch,other); }
        finally {
            string fixture=Path.Combine(scratch,"mock.exe");
            if(File.Exists(fixture))File.Delete(fixture);
            Directory.Delete(scratch,false);
        }
        if(alias!=null || Encoding.Default.GetString(Encoding.Default.GetBytes(bin))==bin)
            TestReceipt(root,bin,Install.EncodedPath(bin),alias);
        Console.WriteLine("PASS "+n+" checks. Local code page "+Encoding.Default.CodePage);
    }
    static int Main(){
        string parent=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sandbox");
        string root=Path.GetFullPath(Path.Combine(parent,"武侠 "+Guid.NewGuid().ToString("N").Substring(0,10)));
        if(!String.Equals(Path.GetDirectoryName(root),parent,StringComparison.OrdinalIgnoreCase) || Directory.Exists(root))return 2;
        try{Run(root);return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
