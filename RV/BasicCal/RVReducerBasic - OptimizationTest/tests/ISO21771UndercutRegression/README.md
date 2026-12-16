# ISO21771 根切包络与变位工况回归

本轮仅实现外直齿、同压力角、无凸角刀具/预加工根部修形的齿条刀圆角（含尖角极限）包络交点。不是全部加工类型或ISO6336强度分支合规证明。

`reference.py`使用mpmath 60位精度，独立解两个笛卡尔方程：正支渐开线上的点位于运动刀具圆角上，其相对速度与刀具法线正交；尖角则解点轨迹相交。产品采用另一种未知量：刀具圆角参数上的单变量角度残差。参考点同时检查正支、圆角区间和方程残差。`references.json`保存157组参考（156组矩阵另加公开17/103齿轮副的精确输入），覆盖模数1/8、齿数6/10/16/20、压力角20/25°、刀顶高1/1.25、圆角0/0.2/0.39及负/零/正加工变位；只保留满足测试模型刀尖几何约束且存在根切的组合。

DLL回归314次（157组×两种模式），另检查4组明确不支持的根切、12组临界点两侧和5组公开输入。公开输入证明：名义几何不被制造偏差偷偷切换、三套尺寸分开、临界变位来自刀具参数、斜齿根切不能返回伪有效应力。状态接口有独立工况断言，不把NaN相等计为有效应力通过。

构建沿用`ISO21771RootFormRegression/prepare.py`（同源码产品+仅观测RootForm导出）。运行：

```powershell
python tests/ISO21771RootFormRegression/prepare.py D:/Workspace/iso6336_review/undercut_dec11/probe
# 使用MSBuild编译RootFormProbe.vcxproj，Debug/x64，OutDir与IntDir均指向证据目录。
python tests/ISO21771UndercutRegression/run.py D:/Workspace/iso6336_review/undercut_dec11/probe/bin/RootFormProbe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/undercut_dec11/results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

重新生成参考需`python -m pip install mpmath`，随后执行`reference.py`；常规运行只用Python标准库和已存参考。

[逐项依据与限制](../../docs/verification/ISO21771-undercut-and-profile-shift-record.md)。斜齿实际刀具截面、插齿刀根切、凸角/根部修形、完整成品公差包络和根部限制接触的应力适用性未在本轮完成。

`sweep.py --output <路径>`验证93组有圆角交点的局部扫掠切除边界；64组尖角仅验证轨迹交点。临界数值分辨率不足的6组单列，不计交点求解通过。

2026-12-11后续：斜齿法向圆角与近临界计算已扩展，公开工况断言更新为斜齿可计算；不支持分支现在保留插齿刀/挖根等，历史before.json数量不改。[最新范围](../ISO21771HelicalRootRegression/README.md)。
