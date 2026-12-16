"""Full shaft reactions checked against independent static equilibrium (N, mm)."""
import argparse,ctypes,json,math,os
from pathlib import Path
parser=argparse.ArgumentParser()
parser.add_argument('dll',type=Path)
parser.add_argument('--dependency-dir',action='append',default=[])
parser.add_argument('--output',type=Path,required=True)
args=parser.parse_args()
handles=[os.add_dll_directory(str(Path(p).resolve())) for p in [args.dll.parent,*args.dependency_dir]]
lib=ctypes.CDLL(str(args.dll.resolve()))
ptr=ctypes.POINTER(ctypes.c_double)
init=lib.CalInvGearStress2;init.argtypes=[ctypes.POINTER(ctypes.c_int),ptr,ptr];init.restype=None
call=lib.ShaftAudit;call.argtypes=[ctypes.c_double,ctypes.c_int,ctypes.c_int,ctypes.c_double,ptr];call.restype=ctypes.c_int
fixture=json.loads((Path(__file__).resolve().parent.parent/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
data=fixture['cases']['strict_standard']['input']
results=[]
for seed in [0,140]:
 for angle in [0,math.pi/4]:
  for old in [0,1]:
   for manual in [0,1]:
    stress=(ctypes.c_double*284)()
    init((ctypes.c_int*34)(*fixture['divide']),(ctypes.c_double*174)(*data),stress)
    out=(ctypes.c_double*500)();count=call(angle,old,manual,seed,out);v=list(out)[:count]
    nodes=[dict(z=v[j],force=v[j+1:j+7],displacement=v[j+7:j+13]) for j in range(12,12+13*int(v[11]),13)]
    balance=[sum(n['force'][j] for n in nodes)/1000 for j in range(6)]
    balance[3]-=sum(n['z']*n['force'][1] for n in nodes)/1000
    balance[4]+=sum(n['z']*n['force'][0] for n in nodes)/1000
    assert all(math.isfinite(x) for x in v)
    assert v[0]==5,('supplement position not retained',v[0])
    assert max(abs(x) for x in balance[:3])<1e-5
    assert max(abs(x) for x in balance[3:])<1e-3
    f=v[1:7];by_z={n['z']:n for n in nodes};left=[x/1000 for x in by_z[20]['force']];right=[x/1000 for x in by_z[120]['force']]
    expected_right=[-(50*f[0]+f[4])/100,(f[3]-50*f[1])/100]
    for j in range(2):
     assert abs(right[j]-expected_right[j])<1e-5
     assert abs(left[j]+f[j]+right[j])<1e-5
    for i,node in enumerate([by_z[20],by_z[120]]):
     fr=math.hypot(node['force'][0],node['force'][1])/1000
     assert abs(fr-v[7+2*i]/1000)<1e-5
     fa=abs(node['force'][2])/1000
     expected_p=fr if fa/fr<=.3 else .4*fr+1.7*fa
     assert abs(expected_p-v[-4+2*i])<1e-5
    results.append(dict(seed=seed,angle=angle,old_radial=old,manual=manual,gear_vector=f,nodes=nodes,balance=balance,bearing_P_L10=[v[-4:-2],v[-2:]]))
for c in results:
 other=next(x for x in results if x['seed']!=c['seed'] and x['angle']==c['angle'] and x['old_radial']==c['old_radial'] and x['manual']==c['manual'])
 assert c['nodes']==other['nodes']
 if c['manual']:
  other=next(x for x in results if x['seed']==c['seed'] and x['angle']==c['angle'] and x['old_radial']!=c['old_radial'] and x['manual'])
  assert c['nodes']==other['nodes']
args.output.write_text(json.dumps(results,indent=2,allow_nan=False),encoding='utf-8')
print('PASS: 16 full two-pass shaft cases, independent reactions and balance, bearing P, seed independence, manual override. L10 recorded only; known exponent defect remains.')
