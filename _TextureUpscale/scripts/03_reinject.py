#!/usr/bin/env python
"""STEP 3 - Rebuild the texture containers with upscaled images.

Flow (never mutates the live game files):
  1. Ensure a PRISTINE backup of every texture container exists in
     original_assets/  (copied from epic_Data on first run; guarded so it can
     never be overwritten by an already-swapped set).
  2. For each container, load the PRISTINE copy, replace each Texture2D that has
     a matching upscaled PNG (resized to the 2K-oriented target, original format
     preserved), and write the result to upscaled_assets/<container>.

Serializing a big container costs a lot of RAM, so process ONE container per
process (the run-all driver, and 04_run_all.ps1, invoke this once per container
with --container so memory is released between them):

  python 03_reinject.py --list                 # list texture containers
  python 03_reinject.py --container resources.assets
  python 03_reinject.py                         # all in one process (RAM-heavy)

Target sizing: each texture scales up to 4x, capped so its longest side never
exceeds MAX_SIDE (default 2048, tuned for 2K; env UPSCALE_MAX_SIDE=4096 for max
fidelity). Textures already >= the cap are untouched; DXT dims snap to mult-of-4.
"""
import os, glob, json, shutil, collections, argparse, traceback
from PIL import Image
import numpy as np
import UnityPy

GAME = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DATA = os.path.join(GAME, "epic_Data")
ROOT = os.path.join(GAME, "_TextureUpscale")
UPPNG = os.path.join(ROOT, "upscaled_png")
ORIG_ASSETS = os.path.join(ROOT, "original_assets")
UP_ASSETS = os.path.join(ROOT, "upscaled_assets")
MANIFEST = os.path.join(ROOT, "manifest.json")

MAX_SIDE = int(os.environ.get("UPSCALE_MAX_SIDE", "2048"))
BLOCK_FORMATS = {10, 12}  # DXT1, DXT5 -> dims must be multiples of 4
# Only DXT (3D-world) textures are safe to resize: meshes sample them with normalized
# UVs, so changing dimensions is transparent. 2D UI/GUI/atlases/logos/fonts/effects are
# uncompressed and addressed by NGUI in PIXELS baked for the ORIGINAL size (UIAtlas
# mCoordinates=Pixels, UITexture.uvRect -> ConvertToTexCoords(rect, liveW, liveH)); any
# resize makes every UV wrong -> garbled 2D. So those are kept at native resolution.
UPSCALE_FORMATS = {10, 12}  # DXT1, DXT5

def texture_containers():
    lst = [os.path.join(DATA, "resources.assets")]
    lst += sorted(glob.glob(os.path.join(DATA, "sharedassets*.assets")),
                  key=lambda p: int("".join(c for c in os.path.basename(p) if c.isdigit()) or -1))
    return [p for p in lst if os.path.isfile(p)]

def ensure_pristine_backup():
    os.makedirs(ORIG_ASSETS, exist_ok=True)
    made = 0
    for src in texture_containers():
        dst = os.path.join(ORIG_ASSETS, os.path.basename(src))
        if not os.path.exists(dst):
            shutil.copy2(src, dst); made += 1
    if made:
        print(f"[backup] original_assets/ +{made} pristine container(s) "
              f"({len(os.listdir(ORIG_ASSETS))} total). This is the 'normal' set.")

