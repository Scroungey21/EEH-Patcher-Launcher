"""Offline check of scenario files: no game, no eeh-core, nothing written (Phase 5).

    python scenario_check.py [<name|path> ...]      (default: the Phase 5 scenarios and the existing ones)

The real-game runs are few (each launch counts), so a scenario must be right before it runs:
1. lint: the # flags: spec is known; every body command is a TestDriver case label, read from
   OfflineHelper/TestDriver.cs and TestDriver.Probes.cs themselves; every S["label"] an expectation
   reads is a label the body records; every S["label"]["key"] is a key the C# source writes for it.
2. model: a Python model of what TestDriver records under a given flag map (from Flags.cs,
   SaveManager.cs and TestDriver*.cs: the original value when a switch is off, today's when on),
   fed through scenario.evaluate(), the same verdict function the real runs use. A Phase 5 scenario
   must PASS under its own # flags: spec and FAIL under every other preset and under "none", so each
   probe discriminates; an older scenario must pass under custom. The helper's [EEHFlags] line is
   modelled too, and a deliberately wrong one must fail flags_as_written.
3. premium chain: the model's run 1 save feeds run 2, and saveload.premium_compare() must pass;
   with run 1's earned record or exp lost it must fail.
The model is only as good as the reading of the C# it encodes: it proves the expectations are
consistent and discriminating, NOT that the game behaves so (that is the real runs' job).
"""
import json
import re
import sys
from pathlib import Path

import saveload
import scenario
from eeh import flags, logscan, paths

SOURCES = [paths.RESTORATION.parent / "OfflineHelper" / name for name in ("TestDriver.cs", "TestDriver.Probes.cs")]
PHASE5 = ["faithful_flags", "custom_all_on", "qol_off_flags", "premium_earn", "premium_probe"]
OLDER = ["mission_forest1_win", "save_probe", "save_progress"]
GAMEPLAY = ["Patch_FinishLevelHelper_GetPartyExp_Rate", "Patch_HeroType_IsAvailable_UnlockAll",
            "Patch_FinishLevelHelper_GetFullExp_RepeatBonus", "Patch_AccountState_AddExp_DeadGetExp",
            "GrantAreaClearPotions", "SwapResourcesForPackage"]
COMFORT = ["Patch_HomeTeleportArrive_SkipTutorial", "Patch_HeroControl_NoLeftRoll", "Patch_FollowFinger_MapDragSpeed",
           "Patch_RaidIntroDelay_Halve"]
PREMIUM = {"Pandaren": (5, 4), "Duelist": (6, 5), "Engineer": (7, 6)}       # type -> (HeroType number, fixed id)
FIXTURE_HEROES = [(0, "AxeMan", 66245, 12), (1, "SwordsMan", 113024, 14), (2, "Archer", 62797, 12), (3, "Mage", 62797, 12)]
DYNAMIC_KEYS = {"probe_carousel": {"ChooseHeroMenu", "SelectHeroSection"}}


# ============================================================================= lint ==
def source_text():
    return "\n".join(p.read_text(encoding="utf-8") for p in SOURCES)


def known_commands(text):
    return set(re.findall(r'case "(\w+)":', text))


def written_keys(text):
    """Keys the C# writes into a state: Add(sb, "key", ..) in the snapshot and \\"key\\": literals."""
    return set(re.findall(r'Add\(sb, "(\w+)"', text)) | set(re.findall(r'\\"(\w+)\\":', text))


def recorded_labels(lines):
    labels = set()
    for line in lines:
        words = line.split()
        if words[0] == "state":
            labels.add(words[1] if len(words) > 1 else "state")
        elif words[0].startswith(("probe_", "jit_")) or words[0] in ("grant_exp", "earn_premium", "change_leader"):
            labels.add(words[0])
    return labels


