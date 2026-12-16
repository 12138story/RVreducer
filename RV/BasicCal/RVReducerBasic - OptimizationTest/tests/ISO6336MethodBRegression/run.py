"""ISO 6336-1:2019 clause 6.5 and 8.3.6.2 formula checks.

Direct Method B cases isolate branch formulas after real example-1 initialization.
They are not complete independently solved alternative gear geometries.
"""
import argparse,ctypes,itertools,json,math,os,sys
from pathlib import Path
parser=argparse.ArgumentParser()
parser.add_argument('dll',type=Path)
parser.add_argument('--dependency-dir',action='append',default=[])
parser.add_argument('--output',type=Path,required=True)
parser.add_argument('--product',type=Path)
args=parser.parse_args()
handles=[os.add_dll_directory(str(Path(p).resolve())) for p in [args.dll.parent,*args.dependency_dir]]
lib=ctypes.CDLL(str(args.dll.resolve()))
D=ctypes.c_double;ptr=ctypes.POINTER(D)
init=lib.CalInvGearStress2;init.argtypes=[ctypes.POINTER(ctypes.c_int),ptr,ptr];init.restype=None
run=lib.MethodB;run.argtypes=[ptr,ptr];run.restype=None
running=lib.RunningIn;running.argtypes=[ctypes.c_int,D,D,D];running.restype=D
observed=lib.ObservedMaterial;observed.argtypes=[ptr];observed.restype=None
stiffness=lib.ObservedStiffness;stiffness.argtypes=[ptr];stiffness.restype=None
fixture=json.loads((Path(__file__).resolve().parent.parent/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
def initialize(data):
 out=(D*284)();init((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),out);return list(out)
base=fixture['cases']['strict_standard']['input']
def allowance(material,limit,deviation,speed):
 if material in [10,11,12,13,14]:return min(.075*deviation,3)
 cap=math.inf if speed<=5 else (80 if speed<=10 else 40)
 return (160/limit if material in [1,2,3,4,5,8,9] else .275)*min(deviation,cap)
errors=[];records=[];count=0
for material,limit,deviation,speed in itertools.product(range(1,15),[650,1500],[0,10,39.999999,40,40.000001,79.999999,80,80.000001,120],[0,5,5.000001,7.5,10,10.000001,20]):
 actual=running(material,limit,deviation,speed);expected=allowance(material,limit,deviation,speed);count+=1
 if abs(actual-expected)>1e-10:errors.append(dict(kind='running-in',material=material,limit=limit,deviation=deviation,speed=speed,actual=actual,expected=expected))
# Check actual public mapping, not only manually assigned class fields.
data=base.copy();data[93]=190000;data[109]=205000;data[96]=7.7e-6;data[112]=7.4e-6;data[97]=1200;data[113]=850;data[101]=10;data[117]=1
initialize(data);out=(D*8)();observed(out)
expected=[10,1,1200,850,190000,205000,7.7e-6,7.4e-6]
if list(out)!=expected:errors.append(dict(kind='material-mapping',actual=list(out),expected=expected))
# Full public pipeline: low-load single stiffness, including Kgamma, formula (92).
full_cases=[]
for nominal_line,gamma in itertools.product([30,75,99.999,100,125],[1,1.5,2]):
 data=base.copy()
 d1=data[0]*data[62]/math.cos(data[64]);width=min(data[2],data[33])
 data[161]=nominal_line*width*d1/2000;data[142]=gamma
 actual=initialize(data);out=(D*9)();stiffness(out)
 mn,an,beta=data[62:65]
 at=math.atan(math.tan(an)/math.cos(beta));bb=math.atan(math.tan(beta)*math.cos(at))
 zn1=data[0]/(math.cos(bb)**2*math.cos(beta));zn2=data[31]/(math.cos(bb)**2*math.cos(beta))
 x1,x2=data[4],data[35]
 q=.04723+.15551/zn1+.25791/zn2-.00635*x1-.11654*x1/zn1-.00193*x2-.24188*x2/zn2+.00529*x1*x1+.00182*x2*x2
 expected_cp=.8*.9*math.cos(beta)/q*min(1,(nominal_line*gamma/100)**.25)
 if not math.isclose(out[0],expected_cp,rel_tol=1e-10,abs_tol=1e-10):errors.append(dict(kind='low-load-stiffness',line=nominal_line,gamma=gamma,actual=out[0],expected=expected_cp))
 full_cases.append(dict(input=data,output=actual,cp=out[0],reference_cp=expected_cp))
# Independently evaluate table 8, formulas 11-22 and the Kv lower bound.
variants=[dict(),dict(types=(1,1)),dict(types=(6,7)),dict(types=(1,10)),dict(limits=(1500,850)),dict(gamma=1.5),dict(ka=1.25),dict(line=30),dict(line=99.999999),dict(ca=(10,70),cf=(7,2)),dict(ca=(500,500)),dict(quality=(6,6)),dict(quality=(5,7)),dict(modified=(0,0),ca=(0,0)),dict(modified=(0,0)),dict(ca=(0,0)),dict(deviation=100,profile=120),dict(line=30,deviation=300,profile=350)]
for eg,ratio,variant in itertools.product([1.2,1.5,1.500001,1.999999,2,2.000001,2.5,2.500001,3],[0,.3,.5,.85,1,1.15,1.150001,1.499999,1.5,1.500001,2],variants):
 initialize(base)
 types=variant.get('types',(10,10));limits=variant.get('limits',(1500,850) if types[0]!=types[1] else (1500,1500))
 ca=variant.get('ca',(70,70));cf=variant.get('cf',(0,0));quality=variant.get('quality',(5,5));modified=variant.get('modified',(1,1))
 ka=variant.get('ka',1);gamma=variant.get('gamma',1);line=variant.get('line',base[161]*2000/(base[0]*base[62]/math.cos(base[64]))/min(base[2],base[33]))
 deviation=variant.get('deviation',10);profile=variant.get('profile',12)
 p=[ratio,eg,*types,*limits,deviation,profile,ka,gamma,line,*ca,*cf,*quality,*modified]
 out=(D*18)();run((D*19)(*p),out);v=list(out);kv,N,ns,speed,cp,yp,yf,Bp,Bf,Bk,*cv,ne=v
 loaded=line*ka*gamma
 refns=.5+.35*math.sqrt(loaded/100) if loaded<100 else .85
 refyp=allowance(types[0],limits[0],deviation,speed)
 refyf=allowance(types[0],limits[0],profile,speed)
 if types[0]!=types[1] or limits[0]!=limits[1]:
  refyp=(refyp+allowance(types[1],limits[1],deviation,speed))/2
  refyf=(refyf+allowance(types[1],limits[1],profile,speed))/2
 refbp=cp*(deviation-refyp)/loaded;refbf=cp*(profile-refyf)/loaded
 if max(quality)>5:refbk=1
 else:
  relief=min(ca[0]+cf[1],ca[1]+cf[0])
  if not any((*ca,*cf)):
   cay=lambda s:((s/97-18.45)**2)/18+1.5
   relief=cay(limits[0]) if types[0]==types[1] and limits[0]==limits[1] else (cay(limits[0])+cay(limits[1]))/2
  refbk=abs(1-cp*relief/loaded)
 cvref=[.32,.34,.23,.9,.47,.47] if eg<=2 else [.32,.57/(eg-.3),.096/(eg-1.56),(.57-.05*eg)/(eg-1.44),.47,.12/(eg-1.74)]
 cvref.append(.75 if eg<=1.5 else (1 if eg>2.5 else .125*math.sin(math.pi*(eg-2))+.875))
 c1,c2,c3,c4,c5,c6,c7=cvref
 lo=c1*refbp+c2*refbf+c4*refbk+1;hi=c5*refbp+c6*refbf+c7
 expectedkv=1+N*(c1*refbp+c2*refbf+c3*refbk) if N<=refns else (lo if N<=1.15 else (hi if N>=1.5 else hi+(lo-hi)*(1.5-N)/.35))
 if N<=refns or N>1.15:expectedkv=min(2,expectedkv)
 expectedkv=max(1,expectedkv)
 reference=[expectedkv,N,refns,speed,cp,refyp,refyf,refbp,refbf,refbk,*cvref,ne]
 fields=['Kv','N','NS','speed','cp','yp','yf','Bp','Bf','Bk','Cv1','Cv2','Cv3','Cv4','Cv5','Cv6','Cv7','nE1']
 failed=[dict(field=k,actual=a,expected=b) for k,a,b in zip(fields,v,reference) if not math.isfinite(a) or not math.isclose(a,b,rel_tol=1e-10,abs_tol=1e-10)]
 if failed:errors.append(dict(kind='method-b',parameters=p,failed=failed))
 records.append(dict(parameters=p,actual=v,reference=reference))
if args.product:
 product=ctypes.CDLL(str(args.product.resolve()));call=product.CalInvGearStress2;call.argtypes=init.argtypes;call.restype=None
 for c in full_cases:
  out=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*c['input']),out)
  assert c['output']==list(out),'low-load product/probe differs'
 for name,c in fixture['cases'].items():
  actual=initialize(c['input']);out=(D*284)();call((ctypes.c_int*34)(*fixture['divide']),(D*174)(*c['input']),out)
  assert actual==list(out),name+': product/probe differs'
  for index,expected in c['expected'].items():assert abs(actual[int(index)]-expected)<1e-6
args.output.write_text(json.dumps(dict(running_in_cases=count,method_b_cases=len(records),errors=errors,cases=records,full_pipeline_cases=full_cases),indent=2,allow_nan=False),encoding='utf-8')
print(f'Running-in cases: {count}; Method B cases: {len(records)}; full low-load cases: {len(full_cases)}; mismatches: {len(errors)}')
print('Known boundary: no invalid input coverage; no claim of full geometry/strength validation for synthetic branch cases.')
sys.exit(1 if errors else 0)
