# Shell 图标来源映射

## Lucide 官方源文件（固定 commit）

- 仓库：https://github.com/lucide-icons/lucide
- 固定 commit：`d12716834ef2abe45c351e72f023ab69b6738fe2`
- 下载来源清单：`Resource/Icons/manifest.json`（与交付任务提供的 manifest 一致，含每个 SVG 的官方 URL 与 SHA-256）
- 源 SVG 归档目录：`Resource/Icons/lucide/`（13 个官方下载文件，未改动）
- 完整许可证：`Resource/Icons/LICENSE-lucide.txt`（ISC License，并包含 Lucide 中源自 Feather 图标的 MIT 许可全文）

| 源 SVG | SHA-256 | 生成/保留的几何键 | 产品用途 |
| --- | --- | --- | --- |
| `search.svg` | `283D371C2E433817BB9C0C8310CAA6C77FA4177C0F4F1168D9C83B97AF7389DC` | `ShellIconSearchGeometry` | 顶栏搜索命令 |
| `folder-open.svg` | `EE57452B40E71DF310214091DD9DA1941A397C83197B8FF8D7AE66DD4242578B` | `ShellIconOpenGeometry` | 命令栏“打开” |
| `save.svg` | `EE9D56A7FEC4B20DD6689546D41F68219EA8CBD67F99BD17A1BDAFF5BE6EDB53` | `ShellIconSaveGeometry` | 命令栏“保存” |
| `log-out.svg` | `F24B5B45C05A3ACC346AF8095408F6BA197FF58EA1641A4F2CB25A9702D2C0AC` | `ShellIconExitGeometry` | 命令栏“退出” |
| `circle-question-mark.svg` | `F7A980368D74BC78CBDAE2A53819DF8DCC05BFBBD6A7F015765855BCB132FFFC` | `ShellIconHelpGeometry` | 命令栏“帮助” |
| `message-square-text.svg` | `B2564066702194C600D91B6DEF8E897CDBF4C6205C80D39E459FF0A12E13950D` | `ShellIconChatGeometry` | 命令栏“AI 助手” |
| `database.svg` | `A5D696DC23193E57D62F0AD12852B5BA790C76AB3764483529A74CA1CF27ABE0` | `ShellIconDatabaseGeometry`（兼容别名 `ShellIconLayersGeometry` 同样使用 database 几何） | 命令栏“轴承数据库” |
| `settings-2.svg` | `06D06C191BD7EB28AFAF9D40ACB5C49EF69448FDEDA91801D9823D7C440A4E10` | `ShellIconSettingsGeometry`（兼容别名 `ShellIconGearGeometry` 同样使用 settings-2 几何） | 顶栏“外观设置” |
| `file-text.svg` | `52CA55846C202335FB870C8AA23E9345630EC10489303756D62E750F7109605C` | `ShellIconFileGeometry` | 保留的文件/兼容图标键 |
| `box.svg` | `511862693D914D2BF1947C9CCC513595F2A256541F5DD4F6F9AC8383CD41AC4F` | 未生成产品几何键 | 同 commit 官方源文件归档 |
| `layers.svg` | `CE16D0A955E3581CDA17F6B2FD5C5BC2034B405F9CECC31C8EBB8495B4AFC1BB` | 未生成产品几何键 | 同 commit 官方源文件归档（按任务要求数据库使用 database，禁止 layers） |
| `circle-arrow-right.svg` | `119F36054DBEB5BFE51DA993C1C891C45B9506A8229711006930DC4935B7ABA2` | 未生成产品几何键 | 同 commit 官方源文件归档 |
| `sliders-horizontal.svg` | `E43A00E5EB684E6CBB61083BED2528D7A3FA5F265693EB2B5F314CD432AA65F4` | 未生成产品几何键 | 同 commit 官方源文件归档 |

## 原创机械结构图标

机械对象图标由 `Resource/Icons/tools/icon-gen.ps1` 以 24x24 画布原创生成，不属于 Lucide，也不使用天体/花朵符号。所有几何均以 `M 0,0 M 24,24` 固定透明画布边界，配合 `Stretch="Uniform"` 保持统一比例。

| 几何键 | 对应对象/结构 |
| --- | --- |
| `ShellIconGearboxGeometry`（兼容别名 `ShellIconSystemGeometry`） | 整机：减速箱箱体 + 输入/输出轴 + 底脚 |
| `ShellIconPairGeometry` | 渐开线齿轮副：两只 6 齿低齿高啮合齿轮 + 轴孔（降低 18/16DIP 密度） |
| `ShellIconSunGeometry` | 太阳轮：齿形外轮廓 + 中心轴孔 |
| `ShellIconPlanetGeometry` | 行星轮：较少的齿形外轮廓 + 中心轴孔 + 定位小孔 |
| `ShellIconPinwheelGeometry` | 针轮：外圈 + 针齿点环 |
| `ShellIconCycloidWheelGeometry` | 摆线轮 A/B：多瓣盘 + 偏心轴孔（A/B 共用同图标，由文字与蓝绿样式区分） |
| `ShellIconCycloidPairGeometry`（兼容别名 `ShellIconCycloidGeometry`） | 摆线针轮副：针齿圈 + 内部偏心多瓣盘与偏心孔 |
| `ShellIconCrankshaftGeometry`（兼容别名 `ShellIconShaftGeometry`） | 曲轴/轴：侧视线性示意（左右同轴主轴颈 + 两片竖腹板 + 上方偏心连杆销） |
| `ShellIconBearingGeometry` | 支承/轴承：内外圈 + 滚动体点环 |
| `ShellIconTorqueGeometry` | 载荷：扭矩圆弧箭头 + 中心轴孔 |

## 预览与再生成

- 审核预览：`Resource/Icons/icon-contact-sheet.png`
- 生成命令：`pwsh -NoProfile -File Resource/Icons/tools/icon-gen.ps1`
- 工具说明见 `Resource/Icons/tools/README.md`；该目录不参与产品编译，也未加入项目依赖。
