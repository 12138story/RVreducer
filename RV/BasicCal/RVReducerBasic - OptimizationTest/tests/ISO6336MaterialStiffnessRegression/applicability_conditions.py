"""Independent applicability-condition arithmetic and optional public DLL observation.

Scope
-----
* Independent condition algebra for ISO 6336-1:2019:
    - 6.2.6 / 6.3 (PDF 34 / printed 26): low-load definition and Method B/C
      applicability wording;
    - 6.4.2 (PDF 35 / printed 27): Method B assumptions and the speed criterion
      (v z1 / 100) * sqrt(u^2 / (1 + u^2)) < 3 m/s;
    - 6.5.1-6.5.3 (PDF 36-38 / printed 28-30): resonance ratio N, lower limit
      N_S Eq.(11)/(12), Eq.(6) resonance speed, and the range restrictions;
    - 7.5.3.5.1-7.5.3.5.2 (PDF 65 / printed 57), PDF 66 / printed 58 and
      Figure 13 (PDF 68 / printed 60): Eq.(59)/(60) behaviour, the
      ``with s/l < 0,3`` Figure 13 annotation, and missing-input conditions.
* Starting inputs are only the four existing valid 174-element inputs in
  ``tests/ISO6336Regression/example1.json``.  Two additional valid speed cases
  (target N=1 and N=1.3) and three valid offset cases (s/l=0.04, 0.30, 0.32)
  are derived by editing public input slots only.
* If ``--probe`` and ``--product`` are supplied, the public
  ``CalInvGearStress2(int[34], double[174], double[284])`` entry is called on
  both DLLs.  The probe snapshots ``ExistingObservedStiffness(double[25])`` and
  ``MaterialPropagationSnapshot(double[13])`` are read through exported
  functions only.  No private member is touched.
* The script is intentionally read-only with respect to product code and
  existing regression files.  It does not build, deploy, modify fsh/Method B
  numbers, implement Method A or Annex A, or check robustness/invalid inputs.
* Thresholds/conditions are recorded as directly decidable standard conditions,
  never as one overall applicability binary verdict.  A finite returned stress
  or f_sh value is not a standard-pass certificate.  Straight-gear singular
  geometry output slots are explicitly excluded from the finite-stress
  correspondence check and are never counted as passing, including when NaN.

Safe import note: the sibling ``run.py`` has an ``if __name__ == "__main__"``
guard, so it is loaded only for its fixture/loader helpers and constants.  The
``tests/ISO6336Regression/run.py`` module (which executes at import time) is
never imported.
"""

import argparse
import ctypes
import hashlib
import importlib.util
import json
import math
import sys
from pathlib import Path

sys.dont_write_bytecode = True

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
FIXTURE_PATH = REPO / "tests" / "ISO6336Regression" / "example1.json"

PDF_REFERENCE = r"C:\Users\Administrator\Desktop\机械设计ISO\ISO6336-1-2019.pdf"
PDF_SHA256 = "25cc74cdb264b7873d95300b18c288e4e3f002e1157addc9608d16d384e5c74a"

# Public input layout used by ConvertInputDataToInvObj / fixture builder.
GEAR1 = {
    "z": 0, "spiral": 1, "b": 2, "h_ax": 3, "x": 4, "cx": 5,
    "rho_f": 6, "angle": 10, "k": 11, "h_k": 12, "D_i": 13,
    "k_mn": 14, "E_sns": 15, "E_sni": 16, "d_y": 21,
    "cutter": 22, "h_aP0": 23, "rho_aP0": 24,
}
GEAR2_OFFSET = 31
COMMON_MN, COMMON_ALPHA, COMMON_BETA, COMMON_AW = 62, 63, 64, 65
COMMON_GEAR_TYPE, COMMON_NP, COMMON_DRIVING, COMMON_JBN, COMMON_N0 = 66, 67, 68, 69, 70
PHYS1, MFG1, PHYS2, MFG2 = 93, 101, 109, 117
APP_COMMON = 141
LOAD_TORQUE, LOAD_RPM, LOAD_LIFE = 161, 162, 163
ASM_TYPE, ASM_STIFF, ASM_DSH, ASM_OFFSET, ASM_SPAN, ASM_RESERVED = 164, 165, 166, 167, 168, 169

PROPAGATION_FIELDS = [
    "nE1", "N", "mred", "cp", "cga", "cgb", "Kv", "KHb", "KFb", "KHa", "KFa",
    "Ft", "b",
]

EXPLICIT_STEEL_CLASSES = {1, 2, 8, 9, 10, 11, 12, 13, 14}
MATERIAL_NAMES = {
    1: "St", 2: "St[Cast]", 3: "GTS[perl]", 4: "GGG[perl]", 5: "GGG[bai]",
    6: "GGG[ferr]", 7: "GG", 8: "V", 9: "V[Cast]", 10: "Eh", 11: "IF",
    12: "NTnitr", 13: "NVnitr", 14: "NVnitrcar",
}

FIGURE13_KP = {
    1: {"figure": "a", "stiffened": 0.48, "unstiffened": 0.80},
    2: {"figure": "b", "stiffened": -0.48, "unstiffened": -0.80},
    3: {"figure": "c", "stiffened": 1.33, "unstiffened": 1.33},
    4: {"figure": "d", "stiffened": -0.36, "unstiffened": -0.60},
    5: {"figure": "e", "stiffened": -0.60, "unstiffened": -1.00},
}


