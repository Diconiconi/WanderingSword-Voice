#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SoftwareZip,
    [string]$Python = 'python',
    [switch]$Preview,
    [switch]$Test
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Build on x64 Windows with .NET Framework 4.8.' }
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$client = Join-Path $root 'client'
$out = Join-Path $root 'out'
[void][IO.Directory]::CreateDirectory($out)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common = @('/nologo','/warnaserror','/optimize+','/platform:x64','/langversion:5','/codepage:65001')
$flags = $common + @('/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll',
    '/r:System.Windows.Forms.dll','/r:System.Drawing.dll',"/win32icon:$src\Icons\install.ico",
    "/win32manifest:$src\Desktop.manifest","/resource:$src\Themes\B.png,moon.png")
$logic = @('Preferences','SteamLocator','Compat','Media','Library','Plan','Transaction') |
    ForEach-Object { Join-Path $client "setup\$_.cs" }
$ui = @("$client\setup\CompatWindow.cs","$client\setup\MainUI.cs")

& "$client\player\build.ps1"
& "$client\settings\build.ps1"
if ($SoftwareZip) {
    & $Python -B -X utf8 "$client\pack.py" (Resolve-Path -LiteralPath $SoftwareZip).Path
    if ($LASTEXITCODE) { throw 'Failed to stage pinned dependencies.' }
    $flags += "/resource:$out\software.bin,program"
    $app = "$out\逸剑配音管理器.exe"
    & $csc @flags /target:winexe "/out:$app" @logic @ui
    if ($LASTEXITCODE) { throw 'Manager build failed.' }
    Compress-Archive -LiteralPath $app,"$client\使用说明.txt" -DestinationPath "$out\WS-Software-local.zip" -Force
    Get-FileHash -LiteralPath "$out\WS-Software-local.zip"
} else {
    & $csc @flags /target:library "/out:$out\CompileCheck.dll" @logic @ui
    if ($LASTEXITCODE) { throw 'Manager compilation failed.' }
    Write-Host 'Client compiled. Use -SoftwareZip to supply runtime components for a local manager.'
}
if ($Preview) {
    & $csc @flags /define:PREVIEW /target:exe /main:Preview "/out:$out\Preview.exe" @logic @ui "$client\Preview.cs"
    if ($LASTEXITCODE) { throw 'Preview build failed.' }
    & "$out\Preview.exe"
    if ($LASTEXITCODE) { throw 'Manager layout check failed.' }
    & "$client\settings\build.ps1" -Preview
}
if ($Test) {
    & "$client\player\tests\test.ps1"
    & $csc @common /target:exe /main:TestSteam "/out:$out\SteamTest.exe" "$client\setup\SteamLocator.cs" "$root\tests\test_steam.cs"
    if ($LASTEXITCODE) { throw 'Steam path test build failed.' }
    & "$out\SteamTest.exe"
    if ($LASTEXITCODE) { throw 'Steam path test failed.' }
    & $csc @common /target:exe "/out:$out\TempoTest.exe" "$client\player\Tempo.cs" "$client\player\Qingxu110.cs" "$root\tests\test_tempo.cs"
    if ($LASTEXITCODE) { throw 'Tempo test build failed.' }
    & "$out\TempoTest.exe"
    if ($LASTEXITCODE) { throw 'Tempo test failed.' }
    if ($SoftwareZip) {
        & $csc @flags /target:exe /define:FIXTURE "/out:$out\Verify.exe" @logic "$client\Fixture.cs"
        if ($LASTEXITCODE) { throw 'Offline fixture build failed.' }
    }
}
