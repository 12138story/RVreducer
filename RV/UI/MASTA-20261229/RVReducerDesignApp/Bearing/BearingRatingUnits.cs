using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 单件轴承寿命计算前的 Cr/C0r 单位核对（H07）。
    /// 软件统一按 N 计算；旧标准例中的圆锥滚子轴承及配套滚针可能仍保存数据库 kN 原值。
    /// 仅通过真实数据库只读精确匹配几何与额定值来识别旧 kN，不按数值大小阈值猜测、不自动修改；
    /// 未匹配或来源不确定时不阻断正常参数；查询不可用时由用户确认后按 N 继续。
    /// </summary>
    internal static class BearingRatingUnits
    {
        private const string TypeKey = "轴承类型";
        private const string CrKey = "基本额定动载荷Cr";
        private const string C0rKey = "基本额定静载荷C0r";

        private const string InnerDKey = "轴承内径d";
        private const string OuterDKey = "轴承外径D";
        private const string WidthTKey = "轴承宽度T";
        private const string WidthBKey = "轴承宽度B";
        private const string WidthCKey = "轴承宽度C";
        private const string PointAKey = "作用点距离左端面距离a";
        private const string CoeffEKey = "计算系数e";
        private const string CoeffYKey = "计算系数Y";
        private const string CoeffY0Key = "计算系数Y0";

        private const string InnerFwKey = "轴承内径Fw";
        private const string OuterEwKey = "轴承外径Ew";
        private const string WidthBcKey = "轴承宽度Bc";

        private const double RelativeTolerance = 1e-6;

        /// <summary>
        /// 寿命计算前核对并确认 Cr/C0r 单位。
        /// 返回 false 表示用户取消换算、写回失败或旧数据来源不确定（需人工核对），调用方不应继续用未确认的参数计算；
        /// 返回 true 表示无需换算、已是 N 或已按用户确认仅换算 Cr/C0r 两项。
        /// </summary>
        internal static bool TryConfirmForUse(CTANBearing bearing, out string error)
        {
            error = string.Empty;
            if (bearing == null)
            {
                error = "轴承对象为空，无法核对额定载荷单位。";
                return false;
            }

            CTANDict? dict = bearing.mDataStorageDict;
            if (dict == null)
            {
                error = "轴承参数字典未初始化，无法核对额定载荷单位。";
                return false;
            }

            // 仅处理标准圆锥滚子轴承与滚针轴承；自定义及其他正常轴承不拦、不查询、不修改。
            if (!TryGetFinite(dict, TypeKey, out double rawType) || !IsFinite(rawType))
            {
                return true;
            }
            int typeCode;
            if (rawType == CTANBearing.TaperedRollerBearing)
            {
                typeCode = CTANBearing.TaperedRollerBearing;
            }
            else if (rawType == CTANBearing.NeedleBearing)
            {
                typeCode = CTANBearing.NeedleBearing;
            }
            else
            {
                return true;
            }

            // 额定值缺失/非正等由既有寿命计算校验给出明确错误，此处不抢先改变提示。
            if (!TryGetFinitePositive(dict, CrKey, out double cr)
                || !TryGetFinitePositive(dict, C0rKey, out double c0r))
            {
                return true;
            }

            Dictionary<string, double> geometry = new Dictionary<string, double>(StringComparer.Ordinal);
            bool geometryValid = typeCode == CTANBearing.TaperedRollerBearing
                ? TryReadTaperedGeometry(dict, geometry)
                : TryReadNeedleGeometry(dict, geometry);
            if (!geometryValid)
            {
                // 几何不完整/无效时无法精确匹配数据库；不阻断既有计算流程。
                return true;
            }

            // 只读参数化查询；查询不可用时提醒用户当前只能按 N 使用，由用户确认后继续，默认取消。
            if (!BearingSelectionContract.TryFindStandardRowsByGeometry(typeCode, geometry, out List<DataRow> rows, out _))
            {
                string offlineMessage = BuildUnavailableMessage(typeCode, cr, c0r);
                if (!ShowWpfConfirm(
                        "无法核对轴承额定载荷单位",
                        "无法核对旧工程中的 Cr/C0r 单位",
                        offlineMessage,
                        "按 N 继续"))
                {
                    error = "已取消：轴承数据库无法核对 Cr/C0r 单位，当前数值未修改，未执行寿命计算。";
                    return false;
                }
                return true;
            }
            if (rows == null || rows.Count == 0)
            {
                return true;
            }

            var oldKnMatches = new List<RatingPair>();
            var nMatches = new List<RatingPair>();
            bool uncertain = false;
            bool exactGeometryMatched = false;

            foreach (DataRow row in rows)
            {
                if (!BearingSelectionContract.TryBuildStandardAssignments(
                        row,
                        typeCode,
                        out Dictionary<string, double> assignments,
                        out _))
                {
                    uncertain = true;
                    continue;
                }
                if (!GeometryMatches(assignments, geometry))
                {
                    continue;
                }

                exactGeometryMatched = true;
                if (!assignments.TryGetValue(CrKey, out double dbCrN)
                    || !assignments.TryGetValue(C0rKey, out double dbC0rN)
                    || !IsFinitePositive(dbCrN)
                    || !IsFinitePositive(dbC0rN))
                {
                    uncertain = true;
                    continue;
                }

                double dbCrKn = dbCrN / 1000.0;
                double dbC0rKn = dbC0rN / 1000.0;
                bool crKn = Matches(cr, dbCrKn);
                bool c0rKn = Matches(c0r, dbC0rKn);
                bool crN = Matches(cr, dbCrN);
                bool c0rN = Matches(c0r, dbC0rN);
                bool cleanOldKn = crKn && c0rKn;
                bool cleanN = crN && c0rN;

                if (cleanOldKn)
                {
                    oldKnMatches.Add(new RatingPair(dbCrN, dbC0rN));
                }
                if (cleanN)
                {
                    nMatches.Add(new RatingPair(dbCrN, dbC0rN));
                }
                if (!cleanOldKn && !cleanN && (crKn || c0rKn || crN || c0rN))
                {
                    // 只有一项符合某种单位或多项交叉，属于旧数据来源混杂，不能自动判断。
                    uncertain = true;
                }
            }

            if (!exactGeometryMatched)
            {
                return true;
            }

            if (nMatches.Count > 0)
            {
                if (oldKnMatches.Count == 0 && !uncertain)
                {
                    // 已是数据库换算后的 N，直接使用，防止重复乘以 1000。
                    return true;
                }
                error = BuildUncertainMessage(typeCode);
                return false;
            }

            if (oldKnMatches.Count > 0)
            {
                if (oldKnMatches.Count != 1 || uncertain)
                {
                    error = BuildUncertainMessage(typeCode);
                    return false;
                }

                RatingPair match = oldKnMatches[0];
                string message = BuildConfirmMessage(typeCode, cr, c0r, match.CrN, match.C0rN);
                if (!ShowWpfConfirm(
                    "确认轴承额定载荷单位换算",
                    "请确认是否将 Cr/C0r 换算为 N",
                    message,
                    "换算为 N"))
                {
                    error = "已取消轴承额定载荷单位换算，Cr/C0r 保持原值，未执行寿命计算。";
                    return false;
                }
                return TryApplyConversion(dict, cr, c0r, match.CrN, match.C0rN, out error);
            }

            if (uncertain)
            {
                error = BuildUncertainMessage(typeCode);
                return false;
            }

            // 几何虽与数据库某行匹配，但额定值与数据库原值及换算值均无对应：视为正常手工参数，不干预。
            return true;
        }

        private static bool TryReadTaperedGeometry(CTANDict dict, Dictionary<string, double> geometry)
        {
            if (!TryGetFinitePositive(dict, InnerDKey, out double d)
                || !TryGetFinitePositive(dict, OuterDKey, out double D)
                || !TryGetFinitePositive(dict, WidthTKey, out double T)
                || !TryGetFinitePositive(dict, WidthBKey, out double B)
                || !TryGetFinitePositive(dict, WidthCKey, out double C)
                || !TryGetFinite(dict, PointAKey, out double a)
                || !TryGetFinitePositive(dict, CoeffEKey, out double e)
                || !TryGetFinitePositive(dict, CoeffYKey, out double y)
                || !TryGetFinitePositive(dict, CoeffY0Key, out double y0))
            {
                return false;
            }
            if (!(D > d) || a < 0)
            {
                return false;
            }

            geometry[InnerDKey] = d;
            geometry[OuterDKey] = D;
            geometry[WidthTKey] = T;
            geometry[WidthBKey] = B;
            geometry[WidthCKey] = C;
            geometry[PointAKey] = a;
            geometry[CoeffEKey] = e;
            geometry[CoeffYKey] = y;
            geometry[CoeffY0Key] = y0;
            return true;
        }

        private static bool TryReadNeedleGeometry(CTANDict dict, Dictionary<string, double> geometry)
        {
            if (!TryGetFinitePositive(dict, InnerFwKey, out double fw)
                || !TryGetFinitePositive(dict, OuterEwKey, out double ew)
                || !TryGetFinitePositive(dict, WidthBcKey, out double bc))
            {
                return false;
            }
            if (!(ew > fw))
            {
                return false;
            }

            geometry[InnerFwKey] = fw;
            geometry[OuterEwKey] = ew;
            geometry[WidthBcKey] = bc;
            return true;
        }

        private static bool GeometryMatches(
            Dictionary<string, double> assignments,
            Dictionary<string, double> geometry)
        {
            foreach (KeyValuePair<string, double> pair in geometry)
            {
                if (!assignments.TryGetValue(pair.Key, out double dbValue) || !Matches(dbValue, pair.Value))
                {
                    return false;
                }
            }
            return true;
        }

        private static string BuildConfirmMessage(
            int typeCode,
            double cr,
            double c0r,
            double targetCrN,
            double targetC0rN)
        {
            string typeName = typeCode == CTANBearing.TaperedRollerBearing ? "圆锥滚子轴承" : "滚针轴承";
            return
                $"检测到该{typeName}的尺寸与系数和轴承目录记录一致，当前 Cr/C0r 与目录中的旧版 kN 数值相同，而本软件按 N 计算。\n\n"
                + $"Cr 原值：{Format(cr)} kN → 目标值：{Format(targetCrN)} N\n"
                + $"C0r 原值：{Format(c0r)} kN → 目标值：{Format(targetC0rN)} N\n\n"
                + "确认后仅将 Cr、C0r 两项改为 N；取消不修改任何参数，并停止本次计算（默认取消）。";
        }

        private static string BuildUnavailableMessage(int typeCode, double cr, double c0r)
        {
            string typeName = typeCode == CTANBearing.TaperedRollerBearing ? "圆锥滚子轴承" : "滚针轴承";
            return
                $"暂时无法查询轴承目录，无法核对该{typeName}在旧工程中保存的 Cr/C0r 是否仍为旧版 kN 数值。\n\n"
                + $"当前 Cr：{Format(cr)}，C0r：{Format(c0r)}\n\n"
                + "现在只能把当前 Cr/C0r 按 N 使用。\n"
                + "确认：按当前 N 值继续计算（不修改参数）；取消：不修改数据并停止本次计算（默认取消）。";
        }

        private static string BuildUncertainMessage(int typeCode)
        {
            string typeName = typeCode == CTANBearing.TaperedRollerBearing ? "圆锥滚子轴承" : "滚针轴承";
            return
                $"该{typeName}的尺寸与系数和轴承目录记录一致，但当前 Cr/C0r 与目录中的 kN 原值或换算后的 N 值无法唯一对应（可能混用了不同单位或对应多条记录），不能安全判断是否需要换算；未修改任何参数，未执行寿命计算。\n"
                + "请人工核对 Cr/C0r：本软件按 N 计算；若确认旧值来自轴承目录的 kN 数值，请乘以 1000 后改为 N 再重新计算。";
        }

        private static bool ShowWpfConfirm(
            string windowTitle,
            string headingText,
            string bodyText,
            string confirmButtonText)
        {
            var dialog = new RatingUnitConfirmDialog(windowTitle, headingText, bodyText, confirmButtonText);
            Window? owner = Application.Current?.MainWindow;
            if (owner != null && !ReferenceEquals(owner, dialog) && (owner.IsLoaded || owner.IsVisible))
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
            return dialog.ShowDialog() == true;
        }

        private static bool TryApplyConversion(
            CTANDict dict,
            double expectedCr,
            double expectedC0r,
            double targetCrN,
            double targetC0rN,
            out string error)
        {
            error = string.Empty;
            if (!IsFinitePositive(targetCrN) || !IsFinitePositive(targetC0rN))
            {
                error = "数据库换算后的 Cr/C0r 目标值无效，未执行单位换算。";
                return false;
            }
            if (!dict.TryGetValue(CrKey, out CTANDouble? crCell) || crCell == null
                || !dict.TryGetValue(C0rKey, out CTANDouble? c0rCell) || c0rCell == null)
            {
                error = "当前轴承参数字典缺少 Cr/C0r 字段，未执行单位换算。";
                return false;
            }
            if (!Matches(crCell.Value, expectedCr) || !Matches(c0rCell.Value, expectedC0r))
            {
                error = "轴承 Cr/C0r 在确认期间已发生变化，未执行单位换算。";
                return false;
            }

            double oldCr = crCell.Value;
            double oldC0r = c0rCell.Value;
            try
            {
                // 只修改 Cr、C0r 两项；其他参数与类型保持不变。
                crCell.Value = targetCrN;
                c0rCell.Value = targetC0rN;
                return true;
            }
            catch (Exception ex)
            {
                try
                {
                    crCell.Value = oldCr;
                }
                catch
                {
                }
                try
                {
                    c0rCell.Value = oldC0r;
                }
                catch
                {
                }
                error = "写入换算后的 Cr/C0r 失败，已恢复原值：" + ex.Message;
                return false;
            }
        }

        private static bool TryGetFinite(CTANDict dict, string key, out double value)
        {
            value = 0;
            if (dict.TryGetValue(key, out CTANDouble? entry) && entry != null && IsFinite(entry.Value))
            {
                value = entry.Value;
                return true;
            }
            return false;
        }

        private static bool TryGetFinitePositive(CTANDict dict, string key, out double value)
        {
            value = 0;
            if (dict.TryGetValue(key, out CTANDouble? entry) && entry != null && IsFinitePositive(entry.Value))
            {
                value = entry.Value;
                return true;
            }
            return false;
        }

        private static bool Matches(double left, double right)
        {
            if (!IsFinite(left) || !IsFinite(right))
            {
                return false;
            }
            double scale = Math.Max(1.0, Math.Max(Math.Abs(left), Math.Abs(right)));
            return Math.Abs(left - right) <= scale * RelativeTolerance;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0;
        }

        private static string Format(double value)
        {
            return value.ToString("0.###############", CultureInfo.InvariantCulture);
        }

        private readonly struct RatingPair
        {
            internal RatingPair(double crN, double c0rN)
            {
                CrN = crN;
                C0rN = c0rN;
            }

            internal double CrN { get; }
            internal double C0rN { get; }
        }

        /// <summary>
        /// 额定载荷单位确认窗口：默认按钮与焦点均为“取消”，Esc/关闭窗口均不修改数据。
        /// </summary>
        private sealed class RatingUnitConfirmDialog : Window
        {
            public RatingUnitConfirmDialog(
                string windowTitle,
                string headingText,
                string bodyText,
                string confirmButtonText)
            {
                Title = windowTitle;
                Width = 460;
                MinWidth = 360;
                SizeToContent = SizeToContent.Height;
                ResizeMode = ResizeMode.NoResize;
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
                ShowInTaskbar = false;
                UseLayoutRounding = true;
                SnapsToDevicePixels = true;

                SetResourceReference(BackgroundProperty, "ShellSurfaceBrush");
                SetResourceReference(ForegroundProperty, "ShellInkBrush");
                SetResourceReference(FontFamilyProperty, "ShellFontFamily");
                SetResourceReference(FontSizeProperty, "ShellBaseFontSize");

                var root = new Grid
                {
                    Margin = new Thickness(20, 18, 20, 16)
                };
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var messageStack = new StackPanel();
                var heading = new TextBlock
                {
                    Text = headingText,
                    TextWrapping = TextWrapping.Wrap,
                    FontWeight = FontWeights.SemiBold
                };
                heading.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
                messageStack.Children.Add(heading);

                var body = new TextBlock
                {
                    Text = bodyText,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 8, 0, 0)
                };
                body.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                messageStack.Children.Add(body);
                Grid.SetRow(messageStack, 0);
                root.Children.Add(messageStack);

                var actions = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 16, 0, 0)
                };

                var cancelButton = new Button
                {
                    Content = "取消",
                    MinWidth = 84,
                    IsCancel = true,
                    IsDefault = true,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                cancelButton.SetResourceReference(FrameworkElement.StyleProperty, "ShellToolButtonStyle");
                cancelButton.Click += (_, _) => CloseWithResult(false);
                actions.Children.Add(cancelButton);

                var confirmButton = new Button
                {
                    Content = confirmButtonText,
                    MinWidth = 84,
                    IsCancel = false,
                    IsDefault = false
                };
                confirmButton.SetResourceReference(FrameworkElement.StyleProperty, "ShellExitButtonStyle");
                confirmButton.Click += (_, _) => CloseWithResult(true);
                actions.Children.Add(confirmButton);

                Grid.SetRow(actions, 1);
                root.Children.Add(actions);
                Content = root;

                Loaded += (_, _) => FocusCancel(cancelButton);
                PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Escape)
                    {
                        e.Handled = true;
                        CloseWithResult(false);
                    }
                };
            }

            private void FocusCancel(Button cancelButton)
            {
                cancelButton.Focus();
                Dispatcher.BeginInvoke(new Action(() => cancelButton.Focus()), DispatcherPriority.Input);
            }

            private void CloseWithResult(bool result)
            {
                try
                {
                    DialogResult = result;
                }
                catch
                {
                    Close();
                }
            }
        }
    }
}
