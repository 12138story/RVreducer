"""NC-08 product/observer correspondence: internal finite geometry subset only.
Excluded full internal outputs are inventoried as unaccepted, never NaN-equal passes.
"""
import argparse,ctypes,json,math,os,itertools
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--reference',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));ref=ctypes.CDLL(str(a.reference.resolve()))
for dll in [lib,ref]:dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));rows=[]
# Exported geometry fields only; no contact/root stress acceptance for internal.
indices=[142*j+k for j in [0,1] for k in [13,17,21,22,62,63,64,65]]
def call(dll,data):
 inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out);assert list(inp)==data;return list(out)
for z2,t,rpm in itertools.product([-60,-80,-100],[80,400],[60,360]):
 d=fixture['cases']['baseline']['input'].copy();d[0]=20;d[31]=z2;d[62]=4;d[63]=math.pi/9;d[64]=0;d[65]=4*(abs(z2)-20)/2;d[161]=t;d[162]=rpm
 for off in [0,31]:
  d[off+2]=40;d[off+3]=1;d[off+4]=0;d[off+5]=.25;d[off+13]=0
  for k in [7,8,9,12,14,15,16,17,18,19,20]:d[off+k]=0
 outs=[call(dll,d) for dll in [lib,ref]]
 for k in indices:assert all(math.isfinite(o[k]) for o in outs) and math.isclose(outs[0][k],outs[1][k],rel_tol=1e-12,abs_tol=1e-12)
 rows.append(dict(input=[20,z2,t,rpm],checked_finite_geometry={str(k):outs[0][k] for k in indices},unaccepted_nonfinite_product_indices=[i for i,x in enumerate(outs[0]) if not math.isfinite(x)],unaccepted_nonfinite_probe_indices=[i for i,x in enumerate(outs[1]) if not math.isfinite(x)],scope='internal geometry correspondence only; full output not accepted'))
for name,c in fixture['cases'].items():
 outs=[call(dll,c['input']) for dll in [lib,ref]];assert all(math.isfinite(x) for o in outs for x in o) and outs[0]==outs[1]
 rows.append(dict(name=name,scope='external full output correspondence'))
a.output.write_text(json.dumps(dict(rows=rows,errors=[],scope='12 internal finite geometry subsets plus four external full outputs; NaN excluded as unaccepted, never compared for a pass'),indent=2,allow_nan=False),encoding='utf-8');print('NC08 correspondence: 12 internal geometry subsets + 4 external outputs; internal full strength UNACCEPTED')
