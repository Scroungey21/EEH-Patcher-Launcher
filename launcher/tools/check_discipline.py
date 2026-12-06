# FILE: launcher/tools/check_discipline.py
# WHAT: Dependency-free checker of the code-discipline contract in launcher/architecture-rules.json; prints ERROR and WARN lines and exits 1 on any ERROR.
# ROLE: tooling
# TALKS TO: launcher/architecture-rules.json, launcher/ARCHITECTURE.md
# EDIT HERE: a new rule is one check_<name> function plus one line in check_file; thresholds and patterns live in the JSON contract, not here.
# WHY LONG: one tool, about 17 independent rules that share one file walker and one report; splitting it would only scatter the shared parsing (the contract allows exactly this one tooling file).
#
# Usage:  python launcher/tools/check_discipline.py          check everything, exit 1 on any ERROR
#         python launcher/tools/check_discipline.py --map    print "path  WHAT" for every file, nothing else
#
# ERROR (exit 1): source file outside a role folder; undeclared .csproj/.props/.slnx/.py; missing header field, FILE or ROLE wrong; TALKS TO not equal to the
#   computed set or naming a missing file; import of a role the contract forbids, of a namespace no file declares, or a namespace of another role; banner missing,
#   duplicated or out of order, or two banners with nothing between them; in C#, the SETUP banner after the first code line, or the FUNCTIONS and RUN banners
#   outside the owned type's braces; more than one top-level type in a C# role file (one_owned_type_per_file); a "using" line after SETUP; a forbidden_by_role
#   pattern in the code; file or folder name not PascalCase/snake_case, with a banned or abbreviated word; .axaml with x:Class but no .axaml.cs (or the reverse);
#   Python that cannot be parsed; a module-level Python def outside the FUNCTIONS section; a mutable static field in a role listed in mutable_static_error_roles
#   (Rules); a non_role_files group naming an unknown check; ARCHITECTURE.md missing a file's full path or naming a path that does not exist (exact case).
# WARN (exit stays 0): function or property accessor over the line cap without WHY LONG above it; nesting deeper than the limit; C# function declared in SETUP;
#   mutable static field (other roles); file over the line cap without WHY LONG in its header.
# Role "relaxed" (Tests) skips banners, functions, size and forbidden patterns. Kinds: role files, plus every group of non_role_files in the contract (build,
#   tooling, bridge, smoke, docs), each checked with exactly the "checks" list the contract gives it.
#
# LIMITS (regular expressions, not a compiler; the checker can be fooled and can false-alarm):
# - C# comments, strings and char literals are blanked by one regex before any code rule runs. Raw strings, nested interpolation and #if branches are approximated.
# - C# functions are found by tracking braces: a function is a block opened under a type whose header has "name(" before any "=", or a get/set/init/add/remove
#   block of a property or event (named Property.get). Local functions, operators and lambdas are not measured on their own; expression-bodied members are measured
#   up to the first ";". Length counts non-blank code lines, header line through closing brace.
# - Top-level types are counted by keyword (class, struct, interface, enum, record, delegate) at brace depth 0, or 1 inside a block-scoped namespace.
# - Forbidden patterns run on the code with the spaces and line breaks around every "." removed, so "DateTime" + newline + ".UtcNow" is caught; a name split
#   any other way (an alias, "using static", a variable holding the type) is not. Patterns are matched against type and member names, not resolved symbols.
# - TALKS TO for .cs and .axaml is computed by "stem words": another file counts as talked to when its file name (without extension) appears as a whole word in this
#   file's code and its namespace is the own namespace, a parent of it, or one imported by "using"/"xmlns". Two more sources: in an .axaml.cs, the element type of
#   every x:Name in its paired .axaml whose field the code uses; in C#, a role file's name written inside a string literal (a file the code opens). An unrelated
#   word with the same spelling can add a false entry; reflection or dynamic lookup is invisible. Extra entries naming existing non-source files are allowed.
# - Imports are found from "using EEH...;" lines, fully qualified EEH.* names and AXAML "using:" xmlns; each maps to a role by the longest matching role namespace.
# - AXAML is read as text: comments are blanked, strings are kept. Banners and headers are XML comments. An .axaml with x:Class needs its .axaml.cs and the reverse.
# - Build files (csproj, slnx) have TALKS TO compared with their ProjectReference / Project Path entries and the .csproj paths they build through an MSBuild task. Python is measured with ast (header, banners, names, function length only).
# - File kinds other than .cs .axaml .csproj .props .slnx .py are ignored. ARCHITECTURE.md paths are checked by exact case against the disk.

