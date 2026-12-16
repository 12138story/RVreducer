"""ISO 6336-3:2019 Table 4 rho' linear-interpolation regression.

Standard basis: ISO 6336-3:2019 13.3.2.1, Table 4 footnote a and eq. (75),
PDF p.41 / printed p.33.  KISSsoft 2022-SP4 measurements establish linear rho'
only for St sigma_s 300..400 MPa and V sigma_s 500..600 MPa.  The user-authorized
same-rule extension to GG sigma_B 150..300 MPa and high-strength sigma_02
800..1000 MPa is a project implementation choice, not measured software behavior
or an ISO mandate.  Only strict interiors interpolate rho'; table nodes and
outside platforms keep literal constants.  Low-strength fields keep precedence
and no interpolation crosses from sigma_s=600 to sigma_02=800.

This script is self-contained (Python standard library + ctypes).  It calls the
existing observation DLLs and the real product DLL; it does not build anything
and never runs KISSsoft.  Run with regular Python (without -O).
"""
import argparse
import ctypes
import itertools
import json
import math
import os
from decimal import Decimal as D, getcontext
from pathlib import Path

getcontext().prec = 65
if not __debug__:
    raise SystemExit('Run without Python -O: assertions implement regression checks.')


def parse_args():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ['probe', 'before_probe', 'before', 'product', 'output']:
        parser.add_argument('--' + name.replace('_', '-'), required=True, type=Path)
    parser.add_argument('--dependency-dir', action='append', default=[])
    return parser.parse_args()


args = parse_args()
handles = [
    os.add_dll_directory(str(Path(path).resolve()))
    for path in [
        args.probe.parent,
        args.before_probe.parent,
        args.before.parent,
        args.product.parent,
        *args.dependency_dir,
    ]
]
DOUBLE = ctypes.c_double
DOUBLE_PTR = ctypes.POINTER(DOUBLE)
new_probe, old_probe, before_product, product = [
    ctypes.CDLL(str(path.resolve()))
    for path in [args.probe, args.before_probe, args.before, args.product]
]
for lib in [new_probe, old_probe, before_product, product]:
    lib.CalInvGearStress2.argtypes = [ctypes.POINTER(ctypes.c_int), DOUBLE_PTR, DOUBLE_PTR]
    lib.CalInvGearStress2.restype = None
for lib in [new_probe, old_probe]:
    lib.ExistingNotchSafety.argtypes = [DOUBLE_PTR, DOUBLE_PTR]
    lib.ExistingNotchSafety.restype = None
    lib.ExistingObservedBendingLife.argtypes = [DOUBLE_PTR]
    lib.ExistingObservedBendingLife.restype = None
    lib.ExistingObservedStiffness.argtypes = [DOUBLE_PTR]
    lib.ExistingObservedStiffness.restype = None


def dec(value):
    if isinstance(value, D):
        return value
    if isinstance(value, float) and not math.isfinite(value):
        raise AssertionError(f'non-finite input to Decimal reference: {value!r}')
    return D(str(value))


def require_finite(values, label):
    values = list(values)
    for index, value in enumerate(values):
        if not isinstance(value, (int, float)) or not math.isfinite(value):
            raise AssertionError(f'{label}[{index}] is not finite: {value!r}')
    return values


def near(actual, expected, label=''):
    if not (math.isfinite(actual) and math.isfinite(expected)):
        raise AssertionError(f'{label}: non-finite comparison actual={actual!r}, expected={expected!r}')
    if not math.isclose(actual, expected, rel_tol=2e-11, abs_tol=2e-11):
        raise AssertionError(f'{label}: actual={actual!r}, expected={expected!r}')


# Independent data-driven Table 4 reference.  A rule is
# (field, lo, hi, rho_at_lo_literal, rho_at_hi_literal, below_plateau, above_plateau).
# above_plateau=None means fall through to the next rule (low-strength precedence).
# Values are Decimal literals, never copied from the product branch expressions.
def rule(field, lo, hi, rho_lo, rho_hi, below, above):
    return (
        field,
        D(lo),
        D(hi),
        D(rho_lo),
        D(rho_hi),
        None if below is None else D(below),
        None if above is None else D(above),
    )


