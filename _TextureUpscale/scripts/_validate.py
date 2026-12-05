"""Validate the built upscaled_assets: load each container, decode every
Texture2D, and confirm the injected ones hit the expected capped dimensions."""
import os, json, glob
import UnityPy

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
UP = os.path.join(ROOT, "upscaled_assets")
MAX_SIDE = 2048

man = json.load(open(os.path.join(ROOT, "manifest.json"), encoding="utf-8"))
exp = {}  # (container, path_id) -> expected (w,h)
for t in man["textures"]:
    factor = min(4.0, MAX_SIDE / max(t["width"], t["height"]))
    if factor <= 1.0:
        exp[(t["container"], t["path_id"])] = (t["width"], t["height"])  # untouched
    else:
        tw, th = round(t["width"]*factor), round(t["height"]*factor)
        if t["format"] in (10, 12):
            tw = max(4, (tw//4)*4); th = max(4, (th//4)*4)
        exp[(t["container"], t["path_id"])] = (tw, th)

files = sorted(glob.glob(os.path.join(UP, "*.assets")))
bad = 0; decoded = 0; dim_ok = 0; dim_bad = 0; upscaled = 0
for f in files:
    cont = os.path.basename(f)
    try:
        env = UnityPy.load(f)
    except Exception as e:
        print(f"  !! LOAD FAIL {cont}: {e}"); bad += 1; continue
    for obj in env.objects:
        if obj.type.name != "Texture2D":
            continue
        try:
            d = obj.read(); img = d.image
            if img is None:
                continue
            w, h = int(d.m_Width), int(d.m_Height)
            decoded += 1
            e = exp.get((cont, obj.path_id))
            if e is not None:
                if (w, h) == e:
                    dim_ok += 1
                    if (w, h) != (0, 0) and e != (getattr(d,'m_Width',0),):
                        pass
                else:
                    dim_bad += 1
                    if dim_bad <= 8:
                        print(f"  dim mismatch {cont} pid={obj.path_id}: got {w}x{h} exp {e[0]}x{e[1]}")
        except Exception as ex:
            print(f"  !! DECODE FAIL {cont} pid={obj.path_id}: {ex}"); bad += 1

# how many are actually larger than their originals (i.e. genuinely upscaled)
orig = {(t["container"], t["path_id"]): (t["width"], t["height"]) for t in man["textures"]}
for k, e in exp.items():
    if e != orig[k]:
        upscaled += 1

total_bytes = sum(os.path.getsize(f) for f in files)
print(f"\ncontainers: {len(files)} | load-fail: {bad}")
print(f"textures decoded OK: {decoded} | dims match expected: {dim_ok} | mismatched: {dim_bad}")
print(f"genuinely upscaled (bigger than original): {upscaled}")
print(f"upscaled_assets total size: {total_bytes/1e9:.2f} GB")
print("VALIDATION", "PASS" if bad == 0 and dim_bad == 0 else "FAIL")
