"""Actual-product/observer correspondence for contact-life combination inputs."""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--reference',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));ref=ctypes.CDLL(str(a.reference.resolve()))
for dll in [lib,ref]:
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
 dll.CalGeometry.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalGeometry.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));rows=[]
for flag1,flag2,target,smin in itertools.product([0,1],[0,1],[1e4,1e5,6e5,2e6,1e7,5e7,1e9,1e10],[1,1.3]):
 data=fixture['cases']['baseline']['input'].copy();data[106]=flag1;data[122]=flag2;data[146]=smin;data[163]=target/(60*data[162])
 for geometry in [False,True]:
  values=data.copy()
  if geometry:values[63]=math.degrees(values[63]);values[64]=math.degrees(values[64])
  outs=[]
  for dll in [lib,ref]:
   inp=(D*174)(*values);out=(D*(231 if geometry else 284))()
   if geometry:dll.CalGeometry(inp,out)
   else:dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out)
   assert list(inp)==values and all(math.isfinite(x) for x in out);outs.append(list(out))
  assert all(math.isclose(x,y,rel_tol=1e-12,abs_tol=1e-12) for x,y in zip(*outs)),(flag1,flag2,target,smin,geometry)
  rows.append(dict(input=[flag1,flag2,target,smin],geometry=geometry,output=outs[0]))
a.output.write_text(json.dumps(dict(interface_calls=len(rows),rows=rows,errors=[],scope='product/observer correspondence only; independent factor/endpoint proof is in contact_life.py; no deferred hardness conversion proof'),indent=2,allow_nan=False),encoding='utf-8');print('Contact-life public product/observer interface calls:',len(rows),'differences: 0')
