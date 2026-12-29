using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace RVReducerDesignApp
{
    internal sealed class ShaftSupportPickerEndState
    {
        public List<CTANBearing> Mounted { get; } = new List<CTANBearing>();
        public List<CTANBearing> Designated { get; } = new List<CTANBearing>();
        public bool Ambiguous => Mounted.Count > 1 || Designated.Count > 1;
    }

    internal sealed class ShaftSupportPickerSnapshot
    {
        public bool HasContext { get; set; }
        public string Error { get; set; } = string.Empty;
        public List<CTANBearing> Active { get; set; } = new List<CTANBearing>();
        public List<CTANBearing> Unassigned { get; set; } = new List<CTANBearing>();
        public List<CTANBearing> Reserve { get; set; } = new List<CTANBearing>();
        public ShaftSupportPickerEndState Left { get; set; } = new ShaftSupportPickerEndState();
        public ShaftSupportPickerEndState Right { get; set; } = new ShaftSupportPickerEndState();
    }

    public partial class MainWindow
    {
        internal void OpenShaftSupports(int side = 0, CTANBearing? preferred = null)
        {
            int initialSide = side == 1 || side == 2 ? side : 0;
            if (initialSide == 0 && preferred != null)
            {
                try
                {
                    if (IsShaftSupportManaged(preferred) && !preferred.IsShaftReserve)
                    {
                        int preferredEnd = ResolvePickerSupportEnd(preferred);
                        if (preferredEnd == 1 || preferredEnd == 2)
                            initialSide = preferredEnd;
                    }
                }
                catch
                {
                    initialSide = 0;
                }
            }

            try
            {
                var picker = new ShaftSupportPicker(this, initialSide, preferred);
                if (IsLoaded && IsVisible)
                    picker.Owner = this;
                picker.WindowStartupLocation = picker.Owner != null
                    ? WindowStartupLocation.CenterOwner
                    : WindowStartupLocation.CenterScreen;
                picker.ShowDialog();
            }
            catch (Exception ex)
            {
                ShowShaftSupportNotice("打开曲轴支承管理失败：" + ex.Message);
            }
        }

        internal ShaftSupportPickerSnapshot CaptureShaftSupportPickerSnapshot()
        {
            var snapshot = new ShaftSupportPickerSnapshot();
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null)
            {
                snapshot.HasContext = false;
                snapshot.Error = "当前工程没有可管理的曲轴系支承。";
                return snapshot;
            }

            snapshot.HasContext = true;
            List<CTANBearing> active = GetActiveShaftSupportsCore(root, system);
            snapshot.Active = active;
            snapshot.Reserve = GetReserveShaftSupportsCore(root, system);
            snapshot.Left = InspectShaftSupportEndCore(1, root, system, page, active);
            snapshot.Right = InspectShaftSupportEndCore(2, root, system, page, active);

            foreach (CTANBearing? bearing in active)
            {
                if (bearing == null || bearing.IsShaftReserve)
                    continue;
                if (!IsManagedShaftSupport(bearing, root, system))
                    continue;
                if (IsShaftSupportAssembledCore(bearing, root, system, page))
                    continue;
                if (ResolveShaftSupportEndCore(bearing, root, system, page) == 0)
                    AddUniqueReference(snapshot.Unassigned, bearing);
            }
            return snapshot;
        }

        internal bool IsShaftSupportManaged(CTANBearing? bearing)
        {
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out _)
                || root == null
                || system == null)
            {
                return false;
            }
            return IsManagedShaftSupport(bearing, root, system);
        }

        internal string DescribeShaftSupport(CTANBearing bearing)
        {
            if (bearing == null)
                return "待选型";
            string description = CTANGirderPage.DescribeEndSupport(bearing);
            return string.IsNullOrWhiteSpace(description) ? "待选型" : description.Trim();
        }

        internal string GetShaftSupportName(CTANBearing bearing)
        {
            string? header = bearing?.mTreeViewItem?.Header?.ToString();
            return string.IsNullOrWhiteSpace(header) ? "未命名支承" : header.Trim();
        }

        internal bool TryCreateShaftEndSupport(int side, out CTANBearing? created, out string error)
        {
            created = null;
            error = string.Empty;
            if (side != 1 && side != 2)
            {
                error = "未指定有效的支承端。";
                return false;
            }
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out _)
                || root == null
                || system == null)
            {
                error = "当前工程没有可管理的曲轴系支承。";
                return false;
            }

            ShaftSupportPickerSnapshot snapshot = CaptureShaftSupportPickerSnapshot();
            if (!snapshot.HasContext)
            {
                error = snapshot.Error;
                return false;
            }
            string role = side == 1 ? "左端" : "右端";
            ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
            if (state.Ambiguous)
            {
                error = role + "存在多个有效对象，未新建。";
                return false;
            }
            if (state.Mounted.Count > 0)
            {
                error = role + "已装配支承，不能重复新建。";
                return false;
            }
            if (state.Designated.Count > 0)
            {
                error = role + "已有未装配支承，不能重复新建同端草稿。";
                return false;
            }

            CTANBearing? newBearing;
            try
            {
                newBearing = system.CreateEndSupport(side);
            }
            catch (Exception ex)
            {
                error = "新建" + role + "支承失败：" + ex.Message;
                return false;
            }
            if (newBearing == null)
            {
                error = "新建" + role + "支承未返回对象。";
                return false;
            }
            if (!IsManagedShaftSupport(newBearing, root, system))
            {
                error = "新建对象未正确加入当前曲轴系，未继续。";
                return false;
            }
            if (newBearing.ShaftEndRole != side)
                newBearing.ShaftEndRole = side;
            if (newBearing.IsShaftReserve)
                newBearing.IsShaftReserve = false;

            created = newBearing;
            RefreshShaftSupportEndStatusSafe();
            return true;
        }

        internal bool TryAssignShaftSupportRole(CTANBearing? bearing, int side, out string error)
        {
            error = string.Empty;
            if (side != 1 && side != 2)
            {
                error = "未指定有效的支承端。";
                return false;
            }
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null
                || bearing == null)
            {
                error = "所选支承不存在或当前工程没有可管理的曲轴系支承。";
                return false;
            }
            if (!IsManagedShaftSupport(bearing, root, system))
            {
                error = "所选对象不属于当前曲轴系的可用支承，未修改。";
                return false;
            }
            if (bearing.IsShaftReserve)
            {
                error = "备用支承保留数据，先“从备用恢复”，再选择端。";
                return false;
            }

            ShaftSupportPickerSnapshot snapshot = CaptureShaftSupportPickerSnapshot();
            if (!snapshot.HasContext)
            {
                error = snapshot.Error;
                return false;
            }
            if (!ContainsReference(snapshot.Active, bearing))
            {
                error = "所选对象不在当前可用支承列表中，未修改。";
                return false;
            }
            if (IsShaftSupportAssembledCore(bearing, root, system, page))
            {
                error = "所选支承已装配，不能重新指定端。";
                return false;
            }
            int currentEnd = ResolveShaftSupportEndCore(bearing, root, system, page);
            if (currentEnd != 0)
            {
                error = "所选支承已指定为" + (currentEnd == 1 ? "左端" : "右端") + "，未重复指定。";
                return false;
            }

            string role = side == 1 ? "左端" : "右端";
            ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
            if (state.Ambiguous)
            {
                error = role + "存在多个有效对象，未修改。";
                return false;
            }
            if (state.Mounted.Count > 0)
            {
                error = role + "已装配支承，不能指定其他对象。";
                return false;
            }
            if (state.Designated.Count > 0)
            {
                error = role + "已有未装配支承，先继续它或设为备用。";
                return false;
            }

            // 只指定机械端角色，不修改类型、参数、用户命名或保存键。
            bearing.ShaftEndRole = side;
            RefreshShaftSupportEndStatusSafe();
            return true;
        }

        internal bool TryMountShaftSupport(CTANBearing? bearing, int side, out string error)
        {
            error = string.Empty;
            if (side != 1 && side != 2)
            {
                error = "未指定有效的支承端。";
                return false;
            }
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null
                || bearing == null)
            {
                error = "所选支承不存在或当前工程没有可管理的曲轴系支承。";
                return false;
            }
            if (!IsManagedShaftSupport(bearing, root, system))
            {
                error = "所选对象不属于当前曲轴系的可用支承，未定位装配。";
                return false;
            }
            if (bearing.IsShaftReserve)
            {
                error = "备用支承保留数据，不参与计算，也未定位装配。";
                return false;
            }

            ShaftSupportPickerSnapshot snapshot = CaptureShaftSupportPickerSnapshot();
            if (!snapshot.HasContext)
            {
                error = snapshot.Error;
                return false;
            }
            if (!ContainsReference(snapshot.Active, bearing))
            {
                error = "所选对象不在当前可用支承列表中，未定位装配。";
                return false;
            }
            if (IsShaftSupportAssembledCore(bearing, root, system, page))
            {
                error = "所选支承已装配，不允许重复装配。";
                return false;
            }
            int currentEnd = ResolveShaftSupportEndCore(bearing, root, system, page);
            string role = side == 1 ? "左端" : "右端";
            if (currentEnd != side)
            {
                error = "所选支承未指定为" + role + "，未定位装配。";
                return false;
            }

            ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
            if (state.Ambiguous)
            {
                error = role + "存在多个有效对象，未定位装配。";
                return false;
            }
            if (state.Mounted.Count > 0)
            {
                error = role + "已装配支承，不允许重复装配。";
                return false;
            }
            if (state.Designated.Count != 1 || !ReferenceEquals(state.Designated[0], bearing))
            {
                error = "所选对象不是" + role + "当前未装配支承，未定位装配。";
                return false;
            }

            bool mounted;
            try
            {
                // 直接定位这一个真实对象，不允许改选其他零件。
                mounted = page.MountEndSupport(bearing, side);
            }
            catch (Exception ex)
            {
                error = "定位装配失败：" + ex.Message;
                return false;
            }
            if (!mounted)
            {
                error = "定位装配未完成：请检查支承选型、几何参数和定位面后重试。";
                return false;
            }
            if (!IsShaftSupportAssembledCore(bearing, root, system, page))
            {
                error = "定位装配未确认到真实装配关系，请检查二维装配。";
                return false;
            }
            if (ResolveShaftSupportEndCore(bearing, root, system, page) != side)
            {
                error = "定位装配后未能确认到" + role + "，请检查装配位置。";
                return false;
            }

            RefreshShaftSupportEndStatusSafe();
            return true;
        }

        internal bool TryMoveUnassignedShaftSupportsToReserve(
            List<CTANBearing>? snapshotUnassigned,
            out int movedCount,
            out string error)
        {
            movedCount = 0;
            error = string.Empty;
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null)
            {
                error = "当前工程没有可管理的曲轴系支承。";
                return false;
            }
            if (snapshotUnassigned == null || snapshotUnassigned.Count == 0)
            {
                error = "没有待分配支承。";
                return false;
            }

            var targets = new List<CTANBearing>();
            foreach (CTANBearing? bearing in snapshotUnassigned)
            {
                if (bearing == null)
                {
                    error = "待分配列表中有无效对象，未修改。";
                    return false;
                }
                if (ContainsReference(targets, bearing))
                    continue;
                if (bearing.IsShaftReserve)
                {
                    error = "有待分配支承已是备用，未修改。";
                    return false;
                }
                if (!IsManagedShaftSupport(bearing, root, system))
                {
                    error = "有待分配支承已不属于当前曲轴系，未修改。";
                    return false;
                }
                if (IsShaftSupportAssembledCore(bearing, root, system, page))
                {
                    error = "有待分配支承已装配，未修改。";
                    return false;
                }
                if (bearing.ShaftEndRole != 0
                    || ResolveShaftSupportEndCore(bearing, root, system, page) != 0)
                {
                    error = "有待分配支承已指定端，未修改。";
                    return false;
                }
                targets.Add(bearing);
            }
            if (targets.Count == 0)
            {
                error = "没有待分配支承。";
                return false;
            }

            ShaftSupportPickerSnapshot current = CaptureShaftSupportPickerSnapshot();
            if (!current.HasContext)
            {
                error = current.Error;
                return false;
            }
            foreach (CTANBearing bearing in targets)
            {
                if (!ContainsReference(current.Active, bearing)
                    || !ContainsReference(current.Unassigned, bearing)
                    || bearing.IsShaftReserve
                    || bearing.ShaftEndRole != 0
                    || IsShaftSupportAssembledCore(bearing, root, system, page)
                    || ResolveShaftSupportEndCore(bearing, root, system, page) != 0)
                {
                    error = "待分配状态已变化，未修改。";
                    return false;
                }
            }

            var prior = new List<(CTANBearing Bearing, bool IsReserve, int Role)>();
            try
            {
                foreach (CTANBearing bearing in targets)
                {
                    prior.Add((bearing, bearing.IsShaftReserve, bearing.ShaftEndRole));
                    bearing.IsShaftReserve = true;
                    bearing.ShaftEndRole = 0;
                }
            }
            catch (Exception ex)
            {
                for (int i = prior.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        prior[i].Bearing.IsShaftReserve = prior[i].IsReserve;
                        prior[i].Bearing.ShaftEndRole = prior[i].Role;
                    }
                    catch
                    {
                        // 撤销已改对象；继续恢复其余对象。
                    }
                }
                error = "批量转为备用失败，已撤销全部更改：" + ex.Message;
                return false;
            }

            movedCount = targets.Count;
            RefreshShaftSupportEndStatusSafe();
            return true;
        }

        internal bool TrySetShaftSupportReserve(CTANBearing? bearing, bool reserve, out string error)
        {
            error = string.Empty;
            if (!TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null
                || bearing == null)
            {
                error = "所选支承不存在或当前工程没有可管理的曲轴系支承。";
                return false;
            }
            if (!IsManagedShaftSupport(bearing, root, system))
            {
                error = "所选对象不属于当前曲轴系的可用支承，未修改。";
                return false;
            }

            if (reserve)
            {
                if (bearing.IsShaftReserve)
                {
                    error = "该支承已是备用。";
                    return false;
                }
                if (IsShaftSupportAssembledCore(bearing, root, system, page))
                {
                    error = "已装配支承不能设为备用；请先使用原有“卸下轴承（保留参数）”。";
                    return false;
                }
                ShaftSupportPickerSnapshot snapshot = CaptureShaftSupportPickerSnapshot();
                if (!snapshot.HasContext)
                {
                    error = snapshot.Error;
                    return false;
                }
                if (!ContainsReference(snapshot.Active, bearing))
                {
                    error = "该对象不在当前可用支承列表中，未设为备用。";
                    return false;
                }
                bearing.IsShaftReserve = true;
                bearing.ShaftEndRole = 0;
                RefreshShaftSupportEndStatusSafe();
                return true;
            }

            if (!bearing.IsShaftReserve)
            {
                error = "该支承当前不是备用。";
                return false;
            }
            if (IsShaftSupportAssembledCore(bearing, root, system, page))
            {
                error = "备用对象存在已装配关系，未恢复；请先检查二维装配。";
                return false;
            }
            bearing.IsShaftReserve = false;
            bearing.ShaftEndRole = 0;
            RefreshShaftSupportEndStatusSafe();
            return true;
        }

        internal void ShowShaftSupportNotice(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;
            try
            {
                ShowShellStatusNotice(message.Trim());
            }
            catch
            {
                // 状态栏提示失败不影响已完成的模型操作与窗口刷新。
            }
        }

        private bool TryGetShaftSupportContext(
            out CTANRVSet? root,
            out CTANCrankShaftSystem? system,
            out CTANGirderPage? page)
        {
            root = mRVElementSet;
            system = root?.mCrankShaftSystem;
            page = system?.mCrankShaft?.mShaftDesignPage;
            return root != null && system != null && page != null;
        }

        private bool IsManagedShaftSupport(
            CTANBearing? bearing,
            CTANRVSet? root,
            CTANCrankShaftSystem? system)
        {
            if (bearing == null || root == null || system == null)
                return false;
            if (!ReferenceEquals(root.mCrankShaftSystem, system))
                return false;
            if (bearing is CTANSlewingBearing)
                return false;
            if (system.mBearingList == null)
                return false;

            int listMatches = 0;
            foreach (CTANBearing? candidate in system.mBearingList)
            {
                if (ReferenceEquals(candidate, bearing))
                    listMatches++;
            }
            if (listMatches != 1)
                return false;
            if (bearing.mBelongedSet != null
                && !ReferenceEquals(bearing.mBelongedSet, root))
            {
                return false;
            }
            if (ShaftAssemblyLinks.IsFixedMainModelPage(bearing, root))
                return false;
            CTANMainBearing? mainBearing = root.mMainBearing;
            if (mainBearing?.mBearingList != null)
            {
                foreach (CTANBearing? candidate in mainBearing.mBearingList)
                {
                    if (ReferenceEquals(candidate, bearing))
                        return false;
                }
            }
            return true;
        }

        private List<CTANBearing> GetActiveShaftSupportsCore(
            CTANRVSet root,
            CTANCrankShaftSystem system)
        {
            var result = new List<CTANBearing>();
            List<CTANBearing>? active = system.ActiveShaftSupports();
            if (active == null)
            {
                active = new List<CTANBearing>();
                if (system.mBearingList != null)
                {
                    foreach (CTANBearing? candidate in system.mBearingList)
                    {
                        if (candidate != null && !candidate.IsShaftReserve)
                            AddUniqueReference(active, candidate);
                    }
                }
            }
            foreach (CTANBearing? candidate in active)
            {
                if (candidate == null || candidate.IsShaftReserve)
                    continue;
                if (!IsManagedShaftSupport(candidate, root, system))
                    continue;
                AddUniqueReference(result, candidate);
            }
            return result;
        }

        private List<CTANBearing> GetReserveShaftSupportsCore(
            CTANRVSet root,
            CTANCrankShaftSystem system)
        {
            var result = new List<CTANBearing>();
            if (system.mBearingList == null)
                return result;
            foreach (CTANBearing? candidate in system.mBearingList)
            {
                if (candidate == null || !candidate.IsShaftReserve)
                    continue;
                if (!IsManagedShaftSupport(candidate, root, system))
                    continue;
                AddUniqueReference(result, candidate);
            }
            return result;
        }

        private ShaftSupportPickerEndState InspectShaftSupportEndCore(
            int side,
            CTANRVSet root,
            CTANCrankShaftSystem system,
            CTANGirderPage page,
            List<CTANBearing> active)
        {
            var state = new ShaftSupportPickerEndState();
            foreach (CTANBearing? candidate in active)
            {
                if (candidate == null || candidate.IsShaftReserve)
                    continue;
                if (!IsManagedShaftSupport(candidate, root, system))
                    continue;
                if (ResolveShaftSupportEndCore(candidate, root, system, page) != side)
                    continue;
                if (IsShaftSupportAssembledCore(candidate, root, system, page))
                    AddUniqueReference(state.Mounted, candidate);
                else
                    AddUniqueReference(state.Designated, candidate);
            }
            return state;
        }

        private bool IsShaftSupportAssembledCore(
            CTANBearing bearing,
            CTANRVSet root,
            CTANCrankShaftSystem system,
            CTANGirderPage page)
        {
            return ShaftAssemblyLinks.IsPageAssembledOnShaft(
                bearing,
                system,
                page.currentShaft,
                root);
        }

        private int ResolveShaftSupportEndCore(
            CTANBearing bearing,
            CTANRVSet root,
            CTANCrankShaftSystem system,
            CTANGirderPage page)
        {
            if (!IsManagedShaftSupport(bearing, root, system))
                return 0;
            int end = page.SupportEndOf(bearing);
            return end == 1 || end == 2 ? end : 0;
        }

        private int ResolvePickerSupportEnd(CTANBearing? bearing)
        {
            if (bearing == null
                || !TryGetShaftSupportContext(
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? system,
                    out CTANGirderPage? page)
                || root == null
                || system == null
                || page == null)
            {
                return 0;
            }
            return ResolveShaftSupportEndCore(bearing, root, system, page);
        }

        private void RefreshShaftSupportEndStatusSafe()
        {
            try
            {
                if (TryGetShaftSupportContext(
                        out _,
                        out CTANCrankShaftSystem? system,
                        out CTANGirderPage? page)
                    && page != null)
                {
                    page.RefreshEndSupportStatus();
                }
            }
            catch
            {
                // 状态文字刷新失败不掩盖已经完成的模型修改。
            }
            try
            {
                MarkProjectModelChanged();
            }
            catch
            {
                // 项目脏标记失败不影响当前支承操作结果。
            }
        }

        private static bool ContainsReference(List<CTANBearing> list, CTANBearing bearing)
        {
            foreach (CTANBearing candidate in list)
            {
                if (ReferenceEquals(candidate, bearing))
                    return true;
            }
            return false;
        }

        private static void AddUniqueReference(List<CTANBearing> list, CTANBearing bearing)
        {
            if (!ContainsReference(list, bearing))
                list.Add(bearing);
        }
    }
}
