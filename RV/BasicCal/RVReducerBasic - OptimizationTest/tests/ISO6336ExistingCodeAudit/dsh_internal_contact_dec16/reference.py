#!/usr/bin/env python3
"""Independent nominal internal-spur-gear geometry reference for ISO 6336-2 ZB/ZD.

Pure Python standard library (math/json/pathlib only).  This script does NOT
load any DLL, does NOT use ctypes, and does NOT copy values from product
outputs.  It constructs a nominal external pinion + internal ring gear spur
pair from raw geometry, builds the line of action, locates C/B/D, evaluates
curvature radii and signed relative curvature, and cross-checks the algebraic
curvature-ratio form of ISO 6336-2:2019 formulas (17)/(18).

Conventions used here:
  * z1 > 0 is the external pinion; z2 < 0 denotes the internal ring gear.
  * Standard centre distance a = m_n * (|z2| - z1) / 2, x1 = x2 = 0,
    beta = 0, alpha_n = 20 deg, full-depth addendum h_a* = 1.
  * Positive magnitude curvature radii rho1, rho2 are measured along the
    line of action from the respective base-circle tangent points.  For an
    internal mesh both tangent points lie on the same side of pitch C, so
    rho2 - rho1 = a * sin(alpha_wt) is constant along the path.
  * Signed curvature uses positive curvature for the external convex pinion
    flank and negative curvature for the internal concave ring flank:
        rho1_signed = +rho1,  rho2_signed = -rho2
    and the Hertz relative curvature is
        1/rho_red = 1/rho1_signed + 1/rho2_signed = 1/rho1 - 1/rho2.
"""

import json
import math
from pathlib import Path


DEG = math.pi / 180.0


def _close(a, b, rel=1e-12, abs_=1e-12):
    return abs(a - b) <= max(abs_, rel * max(abs(a), abs(b)))


def _require(cond, message):
    if not cond:
        raise AssertionError(message)


