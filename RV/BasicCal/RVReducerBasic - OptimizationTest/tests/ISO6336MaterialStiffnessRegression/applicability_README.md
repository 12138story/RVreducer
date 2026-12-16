# ISO 6336-1:2019 现用 Method B / 简化 fsh 适用条件独立条件脚本

本目录新增且仅新增：

- `applicability_conditions.py`：纯独立条件代数 + 可选公开 DLL 观测脚本；
- 本说明/报告 `applicability_README.md`。

未修改现有 `run.py` 与 `README.md`，未改动产品源码、安装程序集、其它测试、旧文档、Git 历史或提交。脚本不构建、不部署、不导入会在导入时执行 main 的模块；仅按路径安全加载本目录已提交 `run.py` 的 fixture/loader 辅助函数（其 `main` 在 `if __name__ == "__main__"` 保护内）。所有观测仅调用公开导出：

```text
CalInvGearStress2(int[34], double[174], double[284])
ExistingObservedStiffness(double[25])
MaterialPropagationSnapshot(double[13])
```

`MaterialPropagationSnapshot` 字段顺序按派活要求固定为：

```text
nE1, N, mred, cp, cga, cgb, Kv, KHb, KFb, KHa, KFa, Ft, b
```

`ExistingObservedStiffness` 25 字段沿用本目录 `run.py` 的公开观测顺序。不访问私有成员；派生输入只改公开 174 数组中的公开槽位。

## 1. 标准原文依据（原文单独列示）

核对原文件 `C:/Users/Administrator/Desktop/机械设计ISO/ISO6336-1-2019.pdf`
（SHA256 `25cc74cdb264b7873d95300b18c288e4e3f002e1157addc9608d16d384e5c74a`），页脚与 PDF 页号如下。以下仅摘录判断边界所需原文/公式，完整引文和结构化条目写入结果 JSON 的 `standard_basis`。

### 1.1 6.2.6 与 6.3（PDF 34 / 印刷 26）

- 低载荷定义：`"Gears that are loaded with a line load of lower than (Ft · KA · Kγ) / b = 100 N/mm are typically defined as low loaded gears related to the internal dynamic factor."` 低于 `50 N/mm` 还有 `"a particular risk of vibration can exist..."` 的原文提示。
- 模型限制：`"Method B or C represents one model ... This model is not valid for low loaded gears and values of Kv-B or Kv-C ≥ 2 might be calculated."`
- 区外：`"If the gears are operated outside of their resonance condition and the calculated dynamic factor is Kv-B or Kv-C > 2, the dynamic factor shall be set to Kv-B or Kv-C = 2."`
- 主共振：`"If the gears are operated within their resonance area (N = 1) and the calculated dynamic factor is Kv-B or Kv-C > 2, ... a specific or more detailed analysis according to Method A should be performed ..."`；不是 `shall` 要求所有工况必须补 Method A；本脚本仅记录，不实现 Method A。
- 6.3：`"If the calculated value of Kv is less than 1,0, the value 1,0 shall be used for Kv."`

### 1.2 6.4.2（PDF 35 / 印刷 27）

- 简化假设：`"the gear pair consists of an elementary single mass and the spring system comprising the combined masses of pinion and wheel..."`、`"each gear pair functions as a single stage gear pair"`；仅当连接轴扭转刚度相对较低时该假设才允许。
- `"loads due to torsional vibration of the shafts and coupled masses are not covered by Kv. These latter loads should be included with other externally applied loads..."`。
- 速度判据（保留原文平方根，不照抄旧报告漏 sqrt 的文字）：

```text
Calculation of Kv by this method is not recommended when the value
(v z1 / 100) * sqrt(u^2 / (1 + u^2)) is less than 3 m/s.
Method C is sufficiently accurate for all cases in this range.
```

即脚本独立计算 `value_m_s = (v*z1/100)*sqrt(u^2/(1+u^2))`，其中 `v = pi*d1*n/60000`；不是不带 sqrt 的旧写法。`not recommended` 不等于 `shall not`；该标志本身不是总体适用性二元验收。

