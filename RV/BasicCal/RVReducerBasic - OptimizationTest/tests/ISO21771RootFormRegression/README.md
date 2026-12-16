# ISO21771 齿根成形直径：无根切表达式回归

为ISO6336上游根部几何提供分支证据。齿条分支按本地BS ISO21771:2007第4.2.3章的法向基本齿条输入，独立将法向圆角投影为端面椭圆，使用连接点坐标、滚动长度及滚动角交叉复算；插齿刀分支核对7.6章式131–134。前轮端面圆弧表达式只作历史记录，不与法向模型混用。

- 384组齿条刀表达式（192组参数×Angle两种模式）：模数2/8、螺旋角0/15.8/30°、压力角20/25°、齿数40/80、刀具齿顶高1/1.4、圆角0/0.39、xE=0.2/0.5。
- 32组插齿刀表达式：直齿标准外啮合参数、不同模数/齿数/压力角，两个计算模式。
- 所选直接表达式测试滚动长度均为正，未生成真实刀具包络；不是所有加工条件“无根切”的独立物理认证。
- 6组公开齿条输入（3螺旋角×2模式）核对两轮名义/加工上下限共6个dFf输出。指定`--product`时比较产品/探针全部284对应输出及例1四组独立应力参考。
- 3组未知刀具/模式返回NaN。不是无效输入及GUI提示的完整验收。

```powershell
python tests/ISO21771RootFormRegression/prepare.py D:/Workspace/iso6336_review/root_form/reproduce
& 'C:/Program Files/Microsoft Visual Studio/2022/Professional/MSBuild/Current/Bin/MSBuild.exe' D:/Workspace/iso6336_review/root_form/reproduce/RootFormProbe.vcxproj /p:Configuration=Debug /p:Platform=x64 /p:TargetName=RootFormProbe /p:OutDir=D:/Workspace/iso6336_review/root_form/reproduce/bin/ /p:IntDir=D:/Workspace/iso6336_review/root_form/reproduce/obj/ /m
python tests/ISO21771RootFormRegression/run.py D:/Workspace/iso6336_review/root_form/reproduce/bin/RootFormProbe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/root_form/reproduce/results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

[原程序问题与修改依据](../../docs/verification/ISO21771-root-form-change-record.md)。本机证据`D:/Workspace/iso6336_review/root_form/`。

根切时的曲线交点、预加工根部修形、刀具不同压力角、插齿刀内啮合完整工程、主接触几何选取哪套加工公差和界面提示仍未验收。旧普通几何`CalSingleGearBasicGeometry`的独立公式没有在本轮替换。

斜齿正常圆角包络和近临界有界计算见[新回归](../ISO21771HelicalRootRegression/README.md)。原文“主接触未选加工工况”的状态已有16组独立端点比较，但完整成品公差强度包络仍未验收。

后续刀尖约束修复：原416次中368次为有效表达式，48次刀尖两圆角重叠改为断言NaN；上文384+32是输入矩阵规模，不能再解释为416次有效物理几何。
