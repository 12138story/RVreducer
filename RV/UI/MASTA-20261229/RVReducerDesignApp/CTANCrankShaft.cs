using Mysqlx.Crud;
using Mysqlx.Session;
using RVReducerDesignApp.TANUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using WPFBearings;
using Microsoft.VisualBasic; // 用于 InputBox，项目需引用 Microsoft.VisualBasic
//曲轴
namespace RVReducerDesignApp
{

    public class CTANCrankShaft : CTANBasicContentPageObj
    {
        //参数输入页面
        public CTANGirderPage mShaftDesignPage = new CTANGirderPage();
        public Frame mFrameForShaftDesignPage = new Frame();

        //参数输出页面
        public UILIneChart mLineChartPage = new UILIneChart();
        public Frame mFrameForLIneChartPage = new Frame();
        //3D测试页面
        public Test3DPage m3DTestPage = new Test3DPage();
        public Frame mFrameForPage = new Frame();

        // 添加公共属性暴露目标Frame
        public Frame Target3DFrame => mFrameForPage;

        // 新增父级系统引用
        public CTANCrankShaftSystem ParentCrankShaftSystem { get; set; }

        /// <summary>最近一次曲轴系计算失败/无效原因（只读，由所属 CTANCrankShaftSystem 的原始计算入口更新）。</summary>
        public string LastCalculationInvalidReason => ParentCrankShaftSystem?.LastCalculationInvalidReason ?? string.Empty;
        /// <summary>最近一次曲轴系计算是否完成原生计算并生成有效应力曲线（只读）。</summary>
        public bool LastCalculationSucceeded => ParentCrankShaftSystem?.LastCalculationSucceeded ?? false;

        public static string[] mInputParaText = new string[]{"曲轴数目","根"};
        private static string[] mCrankShaftParaText = new string[]{
            "偏心量", "mm",
            "相位角", "°",
        };

        //我的定义
        public CTANRVSet mBelongedSet;//所属的RV减速器
        public double[] mShaftDirect = new double[3] { 0, 0, 1 };
        public double[] mShaftMat = new double[2] { 2.1 * Math.Pow(10, 8), 0.3 };

        //分割数据，前10个用于存储基本数据
        //0-节点数，也用于输出计算结果，总计算结果数据=6*节点数，（最开始为各个节点位移）
        //1-IntShaftRCDataCountIndex-截面类型对应的数据长度起始索引,在mIntDivisionIndexList数组中
        //2-IntShaftTypeInIntStartIndex-轴各轴段截面类型起始索引,在mIntDivisionIndexList数组中
        //3-IntCoorStartInIntListIndex-节点坐标起始索引,在mInputDoubleDataStorage数组中
        //4-IntShaftDirectStartInIntListIndex-轴指向起始索引,在mInputDoubleDataStorage数组中
        //5-IntShaftMatStartInIntListIndex-截面材料参数索引，目前只定义一种材料,在mInputDoubleDataStorage数组中
        //6-IntSecRealConstStartInIntListIndex- 实际截面实常数起始索引,在mInputDoubleDataStorage数组中
        public int[] mIntDivisionIndexList;//分割数据，包含轴的截面类型数据,前面10个为基本指向数据，0-节点数，1-截面类型对应的数据长度起始索引，2-轴各轴段截面类型起始索引
        public double[] mInputDoubleDataStorage;

        public int IntShaftRCDataCountIndex = 1;//轴截面类型对应实常数数据量在mIntDivisionIndexList的起始索引所在偏移量。
        public int IntShaftTypeInIntStartIndex = 2;//实际轴截面类型列表在mIntDivisionIndexList的起始索引所在偏移量。
        public int IntCoorStartInIntListIndex = 3;//节点坐标起始索引,在int形数组
        public int IntShaftDirectStartInIntListIndex = 4;//轴指向起始索引
        public int IntShaftMatStartInIntListIndex = 5;//截面材料参数索引，目前只定义一种材料
        public int IntSecRealConstStartInIntListIndex = 6;//实际截面实常数起始索引

        //int IntOutputDataStartInIntListIndex = 7;//输出数据计数开始，输出数据
        //List<double> mNodeList = new List<double>();


        //存储截面类型和数据长度的数组
        //0-代表为输入极为实际常数，数据量4;
        //1-输入为圆，数据量1;
        //2-输入为偏心圆，数据量4;
        public static int[] mSecTypeToRCDataList = new int []{ 4,1,4};
        public CTANCrankShaft()
        {
            mTreeViewItem.Name = "曲轴";
            mTreeViewItem.Header = "曲轴";
            SetInputPage_ZhouJie();
            mDataStorageDict.SetDataStorageDictionary(0, 2, mInputParaText.Count() / 2, mInputParaText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mCrankShaftParaText.Count() / 2, mCrankShaftParaText);
            mDataStorageDict["曲轴数目"].Value = 3;         
        }
        //设定输入页面
        void SetInputPage()
        {
            //CTANBasicFunction.CreatObjectList(1, out mInputGridList);
            //mInputPageGrid.SetGridRowAndColumn(2, 1);
            //mInputGridList[0].SetGridRowAndColumn(1, 3);
            ////添加按钮
            //CTANButton tmpButton = new CTANButton("测试曲轴");
            //tmpButton.AddClickEvent(TestShaftButton_Click);
            //mInputGridList[0].AssignControlToGrid(0, 1, tmpButton);            
            //tmpButton = new CTANButton("设计曲轴");
            //tmpButton.AddClickEvent(DesignShaftButton_Click);
            //mInputGridList[0].AssignControlToGrid(0, 2, tmpButton);
            //mInputPageGrid.SetGridRowAndColumn(2, 0);
            //Frame tmpframe = new Frame();
            //tmpframe.Content = mShaftDesignPage;
            //mInputPageGrid.AssignControlToGrid(0, 0, tmpframe);
            //mInputPageGrid.AssignControlToGrid(1, 0, mInputGridList[0]);

        }
        void SetInputPage_ZhouJie()
        {
            mShaftDesignPage.ParentCrankShaft = this;
            mFrameForShaftDesignPage.Content = mShaftDesignPage;
            mInputPageGrid.Children.Add(mFrameForShaftDesignPage);

            mFrameForPage.Content = m3DTestPage;
            m3DPageGrid.Children.Add(mFrameForPage);       
            
            mFrameForLIneChartPage.Content = mLineChartPage;
            mOutputPageGrid.Children.Add(mFrameForLIneChartPage);
        }
        // 曲轴与所属曲轴系共用原 CalCrankShaftSystem2 计算入口。
        public override void CalPageData()
        {
            if (ParentCrankShaftSystem != null)
                ParentCrankShaftSystem.CalPageData();
        }
        /// <summary>
        /// 基于原始轴段显式校验当前原生应力计算的输入合同。
        /// 原 C++ 仅支持实心、非锥形、非原始偏心圆截面的通轴；拆分后的 AxisSections 偏心允许，
        /// 但必须确保原始 OriginalAxisSections 本身满足该限制，不能把孔/锥形/偏心静默当实心。
        /// </summary>
        internal static string ValidateNativeOriginalSections(
            Shaft? shaft,
            out List<DrawAxisDimension> sourceSections,
            out double totalLength)
        {
            sourceSections = new List<DrawAxisDimension>();
            totalLength = 0;
            if (shaft == null)
                return "尚未设计曲轴：请先设计曲轴或完成轴推荐装配。";
            List<DrawAxisDimension>? originalSections = shaft.OriginalAxisSections;
            if (originalSections == null || originalSections.Count == 0)
                return "曲轴缺少原始轴段数据，无法进行应力计算。";

            double accumulated = 0;
            for (int i = 0; i < originalSections.Count; i++)
            {
                DrawAxisDimension? section = originalSections[i];
                int index = i + 1;
                if (section == null)
                    return "第 " + index + " 段原始轴段为空，无法进行应力计算。";
                double width = section.BaseWidth;
                if (!double.IsFinite(width) || width <= 0)
                    return "第 " + index + " 段轴段长度非法（必须为有限正数），无法进行应力计算。";
                double outerDiameter = section.BaseOuterDiameter;
                if (!double.IsFinite(outerDiameter) || outerDiameter <= 0)
                    return "第 " + index + " 段轴段外径非法（必须为有限正数），无法进行应力计算。";
                double innerDiameter = section.BaseInnerDiameter;
                if (!double.IsFinite(innerDiameter) || innerDiameter < 0)
                    return "第 " + index + " 段轴段内径非法（必须为有限非负数），无法进行应力计算。";
                if (innerDiameter >= outerDiameter)
                    return "第 " + index + " 段轴段内径不小于外径，几何非法，无法进行应力计算。";
                if (innerDiameter > 0)
                    return "第 " + index + " 段轴段含内孔（内径 "
                        + innerDiameter.ToString("G", System.Globalization.CultureInfo.InvariantCulture)
                        + "），目前仅支持实心直轴截面（可分段），不能按实心轴计算。";
                if (section.IsInnerTapered || section.IsOuterTapered)
                    return "第 " + index + " 段轴段为锥形截面，目前仅支持实心直轴截面（可分段），不能按实心轴计算。";
                if (section.IsPeccentricshaft || section.SectionType == 2)
                    return "第 " + index + " 段轴段为偏心圆截面，目前仅支持实心直轴截面（可分段），不能按实心轴计算。";
                if (section.SectionType != 1)
                    return "第 " + index + " 段轴段截面类型不支持，目前仅支持实心直轴截面（可分段）。";
                accumulated += width;
                if (!double.IsFinite(accumulated) || accumulated <= 0)
                    return "第 " + index + " 段轴段累计长度非法，无法进行应力计算。";
            }
            sourceSections = originalSections;
            totalLength = accumulated;
            return string.Empty;
        }
        //将数据更新到mIntDivisionIndexList和mInputDoubleDataStorage
        public void UpdateClassInputData()
        {
            // 核心修改：为了保证底层应力计算正确，必须使用原始未分割的轴段（OriginalAxisSections）
            // 如果使用被齿轮或轴承切割并含有偏心段的 AxisSections，会导致底层节点数暴增且受力分析完全错乱！
            Shaft? currentShaft = mShaftDesignPage?.currentShaft;
            string sectionError = ValidateNativeOriginalSections(currentShaft, out List<DrawAxisDimension> sourceAxisSections, out _);
            if (!string.IsNullOrEmpty(sectionError))
                throw new InvalidOperationException(sectionError);

            //const int IntNodeCountStartInIntListIndex = 0;//mDivisionIndexList 序列，0-节点数起始
            //int IntCoorStartInIntListIndex = 1;//mDivisionIndexList 序列，1-节点坐标起始索引
            //int IntShaftDirectStartInIntListIndex = 2;//mDivisionIndexList 序列，2-轴指向起始索引
            //int IntShaftMatStartInIntListIndex = 3;//mDivisionIndexList 序列，3-截面材料参数索引，目前只定义一种材料
            //int IntShaftSecTypeStartInIntListIndex = 4;//mDivisionIndexList 序列，3-截面类型起始索引
            //int IntSecRealConstStartInIntListIndex = 5;//mDivisionIndexList 序列，4-截面实常数起始索引
            //List<double> testData= new List<double>();//轴的所有数据
            int tmpShaftSecCount = sourceAxisSections.Count();
            int tmpStartIndex = 0;
            //申请整形输入数组空间
            mIntDivisionIndexList = new int[10 + mSecTypeToRCDataList.Length + tmpShaftSecCount];
            //整形数据转换
            //写入节点数
            mIntDivisionIndexList[0] = tmpShaftSecCount + 1;//节点数           
            //写入截面类型对应的数据长度
            mIntDivisionIndexList[IntShaftRCDataCountIndex] = 10;//1-截面类型对应的数据长度起始索引
            tmpStartIndex = mIntDivisionIndexList[1];
            Array.Copy(mSecTypeToRCDataList, 0, mIntDivisionIndexList, tmpStartIndex, mSecTypeToRCDataList.Length);
            //写入实际轴的截面类型
            mIntDivisionIndexList[IntShaftTypeInIntStartIndex] = mIntDivisionIndexList[1] + mSecTypeToRCDataList.Length;//2-轴各轴段截面类型起始索引
            tmpStartIndex = mIntDivisionIndexList[2];
            for (int i = 0; i < tmpShaftSecCount; i++)
            {
                //mIntDivisionIndexList[tmpStartIndex + i] = sourceAxisSections[i].GetSectionType();
                
                mIntDivisionIndexList[tmpStartIndex + i] = 1;// 修复数组错位Bug：强制按照通轴(Type 1)计算，避免 C++ 误读 SectionType=2 导致读取越界乱码
            }
            //双精度数据转换
            //写入节点坐标
            tmpStartIndex = 0;
            mIntDivisionIndexList[IntCoorStartInIntListIndex] = tmpStartIndex;
            //写入轴的基础数据
            List<double> tmpData = new List<double>();//轴的所有数据临时存储
            tmpData.Add(0);//轴段起点偏移基准面的值
            tmpStartIndex++;
            double accumulatedLength = 0;
            for (int i = 0; i < tmpShaftSecCount; i++)
            {
                // 节点坐标基于原始轴段的 BaseWidth 累计生成，不改写原始 CurrentLength/坐标元数据
                accumulatedLength += sourceAxisSections[i].BaseWidth;
                tmpData.Add(accumulatedLength);
                tmpStartIndex++;
            }
            //写入轴向指向
            mIntDivisionIndexList[IntShaftDirectStartInIntListIndex] = tmpStartIndex;
            for (int i = 0; i < mShaftDirect.Length; i++)
            {
                tmpData.Add(mShaftDirect[i]);
                tmpStartIndex++;
            }
            //写入材料参数
            mIntDivisionIndexList[IntShaftMatStartInIntListIndex] = tmpStartIndex;
            for (int i = 0; i < mShaftMat.Length; i++)
            {
                tmpData.Add(mShaftMat[i]);
                tmpStartIndex++;
            }
            //写入截面实常数参数
            mIntDivisionIndexList[IntSecRealConstStartInIntListIndex] = tmpStartIndex;
            for (int i = 0; i < tmpShaftSecCount; i++)
            {
                // 此处必须使用 sourceAxisSections
                PushSecRCDataToList(sourceAxisSections[i], tmpData);
                tmpStartIndex++;
            }
            mInputDoubleDataStorage = tmpData.ToArray();
        }
        //各个数据长度
        public int GetInputDataLength()
        {
            return CTANBasicFunction.GetDataListLength(mInputDoubleDataStorage);
        }
        public int GetOutputDataLength()
        {
            if (mIntDivisionIndexList == null)
            {
                return 0;
            }
            else
            {
                return mIntDivisionIndexList[0] * 6;
            }
        }
        public int GetDivisionDataLength()
        {
            return CTANBasicFunction.GetDataListLength(mIntDivisionIndexList);
        }
        private void PushSecRCDataToList(DrawAxisDimension InAxisSec, List<double> OutListData)
        {
            // 无论实际轴是否有偏心，这里统一作为标准通轴(Type=1)传入1个外径参数，防止与 DLL 期望长度不匹配
            OutListData.Add(InAxisSec.BaseOuterDiameter);
            //int secType = InAxisSec.GetSectionType();
            //if (secType == 1)
            //{
            //    // 类型 1：普通圆，对应 1 个数据（外径）
            //    OutListData.Add(InAxisSec.BaseOuterDiameter);
            //}
            //else if (secType == 2)
            //{
            //    // 类型 2：偏心圆，必须严格对应 4 个数据！
            //    // 请根据你 C++ 底层 `DefineOrginGeometry` 的解析顺序传入，通常是外径、内径、偏心量、相位等
            //    OutListData.Add(InAxisSec.BaseOuterDiameter);
            //    OutListData.Add(InAxisSec.BaseInnerDiameter);
            //    OutListData.Add(InAxisSec.EccentricDiameter); // 偏心量
            //    OutListData.Add(InAxisSec.Phase);             // 相位角
            //}
            //else if (secType == 0)
            //{
            //    // 如果有类型 0，也要补全 4 个数据
            //    OutListData.Add(InAxisSec.BaseOuterDiameter);
            //    OutListData.Add(0);
            //    OutListData.Add(0);
            //    OutListData.Add(0);
            //}
        }
        public override void  UpdateDllInputDoubleList(int InStartIndex, double[] IODllInputData)
        {            
            mInputDoubleDataStorage.CopyTo(IODllInputData, InStartIndex);
        }
    }

