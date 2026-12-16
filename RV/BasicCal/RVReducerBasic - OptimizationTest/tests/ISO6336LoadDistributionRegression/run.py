"""ISO6336-1:2019 load distribution formula checks, with saved before/after evidence."""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
pa=argparse.ArgumentParser();pa.add_argument('dll',type=Path);pa.add_argument('--output',type=Path,required=True);pa.add_argument('--product',type=Path);pa.add_argument('--dependency-dir',action='append',default=[]);a=pa.parse_args()
handles=[os.add_dll_directory(str(Path(p).resolve())) for p in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;ptr=ctypes.POINTER(D)
fixture=json.loads((Path(__file__).resolve().parent.parent/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
base=fixture['cases']['strict_standard']['input']
init=lib.CalInvGearStress2;init.argtypes=[ctypes.POINTER(ctypes.c_int),ptr,ptr];init.restype=None
allow=lib.BetaAllowance;allow.argtypes=[ctypes.c_int,D,D,D,ptr];allow.restype=None
beta=lib.BetaFactors;beta.argtypes=[ptr,ptr];beta.restype=None
alpha=lib.AlphaFactors;alpha.argtypes=[ptr,ptr];alpha.restype=None
def initialize(data=base):
 out=(D*284)();init((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),out);return list(out)
steel=[1,2,3,4,5,8,9]
def ybeta(t,s,f,v):
 if t in steel:
  y=320/s*f
  if v>5:y=min(y,(25600 if v<=10 else 12800)/s)
  return min(y,f)
 if t in [6,7]:return min(.55*f,math.inf if v<=5 else (45 if v<=10 else 22))
 return min(.15*f,6)
def chi(t,s):return max(0,1-320/s) if t in steel else (.45 if t in [6,7] else .85)
def yalpha(t,s,f,v):
 if t in steel:return 160/s*min(f,math.inf if v<=5 else (80 if v<=10 else 40))
 if t in [6,7]:return .275*min(f,math.inf if v<=5 else (80 if v<=10 else 40))
 return min(.075*f,3)
errors=[];runs=[];counts=dict(allowance=0,beta=0,alpha=0)
def check(kind,parameters,actual,expected):
 counts[kind]+=1
 wrong=[dict(index=i,actual=x,expected=y) for i,(x,y) in enumerate(zip(actual,expected)) if not math.isfinite(x) or not math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)]
 if wrong:errors.append(dict(kind=kind,parameters=parameters,wrong=wrong))
 runs.append(dict(kind=kind,parameters=parameters,actual=actual,expected=expected))
for t,s,f,v in itertools.product(range(1,15),[250,650,1500],[0,10,39.999999,40,40.000001,79.999999,80,81,120],[0,5,5.000001,7.5,10,10.000001,20]):
 out=(D*2)();allow(t,s,f,v,out);check('allowance',[t,s,f,v],list(out),[ybeta(t,s,f,v),chi(t,s)])
# Ordinary external gear assembly only; favourable contact-pattern qualification
# and the source of ISO1328 class-5 slope tolerance are explicitly not validated.
for types,v,mod,line,geometry in itertools.product([(10,10),(1,1),(6,7),(1,10),(10,1),(8,6)],[3,7.5,20],range(1,7),[30,200,1200],[(0,0,60,20,60,20),(8,9,100,20,100,25),(120,160,100,12,80,20)]):
 initialize();fh1,fh2,b1,h1,b2,h2=geometry;limits=(1500,850)
 p=[*types,*limits,v,fh1,fh2,mod,0,line,b1,h1,b2,h2,1.1,1.2,1.05]
 out=(D*14)();beta((D*17)(*p),out);kh,kf,fy,fsh,fma,fm,cgb,b,d,dsh,kp,offset,span,np=list(out)
 # kp is checked for the actual assembly type; all other geometry comes from
 # the fixed public fixture, and this independently evaluates formula (59).
 stiff=d/dsh>=1.15;expected_kp={1:.48 if stiff else .8,2:-.48 if stiff else -.8,3:1.33,4:-.36 if stiff else -.6,5:-.6 if stiff else -1}[int(base[164])]
 expected_fm=line*b*1.1*1.2*1.05
 bx=2*np-1
 ref_fsh=expected_fm/b*.023*(abs(bx+expected_kp*offset*span/d**2*(d/dsh)**4-.3)+.3)*(b/d)**2
 B1,B2={1:(1,1),2:(1,.5),3:(.5,.5),4:(.1,1),5:(.1,.5),6:(.7,.7)}[mod]
 fx=max(1.33*B1*ref_fsh+B2*math.hypot(fh1,fh2),.005*expected_fm/b,.5*(fh1+fh2))
 y=(ybeta(types[0],limits[0],fx,v)+ybeta(types[1],limits[1],fx,v))/2
 ref_fy=fx-y;q=ref_fy*cgb/(expected_fm/b)
 ref_kh=math.sqrt(2*q) if q>=2 else 1+q/2
 bh=max(3,min(b1/h1,b2/h2));nf=bh**2/(1+bh+bh**2);ref_kf=ref_kh**nf
 check('beta',p,[kh,kf,fy,fsh,fma,fm,kp],[ref_kh,ref_kf,ref_fy,ref_fsh,math.hypot(fh1,fh2),expected_fm,expected_kp])
# Force the full-face/partial-face threshold q=2 and its two neighbours.
for target in [2-1e-9,2,2+1e-9]:
 initialize();p=[10,10,1500,1500,3,0,0,1,0,200,60,20,60,20,1.1,1.2,1.05]
 out=(D*14)();beta((D*17)(*p),out)
 loaded=200*1.1*1.2*1.05;desired_fy=target*loaded/out[6]
 # Hardened materials have ybeta=min(.15*Fx,6).
 desired_fx=desired_fy/.85 if desired_fy<=34 else desired_fy+6
 p[5]=desired_fx-1.33*out[3]
 assert p[5]>=0
 out=(D*14)();beta((D*17)(*p),out)
 refkh=math.sqrt(2*target) if target>=2 else 1+target/2
 check('beta',p,[out[0],out[1],out[2]],[refkh,refkh**(9/13),desired_fy])
for eg,types,v,dev,modified,line in itertools.product([1.4,2,2.000000001,3],[(10,10),(1,1),(6,7),(1,10),(10,1)],[3,7.5,10.000001,20],[(10,12),(12,10),(60,100),(100,60)],[0,1],[30,200,1200]):
 initialize();fp,ff=dev;limits=(1500,850);ea=1.4;ze=1/math.sqrt(ea);cga=17.5
 p=[eg,ea,ze,fp,ff,v,*types,*limits,modified,line,1.1,1.2,1.05,1.15,cga]
 out=(D*3)();alpha((D*17)(*p),out)
 selected=max(fp,ff)*(0.5 if modified else 1)
 y=(yalpha(types[0],limits[0],selected,v)+yalpha(types[1],limits[1],selected,v))/2
 determinant=line*1.1*1.2*1.05*1.15
 raw=.9+.4*cga*(selected-y)/determinant
 raw=eg/2*raw if eg<=2 else .9+.4*math.sqrt(2*(eg-1)/eg)*cga*(selected-y)/determinant
 refkh=max(1,min(raw,eg/(ea*ze**2)));refkf=max(1,min(raw,eg/(.25*ea+.75)))
 check('alpha',p,list(out),[refkh,refkf,determinant])
if a.product:
 product=ctypes.CDLL(str(a.product.resolve()));call=product.CalInvGearStress2;call.argtypes=init.argtypes;call.restype=None
 for name,c in fixture['cases'].items():
  actual=initialize(c['input']);out=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*c['input']),out)
  assert actual==list(out),name
  for i,e in c['expected'].items():assert abs(actual[int(i)]-e)<1e-6
