# 完整轴模型回归

这是使用真实产品类与两次有限元求解的验证模型，不是用户保存的具体 RV 曲轴，也不是 ISO 标准轴承寿命算例。

- 轴线 Z，0–140 mm，直径100 mm，E=2.1e8 mN/mm²，泊松比0.3。
- 对置圆锥滚子轴承作用点20/120 mm，齿轮作用点70 mm。保留例1完整六分量，包括偏置轴向力产生的弯矩与传递扭矩。
- 载荷由产品 `CalForceVectorByRotAng`、`PushBackInvGear` 传入。后者将N/N·mm统一乘1000成为mN/mN·mm；读取反力时除1000。
- 2个装配角×新旧径向力×自动/手动覆盖×2个预置补充约束位置，共16组。旧径向力只在验证导出中复现原公式，其他代码使用当前产品源码。
- 独立静力式检查两端横向反力、全局力和力矩平衡；检查两次求解的径向反力一致、当量载荷P、成员预置值不影响结果、固定手动六分量不受Fr公式改变影响。
- **L10只记录，不验收**：旧类`mRollerbearingCoef=1/3.0`与其注释的10/3不一致。主轴承推荐入口实际走`GetBearingRealLife`的曲线插值，不能用本次L10数值推断该界面寿命。

从产品vcxproj生成独立观测工程，保持源码和依赖引用，添加`probe.cpp`观测导出。输出放到仓库外。MSBuild/Python及依赖路径按本机调整：

```powershell
python tests/ShaftSystemRegression/prepare.py D:/Workspace/iso6336_review/shaft_audit/repo-test
& 'C:/Program Files/Microsoft Visual Studio/2022/Professional/MSBuild/Current/Bin/MSBuild.exe' D:/Workspace/iso6336_review/shaft_audit/repo-test/ShaftProbe.vcxproj /p:Configuration=Debug /p:Platform=x64 /p:TargetName=ShaftProbe /p:OutDir=D:/Workspace/iso6336_review/shaft_audit/repo-test/bin/ /p:IntDir=D:/Workspace/iso6336_review/shaft_audit/repo-test/obj/ /m
python tests/ShaftSystemRegression/run.py D:/Workspace/iso6336_review/shaft_audit/repo-test/bin/ShaftProbe.dll --output D:/Workspace/iso6336_review/shaft_audit/repo-test/results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

详细修复前后证据在`D:/Workspace/iso6336_review/shaft_audit/`。本回归只覆盖该明确边界模型；不能推及任意支承、过约束模型、材料分支或完整ISO6336合规。
