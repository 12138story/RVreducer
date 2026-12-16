"""Controlled Eq59/60 expression regression; not complete double-helical strength acceptance."""
import ctypes as C,json,math,os,argparse
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--before',required=True);p.add_argument('--after',required=True);p.add_argument('--output',required=True);a=p.parse_args()
r=Path(__file__).resolve().parents[2]
h=[os.add_dll_directory(str(d)) for d in [r/'RVAutoTest/bin/Debug/net8.0-windows',Path('C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin'),Path('D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin')] if d.exists()]
def load(path):
 lib=C.CDLL(path);lib.Eq60Probe.argtypes=[C.POINTER(C.c_double),C.POINTER(C.c_double)];lib.Eq60Probe.restype=None;return lib
old,new=load(a.before),load(a.after);rows=[]
for typ in [1,2,3,4,1001]:
 for np in [1,3]:
  for assembly in range(1,6):
   for stiff in [0,1]:
    for offset in [0.,10.]:
     for dsh in [80.,95.]:
      values=[typ,np,assembly,stiff,100.,100.,dsh,offset,200.,10000.]
      kp=([.48,-.48,1.33,-.36,-.6] if stiff and 100/dsh>=1.15 else [.8,-.8,1.33,-.6,-1])[assembly-1]
      double=typ>=500;B= (0.5+(200-100/np)/(100/np)) if double else (1+2*(100-100/np)/(100/np))
      width=50. if double else 100.
      expected=100*.023*(2 if double else 1)*(abs(B+kp*offset*200/100**2*(100/dsh)**4-.3)+.3)*(width/100)**2
      outs=[]
      for lib in [old,new]:
       out=(C.c_double*2)();lib.Eq60Probe((C.c_double*10)(*values),out);outs.append(list(out))
      assert math.isclose(outs[1][0],expected,rel_tol=1e-12,abs_tol=1e-12),(values,outs,expected)
      assert outs[1][1]==kp
      assert math.isclose(outs[1][0],outs[0][0]*(2 if double else 1),rel_tol=1e-12)
      rows.append(dict(input=values,before=outs[0],after=outs[1],expected=expected))
Path(a.output).write_text(json.dumps(dict(scope=__doc__,cases=rows,count=len(rows),errors=[]),indent=2));print('PASS',len(rows),'controlled Eq59/60 conditions')
