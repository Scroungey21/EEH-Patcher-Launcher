"""Run a gameplay scenario through the in-process TestDriver (OfflineHelper/TestDriver.cs).

    python scenario.py <name|path> [--reshade on|off]

Scenario files live in restoration/scenarios/*.txt. Header lines:
    # test: <ledger test id>
    # covers: <inventory ids, space separated>      (credited only if everything passes)
    # profile: clean | current | <fixture name>      (default returning_l14)
    # timeout: <seconds>                              (default 240)
    # end: quit | kill                                (kill = TerminateProcess once the last step ran)
    # expect: <python expression over S[label]>       (any number; S = {label: state dict})
The body is TestDriver commands. The scenario file is removed from the game folder after the
run (also on crash recovery), so normal play never triggers the driver.
Other tools (saveload.py) call run() with a profile folder of their own.
"""
import argparse
import json
import shutil
import sys
import time
from pathlib import Path

from eeh import game, ledger, logscan, paths
from eeh.saveguard import SaveGuard

TEST_DIR = paths.GAME / "eeh_test"
SCENARIOS = paths.RESTORATION / "scenarios"


# ============================================================================ parse ==
def parse(path: Path):
    meta = {"test": path.stem, "covers": [], "profile": "returning_l14", "timeout": 240,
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
            elif key in ("test", "profile", "end"):
                meta[key] = val
    return meta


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


# ============================================================================== run ==
def run(path: Path, profile: str = None, reshade: str = "off", record: bool = True) -> dict:
    """Run one scenario under SaveGuard. profile overrides the header (a save folder made by
    SaveGuard, e.g. an earlier run's save_after). Returns the result dict (also result.json)."""
    meta = parse(path)
    profile = profile or meta["profile"]
    if profile not in ("clean", "current") and not Path(profile).is_dir():
        profile = str(paths.FIXTURES / profile)

    run_dir = paths.RUNS / f"{time.strftime('%Y%m%d_%H%M%S')}_scn_{path.stem}"
    shutil.rmtree(TEST_DIR, ignore_errors=True)
    TEST_DIR.mkdir()
    shutil.copy2(path, TEST_DIR / "scenario.txt")
    had_reshade = game.RESHADE.exists()
    try:
        with SaveGuard(run_dir, profile):
            game.set_reshade(reshade == "on")
            proc = game.run(run_dir, seconds=meta["timeout"], done_file=TEST_DIR / "done.json",
                            kill_on_done=meta["end"] == "kill")
            proc["reshade"] = game.RESHADE.exists()
    finally:
        game.set_reshade(had_reshade)
        for f in TEST_DIR.glob("*"):
            if f.name != "scenario.txt":
                shutil.copy2(f, run_dir / f.name)
        shutil.rmtree(TEST_DIR, ignore_errors=True)

    steps = []
    res = run_dir / "results.jsonl"
    if res.exists():
        steps = [json.loads(l) for l in res.read_text().splitlines() if l.strip()]
    raw_states = {s["label"]: s["state"] for s in steps if "state" in s}
    S = {k: guard(v) for k, v in raw_states.items()}
    log = (run_dir / "output_log.txt").read_text(errors="replace") if (run_dir / "output_log.txt").exists() else ""
    play_text, shutdown_text = driver_log_segment(log)
    seg = logscan.scan_text(play_text)
    shutdown = logscan.scan_text(shutdown_text)

    checks = {
        "driver_started": "[EEHTest] driver started" in log,
        "completed": (run_dir / "done.json").exists(),
        "all_steps_ok": bool(steps) and all(s["ok"] for s in steps),
        "no_exceptions_during_scenario": not seg["exceptions"],
    }
    body = [l.strip() for l in path.read_text().splitlines() if l.strip() and not l.startswith("#")]
    if body and body[-1] == "quit":
        checks["graceful_quit"] = proc["exited_by_itself_after_done_s"] is not None and proc["exit_code"] == 0
    if meta["end"] == "kill":
        checks["hard_killed"] = proc["exit_code"] == "killed"
    expectations = []
    for e in meta["expect"]:
        try:
            ok = bool(eval(e, {"__builtins__": {"len": len, "sum": sum, "max": max, "min": min}}, {"S": S}))
        except Exception as ex:
            ok = False
            e += f"   [error: {ex}]"
        expectations.append({"expr": e, "ok": ok})
    checks["expectations"] = all(x["ok"] for x in expectations)
    passed = all(checks.values())

    result = {"test": meta["test"], "scenario": path.name, "run": run_dir.name, "run_dir": str(run_dir),
              "profile": profile, "passed": passed, "checks": checks, "expectations": expectations,
              "states": raw_states, "steps": steps, "process": proc,
              "exceptions": seg["exceptions"], "shutdown_exceptions": shutdown["exceptions"]}
    (run_dir / "result.json").write_text(json.dumps(result, indent=2))
    if record:
        ledger.record(meta["test"], passed, meta["covers"], run_dir,
                      notes="; ".join(s["cmd"] + ": " + s["detail"] for s in steps if not s["ok"])[:500])
        if "graceful_quit" in checks:
            ledger.record("scenario.quit", checks["graceful_quit"] and not shutdown["exceptions"],
                          ["system:quit.clean"], run_dir,
                          notes=f"reshade={proc.get('reshade')}; shutdown exceptions: " +
                                ", ".join(e["what"][:80] for e in shutdown["exceptions"]))
    return result


def summary(result: dict) -> dict:
    steps = result["steps"]
    return {"run": result["run"], "passed": result["passed"], "checks": result["checks"],
            "failed_steps": [f"{s['n']} {s['cmd']}: {s['detail'][:200]}" for s in steps if not s["ok"]],
            "expectations": result["expectations"],
            "exceptions": [e["what"] for e in result["exceptions"]][:8],
            "shutdown_exceptions": [e["what"] for e in result["shutdown_exceptions"]][:4]}


# ============================================================================= main ==
def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("scenario")
    ap.add_argument("--reshade", choices=("on", "off"), default="off",
                    help="faithful-baseline runs set ReShade aside (restored afterwards)")
    a = ap.parse_args()
    result = run(find(a.scenario), reshade=a.reshade)
    print(json.dumps(summary(result), indent=2))
    return 0 if result["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
