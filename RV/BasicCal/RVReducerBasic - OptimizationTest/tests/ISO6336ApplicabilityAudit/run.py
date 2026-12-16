"""Read-only contact applicability/provenance audit from observed public DLL cases.

Risk markers are not declarations of physical undercut or ISO non-compliance.
No source input, production algorithm or original app binary is modified.
"""
import argparse,hashlib,json,math,subprocess,collections
from pathlib import Path
pa=argparse.ArgumentParser();pa.add_argument('--contact-results',type=Path,required=True);pa.add_argument('--product',type=Path,required=True);pa.add_argument('--output',type=Path,required=True);a=pa.parse_args()
r=json.loads(a.contact_results.read_text(encoding='utf-8'))
actual_hash=hashlib.sha256(a.product.read_bytes()).hexdigest()
assert actual_hash==r['product_sha256'],'Evidence belongs to a different DLL'
assert not r['errors'],'Contact audit contains unresolved formula differences'
root=Path(__file__).resolve().parents[2]
head=subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip()
tracked=subprocess.check_output(['git','diff','--name-only','HEAD','--','RVReducerBasic','RVReducerDesignApp'],cwd=root,text=True).splitlines()
root_references=json.loads((root/'tests/ISO21771UndercutRegression/references.json').read_text(encoding='utf-8'))['cases']
helical_references=json.loads((root/'tests/ISO21771HelicalRootRegression/references.json').read_text(encoding='utf-8'))['cases']
counts=collections.Counter();rows=[];differences=[]
for c in r['public_cases']:
 counts['all_public_cases']+=1
 d=c['input'];s=c['state'];risks=[];gears=[]
 if c['status']=='invalid_geometry' or any(s[i] is None for i in [4,5,11,12,13,14,15,16,17,18,19,20,21]):
  rows.append(dict(key=c['key'],contact_status=c['status'],risks=['nonfinite_geometry'],gears=[]));counts['nonfinite_geometry']+=1;continue
 for j in range(2):
  off=31*j;z=d[off];mn=d[62];beta=d[64];an=d[63];at=math.atan(math.tan(an)/math.cos(beta));diameter=mn*z/math.cos(beta);base=diameter*math.cos(at)
  cutter=int(d[off+22]);angle=int(d[off+10]);xnom=d[off+4];rho=d[off+24];ha=d[off+23]
  xes=xnom+d[off+15]/(2*mn*math.tan(an));xei=xnom+d[off+16]/(2*mn*math.tan(an))
  rec=dict(gear=j+1,cutter=cutter,angle_mode=angle,nominal_shift=xnom,generating_shift_upper=xes,generating_shift_lower=xei)
  if cutter==0 and angle==0 and z>0:
   def signed_roll(x):return diameter*math.sin(at)/2-(ha*mn-x*mn-rho*mn*(1-math.sin(an)))/math.sin(at)
   rolls=[signed_roll(x) for x in [xnom,xes,xei]]
   # Recognize legacy normal-angle and current standard-transcription
   # expressions separately. Neither algebraic identity proves an actual
   # undercut envelope; those cases require the independent root reference.
   standard_roll=diameter*math.sin(at)/2-(ha*mn-xnom*mn-rho*mn*(1-math.sin(at)))/math.sin(at)
   standard_form=2*math.hypot(base/2,standard_roll)
   reference_form=2*math.hypot(base/2,rolls[0]);observed_form=s[15+j]
   matches_standard=math.isclose(standard_form,observed_form,rel_tol=1e-9,abs_tol=1e-8)
   matches_legacy=math.isclose(reference_form,observed_form,rel_tol=1e-9,abs_tol=1e-8)
   expected_undercut=None
   if beta==0 and rolls[0]<0:
    parameters=[mn,z,math.degrees(an),ha,rho,xnom]
    for reference in root_references:
     if all(math.isclose(u,v,rel_tol=1e-11,abs_tol=1e-11) for u,v in zip(parameters,reference['parameters'])):
      expected_undercut=float(reference['reference']['diameter']);break
   if rolls[0]<0:
    parameters=[mn,z,math.degrees(an),math.degrees(beta),ha,rho,xnom]
    for reference in helical_references:
     if all(math.isclose(u,v,rel_tol=1e-11,abs_tol=1e-11) for u,v in zip(parameters,reference['parameters'])):
      expected_undercut=float(reference['reference']['diameter']);break
   matches_undercut=expected_undercut is not None and math.isclose(expected_undercut,observed_form,rel_tol=1e-9,abs_tol=1e-8)
   if not matches_standard and not matches_legacy and not matches_undercut:
    differences.append(dict(key=c['key'],gear=j+1,field='nominal_rack_form_diameter',actual=observed_form,reference=reference_form,undercut_reference=expected_undercut))
   if matches_standard and not matches_legacy and not matches_undercut:
    def current_roll(x):return diameter*math.sin(at)/2-(ha*mn-x*mn-rho*mn*(1-math.sin(at)))/math.sin(at)
    rolls=[current_roll(x) for x in [xnom,xes,xei]]
   rec.update(observed_angle_convention=('independently_checked_normal_rack_undercut' if matches_undercut else ('normal_rack_or_spur_equivalent' if matches_legacy else 'transverse_circle_model')),signed_roll_nominal=rolls[0],signed_roll_upper=rolls[1],signed_roll_lower=rolls[2],reference_nominal_form_diameter=(expected_undercut if matches_undercut else reference_form),observed_nominal_form_diameter=observed_form,
              standard128_nominal_form_diameter=standard_form,standard128_signed_roll=standard_roll,
              standard128_angle_difference=abs(standard_form-reference_form),nominal_negative_roll=rolls[0]<-1e-8,generating_negative_roll=any(x< -1e-8 for x in rolls[1:]))
   if not matches_legacy and not matches_undercut:risks.append('rack_form_normal_vs_transverse_angle_review')
   if rolls[0]<-1e-8:
    risks.append('undercut_contact_strength_review' if matches_undercut else 'negative_nominal_rack_roll')
   if any(x< -1e-8 for x in rolls[1:]) and not(matches_undercut and xnom==xes==xei):risks.append('negative_generating_rack_roll')
   if abs(xes-xnom)>1e-12 or abs(xei-xnom)>1e-12:risks.append('manufacturing_limits_not_evaluated_in_nominal_case')
  else:risks.append('tool_envelope_not_audited')
  gears.append(rec)
 root_limited=(s[17]<s[13]-1e-7 or s[18]<s[14]-1e-7)
 if root_limited:risks.append('active_tip_shortened_by_root_or_base')
 rb1=s[11]/2;rb2=s[12]/2;span=s[7]*math.sin(s[5]);c1=rb1*math.tan(s[5])
 lo=math.sqrt(max(0,(s[19]/2)**2-rb1**2));hi=math.sqrt(max(0,(s[17]/2)**2-rb1**2))
 pitch_inside=lo-1e-8<=c1<=hi+1e-8
 if not pitch_inside:risks.append('pitch_point_outside_active_interval')
 if s[21]<=1:risks.append('epsilon_alpha_le_1')
 if s[21]>2:risks.append('epsilon_alpha_gt_2')
 conditional=c['status']=='verified_6_3'
 risk_markers=sorted(set(risks))
 # This is a conservative evidence gap classification, not a replacement
 # contact-stress algorithm and not a rule that every marked case is invalid.
 eligibility='formula_verified_envelope_review_required' if conditional and any(x in risk_markers for x in ['negative_nominal_rack_roll','negative_generating_rack_roll','manufacturing_limits_not_evaluated_in_nominal_case','rack_form_normal_vs_transverse_angle_review','undercut_contact_strength_review']) else ('formula_verified_with_observed_envelope' if conditional else 'contact_factor_not_verified')
 counts[eligibility]+=1
 for marker in risk_markers:counts[marker]+=1
 rows.append(dict(key=c['key'],original_contact_class=c['status'],evidence_class=eligibility,risks=risk_markers,active_tip_shortened=root_limited,pitch_point_inside=pitch_inside,epsilon_alpha=s[21],ZB=s[24],ZD=s[25],sigmaH1=s[37],sigmaH2=s[38],gears=gears))
result=dict(source_head=head,tracked_product_changes=tracked,product_path=str(a.product.resolve()),product_sha256=actual_hash,
 input_evidence=dict(path=str(a.contact_results.resolve()),sha256=hashlib.sha256(a.contact_results.read_bytes()).hexdigest()),
 provenance='Observed DLL matches this input evidence; identical source build provenance is not asserted.',counts=dict(counts),formula_differences=differences,cases=rows)
a.output.write_text(json.dumps(result,ensure_ascii=False,indent=2,allow_nan=False),encoding='utf-8')
assert not differences,differences[:2]
print('PASS: normal/transverse rack identities or independent normal-root references recognized (not full contact compliance); evidence DLL hash; counts:',dict(counts))
