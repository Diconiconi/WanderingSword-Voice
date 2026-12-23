#requires -Version 7.0
[CmdletBinding()]
param([switch]$Preview,[switch]$PrivateFonts,[switch]$Recompile)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$IsWindows){throw 'Settings needs 64-bit Windows with .NET Framework.'}
if($PrivateFonts -and !$Preview){throw 'Use -PrivateFonts with -Preview.'}

$client=Split-Path -Parent $PSScriptRoot
$assets=Join-Path (Split-Path -Parent $client) 'src'
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $csc -PathType Leaf)){throw 'Missing 64-bit .NET Framework compiler.'}

$manifest=Join-Path $assets 'Desktop.manifest'
$icon=Join-Path $assets 'Icons\settings.ico'
$inputs=@($PSCommandPath,$manifest,$icon)
$flags=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/langversion:5','/warnaserror',
    '/r:System.Drawing.dll','/r:System.Windows.Forms.dll',"/win32manifest:$manifest","/win32icon:$icon")
foreach($key in 'A','B','D'){
    $file=Join-Path $assets "Themes\$key.png"
    $flags+="/resource:$file,Theme.$key"
    $inputs+=$file
}
foreach($face in 'Sans','Serif'){
    $file=Join-Path $PSScriptRoot "fonts\$face.ttf"
    $flags+="/resource:$file,Font.$face"
    $inputs+=$file
}
$sources=foreach($file in 'VoiceLevel.cs','Theme.cs','Panel.cs','Settings.cs','Preferences.cs'){
    Join-Path $PSScriptRoot $file
}
if($Preview){
    $sources+=Join-Path $PSScriptRoot 'Preview.cs'
    $flags+=@('/define:THEME_TEST','/target:exe')
    if($PrivateFonts){$flags+='/define:FORCE_PRIVATE_FONTS'}
}else{
    $flags+='/target:winexe'
    $signature=(Get-FileHash -LiteralPath ($inputs+$sources) -Algorithm SHA256).Hash -join ''
}
function Get-PlayerDigest([string]$Mode,[string]$Tier){
    if($Preview){
        $sample=[IO.MemoryStream]::new([Text.Encoding]::ASCII.GetBytes($Tier))
        try {return (Get-FileHash -InputStream $sample -Algorithm SHA256).Hash}
        finally {$sample.Dispose()}
    }
    $file=Join-Path $client "player\$Mode-$Tier\Player.exe"
    if(!(Test-Path -LiteralPath $file -PathType Leaf)){throw 'Build client/player with its build.ps1 first.'}
    return (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
}
foreach($mode in 'normal','manual'){
    $lite=Get-PlayerDigest $mode 'standard'
    $full=Get-PlayerDigest $mode 'lossless'
    if(!$lite -or !$full -or $lite -eq $full){throw "Player digests missing or identical for $mode."}
    $output=if($PrivateFonts){"preview\private-$mode"}elseif($Preview){"preview\$mode"}else{$mode}
    $dir=Join-Path $PSScriptRoot $output
    [void][IO.Directory]::CreateDirectory($dir)
    $defines=@()
    if($mode -eq 'manual'){$defines+='/define:COMPAT_PROFILE'}
    if($Preview){
        $exe=Join-Path $dir 'preview.exe'
    }else{
        $exe=Join-Path $dir 'Settings.exe'
        # The classic compiler assigns new module IDs. Reuse a successful build
        # only if the compiled file, all inputs and both player digests match.
        $expected=$signature+$lite+$full
        $cache=Join-Path $dir 'build.sha256'
        if(!$Recompile -and (Test-Path -LiteralPath $cache) -and (Test-Path -LiteralPath $exe) -and
            [IO.File]::ReadAllText($cache) -ceq ($expected+(Get-FileHash -LiteralPath $exe).Hash)){
            Get-FileHash -LiteralPath $exe | Format-List Path,Hash
            continue
        }
    }
    $link=Join-Path $dir 'Players.cs'
    [IO.File]::WriteAllText($link,"internal static class Players {internal const string Lite=""$lite"", Full=""$full"";}")
    & $csc @flags @defines "/out:$exe" @sources $link
    if($LASTEXITCODE){throw "Cannot compile $mode settings."}
    if($Preview){
        & $exe
        if($LASTEXITCODE){throw "$mode preview failed."}
    }else{
        [IO.File]::WriteAllText($cache,$expected+(Get-FileHash -LiteralPath $exe).Hash)
        Get-FileHash -LiteralPath $exe | Format-List Path,Hash
    }
}
