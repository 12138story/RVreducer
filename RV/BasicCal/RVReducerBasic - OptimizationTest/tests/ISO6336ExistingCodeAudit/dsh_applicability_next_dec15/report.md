# ISO 6336-1:2019 现用近似方法适用性核验（dsh_applicability_next_dec15）

核验基线：HEAD `aeadddc43f2bcda9af4319ccbd0b592a5cff700f` 及当前工作树（含尚未提交的 `InvoluteLoadFactors.cpp` 图13脚注a用户声明修复、`CTANInvGearPair.cs` 输入提示、`RvCalc`/Agent 输入槽位修复等）。本轮只读仓库与桌面标准，只在本工作区写入本报告；未修改产品/其它目录，未构建、未调用/部署DLL、未运行WPF、未Git提交。承接已核进度，**未重跑1296例Kv边界或旧报告18项条件代数**；未查鲁棒性。标准原件：`C:/Users/Administrator/Desktop/机械设计ISO/ISO6336-1-2019.pdf`，SHA256 `25cc74cdb264b7873d95300b18c288e4e3f002e1157addc9608d16d384e5c74a`。

## 1. 结论摘要

1. **Method B 动载系数（`CalDynamicFactorKV`）的公式分段、6.2.6区外2上限、6.3下限1已在源码中实现**；按既有验证不再重复代数复算。但当前近似法的标准适用条件没有被计算/披露，且部分公开入口的实际契约与界面/标准语义不一致：
   - 6.4.2 的 `(v z1/100)·sqrt(u²/(1+u²)) < 3 m/s` 条件可由现有字段 `Velocity/z1/u` 判断，但源码没有计算或提示；原文是“Calculation of `Kv` by this method is **not recommended** … Method C is sufficiently accurate for all cases in this range.”，不是 `shall not`。
   - 6.2.6 低载荷（`lineLoad<100 N/mm` 模型不成立；`<50 N/mm` 有特殊振动风险）、主共振/过渡区 Method A 推荐/主共振 `N=1且Kv>2` 的“should perform”具体分析、6.5.5 NOTE 偏差可达40%、6.5.2 a/c 特殊共振与横向振动等，现有字段大多可判断但产品输出不显示（`N/N_S/lineLoad/Kv` 未进入输出合同）。
   - 6.5.8.4 行星：`GearPairType==2` 的 `m_red` 对应式(23)的 `m_red,1`；`GearPairType==3` 的 `m_red` 对应式(24)+(25)的 `m_red,2`；但标准要求**两个约化质量都算、取较大 `Kv,1/2`**，并要求用**行星轮单齿接触刚度**（不是太阳轮）、`z1` 取太阳轮齿数、`Ft` 为太阳轮总圆周载荷除以行星数 `p`。当前只算一个 `m_red`/一个 `N`，仍用 `c_gamaalpha`；`GearPairType==4` 落入普通 `m1*m2/(m1+m2)`，没有式(26)的旋转齿圈特殊情形或“主要需详细分析”的告知；`GearPairType==1001` 走人字齿 `B*`/`TempB` 分支，但式(60)存在因子2差异（见下）。
   - **所有公开入口的实际传值必须区分**：WPF `ConvertGeometryInputZJ` 与旧 `ConvertGeometryInput` 都把公共几何 `GearPairType` 硬编码为1（`CTANInvGearPair.cs:2036`、`:1982`），界面虽有类型下拉（`:631-632`）但不送入DLL；Agent `AgentCalcTools.cs:126` 同样硬编码1；RvCalc 注册表枚举仅有“一般外啮合=1/内啮合=0”（`interface-registry.json:274`），但原始数组可写任意值。故通过普通WPF/Agent入口实际上到不了 `GearPairType` 2/3/4/1001 分支。
   - `n_P`（UI/Agent/RvCalc默认3，示例例1原始数组为1）同时被当作：`N_m` 载荷除数（所有类型都除 `Ft`）、`GearPairType==2` 的式(23)分母 `p`、`Calf_sh` 的功率分流 `k=100/n_P` 从而 `B*=2n_P-1`（或人字齿 `2n_P-0.5`）。`N_m` 头文件注释却是“啮合接触齿数”（`TANInvoluteGear.h:256`），与行星数/功率分流语义不一致；对普通外啮合单啮合应 `B*=1`，默认 `n_P=3` 会把 `B*` 算成5，且 `Ft` 被除以3。该真实映射必须在合同/说明中冻结，不能仅凭字段名“行星轮个数”推定。
2. **简化 `f_sh`（`Calf_sh`）**：式(59)（直齿/单斜齿）主式与源码一致；但 **7.5.3.5.2 的钢材 E/ν 前提在 7.5.1 h 明写的是“The shaft material is steel”**（轴材料为钢；7.5.1 a 又不计大轮/大轮轴变形），不能把“大轮是GG灰铸铁”自动推成“小轮轴是非钢”，也不能把两轮体的 `Ex/Prxy` 当作轴材料证明。现有输入没有轴材料字段，故该前提**只能由用户确认/证明**。
3. **`D_i` 不是轴孔 `d_i`**：`TANInvoluteGear.h:182` 明注 `D_i` 是“轮缘内腔直径或内齿轮轮辐外圈”，界面标签为“轮幅外圆直径”（`CTANInvGearPair.cs:109`）；它用于 `CalEquivalentMass()` 的转动惯量/等效质量（`InvoluteSingleGearProperties.cpp:88-93`）和轮缘厚度 `s_R`（`InvoluteSingleGearStrength.cpp:340`），不是 7.5.1 g / 7.5.3.5.2 的轴内孔直径。空心轴条件 `bore diameter ≤ 0.5 d_sh` / `d_i/d_sh < 0.5` 不能由 `D_i` 判断；当前没有轴孔输入字段。
4. **图13 `s/l<0.3` 与 `s` 的准确意义**：图13各布置 a)–e) 的 `K'` 标题都带 `(with s/l < 0,3)`；7.5.1 f) 的原文是“pinion is towards the centre of the shaft span (`0 ≤ s/l ≤ 0,3`)”并且“**does not apply if suitable helix correction is used**”。`s` 在图13中是**非负几何距离**（没有负号偏置；方向/转矩端由布置 a)–e) 和 `T*` 输入/输出转矩端表达）。a/b/d/e 的 `s` 是“小轮齿宽中点至轴承跨距中点距离”（`l` 为轴承跨距）；**c) 悬臂布置的 `s` 是右轴承中心到悬臂小轮齿宽中点的距离，不是到跨距中点**，`l` 是轴承跨距。现有界面统一把字段标为“太阳轮齿宽中点至轴承跨距中点距离”（`CTANInvGearPair.cs:181`），对 C 类布置的 `s` 定义不准确；且源码 `TempValue` 直接用输入的有符号 `offset`，未取绝对值、未校验 `s≥0`、未算 `s/l`，负值会进入 `K'·l·s` 项。C 类以外 `s/l<0.3` 未被检查。
5. **式(60)双斜齿（人字齿）分支的旧报告更正**：旧报告称“式(59)/(60)主项与源码一致”范围过宽。原页PDF65/印57式(60)为
   `f_sh = (F_m/b)·2·k_unit·[ |B* + K'·l·s/d1²·(d1/dsh)⁴ - 0,3| + 0,3 ]·(b_B/d1)²`，
   其中前端有显式因子 **2**，`b_B` 是一根螺旋线的齿宽（符号表PDF12/印4）。源码 `InvoluteLoadFactors.cpp:380-386` 对 `GearPairType>=500` 设 `TempB=b/2`，但 `f_sh` 行没有乘2；且界面只有“设计齿宽”一个值，没有声明输入的是总齿宽 `B` 还是单螺旋线齿宽 `b_B`。因此 (59)（`GearPairType<500`）主式一致；**(60)（1001人字齿）分支存在因子2/齿宽口径的实现差异，需主审确认，不能继续笼统声称式(59)/(60)一致**。旧报告其余需更正点见第6节。
6. **可选方法未提供不等于公式错误**：Method A（6.4.1）、Method C（6.6）、Annex A（规范性的附加方法）当前未实现，按既有口径仍不直接判为现有式(15)-(22)/(59)/(60)代数错误。同样，7.5.3.5.2 只称“对许多常见设计足够准确”，在“其他布置、`s/l` 超出图13、附加轴载荷（如皮带轮、链轮）”时原文只是“A comprehensive analysis is **recommended**”；Annex A 是“additional methods”的 normative 入口，“Annex A shall apply”是对附加方法的规范性引用，不是要求所有常见齿轮必须放弃正文近似法。
7. **界面几何 banner 是此前用户要求去掉的**：当前 `mGeometryNotice` 只在 `CTANInvGearPair.cs:1094-1099` 声明、`:2221-2252` 更新文本/颜色，`SetOutputPage()`（`:2253-2312`，仅在 `:2306` 挂 `mOutPairTabControl`）没有再挂载；Git提交 `9fc8d70` 已移除结果页提示栏。**本报告不建议恢复/重新挂载几何 banner，也不建议新增状态算法/新字段/新功能**。若补充说明，最小范围只能落在现有输入标签/Tooltip/既有说明文字上，且不得声称数值有限即适用性通过。
8. **新材料修正不改变剩余限制**：HEAD `aeadddc` 的 `TANInvoluteGear.cpp:137-164` 只在 `c_p` 上乘 `GG(7)/GG(7)=0.59`、`GG(7)/明确钢类(1,2,8–14)=0.74`，随后进入 `c_gamaalpha=...`（`:171-179`）并影响 `CalDynamicFactorKV`（`:180`）；它不改 `Calf_sh`、不检查轴材料/空心轴孔径/附加轴载荷/`s/l`、不提供 Method A/Annex A，也不使 GTS/GGG(3–6) 或其他非钢组合成为已支持；更不能据此声称非钢 `f_sh` 符合。`docs/verification/ISO6336-material-stiffness-fixed-ratios-2026-12-15.md:28-30,45` 已明确该限制。

