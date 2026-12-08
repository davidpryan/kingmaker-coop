#!/usr/bin/env python3
"""Desync diff viewer: turns the mod's mismatch output into one static HTML page.

Reads diff-*.txt files, state.txt files and playtest report bundles
(report-<time>-<why>/ with host.zip, player1.zip ... or already unpacked folders),
and writes a "host vs each player" page: differences grouped by system, the first
divergence in time marked, and the log lines that mention each differing value.
Up to any number of players (4 is the target). Standard library only, no game needed.

  python3 tools/desync-view/desync_view.py [-o report.html] PATH [PATH ...]
PATH is a file, a folder (searched for diff*.txt, state.txt, coop.log, *.zip) or a report bundle.
"""
import argparse, html, io, os, re, sys, zipfile

SYSTEMS = [  # first match wins; (id, title, key regex)
    ("kingdom", "Kingdom", r"^(k[.:]|info\.kingdom|story\.kingdom|kingdom)"),
    ("quests", "Quests and flags", r"^(story\.(quests|flags|chapter|hours|levels|party|roster|map)|q:|f:|quests|flags|chapter|info\.companions|story\.)"),
    ("inventory", "Inventory", r"^(items\.|info\.items|gold|i:)|\.equip$|^party\.[^.]+\.(equip|inv)"),
    ("areafx", "Area effects", r"(cloud|aoe|areaeffect|area_effect|areas?\.fx)|^info\.areas"),
    ("zones", "Zones and areas", r"^(area|areapart|info\.npcs|o:|paused|mode|combat$)|zone"),
    ("units", "Units", r"^(party\.|info\.party|units\.|info\.units|xp|ticks)"),
]
OTHER = ("other", "Other")
TIME_RE = re.compile(r"^\s*(\d\d:\d\d:\d\d(?:\.\d+)?)\s")


def system_of(key):
    for sid, title, rx in SYSTEMS:
        if re.search(rx, key):
            return sid
    return OTHER[0]


def titles():
    d = {s[0]: s[1] for s in SYSTEMS}
    d[OTHER[0]] = OTHER[1]
    return d


def parse_kv(lines):
    d = {}
    for ln in lines:
        m = re.match(r"^  (\S+) = ?(.*)$", ln)
        if m:
            d[m.group(1)] = m.group(2)
    return d


def parse_report(text, name):
    """One diff-*.txt or state.txt. Returns dict(copies={label: digest}, host_label, written, reason, log=[...])."""
    L = text.splitlines()
    r = {"name": name, "written": "", "reason": "", "by": "", "summaries": {}, "diffs": [], "log": [], "kind": "diff"}
    i = 0
    while i < len(L):
        ln = L[i]
        m = re.match(r"^Written (\S+ \S+) by (.*)$", ln)
        if m:
            r["written"], r["by"] = m.group(1), m.group(2)
        elif ln.startswith("Reason: "):
            r["reason"] = ln[8:]
        elif ln.startswith("Report ") and "(" in ln:
            r["kind"] = "state"; r["reason"] = ln
        elif ln.startswith("Time ") and not r["written"]:
            r["written"] = ln[5:24]
        m = re.match(r"^State summary, (.*?) \((\d+) values\):$", ln)
        m2 = re.match(r"^(This copy's state summary|The host's state summary, as last received):$", ln)
        if m or m2:
            label = m.group(1) if m else ("this copy" if ln.startswith("This") else "host, as last received")
            j = i + 1
            while j < len(L) and L[j].startswith("  "):
                j += 1
            r["summaries"][label] = parse_kv(L[i + 1:j])
            i = j
            continue
        if ln.startswith("Recent log") or ln.startswith("Recent log lines"):
            j = i + 1
            while j < len(L) and L[j].startswith("  "):
                r["log"].append(L[j].strip()); j += 1
            i = j
            continue
        i += 1
    return r


def read_zip_members(data):
    out = {}
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        for n in z.namelist():
            base = os.path.basename(n)
            if base.endswith(".txt") or base.endswith(".log"):
                out[n] = z.read(n).decode("utf-8", "replace")
    return out


def gather(paths):
    """Returns (reports, logs): reports=[(source, copy, parsed)], logs={copy: [lines]}."""
    reports, logs = [], {}
    def copy_of(path):
        p = path.replace("\\", "/").lower()
        m = re.search(r"(player\d+|joined-?\w*|host\w*|p\d+)", p)
        return m.group(1) if m else "copy"
    def take(path, text):
        b = os.path.basename(path.split("!")[-1]).lower()
        c = copy_of(path)
        if b.endswith(".log"):
            logs.setdefault(c, []).extend(text.splitlines())
        elif b.startswith("diff") or b == "state.txt":
            reports.append((path, c, parse_report(text, path)))
    def walk_zip(path, data):
        for n, t in read_zip_members(data).items():
            take(path + "!" + n, t)
    for p in paths:
        if os.path.isdir(p):
            for root, _, files in os.walk(p):
                for f in sorted(files):
                    fp = os.path.join(root, f)
                    if f.endswith(".zip"):
                        with open(fp, "rb") as fh: walk_zip(fp, fh.read())
                    elif f.endswith((".txt", ".log")):
                        with open(fp, encoding="utf-8", errors="replace") as fh: take(fp, fh.read())
        elif p.endswith(".zip"):
            with open(p, "rb") as fh: walk_zip(p, fh.read())
        else:
            with open(p, encoding="utf-8", errors="replace") as fh: take(p, fh.read())
    return reports, logs