### 1.3 6.5.1–6.5.3（PDF 36–39 / 印刷 28–31）

- 6.5.1：Method B 原则上适用于所有齿轮类型和运行条件，但特定应用/运行领域有限制，需逐项考虑。
- 6.5.3 式(6)：

```text
n_E1 = (30000 / (pi * z1)) * sqrt(c_gamma_alpha / m_red)
```

- 式(9)：`N = n1/n_E1`。式(10)：主共振范围 `N_S < N <= 1,15`。
- 式(11)/(12)（PDF 38 / 印刷 30）：当 `(Ft KA Kgamma)/b < 100 N/mm` 时 `N_S = 0,5 + 0,35*sqrt((Ft KA Kgamma)/(100 b))`；否则 `N_S = 0,85`。
- 原范围文字（PDF 38–39 / 印刷 30–31）：
  - 亚临界 `N <= N_S`；
  - 主共振 `N_S < N <= 1,15`：`"This field should be avoided. Refined analysis by Method A is recommended for Kv."`
  - 过渡 `1,15 < N <= 1,5`：`"Refined analysis by Method A is recommended."`
  - 超临界 `N > 1,5`。
- 6.5.3：`"If a specific transmission design does not align with the simplifications of Method B as described in 6.4.2, then Method A should be used."` 其后列相邻齿轮刚性连接、双小轮驱动大轮、简单行星、惰轮等 6.5.8 情况；本脚本不实现 Method A，也不据此把有限结果判成合格或不合格。

### 1.4 7.5.3.5.1 / 7.5.3.5.2（PDF 65 / 印刷 57；PDF 66 / 印刷 58）

- 7.5.3.5.1：`"For additional methods to determine fsh, Annex A shall apply."`
- 7.5.3.5.2：正文近似式对 `"many common designs"` 足够准确；`"The formula is valid when the elastic modulus and Poisson's ratio of the material are those of steel."`
- 空心轴：`"the deflection component fsh ... is sufficiently accurate, provided that the bore diameter does not exceed 0,5 dsh."`
- 式(59)（单斜/直齿，`B* = 1` 当总功率经单啮合传递，`kunit = 0,023 mm·µm/N`）：

```text
f_sh = (F_m / b) * kunit * [ abs(B* + K' * (l*s/d1^2) * (d1/d_sh)^4 - 0,3) + 0,3 ] * (b/d1)^2
```

- 式(60)（双斜齿，`B* = 1,5` 当总功率经单啮合传递）：同一括号形式，前乘 `2`、`b_B` 代替 `b`；多功率路径另有 `B* = 1 + 2(100-k)/k`（单斜/直齿）与 `B* = 0,5 + (200-k)/k`（双斜齿）原式。
- PDF 66 / 印刷 58：`"A comprehensive analysis is recommended for other arrangements or where the values for s/l exceed those specified in Figure 13, and also where there are additional shaft loads, e.g. from belt pulleys or chain wheels."`

### 1.5 图 13（PDF 68 / 印刷 60）

五条 `K'` 选取 a)–e) 全部明确带 `"(with s/l < 0,3)"`：

```text
a) K'=0,48 stiffened / 0,8 unstiffened
b) K'=-0,48 stiffened / -0,8 unstiffened
c) K'=1,33 stiffened / 1,33 unstiffened
d) K'=-0,36 stiffened / -0,6 unstiffened
e) K'=-0,6 stiffened / -1,0 unstiffened
```

脚注 a：`"When d1/dsh ≥ 1,15, stiffening is assumed; when d1/dsh < 1,15, stiffening is not assumed. For the selection of the factor K' it is assumed that scarcely any or no stiffening at all is to be expected when a pinion slides on a shaft and feather key or a similar fitting, nor when normally shrink fitted."`

