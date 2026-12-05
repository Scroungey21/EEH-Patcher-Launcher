#!/usr/bin/env python
"""STEP 1 - Extract every in-game Texture2D to a PNG + build manifest.json.

Source containers: epic_Data/resources.assets + epic_Data/sharedassets*.assets
(the level*/mainData files hold only scene objects; Unity's built-in resource
files are intentionally skipped). Read-only w.r.t. the game: only writes PNGs
into _TextureUpscale/original_png/ and the manifest.

PNG naming (unique + reversible):  <container_stem>__pid<path_id>__<name>.png
  e.g.  sharedassets2__pid145__AntiBossPSD.png
Reinjection keys off (container, path_id) from the manifest, NOT the filename,
so a renamed PNG still lands in the right slot as long as the manifest matches.
"""
import os, re, glob, json, sys, datetime, traceback
import UnityPy

GAME = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DATA = os.path.join(GAME, "epic_Data")
ROOT = os.path.join(GAME, "_TextureUpscale")
OUT  = os.path.join(ROOT, "original_png")
MANIFEST = os.path.join(ROOT, "manifest.json")

def fmt_int(d):
    f = getattr(d, "m_TextureFormat", None)
    try: return int(f)
    except Exception:
        try: return int(getattr(f, "value", -1))
        except Exception: return -1

def sanitize(name):
    s = re.sub(r"[^A-Za-z0-9._-]", "_", name or "unnamed")
    return s[:60] or "unnamed"

def containers():
    lst = [os.path.join(DATA, "resources.assets")]
    lst += sorted(glob.glob(os.path.join(DATA, "sharedassets*.assets")),
                  key=lambda p: int("".join(c for c in os.path.basename(p) if c.isdigit()) or -1))
    return [p for p in lst if os.path.isfile(p)]

def main():
    os.makedirs(OUT, exist_ok=True)
    for old in glob.glob(os.path.join(OUT, "*.png")):
        os.remove(old)
    entries, skipped, seen_names = [], 0, {}
    for path in containers():
        cont = os.path.basename(path)
        stem = cont.replace(".assets", "")
        env = UnityPy.load(path)
        n = 0
        for obj in env.objects:
            if obj.type.name != "Texture2D":
                continue
            try:
                d = obj.read()
                w, h = int(d.m_Width), int(d.m_Height)
                if w <= 0 or h <= 0:
                    skipped += 1; continue
                img = d.image
                if img is None:
                    skipped += 1; continue
                img = img.convert("RGBA")
            except Exception:
                skipped += 1
                print(f"  !! decode skip {cont} pid={obj.path_id}")
                continue
            name = getattr(d, "m_Name", "") or "unnamed"
            png = f"{stem}__pid{obj.path_id}__{sanitize(name)}.png"
            img.save(os.path.join(OUT, png))
            entries.append({
                "png": png, "container": cont, "path_id": int(obj.path_id),
                "name": name, "width": w, "height": h, "format": fmt_int(d),
                "mip_count": int(getattr(d, "m_MipCount", getattr(d, "m_MipMap", 0)) or 0),
                "has_alpha": img.getextrema()[3][0] < 255,
            })
            n += 1
        print(f"  {cont:22} extracted {n}")
    manifest = {
        "generated": datetime.datetime.now().isoformat(timespec="seconds"),
        "game_data": "epic_Data",
        "count": len(entries),
        "textures": entries,
    }
    with open(MANIFEST, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=1)
    print(f"\nExtracted {len(entries)} textures -> {OUT}")
    print(f"Skipped (0x0 / undecodable): {skipped}")
    print(f"Manifest: {MANIFEST}")

if __name__ == "__main__":
    main()
