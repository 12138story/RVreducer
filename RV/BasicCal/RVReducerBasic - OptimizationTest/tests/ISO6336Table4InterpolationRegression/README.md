# Table 4 intermediate-strength rho' interpolation regression

ISO 6336-3:2019 13.3.2.1, Table 4 footnote a and eq. (75), PDF p.41 / printed p.33.
The standard permits same-material interpolation; this repository records KISSsoft
2022-SP4 measurements only for St sigma_s 300..400 MPa and V sigma_s 500..600 MPa
(`tests/ISO6336KissTable4Audit/actual-com-measurements.json`, `analysis.json`,
`docs/verification/ISO6336-kisssoft-table4-measurement-2026-12-16.md`).

This change completes four same-field linear-rho' intervals:

| Material enums | Field | Interval (MPa) | rho' endpoints (mm) |
|---|---|---:|---|
| GG (7) | sigma_B | 150..300 | 0.3124..0.3095 |
| St / StCast (1/2) | sigma_S | 300..400 | 0.0833..0.0445 |
| V / VCast / GTSperl / GGGperl / GGGbai (8/9/3/4/5) | sigma_S | 500..600 | 0.0281..0.0194 |
| same V group, after sigma_S > 600 | sigma_02 | 800..1000 | 0.0064..0.0014 |

Only strict interiors interpolate rho'. Table nodes and outside intervals keep
literal old constants/platforms. Low-strength precedence is retained, and no
interpolation crosses variables between sigma_S=600 MPa and sigma_02=800 MPa.
Static formulas and all other functions are unchanged. The GG and high-strength
sigma_02 intervals are user-authorized project implementation choices using the
same rule; they are not KISSsoft-measured intervals and not an ISO mandate.

## What `verify.py` checks

`verify.py` uses only the Python standard library and `ctypes`. It loads the
existing observation DLLs and the real product DLL, and never builds anything or
runs KISSsoft. Assertions implement the checks, so run regular Python without `-O`;
any failure exits non-zero, and all compared values must be finite.

- **Independent Decimal reference**: explicit data-driven Table 4 rho' nodes,
  strict-interior linear interpolation, outside platforms and eq. (75) with
  65-digit Decimal arithmetic. Product branches are not copied as the reference.
- **Controlled factor calls** (`ExistingNotchSafety`, 459 cases = 918 observer
  calls): each interval endpoints and quarter points x q_s=1/2.5/4; all involved
  material enums 1..9; mixed-field low-strength precedence and the 600/800
  variable-switch boundary; outside-interval platforms; remaining constant-rho
  materials 6,10,11,12,13,14. Every case checks dynamic Y against the independent
  reference, static Y/sigma_FPStatic/S_FStatic exact old/new preservation, and
  sigma_FP_ref/S_F proportional change by reference Y. Literal/nodes/platforms/
  constants must equal the old observer exactly (327 unchanged, 132 strict-interior).
  The 153 q_s=2.5 cases give Y=1 regardless of rho' and are counted separately as
  insensitive.
- **KISSsoft software cross-check**: reads the saved 11 cases (22 gear
  measurements) from the repository JSON and calls `ExistingNotchSafety` directly
  for Y vs measured software Y and the independent reference. KISSsoft is not run.
  Only the two measured St/V intervals are software evidence; the Eh case is a
  calibration check and the two extended intervals are reference arithmetic only.
- **Real public inputs** (`CalInvGearStress2`, 174 inputs / 284 outputs): St350,
  V550, GG225 and V sigma_S=700/sigma_02=900 across cycles 1e3 (static), 1e5
  (finite), 3e6 (reference) and 1e8 (long-life). Material slots 101/117, sigma_S
  95/111, sigma_02 99/115 and GG sigma_B 100/116 are set to finite controlled
  values. Old observer output must equal the before-product backup, new observer
  must equal the product, and only sigma_FP slots 5/147 may change. Observed
  `ExistingObservedBendingLife` N/Y_delta_ref and
  `ExistingObservedStiffness` slots 23/24 q_s provide the endpoint-transfer
  condition (`staticCycles`=1e3 for GG, 1e4 for St/V). Material category and
  upstream geometry are taken from observations; this is not a complete
  independent engineering certification.
- **Example-1 fixtures**: product, new observer and before-product agree on all
  four fixture cases, and stored expected values match within 1e-6. Existing
  `tests/ISO6336Table4Regression` expectations, including equal-field non-anchor
  cases such as St800 outside the interpolation ranges, are left untouched.

Expected successful summary counts: 459 factor cases, 327 unchanged / 132
strict-interior, 153 q_s=2.5 insensitive cases, 16 public cases, 4 fixtures,
11 KISSsoft cases / 22 gear measurements, errors=0.

## Command

Build the observation DLL separately from the existing unmodified
`../ISO6336ExistingCodeAudit/probe.cpp` (`../ISO6336ExistingCodeAudit/prepare.py
<external-probe-dir> --geometry-paths`) and build the product separately with an
explicit external OutDir/IntDir. Then run from this directory:

```text
python -B verify.py \
  --probe <new-observer.dll> \
  --before-probe D:\Workspace\iso6336_review\part3_followup_dec16\probe\bin\ExistingCodeProbe.dll \
  --before D:\Workspace\iso6336_review\table4_interpolation_dec16\before\RVReducerBasic.dll \
  --product <new-product.dll> \
  --output <external-result.json> \
  --dependency-dir <RVAutoTest/bin/Debug/net8.0-windows> \
  --dependency-dir <MKL-bin> \
  --dependency-dir <MySQL-bin>
```

The output JSON contains stats, factor rows, KISSsoft cross-check rows, public
transfer rows, fixture rows and explicit limitations.

## Limitations

- Conditional material/strength and upstream geometry from observations; not a
  complete independent engineering or material qualification.
- GG sigma_B and high-strength sigma_02 intervals are project implementation
  choices under user authorization, not software-measured or ISO-mandated.
- q_s=2.5 cannot distinguish rho' because chi*=chi_T*=1.2 and Y=1.
- Static formulas and other functions are preserved via old/new equality, not
  re-derived here.
- No robustness/out-of-domain behavior is assessed.

## Preparation status

These files were prepared without building or executing any DLL, COM, KISSsoft,
deployment or Git commit. Only static checks were run: Python syntax/AST
compilation, and an isolated check of the independent Decimal reference table
against the saved KISSsoft measurements and expected rho' values (no product DLL
loaded). Main-review execution of `verify.py` remains to be done.

主负责人已完成实际构建、459组因子/16组公开输入/22单轮软件对照/4组算例及安装复验，均通过；见 evidence.json 和 docs/verification/ISO6336-table4-interpolation-fix-2026-12-16.md。以上不替代材料工程及跨指标优先级验收。
