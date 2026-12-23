#requires -Version 5.1
[CmdletBinding(DefaultParameterSetName = 'Join')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Split')][string] $Zip,
    [Parameter(Mandatory, ParameterSetName = 'Split')][string] $Name,
    [Parameter(Mandatory, ParameterSetName = 'Split')][string] $OutputDirectory,
    [Parameter(ParameterSetName = 'Split')][ValidateRange(1, 2147483647)][long] $PartBytes = 1900MB
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$buffer = [byte[]]::new(1MB)

function Assert-VoiceName([string] $Value) {
    # Restrict output names to portable asset names. Never use a path from the checksum file.
    if ($Value -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9._-]{0,95}\z' -or $Value.EndsWith('.') -or
        $Value -match '^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)') {
        throw '文件名无效。请用简短的英文、数字、点、下划线或短横线。'
    }
}

function Get-VoiceDigest([Security.Cryptography.HashAlgorithm] $Hash) {
    [void] $Hash.TransformFinalBlock([byte[]]@(), 0, 0)
    return [BitConverter]::ToString($Hash.Hash).Replace('-', '').ToLowerInvariant()
}

function Copy-VoiceSegment([IO.Stream] $Source, [IO.Stream] $Destination,
                           [long] $Remaining, [Security.Cryptography.HashAlgorithm] $Overall) {
    $segment = [Security.Cryptography.SHA256CryptoServiceProvider]::new()
    try {
        while ($Remaining -gt 0) {
            $length = [int][Math]::Min($Remaining, [long]$buffer.Length)
            $n = $Source.Read($buffer, 0, $length)
            if ($n -eq 0) { throw '文件提前结束。请核对源文件是否完整。' }
            $Destination.Write($buffer, 0, $n)
            [void] $segment.TransformBlock($buffer, 0, $n, $buffer, 0)
            [void] $Overall.TransformBlock($buffer, 0, $n, $buffer, 0)
            $Remaining -= $n
        }
        return Get-VoiceDigest $segment
    } finally { $segment.Dispose() }
}

function New-VoiceHelper([string] $Path, [string] $Manifest) {
    Add-Type -AssemblyName System.IO.Compression
    $launcher = @'
@echo off
setlocal DisableDelayedExpansion
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0VoiceParts.ps1"
set "result=%ERRORLEVEL%"
pause
exit /b %result%
'@
    $scriptBytes = [IO.File]::ReadAllBytes($PSCommandPath)
    $entries = [ordered]@{
        'Join.cmd' = [Text.Encoding]::ASCII.GetBytes(($launcher -replace '\r?\n', [Environment]::NewLine) + [Environment]::NewLine)
        'VoiceParts.ps1' = $scriptBytes
        "$Name.zip.sha256" = [Text.Encoding]::ASCII.GetBytes($Manifest)
    }
    $target = [IO.File]::Open($Path, 'CreateNew', 'Write', 'None')
    try {
        $archive = [IO.Compression.ZipArchive]::new($target, 'Create', $true)
        try {
            foreach ($item in $entries.GetEnumerator()) {
                $stream = $archive.CreateEntry($item.Key).Open()
                try { $stream.Write($item.Value, 0, $item.Value.Length) }
                finally { $stream.Dispose() }
            }
        } finally { $archive.Dispose() }
    } finally { $target.Dispose() }
}

function Split-VoiceArchive {
    Assert-VoiceName $Name
    $file = Get-Item -LiteralPath $Zip
    if ($file.PSIsContainer -or $file.Extension -ne '.zip') { throw '请选择完整的 ZIP 文件。' }
    $directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
    if (Test-Path -LiteralPath $directory) { throw '输出目录已存在。请指定新目录。' }

    $source = [IO.File]::Open($file.FullName, 'Open', 'Read', 'Read')
    try {
        if ($source.Length -lt 1 -or $source.Length -gt 999L * $PartBytes) {
            throw '文件为空或需要超过 999 卷。'
        }
        [void] [IO.Directory]::CreateDirectory($directory)
        $lines = [Collections.Generic.List[string]]::new()
        $index = 0
        while ($source.Position -lt $source.Length) {
            $index++
            $part = '{0}.zip.{1:D3}' -f $Name, $index
            Write-Host "正在分卷  $part"
            $target = [IO.File]::Open([IO.Path]::Combine($directory, $part), 'CreateNew', 'Write', 'None')
            try {
                $bytes = [Math]::Min($PartBytes, $source.Length - $source.Position)
                $hash = Copy-VoiceSegment $source $target $bytes $whole
                $lines.Add("$hash  $part")
            } finally { $target.Dispose() }
        }
        $total = Get-VoiceDigest $whole
        $lines.Add("$total  $Name.zip")
        $helper = [IO.Path]::Combine($directory, "$Name-join.zip")
        New-VoiceHelper $helper ([string]::Join([char]10, $lines.ToArray()) + [char]10)
        Write-Host "分卷完成，共 $index 卷。"
        Write-Host "$total  $Name.zip"
        Write-Host "$((Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash.ToLowerInvariant())  $Name-join.zip"
    } finally { $source.Dispose() }
}

