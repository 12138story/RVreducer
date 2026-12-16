"""Main-review curvature cross-check of the delegate's nominal references.
No production calculation, actual cutter/root validity, or complete strength pass.
"""
import argparse,json,math
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--reference',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
d=json.loads(a.reference.read_text(encoding='utf-8'));rows=[];errors=[]
for c in d['cases']:
 x=c['input'];alpha=math.radians(x['alpha_n_deg']);m=x['mn_mm'];z1=x['z1'];n2=-x['z2']
 rb1=m*z1*math.cos(alpha)/2;rb2=m*n2*math.cos(alpha)/2
 span=m*(n2-z1)*math.sin(alpha)/2;step=math.pi*m*math.cos(alpha)
 at_tip=math.sqrt((m*(z1/2+x['h_a_star']))**2-rb1**2)
 at_B=at_tip-step;at_C=rb1*math.tan(alpha)
 relative_C=1/at_C-1/(at_C+span);relative_B=1/at_B-1/(at_B+span)
 factor=math.sqrt(relative_B/relative_C)
 expected=c['curvature_ratio_M']['M1_radius_ratio'];err=abs(factor-expected)
 if not math.isclose(factor,expected,rel_tol=1e-12,abs_tol=1e-12):errors.append(c['id'])
 rows.append(dict(id=c['id'],M1_main_relative_curvature=factor,M1_delegate=expected,absolute_difference=err,constant1_conditional_stress_shortfall=1-1/factor,scope='nominal involute assumption only; actual roots unproven'))
a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_text(json.dumps(dict(rows=rows,errors=errors,scope='Independent arithmetic/source review, NOT full product acceptance'),indent=2),encoding='utf-8')
print('main reference cross-check',len(rows),'errors',len(errors));assert not errors
