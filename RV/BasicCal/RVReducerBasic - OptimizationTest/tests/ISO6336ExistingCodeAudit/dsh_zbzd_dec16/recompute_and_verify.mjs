// Independent ISO 6336-2:2019 ZB/ZD and two-round contact-stress recomputation.
// Pure standard arithmetic (Node.js built-ins). Reads existing observation JSONs
// produced by observe.ps1 from the existing Probe/product DLLs; does not build or
// modify product code.
import fs from 'node:fs';
import crypto from 'node:crypto';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = 'D:/Workspace/softdevelop/RV/BasicCal/RVReducerBasic - OptimizationTest';
const D2R = Math.PI / 180;
const TOL_BETA = 1e-6; // DefaultTolerance in PreDefine.h
const REL = 1e-8, ABS = 1e-7; // numeric comparison for factors/geometry
const REL_S = 1e-8, ABS_S = 1e-6; // numeric comparison for stresses MPa

const casesDoc = JSON.parse(fs.readFileSync(path.join(HERE, 'cases.json'), 'utf8'));
const obsProbeDoc = JSON.parse(fs.readFileSync(path.join(HERE, 'observations_probe.json'), 'utf8'));
const obsProductDoc = JSON.parse(fs.readFileSync(path.join(HERE, 'observations_product.json'), 'utf8'));
const cases = casesDoc.cases.filter(c => [1, 2, 3].includes(c.input[145]));
const excludedUndeclaredQualityCases = casesDoc.cases.filter(c => ![1, 2, 3].includes(c.input[145])).map(c => c.id);

function isNum(x) { return typeof x === 'number' && Number.isFinite(x); }
function close(a, b, rel = REL, abs = ABS) {
  if (!isNum(a) || !isNum(b)) return false;
  return Math.abs(a - b) <= Math.max(abs, rel * Math.max(Math.abs(a), Math.abs(b)));
}
function relDiff(a, b) {
  if (!isNum(a) || !isNum(b)) return null;
  return Math.abs(a - b) / Math.max(1e-300, Math.abs(b));
}
function roll(d, db) { return Math.sqrt(Math.max(0, d * d - db * db)) / 2; }
function parseOut(row) {
  const o = row.out;
  return {
    sigmaH0: o[0], sigmaH1: o[1], sigmaH2: o[143],
    d1: o[21], db1: o[22], da1: o[23], dFa1: o[26], dNa1: o[29], dNf1: o[31], dFf1: o[32],
    d2: o[163], db2: o[164], da2: o[165], dFa2: o[168], dNa2: o[171], dNf2: o[173], dFf2: o[174],
    atDeg: o[10], awtDeg: o[11], bbDeg: o[12],
    epsAlpha: o[62], epsBeta: o[63], epsGamma: o[64], gAlpha: o[65],
    rhoC1: o[72], rhoC2: o[73], rhoE1: o[75], rhoE2: o[84]
  };
}
function parseStiff(row) {
  const s = row.stiffness;
  if (!s) return null;
  return {
    Xi_alpha: s[11], KA: s[12], Kgama: s[13], Ft: s[14], b: s[15],
    Kv: s[18], KHbeta: s[19], KFbeta: s[20], KHalpha: s[21], KFalpha: s[22]
  };
}

// Independent raw-input geometry (external gear, rack cutter, Angle=0).
function rawGeometry(inp) {
  const z1 = inp[0], z2 = inp[31], b1 = inp[2], b2 = inp[33];
  const mn = inp[62], an = inp[63], beta = Math.abs(inp[64]), aw = inp[65];
  const at = Math.atan(Math.tan(an) / Math.cos(beta));
  const d1 = z1 * mn / Math.cos(beta), d2 = z2 * mn / Math.cos(beta);
  const db1 = d1 * Math.cos(at), db2 = d2 * Math.cos(at);
  const awt = Math.acos((db1 + db2) / (2 * aw));
  const bb = Math.asin(Math.sin(beta) * Math.cos(an));
  const pbt = Math.PI * db1 / z1;
  function single(off) {
    const z = inp[off], x = inp[off + 4], hax = inp[off + 3], cx = inp[off + 5];
    const hk = inp[off + 12], kmn = inp[off + 14];
    const haP0 = inp[off + 23], rhoaP0 = inp[off + 24];
    const d = z * mn / Math.cos(beta), db = d * Math.cos(at);
    const d_a = d + 2 * (x * mn + hax * mn + kmn);
    const d_Fa = d_a - 2 * hk;
    const straight = haP0 - rhoaP0 * (1 - Math.sin(an));
    const twiceRoll = d * Math.sin(at) - 2 * mn * (straight - x) / Math.sin(at);
    let d_Ff = null, undercut = false;
    if (twiceRoll >= 0) d_Ff = Math.hypot(twiceRoll, db);
    else undercut = true;
    return { z, x, d, db, d_a, d_Fa, d_Ff, twiceRoll, undercut, haP0, rhoaP0 };
  }
  const s1 = single(0), s2 = single(31);
  const b = Math.min(b1, b2);
  const eb = b * Math.sin(beta) / (Math.PI * mn);
  const span = aw * Math.sin(awt);
  const c1 = db1 / 2 * Math.tan(awt), c2 = db2 / 2 * Math.tan(awt);
  return { z1, z2, b1, b2, b, mn, an, beta, aw, at, awt, bb, d1, d2, db1, db2, pbt, span, c1, c2, eb, s1, s2 };
}

