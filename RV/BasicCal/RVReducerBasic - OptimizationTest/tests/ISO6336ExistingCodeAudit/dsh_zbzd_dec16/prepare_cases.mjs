// Prepare reproducible raw 174-double inputs for the ISO 6336-2 ZB/ZD audit.
// Pure standard arithmetic; all geometry assumptions documented in README/report.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const ROOT = 'D:/Workspace/softdevelop/RV/BasicCal/RVReducerBasic - OptimizationTest';
const fixture = JSON.parse(fs.readFileSync(`${ROOT}/tests/ISO6336Regression/example1.json`, 'utf8'));
const BASE = fixture.cases.strict_standard.input.slice();
const DEG = Math.PI / 180;
const MN = 5;

function setCommon(d, o) {
  const z1 = o.z1, z2 = o.z2, mn = o.mn ?? MN, bd = o.betaDeg ?? 0, w = o.width;
  d[0] = z1; d[31] = z2;
  d[2] = w; d[33] = w;
  d[62] = mn; d[63] = 20 * DEG; d[64] = bd * DEG;
  d[65] = o.aw ?? (z1 + z2) * mn / (2 * Math.cos(bd * DEG));
  d[4] = o.x1 ?? 0; d[35] = o.x2 ?? 0;
  d[12] = o.hk1 ?? 0; d[43] = o.hk2 ?? 0;
  d[14] = o.t1 ?? 0; d[45] = o.t2 ?? 0;
  d[15] = 0; d[16] = 0; d[46] = 0; d[47] = 0;
  d[67] = o.Nm ?? 1;
  d[145] = o.quality ?? 1;
  d[146] = 1; // SHmin common, unchanged from fixture
  return d;
}
function make(o) { return setCommon(BASE.slice(), o); }

function pre(bd, z1, z2, mn = MN) {
  const beta = bd * DEG, an = 20 * DEG;
  const at = Math.atan(Math.tan(an) / Math.cos(beta));
  const d1 = z1 * mn / Math.cos(beta), d2 = z2 * mn / Math.cos(beta);
  const db1 = d1 * Math.cos(at), db2 = d2 * Math.cos(at);
  const aw = (z1 + z2) * mn / (2 * Math.cos(beta));
  const awt = Math.acos((db1 + db2) / (2 * aw));
  return { at, d1, d2, db1, db2, aw, awt, pbt: Math.PI * db1 / z1 };
}
function roll(d, db) { return Math.sqrt(Math.max(0, d * d - db * db)) / 2; }
function geomFromRaw(inp) {
  const z1 = inp[0], z2 = inp[31], mn = inp[62], an = inp[63], beta = Math.abs(inp[64]), aw = inp[65];
  const at = Math.atan(Math.tan(an) / Math.cos(beta));
  const d1 = Math.abs(z1) * mn / Math.cos(beta), d2 = Math.abs(z2) * mn / Math.cos(beta);
  const db1 = d1 * Math.cos(at), db2 = d2 * Math.cos(at);
  const awt = Math.acos((db1 + db2) / (2 * aw));
  const pbt = Math.PI * db1 / z1;
  function single(off) {
    const z = inp[off], x = inp[off + 4], hax = inp[off + 3];
    const haP0 = inp[off + 23], rhoaP0 = inp[off + 24], hk = inp[off + 12], kmn = inp[off + 14];
    const d = Math.abs(z) * mn / Math.cos(beta);
    const db = d * Math.cos(at);
    const d_a = d + 2 * (x * mn + hax * mn + kmn);
    const d_Fa = d_a - 2 * hk;
    const straight = haP0 - rhoaP0 * (1 - Math.sin(an));
    const twiceRoll = d * Math.sin(at) - 2 * mn * (straight - x) / Math.sin(at);
    const d_Ff = twiceRoll >= 0 ? Math.hypot(twiceRoll, db) : NaN;
    return { z, x, d, db, d_a, d_Fa, d_Ff, twiceRoll };
  }
  const s1 = single(0), s2 = single(31);
  const span = aw * Math.sin(awt);
  const t1 = roll(s1.d_Fa, s1.db), t2 = roll(s2.d_Fa, s2.db);
  const r1 = s1.d_Ff >= s1.db ? roll(s1.d_Ff, s1.db) : NaN;
  const r2 = s2.d_Ff >= s2.db ? roll(s2.d_Ff, s2.db) : NaN;
  const lower = Math.max(r1, Math.max(0, span - t2));
  const upper = Math.min(t1, Math.min(span, span - r2));
  const ga = upper - lower;
  const ea = ga / pbt;
  const eb = Math.min(inp[2], inp[33]) * Math.sin(beta) / (Math.PI * mn);
  const dNa1 = 2 * Math.hypot(s1.db / 2, upper), dNa2 = 2 * Math.hypot(s2.db / 2, span - lower);
  const c1 = s1.db / 2 * Math.tan(awt);
  const rootLimited = (dNa1 < s1.d_Fa - 1e-7 || dNa2 < s2.d_Fa - 1e-7);
  return { s1, s2, at, awt, pbt, span, lower, upper, ga, ea, eb, dNa1, dNa2, c1, rootLimited,
    undercut: (s1.twiceRoll < 0 || s2.twiceRoll < 0) };
}
function solveDeltaForEa2(o) {
  const f = (t) => geomFromRaw(make({ ...o, t1: t, t2: t })).ea;
  let lo = -10, hi = 20;
  for (let k = 0; k < 120; k++) {
    const mid = (lo + hi) / 2;
    if (f(mid) < 2) lo = mid; else hi = mid;
  }
  return (lo + hi) / 2;
}
function solveTip1ForEa2(o, fixedT2) {
  const f = (t1) => geomFromRaw(make({ ...o, t1, t2: fixedT2 })).ea;
  let lo = -10, hi = 20;
  for (let k = 0; k < 120; k++) {
    const mid = (lo + hi) / 2;
    if (f(mid) < 2) lo = mid; else hi = mid;
  }
  return (lo + hi) / 2;
}
const cases = [];
function add(id, group, desc, raw, notes = {}) {
  cases.push({ id, group, description: desc, input: raw, notes });
}

