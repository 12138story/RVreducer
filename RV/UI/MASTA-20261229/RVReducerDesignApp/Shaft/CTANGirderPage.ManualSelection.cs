using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    public partial class CTANGirderPage
    {
        private readonly List<Polygon> mHighlightedManualAxisPolygons = new List<Polygon>();
        private int mHighlightedManualAxisIndex = -1;
        private int mHighlightedManualAxisGeometryIndex = -1;
        private Shaft? mHighlightedManualAxisShaft;
        private bool mManualCanvasSelectionBusy;

        internal int ManualSelectedGeometryIndex
        {
            get
            {
                if (mHighlightedManualAxisIndex < 0
                    || mHighlightedManualAxisGeometryIndex < 0
                    || currentShaft == null
                    || !ReferenceEquals(mHighlightedManualAxisShaft, currentShaft)
                    || !IsValidManualAxisGeometry(
                        mHighlightedManualAxisIndex,
                        mHighlightedManualAxisGeometryIndex))
                {
                    return -1;
                }
                return mHighlightedManualAxisGeometryIndex;
            }
        }

        /// <summary>
        /// 只改高亮：高亮指定原始轴段当前选中的几何段；同一基础保留已选几何段，
        /// 未选时选该基础的第一段，-1 清除。重绘后由 ReapplyShaftHighlight 恢复。
        /// </summary>
        internal void HighlightManualAxis(int originalIndex)
        {
            if (mShaftPageHighlightBusy)
                return;

            mShaftPageHighlightBusy = true;
            try
            {
                int previousOriginalIndex = mHighlightedManualAxisIndex;
                int previousGeometryIndex = mHighlightedManualAxisGeometryIndex;
                Shaft? previousShaft = mHighlightedManualAxisShaft;

                // 轴段高亮与部件页面高亮互斥，切换前清空旧的页面高亮状态。
                mHighlightedShaftPage = null;
                mHighlightedShaftGraphic = null;
                ClearHighlight();
                ResetManualAxisSelectionState();

                if (isAutomaticPreviewMode
                    || originalIndex < 0
                    || currentShaft == null
                    || currentShaft.OriginalAxisSections == null
                    || originalIndex >= currentShaft.OriginalAxisSections.Count)
                {
                    return;
                }

                int geometryIndex = -1;
                if (ReferenceEquals(previousShaft, currentShaft)
                    && previousOriginalIndex == originalIndex
                    && IsValidManualAxisGeometry(originalIndex, previousGeometryIndex))
                {
                    geometryIndex = previousGeometryIndex;
                }
                if (geometryIndex < 0)
                    geometryIndex = FindFirstManualAxisGeometryIndex(originalIndex);
                if (geometryIndex < 0)
                    return;

                mHighlightedManualAxisIndex = originalIndex;
                mHighlightedManualAxisGeometryIndex = geometryIndex;
                mHighlightedManualAxisShaft = currentShaft;
                ApplyManualAxisHighlightVisual(originalIndex, geometryIndex);
            }
            finally
            {
                mShaftPageHighlightBusy = false;
            }
        }

        internal void HighlightManualAxisGeometry(int originalIndex, int splitIndex)
        {
            if (mShaftPageHighlightBusy)
                return;

            mShaftPageHighlightBusy = true;
            try
            {
                mHighlightedShaftPage = null;
                mHighlightedShaftGraphic = null;
                ClearHighlight();
                ResetManualAxisSelectionState();

                if (isAutomaticPreviewMode
                    || !IsValidManualAxisGeometry(originalIndex, splitIndex))
                {
                    return;
                }

                mHighlightedManualAxisIndex = originalIndex;
                mHighlightedManualAxisGeometryIndex = splitIndex;
                mHighlightedManualAxisShaft = currentShaft;
                ApplyManualAxisHighlightVisual(originalIndex, splitIndex);
            }
            finally
            {
                mShaftPageHighlightBusy = false;
            }
        }

        private void ApplyManualAxisHighlightVisual(int originalIndex, int geometryIndex)
        {
            if (Pcanvas == null)
                return;

            foreach (UIElement child in Pcanvas.Children)
            {
                if (child is not Polygon polygon
                    || IsManualDashedPolygon(polygon)
                    || !IsManualAxisPolygonForGeometry(polygon, originalIndex, geometryIndex))
                {
                    continue;
                }

                ApplyAxisSelectionVisual(polygon);
                if (!mHighlightedManualAxisPolygons.Contains(polygon))
                    mHighlightedManualAxisPolygons.Add(polygon);
                break;
            }

            highlightedPolygon = mHighlightedManualAxisPolygons.Count > 0
                ? mHighlightedManualAxisPolygons[0]
                : null;
        }

        private bool IsManualAxisPolygonForGeometry(Polygon polygon, int originalIndex, int geometryIndex)
        {
            object? tag = polygon.Tag;
            if (tag is AxisTagWithParam axisTag)
            {
                return axisTag.Key.Type == PolygonType.Axis
                    && axisTag.Key.Index == originalIndex
                    && axisTag.GeometryIndex == geometryIndex;
            }
            if (tag is Shaft.ComponentKey key && key.Type == PolygonType.Axis)
            {
                return key.Index == geometryIndex
                    && ResolveOriginalAxisIndex(key.Index) == originalIndex;
            }
            return false;
        }

        private void ResetManualAxisSelectionState()
        {
            mHighlightedManualAxisIndex = -1;
            mHighlightedManualAxisGeometryIndex = -1;
            mHighlightedManualAxisShaft = null;
        }

        private bool IsValidManualAxisGeometry(int originalIndex, int splitIndex)
        {
            if (currentShaft == null
                || currentShaft.OriginalAxisSections == null
                || originalIndex < 0
                || originalIndex >= currentShaft.OriginalAxisSections.Count
                || currentShaft.AxisSections == null
                || splitIndex < 0
                || splitIndex >= currentShaft.AxisSections.Count)
            {
                return false;
            }

            DrawAxisDimension? section = currentShaft.AxisSections[splitIndex];
            return section != null && section.OriginalIndex == originalIndex;
        }

        private int FindFirstManualAxisGeometryIndex(int originalIndex)
        {
            if (currentShaft?.AxisSections == null)
                return -1;

            for (int i = 0; i < currentShaft.AxisSections.Count; i++)
            {
                DrawAxisDimension? section = currentShaft.AxisSections[i];
                if (section != null && section.OriginalIndex == originalIndex)
                    return i;
            }
            return -1;
        }

        private int CountManualAxisGeometries(int originalIndex)
        {
            if (currentShaft?.AxisSections == null)
                return 0;

            int count = 0;
            for (int i = 0; i < currentShaft.AxisSections.Count; i++)
            {
                DrawAxisDimension? section = currentShaft.AxisSections[i];
                if (section != null && section.OriginalIndex == originalIndex)
                    count++;
            }
            return count;
        }

        private int ResolveManualAxisGeometryForSelection(int originalIndex, int splitIndex)
        {
            if (IsValidManualAxisGeometry(originalIndex, splitIndex))
                return splitIndex;
            return FindFirstManualAxisGeometryIndex(originalIndex);
        }

        private bool TryResolveCurrentManualAxisSelection(out int originalIndex, out int geometryIndex)
        {
            originalIndex = -1;
            geometryIndex = -1;
            if (isAutomaticPreviewMode
                || currentShaft == null
                || !ReferenceEquals(mHighlightedManualAxisShaft, currentShaft))
            {
                return false;
            }

            int original = mHighlightedManualAxisIndex;
            if (original < 0)
                return false;

            int geometry = mHighlightedManualAxisGeometryIndex;
            if (!IsValidManualAxisGeometry(original, geometry))
                geometry = FindFirstManualAxisGeometryIndex(original);
            if (geometry < 0)
                return false;

            originalIndex = original;
            geometryIndex = geometry;
            return true;
        }

        private void HandleManualShaftCanvasClick(Point point)
        {
            if (isAutomaticPreviewMode)
                return;

            if (!TryHitManualShaftWithGeometry(point, out Shaft.ComponentKey hit, out int splitIndex))
                return;

            SelectManualShaftHit(hit, splitIndex);
        }

        private void SelectManualShaftHit(Shaft.ComponentKey key, int splitIndex = -1)
        {
            if (mManualCanvasSelectionBusy)
                return;

            mManualCanvasSelectionBusy = true;
            try
            {
                if (key.Type == PolygonType.Axis)
                {
                    int originalIndex = ResolveManualAxisOriginalIndex(key.Index);
                    if (currentShaft == null
                        || currentShaft.OriginalAxisSections == null
                        || originalIndex < 0
                        || originalIndex >= currentShaft.OriginalAxisSections.Count)
                    {
                        return;
                    }

                    int geometryIndex = ResolveManualAxisGeometryForSelection(originalIndex, splitIndex);
                    MainWindow? mainWindow = Window.GetWindow(this) as MainWindow;
                    if (mainWindow != null)
                    {
                        if (geometryIndex >= 0)
                            mainWindow.SelectManualAxisGeometry(originalIndex, geometryIndex);
                        else
                            mainWindow.SelectManualAxis(originalIndex);
                    }
                    else
                    {
                        SelectManualAxisFallback(originalIndex);
                    }

                    if (geometryIndex >= 0)
                        HighlightManualAxisGeometry(originalIndex, geometryIndex);
                    else
                        HighlightManualAxis(originalIndex);
                    selectedComponentKey = new Shaft.ComponentKey(PolygonType.Axis, originalIndex);
                    return;
                }

                if (!TryGetCurrentShaftGraphicByKey(key, out object? graphic) || graphic == null)
                    return;

                CTANBasicContentPageObj? page = FindExactShaftAliasPageForGraphic(graphic);
                MainWindow? windowOwner = Window.GetWindow(this) as MainWindow;
                if (windowOwner != null)
                {
                    HighlightManualAxis(-1);
                    if (page != null)
                    {
                        windowOwner.SelectManualComponent(page);
                        HighlightShaftPage(page);
                        if (mHighlightedShaftPage == null)
                            HighlightManualShaftGraphicOnly(graphic);
                    }
                    else
                    {
                        HighlightManualShaftGraphicOnly(graphic);
                    }
                }
                else
                {
                    SelectManualComponentFallback(page, graphic);
                }
                selectedComponentKey = key;
            }
            finally
            {
                mManualCanvasSelectionBusy = false;
            }
        }

        private void SelectManualAxisFallback(int originalIndex)
        {
            if (AxisSectionSelector == null
                || originalIndex < 0
                || originalIndex >= AxisSectionSelector.Items.Count)
            {
                return;
            }
            if (AxisSectionSelector.SelectedIndex != originalIndex)
                AxisSectionSelector.SelectedIndex = originalIndex;
        }

        private void SelectManualComponentFallback(CTANBasicContentPageObj? page, object graphic)
        {
            if (page != null)
            {
                HighlightShaftPage(page);
                if (mHighlightedShaftPage == null)
                    HighlightManualShaftGraphicOnly(graphic);
                NotifyShaftPartPickedFromCanvas(page);
                return;
            }
            HighlightManualShaftGraphicOnly(graphic);
        }

        private void HighlightManualShaftGraphicOnly(object graphic)
        {
            if (mShaftPageHighlightBusy)
                return;

            mShaftPageHighlightBusy = true;
            try
            {
                mHighlightedShaftPage = null;
                ResetManualAxisSelectionState();
                mHighlightedShaftGraphic = graphic;
                ClearHighlight();
                mHighlightedShaftGraphic = graphic;
                ApplyShaftPageHighlightVisual(graphic);
            }
            finally
            {
                mShaftPageHighlightBusy = false;
            }
        }

        private void ShowManualShaftContextMenu(Point point)
        {
            ContextMenu contextMenu = new ContextMenu();
            if (!TryHitManualShaftWithGeometry(point, out Shaft.ComponentKey key, out int splitIndex))
            {
                AddManualAssemblyCommandItems(contextMenu);
                AddManualViewCommandItems(contextMenu);
                contextMenu.IsOpen = true;
                return;
            }

            object? targetGraphic = null;
            TryGetCurrentShaftGraphicByKey(key, out targetGraphic);

            SelectManualShaftHit(key, splitIndex);
            selectedComponentKey = key;

            string objectName = ResolveManualShaftObjectName(key, targetGraphic);
            if (key.Type == PolygonType.Axis)
                AddManualAxisEditMenuItem(contextMenu, key, targetGraphic, objectName, splitIndex);

            AddManualAssemblyCommandItems(contextMenu);
            AddManualDeleteMenuItem(contextMenu, key, targetGraphic, objectName);
            AddManualCheckMenuItem(contextMenu);
            AddManualViewCommandItems(contextMenu);
            contextMenu.IsOpen = true;
        }

        private void AddManualAxisEditMenuItem(
            ContextMenu contextMenu,
            Shaft.ComponentKey key,
            object? targetGraphic,
            string objectName,
            int splitIndex = -1)
        {
            int originalIndex = ResolveManualAxisOriginalIndex(key.Index);
            bool isSplitGeometry = key.Type == PolygonType.Axis
                && CountManualAxisGeometries(originalIndex) > 1;
            bool isMultipleOriginalSections =
                (currentShaft?.OriginalAxisSections?.Count ?? 0) > 1;
            string editHeader;
            if (isSplitGeometry && !isMultipleOriginalSections)
            {
                editHeader = "编辑整轴尺寸（右栏）";
            }
            else if (isSplitGeometry)
            {
                editHeader = "编辑轴段 " + FormatAxisSectionRange(originalIndex) + "（右栏）";
            }
            else
            {
                editHeader = "修改" + objectName + "（右栏）";
            }
            MenuItem editMenu = new MenuItem
            {
                Header = editHeader
            };
            editMenu.Click += (s, e) =>
            {
                if (!TryValidateManualActionTarget(key, targetGraphic))
                    return;
                int geometryIndex = ResolveManualAxisGeometryForSelection(originalIndex, splitIndex);
                ApplyManualAxisEditFromContextMenu(originalIndex, geometryIndex);
            };
            contextMenu.Items.Add(editMenu);
        }

        private void ApplyManualAxisEditFromContextMenu(int originalIndex, int geometryIndex = -1)
        {
            if (currentShaft == null
                || currentShaft.OriginalAxisSections == null
                || originalIndex < 0
                || originalIndex >= currentShaft.OriginalAxisSections.Count)
            {
                return;
            }

            int resolvedGeometryIndex = ResolveManualAxisGeometryForSelection(originalIndex, geometryIndex);
            MainWindow? mainWindow = Window.GetWindow(this) as MainWindow;
            if (mainWindow != null)
            {
                if (resolvedGeometryIndex >= 0)
                    mainWindow.SelectManualAxisGeometry(originalIndex, resolvedGeometryIndex);
                else
                    mainWindow.SelectManualAxis(originalIndex);
            }
            else
            {
                SelectManualAxisFallback(originalIndex);
            }

            if (resolvedGeometryIndex >= 0)
                HighlightManualAxisGeometry(originalIndex, resolvedGeometryIndex);
            else
                HighlightManualAxis(originalIndex);
            selectedComponentKey = new Shaft.ComponentKey(PolygonType.Axis, originalIndex);
        }

        private void AddManualAssemblyCommandItems(ContextMenu contextMenu)
        {
            MainWindow? mainWindow = Window.GetWindow(this) as MainWindow;
            ManualAssemblyMenuState state = mainWindow != null
                ? mainWindow.GetManualAssemblyMenuState()
                : new ManualAssemblyMenuState();

            MenuItem gearMenu = new MenuItem
            {
                Header = state.PlanetInstalled || state.SunInstalled ? "齿轮装配" : "添加齿轮"
            };
            MenuItem planetItem = new MenuItem
            {
                Header = state.PlanetInstalled ? "编辑行星轮（已装配）" : "添加行星轮"
            };
            planetItem.Click += (s, e) => InvokeManualWindowAction(window => window.OpenManualGear());
            gearMenu.Items.Add(planetItem);
            MenuItem sunItem = new MenuItem
            {
                Header = state.SunInstalled ? "编辑太阳轮（已装配）" : "添加太阳轮"
            };
            sunItem.Click += (s, e) => InvokeManualWindowAction(window => window.OpenManualSunGear());
            gearMenu.Items.Add(sunItem);
            contextMenu.Items.Add(gearMenu);

            bool anyWheelState = state.WheelInstalledA
                || state.WheelInstalledB
                || state.NeedleInstalledA
                || state.NeedleInstalledB;
            MenuItem wheelMenu = new MenuItem
            {
                Header = anyWheelState ? "摆线轮装配" : "添加摆线轮"
            };
            MenuItem wheelAItem = new MenuItem
            {
                Header = ResolveManualWheelMenuHeader("A", state.WheelInstalledA, state.NeedleInstalledA)
            };
            wheelAItem.Click += (s, e) => InvokeManualWindowAction(window => window.OpenManualCycloidWheel(0));
            wheelMenu.Items.Add(wheelAItem);
            MenuItem wheelBItem = new MenuItem
            {
                Header = ResolveManualWheelMenuHeader("B", state.WheelInstalledB, state.NeedleInstalledB)
            };
            wheelBItem.Click += (s, e) => InvokeManualWindowAction(window => window.OpenManualCycloidWheel(1));
            wheelMenu.Items.Add(wheelBItem);
            contextMenu.Items.Add(wheelMenu);

            bool anySupportState = state.LeftInstalled || state.RightInstalled;
            MenuItem supportMenu = new MenuItem
            {
                Header = anySupportState ? "支承装配" : "添加支承"
            };
            MenuItem leftItem = new MenuItem
            {
                Header = state.LeftInstalled ? "编辑左端支承（已装配）" : "添加左端支承"
            };
            leftItem.Click += (s, e) => InvokeManualWindowAction(window => window.OpenManualSupport(1));
            supportMenu.Items.Add(leftItem);
            MenuItem rightItem = new MenuItem
            {
                Header = state.RightInstalled ? "编辑右端支承（已装配）" : "添加右端支承"
            };
            rightItem.Click += (s, e) => InvokeManualWindowAction(window => window.OpenManualSupport(2));
            supportMenu.Items.Add(rightItem);
            contextMenu.Items.Add(supportMenu);
        }

        private static string ResolveManualWheelMenuHeader(
            string letter,
            bool wheelInstalled,
            bool needleInstalled)
        {
            if (wheelInstalled && needleInstalled)
                return "编辑摆线轮 " + letter + "（已装配）";
            if (wheelInstalled)
                return "编辑摆线轮 " + letter + "（缺配套滚针）";
            if (needleInstalled)
                return "编辑摆线轮 " + letter + "（缺摆线轮）";
            return "添加摆线轮 " + letter + "（含滚针）";
        }

        private void AddManualCheckMenuItem(ContextMenu contextMenu)
        {
            MenuItem checkItem = new MenuItem { Header = "校验当前装配" };
            checkItem.Click += (s, e) => InvokeManualWindowAction(window => window.OpenManualChecks());
            contextMenu.Items.Add(checkItem);
        }

        internal void ShowManualContextGuidance(string message)
        {
            SetAxisInputStatus(message, true);
        }

        private void InvokeManualWindowAction(Action<MainWindow> action)
        {
            MainWindow? mainWindow = Window.GetWindow(this) as MainWindow;
            if (mainWindow == null)
            {
                OpenManualAssemblyFromShaftPage();
                return;
            }
            action(mainWindow);
        }

        private void AddManualDeleteMenuItem(
            ContextMenu contextMenu,
            Shaft.ComponentKey key,
            object? targetGraphic,
            string objectName)
        {
            if (key.Type == PolygonType.Axis)
            {
                int axisOriginalIndex = ResolveManualAxisOriginalIndex(key.Index);
                if (CountManualAxisGeometries(axisOriginalIndex) > 1)
                {
                    bool isWholeShaft = (currentShaft?.OriginalAxisSections?.Count ?? 0) <= 1;
                    string blockedHeader = isWholeShaft
                        ? "删除整轴请到右栏"
                        : "删除轴段 " + FormatAxisSectionRange(axisOriginalIndex) + " 请到右栏";
                    MenuItem blockedDeleteMenu = new MenuItem
                    {
                        Header = blockedHeader,
                        IsEnabled = false
                    };
                    blockedDeleteMenu.Click += (s, e) =>
                    {
                        SetAxisInputStatus(blockedHeader, false);
                    };
                    contextMenu.Items.Add(blockedDeleteMenu);
                    return;
                }
            }

            string deleteHeader = "删除" + objectName;
            DrawBearing? supportGraphicToUnmount = null;
            DrawBearing? companionNeedleGraphic = null;

            if (key.Type == PolygonType.Bearing
                && targetGraphic is DrawBearing bearingGraphic)
            {
                if (IsCycloidCompanionNeedleGraphic(bearingGraphic))
                {
                    deleteHeader = objectName + "（随摆线轮成组卸下）";
                    companionNeedleGraphic = bearingGraphic;
                }
                else
                {
                    List<CTANBearing> supportMatches =
                        FindDynamicSupportBearingsForGraphic(bearingGraphic);
                    if (supportMatches.Count == 1)
                    {
                        deleteHeader = "卸下" + objectName + "（保留参数）";
                        supportGraphicToUnmount = bearingGraphic;
                    }
                }
            }
            else if (key.Type == PolygonType.CycloidWheel
                && targetGraphic is DrawCycloidWheel cycloidWheel
                && CycloidHasCompanionNeedles(cycloidWheel))
            {
                deleteHeader = "删除" + objectName + "（连带配套滚针）";
            }

            MenuItem deleteMenu = new MenuItem { Header = deleteHeader };
            if (companionNeedleGraphic != null)
            {
                DrawBearing blockedGraphic = companionNeedleGraphic;
                deleteMenu.Click += (s, e) =>
                {
                    if (!TryValidateManualActionTarget(key, targetGraphic))
                        return;
                    ShowCompanionNeedleDeleteGuidance(blockedGraphic);
                };
            }
            else if (supportGraphicToUnmount != null)
            {
                DrawBearing graphicToUnmount = supportGraphicToUnmount;
                deleteMenu.Click += (s, e) =>
                {
                    if (!TryValidateManualActionTarget(key, targetGraphic))
                        return;
                    if (UnmountSupportBearingFromGraphic(graphicToUnmount))
                        NotifyManualCanvasMutationCommitted();
                };
            }
            else
            {
                deleteMenu.Click += (s, e) =>
                {
                    if (!TryValidateManualActionTarget(key, targetGraphic))
                        return;
                    selectedComponentKey = key;
                    if (DeleteComponent())
                        NotifyManualCanvasMutationCommitted();
                };
            }
            contextMenu.Items.Add(deleteMenu);
        }

        private void AddManualViewCommandItems(ContextMenu contextMenu)
        {
            MenuItem fitItem = new MenuItem { Header = "适应视图" };
            fitItem.Click += (s, e) => FitViewToContent();
            contextMenu.Items.Add(fitItem);

            MenuItem resetItem = new MenuItem { Header = "复位视图" };
            resetItem.Click += (s, e) =>
            {
                MarkShaftViewportUserAdjusted();
                ScheduleCenter(resetScale: true);
            };
            contextMenu.Items.Add(resetItem);
        }

        private bool TryValidateManualActionTarget(Shaft.ComponentKey key, object? expectedGraphic)
        {
            if (currentShaft == null
                || expectedGraphic == null
                || !TryGetCurrentShaftGraphicByKey(key, out object? currentGraphic)
                || !ReferenceEquals(currentGraphic, expectedGraphic))
            {
                SetAxisInputStatus("命中对象已变化或不存在，未执行该操作。", true);
                return false;
            }
            return true;
        }

        private void NotifyManualCanvasMutationCommitted()
        {
            (Window.GetWindow(this) as MainWindow)?.RefreshAfterManualCanvasMutation();
        }

        private string ResolveManualShaftObjectName(Shaft.ComponentKey key, object? targetGraphic)
        {
            if (key.Type == PolygonType.Axis)
            {
                int originalIndex = ResolveManualAxisOriginalIndex(key.Index);
                string rangeText = FormatAxisSectionRange(originalIndex);
                return string.IsNullOrEmpty(rangeText) ? "轴段" : "轴段 " + rangeText;
            }

            CTANBasicContentPageObj? page = FindExactShaftAliasPageForGraphic(targetGraphic);
            if (targetGraphic is DrawBearing bearing)
            {
                if (page is CTANBearing supportBearing && supportBearing is not CTANSlewingBearing)
                {
                    int side = SupportEndOf(supportBearing);
                    if (side == 1 || side == 2)
                        return GetEndSupportSideRoleName(side);
                }
                if (page != null
                    && Window.GetWindow(this) is MainWindow mainWindow)
                {
                    string partName = mainWindow.ManualMenuPartName(page);
                    if (!string.IsNullOrWhiteSpace(partName))
                        return partName;
                }
                string typeName = string.IsNullOrWhiteSpace(bearing.BearingType)
                    ? "轴承"
                    : bearing.BearingType.Trim();
                return typeName;
            }
            if (targetGraphic is DrawGear)
            {
                string? header = page?.mTreeViewItem?.Header?.ToString();
                if (!string.IsNullOrEmpty(header))
                {
                    if (header.Contains("行星轮", StringComparison.Ordinal))
                        return "行星轮";
                    if (header.Contains("太阳轮", StringComparison.Ordinal))
                        return "太阳轮";
                }
                return GetComponentTypeName(key.Type);
            }
            if (targetGraphic is DrawCycloidWheel)
            {
                if (page != null
                    && Window.GetWindow(this) is MainWindow mainWindow)
                {
                    string partName = mainWindow.ManualMenuPartName(page);
                    if (!string.IsNullOrWhiteSpace(partName))
                        return partName;
                }
                return GetComponentTypeName(key.Type);
            }
            return GetComponentTypeName(key.Type);
        }

        private int ResolveManualAxisOriginalIndex(int index)
        {
            int originalIndex = ResolveOriginalAxisIndex(index);
            return originalIndex >= 0 ? originalIndex : index;
        }
    }

    public partial class MainWindow
    {
        internal string ManualMenuPartName(CTANBasicContentPageObj page)
        {
            if (page != null
                && TryGetShaftCycloidAliasIndex(page, out int index, out bool isNeedle))
            {
                string letter = GetShaftCycloidLetter(index);
                return isNeedle ? letter + " 配套滚针" : "摆线轮 " + letter;
            }
            return string.Empty;
        }
    }
}
