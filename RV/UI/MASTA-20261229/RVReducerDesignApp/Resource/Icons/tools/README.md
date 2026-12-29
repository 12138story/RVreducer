# 图标生成工具（不参与产品编译）

本目录仅供图标资源维护与审核使用，不属于 WPF 编译输入（`RVReducerDesignApp.csproj` 未引用此目录，也未把 `.ps1`/`.md`/预览 PNG 加入 Product Resource 或 Page）。

- `icon-gen.ps1`：从 `Resource/Icons/lucide/` 的官方 SVG 与脚本内原创机械图标几何生成：
  - `Styles/ShellIcons.xaml`
  - `Resource/Icons/icon-contact-sheet.png`（供人工审核的联系表）
- 用法：
  ```powershell
  pwsh -NoProfile -File Resource/Icons/tools/icon-gen.ps1
  ```
- 可选参数：`-AppRoot <RVReducerDesignApp 目录>`、`-SourceDirectory <SVG 目录>`、`-PreviewPath <PNG 输出路径>`。
- 解析器说明：`Convert-SvgPathData` 使用共享状态对象保存 token 索引，并在每次迭代校验 token 边界、前进量以及有限迭代上限，避免子作用域不回传索引导致死循环；同时命令分支使用大小写敏感的 `-cmatch` 判断相对/绝对命令。
- 生成结果统一带 `M 0,0 M 24,24` 透明画布边界，确保所有图标在 `Path Stretch="Uniform"` 下保持 24x24 坐标系比例一致。
