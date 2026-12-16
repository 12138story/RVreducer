"""ISO 6336-3:2019 discrete table 4 anchors / static formulas / safety definition."""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);p.add_argument('--allow-differences',action='store_true');a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double
f=lib.ExistingNotchSafety;f.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];f.restype=None
anchors=[(1,300,300,.0833),(2,400,300,.0445),(7,500,150,.3124),(7,500,300,.3095),(6,500,300,.3095)]
anchors += [(m,s,300,r) for m in [3,4,5,8,9] for s,r in [(500,.0281),(600,.0194),(800,.0064),(1000,.0014)]]
anchors += [(m,500,300,.003) for m in [10,11]]+[(m,500,300,.1005) for m in [12,13,14]]
rows=[];errors=[]
for (m,s,b,rho),qs,ys,smin in itertools.product(anchors,[1,2.5,4],[1.5,2,2.5],[1,1.5,2]):
 dynamic=(1+math.sqrt(rho*.2*(1+2*qs)))/(1+math.sqrt(rho*1.2))
 if m in [1,2]:static=(1+.93*(ys-1)*(200/s)**.25)/(1+.93*(200/s)**.25)
 elif m in [4,5,8,9]:static=(1+.82*(ys-1)*(300/s)**.25)/(1+.82*(300/s)**.25)
 elif m in [10,11]:static=.44*ys+.12
 elif m in [12,13,14]:static=.2*ys+.6
 elif m==3:static=.075*ys+.85
 else:static=1
 rough=(5.306-4.203*11**.01) if m in [1,2] else (4.299-3.259*11**.005) if m in [6,7,12,13,14] else (1.674-.529*11**.1)
 ntstat=1.1 if m==14 else 1.6 if m in [6,7,12,13] else 2.5
 ref=[dynamic,static,800*dynamic*rough/smin,800*ntstat*static/smin,4*dynamic*rough,4*ntstat*static]
 out=(D*6)();f((D*8)(m,s,s,b,qs,ys,smin,3e6),out);actual=list(out)
 bad=[i for i,(x,y) in enumerate(zip(actual,ref)) if not math.isfinite(x) or not math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)]
 row=dict(input=[m,s,s,b,qs,ys,smin,3e6],actual=actual,reference=ref);rows.append(row)
 if bad:errors.append(dict(**row,indices=bad))
a.output.write_text(json.dumps(dict(calls=len(rows),errors=errors,rows=rows,scope='table anchors, sigmaS=sigma02, reference lifetime only; proof/yield selection and intermediate strengths remain unresolved'),indent=2,allow_nan=False),encoding='utf-8');print('Notch/safety calls',len(rows),'differences',len(errors));sys.exit(bool(errors) and not a.allow_differences)
