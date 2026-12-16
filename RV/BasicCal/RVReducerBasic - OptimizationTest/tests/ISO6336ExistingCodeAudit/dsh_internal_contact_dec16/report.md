# 内齿接触因子 ZB/ZD 现有代码审查与独立几何复算（dsh_internal_contact_dec16）

本目录只做**现有代码审查、标准原页核对和纯算术几何复算**：

- 标准：`C:/Users/Administrator/Desktop/机械设计ISO/ISO6336-2-2019.pdf`，本轮目视核对主审渲染的 PDF22–24/印刷14–16 页（6.3、图3、式17/18及分支）和 PDF16/印刷8 页（5.1、式3–5）。PDF28/印刷20 页 8.3.1 仅在核对“根切缩短啮合线”适用性时作为引用条件，未新增渲染。
- 源代码/记录：`InvoluteContactFactors.cpp`、`InvoluteGearPairGeometryZJ.cpp`、`InvoluteGearPairGeometry.cpp`、`InvoluteSingleGearGeometry.cpp`、`TANInvoluteGear.cpp`、`InterfaceForCSharp.cpp`、`TANInvoluteGear.h`，以及 `docs/verification/ISO6336-current-acceptance-matrix-2026-12-14.md`、`ISO6336-contact-factor-change-record.md`、`ISO6336-zbzd-followup-2026-12-16.md`、`ISO6336-existing-code-recheck.md`。
- 本轮**未修改任何产品源码、未新增算法、未构建、未部署、未加载或调用任何 DLL、未执行 git commit/push**。下文的“产品实际输出”均引用仓库既有只读观测证据 `D:/Workspace/iso6336_review/geometry_paths_dec13/geometry-final.json`，不是本轮重新运行 DLL 得到；独立参考值由 `reference.py` 仅用 Python 标准库计算。

## 0. 结论摘要

1. **内齿 ZD=1 是标准明文规定**：PDF23/印刷15 写“For internal gears, Z_D shall be taken as equal to 1,0.”，产品在 `mGear.IOMeshIndex <= 0` 分支令 `Z_D = 1`，这一点与标准明文一致，不能算错误。
2. **内齿 ZB 没有“ZB=1”明文**。同一页只规定 ZD=1，并未写 ZB=1；§5.3（PDF16/印刷8 式3–5）定义 ZB 为小轮接触因子，§6.3 与图3b给出内啮合 C/B 点及曲率半径几何，式(17)给出 M1 的曲率比。图3标题末尾又有“(only for external spur gears)”限制性括注，且标准没有单独写出内啮合 ZB 的完整条款，存在解释/符号落地待核。因此产品内齿分支 `Z_B = Z_D = 1` 的 **ZB=1 属于缺项/待依据**，不能由“只明确 ZD=1”推出 ZB 恒 1。
3. **条件数值偏差已量化**：对标准中心距、无根切缩短、节点在路径内、1<εα≤2 的名义直齿内啮合 20/−80（mn=4、αn=20°），从原始名义几何独立构造 B 点和曲率得到 M1=1.139550914764>1。若按图3b/式(17)的有符号曲率比理解（z2<0 与负号内齿曲率一致），直齿分支 a) 应给 ZB=M1=1.139550914764；产品常数 1 使小轮 σH 比该条件参考低约 **12.246%**（产品/条件参考=0.877539），而 ZD=1 仍与明文一致。另用不恰当的无符号 |z2| 机械代入式(17)会得到 1.475145790925，说明内齿符号不能混用。
4. **调用可达但不能把 NaN 满链当通过**：真实公开入口 `CalInvGearStress2` 会经 ZJ 几何进入 `CalSurfaceDurability -> CalZBAndZD`，内齿走 `else` 分支固定 1。既有 20/−80 诊断中 `d_Na1=88`、`d_Na2=312` 为有限名义值，但 `d_Nf1=+181.579`、`d_Nf2=−302.889`、`d_Ff2=NaN`、几何状态 `[0,12]`，完整 284 输出含 14 个非有限槽位且内轮 `YS/σF0/σF=NaN`。这些上游限制仍在，不能以有限/NaN 相等或有限小轮应力宣称内齿整链验收。
5. 本轮只提交依据、独立参考与调用/符号报告，**未修复、未新增内齿专用 ZB 算法**；斜齿内齿 ZB 与通用式(19)–(23)的衔接直接标**待核**，不扩展。

## 1. 标准原页依据与判定

### 1.1 原页可见事实

