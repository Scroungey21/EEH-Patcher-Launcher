# Elements: Epic Heroes — Offline Patch + Texture Upscale

Everything needed to make a **fresh Steam copy** of *Elements: Epic Heroes* play
**offline** (its Photon/Steam servers are permanently shut down) and, optionally,
run with **AI-upscaled textures** — without copying the whole development folder.

This archive contains two folders:

| Folder | What it is |
|---|---|
| `_EEH_Patch/` | The offline patch: pre-patched game assemblies + installer + docs. |
| `_TextureUpscale/` | Optional 4× AI-upscaled textures + one-command swap script. |

> The two folders are meant to sit **in the game root**, next to `epic.exe` and
> `epic_Data/`. Extract this archive there.

---

## Steam Deck / Linux

1. **Desktop Mode** → open a file manager / terminal.
2. Find the game root (default Steam library):
   ```
   ~/.local/share/Steam/steamapps/common/Elements Epic Heroes
   ```
   (On an SD card it's under `/run/media/.../steamapps/common/Elements Epic Heroes`.)
3. **Extract this archive into that folder** so you end up with
   `.../Elements Epic Heroes/_EEH_Patch/` and `.../_TextureUpscale/`.
4. Install the offline patch:
   ```bash
   cd "~/.local/share/Steam/steamapps/common/Elements Epic Heroes/_EEH_Patch"
   chmod +x install.sh          # first time only
   ./install.sh
   ```
5. (Optional) turn on the upscaled textures:
   ```bash
   cd "../_TextureUpscale"
   chmod +x swap-textures.sh    # first time only
   ./swap-textures.sh upscaled
   ```
6. Launch the game from Steam (Proton). No internet / login needed.

---

## Windows

1. Extract this archive into the game root (next to `epic.exe`).
2. Double-click `_EEH_Patch\install.bat` (or run it from a terminal).
3. (Optional) upscaled textures:
   ```powershell
   cd _TextureUpscale
   powershell -ExecutionPolicy Bypass -File swap-textures.ps1 upscaled
   ```
4. Launch `epic.exe`.

---

## What the offline patch does

`install.sh` / `install.bat`:
- backs up the stock `epic_Data/Managed/Assembly-CSharp.dll` → `Assembly-CSharp.dll.orig`
  (once), then
- drops in the **pre-patched** `Assembly-CSharp.dll` and the helper `EEHOffline.dll`.

The patch reroutes every server call (hero creation, inventory, merchant purchases,
quests, level finish, raids, daily bonuses, …) through an in-process local
implementation, so the game runs in its normal player mode with no live backend.
Full technical detail is in `_EEH_Patch/docs/`.

## Texture upscale

`_TextureUpscale/upscaled_assets/` holds copies of the Unity container files
(`resources.assets` + `sharedassets*.assets`) with 4× Real-ESRGAN textures injected
(mipmaps preserved). `swap-textures.sh` / `swap-textures.ps1` copies one complete set
over the live containers; the first `upscaled` swap backs up your originals so
`original` always restores them. See `_TextureUpscale/README.md` for full usage.

---

## Uninstall / revert

- **Textures** → `./swap-textures.sh original` (or `.ps1 original`).
- **Offline patch** → restore the backup:
  ```bash
  cd epic_Data/Managed
  cp -f Assembly-CSharp.dll.orig Assembly-CSharp.dll
  rm -f EEHOffline.dll
  ```

## Notes

- If Steam **verifies/updates** the game files it will overwrite the patched DLL and
  the live containers — just re-run `install.sh` and `swap-textures.sh upscaled`.
- The pre-patched DLL matches the shipped Steam build. If Steam ever ships a
  different `Assembly-CSharp.dll`, the offline patch would need to be rebuilt from
  source (see `_EEH_Patch/docs/`); the texture set is unaffected.
