"""Normal circular rack cutter: independent high-precision Cartesian contacts.
The product's scalar angular envelope residual is not used here. Envelope
radius is used only for an initial guess; two contact equations determine
and verify the final positive-involute solution in normal cutter coordinates.
"""
import itertools,json,math
from pathlib import Path
import mpmath as mp
mp.mp.dps=90

def reference(mn,z,an,beta,ha,rho,x):
 m,z,n,be,h,c,xe=map(mp.mpf,map(str,(mn,z,an,beta,ha,rho,x)))
 n*=mp.pi/180;be*=mp.pi/180;k=mp.cos(be);a=mp.atan(mp.tan(n)/k)
 r=m*z/(2*k);b=r*mp.cos(a);h*=m;c*=m;shift=xe*m
 cy=shift-h+c;cx=(-h+c)*mp.tan(n)-c/mp.cos(n)
 vb=-r*mp.sin(a)**2;pb=(-vb/mp.tan(a)-(vb-shift)*mp.tan(a))/r;phase=mp.pi/2-a+pb
 signed=r*mp.sin(a)-(h-c*(1-mp.sin(n))-shift)/mp.sin(a)
 def envelope(t):
  v=cy+c*mp.sin(t);u=(cx+c*mp.cos(t))/k;w=k*v/mp.tan(t);p=(w-u)/r
  return mp.sqrt(w*w+(r+v)**2),p
 def involute(s):return b*(mp.cos(phase-s)-s*mp.sin(phase-s)),b*(mp.sin(phase-s)+s*mp.cos(phase-s))
 if signed>=0:
  rad,p=envelope(-n)
  return dict(diameter=str(2*rad),signed_roll=str(signed),kind='no_undercut_normal_join')
 def equations(s,p):
  X,Y=involute(s);qt=X*mp.cos(p)+Y*mp.sin(p)-r*p;qy=-X*mp.sin(p)+Y*mp.cos(p)-r;qn=k*qt
  if c==0:return qn-cx,qy-cy
  return (qn-cx)**2+(qy-cy)**2-c*c,(qn-cx)*k*qy-(qy-cy)*(qt+r*p)
 q0=abs(signed)/b;guess_radius=b*mp.sqrt(1+(q0/2)**2);lo=-mp.pi/2;hi=-n
 for _ in range(250):
  mid=(lo+hi)/2
  if envelope(mid)[0]<guess_radius:lo=mid
  else:hi=mid
 t=(lo+hi)/2;p=envelope(t)[1]
 s,p=mp.findroot(equations,(q0/2,p),tol=mp.mpf('1e-70'),maxsteps=150)
 assert s>0,(mn,z,an,beta,ha,rho,x,s)
 X,Y=involute(s);qt=X*mp.cos(p)+Y*mp.sin(p)-r*p;qy=-X*mp.sin(p)+Y*mp.cos(p)-r;qn=k*qt
 t=mp.atan2(qy-cy,qn-cx) if c else -mp.atan2(-k*qy,qt+r*p)
 assert -mp.pi/2<t<-n,(mn,z,an,beta,ha,rho,x,t)
 residuals=equations(s,p);assert max(map(abs,residuals))<mp.mpf('1e-60')
 return dict(diameter=str(2*mp.sqrt(X*X+Y*Y)),signed_roll=str(signed),xi=str(s),rotation=str(p),corner_angle=str(t),residuals=list(map(str,residuals)),kind='undercut_cartesian_contact')