V_MATERIALS = [3, 4, 5, 8, 9]
ST_MATERIALS = [1, 2]
GG_MATERIAL = [7]
CONSTANT_RHO = {
    6: D('0.3095'),   # GGG[ferr]
    10: D('0.0030'),  # Eh
    11: D('0.0030'),  # IF
    12: D('0.1005'),  # NT[nitr]
    13: D('0.1005'),  # NV[nitr]
    14: D('0.1005'),  # NV[nitrcar]
}
RULES = {
    7: [rule('sigmaB', '150', '300', '0.3124', '0.3095', '0.3124', '0.3095')],
    1: [rule('sigmaS', '300', '400', '0.0833', '0.0445', '0.0833', '0.0445')],
    2: [rule('sigmaS', '300', '400', '0.0833', '0.0445', '0.0833', '0.0445')],
}
for material in V_MATERIALS:
    RULES[material] = [
        rule('sigmaS', '500', '600', '0.0281', '0.0194', '0.0281', None),
        rule('sigma02', '800', '1000', '0.0064', '0.0014', '0.0064', '0.0014'),
    ]


def reference_values(material, sigma_s, sigma_02, sigma_b, q_s):
    """Return (Decimal Y, float Y, Decimal rho, region) independently of product."""
    material = int(material)
    if material in CONSTANT_RHO:
        rho = CONSTANT_RHO[material]
        region = 'constant'
    else:
        if material not in RULES:
            raise AssertionError(f'no independent Table 4 rule for material {material}')
        fields = {
            'sigmaS': dec(sigma_s),
            'sigma02': dec(sigma_02),
            'sigmaB': dec(sigma_b),
        }
        rho = None
        region = None
        for field, lo, hi, r_lo, r_hi, below, above in RULES[material]:
            value = fields[field]
            if value < lo:
                if below is not None:
                    rho, region = below, 'below_plateau'
                    break
                continue
            if value == lo:
                rho, region = r_lo, 'node'
                break
            if value < hi:
                rho = r_lo + (value - lo) / (hi - lo) * (r_hi - r_lo)
                region = 'strict_interior'
                break
            if value == hi:
                rho, region = r_hi, 'node'
                break
            if above is not None:
                rho, region = above, 'above_plateau'
                break
            # above is None: fall through to the next field rule.
        if rho is None:
            raise AssertionError(f'unresolved Table 4 rho for material {material}')
    q = dec(q_s)
    chi_x = D('0.2') * (D(1) + D(2) * q)
    chi_tx = D('0.2') * (D(1) + D(2) * D('2.5'))
    y_decimal = (D(1) + (rho * chi_x).sqrt()) / (D(1) + (rho * chi_tx).sqrt())
    return y_decimal, float(y_decimal), rho, region


def factor(lib, material, sigma_s, sigma_02, sigma_b, q_s, ys=1.5, smin=1.5, cycles=3e6):
    out = (DOUBLE * 6)()
    lib.ExistingNotchSafety(
        (DOUBLE * 8)(
            float(material), float(sigma_s), float(sigma_02), float(sigma_b),
            float(q_s), float(ys), float(smin), float(cycles),
        ),
        out,
    )
    values = require_finite(
        list(out),
        f'ExistingNotchSafety(m={material}, sigma_s={sigma_s}, sigma_02={sigma_02}, '
        f'sigma_B={sigma_b}, q_s={q_s})',
    )
    return values


stats = {
    'factor_cases': 0,
    'unchanged_factor_cases': 0,
    'interior_factor_cases': 0,
    'q2_5_insensitive_factor_cases': 0,
    'public_cases': 0,
    'fixture_cases': 0,
    'kiss_measured_cases': 0,
    'kiss_gear_measurements': 0,
}
categories = {}
factor_rows = []