图 13 的 `s/l < 0,3` 是近似式 `K'` 的原文标注条件；超过该条件的输入仍可能是合法有限几何，不能当作坏输入或鲁棒性测试，也不能因为程序仍返回有限 `f_sh`/应力就宣称标准通过。`s/l=0.30` 是严格 `<0,3` 的边界值，不满足严格小于；`s/l=0.32` 超出图 13 标注条件。PDF 66 对超出图 13 的 `s/l` 建议综合分析（comprehensive analysis），本脚本只记录原文限制，不补 Annex A 接触印痕法。

## 2. 输入起点与九个有效条件例

起点固定为 `tests/ISO6336Regression/example1.json` 的四个既有有效 174 输入；`divide` 同时与公开模板 34 项契约核对。

| case_id | 来源/内容 | 公共输入变化 |
|---|---|---|
| `baseline` | 既有有效输入 | 无 |
| `standard_tips` | 既有有效输入 | 无 |
| `measured_span` | 既有有效输入 | 无 |
| `strict_standard` | 既有有效输入 | 无 |
| `strict_standard_N_1` | 从 `strict_standard` 派生，目标 `N=1` | 仅公开槽位 `in[70]` 与 `in[162]` 设为 `1 * 独立式(6) n_E1` |
| `strict_standard_N_1p3` | 从 `strict_standard` 派生，目标 `N=1.3` | 仅 `in[70]` 与 `in[162]` 设为 `1.3 * 独立式(6) n_E1` |
| `strict_standard_s_over_l_0p04` | 从 `strict_standard` 派生 | 仅 `in[167]` offset=5 mm（span 保持 125 mm） |
| `strict_standard_s_over_l_0p30` | 从 `strict_standard` 派生 | 仅 `in[167]` offset=37.5 mm（span=125 mm），严格边界 |
| `strict_standard_s_over_l_0p32` | 从 `strict_standard` 派生 | 仅 `in[167]` offset=40 mm（span=125 mm），图 13 条件外合法几何 |

说明：

- 所有九例均为合法有限输入，不改材料/几何/载荷/公差等其它公共字段；不是坏输入、越界或 NaN 鲁棒性测试。
- 四个既有输入材料均为 `MaterialType 10/10`（`Eh/Eh`，钢/钢；`E=206000`、`nu=0.3`、密度 `7.83e-6`），公开 `in[66] gear_pair_type=1`、`in[67] nP=1`。独立 `c_p` 按现行已提交字面材料比分类计算（钢/钢=1.0；若输入为钢/GG=0.74、GG/GG=0.59 也按已提交 `run.py` 字面分类记录，MaterialType 3..6 保留 1.0 且明确不宣称支持）。本脚本不重开材料刚度回归结论，不改 `aeadddc` 行为。
- `strict_standard` 的 `in[165]=0`（无强化声明）且 `in[164]=1`（安装类型 1）；按当前公开规则 `effective = (flag != 0 and d1/d_sh >= 1.15)`，本组为未强化列 `K'=0.8`。脚注 a 的 `d1/d_sh >= 1.15` 原文条件和当前公开 flag 语义分别记录，不把两者混成一个总体满足结论。既有旧条件例若采用强化列 `K'=0.48`，输入/规则不同，不能与本组直接混用。
- 独立算术（非 DLL 观测）：`strict_standard` 的 `d1=141.34011306644808 mm`、`n_E1≈9090.605111 rpm`（360 r/min 时 `N≈0.0396013`，`NS=0.85`，亚临界；速度判据≈`0.4468680469 m/s < 3`）。目标 `N=1`/`N=1.3` 例的独立 `n_E1` 相同，`N=1` 落在主共振范围 `0.85<N<=1.15`，`N=1.3` 落在过渡范围 `1.15<N<=1.5`；对应的速度判据分别约 `11.284`/`14.669 m/s`（均不在 `<3 m/s` 区间）。这些数值是独立条件算术，不是本代理的 DLL 观测结果。

## 3. 运行方式（由主负责人实际运行 DLL 测试）

