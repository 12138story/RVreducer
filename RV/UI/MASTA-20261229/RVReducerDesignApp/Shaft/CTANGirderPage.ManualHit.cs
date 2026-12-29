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
        private const double ManualHitEpsilon = 1e-6;

        private Shaft.ComponentKey? HitManualShaft(Point point)
        {
            return TryHitManualShaftWithGeometry(point, out Shaft.ComponentKey key, out _)
                ? key
                : (Shaft.ComponentKey?)null;
        }

        private bool TryHitManualShaftWithGeometry(
            Point point,
            out Shaft.ComponentKey hitKey,
            out int splitIndex)
        {
            hitKey = default;
            splitIndex = -1;

            if (Pcanvas == null
                || !IsManualHitFinite(point.X)
                || !IsManualHitFinite(point.Y))
            {
                return false;
            }

            List<Polygon> axisOuters = new List<Polygon>();
            List<Polygon> axisInners = new List<Polygon>();
            List<(Canvas Container, Shaft.ComponentKey Key)> bearings = new List<(Canvas, Shaft.ComponentKey)>();
            List<(Canvas Container, Shaft.ComponentKey Key)> gears = new List<(Canvas, Shaft.ComponentKey)>();
            List<(Canvas Container, Shaft.ComponentKey Key)> wheels = new List<(Canvas, Shaft.ComponentKey)>();

            foreach (UIElement child in Pcanvas.Children)
            {
                if (child is Polygon polygon && TryGetManualAxisKey(polygon.Tag, out _))
                {
                    if (IsManualDashedPolygon(polygon))
                        axisInners.Add(polygon);
                    else
                        axisOuters.Add(polygon);
                    continue;
                }

                if (child is not Canvas container || container.Tag is not Shaft.ComponentKey key)
                    continue;

                switch (key.Type)
                {
                    case PolygonType.Bearing:
                        bearings.Add((container, key));
                        break;
                    case PolygonType.Gear:
                        gears.Add((container, key));
                        break;
                    case PolygonType.CycloidWheel:
                        wheels.Add((container, key));
                        break;
                }
            }

            // 1. 轴身按实际剖面多边形命中，排除虚线内孔与退化内孔线。
            foreach (Polygon outer in axisOuters)
            {
                if (!ManualPointInPolygon(outer.Points, point))
                    continue;

                bool insideBore = false;
                foreach (Polygon inner in axisInners)
                {
                    if (!ManualAxisTagsMatch(inner.Tag, outer.Tag))
                        continue;
                    if (ManualPolygonHasArea(inner.Points)
                        && ManualPointInPolygon(inner.Points, point))
                    {
                        insideBore = true;
                        break;
                    }
                }

                if (!insideBore && TryGetManualAxisKey(outer.Tag, out Shaft.ComponentKey axisKey))
                {
                    hitKey = axisKey;
                    splitIndex = TryGetManualAxisGeometryIndex(outer.Tag, out int geometryIndex)
                        ? geometryIndex
                        : -1;
                    return true;
                }
            }

            if (currentShaft == null)
                return false;

            // 2. 轴承（含摆线轮配套滚针）优先于摆线轮；内孔不参与命中。
            foreach (var entry in bearings)
            {
                Canvas container = entry.Container;
                Shaft.ComponentKey key = entry.Key;
                if (!TryGetCurrentShaftGraphicByKey(key, out object? graphic)
                    || graphic is not DrawBearing bearing
                    || !TryGetManualComponentLocal(container, point, out Point local))
                {
                    continue;
                }
                if (ManualPointInBearing(bearing, local))
                {
                    hitKey = key;
                    return true;
                }
            }

            // 3. 齿轮按实际矩形齿坯命中；轴身已在前面优先返回，不被齿轮矩形遮蔽。
            foreach (var entry in gears)
            {
                Canvas container = entry.Container;
                Shaft.ComponentKey key = entry.Key;
                if (!TryGetCurrentShaftGraphicByKey(key, out object? graphic)
                    || graphic is not DrawGear gear
                    || !TryGetManualComponentLocal(container, point, out Point local))
                {
                    continue;
                }
                if (ManualPointInGear(gear, local))
                {
                    hitKey = key;
                    return true;
                }
            }

            // 4. 摆线轮按剖面实体命中，排除中心内孔。
            foreach (var entry in wheels)
            {
                Canvas container = entry.Container;
                Shaft.ComponentKey key = entry.Key;
                if (!TryGetCurrentShaftGraphicByKey(key, out object? graphic)
                    || graphic is not DrawCycloidWheel wheel
                    || !TryGetManualComponentLocal(container, point, out Point local))
                {
                    continue;
                }
                if (ManualPointInCycloidWheel(wheel, local))
                {
                    hitKey = key;
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetManualAxisKey(object? tag, out Shaft.ComponentKey key)
        {
            if (tag is AxisTagWithParam axisTag)
            {
                key = axisTag.Key;
                return key.Type == PolygonType.Axis;
            }
            if (tag is Shaft.ComponentKey componentKey && componentKey.Type == PolygonType.Axis)
            {
                key = componentKey;
                return true;
            }
            key = default;
            return false;
        }

        private static bool TryGetManualAxisGeometryIndex(object? tag, out int geometryIndex)
        {
            if (tag is AxisTagWithParam axisTag && axisTag.GeometryIndex >= 0)
            {
                geometryIndex = axisTag.GeometryIndex;
                return true;
            }
            geometryIndex = -1;
            return false;
        }

        private static bool ManualAxisTagsMatch(object? left, object? right)
        {
            if (ReferenceEquals(left, right))
                return true;
            if (!TryGetManualAxisKey(left, out Shaft.ComponentKey leftKey)
                || !TryGetManualAxisKey(right, out Shaft.ComponentKey rightKey))
            {
                return false;
            }
            if (leftKey.Type != rightKey.Type || leftKey.Index != rightKey.Index)
                return false;
            if (TryGetManualAxisGeometryIndex(left, out int leftGeometryIndex)
                && TryGetManualAxisGeometryIndex(right, out int rightGeometryIndex))
            {
                return leftGeometryIndex == rightGeometryIndex;
            }
            return true;
        }

        private static bool IsManualDashedPolygon(Polygon polygon)
        {
            return polygon != null
                && polygon.StrokeDashArray != null
                && polygon.StrokeDashArray.Count > 0;
        }

        private static bool TryGetManualComponentLocal(
            Canvas container,
            Point canvasPoint,
            out Point local)
        {
            local = canvasPoint;
            if (container == null)
                return false;

            double left = Canvas.GetLeft(container);
            double top = Canvas.GetTop(container);
            if (IsManualHitFinite(left) && IsManualHitFinite(top))
            {
                local = new Point(canvasPoint.X - left, canvasPoint.Y - top);
                return true;
            }
            return false;
        }

        private static bool ManualPointInBearing(DrawBearing bearing, Point local)
        {
            if (bearing == null)
                return false;

            double halfWidth = bearing.BaseWidth / 2.0;
            double outerRadius = bearing.BaseOuterDiameter / 2.0;
            if (!IsManualHitPositive(halfWidth) || !IsManualHitPositive(outerRadius))
                return false;
            if (Math.Abs(local.X) > halfWidth + ManualHitEpsilon)
                return false;

            double absY = Math.Abs(local.Y);
            if (absY > outerRadius + ManualHitEpsilon)
                return false;

            double innerRadius = bearing.BaseInnerDiameter / 2.0;
            if (IsManualHitPositive(innerRadius)
                && innerRadius < outerRadius - ManualHitEpsilon
                && absY < innerRadius - ManualHitEpsilon)
            {
                return false;
            }
            return true;
        }

        private static bool ManualPointInGear(DrawGear gear, Point local)
        {
            if (gear == null)
                return false;

            double halfWidth = gear.BaseWidth / 2.0;
            double halfHeight = gear.BaseOuterDiameter / 2.0;
            if (!IsManualHitPositive(halfWidth) || !IsManualHitPositive(halfHeight))
                return false;

            return Math.Abs(local.X) <= halfWidth + ManualHitEpsilon
                && Math.Abs(local.Y) <= halfHeight + ManualHitEpsilon;
        }

        private static bool ManualPointInCycloidWheel(DrawCycloidWheel wheel, Point local)
        {
            if (wheel == null)
                return false;

            double halfWidth = wheel.BaseWidth / 2.0;
            double halfHeight = IsManualHitPositive(wheel.TipRadius)
                ? wheel.TipRadius
                : wheel.BaseOuterDiameter / 2.0;
            if (!IsManualHitPositive(halfWidth) || !IsManualHitPositive(halfHeight))
                return false;
            if (Math.Abs(local.X) > halfWidth + ManualHitEpsilon
                || Math.Abs(local.Y) > halfHeight + ManualHitEpsilon)
            {
                return false;
            }

            double boreRadius = wheel.BaseInnerDiameter / 2.0;
            if (IsManualHitPositive(boreRadius)
                && boreRadius < halfHeight - ManualHitEpsilon
                && Math.Abs(local.Y) < boreRadius - ManualHitEpsilon)
            {
                return false;
            }
            return true;
        }

        private static bool ManualPointInPolygon(PointCollection? points, Point point)
        {
            if (points == null || points.Count < 3)
                return false;

            bool inside = false;
            for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
            {
                Point a = points[j];
                Point b = points[i];
                if (ManualPointOnSegment(a, b, point))
                    return true;
                if ((b.Y > point.Y) != (a.Y > point.Y)
                    && point.X < (a.X - b.X) * (point.Y - b.Y) / (a.Y - b.Y) + b.X)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static bool ManualPointOnSegment(Point a, Point b, Point point)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double lengthSquared = dx * dx + dy * dy;
            if (lengthSquared < 1e-18)
            {
                return Math.Abs(point.X - a.X) <= ManualHitEpsilon
                    && Math.Abs(point.Y - a.Y) <= ManualHitEpsilon;
            }

            double cross = (point.X - a.X) * dy - (point.Y - a.Y) * dx;
            if (Math.Abs(cross) > ManualHitEpsilon * Math.Sqrt(lengthSquared))
                return false;
            double dot = (point.X - a.X) * dx + (point.Y - a.Y) * dy;
            return dot >= -ManualHitEpsilon && dot <= lengthSquared + ManualHitEpsilon;
        }

        private static bool ManualPolygonHasArea(PointCollection? points)
        {
            if (points == null || points.Count < 3)
                return false;

            double twiceArea = 0;
            for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
            {
                twiceArea += points[j].X * points[i].Y - points[i].X * points[j].Y;
            }
            return Math.Abs(twiceArea) > 1e-9;
        }

        private static bool IsManualHitFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsManualHitPositive(double value)
        {
            return IsManualHitFinite(value) && value > 0;
        }
    }
}
