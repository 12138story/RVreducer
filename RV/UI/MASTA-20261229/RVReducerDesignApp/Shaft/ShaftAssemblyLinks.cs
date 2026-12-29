using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 装配对话框校验通过后交给调用方的不可变请求数据。
    /// 对话框本身只读源对象，不修改字典、列表、树或图形。
    /// </summary>
    public sealed class ShaftAssemblyRequest
    {
        public CTANBasicContentPageObj Page { get; set; } = null!;
        public int PageId { get; set; } = -1;
        public double AssembleDistance { get; set; }
        public int AssembleFaceType { get; set; }
        public double YDirectionOffset { get; set; }
        public int Orientation { get; set; }
        public bool HasYDirectionOffset { get; set; }
        public bool HasOrientation { get; set; }
        public int BearingTypeId { get; set; }
        public string BearingTypeName { get; set; } = string.Empty;
        public double BearingInnerDiameter { get; set; }
        public double GeometryDiameter { get; set; }
        public double GeometryWidth { get; set; }
        public double TaperedB { get; set; }
        public double TaperedC { get; set; }
        public double ContactAngle { get; set; }
        public double CycloidRootDiameter { get; set; }
    }

    /// <summary>
    /// 轴部件装配/解除装配的唯一关系整理入口：
    /// 保持 CanvasGraphic、mBelongedShaftPage、sys.mComponentList、各类型列表、
    /// mBearingCount、MainWindow.sPageIDDict 与树节点一致。
    /// </summary>
    public static partial class ShaftAssemblyLinks
    {
        public const double MaxCoordinateMagnitude = 1_000_000d;

        public static bool IsFiniteCoordinate(double value)
        {
            return !double.IsNaN(value)
                && !double.IsInfinity(value)
                && Math.Abs(value) <= MaxCoordinateMagnitude;
        }

        public static bool IsPositiveFinite(double value)
        {
            return IsFiniteCoordinate(value) && value > 0d;
        }

        public static bool TryGetDictValue(CTANDict? dict, string key, out double value)
        {
            value = 0d;
            if (dict == null || string.IsNullOrEmpty(key))
                return false;
            if (!dict.TryGetValue(key, out CTANDouble? item) || item == null)
                return false;
            value = item.Value;
            return IsFiniteCoordinate(value);
        }

        public static void SetDictValue(CTANDict? dict, string key, double value)
        {
            if (dict == null || string.IsNullOrEmpty(key) || !IsFiniteCoordinate(value))
                return;
            if (dict.TryGetValue(key, out CTANDouble? item) && item != null)
            {
                item.Value = value;
                return;
            }
            dict[key] = new CTANDouble { Value = value };
        }

        public static bool TryParseFiniteNumber(string? text, out double value)
        {
            value = 0d;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string trimmed = text!.Trim();
            if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
            {
                return false;
            }
            return IsFiniteCoordinate(value);
        }

        public static bool TryReadBearingType(CTANBearing? bearing, out int typeId, out string typeName, out string error)
        {
            typeId = 0;
            typeName = string.Empty;
            error = string.Empty;
            if (bearing == null)
            {
                error = "所选轴承不存在。";
                return false;
            }
            if (!TryGetDictValue(bearing.mDataStorageDict, "轴承类型", out double rawType)
                || rawType < 0d
                || Math.Abs(rawType - Math.Round(rawType)) > 0.0001d)
            {
                error = "所选轴承缺少有效的轴承类型。";
                return false;
            }

            int id = (int)Math.Round(rawType);
            if (id == CTANBearing.DeepGrooveBallBearing)
            {
                typeName = "深沟球轴承";
            }
            else if (id == CTANBearing.NeedleBearing)
            {
                typeName = "滚针轴承";
            }
            else if (id == CTANBearing.TaperedRollerBearing)
            {
                typeName = "圆锥滚子轴承";
            }
            else if (id == CTANBearing.AngularContactBallBearing)
            {
                typeName = "角接触球轴承";
            }
            else
            {
                error = "暂不支持该轴承类型装配到轴上。";
                return false;
            }
            typeId = id;
            return true;
        }

        public static bool TryValidateBearingGeometry(
            CTANBearing? bearing,
            out int typeId,
            out string typeName,
            out double inner,
            out double outer,
            out double width,
            out double taperedB,
            out double taperedC,
            out double contactAngle,
            out string error)
        {
            typeId = 0;
            typeName = string.Empty;
            inner = 0d;
            outer = 0d;
            width = 0d;
            taperedB = 0d;
            taperedC = 0d;
            contactAngle = 0d;
            error = string.Empty;

            if (!TryReadBearingType(bearing, out typeId, out typeName, out error))
                return false;

            string innerKey;
            string outerKey;
            string widthKey;
            if (typeId == CTANBearing.DeepGrooveBallBearing)
            {
                innerKey = "轴承内径d";
                outerKey = "轴承外径D";
                widthKey = "轴承宽度B";
            }
            else if (typeId == CTANBearing.NeedleBearing)
            {
                innerKey = "轴承内径Fw";
                outerKey = "轴承外径Ew";
                widthKey = "轴承宽度Bc";
            }
            else if (typeId == CTANBearing.TaperedRollerBearing)
            {
                innerKey = "轴承内径d";
                outerKey = "轴承外径D";
                widthKey = "轴承宽度T";
            }
            else if (typeId == CTANBearing.AngularContactBallBearing)
            {
                innerKey = "轴承内径d";
                outerKey = "轴承外径D";
                widthKey = "轴承宽度B";
            }
            else
            {
                error = "暂不支持该轴承类型装配到轴上。";
                return false;
            }

            if (!TryGetDictValue(bearing!.mDataStorageDict, innerKey, out inner))
            {
                error = $"所选轴承缺少有效参数“{innerKey}”。";
                return false;
            }
            if (!TryGetDictValue(bearing.mDataStorageDict, outerKey, out outer))
            {
                error = $"所选轴承缺少有效参数“{outerKey}”。";
                return false;
            }
            if (!TryGetDictValue(bearing.mDataStorageDict, widthKey, out width))
            {
                error = $"所选轴承缺少有效参数“{widthKey}”。";
                return false;
            }
            if (!IsPositiveFinite(inner) || !IsPositiveFinite(outer) || !IsPositiveFinite(width)
                || outer <= inner + 1e-9d)
            {
                error = "所选轴承几何参数无效：需满足内径>0、外径>内径、宽度>0。";
                return false;
            }

            if (typeId == CTANBearing.TaperedRollerBearing)
            {
                if (!TryGetDictValue(bearing.mDataStorageDict, "轴承宽度B", out taperedB)
                    || !TryGetDictValue(bearing.mDataStorageDict, "轴承宽度C", out taperedC)
                    || !IsPositiveFinite(taperedB)
                    || !IsPositiveFinite(taperedC))
                {
                    error = "所选圆锥滚子轴承缺少有效的宽度B/C。";
                    return false;
                }
            }
            else if (typeId == CTANBearing.AngularContactBallBearing)
            {
                if (!TryGetDictValue(bearing.mDataStorageDict, "接触角", out contactAngle)
                    || !IsFiniteCoordinate(contactAngle)
                    || contactAngle < 0d)
                {
                    error = "所选角接触球轴承缺少有效的接触角。";
                    return false;
                }
            }

            return true;
        }

        public static bool TryValidateSlewingBearingGeometry(
            CTANSlewingBearing? bearing,
            out double inner,
            out double outer,
            out double width,
            out string error)
        {
            inner = 0d;
            outer = 0d;
            width = 0d;
            error = string.Empty;
            if (bearing == null)
            {
                error = "未找到摆线轮对应的滚针轴承对象。";
                return false;
            }
            if (!TryGetDictValue(bearing.mDataStorageDict, "轴承内径Fw", out inner)
                || !TryGetDictValue(bearing.mDataStorageDict, "轴承外径Ew", out outer)
                || !TryGetDictValue(bearing.mDataStorageDict, "轴承宽度Bc", out width)
                || !IsPositiveFinite(inner)
                || !IsPositiveFinite(outer)
                || !IsPositiveFinite(width)
                || outer <= inner + 1e-9d)
            {
                error = "摆线轮滚针轴承几何参数无效：需满足内径>0、外径>内径、宽度>0。";
                return false;
            }
            return true;
        }

        public static bool TryValidateGearGeometry(
            CTANInvGear? gear,
            out double diameter,
            out double width,
            out string error)
        {
            diameter = 0d;
            width = 0d;
            error = string.Empty;
            if (gear == null)
            {
                error = "所选齿轮不存在。";
                return false;
            }
            if (!TryGetDictValue(gear.mDataStorageDict, "齿顶圆直径[da]", out diameter)
                || !IsPositiveFinite(diameter))
            {
                error = "所选齿轮缺少有效的外径（齿顶圆直径）。";
                return false;
            }
            if (!TryGetDictValue(gear.mDataStorageDict, "设计齿宽", out width)
                || !IsPositiveFinite(width))
            {
                error = "所选齿轮缺少有效的设计齿宽。";
                return false;
            }
            return true;
        }

        public static bool TryValidateCycloidGeometry(
            CTANCycloidPinion? pinion,
            out double tipDiameter,
            out double rootDiameter,
            out double width,
            out string error)
        {
            tipDiameter = 0d;
            rootDiameter = 0d;
            width = 0d;
            error = string.Empty;
            if (pinion == null)
            {
                error = "所选摆线轮不存在。";
                return false;
            }
            if (!TryGetDictValue(pinion.mDataStorageDict, "设计齿宽", out width)
                || !IsPositiveFinite(width))
            {
                error = "所选摆线轮缺少有效的设计齿宽。";
                return false;
            }

            bool hasTip = TryGetDictValue(pinion.mDataStorageDict, "摆线轮顶圆直径", out tipDiameter)
                && IsPositiveFinite(tipDiameter);
            bool hasRoot = TryGetDictValue(pinion.mDataStorageDict, "摆线轮齿根圆直径", out rootDiameter)
                && IsPositiveFinite(rootDiameter);

            CTANCycloidGearPair? parentPage = pinion.mParentPage;
            if ((!hasTip || !hasRoot) && parentPage?.mGear != null)
            {
                CTANDict? gearDict = parentPage.mGear.mDataStorageDict;
                if (gearDict != null
                    && TryGetDictValue(gearDict, "针轮分度圆半径", out double pinRadius)
                    && TryGetDictValue(gearDict, "滚针半径", out double rollerRadius)
                    && TryGetDictValue(pinion.mDataStorageDict, "偏心距", out double eccentricity))
                {
                    double computedTip = 2d * (pinRadius + eccentricity - rollerRadius);
                    double computedRoot = 2d * (pinRadius - eccentricity - rollerRadius);
                    if (IsPositiveFinite(computedTip) && IsPositiveFinite(computedRoot))
                    {
                        tipDiameter = computedTip;
                        rootDiameter = computedRoot;
                        hasTip = true;
                        hasRoot = true;
                    }
                }
            }

            if (!hasTip)
            {
                error = "所选摆线轮缺少有效的顶圆直径。";
                return false;
            }
            if (!hasRoot)
            {
                error = "所选摆线轮缺少有效的齿根圆直径。";
                return false;
            }
            if (rootDiameter > tipDiameter + 1e-9d)
            {
                error = "所选摆线轮齿根圆直径不能大于齿顶圆直径。";
                return false;
            }
            return true;
        }

        public static bool TryComputeCycloidNeedlePlacement(
            double cycloidDistance,
            int cycloidFace,
            double cycloidWidth,
            double bearingWidth,
            out int bearingFace,
            out double bearingDistance,
            out string error)
        {
            bearingFace = 0;
            bearingDistance = 0d;
            error = string.Empty;
            if (!IsFiniteCoordinate(cycloidDistance))
            {
                error = "摆线轮定位距离无效。";
                return false;
            }
            if (!IsPositiveFinite(cycloidWidth) || !IsPositiveFinite(bearingWidth))
            {
                error = "摆线轮或滚针轴承的宽度无效。";
                return false;
            }

            switch (cycloidFace)
            {
                case 1:
                    bearingFace = 1;
                    bearingDistance = cycloidDistance + cycloidWidth / 2d - bearingWidth / 2d;
                    break;
                case 0:
                    bearingFace = 0;
                    bearingDistance = cycloidDistance;
                    break;
                case -1:
                    bearingFace = -1;
                    bearingDistance = cycloidDistance - cycloidWidth / 2d + bearingWidth / 2d;
                    break;
                default:
                    error = "摆线轮定位面无效。";
                    return false;
            }

            if (!IsFiniteCoordinate(bearingDistance))
            {
                error = "推导出的滚针轴承定位距离超出有效范围。";
                return false;
            }
            return true;
        }

        public static object? GetCanvasGraphic(CTANBasicContentPageObj? page)
        {
            switch (page)
            {
                case CTANBearing bearing:
                    return bearing.CanvasGraphic;
                case CTANInvGear gear:
                    return gear.CanvasGraphic;
                case CTANCycloidPinion pinion:
                    return pinion.CanvasGraphic;
                default:
                    return null;
            }
        }

        public static void ClearCanvasGraphic(CTANBasicContentPageObj? page)
        {
            switch (page)
            {
                case CTANBearing bearing:
                    bearing.CanvasGraphic = null!;
                    break;
                case CTANInvGear gear:
                    gear.CanvasGraphic = null!;
                    break;
                case CTANCycloidPinion pinion:
                    pinion.CanvasGraphic = null!;
                    break;
            }
        }

        public static List<CTANBasicContentPageObj> GetComponentPages(CTANRVSet? root, CTANCrankShaftSystem? system)
        {
            List<CTANBasicContentPageObj> pages = new List<CTANBasicContentPageObj>();
            HashSet<CTANBasicContentPageObj> seen = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);

            void Add(CTANBasicContentPageObj? page)
            {
                if (page != null && seen.Add(page))
                    pages.Add(page);
            }

            if (root?.mInvGearPair?.mGears != null)
            {
                foreach (CTANInvGear gear in root.mInvGearPair.mGears)
                    Add(gear);
            }
            if (root?.mCycloidGearPair?.mCycloidPinionList != null)
            {
                foreach (CTANCycloidPinion pinion in root.mCycloidGearPair.mCycloidPinionList)
                    Add(pinion);
            }
            if (root?.mCycloidGearPair?.mSlewingBearingList != null)
            {
                foreach (CTANSlewingBearing bearing in root.mCycloidGearPair.mSlewingBearingList)
                    Add(bearing);
            }
            if (system != null)
            {
                if (system.mBearingList != null)
                {
                    foreach (CTANBearing bearing in system.mBearingList)
                        Add(bearing);
                }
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
            }
            if (MainWindow.sPageIDDict != null)
            {
                foreach (CTANBasicContentPageObj page in MainWindow.sPageIDDict.Values)
                {
                    if (page is CTANBearing || page is CTANInvGear || page is CTANCycloidPinion)
                        Add(page);
                }
            }
            return pages;
        }

        public static bool IsFixedMainModelPage(CTANBasicContentPageObj? page, CTANRVSet? root)
        {
            if (page == null || root == null)
                return false;
            if (root.mInvGearPair?.mGears != null)
            {
                foreach (CTANInvGear gear in root.mInvGearPair.mGears)
                {
                    if (ReferenceEquals(gear, page))
                        return true;
                }
            }
            if (root.mCycloidGearPair?.mCycloidPinionList != null)
            {
                foreach (CTANCycloidPinion pinion in root.mCycloidGearPair.mCycloidPinionList)
                {
                    if (ReferenceEquals(pinion, page))
                        return true;
                }
            }
            if (root.mCycloidGearPair?.mSlewingBearingList != null)
            {
                foreach (CTANSlewingBearing bearing in root.mCycloidGearPair.mSlewingBearingList)
                {
                    if (ReferenceEquals(bearing, page))
                        return true;
                }
            }
            return false;
        }

        private static bool SharesAssemblyIdentity(CTANBasicContentPageObj? first, CTANBasicContentPageObj? second)
        {
            if (first == null || second == null)
                return false;
            if (first.mDataStorageDict != null && ReferenceEquals(first.mDataStorageDict, second.mDataStorageDict))
                return true;
            if (first.mInputPageGrid != null && ReferenceEquals(first.mInputPageGrid, second.mInputPageGrid))
                return true;
            return false;
        }

        public static bool IsPageAssembledOnShaft(
            CTANBasicContentPageObj? page,
            CTANCrankShaftSystem? system,
            Shaft? shaft,
            CTANRVSet? root)
        {
            _ = shaft;
            if (page == null)
                return false;
            if (GetCanvasGraphic(page) != null)
                return true;

            foreach (CTANBasicContentPageObj candidate in GetComponentPages(root, system))
            {
                if (ReferenceEquals(candidate, page))
                    continue;
                if (!SharesAssemblyIdentity(candidate, page))
                    continue;
                if (GetCanvasGraphic(candidate) != null)
                    return true;
            }
            return false;
        }

        public static int FindFixedGearIndex(CTANRVSet? root, CTANBasicContentPageObj? page)
        {
            if (root?.mInvGearPair?.mGears == null || page == null)
                return -1;
            for (int i = 0; i < root.mInvGearPair.mGears.Length; i++)
            {
                if (ReferenceEquals(root.mInvGearPair.mGears[i], page))
                    return i;
            }
            return -1;
        }

        public static int FindFixedCycloidIndex(CTANRVSet? root, CTANBasicContentPageObj? page)
        {
            if (root?.mCycloidGearPair?.mCycloidPinionList == null || page == null)
                return -1;
            for (int i = 0; i < root.mCycloidGearPair.mCycloidPinionList.Length; i++)
            {
                if (ReferenceEquals(root.mCycloidGearPair.mCycloidPinionList[i], page))
                    return i;
            }
            return -1;
        }

        private static bool IsDynamicComponentPage(CTANBasicContentPageObj? page, CTANRVSet? root)
        {
            if (page == null)
                return false;
            if (IsFixedMainModelPage(page, root))
                return false;
            return page is CTANBearing || page is CTANInvGear || page is CTANCycloidPinion;
        }

        private static List<CTANBasicContentPageObj> FindDynamicPagesSharingSource(
            CTANBasicContentPageObj? source,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            List<CTANBasicContentPageObj> result = new List<CTANBasicContentPageObj>();
            if (source == null)
                return result;
            foreach (CTANBasicContentPageObj candidate in GetComponentPages(root, system))
            {
                if (ReferenceEquals(candidate, source))
                    continue;
                if (!IsDynamicComponentPage(candidate, root))
                    continue;
                if (!SharesAssemblyIdentity(candidate, source))
                    continue;
                if (!result.Contains(candidate))
                    result.Add(candidate);
            }
            return result;
        }

        public static List<CTANBasicContentPageObj> GetShaftAliasesForFixedPage(
            CTANBasicContentPageObj? fixedPage,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            List<CTANBasicContentPageObj> result = FindDynamicPagesSharingSource(fixedPage, root, system);
            if (fixedPage is CTANCycloidPinion fixedCycloid)
            {
                int index = FindFixedCycloidIndex(root, fixedCycloid);
                CTANSlewingBearing[]? fixedSlewingList = root?.mCycloidGearPair?.mSlewingBearingList;
                if (index >= 0 && fixedSlewingList != null && index < fixedSlewingList.Length)
                {
                    CTANSlewingBearing? fixedSlewing = fixedSlewingList[index];
                    if (fixedSlewing != null)
                    {
                        foreach (CTANBasicContentPageObj candidate in FindDynamicPagesSharingSource(fixedSlewing, root, system))
                        {
                            if (!result.Contains(candidate))
                                result.Add(candidate);
                        }
                    }
                }
            }
            return result;
        }

        public static bool RemoveShaftAliasesForFixedSource(
            CTANBasicContentPageObj? fixedPage,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            if (fixedPage == null)
                return false;
            bool removed = false;
            foreach (CTANBasicContentPageObj alias in GetShaftAliasesForFixedPage(fixedPage, root, system).ToList())
            {
                if (alias == null || ReferenceEquals(alias, fixedPage))
                    continue;
                if (IsFixedMainModelPage(alias, root))
                {
                    DetachPageAssembly(alias, root, system);
                    removed = true;
                }
                else
                {
                    bool dynamicRemoved = RemoveDynamicPage(alias, root, system);
                    if (dynamicRemoved)
                    {
                        removed = true;
                    }
                    else
                    {
                        DetachPageAssembly(alias, root, system);
                    }
                }
            }
            return removed;
        }

        public static CTANInvGear? EnsureGearShaftAlias(
            CTANInvGear? fixedGear,
            int fixedIndex,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            if (fixedGear == null || system == null)
                return null;

            CTANInvGear? alias = null;
            if (system.mCrankShaftSystemGearList != null)
            {
                foreach (CTANInvGear candidate in system.mCrankShaftSystemGearList)
                {
                    if (candidate == null || ReferenceEquals(candidate, fixedGear))
                        continue;
                    if (!IsFixedMainModelPage(candidate, root) && SharesAssemblyIdentity(candidate, fixedGear))
                    {
                        alias = candidate;
                        break;
                    }
                }
            }

            string defaultHeader = fixedIndex == 0 ? "曲轴太阳轮" : "曲轴行星轮";
            if (alias == null)
            {
                alias = new CTANInvGear();
                alias.mTreeViewItem.Header = defaultHeader;
                alias.mTreeViewItem.Name = defaultHeader;
                if (system.mCrankShaftSystemGearList != null)
                    system.mCrankShaftSystemGearList.Add(alias);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(alias.mTreeViewItem.Header?.ToString()))
                    alias.mTreeViewItem.Header = defaultHeader;
                if (string.IsNullOrWhiteSpace(alias.mTreeViewItem.Name))
                    alias.mTreeViewItem.Name = alias.mTreeViewItem.Header?.ToString() ?? defaultHeader;
                if (system.mCrankShaftSystemGearList != null && !system.mCrankShaftSystemGearList.Contains(alias))
                    system.mCrankShaftSystemGearList.Add(alias);
            }

            alias.mDataStorageDict = fixedGear.mDataStorageDict;
            alias.mInputPageGrid = fixedGear.mInputPageGrid;
            alias.mTreeViewItem.DataContext = alias;
            if (system.mTreeViewItem != null && !TreeContains(system.mTreeViewItem, alias.mTreeViewItem))
            {
                if (root?.mTreeViewItem != null)
                    RemoveTreeItemRecursive(root.mTreeViewItem, alias.mTreeViewItem);
                system.mTreeViewItem.Items.Add(alias.mTreeViewItem);
            }
            EnsureRegistered(alias, system);
            return alias;
        }

        public static void EnsureCycloidShaftAliases(
            CTANCycloidPinion? fixedCycloid,
            CTANSlewingBearing? fixedSlewing,
            int fixedIndex,
            CTANRVSet? root,
            CTANCrankShaftSystem? system,
            out CTANCycloidPinion? cycloidAlias,
            out CTANSlewingBearing? slewingAlias)
        {
            cycloidAlias = null;
            slewingAlias = null;
            if (fixedCycloid == null || fixedSlewing == null || system == null)
                return;

            string cycloidHeader = fixedIndex == 0 ? "左侧摆线轮" : "右侧摆线轮";
            string slewingHeader = cycloidHeader + "滚针轴承";

            CTANCycloidPinion? wheelAlias = null;
            if (system.mCrankShaftSystemCycloidPinionList != null)
            {
                foreach (CTANCycloidPinion candidate in system.mCrankShaftSystemCycloidPinionList)
                {
                    if (candidate == null || ReferenceEquals(candidate, fixedCycloid))
                        continue;
                    if (!IsFixedMainModelPage(candidate, root) && SharesAssemblyIdentity(candidate, fixedCycloid))
                    {
                        wheelAlias = candidate;
                        break;
                    }
                }
            }
            if (wheelAlias == null)
            {
                wheelAlias = new CTANCycloidPinion();
                wheelAlias.mTreeViewItem.Header = cycloidHeader;
                wheelAlias.mTreeViewItem.Name = cycloidHeader;
                if (system.mCrankShaftSystemCycloidPinionList != null)
                    system.mCrankShaftSystemCycloidPinionList.Add(wheelAlias);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(wheelAlias.mTreeViewItem.Header?.ToString()))
                    wheelAlias.mTreeViewItem.Header = cycloidHeader;
                if (string.IsNullOrWhiteSpace(wheelAlias.mTreeViewItem.Name))
                    wheelAlias.mTreeViewItem.Name = wheelAlias.mTreeViewItem.Header?.ToString() ?? cycloidHeader;
                if (system.mCrankShaftSystemCycloidPinionList != null && !system.mCrankShaftSystemCycloidPinionList.Contains(wheelAlias))
                    system.mCrankShaftSystemCycloidPinionList.Add(wheelAlias);
            }
            wheelAlias.mDataStorageDict = fixedCycloid.mDataStorageDict;
            wheelAlias.mInputPageGrid = fixedCycloid.mInputPageGrid;
            wheelAlias.mParentPage = root?.mCycloidGearPair ?? fixedCycloid.mParentPage;
            wheelAlias.mTreeViewItem.DataContext = wheelAlias;
            if (system.mTreeViewItem != null && !TreeContains(system.mTreeViewItem, wheelAlias.mTreeViewItem))
            {
                if (root?.mTreeViewItem != null)
                    RemoveTreeItemRecursive(root.mTreeViewItem, wheelAlias.mTreeViewItem);
                system.mTreeViewItem.Items.Add(wheelAlias.mTreeViewItem);
            }
            EnsureRegistered(wheelAlias, system);

            CTANSlewingBearing? needleAlias = null;
            if (system.mCrankShaftSystemSlewingBearingList != null)
            {
                foreach (CTANSlewingBearing candidate in system.mCrankShaftSystemSlewingBearingList)
                {
                    if (candidate == null || ReferenceEquals(candidate, fixedSlewing))
                        continue;
                    if (!IsFixedMainModelPage(candidate, root) && SharesAssemblyIdentity(candidate, fixedSlewing))
                    {
                        needleAlias = candidate;
                        break;
                    }
                }
            }
            if (needleAlias == null)
            {
                needleAlias = new CTANSlewingBearing();
                needleAlias.mTreeViewItem.Header = slewingHeader;
                needleAlias.mTreeViewItem.Name = slewingHeader;
                if (system.mCrankShaftSystemSlewingBearingList != null)
                    system.mCrankShaftSystemSlewingBearingList.Add(needleAlias);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(needleAlias.mTreeViewItem.Header?.ToString()))
                    needleAlias.mTreeViewItem.Header = slewingHeader;
                if (string.IsNullOrWhiteSpace(needleAlias.mTreeViewItem.Name))
                    needleAlias.mTreeViewItem.Name = needleAlias.mTreeViewItem.Header?.ToString() ?? slewingHeader;
                if (system.mCrankShaftSystemSlewingBearingList != null && !system.mCrankShaftSystemSlewingBearingList.Contains(needleAlias))
                    system.mCrankShaftSystemSlewingBearingList.Add(needleAlias);
            }
            needleAlias.mDataStorageDict = fixedSlewing.mDataStorageDict;
            needleAlias.mInputPageGrid = fixedSlewing.mInputPageGrid;
            if (root != null)
                needleAlias.mBelongedSet = root;
            needleAlias.mTreeViewItem.DataContext = needleAlias;

            bool alreadyChild = false;
            foreach (object child in wheelAlias.mTreeViewItem.Items)
            {
                if (ReferenceEquals(child, needleAlias.mTreeViewItem))
                {
                    alreadyChild = true;
                    break;
                }
            }
            if (!alreadyChild)
            {
                if (root?.mTreeViewItem != null)
                    RemoveTreeItemRecursive(root.mTreeViewItem, needleAlias.mTreeViewItem);
                wheelAlias.mTreeViewItem.Items.Add(needleAlias.mTreeViewItem);
            }
            EnsureRegistered(needleAlias, system);

            cycloidAlias = wheelAlias;
            slewingAlias = needleAlias;
        }

        public static string? ValidateBearingSelection(
            CTANBasicContentPageObj? page,
            CTANRVSet? root,
            CTANCrankShaftSystem? system,
            Shaft? shaft)
        {
            if (page == null)
                return "未选择零部件。";
            if (system == null)
                return "当前没有可用的曲轴系。";
            if (page is not CTANBearing bearing)
                return "所选零部件不是轴承。";
            if (IsFixedMainModelPage(bearing, root))
                return "不能装配固定主模型中的轴承对象。";
            if (system.mBearingList == null || !system.mBearingList.Contains(bearing))
                return "所选轴承不在当前曲轴系的轴承列表中。";
            if (IsPageAssembledOnShaft(bearing, system, shaft, root))
                return "已装配，可在参数页修改定位；如需重新装配，请先卸下并保留参数。";
            if (!TryValidateBearingGeometry(
                bearing,
                out _,
                out _,
                out _,
                out _,
                out _,
                out _,
                out _,
                out _,
                out string geometryError))
            {
                return geometryError;
            }
            return null;
        }

        public static string? ValidateGearOrCycloidSelection(
            CTANBasicContentPageObj? page,
            CTANRVSet? root,
            CTANCrankShaftSystem? system,
            Shaft? shaft)
        {
            if (page == null)
                return "未选择零部件。";
            if (root == null || system == null)
                return "当前没有可用的曲轴系。";

            if (page is CTANInvGear gear)
            {
                if (FindFixedGearIndex(root, gear) < 0)
                    return "所选齿轮不是渐开线齿轮副中的固定主模型对象。";
                if (!TryValidateGearGeometry(gear, out _, out _, out string geometryError))
                    return geometryError;
                if (IsPageAssembledOnShaft(gear, system, shaft, root))
                    return "所选齿轮已装配到当前轴上；请先删除后再添加。";
                return null;
            }

            if (page is CTANCycloidPinion cycloid)
            {
                int index = FindFixedCycloidIndex(root, cycloid);
                if (index < 0)
                    return "所选摆线轮不是摆线针轮副中的固定主模型对象。";
                if (!TryValidateCycloidGeometry(cycloid, out _, out _, out _, out string geometryError))
                    return geometryError;
                CTANSlewingBearing[]? slewingList = root.mCycloidGearPair?.mSlewingBearingList;
                if (slewingList == null || index >= slewingList.Length || slewingList[index] == null)
                    return "未找到摆线轮对应的滚针轴承对象。";
                CTANSlewingBearing slewing = slewingList[index];
                if (!TryValidateSlewingBearingGeometry(slewing, out _, out _, out _, out string bearingError))
                    return bearingError;
                if (IsPageAssembledOnShaft(cycloid, system, shaft, root))
                    return "所选摆线轮已装配到当前轴上；请先删除后再添加。";
                if (IsPageAssembledOnShaft(slewing, system, shaft, root))
                    return "所选摆线轮对应的滚针轴承已装配到当前轴上；请先删除后再添加。";
                return null;
            }

            return "所选零部件类型不受支持。";
        }

        public static void AddExportEntry(Dictionary<string, int> dict, CTANBasicContentPageObj? page, string fallbackName)
        {
            if (dict == null || page == null)
                return;
            string baseName = page.mTreeViewItem?.Header?.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = page.GetDataKey();
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = fallbackName;
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = "对象";

            string name = baseName;
            int suffix = 2;
            while (dict.ContainsKey(name))
            {
                name = baseName + " (" + suffix.ToString(CultureInfo.InvariantCulture) + ")";
                suffix++;
            }
            dict[name] = page.mID;
        }

        public static void ApplyBearingRequestToPage(CTANBearing? page, ShaftAssemblyRequest? request)
        {
            if (page == null || request == null)
                return;
            SetDictValue(page.mDataStorageDict, "轴承定位面", request.AssembleFaceType);
            SetDictValue(page.mDataStorageDict, "轴承定位面距基准面距离", request.AssembleDistance);
            if (request.HasOrientation)
                SetDictValue(page.mDataStorageDict, "轴承朝向", request.Orientation);
            if (request.HasYDirectionOffset)
                SetDictValue(page.mDataStorageDict, "Y方向偏移", request.YDirectionOffset);
        }

        public static void ApplyGearRequestToPage(CTANInvGear? page, ShaftAssemblyRequest? request)
        {
            if (page == null || request == null)
                return;
            SetDictValue(page.mDataStorageDict, "定位面", request.AssembleFaceType);
            SetDictValue(page.mDataStorageDict, "定位面距基准面距离", request.AssembleDistance);
            SetDictValue(page.mDataStorageDict, "Y方向偏移", request.YDirectionOffset);
        }

        public static void ApplyCycloidRequestToPage(
            CTANCycloidPinion? cycloid,
            CTANSlewingBearing? slewing,
            ShaftAssemblyRequest? request,
            int bearingFace,
            double bearingDistance)
        {
            if (cycloid == null || request == null)
                return;
            SetDictValue(cycloid.mDataStorageDict, "定位面", request.AssembleFaceType);
            SetDictValue(cycloid.mDataStorageDict, "定位面距基准面距离", request.AssembleDistance);
            SetDictValue(cycloid.mDataStorageDict, "Y方向偏移", request.YDirectionOffset);
            SetDictValue(cycloid.mDataStorageDict, "摆线轮顶圆直径", request.GeometryDiameter);
            SetDictValue(cycloid.mDataStorageDict, "摆线轮齿根圆直径", request.CycloidRootDiameter);
            if (slewing != null)
            {
                SetDictValue(slewing.mDataStorageDict, "轴承类型", CTANBearing.NeedleBearing);
                SetDictValue(slewing.mDataStorageDict, "轴承定位面", bearingFace);
                SetDictValue(slewing.mDataStorageDict, "轴承定位面距基准面距离", bearingDistance);
                SetDictValue(slewing.mDataStorageDict, "Y方向偏移", request.YDirectionOffset);
            }
        }

        public static void RenumberShaftComponents(Shaft? shaft)
        {
            if (shaft == null)
                return;
            if (shaft.Bearings != null)
            {
                for (int i = 0; i < shaft.Bearings.Count; i++)
                {
                    if (shaft.Bearings[i] != null)
                        shaft.Bearings[i].BaseIndex = i;
                }
            }
            if (shaft.Gears != null)
            {
                for (int i = 0; i < shaft.Gears.Count; i++)
                {
                    if (shaft.Gears[i] != null)
                        shaft.Gears[i].BaseIndex = i;
                }
            }
            if (shaft.CycloidWheels != null)
            {
                for (int i = 0; i < shaft.CycloidWheels.Count; i++)
                {
                    if (shaft.CycloidWheels[i] != null)
                        shaft.CycloidWheels[i].BaseIndex = i;
                }
            }
        }

        public static void EnsureRegistered(CTANBasicContentPageObj? page, CTANCrankShaftSystem? system)
        {
            if (page == null)
                return;
            Dictionary<int, CTANBasicContentPageObj>? registry = MainWindow.sPageIDDict;
            if (registry == null)
                return;
            bool collision = false;
            if (page.mID >= 0 && registry.TryGetValue(page.mID, out CTANBasicContentPageObj existing) && !ReferenceEquals(existing, page))
                collision = true;
            if (page.mID < 0 || collision)
            {
                int newId = 0;
                while (newId < 10_000_000 && registry.ContainsKey(newId))
                    newId++;
                if (system?.mComponentList != null)
                {
                    foreach (KeyValuePair<int, CTANBasicContentPageObj> entry in system.mComponentList.Where(pair => ReferenceEquals(pair.Value, page)).ToList())
                        system.mComponentList.Remove(entry.Key);
                }
                page.mID = newId;
            }
            registry[page.mID] = page;
        }

        public static void AssignPageToShaft(CTANBasicContentPageObj? page, CTANCrankShaftSystem? system)
        {
            if (page == null || system == null)
                return;
            if (page.mBelongedShaftPage is CTANCrankShaftSystem oldSystem && !ReferenceEquals(oldSystem, system))
            {
                if (oldSystem.mComponentList != null)
                {
                    foreach (KeyValuePair<int, CTANBasicContentPageObj> entry in oldSystem.mComponentList.Where(pair => ReferenceEquals(pair.Value, page)).ToList())
                        oldSystem.mComponentList.Remove(entry.Key);
                }
            }
            page.mBelongedShaftPage = system;
            if (system.mComponentList != null)
            {
                foreach (KeyValuePair<int, CTANBasicContentPageObj> entry in system.mComponentList.Where(pair => ReferenceEquals(pair.Value, page) && pair.Key != page.mID).ToList())
                    system.mComponentList.Remove(entry.Key);
                system.mComponentList[page.mID] = page;
            }
        }

        public static void DetachPageAssembly(CTANBasicContentPageObj? page, CTANRVSet? root, CTANCrankShaftSystem? system)
        {
            _ = root;
            if (page == null)
                return;
            ClearCanvasGraphic(page);
            if (page.mBelongedShaftPage is CTANCrankShaftSystem belonged && belonged.mComponentList != null)
            {
                foreach (KeyValuePair<int, CTANBasicContentPageObj> entry in belonged.mComponentList.Where(pair => ReferenceEquals(pair.Value, page)).ToList())
                    belonged.mComponentList.Remove(entry.Key);
            }
            if (system?.mComponentList != null)
            {
                foreach (KeyValuePair<int, CTANBasicContentPageObj> entry in system.mComponentList.Where(pair => ReferenceEquals(pair.Value, page)).ToList())
                    system.mComponentList.Remove(entry.Key);
            }
            page.mBelongedShaftPage = null!;
        }

        /// <summary>
        /// 支承轴承卸下（保留参数）：只解除当前轴上的装配图形与成员关系，
        /// 保留轴承在 mBearingList、原树、registry 中的身份以及全部参数。
        /// 不触发绘图或 ModelChanged，由调用方刷新一次并通知列表变化。
        /// </summary>
        public static bool TryUnmountSupportBearing(
            CTANBearing? bearing,
            CTANRVSet? root,
            CTANCrankShaftSystem? system,
            Shaft? shaft,
            out string error)
        {
            error = string.Empty;
            if (bearing == null)
            {
                error = "所选轴承不存在。";
                return false;
            }
            if (root == null)
            {
                error = "当前没有可用的RV减速器数据。";
                return false;
            }
            if (system == null)
            {
                error = "当前没有可用的曲轴系。";
                return false;
            }
            if (shaft == null)
            {
                error = "当前没有可用的轴装配。";
                return false;
            }
            if (!ReferenceEquals(system.mCrankShaft?.mShaftDesignPage?.currentShaft, shaft))
            {
                error = "所选轴不是当前曲轴系的轴装配，无法卸下。";
                return false;
            }
            if (!ReferenceEquals(root.mCrankShaftSystem, system))
            {
                error = "所选轴承不属于当前曲轴系。";
                return false;
            }
            if (IsFixedMainModelPage(bearing, root))
            {
                error = "不能卸下固定主模型中的轴承对象。";
                return false;
            }
            if (bearing is CTANSlewingBearing)
            {
                error = "摆线轮配套滚针轴承不能使用支承卸下操作。";
                return false;
            }
            if (system.mBearingList == null)
            {
                error = "当前曲轴系的轴承列表不存在。";
                return false;
            }

            int listMatches = 0;
            foreach (CTANBearing candidate in system.mBearingList)
            {
                if (ReferenceEquals(candidate, bearing))
                    listMatches++;
            }
            if (listMatches == 0)
            {
                error = "所选轴承不在当前曲轴系的轴承列表中。";
                return false;
            }
            if (listMatches > 1)
            {
                error = "当前曲轴系的轴承列表中存在重复的所选轴承引用，无法确定卸下对象。";
                return false;
            }
            if (!ReferenceEquals(bearing.mBelongedSet, root))
            {
                error = "所选轴承的归属与当前RV减速器不一致。";
                return false;
            }
            if (bearing.mBelongedShaftPage != null
                && !ReferenceEquals(bearing.mBelongedShaftPage, system))
            {
                error = "所选轴承当前归属于其它曲轴系，无法卸下。";
                return false;
            }

            DrawBearing? graphic = bearing.CanvasGraphic;
            if (graphic == null)
            {
                error = "所选轴承已卸下，未装配到当前轴上。";
                return false;
            }
            if (shaft.Bearings == null)
            {
                error = "当前轴的轴承图形列表不存在。";
                return false;
            }

            int graphicMatches = 0;
            foreach (DrawBearing? shaftGraphic in shaft.Bearings)
            {
                if (ReferenceEquals(shaftGraphic, graphic))
                    graphicMatches++;
            }
            if (graphicMatches == 0)
            {
                error = "所选轴承的图形不在当前轴上，可能属于其他轴或已卸下装配。";
                return false;
            }
            if (graphicMatches > 1)
            {
                error = "当前轴上存在多个相同的轴承图形引用，无法唯一确定卸下对象。";
                return false;
            }

            List<CTANBasicContentPageObj> referencedPages = FindPagesByCanvasGraphic(graphic, root, system);
            if (referencedPages.Any(page => !ReferenceEquals(page, bearing)))
            {
                error = "所选轴承图形关联不唯一无法卸下，请先处理其它页面引用。";
                return false;
            }
            if (!referencedPages.Any(page => ReferenceEquals(page, bearing)))
            {
                error = "所选轴承的装配图形引用与当前关系不一致，无法卸下。";
                return false;
            }

            // 所有唯一性与归属校验均已完成，此处开始 mutation：仅解除 source 自身关联。
            if (!shaft.Bearings.Remove(graphic))
            {
                error = "无法从当前轴移除所选轴承图形。";
                return false;
            }
            DetachPageAssembly(bearing, root, system);
            RenumberShaftComponents(shaft);
            return true;
        }

        private static bool TreeContains(TreeViewItem? parent, TreeViewItem? target)
        {
            if (parent == null || target == null)
                return false;
            if (ReferenceEquals(parent, target))
                return true;
            foreach (object child in parent.Items)
            {
                if (child is TreeViewItem childItem && TreeContains(childItem, target))
                    return true;
            }
            return false;
        }

        private static bool RemoveTreeItemRecursive(TreeViewItem? parent, TreeViewItem? target)
        {
            if (parent == null || target == null)
                return false;
            bool removed = false;
            for (int i = parent.Items.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(parent.Items[i], target))
                {
                    parent.Items.RemoveAt(i);
                    removed = true;
                }
                else if (parent.Items[i] is TreeViewItem child)
                {
                    if (RemoveTreeItemRecursive(child, target))
                        removed = true;
                }
            }
            return removed;
        }

        private static bool PageHeaderExists(CTANCrankShaftSystem system, CTANBasicContentPageObj page, string header)
        {
            if (system.mBearingList != null)
            {
                foreach (CTANBearing bearing in system.mBearingList)
                {
                    if (bearing != null && !ReferenceEquals(bearing, page)
                        && string.Equals(bearing.mTreeViewItem?.Header?.ToString(), header, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            if (system.mCrankShaftSystemCycloidPinionList != null)
            {
                foreach (CTANCycloidPinion pinion in system.mCrankShaftSystemCycloidPinionList)
                {
                    if (pinion != null && !ReferenceEquals(pinion, page)
                        && string.Equals(pinion.mTreeViewItem?.Header?.ToString(), header, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            if (system.mCrankShaftSystemSlewingBearingList != null)
            {
                foreach (CTANSlewingBearing bearing in system.mCrankShaftSystemSlewingBearingList)
                {
                    if (bearing != null && !ReferenceEquals(bearing, page)
                        && string.Equals(bearing.mTreeViewItem?.Header?.ToString(), header, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            if (system.mCrankShaftSystemGearList != null)
            {
                foreach (CTANInvGear gear in system.mCrankShaftSystemGearList)
                {
                    if (gear != null && !ReferenceEquals(gear, page)
                        && string.Equals(gear.mTreeViewItem?.Header?.ToString(), header, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static void EnsureBearingPageReady(CTANBearing? page, CTANRVSet? root, CTANCrankShaftSystem? system)
        {
            if (page == null || system == null)
                return;
            page.mBelongedSet = root!;
            if (page.mTreeViewItem != null)
            {
                string header = page.mTreeViewItem.Header?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(header))
                {
                    string candidate;
                    int index = 1;
                    do
                    {
                        candidate = "轴承" + index.ToString(CultureInfo.InvariantCulture);
                        index++;
                    } while (PageHeaderExists(system, page, candidate));
                    page.mTreeViewItem.Header = candidate;
                    page.mTreeViewItem.Name = candidate;
                }
                else if (string.IsNullOrWhiteSpace(page.mTreeViewItem.Name))
                {
                    page.mTreeViewItem.Name = header;
                }
                if (!TreeContains(system.mTreeViewItem, page.mTreeViewItem))
                {
                    system.mTreeViewItem.Items.Add(page.mTreeViewItem);
                }
            }

            if (page is CTANSlewingBearing slewing)
            {
                if (system.mCrankShaftSystemSlewingBearingList != null && !system.mCrankShaftSystemSlewingBearingList.Contains(slewing))
                    system.mCrankShaftSystemSlewingBearingList.Add(slewing);
            }
            else
            {
                if (system.mBearingList != null && !system.mBearingList.Contains(page))
                    system.mBearingList.Add(page);
            }
            EnsureRegistered(page, system);
            system.mBearingCount = system.mBearingList?.Count ?? 0;
        }

        public static List<CTANBasicContentPageObj> FindPagesByCanvasGraphic(
            object? graphic,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            List<CTANBasicContentPageObj> result = new List<CTANBasicContentPageObj>();
            if (graphic == null)
                return result;
            foreach (CTANBasicContentPageObj page in GetComponentPages(root, system))
            {
                if (ReferenceEquals(GetCanvasGraphic(page), graphic))
                    result.Add(page);
            }
            return result;
        }

        public static List<CTANSlewingBearing> FindAssociatedCycloidBearingPages(
            CTANCycloidPinion? cycloid,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            List<CTANSlewingBearing> result = new List<CTANSlewingBearing>();
            HashSet<CTANSlewingBearing> seen = new HashSet<CTANSlewingBearing>(ReferenceEqualityComparer.Instance);
            void Add(CTANSlewingBearing? bearing)
            {
                if (bearing != null && seen.Add(bearing))
                    result.Add(bearing);
            }

            if (cycloid == null)
                return result;

            CTANCycloidGearPair? pair = root?.mCycloidGearPair;
            if (pair != null && pair.mCycloidPinionList != null && pair.mSlewingBearingList != null)
            {
                for (int i = 0; i < pair.mCycloidPinionList.Length; i++)
                {
                    if (ReferenceEquals(pair.mCycloidPinionList[i], cycloid) && i < pair.mSlewingBearingList.Length)
                        Add(pair.mSlewingBearingList[i]);
                }
            }

            if (cycloid.mTreeViewItem != null)
            {
                foreach (object child in cycloid.mTreeViewItem.Items)
                {
                    if (child is TreeViewItem childItem && childItem.DataContext is CTANSlewingBearing treeBearing)
                        Add(treeBearing);
                }
            }

            string header = cycloid.mTreeViewItem?.Header?.ToString() ?? cycloid.GetDataKey();
            if (!string.IsNullOrWhiteSpace(header))
            {
                string expected = header + "滚针轴承";
                if (system?.mCrankShaftSystemSlewingBearingList != null)
                {
                    foreach (CTANSlewingBearing bearing in system.mCrankShaftSystemSlewingBearingList)
                    {
                        if (bearing != null && string.Equals(bearing.mTreeViewItem?.Header?.ToString(), expected, StringComparison.Ordinal))
                            Add(bearing);
                    }
                }
                if (pair != null && pair.mSlewingBearingList != null)
                {
                    foreach (CTANSlewingBearing bearing in pair.mSlewingBearingList)
                    {
                        if (bearing != null && string.Equals(bearing.mTreeViewItem?.Header?.ToString(), expected, StringComparison.Ordinal))
                            Add(bearing);
                    }
                }
            }
            return result;
        }

        public static bool RemoveDynamicPage(
            CTANBasicContentPageObj? page,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            if (page == null)
                return false;
            if (IsFixedMainModelPage(page, root))
            {
                DetachPageAssembly(page, root, system);
                RemoveShaftAliasesForFixedSource(page, root, system);
                return false;
            }

            bool removed = false;
            if (system != null)
            {
                if (page is CTANSlewingBearing slewing)
                {
                    if (system.mCrankShaftSystemSlewingBearingList != null
                        && system.mCrankShaftSystemSlewingBearingList.Remove(slewing))
                    {
                        removed = true;
                    }
                    if (system.mBearingList != null && system.mBearingList.Remove(slewing))
                        removed = true;
                }
                else if (page is CTANBearing bearing)
                {
                    if (system.mBearingList != null && system.mBearingList.Remove(bearing))
                        removed = true;
                }
                if (page is CTANCycloidPinion pinion)
                {
                    if (system.mCrankShaftSystemCycloidPinionList != null
                        && system.mCrankShaftSystemCycloidPinionList.Remove(pinion))
                    {
                        removed = true;
                    }
                }
                if (page is CTANInvGear gear)
                {
                    if (system.mCrankShaftSystemGearList != null
                        && system.mCrankShaftSystemGearList.Remove(gear))
                    {
                        removed = true;
                    }
                }

                system.mBearingCount = system.mBearingList?.Count ?? 0;
                if (page.mTreeViewItem != null)
                    RemoveTreeItemRecursive(system.mTreeViewItem, page.mTreeViewItem);
            }

            if (root?.mTreeViewItem != null && page.mTreeViewItem != null)
                RemoveTreeItemRecursive(root.mTreeViewItem, page.mTreeViewItem);

            if (MainWindow.sPageIDDict != null
                && page.mID >= 0
                && MainWindow.sPageIDDict.TryGetValue(page.mID, out CTANBasicContentPageObj registered)
                && ReferenceEquals(registered, page))
            {
                MainWindow.sPageIDDict.Remove(page.mID);
            }

            DetachPageAssembly(page, root, system);
            return removed;
        }

        public static bool DetachGraphicAndCleanup(
            object? graphic,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            if (graphic == null)
                return false;
            bool changed = false;
            foreach (CTANBasicContentPageObj page in FindPagesByCanvasGraphic(graphic, root, system))
            {
                if (IsFixedMainModelPage(page, root))
                {
                    DetachPageAssembly(page, root, system);
                    RemoveShaftAliasesForFixedSource(page, root, system);
                    changed = true;
                }
                else
                {
                    if (RemoveDynamicPage(page, root, system))
                        changed = true;
                }
            }
            return changed;
        }

        public static void ClearAssemblyAssociationsForRebuild(CTANRVSet? root, CTANCrankShaftSystem? system)
        {
            if (root == null && system == null)
                return;
            foreach (CTANBasicContentPageObj page in GetComponentPages(root, system))
            {
                ClearCanvasGraphic(page);
                if (page.mBelongedShaftPage is CTANCrankShaftSystem oldSystem && oldSystem.mComponentList != null)
                {
                    foreach (KeyValuePair<int, CTANBasicContentPageObj> entry in oldSystem.mComponentList.Where(pair => ReferenceEquals(pair.Value, page)).ToList())
                        oldSystem.mComponentList.Remove(entry.Key);
                }
                if (page.mBelongedShaftPage is CTANCrankShaftSystem)
                    page.mBelongedShaftPage = null!;
            }
            if (system?.mComponentList != null)
                system.mComponentList.Clear();
        }
    }
}
