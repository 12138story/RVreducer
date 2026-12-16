# ISO6336 输入槽位布局回归（InvGearInput / 模板 / registry / CalInvGearStress2）

本测试针对渐开线齿轮副 174 输入数组中原生 `DefineApplicationData` 与
`DefineGearPairAssembleData` 的槽位契约，直接引用真实 `RvCalc.dll` 的公开
`InvGearInput`（不拷贝或重写产品实现），并可用独立子命令调用实际
`RVReducerBasic.dll` 的导出 `CalInvGearStress2`。测试只使用有效、有限的公开输入，
不测试无效输入鲁棒性，不以 NaN 相等作为通过。

## 槽位契约（来自产品原生源码）

- `InvoluteSingleGearProperties.cpp` 的 `DefineApplicationData` 消费单轮应用段：
  `[reverse, favorable, helix, profile, blank, SHmin, SFmin]`，第 8 槽保留（未读）。
  因此太阳轮应用 `in[125..132]` 的有效槽位为：
  `125 reverse, 126 favorable, 127 helix, 128 profile, 129 blank, 130 SHmin, 131 SFmin, 132 reserved`；
  行星轮应用 `in[133..140]` 同理：`137 blank, 138 SHmin, 139 SFmin, 140 reserved`。
- 公共应用 `in[141..148]` 为 `[KA, K_gama, common offset, v40, quality, SHmin, SFmin, reserved]`。
  原生先写入公共 `S_Hmin/S_Fmin`，随后用两轮各自的应用段调用
  `mPinion/mGear.DefineApplicationData` 覆盖单轮 `S_Hmin/S_Fmin`；所以两轮 `sigmaFP`
  的分母取单轮槽位 `in[131]`（太阳轮）/ `in[139]`（行星轮），不是公共 `in[147]`。
- `TANInvoluteGear.cpp` 的 `DefineGearPairAssembleData` 消费装配段：
  `[type, stiffFlag, dsh, offset, span]`，第 6 槽保留。即
  `164 type, 165 stiffFlag, 166 dsh, 167 offset, 168 span, 169 reserved`。
- 公共几何 `in[67]` 是行星轮个数；应用/装配段中的 `129/137` 是齿坯类型、
  `166` 是轴径 `dsh`，行星轮个数不得改写这些槽位。
- 分割索引固定 34 项；`index 29` 必须为 142（输出列数），总输入 174、总输出 284。

旧 `RvCalc` 构建器/模板把行星轮个数放在单轮应用第 5 槽和装配第 3 槽，并把
`blank/SHmin/SFmin` 与 `dsh/offset/span` 顺次错位到原生槽位；本回归在修复后的
构建器、模板和 registry 上应全部通过，在旧错位实现上应失败。

## 构建

项目目标 `net8.0-windows` 控制台，`RvCalc` 通过 `HintPath` 引用真实程序集，默认路径为
仓库原安装输出 `RVReducerDesignApp/bin/Debug/net8.0-windows/RvCalc.dll`；可用
`-p:RvCalcAssemblyPath=<绝对路径>` 指向另行构建的固定版 `RvCalc.dll`
（例如 `RvCalc/bin/Debug/net8.0-windows/RvCalc.dll`）。构建只写入本测试目录的
`bin/obj`，不构建、不复制、不修改产品或安装目录。

```powershell
# 在仓库根执行；默认引用安装输出
dotnet build tests/ISO6336InputLayoutRegression/ISO6336InputLayoutRegression.csproj

# 显式引用另一份真实 RvCalc.dll（切换路径后建议清 bin/obj 或加 --no-incremental）
dotnet build tests/ISO6336InputLayoutRegression/ISO6336InputLayoutRegression.csproj `
  -p:RvCalcAssemblyPath="D:/absolute/path/to/RvCalc/bin/Debug/net8.0-windows/RvCalc.dll"
```

## 运行

产物目录：`tests/ISO6336InputLayoutRegression/bin/Debug/net8.0-windows/`。

### 1) `layout`：真实 RvCalc 程序集 + 当前模板 JSON + registry JSON

```powershell
$exe = "tests/ISO6336InputLayoutRegression/bin/Debug/net8.0-windows/ISO6336InputLayoutRegression.dll"
dotnet $exe layout `
  RvCalc/templates/invGearStress2.json `
  RvCalc/interface-registry.json `
  tests/ISO6336InputLayoutRegression/results/layout-result.json
```

检查内容（14 项）：

1. `new InvGearInput().ToArray()` 长度为 174 且全有限；`GetDivideIndex()` 长度 34 且
   与固定规范 34 项逐项相等（含 `index 29 = 142`）。
2. 默认应用/装配槽位符合上述原生契约：`125..132`、`133..140`、
   `141..148`、`164..169`，特别是 `129/137 blank=1`、`130/138 SHmin=1`、
   `131/139 SFmin=1`、`132/140 reserved=0`、`166 dsh=17`、`167 offset=0`、
   `168 span=34`、`169 reserved=0`。
3. 显式设置非对称两轮 `SHmin=1.5/1.3`、`SFmin=2.0/1.75` 与装配
   `dsh=100 / offset=5 / span=125` 后，验证 `ToArray()` 对应到
   `130=1.5, 131=2.0, 138=1.3, 139=1.75, 166=100, 167=5, 168=125`，
   保留槽位不变，且其余 167 个槽位与默认数组完全相同。
4. 行星轮个数 `3 -> 4` 只改变 `in[67]`；`blank(129/137)`、`dsh(166)`、
   `offset(167)`、`span(168)` 及两轮 `SHmin/SFmin` 均不被污染。
5. 修改构建器后 `SetDefaults()` 恢复全部 174 个默认值与正确槽位；重复 `ToArray()`
   结果稳定。