// Independent active interval using raw geometry plus upstream observed dFa/dFf.
function activeInterval(rg, obs) {
  const s1 = rg.s1, s2 = rg.s2;
  const tip1 = roll(obs.dFa1, obs.db1), tip2 = roll(obs.dFa2, obs.db2);
  const root1 = obs.dFf1 <= obs.db1 ? 0 : roll(obs.dFf1, obs.db1);
  const root2 = obs.dFf2 <= obs.db2 ? 0 : roll(obs.dFf2, obs.db2);
  const span = rg.span;
  const wheelBaseStart = span - tip2;
  const pinionBaseEnd = span - root2;
  let lower, lowerSource;
  if (root1 > Math.max(0, wheelBaseStart)) { lower = root1; lowerSource = 'pinion_root_dFf'; }
  else if (wheelBaseStart > 0) { lower = wheelBaseStart; lowerSource = 'wheel_tip_dFa'; }
  else { lower = 0; lowerSource = 'pinion_base_zero'; }
  let upper, upperSource;
  if (tip1 < Math.min(span, pinionBaseEnd)) { upper = tip1; upperSource = 'pinion_tip_dFa'; }
  else if (pinionBaseEnd < span) { upper = pinionBaseEnd; upperSource = 'wheel_root_dFf'; }
  else { upper = span; upperSource = 'span_base_limit'; }
  const ga = upper - lower;
  const ea = ga / rg.pbt;
  const dNa1 = 2 * Math.hypot(obs.db1 / 2, upper);
  const dNa2 = 2 * Math.hypot(obs.db2 / 2, span - lower);
  const dNf1 = 2 * Math.hypot(obs.db1 / 2, lower);
  const dNf2 = 2 * Math.hypot(obs.db2 / 2, span - upper);
  const pitchMarginUpper = upper - rg.c1;
  const pitchMarginLower = rg.c1 - lower;
  const pitchInside = pitchMarginUpper >= -1e-9 && pitchMarginLower >= -1e-9;
  const pitchBoundary = Math.abs(pitchMarginUpper) <= 1e-8 || Math.abs(pitchMarginLower) <= 1e-8;
  const rootTruncated = (dNa1 < obs.dFa1 - 1e-6) || (dNa2 < obs.dFa2 - 1e-6);
  return {
    tip1, tip2, root1, root2, lower, upper, lowerSource, upperSource, ga, ea,
    dNa1, dNa2, dNf1, dNf2, pitchMarginUpper, pitchMarginLower, pitchInside, pitchBoundary, rootTruncated
  };
}

// M1/M2 by curvature-radius ratio (Figure 3 / formulas 17-18).
function MFromRadii(rg, iv) {
  const pc1 = rg.db1 / 2 * Math.tan(rg.awt), pc2 = rg.db2 / 2 * Math.tan(rg.awt);
  const rhoE1 = iv.upper, rhoE2 = rg.span - iv.lower;
  const rhoB1 = rhoE1 - rg.pbt, rhoB2 = rg.span - rhoB1;
  const rhoD2 = rhoE2 - rg.pbt, rhoD1 = rg.span - rhoD2;
  const m1 = rhoB1 > 0 && rhoB2 > 0 ? Math.sqrt(pc1 * pc2 / (rhoB1 * rhoB2)) : NaN;
  const m2 = rhoD1 > 0 && rhoD2 > 0 ? Math.sqrt(pc1 * pc2 / (rhoD1 * rhoD2)) : NaN;
  return { pc1, pc2, rhoE1, rhoE2, rhoB1, rhoB2, rhoD1, rhoD2, m1, m2 };
}
// Direct transcription of ISO 6336-2:2019 formulas (17)/(18) for cross-check.
function MFromStandardFormulas(rg, iv, dNa1, dNa2) {
  const s1 = Math.sqrt((dNa1 / rg.db1) ** 2 - 1);
  const s2 = Math.sqrt((dNa2 / rg.db2) ** 2 - 1);
  const den1 = (s1 - 2 * Math.PI / rg.z1) * (s2 - (iv.ea - 1) * 2 * Math.PI / rg.z2);
  const den2 = (s2 - 2 * Math.PI / rg.z2) * (s1 - (iv.ea - 1) * 2 * Math.PI / rg.z1);
  return {
    m1: den1 > 0 ? Math.tan(rg.awt) / Math.sqrt(den1) : NaN,
    m2: den2 > 0 ? Math.tan(rg.awt) / Math.sqrt(den2) : NaN
  };
}
function fZCaForQuality(q) {
  const iq = Math.trunc(q); // C++ static_cast<int>(double)
  if (iq === 1) return 1.0;
  if (iq === 2) return 1.07;
  return 1.2;
}
function applyZBZD(rg, iv, M, fZCa) {
  const beta = rg.beta, eb = iv.eb;
  const high = Math.sqrt(fZCa);
  if (Math.abs(beta) < TOL_BETA) {
    return { branch: 'spur_eps_beta_0', zB: Math.max(1, M.m1), zD: Math.max(1, M.m2), high };
  }
  if (eb >= 1) {
    return { branch: 'helical_eps_beta_ge_1', zB: high, zD: high, high };
  }
  return {
    branch: 'helical_eps_beta_lt_1',
    zB: (1 - eb) * Math.max(1, M.m1) + eb * high,
    zD: (1 - eb) * Math.max(1, M.m2) + eb * high,
    high
  };
}
// Alternative: replace active dNa by nominal tip diameter da in formulas (17)/(18), keeping eps_alpha observed.
function ZFromDa(rg, iv, quality) {
  const s1 = Math.sqrt((iv.da1 / rg.db1) ** 2 - 1);
  const s2 = Math.sqrt((iv.da2 / rg.db2) ** 2 - 1);
  const den1 = (s1 - 2 * Math.PI / rg.z1) * (s2 - (iv.ea - 1) * 2 * Math.PI / rg.z2);
  const den2 = (s2 - 2 * Math.PI / rg.z2) * (s1 - (iv.ea - 1) * 2 * Math.PI / rg.z1);
  const M = { m1: den1 > 0 ? Math.tan(rg.awt) / Math.sqrt(den1) : NaN, m2: den2 > 0 ? Math.tan(rg.awt) / Math.sqrt(den2) : NaN };
  const f = fZCaForQuality(quality);
  const r = applyZBZD(rg, { eb: rg.eb, ea: iv.ea }, M, f);
  return { M, zB: r.zB, zD: r.zD };
}
// Independent nominal contact stress sigma_H0 (ISO 6336-2 (3)/(16)/(24)/(29)-(31)/(41)).
function sigmaH0Reference(inp, rg, iv) {
  const bb = rg.bb, awt = rg.awt, at = rg.at;
  const zH = Math.sqrt(2 * Math.cos(bb) * Math.cos(awt) / (Math.cos(at) ** 2 * Math.sin(awt)));
  const nu1 = inp[94], nu2 = inp[110], E1 = inp[93], E2 = inp[109];
  const zE = Math.sqrt(1 / (Math.PI * ((1 - nu1 * nu1) / E1 + (1 - nu2 * nu2) / E2)));
  let zXi;
  if (Math.abs(rg.beta) < TOL_BETA) zXi = Math.sqrt((4 - iv.ea) / 3);
  else if (iv.eb < 1) zXi = Math.sqrt((4 - iv.ea) / 3 * (1 - iv.eb) + iv.eb / iv.ea);
  else zXi = Math.sqrt(1 / iv.ea);
  const zBeta = Math.sqrt(1 / Math.cos(rg.beta));
  const T = inp[161], Nm = inp[67];
  const Ft = 2000 * T / rg.d1 / Nm;
  const u = rg.z2 / rg.z1;
  const sigmaH0 = zH * zE * zXi * zBeta * Math.sqrt(Ft / (rg.d1 * rg.b) * (u + 1) / u);
  return { zH, zE, zXi, zBeta, Ft, u, sigmaH0 };
}

