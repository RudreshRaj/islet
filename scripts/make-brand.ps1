# Renders the brand images from assets/brand (SVG and HTML sources) with headless Chrome,
# and packs the app icon (src/Islet.App/Assets/app.ico, PNG entries 16-256 px).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path $PSScriptRoot
$brand = Join-Path $root 'assets\brand'
$chrome = @(
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $chrome) { throw 'Needs Chrome or Edge for headless rendering.' }
$work = Join-Path ([IO.Path]::GetTempPath()) "islet-brand-$PID"
New-Item -ItemType Directory -Force $work | Out-Null

function Render([string]$Page, [string]$Out, [int]$Width, [int]$Height) {
    $url = ([Uri](Join-Path $brand $Page)).AbsoluteUri -replace '%23', '#'
    Remove-Item $Out -ErrorAction SilentlyContinue
    Start-Process $chrome -Wait -WindowStyle Hidden -ArgumentList @(
        '--headless=new', '--disable-gpu', '--hide-scrollbars', '--default-background-color=00000000',
        "--user-data-dir=`"$work\profile`"", "--window-size=$Width,$Height", "--screenshot=`"$Out`"", $url)
    if (-not (Test-Path $Out)) { throw "Rendering $Page failed" }
    Write-Output "Wrote $Out"
}

Set-Content (Join-Path $brand 'source\mark.html') -Encoding utf8 -Value @'
<!doctype html><html><body style="margin:0;background:transparent"><img src="../islet-mark.svg" style="display:block;width:100vw;height:100vh"></body></html>
'@
Render 'source\mark.html' (Join-Path $brand 'islet-mark.png') 512 512
Render 'source\logo.html' (Join-Path $brand 'islet-logo-dark.png') 760 216
Render 'source\logo.html#light' (Join-Path $brand 'islet-logo-light.png') 760 216
Render 'source\banner.html' (Join-Path $brand 'islet-banner.png') 1280 640
Render 'source\banner.html' (Join-Path $brand 'islet-linkedin.png') 1200 627
Remove-Item (Join-Path $brand 'source\mark.html')

$master = [System.Drawing.Image]::FromFile((Join-Path $brand 'islet-mark.png'))
$sizes = 16, 20, 24, 32, 48, 64, 128, 256
$images = foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($master, 0, 0, $size, $size)
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    , $ms.ToArray()
}
$master.Dispose()

$ico = Join-Path $root 'src\Islet.App\Assets\app.ico'
$w = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($ico))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Dispose()
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
Write-Output "Wrote $ico"
