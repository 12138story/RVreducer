# ISO 6336-1:2019 方法B分支回归

依据本机标准原页核验6.2.6、6.3、6.5.3–6.5.7、表8、8.3.6.2及9.3.2低载荷修正。标准PDF在用户桌面`机械设计ISO/`，不复制进入仓库。

- 1764组独立跑合函数检查：14种材料代码、2个极限应力、9个偏差点、7个速度点，含5/10 m/s及40/80 μm限值邻域。
- 1782组方法B分支检查：9个总重合度×11个转速比×18种输入组合。包括材料组合、同材料类别不同强度、Kγ/KA、低载荷、非对称齿顶/齿根修形、未给出数值修形、精度6级及以上、Kv上下界。
- 15组低载荷案例经公开`CalInvGearStress2`完整运行；c′由输入几何独立复算，检查Kγ对100 N/mm阈值的影响。
- 公开材料映射核对两轮材料代码、σHlim、弹性模量、密度，防止大轮误用小轮数组。
- 指定`--product`时，比较15组完整输出和产品DLL全部284项逐项相同，并比较4组例1全部284项产品/探针输出及两轮各6项独立应力参考值。

观测工程由真实产品vcxproj生成，所有产品源文件保持原样，追加观测导出。`bridge.cpp`通过显式模板实例化取得私有成员指针，调用真正的`CalDynamicFactorKV`；避免MSVC下改private访问声明导致链接符号不一致。不会复制或重写产品算法。

```powershell
python tests/ISO6336MethodBRegression/prepare.py D:/Workspace/iso6336_review/method_b/reproduce
& 'C:/Program Files/Microsoft Visual Studio/2022/Professional/MSBuild/Current/Bin/MSBuild.exe' D:/Workspace/iso6336_review/method_b/reproduce/MethodBProbe.vcxproj /p:Configuration=Debug /p:Platform=x64 /p:TargetName=MethodBProbe /p:OutDir=D:/Workspace/iso6336_review/method_b/reproduce/bin/ /p:IntDir=D:/Workspace/iso6336_review/method_b/reproduce/obj/ /m
python tests/ISO6336MethodBRegression/run.py D:/Workspace/iso6336_review/method_b/reproduce/bin/MethodBProbe.dll --product RVReducerDesignApp/bin/Debug/net8.0-windows/RVReducerBasic.dll --output D:/Workspace/iso6336_review/method_b/reproduce/results.json --dependency-dir RVAutoTest/bin/Debug/net8.0-windows --dependency-dir 'C:/Program Files (x86)/Intel/oneAPI/mkl/2026.1/bin' --dependency-dir D:/Workspace/softdevelop/RV/mysql-8.0.37-winx64/mysql-8.0.37-winx64/bin
```

边界：1782组是公式分支的受控输入，沿用已初始化例1几何/刚度，再独立改变分支条件；**不是1782个独立完整齿轮设计**。方法B单元测试使用观测c′，其独立性由另15组完整输入刚度复算补充；不能把单元测试当作全链独立复算。无效输入、完整材料寿命/强度分支、齿向/齿间分配以及共振区方法A与界面提示尚未全部验收。未设置数值修形时使用Cay；现接口没有区分“明确指定零修形”和“未指定”，此语义边界仍需后续界面数据模型确认。

本机修复前后证据、标准页渲染、产品构建和部署备份在`D:/Workspace/iso6336_review/method_b/`。KISSsoft自动方法B比较尚未完成，不属于本回归通过项。
