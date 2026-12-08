#!/usr/bin/env python3
"""Make the generated maps in docs/generated/ from the repository itself, so agents can look things up there
instead of reading the sources. Nothing in docs/generated/ is edited by hand.

  python3 tools/gen-docs.py           write docs/generated/*.md
  python3 tools/gen-docs.py --check   exit 1 (and name the files) when a generated file is out of date

Files made:
  docs/generated/game-members.md  every game member the mod hooks, patches as a rule or looks up by name, grouped by
                                  game subsystem, with the feature switch that owns it and what breaks without it
                                  (read from hooks/hooks-<version>.txt, itself made by tools/hook-inventory)
  docs/generated/codemap.md       every source file: lines, what it is (its first doc comment), its test suite and
                                  its game part
  docs/generated/features.md      every feature switch (src/Session.cs FeatureSwitches): default, both copies, what it does

Only the standard library; runs with any Python 3.6+.
"""
import glob
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "docs", "generated")
HEADER = "<!-- Made by tools/gen-docs.py from the repository; do not edit by hand. Rerun it after a change. -->\n\n"

# Game subsystem of a hooked member, by the first rule that matches its full name. Order matters.
SUBSYSTEMS = [
    ("Turn-based combat", ["TurnBased."]),
    ("Kingdom", ["Kingmaker.Kingdom", "Kingmaker.UI.Kingdom", "EnterKingdomArea", "Capital."]),
    ("Saves and loading", ["Persistence.", "SaveInjector", "Kingmaker.Game::LoadGame", "Kingmaker.Game::SaveGame",
                           "Kingmaker.Game::QuickSave", "Kingmaker.Game::QuickLoad"]),
    ("Areas, travel, world map, dungeon", ["Kingmaker.Globalmap", "GlobalMap", "LocationRevealController",
                                           "TeleportParty", "Dungeon.Actions", "Kingmaker.Game::LoadArea",
                                           "Kingmaker.Game::Teleport"]),
    ("Rest and camp", ["Controllers.Rest", "RestInteraction"]),
    ("Dice and randomness", ["RulebookEvent+Dice", "UnityEngine.Random", "RuleRollDice", "RuleInitiativeRoll",
                             "RandomAction", "RandomPartyUnit"]),
    ("Story: dialog, cutscenes, quests, scripted actions",
     ["Cutscenes", "Dialog", "ShowMessageBox", "QuestSystem", "TimedQuest", "ElementsSystem",
      "Designers.EventConditionActionSystem", "GameOver"]),
    ("Items, loot, vendors, DLC", ["Kingmaker.Items", "LootComponent", "UI.Loot", "UI.Vendor", "CopyItem", "DlcRoot",
                                   "AddLoot", "RuleIdentifyItem", "MechanicActionBarSlotItem"]),
    ("Party, level-up, companions", ["Kingmaker.Player:", "UI.Group", "LevelUp", "UnitProgressionData",
                                     "ImportableCompanion", "RecruitInactive"]),
    ("Spells, abilities, buffs, area effects", ["UnitLogic.Mechanics", "Designers.Mechanics", "AreaEffectEntityData",
                                                "Buffs.", "Spellbook", "ActivatableAbilit", "UnitUseAbility",
                                                "MirrorImage", "RuleSystem.Rules.Abilities", "RuleApplyBuff",
                                                "Metamagic", "RuleDispelMagic", "RuleSummonUnit", "MechanicActionBarSlot",
                                                "ClickWithSelectedAbility"]),
    ("Rules: attacks, damage, checks, stealth", ["Kingmaker.RuleSystem"]),
    ("Units: orders, life, AI, conditions", ["Controllers.Units", "UnitCommands", "UnitEntityData", "Brain",
                                             "EntityCreation", "UnitPartInteractions", "SelectionManager",
                                             "PartyPerception", "UnitDescriptor"]),
    ("Map objects and traps", ["View.MapObjects", "InteractiveObjectOvertip"]),
    ("UI, pause, game modes, logs", ["Kingmaker.UI", "AutoPause", "Unpause", "GameModes", "Inspect", "Kingmaker.Game::"]),
    ("Platform (Steam, Unity Mod Manager)", ["SteamManager", "UnityModManager"]),
]
KINDS = {"H": "hook", "A": "rule hook", "R": "lookup", "S": "self"}


