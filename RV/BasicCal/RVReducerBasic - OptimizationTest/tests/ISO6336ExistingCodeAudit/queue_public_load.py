"""Q02 public input signs: compare stress magnitudes, not internal-gear strength."""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]]
D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));lib.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];lib.CalInvGearStress2.restype=None
f=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));rows=[]
for name,case in f['cases'].items():
 def call(data):
  out=(D*284)();lib.CalInvGearStress2((I*34)(*f['divide']),(D*174)(*data),out);return list(out)
 reference=call(case['input']);assert all(math.isfinite(v) for v in reference)
 for t,n in itertools.product([1,-1],[1,-1]):
  data=case['input'].copy();data[161]=t*abs(data[161]);data[162]=n*abs(data[162]);out=call(data)
  assert all(math.isfinite(v) for v in out)
  for g in [0,1]:
   for j in range(6):assert math.isclose(out[g*142+j],reference[g*142+j],rel_tol=1e-12,abs_tol=1e-9),(name,t,n,g,j)
  rows.append(dict(case=name,torque_sign=t,speed_sign=n,critical=[out[g*142+j] for g in [0,1] for j in range(6)]))
a.output.write_text(json.dumps(dict(cases=len(rows),rows=rows),indent=2,allow_nan=False));print('PASS',len(rows),'public external load-sign inputs, all 284 finite; 12 critical magnitudes invariant')
