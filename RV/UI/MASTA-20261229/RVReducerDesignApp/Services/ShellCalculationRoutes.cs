using System;
using System.Collections.Generic;
using System.Reflection;

namespace RVReducerDesignApp
{
    public enum ShellCalculationRouteKind
    {
        None,
        Whole,
        GearPair,
        CycloidPair,
        CrankShaftSystem,
        DirectObject,
        DedicatedEntry
    }

    /// <summary>
    /// 当前对象到实际计算目标、计算范围文案与结果作用范围的只读解析。
    /// 仅按真实对象 ReferenceEquals 解析，不按模块/树节点后缀推断。
    /// </summary>
    public sealed class ShellCalculationRoute
    {
        public ShellCalculationRouteKind Kind { get; init; }
        public string ScopeName { get; init; } = string.Empty;
        public string ButtonCaption { get; init; } = "计算";
        public string ButtonToolTip { get; init; } = string.Empty;
        public string ScopeDescription { get; init; } = string.Empty;
        public string ExecutionNotice { get; init; } = string.Empty;
        public string NoExecutionNotice { get; init; } = string.Empty;
        public CTANBasicContentPageObj? Target { get; init; }
        public IReadOnlyList<CTANBasicContentPageObj> MemberPages { get; init; } = Array.Empty<CTANBasicContentPageObj>();

        public bool HasDirectCalculation => Target != null;
    }

    /// <summary>
    /// 多对象共享计算结果时的整体/共用结果宿主解析（例如摆线针轮单轮页共享副整体结果、
    /// 曲轴系总览页共享真实曲轴应力曲线）；曲轴自身及其他页面保持原结果宿主。
    /// </summary>
    public sealed class ShellOutputHostResolution
    {
        public ShellOutputHostResolution(CTANBasicContentPageObj targetPageObject, string title, string description)
        {
            TargetPageObject = targetPageObject;
            Title = title;
            Description = description;
        }

        public CTANBasicContentPageObj TargetPageObject { get; }
        public string Title { get; }
        public string Description { get; }
    }

    public static class ShellCalculationRoutes
    {
        public const string WholeScopeName = "整机";
        public const string GearPairScopeName = "渐开线齿轮副";
        public const string CycloidPairScopeName = "摆线针轮副";
        public const string CrankShaftSystemScopeName = "曲轴系";

