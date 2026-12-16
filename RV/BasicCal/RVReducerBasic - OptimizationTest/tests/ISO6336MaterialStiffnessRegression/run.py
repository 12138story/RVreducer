"""Independent ctypes regression for ISO 6336-1:2019 material stiffness ratios.

Scope:
  * Literal ISO 6336-1:2019 9.3.2.6 c) ratios on PDF84 / printed76:
      (E/E_St) = 0.74 for steel/grey cast iron (GG)
      (E/E_St) = 0.59 for grey cast iron/grey cast iron
  * Literal low-load branch 9.3.2.6 e) Eq.(92), PDF85 / printed77.
  * Existing product rule under test:
      MaterialType 7 (GG) / 7 (GG)                          -> c_p multiplier 0.59
      MaterialType 7 (GG) / steel {1,2,8,9,10,11,12,13,14}  -> c_p multiplier 0.74
      both orders of the pair are covered.
      All steel/steel pairs and all uncovered combinations involving
      MaterialType 3..6 (GTS/GGG) keep multiplier 1.0 and are recorded as
      retained, not as supported by the two literal ratios.
  * Independent arithmetic from ISO 6336-1:2019 Table 13 and Eq.(82)-(89),
    Eq.(90)-(91) literal ratios, Eq.(92), and Eq.(93)/(94) c_gamma factors.
    No E_St numeric value is invented: the text directly gives only 0.74/0.59.
  * Existing legal external spur fixture:
      z1=20, z2=40, mn=2, alpha_n=20 deg, beta=0, x1=x2=0,
      b1=b2=20, h_ax=1, cx=0.2, D_i=0, KA=1.25, K_gamma=1, T=100 N m, nP=1.
    High load T=100, low load T=20, and exact critical line load 100 N/mm
    T=32 are covered.  All nine steel classes are paired with GG in both
    orders.  GG/GG, representative steel/steel, retained 3..6 combinations
    and one controlled NC-08 internal stiffness finite-term case are included.
  * --allow-differences records only the deterministic pre-fix missing
    material multiplier differences and still fails on any other formula or
    integrity error.  NaN/Inf and invalid-input robustness are not tested.
  * --baseline-probe and/or --baseline-product compare the complete public
    284-element output against a reference build.  Such a comparison records
    deltas/unchanged groups but is not treated as independent strength proof
    when the baseline is the same source.
"""

import argparse
import ctypes
import hashlib
import json
import math
import os
import sys
from pathlib import Path

WORK = Path(__file__).resolve().parent
REPO = WORK.parents[1]
TEMPLATE_PATH = REPO / "RvCalc" / "templates" / "invGearStress2.json"

D = ctypes.c_double
I = ctypes.c_int
P = ctypes.POINTER(D)

# Public template contract: 174 raw inputs, 34 divide indices, 284 outputs.
EXPECTED_DIVIDE = [
    174, 284, 31, 3, 93, 93, 8, 4, 32, 125, 8, 3, 24, 149, 6, 2, 12, 161,
    3, 1, 3, 164, 6, 1, 6, 170, 2, 2, 4, 142, 142, 2, 284, 284,
]

OBSERVER_FIELDS = [
    "zn1", "zn2", "q_p", "c_thp", "c_p", "c_gamaalpha", "c_gama_beta",
    "C_M", "C_R", "C_B", "beta", "Xi_alpha", "K_A", "K_gamma", "F_t", "b",
    "x1", "x2", "K_v", "K_Hbeta", "K_Fbeta", "K_Halpha", "K_Falpha",
    "q_s_pinion", "q_s_gear",
]

# ISO 6336-1:2019 Table 13 (PDF81 / printed73)
C1, C2, C3, C4, C5, C6, C7, C8, C9 = (
    0.04723, 0.15551, 0.25791, -0.00635, -0.11654, -0.00193, -0.24188,
    0.00529, 0.00182,
)
CM = 0.8  # Eq.(85)
CR_SOLID = 1.0  # Eq.(86), solid disc
RATIO_STEEL_GG = 0.74  # PDF84 / printed76 literal
RATIO_GG_GG = 0.59  # PDF84 / printed76 literal
DENSITY = 7.83e-6  # fixture physical[3], kept identical in all material cases

GG = 7
EXPLICIT_STEEL_CLASSES = (1, 2, 8, 9, 10, 11, 12, 13, 14)
MATERIAL_NAMES = {
    1: "St",
    2: "St[Cast]",
    3: "GTS[perl]",
    4: "GGG[perl]",
    5: "GGG[bai]",
    6: "GGG[ferr]",
    7: "GG",
    8: "V",
    9: "V[Cast]",
    10: "Eh",
    11: "IF",
    12: "NTnitr",
    13: "NVnitr",
    14: "NVnitrcar",
}
# Spur lead/helix geometry has singular outputs at beta=0. These are outside
# this stiffness regression and are explicitly excluded, never counted as passes.
EXCLUDED_SPUR_GEOMETRY = {9, 53, 54, 151, 195, 196}
ALLOWED_PRE_FIX_ERROR_KINDS = {"missing_material_multiplier"}


def close(a, b, rel_tol=1e-10, abs_tol=1e-10):
    """Finite-only closeness; NaN/Inf never compare equal."""
    return (
        math.isfinite(a)
        and math.isfinite(b)
        and math.isclose(a, b, rel_tol=rel_tol, abs_tol=abs_tol)
    )


def all_finite(values):
    return all(math.isfinite(v) for v in values)


def safe_json(value):
    if isinstance(value, float) and not math.isfinite(value):
        if math.isnan(value):
            return "NaN"
        return "+Infinity" if value > 0 else "-Infinity"
    if isinstance(value, list):
        return [safe_json(v) for v in value]
    if isinstance(value, tuple):
        return [safe_json(v) for v in value]
    if isinstance(value, dict):
        return {str(k): safe_json(v) for k, v in value.items()}
    return value


def sha256_file(path):
    digest = hashlib.sha256()
    with Path(path).open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def load_divide():
    template = json.loads(TEMPLATE_PATH.read_text(encoding="utf-8"))
    divide = [int(v) for v in template["div"]]
    if divide != EXPECTED_DIVIDE:
        raise SystemExit(
            "Unexpected 34-element divide contract in %s: %r (expected %r)"
            % (TEMPLATE_PATH, divide, EXPECTED_DIVIDE)
        )
    return divide


def build_case(
    z1=20, z2=40, mn=2.0, alpha_deg=20.0, beta_deg=0.0, aw=60.0,
    b1=20.0, b2=20.0, h_ax1=1.0, cx1=0.2, h_ax2=1.0, cx2=0.2,
    x1=0.0, x2=0.0, rho_f1=0.2, rho_f2=0.2,
    D_i1=0.0, D_i2=0.0, blank1=1.0, blank2=1.0,
    E1=206000.0, nu1=0.3, mat1=1.0,
    E2=206000.0, nu2=0.3, mat2=1.0,
    KA=1.25, Kgamma=1.0, torque=100.0, rpm=300.0, life=50000.0,
    gear_pair_type=1.0, nP=1.0, driving=0.0, j_bn=0.0,
):
    """Build the public 174-field input array.

    Positions follow the existing 174/34 contract:
      gear 1: [0..30], gear 2: [31..61], common geometry: [62..70],
      pinion material [93..100], pinion manufacturing [101..108],
      gear material [109..116], gear manufacturing [117..124],
      applications [125..140], load [141..148], tolerance [149..160],
      load cases [161..163], assembly [164..169], location [170..173].
    The 34 divide indices place geometry/app/material/etc. as asserted by
    EXPECTED_DIVIDE and produce two 142-wide output blocks in the 284 outputs.
    """
    data = [0.0] * 174

    def set_gear(off, z, spiral, b, h_ax, x, cx, rho_f, D_i, k):
        d_y = abs(z) * mn / math.cos(math.radians(beta_deg))
        vals = [
            float(z), float(spiral), float(b), float(h_ax), float(x), float(cx),
            float(rho_f), 0.0, 0.0, 0.0, 0.0, float(k), 0.0, float(D_i), 0.0,
            0.0, 0.0, 0.0, 0.0, 0.0, 0.0, float(d_y), 0.0, 1.2, 0.2,
            0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
        ]
        if len(vals) != 31:
            raise AssertionError("gear block must be 31 values")
        data[off:off + 31] = vals

    set_gear(0, z1, -1, b1, h_ax1, x1, cx1, rho_f1, D_i1, 2)
    set_gear(31, z2, 1, b2, h_ax2, x2, cx2, rho_f2, D_i2, 4)

    data[62] = float(mn)
    data[63] = math.radians(alpha_deg)
    data[64] = math.radians(beta_deg)
    data[65] = float(aw)
    data[66] = float(gear_pair_type)
    data[67] = float(nP)
    data[68] = float(driving)
    data[69] = float(j_bn)
    data[70] = float(rpm)

    def set_material(off_phys, off_mfg, E, nu, mat):
        data[off_phys:off_phys + 8] = [
            float(E), float(nu), 500.0, float(DENSITY), 1500.0, 500.0, 500.0,
            1080.0,
        ]
        data[off_mfg:off_mfg + 8] = [
            float(mat), 1.0, 60.0, 30.0, 0.0, 0.0, 0.0, 0.0,
        ]

    set_material(93, 101, E1, nu1, mat1)
    set_material(109, 117, E2, nu2, mat2)

    def set_app(off, blank):
        data[off:off + 8] = [0.0, 1.0, 1.0, 0.0, float(blank), 1.0, 1.0, 0.0]

    set_app(125, blank1)
    set_app(133, blank2)
    data[141:149] = [float(KA), float(Kgamma), 0.0, 320.0, 1.0, 1.0, 1.0, 0.0]

    data[149:155] = [5.0, 5.5, 6.0, 5.5, 1.0, 3.0]
    data[155:161] = [5.0, 6.0, 6.0, 5.5, 1.0, 3.0]
    data[161:164] = [float(torque), float(rpm), float(life)]
    data[164:170] = [5.0, 0.0, 17.0, 0.0, 34.0, 0.0]
    data[170:174] = [9.0, -1.0, 5.45, 1.0]
    return data


