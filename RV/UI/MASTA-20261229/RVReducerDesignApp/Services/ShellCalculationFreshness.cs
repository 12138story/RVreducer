using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace RVReducerDesignApp
{
    public enum ShellCalculationFreshnessState
    {
        Unconfirmed,
        Calculated,
        Stale,
        Failed
    }

    /// <summary>
    /// M2-E2 / M3-R2：按 E1 路由的 MemberPages 发现真实可编辑输入条目，解析其绑定到的 mDataStorageDict
    /// CTANDouble（按对象引用去重）并保存输入快照指纹；同时保留成员页全部输出版 CTANDouble 的结果快照。
    /// 仅输入值实际变化时增加会话内参数版本并标记旧结果过期；原生计算期间的回写不触发过期也不增加版本；
    /// 计算外已确认结果被直接改动时标记结果已修改/过期但保持参数版本；导入/初始重置为历史未确认。
    /// 不修改模型、保存格式、计算逻辑或原始绑定。
    /// </summary>
    public sealed class ShellCalculationFreshness : IDisposable
    {
        public const string UnconfirmedText = "历史结果未确认";
        public const string CalculatedText = "本次计算已更新（不代表校核通过）";
        public const string StaleText = "参数已变更、结果待重新计算";
        public const string ResultModifiedText = "结果已修改、待重新计算";
        public const string FailedText = "计算未完成（失败）";
        public const string InputInvalidText = "输入待修正";
        public const string ParameterVersionToolTip =
            "“会话内参数修订”只统计本窗口会话内输入参数的实际变更次数（打开或导入后从 v1 开始），不是工程文件版本；"
            + "“结果对应修订”表示当前结果显示所基于的会话内参数修订，未成功计算时显示未确认或无。"
            + "工程文件版本请以项目库/保存记录为准。";

        private enum ResultProvenance
        {
            Historical,
            SessionSuccess,
            SessionDiagnostic
        }

        private sealed class ScopeTracker
        {
            public ScopeTracker(ShellCalculationRoute route)
            {
                Route = route;
                Kind = route.Kind;
                ScopeName = route.ScopeName;
                MemberPages = route.MemberPages.Where(page => page != null).ToList();
            }

            public ShellCalculationRoute Route { get; }
            public ShellCalculationRouteKind Kind { get; }
            public string ScopeName { get; }
            public IReadOnlyList<CTANBasicContentPageObj> MemberPages { get; }
            public List<CTANDouble> InputObjects { get; set; } = new();
            public HashSet<CTANDouble> InputSet { get; set; } = new(ReferenceEqualityComparer.Instance);
            public Dictionary<CTANDouble, double> InputSnapshot { get; set; } = new(ReferenceEqualityComparer.Instance);
            public List<CTANDouble> OutputObjects { get; set; } = new();
            public Dictionary<CTANDouble, double> OutputSnapshot { get; set; } = new(ReferenceEqualityComparer.Instance);
            public int ParameterVersion { get; set; } = 1;
            public int? ResultParameterVersion { get; set; }
            public DateTime? LastSuccessTime { get; set; }
            public bool HasSessionResult { get; set; }
            public ResultProvenance Provenance { get; set; } = ResultProvenance.Historical;
            public bool ResultModified { get; set; }
            public bool InputChangedSinceResult { get; set; }
            public ShellCalculationFreshnessState State { get; set; } = ShellCalculationFreshnessState.Unconfirmed;
            public string FailureMessage { get; set; } = string.Empty;
            public bool IsCalculating { get; set; }
            public string ModelFingerprint { get; set; } = string.Empty;
            public bool HasModelFingerprint { get; set; }
        }

        private readonly CTANRVSet mRvSet;
        private readonly DependencyPropertyDescriptor? mValueDescriptor;
        private readonly Dictionary<ShellCalculationRouteKind, ScopeTracker> mScopes = new();
        private readonly Dictionary<CTANDouble, List<ScopeTracker>> mObjectScopes = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<CTANDouble> mSubscribed = new(ReferenceEqualityComparer.Instance);
        private readonly ConditionalWeakTable<object, StrongBox<int>> mObjectIds = new();
        private int mNextObjectId;
        private bool mSuppressTracking;
        private bool mDisposed;

        public event EventHandler? Changed;
        public bool IsImporting => mSuppressTracking;

        public ShellCalculationFreshness(CTANRVSet rvSet)
        {
            mRvSet = rvSet ?? throw new ArgumentNullException(nameof(rvSet));
            mValueDescriptor = DependencyPropertyDescriptor.FromProperty(CTANDouble.ValueProperty, typeof(CTANDouble));

            AddScopeFromPage(rvSet);
            AddScopeFromPage(rvSet.mInvGearPair);
            AddScopeFromPage(rvSet.mCycloidGearPair);
            AddScopeFromPage(rvSet.mCrankShaftSystem);

            RebuildTracking();
        }

        private void AddScopeFromPage(CTANBasicContentPageObj? pageObject)
        {
            if (pageObject == null)
                return;
            ShellCalculationRoute route = ShellCalculationRoutes.Resolve(mRvSet, pageObject);
            if (route.Kind != ShellCalculationRouteKind.Whole
                && route.Kind != ShellCalculationRouteKind.GearPair
                && route.Kind != ShellCalculationRouteKind.CycloidPair
                && route.Kind != ShellCalculationRouteKind.CrankShaftSystem)
            {
                return;
            }
            if (!mScopes.ContainsKey(route.Kind))
                mScopes[route.Kind] = new ScopeTracker(route);
        }

        private ScopeTracker? GetScope(ShellCalculationRouteKind kind)
        {
            return mScopes.TryGetValue(kind, out ScopeTracker? scope) ? scope : null;
        }

        private void RebuildTracking()
        {
            SynchronizeCrankShaftGraphics();
            foreach (ScopeTracker scope in mScopes.Values)
            {
                scope.InputObjects = DiscoverInputObjects(scope);
                scope.InputSet = new HashSet<CTANDouble>(scope.InputObjects, ReferenceEqualityComparer.Instance);
                scope.OutputObjects = DiscoverOutputObjects(scope, scope.InputSet);
                scope.InputSnapshot = SnapshotDoubleValues(scope.InputObjects);
                scope.OutputSnapshot = SnapshotDoubleValues(scope.OutputObjects);
                scope.ParameterVersion = 1;
                scope.ResultParameterVersion = null;
                scope.LastSuccessTime = null;
                scope.HasSessionResult = false;
                scope.Provenance = ResultProvenance.Historical;
                scope.ResultModified = false;
                scope.InputChangedSinceResult = false;
                scope.State = ShellCalculationFreshnessState.Unconfirmed;
                scope.FailureMessage = string.Empty;
                scope.IsCalculating = false;
                if (scope.Kind == ShellCalculationRouteKind.CrankShaftSystem)
                {
                    scope.ModelFingerprint = ComputeCrankShaftFingerprint();
                    scope.HasModelFingerprint = true;
                }
                else
                {
                    scope.ModelFingerprint = string.Empty;
                    scope.HasModelFingerprint = false;
                }
            }

            RebuildObjectIndexAndSubscriptions();
        }

        private static Dictionary<CTANDouble, double> SnapshotDoubleValues(IEnumerable<CTANDouble> values)
        {
            var snapshot = new Dictionary<CTANDouble, double>(ReferenceEqualityComparer.Instance);
            foreach (CTANDouble value in values)
            {
                if (value != null)
                    snapshot[value] = value.Value;
            }
            return snapshot;
        }

        private void RebuildObjectIndexAndSubscriptions()
        {
            mObjectScopes.Clear();
            var activeObjects = new HashSet<CTANDouble>(ReferenceEqualityComparer.Instance);
            foreach (ScopeTracker scope in mScopes.Values)
            {
                foreach (CTANDouble input in scope.InputObjects)
                {
                    if (input == null)
                        continue;
                    activeObjects.Add(input);
                    IndexObjectScope(input, scope);
                }
                foreach (CTANDouble output in scope.OutputObjects)
                {
                    if (output == null)
                        continue;
                    activeObjects.Add(output);
                    IndexObjectScope(output, scope);
                }
            }

            if (mValueDescriptor != null)
            {
                foreach (CTANDouble value in activeObjects)
                {
                    if (mSubscribed.Add(value))
                        mValueDescriptor.AddValueChanged(value, OnTrackedValueChanged);
                }
                foreach (CTANDouble stale in mSubscribed.Where(value => !activeObjects.Contains(value)).ToList())
                {
                    mValueDescriptor.RemoveValueChanged(stale, OnTrackedValueChanged);
                    mSubscribed.Remove(stale);
                }
            }
        }

        private void IndexObjectScope(CTANDouble trackedObject, ScopeTracker scope)
        {
            if (!mObjectScopes.TryGetValue(trackedObject, out List<ScopeTracker>? list))
            {
                list = new List<ScopeTracker>();
                mObjectScopes[trackedObject] = list;
            }
            if (!list.Contains(scope))
                list.Add(scope);
        }

        private List<CTANDouble> DiscoverOutputObjects(ScopeTracker scope, HashSet<CTANDouble> inputSet)
        {
            if (scope.Kind == ShellCalculationRouteKind.CrankShaftSystem)
                return DiscoverCrankShaftOutputObjects(scope, inputSet);
            return DiscoverMemberOutputObjects(scope, inputSet);
        }

        private static List<CTANDouble> DiscoverMemberOutputObjects(ScopeTracker scope, HashSet<CTANDouble> inputSet)
        {
            var seen = new HashSet<CTANDouble>(ReferenceEqualityComparer.Instance);
            var result = new List<CTANDouble>();
            foreach (CTANBasicContentPageObj page in scope.MemberPages)
            {
                if (page?.mDataStorageDict == null)
                    continue;
                foreach (KeyValuePair<string, CTANDouble> pair in page.mDataStorageDict)
                {
                    CTANDouble? value = pair.Value;
                    if (value == null || inputSet.Contains(value))
                        continue;
                    if (seen.Add(value))
                        result.Add(value);
                }
            }
            return result;
        }

        private void OnTrackedValueChanged(object? sender, EventArgs e)
        {
            if (mDisposed || mSuppressTracking || sender is not CTANDouble changed)
                return;
            if (!mObjectScopes.TryGetValue(changed, out List<ScopeTracker>? scopes))
                return;

            bool stateChanged = false;
            foreach (ScopeTracker scope in scopes.ToList())
            {
                if (scope.IsCalculating)
                    continue;
                if (scope.InputSet.Contains(changed))
                {
                    if (scope.Kind == ShellCalculationRouteKind.CrankShaftSystem)
                    {
                        if (RefreshCrankShaftScope(scope, raiseChanged: false))
                            stateChanged = true;
                    }
                    else if (RefreshInputVersion(scope))
                    {
                        stateChanged = true;
                    }
                    continue;
                }
                if (RefreshOutputIntegrity(scope, changed))
                    stateChanged = true;
            }
            if (stateChanged)
                RaiseChanged();
        }

        public void BeginCalculation(ShellCalculationRoute route)
        {
            ScopeTracker? scope = GetScope(route.Kind);
            if (scope == null)
                return;
            EnsureCrankFingerprintSynced(scope);
            scope.IsCalculating = true;
            scope.FailureMessage = string.Empty;
        }

        public void CompleteCalculationSuccess(ShellCalculationRoute route)
        {
            ScopeTracker? scope = GetScope(route.Kind);
            if (scope == null)
                return;
            RefreshInputVersion(scope);
            scope.IsCalculating = false;
            scope.State = ShellCalculationFreshnessState.Calculated;
            scope.FailureMessage = string.Empty;
            scope.ResultParameterVersion = scope.ParameterVersion;
            scope.LastSuccessTime = DateTime.Now;
            scope.HasSessionResult = true;
            scope.Provenance = ResultProvenance.SessionSuccess;
            scope.ResultModified = false;
            scope.InputChangedSinceResult = false;
            CaptureOutputSnapshot(scope);
            if (scope.Kind == ShellCalculationRouteKind.CrankShaftSystem)
            {
                SynchronizeCrankShaftGraphics();
                scope.ModelFingerprint = ComputeCrankShaftFingerprint();
                scope.HasModelFingerprint = true;
            }
            RaiseChanged();
        }

        public void CompleteCalculationFailure(
            ShellCalculationRoute route,
            string message,
            bool diagnosticOutputReturned = false)
        {
            ScopeTracker? scope = GetScope(route.Kind);
            if (scope == null)
                return;
            RefreshInputVersion(scope);
            scope.IsCalculating = false;
            scope.State = ShellCalculationFreshnessState.Failed;
            scope.FailureMessage = message ?? string.Empty;
            // 失败调用不产生有效结果版本或成功时间；历史/导入或先前会话语义按是否实际返回本次诊断输出区分。
            scope.ResultParameterVersion = null;
            scope.LastSuccessTime = null;
            scope.HasSessionResult = false;
            scope.ResultModified = false;
            if (diagnosticOutputReturned)
            {
                scope.Provenance = ResultProvenance.SessionDiagnostic;
                scope.InputChangedSinceResult = false;
                CaptureOutputSnapshot(scope);
            }
            RaiseChanged();
        }

        public void BeginImport()
        {
            mSuppressTracking = true;
            foreach (ScopeTracker scope in mScopes.Values)
            {
                scope.IsCalculating = false;
                scope.State = ShellCalculationFreshnessState.Unconfirmed;
                scope.FailureMessage = string.Empty;
            }
        }

        public void EndImport()
        {
            mSuppressTracking = false;
            RebuildTracking();
            RaiseChanged();
        }

        private static void CaptureOutputSnapshot(ScopeTracker scope)
        {
            var snapshot = new Dictionary<CTANDouble, double>(ReferenceEqualityComparer.Instance);
            foreach (CTANDouble output in scope.OutputObjects)
            {
                if (output != null)
                    snapshot[output] = output.Value;
            }
            scope.OutputSnapshot = snapshot;
        }

        private static bool RefreshOutputIntegrity(ScopeTracker scope, CTANDouble changed)
        {
            if (!scope.OutputSnapshot.TryGetValue(changed, out double oldValue)
                || changed.Value.Equals(oldValue))
            {
                return false;
            }

            scope.OutputSnapshot[changed] = changed.Value;
            // 输入变更引发的联动输出更新不覆盖“参数已变更”的语义；已确认结果被直接改动则明确提示结果已修改。
            if (scope.State == ShellCalculationFreshnessState.Stale
                && scope.InputChangedSinceResult
                && !scope.ResultModified)
            {
                return false;
            }

            bool stateChanged = false;
            if (!scope.ResultModified)
            {
                scope.ResultModified = true;
                stateChanged = true;
            }
            if (scope.State != ShellCalculationFreshnessState.Stale)
            {
                scope.State = ShellCalculationFreshnessState.Stale;
                scope.FailureMessage = string.Empty;
                stateChanged = true;
            }
            return stateChanged;
        }

        private List<CTANDouble> DiscoverInputObjects(ScopeTracker scope)
        {
            if (scope.Kind == ShellCalculationRouteKind.CrankShaftSystem)
                return DiscoverCrankShaftInputObjects();
            return DiscoverControlInputObjects(scope);
        }

        private List<CTANDouble> DiscoverControlInputObjects(ScopeTracker scope)
        {
            var seen = new HashSet<CTANDouble>(ReferenceEqualityComparer.Instance);
            var result = new List<CTANDouble>();
            foreach (CTANBasicContentPageObj page in scope.MemberPages)
            {
                if (page == null)
                    continue;
                try
                {
                    string displayName = ShellNavigationCatalog.GetDisplayName(mRvSet, page);
                    IReadOnlyList<ShellParameterEntry> entries = ShellParameterDiscovery.Discover(page, displayName);
                    foreach (ShellParameterEntry entry in entries)
                    {
                        try
                        {
                            if (!TryResolveInputDouble(entry, out CTANDouble? input) || input == null)
                                continue;
                            if (seen.Add(input))
                                result.Add(input);
                        }
                        catch
                        {
                            // 单个控件绑定异常不应破坏其它真实输入条目的版本跟踪。
                        }
                    }
                }
                catch
                {
                    // 单个页面发现异常不应破坏其它页面真实输入条目的版本跟踪。
                }
            }
            return result;
        }

        private static void AddCrankKey(
            CTANBasicContentPageObj? page,
            string key,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (page?.mDataStorageDict == null || string.IsNullOrEmpty(key))
                return;
            if (page.mDataStorageDict.TryGetValue(key, out CTANDouble? value)
                && value != null
                && seen.Add(value))
            {
                result.Add(value);
            }
        }

        private static void AddCrankKeys(
            CTANBasicContentPageObj? page,
            string[]? keys,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (keys == null)
                return;
            foreach (string key in keys)
                AddCrankKey(page, key, seen, result);
        }

        private static void AddCrankPairKeys(
            CTANBasicContentPageObj? page,
            string[]? pairs,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (pairs == null)
                return;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                AddCrankKey(page, pairs[i], seen, result);
        }

        private static readonly string[] sCrankGearExtraInputKeys = new[]
        {
            "轮齿是否反向弯折", "齿坯类型", "轴承间距偏移量"
        };

        private static readonly string[] sCrankBearingInputKeys = new[]
        {
            "轴承类型",
            "基本额定动载荷Cr", "基本额定静载荷C0r",
            "计算系数e", "计算系数Y", "计算系数Y0",
            "轴承定位面", "轴承定位面距基准面距离",
            "轴承作用点对应面类型", "作用点距离左端面距离a", "轴承朝向",
            "轴承宽度B", "轴承宽度T", "轴承宽度Bc", "轴承宽度C",
            "轴承内径d", "轴承内径Fw", "轴承外径D", "轴承外径Ew",
            "接触角", "Y方向偏移"
        };

        private static readonly string[] sCrankBearingCommonInputKeys = new[]
        {
            "轴承类型",
            "基本额定动载荷Cr", "基本额定静载荷C0r",
            "轴承定位面", "轴承定位面距基准面距离",
            "轴承作用点对应面类型", "Y方向偏移"
        };

        private static readonly string[] sCrankBearingTaperedInputKeys = new[]
        {
            "计算系数e", "计算系数Y", "计算系数Y0",
            "作用点距离左端面距离a", "轴承朝向",
            "轴承宽度B", "轴承宽度T", "轴承宽度C",
            "轴承内径d", "轴承外径D"
        };

        private static readonly string[] sCrankBearingDeepGrooveInputKeys = new[]
        {
            "轴承宽度B", "轴承内径d", "轴承外径D"
        };

        private static readonly string[] sCrankBearingNeedleInputKeys = new[]
        {
            "轴承宽度Bc", "轴承内径Fw", "轴承外径Ew"
        };

        private static readonly string[] sCrankBearingAngularInputKeys = new[]
        {
            "轴承宽度B", "轴承内径d", "轴承外径D", "接触角"
        };

        private static readonly string[] sCrankBearingCommonFieldLabels = new[]
        {
            "轴承类型",
            "基本额定动载荷Cr", "基本额定静载荷C0r",
            "转速", "径向力", "轴向力", "预期寿命",
            "轴承定位面", "轴承定位面距基准面距离",
            "轴承作用点对应面类型", "Y方向偏移"
        };

        private static readonly string[] sCrankBearingTaperedFieldLabels = new[]
        {
            "计算系数e", "计算系数Y", "计算系数Y0",
            "作用点距离左端面距离a", "轴承朝向",
            "轴承宽度B", "轴承宽度T", "轴承宽度C",
            "轴承内径d", "轴承外径D"
        };

        private static readonly string[] sCrankBearingDeepGrooveFieldLabels = new[]
        {
            "轴承宽度B", "轴承内径d", "轴承外径D"
        };

        private static readonly string[] sCrankBearingNeedleFieldLabels = new[]
        {
            "轴承宽度Bc", "轴承内径Fw", "轴承外径Ew"
        };

        private static readonly string[] sCrankBearingAngularFieldLabels = new[]
        {
            "轴承宽度B", "轴承内径d", "轴承外径D", "接触角"
        };

        private static readonly string[] sCrankAxisAssembleKeys = new[]
        {
            "定位面", "定位面距基准面距离", "Y方向偏移"
        };

        private static readonly string[] sCrankRootInputKeys = new[]
        {
            "减速器输出部件", "减速器输出力矩", "减速器输出转速",
            "太阳轮齿数", "行星轮齿数", "摆线轮齿数", "针轮齿数"
        };

        private static readonly string[] sCrankTorqueInputKeys = new[]
        {
            "扭矩", "转速", "预期寿命"
        };

        private static void AddCrankGearInputs(
            CTANInvGear? gear,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (gear == null)
                return;
            AddCrankPairKeys(gear, CTANInvGear.mGeometryParaText, seen, result);
            AddCrankPairKeys(gear, CTANInvGear.mOtherGeometryParaText, seen, result);
            AddCrankPairKeys(gear, CTANInvGear.mMaterialParaText, seen, result);
            AddCrankPairKeys(gear, CTANInvGear.mManufactureParaText, seen, result);
            AddCrankPairKeys(gear, CTANInvGear.mApplicationParaText, seen, result);
            AddCrankPairKeys(gear, CTANInvGear.mTolerenceParaText, seen, result);
            AddCrankPairKeys(gear, CTANInvGear.mAssembleParaText, seen, result);
            AddCrankKeys(gear, sCrankGearExtraInputKeys, seen, result);
        }

        private static void AddCrankBearingInputs(
            CTANBearing? bearing,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (bearing == null)
                return;
            AddCrankKeys(bearing, sCrankBearingCommonInputKeys, seen, result);
            int bearingType = ReadCrankBearingType(bearing);
            if (bearingType == CTANBearing.DeepGrooveBallBearing)
            {
                AddCrankKeys(bearing, sCrankBearingDeepGrooveInputKeys, seen, result);
            }
            else if (bearingType == CTANBearing.NeedleBearing)
            {
                AddCrankKeys(bearing, sCrankBearingNeedleInputKeys, seen, result);
            }
            else if (bearingType == CTANBearing.TaperedRollerBearing)
            {
                AddCrankKeys(bearing, sCrankBearingTaperedInputKeys, seen, result);
            }
            else if (bearingType == CTANBearing.AngularContactBallBearing)
            {
                AddCrankKeys(bearing, sCrankBearingAngularInputKeys, seen, result);
            }
            else
            {
                // 自定义/未知类型保留其它真实字段，但非圆锥朝向不是有效输入。
                foreach (string key in sCrankBearingInputKeys)
                {
                    if (string.Equals(key, "轴承朝向", StringComparison.Ordinal))
                        continue;
                    AddCrankKey(bearing, key, seen, result);
                }
            }
        }

        private static int ReadCrankBearingType(CTANBearing? bearing)
        {
            if (bearing?.mDataStorageDict == null)
                return int.MinValue;
            if (!bearing.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? typeValue)
                || typeValue == null)
            {
                return int.MinValue;
            }
            double raw = typeValue.Value;
            if (!double.IsFinite(raw))
                return int.MinValue;
            double rounded = Math.Round(raw);
            if (Math.Abs(raw - rounded) > 1e-6
                || rounded < int.MinValue
                || rounded > int.MaxValue)
            {
                return int.MinValue;
            }
            return (int)rounded;
        }

        private static bool ContainsCrankFieldLabel(string[] labels, string label)
        {
            foreach (string candidate in labels)
            {
                if (string.Equals(candidate, label, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool IsCrankBearingFieldLabelEffective(int bearingType, string label)
        {
            if (string.IsNullOrEmpty(label))
                return true;
            // 轴承朝向仅对圆锥滚子支承参与真实计算；非圆锥隐藏/未选择值不得阻塞或计入修订。
            if (string.Equals(label, "轴承朝向", StringComparison.Ordinal))
                return bearingType == CTANBearing.TaperedRollerBearing;
            if (ContainsCrankFieldLabel(sCrankBearingCommonFieldLabels, label))
                return true;
            if (bearingType == CTANBearing.DeepGrooveBallBearing)
                return ContainsCrankFieldLabel(sCrankBearingDeepGrooveFieldLabels, label);
            if (bearingType == CTANBearing.NeedleBearing)
                return ContainsCrankFieldLabel(sCrankBearingNeedleFieldLabels, label);
            if (bearingType == CTANBearing.TaperedRollerBearing)
                return ContainsCrankFieldLabel(sCrankBearingTaperedFieldLabels, label);
            if (bearingType == CTANBearing.AngularContactBallBearing)
                return ContainsCrankFieldLabel(sCrankBearingAngularFieldLabels, label);
            return true;
        }

        private static bool IsCrankShaftInputEntryEffective(ShellParameterEntry entry)
        {
            if (entry?.PageObject is not CTANBearing bearing)
                return true;
            if (bearing.IsShaftReserve && bearing.CanvasGraphic == null)
                return false;
            int bearingType = ReadCrankBearingType(bearing);
            return IsCrankBearingFieldLabelEffective(bearingType, entry.Label ?? string.Empty);
        }

        private static void AddCrankCycloidPinionInputs(
            CTANCycloidPinion? pinion,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (pinion == null)
                return;
            AddCrankPairKeys(pinion, CTANCycloidPinion.mInputParaText, seen, result);
            AddCrankPairKeys(pinion, CTANCycloidPinion.mNeedOtherParaText, seen, result);
            AddCrankKeys(pinion, sCrankAxisAssembleKeys, seen, result);
        }

        /// <summary>
        /// 曲轴系真实原生输入所读取的原 CTANDouble：总体输入、渐开线齿轮副/载荷、
        /// 摆线针轮副（含安装/定位参数）、曲轴系轴承与动态部件页的原对象引用。
        /// 仅用于版本与订阅，不写入模型、不改计算公式。
        /// </summary>
        private List<CTANDouble> DiscoverCrankShaftInputObjects()
        {
            var seen = new HashSet<CTANDouble>(ReferenceEqualityComparer.Instance);
            var result = new List<CTANDouble>();

            AddCrankKeys(mRvSet, sCrankRootInputKeys, seen, result);

            CTANInvGearPair? gearPair = mRvSet.mInvGearPair;
            if (gearPair != null)
            {
                if (gearPair.mGears != null)
                {
                    foreach (CTANInvGear gear in gearPair.mGears)
                        AddCrankGearInputs(gear, seen, result);
                }
                AddCrankKeys(gearPair.mTorque, sCrankTorqueInputKeys, seen, result);
            }

            CTANCycloidGearPair? cycloidPair = mRvSet.mCycloidGearPair;
            if (cycloidPair != null)
            {
                if (cycloidPair.mGear != null)
                {
                    AddCrankPairKeys(cycloidPair.mGear, CTANCycloidGear.mInputParaText, seen, result);
                    AddCrankKeys(cycloidPair.mGear, sCrankAxisAssembleKeys, seen, result);
                }
                if (cycloidPair.mCycloidPinionList != null)
                {
                    foreach (CTANCycloidPinion pinion in cycloidPair.mCycloidPinionList)
                        AddCrankCycloidPinionInputs(pinion, seen, result);
                }
                if (cycloidPair.mSlewingBearingList != null)
                {
                    foreach (CTANSlewingBearing bearing in cycloidPair.mSlewingBearingList)
                        AddCrankBearingInputs(bearing, seen, result);
                }
            }

            CTANCrankShaftSystem? system = mRvSet.mCrankShaftSystem;
            if (system != null)
            {
                foreach (CTANBearing bearing in system.ActiveShaftSupports())
                    AddCrankBearingInputs(bearing, seen, result);
                if (system.mCrankShaftSystemCycloidPinionList != null)
                {
                    foreach (CTANCycloidPinion pinion in system.mCrankShaftSystemCycloidPinionList)
                        AddCrankCycloidPinionInputs(pinion, seen, result);
                }
                if (system.mCrankShaftSystemSlewingBearingList != null)
                {
                    foreach (CTANSlewingBearing bearing in system.mCrankShaftSystemSlewingBearingList)
                        AddCrankBearingInputs(bearing, seen, result);
                }
                if (system.mCrankShaftSystemGearList != null)
                {
                    foreach (CTANInvGear gear in system.mCrankShaftSystemGearList)
                        AddCrankGearInputs(gear, seen, result);
                }
            }
            return result;
        }

        private static void AddCrankOutputKey(
            CTANBasicContentPageObj? page,
            string key,
            HashSet<CTANDouble> inputSet,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (page?.mDataStorageDict == null || string.IsNullOrEmpty(key))
                return;
            if (!page.mDataStorageDict.TryGetValue(key, out CTANDouble? value) || value == null)
                return;
            if (inputSet.Contains(value) || !seen.Add(value))
                return;
            result.Add(value);
        }

        private static void AddCrankOutputPairs(
            CTANBasicContentPageObj? page,
            string[]? pairs,
            HashSet<CTANDouble> inputSet,
            HashSet<CTANDouble> seen,
            List<CTANDouble> result)
        {
            if (pairs == null)
                return;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                AddCrankOutputKey(page, pairs[i], inputSet, seen, result);
        }

        /// <summary>
        /// 曲轴系计算涉及的显示输出对象（总体/副/曲轴系结果表中的 CTANDouble），
        /// 用于计算外结果篡改完整性检查；不把无关隐藏参数误判为输出。
        /// </summary>
        private List<CTANDouble> DiscoverCrankShaftOutputObjects(ScopeTracker scope, HashSet<CTANDouble> inputSet)
        {
            _ = scope;
            var seen = new HashSet<CTANDouble>(ReferenceEqualityComparer.Instance);
            var result = new List<CTANDouble>();

            AddCrankOutputKey(mRvSet, "太阳轮力矩", inputSet, seen, result);
            AddCrankOutputKey(mRvSet, "太阳轮转速", inputSet, seen, result);
            AddCrankOutputKey(mRvSet, "摆线轮力矩", inputSet, seen, result);
            AddCrankOutputKey(mRvSet, "摆线轮转速", inputSet, seen, result);

            CTANInvGearPair? gearPair = mRvSet.mInvGearPair;
            if (gearPair?.mGears != null)
            {
                foreach (CTANInvGear gear in gearPair.mGears)
                    AddCrankOutputPairs(gear, CTANInvGear.mOutPutHeadName, inputSet, seen, result);
            }

            CTANCycloidGearPair? cycloidPair = mRvSet.mCycloidGearPair;
            AddCrankOutputPairs(cycloidPair, CTANCycloidGearPair.mOutPutHeadName, inputSet, seen, result);

            CTANCrankShaftSystem? system = mRvSet.mCrankShaftSystem;
            AddCrankOutputKey(system, "轴直径", inputSet, seen, result);
            AddCrankOutputKey(system, "轴长度", inputSet, seen, result);
            return result;
        }

        private int GetObjectId(object? value)
        {
            if (value == null)
                return 0;
            if (!mObjectIds.TryGetValue(value, out StrongBox<int> box))
            {
                box = new StrongBox<int>(++mNextObjectId);
                mObjectIds.Add(value, box);
            }
            return box.Value;
        }

        private static void AppendFingerprintDouble(StringBuilder sb, double value)
        {
            sb.Append(',');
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

        private static void AppendFingerprintText(StringBuilder sb, string? text)
        {
            sb.Append('|');
            if (text == null)
            {
                sb.Append("null");
                return;
            }
            sb.Append(text.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(text);
        }

        private static void AppendCrankAxisFingerprint(StringBuilder sb, DrawAxisDimension? section)
        {
            if (section == null)
            {
                sb.Append("|null");
                return;
            }
            sb.Append("|a");
            AppendFingerprintDouble(sb, section.BaseWidth);
            AppendFingerprintDouble(sb, section.BaseInnerDiameter);
            AppendFingerprintDouble(sb, section.BaseOuterDiameter);
            sb.Append(section.IsInnerTapered ? "|ti1" : "|ti0");
            if (section.IsInnerTapered)
            {
                AppendFingerprintDouble(sb, section.SmallEndInnerDiameter);
                sb.Append(section.IsDirectionInnerLChecked ? "|il1" : "|il0");
                sb.Append(section.IsDirectionInnerRChecked ? "|ir1" : "|ir0");
            }
            sb.Append(section.IsOuterTapered ? "|to1" : "|to0");
            if (section.IsOuterTapered)
            {
                AppendFingerprintDouble(sb, section.SmallEndOuterDiameter);
                sb.Append(section.IsDirectionOuterLChecked ? "|ol1" : "|ol0");
                sb.Append(section.IsDirectionOuterRChecked ? "|or1" : "|or0");
            }
            sb.Append(section.IsPeccentricshaft ? "|pe1" : "|pe0");
            if (section.IsPeccentricshaft)
            {
                AppendFingerprintDouble(sb, section.EccentricDiameter);
                AppendFingerprintDouble(sb, section.Phase);
            }
            sb.Append("|st").Append(section.SectionType.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendCrankShaftComponentFingerprint(StringBuilder sb, Shaft? shaft)
        {
            List<DrawGear>? gears = shaft?.Gears;
            sb.Append("|gears");
            if (gears == null)
            {
                sb.Append(":null");
            }
            else
            {
                sb.Append(':').Append(gears.Count.ToString(CultureInfo.InvariantCulture));
                foreach (DrawGear gear in gears)
                {
                    if (gear == null)
                    {
                        sb.Append("|gnull");
                        continue;
                    }
                    sb.Append("|g");
                    AppendFingerprintDouble(sb, gear.BaseInnerDiameter);
                    AppendFingerprintDouble(sb, gear.BaseOuterDiameter);
                    AppendFingerprintDouble(sb, gear.BaseWidth);
                    AppendFingerprintDouble(sb, gear.BaseOffsetX);
                    AppendFingerprintDouble(sb, gear.BaseOffsetY);
                    sb.Append("|f").Append(gear.BaseFace.ToString(CultureInfo.InvariantCulture));
                }
            }

            List<DrawCycloidWheel>? wheels = shaft?.CycloidWheels;
            sb.Append("|wheels");
            if (wheels == null)
            {
                sb.Append(":null");
            }
            else
            {
                sb.Append(':').Append(wheels.Count.ToString(CultureInfo.InvariantCulture));
                foreach (DrawCycloidWheel wheel in wheels)
                {
                    if (wheel == null)
                    {
                        sb.Append("|wnull");
                        continue;
                    }
                    sb.Append("|w");
                    AppendFingerprintDouble(sb, wheel.BaseInnerDiameter);
                    AppendFingerprintDouble(sb, wheel.BaseOuterDiameter);
                    AppendFingerprintDouble(sb, wheel.BaseWidth);
                    AppendFingerprintDouble(sb, wheel.BaseOffsetX);
                    AppendFingerprintDouble(sb, wheel.BaseOffsetY);
                    AppendFingerprintDouble(sb, wheel.YDirectionOffset);
                    AppendFingerprintDouble(sb, wheel.RootRadius);
                    AppendFingerprintDouble(sb, wheel.TipRadius);
                    sb.Append("|f").Append(wheel.BaseFace.ToString(CultureInfo.InvariantCulture));
                }
            }

            List<DrawBearing>? bearings = shaft?.Bearings;
            sb.Append("|bearings");
            if (bearings == null)
            {
                sb.Append(":null");
            }
            else
            {
                sb.Append(':').Append(bearings.Count.ToString(CultureInfo.InvariantCulture));
                foreach (DrawBearing bearing in bearings)
                {
                    if (bearing == null)
                    {
                        sb.Append("|bnull");
                        continue;
                    }
                    sb.Append("|b");
                    AppendFingerprintText(sb, bearing.BearingType);
                    AppendFingerprintDouble(sb, bearing.BaseInnerDiameter);
                    AppendFingerprintDouble(sb, bearing.BaseOuterDiameter);
                    AppendFingerprintDouble(sb, bearing.BaseWidth);
                    AppendFingerprintDouble(sb, bearing.BaseOffsetX);
                    AppendFingerprintDouble(sb, bearing.BaseOffsetY);
                    AppendFingerprintDouble(sb, bearing.YDirectionOffset);
                    AppendFingerprintDouble(sb, bearing.TaperedRollerT);
                    AppendFingerprintDouble(sb, bearing.TaperedRollerB);
                    AppendFingerprintDouble(sb, bearing.TaperedRollerC);
                    AppendFingerprintDouble(sb, bearing.ContactAngle);
                    sb.Append(bearing.BearingIsTaper ? "|tp1" : "|tp0");
                    AppendFingerprintText(sb, bearing.BearingOrientation);
                    sb.Append("|f").Append(bearing.BaseFace.ToString(CultureInfo.InvariantCulture));
                    sb.Append("|fd").Append(bearing.TaperedRollerForceDirection.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        private static object? GetPageCanvasGraphic(CTANBasicContentPageObj? page)
        {
            return page switch
            {
                CTANBearing bearing => bearing.CanvasGraphic,
                CTANInvGear gear => gear.CanvasGraphic,
                CTANCycloidPinion pinion => pinion.CanvasGraphic,
                _ => null
            };
        }

        private static string GetCanvasGraphicSlot(object? graphic, Shaft? shaft)
        {
            if (graphic == null)
                return "none";
            if (shaft?.Bearings != null)
            {
                for (int i = 0; i < shaft.Bearings.Count; i++)
                {
                    if (ReferenceEquals(shaft.Bearings[i], graphic))
                        return "B" + i.ToString(CultureInfo.InvariantCulture);
                }
            }
            if (shaft?.Gears != null)
            {
                for (int i = 0; i < shaft.Gears.Count; i++)
                {
                    if (ReferenceEquals(shaft.Gears[i], graphic))
                        return "G" + i.ToString(CultureInfo.InvariantCulture);
                }
            }
            if (shaft?.CycloidWheels != null)
            {
                for (int i = 0; i < shaft.CycloidWheels.Count; i++)
                {
                    if (ReferenceEquals(shaft.CycloidWheels[i], graphic))
                        return "C" + i.ToString(CultureInfo.InvariantCulture);
                }
            }
            return "other";
        }

        private void AppendPageFingerprint(
            StringBuilder sb,
            string tag,
            CTANBasicContentPageObj? page,
            Shaft? shaft)
        {
            sb.Append('|').Append(tag).Append('=');
            if (page == null)
            {
                sb.Append("null");
                return;
            }
            sb.Append(GetObjectId(page).ToString(CultureInfo.InvariantCulture)).Append(':');
            sb.Append(GetObjectId(page.mDataStorageDict).ToString(CultureInfo.InvariantCulture)).Append(':');
            object? graphic = GetPageCanvasGraphic(page);
            sb.Append(GetObjectId(graphic).ToString(CultureInfo.InvariantCulture)).Append(':');
            sb.Append(GetCanvasGraphicSlot(graphic, shaft));
        }

        private void AppendPageListFingerprint(
            StringBuilder sb,
            string tag,
            IEnumerable<CTANBasicContentPageObj>? pages,
            Shaft? shaft)
        {
            sb.Append('|').Append(tag);
            if (pages == null)
            {
                sb.Append(":null");
                return;
            }
            int index = 0;
            foreach (CTANBasicContentPageObj page in pages)
            {
                AppendPageFingerprint(
                    sb,
                    tag + index.ToString(CultureInfo.InvariantCulture),
                    page,
                    shaft);
                index++;
            }
            sb.Append('|').Append(tag).Append("#=").Append(index.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// 曲轴真实计算相关的窄模型指纹：15 字段原始轴段（隐藏且未启用的潜在分支不参与有效几何）、
        /// 实际装配部件的位置/方向/几何、真实 Canvas 链接与部件列表；不包含绘制派生缓存或 UI 写入。
        /// </summary>
        private string ComputeCrankShaftFingerprint()
        {
            var sb = new StringBuilder(384);
            sb.Append("crank-shaft-v1");

            CTANCrankShaftSystem? system = mRvSet.mCrankShaftSystem;
            CTANCrankShaft? crank = system?.mCrankShaft;
            Shaft? shaft = crank?.mShaftDesignPage?.currentShaft;
            sb.Append("|sys=").Append(GetObjectId(system).ToString(CultureInfo.InvariantCulture));
            sb.Append("|crank=").Append(GetObjectId(crank).ToString(CultureInfo.InvariantCulture));
            sb.Append("|shaft=").Append(GetObjectId(shaft).ToString(CultureInfo.InvariantCulture));

            sb.Append("|direct");
            double[]? direct = crank?.mShaftDirect;
            if (direct == null)
            {
                sb.Append(":null");
            }
            else
            {
                foreach (double value in direct)
                    AppendFingerprintDouble(sb, value);
            }
            sb.Append("|mat");
            double[]? material = crank?.mShaftMat;
            if (material == null)
            {
                sb.Append(":null");
            }
            else
            {
                foreach (double value in material)
                    AppendFingerprintDouble(sb, value);
            }

            sb.Append("|orig");
            List<DrawAxisDimension>? sections = shaft?.OriginalAxisSections;
            if (sections == null)
            {
                sb.Append(":null");
            }
            else
            {
                sb.Append(':').Append(sections.Count.ToString(CultureInfo.InvariantCulture));
                foreach (DrawAxisDimension section in sections)
                    AppendCrankAxisFingerprint(sb, section);
            }

            AppendCrankShaftComponentFingerprint(sb, shaft);

            sb.Append("|pages");
            CTANInvGearPair? invPair = mRvSet.mInvGearPair;
            if (invPair != null)
            {
                sb.Append("|inv");
                if (invPair.mGears != null)
                {
                    for (int i = 0; i < invPair.mGears.Length; i++)
                        AppendPageFingerprint(sb, "ig" + i.ToString(CultureInfo.InvariantCulture), invPair.mGears[i], shaft);
                }
                AppendPageFingerprint(sb, "it", invPair.mTorque, shaft);
            }
            CTANCycloidGearPair? cycloidPair = mRvSet.mCycloidGearPair;
            if (cycloidPair != null)
            {
                sb.Append("|cyc");
                AppendPageFingerprint(sb, "cg", cycloidPair.mGear, shaft);
                if (cycloidPair.mCycloidPinionList != null)
                {
                    for (int i = 0; i < cycloidPair.mCycloidPinionList.Length; i++)
                        AppendPageFingerprint(sb, "cp" + i.ToString(CultureInfo.InvariantCulture), cycloidPair.mCycloidPinionList[i], shaft);
                }
                if (cycloidPair.mSlewingBearingList != null)
                {
                    for (int i = 0; i < cycloidPair.mSlewingBearingList.Length; i++)
                        AppendPageFingerprint(sb, "cs" + i.ToString(CultureInfo.InvariantCulture), cycloidPair.mSlewingBearingList[i], shaft);
                }
            }
            if (system != null)
            {
                List<CTANBearing> activeSupports = system.ActiveShaftSupports();
                sb.Append("|system");
                AppendPageListFingerprint(sb, "sb", activeSupports, shaft);
                AppendPageListFingerprint(sb, "sp", system.mCrankShaftSystemCycloidPinionList, shaft);
                AppendPageListFingerprint(sb, "ss", system.mCrankShaftSystemSlewingBearingList, shaft);
                AppendPageListFingerprint(sb, "sg", system.mCrankShaftSystemGearList, shaft);
                sb.Append("|bc=").Append(activeSupports.Count.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private void EnsureCrankFingerprintSynced(ScopeTracker scope)
        {
            if (mDisposed || mSuppressTracking || scope.Kind != ShellCalculationRouteKind.CrankShaftSystem)
                return;
            SynchronizeCrankShaftGraphics();
            if (!scope.HasModelFingerprint)
            {
                RefreshCrankShaftScope(scope, raiseChanged: false);
                return;
            }
            string fingerprint = ComputeCrankShaftFingerprint();
            if (!string.Equals(fingerprint, scope.ModelFingerprint, StringComparison.Ordinal))
                RefreshCrankShaftScope(scope, raiseChanged: false);
        }

        /// <summary>
        /// 供主窗口曲轴模型修改桥接调用：重新发现动态部件输入/订阅，仅推进曲轴系范围版本，
        /// 不重置总体/齿轮副/摆线针轮副的已确认状态。
        /// </summary>
        public bool SyncCrankShaftModel()
        {
            if (mDisposed)
                return false;
            ScopeTracker? scope = GetScope(ShellCalculationRouteKind.CrankShaftSystem);
            if (scope == null || mSuppressTracking || scope.IsCalculating)
                return false;
            return RefreshCrankShaftScope(scope, raiseChanged: true);
        }

        private bool RefreshCrankShaftScope(ScopeTracker scope, bool raiseChanged)
        {
            if (mDisposed || mSuppressTracking || scope.IsCalculating
                || scope.Kind != ShellCalculationRouteKind.CrankShaftSystem)
            {
                return false;
            }

            SynchronizeCrankShaftGraphics();
            string newFingerprint = ComputeCrankShaftFingerprint();
            List<CTANDouble> newInputs = DiscoverCrankShaftInputObjects();
            var newInputSet = new HashSet<CTANDouble>(newInputs, ReferenceEqualityComparer.Instance);
            List<CTANDouble> newOutputs = DiscoverCrankShaftOutputObjects(scope, newInputSet);
            var newOutputSet = new HashSet<CTANDouble>(newOutputs, ReferenceEqualityComparer.Instance);
            bool hasBaseline = scope.HasModelFingerprint;
            bool parameterChanged = hasBaseline
                && !string.Equals(newFingerprint, scope.ModelFingerprint, StringComparison.Ordinal);

            foreach (CTANDouble input in newInputs)
            {
                if (input == null)
                    continue;
                double value = input.Value;
                if (scope.InputSnapshot.TryGetValue(input, out double previous))
                {
                    if (!previous.Equals(value))
                    {
                        if (hasBaseline)
                            parameterChanged = true;
                        scope.InputSnapshot[input] = value;
                    }
                }
                else
                {
                    scope.InputSnapshot[input] = value;
                }
            }
            foreach (CTANDouble removed in scope.InputSnapshot.Keys
                         .Where(key => !newInputSet.Contains(key))
                         .ToList())
            {
                scope.InputSnapshot.Remove(removed);
            }

            bool outputChanged = false;
            foreach (CTANDouble output in newOutputs)
            {
                if (output == null)
                    continue;
                double value = output.Value;
                if (scope.OutputSnapshot.TryGetValue(output, out double previous))
                {
                    if (!previous.Equals(value))
                    {
                        if (hasBaseline)
                            outputChanged = true;
                        scope.OutputSnapshot[output] = value;
                    }
                }
                else
                {
                    scope.OutputSnapshot[output] = value;
                }
            }
            foreach (CTANDouble removed in scope.OutputSnapshot.Keys
                         .Where(key => !newOutputSet.Contains(key))
                         .ToList())
            {
                scope.OutputSnapshot.Remove(removed);
            }

            scope.InputObjects = newInputs;
            scope.InputSet = newInputSet;
            scope.OutputObjects = newOutputs;
            scope.ModelFingerprint = newFingerprint;
            scope.HasModelFingerprint = true;
            RebuildObjectIndexAndSubscriptions();

            bool changed = false;
            if (parameterChanged)
            {
                scope.ParameterVersion++;
                scope.InputChangedSinceResult = true;
                if (scope.State != ShellCalculationFreshnessState.Stale)
                {
                    scope.State = ShellCalculationFreshnessState.Stale;
                    scope.FailureMessage = string.Empty;
                }
                changed = true;
            }
            if (outputChanged)
            {
                if (!(scope.State == ShellCalculationFreshnessState.Stale
                      && scope.InputChangedSinceResult
                      && !scope.ResultModified))
                {
                    if (!scope.ResultModified)
                    {
                        scope.ResultModified = true;
                        changed = true;
                    }
                    if (scope.State != ShellCalculationFreshnessState.Stale)
                    {
                        scope.State = ShellCalculationFreshnessState.Stale;
                        scope.FailureMessage = string.Empty;
                        changed = true;
                    }
                }
            }
            if (changed && raiseChanged)
                RaiseChanged();
            return changed;
        }

        private void SynchronizeCrankShaftGraphics()
        {
            if (mDisposed || mSuppressTracking)
                return;
            ShaftAssemblyLinks.SynchronizeAssemblyGraphics(mRvSet);
        }

        private static bool TryResolveInputDouble(ShellParameterEntry entry, out CTANDouble? input)
        {
            input = null;
            FrameworkElement? control = entry?.Control;
            if (control == null)
                return false;

            DependencyProperty? valueProperty = control is TextBox
                ? TextBox.TextProperty
                : control is ComboBox
                    ? ComboBox.SelectedValueProperty
                    : null;
            if (valueProperty != null)
            {
                Binding? binding = BindingOperations.GetBinding(control, valueProperty)
                    ?? BindingOperations.GetBindingExpression(control, valueProperty)?.ParentBinding;
                if (TryResolveBindingDouble(binding, out input))
                    return true;
            }

            if (control.DataContext is CTANDouble dataContextValue)
            {
                input = dataContextValue;
                return true;
            }

            if (entry?.PageObject?.mDataStorageDict != null
                && !string.IsNullOrWhiteSpace(entry.Label)
                && entry.PageObject.mDataStorageDict.TryGetValue(entry.Label, out CTANDouble? byLabel))
            {
                input = byLabel;
                return input != null;
            }
            return false;
        }

        private static bool TryResolveBindingDouble(Binding? binding, out CTANDouble? input)
        {
            input = null;
            if (binding == null)
                return false;
            if (binding.Source is CTANDouble direct)
            {
                input = direct;
                return true;
            }
            string? key = ParseDictPathKey(binding.Path?.Path);
            if (key == null)
                return false;
            if (binding.Source is CTANDict dict && dict.TryGetValue(key, out CTANDouble? dictValue))
            {
                input = dictValue;
                return input != null;
            }
            if (binding.Source is CTANBasicContentPageObj page
                && page.mDataStorageDict != null
                && page.mDataStorageDict.TryGetValue(key, out CTANDouble? pageValue))
            {
                input = pageValue;
                return input != null;
            }
            return false;
        }

        private static string? ParseDictPathKey(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            int start = path.IndexOf('[');
            int end = start >= 0 ? path.IndexOf(']', start + 1) : -1;
            if (start >= 0 && end > start + 1)
                return path.Substring(start + 1, end - start - 1);
            if (!path.Contains('.') && !path.Contains('['))
                return path;
            return null;
        }

        private static bool RefreshInputVersion(ScopeTracker scope)
        {
            List<CTANDouble>? changed = null;
            foreach (KeyValuePair<CTANDouble, double> pair in scope.InputSnapshot)
            {
                if (!pair.Key.Value.Equals(pair.Value))
                {
                    changed ??= new List<CTANDouble>();
                    changed.Add(pair.Key);
                }
            }
            if (changed == null)
                return false;

            foreach (CTANDouble input in changed)
                scope.InputSnapshot[input] = input.Value;
            scope.ParameterVersion++;
            scope.InputChangedSinceResult = true;
            if (scope.State != ShellCalculationFreshnessState.Stale)
            {
                scope.State = ShellCalculationFreshnessState.Stale;
                scope.FailureMessage = string.Empty;
            }
            return true;
        }

        public bool TryValidateAndCommitInputs(ShellCalculationRoute route, out IReadOnlyList<string> invalidFields)
        {
            List<string> invalid = FindInvalidInputFields(route);
            if (invalid.Count > 0)
            {
                invalidFields = invalid;
                return false;
            }
            CommitInputSources(route);
            invalidFields = Array.Empty<string>();
            return true;
        }

        /// <summary>
        /// 针对单个动作实际读取的输入字段做窄校验：按 Label 选择条目（不按 IsVisible 过滤，未打开标签页也会校验），
        /// 只校验实际绑定到当前页面 mDataStorageDict 相应 CTANDouble 的输入控件，避免隐藏的标准/自定义页面重复控件误报；
        /// 全部字段校验通过后才统一 UpdateSource，避免半数控件已提交。不改变原有路由校验逻辑。
        /// </summary>
        internal static bool TryValidateAndCommitActionInputs(
            CTANBasicContentPageObj page,
            IEnumerable<string> requiredKeys,
            out string error)
        {
            error = string.Empty;
            if (page == null)
            {
                error = "页面输入对象未初始化。";
                return false;
            }
            if (requiredKeys == null)
            {
                error = "未指定需要校验的输入项。";
                return false;
            }

            var keySet = new HashSet<string>(
                requiredKeys.Where(key => !string.IsNullOrWhiteSpace(key)),
                StringComparer.Ordinal);
            if (keySet.Count == 0)
                return true;

            string displayName = page.GetDataKey();
            IReadOnlyList<ShellParameterEntry> entries =
                ShellParameterDiscovery.Discover(page, displayName);

            var invalid = new List<string>();
            var seenDescriptions = new HashSet<string>(StringComparer.Ordinal);
            var seenControls = new HashSet<FrameworkElement>(ReferenceEqualityComparer.Instance);
            var commitControls = new List<FrameworkElement>();
            foreach (ShellParameterEntry entry in entries)
            {
                if (entry == null || !keySet.Contains(entry.Label ?? string.Empty))
                    continue;
                FrameworkElement? control = entry.Control;
                if (control == null || !seenControls.Add(control))
                    continue;
                if (!IsActionInputBoundToPageDict(page, entry, control))
                    continue;
                commitControls.Add(control);
                if (TryValidateInputControl(control, out string problem))
                    continue;
                string description = FormatFieldDescription(entry, problem);
                if (seenDescriptions.Add(description))
                    invalid.Add(description);
            }

            if (invalid.Count > 0)
            {
                error = BuildInputInvalidNotice(invalid);
                return false;
            }

            foreach (FrameworkElement control in commitControls)
            {
                if (control is TextBox textBox && !textBox.IsReadOnly)
                    textBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                else if (control is ComboBox comboBox)
                    comboBox.GetBindingExpression(ComboBox.SelectedValueProperty)?.UpdateSource();
            }
            return true;
        }

        private static bool IsActionInputBoundToPageDict(
            CTANBasicContentPageObj page,
            ShellParameterEntry entry,
            FrameworkElement control)
        {
            if (page?.mDataStorageDict == null || control == null)
                return false;

            DependencyProperty? valueProperty = control is TextBox
                ? TextBox.TextProperty
                : control is ComboBox
                    ? ComboBox.SelectedValueProperty
                    : null;
            if (valueProperty == null)
                return false;

            Binding? binding = BindingOperations.GetBinding(control, valueProperty)
                ?? BindingOperations.GetBindingExpression(control, valueProperty)?.ParentBinding;
            if (!TryResolveBindingDouble(binding, out CTANDouble? bound) || bound == null)
                return false;

            string label = entry?.Label ?? string.Empty;
            if (!string.IsNullOrEmpty(label)
                && page.mDataStorageDict.TryGetValue(label, out CTANDouble? byLabel))
            {
                return byLabel != null && ReferenceEquals(bound, byLabel);
            }

            // 显示标签与字典键不同时（如自定义轴承页“自定义轴承”绑定字典“轴承”），
            // 只要实际绑定目标就是当前页面字典中的 CTANDouble 即可。
            foreach (CTANDouble value in page.mDataStorageDict.Values)
            {
                if (value != null && ReferenceEquals(bound, value))
                    return true;
            }
            return false;
        }

        private List<string> FindInvalidInputFields(ShellCalculationRoute route)
        {
            var invalid = new List<string>();
            var seenDescriptions = new HashSet<string>(StringComparer.Ordinal);
            var seenControls = new HashSet<FrameworkElement>(ReferenceEqualityComparer.Instance);
            foreach (ShellParameterEntry entry in CollectInputEntries(route))
            {
                FrameworkElement control = entry.Control;
                if (control == null || !seenControls.Add(control))
                    continue;
                if (TryValidateInputControl(control, out string problem))
                    continue;
                string description = FormatFieldDescription(entry, problem);
                if (seenDescriptions.Add(description))
                    invalid.Add(description);
            }
            return invalid;
        }

        private void CommitInputSources(ShellCalculationRoute route)
        {
            var seenControls = new HashSet<FrameworkElement>(ReferenceEqualityComparer.Instance);
            foreach (ShellParameterEntry entry in CollectInputEntries(route))
            {
                FrameworkElement control = entry.Control;
                if (control == null || !seenControls.Add(control))
                    continue;
                if (control is TextBox textBox && !textBox.IsReadOnly)
                    textBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                else if (control is ComboBox comboBox)
                    comboBox.GetBindingExpression(ComboBox.SelectedValueProperty)?.UpdateSource();
            }
        }

        private IEnumerable<ShellParameterEntry> CollectInputEntries(ShellCalculationRoute route)
        {
            if (route == null)
                yield break;
            foreach (CTANBasicContentPageObj page in route.MemberPages)
            {
                if (page == null)
                    continue;
                string displayName = ShellNavigationCatalog.GetDisplayName(mRvSet, page);
                IReadOnlyList<ShellParameterEntry> entries = ShellParameterDiscovery.Discover(page, displayName);
                foreach (ShellParameterEntry entry in entries)
                {
                    if (route.Kind == ShellCalculationRouteKind.CrankShaftSystem
                        && !IsCrankShaftInputEntryEffective(entry))
                    {
                        continue;
                    }
                    yield return entry;
                }
            }
        }

        private static bool TryValidateInputControl(FrameworkElement control, out string problem)
        {
            problem = string.Empty;
            if (control is TextBox textBox && !textBox.IsReadOnly)
            {
                string text = textBox.Text ?? string.Empty;
                if (string.IsNullOrWhiteSpace(text))
                {
                    problem = "未填写";
                    return false;
                }

                BindingExpression? expression = textBox.GetBindingExpression(TextBox.TextProperty);
                Binding? binding = expression?.ParentBinding;
                object? converted;
                if (binding?.Converter != null)
                {
                    try
                    {
                        converted = binding.Converter.ConvertBack(
                            text,
                            typeof(double),
                            binding.ConverterParameter,
                            binding.ConverterCulture ?? CultureInfo.CurrentCulture);
                    }
                    catch
                    {
                        problem = "格式无效";
                        return false;
                    }
                }
                else
                {
                    if (!double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out double parsed))
                    {
                        problem = "格式无效";
                        return false;
                    }
                    converted = parsed;
                }

                if (converted == null
                    || ReferenceEquals(converted, Binding.DoNothing)
                    || ReferenceEquals(converted, DependencyProperty.UnsetValue))
                {
                    problem = "格式无效";
                    return false;
                }

                try
                {
                    double numeric = converted is double d
                        ? d
                        : Convert.ToDouble(converted, CultureInfo.InvariantCulture);
                    if (double.IsNaN(numeric) || double.IsInfinity(numeric))
                    {
                        problem = "不是有限数值";
                        return false;
                    }
                }
                catch
                {
                    problem = "格式无效";
                    return false;
                }
                return true;
            }

            if (control is ComboBox comboBox)
            {
                if (comboBox.SelectedIndex < 0 && comboBox.SelectedItem == null && comboBox.SelectedValue == null)
                {
                    problem = "未选择";
                    return false;
                }
                return true;
            }

            return true;
        }

        private static string FormatFieldDescription(ShellParameterEntry entry, string problem)
        {
            string owner = !string.IsNullOrWhiteSpace(entry.OwnerDisplayName)
                ? entry.OwnerDisplayName
                : entry.ObjectDisplayName;
            string label = string.IsNullOrWhiteSpace(entry.Label) ? "未命名参数" : entry.Label;
            string field = string.IsNullOrWhiteSpace(owner) ? label : owner + " / " + label;
            return string.IsNullOrWhiteSpace(problem) ? field : field + "（" + problem + "）";
        }

        public static string BuildInputInvalidNotice(IReadOnlyList<string> invalidFields)
        {
            if (invalidFields == null || invalidFields.Count == 0)
                return InputInvalidText + "；请修正后再计算。";
            int shown = Math.Min(5, invalidFields.Count);
            string fields = string.Join("、", invalidFields.Take(shown));
            string more = invalidFields.Count > shown ? " 等 " + invalidFields.Count + " 项" : string.Empty;
            return InputInvalidText + "：" + fields + more + "；请修正后再计算。";
        }

        public string GetVisibleStatusText(ShellCalculationRoute route)
        {
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope == null)
            {
                if (route != null && route.HasDirectCalculation)
                {
                    List<string> directInvalid = FindInvalidInputFields(route);
                    if (directInvalid.Count > 0)
                        return BuildInputInvalidNotice(directInvalid);
                }
                return UnconfirmedText;
            }

            EnsureCrankFingerprintSynced(scope);
            RefreshInputVersion(scope);
            List<string> invalid = FindInvalidInputFields(route!);
            if (invalid.Count > 0)
                return BuildInputInvalidNotice(invalid);

            switch (scope.State)
            {
                case ShellCalculationFreshnessState.Calculated:
                    return CalculatedText;
                case ShellCalculationFreshnessState.Stale:
                    return FormatStaleText(scope);
                case ShellCalculationFreshnessState.Failed:
                    return FailedText;
                default:
                    return UnconfirmedText;
            }
        }

        public int GetParameterVersion(ShellCalculationRoute route)
        {
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope == null)
                return 0;
            EnsureCrankFingerprintSynced(scope);
            RefreshInputVersion(scope);
            return scope.ParameterVersion;
        }

        public int? GetResultParameterVersion(ShellCalculationRoute route)
        {
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope != null)
                EnsureCrankFingerprintSynced(scope);
            return scope?.ResultParameterVersion;
        }

        public DateTime? GetLastSuccessTime(ShellCalculationRoute route)
        {
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope != null)
                EnsureCrankFingerprintSynced(scope);
            return scope?.LastSuccessTime;
        }

        public ShellCalculationFreshnessState GetScopeState(ShellCalculationRoute route)
        {
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope == null)
                return ShellCalculationFreshnessState.Unconfirmed;
            EnsureCrankFingerprintSynced(scope);
            RefreshInputVersion(scope);
            return scope.State;
        }

        public bool IsErrorState(ShellCalculationRoute route)
        {
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope == null)
                return false;
            EnsureCrankFingerprintSynced(scope);
            RefreshInputVersion(scope);
            if (FindInvalidInputFields(route!).Count > 0)
                return true;
            return scope.State == ShellCalculationFreshnessState.Failed;
        }

        private static string FormatStaleText(ScopeTracker scope)
        {
            if (scope.ResultModified && scope.InputChangedSinceResult)
                return "参数已变更且结果已修改、待重新计算";
            return scope.ResultModified ? ResultModifiedText : StaleText;
        }

        public string GetResultContextText(
            ShellCalculationRoute route,
            CTANBasicContentPageObj? currentPageObject = null)
        {
            string objectName = currentPageObject != null
                ? ShellNavigationCatalog.GetDisplayName(mRvSet, currentPageObject)
                : string.Empty;
            if (string.IsNullOrWhiteSpace(objectName))
                objectName = route?.Target != null
                    ? ShellNavigationCatalog.GetDisplayName(mRvSet, route.Target)
                    : string.Empty;
            if (string.IsNullOrWhiteSpace(objectName))
                objectName = route?.ScopeName ?? "未选择对象";

            string scopeName = !string.IsNullOrWhiteSpace(route?.ScopeName)
                ? route!.ScopeName
                : "未确定";
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope == null)
            {
                return "对象：" + objectName
                    + " ｜ 计算范围：" + scopeName
                    + " ｜ 会话内参数修订：不适用"
                    + " ｜ 结果对应修订：未确认"
                    + " ｜ " + UnconfirmedText
                    + " ｜ 成功计算时间：无"
                    + " ｜ 来源：历史/导入";
            }

            EnsureCrankFingerprintSynced(scope);
            RefreshInputVersion(scope);
            List<string> invalid = FindInvalidInputFields(route!);
            string stateText;
            if (invalid.Count > 0)
            {
                stateText = InputInvalidText;
            }
            else
            {
                stateText = scope.State switch
                {
                    ShellCalculationFreshnessState.Calculated => CalculatedText,
                    ShellCalculationFreshnessState.Stale => FormatStaleText(scope),
                    // 主状态头只保留短句；完整失败原因保留在原说明与 Tooltip 中，避免重复铺满多行。
                    ShellCalculationFreshnessState.Failed => FailedText,
                    _ => UnconfirmedText
                };
            }

            string currentVersion = "v" + scope.ParameterVersion.ToString(CultureInfo.InvariantCulture);
            string resultVersion = scope.ResultParameterVersion.HasValue
                ? "v" + scope.ResultParameterVersion.Value.ToString(CultureInfo.InvariantCulture)
                : scope.State == ShellCalculationFreshnessState.Failed
                    ? "无（失败）"
                    : "未确认";
            string lastSuccess = scope.LastSuccessTime.HasValue
                ? "上次成功计算：" + scope.LastSuccessTime.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : "成功计算时间：无";
            string source;
            if (scope.Provenance == ResultProvenance.SessionDiagnostic)
                source = "本次原计算（诊断输出）";
            else if (scope.Provenance == ResultProvenance.SessionSuccess)
                source = scope.State == ShellCalculationFreshnessState.Failed
                    ? "上次会话原计算（本次失败未返回新输出）"
                    : "本次会话原计算";
            else
                source = "历史/导入";
            return "对象：" + objectName
                + " ｜ 计算范围：" + scopeName
                + " ｜ 状态：" + stateText
                + " ｜ 会话内参数修订：" + currentVersion
                + " ｜ 结果对应修订：" + resultVersion
                + " ｜ " + lastSuccess
                + " ｜ 来源：" + source;
        }

        public string GetResultContextToolTip(ShellCalculationRoute route)
        {
            ScopeTracker? scope = route != null ? GetScope(route.Kind) : null;
            if (scope != null)
                EnsureCrankFingerprintSynced(scope);
            string failure = scope != null && !string.IsNullOrWhiteSpace(scope.FailureMessage)
                ? scope.FailureMessage
                : string.Empty;
            if (string.IsNullOrWhiteSpace(failure))
                return ParameterVersionToolTip;
            return "完整失败原因：" + failure + Environment.NewLine + ParameterVersionToolTip;
        }

        private void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            if (mDisposed)
                return;
            mDisposed = true;
            if (mValueDescriptor != null)
            {
                foreach (CTANDouble value in mSubscribed)
                    mValueDescriptor.RemoveValueChanged(value, OnTrackedValueChanged);
            }
            mSubscribed.Clear();
            mObjectScopes.Clear();
            mScopes.Clear();
            Changed = null;
        }
    }
}
