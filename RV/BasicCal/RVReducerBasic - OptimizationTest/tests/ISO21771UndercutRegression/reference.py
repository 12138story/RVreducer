"""Generate independent high precision cutter/involute intersection references.

The product solves a scalar angle residual on the cutter envelope. This script
instead solves two Cartesian equations in roll angle and gear rotation: an
involute point lies on the cutter circle and its relative velocity is tangent.
Sharp corners use the two Cartesian point-trajectory equations instead.
Requires mpmath only for regeneration, not for the DLL regression runner.
"""
import itertools, json, math
from pathlib import Path
import mpmath as mp
mp.mp.dps=60

def reference(mn,z,an,ha,rho,x):
 m,z,a,h,c,xe=map(mp.mpf,map(str,(mn,z,an,ha,rho,x)))
 a*=mp.pi/180;r=m*z/2;b=r*mp.cos(a);h*=m;c*=m;shift=xe*m
 cy=shift-h+c;cx=(-h+c)*mp.tan(a)-c/mp.cos(a)
 vb=-r*mp.sin(a)**2;pb=(-vb/mp.tan(a)-(vb-shift)*mp.tan(a))/r
 phase=mp.pi/2-a+pb
 def involute(s):
  # Cartesian positive-branch involute; no root-form diameter formula.
  return b*(mp.cos(phase-s)-s*mp.sin(phase-s)),b*(mp.sin(phase-s)+s*mp.cos(phase-s))
 def equations(s,p):
  X,Y=involute(s);qx=X*mp.cos(p)+Y*mp.sin(p)-r*p;qy=-X*mp.sin(p)+Y*mp.cos(p)-r
  if c==0:return qx-cx,qy-cy
  return (qx-cx)**2+(qy-cy)**2-c*c,(qx-cx)*qy-(qy-cy)*(qx+r*p)
 signed=r*mp.sin(a)-(h-c*(1-mp.sin(a))-shift)/mp.sin(a)
 # Try several starting rotations; discard the negative involute join.
 candidates=[]
 for delta in ['.001','.005','.02','.05','.1','.2','.4']:
  t=-a-mp.mpf(delta);v=cy+c*mp.sin(t);u=cx+c*mp.cos(t);p=(v/mp.tan(t)-u)/r
  try:
   sol=mp.findroot(equations,(abs(signed)/(2*b),p),tol=mp.mpf('1e-48'),maxsteps=100)
   if sol[0]>0:
    candidates.append(sol);break
  except (ValueError,ZeroDivisionError):pass
 assert candidates,(mn,z,an,ha,rho,x,'no positive Cartesian intersection')
 s,p=candidates[0]
 X,Y=involute(s);qx=X*mp.cos(p)+Y*mp.sin(p)-r*p;qy=-X*mp.sin(p)+Y*mp.cos(p)-r
 if c:
  t=mp.atan2(qy-cy,qx-cx)
 else:
  t=mp.atan2(qy,qx+r*p) # envelope normal direction up to a quadrant
  t=-mp.atan2(-qy,qx+r*p)
 assert -mp.pi/2<t<-a,(mn,z,an,ha,rho,x,t)
 errors=equations(s,p)
 assert max(map(abs,errors))<mp.mpf('1e-40')
 diameter=2*mp.sqrt(X*X+Y*Y)
 return dict(diameter=str(diameter),xi=str(s),rotation=str(p),corner_angle=str(t),residuals=list(map(str,errors)),signed_roll=str(signed),old_diameter=str(2*mp.sqrt(b*b+signed*signed)))

if __name__=='__main__':
 rows=[]
 for mn,z,an,ha,rho,x in itertools.product([1,8],[6,10,16,20],[20,25],[1,1.25],[0,.2,.39],[-.3,0,.2]):
  a=math.radians(an);r=z*mn/2
  if r+x*mn-ha*mn<=0:continue
  if math.pi/4+(-ha+rho)*math.tan(a)-rho/math.cos(a)<0:continue
  signed=r*math.sin(a)-mn*(ha-rho*(1-math.sin(a))-x)/math.sin(a)
  if signed>=-1e-5:continue
  p=[mn,0,a,z,ha,rho,x,0,0,0,0,0,0,0]
  rows.append(dict(input=p,parameters=[mn,z,an,ha,rho,x],reference=reference(mn,z,an,ha,rho,x)))
 # Exact nominal rack inputs used by the public 17/103 contact audit.
 mn,z,an,ha,rho,x=8,17,20,1.4,.39,0
 rows.append(dict(input=[mn,0,math.radians(an),z,ha,rho,x,0,0,0,0,0,0,0],parameters=[mn,z,an,ha,rho,x],reference=reference(mn,z,an,ha,rho,x)))
 out=Path(__file__).with_name('references.json')
 out.write_text(json.dumps(dict(precision_digits=60,method='Cartesian cutter contact and stationarity; positive involute branch',cases=rows),indent=2),encoding='utf-8')
 print('Independent undercut references:',len(rows))