# ===== 1. SETUP: imports, settings, connections, tools =====
import ast
import fnmatch
import json
import os
import re
import sys
from dataclasses import dataclass, field
from pathlib import Path

LAUNCHER_DIR = Path(__file__).resolve().parent.parent
REPO_DIR = LAUNCHER_DIR.parent
RULES_FILE = LAUNCHER_DIR / "architecture-rules.json"
ARCHITECTURE_FILE = LAUNCHER_DIR / "ARCHITECTURE.md"
ERROR = "ERROR"
WARN = "WARN"
SOURCE_ENDINGS = (".cs", ".axaml")
DECLARED_ENDINGS = (".csproj", ".props", ".slnx", ".py")
ROLE_CHECKS = ["header", "talks", "names", "imports", "pair"]
STRICT_ROLE_CHECKS = ["banners", "banner_places", "owned_types", "late_imports", "forbidden", "functions", "size"]
NOT_FUNCTION_NAMES = {"if", "for", "foreach", "while", "switch", "using", "lock", "catch", "fixed", "return", "new", "else", "when", "nameof", "typeof"}

FIELD_PATTERN = re.compile(r"^\s*(FILE|WHAT|ROLE|TALKS TO|EDIT HERE|WHY LONG|KEYS|SCALES BY):\s*(.*?)\s*$")
CSHARP_NOISE = re.compile(
    r'''//[^\n]*|/\*[\s\S]*?\*/|"""[\s\S]*?"""|@\$?"(?:[^"]|"")*"|\$@"(?:[^"]|"")*"|\$?"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*\'''')
XML_COMMENT = re.compile(r"<!--[\s\S]*?-->")
NAMESPACE_LINE = re.compile(r"^\s*namespace\s+([\w.]+)", re.M)
USING_LINE = re.compile(r"^\s*(?:global\s+)?using\s+(?:static\s+)?(?:\w+\s*=\s*)?(EEH(?:\.\w+)*)\s*;")
QUALIFIED_NAME = re.compile(r"\bEEH(?:\.\w+)+")
XMLNS_USING = re.compile(r'xmlns(?::\w+)?="(?:using|clr-namespace):(EEH[\w.]*)')
X_CLASS = re.compile(r'x:Class="([\w.]+)"')
# A project another build file links (ProjectReference, a solution's Project Path) or builds itself (a .csproj path relative to the build file, given to an
# MSBuild task through a property, as launcher/Core/EEH.Core.csproj does for IlPatcher and the helper).
PROJECT_LINK = re.compile(r'<ProjectReference\s+Include="([^"]+)"|<Project\s+Path="([^"]+)"|\$\(MSBuildThisFileDirectory\)([^<>;"$]+?\.csproj)')
ATTRIBUTE = re.compile(r"\[[^\[\]]*\]")
TYPE_HEADER = re.compile(r"^(?:\w+\s+)*?(?:class|struct|interface|enum|record|namespace)\b")
FUNCTION_HEADER = re.compile(r"^[^=()]*?\b(\w+)\s*(?:<[^()]*>)?\s*\(")
PROPERTY_HEADER = re.compile(r"^[^=(){};]*?\b(\w+)\s*$")
ACCESSOR_HEADER = re.compile(r"^(?:\w+\s+)*(get|set|init|add|remove)$")
TYPE_DECLARATION = re.compile(r"(?<![\w.])(class|struct|interface|enum|record|delegate)\s+(\w+)")
TYPE_KEYWORDS = {"class", "struct", "interface", "enum", "record", "delegate"}
X_NAME = re.compile(r"<(?:\w+:)?(\w+)\b[^<>]*?\bx:Name=\"(\w+)\"")
WORD_PARTS = re.compile(r"[A-Z]+(?![a-z])|[A-Z]?[a-z0-9]+")
CASE_PATTERNS = {
    "PascalCase": re.compile(r"^[A-Z][A-Za-z0-9]*$"),
    "snake_case": re.compile(r"^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$"),
}


@dataclass
class SourceFile:
    path: Path
    rel: str
    repo: str
    kind: str
    role: str
    text: str = ""
    lines: list = field(default_factory=list)
    code: str = ""
    code_lines: list = field(default_factory=list)
    header: dict = field(default_factory=dict)
    namespace: str = ""
    references: list = field(default_factory=list)
    talks: set = field(default_factory=set)
    banners: list = field(default_factory=list)


class Project:
    def __init__(self, rules):
        self.rules = rules
        self.files = []
        self.findings = []
        self.by_repo = {}
        self.namespaces = set()

    def add(self, repo, line, level, rule, message):
        self.findings.append((repo, line, level, rule, message))


# ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
# ----- reading and classifying files -----
def blank_out(match):
    return re.sub(r"[^\n]", " ", match.group())


def strip_code(text, suffix):
    if suffix == ".cs":
        return CSHARP_NOISE.sub(blank_out, text)
    if suffix == ".py":
        return text
    return XML_COMMENT.sub(blank_out, text)


def is_ignored(rel, rules):
    patterns = rules["non_role_files"]["ignored"]
    return any(fnmatch.fnmatchcase(rel, pattern.replace("**", "*")) for pattern in patterns)


def find_role(rel, rules):
    parent = rel.rsplit("/", 1)[0] if "/" in rel else ""
    best, best_length = None, -1
    for role, spec in rules["roles"].items():
        for folder in spec["folders"]:
            path = folder["path"]
            inside = parent == path or (folder["recursive"] and parent.startswith(path + "/"))
            if inside and len(path) > best_length:
                best, best_length = role, len(path)
    return best


def non_role_groups(rules):
    # Every group of non_role_files (a JSON object with "files"); "ignored" and the notes are not groups.
    return {name: spec for name, spec in rules["non_role_files"].items() if isinstance(spec, dict) and "files" in spec}


def classify(rel, rules):
    for kind, spec in non_role_groups(rules).items():
        if rel in spec["files"]:
            return kind, kind
    if rel.endswith(SOURCE_ENDINGS):
        role = find_role(rel, rules)
        return ("role", role) if role else ("stray", "")
    if rel.endswith(DECLARED_ENDINGS):
        return "stray", ""
    return None, ""


def role_of_namespace(dotted, rules):
    best, best_length = None, -1
    for role, spec in rules["roles"].items():
        for namespace in spec["namespaces"]:
            matches = dotted == namespace or dotted.startswith(namespace + ".")
            if matches and len(namespace) > best_length:
                best, best_length = role, len(namespace)
    return best


def stem_of(name):
    for ending in (".axaml.cs", ".axaml", ".cs"):
        if name.endswith(ending):
            return name[: -len(ending)]
    return name.rsplit(".", 1)[0] if "." in name else name


def header_lines(lines, suffix):
    if suffix in (".cs", ".py"):
        prefix = "//" if suffix == ".cs" else "#"
        block = []
        for number, text in enumerate(lines, 1):
            if text.startswith("#!") and number == 1:
                continue
            if not text.lstrip().startswith(prefix):
                break
            block.append((number, text.lstrip()[len(prefix):]))
        return block
    start = next((i for i, text in enumerate(lines) if text.strip() and not text.lstrip().startswith("<?xml")), None)
    if start is None or not lines[start].lstrip().startswith("<!--"):
        return []
    block = []
    for number in range(start + 1, len(lines) + 1):
        text = lines[number - 1].replace("<!--", "", 1) if number == start + 1 else lines[number - 1]
        if "-->" in text:
            block.append((number, text.split("-->")[0]))
            break
        block.append((number, text))
    return block


def read_header(lines, suffix):
    fields = {}
    for number, text in header_lines(lines, suffix):
        match = FIELD_PATTERN.match(text)
        if match:
            fields.setdefault(match.group(1), (match.group(2), number))
    return fields


def find_references(sf):
    found = []
    if sf.path.suffix == ".axaml":
        for number, text in enumerate(sf.code_lines, 1):
            found += [(number, dotted, True) for dotted in XMLNS_USING.findall(text)]
        return found
    for number, text in enumerate(sf.code_lines, 1):
        using = USING_LINE.match(text)
        if using:
            found.append((number, using.group(1), True))
        elif not NAMESPACE_LINE.match(text):
            found += [(number, dotted, False) for dotted in QUALIFIED_NAME.findall(text)]
    return found


def declared_namespace(sf):
    if sf.path.suffix == ".axaml":
        match = X_CLASS.search(sf.code)
        return match.group(1).rsplit(".", 1)[0] if match and "." in match.group(1) else ""
    match = NAMESPACE_LINE.search(sf.code) if sf.path.suffix == ".cs" else None
    return match.group(1) if match else ""


def load_file(path, rel, kind, role):
    sf = SourceFile(path, rel, f"{LAUNCHER_DIR.name}/{rel}", kind, role)
    if kind == "docs":
        return sf
    sf.text = path.read_text(encoding="utf-8-sig")
    sf.lines = sf.text.splitlines()
    sf.code = strip_code(sf.text, path.suffix)
    sf.code_lines = sf.code.splitlines()
    sf.header = read_header(sf.lines, path.suffix)
    sf.namespace = declared_namespace(sf)
    sf.references = find_references(sf)
    return sf


