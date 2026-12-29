using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace RVReducerDesignApp
{
    public static partial class ShaftAssemblyLinks
    {
        private sealed class GraphicsSyncState
        {
            public string SourceKey = string.Empty;
            public bool HasPresentationY;
            public bool FollowsDefaultEccentricity;
            public double LastExplicitY;
            public double ResolvedDisplayY;
        }

        private sealed class BearingPlan
        {
            public int TypeId;
            public string TypeName = string.Empty;
            public int Face;
            public double Distance;
            public double Inner;
            public double Outer;
            public double Width;
            public double TaperedB;
            public double TaperedC;
            public double ContactAngle;
            public int Orientation;
            public double DisplayY;
            public bool FollowsDefaultEccentricity;
            public double LastExplicitY;
            public object[] Data = Array.Empty<object>();
        }

        private sealed class CycloidPlan
        {
            public double TipDiameter;
            public double RootDiameter;
            public double Width;
            public double Distance;
            public double DisplayY;
            public int Face;
            public double NeedleOuterDiameter;
            public bool FollowsDefaultEccentricity;
            public double LastExplicitY;
            public object[] Data = Array.Empty<object>();
        }

        private sealed class GearPlan
        {
            public double Diameter;
            public double Width;
            public double Distance;
            public double Y;
            public int Face;
            public object[] Data = Array.Empty<object>();
        }

        private static readonly ConditionalWeakTable<object, GraphicsSyncState> sGraphicsSyncStates =
            new ConditionalWeakTable<object, GraphicsSyncState>();

        private static readonly string[] sBearingSyncSourceKeys = new[]
        {
            "轴承类型", "轴承定位面", "轴承定位面距基准面距离", "轴承朝向", "Y方向偏移",
            "轴承内径d", "轴承外径D", "轴承宽度B",
            "轴承内径Fw", "轴承外径Ew", "轴承宽度Bc",
            "轴承宽度T", "轴承宽度C", "接触角"
        };

        private static readonly string[] sCycloidSyncSourceKeys = new[]
        {
            "定位面", "定位面距基准面距离", "偏心距",
            "摆线轮顶圆直径", "摆线轮齿根圆直径", "设计齿宽", "Y方向偏移"
        };

        private static readonly string[] sGearSyncSourceKeys = new[]
        {
            "定位面", "定位面距基准面距离", "齿顶圆直径[da]", "设计齿宽", "Y方向偏移"
        };

        /// <summary>
        /// 唯一装配参数→现有图形同步入口：只原地更新已存在 CanvasGraphic 的几何/定位字段，
        /// 不创建/删除页面、别名、图形或轴段，不修改任何参数字典，也不触发 ModelChanged。
        /// 只有单个图形的全部字段目标值均为有效有限几何时才一次性应用；无效草稿保留最后有效图形。
        /// 只同步 CanvasGraphic 确实属于当前轴相应类型列表的页面；无当前轴时不做任何变更。
        /// 仅在实际图形字段发生变化时重算拆分轴段并调度 2D 呈现刷新。
        /// </summary>
        public static bool SynchronizeAssemblyGraphics(CTANRVSet? root)
        {
            return SynchronizeAssemblyGraphics(root, root?.mCrankShaftSystem);
        }

        public static bool SynchronizeAssemblyGraphics(CTANRVSet? root, CTANCrankShaftSystem? system)
        {
            if (root == null && system == null)
                return false;
            if (system == null)
                system = root?.mCrankShaftSystem;

            CTANCrankShaft? crank = system?.mCrankShaft ?? root?.mCrankShaftSystem?.mCrankShaft;
            CTANGirderPage? designPage = crank?.mShaftDesignPage;
            Shaft? currentShaft = designPage?.currentShaft;
            if (currentShaft == null)
                return false;

            static bool ContainsReference<T>(List<T>? list, T? graphic) where T : class
            {
                if (list == null || graphic == null)
                    return false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (ReferenceEquals(list[i], graphic))
                        return true;
                }
                return false;
            }

            bool changed = false;
            HashSet<CTANBasicContentPageObj> visited =
                new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);

            void Visit(CTANBasicContentPageObj? page)
            {
                if (page == null || !visited.Add(page))
                    return;
                if (page is CTANCycloidPinion pinion)
                {
                    if (pinion.CanvasGraphic is not DrawCycloidWheel cycloidGraphic
                        || !ContainsReference(currentShaft.CycloidWheels, cycloidGraphic))
                        return;
                    SynchronizeCycloidTarget(root, pinion, ref changed);
                    return;
                }
                if (page is CTANInvGear gear)
                {
                    if (gear.CanvasGraphic is not DrawGear gearGraphic
                        || !ContainsReference(currentShaft.Gears, gearGraphic))
                        return;
                    SynchronizeGearTarget(root, gear, ref changed);
                    return;
                }
                if (page is CTANBearing bearing)
                {
                    if (bearing.CanvasGraphic is not DrawBearing bearingGraphic
                        || !ContainsReference(currentShaft.Bearings, bearingGraphic))
                        return;
                    SynchronizeBearingTarget(root, bearing, ref changed);
                }
            }

            CTANInvGear[]? fixedGears = root?.mInvGearPair?.mGears;
            if (fixedGears != null)
            {
                for (int i = 0; i < fixedGears.Length; i++)
                    Visit(fixedGears[i]);
            }
            CTANCycloidGearPair? cycloidPair = root?.mCycloidGearPair;
            if (cycloidPair?.mCycloidPinionList != null)
            {
                for (int i = 0; i < cycloidPair.mCycloidPinionList.Length; i++)
                    Visit(cycloidPair.mCycloidPinionList[i]);
            }
            if (cycloidPair?.mSlewingBearingList != null)
            {
                for (int i = 0; i < cycloidPair.mSlewingBearingList.Length; i++)
                    Visit(cycloidPair.mSlewingBearingList[i]);
            }
            if (system != null)
            {
                if (system.mBearingList != null)
                {
                    for (int i = 0; i < system.mBearingList.Count; i++)
                        Visit(system.mBearingList[i]);
                }
                if (system.mCrankShaftSystemCycloidPinionList != null)
                {
                    for (int i = 0; i < system.mCrankShaftSystemCycloidPinionList.Count; i++)
                        Visit(system.mCrankShaftSystemCycloidPinionList[i]);
                }
                if (system.mCrankShaftSystemSlewingBearingList != null)
                {
                    for (int i = 0; i < system.mCrankShaftSystemSlewingBearingList.Count; i++)
                        Visit(system.mCrankShaftSystemSlewingBearingList[i]);
                }
                if (system.mCrankShaftSystemGearList != null)
                {
                    for (int i = 0; i < system.mCrankShaftSystemGearList.Count; i++)
                        Visit(system.mCrankShaftSystemGearList[i]);
                }
                if (system.mComponentList != null)
                {
                    foreach (KeyValuePair<int, CTANBasicContentPageObj> pair in system.mComponentList)
                        Visit(pair.Value);
                }
            }

            if (!changed)
                return false;

            currentShaft.RecalculateAxisSectionsFromCycloidWheels();
            designPage?.RefreshWorkspaceDrawing();
            return true;
        }

        private static bool ShouldEvaluateTarget(object graphic, string sourceKey, out GraphicsSyncState state)
        {
            if (sGraphicsSyncStates.TryGetValue(graphic, out GraphicsSyncState? existing) && existing != null)
            {
                state = existing;
                if (string.Equals(existing.SourceKey, sourceKey, StringComparison.Ordinal))
                    return false;
                existing.SourceKey = sourceKey;
                return true;
            }
            state = new GraphicsSyncState { SourceKey = sourceKey };
            sGraphicsSyncStates.Add(graphic, state);
            return true;
        }

        private static bool IsSamePresentationY(double left, double right)
        {
            if (!double.IsFinite(left) || !double.IsFinite(right))
                return false;
            double scale = Math.Max(1d, Math.Max(Math.Abs(left), Math.Abs(right)));
            return Math.Abs(left - right) <= 1e-9d * scale;
        }

        private static double ResolvePresentationY(
            GraphicsSyncState state,
            double existingGraphicY,
            double ownY,
            bool hasDefaultY,
            double defaultY,
            out bool followsDefaultEccentricity,
            out double lastExplicitY)
        {
            if (!state.HasPresentationY)
            {
                if (hasDefaultY
                    && ownY == 0d
                    && defaultY != 0d
                    && IsSamePresentationY(existingGraphicY, defaultY))
                {
                    followsDefaultEccentricity = true;
                    lastExplicitY = 0d;
                    return defaultY;
                }
                followsDefaultEccentricity = false;
                lastExplicitY = ownY;
                return ownY;
            }

            if (ownY != 0d)
            {
                followsDefaultEccentricity = false;
                lastExplicitY = ownY;
                return ownY;
            }

            if (ownY != state.LastExplicitY)
            {
                followsDefaultEccentricity = false;
                lastExplicitY = 0d;
                return 0d;
            }

            if (state.FollowsDefaultEccentricity && hasDefaultY)
            {
                followsDefaultEccentricity = true;
                lastExplicitY = 0d;
                return defaultY;
            }

            followsDefaultEccentricity = false;
            lastExplicitY = 0d;
            return 0d;
        }

        private static void CommitPresentationYState(
            GraphicsSyncState state,
            bool followsDefaultEccentricity,
            double lastExplicitY,
            double resolvedDisplayY)
        {
            state.HasPresentationY = true;
            state.FollowsDefaultEccentricity = followsDefaultEccentricity;
            state.LastExplicitY = lastExplicitY;
            state.ResolvedDisplayY = resolvedDisplayY;
        }

        private static void AppendRawDouble(StringBuilder sb, double value)
        {
            if (double.IsNaN(value))
            {
                sb.Append("NaN");
                return;
            }
            if (double.IsPositiveInfinity(value))
            {
                sb.Append("+Inf");
                return;
            }
            if (double.IsNegativeInfinity(value))
            {
                sb.Append("-Inf");
                return;
            }
            if (value == 0d)
            {
                sb.Append('0');
                return;
            }
            sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void AppendRawDictValue(StringBuilder sb, CTANDict? dict, string key)
        {
            sb.Append('|').Append(key).Append('=');
            if (dict == null || !dict.TryGetValue(key, out CTANDouble? value) || value == null)
            {
                sb.Append("<missing>");
                return;
            }
            AppendRawDouble(sb, value.Value);
        }

        private static bool TryGetIntegerDictValue(CTANDict? dict, string key, out int value)
        {
            value = 0;
            if (!TryGetDictValue(dict, key, out double raw))
                return false;
            double rounded = Math.Round(raw);
            if (Math.Abs(raw - rounded) > 1e-6
                || rounded < int.MinValue
                || rounded > int.MaxValue)
            {
                return false;
            }
            value = (int)rounded;
            return true;
        }

        private static bool IsSupportedAssemblyFace(int face)
        {
            return face == -1 || face == 0 || face == 1;
        }

        private static int FindFixedGearSourceIndex(CTANRVSet? root, CTANBasicContentPageObj? page)
        {
            CTANInvGear[]? list = root?.mInvGearPair?.mGears;
            if (list == null || page == null)
                return -1;
            for (int i = 0; i < list.Length; i++)
            {
                if (ReferenceEquals(list[i], page))
                    return i;
            }
            if (page.mDataStorageDict == null)
                return -1;
            int match = -1;
            for (int i = 0; i < list.Length; i++)
            {
                CTANInvGear? candidate = list[i];
                if (candidate?.mDataStorageDict == null)
                    continue;
                if (!ReferenceEquals(candidate.mDataStorageDict, page.mDataStorageDict))
                    continue;
                if (match >= 0)
                    return -1;
                match = i;
            }
            return match;
        }

        private static int FindFixedCycloidSourceIndex(CTANRVSet? root, CTANBasicContentPageObj? page)
        {
            CTANCycloidPinion[]? list = root?.mCycloidGearPair?.mCycloidPinionList;
            if (list == null || page == null)
                return -1;
            for (int i = 0; i < list.Length; i++)
            {
                if (ReferenceEquals(list[i], page))
                    return i;
            }
            if (page.mDataStorageDict == null)
                return -1;
            int match = -1;
            for (int i = 0; i < list.Length; i++)
            {
                CTANCycloidPinion? candidate = list[i];
                if (candidate?.mDataStorageDict == null)
                    continue;
                if (!ReferenceEquals(candidate.mDataStorageDict, page.mDataStorageDict))
                    continue;
                if (match >= 0)
                    return -1;
                match = i;
            }
            return match;
        }

        private static int FindFixedSlewingSourceIndex(CTANRVSet? root, CTANBasicContentPageObj? page)
        {
            CTANSlewingBearing[]? list = root?.mCycloidGearPair?.mSlewingBearingList;
            if (list == null || page == null)
                return -1;
            for (int i = 0; i < list.Length; i++)
            {
                if (ReferenceEquals(list[i], page))
                    return i;
            }
            if (page.mDataStorageDict == null)
                return -1;
            int match = -1;
            for (int i = 0; i < list.Length; i++)
            {
                CTANSlewingBearing? candidate = list[i];
                if (candidate?.mDataStorageDict == null)
                    continue;
                if (!ReferenceEquals(candidate.mDataStorageDict, page.mDataStorageDict))
                    continue;
                if (match >= 0)
                    return -1;
                match = i;
            }
            return match;
        }

        /// <summary>
        /// 摆线轮同步/校验共用几何解算：顶圆和齿宽直接取真实参数字典；
        /// 根径优先取有效字典值，否则沿用既有摆线轮几何验证计算回退。
        /// </summary>
        public static bool TryResolveCycloidGeometry(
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
            if (pinion?.mDataStorageDict == null)
            {
                error = "所选摆线轮缺少有效参数字典。";
                return false;
            }
            if (!TryGetDictValue(pinion.mDataStorageDict, "设计齿宽", out width)
                || !IsPositiveFinite(width))
            {
                error = "所选摆线轮缺少有效的设计齿宽。";
                return false;
            }
            if (!TryGetDictValue(pinion.mDataStorageDict, "摆线轮顶圆直径", out tipDiameter)
                || !IsPositiveFinite(tipDiameter))
            {
                error = "所选摆线轮缺少有效的顶圆直径。";
                return false;
            }
            if (!TryGetDictValue(pinion.mDataStorageDict, "偏心距", out _))
            {
                error = "所选摆线轮缺少有效的偏心距。";
                return false;
            }
            bool hasRoot = TryGetDictValue(pinion.mDataStorageDict, "摆线轮齿根圆直径", out rootDiameter)
                && IsPositiveFinite(rootDiameter);
            if (!hasRoot)
            {
                if (!TryValidateCycloidGeometry(pinion, out _, out rootDiameter, out _, out error))
                    return false;
                if (!IsPositiveFinite(rootDiameter))
                {
                    error = "所选摆线轮缺少有效的齿根圆直径。";
                    return false;
                }
            }
            if (rootDiameter > tipDiameter + 1e-9d)
            {
                error = "所选摆线轮齿根圆直径不能大于齿顶圆直径。";
                return false;
            }
            return true;
        }

        private static void SynchronizeBearingTarget(
            CTANRVSet? root,
            CTANBearing page,
            ref bool changed)
        {
            if (page.CanvasGraphic is not DrawBearing graphic)
                return;
            int fixedSlewingIndex = FindFixedSlewingSourceIndex(root, page);
            CTANSlewingBearing? fixedSlewing = null;
            if (fixedSlewingIndex >= 0)
            {
                CTANSlewingBearing[]? slewingList = root?.mCycloidGearPair?.mSlewingBearingList;
                if (slewingList != null && fixedSlewingIndex < slewingList.Length)
                    fixedSlewing = slewingList[fixedSlewingIndex];
            }
            CTANBearing source = fixedSlewing ?? page;
            CTANCycloidPinion? pairedPinion = null;
            if (fixedSlewingIndex >= 0)
            {
                CTANCycloidPinion[]? pinions = root?.mCycloidGearPair?.mCycloidPinionList;
                if (pinions != null && fixedSlewingIndex < pinions.Length)
                    pairedPinion = pinions[fixedSlewingIndex];
            }

            string sourceKey = BuildBearingSourceKey(source, pairedPinion, fixedSlewingIndex);
            if (!ShouldEvaluateTarget(graphic, sourceKey, out GraphicsSyncState syncState))
                return;
            if (!TryBuildBearingPlan(source, pairedPinion, fixedSlewingIndex, syncState, graphic.YDirectionOffset, out BearingPlan? plan)
                || plan == null)
            {
                return;
            }
            if (BearingGraphicDiffers(graphic, plan))
            {
                graphic.DefineFromArray(plan.Data);
                changed = true;
            }
            if (plan.TypeId == CTANBearing.NeedleBearing)
            {
                CommitPresentationYState(
                    syncState,
                    plan.FollowsDefaultEccentricity,
                    plan.LastExplicitY,
                    plan.DisplayY);
            }
        }

        private static string BuildBearingSourceKey(
            CTANBearing source,
            CTANCycloidPinion? pairedPinion,
            int fixedSlewingIndex)
        {
            var sb = new StringBuilder(192);
            sb.Append("bearing|pair=").Append(fixedSlewingIndex.ToString(CultureInfo.InvariantCulture));
            CTANDict? dict = source.mDataStorageDict;
            foreach (string key in sBearingSyncSourceKeys)
                AppendRawDictValue(sb, dict, key);
            if (pairedPinion != null && fixedSlewingIndex >= 0)
                AppendRawDictValue(sb, pairedPinion.mDataStorageDict, "偏心距");
            return sb.ToString();
        }

        private static bool TryBuildBearingPlan(
            CTANBearing? source,
            CTANCycloidPinion? pairedPinion,
            int fixedSlewingIndex,
            GraphicsSyncState syncState,
            double existingGraphicY,
            out BearingPlan? plan)
        {
            plan = null;
            if (source?.mDataStorageDict == null)
                return false;
            if (!TryValidateBearingGeometry(
                    source,
                    out int typeId,
                    out string typeName,
                    out double inner,
                    out double outer,
                    out double width,
                    out double taperedB,
                    out double taperedC,
                    out double contactAngle,
                    out _))
            {
                return false;
            }
            CTANDict dict = source.mDataStorageDict;
            if (!TryGetIntegerDictValue(dict, "轴承定位面", out int face)
                || !IsSupportedAssemblyFace(face))
            {
                return false;
            }
            if (!TryGetDictValue(dict, "轴承定位面距基准面距离", out double distance))
                return false;

            var result = new BearingPlan
            {
                TypeId = typeId,
                TypeName = typeName,
                Face = face,
                Distance = distance,
                Inner = inner,
                Outer = outer,
                Width = width,
                TaperedB = taperedB,
                TaperedC = taperedC,
                ContactAngle = contactAngle
            };

            if (typeId == CTANBearing.TaperedRollerBearing)
            {
                if (!TryGetIntegerDictValue(dict, "轴承朝向", out int orientation)
                    || (orientation != 1 && orientation != -1))
                {
                    return false;
                }
                result.Orientation = orientation;
                result.Data = new object[]
                {
                    typeName, face, distance, inner, outer,
                    width, taperedB, taperedC, orientation
                };
            }
            else if (typeId == CTANBearing.NeedleBearing)
            {
                if (!TryGetDictValue(dict, "Y方向偏移", out double ownY))
                    return false;
                bool hasDefaultY = false;
                double defaultY = 0d;
                if (pairedPinion != null && fixedSlewingIndex >= 0 && ownY == 0d)
                {
                    if (!TryGetDictValue(pairedPinion.mDataStorageDict, "偏心距", out double eccentricity))
                        return false;
                    hasDefaultY = true;
                    defaultY = fixedSlewingIndex == 0 ? eccentricity : -eccentricity;
                }
                double displayY = ResolvePresentationY(
                    syncState,
                    existingGraphicY,
                    ownY,
                    hasDefaultY,
                    defaultY,
                    out bool followsDefaultEccentricity,
                    out double lastExplicitY);
                result.FollowsDefaultEccentricity = followsDefaultEccentricity;
                result.LastExplicitY = lastExplicitY;
                result.DisplayY = displayY;
                result.Data = new object[]
                {
                    typeName, face, distance, inner, outer, width, displayY
                };
            }
            else if (typeId == CTANBearing.AngularContactBallBearing)
            {
                result.Data = new object[]
                {
                    typeName, face, distance, inner, outer, width, contactAngle
                };
            }
            else
            {
                result.Data = new object[]
                {
                    typeName, face, distance, inner, outer, width
                };
            }

            plan = result;
            return true;
        }

        private static bool BearingGraphicDiffers(DrawBearing graphic, BearingPlan plan)
        {
            if (!string.Equals(graphic.BearingType, plan.TypeName, StringComparison.Ordinal)
                || graphic.BaseFace != plan.Face
                || graphic.BaseOffsetX != plan.Distance
                || graphic.BaseInnerDiameter != plan.Inner
                || graphic.BaseOuterDiameter != plan.Outer
                || graphic.BaseWidth != plan.Width
                || graphic.cPolygonType != PolygonType.Bearing)
            {
                return true;
            }
            if (plan.TypeId == CTANBearing.TaperedRollerBearing)
            {
                return graphic.TaperedRollerT != plan.Width
                    || graphic.TaperedRollerB != plan.TaperedB
                    || graphic.TaperedRollerC != plan.TaperedC
                    || graphic.TaperedRollerForceDirection != plan.Orientation;
            }
            if (plan.TypeId == CTANBearing.NeedleBearing)
                return graphic.YDirectionOffset != plan.DisplayY;
            if (plan.TypeId == CTANBearing.AngularContactBallBearing)
                return graphic.ContactAngle != plan.ContactAngle;
            return false;
        }

        private static void SynchronizeCycloidTarget(
            CTANRVSet? root,
            CTANCycloidPinion page,
            ref bool changed)
        {
            if (page.CanvasGraphic is not DrawCycloidWheel graphic)
                return;
            int fixedIndex = FindFixedCycloidSourceIndex(root, page);
            CTANCycloidPinion source = page;
            CTANSlewingBearing? pairedSlewing = null;
            if (fixedIndex >= 0)
            {
                CTANCycloidPinion[]? pinions = root?.mCycloidGearPair?.mCycloidPinionList;
                if (pinions != null && fixedIndex < pinions.Length && pinions[fixedIndex] != null)
                    source = pinions[fixedIndex];
                CTANSlewingBearing[]? slewingList = root?.mCycloidGearPair?.mSlewingBearingList;
                if (slewingList != null && fixedIndex < slewingList.Length)
                    pairedSlewing = slewingList[fixedIndex];
            }

            string sourceKey = BuildCycloidSourceKey(source, fixedIndex, pairedSlewing);
            if (!ShouldEvaluateTarget(graphic, sourceKey, out GraphicsSyncState syncState))
                return;
            if (!TryBuildCycloidPlan(source, fixedIndex, pairedSlewing, syncState, graphic.YDirectionOffset, out CycloidPlan? plan)
                || plan == null)
            {
                return;
            }
            if (CycloidGraphicDiffers(graphic, plan))
            {
                graphic.DefineFromArray(plan.Data);
                changed = true;
            }
            CommitPresentationYState(
                syncState,
                plan.FollowsDefaultEccentricity,
                plan.LastExplicitY,
                plan.DisplayY);
        }

        private static string BuildCycloidSourceKey(
            CTANCycloidPinion source,
            int fixedIndex,
            CTANSlewingBearing? pairedSlewing)
        {
            var sb = new StringBuilder(192);
            sb.Append("cycloid|role=").Append(fixedIndex.ToString(CultureInfo.InvariantCulture));
            CTANDict? dict = source.mDataStorageDict;
            foreach (string key in sCycloidSyncSourceKeys)
                AppendRawDictValue(sb, dict, key);
            CTANDict? gearDict = source.mParentPage?.mGear?.mDataStorageDict;
            AppendRawDictValue(sb, gearDict, "针轮分度圆半径");
            AppendRawDictValue(sb, gearDict, "滚针半径");
            AppendRawDictValue(sb, pairedSlewing?.mDataStorageDict, "轴承外径Ew");
            return sb.ToString();
        }

        private static bool TryBuildCycloidPlan(
            CTANCycloidPinion? source,
            int fixedIndex,
            CTANSlewingBearing? pairedSlewing,
            GraphicsSyncState syncState,
            double existingGraphicY,
            out CycloidPlan? plan)
        {
            plan = null;
            if (source?.mDataStorageDict == null || pairedSlewing?.mDataStorageDict == null)
                return false;
            if (!TryResolveCycloidGeometry(source, out double tipDiameter, out double rootDiameter, out double width, out _))
                return false;
            CTANDict dict = source.mDataStorageDict;
            if (!TryGetIntegerDictValue(dict, "定位面", out int face)
                || !IsSupportedAssemblyFace(face))
            {
                return false;
            }
            if (!TryGetDictValue(dict, "定位面距基准面距离", out double distance))
                return false;
            if (!TryGetDictValue(dict, "Y方向偏移", out double ownY))
                return false;
            if (!TryGetDictValue(dict, "偏心距", out double eccentricity))
                return false;
            bool hasDefaultY = fixedIndex == 0 || fixedIndex == 1;
            double defaultY = fixedIndex == 0 ? eccentricity : -eccentricity;
            double displayY = ResolvePresentationY(
                syncState,
                existingGraphicY,
                ownY,
                hasDefaultY,
                defaultY,
                out bool followsDefaultEccentricity,
                out double lastExplicitY);
            if (!TryGetDictValue(pairedSlewing.mDataStorageDict, "轴承外径Ew", out double needleOuter)
                || !IsPositiveFinite(needleOuter))
            {
                return false;
            }
            plan = new CycloidPlan
            {
                TipDiameter = tipDiameter,
                RootDiameter = rootDiameter,
                Width = width,
                Distance = distance,
                DisplayY = displayY,
                Face = face,
                NeedleOuterDiameter = needleOuter,
                FollowsDefaultEccentricity = followsDefaultEccentricity,
                LastExplicitY = lastExplicitY,
                Data = new object[]
                {
                    tipDiameter, width, distance, displayY, face, rootDiameter, needleOuter
                }
            };
            return true;
        }

        private static bool CycloidGraphicDiffers(DrawCycloidWheel graphic, CycloidPlan plan)
        {
            return graphic.cPolygonType != PolygonType.CycloidWheel
                || graphic.BaseOuterDiameter != plan.TipDiameter
                || graphic.BaseWidth != plan.Width
                || graphic.BaseOffsetX != plan.Distance
                || graphic.YDirectionOffset != plan.DisplayY
                || graphic.BaseFace != plan.Face
                || graphic.BaseInnerDiameter != plan.NeedleOuterDiameter
                || graphic.TipRadius != plan.TipDiameter / 2d
                || graphic.RootRadius != plan.RootDiameter / 2d
                || graphic.HoleRadius != 0d;
        }

        private static void SynchronizeGearTarget(
            CTANRVSet? root,
            CTANInvGear page,
            ref bool changed)
        {
            if (page.CanvasGraphic is not DrawGear graphic)
                return;
            int fixedIndex = FindFixedGearSourceIndex(root, page);
            CTANInvGear source = page;
            if (fixedIndex >= 0)
            {
                CTANInvGear[]? gears = root?.mInvGearPair?.mGears;
                if (gears != null && fixedIndex < gears.Length && gears[fixedIndex] != null)
                    source = gears[fixedIndex];
            }

            string sourceKey = BuildGearSourceKey(source, fixedIndex);
            if (!ShouldEvaluateTarget(graphic, sourceKey, out _))
                return;
            if (!TryBuildGearPlan(source, out GearPlan? plan) || plan == null)
                return;
            if (!GearGraphicDiffers(graphic, plan))
                return;
            graphic.DefineFromArray(plan.Data);
            changed = true;
        }

        private static string BuildGearSourceKey(CTANInvGear source, int fixedIndex)
        {
            var sb = new StringBuilder(128);
            sb.Append("gear|role=").Append(fixedIndex.ToString(CultureInfo.InvariantCulture));
            CTANDict? dict = source.mDataStorageDict;
            foreach (string key in sGearSyncSourceKeys)
                AppendRawDictValue(sb, dict, key);
            return sb.ToString();
        }

        private static bool TryBuildGearPlan(CTANInvGear? source, out GearPlan? plan)
        {
            plan = null;
            if (source?.mDataStorageDict == null)
                return false;
            if (!TryValidateGearGeometry(source, out double diameter, out double width, out _))
                return false;
            CTANDict dict = source.mDataStorageDict;
            if (!TryGetIntegerDictValue(dict, "定位面", out int face)
                || !IsSupportedAssemblyFace(face))
            {
                return false;
            }
            if (!TryGetDictValue(dict, "定位面距基准面距离", out double distance))
                return false;
            if (!TryGetDictValue(dict, "Y方向偏移", out double yOffset))
                return false;
            plan = new GearPlan
            {
                Diameter = diameter,
                Width = width,
                Distance = distance,
                Y = yOffset,
                Face = face,
                Data = new object[] { diameter, width, distance, yOffset, face }
            };
            return true;
        }

        private static bool GearGraphicDiffers(DrawGear graphic, GearPlan plan)
        {
            return graphic.cPolygonType != PolygonType.Gear
                || graphic.BaseOuterDiameter != plan.Diameter
                || graphic.BaseWidth != plan.Width
                || graphic.BaseOffsetX != plan.Distance
                || graphic.BaseOffsetY != plan.Y
                || graphic.BaseFace != plan.Face;
        }
    }
}
