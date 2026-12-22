# Recreate the project icons from the vector paths, then verify the Win32 resources.
$ErrorActionPreference = 'Stop'
$icons = $PSScriptRoot
$build = Join-Path (Split-Path -Parent (Split-Path -Parent $icons)) 'test-out\icons'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
[void][System.IO.Directory]::CreateDirectory($build)
$renderer = Join-Path $build 'MakeIcons.exe'
& $compiler /nologo /platform:x64 /optimize+ /codepage:65001 /r:System.Drawing.dll "/out:$renderer" (Join-Path $icons 'MakeIcons.cs')
if ($LASTEXITCODE) { throw 'Unable to build MakeIcons.' }
& $renderer render $icons
if ($LASTEXITCODE) { throw 'Unable to render icons.' }
$fixture = Join-Path $build 'Fixture.cs'
[System.IO.File]::WriteAllText($fixture,'static class Fixture { static void Main(){} }')
foreach ($key in 'install','update','settings','remove','player') {
    $icon = Join-Path $icons "$key.ico"
    $sample = Join-Path $build "test-$key.exe"
    & $compiler /nologo /target:winexe /platform:x64 "/win32icon:$icon" "/out:$sample" $fixture
    if ($LASTEXITCODE) { throw "Unable to compile $key fixture." }
}
& $renderer verify $build
if ($LASTEXITCODE) { throw 'Win32 extraction failed.' }
