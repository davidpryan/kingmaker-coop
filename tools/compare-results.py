#!/usr/bin/env python3
"""Compare two test-bot result files (autotest/result-<id>.txt): the previous build's and this build's.

Usage: python3 tools/compare-results.py OLD NEW [--threshold 50] [--min-rate 0.5]

Prints regressions and exits 1 if there are any:
  - a step that passed in OLD fails in NEW (steps are matched by scenario, script line and how many times that
    line came before in the scenario, so adding lines elsewhere does not shift the match);
  - a step that passed in OLD is missing from NEW (reported, not counted: the scenario may have changed);
  - a METRICS value (per minute) rose by more than --threshold percent; a value that was 0 counts once it reaches
    --min-rate per minute. Neutral values (minutes, statecheck.done) are skipped; rtt_ms is reported but only as
    a note, since it depends on the network more than on the build.
Improvements (failed before, pass now) are listed too.
A step that is SKIP in either file (the save had nothing for it to act on) is reported as "not compared", with the
reason, and never as a regression or an improvement. But a scenario that passed steps in OLD and passes and fails none
in NEW (every step skipped, or none ran) is a regression: it now tests nothing (audit 2026-12-08).
"""
import re
import sys

STEP = re.compile(r'^(PASS|FAIL|SKIP) step \d+(?: \[([^\]]*?)(?::-?\d+)?\])?: (.*)$')
SCENARIO = re.compile(r'^SCENARIO ([^:]+): (?:(\d+) passed, (\d+) failed|no steps ran)')
NEUTRAL = {"minutes", "statecheck.done"}
NOTE_ONLY = {"rtt_ms"}
# Levels a soak's METRICS lines carry (memory, frame times, lag profile): reported as notes, never as regressions.
# A soak result is better read with tools/soak-report.py.
NOTE_PREFIXES = ("mem.", "frame.", "lag.", "soak.")


def parse(path):
    steps, metrics, seen, summary, scenarios = {}, {}, {}, "", {}
    with open(path, encoding="utf-8", errors="replace") as f:
        for raw in f:
            line = raw.rstrip("\n")
            if line.startswith("run ") and not summary:
                summary = line
                continue
            sc = SCENARIO.match(line)
            if sc:
                scenarios[sc.group(1)] = (int(sc.group(2) or 0), int(sc.group(3) or 0))
                continue
            m = STEP.match(line)
            if m:
                verdict, scenario, text = m.group(1), m.group(2) or "main", m.group(3)
                action = text.split(" -> ", 1)[0].strip()
                n = seen.get((scenario, action), 0)
                seen[(scenario, action)] = n + 1
                steps[(scenario, action, n)] = (verdict, text)
                continue
            if line.startswith("METRICS "):
                words = line.split()
                if len(words) < 3:
                    continue
                values = {}
                for w in words[3:]:
                    if "=" in w:
                        k, v = w.split("=", 1)
                        try:
                            values[k] = float(v)
                        except ValueError:
                            pass
                metrics[(words[1], words[2])] = values
    return summary, steps, metrics, scenarios


def name(key):
    scenario, action, n = key
    return "[%s] %s%s" % (scenario, action, " (#%d)" % (n + 1) if n else "")


def main(argv):
    args, opts, i = [], {}, 0
    while i < len(argv):
        if argv[i].startswith("--") and i + 1 < len(argv):
            opts[argv[i]] = argv[i + 1]
            i += 2
        else:
            args.append(argv[i])
            i += 1
    threshold = float(opts.get("--threshold", 50))
    min_rate = float(opts.get("--min-rate", 0.5))
    if len(args) != 2:
        print(__doc__.strip())
        return 2
    old_summary, old_steps, old_metrics, old_scen = parse(args[0])
    new_summary, new_steps, new_metrics, new_scen = parse(args[1])
    print("old: " + (old_summary or args[0]))
    print("new: " + (new_summary or args[1]))

    regressions, notes, better = [], [], []
    for key, (verdict, text) in sorted(old_steps.items()):
        now = new_steps.get(key)
        if now is None:
            if verdict == "PASS":
                notes.append("step gone: " + name(key))
        elif verdict == "SKIP" or now[0] == "SKIP":
            if verdict != now[0]:
                skipped = now[1] if now[0] == "SKIP" else text
                notes.append("not compared (skipped in the %s run): %s\n      %s" % ("new" if now[0] == "SKIP" else "old", name(key), skipped))
        elif verdict == "PASS" and now[0] == "FAIL":
            regressions.append("now fails: " + name(key) + "\n      " + now[1])
        elif verdict == "FAIL" and now[0] == "PASS":
            better.append("now passes: " + name(key))
    for sc in sorted(set(old_scen) & set(new_scen)):
        if old_scen[sc][0] > 0 and sum(new_scen[sc]) == 0:
            regressions.append("now tests nothing: [%s] passed %d step(s) before, none passed or failed now (all skipped or none ran)" % (sc, old_scen[sc][0]))
    for key in sorted(set(new_steps) - set(old_steps)):
        if new_steps[key][0] == "FAIL":
            notes.append("new step fails: " + name(key))

    for scope in sorted(set(old_metrics) & set(new_metrics)):
        a, b = old_metrics[scope], new_metrics[scope]
        for k in sorted(set(a) & set(b)):
            if k in NEUTRAL:
                continue
            before, after = a[k], b[k]
            if before > 0:
                worse = after > before * (1 + threshold / 100.0)
            else:
                worse = after >= min_rate
            if not worse:
                continue
            text = "metric up: %s %s %s %.2f -> %.2f%s" % (scope[0], scope[1], k, before, after,
                                                          " (+%.0f%%)" % ((after / before - 1) * 100) if before > 0 else "")
            (notes if k in NOTE_ONLY or k.startswith(NOTE_PREFIXES) else regressions).append(text)
    missing = sorted(set(old_metrics) - set(new_metrics))
    if missing:
        notes.append("metrics lines gone: " + ", ".join(" ".join(s) for s in missing))

    for title, items in (("REGRESSIONS", regressions), ("notes", notes), ("better", better)):
        print("%s (%d)" % (title, len(items)))
        for item in items:
            print("  " + item)
    return 1 if regressions else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
