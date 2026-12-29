using MySql.Data.MySqlClient;
using RVReducerDesignApp;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WPFBearings
{
    public partial class CustomBearingEditWindow : Window
    {
        private readonly string _mode;              // "Add" 或 "Revise"
        private readonly string _tableName;          // 数据库表名
        private readonly string _connectionString;
        private readonly DataRowView _sourceRow;     // Revise 模式下的数据行

        private readonly CTANDict _dataDict = new CTANDict();
        private CustomBearingPage _customPage;
        private CTANComboBox _typeComboBox;

        private readonly List<OriginalColumnValue> _originalRow = new List<OriginalColumnValue>();
        private readonly HashSet<string> _skipWriteOptionalKeys = new HashSet<string>(StringComparer.Ordinal);
        private string _initializationError = string.Empty;

        // 轴承类型名称 → ID 映射
        private static readonly Dictionary<string, int> TypeNameToId = new Dictionary<string, int>
        {
            { "深沟球轴承", CTANBearing.DeepGrooveBallBearing },
            { "滚针轴承", CTANBearing.NeedleBearing },
            { "圆锥滚子轴承", CTANBearing.TaperedRollerBearing },
            { "角接触球轴承", CTANBearing.AngularContactBallBearing },
        };

        // 轴承类型 ID → 名称 映射
        private static readonly Dictionary<int, string> TypeIdToName = TypeNameToId.ToDictionary(kv => kv.Value, kv => kv.Key);

        private sealed class OriginalColumnValue
        {
            public string ColumnName { get; set; } = string.Empty;
            public bool IsNull { get; set; }
            public bool IsEmptyString { get; set; }
            public object RawValue { get; set; }
        }

        /// <summary>最近一次成功保存时，当前表无对应列而未保存的可编辑字段（供界面明确提示）。</summary>
        internal IReadOnlyList<string> LastUnsavedFields { get; private set; } = Array.Empty<string>();

        internal string InitializationError => _initializationError;

        // ============== 维度键名映射（根据轴承类型） ==============
        private static string GetInnerDiaKey(int typeId) =>
            typeId == CTANBearing.NeedleBearing ? "轴承内径Fw" : "轴承内径d";

        private static string GetOuterDiaKey(int typeId) =>
            typeId == CTANBearing.NeedleBearing ? "轴承外径Ew" : "轴承外径D";

        private static string GetWidthKey(int typeId)
        {
            if (typeId == CTANBearing.NeedleBearing) return "轴承宽度Bc";
            if (typeId == CTANBearing.TaperedRollerBearing) return "轴承宽度T";
            return "轴承宽度B";
        }

        // ============== 构造函数 ==============
        public CustomBearingEditWindow(string mode, string tableName, string connectionString, DataRowView sourceRow = null)
        {
            InitializeComponent();

            _mode = mode;
            _tableName = tableName;
            _connectionString = connectionString;
            _sourceRow = sourceRow;

            this.Title = mode == "Add" ? "添加自定义轴承" : "修改自定义轴承";

            try
            {
                CaptureOriginalRow();
                InitializeDict();
                CreateCustomBearingPage();
                LoadDataIfRevise();
            }
            catch (Exception ex)
            {
                _initializationError = ex.Message;
                MessageBox.Show($"初始化失败: {ex.Message}");
                try
                {
                    this.DialogResult = false;
                }
                catch
                {
                }
                this.Close();
            }
        }

        private void CaptureOriginalRow()
        {
            _originalRow.Clear();
            if (_mode != "Revise" || _sourceRow == null || _sourceRow.Row == null || _sourceRow.Row.Table == null)
            {
                return;
            }
            DataRow row = _sourceRow.Row;
            for (int i = 0; i < row.Table.Columns.Count; i++)
            {
                string colName = row.Table.Columns[i].ColumnName;
                object raw = row[i];
                bool isNull = raw == null || raw == DBNull.Value;
                bool isEmpty = !isNull && raw is string s && s.Length == 0;
                object normalized = raw;
                if (!isNull && !isEmpty)
                {
                    bool parameterFriendly = raw is string
                        || raw is DateTime
                        || raw is decimal
                        || raw is double
                        || raw is float
                        || raw is long
                        || raw is int
                        || raw is short
                        || raw is byte
                        || raw is uint
                        || raw is ulong
                        || raw is bool;
                    if (!parameterFriendly)
                    {
                        normalized = raw?.ToString();
                    }
                }
                _originalRow.Add(new OriginalColumnValue
                {
                    ColumnName = colName,
                    IsNull = isNull,
                    IsEmptyString = isEmpty,
                    RawValue = isNull ? null : normalized
                });
            }
        }

        /// <summary>
        /// 初始化 CTANDict，确保所有必要的键存在
        /// </summary>
        private void InitializeDict()
        {
            // 必需的键
            string[] requiredKeys =
            {
                "轴承", "列数",
                "轴承内径d", "轴承外径D", "轴承宽度B",
                "轴承内径Fw", "轴承外径Ew", "轴承宽度Bc",
                "轴承宽度T", "轴承宽度C", "作用点距离左端面距离a",
                "基本额定动载荷Cr", "基本额定静载荷C0r", "bm系数",
                "计算系数e", "计算系数Y", "计算系数Y0",
                "接触角", "滚子数",
                "滚子节圆直径", "滚子直径", "滚子总长度", "滚子倒角半径",
                "外圈类型", "内圈类型", "估算内部细节",
                // 新增列
                "轴承代号", "布置方式", "装配数量", "Cu",
                "大端倒角", "小端倒角", "滚子锥度角",
                "润滑油粘度v", "污染等级", "膜厚比lambda", "极压添加剂", "可靠度",
                // CustomBearingPage 新UI键名
                "节圆直径Dpw", "滚动体直径Dw", "滚子总长度L", "滚子倒角r", "滚子数Z", "滚子子类型",
                "大端倒角rl", "小端倒角rs", "疲劳载荷极限Cu",
                // 工况参数
                "转速", "径向力", "轴向力"
            };

            foreach (var key in requiredKeys)
            {
                if (!_dataDict.ContainsKey(key))
                    _dataDict.Add(key, new CTANDouble { Value = 0 });
            }

            // 默认轴承类型为深沟球
            _dataDict["轴承"].Value = CTANBearing.DeepGrooveBallBearing;
        }

        /// <summary>
        /// 创建 CustomBearingPage 并将其 Grid 嵌入窗口
        /// </summary>
        private void CreateCustomBearingPage()
        {
            _customPage = new CustomBearingPage(_dataDict);

            // 获取页面中的 ComboBox 引用
            FindTypeComboBox();

            // 将页面的 mInputPageGrid 添加到 ContentBorder
            ContentBorder.Child = _customPage.mInputPageGrid;
        }

        /// <summary>
        /// 从 CustomBearingPage 中提取轴承类型 ComboBox 的引用
        /// </summary>
        private void FindTypeComboBox()
        {
            // 递归查找子元素中的 CTANComboBox
            _typeComboBox = FindChildControl<CTANComboBox>(_customPage.mInputPageGrid);
        }

        private T FindChildControl<T>(DependencyObject parent) where T : class
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typed)
                    return typed;

                var result = FindChildControl<T>(child);
                if (result != null)
                    return result;
            }
            return null;
        }

        /// <summary>
        /// Revise 模式：从数据库行填充数据到 Dict（兼容旧列名/新列名，Cr/C0r kN→N）
        /// </summary>
        private void LoadDataIfRevise()
        {
            if (_mode != "Revise" || _sourceRow == null) return;
            if (_sourceRow.Row == null || _sourceRow.Row.Table == null)
            {
                throw new InvalidOperationException("缺少待修改的数据行。");
            }

            DataRow row = _sourceRow.Row;
            var columns = row.Table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();

            if (!CustomBearingDataContract.TryResolveAlias(columns, "类型", new[] { "类型" }, out string typeColumn, out string resolveError))
            {
                throw new InvalidOperationException(resolveError);
            }
            if (string.IsNullOrEmpty(typeColumn))
            {
                throw new InvalidOperationException("数据库行缺少必需列“类型”，无法加载。");
            }

            string typeRaw = row[typeColumn] == null || row[typeColumn] == DBNull.Value
                ? string.Empty
                : row[typeColumn].ToString() ?? string.Empty;
            if (!TypeNameToId.TryGetValue(typeRaw, out int typeId))
            {
                throw new InvalidOperationException($"数据库行类型“{typeRaw}”不在支持范围（深沟球轴承/滚针轴承/圆锥滚子轴承/角接触球轴承）内。");
            }
            _dataDict["轴承"].Value = typeId;

            double inner = 0.0;
            double outer = 0.0;
            double width = 0.0;

            foreach (CustomBearingFieldDefinition definition in CustomBearingDataContract.CoreFields)
            {
                if (definition.LogicalName == "类型")
                {
                    continue;
                }
                if (!CustomBearingDataContract.TryResolveAlias(columns, definition.LogicalName, definition.ColumnAliases, out string column, out resolveError))
                {
                    throw new InvalidOperationException(resolveError);
                }
                if (string.IsNullOrEmpty(column))
                {
                    throw new InvalidOperationException($"数据库行缺少必需旧列“{string.Join("/", definition.ColumnAliases)}”。");
                }

                object raw = row[column];
                if (raw == null || raw == DBNull.Value || (raw is string emptyText && string.IsNullOrWhiteSpace(emptyText)))
                {
                    continue;
                }
                if (!TryParseLooseDouble(raw, out double value))
                {
                    throw new InvalidOperationException($"数据库列“{column}”的值无效（“{raw}”），无法加载。");
                }

                switch (definition.LogicalName)
                {
                    case "列数":
                        _dataDict["列数"].Value = value;
                        break;
                    case "内径":
                        inner = value;
                        break;
                    case "外径":
                        outer = value;
                        break;
                    case "宽度":
                        width = value;
                        break;
                    case "Cr":
                        _dataDict["基本额定动载荷Cr"].Value = ConvertKnToNewton(value, column);
                        break;
                    case "C0r":
                        _dataDict["基本额定静载荷C0r"].Value = ConvertKnToNewton(value, column);
                        break;
                    case "接触角":
                        _dataDict["接触角"].Value = value;
                        break;
                    case "bm系数":
                        _dataDict["bm系数"].Value = value;
                        break;
                    default:
                        if (_dataDict.ContainsKey(definition.DictKey))
                        {
                            _dataDict[definition.DictKey].Value = value;
                        }
                        break;
                }
            }

            ApplyDimensionsForType(typeId, inner, outer, width);

            // 可选新增/修正字段：列存在时加载；别名冲突明确拒绝；非数值文本保留原值并标记为不覆盖。
            foreach (CustomBearingFieldDefinition definition in CustomBearingDataContract.OptionalFields)
            {
                if (!CustomBearingDataContract.TryResolveAlias(columns, definition.LogicalName, definition.ColumnAliases, out string column, out resolveError))
                {
                    throw new InvalidOperationException(resolveError);
                }
                if (string.IsNullOrEmpty(column))
                {
                    continue;
                }
                object raw = row[column];
                if (raw == null || raw == DBNull.Value || (raw is string emptyText && string.IsNullOrWhiteSpace(emptyText)))
                {
                    continue;
                }
                if (!TryParseLooseDouble(raw, out double value))
                {
                    // 例如文本型轴承代号：不伪造为 0，保存时跳过该列并提示。
                    _skipWriteOptionalKeys.Add(definition.DictKey);
                    continue;
                }
                if (_dataDict.ContainsKey(definition.DictKey))
                {
                    _dataDict[definition.DictKey].Value = value;
                }
            }
        }

        private static double ConvertKnToNewton(double knValue, string column)
        {
            double nValue = knValue * 1000.0;
            if (!CustomBearingDataContract.IsFinite(knValue) || !CustomBearingDataContract.IsFinite(nValue))
            {
                throw new InvalidOperationException($"数据库列“{column}”的 kN 值无法转换为有限 N 值。");
            }
            return nValue;
        }

        /// <summary>
        /// 把旧表唯一的内径/外径/宽度列加载到当前类型专用尺寸键；不向其它类型尺寸键补默认/猜测值。
        /// </summary>
        private void ApplyDimensionsForType(int typeId, double inner, double outer, double width)
        {
            if (typeId == CTANBearing.NeedleBearing)
            {
                _dataDict["轴承内径Fw"].Value = inner;
                _dataDict["轴承外径Ew"].Value = outer;
                _dataDict["轴承宽度Bc"].Value = width;
            }
            else if (typeId == CTANBearing.TaperedRollerBearing)
            {
                _dataDict["轴承内径d"].Value = inner;
                _dataDict["轴承外径D"].Value = outer;
                _dataDict["轴承宽度T"].Value = width;
            }
            else
            {
                _dataDict["轴承内径d"].Value = inner;
                _dataDict["轴承外径D"].Value = outer;
                _dataDict["轴承宽度B"].Value = width;
            }
        }

        private static bool TryParseLooseDouble(object raw, out double value)
        {
            value = 0.0;
            try
            {
                if (raw is double d) value = d;
                else if (raw is float f) value = f;
                else if (raw is decimal m) value = (double)m;
                else if (raw is int i) value = i;
                else if (raw is long l) value = l;
                else if (raw is short s) value = s;
                else if (raw is byte b) value = b;
                else if (raw is string text)
                {
                    if (!double.TryParse(
                            text.Trim(),
                            System.Globalization.NumberStyles.Float | System.Globalization.NumberStyles.AllowThousands,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out value))
                    {
                        return false;
                    }
                }
                else
                {
                    value = Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            catch
            {
                return false;
            }
            return CustomBearingDataContract.IsFinite(value);
        }

        // ==================== 保存到数据库 ====================

        private void BtnOK_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!TrySave(out string error))
                {
                    MessageBox.Show($"保存失败: {error}", "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (LastUnsavedFields != null && LastUnsavedFields.Count > 0)
                {
                    MessageBox.Show(
                        $"已保存当前表 `{_tableName}` 中实际存在的列。\n以下可编辑字段在该表中没有对应列，未保存（未伪造、未修改表结构）：\n{string.Join("、", LastUnsavedFields)}",
                        "部分字段未保存",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }

                this.DialogResult = true;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存失败: {ex.Message}", "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// 校验并保存（Add=INSERT / Revise=UPDATE）到真实数据库。
        /// 所有输入校验在写入前完成；按真实 SHOW COLUMNS 结果映射现有列；
        /// 参数化 + 事务；影响行数不是恰好 1 时回滚。
        /// </summary>
        internal bool TrySave(out string error)
        {
            error = string.Empty;
            LastUnsavedFields = Array.Empty<string>();

            try
            {
                if (string.IsNullOrEmpty(_tableName))
                {
                    error = "数据库表名为空，无法保存。";
                    return false;
                }

                using (var connection = new MySqlConnection(_connectionString))
                {
                    try
                    {
                        connection.Open();
                    }
                    catch (Exception ex)
                    {
                        error = "连接数据库失败：" + ex.Message;
                        return false;
                    }

                    List<string> actualColumns = ReadActualColumns(connection, out error);
                    if (actualColumns == null)
                    {
                        return false;
                    }

                    if (_customPage == null)
                    {
                        error = "页面输入对象未初始化。";
                        return false;
                    }

                    // 保存先校验本次实际写入字段的控件草稿，全部通过后统一 UpdateSource，
                    // 避免 TextBox 草稿（如 "-"）被转换器保留旧 scalar 后保存旧值。
                    List<string> requiredControlLabels = BuildRequiredControlLabels(actualColumns, out error);
                    if (requiredControlLabels == null)
                    {
                        return false;
                    }
                    if (!ShellCalculationFreshness.TryValidateAndCommitActionInputs(
                            _customPage,
                            requiredControlLabels,
                            out error))
                    {
                        return false;
                    }

                    if (!TryCollectAndValidateInputs(
                            out int typeId,
                            out string typeName,
                            out double inner,
                            out double outer,
                            out double width,
                            out double rows,
                            out double rollerCount,
                            out double contactAngle,
                            out double dpw,
                            out double dw,
                            out double bm,
                            out double lTotal,
                            out double chamfer,
                            out double crNewton,
                            out double c0rNewton,
                            out double crKn,
                            out double c0rKn,
                            out error))
                    {
                        return false;
                    }

                    var writeValues = new List<KeyValuePair<string, object>>();
                    var writtenColumns = new HashSet<string>(StringComparer.Ordinal);

                    // 核心旧字段（类型/列数/内外宽/Cr/C0r/接触角/bm/滚子字段），按真实列名与别名映射。
                    foreach (CustomBearingFieldDefinition definition in CustomBearingDataContract.CoreFields)
                    {
                        if (!CustomBearingDataContract.TryResolveAlias(actualColumns, definition.LogicalName, definition.ColumnAliases, out string column, out error))
                        {
                            return false;
                        }
                        if (string.IsNullOrEmpty(column))
                        {
                            error = $"当前表“{_tableName}”缺少必需旧列“{string.Join("/", definition.ColumnAliases)}”（字段“{definition.LogicalName}”），无法保存。";
                            return false;
                        }

                        object value;
                        switch (definition.LogicalName)
                        {
                            case "类型":
                                value = typeName;
                                break;
                            case "列数":
                                value = rows;
                                break;
                            case "内径":
                                value = inner;
                                break;
                            case "外径":
                                value = outer;
                                break;
                            case "宽度":
                                value = width;
                                break;
                            case "Cr":
                                value = crKn;
                                break;
                            case "C0r":
                                value = c0rKn;
                                break;
                            case "接触角":
                                value = contactAngle;
                                break;
                            case "bm系数":
                                value = bm;
                                break;
                            case CustomBearingDataContract.RollerCountDictKey:
                                value = rollerCount;
                                break;
                            case CustomBearingDataContract.PitchDiameterDictKey:
                                value = dpw;
                                break;
                            case CustomBearingDataContract.BallDiameterDictKey:
                                value = dw;
                                break;
                            case CustomBearingDataContract.RollerLengthDictKey:
                                value = lTotal;
                                break;
                            case CustomBearingDataContract.RollerChamferDictKey:
                                value = chamfer;
                                break;
                            default:
                                error = $"内部错误：未映射核心字段“{definition.LogicalName}”。";
                                return false;
                        }

                        if (!writtenColumns.Add(column))
                        {
                            error = $"数据库列“{column}”被多个逻辑字段重复映射，已拒绝保存。";
                            return false;
                        }
                        writeValues.Add(new KeyValuePair<string, object>(column, value));
                    }

                    var unsavedFields = new List<string>();
                    if (typeId == CTANBearing.TaperedRollerBearing)
                    {
                        // 旧表只有单一“宽度”列映射到 T；B/C/a 没有对应列，明确提示不假装保存。
                        unsavedFields.Add("轴承宽度B");
                        unsavedFields.Add("轴承宽度C");
                        unsavedFields.Add("作用点距离左端面距离a");
                    }

                    // 新增/修正字段：只写入真实存在的列；缺列明确列出范围。
                    foreach (CustomBearingFieldDefinition definition in CustomBearingDataContract.OptionalFields)
                    {
                        if (!CustomBearingDataContract.TryResolveAlias(actualColumns, definition.LogicalName, definition.ColumnAliases, out string column, out error))
                        {
                            return false;
                        }
                        if (string.IsNullOrEmpty(column))
                        {
                            unsavedFields.Add(definition.DictKey);
                            continue;
                        }
                        if (_mode == "Revise" && _skipWriteOptionalKeys.Contains(definition.DictKey))
                        {
                            unsavedFields.Add(definition.DictKey + "（原值为非数值文本，未修改）");
                            continue;
                        }
                        if (!_dataDict.TryGetValue(definition.DictKey, out CTANDouble entry) || entry == null)
                        {
                            unsavedFields.Add(definition.DictKey);
                            continue;
                        }
                        double value = entry.Value;
                        if (!CustomBearingDataContract.TryValidateOptionalValue(definition.DictKey, value, out error))
                        {
                            return false;
                        }
                        if (!writtenColumns.Add(column))
                        {
                            error = $"数据库列“{column}”被多个逻辑字段重复映射，已拒绝保存。";
                            return false;
                        }
                        writeValues.Add(new KeyValuePair<string, object>(column, value));
                    }

                    if (writeValues.Count == 0)
                    {
                        error = "没有可保存的数据库列。";
                        return false;
                    }

                    if (_mode == "Add")
                    {
                        if (!InsertRecord(connection, writeValues, out error))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (_originalRow.Count == 0)
                        {
                            error = "缺少原始行数据，无法定位要修改的记录。";
                            return false;
                        }
                        if (!UpdateRecord(connection, actualColumns, writeValues, out error))
                        {
                            return false;
                        }
                    }

                    LastUnsavedFields = unsavedFields.Distinct(StringComparer.Ordinal).ToList();
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = "保存失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 按本次真实写入范围构建需要校验的页面控件 Label：
        /// 类型控件、当前类型三尺寸、所有核心待保存字段、真实表中存在的 optional 列字段。
        /// 表中不存在的 optional 字段只进入 LastUnsavedFields，不作为无关阻塞；不校验隐藏的其他类型尺寸。
        /// </summary>
        private List<string> BuildRequiredControlLabels(IReadOnlyList<string> actualColumns, out string error)
        {
            error = string.Empty;
            var labels = new List<string>
            {
                // 自定义轴承类型下拉控件（显示标签为“自定义轴承”，绑定字典键“轴承”）
                "自定义轴承",
                "轴承",
                // 所有核心待保存字段（当前类型页面不存在的控件在发现阶段自然无匹配项）
                "列数",
                "接触角",
                "节圆直径Dpw",
                "滚动体直径Dw",
                "滚子数Z",
                "滚子总长度L",
                "滚子倒角r",
                "基本额定动载荷Cr",
                "基本额定静载荷C0r",
                "bm系数",
            };

            int typeId = GetCurrentDraftTypeId();
            if (typeId == CTANBearing.DeepGrooveBallBearing || typeId == CTANBearing.AngularContactBallBearing)
            {
                labels.Add("轴承内径d");
                labels.Add("轴承外径D");
                labels.Add("轴承宽度B");
            }
            else if (typeId == CTANBearing.NeedleBearing)
            {
                labels.Add("轴承内径Fw");
                labels.Add("轴承外径Ew");
                labels.Add("轴承宽度Bc");
            }
            else if (typeId == CTANBearing.TaperedRollerBearing)
            {
                labels.Add("轴承内径d");
                labels.Add("轴承外径D");
                labels.Add("轴承宽度T");
            }

            foreach (CustomBearingFieldDefinition definition in CustomBearingDataContract.OptionalFields)
            {
                if (!CustomBearingDataContract.TryResolveAlias(
                        actualColumns,
                        definition.LogicalName,
                        definition.ColumnAliases,
                        out string column,
                        out error))
                {
                    return null;
                }
                if (string.IsNullOrEmpty(column))
                {
                    // 表缺列：只报告 LastUnsavedFields，不校验无关草稿。
                    continue;
                }
                if (_mode == "Revise" && _skipWriteOptionalKeys.Contains(definition.DictKey))
                {
                    // 已存在但原值为非数值文本，本次不覆盖该列。
                    continue;
                }
                labels.Add(definition.DictKey);
            }

            return labels.Distinct(StringComparer.Ordinal).ToList();
        }

        private int GetCurrentDraftTypeId()
        {
            try
            {
                if (_typeComboBox != null && _typeComboBox.SelectedValue != null)
                {
                    double selected = Convert.ToDouble(_typeComboBox.SelectedValue, CultureInfo.InvariantCulture);
                    if (CustomBearingDataContract.IsFinite(selected)
                        && selected == Math.Floor(selected)
                        && CustomBearingDataContract.TryMapTypeId((int)selected, out _))
                    {
                        return (int)selected;
                    }
                }
            }
            catch
            {
            }

            if (_dataDict.TryGetValue("轴承", out CTANDouble typeEntry) && typeEntry != null)
            {
                double dictType = typeEntry.Value;
                if (CustomBearingDataContract.IsFinite(dictType)
                    && dictType == Math.Floor(dictType)
                    && CustomBearingDataContract.TryMapTypeId((int)dictType, out _))
                {
                    return (int)dictType;
                }
            }
            return 0;
        }

        private bool TryCollectAndValidateInputs(
            out int typeId,
            out string typeName,
            out double inner,
            out double outer,
            out double width,
            out double rows,
            out double rollerCount,
            out double contactAngle,
            out double dpw,
            out double dw,
            out double bm,
            out double lTotal,
            out double chamfer,
            out double crNewton,
            out double c0rNewton,
            out double crKn,
            out double c0rKn,
            out string error)
        {
            typeId = 0;
            typeName = string.Empty;
            inner = outer = width = rows = rollerCount = 0.0;
            contactAngle = dpw = dw = bm = lTotal = chamfer = 0.0;
            crNewton = c0rNewton = crKn = c0rKn = 0.0;
            error = string.Empty;

            if (!_dataDict.TryGetValue("轴承", out CTANDouble typeEntry) || typeEntry == null)
            {
                error = "缺少轴承类型。";
                return false;
            }
            double rawType = typeEntry.Value;
            if (!CustomBearingDataContract.IsFinite(rawType)
                || rawType != Math.Floor(rawType)
                || !TypeIdToName.TryGetValue((int)rawType, out typeName))
            {
                error = "请选择有效的自定义轴承类型（深沟球轴承/滚针轴承/圆锥滚子轴承/角接触球轴承）。";
                return false;
            }
            typeId = (int)rawType;

            if (!TryGetDictValue("列数", out rows)
                || !TryGetDictValue("接触角", out contactAngle)
                || !TryGetDictValue("bm系数", out bm)
                || !TryGetDictValue(CustomBearingDataContract.RollerCountDictKey, out rollerCount)
                || !TryGetDictValue(CustomBearingDataContract.PitchDiameterDictKey, out dpw)
                || !TryGetDictValue(CustomBearingDataContract.BallDiameterDictKey, out dw)
                || !TryGetDictValue(CustomBearingDataContract.RollerLengthDictKey, out lTotal)
                || !TryGetDictValue(CustomBearingDataContract.RollerChamferDictKey, out chamfer)
                || !TryGetDictValue(CustomBearingDataContract.CrKey, out crNewton)
                || !TryGetDictValue(CustomBearingDataContract.C0rKey, out c0rNewton))
            {
                error = "自定义轴承参数字典缺少必需字段。";
                return false;
            }

            if (!TryGetDictValue(GetInnerDiaKey(typeId), out inner)
                || !TryGetDictValue(GetOuterDiaKey(typeId), out outer)
                || !TryGetDictValue(GetWidthKey(typeId), out width))
            {
                error = "自定义轴承参数字典缺少当前类型的尺寸字段。";
                return false;
            }

            if (!CustomBearingDataContract.TryValidateCoreValues(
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

            crKn = crNewton / 1000.0;
            c0rKn = c0rNewton / 1000.0;
            if (!CustomBearingDataContract.IsFinitePositive(crKn) || !CustomBearingDataContract.IsFinitePositive(c0rKn))
            {
                error = "基本额定动载荷Cr和基本额定静载荷C0r换算为 kN 后必须为有限正数。";
                return false;
            }
            return true;
        }

        private bool TryGetDictValue(string key, out double value)
        {
            value = 0.0;
            if (_dataDict.TryGetValue(key, out CTANDouble entry) && entry != null)
            {
                value = entry.Value;
                return true;
            }
            return false;
        }

        private List<string> ReadActualColumns(MySqlConnection connection, out string error)
        {
            error = string.Empty;
            var columns = new List<string>();
            try
            {
                string escapedTable = EscapeIdentifier(_tableName);
                using (var command = new MySqlCommand($"SHOW COLUMNS FROM `{escapedTable}`", connection))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        string name = reader.GetString(0);
                        if (!string.IsNullOrEmpty(name))
                        {
                            columns.Add(name);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                error = $"读取真实表“{_tableName}”列定义失败：" + ex.Message;
                return null;
            }
            if (columns.Count == 0)
            {
                error = $"真实表“{_tableName}”不存在或没有任何列。";
                return null;
            }
            return columns;
        }

        private static string EscapeIdentifier(string identifier)
        {
            return (identifier ?? string.Empty).Replace("`", "``");
        }

        private bool InsertRecord(MySqlConnection connection, List<KeyValuePair<string, object>> writeValues, out string error)
        {
            error = string.Empty;
            string columns = string.Join(", ", writeValues.Select(v => $"`{EscapeIdentifier(v.Key)}`"));
            string parameterNames = string.Join(", ", writeValues.Select((v, i) => $"@p{i}"));
            string sql = $"INSERT INTO `{EscapeIdentifier(_tableName)}` ({columns}) VALUES ({parameterNames})";

            using (MySqlTransaction transaction = connection.BeginTransaction())
            {
                try
                {
                    using (var command = new MySqlCommand(sql, connection, transaction))
                    {
                        for (int i = 0; i < writeValues.Count; i++)
                        {
                            command.Parameters.AddWithValue($"@p{i}", writeValues[i].Value ?? DBNull.Value);
                        }
                        int affected = command.ExecuteNonQuery();
                        if (affected != 1)
                        {
                            transaction.Rollback();
                            error = $"插入影响了 {affected} 行（非恰好 1 行），已回滚。";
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
            List<string> actualColumns,
            List<KeyValuePair<string, object>> writeValues,
            out string error)
        {
            error = string.Empty;
            var setClauses = new List<string>();
            var parameters = new List<MySqlParameter>();
            for (int i = 0; i < writeValues.Count; i++)
            {
                setClauses.Add($"`{EscapeIdentifier(writeValues[i].Key)}` = @p{i}");
                parameters.Add(new MySqlParameter($"@p{i}", writeValues[i].Value ?? DBNull.Value));
            }

            var actualColumnNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string column in actualColumns)
            {
                if (!actualColumnNames.ContainsKey(column))
                {
                    actualColumnNames[column] = column;
                }
            }

            var whereConditions = new List<string>();
            int whereIndex = 0;
            foreach (OriginalColumnValue original in _originalRow)
            {
                if (!actualColumnNames.TryGetValue(original.ColumnName, out string actualName))
                {
                    continue;
                }
                string escapedColumn = $"`{EscapeIdentifier(actualName)}`";
                if (original.IsNull)
                {
                    whereConditions.Add($"{escapedColumn} IS NULL");
                }
                else if (original.IsEmptyString)
                {
                    whereConditions.Add($"{escapedColumn} = ''");
                }
                else
                {
                    string parameterName = $"@w{whereIndex++}";
                    whereConditions.Add($"{escapedColumn} = {parameterName}");
                    parameters.Add(new MySqlParameter(parameterName, original.RawValue));
                }
            }

            if (whereConditions.Count == 0)
            {
                error = "无法根据原始行构建定位条件，已拒绝修改（避免多行修改）。";
                return false;
            }

            string sql = $"UPDATE `{EscapeIdentifier(_tableName)}` SET {string.Join(", ", setClauses)} WHERE {string.Join(" AND ", whereConditions)}";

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

        /// <summary>
        /// 同事务读取 SHOW WARNINGS：Warning/Error 视为失败并回滚；Note 正常忽略。
        /// </summary>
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
                    if (string.Equals(level?.Trim(), "Note", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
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

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }
    }
}
