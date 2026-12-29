using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    public partial class AutomaticShaftPage : UserControl
    {
        private sealed class PlanSnapshot
        {
            public List<DrawAxisDimension> Sections { get; } = new List<DrawAxisDimension>();
            public List<DrawBearing> Supports { get; } = new List<DrawBearing>();
            public List<DrawCycloidWheel> Wheels { get; } = new List<DrawCycloidWheel>();
            public List<DrawGear> Gears { get; } = new List<DrawGear>();
            public int NeedleCount { get; set; }
            public double TotalLength { get; set; }
            public double MaxSectionOuterDiameter { get; set; }
            public bool HasAny => Sections.Count > 0 || Supports.Count > 0 || Wheels.Count > 0 || Gears.Count > 0 || NeedleCount > 0;
        }

        private CTANRVSet? mRoot;
        private Action? mOnGenerated;
        private Action? mOnManual;
        private SetShaftContentDrawer? mAttachedDrawer;
        private bool mInputAttached;
        private bool mRunning;
        private bool mConfirmPending;
        private bool mNarrowLayout;
        private bool mResponsiveInitialized;

        public AutomaticShaftPage()
        {
            InitializeComponent();
            Loaded += AutomaticShaftPage_Loaded;
        }

        private void AutomaticShaftPage_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyResponsiveLayout();
        }

        internal void ShowDesign(CTANRVSet root, Action onGenerated, Action onManual)
        {
            bool reentrant = mRunning;
            mRoot = root;
            mOnGenerated = onGenerated;
            mOnManual = onManual;
            if (reentrant)
            {
                RefreshCurrentPlan();
                ScrollToTop();
                return;
            }
            mConfirmPending = false;
            HideConfirmBar();
            ClearStatus();
            AttachInputControls(root);
            UpdateActionAvailability();
            RefreshCurrentPlan();
            ApplyResponsiveLayout();
            ScrollToTop();
        }

        internal void LeaveDesign()
        {
            mConfirmPending = false;
            HideConfirmBar();
        }

        private void AttachInputControls(CTANRVSet? root)
        {
            SetShaftContentDrawer? drawer = root?.mSetShaftContentDrawer;
            if (ReferenceEquals(mAttachedDrawer, drawer) && mInputAttached)
                return;

            InputConditionsGrid.Children.Clear();
            InputConditionsGrid.RowDefinitions.Clear();
            InputConditionsGrid.ColumnDefinitions.Clear();
            mAttachedDrawer = drawer;
            mInputAttached = false;

            if (drawer == null)
            {
                ShowInputUnavailable();
                return;
            }

            CTANGridWithControl? grid = drawer.mInputGridList != null && drawer.mInputGridList.Length > 0
                ? drawer.mInputGridList[0]
                : null;
            CTANObject[][]? table = grid?.mControlTable;
            if (table == null || table.Length < 4)
            {
                ShowInputUnavailable();
                return;
            }

            var rows = new List<(TextBox Label, TextBox? Unit, TextBox Input)>();
            for (int i = 0; i < 3; i++)
            {
                int rowIndex = i + 1;
                CTANObject[]? row = rowIndex < table.Length ? table[rowIndex] : null;
                TextBox? label = row != null && row.Length > 0 ? row[0]?.mObject as TextBox : null;
                TextBox? unit = row != null && row.Length > 1 ? row[1]?.mObject as TextBox : null;
                TextBox? input = row != null && row.Length > 2 ? row[2]?.mObject as TextBox : null;
                if (label == null || input == null)
                {
                    ShowInputUnavailable();
                    return;
                }
                rows.Add((label, unit, input));
            }

            InputUnavailableText.Visibility = Visibility.Collapsed;
            InputConditionsGrid.Visibility = Visibility.Visible;
            InputConditionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            InputConditionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            InputConditionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            for (int i = 0; i < rows.Count; i++)
            {
                InputConditionsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                TextBox label = rows[i].Label;
                TextBox? unit = rows[i].Unit;
                TextBox input = rows[i].Input;

                if (grid != null)
                {
                    if (grid.Children.Contains(label))
                        grid.Children.Remove(label);
                    if (unit != null && grid.Children.Contains(unit))
                        grid.Children.Remove(unit);
                    if (grid.Children.Contains(input))
                        grid.Children.Remove(input);
                }
                DetachFromParent(label);
                label.HorizontalAlignment = HorizontalAlignment.Left;
                label.VerticalAlignment = VerticalAlignment.Center;
                label.Margin = new Thickness(0, 3, 8, 3);
                label.IsTabStop = false;
                label.Focusable = false;
                Grid.SetRow(label, i);
                Grid.SetColumn(label, 0);
                InputConditionsGrid.Children.Add(label);

                DetachFromParent(input);
                input.HorizontalAlignment = HorizontalAlignment.Stretch;
                input.VerticalAlignment = VerticalAlignment.Center;
                input.Margin = new Thickness(0, 3, 6, 3);
                input.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellInputMinHeight");
                Grid.SetRow(input, i);
                Grid.SetColumn(input, 1);
                InputConditionsGrid.Children.Add(input);

                if (unit != null)
                {
                    DetachFromParent(unit);
                    unit.HorizontalAlignment = HorizontalAlignment.Left;
                    unit.VerticalAlignment = VerticalAlignment.Center;
                    unit.Margin = new Thickness(0, 3, 0, 3);
                    unit.IsTabStop = false;
                    unit.Focusable = false;
                    Grid.SetRow(unit, i);
                    Grid.SetColumn(unit, 2);
                    InputConditionsGrid.Children.Add(unit);
                }
            }
            mInputAttached = true;
        }

        private void ShowInputUnavailable()
        {
            InputConditionsGrid.Children.Clear();
            InputConditionsGrid.RowDefinitions.Clear();
            InputConditionsGrid.ColumnDefinitions.Clear();
            InputConditionsGrid.Visibility = Visibility.Collapsed;
            InputUnavailableText.Visibility = Visibility.Visible;
        }

        private static void DetachFromParent(UIElement element)
        {
            DependencyObject? parent = VisualTreeHelper.GetParent(element);
            if (parent == null)
                parent = LogicalTreeHelper.GetParent(element);
            if (parent is Panel panel)
            {
                panel.Children.Remove(element);
            }
            else if (parent is ContentControl contentControl && ReferenceEquals(contentControl.Content, element))
            {
                contentControl.Content = null;
            }
            else if (parent is Decorator decorator && ReferenceEquals(decorator.Child, element))
            {
                decorator.Child = null;
            }
        }

        private void GenerateShaftButton_Click(object sender, RoutedEventArgs e)
        {
            if (mRunning)
                return;
            CTANRVSet? root = mRoot;
            if (root?.mSetShaftContentDrawer == null)
            {
                ShowErrorStatus("轴推荐输入页未关联工程数据，无法生成曲轴方案。");
                return;
            }
            ClearStatus();
            if (HasExistingShaftOrAssembly(root))
            {
                mConfirmPending = true;
                ReplaceConfirmBar.Visibility = Visibility.Visible;
                UpdateActionAvailability();
                ReplaceShaftButton.Focus();
                return;
            }
            mConfirmPending = false;
            HideConfirmBar();
            RunGeneration();
        }

        private void ReplaceShaftButton_Click(object sender, RoutedEventArgs e)
        {
            if (mRunning || !mConfirmPending)
                return;
            mConfirmPending = false;
            HideConfirmBar();
            RunGeneration();
        }

        private void CancelReplaceButton_Click(object sender, RoutedEventArgs e)
        {
            if (mRunning)
                return;
            mConfirmPending = false;
            HideConfirmBar();
            ShowInfoStatus("已取消替换，当前轴段与装配未改动。");
        }

        private void EditShaftButton_Click(object sender, RoutedEventArgs e)
        {
            if (mRunning)
                return;
            mOnManual?.Invoke();
        }

        private void RunGeneration()
        {
            if (mRunning)
                return;
            CTANRVSet? root = mRoot;
            SetShaftContentDrawer? drawer = root?.mSetShaftContentDrawer;
            if (root == null || drawer == null)
            {
                ShowErrorStatus("轴推荐输入页未关联工程数据，无法生成曲轴方案。");
                return;
            }

            Action? onGenerated = mOnGenerated;
            mRunning = true;
            mConfirmPending = false;
            HideConfirmBar();
            ClearStatus();
            UpdateActionAvailability();
            try
            {
                string error = string.Empty;
                bool succeeded;
                try
                {
                    succeeded = drawer.TryRecommendShaft(out error);
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    error = "轴推荐失败：" + ex.Message;
                }

                if (!succeeded)
                {
                    string message = string.IsNullOrWhiteSpace(error)
                        ? "轴推荐失败，请检查设计条件后重试。"
                        : error;
                    ShowErrorStatus(message);
                    RefreshCurrentPlan();
                    return;
                }

                ShowSuccessStatus("已生成并装配曲轴方案，当前方案已更新。");
                RefreshCurrentPlan();
                if (onGenerated != null)
                {
                    try
                    {
                        onGenerated();
                    }
                    catch (Exception ex)
                    {
                        ShowErrorStatus("曲轴方案已生成，但刷新界面失败：" + ex.Message);
                    }
                }
                ScrollToTop();
            }
            finally
            {
                mRunning = false;
                UpdateActionAvailability();
            }
        }

        private void ScrollToTop()
        {
            if (PageScrollViewer != null)
                PageScrollViewer.ScrollToVerticalOffset(0);
        }

        private void HideConfirmBar()
        {
            if (ReplaceConfirmBar != null)
                ReplaceConfirmBar.Visibility = Visibility.Collapsed;
        }

        private void UpdateActionAvailability()
        {
            bool hasDrawer = mRoot?.mSetShaftContentDrawer != null;
            if (GenerateShaftButton != null)
                GenerateShaftButton.IsEnabled = !mRunning && hasDrawer;
            if (ReplaceShaftButton != null)
                ReplaceShaftButton.IsEnabled = !mRunning && mConfirmPending;
            if (CancelReplaceButton != null)
                CancelReplaceButton.IsEnabled = !mRunning;
            if (EditShaftButton != null)
                EditShaftButton.IsEnabled = !mRunning && mRoot != null;
        }

        private void ClearStatus()
        {
            if (StatusBanner == null || StatusText == null)
                return;
            StatusBanner.Visibility = Visibility.Collapsed;
            StatusText.Text = string.Empty;
        }

        private void ShowErrorStatus(string message)
        {
            SetStatus(message, "ShellExitHoverBrush", "ShellExitTextHoverBrush", "ShellExitTextHoverBrush");
        }

        private void ShowSuccessStatus(string message)
        {
            SetStatus(message, "ShellGearPlanetSoftBrush", "ShellGearPlanetBorderBrush", "ShellGearPlanetTitleBrush");
        }

        private void ShowInfoStatus(string message)
        {
            SetStatus(message, "ShellAccentSoftBrush", "ShellAccentBrush", "ShellInkBrush");
        }

        private void SetStatus(string message, string backgroundKey, string borderKey, string foregroundKey)
        {
            if (StatusBanner == null || StatusText == null)
                return;
            StatusText.Text = message ?? string.Empty;
            StatusBanner.SetResourceReference(Border.BackgroundProperty, backgroundKey);
            StatusBanner.SetResourceReference(Border.BorderBrushProperty, borderKey);
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
            StatusBanner.Visibility = Visibility.Visible;
        }

        private static bool HasExistingShaftOrAssembly(CTANRVSet? root)
        {
            if (root == null)
                return false;
            CTANCrankShaftSystem? system = root.mCrankShaftSystem;
            Shaft? shaft = system?.mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (shaft != null)
            {
                if (shaft.OriginalAxisSections != null && shaft.OriginalAxisSections.Count > 0)
                    return true;
                if (shaft.AxisSections != null && shaft.AxisSections.Count > 0)
                    return true;
                if (shaft.Bearings != null && shaft.Bearings.Count > 0)
                    return true;
                if (shaft.CycloidWheels != null && shaft.CycloidWheels.Count > 0)
                    return true;
                if (shaft.Gears != null && shaft.Gears.Count > 0)
                    return true;
            }
            if (system != null)
            {
                if (system.mBearingList != null
                    && system.mBearingList.Any(b => b != null && b.CanvasGraphic != null))
                    return true;
                if (system.mCrankShaftSystemCycloidPinionList != null
                    && system.mCrankShaftSystemCycloidPinionList.Any(p => p != null && p.CanvasGraphic != null))
                    return true;
                if (system.mCrankShaftSystemGearList != null
                    && system.mCrankShaftSystemGearList.Any(g => g != null && g.CanvasGraphic != null))
                    return true;
                if (system.mCrankShaftSystemSlewingBearingList != null
                    && system.mCrankShaftSystemSlewingBearingList.Any(b => b != null && b.CanvasGraphic != null))
                    return true;
            }
            CTANInvGearPair? invPair = root.mInvGearPair;
            if (invPair?.mGears != null
                && invPair.mGears.Any(g => g != null && g.CanvasGraphic != null))
                return true;
            CTANCycloidGearPair? cycloidPair = root.mCycloidGearPair;
            if (cycloidPair?.mCycloidPinionList != null
                && cycloidPair.mCycloidPinionList.Any(p => p != null && p.CanvasGraphic != null))
                return true;
            return false;
        }

        private void RefreshCurrentPlan()
        {
            PlanSnapshot snapshot = BuildPlanSnapshot(mRoot);

            ShaftSectionsPanel.Children.Clear();
            EndSupportsPanel.Children.Clear();
            WheelsPanel.Children.Clear();

            if (!snapshot.HasAny)
            {
                EmptyStateBorder.Visibility = Visibility.Visible;
                PlanContentPanel.Visibility = Visibility.Collapsed;
                EmptyStateText.Text = BuildEmptyStateText(mRoot);
                return;
            }

            EmptyStateBorder.Visibility = Visibility.Collapsed;
            PlanContentPanel.Visibility = Visibility.Visible;

            if (snapshot.Sections.Count > 0)
            {
                PlanSummaryText.Text = "轴段 " + snapshot.Sections.Count.ToString(CultureInfo.InvariantCulture)
                    + " 段 · 总长 " + Fmt4(snapshot.TotalLength) + " mm"
                    + " · 最大外径 Φ" + Fmt4(snapshot.MaxSectionOuterDiameter) + " mm";
            }
            else
            {
                PlanSummaryText.Text = "尚未检测到轴段图形";
            }

            var assembled = new List<string>();
            if (snapshot.Supports.Count > 0)
                assembled.Add("端支承 " + snapshot.Supports.Count.ToString(CultureInfo.InvariantCulture) + " 件");
            if (snapshot.Wheels.Count > 0)
                assembled.Add("摆线轮 " + snapshot.Wheels.Count.ToString(CultureInfo.InvariantCulture) + " 件");
            if (snapshot.Gears.Count > 0)
                assembled.Add("行星轮 " + snapshot.Gears.Count.ToString(CultureInfo.InvariantCulture) + " 件");
            if (snapshot.NeedleCount > 0)
                assembled.Add("滚针轴承 " + snapshot.NeedleCount.ToString(CultureInfo.InvariantCulture) + " 件");
            PlanAssemblySummaryText.Text = assembled.Count > 0
                ? "已装配：" + string.Join(" · ", assembled)
                : "尚未装配支承与轮件";

            if (snapshot.Sections.Count == 0)
            {
                AddMutedNote(ShaftSectionsPanel, "未检测到轴段图形。");
            }
            else
            {
                double start = 0;
                for (int i = 0; i < snapshot.Sections.Count; i++)
                {
                    DrawAxisDimension section = snapshot.Sections[i];
                    double w = section.BaseWidth;
                    double left = start;
                    double right = double.IsFinite(w) && w > 0 ? start + w : start;
                    string detail = "长 " + Fmt4(w) + " mm · 外径 Φ" + Fmt4(section.BaseOuterDiameter) + " mm";
                    if (double.IsFinite(section.BaseInnerDiameter) && section.BaseInnerDiameter > 0)
                        detail += " · 内孔 Φ" + Fmt4(section.BaseInnerDiameter) + " mm";
                    if (section.IsOuterTapered)
                        detail += " · 外锥形（小端 Φ" + Fmt4(section.SmallEndOuterDiameter) + " mm）";
                    if (section.IsInnerTapered)
                        detail += " · 内锥形（小端 Φ" + Fmt4(section.SmallEndInnerDiameter) + " mm）";
                    if (section.IsPeccentricshaft || section.SectionType == 2)
                        detail += " · 偏心 " + Fmt4(section.EccentricDiameter) + " mm / 相位 " + Fmt4(section.Phase) + "°";
                    detail += " · 轴向 " + Fmt4(left) + "–" + Fmt4(right) + " mm";
                    AddInfoItem(ShaftSectionsPanel, "轴段 " + (i + 1).ToString(CultureInfo.InvariantCulture), detail);
                    if (double.IsFinite(w) && w > 0)
                        start += w;
                }
            }

            if (snapshot.Supports.Count == 0)
            {
                AddMutedNote(EndSupportsPanel, "未检测到两端支承装配。");
            }
            else
            {
                for (int i = 0; i < snapshot.Supports.Count; i++)
                {
                    DrawBearing bearing = snapshot.Supports[i];
                    CTANBearing? owner = FindSupportGraphicOwner(mRoot, bearing);
                    string role = GetSupportRoleText(mRoot, owner);
                    AddInfoItem(EndSupportsPanel, role, BuildSupportDetail(bearing));
                }
            }

            if (snapshot.Wheels.Count == 0 && snapshot.Gears.Count == 0)
            {
                AddMutedNote(WheelsPanel, "未检测到行星轮与摆线轮装配。");
            }
            else
            {
                for (int i = 0; i < snapshot.Wheels.Count; i++)
                {
                    DrawCycloidWheel wheel = snapshot.Wheels[i];
                    AddInfoItem(WheelsPanel, GetWheelTitle(mRoot, wheel), BuildWheelDetail(wheel));
                }
                for (int i = 0; i < snapshot.Gears.Count; i++)
                {
                    DrawGear gear = snapshot.Gears[i];
                    string title = snapshot.Gears.Count == 1
                        ? "行星轮"
                        : "行星轮 " + (i + 1).ToString(CultureInfo.InvariantCulture);
                    AddInfoItem(WheelsPanel, title, BuildGearDetail(gear));
                }
            }

        }

        private PlanSnapshot BuildPlanSnapshot(CTANRVSet? root)
        {
            var snapshot = new PlanSnapshot();
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            Shaft? shaft = system?.mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (shaft != null)
            {
                List<DrawAxisDimension>? originals = shaft.OriginalAxisSections;
                if (originals != null)
                {
                    for (int i = 0; i < originals.Count; i++)
                    {
                        if (originals[i] != null)
                            snapshot.Sections.Add(originals[i]);
                    }
                }
                if (snapshot.Sections.Count == 0)
                {
                    List<DrawAxisDimension>? split = shaft.AxisSections;
                    if (split != null)
                    {
                        for (int i = 0; i < split.Count; i++)
                        {
                            if (split[i] != null)
                                snapshot.Sections.Add(split[i]);
                        }
                    }
                }
                if (shaft.Bearings != null)
                {
                    foreach (DrawBearing bearing in shaft.Bearings)
                    {
                        if (bearing == null)
                            continue;
                        if (string.Equals(bearing.BearingType, "滚针轴承", StringComparison.Ordinal))
                        {
                            snapshot.NeedleCount++;
                            continue;
                        }
                        snapshot.Supports.Add(bearing);
                    }
                    snapshot.Supports.Sort((a, b) => GetBearingSortPosition(a).CompareTo(GetBearingSortPosition(b)));
                }
                if (shaft.CycloidWheels != null)
                {
                    foreach (DrawCycloidWheel wheel in shaft.CycloidWheels)
                    {
                        if (wheel != null)
                            snapshot.Wheels.Add(wheel);
                    }
                }
                if (shaft.Gears != null)
                {
                    foreach (DrawGear gear in shaft.Gears)
                    {
                        if (gear != null)
                            snapshot.Gears.Add(gear);
                    }
                    snapshot.Gears.Sort((a, b) => GetMidpoint(a).CompareTo(GetMidpoint(b)));
                }
            }

            double totalLength = 0;
            double maxOuterDiameter = 0;
            foreach (DrawAxisDimension section in snapshot.Sections)
            {
                if (section == null)
                    continue;
                double width = section.BaseWidth;
                if (double.IsFinite(width) && width > 0)
                    totalLength += width;
                double outerDiameter = section.BaseOuterDiameter;
                if (double.IsFinite(outerDiameter) && outerDiameter > maxOuterDiameter)
                    maxOuterDiameter = outerDiameter;
            }
            snapshot.TotalLength = totalLength;
            snapshot.MaxSectionOuterDiameter = maxOuterDiameter;
            return snapshot;
        }

        private static string BuildEmptyStateText(CTANRVSet? root)
        {
            string text = "点击“生成曲轴方案”后，将生成直通曲轴、左右圆锥滚子支承、2 个摆线轮（配滚针轴承）和行星轮。";
            if (HasExistingShaftOrAssembly(root))
                text += "当前已有装配，生成前会要求确认替换。";
            return text;
        }

        private static CTANBearing? FindSupportGraphicOwner(CTANRVSet? root, DrawBearing graphic)
        {
            if (graphic == null)
                return null;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            if (system == null)
                return null;
            List<CTANBearing>? list = system.mBearingList;
            if (list != null)
            {
                foreach (CTANBearing bearing in list)
                {
                    if (bearing != null && ReferenceEquals(bearing.CanvasGraphic, graphic))
                        return bearing;
                }
            }
            if (system.mCrankShaftSystemSlewingBearingList != null)
            {
                foreach (var slewingBearing in system.mCrankShaftSystemSlewingBearingList)
                {
                    if (slewingBearing != null && ReferenceEquals(slewingBearing.CanvasGraphic, graphic))
                        return slewingBearing as CTANBearing;
                }
            }
            return null;
        }

        private static int GetSupportEnd(CTANRVSet? root, CTANBearing? owner)
        {
            if (owner == null)
                return 0;
            var page = root?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage;
            if (page != null)
            {
                int end = page.SupportEndOf(owner);
                if (end == 1 || end == 2)
                    return end;
            }
            if (owner.ShaftEndRole == CTANBearing.ShaftEndRoleLeft)
                return 1;
            if (owner.ShaftEndRole == CTANBearing.ShaftEndRoleRight)
                return 2;
            return 0;
        }

        private static string GetSupportRoleText(CTANRVSet? root, CTANBearing? owner)
        {
            int end = GetSupportEnd(root, owner);
            if (end == 1)
                return "左端支承";
            if (end == 2)
                return "右端支承";
            return "支承";
        }

        private static int GetWheelOriginalIndex(CTANRVSet? root, DrawCycloidWheel wheel)
        {
            var pinions = root?.mCrankShaftSystem?.mCrankShaftSystemCycloidPinionList;
            if (pinions == null)
                return -1;
            int index = 0;
            foreach (var pinion in pinions)
            {
                if (pinion != null && ReferenceEquals(pinion.CanvasGraphic, wheel))
                    return index;
                index++;
            }
            return -1;
        }

        private static string? GetWheelCode(CTANRVSet? root, DrawCycloidWheel wheel)
        {
            int index = GetWheelOriginalIndex(root, wheel);
            if (index == 0)
                return "A";
            if (index == 1)
                return "B";
            return null;
        }

        private static string GetWheelTitle(CTANRVSet? root, DrawCycloidWheel wheel)
        {
            string? code = GetWheelCode(root, wheel);
            return code == null ? "摆线轮" : "摆线轮 " + code;
        }

        private static string BuildSupportDetail(DrawBearing bearing)
        {
            string type = string.IsNullOrWhiteSpace(bearing.BearingType) ? "支承" : bearing.BearingType;
            string detail = type
                + " · 内径 d Φ" + Fmt(bearing.BaseInnerDiameter) + " mm"
                + " · 外径 D Φ" + Fmt(bearing.BaseOuterDiameter) + " mm";
            if (string.Equals(bearing.BearingType, "圆锥滚子轴承", StringComparison.Ordinal)
                && IsFinitePositive(bearing.TaperedRollerT)
                && IsFinitePositive(bearing.TaperedRollerB))
            {
                detail += " · 宽 T " + Fmt(bearing.TaperedRollerT)
                    + " / B " + Fmt(bearing.TaperedRollerB)
                    + " / C " + Fmt(bearing.TaperedRollerC) + " mm";
            }
            else
            {
                detail += " · 宽 " + Fmt(bearing.BaseWidth) + " mm";
            }
            string anchor = GetBearingAnchorLabel(bearing);
            string position = double.IsFinite(bearing.BaseOffsetX)
                ? Fmt4(bearing.BaseOffsetX) + " mm"
                : "—";
            string range = TryGetBearingAxialRange(bearing, out double left, out double right)
                ? Fmt4(left) + "–" + Fmt4(right) + " mm"
                : "—";
            detail += " · 轴向定位 " + anchor + " " + position
                + "（距轴左端） · 占用区间 " + range;
            return detail;
        }

        private static string BuildWheelDetail(DrawCycloidWheel wheel)
        {
            string detail = "顶圆 Φ" + Fmt(wheel.BaseOuterDiameter) + " mm"
                + " · 齿宽 " + Fmt(wheel.BaseWidth) + " mm";
            if (IsFinitePositive(wheel.BaseInnerDiameter))
                detail += " · 内孔 Φ" + Fmt(wheel.BaseInnerDiameter) + " mm";
            double mid = GetMidpoint(wheel);
            double width = wheel.BaseWidth;
            string range = IsFinitePositive(width)
                ? Fmt(mid - width / 2) + "–" + Fmt(mid + width / 2) + " mm"
                : "—";
            detail += " · 轴向 " + range + "（中点 " + Fmt(mid) + " mm）";
            if (double.IsFinite(wheel.YDirectionOffset) && Math.Abs(wheel.YDirectionOffset) > 1e-6)
                detail += " · Y 偏移 " + Fmt(wheel.YDirectionOffset) + " mm";
            return detail;
        }

        private static string BuildGearDetail(DrawGear gear)
        {
            string detail = "齿顶圆 Φ" + Fmt(gear.BaseOuterDiameter) + " mm"
                + " · 齿宽 " + Fmt(gear.BaseWidth) + " mm";
            double mid = GetMidpoint(gear);
            double width = gear.BaseWidth;
            string range = IsFinitePositive(width)
                ? Fmt(mid - width / 2) + "–" + Fmt(mid + width / 2) + " mm"
                : "—";
            detail += " · 轴向 " + range + "（中点 " + Fmt(mid) + " mm）";
            if (double.IsFinite(gear.BaseOffsetY) && Math.Abs(gear.BaseOffsetY) > 1e-6)
                detail += " · Y 偏移 " + Fmt(gear.BaseOffsetY) + " mm";
            return detail;
        }

        private static double GetMidpoint(DrawBase component)
        {
            return component.GetComponentsLocateMidpoint(component.BaseFace);
        }

        private static double GetBaseFaceValue(DrawBase component)
        {
            try
            {
                return Convert.ToDouble(component.BaseFace, CultureInfo.InvariantCulture);
            }
            catch
            {
                return double.NaN;
            }
        }

        private static string GetBearingAnchorLabel(DrawBearing bearing)
        {
            double face = GetBaseFaceValue(bearing);
            if (Math.Abs(face - 1) < 1e-9)
                return "左端面";
            if (Math.Abs(face + 1) < 1e-9)
                return "右端面";
            if (Math.Abs(face) < 1e-9)
                return "中点";
            return "基准";
        }

        private static bool TryGetBearingAxialRange(DrawBearing bearing, out double left, out double right)
        {
            left = 0;
            right = 0;
            double anchor = bearing.BaseOffsetX;
            double width = bearing.BaseWidth;
            if (!double.IsFinite(anchor) || !IsFinitePositive(width))
                return false;
            double face = GetBaseFaceValue(bearing);
            if (Math.Abs(face - 1) < 1e-9)
            {
                left = anchor;
                right = anchor + width;
            }
            else if (Math.Abs(face + 1) < 1e-9)
            {
                left = anchor - width;
                right = anchor;
            }
            else if (Math.Abs(face) < 1e-9)
            {
                left = anchor - width / 2;
                right = anchor + width / 2;
            }
            else
            {
                return false;
            }
            return double.IsFinite(left) && double.IsFinite(right);
        }

        private static double GetBearingSortPosition(DrawBearing bearing)
        {
            if (TryGetBearingAxialRange(bearing, out double left, out double right))
                return (left + right) / 2;
            return double.MaxValue;
        }

        private static bool IsFinitePositive(double value)
        {
            return double.IsFinite(value) && value > 0;
        }

        private static string Fmt(double value)
        {
            return double.IsFinite(value)
                ? value.ToString("0.###", CultureInfo.InvariantCulture)
                : "—";
        }

        private static string Fmt4(double value)
        {
            return double.IsFinite(value)
                ? value.ToString("0.####", CultureInfo.InvariantCulture)
                : "—";
        }

        private void AddInfoItem(StackPanel host, string title, string detail)
        {
            var card = new Border
            {
                Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(10, 8, 10, 8),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6)
            };
            card.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");

            var stack = new StackPanel();
            var titleBlock = new TextBlock
            {
                Text = title,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            titleBlock.SetResourceReference(TextBlock.FontSizeProperty, "ShellParamLabelFontSize");
            stack.Children.Add(titleBlock);

            var detailBlock = new TextBlock
            {
                Text = detail,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            };
            detailBlock.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            detailBlock.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            stack.Children.Add(detailBlock);

            card.Child = stack;
            host.Children.Add(card);
        }

        private static void AddMutedNote(StackPanel host, string message)
        {
            var note = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };
            note.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            note.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            host.Children.Add(note);
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            ApplyResponsiveLayout();
        }

        private void ApplyResponsiveLayout()
        {
            double width = ActualWidth;
            if (!double.IsFinite(width) || width <= 0)
                return;
            bool narrow = width < 820;
            double pageHeight = ActualHeight;
            double diagramHeight = narrow
                ? 320
                : double.IsFinite(pageHeight) && pageHeight > 0
                    ? Math.Clamp(pageHeight - 135, 225, 600)
                    : LiveShaftDiagram.Height;
            if (double.IsFinite(diagramHeight) && Math.Abs(LiveShaftDiagram.Height - diagramHeight) > 0.01)
                LiveShaftDiagram.Height = diagramHeight;
            if (mResponsiveInitialized && narrow == mNarrowLayout)
                return;
            mNarrowLayout = narrow;
            mResponsiveInitialized = true;
            if (narrow)
            {
                LeftColumnDefinition.Width = new GridLength(1, GridUnitType.Star);
                LeftColumnDefinition.MinWidth = 0;
                RightColumnDefinition.Width = new GridLength(0);
                RightColumnDefinition.MinWidth = 0;
                Grid.SetRow(LeftCard, 0);
                Grid.SetColumn(LeftCard, 0);
                Grid.SetRow(RightCard, 1);
                Grid.SetColumn(RightCard, 0);
                LeftCard.Margin = new Thickness(0, 0, 0, 12);
                RightCard.Margin = new Thickness(0);
            }
            else
            {
                LeftColumnDefinition.Width = new GridLength(380);
                LeftColumnDefinition.MinWidth = 300;
                RightColumnDefinition.Width = new GridLength(1, GridUnitType.Star);
                RightColumnDefinition.MinWidth = 320;
                Grid.SetRow(LeftCard, 0);
                Grid.SetColumn(LeftCard, 0);
                Grid.SetRow(RightCard, 0);
                Grid.SetColumn(RightCard, 1);
                LeftCard.Margin = new Thickness(0, 0, 12, 0);
                RightCard.Margin = new Thickness(0);
            }
        }
    }
}
