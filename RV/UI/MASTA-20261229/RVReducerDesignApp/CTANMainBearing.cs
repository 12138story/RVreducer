using Mysqlx.Notice;
using Mysqlx.Session;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static iTextSharp.awt.geom.Point2D;
using Frame = System.Windows.Controls.Frame;

namespace RVReducerDesignApp
{
    public partial class CTANMainBearing : CTANBasicContentPageObj
    {
        [DllImport(@"RVReducerBasic.dll", EntryPoint = "RecommondMainBearing", ExactSpelling = false, CallingConvention = CallingConvention.Cdecl)]
        public static extern void RecommondMainBearing(ref double Indata, ref double OutDatan);

        // 主轴承自己的轴承列表
        public List<CTANBearing> mBearingList = new List<CTANBearing>();
        private BearingMenuHelper mBearingMenuHelper;
        public int mBearingCount
        {
            get => mBearingMenuHelper?.BearingCount ?? 0;
            set { if (mBearingMenuHelper != null) mBearingMenuHelper.BearingCount = value; }
        }

        public CTANRVSet mBelongedSet;//所属的RV减速器
        private UIMainBearing mUIMainBearing = new UIMainBearing();
        private Frame mFrame = new Frame();
        private CTANButton mButton = new CTANButton("主轴承计算");