        public static ShellCalculationRoute Resolve(CTANRVSet? rvSet, CTANBasicContentPageObj? pageObject)
        {
            if (rvSet == null || pageObject == null)
            {
                return new ShellCalculationRoute
                {
                    Kind = ShellCalculationRouteKind.None,
                    ScopeName = string.Empty,
                    ButtonCaption = "计算",
                    ButtonToolTip = "请先选择设计对象。",
                    ScopeDescription = "计算范围：请先选择设计对象。",
                    NoExecutionNotice = "请先选择设计对象。"
                };
            }

            if (ReferenceEquals(pageObject, rvSet))
            {
                return new ShellCalculationRoute
                {
                    Kind = ShellCalculationRouteKind.Whole,
                    ScopeName = WholeScopeName,
                    ButtonCaption = "计算整机",
                    ButtonToolTip = "按整机总览参数执行整机计算。",
                    ScopeDescription = "计算范围：整机输出工况与传动参数（整机总览）。",
                    ExecutionNotice = "已执行整机计算，整机结果已更新（不代表工程校核通过）。",
                    Target = rvSet,
                    MemberPages = new CTANBasicContentPageObj[] { rvSet }
                };
            }

            CTANInvGearPair? gearPair = rvSet.mInvGearPair;
            if (gearPair != null)
            {
                bool isGearPair = ReferenceEquals(pageObject, gearPair);
                bool isSun = gearPair.mGears != null && gearPair.mGears.Length > 0
                    && ReferenceEquals(pageObject, gearPair.mGears[0]);
                bool isPlanet = gearPair.mGears != null && gearPair.mGears.Length > 1
                    && ReferenceEquals(pageObject, gearPair.mGears[1]);
                bool isTorque = gearPair.mTorque != null && ReferenceEquals(pageObject, gearPair.mTorque);
                if (isGearPair || isSun || isPlanet || isTorque)
                {
                    var members = new List<CTANBasicContentPageObj> { gearPair };
                    if (gearPair.mGears != null && gearPair.mGears.Length > 0 && gearPair.mGears[0] != null)
                        members.Add(gearPair.mGears[0]);
                    if (gearPair.mGears != null && gearPair.mGears.Length > 1 && gearPair.mGears[1] != null)
                        members.Add(gearPair.mGears[1]);
                    if (gearPair.mTorque != null)
                        members.Add(gearPair.mTorque);

                    string scopeDescription;
                    string buttonToolTip;
                    if (isGearPair)
                    {
                        scopeDescription = "计算范围：渐开线齿轮副（太阳轮、行星轮；太阳轮载荷作为该齿轮副负载输入）。";
                        buttonToolTip = "按渐开线齿轮副参数执行齿轮副整体计算。";
                    }
                    else if (isTorque)
                    {
                        scopeDescription = "计算范围：太阳轮载荷属于渐开线齿轮副的负载输入，不属于整机输出工况；点击计算执行渐开线齿轮副整体计算。";
                        buttonToolTip = "太阳轮载荷是渐开线齿轮副的负载输入；点击执行渐开线齿轮副整体计算，不执行整机计算。";
                    }
                    else
                    {
                        scopeDescription = "计算范围：当前页属于渐开线齿轮副，本页不单独计算；点击计算执行渐开线齿轮副整体计算。";
                        buttonToolTip = "当前页属于渐开线齿轮副；点击执行渐开线齿轮副整体计算，不单独计算本页。";
                    }

                    return new ShellCalculationRoute
                    {
                        Kind = ShellCalculationRouteKind.GearPair,
                        ScopeName = GearPairScopeName,
                        ButtonCaption = "计算渐开线齿轮副",
                        ButtonToolTip = buttonToolTip,
                        ScopeDescription = scopeDescription,
                        ExecutionNotice = "已执行渐开线齿轮副计算，齿轮副结果已更新（不代表工程校核通过）。",
                        Target = gearPair,
                        MemberPages = members
                    };
                }
            }

            CTANCycloidGearPair? cycloidPair = rvSet.mCycloidGearPair;
            if (cycloidPair != null)
            {
                bool isCycloidPair = ReferenceEquals(pageObject, cycloidPair);
                bool isNeedle = cycloidPair.mGear != null && ReferenceEquals(pageObject, cycloidPair.mGear);
                bool isPinionA = cycloidPair.mCycloidPinionList != null
                    && cycloidPair.mCycloidPinionList.Length > 0
                    && cycloidPair.mCycloidPinionList[0] != null
                    && ReferenceEquals(pageObject, cycloidPair.mCycloidPinionList[0]);
                bool isPinionB = cycloidPair.mCycloidPinionList != null
                    && cycloidPair.mCycloidPinionList.Length > 1
                    && cycloidPair.mCycloidPinionList[1] != null
                    && ReferenceEquals(pageObject, cycloidPair.mCycloidPinionList[1]);
                if (isCycloidPair || isNeedle || isPinionA || isPinionB)
                {
                    var members = new List<CTANBasicContentPageObj> { cycloidPair };
                    if (cycloidPair.mGear != null)
                        members.Add(cycloidPair.mGear);
                    if (cycloidPair.mCycloidPinionList != null && cycloidPair.mCycloidPinionList.Length > 0
                        && cycloidPair.mCycloidPinionList[0] != null)
                    {
                        members.Add(cycloidPair.mCycloidPinionList[0]);
                    }
                    if (cycloidPair.mCycloidPinionList != null && cycloidPair.mCycloidPinionList.Length > 1
                        && cycloidPair.mCycloidPinionList[1] != null)
                    {
                        members.Add(cycloidPair.mCycloidPinionList[1]);
                    }

                    string scopeDescription = isCycloidPair
                        ? "计算范围：摆线针轮副整体（针轮与摆线轮 A/B）。"
                        : "计算范围：当前页属于摆线针轮副，本页不单独计算；点击计算执行摆线针轮副整体计算（针轮与摆线轮 A/B）。";
                    string buttonToolTip = isCycloidPair
                        ? "按摆线针轮副参数执行整体计算（针轮与摆线轮 A/B）。"
                        : "当前页属于摆线针轮副；点击执行摆线针轮副整体计算（针轮与摆线轮 A/B），不单独计算本页。";

                    return new ShellCalculationRoute
                    {
                        Kind = ShellCalculationRouteKind.CycloidPair,
                        ScopeName = CycloidPairScopeName,
                        ButtonCaption = "计算摆线针轮副",
                        ButtonToolTip = buttonToolTip,
                        ScopeDescription = scopeDescription,
                        ExecutionNotice = "已执行摆线针轮副计算，摆线针轮副结果已更新（不代表工程校核通过）。",
                        Target = cycloidPair,
                        MemberPages = members
                    };
                }
            }

            CTANCrankShaftSystem? crankSystem = rvSet.mCrankShaftSystem;
            if (crankSystem != null
                && (ReferenceEquals(pageObject, crankSystem)
                    || ReferenceEquals(pageObject, crankSystem.mCrankShaft)))
            {
                var members = BuildCrankShaftSystemMembers(rvSet, crankSystem);
                return new ShellCalculationRoute
                {
                    Kind = ShellCalculationRouteKind.CrankShaftSystem,
                    ScopeName = CrankShaftSystemScopeName,
                    ButtonCaption = "计算曲轴系",
                    ButtonToolTip = "执行曲轴及轴上部件应力计算；目前仅支持实心直轴截面（可分段），含内孔、锥形或偏心截面的轴段暂不支持。",
                    ScopeDescription = "计算范围：曲轴及轴上部件应力计算；目前仅支持实心直轴截面（可分段），含内孔、锥形或偏心截面的轴段暂不支持。曲轴与曲轴系共用该计算入口与曲轴应力结果。",
                    ExecutionNotice = "已执行曲轴及轴上部件应力计算，曲轴应力结果已更新（目前仅支持实心直轴截面（可分段），不代表工程校核通过）。",
                    Target = crankSystem,
                    MemberPages = members
                };
            }

            if (rvSet.mMainBearing != null && ReferenceEquals(pageObject, rvSet.mMainBearing))
            {
                return new ShellCalculationRoute
                {
                    Kind = ShellCalculationRouteKind.DedicatedEntry,
                    ScopeName = "主轴与支承",
                    ButtonCaption = "主轴承计算（页内）",
                    ButtonToolTip = "主轴页请使用页内“主轴承计算”按钮；顶部计算不执行该专用计算，不执行轴承推荐或数据库链路。",
                    ScopeDescription = "计算范围：主轴页请使用页内“主轴承计算”按钮；顶部计算不执行轴承推荐或数据库链路，也不执行摆线针轮副或整机计算。",
                    NoExecutionNotice = "当前页没有顶部直接计算；请使用页内“主轴承计算”按钮。",
                    MemberPages = new CTANBasicContentPageObj[] { pageObject }
                };
            }

            if (pageObject is CTANBearing)
            {
                return new ShellCalculationRoute
                {
                    Kind = ShellCalculationRouteKind.None,
                    ScopeName = ShellNavigationCatalog.GetDisplayName(rvSet, pageObject),
                    ButtonCaption = "计算",
                    ButtonToolTip = "当前页为轴承对象，没有独立计算入口；不会自动执行所属副、整机或轴承推荐计算。",
                    ScopeDescription = "计算范围：当前页为轴承对象，没有独立计算入口；不会自动执行所属副、整机或轴承推荐计算。",
                    NoExecutionNotice = "当前页为轴承对象，没有独立计算入口；不会自动执行所属副、整机或轴承推荐计算。",
                    MemberPages = new CTANBasicContentPageObj[] { pageObject }
                };
            }

            if (HasCalPageDataOverride(pageObject))
            {
                string displayName = ShellNavigationCatalog.GetDisplayName(rvSet, pageObject);
                if (string.IsNullOrWhiteSpace(displayName))
                    displayName = pageObject.GetDataKey();
                return new ShellCalculationRoute
                {
                    Kind = ShellCalculationRouteKind.DirectObject,
                    ScopeName = displayName,
                    ButtonCaption = "计算" + displayName,
                    ButtonToolTip = "执行当前对象的原有计算。",
                    ScopeDescription = "计算范围：当前对象的原有计算。",
                    ExecutionNotice = "已执行" + displayName + "计算，相关结果已更新（不代表工程校核通过）。",
                    Target = pageObject,
                    MemberPages = new CTANBasicContentPageObj[] { pageObject }
                };
            }

            string fallbackName = ShellNavigationCatalog.GetDisplayName(rvSet, pageObject);
            return new ShellCalculationRoute
            {
                Kind = ShellCalculationRouteKind.None,
                ScopeName = fallbackName,
                ButtonCaption = "计算",
                ButtonToolTip = "当前页没有独立计算入口。",
                ScopeDescription = "计算范围：当前页没有独立计算入口。",
                NoExecutionNotice = "当前页没有独立计算入口。",
                MemberPages = new CTANBasicContentPageObj[] { pageObject }
            };
        }

