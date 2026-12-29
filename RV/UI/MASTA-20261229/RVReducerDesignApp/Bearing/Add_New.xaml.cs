using HandyControl.Tools.Extension;
using MySql.Data.MySqlClient;
using RVReducerDesignApp;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace WPFBearings
{
    public partial class Add_New : Window
    {
        private static string ConnectionString => BearingDataWindow.ConnectionString;

        private readonly List<OriginalValue> _originalRow = new List<OriginalValue>(); // 构造时捕获的原始行快照
        private List<string> _legacyQueryData; // 兼容旧的无参构造（静态 DataTrans 字符串）
        private string _snapshotError = string.Empty;
        private List<string> _loadedData;      // 数据库加载的匹配行数据（仅用于界面显示）
        private string _firstColumnName;       // 表第一列列名
        private bool _isDataLoaded = false;    // 数据加载标记

        private readonly List<ColumnInfo> _allColumnInfos = new List<ColumnInfo>();
        private int _currentPage = 1;
        public string Abb;
        private readonly string _tableName;
        private readonly string _operationState;

        private class ColumnInfo
        {
            public string Name { get; set; }
            public string DataType { get; set; }
            public bool IsNullable { get; set; }
            public bool HasDefault { get; set; }
            public bool IsAutoIncrement { get; set; }
            public bool IsGenerated { get; set; }
            public long? CharacterMaximumLength { get; set; }
        }

        private sealed class OriginalValue
        {
            public string ColumnName { get; set; }
            public bool IsNull { get; set; }
            public bool IsEmptyString { get; set; }
            public object RawValue { get; set; }
        }

        private static bool IsKnownState(string value)
        {
            return string.Equals(value, "Add", StringComparison.Ordinal)
                || string.Equals(value, "Revise", StringComparison.Ordinal);
        }

        //核心代码
        public Add_New() : this((string)null, (string)null, (DataRowView)null)
        {
        }

        public Add_New(string tableName, string state) : this(tableName, state, null)
        {
        }

        public Add_New(string tableName, string state, DataRowView selectedRow)
        {
            InitializeComponent();
            this.Closing += Add_New_Closing;

            bool legacy = tableName == null && state == null && selectedRow == null;
            if (legacy)
            {
                tableName = BearingDataWindow.Bname;
                state = BearingDataWindow.State;
                lock (BearingDataWindow.DataTrans)
                {
                    _legacyQueryData = new List<string>(BearingDataWindow.DataTrans);
                    BearingDataWindow.DataTrans.Clear();
                }
            }
            // 兼容调用方按 (state, tableName, row) 传参的顺序。
            if (!IsKnownState(state) && IsKnownState(tableName))
            {
                string swap = tableName;
                tableName = state;
                state = swap;
            }

            // 表名/状态/原始行在构造时固定为实例字段，之后不受其它窗口改静态 State/Bname 影响。
            _tableName = tableName ?? string.Empty;
            _operationState = state ?? string.Empty;
            Abb = _tableName;
            this.Title = $"当前表：{_tableName}";

            _loadedData = new List<string>();
            _firstColumnName = null;
            _isDataLoaded = false;

            if (!legacy && selectedRow != null)
            {
                CaptureSourceRow(selectedRow);
            }

            if (string.IsNullOrEmpty(_operationState))
            {
                MessageBox.Show("操作状态为空");
                this.Close();
                return;
            }

            switch (_operationState)
            {
                case "Add":
                    GetColumnTypes();
                    ShowPage1();
                    PopulateDataToUI();
                    break;

                case "Revise":
                    GetColumnTypes();
                    if (legacy)
                    {
                        ApplyLegacyQueryData();
                    }
                    ShowPage1();
                    // 加载待修改数据（允许空值，全列组合条件定位）
                    if (!LoadDataFromDatabase())
                    {
                        MessageBox.Show("加载待修改数据失败");
                        this.Close();
                    }
                    else
                    {
                        PopulateDataToUI();
                    }
                    break;

                default:
                    MessageBox.Show($"不支持的操作状态: {_operationState}");
                    this.Close();
                    break;
            }
        }

        private static bool IsParameterFriendly(object raw)
        {
            return raw is string
                || raw is DateTime
                || raw is decimal
                || raw is double
                || raw is float
                || raw is long
                || raw is int
                || raw is short
                || raw is byte
                || raw is sbyte
                || raw is uint
                || raw is ulong
                || raw is ushort
                || raw is bool
                || raw is Guid
                || raw is TimeSpan
                || raw is byte[];
        }

        private static OriginalValue CreateOriginalValue(string columnName, object raw)
        {
            bool isNull = raw == null || raw == DBNull.Value;
            string text = isNull ? null : raw as string;
            bool isEmpty = !isNull && text != null && text.Length == 0;
            object normalized = isNull ? null : raw;
            if (!isNull && !isEmpty && !IsParameterFriendly(raw))
            {
                normalized = raw.ToString();
            }
            return new OriginalValue
            {
                ColumnName = columnName,
                IsNull = isNull,
                IsEmptyString = isEmpty,
                RawValue = normalized
            };
        }

        private void CaptureSourceRow(DataRowView selectedRow)
        {
            _originalRow.Clear();
            _snapshotError = string.Empty;
            if (selectedRow == null || selectedRow.Row == null || selectedRow.Row.Table == null)
            {
                _snapshotError = "缺少原始行数据，无法定位要修改的记录。";
                return;
            }
            DataRow row = selectedRow.Row;
            if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
            {
                _snapshotError = "原始行已失效，无法定位要修改的记录。";
                return;
            }
            DataTable table = row.Table;
            if (table.Columns.Count == 0)
            {
                _snapshotError = "原始行没有任何列信息，无法定位要修改的记录。";
                return;
            }
            for (int i = 0; i < table.Columns.Count; i++)
            {
                string colName = table.Columns[i].ColumnName;
                object raw;
                try
                {
                    raw = row[i];
                }
                catch (Exception ex)
                {
                    _originalRow.Clear();
                    _snapshotError = $"读取原始行列“{colName}”失败：{ex.Message}";
                    return;
                }
                _originalRow.Add(CreateOriginalValue(colName, raw));
            }
        }

        private void ApplyLegacyQueryData()
        {
            _originalRow.Clear();
            _snapshotError = string.Empty;
            if (_legacyQueryData == null)
            {
                _snapshotError = "缺少原始行数据，无法定位要修改的记录。";
                return;
            }
            if (_allColumnInfos.Count == 0 || _legacyQueryData.Count != _allColumnInfos.Count)
            {
                _snapshotError = "列信息与传递的数据不匹配，无法定位";
                return;
            }
            for (int i = 0; i < _allColumnInfos.Count; i++)
            {
                _originalRow.Add(CreateOriginalValue(_allColumnInfos[i].Name, _legacyQueryData[i]));
            }
        }

        private OriginalValue FindOriginalValue(string columnName)
        {
            for (int i = 0; i < _originalRow.Count; i++)
            {
                if (string.Equals(_originalRow[i].ColumnName, columnName, StringComparison.Ordinal))
                {
                    return _originalRow[i];
                }
            }
            for (int i = 0; i < _originalRow.Count; i++)
            {
                if (string.Equals(_originalRow[i].ColumnName, columnName, StringComparison.OrdinalIgnoreCase))
                {
                    return _originalRow[i];
                }
            }
            return null;
        }

        private bool TryValidateSourceSnapshot(out string error)
        {
            error = string.Empty;
            if (!string.IsNullOrEmpty(_snapshotError))
            {
                error = _snapshotError;
                return false;
            }
            if (_allColumnInfos.Count == 0)
            {
                error = $"当前表“{_tableName}”列信息未加载，无法定位记录。";
                return false;
            }
            if (_originalRow.Count == 0)
            {
                error = "缺少原始行数据，无法定位要修改的记录。";
                return false;
            }
            if (_originalRow.Count != _allColumnInfos.Count)
            {
                error = $"原始行/列信息与当前表“{_tableName}”不一致，无法定位记录。";
                return false;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ColumnInfo column in _allColumnInfos)
            {
                if (!seen.Add(column.Name))
                {
                    error = $"当前表“{_tableName}”列信息存在重复列“{column.Name}”，无法保存。";
                    return false;
                }
                if (FindOriginalValue(column.Name) == null)
                {
                    error = $"原始行缺少列“{column.Name}”，无法定位完整记录。";
                    return false;
                }
            }
            foreach (OriginalValue original in _originalRow)
            {
                if (!_allColumnInfos.Any(c => string.Equals(c.Name, original.ColumnName, StringComparison.OrdinalIgnoreCase)))
                {
                    error = $"原始行包含当前表“{_tableName}”不存在的列“{original.ColumnName}”，无法定位记录。";
                    return false;
                }
            }
            return true;
        }

        private bool TryBuildOriginalWhere(
            out string whereSql,
            out List<MySqlParameter> whereParams,
            out string error)
        {
            whereSql = string.Empty;
            whereParams = new List<MySqlParameter>();
            error = string.Empty;
            if (!TryValidateSourceSnapshot(out error))
            {
                return false;
            }
            var conditions = new List<string>();
            int paramIndex = 0;
            foreach (ColumnInfo column in _allColumnInfos)
            {
                OriginalValue original = FindOriginalValue(column.Name);
                if (original == null)
                {
                    error = $"原始行缺少列“{column.Name}”，无法定位完整记录。";
                    return false;
                }
                string escapedColumn = $"`{EscapeIdentifier(column.Name)}`";
                if (original.IsNull)
                {
                    conditions.Add($"{escapedColumn} IS NULL");
                }
                else
                {
                    // 非 NULL（含空串、前后空格）统一走参数，保留原始类型与精确文本。
                    string paramName = $"@w{paramIndex++}";
                    conditions.Add($"{escapedColumn} = {paramName}");
                    whereParams.Add(new MySqlParameter(paramName, original.RawValue ?? DBNull.Value));
                }
            }
            if (conditions.Count == 0)
            {
                error = "无法根据原始行构建定位条件，已拒绝修改（避免多行修改）。";
                return false;
            }
            whereSql = string.Join(" AND ", conditions);
            return true;
        }

        /// <summary>
        /// 全列组合条件定位数据
        /// 即使第一列空，也能通过多列条件定位，避免误改
        /// </summary>
        private bool LoadDataFromDatabase()
        {
            if (TryLoadDataFromDatabase(out string error))
            {
                return true;
            }
            MessageBox.Show(error);
            return false;
        }

        private bool TryLoadDataFromDatabase(out string error)
        {
            error = string.Empty;
            if (_allColumnInfos.Count == 0)
            {
                error = $"当前表“{_tableName}”列信息未加载，无法定位记录。";
                return false;
            }

            try
            {
                using (var conn = new MySqlConnection(ConnectionString))
                {
                    conn.Open();
                    if (!TryBuildOriginalWhere(out string whereSql, out List<MySqlParameter> whereParams, out error))
                    {
                        return false;
                    }

                    string selectQuery = $"SELECT * FROM `{EscapeIdentifier(_tableName)}` WHERE {whereSql}";
                    using (var cmd = new MySqlCommand(selectQuery, conn))
                    {
                        cmd.Parameters.AddRange(whereParams.ToArray());

                        using (var reader = cmd.ExecuteReader())
                        {
                            int matchCount = 0;
                            while (reader.Read())
                            {
                                matchCount++;
                                if (matchCount > 1)
                                {
                                    error = $"找到{matchCount}条匹配数据，无法精准修改（请确保选中行数据唯一）";
                                    return false;
                                }

                                _loadedData.Clear();
                                for (int i = 0; i < reader.FieldCount; i++)
                                {
                                    _loadedData.Add(reader.IsDBNull(i) ? "" : reader[i].ToString());
                                }
                                _firstColumnName = _allColumnInfos[0].Name;
                            }

                            if (matchCount == 0)
                            {
                                error = "未找到与选中行完全匹配的数据（可能是NULL/空字符串的差异）";
                                return false;
                            }

                            _isDataLoaded = true;
                            return true;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                error = $"加载数据出错: {ex.Message}";
                return false;
            }
        }

        private static bool IsIntegerType(ColumnInfo column)
        {
            string dataType = (column.DataType ?? string.Empty).Trim().ToLowerInvariant();
            switch (dataType)
            {
                case "tinyint":
                case "smallint":
                case "mediumint":
                case "int":
                case "integer":
                case "bigint":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsDecimalType(ColumnInfo column)
        {
            string dataType = (column.DataType ?? string.Empty).Trim().ToLowerInvariant();
            return dataType == "decimal" || dataType == "numeric" || dataType == "dec" || dataType == "fixed";
        }

        private static bool IsFloatingType(ColumnInfo column)
        {
            string dataType = (column.DataType ?? string.Empty).Trim().ToLowerInvariant();
            return dataType == "double" || dataType == "float" || dataType == "real";
        }

        private static bool IsNumericType(ColumnInfo column)
        {
            return IsIntegerType(column) || IsDecimalType(column) || IsFloatingType(column);
        }

        private static bool IsStringType(ColumnInfo column)
        {
            string dataType = (column.DataType ?? string.Empty).Trim().ToLowerInvariant();
            return dataType.Contains("char")
                || dataType.Contains("text")
                || dataType == "enum"
                || dataType == "set"
                || dataType == "json";
        }

        private static int CountUnicodeCharacters(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                count++;
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                }
            }
            return count;
        }

        private static bool TryParseDbValue(ColumnInfo column, string inputText, out object dbValue, out string error)
        {
            dbValue = null;
            error = string.Empty;
            string trimmed = (inputText ?? string.Empty).Trim();
            if (IsIntegerType(column))
            {
                if (trimmed.Length == 0
                    || !long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out long intValue))
                {
                    error = $"列「{column.Name}」请输入整数！";
                    return false;
                }
                dbValue = (intValue >= int.MinValue && intValue <= int.MaxValue) ? (object)(int)intValue : intValue;
                return true;
            }
            if (IsDecimalType(column))
            {
                if (trimmed.Length == 0
                    || !decimal.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal decValue))
                {
                    error = $"列「{column.Name}」请输入数值！";
                    return false;
                }
                dbValue = decValue;
                return true;
            }
            if (IsFloatingType(column))
            {
                if (trimmed.Length == 0
                    || !double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double dblValue)
                    || double.IsNaN(dblValue)
                    || double.IsInfinity(dblValue))
                {
                    error = $"列「{column.Name}」请输入数值！";
                    return false;
                }
                dbValue = dblValue;
                return true;
            }
            // 字符串保留输入的前后空格，绝不 Trim 破坏精确值。
            string stringValue = inputText ?? string.Empty;
            if (column.CharacterMaximumLength.HasValue && column.CharacterMaximumLength.Value >= 0)
            {
                int charCount = CountUnicodeCharacters(stringValue);
                if (charCount > column.CharacterMaximumLength.Value)
                {
                    error = $"列「{column.Name}」文本超长：长度 {charCount} 个 Unicode 字符超过上限 {column.CharacterMaximumLength.Value}，已拒绝写入以避免数据库截断。";
                    return false;
                }
            }
            dbValue = stringValue;
            return true;
        }

        private bool TryCollectVisibleWrites(
            out List<KeyValuePair<string, object>> writes,
            out string error)
        {
            writes = new List<KeyValuePair<string, object>>();
            error = string.Empty;
            var writtenColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < 36; i++)
            {
                var colTB = i < 18 ? FindName($"X{i + 1}") as TextBox : FindName($"XX{i - 17}") as TextBox;
                var valTB = i < 18 ? FindName($"T{i + 1}") as TextBox : FindName($"TT{i - 17}") as TextBox;
                if (colTB == null || valTB == null)
                {
                    continue;
                }

                string label = colTB.Text ?? string.Empty;
                if (string.IsNullOrWhiteSpace(label) || label == "0")
                {
                    continue;
                }

                ColumnInfo column = _allColumnInfos.FirstOrDefault(c => string.Equals(c.Name, label, StringComparison.Ordinal))
                    ?? _allColumnInfos.FirstOrDefault(c => string.Equals(c.Name, label, StringComparison.OrdinalIgnoreCase));
                if (column == null)
                {
                    error = $"列“{label}”不在当前表“{_tableName}”中，无法保存。";
                    return false;
                }
                if (column.IsGenerated)
                {
                    continue;
                }
                if (!writtenColumns.Add(column.Name))
                {
                    error = $"列“{column.Name}”在编辑界面重复出现，无法保存。";
                    return false;
                }

                string rawText = valTB.Text ?? string.Empty;
                OriginalValue original = _operationState == "Revise" ? FindOriginalValue(column.Name) : null;

                if (rawText.Length == 0)
                {
                    if (_operationState == "Revise" && original != null)
                    {
                        if (original.IsEmptyString)
                        {
                            // 原值就是空串，未输入时保持空串，不能误改成 NULL。
                            writes.Add(new KeyValuePair<string, object>(column.Name, string.Empty));
                            continue;
                        }
                        if (original.IsNull)
                        {
                            // 原值就是 NULL，未输入时保持 NULL，不能误改成空串。
                            writes.Add(new KeyValuePair<string, object>(column.Name, DBNull.Value));
                            continue;
                        }
                    }

                    if (column.IsNullable)
                    {
                        writes.Add(new KeyValuePair<string, object>(column.Name, DBNull.Value));
                        continue;
                    }
                    if (column.IsAutoIncrement || column.IsGenerated)
                    {
                        continue;
                    }
                    if (_operationState == "Add" && column.HasDefault)
                    {
                        // 不猜测默认值：不写入该列，交由数据库真实默认值处理。
                        continue;
                    }
                    if (_operationState == "Revise" && original != null && IsStringType(column))
                    {
                        writes.Add(new KeyValuePair<string, object>(column.Name, string.Empty));
                        continue;
                    }
                    error = $"列「{column.Name}」为必填列，不能为空（不猜测默认值）。";
                    return false;
                }

                if (!TryParseDbValue(column, rawText, out object dbValue, out error))
                {
                    return false;
                }
                writes.Add(new KeyValuePair<string, object>(column.Name, dbValue));
            }

            if (writes.Count == 0)
            {
                error = "无有效列名";
                return false;
            }
            return true;
        }

        /// <summary>
        /// 校验并保存（Add=INSERT / Revise=UPDATE）到真实数据库（无弹窗、事务、恰好 1 行才提交）。
        /// 所有输入校验在 SQL 之前完成；Revise 使用完整原始行定位并保留未显示列。
        /// </summary>
        internal bool TrySave(out string error)
        {
            error = string.Empty;
            try
            {
                if (string.IsNullOrWhiteSpace(_tableName))
                {
                    error = "数据库表名为空，无法保存。";
                    return false;
                }
                if (_allColumnInfos.Count == 0)
                {
                    error = $"当前表“{_tableName}”列信息未加载或为空，无法保存。";
                    return false;
                }
                if (_operationState != "Add" && _operationState != "Revise")
                {
                    error = $"不支持的操作状态: {_operationState}";
                    return false;
                }

                bool isAdd = _operationState == "Add";
                if (!isAdd && !TryValidateSourceSnapshot(out error))
                {
                    return false;
                }

                if (isAdd)
                {
                    // 通用编辑器仍只保留最多 36 个输入格；超出部分若有必填不可见列则明确拒绝。
                    List<string> hiddenRequiredColumns = _allColumnInfos
                        .Skip(36)
                        .Where(c => !c.IsNullable && !c.HasDefault && !c.IsAutoIncrement && !c.IsGenerated)
                        .Select(c => c.Name)
                        .ToList();
                    if (hiddenRequiredColumns.Count > 0)
                    {
                        error = $"当前表“{_tableName}”共有 {_allColumnInfos.Count} 列，界面仅支持最多 36 列；"
                            + $"缺少不可见的必填列：{string.Join("、", hiddenRequiredColumns)}，无法新增（不猜测默认数据）。";
                        return false;
                    }
                }

                if (!TryCollectVisibleWrites(out List<KeyValuePair<string, object>> writes, out error))
                {
                    return false;
                }

                using (var conn = new MySqlConnection(ConnectionString))
                {
                    try
                    {
                        conn.Open();
                    }
                    catch (Exception ex)
                    {
                        error = "连接数据库失败：" + ex.Message;
                        return false;
                    }

                    if (isAdd)
                    {
                        return InsertRecord(conn, writes, out error);
                    }
                    return UpdateRecord(conn, writes, out error);
                }
            }
            catch (Exception ex)
            {
                error = "保存失败：" + ex.Message;
                return false;
            }
        }

        private bool InsertRecord(
            MySqlConnection connection,
            List<KeyValuePair<string, object>> writes,
            out string error)
        {
            error = string.Empty;
            string columns = string.Join(", ", writes.Select(w => $"`{EscapeIdentifier(w.Key)}`"));
            string parameterNames = string.Join(", ", writes.Select((w, i) => $"@p{i}"));
            string sql = $"INSERT INTO `{EscapeIdentifier(_tableName)}` ({columns}) VALUES ({parameterNames})";

            using (MySqlTransaction transaction = connection.BeginTransaction())
            {
                try
                {
                    using (var command = new MySqlCommand(sql, connection, transaction))
                    {
                        for (int i = 0; i < writes.Count; i++)
                        {
                            command.Parameters.Add(new MySqlParameter($"@p{i}", writes[i].Value ?? DBNull.Value));
                        }
                        int affected = command.ExecuteNonQuery();
                        if (affected != 1)
                        {
                            transaction.Rollback();
                            error = $"插入影响了 {affected} 行（非恰好 1 行），已回滚，未写入任何数据。";
                            return false;
                        }
                    }
                    if (!TryReadDataChangeWarnings(connection, transaction, out string warningText))
                    {
                        transaction.Rollback();
                        error = "插入未提交（已回滚）：数据库服务端报告警告/错误：" + warningText;
                        return false;
                    }
                    transaction.Commit();
                    return true;
                }
                catch (Exception ex)
                {
                    try { transaction.Rollback(); } catch { }
                    error = "插入失败（已回滚）：" + ex.Message;
                    return false;
                }
            }
        }

        private bool UpdateRecord(
            MySqlConnection connection,
            List<KeyValuePair<string, object>> writes,
            out string error)
        {
            error = string.Empty;
            if (!TryBuildOriginalWhere(out string whereSql, out List<MySqlParameter> whereParams, out error))
            {
                return false;
            }

            var setClauses = new List<string>();
            var parameters = new List<MySqlParameter>();
            for (int i = 0; i < writes.Count; i++)
            {
                setClauses.Add($"`{EscapeIdentifier(writes[i].Key)}` = @p{i}");
                parameters.Add(new MySqlParameter($"@p{i}", writes[i].Value ?? DBNull.Value));
            }
            parameters.AddRange(whereParams);

            string sql = $"UPDATE `{EscapeIdentifier(_tableName)}` SET {string.Join(", ", setClauses)} WHERE {whereSql}";

            using (MySqlTransaction transaction = connection.BeginTransaction())
            {
                try
                {
                    using (var command = new MySqlCommand(sql, connection, transaction))
                    {
                        command.Parameters.AddRange(parameters.ToArray());
                        int affected = command.ExecuteNonQuery();
                        if (affected != 1)
                        {
                            transaction.Rollback();
                            if (affected == 0)
                            {
                                error = "未找到与原始行完全匹配的记录（0 行受影响），已回滚，未修改任何数据。";
                            }
                            else
                            {
                                error = $"修改条件匹配了 {affected} 行（非唯一/多行），已回滚，未修改任何数据。";
                            }
                            return false;
                        }
                    }
                    if (!TryReadDataChangeWarnings(connection, transaction, out string warningText))
                    {
                        transaction.Rollback();
                        error = "修改未提交（已回滚）：数据库服务端报告警告/错误：" + warningText;
                        return false;
                    }
                    transaction.Commit();
                    return true;
                }
                catch (Exception ex)
                {
                    try { transaction.Rollback(); } catch { }
                    error = "修改失败（已回滚）：" + ex.Message;
                    return false;
                }
            }
        }

        private static bool TryReadDataChangeWarnings(
            MySqlConnection connection,
            MySqlTransaction transaction,
            out string warningText)
        {
            warningText = string.Empty;
            var warnings = new List<string>();
            using (var warnCommand = new MySqlCommand("SHOW WARNINGS", connection, transaction))
            using (var reader = warnCommand.ExecuteReader())
            {
                while (reader.Read())
                {
                    string level = reader.IsDBNull(0) ? string.Empty : reader[0].ToString();
                    string code = reader.IsDBNull(1) ? string.Empty : reader[1].ToString();
                    string message = reader.IsDBNull(2) ? string.Empty : reader[2].ToString();
                    warnings.Add($"{level} {code}: {message}".Trim());
                }
            }
            if (warnings.Count > 0)
            {
                warningText = string.Join("; ", warnings);
                return false;
            }
            return true;
        }

        private static string EscapeIdentifier(string identifier)
        {
            return (identifier ?? string.Empty).Replace("`", "``");
        }

        /// <summary>
        /// 确认修改按钮
        /// </summary>
        private void YES_Click(object sender, RoutedEventArgs e)
        {
            bool isOperationSuccess = false;
            try
            {
                if (!TrySave(out string error))
                {
                    MessageBox.Show(error);
                    return;
                }
                isOperationSuccess = true;
                MessageBox.Show(_operationState == "Add" ? "1行已插入" : "1行已更新");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"操作错误: {ex.Message}");
                isOperationSuccess = false;
            }
            finally
            {
                if (this.IsLoaded)
                    this.DialogResult = isOperationSuccess;
                this.Close();
            }
        }

        private void Add_New_Closing(object sender, CancelEventArgs e)
        {
            if (!this.IsLoaded || this.DialogResult.HasValue) return;

            if (_operationState == "Revise" && _isDataLoaded)
            {
                var result = MessageBox.Show("放弃更改并关闭？", "确认", MessageBoxButton.YesNo);
                if (result == MessageBoxResult.No)
                {
                    e.Cancel = true;
                }
                else
                {
                    this.DialogResult = false;
                }
            }
            else
            {
                this.DialogResult = false;
            }
        }

        private void No_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }

        private void PopulateDataToUI()
        {
            if (_operationState == "Add")
            {
                for (int i = 0; i < 36; i++)
                {
                    TextBox inputTB = i < 18 ? FindName($"T{i + 1}") as TextBox : FindName($"TT{i - 17}") as TextBox;
                    if (inputTB != null) inputTB.Text = "";
                }
                return;
            }

            if (_loadedData == null) return;
            for (int i = 0; i < Math.Min(_loadedData.Count, 36); i++)
            {
                TextBox inputTB = i < 18 ? FindName($"T{i + 1}") as TextBox : FindName($"TT{i - 17}") as TextBox;
                if (inputTB != null) inputTB.Text = _loadedData[i] ?? "";
            }
        }

        private void GetColumnTypes()
        {
            _allColumnInfos.Clear();
            if (string.IsNullOrWhiteSpace(_tableName))
            {
                return;
            }
            try
            {
                using (var conn = new MySqlConnection(ConnectionString))
                {
                    conn.Open();
                    string query = @"SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, COLUMN_DEFAULT, EXTRA, CHARACTER_MAXIMUM_LENGTH
                                    FROM INFORMATION_SCHEMA.COLUMNS 
                                    WHERE TABLE_SCHEMA = @dbName AND TABLE_NAME = @tableName 
                                    ORDER BY ORDINAL_POSITION;";
                    using (var cmd = new MySqlCommand(query, conn))
                    {
                        cmd.Parameters.AddWithValue("@dbName", new MySqlConnectionStringBuilder(ConnectionString).Database);
                        cmd.Parameters.AddWithValue("@tableName", _tableName);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                string colName = reader["COLUMN_NAME"].ToString();
                                if (!string.IsNullOrEmpty(colName) && colName != "0")
                                {
                                    object defaultValue = reader["COLUMN_DEFAULT"];
                                    object extraValue = reader["EXTRA"];
                                    string extra = extraValue == null || extraValue == DBNull.Value
                                        ? string.Empty
                                        : extraValue.ToString();
                                    object maxLengthValue = reader["CHARACTER_MAXIMUM_LENGTH"];
                                    long? characterMaximumLength = null;
                                    if (maxLengthValue != null && maxLengthValue != DBNull.Value)
                                    {
                                        try
                                        {
                                            long parsedMaxLength = Convert.ToInt64(maxLengthValue, CultureInfo.InvariantCulture);
                                            if (parsedMaxLength >= 0)
                                            {
                                                characterMaximumLength = parsedMaxLength;
                                            }
                                        }
                                        catch
                                        {
                                            characterMaximumLength = null;
                                        }
                                    }
                                    _allColumnInfos.Add(new ColumnInfo
                                    {
                                        Name = colName,
                                        DataType = reader["DATA_TYPE"].ToString(),
                                        IsNullable = reader["IS_NULLABLE"].ToString().Equals("YES", StringComparison.OrdinalIgnoreCase),
                                        HasDefault = defaultValue != null && defaultValue != DBNull.Value,
                                        IsAutoIncrement = extra.IndexOf("auto_increment", StringComparison.OrdinalIgnoreCase) >= 0,
                                        IsGenerated = extra.IndexOf("VIRTUAL GENERATED", StringComparison.OrdinalIgnoreCase) >= 0
                                            || extra.IndexOf("STORED GENERATED", StringComparison.OrdinalIgnoreCase) >= 0,
                                        CharacterMaximumLength = characterMaximumLength
                                    });
                                }
                            }
                        }
                    }
                }

                for (int i = 0; i < Math.Min(_allColumnInfos.Count, 36); i++)
                {
                    bool isFirstPage = i < 18;
                    string labelName = isFirstPage ? $"X{i + 1}" : $"XX{i - 17}";
                    var labelTB = FindName(labelName) as TextBox;
                    if (labelTB != null)
                    {
                        labelTB.Text = _allColumnInfos[i].Name;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"获取列名错误: {ex.Message}");
            }
        }