| 原页 | 关键原文/公式 | 与本问题关系 |
|---|---|---|
| PDF16/印刷8，5.3 式(3)–(5) | σH0=ZH·ZE·Zε·Zβ·√(Ft/(d1·b)·(u+1)/u)；σH1=ZB·σH0·√(KA·Kγ·Kv·KHβ·KHα)；σH2=ZD·σH0·√(...) | ZB 乘小轮接触应力，ZD 乘大轮接触应力；定义 ZB 为小轮接触因子、ZD 为大轮接触因子（见6.3/6.4）。 |
| PDF22/印刷14，6.3 标题和首段 | “Contact factors, ZB and ZD, for εα ≤ 2”；直齿 ZB/ZD 把节圆处接触应力变换到小轮单对齿内点 B 或大轮单对齿内点 D；参见图3和5.1。 | 6.3 的对象包含内啮合图3b；没有“ZB恒1”的表述。 |
| PDF23/印刷15，图3及下方文字 | 图3有 a) External gearing 和 b) Internal gearing；标题末尾“(only for external spur gears)”；正文“In general, Z_D should only be determined for gears when u < 1,5…”；“For internal gears, Z_D shall be taken as equal to 1,0.”；随后“The determination by calculation is as follows:”式(17) M1=√(ρC1ρC2/(ρB1ρB2))=tanαwt/√([√(dNa1²/db1²−1)−2π/z1]·[√(dNa2²/db2²−1)−(εα−1)2π/z2])。 | 明确内齿 ZD=1；未写 ZB=1；内啮合子图给出 C/B 点、pbt 和 ρC1/ρC2/ρB1/ρB2 类曲率半径。图题括注造成“式17/18是否仅外齿”的解释空间，需主审定调。 |
| PDF24/印刷16，式(18)及分支 | M2 同式(18)；式17/18 在“undercut shortens the path of contact”时不适用，εα 见8.3.1；a) 直齿 εα>1：M1≤1 则 ZB=1，M1>1 则 ZB=M1；M2≤1 则 ZD=1，M2>1 则 ZD=M2；b)、c) 斜齿分支；d) 斜齿 εα≤1且εγ>1不在本文件覆盖；末段说明节圆在路径内时适用 a)b)c)，节圆在路径外时按相邻齿顶圆接触处理。 | 分支 a) 本身未写“仅外齿”；但图3题注和内齿 ZD 明文要求必须一起读。内齿固定 ZB=1 不来自任何明文。 |

### 1.2 式(17)曲率比与内啮合有符号几何

对外啮合，节圆两侧基圆切点位于 C 两侧，ρ1+ρ2=常数；式(17)根号内两项分别化为 ρB1/rb1 与 ρB2/rb2，分子 tanαwt=ρC1/rb1=ρC2/rb2，因此 M1=√(ρC1ρC2/(ρB1ρB2)) 正好是相对曲率比的平方根。

内啮合的符号差别必须单独推：

1. 内啮合小轮（外齿）和外小轮+内齿圈中，两轮基圆切点位于节圆 C 的**同一侧**，沿作用线用从 C 指向小轮齿顶的坐标 s：
   - 小轮滚动半径 ρ1(s)=ρC1+s；
   - 内齿圈滚动半径 ρ2(s)=ρC2+s；
   - 恒有 ρ2(s)−ρ1(s)=ρC2−ρC1=a_w·sinαwt（常数），而不是外啮合的 ρ1+ρ2=常数。
2. 内部齿圈齿廓是凹面，若按“外凸为正、内凹为负”的有符号曲率约定：
   - 小轮 ρ1_signed=+ρ1；内齿圈 ρ2_signed=−ρ2；
   - Hertz 相对曲率 1/ρred=1/ρ1_signed+1/ρ2_signed=1/ρ1−1/ρ2（差而不是和）。
3. 因为 ρ2−ρ1 为常数，相对曲率比的平方根在消去常数后仍可写成
   M1=√[(1/ρred,B)/(1/ρred,C)]=√(ρC1ρC2/(ρB1ρB2))。
   但这不是把外齿公式“原样套上”就行：必须同时满足
   (a) 内齿圈取有符号负曲率或用其绝对值并明确采用 1/ρ1−1/ρ2；
   (b) 式(17)代数式中的 z2 符号与曲率半径方向一致；按内齿有符号 z2<0 且 dNa2 仍为正值直径时，第二项变成 ρtip2/rb2+(εα−1)pbt/rb2=ρB2/rb2，正好等于内啮合 B 点弯曲半径比。
