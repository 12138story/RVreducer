"""Bounded ZR branch/strength-boundary audit; uses existing passive probe exports.
No build, deployment, invalid-input audit or new product algorithm.
"""
import argparse,ctypes,hashlib,itertools,json,math,os
from decimal import Decimal
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--probe',type=Path,required=True);p.add_argument('--product',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
root=Path(__file__).resolve().parents[2]
deps=[a.probe.parent,a.product.parent,root/'RVAutoTest/bin/Debug/net8.0-windows',Path('C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin'),Path('D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin')]
handles=[os.add_dll_directory(str(d.resolve())) for d in deps]
D=ctypes.c_double;I=ctypes.c_int;probe=ctypes.CDLL(str(a.probe.resolve()));product=ctypes.CDLL(str(a.product.resolve()))
for lib in [probe,product]:
 lib.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];lib.CalInvGearStress2.restype=None
for name in ['ExistingObservedLubricant','ExistingObservedContactLife','ExistingObservedWorkHardening']:
 f=getattr(probe,name);f.argtypes=[ctypes.POINTER(D)];f.restype=None
fixture=json.loads((root/'tests/ISO6336Regression/example1.json').read_text(encoding='utf-8'))
base=fixture['cases']['baseline']['input'];div=(I*34)(*fixture['divide'])
errors=[];rows=[];max_rel=0.;comparisons=0

def check(label,x,y,case):
 global max_rel,comparisons
 comparisons+=1
 if not(math.isfinite(x) and math.isfinite(y)):
  errors.append(dict(case=case,check=label,actual=str(x),reference=str(y)));return
 max_rel=max(max_rel,abs(x-y)/max(abs(y),1.))
 if not math.isclose(x,y,rel_tol=2e-11,abs_tol=2e-10):errors.append(dict(case=case,check=label,actual=x,reference=y))
def call(lib,data):
 inp=(D*174)(*data);out=(D*284)();lib.CalInvGearStress2(div,inp,out)
 assert list(inp)==data,'public call modified input'
 assert all(math.isfinite(v) for v in out),'nonfinite output in bounded baseline case'
 return list(out)
def observe(name,n):
 out=(D*n)();getattr(probe,name)(out);assert all(math.isfinite(v) for v in out);return list(out)
def life(n):
 knots=[(1e5,1.6),(5e7,1.),(1e10,.85)]
 if n<=1e5:return 1.6
 for (n0,z0),(n1,z1) in zip(knots,knots[1:]):
  if n<=n1:
   t=math.log(n/n0)/math.log(n1/n0);return math.exp((1-t)*math.log(z0)+t*math.log(z1))
 return .85
for strength,pair,ra,speed,cycles in itertools.product([600,849.999,850,850.001,1000,1199.999,1200,1200.001,1500],['equal','pinion_lower','gear_lower'],[(.25,.25),(.5,3),(3,.5),(1,1)],[60,360,1800],[1e5,1e10]):
 idx=len(rows);data=base.copy();data[97]=strength if pair!='gear_lower' else 1600.;data[113]=strength if pair!='pinion_lower' else 1600.
 data[101]=data[117]=10.;data[106]=data[122]=0.;data[153],data[159]=ra;data[162]=speed;data[163]=cycles/(60*speed);data[146]=1.3
 public=call(probe,data);lub=observe('ExistingObservedLubricant',7);contact=observe('ExistingObservedContactLife',26);work=observe('ExistingObservedWorkHardening',13);actual_product=call(product,data)
 for k,(x,y) in enumerate(zip(public,actual_product)):check(f'product_correspondence[{k}]',x,y,idx)
 # Independent nominal/base diameters and pitch-point curvature from raw input.
 z1,z2=data[0],data[31];mn,an,beta,aw=data[62:66]
 at=math.atan(math.tan(an)/math.cos(beta));db1=mn*z1/math.cos(beta)*math.cos(at);db2=mn*z2/math.cos(beta)*math.cos(at)
 awt=math.acos((db1+db2)/(2*aw));rho1=.5*db1*math.tan(awt);rho2=.5*db2*math.tan(awt);rho=rho1*rho2/(rho1+rho2)
 rz1,rz2=6*ra[0],6*ra[1];rz=(rz1+rz2)/2;rz10=rz*math.cbrt(10/rho)
 s=Decimal(str(strength));c=float(Decimal('.15') if s<850 else Decimal('.08') if s>1200 else Decimal('.32')-Decimal('.0002')*s)
 zr=(3/rz10)**c
 check('pair_min_strength',lub[0],strength,idx);check('rho_red',work[4],rho,idx);check('Rz1',work[7],rz1,idx);check('Rz2',work[8],rz2,idx);check('ZR_direct',contact[2],zr,idx);check('ZR_second_observer',lub[6],zr,idx)
 # Distinguish zero log base from inferable exponent; Rz10=3 is not used here.
 if abs(math.log(3/rz10))>1e-10:check('CZR_inferred',math.log(contact[2])/math.log(3/rz10),c,idx)
 # Other factors are held as observed conditions; this is a ZR transfer audit.
 for j,lim in enumerate([data[97],data[113]]):
  k=4+11*j;nl,znt,zstat,zw,zws,obs_lim,hp,stat,sh,shs,stress=contact[k:k+11]
  expected_n=cycles*(1 if j==0 else z1/z2);z=life(expected_n)
  check(f'N[{j}]',nl,expected_n,idx);check(f'ZNT[{j}]',znt,z,idx);check(f'ZW_control[{j}]',zw,1.,idx);check(f'ZWstatic_control[{j}]',zws,1.,idx)
  ref_hp=lim*contact[0]*contact[1]*zr/data[146];ref_static=lim*1.6/data[146]
  if z>=1.6:ref=ref_static
  elif z>1:
   weight=math.log(z)/math.log(1.6);ref=math.exp((1-weight)*math.log(ref_hp)+weight*math.log(ref_static))
  else:ref=ref_hp*z
  check(f'HP[{j}]',hp,ref,idx);check(f'HPpublic[{j}]',actual_product[2+142*j],ref,idx);check(f'HPstatic[{j}]',stat,ref_static,idx);check(f'SH[{j}]',sh,ref*data[146]/stress,idx);check(f'SHstatic[{j}]',shs,ref_static*data[146]/stress,idx)
 rows.append(dict(id=idx,strength=strength,pair=pair,Ra=ra,speed=speed,cycles_pinion=cycles,CZR_ref=c,Rz10_ref=rz10,ZR_ref=zr,ZR_actual=contact[2],observed_lubricant=lub,observed_contact=contact,observed_work=work,product_sigmaHP=[actual_product[2],actual_product[144]]))
result=dict(scope='ZR missing strength branches and boundaries only; same material enum, external baseline. Other oil factors/stress used as observed conditions; not full ISO/material/internal gear acceptance.',cases=len(rows),comparisons=comparisons,max_scaled_absolute_difference=max_rel,errors=errors,rows=rows,hashes={str(f):hashlib.sha256(f.read_bytes()).hexdigest() for f in [a.probe,a.product,root/'RVReducerBasic/InvoluteContactFactors.cpp',root/'RVReducerBasic/TANInvoluteGear.cpp']})
a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_text(json.dumps(result,ensure_ascii=False,indent=2,allow_nan=False),encoding='utf-8')
print(json.dumps({k:v for k,v in result.items() if k not in ['rows','hashes']},ensure_ascii=False,indent=2));assert not errors
