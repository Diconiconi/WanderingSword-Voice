#Requires -Version 5.1
# Build only the optional conflict helper. No game files, launchers or audio needed.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Missing x64 .NET Framework compiler.' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'out\conflict-helper'
[void][IO.Directory]::CreateDirectory($out)
$exe = Join-Path $out 'WS-ConflictHelper.exe'
Push-Location -LiteralPath (Join-Path $root 'src')
try {
    $options = @('/win32manifest:Desktop.manifest','/win32icon:Icons\settings.ico','/resource:Themes\B.png,moon.png',
                 '/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
    & $csc /nologo /platform:x64 /codepage:65001 /optimize+ /target:winexe "/out:$exe" @options ConflictGuard.cs ConflictWindow.cs SteamLocator.cs Preferences.cs
    if ($LASTEXITCODE -ne 0) { throw 'Conflict helper build failed.' }
    Get-Item -LiteralPath $exe
} finally { Pop-Location }
