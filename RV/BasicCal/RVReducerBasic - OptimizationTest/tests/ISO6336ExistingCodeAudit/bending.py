"""Existing Ybeta/YB/YDT functions. Formula checks != full bending validation."""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;f=lib.ExistingBendingFactors;f.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];f.restype=None
rows=[];errors=[];avoided=[]
for mn,beta,overlap,sign,ratio,quality,ea in itertools.product([2,8],[0,15.8,25,30,35],[0,.5,1,1.000001,1.5],[1,-1],[.500001,1.199999,1.2,1.200001] ,[3,4,5],[2.05,2.050001,2.5,2.500001]):
 # Only admissible rim intervals here. Internal thresholds are checked separately.
 if sign<0:continue
 q=[mn,math.radians(beta),overlap,ratio,sign,quality,ea];out=(D*5)();f((D*7)(*q),out)
 effective=min(beta,30);yb=(1-min(overlap,1)*effective/120)/math.cos(math.radians(effective))**3
 rim=1 if ratio>=1.2 else 1.6*math.log(2.242/ratio)
 deep=1 if quality>4 or ea<=2.05 else (-.666*ea+2.366 if ea<=2.5 else .7)
 actual=list(out);ref=[yb,rim,deep]
 bad=[i for i,(u,v) in enumerate(zip(actual,ref)) if not math.isclose(u,v,rel_tol=1e-10,abs_tol=1e-10)]
 row=dict(input=q,actual=actual,reference=ref,scope='beta>25 requires experience' if beta>25 else 'formula_only');rows.append(row)
 if bad:errors.append(dict(**row,indices=bad))
for mn,ratio in itertools.product([2,8],[1.750001,2,2.5,3.499999,3.5,3.500001,5]):
 q=[mn,0,0,ratio,-1,5,2];out=(D*5)();f((D*7)(*q),out);ref=1 if ratio>=3.5 else 1.15*math.log(8.324/ratio)
 row=dict(input=q,actual=list(out),reference=[1,ref,1],scope='internal_rim_function_only');rows.append(row)
 if not math.isclose(out[1],ref,rel_tol=1e-10,abs_tol=1e-10):errors.append(row)
# Outside allowed thin rim ranges: characterize existing flag only, not stress acceptance.
for sign,ratio in [(1,.5),(1,.4),(-1,1.75),(-1,1.5)]:
 q=[2,0,0,ratio,sign,5,2];out=(D*5)();f((D*7)(*q),out);avoided.append(dict(input=q,result=list(out),status='shall_be_avoided_not_validated'))
 assert out[4]==1
result=dict(cases=rows,avoided=avoided,errors=errors,limitations=['YDT single-gear arithmetic only; pair worst-quality and actual profile modification applicability unresolved','beta>25 requires experience','internal rim function != complete internal gear calculation'])
a.output.write_text(json.dumps(result,indent=2,allow_nan=False),encoding='utf-8');print('Existing bending factor calls:',len(rows),'avoided characterization:',len(avoided),'differences:',len(errors));sys.exit(bool(errors))
