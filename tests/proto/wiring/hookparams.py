# PROTOTYPE for issue #52 (rough; regex-based). Usage: python3 -I tests/proto/wiring/hookparams.py <repo root>
import re,sys
repo=sys.argv[1]
main=open(repo+'/src/Main.cs').read()
i=main.index('static class Hooks')
# find class body by braces
j=main.index('{',i); d=0
for k in range(j,len(main)):
    if main[k]=='{': d+=1
    elif main[k]=='}':
        d-=1
        if d==0: break
body=main[j:k]
meths={}
for m in re.finditer(r'static\s+([\w<>\[\]\.,? ]+?)\s+(\w+)\s*\(([^)]*)\)',body):
    ret,name,ps=m.groups()
    params=[]
    for p in [x.strip() for x in ps.split(',') if x.strip()]:
        p=re.sub(r'^(ref|out)\s+','',p)
        p=p.split('=')[0].strip()
        params.append(p.split()[-1])
    meths.setdefault(name,[]).append((ret.strip(),params))
issues=0
for line in open(repo+'/hooks/hooks-2.1.7b.txt'):
    f=line.rstrip('\n').split('\t')
    if f[0]!='H': continue
    kv=dict(x.split('=',1) for x in f[3:] if '=' in x)
    src=kv.get('src','')
    mm=re.match(r'hook .*? (\w+)/(\w*)$',src)
    if not mm: continue
    sig=kv.get('sig','')
    if sig=='-': continue
    st='static=1' in sig
    ret=re.search(r'ret=([^ |]+)',sig).group(1)
    pp=sig.split('params=',1)[1] if 'params=' in sig else ''
    real=[x.strip().split()[-1] for x in pp.split(';') if x.strip()]
    for pn in [mm.group(1),mm.group(2)]:
        if not pn: continue
        if pn not in meths: print('MISSING in Hooks:',pn,src); issues+=1; continue
        for r,ps in meths[pn]:
            for p in ps:
                if p.startswith('__'):
                    if p=='__instance' and st: print('__instance on static',pn,src); issues+=1
                    if p=='__result' and ret=='System.Void': print('__result on void',pn,src); issues+=1
                    if p not in ('__instance','__result','__state','__originalMethod','__args','__runOriginal','__exception') and not p.startswith('___') and not re.match(r'__\d+$',p): print('odd',p,pn)
                elif p not in real: print('PARAM',p,'not in',real,pn,src); issues+=1
print('issues',issues, 'methods',len(meths))
