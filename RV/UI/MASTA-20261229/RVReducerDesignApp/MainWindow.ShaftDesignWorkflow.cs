using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private const double ShaftPartsDefaultWidth = 190.0;
        private const double ShaftPartsMinWidth = 150.0;
        private const double ShaftPartsMaxWidth = 320.0;
        private const double ShaftPartsSplitterWidth = 5.0;
        private const double ShaftDetailsSplitterWidth = 5.0;
        private const double ShaftDetailsMinWidth = 240.0;
        private const double ShaftDesignViewportInset = 2.0;

        private double mShaftPartsLastWidth = ShaftPartsDefaultWidth;
        private double mShaftDetailsLastWidth;
        private bool mSyncingShaftPartsTree;
        private int mShaftDesignFitVersion;
        private CTANCrankShaft? mShaftAutomaticDiagramCrank;
        private ContentControl? mShaftAutomaticDiagramHost;

        private Grid? mShaftDesignInputRoot;
        private CTANScrollPage? mShaftDesignInputOuter;
        private CTANScrollPage? mShaftDiagramViewport;
        private CTANScrollPage? mShaftDetailsViewport;
        private Border? mShaftDetailsPane;
        private GridSplitter? mShaftDetailsSplitter;
        private ColumnDefinition? mShaftDiagramColumn;
        private ColumnDefinition? mShaftDetailsColumn;
        private ColumnDefinition? mShaftDetailsSplitterColumn;
        private CTANCrankShaft? mShaftDesignInputCrank;
        private CTANBasicContentPageObj? mShaftDesignInputDetailObject;
        private FrameworkElement? mShaftDesignInputDetailGrid;
        private readonly Dictionary<CTANBasicContentPageObj, TreeViewItem> mShaftPartsProxyByPage =
            new Dictionary<CTANBasicContentPageObj, TreeViewItem>(ReferenceEqualityComparer.Instance);

        private ShellNavigationObject? GetDefaultShellModuleObject(ShellNavigationModule? module)
        {
            if (module == null)
                return null;
            if (string.Equals(module.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                CTANCrankShaft? crank = mRVElementSet?.mCrankShaftSystem?.mCrankShaft;
                if (crank != null)
                {
                    ShellNavigationObject? crankObject = module.FindObject(crank);
                    if (crankObject != null)
                        return crankObject;
                }
            }
            return module.Objects.FirstOrDefault();
        }

        private bool IsShaftDesignModuleObject(CTANBasicContentPageObj? pageObj)
        {
            if (pageObj == null)
                return false;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null)
                return false;
            return ReferenceEquals(pageObj, system)
                || ShellNavigationCatalog.IsObjectInTreeSubtree(system.mTreeViewItem, pageObj);
        }

        internal CTANBasicContentPageObj? GetSelectedShaftTreePageObject()
        {
            if (mSelectedTreeItem != null && mSelectedTreeItem.IsSelected)
                return mSelectedPageObject;
            return null;
        }

        private bool TryGetCurrentCrankSupportBearing(
            CTANBasicContentPageObj? pageObj,
            out CTANBearing? bearing)
        {
            bearing = null;
            if (pageObj is not CTANBearing candidate || candidate is CTANSlewingBearing)
                return false;
            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            if (system?.mBearingList == null || !system.mBearingList.Contains(candidate))
                return false;
            if (ShaftAssemblyLinks.IsFixedMainModelPage(candidate, root))
                return false;
            if (candidate.mBelongedSet != null
                && root != null
                && !ReferenceEquals(candidate.mBelongedSet, root))
            {
                return false;
            }
            bearing = candidate;
            return true;
        }

        #region 曲轴部件树（真实对象代理）

        private void RebuildShaftPartsTree(ShellNavigationModule module, CTANBasicContentPageObj? selectedObject)
        {
            if (ShellShaftPartsTree == null || module == null)
                return;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null
                || !string.Equals(module.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                HideShaftDesignPartsTreeAndChrome();
                return;
            }
            ShowShaftDesignPartsChrome();
            RefreshShaftPartsTreeState(module, selectedObject);
        }

        private void ShowShaftDesignPartsChrome()
        {
            QueueNavigationExpansionRefresh();
            if (ShellShaftWorkflowBar != null)
                ShellShaftWorkflowBar.Visibility = Visibility.Visible;
            if (IsShaftAutomaticMode)
            {
                HideManualChrome();
                ShowShaftNavigationDuringRecommendation();
                return;
            }
            if (ShellShaftPartsHost != null)
                ShellShaftPartsHost.Visibility = Visibility.Visible;
            if (ShellShaftPartsSplitter != null) ShellShaftPartsSplitter.Visibility = Visibility.Collapsed;
            ShellShaftPartsColumn.MinWidth = 0;
            ShellShaftPartsColumn.MaxWidth = double.PositiveInfinity;
            ShellShaftPartsColumn.Width = new GridLength(0);
            ShellShaftPartsSplitterColumn.Width = new GridLength(0);
            HideLegacyShaftWorkflowControls();
            if (IsManualDesignWorkspaceActive)
            {
                if (ShellShaftLegacyPartsPanel != null)
                    ShellShaftLegacyPartsPanel.Visibility = Visibility.Collapsed;
                if (ShellShaftManualLeftPanel != null)
                    ShellShaftManualLeftPanel.Visibility = Visibility.Visible;
            }
        }

        private void HideShaftDesignPartsTreeAndChrome()
        {
            if (ShellShaftPartsColumn != null
                && ShellShaftPartsColumn.Width.IsAbsolute
                && ShellShaftPartsColumn.Width.Value >= ShaftPartsMinWidth)
            {
                mShaftPartsLastWidth = Math.Clamp(
                    ShellShaftPartsColumn.Width.Value,
                    ShaftPartsMinWidth,
                    ShaftPartsMaxWidth);
            }
            if (ShellShaftPartsTree != null)
            {
                mSyncingShaftPartsTree = true;
                try
                {
                    ShellShaftPartsTree.Items.Clear();
                }
                finally
                {
                    mSyncingShaftPartsTree = false;
                }
            }
            mShaftPartsProxyByPage.Clear();
            if (ShellShaftPartsHost != null)
                ShellShaftPartsHost.Visibility = Visibility.Collapsed;
            if (ShellShaftWorkflowBar != null)
                ShellShaftWorkflowBar.Visibility = Visibility.Collapsed;
            if (ShellShaftPartsSplitter != null)
                ShellShaftPartsSplitter.Visibility = Visibility.Collapsed;
            if (ShellShaftPartsColumn != null)
            {
                ShellShaftPartsColumn.MinWidth = 0;
                ShellShaftPartsColumn.MaxWidth = double.PositiveInfinity;
                ShellShaftPartsColumn.Width = new GridLength(0);
            }
            if (ShellShaftPartsSplitterColumn != null)
                ShellShaftPartsSplitterColumn.Width = new GridLength(0);
        }

        private void SyncShaftPartsTreeSelection(CTANBasicContentPageObj? selectedObject)
        {
            if (ShellShaftPartsTree == null
                || ShellShaftPartsHost == null
                || ShellShaftPartsHost.Visibility != Visibility.Visible)
            {
                return;
            }
            mSyncingShaftPartsTree = true;
            try
            {
                if (selectedObject != null
                    && mShaftPartsProxyByPage.TryGetValue(selectedObject, out TreeViewItem? proxy)
                    && proxy != null)
                {
                    ExpandShaftProxyPath(ShellShaftPartsTree.Items, proxy);
                    if (!proxy.IsSelected)
                        proxy.IsSelected = true;
                }
            }
            finally
            {
                mSyncingShaftPartsTree = false;
            }
        }

        private void ShellShaftPartsTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (mSyncingShaftPartsTree || mSyncingNavigation || !mShellNavigationInitialized || IsShaftAutomaticMode)
                return;
            if (e.NewValue is not TreeViewItem item)
            {
                return;
            }
            if (item.Tag is not ShellNavigationObject navigationObject)
            {
                if (item.Tag is string)
                    SyncShaftPartsTreeSelection(mSelectedPageObject);
                return;
            }
            if (ReferenceEquals(mSelectedPageObject, navigationObject.PageObject)
                && ReferenceEquals(mSelectedTreeItem, navigationObject.TreeItem)
                && navigationObject.TreeItem.IsSelected)
            {
                return;
            }
            SelectPageObject(navigationObject.PageObject, navigationObject.TreeItem, ensureInputTab: true);
        }

        private void ShellShaftPartsTree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            TreeViewItem? proxy = FindShaftPartsTreeItem(e.OriginalSource as DependencyObject);
            if (proxy?.Tag is not ShellNavigationObject navigationObject)
                return;
            if (!(ReferenceEquals(mSelectedPageObject, navigationObject.PageObject)
                  && ReferenceEquals(mSelectedTreeItem, navigationObject.TreeItem)
                  && navigationObject.TreeItem.IsSelected))
            {
                SelectPageObject(navigationObject.PageObject, navigationObject.TreeItem, ensureInputTab: false);
            }
            proxy.ContextMenu = ResolveShaftPartsContextMenu(navigationObject);
        }

        private TreeViewItem? FindShaftPartsTreeItem(DependencyObject? source)
        {
            DependencyObject? current = source;
            while (current != null)
            {
                if (current is TreeViewItem item)
                    return item;
                if (ReferenceEquals(current, ShellShaftPartsTree))
                    return null;
                current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return null;
        }

        private bool IsShellShaftPartsProxyTreeItem(DependencyObject? source)
        {
            if (source == null || ShellShaftPartsTree == null)
                return false;
            DependencyObject? current = source;
            while (current != null)
            {
                if (current is TreeViewItem item)
                {
                    if (item.Tag is not ShellNavigationObject navigationObject)
                        return false;
                    // 刚重建并挂入 Items 的代理节点尚未生成 VisualParent 时，
                    // IsSelected 触发的 Selected 仍会冒泡到窗口；以当前窗口的
                    // 代理登记表 + Tag.PageObject 精确引用确认它确为当前真代理。
                    if (navigationObject.PageObject is CTANBasicContentPageObj pageObject
                        && mShaftPartsProxyByPage.TryGetValue(pageObject, out TreeViewItem? registeredProxy)
                        && ReferenceEquals(registeredProxy, item))
                    {
                        return true;
                    }
                    DependencyObject? ancestor = item;
                    while (ancestor != null)
                    {
                        if (ReferenceEquals(ancestor, ShellShaftPartsTree))
                            return true;
                        ancestor = ancestor is Visual || ancestor is System.Windows.Media.Media3D.Visual3D
                            ? VisualTreeHelper.GetParent(ancestor)
                            : LogicalTreeHelper.GetParent(ancestor);
                    }
                    return false;
                }
                if (ReferenceEquals(current, ShellShaftPartsTree))
                    return false;
                current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }

        private ContextMenu? ResolveShaftPartsContextMenu(ShellNavigationObject navigationObject)
        {
            if (navigationObject == null)
                return null;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null)
                return null;
            // 仅真实曲轴支承轴承参数对象与曲轴系根对象使用支承操作菜单；
            // 摆线轮、针轮、滚针轴承等对象不继承该菜单。
            if (ReferenceEquals(navigationObject.PageObject, system)
                || (system.mBearingList != null
                    && system.mBearingList.Any(
                        bearing => ReferenceEquals(bearing, navigationObject.PageObject))))
            {
                return navigationObject.TreeItem.ContextMenu ?? system.mTreeViewItem.ContextMenu;
            }
            return navigationObject.TreeItem.ContextMenu;
        }

        private void ShellShaftPartsTree_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateShaftPartsTreeHeaderWidths();
        }

        private void UpdateShaftPartsTreeHeaderWidths()
        {
            if (ShellShaftPartsTree == null)
                return;
            double width = ShellShaftPartsTree.ActualWidth;
            if (!double.IsFinite(width) || width <= 20)
                width = ShaftPartsDefaultWidth;
            UpdateShaftPartsTreeHeaderWidths(ShellShaftPartsTree.Items, 0, width);
        }

        private static void UpdateShaftPartsTreeHeaderWidths(
            ItemCollection items,
            int depth,
            double treeWidth)
        {
            if (items == null)
                return;
            double available = treeWidth - 62.0 - depth * 16.0;
            if (available < 60.0)
                available = 60.0;
            foreach (object entry in items)
            {
                if (entry is not TreeViewItem item)
                    continue;
                if (item.Header is TextBlock header)
                    header.MaxWidth = available;
                UpdateShaftPartsTreeHeaderWidths(item.Items, depth + 1, treeWidth);
            }
        }

        #endregion

        #region 曲轴二维装配与参数输入工作区

        private bool TryShowShaftDesignInput(CTANBasicContentPageObj? pageObj, CTANScrollPage? outer)
        {
            if (pageObj == null || outer == null || outer.mPage == null)
                return false;
            if (!IsShaftDesignModuleObject(pageObj))
                return false;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            CTANCrankShaft? crank = system?.mCrankShaft;
            if (system == null || crank == null)
                return false;

            if (mShaftDesignInputRoot != null && !ReferenceEquals(mShaftDesignInputOuter, outer))
                ReleaseShaftDesignInput(mShaftDesignInputOuter);
            if (mShaftDesignInputRoot == null)
                CreateShaftDesignInputWorkspace(outer);
            if (mShaftDesignInputRoot == null)
                return false;

            if (!ReferenceEquals(outer.mPage.Content, mShaftDesignInputRoot))
            {
                DetachElementFromParent(mShaftDesignInputRoot);
                outer.mPage.Content = mShaftDesignInputRoot;
            }
            AttachShaftDesignDiagram(crank);
            UpdateShaftDesignDetailsForObject(pageObj);
            return true;
        }

        private void CreateShaftDesignInputWorkspace(CTANScrollPage outer)
        {
            if (outer?.mPage == null)
                return;

            var root = new Grid
            {
                Name = "ShellShaftDesignInputRoot",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                ClipToBounds = true
            };
            root.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
            var insetConverter = new ShaftDesignViewportInsetConverter(ShaftDesignViewportInset);
            root.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ViewportWidth")
                {
                    Source = outer,
                    Mode = BindingMode.OneWay,
                    Converter = insetConverter
                });
            root.SetBinding(
                FrameworkElement.HeightProperty,
                new Binding("ViewportHeight")
                {
                    Source = outer,
                    Mode = BindingMode.OneWay,
                    Converter = insetConverter
                });

            var diagramColumn = new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 160
            };
            var splitterColumn = new ColumnDefinition { Width = new GridLength(0) };
            var detailsColumn = new ColumnDefinition { Width = new GridLength(0), MinWidth = 0 };
            root.ColumnDefinitions.Add(diagramColumn);
            root.ColumnDefinitions.Add(splitterColumn);
            root.ColumnDefinitions.Add(detailsColumn);

            var diagramViewport = new CTANScrollPage
            {
                Name = "ShellShaftDiagramViewport",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            ConfigureShaftDiagramViewport(diagramViewport);
            diagramViewport.SizeChanged += ShellShaftDiagramViewport_SizeChanged;
            Grid.SetColumn(diagramViewport, 0);
            root.Children.Add(diagramViewport);

            var splitter = new GridSplitter
            {
                Name = "ShellShaftDetailsSplitter",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                ResizeDirection = GridResizeDirection.Columns,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                Visibility = Visibility.Collapsed
            };
            splitter.SetResourceReference(Control.BackgroundProperty, "ShellLineBrush");
            Grid.SetColumn(splitter, 1);
            root.Children.Add(splitter);

            var detailsBorder = new Border
            {
                Name = "ShellShaftDetailsPane",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                BorderThickness = new Thickness(1, 0, 0, 0),
                ClipToBounds = true,
                Visibility = Visibility.Collapsed
            };
            detailsBorder.SetResourceReference(Border.BackgroundProperty, "ShellDataIslandBrush");
            detailsBorder.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            detailsBorder.SetResourceReference(TextElement.ForegroundProperty, "ShellDataIslandInkBrush");
            detailsBorder.SetResourceReference(TextElement.FontSizeProperty, "ShellParamLabelFontSize");
            var detailsViewport = new CTANScrollPage
            {
                Name = "ShellShaftDetailsViewport",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            ConfigureShaftDetailsViewport(detailsViewport);
            detailsBorder.Child = detailsViewport;
            Grid.SetColumn(detailsBorder, 2);
            root.Children.Add(detailsBorder);

            mShaftDesignInputRoot = root;
            mShaftDesignInputOuter = outer;
            mShaftDiagramViewport = diagramViewport;
            mShaftDetailsViewport = detailsViewport;
            mShaftDetailsPane = detailsBorder;
            mShaftDetailsSplitter = splitter;
            mShaftDiagramColumn = diagramColumn;
            mShaftDetailsColumn = detailsColumn;
            mShaftDetailsSplitterColumn = splitterColumn;
        }

        private static void ConfigureShaftDiagramViewport(CTANScrollPage viewport)
        {
            if (viewport == null)
                return;
            viewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            viewport.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            viewport.Background = Brushes.Transparent;
            viewport.BorderBrush = Brushes.Transparent;
            viewport.BorderThickness = new Thickness(0);
            if (viewport.mFrameForPage != null)
            {
                Frame frame = viewport.mFrameForPage;
                frame.Background = Brushes.Transparent;
                frame.BorderBrush = Brushes.Transparent;
                frame.BorderThickness = new Thickness(0);
                frame.ClearValue(FrameworkElement.WidthProperty);
                frame.ClearValue(FrameworkElement.HeightProperty);
                frame.HorizontalAlignment = HorizontalAlignment.Stretch;
                frame.VerticalAlignment = VerticalAlignment.Stretch;
                frame.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                frame.VerticalContentAlignment = VerticalAlignment.Stretch;
                frame.NavigationUIVisibility = NavigationUIVisibility.Hidden;
            }
            if (viewport.mPage != null)
            {
                viewport.mPage.Background = Brushes.Transparent;
                viewport.mPage.HorizontalAlignment = HorizontalAlignment.Stretch;
                viewport.mPage.VerticalAlignment = VerticalAlignment.Stretch;
            }
        }

        private void ConfigureShaftDetailsViewport(CTANScrollPage viewport)
        {
            if (viewport == null)
                return;
            viewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            viewport.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            viewport.Background = Brushes.Transparent;
            viewport.BorderBrush = Brushes.Transparent;
            viewport.BorderThickness = new Thickness(0);
            ApplyShellWorkspaceScrollBarStyle(viewport);
            if (viewport.mFrameForPage != null)
            {
                Frame frame = viewport.mFrameForPage;
                frame.Background = Brushes.Transparent;
                frame.BorderBrush = Brushes.Transparent;
                frame.BorderThickness = new Thickness(0);
                frame.ClearValue(FrameworkElement.WidthProperty);
                frame.ClearValue(FrameworkElement.HeightProperty);
                frame.HorizontalAlignment = HorizontalAlignment.Stretch;
                frame.VerticalAlignment = VerticalAlignment.Stretch;
                frame.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                frame.VerticalContentAlignment = VerticalAlignment.Stretch;
                frame.NavigationUIVisibility = NavigationUIVisibility.Hidden;
            }
            if (viewport.mPage != null)
            {
                viewport.mPage.Background = Brushes.Transparent;
                viewport.mPage.HorizontalAlignment = HorizontalAlignment.Stretch;
                viewport.mPage.VerticalAlignment = VerticalAlignment.Stretch;
            }
        }

        private void AttachShaftDesignDiagram(CTANCrankShaft crank)
        {
            if (crank?.mInputPageGrid == null)
                return;
            if (IsShaftAutomaticMode && ShellAutomaticShaftPage?.LiveShaftDiagram != null)
            {
                EnsureShaftAutomaticDiagramMounted(crank, refreshDrawing: false);
                return;
            }
            AttachShaftDiagramToManualHost(crank);
        }

        private void AttachShaftDiagramToManualHost(CTANCrankShaft crank)
        {
            if (crank?.mInputPageGrid == null || mShaftDiagramViewport?.mPage == null)
                return;
            EnsureShaftPartLinkageSubscription();
            SyncShaftDiagramHighlight(mSelectedPageObject);
            if (ReferenceEquals(mShaftDesignInputCrank, crank)
                && ReferenceEquals(mShaftDiagramViewport.mPage.Content, crank.mInputPageGrid))
            {
                return;
            }

            DetachShaftDiagramContent();
            DetachShaftAutomaticDiagramContent();
            FrameworkElement diagramGrid = crank.mInputPageGrid;
            DetachElementFromParent(diagramGrid);
            ConfigureShaftDesignDiagram(diagramGrid, crank.mFrameForShaftDesignPage);
            mShaftDiagramViewport.mPage.Content = diagramGrid;
            mShaftDesignInputCrank = crank;
            crank.mShaftDesignPage?.SetAutomaticPreview(false);
            ScheduleShaftDesignFitAfterAttach(crank);
        }

        private static void ConfigureShaftDesignDiagram(FrameworkElement diagramGrid, Frame? frame)
        {
            diagramGrid.HorizontalAlignment = HorizontalAlignment.Stretch;
            diagramGrid.VerticalAlignment = VerticalAlignment.Stretch;
            if (frame == null)
                return;
            frame.Background = Brushes.Transparent;
            frame.BorderBrush = Brushes.Transparent;
            frame.BorderThickness = new Thickness(0);
            frame.HorizontalAlignment = HorizontalAlignment.Stretch;
            frame.VerticalAlignment = VerticalAlignment.Stretch;
            frame.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            frame.VerticalContentAlignment = VerticalAlignment.Stretch;
            frame.NavigationUIVisibility = NavigationUIVisibility.Hidden;
        }

        private void EnsureShaftAutomaticDiagramForCurrentRoot(bool refreshDrawing)
        {
            CTANCrankShaft? crank = mRVElementSet?.mCrankShaftSystem?.mCrankShaft;
            if (crank?.mInputPageGrid == null)
                return;
            EnsureShaftAutomaticDiagramMounted(crank, refreshDrawing);
        }

        private bool EnsureShaftAutomaticDiagramMounted(CTANCrankShaft? crank, bool refreshDrawing)
        {
            ContentControl? host = ShellAutomaticShaftPage?.LiveShaftDiagram;
            if (crank?.mInputPageGrid == null || host == null)
                return false;

            FrameworkElement diagramGrid = crank.mInputPageGrid;
            bool sameMount = ReferenceEquals(mShaftAutomaticDiagramCrank, crank)
                && ReferenceEquals(host.Content, diagramGrid);
            if (!sameMount)
            {
                CTANCrankShaft? previousCrank = mShaftAutomaticDiagramCrank;
                if (previousCrank != null && !ReferenceEquals(previousCrank, crank))
                    previousCrank.mShaftDesignPage?.SetAutomaticPreview(false);
                if (host.Content != null)
                {
                    UIElement? oldContent = host.Content as UIElement;
                    host.Content = null;
                    if (oldContent != null)
                        DetachElementFromParent(oldContent);
                }
                DetachShaftDiagramContent();
                DetachElementFromParent(diagramGrid);
                ConfigureShaftDesignDiagram(diagramGrid, crank.mFrameForShaftDesignPage);
                host.Content = diagramGrid;
                mShaftAutomaticDiagramCrank = crank;
                HookShaftAutomaticDiagramHost(host);
                refreshDrawing = true;
            }
            crank.mShaftDesignPage?.SetAutomaticPreview(true);
            SyncShaftDiagramHighlight(crank);
            if (refreshDrawing && crank.mShaftDesignPage != null)
            {
                crank.mShaftDesignPage.RefreshWorkspaceDrawing();
                ScheduleShaftAutomaticDiagramFit(crank);
            }
            return true;
        }

        private void HookShaftAutomaticDiagramHost(ContentControl host)
        {
            if (ReferenceEquals(mShaftAutomaticDiagramHost, host))
                return;
            if (mShaftAutomaticDiagramHost != null)
            {
                mShaftAutomaticDiagramHost.Loaded -= ShellAutomaticShaftDiagramHost_Loaded;
                mShaftAutomaticDiagramHost.SizeChanged -= ShellAutomaticShaftDiagramHost_SizeChanged;
            }
            mShaftAutomaticDiagramHost = host;
            host.Loaded += ShellAutomaticShaftDiagramHost_Loaded;
            host.SizeChanged += ShellAutomaticShaftDiagramHost_SizeChanged;
        }

        private void ShellAutomaticShaftDiagramHost_Loaded(object sender, RoutedEventArgs e)
        {
            if (!IsShaftAutomaticMode || mShaftAutomaticDiagramCrank == null)
                return;
            if (sender is not ContentControl host
                || !ReferenceEquals(host, mShaftAutomaticDiagramHost))
            {
                return;
            }
            ScheduleShaftAutomaticDiagramFit(mShaftAutomaticDiagramCrank);
        }

        private void ShellAutomaticShaftDiagramHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!IsShaftAutomaticMode || mShaftAutomaticDiagramCrank == null)
                return;
            if (sender is not ContentControl host
                || !ReferenceEquals(host, mShaftAutomaticDiagramHost))
            {
                return;
            }
            if (!(e.NewSize.Width > 0 && e.NewSize.Height > 0))
                return;
            if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) <= 1.0
                && Math.Abs(e.NewSize.Height - e.PreviousSize.Height) <= 1.0)
            {
                return;
            }
            ScheduleShaftAutomaticDiagramFit(mShaftAutomaticDiagramCrank);
        }

        private void ScheduleShaftAutomaticDiagramFit(CTANCrankShaft crank)
        {
            if (crank?.mInputPageGrid == null || crank.mShaftDesignPage == null)
                return;
            var root = mRVElementSet;
            ContentControl? host = ShellAutomaticShaftPage?.LiveShaftDiagram;
            if (host == null)
                return;
            int version = ++mShaftDesignFitVersion;
            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(() =>
                {
                    if (version != mShaftDesignFitVersion
                        || !IsShaftAutomaticMode
                        || !ReferenceEquals(mRVElementSet, root)
                        || !ReferenceEquals(mShaftAutomaticDiagramCrank, crank)
                        || !ReferenceEquals(ShellAutomaticShaftPage?.LiveShaftDiagram, host)
                        || !ReferenceEquals(host.Content, crank.mInputPageGrid)
                        || crank.mShaftDesignPage == null
                        || !crank.mShaftDesignPage.IsLoaded
                        || !host.IsLoaded
                        || !host.IsVisible
                        || host.ActualWidth <= 0
                        || host.ActualHeight <= 0)
                    {
                        return;
                    }
                    crank.mShaftDesignPage.FitViewToContent();
                }));
        }

        private void ScheduleShaftDesignFitAfterAttach(CTANCrankShaft crank)
        {
            Grid? root = mShaftDesignInputRoot;
            CTANScrollPage? outer = mShaftDesignInputOuter;
            CTANScrollPage? diagramViewport = mShaftDiagramViewport;
            if (crank?.mInputPageGrid == null
                || crank.mShaftDesignPage == null
                || root == null
                || outer == null
                || diagramViewport == null)
            {
                return;
            }
            int version = ++mShaftDesignFitVersion;
            Dispatcher.BeginInvoke(
                DispatcherPriority.ContextIdle,
                new Action(() =>
                {
                    if (version != mShaftDesignFitVersion
                        || mShaftDesignInputRoot == null
                        || !ReferenceEquals(mShaftDesignInputRoot, root)
                        || !ReferenceEquals(mShaftDesignInputOuter, outer)
                        || !ReferenceEquals(mShaftDiagramViewport, diagramViewport)
                        || !ReferenceEquals(mShaftDesignInputCrank, crank)
                        || !ReferenceEquals(diagramViewport.mPage?.Content, crank.mInputPageGrid)
                        || !ReferenceEquals(outer.mPage?.Content, root)
                        || !ReferenceEquals(mContentTab?.SelectedItem, mInputTab)
                        || !outer.IsVisible
                        || !crank.mShaftDesignPage.IsLoaded)
                    {
                        return;
                    }
                    crank.mShaftDesignPage.FitViewToContent();
                }));
        }

        private void ShellShaftDiagramViewport_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is not CTANScrollPage viewport
                || !ReferenceEquals(viewport, mShaftDiagramViewport)
                || mShaftDesignInputCrank == null)
            {
                return;
            }
            if (!(e.NewSize.Width > 0 && e.NewSize.Height > 0))
                return;
            if (Math.Abs(e.NewSize.Width - e.PreviousSize.Width) <= 1.0
                && Math.Abs(e.NewSize.Height - e.PreviousSize.Height) <= 1.0)
            {
                return;
            }
            ScheduleShaftDesignFitAfterAttach(mShaftDesignInputCrank);
        }

        private void DetachShaftDiagramContent()
        {
            if (mShaftDiagramViewport?.mPage != null)
            {
                UIElement? current = mShaftDiagramViewport.mPage.Content as UIElement;
                mShaftDiagramViewport.mPage.Content = null;
                if (current != null)
                    DetachElementFromParent(current);
            }
            mShaftDesignInputCrank = null;
        }

        private void DetachShaftAutomaticDiagramContent()
        {
            CTANCrankShaft? automaticCrank = mShaftAutomaticDiagramCrank;
            ContentControl? host = ShellAutomaticShaftPage?.LiveShaftDiagram;
            if (host != null)
            {
                UIElement? current = host.Content as UIElement;
                host.Content = null;
                if (current != null)
                    DetachElementFromParent(current);
            }
            mShaftAutomaticDiagramCrank = null;
            mShaftDesignFitVersion++;
            if (automaticCrank?.mShaftDesignPage != null)
                automaticCrank.mShaftDesignPage.SetAutomaticPreview(false);
            CTANCrankShaft? currentCrank = mRVElementSet?.mCrankShaftSystem?.mCrankShaft;
            if (currentCrank?.mShaftDesignPage != null
                && !ReferenceEquals(currentCrank, automaticCrank))
            {
                currentCrank.mShaftDesignPage.SetAutomaticPreview(false);
            }
        }

        private void RestoreShaftManualDiagramAfterAutomatic()
        {
            if (mShaftDesignInputRoot == null || mShaftDiagramViewport?.mPage == null)
                return;
            CTANCrankShaft? crank = mRVElementSet?.mCrankShaftSystem?.mCrankShaft;
            if (crank?.mInputPageGrid == null)
                return;
            AttachShaftDiagramToManualHost(crank);
        }

        private void UpdateShaftDesignDetailsForObject(CTANBasicContentPageObj? pageObj)
        {
            if (IsShaftAutomaticMode)
                return;
            if (mShaftDesignInputRoot == null
                || mShaftDetailsViewport == null
                || mShaftDetailsPane == null
                || mShaftDetailsColumn == null
                || mShaftDetailsSplitter == null
                || mShaftDetailsSplitterColumn == null)
            {
                return;
            }
            if (IsManualDesignWorkspaceActive)
            {
                EnsureManualWorkspaceActive();
                UpdateManualRightPaneCore();
                ApplyManualWorkflowDescription(pageObj);
                return;
            }
            mShaftDetailsViewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;

            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            FrameworkElement? desiredGrid = null;
            if (pageObj != null
                && IsShaftDesignModuleObject(pageObj)
                && !ReferenceEquals(pageObj, system)
                && !ReferenceEquals(pageObj, system?.mCrankShaft))
            {
                desiredGrid = pageObj.mInputPageGrid;
            }

            if (desiredGrid == null)
            {
                HideShaftDesignDetailsPane();
                return;
            }

            if (mShaftDetailsPane.Visibility != Visibility.Visible)
            {
                mShaftDetailsPane.Visibility = Visibility.Visible;
                mShaftDetailsSplitter.Visibility = Visibility.Visible;
                mShaftDetailsSplitterColumn.Width = new GridLength(ShaftDetailsSplitterWidth);
                double width = mShaftDetailsLastWidth > 0
                    ? mShaftDetailsLastWidth
                    : ComputeShaftDetailsDefaultWidth();
                double rootWidth = mShaftDesignInputRoot.ActualWidth;
                if (double.IsFinite(rootWidth) && rootWidth > 0 && width > rootWidth - ShaftDetailsMinWidth)
                    width = Math.Max(ShaftDetailsMinWidth, rootWidth - ShaftDetailsMinWidth);
                if (width < ShaftDetailsMinWidth)
                    width = ShaftDetailsMinWidth;
                mShaftDetailsColumn.MinWidth = ShaftDetailsMinWidth;
                mShaftDetailsColumn.Width = new GridLength(width);
            }

            if (ReferenceEquals(mShaftDesignInputDetailObject, pageObj)
                && ReferenceEquals(mShaftDesignInputDetailGrid, desiredGrid)
                && ReferenceEquals(mShaftDetailsViewport.mPage.Content, desiredGrid))
            {
                EnsureShaftDetailsNarrowLayout(pageObj, desiredGrid);
                return;
            }

            DetachShaftDetailsContent();
            DetachElementFromParent(desiredGrid);
            mShaftDetailsViewport.mPage.Content = desiredGrid;
            mShaftDesignInputDetailObject = pageObj;
            mShaftDesignInputDetailGrid = desiredGrid;
            EnsureShaftDetailsNarrowLayout(pageObj, desiredGrid);
        }

        private void HideShaftDesignDetailsPane()
        {
            if (mShaftDetailsColumn != null
                && mShaftDetailsColumn.Width.IsAbsolute
                && mShaftDetailsColumn.Width.Value >= ShaftDetailsMinWidth)
            {
                mShaftDetailsLastWidth = mShaftDetailsColumn.Width.Value;
            }
            DetachShaftDetailsContent();
            if (mShaftDetailsPane != null)
                mShaftDetailsPane.Visibility = Visibility.Collapsed;
            if (mShaftDetailsSplitter != null)
                mShaftDetailsSplitter.Visibility = Visibility.Collapsed;
            if (mShaftDetailsSplitterColumn != null)
                mShaftDetailsSplitterColumn.Width = new GridLength(0);
            if (mShaftDetailsColumn != null)
            {
                mShaftDetailsColumn.MinWidth = 0;
                mShaftDetailsColumn.Width = new GridLength(0);
            }
        }

        private void DetachShaftDetailsContent()
        {
            RestoreShaftDetailsNarrowLayout();
            if (mShaftDetailsViewport?.mPage != null)
            {
                UIElement? current = mShaftDetailsViewport.mPage.Content as UIElement;
                mShaftDetailsViewport.mPage.Content = null;
                if (current != null)
                    DetachElementFromParent(current);
            }
            mShaftDesignInputDetailObject = null;
            mShaftDesignInputDetailGrid = null;
        }

        private static double ComputeShaftDetailsDefaultWidth()
        {
            double scale = UiAppearanceManager.ScaleOf(UiAppearanceManager.Current.FontScale);
            double width = 390.0 * scale;
            return Math.Max(390.0, Math.Min(480.0, width));
        }

        private void ReleaseShaftDesignInput(CTANScrollPage? outer = null)
        {
            ReleaseManualWorkspaceForInputRelease();
            CTANScrollPage? workspaceOuter = outer ?? mShaftDesignInputOuter;
            Grid? root = mShaftDesignInputRoot;
            mShaftDesignFitVersion++;
            DetachShaftPartLinkageSubscription();
            if (mShaftDiagramViewport != null)
                mShaftDiagramViewport.SizeChanged -= ShellShaftDiagramViewport_SizeChanged;
            if (mShaftDetailsColumn != null
                && mShaftDetailsColumn.Width.IsAbsolute
                && mShaftDetailsColumn.Width.Value >= ShaftDetailsMinWidth)
            {
                mShaftDetailsLastWidth = mShaftDetailsColumn.Width.Value;
            }
            DetachShaftDetailsContent();
            DetachShaftDiagramContent();
            DetachShaftAutomaticDiagramContent();
            mShaftDesignInputRoot = null;
            mShaftDesignInputOuter = null;
            mShaftDiagramViewport = null;
            mShaftDetailsViewport = null;
            mShaftDetailsPane = null;
            mShaftDetailsSplitter = null;
            mShaftDiagramColumn = null;
            mShaftDetailsColumn = null;
            mShaftDetailsSplitterColumn = null;
            if (root != null)
            {
                if (workspaceOuter?.mPage != null
                    && ReferenceEquals(workspaceOuter.mPage.Content, root))
                {
                    workspaceOuter.mPage.Content = null;
                }
                root.Children.Clear();
                DetachElementFromParent(root);
            }
        }

        private void UpdateShaftDesignShellSelection(CTANBasicContentPageObj? pageObj)
        {
            if (IsShaftAutomaticMode)
            {
                CTANCrankShaft? crank = mRVElementSet?.mCrankShaftSystem?.mCrankShaft;
                if (crank != null)
                    SyncShaftDiagramHighlight(crank);
                return;
            }
            if (IsShaftDesignModuleObject(pageObj))
            {
                EnsureShaftPartLinkageSubscription();
                SyncShaftDiagramHighlight(pageObj);
            }
            UpdateShaftInputTabHeader(pageObj);
            UpdateShaftObjectDescription(pageObj);
            UpdateShaftUnmountButton(pageObj);
            if (mShaftDesignInputRoot == null)
                return;
            if (!IsShaftDesignModuleObject(pageObj))
            {
                ReleaseShaftDesignInput(mInputPage);
                return;
            }
            UpdateShaftDesignDetailsForObject(pageObj);
        }

        private void UpdateShaftObjectDescription(CTANBasicContentPageObj? pageObj)
        {
            if (IsShaftAutomaticMode)
                return;
            UpdateShaftSupportObjectDescription(pageObj);
            if (IsManualDesignWorkspaceActive)
                ApplyManualWorkflowDescription(pageObj);
        }

        private void UpdateShaftUnmountButton(CTANBasicContentPageObj? pageObj)
        {
            if (ShellShaftUnmountButton == null)
                return;
            if (IsShaftAutomaticMode || IsManualDesignWorkspaceActive)
            {
                ShellShaftUnmountButton.Visibility = Visibility.Collapsed;
                ShellShaftUnmountButton.IsEnabled = false;
                return;
            }
            if (!TryGetCurrentCrankSupportBearing(pageObj, out CTANBearing? bearing)
                || bearing == null)
            {
                ShellShaftUnmountButton.Visibility = Visibility.Collapsed;
                ShellShaftUnmountButton.IsEnabled = false;
                return;
            }
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            Shaft? currentShaft = system?.mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (bearing.IsShaftReserve)
            {
                ShellShaftUnmountButton.Visibility = Visibility.Collapsed;
                ShellShaftUnmountButton.IsEnabled = false;
                return;
            }
            bool assembled = ShaftAssemblyLinks.IsPageAssembledOnShaft(
                bearing,
                system,
                currentShaft,
                mRVElementSet);
            ShellShaftUnmountButton.Visibility = Visibility.Visible;
            ShellShaftUnmountButton.IsEnabled = assembled;
            ShellShaftUnmountButton.ToolTip = assembled
                ? "从二维装配中卸下所选支承并保留全部参数；之后可重新装配，永久删除请使用部件树曲轴系菜单"
                : "该支承已卸下，参数已保留，可直接重新装配";
        }

        private void UpdateShaftInputTabHeader(CTANBasicContentPageObj? pageObj)
        {
            if (mInputTab == null)
                return;
            string desired = IsShaftDesignModuleObject(pageObj) ? "装配与属性" : "参数输入";
            if (!string.Equals(mInputTab.Header?.ToString(), desired, StringComparison.Ordinal))
                mInputTab.Header = desired;
        }

        private bool SelectShaftCrank(bool ensureInputTab)
        {
            CTANCrankShaft? crank = mRVElementSet?.mCrankShaftSystem?.mCrankShaft;
            if (crank == null)
            {
                ShowShellStatusNotice("当前工程没有真实曲轴对象。");
                return false;
            }
            if (mCurrentShellModule != null
                && string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                ShellNavigationObject? navigationObject = mCurrentShellModule.FindObject(crank);
                if (navigationObject == null)
                {
                    mShellModules = ShellNavigationCatalog.BuildModules(mRVElementSet);
                    mCurrentShellModule = mShellModules.FirstOrDefault(
                        module => string.Equals(
                            module.Id,
                            ShellNavigationCatalog.ShaftModuleId,
                            StringComparison.Ordinal));
                    navigationObject = mCurrentShellModule?.FindObject(crank);
                }
                if (navigationObject != null)
                {
                    SelectPageObject(crank, navigationObject.TreeItem, ensureInputTab);
                    return true;
                }
            }
            ShellNavigationModule? opened = OpenShellModule(
                ShellNavigationCatalog.ShaftModuleId,
                preferredObject: crank,
                ensureInputTab: ensureInputTab);
            return opened != null && opened.FindObject(crank) != null;
        }

        private void ShellShaftDiagramButton_Click(object sender, RoutedEventArgs e)
        {
            SwitchShaftToManualMode(selectCrank: true);
        }

        private void ShellShaftNewBearingButton_Click(object sender, RoutedEventArgs e)
        {
            ExecuteShaftSupportContextAction();
        }

        private void ShellShaftUnmountButton_Click(object sender, RoutedEventArgs e)
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            CTANBasicContentPageObj? selectedObject = mSelectedPageObject;
            if (system == null
                || !TryGetCurrentCrankSupportBearing(selectedObject, out CTANBearing? bearing)
                || bearing == null)
            {
                ShowShellStatusNotice("当前选中的不是当前曲轴系的支承参数。");
                UpdateShaftUnmountButton(selectedObject);
                return;
            }
            Shaft? currentShaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (!ShaftAssemblyLinks.IsPageAssembledOnShaft(
                bearing,
                system,
                currentShaft,
                mRVElementSet))
            {
                ShowShellStatusNotice("所选支承已卸下，参数已保留，可直接重新装配。");
                UpdateShaftUnmountButton(selectedObject);
                return;
            }
            ContextMenu? menu = system.mTreeViewItem?.ContextMenu;
            if (menu == null)
            {
                ShowShellStatusNotice("未找到曲轴系支承菜单，无法卸下所选支承。");
                return;
            }
            MenuItem? unmountItem = null;
            foreach (object entry in menu.Items)
            {
                if (entry is MenuItem item
                    && string.Equals(item.Header?.ToString(), "卸下轴承（保留参数）", StringComparison.Ordinal))
                {
                    if (unmountItem != null)
                    {
                        ShowShellStatusNotice("曲轴系支承菜单存在多个“卸下轴承（保留参数）”项，未执行卸下。");
                        return;
                    }
                    unmountItem = item;
                }
            }
            if (unmountItem == null)
            {
                ShowShellStatusNotice("未找到曲轴系支承菜单中的“卸下轴承（保留参数）”入口。");
                return;
            }
            try
            {
                unmountItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, unmountItem));
            }
            catch (Exception ex)
            {
                ShowShellStatusNotice("卸下所选支承失败：" + ex.Message);
            }
        }

        private void ShellShaftRecommendButton_Click(object sender, RoutedEventArgs e)
        {
            EnterShaftAutoDesignFromEntry();
        }

        private void ShaftAutoDesignButton_Click(object sender, RoutedEventArgs e)
        {
            EnterShaftAutoDesignFromEntry();
        }

        private void ShellShaftCalculateButton_Click(object sender, RoutedEventArgs e)
        {
            if (!SelectShaftCrank(ensureInputTab: true))
                return;
            CalButton_Click(CalButton, new RoutedEventArgs());
        }

        private void ShellShaftResultButton_Click(object sender, RoutedEventArgs e)
        {
            if (!IsShaftModuleActive()) return;
            if (mOutputTab != null && !ReferenceEquals(mContentTab.SelectedItem, mOutputTab))
                mContentTab.SelectedItem = mOutputTab;
        }

        #endregion

        private sealed class ShaftDesignViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public ShaftDesignViewportInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double length
                    && !double.IsNaN(length)
                    && !double.IsInfinity(length)
                    && length > 0)
                {
                    return Math.Max(0d, length - mInset);
                }
                return 0d;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }
    }
}