## 2. 标准原页条款与用词力度（逐页核对）

### 2.1 动载系数 Method B 相关（PDF34–39/印26–31、PDF42–45/印34–37）

**6.2.6（PDF34/印26）**

- “Gears that are loaded with a line load of lower than `(Ft·KA·Kγ)/b = 100 N/mm` are typically defined as low loaded gears related to the internal dynamic factor. For gears that are loaded with a line load of lower than `50 N/mm`, a particular risk of vibration can exist…”
- “Method B or C represents one model for the calculation of dynamic factor. **This model is not valid for low loaded gears** and values of `Kv-B` or `Kv-C ≥ 2` might be calculated. …”
- 共振区外且 `Kv-B/C > 2`：“the dynamic factor **shall** be set to `Kv-B` or `Kv-C = 2`. This value **shall** be used for load capacity calculations …”
- 主共振区 `N=1` 且 `>2`：“the restriction recommended in 6.5.2 b) is valid: ‘Operation in this range should generally be avoided, …’, and a specific or more detailed analysis according to Method A **should** be performed … This factor **shall** be used in the ISO 6336 (all parts) calculations.”
- “In general, all dynamic investigations or detailed analyses **should** be defined based on experience and the requirements of the application. The gear designer **may** use higher or lower values … based on their dynamic investigations or field experience.”

**6.3（PDF34/印26）**：`Kv<1.0` 时“the value 1,0 **shall** be used”；多啮合/行星、太阳轮-行星轮有多个固有频率，超临界时高阶共振“may lead to a higher dynamic factor”；横向振动/轴柔度导致扭转-横向耦合，“may lead to a higher dynamic factor”。

**6.4.1（PDF35/印27）**：Method A 由测量或“comprehensive dynamic analysis of the general system”确定；如此确定时“`Kv` (just as `KHα` and `KFα`) is assumed to have a value of 1,0”。

**6.4.2（PDF35/印27）**：Method B 假设“elementary single mass”、齿对啮合刚度、每个齿轮副按单级处理；只有连接两级的轴扭转刚度“relatively low”时才可忽略其他级；啮合阻尼取平均值；主共振区不受“实际动态载荷通常小于计算值”的阻尼结论保护。原文速度判据（注意平方根，主审已修正旧抄式）：

> “Calculation of `Kv` by this method is **not recommended** when the value `( v z1 / 100 ) sqrt(u² / (1+u²))` is less than 3 m/s. Method C is sufficiently accurate for all cases in this range.”

**6.5.1（PDF36/印28）**：“According to the preconditions and assumptions given in 6.4.2, Method B is suited for all types of transmission (spur and helical gearing with any basic rack profile and any gear tolerance class) and, in principle, for all operating conditions. However, there are restrictions for certain fields of application and operation which will be noted in each case and **should** be taken into account.” 同页 NOTE：6.5.4–6.5.7公式对应试验平均动载荷，亚临界和主共振区测量值通常偏差可达 **+10%**，有其他固有频率时更大。

**6.5.2（PDF36–37/印28–29）**

- a) 亚临界 `N≤NS`：“resonances can exist if the tooth mesh frequency coincides with `N = 1/2` and `N = 1/3`. Under such circumstances the dynamic loads can exceed the values calculated using Formula (13). The risk … is slight for precision helical or spur gears, if the latter have suitable profile modification (gears to tolerance class 5 of ISO 1328-1:2013 or better). When the contact ratio of spur gears is small or if the accuracy is low, `Kv` can be just as great as in the main resonance speed range. If this occurs, the design or operating parameters **should** be altered.” 以及 `(Ft·KA·Kγ)/b < 50 N/mm`：“a particular risk of vibration exists … above all for spur or helical gears of coarse tolerance class running at a higher speed.”
- b) 主共振：“Operation in this range **should generally be avoided**, especially for spur gears with unmodified tooth profiles, or helical gears of tolerance class 6 or coarser … Helical gears of high accuracy with a high total contact ratio can function satisfactorily in this sector. Spur gears of tolerance class 5 or better … **shall** have suitable profile modification.”
- c) 超临界：“The same limitations on gear tolerance class as in b) apply … Resonance peaks can occur at `N = 2, 3 ...` … For some gears … necessary to consider dynamic loads due to transverse vibration … If the critical frequency is near the frequency of rotation, the associated effective value of `Kv` can exceed the value calculated using Formula (21) by **up to 100%**. This condition **should** be avoided.”

**6.5.3（PDF37–39/印29–31）**

- “If a specific transmission design does not align with the simplifications of Method B as described in 6.4.2, then Method A **should** be used. A method for deriving approximate values is specified for the following cases, see 6.5.8: a) two neighbouring gears rigidly joined together; b) one big wheel driven by two pinions; c) simple planetary gears; d) idler gears.”
- 运行区间列表：b) `NS < N ≤ 1.15`：“This field **should** be avoided. Refined analysis by Method A is **recommended** for `Kv`.” c) `1.15 < N ≤ 1.5`：“Refined analysis by Method A is **recommended**.” d) `N > 1.5`：超临界。

**6.5.5（PDF42/印34）**：主共振式(20)，NOTE：“The real value of the dynamic factor can deviate from the calculated value [see Formula (20)] by **up to 40%**. This is especially true for spur gears with incorrectly designed profile modification.” 6.5.6 超临界式(21)；6.5.7 中间区(22)线性插值。

**6.5.8.1、6.5.8.4（PDF43–44/印35–36）**

- 6.5.8.1：“The resonance speed determination for specific transmission designs, which do not align with the simplifications of Method B as described in 6.4.2 **should** be made with the use of Method A. However, other methods **may** be used to approximate the effects.”
- 6.5.8.4：“Because of the many transmission paths which include stiffnesses other than mesh stiffness, the vibratory behaviour of planetary gears is very complex. The calculation of dynamic load factors using simple formulae, such as Method B, is **generally quite inaccurate**. Nevertheless, Method B modified as follows **can be used for a first estimate of `Kv`**. This estimate **should, if possible, be verified** by means of a subsequent detailed theoretical or experimental analysis, or on the basis of operating experience. See also the comments in 6.4.2.”
- a) 齿圈固定：`m_red,1 = (m*_pla m*_sun)/(p m*_pla + m*_sun)` (23)，`m_red,2 = m*_pla` (24)，`m*_pla = (π/8)(d_mpla⁴/d_bpla²)(1−q_pla⁴)ρ_pla` (25)。同页/下页明确：两个约化质量分别求 `n_E,1/2`，**“instead of c_γα, the single tooth contact stiffness of a planet is to be used and the tooth number of the sun for z1”**；**“It shall be noted that `Ft` in Formulae (15) to (17) is equal to the whole peripheral load of the sun divided by the number of planets p. The dynamic factor `Kv,1/2`, can be estimated using the resonance speed, `n_E,1/2`, calculated with `m_red,1/2`; for further calculation the larger of the two factors `Kv,1/2` is to be used.”**
- b) 转动齿圈：多数需详细分析；仅在太阳轮与齿圈约化质量远大的特殊情形可按式(26)估算。

### 2.2 等效错位 `f_sh` 与图13相关（PDF57–58/印49–50、PDF65–66/印57–58、PDF68/印60）

**7.5.1 General（PDF57–58/印49–50）**（正文说明 `f_sh` 弹性变形公式的假设 a)–i)）：

- a) 大轮和大轮轴变形不计入基本计算；需要时另行评估，并按正确符号加到 `f_ma`。
- b) 箱体和轴承变形不计入；需要时另行评估并按正确符号加到 `f_ma`。
- c) 轴承游隙不计入；若游隙导致明显轴倾斜，另行评估并按正确符号加到 `f_ma`。
- d) 假定实际载荷分布下的弯曲/扭转变形与沿齿宽均布载荷计算值相差不大；该假设对低 `K_Hβ` 有效，`K_Hβ` 越高越不成立。
- e) 轴承不吸收弯矩。
- f) 小轮布置符合图13；“Note that the restriction that the pinion is towards the centre of the shaft span (`0 ≤ s/l ≤ 0,3`) **does not apply if suitable helix correction is used**. Note also that the factor `K′` takes into account the stiffening effect of the pinion body.”
- g) 小轮轴为等直径 `d_sh`、实心（或空心轴 `d_i/d_sh < 0,5`），或至少可满意地作此近似。
- h) “The shaft material is steel.”（**轴材料为钢**）
- i) 作用在小轮轴上的附加外载荷（例如轴联轴器）对齿宽范围内弯曲挠度影响可忽略。

**7.5.3.5.1（PDF65/印57）**：`f_sh` 计入“bending and twisting of the pinion and pinion shaft”；“For additional methods to determine `f_sh`, **Annex A shall apply**.”（Annex A 是规范性的附加方法入口，PDF101–103/印93–95给出接触印痕法，需要装备、实测和部分载荷等条件。）

**7.5.3.5.2（PDF65/印57）**：“The following calculation is sufficiently accurate for **many common designs**.” 约定：弯曲分量 = 齿宽中点轴挠度斜率 × 齿宽 `b`，`Fm` 假定作用在齿宽中点；扭转分量按直径 `d1` 实心圆柱、载荷沿齿宽均布计算；“**The formula is valid when the elastic modulus and Poisson's ratio of the material are those of steel.**”；公式含经验常数项；“Concerning hollow shafts, the deflection component `f_sh`, derived from either of these formulae, is sufficiently accurate, **provided that the bore diameter does not exceed 0,5 d_sh**.”

式(59)（直齿和单斜齿，原页PDF65/印57）：
`f_sh = (F_m/b)·k_unit·[ |B* + K'·(l·s/d1²)·(d1/dsh)⁴ − 0,3| + 0,3 ]·(b/d1)²`，`k_unit=0,023 mm·µm/N`；
单啮合总功率传递时 `B*=1`。多功率路径时，若仅有 `k%` 输入通过一个啮合：`B*=1+2(100−k)/k`（直齿/单斜齿）；`B*=0,5+(200−k)/k`（人字齿）。

