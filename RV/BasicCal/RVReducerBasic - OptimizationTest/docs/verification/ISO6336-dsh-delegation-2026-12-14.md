# DeepSeek Harness委派接续（2026-12-14）

**最新状态：headless已恢复并完成4项实际任务，经主负责人审查/复跑。默认宿主MCP仍缓存旧入口，本轮用显式CLI和官方并行调度绕过。下列启动/凭据失败是历史阶段，以末尾恢复记录为准。**

用户明确授权从现在起使用DeepSeek Harness子代理，替代此前禁止子代理的限制。主负责人保留规划、标准判断、任务拆分、实际改动审查、最终验收及统一Git提交；子代理不能自行提交。独立任务可并行，同文件修改串行。继续只核现有实现，不新增情景、分类/插值算法或连续公差搜索，NC14暂缓和YDT保留不变。

## 已做的真实调用及问题

三个MCP接口均已暴露。dsh_task实际提交代码追踪和独立复算两项，job分别dsh-mxn1wp18-82o-1、dsh-mxn1z8eg-82o-2；dsh_job返回两者启动失败，MODULE_NOT_FOUND且无会话，不算执行成功。

定位默认发现错误：选中Antigravity.exe；实际Harness为D:/Deepseek，旧lib/desktop-cli.js入口在新版不存在。显式新版CLI D:/Deepseek/resources/runtime/cli/bin/dsh.cmd以--version校验成功，版本0.3.0-rc.1。没有改全局MCP配置、安装包或产品文件。

随后通过官方bridge/lib/mcp.js的callParallel模块、仅当前进程设置显式CLI重新并行派出两项；job=dsh-mxn27x2y-u24-1。dsh_job已实际从运行记录读回，两个会话均建立但报MISSING_CREDENTIAL：deepseek-official路由缺DEEPSEEK_API_KEY。当前启动环境无该变量，.dsh/.env不存在。只核是否存在，不读取/展示密钥。两个子代理尚未执行代码检查或复算，没有可采信的报告或实际改动。

## 分工与边界

|负责人|任务|允许写入|
|---|---|---|
|主负责人|核6336-3:2019表4/式75-83原页，决定指标/曲线适用性，审查改动和复算、验收、提交|本项目既有授权范围|
|DeepSeek代码追踪|Get_YdeltarefT各材料枚举/阈值/指标，原生数组、InvGearInput及WPF字段传递，St类别入口是否存在|tests/ISO6336ExistingCodeAudit/dsh_table4_review的报告/JSON|
|DeepSeek独立复算|表4字面锚点、不同sigmaS/02条件诊断、St式78/79；显式有限性及已有观察DLL调用|tests/ISO6336ExistingCodeAudit/dsh_table4_numeric的脚本/结果/报告|

每项完整提示含实际仓库D:/Workspace/softdevelop/RV/BasicCal/RVReducerBasic - OptimizationTest、源883120d/产品9281592、背景/历史修复、标准原件和PDF41–42（印刷33–34）及条款、源码、枚举、允许范围和验收标准。任务提示及入口诊断保存在D:/Workspace/iso6336_review/table4_dsh_dec14/delegation.json、tool-check.json、started.json、last-status.json。

主负责人已实际查看表4和静态式78/79原图：同类可插值不等于必须新建插值算法，St两曲线有不同前提，qs2.5或YS2的归一化点不证明指标/曲线选择正确。子代理未执行，F03仍待核，不能把派出或建立会话算完成。

## 当时恢复条件（历史）

需先在Harness本机模型/凭据配置中为headless的deepseek-official路由提供有效凭据，或在受控启动环境配置对应变量。不要将密钥发到聊天，不写入仓库/提示或证据。恢复后按保存的任务边界重派，并由主负责人审查原文、实际文件和算术。默认MCP启动配置仍与新版不兼容；本次仅显式CLI绕过，未声称全局MCP已修好。

工具接入问题与17项NC/RC分开统计：原问题仍11项未关闭，没有新增产品缺陷或部署。原安装哈希保持。原logs/保留。


## 恢复后实际工作及主审（最新）

job=dsh-mxn4pnuy-mzc-1两项代码/数字成功，job=dsh-mxn4zppf-uc4-1两项最小补丁/回归生成成功；没有复制/读取密钥，没有再因hasCredential或.env为空判失败。主负责人审查原文、实际文件，复跑272调用并作5点Decimal抽查，修正报告对局部应力限制的扩大表述；又移除代理测试的NaN相等逻辑。发现工具默认材料编号错误，经独立复现及影响说明后局部修复，主负责人统一提交0655920、备份原位更新和安装验收。详见[主审记录](ISO6336-table4-st-review-2026-12-14.md)。原始代理报告及修订证据均在table4_dsh_dec14/retry，不能把DSH自身成功状态直接当标准验收。
