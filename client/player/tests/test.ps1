#requires -Version 7.0
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$base=Split-Path $PSScriptRoot
$utf8=[Text.UTF8Encoding]::new($false)
$keysMock=@'
    public static uint Foreground;
    public static int Pending;
    public static System.Collections.Generic.HashSet<int> Registered=new System.Collections.Generic.HashSet<int>();
    static bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint vk){
        if(hwnd!=IntPtr.Zero || mods!=0x4006 || (vk!=0x77 && vk!=0x78 && vk!=0x79) || id!=(vk==0x77?Yuwen:(vk==0x78?Down:Up)))
            throw new Exception("Unexpected binding");
        return Registered.Add((int)vk);
    }
    static bool UnregisterHotKey(IntPtr hwnd,int id){return Registered.Remove(id==Yuwen?0x77:(id==Down?0x78:0x79));}
    static bool PeekMessage(out Message m,IntPtr hwnd,uint min,uint max,uint remove){
        m=new Message();
        if(min!=0x0312 || max!=min || remove!=1)throw new Exception("Unexpected message filter");
        if(Pending==0)return false;
        m.key=(UIntPtr)Pending;Pending=0;return true;
    }
'@
function Test-PlayerUnit([string]$name,[string]$mode){
    $testRoot=[IO.Path]::GetFullPath($PSScriptRoot)
    $folder=Join-Path $testRoot ('fixture-'+$name+'-'+[guid]::NewGuid().ToString('N'))
    $run=Join-Path $folder 'YijianVoice'
    [void][IO.Directory]::CreateDirectory((Join-Path $run 'build'))
    $oldTmp=$env:TMP
    $oldTemp=$env:TEMP
    try{
        $env:TMP=$env:TEMP=$run
        # Make all fixture writes private. No process or keyboard APIs in the test doubles.
        foreach($nameCs in 'Preferences.cs','VoiceLevel.cs'){
            $code=[IO.File]::ReadAllText((Join-Path $base $nameCs),$utf8)
            $code=$code -replace 'Environment\.GetFolderPath\(\s*Environment\.SpecialFolder\.LocalApplicationData\)','AppDomain.CurrentDomain.BaseDirectory'
            if($nameCs -eq 'Preferences.cs'){
                $code=$code -replace '(?s)    // A player started.*?(?=    internal static string Get\()',("    internal static bool GameRunning(string bin){return false;}"+[Environment]::NewLine)
            }
            if($code -match 'Environment\.GetFolderPath|Process\.|DllImport'){throw 'Fixture isolation failed'}
            [IO.File]::WriteAllText((Join-Path $run $nameCs),$code,$utf8)
        }
        $k=[IO.File]::ReadAllText((Join-Path $base 'VoiceKeys.cs'),$utf8)
        $k=$k -replace '(?s)    \[DllImport.*?(?=    readonly VoiceLevel)',($keysMock+[Environment]::NewLine)
        $k=$k -replace '(?s)    static uint Front\(\).*?(?=    static bool Next\()',('    static uint Front(){return Foreground;} static bool IsGame(uint id){return id==17;}'+[Environment]::NewLine)
        if($k -match 'DllImport|Process\.|user32\.dll'){throw 'Native keys not mocked'}
        [IO.File]::WriteAllText((Join-Path $run 'VoiceKeys.cs'),$k,$utf8)
        $sourcePlayer=[IO.File]::ReadAllText((Join-Path $base 'Player.cs'),$utf8)
        foreach($code in $sourcePlayer,([IO.File]::ReadAllText((Join-Path $base 'VoicePack.cs'),$utf8))) {
            if ($code -match 'AutoLink|AutoDialogue|voice_state\.tsv|guard\.tsv|auto\.txt|auto_log|link\.|连播|#if !?MANUAL'){
                throw "Unexpected control code"
            }
        }
        $exe=Join-Path $run 'UnitFixture.exe'
        $opts=@('/nologo','/codepage:65001','/langversion:5','/platform:x64','/optimize+','/main:Fixture','/r:System.Web.Extensions.dll',
            "/out:$exe",(Join-Path $PSScriptRoot 'Fixture.cs'),(Join-Path $base 'Edition.cs'),(Join-Path $base 'VoicePack.cs'),(Join-Path $base 'YuwenVoice.cs'),
            (Join-Path $run 'Preferences.cs'),(Join-Path $run 'VoiceLevel.cs'),(Join-Path $run 'VoiceKeys.cs'),(Join-Path $base 'Player.cs'),
            (Join-Path $base 'Qingxu110.cs'),(Join-Path $base 'Tempo.cs'))
        if($name -eq 'standard'){$opts+='/define:STANDARD'}
        if($mode -eq 'manual'){$opts+='/define:COMPAT_PROFILE'}
        & $csc @opts
        if($LASTEXITCODE){throw "Compile failed $name"}
        Write-Output "Offline fixture $mode-$name with synthetic inventory, simulated keys and audio output"
        & $exe
        if($LASTEXITCODE){throw "Test failed $name"}
    }finally{
        $env:TMP=$oldTmp
        $env:TEMP=$oldTemp
        $resolved=(Resolve-Path -LiteralPath $folder).ProviderPath
        if([IO.Path]::GetDirectoryName($resolved) -ne $testRoot -or
           [IO.Path]::GetFileName($resolved) -notmatch '^fixture-(standard|lossless)-[a-f0-9]{32}$' -or
           ((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected test path'}
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
foreach($mode in 'normal','manual'){
    Test-PlayerUnit 'standard' $mode
    Test-PlayerUnit 'lossless' $mode
}
