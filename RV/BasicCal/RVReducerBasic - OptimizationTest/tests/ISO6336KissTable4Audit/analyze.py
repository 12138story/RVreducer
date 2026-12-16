"""Independent Decimal comparison of measured KISSsoft Table4 factor outputs.
This observes software behavior in two intervals, not an ISO interpolation mandate.
"""
import argparse, hashlib, json
from decimal import Decimal as D, getcontext
from pathlib import Path

getcontext().prec = 65
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--input', type=Path, default=Path(__file__).with_name('actual-com-measurements.json'))
p.add_argument('--output', type=Path, required=True)
a = p.parse_args()
cases = json.loads(a.input.read_text(encoding='utf-8-sig'))
assert len(cases) == 11 and all(c['calculation_ok'] is True for c in cases)
groups = {'St': (D(300), D(400), D('.0833'), D('.0445')),
          'V': (D(500), D(600), D('.0281'), D('.0194'))}
methods = ['linear_rho', 'log_rho', 'rho_in_log_strength', 'log_log', 'lower_node', 'upper_node', 'nearest_node']
errors = {g: {m: D(0) for m in methods} for g in groups}
rows = []
base = cases[0]['vars']
fixed = ['RechSt.RechenMethID', 'RechSt.Ydrelflag', 'RechSt.conditionedMaterialProperties',
         'ZS.Geo.mn', 'ZS.Geo.alfn', 'ZS.Geo.beta', 'ZS.Yst']
for g in range(2):
    fixed += [f'ZR[{g}].z', f'ZR[{g}].b', f'ZR[{g}].mat.limf', f'ZR[{g}].mat.limh',
              f'ZPP[{g}].Fuss.sFn', f'ZPP[{g}].Fuss.roF', f'ZPP[{g}].Fuss.YF', f'ZPP[{g}].Fuss.YS']
for case in cases:
    v = case['vars']
    assert all(v[k] == base[k] for k in fixed)
    assert v['RechSt.RechenMethID'] == '10029' and v['RechSt.Ydrelflag'] == '0'
    for gear in range(2):
        for key, target in [('typ', case['typ']), ('behandlung', case['behandlung']), ('Rp', case['strength']), ('Rm', 1200)]:
            assert D(v[f'ZR[{gear}].mat.{key}']) == D(target)
        assert v[f'ZR[{gear}].mat.DBID'] == ('10262' if case['group'] == 'Eh' else '19999')
        q = D(v[f'ZPP[{gear}].Fuss.sFn']) / (2 * D(v[f'ZPP[{gear}].Fuss.roF']))
        assert q > 1 and abs(q - D('2.5')) > D('.01')
        y = D(v[f'ZPP[{gear}].Fuss.Ydrel'])
        chi = D('.2') * (1 + 2*q)
        u = (1-y) / (y*D('1.2').sqrt()-chi.sqrt())
        assert u > 0
        rho = u*u
        if case['group'] == 'Eh':
            assert abs(rho - D('.003')) < D('1e-12')
            continue
        x0, x1, r0, r1 = groups[case['group']]
        x = D(case['strength']); t = (x-x0)/(x1-x0)
        tl = (x.ln()-x0.ln())/(x1.ln()-x0.ln())
        refs = dict(linear_rho=r0+(r1-r0)*t,
                    log_rho=(r0.ln()+(r1.ln()-r0.ln())*t).exp(),
                    rho_in_log_strength=r0+(r1-r0)*tl,
                    log_log=(r0.ln()+(r1.ln()-r0.ln())*tl).exp(),
                    lower_node=r0, upper_node=r1, nearest_node=r0 if t <= D('.5') else r1)
        if t == 0 or t == 1:
            refs = {m: r0 if t == 0 else r1 for m in methods}
        yrefs = {m: (1+(r*chi).sqrt())/(1+(r*D('1.2')).sqrt()) for m, r in refs.items()}
        assert abs(rho-refs['linear_rho']) < D('1e-12')
        assert abs(y-yrefs['linear_rho']) < D('1e-13')
        if 0 < t < 1:
            assert all(abs(y-yrefs[m]) > D('1e-8') for m in methods if m != 'linear_rho')
            for m in methods:
                errors[case['group']][m] = max(errors[case['group']][m], abs(y-yrefs[m]))
        rows.append(dict(group=case['group'], strength=str(x), gear=gear, qs=str(q),
                         Y_measured=str(y), rho_inferred=str(rho), rho_linear=str(refs['linear_rho']),
                         candidate_Y={m: str(value) for m, value in yrefs.items()}))
result = dict(software='KISSsoft 2022-SP4', method='ISO6336:2019 (official script maps method10029)',
              measured_cases=11, gear_measurements=22, interior_gear_measurements=12,
              max_Y_errors_on_interior_points={g: {m: str(e) for m, e in es.items()} for g, es in errors.items()},
              conclusion='rho is linear in strength in the tested St300-400 and V500-600 intervals',
              limits='Software evidence only; does not establish an ISO mandate, other intervals, or material qualification.',
              input_sha256=hashlib.sha256(a.input.read_bytes()).hexdigest(), rows=rows)
a.output.write_text(json.dumps(result, ensure_ascii=False, indent=2, allow_nan=False)+'\n', encoding='utf-8')
print(json.dumps({k: result[k] for k in ['measured_cases', 'gear_measurements', 'interior_gear_measurements', 'max_Y_errors_on_interior_points', 'conclusion']}, indent=2))
