# MASTA风格UI — 2026-12-29 源码快照

本目录是 RVreducer 仓库中新增的 **MASTA风格UI 源码快照**目录（`RV/UI/MASTA-20261229`），定位为 **UI 前端与通用调用层的源码发布**，不是新的计算内核，也不替代原项目中的计算源码。

## 发布范围与基线关系

- 本快照位于远端仓库 `12138story/RVreducer` 的发布分支 `ui/masta-workspace-20261229`，该分支基于 `codex/current-iso6336-2026-12-16` 基线建立。
- 本目录与原仓库的 `RV/BasicCal` 以及 C++/Fortran/CAD 目录并列存在，不替换、不覆盖、不修改其中的任何计算源码；原仓库的计算内核保持原样。
- 本快照从本地真实 UI 仓库的已提交 `HEAD` `5748876c13a7c855e4643af9ff75935bd2590932` 仅导出 `RVReducerDesignApp` 与 `RvCalc` 两个兄弟目录（使用 `git archive`），不携带工作区未提交文件，也不包含 `.ui-state/`、`.ui-review/`、`bin/obj`、`runtime`、日志、API Key、工程库或任何原生二进制。
- 快照包含当前完整前端与调用层，包括此前装配、保存、推荐等支持代码；它**不是**相对 2026-12-16 基线只做换色或外观补丁。既有 3D 代码沿用源快照，本轮界面优化及此次发布未新增或验证 3D。

共导出 **213** 个受跟踪源文件。逐文件来源与哈希见 [`source-manifest.json`](source-manifest.json)。

## 发布配置差异（脱敏）

本次发布仅对以下两个源文件做了公开配置脱敏，其余导出源码保持源提交原样：

1. `RVReducerDesignApp/Bearing/MainWindow.xaml.cs`
   - 保留 `Environment.GetEnvironmentVariable("RV_BEARING_DB")` 读取方式；
   - 历史 MySQL 连接串 fallback 已替换为 `string.Empty`；
   - 含历史口令的连接串注释已删除并替换为环境变量提示。
2. `RVReducerDesignApp/Services/BearingCatalog.cs`
   - 保留 `Environment.GetEnvironmentVariable("RV_BEARING_DB")` 读取方式；
   - 历史 MySQL 连接串 fallback 已替换为 `string.Empty`。

因此，使用轴承库相关功能前需由部署环境设置原环境变量 **`RV_BEARING_DB`**（完整 MySQL 连接串）。本发布副本不嵌入任何数据库口令，也未修改本地在用源仓库。

AI 助手配置原本通过环境变量 **`DEEPSEEK_API_KEY`** 或用户本地配置读取，本次未引入任何 API Key；运行时由界面保存的配置位于用户应用数据目录（`%APPDATA%\RVReducerDesignApp\ai-config.json`），不在源码快照内。

## 文档

- [`CHANGELOG.md`](CHANGELOG.md)：按主题列出当前源码来源提交与关键变更。
- [`docs/validation.md`](docs/validation.md)：源工作树真实验收记录摘要、验收截图及未覆盖范围。
- [`Lib/DEPENDENCIES.md`](Lib/DEPENDENCIES.md)：构建与运行所需原生依赖、SHA-256 及构建命令。
- [`source-manifest.json`](source-manifest.json)：全部导出源文件的源/发布 SHA-256 与配置修改标记。

## 构建与运行前提

本目录是**源码发布**，不包含 `.exe`、`.dll`、`.pdb` 或原生依赖，**不能声称开箱即可运行**：

- 构建需要本机已授权的 `Lib/VTKBridge.dll`（不在本快照内，`RVReducerDesignApp.csproj` 通过 `..\Lib\VTKBridge.dll` 引用）。
- 运行还需要与本快照匹配的 `RVReducerBasic.dll` 及伴随原生依赖。
- 目标环境为 **.NET 8 / Windows x64**，构建命令：

```powershell
dotnet build RVReducerDesignApp/RVReducerDesignApp.csproj -c Debug
```

主审已在本发布副本重新构建（0 错误、687 个警告，含 NuGet 兼容性警告），并实际运行原专项验收工具：**246 项、0 失败**。验收使用授权环境提供的桥接库和原生依赖，数据库连接仅通过进程环境变量提供，未写入发布文件。详见 [`docs/validation.md`](docs/validation.md)。