def subsystem(target):
    for name, keys in SUBSYSTEMS:
        if any(k in target for k in keys):
            return name
    return "Other"


def short(target):
    """Kingmaker.Controllers.Rest.RestController::Start(Kingmaker.View.MapObjects.CampPlaceView) -> RestController::Start(CampPlaceView)"""
    m = re.match(r"^([^:(]+)(?:::([^(]*))?(?:\((.*)\))?$", target)
    if not m:
        return target
    typ, member, params = m.group(1), m.group(2), m.group(3)
    t = typ.split(".")[-1]
    s = t if member is None else t + "::" + member
    if params is not None:
        ps = [re.sub(r"[\w.]+\.(\w+)", r"\1", p) for p in params.split(",")] if params else []
        s += "(" + ", ".join(ps) + ")"
    return s


def game_members():
    lists = sorted(glob.glob(os.path.join(ROOT, "hooks", "hooks-*.txt")))
    if not lists:
        return None
    path = lists[-1]
    rows, version = [], "?"
    with open(path, encoding="utf-8") as f:
        for line in f:
            parts = line.rstrip("\n").split("\t")
            if parts[0] == "game" and len(parts) > 1:
                version = parts[1]
            if parts[0] not in ("H", "A", "R") or len(parts) < 3:
                continue
            kv = dict(p.split("=", 1) for p in parts[3:] if "=" in p)
            src = kv.get("src", "")
            handler = ""
            m = re.search(r"\) (\S+?)/(\S*)\s*$", src) or re.search(r"\) (\S+?)/(\S*)", src)
            if parts[0] == "H" and m:
                handler = " / ".join(x for x in (m.group(1), m.group(2)) if x and x != "NothingPrefix")
            rows.append((subsystem(parts[2]), parts[0], parts[1], parts[2], kv.get("label", ""), handler))
    out = [HEADER, "# Game members the mod touches, by subsystem (game %s)\n\n" % version,
           "Read this before opening decompiled game code: it names each member the mod hooks, patches as a rule or\n",
           "looks up by reflection, which feature switch owns it, and what goes wrong without it. What the game does\n",
           "at these points is summarised in `docs/game/README.md`. Source: `%s`; `tools/hook-inventory/inventory.txt`\n"
           % os.path.relpath(path, ROOT),
           "gives the line in `src/Main.cs` or `src/Game/` that installs each hook.\n\n",
           "Kinds: **hook** = Harmony prefix/postfix (handlers named), **rule hook** = `OnTrigger` of a rule patched by\n",
           "the client-autonomy log, **lookup** = a member read or called by name through reflection.\n\n"]
    groups = {}
    for r in rows:
        groups.setdefault(r[0], []).append(r)
    order = [n for n, _ in SUBSYSTEMS] + ["Other"]
    out.append("| Subsystem | hooks | rule hooks | lookups |\n|---|---|---|---|\n")
    for g in order:
        if g in groups:
            rs = groups[g]
            out.append("| [%s](#%s) | %d | %d | %d |\n" % (g, anchor(g), sum(1 for r in rs if r[1] == "H"),
                                                         sum(1 for r in rs if r[1] == "A"), sum(1 for r in rs if r[1] == "R")))
    for g in order:
        if g not in groups:
            continue
        out.append("\n## %s\n\n| kind | switch | member | what it is for | handler |\n|---|---|---|---|---|\n" % g)
        seen = set()
        for _, kind, owner, target, label, handler in sorted(groups[g], key=lambda r: (r[1] != "H", r[3], r[2])):
            key = (kind, owner, target, handler)
            if key in seen:
                continue
            seen.add(key)
            if kind == "A":
                label = "client-autonomy log (report only)"
            out.append("| %s | %s | `%s` | %s | %s |\n" % (KINDS[kind], owner, short(target), cell(label), cell(handler)))
    return "".join(out)


def anchor(s):
    return re.sub(r"[^a-z0-9 -]", "", s.lower()).replace(" ", "-")


def cell(s):
    return s.replace("|", "\\|")


