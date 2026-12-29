using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using MySql.Data.MySqlClient;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 标准轴承（1001~1004）数据库行到参数字典的共享映射与原子回填合同。
    /// 内部字典 Cr/C0r 统一使用 N，数据库 kN 只在本边界乘以 1000。
    /// </summary>
    public static class BearingSelectionContract
    {
        public const string TypeKey = "轴承类型";
        public const string CrKey = "基本额定动载荷Cr";
        public const string C0rKey = "基本额定静载荷C0r";

        private const string InnerDKey = "轴承内径d";
        private const string OuterDKey = "轴承外径D";
        private const string WidthBKey = "轴承宽度B";
        private const string WidthTKey = "轴承宽度T";
        private const string WidthCKey = "轴承宽度C";
        private const string InnerFwKey = "轴承内径Fw";
        private const string OuterEwKey = "轴承外径Ew";
        private const string WidthBcKey = "轴承宽度Bc";
        private const string PointAKey = "作用点距离左端面距离a";
        private const string CoeffEKey = "计算系数e";
        private const string CoeffYKey = "计算系数Y";
        private const string CoeffY0Key = "计算系数Y0";

        /// <summary>标准轴承类型码对应的真实数据库表白名单。</summary>
        public static bool TryGetStandardTableName(int typeCode, out string tableName)
        {
            switch (typeCode)
            {
                case 1001:
                    tableName = "deepgrooveball";
                    return true;
                case 1002:
                    tableName = "needlebearing";
                    return true;
                case 1003:
                    tableName = "taperedrollerbearingsinsinglerows";
                    return true;
                case 1004:
                    tableName = "angularcontactballbearingsingle";
                    return true;
                default:
                    tableName = string.Empty;
                    return false;
            }
        }

        /// <summary>按真实表名（忽略大小写）解析标准轴承类型码。</summary>
        public static bool TryResolveStandardTypeCode(string tableName, out int typeCode)
        {
            typeCode = 0;
            if (string.IsNullOrWhiteSpace(tableName))
            {
                return false;
            }

            switch (tableName.Trim().ToLowerInvariant())
            {
                case "deepgrooveball":
                    typeCode = CTANBearing.DeepGrooveBallBearing;
                    return true;
                case "needlebearing":
                    typeCode = CTANBearing.NeedleBearing;
                    return true;
                case "taperedrollerbearingsinsinglerows":
                    typeCode = CTANBearing.TaperedRollerBearing;
                    return true;
                case "angularcontactballbearingsingle":
                    typeCode = CTANBearing.AngularContactBallBearing;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 将标准轴承数据库行映射为已校验的字典键值集合（不含写入）。
        /// 只映射本类型字段，不写“接触角”（DB 无此列）也不跨类型串写 Fw/T 等字段。
        /// </summary>
        public static bool TryBuildStandardAssignments(
            DataRow row,
            int typeCode,
            out Dictionary<string, double> assignments,
            out string error)
        {
            assignments = null;
            error = string.Empty;

            if (row == null)
            {
                error = "数据库记录为空，无法回填。";
                return false;
            }
            if (!TryGetStandardTableName(typeCode, out _))
            {
                error = $"不支持的轴承类型（TypeCode={typeCode}），仅支持标准轴承 1001~1004。";
                return false;
            }

            try
            {
                double crDb;
                double c0rDb;
                if (!TryReadDouble(row, "Cr", out crDb, out error)
                    || !TryReadDouble(row, "C0r", out c0rDb, out error))
                {
                    return false;
                }
                if (!IsFinitePositive(crDb) || !IsFinitePositive(c0rDb))
                {
                    error = "数据库记录无效：Cr、C0r 必须为有限正数。";
                    return false;
                }
                double crN = crDb * 1000.0;
                double c0rN = c0rDb * 1000.0;
                if (!IsFinitePositive(crN) || !IsFinitePositive(c0rN))
                {
                    error = "数据库记录无效：Cr、C0r 换算为 N 后必须为有限正数。";
                    return false;
                }

                var result = new Dictionary<string, double>(StringComparer.Ordinal)
                {
                    [CrKey] = crN,
                    [C0rKey] = c0rN,
                    [TypeKey] = typeCode
                };

                switch (typeCode)
                {
                    case 1001:
                    {
                        if (!TryReadDouble(row, "d", out double d, out error)
                            || !TryReadDouble(row, "_D", out double D, out error)
                            || !TryReadDouble(row, "B", out double B, out error))
                        {
                            return false;
                        }
                        if (!ValidatePositive(d, "轴承内径 d", ref error)
                            || !ValidatePositive(D, "轴承外径 D", ref error)
                            || !ValidatePositive(B, "轴承宽度 B", ref error))
                        {
                            return false;
                        }
                        if (!(D > d))
                        {
                            error = "数据库记录无效：轴承外径 D 必须大于内径 d。";
                            return false;
                        }
                        result[InnerDKey] = d;
                        result[OuterDKey] = D;
                        result[WidthBKey] = B;
                        break;
                    }
                    case 1002:
                    {
                        if (!TryReadDouble(row, "FW", out double fw, out error)
                            || !TryReadDouble(row, "EW", out double ew, out error)
                            || !TryReadDouble(row, "Bc", out double bc, out error))
                        {
                            return false;
                        }
                        if (!ValidatePositive(fw, "滚针轴承内径 FW", ref error)
                            || !ValidatePositive(ew, "滚针轴承外径 EW", ref error)
                            || !ValidatePositive(bc, "滚针轴承宽度 Bc", ref error))
                        {
                            return false;
                        }
                        if (!(ew > fw))
                        {
                            error = "数据库记录无效：滚针轴承外径 EW 必须大于内径 FW。";
                            return false;
                        }
                        result[InnerFwKey] = fw;
                        result[OuterEwKey] = ew;
                        result[WidthBcKey] = bc;
                        break;
                    }
                    case 1003:
                    {
                        if (!TryReadDouble(row, "d", out double d, out error)
                            || !TryReadDouble(row, "_D", out double D, out error)
                            || !TryReadDouble(row, "T", out double T, out error)
                            || !TryReadDouble(row, "B", out double B, out error)
                            || !TryReadDouble(row, "C", out double C, out error)
                            || !TryReadDouble(row, "a", out double a, out error)
                            || !TryReadDouble(row, "e", out double e, out error)
                            || !TryReadDouble(row, "Y", out double Y, out error)
                            || !TryReadDouble(row, "Y0", out double Y0, out error))
                        {
                            return false;
                        }
                        if (!ValidatePositive(d, "圆锥滚子轴承内径 d", ref error)
                            || !ValidatePositive(D, "圆锥滚子轴承外径 D", ref error)
                            || !ValidatePositive(T, "圆锥滚子轴承宽度 T", ref error)
                            || !ValidatePositive(B, "圆锥滚子轴承宽度 B", ref error)
                            || !ValidatePositive(C, "圆锥滚子轴承宽度 C", ref error)
                            || !ValidateNonNegative(a, "作用点距离左端面距离 a", ref error)
                            || !ValidatePositive(e, "计算系数 e", ref error)
                            || !ValidatePositive(Y, "计算系数 Y", ref error)
                            || !ValidatePositive(Y0, "计算系数 Y0", ref error))
                        {
                            return false;
                        }
                        if (!(D > d))
                        {
                            error = "数据库记录无效：圆锥滚子轴承外径 D 必须大于内径 d。";
                            return false;
                        }
                        result[InnerDKey] = d;
                        result[OuterDKey] = D;
                        result[WidthTKey] = T;
                        result[WidthBKey] = B;
                        result[WidthCKey] = C;
                        result[PointAKey] = a;
                        result[CoeffEKey] = e;
                        result[CoeffYKey] = Y;
                        result[CoeffY0Key] = Y0;
                        break;
                    }
                    case 1004:
                    {
                        if (!TryReadDouble(row, "d", out double d, out error)
                            || !TryReadDouble(row, "_D", out double D, out error)
                            || !TryReadDouble(row, "B", out double B, out error)
                            || !TryReadDouble(row, "a", out double a, out error))
                        {
                            return false;
                        }
                        if (!ValidatePositive(d, "角接触球轴承内径 d", ref error)
                            || !ValidatePositive(D, "角接触球轴承外径 D", ref error)
                            || !ValidatePositive(B, "角接触球轴承宽度 B", ref error)
                            || !ValidateNonNegative(a, "作用点距离左端面距离 a", ref error))
                        {
                            return false;
                        }
                        if (!(D > d))
                        {
                            error = "数据库记录无效：角接触球轴承外径 D 必须大于内径 d。";
                            return false;
                        }
                        result[InnerDKey] = d;
                        result[OuterDKey] = D;
                        result[WidthBKey] = B;
                        result[PointAKey] = a;
                        // 数据库无接触角字段：保留目标字典中既有接触角，不猜测、不写默认值。
                        break;
                    }
                }

                assignments = result;
                return true;
            }
            catch (Exception ex)
            {
                assignments = null;
                error = "读取数据库行失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>校验并原子回填标准轴承数据库行；任何失败都不修改目标字典。</summary>
        public static bool TryApplyStandardRow(DataRow row, int typeCode, CTANDict target, out string error)
        {
            error = string.Empty;
            if (target == null)
            {
                error = "目标轴承参数未绑定，无法回填。";
                return false;
            }
            if (!TryBuildStandardAssignments(row, typeCode, out Dictionary<string, double> assignments, out error))
            {
                return false;
            }
            return TryApplyAssignments(target, assignments, typeCode, out error);
        }

        /// <summary>
        /// 原子应用已校验键值：先校验全部源/目标字段，类型字段最后写入；写入异常时回滚。
        /// </summary>
        public static bool TryApplyAssignments(
            CTANDict target,
            IReadOnlyDictionary<string, double> assignments,
            int typeCode,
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
                error = "没有可回填的轴承参数。";
                return false;
            }
            if (!TryGetStandardTableName(typeCode, out _))
            {
                error = $"不支持的轴承类型（TypeCode={typeCode}），仅支持标准轴承 1001~1004。";
                return false;
            }

            bool hasType = false;
            var ordered = new List<KeyValuePair<string, CTANDouble>>();
            CTANDouble typeCell = null;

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
                if (!target.TryGetValue(assignment.Key, out CTANDouble cell) || cell == null)
                {
                    error = $"目标轴承参数字典缺少字段“{assignment.Key}”，未执行回填。";
                    return false;
                }

                if (assignment.Key == TypeKey)
                {
                    if (assignment.Value != typeCode)
                    {
                        error = $"轴承类型字段与请求类型不一致（TypeCode={typeCode}），未执行回填。";
                        return false;
                    }
                    hasType = true;
                    typeCell = cell;
                    continue;
                }

                if (assignment.Key == PointAKey)
                {
                    if (assignment.Value < 0)
                    {
                        error = "作用点距离左端面距离 a 必须为非负数，未执行回填。";
                        return false;
                    }
                }
                else if (assignment.Value <= 0)
                {
                    error = $"字段“{assignment.Key}”必须为有限正数，未执行回填。";
                    return false;
                }
                ordered.Add(new KeyValuePair<string, CTANDouble>(assignment.Key, cell));
            }

            if (!hasType || typeCell == null)
            {
                error = "回填参数缺少轴承类型字段，未执行回填。";
                return false;
            }

            // 保存旧值，保证写入阶段异常时可恢复。
            var snapshot = new List<KeyValuePair<CTANDouble, double>>(ordered.Count + 1);
            try
            {
                foreach (KeyValuePair<string, CTANDouble> item in ordered)
                {
                    CTANDouble cell = target[item.Key];
                    snapshot.Add(new KeyValuePair<CTANDouble, double>(cell, cell.Value));
                }
                snapshot.Add(new KeyValuePair<CTANDouble, double>(typeCell, typeCell.Value));

                foreach (KeyValuePair<string, CTANDouble> item in ordered)
                {
                    target[item.Key].Value = assignments[item.Key];
                }
                // 类型最后写入，确保无类型提前切换。
                typeCell.Value = typeCode;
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
                error = "回填轴承参数失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 按 TypeCode 对应白名单表，用型号精确参数化查询，只接受唯一记录。
        /// </summary>
        public static bool TryFindExactUniqueRow(int typeCode, string code, out DataRow row, out string error)
        {
            row = null;
            error = string.Empty;

            if (!TryGetStandardTableName(typeCode, out string tableName))
            {
                error = $"不支持的轴承类型（TypeCode={typeCode}），无法查询数据库。";
                return false;
            }
            if (string.IsNullOrEmpty(code))
            {
                error = "推荐轴承型号为空，无法在数据库中核对。";
                return false;
            }

            try
            {
                string connectionString = WPFBearings.BearingDataWindow.ConnectionString;
                using (var connection = new MySqlConnection(connectionString))
                {
                    connection.Open();
                    using (var command = new MySqlCommand($"SELECT * FROM `{tableName}` WHERE `型号` = @code", connection))
                    {
                        command.Parameters.AddWithValue("@code", code);
                        using (var adapter = new MySqlDataAdapter(command))
                        {
                            var table = new DataTable();
                            adapter.Fill(table);
                            if (table.Rows.Count == 0)
                            {
                                error = $"数据库表 {tableName} 中未找到型号“{code}”的记录，未执行回填。";
                                return false;
                            }
                            if (table.Rows.Count > 1)
                            {
                                error = $"数据库表 {tableName} 中型号“{code}”命中 {table.Rows.Count} 条记录（不唯一），未执行回填。";
                                return false;
                            }
                            row = table.Rows[0];
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                error = $"查询轴承数据库失败（表 {tableName}，型号“{code}”）：{ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// 按类型几何字段只读参数化查询候选行（不写库）。
        /// 仅供额定载荷单位核对使用：返回全部几何候选，由调用方再精确核对几何与额定值。
        /// </summary>
        internal static bool TryFindStandardRowsByGeometry(
            int typeCode,
            IReadOnlyDictionary<string, double> geometryValues,
            out List<DataRow> rows,
            out string error)
        {
            rows = new List<DataRow>();
            error = string.Empty;

            if (!TryGetStandardTableName(typeCode, out string tableName))
            {
                error = $"不支持的轴承类型（TypeCode={typeCode}），无法查询数据库。";
                return false;
            }
            if (geometryValues == null)
            {
                error = "几何参数为空，无法查询数据库。";
                return false;
            }

            var columns = new List<KeyValuePair<string, string>>();
            if (typeCode == CTANBearing.NeedleBearing)
            {
                columns.Add(new KeyValuePair<string, string>("FW", InnerFwKey));
                columns.Add(new KeyValuePair<string, string>("EW", OuterEwKey));
                columns.Add(new KeyValuePair<string, string>("Bc", WidthBcKey));
            }
            else if (typeCode == CTANBearing.TaperedRollerBearing)
            {
                columns.Add(new KeyValuePair<string, string>("d", InnerDKey));
                columns.Add(new KeyValuePair<string, string>("_D", OuterDKey));
                columns.Add(new KeyValuePair<string, string>("T", WidthTKey));
                columns.Add(new KeyValuePair<string, string>("B", WidthBKey));
                columns.Add(new KeyValuePair<string, string>("C", WidthCKey));
                columns.Add(new KeyValuePair<string, string>("a", PointAKey));
                columns.Add(new KeyValuePair<string, string>("e", CoeffEKey));
                columns.Add(new KeyValuePair<string, string>("Y", CoeffYKey));
                columns.Add(new KeyValuePair<string, string>("Y0", CoeffY0Key));
            }
            else
            {
                error = $"不支持的轴承类型（TypeCode={typeCode}），仅支持滚针与圆锥滚子轴承单位核对。";
                return false;
            }

            var values = new List<double>(columns.Count);
            foreach (KeyValuePair<string, string> column in columns)
            {
                if (!geometryValues.TryGetValue(column.Value, out double value) || !IsFinite(value))
                {
                    error = $"几何参数“{column.Value}”无效，无法查询数据库。";
                    return false;
                }
                values.Add(value);
            }

            try
            {
                var whereClauses = new List<string>(columns.Count);
                for (int i = 0; i < columns.Count; i++)
                {
                    // 参数化值比较；数据库容差仅用于容纳不同数值列类型的表示误差，
                    // 调用方仍会对返回行做严格几何与额定值核对。
                    whereClauses.Add($"ABS(`{columns[i].Key}` - @g{i}) <= @tol{i}");
                }
                string query = $"SELECT * FROM `{tableName}` WHERE " + string.Join(" AND ", whereClauses);
                string connectionString = WPFBearings.BearingDataWindow.ConnectionString;
                using (var connection = new MySqlConnection(connectionString))
                {
                    connection.Open();
                    using (var command = new MySqlCommand(query, connection))
                    {
                        for (int i = 0; i < values.Count; i++)
                        {
                            command.Parameters.AddWithValue($"@g{i}", values[i]);
                            command.Parameters.AddWithValue($"@tol{i}", Math.Max(1e-4, Math.Abs(values[i]) * 1e-6));
                        }
                        using (var adapter = new MySqlDataAdapter(command))
                        {
                            var table = new DataTable();
                            adapter.Fill(table);
                            foreach (DataRow dataRow in table.Rows)
                            {
                                rows.Add(dataRow);
                            }
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                rows.Clear();
                error = $"查询轴承数据库失败（表 {tableName}，几何参数匹配）：{ex.Message}";
                return false;
            }
        }

        private static bool TryReadDouble(DataRow row, string column, out double value, out string error)
        {
            value = 0;
            error = string.Empty;

            if (!row.Table.Columns.Contains(column))
            {
                error = $"数据库记录缺少列“{column}”，未执行回填。";
                return false;
            }

            object raw = row[column];
            if (raw == null || raw == DBNull.Value)
            {
                error = $"数据库列“{column}”为空，未执行回填。";
                return false;
            }

            double parsed;
            if (raw is double d)
            {
                parsed = d;
            }
            else if (raw is float f)
            {
                parsed = f;
            }
            else if (raw is decimal m)
            {
                parsed = (double)m;
            }
            else if (raw is int i)
            {
                parsed = i;
            }
            else if (raw is long l)
            {
                parsed = l;
            }
            else if (raw is string s)
            {
                if (!double.TryParse(s.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out parsed))
                {
                    error = $"数据库列“{column}”不是有效数值（“{s}”），未执行回填。";
                    return false;
                }
            }
            else
            {
                try
                {
                    parsed = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                }
                catch
                {
                    error = $"数据库列“{column}”不是有效数值，未执行回填。";
                    return false;
                }
            }

            if (!IsFinite(parsed))
            {
                error = $"数据库列“{column}”不是有限数值，未执行回填。";
                return false;
            }
            value = parsed;
            return true;
        }

        private static bool ValidatePositive(double value, string label, ref string error)
        {
            if (!IsFinitePositive(value))
            {
                error = $"数据库记录无效：{label} 必须为有限正数，未执行回填。";
                return false;
            }
            return true;
        }

        private static bool ValidateNonNegative(double value, string label, ref string error)
        {
            if (!IsFinite(value) || value < 0)
            {
                error = $"数据库记录无效：{label} 必须为有限非负数，未执行回填。";
                return false;
            }
            return true;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFinitePositive(double value)
        {
            return IsFinite(value) && value > 0;
        }
    }
}
