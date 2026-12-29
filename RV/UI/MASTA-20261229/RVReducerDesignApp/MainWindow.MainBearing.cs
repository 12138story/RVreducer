using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private const string MainBearingActionReturn = "main-bearing-return";
        private const string MainBearingActionLeft = "main-bearing-left";
        private const string MainBearingActionRight = "main-bearing-right";

        private CTANMainBearing? mSubscribedMainBearing;
        private bool mMainDesignStateRefreshInProgress;

        private bool IsMainBearingModuleActive()
        {
            if (mCurrentShellModule != null
                && string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.MainModuleId, StringComparison.Ordinal))
            {
                return true;
            }
            return ShellModuleMain != null && ShellModuleMain.IsChecked == true;
        }

        private bool IsMainBearingRootPage(CTANBasicContentPageObj? pageObj)
        {
            return pageObj != null
                && mRVElementSet?.mMainBearing != null
                && ReferenceEquals(pageObj, mRVElementSet.mMainBearing);
        }

        private bool IsMainBearingPageObject(CTANBasicContentPageObj? pageObj)
        {
            if (pageObj == null)
                return false;
            CTANRVSet? root = mRVElementSet;
            CTANMainBearing? mainBearing = root?.mMainBearing;
            if (mainBearing == null)
                return false;
            if (ReferenceEquals(pageObj, mainBearing))
                return true;
            if (ShellNavigationCatalog.IsObjectInTreeSubtree(mainBearing.mTreeViewItem, pageObj))
                return true;
            if (pageObj is CTANBearing bearing
                && mainBearing.mBearingList != null
                && mainBearing.mBearingList.Contains(bearing))
            {
                return true;
            }
            return false;
        }

        private CTANMainBearing? GetMainBearingForStatusDisplay(ShellCalculationRoute? route)
        {
            CTANRVSet? root = mRVElementSet;
            CTANMainBearing? mainBearing = root?.mMainBearing;
            if (root == null || mainBearing == null)
                return null;
            if (route?.Kind == ShellCalculationRouteKind.DedicatedEntry)
                return mainBearing;
            CTANBasicContentPageObj? pageObject = GetCurrentSelectedPageObject();
            if (pageObject != null)
                return IsMainBearingPageObject(pageObject) ? mainBearing : null;
            return IsMainBearingModuleActive() ? mainBearing : null;
        }

        private void EnsureMainBearingDesignSubscription()
        {
            CTANMainBearing? mainBearing = mRVElementSet?.mMainBearing;
            if (ReferenceEquals(mSubscribedMainBearing, mainBearing))
                return;
            if (mSubscribedMainBearing != null)
                mSubscribedMainBearing.MainDesignChanged -= MainBearingDesignChanged;
            mSubscribedMainBearing = mainBearing;
            if (mainBearing != null)
                mainBearing.MainDesignChanged += MainBearingDesignChanged;
        }

        private void ReleaseMainBearingDesignSubscription()
        {
            if (mSubscribedMainBearing == null)
                return;
            mSubscribedMainBearing.MainDesignChanged -= MainBearingDesignChanged;
            mSubscribedMainBearing = null;
        }

        private void MainBearingDesignChanged()
        {
            if (!ReferenceEquals(mSubscribedMainBearing, mRVElementSet?.mMainBearing))
                return;
            RefreshCalculationFreshnessDisplay();
        }

        private void QueryMainBearingDesignState(bool refreshDisplay)
        {
            if (mMainDesignStateRefreshInProgress)
                return;
            if (mCalculationFreshness != null && mCalculationFreshness.IsImporting)
                return;
            CTANMainBearing? mainBearing = mRVElementSet?.mMainBearing;
            if (mainBearing == null)
                return;
            EnsureMainBearingDesignSubscription();
            mMainDesignStateRefreshInProgress = true;
            try
            {
                mainBearing.RefreshMainDesignState();
            }
            catch
            {
                // 状态刷新失败不阻断参数编辑、切页或工程恢复。
            }
            finally
            {
                mMainDesignStateRefreshInProgress = false;
            }
            if (refreshDisplay)
                RefreshCalculationFreshnessDisplay();
        }

        private void MainWindow_MainBearingSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (mCalculationFreshness != null && mCalculationFreshness.IsImporting)
                return;
            if (e.OriginalSource is not ComboBox comboBox)
                return;
            CTANBasicContentPageObj? pageObject = GetCurrentSelectedPageObject();
            bool inMainBearingPage = pageObject?.mInputPageGrid != null
                && IsMainBearingPageObject(pageObject)
                && IsDescendantOf(comboBox, pageObject.mInputPageGrid);
            if (!inMainBearingPage && !IsMainBearingSharedBinding(comboBox, ComboBox.SelectedValueProperty))
                return;
            QueryMainBearingDesignState(refreshDisplay: true);
        }

        private bool IsMainBearingSharedInputControl(FrameworkElement? control)
        {
            if (control is TextBox textBox)
                return IsMainBearingSharedBinding(textBox, TextBox.TextProperty);
            if (control is ComboBox comboBox)
                return IsMainBearingSharedBinding(comboBox, ComboBox.SelectedValueProperty);
            return false;
        }

        private bool IsMainBearingSharedBinding(DependencyObject target, DependencyProperty property)
        {
            if (target == null)
                return false;
            CTANDict? mainDict = mRVElementSet?.mMainBearing?.mDataStorageDict;
            if (mainDict == null)
                return false;
            Binding? binding = BindingOperations.GetBinding(target, property);
            if (binding?.Source is not CTANDouble source)
                return false;
            foreach (KeyValuePair<string, CTANDouble> pair in mainDict)
            {
                if (pair.Value != null && ReferenceEquals(pair.Value, source))
                    return true;
            }
            return false;
        }

        private void UpdateMainBearingTabHeaders(CTANBasicContentPageObj? pageObj)
        {
            if (mInputTab == null || mOutputTab == null)
                return;
            if (IsMainBearingRootPage(pageObj))
            {
                if (!string.Equals(mInputTab.Header?.ToString(), "设计工作区", StringComparison.Ordinal))
                    mInputTab.Header = "设计工作区";
                if (!string.Equals(mOutputTab.Header?.ToString(), "方案图", StringComparison.Ordinal))
                    mOutputTab.Header = "方案图";
                return;
            }
            if (string.Equals(mInputTab.Header?.ToString(), "设计工作区", StringComparison.Ordinal))
                mInputTab.Header = "参数输入";
            if (IsMainBearingPageObject(pageObj))
                mOutputTab.Header = "单侧推荐结果";
            else if (mOutputTab.Header?.ToString() is "方案图" or "单侧推荐结果")
                mOutputTab.Header = "计算结果";
        }

        private void UpdateMainBearingSelectionPresentation(CTANBasicContentPageObj? pageObj)
        {
            UpdateMainBearingTabHeaders(pageObj);
            if (!IsMainBearingModuleActive())
                return;
            CTANMainBearing? mainBearing = mRVElementSet?.mMainBearing;
            if (mainBearing == null || ShellObjectSwitcherHost == null || ShellObjectSwitcherPanel == null)
                return;
            CTANBasicContentPageObj? selected = pageObj ?? mSelectedPageObject;
            if (selected == null || ReferenceEquals(selected, mainBearing))
            {
                ShellObjectSwitcherHost.Visibility = Visibility.Collapsed;
                ShellObjectSwitcherPanel.Children.Clear();
                return;
            }
            ShellNavigationModule? module = mCurrentShellModule;
            if (module == null
                || !string.Equals(module.Id, ShellNavigationCatalog.MainModuleId, StringComparison.Ordinal))
            {
                return;
            }
            bool hasActionChips = false;
            foreach (UIElement child in ShellObjectSwitcherPanel.Children)
            {
                if (child is RadioButton chip && chip.Tag is string)
                {
                    hasActionChips = true;
                    break;
                }
            }
            if (ShellObjectSwitcherHost.Visibility != Visibility.Visible
                || ShellObjectSwitcherPanel.Children.Count == 0
                || !hasActionChips)
            {
                RebuildMainBearingObjectSwitcher(module, selected);
            }
            else
            {
                ShellObjectSwitcherHost.Visibility = Visibility.Visible;
            }
            UpdateMainBearingActionChipCheckedState(selected);
        }

        private void ApplyMainBearingChrome(CTANBasicContentPageObj? pageObj)
        {
            if (CalButton == null)
                return;
            if (IsMainBearingModuleActive() || IsMainBearingPageObject(pageObj))
            {
                CalButton.Visibility = Visibility.Collapsed;
                return;
            }
            if (IsShaftModuleActive())
                return;
            CalButton.Visibility = Visibility.Visible;
        }

        private void RebuildMainBearingObjectSwitcher(
            ShellNavigationModule? module,
            CTANBasicContentPageObj? selectedObject)
        {
            if (ShellObjectSwitcherPanel == null || ShellObjectSwitcherHost == null)
                return;
            CTANMainBearing? mainBearing = mRVElementSet?.mMainBearing;
            if (mainBearing == null)
            {
                ShellObjectSwitcherHost.Visibility = Visibility.Collapsed;
                ShellObjectSwitcherPanel.Children.Clear();
                return;
            }
            if (selectedObject == null)
                selectedObject = module != null
                    ? GetDefaultShellModuleObject(module)?.PageObject
                    : mainBearing;
            if (selectedObject == null || ReferenceEquals(selectedObject, mainBearing))
            {
                ShellObjectSwitcherHost.Visibility = Visibility.Collapsed;
                ShellObjectSwitcherPanel.Children.Clear();
                return;
            }

            ShellObjectSwitcherHost.Visibility = Visibility.Visible;
            ShellObjectSwitcherPanel.Children.Clear();
            CTANBearing? leftBearing = mainBearing.GetMainBearingSide(true);
            CTANBearing? rightBearing = mainBearing.GetMainBearingSide(false);
            ContextMenu? contextMenu = module != null ? GetModuleContextMenu(module.Id) : null;
            bool previousSync = mSyncingNavigation;
            mSyncingNavigation = true;
            try
            {
                ShellObjectSwitcherPanel.Children.Add(BuildMainBearingActionChip(
                    "返回主轴设计",
                    MainBearingActionReturn,
                    isChecked: false,
                    "ShellIconGearboxGeometry"));
                ShellObjectSwitcherPanel.Children.Add(BuildMainBearingActionChip(
                    "左主轴承",
                    MainBearingActionLeft,
                    selectedObject != null && ReferenceEquals(selectedObject, leftBearing),
                    "ShellIconBearingGeometry"));
                ShellObjectSwitcherPanel.Children.Add(BuildMainBearingActionChip(
                    "右主轴承",
                    MainBearingActionRight,
                    selectedObject != null && ReferenceEquals(selectedObject, rightBearing),
                    "ShellIconBearingGeometry"));
                if (module != null)
                {
                    foreach (ShellNavigationObject navigationObject in module.Objects)
                    {
                        if (ReferenceEquals(navigationObject.PageObject, mainBearing))
                            continue;
                        if (leftBearing != null && ReferenceEquals(navigationObject.PageObject, leftBearing))
                            continue;
                        if (rightBearing != null && ReferenceEquals(navigationObject.PageObject, rightBearing))
                            continue;
                        var chip = new RadioButton
                        {
                            Style = TryFindResource("ShellObjectChipRadioStyle") as Style,
                            GroupName = "ShellObjectChipGroup",
                            Tag = navigationObject,
                            IsChecked = ReferenceEquals(navigationObject.PageObject, selectedObject),
                            Content = BuildMainBearingChipContent(
                                GetObjectChipIconResourceKey(navigationObject),
                                navigationObject.DisplayName),
                            ContextMenu = contextMenu
                        };
                        chip.Checked += ShellObjectChip_Checked;
                        chip.PreviewMouseRightButtonDown += ShellObjectChip_PreviewMouseRightButtonDown;
                        ShellObjectSwitcherPanel.Children.Add(chip);
                    }
                }
            }
            finally
            {
                mSyncingNavigation = previousSync;
            }
        }

        private RadioButton BuildMainBearingActionChip(
            string label,
            string actionId,
            bool isChecked,
            string iconKey)
        {
            var chip = new RadioButton
            {
                Style = TryFindResource("ShellObjectChipRadioStyle") as Style,
                GroupName = "ShellObjectChipGroup",
                Tag = actionId,
                IsChecked = isChecked,
                Content = BuildMainBearingChipContent(iconKey, label)
            };
            chip.Checked += ShellObjectChip_Checked;
            return chip;
        }

        private StackPanel BuildMainBearingChipContent(string iconKey, string label)
        {
            var chipContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (TryFindResource(iconKey) is Geometry iconGeometry)
            {
                var icon = new Path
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
                Text = label,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420,
                VerticalAlignment = VerticalAlignment.Center
            });
            return chipContent;
        }

        private void UpdateMainBearingActionChipCheckedState(CTANBasicContentPageObj? selectedObject)
        {
            if (ShellObjectSwitcherPanel == null)
                return;
            CTANMainBearing? mainBearing = mRVElementSet?.mMainBearing;
            if (mainBearing == null)
                return;
            bool rootSelected = selectedObject != null && ReferenceEquals(selectedObject, mainBearing);
            bool leftSelected = selectedObject != null
                && ReferenceEquals(selectedObject, mainBearing.GetMainBearingSide(true));
            bool rightSelected = selectedObject != null
                && ReferenceEquals(selectedObject, mainBearing.GetMainBearingSide(false));
            bool previousSync = mSyncingNavigation;
            mSyncingNavigation = true;
            try
            {
                foreach (UIElement child in ShellObjectSwitcherPanel.Children)
                {
                    if (child is not RadioButton chip || chip.Tag is not string action)
                        continue;
                    bool expected = string.Equals(action, MainBearingActionReturn, StringComparison.Ordinal)
                        ? rootSelected
                        : string.Equals(action, MainBearingActionLeft, StringComparison.Ordinal)
                            ? leftSelected
                            : string.Equals(action, MainBearingActionRight, StringComparison.Ordinal)
                                && rightSelected;
                    if (chip.IsChecked != expected)
                        chip.IsChecked = expected;
                }
            }
            finally
            {
                mSyncingNavigation = previousSync;
            }
        }

        private bool TryHandleMainBearingActionChip(RadioButton? chip)
        {
            if (chip?.Tag is not string action)
                return false;
            if (string.Equals(action, MainBearingActionReturn, StringComparison.Ordinal))
            {
                ReturnToMainBearingDesign();
                return true;
            }
            if (string.Equals(action, MainBearingActionLeft, StringComparison.Ordinal))
            {
                OpenMainBearingSide(left: true);
                return true;
            }
            if (string.Equals(action, MainBearingActionRight, StringComparison.Ordinal))
            {
                OpenMainBearingSide(left: false);
                return true;
            }
            return false;
        }

        private bool TryFocusMainBearingActionChip(CTANBasicContentPageObj? pageObject)
        {
            if (ShellObjectSwitcherPanel == null || pageObject == null)
                return false;
            CTANMainBearing? mainBearing = mRVElementSet?.mMainBearing;
            if (mainBearing == null)
                return false;
            string? action = null;
            if (ReferenceEquals(pageObject, mainBearing))
                action = MainBearingActionReturn;
            else if (ReferenceEquals(pageObject, mainBearing.GetMainBearingSide(true)))
                action = MainBearingActionLeft;
            else if (ReferenceEquals(pageObject, mainBearing.GetMainBearingSide(false)))
                action = MainBearingActionRight;
            if (action == null)
                return false;
            foreach (UIElement child in ShellObjectSwitcherPanel.Children)
            {
                if (child is RadioButton chip
                    && chip.Tag is string tag
                    && string.Equals(tag, action, StringComparison.Ordinal))
                {
                    chip.Focus();
                    Keyboard.Focus(chip);
                    return true;
                }
            }
            return false;
        }

        internal void OpenMainBearingSide(bool left)
        {
            CTANRVSet? root = mRVElementSet;
            CTANMainBearing? mainBearing = root?.mMainBearing;
            if (root == null || mainBearing == null)
                return;
            EnsureMainBearingDesignSubscription();
            CTANBearing? bearing = mainBearing.GetMainBearingSide(left);
            bool created = false;
            if (bearing == null)
            {
                bearing = mainBearing.EnsureMainBearingSide(left);
                created = bearing != null;
            }
            if (bearing == null)
                return;
            if (created)
            {
                MarkProjectModelChanged();
                mShellModules = ShellNavigationCatalog.BuildModules(root);
            }
            OpenShellModule(ShellNavigationCatalog.MainModuleId, preferredObject: bearing, ensureInputTab: true);
            if (!ReferenceEquals(mSelectedPageObject, bearing) && bearing.mTreeViewItem != null)
                SelectPageObject(bearing, bearing.mTreeViewItem, ensureInputTab: true);
            if (created)
                RefreshCalculationFreshnessDisplay();
        }

        internal void ReturnToMainBearingDesign()
        {
            CTANRVSet? root = mRVElementSet;
            CTANMainBearing? mainBearing = root?.mMainBearing;
            if (root == null || mainBearing == null)
                return;
            EnsureMainBearingDesignSubscription();
            OpenShellModule(ShellNavigationCatalog.MainModuleId, preferredObject: mainBearing, ensureInputTab: true);
            if (!ReferenceEquals(mSelectedPageObject, mainBearing) && mainBearing.mTreeViewItem != null)
                SelectPageObject(mainBearing, mainBearing.mTreeViewItem, ensureInputTab: true);
        }
    }
}
