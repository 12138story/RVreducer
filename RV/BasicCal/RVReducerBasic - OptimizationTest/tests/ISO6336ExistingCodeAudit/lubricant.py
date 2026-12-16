"""NC-04 independent corrected ISO 6336-2:2019 lubricant/velocity references.
Synthetic factor calls are not complete engineering cases. Public cases preserve
example geometry, compare all outputs, and isolate the changed multiplier only.
"""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--dependency-dir',action='append',default=[]);p.add_argument('--allow-differences',action='store_true');a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]]
D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None
for dll in [lib]+([old] if old else []):
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
 dll.CalGeometry.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalGeometry.restype=None
f=lib.ExistingLubricantFactors;f.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];f.restype=None
obs=lib.ExistingObservedLubricant;obs.argtypes=[ctypes.POINTER(D)];obs.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));base=fixture['cases']['baseline']['input'];errors=[];factors=[];public=[]
def call(dll,data):
 inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out)
 assert list(inp)==data and all(math.isfinite(x) for x in out),'nonfinite public output or modified input'
 return list(out)
def reference(s,v40,v50,speed):
 # Independent table selection then affine form of (42), (49); (43) per 2020-11 correction.
 c=.83 if s<850 else .91 if s>1200 else .6357+s/4375
 oil=v40 if v50 < -1000 else v50
 k=134 if v50 < -1000 else 80
 t=4/(1.2+k/oil)**2
 w=2/math.sqrt(.8+32/speed)
 return [t+(1-t)*c,w+(1-w)*(c+.02)]
def close(x,y):return math.isfinite(x) and math.isfinite(y) and math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)
strengths=[849.9,850,850.1,1000,1199,1200,1200.1,1500]
for s,oil,speed,mode in itertools.product(strengths,[32,120,320],[.5,3,15],['v40','v50']):
 call(lib,base);v40=oil;v50=-9999 if mode=='v40' else oil
 out=(D*6)();f((D*4)(s,v40,v50,speed),out);actual=list(out);ref=reference(s,v40,v50,speed)
 row=dict(input=[s,v40,v50,speed],actual=actual,reference=ref)
 assert all(math.isfinite(x) for x in actual)
 if any(not close(x,y) for x,y in zip(actual[:2],ref)) or actual[3:]!=[1,1,1]:errors.append(dict(kind='factor',**row))
 factors.append(row)
for s,pairmode in itertools.product(strengths,['equal','pinion_min','gear_min']):
 data=base.copy();data[97]=s if pairmode!='gear_min' else 1600;data[113]=s if pairmode!='pinion_min' else 1600
 current=call(lib,data);o=(D*7)();obs(o);observed=list(o);ref=reference(s,*observed[1:4]);row=dict(strength=s,pairmode=pairmode,observed=observed,reference=ref,sigma_HP=[current[2],current[144]])
 if observed[0]!=s or any(not close(x,y) for x,y in zip(observed[4:6],ref)):errors.append(dict(kind='public_factor',**row))
 if old:
  previous=call(old,data)
  oldc=s/437.5+.6357 if 850<s<1200 else .83 if s<850 else .91
  t=4/(1.2+134/observed[1])**2 if observed[2]<-1000 else 4/(1.2+80/observed[2])**2
  w=2/math.sqrt(.8+32/observed[3]);oldzl=t+(1-t)*oldc;oldzv=w+(1-w)*(oldc+.02)
  # Product sigmaHP is multiplicative in ZL*Zv; all other factors are unchanged.
  expected=[previous[k]*ref[0]*ref[1]/(oldzl*oldzv) for k in [2,144]]
  row['previous_sigma_HP']=[previous[2],previous[144]];row['reference_sigma_HP_multiplier_only']=expected
  changed=[i for i,(x,y) in enumerate(zip(current,previous)) if not close(x,y)]
  row['changed_indices']=changed
  if any(not close(current[k],v) for k,v in zip([2,144],expected)) or any(i not in [2,144] for i in changed):errors.append(dict(kind='public_impact',**row))
  # Geometry entry uses degrees and must remain identical and finite on these example cases.
  geo=data.copy();geo[63]=math.degrees(geo[63]);geo[64]=math.degrees(geo[64]);outs=[]
  for dll in [lib,old]:
   buf=(D*174)(*geo);g=(D*231)();dll.CalGeometry(buf,g);assert list(buf)==geo and all(math.isfinite(x) for x in g);outs.append(list(g))
  if any(not close(x,y) for x,y in zip(*outs)):errors.append(dict(kind='geometry_changed',strength=s,pairmode=pairmode))
 public.append(row)
for name,case in fixture['cases'].items():
 out=call(lib,case['input'])
 for k,v in case['expected'].items():assert abs(out[int(k)]-v)<1e-6,(name,k,out[int(k)],v)
a.output.write_text(json.dumps(dict(factor_calls=len(factors),public_cases=len(public),factors=factors,public=public,errors=errors,scope='factor formulas and paired-min routing; public multiplier isolation is not independent proof of all contact factors; four existing example stress references unchanged'),indent=2,allow_nan=False),encoding='utf-8')
print('Factor calls',len(factors),'public cases',len(public),'differences',len(errors));sys.exit(bool(errors) and not a.allow_differences)
