# ISO6336 例 1 产品 DLL 回归

`example1.json` 保存 174 位输入、34 位参数分组和两轮各六项应力参考值。四组分别为原始输入、标准齿顶、实测公法线长度输入、两者同时严格采用。具体测量定义以核验记录为准。

参考值来自独立公式复算 `D:/Workspace/iso6336_review/independent_audit/recompute.py`，不是把修复后的 DLL 输出直接写成期望。该脚本按高精度 theta 求根计算齿根链。每组检查全部 284 项输出有限，并将两轮各六项应力与独立值按绝对误差 1e-6 MPa 比较。

运行（Python 3、Windows x64）：

```powershell
python tests/ISO6336Regression/run.py RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

依赖目录可按实际安装位置重复指定。这里调用真实 `CalInvGearStress2`，不替换公式。

更详细的本机探针核验保存在 `D:/Workspace/iso6336_review/dec10/verify_fixes.py` 与 `regression.json`：验证径向力、0°/45°轴载荷向量、theta 残差小于 1e-12、接触链与旧版逐项相等，以及三组额外几何。探针只添加观测导出，使用产品源码编译；已核对产品与探针输出一致。额外几何仅检查主要应力、径向力和求根，不代表所有输出和完整轴系均已核验。
