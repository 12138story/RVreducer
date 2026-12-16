"""Contact-life table5 factors and complete endpoint combination (5.4.4.1/.2).
Keeps existing table5 graph route; literal rounded equations7-10 are not silently
substituted for its permitted-pitting knots. Same-material controls avoid NC-14.
"""
import argparse,ctypes,json,math,os,itertools
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--allow-differences',action='store_true');p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None
for dll in [lib]+([old] if old else []):dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
f=lib.ExistingContactLifeFactor;f.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];f.restype=None
ctrl=lib.ExistingControlledContactLife;ctrl.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];ctrl.restype=None
obs=lib.ExistingObservedContactLife;obs.argtypes=[ctypes.POINTER(D)];obs.restype=None
oldctrl=None
if old and hasattr(old,'ExistingControlledContactLife'):oldctrl=old.ExistingControlledContactLife;oldctrl.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];oldctrl.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));base=fixture['cases']['baseline']['input'];factorrows=[];controlrows=[];public=[];errors=[]
def close(x,y):return math.isfinite(x) and math.isfinite(y) and math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)
def curve(m,flag):
 if m==14:return [(1e5,1.1),(2e6,1),(1e10,.85)]
 if m in [6,7,12,13]:return [(1e5,1.3),(2e6,1),(1e10,.85)]
 if flag:return [(6e5,1.6),(1e7,1.3),(1e9,1),(1e10,.85)]
 return [(1e5,1.6),(5e7,1),(1e10,.85)]
def point(knots,n):
 if n<=knots[0][0]:return knots[0][1]
 for (x0,y0),(x1,y1) in zip(knots,knots[1:]):
  if n<=x1:
   t=math.log(n/x0)/math.log(x1/x0);return math.exp((1-t)*math.log(y0)+t*math.log(y1))
 return knots[-1][1]
def permissible(ref,stat,m,flag,n):
 knots=curve(m,flag);start,rawstat=knots[0];knee=next(x for x,y in knots if y==1)
 if n<=start:return stat
 if n>=knee:return ref*point(knots,n)
 # Build the graph's normalized logarithmic ordinates independently; its middle
 # permitted-pitting knot is ln(1.3)/ln(1.6), not a new one-slope curve.
 wp=[(x,math.log(y)/math.log(rawstat)) for x,y in knots if x<=knee]
 for (x0,w0),(x1,w1) in zip(wp,wp[1:]):
  if n<=x1:
   t=math.log(n/x0)/math.log(x1/x0);w=(1-t)*w0+t*w1
   return math.exp(w*math.log(stat)+(1-w)*math.log(ref))
 raise AssertionError('missing interval')
def call(dll,data):
 inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out);assert list(inp)==data and all(math.isfinite(x) for x in out);return list(out)
cycles=[1000]+[n*d for n in [1e5,6e5,2e6,1e7,5e7,1e9,1e10] for d in [.999999,1,1.000001]]
for m,flag,n in itertools.product(range(1,15),[0,1],cycles):
 o=(D*3)();f((D*3)(m,flag,n),o);knots=curve(m,flag);ref=[n,point(knots,n),knots[0][1]];actual=list(o);bad=[i for i,(x,y) in enumerate(zip(actual,ref)) if not close(x,y)]
 row=dict(input=[m,flag,n],actual=actual,reference=ref,failures=bad);factorrows.append(row)
 if bad:errors.append(dict(kind='factor',**row))
