"""Compare DeepSeek's reviewed 36-row ZR reference against the installed product
and the existing observation DLL. Uses raw public inputs; no build/deployment.
"""
import argparse,ctypes,hashlib,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--probe',type=Path,required=True);p.add_argument('--product',type=Path,required=True);p.add_argument('--reference',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
root=Path(__file__).resolve().parents[2];D=ctypes.c_double;I=ctypes.c_int
h=[os.add_dll_directory(str(x.resolve())) for x in [a.probe.parent,a.product.parent,root/'RVAutoTest/bin/Debug/net8.0-windows',Path('C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin'),Path('D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin')]]
probe=ctypes.CDLL(str(a.probe.resolve()));product=ctypes.CDLL(str(a.product.resolve()))
for dll in [probe,product]:dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
probe.ExistingObservedContactLife.argtypes=[ctypes.POINTER(D)];probe.ExistingObservedContactLife.restype=None
probe.ExistingLubricantFactors.argtypes=[ctypes.POINTER(D),ctypes.POINTER(D)];probe.ExistingLubricantFactors.restype=None
f=json.loads((root/'tests/ISO6336Regression/example1.json').read_text(encoding='utf-8'));base=f['cases']['baseline']['input'];ref=json.loads(a.reference.read_text(encoding='utf-8'));errors=[];rows=[]
an,beta,aw=base[63:66];at=math.atan(math.tan(an)/math.cos(beta));db=[base[i]*base[62]/math.cos(beta)*math.cos(at) for i in [0,31]];awt=math.acos(sum(db)/(2*aw));r1,r2=[d*math.tan(awt)/2 for d in db];rho=r1*r2/(r1+r2)
def check(name,x,y):
 if not(math.isfinite(x) and math.isfinite(y) and math.isclose(x,y,rel_tol=2e-11,abs_tol=2e-10)):errors.append(dict(row=len(rows),check=name,actual=str(x),reference=str(y)))
for row in ref['grid']:
 data=base.copy();data[97]=data[113]=row['sigma_Hlim_MPa'];data[153]=data[159]=row['Rz10_um']/math.cbrt(10/rho)/6
 outputs=[]
 for dll in [probe,product]:
  inp=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*f['divide']),inp,out);assert list(inp)==data and all(math.isfinite(v) for v in out);outputs.append(list(out))
 obs=(D*26)();probe.ExistingObservedContactLife(obs)
 check('ZR_direct_against_DeepSeek_reference',obs[2],row['Z_R'])
 for i,(x,y) in enumerate(zip(*outputs)):check(f'product_correspondence[{i}]',x,y)
 # Existing controlled observer, same strength/oil/speed as initialized public call.
 factors=(D*6)();probe.ExistingLubricantFactors((D*4)(row['sigma_Hlim_MPa'],data[144],-9999,math.pi*(base[0]*base[62]/math.cos(beta))*data[162]/60000),factors)
 check('ZR_controlled',factors[2],row['Z_R']);check('ZR_static_direct',factors[5],row['Z_R_static'])
 rows.append(dict(reference=row,Ra_input=data[153],ZR_actual=obs[2],ZR_static_actual=factors[5]))
a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_text(json.dumps(dict(cases=len(rows),errors=errors,reference_sha256=hashlib.sha256(a.reference.read_bytes()).hexdigest(),rows=rows),indent=2,allow_nan=False),encoding='utf-8')
print('reference/product cases',len(rows),'errors',len(errors));assert not errors