def lint(path, text):
    meta, lines, problems = scenario.parse(path), scenario.body(path), []
    try:
        flags.check_spec(meta["flags"])
    except ValueError as problem:
        problems.append(str(problem))
    problems += [f"unknown TestDriver command: {line}" for line in lines if line.split()[0] not in known_commands(text)]
    labels, keys = recorded_labels(lines), written_keys(text)
    for e in meta["expect"]:
        for label in re.findall(r'S\["(\w+)"\]', e):
            problems += [] if label in labels else [f"S[\"{label}\"] is never recorded by the body: {e[:80]}"]
        for label, key in re.findall(r'S\["(\w+)"\]\["(\w+)"\]', e):
            allowed = keys | DYNAMIC_KEYS.get(label, set()) | set(PREMIUM)
            problems += [] if key in allowed else [f"S[\"{label}\"][\"{key}\"]: the C# never writes \"{key}\""]
    return problems


# ============================================================================ model ==
def on(world, key):
    return (world["flags"] or {}).get(key) is True


def describe(world):
    if world["flags"] is None:
        return {"source": str(paths.FLAGS), "state": "absent", "on": [], "off": [], "ignored": []}
    keys = GAMEPLAY + COMFORT
    return {"source": str(paths.FLAGS), "state": "loaded", "on": [k for k in keys if world["flags"].get(k) is True],
            "off": [k for k in keys if world["flags"].get(k) is False], "ignored": []}


