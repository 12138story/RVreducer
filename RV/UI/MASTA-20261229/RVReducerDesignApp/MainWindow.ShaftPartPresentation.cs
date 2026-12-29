using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private CTANGirderPage? mShaftPartLinkageSource;
        private bool mSyncingShaftPartLinkage;

        private CTANBasicContentPageObj? mShaftDetailsAdaptedObject;
        private FrameworkElement? mShaftDetailsAdaptedGrid;
        private bool mShaftDetailsHorizontalScrollOverridden;
        private ScrollBarVisibility mShaftDetailsPreviousHorizontalScroll;
        private readonly List<ShaftDetailsBindingOverride> mShaftDetailsBindingOverrides =
            new List<ShaftDetailsBindingOverride>();

        #region 曲轴部件树与二维图元精确联动（M07）

        private void EnsureShaftPartLinkageSubscription()
        {
            if (mShaftWorkspaceDisposed)
            {
                DetachShaftPartLinkageSubscription();
                return;
            }
            CTANGirderPage? source = mRVElementSet?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage;
            if (ReferenceEquals(mShaftPartLinkageSource, source))
                return;
            AttachShaftPartLinkageSubscription(source);
        }

        private void AttachShaftPartLinkageSubscription(CTANGirderPage? source)
        {
            DetachShaftPartLinkageSubscription();
            if (source == null)
                return;
            try
            {
                source.ShaftPartPicked += ShaftDesignPage_ShaftPartPicked;
                mShaftPartLinkageSource = source;
            }
            catch
            {
                mShaftPartLinkageSource = null;
            }
        }

        private void DetachShaftPartLinkageSubscription()
        {
            CTANGirderPage? source = mShaftPartLinkageSource;
            mShaftPartLinkageSource = null;
            if (source == null)
                return;
            try
            {
                source.ShaftPartPicked -= ShaftDesignPage_ShaftPartPicked;
            }
            catch
            {
                // 旧工程根已释放时忽略解除订阅异常，避免影响切换/关闭流程。
            }
            try
            {
                source.HighlightShaftPage(null);
            }
            catch
            {
                // 清除旧图元高亮失败不应阻断页面释放。
            }
        }

        private void ShaftDesignPage_ShaftPartPicked(CTANBasicContentPageObj page)
        {
            if (mSyncingShaftPartLinkage || page == null)
                return;
            CTANGirderPage? source = mShaftPartLinkageSource;
            if (source == null
                || !ReferenceEquals(
                    source,
                    mRVElementSet?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage))
            {
                return;
            }
            if (!mShellNavigationInitialized
                || mCurrentShellModule == null
                || !string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                return;
            }
            if (!TryResolveShaftPartTreeTarget(
                    page,
                    out CTANBasicContentPageObj? target,
                    out TreeViewItem? treeItem)
                || target == null
                || treeItem == null)
            {
                return;
            }
            if (ReferenceEquals(mSelectedPageObject, target)
                && ReferenceEquals(mSelectedTreeItem, treeItem)
                && treeItem.IsSelected)
            {
                return;
            }
            mSyncingShaftPartLinkage = true;
            try
            {
                SelectPageObject(target, treeItem, ensureInputTab: false);
            }
            finally
            {
                mSyncingShaftPartLinkage = false;
            }
        }

        private bool TryResolveShaftPartTreeTarget(
            CTANBasicContentPageObj? pickedPage,
            out CTANBasicContentPageObj? targetPage,
            out TreeViewItem? targetTreeItem)
        {
            targetPage = null;
            targetTreeItem = null;
            if (pickedPage == null
                || mCurrentShellModule == null
                || !string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                return false;
            }

            IReadOnlyList<ShellNavigationObject> objects = mCurrentShellModule.Objects;
            foreach (ShellNavigationObject navigationObject in objects)
            {
                if (navigationObject?.PageObject != null
                    && ReferenceEquals(navigationObject.PageObject, pickedPage))
                {
                    targetPage = navigationObject.PageObject;
                    targetTreeItem = navigationObject.TreeItem;
                    return targetPage != null && targetTreeItem != null;
                }
            }

            if (pickedPage.mInputPageGrid != null && pickedPage.mDataStorageDict != null)
            {
                ShellNavigationObject? uniqueBySource = null;
                int sourceMatchCount = 0;
                foreach (ShellNavigationObject navigationObject in objects)
                {
                    CTANBasicContentPageObj? candidate = navigationObject?.PageObject;
                    if (candidate == null || ReferenceEquals(candidate, pickedPage))
                        continue;
                    if (!ReferenceEquals(candidate.mInputPageGrid, pickedPage.mInputPageGrid))
                        continue;
                    if (!ReferenceEquals(candidate.mDataStorageDict, pickedPage.mDataStorageDict))
                        continue;
                    uniqueBySource = navigationObject;
                    sourceMatchCount++;
                }
                if (sourceMatchCount == 1 && uniqueBySource != null)
                {
                    targetPage = uniqueBySource.PageObject;
                    targetTreeItem = uniqueBySource.TreeItem;
                    return targetPage != null && targetTreeItem != null;
                }
            }

            object? pickedGraphic = ShaftAssemblyLinks.GetCanvasGraphic(pickedPage);
            if (pickedGraphic != null)
            {
                ShellNavigationObject? uniqueByGraphic = null;
                int graphicMatchCount = 0;
                foreach (ShellNavigationObject navigationObject in objects)
                {
                    CTANBasicContentPageObj? candidate = navigationObject?.PageObject;
                    if (candidate == null || ReferenceEquals(candidate, pickedPage))
                        continue;
                    object? candidateGraphic = ShaftAssemblyLinks.GetCanvasGraphic(candidate);
                    if (candidateGraphic == null || !ReferenceEquals(candidateGraphic, pickedGraphic))
                        continue;
                    uniqueByGraphic = navigationObject;
                    graphicMatchCount++;
                }
                if (graphicMatchCount == 1 && uniqueByGraphic != null)
                {
                    targetPage = uniqueByGraphic.PageObject;
                    targetTreeItem = uniqueByGraphic.TreeItem;
                    return targetPage != null && targetTreeItem != null;
                }
            }
            return false;
        }

        private void SyncShaftDiagramHighlight(CTANBasicContentPageObj? pageObject)
        {
            if (mSyncingShaftPartLinkage)
                return;
            CTANGirderPage? source = mShaftPartLinkageSource;
            if (source == null)
                return;

            CTANBasicContentPageObj? target = null;
            if (pageObject != null
                && IsShaftDesignModuleObject(pageObject)
                && !IsShaftAssemblyOverview(pageObject)
                && IsShaftPageAssembledOnShaft(pageObject))
            {
                target = pageObject;
            }

            mSyncingShaftPartLinkage = true;
            try
            {
                source.HighlightShaftPage(target);
            }
            catch
            {
                // 图元高亮是显示联动，不应中断部件选择。
            }
            finally
            {
                mSyncingShaftPartLinkage = false;
            }
        }

        private bool IsShaftAssemblyOverview(CTANBasicContentPageObj? pageObject)
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            return pageObject != null
                && (ReferenceEquals(pageObject, system)
                    || ReferenceEquals(pageObject, system?.mCrankShaft));
        }

        private bool IsShaftPageAssembledOnShaft(CTANBasicContentPageObj? pageObject)
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null || pageObject == null)
                return false;
            Shaft? currentShaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
            return ShaftAssemblyLinks.IsPageAssembledOnShaft(
                pageObject,
                system,
                currentShaft,
                mRVElementSet);
        }

        #endregion

        #region 部件选择/参数变化后的对象说明警告优先显示（M02）

        private static string GetShaftBearingCompatibilityWarning(CTANBasicContentPageObj? pageObject)
        {
            if (pageObject == null)
                return string.Empty;
            try
            {
                return ShaftBearingCompatibility.GetWarning(pageObject) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private string BuildPrioritizedObjectDescription(
            CTANBasicContentPageObj? pageObject,
            string? baseDescription)
        {
            string warning = GetShaftBearingCompatibilityWarning(pageObject);
            if (!string.IsNullOrWhiteSpace(warning))
                return warning;
            return baseDescription ?? string.Empty;
        }

        private void RefreshSelectedShellObjectDescription()
        {
            CTANBasicContentPageObj? pageObject = GetCurrentSelectedPageObject();
            if (IsShaftDesignModuleObject(pageObject))
            {
                UpdateShaftObjectDescription(pageObject);
                return;
            }
            if (ShellObjectDescriptionText == null)
                return;
            ShellCalculationRoute route = ShellCalculationRoutes.Resolve(mRVElementSet, pageObject);
            ShellObjectDescriptionText.Text = BuildPrioritizedObjectDescription(
                pageObject,
                BuildShellObjectDescription(pageObject, route));
        }

        #endregion

        #region 曲轴二维工作区右侧窄栏卡片重排（M06）

        private void EnsureShaftDetailsNarrowLayout(
            CTANBasicContentPageObj? pageObject,
            FrameworkElement? grid)
        {
            if (mShaftDetailsAdaptedObject != null
                && ReferenceEquals(mShaftDetailsAdaptedObject, pageObject)
                && ReferenceEquals(mShaftDetailsAdaptedGrid, grid))
            {
                return;
            }
            RestoreShaftDetailsNarrowLayout();
            if (grid == null || mShaftDetailsViewport == null)
                return;

            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(grid);
            bool adaptedWidth = false;
            while (queue.Count > 0)
            {
                DependencyObject node = queue.Dequeue();
                if (!visited.Add(node))
                    continue;

                if (node is FrameworkElement element)
                {
                    if (TryRedirectViewportBinding(element, FrameworkElement.WidthProperty))
                        adaptedWidth = true;
                    TryRedirectViewportBinding(element, FrameworkElement.MinHeightProperty);
                    if (element is TabControl tab
                        && IsShaftGearCategoryTab(tab)
                        && TryAdaptShaftGearCategoryTab(tab))
                    {
                        adaptedWidth = true;
                    }
                }

                foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(node))
                    queue.Enqueue(child);
            }

            mShaftDetailsAdaptedObject = pageObject;
            mShaftDetailsAdaptedGrid = grid;
            if (adaptedWidth)
            {
                mShaftDetailsPreviousHorizontalScroll = mShaftDetailsViewport.HorizontalScrollBarVisibility;
                mShaftDetailsViewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                mShaftDetailsHorizontalScrollOverridden = true;
                mShaftDetailsViewport.ScrollToHorizontalOffset(0);
            }
        }

        private void RestoreShaftDetailsNarrowLayout()
        {
            for (int i = mShaftDetailsBindingOverrides.Count - 1; i >= 0; i--)
            {
                ShaftDetailsBindingOverride item = mShaftDetailsBindingOverrides[i];
                try
                {
                    if (item.OriginalBinding != null)
                    {
                        BindingOperations.SetBinding(
                            item.Target,
                            item.Property,
                            CloneBindingWithSource(item.OriginalBinding, null));
                    }
                    else
                    {
                        BindingOperations.ClearBinding(item.Target, item.Property);
                    }
                    if (item.OriginalHorizontalAlignment.HasValue
                        && item.Target is FrameworkElement element)
                    {
                        element.HorizontalAlignment = item.OriginalHorizontalAlignment.Value;
                    }
                }
                catch
                {
                    // 恢复原宽度绑定失败不应阻塞切页/关闭；下一模块重建页面时仍会按原绑定布局。
                }
            }
            mShaftDetailsBindingOverrides.Clear();
            if (mShaftDetailsHorizontalScrollOverridden && mShaftDetailsViewport != null)
                mShaftDetailsViewport.HorizontalScrollBarVisibility = mShaftDetailsPreviousHorizontalScroll;
            mShaftDetailsHorizontalScrollOverridden = false;
            mShaftDetailsAdaptedObject = null;
            mShaftDetailsAdaptedGrid = null;
        }

        private bool TryRedirectViewportBinding(DependencyObject target, DependencyProperty property)
        {
            if (target == null || mInputPage == null || mShaftDetailsViewport == null)
                return false;
            Binding? existing = BindingOperations.GetBinding(target, property);
            if (existing == null || !ReferenceEquals(existing.Source, mInputPage))
                return false;
            if (HasShaftDetailsBindingOverride(target, property))
                return true;

            var item = new ShaftDetailsBindingOverride(target, property, existing);
            if (property == FrameworkElement.WidthProperty
                && target is TabControl tab
                && IsShaftGearCategoryTab(tab))
            {
                item.OriginalHorizontalAlignment = tab.HorizontalAlignment;
                tab.HorizontalAlignment = HorizontalAlignment.Center;
            }
            mShaftDetailsBindingOverrides.Add(item);
            BindingOperations.SetBinding(
                target,
                property,
                CloneBindingWithSource(existing, mShaftDetailsViewport));
            return true;
        }

        private bool TryAdaptShaftGearCategoryTab(TabControl tab)
        {
            if (tab == null || mShaftDetailsViewport == null)
                return false;
            if (HasShaftDetailsBindingOverride(tab, FrameworkElement.WidthProperty))
                return false;
            Binding? existing = BindingOperations.GetBinding(tab, FrameworkElement.WidthProperty);
            if (existing != null)
                return false;

            var item = new ShaftDetailsBindingOverride(
                tab,
                FrameworkElement.WidthProperty,
                null)
            {
                OriginalHorizontalAlignment = tab.HorizontalAlignment
            };
            mShaftDetailsBindingOverrides.Add(item);
            tab.HorizontalAlignment = HorizontalAlignment.Center;
            tab.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ViewportWidth")
                {
                    Source = mShaftDetailsViewport,
                    Mode = BindingMode.OneWay,
                    Converter = new ShaftDetailsViewportInsetConverter(14.0)
                });
            return true;
        }

        private bool HasShaftDetailsBindingOverride(DependencyObject target, DependencyProperty property)
        {
            foreach (ShaftDetailsBindingOverride item in mShaftDetailsBindingOverrides)
            {
                if (ReferenceEquals(item.Target, target) && ReferenceEquals(item.Property, property))
                    return true;
            }
            return false;
        }

        private static bool IsShaftGearCategoryTab(TabControl tab)
        {
            if (tab == null)
                return false;
            foreach (object item in tab.Items)
            {
                if (item is not TabItem tabItem)
                    continue;
                string name = tabItem.Name ?? string.Empty;
                string header = tabItem.Header?.ToString() ?? string.Empty;
                if (string.Equals(name, "tabGeometry", StringComparison.Ordinal)
                    || string.Equals(name, "tabMaterial", StringComparison.Ordinal)
                    || string.Equals(name, "tabManufacture", StringComparison.Ordinal)
                    || string.Equals(name, "tabApplication", StringComparison.Ordinal)
                    || string.Equals(name, "tabTolerance", StringComparison.Ordinal)
                    || string.Equals(name, "tabAssembly", StringComparison.Ordinal)
                    || string.Equals(name, "tabLocate", StringComparison.Ordinal)
                    || string.Equals(header, "几何参数", StringComparison.Ordinal)
                    || string.Equals(header, "物性参数", StringComparison.Ordinal)
                    || string.Equals(header, "加工参数", StringComparison.Ordinal)
                    || string.Equals(header, "应用参数", StringComparison.Ordinal)
                    || string.Equals(header, "精度参数", StringComparison.Ordinal)
                    || string.Equals(header, "安装参数", StringComparison.Ordinal)
                    || string.Equals(header, "定位参数", StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private static Binding CloneBindingWithSource(Binding source, object? sourceOverride)
        {
            var copy = new Binding
            {
                Path = source.Path,
                Mode = source.Mode,
                UpdateSourceTrigger = source.UpdateSourceTrigger,
                Converter = source.Converter,
                ConverterParameter = source.ConverterParameter,
                ConverterCulture = source.ConverterCulture,
                XPath = source.XPath,
                BindsDirectlyToSource = source.BindsDirectlyToSource,
                IsAsync = source.IsAsync,
                AsyncState = source.AsyncState,
                UpdateSourceExceptionFilter = source.UpdateSourceExceptionFilter,
                ValidatesOnExceptions = source.ValidatesOnExceptions,
                ValidatesOnDataErrors = source.ValidatesOnDataErrors,
                ValidatesOnNotifyDataErrors = source.ValidatesOnNotifyDataErrors,
                NotifyOnValidationError = source.NotifyOnValidationError,
                NotifyOnSourceUpdated = source.NotifyOnSourceUpdated,
                NotifyOnTargetUpdated = source.NotifyOnTargetUpdated,
                StringFormat = source.StringFormat,
                TargetNullValue = source.TargetNullValue,
                FallbackValue = source.FallbackValue,
                BindingGroupName = source.BindingGroupName,
                Delay = source.Delay
            };
            if (sourceOverride != null)
                copy.Source = sourceOverride;
            else if (source.Source != null)
                copy.Source = source.Source;
            else
            {
                copy.RelativeSource = source.RelativeSource;
                copy.ElementName = source.ElementName;
            }
            foreach (ValidationRule rule in source.ValidationRules)
                copy.ValidationRules.Add(rule);
            return copy;
        }

        private sealed class ShaftDetailsBindingOverride
        {
            public ShaftDetailsBindingOverride(
                DependencyObject target,
                DependencyProperty property,
                Binding? originalBinding)
            {
                Target = target;
                Property = property;
                OriginalBinding = originalBinding;
            }

            public DependencyObject Target { get; }
            public DependencyProperty Property { get; }
            public Binding? OriginalBinding { get; }
            public HorizontalAlignment? OriginalHorizontalAlignment { get; set; }
        }

        private sealed class ShaftDetailsViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public ShaftDetailsViewportInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double dimension
                    && !double.IsNaN(dimension)
                    && !double.IsInfinity(dimension))
                {
                    return Math.Max(0, dimension - mInset);
                }
                return value;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }

        #endregion
    }
}