def load_run_module():
    """Load the sibling committed run.py without executing its main()."""
    name = "_iso6336_material_stiffness_run_for_applicability"
    spec = importlib.util.spec_from_file_location(name, HERE / "run.py")
    if spec is None or spec.loader is None:
        raise RuntimeError("Cannot load sibling run.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


RUN = load_run_module()


class ConditionError(Exception):
    pass


def close(a, b, rel_tol=1e-9, abs_tol=1e-9):
    return (
        isinstance(a, (int, float))
        and isinstance(b, (int, float))
        and math.isfinite(float(a))
        and math.isfinite(float(b))
        and math.isclose(float(a), float(b), rel_tol=rel_tol, abs_tol=abs_tol)
    )


def finite_number(value):
    return isinstance(value, (int, float)) and math.isfinite(float(value))


def sha256_bytes(data):
    return hashlib.sha256(data).hexdigest()


def sha256_json(value):
    return sha256_bytes(
        json.dumps(value, ensure_ascii=False, allow_nan=False,
                   separators=(",", ":")).encode("utf-8")
    )


def load_fixture():
    if not FIXTURE_PATH.is_file():
        raise ConditionError("Fixture missing: %s" % FIXTURE_PATH)
    raw_bytes = FIXTURE_PATH.read_bytes()
    fixture = json.loads(raw_bytes.decode("utf-8"))
    divide = [int(v) for v in fixture.get("divide", [])]
    if divide != RUN.EXPECTED_DIVIDE:
        raise ConditionError(
            "Fixture divide contract differs from public 34-element contract"
        )
    if RUN.load_divide() != divide:
        raise ConditionError("Template divide contract differs from fixture")
    cases = fixture.get("cases", {})
    required = ["baseline", "standard_tips", "measured_span", "strict_standard"]
    for name in required:
        if name not in cases:
            raise ConditionError("Fixture case missing: %s" % name)
        data = cases[name].get("input")
        if not isinstance(data, list) or len(data) != 174:
            raise ConditionError("Fixture case %s is not 174 floats" % name)
        if not all(finite_number(v) for v in data):
            raise ConditionError("Fixture case %s has non-finite input" % name)
    return fixture, sha256_bytes(raw_bytes), divide


def material_info(mat1, mat2):
    """Literal ISO 6336-1:2019 PDF84/printed76 ratios already in run.py."""
    m1 = int(round(float(mat1)))
    m2 = int(round(float(mat2)))
    pair = "%s/%s" % (
        MATERIAL_NAMES.get(m1, "M%d" % m1),
        MATERIAL_NAMES.get(m2, "M%d" % m2),
    )
    if m1 == 7 and m2 == 7:
        return {
            "mat1": m1, "mat2": m2, "pair": pair, "category": "GG_GG",
            "expected_literal_ratio": 0.59,
            "support_status": "supported_explicit_literal_ratio_0.59",
            "basis": "ISO 6336-1:2019 PDF84/printed76 Eq.(90)/(91) literal GG/GG",
        }
    if ((m1 == 7 and m2 in EXPLICIT_STEEL_CLASSES) or
            (m2 == 7 and m1 in EXPLICIT_STEEL_CLASSES)):
        return {
            "mat1": m1, "mat2": m2, "pair": pair, "category": "steel_GG",
            "expected_literal_ratio": 0.74,
            "support_status": "supported_explicit_literal_ratio_0.74",
            "basis": "ISO 6336-1:2019 PDF84/printed76 Eq.(90)/(91) literal steel/GG either order",
        }
    if m1 in EXPLICIT_STEEL_CLASSES and m2 in EXPLICIT_STEEL_CLASSES:
        return {
            "mat1": m1, "mat2": m2, "pair": pair, "category": "steel_steel",
            "expected_literal_ratio": 1.0,
            "support_status": "retained_steel_steel_unchanged",
            "basis": "steel/steel outside the literal other-than-steel clause; retained",
        }
    return {
        "mat1": m1, "mat2": m2, "pair": pair, "category": "uncovered",
        "expected_literal_ratio": 1.0,
        "support_status": "retained_uncovered_not_claimed_supported",
        "basis": (
            "GTS/GGG MaterialType 3..6 or other uncovered pair has no "
            "ISO6336-1 PDF84 literal ratio in this script; retained at 1.0"
        ),
    }


def gear_fields(data, offset):
    return {
        key: float(data[offset + slot]) for key, slot in GEAR1.items()
    }


def parse_public_input(data):
    if len(data) != 174:
        raise ConditionError("public input requires 174 values")
    if not all(finite_number(v) for v in data):
        raise ConditionError("public input is not entirely finite")
    g1 = gear_fields(data, 0)
    g2 = gear_fields(data, GEAR2_OFFSET)
    return {
        "g1": g1,
        "g2": g2,
        "common": {
            "mn": float(data[COMMON_MN]),
            "alpha_n_rad": float(data[COMMON_ALPHA]),
            "beta_rad_raw": float(data[COMMON_BETA]),
            "aw": float(data[COMMON_AW]),
            "gear_pair_type": float(data[COMMON_GEAR_TYPE]),
            "nP": float(data[COMMON_NP]),
            "driving": float(data[COMMON_DRIVING]),
            "j_bn": float(data[COMMON_JBN]),
            "n0_slot70": float(data[COMMON_N0]),
        },
        "materials": {
            "pinion": {
                "material_type_slot101": float(data[MFG1]),
                "E_MPa_slot93": float(data[PHYS1]),
                "nu_slot94": float(data[PHYS1 + 1]),
                "density_slot96": float(data[PHYS1 + 3]),
            },
            "gear": {
                "material_type_slot117": float(data[MFG2]),
                "E_MPa_slot109": float(data[PHYS2]),
                "nu_slot110": float(data[PHYS2 + 1]),
                "density_slot112": float(data[PHYS2 + 3]),
            },
        },
        "application": {
            "KA_slot141": float(data[APP_COMMON]),
            "Kgamma_slot142": float(data[APP_COMMON + 1]),
            "blank_pinion_slot129": float(data[129]),
            "blank_gear_slot137": float(data[137]),
        },
        "load": {
            "torque_Nm_slot161": float(data[LOAD_TORQUE]),
            "rpm_slot162": float(data[LOAD_RPM]),
            "life_slot163": float(data[LOAD_LIFE]),
        },
        "assembly": {
            "assemble_type_slot164": float(data[ASM_TYPE]),
            "is_shaft_stiffening_slot165": float(data[ASM_STIFF]),
            "d_sh_mm_slot166": float(data[ASM_DSH]),
            "offset_mm_slot167": float(data[ASM_OFFSET]),
            "span_mm_slot168": float(data[ASM_SPAN]),
            "reserved_slot169": float(data[ASM_RESERVED]),
        },
    }


def _safe_roll(diameter, base_diameter, is_tip):
    if not (finite_number(diameter) and finite_number(base_diameter)):
        return None
    if diameter <= 0 or base_diameter <= 0:
        return None
    if diameter < base_diameter:
        return None if is_tip else 0.0
    return math.sqrt((diameter - base_diameter) * (diameter + base_diameter)) / 2.0


def _nominal_dff(gear, d_mm, db_mm, mn, alpha_n_rad, alpha_t_rad, omega_deg):
    """Nominal public-geometry root form diameter expression (ISO 21771 rack).

    This is used only to check whether the active tip path is root-limited in
    the observation comparison.  The standard applicability conclusions do not
    depend on an undercut/root-envelope acceptance.  For a negative signed roll
    the nominal expression is not used; the condition is reported.
    """
    straight_height = gear["h_aP0"] - gear["rho_aP0"] * (1.0 - math.sin(alpha_n_rad))
    twice_roll = (
        d_mm * math.sin(alpha_t_rad)
        - 2.0 * mn * (straight_height - gear["x"]) / math.sin(alpha_t_rad)
    )
    if twice_roll < 0:
        return None, twice_roll
    return math.hypot(twice_roll, db_mm), twice_roll


def independent_conditions(data):
    """Compute standard condition algebra from public 174 inputs only.

    No DLL value is read here.  fsh value behaviour is intentionally only
    evaluated separately when an observed upstream F_m is supplied.
    """
    pub = parse_public_input(data)
    g1, g2, common = pub["g1"], pub["g2"], pub["common"]
    z1, z2 = g1["z"], g2["z"]
    if z1 <= 0 or z2 <= 0:
        raise ConditionError(
            "This applicability fixture set is limited to external positive z1,z2"
        )
    mn = common["mn"]
    alpha_n = common["alpha_n_rad"]
    beta = abs(common["beta_rad_raw"])
    aw = common["aw"]
    u = z2 / z1
    alpha_n_deg = math.degrees(alpha_n)
    alpha_t = math.atan(math.tan(alpha_n) / math.cos(beta))
    cos_beta = math.cos(beta)

    d1 = abs(z1) * mn / cos_beta
    d2 = abs(z2) * mn / cos_beta
    db1 = d1 * math.cos(alpha_t)
    db2 = d2 * math.cos(alpha_t)
    alpha_wt_arg = abs(z1 + z2) * (
        mn * math.cos(alpha_t) / (2.0 * aw * cos_beta)
    )
    if not (-1.0 <= alpha_wt_arg <= 1.0):
        raise ConditionError("acos argument outside [-1,1] for alpha_wt")
    alpha_wt = math.acos(alpha_wt_arg)

    da1 = d1 + 2.0 * (g1["h_ax"] * mn + g1["x"] * mn + g1["k_mn"])
    da2 = d2 + 2.0 * (g2["h_ax"] * mn + g2["x"] * mn + g2["k_mn"])
    d_Fa1 = da1 - 2.0 * g1["h_k"]
    d_Fa2 = da2 - 2.0 * g2["h_k"]
    h_fP1 = (g1["h_ax"] + g1["cx"]) * mn
    h_fP2 = (g2["h_ax"] + g2["cx"]) * mn
    df1 = d1 - 2.0 * (h_fP1 - g1["x"] * mn)
    df2 = d2 - 2.0 * (h_fP2 - g2["x"] * mn)

    pbt = (math.pi * mn / cos_beta) * math.cos(alpha_t)
    span = aw * math.sin(alpha_wt)
    tip1 = _safe_roll(d_Fa1, db1, True)
    tip2 = _safe_roll(d_Fa2, db2, True)
    if tip1 is None or tip2 is None:
        raise ConditionError("Non-finite tip roll for valid external fixture")
    dFf1, twice_roll1 = _nominal_dff(
        g1, d1, db1, mn, alpha_n, alpha_t, alpha_n_deg
    )
    dFf2, twice_roll2 = _nominal_dff(
        g2, d2, db2, mn, alpha_n, alpha_t, alpha_n_deg
    )
    root1 = _safe_roll(dFf1 if dFf1 is not None else df1, db1, False)
    root2 = _safe_roll(dFf2 if dFf2 is not None else df2, db2, False)
    if root1 is None or root2 is None:
        raise ConditionError("Non-finite root roll for valid external fixture")
    lower = max(root1, max(0.0, span - tip2))
    upper = min(tip1, min(span, span - root2))
    if not upper > lower:
        raise ConditionError("Active contact interval is empty for valid fixture")
    g_alpha = upper - lower
    xi_alpha = g_alpha / pbt
    g_alpha_tip_formula = (
        (math.sqrt(d_Fa1 * d_Fa1 - db1 * db1) +
         math.sqrt(d_Fa2 * d_Fa2 - db2 * db2)) / 2.0
        - aw * math.sin(alpha_wt)
    )
    root_limits_not_binding = close(
        g_alpha, g_alpha_tip_formula, rel_tol=1e-10, abs_tol=1e-10
    )

    beta_b = math.asin(math.sin(beta) * math.cos(alpha_n))
    zn1 = z1 / ((math.cos(beta_b) ** 2) * cos_beta)
    zn2 = u * zn1
    q_p = (
        RUN.C1 + RUN.C2 / zn1 + RUN.C3 / zn2
        + RUN.C4 * g1["x"] + RUN.C5 * g1["x"] / zn1
        + RUN.C6 * g2["x"] + RUN.C7 * g2["x"] / zn2
        + RUN.C8 * g1["x"] ** 2 + RUN.C9 * g2["x"] ** 2
    )
    c_thp = 1.0 / q_p
    C_B1 = (1.0 + 0.5 * (1.2 - (g1["h_ax"] + g1["cx"]))) * (
        1.0 - 0.02 * (20.0 - alpha_n_deg)
    )
    C_B2 = (1.0 + 0.5 * (1.2 - (g2["h_ax"] + g2["cx"]))) * (
        1.0 - 0.02 * (20.0 - alpha_n_deg)
    )
    C_B = 0.5 * (C_B1 + C_B2)

    mat_info = material_info(
        pub["materials"]["pinion"]["material_type_slot101"],
        pub["materials"]["gear"]["material_type_slot117"],
    )
    Ft = 2000.0 * pub["load"]["torque_Nm_slot161"] / d1 / common["nP"]
    b_eff = min(g1["b"], g2["b"])
    KA = pub["application"]["KA_slot141"]
    Kgamma = pub["application"]["Kgamma_slot142"]
    line_load = Ft * KA * Kgamma / b_eff
    low_factor = (line_load / 100.0) ** 0.25 if line_load < 100.0 else 1.0
    c_p_steel_baseline = c_thp * RUN.CM * RUN.CR_SOLID * C_B * cos_beta * low_factor
    c_p = c_p_steel_baseline * mat_info["expected_literal_ratio"]
    if xi_alpha >= 1.2 and beta < math.radians(30.0):
        c_gamaalpha = c_p * (0.75 * xi_alpha + 0.25)
        c_gamma_branch = "Xi_alpha>=1.2 and beta<30deg"
    else:
        c_gamaalpha = 0.9 * c_p * (0.75 * xi_alpha + 0.25)
        c_gamma_branch = "outside Xi_alpha>=1.2 and beta<30deg: 0.9 branch"
    c_gama_beta = 0.85 * c_gamaalpha

    dm1 = (da1 + df1) / 2.0
    dm2 = (da2 + df2) / 2.0
    rho1 = pub["materials"]["pinion"]["density_slot96"]
    rho2 = pub["materials"]["gear"]["density_slot112"]
    D_i1 = g1["D_i"]
    D_i2 = g2["D_i"]
    ratio1 = D_i1 / dm1
    ratio2 = D_i2 / dm2
    m1_equiv = (math.pi / 8.0) * rho1 * (1.0 - ratio1 ** 4) * dm1 ** 4 / (db1 ** 2)
    m2_equiv = (math.pi / 8.0) * rho2 * (1.0 - ratio2 ** 4) * dm2 ** 4 / (db2 ** 2)
    if common["gear_pair_type"] == 1.0:
        m_red = m1_equiv * m2_equiv / (m1_equiv + m2_equiv)
        mred_formula = "GearPairType=1: m1*m2/(m1+m2), m_i from public dm/db/D_i/density"
    else:
        m_red = None
        mred_formula = (
            "not computed: GearPairType=%.12g is not the external type-1 branch "
            "used by this fixture set" % common["gear_pair_type"]
        )
    if m_red is not None and m_red > 0:
        n_E1 = 30000.0 / (math.pi * z1) * math.sqrt(c_gamaalpha / m_red)
        rpm = pub["load"]["rpm_slot162"]
        N = rpm / n_E1
        NS = 0.5 + 0.35 * math.sqrt(line_load / 100.0) if line_load < 100.0 else 0.85
        NS_formula = (
            "Eq.(11) NS=0.5+0.35*sqrt((Ft*KA*Kgamma)/(100*b))"
            if line_load < 100.0 else "Eq.(12) NS=0.85 for line load >=100 N/mm"
        )
        if N <= NS:
            n_range = "subcritical_N_le_NS"
            range_text = "6.5.3 a) subcritical range, N <= NS"
        elif N <= 1.15:
            n_range = "main_resonance_NS_lt_N_le_1_15"
            range_text = (
                "6.5.3 b) main resonance range, NS < N <= 1.15; this field "
                "should be avoided and refined analysis by Method A is recommended"
            )
        elif N <= 1.5:
            n_range = "intermediate_1_15_lt_N_le_1_5"
            range_text = (
                "6.5.3 c) intermediate range, 1.15 < N <= 1.5; refined analysis "
                "by Method A is recommended"
            )
        else:
            n_range = "supercritical_N_gt_1_5"
            range_text = "6.5.3 d) supercritical range, N > 1.5"
    else:
        n_E1 = None
        N = None
        NS = None
        NS_formula = "not computed because independent m_red is unavailable"
        n_range = None
        range_text = "not classified"

    rpm = pub["load"]["rpm_slot162"]
    v = math.pi * d1 * rpm / 60000.0
    sqrt_factor = math.sqrt((u * u) / (1.0 + u * u))
    speed_value = (v * z1 / 100.0) * sqrt_factor

    return {
        "public_inputs": {
            "z1": z1, "z2": z2, "mn": mn,
            "alpha_n_deg": alpha_n_deg, "beta_deg": math.degrees(beta),
            "aw": aw, "b1": g1["b"], "b2": g2["b"], "b_eff": b_eff,
            "x1": g1["x"], "x2": g2["x"],
            "h_ax1": g1["h_ax"], "h_ax2": g2["h_ax"],
            "cx1": g1["cx"], "cx2": g2["cx"],
            "k_mn1": g1["k_mn"], "k_mn2": g2["k_mn"],
            "D_i1": D_i1, "D_i2": D_i2,
            "gear_pair_type": common["gear_pair_type"],
            "nP": common["nP"],
            "KA": KA, "Kgamma": Kgamma,
            "torque_Nm": pub["load"]["torque_Nm_slot161"],
            "rpm_slot162": pub["load"]["rpm_slot162"],
            "rpm_geometry_slot70": common["n0_slot70"],
            "materials": {
                "pinion": pub["materials"]["pinion"],
                "gear": pub["materials"]["gear"],
                "classification": mat_info,
            },
            "application": pub["application"],
            "assembly": pub["assembly"],
        },
        "geometry": {
            "alpha_t_rad": alpha_t,
            "alpha_wt_rad": alpha_wt,
            "d1_mm": d1, "d2_mm": d2,
            "db1_mm": db1, "db2_mm": db2,
            "da1_mm": da1, "da2_mm": da2,
            "d_Fa1_mm": d_Fa1, "d_Fa2_mm": d_Fa2,
            "df1_mm": df1, "df2_mm": df2,
            "d_Ff1_nominal_mm": dFf1, "d_Ff2_nominal_mm": dFf2,
            "twice_roll1_mm": twice_roll1, "twice_roll2_mm": twice_roll2,
            "span_mm": span, "pbt_mm": pbt,
            "g_alpha_active_mm": g_alpha,
            "g_alpha_tip_formula_mm": g_alpha_tip_formula,
            "root_limits_not_binding": root_limits_not_binding,
            "xi_alpha": xi_alpha,
            "beta_b_rad": beta_b, "zn1": zn1, "zn2": zn2, "u": u,
            "dm1_mm": dm1, "dm2_mm": dm2,
            "m1_equiv": m1_equiv, "m2_equiv": m2_equiv,
        },
        "stiffness_eq82_94": {
            "q_p": q_p, "c_thp": c_thp,
            "C_M": RUN.CM, "C_R": RUN.CR_SOLID,
            "C_B1": C_B1, "C_B2": C_B2, "C_B": C_B,
            "cos_beta": cos_beta,
            "low_load_factor": low_factor,
            "c_p_steel_baseline": c_p_steel_baseline,
            "material_ratio": mat_info["expected_literal_ratio"],
            "material_category": mat_info["category"],
            "c_p": c_p,
            "c_gamaalpha": c_gamaalpha,
            "c_gama_beta": c_gama_beta,
            "c_gamma_branch": c_gamma_branch,
            "m_red": m_red, "mred_formula": mred_formula,
            "nE1_rpm": n_E1,
            "nE1_formula": "Eq.(6) nE1 = 30000/(pi*z1) * sqrt(c_gamaalpha/m_red)",
        },
        "line_load_6_2_6": {
            "F_t_N": Ft, "b_mm": b_eff,
            "KA": KA, "Kgamma": Kgamma,
            "line_load_N_mm": line_load,
            "formula": "F_t=2000*T/d1/nP; line load = F_t*K_A*K_gamma/b",
            "below_100_N_mm": line_load < 100.0,
            "below_50_N_mm": line_load < 50.0,
        },
        "resonance": {
            "rpm_used_slot162": rpm,
            "rpm_geometry_slot70": common["n0_slot70"],
            "nE1_rpm": n_E1,
            "N": N,
            "NS": NS,
            "NS_formula": NS_formula,
            "range_per_6_5_3": n_range,
            "range_text": range_text,
            "N_is_approximately_1": (
                close(N, 1.0, rel_tol=1e-9, abs_tol=1e-9) if N is not None else None
            ),
        },
        "speed_criterion_6_4_2": {
            "pitch_line_speed_v_m_s": v,
            "z1": z1, "u": u,
            "sqrt_u2_over_1pu2": sqrt_factor,
            "value_m_s": speed_value,
            "less_than_3_m_s": speed_value < 3.0,
            "formula": "(v*z1/100)*sqrt(u^2/(1+u^2)); v=pi*d1*n/60000",
        },
    }


def current_fsh_behavior(data, ind, observed_fm=None):
    """Evaluate current Eq.(59)/(60) arithmetic only, not a standard-pass claim.

    F_m is accepted only from the observed snapshot upstream (or left None in
    independent-only mode).  K' selection follows the current product rule from
    the public assembly slots and Figure 13, with the Figure 13 footnote-a
    ratio recorded alongside; no fsh/Method B value or implementation is
    modified.
    """
    pub = parse_public_input(data)
    asm = pub["assembly"]
    d1 = ind["geometry"]["d1_mm"]
    b = ind["public_inputs"]["b_eff"]
    nP = pub["common"]["nP"]
    gear_type = pub["common"]["gear_pair_type"]
    d_sh = asm["d_sh_mm_slot166"]
    offset = asm["offset_mm_slot167"]
    span = asm["span_mm_slot168"]
    assemble_type = int(round(asm["assemble_type_slot164"]))
    stiff_flag = asm["is_shaft_stiffening_slot165"]
    ratio = d1 / d_sh if d_sh != 0 else math.nan
    effective_stiffening = bool(stiff_flag != 0.0 and ratio >= 1.15)
    if effective_stiffening:
        k_prime = FIGURE13_KP.get(assemble_type, {}).get("stiffened", -0.60)
    else:
        k_prime = FIGURE13_KP.get(assemble_type, {}).get("unstiffened", -1.00)
    # Current product branch mirrors Calf_sh: GearPairType<500 uses Eq.(59)
    # style B_x and b; >=500 uses the double-helical Eq.(60) style branch.
    tempk = 100.0 / nP
    if gear_type < 500.0:
        equation_used = "Eq.(59) current GearPairType<500 branch"
        b_star = 1.0 + 2.0 * (100.0 - tempk) / tempk
        temp_b = b
    else:
        equation_used = "Eq.(60) current GearPairType>=500 branch"
        b_star = 0.5 + (200.0 - tempk) / tempk
        temp_b = b / 2.0
    temp_value = (
        k_prime * offset * span / (d1 * d1) * (d1 / d_sh) ** 4
        if d_sh != 0 else math.nan
    )
    bracket = abs(b_star + temp_value - 0.3) + 0.3
    fsh_coefficient = (
        0.023 * bracket * (temp_b / d1) ** 2 if d1 != 0 else math.nan
    )
    if finite_number(observed_fm) and finite_number(b) and b != 0:
        f_sh = (
            observed_fm / b * 0.023 * bracket * (temp_b / d1) ** 2
        )
        f_m_source = (
            "observed upstream F_m=F_t*K_A*K_gamma*Kv from probe snapshots; "
            "f_sh itself is not exported by the specified probe"
        )
    else:
        f_sh = None
        f_m_source = (
            "not available: no observed F_m supplied (independent-only mode); "
            "f_sh value is not fabricated"
        )
    signed_s_over_l = offset / span if span != 0 else math.nan
    abs_s_over_l = abs(offset) / span if span != 0 else math.nan
    return {
        "standard_equation_quote_scope": (
            "ISO 6336-1:2019 7.5.3.5.2 PDF65/printed57 Eq.(59) for spur and "
            "single helical gears; Eq.(60) for double helical gears"
        ),
        "current_equation_branch": equation_used,
        "d1_mm": d1, "b_mm": b, "nP": nP, "gear_pair_type": gear_type,
        "d_sh_mm": d_sh, "offset_mm": offset, "span_mm": span,
        "s_over_l_signed": signed_s_over_l,
        "abs_s_over_l": abs_s_over_l,
        "figure13_stated_s_over_l_lt_0_3": (
            abs_s_over_l < 0.3 if finite_number(abs_s_over_l) else None
        ),
        "signed_s_over_l_lt_0_3": (
            signed_s_over_l < 0.3 if finite_number(signed_s_over_l) else None
        ),
        "d1_over_dsh": ratio,
        "d1_over_dsh_ge_1_15": ratio >= 1.15 if finite_number(ratio) else None,
        "assemble_type_slot164": asm["assemble_type_slot164"],
        "is_shaft_stiffening_slot165": stiff_flag,
        "current_rule_effective_stiffening": effective_stiffening,
        "current_rule_k_prime": k_prime,
        "figure13_k_prime_values": FIGURE13_KP,
        "current_rule_B_star_or_B_x": b_star,
        "current_formula_temp_value": temp_value,
        "current_formula_bracket_factor": bracket,
        "current_formula_f_sh_per_line_load_unit": fsh_coefficient,
        "current_formula_f_sh_coefficient_note": (
            "f_sh = (F_m/b) * this coefficient when F_m/b is in N/mm; "
            "coefficient recorded even when observed F_m is unavailable"
        ),
        "current_formula_f_sh_um": f_sh,
        "current_formula_f_sh_finite": (
            math.isfinite(f_sh) if finite_number(f_sh) else None
        ),
        "f_m_N": observed_fm if finite_number(observed_fm) else None,
        "f_m_source": f_m_source,
        "f_sh_observation_note": (
            "This is independent Eq.(59)/(60) behavior under the current public "
            "rule and observed F_m, not a DLL-exported fsh field and not a "
            "standard-pass certificate. Finiteness does not validate use outside "
            "the Figure 13/7.5.3.5.2 conditions."
        ),
    }


def standard_basis():
    """Original ISO 6336-1:2019 wording and directly decidable conditions."""
    return {
        "source_pdf_path": PDF_REFERENCE,
        "source_pdf_sha256_known": PDF_SHA256,
        "note": (
            "Page labels below were checked against the original PDF page "
            "rendering; page numbers in task shorthand are PDF 34-39 and 65/66/68."
        ),
        "clauses": {
            "6.2.6_and_6.3": {
                "pages": "PDF 34 / printed 26",
                "quotes": [
                    "Gears that are loaded with a line load of lower than (F_t * K_A * K_gamma) / b = 100 N/mm are typically defined as low loaded gears related to the internal dynamic factor. For gears that are loaded with a line load of lower than (F_t * K_A * K_gamma) / b = 50 N/mm, a particular risk of vibration can exist dependant on gear accuracy and pitch line speeds.",
                    "Method B or C represents one model for the calculation of dynamic factor. This model is not valid for low loaded gears and values of K_v-B or K_v-C >= 2 might be calculated. When cases exist where K_v-B or K_v-C > 2, the problem becomes significantly more complex as the possibility of tooth flank separation exists and the interaction with the entire dynamic system of stiffness and damping is highly influential.",
                    "If the gears are operated outside of their resonance condition and the calculated dynamic factor is K_v-B or K_v-C > 2, the dynamic factor shall be set to K_v-B or K_v-C = 2. This value shall be used for load capacity calculations according to the ISO 6336 series, due to the described restrictions of the calculation model.",
                    "If the gears are operated within their resonance area (N = 1) and the calculated dynamic factor is K_v-B or K_v-C > 2, the restriction recommended in 6.5.2 b) is valid: 'Operation in this range should generally be avoided, ...', and a specific or more detailed analysis according to Method A should be performed to establish an appropriate dynamic factor, K_v. This factor shall be used in the ISO 6336 (all parts) calculations.",
                    "If the calculated value of K_v is less than 1,0, the value 1,0 shall be used for K_v.",
                ],
            },
            "6.4.2": {
                "pages": "PDF 35 / printed 27",
                "quotes": [
                    "For this method the simplifying assumption is made that the gear pair consists of an elementary single mass and the spring system comprising the combined masses of pinion and wheel, the stiffness being the mesh stiffness of the contacting teeth. It is also assumed that each gear pair functions as a single stage gear pair, i.e. the influence of other stages in a multiple stage gear system is ignored. This assumption is permissible if the torsional stiffness of the shafts connecting the wheel of one stage with the pinion of the next is relatively low.",
                    "In accordance with this assumption, loads due to torsional vibration of the shafts and coupled masses are not covered by K_v. These latter loads should be included with other externally applied loads (e.g. with the application factor).",
                    "It is further assumed, in the evaluation of dynamic factors by Method B, that damping at the gear mesh has an average value. (Other sources of damping such as friction at component interfaces, hysteresis, bearings, couplings, etc., are not taken into consideration.) Because of these additional sources of damping, the actual dynamic tooth loads are normally somewhat smaller than those calculated by this method. This does not apply in the range of main resonance (see 6.5.5).",
                    "Calculation of K_v by this method is not recommended when the value (v z_1 / 100) sqrt(u^2 / (1 + u^2)) is less than 3 m/s. Method C is sufficiently accurate for all cases in this range.",
                ],
            },
            "6.5.1_to_6.5.3": {
                "pages": "PDF 36-39 / printed 28-31",
                "formulas": {
                    "Eq(6)": "n_E1 = (30000 / (pi * z1)) * sqrt(c_gamma_alpha / m_red)",
                    "Eq(9)": "N = n1 / n_E1 = n1 * pi * z1 / 30000 * sqrt(m_red / c_gamma_alpha)",
                    "Eq(10)": "N_S < N <= 1,15",
                    "Eq(11)": "N_S = 0,5 + 0,35 * sqrt((F_t * K_A * K_gamma) / (100 * b)), when (F_t * K_A * K_gamma) / b < 100 N/mm",
                    "Eq(12)": "N_S = 0,85, when (F_t * K_A * K_gamma) / b >= 100 N/mm",
                },
                "quotes": [
                    "According to the preconditions and assumptions given in 6.4.2, Method B is suited for all types of transmission (spur and helical gearing with any basic rack profile and any gear tolerance class) and, in principle, for all operating conditions. However, there are restrictions for certain fields of application and operation which will be noted in each case and should be taken into account.",
                    "Operation in this range should generally be avoided, especially for spur gears with unmodified tooth profiles, or helical gears of tolerance class 6 or coarser as specified in ISO 1328-1:2013.",
                    "If a specific transmission design does not align with the simplifications of Method B as described in 6.4.2, then Method A should be used. A method for deriving approximate values is specified for the following cases, see 6.5.8: a) two neighbouring gears rigidly joined together; b) one big wheel driven by two pinions; c) simple planetary gears; d) idler gears.",
                    "a) Subcritical range, N <= N_S (see 6.5.4).",
                    "b) Main resonance range, N_S < N <= 1,15 (see 6.5.5). This field should be avoided. Refined analysis by Method A is recommended for K_v.",
                    "c) Intermediate range, 1,15 < N <= 1,5 (see 6.5.7). Refined analysis by Method A is recommended.",
                    "d) Supercritical range, N > 1,5 (see 6.5.6).",
                ],
            },
            "7.5.3.5.1_and_7.5.3.5.2": {
                "pages": "PDF 65 / printed 57; PDF 66 / printed 58",
                "quotes": [
                    "The value f_sh takes into account the components of equivalent misalignment resulting from bending and twisting of the pinion and pinion shaft, and its value may be determined as follows. For additional methods to determine f_sh, Annex A shall apply.",
                    "The following calculation is sufficiently accurate for many common designs. Formulae (59) and (60) are based on the following conventions. The bending component is the result of the slope of the shaft deflection in the middle of the gearface multiplied with the facewidth b, where F_m is the load assumed to be acting in the middle of the gear face. The torsional component is calculated for a solid cylinder of diameter d1, with the load distributed evenly over the face width. In reality, a smaller diameter is determinant; also, the load is not evenly distributed; however, the inaccuracies in the assumptions tend to balance each other out. The formula is valid when the elastic modulus and Poisson's ratio of the material are those of steel. Based on practical experience, Formulae (59) and (60) also include a constant empirical term. Concerning hollow shafts, the deflection component f_sh, derived from either of these formulae, is sufficiently accurate, provided that the bore diameter does not exceed 0,5 d_sh.",
                    "For both spur and single helical gears: f_sh = (F_m / b) * k_unit * [abs(B* + K' * (l*s/d1^2) * (d1/d_sh)^4 - 0,3) + 0,3] * (b/d1)^2, with B* equal to 1 if the total power is transmitted through a single engagement, and k_unit = 0,023 mm*um/N.",
                    "For double helical gears: f_sh = (F_m / b) * 2 * k_unit * [abs(B* + K' * (l*s/d1^2) * (d1/d_sh)^4 - 0,3) + 0,3] * (b_B/d1)^2, with B* equal to 1,5 if the total power is transferred by a single engagement, and k_unit = 0,023 mm*um/N.",
                    "If there is more than one power path, then only k % of the input is through one gear mesh ... B* = 1 + 2 (100 - k)/k for spur and single helical gears; B* = 0,5 + (200 - k)/k for double helical gears.",
                    "The constant, K', makes allowances for the position of the pinion in relation to the torqued end. It can be taken from Figure 13.",
                    "A comprehensive analysis is recommended for other arrangements or where the values for s/l exceed those specified in Figure 13, and also where there are additional shaft loads, e.g. from belt pulleys or chain wheels.",
                ],
            },
            "Figure_13": {
                "pages": "PDF 68 / printed 60",
                "curve_condition": "(with s/l < 0,3) appears with each K' selection a) to e)",
                "k_prime_values": FIGURE13_KP,
                "quotes": [
                    "a) K'=0,48 with stiffening and K'=0,8 without stiffening (with s/l < 0,3)",
                    "b) K'=-0,48 with stiffening and K'=-0,8 without stiffening (with s/l < 0,3)",
                    "c) K'=1,33 with stiffening and K'=1,33 without stiffening (with s/l < 0,3)",
                    "d) K'=-0,36 with stiffening and K'=-0,6 without stiffening (with s/l < 0,3)",
                    "e) K'=-0,6 with stiffening and K'=-1,0 without stiffening (with s/l < 0,3)",
                    "When d1/dsh >= 1,15, stiffening is assumed; when d1/dsh < 1,15, stiffening is not assumed. For the selection of the factor K' it is assumed that scarcely any or no stiffening at all is to be expected when a pinion slides on a shaft and feather key or a similar fitting, nor when normally shrink fitted.",
                ],
            },
        },
    }


def build_case_descriptors(fixture):
    cases = fixture["cases"]
    descriptors = []
    for name in ["baseline", "standard_tips", "measured_span", "strict_standard"]:
        data = [float(v) for v in cases[name]["input"]]
        descriptors.append({
            "case_id": name,
            "base_fixture_case": name,
            "derivation": {
                "kind": "existing_fixture_unchanged",
                "source": "tests/ISO6336Regression/example1.json",
                "changes": {},
            },
            "input": data,
        })

    strict = [float(v) for v in cases["strict_standard"]["input"]]
    strict_ind = independent_conditions(strict)
    nE1_ind = strict_ind["stiffness_eq82_94"]["nE1_rpm"]
    if not finite_number(nE1_ind) or nE1_ind <= 0:
        raise ConditionError("Cannot derive speed cases: independent nE1 invalid")
    for target_N, label in [(1.0, "1"), (1.3, "1p3")]:
        rpm = target_N * nE1_ind
        data = list(strict)
        old_70, old_162 = data[COMMON_N0], data[LOAD_RPM]
        data[COMMON_N0] = rpm
        data[LOAD_RPM] = rpm
        descriptors.append({
            "case_id": "strict_standard_N_%s" % label,
            "base_fixture_case": "strict_standard",
            "derivation": {
                "kind": "derived_target_N",
                "source": "tests/ISO6336Regression/example1.json:strict_standard",
                "target_N": target_N,
                "nE1_independent_rpm": nE1_ind,
                "changed_public_slots": {
                    "70": {"before": old_70, "after": rpm, "role": "common n0"},
                    "162": {"before": old_162, "after": rpm, "role": "load-case pinion rpm"},
                },
                "rule": (
                    "Set rpm in public slots 70 and 162 to target_N times independent "
                    "Eq.(6) n_E1 from the strict_standard public inputs; all other "
                    "valid public inputs remain unchanged. This is a legal finite "
                    "speed condition, not a malformed/robustness input."
                ),
            },
            "input": data,
        })

    span = strict[ASM_SPAN]
    if not finite_number(span) or span == 0:
        raise ConditionError("strict_standard span slot 168 is invalid")
    for ratio, label in [(0.04, "0p04"), (0.30, "0p30"), (0.32, "0p32")]:
        offset = ratio * span
        data = list(strict)
        old_offset = data[ASM_OFFSET]
        data[ASM_OFFSET] = offset
        descriptors.append({
            "case_id": "strict_standard_s_over_l_%s" % label,
            "base_fixture_case": "strict_standard",
            "derivation": {
                "kind": "derived_s_over_l",
                "source": "tests/ISO6336Regression/example1.json:strict_standard",
                "target_s_over_l": ratio,
                "target_abs_s_over_l": abs(ratio),
                "span_mm_slot168": span,
                "offset_mm_slot167": offset,
                "changed_public_slots": {
                    "167": {"before": old_offset, "after": offset, "role": "assembly offset s"},
                },
                "valid_geometry_note": (
                    "Only public assembly offset slot 167 changes; all other finite "
                    "valid inputs remain from strict_standard. s/l=0.30 is exactly "
                    "the strict boundary of 'with s/l < 0,3'; s/l=0.32 exceeds the "
                    "Figure 13 stated condition. The large offset is a legal finite "
                    "geometry condition outside the formula's condition, not a bad/"
                    "malformed input, and no robustness conclusion is drawn."
                ),
            },
            "input": data,
        })
    return descriptors


def make_result_checks(checks, errors, case_id, name, ok, observed=None,
                       expected=None, detail="", severity="error"):
    entry = {"case": case_id, "name": name, "ok": bool(ok)}
    if observed is not None:
        entry["observed"] = observed
    if expected is not None:
        entry["expected"] = expected
    if detail:
        entry["detail"] = detail
    checks.append(entry)
    if not ok and severity == "error":
        errors.append({
            "case": case_id, "kind": "check_failed", "name": name,
            "detail": detail or "observed does not match independent condition",
            "observed": observed, "expected": expected,
        })


def snapshot_consistency_checks(case_id, data, ind, obs25, snap13, checks,
                                errors):
    if len(obs25) != 25 or len(snap13) != 13:
        make_result_checks(
            checks, errors, case_id, "snapshot_lengths",
            False, observed=[len(obs25), len(snap13)], expected=[25, 13]
        )
        return
    make_result_checks(
        checks, errors, case_id, "snapshot_25_all_finite",
        all(finite_number(v) for v in obs25),
        detail="ExistingObservedStiffness 25 fields must be finite",
    )
    make_result_checks(
        checks, errors, case_id, "snapshot_13_all_finite",
        all(finite_number(v) for v in snap13),
        detail="MaterialPropagationSnapshot 13 fields must be finite",
    )
    pub = ind["public_inputs"]
    geo = ind["geometry"]
    stiff = ind["stiffness_eq82_94"]
    line = ind["line_load_6_2_6"]
    obs = dict(RUN.observer_dict(obs25))
    prop = dict(zip(PROPAGATION_FIELDS, snap13))

    comparisons = [
        ("K_A", obs.get("K_A"), pub["KA"], 1e-10),
        ("K_gamma", obs.get("K_gamma"), pub["Kgamma"], 1e-10),
        ("F_t", obs.get("F_t"), line["F_t_N"], 1e-9),
        ("b", obs.get("b"), pub["b_eff"], 1e-10),
        ("x1", obs.get("x1"), pub["x1"], 1e-10),
        ("x2", obs.get("x2"), pub["x2"], 1e-10),
        ("beta", obs.get("beta"), math.radians(pub["beta_deg"]), 1e-10),
        ("zn1", obs.get("zn1"), geo["zn1"], 1e-9),
        ("zn2", obs.get("zn2"), geo["zn2"], 1e-9),
        ("q_p", obs.get("q_p"), stiff["q_p"], 1e-9),
        ("c_thp", obs.get("c_thp"), stiff["c_thp"], 1e-9),
        ("C_M", obs.get("C_M"), stiff["C_M"], 1e-10),
        ("C_R", obs.get("C_R"), stiff["C_R"], 1e-10),
        ("C_B", obs.get("C_B"), stiff["C_B"], 1e-9),
        ("Xi_alpha", obs.get("Xi_alpha"), geo["xi_alpha"], 1e-8),
        ("c_p", obs.get("c_p"), stiff["c_p"], 1e-9),
        ("c_gamaalpha", obs.get("c_gamaalpha"), stiff["c_gamaalpha"], 1e-9),
        ("c_gama_beta", obs.get("c_gama_beta"), stiff["c_gama_beta"], 1e-9),
        ("prop_nE1", prop.get("nE1"), stiff["nE1_rpm"], 1e-8),
        ("prop_N", prop.get("N"), ind["resonance"]["N"], 1e-8),
        ("prop_mred", prop.get("mred"), stiff["m_red"], 1e-9),
        ("prop_cp", prop.get("cp"), stiff["c_p"], 1e-9),
        ("prop_cga", prop.get("cga"), stiff["c_gamaalpha"], 1e-9),
        ("prop_cgb", prop.get("cgb"), stiff["c_gama_beta"], 1e-9),
        ("prop_Ft", prop.get("Ft"), line["F_t_N"], 1e-9),
        ("prop_b", prop.get("b"), pub["b_eff"], 1e-10),
    ]
    for name, observed_value, expected_value, tol in comparisons:
        make_result_checks(
            checks, errors, case_id, "observed_matches_independent_%s" % name,
            close(observed_value, expected_value, rel_tol=tol, abs_tol=tol),
            observed=observed_value, expected=expected_value,
            detail="Independent expected from public inputs only; tolerance rel=abs=%g" % tol,
        )
    # Cross-snapshot agreement.
    cross = [
        ("cp", obs.get("c_p"), prop.get("cp")),
        ("cga", obs.get("c_gamaalpha"), prop.get("cga")),
        ("cgb", obs.get("c_gama_beta"), prop.get("cgb")),
        ("Kv", obs.get("K_v"), prop.get("Kv")),
        ("Ft", obs.get("F_t"), prop.get("Ft")),
        ("b", obs.get("b"), prop.get("b")),
    ]
    for name, a, b in cross:
        make_result_checks(
            checks, errors, case_id, "two_snapshots_agree_%s" % name,
            close(a, b, rel_tol=1e-12, abs_tol=1e-12),
            observed=a, expected=b,
            detail="ExistingObservedStiffness vs MaterialPropagationSnapshot",
        )
    rpm = pub["rpm_slot162"]
    make_result_checks(
        checks, errors, case_id, "snapshot_N_consistent_with_rpm_over_nE1",
        close(prop.get("N"), rpm / prop.get("nE1"), rel_tol=1e-12, abs_tol=1e-12)
        if finite_number(prop.get("nE1")) and prop.get("nE1") != 0 else False,
        observed=prop.get("N"),
        expected=(rpm / prop.get("nE1") if finite_number(prop.get("nE1")) and prop.get("nE1") != 0 else None),
        detail="Snapshot internal relation N = rpm_slot162 / nE1",
    )
    return obs, prop


def compare_probe_product(case_id, probe_out, product_out, divide, checks,
                          errors):
    if len(probe_out) != 284 or len(product_out) != 284:
        make_result_checks(
            checks, errors, case_id, "probe_product_output_lengths",
            False, observed=[len(probe_out), len(product_out)],
            expected=[284, 284],
        )
        return {
            "status": "failed_length",
            "excluded_singular_geometry_slots": sorted(RUN.EXCLUDED_SPUR_GEOMETRY),
            "non_excluded_indices_count": 0,
            "compared_non_excluded_count": 0,
            "mismatch_indices": [],
            "nonfinite_non_excluded": [],
            "max_abs_diff": None,
            "note": "Finite stress comparison is correspondence only, not applicability/strength acceptance.",
        }
    excluded = set(RUN.EXCLUDED_SPUR_GEOMETRY)
    mismatch = []
    nonfinite = []
    excluded_values = {}
    max_abs_diff = 0.0
    compared = 0
    for index in range(284):
        a, b = probe_out[index], product_out[index]
        if index in excluded:
            excluded_values[str(index)] = {
                "probe": a if finite_number(a) else str(a),
                "product": b if finite_number(b) else str(b),
                "probe_finite": finite_number(a),
                "product_finite": finite_number(b),
            }
            continue
        compared += 1
        if not (finite_number(a) and finite_number(b)):
            nonfinite.append({
                "index": index,
                "probe_finite": finite_number(a),
                "product_finite": finite_number(b),
            })
            continue
        diff = abs(a - b)
        max_abs_diff = max(max_abs_diff, diff)
        if not close(a, b, rel_tol=1e-12, abs_tol=1e-12):
            mismatch.append({
                "index": index, "probe": a, "product": b, "abs_diff": diff,
            })
    key_probe = RUN.extract_stress(probe_out, divide)
    key_product = RUN.extract_stress(product_out, divide)
    key_finite_probe = {k: finite_number(v) for k, v in key_probe.items()}
    key_finite_product = {k: finite_number(v) for k, v in key_product.items()}
    make_result_checks(
        checks, errors, case_id, "probe_product_nonfinite_outside_excluded",
        len(nonfinite) == 0,
        observed=nonfinite[:20], expected="no non-finite at non-excluded indices",
        detail="Excluded singular geometry slots are never counted as passing; non-finite anywhere else is an error.",
    )
    make_result_checks(
        checks, errors, case_id, "probe_product_finite_stress_correspondence",
        len(mismatch) == 0 and all(key_finite_probe.values()) and
        all(key_finite_product.values()),
        observed={
            "mismatch_count": len(mismatch),
            "first_mismatches": mismatch[:10],
            "key_stresses_finite_probe": key_finite_probe,
            "key_stresses_finite_product": key_finite_product,
        },
        expected={
            "mismatch_count": 0,
            "all_key_stresses_finite": True,
            "tolerance": "1e-12 rel/abs",
        },
        detail=(
            "Finite probe/product stress comparison is correspondence only; it is "
            "not an applicability or strength acceptance certificate."
        ),
    )
    return {
        "status": "checked",
        "scope": (
            "Probe vs product finite public 284-output correspondence only; "
            "NOT an applicability/strength pass."
        ),
        "excluded_singular_geometry_slots": sorted(excluded),
        "excluded_singular_geometry_slot_values": excluded_values,
        "excluded_note": (
            "The beta=0 singular-tooth geometry slot set {9,53,54,151,195,196} is "
            "explicitly excluded from finite-pass counting for every case, even "
            "when a helical case's value happens to be finite; NaN at these slots "
            "is never counted as passing."
        ),
        "non_excluded_indices_count": len(probe_out) - len(excluded),
        "compared_non_excluded_count": compared,
        "mismatch_indices": [m["index"] for m in mismatch],
        "first_mismatches": mismatch[:20],
        "nonfinite_non_excluded": nonfinite[:20],
        "max_abs_diff": max_abs_diff if compared else None,
        "key_stresses_probe": key_probe,
        "key_stresses_product": key_product,
        "probe_outputs_284": probe_out,
        "product_outputs_284": product_out,
        "note": (
            "Finite stresses and equality between probe and product are "
            "correspondence evidence only; thresholds below are not replaced by "
            "this check and finite values are not standard-pass proof."
        ),
    }


def build_judgment(case_id, desc, ind, obs=None, prop=None):
    pub = ind["public_inputs"]
    line = ind["line_load_6_2_6"]
    speed = ind["speed_criterion_6_4_2"]
    res = ind["resonance"]
    assembly = pub["assembly"]

    observed_available = obs is not None and prop is not None
    if observed_available:
        observed_line_load = (
            obs["F_t"] * obs["K_A"] * obs["K_gamma"] / obs["b"]
            if finite_number(obs.get("F_t")) and finite_number(obs.get("K_A")) and
            finite_number(obs.get("K_gamma")) and finite_number(obs.get("b")) and
            obs.get("b") not in (None, 0)
            else None
        )
        line_load_for_flag = (
            observed_line_load if finite_number(observed_line_load)
            else line["line_load_N_mm"]
        )
        line_source = (
            "observed ExistingObservedStiffness F_t*K_A*K_gamma/b"
            if finite_number(observed_line_load)
            else "independent public-input line load (observed unavailable)"
        )
        N_for_flag = prop.get("N") if finite_number(prop.get("N")) else res["N"]
        NS_for_flag = (
            0.5 + 0.35 * math.sqrt(line_load_for_flag / 100.0)
            if finite_number(line_load_for_flag) and line_load_for_flag < 100.0
            else (0.85 if finite_number(line_load_for_flag) else None)
        )
        N_source = (
            "observed MaterialPropagationSnapshot N"
            if finite_number(prop.get("N"))
            else "independent public-input N"
        )
    else:
        observed_line_load = None
        line_load_for_flag = line["line_load_N_mm"]
        line_source = "independent public-input line load"
        N_for_flag = res["N"]
        NS_for_flag = res["NS"]
        N_source = "independent public-input N"

    if N_for_flag is not None and NS_for_flag is not None:
        if N_for_flag <= NS_for_flag:
            range_for_flag = "subcritical_N_le_NS"
        elif N_for_flag <= 1.15:
            range_for_flag = "main_resonance_NS_lt_N_le_1_15"
        elif N_for_flag <= 1.5:
            range_for_flag = "intermediate_1_15_lt_N_le_1_5"
        else:
            range_for_flag = "supercritical_N_gt_1_5"
    else:
        range_for_flag = None

    if observed_available:
        kv_for_flag = prop.get("Kv")
        N_for_trigger = prop.get("N")
        n_approx_1 = (
            close(N_for_trigger, 1.0, rel_tol=1e-9, abs_tol=1e-9)
            if finite_number(N_for_trigger) else False
        )
        trigger_6_2_6 = {
            "evaluated_with_observed_snapshot": True,
            "N_value": N_for_trigger,
            "N_equals_1_with_numeric_tolerance_1e-9": n_approx_1,
            "Kv_value": kv_for_flag,
            "Kv_gt_2": (
                kv_for_flag > 2.0 if finite_number(kv_for_flag) else None
            ),
            "both_conditions_met": bool(
                n_approx_1 and finite_number(kv_for_flag) and kv_for_flag > 2.0
            ),
            "note": (
                "N=1 is the standard wording; the 1e-9 equality tolerance is only "
                "a numerical case-identification aid, not a standard threshold. "
                "The result records the original wording; no Method A is run."
            ),
        }
    else:
        trigger_6_2_6 = {
            "evaluated_with_observed_snapshot": False,
            "status": "requires observed N and Kv; not evaluated in independent-only mode",
        }

    offset = pub["assembly"]["offset_mm_slot167"]
    span = pub["assembly"]["span_mm_slot168"]
    signed_sl = offset / span if span != 0 else None
    abs_sl = abs(offset) / span if span != 0 else None
    figure13_within = (
        abs_sl < 0.3 if finite_number(abs_sl) else None
    )

    return {
        "overall_standard_applicability_binary_acceptance": "not_assigned",
        "interpretation": (
            "Only conditions the standard can directly decide from the "
            "available public inputs (and, where noted, observed snapshot values) "
            "are flagged below. No threshold or finite-output check is an overall "
            "Method B / fsh applicability pass."
        ),
        "directly_decidable_conditions": {
            "6_2_6_low_load_100_N_mm": {
                "directly_decidable": True,
                "source_of_value": line_source,
                "line_load_N_mm": line_load_for_flag,
                "below_100_N_mm": line_load_for_flag < 100.0,
                "standard_statement": (
                    "Line load lower than (F_t*K_A*K_gamma)/b=100 N/mm is "
                    "typically defined as low loaded related to internal dynamic factor."
                ),
                "note": (
                    "Definition flag only; not a binary statement that Method B "
                    "as a whole is valid/invalid or that all requirements are met."
                ),
            },
            "6_2_6_low_load_50_N_mm": {
                "directly_decidable": True,
                "source_of_value": line_source,
                "line_load_N_mm": line_load_for_flag,
                "below_50_N_mm": line_load_for_flag < 50.0,
                "standard_statement": (
                    "For line load lower than (F_t*K_A*K_gamma)/b=50 N/mm, a "
                    "particular risk of vibration can exist dependant on gear "
                    "accuracy and pitch line speeds."
                ),
            },
            "6_4_2_speed_criterion": {
                "directly_decidable": True,
                "source_of_value": "independent public-input geometry/kinematics",
                "pitch_line_speed_v_m_s": speed["pitch_line_speed_v_m_s"],
                "z1": speed["z1"], "u": speed["u"],
                "sqrt_u2_over_1pu2": speed["sqrt_u2_over_1pu2"],
                "value_m_s": speed["value_m_s"],
                "less_than_3_m_s": speed["less_than_3_m_s"],
                "standard_statement": (
                    "Calculation of K_v by this method is not recommended when "
                    "(v z1/100)*sqrt(u^2/(1+u^2)) is less than 3 m/s; Method C "
                    "is sufficiently accurate for all cases in this range."
                ),
                "note": (
                    "The sqrt is part of the original formula. 'not recommended' "
                    "is not 'shall not'; flag is not overall acceptance."
                ),
            },
            "6_5_3_resonance_range": {
                "directly_decidable": True,
                "source_of_value": {
                    "N": N_source,
                    "NS": "independent Eq.(11)/(12) from line load",
                },
                "N": N_for_flag,
                "NS": NS_for_flag,
                "range": range_for_flag,
                "standard_range_text": (
                    "N <= NS subcritical; NS < N <= 1.15 main resonance; "
                    "1.15 < N <= 1.5 intermediate; N > 1.5 supercritical"
                ),
                "note": (
                    "Range classification and original should/recommended wording "
                    "only; no Method A is implemented. NS is not an exported field "
                    "of MaterialPropagationSnapshot; it is computed by Eq.(11)/(12)."
                ),
            },
            "6_2_6_resonance_N1_and_Kv_gt_2": trigger_6_2_6,
            "Figure_13_s_over_l": {
                "directly_decidable": True,
                "source_of_value": "public assembly slots 167 offset and 168 span",
                "offset_mm": offset, "span_mm": span,
                "s_over_l_signed": signed_sl,
                "abs_s_over_l": abs_sl,
                "signed_s_over_l_lt_0_3": (
                    signed_sl < 0.3 if finite_number(signed_sl) else None
                ),
                "abs_s_over_l_lt_0_3": figure13_within,
                "figure13_label_strict_distance_condition_met": figure13_within,
                "overall_applicability_after_7_5_1_f_exception": "not_assigned; suitable helix correction requires evidence",
                "standard_statement": (
                    "Figure 13 labels each K' selection (a-e) with "
                    "'(with s/l < 0,3)'; PDF66/printed58 recommends a comprehensive "
                    "analysis where s/l exceed those specified in Figure 13. "
                    "7.5.1 f) PDF58/printed50 also states 0<=s/l<=0.3 for central "
                    "configuration and an exception if suitable helix correction is used."
                ),
                "note": (
                    "Recorded both signed s/l (used in the current TempValue "
                    "product offset*span) and abs(s)/l (geometric Figure 13 "
                    "distance ratio); for this fixture offsets are non-negative. "
                    "At s/l=0.30 the strict '<0.3' boundary is not met; at "
                    "s/l=0.32 it is outside. Both remain legal finite geometry; "
                    "finite f_sh/stress values are not a standard-pass certificate. "
                    "These flags only evaluate the Figure13 strict label, not the "
                    "7.5.1 f) inclusive boundary or suitable-helix-correction exception. "
                    "A helix-type enum alone does not verify suitable correction."
                ),
            },
            "Figure_13_footnote_a_d1_over_dsh": {
                "directly_decidable": True,
                "d1_over_dsh": (
                    ind["geometry"]["d1_mm"] / pub["assembly"]["d_sh_mm_slot166"]
                    if pub["assembly"]["d_sh_mm_slot166"] else None
                ),
                "d1_over_dsh_ge_1_15": (
                    ind["geometry"]["d1_mm"] / pub["assembly"]["d_sh_mm_slot166"] >= 1.15
                    if pub["assembly"]["d_sh_mm_slot166"] else None
                ),
                "public_stiffening_flag_in165": pub["assembly"]["is_shaft_stiffening_slot165"],
                "standard_statement": (
                    "When d1/dsh >= 1,15, stiffening is assumed; when d1/dsh < 1,15, "
                    "stiffening is not assumed; exceptions for pinion sliding on a "
                    "shaft with feather key/similar fitting or normally shrink fitted."
                ),
                "note": (
                    "The standard ratio condition is recorded separately from the "
                    "product's public flag semantics and connection exceptions; "
                    "no overall stiffening compliance is claimed."
                ),
            },
        },
        "original_text_limitations_and_missing_inputs": {
            "method_b_6_4_2_single_mass_single_stage_assumptions": {
                "status": "not_fully_determinable_from_174_inputs",
                "standard_statement": (
                    "6.4.2 assumes elementary single mass/spring, each gear pair as "
                    "single stage, and permissible only if connecting-shaft "
                    "torsional stiffness is relatively low; other stages ignored."
                ),
                "detail": (
                    "The 174 public inputs do not characterize the complete shaft/"
                    "multi-stage torsional system; not assumed satisfied."
                ),
            },
            "method_b_6_4_2_torsional_vibration_external_loads": {
                "status": "not_assumed_zero",
                "standard_statement": (
                    "Loads due to torsional vibration of shafts and coupled masses "
                    "are not covered by K_v; they should be included with other "
                    "externally applied loads (e.g. with the application factor)."
                ),
                "detail": (
                    "No separate external shaft/coupled-load input exists in the "
                    "174 slots beyond K_A/K_gamma; no zero-load assumption is made."
                ),
            },
            "method_a": {
                "status": "not_implemented_and_not_evaluated",
                "detail": (
                    "6.2.6/6.5.2/6.5.3 wording is recorded; no Method A analysis "
                    "or alternative Kv calculation is added."
                ),
            },
            "annex_a": {
                "status": "not_implemented_and_not_evaluated",
                "standard_statement": (
                    "7.5.3.5.1: 'For additional methods to determine f_sh, "
                    "Annex A shall apply.'"
                ),
                "detail": (
                    "Absence of an Annex A implementation is not asserted to be a "
                    "formula error here, and Annex A is not claimed evaluated."
                ),
            },
            "fsh_material_steel_elastic_constants": {
                "status": "public_material_definition_recorded_but_no_overall_acceptance",
                "public_values": {
                    "pinion": pub["materials"]["pinion"],
                    "gear": pub["materials"]["gear"],
                    "classification": pub["materials"]["classification"],
                },
                "standard_statement": (
                    "7.5.3.5.2 formula is valid when elastic modulus and Poisson's "
                    "ratio of the material are those of steel."
                ),
                "detail": (
                    "No universal numeric threshold is invented here; public E/nu "
                    "and MaterialType are recorded, not extrapolated to other material "
                    "combinations or treated as overall acceptance."
                ),
            },
            "fsh_hollow_shaft_bore_diameter": {
                "input_present_in_174": False,
                "status": "not_determinable_missing_input_not_assumed_satisfied",
                "standard_statement": (
                    "Concerning hollow shafts, the deflection component f_sh is "
                    "sufficiently accurate provided that the bore diameter does not "
                    "exceed 0,5 d_sh."
                ),
                "detail": (
                    "No shaft inner-bore diameter slot exists in the 174 inputs. "
                    "in[13]/in[44] are gear D_i (rim/web outer diameter), and in[166] "
                    "is shaft diameter d_sh; D_i is not used to guess shaft bore. "
                    "Condition is not assumed satisfied."
                ),
            },
            "fsh_additional_shaft_loads": {
                "input_present_in_174": False,
                "status": "not_determinable_missing_input_not_assumed_absent",
                "standard_statement": (
                    "PDF66/printed58: comprehensive analysis is recommended where "
                    "there are additional shaft loads, e.g. from belt pulleys or "
                    "chain wheels."
                ),
                "detail": (
                    "No belt pulley/chain wheel/additional shaft load slot exists; "
                    "their absence is not guessed."
                ),
            },
            "fsh_other_arrangements": {
                "input_present_in_174": "only AssembleType/flag slots 164-165",
                "status": "not_fully_determinable",
                "standard_statement": (
                    "PDF66/printed58: comprehensive analysis is recommended for "
                    "other arrangements or where s/l exceed those specified in "
                    "Figure 13."
                ),
                "detail": (
                    "Public assembly type and stiffening flag are recorded; no claim "
                    "that all arrangement/contact conditions are met."
                ),
            },
            "stiffness_C_R_solid_disc": {
                "status": "condition_context_not_overall_acceptance",
                "public_values": {
                    "blank_pinion_slot129": pub["application"]["blank_pinion_slot129"],
                    "blank_gear_slot137": pub["application"]["blank_gear_slot137"],
                    "D_i1_slot13": pub["D_i1"],
                    "D_i2_slot44": pub["D_i2"],
                },
                "detail": (
                    "Independent Eq.(6) uses the current C_M=0.8, C_R=1.0 solid-disc "
                    "branch; no rim/web or non-solid applicability acceptance is "
                    "claimed."
                ),
            },
        },
    }


def make_case_result(desc, ind, checks=None, errors=None):
    case_id = desc["case_id"]
    data = desc["input"]
    if checks is None:
        checks = []
    if errors is None:
        errors = []
    result = {
        "case_id": case_id,
        "base_fixture_case": desc["base_fixture_case"],
        "derivation": desc["derivation"],
        "public_input_sha256": sha256_json(data),
        "public_input_174": data,
        "public_slots_summary": {
            "nP_in67": data[COMMON_NP],
            "gear_pair_type_in66": data[COMMON_GEAR_TYPE],
            "material_type_in101_in117": [data[MFG1], data[MFG2]],
            "material_name_pair": ind["public_inputs"]["materials"]["classification"]["pair"],
            "rpm_in70_in162": [data[COMMON_N0], data[LOAD_RPM]],
            "assembly_in164_to_in168": {
                "type": data[ASM_TYPE], "stiff_flag": data[ASM_STIFF],
                "dsh": data[ASM_DSH], "offset": data[ASM_OFFSET],
                "span": data[ASM_SPAN],
                "s_over_l_signed": (
                    data[ASM_OFFSET] / data[ASM_SPAN]
                    if data[ASM_SPAN] != 0 else None
                ),
                "abs_s_over_l": (
                    abs(data[ASM_OFFSET]) / data[ASM_SPAN]
                    if data[ASM_SPAN] != 0 else None
                ),
            },
            "materials_classification": ind["public_inputs"]["materials"]["classification"],
        },
        "independent": ind,
        "standard_original_text_ref": {
            "6.2.6/6.3": "PDF34/printed26",
            "6.4.2": "PDF35/printed27",
            "6.5.1-6.5.3": "PDF36-39/printed28-31",
            "7.5.3.5.1-7.5.3.5.2": "PDF65-66/printed57-58",
            "Figure 13": "PDF68/printed60",
        },
        "observed": {
            "status": "not_run_independent_only",
            "observer_field_order_25": list(RUN.OBSERVER_FIELDS),
            "propagation_field_order_13": PROPAGATION_FIELDS,
        },
        "checks": checks,
    }
    result["observed"]["fsh_equation59_behavior"] = current_fsh_behavior(
        data, ind, observed_fm=None
    )
    result["observed"]["note"] = (
        "Independent-only mode: no probe/product DLL was called and no "
        "observed snapshot/stress value is present."
    )
    result["judgment"] = build_judgment(
        case_id, desc, ind, obs=None, prop=None,
    )
    return result


def run_case_with_dll(desc, ind, probe, product, divide, checks, errors):
    case_id = desc["case_id"]
    data = desc["input"]
    probe_out, probe_input_ok = RUN.call_public(probe, divide, data)
    obs25_list = RUN.read_observer(probe)
    snap13_out = (RUN.D * 13)()
    probe.MaterialPropagationSnapshot(snap13_out)
    snap13_list = list(snap13_out)
    product_out, product_input_ok = RUN.call_public(product, divide, data)

    make_result_checks(
        checks, errors, case_id, "probe_input_array_unchanged",
        bool(probe_input_ok),
        detail="Public input array was unchanged by CalInvGearStress2 on probe",
    )
    make_result_checks(
        checks, errors, case_id, "product_input_array_unchanged",
        bool(product_input_ok),
        detail="Public input array was unchanged by CalInvGearStress2 on product",
    )
    obs = dict(RUN.observer_dict(obs25_list))
    prop = dict(zip(PROPAGATION_FIELDS, snap13_list))
    snapshot_consistency_checks(
        case_id, data, ind, obs25_list, snap13_list, checks, errors
    )
    observed_fm = None
    if finite_number(prop.get("Ft")) and finite_number(prop.get("Kv")):
        observed_fm = prop["Ft"] * obs["K_A"] * obs["K_gamma"] * prop["Kv"]
    observed_line_load = (
        obs["F_t"] * obs["K_A"] * obs["K_gamma"] / obs["b"]
        if obs.get("b") not in (None, 0) else None
    )
    NS_from_observed_line = (
        0.5 + 0.35 * math.sqrt(observed_line_load / 100.0)
        if finite_number(observed_line_load) and observed_line_load < 100.0
        else (0.85 if finite_number(observed_line_load) else None)
    )
    correspondence = compare_probe_product(
        case_id, probe_out, product_out, divide, checks, errors
    )
    result = make_case_result(desc, ind, checks=checks, errors=errors)
    result["observed"] = {
        "status": "executed_public_dll",
        "observer_field_order_25": list(RUN.OBSERVER_FIELDS),
        "propagation_field_order_13": PROPAGATION_FIELDS,
        "ExistingObservedStiffness_25": obs,
        "MaterialPropagationSnapshot_13": prop,
        "snapshots_derived": {
            "N": prop.get("N"),
            "NS": NS_from_observed_line,
            "NS_source": (
                "Eq.(11)/(12) independently computed from observed "
                "F_t*K_A*K_gamma/b; MaterialPropagationSnapshot has no NS field"
            ),
            "nE1_rpm": prop.get("nE1"),
            "line_load_FtKA_Kgamma_over_b": observed_line_load,
            "line_load_source": "observed F_t*K_A*K_gamma/b",
            "mred": prop.get("mred"),
            "cp": prop.get("cp"),
            "cga": prop.get("cga"),
            "cgb": prop.get("cgb"),
            "Kv": prop.get("Kv"),
            "KHb": prop.get("KHb"),
            "KFb": prop.get("KFb"),
            "KHa": prop.get("KHa"),
            "KFa": prop.get("KFa"),
            "Ft": prop.get("Ft"),
            "b": prop.get("b"),
            "f_m_from_observed_upstream": observed_fm,
            "s_over_l_signed_from_public_inputs": (
                data[ASM_OFFSET] / data[ASM_SPAN]
                if data[ASM_SPAN] != 0 else None
            ),
            "abs_s_over_l_from_public_inputs": (
                abs(data[ASM_OFFSET]) / data[ASM_SPAN]
                if data[ASM_SPAN] != 0 else None
            ),
            "nP_in67": data[COMMON_NP],
            "gear_pair_type_in66": data[COMMON_GEAR_TYPE],
            "material_type_in101_in117": [data[MFG1], data[MFG2]],
            "material_name_pair": ind["public_inputs"]["materials"]["classification"]["pair"],
        },
        "fsh_equation59_behavior": current_fsh_behavior(
            data, ind, observed_fm
        ),
        "probe_outputs_284": probe_out,
        "product_outputs_284": product_out,
        "probe_product_finite_stress_correspondence": correspondence,
    }
    result["judgment"] = build_judgment(
        case_id, desc, ind, obs=obs, prop=prop
    )
    return result


def validate_independent_result(results, checks, errors):
    for result in results:
        case_id = result["case_id"]
        ind = result["independent"]
        pub = ind["public_inputs"]
        geo = ind["geometry"]
        stiff = ind["stiffness_eq82_94"]
        line = ind["line_load_6_2_6"]
        speed = ind["speed_criterion_6_4_2"]
        res = ind["resonance"]
        values = [
            geo["d1_mm"], geo["d2_mm"], geo["db1_mm"], geo["db2_mm"],
            geo["da1_mm"], geo["da2_mm"], geo["xi_alpha"],
            stiff["q_p"], stiff["c_thp"], stiff["c_gamaalpha"],
            stiff["c_gama_beta"], line["F_t_N"], line["line_load_N_mm"],
            speed["pitch_line_speed_v_m_s"], speed["value_m_s"],
        ]
        make_result_checks(
            checks, errors, case_id, "independent_core_values_finite",
            all(finite_number(v) for v in values),
            detail="Independent geometry/stiffness/line-load/speed condition values finite",
        )
        if stiff["m_red"] is not None:
            eq6_values = [stiff["m_red"], stiff["nE1_rpm"], res["N"], res["NS"]]
            make_result_checks(
                checks, errors, case_id, "independent_eq6_and_NS_finite",
                all(finite_number(v) for v in eq6_values),
                observed=eq6_values,
                detail="Eq.(6), N and NS finite for valid external fixture",
            )
        else:
            make_result_checks(
                checks, errors, case_id, "independent_eq6_supported_branch",
                False, detail=stiff["mred_formula"],
            )
        make_result_checks(
            checks, errors, case_id, "external_type1_scope",
            pub["gear_pair_type"] == 1.0 and pub["nP"] > 0,
            observed={"gear_pair_type": pub["gear_pair_type"], "nP": pub["nP"]},
            expected={"gear_pair_type": 1.0, "nP": ">0"},
            detail="This fixture set is the current external GearPairType=1 branch",
        )
        make_result_checks(
            checks, errors, case_id, "root_limits_not_binding_for_tip_contact_formula",
            bool(geo["root_limits_not_binding"]),
            observed={
                "g_alpha_active_mm": geo["g_alpha_active_mm"],
                "g_alpha_tip_formula_mm": geo["g_alpha_tip_formula_mm"],
            },
            detail="Active contact interval in these fixture cases is determined by tip geometry; root undercut acceptance is not claimed.",
        )
        # Eq6 internal self-consistency using independent cga/mred.
        if stiff["m_red"] is not None and stiff["m_red"] > 0:
            n_check = 30000.0 / (math.pi * pub["z1"]) * math.sqrt(
                stiff["c_gamaalpha"] / stiff["m_red"]
            )
            make_result_checks(
                checks, errors, case_id, "independent_eq6_self_consistency",
                close(n_check, stiff["nE1_rpm"], rel_tol=1e-12, abs_tol=1e-12),
                observed=stiff["nE1_rpm"], expected=n_check,
                detail="nE1 recomputed independently from Eq.(6)",
            )
        # NS self-consistency.
        if res["NS"] is not None:
            expected_ns = (
                0.5 + 0.35 * math.sqrt(line["line_load_N_mm"] / 100.0)
                if line["line_load_N_mm"] < 100.0 else 0.85
            )
            make_result_checks(
                checks, errors, case_id, "independent_NS_matches_Eq11_Eq12",
                close(res["NS"], expected_ns, rel_tol=1e-12, abs_tol=1e-12),
                observed=res["NS"], expected=expected_ns,
                detail="NS recomputed from independent line load using Eq.(11)/(12)",
            )


def main(argv=None):
    parser = argparse.ArgumentParser(
        description=(
            "Independent ISO 6336-1 applicability conditions for the four "
            "example1 fixtures plus N=1/1.3 and s/l=0.04/0.30/0.32 cases."
        )
    )
    parser.add_argument("--probe", type=Path,
                        help="ExistingCodeProbe.dll with CalInvGearStress2, ExistingObservedStiffness[25], MaterialPropagationSnapshot[13]")
    parser.add_argument("--product", type=Path,
                        help="RVReducerBasic.dll with public CalInvGearStress2")
    parser.add_argument("--output", type=Path,
                        help="Output JSON path; if omitted full JSON is printed")
    parser.add_argument("--dependency-dir", type=Path, action="append", default=[],
                        help="Additional DLL search directory (repeatable)")
    parser.add_argument("--independent-only", action="store_true",
                        help="Run condition algebra only; do not load/call any DLL")
    args = parser.parse_args(argv)
    if args.independent_only:
        if args.probe is not None or args.product is not None:
            parser.error("--independent-only cannot be combined with --probe/--product")
    else:
        if args.probe is None or args.product is None:
            parser.error("--probe and --product are required unless --independent-only is used")

    errors = []
    checks = []
    warnings = []
    fixture, fixture_sha, divide = load_fixture()
    descriptors = build_case_descriptors(fixture)
    results = []

    if args.independent_only:
        for desc in descriptors:
            ind = independent_conditions(desc["input"])
            checks_case = []
            result = make_case_result(
                desc, ind, checks=checks_case, errors=errors,
            )
            results.append(result)
            checks.extend(checks_case)
        validate_independent_result(results, checks, errors)
        run_status = {
            "dll_observation": "not_run",
            "dll_observation_requested": False,
            "reason": "--independent-only was used; no probe/product DLL was loaded or called",
        }
        probe_sha = None
        product_sha = None
    else:
        probe_path = args.probe.resolve()
        product_path = args.product.resolve()
        if not probe_path.is_file():
            raise ConditionError("Probe DLL missing: %s" % probe_path)
        if not product_path.is_file():
            raise ConditionError("Product DLL missing: %s" % product_path)
        try:
            handles, directories = RUN.configure_loaders(
                [probe_path, product_path],
                [Path(p).resolve() for p in args.dependency_dir],
            )
        except SystemExit as exc:
            raise ConditionError(str(exc))
        try:
            try:
                probe = RUN.load_probe(probe_path)
            except (OSError, SystemExit) as exc:
                raise ConditionError("Cannot load probe DLL %s: %s" % (probe_path, exc))
            if not RUN.has_export(probe, "MaterialPropagationSnapshot"):
                raise ConditionError(
                    "Probe DLL missing export MaterialPropagationSnapshot: %s" % probe_path
                )
            probe.MaterialPropagationSnapshot.argtypes = [RUN.P]
            probe.MaterialPropagationSnapshot.restype = None
            try:
                product = RUN.load_product(product_path)
            except (OSError, SystemExit) as exc:
                raise ConditionError("Cannot load product DLL %s: %s" % (product_path, exc))
            probe_sha = RUN.sha256_file(probe_path)
            product_sha = RUN.sha256_file(product_path)
            for desc in descriptors:
                ind = independent_conditions(desc["input"])
                checks_case = []
                result = run_case_with_dll(
                    desc, ind, probe, product, divide, checks_case, errors
                )
                results.append(result)
                checks.extend(checks_case)
            validate_independent_result(results, checks, errors)
        finally:
            # Keep handles alive until all calls finish; then release directory
            # handles.  ctypes library objects remain local to this block.
            for handle in handles:
                try:
                    handle.close()
                except Exception:
                    pass
        run_status = {
            "dll_observation": "executed_public_dll",
            "dll_observation_requested": True,
            "probe_path": str(probe_path),
            "probe_sha256": probe_sha,
            "product_path": str(product_path),
            "product_sha256": product_sha,
            "dependency_dirs": [str(d) for d in directories],
        }

    result_doc = {
        "scope": (
            "Independent ISO 6336-1:2019 applicability conditions for existing "
            "valid example1 fixtures plus derived N=1/1.3 and s/l=0.04/0.30/0.32 "
            "cases; no Algorithm change, no Method A/Annex A, no robustness."
        ),
        "standard_basis": standard_basis(),
        "run_status": run_status,
        "fixture": {
            "path": str(FIXTURE_PATH),
            "sha256": fixture_sha,
            "divide": divide,
        },
        "probe_product_field_contract": {
            "ExistingObservedStiffness_25": list(RUN.OBSERVER_FIELDS),
            "MaterialPropagationSnapshot_13": PROPAGATION_FIELDS,
        },
        "cases": results,
        "checks": checks,
        "errors": errors,
        "warnings": warnings,
        "summary": {
            "case_count": len(results),
            "fixture_case_count": 4,
            "derived_speed_case_count": 2,
            "derived_s_over_l_case_count": 3,
            "dll_observation": run_status["dll_observation"],
            "script_check_count": len(checks),
            "script_error_count": len(errors),
            "overall_standard_applicability_binary_acceptance": "not_assigned",
            "interpretation": (
                "Thresholds/flags are direct standard conditions only. Finite "
                "outputs, probe/product correspondence, and exit code 0 do not "
                "constitute overall Method B/f_sh applicability or strength "
                "acceptance. Straight-tooth singular geometry slots are explicitly "
                "excluded and never counted as passing."
            ),
        },
    }
    # Normalize any non-finite values to strings only after recording them
    # explicitly in structured fields; NaN/Inf are never treated as passes.
    safe_doc = RUN.safe_json(result_doc)
    text = json.dumps(safe_doc, ensure_ascii=False, indent=2, allow_nan=False)
    if args.output is not None:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(text, encoding="utf-8")
        print(
            "applicability_conditions: cases=%d checks=%d errors=%d dll=%s output=%s"
            % (len(results), len(checks), len(errors), run_status["dll_observation"], args.output)
        )
    else:
        print(text)
    if errors:
        for entry in errors[:20]:
            print("ERROR:", json.dumps(entry, ensure_ascii=False), file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except ConditionError as exc:
        print("applicability_conditions: ERROR: %s" % exc, file=sys.stderr)
        raise SystemExit(2)
