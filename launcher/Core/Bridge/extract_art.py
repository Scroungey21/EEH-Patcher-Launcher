# FILE: launcher/Core/Bridge/extract_art.py
# WHAT: The UnityPy art bridge (BUILD_PROMPT 4.4, 7.1): reads the key art, the two UI atlases and the Lithos font from the game's epic_Data and writes the launcher's art files into one empty output folder, printing JSON progress lines and one JSON result line.
# ROLE: bridge
# TALKS TO: nothing
# EDIT HERE: TEXTURES and FONT (asset file and object name), SPRITES (atlas boxes in original-atlas pixels), the sizes and JPEG settings in SETUP.
#   The files written (the *_FILE names and the SPRITES stems as .png) must equal ArtRules.ExpectedFiles in launcher/Core/Rules/ArtRules.cs; launcher/Tests/Rules/ArtRulesTests.cs compares them.
#   Run only by launcher/Core/Connections/UnityPyConnection.cs:  python -E -B -X utf8 extract_art.py --game-data <epic_Data> --output <empty folder> [--upscaled <folder>]
#   Never with "python -I": UnityPy lives in the user site-packages. It writes nothing outside --output and refuses an output inside the game folder.
#   UnityPy's own texture export is never used (it imports astc_encoder, which needs archspec); textures are decoded from their raw image data with
#   Pillow (RGB24, RGBA32, ARGB32) or texture2ddecoder (DXT1, DXT5). stdout carries only JSON lines; tracebacks go to stderr.

# ===== 1. SETUP: imports, settings, connections, tools =====
import json
import sys
import traceback
from pathlib import Path
from types import SimpleNamespace

KEY_ART = ("sharedassets0.assets", "splash_screen_w_o_logo")
MAIN_MENU = ("sharedassets2.assets", "MainMenuAtlas")
COMMON_SCREEN = ("sharedassets2.assets", "CommonScreenAtlas")
FONT = ("sharedassets0.assets", "Lithos")

KEY_ART_FILE = "key-art.jpg"
KEY_ART_SIZE = (2880, 1440)          # sharp enough for a 2560 px wide window
BACKDROP_FILE = "key-art-blur.jpg"
BACKDROP_SIZE = (960, 480)           # blurred copy for the panel screens; small because it is blurred
BACKDROP_BLUR = 14
BACKDROP_BRIGHTNESS = 0.62
FONT_FILE = "lithos.ttf"             # the bytes as stored (TrueType in this game); Avalonia reads them whatever the extension
SUMMARY_FILE = "art.json"

# file stem -> (atlas, x, y, width, height) in pixels of the original (not upscaled) atlas
SPRITES = {
    "play-button": (MAIN_MENU, 4, 395, 378, 113),
    "hero-warrior": (MAIN_MENU, 0, 165, 55, 48),
    "hero-knight": (MAIN_MENU, 56, 165, 68, 48),
    "hero-ranger": (MAIN_MENU, 125, 165, 57, 48),
    "close-button": (COMMON_SCREEN, 66, 55, 58, 59),
}
SPRITE_SCALE = 2                     # written at 2x the original size for high-density screens

# Unity TextureFormat -> (Pillow mode, raw mode, bytes per pixel); block formats -> the texture2ddecoder function (BGRA output)
UNCOMPRESSED_FORMATS = {3: ("RGB", "RGB", 3), 4: ("RGBA", "RGBA", 4), 5: ("RGBA", "ARGB", 4)}
BLOCK_FORMATS = {10: "decode_bc1", 12: "decode_bc3"}

FLAGS = {"--game-data": "game_data", "--output": "output", "--upscaled": "upscaled"}
USAGE = "usage: extract_art.py --game-data <epic_Data> --output <empty folder> [--upscaled <folder>]"
STEPS = ("key-art", "sprites", "font")


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
class BridgeFailure(Exception):
    """An expected failure: an error code of launcher/Core/Shapes/ErrorCode.cs and one plain sentence."""

    def __init__(self, code, message):
        super().__init__(message)
        self.code = code
        self.message = message


# ----- the JSON lines on stdout (BUILD_PROMPT 7.1) -----
def emit(line):
    print(json.dumps(line), flush=True)


def emit_progress(done):
    emit({"type": "progress", "step": STEPS[min(done, len(STEPS) - 1)], "done": done, "total": len(STEPS)})