controlledcycles=[1e4,1e5,1.00001e5,6e5,6.00001e5,2e6,2.00001e6,1e7,1.000001e7,5e7,5.00001e7,1e9,1.000001e9,1e10]
for m,flag,n,smin,oil,ra in itertools.product(range(1,15),[0,1],controlledcycles,[1,1.3],[46,320],[.5,3]):
 call(lib,base);o=(D*29)();params=[m,flag,n,smin,oil,ra];ctrl((D*6)(*params),o);actual=list(o);assert all(math.isfinite(x) for x in actual)
 # All controls use the same unchanged material limit and equal-material partners.
 # Corrected (43) has its high-strength plateau c=.91 at 1500MPa.
 c=.91;t=4/(1.2+134/oil)**2;zl=t+(1-t)*c
 v=2/math.sqrt(.8+32/actual[4]);zv=v+(1-v)*(c+.02)
 zr=(3/(6*ra*(10/actual[3])**(1/3)))**.08
 raw=curve(m,flag)[0][1];pref=1500*zl*zv*zr/smin;pstat=1500*raw/smin;expected=permissible(pref,pstat,m,flag,n);bad=[]
 for i,y in enumerate([zl,zv,zr]):
  if not close(actual[i],y):bad.append(i)
 for j in [0,1]:
  k=5+12*j;assert close(actual[k],n) and actual[k+3:k+5]==[1,1]
  for i,y in [(1,point(curve(m,flag),n)),(2,raw),(5,expected),(6,pstat),(7,expected*smin/actual[k+9]),(8,pstat*smin/actual[k+9])]:
   if not close(actual[k+i],y):bad.append(k+i)
 row=dict(input=params,actual=actual,reference=dict(sigma_HPRef=pref,sigma_HPStatic=pstat,sigma_HP=expected),failures=bad)
 if oldctrl:
  call(old,base);b=(D*29)();oldctrl((D*6)(*params),b);assert all(math.isfinite(x) for x in b)
  changed=[i for i,(x,y) in enumerate(zip(actual,b)) if not close(x,y)];row['changed_indices']=changed
  allowed=[10,12,22,24] if point(curve(m,flag),n)>1 else []
  if any(i not in allowed for i in changed):bad.append('unrelated_controlled_result_changed')
 controlrows.append(row)
 if bad:errors.append(dict(kind='combination',**row))
for flag1,flag2,target,smin in itertools.product([0,1],[0,1],[1e4,1e5,6e5,2e6,1e7,5e7,1e9,1e10],[1,1.3]):
 data=base.copy();data[106]=flag1;data[122]=flag2;data[146]=smin;data[163]=target/(60*data[162]);out=call(lib,data);o=(D*26)();obs(o);actual=list(o);assert all(math.isfinite(x) for x in actual);bad=[];references=[]
 for j,flag in enumerate([flag1,flag2]):
  k=4+11*j;sn,raw,rawstat,zw,zws,lim,hp,stat,sh,shs,stress=actual[k:k+11];pref=lim*actual[0]*actual[1]*actual[2]*zw/smin;expected=permissible(pref,stat,10,flag,sn);references.append(expected)
  if not close(hp,expected) or not close(sh,expected*smin/stress) or not close(shs,stat*smin/stress):bad.append(j)
 row=dict(input=dict(flags=[flag1,flag2],target_cycles_pinion=target,S_Hmin=smin),actual=actual,sigma_HP=[out[2],out[144]],reference_combination=references,failures=bad)
 if old:
  prev=call(old,data);changed=[i for i,(x,y) in enumerate(zip(out,prev)) if not close(x,y)];row['changed_indices']=changed;row['previous_sigma_HP']=[prev[2],prev[144]]
  if any(i not in [2,144] for i in changed):bad.append('unrelated_public_output_changed')
 public.append(row)
 if bad:errors.append(dict(kind='public',**row))
for name,c in fixture['cases'].items():
 out=call(lib,c['input'])
 for k,v in c['expected'].items():assert abs(out[int(k)]-v)<1e-6,(name,k)
a.output.write_text(json.dumps(dict(factor_calls=len(factorrows),controlled_calls=len(controlrows),public_cases=len(public),errors=errors,factorrows=factorrows,controlrows=controlrows,public=public,scope='table5 graph/endpoint-combination route; long-life .85 retained; same-material controls avoid deferred hardness path; observations of geometry/stress used only as unchanged endpoint inputs, not full independent engineering proof'),indent=2,allow_nan=False),encoding='utf-8');print('Contact life: factors',len(factorrows),'combinations',len(controlrows),'public',len(public),'differences',len(errors));assert a.allow_differences or not errors
