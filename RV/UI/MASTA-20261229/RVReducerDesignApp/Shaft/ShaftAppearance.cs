using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 二维装配视图外观集中入口：白纸、中性灰轴实体、低饱和轮件剖面与支承配色、
    /// 统一蓝色选择/轮廓强调。只作用于当前轴侧二维画布的呈现属性，
    /// 不修改模型几何、对象映射、命中规则、求解或存储字段。
    /// </summary>
    internal static class ShaftAppearance
    {
        // 轴体：中性灰实体 + 克制清晰轮廓；内孔保持白色与虚线表达。
        internal static readonly Brush AxisMaterialFillBrush = CreateBrush(228, 231, 234);
        internal static readonly Brush AxisOutlineBrush = CreateBrush(89, 99, 110);
        internal static readonly Brush AxisBoreBrush = CreateBrush(125, 136, 148);
        internal const double AxisOutlineThickness = 0.40;
        internal const double AxisBoreThickness = 0.25;

        // 轮件剖面：低饱和灰绿底色与剖面线。
        internal static readonly Brush SectionFillBrush = CreateBrush(232, 238, 230);
        internal static readonly Brush SectionOutlineBrush = CreateBrush(97, 112, 95);
        internal static readonly Brush SectionHatchBrush = CreateBrush(143, 160, 140);
        internal const double SectionOutlineThickness = 0.32;
        internal const double SectionHatchThickness = 0.12;

        // 支承：低饱和暖色线条，与轴体区分；仅表达类别，不代表计算状态。
        internal static readonly Brush SupportLineBrush = CreateBrush(156, 124, 92);
        internal static readonly Brush SupportHatchBrush = CreateBrush(191, 165, 138);
        internal static readonly Brush SupportSurfaceFillBrush = CreateBrush(255, 253, 250);
        internal const double SupportOutlineThickness = 0.32;
        internal const double SupportHatchThickness = 0.12;

        // 工程中心线、尺寸与参考线。
        internal static readonly Brush EngineeringCenterLineBrush = CreateBrush(135, 149, 163);
        internal const double EngineeringCenterLineThickness = 0.14;
        // 全局水平参考中心轴线：清晰但克制的蓝灰，区别于选中亮蓝 #2C6DBA。
        internal static readonly Brush GuideLineBrush = CreateBrush(95, 124, 153);
        // 标注层按屏幕尺寸补偿（线宽为屏幕上 DIP 基准），保证缩放后参考线与尺寸界线清晰克制。
        internal const double GuideLineThickness = 1.05;
        // 独立竖向基线：短虚线蓝灰/灰青，位于尺寸界线之下图层。
        internal static readonly Brush BaselineLineBrush = CreateBrush(127, 149, 164);
        internal const double BaselineLineThickness = 0.90;
        // 偏心轴段局部几何中心线：同色系较细短划线。
        internal static readonly Brush LocalCenterLineBrush = CreateBrush(127, 149, 164);
        internal const double LocalCenterLineThickness = 0.75;
        internal static readonly Brush DimensionLineBrush = CreateBrush(95, 107, 119);
        internal const double DimensionLineThickness = 0.90;
        internal static readonly Brush DimensionTextBrush = CreateBrush(60, 71, 82);

        // 选择：与 RV 壳体浅蓝/蓝色一致（ShellAccentBrush #2C6DBA / ShellAccentSoftBrush #EAF2FC）。
        internal static readonly Brush SelectionStrokeBrush = CreateBrush(44, 109, 186);
        internal static readonly Brush SelectionFillBrush = CreateBrush(234, 242, 252);
        internal const double SelectionStrokeThickness = 1.0;

        internal static readonly object SectionFillTag = new object();
        internal static readonly object SectionHatchTag = new object();

        // 标注图元角色（仅呈现元数据，不参与命中、模型或几何计算）。
        internal static readonly object AnnotationGuideTag = new object();
        internal static readonly object AnnotationDimensionTag = new object();
        internal static readonly object AnnotationBaselineTag = new object();
        internal static readonly object AnnotationLocalCenterLineTag = new object();
        internal static readonly object AnnotationArrowTag = new object();

        private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// 为一次完整二维重绘套用基础外观。必须在轴段与全部部件绘制完成后调用。
        /// 装饰层（轮件实材料底色）不接收鼠标事件。
        /// </summary>
        internal static void ApplyBaseAppearance(Canvas? annotationCanvas, Canvas? canvas)
        {
            if (canvas != null)
            {
                foreach (UIElement child in canvas.Children)
                {
                    if (child is Polygon axisPolygon && axisPolygon.Tag is AxisTagWithParam)
                    {
                        ApplyAxisBaseAppearance(axisPolygon);
                    }
                    else if (child is Canvas componentCanvas
                        && componentCanvas.Tag is Shaft.ComponentKey key)
                    {
                        switch (key.Type)
                        {
                            case PolygonType.Bearing:
                                ApplyBearingBaseAppearance(componentCanvas);
                                break;
                            case PolygonType.Gear:
                                ApplyGearBaseAppearance(componentCanvas);
                                break;
                            case PolygonType.CycloidWheel:
                                ApplyCycloidWheelBaseAppearance(componentCanvas);
                                break;
                        }
                    }
                }
            }

            if (annotationCanvas != null)
                ApplyAnnotationBaseAppearance(annotationCanvas);
        }

        private static void ApplyAxisBaseAppearance(Polygon polygon)
        {
            if (polygon == null)
                return;

            if (IsDashedStroke(polygon))
            {
                // 零面积虚线内孔（实心轴/零孔径）保留 Points/Tag/StrokeDashArray 等元数据，
                // 仅隐藏退化轮廓线，避免放大后压盖已明确绘制的中心轴线。
                if (IsZeroAreaPolygon(polygon))
                {
                    polygon.Stroke = null;
                    return;
                }
                // 内孔保持原有虚线表达与白色通透区域，避免外径灰底封孔。
                polygon.Fill = Brushes.White;
                polygon.Stroke = AxisBoreBrush;
                polygon.StrokeThickness = AxisBoreThickness;
                return;
            }

            polygon.Fill = AxisMaterialFillBrush;
            polygon.Stroke = AxisOutlineBrush;
            polygon.StrokeThickness = AxisOutlineThickness;
        }

        /// <summary>
        /// 用三角扇面积与包围盒面积判定退化多边形（共线/零面积），保留任意微小但真实有面积的内孔。
        /// </summary>
        private static bool IsZeroAreaPolygon(Polygon polygon)
        {
            PointCollection? points = polygon?.Points;
            if (points == null || points.Count < 3)
                return true;

            double originX = points[0].X;
            double originY = points[0].Y;
            double twiceArea = 0.0;
            double minX = originX;
            double maxX = originX;
            double minY = originY;
            double maxY = originY;
            foreach (Point point in points)
            {
                if (point.X < minX) minX = point.X;
                if (point.X > maxX) maxX = point.X;
                if (point.Y < minY) minY = point.Y;
                if (point.Y > maxY) maxY = point.Y;
            }
            for (int i = 1; i < points.Count - 1; i++)
            {
                double ax = points[i].X - originX;
                double ay = points[i].Y - originY;
                double bx = points[i + 1].X - originX;
                double by = points[i + 1].Y - originY;
                twiceArea += ax * by - ay * bx;
            }

            double boundsArea = Math.Max(0.0, maxX - minX) * Math.Max(0.0, maxY - minY);
            double tolerance = 1e-12 * Math.Max(1.0, boundsArea);
            return Math.Abs(twiceArea) <= tolerance;
        }

        private static void ApplyGearBaseAppearance(Canvas container)
        {
            foreach (Shape shape in EnumerateShapes(container))
            {
                if (IsHighlightLayer(shape))
                    continue;

                if (shape is Polygon polygon)
                {
                    polygon.Fill = SectionFillBrush;
                    if (polygon.Stroke != null)
                    {
                        polygon.Stroke = SectionOutlineBrush;
                        polygon.StrokeThickness = SectionOutlineThickness;
                    }
                }
                else if (shape is Line line)
                {
                    ApplySectionLine(line);
                }
            }
        }

        private static void ApplyCycloidWheelBaseAppearance(Canvas container)
        {
            foreach (Shape shape in EnumerateShapes(container))
            {
                if (IsHighlightLayer(shape))
                    continue;

                if (IsSectionFillShape(shape))
                {
                    shape.Fill = SectionFillBrush;
                    shape.Stroke = null;
                    continue;
                }

                if (shape is Line line)
                {
                    ApplySectionLine(line);
                }
                else if (shape is Path path)
                {
                    if (IsSectionHatchShape(path))
                    {
                        path.Stroke = SectionHatchBrush;
                        path.StrokeThickness = SectionHatchThickness;
                    }
                    else if (path.Stroke != null)
                    {
                        path.Stroke = SectionOutlineBrush;
                        path.StrokeThickness = SectionOutlineThickness;
                    }
                }
                else if (shape is Polygon polygon)
                {
                    if (polygon.Stroke != null)
                    {
                        polygon.Stroke = SectionOutlineBrush;
                        polygon.StrokeThickness = SectionOutlineThickness;
                    }
                }
            }
        }

        private static void ApplySectionLine(Line line)
        {
            if (IsDashedStroke(line))
            {
                // 工程中心线保持点划线线型，弱化为中性蓝灰。
                line.Stroke = EngineeringCenterLineBrush;
                line.StrokeThickness = EngineeringCenterLineThickness;
                return;
            }

            line.Stroke = SectionOutlineBrush;
            line.StrokeThickness = SectionOutlineThickness;
        }

        private static void ApplyBearingBaseAppearance(Canvas container)
        {
            foreach (Shape shape in EnumerateShapes(container))
            {
                if (IsHighlightLayer(shape))
                    continue;

                if (shape is Line line)
                {
                    if (IsDashedStroke(line))
                    {
                        line.Stroke = EngineeringCenterLineBrush;
                        line.StrokeThickness = EngineeringCenterLineThickness;
                    }
                    else
                    {
                        line.Stroke = SupportLineBrush;
                        line.StrokeThickness = SupportOutlineThickness;
                    }
                    continue;
                }

                if (shape is Path path)
                {
                    if (!IsDashedStroke(path))
                    {
                        path.Stroke = SupportLineBrush;
                        path.StrokeThickness = SupportOutlineThickness;
                    }
                    continue;
                }

                if (shape is Polygon polygon)
                {
                    if (TryWarmHatchFill(polygon))
                    {
                        if (polygon.Stroke != null)
                        {
                            polygon.Stroke = SupportLineBrush;
                            polygon.StrokeThickness = SupportOutlineThickness;
                        }
                        continue;
                    }

                    WarmSolidFill(polygon);
                    if (polygon.Stroke != null)
                    {
                        polygon.Stroke = SupportLineBrush;
                        polygon.StrokeThickness = SupportOutlineThickness;
                    }
                    continue;
                }

                if (shape is Ellipse ellipse)
                {
                    WarmSolidFill(ellipse);
                    ellipse.Stroke = SupportLineBrush;
                    ellipse.StrokeThickness = SupportOutlineThickness;
                    continue;
                }

                if (shape is Rectangle rectangle)
                {
                    if (rectangle.Stroke != null)
                    {
                        rectangle.Stroke = SupportLineBrush;
                        rectangle.StrokeThickness = SupportOutlineThickness;
                    }
                    continue;
                }
            }
        }

        private static void WarmSolidFill(Shape shape)
        {
            if (shape.Fill is SolidColorBrush solid
                && solid.Color.R == Colors.White.R
                && solid.Color.G == Colors.White.G
                && solid.Color.B == Colors.White.B)
            {
                shape.Fill = SupportSurfaceFillBrush;
            }
        }

        /// <summary>
        /// 保留原斜线图案几何与间距，仅把填充画笔或剖面线切换为低饱和暖色。
        /// </summary>
        private static bool TryWarmHatchFill(Shape shape)
        {
            if (shape.Fill is not DrawingBrush drawingBrush
                || drawingBrush.Drawing is not GeometryDrawing geometryDrawing)
            {
                return false;
            }

            try
            {
                DrawingBrush replacement = (DrawingBrush)drawingBrush.Clone();
                Pen pen = new Pen(SupportHatchBrush, SupportHatchThickness)
                {
                    StartLineCap = PenLineCap.Flat,
                    EndLineCap = PenLineCap.Flat
                };
                replacement.Drawing = new GeometryDrawing
                {
                    Geometry = geometryDrawing.Geometry,
                    Pen = pen
                };
                shape.Fill = replacement;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void ApplyAnnotationBaseAppearance(Canvas annotationCanvas)
        {
            foreach (UIElement child in annotationCanvas.Children)
            {
                if (child is Line line)
                {
                    if (ReferenceEquals(line.Tag, AnnotationGuideTag))
                    {
                        // 全局水平中心轴线：较长长短划线。
                        line.Stroke = GuideLineBrush;
                        line.StrokeThickness = GuideLineThickness;
                    }
                    else if (ReferenceEquals(line.Tag, AnnotationBaselineTag))
                    {
                        // 独立竖向基线：短虚线，层级低于尺寸界线。
                        line.Stroke = BaselineLineBrush;
                        line.StrokeThickness = BaselineLineThickness;
                    }
                    else if (ReferenceEquals(line.Tag, AnnotationLocalCenterLineTag))
                    {
                        // 偏心轴段局部几何中心线：同色系较细短划线。
                        line.Stroke = LocalCenterLineBrush;
                        line.StrokeThickness = LocalCenterLineThickness;
                    }
                    else
                    {
                        // 尺寸线及尺寸界线：中性细线（不依据屏幕坐标或虚线猜测用途）。
                        line.Stroke = DimensionLineBrush;
                        line.StrokeThickness = DimensionLineThickness;
                    }
                }
                else if (child is Polygon polygon
                    && ReferenceEquals(polygon.Tag, AnnotationArrowTag))
                {
                    // 实心尺寸箭头：与尺寸线同色填充，无描边。
                    polygon.Fill = DimensionLineBrush;
                    polygon.Stroke = null;
                }
                else if (child is TextBlock textBlock)
                {
                    textBlock.Foreground = DimensionTextBrush;
                    textBlock.FontWeight = FontWeights.Normal;
                }
            }
        }

        /// <summary>
        /// 在轮件实材料区域下方添加低饱和灰绿底色；不覆盖内孔/间隙，且不接收鼠标事件。
        /// </summary>
        internal static void AddSectionFill(Canvas container, double x, double y, double width, double height)
        {
            if (container == null
                || !double.IsFinite(x)
                || !double.IsFinite(y)
                || !double.IsFinite(width)
                || !double.IsFinite(height)
                || width <= 0
                || height <= 0)
            {
                return;
            }

            Rectangle fill = new Rectangle
            {
                Width = width,
                Height = height,
                Fill = SectionFillBrush,
                Stroke = null,
                IsHitTestVisible = false,
                SnapsToDevicePixels = true,
                Tag = SectionFillTag
            };
            Canvas.SetLeft(fill, x);
            Canvas.SetTop(fill, y);
            Panel.SetZIndex(fill, -10);
            container.Children.Insert(0, fill);
        }

        internal static bool IsSectionFillShape(Shape shape)
        {
            return shape != null && ReferenceEquals(shape.Tag, SectionFillTag);
        }

        internal static bool IsSectionHatchShape(Shape shape)
        {
            return shape != null && ReferenceEquals(shape.Tag, SectionHatchTag);
        }

        internal static bool IsHighlightLayer(Shape shape)
        {
            return shape is Rectangle rectangle
                && string.Equals(rectangle.Name, "HighlightLayer", StringComparison.Ordinal);
        }

        internal static bool IsDashedStroke(Shape shape)
        {
            return shape?.StrokeDashArray != null && shape.StrokeDashArray.Count > 0;
        }

        internal static IEnumerable<Shape> EnumerateShapes(DependencyObject? root)
        {
            if (root is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                {
                    if (child is Shape shape)
                    {
                        yield return shape;
                    }
                    else if (child is Panel childPanel)
                    {
                        foreach (Shape nested in EnumerateShapes(childPanel))
                            yield return nested;
                    }
                }
            }
        }
    }

    /// <summary>
    /// 选择外观与准确恢复：所有选择路径（手动点选、参数对象联动、右键、清除、重绘、自动预览）
    /// 统一经过 ApplyAxisSelectionVisual / ApplyComponentSelectionVisual，
    /// 并在 ClearHighlight 中经 RestoreSelectionVisuals 按快照恢复原 Brush/Thickness/Fill。
    /// </summary>
    public partial class CTANGirderPage
    {
        private sealed class SelectionShapeSnapshot
        {
            public Brush? Stroke { get; set; }
            public double StrokeThickness { get; set; }
            public Brush? Fill { get; set; }
        }

        private readonly Dictionary<Shape, SelectionShapeSnapshot> mSelectionShapeSnapshots =
            new Dictionary<Shape, SelectionShapeSnapshot>(ReferenceEqualityComparer.Instance);
        private readonly List<Shape> mSelectionShapeOrder = new List<Shape>();

        private void ApplyAxisSelectionVisual(Polygon polygon)
        {
            if (polygon == null)
                return;

            CaptureSelectionSnapshot(polygon);
            polygon.Stroke = ShaftAppearance.SelectionStrokeBrush;
            polygon.StrokeThickness = ShaftAppearance.SelectionStrokeThickness;
            polygon.Fill = ShaftAppearance.SelectionFillBrush;
        }

        private void ApplyComponentSelectionVisual(Canvas container)
        {
            if (container == null)
                return;

            PolygonType componentType = container.Tag is Shaft.ComponentKey key
                ? key.Type
                : PolygonType.None;

            foreach (Shape shape in ShaftAppearance.EnumerateShapes(container))
            {
                if (ShaftAppearance.IsHighlightLayer(shape))
                    continue;
                // 摆线轮剖面 hatch 不强调；轴承真实轮廓 Path 可选且保留其 Fill 与虚线语义。
                if (ShaftAppearance.IsSectionHatchShape(shape))
                    continue;
                if (shape is Path)
                {
                    if (componentType != PolygonType.Bearing)
                        continue;
                }
                else if (ShaftAppearance.IsDashedStroke(shape))
                {
                    // 工程虚线中心线保留原有表达，不作为组件轮廓强调。
                    continue;
                }

                bool tintFill = CanTintSelectionFill(shape);
                if (shape.Stroke == null && !tintFill)
                    continue;

                CaptureSelectionSnapshot(shape);
                if (shape.Stroke != null)
                {
                    shape.Stroke = ShaftAppearance.SelectionStrokeBrush;
                    shape.StrokeThickness = ShaftAppearance.SelectionStrokeThickness;
                }
                if (tintFill)
                    shape.Fill = ShaftAppearance.SelectionFillBrush;
            }
        }

        private static bool CanTintSelectionFill(Shape shape)
        {
            // 只有明确标记为实材料装饰的 SectionFill 允许浅蓝填充；
            // 其余白色/实色填充（可能是轴承镂空、遮罩、滚珠等）一律保持原样。
            return ShaftAppearance.IsSectionFillShape(shape);
        }

        private void CaptureSelectionSnapshot(Shape shape)
        {
            if (shape == null || mSelectionShapeSnapshots.ContainsKey(shape))
                return;

            mSelectionShapeSnapshots[shape] = new SelectionShapeSnapshot
            {
                Stroke = shape.Stroke,
                StrokeThickness = shape.StrokeThickness,
                Fill = shape.Fill
            };
            mSelectionShapeOrder.Add(shape);
        }

        private void RestoreSelectionVisuals()
        {
            for (int i = mSelectionShapeOrder.Count - 1; i >= 0; i--)
            {
                Shape shape = mSelectionShapeOrder[i];
                if (shape == null)
                    continue;
                if (mSelectionShapeSnapshots.TryGetValue(shape, out SelectionShapeSnapshot? snapshot)
                    && snapshot != null)
                {
                    shape.Stroke = snapshot.Stroke;
                    shape.StrokeThickness = snapshot.StrokeThickness;
                    shape.Fill = snapshot.Fill;
                }
            }
            mSelectionShapeOrder.Clear();
            mSelectionShapeSnapshots.Clear();
        }
    }
}