    public class CTANCrankShaftSystem : CTANBasicContentPageObj
    {
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "CalCrankShaft", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern unsafe void CalCrankShaft(ref int IOStartIndex, ref double pInputData, ref double pOutPara);

        public CTANCrankShaft mCrankShaft=new CTANCrankShaft();
        public List<CTANBearing> mBearingList=new List<CTANBearing>();
        public CTANRVSet mBelongedSet;//所属的RV减速器
        internal const int ShaftEndSideUnspecified = 0;
        internal const int ShaftEndSideLeft = 1;
        internal const int ShaftEndSideRight = 2;

        /// <summary>
        /// 判断支承是否属于可从整轴应力分析中排除的显式备用支承：
        /// 必须是普通曲轴支承（非固定主模型页、非摆线轮滚针支承）、显式标记备用，
        /// 且当前未装配（无 CanvasGraphic）。已装配或仍有图形的支承不得按备用排除。
        /// </summary>
        internal static bool IsReserveShaftSupportExcluded(CTANBearing? support, CTANRVSet? root)
        {
            if (support == null)
                return false;
            if (support is CTANSlewingBearing)
                return false;
            if (!support.IsShaftReserve)
                return false;
            if (support.CanvasGraphic != null)
                return false;
            if (ShaftAssemblyLinks.IsFixedMainModelPage(support, root))
                return false;
            return true;
        }

        /// <summary>
        /// 当前参与整轴应力计算、原生输入数组及快照的有效支承（保持原列表顺序）。
        /// 仅排除显式备用且未装配的普通支承；空引用、未装配非备用等仍保留并由既有预检拦截。
        /// </summary>
        internal List<CTANBearing> ActiveShaftSupports()
        {
            List<CTANBearing> active = new List<CTANBearing>();
            if (mBearingList == null)
                return active;
            CTANRVSet? root = mBelongedSet;
            foreach (CTANBearing support in mBearingList)
            {
                if (support != null && IsReserveShaftSupportExcluded(support, root))
                    continue;
                active.Add(support);
            }
            return active;
        }

        /// <summary>
        /// 创建指定端（1=左端，2=右端）的新端支承：唯一可读名、唯一稳定保存键、圆锥滚子默认，
        /// 不覆盖或复用既有支承。
        /// </summary>
        internal CTANBearing CreateEndSupport(int side)
        {
            if (side != ShaftEndSideLeft && side != ShaftEndSideRight)
                throw new ArgumentOutOfRangeException(nameof(side), "支承端别必须为左端(1)或右端(2)。");

            string roleBaseName = side == ShaftEndSideLeft ? "左端支承" : "右端支承";
            List<CTANBasicContentPageObj> existingPages = EnumerateExistingSupportIdentityPages();
            string displayName = CreateUniqueSupportDisplayName(roleBaseName, existingPages);
            string dataKey = CreateUniqueSupportDataKey(roleBaseName, existingPages);

            CTANBearing support = new CTANBearing();
            support.mTreeViewItem.Header = displayName;
            support.mTreeViewItem.Name = displayName;
            support.mDataKey = dataKey;
            support.mBelongedSet = mBelongedSet;
            support.ShaftEndRole = side;
            support.IsShaftReserve = false;
            if (support.mDataStorageDict != null)
            {
                if (support.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? typeEntry) && typeEntry != null)
                    typeEntry.Value = CTANBearing.TaperedRollerBearing;
                if (support.mDataStorageDict.TryGetValue("轴承", out CTANDouble? innerTypeEntry) && innerTypeEntry != null)
                    innerTypeEntry.Value = CTANBearing.TaperedRollerBearing;
            }
            if (mBearingList == null)
                mBearingList = new List<CTANBearing>();
            mBearingList.Add(support);
            mTreeViewItem.Items.Add(support.mTreeViewItem);
            mBearingCount = mBearingList.Count;
            ShaftAssemblyLinks.EnsureRegistered(support, this);
            return support;
        }

        private List<CTANBasicContentPageObj> EnumerateExistingSupportIdentityPages()
        {
            List<CTANBasicContentPageObj> pages = new List<CTANBasicContentPageObj>();
            HashSet<CTANBasicContentPageObj> seen = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);
            void Add(CTANBasicContentPageObj? page)
            {
                if (page != null && seen.Add(page))
                    pages.Add(page);
            }
            void AddTree(TreeViewItem? item)
            {
                if (item == null)
                    return;
                if (item.DataContext is CTANBasicContentPageObj page)
                    Add(page);
                foreach (object child in item.Items)
                {
                    if (child is TreeViewItem childItem)
                        AddTree(childItem);
                }
            }

