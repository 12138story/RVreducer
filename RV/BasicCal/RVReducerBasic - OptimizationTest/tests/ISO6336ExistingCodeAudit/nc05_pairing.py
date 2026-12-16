"""NC05: existing floor execution and conditional alternative-floor sensitivity.
No alternative is declared to be the ISO selection. fsh and mesh stiffness are
observed upstream conditions, not independently certified by this script.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--product',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,a.product.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);lib=ctypes.CDLL(str(a.dll.resolve()));product=ctypes.CDLL(str(a.product.resolve()))
for d in [lib,product]:d.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];d.CalInvGearStress2.restype=None
lib.ExistingFaceLoadTrace.argtypes=[P];lib.ExistingFaceLoadTrace.restype=None
f=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'));base=f['cases']['baseline']['input'];rows=[];swap={};btable={1:(1,1),2:(1,.5),3:(.5,.5),4:(.1,1),5:(.1,.5),6:(.7,.7)}
def call(d,data):
 out=(D*284)();d.CalInvGearStress2((I*34)(*f['divide']),(D*174)(*data),out);v=list(out);assert all(math.isfinite(x) for x in v),'nonfinite public output; excluded from finite numerical comparison';return v
def close(x,y):return math.isfinite(x) and math.isfinite(y) and math.isclose(x,y,rel_tol=1e-11,abs_tol=1e-10)
for fav,mode,pair,torque,widths in itertools.product([0,1],range(1,7),[(0,0),(2,8),(8,2),(8,8),(40,1)],[400,9000],[(100,100),(80,120)]):
 data=base.copy();data[126]=data[134]=fav;data[127]=data[135]=mode;data[152],data[158]=pair;data[161]=torque;data[2],data[33]=widths
 actual=call(lib,data);installed=call(product,data);assert actual==installed,'observer/public product mismatch'
 buf=(D*24)();lib.ExistingFaceLoadTrace(buf);v=list(buf);assert all(math.isfinite(x) for x in v);Fm,b,Ft,ka,kg,kv,c,fsh,fma,Fby,kh,kf,d1,velocity,fh1,fh2,m1,m2,lim1,lim2,bh1,bh2,typ,favour=v
 assert [fh1,fh2]==list(pair) and typ==mode and favour==fav and m1==m2==10
 assert close(Fm,Ft*ka*kg*kv) and close(b,min(widths)) and close(fma,math.hypot(*pair))
 B1,B2=btable[mode];raw=.05*math.sqrt(d1)+.35*math.sqrt(b)+4;unit=1 if raw>10 else (.5 if raw>=5 else .1);grade5=math.floor(raw/unit+.5)*unit
 unbounded=abs(1.33*B1*fsh-grade5) if fav else 1.33*B1*fsh+B2*math.hypot(*pair)
 line=Fm/b;load_floor=.005*line;current_floor=max(load_floor,.5*sum(pair));initial=max(unbounded,current_floor);bh=max(3,min(bh1,bh2));nf=bh*bh/(1+bh+bh*bh)
 def factors(initial):
  effective=initial-min(.15*initial,6);ratio=effective*c/(2*line);KH=math.sqrt(4*ratio) if ratio>=1 else 1+ratio;return effective,KH,KH**nf
 ref=factors(initial);assert all(close(x,y) for x,y in zip(ref,[Fby,kh,kf]))
 alternatives={}
 for name,deviation_floor in [('half_arithmetic_mean',.25*sum(pair)),('half_maximum',.5*max(pair)),('half_root_sum_square',.5*math.hypot(*pair))]:
  floor=max(load_floor,deviation_floor);ev,H,F=factors(max(unbounded,floor));alternatives[name]=dict(scope='conditional diagnostic only, not an accepted ISO interpretation',floor=floor,initial=max(unbounded,floor),KHbeta=H,KFbeta=F,current_KH_ratio=kh/H,current_KF_ratio=kf/F)
 row=dict(favourable=fav,helix_mode=mode,pair=list(pair),torque=torque,widths=list(widths),upstream_observed=dict(fsh=fsh,cGammaBeta=c,velocity=velocity),fma=fma,unbounded_initial=unbounded,load_floor=load_floor,current_floor=current_floor,initial=initial,observed=[Fby,kh,kf],independent_conditional_reference=list(ref),floor_active=current_floor>unbounded,alternatives=alternatives)
 rows.append(row)
 if pair in [(2,8),(8,2)]:
  key=(fav,mode,torque,widths);prior=swap.get(key)
  if prior is not None:assert actual==prior,'two fH input magnitudes swapped: results should be symmetric in the existing implementation'
  else:swap[key]=actual
for name,c in f['cases'].items():
 out=call(lib,c['input']);assert out==call(product,c['input']);assert all(abs(out[int(k)]-val)<1e-6 for k,val in c['expected'].items())
r=dict(scope='Execution/reference agreement under the current half-sum convention; not validation of that pairing as ISO 58',public_controlled_inputs=len(rows),finite_public_correspondence=len(rows),floor_active=sum(x['floor_active'] for x in rows),swapped_deviation_pairs=len(swap),hypothetical_floor_effects={name:sum(x['alternatives'][name]['current_KH_ratio']>1+1e-12 for x in rows) for name in rows[0]['alternatives']},rows=rows)
a.output.write_text(json.dumps(r,indent=2,allow_nan=False),encoding='utf-8');print({k:v for k,v in r.items() if k!='rows'})
