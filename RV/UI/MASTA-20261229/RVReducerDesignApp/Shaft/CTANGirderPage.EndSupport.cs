using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using RVReducerDesignApp.TANUI;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 曲轴左右端支承的定位解析、指定对象装配与状态刷新。
    /// 端位约定：左端=1，右端=2，未指定=0；判断端位一律基于真实几何/真实轴段，
    /// 不用“轴承1~4”等名称或序号推断。
    /// </summary>
    public partial class CTANGirderPage
    {
        private const int EndSupportLeft = 1;
        private const int EndSupportRight = 2;
        private string? mLastShaftEndSupportStatusText;

        private static string GetEndSupportSideName(int side)
        {
            return side == EndSupportLeft ? "左端" : side == EndSupportRight ? "右端" : "未指定端";
        }

        private static string GetEndSupportSideRoleName(int side)
        {
            return side == EndSupportLeft ? "左端支承" : side == EndSupportRight ? "右端支承" : "端部支承";
        }

        private CTANRVSet? ResolveEndSupportRoot()
        {
            return ParentCrankShaft?.mBelongedSet;
        }

        private CTANCrankShaftSystem? ResolveEndSupportSystem(CTANRVSet? root)
        {
            return ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;
        }

        /// <summary>
        /// 解析支承所属端位：已装支承只看真实图形几何；未装支承先看显式 ShaftEndRole，
        /// 再看既有明确定位参数（如卸下的圆锥滚子轴承）。无法唯一确定返回 0，不按名称猜测。
        /// </summary>
        internal int SupportEndOf(CTANBearing bearing)
        {
            if (bearing == null || bearing.IsShaftReserve)
                return 0;

            CTANRVSet? root = ResolveEndSupportRoot();
            CTANCrankShaftSystem? sys = ResolveEndSupportSystem(root);
            if (sys == null || !IsCurrentCrankSupportBearing(bearing, root, sys))
                return 0;

            if (bearing.CanvasGraphic is DrawBearing graphic)
            {
                return TryResolveEndSupportSideFromPlacement(
                    graphic.BaseFace,
                    graphic.BaseOffsetX,
                    graphic.BaseWidth,
                    out int mountedSide,
                    out _)
                    ? mountedSide
                    : 0;
            }

            if (bearing.ShaftEndRole == EndSupportLeft || bearing.ShaftEndRole == EndSupportRight)
                return bearing.ShaftEndRole;

            if (TryReadEndSupportDictPlacement(bearing, out int face, out double offset, out double width)
                && TryResolveEndSupportSideFromPlacement(face, offset, width, out int dictSide, out _))
            {
                return dictSide;
            }

            return 0;
        }

        /// <summary>
        /// 返回支承真实类型与主要尺寸；缺少有效类型/尺寸时返回“待选型”。
        /// </summary>
        internal static string DescribeEndSupport(CTANBearing bearing)
        {
            if (bearing == null)
                return "待选型";
            if (!TryReadEndSupportPrimaryGeometry(
                bearing,
                out int typeId,
                out string typeName,
                out double inner,
                out double outer,
                out double width))
            {
                return "待选型";
            }

            string sizeText;
            if (typeId == CTANBearing.NeedleBearing)
            {
                sizeText = "Fw=" + AxisSectionInput.FormatNumber(inner)
                    + "，Ew=" + AxisSectionInput.FormatNumber(outer)
                    + "，Bc=" + AxisSectionInput.FormatNumber(width) + " mm";
            }
            else if (typeId == CTANBearing.TaperedRollerBearing)
            {
                sizeText = "d=" + AxisSectionInput.FormatNumber(inner)
                    + "，D=" + AxisSectionInput.FormatNumber(outer)
                    + "，T=" + AxisSectionInput.FormatNumber(width) + " mm";
            }
            else
            {
                sizeText = "d=" + AxisSectionInput.FormatNumber(inner)
                    + "，D=" + AxisSectionInput.FormatNumber(outer)
                    + "，B=" + AxisSectionInput.FormatNumber(width) + " mm";
            }
            return typeName + "（" + sizeText + "）";
        }

        /// <summary>
        /// 将指定支承对象定位装配到指定端位。仅把该对象传入原定位对话框，
        /// 校验项目归属、未装、非备用、端位未占用与实际轴向定位；取消或失败不写入。
        /// </summary>
        internal bool MountEndSupport(CTANBearing bearing, int side)
        {
            if (!TryValidateEndSupportMountTarget(
                bearing,
                side,
                out CTANRVSet? root,
                out CTANCrankShaftSystem? sys,
                out string targetError))
            {
                SetAxisInputStatus("左右端支承：" + targetError, true);
                return false;
            }

            string sideLabel = GetEndSupportSideRoleName(side);
            UITANInsertSymmetryComponent dialog = new UITANInsertSymmetryComponent();
            dialog.AssignedShaftSystem = sys;
            dialog.SetFixedBearingEnd(bearing, side);
            dialog.SelectionValidator = page =>
            {
                if (page is not CTANBearing selected || !ReferenceEquals(selected, bearing))
                    return "所选零部件不是当前端位指定的支承对象。";
                if (!TryValidateEndSupportMountTarget(bearing, side, out _, out _, out string validationError))
                    return validationError;
                return null;
            };
            dialog.PlacementValidator = (page, face, distance, width) =>
                ValidateEndSupportPlacement(bearing, side, face, distance, width);
            dialog.ShowDialog();
            if (!dialog.IsAssignComponent || dialog.ValidatedRequest == null)
                return false;

            ShaftAssemblyRequest request = dialog.ValidatedRequest;
            if (!ReferenceEquals(request.Page, bearing))
            {
                SetAxisInputStatus("左右端支承：装配失败，定位对象与所选支承不一致。", true);
                return false;
            }
            if (!TryValidateEndSupportMountTarget(bearing, side, out root, out sys, out string revalidateError))
            {
                SetAxisInputStatus("左右端支承：" + revalidateError, true);
                return false;
            }
            string placementError = ValidateEndSupportPlacement(
                bearing,
                side,
                request.AssembleFaceType,
                request.AssembleDistance,
                request.GeometryWidth) ?? string.Empty;
            if (!string.IsNullOrEmpty(placementError))
            {
                SetAxisInputStatus("左右端支承：" + placementError, true);
                return false;
            }

            DrawBearing newDrawBearing = CreateDrawBearingFromRequest(request);
            ShaftAssemblyLinks.ApplyBearingRequestToPage(bearing, request);
            bearing.CanvasGraphic = newDrawBearing;
            currentShaft!.Bearings.Add(newDrawBearing);
            ShaftAssemblyLinks.RenumberShaftComponents(currentShaft);
            ShaftAssemblyLinks.EnsureBearingPageReady(bearing, root, sys);
            ShaftAssemblyLinks.AssignPageToShaft(bearing, sys);
            bearing.ShaftEndRole = side;
            CompleteShaftAssemblyMutation();
            ApplyEndSupportStatus(force: true);
            (Window.GetWindow(this) as MainWindow)?.RefreshShaftSupportUi();
            return true;
        }

        /// <summary>
        /// 刷新图下支承状态：真实反映左右端空位/待处理/已装；只替换旧支承提示，
        /// 不清除与支承无关的用户输入错误。
        /// </summary>
        internal void RefreshEndSupportStatus()
        {
            ApplyEndSupportStatus(force: false);
        }

        private void ApplyEndSupportStatus(bool force)
        {
            if (AxisInputStatus == null)
                return;
            if (!force && !IsShaftEndSupportStatusText(AxisInputStatus.Text))
                return;
            string summary = BuildEndSupportStatusSummary();
            SetAxisInputStatus(summary, false);
            mLastShaftEndSupportStatusText = summary;
        }

        private bool IsShaftEndSupportStatusText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;
            if (!string.IsNullOrEmpty(mLastShaftEndSupportStatusText)
                && string.Equals(text, mLastShaftEndSupportStatusText, StringComparison.Ordinal))
            {
                return true;
            }
            return text!.IndexOf("支承参数", StringComparison.Ordinal) >= 0
                || text.IndexOf("装配已有轴承", StringComparison.Ordinal) >= 0
                || text.IndexOf("所有支承均已装配", StringComparison.Ordinal) >= 0
                || text.IndexOf("已有支承未装配", StringComparison.Ordinal) >= 0
                || text.IndexOf("卸下所选支承", StringComparison.Ordinal) >= 0
                || text.IndexOf("已装配所选轴承", StringComparison.Ordinal) >= 0
                || text.IndexOf("左右端支承", StringComparison.Ordinal) >= 0
                || text.IndexOf("支承装配", StringComparison.Ordinal) >= 0;
        }

        private string BuildEndSupportStatusSummary()
        {
            CTANRVSet? root = ResolveEndSupportRoot();
            CTANCrankShaftSystem? sys = ResolveEndSupportSystem(root);
            if (sys == null)
                return "左右端支承：当前没有可用的曲轴系。";
            string left = BuildSingleEndSupportStatus(EndSupportLeft, root, sys);
            string right = BuildSingleEndSupportStatus(EndSupportRight, root, sys);
            return "左右端支承：左端 " + left + "；右端 " + right + "。";
        }

        private string BuildSingleEndSupportStatus(
            int side,
            CTANRVSet? root,
            CTANCrankShaftSystem sys)
        {
            List<CTANBearing> activeSupports =
                sys.ActiveShaftSupports() ?? new List<CTANBearing>();
            CTANBearing? matched = null;
            int matchCount = 0;
            foreach (CTANBearing candidate in activeSupports)
            {
                if (candidate == null || candidate.IsShaftReserve)
                    continue;
                if (SupportEndOf(candidate) != side)
                    continue;
                matched = candidate;
                matchCount++;
            }

            if (matchCount == 0)
                return "空位";
            if (matchCount > 1)
            {
                return "待处理（同端存在 "
                    + matchCount.ToString(CultureInfo.InvariantCulture)
                    + " 个支承，需消除冲突）";
            }

            bool mounted = matched != null
                && (matched.CanvasGraphic != null
                    || ShaftAssemblyLinks.IsPageAssembledOnShaft(matched, sys, currentShaft, root));
            string description = DescribeEndSupport(matched!);
            return mounted ? "已装：" + description : "待处理：" + description;
        }

        private void OpenShaftSupportsFromShaftPage(CTANBearing? preferredSupport)
        {
            MainWindow? mainWindow = Window.GetWindow(this) as MainWindow;
            if (mainWindow == null)
            {
                SetAxisInputStatus("左右端支承：当前主窗口不可用，无法打开左右端支承管理。", true);
                return;
            }
            CTANBearing? selectedSupport = ResolveCurrentOrdinarySupport(preferredSupport);
            mainWindow.OpenShaftSupports(0, selectedSupport);
        }

        private CTANBearing? ResolveCurrentOrdinarySupport(CTANBearing? preferredSupport)
        {
            CTANRVSet? root = ResolveEndSupportRoot();
            CTANCrankShaftSystem? sys = ResolveEndSupportSystem(root);
            if (sys == null)
                return null;
            if (preferredSupport != null
                && IsCurrentCrankSupportBearing(preferredSupport, root, sys))
            {
                return preferredSupport;
            }
            MainWindow? mainWindow = Window.GetWindow(this) as MainWindow;
            CTANBasicContentPageObj? selected = mainWindow?.GetSelectedShaftTreePageObject();
            if (selected is CTANBearing selectedBearing
                && IsCurrentCrankSupportBearing(selectedBearing, root, sys))
            {
                return selectedBearing;
            }
            return null;
        }

        private bool TryValidateEndSupportMountTarget(
            CTANBearing? bearing,
            int side,
            out CTANRVSet? root,
            out CTANCrankShaftSystem? sys,
            out string error)
        {
            root = ResolveEndSupportRoot();
            sys = ResolveEndSupportSystem(root);
            error = string.Empty;

            if (side != EndSupportLeft && side != EndSupportRight)
            {
                error = "未指定有效的支承端位（左端=1，右端=2）。";
                return false;
            }
            if (bearing == null)
            {
                error = "未找到要装配的支承对象。";
                return false;
            }
            if (root == null || sys == null)
            {
                error = "当前没有可用的曲轴系。";
                return false;
            }
            if (root.mCrankShaftSystem != null && !ReferenceEquals(root.mCrankShaftSystem, sys))
            {
                error = "所选轴承不属于当前工程的曲轴系。";
                return false;
            }
            if (bearing is CTANSlewingBearing)
            {
                error = "摆线轮配套滚针轴承不能作为端部支承装配。";
                return false;
            }
            if (bearing.mBelongedSet != null && !ReferenceEquals(bearing.mBelongedSet, root))
            {
                error = "所选支承不属于当前工程。";
                return false;
            }
            if (bearing.mBelongedShaftPage is CTANCrankShaftSystem belongedSystem
                && !ReferenceEquals(belongedSystem, sys))
            {
                error = "所选支承归属于其它曲轴系，无法装配。";
                return false;
            }
            if (sys.mBearingList == null || !sys.mBearingList.Contains(bearing))
            {
                error = "所选轴承不在当前曲轴系的支承列表中。";
                return false;
            }
            int matches = 0;
            foreach (CTANBearing candidate in sys.mBearingList)
            {
                if (ReferenceEquals(candidate, bearing))
                    matches++;
            }
            if (matches != 1)
            {
                error = "当前曲轴系的支承列表中存在重复或缺失的所选支承引用。";
                return false;
            }
            if (ShaftAssemblyLinks.IsFixedMainModelPage(bearing, root))
            {
                error = "不能装配固定主模型中的轴承对象。";
                return false;
            }
            if (bearing.IsShaftReserve)
            {
                error = "所选支承为显式备用，不能直接装配到端位；请取消备用或新建端位支承。";
                return false;
            }
            if (currentShaft == null)
            {
                error = "请先插入轴段后再装配支承。";
                return false;
            }
            if (ShaftAssemblyLinks.IsPageAssembledOnShaft(bearing, sys, currentShaft, root)
                || bearing.CanvasGraphic != null)
            {
                error = "所选支承已装配；如需调整定位请先卸下（保留参数）。";
                return false;
            }

            List<CTANBearing> activeSupports =
                sys.ActiveShaftSupports() ?? new List<CTANBearing>();
            string sideRoleName = GetEndSupportSideRoleName(side);
            foreach (CTANBearing other in activeSupports)
            {
                if (other == null || ReferenceEquals(other, bearing) || other.IsShaftReserve)
                    continue;
                if (!IsCurrentCrankSupportBearing(other, root, sys))
                    continue;
                if (SupportEndOf(other) != side)
                    continue;
                string otherHeader = other.mTreeViewItem?.Header?.ToString() ?? string.Empty;
                string otherName = string.IsNullOrWhiteSpace(otherHeader)
                    ? DescribeEndSupport(other)
                    : otherHeader + "（" + DescribeEndSupport(other) + "）";
                error = sideRoleName + "已占用：" + otherName + "；请先卸下或调整为备用后再装配。";
                return false;
            }
            return true;
        }

        private string? ValidateEndSupportPlacement(
            CTANBearing bearing,
            int side,
            int face,
            double distance,
            double width)
        {
            if (!TryValidateEndSupportMountTarget(
                bearing,
                side,
                out CTANRVSet? root,
                out CTANCrankShaftSystem? sys,
                out string targetError))
            {
                return targetError;
            }
            if (face != CTANRVSet.AssembleLeftBaseNotation
                && face != CTANRVSet.AssembleMiddleBaseNotation
                && face != CTANRVSet.AssembleRightBaseNotation)
            {
                return "请选择有效的定位面（左端面/中间点/右端面）。";
            }
            if (!ShaftAssemblyLinks.IsFiniteCoordinate(distance))
                return "请输入有效的定位面距基准面距离（有限数值）。";
            if (!ShaftAssemblyLinks.IsPositiveFinite(width))
                return "所选支承宽度无效，无法校验轴向位置。";
            if (!TryGetStandardShaftLength(out double shaftLength))
                return "当前轴缺少有效轴段长度，无法校验端部支承位置。";
            if (!TryComputeStandardTaperedInterval(
                distance,
                face,
                width,
                out double start,
                out double end,
                out string intervalError))
            {
                return "定位参数无效（" + intervalError + "）；请检查定位面与距基准面距离。";
            }
            double tolerance = 1e-6d * Math.Max(1d, shaftLength);
            if (start < -tolerance || end > shaftLength + tolerance)
            {
                return "定位超出轴长范围（轴长 " + AxisSectionInput.FormatNumber(shaftLength)
                    + " mm，占用区间 [" + AxisSectionInput.FormatNumber(start) + "，"
                    + AxisSectionInput.FormatNumber(end)
                    + "] mm）；请调整定位面或距基准面距离。";
            }
            if (!TryResolveEndSupportSideFromInterval(
                start,
                end,
                shaftLength,
                out int placedSide,
                out string sideError))
            {
                return sideError;
            }
            if (placedSide != side)
            {
                return "当前定位位于" + GetEndSupportSideName(placedSide)
                    + "（占用区间 [" + AxisSectionInput.FormatNumber(start) + "，"
                    + AxisSectionInput.FormatNumber(end) + "] mm，轴长 "
                    + AxisSectionInput.FormatNumber(shaftLength) + " mm，中点 "
                    + AxisSectionInput.FormatNumber(shaftLength / 2d) + " mm），与所选的"
                    + GetEndSupportSideRoleName(side)
                    + "不符；左右端不能装反，请调整定位面或距基准面距离。";
            }

            List<CTANBearing> activeSupports =
                sys!.ActiveShaftSupports() ?? new List<CTANBearing>();
            foreach (CTANBearing other in activeSupports)
            {
                if (other == null || ReferenceEquals(other, bearing) || other.IsShaftReserve)
                    continue;
                if (!IsCurrentCrankSupportBearing(other, root, sys))
                    continue;
                if (!TryGetEndSupportInterval(other, out double otherStart, out double otherEnd))
                    continue;
                double overlap = Math.Min(end, otherEnd) - Math.Max(start, otherStart);
                if (overlap <= tolerance)
                    continue;
                string otherHeader = other.mTreeViewItem?.Header?.ToString() ?? string.Empty;
                string otherLabel = string.IsNullOrWhiteSpace(otherHeader)
                    ? DescribeEndSupport(other)
                    : otherHeader;
                return "当前定位区间 [" + AxisSectionInput.FormatNumber(start) + "，"
                    + AxisSectionInput.FormatNumber(end) + "] mm 与另一端/已有支承“"
                    + otherLabel + "”的区间 [" + AxisSectionInput.FormatNumber(otherStart) + "，"
                    + AxisSectionInput.FormatNumber(otherEnd)
                    + "] mm 重叠；请调整定位面或距基准面距离，避免与另一端重复。";
            }
            return null;
        }

        private bool TryResolveEndSupportSideFromPlacement(
            int face,
            double offsetX,
            double width,
            out int side,
            out string error)
        {
            side = 0;
            error = string.Empty;
            if (!TryGetStandardShaftLength(out double shaftLength))
            {
                error = "当前轴缺少有效轴段长度";
                return false;
            }
            if (!TryComputeStandardTaperedInterval(
                offsetX,
                face,
                width,
                out double start,
                out double end,
                out error))
            {
                return false;
            }
            double tolerance = 1e-6d * Math.Max(1d, shaftLength);
            if (start < -tolerance || end > shaftLength + tolerance)
            {
                error = "支承定位超出轴长范围";
                return false;
            }
            return TryResolveEndSupportSideFromInterval(start, end, shaftLength, out side, out error);
        }

        private static bool TryResolveEndSupportSideFromInterval(
            double start,
            double end,
            double shaftLength,
            out int side,
            out string error)
        {
            side = 0;
            error = string.Empty;
            if (!double.IsFinite(start)
                || !double.IsFinite(end)
                || !double.IsFinite(shaftLength)
                || shaftLength <= 0
                || end < start)
            {
                error = "支承定位区间无效，无法判断左右端。";
                return false;
            }
            double tolerance = 1e-6d * Math.Max(1d, shaftLength);
            double midpoint = shaftLength / 2d;
            if (end <= midpoint - tolerance)
            {
                side = EndSupportLeft;
                return true;
            }
            if (start >= midpoint + tolerance)
            {
                side = EndSupportRight;
                return true;
            }
            error = "支承定位跨越轴长中点（占用区间 ["
                + AxisSectionInput.FormatNumber(start) + "，"
                + AxisSectionInput.FormatNumber(end) + "] mm，轴长 "
                + AxisSectionInput.FormatNumber(shaftLength) + " mm，中点 "
                + AxisSectionInput.FormatNumber(midpoint)
                + " mm），左右端不明确；请调整定位面或距基准面距离，使支承完全位于轴中点左侧或右侧。";
            return false;
        }

        private static bool TryReadEndSupportDictPlacement(
            CTANBearing bearing,
            out int face,
            out double offsetX,
            out double width)
        {
            face = 0;
            offsetX = 0;
            width = 0;
            if (bearing?.mDataStorageDict == null)
                return false;
            if (!ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, "轴承定位面", out double rawFace)
                || !ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, "轴承定位面距基准面距离", out offsetX))
            {
                return false;
            }
            if (!double.IsFinite(rawFace))
                return false;
            double roundedFace = Math.Round(rawFace);
            if (Math.Abs(rawFace - roundedFace) > 1e-6d
                || roundedFace < int.MinValue
                || roundedFace > int.MaxValue)
            {
                return false;
            }
            face = (int)roundedFace;
            if (face != CTANRVSet.AssembleLeftBaseNotation
                && face != CTANRVSet.AssembleMiddleBaseNotation
                && face != CTANRVSet.AssembleRightBaseNotation)
            {
                return false;
            }
            if (!ShaftAssemblyLinks.TryReadBearingType(bearing, out int typeId, out _, out _)
                || !TryGetEndSupportDimensionKeys(typeId, out _, out _, out string widthKey))
                return false;
            if (!ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, widthKey, out width)
                || !ShaftAssemblyLinks.IsPositiveFinite(width))
            {
                return false;
            }
            return true;
        }

        private static bool TryGetEndSupportDimensionKeys(
            int typeId,
            out string innerKey,
            out string outerKey,
            out string widthKey)
        {
            innerKey = string.Empty;
            outerKey = string.Empty;
            widthKey = string.Empty;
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
                return false;
            }
            return true;
        }

        private static bool TryReadEndSupportPrimaryGeometry(
            CTANBearing bearing,
            out int typeId,
            out string typeName,
            out double inner,
            out double outer,
            out double width)
        {
            typeId = 0;
            typeName = string.Empty;
            inner = 0;
            outer = 0;
            width = 0;
            if (bearing?.mDataStorageDict == null
                || !ShaftAssemblyLinks.TryReadBearingType(bearing, out typeId, out typeName, out _)
                || !TryGetEndSupportDimensionKeys(typeId, out string innerKey, out string outerKey, out string widthKey)
                || !ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, innerKey, out inner)
                || !ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, outerKey, out outer)
                || !ShaftAssemblyLinks.TryGetDictValue(bearing.mDataStorageDict, widthKey, out width))
            {
                return false;
            }
            if (!ShaftAssemblyLinks.IsPositiveFinite(inner)
                || !ShaftAssemblyLinks.IsPositiveFinite(outer)
                || !ShaftAssemblyLinks.IsPositiveFinite(width)
                || outer <= inner + 1e-9d)
            {
                return false;
            }
            return true;
        }

        private static bool TryGetEndSupportInterval(
            CTANBearing bearing,
            out double start,
            out double end)
        {
            start = 0;
            end = 0;
            if (bearing == null)
                return false;

            int face;
            double offsetX;
            double width;
            if (bearing.CanvasGraphic is DrawBearing graphic)
            {
                if (!double.IsFinite(graphic.BaseOffsetX)
                    || !double.IsFinite(graphic.BaseWidth)
                    || graphic.BaseWidth <= 0)
                {
                    return false;
                }
                face = graphic.BaseFace;
                offsetX = graphic.BaseOffsetX;
                width = graphic.BaseWidth;
            }
            else if (!TryReadEndSupportDictPlacement(bearing, out face, out offsetX, out width))
            {
                return false;
            }
            return TryComputeStandardTaperedInterval(offsetX, face, width, out start, out end, out _);
        }
    }
}
