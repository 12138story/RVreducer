"""Real-source undercut and nominal/manufacturing geometry contract regression."""
import argparse,ctypes,hashlib,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--product',type=Path);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
handles=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;f=lib.RootForm;f.argtypes=[ctypes.POINTER(D)];f.restype=D
ref=json.loads(Path(__file__).with_name('references.json').read_text(encoding='utf-8'));rows=[];errors=[]
def finite(v):return v if math.isfinite(v) else None
for c in ref['cases']:
 for mode in [0,1]:
  q=c['input'].copy();q[8]=mode;actual=f((D*14)(*q));expected=float(c['reference']['diameter'])
  row=dict(input=q,actual=finite(actual),reference=expected,old_diameter=float(c['reference']['old_diameter']))
  rows.append(row)
  if not math.isfinite(actual) or not math.isclose(actual,expected,abs_tol=2e-8,rel_tol=2e-10):errors.append(dict(kind='undercut_intersection',**row))
unsupported=[]
for q in [[1,0,math.radians(20),6,1,.39,0,1,k,20,13,22,20*math.cos(math.radians(20)),math.radians(20)] for k in [0,1]]:
 v=f((D*14)(*q));unsupported.append(dict(input=q,actual=finite(v)))
 if not math.isnan(v):errors.append(dict(kind='unsupported_undercut_must_fail',input=q,actual=finite(v)))
# Continuity towards the no-undercut boundary, evaluated from either side.
boundaries=[]
for z in [10,16,20]:
 an=math.radians(20);ha=1.25;rho=.39;crit=ha-rho*(1-math.sin(an))-z*math.sin(an)**2/2;base=z*math.cos(an)
 for delta in [-1e-3,-1e-4,1e-4,1e-3]:
  q=[1,0,an,z,ha,rho,crit+delta,0,0,0,0,0,0,0];v=f((D*14)(*q));boundaries.append(dict(z=z,delta=delta,actual=finite(v),base=base))
  if not math.isfinite(v) or v<base-1e-10 or abs(v-base)>.001:errors.append(dict(kind='near_undercut_limit',input=q,actual=finite(v),base=base))
# Public input: both nominal and generating-limit outputs, and the undercut
# threshold must be based on the TOOL parameters (independent gear root input).
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
call=lib.CalInvGearStress2;call.argtypes=[ctypes.POINTER(ctypes.c_int),ctypes.POINTER(D),ctypes.POINTER(D)];call.restype=None
product=ctypes.CDLL(str(a.product.resolve())) if a.product else None
if product:product.CalInvGearStress2.argtypes=call.argtypes;product.CalInvGearStress2.restype=None
public=[]
status_function=getattr(lib,'GetInvGearGeometryStatus',None)
if a.product:assert status_function is not None,'Missing geometry-status export'
if status_function:
 status_function.argtypes=[ctypes.POINTER(ctypes.c_int)];status_function.restype=None
def run(data):
 out=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),out)
 if product:
  other=(D*284)();product.CalInvGearStress2((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),other)
  if not all(x==y or (math.isnan(x) and math.isnan(y)) for x,y in zip(out,other)):errors.append(dict(kind='product_probe_mismatch',input=data))
 return list(out)
