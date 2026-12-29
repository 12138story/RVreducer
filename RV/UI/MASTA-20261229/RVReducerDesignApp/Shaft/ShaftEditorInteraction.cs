using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 二维轴系编辑器的交互状态辅助：
    /// - 摆线轮配套滚针的删除保护与成组删除提醒（M03）；
    /// - 图下状态在装配/卸下/树侧刷新后的统一校正（M04）；
    /// - 适应视图模式与用户平移/缩放意图保持（M05）；
    /// - 树侧 exact 图形引用高亮与图元点选反向通知（M07）。
    /// 只处理呈现与交互，不修改任何持久化模型字段。
    /// </summary>
    public partial class CTANGirderPage
    {
        private const string ShaftCompanionNeedleBlockedStatusText =
            "该滚针轴承是摆线轮的配套滚针，不能单独删除；请在图中右键删除对应摆线轮，随摆线轮成组卸下配套滚针。";

        private double mShaftLeftDownScreenX;
        private double mShaftLeftDownScreenY;
        private bool mShaftLeftButtonPending;
        private bool mShaftLeftDragExceeded;
        private CTANBasicContentPageObj? mPendingShaftPickPage;
        private object? mPendingShaftPickGraphic;

        private bool mShaftViewportAutoFitEnabled;
        private bool mShaftViewportUserAdjusted;
        private int mShaftViewportFitRevision;

        private bool mShaftPageHighlightBusy;
        private bool mShaftPartPickNotifyBusy;
        private CTANBasicContentPageObj? mHighlightedShaftPage;
        private object? mHighlightedShaftGraphic;

        private object? mShaftSupportBaselineRoot;
        private object? mShaftSupportBaselineShaft;
        private HashSet<CTANBearing>? mShaftAssembledSupportBaseline;

        #region M07 树侧高亮与图元点选反向通知

        public event Action<CTANBasicContentPageObj>? ShaftPartPicked;

        /// <summary>
        /// 按当前工程中的确切图形引用高亮轴侧树所选页面。
        /// 未装配、页面不属于当前工程或图形引用缺失时清除高亮；
        /// 高亮目标会被记住并在重绘后重新套用。
        /// </summary>
        public void HighlightShaftPage(CTANBasicContentPageObj? page)
        {
            if (mShaftPageHighlightBusy)
                return;

            mShaftPageHighlightBusy = true;
            try
            {
                // 切到部件时彻底清除轴段高亮状态；清除为空时保留当前轴段高亮。
                if (page != null)
                    ResetManualAxisSelectionState();
                mHighlightedShaftPage = page;
                mHighlightedShaftGraphic = null;
                ClearHighlight();

                if (page == null)
                {
                    if (TryResolveCurrentManualAxisSelection(
                        out int manualAxisIndex,
                        out int manualAxisGeometryIndex))
                    {
                        mHighlightedManualAxisIndex = manualAxisIndex;
                        mHighlightedManualAxisGeometryIndex = manualAxisGeometryIndex;
                        mHighlightedManualAxisShaft = currentShaft;
                        ApplyManualAxisHighlightVisual(manualAxisIndex, manualAxisGeometryIndex);
                    }
                    else
                    {
                        ResetManualAxisSelectionState();
                    }
                    return;
                }

                if (!TryResolveShaftPageExactGraphic(page, out object? graphic, out _))
                {
                    mHighlightedShaftPage = null;
                    return;
                }

                mHighlightedShaftGraphic = graphic;
                ApplyShaftPageHighlightVisual(graphic);
            }
            finally
            {
                mShaftPageHighlightBusy = false;
            }
        }

        private void ClearStoredShaftPageHighlightState()
        {
            mHighlightedShaftPage = null;
            mHighlightedShaftGraphic = null;
            ResetManualAxisSelectionState();
        }

        private void ReapplyShaftHighlight()
        {
            if (mShaftPageHighlightBusy)
                return;
            if (mHighlightedShaftPage == null
                && mHighlightedManualAxisIndex < 0
                && mHighlightedManualAxisGeometryIndex < 0
                && mHighlightedShaftGraphic == null)
                return;

            CTANBasicContentPageObj? page = mHighlightedShaftPage;
            int manualAxisIndex = mHighlightedManualAxisIndex;
            int manualAxisGeometryIndex = mHighlightedManualAxisGeometryIndex;
            Shaft? manualAxisShaft = mHighlightedManualAxisShaft;
            object? localGraphic = mHighlightedShaftGraphic;
            ClearHighlight();

            if (page != null)
            {
                ResetManualAxisSelectionState();
                if (!TryResolveShaftPageExactGraphic(page, out object? graphic, out _))
                {
                    ClearStoredShaftPageHighlightState();
                    return;
                }
                mHighlightedShaftGraphic = graphic;
                ApplyShaftPageHighlightVisual(graphic);
                return;
            }

            if (manualAxisIndex >= 0)
            {
                if (!isAutomaticPreviewMode
                    && currentShaft != null
                    && ReferenceEquals(manualAxisShaft, currentShaft)
                    && currentShaft.OriginalAxisSections != null
                    && manualAxisIndex < currentShaft.OriginalAxisSections.Count)
                {
                    int geometryIndex = manualAxisGeometryIndex;
                    if (!IsValidManualAxisGeometry(manualAxisIndex, geometryIndex))
                        geometryIndex = FindFirstManualAxisGeometryIndex(manualAxisIndex);
                    if (geometryIndex >= 0)
                    {
                        mHighlightedManualAxisIndex = manualAxisIndex;
                        mHighlightedManualAxisGeometryIndex = geometryIndex;
                        mHighlightedManualAxisShaft = currentShaft;
                        ApplyManualAxisHighlightVisual(manualAxisIndex, geometryIndex);
                    }
                    else
                    {
                        ResetManualAxisSelectionState();
                    }
                }
                else
                {
                    ResetManualAxisSelectionState();
                }
                return;
            }

            if (localGraphic != null)
            {
                ApplyShaftPageHighlightVisual(localGraphic);
                return;
            }
            ClearStoredShaftPageHighlightState();
        }

        private bool TryResolveShaftPageExactGraphic(
            CTANBasicContentPageObj? page,
            out object? graphic,
            out Shaft.ComponentKey key)
        {
            graphic = null;
            key = default;
            if (page == null || currentShaft == null)
                return false;

            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;
            if (root == null || sys == null)
                return false;

            if (!IsShaftPageInCurrentProject(page, root, sys))
                return false;

            object? pageGraphic = ShaftAssemblyLinks.GetCanvasGraphic(page);
            if (pageGraphic == null)
                return false;

            if (page is CTANCycloidPinion
                && pageGraphic is DrawCycloidWheel cycloidGraphic
                && TryFindReferenceIndex(currentShaft.CycloidWheels, cycloidGraphic, out int cycloidIndex))
            {
                graphic = cycloidGraphic;
                key = new Shaft.ComponentKey(PolygonType.CycloidWheel, cycloidIndex);
                return true;
            }

            if (page is CTANInvGear
                && pageGraphic is DrawGear gearGraphic
                && TryFindReferenceIndex(currentShaft.Gears, gearGraphic, out int gearIndex))
            {
                graphic = gearGraphic;
                key = new Shaft.ComponentKey(PolygonType.Gear, gearIndex);
                return true;
            }

            if (page is CTANBearing
                && pageGraphic is DrawBearing bearingGraphic
                && TryFindReferenceIndex(currentShaft.Bearings, bearingGraphic, out int bearingIndex))
            {
                graphic = bearingGraphic;
                key = new Shaft.ComponentKey(PolygonType.Bearing, bearingIndex);
                return true;
            }

            return false;
        }

        private static bool IsShaftPageInCurrentProject(
            CTANBasicContentPageObj page,
            CTANRVSet root,
            CTANCrankShaftSystem system)
        {
            if (page is CTANInvGear gear)
            {
                return ContainsReference(root.mInvGearPair?.mGears, gear)
                    || ContainsReference(system.mCrankShaftSystemGearList, gear);
            }

            if (page is CTANCycloidPinion cycloid)
            {
                return ContainsReference(root.mCycloidGearPair?.mCycloidPinionList, cycloid)
                    || ContainsReference(system.mCrankShaftSystemCycloidPinionList, cycloid);
            }

            if (page is CTANSlewingBearing slewing)
            {
                return ContainsReference(root.mCycloidGearPair?.mSlewingBearingList, slewing)
                    || ContainsReference(system.mCrankShaftSystemSlewingBearingList, slewing)
                    || ContainsReference<CTANBearing>(system.mBearingList, slewing);
            }

            if (page is CTANBearing bearing)
            {
                if (bearing.mBelongedSet != null && !ReferenceEquals(bearing.mBelongedSet, root))
                    return false;
                return ContainsReference(system.mBearingList, bearing);
            }

            return false;
        }

        private void ApplyShaftPageHighlightVisual(object? graphic)
        {
            if (graphic == null || Pcanvas == null)
                return;

            Canvas? targetCanvas = FindComponentCanvasForExactGraphic(graphic);
            if (targetCanvas == null)
                return;

            // 按真实图元轮廓/实体着色，不使用整块矩形背景冒充零件形状。
            ApplyComponentSelectionVisual(targetCanvas);
            highlightedCanvas = targetCanvas;
        }

        private Canvas? FindComponentCanvasForExactGraphic(object graphic)
        {
            if (Pcanvas == null || currentShaft == null)
                return null;

            PolygonType expectedType;
            int listIndex;
            if (graphic is DrawCycloidWheel
                && TryFindReferenceIndex(currentShaft.CycloidWheels, (DrawCycloidWheel)graphic, out listIndex))
            {
                expectedType = PolygonType.CycloidWheel;
            }
            else if (graphic is DrawGear
                && TryFindReferenceIndex(currentShaft.Gears, (DrawGear)graphic, out listIndex))
            {
                expectedType = PolygonType.Gear;
            }
            else if (graphic is DrawBearing
                && TryFindReferenceIndex(currentShaft.Bearings, (DrawBearing)graphic, out listIndex))
            {
                expectedType = PolygonType.Bearing;
            }
            else
            {
                return null;
            }

            int graphicBaseIndex = (graphic as DrawBase)?.BaseIndex ?? listIndex;
            foreach (UIElement child in Pcanvas.Children)
            {
                if (child is not Canvas canvas
                    || ReferenceEquals(canvas, annotationCanvas)
                    || canvas.Tag is not Shaft.ComponentKey key
                    || key.Type != expectedType)
                {
                    continue;
                }

                if (key.Index == listIndex || key.Index == graphicBaseIndex)
                    return canvas;

                if (Shaft.componentDict.TryGetValue(key, out DrawBase? mapped)
                    && ReferenceEquals(mapped, graphic))
                {
                    return canvas;
                }
            }

            return null;
        }

        private bool TryGetCurrentShaftGraphicByKey(Shaft.ComponentKey key, out object? graphic)
        {
            graphic = null;
            if (currentShaft == null)
                return false;

            switch (key.Type)
            {
                case PolygonType.Bearing:
                    if (key.Index >= 0 && key.Index < currentShaft.Bearings.Count)
                        graphic = currentShaft.Bearings[key.Index];
                    break;
                case PolygonType.Gear:
                    if (key.Index >= 0 && key.Index < currentShaft.Gears.Count)
                        graphic = currentShaft.Gears[key.Index];
                    break;
                case PolygonType.CycloidWheel:
                    if (key.Index >= 0 && key.Index < currentShaft.CycloidWheels.Count)
                        graphic = currentShaft.CycloidWheels[key.Index];
                    break;
                case PolygonType.Axis:
                    if (key.Index >= 0 && key.Index < currentShaft.OriginalAxisSections.Count)
                        graphic = currentShaft.OriginalAxisSections[key.Index];
                    break;
            }

            if (graphic == null && Shaft.componentDict.TryGetValue(key, out DrawBase? mapped))
                graphic = mapped;

            return graphic != null;
        }

        private CTANBasicContentPageObj? FindExactShaftAliasPageForGraphic(object? graphic)
        {
            if (graphic == null || currentShaft == null)
                return null;

            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;
            if (root == null || sys == null)
                return null;

            if (graphic is DrawCycloidWheel cycloidGraphic
                && ContainsReference(currentShaft.CycloidWheels, cycloidGraphic))
            {
                return FindPageByExactGraphic(sys.mCrankShaftSystemCycloidPinionList, graphic)
                    ?? FindPageByExactGraphic(root.mCycloidGearPair?.mCycloidPinionList, graphic);
            }

            if (graphic is DrawGear gearGraphic
                && ContainsReference(currentShaft.Gears, gearGraphic))
            {
                return FindPageByExactGraphic(sys.mCrankShaftSystemGearList, graphic)
                    ?? FindPageByExactGraphic(root.mInvGearPair?.mGears, graphic);
            }

            if (graphic is DrawBearing bearingGraphic
                && ContainsReference(currentShaft.Bearings, bearingGraphic))
            {
                return FindPageByExactGraphic(sys.mCrankShaftSystemSlewingBearingList, graphic)
                    ?? FindPageByExactGraphic(sys.mBearingList, graphic)
                    ?? FindPageByExactGraphic(root.mCycloidGearPair?.mSlewingBearingList, graphic);
            }

            return null;
        }

        private static bool ContainsReference<T>(IEnumerable<T>? list, T? target) where T : class
        {
            if (list == null || target == null)
                return false;
            foreach (T? item in list)
            {
                if (ReferenceEquals(item, target))
                    return true;
            }
            return false;
        }

        private static bool TryFindReferenceIndex<T>(IReadOnlyList<T>? list, T? target, out int index) where T : class
        {
            index = -1;
            if (list == null || target == null)
                return false;
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target))
                {
                    index = i;
                    return true;
                }
            }
            return false;
        }

        private static T? FindPageByExactGraphic<T>(
            IEnumerable<T>? pages,
            object? graphic) where T : CTANBasicContentPageObj
        {
            if (pages == null || graphic == null)
                return null;
            foreach (T? page in pages)
            {
                if (page != null && ReferenceEquals(ShaftAssemblyLinks.GetCanvasGraphic(page), graphic))
                    return page;
            }
            return null;
        }

        private void PreparePendingShaftCanvasPick(Shaft.ComponentKey key)
        {
            mPendingShaftPickPage = null;
            mPendingShaftPickGraphic = null;
            if (!TryGetCurrentShaftGraphicByKey(key, out object? graphic) || graphic == null)
                return;

            mPendingShaftPickGraphic = graphic;
            mPendingShaftPickPage = FindExactShaftAliasPageForGraphic(graphic);
        }

        private void NotifyShaftPartPickedFromCanvas(CTANBasicContentPageObj? page)
        {
            if (page == null || mShaftPartPickNotifyBusy || mShaftPageHighlightBusy)
                return;

            mShaftPartPickNotifyBusy = true;
            try
            {
                ShaftPartPicked?.Invoke(page);
            }
            finally
            {
                mShaftPartPickNotifyBusy = false;
            }
        }

        #endregion

        #region M03 摆线轮配套滚针保护与成组删除

        private bool IsCycloidCompanionNeedleGraphic(DrawBearing? graphic)
        {
            if (graphic == null)
                return false;

            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;
            if (root == null && sys == null)
                return false;

            List<CTANBasicContentPageObj> linkedPages =
                ShaftAssemblyLinks.FindPagesByCanvasGraphic(graphic, root, sys);
            if (linkedPages.Any(page => page is CTANSlewingBearing))
                return true;

            // 普通用户滚针支承/其它轴承页面必须按普通轴承流程处理，不能被误判为摆线轮配套滚针。
            if (linkedPages.Any(page => page is CTANBearing))
                return false;

            return false;
        }

        private void ShowCompanionNeedleDeleteGuidance(DrawBearing? needle)
        {
            _ = needle;
            SetAxisInputStatus(ShaftCompanionNeedleBlockedStatusText, true);
        }

        private bool CycloidHasCompanionNeedles(DrawCycloidWheel? cycloid)
        {
            if (cycloid == null)
                return false;
            List<CTANSlewingBearing> associatedBearings = new List<CTANSlewingBearing>();
            List<DrawBearing> associatedGraphics = new List<DrawBearing>();
            CollectCycloidCompanionNeedles(cycloid, associatedBearings, associatedGraphics);
            return associatedBearings.Count > 0 || associatedGraphics.Count > 0;
        }

        private void CollectCycloidCompanionNeedles(
            DrawCycloidWheel? cycloid,
            List<CTANSlewingBearing> associatedBearings,
            List<DrawBearing> associatedGraphics)
        {
            if (cycloid == null || currentShaft == null)
                return;

            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;

            List<CTANBasicContentPageObj> cycloidPages =
                ShaftAssemblyLinks.FindPagesByCanvasGraphic(cycloid, root, sys);
            foreach (CTANBasicContentPageObj cycloidPage in cycloidPages)
            {
                if (cycloidPage is not CTANCycloidPinion cycloidPinion)
                    continue;
                foreach (CTANSlewingBearing bearingPage in
                    ShaftAssemblyLinks.FindAssociatedCycloidBearingPages(cycloidPinion, root, sys))
                {
                    if (bearingPage != null
                        && !associatedBearings.Any(existing => ReferenceEquals(existing, bearingPage)))
                    {
                        associatedBearings.Add(bearingPage);
                    }
                }
            }

            foreach (CTANSlewingBearing bearingPage in associatedBearings)
            {
                if (ShaftAssemblyLinks.GetCanvasGraphic(bearingPage) is DrawBearing linkedNeedle
                    && ContainsReference(currentShaft.Bearings, linkedNeedle)
                    && !associatedGraphics.Any(existing => ReferenceEquals(existing, linkedNeedle)))
                {
                    associatedGraphics.Add(linkedNeedle);
                }
            }

            if (associatedGraphics.Count == 0)
            {
                foreach (DrawBearing candidateNeedle in currentShaft.Bearings)
                {
                    if (candidateNeedle == null
                        || candidateNeedle.BearingType != "滚针轴承"
                        || !IsNeedleInsideCycloid(candidateNeedle, cycloid)
                        || associatedGraphics.Any(existing => ReferenceEquals(existing, candidateNeedle)))
                    {
                        continue;
                    }

                    List<CTANBasicContentPageObj> candidatePages =
                        ShaftAssemblyLinks.FindPagesByCanvasGraphic(candidateNeedle, root, sys);
                    // 普通滚针用户件（非 slewing 轴承页）不可在删除摆线轮时被连带误删。
                    if (candidatePages.Any(page => page is CTANBearing && page is not CTANSlewingBearing))
                        continue;

                    associatedGraphics.Add(candidateNeedle);
                }
            }
        }

        #endregion

        #region M04 图下状态统一刷新

        private void OnShaftDrawingCommitted()
        {
            ReapplyShaftHighlight();
            RecordShaftSupportBaseline();
            RefreshEndSupportStatus();
        }

        private void RecordShaftSupportBaseline()
        {
            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;
            Shaft? shaft = currentShaft;
            if (root == null || sys == null || shaft == null)
            {
                mShaftSupportBaselineRoot = null;
                mShaftSupportBaselineShaft = null;
                mShaftAssembledSupportBaseline = null;
                return;
            }

            mShaftSupportBaselineRoot = root;
            mShaftSupportBaselineShaft = shaft;
            mShaftAssembledSupportBaseline = ComputeAssembledSupportSet(root, sys, shaft);
        }

        private HashSet<CTANBearing> ComputeAssembledSupportSet(
            CTANRVSet root,
            CTANCrankShaftSystem sys,
            Shaft shaft)
        {
            HashSet<CTANBearing> assembled =
                new HashSet<CTANBearing>(ReferenceEqualityComparer.Instance);
            if (sys.mBearingList == null)
                return assembled;

            foreach (CTANBearing bearing in sys.mBearingList)
            {
                if (bearing == null
                    || bearing is CTANSlewingBearing
                    || !IsCurrentCrankSupportBearing(bearing, root, sys))
                {
                    continue;
                }

                if (bearing.CanvasGraphic is DrawBearing graphic
                    && ContainsReference(shaft.Bearings, graphic))
                {
                    assembled.Add(bearing);
                }
            }
            return assembled;
        }

        /// <summary>
        /// 树侧/顶部等外部入口修改支承装配后会调用 RefreshWorkspaceDrawing；
        /// 此时同步刷新图下状态，避免保留“所有支承均已装配”等过期提示。
        /// </summary>
        private void OnShaftWorkspaceRefreshRequested()
        {
            RecordShaftSupportBaseline();
            RefreshEndSupportStatus();
        }

        private void OnShaftWorkspaceDrawingCleared()
        {
            ClearStoredShaftPageHighlightState();
            RecordShaftSupportBaseline();
        }

        #endregion

        #region M05 适应视图模式与用户视图意图

        private void MarkShaftViewportAutoFitApplied()
        {
            mShaftViewportAutoFitEnabled = true;
            mShaftViewportUserAdjusted = false;
            mShaftViewportFitRevision++;
        }

        private void MarkShaftViewportUserAdjusted()
        {
            mShaftViewportAutoFitEnabled = false;
            mShaftViewportUserAdjusted = true;
            if (centerDebounceTimer != null && centerDebounceTimer.IsEnabled)
                centerDebounceTimer.Stop();
            pendingResetScale = false;
        }

        #endregion

        #region M07 画布点击/拖拽状态记录

        private void BeginShaftCanvasPointerGesture(Point screenPoint)
        {
            mShaftLeftDownScreenX = screenPoint.X;
            mShaftLeftDownScreenY = screenPoint.Y;
            mShaftLeftButtonPending = true;
            mShaftLeftDragExceeded = false;
            mPendingShaftPickPage = null;
            mPendingShaftPickGraphic = null;
        }

        private bool UpdateShaftCanvasPointerDrag(Point screenPoint)
        {
            if (mShaftLeftDragExceeded)
                return true;
            if (!mShaftLeftButtonPending)
                return false;

            double thresholdX = Math.Max(2.0, SystemParameters.MinimumHorizontalDragDistance);
            double thresholdY = Math.Max(2.0, SystemParameters.MinimumVerticalDragDistance);
            if (Math.Abs(screenPoint.X - mShaftLeftDownScreenX) < thresholdX
                && Math.Abs(screenPoint.Y - mShaftLeftDownScreenY) < thresholdY)
            {
                return false;
            }

            mShaftLeftDragExceeded = true;
            MarkShaftViewportUserAdjusted();
            return true;
        }

        private void CancelShaftCanvasPointerGesture()
        {
            mShaftLeftButtonPending = false;
            mShaftLeftDragExceeded = false;
            mPendingShaftPickPage = null;
            mPendingShaftPickGraphic = null;
        }

        private void CompleteShaftCanvasPointerGesture(Point clickPoint)
        {
            bool wasClick = mShaftLeftButtonPending && !mShaftLeftDragExceeded;
            bool hadDrag = mShaftLeftDragExceeded;
            CancelShaftCanvasPointerGesture();

            if (hadDrag)
            {
                if (centerDebounceTimer != null && centerDebounceTimer.IsEnabled)
                    centerDebounceTimer.Stop();
                pendingResetScale = false;
            }

            if (!wasClick)
                return;

            HandleManualShaftCanvasClick(clickPoint);
        }

        #endregion
    }
}