def calc_internal_case(case_id, z1, z2, mn=4.0, alpha_deg=20.0,
                       h_a_star=1.0, c_star=0.25, width=40.0,
                       role="sensitivity"):
    _require(z1 > 0 and z2 < 0, "internal case requires z1 > 0 and z2 < 0")
    _require(mn > 0 and 0.0 < alpha_deg < 90.0, "invalid module/pressure angle")

    alpha = alpha_deg * DEG
    alpha_t = alpha  # beta = 0 (spur)
    z2_abs = -z2

    # Reference (pitch) geometry of the external pinion and internal ring.
    r1 = mn * z1 / 2.0
    r2 = mn * z2_abs / 2.0
    d1 = 2.0 * r1
    d2 = 2.0 * r2
    rb1 = r1 * math.cos(alpha_t)
    rb2 = r2 * math.cos(alpha_t)
    db1 = 2.0 * rb1
    db2 = 2.0 * rb2

    # Standard internal centre distance and standard working pressure angle.
    a_w = r2 - r1
    cos_awt = (rb2 - rb1) / a_w
    _require(-1.0 < cos_awt < 1.0, "invalid internal centre distance")
    alpha_wt = math.acos(cos_awt)
    _require(_close(alpha_wt, alpha_t, rel=0.0, abs_=1e-14),
             "standard internal centre distance must give alpha_wt = alpha_t")

    # Transverse base pitch.
    p_bt = math.pi * mn * math.cos(alpha_t)

    # Addendum (tip) radii: pinion outward, internal ring tooth tip inward.
    ra1 = r1 + h_a_star * mn
    ra2 = r2 - h_a_star * mn
    _require(ra1 > rb1 and ra2 > rb2, "tip circle below base circle")

    # Involute roll radii at pitch C and at the two tip-circle endpoints.
    rho_C1 = rb1 * math.tan(alpha_wt)
    rho_C2 = rb2 * math.tan(alpha_wt)
    rho_E1 = math.sqrt(ra1 * ra1 - rb1 * rb1)  # pinion tip roll (E)
    rho_A2 = math.sqrt(ra2 * ra2 - rb2 * rb2)  # internal ring tip roll (A)

    # Signed line-of-action coordinate s measured from pitch C toward the
    # pinion tip: rho1(s) = rho_C1 + s, rho2(s) = rho_C2 + s.
    s_ring_tip = rho_A2 - rho_C2   # negative for pitch inside path
    s_pinion_tip = rho_E1 - rho_C1  # positive for pitch inside path
    g_alpha = s_pinion_tip - s_ring_tip
    epsilon_alpha = g_alpha / p_bt

    # Check constant difference of magnitudes along the internal line of action.
    span = a_w * math.sin(alpha_wt)
    _require(_close(rho_C2 - rho_C1, span, rel=1e-11, abs_=1e-10),
             "internal roll-radius difference must equal a_w*sin(alpha_wt)")

    # Inner single-pair-contact points:
    #   B: inner point for the pinion = one base pitch from pinion tip E.
    #   D: inner point for the wheel = one base pitch from ring tip A.
    s_B = s_pinion_tip - p_bt
    s_D = s_ring_tip + p_bt
    rho_B1 = rho_C1 + s_B
    rho_B2 = rho_C2 + s_B
    rho_D1 = rho_C1 + s_D
    rho_D2 = rho_C2 + s_D

    pitch_inside_path = (s_ring_tip < 0.0 < s_pinion_tip)
    single_pair_inside = (s_ring_tip <= s_B <= s_pinion_tip and
                          s_ring_tip <= s_D <= s_pinion_tip and s_B <= s_D)
    positive_curvatures = all(v > 0.0 for v in
                              (rho_C1, rho_C2, rho_B1, rho_B2,
                               rho_D1, rho_D2))
    in_6_3_range = (1.0 < epsilon_alpha <= 2.0)

    # No-undercut-shortening check for the external pinion with a standard
    # 20-deg full-depth rack: z_min = 2*h_a*/sin^2(alpha).  z1=20,25,30
    # exceed this limit.  Independent active-start roll is positive too.
    z_min_no_undercut = 2.0 * h_a_star / (math.sin(alpha) ** 2)
    pinion_no_undercut = z1 >= z_min_no_undercut
    rho_pinion_at_ring_tip = rho_C1 + s_ring_tip
    active_start_above_base = rho_pinion_at_ring_tip > 0.0
    # The ring tooth count magnitude is large enough here that no ring-root
    # shortening of the nominal tip-to-tip path is assumed; also verify the
    # nominal path end roll at the opposite tip is positive on the ring.
    rho_ring_at_pinion_tip = rho_C2 + s_pinion_tip
    ring_path_rolls_positive = (rho_A2 > 0.0 and rho_ring_at_pinion_tip > 0.0)
    nominal_undercut_screen = (pinion_no_undercut and active_start_above_base
                              and ring_path_rolls_positive)

    # Curvature ratio form (Figure 3 radius definition / formulas 17, 18).
    # Because rho2 - rho1 = a_w*sin(alpha_wt) is constant for internal mesh,
    # the ratio of relative curvatures reduces to the same product ratio as
    # for the external case when magnitudes are used consistently.
    M1_radius = math.sqrt((rho_C1 * rho_C2) / (rho_B1 * rho_B2))
    M2_radius = math.sqrt((rho_C1 * rho_C2) / (rho_D1 * rho_D2))

    # Signed-curvature cross-check: signed rho2 is negative (concave ring).
    signed_rho_C1, signed_rho_C2 = rho_C1, -rho_C2
    signed_rho_B1, signed_rho_B2 = rho_B1, -rho_B2
    signed_rho_D1, signed_rho_D2 = rho_D1, -rho_D2

    def inv_rho_red(rho1_signed, rho2_signed):
        return 1.0 / rho1_signed + 1.0 / rho2_signed

    inv_rho_red_C = inv_rho_red(signed_rho_C1, signed_rho_C2)
    inv_rho_red_B = inv_rho_red(signed_rho_B1, signed_rho_B2)
    inv_rho_red_D = inv_rho_red(signed_rho_D1, signed_rho_D2)
    rho_red_C = 1.0 / inv_rho_red_C
    rho_red_B = 1.0 / inv_rho_red_B
    rho_red_D = 1.0 / inv_rho_red_D
    M1_signed_ratio = math.sqrt(inv_rho_red_B / inv_rho_red_C)
    M2_signed_ratio = math.sqrt(inv_rho_red_D / inv_rho_red_C)

    # Direct ISO 6336-2:2019 formulas (17)/(18) for cross-check.
    # The sqrt terms are positive radius magnitudes:
    #   sqrt((d_Na/d_b)^2 - 1) = rho_tip / r_b.
    # For an internal gear z2 is negative, so -(eps-1)*2*pi/z2 adds the
    # positive term and yields the ring roll radius at B (or D at tip).
    t1 = math.sqrt((2.0 * ra1 / db1) ** 2 - 1.0)  # rho_E1 / rb1
    t2 = math.sqrt((2.0 * ra2 / db2) ** 2 - 1.0)  # rho_A2 / rb2
    den17_1 = t1 - 2.0 * math.pi / z1
    den17_2 = t2 - (epsilon_alpha - 1.0) * 2.0 * math.pi / z2
    M1_formula17 = math.tan(alpha_wt) / math.sqrt(den17_1 * den17_2)
    den18_1 = t2 - 2.0 * math.pi / z2
    den18_2 = t1 - (epsilon_alpha - 1.0) * 2.0 * math.pi / z1
    M2_formula18 = math.tan(alpha_wt) / math.sqrt(den18_1 * den18_2)

    # Warning-only illustration of what happens if one mechanically plugs
    # unsigned |z2| into external formula (17): the second bracket changes
    # sign convention and no longer equals rho_B2/rb2.
    den17_2_unsigned_z2 = t2 - (epsilon_alpha - 1.0) * 2.0 * math.pi / z2_abs
    M1_formula17_unsigned_z2 = (math.tan(alpha_wt) /
                                math.sqrt(den17_1 * den17_2_unsigned_z2))

    # Spur branch a) of clause 6.3 (1 < eps_alpha <= 2):
    #   if M1 > 1 then ZB = M1 else ZB = 1.
    # This is shown as a CONDITIONAL value if formula (17)/Figure 3b are held
    # applicable to the internal pinion.  The standard explicitly says only
    # ZD = 1 for internal gears; the product currently returns ZB = ZD = 1.
    ZB_conditional_formula17 = max(1.0, M1_formula17)
    ZD_standard_internal_explicit = 1.0
    ZB_product_current_constant = 1.0
    ZD_product_current_constant = 1.0
    delta_ZB_product_minus_conditional = (
        ZB_product_current_constant - ZB_conditional_formula17)
    rel_delta_ZB_vs_conditional = (
        (ZB_product_current_constant - ZB_conditional_formula17) /
        ZB_conditional_formula17)
    pinion_stress_ratio_product_over_conditional = (
        ZB_product_current_constant / ZB_conditional_formula17)

    result = {
        "id": case_id,
        "role": role,
        "input": {
            "z1": z1,
            "z2": z2,
            "mn_mm": mn,
            "alpha_n_deg": alpha_deg,
            "beta_deg": 0.0,
            "x1": 0.0,
            "x2": 0.0,
            "h_a_star": h_a_star,
            "c_star": c_star,
            "width_mm": width,
            "standard_center_distance": True,
        },
        "nominal_geometry_mm_deg": {
            "d1": d1,
            "d2": d2,
            "db1": db1,
            "db2": db2,
            "rb1": rb1,
            "rb2": rb2,
            "ra1_tip": ra1,
            "ra2_tip": ra2,
            "a_w": a_w,
            "alpha_t_deg": alpha_t / DEG,
            "alpha_wt_deg": alpha_wt / DEG,
            "p_bt": p_bt,
            "span_a_w_sin_alpha_wt": span,
        },
        "line_of_action": {
            "coordinate_note": (
                "s measured from pitch C toward pinion tip; "
                "rho1=rho_C1+s, rho2=rho_C2+s; rho2-rho1=a_w*sin(alpha_wt)"),
            "rho_C1": rho_C1,
            "rho_C2": rho_C2,
            "rho_E1_pinion_tip": rho_E1,
            "rho_A2_ring_tip": rho_A2,
            "s_ring_tip": s_ring_tip,
            "s_pinion_tip": s_pinion_tip,
            "g_alpha": g_alpha,
            "epsilon_alpha": epsilon_alpha,
            "pitch_inside_path": pitch_inside_path,
            "single_pair_point_B": {
                "s": s_B,
                "rho_B1": rho_B1,
                "rho_B2": rho_B2,
                "note": "one base pitch from pinion tip E toward root",
            },
            "single_pair_point_D": {
                "s": s_D,
                "rho_D1": rho_D1,
                "rho_D2": rho_D2,
                "note": "one base pitch from ring tip A toward root",
            },
            "single_pair_region": {
                "interval_s": [s_B, s_D],
                "length_mm": s_D - s_B,
                "expected_length_mm": (2.0 - epsilon_alpha) * p_bt,
                "inside_path": single_pair_inside,
                "all_curvatures_positive": positive_curvatures,
            },
            "nominal_undercut_screen": {
                "z_min_no_undercut_full_depth_rack": z_min_no_undercut,
                "pinion_z_above_limit": pinion_no_undercut,
                "pinion_roll_at_ring_tip": rho_pinion_at_ring_tip,
                "ring_roll_at_pinion_tip": rho_ring_at_pinion_tip,
                "active_start_above_base": active_start_above_base,
                "ring_path_rolls_positive": ring_path_rolls_positive,
                "nominal_undercut_screen": nominal_undercut_screen,
            },
            "in_6_3_range_1_lt_eps_le_2": in_6_3_range,
        },
        "signed_curvature": {
            "sign_convention": (
                "external pinion convex positive; internal ring concave "
                "negative; 1/rho_red = 1/rho1_signed + 1/rho2_signed"),
            "signed_rho_C1": signed_rho_C1,
            "signed_rho_C2": signed_rho_C2,
            "signed_rho_B1": signed_rho_B1,
            "signed_rho_B2": signed_rho_B2,
            "signed_rho_D1": signed_rho_D1,
            "signed_rho_D2": signed_rho_D2,
            "inv_rho_red_C": inv_rho_red_C,
            "inv_rho_red_B": inv_rho_red_B,
            "inv_rho_red_D": inv_rho_red_D,
            "rho_red_C": rho_red_C,
            "rho_red_B": rho_red_B,
            "rho_red_D": rho_red_D,
        },
        "curvature_ratio_M": {
            "M1_radius_ratio": M1_radius,
            "M2_radius_ratio": M2_radius,
            "M1_signed_relative_curvature_ratio": M1_signed_ratio,
            "M2_signed_relative_curvature_ratio": M2_signed_ratio,
        },
        "iso_formula_cross_check": {
            "z2_signed_for_formula17_18": z2,
            "M1_formula17_signed_z2": M1_formula17,
            "M2_formula18_signed_z2": M2_formula18,
            "M1_abs_diff_vs_radius": abs(M1_formula17 - M1_radius),
            "M2_abs_diff_vs_radius": abs(M2_formula18 - M2_radius),
            "warning_M1_formula17_if_unsigned_abs_z2_inserted":
                M1_formula17_unsigned_z2,
        },
        "contact_factor_comparison": {
            "branch_note": (
                "spur 1<eps_alpha<=2 branch a: ZB=max(1,M1); standard "
                "explicitly sets internal ZD=1 regardless of M2 formula"),
            "ZB_if_formula17_applicable": ZB_conditional_formula17,
            "ZD_standard_internal_explicit": ZD_standard_internal_explicit,
            "ZB_product_current_constant": ZB_product_current_constant,
            "ZD_product_current_constant": ZD_product_current_constant,
            "ZB_product_minus_conditional_abs":
                delta_ZB_product_minus_conditional,
            "ZB_product_rel_diff_vs_conditional": rel_delta_ZB_vs_conditional,
            "pinion_sigmaH_ratio_product_over_conditional_formula17":
                pinion_stress_ratio_product_over_conditional,
            "wheel_ZD_product_matches_explicit_internal_rule": (
                ZD_product_current_constant == ZD_standard_internal_explicit),
            "note_M2_formula18_not_applied_for_internal_ZD":
                "M2_formula18 is reported only as algebra; clause 6.3 "
                "explicitly requires ZD=1 for internal gears",
        },
    }
    return result