// ── Static source/input mapping checks ──────────────────────────────────────
function readIf(path, enc = 'utf8') { return fs.existsSync(path) ? fs.readFileSync(path, enc) : null; }
function staticChecks() {
  const out = { checks: [], findings: [] };
  const push = (name, ok, detail) => out.checks.push({ name, ok: !!ok, detail });
  const contact = readIf(`${ROOT}/RVReducerBasic/InvoluteContactFactors.cpp`);
  const tan = readIf(`${ROOT}/RVReducerBasic/TANInvoluteGear.cpp`, 'latin1');
  const alias = readIf(`${ROOT}/RVReducerBasic/InvoluteGearParameterAliases.h`);
  const geomZJ = readIf(`${ROOT}/RVReducerBasic/InvoluteGearPairGeometryZJ.cpp`);
  const singleGeom = readIf(`${ROOT}/RVReducerBasic/InvoluteSingleGearGeometry.cpp`, 'latin1');
  const csPair = readIf(`${ROOT}/RVReducerDesignApp/CTANInvGearPair.cs`);
  const invInput = readIf(`${ROOT}/RvCalc/InvGearInput.cs`);
  const registry = readIf(`${ROOT}/RvCalc/interface-registry.json`);
  const template = JSON.parse(fs.readFileSync(`${ROOT}/RvCalc/templates/invGearStress2.json`, 'utf8'));

  const zbBlock = contact.slice(contact.indexOf('void CInvoluteGearTAN::CalZBAndZD()'), contact.indexOf('void CInvoluteGearTAN::CalZXi()'));
  push('CalZBAndZD_quality_1_2_else',
    zbBlock.includes('if (HelixModificationQuality == 1)') &&
    zbBlock.includes('f_ZCa = 1.0;') &&
    zbBlock.includes('else if (HelixModificationQuality == 2)') &&
    zbBlock.includes('f_ZCa = 1.07;') &&
    zbBlock.includes('f_ZCa = 1.2;'),
    '1->1.0, 2->1.07, any other integer->1.2');
  push('CalZBAndZD_uses_dNa_not_da',
    zbBlock.includes('sqrt(pow(d_Na1, 2) / pow(d_b1, 2) - 1)') &&
    zbBlock.includes('sqrt(pow(d_Na2, 2) / pow(d_b2, 2) - 1)') &&
    !/\bd_a1\b|\bd_a2\b/.test(zbBlock),
    'M1/M2 lines use d_Na1/d_Na2; no d_a1/d_a2 in CalZBAndZD');
  push('CalZBAndZD_branches',
    zbBlock.includes('abs(beta)<DefaultTolerance') &&
    zbBlock.includes('Xi_beta >= 1.0') &&
    zbBlock.includes('Z_B = sqrt(f_ZCa);') && zbBlock.includes('Z_D = Z_B;') &&
    zbBlock.includes('Z_B = 1 + Xi_beta * (sqrt(f_ZCa) - 1);') &&
    zbBlock.includes('Z_B = M1 + Xi_beta * (sqrt(f_ZCa) - M1);') &&
    zbBlock.includes('Z_D = 1 + Xi_beta * (sqrt(f_ZCa) - 1);;') &&
    zbBlock.includes('Z_D = M2 + Xi_beta * (sqrt(f_ZCa) - M2);'),
    'spur max(M,1), helical eb>=1 sqrt(fZCa), eb<1 formulas (20)-(23)');
  push('aliases_dNa_da',
    alias.includes('double& d_Na1 = mPinion.d_Na;') && alias.includes('double& d_Na2 = mGear.d_Na;') &&
    alias.includes('double& d_a1 = mPinion.da;') && alias.includes('double& d_a2 = mGear.da;'),
    'd_Na aliases active tip mPinion.d_Na/mGear.d_Na; d_a aliases nominal da');
  push('geometry_active_interval_and_dNa',
    geomZJ.includes('lower = max(root1, max(0.0, span - tip2));') &&
    geomZJ.includes('upper = min(tip1, min(span, span - root2));') &&
    geomZJ.includes('d_Na1 = 2.0 * hypot(rb1, upper);') &&
    geomZJ.includes('d_Na2 = 2.0 * hypot(rb2, span - lower);') &&
    geomZJ.includes('mPinion.d_Na =d_Na1;') && geomZJ.includes('mGear.d_Na = d_Na2;'),
    'active interval from usable d_Fa/d_Ff then d_Na effective tip stored');
  push('geometry_tip_chamfer_separates_dFa_from_da',
    singleGeom.includes('OutSingleData.d_a = d + 2.0 * (x * mn + h_aP + k') &&
    singleGeom.includes(') * IOMeshIndex + Ada;') &&
    singleGeom.includes('OutSingleData.d_Fa = OutSingleData.d_a - 2 * IOMeshIndex * h_k;'),
    'h_k trims usable tip d_Fa relative to nominal da');
  push('TAN_quality_input_slot',
    tan.includes('HelixModificationQuality = static_cast<int>(InCommonData[4]);'),
    'common application[4] cast to int HelixModificationQuality');
  const surfBlock = tan.slice(tan.indexOf('void CInvoluteGearTAN::CalSurfaceDurability()'), tan.indexOf('void CInvoluteGearTAN::CalToothBendingStrength()'));
  push('TAN_single_multiplier_application',
    surfBlock.includes('CalZBAndZD();') &&
    surfBlock.includes('mPinion.sigma_H = Z_B * Sigma0PlusK;') &&
    surfBlock.includes('mGear.sigma_H = Z_D * Sigma0PlusK;') &&
    (tan.match(/CalZBAndZD\(\)/g) || []).length === 1,
    'one CalZBAndZD call; ZB on pinion sigma_H, ZD on wheel sigma_H');
  // Z_B/Z_D usage outside the two intended files (excluding inactive 新建文件夹 copy)
  const srcDir = `${ROOT}/RVReducerBasic`;
  const otherZB = [];
  for (const f of fs.readdirSync(srcDir)) {
    if (!f.endsWith('.cpp')) continue;
    if (f === 'InvoluteContactFactors.cpp' || f === 'TANInvoluteGear.cpp') continue;
    const txt = fs.readFileSync(`${srcDir}/${f}`, 'latin1');
    if (/\bZ_B\b|\bZ_D\b/.test(txt)) otherZB.push(f);
  }
  push('no_other_ZB_ZD_multipliers_in_product_cpp', otherZB.length === 0,
    otherZB.length ? `found in: ${otherZB.join(',')}` : 'only InvoluteContactFactors.cpp writes and TANInvoluteGear.cpp reads Z_B/Z_D');
  // UI combo mapping
  push('wpf_quality_combo',
    csPair.includes('SetGridControlByCreateComboBox("修形方法", tmpInputColumnIndex, [1, 2, 3], ["基于3维接触分析进行适当修形", "基于经验进行修形", "不修形"]);') &&
    csPair.includes('mDataStorageDict["修形方法"].Value = 1;'),
    'UI keys [1,2,3] = Table 3 rows 1,2,3; default 1 (3D suitable modification)');
  push('wpf_common_app4_from_sun',
    csPair.includes('IODllInputData[tmpStartIndex + 4] = mGears[0].mDataStorageDict["修形方法"].Value;'),
    'ConverAppInput writes common application[4] from mGears[0] (sun) only');
  const bindStart = csPair.indexOf('private void SetDataBinding()');
  const bindEnd = csPair.indexOf('private void BindingGearCommonData', bindStart);
  const bindBlock = bindStart >= 0 && bindEnd > bindStart ? csPair.slice(bindStart, bindEnd) : '';
  const qualityIsShared = /BindingGearCommonData\([^)]*修形方法/.test(bindBlock);
  push('wpf_quality_shared_binding_absent_finding', !qualityIsShared,
    qualityIsShared ? '修形方法 is common-bound (expected finding changed)' : 'NOT common-bound in SetDataBinding; planet row value ignored by ConverAppInput (sun only)');
  if (!qualityIsShared) out.findings.push({
    id: 'F-QBIND', level: 'input/UI mapping gap (not formula error in CalZBAndZD)',
    detail: 'WPF combo "修形方法" exists as per-gear row data but SetDataBinding does not bind it as common; ConverAppInput reads mGears[0] only, so mGears[1] value has no effect.'
  });
  push('rvcalc_default_commonApp4',
    invInput.includes('commonApp[4] = 1.0;    // 修形方法') && template.in[145] === 1,
    'RvCalc InvGearInput default commonApp[4]=1.0; template in[145]=1');
  push('registry_no_quality_semantic_param',
    !registry.includes('修形方法') && !registry.includes('HelixModificationQuality'),
    'CalInvGearStress2 semantic params do not expose 修形方法; only raw arrays/template slot in[145]');
  // Existing project JSON values
  const propDir = `${ROOT}/RVReducerDesignApp/Properties`;
  const propFiles = fs.readdirSync(propDir).filter(f => f.endsWith('.json'));
  let occurrences = 0, allOne = true, filesWith = 0;
  const vals = {};
  for (const f of propFiles) {
    const txt = fs.readFileSync(`${propDir}/${f}`, 'utf8');
    const m = [...txt.matchAll(/"修形方法"\s*:\s*([^,\r\n}]+)/g)];
    if (m.length) filesWith++;
    for (const x of m) {
      const v = x[1].trim(); vals[v] = (vals[v] || 0) + 1; occurrences++;
      if (Number(v) !== 1) allOne = false;
    }
  }
  push('project_json_quality_values', allOne && occurrences > 0,
    `${occurrences} occurrences in ${filesWith}/${propFiles.length} project JSON files; values=${JSON.stringify(vals)}`);
  out.findings.push({
    id: 'F-QMAP-DEFAULT', level: 'Table 3 prerequisite / default declaration (not arithmetic typo)',
    detail: 'WPF, RvCalc InvGearInput and template default 修形方法=1 => fZCa=1.0, while WPF/InvGearInput default 螺旋线修形方式=1 (不修形). Table 3 row 1 requires suitable profile+longitudinal modifications from a 3D load distribution program with maximum contact stress near mid-height and essentially uniform distribution; program does not cross-check or verify this prerequisite (existing change record also states numeric option mapping is not evidence of that prerequisite).'
  });
  out.findings.push({
    id: 'F-QMAP-UNKNOWN', level: 'raw-array fallback (no validation)',
    detail: 'static_cast<int>(in[145]) with else=>1.2: 0,4,-1 and other unknown integer values select fZCa=1.2 (no rejection); non-integer 2.9 truncates to 2=>1.07. WPF combo only offers 1/2/3, but raw 174 arrays can contain any double.'
  });
  out.findings.push({
    id: 'F-QMAP-OPTLABEL', level: 'Table 3 wording completeness (UI text, not numerical formula)',
    detail: 'WPF option 1 label "基于3维接触分析进行适当修形" omits Table 3 row 1 additional conditions (maximum contact stress near mid-height and essentially uniform stress distribution); the combo creation site does not attach a tooltip to 修形方法. Per task instruction no UI hint was changed.'
  });
  out.findings.push({
    id: 'F-TABLE3-BIND', level: 'contact stress at beginning/end of path',
    detail: 'Table 3 note says fZCa applies to matched pinion/wheel and contact stresses at beginning and end of path shall be considered. Code applies formula (19) sqrt(fZCa) equally to both wheels for eps_beta>=1 and formulas (20)-(23) per wheel for eps_beta<1; it does not separately evaluate beginning/end stress distributions beyond these standard formulas. No formula error found within 6.3.'
  });
  return out;
}

