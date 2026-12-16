#!/usr/bin/env python3
"""F03 numeric audit of the existing notch-sensitivity rho'/static branches.

Scope: only the observation export ExistingNotchSafety(p8, out6) of
ExistingCodeProbe.dll is called.  No product source is changed, no new
interpolation / classification / tolerance search is introduced.

Standard anchors (ISO 6336-3:2019, PDF p.41/p.42 = printed p.33/p.34):

  Formula (75): Y_delta_relT = (1 + sqrt(rho' * chi*))
                             / (1 + sqrt(rho' * chi*_T))
  Formula (76): chi* = chi_P* * (1 + 2*q_s)
  Formula (77): chi_P* = 1/5
                chi*_T = chi_P* * (1 + 2*q_sT), q_sT = 2.5, so
                chi*_T = 0.2 * (1 + 2*2.5) = 1.2

  Formula (78): St with well-defined yield point, uses sigma_s (200, 0.93)
  Formula (79): St with steadily increasing elongation curve and 0.2 % proof
                stress, V and GGG (perl., bai.), uses sigma_02 (300, 0.82)
  The original page places the local-stress restriction after Formula (79);
  this script does not validate curve applicability or local yielding.

Table 4 rows used here are copied from the page: GG 150/0.3124, 300/0.3095;
GGG(ferr.) 300/0.3095; NT/NV 0.1005; St 300/0.0833, 400/0.0445;
V/GTS/GGG(perl.,bai.) sigma_s 500/0.0281, 600/0.0194, sigma_02 800/0.0064,
1000/0.0014; Eh/IF 0.0030.

Existing StCast/VCast aliases are conditional enum mappings, not an
independent acceptance of material categories or ISO6336-5 versions.

The output records, per call, the exact input, the actual value, the
independent reference, finite flags, the difference and the reference
premise.  A non-finite value is never counted as a pass.
"""

from __future__ import annotations

import argparse
import ctypes
import hashlib
import json
import math
import os
import sys
from datetime import datetime, timezone
from pathlib import Path

WORKSPACE = Path(__file__).resolve().parent

DEFAULT_DLL = Path(
    r"D:\Workspace\iso6336_review\nc05_dec14\probe\RVReducerDesignApp"
    r"\bin\Debug\net8.0-windows\ExistingCodeProbe.dll"
)
DEFAULT_DEPENDENCY_DIRS = (
    r"D:\Workspace\softdevelop\RV\BasicCal\RVReducerBasic - OptimizationTest"
    r"\RVAutoTest\bin\Debug\net8.0-windows",
    r"C:\Program Files (x86)\Intel\oneAPI\mkl\2026.1\bin",
    r"D:\Workspace\softdevelop\RV\mysql-8.0.37-winx64"
    r"\mysql-8.0.37-winx64\bin",
    r"D:\Workspace\iso6336_review\nc05_dec14\probe\RVReducerDesignApp"
    r"\bin\Debug\net8.0-windows",
)

REL_TOL = 1e-12
ABS_TOL = 1e-12
QS_VALUES = (1.0, 2.5, 4.0)

# Table 4, PDF p.41 / printed p.33.  index_field/value describe how the row's
# rho' is indexed by the standard; "constant" rows are valid for all hardness.
TABLE4 = [
    dict(item=1, material="GG", index_field="sigma_B", index_value=150.0,
         rho=0.3124, materials=(7,)),
    dict(item=2, material="GG, GGG (ferr.)", index_field="sigma_B",
         index_value=300.0, rho=0.3095, materials=(7, 6)),
    dict(item=3, material="NT, NV; for all hardness", index_field="constant",
         index_value=None, rho=0.1005, materials=(12, 13, 14)),
    dict(item=4, material="St", index_field="sigma_S", index_value=300.0,
         rho=0.0833, materials=(1, 2)),
    dict(item=5, material="St", index_field="sigma_S", index_value=400.0,
         rho=0.0445, materials=(1, 2)),
    dict(item=6, material="V, GTS, GGG (perl., bai.)", index_field="sigma_S",
         index_value=500.0, rho=0.0281, materials=(3, 4, 5, 8, 9)),
    dict(item=7, material="V, GTS, GGG (perl., bai.)", index_field="sigma_S",
         index_value=600.0, rho=0.0194, materials=(3, 4, 5, 8, 9)),
    dict(item=8, material="V, GTS, GGG (perl., bai.)", index_field="sigma_02",
         index_value=800.0, rho=0.0064, materials=(3, 4, 5, 8, 9)),
    dict(item=9, material="V, GTS, GGG (perl., bai.)", index_field="sigma_02",
         index_value=1000.0, rho=0.0014, materials=(3, 4, 5, 8, 9)),
    dict(item=10, material="Eh, IF (root); for all hardness",
         index_field="constant", index_value=None, rho=0.0030,
         materials=(10, 11)),
]
ROW_BY_ITEM = {row["item"]: row for row in TABLE4}

