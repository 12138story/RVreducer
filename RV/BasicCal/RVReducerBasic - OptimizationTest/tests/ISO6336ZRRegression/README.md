# ZR限定分支补核

完整依据与范围见 ../../docs/verification/ISO6336-zr-branch-followup-2026-12-16.md。
Python使用Windows ctypes，调用既有观测DLL和实际产品DLL；不构建、部署或修改产品。依赖目录在脚本中显式指定。

在实际仓库根运行（python指向可用Python 3.11+）：

```powershell
python -B tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/reference.py
python -B tests/ISO6336ZRRegression/verify.py --probe D:/Workspace/iso6336_review/eq60_fix/after/bin/Probe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/zr_dec16/main-results.json
python -B tests/ISO6336ZRRegression/reference_product.py --probe D:/Workspace/iso6336_review/eq60_fix/after/bin/Probe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --reference tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/reference.json --output D:/Workspace/iso6336_review/zr_dec16/reference-product.json
```

verify：648组有限输入，独立ZR/曲率与限定许用值传递；reference_product：36组已审独立参考与真实输出比较。evidence.json为已验历史运行的摘要/哈希，重跑脚本不自动覆盖该验收清单。安全系数是既有测试导出观测；不等于完整ISO工程验收。
