"""Turn Unity output logs into structured evidence.

Usable as a library (scan_text) or CLI: python -m eeh.logscan <log files...>
"""
import json
import re
import sys
from collections import Counter
from pathlib import Path

EXC = re.compile(r"^(?P<type>[A-Za-z_.]+(?:Exception|Error))(?:: (?P<msg>.*))?$")
UNITY_ERR = re.compile(r"^(?P<msg>(Error|Failed|Can't|Cannot|Missing|The referenced script).*)$")
SCENE = re.compile(r"\[trace\] SceneLoader\.LoadScene|Loading level|LoadLevel")
LS_INSTALL = "[LocalServer] Install: RequestAction -> LocalServer.Dispatch"
LS_DISPATCH = re.compile(r"\[LocalServer\] >> dispatch op=(?P<op>\d+) \((?P<name>\w+)\)")
LS_RESULT = re.compile(r"\[LocalServer\] << op=(?P<op>\d+) \((?P<name>\w+)\) -> (?P<how>\w+)")
TRACE = re.compile(r"\[trace\] (?P<method>[\w.]+) \|")
# Phase 5: EEHOffline.Flags logs exactly one evidence line per process (OfflineHelper/Flags.cs)
FLAGS = re.compile(r"\[EEHFlags\] source=(?P<source>.*?) state=(?P<state>.*?) on=\[(?P<on>[^\]]*)\] "
                   r"off=\[(?P<off>[^\]]*)\] ignored=\[(?P<ignored>[^\]]*)\]")


def flags_lines(text: str) -> list:
    """Every [EEHFlags] evidence line: {"source", "state", "on": [...], "off": [...], "ignored": [...]}."""
    split = lambda s: [part for part in s.split(",") if part]
    return [{"source": m["source"], "state": m["state"], "on": split(m["on"]), "off": split(m["off"]),
             "ignored": split(m["ignored"])} for m in FLAGS.finditer(text)]


def scan_text(text: str) -> dict:
    lines = text.splitlines()
    exceptions, unity_errors = Counter(), Counter()
    first_seen = {}
    ops, op_results, traces = Counter(), Counter(), Counter()
    for i, raw in enumerate(lines):
        line = raw.strip()
        m = EXC.match(line)
        if m:
            key = f"{m['type']}: {(m['msg'] or '')[:160]}"
            exceptions[key] += 1
            if key not in first_seen:
                # the next non-empty lines are the managed stack (Unity 4 format)
                stack = [l.strip() for l in lines[i + 1:i + 6] if l.strip()]
                first_seen[key] = stack
            continue
        m = UNITY_ERR.match(line)
        if m and "[trace]" not in line:
            unity_errors[m["msg"][:160]] += 1
        m = LS_DISPATCH.search(line)
        if m:
            ops[m["name"]] += 1
        m = LS_RESULT.search(line)
        if m:
            op_results[f"{m['name']}:{m['how']}"] += 1
        m = TRACE.search(line)
        if m:
            traces[m["method"]] += 1
    return {
        "lines": len(lines),
        "local_server_installed": LS_INSTALL in text,
        "reached_home": traces.get("HomeGameManager.Init", 0) > 0,
        "scene_loads": sum(1 for l in lines if SCENE.search(l)),
        "exceptions": [{"what": k, "count": c, "stack": first_seen.get(k, [])} for k, c in exceptions.most_common()],
        "unity_errors": [{"what": k, "count": c} for k, c in unity_errors.most_common()],
        "ops_dispatched": dict(ops),
        "op_results": dict(op_results),
        "trace_counts": dict(traces),
        "flags": flags_lines(text),
    }


def scan_file(path: Path) -> dict:
    data = path.read_bytes().decode("utf-8", errors="replace")
    result = scan_text(data)
    result["file"] = str(path)
    return result


if __name__ == "__main__":
    out = [scan_file(Path(p)) for p in sys.argv[1:]]
    print(json.dumps(out, indent=2))
