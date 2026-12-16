"""Q01 effective widths, Q02 signed load diagnostics, Q03 export state.
Independent width/force reference; observed upstream Y/K do not certify them anew.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--allow-load-differences',action='store_true');p.add_argument('--allow-state-change',action='store_true');p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);lib=ctypes.CDLL(str(a.dll.resolve()))
lib.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];lib.CalInvGearStress2.restype=None;lib.CalGeometry.argtypes=[P,P];lib.CalGeometry.restype=None
for name,n in [('ExistingWidthLoad',1),('ExistingLoadFlags',2),('ExistingStateSnapshot',1)]:getattr(lib,name).argtypes=[P]*n;getattr(lib,name).restype=None
f=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));base=f['cases']['baseline']['input']
def init(data):
 out=(D*284)();lib.CalInvGearStress2((I*34)(*f['divide']),(D*174)(*data),out);assert all(math.isfinite(x) for x in out);return list(out)
def close(x,y):return math.isfinite(x) and math.isclose(x,y,rel_tol=1e-11,abs_tol=1e-9)
width=[];load=[];errors=[]
for mn,delta,swap in itertools.product([4,8],[-.000001,0,.000001,2,8,20],[False,True]):
 data=base.copy();bsmall=40;bwide=bsmall+max(0,2*mn+delta);b1,b2=(bwide,bsmall) if swap else (bsmall,bwide)
 # Keep the already independently solved geometry; mn variants are checked
 # with scaled whole geometry to preserve the original tooth shape.
 scale=mn/base[62]
 for off in [0,31]:
  for k in [7,12,13,14,15,16,17,18,19,20,21]:data[off+k]*=scale
 data[62]=mn;data[65]*=scale;data[2]=b1;data[33]=b2
 output=init(data);out=(D*22)();lib.ExistingWidthLoad(out);v=list(out);expectedwidth=[min(b1,b2+2*mn),min(b2,b1+2*mn)];ft=2000*data[161]/(data[0]*mn/math.cos(data[64]))/data[67]
 assert close(v[1],min(b1,b2)) and close(v[2],ft)
 for j,w in enumerate(expectedwidth):
  y=v[4+9*j:13+9*j];nominal=ft/w*math.prod(y[2:7])/mn
  assert close(y[1],w) and close(y[7],nominal) and close(y[8],nominal*v[3])
 width.append(dict(parameters=[mn,b1,b2],effective=expectedwidth,observed=v,all_finite=True))
for t,n,ti,ni,driving,mesh in itertools.product([400,-400],[360,-360],[0,1],[0,1],[0,1],[1,-1]):
 init(base);params=[t,n,ti,ni,driving,mesh];out=(D*27)();lib.ExistingLoadFlags((D*6)(*params),out);v=list(out);z1,z2,d1,d2,np1,np2,ratio=v[:7]
 expectedT=[abs(t*z1/z2),abs(t)] if ti else [abs(t),abs(t*z2/z1)];expectedn=[abs(n*z2/z1),abs(n)] if ni else [abs(n),abs(n*z1/z2)]
 bad=[]
 expected_direction=[(1 if t>0 else -1)*mesh,(1 if t>0 else -1)] if ti else [-(1 if t>0 else -1),-(1 if t>0 else -1)*mesh]
 for j in [0,1]:
  w=v[7+10*j:17+10*j];assert w[2]==expected_direction[j];d=[d1,d2][j];np=[np1,np2][j];Ft=2000*expectedT[j]/d/np
  if not close(w[0],expectedT[j]) or not close(w[1],expectedn[j]):bad.append(j)
  if not close(w[3],Ft) or not close(w[4],Ft*math.tan(w[8])/math.cos(w[9])) or not close(w[6],Ft/(math.cos(w[8])*math.cos(w[9]))):bad.append('force'+str(j))
 assert close(ratio,-(z1/z2 if driving else z2/z1))
 if bad:errors.append(dict(kind='load',parameters=params,fields=bad))
 load.append(dict(parameters=params,actual=v,expectedT=expectedT,expectedn=expectedn,failed=bad))
states=[]
for name,c in f['cases'].items():
 init(c['input']);before=(D*14)();lib.ExistingStateSnapshot(before);src=c['input'][:71].copy();src[63]=math.degrees(src[63]);src[64]=math.degrees(src[64]);buf=(D*71)(*src);out=(D*231)();lib.CalGeometry(buf,out);after=(D*14)();lib.ExistingStateSnapshot(after)
 assert list(buf)==src and all(math.isfinite(x) for x in out)
 changed=[i for i,(x,y) in enumerate(zip(before,after)) if x!=y]
 states.append(dict(case=name,before=list(before),after=list(after),changed=changed))
r=dict(width_cases=len(width),load_cases=len(load),load_differences=len(errors),state_cases=len(states),state_changed_cases=sum(bool(x['changed']) for x in states),width=width,load=load,states=states,errors=errors)
a.output.write_text(json.dumps(r,indent=2,allow_nan=False));print({k:v for k,v in r.items() if k not in ['width','load','states','errors']})
if errors and not a.allow_load_differences or r['state_changed_cases'] and not a.allow_state_change:raise SystemExit(1)