4. **反例警告**：若把外齿公式机械代成无符号 |z2|（即仍用 +80），式(17)第二括号变成 ρtip2/rb2−(εα−1)pbt/rb2，主案例算出 1.475145790925，而独立有符号几何是 1.139550914764；两者不是同一几何点。故不能未判符号直接机械套用外齿式(17)代码，更不能因“内齿没写ZB”就默认1。

### 1.3 分类（明确错误 / 缺项 / 待依据）

| 项目 | 判定 | 理由与边界 |
|---|---|---|
| 内齿 ZD=1 | **与明文一致，不是错误** | PDF23 明写“For internal gears, Z_D shall be taken as equal to 1,0.”，源码 `else` 令 Z_D=1。式(18)对主案例虽算出 M2=1.064636527044，但标准内齿明文要求 ZD=1，不得据式18反判产品错误。 |
| 内齿 ZB=1 | **缺项/待依据（条件数值偏差）** | 标准没有 ZB=1 明文；§5.3 要求 ZB 从小轮节圆应力变换到小轮控制点。按图3b/式(17)有符号几何，主案例 M1>1 使固定1偏低约12.246%。但图3题注括注及内齿 ZB 无独立条款使“式17是否强制用于内齿ZB”仍需主审核实标准意图；因此现在应记“缺项/待依据”，不能越过依据自动新增算法，也不能断言已获标准认可。 |
| 内齿式(17)符号落地 | **待依据/需主审确认** | 可见页未重述内齿 z2 是否显式取负；有符号 z2<0 与图3b一致，无符号 |z2| 结果明显不同。源码内齿 `d_Na2` 仍输出正直径，而 `rho_C2/T2C/T2D/T1T2` 为负，未来若补算法必须先统一符号约定。 |
| 斜齿内齿 ZB 与式(19)–(23) | **待核，未扩展** | 标准只明文内齿 ZD=1；斜齿通用式(19)–(23)与内齿衔接不明确，本轮不判断也不新增。 |

## 2. 独立几何反例与条件差异

### 2.1 主案例选择：外小轮+内齿圈直齿 20/−80

输入（标准中心距，名义满高齿，零变位，直齿）：

- z1=+20（外小轮），z2=−80（内齿圈）；mn=4 mm；αn=20°；β=0；x1=x2=0；h_a*=1，c*=0.25；设计齿宽 b=40 mm；中心距 a_w=mn(|z2|−z1)/2=120 mm。
- 无根切缩短检查：20°满高齿条不根切最小齿数 z_min=2h_a*/sin²α=17.0973，z1=20 高于限值；内齿圈齿顶圆处小轮滚动半径 ρ_C1+s_ring_tip=0.558438 mm>0，齿顶到基圆不截断；路径两端滚动半径均为正。20/−60 经同法检查在齿圈齿顶处小轮滚动半径为 −0.149849 mm<0（齿圈齿顶越过小轮基圆切点，发生基圆截短），故**不选** 20/−60，改取 20/−80 及后续齿数组合。
- 节点位置：s_ring_tip=−13.122368 mm<0<s_pinion_tip=+9.191983 mm，节点 C 在有效路径内。
- 重合度：gα=22.314350622508 mm，pbt=π·4·cos20°=11.808525736374 mm，εα=1.889681330310，满足 1<εα≤2（6.3 范围）。

几何尺寸：d1=80，d2=320，db1=75.175409662873，db2=300.701638651491，ra1=44，ra2=156（内齿圈齿顶半径=160−4=156），αt=αwt=20°。

### 2.2 沿作用线独立构造 B/D 点与曲率（主案例）

以内啮合作用线坐标 s（C 为0，指向小轮齿顶为正）：ρ1=ρC1+s，ρ2=ρC2+s。

