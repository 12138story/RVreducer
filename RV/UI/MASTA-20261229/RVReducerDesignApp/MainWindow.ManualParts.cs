using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private int mManualPartsBuildVersion;
        private StackPanel? mManualPartsRoot;
        private StackPanel? mManualPartsContent;
        private TextBlock? mManualPartsNoticeText;

        private UIElement? mManualPartsBorrowedInputGrid;
        private UIElement? mManualPartsBorrowedOutputGrid;
        private readonly List<KeyValuePair<UIElement, Visibility>> mManualPartsHiddenPositionGroups = new List<KeyValuePair<UIElement, Visibility>>();
        private CTANBasicContentPageObj? mManualPartsWheelSource;

        private CTANBearing? mManualPartsActiveBearing;
        private CTANBearing? mManualPartsEditBearing;
        private CTANBasicContentPageObj? mManualPartsActiveTarget;
        private int mManualPartsActiveSide;
        private bool mManualPartsShowResults;

        private bool mManualPartsCanPosition;
        private string mManualPartsPositionBlockReason = string.Empty;

        private TextBlock? mManualPartsModelText;
        private TextBlock? mManualPartsReadinessText;
        private Button? mManualPartsPositionButton;

        private TextChangedEventHandler? mManualPartsTextHandler;
        private SelectionChangedEventHandler? mManualPartsSelectionHandler;
        private RoutedEventHandler? mManualPartsClickHandler;

        private FrameworkElement BuildManualPartsPane(int side, CTANBasicContentPageObj? target)
        {
            ReleaseManualPartsPane();
            mManualPartsBuildVersion++;

            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 8, 0, 12),
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            root.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
            if (mShaftDetailsViewport != null)
            {
                root.SetBinding(
                    FrameworkElement.WidthProperty,
                    new Binding(nameof(ScrollViewer.ViewportWidth))
                    {
                        Source = mShaftDetailsViewport,
                        Mode = BindingMode.OneWay,
                        Converter = new ManualPartsWidthInsetConverter(24.0)
                    });
            }
            else
            {
                root.Width = 316;
            }

            var notice = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = Visibility.Collapsed
            };
            notice.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            notice.SetResourceReference(TextBlock.ForegroundProperty, "ShellExitTextHoverBrush");

            var content = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            root.Children.Add(notice);
            root.Children.Add(content);

            mManualPartsRoot = root;
            mManualPartsContent = content;
            mManualPartsNoticeText = notice;
            mManualPartsActiveSide = NormalizeShaftSupportEnd(side);
            mManualPartsActiveTarget = target;
            mManualPartsShowResults = false;

            ManualPartsRender();
            return root;
        }

        private void ReleaseManualPartsPane()
        {
            ManualPartsClearBorrowedControls();
            try
            {
                GetShaftSupportDesignPage()?.ClearManualPositionPreview();
            }
            catch
            {
                // 清理定位预览失败不应阻断面板释放。
            }
            ManualPartsResetUiRefs();
            mManualPartsShowResults = false;
            mManualPartsActiveBearing = null;
            mManualPartsActiveTarget = null;
            mManualPartsActiveSide = 0;

            if (mManualPartsContent != null)
                mManualPartsContent.Children.Clear();
            if (mManualPartsRoot != null)
                mManualPartsRoot.Children.Clear();
            mManualPartsContent = null;
            mManualPartsRoot = null;
            mManualPartsNoticeText = null;
        }

        private void ManualPartsResetUiRefs()
        {
            mManualPartsModelText = null;
            mManualPartsReadinessText = null;
            mManualPartsPositionButton = null;
            mManualPartsEditBearing = null;
            mManualPartsCanPosition = false;
            mManualPartsPositionBlockReason = string.Empty;
        }

        private void ManualPartsClearBorrowedControls()
        {
            ManualPartsRestoreWheelFields();

            if (mManualPartsHiddenPositionGroups.Count > 0)
            {
                foreach (KeyValuePair<UIElement, Visibility> entry in mManualPartsHiddenPositionGroups)
                {
                    try
                    {
                        entry.Key.Visibility = entry.Value;
                    }
                    catch
                    {
                        // 恢复旧定位参数区可见性失败不应阻断归还输入页。
                    }
                }
                mManualPartsHiddenPositionGroups.Clear();
            }

            if (mManualPartsBorrowedInputGrid != null)
            {
                try
                {
                    if (mManualPartsTextHandler != null)
                        mManualPartsBorrowedInputGrid.RemoveHandler(TextBoxBase.TextChangedEvent, mManualPartsTextHandler);
                    if (mManualPartsSelectionHandler != null)
                        mManualPartsBorrowedInputGrid.RemoveHandler(Selector.SelectionChangedEvent, mManualPartsSelectionHandler);
                    if (mManualPartsClickHandler != null)
                        mManualPartsBorrowedInputGrid.RemoveHandler(ButtonBase.ClickEvent, mManualPartsClickHandler);
                }
                catch
                {
                    // 解绑旧参数页事件失败时仍继续移除宿主引用。
                }
                DetachElementFromParent(mManualPartsBorrowedInputGrid);
            }
            mManualPartsBorrowedInputGrid = null;
            mManualPartsTextHandler = null;
            mManualPartsSelectionHandler = null;
            mManualPartsClickHandler = null;

            if (mManualPartsBorrowedOutputGrid != null)
                DetachElementFromParent(mManualPartsBorrowedOutputGrid);
            mManualPartsBorrowedOutputGrid = null;

            if (mManualPartsWheelSource != null)
            {
                if (mManualPartsWheelSource.mInputPageGrid != null)
                    DetachElementFromParent(mManualPartsWheelSource.mInputPageGrid);
                mManualPartsWheelSource = null;
            }
        }

        private void ManualPartsRender()
        {
            if (mManualPartsContent == null)
                return;
            ManualPartsClearBorrowedControls();
            try
            {
                GetShaftSupportDesignPage()?.ClearManualPositionPreview();
            }
            catch
            {
                // 清理定位预览失败不应阻断重新渲染。
            }
            mManualPartsContent.Children.Clear();
            ManualPartsResetUiRefs();
            mManualPartsShowResults = false;
            mManualPartsActiveBearing = null;
            ManualPartsSetNotice(string.Empty, false);

            CTANBasicContentPageObj? target = mManualPartsActiveTarget;
            int side = mManualPartsActiveSide;

            if (target is CTANSlewingBearing slewing)
            {
                ManualPartsRenderNeedlePanel(slewing);
                return;
            }
            if (target is CTANBearing bearing
                && TryGetCurrentCrankSupportBearing(bearing, out CTANBearing? support)
                && support != null
                && IsShaftSupportManaged(support))
            {
                ManualPartsRenderSupportPanel(support);
                return;
            }
            if (target is CTANCycloidPinion pinion)
            {
                ManualPartsRenderCycloidPanel(pinion);
                return;
            }
            if (target is CTANInvGear gear)
            {
                ManualPartsRenderGearPanel(gear);
                return;
            }

            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (target == null || ReferenceEquals(target, system) || ReferenceEquals(target, system?.mCrankShaft))
            {
                if (target == null && (side == 1 || side == 2))
                    ManualPartsRenderEndPanel(side);
                else
                    ManualPartsRenderOverview();
                return;
            }
            ManualPartsRenderGenericPanel(target);
        }

        private void ManualPartsRerenderSupport()
        {
            if (mManualPartsContent == null || mManualPartsActiveBearing == null)
                return;
            ManualPartsClearBorrowedControls();
            try
            {
                GetShaftSupportDesignPage()?.ClearManualPositionPreview();
            }
            catch
            {
                // 清理定位预览失败不应阻断重新渲染。
            }
            mManualPartsContent.Children.Clear();
            ManualPartsResetUiRefs();
            ManualPartsSetNotice(string.Empty, false);
            ManualPartsRenderSupportPanel(mManualPartsActiveBearing);
        }

        private void ManualPartsRenderSupportPanel(CTANBearing bearing)
        {
            mManualPartsActiveBearing = bearing;
            int side = ResolveShaftSupportEnd(bearing);
            if (bearing.IsShaftReserve)
            {
                ManualPartsRenderReserveSupportPanel(bearing);
                return;
            }

            ShaftSupportPickerSnapshot snapshot;
            try
            {
                snapshot = CaptureShaftSupportPickerSnapshot();
            }
            catch
            {
                snapshot = new ShaftSupportPickerSnapshot();
            }

            if (side != 1 && side != 2)
            {
                ManualPartsRenderPendingSupportPanel(bearing, snapshot);
                return;
            }

            bool assembled = IsShaftSupportAssembled(bearing);
            if (!assembled && snapshot.HasContext)
            {
                ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
                assembled = state.Mounted.Count == 1 && ReferenceEquals(state.Mounted[0], bearing);
            }
            if (assembled)
                ManualPartsRenderMountedSupportPanel(bearing, side, snapshot);
            else
                ManualPartsRenderUnmountedSupportPanel(bearing, side, snapshot);
        }

        private void ManualPartsRenderPendingSupportPanel(CTANBearing bearing, ShaftSupportPickerSnapshot snapshot)
        {
            mManualPartsActiveBearing = bearing;
            mManualPartsEditBearing = bearing;
            StackPanel content = mManualPartsContent!;
            string customName = ManualPartsGetCustomSupportName(bearing);
            ManualPartsAddTitle(
                content,
                "待分配支承",
                string.IsNullOrWhiteSpace(customName) ? "尚未指定到左端或右端。" : customName);
            bool ready = HasShaftSupportGeometry(bearing);
            ManualPartsAddSummaryCard(
                content,
                "待分配 · 未装配",
                "型号尺寸：" + GetShaftSupportSummary(bearing),
                out mManualPartsModelText,
                ready ? "指定到左端或右端后即可定位装配。" : "指定端位后，在参数页完成选型并定位装配。");

            var actions = ManualPartsCreateWrapPanel();
            bool leftOk = ManualPartsCanAssignToEnd(snapshot, 1);
            bool rightOk = ManualPartsCanAssignToEnd(snapshot, 2);
            Button leftButton = ManualPartsCreateButton("用于左端", "ShellPrimaryButtonStyle", () => ManualPartsAssignSupport(bearing, 1));
            leftButton.IsEnabled = leftOk;
            leftButton.ToolTip = leftOk ? "指定为左端支承，再定位装配。" : "左端已占用或有未装支承。";
            Button rightButton = ManualPartsCreateButton("用于右端", "ShellPrimaryButtonStyle", () => ManualPartsAssignSupport(bearing, 2));
            rightButton.IsEnabled = rightOk;
            rightButton.ToolTip = rightOk ? "指定为右端支承，再定位装配。" : "右端已占用或有未装支承。";
            actions.Children.Add(leftButton);
            actions.Children.Add(rightButton);
            actions.Children.Add(ManualPartsCreateResultButton());
            content.Children.Add(actions);

            content.Children.Add(ManualPartsBuildParameterOrResultHost(bearing, attachHandlers: !mManualPartsShowResults));
            ManualPartsAddMoreExpander(content, bearing, 0);
            ManualPartsUpdateDynamicState();
        }

        private void ManualPartsRenderUnmountedSupportPanel(CTANBearing bearing, int side, ShaftSupportPickerSnapshot snapshot)
        {
            mManualPartsActiveBearing = bearing;
            mManualPartsEditBearing = bearing;
            StackPanel content = mManualPartsContent!;
            string role = ManualPartsSideRole(side);
            string customName = ManualPartsGetCustomSupportName(bearing);
            ManualPartsAddTitle(content, role + "支承", string.IsNullOrWhiteSpace(customName) ? null : customName);

            ShaftSupportPickerEndState? state = snapshot.HasContext
                ? (side == 1 ? snapshot.Left : snapshot.Right)
                : null;
            bool otherMounted = state != null
                && state.Mounted.Any(b => b != null && !ReferenceEquals(b, bearing));
            bool isUniqueDesignated = state != null
                && state.Designated.Count == 1
                && ReferenceEquals(state.Designated[0], bearing);
            string blockReason = string.Empty;
            if (!snapshot.HasContext)
                blockReason = "无法读取端位支承状态。";
            else if (state == null)
                blockReason = "无法读取" + role + "支承状态。";
            else if (state.Ambiguous)
                blockReason = role + "存在多个有效支承，请先处理同端冲突。";
            else if (otherMounted)
                blockReason = role + "已装配其他支承，请先处理同端冲突。";
            else if (!isUniqueDesignated)
                blockReason = "该支承不是" + role + "当前待定位对象。";

            mManualPartsCanPosition = string.IsNullOrEmpty(blockReason);
            mManualPartsPositionBlockReason = blockReason;

            bool ready = HasShaftSupportGeometry(bearing);
            ManualPartsAddSummaryCard(
                content,
                ready ? "未装配 · 已选型" : "未装配 · 待选型",
                "型号尺寸：" + GetShaftSupportSummary(bearing),
                out mManualPartsModelText,
                "位置：" + role);

            var actions = ManualPartsCreateWrapPanel();
            if (!mManualPartsShowResults)
            {
                Button positionButton = ManualPartsCreateButton("定位装配", "ShellPrimaryButtonStyle", () => ManualPartsEnterPositionMode(bearing, side));
                mManualPartsPositionButton = positionButton;
                actions.Children.Add(positionButton);
            }
            actions.Children.Add(ManualPartsCreateResultButton());
            content.Children.Add(actions);

            mManualPartsReadinessText = ManualPartsCreateText(string.Empty, "ShellAuxFontSize", "ShellMutedBrush", false, 0, 8);
            content.Children.Add(mManualPartsReadinessText);

            if (state != null)
            {
                var conflicts = state.Mounted
                    .Concat(state.Designated)
                    .Where(b => b != null && !ReferenceEquals(b, bearing))
                    .ToList();
                if (conflicts.Count > 0)
                    ManualPartsAddConflictCard(content, side, conflicts);
            }

            content.Children.Add(ManualPartsBuildParameterOrResultHost(bearing, attachHandlers: !mManualPartsShowResults));
            ManualPartsAddMoreExpander(content, bearing, side);
            ManualPartsUpdateDynamicState();
        }

        private void ManualPartsRenderMountedSupportPanel(CTANBearing bearing, int side, ShaftSupportPickerSnapshot snapshot)
        {
            mManualPartsActiveBearing = bearing;
            mManualPartsEditBearing = bearing;
            StackPanel content = mManualPartsContent!;
            string role = ManualPartsSideRole(side);
            string customName = ManualPartsGetCustomSupportName(bearing);

            string placement = ManualPartsFormatSupportPlacement(bearing, side);
            ManualPartsAddSummaryCard(
                content,
                "已装配",
                "型号尺寸：" + GetShaftSupportSummary(bearing),
                out mManualPartsModelText,
                "位置/朝向：" + placement);

            var actions = ManualPartsCreateWrapPanel();
            actions.Children.Add(ManualPartsCreateButton("卸下后重新定位", "ShellToolButtonStyle", () => ManualPartsRepositionBearing(bearing, side)));
            actions.Children.Add(ManualPartsCreateButton("仅卸下", "ShellToolButtonStyle", () => ManualPartsUnmountAndRefresh(bearing)));
            actions.Children.Add(ManualPartsCreateResultButton());
            content.Children.Add(actions);
            actions.ToolTip = "卸下保留全部参数，重新装配需要再次确认安装位置。";

            if (mManualPartsShowResults)
            {
                content.Children.Add(ManualPartsBuildParameterOrResultHost(bearing, attachHandlers: false));
            }
            else
            {
                content.Children.Add(ManualPartsBuildParameterOrResultHost(bearing, attachHandlers: true));
                ManualPartsUpdateDynamicState();
            }

            if (snapshot.HasContext)
            {
                ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
                var conflicts = state.Mounted
                    .Concat(state.Designated)
                    .Where(b => b != null && !ReferenceEquals(b, bearing))
                    .ToList();
                if (conflicts.Count > 0)
                    ManualPartsAddConflictCard(content, side, conflicts);
            }
            ManualPartsAddMoreExpander(content, bearing, side);
        }

        private void ManualPartsRenderReserveSupportPanel(CTANBearing bearing)
        {
            mManualPartsActiveBearing = bearing;
            mManualPartsEditBearing = bearing;
            StackPanel content = mManualPartsContent!;
            string customName = ManualPartsGetCustomSupportName(bearing);
            ManualPartsAddTitle(
                content,
                "备用支承",
                string.IsNullOrWhiteSpace(customName) ? "保留数据，不参与计算。" : customName);
            ManualPartsAddSummaryCard(
                content,
                "备用",
                "型号尺寸：" + GetShaftSupportSummary(bearing),
                out mManualPartsModelText,
                "位置：备用（不参与计算）");

            var actions = ManualPartsCreateWrapPanel();
            actions.Children.Add(ManualPartsCreateButton("从备用恢复", "ShellPrimaryButtonStyle", () => ManualPartsSetReserve(bearing, false)));
            content.Children.Add(actions);
            ManualPartsAddMoreExpander(content, bearing, 0);
        }

        private void ManualPartsRenderEndPanel(int side)
        {
            StackPanel content = mManualPartsContent!;
            string role = ManualPartsSideRole(side);
            ShaftSupportPickerSnapshot snapshot;
            try
            {
                snapshot = CaptureShaftSupportPickerSnapshot();
            }
            catch
            {
                snapshot = new ShaftSupportPickerSnapshot();
            }
            if (!snapshot.HasContext)
            {
                ManualPartsAddTitle(content, role + "支承");
                ManualPartsAddMessageCard(content, string.IsNullOrWhiteSpace(snapshot.Error)
                    ? "当前工程没有可管理的曲轴系支承。"
                    : snapshot.Error);
                return;
            }

            ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
            if (state.Ambiguous)
            {
                ManualPartsAddTitle(content, role + "支承", "存在冲突");
                var conflicts = state.Mounted.Concat(state.Designated).Where(b => b != null).ToList();
                ManualPartsAddConflictCard(content, side, conflicts);
                ManualPartsAddMoreExpander(content, null, side);
                return;
            }
            if (state.Mounted.Count == 1)
            {
                ManualPartsRenderSupportPanel(state.Mounted[0]);
                return;
            }
            if (state.Designated.Count == 1)
            {
                ManualPartsRenderSupportPanel(state.Designated[0]);
                return;
            }

            ManualPartsAddTitle(content, role + "支承", "空位");
            ManualPartsAddMessageCard(
                content,
                "尚未安装" + role + "支承。新建后在右侧选型并定位装配；也可在“更多操作”中使用待分配参数。");
            var actions = ManualPartsCreateWrapPanel();
            actions.Children.Add(ManualPartsCreateButton("新建" + role + "支承", "ShellPrimaryButtonStyle", () => ManualPartsCreateEndSupport(side)));
            content.Children.Add(actions);
            ManualPartsAddMoreExpander(content, null, side);
        }

        private void ManualPartsRenderOverview()
        {
            StackPanel content = mManualPartsContent!;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null)
            {
                ManualPartsAddTitle(content, "部件装配");
                ManualPartsAddMessageCard(content, "当前工程没有可用的曲轴系。");
                return;
            }

            ManualPartsAddTitle(content, "部件装配", "从左侧选择部件，或按下一项继续装配。");
            List<ManualPartsProgressItem> items = ManualPartsBuildProgressItems();
            int done = items.Count(item => item.Done);
            string progress = string.Empty;
            try
            {
                progress = ManualAssemblyProgress() ?? string.Empty;
            }
            catch
            {
                progress = string.Empty;
            }
            progress = progress.Trim();
            if (string.IsNullOrEmpty(progress))
            {
                progress = "装配 " + done.ToString(CultureInfo.InvariantCulture)
                    + "/" + items.Count.ToString(CultureInfo.InvariantCulture);
            }

            var card = ManualPartsCreateCard();
            var cardPanel = new StackPanel();
            cardPanel.Children.Add(ManualPartsCreateText(progress, "ShellBaseFontSize", "ShellInkBrush", true));
            if (items.Count > 0)
            {
                string breakdown = string.Join(" · ", items.Select(item => item.ShortLabel + " " + item.Status));
                cardPanel.Children.Add(ManualPartsCreateText(breakdown, "ShellAuxFontSize", "ShellMutedBrush", false, 4, 0));
            }
            card.Child = cardPanel;
            content.Children.Add(card);

            ManualPartsProgressItem? next = items.FirstOrDefault(item => !item.Done);
            if (next != null)
            {
                var nextPanel = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
                nextPanel.Children.Add(ManualPartsCreateText(
                    "下一项：" + next.Label + " · " + next.Status,
                    "ShellAuxFontSize",
                    "ShellMutedBrush"));
                var nextActions = ManualPartsCreateWrapPanel();
                nextActions.Margin = new Thickness(0, 6, 0, 0);
                ManualPartsProgressItem capturedNext = next;
                nextActions.Children.Add(ManualPartsCreateButton(
                    "处理" + capturedNext.Label,
                    "ShellPrimaryButtonStyle",
                    () => capturedNext.Navigate()));
                nextActions.Children.Add(ManualPartsCreateButton(
                    "进入检查",
                    "ShellToolButtonStyle",
                    () => GoManualStep(3)));
                nextPanel.Children.Add(nextActions);
                content.Children.Add(nextPanel);
            }
            else
            {
                content.Children.Add(ManualPartsCreateText(
                    "装配项齐全，可进入检查与计算。",
                    "ShellBaseFontSize",
                    "ShellAccentBrush",
                    true,
                    0,
                    8));
                var actions = ManualPartsCreateWrapPanel();
                actions.Children.Add(ManualPartsCreateButton("进入检查", "ShellPrimaryButtonStyle", () => GoManualStep(3)));
                content.Children.Add(actions);
            }
        }

        private List<ManualPartsProgressItem> ManualPartsBuildProgressItems()
        {
            var items = new List<ManualPartsProgressItem>();
            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            Shaft? shaft = system?.mCrankShaft?.mShaftDesignPage?.currentShaft;

            ShaftSupportPickerSnapshot? snapshot = null;
            try
            {
                snapshot = CaptureShaftSupportPickerSnapshot();
            }
            catch
            {
                snapshot = null;
            }

            void AddSupportItem(int side)
            {
                int capturedSide = side;
                string role = side == 1 ? "左端" : "右端";
                string status;
                bool done = false;
                if (snapshot == null || !snapshot.HasContext)
                {
                    status = "未知";
                }
                else
                {
                    ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
                    if (state.Ambiguous)
                    {
                        status = "冲突";
                    }
                    else if (state.Mounted.Count == 1)
                    {
                        status = "已装";
                        done = true;
                    }
                    else if (state.Designated.Count == 1)
                    {
                        status = state.Designated[0] != null && HasShaftSupportGeometry(state.Designated[0])
                            ? "待定位"
                            : "待选型";
                    }
                    else
                    {
                        status = "空位";
                    }
                }
                items.Add(new ManualPartsProgressItem
                {
                    Label = role + "支承",
                    ShortLabel = role,
                    Status = status,
                    Done = done,
                    Navigate = () => GoManualStep(2, capturedSide)
                });
            }

            CTANInvGear[]? fixedGears = root?.mInvGearPair?.mGears;
            CTANInvGear? fixedPlanet = fixedGears != null && fixedGears.Length > 1 ? fixedGears[1] : null;
            bool planetDone = fixedPlanet != null
                && ShaftAssemblyLinks.IsPageAssembledOnShaft(fixedPlanet, system, shaft, root);
            {
                CTANInvGear? capturedPlanet = fixedPlanet;
                items.Add(new ManualPartsProgressItem
                {
                    Label = "行星轮",
                    ShortLabel = "行星轮",
                    Status = fixedPlanet == null ? "缺少模型" : planetDone ? "已装" : "未装",
                    Done = planetDone,
                    Navigate = () =>
                    {
                        if (capturedPlanet != null)
                            GoManualStep(2, 0, capturedPlanet);
                        else
                            GoManualStep(2);
                    }
                });
            }

            AddSupportItem(1);

            CTANCycloidGearPair? cycloidPair = root?.mCycloidGearPair;
            CTANCycloidPinion[]? fixedWheels = cycloidPair?.mCycloidPinionList;
            CTANSlewingBearing[]? fixedNeedles = cycloidPair?.mSlewingBearingList;
            for (int i = 0; i < 2; i++)
            {
                CTANCycloidPinion? wheel = fixedWheels != null && fixedWheels.Length > i ? fixedWheels[i] : null;
                CTANSlewingBearing? needle = fixedNeedles != null && fixedNeedles.Length > i ? fixedNeedles[i] : null;
                bool wheelDone = wheel != null
                    && ShaftAssemblyLinks.IsPageAssembledOnShaft(wheel, system, shaft, root);
                bool needleDone = needle != null
                    && ShaftAssemblyLinks.IsPageAssembledOnShaft(needle, system, shaft, root);
                bool done = wheelDone && needleDone;
                string letter = i == 0 ? "A" : "B";
                string status = wheel == null
                    ? "缺少模型"
                    : done ? "已装" : wheelDone ? "缺配套滚针" : "未装";
                CTANCycloidPinion? capturedWheel = wheel;
                items.Add(new ManualPartsProgressItem
                {
                    Label = "摆线轮 " + letter,
                    ShortLabel = "摆线轮 " + letter,
                    Status = status,
                    Done = done,
                    Navigate = () =>
                    {
                        if (capturedWheel != null)
                            GoManualStep(2, 0, capturedWheel);
                        else
                            GoManualStep(2);
                    }
                });
            }

            AddSupportItem(2);
            return items;
        }

        private void ManualPartsRenderGenericPanel(CTANBasicContentPageObj target)
        {
            if (mManualPartsContent == null || target == null)
                return;
            StackPanel content = mManualPartsContent;
            string title = ManualPartsGetDisplayTitle(target);
            ManualPartsAddTitle(content, title, "参数编辑");
            if (target.mInputPageGrid != null)
            {
                content.Children.Add(ManualPartsHostInputGrid(target, attachSupportHandlers: false));
            }
            else
            {
                ManualPartsAddMessageCard(content, "该部件暂无可编辑参数。");
            }
        }

        private void ManualPartsRenderNeedlePanel(CTANSlewingBearing needle)
        {
            if (mManualPartsContent == null || needle == null)
                return;
            StackPanel content = mManualPartsContent;
            string letter = "A";
            if (TryGetShaftCycloidAliasIndex(needle, out int index, out bool isNeedle) && isNeedle)
                letter = GetShaftCycloidLetter(index);
            ManualPartsAddTitle(content, "摆线轮 " + letter + " 配套滚针", "仅编辑参数；装配与卸下随摆线轮。");

            var actions = ManualPartsCreateWrapPanel();
            CTANSlewingBearing capturedNeedle = needle;
            actions.Children.Add(ManualPartsCreateButton(
                "返回摆线轮 " + letter,
                "ShellToolButtonStyle",
                () => ManualPartsReturnToWheel(capturedNeedle, letter)));
            content.Children.Add(actions);
            content.Children.Add(ManualPartsHostInputGrid(needle, attachSupportHandlers: false));
        }

        private void ManualPartsRenderCycloidPanel(CTANCycloidPinion pinion)
        {
            if (mManualPartsContent == null || pinion == null)
                return;
            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (root == null || system == null || page == null)
            {
                ManualPartsAddMessageCard(mManualPartsContent, "当前工程没有可用的曲轴系。");
                return;
            }

            bool fixedSource = ShaftAssemblyLinks.FindFixedCycloidIndex(root, pinion) >= 0;
            CTANCycloidPinion? fixedWheel = fixedSource
                ? pinion
                : ManualPartsFindFixedCycloidForAlias(root, pinion);
            bool assembled = ManualPartsIsAssembled(pinion, root, system);

            if (!assembled && fixedWheel != null)
            {
                mManualPartsWheelSource = fixedWheel;
                CTANCycloidPinion capturedWheel = fixedWheel;
                FrameworkElement panel;
                try
                {
                    panel = page.BuildManualWheelPanel(fixedWheel, () => ManualPartsHandleWheelMounted(capturedWheel));
                }
                catch (Exception ex)
                {
                    mManualPartsWheelSource = null;
                    ManualPartsAddMessageCard(mManualPartsContent, "装配面板打开失败：" + ex.Message);
                    return;
                }
                if (panel != null)
                    mManualPartsContent.Children.Add(panel);
                return;
            }

            CTANCycloidPinion editWheel = pinion;
            if (fixedSource)
            {
                CTANCycloidPinion? alias = ManualPartsFindCycloidAlias(root, system, pinion);
                if (alias != null)
                    editWheel = alias;
            }
            bool editAssembled = ManualPartsIsAssembled(editWheel, root, system) || assembled;
            ManualPartsRenderWheelAliasPanel(pinion, editWheel, fixedWheel, isCycloid: true, assemblyInstalled: editAssembled);
        }

        private void ManualPartsRenderGearPanel(CTANInvGear gear)
        {
            if (mManualPartsContent == null || gear == null)
                return;
            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (root == null || system == null || page == null)
            {
                ManualPartsAddMessageCard(mManualPartsContent, "当前工程没有可用的曲轴系。");
                return;
            }

            bool fixedSource = ShaftAssemblyLinks.FindFixedGearIndex(root, gear) >= 0;
            CTANInvGear? fixedGear = fixedSource
                ? gear
                : ManualPartsFindFixedGearForAlias(root, gear);
            bool assembled = ManualPartsIsAssembled(gear, root, system);

            if (!assembled && fixedGear != null)
            {
                mManualPartsWheelSource = fixedGear;
                CTANInvGear capturedGear = fixedGear;
                FrameworkElement panel;
                try
                {
                    panel = page.BuildManualWheelPanel(fixedGear, () => ManualPartsHandleWheelMounted(capturedGear));
                }
                catch (Exception ex)
                {
                    mManualPartsWheelSource = null;
                    ManualPartsAddMessageCard(mManualPartsContent, "装配面板打开失败：" + ex.Message);
                    return;
                }
                if (panel != null)
                    mManualPartsContent.Children.Add(panel);
                return;
            }

            CTANInvGear editGear = gear;
            if (fixedSource)
            {
                CTANInvGear? alias = ManualPartsFindGearAlias(root, system, gear);
                if (alias != null)
                    editGear = alias;
            }
            bool editAssembled = ManualPartsIsAssembled(editGear, root, system) || assembled;
            ManualPartsRenderWheelAliasPanel(gear, editGear, fixedGear, isCycloid: false, assemblyInstalled: editAssembled);
        }

        private void ManualPartsRenderWheelAliasPanel(
            CTANBasicContentPageObj displayTarget,
            CTANBasicContentPageObj editPage,
            CTANBasicContentPageObj? fixedSource,
            bool isCycloid,
            bool assemblyInstalled)
        {
            if (mManualPartsContent == null || editPage == null)
                return;
            StackPanel content = mManualPartsContent;
            string label = ManualPartsDescribeWheelLabel(displayTarget, fixedSource, isCycloid);
            string subtitle = assemblyInstalled
                ? (isCycloid ? "已装配 · 含配套滚针" : "已装配")
                : "未装配";
            ManualPartsAddTitle(content, label, subtitle);

            var card = ManualPartsCreateCard();
            var cardPanel = new StackPanel();
            string info = isCycloid
                ? "卸下时联动卸下配套滚针；参数保留。"
                : "卸下仅解除装配；参数保留。";
            cardPanel.Children.Add(ManualPartsCreateText(info, "ShellAuxFontSize", "ShellMutedBrush"));
            card.Child = cardPanel;
            content.Children.Add(card);

            if (assemblyInstalled)
            {
                var actions = ManualPartsCreateWrapPanel();
                CTANBasicContentPageObj capturedAlias = editPage;
                CTANBasicContentPageObj? capturedFixed = fixedSource;
                Button unmount = ManualPartsCreateButton(
                    "卸下",
                    "ShellToolButtonStyle",
                    () => ManualPartsUnmountWheelAlias(capturedAlias, capturedFixed, isCycloid));
                unmount.ToolTip = isCycloid ? "卸下摆线轮及配套滚针，保留参数。" : "卸下齿轮，保留参数。";
                actions.Children.Add(unmount);
                if (isCycloid
                    && editPage is CTANCycloidPinion pinion
                    && FindShaftCycloidNeedleForWheel(pinion) is CTANSlewingBearing needle)
                {
                    actions.Children.Add(ManualPartsCreateButton(
                        "编辑配套滚针",
                        "ShellToolButtonStyle",
                        () => ManualPartsNavigateToTarget(needle)));
                }
                content.Children.Add(actions);
            }
            content.Children.Add(ManualPartsBuildWheelCompactFields(editPage, isCycloid));
        }

        private void ManualPartsRenderPositionPanel(CTANBearing bearing, int side)
        {
            if (mManualPartsContent == null || bearing == null)
                return;
            StackPanel content = mManualPartsContent;

            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null)
            {
                ManualPartsAddMessageCard(content, "当前没有可用的曲轴编辑页。");
            }
            else
            {
                FrameworkElement? panel = null;
                try
                {
                    panel = page.BuildManualPositionPanel(
                        bearing,
                        side,
                        () => ManualPartsHandlePositionConfirmed(bearing, side));
                }
                catch (Exception ex)
                {
                    ManualPartsAddMessageCard(content, "定位面板打开失败：" + ex.Message);
                }
                if (panel != null)
                    content.Children.Add(panel);
            }

            var bottomActions = ManualPartsCreateWrapPanel();
            bottomActions.Children.Add(ManualPartsCreateButton("返回编辑参数", "ShellToolButtonStyle", ManualPartsExitPositionMode));
            content.Children.Add(bottomActions);
        }

        private void ManualPartsExitPositionMode()
        {
            try
            {
                GetShaftSupportDesignPage()?.ClearManualPositionPreview();
            }
            catch
            {
                // 清理定位预览失败不应阻断返回编辑。
            }
            mManualPartsShowResults = false;
            ManualPartsRerenderSupport();
        }

        private void ManualPartsEnterPositionMode(CTANBearing bearing, int side)
        {
            if (mManualPartsContent == null || mManualPartsRoot == null || bearing == null)
                return;
            if (side != 1 && side != 2)
            {
                ManualPartsSetNotice("未指定有效的支承端。", true);
                return;
            }
            if (!IsShaftSupportManaged(bearing))
            {
                ManualPartsSetNotice("所选对象不属于当前曲轴系。", true);
                return;
            }
            if (!HasShaftSupportGeometry(bearing))
            {
                string message = "轴承类型与尺寸未就绪，无法定位装配。";
                ManualPartsSetNotice(message, true);
                ShowShaftSupportNotice(message);
                return;
            }
            if (IsShaftSupportAssembled(bearing))
            {
                ManualPartsSetNotice("该支承已装配；如需重新定位请先卸下并保留参数。", true);
                return;
            }
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null)
            {
                ManualPartsSetNotice("当前没有可用的曲轴编辑页。", true);
                return;
            }

            ShaftSupportPickerSnapshot snapshot;
            try
            {
                snapshot = CaptureShaftSupportPickerSnapshot();
            }
            catch
            {
                snapshot = new ShaftSupportPickerSnapshot();
            }
            if (snapshot.HasContext)
            {
                ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
                bool designated = state.Designated.Count == 1 && ReferenceEquals(state.Designated[0], bearing);
                if (state.Ambiguous || state.Mounted.Count > 0 || !designated)
                {
                    string message = ManualPartsSideRole(side) + "当前状态不可定位，请先处理同端冲突或端位。";
                    ManualPartsSetNotice(message, true);
                    ShowShaftSupportNotice(message);
                    return;
                }
            }

            mManualPartsActiveBearing = bearing;
            mManualPartsEditBearing = null;
            ManualPartsClearBorrowedControls();
            try
            {
                page.ClearManualPositionPreview();
            }
            catch
            {
                // 清理旧预览失败不应阻断进入定位。
            }
            mManualPartsContent.Children.Clear();
            ManualPartsResetUiRefs();
            mManualPartsShowResults = false;
            ManualPartsSetNotice(string.Empty, false);
            ManualPartsRenderPositionPanel(bearing, side);
        }

        private void ManualPartsHandlePositionConfirmed(CTANBearing bearing, int side)
        {
            try
            {
                GetShaftSupportDesignPage()?.ClearManualPositionPreview();
            }
            catch
            {
                // 清理定位预览失败不掩盖已完成的装配。
            }
            ManualPartsRefreshAfterMutation(ManualPartsSideRole(side) + "支承已定位装配。");
        }

        private void ManualPartsHandleWheelMounted(CTANBasicContentPageObj source)
        {
            if (source == null)
                return;
            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            CTANBasicContentPageObj? alias = null;
            if (root != null && system != null)
            {
                if (source is CTANInvGear gear)
                    alias = ManualPartsFindGearAlias(root, system, gear);
                else if (source is CTANCycloidPinion pinion)
                    alias = ManualPartsFindCycloidAlias(root, system, pinion);
            }
            mManualPartsWheelSource = null;
            string notice = source is CTANCycloidPinion
                ? "已装配摆线轮及配套滚针。"
                : "已装配齿轮。";
            if (alias != null)
                ManualPartsNavigateToTarget(alias, notice);
            else
                ManualPartsRefreshAfterMutation(notice);
        }

        private void ManualPartsUnmountWheelAlias(
            CTANBasicContentPageObj alias,
            CTANBasicContentPageObj? fixedSource,
            bool isCycloid)
        {
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null)
            {
                ManualPartsSetNoticeAndStatus("当前没有可用的曲轴编辑页。", true);
                return;
            }
            try
            {
                page.RemoveManualGraphic(alias);
            }
            catch (Exception ex)
            {
                ManualPartsSetNoticeAndStatus("卸下失败：" + ex.Message, true);
                return;
            }

            // 取消删除确认或未实际卸下时保持当前面板，不跳转。
            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            bool stillInstalled = ManualPartsIsAssembled(alias, root, system)
                || (fixedSource != null && ManualPartsIsAssembled(fixedSource, root, system));
            if (stillInstalled)
                return;

            string notice = isCycloid
                ? "已卸下摆线轮及配套滚针，参数已保留。"
                : "已卸下齿轮，参数已保留。";
            if (fixedSource != null)
                ManualPartsNavigateToTarget(fixedSource, notice);
            else
                ManualPartsRefreshAfterMutation(notice);
        }

        private void ManualPartsReturnToWheel(CTANSlewingBearing needle, string letter)
        {
            CTANCycloidPinion? wheel = FindShaftCycloidWheelForNeedle(needle);
            if (wheel == null)
            {
                ManualPartsSetNoticeAndStatus("未找到摆线轮 " + letter + "。", true);
                return;
            }
            ManualPartsNavigateToTarget(wheel);
        }

        private void ManualPartsCreateEndSupport(int side)
        {
            string role = ManualPartsSideRole(side);
            if (!TryCreateShaftEndSupport(side, out CTANBearing? created, out string error) || created == null)
            {
                string detail = string.IsNullOrWhiteSpace(error) ? "未返回对象。" : error.Trim();
                ManualPartsSetNoticeAndStatus("新建" + role + "支承失败：" + detail, true);
                return;
            }
            ManualPartsNavigateToTarget(created, "已新建" + role + "支承。");
        }

        private void ManualPartsAssignSupport(CTANBearing bearing, int side)
        {
            if (bearing == null)
                return;
            string role = ManualPartsSideRole(side);
            if (!TryAssignShaftSupportRole(bearing, side, out string error))
            {
                string detail = string.IsNullOrWhiteSpace(error) ? "所选支承不可用。" : error.Trim();
                ManualPartsSetNoticeAndStatus("指定" + role + "失败：" + detail, true);
                return;
            }
            ManualPartsRefreshAfterMutation("已指定为" + role + "支承。");
        }

        private void ManualPartsSetReserve(CTANBearing bearing, bool reserve)
        {
            if (bearing == null)
                return;
            if (!TrySetShaftSupportReserve(bearing, reserve, out string error))
            {
                string prefix = reserve ? "设为备用失败：" : "从备用恢复失败：";
                string detail = string.IsNullOrWhiteSpace(error) ? "操作未完成。" : error.Trim();
                ManualPartsSetNoticeAndStatus(prefix + detail, true);
                return;
            }
            ManualPartsRefreshAfterMutation(reserve ? "已设为备用。" : "已从备用恢复。");
        }

        private void ManualPartsMoveAllUnassignedToReserve(List<CTANBearing> unassigned)
        {
            if (!TryMoveUnassignedShaftSupportsToReserve(unassigned, out int movedCount, out string error))
            {
                string detail = string.IsNullOrWhiteSpace(error) ? "操作未完成。" : error.Trim();
                ManualPartsSetNoticeAndStatus("全部转为备用失败：" + detail, true);
                return;
            }
            ManualPartsRefreshAfterMutation(
                "已将 " + movedCount.ToString(CultureInfo.InvariantCulture) + " 个待分配支承设为备用。");
        }

        private void ManualPartsUnmountAndRefresh(CTANBearing bearing)
        {
            if (bearing == null)
                return;
            int side = ResolveShaftSupportEnd(bearing);
            if (!ManualPartsUnmountBearing(bearing, out string error))
            {
                string detail = string.IsNullOrWhiteSpace(error) ? "未能解除支承装配。" : error.Trim();
                ManualPartsSetNoticeAndStatus("卸下失败：" + detail, true);
                return;
            }
            string role = side == 1 || side == 2 ? ManualPartsSideRole(side) + "支承" : "支承";
            ManualPartsRefreshAfterMutation(role + "已卸下，参数已保留。");
        }

        private void ManualPartsRepositionBearing(CTANBearing bearing, int side)
        {
            if (bearing == null)
                return;
            int resolvedSide = side == 1 || side == 2 ? side : ResolveShaftSupportEnd(bearing);
            if (!ManualPartsUnmountBearing(bearing, out string error))
            {
                string detail = string.IsNullOrWhiteSpace(error) ? "未能解除支承装配。" : error.Trim();
                ManualPartsSetNoticeAndStatus("重新定位前卸下失败：" + detail, true);
                return;
            }
            ShowShaftSupportNotice("已卸下并保留参数，请确认新的定位。");

            int version = mManualPartsBuildVersion;
            try
            {
                RefreshShaftSupportUi();
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("刷新真实对象失败：" + ex.Message, true);
            }
            try
            {
                RefreshManualWorkspace();
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("刷新界面失败：" + ex.Message, true);
            }
            if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
            {
                mManualPartsActiveTarget = bearing;
                mManualPartsActiveSide = 0;
                ManualPartsRender();
            }

            if ((resolvedSide == 1 || resolvedSide == 2)
                && ReferenceEquals(mManualPartsActiveBearing, bearing)
                && mManualPartsRoot != null)
            {
                if (HasShaftSupportGeometry(bearing))
                {
                    ManualPartsEnterPositionMode(bearing, resolvedSide);
                }
                else
                {
                    ManualPartsSetNoticeAndStatus("轴承类型与尺寸未就绪，未能进入定位装配。", true);
                }
            }
        }

        private bool ManualPartsUnmountBearing(CTANBearing bearing, out string error)
        {
            error = string.Empty;
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null)
            {
                error = "当前工程没有可用的曲轴系。";
                return false;
            }
            Shaft? shaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (!ShaftAssemblyLinks.TryUnmountSupportBearing(bearing, root, system, shaft, out error))
                return false;
            try
            {
                page.RefreshWorkspaceDrawing();
                page.NotifyModelChanged();
            }
            catch
            {
                // 绘制/通知刷新失败不改变已完成的卸下结果。
            }
            return true;
        }

        private void ManualPartsDeleteBearingAction(CTANBearing bearing)
        {
            if (bearing == null)
                return;
            int side = ResolveShaftSupportEnd(bearing);
            bool wasTarget = ReferenceEquals(mManualPartsActiveTarget, bearing);
            if (bearing.IsShaftReserve)
                side = 0;

            if (!ManualPartsConfirmAndDeleteBearing(bearing, out string error))
            {
                if (!string.IsNullOrWhiteSpace(error))
                    ManualPartsSetNoticeAndStatus("永久删除失败：" + error.Trim(), true);
                return;
            }

            string notice = "已永久删除支承及参数。";
            if (wasTarget)
            {
                if (side == 1 || side == 2)
                    ManualPartsNavigateToSide(side, notice);
                else
                    ManualPartsNavigateToOverview(notice);
            }
            else
            {
                ManualPartsRefreshAfterMutation(notice);
            }
        }

        private bool ManualPartsConfirmAndDeleteBearing(CTANBearing bearing, out string error)
        {
            error = string.Empty;
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null)
            {
                error = "当前工程没有可用的曲轴系。";
                return false;
            }
            if (bearing == null
                || bearing is CTANSlewingBearing
                || ShaftAssemblyLinks.IsFixedMainModelPage(bearing, root))
            {
                error = "该对象不能永久删除。";
                return false;
            }
            string header = GetShaftSupportName(bearing);
            if (!RVReducerDesignApp.Views.ShellShaftDeleteDialog.ConfirmPermanentBearing(Window.GetWindow(this), header))
                return false;

            bool changed = false;
            object? graphic = ShaftAssemblyLinks.GetCanvasGraphic(bearing);
            bool graphicSharedWithFixed = false;
            if (graphic != null)
            {
                foreach (CTANBasicContentPageObj other in
                    ShaftAssemblyLinks.FindPagesByCanvasGraphic(graphic, root, system))
                {
                    if (!ReferenceEquals(other, bearing)
                        && ShaftAssemblyLinks.IsFixedMainModelPage(other, root))
                    {
                        graphicSharedWithFixed = true;
                        break;
                    }
                }
            }
            if (graphic != null && !graphicSharedWithFixed)
            {
                Shaft? shaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
                if (graphic is DrawBearing drawBearing
                    && shaft?.Bearings != null
                    && shaft.Bearings.Remove(drawBearing))
                {
                    changed = true;
                    ShaftAssemblyLinks.RenumberShaftComponents(shaft);
                }
                if (ShaftAssemblyLinks.DetachGraphicAndCleanup(graphic, root, system))
                    changed = true;
            }
            if (system.mBearingList != null && system.mBearingList.Remove(bearing))
                changed = true;
            if (ShaftAssemblyLinks.RemoveDynamicPage(bearing, root, system))
                changed = true;
            system.mBearingCount = system.mBearingList?.Count ?? 0;

            if (changed)
            {
                try
                {
                    page.RefreshWorkspaceDrawing();
                    page.NotifyModelChanged();
                    system.mTreeViewItem?.RaiseEvent(
                        new RoutedEventArgs(BearingMenuHelper.ListChangedEvent, system.mTreeViewItem));
                }
                catch
                {
                    // 删除已完成，刷新失败不改变删除结果。
                }
            }
            if (!changed)
            {
                error = "未找到可删除的支承对象。";
                return false;
            }
            return true;
        }

        private void ManualPartsRefreshAfterMutation(string? successNotice = null)
        {
            if (!string.IsNullOrWhiteSpace(successNotice))
                ShowShaftSupportNotice(successNotice!);
            int version = mManualPartsBuildVersion;
            try
            {
                RefreshShaftSupportUi();
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("刷新真实对象失败：" + ex.Message, true);
            }
            try
            {
                RefreshManualWorkspace();
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("刷新界面失败：" + ex.Message, true);
            }
            if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
                ManualPartsRender();
        }

        private void ManualPartsNavigateToTarget(CTANBasicContentPageObj target, string? successNotice = null)
        {
            if (target == null)
                return;
            if (!string.IsNullOrWhiteSpace(successNotice))
                ShowShaftSupportNotice(successNotice!);
            int version = mManualPartsBuildVersion;
            try
            {
                RefreshShaftSupportUi();
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("刷新真实对象失败：" + ex.Message, true);
            }
            try
            {
                GoManualStep(2, 0, target);
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("切换部件失败：" + ex.Message, true);
            }
            if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
            {
                try
                {
                    RefreshManualWorkspace();
                }
                catch
                {
                    // 刷新失败时仍尽量更新当前面板。
                }
                if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
                {
                    mManualPartsActiveTarget = target;
                    mManualPartsActiveSide = 0;
                    ManualPartsRender();
                }
            }
        }

        private void ManualPartsNavigateToSide(int side, string? successNotice = null)
        {
            if (side != 1 && side != 2)
            {
                ManualPartsNavigateToOverview(successNotice);
                return;
            }
            if (!string.IsNullOrWhiteSpace(successNotice))
                ShowShaftSupportNotice(successNotice!);
            int version = mManualPartsBuildVersion;
            try
            {
                RefreshShaftSupportUi();
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("刷新真实对象失败：" + ex.Message, true);
            }
            try
            {
                GoManualStep(2, side);
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("切换端位失败：" + ex.Message, true);
            }
            if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
            {
                try
                {
                    RefreshManualWorkspace();
                }
                catch
                {
                    // 刷新失败时仍尽量更新当前面板。
                }
                if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
                {
                    mManualPartsActiveTarget = null;
                    mManualPartsActiveSide = side;
                    ManualPartsRender();
                }
            }
        }

        private void ManualPartsNavigateToOverview(string? successNotice = null)
        {
            if (!string.IsNullOrWhiteSpace(successNotice))
                ShowShaftSupportNotice(successNotice!);
            int version = mManualPartsBuildVersion;
            try
            {
                RefreshShaftSupportUi();
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("刷新真实对象失败：" + ex.Message, true);
            }
            try
            {
                GoManualStep(2);
            }
            catch (Exception ex)
            {
                ManualPartsSetNotice("切换部件总览失败：" + ex.Message, true);
            }
            if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
            {
                try
                {
                    RefreshManualWorkspace();
                }
                catch
                {
                    // 刷新失败时仍尽量更新当前面板。
                }
                if (version == mManualPartsBuildVersion && mManualPartsRoot != null)
                {
                    mManualPartsActiveTarget = null;
                    mManualPartsActiveSide = 0;
                    ManualPartsRender();
                }
            }
        }

        private void ManualPartsAddMoreExpander(StackPanel content, CTANBearing? currentBearing, int sideHint)
        {
            ShaftSupportPickerSnapshot snapshot;
            try
            {
                snapshot = CaptureShaftSupportPickerSnapshot();
            }
            catch
            {
                snapshot = new ShaftSupportPickerSnapshot();
            }

            var body = new StackPanel { Orientation = Orientation.Vertical };
            bool hasContent = false;

            if (currentBearing != null)
            {
                hasContent = true;
                var currentActions = ManualPartsCreateWrapPanel();
                if (currentBearing.IsShaftReserve)
                {
                    // 主面板已提供“从备用恢复”，此处保留删除入口。
                }
                else if (!IsShaftSupportAssembled(currentBearing))
                {
                    CTANBearing captured = currentBearing;
                    currentActions.Children.Add(ManualPartsCreateButton(
                        "设为备用",
                        "ShellToolButtonStyle",
                        () => ManualPartsSetReserve(captured, true)));
                }
                CTANBearing capturedDelete = currentBearing;
                currentActions.Children.Add(ManualPartsCreateButton(
                    "永久删除",
                    "ShellExitButtonStyle",
                    () => ManualPartsDeleteBearingAction(capturedDelete)));
                body.Children.Add(currentActions);
            }

            if (snapshot.HasContext)
            {
                int scopeSide = sideHint == 1 || sideHint == 2
                    ? sideHint
                    : (currentBearing != null ? ResolveShaftSupportEnd(currentBearing) : 0);
                if (scopeSide == 1 || scopeSide == 2)
                {
                    ShaftSupportPickerEndState endState = scopeSide == 1 ? snapshot.Left : snapshot.Right;
                    List<CTANBearing> endConflicts = endState.Mounted
                        .Concat(endState.Designated)
                        .Where(b => b != null && (currentBearing == null || !ReferenceEquals(b, currentBearing)))
                        .ToList();
                    if (endConflicts.Count > 0)
                    {
                        hasContent = true;
                        body.Children.Add(ManualPartsCreateSectionLabel(ManualPartsSideRole(scopeSide) + "其他支承"));
                        foreach (CTANBearing conflict in endConflicts)
                        {
                            CTANBearing capturedConflict = conflict;
                            bool conflictAssembled = IsShaftSupportAssembled(conflict);
                            string summary = GetShaftSupportSummary(conflict);
                            string status = GetShaftSupportStatusText(conflict, out _, out _);
                            var rowCard = ManualPartsCreateCard();
                            rowCard.Padding = new Thickness(8, 7, 8, 7);
                            rowCard.Margin = new Thickness(0, 4, 0, 4);
                            var rowPanel = new StackPanel();
                            string text = string.Equals(summary, status, StringComparison.Ordinal)
                                ? summary
                                : summary + " · " + status;
                            rowPanel.Children.Add(ManualPartsCreateText(text, "ShellAuxFontSize", "ShellInkBrush"));
                            var rowActions = ManualPartsCreateWrapPanel();
                            rowActions.Margin = new Thickness(0, 4, 0, 0);
                            rowActions.Children.Add(ManualPartsCreateButton(
                                "处理",
                                "ShellToolButtonStyle",
                                () => ManualPartsNavigateToTarget(capturedConflict)));
                            if (conflictAssembled)
                            {
                                rowActions.Children.Add(ManualPartsCreateButton(
                                    "卸下",
                                    "ShellToolButtonStyle",
                                    () => ManualPartsUnmountAndRefresh(capturedConflict)));
                            }
                            else
                            {
                                rowActions.Children.Add(ManualPartsCreateButton(
                                    "设为备用",
                                    "ShellToolButtonStyle",
                                    () => ManualPartsSetReserve(capturedConflict, true)));
                            }
                            rowPanel.Children.Add(rowActions);
                            rowCard.Child = rowPanel;
                            body.Children.Add(rowCard);
                        }
                    }
                }

                List<CTANBearing> unassignedOthers = snapshot.Unassigned;
                if (currentBearing != null
                    && snapshot.Unassigned.Any(b => b != null && ReferenceEquals(b, currentBearing)))
                {
                    unassignedOthers = snapshot.Unassigned
                        .Where(b => b != null && !ReferenceEquals(b, currentBearing))
                        .ToList();
                }
                if (unassignedOthers.Count > 0)
                {
                    hasContent = true;
                    body.Children.Add(ManualPartsCreateSectionLabel(
                        "待分配（" + unassignedOthers.Count.ToString(CultureInfo.InvariantCulture) + "）"));
                    foreach (CTANBearing other in unassignedOthers)
                    {
                        body.Children.Add(ManualPartsBuildCompactSupportRow(
                            other,
                            snapshot,
                            includeAssign: true,
                            includeReserve: true,
                            includeRestore: false));
                    }
                }
                if (snapshot.Unassigned.Count > 1)
                {
                    hasContent = true;
                    List<CTANBearing> snapshotUnassigned = snapshot.Unassigned.ToList();
                    Button batchButton = ManualPartsCreateButton(
                        "全部转为备用（" + snapshotUnassigned.Count.ToString(CultureInfo.InvariantCulture) + "）",
                        "ShellToolButtonStyle",
                        () => ManualPartsMoveAllUnassignedToReserve(snapshotUnassigned));
                    batchButton.ToolTip = "备用参数可恢复，不参与计算。";
                    body.Children.Add(batchButton);
                }

                List<CTANBearing> reserves = snapshot.Reserve;
                if (currentBearing != null
                    && currentBearing.IsShaftReserve
                    && snapshot.Reserve.Any(b => b != null && ReferenceEquals(b, currentBearing)))
                {
                    reserves = snapshot.Reserve
                        .Where(b => b != null && !ReferenceEquals(b, currentBearing))
                        .ToList();
                }
                if (reserves.Count > 0)
                {
                    hasContent = true;
                    body.Children.Add(ManualPartsCreateSectionLabel(
                        "备用（" + reserves.Count.ToString(CultureInfo.InvariantCulture) + "）"));
                    foreach (CTANBearing reserve in reserves)
                    {
                        body.Children.Add(ManualPartsBuildCompactSupportRow(
                            reserve,
                            snapshot,
                            includeAssign: false,
                            includeReserve: false,
                            includeRestore: true));
                    }
                }
            }

            if (!hasContent)
            {
                body.Children.Add(ManualPartsCreateText(
                    "暂无待分配或备用支承。",
                    "ShellAuxFontSize",
                    "ShellMutedBrush",
                    false,
                    2,
                    0));
            }

            var expander = new Expander
            {
                Header = ManualPartsCreateText("更多操作", "ShellAuxFontSize", "ShellMutedBrush", true),
                Content = body,
                IsExpanded = false,
                Margin = new Thickness(0, 2, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0)
            };
            if (TryFindResource("ShellParameterExpanderStyle") is Style expanderStyle)
                expander.Style = expanderStyle;
            AutomationProperties.SetName(expander, "更多操作");
            content.Children.Add(expander);
        }

        private FrameworkElement ManualPartsBuildCompactSupportRow(
            CTANBearing bearing,
            ShaftSupportPickerSnapshot snapshot,
            bool includeAssign,
            bool includeReserve,
            bool includeRestore)
        {
            var card = ManualPartsCreateCard();
            card.Padding = new Thickness(8, 7, 8, 7);
            card.Margin = new Thickness(0, 4, 0, 4);
            var panel = new StackPanel();

            string summary = GetShaftSupportSummary(bearing);
            string status = GetShaftSupportStatusText(bearing, out _, out _);
            string desc = string.Equals(summary, status, StringComparison.Ordinal)
                ? summary
                : summary + " · " + status;
            string customName = ManualPartsGetCustomSupportName(bearing);
            if (!string.IsNullOrWhiteSpace(customName))
                desc = customName + " · " + desc;
            panel.Children.Add(ManualPartsCreateText(desc, "ShellAuxFontSize", "ShellInkBrush"));

            var actions = ManualPartsCreateWrapPanel();
            actions.Margin = new Thickness(0, 4, 0, 0);
            if (includeAssign)
            {
                bool leftOk = ManualPartsCanAssignToEnd(snapshot, 1);
                bool rightOk = ManualPartsCanAssignToEnd(snapshot, 2);
                CTANBearing captured = bearing;
                Button leftButton = ManualPartsCreateButton("用于左端", "ShellToolButtonStyle", () => ManualPartsAssignSupport(captured, 1));
                leftButton.IsEnabled = leftOk;
                leftButton.ToolTip = leftOk ? null : "左端已占用或有未装支承。";
                Button rightButton = ManualPartsCreateButton("用于右端", "ShellToolButtonStyle", () => ManualPartsAssignSupport(captured, 2));
                rightButton.IsEnabled = rightOk;
                rightButton.ToolTip = rightOk ? null : "右端已占用或有未装支承。";
                actions.Children.Add(leftButton);
                actions.Children.Add(rightButton);
            }
            if (includeReserve)
            {
                CTANBearing captured = bearing;
                actions.Children.Add(ManualPartsCreateButton(
                    "设为备用",
                    "ShellToolButtonStyle",
                    () => ManualPartsSetReserve(captured, true)));
            }
            if (includeRestore)
            {
                CTANBearing captured = bearing;
                actions.Children.Add(ManualPartsCreateButton(
                    "从备用恢复",
                    "ShellToolButtonStyle",
                    () => ManualPartsSetReserve(captured, false)));
            }
            panel.Children.Add(actions);
            card.Child = panel;
            return card;
        }

        private void ManualPartsAddConflictCard(StackPanel content, int side, List<CTANBearing> conflicts)
        {
            if (conflicts == null || conflicts.Count == 0)
                return;
            string role = ManualPartsSideRole(side);
            var card = ManualPartsCreateCard();
            card.SetResourceReference(Border.BackgroundProperty, "ShellAccentSoftBrush");
            var panel = new StackPanel();
            panel.Children.Add(ManualPartsCreateText(
                role + "存在多个有效支承，请保留一个并处理其余。",
                "ShellAuxFontSize",
                "ShellInkBrush",
                true));
            foreach (CTANBearing other in conflicts)
            {
                if (other == null)
                    continue;
                CTANBearing captured = other;
                var row = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
                string summary = GetShaftSupportSummary(other);
                string status = GetShaftSupportStatusText(other, out bool assembled, out _);
                string label = string.Equals(summary, status, StringComparison.Ordinal)
                    ? summary
                    : summary + " · " + status;
                row.Children.Add(ManualPartsCreateText(label, "ShellAuxFontSize", "ShellInkBrush"));

                var rowActions = ManualPartsCreateWrapPanel();
                rowActions.Margin = new Thickness(0, 4, 0, 0);
                rowActions.Children.Add(ManualPartsCreateButton(
                    "处理",
                    "ShellToolButtonStyle",
                    () => ManualPartsNavigateToTarget(captured)));
                if (assembled)
                {
                    rowActions.Children.Add(ManualPartsCreateButton(
                        "卸下",
                        "ShellToolButtonStyle",
                        () => ManualPartsUnmountAndRefresh(captured)));
                }
                else
                {
                    rowActions.Children.Add(ManualPartsCreateButton(
                        "设为备用",
                        "ShellToolButtonStyle",
                        () => ManualPartsSetReserve(captured, true)));
                }
                row.Children.Add(rowActions);
                panel.Children.Add(row);
            }
            card.Child = panel;
            content.Children.Add(card);
        }

        private FrameworkElement ManualPartsBuildParameterOrResultHost(CTANBasicContentPageObj owner, bool attachHandlers)
        {
            if (mManualPartsShowResults)
                return ManualPartsHostOutputGrid(owner!);
            return ManualPartsHostInputGrid(owner!, attachHandlers);
        }

        private FrameworkElement ManualPartsHostInputGrid(CTANBasicContentPageObj owner, bool attachSupportHandlers)
        {
            if (owner?.mInputPageGrid == null)
            {
                var messageCard = ManualPartsCreateCard();
                messageCard.Child = ManualPartsCreateText("该部件没有可编辑的参数页。", "ShellAuxFontSize", "ShellMutedBrush");
                return messageCard;
            }
            CTANGrid grid = owner.mInputPageGrid;
            if (owner is CTANBearing support && owner is not CTANSlewingBearing
                && TryGetCurrentCrankSupportBearing(support, out _))
                Views.ShellShaftBearingProperties.Install(support);
            DetachElementFromParent(grid);
            ManualPartsHideEndBearingPositionGroups(owner);
            grid.HorizontalAlignment = HorizontalAlignment.Stretch;
            grid.VerticalAlignment = VerticalAlignment.Top;
            grid.Margin = new Thickness(0);
            mManualPartsBorrowedInputGrid = grid;

            if (attachSupportHandlers)
            {
                mManualPartsTextHandler = ManualPartsGrid_TextChanged;
                mManualPartsSelectionHandler = ManualPartsGrid_SelectionChanged;
                mManualPartsClickHandler = ManualPartsGrid_Click;
                grid.AddHandler(TextBoxBase.TextChangedEvent, mManualPartsTextHandler);
                grid.AddHandler(Selector.SelectionChangedEvent, mManualPartsSelectionHandler);
                grid.AddHandler(ButtonBase.ClickEvent, mManualPartsClickHandler);
            }

            var scroll = new ScrollViewer
            {
                Content = grid,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(0)
            };
            if (owner is CTANBearing supportOwner && owner is not CTANSlewingBearing
                && TryGetCurrentCrankSupportBearing(supportOwner, out _) && mShaftDetailsViewport != null)
            {
                scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                grid.SetBinding(FrameworkElement.WidthProperty,
                    new Binding(nameof(ScrollViewer.ViewportWidth))
                    {
                        Source = mShaftDetailsViewport, Mode = BindingMode.OneWay,
                        Converter = new ManualPartsWidthInsetConverter(24)
                    });
            }
            return scroll;
        }

        private void ManualPartsHideEndBearingPositionGroups(CTANBasicContentPageObj owner)
        {
            if (!(owner is CTANBearing bearing) || owner is CTANSlewingBearing)
                return;
            int side = ResolveShaftSupportEnd(bearing);
            if (side != 1 && side != 2)
                return;
            CTANGrid[]? tables = bearing.mBearingInputGridList;
            if (tables == null)
                return;
            foreach (CTANGrid table in tables)
            {
                if (table == null)
                    continue;
                foreach (UIElement group in table.Children.OfType<UIElement>().Where(x => Grid.GetRow(x) == 3))
                {
                    mManualPartsHiddenPositionGroups.Add(new KeyValuePair<UIElement, Visibility>(group, group.Visibility));
                    group.Visibility = Visibility.Collapsed;
                }
            }
        }

        private FrameworkElement ManualPartsHostOutputGrid(CTANBasicContentPageObj owner)
        {
            if (owner?.mOutputPageGrid == null)
                return ManualPartsHostInputGrid(owner!, attachSupportHandlers: false);
            CTANGrid grid = owner.mOutputPageGrid;
            DetachElementFromParent(grid);
            mManualPartsBorrowedOutputGrid = grid;
            grid.HorizontalAlignment = HorizontalAlignment.Stretch;
            grid.VerticalAlignment = VerticalAlignment.Stretch;

            var border = new Border
            {
                Height = 280,
                Margin = new Thickness(0, 0, 0, 8),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            border.SetResourceReference(Border.BackgroundProperty, "ShellDataIslandBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            border.Child = grid;
            return border;
        }

        private Button ManualPartsCreateResultButton()
        {
            string text = mManualPartsShowResults ? "返回参数编辑" : "查看推荐结果";
            return ManualPartsCreateButton(text, "ShellToolButtonStyle", () =>
            {
                mManualPartsShowResults = !mManualPartsShowResults;
                ManualPartsRerenderSupport();
            });
        }

        private void ManualPartsGrid_TextChanged(object sender, TextChangedEventArgs e)
        {
            ManualPartsUpdateDynamicState();
        }

        private void ManualPartsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ManualPartsUpdateDynamicState();
        }

        private void ManualPartsGrid_Click(object sender, RoutedEventArgs e)
        {
            ManualPartsUpdateDynamicState();
        }

        private void ManualPartsUpdateDynamicState()
        {
            try
            {
                CTANBearing? bearing = mManualPartsEditBearing;
                if (bearing == null)
                    return;
                if (mManualPartsModelText != null)
                    mManualPartsModelText.Text = "型号尺寸：" + GetShaftSupportSummary(bearing);
                if (mManualPartsReadinessText == null && mManualPartsPositionButton == null)
                    return;

                bool ready = HasShaftSupportGeometry(bearing);
                string blockReason = mManualPartsPositionBlockReason ?? string.Empty;
                if (mManualPartsReadinessText != null)
                {
                    if (!string.IsNullOrEmpty(blockReason))
                        mManualPartsReadinessText.Text = blockReason;
                    else
                        mManualPartsReadinessText.Text = ready
                            ? "类型与尺寸已就绪，可定位装配。"
                            : "待选型：从数据库导入、轴承推荐或填写尺寸。";
                    mManualPartsReadinessText.SetResourceReference(
                        TextBlock.ForegroundProperty,
                        (!string.IsNullOrEmpty(blockReason) || !ready) ? "ShellMutedBrush" : "ShellAccentBrush");
                }
                if (mManualPartsPositionButton != null)
                {
                    bool enabled = ready && mManualPartsCanPosition && string.IsNullOrEmpty(blockReason);
                    mManualPartsPositionButton.IsEnabled = enabled;
                    mManualPartsPositionButton.ToolTip = !string.IsNullOrEmpty(blockReason)
                        ? blockReason
                        : ready ? "进入定位装配。" : "先完成轴承类型与尺寸。";
                }
            }
            catch
            {
                // 参数页输入事件中的显示刷新失败不影响原参数绑定。
            }
        }

        private bool ManualPartsCanAssignToEnd(ShaftSupportPickerSnapshot snapshot, int side)
        {
            if (snapshot == null || !snapshot.HasContext || (side != 1 && side != 2))
                return false;
            ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
            return !state.Ambiguous && state.Mounted.Count == 0 && state.Designated.Count == 0;
        }

        private static bool ManualPartsIsAssembled(
            CTANBasicContentPageObj page,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            if (page == null || root == null || system == null)
                return false;
            Shaft? shaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
            try
            {
                return ShaftAssemblyLinks.IsPageAssembledOnShaft(page, system, shaft, root);
            }
            catch
            {
                return false;
            }
        }

        private static bool ManualPartsSharesSource(CTANBasicContentPageObj? first, CTANBasicContentPageObj? second)
        {
            if (first == null || second == null)
                return false;
            if (first.mDataStorageDict != null && ReferenceEquals(first.mDataStorageDict, second.mDataStorageDict))
                return true;
            if (first.mInputPageGrid != null && ReferenceEquals(first.mInputPageGrid, second.mInputPageGrid))
                return true;
            return false;
        }

        private static CTANInvGear? ManualPartsFindFixedGearForAlias(CTANRVSet root, CTANInvGear? alias)
        {
            if (alias == null || root.mInvGearPair?.mGears == null)
                return null;
            foreach (CTANInvGear candidate in root.mInvGearPair.mGears)
            {
                if (candidate != null && ReferenceEquals(candidate, alias))
                    return candidate;
                if (candidate != null && ManualPartsSharesSource(candidate, alias))
                    return candidate;
            }
            return null;
        }

        private static CTANInvGear? ManualPartsFindGearAlias(
            CTANRVSet root,
            CTANCrankShaftSystem system,
            CTANInvGear fixedGear)
        {
            if (root == null || system == null || fixedGear == null)
                return null;
            List<CTANInvGear>? list = system.mCrankShaftSystemGearList;
            if (list == null)
                return null;
            CTANInvGear? fallback = null;
            foreach (CTANInvGear candidate in list)
            {
                if (candidate == null
                    || ReferenceEquals(candidate, fixedGear)
                    || ShaftAssemblyLinks.IsFixedMainModelPage(candidate, root))
                {
                    continue;
                }
                if (!ManualPartsSharesSource(candidate, fixedGear))
                    continue;
                if (candidate.CanvasGraphic != null)
                    return candidate;
                fallback ??= candidate;
            }
            return fallback;
        }

        private static CTANCycloidPinion? ManualPartsFindFixedCycloidForAlias(CTANRVSet root, CTANCycloidPinion? alias)
        {
            if (alias == null || root.mCycloidGearPair?.mCycloidPinionList == null)
                return null;
            foreach (CTANCycloidPinion candidate in root.mCycloidGearPair.mCycloidPinionList)
            {
                if (candidate != null && ReferenceEquals(candidate, alias))
                    return candidate;
                if (candidate != null && ManualPartsSharesSource(candidate, alias))
                    return candidate;
            }
            return null;
        }

        private static CTANCycloidPinion? ManualPartsFindCycloidAlias(
            CTANRVSet root,
            CTANCrankShaftSystem system,
            CTANCycloidPinion fixedWheel)
        {
            if (root == null || system == null || fixedWheel == null)
                return null;
            List<CTANCycloidPinion>? list = system.mCrankShaftSystemCycloidPinionList;
            if (list == null)
                return null;
            CTANCycloidPinion? fallback = null;
            foreach (CTANCycloidPinion candidate in list)
            {
                if (candidate == null
                    || ReferenceEquals(candidate, fixedWheel)
                    || ShaftAssemblyLinks.IsFixedMainModelPage(candidate, root))
                {
                    continue;
                }
                if (!ManualPartsSharesSource(candidate, fixedWheel))
                    continue;
                if (candidate.CanvasGraphic != null)
                    return candidate;
                fallback ??= candidate;
            }
            return fallback;
        }

        private string ManualPartsDescribeWheelLabel(
            CTANBasicContentPageObj displayTarget,
            CTANBasicContentPageObj? fixedSource,
            bool isCycloid)
        {
            CTANRVSet? root = mRVElementSet;
            if (isCycloid)
            {
                int index = -1;
                CTANCycloidPinion? sourceWheel = fixedSource as CTANCycloidPinion ?? displayTarget as CTANCycloidPinion;
                if (root?.mCycloidGearPair?.mCycloidPinionList != null && sourceWheel != null)
                {
                    for (int i = 0; i < root.mCycloidGearPair.mCycloidPinionList.Length; i++)
                    {
                        CTANCycloidPinion? candidate = root.mCycloidGearPair.mCycloidPinionList[i];
                        if (candidate != null
                            && (ReferenceEquals(candidate, sourceWheel) || ManualPartsSharesSource(candidate, sourceWheel)))
                        {
                            index = i;
                            break;
                        }
                    }
                }
                if (index < 0 && sourceWheel != null
                    && TryGetShaftCycloidAliasIndex(sourceWheel, out int aliasIndex, out bool isNeedle)
                    && !isNeedle)
                {
                    index = aliasIndex;
                }
                if (index == 0)
                    return "摆线轮 A";
                if (index == 1)
                    return "摆线轮 B";
                return ManualPartsGetDisplayTitle(displayTarget, "摆线轮");
            }

            int gearIndex = -1;
            CTANInvGear? sourceGear = fixedSource as CTANInvGear ?? displayTarget as CTANInvGear;
            if (root?.mInvGearPair?.mGears != null && sourceGear != null)
            {
                for (int i = 0; i < root.mInvGearPair.mGears.Length; i++)
                {
                    CTANInvGear? candidate = root.mInvGearPair.mGears[i];
                    if (candidate != null
                        && (ReferenceEquals(candidate, sourceGear) || ManualPartsSharesSource(candidate, sourceGear)))
                    {
                        gearIndex = i;
                        break;
                    }
                }
            }
            if (gearIndex == 1)
                return "行星轮";
            if (gearIndex == 0)
                return "太阳轮";
            return ManualPartsGetDisplayTitle(displayTarget, "齿轮");
        }

        private static string ManualPartsGetDisplayTitle(CTANBasicContentPageObj? page, string fallback = "部件")
        {
            if (page == null)
                return fallback;
            string? header = page.mTreeViewItem?.Header?.ToString();
            if (!string.IsNullOrWhiteSpace(header))
                return header!.Trim();
            string? name = page.mTreeViewItem?.Name;
            if (!string.IsNullOrWhiteSpace(name))
                return name!.Trim();
            string key = page.GetDataKey() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(key))
                return key.Trim();
            return fallback;
        }

        private static string ManualPartsGetCustomSupportName(CTANBearing bearing)
        {
            if (bearing == null)
                return string.Empty;
            string original = GetShaftSupportOriginalName(bearing);
            if (string.IsNullOrWhiteSpace(original) || IsGenericShaftSupportName(original))
                return string.Empty;
            return original.Trim();
        }

        private static string ManualPartsSideRole(int side)
        {
            return side == 1 ? "左端" : side == 2 ? "右端" : "端部";
        }

        private static string ManualPartsFormatSupportPlacement(CTANBearing bearing, int side)
        {
            string role = ManualPartsSideRole(side);
            if (bearing?.mDataStorageDict == null)
                return role;
            string orientation = "朝向未设置";
            try
            {
                if (ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, "轴承朝向", out double rawOrientation))
                {
                    if (rawOrientation == CTANBearing.BearingExForceToRightNotation)
                        orientation = "正向";
                    else if (rawOrientation == CTANBearing.BearingExForceToLeftNotation)
                        orientation = "反向";
                }
            }
            catch
            {
                // 朝向参数读取失败时保持未设置，不推断。
            }
            try
            {
                if (ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, "轴承定位面", out double rawFace)
                    && ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, "轴承定位面距基准面距离", out double distance)
                    && double.IsFinite(rawFace)
                    && double.IsFinite(distance))
                {
                    int face = (int)Math.Round(rawFace);
                    string faceText = face == CTANRVSet.AssembleLeftBaseNotation
                        ? "左端面"
                        : face == CTANRVSet.AssembleRightBaseNotation
                            ? "右端面"
                            : face == CTANRVSet.AssembleMiddleBaseNotation
                                ? "中间点"
                                : "定位面";
                    return faceText + "距轴左端 " + AxisSectionInput.FormatNumber(distance) + " mm · " + orientation;
                }
            }
            catch
            {
                // 定位参数读取失败时仅显示端位与朝向。
            }
            return role + " · " + orientation;
        }

        private void ManualPartsSetNoticeAndStatus(string message, bool isError)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;
            ManualPartsSetNotice(message, isError);
            ShowShaftSupportNotice(message);
        }

        private void ManualPartsSetNotice(string message, bool isError)
        {
            if (mManualPartsNoticeText == null)
                return;
            string text = (message ?? string.Empty).Trim();
            mManualPartsNoticeText.Text = text;
            mManualPartsNoticeText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            mManualPartsNoticeText.SetResourceReference(
                TextBlock.ForegroundProperty,
                isError ? "ShellExitTextHoverBrush" : "ShellAccentBrush");
        }

        private void ManualPartsAddTitle(StackPanel content, string title, string? subtitle = null)
        {
            bool hasSubtitle = !string.IsNullOrWhiteSpace(subtitle);
            content.Children.Add(ManualPartsCreateText(
                title,
                "ShellSectionTitleFontSize",
                "ShellTitleBrush",
                true,
                0,
                hasSubtitle ? 2 : 8));
            if (hasSubtitle)
            {
                content.Children.Add(ManualPartsCreateText(
                    subtitle!,
                    "ShellAuxFontSize",
                    "ShellMutedBrush",
                    false,
                    0,
                    8));
            }
        }

        private void ManualPartsAddSummaryCard(
            StackPanel content,
            string statusLine,
            string detailLine,
            out TextBlock detailText,
            string? extraLine = null)
        {
            var card = ManualPartsCreateCard();
            var panel = new StackPanel();
            panel.Children.Add(ManualPartsCreateText(statusLine, "ShellBaseFontSize", "ShellInkBrush", true));
            detailText = ManualPartsCreateText(detailLine, "ShellBaseFontSize", "ShellTextBrush", false, 3, 0);
            panel.Children.Add(detailText);
            if (!string.IsNullOrWhiteSpace(extraLine))
            {
                panel.Children.Add(ManualPartsCreateText(
                    extraLine!,
                    "ShellAuxFontSize",
                    "ShellMutedBrush",
                    false,
                    3,
                    0));
            }
            card.Child = panel;
            content.Children.Add(card);
        }

        private void ManualPartsAddMessageCard(StackPanel content, string message)
        {
            var card = ManualPartsCreateCard();
            card.Child = ManualPartsCreateText(message, "ShellBaseFontSize", "ShellInkBrush");
            content.Children.Add(card);
        }

        private static TextBlock ManualPartsCreateSectionLabel(string text)
        {
            return ManualPartsCreateText(text, "ShellAuxFontSize", "ShellTitleBrush", true, 6, 3);
        }

        private static TextBlock ManualPartsCreateText(
            string text,
            string fontSizeKey,
            string foregroundKey,
            bool semiBold = false,
            double topMargin = 0,
            double bottomMargin = 0)
        {
            var block = new TextBlock
            {
                Text = text ?? string.Empty,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = semiBold ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(0, topMargin, 0, bottomMargin)
            };
            block.SetResourceReference(TextBlock.FontSizeProperty, fontSizeKey);
            block.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
            return block;
        }

        private static WrapPanel ManualPartsCreateWrapPanel()
        {
            return new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 6, 0, 2)
            };
        }

        private static Border ManualPartsCreateCard()
        {
            var border = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 8),
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            border.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            return border;
        }

        private static Button ManualPartsCreateButton(string text, string styleKey, Action action)
        {
            var button = new Button
            {
                Content = text,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 6)
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
            AutomationProperties.SetName(button, text);
            if (action != null)
                button.Click += (_, _) => action();
            return button;
        }

        private sealed class ManualPartsProgressItem
        {
            public string Label { get; set; } = string.Empty;
            public string ShortLabel { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public bool Done { get; set; }
            public Action Navigate { get; set; } = () => { };
        }

        private sealed class ManualPartsWidthInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public ManualPartsWidthInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double width && double.IsFinite(width) && width > 0)
                    return Math.Max(0.0, width - mInset);
                return 316.0;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }
    }
}