def collect_files(project):
    for folder, dirs, names in os.walk(LAUNCHER_DIR):
        rel_dir = Path(folder).relative_to(LAUNCHER_DIR).as_posix()
        prefix = "" if rel_dir == "." else rel_dir + "/"
        dirs[:] = [d for d in dirs if not d.startswith(".") and not is_ignored(f"{prefix}{d}/_", project.rules)]
        for name in names:
            rel = prefix + name
            kind, role = classify(rel, project.rules)
            if kind and not is_ignored(rel, project.rules):
                project.files.append(load_file(Path(folder) / name, rel, kind, role))
    project.by_repo = {sf.repo: sf for sf in project.files}
    project.namespaces = {sf.namespace for sf in project.files if sf.namespace}


# ----- computing what a file talks to -----
def repo_relative(path):
    return path.resolve().relative_to(REPO_DIR.resolve()).as_posix()


def build_talks(sf):
    found = set()
    for include, location, built in PROJECT_LINK.findall(sf.code):
        target = (sf.path.parent / (include or location or built).replace("\\", "/"))
        found.add(repo_relative(target))
    return found


def named_controls(sf, project):
    # A code-behind reaches controls through their x:Name fields: the element types of the paired .axaml whose field name this file uses.
    partner = project.by_repo.get(sf.repo[:-3]) if sf.repo.endswith(".axaml.cs") else None
    if partner is None:
        return set()
    return {kind for kind, name in X_NAME.findall(partner.code) if re.search(r"\b" + re.escape(name) + r"\b", sf.code)}


def string_literals(sf):
    # C# string literals of the raw text, joined: a file name written in a string (a file the code opens) counts as talked to.
    if sf.path.suffix != ".cs":
        return ""
    return " ".join(match.group() for match in CSHARP_NOISE.finditer(sf.text) if not match.group().startswith(("//", "/*", "'")))


def source_talks(sf, project):
    related = {sf.namespace} | {dotted for _, dotted, is_using in sf.references if is_using}
    parts = sf.namespace.split(".")
    related |= {".".join(parts[:count]) for count in range(1, len(parts))}
    partner = sf.repo + ".cs" if sf.path.suffix == ".axaml" else sf.repo[:-3] if sf.repo.endswith(".axaml.cs") else ""
    found = {partner} if partner in project.by_repo else set()
    controls, literals = named_controls(sf, project), string_literals(sf)
    for other in project.files:
        if other.kind != "role" or other is sf:
            continue
        stem = stem_of(other.path.name)
        word = re.compile(r"\b" + re.escape(stem) + r"\b")
        if other.namespace in related and word.search(sf.code):
            found.add(other.repo)
        elif sf.path.suffix == ".axaml" and other.path.suffix == ".axaml" and word.search(sf.code):
            found.add(other.repo)
        elif stem in controls or re.search(r"\b" + re.escape(other.path.name) + r"\b", literals):
            found.add(other.repo)
    return found


def compute_talks(project):
    for sf in project.files:
        if sf.kind == "build":
            sf.talks = build_talks(sf)
        elif sf.kind == "role":
            sf.talks = source_talks(sf, project)


def entries_of(value):
    if value.strip().lower() in ("", "nothing"):
        return []
    return [part.strip() for part in value.split(",") if part.strip()]


def resolve_entry(entry, project):
    folder = LAUNCHER_DIR.name
    for candidate in (entry, f"{folder}/{entry}", f"{folder}/tools/{entry}"):
        if (REPO_DIR / candidate).is_file():
            return candidate
    matches = [repo for repo in project.by_repo if repo.endswith("/" + entry)] if "/" not in entry else []
    return matches[0] if len(matches) == 1 else None


# ----- the checks -----
def check_header(sf, project):
    for name in project.rules["headers"]["required_fields"]:
        if name not in sf.header:
            project.add(sf.repo, 1, ERROR, "header", f"missing header field {name}")
    if "FILE" in sf.header and sf.header["FILE"][0] != sf.repo:
        project.add(sf.repo, sf.header["FILE"][1], ERROR, "header", f"FILE says {sf.header['FILE'][0]}, expected {sf.repo}")
    if "ROLE" in sf.header and sf.header["ROLE"][0] != sf.role:
        project.add(sf.repo, sf.header["ROLE"][1], ERROR, "header", f"ROLE says {sf.header['ROLE'][0]}, the folder gives {sf.role}")


