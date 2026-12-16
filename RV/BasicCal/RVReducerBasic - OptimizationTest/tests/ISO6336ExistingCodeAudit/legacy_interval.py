"""Controlled interval failure contract, conditional on supplied boundaries.
Not a manufacturing process model or a valid full-strength engineering case.
"""
import argparse,ctypes,os,math,json
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;lib=ctypes.CDLL(str(a.dll.resolve()));fn=lib.ExistingLegacyInterval;fn.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];fn.restype=None
# Vary each physical bound independently and include empty/tangent/no-real-tip.
cases=[('overlap',[20,40,30,50,20,40,20]),('root1',[20,40,30,50,25,40,20]),('root2',[20,40,30,50,20,45,20]),('below_base_root',[20,40,30,50,18,38,20]),('reflected_tip',[20,40,30,80,20,40,20]),('empty',[20,40,22,42,20,40,50]),('tangent',[20,40,20,40,20,40,0]),('tip_below_base',[20,40,19,50,20,40,20]),('root_beyond_tip',[20,40,30,50,60,40,20])]
for k in range(7):
 for bad in [math.nan,math.inf,-1,0]:
  values=[20,40,30,50,20,40,20];values[k]=bad;cases.append((f'invalid_{k}_{bad}',values))
rows=[];errors=[]
for name,p in cases:
 out=(D*8)();fn((D*7)(*p),out);v=list(out);db1,db2,t1,t2,r1,r2,span=p
 valid=all(math.isfinite(x) and x>0 for x in p) and t1>=db1 and t2>=db2
 if valid:
  tip1=math.sqrt(max(0,t1*t1-db1*db1))/2;tip2=math.sqrt(max(0,t2*t2-db2*db2))/2;root1=math.sqrt(max(0,r1*r1-db1*db1))/2;root2=math.sqrt(max(0,r2*r2-db2*db2))/2
  low=max(root1,0,span-tip2);high=min(tip1,span,span-root2);valid=high>low
 if valid:
  ref=[high-low,high-low,0,high-low,math.hypot(db1,2*low),math.hypot(db2,2*(span-high)),math.hypot(db1,2*high),math.hypot(db2,2*(span-low))];ok=all(math.isfinite(x) and math.isclose(x,y,rel_tol=1e-11,abs_tol=1e-10) for x,y in zip(v,ref))
 else:ref=None;ok=all(math.isnan(x) for x in v)
 if not ok:errors.append(name)
 rows.append(dict(name=name,input=[str(x) if not math.isfinite(x) else x for x in p],valid_interval=valid,actual=[str(x) if not math.isfinite(x) else x for x in v],reference=ref,passed=ok))
a.output.write_text(json.dumps(dict(cases=len(rows),finite_interval_cases=sum(r['valid_interval'] for r in rows),rejection_cases=sum(not r['valid_interval'] for r in rows),errors=errors,rows=rows),indent=2,allow_nan=False),encoding='utf-8');print('interval contracts',len(rows),'errors',errors)
if errors:raise SystemExit(1)