def first_comment(path):
    """The file's own description: the first comment block that names a thread, an issue or a GameBridge part,
    else the first doc comment, as one line of at most ~240 characters."""
    with open(path, encoding="utf-8-sig") as f:
        lines = f.read().split("\n")[:80]
    blocks, cur = [], []
    for ln in lines:
        s = ln.strip()
        if s.startswith("///") or (s.startswith("//") and not s.startswith("//#")):
            cur.append(re.sub(r"^///?\s?", "", s))
        else:
            if cur:
                blocks.append(cur)
            cur = []
    if cur:
        blocks.append(cur)
    texts = []
    for b in blocks:
        t = " ".join(b)
        t = re.sub(r"</?(summary|c|see|para|remarks)[^>]*>", "", t)
        t = re.sub(r"\s+", " ", t).strip()
        if t and not t.startswith("<auto-generated"):
            texts.append(t)
    if not texts:
        return ""
    pick = next((t for t in texts if re.search(r"Thread \"|issue #|Part of GameBridge|#\d+", t) and len(t) > 60), texts[0])
    if len(pick) > 240:
        cut = pick[:240]
        dot = max(cut.rfind(". "), cut.rfind("; "))
        pick = (cut[:dot + 1] if dot > 80 else cut.rstrip() + "...")
    return pick


NOTE = re.compile(r"^\s*//.*(2\.1\.7b|\bIL\b|[Ww]hat the game does)")


def game_notes(path, most=4):
    """Line numbers of comment lines that describe the game's own behaviour, at most `most`, at least 15 apart."""
    found = []
    with open(path, encoding="utf-8-sig") as f:
        for i, ln in enumerate(f, 1):
            if NOTE.match(ln) and (not found or i - found[-1] >= 15):
                found.append(i)
                if len(found) == most:
                    break
    return found


def count_lines(path):
    with open(path, encoding="utf-8-sig") as f:
        return sum(1 for _ in f)


def codemap():
    def rel(p):
        return os.path.relpath(p, ROOT).replace(os.sep, "/")
    src = sorted(glob.glob(os.path.join(ROOT, "src", "*.cs")))
    net = sorted(glob.glob(os.path.join(ROOT, "src", "Net", "*.cs")))
    game = sorted(glob.glob(os.path.join(ROOT, "src", "Game", "*.cs")))
    tests = {os.path.basename(p)[:-len("Test.cs")].lower(): rel(p) for p in glob.glob(os.path.join(ROOT, "tests", "*Test.cs"))}
    parts = {}
    src_lower = {n.lower() for n in os.listdir(os.path.join(ROOT, "src"))}
    # Case-insensitive, as on the owner's Mac, so the table is the same when made on Linux (GameBridge.BotMap -> src/Botmap.cs).
    rule_exists = lambda r: os.path.basename(r).lower() in src_lower
    for p in game:
        b = os.path.basename(p)
        if b.startswith("GameBridge.") and b.count(".") == 2:
            parts[b.split(".")[1].lower()] = rel(p)
    out = [HEADER, "# Code map\n\n",
           "One line per source file: size, what it is (its first doc comment), its suite and its game part. Use it to\n",
           "pick the one file to open. For a big file run `python3 tools/outline.py <file>` and read only the lines\n",
           "you need. Game-free files (`src/*.cs`, `src/Net/`) carry the rules and are tested without the game;\n",
           "`src/Game/` and `src/Main.cs` touch the game.\n\n"]
    total = sum(count_lines(p) for p in src + net + game)
    out.append("%d files, %d lines in `src/`.\n\n" % (len(src + net + game), total))
    out.append("## Game-free rules (`src/`, `src/Net/`)\n\n| file | lines | suite | game part | what it is |\n|---|---|---|---|---|\n")
    for p in src + net:
        name = os.path.basename(p)[:-3]
        out.append("| `%s` | %d | %s | %s | %s |\n" % (rel(p), count_lines(p), "`%s`" % tests[name.lower()] if name.lower() in tests else "",
                                                     "`%s`" % parts[name.lower()] if name.lower() in parts else "", cell(first_comment(p))))
    out.append("\n## Game side (`src/Game/`)\n\n\"game notes at\" = the first comment lines that say what the game itself does (they name 2.1.7b,\n"
               "the IL or \"what the game does\"): read those lines before opening decompiled game code.\n\n"
               "| file | lines | rule file | game notes at | what it is |\n|---|---|---|---|---|\n")
    src_lower = {n.lower() for n in os.listdir(os.path.join(ROOT, "src"))}
    # Case-insensitive, as on the owner's Mac, so the table is the same when made on Linux (GameBridge.BotMap -> src/Botmap.cs).
    rule_exists = lambda r: os.path.basename(r).lower() in src_lower
    for p in game:
        b = os.path.basename(p)
        part = b.split(".")[1] if b.count(".") == 2 else ""
        rule = "src/%s.cs" % part
        notes = game_notes(p)
        out.append("| `%s` | %d | %s | %s | %s |\n" % (rel(p), count_lines(p), "`%s`" % rule if part and rule_exists(rule) else "",
                                                    ", ".join(str(n) for n in notes), cell(first_comment(p))))
    others = sorted(set(tests.values()) - {"tests/%sTest.cs" % os.path.basename(p)[:-3] for p in src + net})
    out.append("\n## Suites without a rule file of the same name\n\n" + "".join("- `%s` (%d lines)\n" % (t, count_lines(os.path.join(ROOT, t))) for t in others))
    return "".join(out)