| 量 | 独立计算值 |
|---|---:|
| ρC1 / ρC2（节圆 C） | 13.680805733027 / 54.723222932107 mm |
| ρE1（小轮齿顶 E）/ ρA2（内齿圈齿顶 A） | 22.872788319416 / 41.600854895988 mm |
| s_ring_tip / s_pinion_tip | −13.122368036119 / +9.191982586389 mm |
| gα / pbt / εα | 22.314350622508 / 11.808525736374 / 1.889681330310 mm, mm, — |
| **B 点**（小轮单对齿内点：距小轮齿顶 E 一个基节） | s_B=−2.616543149985 mm；ρB1=11.064262583042，ρB2=52.106679782122 mm |
| **D 点**（大轮单对齿内点：距齿圈齿顶 A 一个基节） | s_D=−1.313842299744 mm；ρD1=12.366963433282，ρD2=53.409380632363 mm |
| 单对齿区间 [B,D] 长度 | 1.302700850240 mm=(2−εα)·pbt |
| 有符号约定下 ρred,C / ρred,B / ρred,D | 18.241074310702 / 14.046979363896 / 16.093395622163 mm |
| 相对曲率 1/ρred,C / 1/ρred,B | 0.054821332503 / 0.071189682429 mm⁻¹ |
| 式(17) M1（有符号 z2=−80） | 1.139550914764 |
| 式(18) M2（有符号 z2=−80，仅代数记录） | 1.064636527044 |
| 式(17) 用无符号 |z2| 的错误机械套用 | 1.475145790925（仅作符号反例，不采用） |

式(17)/(18)的代数结果与直接由 ρC1ρC2/(ρB1ρB2)、ρC1ρC2/(ρD1ρD2) 及有符号相对曲率算出的 M1/M2 在 1e-12 以内一致（见 `reference.json` 自检）。由于 `d_Na1=2·ra1=88`、`d_Na2=2·ra2=312` 为名义齿顶直径且 z2 取有符号 −80，源码外部公式的代数形式若在内部执行也会给出同一 M1；但当前代码直接跳过不执行。

### 2.3 与产品常数 1 的条件差异

产品 `InvoluteContactFactors.cpp:63–68` 对内齿无条件令 Z_B=Z_D=1。对主案例：

- 直齿 εα>1 分支 a)：M1=1.139550914764>1，若式(17)按图3b内啮合有符号几何适用于内齿小轮，则条件参考值 ZB_cond=max(1,M1)=1.139550914764。
- 产品当前 ZB=1；绝对差 ZB_product−ZB_cond=−0.139550914764；相对条件参考变化 −12.2461%；按 σH1=ZB·σH0·√K 计，小轮接触应力产品值/条件参考值=1/1.139550914764=0.8775387（产品低约12.246%）。
- 产品当前 ZD=1；标准内齿明文 ZD=1，故**大轮乘子无偏差**；式(18)的 M2=1.064636527044 不拿来判错，因为内齿 ZD 已被明文固定为1。
- 上述条件差异只作用于小轮 ZB；它**不等同于完整内齿强度误差验收**：内齿上游几何/弯曲仍有 NaN、YS 提示和负 d_Nf 等限制（见第3节）。

### 2.4 齿数敏感性（不必穷举，仅验证趋势）

`reference.py` 同法计算以下满足无根切缩短、节点在路径内、1<εα≤2、B/D 曲率为正的组合：

| 组合 z1/z2 | εα | M1 | M2（式18代数） | 条件 ZB=max(1,M1) | 产品常数1相对条件ZB |
|---|---:|---:|---:|---:|---:|
| 20/−80（主案例） | 1.889681330310 | 1.139550914764 | 1.064636527044 | 1.139550914764 | −12.2461% |
| 20/−100 | 1.859867075438 | 1.133871390308 | 1.044488667008 | 1.133871390308 | −11.8066% |
| 25/−100 | 1.887273543378 | 1.093112500571 | 1.036678984704 | 1.093112500571 | −8.5181% |
| 30/−120 | 1.890262795424 | 1.067294301385 | 1.023473981439 | 1.067294301385 | −6.3051% |

全部组合均满足：节点在路径内、无根切缩短、曲率为正、1<εα≤2；M1 均>1，故产品常数1的条件偏低方向一致，但幅值随齿数和传动比变化，不能把某一组百分比外推为所有内齿。

### 2.5 参考脚本与自检

- `reference.py`：仅 `math/json/pathlib` 标准库；不使用 `ctypes`、不加载任何 DLL；由原始名义几何独立计算主/敏感性案例。
- 脚本内置 52 项自检（每案例13项，4案例）：z 符号、标准中心距下 αwt=αt、εα 范围、节点在路径内、无根切缩短、B/D 在路径内且曲率正、单对齿区间长度恒等、式17/18与半径比一致、有符号相对曲率与半径比一致、M1>1、有符号/无符号 z2 差异显著。运行结果：`cases=4 checks=52 failed=0`，退出码0，写入 `reference.json`。

## 3. 代码调用可达性、被动观测与上游符号限制

### 3.1 内齿能否到达 CalZBAndZD

真实公开强度入口可达，路径如下：

