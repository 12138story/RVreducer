"""Focused Method B boundary audit; first runs the existing independent broad reference.
Synthetic field-isolation cases are not complete gear designs. Branch on observed N,
since requested speed ratios may round during conversion to rotational speed.
"""
import itertools,json,math,sys
from pathlib import Path
baseline=Path(sys.argv[sys.argv.index('--output')+1])
baseline_script=Path(__file__).parents[1]/'ISO6336MethodBRegression/run.py'
ctx={'__file__':str(baseline_script),'__name__':'boundary_baseline'}
# Keep its error exit; suppress only its unconditional successful process exit.
source=baseline_script.read_text(encoding='utf-8')
assert source.count('sys.exit(1 if errors else 0)')==1, 'Baseline exit changed; review integration'
source=source.replace('sys.exit(1 if errors else 0)', 'if errors: raise SystemExit(1)')
exec(compile(source,str(baseline_script),'exec'),ctx)
D=ctx['D']; run=ctx['run']; initialize=ctx['initialize']; base=ctx['base']; allowance=ctx['allowance']
for case in ctx['full_cases']:
 assert all(math.isfinite(x) for x in case['output']), 'Nonfinite public low-load result'
for case in ctx['fixture']['cases'].values():
 assert all(math.isfinite(x) for x in initialize(case['input'])), 'Nonfinite example result'
rows=[];errors=[]; exact={}; coverage={}
for line,eg,deviation,quality in itertools.product([30,99.999999,100,100.000001],[1.5,1.500000001,2,2.000000001,2.5,2.500000001],[0,10,300],[5,6]):
 ns=.5+.35*math.sqrt(line/100) if line<100 else .85
 for name,target in [('NS',ns),('1.15',1.15),('1.5',1.5)]:
  for delta in [-1e-9,0,1e-9]:
   initialize(base)
   p=[target+delta,eg,10,10,1500,1500,deviation,deviation,1,1,line,70,70,0,0,quality,quality,1,1]
   out=(D*18)();run((D*19)(*p),out);v=list(out)
   kv,n,actualns,speed,cp=v[:5]
   yp=allowance(10,1500,deviation,speed);bp=cp*(deviation-yp)/line
   bk=1 if quality>=6 else abs(1-cp*70/line)
   c=[.32,.34,.23,.9,.47,.47] if eg<=2 else [.32,.57/(eg-.3),.096/(eg-1.56),(.57-.05*eg)/(eg-1.44),.47,.12/(eg-1.74)]
   c.append(.75 if eg<=1.5 else (1 if eg>2.5 else .125*math.sin(math.pi*(eg-2))+.875))
   low=1+(c[0]+c[1])*bp+c[3]*bk;high=(c[4]+c[5])*bp+c[6]
   if n<=ns:raw=1+n*((c[0]+c[1])*bp+c[2]*bk);branch='subcritical'
   elif n<=1.15:raw=low;branch='resonance'
   elif n<1.5:raw=high+(low-high)*(1.5-n)/.35;branch='intermediate'
   else:raw=high;branch='supercritical'
   ref=max(1,min(2,raw) if branch!='resonance' else raw)
   refs=[ref,n,ns,speed,cp,yp,yp,bp,bp,bk,*c,v[-1]]
   failed=[i for i,(a,b) in enumerate(zip(v,refs)) if not math.isfinite(a) or not math.isclose(a,b,rel_tol=1e-10,abs_tol=1e-10)]
   if failed:errors.append(dict(parameters=p,actual=v,reference=refs,failed=failed))
   coverage[branch]=coverage.get(branch,0)+1
   side='equal' if n==target else ('below' if n<target else 'above')
   exact[name+':'+side]=exact.get(name+':'+side,0)+1
   rows.append(dict(parameters=p,boundary=name,offset=delta,actual=v,reference=refs,raw_Kv=raw,branch=branch,observed_side=side))
result=dict(cases=len(rows),errors=errors,branch_counts=coverage,boundary_sides=exact,cap_cases=sum(r['raw_Kv']>2 and r['branch']!='resonance' for r in rows),floor_cases=sum(r['raw_Kv']<1 for r in rows),unclipped_resonance_cases=sum(r['raw_Kv']>2 and r['branch']=='resonance' for r in rows),records=rows)
path=baseline.with_name('kv-boundaries.json');path.write_text(json.dumps(result,indent=2,allow_nan=False),encoding='utf-8')
print(json.dumps({k:v for k,v in result.items() if k!='records'}))
if errors:raise SystemExit(1)
