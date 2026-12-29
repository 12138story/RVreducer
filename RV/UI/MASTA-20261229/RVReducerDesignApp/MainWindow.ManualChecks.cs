using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private bool mManualObjectPendingExpanded;
        private bool mManualObjectReserveExpanded;

        private sealed class ManualChecksContext
        {
            public CTANRVSet? Root;
            public CTANCrankShaftSystem? CrankSystem;
            public CTANCrankShaft? Crank;
            public CTANGirderPage? DesignPage;
            public Shaft? Shaft;

            public CTANInvGear? FixedSun;
            public CTANInvGear? FixedPlanet;
            public CTANInvGear? SunAlias;
            public CTANInvGear? PlanetAlias;
            public bool SunInstalled;
            public bool PlanetInstalled;

            public CTANCycloidPinion? FixedWheelA;
            public CTANCycloidPinion? FixedWheelB;
            public CTANSlewingBearing? FixedNeedleA;
            public CTANSlewingBearing? FixedNeedleB;
            public CTANCycloidPinion? WheelAliasA;
            public CTANCycloidPinion? WheelAliasB;
            public CTANSlewingBearing? NeedleAliasA;
            public CTANSlewingBearing? NeedleAliasB;
            public bool WheelInstalledA;
            public bool NeedleInstalledA;
            public bool WheelInstalledB;
            public bool NeedleInstalledB;

            public ShaftSupportPickerSnapshot? Support;
            public CTANBearing? LeftMounted;
            public CTANBearing? RightMounted;
            public CTANBearing? LeftDesignated;
            public CTANBearing? RightDesignated;
            public CTANBearing? LeftBearing;
            public CTANBearing? RightBearing;
            public bool LeftInstalled;
            public bool RightInstalled;
            public string LeftStatus = "未装配";
            public string LeftDetail = "待选型";
            public string LeftActionLabel = "去装配";
            public string RightStatus = "未装配";
            public string RightDetail = "待选型";
            public string RightActionLabel = "去装配";
        }

        private sealed class ManualChecksInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public ManualChecksInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double width
                    && !double.IsNaN(width)
                    && !double.IsInfinity(width)
                    && width > 0)
                {
                    return Math.Max(0d, width - mInset);
                }
                return 0d;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }

        private CTANGirderPage? ManualChecksDesignPage()
        {
            return mRVElementSet?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage;
        }

        private static bool ManualChecksSharesSource(
            CTANBasicContentPageObj? first,
            CTANBasicContentPageObj? second)
        {
            if (first == null || second == null)
                return false;
            if (first.mDataStorageDict != null
                && second.mDataStorageDict != null
                && ReferenceEquals(first.mDataStorageDict, second.mDataStorageDict))
            {
                return true;
            }
            if (first.mInputPageGrid != null
                && second.mInputPageGrid != null
                && ReferenceEquals(first.mInputPageGrid, second.mInputPageGrid))
            {
                return true;
            }
            return false;
        }

        private static T? ManualChecksFindAlias<T>(
            IEnumerable<T>? candidates,
            CTANBasicContentPageObj? fixedSource,
            CTANRVSet? root,
            Func<T, bool>? isMounted = null)
            where T : class
        {
            if (candidates == null || fixedSource == null)
                return null;
            T? fallback = null;
            foreach (T? candidate in candidates)
            {
                if (candidate == null)
                    continue;
                if (ReferenceEquals(candidate, fixedSource))
                    continue;
                if (candidate is not CTANBasicContentPageObj page)
                    continue;
                if (ShaftAssemblyLinks.IsFixedMainModelPage(page, root))
                    continue;
                if (!ManualChecksSharesSource(page, fixedSource))
                    continue;
                if (isMounted != null && isMounted(candidate))
                    return candidate;
                fallback ??= candidate;
            }
            return fallback;
        }

        private static bool ManualChecksIsGearMounted(CTANInvGear? gear, Shaft? shaft)
        {
            if (gear == null || shaft?.Gears == null)
                return false;
            return gear.CanvasGraphic is DrawGear graphic && shaft.Gears.Contains(graphic);
        }

        private static bool ManualChecksIsCycloidMounted(CTANCycloidPinion? pinion, Shaft? shaft)
        {
            if (pinion == null || shaft?.CycloidWheels == null)
                return false;
            return pinion.CanvasGraphic is DrawCycloidWheel graphic
                && shaft.CycloidWheels.Contains(graphic);
        }

        private static bool ManualChecksIsNeedleMounted(CTANSlewingBearing? bearing, Shaft? shaft)
        {
            if (bearing == null || shaft?.Bearings == null)
                return false;
            return bearing.CanvasGraphic is DrawBearing graphic && shaft.Bearings.Contains(graphic);
        }

        private static bool ManualChecksIsBearingMounted(CTANBearing? bearing, Shaft? shaft)
        {
            if (bearing == null || shaft?.Bearings == null)
                return false;
            return bearing.CanvasGraphic is DrawBearing graphic && shaft.Bearings.Contains(graphic);
        }

        private static string ManualChecksDescribeSupport(CTANBearing? bearing)
        {
            if (bearing == null)
                return "待选型";
            try
            {
                string? summary = CTANGirderPage.DescribeEndSupport(bearing);
                return string.IsNullOrWhiteSpace(summary) ? "待选型" : summary!.Trim();
            }
            catch
            {
                return "待选型";
            }
        }

        private ManualChecksContext ManualChecksBuildContext()
        {
            var context = new ManualChecksContext();
            context.Root = mRVElementSet;
            context.CrankSystem = context.Root?.mCrankShaftSystem;
            context.Crank = context.CrankSystem?.mCrankShaft;
            context.DesignPage = context.Crank?.mShaftDesignPage;
            context.Shaft = context.DesignPage?.currentShaft;

            CTANInvGear[]? fixedGears = context.Root?.mInvGearPair?.mGears;
            if (fixedGears != null)
            {
                if (fixedGears.Length > 0)
                    context.FixedSun = fixedGears[0];
                if (fixedGears.Length > 1)
                    context.FixedPlanet = fixedGears[1];
            }

            CTANCycloidGearPair? cycloidPair = context.Root?.mCycloidGearPair;
            if (cycloidPair != null)
            {
                CTANCycloidPinion[]? wheels = cycloidPair.mCycloidPinionList;
                if (wheels != null)
                {
                    if (wheels.Length > 0)
                        context.FixedWheelA = wheels[0];
                    if (wheels.Length > 1)
                        context.FixedWheelB = wheels[1];
                }
                CTANSlewingBearing[]? needles = cycloidPair.mSlewingBearingList;
                if (needles != null)
                {
                    if (needles.Length > 0)
                        context.FixedNeedleA = needles[0];
                    if (needles.Length > 1)
                        context.FixedNeedleB = needles[1];
                }
            }

            if (context.CrankSystem != null)
            {
                context.PlanetAlias = ManualChecksFindAlias(
                    context.CrankSystem.mCrankShaftSystemGearList,
                    context.FixedPlanet,
                    context.Root,
                    gear => ManualChecksIsGearMounted(gear, context.Shaft));
                context.PlanetInstalled = ManualChecksIsGearMounted(context.PlanetAlias, context.Shaft);

                context.SunAlias = ManualChecksFindAlias(
                    context.CrankSystem.mCrankShaftSystemGearList,
                    context.FixedSun,
                    context.Root,
                    gear => ManualChecksIsGearMounted(gear, context.Shaft));
                context.SunInstalled = ManualChecksIsGearMounted(context.SunAlias, context.Shaft);

                context.WheelAliasA = ManualChecksFindAlias(
                    context.CrankSystem.mCrankShaftSystemCycloidPinionList,
                    context.FixedWheelA,
                    context.Root,
                    wheel => ManualChecksIsCycloidMounted(wheel, context.Shaft));
                context.WheelAliasB = ManualChecksFindAlias(
                    context.CrankSystem.mCrankShaftSystemCycloidPinionList,
                    context.FixedWheelB,
                    context.Root,
                    wheel => ManualChecksIsCycloidMounted(wheel, context.Shaft));
                context.NeedleAliasA = ManualChecksFindAlias(
                    context.CrankSystem.mCrankShaftSystemSlewingBearingList,
                    context.FixedNeedleA,
                    context.Root,
                    needle => ManualChecksIsNeedleMounted(needle, context.Shaft));
                context.NeedleAliasB = ManualChecksFindAlias(
                    context.CrankSystem.mCrankShaftSystemSlewingBearingList,
                    context.FixedNeedleB,
                    context.Root,
                    needle => ManualChecksIsNeedleMounted(needle, context.Shaft));

                context.WheelInstalledA = ManualChecksIsCycloidMounted(context.WheelAliasA, context.Shaft);
                context.NeedleInstalledA = ManualChecksIsNeedleMounted(context.NeedleAliasA, context.Shaft);
                context.WheelInstalledB = ManualChecksIsCycloidMounted(context.WheelAliasB, context.Shaft);
                context.NeedleInstalledB = ManualChecksIsNeedleMounted(context.NeedleAliasB, context.Shaft);
            }

            try
            {
                context.Support = CaptureShaftSupportPickerSnapshot();
            }
            catch
            {
                context.Support = null;
            }
            ManualChecksFillSupportStatus(context, 1);
            ManualChecksFillSupportStatus(context, 2);
            return context;
        }

        private void ManualChecksFillSupportStatus(ManualChecksContext context, int side)
        {
            ShaftSupportPickerEndState? state = null;
            if (context.Support != null && context.Support.HasContext)
                state = side == 1 ? context.Support.Left : context.Support.Right;

            bool installed = false;
            CTANBearing? mounted = null;
            CTANBearing? designated = null;
            CTANBearing? target = null;
            string status;
            string detail;
            string actionLabel;

            if (state == null)
            {
                status = "未装配";
                detail = context.CrankSystem == null ? "缺少曲轴系" : "待选型";
                actionLabel = "去装配";
            }
            else if (state.Ambiguous)
            {
                status = "装配异常";
                detail = "同端存在多个对象";
                actionLabel = "去处理";
            }
            else if (state.Mounted.Count == 1)
            {
                mounted = state.Mounted[0];
                target = mounted;
                string summary = ManualChecksDescribeSupport(mounted);
                if (ManualChecksIsBearingMounted(mounted, context.Shaft))
                {
                    installed = true;
                    status = "已装配";
                    detail = string.Equals(summary, "待选型", StringComparison.Ordinal)
                        ? "已装配到" + (side == 1 ? "左端" : "右端")
                        : summary;
                    actionLabel = "查看";
                }
                else
                {
                    status = "装配异常";
                    detail = "图形未关联到当前轴";
                    actionLabel = "去处理";
                }
            }
            else if (state.Designated.Count == 1)
            {
                designated = state.Designated[0];
                target = designated;
                string summary = ManualChecksDescribeSupport(designated);
                if (string.Equals(summary, "待选型", StringComparison.Ordinal))
                {
                    status = "待选型";
                    detail = "未装配 · 需先选型";
                    actionLabel = "去选型";
                }
                else
                {
                    status = "未装配";
                    detail = summary;
                    actionLabel = "去装配";
                }
            }
            else
            {
                status = "未装配";
                detail = "待选型 · 需新建或选择支承";
                actionLabel = "去装配";
            }

            if (side == 1)
            {
                context.LeftMounted = mounted;
                context.LeftDesignated = designated;
                context.LeftBearing = target;
                context.LeftInstalled = installed;
                context.LeftStatus = status;
                context.LeftDetail = detail;
                context.LeftActionLabel = actionLabel;
            }
            else
            {
                context.RightMounted = mounted;
                context.RightDesignated = designated;
                context.RightBearing = target;
                context.RightInstalled = installed;
                context.RightStatus = status;
                context.RightDetail = detail;
                context.RightActionLabel = actionLabel;
            }
        }

        private static bool ManualChecksWheelComplete(ManualChecksContext context, int index)
        {
            return index == 0
                ? context.WheelInstalledA && context.NeedleInstalledA
                : context.WheelInstalledB && context.NeedleInstalledB;
        }

        private static string ManualChecksWheelMissingLabel(ManualChecksContext context, int index)
        {
            bool wheelMounted = index == 0 ? context.WheelInstalledA : context.WheelInstalledB;
            string letter = index == 0 ? "A" : "B";
            return wheelMounted
                ? "摆线轮" + letter + "配套滚针"
                : "摆线轮" + letter + "及配套滚针";
        }

        private string ManualChecksBuildProgress(ManualChecksContext context)
        {
            if (context.CrankSystem == null || context.Root == null)
                return "装配 0/5 · 缺少曲轴系";

            int installed = 0;
            var missing = new List<string>(5);
            if (context.PlanetInstalled)
                installed++;
            else
                missing.Add("行星轮");
            if (context.LeftInstalled)
                installed++;
            else
                missing.Add("左端支承");
            if (ManualChecksWheelComplete(context, 0))
                installed++;
            else
                missing.Add(ManualChecksWheelMissingLabel(context, 0));
            if (ManualChecksWheelComplete(context, 1))
                installed++;
            else
                missing.Add(ManualChecksWheelMissingLabel(context, 1));
            if (context.RightInstalled)
                installed++;
            else
                missing.Add("右端支承");

            string count = installed.ToString(CultureInfo.InvariantCulture);
            if (missing.Count == 0)
                return "装配 " + count + "/5 · 装配项齐全";
            if (missing.Count == 1)
                return "装配 " + count + "/5 · 缺" + missing[0];
            if (missing.Count == 2)
                return "装配 " + count + "/5 · 缺" + missing[0] + "、" + missing[1];
            return "装配 " + count + "/5 · 缺" + missing[0]
                + "等" + missing.Count.ToString(CultureInfo.InvariantCulture) + "项";
        }

        private string ManualAssemblyProgress()
        {
            return ManualChecksBuildProgress(ManualChecksBuildContext());
        }

        private static bool ManualChecksContainsReference<T>(IList<T>? list, T? item)
            where T : class
        {
            if (list == null || item == null)
                return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], item))
                    return true;
            }
            return false;
        }

        private static bool ManualChecksTargetMatches(
            CTANBasicContentPageObj? target,
            CTANBasicContentPageObj? candidate,
            bool allowSharedSource = true)
        {
            if (target == null || candidate == null)
                return false;
            if (ReferenceEquals(target, candidate))
                return true;
            return allowSharedSource && ManualChecksSharesSource(target, candidate);
        }

        private static string ManualChecksGetHeader(CTANBasicContentPageObj? page, string fallback)
        {
            if (page == null)
                return fallback;
            try
            {
                string header = page.mTreeViewItem?.Header?.ToString()?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(header))
                    return header;
                string name = page.mTreeViewItem?.Name?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
                string key = page.GetDataKey() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(key))
                    return key.Trim();
            }
            catch
            {
                // 仅用于清单显示，读取名称失败时回退。
            }
            return fallback;
        }

        private static string ManualChecksStatusBrushKey(bool installed, bool error)
        {
            if (installed)
                return "ShellAccentBrush";
            if (error)
                return "ShellExitTextHoverBrush";
            return "ShellMutedBrush";
        }

        private static TextBlock ManualChecksCreateText(
            string text,
            string fontSizeKey,
            string foregroundKey,
            bool semiBold = false,
            Thickness? margin = null)
        {
            var block = new TextBlock
            {
                Text = text ?? string.Empty,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = semiBold ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = margin ?? new Thickness(0)
            };
            block.SetResourceReference(TextBlock.FontSizeProperty, fontSizeKey);
            block.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
            return block;
        }

        private static Border ManualChecksCreateCard(
            string backgroundKey = "ShellSoftBrush",
            string borderKey = "ShellLineBrush",
            Thickness? padding = null)
        {
            var border = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = padding ?? new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 8),
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            border.SetResourceReference(Border.BackgroundProperty, backgroundKey);
            border.SetResourceReference(Border.BorderBrushProperty, borderKey);
            return border;
        }

        private static Button ManualChecksCreateButton(
            string text,
            string styleKey,
            Action action,
            bool compact,
            string? toolTip = null)
        {
            var button = new Button
            {
                Content = text,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = compact ? new Thickness(9, 4, 9, 4) : new Thickness(14, 7, 14, 7),
                MinWidth = 0,
                Margin = new Thickness(0)
            };
            if (compact)
            {
                button.MinHeight = 0;
                button.SetResourceReference(Control.FontSizeProperty, "ShellAuxFontSize");
            }
            button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
            if (!string.IsNullOrWhiteSpace(toolTip))
                button.ToolTip = toolTip;
            AutomationProperties.SetName(button, text);
            button.Click += (_, _) => action();
            return button;
        }

        private FrameworkElement BuildManualObjectList(
            int step,
            int side,
            CTANBasicContentPageObj? target)
        {
            var root = new Border
            {
                Name = "ManualObjectListRoot",
                MinWidth = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                BorderThickness = new Thickness(0),
                ClipToBounds = true,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            root.SetResourceReference(Border.BackgroundProperty, "ShellSidebarBrush");

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Padding = new Thickness(3, 4, 0, 6)
            };
            root.Child = scroll;

            var stack = new StackPanel();
            scroll.Content = stack;

            var axes = new StackPanel();
            ManualChecksBuildAxisObjectList(axes);
            stack.Children.Add(ManualChecksCreateListExpander(
                "曲轴轴段", axes, mManualAxesExpanded ?? step == 1, expanded => mManualAxesExpanded = expanded));

            ManualChecksContext context = ManualChecksBuildContext();
            stack.Children.Add(ManualChecksCreateListHeader("装配部件"));

            // 曲轴
            int sectionCount = context.Shaft?.OriginalAxisSections?.Count ?? 0;
            int geometrySectionCount = ManualChecksAxisGeometryCount(context);
            bool crankCurrent = context.Crank != null
                && context.CrankSystem != null
                && (ReferenceEquals(target, context.Crank) || ReferenceEquals(target, context.CrankSystem));
            if (step == 2 && side == 0 && target == null)
                crankCurrent = true;
            string crankStatus = context.Shaft == null
                ? "未设计"
                : geometrySectionCount > 0
                    ? "共 " + geometrySectionCount.ToString(CultureInfo.InvariantCulture) + " 段"
                    : "尚无轴段";
            stack.Children.Add(ManualChecksCreateListRow(
                "曲轴",
                crankStatus,
                context.DesignPage == null ? "缺少曲轴设计页" : "点击返回部件总览",
                crankCurrent,
                false,
                context.Shaft == null || sectionCount == 0,
                () => GoManualStep(2),
                "曲轴 · " + crankStatus));

            // 行星轮
            CTANBasicContentPageObj? planetTarget = context.PlanetInstalled && context.PlanetAlias != null
                ? context.PlanetAlias
                : context.FixedPlanet;
            bool planetCurrent = context.PlanetAlias != null || context.FixedPlanet != null
                ? (ManualChecksTargetMatches(target, context.FixedPlanet)
                    || ManualChecksTargetMatches(target, context.PlanetAlias))
                : false;
            string planetStatus = context.PlanetInstalled
                ? "已装配"
                : context.FixedPlanet != null ? "未装配" : "待选型";
            string planetDetail = context.PlanetInstalled
                ? "已装配到曲轴"
                : context.FixedPlanet != null ? "点击装配原行星轮" : "缺少固定行星轮数据";
            stack.Children.Add(ManualChecksCreateListRow(
                "行星轮",
                planetStatus,
                planetDetail,
                planetCurrent,
                context.PlanetInstalled,
                false,
                () => ManualChecksGoToPart(planetTarget),
                "行星轮 · " + planetStatus));

            // 左端支承
            stack.Children.Add(ManualChecksCreateSupportListRow(context, 1, side, target));

            // 摆线轮 A / B 与配套滚针
            stack.Children.Add(ManualChecksCreateWheelListRow(context, 0, target));
            stack.Children.Add(ManualChecksCreateWheelListRow(context, 1, target));

            // 右端支承
            stack.Children.Add(ManualChecksCreateSupportListRow(context, 2, side, target));

            // 其他实际部件与装配太阳轮次级入口
            stack.Children.Add(ManualChecksCreateListHeader("其他部件"));
            if (context.FixedSun != null || context.SunAlias != null)
            {
                CTANBasicContentPageObj? sunTarget = context.SunInstalled && context.SunAlias != null
                    ? context.SunAlias
                    : context.FixedSun;
                bool sunCurrent = ManualChecksTargetMatches(target, context.FixedSun)
                    || ManualChecksTargetMatches(target, context.SunAlias);
                stack.Children.Add(ManualChecksCreateListRow(
                    context.SunInstalled ? "太阳轮" : "装配太阳轮",
                    context.SunInstalled ? "已装配" : "未装配",
                    context.SunInstalled ? "已装配到曲轴" : "次级入口 · 点击装配",
                    sunCurrent,
                    context.SunInstalled,
                    false,
                    () => ManualChecksGoToPart(sunTarget),
                    context.SunInstalled ? "太阳轮 · 已装配" : "装配太阳轮 · 未装配"));
            }

            if (context.CrankSystem != null)
            {
                foreach (CTANInvGear gear in context.CrankSystem.mCrankShaftSystemGearList)
                {
                    if (gear == null
                        || ReferenceEquals(gear, context.PlanetAlias)
                        || ReferenceEquals(gear, context.SunAlias)
                        || ShaftAssemblyLinks.IsFixedMainModelPage(gear, context.Root))
                    {
                        continue;
                    }
                    bool mounted = ManualChecksIsGearMounted(gear, context.Shaft);
                    string name = ManualChecksGetHeader(gear, "其他齿轮");
                    stack.Children.Add(ManualChecksCreateListRow(
                        name,
                        mounted ? "已装配" : "未装配",
                        "其他齿轮 · 不计入五项",
                        ManualChecksTargetMatches(target, gear, false),
                        mounted,
                        false,
                        () => ManualChecksGoToPart(gear),
                        name + " · " + (mounted ? "已装配" : "未装配")));
                }

                foreach (CTANCycloidPinion wheel in context.CrankSystem.mCrankShaftSystemCycloidPinionList)
                {
                    if (wheel == null
                        || ReferenceEquals(wheel, context.WheelAliasA)
                        || ReferenceEquals(wheel, context.WheelAliasB)
                        || ShaftAssemblyLinks.IsFixedMainModelPage(wheel, context.Root))
                    {
                        continue;
                    }
                    bool mounted = ManualChecksIsCycloidMounted(wheel, context.Shaft);
                    string name = ManualChecksGetHeader(wheel, "其他摆线轮");
                    stack.Children.Add(ManualChecksCreateListRow(
                        name,
                        mounted ? "已装配" : "未装配",
                        "其他摆线轮 · 不计入五项",
                        ManualChecksTargetMatches(target, wheel, false),
                        mounted,
                        false,
                        () => ManualChecksGoToPart(wheel),
                        name + " · " + (mounted ? "已装配" : "未装配")));
                }

                foreach (CTANSlewingBearing needle in context.CrankSystem.mCrankShaftSystemSlewingBearingList)
                {
                    if (needle == null
                        || ReferenceEquals(needle, context.NeedleAliasA)
                        || ReferenceEquals(needle, context.NeedleAliasB)
                        || ShaftAssemblyLinks.IsFixedMainModelPage(needle, context.Root))
                    {
                        continue;
                    }
                    bool mounted = ManualChecksIsNeedleMounted(needle, context.Shaft);
                    string name = ManualChecksGetHeader(needle, "其他滚针");
                    stack.Children.Add(ManualChecksCreateListRow(
                        name,
                        mounted ? "已装配" : "未装配",
                        "其他滚针 · 不计入五项",
                        ManualChecksTargetMatches(target, needle, false),
                        mounted,
                        false,
                        () => ManualChecksGoToPart(needle),
                        name + " · " + (mounted ? "已装配" : "未装配")));
                }

                var displayedSupports = new HashSet<CTANBearing>(ReferenceEqualityComparer.Instance);
                ManualChecksAddSupportReferences(displayedSupports, context.Support?.Left?.Mounted);
                ManualChecksAddSupportReferences(displayedSupports, context.Support?.Left?.Designated);
                ManualChecksAddSupportReferences(displayedSupports, context.Support?.Right?.Mounted);
                ManualChecksAddSupportReferences(displayedSupports, context.Support?.Right?.Designated);
                ManualChecksAddSupportReferences(displayedSupports, context.Support?.Unassigned);
                ManualChecksAddSupportReferences(displayedSupports, context.Support?.Reserve);
                if (context.LeftBearing != null)
                    displayedSupports.Add(context.LeftBearing);
                if (context.RightBearing != null)
                    displayedSupports.Add(context.RightBearing);

                foreach (CTANBearing bearing in context.CrankSystem.mBearingList)
                {
                    if (bearing == null
                        || bearing is CTANSlewingBearing
                        || displayedSupports.Contains(bearing)
                        || ShaftAssemblyLinks.IsFixedMainModelPage(bearing, context.Root))
                    {
                        continue;
                    }
                    bool mounted = ManualChecksIsBearingMounted(bearing, context.Shaft);
                    string name = ManualChecksGetHeader(bearing, "其他支承");
                    stack.Children.Add(ManualChecksCreateListRow(
                        name,
                        mounted ? "已装配" : "未装配",
                        "其他支承 · 不计入五项",
                        ManualChecksTargetMatches(target, bearing, false),
                        mounted,
                        false,
                        () => ManualChecksGoToPart(bearing),
                        name + " · " + (mounted ? "已装配" : "未装配")));
                }
            }

            if (context.Support != null
                && context.Support.Unassigned != null
                && context.Support.Unassigned.Count > 0)
            {
                List<CTANBearing> pending = context.Support.Unassigned;
                var content = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (CTANBearing bearing in pending)
                {
                    if (bearing == null)
                        continue;
                    string name = ManualChecksGetHeader(bearing, "待分配支承");
                    content.Children.Add(ManualChecksCreateListRow(
                        name,
                        "待分配",
                        "未装配 · 不计入进度",
                        ManualChecksTargetMatches(target, bearing, false),
                        false,
                        false,
                        () => ManualChecksGoToPart(bearing),
                        name + " · 待分配 · " + ManualChecksDescribeSupport(bearing)));
                }
                Expander expander = ManualChecksCreateListExpander(
                    "待分配 (" + pending.Count.ToString(CultureInfo.InvariantCulture) + ")",
                    content,
                    mManualObjectPendingExpanded,
                    expanded => mManualObjectPendingExpanded = expanded);
                stack.Children.Add(expander);
            }

            if (context.Support != null
                && context.Support.Reserve != null
                && context.Support.Reserve.Count > 0)
            {
                List<CTANBearing> reserve = context.Support.Reserve;
                var content = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (CTANBearing bearing in reserve)
                {
                    if (bearing == null)
                        continue;
                    string name = ManualChecksGetHeader(bearing, "备用支承");
                    content.Children.Add(ManualChecksCreateListRow(
                        name,
                        "备用",
                        "不参与计算",
                        ManualChecksTargetMatches(target, bearing, false),
                        false,
                        false,
                        () => ManualChecksGoToPart(bearing),
                        name + " · 备用 · " + ManualChecksDescribeSupport(bearing)));
                }
                Expander expander = ManualChecksCreateListExpander(
                    "备用 (" + reserve.Count.ToString(CultureInfo.InvariantCulture) + ")",
                    content,
                    mManualObjectReserveExpanded,
                    expanded => mManualObjectReserveExpanded = expanded);
                stack.Children.Add(expander);
            }

            return root;
        }

        private void ManualChecksBuildAxisObjectList(StackPanel stack)
        {
            stack.Children.Add(ManualChecksCreateListHeader("轴段"));
            CTANGirderPage? page = ManualChecksDesignPage();
            List<DrawAxisDimension>? sections = page?.currentShaft?.OriginalAxisSections;
            if (page == null || sections == null || sections.Count == 0)
            {
                stack.Children.Add(ManualChecksCreateListCaption(
                    page == null ? "缺少曲轴设计页" : "尚无轴段；请在右侧插入轴段。"));
                return;
            }

            stack.Children.Add(ManualChecksCreateListCaption("选择下方轴段，在图中定位"));
            List<ManualAxisGeometryInfo> geometries = BuildManualAxisGeometryInfos(page);
            ResolveManualAxisSelection(page, geometries, out int selectedOriginalIndex, out int selectedSplitIndex);
            if (geometries.Count == 0)
            {
                double cursor = 0;
                for (int i = 0; i < sections.Count; i++)
                {
                    int sectionIndex = i;
                    DrawAxisDimension? section = sections[i];
                    double lengthValue = section != null ? section.BaseWidth : 0;
                    if (!double.IsFinite(lengthValue) || lengthValue < 0)
                        lengthValue = 0;
                    double start = cursor;
                    double end = start + lengthValue;
                    cursor = end;
                    bool isEccentric = section != null
                        && (section.IsPeccentricshaft || section.SectionType == 2);
                    double eccentricAmount = isEccentric && double.IsFinite(section!.EccentricDiameter)
                        ? section.EccentricDiameter
                        : 0;
                    string title = FormatManualAxisGeometryName(sectionIndex);
                    string outerDiameter = section != null
                        ? FormatManualAxisGeometryNumber(section.BaseOuterDiameter)
                        : "—";
                    string innerDiameter = section != null
                        ? FormatManualAxisGeometryNumber(section.BaseInnerDiameter)
                        : "—";
                    string length = section != null
                        ? FormatManualAxisGeometryNumber(section.BaseWidth)
                        : "—";
                    string status = "Ø" + outerDiameter
                        + " · 长 " + length + " mm";
                    string toolTip = title
                        + " · 轴向 " + FormatManualAxisGeometryNumber(start)
                        + "–" + FormatManualAxisGeometryNumber(end)
                        + " mm · 长 " + length
                        + " mm · 外径 Ø" + outerDiameter
                        + " mm · 内径 Ø" + innerDiameter
                        + " mm · 偏心 " + FormatManualAxisSignedEccentric(eccentricAmount)
                        + " mm";
                    stack.Children.Add(ManualChecksCreateListRow(
                        title,
                        status,
                        string.Empty,
                        sectionIndex == selectedOriginalIndex,
                        false,
                        false,
                        () => ManualChecksSelectAxisSection(sectionIndex),
                        toolTip));
                }
                return;
            }

            geometries.Sort((first, second) => first.SplitIndex.CompareTo(second.SplitIndex));
            for (int g = 0; g < geometries.Count; g++)
            {
                ManualAxisGeometryInfo geometry = geometries[g];
                int originalIndex = geometry.OriginalIndex;
                int geometrySplitIndex = geometry.SplitIndex;
                string geometryTitle = geometry.DisplayName;
                string geometryStatus =
                    "Ø" + FormatManualAxisGeometryNumber(geometry.OuterDiameter)
                    + " · 长 " + FormatManualAxisGeometryNumber(geometry.Length)
                    + " mm";
                string geometryToolTip =
                    geometryTitle
                    + " · 轴向 " + FormatManualAxisGeometryNumber(geometry.AxialStart)
                    + "–" + FormatManualAxisGeometryNumber(geometry.AxialEnd)
                    + " mm · 长 " + FormatManualAxisGeometryNumber(geometry.Length)
                    + " mm · 外径 Ø" + FormatManualAxisGeometryNumber(geometry.OuterDiameter)
                    + " mm · 内径 Ø" + FormatManualAxisGeometryNumber(geometry.InnerDiameter)
                    + " mm · 偏心 " + FormatManualAxisSignedEccentric(geometry.EccentricAmount)
                    + " mm";
                stack.Children.Add(ManualChecksCreateListRow(
                    geometryTitle,
                    geometryStatus,
                    string.Empty,
                    geometry.OriginalIndex == selectedOriginalIndex
                        && geometry.SplitIndex == selectedSplitIndex,
                    false,
                    false,
                    () => SelectManualAxisGeometry(originalIndex, geometrySplitIndex),
                    geometryToolTip));
            }
        }

        private static int ManualChecksAxisGeometryCount(ManualChecksContext context)
        {
            List<DrawAxisDimension>? geometries = context.Shaft?.AxisSections;
            int geometryCount = 0;
            if (geometries != null)
            {
                for (int i = 0; i < geometries.Count; i++)
                {
                    if (geometries[i] != null)
                        geometryCount++;
                }
            }
            if (geometryCount > 0)
                return geometryCount;
            return context.Shaft?.OriginalAxisSections?.Count ?? 0;
        }

        private void ManualChecksSelectAxisSection(int index)
        {
            CTANGirderPage? page = ManualChecksDesignPage();
            List<ManualAxisGeometryInfo> geometries = BuildManualAxisGeometryInfos(page);
            for (int i = 0; i < geometries.Count; i++)
            {
                if (geometries[i].OriginalIndex == index)
                {
                    SelectManualAxisGeometry(index, geometries[i].SplitIndex);
                    return;
                }
            }
            SelectManualAxis(index);
        }

        private static TextBlock ManualChecksCreateListHeader(string text)
        {
            return ManualChecksCreateText(
                text,
                "ShellNavTitleFontSize",
                "ShellNavTitleBrush",
                true,
                new Thickness(4, 2, 4, 3));
        }

        private static TextBlock ManualChecksCreateListCaption(string text)
        {
            return ManualChecksCreateText(
                text,
                "ShellAuxFontSize",
                "ShellMutedBrush",
                false,
                new Thickness(4, 0, 4, 7));
        }

        private FrameworkElement ManualChecksCreateListRow(
            string title,
            string status,
            string detail,
            bool current,
            bool installed,
            bool error,
            Action click,
            string? toolTip = null,
            double indent = 0)
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(indent, 0, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            if (current)
            {
                border.SetResourceReference(Border.BackgroundProperty, "ShellTreeSelectedBrush");
                border.SetResourceReference(Border.BorderBrushProperty, "ShellTreeSelectedBorderBrush");

            }
            else
            {
                border.Background = Brushes.Transparent;
                border.BorderBrush = Brushes.Transparent;
            }

            var content = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var titleBlock = new TextBlock
            {
                Text = title ?? string.Empty,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold,
                LineHeight = 17,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            titleBlock.SetResourceReference(TextBlock.FontSizeProperty, "ShellNavItemFontSize");
            titleBlock.SetResourceReference(
                TextBlock.ForegroundProperty,
                current ? "ShellTreeSelectedTextBrush" : "ShellInkBrush");
            content.Children.Add(titleBlock);

            var statusBlock = new TextBlock
            {
                Text = status ?? string.Empty,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 0),
                LineHeight = 15,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            statusBlock.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            statusBlock.SetResourceReference(
                TextBlock.ForegroundProperty,
                ManualChecksStatusBrushKey(installed, error));
            content.Children.Add(statusBlock);

            string effectiveToolTip = toolTip ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(detail))
            {
                if (effectiveToolTip.Length == 0)
                    effectiveToolTip = detail;
                else if (!effectiveToolTip.Contains(detail, StringComparison.Ordinal))
                    effectiveToolTip = effectiveToolTip + " · " + detail;
            }

            var button = new Button
            {
                Content = content,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Padding = new Thickness(7, 3, 7, 3),
                MinHeight = 0,
                MinWidth = 0,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "ShellToolButtonStyle");
            if (!string.IsNullOrWhiteSpace(effectiveToolTip))
                button.ToolTip = effectiveToolTip;
            content.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ActualWidth")
                {
                    Source = button,
                    Mode = BindingMode.OneWay,
                    Converter = new ManualChecksInsetConverter(18.0)
                });
            AutomationProperties.SetName(button, title + " " + status + (detail ?? string.Empty));
            button.Click += (_, _) => click();
            border.Child = button;
            return border;
        }

        private FrameworkElement ManualChecksCreateSupportListRow(
            ManualChecksContext context,
            int rowSide,
            int requestedSide,
            CTANBasicContentPageObj? target)
        {
            bool current = ManualChecksSupportRowIsCurrent(context, rowSide, requestedSide, target);
            bool installed = rowSide == 1 ? context.LeftInstalled : context.RightInstalled;
            string status = rowSide == 1 ? context.LeftStatus : context.RightStatus;
            string detail = rowSide == 1 ? context.LeftDetail : context.RightDetail;
            string title = rowSide == 1 ? "左端支承" : "右端支承";
            bool error = string.Equals(status, "装配异常", StringComparison.Ordinal);
            return ManualChecksCreateListRow(
                title,
                status,
                detail,
                current,
                installed,
                error,
                () => ManualChecksGoToSupport(context, rowSide),
                title + " · " + status + " · " + detail);
        }

        private FrameworkElement ManualChecksCreateWheelListRow(
            ManualChecksContext context,
            int index,
            CTANBasicContentPageObj? target)
        {
            bool wheelMounted = index == 0 ? context.WheelInstalledA : context.WheelInstalledB;
            bool needleMounted = index == 0 ? context.NeedleInstalledA : context.NeedleInstalledB;
            CTANCycloidPinion? fixedWheel = index == 0 ? context.FixedWheelA : context.FixedWheelB;
            CTANCycloidPinion? wheelAlias = index == 0 ? context.WheelAliasA : context.WheelAliasB;
            CTANSlewingBearing? fixedNeedle = index == 0 ? context.FixedNeedleA : context.FixedNeedleB;
            CTANSlewingBearing? needleAlias = index == 0 ? context.NeedleAliasA : context.NeedleAliasB;
            string letter = index == 0 ? "A" : "B";

            string status;
            string detail;
            bool error = false;
            if (wheelMounted && needleMounted)
            {
                status = "已装配";
                detail = "含配套滚针";
            }
            else if (wheelMounted)
            {
                status = "缺配套滚针";
                detail = "摆线轮已装配 · 配套滚针未装配";
                error = true;
            }
            else if (needleMounted)
            {
                status = "缺摆线轮";
                detail = "配套滚针已装配 · 摆线轮未装配";
                error = true;
            }
            else if (fixedWheel != null || wheelAlias != null)
            {
                status = "未装配";
                detail = "摆线轮与配套滚针均未装配";
            }
            else
            {
                status = "待选型";
                detail = "缺少固定摆线轮数据";
            }

            CTANBasicContentPageObj? partTarget = wheelMounted && wheelAlias != null
                ? wheelAlias
                : fixedWheel;
            bool current = ManualChecksTargetMatches(target, fixedWheel)
                || ManualChecksTargetMatches(target, wheelAlias)
                || ManualChecksTargetMatches(target, fixedNeedle)
                || ManualChecksTargetMatches(target, needleAlias);
            string title = "摆线轮 " + letter + " · 滚针";
            return ManualChecksCreateListRow(
                title,
                status,
                detail,
                current,
                wheelMounted && needleMounted,
                error,
                () => ManualChecksGoToPart(partTarget),
                title + " · " + status + " · " + detail);
        }

        private static void ManualChecksAddSupportReferences(
            HashSet<CTANBearing> target,
            List<CTANBearing>? source)
        {
            if (source == null)
                return;
            foreach (CTANBearing bearing in source)
            {
                if (bearing != null)
                    target.Add(bearing);
            }
        }

        private static Expander ManualChecksCreateListExpander(
            string title,
            FrameworkElement content,
            bool expanded,
            Action<bool> onExpandedChanged)
        {
            var header = ManualChecksCreateText(
                title,
                "ShellNavItemFontSize",
                "ShellMutedBrush",
                true);
            var expander = new Expander
            {
                Header = header,
                Content = content,
                IsExpanded = expanded,
                Margin = new Thickness(0, 4, 0, 2),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0)
            };
            AutomationProperties.SetName(expander, title);
            expander.Expanded += (_, _) => onExpandedChanged(true);
            expander.Collapsed += (_, _) => onExpandedChanged(false);
            return expander;
        }

        private static bool ManualChecksSupportOwnedBySide(
            ManualChecksContext context,
            int rowSide,
            CTANBearing bearing)
        {
            ShaftSupportPickerEndState? state = null;
            if (context.Support != null && context.Support.HasContext)
                state = rowSide == 1 ? context.Support.Left : context.Support.Right;
            if (state == null)
                return rowSide == 1
                    ? ReferenceEquals(context.LeftBearing, bearing)
                    : ReferenceEquals(context.RightBearing, bearing);
            return ManualChecksContainsReference(state.Mounted, bearing)
                || ManualChecksContainsReference(state.Designated, bearing);
        }

        private static bool ManualChecksSupportRowIsCurrent(
            ManualChecksContext context,
            int rowSide,
            int requestedSide,
            CTANBasicContentPageObj? target)
        {
            if (target is CTANBearing bearing
                && ManualChecksSupportOwnedBySide(context, rowSide, bearing))
            {
                return true;
            }
            return requestedSide == rowSide && target == null;
        }

        private void ManualChecksGoToPart(CTANBasicContentPageObj? target, int side = 0)
        {
            if (target != null)
                GoManualStep(2, side, target);
            else if (side == 1 || side == 2)
                GoManualStep(2, side);
            else
                GoManualStep(2);
        }

        private void ManualChecksGoToSupport(ManualChecksContext context, int side)
        {
            CTANBearing? bearing = side == 1 ? context.LeftBearing : context.RightBearing;
            ManualChecksGoToPart(bearing, side);
        }

        private FrameworkElement BuildManualCheckPane()
        {
            ManualChecksContext context = ManualChecksBuildContext();
            string progress = ManualChecksBuildProgress(context);
            string preflightError;
            if (context.CrankSystem == null)
            {
                preflightError = "当前工程没有可用的曲轴系，无法进行曲轴系预检。";
            }
            else
            {
                try
                {
                    preflightError = context.CrankSystem.ValidateCrankShaftCalculationPreflight() ?? string.Empty;
                }
                catch (Exception ex)
                {
                    preflightError = "预检执行异常：" + ex.Message;
                }
            }
            preflightError = preflightError.Trim();
            if (preflightError.Length > 0)
                preflightError = preflightError.Replace("左右端支承", "部件装配");
            bool ready = context.CrankSystem != null && preflightError.Length == 0;

            var root = new Border
            {
                Name = "ManualCheckPaneRoot",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                BorderThickness = new Thickness(0),
                UseLayoutRounding = true,
                SnapsToDevicePixels = true
            };
            root.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Padding = new Thickness(14, 12, 14, 16)
            };
            var stack = new StackPanel();
            scroll.Content = stack;
            root.Child = scroll;

            stack.Children.Add(ManualChecksCreateText(
                "装配检查",
                "ShellSectionTitleFontSize",
                "ShellNavTitleBrush",
                true,
                new Thickness(0, 0, 0, 4)));
            var progressBlock = ManualChecksCreateText(
                progress,
                "ShellAuxFontSize",
                "ShellMutedBrush",
                false,
                new Thickness(0, 0, 0, 10));
            progressBlock.ToolTip = "五项装配：行星轮、左端支承、摆线轮 A 与配套滚针、摆线轮 B 与配套滚针、右端支承；仅统计实际装配项。";
            stack.Children.Add(progressBlock);

            Border preflightCard = ManualChecksCreateCard(
                ready ? "ShellAccentSoftBrush" : "ShellSoftBrush",
                ready ? "ShellAccentBrush" : "ShellLineBrush");
            var preflightPanel = new StackPanel();
            preflightPanel.Children.Add(ManualChecksCreateText(
                "计算预检",
                "ShellAuxFontSize",
                "ShellMutedBrush"));
            if (ready)
            {
                preflightPanel.Children.Add(ManualChecksCreateText(
                    "预检通过",
                    "ShellBaseFontSize",
                    "ShellAccentBrush",
                    true,
                    new Thickness(0, 3, 0, 0)));
                preflightPanel.Children.Add(ManualChecksCreateText(
                    "装配满足计算条件，可计算或查看应力结果。",
                    "ShellAuxFontSize",
                    "ShellTextBrush",
                    false,
                    new Thickness(0, 4, 0, 0)));
            }
            else
            {
                preflightPanel.Children.Add(ManualChecksCreateText(
                    preflightError,
                    "ShellBaseFontSize",
                    "ShellInkBrush",
                    true,
                    new Thickness(0, 3, 0, 0)));
                Button fixButton = ManualChecksCreateButton(
                    ManualChecksPreflightFixLabel(context, preflightError),
                    "ShellPrimaryButtonStyle",
                    () => ManualChecksGoToPreflightIssue(context, preflightError),
                    compact: false,
                    toolTip: "返回对应部件或轴段检查并修正");
                fixButton.HorizontalAlignment = HorizontalAlignment.Left;
                fixButton.Margin = new Thickness(0, 8, 0, 0);
                preflightPanel.Children.Add(fixButton);
            }
            preflightCard.Child = preflightPanel;
            stack.Children.Add(preflightCard);

            if (ready)
            {
                Border actionCard = ManualChecksCreateCard("ShellSurfaceBrush", "ShellLineBrush");
                var actionPanel = new StackPanel();
                Button calculateButton = ManualChecksCreateButton(
                    "计算整个曲轴系",
                    "ShellPrimaryButtonStyle",
                    ManualChecksCalculateClick,
                    compact: false,
                    toolTip: "按当前轴段与装配计算弯曲正应力与剪应力；不会自动执行");
                calculateButton.HorizontalAlignment = HorizontalAlignment.Stretch;
                calculateButton.Margin = new Thickness(0, 0, 0, 6);
                actionPanel.Children.Add(calculateButton);
                Button resultButton = ManualChecksCreateButton(
                    "应力结果",
                    "ShellToolButtonStyle",
                    ManualChecksResultClick,
                    compact: false,
                    toolTip: "查看曲轴应力曲线");
                resultButton.HorizontalAlignment = HorizontalAlignment.Stretch;
                actionPanel.Children.Add(resultButton);
                actionCard.Child = actionPanel;
                stack.Children.Add(actionCard);
            }

            stack.Children.Add(ManualChecksCreateText(
                "装配明细",
                "ShellBaseFontSize",
                "ShellNavTitleBrush",
                true,
                new Thickness(0, 4, 0, 6)));

            // 曲轴轴段
            int sectionCount = context.Shaft?.OriginalAxisSections?.Count ?? 0;
            int geometrySectionCount = ManualChecksAxisGeometryCount(context);
            bool crankReady = context.Shaft != null && sectionCount > 0;
            ManualChecksAddCheckItem(
                stack,
                "曲轴轴段",
                crankReady
                    ? "共 " + geometrySectionCount.ToString(CultureInfo.InvariantCulture) + " 段"
                    : context.Shaft == null ? "未设计曲轴" : "尚无轴段",
                crankReady
                    ? "原始轴段可编辑；内孔、锥形或偏心原始截面不能按实心轴计算。"
                    : "请先到轴段阶段插入或设计轴段。",
                ManualChecksStatusBrushKey(crankReady, !crankReady),
                crankReady ? "编辑" : "去编辑",
                () => GoManualStep(1));

            // 行星轮
            string planetStatus = context.PlanetInstalled
                ? "已装配"
                : context.FixedPlanet != null ? "未装配" : "缺少固定源";
            string planetDetail = context.PlanetInstalled
                ? "原行星轮已装配到当前曲轴。"
                : context.FixedPlanet != null
                    ? "需装配原行星轮一套齿轮。"
                    : "渐开线齿轮副缺少固定行星轮数据。";
            CTANBasicContentPageObj? planetTarget = context.PlanetInstalled && context.PlanetAlias != null
                ? context.PlanetAlias
                : context.FixedPlanet;
            ManualChecksAddCheckItem(
                stack,
                "行星轮",
                planetStatus,
                planetDetail,
                ManualChecksStatusBrushKey(context.PlanetInstalled, !context.PlanetInstalled),
                context.PlanetInstalled ? "查看" : "去装配",
                () => ManualChecksGoToPart(planetTarget));

            // 左端支承
            ManualChecksAddCheckItem(
                stack,
                "左端支承",
                context.LeftStatus,
                context.LeftDetail,
                ManualChecksStatusBrushKey(context.LeftInstalled, !context.LeftInstalled),
                context.LeftActionLabel,
                () => ManualChecksGoToSupport(context, 1));

            // 摆线轮 A / B 与配套滚针
            ManualChecksAddWheelCheckItem(stack, context, 0);
            ManualChecksAddWheelCheckItem(stack, context, 1);

            // 右端支承
            ManualChecksAddCheckItem(
                stack,
                "右端支承",
                context.RightStatus,
                context.RightDetail,
                ManualChecksStatusBrushKey(context.RightInstalled, !context.RightInstalled),
                context.RightActionLabel,
                () => ManualChecksGoToSupport(context, 2));

            Border limitsCard = ManualChecksCreateCard();
            var limitsPanel = new StackPanel();
            ManualChecksAddBullet(limitsPanel, "仅支持实心直轴原始轴段；内孔、锥形、偏心原始截面不能按实心轴计算。");
            ManualChecksAddBullet(limitsPanel, "仅支持左/右两件圆锥滚子端支承、原行星轮一套、摆线轮 A/B 各带配套滚针。");
            ManualChecksAddBullet(limitsPanel, "备用支承不参与计算；未装配/待分配支承及额外齿轮、摆线轮或滚针支承会导致预检失败。");
            ManualChecksAddBullet(limitsPanel, "太阳轮等额外部件保留在清单中，但当前原生应力分析只包含原行星轮一套。", true);
            limitsCard.Child = limitsPanel;
            var limitsExpander = new Expander
            {
                Header = ManualChecksCreateText(
                    "计算限制",
                    "ShellBaseFontSize",
                    "ShellNavTitleBrush",
                    true),
                Content = limitsCard,
                IsExpanded = false,
                Margin = new Thickness(0, 4, 0, 2),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(0)
            };
            AutomationProperties.SetName(limitsExpander, "计算限制");
            stack.Children.Add(limitsExpander);

            return root;
        }

        private void ManualChecksAddWheelCheckItem(
            StackPanel stack,
            ManualChecksContext context,
            int index)
        {
            bool wheelMounted = index == 0 ? context.WheelInstalledA : context.WheelInstalledB;
            bool needleMounted = index == 0 ? context.NeedleInstalledA : context.NeedleInstalledB;
            CTANCycloidPinion? fixedWheel = index == 0 ? context.FixedWheelA : context.FixedWheelB;
            CTANCycloidPinion? wheelAlias = index == 0 ? context.WheelAliasA : context.WheelAliasB;
            string letter = index == 0 ? "A" : "B";
            bool complete = wheelMounted && needleMounted;
            string status;
            string detail;
            string actionLabel;
            if (complete)
            {
                status = "已装配";
                detail = "摆线轮：" + "已装配；配套滚针：已装配。";
                actionLabel = "查看";
            }
            else if (wheelMounted)
            {
                status = "缺配套滚针";
                detail = "摆线轮：已装配；配套滚针：未装配。";
                actionLabel = "去处理";
            }
            else if (needleMounted)
            {
                status = "缺摆线轮";
                detail = "摆线轮：未装配；配套滚针：已装配。";
                actionLabel = "去处理";
            }
            else if (fixedWheel != null || wheelAlias != null)
            {
                status = "未装配";
                detail = "摆线轮：未装配；配套滚针：未装配。";
                actionLabel = "去装配";
            }
            else
            {
                status = "缺少固定源";
                detail = "摆线针轮副缺少固定摆线轮数据。";
                actionLabel = "去检查";
            }

            CTANBasicContentPageObj? partTarget = wheelMounted && wheelAlias != null
                ? wheelAlias
                : fixedWheel;
            ManualChecksAddCheckItem(
                stack,
                "摆线轮 " + letter + " · 滚针",
                status,
                detail,
                ManualChecksStatusBrushKey(complete, !complete),
                actionLabel,
                () => ManualChecksGoToPart(partTarget));
        }

        private static void ManualChecksAddCheckItem(
            StackPanel stack,
            string title,
            string status,
            string detail,
            string statusBrushKey,
            string actionText,
            Action action)
        {
            Border card = ManualChecksCreateCard();
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = GridLength.Auto
            });

            var textPanel = new StackPanel
            {
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            textPanel.Children.Add(ManualChecksCreateText(
                title,
                "ShellBaseFontSize",
                "ShellInkBrush",
                true));
            textPanel.Children.Add(ManualChecksCreateText(
                status,
                "ShellAuxFontSize",
                statusBrushKey,
                false,
                new Thickness(0, 3, 0, 0)));
            if (!string.IsNullOrWhiteSpace(detail))
            {
                textPanel.Children.Add(ManualChecksCreateText(
                    detail,
                    "ShellAuxFontSize",
                    "ShellMutedBrush",
                    false,
                    new Thickness(0, 2, 0, 0)));
            }
            Grid.SetColumn(textPanel, 0);
            grid.Children.Add(textPanel);

            Button button = ManualChecksCreateButton(
                actionText,
                "ShellToolButtonStyle",
                action,
                compact: true,
                toolTip: actionText + "：" + title);
            button.HorizontalAlignment = HorizontalAlignment.Right;
            button.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(button, 1);
            grid.Children.Add(button);

            card.Child = grid;
            stack.Children.Add(card);
        }

        private static void ManualChecksAddBullet(StackPanel panel, string text, bool last = false)
        {
            panel.Children.Add(ManualChecksCreateText(
                "• " + text,
                "ShellAuxFontSize",
                "ShellTextBrush",
                false,
                new Thickness(0, 0, 0, last ? 0 : 4)));
        }

        private static string ManualChecksClassifyPreflightIssue(
            ManualChecksContext context,
            string error)
        {
            string message = error ?? string.Empty;
            bool mentionsWheel = message.Contains("摆线轮", StringComparison.Ordinal)
                || message.Contains("滚针", StringComparison.Ordinal);
            if (mentionsWheel)
            {
                bool rightWheel = message.Contains("索引 1", StringComparison.Ordinal)
                    || message.Contains("摆线轮 B", StringComparison.Ordinal)
                    || message.Contains("摆线轮B", StringComparison.Ordinal)
                    || (message.Contains("右", StringComparison.Ordinal)
                        && message.Contains("摆线轮", StringComparison.Ordinal));
                bool leftWheel = message.Contains("索引 0", StringComparison.Ordinal)
                    || message.Contains("摆线轮 A", StringComparison.Ordinal)
                    || message.Contains("摆线轮A", StringComparison.Ordinal)
                    || (message.Contains("左", StringComparison.Ordinal)
                        && message.Contains("摆线轮", StringComparison.Ordinal));
                if (rightWheel && !leftWheel)
                    return "wheelB";
                if (leftWheel && !rightWheel)
                    return "wheelA";
                if (!ManualChecksWheelComplete(context, 0))
                    return "wheelA";
                if (!ManualChecksWheelComplete(context, 1))
                    return "wheelB";
                return "wheelA";
            }

            bool mentionsGear = message.Contains("行星轮", StringComparison.Ordinal)
                || message.Contains("齿轮", StringComparison.Ordinal)
                || message.Contains("渐开线", StringComparison.Ordinal);
            if (mentionsGear)
            {
                if (!context.PlanetInstalled)
                    return "planet";
                bool extraGear = message.Contains("额外齿轮", StringComparison.Ordinal)
                    || message.Contains("一套齿轮", StringComparison.Ordinal)
                    || message.Contains("包含额外", StringComparison.Ordinal);
                if (extraGear)
                    return context.SunInstalled || context.SunAlias != null ? "sun" : "overview";
                return "planet";
            }

            bool mentionsSupport = message.Contains("支承", StringComparison.Ordinal)
                || message.Contains("圆锥滚子", StringComparison.Ordinal)
                || message.Contains("轴承", StringComparison.Ordinal);
            if (mentionsSupport)
            {
                bool leftSupport = message.Contains("左端", StringComparison.Ordinal)
                    || message.Contains("左侧", StringComparison.Ordinal)
                    || message.Contains("左边", StringComparison.Ordinal);
                bool rightSupport = message.Contains("右端", StringComparison.Ordinal)
                    || message.Contains("右侧", StringComparison.Ordinal)
                    || message.Contains("右边", StringComparison.Ordinal);
                if (leftSupport && !rightSupport)
                    return "left";
                if (rightSupport && !leftSupport)
                    return "right";
                if (!context.LeftInstalled)
                    return "left";
                if (!context.RightInstalled)
                    return "right";
                if (message.Contains("存在未装配支承", StringComparison.Ordinal)
                    || message.Contains("空支承", StringComparison.Ordinal)
                    || message.Contains("重复引用", StringComparison.Ordinal))
                {
                    return "overview";
                }
                return "left";
            }

            bool mentionsAxis = message.Contains("轴段", StringComparison.Ordinal)
                || message.Contains("曲轴", StringComparison.Ordinal)
                || message.Contains("内孔", StringComparison.Ordinal)
                || message.Contains("锥形", StringComparison.Ordinal)
                || message.Contains("偏心", StringComparison.Ordinal)
                || message.Contains("原始", StringComparison.Ordinal);
            if (mentionsAxis)
                return "axis";
            return "overview";
        }

        private static string ManualChecksPreflightFixLabel(
            ManualChecksContext context,
            string error)
        {
            switch (ManualChecksClassifyPreflightIssue(context, error))
            {
                case "axis":
                    return "去修正轴段";
                case "planet":
                    return "去处理行星轮";
                case "left":
                    return "去处理左端支承";
                case "wheelA":
                    return "去处理摆线轮 A";
                case "wheelB":
                    return "去处理摆线轮 B";
                case "right":
                    return "去处理右端支承";
                case "sun":
                    return "去处理太阳轮";
                default:
                    return "去部件总览检查";
            }
        }

        private void ManualChecksGoToPreflightIssue(
            ManualChecksContext context,
            string error)
        {
            switch (ManualChecksClassifyPreflightIssue(context, error))
            {
                case "axis":
                    GoManualStep(1);
                    break;
                case "planet":
                    ManualChecksGoToPart(
                        context.PlanetInstalled && context.PlanetAlias != null
                            ? context.PlanetAlias
                            : context.FixedPlanet);
                    break;
                case "left":
                    ManualChecksGoToSupport(context, 1);
                    break;
                case "wheelA":
                    ManualChecksGoToWheel(context, 0);
                    break;
                case "wheelB":
                    ManualChecksGoToWheel(context, 1);
                    break;
                case "right":
                    ManualChecksGoToSupport(context, 2);
                    break;
                case "sun":
                    ManualChecksGoToPart(
                        context.SunInstalled && context.SunAlias != null
                            ? context.SunAlias
                            : context.FixedSun);
                    break;
                default:
                    GoManualStep(2);
                    break;
            }
        }

        private void ManualChecksGoToWheel(ManualChecksContext context, int index)
        {
            bool wheelMounted = index == 0 ? context.WheelInstalledA : context.WheelInstalledB;
            CTANCycloidPinion? wheelAlias = index == 0 ? context.WheelAliasA : context.WheelAliasB;
            CTANCycloidPinion? fixedWheel = index == 0 ? context.FixedWheelA : context.FixedWheelB;
            CTANBasicContentPageObj? target = wheelMounted && wheelAlias != null
                ? wheelAlias
                : fixedWheel;
            ManualChecksGoToPart(target);
        }

        private void ManualChecksCalculateClick()
        {
            ShellShaftCalculateButton_Click(this, new RoutedEventArgs());
            GoManualStep(3);
        }

        private void ManualChecksResultClick()
        {
            ShellShaftResultButton_Click(this, new RoutedEventArgs());
            GoManualStep(3);
            if (mContentTab != null
                && mOutputTab != null
                && !ReferenceEquals(mContentTab.SelectedItem, mOutputTab))
            {
                mContentTab.SelectedItem = mOutputTab;
            }
        }
    }
}
