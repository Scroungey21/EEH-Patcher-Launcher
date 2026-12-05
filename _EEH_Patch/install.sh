#!/usr/bin/env bash
# Elements: Epic Heroes - offline patch installer (Steam Deck / Linux).
#
# Installs the pre-patched managed assemblies that make the game playable offline
# (its Photon/Steam backend is permanently dead). Safe to re-run.
#
# Usage:
#   ./install.sh                       # auto-detects the game root (parent folder)
#   ./install.sh "/path/to/Elements Epic Heroes"
#
# Steam Deck default library path is usually:
#   ~/.local/share/Steam/steamapps/common/Elements Epic Heroes
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"      # _EEH_Patch/
GAME="${1:-$(dirname "$HERE")}"                           # default: parent = game root
MANAGED="$GAME/epic_Data/Managed"

if [ ! -f "$MANAGED/Assembly-CSharp.dll" ]; then
  echo "ERROR: $MANAGED/Assembly-CSharp.dll not found."
  echo "Place the _EEH_Patch folder in the game root (next to epic.exe),"
  echo "or pass the game path:  ./install.sh \"/path/to/Elements Epic Heroes\""
  exit 1
fi

echo "Game root : $GAME"

# 1) Back up the stock Assembly-CSharp.dll exactly once.
if [ ! -f "$MANAGED/Assembly-CSharp.dll.orig" ]; then
  cp -f "$MANAGED/Assembly-CSharp.dll" "$MANAGED/Assembly-CSharp.dll.orig"
  echo "Backed up  : Assembly-CSharp.dll -> Assembly-CSharp.dll.orig"
else
  echo "Backup     : Assembly-CSharp.dll.orig already exists (kept)"
fi

# 2) Install the patched assemblies.
cp -f "$HERE/Managed/Assembly-CSharp.dll" "$MANAGED/Assembly-CSharp.dll"
cp -f "$HERE/Managed/EEHOffline.dll"      "$MANAGED/EEHOffline.dll"
echo "Installed  : patched Assembly-CSharp.dll + EEHOffline.dll"

echo
echo "Offline patch installed. Launch the game normally (Play in Steam)."
echo
echo "Optional - enable the AI-upscaled textures:"
echo "    cd \"$GAME/_TextureUpscale\" && ./swap-textures.sh upscaled"
echo
echo "To uninstall the offline patch:"
echo "    cp -f \"$MANAGED/Assembly-CSharp.dll.orig\" \"$MANAGED/Assembly-CSharp.dll\""
echo "    rm -f \"$MANAGED/EEHOffline.dll\""
