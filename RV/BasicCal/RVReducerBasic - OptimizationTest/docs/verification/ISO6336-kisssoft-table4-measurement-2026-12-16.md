# KISSsoft表4中间强度选值实测

用户要求暂不依赖DeepSeek、禁止computer-use后，本次实际执行、复算及验收全部由主负责人直接完成，未再委派或操作桌面。此前代理只准备过未执行的脚本/工程副本，不能计为软件实测。

## 实测结论

本机KISSsoft 2022-SP4、ISO6336:2019方法，在所测St 300–400 MPa、V 500–600 MPa两个区间，对表4滑移层厚度rho'作关于强度的线性插值，然后按式75计算参考应力的YδrelT。不是直接对YδrelT或最终许用应力插值，也不是阶梯取相邻行。

| 材料/强度 MPa | 反算rho' mm（显示舍入） |
|---|---:|
| St 300 | 0.0833 |
| St 325 | 0.0736 |
| St 350 | 0.0639 |
| St 375 | 0.0542 |
| St 400 | 0.0445 |
| V 500 | 0.0281 |
| V 525 | 0.025925 |
| V 550 | 0.02375 |
| V 575 | 0.021575 |
| V 600 | 0.0194 |

结论限上述软件版本、方法和区间；不覆盖600–800跨应力指标区间、其他材料区间、外推或St静态曲线分类，也不能把软件实现称为ISO唯一强制要求。本轮未修改本程序中间强度算法。

## 实际入口和输入控制

通过Windows PowerShell 5.1 STA、KISSsoftCOM2022.KISSsoft官方接口，GetModule('Z012',false)、LoadFile、SetVar、CalculateRetVal、GetVar完成；独立隐藏进程有30秒超时，ReleaseModule/FinalReleaseComObject正常释放，不结束用户既有KISSsoft进程。未修改系统执行策略、注册表、安装、许可、数据库或原工程。

无签名ps1文件初次被系统策略拒绝，未进入COM；随后采用同一受审源码的命令行调用，没有改变执行策略。此前代理COM阻塞的根因未确证，不把本次可用STA配置说成已证明其唯一原因。

原工程只读复制，SHA256始终为f1c88e6390408f7fc38c5ee40a8d802eb88ab4ba9e70c6a217073633a1ca5349。每组重新LoadFile基线，保留几何/载荷/工艺及原有参考疲劳极限；只控制材料类别、处理和强度。这是受控系数识别试验，不是完整真实材料工程认证。

先以Eh固定rho'=0.003校准，再以St/V各2端点+3内部点测量，全部CalculateRetVal=True。直接修改数据库材料参数会在Calculate时被还原，已用计算前后回读确认，并作废该诊断轮。最终St/V使用Own input DBID=19999：依据本地rpt/Z010Materiala.rpt的19999分支及随软件example/10 Helical (API 613).Z12、11 Helical With Flank Fracture (ISO 6336).Z12记录；没有更改材料数据库。最终各组两轮的typ/behandlung/Rp/Rm/DBID均回读符合设置。

类别依据沿用本地数据库及随软件工程交叉核对：St typ1/beh0，V typ2/beh1，Eh typ3/beh4。方法10029对应2019的依据为随软件ext/skript/oldISO_newISO.skript明确的2006/2019标签；实际GetVar回读方法10029、Ydrelflag0。几何参数、sFn、roF、YF、YS、limf/limh等所列固定量全组保持。

## 独立复算与验收

tests/ISO6336KissTable4Audit/保存实际COM变量快照、执行源码、独立analyze.py及analysis.json。所有原始数值按COM返回的高精度字符串保存。主负责人用65位Decimal按qs=sFn/(2roF)、chi*=0.2(1+2qs)、chiT*=1.2反解rho；同时直接计算各候选rho对应的Y与实测Y比较，避免仅因反解近似就认定插值。

11组/22次单轮观测；其中两个区间共12个内部点单轮观测、8个端点观测，另2个Eh校准。两轮qs均明显偏离2.5，保留反解正号检查。线性rho插值的Y最大绝对残差约1.61e-16；其他对数变体及上下/最近节点规则在每个内部点均与实测相差超过1e-8。候选最大残差详见analysis.json。双齿轮测量一致，原项目SHA一致，未构建/部署产品。

首次测量脚本的PowerShell数组展开组织错误、随后数据库自动回填导致的诊断输出均未作为有效结果。外部D:/Workspace/iso6336_review/kiss_table4_dec16/保留过程和main-candidates.json；最终有效数据仅为11组实际快照及其独立分析，evidence.json列出哈希。Git只保存本轮审查记录与上述测量/分析证据，保留原有工作树修改。
