using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    /// <summary>
    /// BearingRecommondPage.xaml 的交互逻辑
    /// </summary> 
    public partial class BearingRecommondPage : Page
    {
        private sealed class ActiveRequest
        {
            public CTANBearing? OwnerBearing { get; init; }
            public CTANDict? TargetDict { get; init; }
            public int RequestedTypeCode { get; init; }
            public double Speed { get; init; }
            public double AxialForce { get; init; }
            public double RadialForce { get; init; }
            public double TargetLife { get; init; }
            public Dictionary<string, double>? InputSnapshot { get; init; }
            public HashSet<BearingData>? CandidateRows { get; init; }
        }

        // 用于数据回传的字典引用
        public CTANDict OutAssignDictPtr { get; set; }
        public CTANBearing? TargetBearing { get; set; }

        // 双击选中事件，供外部订阅
        public event EventHandler<BearingData> BearingDoubleClicked;
        private ActiveRequest? mActiveRequest;
        private string mInvalidationMessage = string.Empty;
        private bool mHasRequestContextHistory;
        private int mCandidateListUpdateDepth;
        private bool mCandidateInvalidationPending;
        private string mPendingCandidateInvalidationMessage = string.Empty;
        private bool mIsUpdatingColumns;
        private const string DefaultCandidateInvalidatedMessage = "轴承工况已变更，原推荐候选已失效，请重新推荐。";

        public BearingRecommondPage()
        {
            InitializeComponent();
            GenerateColumns(false);
        }
        public void GenerateColumns(bool isTaperedRollerBearing)
        {
            if (mIsUpdatingColumns)
                return;
            mIsUpdatingColumns = true;
            try
            {
                // 清空现有列
                BearingGridView.Columns.Clear();

                // 1. 添加基础公共列
                BearingGridView.Columns.Add(CreateColumn("型号", "Code", 80));
                BearingGridView.Columns.Add(CreateColumn("d (mm)", "d", 60));
                BearingGridView.Columns.Add(CreateColumn("D (mm)", "D", 60));
                BearingGridView.Columns.Add(CreateColumn("B (mm)", "B", 60));
                BearingGridView.Columns.Add(CreateColumn("Cr (N)", "Cr", 80));
                BearingGridView.Columns.Add(CreateColumn("C0r (N)", "C0r", 80));

                // 2. 如果是圆锥滚子轴承，则添加特有列
                if (isTaperedRollerBearing)
                {
                    BearingGridView.Columns.Add(CreateColumn("e", "e", 50));
                    BearingGridView.Columns.Add(CreateColumn("Y", "Y", 50));
                    BearingGridView.Columns.Add(CreateColumn("Yo", "Yo", 50));
                }

                // 3. 添加尾部公共列
                BearingGridView.Columns.Add(CreateColumn("预期寿命 (h)", "Life", 110));
            }
            finally
            {
                mIsUpdatingColumns = false;
            }
        }
        /// <summary>
        /// 辅助方法：快速创建 GridViewColumn
        /// </summary>
        private GridViewColumn CreateColumn(string header, string bindingPath, double width)
        {
            return new GridViewColumn
            {
                Header = header,
                DisplayMemberBinding = new Binding(bindingPath),
                Width = width
            };
        }
        public void LoadData(List<BearingData> bearings)
        {
            List<BearingData> list = bearings ?? new List<BearingData>();
            mHasRequestContextHistory = true;
            mInvalidationMessage = string.Empty;
            if (BearingListView != null)
                BearingListView.ToolTip = null;
            mActiveRequest = list.Count > 0 ? CaptureLegacyRequest(list) : null;
            ReplaceCandidateItems(list);
        }

        internal void LoadRecommendationsForRequest(
            CTANBearing owner,
            int requestedTypeCode,
            double speed,
            double axialForce,
            double radialForce,
            double targetLife,
            List<BearingData> bearings)
        {
            List<BearingData> list = bearings ?? new List<BearingData>();
            CTANDict? targetDict = OutAssignDictPtr ?? owner?.mDataStorageDict;
            mHasRequestContextHistory = true;
            mInvalidationMessage = string.Empty;
            if (BearingListView != null)
                BearingListView.ToolTip = null;
            mActiveRequest = targetDict == null
                ? null
                : new ActiveRequest
                {
                    OwnerBearing = owner,
                    TargetDict = targetDict,
                    RequestedTypeCode = requestedTypeCode,
                    Speed = speed,
                    AxialForce = axialForce,
                    RadialForce = radialForce,
                    TargetLife = targetLife,
                    InputSnapshot = CaptureInputSnapshot(targetDict),
                    CandidateRows = new HashSet<BearingData>(list, ReferenceEqualityComparer.Instance)
                };
            ReplaceCandidateItems(list);
        }

        internal void ClearCandidates(bool isTaperedRollerBearing)
        {
            mHasRequestContextHistory = true;
            mInvalidationMessage = string.Empty;
            mActiveRequest = null;
            if (BearingListView != null)
                BearingListView.ToolTip = null;
            ReplaceCandidateItems(new List<BearingData>());
            GenerateColumns(isTaperedRollerBearing);
        }

        internal void InvalidateCandidates(string reason)
        {
            mHasRequestContextHistory = true;
            string message = string.IsNullOrWhiteSpace(reason)
                ? DefaultCandidateInvalidatedMessage
                : reason;
            mInvalidationMessage = message;
            mActiveRequest = null;
            if (BearingListView != null)
                BearingListView.ToolTip = message;
            if (BearingListView == null)
                return;
            if (mCandidateListUpdateDepth > 0)
            {
                mCandidateInvalidationPending = true;
                mPendingCandidateInvalidationMessage = message;
                return;
            }
            RunCandidateListUpdate(() => BearingListView.ItemsSource = new List<BearingData>());
        }

        private void ReplaceCandidateItems(List<BearingData> items)
        {
            if (BearingListView == null)
                return;
            RunCandidateListUpdate(() => BearingListView.ItemsSource = items);
        }

        private void RunCandidateListUpdate(Action update)
        {
            if (BearingListView == null)
                return;
            if (mCandidateListUpdateDepth > 0)
                return;
            mCandidateListUpdateDepth++;
            try
            {
                BearingListView.SelectedItem = null;
                update();
            }
            finally
            {
                mCandidateListUpdateDepth--;
                if (mCandidateListUpdateDepth == 0 && mCandidateInvalidationPending)
                {
                    string pendingMessage = mPendingCandidateInvalidationMessage;
                    mCandidateInvalidationPending = false;
                    mPendingCandidateInvalidationMessage = string.Empty;
                    mInvalidationMessage = string.IsNullOrWhiteSpace(pendingMessage)
                        ? DefaultCandidateInvalidatedMessage
                        : pendingMessage;
                    mActiveRequest = null;
                    if (BearingListView != null)
                        BearingListView.ToolTip = mInvalidationMessage;
                    RunCandidateListUpdate(() => BearingListView.ItemsSource = new List<BearingData>());
                }
            }
        }

        private ActiveRequest? CaptureLegacyRequest(List<BearingData> list)
        {
            CTANDict dict = OutAssignDictPtr;
            if (dict == null)
                return null;
            double rawType = ReadDictValueOrDefault(dict, "轴承类型");
            int requestedType = IsFinite(rawType)
                && rawType >= int.MinValue
                && rawType <= int.MaxValue
                && rawType == Math.Truncate(rawType)
                ? (int)rawType
                : 0;
            return new ActiveRequest
            {
                OwnerBearing = TargetBearing,
                TargetDict = dict,
                RequestedTypeCode = requestedType,
                Speed = ReadDictValueOrDefault(dict, "转速"),
                AxialForce = ReadDictValueOrDefault(dict, "轴向力"),
                RadialForce = ReadDictValueOrDefault(dict, "径向力"),
                TargetLife = ReadDictValueOrDefault(dict, "预期寿命"),
                InputSnapshot = CaptureInputSnapshot(dict),
                CandidateRows = list != null
                    ? new HashSet<BearingData>(list, ReferenceEqualityComparer.Instance)
                    : new HashSet<BearingData>(ReferenceEqualityComparer.Instance)
            };
        }

        private static Dictionary<string, double> CaptureInputSnapshot(CTANDict dict)
        {
            var snapshot = new Dictionary<string, double>(StringComparer.Ordinal);
            if (dict == null)
                return snapshot;
            foreach (KeyValuePair<string, CTANDouble> pair in dict)
            {
                if (pair.Value != null)
                    snapshot[pair.Key] = pair.Value.Value;
            }
            return snapshot;
        }

        private static bool TryReadDictValue(CTANDict dict, string key, out double value)
        {
            value = 0;
            if (dict != null
                && dict.TryGetValue(key, out CTANDouble? cell)
                && cell != null)
            {
                value = cell.Value;
                return true;
            }
            return false;
        }

        private static double ReadDictValueOrDefault(CTANDict dict, string key)
        {
            return TryReadDictValue(dict, key, out double value) ? value : 0;
        }

        private static bool MatchesActiveRequest(ActiveRequest? request, CTANDict? targetDict)
        {
            if (request == null || targetDict == null)
                return false;
            if (!ReferenceEquals(request.TargetDict, targetDict))
                return false;
            if (!TryReadDictValue(targetDict, "轴承类型", out double currentType)
                || !IsFinite(currentType)
                || currentType != request.RequestedTypeCode)
            {
                return false;
            }
            Dictionary<string, double>? snapshot = request.InputSnapshot;
            if (snapshot == null || snapshot.Count != targetDict.Count)
            {
                return false;
            }
            foreach (KeyValuePair<string, double> pair in snapshot)
            {
                if (!TryReadDictValue(targetDict, pair.Key, out double current)
                    || !current.Equals(pair.Value))
                {
                    return false;
                }
            }
            return true;
        }
        public class BearingData
        {
            /// <summary>
            /// 发出推荐请求时的轴承类型码（1001/1002/1003/1004），选用时以此为准，不从 e/Y 等字段反推。
            /// </summary>
            public int TypeCode { get; set; }
            public string Code { get; set; }
            public double d { get; set; }
            public double D { get; set; }
            public double B { get; set; }
            public double Cr { get; set; }
            public double C0r { get; set; }
            public double e { get; set; }
            public double Y { get; set; }
            public double Yo { get; set; }
            public double Life { get; set; }
        }
        /// <summary>
        /// ListView 双击事件处理
        /// </summary>
        private void BearingListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 获取选中的项
            BearingData selectedBearing = BearingListView.SelectedItem as BearingData;

            if (selectedBearing == null)
            {
                return; // 没有选中有效项，直接返回
            }

            if (TryApplyRecommendedBearing(selectedBearing, out string error))
            {
                MessageBox.Show($"已选择轴承型号: {selectedBearing.Code}\n预期寿命: {selectedBearing.Life:F2} 小时",
                                "选择成功", MessageBoxButton.OK, MessageBoxImage.Information);
                // 仅在完整校验、数据库核对并成功回填后才通知外部。
                BearingDoubleClicked?.Invoke(this, selectedBearing);
            }
            else
            {
                MessageBox.Show(error, "无法选用轴承", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 将选中的推荐轴承行回填到目标字典。先完整校验再赋值，失败时不写入任何字段。
        /// 按 TypeCode 对应白名单真实表精确查询唯一记录，与 native 候选核对后由共享合同完整回填。
        /// </summary>
        internal bool TryApplyRecommendedBearing(BearingData selectedBearing, out string error)
        {
            error = string.Empty;
            if (selectedBearing == null)
            {
                error = "未选择有效的推荐轴承行。";
                return false;
            }

            // 始终只操作当前绑定的目标字典，不更换目标字典/跨对象。
            CTANDict targetDict = OutAssignDictPtr;
            if (targetDict == null)
            {
                error = "目标轴承参数未绑定，无法回填。";
                return false;
            }

            int typeCode = selectedBearing.TypeCode;
            if (typeCode != CTANBearing.DeepGrooveBallBearing
                && typeCode != CTANBearing.NeedleBearing
                && typeCode != CTANBearing.TaperedRollerBearing
                && typeCode != CTANBearing.AngularContactBallBearing)
            {
                error = $"推荐行缺少有效的标准轴承类型（TypeCode={typeCode}），无法回填。";
                return false;
            }

            if (!IsFinitePositive(selectedBearing.d))
            {
                error = "推荐行参数无效：轴承内径必须为有限正数，未执行回填。";
                return false;
            }
            if (!IsFinitePositive(selectedBearing.D))
            {
                error = "推荐行参数无效：轴承外径必须为有限正数，未执行回填。";
                return false;
            }
            if (!(selectedBearing.D > selectedBearing.d))
            {
                error = "推荐行参数无效：轴承外径必须大于内径，未执行回填。";
                return false;
            }
            if (!IsFinitePositive(selectedBearing.B))
            {
                error = "推荐行参数无效：轴承宽度必须为有限正数，未执行回填。";
                return false;
            }
            if (!IsFinitePositive(selectedBearing.Cr))
            {
                error = "推荐行参数无效：基本额定动载荷Cr必须为有限正数（N），未执行回填。";
                return false;
            }
            if (!IsFinitePositive(selectedBearing.C0r))
            {
                error = "推荐行参数无效：基本额定静载荷C0r必须为有限正数（N），未执行回填。";
                return false;
            }
            if (typeCode == CTANBearing.TaperedRollerBearing)
            {
                if (!IsFinitePositive(selectedBearing.e)
                    || !IsFinitePositive(selectedBearing.Y)
                    || !IsFinitePositive(selectedBearing.Yo))
                {
                    error = "推荐行参数无效：圆锥滚子轴承计算系数 e、Y、Y0 必须为有限正数，未执行回填。";
                    return false;
                }
            }

            ActiveRequest? request = mActiveRequest;
            if (request != null)
            {
                if (!ReferenceEquals(request.TargetDict, targetDict)
                    || !ReferenceEquals(TargetBearing, request.OwnerBearing)
                    || (request.OwnerBearing != null
                        && !ReferenceEquals(request.OwnerBearing.mDataStorageDict, targetDict)))
                {
                    error = "目标轴承已变更，原推荐候选已失效，请重新推荐后再选用。";
                    InvalidateCandidates(error);
                    return false;
                }
                if (typeCode != request.RequestedTypeCode)
                {
                    error = "推荐候选类型与当前请求不一致，原推荐候选已失效，请重新推荐。";
                    InvalidateCandidates(error);
                    return false;
                }
                if (request.CandidateRows != null
                    && !request.CandidateRows.Contains(selectedBearing))
                {
                    error = "所选候选行不属于当前推荐结果，原推荐候选已失效，请重新推荐。";
                    InvalidateCandidates(error);
                    return false;
                }
            }
            else if (mHasRequestContextHistory)
            {
                error = string.IsNullOrWhiteSpace(mInvalidationMessage)
                    ? "推荐请求已失效，原推荐候选不可选用，请重新推荐。"
                    : "原推荐候选已失效：" + mInvalidationMessage;
                return false;
            }

            CTANBearing? owner = request?.OwnerBearing ?? TargetBearing;
            bool suppressionStarted = false;
            bool applied = false;
            try
            {
                if (owner != null)
                {
                    owner.BeginResultInvalidationSuppression();
                    suppressionStarted = true;
                    if (!owner.TryValidateAndCommitForRecommendationApply(out string inputError))
                    {
                        error = inputError;
                        return false;
                    }
                }

                if (request == null)
                {
                    // 兼容从未加载过候选上下文而直接校验回填的调用：在提交控件后建立本次请求快照。
                    request = CaptureLegacyRequest(new List<BearingData> { selectedBearing });
                    if (request == null)
                    {
                        error = "目标轴承参数未绑定或工况输入无效，无法核对推荐请求，未执行回填。";
                        return false;
                    }
                    if (!ReferenceEquals(request.TargetDict, targetDict)
                        || !ReferenceEquals(TargetBearing, request.OwnerBearing)
                        || (request.OwnerBearing != null
                            && !ReferenceEquals(request.OwnerBearing.mDataStorageDict, targetDict)))
                    {
                        error = "目标轴承已变更，原推荐候选已失效，请重新推荐后再选用。";
                        return false;
                    }
                    if (typeCode != request.RequestedTypeCode)
                    {
                        error = "推荐候选类型与当前请求不一致，原推荐候选已失效，请重新推荐。";
                        return false;
                    }
                }
                else if (!MatchesActiveRequest(request, targetDict))
                {
                    error = "推荐请求输入已变更，原推荐候选已失效，请重新推荐后再选用。";
                    InvalidateCandidates(error);
                    return false;
                }

                // 按推荐类型对应白名单真实表，用型号精确参数化查询，只接受唯一记录。
                if (!BearingSelectionContract.TryFindExactUniqueRow(
                        typeCode,
                        selectedBearing.Code,
                        out DataRow dbRow,
                        out string dbError))
                {
                    error = dbError;
                    return false;
                }

                if (!BearingSelectionContract.TryBuildStandardAssignments(
                        dbRow,
                        typeCode,
                        out Dictionary<string, double> assignments,
                        out string mapError))
                {
                    error = mapError;
                    return false;
                }

                // 数据库记录必须与 native 推荐候选一致（d/D/B/Cr/C0r，圆锥额外 e/Y/Y0）。
                string innerKey = typeCode == CTANBearing.NeedleBearing ? "轴承内径Fw" : "轴承内径d";
                string outerKey = typeCode == CTANBearing.NeedleBearing ? "轴承外径Ew" : "轴承外径D";
                string widthKey;
                if (typeCode == CTANBearing.NeedleBearing) widthKey = "轴承宽度Bc";
                else widthKey = "轴承宽度B";

                if (!Matches(assignments, innerKey, selectedBearing.d)
                    || !Matches(assignments, outerKey, selectedBearing.D)
                    || !Matches(assignments, widthKey, selectedBearing.B)
                    || !Matches(assignments, BearingSelectionContract.CrKey, selectedBearing.Cr)
                    || !Matches(assignments, BearingSelectionContract.C0rKey, selectedBearing.C0r))
                {
                    error = "数据库记录与推荐结果不一致（d/D/B/Cr/C0r），未执行回填。";
                    return false;
                }
                if (typeCode == CTANBearing.TaperedRollerBearing)
                {
                    if (!Matches(assignments, "计算系数e", selectedBearing.e)
                        || !Matches(assignments, "计算系数Y", selectedBearing.Y)
                        || !Matches(assignments, "计算系数Y0", selectedBearing.Yo))
                    {
                        error = "数据库记录与推荐结果不一致（e/Y/Y0），未执行回填。";
                        return false;
                    }
                }

                if (!ReferenceEquals(OutAssignDictPtr, targetDict)
                    || (owner != null && !ReferenceEquals(TargetBearing, owner)))
                {
                    error = "目标轴承已变更，原推荐候选已失效，请重新推荐后再选用。";
                    return false;
                }
                if (!MatchesActiveRequest(request, targetDict))
                {
                    error = "推荐请求输入已变更，原推荐候选已失效，请重新推荐后再选用。";
                    InvalidateCandidates(error);
                    return false;
                }

                // 共享合同原子回填（含圆锥 T/C/a、角接触 a 完整字段），失败不改目标字典。
                if (!BearingSelectionContract.TryApplyAssignments(targetDict, assignments, typeCode, out string applyError))
                {
                    error = applyError;
                    return false;
                }
                applied = true;
                return true;
            }
            finally
            {
                if (suppressionStarted)
                    owner?.EndResultInvalidationSuppression();
                if (applied && owner != null)
                {
                    owner.InvalidateComputedResults(
                        "已应用推荐轴承，原寿命结果与推荐候选已失效，请重新计算或重新推荐。");
                }
                else if (applied)
                {
                    InvalidateCandidates("已应用推荐轴承，原推荐候选已失效，请重新推荐。");
                }
            }
        }

        private static bool Matches(Dictionary<string, double> assignments, string key, double expected)
        {
            if (!assignments.TryGetValue(key, out double actual))
            {
                return false;
            }
            if (!IsFinite(actual) || !IsFinite(expected))
            {
                return false;
            }
            double scale = Math.Max(1.0, Math.Max(Math.Abs(actual), Math.Abs(expected)));
            return Math.Abs(actual - expected) <= scale * 1e-6;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0;
        }

    }

}
