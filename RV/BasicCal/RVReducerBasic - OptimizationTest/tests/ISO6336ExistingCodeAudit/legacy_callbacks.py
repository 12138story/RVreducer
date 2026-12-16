"""Legacy root clipping diagnostic and callback/direct-ZJ state comparison.
Reference interval is independent signed line-of-action geometry, conditional
on the supplied legacy dFa/dFf; no cutter-generation acceptance is implied.
"""
import ctypes,json,math,os,itertools,argparse
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--allow-differences',action='store_true');p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);lib=ctypes.CDLL(str(a.dll.resolve()))
for name in ['ExistingLegacyGeometry','ExistingOptimizationCallback']:getattr(lib,name).argtypes=[P,P];getattr(lib,name).restype=None
lib.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];lib.CalInvGearStress2.restype=None
f=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
legacy=[];callbacks=[]
for z1,z2,beta,x1,x2 in itertools.product([20,30,40],[60,100],[0,math.pi/12],[-.2,0,.2],[-.2,0,.2]):
 mn=4;an=math.pi/9;at=math.atan(math.tan(an)/math.cos(beta));iv=math.tan(at)-at+2*(x1+x2)*math.tan(an)/(z1+z2);lo,hi=0,1.2
 for _ in range(90):
  mid=(lo+hi)/2
  if math.tan(mid)-mid<iv:lo=mid
  else:hi=mid
 aw=mn*(z1+z2)*math.cos(at)/(2*math.cos(beta)*math.cos((lo+hi)/2))
 params=[z1,z2,mn,an,beta,aw,40,x1,x2];out=(D*18)();lib.ExistingLegacyGeometry((D*9)(*params),out);v=list(out);assert all(math.isfinite(x) for x in v)
 rb=[v[2]/2,v[3]/2];tip=[math.sqrt((v[4+j]/2)**2-rb[j]**2) for j in [0,1]];root=[math.sqrt(max(0,(v[12+j]/2)**2-rb[j]**2)) for j in [0,1]];span=aw*math.sin(v[8]);lower=max(root[0],0,span-tip[1]);upper=min(tip[0],span,span-root[1]);ref=max(0,upper-lower)
 restricted=lower>max(0,span-tip[1])+1e-9 or upper<min(tip[0],span)-1e-9
 legacy.append(dict(input=params,actual=v,reference_length=ref,root_limited=restricted,interval=[lower,upper],difference=v[9]-ref,scope='conditional interval diagnostic, legacy root generation unaccepted'))
for name,case in f['cases'].items():
 for x,mode in itertools.product([-.1,0,.1,.2,.3],[0,1]):
  data=case['input'];results=[]
  for choice in [mode,mode+2]:
   o=(D*284)();lib.CalInvGearStress2((I*34)(*f['divide']),(D*174)(*data),o);assert all(math.isfinite(t) for t in o)
   out=(D*22)();lib.ExistingOptimizationCallback((D*3)(x,data[4]+data[35],choice),out);results.append(list(out))
  assert all(math.isfinite(t) for r in results for t in r)
  differences=[i for i,(v,w) in enumerate(zip(*results)) if not math.isclose(v,w,rel_tol=1e-12,abs_tol=1e-12)]
  callbacks.append(dict(fixture=name,x=x,mode=mode,callback=results[0],direct=results[1],difference_fields=differences))
endpoint_errors=[]
for c in legacy:
 v=c['actual'];low,high=c['interval'];rb1,rb2=v[2]/2,v[3]/2;span=c['input'][5]*math.sin(v[8])
 refs=[2*math.hypot(rb1,low),2*math.hypot(rb2,span-high),2*math.hypot(rb1,high),2*math.hypot(rb2,span-low)]
 if not all(math.isclose(x,y,rel_tol=1e-11,abs_tol=1e-10) for x,y in zip(v[14:18],refs)):endpoint_errors.append(c['input'])
r=dict(endpoint_errors=endpoint_errors,legacy_cases=len(legacy),legacy_discrepancies=sum(abs(c['difference'])>1e-8 for c in legacy),root_limited_cases=sum(c['root_limited'] for c in legacy),callback_cases=len(callbacks),callback_differences=sum(bool(c['difference_fields']) for c in callbacks),legacy=legacy,callbacks=callbacks)
a.output.write_text(json.dumps(r,indent=2,allow_nan=False),encoding='utf-8');print({k:v for k,v in r.items() if k not in ['legacy','callbacks']})

if not a.allow_differences and (r["legacy_discrepancies"] or r["callback_differences"] or endpoint_errors):raise SystemExit(1)
