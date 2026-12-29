using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 手动设计：端部支承的右侧定位面板与真实 Pcanvas 预览。
    /// 输入只更新面板和覆盖层预览，不写模型；只有确认装配才按 MountEndSupport 的最后步骤提交。
    /// </summary>
    public partial class CTANGirderPage
    {
        private ManualPositionPanelState? mManualPositionActiveState;
        private Canvas? mManualPositionPreviewLayer;

        internal FrameworkElement BuildManualPositionPanel(CTANBearing bearing, int side, Action onMounted)
        {
            if (mManualPositionActiveState != null)
            {
                mManualPositionActiveState.Dispose();
                mManualPositionActiveState = null;
            }
            RemoveManualPositionPreviewLayer();

            var state = new ManualPositionPanelState(this, bearing, side, onMounted);
            mManualPositionActiveState = state;
            FrameworkElement root = state.Build();
            root.Unloaded += (_, _) => state.Dispose();
            return root;
        }

        internal void ClearManualPositionPreview()
        {
            RemoveManualPositionPreviewLayer();
            mManualPositionActiveState?.SuppressPreview();
        }

        private void RemoveManualPositionPreviewLayer()
        {
            Canvas? layer = mManualPositionPreviewLayer;
            mManualPositionPreviewLayer = null;
            if (layer == null)
                return;
            try
            {
                if (layer.Parent is Panel parent)
                    parent.Children.Remove(layer);
                layer.Children.Clear();
            }
            catch
            {
            }
        }

        private Canvas EnsureManualPositionPreviewLayer()
        {
            if (mManualPositionPreviewLayer == null)
            {
                mManualPositionPreviewLayer = new Canvas
                {
                    Name = "ManualPositionPreviewLayer",
                    IsHitTestVisible = false
                };
            }
            if (annotationCanvas != null && !annotationCanvas.Children.Contains(mManualPositionPreviewLayer))
                annotationCanvas.Children.Add(mManualPositionPreviewLayer);
            return mManualPositionPreviewLayer;
        }

        private void RenderManualPositionPreview(ManualPositionEvaluation eval)
        {
            if (eval == null
                || !eval.HasInterval
                || Pcanvas == null
                || annotationCanvas == null
                || !double.IsFinite(Pcanvas.ActualWidth)
                || !double.IsFinite(Pcanvas.ActualHeight))
            {
                RemoveManualPositionPreviewLayer();
                return;
            }

            double scale = canvasScaleTransform != null && double.IsFinite(canvasScaleTransform.ScaleX) && canvasScaleTransform.ScaleX > 0
                ? canvasScaleTransform.ScaleX
                : 1.0;
            double invScale = 1.0 / scale;
            Canvas layer = EnsureManualPositionPreviewLayer();
            layer.Children.Clear();

            double originX = Pcanvas.ActualWidth / 2.0;
            double shaftLength = eval.ShaftLength;
            double modelStart = eval.Start;
            double modelEnd = eval.End;
            double drawStart = modelStart;
            double drawEnd = modelEnd;
            if (double.IsFinite(shaftLength) && shaftLength > 0)
            {
                double margin = Math.Max(shaftLength * 0.05, 1.0);
                if (drawEnd < 0)
                {
                    drawStart = -Math.Min(eval.Width, margin);
                    drawEnd = 0;
                }
                else if (drawStart > shaftLength)
                {
                    drawStart = shaftLength;
                    drawEnd = shaftLength + Math.Min(eval.Width, margin);
                }
                else
                {
                    if (drawStart < -margin)
                        drawStart = -margin;
                    if (drawEnd > shaftLength + margin)
                        drawEnd = shaftLength + margin;
                }
            }

            double x1 = originX + drawStart;
            double x2 = originX + drawEnd;
            double boxWidth = Math.Max(0.5, x2 - x1);
            double outerDiameter = eval.Outer > 0 && double.IsFinite(eval.Outer)
                ? eval.Outer
                : Math.Max(eval.Width, 1.0);
            double centerModel = eval.HasInterval ? (eval.Start + eval.End) / 2d : 0d;
            double centerY = Pcanvas.ActualHeight / 2.0;
            if (eval.UsesYOffset && Math.Abs(eval.YOffset) > 0.001)
            {
                centerY -= eval.YOffset;
            }
            else
            {
                double axisOffset = CanvasHelper.GetAxisOffsetY(Pcanvas, centerModel);
                if (double.IsFinite(axisOffset))
                    centerY -= axisOffset;
            }
            double boxTop = centerY - outerDiameter / 2d;
            double boxHeight = Math.Max(outerDiameter, 1.0);

            Brush stroke = GetManualPositionPreviewBrush(eval.IsValid, out Brush fill);

            Rectangle box = new Rectangle
            {
                Width = boxWidth,
                Height = boxHeight,
                Stroke = stroke,
                StrokeThickness = 1.4 * invScale,
                StrokeDashArray = new DoubleCollection { 4d, 3d },
                Fill = fill,
                SnapsToDevicePixels = true
            };
            Canvas.SetLeft(box, x1);
            Canvas.SetTop(box, boxTop);
            layer.Children.Add(box);

            AddManualPositionPreviewLine(layer, x1, boxTop - 8d * invScale, x1, boxTop + boxHeight + 8d * invScale, stroke, 1.0 * invScale);
            AddManualPositionPreviewLine(layer, x2, boxTop - 8d * invScale, x2, boxTop + boxHeight + 8d * invScale, stroke, 1.0 * invScale);

            double textY = centerY + 4d * invScale;
            string distanceLabel = "距轴左端（" + ManualPositionFaceName(eval.Face) + "）：" + ManualPositionFormat(eval.Distance) + " mm";
            AddManualPositionPreviewText(layer, distanceLabel, x1, textY, stroke, scale, Pcanvas.ActualWidth);
            string intervalLabel = "占用区间 [" + ManualPositionFormat(eval.Start) + ", " + ManualPositionFormat(eval.End) + "] mm";
            AddManualPositionPreviewText(layer, intervalLabel, x1, textY + 15d * invScale, stroke, scale, Pcanvas.ActualWidth);

            if (eval.HasReferencePosition && double.IsFinite(eval.ReferencePosition))
            {
                double refX = originX + eval.ReferencePosition;
                AddManualPositionPreviewLine(layer, refX, boxTop - 12d * invScale, refX, boxTop + boxHeight + 12d * invScale, stroke, 1.0 * invScale);
                double nearX = eval.ReferenceIsLeft ? x2 : x1;
                double dimY = boxTop + boxHeight + 12d * invScale;
                AddManualPositionPreviewLine(layer, refX, dimY, nearX, dimY, stroke, 1.0 * invScale);
                double tick = 4d * invScale;
                AddManualPositionPreviewLine(layer, refX, dimY - tick, refX, dimY + tick, stroke, 1.0 * invScale);
                AddManualPositionPreviewLine(layer, nearX, dimY - tick, nearX, dimY + tick, stroke, 1.0 * invScale);
                string spacingLabel = "间距 " + ManualPositionFormat(eval.Spacing) + " mm";
                double labelX = Math.Min(refX, nearX) + Math.Abs(nearX - refX) / 2d;
                AddManualPositionPreviewText(layer, spacingLabel, labelX, dimY + 3d * invScale, stroke, scale, Pcanvas.ActualWidth);
            }
        }

        private Brush GetManualPositionPreviewBrush(bool valid, out Brush fill)
        {
            Color color = valid
                ? Color.FromRgb(44, 109, 186)
                : Color.FromRgb(182, 94, 94);
            object? resource = TryFindResource(valid ? "ShellAccentBrush" : "ShellExitTextHoverBrush");
            if (resource is SolidColorBrush solid)
                color = solid.Color;
            SolidColorBrush strokeBrush = new SolidColorBrush(color);
            strokeBrush.Freeze();
            SolidColorBrush fillBrush = new SolidColorBrush(Color.FromArgb(26, color.R, color.G, color.B));
            fillBrush.Freeze();
            fill = fillBrush;
            return strokeBrush;
        }

        private static void AddManualPositionPreviewLine(
            Canvas layer,
            double x1,
            double y1,
            double x2,
            double y2,
            Brush stroke,
            double thickness)
        {
            Line line = new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeDashArray = new DoubleCollection { 3d, 2d },
                SnapsToDevicePixels = true
            };
            layer.Children.Add(line);
        }

        private static void AddManualPositionPreviewText(
            Canvas layer,
            string text,
            double x,
            double y,
            Brush brush,
            double scale,
            double canvasWidth)
        {
            if (string.IsNullOrEmpty(text))
                return;
            double inv = scale > 0 ? 1.0 / scale : 1.0;
            double approxScreenWidth = text.Length * 7.0 + 6.0;
            double approxContentWidth = approxScreenWidth * inv;
            double maxStart = canvasWidth - 4d * inv - approxContentWidth;
            if (double.IsFinite(maxStart) && x > maxStart)
                x = Math.Max(2d * inv, maxStart);
            if (!double.IsFinite(x))
                x = 2d * inv;

            TextBlock label = new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = brush
            };
            Border background = new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(2, 0, 2, 0),
                Child = label,
                RenderTransform = new ScaleTransform(inv, inv)
            };
            Canvas.SetLeft(background, x);
            Canvas.SetTop(background, y);
            layer.Children.Add(background);
        }

        private static bool ManualPositionTryGetDrawInterval(DrawBase? draw, out double start, out double end)
        {
            start = 0d;
            end = 0d;
            if (draw == null)
                return false;
            if (!double.IsFinite(draw.BaseWidth)
                || draw.BaseWidth <= 0d
                || !double.IsFinite(draw.BaseOffsetX)
                || (draw.BaseFace != -1 && draw.BaseFace != 0 && draw.BaseFace != 1))
            {
                return false;
            }
            double center = draw.GetComponentsLocateMidpoint(draw.BaseFace);
            if (!double.IsFinite(center))
                return false;
            start = center - draw.BaseWidth / 2d;
            end = center + draw.BaseWidth / 2d;
            return double.IsFinite(start) && double.IsFinite(end) && end >= start;
        }

        private static bool ManualPositionTryComputeInterval(
            double offsetX,
            int face,
            double width,
            out double start,
            out double end)
        {
            return TryComputeStandardTaperedInterval(offsetX, face, width, out start, out end, out _);
        }

        private static double ManualPositionComputeDistance(double start, double end, int face)
        {
            if (face == CTANRVSet.AssembleLeftBaseNotation)
                return start;
            if (face == CTANRVSet.AssembleRightBaseNotation)
                return end;
            return (start + end) / 2d;
        }

        private static string ManualPositionFaceName(int face)
        {
            if (face == CTANRVSet.AssembleLeftBaseNotation)
                return "左端面";
            if (face == CTANRVSet.AssembleMiddleBaseNotation)
                return "中间点";
            if (face == CTANRVSet.AssembleRightBaseNotation)
                return "右端面";
            return "定位面";
        }

        private static string ManualPositionFormat(double value)
        {
            if (!double.IsFinite(value))
                return "—";
            if (Math.Abs(value) < 1e-12)
                value = 0d;
            return value.ToString("0.########", CultureInfo.InvariantCulture);
        }

        private static string ManualPositionFormatInput(double value)
        {
            if (!double.IsFinite(value))
                return string.Empty;
            if (Math.Abs(value) < 1e-12)
                value = 0d;
            return value.ToString("0.############", CultureInfo.InvariantCulture);
        }

        private static bool ManualPositionSharesSource(CTANBasicContentPageObj? left, CTANBasicContentPageObj? right)
        {
            if (left == null || right == null)
                return false;
            if (left.mDataStorageDict != null && ReferenceEquals(left.mDataStorageDict, right.mDataStorageDict))
                return true;
            if (left.mInputPageGrid != null && ReferenceEquals(left.mInputPageGrid, right.mInputPageGrid))
                return true;
            return false;
        }

        private static int ManualPositionResolveFixedGearIndex(CTANBasicContentPageObj? page, CTANRVSet? root)
        {
            if (page == null || root?.mInvGearPair?.mGears == null)
                return -1;
            int direct = ShaftAssemblyLinks.FindFixedGearIndex(root, page);
            if (direct >= 0)
                return direct;
            for (int i = 0; i < root.mInvGearPair.mGears.Length; i++)
            {
                if (ManualPositionSharesSource(root.mInvGearPair.mGears[i], page))
                    return i;
            }
            return -1;
        }

        private static int ManualPositionResolveFixedCycloidIndex(CTANBasicContentPageObj? page, CTANRVSet? root)
        {
            if (page == null || root?.mCycloidGearPair?.mCycloidPinionList == null)
                return -1;
            int direct = ShaftAssemblyLinks.FindFixedCycloidIndex(root, page);
            if (direct >= 0)
                return direct;
            for (int i = 0; i < root.mCycloidGearPair.mCycloidPinionList.Length; i++)
            {
                if (ManualPositionSharesSource(root.mCycloidGearPair.mCycloidPinionList[i], page))
                    return i;
            }
            return -1;
        }

        private static string ManualPositionGearLabel(CTANBasicContentPageObj? page, CTANRVSet? root)
        {
            int index = ManualPositionResolveFixedGearIndex(page, root);
            if (index == 0)
                return "太阳轮";
            if (index == 1)
                return "行星轮";
            string? header = page?.mTreeViewItem?.Header?.ToString();
            return string.IsNullOrWhiteSpace(header) ? "齿轮" : header!;
        }

        private static string ManualPositionCycloidLabel(CTANBasicContentPageObj? page, CTANRVSet? root)
        {
            int index = ManualPositionResolveFixedCycloidIndex(page, root);
            if (index == 0)
                return "摆线轮 A";
            if (index == 1)
                return "摆线轮 B";
            if (index > 1)
                return "摆线轮 " + (index + 1).ToString(CultureInfo.InvariantCulture);
            string? header = page?.mTreeViewItem?.Header?.ToString();
            return string.IsNullOrWhiteSpace(header) ? "摆线轮" : header!;
        }

        private List<ManualPositionNeighbor> ManualPositionBuildNeighbors()
        {
            List<ManualPositionNeighbor> result = new List<ManualPositionNeighbor>();
            if (currentShaft == null)
                return result;
            CTANRVSet? root = ResolveEndSupportRoot();
            CTANCrankShaftSystem? sys = ResolveEndSupportSystem(root);

            if (currentShaft.Gears != null)
            {
                foreach (DrawGear gear in currentShaft.Gears)
                {
                    if (gear == null || !ManualPositionTryGetDrawInterval(gear, out double start, out double end))
                        continue;
                    int fixedIndex = -1;
                    string label = "齿轮";
                    bool isPlanet = false;
                    List<CTANBasicContentPageObj> pages = ShaftAssemblyLinks.FindPagesByCanvasGraphic(gear, root, sys);
                    foreach (CTANBasicContentPageObj page in pages)
                    {
                        if (page is not CTANInvGear)
                            continue;
                        fixedIndex = ManualPositionResolveFixedGearIndex(page, root);
                        label = ManualPositionGearLabel(page, root);
                        if (fixedIndex < 0)
                        {
                            string header = page.mTreeViewItem?.Header?.ToString() ?? string.Empty;
                            if (header.IndexOf("行星轮", StringComparison.Ordinal) >= 0)
                            {
                                label = "行星轮";
                                isPlanet = true;
                            }
                            else if (header.IndexOf("太阳轮", StringComparison.Ordinal) >= 0)
                            {
                                label = "太阳轮";
                            }
                        }
                        break;
                    }
                    if (fixedIndex == 1)
                        isPlanet = true;
                    result.Add(new ManualPositionNeighbor
                    {
                        Label = label,
                        Graphic = gear,
                        Start = start,
                        End = end,
                        IsGear = true,
                        IsPlanet = isPlanet,
                        FixedIndex = fixedIndex
                    });
                }
            }

            if (currentShaft.CycloidWheels != null)
            {
                foreach (DrawCycloidWheel wheel in currentShaft.CycloidWheels)
                {
                    if (wheel == null || !ManualPositionTryGetDrawInterval(wheel, out double start, out double end))
                        continue;
                    int fixedIndex = -1;
                    string label = "摆线轮";
                    List<CTANBasicContentPageObj> pages = ShaftAssemblyLinks.FindPagesByCanvasGraphic(wheel, root, sys);
                    foreach (CTANBasicContentPageObj page in pages)
                    {
                        if (page is not CTANCycloidPinion)
                            continue;
                        fixedIndex = ManualPositionResolveFixedCycloidIndex(page, root);
                        label = ManualPositionCycloidLabel(page, root);
                        if (fixedIndex < 0)
                        {
                            string header = page.mTreeViewItem?.Header?.ToString() ?? string.Empty;
                            if (header.IndexOf("摆线轮0", StringComparison.Ordinal) >= 0
                                || header.IndexOf("摆线轮 A", StringComparison.Ordinal) >= 0
                                || header.IndexOf("摆线轮A", StringComparison.Ordinal) >= 0
                                || header.IndexOf("左侧摆线轮", StringComparison.Ordinal) >= 0)
                            {
                                label = "摆线轮 A";
                            }
                            else if (header.IndexOf("摆线轮1", StringComparison.Ordinal) >= 0
                                || header.IndexOf("摆线轮 B", StringComparison.Ordinal) >= 0
                                || header.IndexOf("摆线轮B", StringComparison.Ordinal) >= 0
                                || header.IndexOf("右侧摆线轮", StringComparison.Ordinal) >= 0)
                            {
                                label = "摆线轮 B";
                            }
                        }
                        break;
                    }
                    result.Add(new ManualPositionNeighbor
                    {
                        Label = label,
                        Graphic = wheel,
                        Start = start,
                        End = end,
                        IsCycloid = true,
                        FixedIndex = fixedIndex
                    });
                }
            }

            if (currentShaft.Bearings != null)
            {
                foreach (DrawBearing bearingGraphic in currentShaft.Bearings)
                {
                    if (bearingGraphic == null || IsCycloidCompanionNeedleGraphic(bearingGraphic))
                        continue;
                    if (!ManualPositionTryGetDrawInterval(bearingGraphic, out double start, out double end))
                        continue;
                    bool isSupport = false;
                    string label = "端部支承";
                    List<CTANBasicContentPageObj> pages = ShaftAssemblyLinks.FindPagesByCanvasGraphic(bearingGraphic, root, sys);
                    foreach (CTANBasicContentPageObj page in pages)
                    {
                        if (page is not CTANBearing bearingPage
                            || bearingPage is CTANSlewingBearing
                            || !IsCurrentCrankSupportBearing(bearingPage, root, sys))
                        {
                            continue;
                        }
                        isSupport = true;
                        int supportSide = SupportEndOf(bearingPage);
                        if (supportSide == EndSupportLeft)
                            label = "左端支承";
                        else if (supportSide == EndSupportRight)
                            label = "右端支承";
                        else
                            label = "端部支承";
                        break;
                    }
                    if (!isSupport)
                        continue;
                    result.Add(new ManualPositionNeighbor
                    {
                        Label = label,
                        Graphic = bearingGraphic,
                        Start = start,
                        End = end,
                        IsSupport = true
                    });
                }
            }

            result.Sort((left, right) =>
            {
                int byStart = left.Start.CompareTo(right.Start);
                if (byStart != 0)
                    return byStart;
                int byEnd = left.End.CompareTo(right.End);
                if (byEnd != 0)
                    return byEnd;
                return string.Compare(left.Label, right.Label, StringComparison.Ordinal);
            });
            return result;
        }

        private static double ManualPositionSectionOuterAt(DrawAxisDimension section, bool atRight)
        {
            if (section.IsOuterTapered)
            {
                if (section.IsDirectionOuterLChecked)
                    return atRight ? section.SmallEndOuterDiameter : section.BaseOuterDiameter;
                if (section.IsDirectionOuterRChecked)
                    return atRight ? section.BaseOuterDiameter : section.SmallEndOuterDiameter;
            }
            return section.BaseOuterDiameter;
        }

        private static double ManualPositionSectionInnerAt(DrawAxisDimension section, bool atRight)
        {
            if (section.IsInnerTapered)
            {
                if (section.IsDirectionInnerLChecked)
                    return atRight ? section.SmallEndInnerDiameter : section.BaseInnerDiameter;
                if (section.IsDirectionInnerRChecked)
                    return atRight ? section.BaseInnerDiameter : section.SmallEndInnerDiameter;
            }
            return section.BaseInnerDiameter;
        }

        private static bool ManualPositionDiametersDiffer(double left, double right)
        {
            if (!double.IsFinite(left) || !double.IsFinite(right))
                return false;
            double scale = Math.Max(1d, Math.Max(Math.Abs(left), Math.Abs(right)));
            return Math.Abs(left - right) > 1e-6d * scale;
        }

        private List<ManualPositionShoulder> ManualPositionBuildShoulders(out string emptyReason)
        {
            List<ManualPositionShoulder> result = new List<ManualPositionShoulder>();
            emptyReason = string.Empty;
            List<DrawAxisDimension>? sections = currentShaft?.OriginalAxisSections;
            if (sections == null || sections.Count == 0)
            {
                emptyReason = "当前轴没有轴段数据";
                return result;
            }
            if (sections.Count < 2)
            {
                emptyReason = "当前轴仅 1 段，没有轴径变化台阶";
                return result;
            }
            foreach (DrawAxisDimension? section in sections)
            {
                if (section == null
                    || !double.IsFinite(section.BaseWidth)
                    || section.BaseWidth <= 0d
                    || !double.IsFinite(section.BaseOuterDiameter)
                    || section.BaseOuterDiameter <= 0d
                    || !double.IsFinite(section.BaseInnerDiameter)
                    || section.BaseInnerDiameter < 0d
                    || !double.IsFinite(section.SmallEndOuterDiameter)
                    || !double.IsFinite(section.SmallEndInnerDiameter))
                {
                    emptyReason = "当前轴段几何参数无效，无法计算轴肩";
                    return new List<ManualPositionShoulder>();
                }
            }

            double position = 0d;
            for (int i = 0; i < sections.Count; i++)
            {
                DrawAxisDimension leftSection = sections[i];
                position += leftSection.BaseWidth;
                if (i >= sections.Count - 1)
                    break;
                DrawAxisDimension rightSection = sections[i + 1];
                double leftOuter = ManualPositionSectionOuterAt(leftSection, atRight: true);
                double rightOuter = ManualPositionSectionOuterAt(rightSection, atRight: false);
                double leftInner = ManualPositionSectionInnerAt(leftSection, atRight: true);
                double rightInner = ManualPositionSectionInnerAt(rightSection, atRight: false);
                if (!ManualPositionDiametersDiffer(leftOuter, rightOuter)
                    && !ManualPositionDiametersDiffer(leftInner, rightInner))
                {
                    continue;
                }
                result.Add(new ManualPositionShoulder
                {
                    LeftSectionIndex = i,
                    RightSectionIndex = i + 1,
                    Position = position,
                    LeftOuterDiameter = leftOuter,
                    RightOuterDiameter = rightOuter,
                    LeftInnerDiameter = leftInner,
                    RightInnerDiameter = rightInner
                });
            }
            if (result.Count == 0)
                emptyReason = "相邻轴段轴径相同，没有轴径变化台阶";
            return result;
        }

        private List<ManualPositionOccupiedItem> ManualPositionBuildOccupied(
            CTANRVSet? root,
            CTANCrankShaftSystem? sys,
            CTANBearing mountingBearing,
            double shaftLength)
        {
            List<ManualPositionOccupiedItem> items = new List<ManualPositionOccupiedItem>();
            if (currentShaft == null)
                return items;

            if (currentShaft.Gears != null)
            {
                foreach (DrawGear gear in currentShaft.Gears)
                {
                    if (gear == null || !ManualPositionTryGetDrawInterval(gear, out double start, out double end))
                        continue;
                    string label = "齿轮";
                    List<CTANBasicContentPageObj> pages = ShaftAssemblyLinks.FindPagesByCanvasGraphic(gear, root, sys);
                    foreach (CTANBasicContentPageObj page in pages)
                    {
                        if (page is not CTANInvGear)
                            continue;
                        label = ManualPositionGearLabel(page, root);
                        break;
                    }
                    items.Add(new ManualPositionOccupiedItem
                    {
                        Label = label,
                        Start = start,
                        End = end,
                        IsGearOrCycloid = true
                    });
                }
            }

            if (currentShaft.CycloidWheels != null)
            {
                foreach (DrawCycloidWheel wheel in currentShaft.CycloidWheels)
                {
                    if (wheel == null || !ManualPositionTryGetDrawInterval(wheel, out double start, out double end))
                        continue;
                    string label = "摆线轮";
                    List<CTANBasicContentPageObj> pages = ShaftAssemblyLinks.FindPagesByCanvasGraphic(wheel, root, sys);
                    foreach (CTANBasicContentPageObj page in pages)
                    {
                        if (page is not CTANCycloidPinion)
                            continue;
                        label = ManualPositionCycloidLabel(page, root);
                        break;
                    }
                    items.Add(new ManualPositionOccupiedItem
                    {
                        Label = label,
                        Start = start,
                        End = end,
                        IsGearOrCycloid = true
                    });
                }
            }

            HashSet<DrawBearing> coveredGraphics = new HashSet<DrawBearing>(ReferenceEqualityComparer.Instance);
            if (sys != null)
            {
                List<CTANBearing> activeSupports = sys.ActiveShaftSupports() ?? new List<CTANBearing>();
                foreach (CTANBearing other in activeSupports)
                {
                    if (other == null
                        || ReferenceEquals(other, mountingBearing)
                        || other.IsShaftReserve
                        || other is CTANSlewingBearing)
                    {
                        continue;
                    }
                    if (!IsCurrentCrankSupportBearing(other, root, sys))
                        continue;
                    if (!TryGetEndSupportInterval(other, out double start, out double end))
                        continue;
                    string sideRole = GetEndSupportSideRoleName(SupportEndOf(other));
                    string header = other.mTreeViewItem?.Header?.ToString() ?? string.Empty;
                    string label = sideRole;
                    if (!string.IsNullOrWhiteSpace(header)
                        && !string.Equals(header, sideRole, StringComparison.Ordinal)
                        && !string.Equals(header, "轴承", StringComparison.Ordinal))
                    {
                        label = sideRole + "（" + header + "）";
                    }
                    items.Add(new ManualPositionOccupiedItem
                    {
                        Label = label,
                        Start = start,
                        End = end,
                        IsSupport = true
                    });
                    if (other.CanvasGraphic is DrawBearing otherGraphic)
                        coveredGraphics.Add(otherGraphic);
                }
            }

            if (currentShaft.Bearings != null)
            {
                foreach (DrawBearing bearingGraphic in currentShaft.Bearings)
                {
                    if (bearingGraphic == null
                        || coveredGraphics.Contains(bearingGraphic)
                        || IsCycloidCompanionNeedleGraphic(bearingGraphic))
                    {
                        continue;
                    }
                    if (!ManualPositionTryGetDrawInterval(bearingGraphic, out double start, out double end))
                        continue;
                    string label = "轴内部件";
                    List<CTANBasicContentPageObj> pages = ShaftAssemblyLinks.FindPagesByCanvasGraphic(bearingGraphic, root, sys);
                    foreach (CTANBasicContentPageObj page in pages)
                    {
                        if (page is CTANBearing bearingPage
                            && bearingPage is not CTANSlewingBearing
                            && IsCurrentCrankSupportBearing(bearingPage, root, sys))
                        {
                            int supportSide = SupportEndOf(bearingPage);
                            if (supportSide == EndSupportLeft)
                                label = "左端支承";
                            else if (supportSide == EndSupportRight)
                                label = "右端支承";
                            else
                                label = "端部支承";
                            break;
                        }
                    }
                    items.Add(new ManualPositionOccupiedItem
                    {
                        Label = label,
                        Start = start,
                        End = end,
                        IsSupport = true
                    });
                }
            }

            items.Sort((left, right) =>
            {
                int byStart = left.Start.CompareTo(right.Start);
                if (byStart != 0)
                    return byStart;
                return left.End.CompareTo(right.End);
            });
            return items;
        }

        private static List<ManualPositionRange> ManualPositionComputeFreeRanges(
            IEnumerable<ManualPositionOccupiedItem> occupied,
            double domainStart,
            double domainEnd,
            double width,
            double tolerance)
        {
            List<ManualPositionRange> ranges = new List<ManualPositionRange>();
            if (!(domainEnd > domainStart) || !double.IsFinite(width) || width <= 0d)
                return ranges;
            List<ManualPositionOccupiedItem> obstacles = new List<ManualPositionOccupiedItem>();
            foreach (ManualPositionOccupiedItem item in occupied ?? Enumerable.Empty<ManualPositionOccupiedItem>())
            {
                if (item == null)
                    continue;
                if (item.End <= domainStart + tolerance || item.Start >= domainEnd - tolerance)
                    continue;
                obstacles.Add(item);
            }
            obstacles.Sort((left, right) => left.Start.CompareTo(right.Start));
            double cursor = domainStart;
            foreach (ManualPositionOccupiedItem obstacle in obstacles)
            {
                double obstacleStart = Math.Max(domainStart, obstacle.Start);
                double obstacleEnd = Math.Min(domainEnd, obstacle.End);
                if (obstacleStart - cursor >= width - tolerance)
                    ranges.Add(new ManualPositionRange(cursor, obstacleStart));
                if (obstacleEnd > cursor)
                    cursor = obstacleEnd;
            }
            if (domainEnd - cursor >= width - tolerance)
                ranges.Add(new ManualPositionRange(cursor, domainEnd));
            return ranges;
        }

        private static string ManualPositionDescribeRangeList(List<ManualPositionRange> ranges, int maxCount)
        {
            if (ranges == null || ranges.Count == 0)
                return string.Empty;
            int count = Math.Min(ranges.Count, maxCount);
            List<string> parts = new List<string>();
            for (int i = 0; i < count; i++)
            {
                ManualPositionRange range = ranges[i];
                parts.Add("[" + ManualPositionFormat(range.Start) + ", " + ManualPositionFormat(range.End) + "] mm");
            }
            string text = string.Join("、", parts);
            if (ranges.Count > count)
                text += " 等 " + ranges.Count.ToString(CultureInfo.InvariantCulture) + " 段";
            return text;
        }

        private sealed class ManualPositionNeighbor
        {
            public string Label { get; set; } = string.Empty;
            public DrawBase? Graphic { get; set; }
            public double Start { get; set; }
            public double End { get; set; }
            public bool IsGear { get; set; }
            public bool IsCycloid { get; set; }
            public bool IsSupport { get; set; }
            public bool IsPlanet { get; set; }
            public int FixedIndex { get; set; } = -1;
        }

        private sealed class ManualPositionShoulder
        {
            public int LeftSectionIndex { get; set; }
            public int RightSectionIndex { get; set; }
            public double Position { get; set; }
            public double LeftOuterDiameter { get; set; }
            public double RightOuterDiameter { get; set; }
            public double LeftInnerDiameter { get; set; }
            public double RightInnerDiameter { get; set; }
        }

        private sealed class ManualPositionOccupiedItem
        {
            public string Label { get; set; } = string.Empty;
            public double Start { get; set; }
            public double End { get; set; }
            public bool IsSupport { get; set; }
            public bool IsGearOrCycloid { get; set; }
        }

        private sealed class ManualPositionRange
        {
            public ManualPositionRange(double start, double end)
            {
                Start = start;
                End = end;
            }

            public double Start { get; }
            public double End { get; }
        }

        private sealed class ManualPositionEvaluation
        {
            public bool HasGeometry { get; set; }
            public int TypeId { get; set; }
            public string TypeName { get; set; } = string.Empty;
            public double Inner { get; set; }
            public double Outer { get; set; }
            public double Width { get; set; }
            public double TaperedB { get; set; }
            public double TaperedC { get; set; }
            public double ContactAngle { get; set; }
            public bool UsesOrientation { get; set; }
            public bool HasOrientationValue { get; set; }
            public int Orientation { get; set; }
            public bool UsesYOffset { get; set; }
            public double YOffset { get; set; }
            public int Face { get; set; }
            public double Distance { get; set; }
            public bool HasInterval { get; set; }
            public double Start { get; set; }
            public double End { get; set; }
            public double ShaftLength { get; set; }
            public double Midpoint { get; set; }
            public double Tolerance { get; set; } = 1e-6d;
            public bool IsValid { get; set; }
            public List<string> Errors { get; set; } = new List<string>();
            public string ReferenceInfo { get; set; } = string.Empty;
            public bool HasReferencePosition { get; set; }
            public double ReferencePosition { get; set; }
            public bool ReferenceIsLeft { get; set; }
            public double Spacing { get; set; }
            public string ConflictInfo { get; set; } = string.Empty;
            public string CorrectionInfo { get; set; } = string.Empty;
            public List<ManualPositionOccupiedItem> Conflicts { get; set; } = new List<ManualPositionOccupiedItem>();
            public List<ManualPositionRange> AvailableRanges { get; set; } = new List<ManualPositionRange>();
            public int Side { get; set; }
        }

        private sealed class ManualPositionPanelState : IDisposable
        {
            private readonly CTANGirderPage mPage;
            private readonly CTANBearing mBearing;
            private readonly int mSide;
            private readonly Action mOnMounted;

            private bool mDisposed;
            private bool mUpdatingUi;
            private bool mBusy;
            private bool mPreviewSuppressed;
            private ManualPositionEvaluation? mLastEvaluation;
            private string mNoticeOverride = string.Empty;
            private bool mNoticeIsError;

            private List<ManualPositionNeighbor> mNeighbors = new List<ManualPositionNeighbor>();
            private List<ManualPositionShoulder> mShoulders = new List<ManualPositionShoulder>();
            private string mShoulderEmptyReason = string.Empty;

            private int mActiveMode;
            private int mActiveFace = CTANRVSet.AssembleRightBaseNotation;
            private int mTypeId;
            private bool mGeometryOk;
            private double mGeometryWidth;

            private Border mRoot = null!;
            private ComboBox mModeCombo = null!;
            private StackPanel mNeighborPanel = null!;
            private StackPanel mNeighborInputsPanel = null!;
            private ComboBox mNeighborCombo = null!;
            private TextBlock mNeighborSummaryText = null!;
            private TextBlock mNeighborEmptyText = null!;
            private ComboBox mNeighborFaceCombo = null!;
            private ComboBox mNeighborSideCombo = null!;
            private TextBox mNeighborSpacingBox = null!;
            private StackPanel mShoulderPanel = null!;
            private StackPanel mShoulderInputsPanel = null!;
            private ComboBox mShoulderCombo = null!;
            private TextBlock mShoulderSummaryText = null!;
            private TextBlock mShoulderEmptyText = null!;
            private ComboBox mShoulderSideCombo = null!;
            private TextBox mShoulderSpacingBox = null!;
            private StackPanel mAbsolutePanel = null!;
            private TextBox mAbsoluteDistanceBox = null!;
            private ComboBox mFaceCombo = null!;
            private StackPanel mFacePanel = null!;
            private StackPanel mOrientationPanel = null!;
            private ComboBox mOrientationCombo = null!;
            private StackPanel mYOffsetPanel = null!;
            private TextBox mYOffsetBox = null!;
            private Border mQuickStatusCard = null!;
            private TextBlock mStatusText = null!;
            private TextBlock mIntervalText = null!;
            private TextBlock mDistanceText = null!;
            private TextBlock mReferenceText = null!;
            private TextBlock mConflictText = null!;
            private TextBlock mAvailableText = null!;
            private Button mConfirmButton = null!;
            private Button mCancelButton = null!;

            internal ManualPositionPanelState(CTANGirderPage page, CTANBearing bearing, int side, Action onMounted)
            {
                mPage = page;
                mBearing = bearing;
                mSide = side;
                mOnMounted = onMounted;
            }

            internal FrameworkElement Build()
            {
                mUpdatingUi = true;
                try
                {
                    bool hasType = ShaftAssemblyLinks.TryReadBearingType(mBearing, out int typeId, out _, out _);
                    if (hasType)
                        mTypeId = typeId;
                    mGeometryOk = ShaftAssemblyLinks.TryValidateBearingGeometry(
                        mBearing,
                        out int geometryTypeId,
                        out _,
                        out _,
                        out _,
                        out double geometryWidth,
                        out _,
                        out _,
                        out _,
                        out _);
                    if (mGeometryOk)
                    {
                        mTypeId = geometryTypeId;
                        mGeometryWidth = geometryWidth;
                    }

                    mRoot = BuildRootUi();
                    AttachControlEvents();
                    AttachPageEvents();
                    ResetToInitialValues();
                }
                finally
                {
                    mUpdatingUi = false;
                }

                mPreviewSuppressed = false;
                RefreshUiAndPreview(renderPreview: true);
                return mRoot;
            }

            private Border BuildRootUi()
            {
                Border root = new Border
                {
                    MaxWidth = 340,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10)
                };
                root.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");
                root.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");

                ScrollViewer scroll = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false
                };
                StackPanel stack = new StackPanel();
                scroll.Content = stack;
                root.Child = scroll;

                string titleText = "定位" + (mSide == EndSupportLeft ? "左端支承" : mSide == EndSupportRight ? "右端支承" : "端部支承");
                TextBlock title = CreateTextBlock(titleText, "ShellSectionTitleFontSize", "ShellTitleBrush", bold: true);
                title.Margin = new Thickness(0, 0, 0, 2);
                stack.Children.Add(title);

                string summaryText = (mSide == EndSupportLeft ? "左端" : mSide == EndSupportRight ? "右端" : "端位未指定")
                    + " · " + DescribeEndSupport(mBearing);
                TextBlock summary = CreateTextBlock(summaryText, "ShellAuxFontSize", "ShellMutedBrush");
                summary.Margin = new Thickness(0, 0, 0, 4);
                stack.Children.Add(summary);

                // 顶部紧凑状态：无需滚动即可看到有效/冲突与占用区间
                mQuickStatusCard = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 3, 6, 3),
                    Margin = new Thickness(0, 0, 0, 4)
                };
                mQuickStatusCard.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
                mQuickStatusCard.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                mStatusText = CreateTextBlock(string.Empty, "ShellBaseFontSize", "ShellMutedBrush", bold: true);
                mQuickStatusCard.Child = mStatusText;
                stack.Children.Add(mQuickStatusCard);

                TextBlock modeLabel = CreateFieldLabel("定位方式");
                modeLabel.Margin = new Thickness(0, 0, 0, 2);
                stack.Children.Add(modeLabel);
                mModeCombo = CreateCombo();
                mModeCombo.Items.Add("按相邻部件定位");
                mModeCombo.Items.Add("按轴肩定位");
                mModeCombo.Items.Add("绝对距离（距轴左端）");
                AutomationProperties.SetName(mModeCombo, "定位方式");
                mModeCombo.Margin = new Thickness(0, 2, 0, 0);
                stack.Children.Add(mModeCombo);

                // 按相邻部件定位
                mNeighborPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                TextBlock neighborLabel = CreateFieldLabel("相邻部件");
                neighborLabel.Margin = new Thickness(0, 0, 0, 2);
                neighborLabel.ToolTip = "仅可选已装行星轮、摆线轮 A/B 或其他端部支承，不含随轮滚针。";
                mNeighborPanel.Children.Add(neighborLabel);
                mNeighborInputsPanel = new StackPanel();
                mNeighborCombo = CreateCombo();
                AutomationProperties.SetName(mNeighborCombo, "相邻部件");
                mNeighborCombo.ToolTip = "仅可选已装行星轮、摆线轮 A/B 或其他端部支承，不含随轮滚针。";
                mNeighborInputsPanel.Children.Add(mNeighborCombo);
                mNeighborSummaryText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                mNeighborSummaryText.Margin = new Thickness(0, 2, 0, 2);
                mNeighborInputsPanel.Children.Add(mNeighborSummaryText);

                Grid neighborRow = new Grid { Margin = new Thickness(0, 2, 0, 0) };
                neighborRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                neighborRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                neighborRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                StackPanel neighborFaceColumn = new StackPanel();
                TextBlock neighborFaceLabel = CreateFieldLabel("参考端面");
                neighborFaceLabel.Margin = new Thickness(0, 0, 0, 2);
                neighborFaceColumn.Children.Add(neighborFaceLabel);
                mNeighborFaceCombo = CreateCombo();
                mNeighborFaceCombo.Items.Add("左端面");
                mNeighborFaceCombo.Items.Add("右端面");
                AutomationProperties.SetName(mNeighborFaceCombo, "参考端面");
                neighborFaceColumn.Children.Add(mNeighborFaceCombo);
                Grid.SetColumn(neighborFaceColumn, 0);
                neighborRow.Children.Add(neighborFaceColumn);
                StackPanel neighborSideColumn = new StackPanel();
                TextBlock neighborSideLabel = CreateFieldLabel("相对位置");
                neighborSideLabel.Margin = new Thickness(0, 0, 0, 2);
                neighborSideColumn.Children.Add(neighborSideLabel);
                mNeighborSideCombo = CreateCombo();
                mNeighborSideCombo.Items.Add("位于其右侧");
                mNeighborSideCombo.Items.Add("位于其左侧");
                AutomationProperties.SetName(mNeighborSideCombo, "相对位置");
                neighborSideColumn.Children.Add(mNeighborSideCombo);
                Grid.SetColumn(neighborSideColumn, 2);
                neighborRow.Children.Add(neighborSideColumn);
                mNeighborInputsPanel.Children.Add(neighborRow);
                mNeighborInputsPanel.Children.Add(CreateInlineFieldRow("间距 (mm)", "相邻部件间距毫米", out mNeighborSpacingBox));
                mNeighborPanel.Children.Add(mNeighborInputsPanel);
                mNeighborEmptyText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                mNeighborEmptyText.Margin = new Thickness(0, 3, 0, 0);
                mNeighborPanel.Children.Add(mNeighborEmptyText);
                stack.Children.Add(mNeighborPanel);

                // 按轴肩定位
                mShoulderPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                mShoulderPanel.Children.Add(CreateFieldLabel("轴肩台阶"));
                mShoulderInputsPanel = new StackPanel();
                mShoulderCombo = CreateCombo();
                AutomationProperties.SetName(mShoulderCombo, "轴肩台阶");
                mShoulderInputsPanel.Children.Add(mShoulderCombo);
                mShoulderSummaryText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                mShoulderSummaryText.Margin = new Thickness(0, 3, 0, 2);
                mShoulderInputsPanel.Children.Add(mShoulderSummaryText);
                mShoulderInputsPanel.Children.Add(CreateFieldLabel("位于台阶"));
                mShoulderSideCombo = CreateCombo();
                mShoulderSideCombo.Items.Add("台阶左侧");
                mShoulderSideCombo.Items.Add("台阶右侧");
                AutomationProperties.SetName(mShoulderSideCombo, "位于台阶");
                mShoulderInputsPanel.Children.Add(mShoulderSideCombo);
                mShoulderInputsPanel.Children.Add(CreateInlineFieldRow("间距 (mm)", "轴肩间距毫米", out mShoulderSpacingBox));
                mShoulderPanel.Children.Add(mShoulderInputsPanel);
                mShoulderEmptyText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                mShoulderEmptyText.Margin = new Thickness(0, 3, 0, 0);
                mShoulderPanel.Children.Add(mShoulderEmptyText);
                stack.Children.Add(mShoulderPanel);

                // 绝对距离
                mAbsolutePanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                Grid absoluteRow = CreateInlineFieldRow("距轴左端 (mm)", "距轴左端距离毫米", out mAbsoluteDistanceBox);
                absoluteRow.ToolTip = "数值量到下方所选“轴承定位面”。";
                mAbsolutePanel.Children.Add(absoluteRow);
                stack.Children.Add(mAbsolutePanel);

                // 轴承定位面与朝向并排
                Grid faceOrientationRow = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                faceOrientationRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                faceOrientationRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                faceOrientationRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                mFacePanel = new StackPanel();
                TextBlock faceLabel = CreateFieldLabel("轴承定位面");
                faceLabel.Margin = new Thickness(0, 0, 0, 2);
                faceLabel.ToolTip = "切换定位面时保持实际轴向区间并换算距离。";
                mFacePanel.Children.Add(faceLabel);
                mFaceCombo = CreateCombo();
                mFaceCombo.Items.Add("左端面");
                mFaceCombo.Items.Add("中间点");
                mFaceCombo.Items.Add("右端面");
                AutomationProperties.SetName(mFaceCombo, "轴承定位面");
                mFaceCombo.ToolTip = "切换定位面时保持实际轴向区间并换算距离。";
                mFacePanel.Children.Add(mFaceCombo);
                Grid.SetColumn(mFacePanel, 0);
                faceOrientationRow.Children.Add(mFacePanel);

                // 圆锥滚子朝向（无有效存储值时不预选）
                mOrientationPanel = new StackPanel();
                TextBlock orientationLabel = CreateFieldLabel("轴承朝向");
                orientationLabel.Margin = new Thickness(0, 0, 0, 2);
                orientationLabel.ToolTip = "必选；正向：附加轴向力指向轴右端；反向：指向轴左端。系统不会自动猜测朝向。";
                mOrientationPanel.Children.Add(orientationLabel);
                mOrientationCombo = CreateCombo();
                mOrientationCombo.Items.Add("正向");
                mOrientationCombo.Items.Add("反向");
                AutomationProperties.SetName(mOrientationCombo, "轴承朝向");
                mOrientationCombo.ToolTip = "必选；正向：附加轴向力指向轴右端；反向：指向轴左端。系统不会自动猜测朝向。";
                mOrientationPanel.Children.Add(mOrientationCombo);
                Grid.SetColumn(mOrientationPanel, 2);
                faceOrientationRow.Children.Add(mOrientationPanel);
                stack.Children.Add(faceOrientationRow);

                // 滚针 Y 偏移
                mYOffsetPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                mYOffsetPanel.Children.Add(CreateInlineFieldRow("Y 方向偏移 (mm)", "Y方向偏移毫米", out mYOffsetBox));
                stack.Children.Add(mYOffsetPanel);

                // 操作按钮优先首屏可见
                Grid buttons = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                mCancelButton = CreateActionButton("取消/重置预览", "ShellToolButtonStyle");
                mCancelButton.ToolTip = "恢复初始建议并清除预览，不修改模型。";
                Grid.SetColumn(mCancelButton, 0);
                buttons.Children.Add(mCancelButton);
                mConfirmButton = CreateActionButton("确认装配", "ShellPrimaryButtonStyle");
                mConfirmButton.ToolTip = "输入只更新预览，不修改模型；确认装配后才写入。";
                Grid.SetColumn(mConfirmButton, 2);
                buttons.Children.Add(mConfirmButton);
                stack.Children.Add(buttons);

                // 计算明细与可用区间放在按钮下方
                Border resultCard = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8),
                    Margin = new Thickness(0, 8, 0, 0)
                };
                resultCard.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
                resultCard.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                StackPanel resultStack = new StackPanel();
                mDistanceText = CreateTextBlock("距轴左端：—", "ShellBaseFontSize", "ShellInkBrush");
                mDistanceText.Margin = new Thickness(0, 0, 0, 3);
                resultStack.Children.Add(mDistanceText);
                mReferenceText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                mReferenceText.Margin = new Thickness(0, 0, 0, 3);
                resultStack.Children.Add(mReferenceText);
                mConflictText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                mConflictText.Margin = new Thickness(0, 0, 0, 3);
                resultStack.Children.Add(mConflictText);
                mAvailableText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                mAvailableText.Margin = new Thickness(0, 0, 0, 3);
                resultStack.Children.Add(mAvailableText);
                mIntervalText = CreateTextBlock(string.Empty, "ShellAuxFontSize", "ShellMutedBrush");
                resultStack.Children.Add(mIntervalText);
                resultCard.Child = resultStack;
                stack.Children.Add(resultCard);

                return root;
            }

            private static Grid CreateInlineFieldRow(string labelText, string automationName, out TextBox box)
            {
                Grid row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                TextBlock label = CreateFieldLabel(labelText);
                label.Margin = new Thickness(0);
                label.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(label, 0);
                row.Children.Add(label);
                box = CreateInputBox();
                AutomationProperties.SetName(box, automationName);
                Grid.SetColumn(box, 2);
                row.Children.Add(box);
                return row;
            }

            private static TextBlock CreateTextBlock(string text, string fontSizeKey, string foregroundKey, bool bold = false)
            {
                TextBlock block = new TextBlock
                {
                    Text = text,
                    TextWrapping = TextWrapping.Wrap,
                    FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
                };
                block.SetResourceReference(TextBlock.FontSizeProperty, fontSizeKey);
                block.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
                return block;
            }

            private static TextBlock CreateFieldLabel(string text)
            {
                TextBlock label = CreateTextBlock(text, "ShellAuxFontSize", "ShellMutedBrush");
                label.Margin = new Thickness(0, 6, 0, 2);
                return label;
            }

            private static TextBox CreateInputBox()
            {
                TextBox box = new TextBox
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 2, 6, 2)
                };
                box.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
                box.SetResourceReference(Control.BackgroundProperty, "ShellSurfaceBrush");
                box.SetResourceReference(Control.BorderBrushProperty, "ShellLineBrush");
                box.SetResourceReference(Control.FontSizeProperty, "ShellBaseFontSize");
                box.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellInputMinHeight");
                ShellNumericInput.EnsureNumericTextBox(box);
                return box;
            }

            private static ComboBox CreateCombo()
            {
                ComboBox combo = new ComboBox
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    BorderThickness = new Thickness(1)
                };
                combo.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
                combo.SetResourceReference(Control.BackgroundProperty, "ShellSurfaceBrush");
                combo.SetResourceReference(Control.BorderBrushProperty, "ShellLineBrush");
                combo.SetResourceReference(Control.FontSizeProperty, "ShellBaseFontSize");
                combo.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellInputMinHeight");
                return combo;
            }

            private static Button CreateActionButton(string text, string styleKey)
            {
                Button button = new Button
                {
                    Content = text,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
                button.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellButtonMinHeight");
                AutomationProperties.SetName(button, text);
                return button;
            }

            private void AttachControlEvents()
            {
                mModeCombo.SelectionChanged += OnModeSelectionChanged;
                mFaceCombo.SelectionChanged += OnFaceSelectionChanged;
                mNeighborCombo.SelectionChanged += OnInputSelectionChanged;
                mNeighborFaceCombo.SelectionChanged += OnInputSelectionChanged;
                mNeighborSideCombo.SelectionChanged += OnInputSelectionChanged;
                mNeighborSpacingBox.TextChanged += OnInputTextChanged;
                mShoulderCombo.SelectionChanged += OnInputSelectionChanged;
                mShoulderSideCombo.SelectionChanged += OnInputSelectionChanged;
                mShoulderSpacingBox.TextChanged += OnInputTextChanged;
                mAbsoluteDistanceBox.TextChanged += OnInputTextChanged;
                mOrientationCombo.SelectionChanged += OnInputSelectionChanged;
                mYOffsetBox.TextChanged += OnInputTextChanged;
                mConfirmButton.Click += OnConfirmClicked;
                mCancelButton.Click += OnCancelResetClicked;
            }

            private void AttachPageEvents()
            {
                if (mPage.canvasScaleTransform != null)
                    mPage.canvasScaleTransform.Changed += OnCanvasScaleChanged;
                if (mPage.Pcanvas != null)
                    mPage.Pcanvas.SizeChanged += OnCanvasSizeChanged;
                mPage.Unloaded += OnPageUnloaded;
            }

            private void DetachPageEvents()
            {
                try
                {
                    if (mPage.canvasScaleTransform != null)
                        mPage.canvasScaleTransform.Changed -= OnCanvasScaleChanged;
                }
                catch
                {
                }
                try
                {
                    if (mPage.Pcanvas != null)
                        mPage.Pcanvas.SizeChanged -= OnCanvasSizeChanged;
                }
                catch
                {
                }
                try
                {
                    mPage.Unloaded -= OnPageUnloaded;
                }
                catch
                {
                }
            }

            internal void SuppressPreview()
            {
                mPreviewSuppressed = true;
                mPage.RemoveManualPositionPreviewLayer();
            }

            public void Dispose()
            {
                if (mDisposed)
                    return;
                mDisposed = true;
                DetachPageEvents();
                if (ReferenceEquals(mPage.mManualPositionActiveState, this))
                    mPage.mManualPositionActiveState = null;
                mPage.RemoveManualPositionPreviewLayer();
            }

            private void OnPageUnloaded(object sender, RoutedEventArgs e)
            {
                Dispose();
            }

            private void OnCanvasScaleChanged(object? sender, EventArgs e)
            {
                if (mDisposed || mPreviewSuppressed || mLastEvaluation == null)
                    return;
                mPage.RenderManualPositionPreview(mLastEvaluation);
            }

            private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e)
            {
                if (mDisposed || mPreviewSuppressed || mLastEvaluation == null)
                    return;
                mPage.RenderManualPositionPreview(mLastEvaluation);
            }

            private void OnInputSelectionChanged(object? sender, SelectionChangedEventArgs e)
            {
                HandleUserInputChanged();
            }

            private void OnInputTextChanged(object? sender, TextChangedEventArgs e)
            {
                HandleUserInputChanged();
            }

            private void HandleUserInputChanged()
            {
                if (mUpdatingUi || mDisposed)
                    return;
                mPreviewSuppressed = false;
                mNoticeOverride = string.Empty;
                mNoticeIsError = false;
                RefreshUiAndPreview(renderPreview: true);
            }

            private void ResetToInitialValues()
            {
                mNoticeOverride = string.Empty;
                mNoticeIsError = false;
                mLastEvaluation = null;

                mNeighbors = mPage.ManualPositionBuildNeighbors();
                mShoulders = mPage.ManualPositionBuildShoulders(out mShoulderEmptyReason);

                mNeighborCombo.Items.Clear();
                foreach (ManualPositionNeighbor neighbor in mNeighbors)
                    mNeighborCombo.Items.Add(neighbor.Label);
                mShoulderCombo.Items.Clear();
                for (int i = 0; i < mShoulders.Count; i++)
                {
                    ManualPositionShoulder shoulder = mShoulders[i];
                    mShoulderCombo.Items.Add(
                        "台阶 " + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + "（x=" + ManualPositionFormat(shoulder.Position) + " mm）");
                }

                mModeCombo.SelectedIndex = -1;
                mFaceCombo.SelectedIndex = -1;
                mNeighborCombo.SelectedIndex = -1;
                mNeighborFaceCombo.SelectedIndex = -1;
                mNeighborSideCombo.SelectedIndex = -1;
                mNeighborSpacingBox.Text = "4";
                mShoulderCombo.SelectedIndex = -1;
                mShoulderSideCombo.SelectedIndex = -1;
                mShoulderSpacingBox.Text = "4";
                mAbsoluteDistanceBox.Text = string.Empty;

                bool tapered = mTypeId == CTANBearing.TaperedRollerBearing;
                mOrientationPanel.Visibility = tapered ? Visibility.Visible : Visibility.Collapsed;
                Grid.SetColumnSpan(mFacePanel, tapered ? 1 : 3);
                mOrientationCombo.SelectedIndex = -1;
                if (tapered)
                {
                    int storedOrientation = ReadStoredOrientation();
                    if (storedOrientation == CTANBearing.BearingExForceToRightNotation)
                        mOrientationCombo.SelectedIndex = 0;
                    else if (storedOrientation == CTANBearing.BearingExForceToLeftNotation)
                        mOrientationCombo.SelectedIndex = 1;
                }

                bool needle = mTypeId == CTANBearing.NeedleBearing;
                mYOffsetPanel.Visibility = needle ? Visibility.Visible : Visibility.Collapsed;
                mYOffsetBox.Text = ManualPositionFormatInput(ReadExistingYOffset());

                bool hasStoredPlacement = TryReadStoredPlacement(out int storedFace, out double storedDistance);
                if (hasStoredPlacement)
                {
                    mActiveMode = 2;
                    mActiveFace = storedFace;
                    mModeCombo.SelectedIndex = 2;
                    mFaceCombo.SelectedIndex = FaceToIndex(storedFace);
                    mAbsoluteDistanceBox.Text = ManualPositionFormatInput(storedDistance);
                    if (mShoulders.Count > 0)
                        mShoulderCombo.SelectedIndex = 0;
                    mShoulderSideCombo.SelectedIndex = 0;
                    if (mNeighbors.Count > 0)
                        mNeighborCombo.SelectedIndex = 0;
                    mNeighborFaceCombo.SelectedIndex = 1;
                    mNeighborSideCombo.SelectedIndex = 0;
                }
                else
                {
                    mActiveFace = CTANRVSet.AssembleRightBaseNotation;
                    mFaceCombo.SelectedIndex = FaceToIndex(mActiveFace);
                    mShoulderSideCombo.SelectedIndex = 0;
                    mNeighborFaceCombo.SelectedIndex = 1;
                    mNeighborSideCombo.SelectedIndex = 0;
                    if (mShoulders.Count > 0)
                        mShoulderCombo.SelectedIndex = 0;

                    bool defaultedNeighbor = false;
                    if (mSide == EndSupportLeft)
                    {
                        int planetIndex = FindNeighborIndex(neighbor => neighbor.IsPlanet);
                        if (planetIndex >= 0)
                        {
                            mActiveMode = 0;
                            mModeCombo.SelectedIndex = 0;
                            mNeighborCombo.SelectedIndex = planetIndex;
                            mNeighborFaceCombo.SelectedIndex = 1;
                            mNeighborSideCombo.SelectedIndex = 0;
                            mNeighborSpacingBox.Text = "4";
                            defaultedNeighbor = true;
                        }
                    }
                    else if (mSide == EndSupportRight)
                    {
                        int cycloidIndex = FindRightmostCycloidNeighborIndex();
                        if (cycloidIndex >= 0)
                        {
                            mActiveMode = 0;
                            mModeCombo.SelectedIndex = 0;
                            mNeighborCombo.SelectedIndex = cycloidIndex;
                            mNeighborFaceCombo.SelectedIndex = 1;
                            mNeighborSideCombo.SelectedIndex = 0;
                            mNeighborSpacingBox.Text = "4";
                            defaultedNeighbor = true;
                        }
                    }

                    if (defaultedNeighbor)
                    {
                        if (TryComputeIntervalForMode(0, out double defaultStart, out double defaultEnd))
                        {
                            double defaultDistance = ManualPositionComputeDistance(defaultStart, defaultEnd, mActiveFace);
                            mAbsoluteDistanceBox.Text = ManualPositionFormatInput(defaultDistance);
                        }
                    }
                    else
                    {
                        mActiveMode = 2;
                        mModeCombo.SelectedIndex = 2;
                        double fallbackDistance = 0d;
                        if (mGeometryOk
                            && double.IsFinite(mGeometryWidth)
                            && mGeometryWidth > 0d
                            && mPage.TryGetStandardShaftLength(out double shaftLength))
                        {
                            fallbackDistance = mSide == EndSupportLeft ? mGeometryWidth : shaftLength;
                        }
                        mAbsoluteDistanceBox.Text = ManualPositionFormatInput(fallbackDistance);
                    }
                }

                UpdateModePanelVisibility();
                UpdateSummaryTexts();
            }

            private int FindNeighborIndex(Func<ManualPositionNeighbor, bool> predicate)
            {
                for (int i = 0; i < mNeighbors.Count; i++)
                {
                    if (predicate(mNeighbors[i]))
                        return i;
                }
                return -1;
            }

            private int FindRightmostCycloidNeighborIndex()
            {
                int bestIndex = -1;
                double bestEnd = double.NegativeInfinity;
                for (int i = 0; i < mNeighbors.Count; i++)
                {
                    ManualPositionNeighbor neighbor = mNeighbors[i];
                    if (!neighbor.IsCycloid)
                        continue;
                    if (neighbor.End > bestEnd + 1e-9d)
                    {
                        bestEnd = neighbor.End;
                        bestIndex = i;
                    }
                }
                return bestIndex;
            }

            private int ReadStoredOrientation()
            {
                if (mBearing == null
                    || !ShaftAssemblyLinks.TryGetDictValue(mBearing.mDataStorageDict, "轴承朝向", out double raw)
                    || !double.IsFinite(raw))
                {
                    return 0;
                }
                double rounded = Math.Round(raw);
                if (Math.Abs(raw - rounded) > 1e-6d)
                    return 0;
                int value = (int)rounded;
                if (value == CTANBearing.BearingExForceToRightNotation
                    || value == CTANBearing.BearingExForceToLeftNotation)
                {
                    return value;
                }
                return 0;
            }

            private double ReadExistingYOffset()
            {
                if (mBearing != null
                    && ShaftAssemblyLinks.TryGetDictValue(mBearing.mDataStorageDict, "Y方向偏移", out double value)
                    && double.IsFinite(value))
                {
                    return value;
                }
                return 0d;
            }

            private bool TryReadStoredPlacement(out int face, out double distance)
            {
                face = 0;
                distance = 0d;
                if (mBearing == null)
                    return false;
                if (!TryReadEndSupportDictPlacement(mBearing, out int storedFace, out double storedDistance, out _))
                    return false;
                if (storedFace != CTANRVSet.AssembleLeftBaseNotation
                    && storedFace != CTANRVSet.AssembleMiddleBaseNotation
                    && storedFace != CTANRVSet.AssembleRightBaseNotation)
                {
                    return false;
                }
                if (!double.IsFinite(storedDistance))
                    return false;
                if (storedFace == CTANRVSet.AssembleMiddleBaseNotation
                    && Math.Abs(storedDistance) <= 1e-12d)
                {
                    return false;
                }
                face = storedFace;
                distance = storedDistance;
                return true;
            }

            private static int FaceToIndex(int face)
            {
                if (face == CTANRVSet.AssembleLeftBaseNotation)
                    return 0;
                if (face == CTANRVSet.AssembleMiddleBaseNotation)
                    return 1;
                if (face == CTANRVSet.AssembleRightBaseNotation)
                    return 2;
                return 2;
            }

            private static int IndexToFace(int index)
            {
                if (index == 0)
                    return CTANRVSet.AssembleLeftBaseNotation;
                if (index == 1)
                    return CTANRVSet.AssembleMiddleBaseNotation;
                if (index == 2)
                    return CTANRVSet.AssembleRightBaseNotation;
                return int.MinValue;
            }

            private int? GetSelectedOrientation()
            {
                if (mOrientationCombo.SelectedIndex == 0)
                    return CTANBearing.BearingExForceToRightNotation;
                if (mOrientationCombo.SelectedIndex == 1)
                    return CTANBearing.BearingExForceToLeftNotation;
                return null;
            }

            private void UpdateModePanelVisibility()
            {
                mNeighborPanel.Visibility = mActiveMode == 0 ? Visibility.Visible : Visibility.Collapsed;
                mShoulderPanel.Visibility = mActiveMode == 1 ? Visibility.Visible : Visibility.Collapsed;
                mAbsolutePanel.Visibility = mActiveMode == 2 ? Visibility.Visible : Visibility.Collapsed;

                bool hasNeighbors = mNeighbors.Count > 0;
                mNeighborInputsPanel.Visibility = hasNeighbors ? Visibility.Visible : Visibility.Collapsed;
                mNeighborEmptyText.Visibility = hasNeighbors ? Visibility.Collapsed : Visibility.Visible;
                mNeighborEmptyText.Text = hasNeighbors
                    ? string.Empty
                    : "无可用参考部件。";
                mNeighborEmptyText.ToolTip = hasNeighbors
                    ? null
                    : "仅可参考已装行星轮、摆线轮 A/B 或其他端部支承，不含随轮滚针。";

                bool hasShoulders = mShoulders.Count > 0;
                mShoulderInputsPanel.Visibility = hasShoulders ? Visibility.Visible : Visibility.Collapsed;
                mShoulderEmptyText.Visibility = hasShoulders ? Visibility.Collapsed : Visibility.Visible;
                mShoulderEmptyText.Text = hasShoulders
                    ? string.Empty
                    : "无可用轴肩：" + (string.IsNullOrWhiteSpace(mShoulderEmptyReason) ? "当前轴没有轴径变化台阶" : mShoulderEmptyReason) + "。";
                mShoulderEmptyText.ToolTip = hasShoulders ? null : "可改用相邻部件或绝对距离定位。";
            }

            private void UpdateSummaryTexts()
            {
                int neighborIndex = mNeighborCombo.SelectedIndex;
                if (neighborIndex >= 0 && neighborIndex < mNeighbors.Count)
                {
                    ManualPositionNeighbor neighbor = mNeighbors[neighborIndex];
                    mNeighborSummaryText.Text = "左端面 x=" + ManualPositionFormat(neighbor.Start)
                        + " mm · 右端面 x=" + ManualPositionFormat(neighbor.End) + " mm";
                    mNeighborSummaryText.ToolTip = "已选：" + neighbor.Label
                        + "，区间 [" + ManualPositionFormat(neighbor.Start) + ", " + ManualPositionFormat(neighbor.End) + "] mm。";
                }
                else
                {
                    mNeighborSummaryText.Text = mNeighbors.Count == 0 ? string.Empty : "请选择相邻部件。";
                    mNeighborSummaryText.ToolTip = null;
                }

                int shoulderIndex = mShoulderCombo.SelectedIndex;
                if (shoulderIndex >= 0 && shoulderIndex < mShoulders.Count)
                {
                    ManualPositionShoulder shoulder = mShoulders[shoulderIndex];
                    string innerPart = "";
                    if (ManualPositionDiametersDiffer(shoulder.LeftInnerDiameter, shoulder.RightInnerDiameter))
                    {
                        innerPart = "，内径 Ø" + ManualPositionFormat(shoulder.LeftInnerDiameter)
                            + "→Ø" + ManualPositionFormat(shoulder.RightInnerDiameter) + " mm";
                    }
                    string shoulderDetail = "台阶 " + (shoulderIndex + 1).ToString(CultureInfo.InvariantCulture)
                        + "：第 " + (shoulder.LeftSectionIndex + 1).ToString(CultureInfo.InvariantCulture)
                        + "/" + (shoulder.RightSectionIndex + 1).ToString(CultureInfo.InvariantCulture)
                        + " 段交界，x=" + ManualPositionFormat(shoulder.Position) + " mm；外径 Ø"
                        + ManualPositionFormat(shoulder.LeftOuterDiameter) + "→Ø"
                        + ManualPositionFormat(shoulder.RightOuterDiameter) + " mm" + innerPart + "。";
                    mShoulderSummaryText.Text = "x=" + ManualPositionFormat(shoulder.Position) + " mm · 外径 Ø"
                        + ManualPositionFormat(shoulder.LeftOuterDiameter) + "→Ø"
                        + ManualPositionFormat(shoulder.RightOuterDiameter) + " mm";
                    mShoulderSummaryText.ToolTip = shoulderDetail;
                }
                else
                {
                    mShoulderSummaryText.Text = string.Empty;
                    mShoulderSummaryText.ToolTip = null;
                }
            }

            private void OnModeSelectionChanged(object? sender, SelectionChangedEventArgs e)
            {
                if (mUpdatingUi || mDisposed)
                    return;
                int newMode = mModeCombo.SelectedIndex;
                if (newMode < 0 || newMode > 2)
                    return;
                bool hasOldInterval = TryComputeIntervalForMode(mActiveMode, out double oldStart, out double oldEnd);
                int oldMode = mActiveMode;
                if (newMode == oldMode)
                {
                    UpdateModePanelVisibility();
                    RefreshUiAndPreview(renderPreview: true);
                    return;
                }

                mPreviewSuppressed = false;
                mNoticeOverride = string.Empty;
                mNoticeIsError = false;
                mActiveMode = newMode;
                mUpdatingUi = true;
                try
                {
                    if (newMode == 0)
                    {
                        if (hasOldInterval)
                            SelectBestNeighborForInterval(oldStart, oldEnd);
                        else if (mNeighborCombo.SelectedIndex < 0 && mNeighbors.Count > 0)
                            mNeighborCombo.SelectedIndex = 0;
                    }
                    else if (newMode == 1)
                    {
                        if (hasOldInterval)
                            SelectBestShoulderForInterval(oldStart, oldEnd);
                        else if (mShoulderCombo.SelectedIndex < 0 && mShoulders.Count > 0)
                            mShoulderCombo.SelectedIndex = 0;
                    }
                    else
                    {
                        if (hasOldInterval)
                        {
                            double newDistance = ManualPositionComputeDistance(oldStart, oldEnd, mActiveFace);
                            mAbsoluteDistanceBox.Text = ManualPositionFormatInput(newDistance);
                        }
                    }
                    UpdateModePanelVisibility();
                }
                finally
                {
                    mUpdatingUi = false;
                }
                RefreshUiAndPreview(renderPreview: true);
            }

            private void OnFaceSelectionChanged(object? sender, SelectionChangedEventArgs e)
            {
                if (mUpdatingUi || mDisposed)
                    return;
                int newFace = IndexToFace(mFaceCombo.SelectedIndex);
                if (newFace != CTANRVSet.AssembleLeftBaseNotation
                    && newFace != CTANRVSet.AssembleMiddleBaseNotation
                    && newFace != CTANRVSet.AssembleRightBaseNotation)
                {
                    return;
                }
                int oldFace = mActiveFace;
                if (newFace == oldFace)
                {
                    RefreshUiAndPreview(renderPreview: true);
                    return;
                }
                double oldStart = 0d;
                double oldEnd = 0d;
                bool preserve = mActiveMode == 2
                    && TryComputeIntervalForMode(2, out oldStart, out oldEnd);
                mActiveFace = newFace;
                mPreviewSuppressed = false;
                mNoticeOverride = string.Empty;
                mNoticeIsError = false;
                if (preserve)
                {
                    double newDistance = ManualPositionComputeDistance(oldStart, oldEnd, newFace);
                    mUpdatingUi = true;
                    try
                    {
                        mAbsoluteDistanceBox.Text = ManualPositionFormatInput(newDistance);
                    }
                    finally
                    {
                        mUpdatingUi = false;
                    }
                }
                RefreshUiAndPreview(renderPreview: true);
            }

            private bool TryComputeIntervalForMode(int mode, out double start, out double end)
            {
                start = 0d;
                end = 0d;
                if (!mGeometryOk || !double.IsFinite(mGeometryWidth) || mGeometryWidth <= 0d)
                    return false;
                double width = mGeometryWidth;
                if (mode == 0)
                {
                    int neighborIndex = mNeighborCombo.SelectedIndex;
                    if (neighborIndex < 0 || neighborIndex >= mNeighbors.Count)
                        return false;
                    int faceIndex = mNeighborFaceCombo.SelectedIndex;
                    if (faceIndex != 0 && faceIndex != 1)
                        return false;
                    int sideIndex = mNeighborSideCombo.SelectedIndex;
                    if (sideIndex != 0 && sideIndex != 1)
                        return false;
                    if (!ShaftAssemblyLinks.TryParseFiniteNumber(mNeighborSpacingBox.Text, out double spacing) || spacing < 0d)
                        return false;
                    double reference = faceIndex == 0 ? mNeighbors[neighborIndex].Start : mNeighbors[neighborIndex].End;
                    if (sideIndex == 0)
                    {
                        start = reference + spacing;
                        end = start + width;
                    }
                    else
                    {
                        end = reference - spacing;
                        start = end - width;
                    }
                    return double.IsFinite(start) && double.IsFinite(end);
                }
                if (mode == 1)
                {
                    int shoulderIndex = mShoulderCombo.SelectedIndex;
                    if (shoulderIndex < 0 || shoulderIndex >= mShoulders.Count)
                        return false;
                    int sideIndex = mShoulderSideCombo.SelectedIndex;
                    if (sideIndex != 0 && sideIndex != 1)
                        return false;
                    if (!ShaftAssemblyLinks.TryParseFiniteNumber(mShoulderSpacingBox.Text, out double spacing) || spacing < 0d)
                        return false;
                    double position = mShoulders[shoulderIndex].Position;
                    if (sideIndex == 0)
                    {
                        end = position - spacing;
                        start = end - width;
                    }
                    else
                    {
                        start = position + spacing;
                        end = start + width;
                    }
                    return double.IsFinite(start) && double.IsFinite(end);
                }
                if (mode == 2)
                {
                    if (!ShaftAssemblyLinks.TryParseFiniteNumber(mAbsoluteDistanceBox.Text, out double distance))
                        return false;
                    if (mActiveFace != CTANRVSet.AssembleLeftBaseNotation
                        && mActiveFace != CTANRVSet.AssembleMiddleBaseNotation
                        && mActiveFace != CTANRVSet.AssembleRightBaseNotation)
                    {
                        return false;
                    }
                    return ManualPositionTryComputeInterval(distance, mActiveFace, width, out start, out end);
                }
                return false;
            }

            private void SelectBestNeighborForInterval(double targetStart, double targetEnd)
            {
                if (mNeighbors.Count == 0 || !mGeometryOk || mGeometryWidth <= 0d)
                    return;
                double width = mGeometryWidth;
                int bestNeighbor = -1;
                int bestFaceIndex = 1;
                int bestSideIndex = 0;
                double bestSpacing = 4d;
                double bestScore = double.PositiveInfinity;
                int[] faceOrder = { 1, 0 };
                int[] sideOrder = { 0, 1 };
                for (int neighborIndex = 0; neighborIndex < mNeighbors.Count; neighborIndex++)
                {
                    ManualPositionNeighbor neighbor = mNeighbors[neighborIndex];
                    foreach (int faceIndex in faceOrder)
                    {
                        double reference = faceIndex == 0 ? neighbor.Start : neighbor.End;
                        foreach (int sideIndex in sideOrder)
                        {
                            double spacing;
                            double candidateStart;
                            double candidateEnd;
                            if (sideIndex == 0)
                            {
                                spacing = targetStart - reference;
                                if (spacing < 0d)
                                    spacing = 0d;
                                candidateStart = reference + spacing;
                                candidateEnd = candidateStart + width;
                            }
                            else
                            {
                                spacing = reference - targetEnd;
                                if (spacing < 0d)
                                    spacing = 0d;
                                candidateEnd = reference - spacing;
                                candidateStart = candidateEnd - width;
                            }
                            double score = Math.Abs(candidateStart - targetStart) + Math.Abs(candidateEnd - targetEnd);
                            if (score < bestScore - 1e-9d)
                            {
                                bestScore = score;
                                bestNeighbor = neighborIndex;
                                bestFaceIndex = faceIndex;
                                bestSideIndex = sideIndex;
                                bestSpacing = spacing;
                            }
                        }
                    }
                }
                if (bestNeighbor < 0)
                    return;
                mNeighborCombo.SelectedIndex = bestNeighbor;
                mNeighborFaceCombo.SelectedIndex = bestFaceIndex;
                mNeighborSideCombo.SelectedIndex = bestSideIndex;
                mNeighborSpacingBox.Text = ManualPositionFormatInput(bestSpacing);
            }

            private void SelectBestShoulderForInterval(double targetStart, double targetEnd)
            {
                if (mShoulders.Count == 0 || !mGeometryOk || mGeometryWidth <= 0d)
                    return;
                double width = mGeometryWidth;
                int bestShoulder = -1;
                int bestSideIndex = 0;
                double bestSpacing = 4d;
                double bestScore = double.PositiveInfinity;
                int[] sideOrder = { 0, 1 };
                for (int shoulderIndex = 0; shoulderIndex < mShoulders.Count; shoulderIndex++)
                {
                    double position = mShoulders[shoulderIndex].Position;
                    foreach (int sideIndex in sideOrder)
                    {
                        double spacing;
                        double candidateStart;
                        double candidateEnd;
                        if (sideIndex == 0)
                        {
                            spacing = position - targetEnd;
                            if (spacing < 0d)
                                spacing = 0d;
                            candidateEnd = position - spacing;
                            candidateStart = candidateEnd - width;
                        }
                        else
                        {
                            spacing = targetStart - position;
                            if (spacing < 0d)
                                spacing = 0d;
                            candidateStart = position + spacing;
                            candidateEnd = candidateStart + width;
                        }
                        double score = Math.Abs(candidateStart - targetStart) + Math.Abs(candidateEnd - targetEnd);
                        if (score < bestScore - 1e-9d)
                        {
                            bestScore = score;
                            bestShoulder = shoulderIndex;
                            bestSideIndex = sideIndex;
                            bestSpacing = spacing;
                        }
                    }
                }
                if (bestShoulder < 0)
                    return;
                mShoulderCombo.SelectedIndex = bestShoulder;
                mShoulderSideCombo.SelectedIndex = bestSideIndex;
                mShoulderSpacingBox.Text = ManualPositionFormatInput(bestSpacing);
            }

            private void OnCancelResetClicked(object sender, RoutedEventArgs e)
            {
                if (mDisposed)
                    return;
                mUpdatingUi = true;
                try
                {
                    ResetToInitialValues();
                }
                finally
                {
                    mUpdatingUi = false;
                }
                mPreviewSuppressed = true;
                mNoticeOverride = "已取消预览并恢复初始建议，未修改模型。";
                mNoticeIsError = false;
                mPage.RemoveManualPositionPreviewLayer();
                RefreshUiAndPreview(renderPreview: false);
            }

            private static void AddError(ManualPositionEvaluation eval, string message)
            {
                if (eval == null || string.IsNullOrWhiteSpace(message))
                    return;
                string trimmed = message.Trim();
                if (!eval.Errors.Contains(trimmed))
                    eval.Errors.Add(trimmed);
            }

            private ManualPositionEvaluation Evaluate()
            {
                ManualPositionEvaluation eval = new ManualPositionEvaluation { Side = mSide };
                bool geometryOk = ShaftAssemblyLinks.TryValidateBearingGeometry(
                    mBearing,
                    out int typeId,
                    out string typeName,
                    out double inner,
                    out double outer,
                    out double width,
                    out double taperedB,
                    out double taperedC,
                    out double contactAngle,
                    out string geometryError);
                eval.HasGeometry = geometryOk;
                eval.TypeId = typeId;
                eval.TypeName = typeName;
                eval.Inner = inner;
                eval.Outer = outer;
                eval.Width = width;
                eval.TaperedB = taperedB;
                eval.TaperedC = taperedC;
                eval.ContactAngle = contactAngle;
                if (!geometryOk)
                    AddError(eval, string.IsNullOrWhiteSpace(geometryError) ? "所选支承几何参数无效。" : geometryError);
                else
                {
                    mGeometryOk = true;
                    mGeometryWidth = width;
                    mTypeId = typeId;
                }

                bool targetOk = mPage.TryValidateEndSupportMountTarget(
                    mBearing,
                    mSide,
                    out CTANRVSet? root,
                    out CTANCrankShaftSystem? sys,
                    out string targetError);
                if (!targetOk)
                {
                    AddError(
                        eval,
                        string.IsNullOrWhiteSpace(targetError)
                            ? "当前支承无法装配到所选端位。"
                            : targetError);
                }

                bool lengthOk = mPage.TryGetStandardShaftLength(out double shaftLength);
                eval.ShaftLength = shaftLength;
                if (!lengthOk)
                {
                    AddError(eval, "当前轴缺少有效轴段长度，无法定位。");
                }
                else
                {
                    eval.Midpoint = shaftLength / 2d;
                    eval.Tolerance = 1e-6d * Math.Max(1d, shaftLength);
                }

                if (geometryOk)
                {
                    eval.Face = mActiveFace;
                    EvaluatePositionMode(eval);
                    if (eval.HasInterval)
                    {
                        double canonicalDistance = ManualPositionComputeDistance(eval.Start, eval.End, eval.Face);
                        if (!double.IsFinite(canonicalDistance))
                        {
                            AddError(eval, "定位距离无效（非有限数值）。");
                            eval.HasInterval = false;
                        }
                        else
                        {
                            eval.Distance = canonicalDistance;
                        }
                    }
                }

                bool tapered = typeId == CTANBearing.TaperedRollerBearing;
                eval.UsesOrientation = tapered;
                if (tapered)
                {
                    int? orientation = GetSelectedOrientation();
                    if (!orientation.HasValue
                        || (orientation.Value != CTANBearing.BearingExForceToRightNotation
                            && orientation.Value != CTANBearing.BearingExForceToLeftNotation))
                    {
                        AddError(eval, "请选择轴承朝向（正向/反向，必选）；系统不会自动猜测。");
                    }
                    else
                    {
                        eval.HasOrientationValue = true;
                        eval.Orientation = orientation.Value;
                    }
                }
                else
                {
                    eval.HasOrientationValue = false;
                    eval.Orientation = 0;
                }

                bool needle = typeId == CTANBearing.NeedleBearing;
                eval.UsesYOffset = needle;
                if (needle)
                {
                    if (!ShaftAssemblyLinks.TryParseFiniteNumber(mYOffsetBox.Text, out double yOffset))
                        AddError(eval, "请输入有效的 Y 方向偏移（有限数值）。");
                    else
                        eval.YOffset = yOffset;
                }
                else
                {
                    eval.YOffset = ReadExistingYOffset();
                }

                if (eval.HasInterval && geometryOk)
                {
                    eval.Conflicts = new List<ManualPositionOccupiedItem>();
                    List<ManualPositionOccupiedItem> occupied =
                        mPage.ManualPositionBuildOccupied(root, sys, mBearing, shaftLength);
                    foreach (ManualPositionOccupiedItem item in occupied)
                    {
                        double overlap = Math.Min(eval.End, item.End) - Math.Max(eval.Start, item.Start);
                        if (overlap > eval.Tolerance)
                            eval.Conflicts.Add(item);
                    }

                    if (lengthOk
                        && (mSide == EndSupportLeft || mSide == EndSupportRight))
                    {
                        double domainStart = mSide == EndSupportLeft
                            ? 0d
                            : eval.Midpoint + eval.Tolerance;
                        double domainEnd = mSide == EndSupportLeft
                            ? eval.Midpoint - eval.Tolerance
                            : eval.ShaftLength;
                        eval.AvailableRanges = ManualPositionComputeFreeRanges(
                            occupied,
                            domainStart,
                            domainEnd,
                            eval.Width,
                            eval.Tolerance);
                    }

                    if (lengthOk)
                    {
                        List<string> corrections = new List<string>();
                        if (eval.Start < -eval.Tolerance)
                        {
                            double amount = -eval.Start;
                            corrections.Add("超出轴左端 " + ManualPositionFormat(amount)
                                + " mm，需向右移动至少 " + ManualPositionFormat(amount) + " mm。");
                        }
                        if (eval.End > eval.ShaftLength + eval.Tolerance)
                        {
                            double amount = eval.End - eval.ShaftLength;
                            corrections.Add("超出轴右端 " + ManualPositionFormat(amount)
                                + " mm，需向左移动至少 " + ManualPositionFormat(amount) + " mm。");
                        }
                        if (mSide == EndSupportLeft && eval.End > eval.Midpoint - eval.Tolerance)
                        {
                            if (eval.Start >= eval.Midpoint + eval.Tolerance)
                            {
                                double amount = eval.End - (eval.Midpoint - eval.Tolerance);
                                corrections.Add("当前区间位于轴中点右侧，与左端不符；左端可用轴向范围 [0, "
                                    + ManualPositionFormat(eval.Midpoint) + "] mm，需向左移动至少 "
                                    + ManualPositionFormat(amount) + " mm。");
                            }
                            else
                            {
                                corrections.Add("当前区间跨越轴中点（" + ManualPositionFormat(eval.Midpoint)
                                    + " mm）；需整体移到中点左侧 [0, " + ManualPositionFormat(eval.Midpoint) + "] mm 内。");
                            }
                        }
                        else if (mSide == EndSupportRight && eval.Start < eval.Midpoint + eval.Tolerance)
                        {
                            if (eval.End <= eval.Midpoint - eval.Tolerance)
                            {
                                double amount = (eval.Midpoint + eval.Tolerance) - eval.Start;
                                corrections.Add("当前区间位于轴中点左侧，与右端不符；右端可用轴向范围 ["
                                    + ManualPositionFormat(eval.Midpoint) + ", " + ManualPositionFormat(eval.ShaftLength)
                                    + "] mm，需向右移动至少 " + ManualPositionFormat(amount) + " mm。");
                            }
                            else
                            {
                                corrections.Add("当前区间跨越轴中点（" + ManualPositionFormat(eval.Midpoint)
                                    + " mm）；需整体移到中点右侧 [" + ManualPositionFormat(eval.Midpoint) + ", "
                                    + ManualPositionFormat(eval.ShaftLength) + "] mm 内。");
                            }
                        }
                        eval.CorrectionInfo = string.Join("\n", corrections);
                    }

                    if (eval.Conflicts.Count > 0)
                    {
                        List<string> conflictLines = new List<string>();
                        foreach (ManualPositionOccupiedItem conflict in eval.Conflicts)
                        {
                            double overlap = Math.Min(eval.End, conflict.End) - Math.Max(eval.Start, conflict.Start);
                            double leftShift = eval.End - conflict.Start;
                            double rightShift = conflict.End - eval.Start;
                            conflictLines.Add(
                                conflict.Label + " [" + ManualPositionFormat(conflict.Start) + ", "
                                + ManualPositionFormat(conflict.End) + "] mm，重叠 " + ManualPositionFormat(overlap)
                                + " mm；需向左至少 " + ManualPositionFormat(leftShift)
                                + " mm 或向右至少 " + ManualPositionFormat(rightShift) + " mm");
                        }
                        eval.ConflictInfo = string.Join("\n", conflictLines);
                    }

                    string? placementError = mPage.ValidateEndSupportPlacement(
                        mBearing,
                        mSide,
                        eval.Face,
                        eval.Distance,
                        eval.Width);
                    bool hasPlacementError = !string.IsNullOrWhiteSpace(placementError);
                    if (hasPlacementError)
                        AddError(eval, placementError!);

                    List<ManualPositionOccupiedItem> gearCycloidConflicts = new List<ManualPositionOccupiedItem>();
                    foreach (ManualPositionOccupiedItem conflict in eval.Conflicts)
                    {
                        if (conflict.IsGearOrCycloid)
                            gearCycloidConflicts.Add(conflict);
                    }
                    if (gearCycloidConflicts.Count > 0)
                    {
                        List<string> parts = new List<string>();
                        foreach (ManualPositionOccupiedItem conflict in gearCycloidConflicts)
                        {
                            parts.Add(conflict.Label + " [" + ManualPositionFormat(conflict.Start) + ", "
                                + ManualPositionFormat(conflict.End) + "] mm");
                        }
                        AddError(eval, "定位区间与已有齿轮/摆线轮重叠：" + string.Join("；", parts) + "。");
                    }
                    else if (eval.Conflicts.Count > 0 && !hasPlacementError)
                    {
                        List<string> parts = new List<string>();
                        foreach (ManualPositionOccupiedItem conflict in eval.Conflicts)
                        {
                            parts.Add(conflict.Label + " [" + ManualPositionFormat(conflict.Start) + ", "
                                + ManualPositionFormat(conflict.End) + "] mm");
                        }
                        AddError(eval, "定位区间与已有部件重叠：" + string.Join("；", parts) + "。");
                    }

                    if (!lengthOk)
                    {
                        // 轴长无效时仍阻止确认。
                        eval.IsValid = false;
                    }
                }

                eval.IsValid = eval.Errors.Count == 0 && eval.HasInterval;
                return eval;
            }

            private void EvaluatePositionMode(ManualPositionEvaluation eval)
            {
                double width = eval.Width;
                if (!eval.HasGeometry || !double.IsFinite(width) || width <= 0d)
                    return;
                if (mActiveMode == 0)
                {
                    if (mNeighbors.Count == 0)
                    {
                        AddError(eval, "当前轴上没有可用参考部件（已装行星轮、摆线轮 A/B 或其他端部支承，不含随轮滚针）。");
                        return;
                    }
                    int neighborIndex = mNeighborCombo.SelectedIndex;
                    if (neighborIndex < 0 || neighborIndex >= mNeighbors.Count)
                    {
                        AddError(eval, "请选择相邻部件。");
                        return;
                    }
                    ManualPositionNeighbor neighbor = mNeighbors[neighborIndex];
                    int faceIndex = mNeighborFaceCombo.SelectedIndex;
                    if (faceIndex != 0 && faceIndex != 1)
                    {
                        AddError(eval, "请选择参考端面（左端面/右端面）。");
                        return;
                    }
                    int sideIndex = mNeighborSideCombo.SelectedIndex;
                    if (sideIndex != 0 && sideIndex != 1)
                    {
                        AddError(eval, "请选择位于参考面的右侧或左侧。");
                        return;
                    }
                    double reference = faceIndex == 0 ? neighbor.Start : neighbor.End;
                    string referenceFaceName = faceIndex == 0 ? "左端面" : "右端面";
                    string relativeSideName = sideIndex == 0 ? "右侧" : "左侧";
                    if (!ShaftAssemblyLinks.TryParseFiniteNumber(mNeighborSpacingBox.Text, out double spacing))
                    {
                        eval.ReferenceInfo = "参考：" + neighbor.Label + " " + referenceFaceName
                            + " x=" + ManualPositionFormat(reference) + " mm，间距输入无效。";
                        AddError(eval, "请输入有效的间距（有限数值，单位 mm）。");
                        return;
                    }
                    eval.Spacing = spacing;
                    eval.HasReferencePosition = true;
                    eval.ReferencePosition = reference;
                    eval.ReferenceIsLeft = sideIndex == 1;
                    eval.ReferenceInfo = "参考：" + neighbor.Label + " " + referenceFaceName
                        + " x=" + ManualPositionFormat(reference) + " mm，位于其" + relativeSideName
                        + "，间距 " + ManualPositionFormat(spacing) + " mm。";
                    if (spacing < 0d)
                    {
                        AddError(eval, "间距不能为负；请增大间距或改用参考面的另一侧。");
                        return;
                    }
                    if (sideIndex == 0)
                    {
                        eval.Start = reference + spacing;
                        eval.End = eval.Start + width;
                    }
                    else
                    {
                        eval.End = reference - spacing;
                        eval.Start = eval.End - width;
                    }
                    eval.Face = mActiveFace;
                    eval.Distance = ManualPositionComputeDistance(eval.Start, eval.End, eval.Face);
                    eval.HasInterval = double.IsFinite(eval.Start) && double.IsFinite(eval.End);
                    return;
                }

                if (mActiveMode == 1)
                {
                    if (mShoulders.Count == 0)
                    {
                        AddError(
                            eval,
                            "当前轴没有轴径变化的台阶："
                            + (string.IsNullOrWhiteSpace(mShoulderEmptyReason) ? "无法按轴肩定位" : mShoulderEmptyReason)
                            + "。");
                        return;
                    }
                    int shoulderIndex = mShoulderCombo.SelectedIndex;
                    if (shoulderIndex < 0 || shoulderIndex >= mShoulders.Count)
                    {
                        AddError(eval, "请选择轴肩台阶。");
                        return;
                    }
                    ManualPositionShoulder shoulder = mShoulders[shoulderIndex];
                    int sideIndex = mShoulderSideCombo.SelectedIndex;
                    if (sideIndex != 0 && sideIndex != 1)
                    {
                        AddError(eval, "请选择位于台阶左侧或右侧。");
                        return;
                    }
                    string sideName = sideIndex == 0 ? "左侧" : "右侧";
                    string shoulderDesc = "台阶 " + (shoulderIndex + 1).ToString(CultureInfo.InvariantCulture)
                        + "（x=" + ManualPositionFormat(shoulder.Position) + " mm，Ø"
                        + ManualPositionFormat(shoulder.LeftOuterDiameter) + "→Ø"
                        + ManualPositionFormat(shoulder.RightOuterDiameter) + "）";
                    if (!ShaftAssemblyLinks.TryParseFiniteNumber(mShoulderSpacingBox.Text, out double spacing))
                    {
                        eval.ReferenceInfo = "参考：" + shoulderDesc + sideName + "，间距输入无效。";
                        AddError(eval, "请输入有效的间距（有限数值，单位 mm）。");
                        return;
                    }
                    eval.Spacing = spacing;
                    eval.HasReferencePosition = true;
                    eval.ReferencePosition = shoulder.Position;
                    eval.ReferenceIsLeft = sideIndex == 0;
                    eval.ReferenceInfo = "参考：" + shoulderDesc + sideName
                        + "，间距 " + ManualPositionFormat(spacing) + " mm。";
                    if (spacing < 0d)
                    {
                        AddError(eval, "间距不能为负；请增大间距或改用台阶的另一侧。");
                        return;
                    }
                    if (sideIndex == 0)
                    {
                        eval.End = shoulder.Position - spacing;
                        eval.Start = eval.End - width;
                    }
                    else
                    {
                        eval.Start = shoulder.Position + spacing;
                        eval.End = eval.Start + width;
                    }
                    eval.Face = mActiveFace;
                    eval.Distance = ManualPositionComputeDistance(eval.Start, eval.End, eval.Face);
                    eval.HasInterval = double.IsFinite(eval.Start) && double.IsFinite(eval.End);
                    return;
                }

                if (mActiveMode == 2)
                {
                    if (!ShaftAssemblyLinks.TryParseFiniteNumber(mAbsoluteDistanceBox.Text, out double distance))
                    {
                        eval.ReferenceInfo = "参考：轴左端（0 mm），距离输入无效。";
                        AddError(eval, "请输入有效的距轴左端距离（有限数值，单位 mm）。");
                        return;
                    }
                    int face = mActiveFace;
                    if (face != CTANRVSet.AssembleLeftBaseNotation
                        && face != CTANRVSet.AssembleMiddleBaseNotation
                        && face != CTANRVSet.AssembleRightBaseNotation)
                    {
                        AddError(eval, "请选择有效的轴承定位面（左端面/中间点/右端面）。");
                        return;
                    }
                    if (!ManualPositionTryComputeInterval(distance, face, width, out double start, out double end))
                    {
                        AddError(eval, "定位距离与宽度组合无效，请检查输入。");
                        return;
                    }
                    eval.Start = start;
                    eval.End = end;
                    eval.Face = face;
                    eval.Distance = distance;
                    eval.HasInterval = true;
                    eval.ReferenceInfo = "参考：轴左端（0 mm），定位面 " + ManualPositionFaceName(face)
                        + "，距轴左端 " + ManualPositionFormat(distance) + " mm。";
                }
            }

            private void RefreshUiAndPreview(bool renderPreview)
            {
                if (mDisposed)
                    return;
                ManualPositionEvaluation eval = Evaluate();
                mLastEvaluation = eval;
                ApplyEvaluationToUi(eval);
                if (renderPreview && !mPreviewSuppressed)
                    mPage.RenderManualPositionPreview(eval);
                else
                    mPage.RemoveManualPositionPreviewLayer();
            }

            private void ApplyEvaluationToUi(ManualPositionEvaluation eval)
            {
                UpdateSummaryTexts();
                mConfirmButton.IsEnabled = eval.IsValid && !mBusy;

                string statusText;
                string statusBrushKey;
                bool statusIsError = false;
                if (!string.IsNullOrWhiteSpace(mNoticeOverride))
                {
                    statusText = mNoticeOverride;
                    statusIsError = mNoticeIsError;
                    statusBrushKey = mNoticeIsError ? "ShellExitTextHoverBrush" : "ShellMutedBrush";
                }
                else if (eval.IsValid)
                {
                    statusText = "有效 · 占用区间 [" + ManualPositionFormat(eval.Start) + ", "
                        + ManualPositionFormat(eval.End) + "] mm";
                    statusBrushKey = "ShellAccentBrush";
                }
                else
                {
                    statusIsError = true;
                    statusBrushKey = "ShellExitTextHoverBrush";
                    if (eval.Conflicts.Count > 0)
                    {
                        List<string> conflictLabels = new List<string>();
                        foreach (ManualPositionOccupiedItem conflict in eval.Conflicts)
                        {
                            if (!string.IsNullOrWhiteSpace(conflict.Label) && !conflictLabels.Contains(conflict.Label))
                                conflictLabels.Add(conflict.Label);
                        }
                        statusText = "冲突：" + string.Join("、", conflictLabels);
                        if (eval.HasInterval)
                        {
                            statusText += " · 占用区间 [" + ManualPositionFormat(eval.Start) + ", "
                                + ManualPositionFormat(eval.End) + "] mm";
                        }
                        List<string> otherErrors = new List<string>();
                        foreach (string error in eval.Errors)
                        {
                            if (string.IsNullOrWhiteSpace(error))
                                continue;
                            string trimmed = error.Trim();
                            if (trimmed.StartsWith("定位区间与已有", StringComparison.Ordinal))
                                continue;
                            if (!otherErrors.Contains(trimmed))
                                otherErrors.Add(trimmed);
                        }
                        if (otherErrors.Count > 0)
                            statusText += "\n" + string.Join("\n", otherErrors);
                    }
                    else if (eval.Errors.Count > 0)
                    {
                        List<string> distinctErrors = new List<string>();
                        foreach (string error in eval.Errors)
                        {
                            if (!string.IsNullOrWhiteSpace(error) && !distinctErrors.Contains(error.Trim()))
                                distinctErrors.Add(error.Trim());
                        }
                        statusText = distinctErrors.Count > 0
                            ? string.Join("\n", distinctErrors)
                            : "当前位置不可用。";
                    }
                    else
                    {
                        statusText = "当前位置不可用。";
                    }
                }
                mStatusText.Text = statusText;
                mStatusText.SetResourceReference(TextBlock.ForegroundProperty, statusBrushKey);
                bool statusIsAccent = eval.IsValid && string.IsNullOrWhiteSpace(mNoticeOverride);
                mQuickStatusCard.SetResourceReference(
                    Border.BorderBrushProperty,
                    statusIsError ? "ShellExitTextHoverBrush" : (statusIsAccent ? "ShellAccentBrush" : "ShellLineBrush"));

                if (eval.HasInterval)
                {
                    if (double.IsFinite(eval.ShaftLength) && eval.ShaftLength > 0d)
                    {
                        mIntervalText.Text = "轴长 " + ManualPositionFormat(eval.ShaftLength)
                            + " mm · 中点 " + ManualPositionFormat(eval.Midpoint) + " mm";
                        mIntervalText.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        mIntervalText.Text = string.Empty;
                        mIntervalText.Visibility = Visibility.Collapsed;
                    }
                    mDistanceText.Text = "距轴左端（" + ManualPositionFaceName(eval.Face) + "）："
                        + ManualPositionFormat(eval.Distance) + " mm";
                }
                else
                {
                    mIntervalText.Text = string.Empty;
                    mIntervalText.Visibility = Visibility.Collapsed;
                    mDistanceText.Text = "距轴左端：—";
                }

                mReferenceText.Text = string.IsNullOrWhiteSpace(eval.ReferenceInfo)
                    ? "参考：—"
                    : eval.ReferenceInfo;

                if (eval.Conflicts.Count > 0)
                {
                    mConflictText.Text = "冲突明细："
                        + (string.IsNullOrWhiteSpace(eval.ConflictInfo)
                            ? "与已有部件重叠。"
                            : eval.ConflictInfo);
                    mConflictText.SetResourceReference(TextBlock.ForegroundProperty, "ShellExitTextHoverBrush");
                    mConflictText.Visibility = Visibility.Visible;
                }
                else
                {
                    mConflictText.Text = string.Empty;
                    mConflictText.Visibility = Visibility.Collapsed;
                }

                List<string> availableLines = new List<string>();
                if (!string.IsNullOrWhiteSpace(eval.CorrectionInfo))
                    availableLines.Add("修正方向：" + eval.CorrectionInfo);
                if (eval.HasGeometry
                    && eval.HasInterval
                    && (mSide == EndSupportLeft || mSide == EndSupportRight))
                {
                    string rangeText = ManualPositionDescribeRangeList(eval.AvailableRanges, 4);
                    if (!string.IsNullOrWhiteSpace(rangeText))
                    {
                        availableLines.Add("该端可用区间（宽 " + ManualPositionFormat(eval.Width)
                            + " mm）：" + rangeText);
                    }
                    else if (double.IsFinite(eval.ShaftLength) && eval.ShaftLength > 0d)
                    {
                        availableLines.Add("该端没有宽度足够的可用区间（需 "
                            + ManualPositionFormat(eval.Width)
                            + " mm）；请调整间距/定位面，或先卸下/移动已有部件。");
                    }
                }
                mAvailableText.Text = availableLines.Count > 0
                    ? string.Join("\n", availableLines)
                    : string.Empty;
                mAvailableText.Visibility = string.IsNullOrWhiteSpace(mAvailableText.Text)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }

            private void ShowOverrideError(string message)
            {
                mNoticeOverride = string.IsNullOrWhiteSpace(message) ? "装配失败。" : message;
                mNoticeIsError = true;
                if (mLastEvaluation != null)
                    ApplyEvaluationToUi(mLastEvaluation);
            }

            private void OnConfirmClicked(object sender, RoutedEventArgs e)
            {
                if (mDisposed || mBusy)
                    return;
                ManualPositionEvaluation initialEval = Evaluate();
                mLastEvaluation = initialEval;
                mNoticeOverride = string.Empty;
                mNoticeIsError = false;
                ApplyEvaluationToUi(initialEval);
                if (!initialEval.IsValid)
                    return;

                mBusy = true;
                mConfirmButton.IsEnabled = false;
                try
                {
                    if (!mPage.TryValidateEndSupportMountTarget(
                        mBearing,
                        mSide,
                        out CTANRVSet? root,
                        out CTANCrankShaftSystem? sys,
                        out string targetError))
                    {
                        ShowOverrideError("左右端支承：" + targetError);
                        return;
                    }
                    if (!ShaftAssemblyLinks.TryValidateBearingGeometry(
                        mBearing,
                        out int typeId,
                        out string typeName,
                        out double inner,
                        out double outer,
                        out double width,
                        out double taperedB,
                        out double taperedC,
                        out double contactAngle,
                        out string geometryError))
                    {
                        ShowOverrideError("左右端支承：" + geometryError);
                        return;
                    }
                    if (typeId != initialEval.TypeId
                        || Math.Abs(width - initialEval.Width) > 1e-9d
                        || Math.Abs(outer - initialEval.Outer) > 1e-9d)
                    {
                        ShowOverrideError("支承几何参数已变化，请重新核对定位后再确认。");
                        RefreshUiAndPreview(renderPreview: true);
                        return;
                    }
                    string placementError = mPage.ValidateEndSupportPlacement(
                        mBearing,
                        mSide,
                        initialEval.Face,
                        initialEval.Distance,
                        initialEval.Width) ?? string.Empty;
                    if (!string.IsNullOrEmpty(placementError))
                    {
                        ShowOverrideError("左右端支承：" + placementError);
                        return;
                    }

                    ManualPositionEvaluation eval = Evaluate();
                    mLastEvaluation = eval;
                    if (!eval.IsValid)
                    {
                        ApplyEvaluationToUi(eval);
                        return;
                    }

                    ShaftAssemblyRequest request = new ShaftAssemblyRequest
                    {
                        Page = mBearing,
                        PageId = mBearing.mID,
                        AssembleDistance = eval.Distance,
                        AssembleFaceType = eval.Face,
                        YDirectionOffset = eval.YOffset,
                        HasYDirectionOffset = eval.UsesYOffset,
                        Orientation = eval.UsesOrientation ? eval.Orientation : 0,
                        HasOrientation = eval.UsesOrientation,
                        BearingTypeId = eval.TypeId,
                        BearingTypeName = eval.TypeName,
                        BearingInnerDiameter = eval.Inner,
                        GeometryDiameter = eval.Outer,
                        GeometryWidth = eval.Width,
                        TaperedB = eval.TaperedB,
                        TaperedC = eval.TaperedC,
                        ContactAngle = eval.ContactAngle,
                        CycloidRootDiameter = 0d
                    };

                    if (mPage.currentShaft == null)
                    {
                        ShowOverrideError("左右端支承：请先插入轴段后再装配支承。");
                        return;
                    }
                    DrawBearing newDrawBearing = CreateDrawBearingFromRequest(request);
                    ShaftAssemblyLinks.ApplyBearingRequestToPage(mBearing, request);
                    mBearing.CanvasGraphic = newDrawBearing;
                    mPage.currentShaft.Bearings.Add(newDrawBearing);
                    ShaftAssemblyLinks.RenumberShaftComponents(mPage.currentShaft);
                    ShaftAssemblyLinks.EnsureBearingPageReady(mBearing, root, sys);
                    ShaftAssemblyLinks.AssignPageToShaft(mBearing, sys);
                    mBearing.ShaftEndRole = mSide;

                    mPage.RemoveManualPositionPreviewLayer();
                    mPage.CompleteShaftAssemblyMutation();
                    mPage.ApplyEndSupportStatus(force: true);
                    (Window.GetWindow(mPage) as MainWindow)?.RefreshShaftSupportUi();

                    Action onMounted = mOnMounted;
                    Dispose();
                    onMounted?.Invoke();
                }
                finally
                {
                    mBusy = false;
                    if (!mDisposed)
                        mConfirmButton.IsEnabled = mLastEvaluation != null && mLastEvaluation.IsValid;
                }
            }
        }
    }
}
