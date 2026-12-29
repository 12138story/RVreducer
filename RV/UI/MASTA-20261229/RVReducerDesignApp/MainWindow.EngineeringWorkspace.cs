using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private ShellCalculationRoute ResolveEngineeringAnalysisRoute(CTANBasicContentPageObj? selected) =>
            ShellCalculationRoutes.Resolve(mRVElementSet,
                IsShaftModuleActive() ? mRVElementSet?.mCrankShaftSystem : selected);

        private string GetCompactAnalysisStatus(ShellCalculationRoute route)
        {
            if (mCalculationFreshness == null) return route.ScopeName + " · 未计算";
            return route.ScopeName + " · " + mCalculationFreshness.GetVisibleStatusText(route);
        }

        private string GetDetailedAnalysisContext(ShellCalculationRoute route) => mCalculationFreshness == null
            ? ""
            : mCalculationFreshness.GetResultContextText(route, GetCurrentSelectedPageObject())
                + Environment.NewLine + mCalculationFreshness.GetResultContextToolTip(route);

        private void ShowShaftNavigationDuringRecommendation()
        {
            if (ShellShaftPartsHost == null) return;
            ShellShaftPartsHost.Visibility = Visibility.Visible;
            ShellShaftLegacyPartsPanel.Visibility = Visibility.Collapsed;
            ShellShaftManualLeftPanel.Visibility = Visibility.Visible;
            EnsureManualStateInitialized();
            RefreshManualLeftAndProgressCore();
            ShellShaftPartsColumn.MinWidth = 0;
            ShellShaftPartsColumn.Width = new GridLength(0);
            ShellShaftPartsSplitterColumn.Width = new GridLength(0);
            ShellShaftPartsSplitter.Visibility = Visibility.Collapsed;
        }

        private void SaveCurrentProject_Click(object sender, RoutedEventArgs e)
        {
            if (TrySaveCurrentProject(out string error))
                ShowShellStatusNotice("当前工程已保存到本地工程库。");
            else
                ShowShellStatusNotice("保存失败：" + error);
        }

        private static string ConditionValue(CTANBasicContentPageObj? model, string key, string unit)
        {
            if (model?.mDataStorageDict == null || !model.mDataStorageDict.TryGetValue(key, out var field)) return "—";
            return double.IsFinite(field.Value)
                ? field.Value.ToString("0.####", CultureInfo.CurrentCulture) + " " + ShellUnitDisplay.FormatCurrent(unit)
                : "无效";
        }

        private string CurrentOperatingContext(CTANBasicContentPageObj? selected, ShellCalculationRoute route)
        {
            if (selected is CTANBearing bearing && IsMainBearingPageObject(selected))
                return "本侧工况：n " + ConditionValue(bearing, "转速", "转每分钟")
                    + " · Fr " + ConditionValue(bearing, "径向力", "牛") + " · Fa " + ConditionValue(bearing, "轴向力", "牛");
            if (route.Kind == ShellCalculationRouteKind.GearPair)
                return "太阳轮载荷：n " + ConditionValue(mRVElementSet.mInvGearPair.mTorque, "转速", "转每分钟")
                    + " · T " + ConditionValue(mRVElementSet.mInvGearPair.mTorque, "扭矩", "牛米");
            if (IsMainBearingPageObject(selected)) return "主轴载荷与转速见设计条件；单侧寿命使用本侧工况";
            return "整机输出工况：n " + ConditionValue(mRVElementSet, "减速器输出转速", "转每分钟")
                + " · T " + ConditionValue(mRVElementSet, "减速器输出力矩", "牛米");
        }

        // Display scope is independent of the selected model object. No model writes.
        private void RefreshEngineeringContext()
        {
            if (!mShellNavigationInitialized || mRVElementSet == null || ShellObjectTitleText == null) return;
            QueueNavigationExpansionRefresh();
            RefreshCompactWorkspace();
            var selected = GetCurrentSelectedPageObject();
            var route = ResolveEngineeringAnalysisRoute(selected);
            if (WorkspaceCalculationDetails != null)
            {
                WorkspaceCalculationDetails.Text = route.ScopeDescription + Environment.NewLine
                    + (IsMainBearingPageObject(selected) ? "主轴承推荐和单侧寿命沿用页内原有入口。" : GetDetailedAnalysisContext(route));
            }
            bool output = ReferenceEquals(mContentTab?.SelectedItem, mOutputTab);
            string selectedName = selected == null ? "未选择对象" : ShellNavigationCatalog.GetDisplayName(mRVElementSet, selected);
            if (IsShaftAutomaticMode) return;
            if (!output)
            {
                // Existing instructions and compatibility warnings remain available without consuming another row.
                ShellObjectDescriptionText.ToolTip = ShellObjectDescriptionText.Text;
                string warning = GetShaftBearingCompatibilityWarning(selected);
                ShellObjectDescriptionText.Text = string.IsNullOrEmpty(warning)
                    ? CurrentOperatingContext(selected, route)
                    : warning + " · " + CurrentOperatingContext(selected, route);
                ShellObjectDescriptionText.TextWrapping = TextWrapping.Wrap;
            }
            if (IsShaftModuleActive() && !IsShaftAutomaticMode)
            {
                mOutputTab.Header = "曲轴系应力";
                if (output)
                {
                    ShellObjectTitleText.Text = "曲轴系 · 弯曲与剪切应力";
                    ShellObjectDescriptionText.Text = "选中对象：" + selectedName + "；结果范围：整根曲轴及轴上部件";
                }
                else
                {
                    mInputTab.Header = "装配与属性";
                }
            }
            else if (!IsMainBearingPageObject(selected))
            {
                mOutputTab.Header = "计算结果";
                if (output && !string.IsNullOrEmpty(route.ScopeName))
                {
                    ShellObjectTitleText.Text = route.ScopeName + " · 计算结果";
                    ShellObjectDescriptionText.Text = "选中对象：" + selectedName + " · " + CurrentOperatingContext(selected, route);
                }
            }
        }
    }
}
