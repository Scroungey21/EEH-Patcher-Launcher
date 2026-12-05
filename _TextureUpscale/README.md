# Elements Epic Heroes — Texture Upscaling Pipeline

AI-upscale the game's textures for higher fidelity on 2K displays, and swap between
**original** and **upscaled** textures with one command. Nothing here touches the
live game until you explicitly run the swap script.

The game is Unity **4.6.3f1** (D3D9, Steam/Windows). Its textures live inside the
Unity container files `epic_Data/resources.assets` and `epic_Data/sharedassets*.assets`
(the `level*` / `mainData` files hold only scene objects). "Swapping textures" means
copying one complete set of those container files over the live ones.

## ⇄ Texture swap — quick reference

Close the game first, then from this `_TextureUpscale/` folder run **one** of:

```powershell
.\swap-textures.ps1 upscaled    # make the AI-upscaled textures live
.\swap-textures.ps1 original    # restore the original (normal) textures
.\swap-textures.ps1 status      # show which set is currently live
```

On **Steam Deck / Linux** (desktop-mode terminal), use the shell version instead:

```bash
./swap-textures.sh upscaled     # make the AI-upscaled textures live
./swap-textures.sh original     # restore the original (normal) textures
./swap-textures.sh status       # show which set is currently live
```

- Run it from the `_TextureUpscale/` directory (it locates `epic_Data` automatically).
  On Windows, if PowerShell blocks the script, prefix it with
  `powershell -ExecutionPolicy Bypass -File .\swap-textures.ps1 upscaled`.
- It **refuses to run while `epic.exe` is open** — close the game, swap, then relaunch.
- Swapping just copies one complete set of container files (`resources.assets` +
  `sharedassets*.assets`) from `original_assets/` or `upscaled_assets/` over the live
  ones in `epic_Data/`. The **first `upscaled` swap** backs up your game's current
  containers into `original_assets/`, so `original` can always fully restore them.
- If Steam re-verifies/updates the game files, just run `swap-textures.ps1 upscaled`
  again to re-apply.

---

## What was done

- **744 Texture2D** extracted from `resources.assets` + `sharedassets0..49.assets`
  (10 zero-size dynamic-font textures have no image data and were skipped). Formats are
  mostly DXT1/DXT5 with some uncompressed (ARGB32/RGBA32/RGB565/…).
- Upscaled with **Real-ESRGAN** (`realesrgan-ncnn-vulkan`, model
  `realesrgan-x4plus-anime`) at 4x on the NVIDIA RTX 5060 Ti via Vulkan.
- Re-injected into copies of the container files, **preserving each texture's original
  Unity format** (so file size / VRAM stay reasonable), scaled up to 4x but capped at a
  2048px longest side.
- **Only the 3D-world textures (DXT1/DXT5) are upscaled — 2D UI is kept native.**
  NGUI addresses all 2D art (GUI atlases, region logos, tutorial images, fonts, UI
  icons, sprite-effects) by **pixel coordinates baked for the original texture size**
  (`UIAtlas.mCoordinates = Pixels`; `UITexture.uvRect` is divided by the *live* texture
  size at draw time). Resizing those textures shifts every UV → garbled 2D. 3D meshes
  sample with normalized UVs, so resizing is transparent. Result: **452 DXT textures
  upscaled**, the other **292 kept byte-identical to the original** (native). Set = ~2.0 GB.
- Verified (`scripts/_validate.py` + dim/byte diff): the 452 DXT textures decode at their
  expected upscaled dimensions, all 282 non-DXT textures are **byte-identical to the
  original**, and the game boots with the set live with **zero texture/asset/serialization
  errors** in the log.

> **Current state: the ORIGINAL (classic) textures are LIVE** — the game's stock look.
> Run `.\swap-textures.ps1 upscaled` to switch to the AI-upscaled set,
> `.\swap-textures.ps1 original` to return to classic, `.\swap-textures.ps1 status` to check.

## Folder layout

```
_TextureUpscale/
  tools/realesrgan/        Real-ESRGAN exe + models (Vulkan, runs on any modern GPU)
  original_png/            744 textures extracted as PNG (source for upscaling)
  upscaled_png/            Real-ESRGAN 4x output (same filenames)
  original_assets/         PRISTINE 'normal' container files (the backup / restore set)
  upscaled_assets/         container files with upscaled textures injected
  manifest.json            png <-> (container, path_id, name, dims, format) mapping
  logs/
  scripts/
    00_inventory.py        (diagnostic) list every Texture2D + formats/dims
    01_extract.py          STEP 1: containers -> original_png/ + manifest.json
    02_upscale.ps1         STEP 2: original_png/ -> upscaled_png/ (Real-ESRGAN)
    03_reinject.py         STEP 3: upscaled_png/ -> upscaled_assets/ (+ pristine backup)
  swap-textures.ps1        toggle the live game between original / upscaled
  README.md                this file
```

## PNG naming schematic

`<container_stem>__pid<path_id>__<name>.png`  e.g. `sharedassets2__pid145__AntiBossPSD.png`