def material_name(mat):
    return MATERIAL_NAMES.get(int(round(mat)), "M%s" % int(round(mat)))


def classify_material(mat1, mat2):
    m1 = int(round(mat1))
    m2 = int(round(mat2))
    pair = "%s/%s" % (material_name(m1), material_name(m2))
    if m1 == GG and m2 == GG:
        return {
            "mat1": m1, "mat2": m2, "pair": pair,
            "category": "GG_GG",
            "expected_material_ratio": RATIO_GG_GG,
            "support_status": "supported_explicit_literal_ratio_0.59",
            "basis": "ISO6336-1:2019 PDF84/printed76 literal GG/GG ratio",
        }
    if (m1 == GG and m2 in EXPLICIT_STEEL_CLASSES) or (
        m2 == GG and m1 in EXPLICIT_STEEL_CLASSES
    ):
        return {
            "mat1": m1, "mat2": m2, "pair": pair,
            "category": "steel_GG",
            "expected_material_ratio": RATIO_STEEL_GG,
            "support_status": "supported_explicit_literal_ratio_0.74",
            "basis": "ISO6336-1:2019 PDF84/printed76 literal steel/GG ratio either order",
        }
    if m1 in EXPLICIT_STEEL_CLASSES and m2 in EXPLICIT_STEEL_CLASSES:
        return {
            "mat1": m1, "mat2": m2, "pair": pair,
            "category": "steel_steel",
            "expected_material_ratio": 1.0,
            "support_status": "retained_steel_steel_unchanged",
            "basis": "steel/steel outside the literal other-than-steel clause; retained",
        }
    return {
        "mat1": m1, "mat2": m2, "pair": pair,
        "category": "uncovered",
        "expected_material_ratio": 1.0,
        "support_status": "retained_uncovered_not_claimed_supported",
        "basis": (
            "GTS/GGG MaterialType 3..6 or other uncovered pair; "
            "no ISO6336-1 PDF84 literal ratio, retained at 1.0"
        ),
    }


def eq84_q(zn1, zn2, x1, x2, internal=False):
    """ISO 6336-1:2019 Eq.(84); for internal gears 1/zn2 and x2/zn2 vanish."""
    inv_zn1 = 1.0 / zn1
    inv_zn2 = 0.0 if internal else 1.0 / zn2
    return (
        C1 + C2 / zn1 + C3 * inv_zn2 + C4 * x1 + C5 * x1 / zn1
        + C6 * x2 + C7 * x2 * inv_zn2 + C8 * x1 * x1 + C9 * x2 * x2
    )


def eq84_q_finite_wheel(zn1, zn2, x1, x2):
    """Diagnostic contrast only: keep finite signed negative zn2."""
    inv_zn1 = 1.0 / zn1
    inv_zn2 = 1.0 / zn2
    return (
        C1 + C2 / zn1 + C3 * inv_zn2 + C4 * x1 + C5 * x1 / zn1
        + C6 * x2 + C7 * x2 * inv_zn2 + C8 * x1 * x1 + C9 * x2 * x2
    )


def eq88_cb(hf_over_mn, alpha_pn_deg):
    """ISO 6336-1:2019 Eq.(88), per gear."""
    return (1.0 + 0.5 * (1.2 - hf_over_mn)) * (
        1.0 - 0.02 * (20.0 - alpha_pn_deg)
    )


def eq93_cgammas(c_p, xi_alpha, beta_rad):
    """ISO 6336-1:2019 Eq.(93)/(94) as applied by the existing expression."""
    if xi_alpha >= 1.2 and beta_rad < math.radians(30.0):
        c_gamaalpha = c_p * (0.75 * xi_alpha + 0.25)
        branch = "Xi_alpha>=1.2 and beta<30deg"
    else:
        c_gamaalpha = 0.9 * c_p * (0.75 * xi_alpha + 0.25)
        branch = "outside Xi_alpha>=1.2 and beta<30deg: 0.9 branch"
    return c_gamaalpha, 0.85 * c_gamaalpha, branch


def solid_gear_equivalent_mass(dm, db, D_i):
    ratio = D_i / dm
    return (math.pi / 8.0) * DENSITY * (dm ** 4) / (db * db) * (
        1.0 - ratio ** 4
    )


def independent_external(kwargs):
    z1 = kwargs["z1"]
    z2 = kwargs["z2"]
    mn = kwargs["mn"]
    alpha = math.radians(kwargs["alpha_deg"])
    beta = math.radians(kwargs["beta_deg"])
    aw = kwargs["aw"]
    cos_beta = math.cos(beta)
    alpha_t = math.atan(math.tan(alpha) / cos_beta)
    d1 = mn * z1 / cos_beta
    d2 = mn * z2 / cos_beta
    db1 = d1 * math.cos(alpha_t)
    db2 = d2 * math.cos(alpha_t)
    da1 = d1 + 2.0 * mn * (kwargs["h_ax1"] + kwargs["x1"])
    da2 = d2 + 2.0 * mn * (kwargs["h_ax2"] + kwargs["x2"])
    df1 = d1 - 2.0 * mn * (kwargs["h_ax1"] + kwargs["cx1"] - kwargs["x1"])
    df2 = d2 - 2.0 * mn * (kwargs["h_ax2"] + kwargs["cx2"] - kwargs["x2"])
    alpha_wt = math.acos(
        abs(z1 + z2) * (mn * math.cos(alpha_t) / (2.0 * aw * cos_beta))
    )
    pbt = (math.pi * mn / cos_beta) * math.cos(alpha_t)
    g_alpha = (
        (math.sqrt(da1 * da1 - db1 * db1) + math.sqrt(da2 * da2 - db2 * db2))
        / 2.0
        - aw * math.sin(alpha_wt)
    )
    xi_alpha = g_alpha / pbt

    beta_b = math.atan(math.tan(beta) * math.cos(alpha_t))
    zn1 = z1 / ((math.cos(beta_b) ** 2) * cos_beta)
    u = z2 / z1
    zn2 = u * zn1
    q_p = eq84_q(zn1, zn2, kwargs["x1"], kwargs["x2"], internal=False)
    c_thp = 1.0 / q_p
    cb1 = eq88_cb(kwargs["h_ax1"] + kwargs["cx1"], kwargs["alpha_deg"])
    cb2 = eq88_cb(kwargs["h_ax2"] + kwargs["cx2"], kwargs["alpha_deg"])
    cb = 0.5 * (cb1 + cb2)
    Ft = 2000.0 * kwargs["torque"] / d1 / kwargs["nP"]
    b_eff = min(kwargs["b1"], kwargs["b2"])
    specific_load = Ft * kwargs["KA"] * kwargs["Kgamma"] / b_eff
    if specific_load < 100.0:
        low_factor = (specific_load / 100.0) ** 0.25
        low_branch = "Eq.(92) low-load ((Ft KA Kgamma)/b)/100)^0.25"
    else:
        low_factor = 1.0
        low_branch = "Eq.(92) not below 100 N/mm, factor 1"
    c_p_steel_baseline = (
        c_thp * CM * CR_SOLID * cb * cos_beta * low_factor
    )
    material = classify_material(kwargs["mat1"], kwargs["mat2"])
    c_p = c_p_steel_baseline * material["expected_material_ratio"]
    c_gamaalpha, c_gama_beta, c_gamma_branch = eq93_cgammas(
        c_p, xi_alpha, beta
    )
    c_gamaalpha_steel, _, _ = eq93_cgammas(
        c_p_steel_baseline, xi_alpha, beta
    )

    dm1 = (da1 + df1) / 2.0
    dm2 = (da2 + df2) / 2.0
    m1 = solid_gear_equivalent_mass(dm1, db1, kwargs["D_i1"])
    m2 = solid_gear_equivalent_mass(dm2, db2, kwargs["D_i2"])
    m_red = m1 * m2 / (m1 + m2)
    n_E1_ref = (
        30000.0 / math.pi / z1 * math.sqrt(c_gamaalpha / m_red)
    )
    steel_n_E1_ref = (
        30000.0 / math.pi / z1 * math.sqrt(c_gamaalpha_steel / m_red)
    )
    return {
        "material": material,
        "z1": z1, "z2": z2, "mn": mn, "alpha_deg": kwargs["alpha_deg"],
        "beta_deg": kwargs["beta_deg"], "x1": kwargs["x1"], "x2": kwargs["x2"],
        "d1": d1, "d2": d2, "db1": db1, "db2": db2,
        "da1": da1, "da2": da2, "df1": df1, "df2": df2,
        "dm1": dm1, "dm2": dm2, "pbt": pbt, "g_alpha": g_alpha,
        "xi_alpha": xi_alpha, "zn1": zn1, "zn2": zn2,
        "q_p": q_p, "c_thp": c_thp, "CB1": cb1, "CB2": cb2, "C_B": cb,
        "C_M": CM, "C_R": CR_SOLID, "cos_beta": cos_beta,
        "Ft": Ft, "b_eff": b_eff, "specific_load": specific_load,
        "low_load_factor": low_factor, "low_load_branch": low_branch,
        "c_p_steel_baseline": c_p_steel_baseline,
        "expected_material_ratio": material["expected_material_ratio"],
        "c_p": c_p, "c_gamaalpha": c_gamaalpha,
        "c_gama_beta": c_gama_beta, "c_gamma_branch": c_gamma_branch,
        "c_gamaalpha_steel_baseline": c_gamaalpha_steel,
        "m_red": m_red, "n_E1_ref": n_E1_ref,
        "steel_n_E1_ref": steel_n_E1_ref,
    }


