"""Independent ISO 6336-3:2019 table 3/table 5 and 14.3 formula checks."""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);p.add_argument('--allow-differences',action='store_true');a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;f=lib.ExistingLifeSizeSurface;f.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];f.restype=None
rows=[];errors=[]
for material,n,mn,rz in itertools.product(range(1,15),[999,1000,1001,9999,10000,10001,1e5,3e6,1e8,1e10],[5,5.00001,8,24.99999,25,25.00001,27,29.99999,30,30.00001],[.5,1,1.00001,10,40]):
 # Existing enum: 1 St,2 StCast,3 GTS,4/5 GGG perl/bai,6 ferr,7 GG,
 # 8/9 V/VCast,10 Eh,11 IF,12 NT,13 NV nitr,14 NV nitrocar.
 static=1.1 if material==14 else 1.6 if material in [6,7,12,13] else 2.5
 start=1e3 if material in [6,7,10,11,12,13,14] else 1e4
 if n<=start:life=static
 elif n<3e6:life=static**(math.log(3e6/n)/math.log(3e6/start))
 elif n<1e10:life=.85**(math.log(n/3e6)/math.log(1e10/3e6))
 else:life=.85
 if material in [6,7]:size=1 if mn<=5 else 1.075-.015*mn if mn<25 else .7
 elif material in [10,11,12,13,14]:size=1 if mn<=5 else 1.05-.01*mn if mn<25 else .8
 else:size=1 if mn<=5 else 1.03-.006*mn if mn<30 else .85
 if material in [1,2]:surface=1.07 if rz<1 else 5.306-4.203*(rz+1)**.01
 elif material in [6,7,12,13,14]:surface=1.025 if rz<1 else 4.299-3.259*(rz+1)**.005
 else:surface=1.12 if rz<1 else 1.674-.529*(rz+1)**.1
 out=(D*6)();f((D*4)(material,n,mn,rz/6),out)
 actual=list(out);reference=[life,static,size,1,surface,1]
 bad=[i for i,(x,y) in enumerate(zip(actual,reference)) if not math.isfinite(x) or not math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)]
 row=dict(input=[material,n,mn,rz],actual=actual,reference=reference);rows.append(row)
 if bad:errors.append(dict(**row,indices=bad))
result=dict(calls=len(rows),errors=errors,rows=rows,scope='existing factors, 14 material enum values, independent formulas; no full engineering or finite-life permissible-stress acceptance')
a.output.write_text(json.dumps(result,indent=2,allow_nan=False),encoding='utf-8');print('Life/size/surface calls',len(rows),'differences',len(errors));sys.exit(bool(errors) and not a.allow_differences)
