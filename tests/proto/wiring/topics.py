# PROTOTYPE for issue #52 (rough; regex-based). Usage: python3 -I tests/proto/wiring/topics.py <repo root>
import re,glob,sys
src=glob.glob(sys.argv[1]+'/src/Game/*.cs')+[sys.argv[1]+'/src/Main.cs']
consts={}
text={f:open(f).read() for f in src}
for f,t in text.items():
    for m in re.finditer(r'const string ([^;]+);',t):
        for mm in re.finditer(r'(\w+)\s*=\s*"([^"]*)"',m.group(1)): consts[mm.group(1)]=mm.group(2)
def ev(expr):
    expr=expr.strip()
    parts=[p.strip() for p in expr.split('+')]
    out=''
    for p in parts:
        if p.startswith('"') and p.endswith('"'): out+=p[1:-1]
        elif p in consts: out+=consts[p]
        else: return None
    return out
sent={};handled=set();prefixes=set();unres=[]
for f,t in text.items():
    for m in re.finditer(r'Send(?:Game|Bulk|GameTo|GameBulk)\(\s*(?:(?:[A-Za-z_][\w\.]*|\d+)\s*,\s*)?([A-Za-z_"][^,()]*)\s*,',t):
        e=m.group(1); v=ev(e)
        ln=t[:m.start()].count('\n')+1
        if v is None: unres.append((f.split('/')[-1],ln,e.strip()))
        else: sent.setdefault(v,[]).append('%s:%d'%(f.split('/')[-1],ln))
    for m in re.finditer(r'topic\s*[!=]=\s*([^)&|;?]+)',t):
        v=ev(m.group(1))
        if v is not None: handled.add(v)
    for m in re.finditer(r'case\s+([^:]+):',t):
        v=ev(m.group(1))
        if v is not None: handled.add(v)
    for m in re.finditer(r'topic\.StartsWith\(([^,)]+)',t):
        v=ev(m.group(1))
        if v is not None: prefixes.add(v)
for s in sorted(sent):
    if s in handled: continue
    pre=[p for p in prefixes if s.startswith(p)]
    print('UNHANDLED?' if not pre else 'prefix-only', s, sent[s][:3], pre)
print('--- handled never sent:')
for h in sorted(handled):
    if '.' in h and h not in sent: print('  ',h)
print('--- unresolved send exprs:',len(unres))
for u in unres: print('  ',u)
