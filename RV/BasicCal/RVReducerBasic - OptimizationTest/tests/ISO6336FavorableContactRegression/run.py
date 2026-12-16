"""Conditional favourable-contact floor and ISO6336-2 contact-ratio checks."""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
pa=argparse.ArgumentParser();pa.add_argument('dll',type=Path);pa.add_argument('--output',type=Path,required=True);pa.add_argument('--product',type=Path);pa.add_argument('--dependency-dir',action='append',default=[]);a=pa.parse_args()
handles=[os.add_dll_directory(str(Path(p).resolve())) for p in [a.dll.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.dll.resolve()));D=ctypes.c_double;ptr=ctypes.POINTER(D)
fixture=json.loads((Path(__file__).resolve().parent.parent/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
base=fixture['cases']['strict_standard']['input'];init=lib.CalInvGearStress2;init.argtypes=[ctypes.POINTER(ctypes.c_int),ptr,ptr];init.restype=None
fav=lib.FavorableFactors;fav.argtypes=[ptr,ptr];fav.restype=None
ratio=lib.RatioFactors;ratio.argtypes=[D,D,D,ptr];ratio.restype=None
snap=lib.FullContactSnapshot;snap.argtypes=[ptr];snap.restype=None
def initialize(data=base):
 out=(D*284)();init((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),out);return list(out)
def rounded(value):
 unit=1 if value>10 else (.5 if value>=5 else .1)
 return math.floor(value/unit+.5)*unit
def ze(ea,eb,beta):
 if abs(beta)<1e-8:return math.sqrt((4-ea)/3)
 return math.sqrt((4-ea)/3*(1-eb)+eb/ea) if eb<1 else math.sqrt(1/ea)
def yb(t,s,f,v):
 if t==1:return min(f,320/s*f,math.inf if v<=5 else ((25600 if v<=10 else 12800)/s))
 return min(.15*f,6)
records=[];errors=[]
def record(kind,p,v,e):
 bad=[dict(index=i,actual=x,expected=y) for i,(x,y) in enumerate(zip(v,e)) if not math.isfinite(x) or not math.isclose(x,y,rel_tol=1e-10,abs_tol=1e-10)]
 records.append(dict(kind=kind,input=p,actual=v,reference=e))
 if bad:errors.append(dict(kind=kind,input=p,wrong=bad))
for dims,line,mod,types,fh in itertools.product([(5,20,4),(140,850,100),(1000,3000,500)],[30,200,600,1200,2400],range(1,7),[(10,10),(1,1),(10,1)],[(0,0),(8,9),(20,40)]):
 initialize();d1,d2,b=dims;fh1,fh2=fh;p=[*types,1500,850,7.5,fh1,fh2,mod,1,line,b,20,b,20,1.1,1.2,1.05,d1,d2,b]
 out=(D*14)();fav((D*20)(*p),out);v=list(out)
 B1={1:1,2:1,3:.5,4:.1,5:.1,6:.7}[mod]
 f5=rounded(.05*math.sqrt(d1)+.35*math.sqrt(b)+4)
 # Preserve the existing product's arithmetic-mean pairing convention. This
 # is a conditional implementation test, not certification of that convention.
 minimum=max(.005*line*1.1*1.2*1.05,.5*(fh1+fh2))
 fx=max(abs(1.33*B1*v[3]-f5),minimum)
 fy=fx-(yb(types[0],1500,fx,7.5)+yb(types[1],850,fx,7.5))/2
 q=fy*v[6]/(line*1.1*1.2*1.05);kh=math.sqrt(2*q) if q>=2 else 1+q/2
 bh=max(3,b/20);kf=kh**(bh**2/(1+bh+bh**2))
 record('favourable',p,v[:3],[kh,kf,fy])
for ea,beta in itertools.product([1.05,1.2,1.4,1.8,2,2.1,2.5],[0,math.radians(10)]):
 for eb in ([0] if beta==0 else [0,.25,.999999999,1,1.000000001,1.5]):
  initialize();out=(D*4)();ratio(ea,eb,beta,out);z=ze(ea,eb,beta)
  record('ratio',[ea,eb,beta],list(out),[z,z,max(1,(ea+eb)/(ea*z*z)),max(1,(ea+eb)/(.25*ea+.75))])
product=None
if a.product:
 product=ctypes.CDLL(str(a.product.resolve()));call=product.CalInvGearStress2;call.argtypes=init.argtypes;call.restype=None
 for name,c in fixture['cases'].items():
  actual=initialize(c['input']);out=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*c['input']),out)
  assert actual==list(out),name
  for i,e in c['expected'].items():assert abs(actual[int(i)]-e)<1e-6
full=[]
for beta,width,fp,favourable in itertools.product([0,5,15.8],[20,100],[10,10000],[0,1]):
 data=base.copy();angle=math.radians(beta);data[0]=20;data[31]=80;data[4]=data[35]=0
 data[64]=angle;data[65]=data[62]*100/(2*math.cos(angle));data[2]=data[33]=width
 for i in [14,45,15,16,46,47]:data[i]=0
 data[150]=data[156]=fp;data[151]=data[157]=fp;data[126]=data[134]=favourable
 actual=initialize(data);out=(D*26)();snap(out);v=list(out)
 nonfinite=[i for i,x in enumerate(actual) if not math.isfinite(x)]
 assert all(math.isfinite(actual[i]) for i in [0,1,2,3,4,5,142,143,144,145,146,147]),('nonfinite stress',beta,width,fp,favourable)
 ea,eb,eg,ang=v[2:6];z=ze(ea,eb,ang)
 if abs(v[0]-z)>1e-10 or abs(v[1]-z)>1e-10:errors.append(dict(kind='public-ratio',input=[beta,width,fp,favourable],actual=v[:2],reference=z))
 # Upstream KHalpha raw expression is independently evaluated from observed
 # stiffness/determinant load; hardened-material running-in and compensation.
 deviation=.5*max(v[16],v[17]);running=min(.075*deviation,3);cga=v[14];loaded=v[15]
 raw=eg/2*(.9+.4*cga*(deviation-running)/loaded) if eg<=2 else .9+.4*math.sqrt(2*(eg-1)/eg)*cga*(deviation-running)/loaded
 expectedkh=max(1,min(raw,eg/(ea*z*z)))
 if not math.isclose(v[6],expectedkh,abs_tol=1e-10,rel_tol=1e-10):errors.append(dict(kind='public-KHalpha',input=[beta,width,fp,favourable],actual=v[6],reference=expectedkh))
 if product:
  output=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),output);assert all(x==y or (math.isnan(x) and math.isnan(y)) for x,y in zip(actual,output))
 full.append(dict(input=data,output=[x if math.isfinite(x) else None for x in actual],nonfinite_output_indices=nonfinite,state=v,reference_Zepsilon=z,reference_KHalpha=expectedkh))
a.output.write_text(json.dumps(dict(errors=errors,cases=records,full_pipeline=full),indent=2,allow_nan=False),encoding='utf-8')
print('Conditional favourable cases:',sum(r['kind']=='favourable' for r in records),'ratio cases:',sum(r['kind']=='ratio' for r in records),'full pipeline:',len(full),'mismatches:',len(errors))
sys.exit(1 if errors else 0)
