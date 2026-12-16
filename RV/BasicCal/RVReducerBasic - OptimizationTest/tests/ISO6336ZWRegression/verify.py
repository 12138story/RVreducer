"""Controlled ZW audit for the moved through-hardened/through-hardened branch.

Pure ctypes; loads only the test-only observer export ZWControlled from --dll.
No product input/interface is added. The independent reference keeps the legacy
product conversion (HRC - 32.25) / 0.098 unchanged because this audit isolates
branch reachability, HB1/HB2 direction and the u local cap from that conversion.
The legacy conversion is NOT validated as ISO-correct here; low-HRC values that
convert to non-positive HB are explicitly not tested (this audit uses HRC 40..60).
"""
import argparse
import ctypes
import hashlib
import itertools
import json
import math
import os
import sys
from pathlib import Path

SURFACE_PINION = (10, 11, 12)          # SteelEh, SteelIF, SteelNTnitr
THROUGH_HARDENED = (8, 9, 13, 14)      # SteelV, SteelVCast, SteelNVnitr, SteelNVnitrcar
CAST_IRON_GEAR = (3, 4, 5, 6)          # SteelGTSperl, SteelGGGperl, SteelGGGbai, SteelGGGferr
U_VALUES = (1.0, 2.0, 20.0, 21.0, 30.0)
THROUGH_HRC_PAIRS = ((57, 53), (56, 52), (59, 48), (54, 45))
EH_HRC_PAIRS = ((60, 40), (55, 45), (60, 50), (50, 60))
CAST_HRC_PAIRS = ((60, 40), (60, 48), (60, 49), (60, 55))
EH_GEOMETRIES = (
    (10.0, 6.0, 6.0, 320.0, 5.0),
    (5.0, 4.0, 6.0, 100.0, 10.0),
    (20.0, 12.0, 4.0, 320.0, 3.0),
    (50.0, 3.0, 10.0, 320.0, 10.0),
)


def legacy_hb(hrc):
    # Retained product conversion, used only as a fixed reference input transform.
    return (float(hrc) - 32.25) / 0.098


def expected_factors(m1, m2, h1, h2, u, rho, rz1, rz2, v40, velocity):
    pinion_dynamic = 1.0
    pinion_static = 1.0
    gear_dynamic = 1.0
    gear_static = 1.0
    temp_hb = legacy_hb(min(h1, h2))
    gear_through_hardened = m2 in THROUGH_HARDENED
    if m1 in SURFACE_PINION:
        if gear_through_hardened:
            rz_h = (rz1 * math.pow(10.0 / rho, 0.33) * math.pow(rz1 / rz2, 0.66)
                    / math.pow(v40 * velocity / 1500.0, 0.33))
            if rz_h > 16.0:
                rz_h = 16.0
            elif rz_h < 3.0:
                rz_h = 3.0
            if 130.0 <= temp_hb <= 470.0:
                z = (1.2 - (temp_hb - 130.0) / 1700.0) * math.pow(3.0 / rz_h, 0.15)
                zs = 1.05 - (temp_hb - 130.0) / 6800.0
            elif temp_hb > 470.0:
                z = math.pow(3.0 / rz_h, 0.15)
                zs = 1.0
            else:
                z = 1.2 * math.pow(3.0 / rz_h, 0.15)
                zs = 1.05
            z = max(1.0, z)
            gear_dynamic = z
            gear_static = zs
        elif m2 in CAST_IRON_GEAR:
            if temp_hb < 162.0:
                z = 1.2
            elif temp_hb > 344.0:
                z = 1.0
            else:
                z = 1.2 - (1.87 * temp_hb - 303.6) / 1700.0
            gear_dynamic = z
            gear_static = 1.0
    elif m1 in THROUGH_HARDENED and gear_through_hardened:
        temp_hb1 = legacy_hb(h1)
        temp_hb2 = legacy_hb(h2)
        hb1_hb2 = temp_hb1 / temp_hb2
        u_for_zw = min(u, 20.0)
        if hb1_hb2 > 1.7:
            z = 1.0 + 0.00698 * (u_for_zw - 1.0)
        elif hb1_hb2 < 1.2:
            z = 1.0
        else:
            temp_a = 0.00898 * hb1_hb2 - 0.00829
            z = 1.0 + temp_a * (u_for_zw - 1.0)
        gear_dynamic = z
        gear_static = 1.0
    return [pinion_dynamic, gear_dynamic, pinion_static, gear_static, u]


