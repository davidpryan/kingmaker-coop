#!/usr/bin/env python3
"""Summarise a soak result (autotest/result-soak-<time>.txt) into a short report with red flags.

Usage: python3 tools/soak-report.py RESULT [RESULT2]
       python3 tools/soak-report.py --progress autotest/soak-progress-<id>.txt   (a soak still running: its samples so far)

With two results, the second is shown with the first beside it (an earlier build or an earlier night).
Exits 1 when the (last) result has a red flag, 2 when the file is not a soak result.
A soak the bot refused to start (its result holds only "run <id> refused: <why>" and a FLAG line) counts as a
soak result with a red flag: the reason is printed and the exit is 1.

The red flags are the FLAG lines the bot wrote (src/Soak.cs, SoakReport): stopped early, a guard trip, any exception
in a Co-op log or from the mod in Unity's log, memory growth (more than 25% and 100 MB after 30 minutes), a rising
state-check mismatch rate (second half above 5% and above twice the first half), frames 1.5 times slower at the end,
more than 10% of steps failed (steps that only found nothing to do are "skipped", not failed).
"""
import re
import sys

KV = re.compile(r'(\S+?)=(\S+)')


def kv(text):
    return dict(KV.findall(text))


def parse(path):
    r = {"head": "", "plan": "", "end": "", "minutes": "", "actions": [], "steps": {}, "side": {}, "flags": [], "warns": [],
         "exc": [], "failed": [], "notes": [], "soak": False}
    with open(path, encoding="utf-8", errors="replace") as f:
        lines = [l.rstrip("\n") for l in f]
    if lines and lines[0].startswith("run "):
        r["head"] = lines[0]
    for line in lines:
        if line.startswith("SOAK "):
            r["soak"] = True
            rest = line[5:]
            if rest.startswith("plan "):
                r["plan"] = rest[5:]
            elif rest.startswith("end "):
                r["end"] = rest[4:]
            elif rest.startswith("minutes="):
                r["minutes"] = rest
            elif rest.startswith("action "):
                name, values = rest[7:].split(" ", 1)
                r["actions"].append((name, kv(values)))
            elif rest.startswith("steps "):
                r["steps"] = kv(rest[6:])
            else:
                words = rest.split(" ", 2)
                if len(words) >= 2 and (words[0] in ("host", "client") or re.match(r"C\d+$", words[0])):
                    r["side"].setdefault(words[0], []).append(rest[len(words[0]) + 1:])
        elif line.startswith("FLAG "):
            r["flags"].append(line[5:])
        elif line.startswith("WARN "):
            r["warns"].append(line[5:])
        elif line.startswith("EXC "):
            r["exc"].append(line[4:])
        elif line.startswith("FAILED "):
            r["failed"].append(line[7:])
        elif line.startswith("NOTE "):
            r["notes"].append(line[5:])
    return r


def progress(path):
    """A running soak: the newest host and client samples and the counts so far."""
    host, client, fails, exc, start = None, None, 0, 0, ""
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            line = line.rstrip("\n")
            if line.startswith("SOAK-START "):
                start = line
            elif line.startswith("SOAK-MIN side=host"):
                host = kv(line)
            elif line.startswith("SOAK-MIN side=client"):
                client = kv(line)
            elif line.startswith("SOAK-FAIL "):
                fails += 1
            elif line.startswith("SOAK-EXC "):
                exc += 1
    print(start or "(no SOAK-START line)")
    for name, s in (("host", host), ("client", client)):
        if not s:
            print("%-6s no sample yet" % name)
            continue
        keys = ("m", "statecheck.done", "statecheck.differing", "rtt_ms", "mem.gc_mb", "mem.gc_floor_mb", "mem.mono_mb", "frame.avg_ms", "mod.avg_ms", "mod.worst_play_ms", "gc.count", "mod.table_entries", "guard.trips", "log.exceptions")
        print("%-6s " % name + "  ".join("%s=%s" % (k, s[k]) for k in keys if k in s))
    print("failed steps so far: %d, distinct problem log lines: %d" % (fails, exc))
    return 0