def check_talks(sf, project):
    if "TALKS TO" not in sf.header:
        return
    value, line = sf.header["TALKS TO"]
    listed = set()
    for entry in entries_of(value):
        resolved = resolve_entry(entry, project)
        if resolved is None:
            project.add(sf.repo, line, ERROR, "talks-to", f"names {entry}, which does not exist")
        else:
            listed.add(resolved)
    if sf.path.suffix == ".py":
        return
    for repo in sorted(sf.talks - listed):
        project.add(sf.repo, line, ERROR, "talks-to", f"TALKS TO misses {repo}, which this file uses")
    for repo in sorted(listed - sf.talks):
        other = project.by_repo.get(repo)
        if sf.kind == "build" or (other is not None and other.kind == "role"):
            project.add(sf.repo, line, ERROR, "talks-to", f"TALKS TO names {repo}, which this file does not use")


def check_banners(sf, project):
    prefixes = [text.split(":")[0] + ":" for text in project.rules["banners"]["order"]]
    positions = []
    for prefix in prefixes:
        hits = [number for number, text in enumerate(sf.lines, 1) if prefix in text]
        if len(hits) != 1:
            project.add(sf.repo, hits[1] if len(hits) > 1 else 1, ERROR, "banners", f"banner '{prefix}' found {len(hits)} times, expected once")
            return
        positions.append(hits[0])
    sf.banners = positions
    if positions != sorted(positions):
        project.add(sf.repo, positions[0], ERROR, "banners", "banners are out of order (SETUP, FUNCTIONS, RUN)")
        return
    for before, after in zip(positions, positions[1:]):
        if not any(text.strip() for text in sf.lines[before:after - 1]):
            project.add(sf.repo, after, ERROR, "banners", "two banners with nothing between them; an empty section keeps a '(none: reason)' line")


def top_level_types(code):
    # (name, offset) of every type declared at file level: brace depth 0, or 1 inside a block-scoped namespace. Nested types and "where T : class" are skipped.
    namespace = NAMESPACE_LINE.search(code)
    base = 1 if namespace and code[namespace.end():].lstrip().startswith("{") else 0
    found = []
    for match in TYPE_DECLARATION.finditer(code):
        before = code[:match.start()]
        if match.group(2) in TYPE_KEYWORDS or before.rstrip().endswith((":", ",")):
            continue
        if before.count("{") - before.count("}") == base:
            found.append((match.group(2), match.start()))
    return found


def line_of(code, offset):
    return code.count("\n", 0, offset) + 1


def type_body_lines(code, offset):
    # First and last line of the braces of the type declared at offset, or None for a body-less declaration such as a positional record.
    opening = code.find("{", offset)
    if opening < 0 or ";" in code[offset:opening]:
        return None
    depth = 0
    for index in range(opening, len(code)):
        depth += {"{": 1, "}": -1}.get(code[index], 0)
        if depth == 0:
            return line_of(code, opening), line_of(code, index)
    return None


def check_banner_places(sf, project):
    # C# only: SETUP comes before the first code line, FUNCTIONS and RUN sit inside the one owned type (the contract's csharp_note).
    if len(sf.banners) != 3 or sf.path.suffix != ".cs":
        return
    first_code = next((number for number, text in enumerate(sf.code_lines, 1) if text.strip()), None)
    if first_code is not None and sf.banners[0] > first_code:
        project.add(sf.repo, sf.banners[0], ERROR, "banners", f"the SETUP banner comes after code (line {first_code}); it must open the file's code")
    types = top_level_types(sf.code)
    body = type_body_lines(sf.code, types[0][1]) if types else None
    if body is None or not all(body[0] < line < body[1] for line in sf.banners[1:]):
        project.add(sf.repo, sf.banners[1], ERROR, "banners", "the FUNCTIONS and RUN banners must sit inside the owned type's braces")


def check_owned_types(sf, project):
    if not project.rules["names"].get("one_owned_type_per_file") or sf.path.suffix != ".cs":
        return
    names = sorted({name for name, _ in top_level_types(sf.code)})
    if len(names) > 1:
        project.add(sf.repo, 1, ERROR, "owned-type", f"declares {len(names)} top-level types ({', '.join(names)}); one owned type per file")


def check_names(sf, project):
    names = project.rules["names"]
    stem = stem_of(sf.path.name)
    case = "snake_case" if sf.path.suffix == ".py" else "PascalCase" if sf.kind == "role" else None
    if case and not CASE_PATTERNS[case].match(stem):
        project.add(sf.repo, 1, ERROR, "names", f"file name {stem} is not {case}")
    allowed = {word.lower() for word in names["allowed_short_words"]}
    for word in WORD_PARTS.findall(stem):
        if word.lower() in names["banned_words"]:
            project.add(sf.repo, 1, ERROR, "names", f"banned word '{word}' in file name {sf.path.name}")
        elif len(word) < names["min_word_length"] and word.lower() not in allowed and not word.isdigit():
            project.add(sf.repo, 1, ERROR, "names", f"'{word}' in {sf.path.name} looks like an abbreviation; use a full word or list it in the contract")