def independent_internal_fixed(kwargs, x2_override=None):
    z1 = kwargs["z1"]
    z2 = kwargs["z2"]
    mn = kwargs["mn"]
    beta = math.radians(kwargs["beta_deg"])
    cos_beta = math.cos(beta)
    x1 = kwargs["x1"]
    x2 = kwargs["x2"] if x2_override is None else x2_override
    zn1 = z1 / ((math.cos(0.0) ** 2) * cos_beta)  # beta=0 in this fixture
    zn2 = z2  # actual finite signed wheel zn kept as geometry diagnostic
    q_p = eq84_q(zn1, zn2, x1, x2, internal=True)
    q_if_finite_wheel = eq84_q_finite_wheel(zn1, zn2, x1, x2)
    c_thp = 1.0 / q_p
    cb1 = eq88_cb(kwargs["h_ax1"] + kwargs["cx1"], kwargs["alpha_deg"])
    cb2 = eq88_cb(kwargs["h_ax2"] + kwargs["cx2"], kwargs["alpha_deg"])
    cb = 0.5 * (cb1 + cb2)
    d1 = mn * abs(z1) / cos_beta
    Ft = 2000.0 * kwargs["torque"] / d1 / kwargs["nP"]
    b_eff = min(kwargs["b1"], kwargs["b2"])
    specific_load = Ft * kwargs["KA"] * kwargs["Kgamma"] / b_eff
    if specific_load < 100.0:
        low_factor = (specific_load / 100.0) ** 0.25
        low_branch = "Eq.(92) low-load ((Ft KA Kgamma)/b)/100)^0.25"
    else:
        low_factor = 1.0
        low_branch = "Eq.(92) not below 100 N/mm, factor 1"
    c_p = c_thp * CM * CR_SOLID * cb * cos_beta * low_factor
    return {
        "material": classify_material(kwargs["mat1"], kwargs["mat2"]),
        "z1": z1, "z2": z2, "zn1": zn1, "zn2": zn2,
        "q_p": q_p, "q_if_finite_wheel": q_if_finite_wheel,
        "c_thp": c_thp, "CB1": cb1, "CB2": cb2, "C_B": cb,
        "C_M": CM, "C_R": CR_SOLID, "cos_beta": cos_beta,
        "Ft": Ft, "b_eff": b_eff, "specific_load": specific_load,
        "low_load_factor": low_factor, "low_load_branch": low_branch,
        "expected_material_ratio": 1.0,
        "c_p": c_p,
    }


def observer_dict(values):
    return {name: float(value) for name, value in zip(OBSERVER_FIELDS, values)}


def extract_stress(out, divide):
    stride = divide[29]  # 142 public output row width
    return {
        "sigma_H0_pinion": out[0],
        "sigma_H_pinion": out[1],
        "sigma_HP_pinion": out[2],
        "sigma_F0_pinion": out[3],
        "sigma_F_pinion": out[4],
        "sigma_FP_pinion": out[5],
        "sigma_H0_gear": out[stride],
        "sigma_H_gear": out[stride + 1],
        "sigma_HP_gear": out[stride + 2],
        "sigma_F0_gear": out[stride + 3],
        "sigma_F_gear": out[stride + 4],
        "sigma_FP_gear": out[stride + 5],
    }


def compare_outputs(current, baseline, allow_matching_nonfinite=False):
    mismatch_indices = []
    excluded_nonfinite_indices = []
    max_abs_diff = 0.0
    max_rel_diff = 0.0
    for index, (a, b) in enumerate(zip(current, baseline)):
        if math.isfinite(a) and math.isfinite(b):
            if not math.isclose(a, b, rel_tol=1e-12, abs_tol=1e-12):
                mismatch_indices.append(index)
            diff = abs(a - b)
            max_abs_diff = max(max_abs_diff, diff)
            max_rel_diff = max(max_rel_diff, diff / (1.0 + abs(b)))
            continue
        if allow_matching_nonfinite or index in EXCLUDED_SPUR_GEOMETRY:
            excluded_nonfinite_indices.append(index)
            continue  # Out of scope, not a successful numerical comparison.
        mismatch_indices.append(index)
    return {
        "mismatch_count": len(mismatch_indices),
        "mismatch_indices": mismatch_indices,
        "excluded_nonfinite_indices": excluded_nonfinite_indices,
        "compared_finite_count": len(current) - len(excluded_nonfinite_indices),
        "max_abs_diff": max_abs_diff,
        "max_rel_diff": max_rel_diff,
    }


def configure_loaders(paths, dependency_dirs):
    directories = []
    seen = set()
    candidates = []
    for path in paths:
        if path is not None:
            candidates.append(path.parent)
    candidates.extend(dependency_dirs)
    for directory in candidates:
        resolved = Path(directory).resolve()
        if resolved in seen:
            continue
        seen.add(resolved)
        if not resolved.is_dir():
            raise SystemExit("Dependency directory missing: %s" % resolved)
        directories.append(resolved)
    handles = [os.add_dll_directory(str(d)) for d in directories]
    return handles, directories


def load_probe(path):
    lib = ctypes.CDLL(str(Path(path).resolve()))
    lib.CalInvGearStress2.argtypes = [ctypes.POINTER(I), P, P]
    lib.CalInvGearStress2.restype = None
    if not hasattr(lib, "ExistingObservedStiffness"):
        raise SystemExit(
            "Probe DLL missing export ExistingObservedStiffness: %s" % path
        )
    lib.ExistingObservedStiffness.argtypes = [P]
    lib.ExistingObservedStiffness.restype = None
    return lib


def load_product(path):
    lib = ctypes.CDLL(str(Path(path).resolve()))
    lib.CalInvGearStress2.argtypes = [ctypes.POINTER(I), P, P]
    lib.CalInvGearStress2.restype = None
    return lib


def has_export(lib, name):
    try:
        getattr(lib, name)
        return True
    except AttributeError:
        return False


def call_public(library, divide, data):
    values = list(data)
    if len(values) != 174 or len(divide) != 34:
        raise AssertionError("public contract requires 34 divide and 174 input")
    inp = (D * 174)(*values)
    out = (D * 284)()
    library.CalInvGearStress2((I * 34)(*divide), inp, out)
    return list(out), list(inp) == values


def read_observer(probe):
    out = (D * 25)()
    probe.ExistingObservedStiffness(out)
    return list(out)


