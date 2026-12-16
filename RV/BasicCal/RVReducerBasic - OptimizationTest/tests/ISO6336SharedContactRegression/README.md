# ISO6336 双轮共用接触最小安全系数回归

本目录只包含独立回归工程（`ISO6336SharedContactRegression.csproj` / `Program.cs` / 本 README），
不修改、构建、部署产品，不做 Git 提交，也不读取任何凭据。

## 目的与标准依据

- ISO 6336-2:2019 5.4.3 式(6)（PDF 18 / 印刷 10）：许用接触应力
  `σ_HP = (σ_Hlim · Z_NT / S_Hmin) · Z_L · Z_v · Z_R · Z_W · Z_X`。主负责人核过原图
  `D:/Workspace/iso6336_review/continuation_dec15/contact-permissible18.png` 与
  `contact_life_dec13/contact-life-19.png`。
- 现有原生公开数组契约中，两轮接触许用应力使用公共 `in[146]` 的 `S_Hmin`，单轮
  `in[130]`/`in[138]` 当前不参与接触公式；WPF 旧界面却是两列独立输入，且只把太阳轮值写入
  公共槽，行星轮输入被丢弃。本回归验证**两轮共同绑定**这一最小修复，不引入独立 SHmin
  新算法。
- 螺旋线修形/接触区/刚性轴下拉的标签与 tooltip 前提只核现有选项文字，不新增类型 2，
  不改产品计算公式。标准参考：ISO 6336-1:2019 表 12（PDF 63 / 印刷 55）、图 13 /
  式(59)（PDF 68 / 印刷 60）及主负责人原图
  `D:/Workspace/iso6336_review/input_layout_dec15/table12.png`、`figure13.png`。

## 文件与引用方式

测试工程目标为 `net8.0-windows` WPF 控制台（x64，STA）：

- `AppAssemblyPath` 显式指向已构建的 `RVReducerDesignApp.dll`；
- `RvCalcAssemblyPath` 显式指向已构建的 `RvCalc.dll`；
- 使用 `<Reference>` + `<HintPath>`，**没有 ProjectReference**，不会触发产品构建；
- `System.Text.Json` 固定 `10.0.3`（与产品依赖一致），`HandyControl` `3.5.1`。

默认引用路径是原安装输出目录下的两个 DLL；主负责人可显式覆盖到外部固定构建目录。

## 构建（由主负责人执行）

在仓库根执行，输出到外部目录，不写入产品/安装目录：

```powershell
dotnet build tests/ISO6336SharedContactRegression/ISO6336SharedContactRegression.csproj `
  -p:AppAssemblyPath="D:/absolute/path/to/external/build/RVReducerDesignApp.dll" `
  -p:RvCalcAssemblyPath="D:/absolute/path/to/external/build/RvCalc.dll" `
  -o "D:/Workspace/iso6336_review/shared_contact_dec15/harness"
```

## 运行

命令行参数为：**fixture JSON、目标 runtime 目录、证据输出目录**。

```powershell
# 目标 runtime 完整依赖需可解析；建议把 runtime 目录加入 PATH 供原生依赖搜索。
$env:PATH = "D:/absolute/path/to/runtime;" + $env:PATH
dotnet "D:/Workspace/iso6336_review/shared_contact_dec15/harness/ISO6336SharedContactRegression.dll" `
  "tests/ISO6336Regression/example1.json" `
  "D:/absolute/path/to/runtime" `
  "D:/Workspace/iso6336_review/shared_contact_dec15/evidence"
```

- fixture 需包含 `cases.baseline.input`，共 174 个有限实数输入（复用既有例 1 合法 fixture）。
- runtime 目录需含完整目标 runtime 托管依赖与 `RVReducerBasic.dll` 及原生依赖；
  `NativeLibrary.SetDllImportResolver` 会从该目录显式加载真实 `RVReducerBasic.dll`；
  测试另外注册托管程序集解析回退，优先从 harness 输出/已加载程序集解析，缺失时回退搜索 runtime 目录。
- 证据目录会写入 `result.json`、保存/恢复用的工程 JSON、旧工程构造文件以及可选截图
  `input-shared-contact.png` / `output.png`；不读取也不改写其它用户目录文件。

退出码：

- `0`：全部断言通过；
- `1`：有断言失败（控制台逐项 `PASS`/`FAIL`，`result.json` 记录 `failures`）；
- `2`：参数错误、fixture 形状/有限性前置不满足或未预期异常。

## 覆盖的检查

1. **真实窗口与界面文字/ tooltip**
   - 不调用 `App.InitializeComponent()`（避免 `StartupUri` 启动第二个 `MainWindow`），
     只创建一个离屏真实 `MainWindow`（`Left/Top=-30000`，`ShowActivated=false`），
     加载真实 HandyControl 主题资源；不弹对话框/消息框。
   - 太阳轮/行星轮两列实际 `CTANComboBox`：
     - `螺旋线修形方式` 仍为 ID `[1,3,4,5,6]`，无新增类型 2；
     - 键 3 标签含 `Cβ=0.5(fma+fsh)`；
     - 键 4/5 的 tooltip 明确含“按分析扭矩”和“最佳制造实践”前提；
     - `是否对接触区进行控制` 的 0/1 标签分别含“未验证”/“已验证”；
     - `是否为刚性轴` 的 0/1 tooltip 含“否=无强化（键连接/滑配/普通热套）”以及
       “是受 `d1/dsh` / 1.15 条件约束”。
   - 字典键 `接触最小安全系数` 保留；应用参数行标签/tooltip 说明两轮共用 SHmin，
     弯曲最小安全系数说明仍独立。
