using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Diagnostics.Eventing.Reader;
using RVReducerDesignApp;

namespace RVReducerDesignApp
{
    public partial class CTANBasicPage : Page
    {
        public CTANBasicPage()
        {
        }
    }
    public class CTANScrollPage : ScrollViewer
    {
        public const string CycloidPairOverviewScrollViewerName = "CycloidPairOverviewScrollViewer";
        private const double DefaultWheelLineHeight = 16.0;

        public CTANBasicPage mPage = new CTANBasicPage();
        public Frame mFrameForPage = new Frame();
        public CTANScrollPage()
        {
            this.Content = mFrameForPage;
            mFrameForPage.Content = mPage;
            PreviewMouseWheel += CTANScrollPage_PreviewMouseWheel;
        }

        // 摆线针轮副总览等嵌套滚动场景中，内部 ScrollViewer 会先于外层工作区
        // 接收到滚轮事件（且常因外层无限高度测量导致其自身没有有效滚动余量却仍
        // 处在事件路径上）。这里在隧道阶段只处理“鼠标下存在内层 ScrollViewer”的
        // 场景：内层在当前方向还能滚动时保持原样；内层无余量或为摆线总览内部
        // ScrollViewer 时，把滚轮增量转发给最近的外层 CTANScrollPage。仅当外层
        // 垂直偏移实际改变时才标记 Handled，否则放行给原控件或内层处理。
        private void CTANScrollPage_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled || e.Delta == 0)
                return;
            if (e.OriginalSource is not DependencyObject source)
                return;

            ScrollViewer? innerScroll = FindNearestInnerScrollViewer(source);
            if (innerScroll == null)
                return;

            bool isCycloidOverview = string.Equals(
                innerScroll.Name,
                CycloidPairOverviewScrollViewerName,
                StringComparison.Ordinal);
            if (!isCycloidOverview && CanScrollVerticallyInDirection(innerScroll, e.Delta))
                return;

            CTANScrollPage? outerScroll = FindNearestOuterScrollPage(innerScroll);
            if (outerScroll == null)
                return;

            double deltaPixels = CalculateWheelOffsetDelta(outerScroll, e.Delta);
            if (deltaPixels == 0.0)
                return;

            double before = outerScroll.VerticalOffset;
            double target = before - deltaPixels;
            double maxOffset = Math.Max(0.0, outerScroll.ScrollableHeight);
            if (target < 0.0)
                target = 0.0;
            else if (target > maxOffset)
                target = maxOffset;
            if (Math.Abs(target - before) <= 0.01)
                return;

            outerScroll.ScrollToVerticalOffset(target);
            if (Math.Abs(outerScroll.VerticalOffset - before) <= 0.01)
                outerScroll.UpdateLayout();
            if (Math.Abs(outerScroll.VerticalOffset - before) <= 0.01)
                return;

