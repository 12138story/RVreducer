"""Independent pure-arithmetic reference for ISO 6336-2:2019 roughness factor Z_R.

Source standard: ISO 6336-2:2019, 12.3.2.3 and 12.3.3, PDF pages 36-38
(printed pages 28-30), equations (49)-(57).

This script is a standalone arithmetic reference only.  It does not load any
product DLL, and its results are not evidence that the product passed.  The
intentional numerical difference from the C++ implementation is that Z_R and
the cube-root scaling of R_z10 are evaluated here with math.exp(math.log(...))
instead of C++ pow(...).

Outputs reference.json next to this script and exits non-zero if any internal
boundary/unit self-check fails.
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path

STRENGTHS_MPA = [
    600.0,
    849.999,
    850.0,
    850.001,
    1000.0,
    1199.999,
    1200.0,
    1200.001,
    1500.0,
]
RZ10_UM = [1.0, 3.0, 6.0, 12.0]

ASYMMETRIC_PINION_RA_UM = 0.5
ASYMMETRIC_GEAR_RA_UM = 3.0
ASYMMETRIC_RHO_RED_MM = [5.0, 10.0, 30.0]


def c_zr(sigma_hlim_mpa: float) -> float:
    """ISO 6336-2:2019 equations (54)-(56); sigma_Hlim is the softer gear's value."""
    if sigma_hlim_mpa < 850.0:
        return 0.15
    if sigma_hlim_mpa > 1200.0:
        return 0.08
    return 0.32 - 0.0002 * sigma_hlim_mpa


def rz10_from_mean_rz(mean_rz_um: float, rho_red_mm: float) -> float:
    """Equation (50) via exp/log: R_z10 = R_z * (10 / rho_red)^(1/3)."""
    return mean_rz_um * math.exp(math.log(10.0 / rho_red_mm) / 3.0)


def zr_from_rz10(rz10_um: float, c: float) -> float:
    """Equation (53) via exp/log: Z_R = (3 / R_z10)^C_ZR."""
    return math.exp(c * math.log(3.0 / rz10_um))


def close(a: float, b: float, tol: float = 1e-15) -> bool:
    return math.isfinite(a) and math.isfinite(b) and math.isclose(
        a, b, rel_tol=tol, abs_tol=tol
    )


