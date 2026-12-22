#requires -Version 5.1
# Offline checks with a synthetic ZIP. No installation or game files are required.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$tool = Join-Path $PSScriptRoot 'VoiceParts.ps1'
$root = Join-Path $PSScriptRoot ('parts-test-' + [guid]::NewGuid().ToString('N'))
$archive = Join-Path $root '原始文件.zip'
$dest = Join-Path $root '发布 [A]&!'
$name = 'WS-test'
$joined = Join-Path $dest "$name.zip"
$helper = Join-Path $dest "$name-join.zip"
$folder = Join-Path $dest "$name-join"
$launcher = Join-Path $folder 'Join.cmd'
$checks = Join-Path $folder "$name.zip.sha256"

function Test-VoiceJoin([bool] $ExpectSuccess, [string] $Label) {
    $result = ' ' | & $launcher
    if (($LASTEXITCODE -eq 0) -ne $ExpectSuccess -or
        [IO.Directory]::GetFiles($dest, '*.partial').Length -gt 0) {
        throw "Check failed ($Label)  $result"
    }
    Write-Host "OK  $Label"
}

if (Test-Path -LiteralPath $root) { throw 'Test folder exists.' }
[void] [IO.Directory]::CreateDirectory($root)
try {
    $data = [byte[]]::new(2MB + 3071)
    [Random]::new(17).NextBytes($data)
    $file = Join-Path $root 'fixture.bin'
    [IO.File]::WriteAllBytes($file, $data)
    $zip = [IO.Compression.ZipFile]::Open($archive, 'Create')
    try { [void] [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file, 'fixture.bin') }
    finally { $zip.Dispose() }
    $before = (Get-FileHash -LiteralPath $archive).Hash
    $ps = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    $arguments = @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'RemoteSigned', '-File', $tool, '-Zip', $archive)
    & $ps @arguments -Name '..\bad' -OutputDirectory $dest
    if ($LASTEXITCODE -eq 0 -or [IO.Directory]::Exists($dest)) { throw 'Invalid asset name accepted.' }
    & $ps @arguments -Name $name -OutputDirectory $dest -PartBytes 1050000
    if ($LASTEXITCODE -ne 0) { throw 'Split failed.' }
    & $ps @arguments -Name $name -OutputDirectory $dest
    if ($LASTEXITCODE -eq 0) { throw 'Output folder reused.' }
    [IO.Compression.ZipFile]::ExtractToDirectory($helper, $folder)
    $first = "$joined.001"
    $saved = [IO.File]::ReadAllBytes($first)
    [IO.File]::Delete($first)
    Test-VoiceJoin $false 'missing part'
    [IO.File]::WriteAllBytes($first, $saved)
    $second = "$joined.002"
    $bytes = [IO.File]::ReadAllBytes($second)
    $bytes[0] = $bytes[0] -bxor 1
    [IO.File]::WriteAllBytes($second, $bytes)
    Test-VoiceJoin $false 'corruption of one part'
    $bytes[0] = $bytes[0] -bxor 1
    [IO.File]::WriteAllBytes($second, $bytes)
    $lines = [IO.File]::ReadAllLines($checks)
    $last = $lines[-1]
    $lines[-1] = ('0' * 64) + $last.Substring(64)
    [IO.File]::WriteAllLines($checks, $lines)
    Test-VoiceJoin $false 'incorrect total checksum'
    $lines[-1] = $last
    $lines[0] = $lines[0].Replace($name, "..\$name")
    [IO.File]::WriteAllLines($checks, $lines)
    Test-VoiceJoin $false 'unexpected file path in checksum list'
    $lines[0] = $lines[0].Replace("..\$name", $name)
    [IO.File]::WriteAllLines($checks, $lines)
    if ([IO.File]::Exists($joined)) { throw 'Unexpected output after failed join.' }
    [IO.File]::WriteAllText($joined, 'sentinel')
    Test-VoiceJoin $false 'existing ZIP'
    if ([IO.File]::ReadAllText($joined) -ne 'sentinel') { throw 'Overwrote existing ZIP.' }
    [IO.File]::Delete($joined)
    Test-VoiceJoin $true 'nested helper, unaligned final part'
    if ((Get-FileHash -LiteralPath $joined).Hash -ne $before) { throw 'Content changed.' }
    [IO.File]::Delete($joined)
    [IO.Compression.ZipFile]::ExtractToDirectory($helper, $dest)
    $launcher = Join-Path $dest 'Join.cmd'
    Test-VoiceJoin $true 'helper adjacent to parts'
    if ((Get-FileHash -LiteralPath $joined).Hash -ne $before -or
        (Get-FileHash -LiteralPath $archive).Hash -ne $before) { throw 'Hash mismatch.' }
    Write-Host 'All checks passed.'
} finally {
    $resolved = (Resolve-Path -LiteralPath $root).ProviderPath
    if ($resolved -eq $root -and [IO.Path]::GetDirectoryName($resolved) -eq $PSScriptRoot -and
        [IO.Path]::GetFileName($resolved) -match '^parts-test-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
