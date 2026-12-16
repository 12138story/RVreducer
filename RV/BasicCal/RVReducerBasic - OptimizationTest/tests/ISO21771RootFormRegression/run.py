"""Normal rack projection; ISO21771:2007 4.2.3/7.6; shaper eq131-134.
Controlled geometry only; not validation of the actual cutting envelope.
"""
import argparse,ctypes,json,math,os,itertools,sys
from pathlib import Path
pa=argparse.ArgumentParser();pa.add_argument('dll',type=Path);pa.add_argument('--output',type=Path,required=True);pa.add_argument('--product',type=Path);pa.add_argument('--dependency-dir',action='append',default=[]);a=pa.parse_args()
handles=[os.add_dll_directory(str(Path(p).resolve())) for p in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;f=lib.RootForm;f.argtypes=[ctypes.POINTER(D)];f.restype=D
cases=[];errors=[]
def check(p,reference,tag,signed,alternate):
 actual=f((D*14)(*p));key=dict(input=p,kind=tag,actual=actual if math.isfinite(actual) else None,reference=reference,signed_roll=signed,reference_alternate=alternate)
 cases.append(key)
 if not math.isfinite(actual) or not math.isclose(actual,reference,rel_tol=1e-11,abs_tol=1e-9):errors.append(key)
for mn,beta,an,z,ha,rho,x in itertools.product([2,8],[0,15.8,30],[20,25],[40,80],[1,1.4],[0,.39],[.2,.5]):
 b=math.radians(beta);n=math.radians(an);at=math.atan(math.tan(n)/math.cos(b));d=z*mn/math.cos(b);db=d*math.cos(at)
 if math.pi/4+(-ha+rho)*math.tan(n)-rho/math.cos(n)<0:
  for angle in [0,1]:
   q=[mn,b,n,z,ha,rho,x,0,angle,0,0,0,0,0];actual=f((D*14)(*q))
   row=dict(input=q,kind='invalid_normal_cutter_shape',actual=actual if math.isfinite(actual) else None,reference=None)
   cases.append(row)
   if not math.isnan(actual):errors.append(row)
  continue
 h=ha*mn-rho*mn*(1-math.sin(n))-x*mn
 roll=d*math.sin(at)/2-h/math.sin(at)
 assert roll>0 # Only the no-undercut algebraic branch is exercised.
 v=x*mn-ha*mn+rho*mn*(1-math.sin(n));w=-v/math.tan(at)
 ref=2*math.hypot(w,d/2+v)
 assert math.isclose(ref,2*math.hypot(db/2,roll),rel_tol=1e-12)
 xi=math.tan(at)-4*((ha*mn-rho*mn*(1-math.sin(n)))/mn-x)*math.cos(b)/(z*math.sin(2*at))
 alt=db/math.cos(math.atan(xi));assert math.isclose(ref,alt,rel_tol=1e-12)
 for angle in [0,1]:check([mn,b,n,z,ha,rho,x,0,angle,0,0,0,0,0],ref,'rack',roll,alt)
# Physical spur pinion-type cutter pairs, common basic pressure angle,
# standard external mesh and no root truncation of the selected test branch.
for mn,an,z,z0 in itertools.product([2,8],[20,25],[40,80],[20,30]):
 n=math.radians(an);d=mn*z;db=d*math.cos(n);a0=(z+z0)*mn/2;dfa0=(z0+2)*mn;db0=z0*mn*math.cos(n)
 roll=a0*math.sin(n)-math.sqrt(dfa0**2-db0**2)/2
 assert roll>0
 ref=2*math.hypot(db/2,roll)
 xi0=math.tan(n);xi_tip=math.sqrt((dfa0/db0)**2-1);xi=z0/z*(xi0-xi_tip)+xi0
 alt=db/math.cos(math.atan(xi));assert math.isclose(ref,alt,rel_tol=1e-12)
 for angle in [0,1]:check([mn,0,n,z,1,.39,0,1,angle,z0,a0,dfa0,db0,n],ref,'shaper',roll,alt)
invalid=[]
for cutter,angle in [(2,0),(0,2),(1,2)]:
 p=[8,0,math.radians(20),40,1,.39,.2,cutter,angle,20,240,176,150,math.radians(20)]
 assert math.isnan(f((D*14)(*p)))
 invalid.append(dict(cutter=cutter,angle=angle,result='NaN'))
# Public input mapping for nominal and manufacturing-limit root diameters.
fixture=json.loads((Path(__file__).resolve().parent.parent/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
call=lib.CalInvGearStress2;call.argtypes=[ctypes.POINTER(ctypes.c_int),ctypes.POINTER(D),ctypes.POINTER(D)];call.restype=None
product=ctypes.CDLL(str(a.product.resolve())) if a.product else None
if product:
 product.CalInvGearStress2.argtypes=call.argtypes;product.CalInvGearStress2.restype=None
full=[]
for beta,angle in itertools.product([0,15.8,30],[0,1]):
 data=fixture['cases']['baseline']['input'].copy();mn=data[62];an=data[63];b=math.radians(beta);at=math.atan(math.tan(an)/math.cos(b))
 data[0]=40;data[31]=80;data[4]=data[35]=.2;data[64]=b
 target=math.tan(at)-at+2*math.tan(an)*.4/120
 lo,hi=0,1.3
 for i in range(100):
  mid=(lo+hi)/2
  if math.tan(mid)-mid<target:lo=mid
  else:hi=mid
 data[65]=mn*120/math.cos(b)*math.cos(at)/(2*math.cos((lo+hi)/2))
 for off in [0,31]:
  data[off+10]=angle;data[off+14]=0;data[off+15]=-.02;data[off+16]=-.05
 out=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),out)
 references=[]
 for j,z in enumerate([40,80]):
  off=j*31;d=z*mn/math.cos(b);db=d*math.cos(at)
  for k,x in enumerate([.2,.2-.02/(2*mn*math.tan(an)),.2-.05/(2*mn*math.tan(an))]):
   signed=d*math.sin(at)/2-mn*(data[off+23]-data[off+24]*(1-math.sin(an))-x)/math.sin(at)
   assert signed>0
   expected=2*math.hypot(db/2,signed);actual=out[j*142+32+k]
   if not math.isclose(actual,expected,rel_tol=1e-11,abs_tol=1e-9):errors.append(dict(kind='public-root-diameter',input=[beta,angle,j,k],actual=actual,reference=expected))
   references.append(expected)
 if product:
  other=(D*284)();product.CalInvGearStress2((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),other)
  assert all(x==y or (math.isnan(x) and math.isnan(y)) for x,y in zip(out,other))
 full.append(dict(input=data,root_diameter_references=references,output=[x if math.isfinite(x) else None for x in out],nonfinite_indices=[i for i,x in enumerate(out) if not math.isfinite(x)]))
if product:
 for name,c in fixture['cases'].items():
  out=(D*284)();other=(D*284)();idx=(ctypes.c_int*34)(*fixture['divide']);inp=(D*174)(*c['input']);call(idx,inp,out);product.CalInvGearStress2(idx,inp,other)
  assert list(out)==list(other),name
  for i,e in c['expected'].items():assert abs(out[int(i)]-e)<1e-6,(name,i,out[int(i)],e)
a.output.write_text(json.dumps(dict(cases=cases,errors=errors,invalid_modes=invalid,full_pipeline=full),indent=2,allow_nan=False),encoding='utf-8')
print('Root-form cases:',len(cases),'finite expressions:',sum(c['kind']!='invalid_normal_cutter_shape' for c in cases),'invalid cutter shapes:',sum(c['kind']=='invalid_normal_cutter_shape' for c in cases),'public input cases:',len(full),'invalid modes:',len(invalid),'mismatches:',len(errors))
sys.exit(1 if errors else 0)
