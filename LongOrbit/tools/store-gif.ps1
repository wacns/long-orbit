# Turns the opening's frames from a store-shots run into Logs/store/opening.gif (about 540 px wide).
# The frames come from a whole-loop scripted run started with -store-shots (see "Store frames and
# the opening GIF" in LongOrbit/README.md): Logs/store/gif/frame_000.png, frame_001.png, ... at 12
# frames a second. Needs ffmpeg on the PATH; without it the frames are left for the owner.
#
#   .\tools\store-gif.ps1                 Logs/store/gif -> Logs/store/opening.gif
#   .\tools\store-gif.ps1 -Width 480      a narrower GIF
param(
    [int]$Width = 540,
    [int]$Fps = 12
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$store = Join-Path $root 'Logs\store'
$frames = Join-Path $store 'gif'
$gif = Join-Path $store 'opening.gif'

$count = @(Get-ChildItem -Path $frames -Filter 'frame_*.png' -ErrorAction SilentlyContinue).Count
if ($count -eq 0) {
    Write-Host "No frames in $frames. Run the whole-loop scripted run with -store-shots first."
    exit 1
}

$ffmpeg = Get-Command ffmpeg -ErrorAction SilentlyContinue
if ($null -eq $ffmpeg) {
    Write-Host "ffmpeg is not on the PATH, so no GIF was made. The $count frames are left in $frames for the owner"
    Write-Host "(any tool that makes a GIF from a numbered PNG sequence at $Fps frames a second will do)."
    exit 0
}

# Two passes in one filter graph: a palette made from the frames themselves, then the frames drawn with it.
$pattern = Join-Path $frames 'frame_%03d.png'
$filter = "fps=$Fps,scale=${Width}:-1:flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4"
& $ffmpeg.Source -y -loglevel error -framerate $Fps -i $pattern -filter_complex $filter -loop 0 $gif
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $gif)) {
    Write-Host "ffmpeg failed (exit $LASTEXITCODE); the frames are left in $frames"
    exit 1
}
$kb = [math]::Round((Get-Item $gif).Length / 1KB)
Write-Host "Made $gif from $count frames ($kb KB). Copy it to docs/media/opening.gif and uncomment the GIF at the top of both READMEs to show it."
exit 0
