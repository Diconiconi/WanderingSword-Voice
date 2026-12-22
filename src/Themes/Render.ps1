# Run manually when the artwork changes. The packaged Windows UI only needs the PNGs.
param(
    [string] $Design = (Join-Path $PSScriptRoot 'art'),
    [string] $Edge = (Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$scratch = Join-Path $root ('render-' + [Guid]::NewGuid().ToString('N'))
$profile = Join-Path $scratch 'profile'
$css = Get-Content -LiteralPath (Join-Path $Design 'style.css') -Raw -Encoding utf8
$themes = [ordered]@{A='松壑'; B='月渡'; D='燕影'}
$grain = '<svg xmlns="http://www.w3.org/2000/svg" width="170" height="170"><filter id="n"><feTurbulence type="fractalNoise" baseFrequency=".8" numOctaves="3" stitchTiles="stitch"/><feColorMatrix type="saturate" values="0"/></filter><rect width="100%" height="100%" filter="url(#n)" opacity=".72"/></svg>'
$grainUrl = 'data:image/svg+xml;base64,' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($grain))
if (!(Test-Path -LiteralPath $Edge -PathType Leaf)) { throw "Edge not found at $Edge" }
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    foreach ($key in $themes.Keys) {
        $svg = Join-Path $Design ($themes[$key] + '.svg')
        $artUrl = 'data:image/svg+xml;base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($svg))
        $class = $key.ToLowerInvariant()
        $page = Join-Path $scratch "$key.html"
        $png = Join-Path $scratch "$key.png"
        $body = @"
<!doctype html><meta charset="utf-8"><style>
$css
.app .art{background-image:url("$artUrl")}
.app .grain{background-image:url("$grainUrl")}
.a::after{content:"";position:absolute;inset:0;box-shadow:inset 0 0 45px #8c704317}
</style><div class="app $class"><div class="art"></div><div class="grain"></div></div>
"@
        [IO.File]::WriteAllText($page, $body, [Text.UTF8Encoding]::new($false))
        $arguments = @(
            '--headless=new','--no-first-run','--no-default-browser-check','--disable-extensions',
            '--disable-background-networking','--disable-sync','--disable-gpu','--hide-scrollbars',
            '--force-device-scale-factor=2','--window-size=720,416','--virtual-time-budget=1800',
            ('--user-data-dir="' + $profile + '"'), ('--screenshot="' + $png + '"'), [Uri]::new($page).AbsoluteUri
        )
        Start-Process -FilePath $Edge -ArgumentList $arguments -WindowStyle Hidden -Wait
        $image = [Drawing.Bitmap]::FromFile($png)
        try {
            if ($image.Width -ne 1440 -or $image.Height -ne 832) {
                throw "$key has unexpected dimensions $($image.Width) x $($image.Height)"
            }
            # Check a distinguishing landmark so a missing SVG plus paper texture cannot pass.
            $valid = switch ($key) {
                'A' { $image.GetPixel(280,721).R -lt 180 -and $image.GetPixel(1300,520).R -gt 215 }
                'B' { $image.GetPixel(1122,242).R -gt 200 -and $image.GetPixel(100,120).R -lt 40 }
                'D' { $image.GetPixel(100,120).R -gt 140 -and $image.GetPixel(100,120).G -lt 100 }
            }
            if (!$valid) {
                throw "$key missing expected artwork, check the SVG and template"
            }
        } finally { $image.Dispose() }
    }
    foreach ($key in $themes.Keys) {
        $out = Join-Path $root "$key.png"
        [IO.File]::Copy((Join-Path $scratch "$key.png"), $out, $true)
        Get-Item -LiteralPath $out | Select-Object Name, Length
    }
} finally {
    $tmp = Get-Item -LiteralPath $scratch
    if ($tmp.FullName -eq $scratch -and $tmp.Parent.FullName -eq $root -and
        $tmp.Name -match '^render-[0-9a-f]{32}$' -and !($tmp.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $tmp.FullName -Recurse -Force
    }
}
