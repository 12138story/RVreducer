# NC-12/13：角度单位与输出索引契约更正

2026-12-14，接续34358c3；更正提交b7c5a05。仅修改RvCalc接口注册表/说明与专项验证，不修改原生/托管计算算法，不重建产品DLL。

## 核对后的契约

|接口/调用方式|输入|输出|
|---|---|---|
|原始CalInvGearStress2或Runner arrays数组|in[63]/[64]为rad，原始数组不自动转换|out[10]/[11]/[12]为度|
|Runner的pressureAngle/helixAngle语义参数|用户提供度，Runner按注册表deg2rad写槽位|输出值直接来自DLL，不再转换|
|原始/Runner CalGeometry|in[63]/[64]为度，DLL临时乘Degree后恢复|out[0]/[3]为rad，原注册表误标度|

两导出布局相近不代表角度单位可互换。InvGearInput.ToArray本身也将其度参数转换为弧度，不能再手动重复转换。原始数组上再覆盖语义角度参数时，只覆盖的语义值按deg2rad转换一次。

CalInvGearStress2每轮142字段的out[9]实际是轴向模数m_x=mt/tan(beta)=mn/sin(beta)，单位mm，直齿极限可能无穷，原注册表将其写作变位系数x错误。out[14]实际为sigmax=x1+x2，是两轮变位系数之和，并非单轮x；第二行相应位置为151/156。单轮名义x输入在in[4]/in[35]，本接口未在上述槽位独立导出单轮x。

**更正此前复核表述**：原只读报告/承接记录写“x在out[14]”不准确，本项按实际源码和不对称变位输入纠正为“Σx在out[14]”。原报告快照不改，修订另追加。本次未逐项验收注册表其余全部字段。

## 修改范围

RvCalc/interface-registry.json明确应力语义层与原始数组的转换边界，修正几何输出角单位、out9名称/单位，并描述已有out14的变位和；不新增DLL导出或计算功能。RvCalc/README.md同步契约表。其余转换标志、模板、公式保持。

## 实际调用验证

tests/ISO6336InterfaceContract直接编译当前实际RvCalc源文件，用真实RvCalcRunner/DynamicDllCaller加载当前安装DLL。四组alpha_n=20°、beta=10/15/20/25°，z1/z2=40/80、mn4、x1/x2=.1/.2，中心距按渐开线函数独立反求，所有参与输出有限。

每组比较Runner语义度参数、Runner原始弧度数组和几何导出，共12次调用：前两者284项强度输出在1e-9相对/绝对混合容差一致；几何角输出与独立at/aw参考一致；强度角为度；m_x与mn/sin(beta)一致；两个out14均=.3，并非任一单轮x。注册表单位和结果名称也检查通过。这是接口转换/索引证据，不是四个完整工程强度标准验收。

另以ctypes直接执行两导出，4组共8次确认输入缓冲区返回时逐项恢复/保持且输出有限。初选alpha25°的探索输入触发既有YS拒绝，已保存exploratory-cases.json并排除，未将NaN相等算通过。测试项目构建0警告、0错误。

## 原位配置同步

确认程序关闭后备份原程序RvCalc/interface-registry.json，核对旧文件与前版源码只差换行、JSON语义相同，临时复制再替换。配置SHA256=256907e9275c1ccd165c06e5606bd66ac027718997309d75ba89d20805d1a520；旧配置dd4656b7b269532d7a51ff0150f4f6b8d37c9658186108f681051d7c401fd310。使用实际安装配置重跑12次工具调用通过。

原生DLL仍7652cb533b68606c90fa7eed94ae640aeeecf79017dd0484a5ad76d2f6ed9d9c，托管仍aecfe0c0553e98f3b6ba888e8b08272b297cc9001ea9c3671d8e3c8382006f04；无DLL部署。应用会缓存Runner，本次关闭状态替换后下次启动加载新配置，未声称在已打开GUI内完成端到端交互验收。

证据D:/Workspace/iso6336_review/interface_dec14/含cases.json、verified.json、installed.json、input-preservation.json、构建日志及deployment.json；原配置在original-app-backup/。回退先关闭程序，将备份配置临时复制替换到清单目标，校验backup_sha256，不必回退计算DLL。[证据索引](ISO6336-existing-code-interface-evidence.json)。

复现：dotnet build tests/ISO6336InterfaceContract/ISO6336InterfaceContract.csproj -o <仓库外目录>；运行生成程序，依次传注册表路径、安装DLL路径、cases.json及结果JSON。只读取/调用现有接口，不新增算法。

## 当前结论与接续

NC-12/13在上述单位、索引及工具路径范围闭环；剩余完整字段映射、材料/因子分段、失败状态和界面集成仍待核。下一项回到现有圆角敏感系数的中间强度与sigma_s/sigma_02字段口径。NC-14暂缓、YDT保留折减/未验收不变。简报已立即同步。
