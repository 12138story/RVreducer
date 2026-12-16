"""ISO6336-2:2019 contact-factor audit; unverified domains are classified, not passed."""
import argparse,ctypes,itertools,json,math,os,sys,collections,hashlib
from pathlib import Path
pa=argparse.ArgumentParser();pa.add_argument('probe',type=Path);pa.add_argument('--product',type=Path,required=True);pa.add_argument('--output',type=Path,required=True);pa.add_argument('--dependency-dir',action='append',default=[]);a=pa.parse_args()
handles=[os.add_dll_directory(str(Path(p).resolve())) for p in [a.probe.parent,a.product.parent,*a.dependency_dir]]
lib=ctypes.CDLL(str(a.probe.resolve()));product=ctypes.CDLL(str(a.product.resolve()));D=ctypes.c_double;ptr=ctypes.POINTER(D)
fixture=json.loads((Path(__file__).resolve().parent.parent/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
base=fixture['cases']['strict_standard']['input']
for dll in [lib,product]:
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(ctypes.c_int),ptr,ptr];dll.CalInvGearStress2.restype=None
factor=lib.ContactFactors;factor.argtypes=[D,D,D,D,D,D,ctypes.c_int,ptr];factor.restype=None
snap=lib.ContactSnapshot;snap.argtypes=[ptr];snap.restype=None
errors=[];controlled=[];cases=[];counts=collections.Counter()
def call(dll,data):
 out=(D*284)();dll.CalInvGearStress2((ctypes.c_int*34)(*fixture['divide']),(D*174)(*data),out);return list(out)
def safe(values):return [x if math.isfinite(x) else None for x in values]
def compare(kind,key,actual,expected):
 if not math.isfinite(actual) or not math.isclose(actual,expected,rel_tol=1e-9,abs_tol=1e-8):errors.append(dict(kind=kind,case=key,actual=actual if math.isfinite(actual) else None,expected=expected))
def from_radii(c1,c2,a1,a2,pitch,eb,beta,quality):
 b1=a1-pitch;b2=c1+c2-b1;d2=a2-pitch;d1=c1+c2-d2
 m1=math.sqrt(c1*c2/(b1*b2));m2=math.sqrt(c1*c2/(d1*d2))
 if abs(beta)<1e-8:return max(1,m1),max(1,m2),m1,m2
 high=math.sqrt({1:1,2:1.07,3:1.2}[quality]);weight=min(1,eb)
 return (1-weight)*max(1,m1)+weight*high,(1-weight)*max(1,m2)+weight*high,m1,m2
for (z1,z2),ea,eb,beta,r,quality in itertools.product([(17,103),(20,24),(40,41),(40,80)],[1.05,1.2,1.5,1.999999999,2],[0,.25,.999999999,1,1.000000001,1.5],[0,math.radians(10)],[.3,.8,1.2],range(1,4)):
 if beta==0 and eb!=0:continue
 if r>=ea:continue
 c1=z1/(2*math.pi)*math.tan(math.radians(20));c2=z2/(2*math.pi)*math.tan(math.radians(20))
 tip1=c1+r;tip2=c2+ea-r
 # Keep A,C,E and B,D within positive involute roll radii; no shortened root.
 if min(c1-(ea-r),c2-r,tip1-1,tip2-1)<=0:continue
 out=(D*11)();factor(z1,z2,ea,eb,beta,r,quality,out)
 zb,zd,m1,m2=from_radii(c1,c2,tip1,tip2,1,eb,beta,quality)
 key=[z1,z2,ea,eb,beta,r,quality]
 compare('controlled-ZB',key,out[0],zb);compare('controlled-ZD',key,out[1],zd)
 counts['controlled_verified']+=1;counts['controlled_M1_gt1' if m1>1 else 'controlled_M1_le1']+=1;counts['controlled_M2_gt1' if m2>1 else 'controlled_M2_le1']+=1
 controlled.append(dict(input=key,actual=list(out[:2]),reference=[zb,zd],M=[m1,m2]))
# Characterize unsupported regimes without assigning a false formula reference.
characterized=[]
for ea,eb,beta in [(0.9,1.5,10),(2.1,0,0),(2.4,.5,10)]:
 out=(D*11)();factor(40,80,ea,eb,math.radians(beta),.4,1,out)
 characterized.append(dict(ea=ea,eb=eb,beta_degrees=beta,Z=safe(out[:2]),status='not_verified_outside_6_3'))
inputs=[('example1_'+name,c['input']) for name,c in fixture['cases'].items()]
for (z1,z2),beta,width,quality,tip in itertools.product([(17,103),(20,24),(40,41),(20,80),(40,80)],[0,5,15.8],[20,100],range(1,4),[-.5,0,.5]):
 data=base.copy();data[0]=z1;data[31]=z2;data[4]=data[35]=0;data[2]=data[33]=width;data[64]=math.radians(beta);data[65]=data[62]*(z1+z2)/(2*math.cos(data[64]));data[145]=quality
 data[14]=data[45]=tip*data[62]
 for i in [15,16,46,47]:data[i]=0
 inputs.append((f'z{z1}_{z2}_b{beta}_w{width}_q{quality}_tip{tip}',data))
for key,data in inputs:
 observed=call(lib,data);actual=call(product,data)
 assert all(x==y or (math.isnan(x) and math.isnan(y)) for x,y in zip(observed,actual)),key+': product/probe mismatch'
 if key.startswith('example1_'):
  for i,e in fixture['cases'][key[len('example1_'):]]['expected'].items():compare('example1-stress',key,actual[int(i)],e)
 out=(D*44)();snap(out);v=list(out)
 z1,z2,mn,beta,at,awt,bb,aw,b,d1,d2,db1,db2,dfa1,dfa2,dff1,dff2,dna1,dna2,dnf1,dnf2,ea,eb,ga,zb,zd,zh,ze,zratio,zbeta,ft,ka,kg,kv,khb,kha,h0,h1,h2,E1,E2,nu1,nu2,q=v
 nonfinite=[i for i,x in enumerate(actual) if not math.isfinite(x)]
 essential=v[:24]+v[26:37]+v[39:]
 if not all(math.isfinite(x) for x in essential):
  counts['invalid_geometry']+=1;cases.append(dict(key=key,input=data,status='invalid_geometry',state=safe(v),nonfinite_output_indices=nonfinite));continue
 # Verify the upstream reference/base geometry against the public raw inputs.
 input_beta=data[64];input_at=math.atan(math.tan(data[63])/math.cos(input_beta))
 input_d1=data[62]*data[0]/math.cos(input_beta);input_d2=data[62]*data[31]/math.cos(input_beta)
 input_db1=input_d1*math.cos(input_at);input_db2=input_d2*math.cos(input_at)
 input_awt=math.acos((input_db1+input_db2)/(2*data[65]));input_bb=math.atan(math.tan(input_beta)*math.cos(input_at))
 for name,x,y in [('d1',d1,input_d1),('d2',d2,input_d2),('db1',db1,input_db1),('db2',db2,input_db2),('alpha_t',at,input_at),('alpha_wt',awt,input_awt),('beta_b',bb,input_bb),('width',b,min(data[2],data[33])),('overlap',eb,min(data[2],data[33])*math.sin(input_beta)/(math.pi*data[62]))]:compare('raw-geometry-'+name,key,x,y)
 pitch=math.pi*db1/z1;c1=db1/2*math.tan(awt);c2=db2/2*math.tan(awt);total=c1+c2
 radius=lambda d,db: math.sqrt(max(0,d*d-db*db))/2
 root1=radius(dff1,db1);root2=radius(dff2,db2);tip1=radius(dfa1,db1);tip2=radius(dfa2,db2)
 lo=max(0,root1,total-tip2);hi=min(tip1,total,total-root2)
 if lo>=hi:
  counts['empty_contact_interval']+=1;cases.append(dict(key=key,input=data,status='empty_contact_interval',state=safe(v),nonfinite_output_indices=nonfinite));continue
 reference_geometry=[2*math.hypot(db1/2,hi),2*math.hypot(db2/2,total-lo),2*math.hypot(db1/2,lo),2*math.hypot(db2/2,total-hi),(hi-lo)/pitch,(hi-lo)]
 for name,x,y in zip(['dNa1','dNa2','dNf1','dNf2','epsilon_alpha','g_alpha'],[dna1,dna2,dnf1,dnf2,ea,ga],reference_geometry):compare('active-interval-'+name,key,x,y)
 # ISO6336-2 8.3.1 roll-angle minima, evaluated independently from the interval.
 a1=radius(dna1,db1);a2=radius(dna2,db2);nf1=radius(dnf1,db1);nf2=radius(dnf2,db2);t=math.tan(awt)
 ea1=(min(t,t-2*nf1/db1,(2*a2/db2-t)*z2/z1)+2*a1/db1-t)*z1/(2*math.pi)
 ea2=(min(t,t-2*nf2/db2,(2*a1/db1-t)*z1/z2)+2*a2/db2-t)*z2/(2*math.pi)
 compare('roll-epsilon1',key,ea,ea1);compare('roll-epsilon2',key,ea,ea2)
 root_limited=dna1<dfa1-1e-7 or dna2<dfa2-1e-7
 pitch_inside=lo<=c1<=hi
 status=('root_limited_not_verified' if root_limited else 'pitch_outside_not_verified' if not pitch_inside else 'low_contact_not_verified' if ea<=1 else 'high_contact_not_verified' if ea>2 else 'verified_6_3')
 counts[status]+=1
 zr=math.sqrt((4-ea)/3) if abs(beta)<1e-8 else (math.sqrt((4-ea)/3*(1-eb)+eb/ea) if eb<1 else math.sqrt(1/ea))
 zh_ref=math.sqrt(2*math.cos(input_bb)*math.cos(input_awt)/(math.cos(input_at)**2*math.sin(input_awt)))
 ze_ref=math.sqrt(1/(math.pi*((1-data[94]**2)/data[93]+(1-data[110]**2)/data[109])))
 ft_ref=2000*data[161]/input_d1/data[67]
 h0_ref=zh_ref*ze_ref*zr/math.sqrt(math.cos(beta))*math.sqrt(ft_ref/(d1*b)*(z2/z1+1)/(z2/z1))
 for field,x,y in [('ZH',zh,zh_ref),('ZE',ze,ze_ref),('Zepsilon',zratio,zr),('Ft',ft,ft_ref),('sigmaH0',h0,h0_ref)]:compare(field,key,x,y)
 reference=None
 if status=='verified_6_3':
  rb,rd,m1,m2=from_radii(c1,c2,a1,a2,pitch,eb,beta,int(q));reference=[rb,rd]
  compare('public-ZB',key,zb,rb);compare('public-ZD',key,zd,rd)
  determinant=h0_ref*math.sqrt(ka*kg*kv*khb*kha)
  compare('sigmaH1',key,h1,rb*determinant);compare('sigmaH2',key,h2,rd*determinant)
 cases.append(dict(key=key,input=data,status=status,state=safe(v),reference_active_geometry=reference_geometry,reference_Z=reference,reference_sigmaH0=h0_ref,nonfinite_output_indices=nonfinite))
# Validate the new external-interval failure contract without invoking the
# entire strength pipeline on deliberately invalid geometry.
interval=lib.ActiveInterval;interval.argtypes=[ptr,ptr];interval.restype=None
invalid=[]
invalid_inputs=[
 [100,300,90,330,100,300,80],   # usable tip below base circle
 [100,300,110,310,120,320,80],  # form roots beyond usable tips: empty overlap
 [100,300,120,330,100,300,-1],  # negative line-of-action span
 [100,300,120,330,100,300,0],
 [100,300,float('nan'),330,100,300,80],
 [100,300,120,float('inf'),100,300,80],
 [0,300,120,330,100,300,80],
 [-100,300,120,330,100,300,80],
 [100,300,120,330,100,300,float('nan')]]
for p in invalid_inputs:
 out=(D*8)();interval((D*7)(*p),out)
 assert all(math.isnan(v) for v in out),('invalid interval not rejected',p,list(out))
 invalid.append(dict(input=safe(p),expected='all_eight_geometry_outputs_NaN'))
result=dict(product_sha256=hashlib.sha256(a.product.read_bytes()).hexdigest(),counts=dict(counts),errors=errors,controlled=controlled,characterized=characterized,invalid_interval=invalid,public_cases=cases)
a.output.write_text(json.dumps(result,indent=2,allow_nan=False),encoding='utf-8')
print('Counts:',dict(counts),'public inputs:',len(cases),'invalid interval:',len(invalid),'mismatches:',len(errors))
sys.exit(1 if errors else 0)
