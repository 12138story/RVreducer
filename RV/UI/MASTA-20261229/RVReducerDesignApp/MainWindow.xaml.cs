using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;
using System.IO;
using static Org.BouncyCastle.Math.EC.ECCurve;
using RVReducerDesignApp.TANUI;
using RVReducerDesignApp;
using RVReducerDesignApp.Views;
using Mysqlx.Session;
//using RVReducerDesignApp;

namespace RVReducerDesignApp
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        //页面ID列表
        public static Dictionary<int, CTANBasicContentPageObj> sPageIDDict = new Dictionary<int, CTANBasicContentPageObj>();
        ////基本页面
        //public static UITANInsertSymmetryComponent sUISymmetryComponentInsert = new UITANInsertSymmetryComponent();


        CTANRVSet mRVElementSet = new CTANRVSet();
        public TreeView mTreeView = new TreeView();

        CTANScrollPage mInputPage = new CTANScrollPage();
        CTANScrollPage mOutputPage = new CTANScrollPage();
        CTANScrollPage mExamplePage = new CTANScrollPage();
        CTANScrollPage m3DPage = new CTANScrollPage();
        CTANScrollPage mPropertyPage = new CTANScrollPage();
        private readonly ShellFigureViewer mFigureViewer = new ShellFigureViewer();
        private readonly List<Image> mWatchedFigureImages = new List<Image>();
        private static readonly DependencyPropertyDescriptor sFigureImageSourceDescriptor =
            DependencyPropertyDescriptor.FromProperty(Image.SourceProperty, typeof(Image));
        private bool mFigureHostBound;
        private bool mRefreshingFigureHost;
        private const double FigureViewportHorizontalInset = 16.0;
        private const double FigureViewportVerticalInset = 12.0;
        AIChatPanel mAIChatPanel = new();
        private bool mSyncingAppearance;
        private readonly List<RadioButton> mShellModuleButtons = new List<RadioButton>();
        private IReadOnlyList<ShellNavigationModule> mShellModules = Array.Empty<ShellNavigationModule>();
        private ShellNavigationModule? mCurrentShellModule;
        private CTANBasicContentPageObj? mSelectedPageObject;
        private TreeViewItem? mSelectedTreeItem;
        private bool mSyncingNavigation;
        private bool mShellNavigationInitialized;
        private bool mInShellSelection;
        private readonly ConditionalWeakTable<ContextMenu, object> mHookedShellContextMenus = new ConditionalWeakTable<ContextMenu, object>();
        private ShellNavigationSearchIndex? mShellSearchIndex;
        private IReadOnlyList<ShellSearchResult> mShellSearchResults = Array.Empty<ShellSearchResult>();
        private IInputElement? mShellSearchReturnFocus;
        private bool mSyncingSearchQuery;
        private DispatcherTimer? mShellStatusNoticeTimer;
        private bool mShellStatusNoticeIsCalculationSuccess;
        private bool mModuleClickHandledByChecked;
        private ShellCalculationFreshness? mCalculationFreshness;
        private TextBlock? mOutputResultStatusText;
        private bool mShellAssistantOpen;
        private int mAssistantMotionVersion;
        private bool mAssistantCloseWidthDone;
        private bool mAssistantCloseSlideDone;
        private bool mShellSearchOpen;
        private int mSearchMotionVersion;
        private bool mAppearancePanelOpen;
        private int mAppearanceMotionVersion;
        private UIElement? mActiveContentMotionTarget;
        private string mLastPageMotionKey = string.Empty;
        private string mLastCategoryMotionKey = string.Empty;
        private bool mSyncingMotionPreference;
        private SelectionChangedEventHandler? mCategorySelectionChangedHandler;
        private bool mCurrentOutputHasStyledDataGrid;

        public MainWindow() : this(null, true)
        {
        }

        public MainWindow(bool enableProjectLibrary) : this(null, enableProjectLibrary)
        {
        }

        public MainWindow(ShellProjectLibraryStore store) : this(store ?? throw new ArgumentNullException(nameof(store)), true)
        {
        }

        private MainWindow(ShellProjectLibraryStore? store, bool enableProjectLibrary)
        {
            mRVElementSet.mCrankShaftSystem.mBelongedSet = mRVElementSet;
            //添加树视图
            InitializeComponent();
            ModelHierarchyTree.AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler((_, args) => args.Handled = true));
            ShellAssistantPanel.AiPanel = mAIChatPanel;
            ShellAssistantPanel.CloseRequested += ShellAssistantPanel_CloseRequested;
            ShellAssistantPanel.PageChanged += ShellAssistantPanel_PageChanged;
            ShellAssistantPanel.LocateParameterRequested += LocateShellParameterFromAssistant;
            mShellModuleButtons.AddRange(new[]
            {
                ShellModuleConditions, ShellModuleGear, ShellModuleCycloid, ShellModuleShaft, ShellModuleMain
            });
            UiAppearanceManager.Initialize();
            UiAppearanceManager.ApplyCurrentResources();
            ShellMotion.Initialize();
            CTANGridWithControl.RefreshDefaultRowHeights();
            ShellParameterCards.Install(mRVElementSet, mInputPage, OpenParameterHelp);
            ShellParameterGearCards.Install(mRVElementSet, mInputPage, OpenParameterHelp);
            ShellCycloidParameterCards.Install(mRVElementSet, mInputPage, OpenParameterHelp);
            mCalculationFreshness = new ShellCalculationFreshness(mRVElementSet);
            mCalculationFreshness.Changed += MainWindow_CalculationFreshnessChanged;
            Closed += MainWindow_Closed;
            Closing += MainWindow_Closing;
            mSyncingAppearance = true;
            try
            {
                SetAppearanceRadios(
                    UiAppearanceManager.Current.Theme,
                    UiAppearanceManager.Current.FontScale,
                    UiAppearanceManager.Current.UnitDisplayMode);
            }
            finally
            {
                mSyncingAppearance = false;
            }
            InitializeMotionPreferenceUi();
            if (TryFindResource("ShellTreeViewStyle") is Style treeViewStyle)
                mTreeView.Style = treeViewStyle;
            if (TryFindResource("ShellTreeViewItemStyle") is Style treeViewItemStyle)
                mTreeView.Resources[typeof(TreeViewItem)] = new Style(typeof(TreeViewItem), treeViewItemStyle);
            mTreeView.Focusable = false;
            mTreeView.IsTabStop = false;
            mTreeView.IsHitTestVisible = false;
            KeyboardNavigation.SetTabNavigation(mTreeView, KeyboardNavigationMode.None);
            ShellLegacyTreeHost.Child = mTreeView;
            mTreeView.Items.Add(mRVElementSet.mTreeViewItem);
            // 左侧冗余“对象预览”已从壳体移除：保留原 CTANScrollPage / mPropertyGrid 内存引用兼容，
            // 不再挂载到主窗口视觉树，也不占任何行高；静态原图改由 2D 图例统一可达。
            mPropertyPage.Margin = new Thickness(18, 4, 18, 14);
            mPropertyPage.Background = Brushes.Transparent;
            mPropertyPage.SetResourceReference(TextElement.ForegroundProperty, "ShellDataIslandInkBrush");
            mPropertyPage.SetResourceReference(TextElement.FontSizeProperty, "ShellParamLabelFontSize");
            mPropertyPage.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            mPropertyPage.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            mPropertyPage.Visibility = Visibility.Collapsed;
            UpdatePropertyAreaLayout();
            //添加Frame框架视图
            RefreshProperties();
            //ContentGrid.Children.Add(mContentPage);
            InitializeCompactWorkspace();
            mOutputTab.Content = mOutputPage;
            mExampleTab.Content = mExamplePage;
            m3DTab.Content = m3DPage;
            mAITab.Content = null;
            mAITab.Visibility = Visibility.Collapsed;
            m3DTab.Visibility = Visibility.Collapsed; // 不启用3D页面
            mExampleTab.Visibility = Visibility.Collapsed;
            mExamplePage.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            mExamplePage.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            ConfigureFigureHostBindings();
            ApplyShellContentHostSurfaces();
            ////测试代码
            //CTANBasicControl TestTANControl = new CTANBasicControl();
            //TestTANControl.mControlObj = new Button();
            //myFrame.Content = mContentPage;
            this.AddHandler(Window.SizeChangedEvent, new RoutedEventHandler(Window_SizeChanged));
            this.AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler(MainContentGridRefresh));
            this.AddHandler(BearingMenuHelper.ListChangedEvent, new RoutedEventHandler(ShellBearingListChanged));
            this.AddHandler(
                System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
                new TextChangedEventHandler(MainWindow_InputTextChanged));
            this.AddHandler(
                System.Windows.Controls.Primitives.Selector.SelectionChangedEvent,
                new SelectionChangedEventHandler(MainWindow_MainBearingSelectionChanged),
                true);
            this.Loaded += MainWindow_Loaded;
            this.Unloaded += MainWindow_Unloaded;
            //mContentTab.Selected() += MainContentGridRefresh;
            mContentTab.SelectionChanged += MainContentGridRefresh;
            mCategorySelectionChangedHandler = new SelectionChangedEventHandler(InnerCategoryTab_SelectionChanged);
            mContentTab.AddHandler(TabControl.SelectionChangedEvent, mCategorySelectionChangedHandler, true);
            ExpandAllTreeItems(mRVElementSet.mTreeViewItem);
            AttachShellModuleContextMenus();
            InitializeShellNavigation();
            RefreshCalculationFreshnessDisplay();
            InitializeShaftWorkspaceBridge();
            InitializeProjectWorkspace(store, enableProjectLibrary);
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            EnsureShaftModelSubscription();
            UpdateShellSidebarWidth();
            UpdateShellAssistantWidth();
            // 初始进入工作区时显示第一个真实对象，避免中央区域空白。
            if (mContentTab.SelectedItem == null && mContentTab.Items.Count > 0)
                mContentTab.SelectedIndex = 0;
            if (mTreeView.SelectedItem == null && mTreeView.Items.Count > 0
                && mTreeView.Items[0] is TreeViewItem firstItem)
            {
                mInShellSelection = true;
                try
                {
                    ExpandTreePath(firstItem);
                    mSelectedPageObject = firstItem.DataContext as CTANBasicContentPageObj ?? mRVElementSet;
                    mSelectedTreeItem = firstItem;
                    firstItem.IsSelected = true;
                }
                finally
                {
                    mInShellSelection = false;
                }
                RefreshShellContentForSelection(mSelectedPageObject, firstItem);
            }
            else if (mTreeView.SelectedItem is TreeViewItem selectedItem
                && selectedItem.DataContext is CTANBasicContentPageObj selectedPage)
            {
                mSelectedPageObject = selectedPage;
                mSelectedTreeItem = selectedItem;
                RefreshShellContentForSelection(selectedPage, selectedItem);
            }
            else
            {
                UpdateShellSelection(mSelectedPageObject, mSelectedTreeItem);
            }
            EnforceInitialShellTabState();
        }

        //private void TestButton_Click(object sender, RoutedEventArgs e)
        //{
        //    UIZHOURecommand uIZHOURecommand = new UIZHOURecommand();
        //    uIZHOURecommand.mSetWindow.mRVSet = mRVElementSet;
        //    uIZHOURecommand.mSetWindow.SetUI();
        //    uIZHOURecommand.ShowDialog();

        //}
        private void CalButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsMainBearingModuleActive() || IsMainBearingPageObject(GetCurrentSelectedPageObject()))
            {
                ShowShellStatusNotice("主轴模块请在设计工作区内完成主轴承设计。");
                RefreshCalculationFreshnessDisplay();
                return;
            }
            CTANBasicContentPageObj? pageObject = GetCurrentSelectedPageObject();
            ShellCalculationRoute route = ResolveEngineeringAnalysisRoute(pageObject);
            if (!route.HasDirectCalculation || route.Target == null)
            {
                string notice = !string.IsNullOrWhiteSpace(route.NoExecutionNotice)
                    ? route.NoExecutionNotice
                    : "当前页没有独立计算入口。";
                ShowShellStatusNotice(notice);
                RefreshCalculationFreshnessDisplay(route);
                return;
            }
            if (mCalculationFreshness != null
                && !mCalculationFreshness.TryValidateAndCommitInputs(route, out IReadOnlyList<string> invalidFields))
            {
                string invalidNotice = ShellCalculationFreshness.BuildInputInvalidNotice(invalidFields);
                ShowShellStatusNotice(invalidNotice);
                RefreshCalculationFreshnessDisplay(route);
                return;
            }
            mCalculationFreshness?.BeginCalculation(route);
            try
            {
                route.Target.CalPageData();
                string invalidReason = GetCalculationInvalidReason(route);
                if (!string.IsNullOrWhiteSpace(invalidReason))
                {
                    mCalculationFreshness?.CompleteCalculationFailure(
                        route,
                        invalidReason,
                        diagnosticOutputReturned: route.Kind != ShellCalculationRouteKind.CrankShaftSystem);
                    ShowShellStatusNotice("计算未完成：" + invalidReason);
                }
                else
                {
                    mCalculationFreshness?.CompleteCalculationSuccess(route);
                    string notice = !string.IsNullOrWhiteSpace(route.ExecutionNotice)
                        ? route.ExecutionNotice
                        : "计算已执行，结果已更新（不代表工程校核通过）。";
                    ShowShellStatusNotice(notice, isCalculationSuccess: true);
                }
            }
            catch (Exception ex)
            {
                mCalculationFreshness?.CompleteCalculationFailure(route, ex.Message);
                ShowShellStatusNotice("计算未完成：" + ex.Message);
            }
            RefreshCalculationFreshnessDisplay(route);
        }

        private static string GetCalculationInvalidReason(ShellCalculationRoute route)
        {
            if (route?.Target == null)
                return string.Empty;
            switch (route.Kind)
            {
                case ShellCalculationRouteKind.Whole:
                    if (route.Target is CTANRVSet rvSet)
                    {
                        return FindNonFiniteOutputReason(
                            rvSet,
                            new[] { "太阳轮力矩", "太阳轮转速", "摆线轮力矩", "摆线轮转速" },
                            "关键整机输出无效");
                    }
                    return string.Empty;
                case ShellCalculationRouteKind.GearPair:
                    return route.Target is CTANInvGearPair gearPair
                        ? gearPair.LastCalculationInvalidReason ?? string.Empty
                        : string.Empty;
                case ShellCalculationRouteKind.CycloidPair:
                    if (route.Target is CTANCycloidGearPair cycloidPair)
                    {
                        var cycloidOutputNames = new List<string>();
                        for (int i = 0; i + 1 < CTANCycloidGearPair.mOutPutHeadName.Length; i += 2)
                            cycloidOutputNames.Add(CTANCycloidGearPair.mOutPutHeadName[i]);
                        return FindNonFiniteOutputReason(cycloidPair, cycloidOutputNames, "关键摆线针轮副输出无效");
                    }
                    return string.Empty;
                case ShellCalculationRouteKind.CrankShaftSystem:
                    return GetCrankShaftCalculationInvalidReason(route);
                default:
                    return string.Empty;
            }
        }

        private static string FindNonFiniteOutputReason(
            CTANBasicContentPageObj pageObject,
            IEnumerable<string> outputKeys,
            string prefix)
        {
            if (pageObject?.mDataStorageDict == null)
                return string.Empty;
            var invalidNames = new List<string>();
            foreach (string key in outputKeys)
            {
                if (!pageObject.mDataStorageDict.TryGetValue(key, out CTANDouble? value) || value == null
                    || !double.IsFinite(value.Value))
                {
                    invalidNames.Add(key);
                }
            }
            if (invalidNames.Count == 0)
                return string.Empty;
            return prefix + "（" + string.Join("、", invalidNames) + "），不可用于验算；其余输出仅供诊断。";
        }
        //private void MainContentGridRefresh()
        //{

        //}
        private void MainContentGridRefresh(object sender, RoutedEventArgs e)
        {
            if (e is not SelectionChangedEventArgs
                && IsShellShaftPartsProxyTreeItem(e.OriginalSource as DependencyObject))
            {
                e.Handled = true;
                return;
            }
            // 仅处理 mContentTab 自身的页签切换与原始 TreeViewItem.Selected；
            // 内部 ComboBox / 内层 TabControl 等冒泡上来的 SelectionChanged 不属于页面切换。
            if (e is SelectionChangedEventArgs && !ReferenceEquals(e.OriginalSource, mContentTab))
                return;
            if (mInShellSelection)
            {
                e.Handled = true;
                return;
            }
            TreeViewItem? TempTreeViewItem =
                (e.OriginalSource as TreeViewItem)
                ?? (mTreeView.SelectedItem as TreeViewItem)
                ?? mSelectedTreeItem;
            RefreshProperties();
            if (TempTreeViewItem != null)
            {
                CTANBasicContentPageObj? pageObj = TempTreeViewItem.DataContext as CTANBasicContentPageObj;
                if (pageObj == null)
                {
                    UpdateShellSelection(null, TempTreeViewItem);
                    e.Handled = true;
                    return;
                }
                mSelectedTreeItem = TempTreeViewItem;
                mSelectedPageObject = pageObj;
                RefreshShellContentForSelection(pageObj, TempTreeViewItem);
            }
            e.Handled = true;
        }

        private void RefreshShellContentForSelection(CTANBasicContentPageObj? pageObj, TreeViewItem? treeItem)
        {
            if (pageObj == null || !IsShaftDesignModuleObject(pageObj))
                ReleaseShaftDesignInput(mInputPage);
            if (pageObj == null)
            {
                ClearStaleCalculationSuccessNotice();
                if (mSelectedPageObject != null)
                    CancelShaftWorkspaceDrawingDelayForPage(mSelectedPageObject);
                PrepareShaft3DTabForPage(null);
                DetachFigureSourceWatchers();
                bool previousNullGuard = mInShellSelection;
                mInShellSelection = true;
                try
                {
                    mExampleTab.Visibility = Visibility.Collapsed;
                    if (ReferenceEquals(mContentTab.SelectedItem, mExampleTab))
                        mContentTab.SelectedItem = mInputTab;
                }
                finally
                {
                    mInShellSelection = previousNullGuard;
                }
                mExamplePage.mPage.Content = null;
                mFigureViewer.Clear();
                UpdateShellSelection(null, treeItem);
                return;
            }
            CTANBasicContentPageObj? previousPageObject = mSelectedPageObject;
            mCurrentOutputHasStyledDataGrid = false;
            mSelectedPageObject = pageObj;
            mSelectedTreeItem = treeItem;
            if (!ReferenceEquals(previousPageObject, pageObj))
                ClearStaleCalculationSuccessNotice();
            QueryMainBearingDesignState(refreshDisplay: false);
            pageObj.UpdatePageControlContent();
            SyncManualNavigationFromSelection(pageObj);
            if (!ReferenceEquals(previousPageObject, pageObj))
                CancelShaftWorkspaceDrawingDelayForPage(previousPageObject);
            RefreshFigureHostForPage(pageObj);
            PrepareShaft3DTabForPage(pageObj);
            CTANScrollPage? Tmppage;
            var selectedTab = mContentTab.SelectedItem as TabItem;
            if (selectedTab == null)
            {
                UpdateShellSelection(pageObj, treeItem);
                return;
            }
            if (selectedTab.Name == "mInputTab")
            {
                Tmppage = ReturnCurrentContentScrollPage();
                if (TryShowShaftDesignInput(pageObj, Tmppage))
                {
                    // 曲轴二维工作区已在原 mInputPage 内挂接。
                }
                else if (pageObj is CTANInvGear invGear)
                {
                    if (Tmppage != null)
                        Tmppage.mPage.Content = invGear.mInputPageGrid;
                }
                else
                {
                    if (Tmppage != null)
                    {
                        if (pageObj is CTANBearing side && mRVElementSet.mMainBearing.mBearingList.Contains(side))
                            side.PresentMainBearingEditor(Tmppage);
                        Tmppage.mPage.Content = pageObj.mInputPageGrid;
                    }
                }
            }
            else if (selectedTab.Name == "mOutputTab")
            {
                Tmppage = ReturnCurrentContentScrollPage();
                if (Tmppage != null)
                {
                    ReleaseOutputHost(Tmppage);
                    FrameworkElement? outputRoot = null;
                    ShellOutputHostResolution? outputHost = null;
                    if (IsShaftModuleActive() && mRVElementSet?.mCrankShaftSystem?.mCrankShaft is CTANCrankShaft analysisCrank)
                    {
                        outputHost = new ShellOutputHostResolution(analysisCrank, "曲轴系应力", "当前曲轴及轴上部件的弯曲与剪切应力");
                        DetachElementFromParent(analysisCrank.mOutputPageGrid);
                        outputRoot = analysisCrank.mOutputPageGrid;
                    }
                    else if (ShellCalculationRoutes.TryResolveOutputHost(mRVElementSet, pageObj, out outputHost)
                        && outputHost != null)
                    {
                        outputRoot = BuildSharedOutputHost(outputHost, pageObj);
                    }
                    else if (TryResolveShaftNeedleOutputHost(pageObj, out outputHost)
                        && outputHost != null)
                    {
                        outputRoot = BuildSharedOutputHost(outputHost, pageObj);
                    }
                    else
                    {
                        DetachElementFromParent(pageObj.mOutputPageGrid);
                        outputRoot = pageObj.mOutputPageGrid;
                    }
                    if (outputRoot != null)
                    {
                        mCurrentOutputHasStyledDataGrid = ShellResultAppearance.ApplyToTree(outputRoot);
                        pageObj.mOutputPageGrid.Background = Brushes.Transparent;
                        if (outputHost?.TargetPageObject?.mOutputPageGrid != null)
                            outputHost.TargetPageObject.mOutputPageGrid.Background = Brushes.Transparent;
                        if (pageObj is CTANCrankShaftSystem crankOutputSystem
                            && crankOutputSystem.mOutputPageGrid != null)
                        {
                            crankOutputSystem.mOutputPageGrid.Background = Brushes.Transparent;
                        }
                        if (mRVElementSet.mCycloidGearPair?.mOutputPageGrid != null)
                            mRVElementSet.mCycloidGearPair.mOutputPageGrid.Background = Brushes.Transparent;

                        ShellCalculationRoute outputRoute = ResolveEngineeringAnalysisRoute(pageObj);
                        FrameworkElement workspace = outputRoot;
                        if (IsTrackedCalculationScope(outputRoute.Kind))
                        {
                            string contextText = GetCompactAnalysisStatus(outputRoute);
                            mOutputResultStatusText = ShellResultSummary.CreateStatusTextBlock(contextText);
                            mOutputResultStatusText.ToolTip = GetDetailedAnalysisContext(outputRoute);
                            workspace = ShellResultSummary.CreateOutputWorkspace(mOutputResultStatusText, outputRoot);
                        }
                        else
                        {
                            mOutputResultStatusText = null;
                        }
                        var boundedHost = BuildViewportBoundedOutputHost(workspace, Tmppage);
                        if (pageObj is CTANMainBearing)
                        {
                            boundedHost.SetBinding(FrameworkElement.HeightProperty, new Binding("ViewportHeight")
                            {
                                Source = Tmppage, Mode = BindingMode.OneWay,
                                Converter = new OutputViewportInsetConverter(OutputViewportInset)
                            });
                            boundedHost.MinHeight = 280;
                        }
                        Tmppage.mPage.Content = boundedHost;
                    }
                }
            }
            else if (selectedTab.Name == "mExampleTab")
            {
                Tmppage = ReturnCurrentContentScrollPage();
                if (Tmppage != null && !ReferenceEquals(Tmppage.mPage.Content, mFigureViewer))
                    Tmppage.mPage.Content = mFigureViewer;
            }
            else if (selectedTab.Name == "m3DTab")
            {
                Tmppage = ReturnCurrentContentScrollPage();
                if (Tmppage != null && pageObj is CTANCrankShaft TmpCrankShaft)
                {
                    ShowShaft3DWorkspace(TmpCrankShaft, Tmppage);
                }
                else
                {
                    if (Tmppage?.mPage != null && ReferenceEquals(Tmppage.mPage.Content, mShaft3DWorkspaceRoot))
                        Tmppage.mPage.Content = null;
                    ReleaseActiveShaft3DView(
                        releaseNative: true,
                        cancelWorkspaceDrawing: true,
                        clearHostContent: false);
                }
            }
            UpdatePropertyAreaLayout();
            UpdateShellSelection(pageObj, treeItem);
        }

        private CTANBasicContentPageObj? GetCurrentSelectedPageObject()
        {
            if (mSelectedPageObject != null)
                return mSelectedPageObject;
            if (mTreeView.SelectedItem is TreeViewItem selected
                && selected.DataContext is CTANBasicContentPageObj selectedPage)
            {
                return selectedPage;
            }
            if (mSelectedTreeItem?.DataContext is CTANBasicContentPageObj fallbackPage)
                return fallbackPage;
            return null;
        }

        // 仅在主窗口布局层收起无内容的左下属性/图示空白区，有内容时保持原页面可达。
        private void UpdatePropertyAreaLayout()
        {
            if (PropertyAreaRow != null)
                PropertyAreaRow.Height = new GridLength(0);
            if (PropertyAreaHeader != null)
                PropertyAreaHeader.Visibility = Visibility.Collapsed;
            if (PropertyAreaCard != null)
                PropertyAreaCard.Visibility = Visibility.Collapsed;
            if (MainWindowIndexGrid != null)
                MainWindowIndexGrid.Visibility = Visibility.Collapsed;
            if (mPropertyPage != null)
                mPropertyPage.Visibility = Visibility.Collapsed;
        }

        private void ConfigureFigureHostBindings()
        {
            if (mFigureHostBound)
                return;
            mFigureViewer.HorizontalAlignment = HorizontalAlignment.Center;
            mFigureViewer.VerticalAlignment = VerticalAlignment.Center;
            // 显式有限尺寸：绑定 outer CTANScrollPage 的 ViewportWidth/Height 并减去边距，
            // 避免仅依赖 ActualHeight 在无限 ScrollViewer 内扩张到原图 3048x2316。
            mFigureViewer.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ViewportWidth")
                {
                    Source = mExamplePage,
                    Mode = BindingMode.OneWay,
                    Converter = new FigureViewportInsetConverter(FigureViewportHorizontalInset)
                });
            mFigureViewer.SetBinding(
                FrameworkElement.HeightProperty,
                new Binding("ViewportHeight")
                {
                    Source = mExamplePage,
                    Mode = BindingMode.OneWay,
                    Converter = new FigureViewportInsetConverter(FigureViewportVerticalInset)
                });
            mFigureHostBound = true;
        }

        private void ConfigureFigureHostSurface()
        {
            mExamplePage.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            mExamplePage.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            ConfigureFigureHostBindings();
        }

        private void RefreshFigureHostForPage(CTANBasicContentPageObj pageObj)
        {
            if (pageObj == null)
                return;
            ShellFigureCatalogResult result = ShellFigureCatalog.Build(mRVElementSet, pageObj);
            AttachFigureSourceWatchers(result.WatchedImages);
            bool hasFigure = result.HasAnyFigure;
            if (!hasFigure)
            {
                bool returnToInput = ReferenceEquals(mContentTab.SelectedItem, mExampleTab);
                bool previousGuard = mInShellSelection;
                if (returnToInput)
                    mInShellSelection = true;
                try
                {
                    mExampleTab.Visibility = Visibility.Collapsed;
                    if (returnToInput)
                        mContentTab.SelectedItem = mInputTab;
                }
                finally
                {
                    if (returnToInput)
                        mInShellSelection = previousGuard;
                }
                mExamplePage.mPage.Content = null;
                mFigureViewer.Clear();
                return;
            }
            mExampleTab.Visibility = Visibility.Visible;
            ConfigureFigureHostSurface();
            if (!ReferenceEquals(mExamplePage.mPage.Content, mFigureViewer))
                mExamplePage.mPage.Content = mFigureViewer;
            string pageDisplayName = ShellNavigationCatalog.GetDisplayName(mRVElementSet, pageObj);
            mFigureViewer.SetContext(
                pageObj,
                result.Entries,
                result.HasUnsupportedOriginalContent,
                result.UnsupportedOriginalRoot,
                pageDisplayName);
        }

        private void AttachFigureSourceWatchers(IReadOnlyList<Image> watchedImages)
        {
            DetachFigureSourceWatchers();
            if (watchedImages == null || watchedImages.Count == 0)
                return;
            var seen = new HashSet<Image>();
            foreach (Image image in watchedImages)
            {
                if (image == null || !seen.Add(image))
                    continue;
                sFigureImageSourceDescriptor.AddValueChanged(image, FigureImageSource_ValueChanged);
                mWatchedFigureImages.Add(image);
            }
        }

        private void DetachFigureSourceWatchers()
        {
            if (mWatchedFigureImages.Count == 0)
                return;
            foreach (Image image in mWatchedFigureImages)
                sFigureImageSourceDescriptor.RemoveValueChanged(image, FigureImageSource_ValueChanged);
            mWatchedFigureImages.Clear();
        }

        private void FigureImageSource_ValueChanged(object? sender, EventArgs e)
        {
            if (mRefreshingFigureHost)
                return;
            CTANBasicContentPageObj? pageObj = mSelectedPageObject;
            if (pageObj == null)
                return;
            mRefreshingFigureHost = true;
            try
            {
                bool wasFigureTab = ReferenceEquals(mContentTab.SelectedItem, mExampleTab);
                RefreshFigureHostForPage(pageObj);
                if (wasFigureTab && !ReferenceEquals(mContentTab.SelectedItem, mExampleTab))
                {
                    ShowInputPageFor(pageObj);
                    UpdateShellContentHostAppearance(pageObj, mContentTab.SelectedItem as TabItem);
                }
            }
            finally
            {
                mRefreshingFigureHost = false;
            }
        }

        private void ShowInputPageFor(CTANBasicContentPageObj pageObj)
        {
            if (pageObj == null)
                return;
            RefreshProperties();
            if (TryShowShaftDesignInput(pageObj, mInputPage))
                return;
            ReleaseShaftDesignInput(mInputPage);
            if (pageObj is CTANBearing mainSide && mRVElementSet.mMainBearing.mBearingList.Contains(mainSide))
                mainSide.PresentMainBearingEditor(mInputPage);
            if (pageObj is CTANInvGear invGear)
                mInputPage.mPage.Content = invGear.mInputPageGrid;
            else
                mInputPage.mPage.Content = pageObj.mInputPageGrid;
        }

        private static bool HasPropertyDisplayContent(object? content)
        {
            if (content is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                {
                    if (child is FrameworkElement fe && fe.Visibility != Visibility.Visible)
                        continue;
                    if (child is Panel childPanel)
                    {
                        if (HasPropertyDisplayContent(childPanel))
                            return true;
                    }
                    else if (child is ContentControl childContentControl)
                    {
                        if (HasPropertyDisplayContent(childContentControl.Content))
                            return true;
                    }
                    else if (child is Decorator childDecorator)
                    {
                        if (HasPropertyDisplayContent(childDecorator.Child))
                            return true;
                    }
                    else
                    {
                        return true;
                    }
                }
                return false;
            }
            if (content is ContentControl contentControl)
                return HasPropertyDisplayContent(contentControl.Content);
            if (content is Decorator decorator)
                return HasPropertyDisplayContent(decorator.Child);
            return content != null;
        }

        private void UpdateShellSelection(CTANBasicContentPageObj? pageObj, TreeViewItem? item)
        {
            EnsureMainBearingDesignSubscription();
            string? objectName = pageObj != null
                ? ShellNavigationCatalog.GetDisplayName(mRVElementSet, pageObj)
                : item?.Header?.ToString();
            if (string.IsNullOrWhiteSpace(objectName))
                objectName = item?.Header?.ToString();
            if (string.IsNullOrWhiteSpace(objectName))
                objectName = pageObj?.GetDataKey();
            if (string.IsNullOrWhiteSpace(objectName))
                objectName = "未选择对象";

            if (ShellHeaderObjectText != null)
                ShellHeaderObjectText.Text = objectName;
            if (ShellBreadcrumbText != null)
                ShellBreadcrumbText.Text = BuildShellBreadcrumb(pageObj);
            if (ShellObjectTitleText != null)
                ShellObjectTitleText.Text = objectName;
            if (ShellStatusObjectText != null)
                ShellStatusObjectText.Text = "当前对象：" + objectName;

            ShellCalculationRoute calculationRoute = ShellCalculationRoutes.Resolve(mRVElementSet, pageObj);
            UpdateCalculateButton(calculationRoute);
            if (ShellObjectDescriptionText != null)
            {
                ShellObjectDescriptionText.Text = BuildPrioritizedObjectDescription(
                    pageObj,
                    BuildShellObjectDescription(pageObj, calculationRoute));
                ShellObjectDescriptionText.ToolTip = IsMainBearingPageObject(pageObj)
                    ? null
                    : string.IsNullOrWhiteSpace(calculationRoute.ScopeDescription)
                    ? null
                    : calculationRoute.ScopeDescription;
            }
            if (ShellScopeText != null)
            {
                string scopeDescription = IsMainBearingPageObject(pageObj)
                    ? string.Empty
                    : calculationRoute.ScopeDescription ?? string.Empty;
                ShellScopeText.Text = scopeDescription;
                ShellScopeText.ToolTip = string.IsNullOrWhiteSpace(scopeDescription) ? null : scopeDescription;
                ShellScopeText.Visibility = Visibility.Collapsed;
            }
            RefreshCalculationFreshnessDisplay(calculationRoute);
            RefreshShellProjectCard();
            UpdateShellCurrentObject(pageObj);
            SyncShellNavigationToSelection(pageObj, item);
            if (IsShaftAutomaticMode)
                ApplyShaftAutomaticAssistantContext(refreshParameterList: false);
            else
                UpdateShellAssistantSelection(pageObj);
            TryPlayPageContentTransition(pageObj);
            UpdateShellContentHostAppearance(pageObj, mContentTab.SelectedItem as TabItem);
            UpdateShaftDesignShellSelection(pageObj);
            UpdateMainBearingSelectionPresentation(pageObj);
            ApplyShaftModePresentation();
            ApplyMainBearingChrome(pageObj);
            RefreshEngineeringContext();
        }

        private void ApplyShellContentHostSurfaces()
        {
            foreach (CTANScrollPage? page in new[] { mInputPage, mOutputPage, mExamplePage, m3DPage, mPropertyPage })
            {
                if (page == null)
                    continue;
                page.Background = Brushes.Transparent;
                page.BorderBrush = Brushes.Transparent;
                page.BorderThickness = new Thickness(0);
                ApplyShellWorkspaceScrollBarStyle(page);
                if (page.mFrameForPage != null)
                {
                    page.mFrameForPage.Background = Brushes.Transparent;
                    page.mFrameForPage.BorderBrush = Brushes.Transparent;
                    page.mFrameForPage.BorderThickness = new Thickness(0);
                }
                if (page.mPage != null)
                    page.mPage.Background = Brushes.Transparent;
            }
        }

        private void ApplyShellWorkspaceScrollBarStyle(CTANScrollPage page)
        {
            if (Application.Current?.TryFindResource("ShellWorkspaceScrollBarStyle") is not Style scrollBarStyle)
                return;
            if (page.Resources.Contains(typeof(ScrollBar)))
                return;
            // 仅在工作区既有 CTANScrollPage 的本地资源内建立隐式 ScrollBar 样式：
            // 覆盖页面自身滚动条及其内部嵌套 DataGrid 滚动条，不污染其它窗口/VTK/图表宿主。
            page.Resources[typeof(ScrollBar)] = new Style(typeof(ScrollBar), scrollBarStyle);
        }

        private bool IsThemedCardPage(CTANBasicContentPageObj? pageObj)
        {
            if (pageObj == null)
                return false;
            if (ReferenceEquals(pageObj, mRVElementSet) || ReferenceEquals(pageObj, mRVElementSet.mMainBearing))
                return true;
            CTANInvGearPair? gearPair = mRVElementSet.mInvGearPair;
            if (gearPair != null)
            {
                if (ReferenceEquals(pageObj, gearPair))
                    return true;
                if (gearPair.mTorque != null && ReferenceEquals(pageObj, gearPair.mTorque))
                    return true;
                if (gearPair.mGears != null && gearPair.mGears.Any(gear => ReferenceEquals(pageObj, gear)))
                    return true;
            }
            CTANCycloidGearPair? cycloidPair = mRVElementSet.mCycloidGearPair;
            if (cycloidPair != null)
            {
                if (ReferenceEquals(pageObj, cycloidPair) || ReferenceEquals(pageObj, cycloidPair.mGear))
                    return true;
                if (cycloidPair.mCycloidPinionList != null
                    && cycloidPair.mCycloidPinionList.Any(pinion => ReferenceEquals(pageObj, pinion)))
                    return true;
            }
            return false;
        }

        private bool IsThemedOutputPage(CTANBasicContentPageObj? pageObj)
        {
            if (pageObj == null)
                return false;
            // 保留 VTK / 图片 / 绘图纸张白底，不把图形输出宿主改成深色。
            if (pageObj is CTANMainBearing || pageObj is CTANBearing || pageObj is CTANCrankShaft)
                return false;
            return IsThemedCardPage(pageObj) || mCurrentOutputHasStyledDataGrid;
        }

        private void UpdateShellContentHostAppearance(CTANBasicContentPageObj? pageObj, TabItem? selectedTab)
        {
            if (mContentTab == null)
                return;
            mContentTab.ApplyTemplate();
            Border? host = mContentTab.Template?.FindName("ContentIslandHost", mContentTab) as Border;
            if (host == null)
                return;
            bool themed = false;
            if (selectedTab != null)
            {
                if (string.Equals(selectedTab.Name, "mInputTab", StringComparison.Ordinal))
                    themed = IsThemedCardPage(pageObj);
                else if (string.Equals(selectedTab.Name, "mOutputTab", StringComparison.Ordinal))
                    themed = IsThemedOutputPage(pageObj);
            }
            if (themed)
            {
                host.SetResourceReference(Border.BackgroundProperty, "ShellWorkspaceBrush");
                host.SetResourceReference(TextElement.ForegroundProperty, "ShellInkBrush");
            }
            else
            {
                host.SetResourceReference(Border.BackgroundProperty, "ShellDataIslandBrush");
                host.SetResourceReference(TextElement.ForegroundProperty, "ShellDataIslandInkBrush");
            }
        }

        private void TryPlayPageContentTransition(CTANBasicContentPageObj? pageObj)
        {
            if (mContentTab == null)
                return;
            TabItem? selectedTab = mContentTab.SelectedItem as TabItem;
            string tabKey = selectedTab?.Name ?? selectedTab?.Header?.ToString() ?? string.Empty;
            string key = "page|" + GetObjectMotionToken(pageObj) + "|" + tabKey;
            if (string.Equals(key, mLastPageMotionKey, StringComparison.Ordinal))
                return;
            mLastPageMotionKey = key;
            UIElement? target = ReferenceEquals(selectedTab, mInputTab) ? mInputPage : mContentTab.SelectedContent as UIElement
                ?? selectedTab?.Content as UIElement
                ?? mContentTab;
            PlayContentReveal(target);
        }

        private void InnerCategoryTab_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.OriginalSource is not TabControl source || ReferenceEquals(source, mContentTab))
                return;
            if (mContentTab == null || !ReferenceEquals(mContentTab.SelectedItem, mInputTab))
                return;
            if (source.SelectedIndex < 0)
                return;
            string itemName = (source.SelectedItem as TabItem)?.Name
                ?? (source.SelectedItem as TabItem)?.Header?.ToString()
                ?? source.SelectedIndex.ToString();
            string key = "cat|" + GetObjectMotionToken(mSelectedPageObject) + "|" + source.SelectedIndex + "|" + itemName;
            if (string.Equals(key, mLastCategoryMotionKey, StringComparison.Ordinal))
                return;
            mLastCategoryMotionKey = key;
            UIElement? target = source.SelectedContent as UIElement ?? mInputPage;
            PlayContentReveal(target);
        }

        private void PlayContentReveal(UIElement? target)
        {
            if (target == null)
                return;
            if (!ReferenceEquals(mActiveContentMotionTarget, target))
            {
                if (mActiveContentMotionTarget != null)
                    ShellMotion.CancelElementMotion(mActiveContentMotionTarget, resetToVisible: true);
                mActiveContentMotionTarget = target;
            }
            if (ShellMotion.IsEnabled)
            {
                ShellMotion.FadeSlideIn(target, 0, 0, 6, ShellMotion.PageTransitionMs);
            }
            else
            {
                ShellMotion.CancelElementMotion(target, resetToVisible: true);
                mActiveContentMotionTarget = null;
            }
        }

        private static string GetObjectMotionToken(CTANBasicContentPageObj? pageObj)
        {
            return pageObj == null
                ? "none"
                : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(pageObj).ToString();
        }

        private string BuildShellObjectDescription(CTANBasicContentPageObj? pageObj, ShellCalculationRoute route)
        {
            if (pageObj == null)
                return "从左侧设计导航选择对象，查看参数、结果与 2D 图例。";

            if (route.Kind == ShellCalculationRouteKind.GearPair)
            {
                CTANInvGearPair? gearPair = mRVElementSet.mInvGearPair;
                if (gearPair != null)
                {
                    if (ReferenceEquals(pageObj, gearPair))
                        return "太阳轮 / 行星轮";
                    if (gearPair.mTorque != null && ReferenceEquals(pageObj, gearPair.mTorque))
                        return "太阳轮载荷 · 计算范围：渐开线齿轮副";
                    return "计算范围：渐开线齿轮副（太阳轮与行星轮）";
                }
                return "计算范围：渐开线齿轮副";
            }

            if (route.Kind == ShellCalculationRouteKind.CycloidPair)
            {
                CTANCycloidGearPair? cycloidPair = mRVElementSet.mCycloidGearPair;
                if (cycloidPair != null && ReferenceEquals(pageObj, cycloidPair))
                    return "针轮 / 摆线轮 A / 摆线轮 B";
                return "计算范围：摆线针轮副（针轮与 A/B）";
            }

            if (route.Kind == ShellCalculationRouteKind.Whole)
                return "输出工况与两级传动参数";

            if (route.Kind == ShellCalculationRouteKind.DedicatedEntry)
                return "按工况推荐一对主轴承，或分别手动选型";

            if (pageObj is CTANBearing)
                return IsMainBearingPageObject(pageObj)
                    ? "单侧寿命使用下方的转速与载荷，请先核对工况"
                    : "轴承结构参数与选型信息";

            if (route.Kind == ShellCalculationRouteKind.DirectObject)
                return "当前对象工程参数与计算结果";

            return "当前对象工程参数";
        }

        #region 浅层导航（五模块 + 模块内真实对象切换）

        private static void ExpandAllTreeItems(TreeViewItem item)
        {
            if (item == null)
                return;
            item.IsExpanded = true;
            foreach (object child in item.Items)
            {
                if (child is TreeViewItem childItem)
                    ExpandAllTreeItems(childItem);
            }
        }

        private void ExpandTreePath(TreeViewItem target)
        {
            if (target == null)
                return;
            ExpandAllTreeItems(mRVElementSet.mTreeViewItem);
            ShellNavigationCatalog.ExpandTreePath(mRVElementSet.mTreeViewItem, target);
        }

        private void AttachShellModuleContextMenus()
        {
            ContextMenu? shaftMenu = mRVElementSet.mCrankShaftSystem.mTreeViewItem.ContextMenu;
            ContextMenu? mainMenu = mRVElementSet.mMainBearing.mTreeViewItem.ContextMenu;
            ShellModuleShaft.ContextMenu = shaftMenu;
            ShellModuleMain.ContextMenu = mainMenu;
            HookShellContextMenu(shaftMenu);
            HookShellContextMenu(mainMenu);
        }

        private void HookShellContextMenu(ContextMenu? menu)
        {
            if (menu == null || mHookedShellContextMenus.TryGetValue(menu, out _))
                return;
            mHookedShellContextMenus.Add(menu, new object());
            menu.Closed += (_, _) =>
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(RefreshCurrentShellModuleObjects));
        }

        private ContextMenu? GetModuleContextMenu(string? moduleId)
        {
            return moduleId switch
            {
                ShellNavigationCatalog.ShaftModuleId => mRVElementSet.mCrankShaftSystem.mTreeViewItem.ContextMenu,
                ShellNavigationCatalog.MainModuleId => mRVElementSet.mMainBearing.mTreeViewItem.ContextMenu,
                _ => null
            };
        }

        private void RefreshCurrentShellModuleObjects()
        {
            if (!mShellNavigationInitialized || mCurrentShellModule == null)
                return;
            RefreshManualWorkspaceAfterModelChange();
            string moduleId = mCurrentShellModule.Id;
            mShellModules = ShellNavigationCatalog.BuildModules(mRVElementSet);
            mCurrentShellModule = mShellModules.FirstOrDefault(m => m.Id == moduleId);
            if (mCurrentShellModule == null)
                return;
            ShellNavigationObject? currentObject = mCurrentShellModule.FindObject(mSelectedPageObject);
            if (currentObject == null)
            {
                // 当前对象已不在真实对象树中（例如删除已选动态轴承）：显式改选仍存在的默认对象并刷新中心页。
                ShellNavigationObject? fallback = GetDefaultShellModuleObject(mCurrentShellModule);
                if (fallback == null)
                {
                    RebuildObjectSwitcher(mCurrentShellModule, null);
                    return;
                }
                RebuildObjectSwitcher(mCurrentShellModule, fallback.PageObject);
                SelectPageObject(fallback.PageObject, fallback.TreeItem, ensureInputTab: false);
                return;
            }
            mSelectedTreeItem = currentObject.TreeItem;
            RebuildObjectSwitcher(mCurrentShellModule, currentObject.PageObject);
            UpdateShellSelection(currentObject.PageObject, currentObject.TreeItem);
        }

        private void ShellBearingListChanged(object sender, RoutedEventArgs e)
        {
            // 统一延迟刷新：增删改名与主轴承推荐子项均经 helper 父 TreeViewItem 冒泡到此；
            // 不直接访问跨窗口 Application.Current.MainWindow，工程切换后仍由当前窗口重新解析对象树。
            if (IsMainBearingModuleActive() || IsMainBearingPageObject(GetCurrentSelectedPageObject()))
                QueryMainBearingDesignState(refreshDisplay: true);
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(RefreshCurrentShellModuleObjects));
        }

        private void InitializeShellNavigation()
        {
            mShellNavigationInitialized = true;
            RefreshShellProjectCard();
            mSyncingNavigation = true;
            try
            {
                ShellModuleConditions.IsChecked = true;
            }
            finally
            {
                mSyncingNavigation = false;
            }
            RebuildShellNavigation(ShellNavigationCatalog.ConditionsModuleId, mRVElementSet);
            UpdateShellCurrentObject(null);
        }

        private void RefreshShellProjectCard()
        {
            string rootName = GetShellProjectRootName();
            if (ShellProjectRootNameText != null)
                ShellProjectRootNameText.Text = rootName;
            if (ShellBreadcrumbText != null)
            {
                CTANBasicContentPageObj? pageObject = mSelectedPageObject ?? GetCurrentSelectedPageObject();
                ShellBreadcrumbText.Text = BuildShellBreadcrumb(pageObject);
            }
        }

        private string GetShellProjectRootName()
        {
            string? managedProjectName = GetManagedProjectDisplayName();
            if (!string.IsNullOrWhiteSpace(managedProjectName))
                return managedProjectName;
            string rootName = mRVElementSet.GetDataKey();
            if (string.IsNullOrWhiteSpace(rootName))
                rootName = mRVElementSet.mTreeViewItem.Header?.ToString() ?? "未命名根对象";
            return rootName;
        }

        private string BuildShellBreadcrumb(CTANBasicContentPageObj? pageObj)
        {
            string rootName = GetShellProjectRootName();
            string? moduleId = pageObj != null
                ? ShellNavigationCatalog.FindModuleId(mRVElementSet, pageObj)
                : mCurrentShellModule?.Id;
            string moduleTitle = GetShellModuleTitle(moduleId);
            return string.IsNullOrWhiteSpace(moduleTitle)
                ? rootName
                : rootName + " / " + moduleTitle;
        }

        private void UpdateShellCurrentObject(CTANBasicContentPageObj? pageObj)
        {
            if (ShellCurrentObjectText == null)
                return;
            string displayName = pageObj != null
                ? ShellNavigationCatalog.GetDisplayName(mRVElementSet, pageObj)
                : "未选择对象";
            ShellCurrentObjectText.Text = displayName;
            string? moduleId = pageObj != null
                ? ShellNavigationCatalog.FindModuleId(mRVElementSet, pageObj)
                : null;
            string iconKey = ShellNavigationCatalog.GetObjectIconResourceKey(pageObj, displayName, moduleId);
            if (ShellCurrentObjectIcon != null && TryFindResource(iconKey) is Geometry geometry)
                ShellCurrentObjectIcon.Data = geometry;
        }

        private void SetModuleChecked(string moduleId)
        {
            mSyncingNavigation = true;
            try
            {
                foreach (RadioButton radio in mShellModuleButtons)
                {
                    if (radio.Tag is string id)
                        radio.IsChecked = string.Equals(id, moduleId, StringComparison.Ordinal);
                }
            }
            finally
            {
                mSyncingNavigation = false;
            }
        }

        private ShellNavigationModule? RebuildShellNavigation(string moduleId, CTANBasicContentPageObj? preferredObject)
        {
            mShellModules = ShellNavigationCatalog.BuildModules(mRVElementSet);
            mCurrentShellModule = mShellModules.FirstOrDefault(m => string.Equals(m.Id, moduleId, StringComparison.Ordinal));
            SetModuleChecked(moduleId);
            if (mCurrentShellModule != null)
            {
                CTANBasicContentPageObj? selected = preferredObject;
                if (selected == null || mCurrentShellModule.FindObject(selected) == null)
                {
                    selected = mSelectedPageObject != null && mCurrentShellModule.FindObject(mSelectedPageObject) != null
                        ? mSelectedPageObject
                        : null;
                }
                RebuildObjectSwitcher(mCurrentShellModule, selected);
            }
            return mCurrentShellModule;
        }

        private void RebuildObjectSwitcher(ShellNavigationModule? module, CTANBasicContentPageObj? selectedObject = null)
        {
            if (ShellObjectSwitcherPanel == null)
                return;
            QueueNavigationExpansionRefresh();
            PositionShellObjectSwitcher(module);
            ShellObjectSwitcherPanel.Children.Clear();
            if (module != null
                && string.Equals(module.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                if (ShellObjectSwitcherHost != null)
                    ShellObjectSwitcherHost.Visibility = Visibility.Collapsed;
                CTANBasicContentPageObj? shaftSelected = selectedObject;
                if (shaftSelected == null || module.FindObject(shaftSelected) == null)
                    shaftSelected = GetDefaultShellModuleObject(module)?.PageObject;
                RebuildShaftPartsTree(module, shaftSelected);
                return;
            }
            HideShaftDesignPartsTreeAndChrome();
            if (module != null
                && string.Equals(module.Id, ShellNavigationCatalog.MainModuleId, StringComparison.Ordinal))
            {
                RebuildMainBearingObjectSwitcher(module, selectedObject);
                return;
            }
            if (ShellObjectSwitcherHost != null)
            {
                ShellObjectSwitcherHost.Visibility = module == null || module.Objects.Count <= 1
                    ? Visibility.Collapsed : Visibility.Visible;
            }
            if (module == null)
                return;
            CTANBasicContentPageObj? selected = selectedObject;
            if (selected == null || module.FindObject(selected) == null)
                selected = GetDefaultShellModuleObject(module)?.PageObject;
            ContextMenu? contextMenu = GetModuleContextMenu(module.Id);
            mSyncingNavigation = true;
            try
            {
                foreach (ShellNavigationObject navigationObject in module.Objects)
                {
                    var chipContent = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    string iconKey = GetObjectChipIconResourceKey(navigationObject);
                    if (TryFindResource(iconKey) is Geometry iconGeometry)
                    {
                        var icon = new System.Windows.Shapes.Path
                        {
                            Data = iconGeometry,
                            Width = 16,
                            Height = 16,
                            Stretch = Stretch.Uniform,
                            StrokeThickness = 1.75,
                            StrokeStartLineCap = PenLineCap.Round,
                            StrokeEndLineCap = PenLineCap.Round,
                            StrokeLineJoin = PenLineJoin.Round,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 6, 0)
                        };
                        icon.SetBinding(
                            Shape.StrokeProperty,
                            new Binding("Foreground")
                            {
                                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
                            });
                        chipContent.Children.Add(icon);
                    }
                    chipContent.Children.Add(new TextBlock
                    {
                        Text = navigationObject.DisplayName,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 420,
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    var chip = new RadioButton
                    {
                        Style = TryFindResource("ShellObjectChipRadioStyle") as Style,
                        GroupName = "ShellObjectChipGroup",
                        Tag = navigationObject,
                        IsChecked = ReferenceEquals(navigationObject.PageObject, selected),
                        Content = chipContent,
                        ContextMenu = contextMenu,
                        Margin = new Thickness(navigationObject.PageObject is CTANSlewingBearing ? 12 : 0, 1, 0, 1)
                    };
                    chip.Checked += ShellObjectChip_Checked;
                    chip.PreviewMouseRightButtonDown += ShellObjectChip_PreviewMouseRightButtonDown;
                    ShellObjectSwitcherPanel.Children.Add(chip);
                }
            }
            finally
            {
                mSyncingNavigation = false;
            }
        }

        // Reuse the existing exact-object commands as children of the active assembly.
        // No parallel selection state or model tree is introduced.
        private void PositionShellObjectSwitcher(ShellNavigationModule? module)
        {
            if (ShellObjectSwitcherHost == null || ShellModuleNavigationPanel == null) return;
            var target = ShellModuleNavigationPanel.Children.OfType<RadioButton>()
                .FirstOrDefault(radio => string.Equals(radio.Tag as string, module?.Id, StringComparison.Ordinal));
            if (target == null) return;
            if (ShellObjectSwitcherHost.Parent is Panel previous)
                previous.Children.Remove(ShellObjectSwitcherHost);
            ShellModuleNavigationPanel.Children.Insert(
                ShellModuleNavigationPanel.Children.IndexOf(target) + 1, ShellObjectSwitcherHost);
        }

        private static string GetObjectChipIconResourceKey(ShellNavigationObject navigationObject)
        {
            return ShellNavigationCatalog.GetObjectIconResourceKey(
                navigationObject.PageObject,
                navigationObject.DisplayName,
                navigationObject.ModuleId);
        }

        private void ShellObjectChip_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is RadioButton chip)
                || !(chip.Tag is ShellNavigationObject navigationObject))
                return;
            if (ReferenceEquals(mSelectedPageObject, navigationObject.PageObject)
                && ReferenceEquals(mSelectedTreeItem, navigationObject.TreeItem)
                && navigationObject.TreeItem.IsSelected)
                return;
            // 原轴承右键菜单依赖真实树节点的 IsSelected；右击前先切到对应对象，避免操作上一个对象。
            SelectPageObject(navigationObject.PageObject, navigationObject.TreeItem, ensureInputTab: false);
        }

        private void UpdateObjectChipCheckedState(CTANBasicContentPageObj? selectedObject)
        {
            if (ShellObjectSwitcherPanel == null)
                return;
            mSyncingNavigation = true;
            try
            {
                foreach (UIElement child in ShellObjectSwitcherPanel.Children)
                {
                    if (child is RadioButton chip
                        && chip.Tag is ShellNavigationObject navigationObject
                        && ReferenceEquals(navigationObject.PageObject, selectedObject))
                    {
                        chip.IsChecked = true;
                        break;
                    }
                }
                UpdateMainBearingActionChipCheckedState(selectedObject);
            }
            finally
            {
                mSyncingNavigation = false;
            }
            SyncShaftPartsTreeSelection(selectedObject);
        }

        private void SyncShellNavigationToSelection(CTANBasicContentPageObj? pageObj, TreeViewItem? treeItem)
        {
            if (!mShellNavigationInitialized)
                return;
            if (pageObj == null)
            {
                UpdateObjectChipCheckedState(null);
                return;
            }
            string? moduleId = ShellNavigationCatalog.FindModuleId(mRVElementSet, pageObj);
            if (moduleId == null)
                return;
            if (mCurrentShellModule == null
                || !string.Equals(mCurrentShellModule.Id, moduleId, StringComparison.Ordinal)
                || mCurrentShellModule.FindObject(pageObj) == null)
            {
                mShellModules = ShellNavigationCatalog.BuildModules(mRVElementSet);
                mCurrentShellModule = mShellModules.FirstOrDefault(m => string.Equals(m.Id, moduleId, StringComparison.Ordinal));
                if (mCurrentShellModule == null)
                    return;
                SetModuleChecked(moduleId);
                RebuildObjectSwitcher(mCurrentShellModule, pageObj);
            }
            else
            {
                SetModuleChecked(moduleId);
                UpdateObjectChipCheckedState(pageObj);
            }
        }

        private void SelectPageObject(CTANBasicContentPageObj pageObject, TreeViewItem treeItem, bool ensureInputTab)
        {
            if (pageObject == null || treeItem == null)
                return;
            if (!mSuppressManualSelectionSync
                && IsManualDesignWorkspaceActive
                && ShaftAssemblyLinks.IsFixedMainModelPage(pageObject, mRVElementSet))
            {
                GoManualStep(2, 0, pageObject);
                return;
            }
            mSelectedPageObject = pageObject;
            mSelectedTreeItem = treeItem;
            mInShellSelection = true;
            try
            {
                ExpandTreePath(treeItem);
                if (!treeItem.IsSelected)
                    treeItem.IsSelected = true;
                if (ensureInputTab && !ReferenceEquals(mContentTab.SelectedItem, mInputTab))
                    mContentTab.SelectedItem = mInputTab;
            }
            finally
            {
                mInShellSelection = false;
            }
            RefreshShellContentForSelection(pageObject, treeItem);
        }

        private ShellNavigationModule? OpenShellModule(
            string moduleId,
            CTANBasicContentPageObj? preferredObject = null,
            bool ensureInputTab = false,
            bool forceAutomaticShaftDesign = false,
            bool routeToAssembly = true)
        {
            // The model tree distinguishes definition nodes from assembly references.
            // An explicit definition click must stay in its requested transmission pair.
            if (routeToAssembly && preferredObject != null
                && IsManualDesignWorkspaceActive
                && ShaftAssemblyLinks.IsFixedMainModelPage(preferredObject, mRVElementSet))
            {
                GoManualStep(2, 0, preferredObject);
                return mCurrentShellModule;
            }
            bool shaftModule = string.Equals(moduleId, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal);
            bool automaticShaftDesign = false;
            if (shaftModule)
            {
                if (forceAutomaticShaftDesign)
                {
                    automaticShaftDesign = true;
                }
                else if (preferredObject != null)
                {
                    automaticShaftDesign = false;
                }
                else if (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic
                    && mShaftAutomaticPageShown
                    && ReferenceEquals(mShaftAutomaticRoot, mRVElementSet))
                {
                    automaticShaftDesign = true;
                }
                else
                {
                    automaticShaftDesign = !HasExistingShaftOrSupports(mRVElementSet);
                }

                if (automaticShaftDesign)
                {
                    if (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic
                        && mShaftAutomaticPageShown
                        && !ReferenceEquals(mShaftAutomaticRoot, mRVElementSet))
                    {
                        ExitShaftAutomaticMode(restoreManualChrome: false);
                    }
                    mShaftWorkspaceMode = ShaftWorkspaceMode.Automatic;
                    ReleaseManualWorkspaceForAutomaticMode();
                }
                else
                {
                    if (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic || mShaftAutomaticPageShown)
                        ExitShaftAutomaticMode(restoreManualChrome: false);
                    mShaftWorkspaceMode = ShaftWorkspaceMode.Manual;
                }
            }
            else
            {
                if (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic || mShaftAutomaticPageShown)
                    ExitShaftAutomaticMode(restoreManualChrome: false);
                mShaftWorkspaceMode = ShaftWorkspaceMode.None;
                ResetManualNavigationState();
            }

            ShellNavigationModule? module = RebuildShellNavigation(moduleId, preferredObject);
            if (module == null)
                return null;
            ShellNavigationObject? target = null;
            if (preferredObject != null)
                target = module.FindObject(preferredObject);
            if (target == null && mSelectedPageObject != null)
                target = module.FindObject(mSelectedPageObject);
            target ??= GetDefaultShellModuleObject(module);
            if (target != null)
                SelectPageObject(target.PageObject, target.TreeItem, ensureInputTab);
            if (shaftModule)
            {
                if (automaticShaftDesign)
                {
                    EnterShaftAutomaticMode();
                }
                else
                {
                    mShaftWorkspaceMode = ShaftWorkspaceMode.Manual;
                    ApplyShaftModePresentation();
                }
            }
            else
            {
                ApplyShaftModePresentation();
            }
            ApplyMainBearingChrome(mSelectedPageObject);
            return module;
        }

        private void ShellModule_Checked(object sender, RoutedEventArgs e)
        {
            if (!mShellNavigationInitialized || mSyncingNavigation)
                return;
            if (sender is RadioButton radio && radio.Tag is string moduleId)
            {
                mCollapsedNavigationModules.Remove(moduleId);
                QueueNavigationExpansionRefresh();
                mModuleClickHandledByChecked = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => mModuleClickHandledByChecked = false));
                OpenShellModule(moduleId, preferredObject: null, ensureInputTab: true);
            }
        }

        private void ShellModule_Click(object sender, RoutedEventArgs e)
        {
            if (!mShellNavigationInitialized || mSyncingNavigation)
                return;
            if (sender is RadioButton radio && radio.Tag is string moduleId && radio.IsChecked == true)
            {
                if (mModuleClickHandledByChecked)
                {
                    mModuleClickHandledByChecked = false;
                    return;
                }
                if (ShellNavigationBranch.GetHasChildren(radio))
                {
                    SetNavigationExpanded(moduleId, !ShellNavigationBranch.GetIsExpanded(radio));
                    return;
                }
                OpenShellModule(moduleId, preferredObject: null, ensureInputTab: true);
            }
        }

        private void ShellProjectRootButton_Click(object sender, RoutedEventArgs e)
        {
            OpenShellModule(ShellNavigationCatalog.ConditionsModuleId, preferredObject: mRVElementSet, ensureInputTab: true);
        }

        private void ShellObjectChip_Checked(object sender, RoutedEventArgs e)
        {
            if (!mShellNavigationInitialized || mSyncingNavigation)
                return;
            if (sender is not RadioButton radio)
                return;
            if (radio.Tag is ShellNavigationObject navigationObject)
            {
                SelectPageObject(navigationObject.PageObject, navigationObject.TreeItem, ensureInputTab: false);
                return;
            }
            TryHandleMainBearingActionChip(radio);
        }

        private void UpdateShellSidebarWidth()
        {
            if (MainWindowContentLayOutGrid == null
                || MainWindowContentLayOutGrid.ColumnDefinitions.Count == 0)
                return;
            ColumnDefinition sidebarColumn = MainWindowContentLayOutGrid.ColumnDefinitions[0];
            double width = ActualWidth;
            double target = Math.Max(width > 1450 ? 248 : width > 1150 ? 225 : 205,
                205 + 110 * (UiAppearanceManager.Current.Scale - 1));
            if (sidebarColumn.Width.GridUnitType != GridUnitType.Pixel
                || Math.Abs(sidebarColumn.Width.Value - target) > 0.5)
            {
                sidebarColumn.Width = new GridLength(target);
            }
        }

        #endregion

        #region 右侧设计辅助面板（AI 对话 / 参数说明）

        private bool IsShellAssistantOpen =>
            ShellAssistantPanel != null && mShellAssistantOpen;

        private void AssistantAiButton_Click(object sender, RoutedEventArgs e)
        {
            ShowShellAssistantPage(ShellAssistantPage.Ai);
        }

        private void AssistantHelpButton_Click(object sender, RoutedEventArgs e)
        {
            ShowShellAssistantPage(ShellAssistantPage.ParameterHelp);
        }

        private void ShowShellAssistantPage(ShellAssistantPage page)
        {
            if (ShellAssistantPanel == null)
                return;
            if (!IsShellAssistantOpen)
            {
                mShellAssistantOpen = true;
                ShellAssistantPanel.Visibility = Visibility.Visible;
                ShellAssistantPanel.IsHitTestVisible = true;
                StartAssistantOpenMotion();
            }
            // SetPage 触发 PageChanged，统一刷新上下文/参数说明与标题入口选中状态；
            // 重复点击同一入口只保持/切到对应页，不因此关闭面板。
            ShellAssistantPanel.SetPage(page);
        }

        private void ShellAssistantPanel_CloseRequested()
        {
            CloseShellAssistant(restoreFocus: true);
        }

        private void CloseShellAssistant(bool restoreFocus)
        {
            if (ShellAssistantPanel == null)
                return;
            ShellAssistantPage page = ShellAssistantPanel.CurrentPage;
            bool wasOpen = IsShellAssistantOpen;
            if (!wasOpen)
                return;
            mShellAssistantOpen = false;
            UpdateShellAssistantTitleButtons(null);
            if (restoreFocus)
            {
                RadioButton target = page == ShellAssistantPage.ParameterHelp
                    ? AssistantHelpButton
                    : AssistantAiButton;
                if (target != null)
                {
                    target.Focus();
                    Keyboard.Focus(target);
                }
            }
            StartAssistantCloseMotion();
        }

        private void UpdateShellAssistantTitleButtons(ShellAssistantPage? page)
        {
            bool open = IsShellAssistantOpen && page != null;
            if (AssistantAiButton != null)
                AssistantAiButton.IsChecked = open && page == ShellAssistantPage.Ai;
            if (AssistantHelpButton != null)
                AssistantHelpButton.IsChecked = open && page == ShellAssistantPage.ParameterHelp;
        }

        private void ShellAssistantPanel_PageChanged(ShellAssistantPage page)
        {
            UpdateShellAssistantTitleButtons(page);
            RefreshShellAssistantForCurrentObject(page == ShellAssistantPage.ParameterHelp);
        }

        private void UpdateShellAssistantWidth()
        {
            UpdateShellAssistantWidth(animate: false);
        }

        private void UpdateShellAssistantWidth(bool animate)
        {
            if (MainWindowContentLayOutGrid == null
                || MainWindowContentLayOutGrid.ColumnDefinitions.Count < 3
                || ShellAssistantColumn == null)
                return;
            if (!IsShellAssistantOpen)
            {
                mAssistantMotionVersion++;
                ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
                ShellAssistantColumn.Width = new GridLength(0);
                if (ShellAssistantPanel != null && ShellAssistantPanel.Visibility == Visibility.Visible)
                    FinishAssistantHiddenImmediate();
                return;
            }

            double target = ComputeShellAssistantTargetWidth();
            if (animate && ShellMotion.IsEnabled)
            {
                int version = ++mAssistantMotionVersion;
                AnimateAssistantColumn(target, version, null);
                return;
            }

            // 窗口/字号/主题变化立即归一到新目标，避免旧列宽动画时钟回写。
            mAssistantMotionVersion++;
            ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            ShellAssistantColumn.Width = new GridLength(target);
        }

        private double ComputeShellAssistantTargetWidth()
        {
            double scale = UiAppearanceManager.ScaleOf(UiAppearanceManager.Current.FontScale);
            double desired = 340 + (scale - 1.0) * 150.0; // 标准 100% 约 340DIP；特大 140% 约 400DIP
            double sidebarWidth = MainWindowContentLayOutGrid != null
                && MainWindowContentLayOutGrid.ColumnDefinitions.Count > 0
                && MainWindowContentLayOutGrid.ColumnDefinitions[0].Width.IsAbsolute
                ? MainWindowContentLayOutGrid.ColumnDefinitions[0].Width.Value
                : 225;
            double windowWidth = ActualWidth > 0 ? ActualWidth : 1338;
            double available = Math.Max(320, windowWidth - sidebarWidth);
            double maxAssistant = Math.Max(280, available - 420); // 保证中央工作区仍可用
            double target = Math.Min(desired, maxAssistant);
            if (target < 280 && available > 300)
                target = Math.Min(desired, available - 40);
            return Math.Max(0, target);
        }

        private void StartAssistantOpenMotion()
        {
            if (ShellAssistantPanel == null)
                return;
            mAssistantMotionVersion++;
            int version = mAssistantMotionVersion;
            mAssistantCloseWidthDone = false;
            mAssistantCloseSlideDone = false;
            double target = ComputeShellAssistantTargetWidth();
            if (ShellMotion.IsEnabled)
            {
                ShellMotion.FadeSlideIn(ShellAssistantPanel, 0, 16, 0, ShellMotion.PanelRevealMs);
                AnimateAssistantColumn(target, version, null);
            }
            else
            {
                ShellMotion.CancelElementMotion(ShellAssistantPanel, resetToVisible: true);
                if (ShellAssistantColumn != null)
                {
                    ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
                    ShellAssistantColumn.Width = new GridLength(target);
                }
            }
        }

        private void StartAssistantCloseMotion()
        {
            if (ShellAssistantPanel == null)
                return;
            mAssistantMotionVersion++;
            int version = mAssistantMotionVersion;
            mAssistantCloseWidthDone = false;
            mAssistantCloseSlideDone = false;
            ShellAssistantPanel.IsHitTestVisible = false;
            if (!ShellMotion.IsEnabled)
            {
                FinishAssistantHiddenImmediate();
                return;
            }
            AnimateAssistantColumn(0, version, () =>
            {
                if (version != mAssistantMotionVersion)
                    return;
                mAssistantCloseWidthDone = true;
                TryFinishAssistantClose(version);
            });
            ShellMotion.FadeSlideOut(ShellAssistantPanel, 16, 0, ShellMotion.PanelRevealMs, () =>
            {
                if (version != mAssistantMotionVersion)
                    return;
                mAssistantCloseSlideDone = true;
                TryFinishAssistantClose(version);
            });
        }

        private void AnimateAssistantColumn(double target, int version, Action? completed)
        {
            if (ShellAssistantColumn == null)
            {
                completed?.Invoke();
                return;
            }
            double from = ShellAssistantColumn.ActualWidth;
            if (double.IsNaN(from) || double.IsInfinity(from) || from < 0)
                from = ShellAssistantColumn.Width.IsAbsolute ? ShellAssistantColumn.Width.Value : 0;
            ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            ShellAssistantColumn.Width = new GridLength(target);
            if (!ShellMotion.IsEnabled || Math.Abs(from - target) < 0.5)
            {
                completed?.Invoke();
                return;
            }
            GridLengthAnimation animation = ShellMotion.CreateGridLengthAnimation(from, target, ShellMotion.AssistantColumnMs);
            animation.Completed += (_, _) =>
            {
                if (version != mAssistantMotionVersion)
                    return;
                ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
                ShellAssistantColumn.Width = new GridLength(target);
                completed?.Invoke();
            };
            ShellAssistantColumn.BeginAnimation(
                ColumnDefinition.WidthProperty,
                animation,
                HandoffBehavior.SnapshotAndReplace);
        }

        private void TryFinishAssistantClose(int version)
        {
            if (version != mAssistantMotionVersion || mShellAssistantOpen)
                return;
            if (!mAssistantCloseWidthDone || !mAssistantCloseSlideDone)
                return;
            FinishAssistantHiddenImmediate();
        }

        private void FinishAssistantHiddenImmediate()
        {
            if (ShellAssistantColumn != null)
            {
                ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
                ShellAssistantColumn.Width = new GridLength(0);
            }
            if (ShellAssistantPanel != null)
            {
                ShellMotion.CancelElementMotion(ShellAssistantPanel, resetToVisible: true);
                ShellAssistantPanel.Visibility = Visibility.Collapsed;
                ShellAssistantPanel.IsHitTestVisible = true;
            }
        }

        private void UpdateShellAssistantSelection(CTANBasicContentPageObj? pageObj)
        {
            if (ShellAssistantPanel == null)
                return;
            if (IsShaftAutomaticMode)
            {
                ApplyShaftAutomaticAssistantContext(refreshParameterList: false);
                return;
            }
            string objectName = pageObj != null
                ? ShellNavigationCatalog.GetDisplayName(mRVElementSet, pageObj)
                : "未选择对象";
            string? moduleId = pageObj != null
                ? ShellNavigationCatalog.FindModuleId(mRVElementSet, pageObj)
                : null;
            string iconKey = ShellNavigationCatalog.GetObjectIconResourceKey(pageObj, objectName, moduleId);
            ShellAssistantPanel.UpdateContextIcon(iconKey);
            ShellAssistantPanel.UpdateContext(objectName, GetShellModuleTitle(moduleId));
            if (IsShellAssistantOpen && ShellAssistantPanel.CurrentPage == ShellAssistantPage.ParameterHelp)
                RefreshShellAssistantForCurrentObject(refreshParameterList: true);
        }

        private void RefreshShellAssistantForCurrentObject(bool refreshParameterList)
        {
            if (ShellAssistantPanel == null)
                return;
            if (IsShaftAutomaticMode)
            {
                ApplyShaftAutomaticAssistantContext(refreshParameterList);
                return;
            }
            CTANBasicContentPageObj? pageObj = mSelectedPageObject ?? GetCurrentSelectedPageObject();
            string objectName = pageObj != null
                ? ShellNavigationCatalog.GetDisplayName(mRVElementSet, pageObj)
                : "未选择对象";
            string? moduleId = pageObj != null
                ? ShellNavigationCatalog.FindModuleId(mRVElementSet, pageObj)
                : null;
            string moduleTitle = GetShellModuleTitle(moduleId);
            string iconKey = ShellNavigationCatalog.GetObjectIconResourceKey(pageObj, objectName, moduleId);
            ShellAssistantPanel.UpdateContextIcon(iconKey);
            ShellAssistantPanel.UpdateContext(objectName, moduleTitle);
            if (!refreshParameterList)
                return;
            IReadOnlyList<ShellParameterEntry> entries = pageObj != null
                ? ShellParameterDiscovery.Discover(pageObj, objectName)
                : Array.Empty<ShellParameterEntry>();
            ShellAssistantPanel.UpdateParameterHelp(pageObj, objectName, moduleTitle, entries);
        }

        private string GetShellModuleTitle(string? moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId))
                return string.Empty;
            ShellNavigationModule? module = mShellModules.FirstOrDefault(
                m => string.Equals(m.Id, moduleId, StringComparison.Ordinal));
            if (module != null)
                return module.Title;
            return moduleId switch
            {
                ShellNavigationCatalog.ConditionsModuleId => "整机与工况",
                ShellNavigationCatalog.GearModuleId => "渐开线齿轮副",
                ShellNavigationCatalog.CycloidModuleId => "摆线针轮副",
                ShellNavigationCatalog.ShaftModuleId => "曲轴系",
                ShellNavigationCatalog.MainModuleId => "主轴与支承",
                _ => string.Empty
            };
        }

        private ShellNavigationObject? FindShellNavigationObject(CTANBasicContentPageObj? pageObject)
        {
            if (pageObject == null)
                return null;
            foreach (ShellNavigationModule module in ShellNavigationCatalog.BuildModules(mRVElementSet))
            {
                ShellNavigationObject? found = module.FindObject(pageObject);
                if (found != null)
                    return found;
            }
            return null;
        }

        /// <summary>
        /// 统一参数帮助入口（M2 字段旁问号可调用）：打开右侧“参数说明”页并选中对应真实参数；
        /// 目标对象不在当前页时先切换到其真实对象，避免同名字段串到其它对象。
        /// </summary>
        public void OpenParameterHelp(ShellParameterEntry entry)
        {
            if (entry == null || entry.PageObject == null || ShellAssistantPanel == null)
                return;
            if (!ReferenceEquals(entry.PageObject, mSelectedPageObject))
            {
                ShellNavigationObject? navigationObject = FindShellNavigationObject(entry.PageObject);
                if (navigationObject == null)
                {
                    ShowShellStatusNotice("未找到参数所属对象：" + entry.Label);
                    return;
                }
                OpenShellModule(navigationObject.ModuleId, preferredObject: entry.PageObject, ensureInputTab: false);
            }
            ShowShellAssistantPage(ShellAssistantPage.ParameterHelp);
            if (!ShellAssistantPanel.SelectParameter(entry))
            {
                RefreshShellAssistantForCurrentObject(refreshParameterList: true);
                if (!ShellAssistantPanel.SelectParameter(entry))
                    ShowShellStatusNotice("未能选中参数：" + entry.Label + "（参数已不在当前页面）。");
            }
        }

        private void LocateShellParameterFromAssistant(ShellParameterEntry entry)
        {
            if (entry == null || entry.PageObject == null)
                return;
            ShellNavigationObject? navigationObject = FindShellNavigationObject(entry.PageObject);
            if (navigationObject == null)
            {
                ShowShellStatusNotice("未定位参数：" + entry.Label + "（目标对象已不在当前对象树中）。");
                MessageBox.Show(
                    this,
                    "未能定位参数「" + entry.Label + "」：目标对象已不在当前对象树中。",
                    "未定位",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            OpenShellModule(navigationObject.ModuleId, preferredObject: entry.PageObject, ensureInputTab: true);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (entry.PageObject is CTANMainBearing main) ShellMainBearingWorkspace.ShowConditions(main);
                bool located = ShellParameterLocator.TryLocate(entry.PageObject, entry, out string failureReason);
                if (located)
                {
                    ShowShellStatusNotice(
                        "已定位参数：" + entry.OwnerDisplayName + " / " + entry.Category + " / " + entry.Label);
                }
                else
                {
                    ShowShellStatusNotice("未定位参数：" + entry.Label + "（" + failureReason + "）");
                    MessageBox.Show(
                        this,
                        "未能在当前页面定位参数「" + entry.Label + "」：\n" + failureReason,
                        "未定位",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }));
        }

        #endregion

        #region 统一搜索（部件 / 当前对象参数 / 已有命令）

        private void CommandSearchButton_Click(object sender, RoutedEventArgs e)
        {
            OpenShellSearch();
        }

        private void OpenShellSearch()
        {
            if (mShellSearchOpen)
            {
                SearchQueryBox.Focus();
                SearchQueryBox.SelectAll();
                return;
            }
            if (IsAppearancePanelOpen)
                HideAppearancePanel();
            mShellSearchReturnFocus = Keyboard.FocusedElement as IInputElement ?? CommandSearchButton;

            // 每次打开搜索前由真实对象树重建显示集合。
            RefreshShellProjectCard();
            mShellModules = ShellNavigationCatalog.BuildModules(mRVElementSet);
            string? currentModuleId = mSelectedPageObject != null
                ? ShellNavigationCatalog.FindModuleId(mRVElementSet, mSelectedPageObject)
                : mCurrentShellModule?.Id;
            mCurrentShellModule = mShellModules.FirstOrDefault(m => string.Equals(m.Id, currentModuleId, StringComparison.Ordinal))
                ?? mShellModules.FirstOrDefault();
            if (mCurrentShellModule != null)
            {
                SetModuleChecked(mCurrentShellModule.Id);
                RebuildObjectSwitcher(mCurrentShellModule, mSelectedPageObject);
            }

            bool shaftAutomatic = IsShaftAutomaticMode;
            CTANBasicContentPageObj? currentObject = shaftAutomatic ? null : mSelectedPageObject;
            if (currentObject != null)
                currentObject.UpdatePageControlContent();
            string objectDisplay = currentObject != null
                ? ShellNavigationCatalog.GetDisplayName(mRVElementSet, currentObject)
                : shaftAutomatic ? "曲轴自动设计" : "未选择对象";
            SearchScopeText.Text = shaftAutomatic
                ? "曲轴自动设计：部件与命令覆盖当前工程；选择曲轴部件或参数后将切换到手动设计。"
                : currentObject == null
                    ? "部件与命令覆盖当前工程；当前未选择设计对象，因此不提供参数查找。"
                    : "部件与命令覆盖当前工程；参数仅查找当前对象「" + objectDisplay + "」。";
            IReadOnlyList<ShellParameterEntry> parameters = currentObject != null
                ? ShellParameterDiscovery.Discover(currentObject, objectDisplay)
                : Array.Empty<ShellParameterEntry>();
            mShellSearchIndex = ShellNavigationSearch.BuildIndex(
                mRVElementSet,
                mShellModules,
                currentObject,
                objectDisplay,
                parameters);

            mSyncingSearchQuery = true;
            try
            {
                SearchQueryBox.Text = string.Empty;
            }
            finally
            {
                mSyncingSearchQuery = false;
            }
            UpdateSearchPlaceholder();
            RenderShellSearchResults();
            mShellSearchOpen = true;
            mSearchMotionVersion++;
            SearchOverlay.Visibility = Visibility.Visible;
            SearchOverlay.IsHitTestVisible = true;
            if (ShellMotion.IsEnabled)
            {
                ShellMotion.FadeSlideIn(SearchOverlay, 0, 0, 0, ShellMotion.SearchRevealMs);
                ShellMotion.FadeSlideIn(SearchPanel, 1, 0, -6, ShellMotion.SearchRevealMs);
            }
            else
            {
                ShellMotion.CancelElementMotion(SearchOverlay, resetToVisible: true);
                ShellMotion.CancelElementMotion(SearchPanel, resetToVisible: true);
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                SearchQueryBox.Focus();
                Keyboard.Focus(SearchQueryBox);
            }));
        }

        private void CloseShellSearch(bool restoreFocus)
        {
            if (!mShellSearchOpen)
                return;
            mShellSearchOpen = false;
            mSearchMotionVersion++;
            int version = mSearchMotionVersion;
            SearchOverlay.IsHitTestVisible = false;
            SearchResultList.ItemsSource = null;
            mShellSearchResults = Array.Empty<ShellSearchResult>();
            mSyncingSearchQuery = true;
            try
            {
                SearchQueryBox.Text = string.Empty;
            }
            finally
            {
                mSyncingSearchQuery = false;
            }
            UpdateSearchPlaceholder();
            IInputElement? focusTarget = mShellSearchReturnFocus;
            mShellSearchReturnFocus = null;
            if (restoreFocus)
            {
                if (focusTarget is FrameworkElement element && element.IsVisible && element.IsEnabled)
                {
                    element.Focus();
                    Keyboard.Focus(element);
                }
                else
                {
                    CommandSearchButton.Focus();
                    Keyboard.Focus(CommandSearchButton);
                }
            }
            if (ShellMotion.IsEnabled)
            {
                ShellMotion.FadeSlideOut(SearchOverlay, 0, 0, ShellMotion.ExitFadeMs, () =>
                {
                    if (version != mSearchMotionVersion || mShellSearchOpen)
                        return;
                    FinishSearchHiddenImmediate();
                });
            }
            else
            {
                FinishSearchHiddenImmediate();
            }
        }

        private void FinishSearchHiddenImmediate()
        {
            ShellMotion.CancelElementMotion(SearchOverlay, resetToVisible: true);
            ShellMotion.CancelElementMotion(SearchPanel, resetToVisible: true);
            if (SearchOverlay != null)
            {
                SearchOverlay.Visibility = Visibility.Collapsed;
                SearchOverlay.IsHitTestVisible = true;
            }
        }

        private void CloseSearch_Click(object sender, RoutedEventArgs e)
        {
            CloseShellSearch(restoreFocus: true);
        }

        private void SearchOverlay_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && !IsDescendantOf(source, SearchPanel))
            {
                CloseShellSearch(restoreFocus: true);
                e.Handled = true;
            }
        }

        private void SearchQueryBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSearchPlaceholder();
            if (mSyncingSearchQuery || !mShellSearchOpen)
                return;
            RenderShellSearchResults();
        }

        private void UpdateSearchPlaceholder()
        {
            if (SearchPlaceholderText == null || SearchQueryBox == null)
                return;
            SearchPlaceholderText.Visibility = string.IsNullOrEmpty(SearchQueryBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void RenderShellSearchResults()
        {
            IReadOnlyList<ShellSearchResult> results = mShellSearchIndex?.Query(SearchQueryBox.Text)
                ?? Array.Empty<ShellSearchResult>();
            mShellSearchResults = results;
            var view = new ListCollectionView(results.ToList());
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ShellSearchResult.GroupTitle)));
            SearchResultList.ItemsSource = view;
            bool hasResults = results.Count > 0;
            SearchEmptyText.Visibility = hasResults ? Visibility.Collapsed : Visibility.Visible;
            SearchResultList.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;
            if (hasResults)
            {
                SearchResultList.SelectedIndex = 0;
                SearchResultList.ScrollIntoView(results[0]);
            }
            else
            {
                SearchResultList.SelectedIndex = -1;
            }
        }

        private void MoveSearchSelection(int delta)
        {
            if (mShellSearchResults.Count == 0)
                return;
            int index = SearchResultList.SelectedIndex;
            if (index < 0)
                index = delta > 0 ? 0 : mShellSearchResults.Count - 1;
            else
                index = Math.Clamp(index + delta, 0, mShellSearchResults.Count - 1);
            SearchResultList.SelectedIndex = index;
            SearchResultList.ScrollIntoView(mShellSearchResults[index]);
        }

        private void ExecuteSelectedShellSearchResult()
        {
            int index = SearchResultList.SelectedIndex;
            if (index < 0 || index >= mShellSearchResults.Count)
                return;
            ExecuteShellSearchResult(mShellSearchResults[index]);
        }

        private void ExecuteShellSearchResult(ShellSearchResult result)
        {
            if (result == null)
                return;
            if (result.Kind == ShellSearchResultKind.Part && result.NavigationObject != null)
            {
                ShellNavigationObject navigationObject = result.NavigationObject;
                if (TryRouteManualAssemblySearch(
                        navigationObject,
                        out int manualSide,
                        out CTANBasicContentPageObj? manualTarget,
                        out bool manualOverview))
                {
                    CloseShellSearch(restoreFocus: false);
                    if (manualOverview)
                        GoManualStep(2);
                    else
                        GoManualStep(2, manualSide, manualTarget);
                    return;
                }
                CloseShellSearch(restoreFocus: false);
                OpenShellModule(navigationObject.ModuleId, preferredObject: navigationObject.PageObject, ensureInputTab: false);
                FocusSelectedShellObjectChip(navigationObject.PageObject);
                return;
            }
            if (result.Kind == ShellSearchResultKind.Parameter && result.Parameter != null)
            {
                ExecuteParameterSearchResult(result.Parameter);
                return;
            }
            if (result.Kind == ShellSearchResultKind.Command && result.Command != null)
            {
                CloseShellSearch(restoreFocus: false);
                ExecuteShellCommand(result.Command.Id);
            }
        }

        private void ExecuteParameterSearchResult(ShellParameterEntry parameter)
        {
            ShellNavigationObject? navigationObject = null;
            IReadOnlyList<ShellNavigationModule> modules = ShellNavigationCatalog.BuildModules(mRVElementSet);
            foreach (ShellNavigationModule module in modules)
            {
                navigationObject = module.FindObject(parameter.PageObject);
                if (navigationObject != null)
                    break;
            }
            if (navigationObject == null)
            {
                CloseShellSearch(restoreFocus: true);
                ShowShellStatusNotice("未定位参数：" + parameter.Label + "（目标对象已不在当前对象树中）。");
                MessageBox.Show(
                    this,
                    "未能定位参数「" + parameter.Label + "」：目标对象已不在当前对象树中。",
                    "未定位",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            CloseShellSearch(restoreFocus: false);
            OpenShellModule(navigationObject.ModuleId, preferredObject: parameter.PageObject, ensureInputTab: true);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (parameter.PageObject is CTANMainBearing main) ShellMainBearingWorkspace.ShowConditions(main);
                bool located = ShellParameterLocator.TryLocate(parameter.PageObject, parameter, out string failureReason);
                if (located)
                {
                    ShowShellStatusNotice(
                        "已定位参数：" + parameter.OwnerDisplayName + " / " + parameter.Category + " / " + parameter.Label);
                }
                else
                {
                    ShowShellStatusNotice("未定位参数：" + parameter.Label + "（" + failureReason + "）");
                    MessageBox.Show(
                        this,
                        "未能在当前页面定位参数「" + parameter.Label + "」：\n" + failureReason,
                        "未定位",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }));
        }

        private void FocusSelectedShellObjectChip(CTANBasicContentPageObj pageObject)
        {
            mHierarchyRequestedSelection = null;
            mHierarchyLastSelection = null;
            QueueNavigationExpansionRefresh();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                foreach (var item in mHierarchyItems.Values)
                {
                    if (item.Tag is ModelTreeEntry entry && ReferenceEquals(entry.Page, pageObject)
                        && entry.Module == mCurrentShellModule?.Id)
                    {
                        item.BringIntoView();
                        item.Focus();
                        return;
                    }
                }
            }));
        }

        private void ExecuteShellCommand(string commandId)
        {
            switch (commandId)
            {
                case "open":
                    OpenButton_Click(this, new RoutedEventArgs());
                    break;
                case "save":
                    SaveCurrentProject_Click(this, new RoutedEventArgs());
                    break;
                case "export":
                    SaveButton_Click(this, new RoutedEventArgs());
                    break;
                case "project-manage":
                    OpenProjectLibraryManager();
                    break;
                case "project-new":
                    OpenProjectLibraryManager();
                    break;
                case "project-rename":
                    OpenProjectRenameDialog(ActiveProjectId);
                    break;
                case "compute":
                    FocusCalculateButtonForConfirmation();
                    break;
                case "gear-recommend":
                    if (GearRecommendButton.IsChecked != true)
                        GearRecommendButton.IsChecked = true;
                    break;
                case "shaft-recommend":
                    EnterShaftAutoDesignFromEntry();
                    break;
                case "bearing-db":
                    BearingDataBtn_Click(this, new RoutedEventArgs());
                    break;
                case "help":
                    Help_Click(this, new RoutedEventArgs());
                    break;
                case "ai":
                    AIButton_Click(this, new RoutedEventArgs());
                    break;
                case "appearance":
                    if (!IsAppearancePanelOpen)
                        AppearanceButton_Click(this, new RoutedEventArgs());
                    break;
                case "exit":
                    Close();
                    break;
            }
        }

        private void FocusCalculateButtonForConfirmation()
        {
            if (IsShaftModuleActive() && IsShaftAutomaticMode)
            {
                ShowShellStatusNotice("如需校核当前方案，请切到手动设计的“3 检查与计算”阶段。");
                return;
            }
            CTANBasicContentPageObj? mainPageObject = GetCurrentSelectedPageObject();
            if (IsMainBearingModuleActive() || IsMainBearingPageObject(mainPageObject))
            {
                ShowShellStatusNotice("主轴模块请在设计工作区内完成主轴承设计。");
                return;
            }

            CTANBasicContentPageObj? pageObject = GetCurrentSelectedPageObject();
            ShellCalculationRoute route = ResolveEngineeringAnalysisRoute(pageObject);
            string notice;
            if (route.HasDirectCalculation)
            {
                notice = "已定位“" + route.ButtonCaption + "”按钮，请点击计算执行。"
                    + (string.IsNullOrWhiteSpace(route.ScopeDescription) ? string.Empty : " " + route.ScopeDescription);
            }
            else
            {
                notice = !string.IsNullOrWhiteSpace(route.NoExecutionNotice)
                    ? route.NoExecutionNotice
                    : "当前页没有独立计算入口。";
            }
            ShowShellStatusNotice(notice);
            Button? focusTarget = IsShaftModuleActive()
                ? ShellShaftCalculateButton
                : CalButton;
            if (focusTarget == null)
                return;
            if (focusTarget.IsVisible && focusTarget.IsEnabled)
            {
                focusTarget.BringIntoView();
                focusTarget.Focus();
                Keyboard.Focus(focusTarget);
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (focusTarget.IsVisible && focusTarget.IsEnabled)
                {
                    focusTarget.Focus();
                    Keyboard.Focus(focusTarget);
                }
            }));
        }

        private void UpdateCalculateButton(ShellCalculationRoute route)
        {
            if (CalButton == null)
                return;
            if (IsMainBearingPageObject(GetCurrentSelectedPageObject()))
            {
                CalButton.Visibility = Visibility.Collapsed;
                return;
            }
            route = ResolveEngineeringAnalysisRoute(GetCurrentSelectedPageObject());
            CalButton.Content = route.ButtonCaption;
            CalButton.ToolTip = route.ButtonToolTip;
        }

        private void MainWindow_CalculationFreshnessChanged(object? sender, EventArgs e)
        {
            ClearStaleCalculationSuccessNotice();
            QueryMainBearingDesignState(refreshDisplay: false);
            RefreshCalculationFreshnessDisplay();
            RefreshSelectedShellObjectDescription();
            MarkProjectModelChanged();
            if (IsShaftAutomaticMode)
                ApplyShaftModePresentation();
        }

        private void MainWindow_InputTextChanged(object sender, TextChangedEventArgs e)
        {
            if (mCalculationFreshness == null || mCalculationFreshness.IsImporting)
                return;
            if (e.OriginalSource is not TextBox textBox)
                return;
            CTANBasicContentPageObj? pageObject = GetCurrentSelectedPageObject();
            RefreshEngineeringContext();
            bool inObjectInput = pageObject?.mInputPageGrid != null
                && IsDescendantOf(textBox, pageObject.mInputPageGrid);
            bool inManualWorkspace = IsManualDesignWorkspaceActive
                && mShaftDesignInputRoot != null
                && IsDescendantOf(textBox, mShaftDesignInputRoot);
            bool inAutomaticShaftInput = !inObjectInput
                && !inManualWorkspace
                && ShellAutomaticShaftPage != null
                && IsDescendantOf(textBox, ShellAutomaticShaftPage);
            if (!inObjectInput && !inManualWorkspace)
            {
                if (inAutomaticShaftInput)
                    QueryMainBearingDesignState(refreshDisplay: true);
                return;
            }
            ClearStaleCalculationSuccessNotice();
            if ((inObjectInput && IsMainBearingPageObject(pageObject))
                || IsMainBearingSharedInputControl(textBox))
            {
                QueryMainBearingDesignState(refreshDisplay: false);
            }
            RefreshSelectedShellObjectDescription();
            RefreshCalculationFreshnessDisplay();
            MarkProjectModelChanged();
            if (IsShaftAutomaticMode)
                ApplyShaftModePresentation();
            else if (IsManualDesignWorkspaceActive)
            {
                bool isManualWheelFieldInput = false;
                if (mManualStep == 2)
                {
                    for (int i = 0; i < mManualWheelFieldAttachments.Count; i++)
                    {
                        if (ReferenceEquals(mManualWheelFieldAttachments[i].Control, textBox))
                        {
                            isManualWheelFieldInput = true;
                            break;
                        }
                    }
                }
                if (isManualWheelFieldInput)
                {
                    if (!mManualUiActive || mSuppressManualAfterModelChangeRefresh)
                        return;
                    RefreshManualWorkspaceInternal(rebuildRightPane: false);
                }
                else
                {
                    RefreshManualWorkspaceAfterModelChange();
                }
            }
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            ExitShaftAutomaticMode(restoreManualChrome: false);
            ReleaseShaftDesignInput(mInputPage);
            DisposeShaftWorkspaceBridge();
            DisposeProjectWorkspace();
            ReleaseMainBearingDesignSubscription();
            CleanupShellMotionAndEvents();
            if (mCalculationFreshness == null)
                return;
            mCalculationFreshness.Changed -= MainWindow_CalculationFreshnessChanged;
            mCalculationFreshness.Dispose();
            mCalculationFreshness = null;
        }

        private void MainWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            ExitShaftAutomaticMode(restoreManualChrome: false);
            ReleaseShaftDesignInput(mInputPage);
            ReleaseShaftWorkspaceForUnload();
            DetachFigureSourceWatchers();
            mFigureViewer.Clear();
        }

        private void RefreshCalculationFreshnessDisplay()
        {
            EnsureMainBearingDesignSubscription();
            ShellCalculationRoute route = ShellCalculationRoutes.Resolve(mRVElementSet, GetCurrentSelectedPageObject());
            RefreshCalculationFreshnessDisplay(route);
        }

        private void RefreshCalculationFreshnessDisplay(ShellCalculationRoute route)
        {
            if (IsShaftModuleActive()) route = ResolveEngineeringAnalysisRoute(GetCurrentSelectedPageObject());
            EnsureMainBearingDesignSubscription();
            if (mCalculationFreshness == null)
                return;
            CTANMainBearing? mainBearing = GetMainBearingForStatusDisplay(route);
            if (ShellCalculationFreshnessText != null)
            {
                if (mainBearing != null)
                {
                    string mainStatus = mainBearing.MainDesignStatus;
                    ShellCalculationFreshnessText.Text = string.IsNullOrWhiteSpace(mainStatus)
                        ? mCalculationFreshness.GetVisibleStatusText(route)
                        : mainStatus;
                    ShellCalculationFreshnessText.ToolTip = null;
                }
                else
                {
                    ShellCalculationFreshnessText.Text = mCalculationFreshness.GetVisibleStatusText(route);
                    ShellCalculationFreshnessText.ToolTip = mCalculationFreshness.GetResultContextToolTip(route);
                }
            }
            if (mOutputResultStatusText != null)
            {
                route = ResolveEngineeringAnalysisRoute(GetCurrentSelectedPageObject());
                mOutputResultStatusText.Text = GetCompactAnalysisStatus(route);
                mOutputResultStatusText.ToolTip = GetDetailedAnalysisContext(route);
                mOutputResultStatusText.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    mCalculationFreshness.IsErrorState(route)
                        ? ShellResultNotice.ErrorForegroundResourceKey
                        : ShellResultNotice.NormalForegroundResourceKey);
            }
            SyncCrankShaftStalePresentation();
            if (CalButton != null) CalButton.IsEnabled = !IsShaftAutomaticMode;
            RefreshEngineeringContext();
        }

        private void ShowShellStatusNotice(string message)
        {
            ShowShellStatusNotice(message, isCalculationSuccess: false);
        }

        private void ShowShellStatusNotice(string message, bool isCalculationSuccess)
        {
            mShellStatusNoticeIsCalculationSuccess = isCalculationSuccess;
            if (ShellStatusNoticeText == null)
                return;
            ShellStatusNoticeText.Text = message;
            mShellStatusNoticeTimer?.Stop();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            mShellStatusNoticeTimer = timer;
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (!ReferenceEquals(mShellStatusNoticeTimer, timer))
                    return;
                mShellStatusNoticeTimer = null;
                mShellStatusNoticeIsCalculationSuccess = false;
                ShellStatusNoticeText.Text = string.Empty;
            };
            timer.Start();
        }

        private void ClearStaleCalculationSuccessNotice()
        {
            if (!mShellStatusNoticeIsCalculationSuccess)
                return;
            mShellStatusNoticeIsCalculationSuccess = false;
            mShellStatusNoticeTimer?.Stop();
            mShellStatusNoticeTimer = null;
            if (ShellStatusNoticeText != null)
                ShellStatusNoticeText.Text = string.Empty;
        }

        private void SearchPanel_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                CloseShellSearch(restoreFocus: true);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Down)
            {
                MoveSearchSelection(1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Up)
            {
                MoveSearchSelection(-1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter)
            {
                ExecuteSelectedShellSearchResult();
                e.Handled = true;
            }
        }

        private void SearchResultList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source
                && ItemsControl.ContainerFromElement(SearchResultList, source) is ListBoxItem item
                && item.DataContext is ShellSearchResult result)
            {
                ExecuteShellSearchResult(result);
                e.Handled = true;
            }
        }

        #endregion

        private void RefreshProperties()
        {
            // 响应式壳体：不再使用 1:3 固定比例或 26DIP 头部高度，也不写死内容页宽度。
            CTANScrollPage? TmpPage = ReturnCurrentContentScrollPage();
            if (TmpPage == null) return;
            TmpPage.ClearValue(FrameworkElement.WidthProperty);
            TmpPage.ClearValue(FrameworkElement.HeightProperty);
            TmpPage.HorizontalAlignment = HorizontalAlignment.Stretch;
            TmpPage.VerticalAlignment = VerticalAlignment.Stretch;
            bool isFigureHost = ReferenceEquals(TmpPage, mExamplePage);
            bool isBoundedHost = isFigureHost || ReferenceEquals(TmpPage, m3DPage);
            TmpPage.HorizontalScrollBarVisibility = isBoundedHost ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            TmpPage.VerticalScrollBarVisibility = isBoundedHost ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            TmpPage.Background = Brushes.Transparent;
            TmpPage.BorderBrush = Brushes.Transparent;
            TmpPage.BorderThickness = new Thickness(0);
            ApplyShellWorkspaceScrollBarStyle(TmpPage);
            if (TmpPage.mFrameForPage != null)
            {
                TmpPage.mFrameForPage.Background = Brushes.Transparent;
                TmpPage.mFrameForPage.BorderBrush = Brushes.Transparent;
                TmpPage.mFrameForPage.BorderThickness = new Thickness(0);
                TmpPage.mFrameForPage.ClearValue(FrameworkElement.WidthProperty);
                TmpPage.mFrameForPage.HorizontalAlignment = HorizontalAlignment.Stretch;
                TmpPage.mFrameForPage.VerticalAlignment = VerticalAlignment.Stretch;
                TmpPage.mFrameForPage.NavigationUIVisibility = NavigationUIVisibility.Hidden;
            }
            if (TmpPage.mPage != null)
                TmpPage.mPage.Background = Brushes.Transparent;
        }
        private void Window_SizeChanged(object sender, RoutedEventArgs e)
        {

            RefreshProperties();
            UpdateShellSidebarWidth();
            UpdateShellAssistantWidth();
            if (IsAppearancePanelOpen)
                UpdateAppearancePanelPlacement();
        }
        private CTANScrollPage? ReturnCurrentContentScrollPage()
        {
            if (ReferenceEquals(mContentTab.SelectedItem, mInputTab)) return mInputPage;
            return (mContentTab.SelectedContent) as CTANScrollPage;
        }

        private static FrameworkElement BuildViewportBoundedOutputHost(
            FrameworkElement outputRoot,
            CTANScrollPage viewport)
        {
            var host = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Background = Brushes.Transparent
            };
            host.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ViewportWidth")
                {
                    Source = viewport,
                    Mode = BindingMode.OneWay,
                    Converter = new OutputViewportInsetConverter(OutputViewportInset)
                });
            host.Child = outputRoot;
            return host;
        }

        private static bool IsTrackedCalculationScope(ShellCalculationRouteKind kind)
        {
            return kind == ShellCalculationRouteKind.Whole
                || kind == ShellCalculationRouteKind.GearPair
                || kind == ShellCalculationRouteKind.CycloidPair
                || kind == ShellCalculationRouteKind.CrankShaftSystem;
        }

        private void ReleaseOutputHost(CTANScrollPage viewport)
        {
            mOutputResultStatusText = null;
            if (viewport?.mPage != null)
            {
                if (viewport.mPage.Content is Border previousHost)
                {
                    if (previousHost.Child is UIElement previousChild)
                        DetachElementFromParent(previousChild);
                    previousHost.Child = null;
                }
                viewport.mPage.Content = null;
            }
            DetachFixedNeedleOutputGridsFromHost();
        }

        private void DetachCycloidOutputGridFromHost()
        {
            CTANRVSet? set = mRVElementSet;
            CTANCycloidGearPair? pair = set?.mCycloidGearPair;
            if (pair?.mOutputPageGrid != null)
                DetachElementFromParent(pair.mOutputPageGrid);
            CTANCrankShaftSystem? system = set?.mCrankShaftSystem;
            if (system?.mCrankShaft?.mOutputPageGrid != null)
                DetachElementFromParent(system.mCrankShaft.mOutputPageGrid);
            if (system?.mOutputPageGrid != null)
                DetachElementFromParent(system.mOutputPageGrid);
            DetachFixedNeedleOutputGridsFromHost();
        }

        private static void DetachElementFromParent(UIElement element)
        {
            ShellResultSummary.DetachElementFromParent(element);
        }

        private const double OutputViewportInset = 16.0;

        private sealed class FigureViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public FigureViewportInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                if (value is double length && !double.IsNaN(length) && !double.IsInfinity(length) && length > 0)
                    return Math.Max(0, length - mInset);
                return 0d;
            }

            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }

        private sealed class OutputViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public OutputViewportInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                if (value is double width && !double.IsNaN(width) && !double.IsInfinity(width))
                    return Math.Max(0, width - mInset);
                return value;
            }

            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }

        private void BearingDataBtn_Click(object sender, RoutedEventArgs e)
        {
            WPFBearings.BearingDataWindow TmpBearingData = new WPFBearings.BearingDataWindow();
            TmpBearingData.IsReturnData = false;
            TmpBearingData.ShowDialog();
        }
        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog()
            {
                InitialDirectory = AppDataStorage.AppDataPath,
                FileName = GetDefaultProjectExportFileName(".json"),
                Filter = "JSON Files (*.json)|*.json|PDF Files (*.pdf)|*.pdf|All Files (*.*)|*.*"
            };

            bool? result = dlg.ShowDialog();
            if (result == true)
            {
                try
                {
                    string chosenPath = dlg.FileName; // 完整路径（或相对）
                    string ext = System.IO.Path.GetExtension(chosenPath).ToLowerInvariant();
                    if (ext == ".pdf")
                    {
                        // PDF 仍使用原 AppDataStorage 导出，并显式传入当前工程页面注册表。
                        AppDataStorage.SaveAllData(
                            mRVElementSet.mCrankShaftSystem.mCrankShaft.mShaftDesignPage.currentShaft,
                            MainWindow.sPageIDDict.Values,
                            chosenPath);
                        MessageBox.Show($"保存完成：{chosenPath}", "保存成功", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        if (!TryExportProject(ActiveProjectId, chosenPath, out string exportError))
                        {
                            MessageBox.Show($"导出失败：{exportError}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                        MessageBox.Show($"导出完成：{chosenPath}", "导出成功", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        // 打开按钮：传入完整路径给 LoadAllDataFromPath
        private void OpenButton_Click(object sender, RoutedEventArgs e)
        {
            ShellProjectLibraryWindow.ShowImport(this);
        }

        internal void RestoreProjectData(AppSavedData savedData)
        {
            ArgumentNullException.ThrowIfNull(savedData);
            mCalculationFreshness?.BeginImport();
            try
            {
                RestoreProjectDataCore(savedData);
            }
            finally
            {
                mCalculationFreshness?.EndImport();
                QueryMainBearingDesignState(refreshDisplay: false);
                RefreshCalculationFreshnessDisplay();
            }
        }

        private void RestoreProjectDataCore(AppSavedData savedData)
        {
            // 页面参数可以独立于曲轴模型保存和恢复。
            if (savedData.ShaftData == null)
            {
                DisplayLoadedData(savedData.PageDictData);
                return;
            }

            // 恢复 Shaft 并绘制
            var page = mRVElementSet.mCrankShaftSystem.mCrankShaft.mShaftDesignPage;
            var loadedShaft = savedData.ShaftData;
            page.currentShaft = loadedShaft;
            if (page.currentShaft != null)
            {
                page.currentShaft.RebuildComponentDict();
                page.RefreshWorkspaceDrawing();
            }
            // 恢复页面数据字典
            DisplayLoadedData(savedData.PageDictData);
            NotifyShaftWorkspaceRestored(page);
            var sys = mRVElementSet.mCrankShaftSystem;

            // 绑定所有的圆锥滚子轴承
            var tapBearings = page.currentShaft.Bearings.Where(b => b.BearingType == "圆锥滚子轴承").OrderBy(b => b.BaseOffsetX).ToList();
            var tapered0 = sys.mBearingList.FirstOrDefault(b => b.mTreeViewItem.Header.ToString() == "左侧圆锥滚子轴承");
            if (tapered0 != null && tapBearings.Count > 0) tapered0.CanvasGraphic = tapBearings[0];

            var tapered1 = sys.mBearingList.FirstOrDefault(b => b.mTreeViewItem.Header.ToString() == "右侧圆锥滚子轴承");
            if (tapered1 != null && tapBearings.Count > 1) tapered1.CanvasGraphic = tapBearings[1];

            // 绑定所有的摆线轮
            var cycWheels = page.currentShaft.CycloidWheels.OrderBy(c => c.BaseOffsetX).ToList();
            var logicCyc0 = sys.mCrankShaftSystemCycloidPinionList.FirstOrDefault(c => c.mTreeViewItem.Header.ToString() == "左侧摆线轮");
            if (logicCyc0 != null && cycWheels.Count > 0) logicCyc0.CanvasGraphic = cycWheels[0];

            var logicCyc1 = sys.mCrankShaftSystemCycloidPinionList.FirstOrDefault(c => c.mTreeViewItem.Header.ToString() == "右侧摆线轮");
            if (logicCyc1 != null && cycWheels.Count > 1) logicCyc1.CanvasGraphic = cycWheels[1];

            // 绑定所有的滚针轴承
            var needleBearings = page.currentShaft.Bearings.Where(b => b.BearingType == "滚针轴承").OrderBy(b => b.BaseOffsetX).ToList();
            var brg0 = sys.mCrankShaftSystemSlewingBearingList.FirstOrDefault(b => b.mTreeViewItem.Header.ToString() == "左侧摆线轮滚针轴承");
            if (brg0 != null && needleBearings.Count > 0) brg0.CanvasGraphic = needleBearings[0];

            var brg1 = sys.mCrankShaftSystemSlewingBearingList.FirstOrDefault(b => b.mTreeViewItem.Header.ToString() == "右侧摆线轮滚针轴承");
            if (brg1 != null && needleBearings.Count > 1) brg1.CanvasGraphic = needleBearings[1];

            // 绑定齿轮(如有行星轮)
            var gears = page.currentShaft.Gears.OrderBy(g => g.BaseOffsetX).ToList();
            var logicGear = sys.mCrankShaftSystemGearList.FirstOrDefault(g => g.mTreeViewItem.Header.ToString() == "曲轴行星轮");
            if (logicGear != null && gears.Count > 0) logicGear.CanvasGraphic = gears[0];
        }

        private void DisplayLoadedData(Dictionary<string, Dictionary<string, double>> bigDict)
        {
            // 1. 先进行一次性的树视图节点恢复（移出 foreach 循环，只执行一次）
            bool needsTreeRestore = bigDict.ContainsKey("左侧圆锥滚子轴承") || bigDict.ContainsKey("左侧摆线轮") || bigDict.ContainsKey("曲轴行星轮");
            if (needsTreeRestore)
            {
                var sys = mRVElementSet.mCrankShaftSystem;
                var treeViewItem = sys.mTreeViewItem;

                // --- 恢复圆锥滚子轴承 ---
                var bearingList = sys.mBearingList;
                CTANBearing tapered0 = bearingList.FirstOrDefault(b => b?.mTreeViewItem?.Header?.ToString() == "左侧圆锥滚子轴承");
                CTANBearing tapered1 = bearingList.FirstOrDefault(b => b?.mTreeViewItem?.Header?.ToString() == "右侧圆锥滚子轴承");

                if (tapered0 == null)
                {
                    tapered0 = new CTANBearing();
                    tapered0.mTreeViewItem.Header = "左侧圆锥滚子轴承";
                    tapered0.mTreeViewItem.Name = "左侧圆锥滚子轴承";
                    tapered0.mBelongedSet = mRVElementSet;
                    MainWindow.sPageIDDict[tapered0.mID] = tapered0;
                    bearingList.Add(tapered0);
                    treeViewItem.Items.Add(tapered0.mTreeViewItem);
                    sys.mBearingCount++;
                }
                if (tapered1 == null)
                {
                    tapered1 = new CTANBearing();
                    tapered1.mTreeViewItem.Header = "右侧圆锥滚子轴承";
                    tapered1.mTreeViewItem.Name = "右侧圆锥滚子轴承";
                    tapered1.mBelongedSet = mRVElementSet;
                    MainWindow.sPageIDDict[tapered1.mID] = tapered1;
                    bearingList.Add(tapered1);
                    treeViewItem.Items.Add(tapered1.mTreeViewItem);
                    sys.mBearingCount++;
                }

                // --- 恢复齿轮 ---
                var crankShaftSystemGearList = sys.mCrankShaftSystemGearList;
                CTANInvGear gearItem = crankShaftSystemGearList.FirstOrDefault(b => b?.mTreeViewItem?.Header?.ToString() == "曲轴行星轮");
                if (gearItem == null)
                {
                    gearItem = new CTANInvGear();
                    gearItem.mTreeViewItem.Header = "曲轴行星轮";
                    gearItem.mTreeViewItem.Name = "曲轴行星轮";
                    MainWindow.sPageIDDict[gearItem.mID] = gearItem;

                    // 【关键修复】：必须绑定主界面的UI和数据字典
                    var invPlanetaryGear = mRVElementSet.mInvGearPair.mGears[1];
                    gearItem.mInputPageGrid = invPlanetaryGear.mInputPageGrid;
                    gearItem.mDataStorageDict = invPlanetaryGear.mDataStorageDict;

                    crankShaftSystemGearList.Add(gearItem);
                    treeViewItem.Items.Add(gearItem.mTreeViewItem);
                }

                // --- 恢复摆线轮及滚针轴承 ---
                var crankShaftSystemCycloidList = sys.mCrankShaftSystemCycloidPinionList;
                var crankShaftSystemCycloidWheelBearingsList = sys.mCrankShaftSystemSlewingBearingList;
                var cycloidList = mRVElementSet.mCycloidGearPair;
                var cycloidWheelBearingsList = mRVElementSet.mCycloidGearPair.mSlewingBearingList;

                CTANCycloidPinion cycloidWheel0Item = crankShaftSystemCycloidList.FirstOrDefault(b => b?.mTreeViewItem?.Header?.ToString() == "左侧摆线轮");
                CTANCycloidPinion cycloidWheel1Item = crankShaftSystemCycloidList.FirstOrDefault(b => b?.mTreeViewItem?.Header?.ToString() == "右侧摆线轮");

                if (cycloidWheel0Item == null)
                {
                    cycloidWheel0Item = new CTANCycloidPinion();
                    cycloidWheel0Item.mTreeViewItem.Header = "左侧摆线轮";
                    cycloidWheel0Item.mTreeViewItem.Name = "左侧摆线轮";
                    MainWindow.sPageIDDict[cycloidWheel0Item.mID] = cycloidWheel0Item;

                    // 【关键修复】：必须绑定主界面的UI和数据字典
                    cycloidWheel0Item.mInputPageGrid = cycloidList.mCycloidPinionList[0].mInputPageGrid;
                    cycloidWheel0Item.mDataStorageDict = cycloidList.mCycloidPinionList[0].mDataStorageDict;

                    crankShaftSystemCycloidList.Add(cycloidWheel0Item); // 删除了原来重复添加的一行
                    treeViewItem.Items.Add(cycloidWheel0Item.mTreeViewItem);

                    CTANSlewingBearing cycloidWheel0BearingItem = new CTANSlewingBearing();
                    cycloidWheel0BearingItem.mTreeViewItem.Header = "左侧摆线轮滚针轴承";
                    cycloidWheel0BearingItem.mTreeViewItem.Name = "左侧摆线轮滚针轴承";
                    cycloidWheel0BearingItem.mBelongedSet = mRVElementSet;
                    MainWindow.sPageIDDict[cycloidWheel0BearingItem.mID] = cycloidWheel0BearingItem;

                    // 【关键修复】：必须绑定主界面的UI和数据字典
                    cycloidWheel0BearingItem.mInputPageGrid = cycloidWheelBearingsList[0].mInputPageGrid;
                    cycloidWheel0BearingItem.mDataStorageDict = cycloidWheelBearingsList[0].mDataStorageDict;

                    crankShaftSystemCycloidWheelBearingsList.Add(cycloidWheel0BearingItem);
                    cycloidWheel0Item.mTreeViewItem.Items.Add(cycloidWheel0BearingItem.mTreeViewItem);
                }
                if (cycloidWheel1Item == null)
                {
                    cycloidWheel1Item = new CTANCycloidPinion();
                    cycloidWheel1Item.mTreeViewItem.Header = "右侧摆线轮";
                    cycloidWheel1Item.mTreeViewItem.Name = "右侧摆线轮";
                    MainWindow.sPageIDDict[cycloidWheel1Item.mID] = cycloidWheel1Item;

                    // 【关键修复】：必须绑定主界面的UI和数据字典
                    cycloidWheel1Item.mInputPageGrid = cycloidList.mCycloidPinionList[1].mInputPageGrid;
                    cycloidWheel1Item.mDataStorageDict = cycloidList.mCycloidPinionList[1].mDataStorageDict;

                    crankShaftSystemCycloidList.Add(cycloidWheel1Item); // 删除了原来重复添加的一行
                    treeViewItem.Items.Add(cycloidWheel1Item.mTreeViewItem);

                    CTANSlewingBearing cycloidWheel1BearingItem = new CTANSlewingBearing();
                    cycloidWheel1BearingItem.mTreeViewItem.Header = "右侧摆线轮滚针轴承";
                    cycloidWheel1BearingItem.mTreeViewItem.Name = "右侧摆线轮滚针轴承";
                    cycloidWheel1BearingItem.mBelongedSet = mRVElementSet;
                    MainWindow.sPageIDDict[cycloidWheel1BearingItem.mID] = cycloidWheel1BearingItem;

                    // 【关键修复】：必须绑定主界面的UI和数据字典
                    cycloidWheel1BearingItem.mInputPageGrid = cycloidWheelBearingsList[1].mInputPageGrid;
                    cycloidWheel1BearingItem.mDataStorageDict = cycloidWheelBearingsList[1].mDataStorageDict;

                    crankShaftSystemCycloidWheelBearingsList.Add(cycloidWheel1BearingItem);
                    cycloidWheel1Item.mTreeViewItem.Items.Add(cycloidWheel1BearingItem.mTreeViewItem);
                }

                // --- 绑定前端图形 ---
                var currentShaft = sys.mCrankShaft.mShaftDesignPage.currentShaft;
                if (currentShaft != null)
                {
                    var tapBearings = currentShaft.Bearings.Where(b => b.BearingType == "圆锥滚子轴承").OrderBy(b => b.BaseOffsetX).ToList();
                    if (tapered0 != null && tapBearings.Count > 0) tapered0.CanvasGraphic = tapBearings[0];
                    if (tapered1 != null && tapBearings.Count > 1) tapered1.CanvasGraphic = tapBearings[1];

                    var needleBearings = currentShaft.Bearings.Where(b => b.BearingType == "滚针轴承").OrderBy(b => b.BaseOffsetX).ToList();
                    var brg0 = crankShaftSystemCycloidWheelBearingsList.FirstOrDefault(b => b?.mTreeViewItem?.Header?.ToString() == "左侧摆线轮滚针轴承");
                    if (brg0 != null && needleBearings.Count > 0) brg0.CanvasGraphic = needleBearings[0];

                    var brg1 = crankShaftSystemCycloidWheelBearingsList.FirstOrDefault(b => b?.mTreeViewItem?.Header?.ToString() == "右侧摆线轮滚针轴承");
                    if (brg1 != null && needleBearings.Count > 1) brg1.CanvasGraphic = needleBearings[1];

                    var cycloids = currentShaft.CycloidWheels.OrderBy(c => c.BaseOffsetX).ToList();
                    if (cycloidWheel0Item != null && cycloids.Count > 0) cycloidWheel0Item.CanvasGraphic = cycloids[0];
                    if (cycloidWheel1Item != null && cycloids.Count > 1) cycloidWheel1Item.CanvasGraphic = cycloids[1];

                    var gearsList = currentShaft.Gears.OrderBy(g => g.BaseOffsetX).ToList();
                    if (gearItem != null && gearsList.Count > 0) gearItem.CanvasGraphic = gearsList[0];
                }
            }

            // 2. 数据节点已全部恢复，统一且唯一的执行一次数据字典的注入
            var invGearPair = mRVElementSet.mInvGearPair;
            double fallbackSunContactSafetyMinimum =
                invGearPair.mGears[0].mDataStorageDict[CTANInvGearPair.ContactSafetyMinimumKey].Value;
            double? savedSunContactSafetyMinimum = null;
            var fallbackSunLoadFactorValues = new Dictionary<string, double>();
            foreach (string key in CTANInvGearPair.SharedLoadFactorDeclarationKeys)
            {
                fallbackSunLoadFactorValues[key] =
                    invGearPair.mGears[0].mDataStorageDict[key].Value;
            }
            var savedSunLoadFactorValues = new Dictionary<string, double>();
            foreach (var kv in bigDict)
            {
                string pageName = kv.Key;
                var dataDict = kv.Value;

                var pageObj = MainWindow.sPageIDDict.Values.FirstOrDefault(p =>
                    p?.GetDataKey() == pageName || p?.mTreeViewItem?.Header?.ToString() == pageName);
                if (pageObj != null)
                {
                    bool isSunGearPage = ReferenceEquals(pageObj, invGearPair.mGears[0]);
                    if (isSunGearPage)
                    {
                        // 旧工程两列不同时保持原实际计算采用的太阳轮值，不静默改用行星轮列值。
                        if (dataDict.TryGetValue(CTANInvGearPair.ContactSafetyMinimumKey, out double savedSunValue))
                            savedSunContactSafetyMinimum = savedSunValue;
                        // 三项修形/接触区共用声明逐项捕获太阳轮页已保存值；缺项由回退值补齐。
                        foreach (string key in CTANInvGearPair.SharedLoadFactorDeclarationKeys)
                        {
                            if (dataDict.TryGetValue(key, out double savedValue))
                                savedSunLoadFactorValues[key] = savedValue;
                        }
                    }
                    foreach (var dkv in dataDict)
                    {
                        if (pageObj.mDataStorageDict.ContainsKey(dkv.Key))
                            pageObj.mDataStorageDict[dkv.Key].Value = dkv.Value;
                        else
                            pageObj.mDataStorageDict.Add(dkv.Key, new CTANDouble() { Value = dkv.Value });
                    }
                }
            }
            // 上述按页直接写 Value 会拆掉两轮公共绑定；末尾按 savedSun ?? 加载前太阳轮值恢复两轮共用与绑定。
            invGearPair.RebindSharedContactSafetyMinimum(savedSunContactSafetyMinimum, fallbackSunContactSafetyMinimum);
            invGearPair.RebindSharedLoadFactorDeclarations(savedSunLoadFactorValues, fallbackSunLoadFactorValues);
        }
        private void Help_Click(object sender, RoutedEventArgs e)
        {
            UIHelpWindow uIHelpWindow = new UIHelpWindow();
            uIHelpWindow.ShowDialog();
        }
        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            Window.GetWindow((Button)sender)?.Close();//点击按钮后就关闭窗口
        }
        //推荐功能设置的抽屉的实现
        private void UIZHOURecommend_Toggle_Checked(object sender, RoutedEventArgs e)
        {
            DrawerTopInContainerShaft.IsOpen = false;
            // 如果 DrawerContentHost 已经有内容，可以直接返回或刷新
            if (DrawerContentHost.Content != null)
            {
                DrawerTopInContainer.IsOpen = true;
                return;
            }

            // 创建 SetWindow（注意：不要调用 ShowDialog）
            var setWindow = mRVElementSet.mSetGearContentDrawer;
            // 注入关闭 Drawer 的动作
            setWindow.CloseHostAction = () => {
                DrawerTopInContainer.IsOpen = false; 
                // 如果需要清空内容： DrawerContentHost.Content = null;
            };
            // 将 SetWindow 的 mInputPageGrid 放到 Drawer 中显示
            DrawerContentHost.Content = setWindow.mInputPageGrid;

            // 打开 Drawer（ToggleButton 也会同步）
            DrawerTopInContainer.IsOpen = true;
        }
        // 取消时关闭 Drawer（可选）
        private void UIZHOURecommend_Toggle_Unchecked(object sender, RoutedEventArgs e)
        {
            DrawerTopInContainer.IsOpen = false;
            // 如果你想在关闭时清空内容，可以取消下面这行注释：
            //DrawerContentHost.Content = null;
        }
        private void ShaftButton_Checked(object sender, RoutedEventArgs e)
        {
            // 旧轴推荐抽屉停用：任何残留入口都直接进入曲轴自动设计，不再挂载原 mInputPageGrid。
            DrawerTopInContainerShaft.IsOpen = false;
            EnterShaftAutoDesignFromEntry();
        }
        private void ShaftButton_Unchecked(object sender, RoutedEventArgs e)
        {
            DrawerTopInContainerShaft.IsOpen = false;
        }

        private void CloseRecommendationDrawers()
        {
            bool gearWasOpen = DrawerTopInContainer.IsOpen;
            bool shaftWasOpen = DrawerTopInContainerShaft.IsOpen;
            DrawerTopInContainer.IsOpen = false;
            DrawerTopInContainerShaft.IsOpen = false;
            if (gearWasOpen) GearRecommendButton.Focus();
            else if (shaftWasOpen) ShaftRecommendButton.Focus();
        }

        private void CloseGearRecommendation_Click(object sender, RoutedEventArgs e) => CloseRecommendationDrawers();
        private void CloseShaftRecommendation_Click(object sender, RoutedEventArgs e) => CloseRecommendationDrawers();
        private void RecommendationMask_MouseDown(object sender, MouseButtonEventArgs e) => CloseRecommendationDrawers();

        private void RecommendationDrawer_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                SaveCurrentProject_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                OpenShellSearch();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && mShellSearchOpen)
            {
                CloseShellSearch(restoreFocus: true);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && IsAppearancePanelOpen)
            {
                CloseAppearancePopupAndFocusButton();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && (DrawerTopInContainer.IsOpen || DrawerTopInContainerShaft.IsOpen))
            {
                CloseRecommendationDrawers();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape && IsShellAssistantOpen)
            {
                CloseShellAssistant(restoreFocus: true);
                e.Handled = true;
            }
        }

        // 工具栏 AI 助手入口仍可达：改为打开右侧“设计辅助”面板的 AI 对话页。
        private void AIButton_Click(object sender, RoutedEventArgs e)
        {
            ShowShellAssistantPage(ShellAssistantPage.Ai);
        }

        #region 界面设置（主题 / 字号 / 单位显示）
        private void SetAppearanceRadios(UiTheme theme, UiFontScale fontScale, UnitDisplayMode unitDisplayMode)
        {
            ThemeLightRadio.IsChecked = theme == UiTheme.Light;
            ThemeDarkRadio.IsChecked = theme == UiTheme.Dark;
            FontStandardRadio.IsChecked = fontScale == UiFontScale.Standard;
            Font112Radio.IsChecked = fontScale == UiFontScale.Large112;
            Font125Radio.IsChecked = fontScale == UiFontScale.Large125;
            Font140Radio.IsChecked = fontScale == UiFontScale.ExtraLarge140;
            UnitChineseRadio.IsChecked = unitDisplayMode == UnitDisplayMode.Chinese;
            UnitSymbolRadio.IsChecked = unitDisplayMode == UnitDisplayMode.Symbol;
            UpdateUnitDisplayPreview(unitDisplayMode);
        }

        private void UpdateUnitDisplayPreview(UnitDisplayMode unitDisplayMode)
        {
            if (UnitDisplayPreviewText == null)
                return;
            string lengthUnit = ShellUnitDisplay.Format("毫米", unitDisplayMode);
            string torqueUnit = ShellUnitDisplay.Format("牛米", unitDisplayMode);
            UnitDisplayPreviewText.Text = "示例：0.4 " + lengthUnit + " · 759.4 " + torqueUnit;
        }

        private UiTheme GetSelectedTheme()
        {
            return ThemeDarkRadio.IsChecked == true ? UiTheme.Dark : UiTheme.Light;
        }

        private UiFontScale GetSelectedFontScale()
        {
            if (Font112Radio.IsChecked == true)
                return UiFontScale.Large112;
            if (Font125Radio.IsChecked == true)
                return UiFontScale.Large125;
            if (Font140Radio.IsChecked == true)
                return UiFontScale.ExtraLarge140;
            return UiFontScale.Standard;
        }

        private UnitDisplayMode GetSelectedUnitDisplayMode()
        {
            return UnitSymbolRadio != null && UnitSymbolRadio.IsChecked == true
                ? UnitDisplayMode.Symbol
                : UnitDisplayMode.Chinese;
        }

        private void InitializeMotionPreferenceUi()
        {
            mSyncingMotionPreference = true;
            try
            {
                if (MotionEnabledCheckBox != null)
                    MotionEnabledCheckBox.IsChecked = ShellMotion.IsEnabled;
            }
            finally
            {
                mSyncingMotionPreference = false;
            }
            if (MotionPersistStatusText != null)
                MotionPersistStatusText.Text = ShellMotion.IsEnabled ? "轻动效已开启。" : "轻动效已关闭。";
        }

        private void MotionSetting_Checked(object sender, RoutedEventArgs e)
        {
            if (mSyncingMotionPreference)
                return;
            bool enabled = MotionEnabledCheckBox != null && MotionEnabledCheckBox.IsChecked == true;
            ShellMotion.TrySetEnabled(enabled, out string message);
            if (!enabled)
                CompleteAllShellMotionNow();
            if (MotionPersistStatusText != null)
                MotionPersistStatusText.Text = message;
        }

        private void CompleteAllShellMotionNow()
        {
            mAssistantMotionVersion++;
            mSearchMotionVersion++;
            mAppearanceMotionVersion++;
            if (ShellAssistantColumn != null)
                ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            ShellMotion.CancelAllElementMotions();
            ShellControlMotion.CompleteAllImmediately();
            mActiveContentMotionTarget = null;

            if (ShellAssistantPanel != null)
            {
                ShellAssistantPanel.IsHitTestVisible = true;
                ShellAssistantPanel.Visibility = mShellAssistantOpen ? Visibility.Visible : Visibility.Collapsed;
            }
            if (ShellAssistantColumn != null)
                ShellAssistantColumn.Width = new GridLength(mShellAssistantOpen ? ComputeShellAssistantTargetWidth() : 0);
            if (SearchOverlay != null)
            {
                SearchOverlay.Visibility = mShellSearchOpen ? Visibility.Visible : Visibility.Collapsed;
                SearchOverlay.IsHitTestVisible = true;
            }
            if (AppearancePanel != null)
            {
                AppearancePanel.Visibility = mAppearancePanelOpen ? Visibility.Visible : Visibility.Collapsed;
                AppearancePanel.IsHitTestVisible = true;
            }
            if (mAppearancePanelOpen)
                UpdateAppearancePanelPlacement();
        }

        private void CleanupShellMotionAndEvents()
        {
            mAssistantMotionVersion++;
            mSearchMotionVersion++;
            mAppearanceMotionVersion++;
            if (ShellAssistantColumn != null)
                ShellAssistantColumn.BeginAnimation(ColumnDefinition.WidthProperty, null);
            ShellMotion.CancelAllElementMotions();
            ShellControlMotion.Uninstall();
            mActiveContentMotionTarget = null;
            if (mShellStatusNoticeTimer != null)
            {
                mShellStatusNoticeTimer.Stop();
                mShellStatusNoticeTimer = null;
            }
            mShellStatusNoticeIsCalculationSuccess = false;
            if (ShellAssistantPanel != null)
            {
                ShellAssistantPanel.CloseRequested -= ShellAssistantPanel_CloseRequested;
                ShellAssistantPanel.PageChanged -= ShellAssistantPanel_PageChanged;
                ShellAssistantPanel.LocateParameterRequested -= LocateShellParameterFromAssistant;
            }
            if (mContentTab != null && mCategorySelectionChangedHandler != null)
            {
                mContentTab.RemoveHandler(TabControl.SelectionChangedEvent, mCategorySelectionChangedHandler);
                mCategorySelectionChangedHandler = null;
            }
            DetachFigureSourceWatchers();
            mFigureViewer.Clear();
            mShellAssistantOpen = false;
            mShellSearchOpen = false;
            mAppearancePanelOpen = false;
        }

        private void ApplyAppearanceSelection(UiTheme theme, UiFontScale fontScale, UnitDisplayMode unitDisplayMode)
        {
            UiAppearanceState previous = UiAppearanceManager.Current;
            bool saved = UiAppearanceManager.Apply(theme, fontScale, unitDisplayMode, persist: true);
            if (previous.Theme != theme || previous.FontScale != fontScale)
            {
                CTANGridWithControl.RefreshDefaultRowHeights();
                UpdateShellSidebarWidth();
                UpdateShellAssistantWidth();
                FitCompactColumns(true);
            }
            mSyncingAppearance = true;
            try
            {
                SetAppearanceRadios(theme, fontScale, unitDisplayMode);
            }
            finally
            {
                mSyncingAppearance = false;
            }

            if (AppearancePersistStatusText != null)
            {
                AppearancePersistStatusText.Text = saved
                    ? "界面设置已保存。"
                    : "已应用，但未能保存；下次打开时将使用上次设置。";
            }

            if (IsAppearancePanelOpen)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateAppearancePanelPlacement));
            }
        }

        private void AppearanceTheme_Checked(object sender, RoutedEventArgs e)
        {
            if (mSyncingAppearance)
                return;
            ApplyAppearanceSelection(GetSelectedTheme(), GetSelectedFontScale(), GetSelectedUnitDisplayMode());
        }

        private void AppearanceFontSize_Checked(object sender, RoutedEventArgs e)
        {
            if (mSyncingAppearance)
                return;
            ApplyAppearanceSelection(GetSelectedTheme(), GetSelectedFontScale(), GetSelectedUnitDisplayMode());
        }

        private void AppearanceUnitDisplay_Checked(object sender, RoutedEventArgs e)
        {
            if (mSyncingAppearance)
                return;
            ApplyAppearanceSelection(GetSelectedTheme(), GetSelectedFontScale(), GetSelectedUnitDisplayMode());
        }

        private void AppearanceButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsAppearancePanelOpen)
            {
                HideAppearancePanel();
                return;
            }
            ShowAppearancePanel();
        }

        private bool IsAppearancePanelOpen =>
            AppearancePanel != null && mAppearancePanelOpen;

        private void ShowAppearancePanel()
        {
            if (AppearancePanel == null)
                return;
            mAppearancePanelOpen = true;
            mAppearanceMotionVersion++;
            UpdateAppearancePanelPlacement();
            if (AppearancePanelScroll != null)
                AppearancePanelScroll.ScrollToTop();
            AppearancePanel.Visibility = Visibility.Visible;
            AppearancePanel.IsHitTestVisible = true;
            if (ShellMotion.IsEnabled)
                ShellMotion.FadeSlideIn(AppearancePanel, 0, 0, -6, ShellMotion.AppearanceRevealMs);
            else
                ShellMotion.CancelElementMotion(AppearancePanel, resetToVisible: true);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                RadioButton? target = ThemeDarkRadio.IsChecked == true ? ThemeDarkRadio : ThemeLightRadio;
                if (!target.Focus())
                    target = FontStandardRadio;
                target.Focus();
                Keyboard.Focus(target);
            }));
        }

        private void HideAppearancePanel()
        {
            if (AppearancePanel == null || !mAppearancePanelOpen)
                return;
            mAppearancePanelOpen = false;
            mAppearanceMotionVersion++;
            int version = mAppearanceMotionVersion;
            AppearancePanel.IsHitTestVisible = false;
            if (ShellMotion.IsEnabled)
            {
                ShellMotion.FadeSlideOut(AppearancePanel, 0, -4, ShellMotion.ExitFadeMs, () =>
                {
                    if (version != mAppearanceMotionVersion || mAppearancePanelOpen)
                        return;
                    FinishAppearanceHiddenImmediate();
                });
            }
            else
            {
                FinishAppearanceHiddenImmediate();
            }
        }

        private void FinishAppearanceHiddenImmediate()
        {
            ShellMotion.CancelElementMotion(AppearancePanel, resetToVisible: true);
            if (AppearancePanel != null)
            {
                AppearancePanel.Visibility = Visibility.Collapsed;
                AppearancePanel.IsHitTestVisible = true;
            }
        }

        private void AppearancePanel_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                CloseAppearancePopupAndFocusButton();
                e.Handled = true;
            }
        }

        private void CloseAppearancePopup_Click(object sender, RoutedEventArgs e)
        {
            CloseAppearancePopupAndFocusButton();
        }

        private void CloseAppearancePopupAndFocusButton()
        {
            HideAppearancePanel();
            if (AppearanceButton != null)
                AppearanceButton.Focus();
        }

        private void RestoreAppearanceStandard_Click(object sender, RoutedEventArgs e)
        {
            ApplyAppearanceSelection(UiTheme.Light, UiFontScale.Standard, UnitDisplayMode.Chinese);
        }

        private void MainWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsAppearancePanelOpen)
                return;
            DependencyObject? source = e.OriginalSource as DependencyObject;
            if (source != null
                && (IsDescendantOf(source, AppearancePanel) || IsDescendantOf(source, AppearanceButton)))
            {
                return;
            }
            HideAppearancePanel();
        }

        private void MainWindow_Deactivated(object? sender, EventArgs e)
        {
            if (IsAppearancePanelOpen)
                HideAppearancePanel();
        }

        private static bool IsDescendantOf(DependencyObject? source, DependencyObject? ancestor)
        {
            if (source == null || ancestor == null)
                return false;
            DependencyObject? current = source;
            while (current != null)
            {
                if (ReferenceEquals(current, ancestor))
                    return true;
                DependencyObject? parent = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
                if (parent == null)
                    parent = LogicalTreeHelper.GetParent(current);
                current = parent;
            }
            return false;
        }

        private void UpdateAppearancePanelPlacement()
        {
            if (AppearancePanel == null || MyToolbar == null)
                return;
            double topOffset = MyToolbar.TranslatePoint(new Point(0, MyToolbar.ActualHeight), MainWindowGridTop).Y + 4;
            AppearancePanel.Margin = new Thickness(0, topOffset, 22, 0);
        }
        #endregion


    }

    // A workspace-scoped overlay; keeps the existing drawer state contract.
    public class RecommendationDrawer : ContentControl
    {
        public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(
            nameof(IsOpen), typeof(bool), typeof(RecommendationDrawer),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (d, e) => d.SetCurrentValue(VisibilityProperty, (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed)));

        public bool IsOpen
        {
            get => (bool)GetValue(IsOpenProperty);
            set => SetValue(IsOpenProperty, value);
        }

        public RecommendationDrawer()
        {
            Visibility = Visibility.Collapsed;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Focusable = false;
        }
    }
}