BASE_EXTERNAL = {
    "z1": 20, "z2": 40, "mn": 2.0, "alpha_deg": 20.0, "beta_deg": 0.0,
    "aw": 60.0, "b1": 20.0, "b2": 20.0,
    "h_ax1": 1.0, "cx1": 0.2, "h_ax2": 1.0, "cx2": 0.2,
    "x1": 0.0, "x2": 0.0, "rho_f1": 0.2, "rho_f2": 0.2,
    "D_i1": 0.0, "D_i2": 0.0, "blank1": 1.0, "blank2": 1.0,
    "E1": 206000.0, "nu1": 0.3, "E2": 206000.0, "nu2": 0.3,
    "KA": 1.25, "Kgamma": 1.0, "rpm": 300.0, "life": 50000.0,
    "gear_pair_type": 1.0, "nP": 1.0, "driving": 0.0, "j_bn": 0.0,
}

BASE_INTERNAL = {
    "z1": 20, "z2": -80, "mn": 4.0, "alpha_deg": 20.0, "beta_deg": 0.0,
    "aw": 120.0, "b1": 40.0, "b2": 40.0,
    "h_ax1": 1.0, "cx1": 0.25, "h_ax2": 1.0, "cx2": 0.25,
    "x1": 0.0, "x2": 0.0, "rho_f1": 0.2, "rho_f2": 0.2,
    "D_i1": 0.0, "D_i2": 0.0, "blank1": 1.0, "blank2": 1.0,
    "E1": 206000.0, "nu1": 0.3, "E2": 206000.0, "nu2": 0.3,
    "mat1": 1.0, "mat2": 1.0,
    "KA": 1.25, "Kgamma": 1.0, "torque": 400.0, "rpm": 360.0,
    "life": 50000.0, "gear_pair_type": 1.0, "nP": 1.0,
    "driving": 0.0, "j_bn": 0.0,
}


def make_cases():
    cases = []

    def add_external(name, group, mat1, mat2, torque, load_level, note=None):
        kwargs = dict(BASE_EXTERNAL)
        kwargs["mat1"] = float(mat1)
        kwargs["mat2"] = float(mat2)
        kwargs["torque"] = float(torque)
        cases.append({
            "name": name,
            "group": group,
            "kind": "external",
            "load_level": load_level,
            "build_kwargs": kwargs,
            "material": classify_material(mat1, mat2),
            "note": note,
        })

    # Baseline steel/steel across high / low / exact critical 100 N/mm load.
    add_external("steel_1_1_high_T100", "baseline_load", 1, 1, 100.0,
                 "high_T100")
    add_external("steel_1_1_low_T20", "baseline_load", 1, 1, 20.0,
                 "low_T20")
    add_external("steel_1_1_critical100_T32", "baseline_load", 1, 1, 32.0,
                 "critical100_T32")

    # GG/GG across high / low / exact critical 100 N/mm load.
    add_external("GG7_7_high_T100", "GG_GG_load", 7, 7, 100.0, "high_T100")
    add_external("GG7_7_low_T20", "GG_GG_load", 7, 7, 20.0, "low_T20")
    add_external("GG7_7_critical100_T32", "GG_GG_load", 7, 7, 32.0,
                 "critical100_T32")

    # All nine explicit steel classes paired with GG in both orders, high load.
    for steel_class in EXPLICIT_STEEL_CLASSES:
        add_external(
            "steel%d_GG7_high_T100" % steel_class, "steel_GG_all_classes",
            steel_class, 7, 100.0, "high_T100",
            note="steel class %s/GG either order" % steel_class,
        )
        add_external(
            "GG7_steel%d_high_T100" % steel_class, "steel_GG_all_classes",
            7, steel_class, 100.0, "high_T100",
            note="GG/steel class %s reverse order" % steel_class,
        )

    # Representative steel/steel pairs and load coverage.
    add_external("steel_10_14_high_T100", "steel_steel_representative",
                 10, 14, 100.0, "high_T100")
    add_external("steel_8_9_high_T100", "steel_steel_representative",
                 8, 9, 100.0, "high_T100")
    add_external("steel_2_2_low_T20", "steel_steel_representative",
                 2, 2, 20.0, "low_T20")

    # Representative steel/GG at low and critical load to check ratio x Eq.(92).
    add_external("steel1_GG7_low_T20", "steel_GG_load", 1, 7, 20.0,
                 "low_T20")
    add_external("GG7_steel1_low_T20", "steel_GG_load", 7, 1, 20.0,
                 "low_T20")
    add_external("steel1_GG7_critical100_T32", "steel_GG_load", 1, 7, 32.0,
                 "critical100_T32")
    add_external("GG7_steel1_critical100_T32", "steel_GG_load", 7, 1, 32.0,
                 "critical100_T32")

    # Retained uncovered combinations: MaterialType 3..6 paired with GG both
    # orders and with representative steel classes (must stay multiplier 1.0).
    for unsupported in (3, 4, 5, 6):
        add_external(
            "uncovered_%d_GG7_high_T100" % unsupported,
            "uncovered_retained_3_6", unsupported, 7, 100.0, "high_T100",
            note="not supported by the literal GG/steel ratio",
        )
        add_external(
            "uncovered_GG7_%d_high_T100" % unsupported,
            "uncovered_retained_3_6", 7, unsupported, 100.0, "high_T100",
            note="not supported by the literal GG/steel ratio, reverse order",
        )
    add_external("uncovered_3_1_high_T100", "uncovered_retained_3_6",
                 3, 1, 100.0, "high_T100")
    add_external("uncovered_4_14_high_T100", "uncovered_retained_3_6",
                 4, 14, 100.0, "high_T100")
    add_external("uncovered_5_10_high_T100", "uncovered_retained_3_6",
                 5, 10, 100.0, "high_T100")
    add_external("uncovered_6_2_high_T100", "uncovered_retained_3_6",
                 6, 2, 100.0, "high_T100")
    add_external("uncovered_3_1_low_T20", "uncovered_retained_3_6",
                 3, 1, 20.0, "low_T20")

    # NC-08 retained internal stiffness case (one controlled geometry case).
    cases.append({
        "name": "nc08_internal_steel_1_1_controlled",
        "group": "nc08_internal",
        "kind": "internal",
        "load_level": "internal_T400",
        "build_kwargs": dict(BASE_INTERNAL),
        "material": classify_material(1, 1),
        "note": (
            "NC-08 controlled stiffness case only; finite terms 1/zn2 and "
            "x2/zn2 vanish in q_p while finite wheel zn2 remains -80; "
            "no extrapolation to complete internal gear strength"
        ),
    })
    return cases


def condition_checks(kwargs, obs, divide):
    d1 = kwargs["mn"] * abs(kwargs["z1"]) / math.cos(
        math.radians(kwargs["beta_deg"])
    )
    expected_ft = 2000.0 * kwargs["torque"] / d1 / kwargs["nP"]
    expected_b = min(kwargs["b1"], kwargs["b2"])
    expected_beta = math.radians(kwargs["beta_deg"])
    expected = {
        "K_A": kwargs["KA"],
        "K_gamma": kwargs["Kgamma"],
        "F_t": expected_ft,
        "b": expected_b,
        "x1": kwargs["x1"],
        "x2": kwargs["x2"],
        "beta": expected_beta,
    }
    checks = {}
    details = {}
    for name, wanted in expected.items():
        got = obs[name]
        ok = close(got, wanted, rel_tol=1e-10, abs_tol=1e-10)
        checks[name] = ok
        details[name] = {"observed": got, "expected": wanted, "ok": ok}
    return checks, details


def compare_baseline(
    case_name, material_info, current_probe_out, current_product_out,
    baseline_probe_out, baseline_probe_obs_list, baseline_product_out,
    divide, internal, integrity_errors,
):
    result = {}
    allow_matching_nonfinite = bool(internal)
    expected_ratio = material_info["expected_material_ratio"]
    if baseline_probe_out is not None:
        comparison = compare_outputs(
            current_probe_out, baseline_probe_out,
            allow_matching_nonfinite=allow_matching_nonfinite,
        )
        baseline_obs = observer_dict(baseline_probe_obs_list)
        entry = {
            "complete_284_comparison": comparison,
            "baseline_observer_stiffness": baseline_obs,
            "baseline_stresses": extract_stress(baseline_probe_out, divide),
        }
        result["probe"] = entry
        if expected_ratio == 1.0 and comparison["mismatch_indices"]:
            integrity_errors.append({
                "case": case_name,
                "kind": "unexpected_output_change_vs_baseline_probe",
                "material_pair": material_info["pair"],
                "expected_material_ratio": expected_ratio,
                "mismatch_count": comparison["mismatch_count"],
                "first_mismatch_indices": comparison["mismatch_indices"][:20],
                "max_abs_diff": comparison["max_abs_diff"],
            })
    if baseline_product_out is not None:
        comparison = compare_outputs(
            current_product_out, baseline_product_out,
            allow_matching_nonfinite=allow_matching_nonfinite,
        )
        entry = {
            "complete_284_comparison": comparison,
            "baseline_stresses": extract_stress(baseline_product_out, divide),
        }
        result["product"] = entry
        if expected_ratio == 1.0 and comparison["mismatch_indices"]:
            integrity_errors.append({
                "case": case_name,
                "kind": "unexpected_output_change_vs_baseline_product",
                "material_pair": material_info["pair"],
                "expected_material_ratio": expected_ratio,
                "mismatch_count": comparison["mismatch_count"],
                "first_mismatch_indices": comparison["mismatch_indices"][:20],
                "max_abs_diff": comparison["max_abs_diff"],
            })
    return result


