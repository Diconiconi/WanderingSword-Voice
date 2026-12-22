#Requires -Version 5.1
# Build against the fixture-only branch. Neither Steam nor a game install is needed.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'Missing .NET Framework x64 compiler.' }
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $base = [IO.Path]::GetFullPath((Join-Path $PWD.Path 'test-out'))
    $dir = [IO.Directory]::CreateDirectory($base)
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Link at test-out.' }
    $work = Join-Path $base ('c-' + [Guid]::NewGuid().ToString('N').Substring(0,10))
    New-Item -ItemType Directory -Path $work -ErrorAction Stop | Out-Null
    $exe = Join-Path $work 'guard-test.exe'
    & $csc /nologo /platform:x64 /codepage:65001 /optimize+ /define:CONFLICT_TEST "/out:$exe" `
        src\Preferences.cs src\ConflictGuard.cs tests\test_conflicts.cs
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the conflict helper tests.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Tests failed. Fixtures retained in $work" }
    # Only clean this run's own generated files, leaving other test results alone.
    $actual = Get-Item -LiteralPath $work
    if ($actual.Parent.FullName -ne $base -or $actual.FullName -ne $work -or
        ($actual.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected test directory.' }
    Remove-Item -LiteralPath $work -Recurse -Force
} finally {
    Pop-Location
}