def heroes(world):
    found = [{"id": i, "type": t, "exp": e, "level": lv, "items": 7, "equipped_ids": []} for i, t, e, lv in FIXTURE_HEROES]
    for name, (number, hero_id) in PREMIUM.items():
        if on(world, GAMEPLAY[1]) or number in world["save"]["earned"]:
            exp = world["save"]["exp"].get(hero_id, 0)
            found.append({"id": hero_id, "type": name, "exp": exp, "level": 1 + exp // 1000, "items": 5, "equipped_ids": []})
    return found


def snapshot(world):
    return {"scene": world["scene"], "gold": world["gold"], "crystal": 6, "teeth": 0, "finished_level": world["save"]["finished"],
            "common_items": world["items"], "common_ids": [1, 150, 153, 153, 232], "heroes": heroes(world), "flags": describe(world),
            "earned": sorted(world["save"]["earned"]), "hero_notice": world["notice"]}


def filters(world):
    swap, skip = on(world, GAMEPLAY[5]), (world["flags"] or {}).get(COMFORT[0])
    return {"deadForExp_true": not on(world, GAMEPLAY[3]), "mapDragFactor": 8 if on(world, COMFORT[2]) else 1,
            "raidIntroWait_5": 2.5 if on(world, COMFORT[3]) else 5, "partyExpRate_0_3": 0.6 if on(world, GAMEPLAY[0]) else 0.3,
            "repeatExpBonus_100_replay": 300 if on(world, GAMEPLAY[2]) else 100, "repeatExpBonus_100_first": 100,
            "areaClearFlasks": on(world, GAMEPLAY[4]), "resourceSwap": swap, "unlockAllHeroes": on(world, GAMEPLAY[1]),
            "earnRouteActive": not on(world, GAMEPLAY[1]), "skipTutorialSwitch": skip,
            "priceLabel_passthrough": "500 Gold" if swap else "$1.99"}


def hero_command(world, words):
    number, hero_id = PREMIUM[words[1]]
    if words[0] == "earn_premium":
        world["pending"] = world["pending"] or number not in world["save"]["earned"]
        world["save"]["earned"].add(number)
        return {"type": number, "id": hero_id, "present": True, "earned": True}
    before = world["save"]["exp"].get(hero_id, 0)
    world["save"]["exp"][hero_id] = before + int(words[2])
    return {"type": number, "id": hero_id, "before": before, "after": before + int(words[2]), "level": 1 + (before + int(words[2])) // 1000}


def move(world, words):
    """What a command does to the modelled game: scene, mission, notice, funds, items, progress."""
    name = words[0]
    if name in ("wait_scene", "load"):
        world["scene"] = world["mission"] if words[1] == "@mission" else words[1]
    elif name in ("map_start", "map_next"):
        world["mission"] = words[1] if name == "map_start" else "LevelForest2"
    elif name == "invoke" and words[2] == "ShowPendingHeroNotices" and world["pending"]:
        world["notice"], world["pending"] = "New character unlocked: You may now play with a new character.", False
    elif name == "buy":
        world["gold"], world["items"] = world["gold"] - 100, world["items"] + 1
    elif name == "victory":
        world["save"]["finished"] += 1


def step_state(world, words):
    """The state TestDriver records for one command (None when it records none)."""
    name = words[0]
    move(world, words)
    states = {"state": snapshot, "probe_filters": filters, "probe_double_click": lambda w: {"first": False, "second": not on(w, COMFORT[1])},
              "probe_carousel": lambda w: {"scene": w["scene"], "ChooseHeroMenu": 0, "SelectHeroSection": 0},
              "jit_selftest": lambda w: {"ok": True, "error": None, "before": 66245, "after": 66245, "reset": 66245},
              "probe_party_exp": lambda w: {"leaderExp": int(words[1]), "partyExp": int(int(words[1]) * (0.6 if on(w, GAMEPLAY[0]) else 0.3))},
              "probe_exp": lambda w: {"heroLevel": int(words[1]), "mobLevel": int(words[1]) + 2, "mobCount": 10, "getExp": 120,
                                      "fullExp": 360 if on(w, GAMEPLAY[2]) else 120, "ratio": 3 if on(w, GAMEPLAY[2]) else 1},
              "probe_available": lambda w: {t: on(w, GAMEPLAY[1]) for t in words[1:]}}
    if name in ("earn_premium", "grant_exp"):
        return hero_command(world, words)
    return states[name](world) if name in states else None


def boot_log(world, lines):
    line = describe(world)
    log = [f"[EEHFlags] source={line['source']} state={line['state']} on=[{','.join(line['on'])}] off=[{','.join(line['off'])}] ignored=[]"]
    if not on(world, GAMEPLAY[4]):
        log.append("[OfflinePatch] GrantAreaClearPotions: switch off (original: no area-clear flasks)")
    skip = (world["flags"] or {}).get(COMFORT[0])
    if skip is not False:   # absent: the skip_tutorial.flag marker decides (present in the game root)
        log.append("[OfflinePatch] SkipTutorial: HomeTutorialScript.Skip() invoked (tutorial skipped, " + ("switch on" if skip else "skip_tutorial.flag") + ")")
    return log + [f"[EEHTest] driver started: {len(lines)} lines"]


def model_run(path, flag_map, save=None):
    """(evaluate()'s verdict, the save after) for one scenario run modelled under flag_map (None = no file)."""
    meta, lines = scenario.parse(path), scenario.body(path)
    world = {"flags": flag_map, "scene": "Loading", "mission": None, "notice": None, "pending": False, "gold": 1594, "items": 5,
             "save": save or {"earned": set(), "exp": {}, "finished": 10}}
    steps, log = [], boot_log(world, lines)
    for n, line in enumerate(lines, 1):
        words = line.split()
        state = step_state(world, words)
        row = {"n": n, "cmd": line, "ok": True, "detail": "", "seconds": 0.1}
        if state is not None:
            row.update(label=(words[1] if len(words) > 1 else "state") if words[0] == "state" else words[0], state=state)
        steps.append(row)
    log.append("[EEHTest] scenario finished")
    used = {"spec": "model", "source": "model", "sha256": None, "flags": flag_map}
    proc = {"exited_by_itself_after_done_s": 0.5, "exit_code": "killed" if meta["end"] == "kill" else 0}
    return scenario.evaluate(meta, lines, steps, "\n".join(log), proc, used, True), world["save"]


# ============================================================================ check ==
def preset_maps():
    every = GAMEPLAY + COMFORT
    return {"custom": {k: True for k in every}, "faithful": {k: False for k in every},
            "faithful-gameplay": {k: k not in GAMEPLAY for k in every}, "qol-off": {k: k in GAMEPLAY for k in every}, "none": None}


def premium_save():
    return {"earned": set(), "exp": {}, "finished": 10}


def should_pass(name, own, preset, passed):
    """The twins pass only under their own preset; the premium runs (about "All heroes available" off) under their own
    and never under custom or none; an older scenario must pass under custom (other presets: either way)."""
    if name in ("faithful_flags", "custom_all_on", "qol_off_flags"):
        return preset == own
    if name in PHASE5:
        return passed if preset not in (own, "custom", "none") else preset == own
    return passed if preset != "custom" else True


def matrix_problems(name):
    path, maps, problems = scenario.find(name), preset_maps(), []
    own = scenario.parse(path)["flags"]
    for preset, flag_map in maps.items():
        save = premium_save() if name != "premium_probe" else {"earned": {5}, "exp": {4: 5000}, "finished": 10}
        verdict, _ = model_run(path, flag_map, save)
        should = should_pass(path.stem, own, preset, verdict["passed"])
        if verdict["passed"] != should:
            failed = [x["expr"][:90] for x in verdict["expectations"] if not x["ok"]] + [k for k, v in verdict["checks"].items() if not v]
            problems.append(f"{name} under {preset}: passed={verdict['passed']}, expected {should}; failing: {failed[:4]}")
    return problems


def blind_expectations(name):
    """Info: the expectations of a scenario that pass under EVERY preset (they check a precondition, not a switch)."""
    path, maps = scenario.find(name), preset_maps()
    save = premium_save() if path.stem != "premium_probe" else {"earned": {5}, "exp": {4: 5000}, "finished": 10}
    verdicts = [model_run(path, flag_map, {k: (set(v) if isinstance(v, set) else dict(v) if isinstance(v, dict) else v)
                                           for k, v in save.items()})[0] for flag_map in maps.values()]
    return [x["expr"][:100] for i, x in enumerate(verdicts[0]["expectations"]) if all(v["expectations"][i]["ok"] for v in verdicts)]


def evidence_problems():
    """flags_as_written must fail on a malformed, missing or different [EEHFlags] line."""
    maps, problems = preset_maps(), []
    used = {"spec": "custom", "source": "model", "sha256": None, "flags": maps["custom"]}
    good = logscan.flags_lines(boot_log({"flags": maps["custom"]}, ["quit"])[0])
    wrong = logscan.flags_lines(boot_log({"flags": maps["faithful"]}, ["quit"])[0])
    bad = logscan.flags_lines("[EEHFlags] source=C:\\a b\\eeh_flags.json state=malformed(not UTF-8) on=[] off=[] ignored=[]")
    for label, lines, expected in (("the written map", good, True), ("another map", wrong, False), ("malformed", bad, False),
                                   ("no line", [], False), ("two lines", good + good, False)):
        if flags.matches(used, lines)[0] is not expected:
            problems.append(f"flags.matches on {label}: {flags.matches(used, lines)}, expected {expected}")
    return problems


def chain_problems():
    maps, problems = preset_maps(), []
    first, save = model_run(scenario.find("premium_earn"), maps["faithful-gameplay"], premium_save())
    probe, _ = model_run(scenario.find("premium_probe"), maps["faithful-gameplay"], save)
    report = saveload.premium_compare(first["states"], probe["states"].get("boot", {}))
    problems += [] if first["passed"] and probe["passed"] and report["passed"] else [f"premium chain: {report['checks']}"]
    lost, _ = model_run(scenario.find("premium_probe"), maps["faithful-gameplay"], premium_save())
    if saveload.premium_compare(first["states"], lost["states"].get("boot", {}))["passed"]:
        problems.append("premium chain: passed with run 1's save lost")
    other = dict(save, exp={4: 1})
    drifted, _ = model_run(scenario.find("premium_probe"), maps["faithful-gameplay"], other)
    if saveload.premium_compare(first["states"], drifted["states"].get("boot", {}))["passed"]:
        problems.append("premium chain: passed with a different exp after the reload")
    return problems


def check(names):
    text, results = source_text(), {}
    for name in names:
        results[name] = lint(scenario.find(name), text) + matrix_problems(name)
    results["(flags evidence)"] = evidence_problems()
    results["(premium chain)"] = chain_problems()
    return results


def main():
    results = check(sys.argv[1:] or PHASE5 + OLDER)
    for name, problems in results.items():
        print(("PASS " if not problems else "FAIL ") + name)
        for p in problems:
            print("     " + p)
        if not name.startswith("(") and scenario.find(name).stem in PHASE5:
            for expr in blind_expectations(name):
                print("     info: passes under every preset (a precondition, not a switch): " + expr)
    print(json.dumps({"passed": not any(results.values()), "checked": list(results)}))
    return 0 if not any(results.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
