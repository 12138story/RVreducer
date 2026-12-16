"""EC-03 pair-call observations; synthetic contact ratios test factor routing only."""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;I=ctypes.c_int
init=lib.CalInvGearStress2;init.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];init.restype=None
f=lib.ExistingDeepPair;f.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];f.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text());case=next(iter(fixture['cases'].values()))
rows=[];errors=[]
for q1,q2,m1,m2,ea in itertools.product([3,4,5,6],[3,4,5,6],[0,1],[0,1],[2,2.05,2.050001,2.2,2.5,2.500001]):
 init((I*34)(*fixture['divide']),(D*174)(*case['input']),(D*284)())
 out=(D*4)();f((D*5)(q1,q2,m1,m2,ea),out)
 # ISO 6336-3:2019 10.1 worse pair class; 10.3 published constants.
 # Modification applicability intentionally unresolved: existing flag means deformation compensation.
 expected=1 if max(q1,q2)>4 or ea<=2.05 else 2.366-.666*ea if ea<=2.5 else .7
 actual=list(out);assert all(math.isfinite(x) for x in actual)
 bad=any(not math.isclose(x,expected,rel_tol=1e-12,abs_tol=1e-12) for x in actual[:2]) or actual[2:]!=[q1,q2]
 row=dict(input=[q1,q2,m1,m2,ea],actual=actual,reference_pair_quality_only=expected);rows.append(row)
 if bad:errors.append(row)
a.output.write_text(json.dumps(dict(calls=len(rows),errors=errors,rows=rows,scope='pair quality routing only; synthetic ea; modification flags do not establish trapezoidal loading; not full engineering acceptance'),indent=2),encoding='utf-8')
print('Pair calls',len(rows),'differences',len(errors))

assert not errors, "Pair-quality routing differences; inspect JSON"