// ── Main per-case verification ──────────────────────────────────────────────
const probeRows = new Map(obsProbeDoc.cases.map(r => [r.id, r]));
const productRows = new Map(obsProductDoc.cases.map(r => [r.id, r]));
const errors = [];
const caseResults = [];
const statusCounts = {};

for (const c of cases) {
  const row = probeRows.get(c.id), prow = productRows.get(c.id);
  if (!row || !prow) { errors.push({ id: c.id, kind: 'missing observation' }); continue; }
  const inp = c.input;
  const obs = parseOut(row);
  const st = parseStiff(row);
  const rg = rawGeometry(inp);
  const iv0 = activeInterval(rg, obs);
  const iv = {
    ...iv0, ...obs,
    eb: obs.epsBeta, ea: obs.epsAlpha, da1: obs.da1, da2: obs.da2
  };
  // dNa active interval uses independent lower/upper; assign fields for downstream helpers
  const ivCheck = {
    ...iv0,
    da1: obs.da1, da2: obs.da2,
    ea: iv0.ea, // independent eps_alpha for formula reference
    eb: rg.eb
  };
  const quality = inp[145];
  const fZCa = fZCaForQuality(quality);
  const M_rad = MFromRadii(rg, iv0);
  const M_form = MFromStandardFormulas(rg, iv0, iv0.dNa1, iv0.dNa2);
  const zRef = applyZBZD(rg, { eb: rg.eb, ea: iv0.ea }, M_rad, fZCa);
  const zDa = ZFromDa(rg, { ea: iv0.ea, da1: obs.da1, da2: obs.da2 }, quality);
  const s0ref = sigmaH0Reference(inp, rg, { ea: iv0.ea, eb: rg.eb });

  // product/probe correspondence
  let prodMismatch = 0, prodMaxAbs = 0;
  const excludedNonfiniteOutputIndices = [];
  for (let i = 0; i < 284; i++) {
    const a = row.out[i], b = prow.out[i];
    if (!isNum(a) || !isNum(b)) { excludedNonfiniteOutputIndices.push(i); continue; } // Explicitly out of scope, not a pass.
    const d = Math.abs(a - b);
    if (d > 0) { prodMaxAbs = Math.max(prodMaxAbs, d); prodMismatch++; }
  }
  if (prodMismatch > 0) errors.push({ id: c.id, kind: 'product/probe mismatch', count: prodMismatch, maxAbs: prodMaxAbs });

  // geometry verification (raw + upstream observed dFa/dFf)
  const geoChecks = [
    ['d1', obs.d1, rg.d1], ['d2', obs.d2, rg.d2], ['db1', obs.db1, rg.db1], ['db2', obs.db2, rg.db2],
    ['da1', obs.da1, rg.s1.d_a], ['da2', obs.da2, rg.s2.d_a],
    ['dFa1', obs.dFa1, rg.s1.d_Fa], ['dFa2', obs.dFa2, rg.s2.d_Fa],
    ['alpha_t_deg', obs.atDeg, rg.at / D2R], ['alpha_wt_deg', obs.awtDeg, rg.awt / D2R],
    ['beta_b_deg', obs.bbDeg, rg.bb / D2R],
    ['eps_alpha', obs.epsAlpha, iv0.ea], ['eps_beta', obs.epsBeta, rg.eb],
    ['g_alpha', obs.gAlpha, iv0.ga], ['dNa1', obs.dNa1, iv0.dNa1], ['dNa2', obs.dNa2, iv0.dNa2],
    ['dNf1', obs.dNf1, iv0.dNf1], ['dNf2', obs.dNf2, iv0.dNf2]
  ];
  const geoErrors = [];
  for (const [name, actual, expected] of geoChecks) {
    if (!close(actual, expected, 1e-8, 1e-7)) geoErrors.push({ name, actual, expected });
  }
  // dFf independent check only when raw twiceRoll>=0 (rack cutter branch)
  let dFfIndependent = false;
  if (!rg.s1.undercut && !rg.s2.undercut) {
    dFfIndependent = true;
    if (!close(obs.dFf1, rg.s1.d_Ff, 1e-8, 1e-7)) geoErrors.push({ name: 'dFf1', actual: obs.dFf1, expected: rg.s1.d_Ff });
    if (!close(obs.dFf2, rg.s2.d_Ff, 1e-8, 1e-7)) geoErrors.push({ name: 'dFf2', actual: obs.dFf2, expected: rg.s2.d_Ff });
  }
  if (geoErrors.length) errors.push({ id: c.id, kind: 'geometry mismatch', details: geoErrors });

  // M1/M2 radial vs direct standard-formula cross-check
  const mDiff1 = relDiff(M_rad.m1, M_form.m1), mDiff2 = relDiff(M_rad.m2, M_form.m2);
  if (!(mDiff1 !== null && mDiff1 < 1e-8 && mDiff2 !== null && mDiff2 < 1e-8)) {
    errors.push({ id: c.id, kind: 'M1/M2 radius vs formula mismatch', M_rad, M_form });
  }

  // sigma_H0 independent check
  if (!close(obs.sigmaH0, s0ref.sigmaH0, REL_S, ABS_S)) {
    errors.push({ id: c.id, kind: 'sigma_H0 mismatch', actual: obs.sigmaH0, expected: s0ref.sigmaH0, details: s0ref });
  }

  // multiplier / two-round stress checks
  let ZB_obs = null, ZD_obs = null, Kprod = null;
  if (st && isNum(obs.sigmaH0) && obs.sigmaH0 !== 0 && isNum(obs.sigmaH1) && isNum(obs.sigmaH2)) {
    Kprod = Math.sqrt(st.KA * st.Kgama * st.Kv * st.KHbeta * st.KHalpha);
    ZB_obs = (obs.sigmaH1 / obs.sigmaH0) / Kprod;
    ZD_obs = (obs.sigmaH2 / obs.sigmaH0) / Kprod;
    if (!close(ZB_obs, zRef.zB, 1e-8, 1e-7)) errors.push({ id: c.id, kind: 'ZB mismatch', actual: ZB_obs, expected: zRef.zB });
    if (!close(ZD_obs, zRef.zD, 1e-8, 1e-7)) errors.push({ id: c.id, kind: 'ZD mismatch', actual: ZD_obs, expected: zRef.zD });
    const expH1_ref = s0ref.sigmaH0 * Kprod * zRef.zB;
    const expH2_ref = s0ref.sigmaH0 * Kprod * zRef.zD;
    if (!close(obs.sigmaH1, expH1_ref, REL_S, ABS_S)) errors.push({ id: c.id, kind: 'sigma_H1 transfer mismatch', actual: obs.sigmaH1, expected: expH1_ref });
    if (!close(obs.sigmaH2, expH2_ref, REL_S, ABS_S)) errors.push({ id: c.id, kind: 'sigma_H2 transfer mismatch', actual: obs.sigmaH2, expected: expH2_ref });
  } else {
    errors.push({ id: c.id, kind: 'missing stiffness/finite stresses for two-round check' });
  }

  // alternatives diagnostics (swap/omit/square) in stress space
  const baseH = s0ref.sigmaH0 * Kprod;
  const alt = {
    correct: [zRef.zB, zRef.zD],
    swapped: [zRef.zD, zRef.zB],
    omitted: [1, 1],
    squared: [zRef.zB * zRef.zB, zRef.zD * zRef.zD]
  };
  const altErrors = {};
  for (const [k, [h1, h2]] of Object.entries(alt)) {
    const r1 = relDiff(obs.sigmaH1, baseH * h1), r2 = relDiff(obs.sigmaH2, baseH * h2);
    altErrors[k] = (r1 === null || r2 === null) ? null : Math.max(r1, r2);
  }

  // classification
  let status;
  if (!isNum(iv0.upper) || !isNum(iv0.lower) || iv0.upper <= iv0.lower) status = 'invalid_geometry';
  else if (iv0.rootTruncated) status = (rg.s1.undercut || rg.s2.undercut) ? 'undercut_shortened_path_not_accepted' : 'root_truncated_not_accepted';
  else if (iv0.ea > 2 + 1e-8) status = 'ea_gt_2_requires_6_4_not_accepted';
  else if (iv0.ea <= 1 + 1e-12) status = 'ea_le_1_not_covered';
  else if (!iv0.pitchInside) status = 'pitch_outside_not_accepted';
  else if (iv0.pitchBoundary) status = 'pitch_boundary_not_accepted';
  else if (![1, 2, 3].includes(quality) || !Number.isInteger(quality)) status = 'raw_quality_not_declared_not_accepted';
  else status = 'accepted_6_3';
  statusCounts[status] = (statusCounts[status] || 0) + 1;

  // dNa vs da difference
  const zDaRelDiff = Math.max(
    relDiff(zDa.zB, zRef.zB) ?? 0,
    relDiff(zDa.zD, zRef.zD) ?? 0
  );

  // Key parameter summary for report/reproducibility
  const keyInput = {
    z1: inp[0], z2: inp[31], b1: inp[2], b2: inp[33], mn: inp[62],
    alpha_n_deg: inp[63] / D2R, beta_deg: inp[64] / D2R, a_w: inp[65],
    N_m: inp[67], x1: inp[4], x2: inp[35], h_k1: inp[12], h_k2: inp[43],
    tipChange1_mm: inp[14], tipChange2_mm: inp[45],
    haP0_1: inp[23], rho_aP0_1: inp[24],
    quality: inp[145], T_Nm: inp[161], n_rpm: inp[162], Lh_h: inp[163]
  };

  caseResults.push({
    id: c.id, group: c.group, description: c.description, keyInput,
    status, accepted_as_6_3: status === 'accepted_6_3',
    productProbeMismatchCount: prodMismatch, productProbeMaxAbs: prodMaxAbs,
    excludedNonfiniteOutputIndices, finiteOutputComparisonCount: 284 - excludedNonfiniteOutputIndices.length,
    geometry: {
      d1: rg.d1, d2: rg.d2, db1: rg.db1, db2: rg.db2,
      alpha_t_deg: rg.at / D2R, alpha_wt_deg: rg.awt / D2R, beta_b_deg: rg.bb / D2R,
      b: rg.b, pbt: rg.pbt, span: rg.span, pbt_over_mn: rg.pbt / rg.mn,
      dFa1: obs.dFa1, dFa2: obs.dFa2, da1: obs.da1, da2: obs.da2,
      dFf1: obs.dFf1, dFf2: obs.dFf2,
      dNa1: iv0.dNa1, dNa2: iv0.dNa2, dNf1: iv0.dNf1, dNf2: iv0.dNf2,
      lower: iv0.lower, upper: iv0.upper, lowerSource: iv0.lowerSource, upperSource: iv0.upperSource,
      g_alpha: iv0.ga, eps_alpha: iv0.ea, eps_beta: rg.eb,
      c1: rg.c1, c2: rg.c2, pitchMarginLower: iv0.pitchMarginLower, pitchMarginUpper: iv0.pitchMarginUpper,
      pitchInside: iv0.pitchInside, pitchBoundary: iv0.pitchBoundary,
      rootTruncated: iv0.rootTruncated,
      undercutBranch: rg.s1.undercut || rg.s2.undercut,
      dFf_independent: dFfIndependent,
      dNaMinus_da1: iv0.dNa1 - obs.da1, dNaMinus_da2: iv0.dNa2 - obs.da2
    },
    factors: {
      fZCa, branch: zRef.branch,
      M1_radii: M_rad.m1, M2_radii: M_rad.m2,
      M1_formula: M_form.m1, M2_formula: M_form.m2,
      M1_radius_vs_formula_reldiff: mDiff1, M2_radius_vs_formula_reldiff: mDiff2,
      ZB_ref: zRef.zB, ZD_ref: zRef.zD, ZB_obs_inferred: ZB_obs, ZD_obs_inferred: ZD_obs,
      ZB_if_da_used: zDa.zB, ZD_if_da_used: zDa.zD,
      Z_da_vs_dNa_max_reldiff: zDaRelDiff,
      radii: M_rad
    },
    stress: {
      ZXiao: { ZH: s0ref.zH, ZE: s0ref.zE, ZXi: s0ref.zXi, Zbeta: s0ref.zBeta, Ft: s0ref.Ft, u: s0ref.u },
      sigmaH0_ref: s0ref.sigmaH0, sigmaH0_obs: obs.sigmaH0,
      Kprod: Kprod, K: st,
      sigmaH1_obs: obs.sigmaH1, sigmaH2_obs: obs.sigmaH2,
      sigmaH1_ref: s0ref.sigmaH0 * Kprod * zRef.zB,
      sigmaH2_ref: s0ref.sigmaH0 * Kprod * zRef.zD,
      alternativeRelErrors: altErrors
    },
    geoErrors
  });
}