```powershell
$py = 'C:/Users/Administrator/.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe'

& $py tests/ISO6336MaterialStiffnessRegression/applicability_conditions.py `
  --probe 'D:/Workspace/iso6336_review/nc06_fixed_ratios_dec15/after-observer/bin/ExistingCodeProbe.dll' `
  --product 'RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll' `
  --output 'D:/Workspace/iso6336_review/nc06_fixed_ratios_dec15/applicability_conditions_result.json' `
  --dependency-dir 'RVAutoTest/bin/Debug/net8.0-windows' `
  --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' `
  --dependency-dir 'D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin'
```

- `--probe`、`--product` 成对给出时，才加载并调用公开 DLL；`--output` 可省略（省略时完整 JSON 打印到 stdout）。
- `--dependency-dir` 可重复，行为与既有脚本一致（`os.add_dll_directory`）。
- `--independent-only` 仅用于不加载任何 DLL 的条件代数复核；不能与 `--probe`/`--product` 同时使用。该模式在结果中明确 `dll_observation="not_run"`，不冒充已运行 DLL。
- 结果中的 `fixture.sha256`、`run_status.probe_sha256/product_sha256`、`public_input_sha256`、公开 174 输入和全部派生变化均保留，便于复现；错误/警告和逐项 `checks` 一并写入 JSON。

## 4. 结果结构与“原文 / 观测 / 判断”分离

结果 JSON 顶层分开：

- `standard_basis`：标准条款、页码、原文引文、式(6)/(11)/(12)/(59)/(60) 和图 13 字面值/脚注（原文）。
- `run_status`、`fixture`、`probe_product_field_contract`：运行模式、DLL 路径/哈希、fixture 哈希与字段顺序。
- `cases[]`：每个条件例分别包含：
  - `public_slots_summary`、`public_input_174`、`public_input_sha256`、`derivation`；
  - `independent`：只由公开输入独立计算的几何、`c_thp/C_M/C_R/C_B/c_p/c_gamaalpha/c_gama_beta`、`m_red`、式(6) `n_E1`、`N`、`NS`、`N/NS` 范围、`Ft`/线载荷、6.4.2 带 sqrt 速度判据、`s/l` 和 `abs(s)/l`、当前公式 `f_sh` 所需温度项/系数等；
  - `observed`：DLL 模式下的 25 字段观测、13 字段传播快照、真实快照 `N`、由观测线载荷独立代入式(11)/(12) 的 `NS`、观测线载荷 `Ft*KA*Kgamma/b`、由观测 `F_m=Ft*KA*Kgamma*Kv` 代入式(59)/(60) 的 `f_sh` 行为、公开 284 输出和 probe/product 有限应力对应；
  - `judgment`：与原文分开的 `directly_decidable_conditions`（仅列标准能由现有输入直接判断的阈值/范围/图 13 条件及原文陈述）以及 `original_text_limitations_and_missing_inputs`。
- `checks`、`errors`、`warnings`、`summary`：脚本一致性检查与边界说明。

明确解释规则：

1. **阈值/条件不是总体适用二元验收**：`line_load < 100`、`line_load < 50`、速度判据 `<3 m/s`、`N/NS` 范围、Figure 13 `s/l <0.3` 都只是原文可直接判断的条件标志。结果不设置总体“标准通过/不通过”布尔结论，`summary.overall_standard_applicability_binary_acceptance` 固定为 `"not_assigned"`。
2. **预期式(6)/NS/速度判据独立**：`n_E1`、`N`、`NS`、线载荷、速度判据均由脚本按公开输入和标准公式独立计算，再与观测快照做对应核对；`NS` 不是 `MaterialPropagationSnapshot` 的导出字段，结果中明确标注它由式(11)/(12) 计算。式(6) 核对采用独立 `c_gamaalpha`/`m_red`，不是拿快照 `N` 自证。
3. **有限应力/观测对应只作对应**：`probe` 与 `product` 284 输出仅用于有限值对应（`1e-12` 相对/绝对容差）和输入数组不变性检查；`observed.probe_product_finite_stress_correspondence` 明确标注 `NOT an applicability/strength pass`。有限应力、有限 `f_sh` 或 probe/product 相等不能证明 Method B/fsh 适用性通过。
4. **直齿奇异几何槽显式排除**：`EXCLUDED_SPUR_GEOMETRY = {9, 53, 54, 151, 195, 196}`（beta=0 直齿的无穷导程/相关几何槽）在本脚本所有条件例中都不纳入有限比较计数；即使当前斜齿例的槽值有限，也不计入通过数，若为 NaN 更绝不当通过。结果逐槽记录 probe/product 值及是否有限，并单列说明。非排除槽出现 NaN/Inf 或 probe/product 不一致则是脚本对应错误，不能被排除规则掩盖。
5. **未输入条件不猜已满足**：
   - 7.5.3.5.2 空心轴孔径 `<= 0.5 d_sh`：174 公开输入没有轴内孔直径槽；`in[13]/in[44]` 是齿轮 `D_i`（轮幅/腹板外圆），`in[166]` 是 `d_sh`，脚本不使用 `D_i` 猜轴孔；状态为 `not_determinable_missing_input_not_assumed_satisfied`。
   - 附加轴载荷（皮带轮/链轮等）：没有对应输入槽；状态为 `not_determinable_missing_input_not_assumed_absent`。
   - 6.4.2 单质量/单级/连接轴扭转刚度、轴系扭振载荷、阻尼假设等：174 输入不能完整确定；记录 `not_fully_determinable_from_174_inputs` / `not_assumed_zero`，不假定满足。
   - `f_sh` 的钢 E/ν 条件仅记录公开材料值和原文；不臆造标准数值阈值，不把 MaterialType 10 自动外推为所有工况通过。
6. **Method A / Annex A**：脚本不实现、不补、不把缺少 Method A/Annex A 自动判成公式错误；只记录原文 `should/recommended`、`Annex A shall apply` 及 `not_implemented_and_not_evaluated`。不改 `fsh`/Method B 的任何产品数值或算法。
7. **fixture 固定范围**：仅外部正齿数 `GearPairType=1`、`nP=1` 的本组有效有限条件；不外推行星、内齿、双斜齿、`GearPairType>=500`、薄轮缘/腹板、非钢材料完整强度或鲁棒性。轮体 `C_R=1.0` 实心盘分支作为当前条件上下文记录，不宣称轮缘/腹板适用性验收。

## 5. 退出码与检查

- `0`：fixture/独立条件、观测快照对应、输入数组不变性、非排除槽有限性及 probe/product 有限应力对应均无错误。**`0` 仅表示脚本自身检查与对应关系复现成功，不是 ISO 6336 Method B/f_sh 总体适用性或强度通过。**
- `1`：任一检查失败（例如观测与独立式(6)/NS/速度/刚度算术不一致、快照含非有限、非排除槽出现非有限、probe/product 有限应力不一致、输入数组被修改等）。
- `2`：fixture/参数/DLL 加载错误或缺少必要导出。

本脚本不测试坏输入、NaN/Inf 防护、越界、异常或鲁棒性；不测 NC05/NC14/YDT，不改动既有 `run.py`/`README.md` 或其它目录。

## 6. 本次子代理工作状态（如实）

本子代理**未构建、未运行、未部署任何 DLL，未运行任何产品/回归/DLL 测试，也未改 Git 或提交**。仅执行了本脚本的静态/独立模式检查（`--independent-only`，输出到系统临时目录，不在仓库新增结果文件）：9 个条件例、54 项脚本检查、0 错误，退出码 `0`，确认 fixture 四个既有输入、两个派生 N 例、三个派生 s/l 例及独立条件/结构可生成。真正的 `--probe/--product` DLL 观测与验收由主负责人运行；结果解释必须遵循上面的原文/观测/判断分离和边界。

## 主审补充

7.5.1 f（PDF58/印50）另写中置范围0≤s/l≤0.3，且采用合适螺旋线修正时可例外。图13标注本身为严格<0.3。脚本只计算图示标注是否满足，不将s/l=0.3直接判成整体不适用；也不凭helix枚举证明修正适当。该例外须结合具体布置/修形证据，由设计者核实。已由主负责人运行实际DLL模式：9组405项检查0错误，含条件外行为观察；不代表9个工程适用性验收。