1. `RVReducerBasic/InterfaceForCSharp.cpp:152–155` `CalInvGearStress2` → `ConvertInputDataToInvObj`（`:693–735`）→ `DefineGearPairGeometryZJ`（`InvoluteGearPairGeometryZJ.cpp:73–88`）→ 单轮 `DefineSingleGearGeometryZJ`（`InvoluteSingleGearGeometry.cpp:223–260`）。
2. `DefineSingleGearGeometryZJ` 在 `:242` 设 `IOSingleGearObj.IOMeshIndex = Z / abs(Z)`。因此 z2<0 时 `mGear.IOMeshIndex = -1`，与 `GearPairType` 取值无关。
3. `CalInvGearStress2` 调用 `InterfaceCalGeometryAndStrength`（`TANInvoluteGear.cpp:271–281`）→ `CalGearPairGeometryZJ` → `CalGearPairCommonGeomtryParaZJ` → `CalContactPathLengthZJ` / `CalSurfaceCurvatureRadius`；随后 `CalBasicFactors`、`CalSurfaceDurability`。
4. `CalSurfaceDurability`（`TANInvoluteGear.cpp:186–244`）在 `:190` 调 `CalZBAndZD()`，之后 `:202–205` 以 `mPinion.sigma_H = Z_B * Sigma0PlusK`、`mGear.sigma_H = Z_D * Sigma0PlusK` 使用乘子。
5. `CalZBAndZD`（`InvoluteContactFactors.cpp:7–69`）在 `:23` 判 `if (mGear.IOMeshIndex > 0)`；内齿进入 `else`（`:63–68`），直接 `Z_B = 1; Z_D = 1;`，不计算 M1/M2，也不读取 `beta`、`Xi_alpha`、`Xi_beta`、`HelixModificationQuality/f_ZCa` 或有效齿顶 d_Na。

其他公开路径：`CalGeometry`（`InterfaceForCSharp.cpp:463–475`）只调 ZJ 几何，不调 `CalSurfaceDurability/CalZBAndZD`；但 `CalCrankShaftSystem2`（`:400`）和 `RecommondPara` 的 `InvoluteGeometryRecommendation.cpp:178,249,261` 均调用 `InterfaceCalGeometryAndStrength`，以及 WPF/Agent 的 `CalInvGearStress2`，都会到达 `CalZBAndZD`。故内齿分支在真实强度调用链上**可达且活跃**。

### 3.2 既有 probe/geometry_paths 导出是否足够被动观测

- `tests/ISO6336ExistingCodeAudit/probe.cpp` 与 `geometry_paths.cpp` 没有直接导出私有 `Z_B/Z_D` 的接口；但被动观测足够推断：
  - 公开 `CalInvGearStress2` 输出 284 项中，`out[0]=sigma_H0`，`out[1]=小轮 sigma_H`，`out[143]=大轮 sigma_H`（行宽142时），`out[62]=epsilon_alpha`，`out[29]/[31]/[32]` 与 `+142` 偏移给出两轮 `d_Na/d_Nf/d_Ff`，`out[70..84]` 给出 T2A/T1B/T1C/T2C/T2D/T1E/T1T2 及 rho_A1/rho_A2/rho_B1/rho_C1/rho_C2/rho_D2/rho_E1/rho_E2。
  - `ExistingObservedStiffness`（`probe.cpp:80–88`）导出 `K_A=out[12]`、`K_gamma=out[13]`、`K_v=out[18]`、`K_Hbeta=out[19]`、`K_Halpha=out[21]` 等既有载荷/几何观测；结合公开 sigma_H0/sigma_H 可反推：
    `ZB_obs=(sigmaH1/sigmaH0)/sqrt(KA*Kgamma*Kv*KHbeta*KHalpha)`，
    `ZD_obs=(sigmaH2/sigmaH0)/sqrt(...)`。
    该办法已在 `dsh_zbzd_dec16` 记录使用；本轮未重新调用 DLL。
  - `geometry_paths.cpp:22–29` 的 `ExistingGeometryTrace` 另导出 71 项几何/载荷/弯曲观测，便于核对 `Xi_alpha/g_alpha/sigmaH0`、两轮 zn/qs/YS 等；但 `d_Na/d_Nf/d_Ff/rho_*` 的完整观测以公开输出槽位更直接。
  - 因此，对于条件“sigma_H0、两轮 sigma_H、载荷系数均有限非零”的工况，既有导出**足以被动观测当前 ZB/ZD 乘子**（主案例既有证据两轮 sigma_H 有限且相等，来源分支静态确认两轮均1）；不必改产品接口。若需直接读取私有 Z_B/Z_D，`dsh_zbzd_dec16/suggested_zbzd_probe_export.cpp.txt` 给出测试专用建议稿，但本轮未编译未使用；`tests/ISO6336ContactFactorRegression/probe.cpp` 的 `ContactSnapshot` 虽含 Z_B/Z_D，但那是另一测试探针且其 `ContactFactors` 夹具固定外齿，不是本目录既有 geometry_paths/probe。