// Two-round multiplier swap/omit/duplicate evidence summary for meaningful asymmetric cases.
const multiplierCases = caseResults.filter(r =>
  r.accepted_as_6_3 &&
  (Math.abs(r.factors.ZB_ref - r.factors.ZD_ref) > 1e-4 || Math.abs(r.factors.ZB_ref - 1) > 1e-4)
);
const multiplierCheck = multiplierCases.map(r => {
  const e = r.stress.alternativeRelErrors;
  const zB = r.factors.ZB_ref, zD = r.factors.ZD_ref;
  const swapDist = Math.abs(zB - zD) > 1e-5;
  const omitDist = Math.max(Math.abs(zB - 1), Math.abs(zD - 1)) > 1e-5;
  const sqDist = Math.max(Math.abs(zB * zB - zB), Math.abs(zD * zD - zD)) > 1e-5;
  return {
    id: r.id, ZB_ref: zB, ZD_ref: zD,
    swap_distinguishable: swapDist, omission_distinguishable: omitDist, square_distinguishable: sqDist,
    correct: e.correct, swapped: e.swapped, omitted: e.omitted, squared: e.squared,
    matches_correct_better_than_alternatives:
      isNum(e.correct) && e.correct < 1e-7 &&
      (!swapDist || (isNum(e.swapped) && e.correct < e.swapped)) &&
      (!omitDist || (isNum(e.omitted) && e.correct < e.omitted)) &&
      (!sqDist || (isNum(e.squared) && e.correct < e.squared))
  };
});
for (const m of multiplierCheck) {
  if (!m.matches_correct_better_than_alternatives) errors.push({ id: m.id, kind: 'multiplier assignment check failed', details: m });
}

