using System;
using System.Globalization;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 轴段 15 个输入字段的已校验结果，可直接转换为 DrawAxisDimension。
    /// 仅复用解析与校验，不改变原有几何字段语义、单位（mm / 度）或计算公式。
    /// </summary>
    public sealed class AxisSectionInputValues
    {
        public double Length { get; set; }
        public double InnerDiameter { get; set; }
        public double OuterDiameter { get; set; }
        public bool IsInnerTapered { get; set; }
        public bool IsOuterTapered { get; set; }
        public double SmallEndInnerDiameter { get; set; }
        public double SmallEndOuterDiameter { get; set; }
        public bool IsDirectionInnerLChecked { get; set; }
        public bool IsDirectionInnerRChecked { get; set; }
        public bool IsDirectionOuterLChecked { get; set; }
        public bool IsDirectionOuterRChecked { get; set; }
        public bool IsPeccentricshaft { get; set; }
        public double EccentricDiameter { get; set; }
        public double Phase { get; set; }
        public int SectionType { get; set; }

        public DrawAxisDimension ToDrawAxisDimension(int originalIndex)
        {
            return new DrawAxisDimension
            {
                BaseWidth = Length,
                BaseInnerDiameter = InnerDiameter,
                BaseOuterDiameter = OuterDiameter,
                IsInnerTapered = IsInnerTapered,
                IsOuterTapered = IsOuterTapered,
                SmallEndInnerDiameter = SmallEndInnerDiameter,
                SmallEndOuterDiameter = SmallEndOuterDiameter,
                IsDirectionInnerLChecked = IsDirectionInnerLChecked,
                IsDirectionInnerRChecked = IsDirectionInnerRChecked,
                IsDirectionOuterLChecked = IsDirectionOuterLChecked,
                IsDirectionOuterRChecked = IsDirectionOuterRChecked,
                IsPeccentricshaft = IsPeccentricshaft,
                EccentricDiameter = EccentricDiameter,
                Phase = Phase,
                SectionType = SectionType,
                BaseIndex = originalIndex,
                OriginalIndex = originalIndex
            };
        }
    }

    /// <summary>
    /// CTANGirderPage 插入轴段与 EditWindow 修改轴段共用的输入解析和校验助手。
    /// 所有非法输入均返回 false 与可内联显示的中文提示，不抛解析异常、不修改模型。
    /// </summary>
    public static class AxisSectionInput
    {
        public const double DefaultNonEccentricPhase = 90.0;

        public static string FormatNumber(double value)
        {
            // 使用可往返格式，避免编辑回填时截断 double；NaN/Infinity 原样显示供用户纠正。
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        public static bool TryCreate(
            string? lengthText,
            string? innerDiameterText,
            string? outerDiameterText,
            bool isInnerTapered,
            string? smallEndInnerText,
            bool innerDirectionL,
            bool innerDirectionR,
            bool isOuterTapered,
            string? smallEndOuterText,
            bool outerDirectionL,
            bool outerDirectionR,
            bool isEccentric,
            string? eccentricText,
            string? phaseText,
            double nonEccentricDefaultPhase,
            out AxisSectionInputValues values,
            out string error)
        {
            values = new AxisSectionInputValues();
            error = string.Empty;

            // 长度：必填、有限、大于 0
            if (!TryParseFinite(lengthText, out double length))
            {
                error = "请输入有效的长度（mm）。";
                return false;
            }
            if (length <= 0)
            {
                error = "长度必须大于 0 mm。";
                return false;
            }

            // 孔径：允许留空表示 0，填写时必须有限且非负
            double innerDiameter = 0;
            if (!string.IsNullOrWhiteSpace(innerDiameterText))
            {
                if (!TryParseFinite(innerDiameterText, out innerDiameter))
                {
                    error = "请输入有效的孔径（mm）。";
                    return false;
                }
            }
            if (innerDiameter < 0)
            {
                error = "孔径不能小于 0 mm。";
                return false;
            }

            // 外径：必填、有限且必须大于孔径
            if (!TryParseFinite(outerDiameterText, out double outerDiameter))
            {
                error = "请输入有效的外径（mm）。";
                return false;
            }
            if (outerDiameter <= innerDiameter)
            {
                error = "外径必须大于孔径。";
                return false;
            }

            // 锥形孔径：勾选时方向必须有且仅有一个，小端直径必须有限且小于大端孔径
            bool innerDirL = false;
            bool innerDirR = false;
            double smallEndInnerDiameter = innerDiameter;
            if (isInnerTapered)
            {
                innerDirL = innerDirectionL;
                innerDirR = innerDirectionR;
                if (innerDirL == innerDirR)
                {
                    error = innerDirL && innerDirR
                        ? "锥形孔径方向只能选择左端或右端之一。"
                        : "勾选锥形孔径后必须选择方向。";
                    return false;
                }
                if (!TryParseFinite(smallEndInnerText, out smallEndInnerDiameter))
                {
                    error = "请输入有效的锥形孔径小端直径（mm）。";
                    return false;
                }
                if (smallEndInnerDiameter < 0)
                {
                    error = "锥形孔径小端直径不能小于 0 mm。";
                    return false;
                }
                if (smallEndInnerDiameter >= innerDiameter)
                {
                    error = "锥形孔径小端直径必须小于大端孔径。";
                    return false;
                }
            }

            // 锥形外径：勾选时方向必须有且仅有一个，小端直径必须有限且小于大端外径
            bool outerDirL = false;
            bool outerDirR = false;
            double smallEndOuterDiameter = outerDiameter;
            if (isOuterTapered)
            {
                outerDirL = outerDirectionL;
                outerDirR = outerDirectionR;
                if (outerDirL == outerDirR)
                {
                    error = outerDirL && outerDirR
                        ? "锥形外径方向只能选择左端或右端之一。"
                        : "勾选锥形外径后必须选择方向。";
                    return false;
                }
                if (!TryParseFinite(smallEndOuterText, out smallEndOuterDiameter))
                {
                    error = "请输入有效的锥形外径小端直径（mm）。";
                    return false;
                }
                if (smallEndOuterDiameter <= 0)
                {
                    error = "锥形外径小端直径必须大于 0 mm。";
                    return false;
                }
                if (smallEndOuterDiameter >= outerDiameter)
                {
                    error = "锥形外径小端直径必须小于大端外径。";
                    return false;
                }
            }

            // 两端任一截面都必须满足外径 > 内径：L 表示左端为大端，R 表示右端为大端
            double leftInnerDiameter = (isInnerTapered && innerDirR) ? smallEndInnerDiameter : innerDiameter;
            double rightInnerDiameter = (isInnerTapered && innerDirL) ? smallEndInnerDiameter : innerDiameter;
            double leftOuterDiameter = (isOuterTapered && outerDirR) ? smallEndOuterDiameter : outerDiameter;
            double rightOuterDiameter = (isOuterTapered && outerDirL) ? smallEndOuterDiameter : outerDiameter;
            if (leftOuterDiameter <= leftInnerDiameter || rightOuterDiameter <= rightInnerDiameter)
            {
                error = "锥形两端的外径必须大于对应端的内径。";
                return false;
            }

            // 偏心轴：偏心距非负；勾选偏心时相位必须明确填写且为有限数
            double eccentricDiameter = 0;
            double phase = nonEccentricDefaultPhase;
            if (double.IsNaN(phase) || double.IsInfinity(phase))
                phase = DefaultNonEccentricPhase;
            int sectionType = 1;
            if (isEccentric)
            {
                if (!TryParseFinite(eccentricText, out eccentricDiameter))
                {
                    error = "请输入有效的偏心距（mm）。";
                    return false;
                }
                if (eccentricDiameter < 0)
                {
                    error = "偏心距不能小于 0 mm。";
                    return false;
                }
                if (!TryParseFinite(phaseText, out phase))
                {
                    error = "勾选偏心轴时必须填写有效的相位角（度）。";
                    return false;
                }
                sectionType = 2;
            }

            values = new AxisSectionInputValues
            {
                Length = length,
                InnerDiameter = innerDiameter,
                OuterDiameter = outerDiameter,
                IsInnerTapered = isInnerTapered,
                IsOuterTapered = isOuterTapered,
                SmallEndInnerDiameter = isInnerTapered ? smallEndInnerDiameter : innerDiameter,
                SmallEndOuterDiameter = isOuterTapered ? smallEndOuterDiameter : outerDiameter,
                IsDirectionInnerLChecked = isInnerTapered && innerDirL,
                IsDirectionInnerRChecked = isInnerTapered && innerDirR,
                IsDirectionOuterLChecked = isOuterTapered && outerDirL,
                IsDirectionOuterRChecked = isOuterTapered && outerDirR,
                IsPeccentricshaft = isEccentric,
                EccentricDiameter = eccentricDiameter,
                Phase = phase,
                SectionType = sectionType
            };
            return true;
        }

        /// <summary>
        /// 编辑已有轴段时的校验与提交值计算：未编辑的字段逐 double 保留原值（含未启用特征的
        /// 潜在字段、方向与 SectionType）；只有明确切换启用状态或确实修改相关输入时，才按原有
        /// 新增语义更新对应项。不修改传入的原始对象。
        /// </summary>
        public static bool TryUpdate(
            DrawAxisDimension original,
            string? lengthText,
            string? innerDiameterText,
            string? outerDiameterText,
            bool isInnerTapered,
            string? smallEndInnerText,
            bool innerDirectionL,
            bool innerDirectionR,
            bool isOuterTapered,
            string? smallEndOuterText,
            bool outerDirectionL,
            bool outerDirectionR,
            bool isEccentric,
            string? eccentricText,
            string? phaseText,
            double nonEccentricDefaultPhase,
            out AxisSectionInputValues values,
            out string error)
        {
            values = new AxisSectionInputValues();
            error = string.Empty;
            if (original == null)
            {
                error = "缺少原始轴段数据。";
                return false;
            }

            // 长度：必填、有限、大于 0；未改动时保留原始 double
            bool lengthUnchanged = IsSameInput(lengthText, original.BaseWidth);
            if (!TryParseFinite(lengthText, out double parsedLength))
            {
                error = "请输入有效的长度（mm）。";
                return false;
            }
            if (parsedLength <= 0)
            {
                error = "长度必须大于 0 mm。";
                return false;
            }
            double length = lengthUnchanged ? original.BaseWidth : parsedLength;

            // 孔径：允许留空表示 0，填写时必须有限且非负
            bool innerUnchanged = IsSameInput(innerDiameterText, original.BaseInnerDiameter);
            double parsedInnerDiameter = 0;
            if (!string.IsNullOrWhiteSpace(innerDiameterText))
            {
                if (!TryParseFinite(innerDiameterText, out parsedInnerDiameter))
                {
                    error = "请输入有效的孔径（mm）。";
                    return false;
                }
            }
            if (parsedInnerDiameter < 0)
            {
                error = "孔径不能小于 0 mm。";
                return false;
            }
            double innerDiameter = innerUnchanged ? original.BaseInnerDiameter : parsedInnerDiameter;

            // 外径：必填、有限且必须大于孔径
            bool outerUnchanged = IsSameInput(outerDiameterText, original.BaseOuterDiameter);
            if (!TryParseFinite(outerDiameterText, out double parsedOuterDiameter))
            {
                error = "请输入有效的外径（mm）。";
                return false;
            }
            if (parsedOuterDiameter <= innerDiameter)
            {
                error = "外径必须大于孔径。";
                return false;
            }
            double outerDiameter = outerUnchanged ? original.BaseOuterDiameter : parsedOuterDiameter;

            // 锥形孔径：启用时校验方向和有效小端直径；未改动且未启用时保留潜在字段/方向原值
            bool innerToggled = isInnerTapered != original.IsInnerTapered;
            bool innerDirLChanged = innerDirectionL != original.IsDirectionInnerLChecked;
            bool innerDirRChanged = innerDirectionR != original.IsDirectionInnerRChecked;
            bool smallInnerUnchanged = IsSameInput(smallEndInnerText, original.SmallEndInnerDiameter);
            bool innerRelatedEdited = innerDirLChanged || innerDirRChanged || !smallInnerUnchanged;
            bool innerDirL;
            bool innerDirR;
            double smallEndInnerDiameter;
            if (isInnerTapered)
            {
                if (innerDirectionL == innerDirectionR)
                {
                    error = innerDirectionL && innerDirectionR
                        ? "锥形孔径方向只能选择左端或右端之一。"
                        : "勾选锥形孔径后必须选择方向。";
                    return false;
                }
                if (!TryParseFinite(smallEndInnerText, out double parsedSmallEndInner))
                {
                    error = "请输入有效的锥形孔径小端直径（mm）。";
                    return false;
                }
                if (parsedSmallEndInner < 0)
                {
                    error = "锥形孔径小端直径不能小于 0 mm。";
                    return false;
                }
                if (parsedSmallEndInner >= innerDiameter)
                {
                    error = "锥形孔径小端直径必须小于大端孔径。";
                    return false;
                }
                bool preserveInner = !innerToggled && !innerRelatedEdited;
                innerDirL = preserveInner ? original.IsDirectionInnerLChecked : innerDirectionL;
                innerDirR = preserveInner ? original.IsDirectionInnerRChecked : innerDirectionR;
                smallEndInnerDiameter = preserveInner && smallInnerUnchanged
                    ? original.SmallEndInnerDiameter
                    : parsedSmallEndInner;
            }
            else if (innerToggled || innerRelatedEdited)
            {
                innerDirL = false;
                innerDirR = false;
                smallEndInnerDiameter = innerDiameter;
            }
            else
            {
                innerDirL = original.IsDirectionInnerLChecked;
                innerDirR = original.IsDirectionInnerRChecked;
                smallEndInnerDiameter = original.SmallEndInnerDiameter;
            }

            // 锥形外径：启用时校验方向和有效小端直径；未改动且未启用时保留潜在字段/方向原值
            bool outerToggled = isOuterTapered != original.IsOuterTapered;
            bool outerDirLChanged = outerDirectionL != original.IsDirectionOuterLChecked;
            bool outerDirRChanged = outerDirectionR != original.IsDirectionOuterRChecked;
            bool smallOuterUnchanged = IsSameInput(smallEndOuterText, original.SmallEndOuterDiameter);
            bool outerRelatedEdited = outerDirLChanged || outerDirRChanged || !smallOuterUnchanged;
            bool outerDirL;
            bool outerDirR;
            double smallEndOuterDiameter;
            if (isOuterTapered)
            {
                if (outerDirectionL == outerDirectionR)
                {
                    error = outerDirectionL && outerDirectionR
                        ? "锥形外径方向只能选择左端或右端之一。"
                        : "勾选锥形外径后必须选择方向。";
                    return false;
                }
                if (!TryParseFinite(smallEndOuterText, out double parsedSmallEndOuter))
                {
                    error = "请输入有效的锥形外径小端直径（mm）。";
                    return false;
                }
                if (parsedSmallEndOuter <= 0)
                {
                    error = "锥形外径小端直径必须大于 0 mm。";
                    return false;
                }
                if (parsedSmallEndOuter >= outerDiameter)
                {
                    error = "锥形外径小端直径必须小于大端外径。";
                    return false;
                }
                bool preserveOuter = !outerToggled && !outerRelatedEdited;
                outerDirL = preserveOuter ? original.IsDirectionOuterLChecked : outerDirectionL;
                outerDirR = preserveOuter ? original.IsDirectionOuterRChecked : outerDirectionR;
                smallEndOuterDiameter = preserveOuter && smallOuterUnchanged
                    ? original.SmallEndOuterDiameter
                    : parsedSmallEndOuter;
            }
            else if (outerToggled || outerRelatedEdited)
            {
                outerDirL = false;
                outerDirR = false;
                smallEndOuterDiameter = outerDiameter;
            }
            else
            {
                outerDirL = original.IsDirectionOuterLChecked;
                outerDirR = original.IsDirectionOuterRChecked;
                smallEndOuterDiameter = original.SmallEndOuterDiameter;
            }

            // 两端任一截面都必须满足外径 > 内径：L 表示左端为大端，R 表示右端为大端
            double leftInnerDiameter = (isInnerTapered && innerDirR) ? smallEndInnerDiameter : innerDiameter;
            double rightInnerDiameter = (isInnerTapered && innerDirL) ? smallEndInnerDiameter : innerDiameter;
            double leftOuterDiameter = (isOuterTapered && outerDirR) ? smallEndOuterDiameter : outerDiameter;
            double rightOuterDiameter = (isOuterTapered && outerDirL) ? smallEndOuterDiameter : outerDiameter;
            if (leftOuterDiameter <= leftInnerDiameter || rightOuterDiameter <= rightInnerDiameter)
            {
                error = "锥形两端的外径必须大于对应端的内径。";
                return false;
            }

            // 偏心轴：启用时校验偏心距与相位；未改动且未启用时保留原偏心距/相位/SectionType
            bool eccentricToggled = isEccentric != original.IsPeccentricshaft;
            bool eccentricUnchanged = IsSameInput(eccentricText, original.EccentricDiameter);
            bool phaseUnchanged = IsSameInput(phaseText, original.Phase);
            bool eccentricRelatedEdited = eccentricToggled || !eccentricUnchanged || !phaseUnchanged;
            double eccentricDiameter;
            double phase;
            int sectionType;
            if (isEccentric)
            {
                if (!TryParseFinite(eccentricText, out double parsedEccentric))
                {
                    error = "请输入有效的偏心距（mm）。";
                    return false;
                }
                if (parsedEccentric < 0)
                {
                    error = "偏心距不能小于 0 mm。";
                    return false;
                }
                if (!TryParseFinite(phaseText, out double parsedPhase))
                {
                    error = "勾选偏心轴时必须填写有效的相位角（度）。";
                    return false;
                }
                if (!eccentricRelatedEdited)
                {
                    eccentricDiameter = original.EccentricDiameter;
                    phase = original.Phase;
                    sectionType = original.SectionType;
                }
                else
                {
                    eccentricDiameter = eccentricToggled || !eccentricUnchanged
                        ? parsedEccentric
                        : original.EccentricDiameter;
                    phase = eccentricToggled || !phaseUnchanged
                        ? parsedPhase
                        : original.Phase;
                    sectionType = 2;
                }
            }
            else if (eccentricRelatedEdited)
            {
                eccentricDiameter = 0;
                phase = (double.IsNaN(nonEccentricDefaultPhase) || double.IsInfinity(nonEccentricDefaultPhase))
                    ? DefaultNonEccentricPhase
                    : nonEccentricDefaultPhase;
                sectionType = 1;
            }
            else
            {
                eccentricDiameter = original.EccentricDiameter;
                phase = original.Phase;
                sectionType = original.SectionType;
            }

            values = new AxisSectionInputValues
            {
                Length = length,
                InnerDiameter = innerDiameter,
                OuterDiameter = outerDiameter,
                IsInnerTapered = isInnerTapered,
                IsOuterTapered = isOuterTapered,
                SmallEndInnerDiameter = smallEndInnerDiameter,
                SmallEndOuterDiameter = smallEndOuterDiameter,
                IsDirectionInnerLChecked = innerDirL,
                IsDirectionInnerRChecked = innerDirR,
                IsDirectionOuterLChecked = outerDirL,
                IsDirectionOuterRChecked = outerDirR,
                IsPeccentricshaft = isEccentric,
                EccentricDiameter = eccentricDiameter,
                Phase = phase,
                SectionType = sectionType
            };
            return true;
        }

        private static bool IsSameInput(string? text, double originalValue)
        {
            return string.Equals(text ?? string.Empty, FormatNumber(originalValue), StringComparison.Ordinal);
        }

        private static bool TryParseFinite(string? text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            string trimmed = text!.Trim();
            if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
            {
                return false;
            }
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                value = 0;
                return false;
            }
            return true;
        }
    }
}