式(60)（人字齿，原页PDF65/印57）：
`f_sh = (F_m/b)·2·k_unit·[ |B* + K'·(l·s/d1²)·(d1/dsh)⁴ − 0,3| + 0,3 ]·(b_B/d1)²`；
单啮合时 `B*=1,5`。`b_B` 按符号表PDF12/印4为“face width of one helix on a double helical gear”；`B` 按PDF11/印3为双螺旋总齿宽（含中间间隙）。`K'` 按图13取。

**PDF66/印58**：“A comprehensive analysis is **recommended** for other arrangements or where the values for `s/l` exceed those specified in Figure 13, and also where there are additional shaft loads, e.g. from belt pulleys or chain wheels.” 同页还要求“Substitute the absolute value `f_sh` in Formulae (54) and (55).”（下游式54/55取 `f_sh` 绝对值；代码式386用 `abs(B_x+TempValue-0.3)+0.3` 得正值）。同页7.5.3.5.3/.4另规定：鼓形高度/齿端修薄量超过附录B时，应以折减齿宽 `b` 代替承载能力公式中的齿宽；该二款不是本次7.5.3.5.1/.2核心，但现有实现未做折减/未检查，列为剩余条件。

**图13（PDF68/印60）**：标题“Figure 13 — Constant, `K'`, to take into account the pinion offset”。各布置准确意义与图面/`s` 基准：

| 布置 | 图面含义（轴系/转矩端） | `s` 的基准；`l` 的基准 | 强化 `K'` | 无强化 `K'` | 图注条件 |
|---|---|---:|---:|---:|---|
| a) | 小轮在两轴承之间，`T*`在左端（输入/输出转矩端在同一侧），小轮偏向左/靠转矩端 | `s`：小轮齿宽中点到两轴承跨距中点；`l`：两轴承跨距 | +0,48 | +0,8 | `s/l < 0,3` |
| b) | 小轮在两轴承之间，`T*`在右端（转矩端与小轮偏置相反），小轮偏左 | `s`：同 a)（到跨距中点）；`l`：轴承跨距 | −0,48 | −0,8 | `s/l < 0,3` |
| c) | 小轮悬臂在两轴承跨距右侧之外，`T*`在左端 | **`s`：右轴承中心到悬臂小轮齿宽中点的距离（不是到跨距中点）**；`l`：轴承跨距 | +1,33 | +1,33 | `s/l < 0,3` |
| d) | 同轴两齿轮，转矩路径同侧（图面小轮在左、另一齿轮在右） | `s`：小轮齿宽中点到跨距中点；`l/2` 为左轴承到跨距中点 | −0,36 | −0,6 | `s/l < 0,3` |
| e) | 同轴两齿轮，转矩路径异侧 | `s`：小轮齿宽中点到跨距中点；`l/2` 为左轴承到跨距中点 | −0,6 | −1,0 | `s/l < 0,3` |

- Key：“`T*` is the input or output torqued end, not dependent on direction of rotation.”
- NOTE 1：“Dashed line indicates the less deformed helix of a double helical gear.”
- NOTE 2：“`f_sh` is determined from the diameter in the gaps of double helical gearing mounted centrally between bearings.”
- 脚注a：“When `d1/dsh ≥ 1,15`, stiffening is assumed; when `d1/dsh < 1,15`, stiffening is not assumed. For the selection of the factor `K′` it is assumed that scarcely any or no stiffening at all is to be expected when a pinion slides on a shaft and feather key or a similar fitting, nor when normally shrink fitted.”
- 7.5.1 f) 还给出“合适螺旋线修正时 `0 ≤ s/l ≤ 0,3` 限制不适用”的例外；这是图13 `s/l` 条件的相邻条款，不能忽略，但代码没有把该例外与现有 `HelixModificationType` 关联。

## 3. 实际代码与公开入口追踪（只读，行号为当前工作树）

### 3.1 原生调用链

- 导出声明：`RVReducerBasic/InterfaceForCSharp.h:17` `CalInvGearStress2`；`:33` `CalCrankShaftSystem2`。旧 `CalInvGearStress` 在 `:16` 已注释，不是可调用入口。
- `CalInvGearStress2`（`InterfaceForCSharp.cpp:152-305`）：`ConvertInputDataToInvObj`（`:693-735`）依次调用 `DefineGearPairGeometryZJ`（`InvoluteGearPairGeometryZJ.cpp:73-88`，读取 `InPairCommonData[4]`→`GearPairType`、`[5]`→`n_P`，并置 `mGear.N_m=mPinion.N_m=n_P`；`:91-94`重载）→`DefineGearPairMaterial`（`TANInvoluteGear.cpp:74-78`）→`DefineGearPairApplicationData`（`:80-92`）→`DefineGearPairTolerance`（`:94-98`）→`DefineLoadPara`（`:38-66`）→`DefineGearPairAssembleData`（`:100-107`）→`InterfaceCalGeometryAndStrength`（`:155`）→`TANInvoluteGear.cpp:271-281`→`CalBasicFactors`（`:109-184`）→`CalDynamicFactorKV()`（`:180`）和 `CalFaceLoadFactorsKHbetaKFbeta()`（`:181`，内部 `Calf_sh()` 在 `InvoluteLoadFactors.cpp:161`）。
- `CalInvGearStress2` 输出（`InterfaceForCSharp.cpp:157-303`）：两轮各142列应力/几何/接触/滑动等，**没有 `K_v`、`f_sh`、`N`、`N_S`、`V_K`/`Velocity`、Method 适用性字段**；特别 `OutData` 中 `omega1`（:217）和 `v_n`（:218）不是 `Velocity`。
- `CalCrankShaftSystem2`（`InterfaceForCSharp.cpp:366-400`）：`:397` 转换渐开线输入，`:399` 用 `DefineLoadPara(gRVReducer.mFirstPairMotorInputTorque, gRVReducer.mFirstPairPinionRPM, ..., 0,0)` 覆盖载荷，`:400` 调 `InterfaceCalGeometryAndStrength()`；同样经过 `CalDynamicFactorKV`/`Calf_sh`，输出为整机/轴系结果而非 Kv/fsh 适用性说明。
- `RecommondPara`（`InterfaceForCSharp.cpp:772-873`）：调用 `InvoluteGeometryRecommendation.cpp` 的 `InterfaceCalGeometryAndStrength()`（`:178`、`:249`、`:261`，用于参数推荐/变位优化）也会触发这两个方法；推荐路径没有 Kv/fsh 适用性输出。
- 结论：`CalDynamicFactorKV`/`Calf_sh` 被上述所有到达 `InterfaceCalGeometryAndStrength` 的公开导出触发；仅 `CalGeometry`（几何）不触发强度链路。

### 3.2 `CalDynamicFactorKV`（`RVReducerBasic/InvoluteLoadFactors.cpp:7-146`）

| 行 | 实际实现 |
|---|---|
| 10 | `Velocity = d_1 * Pi*mPinion.n / 6e4`（节线速度m/s，`_CiteGearPara` 将 `d_1` 绑定 `mPinion.d`） |
| 11-14 | `mPinion/mGear.CalEquivalentMass()`；`m1/m2=EquivalentMass`（`InvoluteSingleGearProperties.cpp:88-93`，用 `D_i/dm` 和 `Density`） |
| 15-20 | `GearPairType==1`：`m_red = m1*m2/(m1+m2)`（普通外啮合/6.5.9式(30)两质量约化） |
| 21-24 | `GearPairType==2`：`m_red = m1*m2/(m1 + n_P*m2)`（与式(23) `m_red,1` 同形，若 `m1=m*_sun`、`m2=m*_pla`、`p=n_P`） |
| 25-28 | `GearPairType==3`：`m_red = Pi/8 * d_m1^4/d_b1^2 * (1 - q1^4) * rho1`（`rho1=mPinion.Density`，`q1=DidmRatio=D_i/dm`；与式(25) `m*_pla` 同形、即式(24) `m_red,2`，若 pinion=planet） |
| 29-32 | 其他（含 4 转动齿圈、1001 人字齿、未知值）：`m_red = m1*m2/(m1+m2)`；没有式(26)旋转齿圈特殊分支。 |
| 33-34 | `n_E1 = 30000/pi/z1 * sqrt(c_gamaalpha/m_red)`；`N = mPinion.n/n_E1` |
| 37-45 | `lineLoad = K_A*K_gama*F_t/b`；`<100` 时 `N_S=0.5+0.35*sqrt(lineLoad/100)`，否则 `N_S=0.85`；**只用于NS，不检查低载荷模型不成立、不提示<50风险** |
| 46-75 | `Xi_Gama` 分界（>2 / >2.5 / 1.5–2.5 / ≤1.5）赋 `Cv1..Cv7`（Table 8） |
| 76-115 | `f_pb=max`、`f_ffalpha=max`；`y_p/y_f=Get_y_alpha`（两轮材料/σHlim不同时取平均）；`Bp=c_p*f_pb_eff/lineLoad`、`Bf=c_p*f_ffalpha_eff/lineLoad`；精度≥6则 `Bk=1`，否则式(17)含 `abs` 与未给C时Table 8 `Cay` |
| 117-133 | 四段：`N<=N_S` 式(13)；`N_S<N<=1.15` 式(20)；`N>=1.5` 式(21)；`1.15<N<1.5` 式(22)线性插值 |
| 135-139 | 注释“6.2.6: outside the main resonance range, use 2 ... Within resonance retain the calculated result: Method A assessment is still required.”；条件 `(N<=N_S || N>1.15) && K_v>2.0` → `K_v=2.0`（仅区外；主共振 `N_S<N<=1.15` 保留>2） |
| 141-144 | `K_v<1.0` → `K_v=1.0`；注释保留NaN可见；**无 `sqrt(u²/(1+u²))*v*z1/100` 阈值判断，无任何 Method A/C/行星/低载荷/主共振/过渡/横向振动的输出或状态位** |

