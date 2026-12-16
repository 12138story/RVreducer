# ZW双调质分支可达性、HB比值与u限幅修复（测试说明）

本目录只包含本次最小修复的测试专用观测与核验脚本，不增加产品接口、产品输入、硬度转换表或新场景。本子代理未构建、未部署、未调用产品/观测DLL，也未提交Git；实际DLL编译与运行由主负责人执行。因此这里没有“已运行通过”的结论或结果哈希。

## 依据

- 标准原页已目视核对：`C:/Users/Administrator/Desktop/机械设计ISO/ISO6336-2-2019.pdf` PDF第41页/印刷第33页：
  - 13.3.2.1：当小轮明显硬于大轮时，工作硬化系数 `Z_W` 仅适用于大轮，不适用于小轮。
  - 13.3.2.3式65：`1,2 ≤ HB1/HB2 ≤ 1,7` 时 `Z_W = 1,0 + A·(u − 1,0)`；式66：`A = 0,00898·HB1/HB2 − 0,00829`。
  - 同页定义：`HB1` 为小轮布氏硬度，`HB2` 为大轮布氏硬度；`u` 为齿数比，`u > 20` 时取 `u = 20`。
- 同标准PDF第42页/印刷第34页已一并核对：式67 `HB1/HB2 < 1,2` 时 `Z_W = 1,0`；式68 `HB1/HB2 > 1,7` 时 `Z_W = 1,0 + 0,00698·(u − 1,0)`；13.3.2.4规定静态 `Z_W = 1,0`。
- 既有源码与历史范围见 [ISO6336-hardness-origin.md](../../docs/verification/ISO6336-hardness-origin.md)、[ISO6336-existing-code-zw.md](../../docs/verification/ISO6336-existing-code-zw.md)。旧换算 `HB = (HRC − 32.25)/0.098` 来源未查明，不能当作ISO正确换算；本次按要求保留不改。

## 改动清单

只编辑了 `RVReducerBasic/InvoluteContactFactors.cpp` 的 `CInvoluteGearTAN::CalZW()`：

1. 在原Eh/IF/NTnitr外层条件块末尾补上闭合花括号，使双调质分支成为与外层Eh/IF/NTnitr平级的 `else if`，不再嵌在其内部且不再与内层 `ISGearThroughHarden` 条件构成死分支。
2. 保留原有材料集合：
   - 外层小轮表面硬化：`SteelEh`、`SteelIF`、`SteelNTnitr`；
   - 原内层大轮整体硬化：`SteelV`、`SteelVCast`、`SteelNVnitr`、`SteelNVnitrcar`；
   - 原内层铸铁大轮：`SteelGTSperl`、`SteelGGGperl`、`SteelGGGbai`、`SteelGGGferr`；
   - 双调质分支小轮与大轮均为 `SteelV`、`SteelVCast`、`SteelNVnitr`、`SteelNVnitrcar`。
3. 双调质分支内HB比值方向由 `TempHB2 / TempHB1` 改为 `TempHB1 / TempHB2`（小轮/大轮），与式65/66/68一致。
4. 在双调质分支局部新增 `const double uForZW = min(u, 20.0);`，两处 `Z_W` 公式的 `(u - 1.0)` 改用 `(uForZW - 1.0)`；成员 `u` 本身不修改，调用后保持输入值。
5. 保留所有既有HRC转换式、Eh/铸铁分支公式、最终 `Z_W = max(1.0, Z_W)` 下限以及静态赋值；未新增转换表、输入、新场景或异常输入防护，未修改其他产品文件。

## 测试专用文件与覆盖范围

- `observer.cpp`：以 `#define private public` 包含 `TANInvoluteGear.h`，导出 `ZWControlled(const double* p, double* out)`。每次调用构造独立 `CInvoluteGearTAN`，控制 `p[0]=小轮材料`、`p[1]=大轮材料`、`p[2]=小轮HRC`、`p[3]=大轮HRC`、`p[4]=u`、`p[5]=Rho_red`、`p[6]=小轮R_zH`、`p[7]=大轮R_zH`、`p[8]=v_40`、`p[9]=Velocity`，直接调用真实 `CalZW()`；输出 `out[0]=小轮Z_W`、`out[1]=大轮Z_W`、`out[2]=小轮Z_WStatic`、`out[3]=大轮Z_WStatic`、`out[4]=调用后成员u`。测试输入只使用整数值HRC 40..60，与既有 `int CaseHardness` 一致。
- `verify.py`：纯 ctypes，接受 `--dll`、`--output`、`--dependency-dir`（可重复）。独立Python参考保留旧换算 `(HRC−32.25)/0.098` 作为固定输入变换，覆盖共829例：
  - 双调质：既有材料集合16组合 × HRC对 `(57,53)/(56,52)/(59,48)/(54,45)`（旧换算下HB1/HB2约为1.19277/1.20253/1.69841/1.70588，分别位于1.2与1.7两侧）× `u=1/2/20/21/30`，共320例；同时核对小轮两因子恒1、大轮静态1、成员u不变。
  - Eh既有分支回归：小轮 `{10,11,12}` × 大轮整体硬化 `{8,9,13,14}` × HRC对 `(60,40)/(55,45)/(60,50)/(50,60)` × 4组几何/速度（覆盖R_zH计算值在`[3,16]`内及上下限幅）× u=5/21，共384例。
  - Eh/铸铁既有分支回归：小轮 `{10,11,12}` × 大轮 `{3,4,5,6}` × HRC对 `(60,40)/(60,48)/(60,49)/(60,55)` × u=5/21，共96例。
  - 无匹配分支回归：29例，确认初始化值1保持不变。
  - 所有检查要求输出有限；误差容限与既有回归一致（相对`2e-11`、绝对`2e-10`）。

## 验证边界与未验证项

- HRC 40..60下旧换算输出为正数；旧换算在低HRC区间（例如25/30HRC）会得到负HB，本测试明确不验证该低HRC区间，也不验证或认证旧换算的ISO正确性。
- 由于旧换算在HRC 60仅得约283.16HB，本测试的HRC 40..60范围无法触发Eh分支 `TempHB>470` 子分支和铸铁分支 `TempHB>344` 子分支；这两段不在本次回归覆盖内。
- `verify.py`只观测 `CalZW()`后的两轮动态/静态 `Z_W` 与成员 `u`，不覆盖公开应力/几何接口、其他接触系数或真实材料适用性；`README`与脚本中的旧换算仅用于隔离本次代数和分支修复。

## 主负责人运行方式

1. 将 `observer.cpp` 加入隔离的测试观测工程（或与当前 `InvoluteContactFactors.cpp` 一起编译为探针DLL），不要改动产品接口。
2. 运行：

```powershell
python -B tests/ISO6336ZWRegression/verify.py --dll <探针DLL路径> --output <结果json路径> --dependency-dir <依赖目录>
```


## 主审运行结果

829受控项、9组公开传递及4组原例1已实际通过。主审补充bridge.cpp以保持私有方法的真实链接签名；隔离探针同时编译observer.cpp与bridge.cpp。public_transfer.py接受--new/--old/--probe/--output，旧DLL使用安装前备份。详见docs/verification/ISO6336-zw-routing-fix-2026-12-16.md。原代理未运行的描述仅为代理交付阶段，不代表最终状态。
