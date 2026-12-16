"""Existing ordinary geometry and public ZJ nonfinite diagnostics, no new model.
Compile geometry_paths.cpp alongside prepare.py's ordinary observation project.
"""
import argparse,ctypes,itertools,json,math,os
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--product',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(x).resolve())) for x in [a.dll.parent,a.product.parent,*a.dependency_dir]]
D=ctypes.c_double;I=ctypes.c_int;P=ctypes.POINTER(D)
lib=ctypes.CDLL(str(a.dll.resolve()));product=ctypes.CDLL(str(a.product.resolve()))
for dll in [lib,product]:dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),P,P];dll.CalInvGearStress2.restype=None
lib.ExistingLegacyGeometry.argtypes=[P,P];lib.ExistingLegacyGeometry.restype=None
lib.ExistingGeometryTrace.argtypes=[P];lib.ExistingGeometryTrace.restype=None
lib.GetInvGearGeometryStatus.argtypes=[ctypes.POINTER(I)];lib.GetInvGearGeometryStatus.restype=None
f=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
errors=[];legacy=[];rows=[]
fields=['d1','d2','db1','db2','da1','da2','df1','df2','alpha_wt','g_alpha','epsilon_alpha','epsilon_beta','d_Ff1','d_Ff2','d_Nf1','d_Nf2','d_Na1','d_Na2']
for z1,z2,mn,beta in itertools.product([30,40],[60,80],[2,4],[0,math.pi/12]):
 aw=mn*(z1+z2)/(2*math.cos(beta));alpha=math.pi/9;width=20
 inp=[z1,z2,mn,alpha,beta,aw,width,0,0];out=(D*18)();lib.ExistingLegacyGeometry((D*9)(*inp),out);v=list(out)
 # Independent nominal circular geometry. Contact endpoints are conditional on
 # no root limitation; explicitly check that assumption before comparing length.
 d=[z*mn/math.cos(beta) for z in [z1,z2]];at=math.atan(math.tan(alpha)/math.cos(beta));db=[q*math.cos(at) for q in d];da=[q+2*mn for q in d];df=[q-2.5*mn for q in d]
 span=aw*math.sin(at);tips=[math.sqrt((q/2)**2-(b/2)**2) for q,b in zip(da,db)]
 length=sum(tips)-span
 ref=[*d,*db,*da,*df,at,length,length/(math.pi*mn/math.cos(beta)*math.cos(at)),width*math.sin(beta)/(math.pi*mn)]
 # Root rolls must not restrict either nominal involute contact endpoint.
 rootroll=[math.sqrt(max(0,(v[12+j]/2)**2-(db[j]/2)**2)) for j in [0,1]]
 unrestricted=all(span-tips[1-j]>=rootroll[j] for j in [0,1])
 check=list(range(9))+([9,10,11] if unrestricted else [11])
 failed=[fields[k] for k in check if not math.isfinite(v[k]) or not math.isclose(v[k],ref[k],rel_tol=1e-11,abs_tol=1e-10)]
 if failed:errors.append(dict(kind='legacy',parameters=inp,failed=failed))
 legacy.append(dict(parameters=inp,actual=v,reference=ref,checked=[fields[k] for k in check],unrestricted=unrestricted))
def call(dll,data):
 src=(D*174)(*data);out=(D*284)();dll.CalInvGearStress2((I*34)(*f['divide']),src,out);assert list(src)==data;return list(out)
def safe(v):
 if isinstance(v,float) and not math.isfinite(v):return 'NaN' if math.isnan(v) else ('+Infinity' if v>0 else '-Infinity')
 if isinstance(v,list):return [safe(x) for x in v]
 if isinstance(v,dict):return {k:safe(x) for k,x in v.items()}
 return v
pairnames=['epsilon_alpha','epsilon_beta','epsilon_gamma','Kv','KHbeta','KFbeta','KHalpha','KFalpha','ZR','rho_red','sigmaH0','rho_y1','rho_y2']
gearnames=['zn','mn','G','H','theta','dn','dbn','dan','den','alpha_en','gamma_e','alpha_Fen','sFn','rhoF','hFe','qs','YF','YS','Ybeta','YB','YDT','sigmaF0','sigmaF','sigmaFP','SF','dy','db','mx','pz']
cases=[(name,c['input']) for name,c in f['cases'].items()]
for z2,beta,point in itertools.product([-60,-80,-100],[0,math.pi/12],['original','reference_circle']):
 data=f['cases']['baseline']['input'].copy();data[0]=20;data[31]=z2;data[62]=4;data[63]=math.pi/9;data[64]=beta;data[65]=4*(abs(z2)-20)/(2*math.cos(beta));data[161]=80;data[162]=60
 for off,z in [(0,20),(31,z2)]:
  data[off+2]=40;data[off+3]=1;data[off+4]=0;data[off+5]=.25;data[off+13]=0
  for k in [7,8,9,12,14,15,16,17,18,19,20]:data[off+k]=0
  if point=='reference_circle':data[off+21]=abs(z)*4/math.cos(beta)
 cases.append((f'internal_{z2}_{beta}_{point}',data))
for name,data in cases:
 values=call(lib,data);v=(D*71)();lib.ExistingGeometryTrace(v);status=(I*2)();lib.GetInvGearGeometryStatus(status);actualproduct=call(product,data)
 finite=[k for k,(x,y) in enumerate(zip(values,actualproduct)) if math.isfinite(x) and math.isfinite(y)]
 mismatches=[k for k in finite if not math.isclose(values[k],actualproduct[k],rel_tol=1e-12,abs_tol=1e-12)]
 masksame=[math.isfinite(x) for x in values]==[math.isfinite(x) for x in actualproduct]
 if mismatches or not masksame:errors.append(dict(kind='correspondence',name=name,mismatches=mismatches,finite_masks_same=masksame))
 if not name.startswith('internal') and len(finite)!=284:errors.append(dict(kind='external_nonfinite',name=name))
 state=dict(zip(pairnames,list(v)[:13]));gears=[dict(zip(gearnames,list(v)[13+j*29:13+(j+1)*29])) for j in [0,1]]
 rows.append(dict(name=name,input=data,public=values,nonfinite_indices=[k for k,x in enumerate(values) if not math.isfinite(x)],finite_correspondence_count=len(finite),finite_masks_same=masksame,geometry_status=list(status),pair=state,gears=gears,scope='diagnostic; internal full strength NOT accepted' if name.startswith('internal') else 'external correspondence only'))
result=dict(legacy_cases=len(legacy),legacy=legacy,diagnostic_cases=len(rows),rows=rows,errors=errors)
a.output.write_text(json.dumps(safe(result),ensure_ascii=False,indent=2,allow_nan=False),encoding='utf-8')
print('Legacy:',len(legacy),'unrestricted:',sum(x['unrestricted'] for x in legacy),'diagnostics:',len(rows),'errors:',len(errors))
for row in rows:
 if row['name'].startswith('internal'):print(row['name'],'nonfinite=',row['nonfinite_indices'],'qs=',[g['qs'] for g in row['gears']],'YF=',[g['YF'] for g in row['gears']],'status=',row['geometry_status'])
if errors:raise SystemExit(1)
