"""Run a gameplay scenario through the in-process TestDriver (OfflineHelper/TestDriver.cs).

    python scenario.py <name|path> [--reshade on|off|keep] [--flags <spec>]

Scenario files live in restoration/scenarios/*.txt. Header lines:
    # test: <ledger test id>
    # covers: <inventory ids, space separated>      (credited only if everything passes)
    # profile: clean | current | <fixture name>      (default returning_l14)
    # flags: <spec>                                   (default custom; see eeh/flags.py: custom, faithful,
    #                                                  faithful-gameplay, qol-off, profile:<id>, none)
    # timeout: <seconds>                              (default 240)
    # end: quit | kill                                (kill = TerminateProcess once the last step ran)
    # expect: <python expression>                     (any number; S = {label: state dict}, LOG = the
    #                                                  whole output_log text)
The body is TestDriver commands. The scenario file is removed from the game folder after the
run (also on crash recovery), so normal play never triggers the driver.
Phase 5: <game>/eeh_flags.json holds the scenario's flags while the game runs (the exact bytes
eeh-core flag-file gives, i.e. what the launcher's Play writes) and the prior bytes are put back
afterwards (eeh/flags.py). The flags used and the helper's own [EEHFlags] evidence line are kept in
result.json and the ledger notes; the check flags_as_written fails when the helper did not load
exactly that map. "custom" (every switch on) is the default, so the scenarios recorded before
Phase 5 keep the meaning they were recorded under.
Other tools (saveload.py) call run() with a profile folder and flags of their own; evaluate() is
the pure verdict, also used offline by eeh/scenario_check.py on modelled states.
"""
import argparse
import json
import shutil
import sys
import time
from pathlib import Path

from eeh import flags, game, ledger, logscan, paths
from eeh.saveguard import SaveGuard

TEST_DIR = paths.GAME / "eeh_test"
SCENARIOS = paths.RESTORATION / "scenarios"
SAFE_BUILTINS = {"len": len, "sum": sum, "max": max, "min": min, "any": any, "all": all, "sorted": sorted,
                 "set": set, "abs": abs, "round": round}


# ============================================================================ parse ==
def parse(path: Path):
    meta = {"test": path.stem, "covers": [], "profile": "returning_l14", "flags": flags.DEFAULT, "timeout": 240,
            "end": "quit", "expect": []}
    for line in path.read_text().splitlines():
        if line.startswith("# ") and ":" in line:
            key, _, val = line[2:].partition(":")
            key, val = key.strip(), val.strip()
            if key == "covers":
                meta["covers"] += val.split()
            elif key == "expect":
                meta["expect"].append(val)
            elif key == "timeout":
                meta["timeout"] = int(val)
            elif key in ("test", "profile", "end", "flags"):
                meta[key] = val
    return meta


def body(path: Path):
    """The TestDriver command lines of a scenario file (no comments, no blank lines)."""
    return [l.strip() for l in path.read_text().splitlines() if l.strip() and not l.strip().startswith("#")]


def find(name: str) -> Path:
    path = Path(name)
    return path if path.exists() else SCENARIOS / f"{name}.txt"


class Unreadable:
    """Stands in for a state value the driver could not read ("error:..."): any comparison
    raises, so an expectation touching it fails instead of comparing two error strings."""
    def __init__(self, why):
        self.why = why

    def _no(self, *_):
        raise ValueError(f"unreadable state value ({self.why})")

    __eq__ = __ne__ = __lt__ = __le__ = __gt__ = __ge__ = __add__ = __sub__ = __bool__ = _no
    __hash__ = None


def guard(v):
    if isinstance(v, str) and v.startswith("error:"):
        return Unreadable(v)
    if isinstance(v, dict):
        return {k: guard(x) for k, x in v.items()}
    if isinstance(v, list):
        return [guard(x) for x in v]
    return v


def driver_log_segment(text: str):
    """(gameplay, shutdown) log slices. Gameplay = driver start .. scenario finished; boot noise
    is smoke's job. Shutdown (after the final 'quit') is reported separately, never dropped."""
    i = text.find("[EEHTest] driver started")
    if i < 0:
        return "", ""
    j = text.find("[EEHTest] scenario finished", i)
    return (text[i:j], text[j:]) if j >= 0 else (text[i:], "")


# ========================================================================= evaluate ==
def expect_all(expressions, S, log):
    """[{"expr", "ok"}]: each expression evaluated with S and LOG and a few safe builtins; an error is a failure."""
    out = []
    for e in expressions:
        try:
            ok = bool(eval(e, {"__builtins__": SAFE_BUILTINS, "S": S, "LOG": log}))
        except Exception as ex:
            ok = False
            e += f"   [error: {ex}]"
        out.append({"expr": e, "ok": ok})
    return out


