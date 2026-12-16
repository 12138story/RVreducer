# ISO6336 齿向/齿间载荷分配回归

依据ISO6336-1:2019第7.5/7.6章、第8.3章，使用真实产品源文件，附加只读观测/受控分支入口；`bridge.cpp`调用原私有函数，没有复制产品计算算法。

覆盖：

- 2646组yβ/χβ：14材料代码×3个σHlim×9个偏啮量×7个速度。σHlim=250仅为公式非负边界测试，不是认可该材料输入符合6336-5。
- 975组KHβ/KFβ：972组未保证良好接触区的表12修形、材料、速度、载荷、齿宽/齿高组合；另3组接触阈值q=2及两侧邻域，包含b/h=3。
- 1920组KHα/KFα：重合度≤2/>2、材料、速度、齿形/基节偏差大小关系、补偿标志、载荷，含上下限表达式。
- 18组公开`CalInvGearStress2`完整输入：3种材料组合×3速度×2补偿状态；载荷系数与独立局部公式比较，真实产品DLL全部284输出与观测DLL相等。
- 4组例1全部输出产品/探针一致，两轮各6项应力保持独立参考。

受控测试共享初始化几何/刚度；18组完整输入的局部参考也以观测刚度、Kv等上游量作为条件，不是全链独立复算。普通外啮合、非良好接触区是本轮主要范围；良好接触区、ISO1328-1螺旋线倾斜偏差来源、Zε上游定义、双斜齿/行星柔性、无效输入和界面提示未验收。

```powershell
python tests/ISO6336LoadDistributionRegression/prepare.py D:/Workspace/iso6336_review/load_factors/reproduce
& 'C:/Program Files/Microsoft Visual Studio/2022/Professional/MSBuild/Current/Bin/MSBuild.exe' D:/Workspace/iso6336_review/load_factors/reproduce/LoadDistributionProbe.vcxproj /p:Configuration=Debug /p:Platform=x64 /p:TargetName=LoadDistributionProbe /p:OutDir=D:/Workspace/iso6336_review/load_factors/reproduce/bin/ /p:IntDir=D:/Workspace/iso6336_review/load_factors/reproduce/obj/ /m
python tests/ISO6336LoadDistributionRegression/run.py D:/Workspace/iso6336_review/load_factors/reproduce/bin/LoadDistributionProbe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/load_factors/reproduce/results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

原程序问题、条款和前后证据见[逐项记录](../../docs/verification/ISO6336-load-distribution-change-record.md)。本机详细结果在`D:/Workspace/iso6336_review/load_factors/`；`installed.json`为最终安装后结果。

后续更新：最小偏啮量和Zε一致性实现已继续核验，见[后续记录](../../docs/verification/ISO6336-favorable-contact-change-record.md)。两轮偏差输入配对仍是条件约定，不能据此扩大本轮的全面合规结论。