        /// <summary>
        /// 针轮/摆线轮 A/摆线轮 B 单页返回对应的摆线针轮副整体结果宿主；
        /// 仅曲轴系总览页返回共用真实曲轴应力曲线宿主；
        /// 其他页面（含曲轴自身及各参与输入追踪的部件页）返回 false 保持原宿主。
        /// </summary>
        public static bool TryResolveOutputHost(
            CTANRVSet? rvSet,
            CTANBasicContentPageObj? pageObject,
            out ShellOutputHostResolution? resolution)
        {
            resolution = null;
            if (rvSet == null || pageObject == null)
                return false;
            CTANCycloidGearPair? pair = rvSet.mCycloidGearPair;
            if (pair != null)
            {
                bool isNeedle = pair.mGear != null && ReferenceEquals(pageObject, pair.mGear);
                bool isPinionA = pair.mCycloidPinionList != null
                    && pair.mCycloidPinionList.Length > 0
                    && pair.mCycloidPinionList[0] != null
                    && ReferenceEquals(pageObject, pair.mCycloidPinionList[0]);
                bool isPinionB = pair.mCycloidPinionList != null
                    && pair.mCycloidPinionList.Length > 1
                    && pair.mCycloidPinionList[1] != null
                    && ReferenceEquals(pageObject, pair.mCycloidPinionList[1]);
                if (isNeedle || isPinionA || isPinionB)
                {
                    resolution = new ShellOutputHostResolution(
                        pair,
                        "摆线针轮副整体结果（针轮与A/B）",
                        "当前显示对应摆线针轮副整体结果（针轮与摆线轮 A/B）；针轮、摆线轮 A、摆线轮 B 共用该结果页，本页不单独生成结果表。");
                    return true;
                }
            }

            CTANCrankShaftSystem? crankSystem = rvSet.mCrankShaftSystem;
            CTANCrankShaft? crankShaft = crankSystem?.mCrankShaft;
            if (crankSystem != null
                && crankShaft != null
                && ReferenceEquals(pageObject, crankSystem))
            {
                resolution = new ShellOutputHostResolution(
                    crankShaft,
                    "曲轴应力曲线",
                    "适用：实心直轴（可分段）。内孔、锥形和原始偏心截面暂不支持。");
                return true;
            }
            return false;
        }

