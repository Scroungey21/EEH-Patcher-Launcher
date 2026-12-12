"""Phase 5 runtime switches for a harness run: <game>/eeh_flags.json (launcher/BUILD_PROMPT.md 7.7, ISS-005).

    wanted = flags.content("faithful-gameplay")   # eeh-core flag-file: the exact bytes the launcher's Play would write
    with flags.written(wanted) as used:            # prior bytes kept first, the file written and read back;
        ... launch the game ...                    # on exit the prior bytes are put back (or the file removed again)

A spec (the `# flags:` header of a scenario, --flags of smoke.py) is one of:
    custom              every switch on (Main's map; the DEFAULT of every harness tool, so the runs recorded
                        before Phase 5, when every change was built in, keep their meaning)
    faithful            every switch off (the seeded Faithful profile's map)
    faithful-gameplay   gameplay changes off, comfort switches on (BUILD_PROMPT 7.7's Faithful with Custom's
                        comfort; the faithful_flags scenario)
    qol-off             gameplay changes on, comfort switches off (the qol_off_flags scenario)
    profile:<id>        that launcher profile's map (eeh-core reads the launcher's data folder)
    none                no file at all: absent means the original game for every switch
The preset names are eeh-core's own (launcher/Core/Rules/FlagFileRules.cs Preset), verbatim: one source with
Play, nothing is written by hand here.

Crash safety: the prior bytes (or "absent") go to runs/.flags_before.json (written whole through a side file and
a rename) BEFORE the file is touched; recover() (called by saveguard.recover and at the start of written()) puts
them back after a hard-killed run. A sidecar that does not read (cut short by a kill before the rename existed, or
edited by hand) is moved aside to .flags_before.json.bad and reported, never trusted and never left to block.
Evidence: the helper logs one line per process, parsed by eeh/logscan.py into "flags";
matches() says whether that line shows exactly the map that was written.
"""
import contextlib
import hashlib
import json
import os

from . import core, paths

PRESETS = ("custom", "faithful", "faithful-gameplay", "qol-off")
NONE = "none"
DEFAULT = "custom"
PROFILE_PREFIX = "profile:"
SIDECAR = paths.RUNS / ".flags_before.json"
SIDECAR_WRITING = SIDECAR.with_name(SIDECAR.name + ".writing")
SIDECAR_BAD = SIDECAR.with_name(SIDECAR.name + ".bad")
WRITING = paths.FLAGS.with_name(paths.FLAGS.name + ".eeh-harness")


def sha256(raw):
    return hashlib.sha256(raw).hexdigest().upper() if raw is not None else None


def check_spec(spec):
    """The spec, or ValueError naming the allowed ones (no eeh-core call)."""
    if spec in PRESETS or spec == NONE or (spec.startswith(PROFILE_PREFIX) and len(spec) > len(PROFILE_PREFIX)):
        return spec
    raise ValueError(f"flags '{spec}' is not one of {', '.join(PRESETS + (NONE,))} or {PROFILE_PREFIX}<id>")


def content(spec):
    """{"spec", "source", "bytes", "sha256", "flags"} for a spec: eeh-core flag-file's bytes (UTF-8, no BOM, LF),
    checked against its own sha256; for "none" bytes, sha256 and flags are None. Raises core.CoreError / CoreMissing
    when eeh-core cannot answer, ValueError for an unknown spec or a content that does not hash as reported."""
    spec = check_spec(spec)
    if spec == NONE:
        return {"spec": spec, "source": "none (no eeh_flags.json)", "bytes": None, "sha256": None, "flags": None}
    args = {"profile": spec[len(PROFILE_PREFIX):]} if spec.startswith(PROFILE_PREFIX) else {"preset": spec}
    found = core.run("flag-file", args, check=True)["data"].get("flagFile") or {}
    raw = (found.get("content") or "").encode("utf-8")
    if not raw or sha256(raw) != found.get("sha256") or not isinstance(found.get("flags"), dict):
        raise ValueError(f"eeh-core flag-file {args} gave content that does not hash as reported: {found}")
    return {"spec": spec, "source": found.get("source"), "bytes": raw, "sha256": found["sha256"], "flags": found["flags"]}


def read_now():
    """The file's bytes now, or None when there is no file."""
    return paths.FLAGS.read_bytes() if paths.FLAGS.is_file() else None