if __name__=='__main__':
 rows=[]
 for mn,z,an,beta,ha,rho,x in itertools.product([1,8],[10,17,40],[20],[0,15.8,30],[1.25],[0,.39],[-.2,.2]):
  n=math.radians(an)
  if math.pi/4+(-ha+rho)*math.tan(n)-rho/math.cos(n)<0:continue
  params=[mn,z,an,beta,ha,rho,x]
  rows.append(dict(parameters=params,input=[mn,math.radians(beta),n,z,ha,rho,x,0,0,0,0,0,0,0],reference=reference(*params)))
 # Additional pressure-angle branches for undercut and the no-undercut join.
 for params in [[1,10,25,15.8,1,.39,-.4],[8,10,25,30,1,.39,-.6],[1,40,25,30,1,.39,.2]]:
  m,z,an,beta,ha,rho,x=params
  rows.append(dict(parameters=params,input=[m,math.radians(beta),math.radians(an),z,ha,rho,x,0,0,0,0,0,0,0],reference=reference(*params)))
 # Exact nominal root inputs of the public contact and ISO example-1 audits.
 fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text())
 for beta in [0,5,15.8]:
  params=[8,17,20,beta,1.4,.39,0]
  rows.append(dict(parameters=params,input=[8,math.radians(beta),math.radians(20),17,1.4,.39,0,0,0,0,0,0,0,0],reference=reference(*params)))
 near=[]
 for z,beta,delta in itertools.product([10,16,20],[0,15.8,30],['-.001','-.0001','-.00001','-.000001','-.00000001']):
  n=mp.pi/9;be=mp.mpf(str(beta))*mp.pi/180;k=mp.cos(be);a=mp.atan(mp.tan(n)/k)
  crit=mp.mpf('1.25')-mp.mpf('.39')*(1-mp.sin(n))-z*mp.sin(a)**2/(2*k)
  # Reference the actual binary64 input, rather than an unavailable exact decimal.
  x=float(crit+mp.mpf(delta));params=[1,z,20,beta,1.25,.39,x]
  near.append(dict(parameters=params,delta=delta,input=[1,math.radians(beta),math.pi/9,z,1.25,.39,x,0,0,0,0,0,0,0],reference=reference(*params)))
 result=dict(precision_digits=90,normal_section='circular corner; transverse ellipse rho/cos(beta),rho',cases=rows,near_limit=near)
 Path(__file__).with_name('references.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
 print('Normal cutter references:',len(rows),'near limit:',len(near))

 # Manufacturing endpoint cases use separate tolerance bounds for thickness
 # and tip diameter. These are rectangular geometric bounds, not a certified
 # correlation of a particular finishing process.
 corner_cases=[]
 fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text())
 for z,beta,x in [(10,15.8,0),(17,15.8,.1),(40,30,.2),(17,0,0)]:
  data=fixture['cases']['strict_standard']['input'].copy();m=data[62];an=data[63];be=math.radians(beta);at=math.atan(math.tan(an)/math.cos(be));data[64]=be;data[0]=z;data[31]=80;data[4]=x;data[35]=.2
  target=math.tan(at)-at+2*math.tan(an)*(x+.2)/(z+80);lo,hi=0,1.3
  for _ in range(100):
   mid=(lo+hi)/2
   if math.tan(mid)-mid<target:lo=mid
   else:hi=mid
  data[65]=m*(z+80)/math.cos(be)*math.cos(at)/(2*math.cos((lo+hi)/2))
  refs=[]
  for j in range(2):
   off=j*31;data[off+23]=1.25;data[off+24]=.39;data[off+19]=data[off+20]=0
   data[off+15]=2*m*math.tan(an)*(-.05);data[off+16]=2*m*math.tan(an)*(-.3)
   data[off+17]=.02*m;data[off+18]=-.03*m
   for lower in [False,True]:
    xe=data[off+4]+data[off+(16 if lower else 15)]/(2*m*math.tan(an))
    params=[m,data[off],math.degrees(an),beta,1.25,.39,xe]
    refs.append(dict(gear=j,lower=lower,shift=xe,reference=reference(*params)))
  corner_cases.append(dict(input=data,root_references=refs))
 Path(__file__).with_name('corner-references.json').write_text(json.dumps(dict(cases=corner_cases),indent=2),encoding='utf-8')
 print('Manufacturing input fixtures:',len(corner_cases))