- **非有限输出不能算通过**：既有 20/−80 诊断公开输出有 14 个非有限槽位（见3.3），不能把 NaN 索引一致或有限小轮应力当作完整内齿强度验收。

### 3.3 几何文件符号检查与“实际 dNa 输出”

仓库中没有名为 `InvolutePairGeometry.cpp` 的文件；实际对应文件是 `RVReducerBasic/InvoluteGearPairGeometryZJ.cpp`（ZJ 强度链）和 `RVReducerBasic/InvoluteGearPairGeometry.cpp`（普通几何；`CalInvGearStress2` 走 ZJ 版，普通版用于变位优化回调/另有入口）。两者已分别检查。

1. **`InvoluteSingleGearGeometry.cpp`**：
   - `:102`（普通版）与 `:242`（ZJ版）`IOMeshIndex = Z / abs(Z)`；内齿为 −1。
   - `:271`（ZJ版）/`:117`（普通版）`db` 均为正值；未按内齿取负号。
   - ZJ 版 `CalEISingleData`：`:355` `d_a = d + 2*(x*mn + h_aP + k*mn)*IOMeshIndex + Ada`，内齿 IOMeshIndex=−1 使 `d_a` 在分度圆基础上向内减小（20/−80 名义 `d_a2=320−8=312`）；`:356` `d_Fa = d_a − 2*IOMeshIndex*h_k`，名义 h_k=0 时 `d_Fa2=d_a2=312`。
   - 根形成直径 `CalGearParad_Ff`：`:387–389` 对 `Cutter==0` 要求 `Z>0`，内齿 `Z<0` 直接返回 NaN；`:426–437` 的 `Cutter==1`（插齿）分支可对内齿给出值，但其符号/几何本次未验收、未扩展。
   - `GetInvGearGeometryStatus`（`InterfaceForCSharp.cpp:84–101`）：内齿 Cutter=0 会因 `d_Ff` 非有限置位4/8；`Cutter==0 && Z>0` 的根切标志位2对负齿数不触发。
2. **`InvoluteGearPairGeometryZJ.cpp`**：
   - `CalGearPairCommonGeomtryParaZJ` `:105` `alpha_wt=acos(abs(z1+z2)*(mn*cosαt/(2·a_w·cosβ)))`；20/−80 标准中心距得到 αwt=20°，与独立几何一致。
   - `CalContactPathLengthZJ` `:238` 的新有向区间分支只对 `mGear.IOMeshIndex > 0`（外齿）执行；内齿落到旧有符号公式 `:281–316`。
   - 内齿 `:281` `d_Nf1 = sqrt((2*a_w*sinαwt − IOMeshIndex*sqrt(d_Fa2²−d_b2²))² + d_b1²)` 在 IOMeshIndex=−1 时把齿圈齿顶滚动项变成相加 `2a sin + roll_Fa2`；`:282` `d_Nf2 = IOMeshIndex*sqrt((2a sin − sqrt(d_Fa1²−d_b1²))² + d_b2²)` 直接得到负直径。`:284–308` 再以 `d_Nf<d_Ff`/`abs(d_Nf−d_Ff)<tol` 决定是否截短有效齿根/齿顶，内齿因 d_Ff2=NaN/负 d_Nf2 无法形成几何自洽的区间边界。
   - `CalSurfaceCurvatureRadius` `:333–349`：`rho_C1/rho_E1/rho_B1` 为正，`rho_C2/rho_A2/rho_D2` 乘了 `IOMeshIndex=-1` 为负，`T1T2=rho_C1+rho_C2` 为负；这些符号与图3b内啮合有符号曲率方向相符，但绝不能当无符号外齿长度直接使用。