def build_reference() -> dict:
    grid = []
    for sigma_hlim in STRENGTHS_MPA:
        c = c_zr(sigma_hlim)
        for rz10 in RZ10_UM:
            grid.append(
                {
                    "sigma_Hlim_MPa": sigma_hlim,
                    "Rz10_um": rz10,
                    "C_ZR": c,
                    "Z_R": zr_from_rz10(rz10, c),
                    "Z_R_static": 1.0,  # equation (57)
                }
            )

    pinion_rz = 6.0 * ASYMMETRIC_PINION_RA_UM
    gear_rz = 6.0 * ASYMMETRIC_GEAR_RA_UM
    pair_mean_rz = (pinion_rz + gear_rz) / 2.0
    asymmetric_rows = []
    for sigma_hlim in STRENGTHS_MPA:
        c = c_zr(sigma_hlim)
        for rho_red in ASYMMETRIC_RHO_RED_MM:
            rz10 = rz10_from_mean_rz(pair_mean_rz, rho_red)
            asymmetric_rows.append(
                {
                    "sigma_Hlim_MPa": sigma_hlim,
                    "rho_red_mm": rho_red,
                    "Rz10_um": rz10,
                    "C_ZR": c,
                    "Z_R": zr_from_rz10(rz10, c),
                    "Z_R_static": 1.0,
                }
            )

    checks = []

    def add_check(name: str, passed: bool, detail: object) -> None:
        checks.append({"name": name, "passed": bool(passed), "detail": detail})

    add_check(
        "lower_plateau_and_850_boundary",
        c_zr(600.0) == 0.15
        and c_zr(849.999) == 0.15
        and close(c_zr(850.0), 0.15)
        and close(c_zr(850.001), 0.32 - 0.0002 * 850.001),
        {
            "C_600": c_zr(600.0),
            "C_849.999": c_zr(849.999),
            "C_850": c_zr(850.0),
            "C_850.001": c_zr(850.001),
        },
    )
    add_check(
        "linear_range_and_1200_boundary",
        close(c_zr(1000.0), 0.12)
        and close(c_zr(1199.999), 0.32 - 0.0002 * 1199.999)
        and close(c_zr(1200.0), 0.08)
        and c_zr(1200.001) == 0.08
        and c_zr(1500.0) == 0.08,
        {
            "C_1000": c_zr(1000.0),
            "C_1199.999": c_zr(1199.999),
            "C_1200": c_zr(1200.0),
            "C_1200.001": c_zr(1200.001),
            "C_1500": c_zr(1500.0),
        },
    )
    add_check(
        "static_factor_is_unity",
        all(row["Z_R_static"] == 1.0 for row in grid)
        and all(row["Z_R_static"] == 1.0 for row in asymmetric_rows),
        "eq. (57): Z_L = Z_v = Z_R = 1.0",
    )
    add_check(
        "rz10_equal_reference_3_gives_ZR_unity",
        all(row["Z_R"] == 1.0 for row in grid if row["Rz10_um"] == 3.0),
        "Z_R=(3/3)^C=1 for every C when Rz10=3 um",
    )
    add_check(
        "asymmetric_mean_Rz_equation49",
        pinion_rz == 3.0 and gear_rz == 18.0 and pair_mean_rz == 10.5,
        {
            "pinion_Rz_um": pinion_rz,
            "gear_Rz_um": gear_rz,
            "pair_mean_Rz_um": pair_mean_rz,
        },
    )
    unit_rows = [
        row
        for row in asymmetric_rows
        if row["rho_red_mm"] == 10.0 and row["sigma_Hlim_MPa"] == 1000.0
    ]
    add_check(
        "unit_rho_red_10mm_preserves_Rz10_in_um",
        len(unit_rows) == 1 and close(unit_rows[0]["Rz10_um"], 10.5),
        {
            "rho_red_mm": 10.0,
            "pair_mean_Rz_um": 10.5,
            "Rz10_um": unit_rows[0]["Rz10_um"] if unit_rows else None,
        },
    )
    all_values = [
        row["C_ZR"]
        for row in grid + asymmetric_rows
    ] + [
        row["Z_R"]
        for row in grid + asymmetric_rows
    ] + [
        row["Rz10_um"]
        for row in asymmetric_rows
    ]
    add_check(
        "all_reference_values_finite_positive",
        all(math.isfinite(v) and v > 0.0 for v in all_values),
        f"{len(all_values)} values checked",
    )

    errors = [check["name"] for check in checks if not check["passed"]]
    return {
        "metadata": {
            "purpose": "Independent pure-arithmetic reference for ISO 6336-2:2019 roughness factor Z_R",
            "scope": "12.3.2.3 equations (49)-(56) and 12.3.3 equation (57); reference arithmetic only, not product execution",
            "standard": "ISO 6336-2:2019, PDF pages 36-38 / printed pages 28-30",
            "formulas": {
                "(49)": "Rz = (Rz1 + Rz2) / 2",
                "(50)": "Rz10 = Rz * (10 / rho_red)^(1/3)",
                "(51)": "rho_red = rho1 * rho2 / (rho1 + rho2)",
                "(52)": "rho1,2 = 0.5 * db1,2 * tan(alpha_wt)",
                "(53)": "Z_R = (3 / Rz10)^C_ZR",
                "(54)": "850 <= sigma_Hlim <= 1200 MPa: C_ZR = 0.32 - 0.0002 * sigma_Hlim",
                "(55)": "sigma_Hlim < 850 MPa: C_ZR = 0.15",
                "(56)": "sigma_Hlim > 1200 MPa: C_ZR = 0.08",
                "(57)": "static stress: Z_L = Z_v = Z_R = 1.0",
            },
            "pair_strength_rule": "sigma_Hlim for C_ZR is the value of the softer material of the mating pair, i.e. min(pinion.sigma_Hlim, gear.sigma_Hlim)",
            "roughness_unit": "Ra/Rz/Rz10 in um; rho_red in mm (numeric 10 in eq. (50) is 10 mm)",
            "strength_unit": "MPa (N/mm^2)",
            "computation_method": "Python standard library math.exp(math.log(...)) for Rz10 scaling and Z_R; no DLL and no C++ pow()",
            "strengths_MPa": STRENGTHS_MPA,
            "Rz10_um": RZ10_UM,
            "static_Z_R": 1.0,
        },
        "grid": grid,
        "asymmetric_two_wheel": {
            "description": "Asymmetric two-wheel check: eq. (49) averages the two wheels' Rz, then eq. (50) scales with rho_red; validates average-before-scale and um/mm units",
            "pinion_Ra_um": ASYMMETRIC_PINION_RA_UM,
            "gear_Ra_um": ASYMMETRIC_GEAR_RA_UM,
            "pinion_Rz_um": pinion_rz,
            "gear_Rz_um": gear_rz,
            "pair_mean_Rz_um": pair_mean_rz,
            "Ra_to_Rz_conversion": "Rz = 6 * Ra per footnote 2 to 12.3.2.3.1 (Ra = CLA = AA ~= Rz/6)",
            "rho_red_mm_values": ASYMMETRIC_RHO_RED_MM,
            "rows": asymmetric_rows,
        },
        "self_checks": checks,
        "errors": errors,
    }


def main() -> int:
    reference = build_reference()
    out_path = Path(__file__).resolve().with_name("reference.json")
    out_path.write_text(
        json.dumps(reference, indent=2, ensure_ascii=False, allow_nan=False) + "\n",
        encoding="utf-8",
    )
    passed = sum(1 for check in reference["self_checks"] if check["passed"])
    total = len(reference["self_checks"])
    print(
        f"reference rows: grid={len(reference['grid'])}, "
        f"asymmetric={len(reference['asymmetric_two_wheel']['rows'])}; "
        f"self-checks {passed}/{total}; errors={len(reference['errors'])}; "
        f"wrote={out_path.name}"
    )
    if reference["errors"]:
        print("FAILED checks: " + ", ".join(reference["errors"]), file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
