# Z_R 低强度/线性段/边界独立核对（dsh_zr_dec16，2026-12-16）

本目录只做三件事：独立核对 ISO 6336-2:2019 原页与现有源码、生成纯算术参考 `reference.py`/`reference.json`、记录核对报告。**未运行、未加载任何产品 DLL，未构建/部署/提交；独立算术结果仅作参考，不代表真实产品已通过。完整验收由主负责人实际执行产品并逐项对照本参考。**

## 1. 历史覆盖与本轮范围

依据既有记录：

- `docs/verification/ISO6336-existing-code-nc04.md`：NC-04 已核对并修复 ZL/Zv 的式(43)常数与 850/1200 端点，24 组因子/公开输入验证通过；本轮不重做 ZL/Zv 整项。
- `docs/verification/ISO6336-existing-code-contact-life.md`：`contact_life.py` 在固定 1500 MPa 下用 Z_R 参考幂 0.08 覆盖完整许用组合；Z_R 此前只有 1500 MPa 平台（C_ZR=0.08）的独立证据。
- 本轮严格限定：只补 Z_R 低强度（<850 MPa）、中间线性段（850–1200 MPa）、850/1200 两个边界以及静态 Z_R=1 的标准/源码/算术核对；不查鲁棒性、不实现新场景、不恢复暂缓硬度 ZW 路径、不修改产品。

## 2. 原标准逐页核对

使用本地原件 `C:/Users/Administrator/Desktop/机械设计ISO/ISO6336-2-2019.pdf`（SHA256 `7c06ddbc8b6c3cf3b876b64a45d38f2032471f418a872a11845758ccb59793dc`），本轮自行渲染 PDF 第 36–38 页（印刷页 28–30）并目视核对，未只依据任务提示转抄。渲染产物保留在 `iso6336-2-p-36.png`、`iso6336-2-p-37.png`、`iso6336-2-p-38.png`；渲染器仅报告缺少 Symbol/ArialUnicode 显示字体，但正文与公式清晰可读。

核对结果：

- **PDF 36 / 印刷 28**，12.3.2.3.1 General：Z_R 取决于齿面粗糙度（相对曲率半径 `rho_red`）以及**配对齿轮中较软材料**的 `sigma_Hlim`；齿面平均峰谷粗糙度式(49) 为 `Rz = (Rz1 + Rz2) / 2`。脚注 2 明确给出 `Ra = CLA = AA ≈ Rz/6` 的近似换算。
- **PDF 37 / 印刷 29**：
  - 式(50)：`Rz10 = Rz * (10 / rho_red)^(1/3)`；
  - 式(51)：`rho_red = rho1 * rho2 / (rho1 + rho2)`；
  - 式(52)：`rho1,2 = 0.5 * db1,2 * tan(alpha_wt)`；同页说明外啮合 `db` 取正号、内啮合取负号；
  - 式(53)：`Z_R = (3 / Rz10)^C_ZR`；
  - 式(54)：`850 N/mm² <= sigma_Hlim <= 1200 N/mm²` 时 `C_ZR = 0.32 - 0.0002 * sigma_Hlim`；
  - 式(55)：`sigma_Hlim < 850 N/mm²` 时 `C_ZR = 0.15`；
  - 式(56)：`sigma_Hlim > 1200 N/mm²` 时 `C_ZR = 0.08`。
- **PDF 38 / 印刷 30**，12.3.3 式(57)：静态应力范围 `Z_L = Z_v = Z_R = 1.0`。图 9 给出 Z_R 随 Rz10 与 sigma_Hlim 变化的曲线，与式(53)–(56)一致。

## 3. 源码证据与核对结论

（以下路径相对仓库根。）