def check_directory_names(project):
    names = project.rules["names"]
    allowed = {word.lower() for word in names["allowed_short_words"]}
    seen = set()
    for sf in project.files:
        parts = sf.rel.split("/")[:-1] if sf.kind == "role" else []
        for count in range(1, len(parts) + 1):
            folder = "/".join(parts[:count])
            if folder in seen:
                continue
            seen.add(folder)
            words = WORD_PARTS.findall(parts[count - 1])
            bad = not CASE_PATTERNS["PascalCase"].match(parts[count - 1])
            bad = bad or any(w.lower() in names["banned_words"] or (len(w) < names["min_word_length"] and w.lower() not in allowed) for w in words)
            if bad:
                project.add(f"{LAUNCHER_DIR.name}/{folder}", 1, ERROR, "names", "folder name is not PascalCase full words")


def check_imports(sf, project):
    rules = project.rules
    allowed = set(rules["roles"][sf.role]["may_import"]) | {sf.role}
    own_role = role_of_namespace(sf.namespace, rules) if sf.namespace else sf.role
    if own_role != sf.role:
        project.add(sf.repo, 1, ERROR, "imports", f"namespace {sf.namespace} belongs to role {own_role}, not {sf.role}")
    for number, dotted, is_using in sf.references:
        role = role_of_namespace(dotted, rules)
        if role and role not in allowed:
            project.add(sf.repo, number, ERROR, "imports", f"role {sf.role} may not import {dotted} (role {role})")
        known = dotted in project.namespaces or any(ns.startswith(dotted + ".") for ns in project.namespaces)
        if is_using and not known:
            project.add(sf.repo, number, ERROR, "imports", f"no file declares namespace {dotted}")
    for repo in sorted(sf.talks):
        other = project.by_repo[repo]
        if other.role not in allowed:
            project.add(sf.repo, 1, ERROR, "imports", f"role {sf.role} uses {repo} of role {other.role}, which the contract forbids")


def collapse_dots(code):
    # The code with the spaces and line breaks around every "." removed, so "DateTime" + newline + ".UtcNow" reads as one name; origins[i] is the source line of character i.
    pieces, origins, line = [], [], 1
    for match in re.finditer(r"\s*\.\s*|[^.]", code):
        piece = "." if "." in match.group() else match.group()
        pieces.append(piece)
        origins.extend([line] * len(piece))
        line += match.group().count("\n")
    return "".join(pieces), origins


def check_forbidden(sf, project):
    patterns = project.rules["forbidden_by_role"].get(sf.role, [])
    if sf.path.suffix != ".cs" or not patterns:
        return
    text, origins = collapse_dots(sf.code)
    reported = set()
    for pattern in patterns:
        for match in re.finditer(pattern, text):
            line = origins[match.start()]
            if line not in reported:
                reported.add(line)
                project.add(sf.repo, line, ERROR, "forbidden", f"role {sf.role} may not use {pattern}")


def check_pair(sf, project):
    if sf.path.suffix == ".axaml" and X_CLASS.search(sf.code) and sf.repo + ".cs" not in project.by_repo:
        project.add(sf.repo, 1, ERROR, "pair", "has x:Class but no .axaml.cs next to it")
    if sf.repo.endswith(".axaml.cs") and sf.repo[:-3] not in project.by_repo:
        project.add(sf.repo, 1, ERROR, "pair", "code-behind without its .axaml next to it")


def check_size(sf, project):
    limit = project.rules["limits"]["file_lines"]
    if len(sf.lines) > limit and "WHY LONG" not in sf.header:
        project.add(sf.repo, 1, WARN, "size", f"{len(sf.lines)} lines, over {limit}, with no WHY LONG in the header")


# ----- function finding -----
def function_name(header):
    match = FUNCTION_HEADER.match(header)
    return match.group(1) if match and match.group(1) not in NOT_FUNCTION_NAMES else ""


def open_block(header, stack):
    top = stack[-1]["kind"] if stack else "root"
    entry = {"kind": "block", "start": 0, "nesting": 0, "name": ""}
    accessor = ACCESSOR_HEADER.match(header)
    if TYPE_HEADER.match(header):
        entry["kind"] = "type"
    elif top == "type" and function_name(header):
        entry.update(kind="method", name=function_name(header))
    elif top == "type" and PROPERTY_HEADER.match(header):
        entry.update(kind="property", name=PROPERTY_HEADER.match(header).group(1))
    elif top == "property" and accessor:
        entry.update(kind="method", name=f"{stack[-1]['name']}.{accessor.group(1)}")
    methods = [i for i, item in enumerate(stack) if item["kind"] == "method"]
    if methods:
        stack[methods[-1]]["nesting"] = max(stack[methods[-1]]["nesting"], len(stack) - methods[-1])
    return entry


