"""Existing Tsn/Tsnv formulas, both real public interfaces and unchanged fields."""
import argparse,ctypes,itertools,json,math,os,sys
from decimal import Decimal
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--baseline',type=Path);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
handles=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]]
D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None
for dll in [lib,*([old] if old else [])]:
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
 dll.CalGeometry.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalGeometry.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text());div=(I*34)(*fixture['divide']);rows=[];errors=[]
def values(dll,data,geometry=False):
 inp=data.copy()
 if geometry:inp[63]=math.degrees(inp[63]);inp[64]=math.degrees(inp[64])
 buf=(D*174)(*inp);out=(D*(231 if geometry else 284))()
 if geometry:dll.CalGeometry(buf,out)
 else:dll.CalInvGearStress2(div,buf,out)
 assert list(buf)==inp,'public input modified'
 return list(out)
def eq(x,y):return x==y or math.isnan(x) and math.isnan(y)
for mn,an,beta,allowances,rough in itertools.product([2,8],[15,20,25],[0,15.8,30],[(-.02,-.05),(.02,-.01),(0,0)],[(.1,.02),(.03,.03),(0,0)]):
 data=fixture['cases']['strict_standard']['input'].copy();n=math.radians(an);b=math.radians(beta);at=math.atan(math.tan(n)/math.cos(b));data[62]=mn;data[63]=n;data[64]=b;data[0]=40;data[31]=80;data[4]=data[35]=.2
 inv=math.tan(at)-at+2*math.tan(n)*.4/120;lo,hi=0,1.3
 for _ in range(100):
  mid=(lo+hi)/2
  if math.tan(mid)-mid<inv:lo=mid
  else:hi=mid
 data[65]=mn*120*math.cos(at)/(2*math.cos(b)*math.cos((lo+hi)/2))
 for j in range(2):
  off=31*j;data[off+23]=1;data[off+24]=.2;data[off+15],data[off+16]=allowances;data[off+19],data[off+20]=rough
 out=values(lib,data);geo=values(lib,data,True);case_errors=[];checks=[]
 for j in range(2):
  off=31*j;sns,sni=map(lambda q:Decimal(str(q)),allowances);expected_tsn=float(sns-sni)
  # Difference of the roughing thickness limits implied independently by
  # the finished upper/lower widths and the two normal machining allowances.
  nominal=mn*(math.pi/2+2*.2*math.tan(n))
  finished_hi=nominal+float(sns);finished_lo=nominal+float(sni)
  rough_hi=finished_lo+2*rough[0]/math.cos(n);rough_lo=finished_hi+2*rough[1]/math.cos(n)
  expected_tsv=rough_hi-rough_lo
  references=[expected_tsn,expected_tsv];actual=out[j*142+116:j*142+118];observed=geo[39+j*96+81:39+j*96+83]
  generated_width=2*mn*math.tan(n)*(out[j*142+118]-out[j*142+119])
  reconstructed_q=rough[1]+(actual[0]+actual[1])*math.cos(n)/2
  targets=[*references,*references,expected_tsv,rough[0]];found=[*actual,*observed,generated_width,reconstructed_q]
  for k,(u,v) in enumerate(zip(found,targets)):
   if not math.isfinite(u) or not math.isclose(u,v,rel_tol=1e-10,abs_tol=1e-12):case_errors.append(dict(gear=j,field=k,actual=u if math.isfinite(u) else None,expected=v))
  checks.append(dict(gear=j,stress_interface=actual,geometry_interface=observed,reference=references,generating_shift_width=generated_width,roughing_band='nonnegative' if expected_tsv>=-1e-12 else 'no_independent_roughing_interval_for_these_bounds'))
 if old:
  for geometry,current in [(False,out),(True,geo)]:
   previous=values(old,data,geometry);allowed={39+j*96+k for j in range(2) for k in [81,82]} if geometry else {j*142+k for j in range(2) for k in [116,117]}
   different=[i for i,(u,v) in enumerate(zip(current,previous)) if not eq(u,v) and i not in allowed]
   if different:case_errors.append(dict(kind='unrelated_output_changed',geometry=geometry,indices=different))
 rows.append(dict(input=data,checks=checks,errors=case_errors));errors.extend(case_errors)
# Stable complete engineering examples remain finite and keep independent stresses.
for name,c in fixture['cases'].items():
 out=values(lib,c['input']);assert all(math.isfinite(v) for v in out),name
 for k,v in c['expected'].items():assert abs(out[int(k)]-v)<1e-6,(name,k,out[int(k)],v)
a.output.write_text(json.dumps(dict(cases=rows,errors=errors),indent=2,allow_nan=False),encoding='utf-8');print('Public tolerance inputs:',len(rows),'two-gear/interface width checks:',len(rows)*4,'differences:',len(errors));sys.exit(bool(errors))