`path_id` is the object's unique id inside its container; re-injection matches on
`(container, path_id)` from `manifest.json`, not on the filename — so the model can
rename nothing and everything still lands in the right slot.

---

## Swap between original and upscaled (the main thing you'll use)

Close the game first, then from `_TextureUpscale/`:

```powershell
.\swap-textures.ps1 upscaled    # AI-upscaled textures go live
.\swap-textures.ps1 original    # restore the original textures
.\swap-textures.ps1 status      # show which set is currently live
```

It refuses to run while `epic.exe` is open (the files would be locked).

---

## Re-running / tuning the pipeline

From `_TextureUpscale/` (PowerShell):

```powershell
python scripts\01_extract.py                       # 1. extract (already done)
.\scripts\02_upscale.ps1                           # 2. upscale (model=anime, gpu 0)
python scripts\03_reinject.py                      # 3. build upscaled_assets/
.\swap-textures.ps1 upscaled                       # 4. go live
```

**Change the model** (step 2): `-Model realesrgan-x4plus` for the general/photo model
(more fine texture detail, less line-art smoothing). `-Gpu 1` uses the AMD iGPU.

**Change the size cap** (step 3): the reinjector scales each texture up to 4x but caps
its longest side at **2048px** by default (tuned for 2K, keeps VRAM sane). For maximum
fidelity at higher memory cost:

```powershell
$env:UPSCALE_MAX_SIDE=4096; python scripts\03_reinject.py
```

Textures already at/above the cap are left untouched; DXT dimensions are snapped to
the multiple-of-4 the codec requires.

## Notes & caveats

- **GPU**: Real-ESRGAN uses Vulkan (device 0 = NVIDIA RTX 5060 Ti here), so it is
  independent of the CUDA/PyTorch toolchain and works on Blackwell GPUs.
- **Reversible**: `original_assets/` is a pristine backup made on the first reinject run
  and is never overwritten, so `swap-textures.ps1 original` always fully restores.
- If Steam re-verifies/updates game files it may replace the live containers — just run
  `swap-textures.ps1 upscaled` again.
- **Complete mip chains (Unity 4.x correctness).** 515 of the 744 textures are
  mip-mapped. Unity 4.6 Texture2D has no `m_MipCount` in its type tree — the D3D9
  runtime derives the level count from the dimensions and reads a full chain **down
  to 1×1**. UnityPy's `set_image` stops at the 4px DXT-block floor, leaving every
  mip-mapped texture short by its last 1–2 levels; the engine then over-reads past
  the buffer → magenta/noise on all mip-mapped 2D and 3D art. `03_reinject.py`
  builds the whole chain itself so the byte layout matches what Unity originally wrote.
- **Alpha is taken from the original, not the upscale.** Real-ESRGAN (ncnn-vulkan)
  zeroes the alpha channel, which destroys transparency on icon atlases, UI, DXT5/
  RGBA art, and the entire image of Alpha8 particle masks. `03_reinject.py` keeps the
  upscaled RGB but restores each texture's true alpha from the pristine original
  (constant-fill if uniform, else Lanczos-resized to the target).
- **Original texture format is preserved exactly.** UnityPy's encoder can only emit
  RGB24/RGBA32/DXT, so it silently downgraded RGB565→RGB24, ARGB32→RGBA32 and
  ARGB4444/RGBA4444→RGBA32 (156 textures — GUI atlases, particles, effects, region
  logos). On the Unity 4.6 D3D9 runtime that format change renders as horizontal
  striped bands or rainbow noise (RGB24 has no native 24-bit D3D format → row-stride
  shear; ARGB32 vs RGBA32 is a byte-order swap). `03_reinject.py` encodes those four
  formats itself, byte-for-byte in Unity's own layout (validated to reproduce the
  original bytes exactly), and never changes `m_TextureFormat`. DXT/RGBA32/RGB24/A8
  already round-trip unchanged through UnityPy.
- **Silent black-frame dropouts (self-healed).** In whole-folder mode Real-ESRGAN
  intermittently writes an all-zero (black) PNG instead of the upscale — a torn-down
  or VRAM-pressured batch left 502/744 textures black once. These are invisible until
  the game renders black surfaces. `02_upscale.ps1` now runs `02b_verify_upscale.py`
  afterward, which compares every output to its source and re-upscales any that came
  out black (one image at a time), so the failure can't survive into a build.
- Anime model can slightly flatten very noisy/photographic textures; switch to
  `realesrgan-x4plus` and re-run steps 2–3 if you prefer.
- **Validate** a built set at any time: `python scripts\_validate.py` (loads every
  container, decodes each texture, checks dimensions).
- **Fix one texture / container**: if the model ever writes a corrupt PNG, delete it from
  `upscaled_png/`, re-run `02_upscale.ps1` (it fills gaps), then rebuild just that
  container: `python scripts\03_reinject.py --container sharedassets4.assets`.
- Re-injection processes one container per subprocess so RAM is freed between the large
  (400–500 MB) writes; a single-process run of the whole set can exhaust memory.
