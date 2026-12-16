# 法向齿条刀斜齿根部、近临界与加工端点比较

本轮固定输入语义为法向基本齿条，符合ISO21771:2007第4.2.3章；法向圆角端面投影为椭圆。没有把标准端面圆弧表达式与法向刀尖输入混为一谈。

- `reference.py`：mpmath 90位独立解法向刀具圆角接触和相对速度正交两个方程；正支、圆角参数范围和残差约束。78组常规参考、45组近临界参考，以及4组完整公开加工输入的16个刀具根部参考。模数1/8，β=0/15.8/30°，z=10/17/40（近临界10/16/20），圆角0/.39，负/正变位及明确公开输入。通过不代表其他材料、内齿或强度分支合规。
- `run.py`：两种模式共156次常规+90次近临界；近基圆界宽≤1e-10 db时，中点近似误差≤5e-11 db，其余根切需真实求交。根据输入和独立参考标识采用有界近似的案例，不能将其描述为逐个精确求根成功。
- `sweep.py`：19个有圆角根切独立参考的局部扫掠切除边界；尖角不用零半径圆的距离符号充当切除判据。
- `corners.py`：4个公开输入×16组齿厚/齿顶偏差端点，共64个有效区间，对照原始输入及高精度根部参考；5类无效/不支持工况（逆序公差、插齿刀、挖根、预留加工量、空区间）。验证输入和名义全局几何不被改变，产品/观测对应值一致。**仅端点几何比较；未验收连续公差、实际工艺耦合或最不利应力。**

构建使用`tests/ISO21771RootFormRegression/prepare.py`生成真实产品源码观测DLL。Windows依赖目录沿用原有回归。命令示例：

```powershell
python tests/ISO21771HelicalRootRegression/run.py D:/Workspace/iso6336_review/helical_root_dec11/final-root/bin/RootFormProbe.dll --output D:/Workspace/iso6336_review/helical_root_dec11/normal-results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
python tests/ISO21771HelicalRootRegression/sweep.py --output D:/Workspace/iso6336_review/helical_root_dec11/sweep.json
python tests/ISO21771HelicalRootRegression/corners.py D:/Workspace/iso6336_review/helical_root_dec11/final-root/bin/RootFormProbe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/helical_root_dec11/corner-results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

重新生成参考需mpmath，普通运行不需要该包。[问题、更正与依据](../../docs/verification/ISO21771-helical-root-record.md)。旧直齿314检查与368次有效无根切表达式/48次无效刀尖拒绝、接触/载荷分布/轴系回归仍需同时通过。

25°分支增补3组物理可行参数，未把刀尖圆角重叠的参数计为有效物理模型。近基圆的单调包络约束由产品显式检查：齿根半径正、圆角中心cy<0。
