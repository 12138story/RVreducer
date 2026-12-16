# 2026-12-10 ZB/ZD与有效啮合边界核验

接续d4de1fa。882组有效外啮合ZB/ZD受控公式检查一致，未修改其数值算法。公开几何扫描发现ZJ外啮合边界把负滚动坐标平方反射，导致有效齿顶、齿根、长度和εα错误；改为两轮可用渐开线区间求交。空区间/无效边界返回NaN，9组局部失败契约检查通过。

274组公开输入的有效几何通过；其中82组满足本轮6.3条件的ZB/ZD和两轮接触应力通过，90组低重合度、90组根部限制、12组高重合度单列未验收。几何修复不等于根切工况接触因子已验收；内啮合和旧普通几何入口未改。

详见[问题与修改依据](../verification/ISO6336-contact-factor-change-record.md)，复现入口tests/ISO6336ContactFactorRegression。本机证据`D:/Workspace/iso6336_review/contact_factors/`，最终结果installed.json。前轮全部回归及例1四组通过。原程序DLL/PDB已备份原位更新，部署清单deployment.json；新DLL SHA256=a2fc4671ece6571ecdd5a986417403c1ae35a0851bde2b5a4d89675b3e51095d。

后续优先补根部限制/根切适用性、εα>2算法或结果状态提示；再核验节点外接触点、内啮合、非有限测量点和界面N/A，随后齿根强度与材料寿命。良好接触区两轮偏差约定、KISSsoft自动Kv和完整ISO6336合规仍未完成。

最终复核补充：部署后原目录DLL/PDB又有变化，未覆盖后续文件。当前DLL哈希33b9798b8be3508d0fe8bf7457c036e89afc53ff43fc703cd9092a27ecf1da5e，已快照并对当前程序重跑本轮274组公开输入和例1，均通过。见current-app-observation.json及current-app-verified.json；deployment.json和installed.json保留为先前部署的历史记录，不是当前文件哈希。构建来源未确认、二进制不完全相同，不能由已覆盖输出一致推断全程序等价。