1. `RVReducerBasic/InvoluteContactFactors.cpp:93-144` `CalZLZVZR()`：
   - 第 124 行：`R_zH = (mPinion.R_zH + mGear.R_zH) / 2`，对应式(49)两轮 Rz 平均；
   - 第 125–127 行：两轮 `Get_Rho(alpha_wt)` 后 `Rho_red = Rho1*Rho2/(Rho1+Rho2)`，对应式(51)；
   - 第 128 行：`R_zH10 = R_zH * pow(10 / Rho_red, 1.0/3.0)`，对应式(50)；
   - 第 130–141 行：`sigma_Hlim < 850` 取 `C_ZR=0.15`，`sigma_Hlim > 1200` 取 `C_ZR=0.08`，其余（即闭区间 850–1200）取 `0.32 - 0.0002*sigma_Hlim`，对应式(55)/(56)/(54)，端点连续且 850/1200 均落在含端点的线性段；
   - 第 142 行：`Z_R = pow(3.0 / R_zH10, C_ZR / 1.0)`，对应式(53)；
   - 第 143 行：`Z_LStatic=1.0; Z_vStatic=1.0; Z_RStatic=1.0;`，对应式(57)。
2. `RVReducerBasic/TANInvoluteGear.cpp:207`：`sigma_Hlim = min(mPinion.sigma_Hlim, mGear.sigma_Hlim)`，即取配对中较低强度（较软材料）作为 C_ZR 的输入，符合 12.3.2.3.1 要求；第 208 行调用 `CalZLZVZR()`；第 214–216 行动态 `sigma_HP` 使用公共 `Z_R`；第 220–222 行静态 `sigma_HPStatic` 使用 `Z_RStatic`；第 233 行参考端点亦使用 `Z_R`。未把两轮强度取平均或误用较硬轮。
3. `RVReducerBasic/InvoluteSingleGearProperties.cpp:76-78`（任务说明简称 `SingleGearProperties.cpp`，仓库实际文件名为 `InvoluteSingleGearProperties.cpp`）：`R_aH = InTolerenceList[4]; R_zH = R_aH * 6;`；`TANInvoluteGear.h:267,270` 中 `R_aH` 单位注释为 um，默认 `R_aH=1.0`、`R_zH=6.0`。采用精确 `Rz=6Ra` 实现脚注 2 允许的近似换算；该结果依赖输入 `RaH` 与近似换算，不是实测 Rz 验收。
4. `RVReducerBasic/InvoluteSingleGearGeometry.cpp:177-181`：`Get_Rho(alpha_wt)` 为 `Rho = 0.5 * db * tan(InAlpha_wt)`，对应式(52)；角度使用代码内既有弧度制三角函数。

**本轮限定范围结论：** 对外啮合、`sigma_Hlim` 在 600–1500 MPa 含 850/1200 边界、`Rz10` 为 1/3/6/12 um、以及静态 Z_R=1 的核对中，**未发现与 ISO 6336-2:2019 式(49)–(57) 的公式、区间端点、单位约定（Rz/Rz10 为 um、rho_red 为 mm，式(50)的 10 为 10 mm）或较低强度配对规则相违背的实现偏差**。这仅是源码/标准一致性审查，不等于产品数值已通过。

**范围外观察（未修改、未验证）：** 原页在式(52)下明确外啮合 `db` 取正、内啮合 `db` 取负；源码 `InvoluteSingleGearGeometry.cpp:117,271` 的 `db` 均为正值，`Get_Rho`（177–181 行）未见按 `IOMeshIndex` 对 `db` 取负号。若产品走内啮合路径，则 `rho_red`/`Rz10`/`Z_R`（以及经 `Rho_red` 的 Z_W 路径）可能不符合内啮合符号约定。该路径超出本轮外啮合低强度/边界范围，未做内啮合验收，也未擅自修改产品。

## 4. 独立算术参考

`reference.py`：仅使用 Python 标准库 `math`/`json`/`pathlib` 的纯算术脚本，不导入 ctypes、不加载 DLL。按题意与产品 C++ `pow()` 使用不同写法：`Rz10` 与 `Z_R` 均用 `math.exp(math.log(...))` 计算；式(54)–(56) 按标准分段；静态一律输出 `Z_R_static=1.0`。运行后生成同目录 `reference.json`。