def emit_failure(code, message):
    emit({"type": "result", "ok": False, "error": {"code": code, "message": message}})


# ----- arguments and the output folder (checked before anything is imported or written) -----
def parse_arguments(argv):
    if len(argv) % 2:
        raise BridgeFailure("INVALID_ARGUMENT", USAGE)
    values = {}
    for flag, value in zip(argv[::2], argv[1::2]):
        if flag not in FLAGS or not value.strip():
            raise BridgeFailure("INVALID_ARGUMENT", USAGE)
        values[FLAGS[flag]] = Path(value).resolve()
    if "game_data" not in values or "output" not in values:
        raise BridgeFailure("INVALID_ARGUMENT", USAGE)
    return values


def is_inside(path, folder):
    return path == folder or folder in path.parents


def check_folders(game_data, output):
    if not game_data.is_dir():
        raise BridgeFailure("ART_SOURCE_MISSING", f"There is no game data folder at {game_data}.")
    if is_inside(output, game_data.parent):
        raise BridgeFailure("INVALID_ARGUMENT", "The art output folder must be outside the game folder.")
    if output.exists() and (not output.is_dir() or any(output.iterdir())):
        raise BridgeFailure("INVALID_ARGUMENT", f"The art output folder {output} is not an empty folder.")


# ----- the Python modules (each guarded, so a missing one gets its own error code) -----
def import_modules():
    try:
        from PIL import Image, ImageEnhance, ImageFilter
    except ImportError:
        raise BridgeFailure("PYTHON_MODULE_MISSING", "Pillow is not installed for this Python.") from None
    try:
        import UnityPy
    except Exception as problem:
        raise BridgeFailure("UNITYPY_MISSING", f"UnityPy cannot be imported by this Python ({type(problem).__name__}: {problem}).") from None
    return SimpleNamespace(image=Image, enhance=ImageEnhance, filter=ImageFilter, unitypy=UnityPy)


def block_decoder():
    try:
        import texture2ddecoder
    except ImportError:
        raise BridgeFailure("PYTHON_MODULE_MISSING", "texture2ddecoder is not installed for this Python; it decodes the compressed game textures.") from None
    return texture2ddecoder


# ----- finding objects in the asset files -----
def load_assets(job, file_name):
    if file_name not in job.assets:
        path = job.game_data / file_name
        if not path.is_file():
            raise BridgeFailure("ART_SOURCE_MISSING", f"The game data folder has no {file_name}.")
        job.assets[file_name] = job.modules.unitypy.load(str(path))
    return job.assets[file_name]


def name_of(obj):
    try:
        return obj.peek_name() if hasattr(obj, "peek_name") else obj.read().m_Name
    except Exception:
        return None


def find_object(environment, type_name, object_name):
    for obj in environment.objects:
        if obj.type.name == type_name and name_of(obj) == object_name:
            return obj
    return None


# ----- textures: the upscaled PNG export when present, else decoded from the raw image data -----
def decode_texture(job, texture):
    width, height, kind = texture.m_Width, texture.m_Height, int(texture.m_TextureFormat)
    raw = bytes(texture.image_data)
    image_module = job.modules.image
    if kind in UNCOMPRESSED_FORMATS:
        mode, raw_mode, size = UNCOMPRESSED_FORMATS[kind]
        image = image_module.frombytes(mode, (width, height), raw[: width * height * size], "raw", raw_mode)
    elif kind in BLOCK_FORMATS:
        pixels = getattr(block_decoder(), BLOCK_FORMATS[kind])(raw, width, height)
        image = image_module.frombytes("RGBA", (width, height), pixels, "raw", "BGRA")
    else:
        raise BridgeFailure("ART_FORMAT_UNSUPPORTED", f"The texture {texture.m_Name} uses Unity texture format {kind}, which the art script does not decode.")
    return image.transpose(image_module.Transpose.FLIP_TOP_BOTTOM).convert("RGBA")


def upscaled_export(job, file_name, obj, name):
    if job.upscaled is None:
        return None
    path = job.upscaled / f"{Path(file_name).stem}__pid{obj.path_id}__{name}.png"
    return path if path.is_file() else None