def run_external_case(
    case, probe, product, divide, baseline_probe, baseline_product,
    formula_errors, integrity_errors,
):
    name = case["name"]
    kwargs = case["build_kwargs"]
    material = case["material"]
    data = build_case(**kwargs)

    probe_out, probe_input_ok = call_public(probe, divide, data)
    probe_obs_list = read_observer(probe)
    product_out, product_input_ok = call_public(product, divide, data)
    probe_obs = observer_dict(probe_obs_list)

    baseline_probe_out = None
    baseline_probe_obs_list = None
    baseline_product_out = None
    if baseline_probe is not None:
        baseline_probe_out, baseline_probe_input_ok = call_public(
            baseline_probe, divide, data
        )
        baseline_probe_obs_list = read_observer(baseline_probe)
        if not baseline_probe_input_ok:
            integrity_errors.append({
                "case": name, "kind": "baseline_probe_input_array_mutated",
            })
    if baseline_product is not None:
        baseline_product_out, baseline_product_input_ok = call_public(
            baseline_product, divide, data
        )
        if not baseline_product_input_ok:
            integrity_errors.append({
                "case": name, "kind": "baseline_product_input_array_mutated",
            })

    if not probe_input_ok or not product_input_ok:
        integrity_errors.append({
            "case": name,
            "kind": "input_array_mutated",
            "probe_input_unchanged": probe_input_ok,
            "product_input_unchanged": product_input_ok,
        })

    probe_nonfinite = [
        i for i, v in enumerate(probe_out) if not math.isfinite(v)
    ]
    product_nonfinite = [
        i for i, v in enumerate(product_out) if not math.isfinite(v)
    ]
    if set(probe_nonfinite) - EXCLUDED_SPUR_GEOMETRY:
        integrity_errors.append({
            "case": name,
            "kind": "nonfinite_probe_output",
            "indices": probe_nonfinite,
        })
    if set(product_nonfinite) - EXCLUDED_SPUR_GEOMETRY:
        integrity_errors.append({
            "case": name,
            "kind": "nonfinite_product_output",
            "indices": product_nonfinite,
        })
    product_probe = compare_outputs(
        probe_out, product_out, allow_matching_nonfinite=False
    )
    if product_probe["mismatch_indices"]:
        integrity_errors.append({
            "case": name,
            "kind": "product_probe_output_mismatch",
            "mismatch_count": product_probe["mismatch_count"],
            "first_mismatch_indices": product_probe["mismatch_indices"][:20],
            "max_abs_diff": product_probe["max_abs_diff"],
        })

    condition_ok, condition_details = condition_checks(
        kwargs, probe_obs, divide
    )
    if not all(condition_ok.values()):
        integrity_errors.append({
            "case": name,
            "kind": "observer_condition_mismatch",
            "details": condition_details,
        })

    ref = independent_external(kwargs)
    pair = material["pair"]
    checks = {
        "q_p": close(probe_obs["q_p"], ref["q_p"], 1e-10, 1e-12),
        "c_thp": close(probe_obs["c_thp"], ref["c_thp"], 1e-10, 1e-10),
        "C_M": close(probe_obs["C_M"], ref["C_M"], 1e-12, 1e-12),
        "C_R": close(probe_obs["C_R"], ref["C_R"], 1e-12, 1e-12),
        "C_B": close(probe_obs["C_B"], ref["C_B"], 1e-10, 1e-10),
        "Xi_alpha_independent": close(
            probe_obs["Xi_alpha"], ref["xi_alpha"], 1e-9, 1e-9
        ),
        "c_p": close(probe_obs["c_p"], ref["c_p"], 1e-10, 1e-10),
        "c_gamaalpha": close(
            probe_obs["c_gamaalpha"], ref["c_gamaalpha"], 1e-9, 1e-9
        ),
        "c_gama_beta": close(
            probe_obs["c_gama_beta"], ref["c_gama_beta"], 1e-9, 1e-9
        ),
    }

    def add_formula_error(kind, observed, expected, **extra):
        entry = {
            "case": name,
            "kind": kind,
            "material_pair": pair,
            "load_level": case["load_level"],
            "observed": observed,
            "expected": expected,
        }
        entry.update(extra)
        formula_errors.append(entry)

    if not checks["q_p"]:
        add_formula_error("q_p_mismatch", probe_obs["q_p"], ref["q_p"])
    if not checks["c_thp"]:
        add_formula_error("c_thp_mismatch", probe_obs["c_thp"], ref["c_thp"])
    if not checks["C_M"]:
        add_formula_error("C_M_mismatch", probe_obs["C_M"], ref["C_M"])
    if not checks["C_R"]:
        add_formula_error("C_R_mismatch", probe_obs["C_R"], ref["C_R"])
    if not checks["C_B"]:
        add_formula_error("C_B_mismatch", probe_obs["C_B"], ref["C_B"])
    if not checks["Xi_alpha_independent"]:
        add_formula_error(
            "Xi_alpha_independent_mismatch", probe_obs["Xi_alpha"],
            ref["xi_alpha"],
        )

    obs_cp = probe_obs["c_p"]
    exp_cp = ref["c_p"]
    steel_base_cp = ref["c_p_steel_baseline"]
    expected_ratio = ref["expected_material_ratio"]
    obs_ratio = (
        obs_cp / steel_base_cp
        if math.isfinite(obs_cp) and math.isfinite(steel_base_cp)
        and steel_base_cp != 0.0 else None
    )
    if not checks["c_p"]:
        if expected_ratio != 1.0 and close(
            obs_cp, steel_base_cp, rel_tol=1e-9, abs_tol=1e-9
        ):
            kind = "missing_material_multiplier"
        elif expected_ratio == 1.0 and obs_ratio is not None and (
            close(obs_ratio, RATIO_GG_GG, 1e-6, 1e-6)
            or close(obs_ratio, RATIO_STEEL_GG, 1e-6, 1e-6)
        ):
            kind = "unexpected_material_multiplier"
        else:
            kind = "c_p_mismatch"
        add_formula_error(
            kind, obs_cp, exp_cp,
            expected_material_ratio=expected_ratio,
            observed_cp_over_unmultiplied_steel_baseline=obs_ratio,
            unmultiplied_steel_baseline_cp=steel_base_cp,
            low_load_factor=ref["low_load_factor"],
            support_status=material["support_status"],
        )
    if checks["c_p"]:
        if not checks["c_gamaalpha"]:
            add_formula_error(
                "c_gamaalpha_mismatch", probe_obs["c_gamaalpha"],
                ref["c_gamaalpha"],
            )
        if not checks["c_gama_beta"]:
            add_formula_error(
                "c_gama_beta_mismatch", probe_obs["c_gama_beta"],
                ref["c_gama_beta"],
            )

    # Independent c_p -> c_gamma -> n_E1 record plus observed coupled factors
    # and stresses.  Coupled factors are observations, not a full Method B
    # independent recomputation.
    stress = extract_stress(probe_out, divide)
    steel_base_cga = ref["c_gamaalpha_steel_baseline"]
    cga_ratio_expected = ref["c_gamaalpha"] / steel_base_cga
    cga_ratio_observed = probe_obs["c_gamaalpha"] / steel_base_cga
    nE_from_observed_cga = (
        30000.0 / math.pi / kwargs["z1"]
        * math.sqrt(probe_obs["c_gamaalpha"] / ref["m_red"])
    )
    propagation = {
        "chain": (
            "c_p -> c_gamaalpha (Eq93/94) -> n_E1 (Eq6); c_p -> "
            "c_gama_beta -> Kv/KHbeta/KFbeta/KHalpha/KFalpha -> "
            "sigma_H/sigma_F"
        ),
        "c_p_ratio_to_unmultiplied_steel_baseline": {
            "expected": expected_ratio,
            "observed": obs_ratio,
        },
        "c_gamaalpha_ratio_to_steel_baseline": {
            "expected": cga_ratio_expected,
            "observed": cga_ratio_observed,
        },
        "c_gama_beta_ratio_to_steel_baseline": {
            "expected": ref["c_gama_beta"] / (0.85 * steel_base_cga),
            "observed": probe_obs["c_gama_beta"] / (0.85 * steel_base_cga),
        },
        "n_E1_reference_expected_rpm": ref["n_E1_ref"],
        "n_E1_reference_steel_baseline_rpm": ref["steel_n_E1_ref"],
        "n_E1_reference_from_observed_c_gamaalpha_rpm": nE_from_observed_cga,
        "n_E1_ratio_to_steel_baseline": {
            "expected": ref["n_E1_ref"] / ref["steel_n_E1_ref"],
            "from_observed_c_gamaalpha": nE_from_observed_cga
            / ref["steel_n_E1_ref"],
        },
        "load_factors_observed": {
            "K_v": probe_obs["K_v"],
            "K_Hbeta": probe_obs["K_Hbeta"],
            "K_Fbeta": probe_obs["K_Fbeta"],
            "K_Halpha": probe_obs["K_Halpha"],
            "K_Falpha": probe_obs["K_Falpha"],
        },
        "stresses_observed": stress,
        "note": (
            "n_E1 reference is independently computed from Eq.(6) with "
            "solid-gear m_red from fixture geometry/density; load factors and "
            "stresses are observed coupled outputs. MaterialType also enters "
            "running-in branches, so stress direction is not claimed monotonic."
        ),
    }

    baseline_result = compare_baseline(
        name, material, probe_out, product_out,
        baseline_probe_out, baseline_probe_obs_list, baseline_product_out,
        divide, internal=False, integrity_errors=integrity_errors,
    )

    return {
        "name": name,
        "group": case["group"],
        "kind": "external",
        "load_level": case["load_level"],
        "material": material,
        "note": case["note"],
        "input_conditions": {
            "z1": kwargs["z1"], "z2": kwargs["z2"],
            "mn": kwargs["mn"], "alpha_deg": kwargs["alpha_deg"],
            "beta_deg": kwargs["beta_deg"], "x1": kwargs["x1"],
            "x2": kwargs["x2"], "b1": kwargs["b1"], "b2": kwargs["b2"],
            "h_ax1": kwargs["h_ax1"], "cx1": kwargs["cx1"],
            "h_ax2": kwargs["h_ax2"], "cx2": kwargs["cx2"],
            "D_i1": kwargs["D_i1"], "D_i2": kwargs["D_i2"],
            "Ex1": kwargs["E1"], "Ex2": kwargs["E2"],
            "nu1": kwargs["nu1"], "nu2": kwargs["nu2"],
            "KA": kwargs["KA"], "K_gamma": kwargs["Kgamma"],
            "torque_Nm": kwargs["torque"], "nP": kwargs["nP"],
            "reference_contract": (
                "174 raw inputs / 34 divide indices / 284 public outputs"
            ),
        },
        "independent_reference": ref,
        "observed_stiffness": probe_obs,
        "observed_stiffness_25_raw": probe_obs_list,
        "observed_stresses": stress,
        "checks": checks,
        "condition_checks": condition_ok,
        "condition_details": condition_details,
        "propagation_record": propagation,
        "product_probe_comparison": product_probe,
        "inputs_unchanged": {
            "probe": probe_input_ok, "product": product_input_ok,
        },
        "nonfinite": {
            "probe_indices": probe_nonfinite,
            "product_indices": product_nonfinite,
        },
        "probe_output_284": probe_out,
        "product_output_284": product_out,
        "baseline_comparison": baseline_result,
    }