6. `MapFromRecommend(outData)` 将太阳/行星几何、公共几何与载荷/转速映射到对应槽位，
   同时不覆盖已设置的两轮应用（齿坯/SHmin/SFmin）和装配（dsh/offset/span）槽位，
   行星轮个数只写 `in[67]`。
7. 当前模板 `div` 与规范 34 项、构建器 `GetDivideIndex()` 逐项相等；模板 `in`
   与真实编译的 `new InvGearInput().ToArray()` 全部 174 项相等。
8. registry 中 `CalInvGearStress2` 的 `planetCount/行星轮个数` 只声明槽位
   `in[67]`（不再声明 `in[129]/in[137]/in[166]`）；`args` 长度为
   `div=34, in=174, out=284`。

### 2) `native`：调用实际 `RVReducerBasic.dll` 的 `CalInvGearStress2`

```powershell
$exe = "tests/ISO6336InputLayoutRegression/bin/Debug/net8.0-windows/ISO6336InputLayoutRegression.dll"
dotnet $exe native `
  tests/ISO6336Regression/example1.json `
  RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll `
  tests/ISO6336InputLayoutRegression/results/native-result.json
```

通过 `NativeLibrary.Load/GetExport` 与 `Marshal.GetDelegateForFunctionPointer` 调用真实
DLL 导出 `CalInvGearStress2(int* div, double* in, double* out)`，DLL 依赖目录由
`SetDllDirectory` 指向被调用 DLL 所在目录。测试不编译、不复制、不修改产品安装目录。

检查内容（12 项，7 次真实原生调用）：

1. 读取既有有效例 1 `baseline` fixture（174 输入、34 分割索引）；前置核对 fixture
   使用修正后的原生槽位契约（`129/130/131/132`、`137/138/139/140`、
   `164..169`）。基线调用 284 个输出全有限。
2. 双轮 `SFmin` 分别变化：
   - 太阳轮 `in[131]`：`1 -> 2.0`；
   - 行星轮 `in[139]`：`1 -> 1.75`；
   - 以及两轮同时变化。
   对实际 `sigmaFP` 输出行首槽 `out[5]`（太阳轮）与 `out[147]`（行星轮）按
   `expected = observed_baseline_sigmaFP * baseline_SFmin / new_SFmin` 检验逆比例；
   同时检验除相应 `sigmaFP` 槽位外的其余输出与基线保持一致（相对/绝对容差 1e-9）。
   这里使用的是原生契约槽位 `131/139`，不复制旧构建器的错位槽位。
3. 非零装配偏移：以 fixture 语义填充真实 `InvGearInput` 公开数组并设置两轮
   `blank/SHmin/SFmin = 1 / 1.5|1.3 / 2.0|1.75`、装配
   `type=1, stiff=0, dsh=100, offset=5, span=125, reserved=0`；另用 fixture 克隆并
   在原生 174 数组中显式放置相同槽位作为 `explicitCorrect` 参考。
   比较构建器 `ToArray()` 与显式正确数组（容差 1e-12），并比较真实 DLL 对两者
   的 284 输出（容差 1e-9），验证接口对应。另调用 `offset=0` 显式正确数组，
   检查 `offset=5` 与 `offset=0` 输出均有限且确有输出变化（记录改变槽位与差值），
   例如例 1 条件下观察到 `out[1]/out[4]/out[143]/out[146]` 变化，而
   `out[5]/out[147]` 不随装配偏移变化。

## 退出码与结果 JSON

- `0`：当前子命令全部断言通过。
- `1`：有断言失败；`resultJson` 中 `failures` 与每项 `checks[].differences` 给出索引/数值。
- `2`：参数错误、输入 JSON 形状/有限性前置不满足或未预期异常。

结果 JSON 记录 `subcommand`、`scope`、`inputs`（含所用 `RvCalc.dll` 与产品 DLL 的
路径及 SHA256）、`coverage`、`passed`、`failures`、`observations`、`checks`。

## 测试边界与独立/条件算术说明

- **只验有效有限输入**：不新增无效几何/越界/NaN 鲁棒性测试，不以 NaN 相等判通过；
  所有被测输入与用于比例/对应比较的输出都要求有限。
- **`layout` 边界**：只验证真实 `RvCalc` 公开构建器、当前模板 JSON、registry 的输入
  槽位与默认值契约；不调用原生强度公式，不验证 WPF/AgentCalcTools 页面绑定，也不
  构成完整 ISO 6336 工程或材料版本验收。模板与 registry 只读。
- **`native` 的 SFmin 比例是条件算术，不是独立全公式复算**：真实产品执行
  `sigma_FP = sigma_Flim * Y_ST * Y_NT * ... / S_Fmin`；本测试固定例 1 fixture 的
  其余输入，以真实产品基线输出为参照，独立计算分母变化比例
  `baseline/new_SFmin`，验证实际 `sigmaFP` 只按该比例变化。它没有独立复算分子中的
  `sigma_Flim/Y` 因子或完整 ISO 6336-3，故不能把“比例通过”表述为独立验证了整个
  `sigmaFP` 数值或所有材料/寿命分支。
- **`native` 的装配非零偏移是接口对应，不冒充独立公式**：构建器数组与显式正确数组
  走同一个真实产品公式；比较两者输出一致只证明公开字段到原生槽位
  `166/167/168` 的映射对应，`offset=5 vs 0` 的观测差异只证明该槽位进入真实计算，
  并没有独立复算 ISO 6336-1:2019 7.5.3.5.2 式 59 / 图 13 的 `dsh/l/s` 轴弯曲变形
  公式或 `KHbeta/KFbeta`。本测试不修改产品，也不把接口对应当作独立公式验收。
- 例 1 fixture 是既有输入样本；本测试不重新定义其工程适用性，不改动其期望应力值。
