<#
  swap-textures.ps1 - toggle the game between NORMAL and UPSCALED textures.

  The upscaled textures live inside copies of the Unity container files
  (resources.assets + sharedassets*.assets). Swapping = copying one complete set
  of those containers over the live ones in epic_Data.

    .\swap-textures.ps1 upscaled   # use the AI-upscaled textures
    .\swap-textures.ps1 original   # restore the original (normal) textures
    .\swap-textures.ps1 status     # show which set is currently live

  original_assets/  = pristine 'normal' containers (auto-made by 03_reinject.py)
  upscaled_assets/  = containers with upscaled textures injected
#>
param(
    [Parameter(Position = 0)]
    [ValidateSet('upscaled', 'original', 'status')]
    [string]$Mode = 'status'
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Game = Split-Path $Root -Parent
$Data = Join-Path $Game 'epic_Data'
$Orig = Join-Path $Root 'original_assets'
$Up   = Join-Path $Root 'upscaled_assets'
$Marker = Join-Path $Root '.current_mode'

function Get-LiveMode {
    # Compare a representative live container against both sets by hash.
    $probe = 'resources.assets'
    $live = Join-Path $Data $probe
    if (-not (Test-Path $live)) { return 'unknown' }
    $lh = (Get-FileHash $live -Algorithm MD5).Hash
    $oh = if (Test-Path (Join-Path $Orig $probe)) { (Get-FileHash (Join-Path $Orig $probe) -Algorithm MD5).Hash } else { '' }
    $uh = if (Test-Path (Join-Path $Up   $probe)) { (Get-FileHash (Join-Path $Up   $probe) -Algorithm MD5).Hash } else { '' }
    if ($lh -eq $uh) { return 'upscaled' }
    if ($lh -eq $oh) { return 'original' }
    return 'unknown/custom'
}

if ($Mode -eq 'status') {
    Write-Host "Live texture set: " -NoNewline
    Write-Host (Get-LiveMode) -ForegroundColor Cyan
    if (Test-Path $Marker) { Write-Host ("Last swap: " + (Get-Content $Marker)) }
    Write-Host ("original_assets: " + ((Get-ChildItem $Orig -ErrorAction SilentlyContinue).Count) + " files")
    Write-Host ("upscaled_assets: " + ((Get-ChildItem $Up   -ErrorAction SilentlyContinue).Count) + " files")
    return
}

$Src = if ($Mode -eq 'upscaled') { $Up } else { $Orig }
if (-not (Test-Path $Src)) { throw "Set folder not found: $Src (run 03_reinject.py first)" }
$files = Get-ChildItem $Src -Filter *.assets -File
if ($files.Count -eq 0) { throw "No .assets files in $Src" }

# refuse to swap while the game is running (files would be locked / cache stale)
$proc = Get-Process epic -ErrorAction SilentlyContinue
if ($proc) { throw "epic.exe is running (PID $($proc.Id)). Close the game first, then swap." }

# First run with no pristine backup: capture the game's current containers so
# `original` can restore them later. (The shipped patch omits original_assets/
# to stay small.)
if ($Mode -eq 'upscaled' -and -not (Get-ChildItem $Orig -Filter *.assets -File -ErrorAction SilentlyContinue)) {
    Write-Host "First run: backing up your current containers to original_assets/ ..." -ForegroundColor Yellow
    New-Item -ItemType Directory -Force -Path $Orig | Out-Null
    foreach ($u in (Get-ChildItem $Up -Filter *.assets -File)) {
        $live = Join-Path $Data $u.Name
        if (Test-Path $live) { Copy-Item $live (Join-Path $Orig $u.Name) -Force }
    }
}

$n = 0
foreach ($f in $files) {
    Copy-Item $f.FullName (Join-Path $Data $f.Name) -Force
    $n++
}
"$Mode  ($(Get-Date -Format s))" | Set-Content $Marker
Write-Host "Swapped $n container files -> $Mode textures are now live." -ForegroundColor Green
