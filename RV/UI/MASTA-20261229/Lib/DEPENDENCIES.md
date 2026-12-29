# 原生依赖与构建说明

## 发布内容范围

本目录是 **MASTA风格UI 2026-12-29 源码快照**，只包含 `RVReducerDesignApp` 与 `RvCalc` 的源码、静态资源及文档，**不包含** `.exe`、`.dll`、`.pdb` 或任何原生/预编译库。本快照不能声称开箱可运行。

## 构建依赖

- 环境：支持构建 .NET 8 的 SDK、Windows Desktop targeting pack、**Windows x64**（工程目标 `net8.0-windows`，`PlatformTarget=x64`）；项目还引用 WindowsFormsIntegration 参考程序集。
- 原生引用：`RVReducerDesignApp/RVReducerDesignApp.csproj` 通过以下 HintPath 引用 VTK 桥接程序集：

  `..\Lib\VTKBridge.dll`（相对工程目录，即本快照根下的 `Lib/VTKBridge.dll`）

  构建前必须由授权环境提供本机授权的 `Lib/VTKBridge.dll`。本快照不复制、不携带该 DLL；缺少它无法完成构建。
- NuGet 包按工程文件中的 `PackageReference` 还原（需网络或本机缓存）。

构建命令：

```powershell
dotnet build RVReducerDesignApp/RVReducerDesignApp.csproj -c Debug
```

## 运行依赖

- 需要与当前 UI 快照匹配的 **`RVReducerBasic.dll`** 及其伴随原生依赖。
- 运行环境还需提供已授权的 `VTKBridge.dll`（由构建引用输出）及相应的 Windows 原生运行库。
- 已核验的本机既有预编译原生计算库 `RVReducerBasic.dll` SHA-256：

  `815E19A4D0C16342D6826D9A37D71077059E60FCB5B100FA3B411F74C696E990`

  该文件是已验证的既有预编译库，不是本源码快照的产物；**不要从远端旧 C++ 源码随意重编替换**。下载的源码不包含此库。仅有远端旧计算源码，不能据此认定可直接重建出当前 UI 已验证的运行环境。

## 当前状态

- 主审已在发布副本重新构建：0 错误、687 个警告；已使用授权环境提供的依赖运行 246 项专项检查，0 失败。原生 DLL、临时桥接库及编译输出均未纳入源码发布。
- 源码配置脱敏差异（`RV_BEARING_DB` 连接串 fallback 置空）见根目录 [`README.md`](../README.md)。