def close_statement(header, start, line, scan, top):
    if top != "type" or header.startswith("using"):
        return
    before, arrow, _ = header.partition("=>")
    if arrow and function_name(before):
        scan["functions"].append({"name": function_name(before), "start": start, "end": line, "nesting": 0})
    elif re.search(r"\bstatic\b", header) and not re.search(r"\b(const|readonly)\b|\(", header.split("=")[0]) and not arrow:
        scan["statics"].append(line)


def scan_csharp(code):
    scan = {"functions": [], "statics": []}
    stack, pending, start, line = [], "", 0, 1
    for char in code:
        if char not in "{};":
            if char.strip() and not pending.strip():
                start = line
            pending += char
            line += char == "\n"
            continue
        header = ATTRIBUTE.sub("", pending).strip()
        if char == "{":
            entry = open_block(header, stack)
            entry["start"] = start
            stack.append(entry)
        elif char == "}" and stack:
            closed = stack.pop()
            if closed["kind"] == "method":
                scan["functions"].append({**closed, "end": line})
        elif char == ";":
            close_statement(header, start, line, scan, stack[-1]["kind"] if stack else "root")
        pending = ""
    return scan


def python_functions(sf, project):
    try:
        tree = ast.parse(sf.text)
    except SyntaxError as problem:
        project.add(sf.repo, problem.lineno or 1, ERROR, "syntax", f"cannot parse: {problem.msg}")
        return []
    return [{"name": n.name, "start": n.lineno, "end": n.end_lineno, "nesting": 0}
            for n in ast.walk(tree) if isinstance(n, (ast.FunctionDef, ast.AsyncFunctionDef))]


def code_line_count(sf, function):
    lines = sf.code_lines if sf.path.suffix == ".cs" else sf.lines
    body = lines[function["start"] - 1: function["end"]]
    return sum(1 for text in body if text.strip() and not text.strip().startswith("#"))


def check_functions(sf, project):
    limits = project.rules["limits"]
    if sf.path.suffix not in (".cs", ".py"):
        return
    scan = scan_csharp(sf.code) if sf.path.suffix == ".cs" else {"functions": python_functions(sf, project), "statics": []}
    for function in scan["functions"]:
        above = sf.lines[max(0, function["start"] - 4): function["start"] - 1]
        length = code_line_count(sf, function)
        if length > limits["function_lines"] and not any("WHY LONG:" in text for text in above):
            project.add(sf.repo, function["start"], WARN, "function", f"{function['name']} is {length} lines, over {limits['function_lines']}, with no WHY LONG above it")
        if function["nesting"] > limits["nesting_depth"]:
            project.add(sf.repo, function["start"], WARN, "function", f"{function['name']} nests {function['nesting']} levels, over {limits['nesting_depth']}")
        if sf.banners and function["start"] < sf.banners[1] and sf.path.suffix == ".cs":
            project.add(sf.repo, function["start"], WARN, "function", f"{function['name']} sits in SETUP; functions belong under FUNCTIONS or RUN")
    level = ERROR if sf.role in project.rules.get("mutable_static_error_roles", []) else WARN
    for line in scan["statics"]:
        project.add(sf.repo, line, level, "state", "mutable static field; keep state out of module level")
    if sf.path.suffix == ".py":
        check_python_placement(sf, project)


def check_python_placement(sf, project):
    # Python has no forced class wrapper, so the rule is exact: every module-level def sits between the FUNCTIONS and RUN banners (RUN holds only the call).
    # Methods of a class are judged by their class's place. Requires the banners (found by check_banners, which runs first).
    if len(sf.banners) != 3:
        return
    try:
        tree = ast.parse(sf.text)
    except SyntaxError:
        return
    for node in tree.body:
        if isinstance(node, (ast.FunctionDef, ast.AsyncFunctionDef)) and not sf.banners[1] < node.lineno < sf.banners[2]:
            project.add(sf.repo, node.lineno, ERROR, "function", f"{node.name} sits outside the FUNCTIONS section; only the call belongs under RUN")


def check_late_imports(sf, project):
    if len(sf.banners) != 3:
        return
    for number, text in enumerate(sf.code_lines, 1):
        if re.match(r"using\s+[\w.=\s]+;", text) and number > sf.banners[1]:
            project.add(sf.repo, number, ERROR, "banners", "an import appears after the SETUP section")


