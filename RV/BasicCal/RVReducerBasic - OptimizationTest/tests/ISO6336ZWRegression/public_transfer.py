import argparse,ctypes,json,math,os
from pathlib import Path
from decimal import Decimal as Q
p=argparse.ArgumentParser();p.add_argument('--new',required=True);p.add_argument('--old',required=True);p.add_argument('--probe',required=True);p.add_argument('--output',required=True);a=p.parse_args();r=Path(__file__).resolve().parents[2];D=ctypes.c_double;I=ctypes.c_int
h=[os.add_dll_directory(str(x.resolve())) for x in [Path(a.new).parent,Path(a.old).parent,Path(a.probe).parent,r/'RVAutoTest/bin/Debug/net8.0-windows',Path('C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin'),Path('D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin')]]
libs=[ctypes.CDLL(str(Path(x).resolve())) for x in [a.old,a.new,a.probe]]
for lib in libs:lib.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)]
libs[2].ExistingObservedContactLife.argtypes=[ctypes.POINTER(D)]
f=json.loads((r/'tests/ISO6336Regression/example1.json').read_text(encoding='utf-8'));rows=[]
for h1,h2 in [(57,53),(56,52),(54,45)]:
 for n in [1e4,1e6,1e10]:
  x=f['cases']['baseline']['input'].copy();x[101]=x[117]=8;x[103]=h1;x[119]=h2;x[163]=n/(60*x[162]);outs=[]
  for lib in libs:
   o=(D*284)();lib.CalInvGearStress2((I*34)(*f['divide']),(D*174)(*x),o);assert all(math.isfinite(v) for v in o);outs.append(list(o))
  v=(D*26)();libs[2].ExistingObservedContactLife(v)
  ratio=(Q(h1)-Q('32.25'))/(Q(h2)-Q('32.25'));u=min(Q(str(x[31]))/Q(str(x[0])),Q(20));aa=Q(0) if ratio<Q('1.2') else Q('.00698') if ratio>Q('1.7') else Q('.00898')*ratio-Q('.00829');zw=float(1+aa*(u-1))
  assert math.isclose(v[18],zw,rel_tol=1e-12) and v[7]==1 and v[19]==1
  z,zstat=v[16],v[17];weight=1 if z>=zstat else math.log(z)/math.log(zstat) if z>1 else 0
  ref=outs[0][144]*zw**(1-weight)
  assert math.isclose(outs[1][144],ref,rel_tol=1e-11)
  changed=[i for i,(b,c) in enumerate(zip(outs[0],outs[1])) if not math.isclose(b,c,rel_tol=1e-12,abs_tol=1e-10)];assert all(i==144 for i in changed)
  assert all(math.isclose(b,c,rel_tol=1e-12,abs_tol=1e-10) for b,c in zip(outs[1],outs[2]))
  assert math.isclose(v[23],v[21]*v[3]/v[25],rel_tol=1e-12)
  rows.append(dict(HRC=[h1,h2],pinion_cycles=n,ZW_reference=zw,gear_HP_old=outs[0][144],gear_HP_new=outs[1][144],gear_HP_reference=ref,changed_indices=changed))
Path(a.output).write_text(json.dumps(dict(cases=len(rows),errors=[],rows=rows),indent=2),encoding='utf-8');print('public transfer cases',len(rows),'errors 0')
