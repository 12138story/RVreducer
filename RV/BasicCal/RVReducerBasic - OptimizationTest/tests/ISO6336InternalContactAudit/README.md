# 内齿接触因子行为与名义曲率核查

此目录记录未验收项，不是产品符合ISO的通过测试。observe.py仅诊断当前ZB=ZD=1分支；其完整内齿输出包含非有限项。review_reference.py只检查名义完整渐开线的曲率算术，不证明实际刀具/根部有效性。依据见../../docs/verification/ISO6336-internal-contact-review-2026-12-16.md。

```powershell
python -B tests/ISO6336ExistingCodeAudit/dsh_internal_contact_dec16/reference.py
python -B tests/ISO6336InternalContactAudit/review_reference.py --reference tests/ISO6336ExistingCodeAudit/dsh_internal_contact_dec16/reference.json --output D:/Workspace/iso6336_review/internal_contact_dec16/main-reference-review.json
python -B tests/ISO6336InternalContactAudit/observe.py --probe D:/Workspace/iso6336_review/eq60_fix/after/bin/Probe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/internal_contact_dec16/public-observations.json
```

Windows Python及既有DLL依赖目录由脚本指定；无构建、部署或产品修改。evidence.json为本次证据身份，重跑不自动更新验收记录。