def main():
    cases = [
        calc_internal_case("z20_-80_primary", 20, -80,
                           role="conditional nominal illustration"),
        calc_internal_case("z20_-100_sensitivity", 20, -100,
                           role="sensitivity"),
        calc_internal_case("z25_-100_sensitivity", 25, -100,
                           role="sensitivity"),
        calc_internal_case("z30_-120_sensitivity", 30, -120,
                           role="sensitivity"),
    ]

    checks = []

    def check(name, ok, detail):
        checks.append({"name": name, "ok": bool(ok), "detail": detail})
        _require(ok, name + ": " + str(detail))

    for c in cases:
        cid = c["id"]
        loa = c["line_of_action"]
        geo = c["nominal_geometry_mm_deg"]
        cr = c["curvature_ratio_M"]
        f = c["iso_formula_cross_check"]
        cf = c["contact_factor_comparison"]
        check(cid + "_z_signs",
              c["input"]["z1"] > 0 and c["input"]["z2"] < 0,
              (c["input"]["z1"], c["input"]["z2"]))
        check(cid + "_standard_center_pressure_angle",
              _close(geo["alpha_wt_deg"], c["input"]["alpha_n_deg"],
                     rel=0.0, abs_=1e-12),
              geo["alpha_wt_deg"])
        check(cid + "_epsilon_range",
              loa["in_6_3_range_1_lt_eps_le_2"],
              loa["epsilon_alpha"])
        check(cid + "_pitch_inside_path",
              loa["pitch_inside_path"],
              (loa["s_ring_tip"], loa["s_pinion_tip"]))
        check(cid + "_nominal_undercut_screen",
              loa["nominal_undercut_screen"]["nominal_undercut_screen"],
              loa["nominal_undercut_screen"])
        check(cid + "_B_D_inside_and_positive_curvatures",
              loa["single_pair_region"]["inside_path"] and
              loa["single_pair_region"]["all_curvatures_positive"],
              loa["single_pair_region"])
        check(cid + "_single_pair_length_identity",
              _close(loa["single_pair_region"]["length_mm"],
                     loa["single_pair_region"]["expected_length_mm"],
                     rel=1e-12, abs_=1e-10),
              loa["single_pair_region"]["length_mm"])
        check(cid + "_M1_formula17_matches_radius_ratio",
              _close(cr["M1_radius_ratio"], f["M1_formula17_signed_z2"],
                     rel=1e-12, abs_=1e-12),
              (cr["M1_radius_ratio"], f["M1_formula17_signed_z2"]))
        check(cid + "_M2_formula18_matches_radius_ratio",
              _close(cr["M2_radius_ratio"], f["M2_formula18_signed_z2"],
                     rel=1e-12, abs_=1e-12),
              (cr["M2_radius_ratio"], f["M2_formula18_signed_z2"]))
        check(cid + "_M1_signed_curvature_matches_radius_ratio",
              _close(cr["M1_radius_ratio"],
                     cr["M1_signed_relative_curvature_ratio"],
                     rel=1e-12, abs_=1e-12),
              (cr["M1_radius_ratio"],
               cr["M1_signed_relative_curvature_ratio"]))
        check(cid + "_M2_signed_curvature_matches_radius_ratio",
              _close(cr["M2_radius_ratio"],
                     cr["M2_signed_relative_curvature_ratio"],
                     rel=1e-12, abs_=1e-12),
              (cr["M2_radius_ratio"],
               cr["M2_signed_relative_curvature_ratio"]))
        check(cid + "_M1_gt_1_so_constant1_differs",
              cr["M1_radius_ratio"] > 1.0 and
              cf["ZB_product_current_constant"] == 1.0 and
              cf["ZB_if_formula17_applicable"] > 1.0,
              (cr["M1_radius_ratio"],
               cf["ZB_if_formula17_applicable"]))
        check(cid + "_signed_vs_unsigned_z2_warning_differs",
              abs(f["M1_formula17_signed_z2"] -
                  f["warning_M1_formula17_if_unsigned_abs_z2_inserted"]) > 1e-3,
              (f["M1_formula17_signed_z2"],
               f["warning_M1_formula17_if_unsigned_abs_z2_inserted"]))

    out = {
        "schema": "internal-spur-zb-geometry-reference-v1",
        "main_review_limitations": ["Nominal pinion tooth-count and positive-roll screens do not prove actual cutter-generated root boundaries or absence of path shortening.", "The standard rack addendum used for the nominal screen is not the product cutter addendum. Do not transfer this screen to the public DLL case.", "All M/ZB differences are conditional on complete active involute flanks; no complete internal product geometry or strength is accepted."],
        "purpose": (
            "Independent nominal geometry/curvature arithmetic for ISO 6336-2 "
            "clause 6.3 ZB on internal spur gearing; no DLL call or product "
            "value is used as a reference input."),
        "standard_pages_reviewed": {
            "ISO6336-2_2019_pdf_16_printed_8": "5.3 eq (3)-(5): ZB multiplies pinion sigma_H, ZD multiplies wheel sigma_H",
            "ISO6336-2_2019_pdf_22_printed_14": "6.3 start: B inner single-pair point of pinion, D of wheel",
            "ISO6336-2_2019_pdf_23_printed_15": "Figure 3 a/b, explicit internal ZD=1, formula (17)",
            "ISO6336-2_2019_pdf_24_printed_16": "formula (18), undercut warning, branch a) spur rules",
        },
        "cases": cases,
        "self_checks": checks,
        "summary": {
            "case_count": len(cases),
            "checks_total": len(checks),
            "checks_failed": sum(1 for x in checks if not x["ok"]),
            "primary_case": cases[0]["id"],
            "primary_M1_radius_ratio": cases[0]["curvature_ratio_M"]["M1_radius_ratio"],
            "primary_ZB_conditional_formula17": cases[0]["contact_factor_comparison"]["ZB_if_formula17_applicable"],
            "primary_product_constant_ZB": 1.0,
            "primary_pinion_stress_ratio_product_over_conditional":
                cases[0]["contact_factor_comparison"]["pinion_sigmaH_ratio_product_over_conditional_formula17"],
            "classification": (
                "Internal ZD=1 is explicit in standard and matches product. "
                "Internal ZB=1 is NOT stated in standard; product lacks a "
                "standard basis. Under sign-consistent Figure 3b/formula (17) "
                "reading, nominal counterexample gives M1>1 so ZB=1 differs "
                "from the conditional formula value. Whether formula (17) is "
                "mandated for internal ZB is a standard-interpretation point, "
                "so this is a conditional numerical deviation/gap, not an "
                "unconditional formula-error declaration."),
        },
    }

    out_path = Path(__file__).resolve().parent / "reference.json"
    out_path.write_text(
        json.dumps(out, ensure_ascii=False, indent=2, allow_nan=False) + "\n",
        encoding="utf-8")

    print("cases=%d checks=%d failed=%d" %
          (len(cases), len(checks),
           sum(1 for x in checks if not x["ok"])))
    for c in cases:
        cf = c["contact_factor_comparison"]
        print("%s eps=%.12f M1=%.12f M2=%.12f ZB_cond=%.12f delta=%.6f%%" % (
            c["id"],
            c["line_of_action"]["epsilon_alpha"],
            c["curvature_ratio_M"]["M1_radius_ratio"],
            c["curvature_ratio_M"]["M2_radius_ratio"],
            cf["ZB_if_formula17_applicable"],
            100.0 * cf["ZB_product_rel_diff_vs_conditional"]))
    print("wrote %s" % out_path)


if __name__ == "__main__":
    main()
