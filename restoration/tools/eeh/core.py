"""The one place Python runs eeh-core, the launcher's console twin (launcher/BUILD_PROMPT.md 7.1 and 8).

    from eeh import core
    result = core.run("verify", {"path": str(paths.GAME)})     # {"ok", "data" | "error", "progress", "exit"}
    data = core.run("repair", {...}, check=True)["data"]       # raises CoreError when ok is false

eeh-core owns deploy, rollback, verify and repair (deploy.py and verify_build.py) and, since the
Phase 3 handover, the save: export, restore and reset of the registry save and eeh_local.db
(eeh/saveguard.py). Those callers reach it through run() and nothing else. It answers with JSON
lines on stdout: {"type":"progress",...} lines, then exactly one {"type":"result","ok":...} line,
last. Exit code 0 when ok, 1 otherwise.

The exe is EEH_CORE, else <repo>/launcher/Cli/bin/Release/net10.0/eeh-core.exe. This file never
builds it. The environment is passed through, so EEH_DATA_FOLDER picks the launcher data folder
(backups and verify records; default %LOCALAPPDATA%\\EEHRestoration); run(env=...) lays extra
variables over it for one call (saveguard.py uses it for its own data folder and the save location).
"""
import json
import os
import subprocess
from pathlib import Path

from . import paths

CORE = Path(os.environ.get("EEH_CORE", paths.RESTORATION.parent / "launcher/Cli/bin/Release/net10.0/eeh-core.exe"))
TIMEOUT = 900   # seconds; a verify or repair runs the patcher once (about 15 s)
STDERR_TAIL = 2000   # characters of eeh-core's stderr kept in a PROTOCOL, START or TIMEOUT error


class CoreMissing(RuntimeError):
    """eeh-core.exe is not built (or EEH_CORE names a file that does not exist)."""


class CoreError(RuntimeError):
    """eeh-core answered ok:false (code is its error code, for example GAME_RUNNING), broke the line protocol (PROTOCOL),
    could not be started (START) or did not answer within TIMEOUT (TIMEOUT)."""

    def __init__(self, code, message):
        super().__init__(f"{code}: {message}")
        self.code, self.message = code, message


def tail(stderr):
    """The end of eeh-core's stderr, for an error message ("" when it wrote none)."""
    text = (stderr or "").strip()
    return f" stderr: ...{text[-STDERR_TAIL:]}" if len(text) > STDERR_TAIL else (f" stderr: {text}" if text else "")


def parse(command, stdout, exit_code, stderr=""):
    """The JSON lines of one run -> {"ok", "data" | "error", "progress", "exit"}; CoreError("PROTOCOL") if malformed
    (a line that is not a JSON object included), with the tail of stderr."""
    try:
        lines = [json.loads(line) for line in stdout.splitlines() if line.strip()]
    except ValueError as problem:
        raise CoreError("PROTOCOL", f"eeh-core {command} wrote a line that is not JSON ({problem}).{tail(stderr)}")
    if not all(isinstance(line, dict) for line in lines):
        raise CoreError("PROTOCOL", f"eeh-core {command} wrote a JSON line that is not an object.{tail(stderr)}")
    results = [line for line in lines if line.get("type") == "result"]
    if len(results) != 1 or lines[-1] is not results[0]:
        raise CoreError("PROTOCOL", f"eeh-core {command}: expected exactly one result line, last (found {len(results)}, exit {exit_code}).{tail(stderr)}")
    result = results[0]
    if exit_code != (0 if result.get("ok") else 1):
        raise CoreError("PROTOCOL", f"eeh-core {command}: exit code {exit_code} does not match ok={result.get('ok')}.{tail(stderr)}")
    out = {"ok": bool(result.get("ok")), "progress": [line for line in lines if line.get("type") == "progress"], "exit": exit_code}
    out.update({"data": result.get("data") or {}} if out["ok"] else {"error": result.get("error") or {}})
    return out


def run(command, args=None, check=False, env=None):
    """Run `eeh-core <command> [--json-args <args>]` and return parse()'s dict; check=True raises CoreError when ok is false.
    env: extra environment variables for this call, laid over os.environ (None: the environment as it is).
    Every failure to get an answer is one of the two exceptions: CoreMissing (no exe), CoreError START (it could not be
    started), TIMEOUT (no answer within TIMEOUT seconds; the run is killed) or PROTOCOL."""
    missing = (f"eeh-core not found at {CORE}: build the launcher first "
               "(dotnet build launcher/Launcher.slnx -c Release) or set EEH_CORE to the exe")
    if not CORE.is_file():
        raise CoreMissing(missing)
    command_line = [str(CORE), command] + (["--json-args", json.dumps(args)] if args is not None else [])
    try:
        finished = subprocess.run(command_line, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=TIMEOUT,
                                  env=None if env is None else {**os.environ, **env})
    except FileNotFoundError:
        raise CoreMissing(missing) from None
    except subprocess.TimeoutExpired as problem:
        raise CoreError("TIMEOUT", f"eeh-core {command} gave no answer within {TIMEOUT} s and was stopped.{tail(problem.stderr if isinstance(problem.stderr, str) else '')}") from None
    except OSError as problem:
        raise CoreError("START", f"eeh-core {command} could not be started from {CORE}: {problem}") from None
    out = parse(command, finished.stdout, finished.returncode, finished.stderr)
    if check and not out["ok"]:
        raise CoreError(out["error"].get("code", "UNKNOWN"), out["error"].get("message", ""))
    return out