        private static IReadOnlyList<CTANBasicContentPageObj> BuildCrankShaftSystemMembers(
            CTANRVSet rvSet,
            CTANCrankShaftSystem system)
        {
            var members = new List<CTANBasicContentPageObj>();
            var seen = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);
            void Add(CTANBasicContentPageObj? page)
            {
                if (page != null && seen.Add(page))
                    members.Add(page);
            }

            Add(system);
            Add(system.mCrankShaft);
            Add(rvSet);
            CTANInvGearPair? gearPair = rvSet.mInvGearPair;
            if (gearPair != null)
            {
                Add(gearPair);
                if (gearPair.mGears != null)
                {
                    foreach (CTANInvGear gear in gearPair.mGears)
                        Add(gear);
                }
                Add(gearPair.mTorque);
            }
            CTANCycloidGearPair? cycloidPair = rvSet.mCycloidGearPair;
            if (cycloidPair != null)
            {
                Add(cycloidPair);
                Add(cycloidPair.mGear);
                if (cycloidPair.mCycloidPinionList != null)
                {
                    foreach (CTANCycloidPinion pinion in cycloidPair.mCycloidPinionList)
                        Add(pinion);
                }
            }
            foreach (CTANBearing bearing in system.ActiveShaftSupports())
                Add(bearing);
            if (system.mCrankShaftSystemCycloidPinionList != null)
            {
                foreach (CTANCycloidPinion pinion in system.mCrankShaftSystemCycloidPinionList)
                    Add(pinion);
            }
            if (system.mCrankShaftSystemSlewingBearingList != null)
            {
                foreach (CTANSlewingBearing bearing in system.mCrankShaftSystemSlewingBearingList)
                    Add(bearing);
            }
            if (system.mCrankShaftSystemGearList != null)
            {
                foreach (CTANInvGear gear in system.mCrankShaftSystemGearList)
                    Add(gear);
            }
            return members;
        }

        private static bool HasCalPageDataOverride(CTANBasicContentPageObj pageObject)
        {
            MethodInfo? method = pageObject.GetType().GetMethod(
                nameof(CTANBasicContentPageObj.CalPageData),
                BindingFlags.Instance | BindingFlags.Public,
                binder: null,
                types: Type.EmptyTypes,
                modifiers: null);
            return method != null && method.DeclaringType != typeof(CTANBasicContentPageObj);
        }
    }
}