// dNa vs da evidence summary
const dnaVsDaCases = caseResults.filter(r =>
  Math.abs(r.geometry.dNaMinus_da1) > 1e-6 || Math.abs(r.geometry.dNaMinus_da2) > 1e-6
).map(r => ({
  id: r.id, status: r.status,
  dNa1: r.geometry.dNa1, dFa1: r.geometry.dFa1, da1: r.geometry.da1,
  dNa2: r.geometry.dNa2, dFa2: r.geometry.dFa2, da2: r.geometry.da2,
  Z_da_vs_dNa_max_reldiff: r.factors.Z_da_vs_dNa_max_reldiff,
  ZB_ref: r.factors.ZB_ref, ZB_if_da_used: r.factors.ZB_if_da_used,
  ZD_ref: r.factors.ZD_ref, ZD_if_da_used: r.factors.ZD_if_da_used
}));
for (const d of dnaVsDaCases) {
  if (d.status === 'accepted_6_3' && !(d.Z_da_vs_dNa_max_reldiff > 1e-4)) {
    // Only require a clear difference on the dedicated chamfer cases; root/pitch cases may be small.
    if (d.id.startsWith('C_chamfer')) errors.push({ id: d.id, kind: 'dNa vs da difference not observable' });
  }
}

// Static checks
const stat = staticChecks();
for (const s of stat.checks) if (!s.ok) errors.push({ kind: 'static check failed', name: s.name, detail: s.detail });