MATERIAL_NAME = {
    1: "St", 2: "StCast", 3: "GTSperl", 4: "GGGperl", 5: "GGGbai",
    6: "GGGferr", 7: "GG", 8: "V", 9: "VCast", 10: "Eh", 11: "IF",
    12: "NT", 13: "NV", 14: "NVcar",
}

CHI_T = 0.2 * (1.0 + 2.0 * 2.5)  # Formula (76) with q_sT = 2.5


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def is_finite(value) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) \
        and math.isfinite(value)


def number(value):
    """JSON-safe number: keep finite floats, encode non-finite as text."""
    if isinstance(value, (int, float)) and not isinstance(value, bool):
        value = float(value)
        if math.isfinite(value):
            return value
        if math.isnan(value):
            return "NaN"
        return "Infinity" if value > 0 else "-Infinity"
    return value


def chi_star(q_s: float) -> float:
    return 0.2 * (1.0 + 2.0 * q_s)


def eq75(rho: float, q_s: float) -> float:
    return (1.0 + math.sqrt(rho * chi_star(q_s))) / \
        (1.0 + math.sqrt(rho * CHI_T))


def eq78(sigma_s: float, y_s: float) -> float:
    k = 0.93 * (200.0 / sigma_s) ** 0.25
    return (1.0 + k * (y_s - 1.0)) / (1.0 + k)


def eq79(sigma_02: float, y_s: float) -> float:
    k = 0.82 * (300.0 / sigma_02) ** 0.25
    return (1.0 + k * (y_s - 1.0)) / (1.0 + k)


def implied_rho(y_delta: float, q_s: float):
    """Invert Formula (75); return (rho, reason-if-unavailable)."""
    if not is_finite(y_delta):
        return None, "non-finite Y_delta_relT"
    if abs(q_s - 2.5) < 1e-15:
        return None, "q_s=2.5 makes chi*=chi*_T=1.2, so Y=1 for every rho'"
    root_a = math.sqrt(chi_star(q_s))
    root_b = math.sqrt(CHI_T)
    denominator = y_delta * root_b - root_a
    numerator = 1.0 - y_delta
    if abs(denominator) < 1e-15:
        return None, "singular inversion for this q_s"
    value = numerator / denominator
    if value < 0.0:
        return None, "negative implied sqrt(rho')"
    return value * value, None


def compare(actual, reference):
    if not is_finite(actual) or not is_finite(reference):
        return False, None
    return math.isclose(actual, reference, rel_tol=REL_TOL,
                        abs_tol=ABS_TOL), actual - reference


def code_dynamic_item(sigma_s: float) -> int:
    """Existing dynamic branch: sigma_s thresholds 500/600/800/else."""
    if sigma_s <= 500.0:
        return 6
    if sigma_s <= 600.0:
        return 7
    if sigma_s <= 800.0:
        return 8
    return 9


def call_notch(lib, material, sigma_s, sigma_02, sigma_b, q_s, y_s,
               s_fmin, cycles):
    out = (ctypes.c_double * 6)()
    params = (ctypes.c_double * 8)(
        float(material), float(sigma_s), float(sigma_02), float(sigma_b),
        float(q_s), float(y_s), float(s_fmin), float(cycles))
    lib.ExistingNotchSafety(params, out)
    values = [float(x) for x in out]
    return dict(params=dict(
        material=int(material), sigma_s=float(sigma_s),
        sigma_02=float(sigma_02), sigma_B=float(sigma_b),
        q_s=float(q_s), Y_S=float(y_s), S_Fmin=float(s_fmin),
        cycles=float(cycles)), raw=values)


def premise_for_row(row, sigma_s, sigma_02, static=False):
    item = row["item"]
    if static:
        return (
            f"Table 4 item {item} rho'={row['rho']} (index: "
            f"{row['index_field']}={row['index_value']}); static branch "
            f"uses Formula (78) k=0.93*(200/sigma_s)^0.25, premise: St with "
            f"a well-defined yield point. Curve and local-stress premises "
            f"are not validated by this numeric comparison."
        )
    if row["index_field"] == "sigma_B":
        return (
            f"Table 4 item {item} rho'={row['rho']} is indexed by "
            f"sigma_B={row['index_value']} N/mm2; the input sets "
            f"sigma_s=sigma_02={sigma_s:g} only because the probe takes both "
            f"fields; sigma_s/sigma_02 do not select this row. Dynamic "
            f"reference uses Formula (75) with this rho'."
        )
    if row["index_field"] == "sigma_S":
        return (
            f"Table 4 item {item} rho'={row['rho']} is indexed by "
            f"sigma_S={row['index_value']} N/mm2; the input sets "
            f"sigma_s=sigma_02={sigma_s:g}. Dynamic reference uses Formula "
            f"(75) with this rho'."
        )
    if row["index_field"] == "sigma_02":
        return (
            f"Table 4 item {item} rho'={row['rho']} is indexed by "
            f"sigma_0,2={row['index_value']} N/mm2; the input sets "
            f"sigma_s=sigma_02={sigma_02:g}. Existing dynamic code selects "
            f"rho' from sigma_s thresholds (500/600/800/else), so the "
            f"numeric match at equal fields does NOT prove that sigma_0,2 "
            f"selects this row. Dynamic reference uses Formula (75) with "
            f"this rho'."
        )
    return (
        f"Table 4 item {item} rho'={row['rho']} is constant for this "
        f"material category (all hardness); dynamic reference uses Formula "
        f"(75) with this rho'."
    )


