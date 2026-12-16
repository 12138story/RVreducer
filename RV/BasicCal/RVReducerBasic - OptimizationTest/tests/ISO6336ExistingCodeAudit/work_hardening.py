"""ZW lower bound and target-wheel assignments only; no HB conversion acceptance."""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--stage',choices=['before','floor','fixed'],default='fixed');p.add_argument('--dependency-dir',action='append',default=[]);p.add_argument('--allow-differences',action='store_true');a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None
for dll in [lib]+([old] if old else []):
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
 dll.CalGeometry.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalGeometry.restype=None
 dll.ExistingObservedWorkHardening.argtypes=[ctypes.POINTER(D)];dll.ExistingObservedWorkHardening.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));rows=[];errors=[]
def close(x,y):return math.isfinite(x) and math.isfinite(y) and math.isclose(x,y,rel_tol=1e-11,abs_tol=1e-11)
def call(dll,data):
 inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out);assert list(inp)==data and all(math.isfinite(x) for x in out)
 o=(D*13)();dll.ExistingObservedWorkHardening(o);assert all(math.isfinite(x) for x in o)
 return list(out),list(o)
# Enumeration combinations exercise the already-implemented routing; only Eh/V
# is claimed as the representative steel scenario. No metallurgy-library acceptance.
for m1,m2,hard2,ra in itertools.product([10,11,12],[8,9,13,14],[25,40,50],[.2,.5,1,3,10]):
 data=fixture['cases']['baseline']['input'].copy();data[101]=m1;data[117]=m2;data[103]=60;data[119]=hard2;data[153]=data[159]=ra
 out,o=call(lib,data);row=dict(input=dict(materials=[m1,m2],HRC=[60,hard2],RaH=ra),factors=o[:4],sigma_HP=[out[2],out[144]],static_HP=o[11:13]);bad=[]
 # Requirements independent of the disputed HB calculation.
 if o[1]<1-1e-12:bad.append('wheel_ZW_below_one')
 if not close(o[0],1):bad.append('pinion_dynamic_assignment')
 if not close(o[2],1):bad.append('pinion_static_assignment')
 if old:
  prev,b=call(old,data)
  # Isolate the two corrections from existing raw branch output, not a new
  # reference endorsement of the hardness conversion or raw magnitude.
  ref=[1,max(1,b[1]),1,b[3]] if a.stage=='fixed' else [max(1,b[0]),max(1,b[1]),b[2],b[3]]
  row['previous_factors']=b[:4];row['expected_isolated_corrections']=ref
  if any(not close(x,y) for x,y in zip(o[:4],ref)):bad.append('isolated_factor_impact')
  for i,k in enumerate([2,144]):
   if not close(out[k],prev[k]*ref[i]/b[i]):bad.append('public_multiplier_impact')
  for i in range(2):
   if not close(o[11+i],b[11+i]*ref[2+i]/b[2+i]):bad.append('static_multiplier_impact')
  changed=[k for k,(x,y) in enumerate(zip(out,prev)) if not close(x,y)];row['changed_indices']=changed
  if any(k not in [2,144] for k in changed):bad.append('unrelated_output_changed')
  # Geometry interface is unaffected; verify positive finite results throughout.
  geo=data.copy();geo[63]=math.degrees(geo[63]);geo[64]=math.degrees(geo[64]);gg=[]
  for dll in [lib,old]:
   buf=(D*174)(*geo);g=(D*231)();dll.CalGeometry(buf,g);assert list(buf)==geo and all(math.isfinite(x) for x in g);gg.append(list(g))
  if any(not close(x,y) for x,y in zip(*gg)):bad.append('geometry_changed')
 if a.stage=='floor':bad=[x for x in bad if x not in ['pinion_dynamic_assignment','pinion_static_assignment']]
 row['failures']=bad;rows.append(row)
 if bad:errors.append(row)
for name,c in fixture['cases'].items():
 out,o=call(lib,c['input'])
 assert o[:4]==[1,1,1,1],name
 for k,v in c['expected'].items():assert abs(out[int(k)]-v)<1e-6,(name,k)
a.output.write_text(json.dumps(dict(calls=len(rows),rows=rows,errors=errors,stage=a.stage,scope='ZW floor and wheel assignments only; legacy HB conversion retained and NOT accepted; enum routing is not material suitability validation; public multiplier isolation is not full contact formula proof'),indent=2,allow_nan=False),encoding='utf-8');print('ZW routing calls',len(rows),'failed rows',len(errors));sys.exit(bool(errors) and not a.allow_differences)