            Add(mCrankShaft);
            if (mBelongedSet != null)
            {
                Add(mBelongedSet);
                Add(mBelongedSet.mInvGearPair);
                Add(mBelongedSet.mCycloidGearPair);
                Add(mBelongedSet.mMainBearing);
                Add(mBelongedSet.mSetGearContentDrawer);
                Add(mBelongedSet.mSetShaftContentDrawer);
                AddTree(mBelongedSet.mTreeViewItem);
            }
            AddTree(mTreeViewItem);
            if (mBearingList != null)
            {
                foreach (CTANBearing bearing in mBearingList)
                    Add(bearing);
            }
            if (mCrankShaftSystemCycloidPinionList != null)
            {
                foreach (CTANCycloidPinion pinion in mCrankShaftSystemCycloidPinionList)
                    Add(pinion);
            }
            if (mCrankShaftSystemSlewingBearingList != null)
            {
                foreach (CTANSlewingBearing bearing in mCrankShaftSystemSlewingBearingList)
                    Add(bearing);
            }
            if (mCrankShaftSystemGearList != null)
            {
                foreach (CTANInvGear gear in mCrankShaftSystemGearList)
                    Add(gear);
            }
            return pages;
        }

        private static bool SupportDisplayNameExists(string? candidate, IEnumerable<CTANBasicContentPageObj> pages)
        {
            if (string.IsNullOrWhiteSpace(candidate))
                return false;
            foreach (CTANBasicContentPageObj page in pages)
            {
                if (page != null
                    && string.Equals(page.mTreeViewItem?.Header?.ToString(), candidate, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool SupportDataKeyExists(string? candidate, IEnumerable<CTANBasicContentPageObj> pages)
        {
            if (string.IsNullOrWhiteSpace(candidate))
                return false;
            foreach (CTANBasicContentPageObj page in pages)
            {
                if (page == null)
                    continue;
                if (string.Equals(page.GetDataKey(), candidate, StringComparison.Ordinal)
                    || string.Equals(page.mTreeViewItem?.Header?.ToString(), candidate, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static string CreateUniqueSupportDisplayName(string baseName, IEnumerable<CTANBasicContentPageObj> pages)
        {
            if (!SupportDisplayNameExists(baseName, pages))
                return baseName;
            int suffix = 2;
            while (true)
            {
                string candidate = baseName + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!SupportDisplayNameExists(candidate, pages))
                    return candidate;
                suffix++;
            }
        }

        private static string CreateUniqueSupportDataKey(string baseKey, IEnumerable<CTANBasicContentPageObj> pages)
        {
            if (!SupportDataKeyExists(baseKey, pages))
                return baseKey;
            int suffix = 2;
            while (true)
            {
                string candidate = baseKey + "_" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!SupportDataKeyExists(candidate, pages))
                    return candidate;
                suffix++;
            }
        }

        private BearingMenuHelper mBearingMenuHelper;// 使用帮助类管理轴承菜单
        // 通过帮助类访问轴承计数                                        
        public int mBearingCount
        {
            get => mBearingMenuHelper?.BearingCount ?? 0;
            set { if (mBearingMenuHelper != null) mBearingMenuHelper.BearingCount = value; }
        }
        //创建曲轴系下的组件列表
        public List<CTANCycloidPinion> mCrankShaftSystemCycloidPinionList = new List<CTANCycloidPinion>();
        public List<CTANSlewingBearing> mCrankShaftSystemSlewingBearingList = new List<CTANSlewingBearing>();
        public List<CTANInvGear> mCrankShaftSystemGearList = new List<CTANInvGear>();


        public Dictionary<int, CTANBasicContentPageObj> mComponentList= new Dictionary<int, CTANBasicContentPageObj>();
        private string mLastCalculationInvalidReason = string.Empty;
        private bool mLastCalculationSucceeded;
        /// <summary>最近一次曲轴系计算失败/无效原因；为空表示未发现明确失败项。</summary>
        public string LastCalculationInvalidReason => mLastCalculationInvalidReason;
        /// <summary>最近一次曲轴系计算是否完成原生计算并生成有效应力曲线。</summary>
        public bool LastCalculationSucceeded => mLastCalculationSucceeded;
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "CalCrankShaftSystem", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern void CalCrankShaftSystem(ref int InputIntIndexDividIndex, ref int InputDoubleIndexDividIndex, ref int InputIntData, ref double InputDoubleData, ref double OutputData);
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "CalCrankShaftSystem2", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern void CalCrankShaftSystem2(ref int InputIntIndexDividIndex,  ref int InputIntData, ref double InputDoubleData, ref double OutputData);
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "GetForceAndForceLocation", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern void GetForceAndForceLocation(ref int CoordinateNumber, ref double tmpForceLocation, ref double OutputData);
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "RecommondShaftPara", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RecommondShaftPara(ref int InputIntIndexDividIndex, ref int InputIntData, ref double InputDoubleData, ref double OutputData, ref double OutData);
        private CTANButton mShaftRecommondButton = new CTANButton("轴推荐");
        static string[] mOutPutShaftRecommondParaText = new string[]{
            "轴直径", "",
            "轴长度", "毫米",
        };
        static string[] mInPutShaftRecommondParaText = new string[]{
            "许用弯曲正应力","Mpa",
            "许用剪应力","Mpa",
            "轴承设计寿命", "小时" ,
        };
        public CTANCrankShaftSystem() 
        {
            mTreeViewItem.Name = "曲轴系";
            mTreeViewItem.Header = "曲轴系";
            mTreeViewItem.Items.Add(mCrankShaft.mTreeViewItem);
            this.mTreeViewItem.ContextMenu= new ContextMenu();
            // 使用帮助类创建菜单
            mBearingMenuHelper = new BearingMenuHelper(mBearingList, mTreeViewItem);
            mBearingMenuHelper.SetupContextMenu();

            mCrankShaft.ParentCrankShaftSystem= this;

            SetInputPage();
            SetOutputPage();
        }

        //曲轴计算
        public override void CalPageData()
        {
            mLastCalculationInvalidReason = string.Empty;
            mLastCalculationSucceeded = false;
            try
            {
                // 直接/离线/内部入口在预检前先把有效源参数同步到既有装配图形，
                // 使预检始终针对真实当前源字典与图形角色，而非过期显示缓存。
                ShaftAssemblyLinks.SynchronizeAssemblyGraphics(mBelongedSet, this);
                string preflightError = ValidateCrankShaftCalculationPreflight();
                if (!string.IsNullOrEmpty(preflightError))
                {
                    SetCalculationFailure(preflightError);
                    return;
                }
                CTANRVSet? rvSet = mBelongedSet;
                if (rvSet == null)
                {
                    SetCalculationFailure("曲轴系未关联整机数据，无法进行应力计算。");
                    return;
                }
                mCrankShaft.UpdateClassInputData();
                rvSet.UpdataRVSetDataDivisionIndex();
                rvSet.UpdateAllPartsDllInputData();
                //mBelongedSet.mCycloidGearPair.CalPageData();
                CalCrankShaftSystem2(
                    ref rvSet.mDivisionIndexList[0,0],
                    ref rvSet.mPartsDivisionIndexList[0],
                    ref rvSet.mInputDoubleDataStorage[0],
                    ref rvSet.mOutputDoubleDataStorage[0]);
                // CalCrankShaftSystem2 的结果仅通过 GetForceAndForceLocation 读取，
                // 不会产出整机/齿轮副输出数组；不得调用 UpdateAllPartsDllOutputData 回写未产出或旧的输出（会经绑定把转速/扭矩等槽位归零）。

                PlottingAxialStresses();//绘制轴应力图(目前原生仅支持原始实心非锥非偏心圆截面通轴）
            }
            catch (Exception ex)
            {
                SetCalculationFailure("曲轴系计算出错：" + ex.Message);
            }
        }
        private void SetInputPage()
        {
            mDataStorageDict.SetDataStorageDictionary(0, 2, mInPutShaftRecommondParaText);
            //mInputPageGrid.SetGridRowAndColumn(1,1);
            //mShaftRecommondButton.AddClickEvent(ShaftRecommondBut_Click);
            //mInputPageGrid.Children.Add(mShaftRecommondButton);
        }
        private void SetOutputPage()
        {
            //设置输出页面
            mOutputPageGrid.SetGridRowAndColumn(2, 1);
            mOutputDataTable.SetGearStandardOutputTable(mHeadText, mOutPutShaftRecommondParaText, 2);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mOutPutShaftRecommondParaText);
            BindingDictToOutputTable(2);
            mOutputPageGrid.Children.Add(mOutputDataTable.mDataGrid);
        }
        public void ShaftRecommondBut_Click(object sender, RoutedEventArgs e)
        {
            if (!TryRecommendShaft(out string error))
            {
                if (!string.IsNullOrWhiteSpace(error))
                {
                    MessageBox.Show(error, "轴推荐失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        /// <summary>
        /// 执行曲轴/轴推荐：输入与关键齿轮几何预检、标准装配额外部件预检、native 调用、
        /// 结果几何校验、二维装配与应力绘图。失败时恢复模式及整机/曲轴写入缓冲，不写轴推荐结果、不改图形或导航。
        /// </summary>
        internal bool TryRecommendShaft(out string error)
        {
            error = string.Empty;
            CTANRVSet? rvSet = mBelongedSet;
            if (rvSet == null)
            {
                error = "曲轴系未关联整机数据，无法执行轴推荐。";
                return false;
            }
            if (!ShellCalculationFreshness.TryValidateAndCommitActionInputs(
                    this,
                    new[] { "许用弯曲正应力", "许用剪应力", "轴承设计寿命" },
                    out error))
            {
                return false;
            }
            if (!TryValidateShaftRecommendationFields(out error))
                return false;
            if (!TryValidateShaftRecommendationGearGeometry(rvSet, out error))
                return false;
            if (mCrankShaft?.mShaftDesignPage == null)
            {
                error = "曲轴设计页面未初始化，无法执行轴推荐。";
                return false;
            }
            string assemblyLayoutError = mCrankShaft.mShaftDesignPage.ValidateStandardAssemblyForRecommendation();
            if (!string.IsNullOrEmpty(assemblyLayoutError))
            {
                error = assemblyLayoutError;
                return false;
            }

            // 备份推荐过程会被写入的整机/曲轴输入、输出、分割索引缓冲以及推荐模式。
            int[,]? divisionIndexSnapshot = rvSet.mDivisionIndexList == null ? null : (int[,])rvSet.mDivisionIndexList.Clone();
            int[]? bearingComponentOriginal = rvSet.mBearingComponentDivisionIndexList;
            int[]? bearingComponentSnapshot = bearingComponentOriginal == null ? null : (int[])bearingComponentOriginal.Clone();
            int[]? partsOriginal = rvSet.mPartsDivisionIndexList;
            int[]? partsSnapshot = partsOriginal == null ? null : (int[])partsOriginal.Clone();
            double[]? inputOriginal = rvSet.mInputDoubleDataStorage;
            double[]? inputSnapshot = inputOriginal == null ? null : (double[])inputOriginal.Clone();
            double[]? outputOriginal = rvSet.mOutputDoubleDataStorage;
            double[]? outputSnapshot = outputOriginal == null ? null : (double[])outputOriginal.Clone();
            int[]? crankDivisionOriginal = mCrankShaft.mIntDivisionIndexList;
            int[]? crankDivisionSnapshot = crankDivisionOriginal == null ? null : (int[])crankDivisionOriginal.Clone();
            double[]? crankInputOriginal = mCrankShaft.mInputDoubleDataStorage;
            double[]? crankInputSnapshot = crankInputOriginal == null ? null : (double[])crankInputOriginal.Clone();
            bool previousRecommendShaft = rvSet.isRecommendShaft;
            bool succeeded = false;
            try
            {
                rvSet.isRecommendShaft = true;
                //校核轴是否满足要求！
                double[] tmpShaftData = new double[100];
                tmpShaftData[0] = 11111111111111;//初始直径
                tmpShaftData[1] = 22222222222222;//初始轴长
                tmpShaftData[2] = mDataStorageDict["许用弯曲正应力"].Value; //许用弯曲正应力；
                tmpShaftData[3] = mDataStorageDict["许用剪应力"].Value; //许用剪应力；
                tmpShaftData[4] = mDataStorageDict["轴承设计寿命"].Value;//轴承设计寿命

                UpdateShaftDiameterAndLength(tmpShaftData[0], tmpShaftData[1]);
                rvSet.UpdataRVSetDataDivisionIndex();
                rvSet.UpdateAllPartsDllInputData();

                RecommondShaftPara(ref rvSet.mDivisionIndexList[0, 0],
                        ref rvSet.mPartsDivisionIndexList[0],
                        ref rvSet.mInputDoubleDataStorage[0],
                        ref rvSet.mOutputDoubleDataStorage[0],
                        ref tmpShaftData[0]);

                if (tmpShaftData[0] == -1)
                {
                    error = "未找到合适的圆锥滚子轴承！";
                    return false;
                }
                if (tmpShaftData[0] == -2)
                {
                    error = "未找到合适的滚针轴承,请增加摆线轮宽度后再尝试！";
                    return false;
                }
                if (!TryValidateShaftRecommendationOutput(tmpShaftData, out error))
                    return false;

                if (!mCrankShaft.mShaftDesignPage.TryAssembly(tmpShaftData, out string assemblyError))
                {
                    error = string.IsNullOrWhiteSpace(assemblyError)
                        ? "曲轴自动装配失败。"
                        : assemblyError;
                    return false;
                }

                mDataStorageDict["轴直径"].Value = tmpShaftData[0];//输出直径
                mDataStorageDict["轴长度"].Value = tmpShaftData[1];//输出长度

                // 装配后跳转到曲轴参数输入页面
                if (Application.Current?.MainWindow is MainWindow mainWindow)
                {
                    mainWindow.mContentTab.SelectedItem = mainWindow.mInputTab;
                    mCrankShaft.mTreeViewItem.IsSelected = true;
                }

                PlottingAxialStresses();//绘制轴应力图(目前只针对通轴进行应力分析）

                succeeded = true;
                return true;
            }
            catch (Exception ex)
            {
                error = "轴推荐失败：" + ex.Message;
                return false;
            }
            finally
            {
                rvSet.isRecommendShaft = previousRecommendShaft;
                if (!succeeded)
                {
                    RestoreDivisionIndexSnapshot(rvSet.mDivisionIndexList, divisionIndexSnapshot);
                    rvSet.mBearingComponentDivisionIndexList = RestoreIntBuffer(bearingComponentOriginal, bearingComponentSnapshot)!;
                    rvSet.mPartsDivisionIndexList = RestoreIntBuffer(partsOriginal, partsSnapshot)!;
                    rvSet.mInputDoubleDataStorage = RestoreDoubleBuffer(inputOriginal, inputSnapshot)!;
                    rvSet.mOutputDoubleDataStorage = RestoreDoubleBuffer(outputOriginal, outputSnapshot)!;
                    mCrankShaft.mIntDivisionIndexList = RestoreIntBuffer(crankDivisionOriginal, crankDivisionSnapshot)!;
                    mCrankShaft.mInputDoubleDataStorage = RestoreDoubleBuffer(crankInputOriginal, crankInputSnapshot)!;
                }
            }
        }

        private bool TryValidateShaftRecommendationFields(out string error)
        {
            error = string.Empty;
            string[] keys = new string[] { "许用弯曲正应力", "许用剪应力", "轴承设计寿命" };
            foreach (string key in keys)
            {
                if (!TryGetDictDouble(this, key, out double value) || value <= 0)
                {
                    error = key + "必须为有限正数（大于 0）。";
                    return false;
                }
            }
            return true;
        }

        private static bool TryValidateShaftRecommendationGearGeometry(CTANRVSet? rvSet, out string error)
        {
            error = string.Empty;
            if (rvSet == null)
            {
                error = "曲轴系未关联整机数据，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(rvSet, "减速器输出部件", out double outputPart)
                || (outputPart != 0 && outputPart != 1))
            {
                error = "减速器输出部件必须为 0 或 1，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(rvSet, "减速器输出力矩", out _))
            {
                error = "减速器输出力矩必须为有限数值，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(rvSet, "减速器输出转速", out double outputRpm) || outputRpm <= 0)
            {
                error = "减速器输出转速必须为有限正数（大于 0），无法执行轴推荐。";
                return false;
            }
            foreach (string key in new[] { "太阳轮齿数", "行星轮齿数", "摆线轮齿数", "针轮齿数" })
            {
                if (!TryGetDictInteger(rvSet, key, out int toothCount) || toothCount <= 0)
                {
                    error = "关键齿轮齿数非法：" + key + " 必须为正整数，无法执行轴推荐。";
                    return false;
                }
            }

            CTANInvGearPair? invPair = rvSet.mInvGearPair;
            if (invPair?.mGears == null || invPair.mGears.Length < 2
                || invPair.mGears[0] == null || invPair.mGears[1] == null)
            {
                error = "渐开线齿轮副数据不完整，无法执行轴推荐。";
                return false;
            }
            CTANInvGear sunGear = invPair.mGears[0];
            CTANInvGear planetGear = invPair.mGears[1];
            if (!TryGetDictInteger(sunGear, "齿数", out int sunTeeth) || sunTeeth <= 0
                || !TryGetDictInteger(planetGear, "齿数", out int planetTeeth) || planetTeeth <= 0)
            {
                error = "渐开线齿轮副齿数必须为正整数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(sunGear, "设计齿宽", out double sunWidth) || sunWidth <= 0
                || !TryGetDictDouble(planetGear, "设计齿宽", out double planetWidth) || planetWidth <= 0)
            {
                error = "渐开线齿轮副设计齿宽必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(sunGear, "法向模数", out double module) || module <= 0)
            {
                error = "渐开线齿轮法向模数必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(sunGear, "压力角", out double pressureAngle) || pressureAngle <= 0)
            {
                error = "渐开线齿轮压力角必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(sunGear, "螺旋角", out _))
            {
                error = "渐开线齿轮螺旋角必须为有限数值，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(sunGear, "中心距", out double centerDistance) || centerDistance <= 0)
            {
                error = "渐开线齿轮副中心距必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(sunGear, "齿顶高系数", out double addendumCoefficient) || addendumCoefficient <= 0)
            {
                error = "渐开线齿轮齿顶高系数必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictInteger(sunGear, "行星轮个数", out int planetCount) || planetCount <= 0)
            {
                error = "渐开线齿轮行星轮个数必须为正整数，无法执行轴推荐。";
                return false;
            }

            CTANCycloidGearPair? cycloidPair = rvSet.mCycloidGearPair;
            if (cycloidPair?.mGear == null || cycloidPair.mCycloidPinionList == null
                || cycloidPair.mCycloidPinionList.Length < 2
                || cycloidPair.mCycloidPinionList[0] == null
                || cycloidPair.mCycloidPinionList[1] == null)
            {
                error = "摆线针轮副数据不完整，无法执行轴推荐。";
                return false;
            }
            CTANCycloidGear needleWheel = cycloidPair.mGear;
            if (!TryGetDictInteger(needleWheel, "齿数", out int needleTeeth) || needleTeeth <= 0)
            {
                error = "针轮齿数必须为正整数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(needleWheel, "滚针半径", out double rollerRadius) || rollerRadius <= 0)
            {
                error = "针轮滚针半径必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(needleWheel, "设计齿宽", out double needleWidth) || needleWidth <= 0)
            {
                error = "针轮设计齿宽必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(needleWheel, "针轮分度圆半径", out double needlePitchRadius) || needlePitchRadius <= 0)
            {
                error = "针轮分度圆半径必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(needleWheel, "弹性模量", out double needleModule) || needleModule <= 0)
            {
                error = "针轮弹性模量必须为有限正数，无法执行轴推荐。";
                return false;
            }
            if (!TryGetDictDouble(needleWheel, "使用系数", out double needleServiceFactor) || needleServiceFactor <= 0)
            {
                error = "针轮使用系数必须为有限正数，无法执行轴推荐。";
                return false;
            }
            for (int i = 0; i < 2; i++)
            {
                CTANCycloidPinion pinion = cycloidPair.mCycloidPinionList[i];
                string label = "摆线轮" + i;
                if (!TryGetDictInteger(pinion, "齿数", out int pinionTeeth) || pinionTeeth <= 0)
                {
                    error = label + "齿数必须为正整数，无法执行轴推荐。";
                    return false;
                }
                if (!TryGetDictDouble(pinion, "偏心距", out double eccentricity) || eccentricity <= 0)
                {
                    error = label + "偏心距必须为有限正数，无法执行轴推荐。";
                    return false;
                }
                if (!TryGetDictDouble(pinion, "设计齿宽", out double pinionWidth) || pinionWidth <= 0)
                {
                    error = label + "设计齿宽必须为有限正数，无法执行轴推荐。";
                    return false;
                }
                if (!TryGetDictDouble(pinion, "弹性模量", out double pinionModule) || pinionModule <= 0)
                {
                    error = label + "弹性模量必须为有限正数，无法执行轴推荐。";
                    return false;
                }
                if (!TryGetDictDouble(pinion, "使用系数", out double pinionServiceFactor) || pinionServiceFactor <= 0)
                {
                    error = label + "使用系数必须为有限正数，无法执行轴推荐。";
                    return false;
                }
                if (!TryGetDictDouble(pinion, "摆线轮传递总力矩", out _))
                {
                    error = label + "摆线轮传递总力矩必须为有限数值，无法执行轴推荐。";
                    return false;
                }
            }
            return true;
        }

        private static bool TryValidateShaftRecommendationOutput(double[] outData, out string error)
        {
            error = string.Empty;
            if (outData == null || outData.Length < 92)
            {
                error = "轴推荐结果数组不完整，已拒绝应用推荐结果。";
                return false;
            }
            for (int i = 0; i <= 91; i++)
            {
                if (!double.IsFinite(outData[i]))
                {
                    error = "轴推荐结果包含非有限数值（索引 " + i + "），已拒绝应用推荐结果。";
                    return false;
                }
            }
            if (!(outData[0] > 0) || !(outData[1] > 0))
            {
                error = "轴推荐结果无效：轴直径/轴长度必须为有限正数，已拒绝应用推荐结果。";
                return false;
            }
            foreach (int index in new[]
            {
                4, 5, 6, 7, 8,
                12, 13, 14, 15, 16,
                20, 21, 22,
                25, 26, 27,
                28, 29, 33, 34,
                38, 39, 45, 46,
                60, 70, 71, 80, 81,
                90, 91,
            })
            {
                if (!(outData[index] > 0))
                {
                    error = "轴推荐结果缺少有效几何/选型参数（索引 " + index + "），已拒绝应用推荐结果。";
                    return false;
                }
            }
            double totalLength = outData[50] + outData[51] + outData[52] + outData[53] + outData[54];
            if (!double.IsFinite(totalLength) || totalLength <= 0
                || outData[50] < 0 || outData[51] < 0 || outData[52] < 0 || outData[53] < 0 || outData[54] < 0)
            {
                error = "轴推荐结果轴段长度非法，已拒绝应用推荐结果。";
                return false;
            }
            return true;
        }

        private static void RestoreDivisionIndexSnapshot(int[,]? current, int[,]? snapshot)
        {
            if (current == null || snapshot == null)
                return;
            int rowCount = Math.Min(current.GetLength(0), snapshot.GetLength(0));
            int columnCount = Math.Min(current.GetLength(1), snapshot.GetLength(1));
            for (int row = 0; row < rowCount; row++)
            {
                for (int column = 0; column < columnCount; column++)
                    current[row, column] = snapshot[row, column];
            }
        }

        private static int[]? RestoreIntBuffer(int[]? originalReference, int[]? snapshot)
        {
            if (originalReference == null)
                return null;
            if (snapshot != null && snapshot.Length == originalReference.Length)
                Array.Copy(snapshot, originalReference, snapshot.Length);
            return originalReference;
        }

        private static double[]? RestoreDoubleBuffer(double[]? originalReference, double[]? snapshot)
        {
            if (originalReference == null)
                return null;
            if (snapshot != null && snapshot.Length == originalReference.Length)
                Array.Copy(snapshot, originalReference, snapshot.Length);
            return originalReference;
        }
        internal string ValidateCrankShaftCalculationPreflight()
        {
            Shaft? shaft = mCrankShaft?.mShaftDesignPage?.currentShaft;
            string sectionError = CTANCrankShaft.ValidateNativeOriginalSections(shaft, out _, out _);
            if (!string.IsNullOrEmpty(sectionError))
                return sectionError;
            if (shaft == null)
                return "尚未设计曲轴：请先设计曲轴或完成轴推荐装配。";
            if (mBelongedSet == null)
                return "曲轴系未关联整机数据，无法进行应力计算。";
            List<CTANBearing> activeSupports = ActiveShaftSupports();
            if (activeSupports.Count == 0)
                return "曲轴未完成承载装配（缺少圆锥滚子支承），请到“左右端支承”安装左、右两件圆锥滚子支承（未使用的支承可转为备用）后再计算。";
            foreach (CTANBearing support in activeSupports)
            {
                if (support == null)
                    return "曲轴支承参数列表不完整（存在空支承），当前无法进行应力计算。";
                DrawBearing? supportGraphic = support.CanvasGraphic;
                if (supportGraphic == null
                    || shaft.Bearings == null
                    || !shaft.Bearings.Any(b => ReferenceEquals(b, supportGraphic)))
                {
                    return "存在未装配支承：请到“左右端支承”安装该支承，或将不使用的支承转为备用后再计算。";
                }
            }
            string supportCountError = ValidateTaperedSupportPairCount(activeSupports.Count);
            if (!string.IsNullOrEmpty(supportCountError))
                return supportCountError;
            string layoutError = ValidateFactoryDrawingLayout();
            if (!string.IsNullOrEmpty(layoutError))
                return layoutError;
            return string.Empty;
        }
        /// <summary>
        /// 当前原生曲轴应力接口只固定映射：原渐开线行星轮（mFirstGearPair.mGear）、
        /// 两片摆线轮 A/B（mSecondGearPair.mPinionList[0/1]）以及输入列表中的圆锥滚子支承；
        /// 它不读取任意 Canvas 图形。因此必须校验绘制/装配图形、曲轴系动态部件与原固定分析对象
        /// 在定位面、距离、方向和几何上真实对应，避免缺失、额外或未参与计算的装配被假报为已分析。
        /// </summary>
        private string ValidateFactoryDrawingLayout()
        {
            Shaft? shaft = mCrankShaft?.mShaftDesignPage?.currentShaft;
            CTANRVSet? rvSet = mBelongedSet;
            if (shaft == null || rvSet == null)
                return "曲轴装配数据不完整，当前无法进行应力计算。";
            string sectionError = CTANCrankShaft.ValidateNativeOriginalSections(
                shaft,
                out List<DrawAxisDimension> sourceSections,
                out double totalLength);
            if (!string.IsNullOrEmpty(sectionError))
                return sectionError;
            CTANInvGearPair? invPair = rvSet.mInvGearPair;
            CTANCycloidGearPair? cycloidPair = rvSet.mCycloidGearPair;
            if (invPair?.mGears == null || invPair.mGears.Length != 2
                || invPair.mGears[0] == null || invPair.mGears[1] == null)
                return "渐开线齿轮副数据不完整，当前无法进行曲轴应力分析。";
            if (cycloidPair?.mCycloidPinionList == null || cycloidPair.mCycloidPinionList.Length != 2
                || cycloidPair.mCycloidPinionList[0] == null || cycloidPair.mCycloidPinionList[1] == null
                || cycloidPair.mSlewingBearingList == null || cycloidPair.mSlewingBearingList.Length != 2
                || cycloidPair.mSlewingBearingList[0] == null || cycloidPair.mSlewingBearingList[1] == null)
                return "摆线针轮副数据不完整，当前无法进行曲轴应力分析。";
            List<CTANBearing> activeSupports = ActiveShaftSupports();
            if (activeSupports.Count == 0)
                return "曲轴未完成承载装配（缺少圆锥滚子支承），请到“左右端支承”安装左、右两件圆锥滚子支承（未使用的支承可转为备用）后再计算。";
            if (activeSupports.Any(b => b == null))
                return "曲轴支承参数列表不完整（存在空支承），当前无法进行应力计算。";
            string supportCountError = ValidateTaperedSupportPairCount(activeSupports.Count);
            if (!string.IsNullOrEmpty(supportCountError))
                return supportCountError;
            if (shaft.Bearings == null || shaft.Bearings.Any(b => b == null))
                return "曲轴轴承图形列表不完整，当前无法进行应力计算。";

            var taperGraphics = shaft.Bearings.Where(b => b.BearingType == "圆锥滚子轴承").ToList();
            var needleGraphics = shaft.Bearings.Where(b => b.BearingType == "滚针轴承").ToList();
            bool hasUnsupportedBearingGraphic = shaft.Bearings.Any(
                b => b.BearingType != "圆锥滚子轴承" && b.BearingType != "滚针轴承");
            if (hasUnsupportedBearingGraphic)
                return "当前应力分析仅支持圆锥滚子支承和摆线轮滚针支承，存在当前布局不支持的轴承图形。";
            foreach (CTANBearing support in activeSupports)
            {
                if (!TryGetDictInteger(support, "轴承类型", out int supportType)
                    || supportType != CTANBearing.TaperedRollerBearing)
                {
                    return "当前应力分析仅支持圆锥滚子支承布局，存在当前分析不支持的支承类型。";
                }
            }
            if (taperGraphics.Count != activeSupports.Count)
                return "曲轴圆锥滚子支承图形与支承部件数量不一致，请保持支承装配与计算布局一致。";
            if (ReferenceEquals(activeSupports[0], activeSupports[1]))
                return "曲轴支承参数列表存在重复引用，需两件可区分的圆锥滚子支承，当前无法按真实装配计算。";
            if (taperGraphics.Count == 2 && ReferenceEquals(taperGraphics[0], taperGraphics[1]))
                return "曲轴圆锥滚子支承图形列表存在重复引用，需两件可区分的圆锥滚子支承图形，当前无法按真实装配计算。";
            double[] supportForceLocations = new double[2];
            for (int i = 0; i < 2; i++)
            {
                string supportGeometryError = ValidateTaperedSupportGeometry(
                    activeSupports[i],
                    i,
                    sourceSections,
                    totalLength,
                    out _,
                    out _,
                    out double forceLocation);
                if (!string.IsNullOrEmpty(supportGeometryError))
                    return supportGeometryError;
                supportForceLocations[i] = forceLocation;
            }
            if (Math.Abs(supportForceLocations[0] - supportForceLocations[1])
                <= GeometryTolerance(totalLength))
            {
                return "两件圆锥滚子支承按原生定位合同计算的作用点位置重合（"
                    + FormatGeometryValue(supportForceLocations[0])
                    + " mm），当前原生轴系无法区分两件支承，请调整支承定位、朝向或作用点参数。";
            }
            bool[] usedSupports = new bool[taperGraphics.Count];
            if (!TryMatchAll(taperGraphics, 0, activeSupports.Count, usedSupports,
                    (index, graphic) => MatchesSupportBearing(graphic, activeSupports[index])))
            {
                return "圆锥滚子支承图形与对应支承参数/定位不一致，当前无法按真实装配计算。";
            }

            for (int role = 0; role < 2; role++)
            {
                string containmentError = ValidateWheelAndNeedleGeometry(
                    role,
                    cycloidPair.mCycloidPinionList[role],
                    cycloidPair.mSlewingBearingList[role],
                    totalLength);
                if (!string.IsNullOrEmpty(containmentError))
                    return containmentError;
            }

            if (shaft.Gears == null || shaft.Gears.Count != 1 || shaft.Gears[0] == null)
                return "当前应力分析仅支持原行星轮一套齿轮装配；齿轮图形缺失或包含额外齿轮。";
            if (mCrankShaftSystemGearList == null || mCrankShaftSystemGearList.Count != 1
                || mCrankShaftSystemGearList[0] == null)
                return "当前应力分析仅支持原行星轮一套齿轮装配；曲轴系齿轮部件缺失或包含额外齿轮。";
            CTANInvGear planetGear = invPair.mGears[1];
            CTANInvGear gearPage = mCrankShaftSystemGearList[0];
            DrawGear gearGraphic = shaft.Gears[0];
            if (!ReferenceEquals(gearPage.CanvasGraphic, gearGraphic))
                return "曲轴系齿轮部件未关联到当前真实齿轮图形，当前无法按真实装配计算。";
            if (!DictionariesCorrespond(gearPage, planetGear, GetGearOutputKeySet()))
                return "曲轴系齿轮部件参数与原行星轮不一致，当前无法按真实装配计算。";
            if (!MatchesDrawGear(gearGraphic, planetGear))
                return "齿轮图形的定位面/距离/方向/几何与原行星轮不一致，当前无法按真实装配计算。";

            if (shaft.CycloidWheels == null || shaft.CycloidWheels.Count != 2
                || shaft.CycloidWheels[0] == null || shaft.CycloidWheels[1] == null)
                return "当前应力分析仅支持两片摆线轮（A/B）装配；摆线轮图形缺失或包含额外摆线轮。";
            if (mCrankShaftSystemCycloidPinionList == null
                || mCrankShaftSystemCycloidPinionList.Count != 2
                || mCrankShaftSystemCycloidPinionList[0] == null
                || mCrankShaftSystemCycloidPinionList[1] == null)
                return "当前应力分析仅支持两片摆线轮（A/B）装配；曲轴系摆线轮部件缺失或包含额外摆线轮。";
            var matchedWheels = new DrawCycloidWheel?[2];
            for (int i = 0; i < 2; i++)
            {
                CTANCycloidPinion aliasPage = mCrankShaftSystemCycloidPinionList[i];
                int role = -1;
                for (int j = 0; j < 2; j++)
                {
                    CTANCycloidPinion sourcePinion = cycloidPair.mCycloidPinionList[j];
                    if (sourcePinion?.mDataStorageDict != null
                        && ReferenceEquals(aliasPage.mDataStorageDict, sourcePinion.mDataStorageDict))
                    {
                        if (role >= 0)
                            return "曲轴系摆线轮部件存在重复的真实源字典匹配，当前无法按真实装配计算。";
                        role = j;
                    }
                }
                if (role < 0)
                    return "曲轴系摆线轮部件未共享摆线轮 A/B 真实源字典，当前无法按真实装配计算。";
                if (matchedWheels[role] != null)
                    return "曲轴系摆线轮部件未按索引对应到唯一摆线轮图形，当前无法按真实装配计算。";
                if (ShaftAssemblyLinks.GetCanvasGraphic(aliasPage) is not DrawCycloidWheel wheelGraphic
                    || !shaft.CycloidWheels.Contains(wheelGraphic)
                    || !MatchesDrawCycloidWheel(wheelGraphic, cycloidPair.mCycloidPinionList[role]))
                    return "曲轴系摆线轮部件未对应到真实摆线轮图形或参数与摆线轮 A/B 不一致，当前无法按真实装配计算。";
                matchedWheels[role] = wheelGraphic;
            }
            if (matchedWheels[0] == null || matchedWheels[1] == null
                || ReferenceEquals(matchedWheels[0], matchedWheels[1]))
            {
                return "摆线轮图形的定位面/距离/方向/几何与摆线轮 A/B 参数不一致，当前无法按真实装配计算。";
            }

            if (needleGraphics.Count != 2)
                return "当前布局需要两片摆线轮对应的滚针支承图形；滚针支承图形缺失或包含额外支承。";
            if (mCrankShaftSystemSlewingBearingList == null
                || mCrankShaftSystemSlewingBearingList.Count != 2
                || mCrankShaftSystemSlewingBearingList[0] == null
                || mCrankShaftSystemSlewingBearingList[1] == null)
                return "曲轴系摆线轮滚针支承部件缺失或包含额外支承，当前无法按真实装配计算。";
            var matchedNeedles = new DrawBearing?[2];
            for (int i = 0; i < 2; i++)
            {
                CTANSlewingBearing aliasPage = mCrankShaftSystemSlewingBearingList[i];
                int role = -1;
                for (int j = 0; j < 2; j++)
                {
                    CTANSlewingBearing sourceSlewing = cycloidPair.mSlewingBearingList[j];
                    if (sourceSlewing?.mDataStorageDict != null
                        && ReferenceEquals(aliasPage.mDataStorageDict, sourceSlewing.mDataStorageDict))
                    {
                        if (role >= 0)
                            return "曲轴系滚针支承部件存在重复的真实源字典匹配，当前无法按真实装配计算。";
                        role = j;
                    }
                }
                if (role < 0)
                    return "曲轴系滚针支承部件未共享摆线轮 A/B 滚针真实源字典，当前无法按真实装配计算。";
                if (matchedNeedles[role] != null)
                    return "曲轴系滚针支承部件未按索引对应到唯一滚针图形，当前无法按真实装配计算。";
                if (ShaftAssemblyLinks.GetCanvasGraphic(aliasPage) is not DrawBearing needleGraphic
                    || !needleGraphics.Contains(needleGraphic)
                    || !MatchesDrawNeedleBearing(needleGraphic, cycloidPair.mSlewingBearingList[role]))
                    return "曲轴系滚针支承部件未对应到真实图形或参数不一致，当前无法按真实装配计算。";
                matchedNeedles[role] = needleGraphic;
            }
            if (matchedNeedles[0] == null || matchedNeedles[1] == null
                || ReferenceEquals(matchedNeedles[0], matchedNeedles[1]))
            {
                return "摆线轮滚针支承图形的定位面/距离/方向/几何与摆线轮 A/B 不一致，当前无法按真实装配计算。";
            }
            for (int i = 0; i < 2; i++)
            {
                if (!ApproximatelyEqual(matchedWheels[i]!.BaseInnerDiameter, matchedNeedles[i]!.BaseOuterDiameter))
                    return "摆线轮图形内孔与对应滚针支承外径不一致，当前无法按真实装配计算。";
            }
            return string.Empty;
        }

        private static bool TryMatchTwo<T>(
            IReadOnlyList<T>? items,
            Func<T, int, bool> matches,
            out T[] assignment)
        {
            assignment = Array.Empty<T>();
            if (items == null || items.Count != 2)
                return false;
            T first = items[0];
            T second = items[1];
            if (matches(first, 0) && matches(second, 1))
            {
                assignment = new[] { first, second };
                return true;
            }
            if (matches(first, 1) && matches(second, 0))
            {
                assignment = new[] { second, first };
                return true;
            }
            return false;
        }

        private static bool TryMatchAll<T>(
            IReadOnlyList<T> candidates,
            int itemIndex,
            int itemCount,
            bool[] used,
            Func<int, T, bool> matches)
        {
            if (itemIndex >= itemCount)
                return true;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (used[i] || !matches(itemIndex, candidates[i]))
                    continue;
                used[i] = true;
                if (TryMatchAll(candidates, itemIndex + 1, itemCount, used, matches))
                    return true;
                used[i] = false;
            }
            return false;
        }

        private static bool TryGetDictDouble(CTANBasicContentPageObj? page, string key, out double value)
        {
            value = 0;
            if (page?.mDataStorageDict == null)
                return false;
            if (!page.mDataStorageDict.TryGetValue(key, out CTANDouble? entry) || entry == null)
                return false;
            value = entry.Value;
            return double.IsFinite(value);
        }

        private static bool TryGetDictInteger(CTANBasicContentPageObj? page, string key, out int value)
        {
            value = 0;
            if (!TryGetDictDouble(page, key, out double raw))
                return false;
            double rounded = Math.Round(raw);
            if (Math.Abs(raw - rounded) > 1e-6
                || rounded < int.MinValue
                || rounded > int.MaxValue)
            {
                return false;
            }
            value = (int)rounded;
            return true;
        }

        private static bool ApproximatelyEqual(double left, double right)
        {
            if (!double.IsFinite(left) || !double.IsFinite(right))
                return false;
            double scale = Math.Max(1.0, Math.Max(Math.Abs(left), Math.Abs(right)));
            return Math.Abs(left - right) <= 1e-6 * scale;
        }

        private static bool ValuesEquivalent(double left, double right)
        {
            if (double.IsNaN(left) || double.IsNaN(right))
                return double.IsNaN(left) && double.IsNaN(right);
            if (double.IsInfinity(left) || double.IsInfinity(right))
                return left.Equals(right);
            return ApproximatelyEqual(left, right);
        }

        private static bool DictionariesCorrespond(
            CTANBasicContentPageObj? actual,
            CTANBasicContentPageObj? source,
            HashSet<string>? ignoredKeys)
        {
            if (actual?.mDataStorageDict == null || source?.mDataStorageDict == null)
                return false;
            if (ReferenceEquals(actual.mDataStorageDict, source.mDataStorageDict))
                return true;
            foreach (KeyValuePair<string, CTANDouble> pair in source.mDataStorageDict)
            {
                if (pair.Value == null)
                    continue;
                if (ignoredKeys != null && ignoredKeys.Contains(pair.Key))
                    continue;
                if (!actual.mDataStorageDict.TryGetValue(pair.Key, out CTANDouble? actualValue)
                    || actualValue == null)
                {
                    return false;
                }
                if (!ValuesEquivalent(actualValue.Value, pair.Value.Value))
                    return false;
            }
            return true;
        }

        private static HashSet<string> GetGearOutputKeySet()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            string[] names = CTANInvGear.mOutPutHeadName;
            for (int i = 0; i + 1 < names.Length; i += 2)
                keys.Add(names[i]);
            return keys;
        }

        private static string ValidateTaperedSupportPairCount(int count)
        {
            if (count == 1)
            {
                return "曲轴系仅剩 1 件圆锥滚子支承：当前标准原生应力分析只支持两件可区分的圆锥滚子支承（左、右各一件），"
                    + "请到“左右端支承”安装另一件支承，或将未使用的支承取消备用后再装配。";
            }
            if (count != 2)
            {
                return "曲轴系当前有 " + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " 件圆锥滚子支承：当前标准原生应力分析只支持两件可区分的圆锥滚子支承（左、右各一件），"
                    + "请到“左右端支承”将未使用的支承转为备用，保持左、右各一件后再计算。";
            }
            return string.Empty;
        }

        private static string SupportLabel(CTANBearing? support, int index)
        {
            string header = support?.mTreeViewItem?.Header?.ToString() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(header))
                return "圆锥滚子支承“" + header + "”";
            return "圆锥滚子支承 #" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string CycloidWheelLabel(int role)
        {
            string name = role == 0 ? "摆线轮 A" : role == 1 ? "摆线轮 B" : "摆线轮 #" + (role + 1);
            return name + "（索引 " + role.ToString(System.Globalization.CultureInfo.InvariantCulture) + "）";
        }

        private static double GeometryTolerance(double scale)
        {
            return Math.Max(1.0, Math.Abs(scale)) * 1e-9;
        }

        private static string FormatGeometryValue(double value)
        {
            return value.ToString("G", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static int SignOf(double value)
        {
            if (value < 0)
                return -1;
            if (value > 0)
                return 1;
            return 0;
        }

        private static bool TryComputeAxialInterval(
            int face,
            double distance,
            double width,
            out double left,
            out double right)
        {
            left = 0;
            right = 0;
            if (!double.IsFinite(distance) || !double.IsFinite(width) || width <= 0)
                return false;
            if (face == CTANRVSet.AssembleLeftBaseNotation)
            {
                left = distance;
                right = distance + width;
            }
            else if (face == CTANRVSet.AssembleRightBaseNotation)
            {
                left = distance - width;
                right = distance;
            }
            else if (face == CTANRVSet.AssembleMiddleBaseNotation)
            {
                left = distance - width / 2d;
                right = distance + width / 2d;
            }
            else
            {
                return false;
            }
            return double.IsFinite(left) && double.IsFinite(right) && left < right;
        }

        /// <summary>
        /// 逐项复刻原生 CBearingTAN::DefineTaperedRollerLocationPara（TANBearing.cpp:152）
        /// 与 CShaftSystemTAN::CalUnsymmetryElemForceLocation（TANShaftSystem.cpp:546）的定位合同，
        /// 只校验输入合法性并求作用点轴向坐标；不额外添加 a&lt;=T 或工艺公差约束。
        /// </summary>
        private static bool TryComputeTaperedSupportForceLocation(
            int assembleFace,
            double assembleDistance,
            int forcePointFace,
            double forcePointDistanceA,
            int orientation,
            double width,
            out double forceLocation)
        {
            forceLocation = double.NaN;
            if ((assembleFace != CTANRVSet.AssembleLeftBaseNotation
                    && assembleFace != CTANRVSet.AssembleMiddleBaseNotation
                    && assembleFace != CTANRVSet.AssembleRightBaseNotation)
                || (forcePointFace != CTANRVSet.AssembleLeftBaseNotation
                    && forcePointFace != CTANRVSet.AssembleMiddleBaseNotation
                    && forcePointFace != CTANRVSet.AssembleRightBaseNotation)
                || (orientation != CTANBearing.BearingExForceToRightNotation
                    && orientation != CTANBearing.BearingExForceToLeftNotation)
                || !double.IsFinite(assembleDistance)
                || !double.IsFinite(forcePointDistanceA)
                || forcePointDistanceA < 0
                || !double.IsFinite(width)
                || width <= 0)
            {
                return false;
            }

            double effectiveAssembleDist;
            double forcePointDistPara;
            int effectiveAssembleFace;
            if (assembleFace == forcePointFace)
            {
                effectiveAssembleDist = assembleDistance;
                forcePointDistPara = forcePointDistanceA;
                effectiveAssembleFace = assembleFace;
            }
            else
            {
                if (assembleFace == CTANRVSet.AssembleMiddleBaseNotation)
                    effectiveAssembleDist = assembleDistance;
                else if (forcePointFace == CTANRVSet.AssembleRightBaseNotation)
                    effectiveAssembleDist = assembleDistance + orientation * (width - forcePointDistanceA);
                else
                    effectiveAssembleDist = assembleDistance - orientation * (width - forcePointDistanceA);
                forcePointDistPara = 0.0;
                effectiveAssembleFace = CTANRVSet.AssembleMiddleBaseNotation;
            }

            double tempForcePointDist = SignOf(effectiveAssembleFace) * forcePointDistPara;
            forceLocation = effectiveAssembleDist + SignOf(orientation) * tempForcePointDist;
            return double.IsFinite(forceLocation);
        }

        private static string ValidateTaperedSupportGeometry(
            CTANBearing support,
            int index,
            List<DrawAxisDimension> sourceSections,
            double totalLength,
            out double supportLeft,
            out double supportRight,
            out double forceLocation)
        {
            supportLeft = 0;
            supportRight = 0;
            forceLocation = 0;
            string label = SupportLabel(support, index);
            if (!TryGetDictInteger(support, "轴承定位面", out int face)
                || (face != CTANRVSet.AssembleLeftBaseNotation
                    && face != CTANRVSet.AssembleMiddleBaseNotation
                    && face != CTANRVSet.AssembleRightBaseNotation))
            {
                return label + "轴承定位面非法（必须为 +1 左端面、0 中间点或 -1 右端面），无法确定轴向支承区间。";
            }
            if (!TryGetDictDouble(support, "轴承定位面距基准面距离", out double distance))
                return label + "轴承定位面距基准面距离缺失或非有限数值，无法确定轴向支承区间。";
            if (!TryGetDictDouble(support, "轴承宽度T", out double width) || width <= 0)
                return label + "轴承宽度T必须为有限正数，无法确定轴向支承区间。";
            if (!TryGetDictDouble(support, "轴承内径d", out double innerDiameter) || innerDiameter <= 0)
                return label + "轴承内径d必须为有限正数，无法校验支承座段外径匹配。";
            if (!TryGetDictDouble(support, "轴承外径D", out double outerDiameter) || outerDiameter <= 0)
                return label + "轴承外径D必须为有限正数，无法校验支承几何。";
            if (!TryGetDictDouble(support, "轴承宽度B", out double taperedB) || taperedB <= 0)
                return label + "轴承宽度B必须为有限正数，无法校验圆锥滚子支承几何。";
            if (!TryGetDictDouble(support, "轴承宽度C", out double taperedC) || taperedC <= 0)
                return label + "轴承宽度C必须为有限正数，无法校验圆锥滚子支承几何。";
            if (!TryGetDictInteger(support, "轴承朝向", out int orientation)
                || (orientation != CTANBearing.BearingExForceToRightNotation
                    && orientation != CTANBearing.BearingExForceToLeftNotation))
            {
                return label + "轴承朝向非法（必须为 +1 正向或 -1 反向），无法按原生定位合同确定作用位置。";
            }
            if (!TryGetDictInteger(support, "轴承作用点对应面类型", out int forcePointFace)
                || (forcePointFace != CTANRVSet.AssembleLeftBaseNotation
                    && forcePointFace != CTANRVSet.AssembleMiddleBaseNotation
                    && forcePointFace != CTANRVSet.AssembleRightBaseNotation))
            {
                return label + "轴承作用点对应面类型非法（必须为 +1、0 或 -1），无法按原生定位合同确定作用位置。";
            }
            if (!TryGetDictDouble(support, "作用点距离左端面距离a", out double forcePointDistanceA)
                || forcePointDistanceA < 0)
            {
                return label + "作用点距离左端面距离a非法（必须为有限非负数），无法按原生定位合同确定作用位置。";
            }

            if (!TryComputeAxialInterval(face, distance, width, out supportLeft, out supportRight))
                return label + "定位面、定位距离与轴承宽度T无法构成有效轴向支承区间。";

            double tolerance = GeometryTolerance(totalLength);
            if (supportLeft < -tolerance || supportRight > totalLength + tolerance)
            {
                return label + "轴向支承区间[" + FormatGeometryValue(supportLeft) + ", "
                    + FormatGeometryValue(supportRight) + "] mm 超出原始轴段范围[0, "
                    + FormatGeometryValue(totalLength) + "] mm，当前无法按真实轴段支承计算。";
            }

            double accumulated = 0;
            bool intersectsAnySection = false;
            for (int i = 0; i < sourceSections.Count; i++)
            {
                double sectionLeft = accumulated;
                double sectionRight = accumulated + sourceSections[i].BaseWidth;
                accumulated = sectionRight;
                double overlapLeft = Math.Max(supportLeft, sectionLeft);
                double overlapRight = Math.Min(supportRight, sectionRight);
                if (overlapRight - overlapLeft <= tolerance)
                    continue;
                intersectsAnySection = true;
                double sectionDiameter = sourceSections[i].BaseOuterDiameter;
                if (!ApproximatelyEqual(sectionDiameter, innerDiameter))
                {
                    return label + "轴向支承区间[" + FormatGeometryValue(supportLeft) + ", "
                        + FormatGeometryValue(supportRight) + "] mm 与原始轴段第 "
                        + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " 段（区间[" + FormatGeometryValue(sectionLeft) + ", "
                        + FormatGeometryValue(sectionRight) + "] mm，公称外径 "
                        + FormatGeometryValue(sectionDiameter) + " mm）相交，但该段公称外径与支承内径d="
                        + FormatGeometryValue(innerDiameter) + " mm 不匹配。";
                }
            }
            if (!intersectsAnySection)
            {
                return label + "轴向支承区间[" + FormatGeometryValue(supportLeft) + ", "
                    + FormatGeometryValue(supportRight) + "] mm 未覆盖到任何原始轴段，当前无法按真实轴段支承计算。";
            }

            if (!TryComputeTaperedSupportForceLocation(
                    face,
                    distance,
                    forcePointFace,
                    forcePointDistanceA,
                    orientation,
                    width,
                    out forceLocation))
            {
                return label + "定位/朝向/作用点参数不符合原生圆锥滚子支承定位合同，无法确定作用位置。";
            }
            if (forceLocation < -tolerance || forceLocation > totalLength + tolerance)
            {
                return label + "按原生定位合同计算的作用点位置 " + FormatGeometryValue(forceLocation)
                    + " mm 超出原始轴段范围[0, " + FormatGeometryValue(totalLength)
                    + "] mm，当前无法进行应力计算。";
            }
            return string.Empty;
        }

        private static string ValidateWheelAndNeedleGeometry(
            int role,
            CTANCycloidPinion? wheelSource,
            CTANSlewingBearing? needleSource,
            double totalLength)
        {
            string wheelLabel = CycloidWheelLabel(role);
            string needleLabel = wheelLabel + " 配套滚针支承";
            if (wheelSource?.mDataStorageDict == null)
                return wheelLabel + "缺少有效参数字典，当前无法按真实装配计算。";
            if (needleSource?.mDataStorageDict == null)
                return needleLabel + "缺少有效参数字典，当前无法按真实装配计算。";
            if (!TryGetDictInteger(wheelSource, "定位面", out int wheelFace)
                || (wheelFace != CTANRVSet.AssembleLeftBaseNotation
                    && wheelFace != CTANRVSet.AssembleMiddleBaseNotation
                    && wheelFace != CTANRVSet.AssembleRightBaseNotation))
            {
                return wheelLabel + "定位面非法（必须为 +1 左端面、0 中间点或 -1 右端面），无法确定轴向区间。";
            }
            if (!TryGetDictDouble(wheelSource, "定位面距基准面距离", out double wheelDistance))
                return wheelLabel + "定位面距基准面距离缺失或非有限数值，无法确定轴向区间。";
            if (!TryGetDictDouble(wheelSource, "设计齿宽", out double wheelWidth) || wheelWidth <= 0)
                return wheelLabel + "设计齿宽必须为有限正数，无法确定轴向区间。";
            if (!TryGetDictInteger(needleSource, "轴承定位面", out int needleFace)
                || (needleFace != CTANRVSet.AssembleLeftBaseNotation
                    && needleFace != CTANRVSet.AssembleMiddleBaseNotation
                    && needleFace != CTANRVSet.AssembleRightBaseNotation))
            {
                return needleLabel + "轴承定位面非法（必须为 +1 左端面、0 中间点或 -1 右端面），无法确定轴向区间。";
            }
            if (!TryGetDictDouble(needleSource, "轴承定位面距基准面距离", out double needleDistance))
                return needleLabel + "轴承定位面距基准面距离缺失或非有限数值，无法确定轴向区间。";
            if (!TryGetDictDouble(needleSource, "轴承宽度Bc", out double needleWidth) || needleWidth <= 0)
                return needleLabel + "轴承宽度Bc必须为有限正数，无法确定轴向区间。";

            if (!TryComputeAxialInterval(wheelFace, wheelDistance, wheelWidth, out double wheelLeft, out double wheelRight))
                return wheelLabel + "定位面、定位距离与设计齿宽无法构成有效轴向区间。";
            if (!TryComputeAxialInterval(needleFace, needleDistance, needleWidth, out double needleLeft, out double needleRight))
                return needleLabel + "轴承定位面、定位距离与轴承宽度Bc无法构成有效轴向区间。";

            double tolerance = GeometryTolerance(totalLength);
            if (wheelLeft < -tolerance || wheelRight > totalLength + tolerance)
            {
                return wheelLabel + "轴向区间[" + FormatGeometryValue(wheelLeft) + ", "
                    + FormatGeometryValue(wheelRight) + "] mm 超出原始轴段范围[0, "
                    + FormatGeometryValue(totalLength) + "] mm，当前无法按真实装配计算。";
            }
            if (needleWidth > wheelWidth + tolerance)
            {
                return needleLabel + "宽度 " + FormatGeometryValue(needleWidth)
                    + " mm 超出所属" + wheelLabel + "的设计齿宽 "
                    + FormatGeometryValue(wheelWidth) + " mm。";
            }
            if (needleLeft < wheelLeft - tolerance || needleRight > wheelRight + tolerance)
            {
                return needleLabel + "轴向区间[" + FormatGeometryValue(needleLeft) + ", "
                    + FormatGeometryValue(needleRight) + "] mm 未位于所属" + wheelLabel
                    + "轴向区间[" + FormatGeometryValue(wheelLeft) + ", "
                    + FormatGeometryValue(wheelRight) + "] mm 内，当前无法按真实装配计算。";
            }
            return string.Empty;
        }

        private static bool MatchesSupportBearing(DrawBearing? graphic, CTANBearing? support)
        {
            if (graphic == null || support == null)
                return false;
            if (!ReferenceEquals(support.CanvasGraphic, graphic))
                return false;
            if (graphic.BearingType != "圆锥滚子轴承")
                return false;
            if (!TryGetDictInteger(support, "轴承类型", out int type)
                || type != CTANBearing.TaperedRollerBearing)
                return false;
            if (!TryGetDictInteger(support, "轴承定位面", out int face) || graphic.BaseFace != face)
                return false;
            if (!TryGetDictInteger(support, "轴承朝向", out int orientation)
                || graphic.TaperedRollerForceDirection != orientation)
                return false;
            if (!TryGetDictDouble(support, "轴承定位面距基准面距离", out double distance)
                || !ApproximatelyEqual(graphic.BaseOffsetX, distance))
                return false;
            if (!TryGetDictDouble(support, "轴承宽度T", out double width)
                || !ApproximatelyEqual(graphic.BaseWidth, width))
                return false;
            if (!TryGetDictDouble(support, "轴承宽度B", out double taperedB)
                || taperedB <= 0)
                return false;
            if (!TryGetDictDouble(support, "轴承宽度C", out double taperedC)
                || taperedC <= 0)
                return false;
            if (!TryGetDictDouble(support, "轴承内径d", out double innerDiameter)
                || !ApproximatelyEqual(graphic.BaseInnerDiameter, innerDiameter))
                return false;
            if (!TryGetDictDouble(support, "轴承外径D", out double outerDiameter)
                || !ApproximatelyEqual(graphic.BaseOuterDiameter, outerDiameter))
                return false;
            return true;
        }

        private static bool MatchesDrawGear(DrawGear? graphic, CTANInvGear? source)
        {
            if (graphic == null || source == null)
                return false;
            if (!TryGetDictInteger(source, "定位面", out int face) || graphic.BaseFace != face)
                return false;
            if (!TryGetDictDouble(source, "定位面距基准面距离", out double distance)
                || !ApproximatelyEqual(graphic.BaseOffsetX, distance))
                return false;
            if (!TryGetDictDouble(source, "设计齿宽", out double width)
                || !ApproximatelyEqual(graphic.BaseWidth, width))
                return false;
            // 齿顶圆直径可能由结果数组回写；回写后仍须为有效正数并已同步到真实图形。
            if (!TryGetDictDouble(source, "齿顶圆直径[da]", out double outerDiameter)
                || outerDiameter <= 0
                || !ApproximatelyEqual(graphic.BaseOuterDiameter, outerDiameter))
                return false;
            if (!TryGetDictDouble(source, "Y方向偏移", out double yOffset)
                || !ApproximatelyEqual(graphic.BaseOffsetY, yOffset))
                return false;
            return true;
        }

        private static bool MatchesDrawCycloidWheel(
            DrawCycloidWheel? graphic,
            CTANCycloidPinion? source)
        {
            if (graphic == null || source == null)
                return false;
            if (!TryGetDictInteger(source, "定位面", out int face) || graphic.BaseFace != face)
                return false;
            if (!TryGetDictDouble(source, "定位面距基准面距离", out double distance)
                || !ApproximatelyEqual(graphic.BaseOffsetX, distance))
                return false;
            if (!ShaftAssemblyLinks.TryResolveCycloidGeometry(
                    source,
                    out double tipDiameter,
                    out double rootDiameter,
                    out double width,
                    out _))
                return false;
            if (!ApproximatelyEqual(graphic.BaseOuterDiameter, tipDiameter)
                || !ApproximatelyEqual(graphic.BaseWidth, width)
                || !ApproximatelyEqual(graphic.TipRadius, tipDiameter / 2d)
                || !ApproximatelyEqual(graphic.RootRadius, rootDiameter / 2d))
                return false;
            return true;
        }

        private static bool MatchesDrawNeedleBearing(
            DrawBearing? graphic,
            CTANSlewingBearing? source)
        {
            if (graphic == null || source == null)
                return false;
            if (graphic.BearingType != "滚针轴承")
                return false;
            if (!TryGetDictInteger(source, "轴承类型", out int type)
                || type != CTANBearing.NeedleBearing)
                return false;
            if (!TryGetDictInteger(source, "轴承定位面", out int face) || graphic.BaseFace != face)
                return false;
            if (!TryGetDictDouble(source, "轴承定位面距基准面距离", out double distance)
                || !ApproximatelyEqual(graphic.BaseOffsetX, distance))
                return false;
            if (!TryGetDictDouble(source, "轴承宽度Bc", out double width)
                || !ApproximatelyEqual(graphic.BaseWidth, width))
                return false;
            if (!TryGetDictDouble(source, "轴承内径Fw", out double innerDiameter)
                || !ApproximatelyEqual(graphic.BaseInnerDiameter, innerDiameter))
                return false;
            if (!TryGetDictDouble(source, "轴承外径Ew", out double outerDiameter)
                || !ApproximatelyEqual(graphic.BaseOuterDiameter, outerDiameter))
                return false;
            return true;
        }
        private void SetCalculationFailure(string reason)
        {
            mLastCalculationInvalidReason = string.IsNullOrWhiteSpace(reason)
                ? "曲轴系计算未完成。"
                : reason;
            mLastCalculationSucceeded = false;
            ClearStressChart();
        }
        private void ClearStressChart()
        {
            try
            {
                mCrankShaft?.mLineChartPage?.Clear("曲轴应力计算未完成，暂无可用曲线数据。");
            }
            catch
            {
                // 清除旧曲线失败时保留计算失败状态与原因。
            }
        }
        /// <summary>
        /// 在调用 GetForceAndForceLocation 前按原生接口实际写入合同计算安全上界。
        /// C++ GetForceAndForceLocation 无容量参数：先按 count=2*NodeList.size() 写 X 共 count 个 double、
        /// 写 Y 共 2*count 个 double（弯曲/剪切成两块），最后才回填 count。
        /// C++ TANShaftSystem 最终节点集合 = 原始轴段输入节点（轴段数+1）+ 每部件一个 BC 点
        /// （固定 1 个渐开线齿轮 + 2 个摆线轮 + 最多每个输入轴承 1 个锥轴承点）+ 至多 1 个补充约束点。
        /// 这里用 checked 计算上界并动态分配，写后只做数据合同校验，不把写后检查当越界防护。
        /// </summary>
        private bool TryComputeForceLocationBufferCapacity(
            out int positionCapacity,
            out int forceValueCapacity,
            out string failureReason)
        {
            positionCapacity = 0;
            forceValueCapacity = 0;
            failureReason = string.Empty;
            try
            {
                Shaft? shaft = mCrankShaft?.mShaftDesignPage?.currentShaft;
                string sectionError = CTANCrankShaft.ValidateNativeOriginalSections(
                    shaft,
                    out List<DrawAxisDimension> sourceSections,
                    out _);
                if (!string.IsNullOrEmpty(sectionError))
                {
                    failureReason = "无法读取曲轴应力结果：" + sectionError;
                    return false;
                }
                CTANRVSet? rvSet = mBelongedSet;
                if (rvSet == null)
                {
                    failureReason = "曲轴系未关联整机数据，无法读取曲轴应力结果。";
                    return false;
                }
                int inputNodeCount = 0;
                if (mCrankShaft?.mIntDivisionIndexList != null && mCrankShaft.mIntDivisionIndexList.Length > 0)
                    inputNodeCount = mCrankShaft.mIntDivisionIndexList[0];
                if (inputNodeCount <= 0)
                {
                    failureReason = "曲轴输入数据尚未准备完成，无法读取曲轴应力结果。";
                    return false;
                }
                long originNodeUpperBound = Math.Max((long)inputNodeCount, (long)sourceSections.Count + 1);
                long bearingCount = ActiveShaftSupports().Count;
                if (rvSet.mBearingComponentDivisionIndexList != null
                    && rvSet.mBearingComponentDivisionIndexList.Length > 0)
                {
                    long configuredBearingCount = rvSet.mBearingComponentDivisionIndexList[0];
                    if (configuredBearingCount < 0)
                    {
                        failureReason = "曲轴系轴承输入数量非法，无法读取曲轴应力结果。";
                        return false;
                    }
                    bearingCount = Math.Max(bearingCount, configuredBearingCount);
                }
                long componentNodeUpperBound = checked(3 + bearingCount);
                long maxSolverNodeCount = checked(originNodeUpperBound + componentNodeUpperBound + 1);
                long maxCoordinateCount = checked(maxSolverNodeCount * 2);
                long maxForceValueCount = checked(maxCoordinateCount * 2);
                if (maxSolverNodeCount <= 0
                    || maxCoordinateCount <= 0
                    || maxForceValueCount <= 0
                    || maxCoordinateCount > Array.MaxLength
                    || maxForceValueCount > Array.MaxLength)
                {
                    failureReason = "曲轴轴段或轴承数量超出可安全计算范围，未读取曲轴应力结果。";
                    return false;
                }
                positionCapacity = checked((int)maxCoordinateCount);
                forceValueCapacity = checked((int)maxForceValueCount);
                return true;
            }
            catch (OverflowException)
            {
                failureReason = "曲轴轴段或轴承数量超出可安全计算范围，未读取曲轴应力结果。";
                return false;
            }
        }
        private void PlottingAxialStresses()
        {
            ////获取计算的应力值进行绘图////
            if (!TryComputeForceLocationBufferCapacity(
                out int positionCapacity,
                out int forceValueCapacity,
                out string capacityError))
            {
                SetCalculationFailure(capacityError);
                return;
            }
            double[] tmpForce;
            double[] tmpForceLocation;
            try
            {
                tmpForceLocation = new double[positionCapacity];
                tmpForce = new double[forceValueCapacity];
            }
            catch (Exception ex)
            {
                SetCalculationFailure("曲轴应力结果数据空间不足：" + ex.Message);
                return;
            }
            int[] CoordinateNumber = new int[1];
            try
            {
                GetForceAndForceLocation(ref CoordinateNumber[0], ref tmpForceLocation[0], ref tmpForce[0]);
            }
            catch (Exception ex)
            {
                SetCalculationFailure("获取曲轴应力结果异常：" + ex.Message);
                return;
            }

            int tmp = CoordinateNumber[0];
            if (tmp <= 0)
            {
                SetCalculationFailure("曲轴应力计算结果为空（节点数为 0），未生成应力曲线。");
                return;
            }
            if ((tmp & 1) != 0)
            {
                SetCalculationFailure("曲轴应力计算结果节点数无效（节点数必须为偶数）：" + tmp + "。");
                return;
            }
            if (tmp > positionCapacity || tmp > forceValueCapacity / 2)
            {
                SetCalculationFailure("曲轴应力计算结果节点数超出可安全显示范围（节点数 " + tmp
                    + "，可显示上限 " + positionCapacity + "）。");
                return;
            }
            for (int i = 0; i < tmp; i++)
            {
                double location = tmpForceLocation[i];
                if (!double.IsFinite(location))
                {
                    SetCalculationFailure("曲轴应力曲线位置数据包含非有限值，未生成应力曲线。");
                    return;
                }
                if (location < 0)
                {
                    SetCalculationFailure("曲轴应力曲线位置数据无效（存在负坐标），未生成应力曲线。");
                    return;
                }
                if (i > 0 && location < tmpForceLocation[i - 1])
                {
                    SetCalculationFailure("曲轴应力曲线位置数据无效（未按轴向非递减排列），未生成应力曲线。");
                    return;
                }
                if ((i & 1) == 1 && location != tmpForceLocation[i - 1])
                {
                    SetCalculationFailure("曲轴应力曲线位置数据无效（节点交错位置对不一致），未生成应力曲线。");
                    return;
                }
            }
            double totalLength = 0;
            Shaft? currentShaft = mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (currentShaft != null
                && string.IsNullOrEmpty(CTANCrankShaft.ValidateNativeOriginalSections(currentShaft, out _, out totalLength))
                && totalLength > 0)
            {
                double tolerance = Math.Max(1.0, Math.Abs(totalLength)) * 1e-6;
                if (tmpForceLocation[tmp - 1] > totalLength + tolerance)
                {
                    SetCalculationFailure("曲轴应力曲线位置数据超出轴段总长范围，未生成应力曲线。");
                    return;
                }
            }
            for (int i = 0; i < tmp * 2; i++)
            {
                if (!double.IsFinite(tmpForce[i]))
                {
                    SetCalculationFailure("曲轴应力计算结果包含非有限应力值，未生成应力曲线。");
                    return;
                }
            }
            tmpForceLocation = tmpForceLocation.Take(tmp).ToArray();
            tmpForce = tmpForce.Take(tmp * 2).ToArray();//两种应力

            double[] tmpBendingNormalStress = new double[tmp];
            double[] tmpShearStress = new double[tmp];
            for (int i = 0; i < tmp; i++)
            {
                tmpBendingNormalStress[i] = tmpForce[i];
                tmpShearStress[i] = tmpForce[i + tmp];
            }
            int j = 0;
            double[] YBendingNormalStress = new double[tmp];
            double[] YShearStress = new double[tmp];
            for (int i = 0; i < tmp / 2; i++)
            {
                YBendingNormalStress[j] = tmpBendingNormalStress[i];
                YShearStress[j] = tmpShearStress[i];
                j++;
                YBendingNormalStress[j] = tmpBendingNormalStress[i + tmp / 2];
                YShearStress[j] = tmpShearStress[i + tmp / 2];
                j++;
            }

            double[][] X = new double[][]
            {
                tmpForceLocation,
                tmpForceLocation
            };
            double[][] Y = new double[][]
            {
                YBendingNormalStress,
                YShearStress
            };
            string[][] CODE = new string[][]
            {
                new string[]{"偏离基准距离X/mm", "应力F/MPa", "轴受力图", "弯曲正应力", "剪应力"},
                new string[]{"偏离基准距离X/mm", "应力F/MPa", "轴受力图", "弯曲正应力", "剪应力"},
            };
            try
            {
                mCrankShaft.mLineChartPage.Load(X, Y, CODE);
            }
            catch (Exception ex)
            {
                SetCalculationFailure("绘制曲轴应力曲线异常：" + ex.Message);
                return;
            }
            mLastCalculationInvalidReason = string.Empty;
            mLastCalculationSucceeded = true;
        }
        private void UpdateShaftDiameterAndLength(double tmpDiameter, double tmpLength)
        {
            //int tmpShaftSecCount = mCrankShaft.mShaftDesignPage.currentShaft.AxisSections.Count();
            int tmpShaftSecCount = 1;
            int tmpStartIndex = 0;
            //申请整形输入数组空间
            mCrankShaft.mIntDivisionIndexList = new int[10 + CTANCrankShaft.mSecTypeToRCDataList.Length + tmpShaftSecCount];
            //整形数据转换
            //写入节点数
            mCrankShaft.mIntDivisionIndexList[0] = tmpShaftSecCount + 1;//节点数           
            //写入截面类型对应的数据长度
            mCrankShaft.mIntDivisionIndexList[mCrankShaft.IntShaftRCDataCountIndex] = 10;//1-截面类型对应的数据长度起始索引
            tmpStartIndex = mCrankShaft.mIntDivisionIndexList[1];
            Array.Copy(CTANCrankShaft.mSecTypeToRCDataList, 0, mCrankShaft.mIntDivisionIndexList, tmpStartIndex, CTANCrankShaft.mSecTypeToRCDataList.Length);
            //写入实际轴的截面类型
            mCrankShaft.mIntDivisionIndexList[mCrankShaft.IntShaftTypeInIntStartIndex] = mCrankShaft.mIntDivisionIndexList[1] + CTANCrankShaft.mSecTypeToRCDataList.Length;//2-轴各轴段截面类型起始索引
            tmpStartIndex = mCrankShaft.mIntDivisionIndexList[2];
            for (int i = 0; i < tmpShaftSecCount; i++)
            {
                //mCrankShaft.mIntDivisionIndexList[tmpStartIndex + i] = mCrankShaft.mShaftDesignPage.currentShaft.AxisSections[i].GetSectionType();
                mCrankShaft.mIntDivisionIndexList[tmpStartIndex + i] = 1;
            }
            //双精度数据转换
            //写入节点坐标
            tmpStartIndex = 0;
            mCrankShaft.mIntDivisionIndexList[mCrankShaft.IntCoorStartInIntListIndex] = tmpStartIndex;
            //写入轴的基础数据
            List<double> tmpData = new List<double>();//轴的所有数据临时存储
            tmpData.Add(0);//轴段起点偏移基准面的值
            tmpStartIndex++;
            for (int i = 0; i < tmpShaftSecCount; i++)
            {
                tmpData.Add(tmpLength);
                tmpStartIndex++;
            }
            //写入轴向指向
            mCrankShaft.mIntDivisionIndexList[mCrankShaft.IntShaftDirectStartInIntListIndex] = tmpStartIndex;
            for (int i = 0; i < mCrankShaft.mShaftDirect.Length; i++)
            {
                tmpData.Add(mCrankShaft.mShaftDirect[i]);

                tmpStartIndex++;
            }
            //写入材料参数
            mCrankShaft.mIntDivisionIndexList[mCrankShaft.IntShaftMatStartInIntListIndex] = tmpStartIndex;
            for (int i = 0; i < mCrankShaft.mShaftMat.Length; i++)
            {
                tmpData.Add(mCrankShaft.mShaftMat[i]);
                tmpStartIndex++;
            }
            //写入截面实常数参数
            mCrankShaft.mIntDivisionIndexList[mCrankShaft.IntSecRealConstStartInIntListIndex] = tmpStartIndex;
            for (int i = 0; i < tmpShaftSecCount; i++)
            {
                tmpData.Add(tmpDiameter);
                tmpStartIndex++;
            }
            mCrankShaft.mInputDoubleDataStorage = tmpData.ToArray();
        }
    }
}
