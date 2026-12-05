#!/usr/bin/env bash
# swap-textures.sh - toggle the game between NORMAL and UPSCALED textures.
# Steam Deck / Linux counterpart of swap-textures.ps1.
#
# The upscaled textures live inside copies of the Unity container files
# (resources.assets + sharedassets*.assets). Swapping = copying one complete set
# of those containers over the live ones in epic_Data.
#
#   ./swap-textures.sh upscaled   # use the AI-upscaled textures
#   ./swap-textures.sh original   # restore the original (normal) textures
#   ./swap-textures.sh status     # show which set is currently live
#
# original_assets/  = pristine 'normal' containers. The shipped patch omits this
#                     folder to stay small; the FIRST 'upscaled' swap backs up the
#                     game's own current containers into it, so 'original' can
#                     always restore them.
# upscaled_assets/  = containers with upscaled textures injected.
set -euo pipefail

MODE="${1:-status}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
GAME="$(dirname "$ROOT")"
DATA="$GAME/epic_Data"
ORIG="$ROOT/original_assets"
UP="$ROOT/upscaled_assets"
MARK="$ROOT/.current_mode"

[ -d "$DATA" ] || { echo "ERROR: epic_Data not found at $DATA"; echo "Put the _TextureUpscale folder in the game root (next to epic_Data)."; exit 1; }
[ -d "$UP" ]   || { echo "ERROR: upscaled_assets/ not found in $ROOT"; exit 1; }

md5of() { md5sum "$1" 2>/dev/null | cut -d' ' -f1; }

live_mode() {
  local probe="$DATA/resources.assets"
  [ -f "$probe" ] || { echo "unknown"; return; }
  local lh uh="" oh=""
  lh="$(md5of "$probe")"
  [ -f "$UP/resources.assets" ]   && uh="$(md5of "$UP/resources.assets")"
  [ -f "$ORIG/resources.assets" ] && oh="$(md5of "$ORIG/resources.assets")"
  if   [ -n "$uh" ] && [ "$lh" = "$uh" ]; then echo "upscaled"
  elif [ -n "$oh" ] && [ "$lh" = "$oh" ]; then echo "original"
  else echo "unknown/custom"; fi
}

count_assets() { ls "$1"/*.assets 2>/dev/null | wc -l | tr -d ' '; }

case "$MODE" in
  status)
    echo -n "Live texture set: "; live_mode
    [ -f "$MARK" ] && echo "Last swap: $(cat "$MARK")"
    echo "original_assets: $(count_assets "$ORIG") files"
    echo "upscaled_assets: $(count_assets "$UP") files"
    ;;

  upscaled|original)
    # Refuse to swap while the game is running (files would be locked / cache stale).
    if pgrep -fi 'epic\.exe' >/dev/null 2>&1; then
      echo "ERROR: the game appears to be running. Close it first, then swap."; exit 1
    fi

    # First run with no pristine backup: capture the game's current containers so
    # 'original' can restore them later.
    if [ "$(count_assets "$ORIG")" = "0" ]; then
      echo "First run: backing up your current containers to original_assets/ ..."
      mkdir -p "$ORIG"
      for f in "$UP"/*.assets; do
        n="$(basename "$f")"
        [ -f "$DATA/$n" ] && cp -f "$DATA/$n" "$ORIG/$n"
      done
    fi

    SRC="$UP"; [ "$MODE" = "original" ] && SRC="$ORIG"
    if [ "$(count_assets "$SRC")" = "0" ]; then
      echo "ERROR: no .assets files in $SRC"; exit 1
    fi

    n=0
    for f in "$SRC"/*.assets; do
      cp -f "$f" "$DATA/$(basename "$f")"
      n=$((n + 1))
    done
    printf '%s  (%s)\n' "$MODE" "$(date -Is 2>/dev/null || date)" > "$MARK"
    echo "Swapped $n container files -> $MODE textures are now live."
    ;;

  *)
    echo "Usage: $0 {upscaled|original|status}"; exit 2
    ;;
esac
