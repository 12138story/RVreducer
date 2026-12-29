using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 自定义轴承数据库字段定义（逻辑字段名、目标参数字典键、旧/新列名别名）。
    /// </summary>
    public sealed class CustomBearingFieldDefinition
    {
        public string LogicalName { get; }
        public string DictKey { get; }
        public bool RequiredOld { get; }
        public string[] ColumnAliases { get; }

        public CustomBearingFieldDefinition(string logicalName, string dictKey, bool requiredOld, params string[] columnAliases)
        {
            LogicalName = logicalName;
            DictKey = dictKey;
            RequiredOld = requiredOld;
            ColumnAliases = columnAliases ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// 自定义轴承（CUSTOMBEARING）数据库行到参数字典的共享映射、校验与原子回填合同。
    /// 数据库 Cr/C0r 沿用原表/旧 UI 的 kN；字典内部统一为 N，仅在边界乘以/除以 1000。
    /// 自定义轴承在业务上仍只走单轴承寿命计算（1005），不扩展整机支持。
    /// </summary>
    public static class CustomBearingDataContract
    {
        public const string TypeKey = "轴承类型";
        public const string InnerTypeKey = "轴承";
        public const string CrKey = "基本额定动载荷Cr";
        public const string C0rKey = "基本额定静载荷C0r";

        public const string TypeColumn = "类型";
        public const string RowsColumn = "列数";
        public const string BoreColumn = "内径";
        public const string OuterColumn = "外径";
        public const string WidthColumn = "宽度";
        public const string CrColumn = "Cr";
        public const string C0rColumn = "C0r";
        public const string ContactAngleColumn = "接触角";
        public const string BmColumn = "bm系数";

        public const string RollerCountDictKey = "滚子数Z";
        public const string PitchDiameterDictKey = "节圆直径Dpw";
        public const string BallDiameterDictKey = "滚动体直径Dw";
        public const string RollerLengthDictKey = "滚子总长度L";
        public const string RollerChamferDictKey = "滚子倒角r";

        public const string SubTypeColumn = "滚子子类型";

        /// <summary>真实旧表 14 列及其新列名别名（旧列名在前，新列名在后）。</summary>
        public static readonly CustomBearingFieldDefinition[] CoreFields =
        {
            new CustomBearingFieldDefinition("类型", "类型", true, "类型"),
            new CustomBearingFieldDefinition("列数", "列数", true, "列数"),
            new CustomBearingFieldDefinition("内径", "内径", true, "内径"),
            new CustomBearingFieldDefinition("外径", "外径", true, "外径"),
            new CustomBearingFieldDefinition("宽度", "宽度", true, "宽度"),
            new CustomBearingFieldDefinition("Cr", "Cr", true, "Cr"),
            new CustomBearingFieldDefinition("C0r", "C0r", true, "C0r"),
            new CustomBearingFieldDefinition("接触角", "接触角", true, "接触角"),
            new CustomBearingFieldDefinition("bm系数", "bm系数", true, "bm系数"),
            new CustomBearingFieldDefinition(RollerCountDictKey, RollerCountDictKey, true, "滚子数", "滚子数Z"),
            new CustomBearingFieldDefinition(PitchDiameterDictKey, PitchDiameterDictKey, true, "滚子节圆直径", "节圆直径Dpw"),
            new CustomBearingFieldDefinition(BallDiameterDictKey, BallDiameterDictKey, true, "滚子直径", "滚动体直径Dw"),
            new CustomBearingFieldDefinition(RollerLengthDictKey, RollerLengthDictKey, true, "滚子总长度", "滚子总长度L"),
            new CustomBearingFieldDefinition(RollerChamferDictKey, RollerChamferDictKey, true, "滚子倒角半径", "滚子倒角r"),
        };

        /// <summary>旧表不存在、新表可能存在的新增/修正字段；缺失时保留目标既有值并明确提示。</summary>
        public static readonly CustomBearingFieldDefinition[] OptionalFields =
        {
            new CustomBearingFieldDefinition(SubTypeColumn, SubTypeColumn, false, SubTypeColumn),
            new CustomBearingFieldDefinition("外圈类型", "外圈类型", false, "外圈类型"),
            new CustomBearingFieldDefinition("内圈类型", "内圈类型", false, "内圈类型"),
            new CustomBearingFieldDefinition("估算内部细节", "估算内部细节", false, "估算内部细节"),
            new CustomBearingFieldDefinition("计算系数e", "计算系数e", false, "计算系数e"),
            new CustomBearingFieldDefinition("计算系数Y", "计算系数Y", false, "计算系数Y"),
            new CustomBearingFieldDefinition("计算系数Y0", "计算系数Y0", false, "计算系数Y0"),
            new CustomBearingFieldDefinition("轴承代号", "轴承代号", false, "轴承代号"),
            new CustomBearingFieldDefinition("滚子锥度角", "滚子锥度角", false, "滚子锥度角"),
            new CustomBearingFieldDefinition("大端倒角rl", "大端倒角rl", false, "大端倒角rl", "大端倒角"),
            new CustomBearingFieldDefinition("小端倒角rs", "小端倒角rs", false, "小端倒角rs", "小端倒角"),
            new CustomBearingFieldDefinition("布置方式", "布置方式", false, "布置方式"),
            new CustomBearingFieldDefinition("装配数量", "装配数量", false, "装配数量"),
            new CustomBearingFieldDefinition("疲劳载荷极限Cu", "疲劳载荷极限Cu", false, "疲劳载荷极限Cu", "Cu"),
            new CustomBearingFieldDefinition("润滑油粘度v", "润滑油粘度v", false, "润滑油粘度v"),
            new CustomBearingFieldDefinition("污染等级", "污染等级", false, "污染等级"),
            new CustomBearingFieldDefinition("膜厚比lambda", "膜厚比lambda", false, "膜厚比lambda"),
            new CustomBearingFieldDefinition("极压添加剂", "极压添加剂", false, "极压添加剂"),
            new CustomBearingFieldDefinition("可靠度", "可靠度", false, "可靠度"),
            new CustomBearingFieldDefinition("转速", "转速", false, "转速"),
            new CustomBearingFieldDefinition("径向力", "径向力", false, "径向力"),
            new CustomBearingFieldDefinition("轴向力", "轴向力", false, "轴向力"),
        };

        private static readonly HashSet<string> TypeKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            InnerTypeKey,
            TypeKey,
            "类型"
        };

        public static bool TryMapTypeName(string typeName, out int typeId)
        {
            typeId = 0;
            if (typeName == null)
            {
                return false;
            }
            switch (typeName)
            {
                case "深沟球轴承":
                    typeId = CTANBearing.DeepGrooveBallBearing;
                    return true;
                case "滚针轴承":
                    typeId = CTANBearing.NeedleBearing;
                    return true;
                case "圆锥滚子轴承":
                    typeId = CTANBearing.TaperedRollerBearing;
                    return true;
                case "角接触球轴承":
                    typeId = CTANBearing.AngularContactBallBearing;
                    return true;
                default:
                    return false;
            }
        }

        public static bool TryMapTypeId(int typeId, out string typeName)
        {
            switch (typeId)
            {
                case 1001:
                    typeName = "深沟球轴承";
                    return true;
                case 1002:
                    typeName = "滚针轴承";
                    return true;
                case 1003:
                    typeName = "圆锥滚子轴承";
                    return true;
                case 1004:
                    typeName = "角接触球轴承";
                    return true;
                default:
                    typeName = string.Empty;
                    return false;
            }
        }

        /// <summary>
        /// 在真实列名集合中解析一个逻辑字段对应的列名。
        /// 返回 true 且 column 为 null 表示该列不存在；同义多个列同时存在时返回 false 并明确拒绝。
        /// </summary>
        public static bool TryResolveAlias(
            IEnumerable<string> actualColumns,
            string logicalField,
            string[] aliases,
            out string column,
            out string error)
        {
            column = null;
            error = string.Empty;
            if (actualColumns == null || aliases == null || aliases.Length == 0)
            {
                error = $"字段“{logicalField}”缺少可解析的数据库列名定义。";
                return false;
            }

            var set = new HashSet<string>(
                actualColumns.Where(c => !string.IsNullOrEmpty(c)),
                StringComparer.Ordinal);
            var found = new List<string>();
            foreach (string alias in aliases)
            {
                if (!string.IsNullOrEmpty(alias) && set.Contains(alias) && !found.Contains(alias))
                {
                    found.Add(alias);
                }
            }

            if (found.Count > 1)
            {
                error = $"数据库表存在同义多列冲突：字段“{logicalField}”同时包含列“{string.Join("”和“", found)}”，无法确定取值，已拒绝。";
                return false;
            }
            if (found.Count == 1)
            {
                column = found[0];
            }
            return true;
        }

        /// <summary>按已知逻辑字段名解析真实列名。</summary>
        public static bool TryResolveFieldColumn(
            IEnumerable<string> actualColumns,
            string logicalField,
            out string column,
            out string error)
        {
            column = null;
            error = string.Empty;
            CustomBearingFieldDefinition definition = CoreFields.FirstOrDefault(
                    d => string.Equals(d.LogicalName, logicalField, StringComparison.Ordinal))
                ?? OptionalFields.FirstOrDefault(
                    d => string.Equals(d.LogicalName, logicalField, StringComparison.Ordinal));
            if (definition == null)
            {
                error = $"未知的自定义轴承逻辑字段“{logicalField}”。";
                return false;
            }
            return TryResolveAlias(actualColumns, definition.LogicalName, definition.ColumnAliases, out column, out error);
        }

        /// <summary>
        /// 旧列/新列到参数字典的完整解析与校验（不修改任何目标状态）。
        /// assignments 只包含已校验的键值；unavailableOptionalFields 列出该表未提供的新增/修正字段。
        /// </summary>
        public static bool TryBuildCustomAssignments(
            DataRow row,
            out Dictionary<string, double> assignments,
            out IReadOnlyList<string> unavailableOptionalFields,
            out string error)
        {
            assignments = null;
            var unavailable = new List<string>();
            unavailableOptionalFields = unavailable;
            error = string.Empty;

            if (row == null)
            {
                error = "数据库记录为空，无法回填。";
                return false;
            }
            if (row.Table == null)
            {
                error = "数据库记录缺少表结构信息，无法回填。";
                return false;
            }

            try
            {
                List<string> columns = row.Table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();
                var resolvedColumns = new Dictionary<string, string>(StringComparer.Ordinal);

                foreach (CustomBearingFieldDefinition definition in CoreFields)
                {
                    if (!TryResolveAlias(columns, definition.LogicalName, definition.ColumnAliases, out string column, out error))
                    {
                        return false;
                    }
                    if (string.IsNullOrEmpty(column))
                    {
                        error = $"数据库记录缺少必需旧列“{string.Join("/", definition.ColumnAliases)}”（字段“{definition.LogicalName}”），未执行回填。";
                        return false;
                    }
                    resolvedColumns[definition.LogicalName] = column;
                }

                string rawType = ReadRawString(row, resolvedColumns["类型"]);
                if (string.IsNullOrEmpty(rawType))
                {
                    error = "数据库列“类型”为空或未提供有效类型，仅支持深沟球轴承/滚针轴承/圆锥滚子轴承/角接触球轴承，未执行回填。";
                    return false;
                }
                if (!TryMapTypeName(rawType, out int typeId))
                {
                    error = $"数据库列“类型”的取值“{rawType}”无法识别：仅支持深沟球轴承、滚针轴承、圆锥滚子轴承、角接触球轴承（1001~1004），未执行回填。";
                    return false;
                }

                if (!TryReadRequiredNumber(row, resolvedColumns["列数"], out double rows, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns["内径"], out double inner, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns["外径"], out double outer, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns["宽度"], out double width, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns[CrColumn], out double crKn, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns[C0rColumn], out double c0rKn, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns["接触角"], out double contactAngle, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns["bm系数"], out double bm, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns[RollerCountDictKey], out double rollerCount, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns[PitchDiameterDictKey], out double dpw, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns[BallDiameterDictKey], out double dw, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns[RollerLengthDictKey], out double lTotal, out error)
                    || !TryReadRequiredNumber(row, resolvedColumns[RollerChamferDictKey], out double chamfer, out error))
                {
                    return false;
                }

                if (!IsFinite(crKn) || crKn <= 0 || !IsFinite(c0rKn) || c0rKn <= 0)
                {
                    error = "数据库记录无效：Cr、C0r 必须为有限正数（kN），未执行回填。";
                    return false;
                }
                double crNewton = crKn * 1000.0;
                double c0rNewton = c0rKn * 1000.0;
                if (!IsFinitePositive(crNewton) || !IsFinitePositive(c0rNewton))
                {
                    error = "数据库记录无效：Cr、C0r 换算为 N 后必须为有限正数，未执行回填。";
                    return false;
                }

                if (!TryValidateCoreValues(
                        typeId,
                        inner,
                        outer,
                        width,
                        rows,
                        rollerCount,
                        contactAngle,
                        dpw,
                        dw,
                        bm,
                        lTotal,
                        chamfer,
                        crNewton,
                        c0rNewton,
                        out error))
                {
                    return false;
                }

                var result = new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    [InnerTypeKey] = typeId,
                    [TypeKey] = CTANBearing.CustomBearing,
                    ["类型"] = typeId,
                    [CrKey] = crNewton,
                    [C0rKey] = c0rNewton,
                    ["列数"] = rows,
                    ["接触角"] = contactAngle,
                    ["bm系数"] = bm,
                    [RollerCountDictKey] = rollerCount,
                    [PitchDiameterDictKey] = dpw,
                    [BallDiameterDictKey] = dw,
                    [RollerLengthDictKey] = lTotal,
                    [RollerChamferDictKey] = chamfer,
                };

                switch (typeId)
                {
                    case 1001:
                    case 1004:
                        result["轴承内径d"] = inner;
                        result["轴承外径D"] = outer;
                        result["轴承宽度B"] = width;
                        break;
                    case 1002:
                        result["轴承内径Fw"] = inner;
                        result["轴承外径Ew"] = outer;
                        result["轴承宽度Bc"] = width;
                        break;
                    case 1003:
                        result["轴承内径d"] = inner;
                        result["轴承外径D"] = outer;
                        result["轴承宽度T"] = width;
                        break;
                }

                if (typeId == CTANBearing.TaperedRollerBearing)
                {
                    // 真实旧表只有单一“宽度”列，只能对应该类型 T；B/C/a 无对应列，
                    // 保留目标既有值并在 unavailable 字段明确列出，不伪造/不猜测。
                    unavailable.Add("轴承宽度B");
                    unavailable.Add("轴承宽度C");
                    unavailable.Add("作用点距离左端面距离a");
                }

                foreach (CustomBearingFieldDefinition definition in OptionalFields)
                {
                    if (!TryResolveAlias(columns, definition.LogicalName, definition.ColumnAliases, out string column, out error))
                    {
                        return false;
                    }
                    if (string.IsNullOrEmpty(column))
                    {
                        unavailable.Add(definition.DictKey);
                        continue;
                    }
                    if (!TryReadOptionalNumber(row, column, out bool hasValue, out double value, out error))
                    {
                        return false;
                    }
                    if (!hasValue)
                    {
                        unavailable.Add(definition.DictKey + "（列为空）");
                        continue;
                    }
                    if (!TryValidateOptionalValue(definition.DictKey, value, out error))
                    {
                        return false;
                    }
                    result[definition.DictKey] = value;
                }

                assignments = result;
                unavailableOptionalFields = unavailable;
                return true;
            }
            catch (Exception ex)
            {
                assignments = null;
                error = "解析自定义轴承数据库行失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>校验并原子回填自定义轴承数据库行；任何失败都不修改目标字典。</summary>
        public static bool TryApplyCustomRow(DataRow row, CTANDict target, out string error)
        {
            return TryApplyCustomRowDetailed(row, target, out error, out _);
        }

        /// <summary>校验并原子回填，同时返回该表未提供的新增/修正字段列表。</summary>
        public static bool TryApplyCustomRowDetailed(
            DataRow row,
            CTANDict target,
            out string error,
            out IReadOnlyList<string> unavailableOptionalFields)
        {
            error = string.Empty;
            unavailableOptionalFields = Array.Empty<string>();
            if (target == null)
            {
                error = "目标轴承参数未绑定，无法回填。";
                return false;
            }
            if (!TryBuildCustomAssignments(row, out Dictionary<string, double> assignments, out IReadOnlyList<string> unavailable, out error))
            {
                return false;
            }
            if (!TryApplyCustomAssignments(target, assignments, out error))
            {
                return false;
            }
            unavailableOptionalFields = unavailable;
            return true;
        }

        private static bool TryApplyCustomAssignments(
            CTANDict target,
            IReadOnlyDictionary<string, double> assignments,
            out string error)
        {
            error = string.Empty;
            if (target == null)
            {
                error = "目标轴承参数未绑定，无法回填。";
                return false;
            }
            if (assignments == null || assignments.Count == 0)
            {
                error = "没有可回填的自定义轴承参数。";
                return false;
            }

            int typeId = CTANBearing.DeepGrooveBallBearing;
            if (assignments.TryGetValue(InnerTypeKey, out double assignedType))
            {
                if (!IsFinite(assignedType) || assignedType != Math.Floor(assignedType))
                {
                    error = "回填参数中的轴承类型无效，未执行回填。";
                    return false;
                }
                typeId = (int)assignedType;
            }
            if (!TryMapTypeId(typeId, out _))
            {
                error = $"不支持的自定义轴承类型（TypeCode={typeId}），仅支持 1001~1004，未执行回填。";
                return false;
            }

            var requiredKeys = new HashSet<string>(StringComparer.Ordinal)
            {
                InnerTypeKey,
                TypeKey,
                "类型",
                CrKey,
                C0rKey,
                "列数",
                "接触角",
                "bm系数",
                RollerCountDictKey,
                PitchDiameterDictKey,
                BallDiameterDictKey,
                RollerLengthDictKey,
                RollerChamferDictKey,
            };
            if (typeId == CTANBearing.NeedleBearing)
            {
                requiredKeys.Add("轴承内径Fw");
                requiredKeys.Add("轴承外径Ew");
                requiredKeys.Add("轴承宽度Bc");
            }
            else if (typeId == CTANBearing.TaperedRollerBearing)
            {
                requiredKeys.Add("轴承内径d");
                requiredKeys.Add("轴承外径D");
                requiredKeys.Add("轴承宽度T");
            }
            else
            {
                requiredKeys.Add("轴承内径d");
                requiredKeys.Add("轴承外径D");
                requiredKeys.Add("轴承宽度B");
            }

            var operations = new List<KeyValuePair<CTANDouble, double>>();
            var snapshot = new List<KeyValuePair<CTANDouble, double>>();
            var typeOperations = new List<KeyValuePair<CTANDouble, double>>();

            foreach (KeyValuePair<string, double> assignment in assignments)
            {
                if (string.IsNullOrEmpty(assignment.Key))
                {
                    error = "轴承参数字段名为空，未执行回填。";
                    return false;
                }
                if (!IsFinite(assignment.Value))
                {
                    error = $"字段“{assignment.Key}”包含非有限数值，未执行回填。";
                    return false;
                }
                bool required = requiredKeys.Contains(assignment.Key);
                if (!target.TryGetValue(assignment.Key, out CTANDouble cell) || cell == null)
                {
                    if (required)
                    {
                        error = $"目标轴承参数字典缺少字段“{assignment.Key}”，未执行回填。";
                        return false;
                    }
                    // 通用尺寸同步/可选修正字段：目标未使用该键时跳过，不伪造。
                    continue;
                }
                if (TypeKeys.Contains(assignment.Key))
                {
                    typeOperations.Add(new KeyValuePair<CTANDouble, double>(cell, assignment.Value));
                }
                else
                {
                    operations.Add(new KeyValuePair<CTANDouble, double>(cell, assignment.Value));
                }
                snapshot.Add(new KeyValuePair<CTANDouble, double>(cell, cell.Value));
            }

            try
            {
                foreach (KeyValuePair<CTANDouble, double> operation in operations)
                {
                    operation.Key.Value = operation.Value;
                }
                // 类型键最后写入，避免失败时出现无类型/错类型中间态。
                foreach (KeyValuePair<CTANDouble, double> operation in typeOperations)
                {
                    operation.Key.Value = operation.Value;
                }
                return true;
            }
            catch (Exception ex)
            {
                foreach (KeyValuePair<CTANDouble, double> item in snapshot)
                {
                    try
                    {
                        item.Key.Value = item.Value;
                    }
                    catch
                    {
                    }
                }
                error = "回填自定义轴承参数失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 共享核心校验：类型 1001~1004、内外宽有限正且 D&gt;d、列数/滚子数正整数、
        /// 内部参数按原支持条件校验（接触角 0..45、Dpw/Dw 正、bm 非负、滚子长度/倒角）。
        /// </summary>
        public static bool TryValidateCoreValues(
            int typeId,
            double innerDiameter,
            double outerDiameter,
            double width,
            double rows,
            double rollerCount,
            double contactAngle,
            double dpw,
            double dw,
            double bm,
            double rollerTotalLength,
            double rollerChamfer,
            double crNewton,
            double c0rNewton,
            out string error)
        {
            error = string.Empty;
            if (!TryMapTypeId(typeId, out _))
            {
                error = $"不支持的轴承类型（TypeCode={typeId}），仅支持 1001~1004。";
                return false;
            }
            if (!IsPositiveInteger(rows))
            {
                error = "列数必须为正整数。";
                return false;
            }
            if (!IsPositiveInteger(rollerCount))
            {
                error = "滚子数Z必须为正整数。";
                return false;
            }
            if (!IsFinitePositive(innerDiameter))
            {
                error = "内径必须为有限正数。";
                return false;
            }
            if (!IsFinitePositive(outerDiameter))
            {
                error = "外径必须为有限正数。";
                return false;
            }
            if (!(outerDiameter > innerDiameter))
            {
                error = "外径必须大于内径。";
                return false;
            }
            if (!IsFinitePositive(width))
            {
                error = "宽度必须为有限正数。";
                return false;
            }
            if (!IsFinitePositive(crNewton) || !IsFinitePositive(c0rNewton))
            {
                error = "基本额定动载荷Cr和基本额定静载荷C0r必须为有限正数（单位 N）。";
                return false;
            }
            if (!IsFinite(contactAngle) || contactAngle < 0.0 || contactAngle > 45.0)
            {
                error = "接触角必须为有限数值且在 0°~45° 范围内。";
                return false;
            }
            if (!IsFinitePositive(dpw))
            {
                error = "节圆直径Dpw必须为有限正数。";
                return false;
            }
            if (!IsFinitePositive(dw))
            {
                error = "滚动体直径Dw必须为有限正数。";
                return false;
            }
            if (!IsFinite(bm) || bm < 0.0)
            {
                error = "bm系数必须为有限非负数。";
                return false;
            }
            if (!IsFinite(rollerTotalLength) || rollerTotalLength < 0.0)
            {
                error = "滚子总长度L必须为有限非负数。";
                return false;
            }
            if ((typeId == CTANBearing.NeedleBearing || typeId == CTANBearing.TaperedRollerBearing)
                && !IsFinitePositive(rollerTotalLength))
            {
                error = "滚子轴承的滚子总长度L必须为有限正数。";
                return false;
            }
            if (!IsFinite(rollerChamfer) || rollerChamfer < 0.0)
            {
                error = "滚子倒角r必须为有限非负数。";
                return false;
            }
            return true;
        }

        /// <summary>可选新增/修正字段的数值类型与枚举范围校验。</summary>
        public static bool TryValidateOptionalValue(string fieldKey, double value, out string error)
        {
            error = string.Empty;
            if (!IsFinite(value))
            {
                error = $"字段“{fieldKey}”必须为有限数值。";
                return false;
            }
            switch (fieldKey)
            {
                case SubTypeColumn:
                    return ValidateIntegerRange(fieldKey, value, 0, 3, out error);
                case "外圈类型":
                case "内圈类型":
                case "极压添加剂":
                    return ValidateIntegerRange(fieldKey, value, 0, 1, out error);
                case "布置方式":
                    return ValidateIntegerRange(fieldKey, value, 0, 2, out error);
                case "污染等级":
                    return ValidateIntegerRange(fieldKey, value, 0, 4, out error);
                case "装配数量":
                    return ValidateIntegerRange(fieldKey, value, 0, int.MaxValue, out error);
                case "可靠度":
                    if (value < 0.0 || value > 100.0)
                    {
                        error = "字段“可靠度”必须在 0~100 范围内。";
                        return false;
                    }
                    return true;
                default:
                    if (value < 0.0)
                    {
                        error = $"字段“{fieldKey}”必须为有限非负数。";
                        return false;
                    }
                    return true;
            }
        }

        private static bool ValidateIntegerRange(string fieldKey, double value, int min, int max, out string error)
        {
            error = string.Empty;
            if (!IsFinite(value) || value != Math.Floor(value) || value < min || value > max)
            {
                error = $"字段“{fieldKey}”必须为 {min}~{max} 范围内的整数。";
                return false;
            }
            return true;
        }

        private static string ReadRawString(DataRow row, string column)
        {
            object raw = row[column];
            if (raw == null || raw == DBNull.Value)
            {
                return string.Empty;
            }
            return raw as string ?? raw.ToString();
        }

        private static bool TryReadRequiredNumber(DataRow row, string column, out double value, out string error)
        {
            value = 0.0;
            error = string.Empty;
            if (row.Table.Columns == null || !row.Table.Columns.Contains(column))
            {
                error = $"数据库记录缺少必需旧列“{column}”，未执行回填。";
                return false;
            }
            object raw = row[column];
            if (raw == null || raw == DBNull.Value)
            {
                error = $"数据库列“{column}”为空，未执行回填。";
                return false;
            }
            if (raw is string text && string.IsNullOrWhiteSpace(text))
            {
                error = $"数据库列“{column}”为空，未执行回填。";
                return false;
            }
            if (!TryConvertToFiniteDouble(raw, column, out value, out error))
            {
                return false;
            }
            return true;
        }

        private static bool TryReadOptionalNumber(
            DataRow row,
            string column,
            out bool hasValue,
            out double value,
            out string error)
        {
            hasValue = false;
            value = 0.0;
            error = string.Empty;
            object raw = row[column];
            if (raw == null || raw == DBNull.Value)
            {
                return true;
            }
            if (raw is string optionalText)
            {
                if (string.IsNullOrWhiteSpace(optionalText))
                {
                    return true;
                }
            }
            if (!TryConvertToFiniteDouble(raw, column, out value, out error))
            {
                return false;
            }
            hasValue = true;
            return true;
        }

        private static bool TryConvertToFiniteDouble(object raw, string column, out double value, out string error)
        {
            value = 0.0;
            error = string.Empty;
            if (raw is double d)
            {
                value = d;
            }
            else if (raw is float f)
            {
                value = f;
            }
            else if (raw is decimal m)
            {
                value = (double)m;
            }
            else if (raw is int i)
            {
                value = i;
            }
            else if (raw is long l)
            {
                value = l;
            }
            else if (raw is short s)
            {
                value = s;
            }
            else if (raw is byte b)
            {
                value = b;
            }
            else if (raw is string text)
            {
                if (!double.TryParse(
                        text.Trim(),
                        NumberStyles.Float | NumberStyles.AllowThousands,
                        CultureInfo.InvariantCulture,
                        out value))
                {
                    error = $"数据库列“{column}”不是有效数值（“{text}”），未执行回填。";
                    return false;
                }
            }
            else
            {
                try
                {
                    value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                }
                catch
                {
                    error = $"数据库列“{column}”不是有效数值，未执行回填。";
                    return false;
                }
            }

            if (!IsFinite(value))
            {
                error = $"数据库列“{column}”不是有限数值，未执行回填。";
                return false;
            }
            return true;
        }

        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0.0;
        }

        private static bool IsPositiveInteger(double value)
        {
            return IsFinite(value)
                && value > 0.0
                && value == Math.Floor(value)
                && value <= int.MaxValue;
        }
    }
}
