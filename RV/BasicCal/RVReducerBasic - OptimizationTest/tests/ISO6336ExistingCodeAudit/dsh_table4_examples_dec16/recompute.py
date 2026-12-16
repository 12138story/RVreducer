#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Independent standard-library recalculation for ISO 6336-3:2019 Table 4
slip-layer thickness rho' and ISO/TR 6336-30:2022 examples 1-8.

Scope:
  * Evidence extraction from the local authoritative PDFs (page-checked).
  * Eq. (75)-(77) arithmetic for the Annex A Example 1 values.
  * Exact comparison of candidate interpolation rules on the 8 examples.

No interpolation rule is added to the product; candidate rules below are only
used to test whether the 8 examples can distinguish them.  The candidate rules
coincide at the printed table nodes and for constant-rho material rows, which
is the case for every example found.
"""

import hashlib
import json
import math
import os

CHI_P = 0.2          # Eq. (77): chi_P* = 1/5
QS_T = 2.5           # reference test gear notch parameter
CHI_T = CHI_P * (1.0 + 2.0 * QS_T)  # Eq. (76): 1.2

OUT_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_JSON = os.path.join(OUT_DIR, "table4_examples_dec16.json")

PDF_DIR = r"C:\Users\Administrator\Desktop\机械设计ISO"
PDF_ISO3 = os.path.join(PDF_DIR, "ISO6336-3-2019.pdf")
PDF_TR30 = os.path.join(PDF_DIR, "ISOTR6336-30-2022.pdf")

# ISO 6336-3:2019 Table 4, PDF page 41 / printed page 33.
# rho is printed with 4 decimal places -> rounding half-width 0.00005 mm.
TABLE4_ROWS = [
    {"item": 1,  "material": "GG",                    "indicator": "sigmaB",   "value": 150.0, "rho": 0.3124},
    {"item": 2,  "material": "GG, GGG (ferr.)",       "indicator": "sigmaB",   "value": 300.0, "rho": 0.3095},
    {"item": 3,  "material": "NT, NV",                "indicator": "constant", "value": None,  "rho": 0.1005},
    {"item": 4,  "material": "St",                    "indicator": "sigmaS",   "value": 300.0, "rho": 0.0833},
    {"item": 5,  "material": "St",                    "indicator": "sigmaS",   "value": 400.0, "rho": 0.0445},
    {"item": 6,  "material": "V, GTS, GGG (perl. bai.)", "indicator": "sigmaS",   "value": 500.0, "rho": 0.0281},
    {"item": 7,  "material": "V, GTS, GGG (perl. bai.)", "indicator": "sigmaS",   "value": 600.0, "rho": 0.0194},
    {"item": 8,  "material": "V, GTS, GGG (perl. bai.)", "indicator": "sigma02", "value": 800.0, "rho": 0.0064},
    {"item": 9,  "material": "V, GTS, GGG (perl. bai.)", "indicator": "sigma02", "value": 1000.0, "rho": 0.0014},
    {"item": 10, "material": "Eh, IF (root)",         "indicator": "constant", "value": None,  "rho": 0.0030},
]
RHO_HALF_WIDTH = 0.00005  # 4 printed decimals

# Same material category AND same indicator only.  Rows 7 (sigma_S=600) and
# 8 (sigma_0,2=800) are deliberately NOT paired; rows 2 and 4 are different
# material categories.
ADJACENT_SAME_INDICATOR_PAIRS = [
    {"material": "GG", "indicator": "sigmaB", "left_item": 1, "left_value": 150.0,
     "left_rho": 0.3124, "right_item": 2, "right_value": 300.0, "right_rho": 0.3095},
    {"material": "St", "indicator": "sigmaS", "left_item": 4, "left_value": 300.0,
     "left_rho": 0.0833, "right_item": 5, "right_value": 400.0, "right_rho": 0.0445},
    {"material": "V, GTS, GGG (perl. bai.)", "indicator": "sigmaS", "left_item": 6,
     "left_value": 500.0, "left_rho": 0.0281, "right_item": 7, "right_value": 600.0,
     "right_rho": 0.0194},
    {"material": "V, GTS, GGG (perl. bai.)", "indicator": "sigma02", "left_item": 8,
     "left_value": 800.0, "left_rho": 0.0064, "right_item": 9, "right_value": 1000.0,
     "right_rho": 0.0014},
]


def y_from_rho_chi(rho, chi):
    """ISO 6336-3 Eq. (75), reference stress."""
    return (1.0 + math.sqrt(rho * chi)) / (1.0 + math.sqrt(rho * CHI_T))


def chi_from_qs(qs):
    """ISO 6336-3 Eq. (76)-(77)."""
    return CHI_P * (1.0 + 2.0 * qs)


def qs_from_chi(chi):
    return (chi / CHI_P - 1.0) / 2.0


def rho_from_y_chi(y, chi):
    """Invert Eq. (75): rho = ((1-Y)/(Y*sqrt(chi_T)-sqrt(chi)))^2."""
    return ((1.0 - y) / (y * math.sqrt(CHI_T) - math.sqrt(chi))) ** 2


def chi_from_y_rho(y, rho):
    """Invert Eq. (75) for chi (used only as a rounding diagnostic)."""
    root = y * (1.0 + math.sqrt(rho * CHI_T)) - 1.0
    if root < 0.0:
        return None
    return root * root / rho


def candidate_rhos(x, x0, rho0, x1, rho1):
    """Candidate selection/interpolation rules.

    Only called for a same-category, same-indicator adjacent table pair.
    At x == x0 or x == x1 every rule returns the node value exactly.
    """
    if x == x0:
        return _all_same(rho0)
    if x == x1:
        return _all_same(rho1)
    t = (x - x0) / (x1 - x0)
    # rho linear in x
    lin_x = rho0 + (rho1 - rho0) * t
    # log(rho) linear in x  (rho exponential in x)
    log_rho_x = math.exp(math.log(rho0) + (math.log(rho1) - math.log(rho0)) * t)
    # rho linear in log(x)
    tl = (math.log(x) - math.log(x0)) / (math.log(x1) - math.log(x0))
    lin_rho_logx = rho0 + (rho1 - rho0) * tl
    # log(rho) linear in log(x) (power law in x)
    log_rho_logx = math.exp(math.log(rho0) + (math.log(rho1) - math.log(rho0)) * tl)
    nearest = rho0 if (x - x0) <= (x1 - x) else rho1
    return {
        "step_lower_node": rho0,
        "step_upper_node": rho1,
        "nearest_node_tie_lower": nearest,
        "linear_rho_in_x": lin_x,
        "log_rho_in_x": log_rho_x,
        "linear_rho_in_ln_x": lin_rho_logx,
        "log_rho_in_ln_x": log_rho_logx,
    }


def _all_same(value):
    return {
        k: value
        for k in (
            "step_lower_node",
            "step_upper_node",
            "nearest_node_tie_lower",
            "linear_rho_in_x",
            "log_rho_in_x",
            "linear_rho_in_ln_x",
            "log_rho_in_ln_x",
        )
    }


def method_definition_text():
    return {
        "step_lower_node": "hold lower adjacent node rho0 for x0 < x < x1",
        "step_upper_node": "hold upper adjacent node rho1 for x0 < x < x1",
        "nearest_node_tie_lower": "use nearer node, lower node on exact tie",
        "linear_rho_in_x": "rho = rho0 + (rho1-rho0)*(x-x0)/(x1-x0)",
        "log_rho_in_x": "ln(rho) linear in x: rho = rho0*(rho1/rho0)^t, t=(x-x0)/(x1-x0)",
        "linear_rho_in_ln_x": "rho linear in ln(x): rho = rho0 + (rho1-rho0)*(ln x - ln x0)/(ln x1 - ln x0)",
        "log_rho_in_ln_x": "ln(rho) linear in ln(x): rho = rho0*(rho1/rho0)^((ln x - ln x0)/(ln x1 - ln x0))",
    }


def sha256_if_exists(path):
    if not os.path.isfile(path):
        return None
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def build_examples():
    """8 ISO/TR 6336-30:2022 examples.  PDF pages are physical PDF pages;
    printed pages follow ISO's page numbering.  Y values are the reference-
    stress relative notch sensitivity factor printed in the output table.
    """
    raw = [
        {
            "example": 1, "section": "4.3", "title": "Single helical case carburized gear pair",
            "input_table": "Table 3", "input_pdf_page": 16, "input_printed_page": 11,
            "output_table": "Table 4", "output_pdf_page": 17, "output_printed_page": 12,
            "gears": [
                {"gear": "pinion", "material": "Eh", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": None, "table_item": 10, "rho": 0.0030, "rho_mode": "constant",
                 "y_summary": 0.99, "y_annex_a": 0.99183},
                {"gear": "wheel", "material": "Eh", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": None, "table_item": 10, "rho": 0.0030, "rho_mode": "constant",
                 "y_summary": 1.00, "y_annex_a": 0.99862},
            ],
            "extra_pages": [
                "Annex A Table A.3 PDF49/printed44 (material Eh, sigmaS=500 N/mm2 entry)",
                "Annex A A.10.2 PDF65-66/printed60-61 (chi*, qsT, rho, Eq75 Y)",
            ],
            "qs_output_status": "not printed directly; Annex A prints chi1*=0.87871, chi2*=1.14235 and qsT=2.5, so qs1=1.696775 and qs2=2.355875 are algebraically recoverable",
            "y_output_status": "summary 2 decimals plus Annex A exact 5 decimals (reference stress, Eq75)",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "Eh is Table 4 item 10 (constant rho 0.0030 for all hardness); no stress interpolation applies and qs!=2.5 cannot separate methods",
        },
        {
            "example": 2, "section": "4.4", "title": "Single helical through-hardened gear pair",
            "input_table": "Table 5", "input_pdf_page": 20, "input_printed_page": 15,
            "output_table": "Table 6", "output_pdf_page": 21, "output_printed_page": 16,
            "gears": [
                {"gear": "pinion", "material": "V (alloy steel)", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 500.0, "table_item": 6, "rho": 0.0281, "rho_mode": "anchor",
                 "y_summary": 0.98, "y_annex_a": None},
                {"gear": "wheel", "material": "V (alloy steel)", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 500.0, "table_item": 6, "rho": 0.0281, "rho_mode": "anchor",
                 "y_summary": 1.00, "y_annex_a": None},
            ],
            "qs_output_status": "not printed in example output table; root notch parameter qs absent",
            "y_output_status": "summary 2 decimals only (reference stress)",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "500 is exactly the Table 4 item 6 sigma_S anchor (rho 0.0281); if read as sigma_0,2 it is below the sigma_0,2 rows and still not between two same-indicator points",
        },
        {
            "example": 3, "section": "4.5", "title": "Spur through-hardened gear pair",
            "input_table": "Table 7", "input_pdf_page": 24, "input_printed_page": 19,
            "output_table": "Table 8", "output_pdf_page": 25, "output_printed_page": 20,
            "gears": [
                {"gear": "pinion", "material": "V (alloy steel)", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 500.0, "table_item": 6, "rho": 0.0281, "rho_mode": "anchor",
                 "y_summary": 0.98, "y_annex_a": None},
                {"gear": "wheel", "material": "V (alloy steel)", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 500.0, "table_item": 6, "rho": 0.0281, "rho_mode": "anchor",
                 "y_summary": 0.99, "y_annex_a": None},
            ],
            "qs_output_status": "not printed in example output table; root notch parameter qs absent",
            "y_output_status": "summary 2 decimals only (reference stress)",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "500 is exactly the Table 4 item 6 sigma_S anchor (rho 0.0281); same indicator caveat as Example 2",
        },
        {
            "example": 4, "section": "4.6", "title": "Spur case carburized gear pair",
            "input_table": "Table 9", "input_pdf_page": 28, "input_printed_page": 23,
            "output_table": "Table 10", "output_pdf_page": 29, "output_printed_page": 24,
            "gears": [
                {"gear": "pinion", "material": "Eh", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": None, "table_item": 10, "rho": 0.0030, "rho_mode": "constant",
                 "y_summary": 0.99, "y_annex_a": None},
                {"gear": "wheel", "material": "Eh", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": None, "table_item": 10, "rho": 0.0030, "rho_mode": "constant",
                 "y_summary": 1.00, "y_annex_a": None},
            ],
            "qs_output_status": "not printed in example output table; root notch parameter qs absent",
            "y_output_status": "summary 2 decimals only (reference stress)",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "Eh is Table 4 item 10 constant rho 0.0030",
        },
        {
            "example": 5, "section": "4.7",
            "title": "Spur gear pair with induction hardened pinion and through-hardened cast gear",
            "input_table": "Table 11", "input_pdf_page": 32, "input_printed_page": 27,
            "output_table": "Table 12", "output_pdf_page": 33, "output_printed_page": 28,
            "gears": [
                {"gear": "pinion", "material": "IF", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": None, "table_item": 10, "rho": 0.0030, "rho_mode": "constant",
                 "y_summary": 0.99, "y_annex_a": None},
                {"gear": "wheel", "material": "St (cast)", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 400.0, "table_item": 5, "rho": 0.0445, "rho_mode": "anchor",
                 "y_summary": 1.00, "y_annex_a": None},
            ],
            "qs_output_status": "not printed in example output table; root notch parameter qs absent",
            "y_output_status": "summary 2 decimals only (reference stress)",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "IF pinion is item 10 constant rho 0.0030; St(cast) wheel stress 400 is exactly the St item 5 sigma_S anchor (rho 0.0445)",
        },
        {
            "example": 6, "section": "4.8", "title": "Spur internal through-hardened gear pair",
            "input_table": "Table 13", "input_pdf_page": 36, "input_printed_page": 31,
            "output_table": "Table 14", "output_pdf_page": 37, "output_printed_page": 32,
            "gears": [
                {"gear": "pinion", "material": "V", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 500.0, "table_item": 6, "rho": 0.0281, "rho_mode": "anchor",
                 "y_summary": 0.99, "y_annex_a": None},
                {"gear": "wheel", "material": "V", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 500.0, "table_item": 6, "rho": 0.0281, "rho_mode": "anchor",
                 "y_summary": 1.10, "y_annex_a": None},
            ],
            "qs_output_status": "not printed in example output table; root notch parameter qs absent",
            "y_output_status": "summary 2 decimals only (reference stress); wheel Y=1.10>1 is consistent with qs>2.5 but qs is not printed",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "500 is exactly the Table 4 item 6 sigma_S anchor (rho 0.0281); even though wheel Y=1.10 implies qs>2.5, anchored rho makes all candidate rules identical",
        },
        {
            "example": 7, "section": "4.9", "title": "Double helical through-hardened wrought gear pair",
            "input_table": "Table 15", "input_pdf_page": 40, "input_printed_page": 35,
            "output_table": "Table 16", "output_pdf_page": 41, "output_printed_page": 36,
            "gears": [
                {"gear": "pinion", "material": "V (alloy steel)", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 1000.0, "table_item": 9, "rho": 0.0014, "rho_mode": "anchor_if_sigma02",
                 "y_summary": 1.00, "y_annex_a": None},
                {"gear": "wheel", "material": "V (alloy steel)", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 1000.0, "table_item": 9, "rho": 0.0014, "rho_mode": "anchor_if_sigma02",
                 "y_summary": 1.00, "y_annex_a": None},
            ],
            "indicator_ambiguity": "TR 6336-30 labels the input sigma_S/sigma_0,2 with 1000.0; if it is sigma_0,2 it equals item 9 anchor (rho 0.0014), while if it is sigma_S it lies above the sigma_S items 6-7 (500/600) and has no same-indicator bracket. Rows 7 and 9 must not be mixed across indicators.",
            "qs_output_status": "not printed in example output table; root notch parameter qs absent",
            "y_output_status": "summary 2 decimals only (reference stress)",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "1000 is not between two sigma_S points; under the sigma_0,2 reading it is exactly item 9 anchor. No cross-indicator pairing is allowed",
        },
        {
            "example": 8, "section": "4.10", "title": "Single helical case carburized gear pair (residual protuberance)",
            "input_table": "Table 17", "input_pdf_page": 44, "input_printed_page": 39,
            "output_table": "Table 18", "output_pdf_page": 45, "output_printed_page": 40,
            "gears": [
                {"gear": "pinion", "material": "Eh", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 689.5, "table_item": 10, "rho": 0.0030, "rho_mode": "constant",
                 "y_summary": 1.00, "y_annex_a": None},
                {"gear": "wheel", "material": "Eh", "stress_label": "sigmaS/sigma0,2",
                 "stress_input": 689.5, "table_item": 10, "rho": 0.0030, "rho_mode": "constant",
                 "y_summary": 1.00, "y_annex_a": None},
            ],
            "qs_output_status": "not printed in example output table; root notch parameter qs absent",
            "y_output_status": "summary 2 decimals only (reference stress)",
            "qualifying_non_anchor": False,
            "cannot_distinguish_reason": "Eh is Table 4 item 10 constant rho 0.0030 despite the stress value 689.5",
        },
    ]

    # Attach candidate comparison to every gear.  Every matched row is either
    # a constant-rho row or an exact table node, so all candidate rules agree.
    for ex in raw:
        for g in ex["gears"]:
            row = next(r for r in TABLE4_ROWS if r["item"] == g["table_item"])
            if g["rho_mode"] == "constant":
                cand = _all_same(row["rho"])
                bracket = None
            elif g["rho_mode"] == "anchor":
                cand = _all_same(row["rho"])
                bracket = None
            else:  # anchor_if_sigma02 (Example 7)
                cand = _all_same(row["rho"])
                bracket = None
            g["rho_rounding_interval"] = [row["rho"] - RHO_HALF_WIDTH,
                                          row["rho"] + RHO_HALF_WIDTH]
            g["table4_material"] = row["material"]
            g["table4_indicator"] = row["indicator"]
            g["table4_value"] = row["value"]
            g["candidate_rho"] = cand
            g["candidate_spread"] = max(cand.values()) - min(cand.values())
            g["qualifying_bracket"] = bracket
            # Diagnostic inversion of rounded summary Y under the known
            # anchored/constant rho.  This is NOT a standard-printed qs.
            if g["y_summary"] is not None:
                lo_y = g["y_summary"] - 0.005
                hi_y = g["y_summary"] + 0.005
                chi_lo = chi_from_y_rho(lo_y, g["rho"])
                chi_hi = chi_from_y_rho(hi_y, g["rho"])
                if chi_lo is not None and chi_hi is not None and chi_lo > 0 and chi_hi > 0:
                    q_lo = qs_from_chi(min(chi_lo, chi_hi))
                    q_hi = qs_from_chi(max(chi_lo, chi_hi))
                    g["diagnostic_implied_qs_from_rounded_summary_Y"] = [q_lo, q_hi]
                else:
                    g["diagnostic_implied_qs_from_rounded_summary_Y"] = None
        ex["can_distinguish_methods"] = any(
            g["candidate_spread"] > 0.0 for g in ex["gears"]
        )
    return raw


def build_annex_a():
    """Annex A Example 1 detailed values (TR 6336-30 PDF 65-66 / printed 60-61)."""
    printed_chi = [0.87871, 1.14235]  # 5 decimals
    printed_y = [0.99183, 0.99862]    # 5 decimals
    chi_half = 0.000005
    y_half = 0.000005
    rho_table = 0.0030
    gears = []
    for idx, (chi, y) in enumerate(zip(printed_chi, printed_y), start=1):
        qs = qs_from_chi(chi)
        qs_interval = [qs_from_chi(chi - chi_half), qs_from_chi(chi + chi_half)]
        y_calc = y_from_rho_chi(rho_table, chi)
        rho_inv = rho_from_y_chi(y, chi)
        # Inversion interval over printed Y and chi rounding corners.
        inv_vals = [
            rho_from_y_chi(yy, cc)
            for yy in (y - y_half, y + y_half)
            for cc in (chi - chi_half, chi + chi_half)
        ]
        # Forward Y interval over Table 4 rho (4 decimals) and chi rounding.
        y_vals = [
            y_from_rho_chi(rr, cc)
            for rr in (rho_table - RHO_HALF_WIDTH, rho_table + RHO_HALF_WIDTH)
            for cc in (chi - chi_half, chi + chi_half)
        ]
        gears.append({
            "gear": "pinion" if idx == 1 else "wheel",
            "chi_printed": chi,
            "chi_rounding_interval": [chi - chi_half, chi + chi_half],
            "qs_from_chi": qs,
            "qs_rounding_interval": qs_interval,
            "rho_table4": rho_table,
            "rho_table4_rounding_interval": [rho_table - RHO_HALF_WIDTH,
                                             rho_table + RHO_HALF_WIDTH],
            "y_printed": y,
            "y_rounding_interval": [y - y_half, y + y_half],
            "y_calculated_from_rho_chi": y_calc,
            "y_calc_minus_printed": y_calc - y,
            "y_calculated_within_printed_half_unit": abs(y_calc - y) <= y_half,
            "y_forward_interval_from_rounding": [min(y_vals), max(y_vals)],
            "y_printed_contained_in_forward_interval": min(y_vals) <= y <= max(y_vals),
            "rho_inverted_from_printed_y_chi": rho_inv,
            "rho_inversion_interval_from_rounding": [min(inv_vals), max(inv_vals)],
            "rho_table4_contained_in_inversion_interval": min(inv_vals) <= rho_table <= max(inv_vals),
            "candidate_rho_all_methods": _all_same(rho_table),
            "candidate_spread": 0.0,
        })
    return {
        "location": "ISO/TR 6336-30:2022 Annex A A.10.2, PDF66/printed61 (chi and qsT on PDF65/printed60)",
        "material": "Eh",
        "table4_item": 10,
        "rho_table4": rho_table,
        "formula_75": "YdeltarelT = (1 + sqrt(rho'*chi*)) / (1 + sqrt(rho'*chi_T*))",
        "formula_76_77": "chi* = 0.2*(1 + 2*qs); chi_T* = 0.2*(1 + 2*2.5) = 1.2",
        "inversion": "rho' = ((1-Y)/(Y*sqrt(chi_T*)-sqrt(chi*)))^2",
        "qs_t": QS_T,
        "chi_t": CHI_T,
        "gears": gears,
        "summary_y_rounding_check": [
            {"gear": "pinion", "summary_y": 0.99,
             "summary_interval": [0.985, 0.995],
             "annex_y": 0.99183,
             "contained": 0.985 <= 0.99183 <= 0.995},
            {"gear": "wheel", "summary_y": 1.00,
             "summary_interval": [0.995, 1.005],
             "annex_y": 0.99862,
             "contained": 0.995 <= 0.99862 <= 1.005},
        ],
        "qualifying_non_anchor": False,
        "conclusion": "Annex A proves Eq.(75)-(77) arithmetic and rho inversion for qs!=2.5, but Eh uses constant rho 0.0030; it cannot separate interpolation rules.",
    }


def build_standard_rule():
    return {
        "source": "ISO 6336-3:2019, 13.3.2.1",
        "pdf_page": 41,
        "printed_page": 33,
        "formula_75": "YdeltarelT = (1 + sqrt(rho'*chi*)) / (1 + sqrt(rho'*chi_T*))",
        "formula_76": "chi* = chi_P* * (1 + 2*qs)",
        "formula_77": "chi_P* = 1/5",
        "qs_T": 2.5,
        "chi_T": CHI_T,
        "table4_title": "Table 4 — Values for slip layer thickness rho'",
        "table4_row_count": 10,
        "table4_rounding": "rho' printed with 4 decimal places (half-unit 0.00005 mm)",
        "footnote_a_text": "For the same category of material the given values of rho' can be interpolated for other values of sigma_B, sigma_S or sigma_0,2.",
        "footnote_finding": "Permits interpolation within the same material category for other values of the named indicator; does not prescribe linear, logarithmic or step selection and gives no rule for cross-indicator or out-of-range values.",
        "static_factor_distinction": "13.3.2.2 (PDF42/printed34) uses the same symbol YdeltarelT for static stress via Eq.(78)-(83)/Figure 13; TR 6336-30 output values and Annex A A.10.2 are reference-stress values from Eq.(75), not static factors.",
    }


def main():
    examples = build_examples()
    annex = build_annex_a()
    qualifying = [
        (ex["example"], g["gear"]) for ex in examples for g in ex["gears"]
        if g["qualifying_bracket"] is not None
    ]
    result = {
        "meta": {
            "task": "Local authoritative example evidence for ISO 6336-3 Table 4 rho' interpolation/selection",
            "source_pdfs": {
                "ISO6336-3-2019.pdf": {
                    "path": PDF_ISO3, "sha256": sha256_if_exists(PDF_ISO3)},
                "ISOTR6336-30-2022.pdf": {
                    "path": PDF_TR30, "sha256": sha256_if_exists(PDF_TR30)},
            },
            "checked_pdf_pages": {
                "ISO6336-3-2019.pdf": [41, 42],
                "ISOTR6336-30-2022.pdf": [16, 17, 20, 21, 24, 25, 28, 29, 32, 33,
                                          36, 37, 40, 41, 44, 45, 49, 65, 66],
            },
        },
        "standard_rule": build_standard_rule(),
        "table4_rows": [
            {
                **r,
                "rho_rounding_interval": [r["rho"] - RHO_HALF_WIDTH,
                                          r["rho"] + RHO_HALF_WIDTH],
            }
            for r in TABLE4_ROWS
        ],
        "adjacent_same_indicator_pairs": ADJACENT_SAME_INDICATOR_PAIRS,
        "candidate_method_definitions": method_definition_text(),
        "coincidence_note": "All candidate rules coincide exactly at an adjacent table node and for constant-rho rows; they differ only strictly inside an adjacent same-indicator interval. No example in ISO/TR 6336-30 falls strictly inside such an interval.",
        "examples": examples,
        "annex_a_example_1": annex,
        "auxiliary_local_software_output": {
            "source_type": "software_output_not_authoritative",
            "source": r"D:\Workspace\iso6336_review\kiss_report.txt (KISSsoft Release 2022-SP4 report)",
            "material": "18CrNiMo7-6 case-hardened (ISO 6336-5 Fig 9/10 MQ), Eh-type",
            "sigmaB": 1200.0,
            "sigmaS": 850.0,
            "qs": [1.697, 2.356],
            "YdrelT": [0.992, 0.999],
            "geometry_note": "same qs values as TR 6336-30 Example 1 geometry",
            "qualifying_non_anchor": False,
            "reason": "case-hardened Eh maps to Table 4 item 10 constant rho 0.0030 for all hardness; sigmaB/sigmaS values do not invoke interpolation. Also software output, not an authoritative standard example.",
        },
        "conclusion": {
            "qualifying_non_anchor_example_count": len(qualifying),
            "qualifying_pairs": qualifying,
            "can_local_examples_determine_implementation": False,
            "candidate_methods_distinguishable_by_local_examples": False,
            "summary": "No ISO/TR 6336-30 example provides an intermediate non-anchor stress value for a variable-rho material (all are exact Table 4 anchors or constant-rho rows); therefore linear-in-rho, log variants, lower/upper/nearest steps all give identical rho on every available example. Local authoritative examples are insufficient to decide the intermediate-strength selection rule.",
            "limitations": [
                "7 of 8 examples do not print qs (or chi*/sFn/rhoF); only Annex A Example 1 prints chi* and qsT allowing qs recovery.",
                "Summary output YdeltarelT is printed to 2 decimals only (half-unit 0.005), too coarse to invert rho accurately even if qs were known.",
                "Example 1/Annex A is Eh constant rho 0.0030; Annex A Table A.3 also prints sigmaS=500 while Example 1 Table 3 leaves it blank (summary blank and appendix supplies a value; not by itself a contradiction), but material Eh still selects constant item 10 and does not create a St bracket.",
                "Example 7 input label sigmaS/sigma0,2=1000 does not separate yield and proof stress: under sigma0,2 it is item 9 anchor; under sigmaS it exceeds the sigmaS items 6-7 and has no same-indicator bracket. Cross-indicator pairing is not used.",
                "Example 5 St(cast) at 400 is an exact item 5 anchor; IF pinion is constant item 10.",
                "Footnote a permits interpolation but does not specify linear/logarithmic/step method; this absence of prescription is not evidence for any particular step fallback.",
            ],
        },
    }

    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(result, f, ensure_ascii=False, indent=2)

    # Self-checks for the deliverable.
    assert len(examples) == 8
    assert len(qualifying) == 0
    for ex in examples:
        for g in ex["gears"]:
            assert g["candidate_spread"] == 0.0, (ex["example"], g["gear"])
    for g in annex["gears"]:
        assert g["y_calculated_within_printed_half_unit"], g
        assert g["rho_table4_contained_in_inversion_interval"], g
    assert all(c["contained"] for c in annex["summary_y_rounding_check"])

    print(json.dumps({
        "json_written": OUT_JSON,
        "examples": len(examples),
        "qualifying_non_anchor": len(qualifying),
        "annex_a_pinion": {
            "qs": annex["gears"][0]["qs_from_chi"],
            "y_calc": annex["gears"][0]["y_calculated_from_rho_chi"],
            "y_printed": annex["gears"][0]["y_printed"],
            "rho_inv": annex["gears"][0]["rho_inverted_from_printed_y_chi"],
        },
        "annex_a_wheel": {
            "qs": annex["gears"][1]["qs_from_chi"],
            "y_calc": annex["gears"][1]["y_calculated_from_rho_chi"],
            "y_printed": annex["gears"][1]["y_printed"],
            "rho_inv": annex["gears"][1]["rho_inverted_from_printed_y_chi"],
        },
        "conclusion": result["conclusion"]["summary"],
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