def check_factor_case(category, group, material, sigma_s, sigma_02, sigma_b, q_s, mode, field=''):
    actual = factor(new_probe, material, sigma_s, sigma_02, sigma_b, q_s)
    previous = factor(old_probe, material, sigma_s, sigma_02, sigma_b, q_s)
    y_decimal, y_reference, rho, region = reference_values(
        material, sigma_s, sigma_02, sigma_b, q_s
    )
    label = (
        f'{category}/{group} m={material} sS={sigma_s} s02={sigma_02} '
        f'sB={sigma_b} q={q_s}'
    )
    near(actual[0], y_reference, f'{label} dynamic Y')
    # Static Y, sigma_FPStatic and S_FStatic must stay identical to the old build.
    for index, name in [(1, 'Y_deltarelTStatic'), (3, 'sigma_FPStatic'), (5, 'S_FStatic')]:
        if actual[index] != previous[index]:
            raise AssertionError(
                f'{label}: static output {index} ({name}) changed: '
                f'{actual[index]!r} != {previous[index]!r}'
            )
    if previous[0] <= 0.0 or not math.isfinite(previous[0]):
        raise AssertionError(f'{label}: invalid old reference Y {previous[0]!r}')
    ratio = y_reference / previous[0]
    # At reference life sigma_FP is sigma_FP_ref; S_F shares the same Y factor.
    near(actual[2], previous[2] * ratio, f'{label} sigma_FP_ref ratio')
    near(actual[4], previous[4] * ratio, f'{label} S_F ratio')
    if q_s == 2.5:
        near(actual[0], 1.0, f'{label} q=2.5 Y')
        near(previous[0], 1.0, f'{label} q=2.5 old Y')
        stats['q2_5_insensitive_factor_cases'] += 1
    if mode == 'unchanged':
        if actual != previous:
            differ = [i for i, (x, y) in enumerate(zip(actual, previous)) if x != y]
            raise AssertionError(
                f'{label}: expected literal/platform/constant preservation, '
                f'differing outputs {differ}, actual={actual!r}, previous={previous!r}'
            )
        stats['unchanged_factor_cases'] += 1
    elif mode == 'interior':
        if q_s != 2.5 and actual[0] == previous[0]:
            raise AssertionError(
                f'{label}: strict interior did not change relative to old plateau '
                f'(Y={actual[0]!r})'
            )
        stats['interior_factor_cases'] += 1
    else:
        raise AssertionError(f'unknown factor mode {mode!r}')
    stats['factor_cases'] += 1
    categories[category] = categories.get(category, 0) + 1
    factor_rows.append(dict(
        category=category,
        group=group,
        material=int(material),
        field=field,
        sigmaS=float(sigma_s),
        sigma02=float(sigma_02),
        sigmaB=float(sigma_b),
        qs=float(q_s),
        mode=mode,
        region=region,
        rho=str(rho),
        referenceY=y_reference,
        q2_5_insensitive=(q_s == 2.5),
        actual=actual,
        previous=previous,
    ))


def add_interval(category, group, materials, field, points, base, lo, hi):
    for material, value, q_s in itertools.product(materials, points, [1, 2.5, 4]):
        values = dict(base)
        values[field] = value
        mode = 'unchanged' if value in (lo, hi) else 'interior'
        check_factor_case(
            category, group, material,
            values.get('sigmaS', 500), values.get('sigma02', 900), values.get('sigmaB', 1080),
            q_s, mode, field=field,
        )


# 1) Four strict-interior interpolation intervals: endpoints plus quarter points.
add_interval(
    'interval_GG_sigmaB', 'GG', GG_MATERIAL, 'sigmaB',
    [150, 187.5, 225, 262.5, 300],
    dict(sigmaS=500, sigma02=900, sigmaB=500), 150, 300,
)
add_interval(
    'interval_St_sigmaS', 'St', ST_MATERIALS, 'sigmaS',
    [300, 325, 350, 375, 400],
    dict(sigmaS=300, sigma02=900, sigmaB=1080), 300, 400,
)
add_interval(
    'interval_V_sigmaS', 'V_low_strength', V_MATERIALS, 'sigmaS',
    [500, 525, 550, 575, 600],
    dict(sigmaS=500, sigma02=900, sigmaB=1080), 500, 600,
)
add_interval(
    'interval_V_sigma02', 'V_high_strength', V_MATERIALS, 'sigma02',
    [800, 850, 900, 950, 1000],
    dict(sigmaS=700, sigma02=800, sigmaB=1080), 800, 1000,
)


# 2) Mixed-field low-strength precedence and the 600 sigma_s / 800 sigma_02 switch.
for material, (sigma_s, sigma_02, mode), q_s in itertools.product(
    V_MATERIALS,
    [
        (300, 900, 'unchanged'),   # below sigma_s lower plateau wins over high proof
        (400, 800, 'unchanged'),   # below sigma_s lower plateau wins
        (600, 800, 'unchanged'),   # sigma_s upper node wins over proof lower node
        (600, 1000, 'unchanged'),  # sigma_s upper node wins over proof upper node
        (601, 800, 'unchanged'),   # different variables: no cross interpolation
        (601, 1000, 'unchanged'),  # different variables: no cross interpolation
        (601, 900, 'interior'),    # strict sigma_02 interior after sigma_s > 600
    ],
    [1, 2.5, 4],
):
    check_factor_case(
        'mixed_field_precedence', 'V_mixed', material,
        sigma_s, sigma_02, 1080, q_s, mode, field='sigmaS/sigma02',
    )


