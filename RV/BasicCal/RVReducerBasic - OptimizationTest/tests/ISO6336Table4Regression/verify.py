"""Table4 high-strength field correction; conditional factors, not material qualification.

ISO6336-3:2019 13.3.2.1, PDF41/printed33, rows8/9 and eq75-77.
Low-strength precedence and intermediate-strength selection are not accepted here.
"""
import argparse, ctypes, itertools, json, math, os
from decimal import Decimal as D, getcontext
from pathlib import Path

getcontext().prec = 65
p = argparse.ArgumentParser(description=__doc__)
for name in ['probe', 'before_probe', 'before', 'product', 'output']:
    p.add_argument('--' + name.replace('_', '-'), required=True, type=Path)
p.add_argument('--dependency-dir', action='append', default=[])
a = p.parse_args()
handles = [os.add_dll_directory(str(Path(s).resolve())) for s in
           [a.probe.parent, a.before_probe.parent, a.before.parent, a.product.parent, *a.dependency_dir]]
P = ctypes.POINTER(ctypes.c_double)
libs = [ctypes.CDLL(str(f.resolve())) for f in [a.probe, a.before_probe, a.before, a.product]]
new, old, before, product = libs
for lib in libs:
    lib.CalInvGearStress2.argtypes = [ctypes.POINTER(ctypes.c_int), P, P]
    lib.CalInvGearStress2.restype = None
for lib in [new, old]:
    lib.ExistingNotchSafety.argtypes = [P, P]
    lib.ExistingNotchSafety.restype = None
    lib.ExistingObservedBendingLife.argtypes = [P]
    lib.ExistingObservedBendingLife.restype = None
    lib.ExistingObservedStiffness.argtypes = [P]
    lib.ExistingObservedStiffness.restype = None

def near(x, y):
    assert math.isfinite(x) and math.isfinite(y) and math.isclose(x, y, rel_tol=2e-11, abs_tol=2e-11), (x, y)

def reference(rho, q):
    rho, q = D(str(rho)), D(str(q))
    return float((1 + (rho * D('.2') * (1 + 2*q)).sqrt()) / (1 + (rho * D('1.2')).sqrt()))

def factor(lib, m, s, proof, q):
    o = (ctypes.c_double * 6)()
    lib.ExistingNotchSafety((ctypes.c_double * 8)(m, s, proof, 800, q, 1.5, 1, 3e6), o)
    assert all(math.isfinite(x) for x in o)
    return list(o)

rows = []
for m, s, proof, q in itertools.product([3, 4, 5, 8, 9], [700, 800], [800, 1000], [1, 2.5, 4]):
    actual, previous = factor(new, m, s, proof, q), factor(old, m, s, proof, q)
    ref = reference('.0064' if proof == 800 else '.0014', q)
    near(actual[0], ref)
    for i in [1, 3, 5]:
        assert actual[i] == previous[i]
    for i in [2, 4]:
        near(actual[i], previous[i] * ref / previous[0])
    rows.append(dict(input=[m, s, proof, q], actual=actual, previous=previous, reference=ref))

unchanged = 0
for m, s, q in itertools.product(range(1, 15), [300, 400, 500, 600, 800, 1000], [1, 2.5, 4]):
    assert factor(new, m, s, s, q) == factor(old, m, s, s, q)
    unchanged += 1
for s in [500, 600]:
    for proof in [800, 1000]:
        assert factor(new, 8, s, proof, 4) == factor(old, 8, s, proof, 4)
        unchanged += 1  # preservation only; not standard acceptance of mixed-field precedence

fixture = json.loads((Path(__file__).parents[1] / 'ISO6336Regression/example1.json').read_text(encoding='utf-8'))
def call(lib, data):
    src = (ctypes.c_double * 174)(*data)
    out = (ctypes.c_double * 284)()
    lib.CalInvGearStress2((ctypes.c_int * 34)(*fixture['divide']), src, out)
    assert list(src) == data and all(math.isfinite(x) for x in out)
    return list(out)

public = []
for m, cycles in itertools.product([4, 8], [1e3, 1e5, 3e6, 1e8]):
    data = fixture['cases']['baseline']['input'].copy()
    data[101] = data[117] = m
    data[95] = data[111] = 700
    data[99] = data[115] = 1000
    data[163] = cycles / (60 * data[162])
    previous = call(old, data)
    life0 = (ctypes.c_double * 24)(); old.ExistingObservedBendingLife(life0)
    assert previous == call(before, data)
    actual = call(new, data)
    life = (ctypes.c_double * 24)(); new.ExistingObservedBendingLife(life)
    stiffness = (ctypes.c_double * 25)(); new.ExistingObservedStiffness(stiffness)
    assert actual == call(product, data)
    assert all(actual[i] == previous[i] for i in range(284) if i not in [5, 147])
    for j in range(2):
        n, yd_old = life0[12*j], life0[12*j+3]
        ref = reference('.0014', stiffness[23+j])
        near(life[12*j+3], ref)
        weight = 1 if n <= 1e4 else math.log(3e6/n)/math.log(300) if n < 3e6 else 0
        near(actual[142*j+5], previous[142*j+5] * (ref/yd_old)**(1-weight))
    public.append(dict(input=[m, cycles], actual=actual, previous=previous, life=list(life), qs=list(stiffness)[23:25]))

for case in fixture['cases'].values():
    out = call(product, case['input'])
    assert out == call(before, case['input']) == call(new, case['input'])
    for i, value in case['expected'].items():
        assert abs(out[int(i)]-value) < 1e-6

result = dict(factor_cases=len(rows), unchanged_factor_cases=unchanged,
              public_cases=len(public), fixture_cases=len(fixture['cases']), errors=0,
              limitations=['Conditional material/geometry inputs; not complete material qualification.',
                           'Low-strength precedence and intermediate-strength steps remain unverified.',
                           'Material aliases retained; YDT/profile and root Rz premises not accepted.'],
              factors=rows, public=public)
a.output.write_text(json.dumps(result, indent=2, allow_nan=False), encoding='utf-8')
print({k: v for k, v in result.items() if k not in ['factors', 'public', 'limitations']})
