"""ISO6336-3:2019 7.2: valid YS formula and explicit rejection contract.
Synthetic root fields are function tests, not complete engineering geometries.
Public cases use existing external rack inputs; rejected stress is never accepted
as a valid result merely because both observer and product return NaN.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--product',type=Path);p.add_argument('--allow-differences',action='store_true');p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]]
D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None;product=ctypes.CDLL(str(a.product.resolve())) if a.product else None
for dll in [v for v in [lib,old,product] if v]:dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];dll.CalInvGearStress2.restype=None
lib.ExistingYSRange.argtypes=[P,P];lib.ExistingYSRange.restype=None
lib.ExistingGeometryTrace.argtypes=[P];lib.ExistingGeometryTrace.restype=None
lib.ExistingObservedBendingLife.argtypes=[P];lib.ExistingObservedBendingLife.restype=None
lib.GetInvGearGeometryStatus.argtypes=[ctypes.POINTER(I)];lib.GetInvGearGeometryStatus.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
errors=[];rows=[];public=[];valid_count=reject_count=0
nodes=[-1,0,.5,math.nextafter(1,0),1,math.nextafter(1,2),2,4,math.nextafter(8,0),8,math.nextafter(8,math.inf),10,100]
inputs=[]
for q,L,r in itertools.product(nodes,[.5,1,2,4],[.5,2]):
 s=2*r*q;inputs.append(([s,r,s/L],1<=q<8,'q_boundary'))
for field,value in itertools.product(range(3),[0,-1,math.nan,math.inf,-math.inf]):
 v=[2,.5,1];v[field]=value;inputs.append((v,False,'invalid_geometry'))
for values,valid,kind in inputs:
 out=(D*2)();lib.ExistingYSRange((D*3)(*values),out);q,ys=out
 if valid:
  s,r,hfe=values;refq=s/(2*r);L=s/hfe;ref=(1.2+.13*L)*math.exp(math.log(refq)/(1.21+2.3/L))
  ok=math.isfinite(q) and math.isfinite(ys) and math.isclose(q,refq,rel_tol=1e-14) and math.isclose(ys,ref,rel_tol=1e-12,abs_tol=1e-12);valid_count+=1
 else:ref=None;ok=math.isnan(ys);reject_count+=1
 if not ok:errors.append(dict(kind=kind,index=len(rows),expected='finite standard value' if valid else 'explicit NaN rejection'))
 rows.append(dict(input=values,kind=kind,valid_formula=valid,actual=[q,ys],reference=ref,passed=ok))
def call(dll,data):
 inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*fixture['divide']),inp,out);assert list(inp)==data;return list(out)
valid_public=rejected_public=interface_calls=0
for z,radius,cycles in itertools.product([30,100],[.001,.01,.1,.38],[1e3,1e5,1e8]):
 data=fixture['cases']['baseline']['input'].copy();mn=4;beta=math.pi/12;data[0]=z;data[31]=2*z;data[62]=mn;data[63]=math.pi/9;data[64]=beta;data[65]=3*z*mn/(2*math.cos(beta));data[161]=400;data[162]=360;data[163]=cycles/(60*360)
 for off,teeth in [(0,z),(31,2*z)]:
  data[off+2]=40;data[off+3]=1;data[off+4]=0;data[off+5]=.25;data[off+6]=radius;data[off+10]=0;data[off+13]=0;data[off+21]=teeth*mn/math.cos(beta);data[off+22]=0;data[off+23]=1.25;data[off+24]=radius
  for k in [7,12,14,15,16,17,18,19,20]:data[off+k]=0
 output=call(lib,data);trace=(D*71)();lib.ExistingGeometryTrace(trace);life=(D*24)();lib.ExistingObservedBendingLife(life);status=(I*2)();lib.GetInvGearGeometryStatus(status);assert list(status)==[0,0]
 checks=[]
 for j in [0,1]:
  t=list(trace)[13+29*j:13+29*(j+1)];q=t[12]/(2*t[13]);valid=1<=q<8
  ys=t[17];checked=[ys,output[142*j+3],output[142*j+4],t[24],life[12*j+11]]
  if valid:
   L=t[12]/t[14];reference=(1.2+.13*L)*math.exp(math.log(q)/(1.21+2.3/L));ok=all(math.isfinite(v) for v in checked) and math.isclose(ys,reference,rel_tol=1e-12,abs_tol=1e-12);valid_public+=1
  else:reference=None;ok=all(math.isnan(v) for v in checked);rejected_public+=1
  if not ok:errors.append(dict(kind='public_YS_contract',case=len(public),gear=j,q=q))
  checks.append(dict(valid_formula=valid,q=q,YS=ys,reference=reference,checked_result=checked,passed=ok))
 oldout=call(old,data) if old else None
 if oldout:
  for k,(x,y) in enumerate(zip(output,oldout)):
   if k%142 not in [3,4,5]:assert math.isfinite(x) and x==y,('unrelated output changed',k)
  for j,v in enumerate(checks):
   if v['valid_formula']:assert all(math.isfinite(x) for x in output[142*j+3:142*j+6]) and output[142*j+3:142*j+6]==oldout[142*j+3:142*j+6]
  if all(v['valid_formula'] for v in checks):assert all(math.isfinite(x) for x in output) and output==oldout
 if product:
  actual=call(product,data);interface_calls+=1
  for k,(x,y) in enumerate(zip(output,actual)):
   if math.isfinite(x):assert math.isfinite(y) and math.isclose(x,y,rel_tol=1e-12,abs_tol=1e-12)
   else:
    # Diagnostic correspondence only; the rejection assertions above certify
    # failure handling, never an engineering stress pass.
    assert math.isnan(x) and math.isnan(y)
 public.append(dict(parameters=[z,radius,cycles],input=data,output=output,trace=list(trace),life=list(life),checks=checks,baseline=oldout,scope='finite formula check or explicit rejected stress, per gear'))
for name,c in fixture['cases'].items():
 output=call(lib,c['input']);assert all(math.isfinite(x) for x in output)
 if old:assert output==call(old,c['input']), name+': valid example changed'
 if product:assert output==call(product,c['input']),name+': product differs'
 for k,v in c['expected'].items():assert abs(output[int(k)]-v)<1e-6

def safe(v):
 if isinstance(v,float) and not math.isfinite(v):return 'NaN' if math.isnan(v) else ('+Infinity' if v>0 else '-Infinity')
 if isinstance(v,list):return [safe(x) for x in v]
 if isinstance(v,dict):return {k:safe(x) for k,x in v.items()}
 return v
result=dict(valid_function_cases=valid_count,rejection_function_cases=reject_count,public_inputs=len(public),valid_public_gear_checks=valid_public,rejection_public_gear_checks=rejected_public,product_calls=interface_calls,errors=errors,rows=rows,public=public)
a.output.write_text(json.dumps(safe(result),indent=2,allow_nan=False),encoding='utf-8')
print({k:v for k,v in result.items() if k not in ['rows','public','errors']},'differences:',len(errors))
if errors and not a.allow_differences:raise SystemExit(1)
