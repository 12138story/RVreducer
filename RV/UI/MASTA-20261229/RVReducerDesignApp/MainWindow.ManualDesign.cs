using System;
using System.Windows;
using System.Windows.Controls;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private int mManualStep;
        private int mManualSide;
        private CTANBasicContentPageObj? mManualTarget;
        private CTANRVSet? mManualStateRoot;
        private bool mManualStateInitialized;
        private bool mManualUiActive;

        private FrameworkElement? mManualAxisPanel;
        private StackPanel? mManualAxisPaneHost;
        private bool mManualAxisPanelBorrowed;
        private FrameworkElement? mManualPartsPane;
        private CTANRVSet? mManualPartsPaneRoot;
        private int mManualPartsPaneSide;
        private CTANBasicContentPageObj? mManualPartsPaneTarget;
        private FrameworkElement? mManualCheckPane;
        private CTANRVSet? mManualCheckPaneRoot;
        private FrameworkElement? mManualAttachedContent;

        private bool mSuppressManualSelectionSync;
        private bool mManualReleasing;
        private bool mRefreshingManualWorkspace;
        private bool mManualRefreshPending;
        private bool mRefreshingManualLeft;
        private bool mRefreshingManualRight;

        private bool IsManualDesignWorkspaceActive =>
            IsShaftModuleActive()
            && !IsShaftAutomaticMode
            && mShaftWorkspaceMode == ShaftWorkspaceMode.Manual;

        internal void OpenManualAssembly() => GoManualStep(2);

        private void ManualAxisStep_Click(object sender, RoutedEventArgs e)
        {
            GoManualStep(1);
        }

        private void ManualPartsStep_Click(object sender, RoutedEventArgs e)
        {
            GoManualStep(2);
        }

        private void ManualCheckStep_Click(object sender, RoutedEventArgs e)
        {
            GoManualStep(3);
        }

        private void ManualAxisNextStep_Click(object sender, RoutedEventArgs e)
        {
            GoManualStep(2);
        }

        private void GoManualStep(int step, int side = 0, CTANBasicContentPageObj? target = null)
        {
            if (step < 1 || step > 3)
                step = 2;
            CTANBasicContentPageObj? resolvedTarget = step == 2 && target != null
                ? ResolveManualComponentTarget(target)
                : null;
            if (step == 2
                && side == 0
                && resolvedTarget is CTANBearing bearingTarget
                && bearingTarget is not CTANSlewingBearing)
            {
                side = NormalizeShaftSupportEnd(ResolveShaftSupportEnd(bearingTarget));
            }
            int normalizedSide = step == 2 && (side == 1 || side == 2) ? side : 0;
            CTANBasicContentPageObj? normalizedTarget = step == 2 ? resolvedTarget : null;

            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            CTANCrankShaft? crank = system?.mCrankShaft;

            if (step != 1
                && mManualStateInitialized
                && ReferenceEquals(mManualStateRoot, root)
                && mManualStep == 1)
            {
                ClearManualAxisHighlight();
            }

            CTANBasicContentPageObj? realSelection = crank;
            if (step == 2 && normalizedTarget != null)
            {
                bool targetInShaft = IsShaftDesignModuleObject(normalizedTarget)
                    && !ReferenceEquals(normalizedTarget, system)
                    && !ReferenceEquals(normalizedTarget, crank);
                realSelection = targetInShaft ? normalizedTarget : crank;
            }
            if (realSelection == null)
            {
                if (normalizedTarget != null && IsShaftDesignModuleObject(normalizedTarget))
                    realSelection = normalizedTarget;
                else if (mSelectedPageObject != null && IsShaftDesignModuleObject(mSelectedPageObject))
                    realSelection = mSelectedPageObject;
                else
                    realSelection = system;
            }

            bool wasManualActive = IsManualDesignWorkspaceActive;
            bool stateChanged = !mManualStateInitialized
                || !ReferenceEquals(mManualStateRoot, root)
                || mManualStep != step
                || mManualSide != normalizedSide
                || !ReferenceEquals(mManualTarget, normalizedTarget);

            if (!wasManualActive)
            {
                mManualStateRoot = root;
                mManualStateInitialized = true;
                mManualStep = step;
                mManualSide = normalizedSide;
                mManualTarget = normalizedTarget;
            }

            bool selectedByOpenModule = false;
            if (!IsManualDesignWorkspaceActive)
            {
                if (!IsShaftModuleActive())
                {
                    CTANBasicContentPageObj? preferred = realSelection ?? ((CTANBasicContentPageObj?)system ?? crank);
                    mSuppressManualSelectionSync = true;
                    try
                    {
                        OpenShellModule(
                            ShellNavigationCatalog.ShaftModuleId,
                            preferredObject: preferred,
                            ensureInputTab: true);
                    }
                    finally
                    {
                        mSuppressManualSelectionSync = false;
                    }
                    selectedByOpenModule = true;
                }
                else
                {
                    if (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic || mShaftAutomaticPageShown)
                        ExitShaftAutomaticMode(restoreManualChrome: false);
                    mShaftWorkspaceMode = ShaftWorkspaceMode.Manual;
                    ApplyShaftModePresentation();
                }
            }

            if (!selectedByOpenModule && realSelection != null)
            {
                ShellNavigationObject? navigationObject = FindShaftNavigationObject(realSelection);
                if (navigationObject?.TreeItem != null)
                {
                    bool selectionSame = ReferenceEquals(mSelectedPageObject, realSelection)
                        && ReferenceEquals(mSelectedTreeItem, navigationObject.TreeItem)
                        && navigationObject.TreeItem.IsSelected;
                    bool inputTabActive = mContentTab != null
                        && ReferenceEquals(mContentTab.SelectedItem, mInputTab);
                    if (!selectionSame || !inputTabActive)
                    {
                        mSuppressManualSelectionSync = true;
                        try
                        {
                            SelectPageObject(realSelection, navigationObject.TreeItem, ensureInputTab: true);
                        }
                        finally
                        {
                            mSuppressManualSelectionSync = false;
                        }
                    }
                }
            }

            if (!IsManualDesignWorkspaceActive)
                return;
            if (wasManualActive)
            {
                mManualStateRoot = root;
                mManualStateInitialized = true;
                mManualStep = step;
                mManualSide = normalizedSide;
                mManualTarget = normalizedTarget;
            }
            bool wasUiActive = mManualUiActive;
            if (!mManualUiActive)
                EnsureManualWorkspaceActive();
            if (!wasUiActive)
            {
                // EnsureManualWorkspaceActive 已按最新步骤刷新三栏与轴段高亮。
            }
            else if (stateChanged || !wasManualActive || step == 3)
            {
                RefreshManualWorkspaceInternal(rebuildRightPane: wasManualActive || step == 3);
            }
            else if (step == 1)
            {
                EnsureManualInputTabSelected();
                SyncManualAxisHighlightForCurrentState();
            }
        }

        private ShellNavigationObject? FindShaftNavigationObject(CTANBasicContentPageObj? page)
        {
            if (page == null)
                return null;
            if (mCurrentShellModule != null
                && string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                ShellNavigationObject? current = mCurrentShellModule.FindObject(page);
                if (current != null)
                    return current;
            }
            foreach (ShellNavigationModule module in ShellNavigationCatalog.BuildModules(mRVElementSet))
            {
                if (!string.Equals(module.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
                    continue;
                ShellNavigationObject? found = module.FindObject(page);
                if (found != null)
                    return found;
            }
            return null;
        }

        private void SyncManualNavigationFromSelection(CTANBasicContentPageObj? pageObj)
        {
            if (mSuppressManualSelectionSync || pageObj == null)
                return;
            if (!IsManualDesignWorkspaceActive)
                return;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null)
                return;
            if (ReferenceEquals(pageObj, system)
                || ReferenceEquals(pageObj, system.mCrankShaft))
            {
                return;
            }
            if (!IsShaftDesignModuleObject(pageObj))
                return;
            if (pageObj is not CTANBearing
                && pageObj is not CTANInvGear
                && pageObj is not CTANCycloidPinion)
            {
                return;
            }

            int side = 0;
            if (pageObj is CTANBearing bearing && bearing is not CTANSlewingBearing)
                side = NormalizeShaftSupportEnd(ResolveShaftSupportEnd(bearing));
            int previousStep = mManualStep;
            bool changed = !mManualStateInitialized
                || !ReferenceEquals(mManualStateRoot, mRVElementSet)
                || mManualStep != 2
                || mManualSide != side
                || !ReferenceEquals(mManualTarget, pageObj);
            if (!changed)
                return;
            if (previousStep == 1)
                ClearManualAxisHighlight();

            mManualStateRoot = mRVElementSet;
            mManualStateInitialized = true;
            mManualStep = 2;
            mManualSide = side;
            mManualTarget = pageObj;
            if (mManualUiActive)
                RefreshManualWorkspace();
        }

        private void EnsureManualStateInitialized()
        {
            if (!ReferenceEquals(mManualStateRoot, mRVElementSet))
            {
                mManualStateRoot = mRVElementSet;
                mManualStateInitialized = false;
                mManualStep = 0;
                mManualSide = 0;
                mManualTarget = null;
            }
            if (!mManualStateInitialized)
            {
                mManualStep = HasManualAssemblyForCurrentRoot() ? 2 : 1;
                mManualSide = 0;
                mManualTarget = null;
                mManualStateInitialized = true;
            }
            if (mManualStep < 1 || mManualStep > 3)
            {
                mManualStep = 1;
                mManualSide = 0;
                mManualTarget = null;
            }
            if (mManualStep != 2)
            {
                mManualSide = 0;
                mManualTarget = null;
                return;
            }
            if (mManualSide != 1 && mManualSide != 2)
                mManualSide = 0;
            if (mManualTarget != null && !IsManualTargetStillValid(mManualTarget))
            {
                CTANBasicContentPageObj? fallback =
                    ResolveManualFallbackTargetForRemovedAlias(mManualTarget);
                mManualTarget = fallback;
                if (fallback == null)
                {
                    if (mManualSide != 1 && mManualSide != 2)
                        mManualSide = 0;
                    if (!HasManualAssemblyForCurrentRoot())
                        mManualStep = 1;
                }
                else if (fallback is CTANBearing fallbackBearing
                    && fallbackBearing is not CTANSlewingBearing)
                {
                    int fallbackSide = NormalizeShaftSupportEnd(
                        ResolveShaftSupportEnd(fallbackBearing));
                    if (fallbackSide != 0)
                        mManualSide = fallbackSide;
                }
            }
        }

        private bool IsManualTargetStillValid(CTANBasicContentPageObj? target)
        {
            if (target == null)
                return false;
            if (ShaftAssemblyLinks.IsFixedMainModelPage(target, mRVElementSet))
                return true;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system != null
                && IsShaftDesignModuleObject(target)
                && !ReferenceEquals(target, system)
                && !ReferenceEquals(target, system.mCrankShaft))
            {
                return true;
            }
            Dictionary<int, CTANBasicContentPageObj>? registry = MainWindow.sPageIDDict;
            if (registry != null)
            {
                foreach (CTANBasicContentPageObj entry in registry.Values)
                {
                    if (ReferenceEquals(entry, target))
                        return true;
                }
            }
            return false;
        }

        private bool HasManualAssemblyForCurrentRoot()
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null)
                return false;
            try
            {
                Shaft? shaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
                if (shaft != null
                    && ((shaft.Bearings != null && shaft.Bearings.Count > 0)
                        || (shaft.Gears != null && shaft.Gears.Count > 0)
                        || (shaft.CycloidWheels != null && shaft.CycloidWheels.Count > 0)))
                {
                    return true;
                }
                if (system.mBearingList != null)
                {
                    foreach (CTANBearing bearing in system.mBearingList)
                    {
                        if (bearing != null
                            && (bearing.CanvasGraphic != null
                                || ShaftAssemblyLinks.IsPageAssembledOnShaft(
                                    bearing,
                                    system,
                                    shaft,
                                    mRVElementSet)))
                        {
                            return true;
                        }
                    }
                }
                if (system.mCrankShaftSystemGearList != null)
                {
                    foreach (CTANInvGear gear in system.mCrankShaftSystemGearList)
                    {
                        if (gear != null
                            && (gear.CanvasGraphic != null
                                || ShaftAssemblyLinks.IsPageAssembledOnShaft(
                                    gear,
                                    system,
                                    shaft,
                                    mRVElementSet)))
                        {
                            return true;
                        }
                    }
                }
                if (system.mCrankShaftSystemCycloidPinionList != null)
                {
                    foreach (CTANCycloidPinion pinion in system.mCrankShaftSystemCycloidPinionList)
                    {
                        if (pinion != null
                            && (pinion.CanvasGraphic != null
                                || ShaftAssemblyLinks.IsPageAssembledOnShaft(
                                    pinion,
                                    system,
                                    shaft,
                                    mRVElementSet)))
                        {
                            return true;
                        }
                    }
                }
                if (system.mCrankShaftSystemSlewingBearingList != null)
                {
                    foreach (CTANSlewingBearing slewing in system.mCrankShaftSystemSlewingBearingList)
                    {
                        if (slewing != null
                            && (slewing.CanvasGraphic != null
                                || ShaftAssemblyLinks.IsPageAssembledOnShaft(
                                    slewing,
                                    system,
                                    shaft,
                                    mRVElementSet)))
                        {
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // 判定装配状态失败时按空轴处理，不阻断手动工作区进入。
            }
            return false;
        }

        private void EnsureManualWorkspaceActive()
        {
            if (!IsManualDesignWorkspaceActive)
                return;
            EnsureManualStateInitialized();
            if (!mManualUiActive)
            {
                mManualUiActive = true;
                EnsureManualAxisPanelBorrowed();
                RefreshManualWorkspaceCore(rebuildRightPane: false);
                return;
            }
            RefreshManualChromeOnly();
        }

        private void RefreshManualWorkspace()
        {
            if (!IsManualDesignWorkspaceActive)
                return;
            EnsureManualStateInitialized();
            if (!mManualUiActive)
            {
                mManualUiActive = true;
                EnsureManualAxisPanelBorrowed();
            }
            RefreshManualWorkspaceCore(rebuildRightPane: true);
        }

        private void RefreshManualWorkspaceInternal(bool rebuildRightPane)
        {
            if (!IsManualDesignWorkspaceActive)
                return;
            EnsureManualStateInitialized();
            if (!mManualUiActive)
            {
                mManualUiActive = true;
                EnsureManualAxisPanelBorrowed();
            }
            RefreshManualWorkspaceCore(rebuildRightPane);
        }

        private void RefreshManualWorkspaceCore(bool rebuildRightPane)
        {
            if (mRefreshingManualWorkspace)
            {
                mManualRefreshPending = true;
                return;
            }
            mRefreshingManualWorkspace = true;
            try
            {
                ApplyManualChromePresentation();
                RefreshManualLeftAndProgressCore();
                UpdateManualRightPaneCore(rebuildRightPane);
                SyncManualAxisHighlightForCurrentState();
            }
            finally
            {
                mRefreshingManualWorkspace = false;
            }
            if (mManualRefreshPending)
            {
                mManualRefreshPending = false;
                if (IsManualDesignWorkspaceActive && mManualUiActive)
                    RefreshManualLeftAndProgressCore();
            }
        }

        private void RefreshManualWorkspaceAfterModelChange()
        {
            if (!IsManualDesignWorkspaceActive || !mManualUiActive)
                return;
            if (mSuppressManualAfterModelChangeRefresh)
                return;
            EnsureManualStateInitialized();
            RefreshManualWorkspaceInternal(rebuildRightPane: true);
        }

        private void RefreshManualChromeOnly()
        {
            if (!IsManualDesignWorkspaceActive)
                return;
            ApplyManualChromePresentation();
        }

        private void ApplyManualChromePresentation()
        {
            HideLegacyShaftWorkflowControls();
            if (ManualWorkflowSubNav != null)
                ManualWorkflowSubNav.Visibility = Visibility.Visible;
            if (ManualAxisStep != null)
                ManualAxisStep.Visibility = Visibility.Visible;
            if (ManualPartsStep != null)
                ManualPartsStep.Visibility = Visibility.Visible;
            if (ManualCheckStep != null)
                ManualCheckStep.Visibility = Visibility.Visible;
            ApplyManualStepButtonState(ManualAxisStep, mManualStep == 1);
            ApplyManualStepButtonState(ManualPartsStep, mManualStep == 2);
            ApplyManualStepButtonState(ManualCheckStep, mManualStep == 3);

            if (ManualWorkflowTitleText != null)
            {
                ManualWorkflowTitleText.Text = string.Empty;
                ManualWorkflowTitleText.Visibility = Visibility.Collapsed;
            }
            if (ShellShaftLegacyPartsPanel != null)
                ShellShaftLegacyPartsPanel.Visibility = Visibility.Collapsed;
            if (ShellShaftManualLeftPanel != null)
                ShellShaftManualLeftPanel.Visibility = Visibility.Visible;
            ApplyManualWorkflowDescription(mSelectedPageObject);
        }

        private static void ApplyManualStepButtonState(Button? button, bool selected)
        {
            if (button == null)
                return;
            button.Tag = selected ? "Selected" : null;
            button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }

        private string BuildManualWorkflowTitle()
        {
            switch (mManualStep)
            {
                case 1:
                    return "曲轴";
                case 2:
                    if (mManualTarget is CTANBearing bearing && bearing is not CTANSlewingBearing)
                    {
                        int side = NormalizeShaftSupportEnd(ResolveShaftSupportEnd(bearing));
                        string title = side == 1
                            ? "左端支承"
                            : side == 2
                                ? "右端支承"
                                : bearing.IsShaftReserve
                                    ? "备用支承"
                                    : "未分配支承";
                        string? customName = GetShaftSupportOriginalName(bearing);
                        if (!string.IsNullOrWhiteSpace(customName)
                            && !IsGenericShaftSupportName(customName))
                        {
                            title += " · " + customName;
                        }
                        return title;
                    }
                    if (mManualTarget != null)
                    {
                        string name = ResolveManualWorkflowTargetName(mManualTarget);
                        return string.IsNullOrWhiteSpace(name) ? "部件装配" : name;
                    }
                    if (mManualSide == 1)
                        return "左端支承";
                    if (mManualSide == 2)
                        return "右端支承";
                    return "部件装配";
                case 3:
                    return "曲轴系检查";
                default:
                    return "手动设计";
            }
        }

        private string ResolveManualWorkflowTargetName(CTANBasicContentPageObj target)
        {
            if (target == null)
                return string.Empty;
            if (target is CTANCycloidPinion || target is CTANSlewingBearing)
            {
                string menuPartName = ManualMenuPartName(target);
                if (!string.IsNullOrWhiteSpace(menuPartName))
                    return menuPartName;
            }
            if (target is CTANInvGear)
            {
                CTANInvGear[]? gears = mRVElementSet?.mInvGearPair?.mGears;
                if (gears != null)
                {
                    if (gears.Length > 0 && ReferenceEquals(target, gears[0]))
                        return "太阳轮";
                    if (gears.Length > 1 && ReferenceEquals(target, gears[1]))
                        return "行星轮";
                }
            }
            if (mRVElementSet == null)
                return string.Empty;
            string name = ShellNavigationCatalog.GetDisplayName(mRVElementSet, target);
            return string.IsNullOrWhiteSpace(name) ? string.Empty : name;
        }

        private void ApplyManualWorkflowDescription(CTANBasicContentPageObj? pageObj)
        {
            _ = pageObj;
            ApplyShaftSupportDisplayTitle(BuildManualWorkflowTitle());
            if (ShellObjectDescriptionText == null)
                return;
            string text;
            switch (mManualStep)
            {
                case 1:
                    text = "轴段设计：在右侧编辑轴段长度、外径等参数。";
                    break;
                case 2:
                    {
                        ManualChecksContext? context = null;
                        try
                        {
                            context = ManualChecksBuildContext();
                        }
                        catch
                        {
                            context = null;
                        }
                        if (mManualTarget != null)
                        {
                            string name = ResolveManualWorkflowTargetName(mManualTarget);
                            string label = string.IsNullOrWhiteSpace(name)
                                ? "当前部件"
                                : "“" + name + "”";
                            bool installed = context != null
                                && ManualWorkflowTargetInstalled(context, mManualTarget);
                            text = installed
                                ? "部件装配 · " + label + "已装配，可在右侧查看或调整。"
                                : "部件装配 · " + label + "未装配，请在右侧完成装配。";
                        }
                        else if (mManualSide == 1)
                        {
                            text = context?.LeftInstalled == true
                                ? "部件装配 · 左端支承已装配，可在右侧查看或调整。"
                                : "部件装配 · 左端支承未装配，请在右侧完成装配。";
                        }
                        else if (mManualSide == 2)
                        {
                            text = context?.RightInstalled == true
                                ? "部件装配 · 右端支承已装配，可在右侧查看或调整。"
                                : "部件装配 · 右端支承未装配，请在右侧完成装配。";
                        }
                        else
                        {
                            text = "部件装配总览：在左侧选择端位或部件，右侧显示对应装配内容。";
                        }
                    }
                    break;
                case 3:
                    text = "检查与计算：在右侧查看装配检查、预检结果与应力计算。";
                    break;
                default:
                    text = "手动设计：依次完成轴段设计、部件装配与检查计算。";
                    break;
            }
            ShellObjectDescriptionText.Text = text;
            ShellObjectDescriptionText.ToolTip = null;
            RefreshEngineeringContext();
        }

        private static bool ManualWorkflowTargetInstalled(
            ManualChecksContext context,
            CTANBasicContentPageObj target)
        {
            if (context == null || target == null)
                return false;
            if (target is CTANBearing bearing && bearing is not CTANSlewingBearing)
            {
                return (context.LeftInstalled
                        && ManualChecksTargetMatches(target, context.LeftBearing))
                    || (context.RightInstalled
                        && ManualChecksTargetMatches(target, context.RightBearing));
            }
            if (target is CTANSlewingBearing)
            {
                return (context.NeedleInstalledA
                        && ManualChecksTargetMatches(target, context.NeedleAliasA))
                    || (context.NeedleInstalledB
                        && ManualChecksTargetMatches(target, context.NeedleAliasB));
            }
            if (target is CTANCycloidPinion)
            {
                return (context.WheelInstalledA
                        && ManualChecksTargetMatches(target, context.WheelAliasA))
                    || (context.WheelInstalledB
                        && ManualChecksTargetMatches(target, context.WheelAliasB));
            }
            if (target is CTANInvGear)
            {
                return (context.PlanetInstalled
                        && ManualChecksTargetMatches(target, context.PlanetAlias))
                    || (context.SunInstalled
                        && ManualChecksTargetMatches(target, context.SunAlias));
            }
            return false;
        }

        private void RefreshManualLeftAndProgressCore()
        {
            if (mRefreshingManualLeft)
                return;
            mRefreshingManualLeft = true;
            try
            {
                if (ShellManualObjectListHost != null)
                {
                    FrameworkElement? list = null;
                    try
                    {
                        list = BuildManualObjectList(mManualStep, mManualSide, mManualTarget);
                    }
                    catch
                    {
                        list = null;
                    }
                    ShellManualObjectListHost.Content = list;
                }
                UpdateManualProgressText();
            }
            finally
            {
                mRefreshingManualLeft = false;
            }
        }

        private void UpdateManualProgressText()
        {
            if (ShellManualProgressText == null)
                return;
            string progress = string.Empty;
            try
            {
                progress = ManualAssemblyProgress() ?? string.Empty;
            }
            catch
            {
                progress = string.Empty;
            }
            ShellManualProgressText.Text = string.IsNullOrWhiteSpace(progress)
                ? "尚未装配部件"
                : progress;
        }

        private void EnsureManualAxisPanelBorrowed()
        {
            if (mManualAxisPanelBorrowed)
                return;
            CTANGirderPage? designPage = GetShaftSupportDesignPage();
            if (designPage == null)
                return;
            try
            {
                FrameworkElement panel = designPage.TakeManualAxisPanel();
                if (panel != null)
                {
                    mManualAxisPanel = panel;
                    mManualAxisPanelBorrowed = true;
                }
            }
            catch
            {
                mManualAxisPanel = null;
                mManualAxisPanelBorrowed = false;
            }
            EnsureManualAxisSelectorSubscription();
        }

        private FrameworkElement? EnsureManualAxisPaneHost()
        {
            EnsureManualAxisPanelBorrowed();
            if (mManualAxisPaneHost == null)
            {
                var stack = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                var nextButton = new Button
                {
                    Content = "下一步：部件装配",
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(8, 10, 8, 8)
                };
                if (TryFindResource("ShellPrimaryButtonStyle") is Style primaryStyle)
                    nextButton.Style = primaryStyle;
                nextButton.Click += ManualAxisNextStep_Click;
                stack.Children.Add(nextButton);
                mManualAxisPaneHost = stack;
            }
            if (mManualAxisPanel != null
                && mManualAxisPaneHost.Children.IndexOf(mManualAxisPanel) < 0)
            {
                DetachElementFromParent(mManualAxisPanel);
                mManualAxisPaneHost.Children.Insert(0, mManualAxisPanel);
            }
            if (mManualAxisPanel != null)
            {
                mManualAxisPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
                mManualAxisPanel.Width = double.NaN;
            }
            return mManualAxisPaneHost;
        }

        private void UpdateManualRightPaneCore(bool rebuildRightPane = false)
        {
            if (!IsManualDesignWorkspaceActive)
                return;
            if (mShaftDesignInputRoot == null
                || mShaftDetailsViewport?.mPage == null
                || mShaftDetailsPane == null
                || mShaftDetailsColumn == null
                || mShaftDetailsSplitter == null
                || mShaftDetailsSplitterColumn == null)
            {
                return;
            }
            if (mRefreshingManualRight)
                return;
            mRefreshingManualRight = true;
            try
            {
                EnsureManualStateInitialized();
                EnsureManualDetailsPaneVisible();
                mShaftDetailsViewport.HorizontalScrollBarVisibility =
                    mManualStep == 1 || mManualStep == 3
                        ? ScrollBarVisibility.Disabled
                        : ScrollBarVisibility.Auto;

                FrameworkElement? desired = null;
                CTANBasicContentPageObj? tracked = null;
                bool buildParts = false;
                bool buildCheck = false;
                bool step2 = mManualStep == 2;
                bool step3 = mManualStep == 3;

                if (mManualStep == 1)
                {
                    desired = EnsureManualAxisPaneHost();
                }
                else if (step2)
                {
                    bool partsValid = !rebuildRightPane
                        && mManualPartsPane != null
                        && ReferenceEquals(mManualPartsPaneRoot, mRVElementSet)
                        && mManualPartsPaneSide == mManualSide
                        && ReferenceEquals(mManualPartsPaneTarget, mManualTarget);
                    if (partsValid)
                    {
                        desired = mManualPartsPane;
                    }
                    else
                    {
                        buildParts = true;
                    }
                    tracked = mManualTarget;
                }
                else if (step3)
                {
                    // 第三步实时读取轴系状态做预检，不沿用任何旧检查面板缓存。
                    buildCheck = true;
                }

                UIElement? current = mShaftDetailsViewport.mPage.Content as UIElement;
                if (desired != null && ReferenceEquals(current, desired))
                {
                    mShaftDesignInputDetailObject = tracked;
                    mShaftDesignInputDetailGrid = desired;
                    mManualAttachedContent = desired;
                    if (!mRefreshingManualWorkspace)
                        RefreshManualLeftAndProgressCore();
                    else
                        UpdateManualProgressText();
                    if (mManualStep == 1)
                        UpdateManualAxisGeometryCard(GetShaftSupportDesignPage());
                    return;
                }

                // 先释放即将离开的部件装配面板并清理定位预览，再把旧内容从宿主父级移除。
                bool keepingPartsPane = step2 && ReferenceEquals(desired, mManualPartsPane);
                if (!keepingPartsPane && mManualPartsPane != null)
                    ReleaseManualPartsPaneAndPreview();
                if (!step3 && mManualCheckPane != null)
                    mManualCheckPane = null;

                if (current != null)
                {
                    DetachShaftDetailsContent();
                    if (!step3)
                        mManualCheckPane = null;
                }

                if (buildParts)
                {
                    try
                    {
                        mManualPartsPane = BuildManualPartsPane(mManualSide, mManualTarget);
                    }
                    catch
                    {
                        mManualPartsPane = null;
                    }
                    mManualPartsPaneRoot = mRVElementSet;
                    mManualPartsPaneSide = mManualSide;
                    mManualPartsPaneTarget = mManualTarget;
                    desired = mManualPartsPane;
                }
                else if (buildCheck)
                {
                    mManualCheckPane = null;
                    try
                    {
                        mManualCheckPane = BuildManualCheckPane();
                    }
                    catch
                    {
                        mManualCheckPane = null;
                    }
                    mManualCheckPaneRoot = mRVElementSet;
                    desired = mManualCheckPane;
                }

                if (desired == null)
                {
                    mManualAttachedContent = null;
                    mShaftDesignInputDetailObject = null;
                    mShaftDesignInputDetailGrid = null;
                    UpdateManualProgressText();
                    return;
                }

                if (!ReferenceEquals(mShaftDetailsViewport.mPage.Content, desired))
                {
                    if (mShaftDetailsViewport.mPage.Content != null)
                        DetachShaftDetailsContent();
                    DetachElementFromParent(desired);
                    desired.HorizontalAlignment = HorizontalAlignment.Stretch;
                    mShaftDetailsViewport.mPage.Content = desired;
                    mShaftDetailsViewport.ScrollToVerticalOffset(0);
                    mShaftDetailsViewport.ScrollToHorizontalOffset(0);
                }
                mShaftDesignInputDetailObject = tracked;
                mShaftDesignInputDetailGrid = desired;
                mManualAttachedContent = desired;
                UpdateManualProgressText();
                if (mManualStep == 1)
                    UpdateManualAxisGeometryCard(GetShaftSupportDesignPage());
            }
            finally
            {
                mRefreshingManualRight = false;
            }
        }

        private void EnsureManualDetailsPaneVisible()
        {
            if (mShaftDesignInputRoot == null
                || mShaftDetailsViewport?.mPage == null
                || mShaftDetailsPane == null
                || mShaftDetailsColumn == null
                || mShaftDetailsSplitter == null
                || mShaftDetailsSplitterColumn == null)
            {
                return;
            }
            if (mShaftDetailsPane.Visibility == Visibility.Visible)
                return;
            mShaftDetailsPane.Visibility = Visibility.Visible;
            mShaftDetailsPane.SetResourceReference(Border.BackgroundProperty, "ShellWorkspaceBrush");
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

        private void ReleaseManualPartsPaneAndPreview()
        {
            if (mManualPartsPane != null)
            {
                mManualPartsPane = null;
                mManualPartsPaneRoot = null;
                mManualPartsPaneSide = 0;
                mManualPartsPaneTarget = null;
                try
                {
                    ReleaseManualPartsPane();
                }
                catch
                {
                    // 释放部件装配面板失败不应阻断切步或退出。
                }
            }
            ClearManualPositionPreviewSafe();
        }

        private void ClearManualPositionPreviewSafe()
        {
            CTANGirderPage? designPage = GetShaftSupportDesignPage();
            if (designPage == null)
                return;
            try
            {
                designPage.ClearManualPositionPreview();
            }
            catch
            {
                // 清理定位预览失败不应阻断切步或退出。
            }
        }

        private void ReleaseManualRightPanesAndRestoreAxisPanel(bool hideDetailsPane)
        {
            ReleaseManualPartsPaneAndPreview();
            mManualCheckPane = null;
            mManualCheckPaneRoot = null;
            if (mShaftDetailsViewport?.mPage != null)
                DetachShaftDetailsContent();
            if (mShaftDetailsViewport != null)
                mShaftDetailsViewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            mManualAttachedContent = null;
            if (hideDetailsPane)
                HideShaftDesignDetailsPane();
            RestoreManualAxisPanelIfBorrowed();
        }

        private void RestoreManualAxisPanelIfBorrowed()
        {
            if (!mManualAxisPanelBorrowed)
            {
                mManualAxisPanel = null;
                mManualAxisPaneHost = null;
                return;
            }
            if (mManualAxisPaneHost != null
                && mManualAxisPanel != null
                && mManualAxisPaneHost.Children.IndexOf(mManualAxisPanel) >= 0)
            {
                mManualAxisPaneHost.Children.Remove(mManualAxisPanel);
            }
            mManualAxisPaneHost = null;
            mManualAxisPanelBorrowed = false;
            mManualAxisPanel = null;
            CTANGirderPage? designPage = GetShaftSupportDesignPage();
            if (designPage == null)
                return;
            try
            {
                designPage.RestoreManualAxisPanel();
            }
            catch
            {
                // 归还轴段面板失败不应阻断模式切换。
            }
        }

        private void HideLegacyShaftWorkflowControls()
        {
            if (ShellShaftCalculateButton != null)
                ShellShaftCalculateButton.Visibility = Visibility.Collapsed;
            if (ShellShaftResultButton != null)
                ShellShaftResultButton.Visibility = Visibility.Collapsed;
            if (ShellShaftUnmountButton != null)
            {
                ShellShaftUnmountButton.Visibility = Visibility.Collapsed;
                ShellShaftUnmountButton.IsEnabled = false;
            }
            if (ShellShaftWorkflowHintText != null)
                ShellShaftWorkflowHintText.Visibility = Visibility.Collapsed;
        }

        private void HideManualChrome()
        {
            HideLegacyShaftWorkflowControls();
            if (ManualWorkflowSubNav != null)
                ManualWorkflowSubNav.Visibility = Visibility.Collapsed;
            if (ManualAxisStep != null)
                ManualAxisStep.Visibility = Visibility.Collapsed;
            if (ManualPartsStep != null)
                ManualPartsStep.Visibility = Visibility.Collapsed;
            if (ManualCheckStep != null)
                ManualCheckStep.Visibility = Visibility.Collapsed;
            if (ManualWorkflowTitleText != null)
            {
                ManualWorkflowTitleText.Text = string.Empty;
                ManualWorkflowTitleText.Visibility = Visibility.Collapsed;
            }
            if (ShellShaftManualLeftPanel != null)
                ShellShaftManualLeftPanel.Visibility = Visibility.Collapsed;
            if (ShellShaftLegacyPartsPanel != null)
                ShellShaftLegacyPartsPanel.Visibility = Visibility.Visible;
        }

        private void ReleaseManualWorkspaceForAutomaticMode()
        {
            if (mManualReleasing)
                return;
            if (!mManualUiActive
                && !mManualAxisPanelBorrowed
                && mManualPartsPane == null
                && mManualCheckPane == null
                && mManualAttachedContent == null)
            {
                HideManualChrome();
                return;
            }
            mManualReleasing = true;
            try
            {
                DetachManualAxisSelectorSubscription();
                ClearManualAxisHighlight();
                ReleaseManualRightPanesAndRestoreAxisPanel(hideDetailsPane: true);
                mManualUiActive = false;
                HideManualChrome();
                if (ShellManualObjectListHost != null)
                    ShellManualObjectListHost.Content = null;
            }
            finally
            {
                mManualReleasing = false;
            }
        }

        private void ReleaseManualWorkspaceForInputRelease()
        {
            if (mManualReleasing)
                return;
            mManualReleasing = true;
            try
            {
                DetachManualAxisSelectorSubscription();
                ClearManualAxisHighlight();
                if (mManualUiActive
                    || mManualAxisPanelBorrowed
                    || mManualPartsPane != null
                    || mManualCheckPane != null
                    || mManualAttachedContent != null)
                {
                    ReleaseManualRightPanesAndRestoreAxisPanel(hideDetailsPane: true);
                }
                mManualUiActive = false;
                HideManualChrome();
                if (ShellManualObjectListHost != null)
                    ShellManualObjectListHost.Content = null;
                if (ShellManualProgressText != null)
                    ShellManualProgressText.Text = "尚未装配部件";
            }
            finally
            {
                mManualReleasing = false;
            }
        }

        private void ReleaseManualWorkspaceForInactiveModule()
        {
            if (mManualUiActive
                || mManualAxisPanelBorrowed
                || mManualPartsPane != null
                || mManualCheckPane != null
                || mManualAttachedContent != null)
            {
                ReleaseManualWorkspaceForInputRelease();
            }
            else
            {
                HideManualChrome();
            }
            ResetManualNavigationState();
        }

        private void ReleaseManualWorkspaceForProjectSwap()
        {
            ReleaseManualWorkspaceForInputRelease();
            ResetManualNavigationState();
        }

        private void ResetManualNavigationState()
        {
            DetachManualAxisSelectorSubscription();
            ClearManualAxisHighlight();
            mManualStateRoot = null;
            mManualStateInitialized = false;
            mManualStep = 0;
            mManualSide = 0;
            mManualTarget = null;
        }

        private bool TryRouteManualAssemblySearch(
            ShellNavigationObject? navigationObject,
            out int side,
            out CTANBasicContentPageObj? target,
            out bool overview)
        {
            side = 0;
            target = null;
            overview = false;
            if (navigationObject?.PageObject == null)
                return false;
            bool automaticShaft = IsShaftModuleActive() && IsShaftAutomaticMode;
            bool manualShaft = IsManualDesignWorkspaceActive;
            if (!automaticShaft && !manualShaft)
                return false;

            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            CTANBasicContentPageObj page = navigationObject.PageObject;
            if (ReferenceEquals(page, system)
                || ReferenceEquals(page, system?.mCrankShaft))
            {
                overview = true;
                return true;
            }
            if (string.Equals(navigationObject.ModuleId, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                if (page is CTANBearing || page is CTANInvGear || page is CTANCycloidPinion)
                {
                    target = page;
                    if (page is CTANBearing bearing && bearing is not CTANSlewingBearing)
                        side = NormalizeShaftSupportEnd(ResolveShaftSupportEnd(bearing));
                    return true;
                }
                return false;
            }
            if (ShaftAssemblyLinks.IsFixedMainModelPage(page, mRVElementSet))
            {
                target = page;
                return true;
            }
            return false;
        }
    }
}
