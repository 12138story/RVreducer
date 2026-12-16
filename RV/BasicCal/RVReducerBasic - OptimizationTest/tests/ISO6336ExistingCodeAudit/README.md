# 现有程序核验首轮

本目录仅对已有函数复算，不给产品新增工况算法或公开接口。

- `inventory.py --output <json>`：盘点定义和既有证据状态；不是入口可达性/全部分支覆盖证明。
- `tolerance.py <真实DLL> --baseline <修改前DLL> --output <json> ...`：162组公开输入，两轮两接口648组齿厚/预加工公差检查；独立通过齿厚上下限、预加工厚度差和加工变位差复算。两接口除对应公差输出外逐项与原版比较，例1四组独立应力参考保留。q=0与非零成品公差的负预加工区间只作代数诊断，未验证为合法粗精工艺。
- `prepare.py <外部目录>`：按真实产品工程生成ExistingCodeProbe，附加`probe.cpp`观测导出，产品不增加接口。
- `bending.py <观测DLL> --output <json> ...`：2414次现有Yβ/YB/YDT公式调用（2400外齿组合+14内齿轮缘），涵盖现有取值上限和分段；4组禁止薄轮缘仅检查既有标志，不验收其外推值。单轮YDT代数一致不能通过两轮精度/修形适用性；β>25°仍需标准所述经验支持。

通用依赖：`--dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin`。MSBuild选Debug/x64并将OutDir/IntDir放仓库外。

[总表](../../docs/verification/ISO6336-existing-code-inventory.md)，[问题记录](../../docs/verification/ISO6336-existing-code-round1.md)。本机结果D:/Workspace/iso6336_review/existing_code_dec11/。

- `deep_pair.py <观测DLL> --output <json> ...`：384次两轮较差精度传递检查；重合度人工设置，仅验既有调用链，修形适用性仍单列待核。结果JSON包含errors，非空将失败。

- `life_size_surface.py`：按表3/表5/式84–90复算7000组既有因子组合；`--allow-differences`仅用于保存修改前差异。
- `notch_safety.py`：810次表4锚点/参考寿命安全系数组合；强度字段设相等，不覆盖中间强度、不同屈服/证明应力或有限寿命许用链。

- `lubricant.py <观测DLL> --baseline <旧产品DLL> --output <json> ...`：NC-04修正版常数/强度边界、ν40/ν50及速度的144次因子调用和24组公开输入；`--allow-differences`仅保存修改前证据。独立因子复算与乘子影响检查分开解释。
- `lubricant_public.py <产品DLL> --reference <已核对观测DLL> --output <json> ...`：24组双接口全输出对应，不替代公式证明。

- `work_hardening.py <观测DLL> --baseline <修前观测DLL> --stage floor|fixed --output <json> ...`：180组ZW下限/小轮动态静态赋值要求及隔离检查；旧HB幅值明确未验收，`--allow-differences --stage before`只存修前结果。
- `work_hardening_public.py <产品DLL> --reference <已核对观测DLL> --output <json> ...`：180组双接口360次产品/观测对应，不替代独立标准依据和材料适用性验证。

- `stiffness.py <观测DLL> --baseline <修前观测DLL> --output <json> ...`：NC-08表13/内齿无穷大极限复算；12几何/载荷调用＋5内齿受控代数＋5外齿对照，内齿完整强度明确未验收。
- `stiffness_public.py <产品DLL> --reference <已核对观测DLL> --output <json> ...`：仅12组内齿有限几何子集对应＋例1四组外齿完整有限输出；其余内齿非有限槽位记录为未验收，不能NaN相等算通过。

- `finite_life.py <观测DLL> --baseline <修前观测DLL> --output <json> ...`：4256次独立完整端点组合及24组公开寿命传递；`--allow-differences`仅保存修前差异。非完整工程/材料库验收。
- `finite_life_public.py <产品DLL> --reference <已核对观测DLL> --output <json> ...`：24组双接口48次全输出对应，独立公式证明由finite_life.py及标准端点依据提供。

- `contact_life.py <观测DLL> --baseline <修前观测DLL> --output <json> ...`：616次表5因子、3136次完整接触许用端点组合和64组公开输入；保留允许点蚀双斜段，受控同材料绕开暂缓硬度路径。修前使用`--allow-differences`保存证据。
- `contact_life_public.py <产品DLL> --reference <已核对观测DLL> --output <json> ...`：64组双接口128次全输出对应，独立公式依据在contact_life.py与原标准图表路线。

- `prepare.py <仓库外目录> --geometry-paths`：额外编译geometry_paths.cpp观察导出，产品接口不变。
- `geometry_paths.py <观察DLL> --product <产品DLL> --output <json> ...`：16旧基础外齿几何独立复算＋4例1及12内齿诊断；内部非有限量仅记录，绝非强度验收。
- `effective_tip.py <观察DLL> --baseline <旧产品DLL> --product <实际产品DLL> --output <json> ...`：72外齿几何×4寿命，576单轮有效齿顶/根部/应力及安全组合检查，双导出576次对应。`--allow-differences`仅保存修前证据；上游重合度/载荷及既有YR/YX等按条件输入，非完整独立工程。

- `ys_range.py <观察DLL> --baseline <旧产品DLL> --product <实际产品DLL> --output <json> ...`：40合法YS独立复算、79无效/越界拒绝契约、24公开输入中的42合法与6越界单轮传播。观察项目需`prepare.py --geometry-paths`。NaN仅验拒绝契约，不作有效应力通过；修前才用`--allow-differences`。

- `notch_proof.py <观察DLL> --baseline <旧产品DLL> --product <实际产品DLL> --output <json> ...`：式79证明应力144受控/36公开检查，表4中间强度与St分类不据此验收。
- `surface_range.py <观察DLL> --baseline <旧产品DLL> --product <实际产品DLL> --output <json> ...`：112合法/84拒绝，18公开输入；以6Ra为条件Rz，静态平台与参考/有限寿命的失效分别检查，拒绝不是有效工程通过。修前证据才用`--allow-differences`。

- `nc05_pairing.py <观察DLL> --product <安装DLL> --output <JSON> ...`：240现有输入、48互换对、当前下限/跑合/载荷系数条件复算；三候选仅敏感性假设，不证明式58取法。需prepare.py --geometry-paths，fsh/刚度是观测条件，不能当完整工程验收。

- `dsh_table4_numeric/standalone.py --output <仓库外JSON>`：DeepSeek生成、主审复核的96锚点/140当前选行条件诊断/36式78检查；不能据272次调用验收表4混合指标或St真实曲线。已纠正式79后限制的归属，原始代理产物/主审证据在table4_dsh_dec14/retry。