def open_texture(job, source):
    """(RGBA image, scale against the original texture, whether the upscaled export was used) for one (asset file, texture name)."""
    if source in job.textures:
        return job.textures[source]
    file_name, name = source
    obj = find_object(load_assets(job, file_name), "Texture2D", name)
    if obj is None:
        raise BridgeFailure("ART_SOURCE_MISSING", f"{file_name} has no texture named {name}.")
    texture = obj.read()
    export = upscaled_export(job, file_name, obj, name)
    if export is None:
        job.textures[source] = (decode_texture(job, texture), 1.0, False)
    else:
        image = job.modules.image.open(export).convert("RGBA")
        job.textures[source] = (image, image.width / texture.m_Width, True)
    return job.textures[source]


# ----- the files written into the output folder -----
def write_key_art(job):
    """key-art.jpg and its blurred, dimmed copy; returns "upscaled" or "original" (which texture the key art came from)."""
    image_module = job.modules.image
    art, _, from_upscaled = open_texture(job, KEY_ART)
    art = art.convert("RGB")
    lanczos = image_module.Resampling.LANCZOS
    art.resize(KEY_ART_SIZE, lanczos).save(job.output / KEY_ART_FILE, quality=84, optimize=True, progressive=True)
    small = art.resize(BACKDROP_SIZE, lanczos).filter(job.modules.filter.GaussianBlur(BACKDROP_BLUR))
    job.modules.enhance.Brightness(small).enhance(BACKDROP_BRIGHTNESS).save(job.output / BACKDROP_FILE, quality=80)
    job.files += [KEY_ART_FILE, BACKDROP_FILE]
    return "upscaled" if from_upscaled else "original"


def write_sprites(job):
    lanczos = job.modules.image.Resampling.LANCZOS
    for name, (atlas, x, y, width, height) in SPRITES.items():
        image, scale, _ = open_texture(job, atlas)
        box = tuple(round(value * scale) for value in (x, y, x + width, y + height))
        sprite = image.crop(box).resize((width * SPRITE_SCALE, height * SPRITE_SCALE), lanczos)
        sprite.save(job.output / f"{name}.png", optimize=True)
        job.files.append(f"{name}.png")


def font_bytes(job):
    file_name, name = FONT
    candidates = [file_name] + sorted(path.name for path in job.game_data.glob("*.assets") if path.name != file_name)
    for candidate in candidates:
        obj = find_object(load_assets(job, candidate), "Font", name)
        data = bytes(obj.read().m_FontData or b"") if obj is not None else b""
        if data:
            return data
    raise BridgeFailure("ART_SOURCE_MISSING", f"The game data folder has no {name} font.")


def write_font(job):
    (job.output / FONT_FILE).write_bytes(font_bytes(job))
    job.files.append(FONT_FILE)


def write_summary(job, source):
    job.files.append(SUMMARY_FILE)
    summary = {"source": source, "gameData": str(job.game_data), "files": job.files, "unitypy": job.modules.unitypy.__version__}
    (job.output / SUMMARY_FILE).write_text(json.dumps(summary, indent=2), encoding="utf-8")


def run(arguments):
    """Checks, imports, then writes every file; returns the result data {"source", "files"}."""
    check_folders(arguments["game_data"], arguments["output"])
    upscaled = arguments.get("upscaled")
    job = SimpleNamespace(
        game_data=arguments["game_data"], output=arguments["output"], modules=import_modules(),
        upscaled=upscaled if upscaled is not None and upscaled.is_dir() else None, assets={}, textures={}, files=[])
    job.output.mkdir(parents=True, exist_ok=True)
    emit_progress(0)
    source = write_key_art(job)
    emit_progress(1)
    write_sprites(job)
    emit_progress(2)
    write_font(job)
    emit_progress(3)
    write_summary(job, source)
    return {"source": source, "files": job.files}


def main(argv):
    """Exit code 0 with an ok result line, 1 with an error result line; nothing else is printed on stdout."""
    try:
        data = run(parse_arguments(argv))
    except BridgeFailure as failure:
        emit_failure(failure.code, failure.message)
        return 1
    except Exception as problem:
        traceback.print_exc(file=sys.stderr)
        emit_failure("ART_EXTRACTION_FAILED", f"The art script failed: {type(problem).__name__}: {problem}")
        return 1
    emit({"type": "result", "ok": True, "data": data})
    return 0


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
