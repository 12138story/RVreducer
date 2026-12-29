using HandyControl.Controls;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using MessageBox = System.Windows.MessageBox;
using Window = System.Windows.Window;

namespace RVReducerDesignApp
{
    
    public class CTANBearing : CTANBasicContentPageObj
    {
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "RecommondBearingLife", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern int RecommondBearingLife(ref double Indata, ref double OutData, IntPtr[] OutCodes, int maxCount, int maxLen);
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "CalBearingLife", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern void CalBearingLife(ref double Indata, ref double OutData);
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "CalCustomBearingLife", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern int CalCustomBearingLife(ref double Indata, ref double OutData);
        public WPFBearings.BearingDataWindow mBearingData;
        //= new WPFBearings.BearingDataWindow();
        //public TreeViewItem mCycloidGearTree = new TreeViewItem() { Header = "摆线轮" };
        public static string[] mDeepGrooveBallAndNeedleBearingInputParaText = new string[]{
            "基本额定动载荷Cr", "N" ,
            "基本额定静载荷C0r", "N"
        };
        public static string[] mTaperedRollerBearingInputParaText = new string[]{
            "基本额定动载荷Cr", "N" ,
            "基本额定静载荷C0r", "N",
            "计算系数e","",
            "计算系数Y","",
            "计算系数Y0",""
        };
        public static string[] mDeepGrooveBallBearingStructParaText = new string[]{
            "轴承宽度B", "毫米" ,
            "轴承内径d", "毫米",
            "轴承外径D", "毫米",
        };
        public static string[] mNeedleBearingStructParaText = new string[]{
            "轴承宽度Bc", "毫米",
            "轴承内径Fw", "毫米",
            "轴承外径Ew", "毫米"
        };
        public static string[] mTaperedRollerBearingStructParaText = new string[]{
            "轴承宽度T", "毫米" ,
            "作用点距离左端面距离a", "毫米",
            "轴承内径d", "毫米",
            "轴承外径D", "毫米",
            "轴承宽度B", "毫米",
            "轴承宽度C", "毫米",
        };
        public static string[] mAngularContactBallBearingStructParaText = new string[]{
            "轴承宽度B", "毫米" ,
            "轴承内径d", "毫米",
            "轴承外径D", "毫米",
            "接触角","度"
        };
        private static string[] mBearingLocationParaText = new string[]
        {
            "轴承定位面", "" ,
            "轴承定位面距基准面距离", "毫米" ,        
            "轴承朝向", ""
        };
        private static string[] mInputLoadText = new string[]{
            "转速","转每分钟",
            "径向力", "牛" ,
            "轴向力", "牛",
            "预期寿命","小时"
        };
        private static string[] mOtherText = new string[]{
            "轴承类型",
            "轴承作用点对应面类型",
            "Y方向偏移"
        };
        public static string[] mBearingTypeText = new string[]{
            "深沟球轴承","滚针轴承","圆锥滚子轴承", "角接触球轴承","自定义轴承"
        };
        public static string[] mCustomBearingInputParaText = new string[]{
            "类型","",
            "列数","",
            "轴承内径d", "毫米",
            "轴承外径D", "毫米",
            "轴承宽度B", "毫米",
            "基本额定动载荷Cr", "N" ,
            "基本额定静载荷C0r", "N",
            "接触角","deg",
            "bm系数","",
            "滚子数Z","",
            "节圆直径Dpw", "毫米",
            "滚动体直径Dw", "毫米",
            "滚子总长度L", "毫米",
            "滚子倒角r", "毫米",
        };
        //0-深沟球轴承，1-滚针轴承，2-圆锥滚子轴承
        //public CTANControlGrid[,] mInputTextGridTable = new CTANControlGrid[3, 3];
        //轴承定位数据
        public double[] mLocationData=new double[4];

        public Grid[] mContentGridList=new Grid[3] { new Grid(), new Grid(), new Grid() };
        //不同轴承的内容布局网格
        public CTANGrid[] mBearingInputGridList;
        //轴承的所有内容控件
        public CTANGridWithControl[][] mBearingInputGridTable;
        
        private ContentControl mInputContent=new ContentControl();
        //private ComboBox pmBearingComboBox = new ComboBox();
        //private Grid pmBearingHeadGrid = new Grid();
        //轴承类型和定位标识符
        public static int DeepGrooveBallBearing = 1001;
        public static int NeedleBearing = 1002;
        public static int TaperedRollerBearing = 1003;
        public static int AngularContactBallBearing = 1004;
        public static int CustomBearing = 1005;

        public static int BearingLeftBase = 1;
        public static int BearingMiddleBase = 0;
        public static int BearingRightBase = -1;
        //轴承朝向，对于圆锥滚子轴承，确定了附加轴向力方向
        public static int BearingExForceToRightNotation = 1;
        public static int BearingExForceToLeftNotation = -1;
        private static BitmapImage[] pmTaperedRollerBearingImageSource = new BitmapImage[4] {
            new BitmapImage(new Uri(@"\Resource\Figure\Bearing\DeepGrooveBallBearing.png", UriKind.RelativeOrAbsolute)),
            new BitmapImage(new Uri(@"\Resource\Figure\Bearing\NeedleBearing.png", UriKind.RelativeOrAbsolute)),
            new BitmapImage(new Uri(@"\Resource\Figure\Bearing\TaperedRollerBearing.png", UriKind.RelativeOrAbsolute)),
            new BitmapImage(new Uri(@"\Resource\Figure\Bearing\AngularContactBallBearing.png", UriKind.RelativeOrAbsolute))
        };
        public CTANRVSet mBelongedSet;//所属的RV减速器
        // 曲轴端支承语义：1=左端，2=右端，0=未指定；仅作为定位/持久化元数据，不进入轴承寿命计算字典。
        internal const int ShaftEndRoleUnspecified = 0;
        internal const int ShaftEndRoleLeft = 1;
        internal const int ShaftEndRoleRight = 2;
        internal int ShaftEndRole { get; set; }
        internal bool IsShaftReserve { get; set; }
        // 主轴承端别：独立于曲轴 ShaftEndRole，仅作为主轴左右端主轴承的身份元数据。
        internal const int MainBearingSideUnspecified = 0;
        internal const int MainBearingSideLeft = 1;
        internal const int MainBearingSideRight = 2;
        internal int MainBearingSide { get; set; }
        private CTANButton mImportBearingButton=new CTANButton("从数据库导入");//从数据库导入按钮
        private CTANButton mBearingRecommendButton = new CTANButton("轴承推荐");//推荐轴承
        private CTANButton mBearingCalculateButton = new CTANButton("轴承寿命计算");//推荐轴承
        private CTANTextBox mLifeTextBox;
        internal void PresentMainBearingEditor(CTANScrollPage viewport) =>
            Views.ShellMainBearingWorkspace.InstallSide(this, viewport, mSelectBearingComboBox, mInputContent,
                mImportBearingButton, mBearingRecommendButton, mBearingCalculateButton, mLifeTextBox);
        internal string LifeDisplayText => mLifeTextBox?.Text ?? "未计算";
        internal const string LifeResultInvalidatedText = "请重算";
        private const string LifeNotCalculatedText = "未计算";
        internal const string CandidateInvalidatedMessage = "轴承工况已变更，原推荐候选已失效，请重新推荐。";
        private readonly List<CTANDouble> mTrackedConditionValues = new List<CTANDouble>();
        private int mResultInvalidationSuppressionDepth;
        private bool mPendingConditionInvalidation;
        private string mPendingConditionInvalidationReason = string.Empty;
        private bool mIsInvalidatingResults;
        //输出页面
        private BearingRecommondPage mBearingRecommondPage = new BearingRecommondPage();
        private Frame mFrameForBearingRecommond = new Frame();
        private CTANComboBox mSelectBearingComboBox;
        //public static int[] mDivisionIndexList = new int[]
        //{
        //    20,//单个轴承输入数据存储量
        //    10,//定位尺寸起始索引
        //};

        private Image pmImg=new Image();
        private Image mImagePropertyPage;// 在类中添加一个成员变量来保存属性页面的图片控件
        public DrawBearing CanvasGraphic { get; set; }
        public CTANBearing()
        {
            //mTreeViewItem = new TreeViewItem() { Header = "转臂轴承", Name = "转臂轴承" };
            mTreeViewItem.DataContext = this;
            mTreeViewItem.Header = "轴承";
            mTreeViewItem.Name = "轴承";

            //定义数据存储字典
            //mPageGrid.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Auto);
            DefineDataStorageDictionary();
            // 仅对新构造对象提供合法可编辑的默认类型；恢复工程时由字典恢复流程覆盖已保存值。
            if (mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? defaultTypeEntry)
                && defaultTypeEntry != null
                && defaultTypeEntry.Value == 0)
            {
                defaultTypeEntry.Value = DeepGrooveBallBearing;
            }
            SetInputPage();
            SetBearingPropertyPage();
            mDataStorageDict["轴承作用点对应面类型"].Value = BearingLeftBase;

            mBearingRecommondPage.OutAssignDictPtr = mDataStorageDict; // 传递数据字典
            mBearingRecommondPage.TargetBearing = this;
            mDataStorageDict["转速"].Value = 2000;
            mDataStorageDict["轴向力"].Value = 740;
            mDataStorageDict["径向力"].Value = 1750;
            mDataStorageDict["预期寿命"].Value = 6700;
            //轴承结构参数

            //2D页面
            mExamplePageGrid.Children.Add(pmImg);

            //输出页面
            mFrameForBearingRecommond.Content = mBearingRecommondPage;
            mOutputPageGrid.Children.Add(mFrameForBearingRecommond);
            AttachConditionInvalidationTracking();

        }
        private void AttachConditionInvalidationTracking()
        {
            if (mDataStorageDict == null)
                return;
            foreach (KeyValuePair<string, CTANDouble> pair in mDataStorageDict)
            {
                CTANDouble? value = pair.Value;
                if (value == null)
                    continue;
                if (mTrackedConditionValues.Any(existing => ReferenceEquals(existing, value)))
                    continue;
                mTrackedConditionValues.Add(value);
                value.PropertyChanged += OnBearingConditionPropertyChanged;
            }
        }