//第一页
        public void ShowPage1()
        {
            _currentPage = 1;

            for (int i = 0; i < 18; i++)
            {
                var labelTB = FindName($"X{i + 1}") as TextBox;
                var inputTB = FindName($"T{i + 1}") as TextBox;
                bool isVisible = i < _allColumnInfos.Count && !string.IsNullOrEmpty(_allColumnInfos[i].Name);
                labelTB.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
                inputTB.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            }

            for (int i = 1; i <= 18; i++)
            {
                var labelTB = FindName($"XX{i}") as TextBox;
                var inputTB = FindName($"TT{i}") as TextBox;
                labelTB.Visibility = Visibility.Collapsed;
                inputTB.Visibility = Visibility.Collapsed;
            }

            NEXT.Visibility = _allColumnInfos.Count > 18 ? Visibility.Visible : Visibility.Collapsed;
            BEFORE.Visibility = Visibility.Collapsed;
        }
//第二页
        public void ShowPage2()
        {
            _currentPage = 2;

            for (int i = 1; i <= 18; i++)
            {
                var labelTB = FindName($"X{i}") as TextBox;
                var inputTB = FindName($"T{i}") as TextBox;
                labelTB.Visibility = Visibility.Collapsed;
                inputTB.Visibility = Visibility.Collapsed;
            }

            for (int i = 0; i < 18; i++)
            {
                int colIndex = 18 + i;
                var labelTB = FindName($"XX{i + 1}") as TextBox;
                var inputTB = FindName($"TT{i + 1}") as TextBox;
                bool isVisible = colIndex < _allColumnInfos.Count && !string.IsNullOrEmpty(_allColumnInfos[colIndex].Name);
                labelTB.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
                inputTB.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            }

            NEXT.Visibility = Visibility.Collapsed;
            BEFORE.Visibility = Visibility.Visible;
        }
//下一页
        private void NEXT_Click(object sender, RoutedEventArgs e)
        {
            if (_allColumnInfos.Count > 18)
            {
                ShowPage2();
            }
            else
            {
                MessageBox.Show("没有第二页");
            }
        }
//前一页
        private void BEFORE_Click(object sender, RoutedEventArgs e)
        {
            ShowPage1();
        }
       
    }
}
