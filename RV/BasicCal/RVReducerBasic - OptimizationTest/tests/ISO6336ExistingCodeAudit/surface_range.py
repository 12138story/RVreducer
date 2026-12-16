"""ISO6336-3:2019 14.3: existing Ra-to-Rz convention and Rz formula range.
The factor reference is conditional on Rz=6Ra; this is not measured root Rz
acceptance. Failed dynamic/reference factors are rejection tests, not valid stress.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--product',type=Path);p.add_argument('--allow-differences',action='store_true');p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None;product=ctypes.CDLL(str(a.product.resolve())) if a.product else None
for dll in [d for d in [lib,old,product] if d]:dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];dll.CalInvGearStress2.restype=None
lib.ExistingLifeSizeSurface.argtypes=[P,P];lib.ExistingLifeSizeSurface.restype=None
lib.ExistingObservedBendingLife.argtypes=[P];lib.ExistingObservedBendingLife.restype=None
lib.ExistingObservedWorkHardening.argtypes=[P];lib.ExistingObservedWorkHardening.restype=None
errors=[];rows=[];public=[]
# Boundary is evaluated after the product's existing double-precision conversion.
ras=[0,.5/6,math.nextafter(1/6,0),1/6,math.nextafter(1/6,math.inf),10/6,math.nextafter(40/6,0),40/6,math.nextafter(40/6,math.inf),8,20,-.1,math.nan,math.inf]
for material,ra in itertools.product(range(1,15),ras):
 rz=6*ra;valid=math.isfinite(rz) and 0<=rz<=40
 if material in [1,2]:ref=1.07 if rz<1 else 5.306-4.203*(rz+1)**.01
 elif material in [6,7,12,13,14]:ref=1.025 if rz<1 else 4.299-3.259*(rz+1)**.005
 else:ref=1.12 if rz<1 else 1.674-.529*(rz+1)**.1
 out=(D*6)();lib.ExistingLifeSizeSurface((D*4)(material,3e6,5,ra),out)
 ok=math.isfinite(out[4]) and math.isclose(out[4],ref,rel_tol=1e-12,abs_tol=1e-12) if valid else math.isnan(out[4])
 ok=ok and out[5]==1
 if not ok:errors.append(dict(kind='factor',case=len(rows)))
 rows.append(dict(material=material,Ra=ra,Rz=rz,valid_formula=valid,actual=list(out),reference=ref if valid else None,passed=ok))
f=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
def call(dll,data):
 src=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*f['divide']),src,out);assert list(src)==data;return list(out)
for ra1,ra2,cycles in itertools.product([1,40/6,8],[1,8],[1e3,1e5,1e8]):
 data=f['cases']['baseline']['input'].copy();data[154]=ra1;data[160]=ra2;data[153]=.5;data[159]=1.5;data[163]=cycles/(60*data[162]);output=call(lib,data);life=(D*24)();lib.ExistingObservedBendingLife(life);wh=(D*13)();lib.ExistingObservedWorkHardening(wh)
 assert wh[7]==3 and wh[8]==9,'contact Ra mapping'
 for j,ra in enumerate([ra1,ra2]):
  state=list(life)[12*j:12*(j+1)];n=state[0];reference_valid=6*ra<=40;static_plateau=n<=1000
  ok=(math.isfinite(state[5]) if reference_valid else math.isnan(state[5])) and math.isfinite(state[9])
  # Static stress's roughness factor is defined as unity, even if the reference
  # formula is outside its domain. Finite-life paths need the reference endpoint.
  expectedfinite=reference_valid or static_plateau
  ok=ok and (math.isfinite(output[142*j+5]) if expectedfinite else math.isnan(output[142*j+5]))
  if not ok:errors.append(dict(kind='public',case=len(public),gear=j))
  assert math.isfinite(output[142*j+4]) and math.isfinite(state[11]),'actual stress/static safety changed validity'
 oldout=call(old,data) if old else None
 if oldout:
  assert all(x==y for i,(x,y) in enumerate(zip(output,oldout)) if i%142!=5),'unrelated public output changed'
  for j,ra in enumerate([ra1,ra2]):
   if 6*ra<=40 or cycles<=1000:assert output[142*j+5]==oldout[142*j+5],'valid or static result changed'
 if product:
  compare=call(product,data)
  for x,y in zip(output,compare):
   if math.isfinite(x):assert math.isfinite(y) and math.isclose(x,y,rel_tol=1e-12,abs_tol=1e-12)
   else:assert math.isnan(x) and math.isnan(y) # rejection correspondence only
 public.append(dict(input=[ra1,ra2,cycles],output=output,life=list(life),observed_contact_Rz=[wh[7],wh[8]],baseline=oldout))
for name,c in f['cases'].items():
 out=call(lib,c['input']);assert all(math.isfinite(x) for x in out)
 if old:assert out==call(old,c['input'])
 if product:assert out==call(product,c['input'])
 for i,v in c['expected'].items():assert abs(out[int(i)]-v)<1e-6

def safe(v):
 if isinstance(v,float) and not math.isfinite(v):return 'NaN' if math.isnan(v) else ('+Infinity' if v>0 else '-Infinity')
 if isinstance(v,list):return [safe(x) for x in v]
 if isinstance(v,dict):return {k:safe(x) for k,x in v.items()}
 return v
r=dict(factor_cases=len(rows),valid_factor_cases=sum(c['valid_formula'] for c in rows),rejection_factor_cases=sum(not c['valid_formula'] for c in rows),public_inputs=len(public),public_gear_checks=2*len(public),errors=errors,rows=rows,public=public);a.output.write_text(json.dumps(safe(r),indent=2,allow_nan=False),encoding='utf-8');print('Surface range:',len(rows),'factor cases;',len(public),'public; differences',len(errors))
if errors and not a.allow_differences:raise SystemExit(1)
