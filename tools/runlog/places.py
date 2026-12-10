#!/usr/bin/env python3
"""Turn the state-check difference lines of a game run's co-op logs into a game-free fixture.

  places.py <out-file> <co-op log> [<co-op log> ...]

The mod logs "state hash round N (party|area): <name> (<guid>) differs from the host at K place(s): <place> | <place> ...".
This keeps one verbatim example of each distinct place (list indexes, blueprint guids and unit guids folded) and writes
them, one per line, to <out-file> (tests/fixtures/runlogs/<run>-places.txt). tests/RunlogTest.cs feeds each place to
the current state-hash rules (src/Runlog.cs) and says which still differ: the places a rule change should have hidden,
and the ones left open. Log lines hold player and companion names only in the unit label, which is cut here.
"""
import re, sys

LINE = re.compile(r'differs from the host at \d+ place\(s\): (.*?)(?: \(here: .*)?$')

def fold(p):
    p = re.sub(r'\[\d+\]', '[]', p)
    p = re.sub(r'\b[0-9a-f]{32}\b', 'G', p)
    return p

def main(argv):
    if len(argv) < 3: print(__doc__); return 2
    seen = {}
    for path in argv[2:]:
        for line in open(path, encoding='utf-8', errors='replace'):
            m = LINE.search(line)
            if not m: continue
            for place in m.group(1).split(' | '):
                place = place.strip()
                if not re.search(r': (only on |host=)', place): continue   # "... N more" and the like
                seen.setdefault(fold(place.split(': ')[0]) + ': ' + re.sub(r'\d+', 'N', place.split(': ', 1)[1])[:40], place)
    with open(argv[1], 'w', encoding='utf-8') as f:
        f.write('## One example of each distinct state-check difference of a game run (tools/runlog/places.py).\n')
        for k in sorted(seen): f.write(seen[k] + '\n')
    print('%d distinct places -> %s' % (len(seen), argv[1]))
    return 0

if __name__ == '__main__': sys.exit(main(sys.argv))