下游传播：`CalFaceLoadFactorsKHbetaKFbeta`（`:149-260`）`F_m=F_t*K_A*K_gama*K_v`（:152）→`Calf_sh()`（:161）→`f_ma`（:162）→`F_beta_x`（:208-220）→下限（:224-226）→`F_beta_y`（:242）→`K_Hbeta`（:244-251）→`K_Fbeta`（:252-258）；`CalFaceLoadFactorsKHalphaKFalpha`（:263-303）用 `F_tH`（:265）和 `K_Halpha/K_Falpha`；`CalSurfaceDurability`（`TANInvoluteGear.cpp:186-244`，接触应力 `:202`）和 `CalToothBendingStrength`（`:246-268`，弯曲 `TotalK` `:264`）消费这些量。因此 Kv/fsh 的适用性条件会进入最终应力与安全系数；不能把“中间量有限”当作适用性验收。

### 3.3 `Calf_sh`（`RVReducerBasic/InvoluteLoadFactors.cpp:306-387`）

| 行 | 实际实现 |
|---|---|
| 310-314 | 图13脚注a注释：`d1/dsh>=1.15`假定强化；但滑配/平键等及普通热套假定几乎/无强化；`IsShaftStiffening`为用户声明（0=无强化，1=允许强化）。 |
| 318-319 | `effectiveStiffening = IsShaftStiffening != 0 && d_1/d_sh >= 1.15;`（当前工作树已改，用户0在直径比≥1.15时不再被强制覆盖；旧HEAD 77a7057是`if <1.15 0 else 1`强制覆盖，旧报告未指出该覆盖） |
| 320-343 | 非强化 `k_p`：AssembleType 1..5 = `0.8, -0.8, 1.33, -0.6, -1.0`（匹配图13 a–e 无强化列；default/else=-1.0） |
| 344-367 | 强化 `k_p`：`0.48, -0.48, 1.33, -0.36, -0.6`（匹配图13 a–e 强化列；default/else=-0.6） |
| 368 | `TempValue = k_p * PinionMeanPointToSpanMeanPointDistance * BearingSpanLength / d_1^2 * pow(d_1/d_sh,4)`：直接使用 `offset` 与 `span` 的有符号数；**没有取 `abs(offset)`、没有 `s≥0`/`l>0` 校验、没有 `s/l<0.3` 检查** |
| 374-379 | `GearPairType<500`：`TempB=b`；`Tempk=100/n_P`；`B_x=1+2*(100-Tempk)/Tempk`（化为 `2*n_P-1`；`n_P=1`时1，匹配式59单啮合 `B*=1`；多路径 `k=100/n_P`） |
| 380-385 | `GearPairType>=500`（1001人字齿）：`TempB=b/2`；`Tempk=100/n_P`；`B_x=0.5+(200-Tempk)/Tempk`（`n_P=1`时1.5，匹配式60单啮合 `B*=1.5`；多路径 `B*=0.5+(200-k)/k`） |
| 386 | `f_sh = F_m/b * 0.023 * (abs(B_x + TempValue - 0.3) + 0.3) * pow(TempB/d_1, 2)`：对 `<500` 与式(59)一致；对 `>=500` 缺式(60)前端的因子 `2`（且 `TempB=b/2` 假定 `b` 为总齿宽，界面/契约未声明输入是总齿宽 `B` 还是单螺旋线宽 `b_B`）。 |

**缺失的适用性条件**：无钢轴材料检查（不读 `Ex/Prxy`，也无轴材料字段）；无空心轴内孔字段/检查（`D_i`不是内孔）；无附加轴载荷字段/检查；无“其他布置”检查（仅5种AssembleType，超出图13布置不做提示）；无7.5.1 f)合适螺旋线修正使`s/l`限制不适用的判断；无Annex A接触印痕法路径；无`s/l`/`s`符号验证；无图13 Note2人字齿中间间隙直径说明。`D_i`在上游只进入 `CalEquivalentMass`（`:88-93`）等，不进入 `Calf_sh`。

### 3.4 公开入口、输入字段与输出合同

| 入口/位置 | 实际输入与传递 | 当前输出/告知 |
|---|---|---|
| WPF输入定义 `RVReducerDesignApp/CTANInvGearPair.cs:144-183` | 两轮物性：弹性模量/泊松比/屈服/抗拉/寿命极限/密度；几何“轮幅外圆直径”`:109`；装配5个有效字段 `:178-183`：安装类型、是否为刚性轴、太阳轮轴直径、太阳轮齿宽中点至轴承跨距中点距离、轴承跨距；**无轴材料、无轴内孔、无附加轴载荷、无连接类型字段** | 安装类型下拉键 `[1,2,3,4,5]` 标签 `["A","B","C","D","E"]` `:694`；刚性轴Tooltip `:695-696` 只讲图13脚注a强制/连接例外与d1/dsh，不含`s/l`、钢轴、空心轴孔径、附加载荷、Annex A。**安装类型无Tooltip说明A–E含义/`s`基准/`T*`端**。 |
| WPF输入传递 `CTANInvGearPair.cs:1949-2041`、`:2042-2125` | `ConvertGeometryInputZJ` 读 `轮幅外圆直径`→`[13]` `:2011`；**`IODllInputData[...+4] = 1` 硬编码 `GearPairType=1` `:2036`**；`[...+5] = 行星轮个数` `:2037`；旧 `ConvertGeometryInput` 同样硬编码1 `:1982`。材料Ex/Prxy按两轮写入`:2049-2050`。装配 `:2119-2125` 写 `[AssembleType, IsShaftStiffening, d_sh, offset, span, 0]`。 | 界面“齿轮副类型”下拉`:631-632`值 `[1,2,3,4,1001]` 未传入；界面“行星轮个数”默认3（`:1728`/`:1734-1738`）；例1原始数组为 `n_P=1`。 |
| WPF调用/输出 `CTANInvGearPair.cs:2188-2198`、`:184-328`、`:329-337`、`:2162-2177` | `CalPageData` 调 `CalInvGearStress2`（`:2192-2194`）；输出列 `mOutPutHeadName`（`:184-328`）和分组名 `:329-497`，`ConvertStressOutput` `:2162-2173` 按列绑定 | **无 `Kv`、`f_sh`、`N`、`N_S`、`Velocity`、Method A/Annex A/适用性字段**；`mGeometryNotice` 仅声明`:1094-1099`、更新`:2221-2252`，`SetOutputPage` `:2253-2312` 只添加 `mOutPairTabControl`（:2306），**未挂载**；且其文本只含几何工况/加工端点/强度有限性，不含 Kv/fsh 条件。**不要建议恢复该banner**。 |
| RvCalc `RvCalc/interface-registry.json:246-319`、`RvCalcRunner.cs`、`GearStrengthResultStatus.cs` | `CalInvGearStress2` 参数子集`:260-289`：有 `gearPairType` 枚举仅 `{"一般外啮合":1,"内啮合":0}` `:274`（与界面`[1,2,3,4,1001]`不一致），`planetCount` 仅 `in[67]` `:275`；**无装配类型/刚性轴/轴径/offset/span/E/Prxy/D_i/附加载荷语义参数**，但 `arrays`/`arraysFile` 可写原始174数组任意槽位。模板 `templates/invGearStress2.json`：`in[66]=1, in[67]=3, in[164..169]=[5,0,17,0,34,0]` | 输出只列26项（`:290-318`），无Kv/fsh/N/NS；`Warnings` 仅模板/未知数组等（`:284-294`、`:377`）；`GearStrengthResultStatus.InvalidReason`（`:6-17`）只检查两轮6项关键应力是否有限；有限即 `Ok=true`（除错误）。 |
| Agent `RVReducerDesignApp/Services/Agent/AgentCalcTools.cs` | 工具schema `:29-46` 仅模块/齿数/压力角/螺旋角/中心距/扭矩/转速/寿命/行星数；`BuildInput :90-162`：`data[66]=1` 硬编码 `:126`、`data[67]=planetCount` 默认3 `:127`、材料 Eh10/Ex206000/ν0.3 `:133-136`、应用 `:139-141`、装配硬编码 `{5,0,17,0,34,0}` `:152-153`；`RunInvGearStress :75-87` 直接调 `CalInvGearStress2`；`FormatOutput :185-226` 只打应力/几何/异常 | 无Kv/fsh/N/NS/Method/Annex/适用性提示；只调用 `GearStrengthResultStatus.InvalidReason` 并在接触应力异常时提示输入可能不物理。 |
| Agent RvCalc路由 `Services/Agent/AgentRvCalcTool.cs:44,93` | 通过接口名调用 `RvCalcRunner` 的 `CalInvGearStress2` | 继承RvCalc的输出/状态限制；无Kv/fsh适用性告知。 |
| 原生/整机 `InterfaceForCSharp.cpp:366-400` `CalCrankShaftSystem2` | 从数组取渐开线输入（可含原始 `GearPairType/n_P`/装配槽），`DefineLoadPara` 覆盖载荷，调用 `InterfaceCalGeometryAndStrength` | 输出为整机/轴系结果，不含Kv/fsh适用性拒绝或告知。 |
| 文档/记录 | `docs/verification/ISO6336-existing-code-load-boundaries.md:17-25`、`ISO6336-MethodB-change-record.md:135-142`、`ISO6336-model-applicability-q05-2026-12-14.md:10`、验收矩阵K02/NC-07/NC-10等记录了限制 | 仅为文档层面；不能替代产品输出/输入说明，且不得将“有限结果”当适用性通过。 |

### 3.5 GearPairType 与 6.5.8.4、`n_P` 真实映射

