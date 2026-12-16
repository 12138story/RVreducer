# 接触计算适用性复核

这是只读证据分析，不调用或改写生产算法。读取接触因子回归保存的274组公开输入和观测量，先核对证据中的DLL哈希，再分别标记有效区间截短、刀具生成有符号滚动坐标、名义/加工变位差异和圆角压力角口径。

运行前应使用`ISO6336ContactFactorRegression`对当前DLL重新采集。随后：

```powershell
python tests/ISO6336ApplicabilityAudit/run.py --contact-results D:/Workspace/iso6336_review/applicability_audit/current-contact.json --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/applicability_audit/applicability.json
```

该脚本的PASS只说明：证据属于指定DLL、产品名义齿根直径恒等式被正确复现，未发现该身份核对差异。**PASS不表示根切包络或ISO21771已验收**。标准式128的转写结果与产品公式单独保存比较，不用产品恒等式替代标准证明。

风险标志不是独立缺陷数，也不是自动判定物理根切。根部截短不等于根切，有符号滚动坐标为负也需要结合刀具类型/圆角/修形求真实交点。普通齿条、Angle=0、外啮合是当前诊断范围；插齿刀、不同压力角刀具、预加工和内啮合不能套用本诊断。

本机证据`D:/Workspace/iso6336_review/applicability_audit/`；详细结论见[适用性续报](../../docs/verification/ISO6336-applicability-audit.md)。
