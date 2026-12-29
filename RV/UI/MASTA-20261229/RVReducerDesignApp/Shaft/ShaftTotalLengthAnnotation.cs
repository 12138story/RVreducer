using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 轴系二维视图的轴总长标注集中 helper：
    /// 1. 同时为标注排布和 ShaftViewportFit 提供同一份真实装配边界；
    /// 2. 仅在所有轴段、轮件、支承绘制完成后生成一次标注；
    /// 3. 屏幕字号、箭头、间距按当前画布缩放补偿，文本按真实测量大小居中；
    /// 4. 只创建/更新标注层图元，不参与命中、对象身份、持久化或计算。
    /// </summary>
    internal static class ShaftTotalLengthAnnotation
    {
        // 以下屏幕呈现尺寸使用 DIP；换到模型坐标时除以当前画布缩放比例。
        internal const double ScreenFontSize = 12.0;
        internal const double ScreenDimensionGap = 10.0;
        internal const double ScreenTextGap = 3.0;
        internal const double ScreenExtensionOvershoot = 3.0;
        internal const double ScreenReferenceExtension = 12.0;
        internal const double ScreenArrowLength = 5.0;
        internal const double ScreenArrowHalfHeight = 2.5;
        internal const double ScreenBaselineTopExtension = 8.0;
        private const double LocalCenterOffsetTolerance = 1e-4;

        private static readonly FontFamily AnnotationFontFamily = new FontFamily("Microsoft YaHei UI");
        private static readonly DoubleCollection GuideDashArray = CreateFrozenDoubleCollection(10, 4, 2, 4);
        private static readonly DoubleCollection BaselineDashArray = CreateFrozenDoubleCollection(6, 4);
        private static readonly DoubleCollection LocalCenterDashArray = CreateFrozenDoubleCollection(4, 3);

        private sealed class ScaleHolder
        {
            public double Scale = 1.0;
        }

        private sealed class AnnotationState
        {
            public AnnotationState(
                ShaftAnnotationModel model,
                Line referenceLine,
                Line baselineLine,
                List<Line> localCenterLines,
                Line dimensionLine,
                Line leftExtensionLine,
                Line rightExtensionLine,
                Polygon leftArrow,
                Polygon rightArrow,
                TextBlock text)
            {
                Model = model;
                ReferenceLine = referenceLine;
                BaselineLine = baselineLine;
                LocalCenterLines = localCenterLines;
                DimensionLine = dimensionLine;
                LeftExtensionLine = leftExtensionLine;
                RightExtensionLine = rightExtensionLine;
                LeftArrow = leftArrow;
                RightArrow = rightArrow;
                Text = text;
            }

            public ShaftAnnotationModel Model { get; }
            public Line ReferenceLine { get; }
            public Line BaselineLine { get; }
            public List<Line> LocalCenterLines { get; }
            public Line DimensionLine { get; }
            public Line LeftExtensionLine { get; }
            public Line RightExtensionLine { get; }
            public Polygon LeftArrow { get; }
            public Polygon RightArrow { get; }
            public TextBlock Text { get; }

            public bool IsAttachedTo(Canvas annotationCanvas)
            {
                return ReferenceEquals(ReferenceLine.Parent, annotationCanvas)
                    && ReferenceEquals(BaselineLine.Parent, annotationCanvas)
                    && ReferenceEquals(DimensionLine.Parent, annotationCanvas)
                    && ReferenceEquals(LeftArrow.Parent, annotationCanvas)
                    && ReferenceEquals(RightArrow.Parent, annotationCanvas)
                    && ReferenceEquals(Text.Parent, annotationCanvas);
            }
        }

        private static readonly ConditionalWeakTable<Canvas, AnnotationState> sStates =
            new ConditionalWeakTable<Canvas, AnnotationState>();
        private static readonly ConditionalWeakTable<Canvas, ScaleHolder> sScales =
            new ConditionalWeakTable<Canvas, ScaleHolder>();

        internal static string FormatTotalLengthText(double totalLength)
        {
            return $"轴总长 {totalLength.ToString("F2", CultureInfo.InvariantCulture)} mm";
        }

        internal static double GetScale(Canvas canvas)
        {
            if (canvas != null
                && sScales.TryGetValue(canvas, out ScaleHolder? holder)
                && holder != null
                && IsFinitePositiveNumber(holder.Scale))
            {
                return holder.Scale;
            }
            return 1.0;
        }

        private static void SetScale(Canvas canvas, double scale)
        {
            if (canvas == null || !IsFinitePositiveNumber(scale))
                return;
            ScaleHolder holder = sScales.GetOrCreateValue(canvas);
            holder.Scale = scale;
        }

        internal static void Clear(Canvas? annotationCanvas)
        {
            if (annotationCanvas == null)
                return;
            annotationCanvas.Children.Clear();
            sStates.Remove(annotationCanvas);
        }

        internal static void Show(Canvas annotationCanvas, Canvas canvas, double axisLeftX, double axisRightX)
        {
            if (annotationCanvas == null)
                return;

            annotationCanvas.IsHitTestVisible = false;
            annotationCanvas.Children.Clear();
            sStates.Remove(annotationCanvas);

            if (canvas == null
                || !IsFiniteNumber(axisLeftX)
                || !IsFiniteNumber(axisRightX)
                || axisRightX <= axisLeftX)
            {
                return;
            }

            if (!TryGetModel(canvas, axisLeftX, axisRightX, out ShaftAnnotationModel model)
                || !model.HasAxis)
            {
                return;
            }

            string textValue = FormatTotalLengthText(model.TotalLength);
            TextBlock text = CreateTextBlock(textValue);
            Line referenceLine = CreateAnnotationLine(ShaftAppearance.AnnotationGuideTag);
            referenceLine.StrokeDashArray = GuideDashArray;
            Line baselineLine = CreateAnnotationLine(ShaftAppearance.AnnotationBaselineTag);
            baselineLine.StrokeDashArray = BaselineDashArray;
            List<Line> localCenterLines = new List<Line>();
            foreach (ShaftLocalCenterLine _ in model.LocalCenterLines)
            {
                Line localCenterLine = CreateAnnotationLine(ShaftAppearance.AnnotationLocalCenterLineTag);
                localCenterLine.StrokeDashArray = LocalCenterDashArray;
                localCenterLines.Add(localCenterLine);
            }
            Line dimensionLine = CreateAnnotationLine(ShaftAppearance.AnnotationDimensionTag);
            Line leftExtension = CreateAnnotationLine(ShaftAppearance.AnnotationDimensionTag);
            Line rightExtension = CreateAnnotationLine(ShaftAppearance.AnnotationDimensionTag);
            Polygon leftArrow = CreateAnnotationArrow();
            Polygon rightArrow = CreateAnnotationArrow();

            annotationCanvas.Children.Add(baselineLine);
            foreach (Line localCenterLine in localCenterLines)
                annotationCanvas.Children.Add(localCenterLine);
            annotationCanvas.Children.Add(referenceLine);
            annotationCanvas.Children.Add(leftExtension);
            annotationCanvas.Children.Add(rightExtension);
            annotationCanvas.Children.Add(dimensionLine);
            annotationCanvas.Children.Add(leftArrow);
            annotationCanvas.Children.Add(rightArrow);
            annotationCanvas.Children.Add(text);

            Panel.SetZIndex(baselineLine, 0);
            foreach (Line localCenterLine in localCenterLines)
                Panel.SetZIndex(localCenterLine, 1);
            Panel.SetZIndex(referenceLine, 2);
            Panel.SetZIndex(leftExtension, 3);
            Panel.SetZIndex(rightExtension, 3);
            Panel.SetZIndex(dimensionLine, 3);
            Panel.SetZIndex(leftArrow, 3);
            Panel.SetZIndex(rightArrow, 3);
            Panel.SetZIndex(text, 4);

            AnnotationState state = new AnnotationState(
                model,
                referenceLine,
                baselineLine,
                localCenterLines,
                dimensionLine,
                leftExtension,
                rightExtension,
                leftArrow,
                rightArrow,
                text);
            sStates.Add(annotationCanvas, state);
            ApplyPresentation(annotationCanvas, GetScale(annotationCanvas));
        }

        internal static void ApplyPresentation(Canvas? annotationCanvas, double scale)
        {
            if (annotationCanvas == null)
                return;
            if (!IsFinitePositiveNumber(scale))
                scale = 1.0;
            SetScale(annotationCanvas, scale);

            if (!sStates.TryGetValue(annotationCanvas, out AnnotationState? state) || state == null)
                return;
            if (!state.IsAttachedTo(annotationCanvas))
            {
                sStates.Remove(annotationCanvas);
                return;
            }

            state.Text.FontSize = ScreenFontSize / scale;
            state.Text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size textSize = state.Text.DesiredSize;
            if (!IsFiniteNumber(textSize.Width) || !IsFiniteNumber(textSize.Height)
                || textSize.Width < 0 || textSize.Height < 0)
            {
                textSize = new Size(0, 0);
            }

            ShaftAnnotationModel model = state.Model;
            double dimensionY = model.AssemblyBounds.Bottom + ScreenDimensionGap / scale;
            double extensionEndY = dimensionY + ScreenExtensionOvershoot / scale;
            double baselineTopY = Math.Min(model.AssemblyBounds.Top, model.ReferenceY)
                - ScreenBaselineTopExtension / scale;
            double baselineBottomY = Math.Max(extensionEndY, model.ReferenceY);
            double referenceStartX = model.AssemblyBounds.Left - ScreenReferenceExtension / scale;
            double referenceEndX = model.AssemblyBounds.Right + ScreenReferenceExtension / scale;
            double midX = (model.AxisLeftX + model.AxisRightX) / 2.0;
            double textTop = dimensionY + ScreenTextGap / scale;
            double arrowLength = ScreenArrowLength / scale;
            double arrowHalfHeight = ScreenArrowHalfHeight / scale;

            double guideThickness = ShaftAppearance.GuideLineThickness / scale;
            double baselineThickness = ShaftAppearance.BaselineLineThickness / scale;
            double localCenterThickness = ShaftAppearance.LocalCenterLineThickness / scale;
            double dimensionThickness = ShaftAppearance.DimensionLineThickness / scale;
            Brush guideBrush = ShaftAppearance.GuideLineBrush;
            Brush baselineBrush = ShaftAppearance.BaselineLineBrush;
            Brush localCenterBrush = ShaftAppearance.LocalCenterLineBrush;
            Brush dimensionBrush = ShaftAppearance.DimensionLineBrush;

            Line referenceLine = state.ReferenceLine;
            referenceLine.Stroke = guideBrush;
            referenceLine.StrokeThickness = guideThickness;
            referenceLine.X1 = referenceStartX;
            referenceLine.Y1 = model.ReferenceY;
            referenceLine.X2 = referenceEndX;
            referenceLine.Y2 = model.ReferenceY;

            Line baselineLine = state.BaselineLine;
            baselineLine.Stroke = baselineBrush;
            baselineLine.StrokeThickness = baselineThickness;
            baselineLine.X1 = model.AxisLeftX;
            baselineLine.Y1 = baselineTopY;
            baselineLine.X2 = model.AxisLeftX;
            baselineLine.Y2 = baselineBottomY;

            int localCenterCount = Math.Min(state.LocalCenterLines.Count, model.LocalCenterLines.Count);
            for (int i = 0; i < localCenterCount; i++)
            {
                Line localCenterLine = state.LocalCenterLines[i];
                ShaftLocalCenterLine geometry = model.LocalCenterLines[i];
                localCenterLine.Stroke = localCenterBrush;
                localCenterLine.StrokeThickness = localCenterThickness;
                localCenterLine.X1 = geometry.X1;
                localCenterLine.Y1 = geometry.Y;
                localCenterLine.X2 = geometry.X2;
                localCenterLine.Y2 = geometry.Y;
            }

            Line dimensionLine = state.DimensionLine;
            dimensionLine.Stroke = dimensionBrush;
            dimensionLine.StrokeThickness = dimensionThickness;
            dimensionLine.X1 = model.AxisLeftX;
            dimensionLine.Y1 = dimensionY;
            dimensionLine.X2 = model.AxisRightX;
            dimensionLine.Y2 = dimensionY;

            Line leftExtension = state.LeftExtensionLine;
            leftExtension.Stroke = dimensionBrush;
            leftExtension.StrokeThickness = dimensionThickness;
            leftExtension.X1 = model.AxisLeftX;
            leftExtension.Y1 = model.AxisLeftFaceBottomY;
            leftExtension.X2 = model.AxisLeftX;
            leftExtension.Y2 = extensionEndY;

            Line rightExtension = state.RightExtensionLine;
            rightExtension.Stroke = dimensionBrush;
            rightExtension.StrokeThickness = dimensionThickness;
            rightExtension.X1 = model.AxisRightX;
            rightExtension.Y1 = model.AxisRightFaceBottomY;
            rightExtension.X2 = model.AxisRightX;
            rightExtension.Y2 = extensionEndY;

            SetArrowPolygon(
                state.LeftArrow,
                dimensionBrush,
                model.AxisLeftX,
                dimensionY,
                arrowLength,
                arrowHalfHeight,
                true);
            SetArrowPolygon(
                state.RightArrow,
                dimensionBrush,
                model.AxisRightX,
                dimensionY,
                arrowLength,
                arrowHalfHeight,
                false);

            TextBlock text = state.Text;
            text.Foreground = ShaftAppearance.DimensionTextBrush;
            text.FontWeight = FontWeights.Normal;
            Canvas.SetLeft(text, midX - textSize.Width / 2.0);
            Canvas.SetTop(text, textTop);
        }

        internal static void RefreshPresentation(Canvas? annotationCanvas)
        {
            if (annotationCanvas == null)
                return;
            ApplyPresentation(annotationCanvas, GetScale(annotationCanvas));
        }

        private static void SetArrowPolygon(
            Polygon arrow,
            Brush brush,
            double tipX,
            double y,
            double length,
            double halfHeight,
            bool pointsLeft)
        {
            double wingX = pointsLeft ? tipX + length : tipX - length;
            PointCollection points = arrow.Points;
            if (points == null)
            {
                points = new PointCollection();
                arrow.Points = points;
            }
            points.Clear();
            points.Add(new Point(tipX, y));
            points.Add(new Point(wingX, y - halfHeight));
            points.Add(new Point(wingX, y + halfHeight));
            arrow.Fill = brush;
            arrow.Stroke = null;
            arrow.IsHitTestVisible = false;
        }

        internal static bool TryGetActiveModel(
            Canvas? annotationCanvas,
            Canvas? canvas,
            out ShaftAnnotationModel model)
        {
            model = null!;
            if (annotationCanvas != null
                && sStates.TryGetValue(annotationCanvas, out AnnotationState? state)
                && state != null
                && state.IsAttachedTo(annotationCanvas))
            {
                model = state.Model;
                return true;
            }

            return TryGetModel(canvas, null, null, out model);
        }

        internal static Rect ComputeContentBounds(Canvas? canvas, ShaftAnnotationModel model, double scale)
        {
            if (model == null)
                return Rect.Empty;
            if (!IsFinitePositiveNumber(scale))
                scale = 1.0;

            Rect content = model.AssemblyBounds;
            if (!model.HasAxis)
                return content;

            TextBlock probe = CreateTextBlock(FormatTotalLengthText(model.TotalLength));
            probe.FontSize = ScreenFontSize / scale;
            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size textSize = probe.DesiredSize;
            if (!IsFiniteNumber(textSize.Width) || !IsFiniteNumber(textSize.Height)
                || textSize.Width < 0 || textSize.Height < 0)
            {
                textSize = new Size(0, 0);
            }

            double dimensionY = model.AssemblyBounds.Bottom + ScreenDimensionGap / scale;
            double extensionEndY = dimensionY + ScreenExtensionOvershoot / scale;
            double baselineTopY = Math.Min(model.AssemblyBounds.Top, model.ReferenceY)
                - ScreenBaselineTopExtension / scale;
            double baselineBottomY = Math.Max(extensionEndY, model.ReferenceY);
            double referenceStartX = model.AssemblyBounds.Left - ScreenReferenceExtension / scale;
            double referenceEndX = model.AssemblyBounds.Right + ScreenReferenceExtension / scale;
            double midX = (model.AxisLeftX + model.AxisRightX) / 2.0;
            double textTop = dimensionY + ScreenTextGap / scale;
            double arrowHalfHeight = ScreenArrowHalfHeight / scale;

            content = UnionRect(content, CreateLineRect(referenceStartX, model.ReferenceY, referenceEndX, model.ReferenceY));
            content = UnionRect(content, CreateLineRect(
                model.AxisLeftX,
                baselineTopY,
                model.AxisLeftX,
                baselineBottomY));
            foreach (ShaftLocalCenterLine localCenterLine in model.LocalCenterLines)
            {
                content = UnionRect(content, CreateLineRect(
                    localCenterLine.X1,
                    localCenterLine.Y,
                    localCenterLine.X2,
                    localCenterLine.Y));
            }
            content = UnionRect(content, CreateLineRect(
                model.AxisLeftX,
                model.AxisLeftFaceBottomY,
                model.AxisLeftX,
                extensionEndY));
            content = UnionRect(content, CreateLineRect(
                model.AxisRightX,
                model.AxisRightFaceBottomY,
                model.AxisRightX,
                extensionEndY));
            content = UnionRect(content, CreateLineRect(
                model.AxisLeftX,
                dimensionY,
                model.AxisRightX,
                dimensionY));
            content = UnionRect(content, new Rect(
                model.AxisLeftX,
                dimensionY - arrowHalfHeight,
                Math.Max(0, model.AxisRightX - model.AxisLeftX),
                arrowHalfHeight * 2.0));
            content = UnionRect(content, new Rect(
                midX - textSize.Width / 2.0,
                textTop,
                textSize.Width,
                textSize.Height));
            return content;
        }

        internal static bool TryGetModel(
            Canvas? canvas,
            double? explicitAxisLeftX,
            double? explicitAxisRightX,
            out ShaftAnnotationModel model)
        {
            model = null!;
            if (canvas == null)
                return false;

            bool hasBounds = false;
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;

            bool hasAxisPolygon = false;
            double axisMinX = double.PositiveInfinity;
            double axisMaxX = double.NegativeInfinity;
            List<Point> outerAxisPoints = new List<Point>();
            List<ShaftLocalCenterLine> localCenterLines = new List<ShaftLocalCenterLine>();
            double referenceY = canvas.ActualHeight / 2.0;

            foreach (UIElement child in canvas.Children)
            {
                if (child == null || child.Visibility != Visibility.Visible)
                    continue;

                if (child is Polygon polygon && IsPhysicalModelPolygon(polygon))
                {
                    if (!TryGetPolygonBounds(polygon, out Rect polygonBounds))
                        continue;
                    UnionBounds(ref hasBounds, ref minX, ref minY, ref maxX, ref maxY, polygonBounds);

                    if (IsAxisModelPolygon(polygon)
                        && !ShaftAppearance.IsDashedStroke(polygon)
                        && polygon.Points != null)
                    {
                        foreach (Point point in polygon.Points)
                        {
                            if (!IsFiniteNumber(point.X) || !IsFiniteNumber(point.Y))
                                continue;
                            hasAxisPolygon = true;
                            if (point.X < axisMinX) axisMinX = point.X;
                            if (point.X > axisMaxX) axisMaxX = point.X;
                            outerAxisPoints.Add(point);
                        }
                        double centerY = polygonBounds.Y + polygonBounds.Height / 2.0;
                        if (polygonBounds.Width > 0
                            && IsFiniteNumber(centerY)
                            && Math.Abs(centerY - referenceY) > LocalCenterOffsetTolerance)
                        {
                            localCenterLines.Add(new ShaftLocalCenterLine(
                                polygonBounds.X,
                                polygonBounds.X + polygonBounds.Width,
                                centerY));
                        }
                    }
                }
                else if (child is Canvas componentCanvas && IsPhysicalComponentCanvas(componentCanvas))
                {
                    if (!TryGetComponentCanvasBounds(componentCanvas, out Rect componentBounds))
                        continue;
                    UnionBounds(ref hasBounds, ref minX, ref minY, ref maxX, ref maxY, componentBounds);
                }
            }

            if (!hasBounds
                || !IsFiniteNumber(minX)
                || !IsFiniteNumber(minY)
                || !IsFiniteNumber(maxX)
                || !IsFiniteNumber(maxY))
            {
                return false;
            }

            double width = Math.Max(0, maxX - minX);
            double height = Math.Max(0, maxY - minY);
            if (!IsFinitePositiveNumber(width) && !IsFinitePositiveNumber(height))
                return false;

            Rect assemblyBounds = new Rect(minX, minY, width, height);

            bool hasExplicitEndpoints = explicitAxisLeftX.HasValue
                && explicitAxisRightX.HasValue
                && IsFiniteNumber(explicitAxisLeftX.Value)
                && IsFiniteNumber(explicitAxisRightX.Value)
                && explicitAxisRightX.Value > explicitAxisLeftX.Value;

            double axisLeftX;
            double axisRightX;
            if (hasExplicitEndpoints)
            {
                axisLeftX = explicitAxisLeftX!.Value;
                axisRightX = explicitAxisRightX!.Value;
            }
            else if (hasAxisPolygon && axisMaxX > axisMinX)
            {
                axisLeftX = axisMinX;
                axisRightX = axisMaxX;
            }
            else
            {
                model = new ShaftAnnotationModel(
                    assemblyBounds,
                    false,
                    assemblyBounds.Left,
                    assemblyBounds.Right,
                    assemblyBounds.Bottom,
                    assemblyBounds.Bottom,
                    referenceY,
                    Array.Empty<ShaftLocalCenterLine>());
                return true;
            }

            bool hasAxis = hasAxisPolygon && axisRightX > axisLeftX;
            double leftFaceBottomY = FindFaceBottomY(outerAxisPoints, axisLeftX, assemblyBounds.Bottom);
            double rightFaceBottomY = FindFaceBottomY(outerAxisPoints, axisRightX, assemblyBounds.Bottom);

            model = new ShaftAnnotationModel(
                assemblyBounds,
                hasAxis,
                axisLeftX,
                axisRightX,
                leftFaceBottomY,
                rightFaceBottomY,
                referenceY,
                localCenterLines);
            return true;
        }

        private static double FindFaceBottomY(List<Point> outerAxisPoints, double endX, double fallback)
        {
            if (outerAxisPoints == null || outerAxisPoints.Count == 0)
                return fallback;

            const double tolerance = 1e-3;
            double bestAtEnd = double.NegativeInfinity;
            bool foundAtEnd = false;
            double globalMaxY = double.NegativeInfinity;
            foreach (Point point in outerAxisPoints)
            {
                if (point.Y > globalMaxY)
                    globalMaxY = point.Y;
                if (Math.Abs(point.X - endX) <= tolerance)
                {
                    if (point.Y > bestAtEnd)
                        bestAtEnd = point.Y;
                    foundAtEnd = true;
                }
            }
            if (foundAtEnd && IsFiniteNumber(bestAtEnd))
                return bestAtEnd;
            if (IsFiniteNumber(globalMaxY))
                return globalMaxY;
            return fallback;
        }

        private static TextBlock CreateTextBlock(string textValue)
        {
            TextBlock text = new TextBlock
            {
                Text = textValue,
                FontFamily = AnnotationFontFamily,
                FontSize = ScreenFontSize,
                FontWeight = FontWeights.Normal,
                Foreground = ShaftAppearance.DimensionTextBrush,
                TextWrapping = TextWrapping.NoWrap,
                IsHitTestVisible = false,
                SnapsToDevicePixels = true
            };
            return text;
        }

        private static Line CreateAnnotationLine(object roleTag)
        {
            return new Line
            {
                Tag = roleTag,
                Stroke = ShaftAppearance.DimensionLineBrush,
                StrokeThickness = ShaftAppearance.DimensionLineThickness,
                IsHitTestVisible = false,
                SnapsToDevicePixels = true
            };
        }

        private static Polygon CreateAnnotationArrow()
        {
            return new Polygon
            {
                Tag = ShaftAppearance.AnnotationArrowTag,
                Fill = ShaftAppearance.DimensionLineBrush,
                Stroke = null,
                IsHitTestVisible = false,
                SnapsToDevicePixels = true,
                Points = new PointCollection()
            };
        }

        private static bool IsPhysicalModelPolygon(Polygon polygon)
        {
            return polygon.Tag is AxisTagWithParam || polygon.Tag is Shaft.ComponentKey;
        }

        private static bool IsAxisModelPolygon(Polygon polygon)
        {
            return polygon.Tag is AxisTagWithParam
                || (polygon.Tag is Shaft.ComponentKey key && key.Type == PolygonType.Axis);
        }

        private static bool IsPhysicalComponentCanvas(Canvas componentCanvas)
        {
            return componentCanvas.Tag is Shaft.ComponentKey;
        }

        private static bool TryGetPolygonBounds(Polygon polygon, out Rect polygonBounds)
        {
            polygonBounds = Rect.Empty;
            if (polygon == null || polygon.Points == null || polygon.Points.Count == 0)
                return false;

            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            bool hasPoint = false;

            foreach (Point point in polygon.Points)
            {
                if (!IsFiniteNumber(point.X) || !IsFiniteNumber(point.Y))
                    continue;
                hasPoint = true;
                if (point.X < minX) minX = point.X;
                if (point.Y < minY) minY = point.Y;
                if (point.X > maxX) maxX = point.X;
                if (point.Y > maxY) maxY = point.Y;
            }

            if (!hasPoint)
                return false;

            double width = Math.Max(0, maxX - minX);
            double height = Math.Max(0, maxY - minY);
            if (!IsFinitePositiveNumber(width) && !IsFinitePositiveNumber(height))
                return false;

            polygonBounds = new Rect(minX, minY, width, height);
            return true;
        }

        private static bool TryGetComponentCanvasBounds(Canvas componentCanvas, out Rect componentBounds)
        {
            componentBounds = Rect.Empty;
            if (componentCanvas == null)
                return false;

            double centerX = Canvas.GetLeft(componentCanvas);
            double centerY = Canvas.GetTop(componentCanvas);
            if (!IsFiniteNumber(centerX) || !IsFiniteNumber(centerY))
                return false;

            bool hasShape = false;
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;

            foreach (UIElement child in componentCanvas.Children)
            {
                if (child is not Shape shape
                    || ShaftAppearance.IsHighlightLayer(shape)
                    || ShaftAppearance.IsDashedStroke(shape))
                {
                    continue;
                }
                if (!TryGetShapeBounds(shape, out Rect shapeBounds))
                    continue;
                UnionBounds(ref hasShape, ref minX, ref minY, ref maxX, ref maxY, shapeBounds);
            }

            if (hasShape)
            {
                double width = Math.Max(0, maxX - minX);
                double height = Math.Max(0, maxY - minY);
                if (!IsFinitePositiveNumber(width) && !IsFinitePositiveNumber(height))
                    return false;
                componentBounds = new Rect(centerX + minX, centerY + minY, width, height);
                return IsFiniteNumber(componentBounds.X)
                    && IsFiniteNumber(componentBounds.Y)
                    && IsFiniteNumber(componentBounds.Width)
                    && IsFiniteNumber(componentBounds.Height);
            }

            if (!IsFinitePositiveNumber(componentCanvas.Width)
                || !IsFinitePositiveNumber(componentCanvas.Height))
            {
                return false;
            }

            componentBounds = new Rect(
                centerX - componentCanvas.Width / 2.0,
                centerY - componentCanvas.Height / 2.0,
                componentCanvas.Width,
                componentCanvas.Height);
            return IsFiniteNumber(componentBounds.X)
                && IsFiniteNumber(componentBounds.Y)
                && IsFinitePositiveNumber(componentBounds.Width)
                && IsFinitePositiveNumber(componentBounds.Height);
        }

        private static bool TryGetShapeBounds(Shape shape, out Rect bounds)
        {
            bounds = Rect.Empty;
            if (shape == null)
                return false;

            bool hasGeometry = false;
            double left = 0;
            double top = 0;
            double width = 0;
            double height = 0;

            if (shape is Polygon polygon)
            {
                if (polygon.Points == null || polygon.Points.Count == 0)
                    return false;
                double minX = double.PositiveInfinity;
                double minY = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;
                double maxY = double.NegativeInfinity;
                bool hasPoint = false;
                foreach (Point point in polygon.Points)
                {
                    if (!IsFiniteNumber(point.X) || !IsFiniteNumber(point.Y))
                        continue;
                    hasPoint = true;
                    if (point.X < minX) minX = point.X;
                    if (point.Y < minY) minY = point.Y;
                    if (point.X > maxX) maxX = point.X;
                    if (point.Y > maxY) maxY = point.Y;
                }
                if (!hasPoint)
                    return false;
                left = minX;
                top = minY;
                width = Math.Max(0, maxX - minX);
                height = Math.Max(0, maxY - minY);
                hasGeometry = true;
            }
            else if (shape is Line line)
            {
                if (!IsFiniteNumber(line.X1) || !IsFiniteNumber(line.Y1)
                    || !IsFiniteNumber(line.X2) || !IsFiniteNumber(line.Y2))
                {
                    return false;
                }
                left = Math.Min(line.X1, line.X2);
                top = Math.Min(line.Y1, line.Y2);
                width = Math.Abs(line.X2 - line.X1);
                height = Math.Abs(line.Y2 - line.Y1);
                hasGeometry = true;
            }
            else if (shape is Rectangle rectangle)
            {
                left = 0;
                top = 0;
                width = rectangle.Width;
                height = rectangle.Height;
                hasGeometry = IsFiniteNumber(width) && IsFiniteNumber(height) && width >= 0 && height >= 0;
            }
            else if (shape is Ellipse ellipse)
            {
                left = 0;
                top = 0;
                width = ellipse.Width;
                height = ellipse.Height;
                hasGeometry = IsFiniteNumber(width) && IsFiniteNumber(height) && width >= 0 && height >= 0;
            }
            else if (shape is Path path)
            {
                if (path.Data == null)
                    return false;
                Rect dataBounds = path.Data.Bounds;
                if (dataBounds.IsEmpty
                    || !IsFiniteNumber(dataBounds.X)
                    || !IsFiniteNumber(dataBounds.Y)
                    || !IsFiniteNumber(dataBounds.Width)
                    || !IsFiniteNumber(dataBounds.Height))
                {
                    return false;
                }
                left = dataBounds.X;
                top = dataBounds.Y;
                width = dataBounds.Width;
                height = dataBounds.Height;
                hasGeometry = true;
            }

            if (!hasGeometry)
                return false;

            left += GetCanvasOffsetX(shape);
            top += GetCanvasOffsetY(shape);
            Rect localBounds = new Rect(left, top, Math.Max(0, width), Math.Max(0, height));

            Transform? renderTransform = shape.RenderTransform;
            if (renderTransform != null && !renderTransform.Value.IsIdentity)
            {
                localBounds = renderTransform.TransformBounds(localBounds);
            }

            if (!IsFiniteNumber(localBounds.X)
                || !IsFiniteNumber(localBounds.Y)
                || !IsFiniteNumber(localBounds.Width)
                || !IsFiniteNumber(localBounds.Height))
            {
                return false;
            }

            bounds = localBounds;
            return true;
        }

        private static double GetCanvasOffsetX(UIElement element)
        {
            double value = Canvas.GetLeft(element);
            return IsFiniteNumber(value) ? value : 0.0;
        }

        private static double GetCanvasOffsetY(UIElement element)
        {
            double value = Canvas.GetTop(element);
            return IsFiniteNumber(value) ? value : 0.0;
        }

        private static void UnionBounds(
            ref bool hasBounds,
            ref double minX,
            ref double minY,
            ref double maxX,
            ref double maxY,
            Rect rect)
        {
            if (rect.IsEmpty)
                return;
            if (rect.X < minX) minX = rect.X;
            if (rect.Y < minY) minY = rect.Y;
            double right = rect.X + rect.Width;
            double bottom = rect.Y + rect.Height;
            if (right > maxX) maxX = right;
            if (bottom > maxY) maxY = bottom;
            hasBounds = true;
        }

        private static Rect CreateLineRect(double x1, double y1, double x2, double y2)
        {
            double left = Math.Min(x1, x2);
            double top = Math.Min(y1, y2);
            return new Rect(left, top, Math.Abs(x2 - x1), Math.Abs(y2 - y1));
        }

        private static Rect UnionRect(Rect first, Rect second)
        {
            if (first.IsEmpty)
                return second;
            if (second.IsEmpty)
                return first;
            double left = Math.Min(first.Left, second.Left);
            double top = Math.Min(first.Top, second.Top);
            double right = Math.Max(first.Right, second.Right);
            double bottom = Math.Max(first.Bottom, second.Bottom);
            return new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        }

        private static DoubleCollection CreateFrozenDoubleCollection(params double[] values)
        {
            DoubleCollection collection = new DoubleCollection(values);
            collection.Freeze();
            return collection;
        }

        private static bool IsFiniteNumber(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFinitePositiveNumber(double value)
        {
            return IsFiniteNumber(value) && value > 0;
        }
    }

    internal sealed class ShaftAnnotationModel
    {
        public ShaftAnnotationModel(
            Rect assemblyBounds,
            bool hasAxis,
            double axisLeftX,
            double axisRightX,
            double axisLeftFaceBottomY,
            double axisRightFaceBottomY,
            double referenceY,
            IReadOnlyList<ShaftLocalCenterLine> localCenterLines)
        {
            AssemblyBounds = assemblyBounds;
            HasAxis = hasAxis;
            AxisLeftX = axisLeftX;
            AxisRightX = axisRightX;
            AxisLeftFaceBottomY = axisLeftFaceBottomY;
            AxisRightFaceBottomY = axisRightFaceBottomY;
            ReferenceY = referenceY;
            LocalCenterLines = localCenterLines ?? Array.Empty<ShaftLocalCenterLine>();
        }

        public Rect AssemblyBounds { get; }
        public bool HasAxis { get; }
        public double AxisLeftX { get; }
        public double AxisRightX { get; }
        public double AxisLeftFaceBottomY { get; }
        public double AxisRightFaceBottomY { get; }
        public double ReferenceY { get; }
        public IReadOnlyList<ShaftLocalCenterLine> LocalCenterLines { get; }
        public double TotalLength => AxisRightX - AxisLeftX;
    }

    internal readonly struct ShaftLocalCenterLine
    {
        public ShaftLocalCenterLine(double x1, double x2, double y)
        {
            X1 = x1;
            X2 = x2;
            Y = y;
        }

        public double X1 { get; }
        public double X2 { get; }
        public double Y { get; }
    }
}