def evaluate(meta, lines, steps, log, proc, used, completed):
    """The verdict of one run, pure: meta (parse), lines (body), steps (results.jsonl rows), log (output_log text),
    proc (game.run's dict), used (flags.written's record), completed (done.json seen). Returns a dict with
    checks, expectations, states, exceptions and the flags evidence."""
    raw_states = {s["label"]: s["state"] for s in steps if "state" in s}
    S = {k: guard(v) for k, v in raw_states.items()}
    play_text, shutdown_text = driver_log_segment(log)
    seg, shutdown = logscan.scan_text(play_text), logscan.scan_text(shutdown_text)
    evidence = logscan.flags_lines(log)
    flags_ok, flags_why = flags.matches(used, evidence)
    checks = {
        "driver_started": "[EEHTest] driver started" in log,
        "completed": completed,
        "all_steps_ok": bool(steps) and all(s["ok"] for s in steps),
        "no_exceptions_during_scenario": not seg["exceptions"],
        "flags_as_written": flags_ok,
    }
    if lines and lines[-1] == "quit":
        checks["graceful_quit"] = proc["exited_by_itself_after_done_s"] is not None and proc["exit_code"] == 0
    if meta["end"] == "kill":
        checks["hard_killed"] = proc["exit_code"] == "killed"
    expectations = expect_all(meta["expect"], S, log)
    checks["expectations"] = all(x["ok"] for x in expectations)
    return {"passed": all(checks.values()), "checks": checks, "expectations": expectations, "states": raw_states,
            "exceptions": seg["exceptions"], "shutdown_exceptions": shutdown["exceptions"],
            "flags": dict(used, evidence=evidence, evidence_check=flags_why)}


# ============================================================================== run ==
def run(path: Path, profile: str = None, reshade: str = "off", record: bool = True, flags_spec: str = None) -> dict:
    """Run one scenario under SaveGuard. profile overrides the header (a save folder made by
    SaveGuard, e.g. an earlier run's save_after); flags_spec overrides the # flags: header.
    reshade: on / off (set aside for the run, put back after) / keep (left as it is, e.g. when the
    launcher's own switch set it aside). Returns the result dict (also result.json)."""
    meta = parse(path)
    profile = profile or meta["profile"]
    if profile not in ("clean", "current") and not Path(profile).is_dir():
        profile = str(paths.FIXTURES / profile)
    wanted = flags.content(flags_spec or meta["flags"])       # before anything is armed: no eeh-core, nothing touched

    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_scn_{path.stem}"
    shutil.rmtree(TEST_DIR, ignore_errors=True)
    TEST_DIR.mkdir()
    shutil.copy2(path, TEST_DIR / "scenario.txt")
    had_reshade = game.RESHADE.exists()
    try:
        with SaveGuard(run_dir, profile), flags.written(wanted) as used:
            if reshade != "keep":
                game.set_reshade(reshade == "on")
            proc = game.run(run_dir, seconds=meta["timeout"], done_file=TEST_DIR / "done.json",
                            kill_on_done=meta["end"] == "kill")
            proc["reshade"] = game.RESHADE.exists()
    finally:
        if reshade != "keep":
            game.set_reshade(had_reshade)
        for f in TEST_DIR.glob("*"):
            if f.name != "scenario.txt":
                shutil.copy2(f, run_dir / f.name)
        shutil.rmtree(TEST_DIR, ignore_errors=True)

    res = run_dir / "results.jsonl"
    steps = [json.loads(l) for l in res.read_text().splitlines() if l.strip()] if res.exists() else []
    log = (run_dir / "output_log.txt").read_text(errors="replace") if (run_dir / "output_log.txt").exists() else ""
    verdict = evaluate(meta, body(path), steps, log, proc, used, (run_dir / "done.json").exists())
    result = {"test": meta["test"], "scenario": path.name, "run": run_dir.name, "run_dir": str(run_dir),
              "profile": profile, **verdict, "steps": steps, "process": proc}
    (run_dir / "result.json").write_text(json.dumps(result, indent=2))
    if record:
        record_rows(meta, result, run_dir, proc)
    return result


def flags_note(result):
    f = result["flags"]
    return f"flags={f['spec']} sha={str(f['sha256'])[:12]} ({f['evidence_check']})"


def record_rows(meta, result, run_dir, proc):
    failed = "; ".join(s["cmd"] + ": " + s["detail"] for s in result["steps"] if not s["ok"])
    ledger.record(meta["test"], result["passed"], meta["covers"], run_dir,
                  notes=(flags_note(result) + ("; " + failed if failed else ""))[:500])
    if "graceful_quit" in result["checks"]:
        ledger.record("scenario.quit", result["checks"]["graceful_quit"] and not result["shutdown_exceptions"],
                      ["system:quit.clean"], run_dir,
                      notes=f"reshade={proc.get('reshade')}; {flags_note(result)}; shutdown exceptions: " +
                            ", ".join(e["what"][:80] for e in result["shutdown_exceptions"]))


def summary(result: dict) -> dict:
    steps = result["steps"]
    return {"run": result["run"], "passed": result["passed"], "checks": result["checks"],
            "flags": {k: result["flags"][k] for k in ("spec", "sha256", "evidence_check")},
            "failed_steps": [f"{s['n']} {s['cmd']}: {s['detail'][:200]}" for s in steps if not s["ok"]],
            "expectations": result["expectations"],
            "exceptions": [e["what"] for e in result["exceptions"]][:8],
            "shutdown_exceptions": [e["what"] for e in result["shutdown_exceptions"]][:4]}


# ============================================================================= main ==
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("scenario")
    ap.add_argument("--reshade", choices=("on", "off", "keep"), default="off",
                    help="faithful-baseline runs set ReShade aside (restored afterwards); keep = leave it as it is")
    ap.add_argument("--flags", help="override the # flags: header (see eeh/flags.py)")
    a = ap.parse_args()
    result = run(find(a.scenario), reshade=a.reshade, flags_spec=a.flags)
    print(json.dumps(summary(result), indent=2))
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