def put(raw):
    """Make the file hold exactly raw (through a side file and a rename), or remove it for None; read back.
    Returns True when the file now is what was asked. A failed write (the name held open, or a folder there)
    removes its side file, prints why and returns False; it never raises."""
    try:
        if raw is None:
            paths.FLAGS.unlink(missing_ok=True)
        else:
            WRITING.write_bytes(raw)
            os.replace(WRITING, paths.FLAGS)
    except OSError as error:
        with contextlib.suppress(OSError):
            WRITING.unlink(missing_ok=True)
        print(f"[flags] could not {'remove' if raw is None else 'write'} {paths.FLAGS}: {error}")
    return read_now() == raw


def read_sidecar():
    """The prior bytes the sidecar holds: (True, bytes or None for "absent"), or (False, why) when it does not read."""
    try:
        prior = json.loads(SIDECAR.read_text(encoding="utf-8"))
        return True, bytes.fromhex(prior["hex"]) if prior["existed"] else None
    except (OSError, ValueError, KeyError, TypeError) as error:
        return False, f"{type(error).__name__}: {error}"


def write_sidecar(before):
    """The prior state, written whole (side file, then a rename) so a kill never leaves half a sidecar."""
    SIDECAR.parent.mkdir(parents=True, exist_ok=True)
    SIDECAR_WRITING.write_text(json.dumps({"existed": before is not None, "hex": before.hex() if before is not None else None}), encoding="utf-8")
    os.replace(SIDECAR_WRITING, SIDECAR)


def recover():
    """A sidecar left by a hard-killed run: put its prior bytes back and remove it. True when it did; False when
    there was none, or when it did not read (then it is moved to .flags_before.json.bad and the file is left as it is)."""
    SIDECAR_WRITING.unlink(missing_ok=True)
    if not SIDECAR.is_file():
        return False
    readable, raw = read_sidecar()
    if not readable:
        os.replace(SIDECAR, SIDECAR_BAD)
        print(f"[flags] WARNING: {SIDECAR.name} did not read ({raw}); moved to {SIDECAR_BAD.name}, {paths.FLAGS.name} left as it is")
        return False
    if not put(raw):
        raise RuntimeError(f"[flags] could not put {paths.FLAGS} back from {SIDECAR}")
    SIDECAR.unlink()
    WRITING.unlink(missing_ok=True)
    print(f"[flags] put {paths.FLAGS.name} back from an interrupted run ({'absent' if raw is None else sha256(raw)[:16]})")
    return True


@contextlib.contextmanager
def written(wanted):
    """The file holds wanted["bytes"] (or is absent for "none") inside the block; the prior state is back after it,
    also on an exception. Yields the record kept in result.json: spec, source, sha256, flags, prior (sha256 or
    "absent"); "restored" is filled in on the way out."""
    recover()
    before = read_now()
    write_sidecar(before)
    used = {key: wanted[key] for key in ("spec", "source", "sha256", "flags")}
    used["prior"] = sha256(before) if before is not None else "absent"
    try:
        if not put(wanted["bytes"]):
            raise RuntimeError(f"[flags] {paths.FLAGS} did not read back as written ({wanted['spec']})")
        yield used
    finally:
        used["restored"] = put(before)
        if used["restored"]:
            SIDECAR.unlink(missing_ok=True)
        else:
            print(f"[flags] WARNING: {paths.FLAGS} could not be put back; {SIDECAR} keeps the prior bytes for recover()")


def matches(used, evidence):
    """(ok, why): the helper's [EEHFlags] lines (logscan's "flags") show exactly what was written: one line;
    "absent" for none; else "loaded" with on/off = the map's true/false keys and nothing ignored."""
    if len(evidence) != 1:
        return False, f"{len(evidence)} [EEHFlags] lines (expected exactly one per process)"
    line = evidence[0]
    if used["flags"] is None:
        return (line["state"] == "absent", f"state {line['state']} (expected absent)")
    on = sorted(key for key, value in used["flags"].items() if value)
    off = sorted(key for key, value in used["flags"].items() if not value)
    ok = line["state"] == "loaded" and sorted(line["on"]) == on and sorted(line["off"]) == off and not line["ignored"]
    return ok, f"state {line['state']}, on {len(line['on'])}/{len(on)}, off {len(line['off'])}/{len(off)}, ignored {line['ignored']}"
