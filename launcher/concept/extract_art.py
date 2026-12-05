# FILE: launcher/concept/extract_art.py
# WHAT: Writes the launcher concept's game art (key art, blurred backdrop, UI sprites, fonts) into launcher/concept/assets/ from the user's own game copy.
# ROLE: concept
# TALKS TO: nothing (reads _TextureUpscale/*_png and epic_Data with UnityPy; writes launcher/concept/assets/)
# EDIT HERE: SPRITES (atlas boxes in original-atlas pixels), FONTS, KEY_ART_SIZE
# WHY: assets/ is gitignored (publisher material). A fresh clone runs this once; the concept still renders without it.
# Textures come from the PNG exports in _TextureUpscale (UnityPy's own Texture2D export needs astc_encoder/archspec,
# which is not installed). Fonts come straight from epic_Data with UnityPy.

# ===== 1. SETUP: imports, settings =====
import sys
from pathlib import Path

from PIL import Image, ImageEnhance, ImageFilter
import UnityPy

PROJECT = Path(__file__).resolve().parents[2]
ORIGINAL_PNG = PROJECT / "_TextureUpscale" / "original_png"
UPSCALED_PNG = PROJECT / "_TextureUpscale" / "upscaled_png"
GAME_DATA = PROJECT / "epic_Data"
OUT = Path(__file__).resolve().parent / "assets"

KEY_ART = "sharedassets0__pid19__splash_screen_w_o_logo.png"
KEY_ART_SIZE = (2880, 1440)          # sharp enough for a 2560 px wide window
BACKDROP_SIZE = (960, 480)           # blurred copy for the panel screens; small because it is blurred
BACKDROP_BLUR = 14
BACKDROP_BRIGHTNESS = 0.62

MAIN_MENU = "sharedassets2__pid445__MainMenuAtlas.png"
COMMON = "sharedassets2__pid368__CommonScreenAtlas.png"
# name -> (atlas, x, y, width, height) in pixels of the original (not upscaled) atlas
SPRITES = {
    "play-button": (MAIN_MENU, 4, 395, 378, 113),
    "hero-warrior": (MAIN_MENU, 0, 165, 55, 48),
    "hero-knight": (MAIN_MENU, 56, 165, 68, 48),
    "hero-ranger": (MAIN_MENU, 125, 165, 57, 48),
    "close-button": (COMMON, 66, 55, 58, 59),
}
SPRITE_SCALE = 2                     # written at 2x the original size for high-density screens
FONTS = {"Lithos": "lithos"}         # the game's display face; body text stays on the system font (Myriad ships one weight)


# ===== 2. FUNCTIONS: one per asset kind =====
def open_best(name):
    """Upscaled export when present (sharper), else the original export. Returns (image, scale vs original)."""
    original = Image.open(ORIGINAL_PNG / name)
    upscaled_path = UPSCALED_PNG / name
    if not upscaled_path.exists():
        return original.convert("RGBA"), 1.0
    upscaled = Image.open(upscaled_path).convert("RGBA")
    return upscaled, upscaled.width / original.width


def write_key_art():
    art, _ = open_best(KEY_ART)
    art = art.convert("RGB")
    art.resize(KEY_ART_SIZE, Image.LANCZOS).save(OUT / "key-art.jpg", quality=84, optimize=True, progressive=True)
    small = art.resize(BACKDROP_SIZE, Image.LANCZOS).filter(ImageFilter.GaussianBlur(BACKDROP_BLUR))
    ImageEnhance.Brightness(small).enhance(BACKDROP_BRIGHTNESS).save(OUT / "key-art-blur.jpg", quality=80)
    print("key-art.jpg, key-art-blur.jpg")


def write_sprites():
    atlases = {}
    for name, (atlas, x, y, w, h) in SPRITES.items():
        if atlas not in atlases:
            atlases[atlas] = open_best(atlas)
        image, scale = atlases[atlas]
        box = tuple(round(v * scale) for v in (x, y, x + w, y + h))
        sprite = image.crop(box).resize((w * SPRITE_SCALE, h * SPRITE_SCALE), Image.LANCZOS)
        sprite.save(OUT / f"{name}.png", optimize=True)
        print(f"{name}.png", sprite.size)


def write_fonts():
    for path in sorted(GAME_DATA.glob("*.assets")):
        for obj in UnityPy.load(str(path)).objects:
            if obj.type.name != "Font":
                continue
            font = obj.read()
            if font.m_Name not in FONTS or not font.m_FontData:
                continue
            raw = bytes(font.m_FontData)
            extension = ".otf" if raw[:4] == b"OTTO" else ".ttf"
            (OUT / f"{FONTS[font.m_Name]}{extension}").write_bytes(raw)
            print(f"{FONTS[font.m_Name]}{extension}", len(raw))


# ===== 3. RUN =====
if __name__ == "__main__":
    missing = [p for p in (ORIGINAL_PNG / KEY_ART, GAME_DATA) if not p.exists()]
    if missing:
        sys.exit(f"extract_art: missing {', '.join(map(str, missing))}. Run the texture export first, from the game folder.")
    OUT.mkdir(exist_ok=True)
    write_key_art()
    write_sprites()
    write_fonts()
