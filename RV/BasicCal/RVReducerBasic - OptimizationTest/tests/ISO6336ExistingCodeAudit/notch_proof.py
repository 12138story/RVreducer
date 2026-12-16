"""Static notch sensitivity equation79: proof stress, not yield stress.
Reference-lifetime dynamic factors remain conditional upstream observations;
table4 interpolation and St curve classification are not accepted here.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--product',type=Path);p.add_argument('--allow-differences',action='store_true');p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None;product=ctypes.CDLL(str(a.product.resolve())) if a.product else None
for dll in [d for d in [lib,old,product] if d]:dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];dll.CalInvGearStress2.restype=None
lib.ExistingNotchSafety.argtypes=[P,P];lib.ExistingNotchSafety.restype=None
lib.ExistingObservedBendingLife.argtypes=[P];lib.ExistingObservedBendingLife.restype=None
lib.ExistingGeometryTrace.argtypes=[P];lib.ExistingGeometryTrace.restype=None
rows=[];public=[];errors=[]
for m,s,proof,ys,smin in itertools.product([4,5,8,9],[500,600],[450,700,900],[1.5,2,2.5],[1,1.5]):
 out=(D*6)();params=[m,s,proof,800,2.5,ys,smin,3e6];lib.ExistingNotchSafety((D*8)(*params),out)
 k=.82*math.sqrt(math.sqrt(300/proof));static=(1+k*(ys-1))/(1+k);refs={1:static,3:400*2*2.5*static/smin,5:400*2*2.5*static/200}
 failed=[i for i,r in refs.items() if not math.isfinite(out[i]) or not math.isclose(out[i],r,rel_tol=1e-12,abs_tol=1e-12)]
 if failed:errors.append(dict(kind='controlled',case=len(rows),fields=failed))
 rows.append(dict(input=params,actual=list(out),reference=refs))
f=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
def call(dll,data):
 src=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*f['divide']),src,out);assert list(src)==data and all(math.isfinite(x) for x in out);return list(out)
for m,proof,cycles in itertools.product([4,5,8,9],[450,500,900],[1e3,1e5,1e8]):
 data=f['cases']['baseline']['input'].copy();data[101]=data[117]=m;data[95]=data[111]=500;data[99]=data[115]=proof;data[163]=cycles/(60*data[162]);output=call(lib,data);life=(D*24)();lib.ExistingObservedBendingLife(life);trace=(D*71)();lib.ExistingGeometryTrace(trace)
 for j in [0,1]:
  state=list(life)[12*j:12*(j+1)];n,flim,smin,yd,ydstat,yr,yx,ynt,yntstat,fpstat,sf,sfstat=state;ys=trace[13+29*j+17]
  k=.82*(300/proof)**.25;ref=(1+k*(ys-1))/(1+k);stat=flim*2*yntstat*ref/smin;reference=flim*2*yd*yr*yx/smin
  if n<=1e4:fp=stat
  elif n<3e6:
   w=math.log(3e6/n)/math.log(300);fp=math.exp((1-w)*math.log(reference)+w*math.log(stat))
  else:fp=reference*ynt
  expected=[ref,stat,fp,fp*smin/output[142*j+4],stat*smin/output[142*j+4]];actual=[ydstat,fpstat,output[142*j+5],sf,sfstat]
  bad=[i for i,(x,y) in enumerate(zip(actual,expected)) if not math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)]
  if bad:errors.append(dict(kind='public',case=len(public),gear=j,fields=bad))
 oldout=call(old,data) if old else None
 if oldout:
  assert all(x==y for i,(x,y) in enumerate(zip(output,oldout)) if i%142!=5), 'Unexpected output change'
  if proof==500 or cycles>=3e6:assert output==oldout,'Equal fields or long-life changed'
 if product:assert output==call(product,data),'Product/observer differs'
 public.append(dict(input=[m,proof,cycles],output=output,life=list(life),baseline=oldout))
for name,c in f['cases'].items():
 out=call(lib,c['input'])
 if old:assert out==call(old,c['input'])
 if product:assert out==call(product,c['input'])
 for i,v in c['expected'].items():assert abs(out[int(i)]-v)<1e-6
r=dict(controlled_calls=len(rows),public_inputs=len(public),public_gear_checks=2*len(public),errors=errors,rows=rows,public=public);a.output.write_text(json.dumps(r,indent=2,allow_nan=False),encoding='utf-8');print('Proof stress checks:',len(rows),'controlled;',len(public),'public; differences',len(errors))
if errors and not a.allow_differences:raise SystemExit(1)
