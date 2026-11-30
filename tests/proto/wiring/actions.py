# PROTOTYPE for issue #52 (rough; regex-based). Usage: python3 -I tests/proto/wiring/actions.py <repo root>
import re,glob,sys
repo=sys.argv[1]
srcs=glob.glob(repo+'/src/Game/*.cs')+[repo+'/src/TestBot.cs',repo+'/src/Session.cs',repo+'/src/Soak.cs',repo+'/src/Main.cs']
known=set()
for f in srcs:
    t=open(f).read()
    for m in re.finditer(r'w\[0\]\s*[!=]=\s*"([^"]+)"',t): known.add(m.group(1))
    for m in re.finditer(r'\b(?:verb|cmd|action|word|first|w0|name)\s*==\s*"([^"]+)"',t): known.add(m.group(1))
    for m in re.finditer(r'case\s+"([a-z][a-z0-9\-]*)"\s*:',t): known.add(m.group(1))
used={}
for f in glob.glob(repo+'/tests/scenarios/*.txt'):
    for i,l in enumerate(open(f),1):
        l=l.split('#')[0].strip()
        if not l: continue
        w=l.split()
        if w[0] in ('include','scenarios:'): continue  # TestBot keywords
        if w[0] in ('H','C','B','both') and len(w)>1: a=w[1]
        else: a=w[0]
        used.setdefault(a,[]).append('%s:%d'%(f.split('/')[-1],i))
for a in sorted(used):
    if a not in known: print('UNKNOWN', a, used[a][:3])
print(len(used),'actions used,',len(known),'known strings')