3. **`InvoluteGearPairGeometry.cpp`（普通版）**：
   - `:67–111` 同样是外齿才走有向区间；内齿走 `:129–162` 旧有符号直径公式，结构与 ZJ 版同类，存在相同的内齿 d_Nf 符号/截断边界问题。
   - 普通版不是当前 `CalInvGearStress2` 主链（主链 ZJ），但在优化回调中会先算普通几何再由 ZJ 重算；本轮只报告，不改普通版。

**既有只读观测证据中的实际输出**（`D:/Workspace/iso6336_review/geometry_paths_dec13/geometry-final.json`，行 `internal_-80_0_original`；输入20/−80、mn4、α20°、β0、aw120、b40、h_ax1、x0、h_k0、Cutter=0诊断；本轮未重新调用DLL）：

| 观测项 | 既有产品值 | 与独立名义几何/源码关系 |
|---|---:|---|
| `d_Na1`（out[29] 小轮） | 88.000000000000 mm | 等于名义 d_Fa1；因 `abs(d_Nf2−d_Ff2)` 含NaN为假，走 `d_Na1=d_Fa1` |
| `d_Na2`（out[171]/第二行 d_Na） | 312.000000000000 mm | 等于名义 d_Fa2；因 `abs(d_Nf1−d_Ff1)` 不满足，走 `d_Na2=d_Fa2` |
| `d_Nf1`（out[31]） | +181.579139518555 mm | 旧有符号公式给出，远大于小轮齿顶直径88，非物理有效齿根直径 |
| `d_Nf2`（out[173]） | −302.889447063100 mm | 负直径，来自 `IOMeshIndex=−1` 乘平方根；不是有效正直径 |
| `d_Ff1`（out[32]） | 75.177943857191 mm | 小轮 Cutter=0 非根切名义成形根径（略大于 db1=75.1754） |
| `d_Ff2`（out[174]） | NaN | 内齿 Cutter=0 根形成 `CalGearParad_Ff` 直接拒绝 |
| `GetInvGearGeometryStatus` | `[0, 12]` | 小轮0；内轮位4+8（d_Ff 及公差快照非有限），不是“几何验收通过” |
| `epsilon_alpha` / `g_alpha` | 1.889681330309707 / 22.314350622508005 mm | 与独立几何 1.889681330309/22.314350622508 在浮点精度内一致（因名义 d_Na 未截短） |
| `rho_C1/rho_C2`（out[80]/[81]） | 13.680805733027 / −54.723222932107 mm | 与独立有符号 C 曲率一致（内轮负号） |
| `rho_B1/rho_D2`（out[79]/[82]） | 11.064262583042 / −53.409380632363 mm | 与独立 B/D 点曲率一致；`T1T2=out[76]=−41.042417199080` 为负 |
| `sigmaH0/sigmaH1/sigmaH2` | 271.896276834010 / 466.115961728972 / 466.115961728972 MPa | 两轮有限且相等，符合当前 else 分支 ZB=ZD=1；载荷系数观测有限时可反推二者均1 |
| 公开非有限槽位 | `[9,53,54,145,146,147,151,174,175,176,181,195,196,246]` | 完整内齿强度输出并非有限有效；内轮 YS/σF0/σF 为 NaN，含齿根/弯曲适用性越界提示 |

结论：主案例的实际 `d_Na1/d_Na2` 输出碰巧是名义值 88/312，但这是旧内齿分支在 NaN 条件下未截短的结果；`d_Nf1/d_Nf2` 符号/数值和 `d_Ff2=NaN` 表明上游内齿几何边界未形成自洽有效区间。不能把公开输出中少数字段有限或两轮 sigma_H 相等当成完整内齿强度通过。

### 3.4 上游限制（报告但不扩修）

- 本轮**未修改**几何、ZR、弯曲或任何产品文件；以下仅为既有上游限制记录：
  - 内齿 `Cutter=0` 根形成 NaN、`d_Nf2<0`、`d_Nf1` 非物理偏大、几何状态 `[0,12]`；按既有 Q05/geometry_paths 记录，`Get_YF/YS` 仍走外齿滚刀表达式，内轮 `sFn` 为负巨大、`rhoF` 巨大、`qs≈−1.05<1`，`YS/σF0/σF=NaN`，内齿弯曲专用式33–61未实现。
  - 普通/ZJ 几何内齿不走新有向区间，仅外齿区间修复已验收；`InvoluteContactFactors.cpp` 内齿未使用任何曲率字段。
  - 既有 `dsh_zr_dec16` 报告已指出：式(52)内啮合 `db` 应取负而源码 `InvoluteSingleGearGeometry.cpp:117,271` 保持正、`Get_Rho:177–181` 未按 `IOMeshIndex` 变号；该 ZR 路径属范围外，本轮不重开也不修。
  - 完整内齿强度还受 `HelixModificationQuality/修形`、弯曲、材料/寿命等既有未验收项影响，不因本报告关闭。

