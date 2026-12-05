#!/usr/bin/env python
"""STEP 2b - Verify the Real-ESRGAN outputs and self-heal failures.

Real-ESRGAN (ncnn-vulkan) intermittently drops frames in whole-folder mode: on a
torn-down / VRAM-pressured batch it writes an all-zero (black, transparent) PNG
instead of the upscale. Those silent failures are invisible until the game renders
them as black surfaces. This step compares every output against its source and
RE-UPSCALES any that failed, one image at a time (single-image mode is reliable).

A failure = the source RGB has real colour (mean > THRESH) but the upscaled RGB is
~black (mean < THRESH), or the output is missing. Alpha-only masks (Alpha8 etc.)
legitimately have black RGB in BOTH source and output and are left alone.

  python scripts/02b_verify_upscale.py                       # default model
  python scripts/02b_verify_upscale.py --model realesrgan-x4plus --gpu 0
"""
import os, sys, glob, shutil, subprocess, argparse, tempfile
from PIL import Image, ImageStat

Image.MAX_IMAGE_PIXELS = None
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
IN = os.path.join(ROOT, "original_png")
OUT = os.path.join(ROOT, "upscaled_png")
EXE = os.path.join(ROOT, "tools", "realesrgan", "realesrgan-ncnn-vulkan.exe")
THRESH = 6.0  # mean RGB below this = "black"


def rgb_mean(path):
    try:
        return sum(ImageStat.Stat(Image.open(path).convert("RGB")).mean) / 3
    except Exception:
        return None


def failures():
    bad = []
    for op in glob.glob(os.path.join(IN, "*.png")):
        name = os.path.basename(op)
        up = os.path.join(OUT, name)
        om = rgb_mean(op)
        if om is None or om < THRESH:
            continue  # source has no RGB content (alpha-only mask) -> skip
        um = rgb_mean(up) if os.path.isfile(up) else None
        if um is None or um < THRESH:
            bad.append(name)
    return bad


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", default="realesrgan-x4plus-anime")
    ap.add_argument("--gpu", type=int, default=0)
    ap.add_argument("--scale", type=int, default=4)
    ap.add_argument("--passes", type=int, default=3)
    a = ap.parse_args()
    if not os.path.isfile(EXE):
        sys.exit(f"Real-ESRGAN not found: {EXE}")

    for p in range(1, a.passes + 1):
        bad = failures()
        print(f"[verify pass {p}] failed/black outputs: {len(bad)}")
        if not bad:
            print("All upscaled PNGs have real content. OK.")
            return
        with tempfile.TemporaryDirectory() as tin, tempfile.TemporaryDirectory() as tout:
            for n in bad:
                shutil.copy2(os.path.join(IN, n), os.path.join(tin, n))
            subprocess.run([EXE, "-i", tin, "-o", tout, "-n", a.model,
                            "-s", str(a.scale), "-g", str(a.gpu), "-f", "png"],
                           check=False)
            healed = 0
            for n in bad:
                cand = os.path.join(tout, n)
                if os.path.isfile(cand) and (rgb_mean(cand) or 0) >= THRESH:
                    shutil.copy2(cand, os.path.join(OUT, n))
                    healed += 1
            print(f"[verify pass {p}] healed {healed}/{len(bad)}")
            if healed == 0:
                break
    left = failures()
    if left:
        print(f"WARNING: {len(left)} still failing after {a.passes} passes:")
        for n in left[:20]:
            print("  ", n)
        sys.exit(1)
    print("All upscaled PNGs healed. OK.")


if __name__ == "__main__":
    main()
