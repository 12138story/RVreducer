"""Independent raw-input manufacturing corners, invalid statuses and isolation."""
import argparse,ctypes,json,math,os,sys
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('dll',type=Path);p.add_argument('--output',type=Path,required=True);p.add_argument('--product',type=Path);p.add_argument('--dependency-dir',action='append',default=[]);a=p.parse_args()
h=[os.add_dll_directory(str(Path(q).resolve())) for q in [a.dll.parent,*a.dependency_dir]]
D=ctypes.c_double;I=ctypes.c_int;lib=ctypes.CDLL(str(a.dll.resolve()));product=ctypes.CDLL(str(a.product.resolve())) if a.product else None
fixture=json.loads((Path(__file__).parents[1]/'ISO6336Regression/example1.json').read_text());division=(I*34)(*fixture['divide'])
for dll in [lib,*([product] if product else [])]:
 dll.CalInvGearStress2.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D)];dll.CalInvGearStress2.restype=None
 dll.CalInvGearManufacturingCorners.argtypes=[ctypes.POINTER(I),ctypes.POINTER(D),ctypes.POINTER(D),ctypes.POINTER(I)];dll.CalInvGearManufacturingCorners.restype=None
snap=lib.RootPairSnapshot;snap.argtypes=[ctypes.POINTER(D)];snap.restype=None
rows=[];errors=[]
for c in json.loads(Path(__file__).with_name('corner-references.json').read_text())['cases']:
 data=c['input'];inp=(D*174)(*data);nominal=(D*284)();lib.CalInvGearStress2(division,inp,nominal);before=(D*10)();snap(before)
 out=(D*(16*14))();status=(I*16)();lib.CalInvGearManufacturingCorners(division,inp,out,status);after=(D*10)();snap(after)
 assert all(u==v or (math.isnan(u) and math.isnan(v)) for u,v in zip(before,after)),'Nominal global geometry mutated'
 assert list(inp)==data,'Caller input mutated'
 if product:
  other=(D*(16*14))();flags=(I*16)();product.CalInvGearManufacturingCorners(division,inp,other,flags)
  assert list(out)==list(other) and list(status)==list(flags),'Product/probe corner mismatch'
 m=data[62];an=data[63];be=data[64];at=math.atan(math.tan(an)/math.cos(be));aw=data[65]
 db=[m*data[j*31]/math.cos(be)*math.cos(at) for j in range(2)];awt=math.acos(sum(db)/(2*aw));span=aw*math.sin(awt);pitch=math.pi*m/math.cos(be)*math.cos(at)
 for row in range(16):
  shifts=[];tops=[];roots=[]
  for j in range(2):
   lower=bool(row&(1<<(2*j)));lowtip=bool(row&(1<<(2*j+1)));off=j*31
   ref=next(q for q in c['root_references'] if q['gear']==j and q['lower']==lower)
   shifts.append(ref['shift']);roots.append(float(ref['reference']['diameter']))
   tops.append(m*data[off]/math.cos(be)+2*(data[off+4]*m+data[off+3]*m+data[off+14])+(data[off+18] if lowtip else data[off+17])-2*data[off+12])
  rootroll=[math.sqrt(max(0,(q-b)*(q+b)))/2 for q,b in zip(roots,db)];tiproll=[math.sqrt((q-b)*(q+b))/2 for q,b in zip(tops,db)]
  lo=max(rootroll[0],0,span-tiproll[1]);hi=min(tiproll[0],span,span-rootroll[1]);assert hi>lo
  reference=[*shifts,*tops,*roots,2*math.hypot(db[0]/2,lo),2*math.hypot(db[1]/2,span-hi),2*math.hypot(db[0]/2,hi),2*math.hypot(db[1]/2,span-lo),hi-lo,(hi-lo)/pitch,awt,aw]
  observed=list(out[row*14:(row+1)*14]);bad=[k for k,(u,v) in enumerate(zip(observed,reference)) if not math.isfinite(u) or not math.isclose(u,v,rel_tol=1e-9,abs_tol=2e-8)]
  rec=dict(input=data,corner=row,status=status[row],actual=observed,reference=reference);rows.append(rec)
  if bad or status[row]!=0:errors.append(dict(**rec,indices=bad))
invalid=[]
for kind in ['reversed','shaper','relief','roughing','empty']:
 data=json.loads(Path(__file__).with_name('corner-references.json').read_text())['cases'][0]['input'].copy()
 if kind=='reversed':data[15],data[16]=data[16],data[15]
 if kind=='shaper':data[22]=1
 if kind=='relief':data[7]=.01
 if kind=='roughing':data[19]=.01
 if kind=='empty':data[12]=data[43]=1000
 out=(D*224)();flags=(I*16)();lib.CalInvGearManufacturingCorners(division,(D*174)(*data),out,flags)
 expected={'reversed':4,'shaper':2,'relief':2,'roughing':2,'empty':1}[kind]
 invalid.append(dict(kind=kind,status=list(flags)))
 if any(v!=expected for v in flags):errors.append(dict(kind=kind,actual=list(flags),expected=expected))
a.output.write_text(json.dumps(dict(cases=rows,invalid=invalid,errors=errors),indent=2,allow_nan=False),encoding='utf-8');print('Manufacturing corners:',len(rows),'invalid groups:',len(invalid),'differences:',len(errors));sys.exit(bool(errors))