// ── A. Table 3 / HelixModificationQuality mapping and branch usage ──────────
const spur22_27 = { z1: 22, z2: 27, betaDeg: 0, width: 50 };
for (const q of [1, 2, 3]) {
  add(`A_spur_22_27_q${q}`, 'table3_mapping',
    `Spur gears z1/z2=22/27, beta=0, eps_beta=0, quality(修形方法, in[145])=${q}; fZCa must not enter spur ZB/ZD (max(M,1)).`,
    make({ ...spur22_27, quality: q }));
}
for (const q of [1, 2, 3]) {
  add(`A_spur_25_26_q${q}`, 'table3_mapping',
    `Spur gears z1/z2=25/26 with M1>1 and M2>1, quality=${q}; checks quality/fZCa does not replace max(M1,1)/max(M2,1).`,
    make({ z1: 25, z2: 26, betaDeg: 0, width: 50, quality: q }));
}
add('A_spur_22_58_q1', 'table3_mapping',
  'Spur gears z1/z2=22/58 (u>>1.5), M2<1, ZD=1; checks wheel factor clamping and no fZCa in spur branch.',
  make({ z1: 22, z2: 58, betaDeg: 0, width: 50, quality: 1 }));
add('A_spur_22_58_q3', 'table3_mapping',
  'Same as A_spur_22_58_q1 but quality=3; spur result must remain identical.',
  make({ z1: 22, z2: 58, betaDeg: 0, width: 50, quality: 3 }));

const wExact1 = Math.PI * MN / Math.sin(12 * DEG);
for (const q of [1, 2, 3]) {
  add(`A_hel_eb1_19_37_q${q}`, 'table3_mapping',
    `Helical z1/z2=19/37 beta=12deg width=pi*mn/sin(beta) => eps_beta=1 (analytical boundary), quality=${q}; formula (19) ZB=ZD=sqrt(fZCa).`,
    make({ z1: 19, z2: 37, betaDeg: 12, width: wExact1, quality: q }), { eps_beta_expected: 1 });
}
add('A_hel_eb_lt1_near_19_37_q2', 'table3_mapping',
  'Helical eps_beta=1-1.3e-8 (width=wExact1-1e-6 mm), quality=2; below-side formulas (20)-(23) must approach formula (19).',
  make({ z1: 19, z2: 37, betaDeg: 12, width: wExact1 - 1e-6, quality: 2 }));
add('A_hel_eb_gt1_near_19_37_q2', 'table3_mapping',
  'Helical eps_beta=1+1.3e-8 (width=wExact1+1e-6 mm), quality=2; above-side formula (19).',
  make({ z1: 19, z2: 37, betaDeg: 12, width: wExact1 + 1e-6, quality: 2 }));