        private static string[] mMainBearingInputParaText = new string[]
        {
            "Fx","N",
            "Fy","N",
            "Fz","N",
            "Mx","N·m",
            "My","N·m",
            "Mz","N·m",
            "作用点的Z轴坐标","mm",
            "轴承转速","转/分钟",
            "主轴许用弯曲正应力","Mpa",
            "主轴许用剪应力","Mpa",
            "轴承设计寿命", "小时" ,
            "主轴承类型","",
        };
        private double[] mBearingDrawPara = new double [30];
        private string mLastCalculationStatus = string.Empty;
        private bool mLastCalculationSucceeded;
        /// <summary>最近一次主轴承推荐/应用操作状态；失败时为简短明确原因，成功时只说明按设计寿命筛选。</summary>
        public string LastCalculationStatus => mLastCalculationStatus;
        /// <summary>最近一次主轴承推荐预览或应用操作是否成功完成。</summary>
        public bool LastCalculationSucceeded => mLastCalculationSucceeded;
        public CTANMainBearing() 
        {
            mTreeViewItem.Name = "主轴";
            mTreeViewItem.Header = "主轴";
            SetInputPage();
            SetOutputPage();

            // 使用帮助类创建菜单
            mBearingMenuHelper = new BearingMenuHelper(mBearingList, mTreeViewItem);
            mBearingMenuHelper.SetupContextMenu();
            mTreeViewItem.AddHandler(
                BearingMenuHelper.ListChangedEvent,
                new RoutedEventHandler(OnMainBearingListChangedForDesign));
            InitializeMainDesignTracking();
        }
        private void SetInputPage()
        {           
            mInputGridList = new CTANGridWithControl[] { new CTANGridWithControl() };
            mDataStorageDict.SetDataStorageDictionary(0, 2, mMainBearingInputParaText.Count() / 2, mMainBearingInputParaText);
            mInputPageGrid.SetGridRowAndColumn(2, 1);
            mInputGridList[0].SetGridRowAndColumn(mMainBearingInputParaText.Count() / 2 + 1, 3);
            mInputGridList[0].SetGridControlByCreateDisplayTextBox(0, 0, mHeadText.Length, mHeadText);
            mInputGridList[0].SetGridControlByCreateDisplayTextBox(1, 0, 2, mMainBearingInputParaText);
            mInputGridList[0].SetGridControlByCreateInputTextBox(1, mMainBearingInputParaText.Count() / 2 - 1, 2, 1);
            mInputGridList[0].SetGridControlByCreateComboBox("主轴承类型", 2, [0, 1], ["圆锥滚子轴承", "角接触球轴承"]);
            mInputGridList[0].BingdingGridFromDict(1, mMainBearingInputParaText.Count() / 2, 2, mDataStorageDict);
            mInputGridList[0].SetGroupInGrid(0, 0, "输入参数", mInputPageGrid);

            //计算按钮所在网格
            mButton.AddClickEvent(CalculateMainBearingBtn_Clicked);
            CTANGridWithControl mButtonGrid = new CTANGridWithControl();
            mButtonGrid.SetGridRowAndColumn(1, 5);
            mButtonGrid.AssignControlToGrid(0, 2, mButton);
            mInputPageGrid.AssignControlToGrid(1, 0, mButtonGrid);

            //mButton.AddClickEvent(CalculateMainBearingBtn_Clicked);
            //CTANGridWithControl tmpInputMainBearingGrid = new CTANGridWithControl();
            //tmpInputMainBearingGrid.SetGridRowAndColumn(1, 5);
            //tmpInputMainBearingGrid.AssignControlToGrid(0, 2, mButton);
            //mInputPageGrid.Children.Add(tmpInputMainBearingGrid);
            testPara();
        }
        private void testPara()
        {
            mDataStorageDict["Fx"].Value = 1000;
            mDataStorageDict["Fy"].Value = 1000;
            mDataStorageDict["Fz"].Value = 1000;
            mDataStorageDict["Mx"].Value = 1000;
            mDataStorageDict["My"].Value = 1000;
            mDataStorageDict["Mz"].Value = 1000;
            mDataStorageDict["作用点的Z轴坐标"].Value = 10;          
        }
        private void CalculateMainBearingBtn_Clicked(object sender, RoutedEventArgs e)
        {
            if (!TryPreviewMainBearing(out string error))
            {
                System.Windows.MessageBox.Show(error, "主轴承推荐预览失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 兼容原入口：只触发主轴承推荐预览，不写入示意图、轴承列表或工程。
        /// 必须显式调用 <see cref="TryApplyMainBearingPreview(out string)"/> 才会应用预览结果。
        /// </summary>
        internal bool TryCalculateMainBearing(out string error)
        {
            return TryPreviewMainBearing(out error);
        }

        private bool TryGetFiniteInput(string key, out double value)
        {
            value = 0d;
            if (mDataStorageDict == null
                || !mDataStorageDict.TryGetValue(key, out CTANDouble? entry)
                || entry == null)
            {
                return false;
            }
            value = entry.Value;
            return IsFiniteValue(value);
        }

        private static bool IsFiniteValue(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsPositiveFiniteValue(double value)
        {
            return IsFiniteValue(value) && value > 0d;
        }

        private static string ValidateMainBearingOutputDimensions(double[] data, int bearingType)
        {
            if (data == null || data.Length <= 20)
                return "主轴承推荐输出尺寸无效。";
            if (!IsPositiveFiniteValue(data[0]) || !IsPositiveFiniteValue(data[1]))
                return "主轴承推荐输出尺寸无效。";
            double inner = data[8];
            double outer = data[9];
            double width = data[10];
            if (!IsPositiveFiniteValue(inner) || !IsPositiveFiniteValue(outer) || outer <= inner
                || !IsPositiveFiniteValue(width)
                || !IsPositiveFiniteValue(data[13]) || !IsPositiveFiniteValue(data[14]))
            {
                return "主轴承推荐输出尺寸无效。";
            }
            if (bearingType == CTANBearing.TaperedRollerBearing)
            {
                if (!IsPositiveFiniteValue(data[11])
                    || !IsPositiveFiniteValue(data[12])
                    || !IsFiniteValue(data[15])
                    || !IsFiniteValue(data[16])
                    || !IsFiniteValue(data[17])
                    || !IsFiniteValue(data[18]) || data[18] < 0d)
                {
                    return "主轴承推荐输出尺寸无效。";
                }
            }
            else
            {
                double contactAngle = data[11];
                if (!IsFiniteValue(contactAngle) || contactAngle < 0d || contactAngle > Math.PI
                    || !IsFiniteValue(data[18]) || data[18] < 0d)
                {
                    return "主轴承推荐输出尺寸无效。";
                }
            }
            return string.Empty;
        }

        private bool FailMainBearing(string message, out string error)
        {
            error = message;
            mLastCalculationSucceeded = false;
            mLastCalculationStatus = message;
            return false;
        }
        private void SetOutputPage()
        {
            mFrame.Content = mUIMainBearing;
            mOutputPageGrid.Children.Add(mFrame);
        }
    }
}