- 定义/标签：`TANInvoluteGear.h:31-37` 宏：`1=ExternalMeshNotation`（一般外啮合）、`2=SunToPlanetMeshNotation`（内啮合太阳轮比行星轮）、`3=PlanetToFixedRingMeshNotation`（内啮合行星轮比固定齿圈）、`4=PlanetToMovabledRingMeshNotation`（转动齿圈）、`1001=DoubleHexlixMeshNotation`（人字齿外啮合）；界面下拉`:631-632`标签与之一致。`GearPairType` 只在 `InvoluteLoadFactors.cpp:15-32`（m_red）和`:374-385`（B*）被消费；几何/内啮合标记 `IOMeshIndex` 由齿数符号决定（`InvoluteSingleGearGeometry.cpp:102,242`），不是由 `GearPairType` 决定。WPF/Agent硬编码1，故普通界面/Agent实际只有普通外啮合 `m_red` 分支。
- 6.5.8.4行星对照：
  - `GearPairType==2`：`m_red = m1*m2/(m1+n_P*m2)` 展开为 `m*_sun*m*_pla/(m*_sun + p m*_pla)`，与式(23) `m_red,1` 相同（取 `m1=m*_sun`、`m2=m*_pla`、`p=n_P`）；`z1` 绑定 `mPinion.Z`（太阳轮齿数，若 gear0 确为太阳轮）。但式(24)/(25)的 `m_red,2`、两个共振转速、两个 `Kv` 取较大值、以及“行星轮单齿接触刚度替代 `c_gamaalpha`”均未实现/未选择；当前只用 `c_gamaalpha`（`TANInvoluteGear.cpp:171-179`）和单个 `n_E1/N`。
  - `GearPairType==3`：`m_red = π/8·dm1⁴/db1²·(1−q1⁴)·ρ1`（`q1=D_i/dm`，`ρ1=mPinion.Density`），与式(25) 的 `m*_pla` 及式(24) `m_red,2=m*_pla` 同形（若 pinion=planet，此时 `z1` 是 `mPinion.Z` 即行星轮/小轮齿数，不是太阳轮齿数）。仍缺式(23) `m_red,1`、两个 `Kv` 取大、行星轮单齿接触刚度；`Ft` 是否等于“太阳轮总圆周载荷/`p`”取决于输入扭矩/小轮定义，代码未声明。
  - `GearPairType==4`（转动齿圈）：落入 `else` 的 `m1*m2/(m1+m2)`；未实现式(26)，也未按6.5.8.4 b)“多数需详细分析，仅特殊情形可假定式(26)”控制/告知。
  - `GearPairType==1001`：`m_red` 落 `else` 普通两质量；`Calf_sh` 走 `>=500` 人字齿 `B*` 分支（`TempB=b/2`），但缺式(60)因子2（见第1/2节）。`GearPairType` 其他未知值：`m_red` 普通两质量，`Calf_sh` 走 `<500` 直齿/单斜齿公式，无适用性声明。
- `n_P` 真实映射（非仅“行星轮个数”）：
  1. `InvoluteGearPairGeometryZJ.cpp:81-87`（及普通版`:16-19`）读取 `InPairCommonData[5]`→`n_P`，并设置 `mPinion.N_m=mGear.N_m=n_P`；`TANInvoluteGear.cpp:115` 和 `InvoluteSingleGearProperties.cpp:98` 用 `N_m` 除 `F_t`（`2000*T/d/N_m`）。因此 `n_P` 对所有 `GearPairType` 都是切向力除数（覆盖 `N_m` 头文件“啮合接触齿数”注释，`TANInvoluteGear.h:256`）。
  2. `InvoluteLoadFactors.cpp:23`：仅 `GearPairType==2` 的 `m_red` 分母使用 `n_P` 作为行星数 `p`。
  3. `InvoluteLoadFactors.cpp:374-385`：`Tempk=100/n_P`→`k%`，所有类型都按等分 `n_P` 条功率路径计算 `B*`：`n_P=1`给 `B*=1`（<500）或1.5（≥500）；`n_P=3`给 `B*=5` 或5.5。标准只对“more than one power path, only k% input through one gear mesh”定义该式，普通单啮合应 `k=100 → B*=1`；因此界面默认 `n_P=3` 配普通外啮合（WPF硬编码`GearPairType=1`）会用 `Ft/3` 和 `B*=5`，不是“单个普通外啮合、总功率经一个啮合”的标准情形。若用户真实意图为3个行星轮均载，则 `GearPairType` 应为2/3（但WPF当前硬编码1），并且6.5.8.4还要求两约化质量/单齿刚度/取大Kv；当前契约不能自动保证。
  4. 默认/示例差异：WPF/Agent/RvCalc模板默认 `n_P=3`（`CTANInvGearPair.cs:1728`、`AgentCalcTools.cs:127`、`invGearStress2.json in[67]=3`），而 `tests/ISO6336Regression/example1.json` 四个例子的 `in[67]=1`；不能拿例1通过反推默认 `n_P=3` 的组合适用性。

## 4. 标准前提、现有字段可判断性、当前实现与分类

### 4.1 Method B `Kv`

| 标准前提/条款（页） | 现有字段是否可判断 | 当前实现 | 分类 |
|---|---|---|---|
| 6.5.1：Method B适用于直齿/斜齿任意基本齿条/精度，原则上全部工况，但各条限制“should be taken into account”（PDF36/印28） | 齿型/精度由几何/公差字段可知；系统限制需用户确认 | 公式分支按Table 8/式(13)-(22)已实现 | 公式已满足；工况限制需用户确认/不可全自动覆盖 |
| 6.4.2：单质量、单级、其他级影响忽略（连接轴扭转刚度低时允许）；啮合阻尼平均（PDF35/印27） | 无其他级/轴系扭转刚度/阻尼字段 | 单齿轮对模型，固定阻尼假设；`CalDynamicFactorKV`不读取其他级 | 模型假设已按Method B采用；其他级/系统需用户证明或Method A，不可覆盖 |
| 6.4.2：`(v z1/100)·sqrt(u²/(1+u²)) < 3 m/s`时Method B“not recommended”，Method C足够准确（PDF35/印27） | **可**：`Velocity`、`z1`、`u`已有（`CalDynamicFactorKV:10,34`；`u=mGear.Z/mPinion.Z`由几何）；旧报告已用真实判据算得例1 `0.4468680469 m/s`、合成直齿1450 r/min `1.1524122388 m/s`（均<3） | 不计算该阈值，不提示；仍输出有限Method B `Kv` | 需用户证明/披露；Method B“not recommended”非公式错误；Method C未提供属可选方法未提供 |
| 6.2.6：`lineLoad<100 N/mm`低载荷→模型不成立；`<50 N/mm`特殊振动风险（PDF34/印26） | **可**：`lineLoad=K_A*K_gama*F_t/b`已在`:37`计算，`F_t/K_A/K_gama/b`已有 | `lineLoad`只用于`N_S`分段（`:38-45`），不检查模型有效性/不提示<50 | 模型有效性条件需用户证明/披露；非公式错误 |
| 6.2.6：共振区外`Kv-B>2`“shall be set to 2”（PDF34/印26） | `N/N_S/K_v`已有 | `:138-139`对`(N<=N_S || N>1.15)&&K_v>2`置2 | **已满足**（旧1296例已验证，本报告不重算） |
| 6.2.6：主共振`N=1`且`Kv-B>2`→具体/更详细Method A分析“should be performed”；6.5.2 b)避免；6.5.5 NOTE偏差可达40%（PDF34,36,42） | **可**：`N`、`K_v`已有（`:33-34,124`）；是否实际适合运行仍需用户确认 | 主共振保留>2值（不套2）；仅源码注释`:135-137`“Method A assessment is still required”，无状态/输出/UI告知 | Method A可选未提供（不判公式错误）；主共振适用性/披露缺口→需用户证明/分析，不可由产品覆盖 |
| 6.5.2 a)：亚临界`N=1/2,1/3`共振、超式(13)风险、小重合度/低精度可如主共振；设计/运行参数should be altered；<50风险（PDF36/印28） | `N`可算，但无专门1/2、1/3校核/接触质量评估字段；精度/重合度已有但不能证明无风险 | 仅按`N<=N_S`用式(13)，无该风险判断/提示 | 需用户证明/披露；不可自动覆盖 |
| 6.5.2 b)：主共振避免；斜齿高精度大重合度可工作；直齿5级或更好shall有合适齿廓修形（PDF36-37/印28-29） | `N/N_S`、`ToleranceClass`、`IsProfileModification`/`C_a/C_f`已有；但“合适齿廓修形”实际量/验证无字段证明 | 按区间算式(20)，不检查修形适合性/不提示avoid | 需用户证明（修形/精度）；不可自动覆盖 |
| 6.5.2 c)：超临界`N=2,3...`峰、横向振动、临界频率接近转频时`Kv`可超式(21)达100%，should be avoided（PDF37/印29） | `N`可算；横向固有频率/临界转频无字段 | 按`N>=1.5`用式(21)，无横向振动/高阶共振判断/提示 | 需用户证明/系统分析不可覆盖；可选分析未提供 |
| 6.5.3：不符合6.4.2简化设计（两刚性连接同轴轮、一大轮两小轮、简单行星、惰轮）时Method A should be used；6.5.8给近似（PDF37-38/印29-30） | `GearPairType`只能部分标志行星；无惰轮/两小轮/两同轴刚性轮分支输入；WPF/Agent还硬编码1 | 仅1/2/3/4/else分支；无6.5.8.2/3/5专用路径/声明；4落普通两质量 | 需用户证明/专用方法可选未提供；不把缺Method A/其他近似判为现有公式错误 |
| 6.5.8.4 a)：行星简单式“generally quite inaccurate”；修正Method B仅首估，should if possible由详细理论/试验/运行经验验证；两个约化质量式(23)-(25)、行星轮单齿接触刚度、z1太阳轮齿数、`Ft=太阳轮总圆周载荷/p`、取`Kv,1/2`较大（PDF43-44/印35-36） | `GearPairType`、`n_P`、`m1/m2`、`Density`、`D_i/dm`已有；但WPF/Agent硬编码1使2/3不可达；无“行星轮单齿接触刚度”单独输入/计算，无两约化质量选择状态；输入扭矩是总太阳轮还是小轮/行星轮未声明 | 2给式(23)形；3给式(25)形`m_red,2`；只算单个`m_red`/`N`/`Kv`；用`c_gamaalpha`非行星轮单齿刚度；`Ft`被`N_m=n_P`除但对所有类型统一 | 适用性/实现不完整→需用户证明/详细分析；Method B简单式本身“quite inaccurate”，不能把单个有限Kv当行星验收；不把可选Method A未提供判公式错 |
| 6.5.8.4 b)：转动齿圈多数详细分析；仅太阳轮/齿圈约化质量远大特殊情形可按式(26)（PDF44/印36） | 无太阳轮/齿圈约化质量比较字段；`GearPairType==4`在WPF/Agent不可达但原始数组可传 | `GearPairType==4`落else `m1*m2/(m1+m2)`，无式(26)/无告知 | 不可覆盖；需用户详细分析；当前不是已支持情形 |
| 6.3：多啮合/行星多个固有频率、超临界高阶共振、横向振动耦合可提高`Kv`（PDF34/印26） | 无轴系/多级/行星固有频率字段 | 单一齿轮对两质量模型，无系统/横向耦合 | 不可覆盖；需用户系统分析/其他方法；不判现有公式错 |
| 6.4.1 Method A、6.6 Method C（可选方法未提供） | 无测量/系统分析/方法C实现；字段不提供测量 | 未实现Method A/C | 可选方法未提供；不自动判公式错误；Method C在<3 m/s时按原文“sufficiently accurate”但不是必须实现 |
| 6.2.6/6.3 `Kv<1→1` shall（PDF34/印26） | `K_v`已有 | `:141-144`下限1，保留NaN | **已满足** |

