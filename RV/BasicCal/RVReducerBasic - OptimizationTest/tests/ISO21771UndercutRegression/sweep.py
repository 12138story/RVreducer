"""Check that rounded-corner intersections bound actual swept material removal."""
import json,math
from pathlib import Path
import argparse
pa=argparse.ArgumentParser();pa.add_argument('--output',type=Path,required=True);args=pa.parse_args()
rows=json.loads(Path(__file__).with_name('references.json').read_text())['cases'];bad=[];mins=[]
for c in rows:
 m,z,an,h,rho,x=c['parameters']
 if rho==0:continue
 a=math.radians(an);r=m*z/2;rb=r*math.cos(a);h*=m;rho*=m;X=x*m
 cx=(-h+rho)*math.tan(a)-rho/math.cos(a);cy=X-h+rho
 vb=-r*math.sin(a)**2;phase=math.pi/2-a+(-vb/math.tan(a)-(vb-X)*math.tan(a))/r
 s=float(c['reference']['xi']);p=float(c['reference']['rotation'])
 def d2(s,p):
  ang=phase-s+math.atan(s);R=rb*math.hypot(1,s);px=R*math.cos(ang);py=R*math.sin(ang)
  qx=px*math.cos(p)+py*math.sin(p)-r*p;qy=-px*math.sin(p)+py*math.cos(p)-r
  return (qx-cx)**2+(qy-cy)**2-rho*rho
 step=1e-5
 curvature=(d2(s,p+step)+d2(s,p-step)-2*d2(s,p))/step**2
 # At the lower and upper neighbouring involute points use a local golden
 # minimization of actual rack-coordinate circle distance (no envelope formula).
 def minimum(q):
  lo,hi=p-.05,p+.05;gold=(math.sqrt(5)-1)/2
  for i in range(100):
   t1=hi-gold*(hi-lo);t2=lo+gold*(hi-lo)
   if d2(q,t1)<d2(q,t2):hi=t2
   else:lo=t1
  return d2(q,(lo+hi)/2)
 ds=min(s*.01,1e-4)
 lower=minimum(s-ds);upper=minimum(s+ds)
 if not(curvature>0 and lower<0 and upper>0):bad.append([c['parameters'],curvature,lower,upper])
 mins.append(dict(parameters=c['parameters'],second_derivative=curvature,lower_distance_squared_minus_corner_squared=lower,upper_distance_squared_minus_corner_squared=upper))
args.output.write_text(json.dumps(dict(cases=mins,errors=bad),indent=2))
print('Swept-circle removal boundary:',len(mins),'differences:',len(bad),bad[:3])

assert not bad,bad[:3]
