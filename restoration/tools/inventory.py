"""Build the master inventory of game content + functionality.

    python inventory.py          -> restoration/data/inventory.json + docs/INVENTORY.md

Sources (all read-only): epic_Data/mainData BuildSettings (scene list), the decompiled
Assembly-CSharp enums (heroes, quests, NPCs, dungeons, raids, shop items...), the local-server
handler switch (OfflineHelper/Handlers.cs), the latest patcher report, and data/systems.json.
Status comes only from data/results.jsonl (see eeh/ledger.py) and data/status_notes.json
(documented, evidence-backed decisions such as "unavailable offline").
"""
import json
import re
from pathlib import Path

from eeh import ledger, paths

STATUSES = ["untested", "working", "broken", "blocked", "partial", "modified", "unavailable"]

MENU_SCENES = {"Intro", "Loading", "MainMenu", "Tutorial", "HomeScene", "MapScene"}

# From ElementsEpicHeroes_LocalServer_Design.md section 10 (call-site analysis): ops whose
# callers are replaced wholesale by IL patches, and raw Photon room primitives.
BYPASSED_OPS = {"BuyItem", "FinishLevel", "UserInfo", "UserHeroes", "GetClientData",
                "UpdateClientData", "Registrate", "Authenticate"}
PHOTON_PRIMITIVES = {"Join", "Leave", "RaiseEvent", "SetProperties", "GetProperties", "Ping",
                     "ChangeGroups", "JoinLobby", "LeaveLobby", "CreateGame", "JoinGame",
                     "JoinRandomGame", "DebugGame", "FiendFriends", "JoinRecommendCastleGame"}

ENUMS = {  # enum name -> (inventory kind, benchmark category)
    "HeroType": ("hero", "core"),
    "LocalQuests": ("local_quest", "quests"),
    "NpcType": ("npc", "quests"),
    "AchievementId": ("achievement", "quests"),
    "DungeonType": ("dungeon", "content"),
    "RaidType": ("raid", "content"),
    "MissionType": ("mission_type", "content"),
    "ResourcesShopItemType": ("shop_item", "economy"),
    "RealMoneyPurchase": ("real_money_purchase", "economy"),
}
SKIP_MEMBERS = {"Any", "None", "Invalid", "CastleNpcStart"}


def parse_enum(src: str, name: str):
    m = re.search(r"public enum " + name + r"\b[^{]*\{(?P<body>[^}]*)\}", src)
    if not m:
        return []
    members = []
    for part in m["body"].split(","):
        part = re.sub(r"\[[^\]]*\]", "", part).strip()
        if part:
            members.append(part.split("=")[0].strip())
    return members


def scenes():
    import UnityPy
    env = UnityPy.load(str(paths.DATA / "mainData"))
    for o in env.objects:
        if o.type.name == "BuildSettings":
            return [Path(s).stem for s in o.read_typetree()["levels"]]
    return []


def op_implementations():
    impl = {}
    for f in (paths.GAME / "OfflineHelper").glob("Handlers*.cs"):
        for m in re.finditer(r'case "(\w+)":\s*return\s+(\w+(?:\.\w+)?)\(', f.read_text(encoding="utf-8")):
            impl[m[1]] = "stub" if m[2].startswith("HandlerResult") else "handler"
    return impl


def build():
    src = paths.DECOMPILED.read_text(encoding="utf-8", errors="replace")
    items = []

    def add(id_, kind, category, name, **extra):
        items.append({"id": id_, "kind": kind, "category": category, "name": name, **extra})

    for i, s in enumerate(scenes()):
        add(f"scene:{s}", "scene", "core" if s in MENU_SCENES else "content", s, build_index=i)

    impl = op_implementations()
    for op in parse_enum(src, "CustomOperationCode"):
        how = impl.get(op) or ("bypassed" if op in BYPASSED_OPS else
                               "photon_primitive" if op in PHOTON_PRIMITIVES else "unhandled")
        add(f"op:{op}", "server_op", "offline", op, implementation=how)

    for enum, (kind, cat) in ENUMS.items():
        for member in parse_enum(src, enum):
            if member not in SKIP_MEMBERS:
                add(f"{kind}:{member}", kind, cat, member)

    report = paths.STAGING / "patch_report.json"
    if report.exists():
        for p in json.loads(report.read_text(encoding="utf-8-sig"))["patches"]:
            add(f"patch:{p['name']}", "patch", "patch_integrity", p["name"],
                patch_status=p["status"], changed_methods=p["changedMethods"])

    for s in json.loads((paths.DATA_DIR / "systems.json").read_text(encoding="utf-8-sig"))["items"]:
        add(s["id"], "system", s["category"], s["name"])

    # status from evidence only
    notes_file = paths.DATA_DIR / "status_notes.json"
    notes = json.loads(notes_file.read_text(encoding="utf-8-sig")) if notes_file.exists() else {}
    latest = ledger.latest_by_item()
    for it in items:
        row = latest.get(it["id"])
        note = notes.get(it["id"])
        if row:
            it["status"] = "working" if row["passed"] else "broken"
            it["evidence"] = {"test": row["test"], "run": row["run"], "time": row["time"]}
            if note and note.get("scope"):        # what the passing test did NOT exercise
                it["evidence"]["scope"] = note["scope"]
                if row["passed"] and note.get("cap") == "partial":
                    it["status"] = "partial"      # held below 'working' until the gap is tested
        elif note:
            it["status"] = note["status"]
            it["evidence"] = {"note": note["reason"]}
        else:
            it["status"] = "untested"
    return items


def write(items):
    paths.DATA_DIR.mkdir(parents=True, exist_ok=True)
    (paths.DATA_DIR / "inventory.json").write_text(json.dumps(items, indent=1))
    from collections import Counter, defaultdict
    by_kind = defaultdict(Counter)
    for it in items:
        by_kind[it["kind"]][it["status"]] += 1
    lines = ["# Master inventory (generated - do not edit)", "",
             "Regenerate with `python restoration/tools/inventory.py`. Status comes only from "
             "`data/results.jsonl` (automated tests) and `data/status_notes.json` (documented decisions).", "",
             "| Kind | Total | " + " | ".join(STATUSES) + " |", "|---|---|" + "---|" * len(STATUSES)]
    for kind, c in sorted(by_kind.items()):
        lines.append(f"| {kind} | {sum(c.values())} | " + " | ".join(str(c.get(s, 0)) for s in STATUSES) + " |")
    lines += ["", "## Items", "", "| ID | Category | Status | Detail |", "|---|---|---|---|"]
    for it in items:
        detail = it.get("implementation") or it.get("patch_status") or it.get("evidence", {}).get("scope", "")
        lines.append(f"| `{it['id']}` | {it['category']} | {it['status']} | {detail} |")
    paths.DOCS.mkdir(parents=True, exist_ok=True)
    (paths.DOCS / "INVENTORY.md").write_text("\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    items = build()
    write(items)
    from collections import Counter
    print(len(items), "items;", dict(Counter(i["kind"] for i in items)))
    print("ops:", dict(Counter(i.get("implementation") for i in items if i["kind"] == "server_op")))