2. **真实 `CTANDouble.SetCurrentValue` 双向绑定**
   - 从太阳轮设 1.2 同步行星轮；从行星轮设 1.6 同步太阳轮（不直接 `SetValue` 打断绑定）；
     调用真实 `CTANInvGearPair.UpdateDllInputDoubleList()` 核输入 `130/138/146` 一致。
   - SFmin 设太阳轮 2.0、行星轮 1.75 不同步，输入 `131/139` 分别保持 2.0/1.75。
3. **真实例 1 fixture 计算**
   - 真实点击窗口“计算”按钮（`CalButton` 事件），读取该副实际 284 项输出；
     共享 SHmin 取 `1 / 1.2 / 1.6` 时，两轮 `out[2]`（太阳轮许用接触应力）与
     `out[144]`（行星轮许用接触应力）相对 SHmin=1 的观测基线严格按 `1/S_Hmin` 逆比例；
     其余 282 项应力/几何输出保持基线。该比例只验证式(6)分母这一条件算术关系，
     不复制产品公式，也不冒充全部因子的独立复算。
4. **实际 `AppDataStorage` 保存与真实 `RestoreProjectData` 恢复**
   - 通过 `AppDataStorage.SaveAllData` 保存真实工程 JSON；`RestoreProjectData` 为 internal，
     用反射调用真实 `MainWindow.RestoreProjectData`（不复制恢复实现）。
   - 恢复后共享 SHmin 仍为两轮 1.2、输入 `130/138/146` 一致；绑定仍保持双向生效；
     SFmin 2.0/1.75 仍独立且双向编辑互不同步。
5. **旧工程两列旧值冲突与恢复顺序**
   - 构造旧工程 `PageDictData`：太阳轮 `接触最小安全系数=1.2`、行星轮 `=1.6`
     （SFmin 太阳 2.0 / 行星 1.75），分别以“太阳轮页在前”和“行星轮页在前”两个字典顺序
     保存为真实 JSON，经 `AppDataStorage.LoadAllDataFromPath` 载入后调用真实恢复方法。
   - 两种顺序最终两轮都取旧太阳轮值 1.2，输入 `130/138/146=1.2`；SFmin 仍分别 2.0/1.75，
     编辑互不同步；界面 SHmin 行 tooltip 含旧值冲突/旧值不同说明。
   - 恢复前后对比原旧工程文件 SHA256/长度/最后写入时间以及旧工程目录快照，验证原
     `AppSavedData` 文件未被静默写回或规范化覆盖。
6. **修形整数键 3/4/5 持久化**
   - 经真实 `CTANComboBox` 选择键 3、4、5，验证字典值与 `UpdateDllInputDoubleList()`
     的 `in[127]` 对应；保存工程、改选其它键、真实恢复后字典/下拉选中值/`in[127]` 均恢复原键，
     且标签/tooltip 前提仍在。不新增类型 2，不测试非整数/无效输入鲁棒性。

## 边界

- 只写本测试目录文件；不构建、不部署、不修改产品源码或安装产物；不做 Git 提交。
- 只使用合法有限 fixture 输入与有限输出，不新增无效几何/NaN/非整数下拉的鲁棒性测试；
  不以 NaN 相等作为通过。
- SHmin 输出逆比例是**基于真实产品观测基线的条件分母比例检查**，不是对全部 ISO 6336
  许用应力因子、材料/寿命/润滑/粗糙度分支的独立验证。
- 旧工程冲突测试只验证“两轮 SHmin 共用、旧太阳轮值优先、文件不被静默写回”，
  不把旧工程两列独立值宣称为已实现独立 SHmin 算法。
- 下拉文字/tooltip 检查针对本题规定的现有选项前提，不构成完整 ISO 6336 合规认证；
  不打开下拉 Popup/模态窗口，通过真实控件及其 tooltip 属性/选中态检查；不覆盖所有
  人工对话框、DPI/键盘/无障碍组合或正式安装验收。
- 测试不读取任何凭据文件；证据只写入命令行指定的外部证据目录。

主审补充（2026-12-15）：已修正 Grid.GetRow 调用的参数类型，增加直接编辑真实 TextBox 的双向同步断言，并将截图切换到“应用参数”页。实际修前 46 项失败，修后/安装均为 135 项通过；这不是 46 个独立缺陷或标准覆盖率。限定安装证据见 docs/verification/ISO6336-contract-followup-2026-12-15.md 与 D:/Workspace/iso6336_review/continuation_dec15/installed-results.json。上述单个测试本身的适用范围不因此扩展。