def part_a(lib):
    """Literal Table 4 anchors with sigma_s=sigma_02, q_s 1/2.5/4, out0."""
    cases = []
    # GG: row 1 (sigma_B=150) and row 2 (sigma_B=300).
    for row, material in ((ROW_BY_ITEM[1], 7), (ROW_BY_ITEM[2], 7)):
        cases.append((material, row["index_value"], row["index_value"],
                      row["index_value"], row))
    # GGG(ferr.): row 2 is indexed by sigma_B=300.
    cases.append((6, 300.0, 300.0, 300.0, ROW_BY_ITEM[2]))
    # St / StCast: rows 4 and 5, indexed by sigma_S 300/400.
    for material in (1, 2):
        for row in (ROW_BY_ITEM[4], ROW_BY_ITEM[5]):
            cases.append((material, row["index_value"], row["index_value"],
                          800.0, row))
    # V/GTS/GGG(perl.,bai.): rows 6-9, literal sigma_s=sigma_02=row value.
    for material in (3, 4, 5, 8, 9):
        for item in (6, 7, 8, 9):
            row = ROW_BY_ITEM[item]
            cases.append((material, row["index_value"], row["index_value"],
                          800.0, row))
    # Constant rho' rows: Eh/IF and NT/NV. The stress fields do not select.
    for material in (10, 11):
        cases.append((material, 500.0, 500.0, 800.0, ROW_BY_ITEM[10]))
    for material in (12, 13, 14):
        cases.append((material, 500.0, 500.0, 800.0, ROW_BY_ITEM[3]))

    rows = []
    failures = 0
    qs25_cases = 0
    implied_checks = 0
    implied_failures = 0
    max_abs_diff = 0.0
    for index, (material, sigma_s, sigma_02, sigma_b, row) in \
            enumerate(cases):
        for q_s in QS_VALUES:
            call = call_notch(lib, material, sigma_s, sigma_02, sigma_b,
                              q_s, 1.5, 1.0, 1.0e6)
            actual = call["raw"][0]
            reference = eq75(row["rho"], q_s)
            match, difference = compare(actual, reference)
            rho_actual, rho_reason = implied_rho(actual, q_s)
            rho_match = None
            if rho_actual is not None:
                implied_checks += 1
                rho_match = math.isclose(rho_actual, row["rho"],
                                         rel_tol=1e-9, abs_tol=1e-9)
                if not rho_match:
                    implied_failures += 1
            if not match:
                failures += 1
            if q_s == 2.5:
                qs25_cases += 1
            if difference is not None:
                max_abs_diff = max(max_abs_diff, abs(difference))
            field_mismatch = row["index_field"] == "sigma_02"
            rows.append(dict(
                part="A", case=index,
                input=call["params"],
                table4_item=row["item"],
                row_material=row["material"],
                row_index_field=row["index_field"],
                row_index_value=row["index_value"],
                rho_reference=row["rho"],
                actual_out0=number(actual),
                reference_out0=number(reference),
                actual_finite=is_finite(actual),
                reference_finite=is_finite(reference),
                difference=number(difference) if difference is not None
                else None,
                match=bool(match),
                implied_rho=number(rho_actual) if rho_actual is not None
                else None,
                implied_rho_unavailable_reason=rho_reason,
                implied_rho_matches_row=rho_match,
                qs25_degenerate=(q_s == 2.5),
                code_field=(
                    "sigma_B" if row["index_field"] == "sigma_B" else
                    "sigma_s" if row["index_field"] in ("sigma_S", "sigma_02")
                    else "constant"),
                sigma02_row_numeric_match_via_sigma_s=field_mismatch,
                reference_premise=premise_for_row(row, sigma_s, sigma_02),
            ))

    # q_s=2.5 insensitivity: Formula (75) must equal 1.0 for every rho' used.
    qs25_values = {}
    for item in sorted({row["table4_item"] for row in rows}):
        rho = ROW_BY_ITEM[item]["rho"]
        qs25_values[str(item)] = eq75(rho, 2.5)
    qs25_spread = max(qs25_values.values()) - min(qs25_values.values())
    if qs25_spread > 1e-15:
        failures += 1

    return dict(
        description=(
            "Literal Table 4 anchors (sigma_s=sigma_02 where a stress field "
            "exists), q_s in {1, 2.5, 4}; actual out0 is the existing "
            "dynamic Y_delta_relT, reference is Formula (75) with the row "
            "rho'."
        ),
        call_count=len(rows),
        check_count=len(rows),
        failures=failures,
        qs25_case_count=qs25_cases,
        qs25_rho_insensitive=qs25_spread <= 1e-15,
        qs25_reference_by_item=qs25_values,
        implied_rho_check_count=implied_checks,
        implied_rho_failures=implied_failures,
        max_abs_difference=max_abs_diff,
        rows=rows,
    )


