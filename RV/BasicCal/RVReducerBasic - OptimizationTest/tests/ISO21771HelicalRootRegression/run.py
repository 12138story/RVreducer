"""Real DLL comparisons with independent normal cutter contacts and certified bounds."""
import argparse,ctypes,hashlib,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;f=lib.RootForm;f.argtypes=[ctypes.POINTER(D)];f.restype=D
refs=json.loads(Path(__file__).with_name('references.json').read_text());rows=[];errors=[]
for category in ['cases','near_limit']:
 for c in refs[category]:
  q=c['input'];m,b,an,z,ha,rho,x=q[:7];at=math.atan(math.tan(an)/math.cos(b));db=m*z/math.cos(b)*math.cos(at)
  upper=math.hypot(db,2*float(c['reference']['signed_roll']));width=upper-db
  expected=float(c['reference']['diameter']);bounded=c['reference']['kind'].startswith('undercut') and width<=1e-10*db
  if bounded and not(db-1e-13<=expected<=upper+1e-13):errors.append(dict(kind='diameter_bound_reference_violation',input=q,reference=expected,lower=db,upper=upper))
  for mode in [0,1]:
   data=q.copy();data[8]=mode;actual=f((D*14)(*data));ok=math.isfinite(actual) and math.isclose(actual,expected,rel_tol=2e-10,abs_tol=2e-9)
   if bounded:ok=ok and abs(actual-expected)<=width/2+1e-13*db
   row=dict(category=category,input=data,actual=actual if math.isfinite(actual) else None,reference=expected,kind=c['reference']['kind'],bounded_near_base=bounded,diameter_bounds=[db,upper] if bounded else None)
   rows.append(row)
   if not ok:errors.append(row)
# Invalid normal cutter shape must fail before either root branch.
invalid=[]
for mode in [0,1]:
 q=[1,math.radians(15.8),math.radians(25),40,1.25,.39,.2,0,mode,0,0,0,0,0]
 actual=f((D*14)(*q));invalid.append(dict(input=q,actual=actual if math.isfinite(actual) else None))
 if not math.isnan(actual):errors.append(dict(kind='overlapping_corner_arcs',input=q,actual=actual))
a.output.write_text(json.dumps(dict(dll_sha256=hashlib.sha256(a.dll.read_bytes()).hexdigest(),cases=rows,invalid=invalid,errors=errors),indent=2,allow_nan=False),encoding='utf-8')
print('Normal rack checks:',sum(c['category']=='cases' for c in rows),'near-limit:',sum(c['category']=='near_limit' for c in rows),'bounded:',sum(c['bounded_near_base'] for c in rows),'differences:',len(errors))
sys.exit(bool(errors))
