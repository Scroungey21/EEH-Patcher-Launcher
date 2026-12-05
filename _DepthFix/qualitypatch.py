#!/usr/bin/env python
"""Reversible ReShade-depth fix for Elements: Epic Heroes (Unity 4.6, D3D9).

Why: the game requests MSAA (D3DPRESENT_PARAMETERS.MultiSampleType=2) on quality
tiers 2..5. Those are baked as QualitySettings.antiAliasing in epic_Data/mainData
(Unity 4.x's global-managers file; there is NO 'globalgamemanagers' here - that is
the Unity 5+ name). ReShade's D3D9 depth access swaps in an INTZ depth texture,
which CANNOT be multisampled -> with MSAA on, the depth buffer reads back flat and
depth-based shaders (DisplayDepth/MXAO/DOF...) get nothing. Setting antiAliasing=0
makes the app stop requesting MSAA, so ReShade exposes real per-pixel depth.
Anti-aliasing is then done post-process by the ReShade preset (CShade_FXAA / FXAA /
SMAA), so on-screen image quality is preserved.

The edit is byte-exact: only the targeted antiAliasing int32 fields are overwritten
in place (file length and offset table untouched). A one-time pristine backup is
made at epic_Data/mainData.aa_orig on first apply; 'revert' restores it exactly.
'apply' is idempotent and always re-derives from the pristine backup, so you can
freely change the value.

Usage:
  python qualitypatch.py status                 show antiAliasing per quality level (live file)
  python qualitypatch.py apply                  set antiAliasing=0 on ALL levels (the depth fix)
  python qualitypatch.py apply --aa 2           restore a specific MSAA sample count (0/2/4/8)
  python qualitypatch.py apply --levels 2,3,4,5 only these level indices
  python qualitypatch.py revert                 restore original mainData byte-for-byte
"""
import os, sys, gc, io, shutil, struct, argparse

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.dirname(HERE)
DATA = os.path.join(GAME, "epic_Data")
MAIN = os.path.join(DATA, "mainData")
BACKUP = os.path.join(DATA, "mainData.aa_orig")

def _load_qs(path):
    import UnityPy
    env = UnityPy.load(path)
    qs = [o for o in env.objects if getattr(o.type, "name", None) == "QualitySettings"]
    if not qs:
        raise RuntimeError("QualitySettings object not found in " + path)
    return env, qs[0]

def cmd_status():
    env, qs = _load_qs(MAIN)
    tt = qs.read_typetree()
    print("mainData:", MAIN)
    print("backup  :", "present" if os.path.isfile(BACKUP) else "none")
    print("m_CurrentQuality (project default level):", tt.get("m_CurrentQuality"))
    print("level  name           antiAliasing")
    for i, lv in enumerate(tt["m_QualitySettings"]):
        print(f"  {i}    {str(lv.get('name')):<14} {lv.get('antiAliasing')}")

def cmd_apply(aa, levels):
    if not os.path.isfile(MAIN):
        raise SystemExit("mainData not found: " + MAIN)
    if not os.path.isfile(BACKUP):
        shutil.copy2(MAIN, BACKUP)
        print("backed up original ->", BACKUP)
    else:
        print("using existing pristine backup:", BACKUP)

    pristine = open(BACKUP, "rb").read()
    # read pristine values + locate the antiAliasing int32 byte offsets
    env, qs = _load_qs(BACKUP)
    tt = qs.read_typetree()
    arr = tt["m_QualitySettings"]
    n = len(arr)
    target = set(range(n)) if levels is None else set(levels)
    bad = [i for i in target if i < 0 or i >= n]
    if bad:
        raise SystemExit(f"invalid level indices {bad} (valid 0..{n-1})")
    cur = [lv.get("antiAliasing") for lv in arr]
    changed = [i for i in sorted(target) if cur[i] != aa]
    for i in target:
        arr[i]["antiAliasing"] = aa
    expect = [aa if i in target else cur[i] for i in range(n)]
    qs.save_typetree(tt)
    saved = env.file.save()
    del env, qs, tt
    gc.collect()

    if len(saved) != len(pristine):
        raise SystemExit(f"re-serialization changed size {len(pristine)}->{len(saved)}; aborting")
    diffs = [i for i in range(len(pristine)) if pristine[i] != saved[i]]
    if len(diffs) != len(changed):
        raise SystemExit(f"unexpected diff: {len(diffs)} bytes changed for {len(changed)} targeted field(s); aborting")

    # byte-exact in-place edit: start from pristine, overwrite ONLY the antiAliasing int32s
    out = bytearray(pristine)
    for off in diffs:
        struct.pack_into("<i", out, off, aa)

    # verify from the in-memory buffer (no temp-file handle to leak on Windows)
    import UnityPy
    env2 = UnityPy.load(io.BytesIO(bytes(out)))
    got = [lv.get("antiAliasing") for lv in
           [o for o in env2.objects if getattr(o.type, "name", None) == "QualitySettings"][0].read_typetree()["m_QualitySettings"]]
    nobj = len(env2.objects)
    del env2
    gc.collect()
    if got != expect or nobj == 0:
        raise SystemExit(f"VERIFY FAILED objs={nobj} got={got} expect={expect}; mainData NOT modified")
    tmp = MAIN + ".__new"
    with open(tmp, "wb") as f:
        f.write(out)
    os.replace(tmp, MAIN)
    print(f"applied: antiAliasing {cur} -> {expect}  (levels {sorted(target)} set to {aa})")
    print(f"byte-exact: {len(diffs)} int32 field(s) overwritten in place; size unchanged ({len(out)}); reparsed objects={nobj}")

def cmd_revert():
    if not os.path.isfile(BACKUP):
        raise SystemExit("no backup found (" + BACKUP + "); nothing to revert")
    tmp = MAIN + ".__new"
    shutil.copy2(BACKUP, tmp)
    os.replace(tmp, MAIN)
    print("reverted mainData from", BACKUP)
    cmd_status()

def main():
    ap = argparse.ArgumentParser(description="Reversible QualitySettings.antiAliasing patch (ReShade depth fix)")
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("status")
    a = sub.add_parser("apply")
    a.add_argument("--aa", type=int, default=0, choices=[0, 2, 4, 8], help="MSAA sample count (0 disables; default 0)")
    a.add_argument("--levels", type=str, default=None, help="comma list of level indices, e.g. 2,3,4,5 (default: all)")
    sub.add_parser("revert")
    args = ap.parse_args()
    if args.cmd == "status":
        cmd_status()
    elif args.cmd == "apply":
        lv = None if not args.levels else [int(x) for x in args.levels.split(",") if x.strip() != ""]
        cmd_apply(args.aa, lv)
    elif args.cmd == "revert":
        cmd_revert()

if __name__ == "__main__":
    main()
