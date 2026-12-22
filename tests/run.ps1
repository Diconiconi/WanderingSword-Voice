#Requires -Version 5.1
# Standalone fixtures only. Never pass --verify-install to the Steam fixture.
[CmdletBinding()]
param([switch] $SkipUI)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'Missing x64 .NET Framework compiler.' }
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    # Keep the artificial game directory within the bridge's 127-character limit
    # even if the repository is checked out inside a long download path.
    $work = Join-Path ([IO.Path]::GetTempPath()) ('yj-' + [Guid]::NewGuid().ToString('N').Substring(0,12))
    New-Item -ItemType Directory -Path $work | Out-Null
    $fixtures = [ordered]@{
        steam = @('src\SteamLocator.cs', 'src\Preferences.cs')
        tempo = @('src\Tempo.cs', 'src\Qingxu110.cs')
        voice = @('src\VoiceLevel.cs', 'src\OpusVoice.cs', 'src\OpusBuild.cs')
        win_paths = @('/define:TEST;EASY_MEDIA', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
                      'src\Install.cs', 'src\PackMedia.cs', 'src\Preferences.cs', 'src\SteamLocator.cs')
    }
    foreach ($key in $fixtures.Keys) {
        $test = Join-Path $work "$key.exe"
        $files = $fixtures[$key]
        & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ "/out:$test" @files "tests\test_$key.cs"
        if ($LASTEXITCODE -ne 0) { throw "Failed to compile $key." }
        & $test
        if ($LASTEXITCODE -ne 0) { throw "Failed $key." }
        Remove-Item -LiteralPath $test
    }
    $sandbox = Join-Path $work 'sandbox'
    if (Test-Path -LiteralPath $sandbox -PathType Container) { [IO.Directory]::Delete($sandbox, $false) }
    [IO.Directory]::Delete($work, $false)
    if (!$SkipUI) { & (Join-Path $PSScriptRoot 'test_themes.ps1') }
} finally {
    Pop-Location
}
