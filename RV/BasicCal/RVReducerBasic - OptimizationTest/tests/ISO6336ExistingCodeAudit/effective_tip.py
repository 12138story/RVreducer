"""ISO6336-3:2019 (9),(15)-(32),(62): external effective-tip bending.
The Python reference solves theta by Newton iteration, independently of the
product's bounded bisection. Load-factor values are observed upstream inputs;
this audits the root/form/stress chain, not all load-factor applicability.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--baseline',type=Path);p.add_argument('--product',type=Path);p.add_argument('--allow-differences',action='store_true');p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]]
D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);lib=ctypes.CDLL(str(a.dll.resolve()));old=ctypes.CDLL(str(a.baseline.resolve())) if a.baseline else None;product=ctypes.CDLL(str(a.product.resolve())) if a.product else None
for dll in [v for v in [lib,old,product] if v]:
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];dll.CalInvGearStress2.restype=None
 dll.CalGeometry.argtypes=[P,P];dll.CalGeometry.restype=None
lib.ExistingGeometryTrace.argtypes=[P];lib.ExistingGeometryTrace.restype=None
lib.ExistingObservedBendingLife.argtypes=[P];lib.ExistingObservedBendingLife.restype=None
lib.GetInvGearGeometryStatus.argtypes=[ctypes.POINTER(I)];lib.GetInvGearGeometryStatus.restype=None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
def call(dll,data,geometry=False):
 values=data.copy()
 if geometry:values[63:65]=map(math.degrees,values[63:65])
 src=(D*174)(*values);out=(D*(231 if geometry else 284))()
 if geometry:dll.CalGeometry(src,out)
 else:dll.CalInvGearStress2((I*34)(*fixture['divide']),src,out)
 assert list(src)==values and all(math.isfinite(x) for x in out)
 return list(out)
def reference(data,public,j,ea,eb):
 off=31*j;mn,an,beta=data[62:65];z=data[off];bb=math.asin(math.sin(beta)*math.cos(an));zn=z/(math.cos(bb)**2*math.cos(beta));d=z*mn/math.cos(beta)
 xe=data[off+4]+min(data[off+15],data[off+16])/(2*mn*math.tan(an));hf=(data[off+3]+data[off+5])*mn;rho=data[off+6]*mn
 E=math.pi*mn/4-hf*math.tan(an)+data[off+7]/math.cos(an)-(1-math.sin(an))*rho/math.cos(an)
 G=rho/mn-hf/mn+xe;H=2/zn*(math.pi/2-E/mn)-math.pi/3
 theta=math.pi/6
 for _ in range(30):
  f=2*G/zn*math.tan(theta)-H-theta;df=2*G/zn/math.cos(theta)**2-1;step=f/df;theta-=step
  if abs(step)<1e-14:break
 assert abs(2*G/zn*math.tan(theta)-H-theta)<1e-13
 dn=zn*mn;dbn=dn*math.cos(an);dan=dn+public[142*j+29]-d;ean=ea/math.cos(bb)**2
 roll=math.sqrt((dan/2)**2-(dbn/2)**2)-math.pi*d*math.cos(beta)*math.cos(an)*(ean-1)/z
 assert roll>0, 'Reflected contact branch is outside this audit'
 den=2*math.hypot(roll,dbn/2);aen=math.acos(dbn/den);inv=lambda x:math.tan(x)-x
 gamma=(math.pi/2+2*xe*math.tan(an))/zn+inv(an)-inv(aen);afen=aen-gamma
 sfn=mn*(zn*math.sin(math.pi/3-theta)+math.sqrt(3)*(G/math.cos(theta)-rho/mn))
 rhof=mn*(rho/mn+2*G*G/(math.cos(theta)*(zn*math.cos(theta)**2-2*G)))
 hfe=mn/2*((math.cos(gamma)-math.sin(gamma)*math.tan(afen))*den/mn-zn*math.cos(math.pi/3-theta)-(G/math.cos(theta)-rho/mn))
 if eb==0:fe=1 if ean<2 else .7
 elif eb>=1:fe=ean**-.5
 else:fe=math.sqrt(1-eb+eb/ean) if ean<2 else math.sqrt((1-eb)/2+eb/ean)
 yf=6*hfe/mn*math.cos(afen)/(sfn/mn)**2/math.cos(an)*fe;qs=sfn/(2*rhof);L=sfn/hfe
 assert 1<=qs<8 and hfe>0 and sfn>0
 ys=(1.2+.13*L)*qs**(1/(1.21+2.3/L));yb=(1-min(eb,1)*beta/(120*math.pi/180))/math.cos(beta)**3
 return [zn,mn,G,H,theta,dn,dbn,dan,den,aen,gamma,afen,sfn,rhof,hfe,qs,yf,ys,yb]
rows=[];errors=[];baseline_errors=[];interface_calls=0
for z1,beta,h1,h2,shift,cycles in itertools.product([30,40],[math.pi/18,math.pi/9],[0,.05,.15],[0,.05,.15],[0,.1],[1e3,1e5,3e6,1e8]):
 data=fixture['cases']['baseline']['input'].copy();mn=4;z2=2*z1;data[0]=z1;data[31]=z2;data[62]=mn;data[63]=math.pi/9;data[64]=beta;data[65]=mn*(z1+z2)/(2*math.cos(beta));data[161]=400;data[162]=360;data[163]=cycles/(60*data[162])
 for off,z,x,hk in [(0,z1,shift,h1),(31,z2,-shift,h2)]:
  data[off+2]=40;data[off+3]=1;data[off+4]=x;data[off+5]=.25;data[off+6]=.38;data[off+10]=0;data[off+12]=hk*mn;data[off+13]=0;data[off+21]=z*mn/math.cos(beta);data[off+22]=0;data[off+23]=1.25;data[off+24]=.38
  for k in [7,14,15,16,17,18,19,20]:data[off+k]=0
 output=call(lib,data);trace=(D*71)();lib.ExistingGeometryTrace(trace);status=(I*2)();lib.GetInvGearGeometryStatus(status)
 assert list(status)==[0,0], ('unverified geometry condition',list(status))
 life=(D*24)();lib.ExistingObservedBendingLife(life)
 ea,eb=trace[0],trace[1];refs=[reference(data,output,j,ea,eb) for j in [0,1]]
 for j,ref in enumerate(refs):
  v=list(trace)[13+29*j:13+29*j+19]
  failed=[k for k,(x,y) in enumerate(zip(v,ref)) if not math.isfinite(x) or not math.isclose(x,y,rel_tol=1e-9,abs_tol=1e-9)]
  # Full nominal stress uses independently reconstructed force, width and form factors.
  force=2000*data[161]/(z1*mn/math.cos(beta))/data[67]
  nominal=force/40*ref[16]*ref[17]*ref[18]/mn
  actual_nominal=output[142*j+3]
  if not math.isclose(actual_nominal,nominal,rel_tol=1e-9,abs_tol=1e-9):failed.append('sigmaF0')
  assert trace[13+29*j+19]==trace[13+29*j+20]==1, 'Rim/deep factor outside this scope'
  totalK=data[141]*data[142]*trace[3]*trace[5]*trace[7]
  stress=nominal*totalK
  state=list(life)[12*j:12*(j+1)]
  n,flim,smin,ydelta,ydeltastat,yr,yx,ynt,yntstat,fpstat,sf,sfstat=state
  assert data[101+16*j]==10, 'This coupled lifetime reference uses Eh only'
  refdelta=(1+math.sqrt(.003*.2*(1+2*ref[15])))/(1+math.sqrt(.003*.2*6))
  refdeltastat=.44*ref[17]+.12
  refstatic=flim*2*2.5*refdeltastat/smin
  refend=flim*2*refdelta*yr*yx/smin
  if n<=1000:fp=refstatic
  elif n<3e6:fp=math.exp((1-math.log(3e6/n)/math.log(3000))*math.log(refend)+math.log(3e6/n)/math.log(3000)*math.log(refstatic))
  else:fp=refend*ynt
  expected=[stress,refdelta,refdeltastat,refstatic,fp,fp*smin/stress,refstatic*smin/stress]
  observed=[output[142*j+4],ydelta,ydeltastat,fpstat,output[142*j+5],sf,sfstat]
  bad=[k for k,(x,y) in enumerate(zip(observed,expected)) if not math.isfinite(x) or not math.isclose(x,y,rel_tol=1e-9,abs_tol=1e-9)]
  if bad:failed.append(dict(coupled_stress_life_safety=bad))
  if failed:errors.append(dict(case=len(rows),gear=j,fields=failed))
 oldout=call(old,data) if old else None
 changes=[k for k,(x,y) in enumerate(zip(oldout,output)) if x!=y] if oldout else []
 if oldout:
  unexpected=[k for k in changes if k%142 not in [3,4,5]]
  if unexpected:baseline_errors.append(dict(case=len(rows),unexpected=unexpected))
  if h1==0 and h2==0 and changes:baseline_errors.append(dict(case=len(rows),zero_chamfer_changed=changes))
 if product:
  for geometry in [False,True]:
   x=call(lib,data,geometry);y=call(product,data,geometry);interface_calls+=1
   assert all(math.isclose(v,w,rel_tol=1e-12,abs_tol=1e-12) for v,w in zip(x,y))
 rows.append(dict(input=data,parameters=[z1,beta,h1,h2,shift,cycles],output=output,trace=list(trace),bending_life=list(life),reference=refs,baseline=oldout,changed_indices=changes))
for name,c in fixture['cases'].items():
 actual=call(lib,c['input'])
 if old:assert actual==call(old,c['input']), name+': original full example changed'
 if product:assert actual==call(product,c['input']),name+': installed/product mismatch'
 for k,v in c['expected'].items():assert abs(actual[int(k)]-v)<1e-6
result=dict(public_cases=len(rows),factor_checks=len(rows)*2,errors=errors,baseline_errors=baseline_errors,interface_calls=interface_calls,cases=rows)
a.output.write_text(json.dumps(result,indent=2,allow_nan=False),encoding='utf-8')
print('Effective-tip:',len(rows),'public inputs;',len(rows)*2,'independent form checks; differences:',len(errors),'baseline unexpected:',len(baseline_errors),'dual interface calls:',interface_calls)
if errors and not a.allow_differences or baseline_errors:raise SystemExit(1)
