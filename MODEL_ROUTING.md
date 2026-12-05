# Agent models (routing table)

Decided by the user on 2026-12-05: budget "Balanced", big review "Opus, high", escalation "Yes, and report it", visual judging "Sonnet routine, Opus final". A per-job instruction from the user wins over this table.

| Task type | What it covers here | Model, effort |
|---|---|---|
| Architecture and hard code | IL patches (Cecil), local-server handlers, save/load integrity logic, test driver | opus, high |
| Planning and design concepts | Launcher concept, build prompts, restoration plans | opus, medium |
| Release review, and its fix | The one full review of a finished build (patch release, launcher) | opus, high |
| Final design review | Final judgment of the launcher GUI's look | opus, medium |
| Routine code | Harness scripts, small features, mechanical edits, test writing | sonnet, high |
| Testing and documenting | Running scenarios, recording evidence, writing it up | sonnet, high |
| Verification and routine visual checks | Re-checking a fix, reading screenshots, confirming numbers | sonnet, high |
| Research and discovery | Web/repo research, decompiled-code search | sonnet, high |
| Writing and editing docs | Handoffs, READMEs, changelogs | sonnet, medium |
| Shell, fetching and monitoring | Cloning repos, running scripts, polling logs | sonnet, medium |
| Trivial lookups | One-file reads, formatting, counting | haiku, low |

Waiting and polling (long game runs, builds, downloads) use no agent: a background shell.

Escalation: Claude may step a struggling stage up one tier on its own (effort first, then model) and says so in the report.
