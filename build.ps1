#Requires -Version 5.1
<#
.SYNOPSIS
  Build a Windows x64 demo, a compile check, a development client pair, or
  launchers for verified release media. No downloads, installation or execution.
.EXAMPLE
  .\build.ps1
.EXAMPLE
  .\build.ps1 -CompileOnly
.EXAMPLE
  .\build.ps1 -DataRoot .\versions\0.1.7-lite
.EXAMPLE
  .\build.ps1 -DataRoot .\versions\0.1.7-lite -RestoreLaunchers
.EXAMPLE
  .\build.ps1 -DataRoot .\versions\0.1.6 -RestoreLaunchers -PreviousCatalog .\versions\0.1.5\catalog.tsv
#>
[CmdletBinding()]
param(
    [switch] $CompileOnly,
    [string] $DataRoot,
    [switch] $RestoreLaunchers,
    [string] $PreviousCatalog
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($CompileOnly -and ($DataRoot -or $RestoreLaunchers -or $PreviousCatalog)) {
    throw '-CompileOnly does not accept data or release options.'
}
if ($RestoreLaunchers -and !$DataRoot) { throw '-RestoreLaunchers requires -DataRoot.' }
if ($PreviousCatalog -and !$RestoreLaunchers) { throw '-PreviousCatalog requires -RestoreLaunchers.' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Install .NET Framework 4.8 on x64 Windows.' }
$source = (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'src')).FullName
$demo = Join-Path $PSScriptRoot 'Demo.cs'
$playerSources = @('Player.cs','Preferences.cs','VoiceLevel.cs','VoiceKeys.cs','Output.cs','Qingxu110.cs','Tempo.cs','AutoLink.cs')
$settingsSources = @('Settings.cs','Panel.cs','Theme.cs','SteamLocator.cs','Preferences.cs','VoiceLevel.cs')
$opusSources = @('OpusVoice.cs','OpusBuild.cs')
$setupSources = @('Bootstrap.cs','Install.cs','SetupUI.cs','Theme.cs','SteamLocator.cs','Preferences.cs','PackMedia.cs')
$compression = @('/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
$web = @('/r:System.Web.Extensions.dll')
$gui = @('/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/win32manifest:Desktop.manifest')
foreach ($key in 'A','B','D') { $gui += "/resource:Themes\$key.png,Theme.$key" }
foreach ($key in 'Sans','Serif') { $gui += "/resource:Fonts\$key.ttf,Font.$key" }

function Get-Digest([string] $File) {
    (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Build-Executable([string] $Name, [string] $Icon, [string[]] $Files, [string[]] $Options) {
    $exe = Join-Path $stage "$Name.exe"
    & $csc /nologo /platform:x64 /optimize+ /codepage:65001 /target:winexe "/out:$exe" "/win32icon:Icons\$Icon.ico" @Options @Files
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile $Name." }
}

function Open-Receipt([string] $Path, [string] $Sha256) {
    # Keep the verified file open for reading until csc has embedded it.
    $stream = [IO.File]::OpenRead($Path)
    try {
        if ((Get-Digest $Path) -cne $Sha256) { throw 'Unrecognized release receipt. Check the version and file integrity.' }
        return $stream
    } catch {
        $stream.Dispose()
        throw
    }
}

$mode = 'demo'
if ($CompileOnly) { $mode = 'compile-only' }
if ($DataRoot) {
    $mode = 'development-client'
    $data = (Get-Item -LiteralPath $DataRoot).FullName
    $catalog = Join-Path $data 'catalog.tsv'
    if ($RestoreLaunchers) {
        $mode = 'original-full-launchers'
        if ($PreviousCatalog) {
            $mode = 'original-update-launchers'
            $prior = (Get-Item -LiteralPath $PreviousCatalog).FullName
        }
    }
}

# Never replace a previous build. Publish only after every target succeeds.
$out = Join-Path $PSScriptRoot 'out'
[void][IO.Directory]::CreateDirectory($out)
$id = [guid]::NewGuid().ToString('N').Substring(0,10)
$stage = Join-Path $out ".building-$id"
$result = Join-Path $out "$mode-$id"
New-Item -Path $stage -ItemType Directory | Out-Null
$currentReceipt = $priorReceipt = $null
Push-Location -LiteralPath $source
try {
    if ($CompileOnly) {
        # All production C# sources in one library, without an entry point,
        # working hash bindings, embedded installation catalog or private data.
        $stub = Join-Path $stage 'CompileOnly.cs'
        [IO.File]::WriteAllText($stub, @'
internal static class Edition {
    public const string Version = "compile-only", Routes = "", Guard = "";
    public const int Lines = 0;
}
internal static class PlayerBuild { public const string SHA = ""; }
'@)
        $files = @(($playerSources + $settingsSources + $setupSources) | Sort-Object -Unique)
        $refs = $web + $compression + @('/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
        $dll = Join-Path $stage 'CompileOnly.dll'
        & $csc /nologo /platform:x64 /codepage:65001 /target:library /define:EASY_MEDIA "/out:$dll" @refs $stub @files
        if ($LASTEXITCODE -ne 0) { throw 'Lossless C# compile check failed.' }
        $dll = Join-Path $stage 'CompileOnly-Standard.dll'
        & $csc /nologo /platform:x64 /codepage:65001 /target:library '/define:EASY_MEDIA;STANDARD' "/out:$dll" @refs $stub @files @opusSources
        if ($LASTEXITCODE -ne 0) { throw 'Standard C# compile check failed.' }
    } elseif (!$DataRoot) {
        Build-Executable 'VoicePanel-Demo' 'settings' @('Panel.cs','Theme.cs',$demo) ($gui + '/define:THEME_TEST')
    } else {
        # Pin each receipt to its own routes and autoplay guard. The 0.1.6
        # editions share a guard and count, but only lossless has an update.
        # Never compile C# supplied by the data directory.
        $digest = Get-Digest $catalog
        $expectedGuard = '84ed06eed79a0abf2d94095df9f51181b5438fe84efd8d686f7bb98506509cd3'
        $lines = 43951
        switch -CaseSensitive ($digest) {
            '8fc9f22251f4b971bb5e62ac284acb196d62c06a03ad4c008fbfbd5fb668f8f3' {
                $version = '0.1.7-lite'
                $expectedRoutes = '3bb52ceff5c3f8c550d50abe105559e3d162b9d26eb851563d849839c2e78355'
                $expectedGuard = '2b421ad162d7cfc9543fa26bc62f9634f2818b0b2b46b2e5422404c17ed896c4'
                $lines = 44186
            }
            'f9fb3a6c164c63d397807b4673f4fccc3538b2574c0f965068edd7e8860add4a' {
                $version = '0.1.6-lite'
                $expectedRoutes = '5b5ab0e3764792c3b67f490a120ee88c06a59bdfa46c3c4e7b9745bca28aa1c4'
            }
            '6d63c89e60d4c6092166d126b1bc25824b40fc73ef62aeab9546d1bf7895d446' {
                $version = '0.1.6'
                $expectedRoutes = '78f3fb1e5f19fd8b4c2f0d26622a56205ce31fc293cbc923848d39bb6344fbaf'
            }
            default { throw 'Unrecognized release receipt. Check the version and file integrity.' }
        }
        $currentReceipt = Open-Receipt $catalog $digest
        $standard = $version.EndsWith('-lite')
        $assemblyVersion = $version.Split('-')[0] + '.0'
        if ($standard) {
            if ($PreviousCatalog) { throw "Version $version is only available as a full package." }
            $playerSources += $opusSources
            $web += '/define:STANDARD'
            $setupDefine = '/define:EASY_MEDIA;STANDARD'
        } else {
            $setupDefine = '/define:EASY_MEDIA'
        }
        $routes = Get-Digest (Join-Path $data 'core\YijianVoice\build\routes.tsv')
        $guard = Get-Digest (Join-Path $data 'core\YijianVoice\tools\AutoDialogue\guard.tsv')
        $metadata = Get-Content -LiteralPath (Join-Path $data 'hashes.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($routes -cne $expectedRoutes -or $guard -cne $expectedGuard -or
            ($standard -and $metadata.version -cne $version) -or
            $routes -cne $metadata.routes -or $guard -cne $metadata.guard -or $metadata.lines -ne $lines) {
            throw "Mismatched $version metadata, route table or autoplay guard."
        }
        $edition = Join-Path $stage 'Edition.cs'
        [IO.File]::WriteAllText($edition, @"
using System.Reflection;
[assembly:AssemblyVersion("$assemblyVersion")]
[assembly:AssemblyInformationalVersion("$version")]
internal static class Edition {
    public const string Version = "$version", Routes = "$routes", Guard = "$guard";
    public const int Lines = $lines;
}
"@)

        if ($RestoreLaunchers) {
            # Only the original media can satisfy the embedded catalog. Never
            # emit new client executables next to these launchers.
            $setup = @($edition) + $setupSources
            $opts = $gui + $compression + $setupDefine + "/resource:$catalog,catalog"
            if ($PreviousCatalog) {
                $priorReceipt = Open-Receipt $prior '2d7d1479c47a5d0727264fc0037fb482fa7a9a8971b6ace2eb4a973751aae35c'
                Build-Executable 'Update' 'update' $setup ($opts + "/resource:$prior,previous")
            } else {
                Build-Executable 'Install' 'install' $setup $opts
            }
            Build-Executable 'Uninstall' 'remove' $setup ($opts + '/define:REMOVE')
            Write-Host 'Launchers only. Use the corresponding original release media and its unchanged client.'
        } else {
            $player = @($edition) + $playerSources
            Build-Executable 'Player' 'player' $player $web
            if ($standard) {
                $native = Join-Path $data 'core\YijianVoice\opus.dll'
                $notice = Join-Path $data 'core\YijianVoice\LICENSE-OPUS.txt'
                if ((Get-Digest $native) -cne 'c2bd8d81f45bd5e3c5a21a9271c4ffdb70e22ff08e2d9bc5028b98575392f871' -or
                    (Get-Digest $notice) -cne '01e1167d54a096d123cf6dfbbeb19587278845c6481d2d66d545669846079551') {
                    throw 'Standard decoder or license mismatch.'
                }
                Copy-Item -LiteralPath $native,$notice -Destination $stage
            }
            $sha = Get-Digest (Join-Path $stage 'Player.exe')
            $binding = Join-Path $stage 'PlayerBuild.cs'
            [IO.File]::WriteAllText($binding, 'internal static class PlayerBuild { public const string SHA = "' + $sha + '"; }')
            $settings = @($edition,$binding) + $settingsSources
            Build-Executable 'Settings' 'settings' $settings $gui
            Write-Host 'Development build only. Do not replace installed files or combine with release media.'
        }
    }
    if (!$CompileOnly) {
        foreach ($name in 'notosanssc-OFL.txt','notoserifsc-OFL.txt') {
            Copy-Item -LiteralPath (Join-Path 'Fonts' $name) -Destination $stage
        }
    }
} finally {
    if ($priorReceipt) { $priorReceipt.Dispose() }
    if ($currentReceipt) { $currentReceipt.Dispose() }
    Pop-Location
}
[IO.Directory]::Move($stage, $result)
Write-Host "Built $result"
