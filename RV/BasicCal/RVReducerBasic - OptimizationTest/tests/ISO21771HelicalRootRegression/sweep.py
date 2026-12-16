"""Check the normal circular corner's swept surface, including helical sections."""
import argparse,json,math
from pathlib import Path
pa=argparse.ArgumentParser();pa.add_argument('--output',type=Path,required=True);a=pa.parse_args()
rows=json.loads(Path(__file__).with_name('references.json').read_text())['cases'];checks=[];errors=[]
for c in rows:
 if c['reference']['kind']!='undercut_cartesian_contact':continue
 m,z,an,beta,h,rho,x=c['parameters']
 if rho==0:continue
 n=math.radians(an);be=math.radians(beta);k=math.cos(be);at=math.atan(math.tan(n)/k);r=m*z/(2*k);rb=r*math.cos(at);h*=m;rho*=m;X=x*m
 cx=(-h+rho)*math.tan(n)-rho/math.cos(n);cy=X-h+rho
 vb=-r*math.sin(at)**2;phase=math.pi/2-at+(-vb/math.tan(at)-(vb-X)*math.tan(at))/r
 xi=float(c['reference']['xi']);p=float(c['reference']['rotation'])
 def d2(s,phi):
  ang=phase-s+math.atan(s);R=rb*math.hypot(1,s);px=R*math.cos(ang);py=R*math.sin(ang)
  qn=k*(px*math.cos(phi)+py*math.sin(phi)-r*phi);qy=-px*math.sin(phi)+py*math.cos(phi)-r
  return (qn-cx)**2+(qy-cy)**2-rho*rho
 def minimum(s):
  lo,hi=p-.05,p+.05;g=(math.sqrt(5)-1)/2
  for _ in range(100):
   left=hi-g*(hi-lo);right=lo+g*(hi-lo)
   if d2(s,left)<d2(s,right):hi=right
   else:lo=left
  return d2(s,(lo+hi)/2)
 ds=min(xi*.01,1e-4);lower=minimum(xi-ds);upper=minimum(xi+ds);step=1e-5
 curvature=(d2(xi,p+step)+d2(xi,p-step)-2*d2(xi,p))/step**2
 row=dict(parameters=c['parameters'],lower=lower,upper=upper,curvature=curvature);checks.append(row)
 if not(lower<0 and upper>0 and curvature>0):errors.append(row)
a.output.write_text(json.dumps(dict(cases=checks,errors=errors),indent=2),encoding='utf-8')
assert not errors,errors[:3]
print('Normal cutter swept boundary:',len(checks),'differences:',len(errors))
