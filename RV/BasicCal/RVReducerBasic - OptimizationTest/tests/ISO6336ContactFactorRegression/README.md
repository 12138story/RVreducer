# ISO6336-2 单齿接触因子与有效啮合边界回归

依据ISO6336-2:2019第6.3、6.4、7、8章，编译真实产品源码，追加观测导出。`bridge.cpp`调用产品原有私有函数；Python参考通过曲率半径比和有向区间求交复算，不复制产品的M1/M2代数表达式。

- 882组受控有效外啮合条件：直齿/斜齿，εα=1.05至2，εβ=1及两侧，3种fZCa选项、不同齿数比和有效齿顶位置。包含M1>1/M1≤1及M2>1/M2≤1。
- 274组公开`CalInvGearStress2`输入（含4组例1），对照有效直径、啮合长度、两套滚动角重合度计算，以及基础几何、ZH/ZE/Zε/Ft/名义接触应力。
- 其中82组满足本轮保守划定的第6.3节条件，核对ZB/ZD和两轮接触应力。90组低重合度、90组根部限制、12组高重合度单列为未验收；这是互斥分类，根部限制优先于后续比值分类，不代表所有这些工况都在标准范围之外。
- 9组空区间、基圆/齿顶边界异常、非有限输入，只调用有效区间方法，验证8个几何结果全部NaN；未验收完整界面拦截。
- 产品DLL与观测DLL公开输出逐项一致，NaN对应只算实现一致，不算输出有效。例1保留独立应力参考。

根部成形直径dFf及可用齿顶直径dFa是本轮上游观测条件，刀具包络生成未在这里重新独立认证。接触应力中的动态/分配载荷系数也用观测值；本轮独立复算的是这些条件下的接触几何和应力传递，不代表全链所有输入的独立证明。

```powershell
python tests/ISO6336ContactFactorRegression/prepare.py D:/Workspace/iso6336_review/contact_factors/reproduce
& 'C:/Program Files/Microsoft Visual Studio/2022/Professional/MSBuild/Current/Bin/MSBuild.exe' D:/Workspace/iso6336_review/contact_factors/reproduce/ContactFactorProbe.vcxproj /p:Configuration=Debug /p:Platform=x64 /p:TargetName=ContactFactorProbe /p:OutDir=D:/Workspace/iso6336_review/contact_factors/reproduce/bin/ /p:IntDir=D:/Workspace/iso6336_review/contact_factors/reproduce/obj/ /m
python tests/ISO6336ContactFactorRegression/run.py D:/Workspace/iso6336_review/contact_factors/reproduce/bin/ContactFactorProbe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/contact_factors/reproduce/results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

[问题与修改依据记录](../../docs/verification/ISO6336-contact-factor-change-record.md)。本机证据目录`D:/Workspace/iso6336_review/contact_factors/`，最终以`installed.json`为准。高重合度、根切缩短啮合线、节点在有效区间外、内啮合ZB、非有限测量点字段及界面提示均未全面验收。
