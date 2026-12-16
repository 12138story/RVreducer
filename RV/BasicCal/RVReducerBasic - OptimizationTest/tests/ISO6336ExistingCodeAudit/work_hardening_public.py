"""Actual-product/observer correspondence for the ZW correction test inputs."""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--reference',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));ref=ctypes.CDLL(str(a.reference.resolve()))
for dll in [lib,ref]:
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
 dll.CalGeometry.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalGeometry.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));rows=[]
for m1,m2,hard,ra in itertools.product([10,11,12],[8,9,13,14],[25,40,50],[.2,.5,1,3,10]):
 data=fixture['cases']['baseline']['input'].copy();data[101]=m1;data[117]=m2;data[103]=60;data[119]=hard;data[153]=data[159]=ra
 for geometry in [False,True]:
  values=data.copy()
  if geometry:values[63]=math.degrees(values[63]);values[64]=math.degrees(values[64])
  outs=[]
  for dll in [lib,ref]:
   inp=(D*174)(*values);out=(D*(231 if geometry else 284))()
   if geometry:dll.CalGeometry(inp,out)
   else:dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out)
   assert list(inp)==values and all(math.isfinite(x) for x in out);outs.append(list(out))
  assert all(math.isclose(x,y,rel_tol=1e-12,abs_tol=1e-12) for x,y in zip(*outs)),(m1,m2,hard,ra,geometry)
  rows.append(dict(input=[m1,m2,hard,ra],geometry=geometry,output=outs[0]))
a.output.write_text(json.dumps(dict(interface_calls=len(rows),rows=rows,errors=[],scope='product/observer correspondence only; no independent HB conversion or material classification proof'),indent=2,allow_nan=False),encoding='utf-8');print('ZW public product/observer interface calls:',len(rows),'differences: 0')
