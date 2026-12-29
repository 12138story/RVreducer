using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Navigation;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private const double Shaft3DViewportInset = 2.0;

        private CTANGirderPage? mShaftModelChangedSource;
        private Grid? mShaft3DWorkspaceRoot;
        private Grid? mShaft3DHostSlot;
        private Border? mShaft3DViewportHost;
        private Border? mShaft3DEmptyState;
        private CTANCrankShaft? mShaft3DActivePage;
        private CTANCrankShaft? mAttachedShaft3DPage;
        private bool mShaftWorkspaceDisposed;

        /// <summary>
        /// 主窗口曲轴 3D 与当前项目曲轴设计页生命周期的集中桥接入口。
        /// 仅在真实 CTANCrankShaft 页选中“曲轴3D”时显示，并在离开时显式释放原生资源。
        /// </summary>
        private void InitializeShaftWorkspaceBridge()
        {
            mShaftWorkspaceDisposed = false;
            EnsureShaftModelSubscription();
        }

        private void EnsureShaftModelSubscription()
        {
            if (mShaftWorkspaceDisposed)
                return;
            CTANGirderPage? source = mRVElementSet?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage;
            if (ReferenceEquals(mShaftModelChangedSource, source))
                return;
            AttachShaftModelSubscription(mRVElementSet);
        }

        private void AttachShaftModelSubscription(CTANRVSet? root)
        {
            if (mShaftWorkspaceDisposed)
                return;
            DetachShaftModelSubscription();
            CTANGirderPage? source = root?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage;
            if (source == null)
                return;
            source.ModelChanged += MainWindow_ShaftModelChanged;
            mShaftModelChangedSource = source;
        }

        private void DetachShaftModelSubscription()
        {
            CTANGirderPage? source = mShaftModelChangedSource;
            mShaftModelChangedSource = null;
            if (source == null)
                return;
            try
            {
                source.ModelChanged -= MainWindow_ShaftModelChanged;
            }
            catch
            {
                // 旧工程根已释放时忽略解除订阅异常，避免影响切换/关闭流程。
            }
        }

        private void MainWindow_ShaftModelChanged(object? sender, EventArgs e)
        {
            if (mShaftWorkspaceDisposed)
                return;
            if (sender is not CTANGirderPage designPage)
                return;
            if (!ReferenceEquals(designPage, mShaftModelChangedSource))
                return;

            MarkProjectModelChanged();
            bool crankFreshnessChanged = false;
            try
            {
                crankFreshnessChanged = mCalculationFreshness?.SyncCrankShaftModel() ?? false;
            }
            catch
            {
                // 曲轴计算状态同步失败不应中断轴模型修改后的导航/界面刷新。
            }

            try
            {
                if (mShellNavigationInitialized && mCurrentShellModule != null)
                    RefreshCurrentShellModuleObjects();
            }
            catch
            {
                // 模型修改后的导航芯片刷新失败不应中断曲面页自身操作。
            }

            RefreshVisibleShaft3DView(designPage);
            if (!crankFreshnessChanged)
                RefreshCalculationFreshnessDisplay();
        }

        private void NotifyShaftWorkspaceRestored(CTANGirderPage? designPage)
        {
            if (designPage == null)
                return;
            CTANCrankShaft? crank = designPage.ParentCrankShaft;
            if (crank == null || !IsShaft3DViewCurrentlyVisibleFor(crank))
                return;
            ShowShaft3DWorkspace(crank, m3DPage);
        }

        private void PrepareShaft3DTabForPage(CTANBasicContentPageObj? pageObj)
        {
            if (m3DTab == null || mContentTab == null)
                return;

            bool eligible = pageObj is CTANCrankShaft;
            if (eligible)
            {
                m3DTab.Visibility = Visibility.Visible;
                if (!ReferenceEquals(mContentTab.SelectedItem, m3DTab))
                {
                    ReleaseActiveShaft3DView(
                        releaseNative: true,
                        cancelWorkspaceDrawing: true,
                        clearHostContent: true);
                }
                return;
            }

            m3DTab.Visibility = Visibility.Collapsed;
            bool was3DSelected = ReferenceEquals(mContentTab.SelectedItem, m3DTab);
            if (was3DSelected)
            {
                bool previousGuard = mInShellSelection;
                mInShellSelection = true;
                try
                {
                    if (mInputTab != null)
                        mContentTab.SelectedItem = mInputTab;
                }
                finally
                {
                    mInShellSelection = previousGuard;
                }
            }
            ReleaseActiveShaft3DView(
                releaseNative: true,
                cancelWorkspaceDrawing: true,
                clearHostContent: true);
        }

        private void EnforceInitialShellTabState()
        {
            if (mContentTab == null)
                return;
            PrepareShaft3DTabForPage(mSelectedPageObject);
            TabItem? selectedTab = mContentTab.SelectedItem as TabItem;
            if (selectedTab != null && selectedTab.Visibility == Visibility.Visible)
                return;
            bool previousGuard = mInShellSelection;
            mInShellSelection = true;
            try
            {
                if (mInputTab != null)
                    mContentTab.SelectedItem = mInputTab;
            }
            finally
            {
                mInShellSelection = previousGuard;
            }
        }

        private void ShowShaft3DWorkspace(CTANCrankShaft crank, CTANScrollPage viewport)
        {
            if (crank == null || viewport == null)
                return;
            EnsureShaft3DWorkspaceShell();
            ConfigureShaft3DViewport(viewport);

            if ((mShaft3DActivePage != null && !ReferenceEquals(mShaft3DActivePage, crank))
                || (mAttachedShaft3DPage != null && !ReferenceEquals(mAttachedShaft3DPage, crank)))
            {
                ReleaseActiveShaft3DView(
                    releaseNative: true,
                    cancelWorkspaceDrawing: true,
                    clearHostContent: false);
            }

            if (m3DPage?.mPage != null && !ReferenceEquals(m3DPage.mPage.Content, mShaft3DWorkspaceRoot))
                m3DPage.mPage.Content = mShaft3DWorkspaceRoot;

            mShaft3DActivePage = crank;
            m3DTab.Visibility = Visibility.Visible;

            Shaft? shaft = crank.mShaftDesignPage?.currentShaft;
            List<DrawAxisDimension>? sections = ResolveShaft3DSections(shaft);
            if (sections == null || sections.Count == 0)
            {
                ReleaseShaft3DPageResources(crank);
                if (mAttachedShaft3DPage != null)
                {
                    CTANCrankShaft attached = mAttachedShaft3DPage;
                    mAttachedShaft3DPage = null;
                    if (!ReferenceEquals(attached, crank))
                    {
                        ReleaseShaft3DPageResources(attached);
                        attached.mShaftDesignPage?.CancelScheduledWorkspaceDrawing();
                    }
                    DetachShaft3DPageGrid(attached);
                }
                if (crank.m3DPageGrid != null)
                    crank.m3DPageGrid.Visibility = Visibility.Collapsed;
                if (mShaft3DHostSlot != null)
                    mShaft3DHostSlot.Children.Clear();
                ShowShaft3DEmptyState();
                return;
            }

            Test3DPage testPage = crank.m3DTestPage;
            bool alreadyAttached = ReferenceEquals(mAttachedShaft3DPage, crank)
                && mShaft3DHostSlot != null
                && crank.m3DPageGrid != null
                && mShaft3DHostSlot.Children.Contains(crank.m3DPageGrid);

            if (!alreadyAttached)
            {
                if (mAttachedShaft3DPage != null)
                {
                    CTANCrankShaft previous = mAttachedShaft3DPage;
                    mAttachedShaft3DPage = null;
                    ReleaseShaft3DPageResources(previous);
                    previous.mShaftDesignPage?.CancelScheduledWorkspaceDrawing();
                    DetachShaft3DPageGrid(previous);
                }
                if (mShaft3DHostSlot != null)
                    mShaft3DHostSlot.Children.Clear();

                // 每次进入都从 currentShaft.AxisSections 取当前真实轴段的既有 15 参数，
                // 不使用任何演示轴段；仅当绘制段为空时才复用既有拆分方法补齐。
                testPage.AxisDimensions = sections;
                AttachShaft3DPageGrid(crank);
                mAttachedShaft3DPage = crank;
                testPage.InitializeVtk();
                testPage.UpdateModelButton_Click();
            }
            else
            {
                testPage.AxisDimensions = sections;
                testPage.InitializeVtk();
                testPage.UpdateModelButton_Click();
            }
        }

        private static List<DrawAxisDimension>? ResolveShaft3DSections(Shaft? shaft)
        {
            if (shaft == null)
                return null;
            if (shaft.AxisSections == null)
                shaft.AxisSections = new List<DrawAxisDimension>();
            List<DrawAxisDimension> sections = shaft.AxisSections;
            if (sections.Count == 0
                && shaft.OriginalAxisSections != null
                && shaft.OriginalAxisSections.Count > 0)
            {
                // 仅复用既有拆分实现，不改变几何公式。
                shaft.RecalculateAxisSectionsFromCycloidWheels();
                sections = shaft.AxisSections;
            }
            return sections;
        }

        private static void CancelShaftWorkspaceDrawingDelayForPage(CTANBasicContentPageObj? pageObj)
        {
            CTANGirderPage? designPage = pageObj switch
            {
                CTANCrankShaft crank => crank.mShaftDesignPage,
                CTANCrankShaftSystem system => system.mCrankShaft?.mShaftDesignPage,
                _ => null
            };
            if (designPage == null)
                return;
            try
            {
                designPage.CancelScheduledWorkspaceDrawing();
            }
            catch
            {
                // 取消旧绘图延迟失败不应阻断页面切换。
            }
        }

        private void RefreshVisibleShaft3DView(CTANGirderPage designPage)
        {
            CTANCrankShaft? crank = designPage.ParentCrankShaft;
            if (crank == null || !IsShaft3DViewCurrentlyVisibleFor(crank))
                return;
            ShowShaft3DWorkspace(crank, m3DPage);
        }

        private bool IsShaft3DViewCurrentlyVisibleFor(CTANCrankShaft? crank)
        {
            return crank != null
                && !mShaftWorkspaceDisposed
                && mContentTab != null
                && m3DTab != null
                && ReferenceEquals(mContentTab.SelectedItem, m3DTab)
                && m3DTab.Visibility == Visibility.Visible
                && ReferenceEquals(mSelectedPageObject, crank)
                && ReferenceEquals(mShaft3DActivePage, crank);
        }

        private void EnsureShaft3DWorkspaceShell()
        {
            if (mShaft3DWorkspaceRoot != null)
                return;

            var root = new Grid
            {
                Name = "Shaft3DWorkspaceRoot",
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            var viewportHost = new Border
            {
                Name = "Shaft3DViewportHost",
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            viewportHost.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding(nameof(System.Windows.Controls.ScrollViewer.ViewportWidth))
                {
                    Source = m3DPage,
                    Mode = BindingMode.OneWay,
                    Converter = new Shaft3DViewportInsetConverter(Shaft3DViewportInset)
                });
            viewportHost.SetBinding(
                FrameworkElement.HeightProperty,
                new Binding(nameof(System.Windows.Controls.ScrollViewer.ViewportHeight))
                {
                    Source = m3DPage,
                    Mode = BindingMode.OneWay,
                    Converter = new Shaft3DViewportInsetConverter(Shaft3DViewportInset)
                });

            var hostSlot = new Grid
            {
                Name = "Shaft3DHostSlot",
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            viewportHost.Child = hostSlot;
            root.Children.Add(viewportHost);

            mShaft3DWorkspaceRoot = root;
            mShaft3DViewportHost = viewportHost;
            mShaft3DHostSlot = hostSlot;
            mShaft3DEmptyState = BuildShaft3DEmptyState();
        }

        private Border BuildShaft3DEmptyState()
        {
            var panel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 460
            };
            var title = new TextBlock
            {
                Text = "尚无曲轴模型",
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            title.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            title.SetResourceReference(TextBlock.ForegroundProperty, "ShellNavTitleBrush");

            var description = new TextBlock
            {
                Text = "当前工程没有可显示的曲轴轴段。请先在“参数输入”中插入轴段，或执行轴推荐后再查看曲轴 3D。",
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            description.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            description.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");

            panel.Children.Add(title);
            panel.Children.Add(description);

            return new Border
            {
                Name = "Shaft3DEmptyState",
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = panel
            };
        }

        private void ShowShaft3DEmptyState()
        {
            EnsureShaft3DWorkspaceShell();
            if (mShaft3DHostSlot == null || mShaft3DEmptyState == null)
                return;
            if (!mShaft3DHostSlot.Children.Contains(mShaft3DEmptyState))
            {
                mShaft3DHostSlot.Children.Clear();
                mShaft3DHostSlot.Children.Add(mShaft3DEmptyState);
            }
        }

        private void ConfigureShaft3DViewport(CTANScrollPage viewport)
        {
            if (viewport == null)
                return;
            viewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            viewport.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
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
                frame.NavigationUIVisibility = NavigationUIVisibility.Hidden;
            }
            if (viewport.mPage != null)
                viewport.mPage.Background = Brushes.Transparent;
        }

        private void AttachShaft3DPageGrid(CTANCrankShaft crank)
        {
            if (crank == null || mShaft3DHostSlot == null || crank.m3DPageGrid == null)
                return;
            Grid grid = crank.m3DPageGrid;
            DetachElementFromParent(grid);
            grid.Visibility = Visibility.Visible;
            grid.HorizontalAlignment = HorizontalAlignment.Stretch;
            grid.VerticalAlignment = VerticalAlignment.Stretch;
            if (grid.Background == null)
                grid.Background = Brushes.Transparent;

            Frame frame = crank.mFrameForPage;
            if (frame != null)
            {
                frame.Background = Brushes.Transparent;
                frame.BorderBrush = Brushes.Transparent;
                frame.BorderThickness = new Thickness(0);
                frame.HorizontalAlignment = HorizontalAlignment.Stretch;
                frame.VerticalAlignment = VerticalAlignment.Stretch;
                frame.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                frame.VerticalContentAlignment = VerticalAlignment.Stretch;
                frame.NavigationUIVisibility = NavigationUIVisibility.Hidden;
            }

            mShaft3DHostSlot.Children.Clear();
            mShaft3DHostSlot.Children.Add(grid);
        }

        private void DetachShaft3DPageGrid(CTANCrankShaft crank)
        {
            if (crank?.m3DPageGrid == null)
                return;
            if (mShaft3DHostSlot != null && mShaft3DHostSlot.Children.Contains(crank.m3DPageGrid))
                mShaft3DHostSlot.Children.Remove(crank.m3DPageGrid);
            else
                DetachElementFromParent(crank.m3DPageGrid);
            crank.m3DPageGrid.Visibility = Visibility.Collapsed;
        }

        private static void ReleaseShaft3DPageResources(CTANCrankShaft? crank)
        {
            Test3DPage? testPage = crank?.m3DTestPage;
            if (testPage == null)
                return;
            try
            {
                testPage.AxisDimensions = null;
                testPage.ReleaseResources();
            }
            catch
            {
                // 释放入口必须可重入且不能阻断切页/工程切换/关闭。
            }
        }

        private void ReleaseActiveShaft3DView(
            bool releaseNative,
            bool cancelWorkspaceDrawing,
            bool clearHostContent)
        {
            CTANCrankShaft? active = mShaft3DActivePage;
            CTANCrankShaft? attached = mAttachedShaft3DPage;
            mShaft3DActivePage = null;
            mAttachedShaft3DPage = null;

            if (releaseNative)
            {
                if (attached != null)
                    ReleaseShaft3DPageResources(attached);
                if (active != null && !ReferenceEquals(active, attached))
                    ReleaseShaft3DPageResources(active);
            }
            if (cancelWorkspaceDrawing)
            {
                if (active?.mShaftDesignPage != null)
                {
                    try { active.mShaftDesignPage.CancelScheduledWorkspaceDrawing(); }
                    catch { }
                }
                if (attached != null && !ReferenceEquals(attached, active) && attached.mShaftDesignPage != null)
                {
                    try { attached.mShaftDesignPage.CancelScheduledWorkspaceDrawing(); }
                    catch { }
                }
            }
            if (attached != null)
                DetachShaft3DPageGrid(attached);
            if (mShaft3DHostSlot != null)
                mShaft3DHostSlot.Children.Clear();
            if (clearHostContent
                && m3DPage?.mPage != null
                && ReferenceEquals(m3DPage.mPage.Content, mShaft3DWorkspaceRoot))
            {
                m3DPage.mPage.Content = null;
            }
        }

        private void ReleaseShaft3DWorkspaceForRoot(CTANRVSet? root, bool cancelWorkspaceDrawing)
        {
            if (root == null)
                return;
            CTANCrankShaft? crank = null;
            try
            {
                crank = root.mCrankShaftSystem?.mCrankShaft;
                if (cancelWorkspaceDrawing)
                    crank?.mShaftDesignPage?.CancelScheduledWorkspaceDrawing();
            }
            catch
            {
                // 根对象可能已处于释放/回退过程。
            }
            if (crank == null)
                return;
            if (ReferenceEquals(crank, mShaft3DActivePage) || ReferenceEquals(crank, mAttachedShaft3DPage))
            {
                ReleaseActiveShaft3DView(
                    releaseNative: true,
                    cancelWorkspaceDrawing: cancelWorkspaceDrawing,
                    clearHostContent: true);
            }
            else
            {
                ReleaseShaft3DPageResources(crank);
            }
        }

        private void PrepareShaftWorkspaceForProjectSwap(CTANRVSet? previousRoot)
        {
            DetachShaftModelSubscription();
            if (previousRoot != null)
                ReleaseShaft3DWorkspaceForRoot(previousRoot, cancelWorkspaceDrawing: true);
            if (mShaft3DActivePage != null || mAttachedShaft3DPage != null)
            {
                ReleaseActiveShaft3DView(
                    releaseNative: true,
                    cancelWorkspaceDrawing: true,
                    clearHostContent: false);
            }
        }

        private void ReleaseShaftWorkspaceForUnload()
        {
            DetachShaftModelSubscription();
            ReleaseActiveShaft3DView(
                releaseNative: true,
                cancelWorkspaceDrawing: true,
                clearHostContent: true);
            ReleaseShaft3DWorkspaceForRoot(mRVElementSet, cancelWorkspaceDrawing: true);
            if (mActiveRuntime != null && !ReferenceEquals(mActiveRuntime.Root, mRVElementSet))
                ReleaseShaft3DWorkspaceForRoot(mActiveRuntime.Root, cancelWorkspaceDrawing: true);
        }

        private void DisposeShaftWorkspaceBridge()
        {
            mShaftWorkspaceDisposed = true;
            ReleaseShaftWorkspaceForUnload();
            if (mShaft3DHostSlot != null)
                mShaft3DHostSlot.Children.Clear();
            if (m3DPage?.mPage != null && ReferenceEquals(m3DPage.mPage.Content, mShaft3DWorkspaceRoot))
                m3DPage.mPage.Content = null;
        }

        private sealed class Shaft3DViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public Shaft3DViewportInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double length && !double.IsNaN(length) && !double.IsInfinity(length) && length > 0)
                    return Math.Max(0, length - mInset);
                return 0d;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }
    }
}
