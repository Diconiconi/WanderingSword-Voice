#requires -Version 7.0
# Build all four players before building the settings tool, which pins their digests.
[CmdletBinding()]
param([switch]$Recompile)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Build on Windows with .NET Framework 4.8.' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$assets = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\src'))
$icon = Join-Path $assets 'Icons\player.ico'
$common = @(
    'Preferences.cs', 'VoiceLevel.cs', 'Output.cs', 'Qingxu110.cs', 'Tempo.cs',
    'Player.cs', 'Edition.cs', 'VoicePack.cs', 'YuwenVoice.cs', 'VoiceKeys.cs'
)
$utf8 = [Text.UTF8Encoding]::new($false, $true)

# Read PE metadata only. The build never starts a player or loads a decoder.
function Test-PlayerBinary([string]$Path, [bool]$Opus, [bool]$Compat) {
    $file = [IO.File]::OpenRead($Path)
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($file)
        try {
            $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            if ($pe.PEHeaders.CoffHeader.Machine.ToString() -ne 'Amd64' -or
                $pe.PEHeaders.PEHeader.Subsystem.ToString() -ne 'WindowsGui' -or
                $md.GetAssemblyDefinition().Version.ToString() -ne '0.1.9.0') {
                throw "Unexpected player architecture or version in $Path"
            }
            $types = foreach ($id in $md.TypeDefinitions) {
                $md.GetString($md.GetTypeDefinition($id).Name)
            }
            if (($types -contains 'OpusVoice') -ne $Opus -or $types -contains 'AutoLink') {
                throw "Player feature mismatch in $Path"
            }
            foreach ($type in 'Player','VoiceOutput','Tempo','Qingxu110','VoiceKeys','VoiceLevel','Preferences','YuwenVoice','VoicePack') {
                if ($type -notin $types) { throw "Missing player type $type" }
            }
        } finally { $pe.Dispose() }
    } finally { $file.Dispose() }
    $hex = [BitConverter]::ToString([IO.File]::ReadAllBytes($Path))
    $profiles = @('YijianVoiceBeta','YijianVoiceCompat017')
    foreach ($value in @($profiles[[int]$Compat],'voice-pack.tsv','yuwen-voice.txt','Ctrl+Shift+F8','routes.tsv','--check','--game')) {
        if (!$hex.Contains([BitConverter]::ToString([Text.Encoding]::Unicode.GetBytes($value)))) {
            throw "Missing player constant $value"
        }
    }
    foreach ($value in @($profiles[[int](!$Compat)],'guard.tsv','voice_state.tsv','auto.txt','auto_log','Ctrl+F8')) {
        if ($hex.Contains([BitConverter]::ToString([Text.Encoding]::Unicode.GetBytes($value)))) {
            throw "Unexpected player constant $value"
        }
    }
}

function Build-PlayerVariant([string]$Mode, [string]$Tier) {
    $name = "$Mode-$Tier"
    $compat = $Mode -eq 'manual'
    $opus = $Tier -eq 'standard'
    $out = Join-Path $PSScriptRoot $name
    [void][IO.Directory]::CreateDirectory($out)
    $exe = Join-Path $out 'Player.exe'
    $stamp = Join-Path $out 'build.sha256'
    $files = @($common | ForEach-Object { Join-Path $PSScriptRoot $_ })
    $opts = @('/nologo','/langversion:5','/platform:x64','/optimize+','/warnaserror','/codepage:65001',
              '/target:winexe','/r:System.Web.Extensions.dll',"/out:$exe","/win32icon:$icon")
    if ($opus) {
        $files += (Join-Path $PSScriptRoot 'OpusBuild.cs'), (Join-Path $PSScriptRoot 'OpusVoice.cs')
        $opts += '/define:STANDARD'
    }
    if ($compat) { $opts += '/define:COMPAT_PROFILE' }
    $inputs = @($PSCommandPath,$csc,$icon) + $files
    $fingerprint = $name + ' ' + ((Get-FileHash -LiteralPath $inputs -Algorithm SHA256).Hash -join ' ')
    # The Framework compiler emits a fresh assembly ID on every invocation.
    # Preserve the exact executable if both its inputs and output are unchanged.
    $cached = !$Recompile -and [IO.File]::Exists($stamp) -and [IO.File]::Exists($exe) -and
        [IO.File]::ReadAllText($stamp,$utf8) -ceq ($fingerprint + ' ' + (Get-FileHash -LiteralPath $exe).Hash)
    if (!$cached) {
        $oldTmp = $env:TMP
        $oldTemp = $env:TEMP
        try {
            $env:TMP = $env:TEMP = $out
            & $csc @opts @files
            if ($LASTEXITCODE -ne 0) { throw "Player build failed for $name" }
        } finally { $env:TMP = $oldTmp; $env:TEMP = $oldTemp }
    }
    Test-PlayerBinary $exe $opus $compat
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    if (!$cached) { [IO.File]::WriteAllText($stamp, "$fingerprint $hash", $utf8) }
    Write-Output "Player $name x64 0.1.9 SHA256 $hash"
}

foreach ($mode in 'normal','manual') {
    foreach ($tier in 'standard','lossless') { Build-PlayerVariant $mode $tier }
}