B_PAIRS = (
    (500.0, 500.0, "sigma_S=500 anchor; sigma_02=500 is not a Table 4 row"),
    (500.0, 800.0, "sigma_S=500 row 6 and sigma_02=800 row 8 both exist"),
    (500.0, 1000.0, "sigma_S=500 row 6 and sigma_02=1000 row 9 both exist"),
    (600.0, 500.0, "sigma_S=600 anchor; sigma_02=500 is not a Table 4 row"),
    (600.0, 600.0, "sigma_S=600 anchor; sigma_02=600 is not a Table 4 row"),
    (600.0, 800.0, "sigma_S=600 row 7 and sigma_02=800 row 8 both exist"),
    (600.0, 1000.0, "sigma_S=600 row 7 and sigma_02=1000 row 9 both exist"),
    (500.0, 600.0, "sigma_S=500 anchor; sigma_02=600 is not a Table 4 row"),
    (499.0, 500.0, "just below the sigma_S=500 anchor"),
    (501.0, 500.0, "just above the sigma_S=500 anchor"),
    (599.0, 600.0, "just below the sigma_S=600 anchor"),
    (601.0, 600.0, "just above the sigma_S=600 anchor"),
    (700.0, 700.0, "between the sigma_S=600 and sigma_02=800 rows"),
    (700.0, 800.0, "sigma_02=800 row 8 exists; sigma_S=700 is not an anchor"),
    (799.0, 800.0, "just below the sigma_02=800 row"),
    (800.0, 799.0, "just below the sigma_02=800 row on sigma_02"),
    (800.0, 800.0, "literal equal fields at the sigma_02=800 row"),
    (800.0, 1000.0, "sigma_S=800 and sigma_02=1000 hit different rows 8/9"),
    (801.0, 800.0, "just above sigma_S=800 while sigma_02 stays at row 8"),
    (800.0, 801.0, "sigma_02 just above its 800 anchor"),
    (900.0, 900.0, "between the sigma_02=800 and 1000 rows"),
    (900.0, 1000.0, "sigma_02=1000 row 9 exists; sigma_S=900 is not an anchor"),
    (999.0, 1000.0, "just below the sigma_02=1000 row"),
    (1000.0, 999.0, "sigma_02 just below its 1000 anchor"),
    (1000.0, 1000.0, "literal equal fields at the sigma_02=1000 row"),
    (1000.0, 800.0, "sigma_S=1000 and sigma_02=800 hit different rows 9/8"),
    (1001.0, 1000.0, "just above sigma_S=1000 while sigma_02 stays at row 9"),
    (1000.0, 1001.0, "sigma_02 just above its 1000 anchor"),
)