def target_dims(w, h, fmt):
    factor = min(4.0, MAX_SIDE / max(w, h))
    if factor <= 1.0:
        return None
    tw, th = round(w * factor), round(h * factor)
    if fmt in BLOCK_FORMATS:
        tw = max(4, (tw // 4) * 4)
        th = max(4, (th // 4) * 4)
    return tw, th

def build_plan():
    man = json.load(open(MANIFEST, encoding="utf-8"))
    plan = collections.defaultdict(dict)
    for t in man["textures"]:
        if t["format"] not in UPSCALE_FORMATS:
            continue  # keep 2D/UI textures native (pixel-addressed -> break on resize)
        up = os.path.join(UPPNG, t["png"])
        if not os.path.isfile(up):
            continue
        tgt = target_dims(t["width"], t["height"], t["format"])
        if tgt is None:
            continue
        plan[t["container"]][t["path_id"]] = (tgt[0], tgt[1], up)
    return plan

# Formats UnityPy's encoder CANNOT emit (it silently downgrades them): it turns
# RGB565->RGB24, ARGB32->RGBA32, ARGB4444/RGBA4444->RGBA32. That format change is
# fatal on the Unity 4.6 D3D9 runtime: RGB565 is a native 16-bit D3D format while
# RGB24 has none (24bpp -> row-stride shear = striped garbage), and ARGB32 vs
# RGBA32 is a byte-order swap the shaders read wrong. So GUI/particle/effect/logo
# textures rendered as stripes/noise. We encode these four ourselves, byte-for-byte
# in Unity's own layout (validated to reproduce the original bytes exactly), and
# NEVER change m_TextureFormat.
_NATIVE = {2, 5, 7, 13}  # ARGB4444, ARGB32, RGB565, RGBA4444

def _encode_native(img, fmt):
    """Encode a PIL image into Unity's exact byte layout for `fmt` (bottom-up rows,
    matching Texture2DConverter's decoder inverse)."""
    a = np.asarray(img.convert("RGBA"), dtype=np.uint8)[::-1]  # Unity stores rows bottom-to-top
    R = a[..., 0].astype(np.uint16); G = a[..., 1].astype(np.uint16)
    B = a[..., 2].astype(np.uint16); A = a[..., 3].astype(np.uint16)
    if fmt == 5:    # ARGB32  -> bytes A,R,G,B
        return a[..., [3, 0, 1, 2]].tobytes()
    if fmt == 7:    # RGB565  -> R5 G6 B5, little-endian u16
        return (((R >> 3) << 11) | ((G >> 2) << 5) | (B >> 3)).astype("<u2").tobytes()
    if fmt == 2:    # ARGB4444 -> A4 R4 G4 B4
        return (((A >> 4) << 12) | ((R >> 4) << 8) | ((G >> 4) << 4) | (B >> 4)).astype("<u2").tobytes()
    if fmt == 13:   # RGBA4444 -> R4 G4 B4 A4
        return (((R >> 4) << 12) | ((G >> 4) << 8) | ((B >> 4) << 4) | (A >> 4)).astype("<u2").tobytes()
    raise ValueError(f"not a native-encoded format: {fmt}")

def _encode(img, target, platform, blob):
    """Return `img` encoded in the ORIGINAL texture format `target`, never downgraded."""
    if int(target) in _NATIVE:
        return _encode_native(img, int(target))
    from UnityPy.export import Texture2DConverter
    return Texture2DConverter.image_to_texture2d(img, target, platform, blob)[0]

def _inject_full_chain(d, img, mipped):
    """Replace a Texture2D's pixels, PRESERVING the original texture format and
    building a COMPLETE mip chain down to 1x1 when the source was mip-mapped.

    Two Unity 4.x correctness rules the naive path breaks:
    (1) Texture2D carries no m_MipCount in its type tree: the D3D9 runtime derives
        the level count from the dimensions and expects a full chain down to 1x1.
        UnityPy's set_image stops at the 4px DXT-block floor, leaving mip-mapped
        textures short by their last 1-2 levels -> over-read -> magenta/noise.
    (2) UnityPy's encoder downgrades RGB565/ARGB32/ARGB4444/RGBA4444; the changed
        format renders as stripes/noise on D3D9 (see `_encode`). We keep the format."""
    target = d.m_TextureFormat
    platform = d.object_reader.platform if d.object_reader is not None else 0
    blob = d.m_PlatformBlob
    data = _encode(img, target, platform, blob)
    if mipped:
        w, h = img.width, img.height
        while w > 1 or h > 1:
            w = max(1, w // 2)
            h = max(1, h // 2)
            lvl = img.resize((w, h), Image.LANCZOS)
            data += _encode(lvl, target, platform, blob)
    d.m_Width = img.width
    d.m_Height = img.height
    if getattr(d, "m_MipMap", None) is not None:
        d.m_MipMap = bool(mipped)
    if getattr(d, "m_MipCount", None) is not None:
        import math
        d.m_MipCount = (int(math.floor(math.log2(max(img.width, img.height)))) + 1) if mipped else 1
    d.image_data = data
    d.m_CompleteImageSize = len(data)
    d.m_TextureFormat = target  # preserve original format (never downgrade)
    if getattr(d, "m_StreamData", None) is not None:
        d.m_StreamData.path = ""
        d.m_StreamData.offset = 0
        d.m_StreamData.size = 0

def process_container(cont, plan):
    base = os.path.join(ORIG_ASSETS, cont)
    out = os.path.join(UP_ASSETS, cont)
    jobs = plan.get(cont, {})
    if not jobs:
        shutil.copy2(base, out)  # unchanged -> keep the swappable set complete
        print(f"  {cont:22} copy (no upscales)")
        return 0
    env = UnityPy.load(base)
    n = 0
    for obj in env.objects:
        if obj.type.name != "Texture2D" or obj.path_id not in jobs:
            continue
        tw, th, uppath = jobs[obj.path_id]
        try:
            img = Image.open(uppath).convert("RGBA")
            if img.size != (tw, th):
                img = img.resize((tw, th), Image.LANCZOS)
            d = obj.read()
            # Real-ESRGAN (ncnn-vulkan) ZEROES the alpha channel, destroying
            # transparency on every texture whose alpha carries data (icon atlases,
            # UI, DXT5/RGBA art, and the whole image for Alpha8 particle masks).
            # The upscaled PNG's RGB is good, but its alpha is garbage -> take the
            # true alpha from the pristine ORIGINAL texture instead (constant-fill
            # if uniform, else Lanczos-resized to the target) and keep the ESRGAN RGB.
            try:
                oa = d.image.split()[3]
                lo, hi = oa.getextrema()
                na = Image.new("L", (tw, th), lo) if lo == hi else oa.resize((tw, th), Image.LANCZOS)
                r, g, b, _ = img.split()
                img = Image.merge("RGBA", (r, g, b, na))
            except Exception:
                pass  # 0x0 / dataless textures are never in jobs; ignore defensively
            mipped = bool(getattr(d, "m_MipMap", False))
            _inject_full_chain(d, img, mipped)
            d.save()
            n += 1
        except Exception:
            print(f"  !! inject fail {cont} pid={obj.path_id}")
            traceback.print_exc()
    with open(out, "wb") as f:
        f.write(env.file.save())
    print(f"  {cont:22} injected {n}/{len(jobs)}")
    return n

def main():
    import subprocess, sys
    ap = argparse.ArgumentParser()
    ap.add_argument("--container", help="process only this container file")
    ap.add_argument("--list", action="store_true", help="list texture containers and exit")
    args = ap.parse_args()

    names = [os.path.basename(p) for p in texture_containers()]
    if args.list:
        print("\n".join(names)); return

    ensure_pristine_backup()
    os.makedirs(UP_ASSETS, exist_ok=True)

    if args.container:
        # actual work for ONE container, in this process (memory freed on exit)
        plan = build_plan()
        total = process_container(args.container, plan)
        print(f"[done] {args.container}: injected {total} (cap {MAX_SIDE}px)")
        return

    # default: drive one SUBPROCESS per container so RAM is released between the
    # big (400-500 MB) serializations instead of accumulating in one process.
    grand = 0
    for cont in names:
        r = subprocess.run([sys.executable, os.path.abspath(__file__), "--container", cont],
                           capture_output=True, text=True)
        out = "\n".join(l for l in r.stdout.splitlines()
                        if l.strip() and "RequestsDependency" not in l and "warnings.warn" not in l)
        if out:
            print(out)
        if r.returncode != 0:
            print(f"  !! {cont} subprocess exited {r.returncode}")
            if r.stderr:
                print(r.stderr.strip()[-500:])
        else:
            for l in r.stdout.splitlines():
                if l.strip().startswith("[done]"):
                    try: grand += int(l.split("injected")[1].split("(")[0])
                    except Exception: pass
    built = len(os.listdir(UP_ASSETS))
    print(f"\n[ALL] injected ~{grand} textures across {built}/{len(names)} containers (cap {MAX_SIDE}px)")
if __name__ == "__main__":
    main()