### 4.2 简化 `f_sh`

| 标准前提/条款（页） | 现有字段是否可判断 | 当前实现 | 分类 |
|---|---|---|---|
| 7.5.3.5.2：“many common designs”；弯曲分量按齿宽中点轴挠度斜率×齿宽，`Fm`在齿宽中点；扭转分量按`d1`实心圆柱均布载荷；含经验常数（PDF65/印57） | 布置/尺寸/载荷部分已有；载荷是否沿齿宽均布/是否齿宽中点载荷不能由字段证明 | 式(59)/(60)代数实现（(60)因子2差异见前）；`F_m`取`F_t*K_A*K_gama*K_v`（`:152`） | 已采用近似假设；真实载荷/布置符合性需用户证明 |
| 7.5.3.5.2：“valid when elastic modulus and Poisson's ratio of the material are those of steel”；7.5.1 h)“The shaft material is steel”（PDF65/印57、PDF58/印50；7.5.1 a不计大轮/大轮轴变形） | **不可仅靠现有字段判断**：无轴材料字段；两轮 `Ex/Prxy` 是齿轮体材料（`InvoluteSingleGearProperties.cpp:11-12`、`CTANInvGearPair.cs:2049-2050`），不是轴材料证明；大轮GG不等于轴非钢，小轮/轴若为非钢也不满足 | `Calf_sh`不读取`Ex/Prxy`/`MaterialType`；无钢轴判定 | **需用户证明**；不能把GG齿轮自动推成非钢轴，也不能用0.74/0.59材料修正宣称非钢fsh符合；钢轴/钢小轮柱体条件未覆盖时不可自动接受 |
| 7.5.1 g)小轮轴等直径`d_sh`、实心或空心`d_i/d_sh<0.5`或可满意近似；7.5.3.5.2空心轴孔径≤0.5`d_sh`（PDF58/印50、PDF65/印57） | `d_sh`已有（界面“太阳轮轴直径”，实际注释为弯曲变形当量直径`TANInvoluteGear.cpp:104`）；**内孔直径无字段**；`D_i`是轮幅外圆/轮缘内腔（`TANInvoluteGear.h:182`）不是轴孔（见第1/5节） | `Calf_sh`只用`d_sh`算`(d1/dsh)^4`和强化比；不检查/提示实心/空心孔径；不消费`D_i` | `d_sh`字段可提供等效直径声明；等直径/近似与空心孔径**需用户证明**；`D_i`不可替代内孔 |
| 7.5.1 f)布置符合图13；`0≤s/l≤0.3`限制在“suitable helix correction”时不适用；`K'`计入小轮体强化；图13 a)–e)各`K'`带`(with s/l<0,3)`（PDF58/印50、PDF68/印60） | `AssembleType`(1–5)、`IsShaftStiffening`(0/1)、`d1`、`d_sh`、`offset`、`span`已有；可算`d1/dsh`、`s/l`（若`span>0`、`offset`非负）；但C类`s`基准与标签不符；合适螺旋线修正是否“suitable”无独立字段证明；无`offset≥0`/非负校验 | `AssembleType` 1–5→`k_p`与图13表值一致；`effectiveStiffening=用户标志&&d1/dsh≥1.15`（`:318-319`）；`TempValue`直接用有符号`offset`与`span`；**无`s/l<0.3`检查/无默认提示/无螺旋线修正例外关联/无负`s`校验** | 图13五类`K'`数值映射与直径比规则**已满足**；`s/l<0.3`、`s≥0`、C类`s`定义、合适螺旋线修正例外、用户声明前提→**需用户证明/披露**；不新增算法；默认`IsShaftStiffening=0`，用户须按脚注a声明 |
| 图13脚注a连接例外（键/平键/滑配、普通热套“scarcely any or no stiffening”；`d1/dsh≥1.15`假定强化，`<1.15`不假定）（PDF68/印60） | 现有唯一通用字段“是否为刚性轴”0/1可表达用户声明；无专门连接类型字段；当前工作树Tooltip`:696`已说明键/滑配/热套按否、是仅在`d1/dsh≥1.15`可用；但无自动判定 | 当前工作树`effectiveStiffening`消费用户0/1并受`d1/dsh≥1.15`限制（旧HEAD 77a7057强制按直径覆盖用户0，已修） | 连接身份**需用户声明证明**；当前通用标志可表达非强化选择但不能证明实际连接类型；不可从变量名/齿坯类型推定 |
| 7.5.1 a)-e)：不计大轮/大轮轴变形、箱体/轴承变形、轴承游隙；载荷分布假设对高`K_Hβ`变差；轴承不吸收弯矩（PDF57-58/印49-50） | 无大轮轴/箱体/轴承游隙/轴承弯矩字段；`K_Hβ`可算但模型假设不能由字段证明 | 只按式(59)/(60)计算小轮/小轮轴`f_sh`，无这些修正/提示；需要时按原文另行评估并加到`f_ma` | 模型采用假设（大轮/箱体/轴承变形不计）；实际工况需用户证明/另行分析；不可自动覆盖 |
| 7.5.1 i)附加外载荷（轴联轴器等）对弯曲挠度影响可忽略；PDF66/印58其他布置/`s/l`超出图13/**附加轴载荷（皮带轮、链轮）**时“comprehensive analysis is recommended”（PDF58/印50、PDF66/印58） | **无附加轴载荷字段**，也无其他布置选择（仅5种）；`s/l`可由现有字段算但未检查 | `Calf_sh`无附加载荷/其他布置处理；不提示；`AssembleType`仅A–E五类 | 需用户证明/另做综合分析；不可覆盖；不是“缺少附加强制模型=公式错” |
| 7.5.3.5.1 Annex A附加方法（接触印痕法，需装配后实测、部分载荷≥100 N/mm、器材等）（PDF65/印57、PDF101-103/印93-95） | 无接触印痕测量/部分载荷字段 | 未实现Annex A | 可选/附加方法未提供，不自动判错；当需要additional methods时“Annex A shall apply”需另行实施/用户数据；本轮不新增Annex A算法 |
| 7.5.3.5.3/.4：鼓形高度/齿端修薄超过附录B时用折减齿宽`b`代替公式中齿宽（PDF66/印58） | 有`HelixModificationType`/`C_a/C_f`等但无鼓形高度/齿端修薄量的完整判据；不能自动判断是否超附录B | `Calf_sh`使用公共`b=min(b_Design)`（几何`CalGearPairGeometryZJ:214-225`），未做折减宽度 | 未实现/需用户证明；列为剩余限制，不新增算法 |
| 图13 NOTE 2：人字齿中间间隙处直径；NOTE 1虚线为变形较小螺旋线（PDF68/印60） | `d_sh`单一等效直径字段；无“中间间隙直径”专用确认 | 直接用`d_sh`；无Note2提示 | 需用户按图13说明提供/确认；未覆盖 |
| 式(59)直齿/单斜齿（PDF65/印57） | `d1,b,F_m,d_sh,offset,span,AssembleType,IsShaftStiffening`已有 | `<500`主式与式(59)一致；条件例C1/C2旧报告已复算（C1=15.586462166994126 µm，C2=21.755537663548857 µm，本报告不重算） | 在已满足条件例/公式层面满足；适用条件见上各行的需用户证明项 |
| 式(60)人字齿（PDF65/印57） | `GearPairType==1001`才走该分支；WPF/Agent硬编码1不可达，原始数组可达；无总齿宽/单螺旋线宽专门字段 | `:380-386` `TempB=b/2`、缺失前端因子2；`B*`当nP=1为1.5，多路径公式形式对应但`k=100/n_P` | **存在代码与式(60)差异（因子2/宽口径）**；需主审确认更正，不能以旧报告“均一致”结案 |

## 5. 特别问题逐项澄清

### 5.1 `s` 含符号还是绝对偏置

- 标准图13用尺寸线给 `s`（正的长度），7.5.1 f)写 `0 ≤ s/l ≤ 0,3`；**标准没有把负 `s` 作为偏置符号使用**。小轮在跨距中点哪一侧、靠/离转矩端，由布置 a)–e) 与 `T*` 所在端（输入或输出转矩端，不随旋向改变）决定，`K'` 本身带正负号（a +, b −, d/e −, c +）。
- 代码 `PinionMeanPointToSpanMeanPointDistance` 直接作为 `offset` 带入 `k_p*offset*span/d1²*(d1/dsh)^4`（`InvoluteLoadFactors.cpp:368`），未取绝对值；如果用户输入负 `s`，该项符号反转，不再对应图13的正距离含义；当前无校验/提示。输入标签是“距离”，用户应输入非负距离；本轮不要求新增鲁棒性校验，但说明不得把负值解释为“绝对偏置”。
- 对 a/b/d/e，`s` 基准是“小轮齿宽中点到轴承跨距中点”；对 c) 悬臂，`s` 基准是“相邻轴承中心到小轮齿宽中点”。当前界面统一标签`:181`按跨距中点描述，对 C 类不准确，必须在说明中区分（或至少在Tooltip/文档说明实际 Figure 13 c 的 `s` 定义）。

### 5.2 “钢 E/ν”指轴还是齿轮

- 7.5.3.5.2 的原文是“The formula is valid when the elastic modulus and Poisson's ratio of the material are those of steel.”；而7.5.1 General h)明确“**The shaft material is steel.**”，7.5.1 a)又明确“大轮和大轮轴变形不计入基本计算”。因此该钢前提首先/明确约束**小轮轴材料**（被弯曲/扭转的轴），扭转分量按直径 `d1` 实心圆柱建模时也涉及小轮体；但**不约束大轮体材料**。
- 现有输入只有两轮各自的 `Ex/Prxy`（`InvoluteSingleGearProperties.cpp:11-12`、界面`CTANInvGearPair.cs:2049-2050`），没有轴材料/轴 E/ν 字段；`Calf_sh` 完全不读取 `Ex/Prxy` 或 `MaterialType`。
- 因此：**大轮（gear）是GG灰铸铁，不能自动推成小轮轴是非钢**（大轮不参与该轴挠度假设，且其材料字段不是轴材料）；但若**小轮体或小轮轴**实际是非钢（或用户E/ν非钢），则式(59)/(60)的钢 E/ν 前提未满足，而当前无轴材料字段可验证，只能由用户证明/声明。HEAD `aeadddc` 的0.74/0.59修正只作用于 `c_p`，不改变这个判断。

### 5.3 `D_i` 与轴孔 `d_sh`/`d_i`

- `D_i`（`TANInvoluteGear.h:182`）：注释“轮缘内腔直径或内齿轮轮辐外圈，机械设计手册6版3卷15-147”；界面名“轮幅外圆直径”（`CTANInvGearPair.cs:109`）；由 `InvoluteSingleGearGeometry.cpp:101,241` 从单轮几何槽 `[13]` 读入，WPF `CTANInvGearPair.cs:2011` 写槽 `[13]`。它用于 `CalEquivalentMass()`（`InvoluteSingleGearProperties.cpp:88-93`）的 `DidmRatio=D_i/dm`、`J_r=π/32·Density·b_Design·(1-DidmRatio⁴)·dm⁴`、`EquivalentMass=J_r/(b_Design·rb²)`，并用于弯曲轮缘厚度 `s_R=abs((D_i-df)/2)`（`InvoluteSingleGearStrength.cpp:340`）。
- `d_sh`（`TANInvoluteGear.h:581`，`TANInvoluteGear.cpp:104`）：注释“小轮轴弯曲变形当量直径，对于圆轴，就是轴直径”；界面“太阳轮轴直径”（`CTANInvGearPair.cs:180`）；在 `Calf_sh` 用于 `d1/dsh>=1.15` 和 `(d1/d_sh)^4`（`InvoluteLoadFactors.cpp:319,368`）。
- 空心轴条件 7.5.1 g) `d_i/d_sh < 0,5` / 7.5.3.5.2 “bore diameter does not exceed 0,5 d_sh”中的 `d_i` 是**轴内孔直径**，当前没有输入字段；`D_i`是轮体/轮缘几何，不是轴孔，不能混用。若要用现有字段判断，答案是不可判断（需用户证明或另增输入，本轮不建议新增功能/字段）。
- 另外 `TANInvoluteGear.cpp:106` 的注释把 `BearingSpanLength` 也误写成“小轮齿宽中点至轴承跨距中点距离”（与 `:105` `offset` 注释重复）；界面`:182` 正确标为“轴承跨距”，代码变量名/消费是正确的 `span`。这是注释笔误，不影响公式但应在合同/说明核对时注意。

### 5.4 GearPairType 与 `n_P`（汇总见3.5）

- `GearPairType` 只在 `m_red` 和 `Calf_sh` 的 `B*` 中被消费；几何内/外啮合由齿数符号 `IOMeshIndex` 决定。WPF/Agent实际硬编码1；界面下拉2/3/4/1001不会传入。原始RvCalc数组/`CalCrankShaftSystem2`可传任意值，但注册表语义枚举只有1/0。
- `n_P` 同时是：所有类型的 `Ft`除数（`N_m=n_P`）、类型2式(23)质量式分母 `p`、所有类型 `Calf_sh` 的 `k=100/n_P`→`B*`功率分流参数（默认3会把普通外啮合算成 `Ft/3`、`B*=5`）。标准6.5.8.4要求 `Ft=太阳轮总圆周载荷/p`，且要求行星轮单齿接触刚度/两个约化质量/取大Kv；当前实现只在片面上与式(23)、(24)/(25)形式对应，不能称6.5.8.4已实现/验收。
- 如果设计是“一般外啮合单啮合”，用户必须使 `n_P=1` 才能得到 `B*=1` 与 `Ft` 不除3；但界面默认3且默认 `GearPairType=1`，这是需要更正/说明的公开契约问题（不是要求新增算法）。

## 6. 旧报告（`dsh_part1_methodb_dec15/report.md`）需更正点

1. **6.4.2判据文字漏sqrt与残留旧数值**：旧报告正文第10、146、199行公式仍写成 `(v z1/100) u²/(1+u²)`（缺平方根）；第199行仍写例1 `0.4409 m/s`、合成1450 r/min `1.0933 m/s`。正确应为 `(v z1/100)*sqrt(u²/(1+u²))`；主审已在脚本次更正并重跑脚本，正确值例1=`0.44686804693762333 m/s`、合成=`1.1524122388323477 m/s`，均<3。旧报告第199行及任何引用必须改用主审后值，不得再引用初版0.440903/1.093274。
2. **6.5.8.4“单齿接触刚度”主体写错**：旧报告第92行写“用太阳轮*单齿*接触刚度”；原页PDF43/印35明确是“**the single tooth contact stiffness of a planet** is to be used and the tooth number of the sun for `z1`”。应更正为行星轮单齿接触刚度、`z1`取太阳轮齿数，并保留两约化质量、取`Kv,1/2`较大、`Ft=太阳轮总圆周载荷/p`的完整要求。
3. **“式(59)/(60)主项与源码一致”需收窄**：旧报告第13、165行称式(59)/(60)与源码一致；实际式(59)（`GearPairType<500`）主式一致，但式(60)（`>=500`/1001人字齿）原页有明确前端因子 `2`、使用 `b_B`（一根螺旋线齿宽），源码`:380-386`用`TempB=b/2`且无因子2。应更正为“式(59)一致；式(60)分支存在因子2/齿宽口径差异，需主审确认”，不能把旧结论当已验收。
4. **旧报告未反映当前工作树的刚性轴声明修复/行号变化**：旧报告基线HEAD `77a7057`的 `Calf_sh`第310-317行是`if d1/dsh<1.15 置0 else 置1`强制覆盖用户`IsShaftStiffening`；旧报告第165行只写“图13脚注a强化/直径比声明”，未指出当时用户0被覆盖。当前工作树已改为`:318-319 effectiveStiffening = IsShaftStiffening != 0 && d1/d_sh >= 1.15`，且界面刚性轴Tooltip`:695-696`已加；引用行号和行为应以当前工作树为准。旧报告实际代码行号（如`CTANInvGearPair.cs:661-698/1095-1101/2114-2144`、`mGeometryNotice`等）因后续工作树修改已偏移；当前对应为`:694-699`、`:1094-1099`、`:2197/2221-2252/2253-2312`等。
5. **钢E/ν前提应明确到轴，且不得由GG齿轮直接推成非钢轴**：旧报告第11/251行笼统说“材料弹性模量与泊松比为钢/若使用铸铁等非钢E/ν材料不检查”，需补充7.5.1 h)“The shaft material is steel”和7.5.1 a)不计大轮/大轮轴变形：前提约束轴/小轮体，非大轮材料；现有`Ex/Prxy`是两轮体材料不是轴材料；`GG`大轮不自动等于非钢轴，非钢轴需用户证明；无轴材料字段。
6. **`D_i`与`d_i`澄清需保持并加强**：旧报告第172行已说`D_i`是轮幅外圆/内腔、不是7.5.3.5.2轴内孔，此项正确；本次补充具体代码证据（header:182、UI:109、geometry:101/241、CalEquivalentMass:88-93、s_R:340）并明确空心轴孔径条件当前无输入字段、不能由`D_i`替代。
7. **图13 `s/l`与`s`定义/布置意义补充**：旧报告第11/165/249行只列“各K′带s/l<0.3”和C1/C2；需补充：`s`是非负距离、方向由a)–e)/T*决定；a/b/d/e `s`到跨距中点，c悬臂`s`到相邻轴承中心（当前界面统一标签对C类不准确）；7.5.1 f)有“合适螺旋线修正时不适用0≤s/l≤0.3”的例外；代码未校验`s≥0`或`s/l`；图13 d/e为同轴双齿轮同侧/异侧转矩路径；图13 NOTE 2人字齿中间间隙直径。
8. **GearPairType/n_P公开入口契约补充**：旧报告第92行仅提`InvoluteLoadFactors.cpp:15-32`分支；需补充WPF `:2036`/Agent`:126`硬编码`GearPairType=1`、界面下拉未传入；`GearPairType==4`落普通两质量无式(26)；`n_P`同时是`N_m`的Ft除数、type2式(23)分母、`Calf_sh` `k=100/n_P`→`B*`；默认n_P=3与普通外啮合/例1 n_P=1的差异。
9. **最小建议范围收窄且不得恢复几何banner**：旧报告第208-209行提出“WPF结果提示/RvCalc警告/Agent输出增加共用适用范围提示（或内部状态位+UI文本）”等；按本轮要求“不新增状态算法/功能”，不能把其当作本轮应实施功能；且界面几何banner (`mGeometryNotice`)是用户此前要求去掉（提交9fc8d70），旧报告不应暗示或建议恢复挂载。仅保留现有说明/Tooltip/文档可准确表达的最小文字范围（见第7节）。
10. **基线更新**：旧报告基线HEAD `77a7057`；当前HEAD `aeadddc`已加0.74/0.59材料齿刚度修正（`TANInvoluteGear.cpp:137-164`），旧报告结论需注明该修正不改变fsh钢轴/孔径/附加载荷/`s/l`等剩余限制，也不能把非钢最终强度验收视为关闭（材料文档第28-30、45行）。

## 7. 不新增算法/功能前提下的最小说明范围（仅建议，未改产品）

本轮不改产品；以下只界定**现有说明文字**在准确表达方面能承担的最小范围。明确：**不恢复/不挂载 `mGeometryNotice` 几何banner**（用户已要求去掉）；不新增状态算法/输出字段/输入字段/新场景/新求解器；不把Method A/Annex A（可选/附加方法）缺失判为公式错。

1. **现有“安装类型”下拉/A–E（`CTANInvGearPair.cs:694`）的静态说明**可准确表达：A–E对应ISO 6336-1:2019图13 a)–e)；A/B/D/E的`s`是“小轮齿宽中点至轴承跨距中点距离”、`l`是轴承跨距；C（悬臂）的`s`是“相邻轴承中心至小轮齿宽中点距离”、`l`是轴承跨距；各布置K′值仅在`s/l<0.3`（图13）下给定；`T*`表示输入或输出转矩端（不依赖旋向）；7.5.1 f)在合适螺旋线修正时`s/l≤0.3`限制不适用；7.5.1 i)/PDF66对附加轴载荷或其他布置推荐综合分析。说明应使用户输入非负`s`（不应把负值当符号偏置）。
2. **现有“是否为刚性轴”Tooltip（`:695-696`，已按图13脚注a加了连接例外/直径比）**可在现有文字上最小补充图13脚注a/7.5.3.5.2前提：`d1/dsh≥1.15`假定强化、`<1.15`不假定；键/滑配/普通热套等按“否”；同时说明简化`f_sh`公式的钢材轴材料前提、轴为实心或空心孔径≤0.5`d_sh`、其他布置/附加轴载荷需综合分析；Annex A附加方法未实现。该说明只能是“用户须确认前提”的静态提示，不能声称程序已自动验证这些条件（现有字段也不足以验证轴材料/孔径/附加载荷）。
3. **“太阳轮齿宽中点至轴承跨距中点距离”标签/Tooltip（`:181`）**：最小增加“C（悬臂）布置时本字段应填相邻轴承中心到小轮齿宽中点的悬臂距离s；其余布置为到跨距中点的偏置距离；s为非负距离”和“程序未校验s/l<0.3”；不改变字段数量/名称也可在Tooltip中说明。**“太阳轮轴直径”**说明其为“轴弯曲变形当量直径d_sh、等直径近似轴”，并注明“轴内孔直径不是轮幅外圆直径D_i；空心轴孔径≤0.5d_sh需用户确认；当前无轴孔输入字段”。
4. **“弹性模量/泊松比”等材料说明（`:144-152`）**：可最小注明现有E/ν是两轮齿轮体材料输入，不是小轮轴材料字段；f_sh简化公式的钢E/ν前提（7.5.1 h 轴材料为钢、7.5.3.5.2 formula material）需用户确认；大轮为GG不自动代表轴非钢；0.74/0.59仅用于c_p材料组合（`TANInvoluteGear.cpp:137-164`），不证明非钢f_sh/完整强度符合。
5. **Method B/f_sh适用性范围的静态说明**（只能表达限制，不产生状态判断）：可说明现有程序仅实现Method B式(15)-(22)与式(59)/(60)近似（含上述(60)差异待更正）；不提供Method A/Method C/Annex A；有限数值≠适用性通过。具体应在用户/文档可核对的条件：低载荷`lineLoad<100`模型不成立、`<50`风险；`(v z1/100)·sqrt(u²/(1+u²))<3 m/s`时Method B not recommended/Method C足够准确；主共振/过渡区Method A recommended、`N=1且Kv>2`应作Method A分析（should）、主共振NOTE±40%、6.5.2 b)应一般避免；超临界横向振动/可达+100%；6.5.8.4行星“generally quite inaccurate”、仅首估宜验证及两质量/单齿刚度/取大Kv前提；`s/l`、钢轴、空心孔径、附加轴载荷、其他布置；Annex A附加方法未提供。若后续需要动态状态/警告，是另立范围的功能开发，不是本轮最小说明。
6. **界面“齿轮副类型”下拉（`:631-632`）与真实传值不一致**：WPF/Agent当前硬编码`GearPairType=1`（`:2036`、`:1982`、`AgentCalcTools.cs:126`）；在未修产品前，现有说明不能声称选择2/3/4/1001会参与计算，也不能用这些分支做工程结论；若要最小文字，应明确“当前界面/Agent计算实际按一般外啮合（类型1）处理；行星/内齿/人字齿分支未通过该入口生效，需主审另行确定合同”，不得新增功能伪装支持。
7. **不追加的项**：不建议恢复几何banner；不建议把旧报告§6.2的“新增共用状态算法/WPF结果提示栏/RvCalc警告/Agent告警”立项为本轮改动；不建议新增轴材料/轴内孔/附加轴载荷/连接类型字段或Method A/C/Annex A求解器；不建议改NC-05/NC-08/NC-14/YDT/材料寿命结论。

## 8. 新材料修正（HEAD `aeadddc`）不影响的剩余限制

- `TANInvoluteGear.cpp:137-164` 仅新增 `materialRatio`：`GG(7)/GG(7)=0.59`、`GG(7)/明确钢类(1,2,8–14)=0.74`、其他保持1；在 `c_p` 后、低载式(92)前乘一次；`c_thp`保持钢基准；`c_gamaalpha/c_gama_beta`（`:171-179`）及 `CalDynamicFactorKV`（`:180`）会随 `c_p` 传播；但 `Calf_sh` 不使用 `c_p`/`Ex/Prxy`/`MaterialType`，其钢材轴前提、空心轴孔径≤0.5`d_sh`、`s/l<0.3`、附加轴载荷、其他布置、Annex A、图13连接例外等限制**完全不变**。不能由0.74/0.59推出“非钢fsh符合”。
- `GTS/GGG(3–6)`及其他未覆盖组合 `materialRatio=1`，仍非已支持；通用式(91)按输入E换算未实施；轮缘/腹板CR模型、材料强度依据、其他组合、非钢最终许用/安全全域仍未关闭（材料文档:18,20,28-30,45）。
- 既有文档已明确的剩余限制继续保留：NC-05配对/式58、NC-08内齿刚度、NC-14暂缓、NC-07/NC-10可选方法、柔性轮体/薄轮缘、YDT/材料寿命等不由本报告关闭；本轮不重新调查/修改这些项。
- 旧报告及本报告都不得用“有限应力/Kv/fsh数值”或“例1参考保持通过”宣称主共振、行星6.5.8.4、非钢fsh或完整强度适用性通过。

## 9. 检查、文件与退出码

- 新增/修改（相对仓库根）：仅 `tests/ISO6336ExistingCodeAudit/dsh_applicability_next_dec15/report.md`（本报告）。
- 只读检查：
  1. 读取 `tests/ISO6336ExistingCodeAudit/dsh_part1_methodb_dec15/report.md`、`docs/verification/ISO6336-material-stiffness-fixed-ratios-2026-12-15.md`、既有验收矩阵/Q05/输入布局/刚性轴/螺旋线报告；`git rev-parse HEAD`、`git log/show`、`git status --short` 只读核对基线与未提交改动；计算PDF SHA256。
  2. 用 Python pdfplumber 提取 `C:/Users/Administrator/Desktop/机械设计ISO/ISO6336-1-2019.pdf` PDF34–39、42–45、57–58（补核7.5.1）、65–66、68页面全文并核对页脚；渲染并目视核对PDF68图13（含a–e及脚注a/注1/2）、PDF65式(59)/(60)、PDF43 6.5.8.4、PDF58 7.5.1 a)–i)。提取命令最终退出码0；初次提取因Windows GBK stdout编码报错退出1，改为UTF-8 stdout后成功（非标准内容/读取错误）。
  3. 只读检索/阅读 `RVReducerBasic/InvoluteLoadFactors.cpp`、`TANInvoluteGear.cpp/.h`、`InvoluteSingleGearProperties.cpp`、`InvoluteSingleGearGeometry.cpp`、`InvoluteSingleGearStrength.cpp`、`InvoluteGearPairGeometry*.cpp`、`InterfaceForCSharp.cpp/.h`、`InvoluteGeometryRecommendation.cpp`；`RVReducerDesignApp/CTANInvGearPair.cs`、`Services/Agent/AgentCalcTools.cs`、`AgentRvCalcTool.cs`；`RvCalc/InvGearInput.cs`、`interface-registry.json`、`templates/invGearStress2.json`、`RvCalcRunner.cs`、`GearStrengthResultStatus.cs`；`tests/ISO6336Regression/example1.json`；相关verification文档。只读核对命令退出码0。
  4. 未执行产品构建、DLL调用/安装、WPF运行、回归脚本或新数值复算（按要求承接1296例/18项旧代数，不重做；旧条件数值只引用旧报告主审修正后的值）。未修改产品/构建/部署/Git提交；未改动其它目录。报告写入后仅保留本报告文件，临时渲染图片已清理。
