using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RVReducerDesignApp.Views;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private enum ShaftWorkspaceMode
        {
            None,
            Manual,
            Automatic
        }

        private ShaftWorkspaceMode mShaftWorkspaceMode = ShaftWorkspaceMode.None;
        private bool mShaftAutomaticPageShown;
        private CTANRVSet? mShaftAutomaticRoot;

        private bool IsShaftAutomaticMode => mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic;

        private bool IsShaftModuleActive()
        {
            if (!mShellNavigationInitialized)
                return false;
            if (mCurrentShellModule != null
                && string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                return true;
            }
            return ShellModuleShaft != null && ShellModuleShaft.IsChecked == true;
        }

        private static bool HasExistingShaftOrSupports(CTANRVSet? root)
        {
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            if (system == null)
                return false;
            if (system.mCrankShaft?.mShaftDesignPage?.currentShaft != null)
                return true;
            if (system.mBearingList != null && system.mBearingList.Any(bearing => bearing != null))
                return true;
            if (system.mCrankShaftSystemSlewingBearingList != null
                && system.mCrankShaftSystemSlewingBearingList.Any(bearing => bearing != null))
            {
                return true;
            }
            if (system.mCrankShaftSystemCycloidPinionList != null
                && system.mCrankShaftSystemCycloidPinionList.Any(pinion => pinion != null))
            {
                return true;
            }
            if (system.mCrankShaftSystemGearList != null
                && system.mCrankShaftSystemGearList.Any(gear => gear != null))
            {
                return true;
            }
            return false;
        }

        private void ApplyShaftModePresentation()
        {
            bool shaftActive = IsShaftModuleActive();
            if (ShaftRecommendButton != null)
                ShaftRecommendButton.Visibility = shaftActive ? Visibility.Collapsed : Visibility.Visible;
            if (CalButton != null)
                CalButton.Visibility = IsMainBearingModuleActive() ? Visibility.Collapsed : Visibility.Visible;
            bool automatic = shaftActive && IsShaftAutomaticMode;
            if (ShellShaftDiagramButton != null) ShellShaftDiagramButton.Visibility = automatic ? Visibility.Visible : Visibility.Collapsed;
            if (automatic)
            {
                ReleaseManualWorkspaceForAutomaticMode();
                if (ShellAutomaticShaftPage != null)
                    ShellAutomaticShaftPage.Visibility = Visibility.Visible;
                if (mContentTab != null)
                    mContentTab.Visibility = Visibility.Collapsed;
                if (ShellShaftWorkflowBar != null)
                    ShellShaftWorkflowBar.Visibility = Visibility.Visible;
                ShowShaftNavigationDuringRecommendation();
                HideShaftManualControlsForAutomaticMode();
                SetShaftModeButtons(automaticSelected: true);
                ApplyShaftAutomaticShellText();
                ApplyShaftAutomaticAssistantContext(refreshParameterList: false);
                return;
            }

            if (!shaftActive
                && (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic || mShaftAutomaticPageShown))
            {
                ExitShaftAutomaticMode(restoreManualChrome: false);
            }
            if (!shaftActive)
                ReleaseManualWorkspaceForInactiveModule();
            if (mContentTab != null)
                mContentTab.Visibility = Visibility.Visible;
            if (ShellAutomaticShaftPage != null)
                ShellAutomaticShaftPage.Visibility = Visibility.Collapsed;
            RestoreShaftManualWorkflowControls();
            SetShaftModeButtons(automaticSelected: false);
            if (ShellShaftDiagramButton != null) ShellShaftDiagramButton.Visibility = Visibility.Collapsed;
            if (shaftActive)
            {
                if (mShaftWorkspaceMode != ShaftWorkspaceMode.Manual && !IsShaftAutomaticMode)
                    mShaftWorkspaceMode = ShaftWorkspaceMode.Manual;
                ShowShaftDesignPartsChrome();
                UpdateShaftUnmountButton(mSelectedPageObject);
                EnsureManualWorkspaceActive();
            }
            else
            {
                HideManualChrome();
            }
        }

        private void HideShaftPartsChromeForAutomaticMode()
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
            if (ShellShaftPartsHost != null)
                ShellShaftPartsHost.Visibility = Visibility.Collapsed;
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

        private void HideShaftManualControlsForAutomaticMode()
        {
            if (ShellShaftWorkflowHintText != null)
                ShellShaftWorkflowHintText.Visibility = Visibility.Collapsed;
            if (ShellShaftUnmountButton != null)
            {
                ShellShaftUnmountButton.Visibility = Visibility.Collapsed;
                ShellShaftUnmountButton.IsEnabled = false;
            }
            if (ShellShaftCalculateButton != null)
                ShellShaftCalculateButton.Visibility = Visibility.Collapsed;
            if (ShellShaftResultButton != null)
                ShellShaftResultButton.Visibility = Visibility.Collapsed;
        }

        private void RestoreShaftManualWorkflowControls()
        {
            HideLegacyShaftWorkflowControls();
        }

        private void SetShaftModeButtons(bool automaticSelected)
        {
            Style? primary = TryFindResource("ShellPrimaryButtonStyle") as Style;
            Style? tool = TryFindResource("ShellToolButtonStyle") as Style;
            if (ShellShaftRecommendButton != null)
            {
                if (primary != null && tool != null)
                    ShellShaftRecommendButton.Style = automaticSelected ? primary : tool;
                ShellShaftRecommendButton.FontWeight = automaticSelected
                    ? FontWeights.SemiBold
                    : FontWeights.Normal;
            }
            if (ShellShaftDiagramButton != null)
            {
                if (primary != null && tool != null)
                    ShellShaftDiagramButton.Style = automaticSelected ? tool : primary;
                ShellShaftDiagramButton.FontWeight = automaticSelected
                    ? FontWeights.Normal
                    : FontWeights.SemiBold;
            }
        }

        private void ApplyShaftAutomaticShellText()
        {
            const string title = "曲轴自动设计";
            const string description = "按工况与许用参数自动生成曲轴轴段和左右端支承；生成后可切换到手动设计继续编辑、装配与计算。";
            string rootName = GetShellProjectRootName();
            if (ShellHeaderObjectText != null)
                ShellHeaderObjectText.Text = title;
            if (ShellBreadcrumbText != null)
                ShellBreadcrumbText.Text = rootName + " / 曲轴系 / " + title;
            if (ShellObjectTitleText != null)
                ShellObjectTitleText.Text = title;
            if (ShellObjectDescriptionText != null)
            {
                ShellObjectDescriptionText.Text = description;
                ShellObjectDescriptionText.ToolTip = null;
            }
            if (ShellStatusObjectText != null)
                ShellStatusObjectText.Text = "当前对象：" + title;
            if (ShellCurrentObjectText != null)
                ShellCurrentObjectText.Text = title;
            if (ShellCurrentObjectIcon != null
                && TryFindResource("ShellIconCrankshaftGeometry") is Geometry geometry)
            {
                ShellCurrentObjectIcon.Data = geometry;
            }
            if (ShellScopeText != null)
            {
                ShellScopeText.Text = string.Empty;
                ShellScopeText.ToolTip = null;
                ShellScopeText.Visibility = Visibility.Collapsed;
            }
        }

        private void ApplyShaftAutomaticAssistantContext(bool refreshParameterList)
        {
            if (ShellAssistantPanel == null)
                return;
            const string title = "曲轴自动设计";
            const string moduleTitle = "曲轴系";
            ShellAssistantPanel.UpdateContextIcon("ShellIconCrankshaftGeometry");
            ShellAssistantPanel.UpdateContext(title, moduleTitle);
            if (refreshParameterList
                || (IsShellAssistantOpen && ShellAssistantPanel.CurrentPage == ShellAssistantPage.ParameterHelp))
            {
                ShellAssistantPanel.UpdateParameterHelp(
                    null,
                    title,
                    moduleTitle,
                    Array.Empty<ShellParameterEntry>());
            }
        }

        private void EnterShaftAutomaticMode()
        {
            mShaftWorkspaceMode = ShaftWorkspaceMode.Automatic;
            ReleaseManualWorkspaceForAutomaticMode();
            if (ShellAutomaticShaftPage == null)
            {
                ApplyShaftModePresentation();
                return;
            }

            bool sameRoot = ReferenceEquals(mShaftAutomaticRoot, mRVElementSet);
            if (!sameRoot)
                DetachShaftAutomaticDiagramContent();
            if (mShaftAutomaticPageShown && !sameRoot)
            {
                mShaftAutomaticPageShown = false;
                try
                {
                    ShellAutomaticShaftPage.LeaveDesign();
                }
                catch
                {
                    // 旧工程自动页清理失败不阻断切换到新工程自动页。
                }
            }

            // 先显示自动页，再交由自动页加载当前工程；随后统一刷新外围呈现。
            ShellAutomaticShaftPage.Visibility = Visibility.Visible;
            ApplyShaftModePresentation();
            if (mShaftAutomaticPageShown && sameRoot)
            {
                EnsureShaftAutomaticDiagramForCurrentRoot(refreshDrawing: false);
                return;
            }

            mShaftAutomaticPageShown = true;
            mShaftAutomaticRoot = mRVElementSet;
            ShellAutomaticShaftPage.ShowDesign(
                mRVElementSet,
                OnShaftAutomaticDesignGenerated,
                OnShaftAutomaticDesignManualRequested);
            ApplyShaftModePresentation();
            EnsureShaftAutomaticDiagramForCurrentRoot(refreshDrawing: true);
        }

        private void ExitShaftAutomaticMode(bool restoreManualChrome)
        {
            bool wasAutomatic = mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic || mShaftAutomaticPageShown;
            bool hadAutomaticDiagram = mShaftAutomaticDiagramCrank != null
                || ShellAutomaticShaftPage?.LiveShaftDiagram?.Content != null;
            if (wasAutomatic || hadAutomaticDiagram)
                DetachShaftAutomaticDiagramContent();
            if (ShellAutomaticShaftPage != null)
            {
                if (mShaftAutomaticPageShown)
                {
                    mShaftAutomaticPageShown = false;
                    try
                    {
                        ShellAutomaticShaftPage.LeaveDesign();
                    }
                    catch
                    {
                        // 自动页退出清理失败不应阻断导航切换或工程切换。
                    }
                }
                ShellAutomaticShaftPage.Visibility = Visibility.Collapsed;
            }
            mShaftAutomaticPageShown = false;
            mShaftAutomaticRoot = null;
            if (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic)
                mShaftWorkspaceMode = ShaftWorkspaceMode.None;
            if (wasAutomatic)
                RestoreShaftSharedControlsAfterAutomatic();
            if (wasAutomatic || hadAutomaticDiagram)
                RestoreShaftManualDiagramAfterAutomatic();
            if (restoreManualChrome && IsShaftModuleActive())
            {
                mShaftWorkspaceMode = ShaftWorkspaceMode.Manual;
                ApplyShaftModePresentation();
            }
        }

        private void RestoreShaftSharedControlsAfterAutomatic()
        {
            if (mContentTab != null)
                mContentTab.Visibility = Visibility.Visible;
            bool shaftActive = IsShaftModuleActive();
            if (ShaftRecommendButton != null)
                ShaftRecommendButton.Visibility = shaftActive ? Visibility.Collapsed : Visibility.Visible;
            if (CalButton != null)
                CalButton.Visibility = shaftActive ? Visibility.Collapsed : Visibility.Visible;
            RestoreShaftManualWorkflowControls();
            SetShaftModeButtons(automaticSelected: false);
        }

        private void EnterShaftAutoDesignFromEntry()
        {
            if (DrawerTopInContainer != null)
                DrawerTopInContainer.IsOpen = false;
            if (DrawerTopInContainerShaft != null)
                DrawerTopInContainerShaft.IsOpen = false;
            if (IsShaftModuleActive())
            {
                if (IsShaftAutomaticMode
                    && mShaftAutomaticPageShown
                    && ReferenceEquals(mShaftAutomaticRoot, mRVElementSet))
                {
                    ApplyShaftModePresentation();
                    return;
                }
                if (mShaftAutomaticPageShown && !ReferenceEquals(mShaftAutomaticRoot, mRVElementSet))
                    ExitShaftAutomaticMode(restoreManualChrome: false);
                mShaftWorkspaceMode = ShaftWorkspaceMode.Automatic;
                ApplyShaftModePresentation();
                EnterShaftAutomaticMode();
                return;
            }
            OpenShellModule(
                ShellNavigationCatalog.ShaftModuleId,
                preferredObject: null,
                ensureInputTab: true,
                forceAutomaticShaftDesign: true);
        }

        private void SwitchShaftToManualMode(bool selectCrank)
        {
            if (mShaftWorkspaceMode == ShaftWorkspaceMode.Automatic || mShaftAutomaticPageShown)
                ExitShaftAutomaticMode(restoreManualChrome: false);
            mShaftWorkspaceMode = ShaftWorkspaceMode.Manual;
            if (!IsShaftModuleActive())
            {
                CTANBasicContentPageObj? preferred = selectCrank
                    ? mRVElementSet?.mCrankShaftSystem?.mCrankShaft
                    : mSelectedPageObject;
                preferred ??= mRVElementSet?.mCrankShaftSystem;
                OpenShellModule(
                    ShellNavigationCatalog.ShaftModuleId,
                    preferredObject: preferred,
                    ensureInputTab: true);
                return;
            }

            ApplyShaftModePresentation();
            if (selectCrank && SelectShaftCrank(ensureInputTab: true))
                return;
            RefreshShaftManualSelectionAfterModeSwitch();
        }

        private void RefreshShaftManualSelectionAfterModeSwitch()
        {
            if (mCurrentShellModule == null
                || !string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                return;
            }
            ShellNavigationObject? navigationObject =
                mCurrentShellModule.FindObject(mSelectedPageObject)
                ?? GetDefaultShellModuleObject(mCurrentShellModule);
            if (navigationObject == null)
            {
                RefreshCurrentShellModuleObjects();
                return;
            }
            RebuildShaftPartsTree(mCurrentShellModule, navigationObject.PageObject);
            SelectPageObject(navigationObject.PageObject, navigationObject.TreeItem, ensureInputTab: true);
        }

        private void OnShaftAutomaticDesignGenerated()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(OnShaftAutomaticDesignGenerated));
                return;
            }
            if (!IsShaftAutomaticMode || !IsShaftModuleActive())
                return;
            ResetManualNavigationState();
            RefreshAfterShaftAutomaticGenerated();
        }

        private void OnShaftAutomaticDesignManualRequested()
        {
            ResetManualNavigationState();
            SwitchShaftToManualMode(selectCrank: true);
        }

        private void RefreshAfterShaftAutomaticGenerated()
        {
            EnsureShaftModelSubscription();
            mShellModules = ShellNavigationCatalog.BuildModules(mRVElementSet);
            ShellNavigationModule? shaftModule = mShellModules.FirstOrDefault(
                module => string.Equals(module.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal));
            if (shaftModule == null)
            {
                ApplyShaftModePresentation();
                EnsureShaftAutomaticDiagramForCurrentRoot(refreshDrawing: true);
                return;
            }

            mCurrentShellModule = shaftModule;
            SetModuleChecked(ShellNavigationCatalog.ShaftModuleId);
            ShellNavigationObject? navigationObject = shaftModule.FindObject(mSelectedPageObject);
            if (navigationObject == null)
            {
                CTANCrankShaft? crank = mRVElementSet?.mCrankShaftSystem?.mCrankShaft;
                navigationObject = crank != null ? shaftModule.FindObject(crank) : null;
                navigationObject ??= GetDefaultShellModuleObject(shaftModule);
            }
            RebuildObjectSwitcher(shaftModule, navigationObject?.PageObject ?? mSelectedPageObject);
            if (navigationObject != null)
            {
                // 刷新隐藏的手动工作区与部件树，但保持自动页显示，不重入 ShowDesign。
                SelectPageObject(navigationObject.PageObject, navigationObject.TreeItem, ensureInputTab: false);
            }
            else
            {
                RefreshCurrentShellModuleObjects();
            }
            TryShowShaftDesignInput(mSelectedPageObject, mInputPage);
            try
            {
                mCalculationFreshness?.SyncCrankShaftModel();
            }
            catch
            {
                // 自动设计后的模型指纹同步失败不应阻断导航、状态与手动区刷新。
            }
            RefreshShellProjectCard();
            RefreshCalculationFreshnessDisplay();
            ApplyShaftModePresentation();
            if (ShellAutomaticShaftPage != null)
                ShellAutomaticShaftPage.Visibility = Visibility.Visible;
            EnsureShaftAutomaticDiagramForCurrentRoot(refreshDrawing: true);
            MarkProjectModelChanged();
        }
    }
}
