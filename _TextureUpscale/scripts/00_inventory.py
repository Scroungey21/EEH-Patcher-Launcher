#!/usr/bin/env python
"""Inventory every Texture2D across the game's Unity container files.

Reports per-format counts, dimension distribution, and total pixel volume so we
can judge upscaling feasibility (formats UnityPy can re-encode, memory blow-up).
Read-only: opens the original files, writes nothing back.
"""
import os, sys, glob, collections
import UnityPy

GAME = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DATA = os.path.join(GAME, "epic_Data")

# Container files that can hold assets in this Unity 4.6 build: mainData + levelN.
# Texture containers in this Unity 4.6 build: resources.assets + sharedassetsN.assets.
# (level*/mainData hold only scene objects; unity_builtin_extra / 'unity default resources'
#  are Unity's built-ins and are intentionally left untouched.)
containers = [os.path.join(DATA, "resources.assets")]
containers += sorted(glob.glob(os.path.join(DATA, "sharedassets*.assets")),
                     key=lambda p: int("".join(ch for ch in os.path.basename(p) if ch.isdigit()) or -1))

fmt_counts = collections.Counter()
fmt_pixels = collections.Counter()
per_file = collections.Counter()
dims = collections.Counter()
total = 0
sample_by_fmt = {}

for path in containers:
    if not os.path.isfile(path):
        continue
    try:
        env = UnityPy.load(path)
    except Exception as e:
        print(f"  !! failed to load {os.path.basename(path)}: {e}")
        continue
    n = 0
    for obj in env.objects:
        if obj.type.name != "Texture2D":
            continue
        try:
            data = obj.read()
        except Exception as e:
            print(f"  !! read fail {os.path.basename(path)} pid={obj.path_id}: {e}")
            continue
        fmt = getattr(data, "m_TextureFormat", None) or getattr(data, "format", None)
        fmt = str(fmt)
        w = int(getattr(data, "m_Width", 0))
        h = int(getattr(data, "m_Height", 0))
        name = getattr(data, "m_Name", "") or "<unnamed>"
        fmt_counts[fmt] += 1
        fmt_pixels[fmt] += w * h
        per_file[os.path.basename(path)] += 1
        dims[f"{w}x{h}"] += 1
        total += 1
        n += 1
        sample_by_fmt.setdefault(fmt, (os.path.basename(path), name, w, h))
    if n:
        print(f"  {os.path.basename(path):12} -> {n} Texture2D")

print("\n=== TOTAL Texture2D:", total, "===")
print("\n--- by format (count | Mpixels | sample) ---")
for fmt, c in fmt_counts.most_common():
    mp = fmt_pixels[fmt] / 1e6
    sf, sn, sw, sh = sample_by_fmt[fmt]
    print(f"  {fmt:18} count={c:5}  {mp:8.1f} Mpx   e.g. {sn[:28]:28} {sw}x{sh} in {sf}")

print("\n--- top dimensions ---")
for d, c in dims.most_common(15):
    print(f"  {d:12} x{c}")

big = sum(fmt_pixels.values())
print(f"\nTotal source pixels: {big/1e6:.1f} Mpx  |  at 4x upscale: {big*16/1e6:.1f} Mpx output")