def part_b(lib):
    """V/GTS/GGG: sigma_s vs sigma_02 around 600/800/1000, out0."""
    materials = (3, 4, 5, 8, 9)
    rows = []
    failures = 0
    max_abs_diff = 0.0
    classifications = {}
    per_pair_actuals = {}
    for pair_index, (sigma_s, sigma_02, note) in enumerate(B_PAIRS):
        pair_actuals = []
        for material in materials:
            call = call_notch(lib, material, sigma_s, sigma_02, 800.0, 1.0,
                              1.5, 1.0, 1.0e6)
            actual = call["raw"][0]
            code_item = code_dynamic_item(sigma_s)
            code_row = ROW_BY_ITEM[code_item]
            reference = eq75(code_row["rho"], 1.0)
            match, difference = compare(actual, reference)
            rho_actual, rho_reason = implied_rho(actual, 1.0)
            rho_match = None
            if rho_actual is not None:
                rho_match = math.isclose(rho_actual, code_row["rho"],
                                         rel_tol=1e-9, abs_tol=1e-9)

            sigma_s_rows = [row for row in TABLE4
                            if row["index_field"] == "sigma_S"
                            and row["index_value"] == sigma_s]
            sigma_02_rows = [row for row in TABLE4
                             if row["index_field"] == "sigma_02"
                             and row["index_value"] == sigma_02]
            ambiguous = bool(sigma_s_rows and sigma_02_rows
                             and sigma_s_rows[0]["item"]
                             != sigma_02_rows[0]["item"])
            conflict = bool(sigma_02_rows
                            and sigma_02_rows[0]["item"] != code_item)
            field_mismatch = code_row["index_field"] == "sigma_02"
            sigma02_numeric_match = bool(
                sigma_02_rows and sigma_02_rows[0]["item"] == code_item)
            if ambiguous:
                classification = "ambiguous_mixed_fields_two_rows"
            elif conflict:
                classification = "sigma02_anchor_overridden_by_sigmaS"
            elif field_mismatch and sigma02_numeric_match:
                classification = "sigma02_row_numeric_match_via_sigmaS"
            elif field_mismatch:
                classification = "step_into_sigma02_indexed_row"
            elif sigma_s_rows and sigma_s_rows[0]["item"] == code_item:
                classification = "sigmaS_anchor"
            else:
                classification = "step_nearest_anchor"
            candidate_items = sorted({row["item"] for row in
                                      sigma_s_rows + sigma_02_rows})
            alternative_items = [item for item in candidate_items
                                 if item != code_item]
            alternative_reference = None
            alternative_difference = None
            if len(alternative_items) == 1:
                alternative_rho = ROW_BY_ITEM[alternative_items[0]]["rho"]
                alternative_reference = eq75(alternative_rho, 1.0)
                alternative_difference = actual - alternative_reference
            classifications[classification] = \
                classifications.get(classification, 0) + 1
            if not match:
                failures += 1
            if difference is not None:
                max_abs_diff = max(max_abs_diff, abs(difference))
            pair_actuals.append(actual)
            rows.append(dict(
                part="B", pair=pair_index, material=material,
                material_name=MATERIAL_NAME[material],
                input=call["params"],
                pair_note=note,
                actual_out0=number(actual),
                reference_out0=number(reference),
                actual_finite=is_finite(actual),
                reference_finite=is_finite(reference),
                difference=number(difference) if difference is not None
                else None,
                match=bool(match),
                implied_rho=number(rho_actual) if rho_actual is not None
                else None,
                implied_rho_unavailable_reason=rho_reason,
                implied_rho_matches_code_row=rho_match,
                code_field="sigma_s",
                code_table4_item=code_item,
                code_row_index_field=code_row["index_field"],
                code_row_index_value=code_row["index_value"],
                code_rho=code_row["rho"],
                sigma_s_anchor_hit=bool(sigma_s_rows),
                sigma_02_anchor_hit=bool(sigma_02_rows),
                sigma_s_row_items=[row["item"] for row in sigma_s_rows],
                sigma_02_row_items=[row["item"] for row in sigma_02_rows],
                candidate_row_items=candidate_items,
                alternative_row_items=alternative_items,
                alternative_reference_out0=(
                    number(alternative_reference)
                    if alternative_reference is not None else None),
                difference_to_alternative=(
                    number(alternative_difference)
                    if alternative_difference is not None else None),
                ambiguous_mixed_fields=ambiguous,
                sigma02_anchor_overridden=conflict,
                sigma02_row_numeric_match_via_sigma_s=(
                    field_mismatch and sigma02_numeric_match),
                step_into_sigma02_index_without_sigma02_anchor=(
                    field_mismatch and not sigma02_numeric_match),
                classification=classification,
                verdict="diagnostic_only; mixed sigma_s/sigma_02 input is "
                        "not treated as a standard error",
                reference_premise=(
                    "Conditional reference: existing dynamic branch selects "
                    f"rho' by sigma_s (item {code_item}, "
                    f"{code_row['index_field']}="
                    f"{code_row['index_value']} row, rho'={code_row['rho']}). "
                    "Row 8/9 are sigma_0,2-indexed; no interpolation and no "
                    "cross-field selection rule are implemented or asserted."
                ),
            ))
        if pair_actuals:
            per_pair_actuals[pair_index] = len(set(pair_actuals))
    identical_pairs = sum(1 for count in per_pair_actuals.values()
                          if count == 1)
    return dict(
        description=(
            "V/GTS/GGG(perl.,bai.) materials 3/4/5/8/9, q_s=1: sigma_s and "
            "sigma_02 varied around the 600/800/1000 rows (plus 500 "
            "boundary). Actual out0 and the conditional reference of the row "
            "the existing sigma_s step selects are recorded. No mixed-field "
            "case is declared a standard error."
        ),
        call_count=len(rows),
        check_count=len(rows),
        failures=failures,
        max_abs_difference=max_abs_diff,
        pair_count=len(B_PAIRS),
        classifications=classifications,
        pairs_with_identical_actual_across_materials=identical_pairs,
        cases_with_alternative_row_reference=sum(
            1 for row in rows
            if row["alternative_reference_out0"] is not None),
        rows=rows,
    )