def run_internal_case(
    case, probe, product, divide, baseline_probe, baseline_product,
    formula_errors, integrity_errors,
):
    name = case["name"]
    kwargs = case["build_kwargs"]
    material = case["material"]
    data = build_case(**kwargs)

    probe_out, probe_input_ok = call_public(probe, divide, data)
    probe_obs_list = read_observer(probe)
    product_out, product_input_ok = call_public(product, divide, data)
    probe_obs = observer_dict(probe_obs_list)

    baseline_probe_out = None
    baseline_probe_obs_list = None
    baseline_product_out = None
    if baseline_probe is not None:
        baseline_probe_out, baseline_probe_input_ok = call_public(
            baseline_probe, divide, data
        )
        baseline_probe_obs_list = read_observer(baseline_probe)
        if not baseline_probe_input_ok:
            integrity_errors.append({
                "case": name, "kind": "baseline_probe_input_array_mutated",
            })
    if baseline_product is not None:
        baseline_product_out, baseline_product_input_ok = call_public(
            baseline_product, divide, data
        )
        if not baseline_product_input_ok:
            integrity_errors.append({
                "case": name, "kind": "baseline_product_input_array_mutated",
            })

    if not probe_input_ok or not product_input_ok:
        integrity_errors.append({
            "case": name,
            "kind": "input_array_mutated",
            "probe_input_unchanged": probe_input_ok,
            "product_input_unchanged": product_input_ok,
        })

    # Internal public strength outputs include unrelated non-finite diagnostic
    # entries; do not infer complete internal strength.  Only stiffness-related
    # observer fields must be finite, and probe/product must agree on finite slots; non-finite public slots are excluded, not passed.
    stiffness_observer_finite = all(
        math.isfinite(probe_obs_list[i]) for i in range(23)
    )
    if not stiffness_observer_finite:
        integrity_errors.append({
            "case": name,
            "kind": "nonfinite_internal_stiffness_observer",
            "observer_25": probe_obs_list,
        })
    product_probe = compare_outputs(
        probe_out, product_out, allow_matching_nonfinite=True
    )
    if product_probe["mismatch_indices"]:
        integrity_errors.append({
            "case": name,
            "kind": "product_probe_output_mismatch",
            "mismatch_count": product_probe["mismatch_count"],
            "first_mismatch_indices": product_probe["mismatch_indices"][:20],
            "max_abs_diff": product_probe["max_abs_diff"],
        })

    condition_ok, condition_details = condition_checks(
        kwargs, probe_obs, divide
    )
    if not all(condition_ok.values()):
        integrity_errors.append({
            "case": name,
            "kind": "observer_condition_mismatch",
            "details": condition_details,
        })

    ref = independent_internal_fixed(kwargs)
    xi_alpha = probe_obs["Xi_alpha"]
    c_gamaalpha_ref, c_gama_beta_ref, c_gamma_branch = eq93_cgammas(
        ref["c_p"], xi_alpha, math.radians(kwargs["beta_deg"])
    )
    ref["xi_alpha_condition_observed"] = xi_alpha
    ref["c_gamaalpha"] = c_gamaalpha_ref
    ref["c_gama_beta"] = c_gama_beta_ref
    ref["c_gamma_branch"] = c_gamma_branch

    checks = {
        "zn1_finite_geometry": close(probe_obs["zn1"], ref["zn1"], 1e-10, 1e-10),
        "zn2_finite_geometry_preserved": close(
            probe_obs["zn2"], ref["zn2"], 1e-10, 1e-10
        ),
        "q_p": close(probe_obs["q_p"], ref["q_p"], 1e-10, 1e-12),
        "c_thp": close(probe_obs["c_thp"], ref["c_thp"], 1e-10, 1e-10),
        "C_M": close(probe_obs["C_M"], ref["C_M"], 1e-12, 1e-12),
        "C_R": close(probe_obs["C_R"], ref["C_R"], 1e-12, 1e-12),
        "C_B": close(probe_obs["C_B"], ref["C_B"], 1e-10, 1e-10),
        "c_p": close(probe_obs["c_p"], ref["c_p"], 1e-10, 1e-10),
        "c_gamaalpha": close(
            probe_obs["c_gamaalpha"], ref["c_gamaalpha"], 1e-9, 1e-9
        ),
        "c_gama_beta": close(
            probe_obs["c_gama_beta"], ref["c_gama_beta"], 1e-9, 1e-9
        ),
    }

    def add_formula_error(kind, observed, expected, **extra):
        entry = {
            "case": name,
            "kind": kind,
            "material_pair": material["pair"],
            "load_level": case["load_level"],
            "observed": observed,
            "expected": expected,
        }
        entry.update(extra)
        formula_errors.append(entry)

    if not checks["zn1_finite_geometry"]:
        add_formula_error("zn1_mismatch", probe_obs["zn1"], ref["zn1"])
    if not checks["zn2_finite_geometry_preserved"]:
        add_formula_error(
            "zn2_finite_geometry_not_preserved", probe_obs["zn2"], ref["zn2"]
        )
    if not checks["q_p"]:
        if close(probe_obs["q_p"], ref["q_if_finite_wheel"], 1e-10, 1e-12):
            kind = "nc08_internal_finite_zn2_terms_not_zeroed"
        else:
            kind = "q_p_mismatch"
        add_formula_error(
            kind, probe_obs["q_p"], ref["q_p"],
            q_prime_if_finite_wheel_kept=ref["q_if_finite_wheel"],
        )
    if not checks["c_thp"]:
        add_formula_error("c_thp_mismatch", probe_obs["c_thp"], ref["c_thp"])
    if not checks["C_M"]:
        add_formula_error("C_M_mismatch", probe_obs["C_M"], ref["C_M"])
    if not checks["C_R"]:
        add_formula_error("C_R_mismatch", probe_obs["C_R"], ref["C_R"])
    if not checks["C_B"]:
        add_formula_error("C_B_mismatch", probe_obs["C_B"], ref["C_B"])
    if not checks["c_p"]:
        add_formula_error("c_p_mismatch", probe_obs["c_p"], ref["c_p"])
    if checks["c_p"]:
        if not checks["c_gamaalpha"]:
            add_formula_error(
                "c_gamaalpha_mismatch", probe_obs["c_gamaalpha"],
                ref["c_gamaalpha"],
            )
        if not checks["c_gama_beta"]:
            add_formula_error(
                "c_gama_beta_mismatch", probe_obs["c_gama_beta"],
                ref["c_gama_beta"],
            )

    baseline_result = compare_baseline(
        name, material, probe_out, product_out,
        baseline_probe_out, baseline_probe_obs_list, baseline_product_out,
        divide, internal=True, integrity_errors=integrity_errors,
    )

    # Optional controlled x2=0.2 shift through the existing probe helper, if
    # exported.  This keeps geometry initialized at x=0 and exercises the
    # zeroing of C7*x2/zn2 in q_p while finite zn2 remains -80.
    controlled_shift = {"applied": False}
    if has_export(probe, "ExistingStiffnessShift"):
        x2_shift = 0.2
        probe.ExistingStiffnessShift.argtypes = [P]
        probe.ExistingStiffnessShift.restype = None
        probe.ExistingStiffnessShift((D * 2)(0.0, x2_shift))
        shift_obs_list = read_observer(probe)
        shift_obs = observer_dict(shift_obs_list)
        shift_ref = independent_internal_fixed(kwargs, x2_override=x2_shift)
        shift_checks = {
            "x2_controlled": close(shift_obs["x2"], x2_shift, 1e-12, 1e-12),
            "zn2_finite_geometry_preserved": close(
                shift_obs["zn2"], shift_ref["zn2"], 1e-10, 1e-10
            ),
            "q_p": close(shift_obs["q_p"], shift_ref["q_p"], 1e-10, 1e-12),
            "c_thp": close(
                shift_obs["c_thp"], shift_ref["c_thp"], 1e-10, 1e-10
            ),
            "C_B": close(shift_obs["C_B"], shift_ref["C_B"], 1e-10, 1e-10),
            "c_p": close(shift_obs["c_p"], shift_ref["c_p"], 1e-10, 1e-10),
        }
        controlled_shift = {
            "applied": True,
            "source": "ExistingStiffnessShift([0.0, 0.2]) after public init",
            "observer": shift_obs,
            "observer_25_raw": shift_obs_list,
            "reference": shift_ref,
            "checks": shift_checks,
        }
        if not all(shift_checks.values()):
            add_formula_error(
                "nc08_internal_controlled_x2_mismatch",
                shift_obs["q_p"], shift_ref["q_p"],
                details=shift_checks,
            )
    else:
        controlled_shift = {
            "applied": False,
            "reason": (
                "probe does not export ExistingStiffnessShift; controlled "
                "x2=0.2 shift skipped, base internal case still checks C3/zn2 "
                "zeroing"
            ),
        }

    return {
        "name": name,
        "group": case["group"],
        "kind": "internal_nc08_stiffness_only",
        "load_level": case["load_level"],
        "material": material,
        "note": case["note"],
        "input_conditions": {
            "z1": kwargs["z1"], "z2": kwargs["z2"],
            "mn": kwargs["mn"], "alpha_deg": kwargs["alpha_deg"],
            "beta_deg": kwargs["beta_deg"], "x1": kwargs["x1"],
            "x2": kwargs["x2"], "b1": kwargs["b1"], "b2": kwargs["b2"],
            "h_ax1": kwargs["h_ax1"], "cx1": kwargs["cx1"],
            "h_ax2": kwargs["h_ax2"], "cx2": kwargs["cx2"],
            "D_i1": kwargs["D_i1"], "D_i2": kwargs["D_i2"],
            "Ex1": kwargs["E1"], "Ex2": kwargs["E2"],
            "nu1": kwargs["nu1"], "nu2": kwargs["nu2"],
            "KA": kwargs["KA"], "K_gamma": kwargs["Kgamma"],
            "torque_Nm": kwargs["torque"], "nP": kwargs["nP"],
        },
        "independent_reference": ref,
        "observed_stiffness": probe_obs,
        "observed_stiffness_25_raw": probe_obs_list,
        "observed_stresses_diagnostic_only": extract_stress(probe_out, divide),
        "checks": checks,
        "condition_checks": condition_ok,
        "condition_details": condition_details,
        "controlled_x2_shift": controlled_shift,
        "product_probe_comparison_nan_aware": product_probe,
        "inputs_unchanged": {
            "probe": probe_input_ok, "product": product_input_ok,
        },
        "probe_nonfinite_public_indices": [
            i for i, v in enumerate(probe_out) if not math.isfinite(v)
        ],
        "product_nonfinite_public_indices": [
            i for i, v in enumerate(product_out) if not math.isfinite(v)
        ],
        "probe_output_284": probe_out,
        "product_output_284": product_out,
        "baseline_comparison": baseline_result,
    }