- 主网格：9 个强度 `[600, 849.999, 850, 850.001, 1000, 1199.999, 1200, 1200.001, 1500] MPa` × 4 个 `Rz10 [1, 3, 6, 12] um` = 36 行，每行含 `C_ZR`、`Z_R`、`Z_R_static`。
- 不对称两轮校验：小轮 `Ra=0.5 um`、大轮 `Ra=3 um`（`Rz1=3 um`、`Rz2=18 um`，式(49)平均 `Rz=10.5 um`）× `rho_red [5, 10, 30] mm` × 9 个强度 = 27 行，用于校验先平均两轮 Rz 再按式(50)缩放及 um/mm 单位约定；全部用 `exp(log)` 计算。
- 脚本内置 7 项边界/单位自检（850/1200 连续性、静态 1、`Rz10=3` 时 `Z_R=1`、式(49)平均值、`rho_red=10 mm` 时 `Rz10` 保持 10.5 um、所有值有限为正），本次全部通过。

参考值摘要（`reference.json` 保存完整双精度；下表为便于阅读的截断显示）：

| sigma_Hlim MPa | C_ZR | Z_R @Rz10=1 | Z_R @Rz10=3 | Z_R @Rz10=6 | Z_R @Rz10=12 | Z_R static |
|---:|---:|---:|---:|---:|---:|---:|
| 600.000 | 0.15000000 | 1.17914764568 | 1 | 0.901250462611 | 0.812252396356 | 1.0 |
| 849.999 | 0.15000000 | 1.17914764568 | 1 | 0.901250462611 | 0.812252396356 | 1.0 |
| 850.000 | 0.15000000 | 1.17914764568 | 1 | 0.901250462611 | 0.812252396356 | 1.0 |
| 850.001 | 0.14999980 | 1.1791473866 | 1 | 0.901250587551 | 0.81225262156 | 1.0 |
| 1000.000 | 0.12000000 | 1.14091831161 | 1 | 0.920187650625 | 0.846745312363 | 1.0 |
| 1199.999 | 0.08000020 | 1.09186713952 | 1 | 0.946057515574 | 0.895024822774 | 1.0 |
| 1200.000 | 0.08000000 | 1.09186689961 | 1 | 0.946057646726 | 0.895025070928 | 1.0 |
| 1200.001 | 0.08000000 | 1.09186689961 | 1 | 0.946057646726 | 0.895025070928 | 1.0 |
| 1500.000 | 0.08000000 | 1.09186689961 | 1 | 0.946057646726 | 0.895025070928 | 1.0 |

所有强度下 `Z_R_static=1.0`。850 与 1200 端点处 C_ZR 分别与两侧平台值 0.15/0.08 连续。

## 5. 本轮检查记录

- 独立算术生成：用随会话可用的 Python 3.12.14（`D:\Deepseek\resources\runtime\primary-runtime\dependencies\python\python.exe`）执行 `python -B reference.py`，退出码 **0**；输出 `grid=36, asymmetric=27; self-checks 7/7; errors=0; wrote=reference.json`。
- 参考二次算术交叉核对（仅核对 JSON 数值与 `pow()` 写法一致，不涉及产品）：退出码 **0**；63 行、0 差异。
- 原页渲染：用 poppler `pdftoppm` 渲染 PDF 第 36–38 页到 PNG，退出码 **0**；仅字体替换警告，页面可读。临时 `render.log` 已删除。
- 未执行：任何 DLL 加载/调用、产品构建/部署、git commit/push；未修改产品、既有测试或其他文档。

## 6. 本轮新增/修改文件（相对仓库根）

全部位于 `tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/`：

- `tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/reference.py`
- `tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/reference.json`
- `tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/report.md`
- `tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/iso6336-2-p-36.png`（原页 PDF36/印刷28 渲染证据）
- `tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/iso6336-2-p-37.png`（原页 PDF37/印刷29 渲染证据）
- `tests/ISO6336ExistingCodeAudit/dsh_zr_dec16/iso6336-2-p-38.png`（原页 PDF38/印刷30 渲染证据）
