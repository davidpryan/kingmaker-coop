#!/usr/bin/env python3
"""Count MonoBehaviour/ScriptableObject objects per script class in Unity 2018 serialized files (format 17).
No dependencies. Reads only metadata plus MonoScript objects. Usage: unityscan.py DATA_DIR OUT_TSV [glob...]"""
import struct, sys, os, glob, collections

class R:
    def __init__(s, b, le=True): s.b=b; s.p=0; s.e='<' if le else '>'
    def u(s, f, n):
        v=struct.unpack_from(s.e+f, s.b, s.p)[0]; s.p+=n; return v
    def i32(s): return s.u('i',4)
    def u32(s): return s.u('I',4)
    def i16(s): return s.u('h',2)
    def i64(s): return s.u('q',8)
    def u8(s): v=s.b[s.p]; s.p+=1; return v
    def cstr(s):
        e=s.b.index(b'\0', s.p); v=s.b[s.p:e].decode('utf8','replace'); s.p=e+1; return v
    def align(s): s.p=(s.p+3)&~3
    def skip(s,n): s.p+=n
    def ustr(s):
        n=s.i32(); v=s.b[s.p:s.p+n].decode('utf8','replace'); s.p+=n; s.align(); return v

def read_meta(path):
    with open(path,'rb') as f:
        hdr=f.read(20)
        msize,fsize,ver,doff=struct.unpack('>IIII',hdr[:16]); endian=hdr[16]
        if ver!=17: return None
        meta=f.read(msize)
    b=hdr+meta
    r=R(b, le=(endian==0)); r.p=20
    unity=r.cstr(); plat=r.i32(); tt=r.u8()
    if tt: raise Exception('typetree present, unsupported')
    types=[]
    for _ in range(r.i32()):
        cid=r.i32(); r.u8(); sti=r.i16()
        if cid==114: r.skip(16)
        r.skip(16)
        types.append((cid,sti))
    objs=[]
    for _ in range(r.i32()):
        r.align(); pid=r.i64(); start=r.u32(); size=r.u32(); ti=r.i32()
        objs.append((pid,start,size,ti))
    scripts=[]
    for _ in range(r.i32()):
        fi=r.i32(); r.align(); lid=r.i64(); scripts.append((fi,lid))
    ext=[]
    for _ in range(r.i32()):
        r.cstr(); r.skip(16); r.i32(); ext.append(r.cstr())
    return dict(doff=doff, le=(endian==0), types=types, objs=objs, scripts=scripts, ext=ext)

_ms_cache={}
def monoscripts(datadir, fname):
    """pathID -> 'Namespace.Class' for MonoScripts in a file."""
    if fname in _ms_cache: return _ms_cache[fname]
    res={}
    p=os.path.join(datadir, os.path.basename(fname))
    if os.path.exists(p):
        m=read_meta(p)
        if m:
            with open(p,'rb') as f:
                for pid,start,size,ti in m['objs']:
                    if m['types'][ti][0]!=115: continue
                    f.seek(m['doff']+start); r=R(f.read(size), m['le'])
                    try:
                        r.ustr(); r.i32(); r.skip(16); cls=r.ustr(); ns=r.ustr(); asm=r.ustr()
                        res[pid]=(ns+'.'+cls if ns else cls, asm)
                    except Exception as e:
                        res[pid]=('?',''+str(e))
    _ms_cache[fname]=res; return res

def scan(datadir, path, counts, where):
    m=read_meta(path)
    if not m: return 'skip'
    name=os.path.basename(path)
    for pid,start,size,ti in m['objs']:
        cid,sti=m['types'][ti]
        if cid!=114 or sti<0: continue
        fi,lid=m['scripts'][sti]
        src=name if fi==0 else m['ext'][fi-1]
        cls,asm=monoscripts(datadir, src).get(lid, ('?unresolved:%s:%d'%(src,lid),''))
        counts[(cls,asm)]+=1
        where[(cls,asm)].add(name)
    return len(m['objs'])

if __name__=='__main__':
    d=sys.argv[1]; out=sys.argv[2]; pats=sys.argv[3:] or ['*']
    files=sorted(set(f for p in pats for f in glob.glob(os.path.join(d,p)) if os.path.isfile(f) and not f.endswith('.resS')))
    counts=collections.Counter(); where=collections.defaultdict(set); n=0
    for f in files:
        try: r=scan(d,f,counts,where)
        except Exception as e: print('ERR',f,e,file=sys.stderr); continue
        n+=1
    with open(out,'w') as o:
        o.write('class\tassembly\tobjects\tfiles\texample_files\n')
        for (c,a),v in counts.most_common():
            fs=sorted(where[(c,a)]); o.write('%s\t%s\t%d\t%d\t%s\n'%(c,a,v,len(fs),','.join(fs[:5])))
    print('files',n,'classes',len(counts),'objects',sum(counts.values()))
