"""Q03 named registry slots + 231-output preservation and state fix regression.
All currently named slots in the two gear descriptors checked against direct
native assignments; this is source mapping evidence, not all-formula proof.
"""
import argparse,json,math,ctypes,os,re
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--baseline',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,*a.dependency_dir]];D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D);libs=[ctypes.CDLL(str(x.resolve())) for x in [a.dll,a.baseline]]
for lib in libs:
 lib.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];lib.CalInvGearStress2.restype=None;lib.CalGeometry.argtypes=[P,P];lib.CalGeometry.restype=None
root=Path(__file__).resolve().parents[2];registry=json.loads((root/'RvCalc/interface-registry.json').read_text(encoding='utf-8'));desc={x['name']:x for x in registry['interfaces']}
# Source member expectations for every registry-named field.
stress={0:'sigma_H0',1:'sigma_H',2:'sigma_HP',3:'sigma_F0',4:'sigma_F',5:'sigma_FP',6:'.i',7:'.u',8:'->mt',9:'->m_x',10:'alpha_t * transferRadToDegree',11:'alpha_wt * transferRadToDegree',12:'beta_b * transferRadToDegree',13:'.a_w',14:'.sigmax',18:'->h_aP',19:'->h_fx',21:'->d;',22:'->db',23:'mSingleData.d_a',32:'mSingleData.d_Ff',46:'->h;',49:'->p_bt',62:'.epsilon_alpha',63:'.epsilon_beta',64:'.epsilon_gamma',92:'->Wk'}
geo={0:'.alpha_wt',1:'.i',2:'.u',3:'.alpha_t',4:'.a_w',5:'.h_w',9:'.epsilon_alpha',10:'.epsilon_beta',12:'.epsilon_gamma',13:'.l_max',39:'gear.d;',44:'gear.db',135:'gear.d;',140:'gear.db'}
source=(root/'RVReducerBasic/InterfaceForCSharp.cpp').read_text(encoding='utf-8');ss=source[source.index('void CalInvGearStress2('):source.index('// void CalInvGearStress2(InvGearObjInC')];gs=source[source.index('void CalGeometry('):source.index('void ConvertInputDataToRVSetTotalObj')]
checked=[]
for name,mapping,part in [('CalInvGearStress2',stress,ss),('CalGeometry',geo,gs)]:
 for output in desc[name]['outputs']:
  slot=int(re.search(r'\[(\d+)\]',output['slot'])[1]);member=mapping[slot]
  if name=='CalInvGearStress2':line=next(x for x in part.splitlines() if re.search(r'OutData\[i \* tmpColumnCount \+ '+str(slot)+r'\]',x))
  elif slot<39:line=next(x for x in part.splitlines() if re.search(r'OutData\['+str(slot)+r'\]',x))
  else:
   offset=(slot-39)%96;needle='OutData[i * mGearIndex + tempIndex'+(' + '+str(offset) if offset else '')+']';line=next(x for x in part.splitlines() if needle in x)
  assert member in line,(name,slot,member,line)
  checked.append(dict(interface=name,slot=slot,name=output['name'],unit=output.get('unit',''),source=line.strip()))
f=json.loads((root/'tests/ISO6336Regression/example1.json').read_text(encoding='utf-8'));cases=[]
for name,c in f['cases'].items():
 for a1,a2 in [(0,0),(.02,-.01),(-.03,-.06)]:
  data=c['input'].copy();data[15]=data[46]=a1;data[16]=data[47]=a2;outs=[]
  for lib in libs:
   v=data[:71];v[63]=math.degrees(v[63]);v[64]=math.degrees(v[64]);src=(D*71)(*v);out=(D*231)();lib.CalGeometry(src,out);assert list(src)==v and all(math.isfinite(x) for x in out);outs.append(list(out))
  assert outs[0]==outs[1],name+': exported geometry values changed'
  cases.append(dict(name=name,tolerance=[a1,a2],outputs_equal=True,finite=True,output=outs[0]))
r=dict(named_fields_checked=len(checked),geometry_inputs=len(cases),all_231_outputs_unchanged=True,errors=[],mapping=checked,cases=cases);a.output.write_text(json.dumps(r,indent=2,ensure_ascii=False),encoding='utf-8');print('Q03 named fields',len(checked),'geometry inputs',len(cases),'all 231 unchanged')