def build_cases():
    cases = []
    # Through-hardened steel pinion + through-hardened steel gear: all 16 existing
    # material pairs, both sides of HB1/HB2 = 1.2 and 1.7, and u = 1/2/20/21/30.
    for m1, m2, (h1, h2), u in itertools.product(
            THROUGH_HARDENED, THROUGH_HARDENED, THROUGH_HRC_PAIRS, U_VALUES):
        cases.append(dict(branch='through_hardened', m1=m1, m2=m2, h1=h1, h2=h2,
                          u=u, rho=10.0, rz1=6.0, rz2=6.0, v40=320.0, velocity=5.0))
    # Existing Eh/IF/NTnitr pinion + through-hardened gear branch regression
    # (covers min-HRC below 130 HB and inside 130..470 HB under retained conversion).
    for m1, m2, (h1, h2), geom, u in itertools.product(
            SURFACE_PINION, THROUGH_HARDENED, EH_HRC_PAIRS, EH_GEOMETRIES, (5.0, 21.0)):
        cases.append(dict(branch='surface_vs_through', m1=m1, m2=m2, h1=h1, h2=h2,
                          u=u, rho=geom[0], rz1=geom[1], rz2=geom[2],
                          v40=geom[3], velocity=geom[4]))
    # Existing Eh/IF/NTnitr pinion + cast-iron gear branch regression.
    for m1, m2, (h1, h2), u in itertools.product(
            SURFACE_PINION, CAST_IRON_GEAR, CAST_HRC_PAIRS, (5.0, 21.0)):
        cases.append(dict(branch='surface_vs_cast_iron', m1=m1, m2=m2, h1=h1, h2=h2,
                          u=u, rho=10.0, rz1=6.0, rz2=6.0, v40=320.0, velocity=5.0))
    # Existing no-branch routing must stay at the initialized 1.0 values.
    for m1, m2 in itertools.product(SURFACE_PINION, (1, 2, 7)):
        cases.append(dict(branch='no_branch', m1=m1, m2=m2, h1=60, h2=40, u=5.0,
                          rho=10.0, rz1=6.0, rz2=6.0, v40=320.0, velocity=5.0))
    for m1, m2 in itertools.product(THROUGH_HARDENED, (3, 4, 10, 11, 12)):
        cases.append(dict(branch='no_branch', m1=m1, m2=m2, h1=60, h2=40, u=5.0,
                          rho=10.0, rz1=6.0, rz2=6.0, v40=320.0, velocity=5.0))
    return cases


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--dll', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--dependency-dir', action='append', default=[])
    args = parser.parse_args()

    root = Path(__file__).resolve().parents[2]
    deps = [args.dll.parent, *[Path(d) for d in args.dependency_dir]]
    handles = [os.add_dll_directory(str(d.resolve())) for d in deps]
    D = ctypes.c_double
    lib = ctypes.CDLL(str(args.dll.resolve()))
    lib.ZWControlled.argtypes = [ctypes.POINTER(D), ctypes.POINTER(D)]
    lib.ZWControlled.restype = None

    cases = build_cases()
    errors = []
    rows = []
    comparisons = 0
    max_rel = 0.0

    def check(label, actual, reference, case_id):
        nonlocal comparisons, max_rel
        comparisons += 1
        if not (math.isfinite(actual) and math.isfinite(reference)):
            errors.append(dict(case=case_id, check=label,
                               actual=str(actual), reference=str(reference)))
            return
        max_rel = max(max_rel, abs(actual - reference) / max(abs(reference), 1.0))
        if not math.isclose(actual, reference, rel_tol=2e-11, abs_tol=2e-10):
            errors.append(dict(case=case_id, check=label,
                               actual=actual, reference=reference))

    for case_id, case in enumerate(cases):
        params = [float(case['m1']), float(case['m2']), float(case['h1']),
                  float(case['h2']), case['u'], case['rho'], case['rz1'],
                  case['rz2'], case['v40'], case['velocity']]
        p = (D * 10)(*params)
        out = (D * 5)()
        lib.ZWControlled(p, out)
        if list(p) != params:
            errors.append(dict(case=case_id, check='observer_input_modified'))
        actual = list(out)
        reference = expected_factors(case['m1'], case['m2'], case['h1'], case['h2'],
                                     case['u'], case['rho'], case['rz1'], case['rz2'],
                                     case['v40'], case['velocity'])
        labels = ('pinion_Z_W', 'gear_Z_W', 'pinion_Z_WStatic', 'gear_Z_WStatic', 'u_after')
        for label, actual_value, reference_value in zip(labels, actual, reference):
            check(label, actual_value, reference_value, case_id)
        hb_ratio = legacy_hb(case['h1']) / legacy_hb(case['h2'])
        rows.append(dict(
            id=case_id, branch=case['branch'],
            material=[case['m1'], case['m2']], HRC=[case['h1'], case['h2']],
            legacy_HB=[legacy_hb(case['h1']), legacy_hb(case['h2'])],
            legacy_HB1_HB2=hb_ratio, u=case['u'], u_effective=min(case['u'], 20.0),
            expected=reference, actual=actual))

    hashed_files = [args.dll, root / 'RVReducerBasic/InvoluteContactFactors.cpp',
                    Path(__file__).resolve(), Path(__file__).resolve().parent / 'observer.cpp']
    result = dict(
        scope=('CalZW moved through-hardened branch, HB1/HB2 direction and local '
               'u=min(u,20), plus existing Eh/cast-iron/no-branch regression via the '
               'test-only ZWControlled observer. Public stress/geometry interfaces and '
               'other factors are not exercised here.'),
        legacy_conversion=('Legacy (HRC - 32.25)/0.098 retained unchanged as a fixed '
                           'reference input transform. Only positive-output HRC 40..60 '
                           'is audited; low-HRC negative-output conversion is NOT '
                           'validated. This is not an ISO hardness-conversion acceptance.'),
        cases=len(rows),
        comparisons=comparisons,
        max_scaled_absolute_difference=max_rel,
        errors=errors,
        coverage={
            'branch_counts': {name: sum(1 for r in rows if r['branch'] == name)
                              for name in sorted(set(r['branch'] for r in rows))},
            'through_hardened_material_pairs': len(set(
                tuple(r['material']) for r in rows if r['branch'] == 'through_hardened')),
            'through_hardened_HRC_pairs': sorted(set(
                tuple(r['HRC']) for r in rows if r['branch'] == 'through_hardened')),
            'through_hardened_u_values': sorted(set(
                r['u'] for r in rows if r['branch'] == 'through_hardened')),
        },
        rows=rows,
        hashes={str(f): hashlib.sha256(f.read_bytes()).hexdigest()
                for f in hashed_files if f.exists()},
    )
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2, allow_nan=False),
                           encoding='utf-8')
    print(json.dumps({k: v for k, v in result.items() if k not in ('rows', 'hashes')},
                     ensure_ascii=False, indent=2))
    sys.exit(1 if errors else 0)


if __name__ == '__main__':
    main()