function Join-VoiceArchive {
    $manifests = [IO.Directory]::GetFiles($PSScriptRoot, '*.zip.sha256')
    if ($manifests.Length -ne 1) { throw '请将一个版本的合并工具解压到独立文件夹。' }
    $manifest = [IO.FileInfo]::new($manifests[0])
    if ($manifest.Length -gt 256KB) { throw '校验文件过大。' }
    $stem = $manifest.Name.Substring(0, $manifest.Name.Length - '.zip.sha256'.Length)
    Assert-VoiceName $stem
    $lines = [IO.File]::ReadAllLines($manifest.FullName)
    $count = $lines.Length - 1
    if ($count -lt 1 -or $count -gt 999) { throw '分卷数量无效。' }

    # Accept the default Windows extraction layout or extraction adjacent to the parts.
    $directory = $PSScriptRoot
    $parent = [IO.Directory]::GetParent($directory)
    if ($parent -and ![IO.File]::Exists([IO.Path]::Combine($directory, "$stem.zip.001")) -and
        [IO.File]::Exists([IO.Path]::Combine($parent.FullName, "$stem.zip.001"))) {
        $directory = $parent.FullName
    }
    $output = [IO.Path]::Combine($directory, "$stem.zip")
    if (Test-Path -LiteralPath $output) { throw "已存在 $output，请先移走该文件。" }
    $parts = [Collections.Generic.List[string]]::new()
    for ($i = 0; $i -le $count; $i++) {
        $leaf = "$stem.zip"
        if ($i -lt $count) { $leaf += '.{0:D3}' -f ($i + 1) }
        $line = $lines[$i]
        if ($line -cnotmatch '\A[a-f0-9]{64}  ' -or $line.Substring(66) -cne $leaf) {
            throw '校验清单格式或分卷顺序有误。'
        }
        if ($i -eq $count) { break }
        $path = [IO.Path]::Combine($directory, $leaf)
        if (![IO.File]::Exists($path)) { throw "缺少 $leaf，请下载后重试。" }
        $parts.Add($path)
    }

    # Create a unique file in the destination directory. Move only after both checks pass.
    $temporary = "$output.$([guid]::NewGuid().ToString('N')).partial"
    $target = [IO.File]::Open($temporary, 'CreateNew', 'Write', 'None')
    try {
        try {
            for ($i = 0; $i -lt $count; $i++) {
                $leaf = [IO.Path]::GetFileName($parts[$i])
                Write-Host "正在合并与校验  $($i+1)/$count  $leaf"
                $part = [IO.File]::Open($parts[$i], 'Open', 'Read', 'Read')
                try {
                    if ($part.Length -eq 0 -or $part.Length -ge 2GB) { throw "分卷大小无效  $leaf" }
                    $hash = Copy-VoiceSegment $part $target $part.Length $whole
                    if ($hash -cne $lines[$i].Substring(0, 64)) { throw "校验失败，请重新下载 $leaf。" }
                } finally { $part.Dispose() }
            }
            $total = Get-VoiceDigest $whole
            if ($total -cne $lines[$count].Substring(0, 64)) { throw '整包校验失败。请核对版本。' }
            $target.Flush($true)
        } finally { $target.Dispose() }
        [IO.File]::Move($temporary, $output)
    } catch {
        [IO.File]::Delete($temporary)
        throw
    }
    Write-Host "校验通过。请打开逸剑配音管理器，选择这个 ZIP，无需解压  $output" -ForegroundColor Green
    Write-Host "SHA-256  $total"
}

$whole = [Security.Cryptography.SHA256CryptoServiceProvider]::new()
try {
    if ($PSCmdlet.ParameterSetName -eq 'Split') { Split-VoiceArchive }
    else { Join-VoiceArchive }
} catch {
    Write-Host "失败  $($_.Exception.Message)" -ForegroundColor Red
    exit 1
} finally { $whole.Dispose() }