for (const q of [1, 2, 3]) {
  add(`A_hel_eblt1_25_26_q${q}`, 'table3_mapping',
    `Helical z1/z2=25/26 beta=12deg width=40 => eps_beta~0.529<1, M1>1 and M2>1, quality=${q}; linear interpolation formulas (21)/(23) with same fZCa.`,
    make({ z1: 25, z2: 26, betaDeg: 12, width: 40, quality: q }));
}
for (const q of [1, 2, 3]) {
  add(`A_hel_eb1gt_19_37_q${q}`, 'table3_mapping',
    `Helical z1/z2=19/37 beta=12deg width=100 => eps_beta~1.324>1, quality=${q}; formula (19) ZB=ZD=sqrt(fZCa).`,
    make({ z1: 19, z2: 37, betaDeg: 12, width: 100, quality: q }));
}
// M1<=1, M2>1 branch (22)/(23) for eps_beta<1
const tOpt25 = (() => {
  // Choose pinion tip-height change so pinion tip roll is near span/2+pbt for z25/26 beta12.
  const g = geomFromRaw(make({ z1: 25, z2: 26, betaDeg: 12, width: 40 }));
  const targetTipRoll = g.span / 2 + g.pbt;
  const db = g.s1.db, dref = g.s1.d;
  const daNew = Math.sqrt(db * db + 4 * targetTipRoll * targetTipRoll);
  const daCur = dref + 2 * MN;
  return (daNew - daCur) / 2;
})();
for (const q of [1, 3]) {
  add(`A_hel_M1le_M2gt_q${q}`, 'table3_mapping',
    `Helical z1/z2=25/26 beta=12deg width=40, pinion tip tuned near M1=1 (M1<=1, M2>1), eps_beta<1, quality=${q}; checks formulas (22)/(23) and branch inequality.`,
    make({ z1: 25, z2: 26, betaDeg: 12, width: 40, t1: tOpt25, t2: 0, quality: q }));
}
// Only declared Table 3 quality options 1, 2, 3 are audited.

// ── B. eps_alpha = 2 boundary and just above ────────────────────────────────
const ea2spur = { z1: 20, z2: 24, betaDeg: 0, width: 50 };
const dSpur = solveDeltaForEa2(ea2spur);
add('B_ea2_spur_20_24', 'epsalpha2_boundary',
  'Spur z1/z2=20/24, common tip-height change solved (bisection) so eps_alpha=2 exactly; formula (17)-(18) still inside 6.3 (eps_alpha<=2).',
  make({ ...ea2spur, t1: dSpur, t2: dSpur, quality: 1 }), { solved_tip_change: dSpur });
add('B_ea2_spur_20_24_epsgt2', 'epsalpha2_boundary',
  'Same solved geometry with +1e-4 mm tip change so eps_alpha>2; 6.4 two-pair contact is not implemented and must not be counted as 6.3 pass.',
  make({ ...ea2spur, t1: dSpur + 1e-4, t2: dSpur + 1e-4, quality: 1 }), { solved_tip_change: dSpur + 1e-4 });
const ea2hel = { z1: 25, z2: 26, betaDeg: 12, width: 40 };
const dHel = solveDeltaForEa2(ea2hel);
add('B_ea2_hel_eblt1_25_26', 'epsalpha2_boundary',
  'Helical z1/z2=25/26 beta=12deg width=40 (eps_beta~0.529<1), tips solved so eps_alpha=2 exactly, quality=3; at eps_alpha=2 B and D coincide analytically so M1=M2 and ZB=ZD.',
  make({ ...ea2hel, t1: dHel, t2: dHel, quality: 3 }), { solved_tip_change: dHel });
const ea2helExact1Opt = { z1: 19, z2: 37, betaDeg: 12, width: wExact1 };
const dHelExact1 = solveDeltaForEa2(ea2helExact1Opt);
add('B_ea2_hel_eb1_19_37', 'epsalpha2_boundary',
  'Helical z1/z2=19/37 beta=12deg width exact eps_beta=1, tips solved so eps_alpha=2 exactly, quality=2; both 6.3 b) boundaries.',
  make({ ...ea2helExact1Opt, t1: dHelExact1, t2: dHelExact1, quality: 2 }), { eps_beta_expected: 1, solved_tip_change: dHelExact1 });
const ea2helgt = { z1: 25, z2: 26, betaDeg: 12, width: 100 };
const dHelgt = solveDeltaForEa2(ea2helgt);
add('B_ea2_hel_ebgt1_25_26', 'epsalpha2_boundary',
  'Helical z1/z2=25/26 beta=12deg width=100 (eps_beta~1.324>1), tips solved so eps_alpha=2 exactly, quality=3; formula (19) at eps_alpha=2 boundary.',
  make({ ...ea2helgt, t1: dHelgt, t2: dHelgt, quality: 3 }), { solved_tip_change: dHelgt });
