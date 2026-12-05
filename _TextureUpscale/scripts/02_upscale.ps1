<#
  02_upscale.ps1 - STEP 2: run Real-ESRGAN over every extracted PNG.

  Loads the model ONCE and processes the whole original_png/ folder into
  upscaled_png/ at 4x (alpha channel preserved). Uses the discrete NVIDIA GPU.

    .\scripts\02_upscale.ps1                         # default model + GPU 0
    .\scripts\02_upscale.ps1 -Model realesrgan-x4plus   # general (photo) model
    .\scripts\02_upscale.ps1 -Gpu 1                  # use the AMD iGPU instead

  Models bundled:
    realesrgan-x4plus-anime  (default) - best for hand-painted / illustration art
    realesrgan-x4plus                  - general model, more texture/noise detail
#>
param(
    [string]$Model = 'realesrgan-x4plus-anime',
    [int]$Gpu = 0,
    [int]$Scale = 4
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path $PSScriptRoot -Parent
$Exe  = Join-Path $Root 'tools\realesrgan\realesrgan-ncnn-vulkan.exe'
$In   = Join-Path $Root 'original_png'
$Out  = Join-Path $Root 'upscaled_png'

if (-not (Test-Path $Exe)) { throw "Real-ESRGAN not found: $Exe" }
if (-not (Test-Path $In))  { throw "No input PNGs: $In (run 01_extract.py first)" }
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$count = (Get-ChildItem $In -Filter *.png).Count
Write-Host "Upscaling $count PNGs  model=$Model  scale=${Scale}x  gpu=$Gpu" -ForegroundColor Cyan
$sw = [Diagnostics.Stopwatch]::StartNew()

# whole-folder mode: model loaded once, PNG in/out (alpha preserved), tiling auto.
& $Exe -i $In -o $Out -n $Model -s $Scale -g $Gpu -f png

$sw.Stop()
$done = (Get-ChildItem $Out -Filter *.png -ErrorAction SilentlyContinue).Count
Write-Host ("Batch: {0}/{1} upscaled in {2:n0}s -> upscaled_png/" -f $done, $count, $sw.Elapsed.TotalSeconds) -ForegroundColor Green

# Real-ESRGAN silently drops frames (writes all-black PNGs) under VRAM pressure /
# torn-down batches. Verify every output against its source and re-upscale failures.
Write-Host "Verifying outputs and self-healing any black/failed frames..." -ForegroundColor Cyan
& python (Join-Path $PSScriptRoot '02b_verify_upscale.py') --model $Model --gpu $Gpu --scale $Scale