def build_model(reports, logs):
    """columns: ordered copy labels, host first. rows: key -> {col: value}."""
    cols = ["host"]
    rows = {}
    firsts = []
    notes = []
    # Fourth review pass: oldest report first, and each player is compared with the host's values from the same
    # report (pair), not with whichever host report was read first; a key the host had and the player lacks differs.
    pair = {}
    for src, copy, r in sorted(reports, key=lambda t: t[2].get("written") or ""):
        sm = r["summaries"]
        host = None
        for label in sm:
            if label.startswith("host"):
                host = sm[label]
        others = [(l, d) for l, d in sm.items() if not l.startswith("host")]
        if host is None and others and r["kind"] == "state":
            continue
        # the player's name: "by" for a joined copy's report, the label for the host's
        who = None
        if others:
            lab, dg = others[0]
            who = re.sub(r"\s*,? as sent$", "", lab)
            if lab in ("this copy",):
                m = re.search(r"\(player (\d+)\)", r["by"])
                who = "player " + m.group(1) if m else copy
        if who is None:
            who = copy
        if who not in cols:
            cols.append(who)
        if host is not None:
            for k, v in host.items():
                rows.setdefault(k, {})["host"] = v   # the newest host value is shown
        for lab, dg in others:
            for k, v in dg.items():
                rows.setdefault(k, {})[who] = v
            if host is not None:
                for k in set(host) | set(dg):
                    pair[(k, who)] = host.get(k)
                    rows.setdefault(k, {})
        firsts.append((r["written"], who, r["reason"], src))
        notes.append((who, r))
    # a key differs if any column's value differs from the host's in the same report (missing counts)
    diff = {}
    for k, vals in rows.items():
        h = vals.get("host")
        for c in cols[1:]:
            if (k, c) in pair:
                differs = vals.get(c) != pair[(k, c)]
            else:
                differs = c in vals and vals[c] != h
            if differs:
                diff.setdefault(k, {c2: vals.get(c2) for c2 in cols})
                break
    firsts.sort()
    cols = ["host"] + sorted(cols[1:], key=lambda c: [int(t) if t.isdigit() else t for t in re.split(r"(\d+)", c)])
    return cols, rows, diff, firsts, notes


def log_hits(key, lines, limit=6):
    """Log lines that mention the key, or its subject (a unit name) for party.<unit>.<field> keys."""
    toks = {key}
    m = re.match(r"^(?:info\.)?party\.([^.]+)\.", key)
    if m:
        toks.add(m.group(1).split("_")[0])
    tail = key.split(".")[-1]
    if len(tail) > 4:
        toks.add(tail)
    hits = []
    for idx, ln in enumerate(lines):
        if any(t and t in ln for t in toks):
            hits.append(idx)
    return hits[:limit]


