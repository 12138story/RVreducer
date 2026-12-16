# ZB/ZD 现有算法补核

主负责人最终验收说明见 [report.md](report.md)。仅检查ISO表达；42组声明输入，30组条件内公式验收，12组保留，未修改产品。

运行 `./run_audit.ps1`。依赖仓库原始算例、Node、PowerShell及报告列出的既有DLL。脚本不会构建或部署。

- prepare_cases.mjs：生成42组完整原始输入。
- observe.ps1：读取既有DLL输出。
- recompute_and_verify.mjs：独立复算及源码映射检查，排除非有限公共输出而不计为通过。
- cases.json / observations_*.json / results.json：最终输入、观测及逐例结论。

初稿额外的非声明枚举值检查已剔除。可选直接导出草稿未采用、不属于验收代码。