def main():
    parser = argparse.ArgumentParser(
        description=(
            "Independent ISO 6336-1:2019 material c_p ratio regression"
        )
    )
    parser.add_argument("--probe", type=Path, required=True,
                        help="ExistingCodeProbe.dll with CalInvGearStress2 and ExistingObservedStiffness")
    parser.add_argument("--product", type=Path, required=True,
                        help="product RVReducerBasic.dll")
    parser.add_argument("--output", type=Path, required=True,
                        help="JSON result path")
    parser.add_argument("--dependency-dir", action="append", default=[],
                        help="extra DLL search directory; repeatable")
    parser.add_argument("--allow-differences", action="store_true",
                        help=(
                            "record deterministic pre-fix missing material "
                            "multiplier differences and exit 0 only if no other "
                            "formula or integrity error remains"
                        ))
    parser.add_argument("--baseline-probe", type=Path, default=None,
                        help="optional reference probe DLL for full 284-output comparison")
    parser.add_argument("--baseline-product", type=Path, default=None,
                        help="optional reference product DLL for full 284-output comparison")
    args = parser.parse_args()

    for label, path in (
        ("Probe", args.probe), ("Product", args.product),
        ("Baseline probe", args.baseline_probe),
        ("Baseline product", args.baseline_product),
    ):
        if path is not None and not path.is_file():
            raise SystemExit("%s DLL missing: %s" % (label, path))

    divide = load_divide()
    handles, directories = configure_loaders(
        [args.probe, args.product, args.baseline_probe, args.baseline_product],
        args.dependency_dir,
    )
    probe = load_probe(args.probe)
    product = load_product(args.product)
    baseline_probe = (
        load_probe(args.baseline_probe) if args.baseline_probe else None
    )
    baseline_product = (
        load_product(args.baseline_product) if args.baseline_product else None
    )

    baseline_info = {}
    if args.baseline_probe is not None:
        baseline_info["probe"] = {
            "path": str(args.baseline_probe.resolve()),
            "sha256": sha256_file(args.baseline_probe),
            "same_file_as_current_probe": (
                args.baseline_probe.resolve() == args.probe.resolve()
            ),
        }
    if args.baseline_product is not None:
        baseline_info["product"] = {
            "path": str(args.baseline_product.resolve()),
            "sha256": sha256_file(args.baseline_product),
            "same_file_as_current_product": (
                args.baseline_product.resolve() == args.product.resolve()
            ),
        }
    baseline_info["note"] = (
        "Full 284-output baseline comparison records delta/unchanged groups; "
        "same-source comparison is not independent strength proof."
    )

    cases = make_cases()
    records = []
    formula_errors = []
    integrity_errors = []

    for case in cases:
        if case["kind"] == "external":
            record = run_external_case(
                case, probe, product, divide, baseline_probe, baseline_product,
                formula_errors, integrity_errors,
            )
        else:
            record = run_internal_case(
                case, probe, product, divide, baseline_probe, baseline_product,
                formula_errors, integrity_errors,
            )
        records.append(record)

    blocking_formula_errors = [
        e for e in formula_errors
        if not (
            args.allow_differences
            and e["kind"] in ALLOWED_PRE_FIX_ERROR_KINDS
        )
    ]
    failed = bool(integrity_errors) or bool(blocking_formula_errors)
    error_kind_counts = {}
    for entry in formula_errors:
        error_kind_counts[entry["kind"]] = (
            error_kind_counts.get(entry["kind"], 0) + 1
        )
    group_counts = {}
    for record in records:
        group_counts[record["group"]] = group_counts.get(record["group"], 0) + 1

    # Compact deterministic numerical reference for high/low/critical baseline.
    baseline_reference = {}
    for record in records:
        if record["name"] in (
            "steel_1_1_high_T100", "steel_1_1_low_T20",
            "steel_1_1_critical100_T32",
            "GG7_7_high_T100", "GG7_7_low_T20",
            "GG7_7_critical100_T32",
            "nc08_internal_steel_1_1_controlled",
        ):
            ref = record["independent_reference"]
            baseline_reference[record["name"]] = {
                "material_pair": record["material"]["pair"],
                "q_p": ref["q_p"],
                "c_thp": ref["c_thp"],
                "C_B": ref["C_B"],
                "low_load_factor": ref["low_load_factor"],
                "specific_load_N_per_mm": ref["specific_load"],
                "c_p": ref["c_p"],
                "c_gamaalpha": ref.get("c_gamaalpha"),
                "c_gama_beta": ref.get("c_gama_beta"),
                "n_E1_ref_rpm": ref.get("n_E1_ref"),
            }

    result = {
        "scope": (
            "Independent ctypes regression for ISO 6336-1:2019 edition "
            "9.3.2.6 c) literal material ratios 0.74/0.59 and e) Eq.(92) "
            "low-load factor on existing 174/34 public contract; legal "
            "external fixture, all 9 steel classes x GG both orders, GG/GG, "
            "representative steel/steel, retained 3..6 uncovered pairs and "
            "one NC-08 internal stiffness controlled case only."
        ),
        "standard_references": {
            "ISO6336-1_9.3.2.6c_eq90_91": (
                "PDF84 / printed76; literal (E/E_St)=0.74 steel/grey cast "
                "iron and 0.59 grey/grey cast iron; E_St numeric value is "
                "not defined by ISO6336-1 and is not guessed"
            ),
            "ISO6336-1_9.3.2.6e_eq92": "PDF85 / printed77 low-load branch",
            "ISO6336-1_Table13_eq82_89": (
                "PDF81 / printed73 Table 13; Eq.(82)-(89) q, c_th, C_B "
                "and c_p"
            ),
            "ISO6336-1_eq93_94_c_gamma": (
                "PDF85 / printed77 c_gammaalpha/c_gamma_beta relation used "
                "by existing expression"
            ),
            "prior_audit": (
                "tests/ISO6336ExistingCodeAudit/dsh_nc06_next_dec15/report.md"
            ),
        },
        "literal_material_rule_under_test": {
            "GG7_GG7_ratio": RATIO_GG_GG,
            "GG7_with_explicit_steel_ratio": RATIO_STEEL_GG,
            "explicit_steel_classes": list(EXPLICIT_STEEL_CLASSES),
            "both_orders_covered": True,
            "steel_steel_ratio": 1.0,
            "classes_3_to_6_and_other_uncovered_ratio": 1.0,
            "classes_3_to_6_claim": (
                "retained, not claimed supported by the two literal ratios"
            ),
            "applied_before_low_load_eq92": True,
            "no_Est_numeric_assumption": True,
        },
        "boundaries_and_limits": [
            "Only ISO 6336-1 PDF84/printed76 literal 0.74 steel/GG and 0.59 GG/GG ratios are tested; general Eq.(91) from input Ex with an assumed E_St is not claimed.",
            "MaterialType 3..6 (GTS/GGG) and other uncovered combinations are retained at ratio 1.0 and are not treated as supported.",
            "Fixture holds Ex=206000, Prxy=0.3 and material strength fields equal across material classes so the literal MaterialType multiplier is isolated; this is not an E-based Eq.(91) proof.",
            "Non-steel bending material branches may not apply; no full non-steel strength qualification is claimed and no unverified unrelated slot is certified.",
            "c_p->c_gammaalpha->n_E1 reference is independently recomputed; coupled Kv/KHbeta/KFbeta/KHalpha/KFalpha and stresses are observed, not a full independent Method B recomputation. Final stress direction is not inferred monotonic.",
            "NC-08 internal case is one controlled stiffness case only; unrelated internal public outputs contain non-finite diagnostics and no complete internal strength acceptance is extrapolated.",
            "Six beta=0 spur geometry slots 9/53/54/151/195/196 are excluded, not accepted as successful comparisons. Internal non-finite public slots are likewise outside stiffness acceptance.",
            "Only legal finite inputs are covered; bad inputs, robustness and NaN/Inf rejection contracts are not tested.",
            "Baseline full-284 comparison records delta/unchanged groups; same-source comparison is not independent strength proof.",
            "No product source/DLL/UI was modified, built, deployed or committed by this regression task.",
        ],
        "inputs": {
            "fixture_template": str(TEMPLATE_PATH),
            "divide_contract": divide,
            "input_count": 174,
            "divide_count": 34,
            "output_count": 284,
            "observer_field_count": 25,
            "probe_dll": str(args.probe.resolve()),
            "probe_sha256": sha256_file(args.probe),
            "product_dll": str(args.product.resolve()),
            "product_sha256": sha256_file(args.product),
            "dependency_dirs": [str(d) for d in directories],
            "baseline": baseline_info,
        },
        "allow_differences": bool(args.allow_differences),
        "allowed_pre_fix_error_kinds": sorted(ALLOWED_PRE_FIX_ERROR_KINDS),
        "case_counts": {
            "total": len(records),
            "by_group": group_counts,
        },
        "baseline_numerical_references": baseline_reference,
        "formula_errors": formula_errors,
        "formula_error_kind_counts": error_kind_counts,
        "blocking_formula_error_count": len(blocking_formula_errors),
        "integrity_errors": integrity_errors,
        "errors": formula_errors + integrity_errors,
        "cases": records,
        "summary": {
            "case_count": len(records),
            "formula_difference_count": len(formula_errors),
            "formula_difference_kinds": error_kind_counts,
            "allowed_pre_fix_difference_count": (
                len(formula_errors) - len(blocking_formula_errors)
            ),
            "blocking_formula_error_count": len(blocking_formula_errors),
            "integrity_error_count": len(integrity_errors),
            "allow_differences": bool(args.allow_differences),
            "failed": failed,
            "exit_code": 1 if failed else 0,
            "passing_meaning": (
                "For the fixed build, every c_p/q/c_th/C_B/c_gamma check "
                "matches independent ISO arithmetic with literal material "
                "ratios and Eq.(92); observer/product finite outputs correspond (six singular spur geometry slots excluded); "
                "steel/steel and retained 3..6 cases are unchanged; NC-08 "
                "controlled stiffness remains valid. Before the fix only "
                "missing_material_multiplier formula differences are allowed "
                "with --allow-differences."
            ),
        },
    }

    args.output.write_text(
        json.dumps(safe_json(result), indent=2, ensure_ascii=False,
                   allow_nan=False),
        encoding="utf-8",
    )
    print(
        "Material stiffness regression: %d cases (%s); formula differences=%d "
        "kinds=%s; blocking formula=%d; integrity=%d; allow_differences=%s; "
        "exit=%d"
        % (
            len(records), json.dumps(group_counts, ensure_ascii=False),
            len(formula_errors),
            json.dumps(error_kind_counts, ensure_ascii=False),
            len(blocking_formula_errors), len(integrity_errors),
            args.allow_differences, 1 if failed else 0,
        )
    )
    for entry in formula_errors[:15]:
        print(
            "FORMULA_DIFF",
            entry["case"],
            "kind=", entry["kind"],
            "pair=", entry.get("material_pair"),
            "observed=", safe_json(entry.get("observed")),
            "expected=", safe_json(entry.get("expected")),
            "expected_ratio=", safe_json(
                entry.get("expected_material_ratio")
            ),
            "observed_ratio=", safe_json(
                entry.get("observed_cp_over_unmultiplied_steel_baseline")
            ),
        )
    for entry in integrity_errors[:20]:
        print("INTEGRITY", json.dumps(safe_json(entry), ensure_ascii=False))
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