const hashes = {
  probeDll: crypto.createHash('sha256').update(fs.readFileSync(obsProbeDoc.dll)).digest('hex'),
  productDll: crypto.createHash('sha256').update(fs.readFileSync(obsProductDoc.dll)).digest('hex')
};
const summary = {
  cases_total: caseResults.length,
  excludedUndeclaredQualityCases,
  nonfinite_output_policy: "Excluded indices are listed per case and not accepted as numerical matches; required geometry/factors/contact stresses must remain finite.",
  product_probe_mismatch_cases: caseResults.filter(r => r.productProbeMismatchCount > 0).length,
  status_counts: statusCounts,
  accepted_6_3_count: caseResults.filter(r => r.accepted_as_6_3).length,
  multiplier_checked_cases: multiplierCheck.length,
  multiplier_swap_distinguishable_cases: multiplierCheck.filter(m => m.swap_distinguishable).length,
  multiplier_all_match_correct: multiplierCheck.every(m => m.matches_correct_better_than_alternatives),
  dna_vs_da_observable_cases: dnaVsDaCases.length,
  static_checks_total: stat.checks.length,
  static_checks_failed: stat.checks.filter(s => !s.ok).length,
  errors_count: errors.length
};
const resultDoc = {
  metadata: casesDoc.metadata,
  hashes,
  summary,
  static: stat,
  multiplierChecks: multiplierCheck,
  dnaVsDaChecks: dnaVsDaCases,
  cases: caseResults,
  errors
};
fs.writeFileSync(path.join(HERE, 'results.json'), JSON.stringify(resultDoc, null, 2));
console.log(JSON.stringify(summary, null, 2));
if (errors.length) {
  console.log('First errors:', JSON.stringify(errors.slice(0, 10), null, 2));
  process.exit(1);
}
