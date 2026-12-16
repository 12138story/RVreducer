# 良好接触区最小偏啮量与Zε一致性回归

接续`ISO6336LoadDistributionRegression`。观测工程仍编译真实产品源码，附加导出和私有成员调用桥接，不复制产品算法。

- 810组**按既有接口口径的条件测试**：良好接触区、材料组合、修形、线载荷、输入偏差、直径/齿宽，含ISO1328公差修约的<5、5–10、>10μm区间。
- 49组受控Zε/饱和KHα限制测试：直齿、斜齿、εβ=1及两侧、εα=1.05至2.5。
- 24组公开`CalInvGearStress2`输入：直齿/5°/15.8°、齿宽20/100、普通/高偏差、良好接触标志开/关。局部Zε及KHα参考独立计算；其他上游刚度/载荷作为观测条件。主要应力必须有限。
- 指定`--product`比较上述公开输入的产品/探针284输出（对应NaN视为一致，不视为有效）及4组例1的独立应力参考。

实现约定仍保留：fHβ5按小轮直径及公共齿宽计算；最小制造偏差项沿用原程序0.5(fHβ1+fHβ2)保守组合。这些两轮配对口径未获得独立完整标准验收，**810组通过只证明相应条件下修复实现与记录规则一致**，不能称良好接触区已全面合规。

24组输入部分测量点几何及直齿轴向螺距输出存在非有限值。`nonfinite_output_indices`逐例保留，JSON中的对应输出为null。这些字段未被修复，也没有拿“NaN相同”作为有限性通过结论。完整有效性及界面N/A处理另行核验。

```powershell
python tests/ISO6336FavorableContactRegression/prepare.py D:/Workspace/iso6336_review/favorable_contact/reproduce
& 'C:/Program Files/Microsoft Visual Studio/2022/Professional/MSBuild/Current/Bin/MSBuild.exe' D:/Workspace/iso6336_review/favorable_contact/reproduce/FavorableContactProbe.vcxproj /p:Configuration=Debug /p:Platform=x64 /p:TargetName=FavorableContactProbe /p:OutDir=D:/Workspace/iso6336_review/favorable_contact/reproduce/bin/ /p:IntDir=D:/Workspace/iso6336_review/favorable_contact/reproduce/obj/ /m
python tests/ISO6336FavorableContactRegression/run.py D:/Workspace/iso6336_review/favorable_contact/reproduce/bin/FavorableContactProbe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/favorable_contact/reproduce/results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

[逐项问题与修改记录](../../docs/verification/ISO6336-favorable-contact-change-record.md)；本机证据目录`D:/Workspace/iso6336_review/favorable_contact/`。
