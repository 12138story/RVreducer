using System;
using System.Windows;
using System.Windows.Controls;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        /// <summary>
        /// 曲轴/曲轴系计算失败的统一判定：只有原生计算明确成功且结果曲线真实可用时才视为有效结果；
        /// 预检失败或未生成曲线时返回用户可读原因，不把旧结果当作本次成功。
        /// </summary>
        private static string GetCrankShaftCalculationInvalidReason(ShellCalculationRoute route)
        {
            if (route?.Kind != ShellCalculationRouteKind.CrankShaftSystem)
                return string.Empty;
            CTANCrankShaftSystem? system = route.Target as CTANCrankShaftSystem
                ?? (route.Target as CTANCrankShaft)?.ParentCrankShaftSystem;
            if (system == null)
                return "曲轴应力计算未完成。";

            string reason = system.LastCalculationInvalidReason ?? string.Empty;
            if (!system.LastCalculationSucceeded)
            {
                return string.IsNullOrWhiteSpace(reason)
                    ? "曲轴应力计算未完成。"
                    : reason;
            }
            if (!string.IsNullOrWhiteSpace(reason))
                return reason;

            UILIneChart? chart = system.mCrankShaft?.mLineChartPage;
            if (chart == null || chart.TotalDataSetsCount <= 0)
                return "曲轴应力曲线未生成有效数据，请重新计算。";
            return string.Empty;
        }

        /// <summary>
        /// 通用共享结果宿主：按解析出的真实 TargetPageObject 的 mOutputPageGrid 挂载，
        /// 保留摆线针轮副原有整体结果表；曲轴系总览页额外保留原有两条推荐结果，避免丢失。
        /// 每次挂载前先从未知父级脱离目标 Grid，避免重复挂载或重入异常。
        /// </summary>
        private FrameworkElement BuildSharedOutputHost(
            ShellOutputHostResolution resolution,
            CTANBasicContentPageObj? pageObject)
        {
            CTANBasicContentPageObj? targetObject = resolution?.TargetPageObject;
            FrameworkElement? targetGrid = targetObject?.mOutputPageGrid;
            if (targetObject == null || targetGrid == null)
                return new Grid();

            DetachElementFromParent(targetGrid);

            var host = new StackPanel { Margin = new Thickness(12) };
            var title = new TextBlock
            {
                Text = resolution!.Title,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            };
            title.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            title.SetResourceReference(TextBlock.ForegroundProperty, "ShellNavTitleBrush");
            var description = new TextBlock
            {
                Text = resolution.Description,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            description.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            description.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            host.Children.Add(title);
            host.Children.Add(description);
            host.Children.Add(targetGrid);

            if (pageObject is CTANCrankShaftSystem crankSystem
                && !ReferenceEquals(crankSystem, targetObject)
                && crankSystem.mOutputPageGrid != null
                && !ReferenceEquals(crankSystem.mOutputPageGrid, targetGrid))
            {
                FrameworkElement recommendationGrid = crankSystem.mOutputPageGrid;
                DetachElementFromParent(recommendationGrid);
                var recommendationTitle = new TextBlock
                {
                    Text = "曲轴推荐结果",
                    TextWrapping = TextWrapping.Wrap,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 10, 0, 4)
                };
                recommendationTitle.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
                recommendationTitle.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                host.Children.Add(recommendationTitle);
                host.Children.Add(recommendationGrid);
            }
            return host;
        }

        /// <summary>
        /// 曲轴树中的摆线轮配套滚针节点与固定主模型滚针页共享同一输入 Grid 与同一参数字典。
        /// 仅按当前工程中的真实引用做唯一解析：只有同时共享输入 Grid 和参数字典、且匹配唯一固定滚针对象时，
        /// 才把结果宿主切到该固定滚针自身的 mOutputPageGrid（原推荐列表与双击回填均属于固定源对象）。
        /// </summary>
        private bool TryResolveShaftNeedleOutputHost(
            CTANBasicContentPageObj? pageObject,
            out ShellOutputHostResolution? resolution)
        {
            resolution = null;
            CTANRVSet? root = mRVElementSet;
            if (root == null || pageObject == null)
                return false;
            if (ShaftAssemblyLinks.IsFixedMainModelPage(pageObject, root))
                return false;
            if (pageObject is not CTANBearing)
                return false;
            CTANCrankShaftSystem? system = root.mCrankShaftSystem;
            if (system?.mTreeViewItem == null
                || !ShellNavigationCatalog.IsObjectInTreeSubtree(system.mTreeViewItem, pageObject))
            {
                return false;
            }
            if (pageObject.mInputPageGrid == null || pageObject.mDataStorageDict == null)
                return false;

            CTANSlewingBearing[]? fixedNeedles = root.mCycloidGearPair?.mSlewingBearingList;
            if (fixedNeedles == null || fixedNeedles.Length == 0)
                return false;

            CTANSlewingBearing? matchedFixedNeedle = null;
            foreach (CTANSlewingBearing fixedNeedle in fixedNeedles)
            {
                if (fixedNeedle == null || ReferenceEquals(fixedNeedle, pageObject))
                    continue;
                if (!ReferenceEquals(fixedNeedle.mInputPageGrid, pageObject.mInputPageGrid))
                    continue;
                if (!ReferenceEquals(fixedNeedle.mDataStorageDict, pageObject.mDataStorageDict))
                    continue;
                if (matchedFixedNeedle != null)
                    return false;
                matchedFixedNeedle = fixedNeedle;
            }
            if (matchedFixedNeedle?.mOutputPageGrid == null)
                return false;

            resolution = new ShellOutputHostResolution(
                matchedFixedNeedle,
                "滚针轴承推荐结果",
                "当前显示当前工程中共享该输入页与参数数据的固定滚针轴承结果；双击候选行可回填轴承参数。");
            return true;
        }

        private void DetachFixedNeedleOutputGridsFromHost()
        {
            CTANSlewingBearing[]? fixedNeedles = mRVElementSet?.mCycloidGearPair?.mSlewingBearingList;
            if (fixedNeedles == null)
                return;
            foreach (CTANSlewingBearing fixedNeedle in fixedNeedles)
            {
                if (fixedNeedle?.mOutputPageGrid != null)
                    DetachElementFromParent(fixedNeedle.mOutputPageGrid);
            }
        }

        /// <summary>
        /// 真实参数/几何/装配编辑使曲轴系结果过期时，及时清除旧应力图并给出简短提示，
        /// 避免旧曲线被误认为最新；不改动其它模块的结果表或计算结果。
        /// </summary>
        private void SyncCrankShaftStalePresentation()
        {
            if (mCalculationFreshness == null)
                return;
            CTANRVSet? set = mRVElementSet;
            CTANCrankShaftSystem? system = set?.mCrankShaftSystem;
            UILIneChart? chart = system?.mCrankShaft?.mLineChartPage;
            if (set == null || system == null || chart == null || chart.TotalDataSetsCount <= 0)
                return;

            ShellCalculationRoute route = ShellCalculationRoutes.Resolve(set, system);
            ShellCalculationFreshnessState state = mCalculationFreshness.GetScopeState(route);
            if (state == ShellCalculationFreshnessState.Stale)
                chart.Clear("参数已修改，请重新计算");
            else if (state == ShellCalculationFreshnessState.Failed)
                chart.Clear("计算未完成，请重新计算");
        }
    }
}
