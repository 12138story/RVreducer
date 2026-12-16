"""NC-08: independent table-13 flexibility plus controlled 1/zn2 limit checks.
Internal strength is explicitly not accepted. NaN/invalid values are not passes.
"""
import argparse,ctypes,json,math,os,itertools
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--allow-differences',action='store_true');p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None
for dll in [lib]+([old] if old else []):
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
 dll.ExistingObservedStiffness.argtypes=[ctypes.POINTER(D)];dll.ExistingObservedStiffness.restype=None
 dll.ExistingStiffnessShift.argtypes=[ctypes.POINTER(D)];dll.ExistingStiffnessShift.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));base=fixture['cases']['baseline']['input'];rows=[];errors=[]
def close(x,y):return math.isfinite(x) and math.isfinite(y) and math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)
def call(dll,data,shift=None):
 inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out);assert list(inp)==data
 if shift is not None:dll.ExistingStiffnessShift((D*2)(*shift))
 o=(D*25)();dll.ExistingObservedStiffness(o)
 # Only stiffness/load-factor observations must be valid. Internal root stress
 # has known applicability problems and is never counted as an accepted result.
 assert all(math.isfinite(x) for x in o[:23]),'nonfinite stiffness or load factor'
 assert o[2]>0 and o[3]>0 and o[4]>0
 return list(out),list(o)
def geometry(z2,torque,rpm):
 d=base.copy();d[0]=20;d[31]=z2;d[62]=4;d[63]=math.pi/9;d[64]=0;d[65]=4*(abs(z2)-20)/2;d[161]=torque;d[162]=rpm
 for off in [0,31]:
  d[off+2]=40;d[off+3]=1;d[off+4]=0;d[off+5]=.25;d[off+13]=0
  for j in [7,8,9,12,14,15,16,17,18,19,20]:d[off+j]=0
 return d
def check(name,data,shift=None):
 out,o=call(lib,data,shift);x1,x2=shift if shift is not None else [data[4],data[35]]
 # Independent polynomial grouped by powers of x from ISO table13 (PDF81).
 beta=data[64];at=math.atan(math.tan(data[63])/math.cos(beta));bb=math.atan(math.tan(beta)*math.cos(at));zn1=data[0]/(math.cos(bb)**2*math.cos(beta));zn2=data[31]/data[0]*zn1
 inv2=0 if data[31]<0 else 1/zn2
 q=.04723+.15551/zn1+.25791*inv2+x1*(-.00635-.11654/zn1)+x2*(-.00193-.24188*inv2)+.00529*x1*x1+.00182*x2*x2
 load=o[12]*o[13]*o[14]/o[15]
 cp=(.8*o[8]*o[9]*math.cos(beta)/q)*(min(1,load/100)**.25)
 refs=[zn1,zn2,q,1/q,cp,cp*(.75*o[11]+.25),.85*cp*(.75*o[11]+.25)]
 # Listed geometries have beta0 and ea>=1.2; no unrelated branch acceptance.
 assert o[11]>=1.2
 bad=[i for i,(x,y) in enumerate(zip(o[:7],refs)) if not close(x,y)]
 r=dict(name=name,geometry=[data[0],data[31],data[62],data[65]],torque=data[161],rpm=data[162],shift=shift,observed=o,reference=refs,failures=bad,scope='controlled stiffness algebra only' if shift else 'internal geometry/stiffness only; no full strength acceptance')
 if old:
  prev,b=call(old,data,shift);r['previous_observed']=b;r['coupled_load_changes']={k:[b[i],o[i]] for k,i in [('Kv',18),('KHbeta',19),('KFbeta',20),('KHalpha',21),('KFalpha',22)]}
  if b[:2]!=o[:2]:bad.append('actual_zn_geometry_changed')
  if data[31]>0:
   if out!=prev:bad.append('external_public_output_changed')
   if o!=b:bad.append('external_observation_changed')
 rows.append(r)
 if bad:errors.append(r)
for z2,t,rpm in itertools.product([-60,-80,-100],[80,400],[60,360]):check(f'internal_{z2}_{t}_{rpm}',geometry(z2,t,rpm))
for shift in [(0,0),(.2,0),(.2,-.2),(.3,.1),(-.1,-.2)]:check('controlled_internal_shift',geometry(-80,400,360),shift)
for name,c in fixture['cases'].items():
 out,o=call(lib,c['input']);assert all(math.isfinite(x) for x in out),name
 for k,v in c['expected'].items():assert abs(out[int(k)]-v)<1e-6,(name,k)
 if old:
  prev,b=call(old,c['input']);assert out==prev and o==b,name
# Exact external baseline invariance is also checked through 5 controlled shifts.
for shift in [(0,0),(.2,0),(.2,-.2),(.3,.1),(-.1,-.2)]:check('controlled_external_shift',base,shift)
a.output.write_text(json.dumps(dict(rows=rows,errors=errors,internal_geometries=12,controlled_internal_calls=5,controlled_external_calls=5,scope='q/c stiffness and observed coupled factors only; CB and other unchanged factors used as observed inputs; internal YS applicability remains unaccepted'),indent=2,allow_nan=False),encoding='utf-8');print('Stiffness checks:',len(rows),'failed:',len(errors));assert a.allow_differences or not errors
