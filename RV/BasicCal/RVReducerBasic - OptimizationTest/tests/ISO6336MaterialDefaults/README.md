# ISO6336 材料默认值回归（EC16 / F07）

只检验 RvCalc 公开构建器 `InvGearInput` 的默认材料类型与模板默认值：默认应为原生枚举契约 `SteelEh=10`，不是旧默认 `SteelVCast=9`。测试直接引用并编译实际 `RvCalc.dll` 的公开 API，不拷贝实现，不修改产品，不需要 `RVReducerBasic.dll` 等原生 DLL。

范围严格限定为本地默认值/数组/模板契约，不构成完整 ISO 6336 材料或强度工程通过，不涉及表4混合指标、插值、St 分类、WPF 或 native 行为。

## 构建

项目目标 `net8.0-windows` 控制台，`RvCalc` 引用默认使用仓库原安装路径 `RVReducerDesignApp/bin/Debug/net8.0-windows/RvCalc.dll`；可用 `/p:RvCalcAssemblyPath=<绝对路径>` 指向补丁后的 `RvCalc.dll`：

```powershell
dotnet build tests/ISO6336MaterialDefaults/ISO6336MaterialDefaults.csproj
dotnet build tests/ISO6336MaterialDefaults/ISO6336MaterialDefaults.csproj -p:RvCalcAssemblyPath="D:/absolute/path/to/RvCalc.dll"
```

切换 `RvCalc.dll` 路径后若输出目录仍保留旧副本，先清 `bin/obj` 或加 `--no-incremental` 重新构建。测试运行时只需要随输出复制的 `RvCalc.dll`。

## 运行

```powershell
dotnet <构建输出目录>/ISO6336MaterialDefaults.dll `
  <beforeBuilderJson> <beforeTemplateJson> <currentTemplateJson> <resultJson> [expectedDefaultMaterialType=10]
```

参数：

- `beforeBuilderJson`：旧安装 `RvCalc.dll` 的 `new InvGearInput().ToArray()` 探针 JSON，含 174 元素 `values`（及其 `sun`/`wheel`）；作为旧 builder 对照。
- `beforeTemplateJson`：旧模板快照（`D:/Workspace/iso6336_review/table4_dsh_dec14/retry/material-default/source-before/RvCalc/templates/invGearStress2.json`）。
- `currentTemplateJson`：当前 `RvCalc/templates/invGearStress2.json`。
- `resultJson`：结果 JSON 输出路径（记录检查、失败项和差异）。
- 可选 `expectedDefaultMaterialType`：默认 `10`。

## 断言

1. 旧 builder 探针与旧模板的 101/117 均为旧默认 `9/9`（输入证据前置检查）。
2. 用实际引用的 `RvCalc.dll` 新建 `InvGearInput` 两轮：`ToArray()[101]`、`[117]` 均为预期（默认 10），其余 172 字段与旧 builder 完全相同。
3. 模板 `div` 不变；相对旧模板仅索引 101/117 改变，且当前值均为预期默认。
4. 显式枚举材料 `1..14` × `1..14` 共 196 配对、两轮 392 例：显式赋值 `太阳轮加工[0]`/`行星轮加工[0]` 后 `ToArray()[101]/[117]` 保持原值，其余 172 字段与新默认相同；每例重复 `ToArray` 不变。
5. 显式 `9` 保持 `9`（双轮、仅太阳轮、仅行星轮），不偷做 `+1`；其余字段与新默认相同。
6. `SetDefaults()` 将材料类型重置为预期默认（10），并恢复全部默认字段。
7. 连续两次 `ToArray()` 结果不变。

## 退出码与预期

- `0`：全部断言通过。
- `1`：有断言失败（结果 JSON 的 `failures`/`checks` 记录确切断言与差异）。
- `2`：参数错误、输入 JSON 形状错误或未预期异常。

失败前证据：用旧安装 `RvCalc.dll` 执行时，新 builder 默认 101/117 为 `9`，默认材料类型断言失败（旧模板当前也是 9 时，模板断言同时失败）；显式 9 与 1..14 枚举断言用于证明旧/新实现都没有 `+1`。补丁并更新模板、用新 `RvCalc.dll` 重跑后应返回 `0`。结果 JSON 只记录这些具体断言，不代表完整材料/强度工程验收通过。