            e.Handled = true;
        }

        private ScrollViewer? FindNearestInnerScrollViewer(DependencyObject source)
        {
            DependencyObject? current = source;
            while (current != null && !ReferenceEquals(current, this))
            {
                // 嵌套的工作区滚动页由其自身的隧道处理器接管，外层不越级处理。
                if (current is CTANScrollPage)
                    return null;
                if (current is ScrollViewer viewer)
                    return viewer;
                current = GetTreeParent(current);
            }
            return null;
        }

        private static CTANScrollPage? FindNearestOuterScrollPage(DependencyObject innerScroll)
        {
            DependencyObject? current = GetTreeParent(innerScroll);
            while (current != null)
            {
                if (current is CTANScrollPage page)
                    return page;
                current = GetTreeParent(current);
            }
            return null;
        }

        private static bool CanScrollVerticallyInDirection(ScrollViewer viewer, int delta)
        {
            if (viewer.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled)
                return false;
            double scrollable = viewer.ScrollableHeight;
            if (!double.IsFinite(scrollable) || scrollable <= 0.01)
                return false;
            double offset = viewer.VerticalOffset;
            if (delta > 0)
                return offset > 0.01;
            if (delta < 0)
                return offset < scrollable - 0.01;
            return false;
        }

        private static double CalculateWheelOffsetDelta(CTANScrollPage outer, int wheelDelta)
        {
            double notches = wheelDelta / 120.0;
            int lines = SystemParameters.WheelScrollLines;
            if (lines == 0)
                return 0.0;
            if (lines < 0)
            {
                double pageStep = outer.ViewportHeight - DefaultWheelLineHeight;
                if (pageStep < DefaultWheelLineHeight)
                    pageStep = DefaultWheelLineHeight;
                return notches * pageStep;
            }
            return notches * lines * DefaultWheelLineHeight;
        }

        private static DependencyObject? GetTreeParent(DependencyObject node)
        {
            if (node is Visual || node is System.Windows.Media.Media3D.Visual3D)
            {
                DependencyObject? visualParent = VisualTreeHelper.GetParent(node);
                if (visualParent != null)
                    return visualParent;
            }
            return LogicalTreeHelper.GetParent(node);
        }
    }

    //基本页面定义，包括输入文本框表，输出表
    public class CTANBasicContentPageObj
    {
        public static string[] mHeadText = new string[] { "名称", "单位", "数值" };
        public static string[] mShaftAssembleText = new string[]
{
                    "定位面","",
                    "定位面距基准面距离","毫米",
                    "Y方向偏移","毫米",

};
        //输入页
        public CTANGrid mInputPageGrid = new CTANGrid();
        public CTANGridWithControl[] mInputGridList;
        //属性页
        public Grid mPropertyGrid = new Grid();
        public CTANGridWithControl[] mPropertyGridList;
        //输出页
        public CTANGrid mOutputPageGrid = new CTANGrid();
        public CTANDataTable mOutputDataTable = new CTANDataTable();
        //示例页
        public Grid mExamplePageGrid = new Grid();
        //三维显示页        
        public Grid m3DPageGrid = new Grid();
        
        //该页面的数据存储字典
        public CTANDict mDataStorageDict = new CTANDict();
        //public CTANDict mTotalDataStorageDict = new CTANDict();
        //存储树
        public TreeViewItem mTreeViewItem = new TreeViewItem();
        //进行轴组装所需的数据
        //Id
        public int mID = -1;
        // 数据持久化唯一键；未显式设置时使用树节点显示名称。
        public string? mDataKey;

        // 获取保存和加载时使用的稳定键，避免空标题触发空引用。
        public string GetDataKey()
        {
            if (!string.IsNullOrWhiteSpace(mDataKey))
                return mDataKey;

            return mTreeViewItem?.Header?.ToString() ?? string.Empty;
        }
        //所属的轴page
        public CTANBasicContentPageObj mBelongedShaftPage;
        public Image mImage = new Image();
        ////测试
        //public CTANGrid mPageGrid = new CTANGrid();
        private void Initializing(bool InRegisterToPageDictionary)
        {
            mTreeViewItem.DataContext = this;
            mInputPageGrid.DataContext = this;
            if (InRegisterToPageDictionary)
                AssignPageToIDDict(MainWindow.sPageIDDict);
            mBelongedShaftPage = null;
        }
        public CTANBasicContentPageObj()
        {
            Initializing(true);
        }
        public CTANBasicContentPageObj(string InTreeViewItemHead)
        {
            Initializing(true);
            mTreeViewItem.Header = InTreeViewItemHead;
        }

        // 嵌套编辑页面可复用页面布局，但不进入工程页面注册表。
        protected CTANBasicContentPageObj(bool InRegisterToPageDictionary)
        {
            Initializing(InRegisterToPageDictionary);
        }

        //将页面放入ID字典
        public void AssignPageToIDDict(Dictionary<int, CTANBasicContentPageObj> IOIDDict)
        {
            for (int i = 0; i < 10000000; i++)
            {
                if(!IOIDDict.ContainsKey(i))
                {
                    mID = i;
                    IOIDDict.Add(i, this);
                    break;
                }
            }
        }
        public void ExportPageToStringIDDict(Dictionary<string, int> OutDict)
        {
            OutDict.Add(mTreeViewItem.Header as string, mID);
        }
        //删除轴所属关系
        public void DeleteFromShaft()
        {
            if(mBelongedShaftPage!=null)
            {
                (mBelongedShaftPage as CTANCrankShaftSystem).mComponentList.Remove(mID);
                mBelongedShaftPage = null;
            }
        }
        public void AssignToShaft(CTANCrankShaftSystem InShaftPage)
        {
            DeleteFromShaft();
            InShaftPage.mComponentList.Add(mID, this);
            mBelongedShaftPage = InShaftPage;
        }
        public void BindingDictToOutputTable(CTANDict InSourceDict, int InBindingColumnIndex)
        {
            string TmpBindingKey;
            for (int i = 0; i < mOutputDataTable.Rows.Count; i++)
            {
                TmpBindingKey = (string)mOutputDataTable.Rows[i][0];
                BindingOperations.SetBinding(InSourceDict[TmpBindingKey],
                    CTANDouble.ValueProperty,
                    new Binding("[" + InBindingColumnIndex.ToString() + "]") { Source = mOutputDataTable.Rows[i], Mode = BindingMode.OneWayToSource });
            }
        }
        public void BindingDictToOutputTableZJ(CTANDataTable[] mOutputTables, CTANDict InSourceDict, int InBindingColumnIndex)
        {
            string TmpBindingKey;
            for (int j = 0; j < mOutputTables.Length; j++)
            {
                for (int i = 0; i < mOutputTables[j].Rows.Count; i++)
                {
                    TmpBindingKey = (string)mOutputTables[j].Rows[i][0];
                    BindingOperations.SetBinding(InSourceDict[TmpBindingKey],
                        CTANDouble.ValueProperty,
                        new Binding("[" + InBindingColumnIndex.ToString() + "]") { Source = mOutputTables[j].Rows[i], Mode = BindingMode.OneWayToSource });
                }
            }
        }
        public virtual double ReturnAssembleDistance()
        {
            return mDataStorageDict["定位面距基准面距离"].Value;
        }
        public virtual double ReturnGeometryWidth()
        {
            return mDataStorageDict["设计齿宽"].Value;
        }
        public virtual double ReturnGeometryDiameter()
        {
            return mDataStorageDict["轴承外径D"].Value;
        }
        public virtual double ReturnBearingInnerDiameter()
        {
            return mDataStorageDict["轴承内径"].Value;
        }
        public virtual double ReturnCycloidGearRf()
        {
            return mDataStorageDict["摆线轮齿根圆直径"].Value;
        }
        public virtual int ReturnAssembleFaceType()
        {
            int tmpAssebleFaceType = Convert.ToInt32(mDataStorageDict["定位面"].Value);
            if (tmpAssebleFaceType==CTANRVSet.AssembleLeftBaseNotation)
            {
                return 1;
            }
            else if (tmpAssebleFaceType == CTANRVSet.AssembleMiddleBaseNotation)
            {
                return 0;
            }
            else
            {
                return -1;
            }
        }
        public virtual double ReturnYDirectionOffset()
        {
            return mDataStorageDict["Y方向偏移"].Value;
        }
        public virtual string ReturnBearingType()
        {
            int tmpBearingType = Convert.ToInt32(mDataStorageDict["轴承类型"].Value);
            {
                if (tmpBearingType == CTANBearing.DeepGrooveBallBearing)
                {
                    return "深沟球轴承";
                }
                else if (tmpBearingType == CTANBearing.NeedleBearing)
                {
                    return "滚针轴承";
                }
                else 
                {
                    return "圆锥滚子轴承";
                }
            }
        }
            
        public virtual double ReturnTaperedBearingB()
        {
            return mDataStorageDict["轴承宽度B"].Value;
        }
        public virtual double ReturnTaperedBearingC()
        {
            return mDataStorageDict["轴承宽度C"].Value;
        }
        public virtual int ReturnTaperedDirection()
        {
            int tmpTaperedDirection = Convert.ToInt32(mDataStorageDict["轴承朝向"].Value);
            if (tmpTaperedDirection == CTANBearing.BearingExForceToRightNotation)
            {
                //return "右侧受力";
                return 1;
            }
            else
            {
                return -1;
                //return "左侧受力";
            }
        }
        public void BindingDictToOutputTable(int InBindingColumnIndex)
        {
            BindingDictToOutputTable(mDataStorageDict, InBindingColumnIndex);
        }
        public virtual void CalPageData()
        {

        }
        public virtual void UpdatePageControlContent()
        {
        }
        public virtual void UpdateDllInputDoubleList(int DllInputStartIndex, double[] IODllInputData)
        {

        }
        public virtual void UpdateDllOutputDoubleList(int DllInputStartIndex, double[] IODllOutputData)
        {

        }

    }
}