def render(cols, rows, diff, firsts, notes, logs, title):
    e = html.escape
    T = titles()
    out = []
    out.append("<!doctype html><meta charset=utf-8><title>%s</title>" % e(title))
    out.append("""<style>
body{font:14px/1.4 system-ui,sans-serif;margin:1.5rem;max-width:1400px;color:#1c1c1c}
h1{font-size:1.4rem}h2{font-size:1.1rem;margin-top:1.6rem;border-bottom:1px solid #ccc}
table{border-collapse:collapse;width:100%;margin:.4rem 0}td,th{border:1px solid #ddd;padding:2px 6px;vertical-align:top;font-family:ui-monospace,monospace;font-size:12px;word-break:break-all}
th{background:#f3f3f3;text-align:left}td.k{width:24%}td.bad{background:#fde8e8}td.good{background:#e9f6ea}td.none{color:#999}
.first{background:#fff3c4;padding:.5rem;border-left:4px solid #e0a800}.log{white-space:pre-wrap;font:12px ui-monospace,monospace}
.log div.hit{background:#fff3c4}a{color:#0b5cad}details{margin:.3rem 0}.count{color:#666;font-weight:normal}
</style>""")
    out.append("<h1>%s</h1>" % e(title))
    real = sum(1 for k in diff if not k.startswith("info."))
    out.append("<p>Copies: %s. Differences: %d counted value(s) and %d report-only, across %d report(s).</p>" % (e(", ".join(cols)), real, len(diff) - real, len(notes)))
    if firsts:
        w, who, reason, src = firsts[0]
        out.append('<div class=first><b>First divergence in time:</b> %s, reported by %s.<br>%s<br><small>%s</small></div>'
                   % (e(w), e(who), e(reason), e(src)))
        if len(firsts) > 1:
            out.append("<details><summary>All reports in time order (%d)</summary><ol>" % len(firsts))
            for w, who, reason, src in firsts:
                out.append("<li>%s %s: %s</li>" % (e(w), e(who), e(reason)))
            out.append("</ol></details>")
    # first-diverging key: the differing key whose earliest log mention is oldest
    alllog = {c: ls for c, ls in logs.items()}
    for who, r in notes:
        if r["log"]:
            alllog.setdefault(who + " (recent log)", r["log"])
    firstkey = None
    best = None
    for k in diff:
        for c, ls in alllog.items():
            hs = log_hits(k, ls, 1)
            if hs:
                m = TIME_RE.match(ls[hs[0]])
                t = m.group(1) if m else None
                if t and (best is None or t < best):
                    best, firstkey = t, k
    if firstkey:
        out.append('<p class=first>Earliest log mention of a differing value: <a href="#k-%s">%s</a> at %s.</p>'
                   % (e(firstkey), e(firstkey), best))
    groups = {}
    for k in sorted(diff):
        if k.startswith("info."):
            continue   # report-only values: shown after the real ones
        groups.setdefault(system_of(k), []).append(k)
    ro = [k for k in sorted(diff) if k.startswith("info.")]
    order = [s[0] for s in SYSTEMS] + [OTHER[0]]
    for sid in order:
        ks = groups.get(sid)
        if not ks:
            continue
        out.append("<h2>%s <span class=count>(%d)</span></h2><table><tr><th>value</th>%s<th>log</th></tr>"
                   % (e(T[sid]), len(ks), "".join("<th>%s</th>" % e(c) for c in cols)))
        for k in ks:
            vals = diff[k]
            h = vals.get("host")
            cells = []
            for c in cols:
                v = vals.get(c)
                if v is None:
                    cells.append("<td class=none>(none)</td>")
                else:
                    cls = "" if c == "host" else ("good" if v == h else "bad")
                    cells.append("<td class=%s>%s</td>" % (cls, e(v)))
            links = []
            for c, ls in alllog.items():
                for ix in log_hits(k, ls):
                    links.append('<a href="#log-%s-%d">%s:%d</a>' % (e(re.sub(r"\W", "_", c)), ix, e(c), ix + 1))
            out.append('<tr id="k-%s"><td class=k>%s</td>%s<td>%s</td></tr>' % (e(k), e(k), "".join(cells), " ".join(links[:8])))
        out.append("</table>")
    if ro:
        out.append("<h2>Report-only values <span class=count>(%d; the state check does not count these)</span></h2><table><tr><th>value</th>%s</tr>"
                   % (len(ro), "".join("<th>%s</th>" % e(c) for c in cols)))
        for k in ro:
            out.append('<tr id="k-%s"><td class=k>%s</td>%s</tr>' % (e(k), e(k), "".join("<td>%s</td>" % e(diff[k].get(c) or "(none)") for c in cols)))
        out.append("</table>")
    if not diff:
        out.append("<p>No differing values found in the summaries given (a report may carry only the list, not both summaries).</p>")
    # text listing from reports that only had the "Values that differ" list
    for who, r in notes:
        if r["summaries"] == {} :
            out.append("<p>%s: no state summaries in this file.</p>" % e(who))
    out.append("<h2>Logs</h2>")
    for c, ls in alllog.items():
        keyhits = set()
        for k in diff:
            keyhits.update(log_hits(k, ls, 50))
        out.append("<details><summary>%s (%d lines)</summary><div class=log>" % (e(c), len(ls)))
        for ix, ln in enumerate(ls):
            out.append('<div id="log-%s-%d"%s>%d  %s</div>' % (e(re.sub(r"\W", "_", c)), ix, ' class=hit' if ix in keyhits else "", ix + 1, e(ln)))
        out.append("</div></details>")
    return "\n".join(out)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("paths", nargs="+")
    ap.add_argument("-o", "--output", default="desync-report.html")
    ap.add_argument("--title", default="Desync report: host vs players")
    a = ap.parse_args(argv)
    reports, logs = gather(a.paths)
    if not reports:
        print("no diff-*.txt / state.txt found in the paths given", file=sys.stderr)
        return 2
    cols, rows, diff, firsts, notes = build_model(reports, logs)
    with open(a.output, "w", encoding="utf-8") as fh:
        fh.write(render(cols, rows, diff, firsts, notes, logs, a.title))
    print("wrote %s: %d copies, %d differing values, %d report(s)" % (a.output, len(cols), len(diff), len(notes)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