def features():
    path = os.path.join(ROOT, "src", "Session.cs")
    with open(path, encoding="utf-8-sig") as f:
        text = f.read()
    start = text.find("public static class FeatureSwitches")
    if start < 0:
        return None
    body = text[start:]
    consts = {}
    for m in re.finditer(r"public const string ([^;]+);", body):
        for cm in re.finditer(r"(\w+)\s*=\s*\"([^\"]+)\"", m.group(1)):
            consts[cm.group(1)] = cm.group(2)
    q = r'"((?:[^"\\]|\\.)*)"'
    entry = re.compile(r"^\s+([FO])\((\w+),\s*" + q + r",\s*" + q + r",\s*" + q + r"\)(\.MustMatch\(\))?", re.M)
    rows = []
    for m in entry.finditer(body):
        kind, const, title, where, desc, must = m.groups()
        rows.append((consts.get(const, const), const, kind == "O", must is not None, where, title, desc))
    if not rows:
        return None
    out = [HEADER, "# Feature switches\n\n",
           "Every switch in the `FeatureSwitches` lists (`src/Session.cs`), in list order: `F(...)` entries are on by\n",
           "default, `O(...)` entries are the former opt-ins: also on by default since 2026-12-06 (owner's decision; most never\n",
           "ran in the game), but safe mode and `OptIn` still treat them separately. \"both copies\" = `.MustMatch()` (join is refused when they differ).\n",
           "\"where\" says which copy the switch acts on. Which hooks a switch owns: `docs/generated/game-members.md`.\n\n",
           "%d switches: %d plain, %d former opt-in (all on by default now), %d must match on both copies.\n\n"
           % (len(rows), sum(1 for r in rows if not r[2]), sum(1 for r in rows if r[2]), sum(1 for r in rows if r[3])),
           "| switch | opt-in | both copies | where | title | what it does |\n|---|---|---|---|---|---|\n"]
    for name, const, optin, must, where, title, desc in rows:
        desc = desc.replace('\\"', '"')
        if len(desc) > 300:
            desc = desc[:297].rstrip() + "..."
        out.append("| `%s` | %s | %s | %s | %s | %s |\n" % (name, "yes" if optin else "", "yes" if must else "", where, cell(title), cell(desc)))
    return "".join(out)


def main():
    check = "--check" in sys.argv[1:]
    made = {"game-members.md": game_members(), "codemap.md": codemap(), "features.md": features()}
    stale = []
    os.makedirs(OUT, exist_ok=True)
    for name, text in made.items():
        if text is None:
            print("gen-docs: could not make %s (source missing)" % name, file=sys.stderr)
            continue
        path = os.path.join(OUT, name)
        old = open(path, encoding="utf-8").read() if os.path.exists(path) else None
        if old != text:
            stale.append(name)
            if not check:
                with open(path, "w", encoding="utf-8", newline="\n") as f:
                    f.write(text)
    if check:
        if stale:
            print("gen-docs: out of date: %s (run python3 tools/gen-docs.py)" % ", ".join("docs/generated/" + s for s in stale))
            return 1
        print("gen-docs: up to date")
        return 0
    print("gen-docs: wrote %s" % (", ".join(stale) if stale else "nothing (all up to date)"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