def part_c(lib):
    """St/StCast static branch: Formula (78) vs (79), out1."""
    materials = (1, 2)
    sigma_s_values = (300.0, 400.0)
    sigma_02_values = (250.0, 350.0, 500.0)
    y_s_values = (1.5, 2.0, 2.5)
    rows = []
    eq78_failures = 0
    eq78_max_abs_diff = 0.0
    eq79_ties = 0
    eq79_differences = 0
    max_abs_diff_eq79 = 0.0
    max_rel_diff_eq79 = 0.0
    groups = {}
    for material in materials:
        for sigma_s in sigma_s_values:
            for sigma_02 in sigma_02_values:
                for y_s in y_s_values:
                    call = call_notch(lib, material, sigma_s, sigma_02, 800.0,
                                      1.0, y_s, 1.0, 1.0e6)
                    actual = call["raw"][1]
                    ref78 = eq78(sigma_s, y_s)
                    ref79 = eq79(sigma_02, y_s)
                    match78, diff78 = compare(actual, ref78)
                    match79, diff79 = compare(actual, ref79)
                    if not match78:
                        eq78_failures += 1
                    if diff78 is not None:
                        eq78_max_abs_diff = max(eq78_max_abs_diff,
                                                abs(diff78))
                    tie = math.isclose(ref78, ref79, rel_tol=1e-15,
                                       abs_tol=1e-15)
                    if tie:
                        eq79_ties += 1
                    else:
                        eq79_differences += 1
                        max_abs_diff_eq79 = max(max_abs_diff_eq79,
                                                abs(diff79))
                        if ref79 != 0.0:
                            max_rel_diff_eq79 = max(
                                max_rel_diff_eq79, abs(diff79 / ref79))
                    key = (material, sigma_s, y_s)
                    groups.setdefault(key, []).append(actual)
                    rows.append(dict(
                        part="C", material=material,
                        material_name=MATERIAL_NAME[material],
                        input=call["params"],
                        actual_out1=number(actual),
                        reference_eq78=number(ref78),
                        reference_eq79=number(ref79),
                        actual_finite=is_finite(actual),
                        reference_eq78_finite=is_finite(ref78),
                        reference_eq79_finite=is_finite(ref79),
                        difference_eq78=number(diff78)
                        if diff78 is not None else None,
                        difference_eq79=number(diff79)
                        if diff79 is not None else None,
                        match_eq78=bool(match78),
                        match_eq79=bool(match79),
                        eq78_eq79_tie=bool(tie),
                        sigma_s_used_by_code=True,
                        eq79_candidate_differs_from_eq78=(not tie),
                        reference_premise=(
                            "Formula (78) premise: St with a well-defined "
                            "yield point, uses sigma_s and 0.93*(200/sigma_s)"
                            "^0.25. Formula (79) premise: St with steadily "
                            "increasing elongation curve and 0.2 % proof "
                            "stress, uses sigma_02 and 0.82*(300/sigma_02)"
                            "^0.25. The local-stress restriction is printed after Formula "
                            "(79); this test does not validate it. Existing enum has no "
                            "curve/category input and its St/StCast static "
                            "branch always applies (78)."
                        ),
                    ))
    # sigma_02 must not influence the existing static St branch.
    sigma02_unused_groups = 0
    sigma02_variable_groups = 0
    for key, actuals in groups.items():
        if len(actuals) == 3:
            sigma02_unused_groups += 1
            if len(set(actuals)) != 1:
                sigma02_variable_groups += 1
    # At Y_S=2 both formulas are identically (1+k)/(1+k)=1.
    y_s2_all_one = all(
        math.isclose(row["reference_eq78"], 1.0, rel_tol=0.0, abs_tol=0.0)
        and math.isclose(row["reference_eq79"], 1.0, rel_tol=0.0, abs_tol=0.0)
        for row in rows if row["input"]["Y_S"] == 2.0)
    return dict(
        description=(
            "St(1)/StCast(2), sigma_s 300/400, sigma_02 250/350/500, Y_S "
            "1.5/2/2.5, q_s=1: actual out1 (static Y_delta_relT) is compared "
            "with Formula (78) and Formula (79) separately."
        ),
        call_count=len(rows),
        check_count_eq78=len(rows),
        eq78_failures=eq78_failures,
        eq78_max_abs_difference=eq78_max_abs_diff,
        eq79_tie_count=eq79_ties,
        eq79_difference_count=eq79_differences,
        eq79_max_abs_difference=max_abs_diff_eq79,
        eq79_max_relative_difference=max_rel_diff_eq79,
        sigma02_identical_actual_groups=sigma02_unused_groups,
        sigma02_affects_actual_groups=sigma02_variable_groups,
        y_s2_all_references_equal_one=y_s2_all_one,
        missing_input_premise=(
            "The existing material enum distinguishes St from StCast but not "
            "'well-defined yield point' from 'steadily increasing elongation "
            "curve with 0.2 % proof stress'. The code therefore cannot select "
            "Formula (78) vs (79) from a declared category; it always applies "
            "(78) with sigma_s for St/StCast."
        ),
        rows=rows,
    )


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dll", type=Path, default=DEFAULT_DLL)
    parser.add_argument("--dependency-dir", action="append", default=None,
                        help="can be repeated; defaults to the four known dirs")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()

    dependency_dirs = [Path(p).resolve()
                       for p in (args.dependency_dir or DEFAULT_DEPENDENCY_DIRS)]
    dll_path = args.dll.resolve()
    if not dll_path.is_file():
        print(f"missing observation DLL: {dll_path}", file=sys.stderr)
        return 2
    dependencies = []
    for directory in dependency_dirs:
        dependencies.append(dict(path=str(directory),
                                 exists=directory.is_dir()))
    if any(not entry["exists"] for entry in dependencies):
        print("one or more dependency directories are missing", file=sys.stderr)
        return 2

    handles = [os.add_dll_directory(str(directory))
               for directory in dependency_dirs]
    try:
        lib = ctypes.CDLL(str(dll_path))
        lib.ExistingNotchSafety.argtypes = [ctypes.POINTER(ctypes.c_double),
                                            ctypes.POINTER(ctypes.c_double)]
        lib.ExistingNotchSafety.restype = None

        part_a_data = part_a(lib)
        part_b_data = part_b(lib)
        part_c_data = part_c(lib)
    finally:
        # Keep the add_dll_directory handles alive until all calls are done;
        # close them only after the library has been fully used.
        for handle in handles:
            handle.close()

    strict_comparisons = (part_a_data["check_count"]
                          + part_b_data["check_count"]
                          + part_c_data["check_count_eq78"])
    strict_failures = (part_a_data["failures"] + part_b_data["failures"]
                       + part_c_data["eq78_failures"])
    dll_calls = (part_a_data["call_count"] + part_b_data["call_count"]
                 + part_c_data["call_count"])
    finite_violations = 0
    for section in (part_a_data, part_b_data, part_c_data):
        for row in section["rows"]:
            for key, value in row.items():
                if key.endswith("_finite") and value is False:
                    finite_violations += 1

    payload = dict(
        generated_utc=datetime.now(timezone.utc).isoformat(),
        scope=(
            "F03 numeric function-level audit of existing notch-sensitivity "
            "Table 4 rho' and St static branch; no product source change, no "
            "new interpolation/classification input, no tolerance search"
        ),
        standard=dict(
            source="ISO 6336-3:2019",
            original_pdf=r"C:\Users\Administrator\Desktop\机械设计ISO\ISO6336-3-2019.pdf",
            text=r"D:\Workspace\iso6336_review\ISO6336-3-2019.txt",
            pages=dict(
                table4_and_eq75_77="PDF 41 / printed 33",
                eq78_83="PDF 42 / printed 34",
            ),
            page_images=[
                r"D:\Workspace\iso6336_review\notch_fields_dec14\notch-41.png",
                r"D:\Workspace\iso6336_review\notch_fields_dec14\notch-42.png",
            ],
            formulas=dict(
                eq75="(1+sqrt(rho'*0.2*(1+2*q_s)))/(1+sqrt(rho'*1.2))",
                eq77="chi_P*=1/5=0.2",
                eq78="(1+0.93*(Y_S-1)*(200/sigma_s)^0.25)"
                     "/(1+0.93*(200/sigma_s)^0.25)",
                eq79="(1+0.82*(Y_S-1)*(300/sigma_02)^0.25)"
                     "/(1+0.82*(300/sigma_02)^0.25)",
                validity="PDF42 states a local-stress restriction after Formula "
                         "(79); no material or local-yielding premise is validated",
            ),
            table4=TABLE4,
            table4_footnote="for the same category of material the given "
                            "rho' values may be interpolated for other sigma_B,"
                            " sigma_S or sigma_02; this audit does not "
                            "implement or accept any interpolation",
        ),
        dll=dict(
            path=str(dll_path),
            sha256=sha256_file(dll_path),
            size_bytes=dll_path.stat().st_size,
            last_write_utc=datetime.fromtimestamp(
                dll_path.stat().st_mtime, timezone.utc).isoformat(),
            export="ExistingNotchSafety(const double p[8], double out[6])",
            inputs="p=[material,sigma_s,sigma_02,sigma_B,q_s,Y_S,S_Fmin,"
                   "cycles]; out0=dynamic Y_delta_relT, out1=static "
                   "Y_delta_relT; other outputs not accepted by this task",
            loaded_module_note=(
                "GetModuleHandleW('RVReducerBasic.dll')==0 (observer is "
                "self-contained); hash above identifies the executed code"
            ),
        ),
        dependency_directories=dependencies,
        environment=dict(
            python=sys.version,
            executable=sys.executable,
            script=str(Path(__file__).resolve()),
            cwd=str(Path.cwd()),
        ),
        source_observations=[
            "RVReducerBasic/InvoluteSingleGearStrength.cpp:408-499 "
            "Get_YdeltarefT; dynamic rho' branch 415-468; static St/StCast "
            "470-474 uses sigma_s with 0.93/200 (Formula 78); static "
            "V/VCast/GGGperl/GGGbai 475-480 uses sigma_02 with 0.82/300 "
            "(Formula 79, EC-13 fix already present)",
            "RVReducerBasic/InvoluteSingleGearStrength.cpp:445-462 selects "
            "the V/GTS/GGG rho' rows by sigma_s at 500/600/800/else, "
            "including rows 8/9 that Table 4 indexes by sigma_0,2",
            "RVReducerBasic/InvoluteSingleGearStrength.cpp:415-444 indexes GG "
            "by sigma_B (150/300), GGG(ferr.) constant 0.3095, NT/NV constant "
            "0.1005, St/StCast by sigma_s (300/400)",
            "RVReducerBasic/TANInvoluteGear.h:7-20 material enum "
            "St1/StCast2/GTS3/GGGperl4/GGGbai5/GGGferr6/GG7/V8/VCast9/Eh10/"
            "IF11/NT12/NV13/NVcar14",
            "RVReducerBasic/InvoluteSingleGearProperties.cpp:6-28 "
            "DefineMaterial: sigma_s<-InPhysicalData[2] (line 13), "
            "sigma_02<-InPhysicalData[6] (line 17)",
        ],
        totals=dict(
            dll_calls=dll_calls,
            strict_comparisons=strict_comparisons,
            strict_failures=strict_failures,
            strict_pass=strict_comparisons - strict_failures,
            observational_comparisons=part_c_data["eq79_tie_count"]
            + part_c_data["eq79_difference_count"],
            finite_violations=finite_violations,
        ),
        checks=dict(
            part_a_out0_vs_eq75=dict(
                count=part_a_data["check_count"],
                failures=part_a_data["failures"]),
            part_b_out0_vs_code_row_reference=dict(
                count=part_b_data["check_count"],
                failures=part_b_data["failures"]),
            part_c_out1_vs_eq78=dict(
                count=part_c_data["check_count_eq78"],
                failures=part_c_data["eq78_failures"]),
            part_c_out1_vs_eq79_observation=dict(
                count=part_c_data["eq79_tie_count"]
                + part_c_data["eq79_difference_count"],
                ties=part_c_data["eq79_tie_count"],
                differences=part_c_data["eq79_difference_count"],
                expected_not_a_failure=(
                    "existing St/StCast always applies Formula (78); the "
                    "Formula (79) comparison is a diagnostic, not a pass/fail "
                    "criterion")),
        ),
        part_a=part_a_data,
        part_b=part_b_data,
        part_c=part_c_data,
        limitations=[
            "q_s=2.5 makes chi*=chi*_T=1.2, so out0=1 for every rho'; those "
            "cases cannot prove rho' selection (32 of 96 Part A calls).",
            "Literal sigma_s=sigma_02 anchors at the sigma_02-indexed rows "
            "(800/1000) match numerically, but the existing branch selects "
            "them through sigma_s thresholds; the match alone does not prove "
            "that sigma_0,2 is the selecting field.",
            "Mixed sigma_s/sigma_02 inputs near 600/800/1000 are ambiguous: "
            "different table rows are indexed by different physical fields, "
            "so conflicting numeric selections are recorded as conditional "
            "diagnostics, not standard errors.",
            "Table 4 footnote allows interpolation for other values of "
            "sigma_B/sigma_S/sigma_02 in the same category; the existing code "
            "is piecewise constant. This audit neither implements nor accepts "
            "a linear interpolation as the only standard solution.",
            "The existing material enum has no St curve-category input. "
            "Formula (79) applicability to St (steadily increasing elongation "
            "curve with 0.2 % proof stress) remains an open input-contract "
            "premise; NC-14 hardness conversion and YDT are out of scope.",
            "Only out0/out1 are accepted. sigma_FP/S_F outputs are not used.",
        ],
    )

    output = args.output.resolve()
    output.write_text(json.dumps(payload, indent=2, allow_nan=False) + "\n",
                      encoding="utf-8")

    print(f"observer dll sha256 : {payload['dll']['sha256']}")
    print(f"dll calls           : {dll_calls}")
    print(f"strict comparisons  : {strict_comparisons} "
          f"(failures {strict_failures})")
    print(f"Part A (out0 vs eq75) : {part_a_data['check_count']} checks, "
          f"{part_a_data['failures']} failures")
    print(f"Part B (out0 vs code row reference) : "
          f"{part_b_data['check_count']} checks, "
          f"{part_b_data['failures']} failures")
    print(f"Part C (out1 vs eq78) : {part_c_data['check_count_eq78']} checks, "
          f"{part_c_data['eq78_failures']} failures")
    print(f"Part C (eq79 observation) : "
          f"{part_c_data['eq79_difference_count']} differences, "
          f"{part_c_data['eq79_tie_count']} ties")
    print(f"finite violations   : {finite_violations}")
    print(f"results written     : {output}")
    return 0 if strict_failures == 0 and finite_violations == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