def first(values, key):
    for v in values:
        if v.startswith(key):
            return v
    return ""


def main(argv):
    if len(argv) == 2 and argv[0] == "--progress":
        return progress(argv[1])
    if len(argv) not in (1, 2):
        print(__doc__.strip())
        return 2
    results = [parse(p) for p in argv]
    r, old = results[-1], (results[0] if len(results) == 2 else None)
    if not r["soak"] and r["flags"] and re.match(r"run \S+ refused: ", r["head"]):
        # a soak that never started: only the head line and its red flag exist
        print(r["head"])
        print("the soak did not start; nothing else was measured")
        print("RED FLAGS (%d)" % len(r["flags"]))
        for f in r["flags"]:
            print("  " + f)
        return 1
    if not r["soak"]:
        print("%s: not a soak result (no SOAK lines); for scenario results use tools/compare-results.py" % argv[-1])
        return 2
    print(r["head"])
    print("plan:  " + r["plan"])
    print("ended: " + r["end"] + "   (" + r["minutes"] + ")")
    s = r["steps"]
    print("steps: %s ok, %s skipped (nothing to do there), %s failed" % (s.get("ok", "?"), s.get("skipped", "?"), s.get("failed", "?")))
    if r["actions"]:
        print("actions per kind:")
        olds = dict(old["actions"]) if old else {}
        for name, v in r["actions"]:
            extra = ""
            if name in olds:
                o = olds[name]
                extra = "   (before: %s/%s/%s)" % (o.get("ok", "?"), o.get("skipped", "?"), o.get("failed", "?"))
            print("  %-14s ok %5s  skipped %4s  failed %4s%s" % (name, v.get("ok", "?"), v.get("skipped", "?"), v.get("failed", "?"), extra))
    # host and client first, then the other joined copies of a table (C2, C3) in order (soak 2026-12-17: only two were shown)
    for side in ["host", "client"] + sorted(k for k in r["side"] if k not in ("host", "client")):
        rows = r["side"].get(side, [])
        if not rows:
            continue
        print(side + ":")
        for key in ("statechecks", "repairs", "catchups", "glides", "guard", "log", "rtt_ms", "mem.gc_mb", "mem.gc_floor_mb", "mem.mono_mb", "mem.unity_mb", "frame_ms", "mod_ms", "collections", "alloc_kb", "traffic", "tables", "game errors skipped", "load probe"):
            row = first(rows, key)
            if not row:
                continue
            before = first(old["side"].get(side, []), key) if old else ""
            print("  " + row + ("\n    before: " + before if before and before != row else ""))
        for row in rows:   # frame times under the last simulated network alone, and seconds spent loading
            if row.startswith("frame_ms under ") or row.startswith("loading_s="):
                print("  " + row)
    if r["notes"]:
        print("notes (%d): " % len(r["notes"]) + "; ".join(r["notes"][:8]) + (" ..." if len(r["notes"]) > 8 else ""))
    if r["exc"]:
        print("problem log lines (%d distinct):" % len(r["exc"]))
        for e in r["exc"][:10]:
            print("  " + e)
    if r["failed"]:
        print("failed steps (first %d of %d listed):" % (min(10, len(r["failed"])), len(r["failed"])))
        for f in r["failed"][:10]:
            print("  " + f)
    print("RED FLAGS (%d)" % len(r["flags"]))
    for f in r["flags"]:
        print("  " + f)
    if r["warns"]:
        print("WARNINGS (%d; not a failure: a frame of 100 ms to 1 s, or the game's own save failing on the network)" % len(r["warns"]))
        for f in r["warns"]:
            print("  " + f)
    if old and old["flags"]:
        print("  (before: " + "; ".join(old["flags"]) + ")")
    return 1 if r["flags"] else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
