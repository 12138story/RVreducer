"""EC-08 finite-life permissible bending stress from independent end points.
Controlled factors are not complete engineering cases; public routing checked separately.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--allow-differences',action='store_true');p.add_argument('--baseline',type=Path);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None
f=lib.ExistingFiniteLifeBending;f.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];f.restype=None
obs=lib.ExistingObservedBendingLife;obs.argtypes=[ctypes.POINTER(D)];obs.restype=None
for dll in [lib]+([old] if old else []):dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
oldf=None
if old and hasattr(old,'ExistingFiniteLifeBending'):
 oldf=old.ExistingFiniteLifeBending;oldf.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];oldf.restype=None
rows=[];public=[];errors=[]
def close(x,y):return math.isfinite(x) and math.isfinite(y) and math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)
def ns(m):return 1000 if m in [6,7,10,11,12,13,14] else 10000
def factors(m,qs,ys,mn,rz):
 s=300 if m in [1,2] else 500
 rho=.0445 if m in [1,2] else .0281 if m in [3,4,5,8,9] else .3095 if m in [6,7] else .003 if m in [10,11] else .1005
 if m in [1,2]:rho=.0833
 dyn=(1+math.sqrt(rho*.2*(1+2*qs)))/(1+math.sqrt(rho*1.2))
 if m in [1,2]:stat=(1+.93*(ys-1)*(200/s)**.25)/(1+.93*(200/s)**.25)
 elif m in [4,5,8,9]:stat=(1+.82*(ys-1)*(300/s)**.25)/(1+.82*(300/s)**.25)
 elif m==3:stat=.075*ys+.85
 elif m in [6,7]:stat=1
 elif m in [10,11]:stat=.44*ys+.12
 else:stat=.2*ys+.6
 if m in [1,2]:rough=1.07 if rz<1 else 5.306-4.203*(rz+1)**.01
 elif m in [6,7,12,13,14]:rough=1.025 if rz<1 else 4.299-3.259*(rz+1)**.005
 else:rough=1.12 if rz<1 else 1.674-.529*(rz+1)**.1
 size=1 if mn<=5 else 1.075-.015*mn if m in [6,7] else 1.05-.01*mn if m in [10,11,12,13,14] else 1.03-.006*mn
 nstat=1.1 if m==14 else 1.6 if m in [6,7,12,13] else 2.5
 return s,dyn,stat,rough,size,nstat
# Independent log-space interpolation, exactly through both standard end points.
def allowable(ref,stat,cycles,start):
 if cycles<=start:return stat
 if cycles<=3e6:
  t=math.log(cycles/start)/math.log(3e6/start)
  return math.exp((1-t)*math.log(stat)+t*math.log(ref))
 return ref*(.85**min(1,math.log(cycles/3e6)/math.log(1e10/3e6)))
for m,qs,ys,mn,rz,smin in itertools.product(range(1,15),[1,2.5],[1.5,2],[5,8],[.5,40],[1,1.5]):
 start=ns(m);cycles=sorted(set([1000,start,start*(1+1e-6),math.sqrt(start*3e6),1e5,3e6*(1-1e-6),3e6,3e6*(1+1e-6),1e8,1e10]))
 s,dyn,stat,rough,size,nstat=factors(m,qs,ys,mn,rz);ref=800*dyn*rough*size/smin;static=800*nstat*stat/smin
 for n in cycles:
  out=(D*12)();f((D*9)(m,s,300,qs,ys,smin,n,mn,rz),out);actual=list(out);assert all(math.isfinite(v) for v in actual)
  expected=allowable(ref,static,n,start)
  bad=[]
  for i,v in [(0,expected),(1,static),(2,expected*smin/200),(3,static*smin/200),(6,dyn),(7,stat),(8,rough),(9,1),(10,size),(11,1)]:
   if not close(actual[i],v):bad.append(i)
  row=dict(input=[m,s,300,qs,ys,smin,n,mn,rz],actual=actual,reference=dict(sigma_FPRef=ref,sigma_FPStatic=static,sigma_FP=expected),failures=bad)
  if oldf:
   previous=(D*12)();oldf((D*9)(m,s,300,qs,ys,smin,n,mn,rz),previous);assert all(math.isfinite(v) for v in previous)
   changed=[i for i,(x,y) in enumerate(zip(actual,previous)) if not close(x,y)];row['changed_indices']=changed
   allowed=[0,2] if n<3e6 else []
   if any(i not in allowed for i in changed):bad.append('unrelated_controlled_result_changed')
  rows.append(row)
  if bad:errors.append(dict(kind='controlled',**row))
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
def call(dll,data):
 inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out);assert list(inp)==data and all(math.isfinite(v) for v in out);return list(out)
for name,c in fixture['cases'].items():
 for target in [1e4,1e5,1e6,3e6,2e7,1e8]:
  data=c['input'].copy();data[163]=target/(60*data[162]);out=call(lib,data);o=(D*24)();obs(o);observed=list(o);assert all(math.isfinite(v) for v in observed)
  bad=[];refs=[]
  for j in [0,1]:
   n,flim,smin,yd,yds,yr,yx,ynt,ynts,stat,sf,sfs=observed[12*j:12*(j+1)];ref=flim*2*yd*yr*yx/smin;m=int(data[101+16*j]);expected=allowable(ref,stat,n,ns(m));refs.append(expected)
   if not close(out[5+142*j],expected) or not close(sf,expected*smin/out[4+142*j]):bad.append(j)
   assert n>=1000,'public partner below supported load-cycle floor'
  row=dict(name=name,target_cycles_pinion=target,observed=observed,sigma_FP=[out[5],out[147]],reference_endpoint_combination=refs,failures=bad)
  if old:
   previous=call(old,data);changed=[k for k,(x,y) in enumerate(zip(out,previous)) if not close(x,y)];row['changed_indices']=changed;row['previous_sigma_FP']=[previous[5],previous[147]]
   if any(k not in [5,147] for k in changed):bad.append('unrelated_public_output_changed')
  public.append(row)
  if bad:errors.append(dict(kind='public',**row))
 # Original long-life examples retain their existing independent stress references.
 out=call(lib,c['input'])
 for k,v in c['expected'].items():assert abs(out[int(k)]-v)<1e-6,(name,k)
a.output.write_text(json.dumps(dict(controlled_calls=len(rows),public_cases=len(public),errors=errors,rows=rows,public=public,scope='endpoint-combination proof; discrete material anchors, sigmaS=sigma02; not material-library or full ISO compliance; public endpoint observations used only for routing/combination'),indent=2,allow_nan=False),encoding='utf-8');print('Finite-life controlled calls',len(rows),'public cases',len(public),'differences',len(errors));assert a.allow_differences or not errors