        private void OnBearingConditionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!string.IsNullOrEmpty(e.PropertyName)
                && !string.Equals(e.PropertyName, nameof(CTANDouble.Text), StringComparison.Ordinal))
            {
                return;
            }
            string reason = DescribeConditionChange(sender as CTANDouble);
            if (mResultInvalidationSuppressionDepth > 0)
            {
                mPendingConditionInvalidation = true;
                if (string.IsNullOrEmpty(mPendingConditionInvalidationReason))
                    mPendingConditionInvalidationReason = reason;
                return;
            }
            InvalidateComputedResults(reason);
        }

        private string DescribeConditionChange(CTANDouble? changed)
        {
            if (changed != null && mDataStorageDict != null)
            {
                foreach (KeyValuePair<string, CTANDouble> pair in mDataStorageDict)
                {
                    if (ReferenceEquals(pair.Value, changed) && !string.IsNullOrWhiteSpace(pair.Key))
                        return $"轴承参数“{pair.Key}”已变更，原推荐候选已失效，请重新推荐。";
                }
            }
            return CandidateInvalidatedMessage;
        }

        internal void InvalidateComputedResults(string? reason = null)
        {
            if (mIsInvalidatingResults)
                return;
            mIsInvalidatingResults = true;
            try
            {
                if (mLifeTextBox != null)
                {
                    string currentText = mLifeTextBox.Text ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(currentText)
                        && !string.Equals(currentText, LifeNotCalculatedText, StringComparison.Ordinal))
                    {
                        mLifeTextBox.Text = LifeResultInvalidatedText;
                        mLifeTextBox.ToolTip = BuildLifeResultInvalidatedToolTip(reason);
                    }
                }
                mBearingRecommondPage?.InvalidateCandidates(
                    string.IsNullOrWhiteSpace(reason) ? CandidateInvalidatedMessage : reason!);
            }
            finally
            {
                mIsInvalidatingResults = false;
            }
        }

        private static string BuildLifeResultInvalidatedToolTip(string? reason)
        {
            const string fullReason = "工况已变更，原寿命结果已失效，请重新计算。";
            if (string.IsNullOrWhiteSpace(reason))
                return fullReason;
            return fullReason + "变更原因：" + reason;
        }

        internal void BeginResultInvalidationSuppression()
        {
            mResultInvalidationSuppressionDepth++;
        }

        internal void EndResultInvalidationSuppression()
        {
            if (mResultInvalidationSuppressionDepth <= 0)
                return;
            mResultInvalidationSuppressionDepth--;
            if (mResultInvalidationSuppressionDepth > 0 || !mPendingConditionInvalidation)
                return;
            string reason = string.IsNullOrWhiteSpace(mPendingConditionInvalidationReason)
                ? CandidateInvalidatedMessage
                : mPendingConditionInvalidationReason;
            mPendingConditionInvalidation = false;
            mPendingConditionInvalidationReason = string.Empty;
            InvalidateComputedResults(reason);
        }

        internal bool TryValidateAndCommitForRecommendationApply(out string error)
        {
            error = string.Empty;
            if (mDataStorageDict == null)
            {
                error = "轴承参数未初始化。";
                return false;
            }
            var requiredKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (string label in sBearingRecommendInputLabels)
                requiredKeys.Add(label);
            foreach (string label in sStandardBearingInputLabels)
                requiredKeys.Add(label);
            foreach (string label in sTaperedBearingInputLabels)
                requiredKeys.Add(label);
            requiredKeys.Add("轴承类型");
            if (SafeGetDictValue("轴承类型") == CustomBearing)
            {
                foreach (string label in sCustomBearingLifeInputLabels)
                    requiredKeys.Add(label);
                requiredKeys.Add("轴承");
            }
            return ShellCalculationFreshness.TryValidateAndCommitActionInputs(this, requiredKeys, out error);
        }

        private const string DeepGrooveCatalogEstimateTitle = "深沟球轴承估算确认";
        private const string DeepGrooveCatalogEstimateMessage =
            "当前旧目录（普通轴承目录）缺少逐型号 f₀（f0）系数（以及节圆直径、滚动体直径），无法按 1001 深沟球轴承的轴向载荷系数进行精确计算。\n\n"
            + "继续操作将使用项目现有缺省系数，结果仅供估算；如需准确结果，请改用“自定义轴承”并输入准确参数（如节圆直径、滚动体直径及 f₀（f0）等）。\n\n"
            + "是否继续？";
        private const string DeepGrooveCatalogEstimateCancelledError =
            "已取消深沟球轴承按旧目录缺省系数的估算，未生成寿命结果或推荐候选；如需准确结果请改用自定义轴承输入准确参数。";

        private static bool RequiresDeepGrooveCatalogEstimateConfirmation(int typeCode, double axialForce)
        {
            return typeCode == DeepGrooveBallBearing && axialForce != 0;
        }

        private static bool ConfirmDeepGrooveCatalogEstimate()
        {
            MessageBoxResult result = System.Windows.MessageBox.Show(
                DeepGrooveCatalogEstimateMessage,
                DeepGrooveCatalogEstimateTitle,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            return result == MessageBoxResult.Yes;
        }

        private void SetBearingPropertyPage()
        {
            mImagePropertyPage = new Image();
            // 设置放大镜
            Magnifier customMagnifier = new Magnifier
            {
                Scale = 6,
                HorizontalOffset = -99,
                VerticalOffset = -99
            };
            Magnifier.SetInstance(mImagePropertyPage, customMagnifier);
            mPropertyGrid.Children.Add(mImagePropertyPage); ;
        }
        private void DefineDataStorageDictionary()
        {
            mDataStorageDict.SetDataStorageDictionary(0, 2, mInputLoadText.Count() / 2, mInputLoadText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mTaperedRollerBearingInputParaText.Count() / 2, mTaperedRollerBearingInputParaText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mDeepGrooveBallBearingStructParaText.Count() / 2, mDeepGrooveBallBearingStructParaText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mNeedleBearingStructParaText.Count() / 2, mNeedleBearingStructParaText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mTaperedRollerBearingStructParaText.Count() / 2, mTaperedRollerBearingStructParaText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mBearingLocationParaText.Count() / 2, mBearingLocationParaText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mAngularContactBallBearingStructParaText.Count() / 2, mAngularContactBallBearingStructParaText);
            mDataStorageDict.SetDataStorageDictionary(0, 2, mCustomBearingInputParaText.Count() / 2, mCustomBearingInputParaText);
            
            for (int i = 0; i < mOtherText.Count(); i++)
            {
                mDataStorageDict.Add(mOtherText[i], new CTANDouble() { Value = 0 });
            }
        }
        
        ////单个轴承输入页面生成
        //private void SetInputPageGridForOneBearing(string[] InGroupHead,string[][] InStringTable,out CTANGridWithControl[] OutControlGridList, out CTANGrid OutGrid)
        //{
        //    //生成布局网格
        //    int tmpControlGridCount = InStringTable.GetLength(0);
        //    int tmpControlGridRowCount = 0 ; //Grid控件行数+1因为有1行要放表头
        //    int tmpControlGridColumnCount = 3; //Grid控件列数，3列 有1列放输入框
        //    OutGrid =new CTANGrid();
        //    OutGrid.SetGridRowAndColumn(tmpControlGridCount, 1);
        //    OutControlGridList= new CTANGridWithControl[InGroupHead.Length];
        //    //设定表头
        //    for (int i = 0; i < InStringTable.GetLength(0); i++)
        //    {                
        //        tmpControlGridRowCount = InStringTable[i].Length/2 + 1;//Grid控件行数+1因为有1行要放表头
        //        OutControlGridList[i] = new CTANGridWithControl(tmpControlGridRowCount, tmpControlGridColumnCount);
        //        //设定表头
        //        OutControlGridList[i].SetGridControlByCreateDisplayTextBox(0, 0, mHeadText.Length, mHeadText);
        //        //设定输入项及对应显示项
        //        OutControlGridList[i].CreatPureTextObjByInputTextStringList(1, [0, 1], [2], 0, InStringTable[i]);
        //        //进行数据绑定
        //        OutControlGridList[i].BingdingGridFromDict(1, InStringTable[i].Count() / 2, 2, mDataStorageDict);
        //        //封装到Group并放进OutGrid
        //        OutControlGridList[i].SetGroupInGrid(i, 0, InGroupHead[i], OutGrid);
        //    }
        //}


        //所有轴承页面生成
        private void SetInputPageGridForAllBearing()
        {
            
            int tmpDefinedBearingTypeCount = mBearingTypeText.Length;
            CTANBasicFunction.CreatObjectList(tmpDefinedBearingTypeCount,out mBearingInputGridList);

            string[][] tmpStringTable= new string[4][];
            //CTANBasicFunction.CreatObjectList(tmpDefinedBearingTypeCount, out mBearingInputGridTable);
            //mBearingInputGridTable =new CTANGridWithControl[tmpStringTable.GetLength(0)][];
            CTANBasicFunction.CreatObjectTable(tmpDefinedBearingTypeCount, 4, out mBearingInputGridTable);
            //深沟球轴承
            tmpStringTable[0] = mDeepGrooveBallAndNeedleBearingInputParaText;//强度参数
            tmpStringTable[1] = mDeepGrooveBallBearingStructParaText;//结构参数
            tmpStringTable[2] = mInputLoadText;//载荷参数
            tmpStringTable[3] = mBearingLocationParaText;//定位参数

            //CTANBasicFunction.CreatObjectList(tmpStringTable.Length, out mBearingInputGridTable[0]);
            CTANGridWithControl.SetStandartInputPageGrid(["强度参数", "结构参数", "载荷参数", "定位参数"], mHeadText, tmpStringTable,mDataStorageDict, mBearingInputGridTable[0], mBearingInputGridList[0]);
            //滚针轴承
            tmpStringTable[1] = mNeedleBearingStructParaText;
            //CTANBasicFunction.CreatObjectList(tmpStringTable.Length, out mBearingInputGridTable[1]);
            CTANGridWithControl.SetStandartInputPageGrid(["强度参数", "结构参数", "载荷参数", "定位参数"], mHeadText, tmpStringTable, mDataStorageDict, mBearingInputGridTable[1], mBearingInputGridList[1]);
            //设定圆锥滚子轴承
            tmpStringTable[0] = mTaperedRollerBearingInputParaText;
            tmpStringTable[1] = mTaperedRollerBearingStructParaText;
            CTANGridWithControl.SetStandartInputPageGrid(["强度参数", "结构参数", "载荷参数", "定位参数"], mHeadText, tmpStringTable, mDataStorageDict, mBearingInputGridTable[2], mBearingInputGridList[2]);
            //设定角接触球轴承
            tmpStringTable[0] = mDeepGrooveBallAndNeedleBearingInputParaText;//强度参数
            tmpStringTable[1] = mAngularContactBallBearingStructParaText;
            CTANGridWithControl.SetStandartInputPageGrid(["强度参数", "结构参数", "载荷参数", "定位参数"], mHeadText, tmpStringTable, mDataStorageDict, mBearingInputGridTable[3], mBearingInputGridList[3]);
            
            //自定义轴承
            CTANGridWithControl.SetStandartInputPageGrid(["强度参数", "结构参数", "载荷参数", "定位参数"], mHeadText, tmpStringTable, mDataStorageDict, mBearingInputGridTable[4], mBearingInputGridList[4]);
            for (int i = 0; i < tmpDefinedBearingTypeCount; i++)
            {
                SetLocationComboBoxes(mBearingInputGridTable[i][3]);
                Grid.SetRow(mBearingInputGridList[i], 1);
                Grid.SetColumn(mBearingInputGridList[i], 0);
                //for (int j = 0; j < mBearingInputGridTable[i].Length; j++)
                //{
                //    mBearingInputGridTable[i][j].SetGridDefaultRowHeight();
                //}

            }


        }
        // 新增：设置定位参数的下拉框
        private void SetLocationComboBoxes(CTANGridWithControl InLocationGrid)
        {
            // 注意：由于 AssignControlToGrid 只在位置为空时才添加控件，
            // 需要先替换掉原有的 TextBox，这里我们直接操作控件

            // 获取"轴承定位面"所在的行索引
            int rowIndex1 = InLocationGrid.mRowNameToIndex["轴承定位面"];
            // 获取"轴承朝向"所在的行索引  
            int rowIndex2 = InLocationGrid.mRowNameToIndex["轴承朝向"];

            // 移除原有控件并创建新的 ComboBox
            ReplaceTextBoxWithComboBox(InLocationGrid, rowIndex1, 2,
                [-1, 0, 1], ["右端面", "中间点", "左端面"], "轴承定位面");
            ReplaceTextBoxWithComboBox(InLocationGrid, rowIndex2, 2,
                [-1, 1], ["反向", "正向"], "轴承朝向");
        }

        // 新增：替换 TextBox 为 ComboBox
        private void ReplaceTextBoxWithComboBox(CTANGridWithControl InGrid, int InRowIndex, int InColumnIndex,
            int[] InComboBoxID, string[] InComboBoxDisplayString, string InBindingKey)
        {
            // 移除原有控件
            if (InGrid.mControlTable[InRowIndex][InColumnIndex] != null)
            {
                var oldControl = InGrid.mControlTable[InRowIndex][InColumnIndex].mObject as UIElement;
                if (oldControl != null)
                {
                    InGrid.Children.Remove(oldControl);
                }
                InGrid.mControlTable[InRowIndex][InColumnIndex] = null;
            }

            // 创建新的 ComboBox
            CTANComboBox tmpComboBox = new CTANComboBox(InComboBoxID, InComboBoxDisplayString);

            // 添加到控件表
            InGrid.mControlTable[InRowIndex][InColumnIndex] = new CTANObject();
            InGrid.mControlTable[InRowIndex][InColumnIndex].SetStorageObj(tmpComboBox);

            // 添加到 Grid
            Grid.SetRow(tmpComboBox, InRowIndex);
            Grid.SetColumn(tmpComboBox, InColumnIndex);
            InGrid.Children.Add(tmpComboBox);

            // 绑定数据
            mDataStorageDict[InBindingKey].SetDataBingingToComboBox(tmpComboBox);
        }
        //设置输入页面
        private void SetInputPage()
        {
            //生成所有轴承的输入界面
            SetInputPageGridForAllBearing();
            //轴承导入界面的生成
            mInputPageGrid.SetGridRowAndColumn(3, 1);
            CTANGridWithControl tmpFirstRowInputGrid = new CTANGridWithControl();
            tmpFirstRowInputGrid.SetGridRowAndColumn(1, 3);
            //轴承类型下拉项
            tmpFirstRowInputGrid.SetGridControlByCreateDisplayTextBox(0, 0, "轴承类型");
            mSelectBearingComboBox = new CTANComboBox([DeepGrooveBallBearing, NeedleBearing, TaperedRollerBearing, AngularContactBallBearing, CustomBearing], mBearingTypeText);
            tmpFirstRowInputGrid.AssignControlToGrid(0, 1, mSelectBearingComboBox);
            //将ID值与输入Grid网络对应
            mSelectBearingComboBox.mIDToContentDict = new Dictionary<int, object>();
            mSelectBearingComboBox.mIDToContentDict[DeepGrooveBallBearing] = mBearingInputGridList[0];
            mSelectBearingComboBox.mIDToContentDict[NeedleBearing] = mBearingInputGridList[1];
            mSelectBearingComboBox.mIDToContentDict[TaperedRollerBearing] = mBearingInputGridList[2];
            mSelectBearingComboBox.mIDToContentDict[AngularContactBallBearing] = mBearingInputGridList[3];
            mSelectBearingComboBox.mIDToContentDict[CustomBearing] = mBearingInputGridList[4];

            // 为自定义轴承创建专属页面（如果可用），并覆盖默认映射
            try
            {
                var customPage = new RVReducerDesignApp.CustomBearingPage(mDataStorageDict);
                mSelectBearingComboBox.mIDToContentDict[CustomBearing] = customPage.mInputPageGrid;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"CustomBearingPage 创建失败: {ex.Message}\n{ex.StackTrace}", "错误");
            }
            //数据同步
            mDataStorageDict["轴承类型"].SetDataBingingToComboBox(mSelectBearingComboBox);
            //设定轴承切换消息函数
            mSelectBearingComboBox.SelectionChanged += SelectedBearingType_Changed;
            RefreshSelectedBearingTypeDisplay();
            //设定“从数据库导入”按钮事件
            mImportBearingButton.AddClickEvent(ImportDataBtn_Clicked);
            //导入按钮所在网格
            CTANGridWithControl tmpImportBearingGrid = new CTANGridWithControl();
            tmpImportBearingGrid.SetGridRowAndColumn(1, 2);
            tmpImportBearingGrid.AssignControlToGrid(0, 1, mImportBearingButton);
            tmpFirstRowInputGrid.AssignControlToGrid(0, 2, tmpImportBearingGrid);
            //导入第一行
            mInputPageGrid.Children.Add(tmpFirstRowInputGrid);
            //导入轴承输入控件
            Grid.SetRow(mInputContent, 1);
            mInputPageGrid.Children.Add(mInputContent);
            //在第三行添加推荐轴承和计算按钮
            mBearingRecommendButton.AddClickEvent(RecommendBearingBtn_Clicked);
            mBearingCalculateButton.AddClickEvent(CalculateBearingBtn_Clicked);
            CTANGridWithControl tmpRecommendBearingGrid = new CTANGridWithControl();
            tmpRecommendBearingGrid.SetGridRowAndColumn(1, 7);
            tmpRecommendBearingGrid.AssignControlToGrid(0, 3, mBearingCalculateButton);
            tmpRecommendBearingGrid.AssignControlToGrid(0, 1, mBearingRecommendButton);
            // 添加结果标签
            CTANTextBox resultLabel = new CTANTextBox(true, "轴承寿命：");
            tmpRecommendBearingGrid.AssignControlToGrid(0, 5, resultLabel);

            // 添加结果显示框
            mLifeTextBox = new CTANTextBox(true, "未计算");
            mLifeTextBox.Width = 80; // 设置宽度
            tmpRecommendBearingGrid.AssignControlToGrid(0, 6, mLifeTextBox);
            Grid.SetRow(tmpRecommendBearingGrid, 2);
            mInputPageGrid.Children.Add(tmpRecommendBearingGrid);
        }

        private void RecommendBearingBtn_Clicked(object sender, RoutedEventArgs e)
        {
            if (TryRecommendBearing(out string error))
            {
                System.Windows.MessageBox.Show("推荐成功！请前往计算结果页面查看");
            }
            else
            {
                System.Windows.MessageBox.Show(error, "轴承推荐失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static readonly string[] sBearingRecommendInputLabels = new[]
        {
            "轴承类型", "转速", "轴向力", "径向力", "预期寿命"
        };

        private static readonly string[] sStandardBearingInputLabels = new[]
        {
            "转速", "轴向力", "径向力", "基本额定动载荷Cr", "基本额定静载荷C0r"
        };

        private static readonly string[] sTaperedBearingInputLabels = new[]
        {
            "转速", "轴向力", "径向力", "基本额定动载荷Cr", "基本额定静载荷C0r",
            "计算系数e", "计算系数Y", "计算系数Y0"
        };

        // TryBuildCustomBearingInData 实际读取的 26 项：轴承（自定义轴承页）/布局/载荷/寿命修正等；
        // 不含未被寿命计算读取的外形尺寸 d/D/B 或预期寿命。
        private static readonly string[] sCustomBearingLifeInputLabels = new[]
        {
            "自定义轴承",
            "布置方式", "装配数量",
            "基本额定动载荷Cr", "基本额定静载荷C0r",
            "节圆直径Dpw", "滚动体直径Dw", "接触角",
            "列数", "滚子数Z", "bm系数",
            "滚子总长度L", "滚子倒角r", "滚子子类型", "滚子锥度角",
            "大端倒角rl", "小端倒角rs",
            "径向力", "轴向力", "转速",
            "疲劳载荷极限Cu", "润滑油粘度v", "污染等级", "膜厚比lambda", "极压添加剂", "可靠度"
        };

        /// <summary>
        /// 执行轴承推荐（输入校验、必要的 1001 轴向载荷估算确认、native 调用、候选列表刷新）。
        /// 失败时返回 false 并通过 error 说明原因，便于独立测试；估算确认框默认取消。
        /// </summary>
        internal bool TryRecommendBearing(out string error)
        {
            error = string.Empty;
            double rawType = SafeGetDictValue("轴承类型");

            if (!ShellCalculationFreshness.TryValidateAndCommitActionInputs(
                    this,
                    sBearingRecommendInputLabels,
                    out string inputError))
            {
                ClearBearingRecommendCandidates(rawType);
                error = inputError;
                return false;
            }

            rawType = SafeGetDictValue("轴承类型");
            // 每次推荐先清空旧候选，再按本次请求类型重置列，避免残留旧结果/旧列。
            ClearBearingRecommendCandidates(rawType);
            if (rawType == CustomBearing)
            {
                error = "自定义轴承（1005）不支持轴承推荐，请使用“轴承寿命计算”计算自定义寿命。";
                return false;
            }
            if (!TryMapStandardBearingType(rawType, out int requestedType))
            {
                error = "请选择有效的标准轴承类型（1001~1004）后再进行轴承推荐。";
                return false;
            }

            double speed = SafeGetDictValue("转速");
            double axialForce = SafeGetDictValue("轴向力");
            double radialForce = SafeGetDictValue("径向力");
            double targetLife = SafeGetDictValue("预期寿命");
            if (!IsFinitePositive(speed))
            {
                error = "转速必须为有限正数（大于 0）。";
                return false;
            }
            if (!IsFiniteNonNegative(axialForce) || !IsFiniteNonNegative(radialForce))
            {
                error = "轴向力和径向力必须为有限且非负的数值。";
                return false;
            }
            if (axialForce == 0 && radialForce == 0)
            {
                error = "轴向力和径向力不能同时为 0。";
                return false;
            }
            if (!IsFinitePositive(targetLife))
            {
                error = "预期寿命必须为有限正数（大于 0）。";
                return false;
            }
            if (RequiresDeepGrooveCatalogEstimateConfirmation(requestedType, axialForce)
                && !ConfirmDeepGrooveCatalogEstimate())
            {
                ClearBearingRecommendCandidates(rawType);
                error = DeepGrooveCatalogEstimateCancelledError;
                return false;
            }

            if (mBearingRecommondPage == null)
            {
                error = "轴承推荐结果页面未初始化。";
                return false;
            }

            const int maxCount = 100; // 最多100个轴承
            const int maxLen = 64;    // 每个编号最多64字节
            int stride = requestedType == TaperedRollerBearing ? 9 : 6;
            double[] Indata = new double[5]
            {
                requestedType,
                speed,
                axialForce,
                radialForce,
                targetLife
            };
            double[] OutData = new double[maxCount * 9];
            IntPtr[] OutCodes = new IntPtr[maxCount];
            int actualCount = 0;
            List<BearingRecommondPage.BearingData> bearingList = new List<BearingRecommondPage.BearingData>();

            try
            {
                for (int i = 0; i < maxCount; i++)
                {
                    OutCodes[i] = Marshal.AllocHGlobal(maxLen);
                }

                actualCount = RecommondBearingLife(ref Indata[0], ref OutData[0], OutCodes, maxCount, maxLen);
                if (actualCount < 0 || actualCount > maxCount)
                {
                    error = $"轴承推荐返回的候选数量无效（{actualCount}，允许范围 0~{maxCount}）。";
                    return false;
                }

                for (int i = 0; i < actualCount; i++)
                {
                    string code = Marshal.PtrToStringAnsi(OutCodes[i]) ?? string.Empty;
                    int baseIndex = i * stride;
                    var row = new BearingRecommondPage.BearingData
                    {
                        // 推荐行固定携带请求时的轴承类型，后续选用只按该类型处理，不根据 e>0 猜测类型。
                        TypeCode = requestedType,
                        Code = code,
                        d = OutData[baseIndex + 0],
                        D = OutData[baseIndex + 1],
                        B = OutData[baseIndex + 2],
                        Cr = OutData[baseIndex + 3],
                        C0r = OutData[baseIndex + 4],
                        Life = requestedType == TaperedRollerBearing ? OutData[baseIndex + 8] : OutData[baseIndex + 5]
                    };
                    if (requestedType == TaperedRollerBearing)
                    {
                        row.e = OutData[baseIndex + 5];
                        row.Y = OutData[baseIndex + 6];
                        row.Yo = OutData[baseIndex + 7];
                    }
                    if (!IsFinite(row.d) || !IsFinite(row.D) || !IsFinite(row.B)
                        || !IsFinite(row.Cr) || !IsFinite(row.C0r) || !IsFinite(row.Life)
                        || (requestedType == TaperedRollerBearing
                            && (!IsFinite(row.e) || !IsFinite(row.Y) || !IsFinite(row.Yo))))
                    {
                        error = "轴承推荐结果包含非有限数值，无法显示。";
                        return false;
                    }
                    bearingList.Add(row);
                }
            }
            catch (Exception ex)
            {
                error = "轴承推荐调用异常：" + ex.Message;
                return false;
            }
            finally
            {
                for (int i = 0; i < maxCount; i++)
                {
                    if (OutCodes[i] != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(OutCodes[i]);
                        OutCodes[i] = IntPtr.Zero;
                    }
                }
            }

            if (actualCount == 0)
            {
                error = "未返回候选轴承：当前条件下没有满足寿命要求的候选，或轴承数据库不可用/数据需核查。";
                return false;
            }

            if (SafeGetDictValue("轴承类型") != requestedType
                || SafeGetDictValue("转速") != speed
                || SafeGetDictValue("轴向力") != axialForce
                || SafeGetDictValue("径向力") != radialForce
                || SafeGetDictValue("预期寿命") != targetLife)
            {
                ClearBearingRecommendCandidates(rawType);
                error = "推荐计算期间轴承工况已变更，原候选结果已失效，请重新推荐。";
                return false;
            }

            mBearingRecommondPage.LoadRecommendationsForRequest(
                this,
                requestedType,
                speed,
                axialForce,
                radialForce,
                targetLife,
                bearingList);
            return true;
        }

        private void ClearBearingRecommendCandidates(double rawType)
        {
            if (mBearingRecommondPage == null)
                return;
            mBearingRecommondPage.ClearCandidates(rawType == TaperedRollerBearing);
        }

        private void CalculateBearingBtn_Clicked(object sender, RoutedEventArgs e)
        {
            if (!TryCalculateBearingLife(out string error))
            {
                System.Windows.MessageBox.Show(error, "轴承寿命计算失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 执行标准/自定义轴承寿命计算（输入校验、必要的 1001 轴向载荷估算确认、native 调用、结果文本刷新）。
        /// 失败时清除陈旧寿命文本，返回 false 并通过 error 给出原因；估算确认框默认取消。
        /// </summary>
        internal bool TryCalculateBearingLife(out string error)
        {
            error = string.Empty;
            try
            {
                if (!ShellCalculationFreshness.TryValidateAndCommitActionInputs(
                        this,
                        new[] { "轴承类型" },
                        out string typeInputError))
                {
                    return FailBearingLife(typeInputError, out error);
                }

                double rawType = SafeGetDictValue("轴承类型");
                if (rawType == CustomBearing)
                {
                    if (!ShellCalculationFreshness.TryValidateAndCommitActionInputs(
                            this,
                            sCustomBearingLifeInputLabels,
                            out string customInputError))
                    {
                        return FailBearingLife(customInputError, out error);
                    }
                    return TryCalculateCustomBearingLife(out error);
                }
                if (!TryMapStandardBearingType(rawType, out int typeCode))
                {
                    return FailBearingLife("请选择有效的轴承类型（标准 1001~1004，或自定义 1005）后再计算寿命。", out error);
                }

                if (!ShellCalculationFreshness.TryValidateAndCommitActionInputs(
                        this,
                        typeCode == TaperedRollerBearing
                            ? sTaperedBearingInputLabels
                            : sStandardBearingInputLabels,
                        out string inputError))
                {
                    return FailBearingLife(inputError, out error);
                }
                if (!BearingRatingUnits.TryConfirmForUse(this, out string ratingError))
                {
                    return FailBearingLife(
                        string.IsNullOrWhiteSpace(ratingError)
                            ? "轴承额定载荷单位尚未确认，无法计算寿命。"
                            : ratingError,
                        out error);
                }

                if (!TryGetDictValue("转速", out double speed) || !IsFinitePositive(speed))
                {
                    return FailBearingLife("转速必须为有限正数（大于 0）。", out error);
                }
                if (!TryGetDictValue("轴向力", out double axialForce) || !IsFiniteNonNegative(axialForce))
                {
                    return FailBearingLife("轴向力必须为有限非负数。", out error);
                }
                if (!TryGetDictValue("径向力", out double radialForce) || !IsFiniteNonNegative(radialForce))
                {
                    return FailBearingLife("径向力必须为有限非负数。", out error);
                }
                if (axialForce == 0 && radialForce == 0)
                {
                    return FailBearingLife("轴向力和径向力不能同时为 0。", out error);
                }
                if (!TryGetDictValue("基本额定动载荷Cr", out double cr) || !IsFinitePositive(cr))
                {
                    return FailBearingLife("基本额定动载荷Cr必须为有限正数（单位 N）。", out error);
                }
                if (!TryGetDictValue("基本额定静载荷C0r", out double c0r) || !IsFinitePositive(c0r))
                {
                    return FailBearingLife("基本额定静载荷C0r必须为有限正数（单位 N）。", out error);
                }

                double e = 0;
                double y = 0;
                double y0 = 0;
                if (typeCode == TaperedRollerBearing)
                {
                    if (!TryGetDictValue("计算系数e", out e) || !IsFinite(e)
                        || !TryGetDictValue("计算系数Y", out y) || !IsFinite(y)
                        || !TryGetDictValue("计算系数Y0", out y0) || !IsFinite(y0))
                    {
                        return FailBearingLife("圆锥滚子轴承的计算系数 e、Y、Y0 必须为有限数值。", out error);
                    }
                }
                if (RequiresDeepGrooveCatalogEstimateConfirmation(typeCode, axialForce)
                    && !ConfirmDeepGrooveCatalogEstimate())
                {
                    return FailBearingLife(DeepGrooveCatalogEstimateCancelledError, out error);
                }

                double[] Indata = new double[9]
                {
                    typeCode,
                    speed,
                    axialForce,
                    radialForce,
                    cr,
                    c0r,
                    e,
                    y,
                    y0
                };
                double[] OutData = new double[10];
                Array.Fill(OutData, double.NaN);
                try
                {
                    CalBearingLife(ref Indata[0], ref OutData[0]);
                }
                catch (Exception ex)
                {
                    return FailBearingLife("标准轴承寿命计算异常：" + ex.Message, out error);
                }

                if (!IsFinite(OutData[0]) || OutData[0] <= 0)
                {
                    return FailBearingLife("标准轴承寿命计算结果无效或非正。", out error);
                }

                if (mLifeTextBox != null)
                {
                    mLifeTextBox.Text = $"{OutData[0]:F2}" + "h";
                    mLifeTextBox.ToolTip = null;
                }
                return true;
            }
            catch (Exception ex)
            {
                return FailBearingLife("轴承寿命计算异常：" + ex.Message, out error);
            }
        }

        private bool TryCalculateCustomBearingLife(out string error)
        {
            error = string.Empty;
            if (!TryBuildCustomBearingInData(out double[] customIndata, out string buildError))
            {
                return FailBearingLife(buildError, out error);
            }
            if (!IsFinitePositive(customIndata[CBI_N]))
            {
                return FailBearingLife("转速必须为有限正数（大于 0）。", out error);
            }
            if (!IsFiniteNonNegative(customIndata[CBI_FR]) || !IsFiniteNonNegative(customIndata[CBI_FA]))
            {
                return FailBearingLife("轴向力和径向力必须为有限且非负的数值。", out error);
            }
            if (customIndata[CBI_FR] == 0 && customIndata[CBI_FA] == 0)
            {
                return FailBearingLife("轴向力和径向力不能同时为 0。", out error);
            }
            if (!IsFinitePositive(customIndata[CBI_CR]) || !IsFinitePositive(customIndata[CBI_C0R]))
            {
                return FailBearingLife("基本额定动载荷Cr和基本额定静载荷C0r必须为有限正数（单位 N）。", out error);
            }
            for (int i = 0; i < customIndata.Length; i++)
            {
                if (!IsFinite(customIndata[i]))
                {
                    return FailBearingLife("自定义轴承输入参数包含非有限值。", out error);
                }
            }

            double[] OutData = new double[20];
            Array.Fill(OutData, double.NaN);
            int result;
            try
            {
                result = CalCustomBearingLife(ref customIndata[0], ref OutData[0]);
            }
            catch (Exception ex)
            {
                return FailBearingLife("自定义轴承寿命计算异常：" + ex.Message, out error);
            }

            if (result != 0)
            {
                return FailBearingLife($"自定义轴承寿命计算失败（native 返回 {result}）。", out error);
            }
            if (!IsFinite(OutData[0]) || OutData[0] <= 0)
            {
                return FailBearingLife("自定义轴承寿命计算结果无效（成功标识异常）。", out error);
            }
            for (int i = 0; i < OutData.Length; i++)
            {
                if (!IsFinite(OutData[i]))
                {
                    return FailBearingLife("自定义轴承寿命输出包含非有限值。", out error);
                }
            }
            if (!IsFinite(OutData[10]) || OutData[10] <= 0
                || !IsFinite(OutData[4]) || OutData[4] <= 0)
            {
                return FailBearingLife("自定义轴承寿命结果 L10h 或 S0 无效/非正。", out error);
            }

            if (mLifeTextBox != null)
            {
                mLifeTextBox.Text = $"L10h: {OutData[10]:F2} h | S0: {OutData[4]:F2}";
                mLifeTextBox.ToolTip = null;
            }
            return true;
        }

        private bool FailBearingLife(string message, out string error)
        {
            error = message;
            if (mLifeTextBox != null)
            {
                mLifeTextBox.Text = "计算失败";
                mLifeTextBox.ToolTip = null;
            }
            return false;
        }

        private bool TryGetDictValue(string key, out double value)
        {
            value = 0;
            if (mDataStorageDict != null
                && mDataStorageDict.TryGetValue(key, out CTANDouble? entry)
                && entry != null)
            {
                value = entry.Value;
                return true;
            }
            return false;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0;
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return IsFinite(value) && value >= 0;
        }

        private static bool TryMapStandardBearingType(double rawType, out int typeCode)
        {
            typeCode = 0;
            if (!IsFinite(rawType))
            {
                return false;
            }
            if (rawType == DeepGrooveBallBearing)
            {
                typeCode = DeepGrooveBallBearing;
                return true;
            }
            if (rawType == NeedleBearing)
            {
                typeCode = NeedleBearing;
                return true;
            }
            if (rawType == TaperedRollerBearing)
            {
                typeCode = TaperedRollerBearing;
                return true;
            }
            if (rawType == AngularContactBallBearing)
            {
                typeCode = AngularContactBallBearing;
                return true;
            }
            return false;
        }
        //选择的轴承类型改变
        private void SelectedBearingType_Changed(object sender, RoutedEventArgs e)
        {
            RefreshSelectedBearingTypeDisplay();
            e.Handled = true;
        }

        private void RefreshSelectedBearingTypeDisplay()
        {
            double rawType = SafeGetDictValue("轴承类型");
            if (IsFinite(rawType)
                && rawType == (int)rawType
                && mSelectBearingComboBox.mIDToContentDict != null
                && mSelectBearingComboBox.mIDToContentDict.TryGetValue((int)rawType, out object? content))
            {
                mInputContent.Content = content as Grid;
            }
            else
            {
                // 恢复字典中的非法/旧类型值时保持字典原值，仅清空输入区显示。
                mInputContent.Content = null;
            }

            int selectedIndex = mSelectBearingComboBox.SelectedIndex;
            if (selectedIndex >= 0 && selectedIndex < pmTaperedRollerBearingImageSource.Length)
            {
                pmImg.Source = pmTaperedRollerBearingImageSource[selectedIndex];
                if (mImagePropertyPage != null)
                {
                    mImagePropertyPage.Source = pmTaperedRollerBearingImageSource[selectedIndex];
                }
            }
            else
            {
                pmImg.Source = null;
                if (mImagePropertyPage != null)
                {
                    mImagePropertyPage.Source = null;
                }
            }
            pmImg.Height = 500;
        }
        //从数据库导入事件
        private void ImportDataBtn_Clicked(object sender, RoutedEventArgs e)
        {
            int tmpType = (int)mDataStorageDict["轴承类型"].Value; //需要修改！数据库页面直接获取这个值
            WPFBearings.BearingDataWindow TmpBearingData = new WPFBearings.BearingDataWindow();
            TmpBearingData.OutAssignDictPtr = mDataStorageDict;
            TmpBearingData.IsReturnData = false;
            TmpBearingData.ConfigureTarget(this);
            TmpBearingData.ShowDialog();
        }
        //private void SelectedGearType_Changed(object sender, RoutedEventArgs e)
        //{
        //    mPageGrid.Children.Remove(mDisplayContent);
        //    mDisplayContent = mContentGridList[pmBearingComboBox.SelectedIndex];
        //    mPageGrid.Children.Add(mDisplayContent);
        //    pmImg.Source = pmTaperedRollerBearingImageSource[pmBearingComboBox.SelectedIndex];
        //    pmImg.Height = 500;            
        //    e.Handled = true;
        //}
        private void ImportButtonClicked(object sender, RoutedEventArgs e)
        {
            mBearingData=new WPFBearings.BearingDataWindow();
            mBearingData.OutAssignDictPtr = mDataStorageDict;
            mBearingData.ShowDialog();
            
            //if (mBearingData.mSelectObj.IsBearingSelected)
            //{
            //    mDataStorageDict["轴承类型"].Value = mBearingData.mSelectObj.mSelectBearingType;
            //    mDataStorageDict["轴承类型"].Value
            //}
        }
        public override void UpdateDllInputDoubleList(int InStartIndex, double[] IODllInputData)
        {
            IODllInputData[InStartIndex + 0] = mDataStorageDict["轴承类型"].Value;         
            int tmpStartIndex = InStartIndex + 1;
            //强度计算参数，0-转速（通过后端计算），1-计算系数e，2-计算系数Y，3-计算系数Y0,4-额定动载荷Cr，5-额定静载荷C0R
            IODllInputData[tmpStartIndex + 1] = mDataStorageDict["基本额定动载荷Cr"].Value;
            IODllInputData[tmpStartIndex + 2] = mDataStorageDict["基本额定静载荷C0r"].Value;
            if ((int)mDataStorageDict["轴承类型"].Value == CTANBearing.TaperedRollerBearing)
            {
                //IODllInputData[InStartIndex + 0] = mDataStorageDict["转速"].Value;
                IODllInputData[tmpStartIndex + 3] = mDataStorageDict["计算系数e"].Value;
                IODllInputData[tmpStartIndex + 4] = mDataStorageDict["计算系数Y"].Value;
                IODllInputData[tmpStartIndex + 5] = mDataStorageDict["计算系数Y0"].Value;
            }

            tmpStartIndex = mBelongedSet.mBearingComponentDivisionIndexList[5] + InStartIndex;
            //定位参数
            IODllInputData[tmpStartIndex + 0] = mDataStorageDict["轴承定位面"].Value;
            IODllInputData[tmpStartIndex + 1] = mDataStorageDict["轴承定位面距基准面距离"].Value;
            IODllInputData[tmpStartIndex + 2] = mDataStorageDict["轴承作用点对应面类型"].Value;
            IODllInputData[tmpStartIndex + 3] = mDataStorageDict["作用点距离左端面距离a"].Value;
            IODllInputData[tmpStartIndex + 4] = mDataStorageDict["轴承朝向"].Value;

            if ((int)mDataStorageDict["轴承类型"].Value == CTANBearing.DeepGrooveBallBearing || (int)mDataStorageDict["轴承类型"].Value == CTANBearing.AngularContactBallBearing)
            {
                IODllInputData[tmpStartIndex + 5] = mDataStorageDict["轴承宽度B"].Value;
            }
            else if ((int)mDataStorageDict["轴承类型"].Value == CTANBearing.TaperedRollerBearing)
            {
                IODllInputData[tmpStartIndex + 5] = mDataStorageDict["轴承宽度T"].Value;
            }
            else if ((int)mDataStorageDict["轴承类型"].Value == CTANBearing.NeedleBearing)
            {
                IODllInputData[tmpStartIndex + 5] = mDataStorageDict["轴承宽度Bc"].Value;
            }
        }
        public override double ReturnGeometryDiameter()
        {
            int tmpbearingType = Convert.ToInt32(mDataStorageDict["轴承类型"].Value);
            if (tmpbearingType == DeepGrooveBallBearing)
            {
                return mDataStorageDict["轴承外径D"].Value;
            }
            else if (tmpbearingType == NeedleBearing)
            {
                return mDataStorageDict["轴承外径Ew"].Value;
            }
            else
            {
                return mDataStorageDict["轴承外径D"].Value;
            }
        }
        public override double ReturnBearingInnerDiameter()
        {
            int tmpbearingType = Convert.ToInt32(mDataStorageDict["轴承类型"].Value);
            if (tmpbearingType == DeepGrooveBallBearing)
            {
                return mDataStorageDict["轴承内径d"].Value;
            }
            else if (tmpbearingType == NeedleBearing)
            {
                return mDataStorageDict["轴承内径Fw"].Value;
            }
            else
            {
                return mDataStorageDict["轴承内径d"].Value;
            }
            
        }
        public override double ReturnGeometryWidth()
        {
            int tmpbearingType = Convert.ToInt32(mDataStorageDict["轴承类型"].Value);
            if (tmpbearingType == DeepGrooveBallBearing || tmpbearingType == AngularContactBallBearing)
            {
                return mDataStorageDict["轴承宽度B"].Value;
            }
            else if (tmpbearingType == NeedleBearing)
            {
                return mDataStorageDict["轴承宽度Bc"].Value;
            }
            else
            {
                return mDataStorageDict["轴承宽度T"].Value;
            }
        }
        public override double ReturnAssembleDistance()
        {
            return mDataStorageDict["轴承定位面距基准面距离"].Value;
        }
        public override int ReturnAssembleFaceType()
        {
            int tmpAssebleFaceType = Convert.ToInt32(mDataStorageDict["轴承定位面"].Value);
            if (tmpAssebleFaceType == CTANRVSet.AssembleLeftBaseNotation)
            {
                //return "左端面";
                return 1;
            }
            else if (tmpAssebleFaceType == CTANRVSet.AssembleMiddleBaseNotation)
            {
                //return "中心基准面";
                return 0;
            }
            else
            {
                return -1;
            }
        }
        /// <summary>
        /// 将 CTANBearing 类型 ID 映射到 CalCustomBearingLife 的 typeCode (0-7)
        /// </summary>
        public static int MapToCustomBearingTypeCode(int tanTypeId)
        {
            if (tanTypeId == DeepGrooveBallBearing) return 0;       // DeepGrooveBall
            if (tanTypeId == AngularContactBallBearing) return 1;    // AngularContact
            if (tanTypeId == NeedleBearing) return 3;                // RadialRoller
            if (tanTypeId == TaperedRollerBearing) return 3;         // RadialRoller
            return -1;                                                
        }

        /// <summary>
        /// 将 CTANBearing 类型 ID 映射到滚子子类型 (subType)
        /// 1=圆锥滚子, 2=冲压滚针, 0=默认
        /// </summary>
        public static int MapToSubType(int tanTypeId)
        {
            if (tanTypeId == TaperedRollerBearing) return 1;
            if (tanTypeId == NeedleBearing) return 2;
            return 0;
        }

        // CalCustomBearingLife 输入数组索引常量
        private const int CBI_TYPE_CODE = 0;
        private const int CBI_LAYOUT = 1;
        private const int CBI_ASSEMBLY_COUNT = 2;
        private const int CBI_CR = 3;
        private const int CBI_C0R = 4;
        private const int CBI_DPW = 5;
        private const int CBI_DW = 6;
        private const int CBI_ALPHA = 7;
        private const int CBI_ROWS = 8;
        private const int CBI_Z = 9;
        private const int CBI_BM = 10;
        private const int CBI_L_TOTAL = 11;
        private const int CBI_R = 12;
        private const int CBI_SUB_TYPE = 13;
        private const int CBI_BETA = 14;
        private const int CBI_RL = 15;
        private const int CBI_RS = 16;
        private const int CBI_FR = 28;
        private const int CBI_FA = 29;
        private const int CBI_N = 30;
        private const int CBI_CU = 31;
        private const int CBI_V = 32;
        private const int CBI_CONTAM = 33;
        private const int CBI_LAMBDA = 34;
        private const int CBI_EP = 35;
        private const int CBI_RELIABILITY = 36;
        /// <summary>
        /// 安全地从字典读取值，键不存在时返回 0
        /// </summary>
        private double SafeGetDictValue(string key)
        {
            return mDataStorageDict.ContainsKey(key) ? mDataStorageDict[key].Value : 0;
        }
        /// <summary>
        /// 从共享字典构建 CalCustomBearingLife 所需的 37 元素输入数组。
        /// 注意：字典中的 Cr/C0r 沿用 native/原装配一致的 N（牛）内部值，此处直接传入，不做单位换算。
        /// </summary>
        public double[] BuildCustomBearingInData()
        {
            if (TryBuildCustomBearingInData(out double[] data, out _))
            {
                return data;
            }
            return data;
        }

        internal bool TryBuildCustomBearingInData(out double[] data, out string error)
        {
            data = new double[37];
            error = string.Empty;
            double rawTypeId = DeepGrooveBallBearing;
            // 优先使用"轴承"（CustomBearingPage 下拉框所选实际类型 1001-1004），回退到"轴承类型"
            if (mDataStorageDict != null
                && mDataStorageDict.TryGetValue("轴承", out CTANDouble? innerTypeEntry)
                && innerTypeEntry != null)
            {
                rawTypeId = innerTypeEntry.Value;
            }
            else if (mDataStorageDict != null
                && mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? outerTypeEntry)
                && outerTypeEntry != null)
            {
                rawTypeId = outerTypeEntry.Value;
            }
            if (!TryMapStandardBearingType(rawTypeId, out int typeId))
            {
                error = "不支持的轴承类型，请检查输入！";
                return false;
            }

            data[CBI_TYPE_CODE] = MapToCustomBearingTypeCode(typeId);
            if (data[CBI_TYPE_CODE] == -1)
            {
                error = "不支持的轴承类型，请检查输入！";
                return false;
            }
            data[CBI_LAYOUT] = SafeGetDictValue("布置方式");
            data[CBI_ASSEMBLY_COUNT] = SafeGetDictValue("装配数量");
            data[CBI_CR] = SafeGetDictValue("基本额定动载荷Cr") ;
            data[CBI_C0R] = SafeGetDictValue("基本额定静载荷C0r");
            data[CBI_DPW] = SafeGetDictValue("节圆直径Dpw");
            data[CBI_DW] = SafeGetDictValue("滚动体直径Dw");
            data[CBI_ALPHA] = SafeGetDictValue("接触角");
            data[CBI_ROWS] = SafeGetDictValue("列数");
            data[CBI_Z] = SafeGetDictValue("滚子数Z");
            data[CBI_BM] = SafeGetDictValue("bm系数");
            data[CBI_L_TOTAL] = SafeGetDictValue("滚子总长度L");
            data[CBI_R] = SafeGetDictValue("滚子倒角r");
            data[CBI_SUB_TYPE] = SafeGetDictValue("滚子子类型");
            data[CBI_BETA] = SafeGetDictValue("滚子锥度角");
            data[CBI_RL] = SafeGetDictValue("大端倒角rl");     // ← 原来崩溃的位置
            data[CBI_RS] = SafeGetDictValue("小端倒角rs");
            data[CBI_FR] = SafeGetDictValue("径向力");
            data[CBI_FA] = SafeGetDictValue("轴向力");
            data[CBI_N] = SafeGetDictValue("转速");
            data[CBI_CU] = SafeGetDictValue("疲劳载荷极限Cu");
            data[CBI_V] = SafeGetDictValue("润滑油粘度v");
            data[CBI_CONTAM] = SafeGetDictValue("污染等级");
            data[CBI_LAMBDA] = SafeGetDictValue("膜厚比lambda");
            data[CBI_EP] = SafeGetDictValue("极压添加剂");
            data[CBI_RELIABILITY] = SafeGetDictValue("可靠度");

            return true;
        }
    }
    public class BearingMenuHelper
    {
        public static readonly RoutedEvent ListChangedEvent =
            EventManager.RegisterRoutedEvent(
                "ListChanged",
                RoutingStrategy.Bubble,
                typeof(RoutedEventHandler),
                typeof(BearingMenuHelper));

        private const string UserBearingName = "轴承";
        internal const string LeftTaperedRoleName = "左侧圆锥滚子轴承";
        internal const string RightTaperedRoleName = "右侧圆锥滚子轴承";
        internal const string LeftAngularContactRoleName = "左侧角接触球轴承";
        internal const string RightAngularContactRoleName = "右侧角接触球轴承";
        private static readonly string[] RecommendedRoleNames = new[]
        {
            LeftTaperedRoleName,
            RightTaperedRoleName,
            LeftAngularContactRoleName,
            RightAngularContactRoleName
        };

        private int mBearingId = 0;
        public const string CrankShaftSupportsMenuHeader = "左右端支承…";
        public const string UnmountSupportBearingMenuHeader = "卸下轴承（保留参数）";
        public const string PermanentDeleteBearingMenuHeader = "永久删除轴承及参数";
        private const string LegacyDeleteBearingMenuHeader = "删除轴承";
        private MenuItem? mUnmountSupportBearingMenuItem;
        private MenuItem? mPermanentDeleteBearingMenuItem;

        /// <summary>
        /// 轴承列表引用
        /// </summary>
        public List<CTANBearing> BearingList { get; private set; }

        /// <summary>
        /// 父级树节点引用
        /// </summary>
        public TreeViewItem ParentTreeViewItem { get; private set; }

        /// <summary>
        /// 轴承计数
        /// </summary>
        public int BearingCount { get; set; } = 0;

        /// <summary>
        /// 所属的RV减速器
        /// </summary>
        public CTANRVSet? BelongedSet { get; set; }

        /// <summary>最近一次自动推荐子轴承处理失败原因；为空表示成功或尚未处理。</summary>
        public string LastBearingListError { get; private set; } = string.Empty;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="bearingList">轴承列表</param>
        /// <param name="parentTreeViewItem">父级树节点</param>
        public BearingMenuHelper(List<CTANBearing> bearingList, TreeViewItem parentTreeViewItem)
        {
            BearingList = bearingList ?? new List<CTANBearing>();
            ParentTreeViewItem = parentTreeViewItem;
        }

        private void RaiseListChanged()
        {
            ParentTreeViewItem?.RaiseEvent(new RoutedEventArgs(ListChangedEvent, ParentTreeViewItem));
        }

        private CTANRVSet? ResolveOwner()
        {
            if (ParentTreeViewItem?.DataContext is CTANCrankShaftSystem crankSystem)
                return crankSystem.mBelongedSet ?? BelongedSet;
            if (ParentTreeViewItem?.DataContext is CTANMainBearing mainBearing)
                return mainBearing.mBelongedSet ?? BelongedSet;
            return BelongedSet;
        }

        private static IEnumerable<CTANBasicContentPageObj> EnumerateChildPages(TreeViewItem? parent)
        {
            if (parent == null)
                yield break;
            foreach (object child in parent.Items)
            {
                if (child is TreeViewItem childItem)
                {
                    if (childItem.DataContext is CTANBasicContentPageObj page)
                        yield return page;
                    foreach (CTANBasicContentPageObj nested in EnumerateChildPages(childItem))
                        yield return nested;
                }
            }
        }

        private bool DisplayNameExists(string? name, TreeViewItem? exceptItem)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;
            if (BearingList != null)
            {
                foreach (CTANBearing bearing in BearingList)
                {
                    TreeViewItem? item = bearing?.mTreeViewItem;
                    if (item != null && !ReferenceEquals(item, exceptItem)
                        && string.Equals(item.Header?.ToString(), name, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            if (ParentTreeViewItem != null)
            {
                foreach (object child in ParentTreeViewItem.Items)
                {
                    if (child is TreeViewItem item && !ReferenceEquals(item, exceptItem)
                        && string.Equals(item.Header?.ToString(), name, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private string CreateUniqueDisplayName(string baseName, TreeViewItem? exceptItem)
        {
            if (!DisplayNameExists(baseName, exceptItem))
                return baseName;
            int suffix = 2;
            while (true)
            {
                string candidate = baseName + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!DisplayNameExists(candidate, exceptItem))
                    return candidate;
                suffix++;
            }
        }

        private bool DataKeyExists(string? key, CTANBasicContentPageObj? exceptPage)
        {
            if (string.IsNullOrWhiteSpace(key))
                return false;
            if (BearingList != null)
            {
                foreach (CTANBearing bearing in BearingList)
                {
                    if (bearing != null && !ReferenceEquals(bearing, exceptPage)
                        && string.Equals(bearing.GetDataKey(), key, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            foreach (CTANBasicContentPageObj page in EnumerateChildPages(ParentTreeViewItem))
            {
                if (page != null && !ReferenceEquals(page, exceptPage)
                    && string.Equals(page.GetDataKey(), key, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private string CreateUniqueDataKey(string baseKey, CTANBasicContentPageObj? exceptPage)
        {
            string normalized = string.IsNullOrWhiteSpace(baseKey) ? UserBearingName : baseKey;
            string candidate = normalized;
            int suffix = 2;
            while (DataKeyExists(candidate, exceptPage))
            {
                candidate = normalized + "_" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                suffix++;
            }
            return candidate;
        }

        private string CreateUniqueMainDataKey(string baseKey, CTANBasicContentPageObj? exceptPage)
        {
            string normalized = string.IsNullOrWhiteSpace(baseKey) ? UserBearingName : baseKey;
            if (!CTANMainBearing.IsMainBearingDedicatedDataKey(normalized))
                normalized = "主轴承_" + normalized;
            string candidate = normalized;
            int suffix = 2;
            while (DataKeyExists(candidate, exceptPage))
            {
                candidate = normalized + "_" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
                suffix++;
            }
            return candidate;
        }

        internal bool NormalizeMainBearingSideBearing(CTANBearing bearing, bool left)
        {
            if (bearing == null)
                return false;
            bool changed = false;
            int expectedSide = left ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight;
            if (bearing.MainBearingSide != expectedSide)
            {
                bearing.MainBearingSide = expectedSide;
                changed = true;
            }

            int bearingType = ResolveStandardBearingTypeCode(bearing);
            string roleName = CTANMainBearing.GetMainBearingSideRoleName(left, bearingType);
            if (bearing.mTreeViewItem != null)
            {
                if (!string.Equals(bearing.mTreeViewItem.Name, roleName, StringComparison.Ordinal))
                {
                    bearing.mTreeViewItem.Name = roleName;
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(bearing.mTreeViewItem.Header?.ToString()))
                {
                    bearing.mTreeViewItem.Header = CTANMainBearing.GetMainBearingSideDisplayName(left);
                    changed = true;
                }
                if (bearing.mTreeViewItem.DataContext == null)
                {
                    bearing.mTreeViewItem.DataContext = bearing;
                    changed = true;
                }
            }

            string dataKey = CTANMainBearing.GetMainBearingSideDataKey(left);
            if (!string.Equals(bearing.mDataKey, dataKey, StringComparison.Ordinal))
            {
                bearing.mDataKey = dataKey;
                changed = true;
            }
            CTANRVSet? owner = ResolveOwner();
            if (owner != null && !ReferenceEquals(bearing.mBelongedSet, owner))
            {
                bearing.mBelongedSet = owner;
                changed = true;
            }
            if (BearingList != null && !BearingList.Contains(bearing))
            {
                BearingList.Add(bearing);
                changed = true;
            }
            if (ParentTreeViewItem != null
                && bearing.mTreeViewItem != null
                && !TreeContainsReference(ParentTreeViewItem, bearing.mTreeViewItem))
            {
                ParentTreeViewItem.Items.Add(bearing.mTreeViewItem);
                changed = true;
            }
            if (changed)
            {
                BearingCount = BearingList?.Count ?? 0;
                RaiseListChanged();
            }
            return changed;
        }

        internal CTANBearing CreateMainBearingSideBearing(bool left, int bearingType)
        {
            int normalizedType = bearingType == CTANBearing.AngularContactBallBearing
                ? CTANBearing.AngularContactBallBearing
                : CTANBearing.TaperedRollerBearing;
            string roleName = CTANMainBearing.GetMainBearingSideRoleName(left, normalizedType);
            CTANBearing bearing = new CTANBearing();
            if (bearing.mDataStorageDict != null
                && bearing.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? typeEntry)
                && typeEntry != null)
            {
                typeEntry.Value = normalizedType;
            }
            bearing.mTreeViewItem.Header = CTANMainBearing.GetMainBearingSideDisplayName(left);
            bearing.mTreeViewItem.Name = roleName;
            bearing.MainBearingSide = left ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight;
            bearing.mBelongedSet = ResolveOwner();
            bearing.mDataKey = CTANMainBearing.GetMainBearingSideDataKey(left);
            if (bearing.mTreeViewItem.DataContext == null)
                bearing.mTreeViewItem.DataContext = bearing;
            BearingList.Add(bearing);
            ParentTreeViewItem?.Items.Add(bearing.mTreeViewItem);
            BearingCount = BearingList.Count;
            RaiseListChanged();
            return bearing;
        }

        private int ResolveStandardBearingTypeCode(CTANBearing bearing)
        {
            if (bearing.mDataStorageDict != null
                && bearing.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? typeEntry)
                && typeEntry != null)
            {
                double raw = typeEntry.Value;
                if (raw == CTANBearing.AngularContactBallBearing)
                    return CTANBearing.AngularContactBallBearing;
                if (raw == CTANBearing.TaperedRollerBearing)
                    return CTANBearing.TaperedRollerBearing;
            }
            string? roleName = bearing.mTreeViewItem?.Name;
            if (string.Equals(roleName, LeftAngularContactRoleName, StringComparison.Ordinal)
                || string.Equals(roleName, RightAngularContactRoleName, StringComparison.Ordinal))
            {
                return CTANBearing.AngularContactBallBearing;
            }
            if (string.Equals(roleName, LeftTaperedRoleName, StringComparison.Ordinal)
                || string.Equals(roleName, RightTaperedRoleName, StringComparison.Ordinal))
            {
                return CTANBearing.TaperedRollerBearing;
            }
            CTANMainBearing? mainBearing = ParentTreeViewItem?.DataContext as CTANMainBearing;
            return mainBearing?.ResolveMainBearingSideTypeCode() ?? CTANBearing.TaperedRollerBearing;
        }

        private static bool TreeContainsReference(TreeViewItem? parent, TreeViewItem? target)
        {
            if (parent == null || target == null)
                return false;
            if (ReferenceEquals(parent, target))
                return true;
            foreach (object child in parent.Items)
            {
                if (child is TreeViewItem childItem && TreeContainsReference(childItem, target))
                    return true;
            }
            return false;
        }

        private static bool RemoveReferenceFromList(List<CTANBearing>? list, CTANBearing bearing)
        {
            if (list == null || bearing == null)
                return false;
            bool removed = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(list[i], bearing))
                {
                    list.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        private static bool RemoveTreeItemReference(TreeViewItem? parent, TreeViewItem? target)
        {
            if (parent == null || target == null)
                return false;
            bool removed = false;
            for (int i = parent.Items.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(parent.Items[i], target))
                {
                    parent.Items.RemoveAt(i);
                    removed = true;
                }
                else if (parent.Items[i] is TreeViewItem child)
                {
                    if (RemoveTreeItemReference(child, target))
                        removed = true;
                }
            }
            return removed;
        }

        private static bool RemoveRegistryReference(CTANBearing bearing)
        {
            Dictionary<int, CTANBasicContentPageObj>? registry = MainWindow.sPageIDDict;
            if (registry == null || bearing == null)
                return false;
            bool removed = false;
            foreach (KeyValuePair<int, CTANBasicContentPageObj> pair in registry.ToList())
            {
                if (ReferenceEquals(pair.Value, bearing))
                {
                    registry.Remove(pair.Key);
                    removed = true;
                }
            }
            return removed;
        }

#region 树视图轴承菜单栏
        /// <summary>
        /// 创建轴承操作右键菜单并绑定到父级树节点
        /// </summary>
        public void SetupContextMenu()
        {
            if (ParentTreeViewItem == null)
                return;
            ParentTreeViewItem.ContextMenu = new ContextMenu();
            mUnmountSupportBearingMenuItem = null;
            mPermanentDeleteBearingMenuItem = null;

            if (ParentTreeViewItem.DataContext is CTANCrankShaftSystem)
            {
                mUnmountSupportBearingMenuItem = new MenuItem() { Header = UnmountSupportBearingMenuHeader };
                mPermanentDeleteBearingMenuItem = new MenuItem() { Header = PermanentDeleteBearingMenuHeader };
                ParentTreeViewItem.ContextMenu.Items.Add(new MenuItem() { Header = CrankShaftSupportsMenuHeader });
                ParentTreeViewItem.ContextMenu.Items.Add(mUnmountSupportBearingMenuItem);
                ParentTreeViewItem.ContextMenu.Items.Add(mPermanentDeleteBearingMenuItem);
                ParentTreeViewItem.ContextMenu.Items.Add(new MenuItem() { Header = "重命名轴承" });
                ParentTreeViewItem.ContextMenu.Opened += ContextMenu_Opened;
                UpdateCrankMenuStates();
            }
            else
            {
                MenuItem[] menuItems = new MenuItem[]
                {
                    new MenuItem() { Header = "添加轴承" },
                    new MenuItem() { Header = LegacyDeleteBearingMenuHeader },
                    new MenuItem() { Header = "重命名轴承" },
                };

                foreach (var item in menuItems)
                {
                    ParentTreeViewItem.ContextMenu.Items.Add(item);
                }
            }

            ParentTreeViewItem.ContextMenu.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler(MenuItem_Click));
        }

        private void ContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            UpdateCrankMenuStates();
        }

        private void UpdateCrankMenuStates()
        {
            if (mUnmountSupportBearingMenuItem == null && mPermanentDeleteBearingMenuItem == null)
                return;
            if (ParentTreeViewItem?.DataContext is not CTANCrankShaftSystem crankSystem)
                return;

            CTANRVSet? root = ResolveCrankRoot(crankSystem);
            Shaft? shaft = crankSystem.mCrankShaft?.mShaftDesignPage?.currentShaft;
            List<CTANBearing> selected = FindSelectedBearings();
            bool canUnmount = false;
            bool canPermanentDelete = false;
            foreach (CTANBearing bearing in selected)
            {
                if (bearing == null || bearing is CTANSlewingBearing)
                    continue;
                bool fixedPage = ShaftAssemblyLinks.IsFixedMainModelPage(bearing, root);
                if (!fixedPage)
                    canPermanentDelete = true;
                if (CanUnmountFromMenu(bearing, root, crankSystem, shaft, fixedPage))
                    canUnmount = true;
            }
            if (mUnmountSupportBearingMenuItem != null)
                mUnmountSupportBearingMenuItem.IsEnabled = canUnmount;
            if (mPermanentDeleteBearingMenuItem != null)
                mPermanentDeleteBearingMenuItem.IsEnabled = canPermanentDelete;
        }

        private CTANRVSet? ResolveCrankRoot(CTANCrankShaftSystem crankSystem)
        {
            return crankSystem.mBelongedSet ?? ResolveOwner();
        }

        private List<CTANBearing> FindSelectedBearings()
        {
            List<CTANBearing> selected = new List<CTANBearing>();
            if (BearingList == null)
                return selected;
            foreach (CTANBearing bearing in BearingList)
            {
                if (bearing?.mTreeViewItem == null || !bearing.mTreeViewItem.IsSelected)
                    continue;
                if (!selected.Any(existing => ReferenceEquals(existing, bearing)))
                    selected.Add(bearing);
            }
            return selected;
        }

        private static bool CanUnmountFromMenu(
            CTANBearing bearing,
            CTANRVSet? root,
            CTANCrankShaftSystem crankSystem,
            Shaft? shaft,
            bool fixedPage)
        {
            if (root == null || shaft == null || bearing == null || fixedPage || bearing is CTANSlewingBearing)
                return false;
            if (!ReferenceEquals(root.mCrankShaftSystem, crankSystem))
                return false;
            if (crankSystem.mBearingList == null)
                return false;
            int listMatches = 0;
            foreach (CTANBearing candidate in crankSystem.mBearingList)
            {
                if (ReferenceEquals(candidate, bearing))
                    listMatches++;
            }
            if (listMatches != 1)
                return false;
            if (!ReferenceEquals(bearing.mBelongedSet, root))
                return false;
            DrawBearing? graphic = bearing.CanvasGraphic;
            if (graphic == null || shaft.Bearings == null)
                return false;
            int graphicMatches = 0;
            foreach (DrawBearing? shaftGraphic in shaft.Bearings)
            {
                if (ReferenceEquals(shaftGraphic, graphic))
                    graphicMatches++;
            }
            if (graphicMatches != 1)
                return false;
            return ShaftAssemblyLinks.FindPagesByCanvasGraphic(graphic, root, crankSystem)
                .Any(page => ReferenceEquals(page, bearing));
        }

        private void MenuItem_Click(object sender, RoutedEventArgs e)
        {
            MenuItem menuItem = e.Source as MenuItem;
            if (menuItem == null) return;

            string menuHeader = menuItem.Header?.ToString() ?? string.Empty;

            if (ParentTreeViewItem?.DataContext is CTANCrankShaftSystem)
            {
                switch (menuHeader)
                {
                    case CrankShaftSupportsMenuHeader:
                    case "添加轴承":
                        OpenShaftSupportsFromMenu();
                        break;
                    case UnmountSupportBearingMenuHeader:
                        UnmountSupportBearing();
                        break;
                    case PermanentDeleteBearingMenuHeader:
                        DeleteBearing();
                        break;
                    case "重命名轴承":
                        RenameBearing();
                        break;
                }
                return;
            }

            switch (menuHeader)
            {
                case "添加轴承":
                    AddBearing();
                    break;
                case UnmountSupportBearingMenuHeader:
                    UnmountSupportBearing();
                    break;
                case PermanentDeleteBearingMenuHeader:
                    DeleteBearing();
                    break;
                case LegacyDeleteBearingMenuHeader:
                    // 旧菜单标签只保留给主轴承沿用原行为；曲轴路径在 DeleteBearing 内强制确认。
                    DeleteBearing();
                    break;
                case "重命名轴承":
                    RenameBearing();
                    break;
            }
        }
        private MainWindow? ResolveCurrentProjectMainWindow(CTANCrankShaftSystem crankSystem)
        {
            CTANRVSet? root = ResolveCrankRoot(crankSystem);
            if (root == null)
                return null;
            List<MainWindow> candidates = new List<MainWindow>();
            if (ParentTreeViewItem != null
                && Window.GetWindow(ParentTreeViewItem) is MainWindow ownerWindow
                && !candidates.Contains(ownerWindow))
            {
                candidates.Add(ownerWindow);
            }
            if (root.mTreeViewItem != null
                && Window.GetWindow(root.mTreeViewItem) is MainWindow rootWindow
                && !candidates.Contains(rootWindow))
            {
                candidates.Add(rootWindow);
            }
            Application? application = Application.Current;
            if (application != null)
            {
                foreach (Window window in application.Windows)
                {
                    if (window is MainWindow mainWindow && !candidates.Contains(mainWindow))
                        candidates.Add(mainWindow);
                }
            }
            foreach (MainWindow mainWindow in candidates)
            {
                TreeView? tree = mainWindow?.mTreeView;
                if (tree != null && tree.Items.Contains(root.mTreeViewItem))
                    return mainWindow;
            }
            return null;
        }
        private void OpenShaftSupportsFromMenu()
        {
            if (ParentTreeViewItem?.DataContext is not CTANCrankShaftSystem crankSystem)
                return;
            MainWindow? mainWindow = ResolveCurrentProjectMainWindow(crankSystem);
            if (mainWindow == null)
                return;
            CTANBearing? preferred = mainWindow.GetSelectedShaftTreePageObject() as CTANBearing;
            if (preferred != null)
            {
                if (preferred is CTANSlewingBearing
                    || crankSystem.mBearingList == null
                    || !crankSystem.mBearingList.Contains(preferred)
                    || ShaftAssemblyLinks.IsFixedMainModelPage(preferred, crankSystem.mBelongedSet))
                {
                    preferred = null;
                }
            }
            mainWindow.OpenShaftSupports(0, preferred);
        }
        private void AddBearing()
        {
            string header;
            int index = Math.Max(1, mBearingId + 1);
            do
            {
                header = UserBearingName + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                index++;
            } while (DisplayNameExists(header, null));
            mBearingId = index - 1;

            CTANBearing newBearing = new CTANBearing();
            newBearing.mTreeViewItem.Header = header;
            newBearing.mTreeViewItem.Name = UserBearingName;
            newBearing.mBelongedSet = ResolveOwner()!;
            if (newBearing.mDataStorageDict != null
                && newBearing.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? typeEntry)
                && typeEntry != null)
            {
                typeEntry.Value = CTANBearing.DeepGrooveBallBearing;
            }
            newBearing.mDataKey = ParentTreeViewItem?.DataContext is CTANMainBearing
                ? CreateUniqueMainDataKey(header, newBearing)
                : CreateUniqueDataKey(header, newBearing);

            BearingList.Add(newBearing);
            ParentTreeViewItem?.Items.Add(newBearing.mTreeViewItem);
            BearingCount = BearingList.Count;
            RaiseListChanged();
        }

        private bool DeleteMainBearing(CTANBearing bearing, CTANMainBearing mainBearing)
        {
            bool changed = false;
            if (RemoveReferenceFromList(mainBearing.mBearingList, bearing))
                changed = true;
            if (!ReferenceEquals(BearingList, mainBearing.mBearingList)
                && RemoveReferenceFromList(BearingList, bearing))
            {
                changed = true;
            }
            if (RemoveTreeItemReference(ParentTreeViewItem, bearing.mTreeViewItem))
                changed = true;
            if (!ReferenceEquals(ParentTreeViewItem, mainBearing.mTreeViewItem)
                && RemoveTreeItemReference(mainBearing.mTreeViewItem, bearing.mTreeViewItem))
            {
                changed = true;
            }
            if (RemoveRegistryReference(bearing))
                changed = true;
            mainBearing.mBearingCount = mainBearing.mBearingList?.Count ?? BearingList.Count;
            BearingCount = BearingList.Count;
            return changed;
        }

        private bool DeleteCrankBearing(CTANBearing bearing, CTANCrankShaftSystem crankSystem)
        {
            CTANRVSet? root = crankSystem.mBelongedSet ?? ResolveOwner();
            if (ShaftAssemblyLinks.IsFixedMainModelPage(bearing, root))
                return false;

            bool changed = false;
            object? graphic = ShaftAssemblyLinks.GetCanvasGraphic(bearing);
            bool graphicSharedWithFixed = false;
            if (graphic != null)
            {
                foreach (CTANBasicContentPageObj page in ShaftAssemblyLinks.FindPagesByCanvasGraphic(graphic, root, crankSystem))
                {
                    if (!ReferenceEquals(page, bearing) && ShaftAssemblyLinks.IsFixedMainModelPage(page, root))
                    {
                        graphicSharedWithFixed = true;
                        break;
                    }
                }
            }

            if (graphic != null && !graphicSharedWithFixed)
            {
                Shaft? shaft = crankSystem.mCrankShaft?.mShaftDesignPage?.currentShaft;
                if (graphic is DrawBearing drawBearing && shaft?.Bearings != null
                    && shaft.Bearings.Remove(drawBearing))
                {
                    changed = true;
                    ShaftAssemblyLinks.RenumberShaftComponents(shaft);
                }
                if (ShaftAssemblyLinks.DetachGraphicAndCleanup(graphic, root, crankSystem))
                    changed = true;
            }

            if (RemoveReferenceFromList(BearingList, bearing))
                changed = true;
            if (crankSystem.mBearingList != null
                && !ReferenceEquals(crankSystem.mBearingList, BearingList)
                && RemoveReferenceFromList(crankSystem.mBearingList, bearing))
            {
                changed = true;
            }
            if (ShaftAssemblyLinks.RemoveDynamicPage(bearing, root, crankSystem))
                changed = true;
            if (RemoveTreeItemReference(ParentTreeViewItem, bearing.mTreeViewItem))
                changed = true;
            if (!ReferenceEquals(ParentTreeViewItem, crankSystem.mTreeViewItem)
                && RemoveTreeItemReference(crankSystem.mTreeViewItem, bearing.mTreeViewItem))
            {
                changed = true;
            }
            if (RemoveRegistryReference(bearing))
                changed = true;

            crankSystem.mBearingCount = crankSystem.mBearingList?.Count ?? 0;
            BearingCount = BearingList.Count;
            if (changed)
            {
                CTANGirderPage? designPage = crankSystem.mCrankShaft?.mShaftDesignPage;
                if (designPage != null)
                {
                    designPage.RefreshWorkspaceDrawing();
                    designPage.NotifyModelChanged();
                }
            }
            return changed;
        }

        private bool DeleteUnscopedBearing(CTANBearing bearing)
        {
            bool changed = false;
            if (RemoveReferenceFromList(BearingList, bearing))
                changed = true;
            if (RemoveTreeItemReference(ParentTreeViewItem, bearing.mTreeViewItem))
                changed = true;
            if (RemoveRegistryReference(bearing))
                changed = true;
            BearingCount = BearingList.Count;
            return changed;
        }

        private void DeleteBearing()
        {
            if (BearingList == null || BearingList.Count == 0)
                return;
            List<CTANBearing> selected = FindSelectedBearings();
            if (selected.Count == 0)
                return;

            CTANCrankShaftSystem? crankSystem = ParentTreeViewItem?.DataContext as CTANCrankShaftSystem;
            CTANMainBearing? mainBearing = ParentTreeViewItem?.DataContext as CTANMainBearing;

            if (crankSystem != null)
            {
                CTANRVSet? root = ResolveCrankRoot(crankSystem);
                List<CTANBearing> targets = new List<CTANBearing>();
                foreach (CTANBearing bearing in selected)
                {
                    if (bearing == null || bearing is CTANSlewingBearing)
                        continue;
                    if (ShaftAssemblyLinks.IsFixedMainModelPage(bearing, root))
                        continue;
                    targets.Add(bearing);
                }
                if (targets.Count == 0)
                    return;

                string headers = string.Join("、", targets.Select(
                    b => b.mTreeViewItem?.Header?.ToString() ?? string.Empty));
                CTANGirderPage? designPage = crankSystem.mCrankShaft?.mShaftDesignPage;
                Window? owner = Window.GetWindow(ParentTreeViewItem);
                if (owner == null && designPage != null)
                    owner = Window.GetWindow(designPage);
                if (!RVReducerDesignApp.Views.ShellShaftDeleteDialog.ConfirmPermanentBearing(owner, headers))
                    return;

                bool crankChanged = false;
                foreach (CTANBearing bearing in targets)
                    crankChanged |= DeleteCrankBearing(bearing, crankSystem);
                if (crankChanged)
                    RaiseListChanged();
                return;
            }

            bool changed = false;
            foreach (CTANBearing bearing in selected)
            {
                if (bearing == null)
                    continue;
                if (mainBearing != null)
                    changed |= DeleteMainBearing(bearing, mainBearing);
                else
                    changed |= DeleteUnscopedBearing(bearing);
            }
            if (changed)
            {
                if (mainBearing != null)
                    mainBearing.RefreshMainDesignState();
                RaiseListChanged();
            }
        }

        private void UnmountSupportBearing()
        {
            CTANCrankShaftSystem? crankSystem = ParentTreeViewItem?.DataContext as CTANCrankShaftSystem;
            if (crankSystem == null)
                return;
            List<CTANBearing> selected = FindSelectedBearings();
            if (selected.Count == 0)
                return;

            CTANRVSet? root = ResolveCrankRoot(crankSystem);
            if (root == null)
            {
                ReportUnmountFailure("当前没有可用的RV减速器数据，无法卸下支承。", crankSystem);
                return;
            }
            Shaft? shaft = crankSystem.mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (shaft == null)
            {
                ReportUnmountFailure("当前没有可用的轴装配，无法卸下支承。", crankSystem);
                return;
            }

            bool changed = false;
            string failure = string.Empty;
            foreach (CTANBearing bearing in selected)
            {
                if (bearing == null || bearing is CTANSlewingBearing)
                    continue;
                if (ShaftAssemblyLinks.TryUnmountSupportBearing(bearing, root, crankSystem, shaft, out string error))
                {
                    changed = true;
                }
                else if (string.IsNullOrEmpty(failure))
                {
                    failure = string.IsNullOrWhiteSpace(error) ? "未能解除支承装配。" : error;
                }
            }

            if (!string.IsNullOrEmpty(failure))
            {
                ReportUnmountFailure(failure, crankSystem);
            }
            else if (changed)
            {
                LastBearingListError = string.Empty;
            }
            if (!changed)
                return;

            CTANGirderPage? designPage = crankSystem.mCrankShaft?.mShaftDesignPage;
            if (designPage != null)
            {
                designPage.RefreshWorkspaceDrawing();
                designPage.NotifyModelChanged();
            }
            RaiseListChanged();
        }

        private void ReportUnmountFailure(string error, CTANCrankShaftSystem crankSystem)
        {
            LastBearingListError = error;
            Window? owner = Window.GetWindow(ParentTreeViewItem);
            if (owner == null)
            {
                CTANGirderPage? designPage = crankSystem.mCrankShaft?.mShaftDesignPage;
                if (designPage != null)
                    owner = Window.GetWindow(designPage);
            }
            string message = "卸下轴承失败：" + error;
            if (owner != null)
            {
                MessageBox.Show(
                    owner,
                    message,
                    "卸下轴承失败",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(
                    message,
                    "卸下轴承失败",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void RenameBearing()
        {
            bool changed = false;
            for (int i = 0; i < BearingList.Count; i++)
            {
                CTANBearing? bearing = BearingList[i];
                TreeViewItem? treeItem = bearing?.mTreeViewItem;
                if (bearing == null || treeItem == null || !treeItem.IsSelected)
                    continue;

                string oldHeader = treeItem.Header?.ToString() ?? "";
                Window? owner = Window.GetWindow(treeItem) ?? Window.GetWindow(ParentTreeViewItem);
                string? newName;
                bool isNameValid;
                do
                {
                    newName = UIRenameDialog.ShowDialog(owner!, "重命名轴承", oldHeader);
                    if (string.IsNullOrWhiteSpace(newName) || newName == oldHeader)
                        break;

                    isNameValid = true;
                    if (DisplayNameExists(newName, treeItem))
                    {
                        MessageBox.Show(owner, "轴承名称已存在，请使用其他名称。", "名称重复",
                                      MessageBoxButton.OK, MessageBoxImage.Warning);
                        isNameValid = false;
                    }

                    if (isNameValid)
                    {
                        // 重命名只修改可显示 Header，不修改已明确的稳定保存键。
                        treeItem.Header = newName;
                        changed = true;
                    }
                } while (!isNameValid);
            }
            if (changed)
                RaiseListChanged();
        }
#endregion
#region 树视图自动添加轴承
        private static CTANBearing? FindSingleRoleBearing(List<CTANBearing> list, string roleName)
        {
            return list.FirstOrDefault(b => b?.mTreeViewItem != null
                && string.Equals(b.mTreeViewItem.Name, roleName, StringComparison.Ordinal));
        }

        internal bool TryValidateAddBearingsList(double[]? InputParams, out string error)
        {
            error = string.Empty;
            if (InputParams == null || InputParams.Length <= 20 || !double.IsFinite(InputParams[20]))
            {
                error = "主轴承推荐结果数据不完整。";
                return false;
            }
            double bearingType = InputParams[20];
            if (bearingType != CTANBearing.TaperedRollerBearing
                && bearingType != CTANBearing.AngularContactBallBearing)
            {
                error = "主轴承推荐结果轴承类型无效。";
                return false;
            }

            if (ParentTreeViewItem?.DataContext is CTANMainBearing)
            {
                foreach (int side in new[] { CTANBearing.MainBearingSideLeft, CTANBearing.MainBearingSideRight })
                {
                    if (BearingList.Count(b => CTANMainBearing.ResolveMainBearingSideIdentity(b) == side) <= 1) continue;
                    error = "同一侧存在多个主轴承，请核对后再应用。";
                    return false;
                }
            }
            foreach (string roleName in RecommendedRoleNames)
            {
                int count = 0;
                foreach (CTANBearing bearing in BearingList)
                {
                    if (bearing?.mTreeViewItem != null
                        && string.Equals(bearing.mTreeViewItem.Name, roleName, StringComparison.Ordinal))
                    {
                        count++;
                    }
                }
                if (count > 1)
                {
                    error = "主轴承推荐角色“" + roleName + "”存在多个候选，无法唯一确定复用对象。";
                    return false;
                }
            }
            return true;
        }

        private void EnsureRecommendedBearingState(CTANBearing bearing, string roleName)
        {
            if (bearing == null)
                return;
            CTANRVSet? owner = ResolveOwner();
            if (owner != null)
                bearing.mBelongedSet = owner;
            if (bearing.mTreeViewItem == null)
                return;
            bool? mainSideLeft = null;
            if (ParentTreeViewItem?.DataContext is CTANMainBearing
                && CTANMainBearing.TryGetMainBearingSideFromRoleName(roleName, out bool parsedMainLeft))
            {
                mainSideLeft = parsedMainLeft;
            }
            if (mainSideLeft.HasValue)
            {
                bool left = mainSideLeft.Value;
                bearing.MainBearingSide = left ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight;
                bearing.mDataKey = CTANMainBearing.GetMainBearingSideDataKey(left);
                if (string.IsNullOrWhiteSpace(bearing.mTreeViewItem.Name)
                    || CTANMainBearing.IsMainBearingRoleName(bearing.mTreeViewItem.Name))
                {
                    bearing.mTreeViewItem.Name = roleName;
                }
            }
            if (string.IsNullOrWhiteSpace(bearing.mTreeViewItem.Header?.ToString()))
                bearing.mTreeViewItem.Header = CreateUniqueDisplayName(roleName, bearing.mTreeViewItem);
            if (!mainSideLeft.HasValue && string.IsNullOrWhiteSpace(bearing.mDataKey))
                bearing.mDataKey = CreateUniqueDataKey(roleName, bearing);
            if (bearing.mTreeViewItem.DataContext == null)
                bearing.mTreeViewItem.DataContext = bearing;
            if (ParentTreeViewItem != null && !TreeContainsReference(ParentTreeViewItem, bearing.mTreeViewItem))
                ParentTreeViewItem.Items.Add(bearing.mTreeViewItem);
        }

        private CTANBearing CreateRecommendedBearing(string roleName)
        {
            bool? mainSideLeft = null;
            if (ParentTreeViewItem?.DataContext is CTANMainBearing
                && CTANMainBearing.TryGetMainBearingSideFromRoleName(roleName, out bool parsedMainLeft))
            {
                mainSideLeft = parsedMainLeft;
            }
            CTANBearing bearing = new CTANBearing();
            bearing.mTreeViewItem.Header = mainSideLeft.HasValue
                ? CreateUniqueDisplayName(CTANMainBearing.GetMainBearingSideDisplayName(mainSideLeft.Value), null)
                : CreateUniqueDisplayName(roleName, null);
            bearing.mTreeViewItem.Name = roleName;
            CTANRVSet? owner = ResolveOwner();
            if (owner != null)
                bearing.mBelongedSet = owner;
            if (mainSideLeft.HasValue)
            {
                bool left = mainSideLeft.Value;
                bearing.MainBearingSide = left ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight;
                bearing.mDataKey = CTANMainBearing.GetMainBearingSideDataKey(left);
            }
            else
            {
                bearing.mDataKey = CreateUniqueDataKey(roleName, bearing);
            }
            BearingList.Add(bearing);
            ParentTreeViewItem?.Items.Add(bearing.mTreeViewItem);
            return bearing;
        }

        internal bool TryAddBearingsList(double[]? InputParams, out string error)
        {
            if (!TryValidateAddBearingsList(InputParams, out error))
            {
                LastBearingListError = error;
                return false;
            }
            LastBearingListError = string.Empty;
            double[] parameters = InputParams!;
            bool taperedRequested = parameters[20] == CTANBearing.TaperedRollerBearing;

            CTANCrankShaftSystem? crankSystem = ParentTreeViewItem?.DataContext as CTANCrankShaftSystem;
            CTANMainBearing? mainBearing = ParentTreeViewItem?.DataContext as CTANMainBearing;

            string[] oppositeRoles = taperedRequested
                ? new[] { LeftAngularContactRoleName, RightAngularContactRoleName }
                : new[] { LeftTaperedRoleName, RightTaperedRoleName };
            foreach (string roleName in oppositeRoles)
            {
                CTANBearing? existing = FindSingleRoleBearing(BearingList, roleName);
                if (existing == null)
                    continue;
                if (crankSystem != null)
                    DeleteCrankBearing(existing, crankSystem);
                else if (mainBearing != null)
                {
                    // 主轴以端别标识对象。换型复用本侧对象，保留单侧工况与用户命名。
                    bool left = CTANMainBearing.ResolveMainBearingSideIdentity(existing) == CTANBearing.MainBearingSideLeft;
                    EnsureRecommendedBearingState(existing, CTANMainBearing.GetMainBearingSideRoleName(left, (int)parameters[20]));
                }
                else
                    DeleteUnscopedBearing(existing);
            }

            if (taperedRequested)
            {
                CTANBearing? tapered0 = FindSingleRoleBearing(BearingList, LeftTaperedRoleName);
                CTANBearing? tapered1 = FindSingleRoleBearing(BearingList, RightTaperedRoleName);
                if (tapered0 == null)
                    tapered0 = CreateRecommendedBearing(LeftTaperedRoleName);
                else
                    EnsureRecommendedBearingState(tapered0, LeftTaperedRoleName);
                if (tapered1 == null)
                    tapered1 = CreateRecommendedBearing(RightTaperedRoleName);
                else
                    EnsureRecommendedBearingState(tapered1, RightTaperedRoleName);

                var tapereds = new[] { tapered0, tapered1 };
                //更新两个圆锥滚子轴承的定位参数 
                tapered0.mDataStorageDict["轴承定位面"].Value = parameters[2];
                tapered0.mDataStorageDict["轴承定位面距基准面距离"].Value = parameters[3];//第一个圆锥滚子轴承
                tapered0.mDataStorageDict["轴承朝向"].Value = parameters[4];
                tapered1.mDataStorageDict["轴承定位面"].Value = parameters[5];
                tapered1.mDataStorageDict["轴承定位面距基准面距离"].Value = parameters[6];//第二个圆锥滚子轴承
                tapered1.mDataStorageDict["轴承朝向"].Value = parameters[7];

                for (int i = 0; i < 2; i++)
                {
                    var tapered = tapereds[i];
                    tapered.mDataStorageDict["轴承内径d"].Value = parameters[8];
                    tapered.mDataStorageDict["轴承外径D"].Value = parameters[9];
                    tapered.mDataStorageDict["轴承宽度T"].Value = parameters[10];
                    tapered.mDataStorageDict["轴承宽度B"].Value = parameters[11];
                    tapered.mDataStorageDict["轴承宽度C"].Value = parameters[12];
                    tapered.mDataStorageDict["基本额定动载荷Cr"].Value = parameters[13];
                    tapered.mDataStorageDict["基本额定静载荷C0r"].Value = parameters[14];
                    tapered.mDataStorageDict["计算系数e"].Value = parameters[15];
                    tapered.mDataStorageDict["计算系数Y"].Value = parameters[16];
                    tapered.mDataStorageDict["计算系数Y0"].Value = parameters[17];
                    tapered.mDataStorageDict["作用点距离左端面距离a"].Value = parameters[18];
                    tapered.mDataStorageDict["轴承类型"].Value = CTANBearing.TaperedRollerBearing;
                }
            }
            else
            {
                CTANBearing? angular0 = FindSingleRoleBearing(BearingList, LeftAngularContactRoleName);
                CTANBearing? angular1 = FindSingleRoleBearing(BearingList, RightAngularContactRoleName);
                if (angular0 == null)
                    angular0 = CreateRecommendedBearing(LeftAngularContactRoleName);
                else
                    EnsureRecommendedBearingState(angular0, LeftAngularContactRoleName);
                if (angular1 == null)
                    angular1 = CreateRecommendedBearing(RightAngularContactRoleName);
                else
                    EnsureRecommendedBearingState(angular1, RightAngularContactRoleName);

                var angulars = new[] { angular0, angular1 };
                //更新两个角接触球轴承的定位参数
                angular0.mDataStorageDict["轴承定位面"].Value = parameters[2];
                angular0.mDataStorageDict["轴承定位面距基准面距离"].Value = parameters[3];
                angular0.mDataStorageDict["轴承朝向"].Value = parameters[4];
                angular1.mDataStorageDict["轴承定位面"].Value = parameters[5];
                angular1.mDataStorageDict["轴承定位面距基准面距离"].Value = parameters[6];
                angular1.mDataStorageDict["轴承朝向"].Value = parameters[7];

                for (int i = 0; i < 2; i++)
                {
                    var angularContactBall = angulars[i];
                    angularContactBall.mDataStorageDict["轴承内径d"].Value = parameters[8];
                    angularContactBall.mDataStorageDict["轴承外径D"].Value = parameters[9];
                    angularContactBall.mDataStorageDict["轴承宽度B"].Value = parameters[10];
                    angularContactBall.mDataStorageDict["接触角"].Value = Math.Round(parameters[11] * 180 / Math.PI);
                    angularContactBall.mDataStorageDict["基本额定动载荷Cr"].Value = parameters[13];
                    angularContactBall.mDataStorageDict["基本额定静载荷C0r"].Value = parameters[14];
                    angularContactBall.mDataStorageDict["作用点距离左端面距离a"].Value = parameters[18];
                    angularContactBall.mDataStorageDict["轴承类型"].Value = CTANBearing.AngularContactBallBearing;
                }
            }

            BearingCount = BearingList.Count;
            if (mainBearing != null)
            {
                mainBearing.mBearingCount = mainBearing.mBearingList?.Count ?? BearingList.Count;
                mainBearing.RefreshMainDesignState();
            }
            else if (crankSystem != null)
                crankSystem.mBearingCount = crankSystem.mBearingList?.Count ?? BearingList.Count;
            RaiseListChanged();
            return true;
        }

        public void AddBearingsList(double[] InputParams)
        {
            _ = TryAddBearingsList(InputParams, out _);
        }
#endregion
    }
}