RUNNERS = {"header": check_header, "talks": check_talks, "names": check_names, "imports": check_imports, "pair": check_pair,
           "banners": check_banners, "banner_places": check_banner_places, "owned_types": check_owned_types,
           "late_imports": check_late_imports, "forbidden": check_forbidden, "functions": check_functions, "size": check_size}


def checks_for(sf, project):
    # Role files: the fixed role checks (fewer for a relaxed role). Every other group: exactly its "checks" list in the contract, in the order of RUNNERS.
    if sf.kind == "role":
        relaxed = project.rules["roles"][sf.role].get("relaxed", False)
        return ROLE_CHECKS if relaxed else ROLE_CHECKS + STRICT_ROLE_CHECKS
    listed = non_role_groups(project.rules)[sf.kind].get("checks", []) if sf.kind in non_role_groups(project.rules) else []
    return [name for name in RUNNERS if name in listed]


def check_contract_checks(project):
    # A group's "checks" may name only checks this file runs, so a typo cannot drop a check without anyone noticing.
    for kind, spec in non_role_groups(project.rules).items():
        for name in spec.get("checks", []):
            if name not in RUNNERS or name in ("imports", "pair", "banner_places", "owned_types", "late_imports", "forbidden"):
                project.add(f"{LAUNCHER_DIR.name}/{RULES_FILE.name}", 1, ERROR, "contract", f"non_role_files.{kind}.checks names an unknown check '{name}'")


def check_file(sf, project):
    for name in checks_for(sf, project):
        RUNNERS[name](sf, project)


def check_strays(project):
    for sf in project.files:
        if sf.kind == "stray" and sf.path.suffix in SOURCE_ENDINGS:
            project.add(sf.repo, 1, ERROR, "role", "source file is outside every role folder (or deeper than the contract allows)")
        elif sf.kind == "stray":
            project.add(sf.repo, 1, ERROR, "role", "file kind is not declared in architecture-rules.json non_role_files")


# ----- the ARCHITECTURE.md map -----
def exists_exact(repo_path):
    here = REPO_DIR
    for part in [p for p in repo_path.split("/") if p]:
        if part not in os.listdir(here):
            return False
        here = here / part
    return True


def check_architecture_doc(project):
    doc = f"{LAUNCHER_DIR.name}/{ARCHITECTURE_FILE.name}"
    if not ARCHITECTURE_FILE.is_file():
        project.add(doc, 1, ERROR, "map", "ARCHITECTURE.md is missing")
        return
    mentioned = set()
    prefix = re.escape(LAUNCHER_DIR.name)
    for number, text in enumerate(ARCHITECTURE_FILE.read_text(encoding="utf-8-sig").splitlines(), 1):
        for span in re.findall(r"`([^`]+)`", text):
            if "<" in span or "*" in span:
                continue
            for path in re.findall(prefix + r"/[\w.\-/]*", span):
                mentioned.add(path.rstrip("/"))
                if not exists_exact(path):
                    project.add(doc, number, ERROR, "map", f"names {path}, which does not exist (exact case)")
    for sf in project.files:
        if sf.repo not in mentioned:
            project.add(doc, 1, ERROR, "map", f"does not list the full path {sf.repo}")


# ----- output -----
def print_map(project):
    for sf in sorted(project.files, key=lambda item: item.repo):
        what = sf.header.get("WHAT", ("(no WHAT)", 0))[0] if sf.kind != "docs" else "(documentation)"
        print(f"{sf.repo}  {what}")


def print_findings(project):
    ordered = sorted(project.findings, key=lambda item: (item[0], item[1], item[2]))
    for repo, line, level, rule, message in ordered:
        print(f"{repo}:{line}: {level} [{rule}] {message}")
    errors = sum(1 for item in ordered if item[2] == ERROR)
    print(f"checked {len(project.files)} files: {errors} errors, {len(ordered) - errors} warnings")
    return 1 if errors else 0


def build_project():
    rules = json.loads(RULES_FILE.read_text(encoding="utf-8-sig"))
    project = Project(rules)
    collect_files(project)
    compute_talks(project)
    return project


def main(arguments):
    if any(argument not in ("--map",) for argument in arguments):
        print("usage: check_discipline.py [--map]")
        return 2
    project = build_project()
    if arguments:
        print_map(project)
        return 0
    check_strays(project)
    check_contract_checks(project)
    for sf in project.files:
        check_file(sf, project)
    check_directory_names(project)
    check_architecture_doc(project)
    return print_findings(project)


# ===== 3. RUN: what executes when this file is used =====
if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