# 3) Outside-interval platforms for the four interpolation material groups.
for q_s in [1, 2.5, 4]:
    for sigma_b in [100, 450, 600]:
        check_factor_case(
            'platform_GG_sigmaB', 'GG', 7,
            500, 900, sigma_b, q_s, 'unchanged', field='sigmaB',
        )
    for material in ST_MATERIALS:
        for sigma_s in [200, 300, 400, 500, 800, 1000]:
            check_factor_case(
                'platform_St_sigmaS', 'St', material,
                sigma_s, 900, 1080, q_s, 'unchanged', field='sigmaS',
            )
    for material in V_MATERIALS:
        for sigma_02 in [500, 800, 1000, 1200]:
            check_factor_case(
                'platform_V_sigma02', 'V_high_platform', material,
                700, sigma_02, 1080, q_s, 'unchanged', field='sigma02',
            )


# 4) Other constant-rho material enums must remain untouched.
for material, (sigma_s, sigma_02, sigma_b), q_s in itertools.product(
    [6, 10, 11, 12, 13, 14],
    [(300, 500, 225), (700, 900, 300), (1000, 1200, 500)],
    [1, 2.5, 4],
):
    check_factor_case(
        'constant_material', f'constant_{material}', material,
        sigma_s, sigma_02, sigma_b, q_s, 'unchanged', field='constant',
    )


# Real KISSsoft 2022-SP4 measurements saved by ISO6336KissTable4Audit:
# cross-check Y via ExistingNotchSafety only; never run KISSsoft here.
kiss_path = Path(__file__).parents[1] / 'ISO6336KissTable4Audit' / 'actual-com-measurements.json'
kiss_cases = json.loads(kiss_path.read_text(encoding='utf-8-sig'))
if len(kiss_cases) != 11 or not all(case.get('calculation_ok') is True for case in kiss_cases):
    raise AssertionError('expected 11 successful KISSsoft measurement cases')
KISS_GROUP = {
    'Eh': (10, 3),
    'St': (1, 1),
    'V': (8, 2),
}
kiss_rows = []
for case in kiss_cases:
    group = case['group']
    if group not in KISS_GROUP:
        raise AssertionError(f'unexpected KISSsoft group {group!r}')
    material, expected_typ = KISS_GROUP[group]
    if int(case['typ']) != expected_typ:
        raise AssertionError(f'KISSsoft typ mismatch for {group}: {case["typ"]!r}')
    strength = float(case['strength'])
    variables = case['vars']
    for gear in [0, 1]:
        s_fn = D(variables[f'ZPP[{gear}].Fuss.sFn'])
        r_o_f = D(variables[f'ZPP[{gear}].Fuss.roF'])
        q_decimal = s_fn / (D(2) * r_o_f)
        q_s = float(q_decimal)
        y_s = float(variables[f'ZPP[{gear}].Fuss.YS'])
        measured = float(variables[f'ZPP[{gear}].Fuss.Ydrel'])
        actual = factor(
            new_probe, material, strength, strength, 1200.0, q_s,
            ys=y_s, smin=1.5, cycles=3e6,
        )
        _, reference_y, rho, region = reference_values(
            material, strength, strength, 1200.0, q_decimal
        )
        require_finite([measured, reference_y, actual[0]], f'KISSsoft {group} {strength} gear{gear}')
        near(actual[0], measured, f'KISSsoft {group} {strength} gear{gear} Y vs software')
        near(reference_y, measured, f'KISSsoft {group} {strength} gear{gear} Y vs reference')
        kiss_rows.append(dict(
            group=group,
            strength=strength,
            gear=gear,
            qs=str(q_decimal),
            measuredY=measured,
            referenceY=reference_y,
            actualY=actual[0],
            rho=str(rho),
            region=region,
        ))
        stats['kiss_gear_measurements'] += 1
    stats['kiss_measured_cases'] += 1


# Public 174-in / 284-out interface fixtures.
fixture_path = Path(__file__).parents[1] / 'ISO6336Regression' / 'example1.json'
fixture = json.loads(fixture_path.read_text(encoding='utf-8'))
divide = fixture['divide']
if len(divide) != 34:
    raise AssertionError(f'expected 34 divide indices, got {len(divide)}')