for beta,z,x in [(0,10,0),(0,17,.1),(15.8,16,.1),(15.8,40,.2),(15.8,10,0)]:
 data=fixture['cases']['baseline']['input'].copy();mn=data[62];an=data[63];b=math.radians(beta);at=math.atan(math.tan(an)/math.cos(b));data[64]=b;data[0]=z;data[31]=80;data[4]=x;data[35]=.2
 target=math.tan(at)-at+2*math.tan(an)*(x+.2)/(z+80);lo,hi=0,1.3
 for _ in range(100):
  mid=(lo+hi)/2
  if math.tan(mid)-mid<target:lo=mid
  else:hi=mid
 data[65]=mn*(z+80)/math.cos(b)*math.cos(at)/(2*math.cos((lo+hi)/2))
 for off in [0,31]:
  data[off+23]=1.25;data[off+24]=.39;data[off+15]=data[off+16]=0;data[off+17]=data[off+18]=0
 nominal=run(data)
 # Change manufacturing tolerances without changing the nominal design.
 data[15]=2*mn*math.tan(an)*(-.05);data[16]=2*mn*math.tan(an)*(-.3)
 actual=run(data)
 for index in [21,22,23,26,32,35,38,39,62,65]:
  u,v=nominal[index],actual[index]
  if not (u==v or (math.isnan(u) and math.isnan(v))):errors.append(dict(kind='nominal_geometry_changed_by_allowances',index=index,before=finite(u),after=finite(v)))
 for j in range(2):
  off=j*31;expected=mn*(1.25-.39*(1-math.sin(an)))-0 # tool straight height
  lim=expected/mn-data[off]*math.sin(at)**2/(2*math.cos(b))
  for index,value in [(103,expected),(104,lim)]:
   if not math.isclose(actual[j*142+index],value,rel_tol=1e-11,abs_tol=1e-9):errors.append(dict(kind='tool_undercut_limit',gear=j,index=index,actual=finite(actual[j*142+index]),expected=value))
 status=None
 if status_function:
  flags=(ctypes.c_int*2)();status_function(flags);status=list(flags)
  if beta==0 and z==10 and (status[0]&14)!=2:errors.append(dict(kind='supported_undercut_status',actual=status))
  if beta==15.8 and z==16 and (status[0]&14)!=0:errors.append(dict(kind='supported_helical_limit_status',actual=status))
  if beta==15.8 and z==10 and ((status[0]&14)!=2 or not math.isfinite(actual[1]) or not math.isfinite(actual[4])):
   errors.append(dict(kind='supported_helical_root_pipeline',actual=status,sigmaH=finite(actual[1]),sigmaF=finite(actual[4])))
 public.append(dict(input=data,status=status,nominal_without_allowances=[finite(v) for v in nominal],output=[finite(v) for v in actual],nonfinite_indices=[i for i,v in enumerate(actual) if not math.isfinite(v)]))
# A relieved undercut is outside the newly derived non-protuberance envelope.
extra_status=[]
if status_function:
 for name in ['root_relief','reversed_allowances']:
  data=public[0]['input'].copy()
  if name=='root_relief':data[7]=.01
  else:data[15],data[16]=data[16],data[15]
  values=run(data);flags=(ctypes.c_int*2)();status_function(flags)
  extra_status.append(dict(kind=name,status=list(flags),output=[finite(v) for v in values]))
  if name=='root_relief' and ((flags[0]&76)!=76 or math.isfinite(values[1])):errors.append(dict(kind='root_relief_not_supported',status=list(flags)))
  if name=='reversed_allowances' and not(flags[0]&16):errors.append(dict(kind='reversed_allowance_status_missing',status=list(flags)))
# Tiny negative rolls may be unresolved in double precision. Record those
# separately: a failure is not an invalid physical gear or a solved intersection.
resolution=[]
for z in [10,16,20]:
 an=math.radians(20);crit=1.25-.39*(1-math.sin(an))-z*math.sin(an)**2/2;base=z*math.cos(an)
 for delta in [-1e-8,-1e-6]:
  q=[1,0,an,z,1.25,.39,crit+delta,0,0,0,0,0,0,0];v=f((D*14)(*q))
  resolution.append(dict(input=q,actual=finite(v),status='numerically_unresolved' if math.isnan(v) else 'finite_near_base'))
  if math.isfinite(v) and abs(v-base)>1e-8:errors.append(dict(kind='near_limit_inconsistent_finite_radius',actual=v,base=base))
a.output.write_text(json.dumps(dict(dll_sha256=hashlib.sha256(a.dll.read_bytes()).hexdigest(),product_sha256=hashlib.sha256(a.product.read_bytes()).hexdigest() if a.product else None,extra_status=extra_status,resolution_limits=resolution,intersection_cases=rows,unsupported_cases=unsupported,boundaries=boundaries,public_cases=public,errors=errors),indent=2,allow_nan=False),encoding='utf-8')
print('Undercut intersections:',len(rows),'unsupported:',len(unsupported),'boundary:',len(boundaries),'public contracts:',len(public),'differences:',len(errors))
sys.exit(bool(errors))
