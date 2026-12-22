# Build hidden WinForms fixtures only. THEME_TEST redirects theme.txt next to the test binary.
$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $work=Join-Path $PWD "test-out\themes-014"
    [void][System.IO.Directory]::CreateDirectory($work)
    $common=@('/nologo','/codepage:65001','/platform:x64','/define:THEME_TEST',
        '/win32manifest:src\Desktop.manifest','/win32icon:src\Icons\settings.ico',
        '/resource:src\Fonts\Sans.ttf,Font.Sans','/resource:src\Fonts\Serif.ttf,Font.Serif',
        '/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
        '/resource:src\Themes\A.png,Theme.A','/resource:src\Themes\B.png,Theme.B','/resource:src\Themes\D.png,Theme.D',
        'src\Theme.cs','src\Preferences.cs')
    $panel=Join-Path $work 'testPanel.exe'
    & $compiler "/out:$panel" @common src\Panel.cs tests\test_panel.cs
    if ($LASTEXITCODE) {throw 'Panel build failed'}
    & $panel $work
    if ($LASTEXITCODE) {throw 'Panel tests failed'}
    foreach ($profile in 'native','fallback') {
        $dir=Join-Path $work $profile
        [void][System.IO.Directory]::CreateDirectory($dir)
        $paint=Join-Path $dir 'Repaint.exe'
        $flags=@()
        if($profile -eq 'fallback'){$flags+='/define:FORCE_PRIVATE_FONTS'}
        & $compiler "/out:$paint" @common @flags src\Panel.cs src\SetupUI.cs src\SteamLocator.cs tests\test_repaint.cs
        if($LASTEXITCODE){throw 'Repaint fixture build failed'}
        & $paint
        if($LASTEXITCODE){throw "$profile repaint failed"}
    }
    foreach ($fixture in 'test_setup_ui','test_setup_themes') {
        $exe=Join-Path $work ($fixture+'.exe')
        & $compiler "/out:$exe" @common src\SetupUI.cs src\SteamLocator.cs "tests\$fixture.cs"
        if ($LASTEXITCODE) {throw "$fixture build failed"}
        if ($fixture -eq 'test_setup_themes') {
            & $exe
            if ($LASTEXITCODE) {throw "$fixture tests failed"}
        } else {
            foreach ($key in 'A','B','D') {
                [System.IO.File]::WriteAllText((Join-Path $work 'fixture-theme.txt'),$key)
                & $exe
                if ($LASTEXITCODE) {throw "$fixture tests failed for $key"}
                foreach($image in 'setup','setup-150','updating','complete','mock-error') {
                    Copy-Item -LiteralPath (Join-Path $work "$image.png") -Destination (Join-Path $work "$key-$image.png")
                }
            }
        }
    }
} finally {
    Pop-Location
}