def call_public(lib, data):
    require_finite(data, 'CalInvGearStress2 input')
    src = (DOUBLE * 174)(*data)
    out = (DOUBLE * 284)()
    lib.CalInvGearStress2((ctypes.c_int * 34)(*divide), src, out)
    if list(src) != data:
        raise AssertionError('CalInvGearStress2 modified its input array')
    return require_finite(list(out), 'CalInvGearStress2 output')


# Public cases cover all four implementation intervals and all life regimes.
# Slots: material 101/117, sigma_s 95/111, sigma_02 99/115, sigma_B 100/116.
PUBLIC_SPECS = [
    dict(name='St350', material=1, sigmaS=350.0, sigma02=350.0, sigmaB=None),
    dict(name='V550', material=8, sigmaS=550.0, sigma02=550.0, sigmaB=None),
    dict(name='GG225', material=7, sigmaS=None, sigma02=None, sigmaB=225.0),
    dict(name='V_sigmaS700_sigma02_900', material=8, sigmaS=700.0, sigma02=900.0, sigmaB=None),
]
PUBLIC_CYCLES = [1e3, 1e5, 3e6, 1e8]
SHORT_STATIC_PLATEAU = {6, 7, 10, 11, 12, 13, 14}


def static_cycles_for(material):
    return 1e3 if int(material) in SHORT_STATIC_PLATEAU else 1e4


public_rows = []
for spec, cycles in itertools.product(PUBLIC_SPECS, PUBLIC_CYCLES):
    data = list(fixture['cases']['baseline']['input'])
    if len(data) != 174:
        raise AssertionError(f'expected 174 public input values, got {len(data)}')
    if not math.isfinite(data[162]) or data[162] == 0.0:
        raise AssertionError(f'invalid speed slot 162 in fixture: {data[162]!r}')
    for gear in [0, 1]:
        offset = 16 * gear
        data[101 + offset] = spec['material']
        if spec['sigmaS'] is not None:
            data[95 + offset] = spec['sigmaS']
        if spec['sigma02'] is not None:
            data[99 + offset] = spec['sigma02']
        if spec['sigmaB'] is not None:
            data[100 + offset] = spec['sigmaB']
    data[163] = cycles / (60.0 * data[162])

    previous = call_public(old_probe, data)
    life_old = (DOUBLE * 24)()
    old_probe.ExistingObservedBendingLife(life_old)
    life_old = require_finite(list(life_old), 'old ExistingObservedBendingLife')
    if previous != call_public(before_product, data):
        raise AssertionError(f'{spec["name"]} cycles={cycles}: old observer != before product')

    actual = call_public(new_probe, data)
    life_new = (DOUBLE * 24)()
    new_probe.ExistingObservedBendingLife(life_new)
    life_new = require_finite(list(life_new), 'new ExistingObservedBendingLife')
    stiffness = (DOUBLE * 25)()
    new_probe.ExistingObservedStiffness(stiffness)
    stiffness = list(stiffness)
    stiffness_qs = require_finite(
        stiffness[23:25], 'new ExistingObservedStiffness q_s slots 23/24'
    )
    if actual != call_public(product, data):
        raise AssertionError(f'{spec["name"]} cycles={cycles}: new observer != product')
    for index in range(284):
        if index not in [5, 147] and actual[index] != previous[index]:
            raise AssertionError(
                f'{spec["name"]} cycles={cycles}: public output {index} changed '
                f'({actual[index]!r} != {previous[index]!r}); only sigma_FP slots 5/147 may change'
            )

    gear_refs = []
    for gear in [0, 1]:
        offset = 16 * gear
        material = int(data[101 + offset])
        sigma_s = data[95 + offset]
        sigma_02 = data[99 + offset]
        sigma_b = data[100 + offset]
        q_s = stiffness_qs[gear]
        _, reference_y, rho, region = reference_values(
            material, sigma_s, sigma_02, sigma_b, q_s
        )
        n_cycles = life_old[12 * gear]
        y_old = life_old[12 * gear + 3]
        y_new = life_new[12 * gear + 3]
        require_finite([n_cycles, y_old, y_new], f'{spec["name"]} observed life')
        near(y_new, reference_y, f'{spec["name"]} cycles={cycles} gear{gear} observed new Y(ref)')
        if y_old <= 0.0:
            raise AssertionError(f'{spec["name"]} cycles={cycles} gear{gear}: non-positive old Y')
        static_cycles = static_cycles_for(material)
        if n_cycles <= static_cycles:
            weight = 1.0
        elif n_cycles < 3e6:
            weight = math.log(3e6 / n_cycles) / math.log(3e6 / static_cycles)
        else:
            weight = 0.0
        if not math.isfinite(weight) or not 0.0 <= weight <= 1.0:
            raise AssertionError(f'invalid finite-life weight {weight!r}')
        output_index = 142 * gear + 5
        expected_sigma_fp = previous[output_index] * (reference_y / y_old) ** (1.0 - weight)
        require_finite([expected_sigma_fp], f'{spec["name"]} expected sigma_FP')
        near(
            actual[output_index], expected_sigma_fp,
            f'{spec["name"]} cycles={cycles} gear{gear} sigma_FP endpoint transfer',
        )
        gear_refs.append(dict(
            gear=gear,
            material=material,
            qs=q_s,
            N=n_cycles,
            y_old=y_old,
            y_new=y_new,
            reference_y=reference_y,
            rho=str(rho),
            region=region,
            weight=weight,
            output_index=output_index,
            previous_sigma_fp=previous[output_index],
            actual_sigma_fp=actual[output_index],
            expected_sigma_fp=expected_sigma_fp,
        ))
    stats['public_cases'] += 1
    public_rows.append(dict(
        case=spec['name'],
        cycles=cycles,
        actual=actual,
        previous=previous,
        life_old=life_old,
        life_new=life_new,
        qs=stiffness_qs,
        gears=gear_refs,
    ))