// eps_alpha=2 with root truncation (spur z25/26 x1=0.2, gear tip +5 mm, solve pinion tip)
const ea2root = { z1: 25, z2: 26, betaDeg: 0, width: 50, x1: 0.2, t2: 5 };
const dRootTip1 = solveTip1ForEa2(ea2root, 5);
add('B_ea2_rootlimited_25_26', 'epsalpha2_boundary',
  'Spur z1/z2=25/26 x1=0.2, gear tip +5 mm; pinion tip solved so eps_alpha=2 exactly while pinion root dFf truncates wheel tip (dNa2<dFa2). Code gives finite values but 6.3 applicability with root truncation is not accepted.',
  make({ ...ea2root, t1: dRootTip1, quality: 2 }), { solved_tip1_change: dRootTip1 });

// ── C. dNa vs da, tip chamfer and root truncation ───────────────────────────
for (const q of [1, 3]) {
  add(`C_chamfer_hk1_q${q}`, 'dNa_vs_da',
    `Helical z1/z2=19/37 beta=12deg width=50, tip chamfer h_k=1 mm both gears => dNa < dFa < da by 2 mm; quality=${q}. Checks formulas (17)-(18) use active tip diameter dNa, not nominal da.`,
    make({ z1: 19, z2: 37, betaDeg: 12, width: 50, hk1: 1, hk2: 1, quality: q }));
}
add('C_chamfer_pinion_hk2_q3', 'dNa_vs_da',
  'Helical z1/z2=25/26 beta=12deg width=40, pinion h_k=2 mm only (gear h_k=0); quality=3. Checks pinion uses its own dNa1 and wheel its own dNa2/da2.',
  make({ z1: 25, z2: 26, betaDeg: 12, width: 40, hk1: 2, hk2: 0, quality: 3 }));
add('C_root_spur_x05_q1', 'root_truncation',
  'Spur z1/z2=22/27 x1=0.5, root form diameter truncates active path (dNa2<dFa2); finite formula values recorded but 6.3 root/undercut validity is NOT accepted.',
  make({ z1: 22, z2: 27, betaDeg: 0, width: 50, x1: 0.5, quality: 1 }));
add('C_root_hel_x04_q3', 'root_truncation',
  'Helical z1/z2=23/31 beta=12deg width=50 x1=0.4, root truncation (dNa2<dFa2); finite values recorded, applicability not accepted.',
  make({ z1: 23, z2: 31, betaDeg: 12, width: 50, x1: 0.4, quality: 3 }));
add('C_undercut_z15_spur', 'root_truncation',
  'Spur z1/z2=15/37 beta=0, x=0, cutter addendum 1.4 => twiceRoll<0 undercut branch of product geometry; observed dFf1 truncates path (dNa2<dFa2). Standard 6.3 note excludes undercut-shortened path; arithmetic only, not accepted.',
  make({ z1: 15, z2: 37, betaDeg: 0, width: 50, quality: 2 }));
add('C_undercut_z12_spur', 'root_truncation',
  'Spur z1/z2=12/37 beta=0, x=0, cutter addendum 1.4 => severe undercut root form; observed dFf/dNa truncates path. Not accepted per 6.3 note; root-form generation itself remains upstream observation.',
  make({ z1: 12, z2: 37, betaDeg: 0, width: 50, quality: 3 }));

// ── D. Pitch point boundary / outside path ──────────────────────────────────
add('D_pitch_boundary_upper_spur', 'pitch_boundary',
  'Spur z1/z2=25/26 beta=0 width=50, pinion t1=-5 mm sets d_a1=d1 so pinion tip roll equals pitch-point roll c1 exactly (pitch point at end E); wheel t2=+2 mm keeps eps_alpha>1. Boundary case; adjacent-tip special rule not implemented.',
  make({ z1: 25, z2: 26, betaDeg: 0, width: 50, t1: -5, t2: 2, quality: 1 }));
add('D_pitch_inside_upper_spur', 'pitch_boundary',
  'Same as D_pitch_boundary_upper_spur but pinion t1=-4.8 mm (pitch point just inside path).',
  make({ z1: 25, z2: 26, betaDeg: 0, width: 50, t1: -4.8, t2: 2, quality: 1 }));
add('D_pitch_outside_upper_spur', 'pitch_outside',
  'Spur z1/z2=25/26 beta=0 width=50 t1=-5.2 mm, t2=+2 mm: upper<c1 (pitch point outside before pinion tip), eps_alpha~1.04>1. Code still applies (17)-(18); standard adjacent-tip circle determination is not implemented -> not accepted.',
  make({ z1: 25, z2: 26, betaDeg: 0, width: 50, t1: -5.2, t2: 2, quality: 1 }));