# Real public-input pipeline scenarios; stiffness/Kv are observed upstream
# conditions here, not independently certified by this load-factor test.
snapshot=lib.DistributionSnapshot;snapshot.argtypes=[ptr];snapshot.restype=None
full=[]
for types,speed,modified in itertools.product([(1,1),(6,7),(10,1)],[3,7.5,20],[0,1]):
 data=base.copy();data[101],data[117]=types;data[97]=1500;data[113]=850
 d=data[0]*data[62]/math.cos(data[64]);data[162]=speed*60000/(math.pi*d)
 data[128]=data[136]=modified;data[152]=120;data[158]=160
 actual=initialize(data);obs=(D*28)();snapshot(obs);v=list(obs)
 kh,kf,fy,fsh,fma,fm,cgb,b,d,dsh,kp,offset,span,np,b1,h1,b2,h2,velocity,kha,kfa,det,fp,ff,cga,eg,ea,ze=v
 assert all(math.isfinite(x) for x in v)
 ref_fsh=fm/b*.023*(abs((2*np-1)+kp*offset*span/d**2*(d/dsh)**4-.3)+.3)*(b/d)**2
 fx=1.33*ref_fsh+math.hypot(120,160)
 ref_fy=fx-(ybeta(types[0],1500,fx,velocity)+ybeta(types[1],850,fx,velocity))/2
 q=ref_fy*cgb/(fm/b);refkh=math.sqrt(2*q) if q>=2 else 1+q/2
 bh=max(3,min(b1/h1,b2/h2));refkf=refkh**(bh**2/(1+bh+bh**2))
 deviation=max(fp,ff)*(.5 if modified else 1)
 ya=(yalpha(types[0],1500,deviation,velocity)+yalpha(types[1],850,deviation,velocity))/2
 raw=(eg/2*(.9+.4*cga*(deviation-ya)/det)) if eg<=2 else .9+.4*math.sqrt(2*(eg-1)/eg)*cga*(deviation-ya)/det
 refkha=max(1,min(raw,eg/(ea*ze**2)));refkfa=max(1,min(raw,eg/(.25*ea+.75)))
 expected=[refkh,refkf,ref_fy,ref_fsh,refkha,refkfa]
 observed=[kh,kf,fy,fsh,kha,kfa]
 assert all(math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10) for x,y in zip(observed,expected)),(types,speed,modified,observed,expected)
 if a.product:
  out=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),out)
  assert all(x==y or (math.isnan(x) and math.isnan(y)) for x,y in zip(actual,out))
 full.append(dict(input=data,output=actual,factors=observed,reference=expected))
result=dict(counts=counts,errors=errors,cases=runs,full_pipeline=full)
a.output.write_text(json.dumps(result,indent=2,allow_nan=False),encoding='utf-8')
print('Cases:',counts,'full pipeline:',len(full),'mismatches:',len(errors))
sys.exit(1 if errors else 0)
