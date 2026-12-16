# Table 4 proof-stress field regression

ISO 6336-3:2019 13.3.2.1, Table 4 rows 8/9 use sigma_0,2, whereas rows 6/7 use sigma_S. The product correction changes only the existing high-strength 800 MPa comparison. Low-strength precedence, intermediate-strength steps, material aliases and physical premises remain outside acceptance.

`verify.py` calls actual observation/product DLLs and independently calculates equation (75) using 65-digit Decimal arithmetic. All compared numbers must be finite.

- 60 controlled calls: five existing material enums, two yield stresses above 600, proof-stress anchors 800/1000, q_s=1/2.5/4. Twenty q_s=2.5 points are insensitive and cannot prove row selection.
- 256 preservation calls: 252 equal-field inputs and four low-strength mixed-field inputs. Preservation is not standard acceptance of the latter priority.
- Eight public inputs: two material enums across static, finite-life and reference/long-life conditions; both gear factors and permitted-stress transfer checked. Only public sigma_FP slots 5/147 may change; observed upstream geometry remains a condition.
- Four existing fixtures: actual product, observer and prior product agree, including stored independent reference values.

Build observation DLL outside the repository using `../ISO6336ExistingCodeAudit/prepare.py <external-probe-dir> --geometry-paths`; build the real product separately with explicit external OutDir/IntDir. Run:

```text
python -B verify.py --probe <new-observer.dll> --before-probe <old-observer.dll> --before <old-product.dll> --product <new-product.dll> --output <external-result.json> --dependency-dir <RVAutoTest/bin/Debug/net8.0-windows> --dependency-dir <MKL-bin> --dependency-dir <MySQL-bin>
```

Use regular Python execution, without `-O`; assertions implement the checks. The old observer is the reviewed `zw_fix_dec16` build. The old product is the backup of the actual installed db3e181 DLL. Deployment and calculation artifacts are indexed by `evidence.json`.
