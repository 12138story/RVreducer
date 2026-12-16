"""Passive diagnosis of existing internal-contact branch; not an ISO pass test.
Records nonfinite upstream/full-strength outputs explicitly. Never builds,
deploys, repairs geometry, or equates nonfinite outputs to numerical passes.
"""
import argparse,ctypes,hashlib,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--probe',type=Path,required=True);p.add_argument('--product',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
r=Path(__file__).resolve().parents[2];D=ctypes.c_double;I=ctypes.c_int
handles=[os.add_dll_directory(str(x.resolve())) for x in [a.probe.parent,a.product.parent,r/'RVAutoTest/bin/Debug/net8.0-windows',Path('C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin'),Path('D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin')]]
probe=ctypes.CDLL(str(a.probe.resolve()));product=ctypes.CDLL(str(a.product.resolve()))
for lib in [probe,product]:lib.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];lib.CalInvGearStress2.restype=None
probe.ExistingObservedStiffness.argtypes=[ctypes.POINTER(D)];probe.ExistingObservedStiffness.restype=None
f=json.loads((r/'tests/ISO6336Regression/example1.json').read_text(encoding='utf-8'));rows=[]
for z1,z2 in [(20,-80),(30,-120),(40,-160),(40,-80),(50,-150)]:
 data=f['cases']['strict_standard']['input'].copy();data[0]=z1;data[31]=z2;data[62]=4;data[63]=math.pi/9;data[64]=0;data[65]=(abs(z2)-z1)*2;data[67]=1;data[161]=80;data[162]=60;data[145]=1
 for off in [0,31]:
  data[off+2]=40;data[off+3]=1;data[off+4]=0;data[off+5]=.25;data[off+13]=0
  for k in [7,8,9,12,14,15,16,17,18,19,20]:data[off+k]=0
 outs=[]
 for lib in [probe,product]:
  inp=(D*174)(*data);out=(D*284)();lib.CalInvGearStress2((I*34)(*f['divide']),inp,out);assert list(inp)==data;outs.append(list(out))
 st=(D*25)();probe.ExistingObservedStiffness(st);s=list(st);v=outs[0];kprod=s[12]*s[13]*s[18]*s[19]*s[21]
 valid=all(math.isfinite(x) and x>0 for x in [v[0],v[1],v[143],kprod])
 zb=v[1]/(v[0]*math.sqrt(kprod)) if valid else None;zd=v[143]/(v[0]*math.sqrt(kprod)) if valid else None
 finite=[i for i,(x,y) in enumerate(zip(*outs)) if math.isfinite(x) and math.isfinite(y)]
 mismatch=[i for i in finite if not math.isclose(outs[0][i],outs[1][i],rel_tol=1e-12,abs_tol=1e-12)]
 row=dict(z=[z1,z2],input=data,out=v,stiffness=s,inferred_ZB=zb,inferred_ZD=zd,nonfinite_indices=[i for i,x in enumerate(v) if not math.isfinite(x)],finite_product_comparisons=len(finite),finite_product_mismatches=mismatch,scope='diagnostic internal branch reachability only; full geometry and strength NOT accepted')
 rows.append(row)
 assert valid and not mismatch,'target contact observation failed'
 assert abs(zb-1)<1e-12 and abs(zd-1)<1e-12,'existing behavior changed; not an ISO reference assertion'
def safe(x):
 if isinstance(x,float) and not math.isfinite(x):return None
 if isinstance(x,list):return [safe(v) for v in x]
 if isinstance(x,dict):return {k:safe(v) for k,v in x.items()}
 return x
payload=dict(scope='Current behavior audit, NOT a conforming internal-strength regression',divide=f['divide'],rows=rows,files=[dict(path=str(x),sha256=hashlib.sha256(x.read_bytes()).hexdigest()) for x in [a.probe,a.product,r/'RVReducerBasic/InvoluteContactFactors.cpp',r/'RVReducerBasic/InvoluteGearPairGeometryZJ.cpp']])
a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_text(json.dumps(safe(payload),indent=2,allow_nan=False),encoding='utf-8')
print('diagnostic cases',len(rows),'; current ZB=ZD=1 observed; full internal strength remains unaccepted')