# Existing example-1 four fixtures: product, observer and prior product must agree.
fixture_rows = []
for case_name, case in fixture['cases'].items():
    out_product = call_public(product, case['input'])
    out_before = call_public(before_product, case['input'])
    out_observer = call_public(new_probe, case['input'])
    if not (out_product == out_before == out_observer):
        raise AssertionError(f'fixture {case_name}: product/before/observer outputs differ')
    for key, value in case['expected'].items():
        index = int(key)
        if not math.isfinite(value):
            raise AssertionError(f'fixture {case_name} expected[{index}] is not finite')
        if abs(out_product[index] - value) >= 1e-6:
            raise AssertionError(
                f'fixture {case_name} expected[{index}]={value!r}, got {out_product[index]!r}'
            )
    fixture_rows.append(dict(
        case=case_name,
        output=out_product,
        expected={str(k): v for k, v in case['expected'].items()},
    ))
    stats['fixture_cases'] += 1


result = dict(
    **stats,
    factor_categories=categories,
    errors=0,
    limitations=[
        'Conditional material category/strength and upstream geometry from observations; '
        'not a complete independent engineering or material qualification.',
        'KISSsoft 2022-SP4 measured linear rho\' only for St sigma_s 300-400 MPa and '
        'V sigma_s 500-600 MPa. GG sigma_B 150-300 MPa and high-strength sigma_02 '
        '800-1000 MPa use the user-authorized same rule as a project implementation '
        'choice, not measured software behavior or an ISO mandate.',
        'No interpolation crosses variables between sigma_s=600 MPa and sigma_02=800 MPa; '
        'low-strength field precedence is checked against the old build and reference.',
        'q_s=2.5 calls are insensitive (chi*=chi_T*=1.2 so Y=1) and cannot prove rho\' '
        'selection; their count is reported separately.',
        'Static Y, sigma_FPStatic, S_FStatic and other constant/material/platform outputs '
        'are preserved by exact old/new equality; static formulas were not re-derived here.',
        'Only sigma_FP slots 5 and 147 may change in the 284-output public interface; '
        'endpoint transfer uses observed life N/Y and stiffness q_s as conditions.',
        'KISSsoft measurements are read from the repository JSON; KISSsoft is not run '
        'by this script and the two extended intervals are reference arithmetic only.',
        'No robustness/out-of-domain behavior is assessed; old Table4Regression expectations '
        'are intentionally left unchanged.',
    ],
    factors=factor_rows,
    kiss_software=kiss_rows,
    public=public_rows,
    fixtures=fixture_rows,
)
args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2, allow_nan=False) + '\n', encoding='utf-8')
print(json.dumps({
    key: result[key]
    for key in [
        'factor_cases', 'unchanged_factor_cases', 'interior_factor_cases',
        'q2_5_insensitive_factor_cases', 'factor_categories', 'public_cases',
        'fixture_cases', 'kiss_measured_cases', 'kiss_gear_measurements', 'errors',
    ]
}, ensure_ascii=False, indent=2))