add('D_pitch_boundary_lower_spur', 'pitch_boundary',
  'Spur z1/z2=25/26 beta=0 width=50, wheel t2=-5 mm sets d_a2=d2 so wheel tip roll equals c2 and lower=c1 exactly (pitch point at start A); pinion t1=+2 mm keeps eps_alpha>1.',
  make({ z1: 25, z2: 26, betaDeg: 0, width: 50, t1: 2, t2: -5, quality: 1 }));
add('D_pitch_inside_lower_spur', 'pitch_boundary',
  'Same as D_pitch_boundary_lower_spur but wheel t2=-4.8 mm (pitch point just inside path).',
  make({ z1: 25, z2: 26, betaDeg: 0, width: 50, t1: 2, t2: -4.8, quality: 1 }));
add('D_pitch_outside_lower_spur', 'pitch_outside',
  'Spur z1/z2=25/26 beta=0 width=50 t1=+2 mm, t2=-5.2 mm: lower>c1 (pitch point outside after wheel tip), eps_alpha~1.03>1. Code still applies (17)-(18); standard adjacent-tip rule not implemented -> not accepted.',
  make({ z1: 25, z2: 26, betaDeg: 0, width: 50, t1: 2, t2: -5.2, quality: 1 }));
add('D_pitch_outside_upper_hel', 'pitch_outside',
  'Helical z1/z2=25/26 beta=12deg width=40 (eps_beta<1), t1=-5.2 mm t2=+2 mm: pitch point outside upper end; code applies (17)-(18)/(20)-(23) with pitch-point C; adjacent-tip rule not implemented -> not accepted.',
  make({ z1: 25, z2: 26, betaDeg: 12, width: 40, t1: -5.2, t2: 2, quality: 2 }));
add('D_pitch_outside_lower_hel', 'pitch_outside',
  'Helical z1/z2=25/26 beta=12deg width=40 (eps_beta<1), t1=+2 mm t2=-5.2 mm: pitch point outside lower end; not accepted.',
  make({ z1: 25, z2: 26, betaDeg: 12, width: 40, t1: 2, t2: -5.2, quality: 2 }));

const out = {
  metadata: {
    purpose: 'ISO 6336-2:2019 ZB/ZD audit: Table 3 mapping, branches, dNa vs da, eps_alpha=2, pitch boundary/outside, root truncation, two-round transfer.',
    fixtureSource: 'tests/ISO6336Regression/example1.json cases.strict_standard.input (174 doubles) used as base; every overridden slot is listed in description/report.',
    units: {
      'in[0]/in[31]': 'z1/z2 teeth count',
      'in[2]/in[33]': 'design facewidth b1/b2 mm',
      'in[3]/in[34]': 'h_ax addendum coefficient (fixture 1)',
      'in[4]/in[35]': 'profile shift x1/x2 dimensionless',
      'in[6]/in[37]': 'root fillet radius coefficient rho_fP/mn (fixture 0.39)',
      'in[12]/in[43]': 'tip chamfer h_k mm',
      'in[14]/in[45]': 'tip height change k*mn slot, actual mm value used as length in formula',
      'in[23]/in[54]': 'basic rack cutter addendum coefficient h_aP0/mn (fixture 1.4)',
      'in[24]/in[55]': 'basic rack cutter tip radius coefficient rho_aP0/mn (fixture 0.39)',
      'in[62]': 'normal module mn mm',
      'in[63]': 'normal pressure angle alpha_n rad (20 deg)',
      'in[64]': 'helix angle beta rad (absolute value used by geometry)',
      'in[65]': 'centre distance a_w mm',
      'in[67]': 'number of meshes N_m',
      'in[145]': 'common application[4] 修形方法 -> HelixModificationQuality; 1=fZCa 1.0, 2=1.07, 3=1.2',
      'in[161]': 'T torque N*m (fixture 9000)',
      'in[162]': 'speed rpm', 'in[163]': 'life h'
    },
    declaredQualityMap: { '1': 1.0, '2': 1.07, '3': 1.2 },
    note: 'Raw arrays are directly reproducible; groups are new boundary cases, not a repeat of the existing 882 controlled/82 public evidence.'
  },
  divide: fixture.divide,
  cases
};
fs.writeFileSync(path.join(HERE, 'cases.json'), JSON.stringify(out, null, 2));
console.log(`wrote cases.json: ${cases.length} cases`);
const counts = {};
for (const c of cases) counts[c.group] = (counts[c.group] || 0) + 1;
console.log(counts);