## 4. 固定1分支的数值偏差与新增专用场景算法的区分

- **现有代码事实**：`InvoluteContactFactors.cpp:63–68` 是已存在的内齿固定 `ZB=ZD=1` 分支；不是本轮新增。它同时对直齿和斜齿内齿生效，未读取 `Xi_alpha`、`beta`、`fZCa` 等。
- **当前影响（条件数值）**：对满足6.3直齿名义条件的 20/−80 案例，小轮 ZB 常数1相对式(17)有符号曲率条件参考偏低约12.246%；ZD=1 与内齿明文一致。该偏差是“已有固定1分支的数值影响”，不是完整内齿强度误差，因为完整内齿链还存在 NaN/几何/弯曲缺项。
- **修复边界**：若主审后续确认式(17)/图3b内齿 ZB 适用并将固定1升级为内齿专用 ZB 计算，那属于**新增/改动内齿场景算法**（还需处理斜齿分支、符号约定、dNa/dNf 上游有效边界、`M1` 边界与根切缩短条件）；本轮按授权只核现有算法，不擅自修、不写产品补丁。
- **斜齿内齿**：标准仅明文内齿 ZD=1，通用斜齿式(19)–(23)与内齿 ZB 的衔接不明确，直接标**待核**；不把外齿斜齿 εβ 分支扩展到内齿。

## 5. 检查记录、未执行项与修改文件

### 5.1 运行检查

- `reference.py` 独立算术运行（D:\Deepseek\resources\runtime\primary-runtime\dependencies\python\python.exe 3.12.14，纯标准库）：
  - 命令：`python -B reference.py`
  - 输出：`cases=4 checks=52 failed=0`，写入 `reference.json`
  - 退出码：**0**
- `reference.json` 解析/字段复核：`cases=4, checks_failed=0`，所有数值有限（`allow_nan=False`），退出码 **0**。
- 本轮未执行：任何产品/观测 DLL 加载或调用、MSBuild/产品构建、部署、git commit/push；未修改产品源码或其它测试文件。

### 5.2 本轮修改/新增文件（相对仓库根）

- `tests/ISO6336ExistingCodeAudit/dsh_internal_contact_dec16/reference.py`
- `tests/ISO6336ExistingCodeAudit/dsh_internal_contact_dec16/reference.json`
- `tests/ISO6336ExistingCodeAudit/dsh_internal_contact_dec16/report.md`

### 5.3 给主审的收敛建议（仅报告，不代做决定）

1. 复核 PDF23/24 图3题注“(only for external spur gears)”、内齿仅 ZD=1 明文与式(17)的关系，确认内齿 ZB 是标准缺项还是式(17)有符号内啮合适用；在此之前保留 NC-01“缺项/待依据”，不宣称内齿整链验收。
2. 若决定保留固定1，应在记录中明确内齿 ZB 缺少标准依据及主案例条件差异；若决定新增内齿专用算法，须同时解决 z2/曲率符号、dNa/dNf 有效边界、斜齿内齿待核与根切缩短适用条件，并另行验收，不借本报告自动扩展。


## 主负责人审查更正（优先于上方代理初稿）

1. 初稿“无根切缩短”的判据只有名义齿条齿数下限与滚动坐标为正，且采用h_a*=1。它没有核实际产品刀具h_aP0、齿根成形或有效根部边界，不能证明完整工况无根切/无截短。reference.py已将相应字段改为nominal_undercut_screen，并增加显式限制；数值保持纯名义几何条件参考。
2. 图3题注括注位于ZD/式(18)之后，不能仅凭括注就断言式(17)完全排除内齿；图3b和6.3的曲率定义为小轮提供了分析依据。主审接受有符号曲率下的条件比较，不将标题语法疑问作为唯一理由，也不据此宣称完整内齿算法已验收。
3. 五组当前公开调用已由主负责人实际执行，确认常数1路径可达，但存在内齿根部几何及完整输出非有限项；这些均不是标准工程通过。详见独立主审记录。
4. 原用户范围要求“未实现的标准情景先记录，不擅自新增功能”。本轮保留NC-01为内齿ZB分析缺项；不补内齿成形/斜齿/根切算法。未来局部补算也不意味着必须一次开发全部特殊情景。
