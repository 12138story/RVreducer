using MySql.Data.MySqlClient;
using NPOI.SS.UserModel;
using NPOI.XSSF.Streaming;
using RVReducerDesignApp;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using MessageBox = System.Windows.Forms.MessageBox;
using TextBox = System.Windows.Controls.TextBox;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace WPFBearings
{   
    public partial class BearingDataWindow : Window
    {
        private DatabaseHelper dbHelper;
        private string currentTableName;

        public bool IsReturnData = true;
        public CTANDict OutAssignDictPtr;

        private DataRowView selectedRow;
        private readonly List<string> _currentTableColumns = new List<string>();
        public string LastSelectionNotice { get; private set; } = string.Empty;
        public int mSelectBearingType;
        public bool IsBearingSelected = false;
        public double[] mSelectBearingData = new double[50];

        public static string Bname;
        public static string State;
        public static List<string> DataTrans = new List<string>();
        private CTANBearing? _configuredTarget;
        private bool _targetIsSlewing;
        private bool _targetDisallowsCustomTable;

        public static string ConnectionString =>
            Environment.GetEnvironmentVariable("RV_BEARING_DB")
            ?? string.Empty;

        // 当前显示的分组索引
        private int _currentGroupIndex = 0;
        // 定义多组数据表名称
        private List<List<string>> _tableGroups = new List<List<string>>
        {
            // 第1组：国标轴承
            new List<string>
            {
                "调心球轴承",
                "深沟球轴承",
                "滚针轴承",
                "圆锥滚子轴承单列",
                "角接触球轴承单列",
                "圆锥滚子轴承双列",
                "圆锥滚子轴承四列",
                "圆柱滚子轴承单列",
                "圆柱滚子轴承双列",
                "圆柱滚子轴承无外圈",
                "圆柱滚子轴承无内圈",
                "圆柱滚子轴承轧机用四列",
                "fag"
            },
            // 第2组：其他类轴承（根据你的实际数据表修改）
            new List<string>
            {
                "滚针轴承类型",
                "角接触球轴承类型",
                "圆锥滚子轴承类型",
            },
            //第三组：自定义轴承
            new List<string>
            {
                "自定义轴承",
            },
        };
        // 在构造函数或 Window_Loaded 中调用初始化
        private void InitializeTableGroups()
        {
            LoadGroup(_currentGroupIndex);
        }
        // 加载指定分组的数据表到 ListBox
        private void LoadGroup(int groupIndex)
        {
            Wlistbox.Items.Clear();
            foreach (var tableName in _tableGroups[groupIndex])
            {
                if (!IsTableAllowedByTarget(tableName))
                    continue;
                Wlistbox.Items.Add(new ListBoxItem { Content = tableName });
            }
        }
        /// <summary>
        /// 绑定本次数据库选用/回填的目标轴承，使对话框按目标轴承限制可选类型与数据表：
        /// 摆线轮滚针支承仅允许滚针轴承表；已装配普通支承禁用自定义轴承表回填。
        /// </summary>
        public void ConfigureTarget(CTANBearing bearing)
        {
            _configuredTarget = bearing;
            RefreshTargetConstraints();
        }

        private CTANBearing? ResolveCompatibilityTarget()
        {
            CTANBearing? target = _configuredTarget;
            if (OutAssignDictPtr != null)
            {
                bool sameTargetDictionary = target != null
                    && (ReferenceEquals(target.mDataStorageDict, OutAssignDictPtr)
                        || ShaftBearingCompatibility.IsSlewingDictionary(OutAssignDictPtr));
                if (!sameTargetDictionary)
                {
                    target = ShaftBearingCompatibility.FindBearingByDictionary(OutAssignDictPtr) ?? target;
                }
            }
            return target;
        }

        private void RefreshTargetConstraints()
        {
            CTANBearing? target = ResolveCompatibilityTarget();
            _targetIsSlewing = target != null && ShaftBearingCompatibility.IsSlewingBearing(target);
            _targetDisallowsCustomTable = target != null
                && !_targetIsSlewing
                && ShaftBearingCompatibility.IsAssembledOnShaft(target);

            if (RbGroup2 != null)
                RbGroup2.IsEnabled = !_targetIsSlewing;
            if (RbGroup3 != null)
                RbGroup3.IsEnabled = !(_targetIsSlewing || _targetDisallowsCustomTable);

            if (_targetIsSlewing || (_targetDisallowsCustomTable && _currentGroupIndex == 2))
            {
                _currentGroupIndex = 0;
                if (RbGroup1 != null && RbGroup1.IsChecked != true)
                    RbGroup1.IsChecked = true;
            }

            if (Wlistbox != null)
            {
                Wlistbox.SelectedItem = null;
                currentTableName = null;
                ClearDisplayedRows();
                _currentTableColumns.Clear();
                LoadGroup(_currentGroupIndex);
            }
            if (target != null)
                ShaftBearingCompatibility.EnsureTypeChangeGuard(target);
        }

        private bool IsTableAllowedByTarget(string displayTableName)
        {
            if (_targetIsSlewing)
                return string.Equals(displayTableName, "滚针轴承", StringComparison.Ordinal);
            if (_targetDisallowsCustomTable
                && string.Equals(displayTableName, "自定义轴承", StringComparison.Ordinal))
            {
                return false;
            }
            return true;
        }

        // 单选按钮的选中事件 (替换了原来的 SwitchGroup_Click)
        private void RbGroup_Checked(object sender, RoutedEventArgs e)
        {
            // 防止在窗体初始化阶段事件意外触发
            if (!this.IsLoaded) return;

            int requestedGroup = _currentGroupIndex;
            if (sender == RbGroup1)
            {
                requestedGroup = 0;
            }
            else if (sender == RbGroup2)
            {
                requestedGroup = 1;
            }
            else if (sender == RbGroup3)
            {
                requestedGroup = 2;
            }
            if (_targetIsSlewing && requestedGroup != 0)
            {
                if (RbGroup1 != null)
                    RbGroup1.IsChecked = true;
                return;
            }
            if (_targetDisallowsCustomTable && requestedGroup == 2)
            {
                if (RbGroup1 != null)
                    RbGroup1.IsChecked = true;
                return;
            }
            _currentGroupIndex = requestedGroup;
            // 切换分组时清空当前表与旧行/选中状态，避免静态 Bname 遗留导致写错表。
            currentTableName = null;
            ClearDisplayedRows();
            _currentTableColumns.Clear();
            LoadGroup(_currentGroupIndex);
        }
        public BearingDataWindow()
        {
            InitializeComponent();
            InitializeTableGroups();
            // 历史连接串已移除；连接串请通过环境变量 RV_BEARING_DB 配置，发布快照不内置数据库口令。
            dbHelper = new DatabaseHelper(ConnectionString);//连接数据库

            //EventManager.RegisterClassHandler(typeof(TextBox), TextBox.TextChangedEvent, new RoutedEventHandler(this.UpdateTable));//监听所有TextBox的内容发生改变的事件（潜在问题并非是Wselectgrid控件内的，而是该窗口下的所有TextBox）
            // 不再使用 RegisterClassHandler（会影响整个应用的所有 TextBox，并且难以取消）
            // 改为仅订阅本窗口相关的 TextBox 的 TextChanged 事件
            // 使用 lambda 转发以匹配 UpdateTable(object, RoutedEventArgs)
            Wmininnerdiameter.TextChanged += (s, e) => UpdateTable(s, e);
            Wmaxinnerdiameter.TextChanged += (s, e) => UpdateTable(s, e);
            Wminoutsidediameter.TextChanged += (s, e) => UpdateTable(s, e);
            Wmaxoutsidediameter.TextChanged += (s, e) => UpdateTable(s, e);
            Wmindynamicloads.TextChanged += (s, e) => UpdateTable(s, e);
            Wmaxdynamicloads.TextChanged += (s, e) => UpdateTable(s, e);
            //Pdrawbeams.Navigate(new GirderPage()); //默认加载GiderPage，即梁绘制界面
        }
        private Dictionary<string, string> tableMapping = new Dictionary<string, string>
        {
            {"调心球轴承", "selfAligningBallBearings"},
            {"深沟球轴承", "deepgrooveball"},
            {"滚针轴承", "needlebearing"},
            {"圆锥滚子轴承单列", "taperedrollerbearingsinsinglerows"},
            {"圆锥滚子轴承双列", "taperedRollerBearingsInDoubleRows"},
            {"圆锥滚子轴承四列", "taperedRollerBearingsInFourRows"},
            {"圆柱滚子轴承单列", "cylindricalRollerBearingsInSingleRows"},
            {"圆柱滚子轴承双列", "cylindricalRollerBearingsInDoubleRows"},
            {"圆柱滚子轴承无外圈", "cylindricalRollerBearingsWithoutOuterRings"},
            {"圆柱滚子轴承无内圈", "cylindricalRollerBearingsWithoutInnerRings"},
            {"圆柱滚子轴承轧机用四列", "cylindricalRollerBearingsRollingMillWithFourRows"},
            {"fag", "_fag2012"},

            {"滚针轴承类型", "needlerollerbearingtype"},
            {"角接触球轴承单列", "angularcontactballbearingsingle"},
            {"角接触球轴承类型", "angularcontactballbearingtype"},
            {"圆锥滚子轴承类型", "taperrollerbearingtype"},

            {"自定义轴承", "custombearing"},
        };

        private void ClearDisplayedRows()
        {
            selectedRow = null;
            IsBearingSelected = false;
            Array.Clear(mSelectBearingData, 0, mSelectBearingData.Length);
            if (Wdatalist != null)
            {
                Wdatalist.SelectedItem = null;
                Wdatalist.ItemsSource = null;
            }
        }

        private void ApplyQueryResult(DataTable dataTable)
        {
            _currentTableColumns.Clear();
            if (dataTable != null)
            {
                foreach (DataColumn column in dataTable.Columns)
                {
                    _currentTableColumns.Add(column.ColumnName);
                }
            }
            selectedRow = null;
            Wdatalist.SelectedItem = null;
            Wdatalist.ItemsSource = dataTable?.DefaultView;
        }

        private bool LoadData(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(currentTableName))
                {
                    // 没有选择表名，直接返回
                    ClearDisplayedRows();
                    _currentTableColumns.Clear();
                    return false;
                }

                string query = $"SELECT * FROM `{currentTableName}`";
                DataTable dataTable = dbHelper.GetDataTable(query);
                ApplyQueryResult(dataTable);
                return true;
            }
            catch (Exception ex)
            {
                ClearDisplayedRows();
                _currentTableColumns.Clear();
                MessageBox.Show("错误：查询数据表失败（旧结果已清空，不保留旧表冒充成功）：" + ex.Message);
                return false;
            }
        }
        private void SelectTable(object sender, SelectionChangedEventArgs e)
        {
            ListBoxItem selectedItem = (ListBoxItem)Wlistbox.SelectedItem;
            if (selectedItem == null)
            {
                currentTableName = null;
                ClearDisplayedRows();
                _currentTableColumns.Clear();
                return;
            }

            string selectedText = selectedItem.Content.ToString();// 获取选中的中文名称
            if (tableMapping.ContainsKey(selectedText))// 检查字典中是否有对应的键
            {
                if (!IsTableAllowedByTarget(selectedText))
                {
                    currentTableName = null;
                    ClearDisplayedRows();
                    _currentTableColumns.Clear();
                    Wlistbox.SelectedItem = null;
                    MessageBox.Show(
                        _targetIsSlewing
                            ? "摆线轮滚针轴承固定为滚针轴承（1002），数据库只接受“滚针轴承”表。"
                            : "该支承已装配到轴上，不能从“自定义轴承”表回填；请先卸下支承（保留参数）后再回填自定义轴承。",
                        "当前表不可用",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                // 切表先清旧行/选中状态/旧列信息，再加载新表。
                ClearDisplayedRows();
                _currentTableColumns.Clear();
                currentTableName = tableMapping[selectedText]; // 获取对应的英文表名
                Bname = currentTableName;
                if (!LoadData(sender, e))
                {
                    return;
                }
                if (Woutsidediameter.IsChecked == true || Winnerdiameter.IsChecked == true || Wdynamicloads.IsChecked == true)
                {
                    UpdateTable(sender, e); // 已加载真实 DataTable 列集合后再按筛选刷新
                }
            }
            else
            {
                MessageBox.Show("错误：未找到匹配的表名！");
            }
        }

        /// <summary>
        /// 通过输入参数范围更新表格
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void UpdateTable(object sender, RoutedEventArgs e)
        {
            // 先做保护检查：窗口未加载、没有选择表名或 dbHelper 为 null 时直接返回
            if (!this.IsLoaded || string.IsNullOrEmpty(currentTableName) || dbHelper == null)
            {
                return;
            }
            if (!TryBuildFilterClause(out string filterClause, out string filterError))
            {
                // 校验/列名错误时清掉旧行与选中状态，不能用旧表或旧结果冒充筛选成功。
                ClearDisplayedRows();
                MessageBox.Show(filterError, "筛选条件无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string query = $"SELECT * FROM `{currentTableName}` WHERE 1=1";
            query += filterClause;
            try
            {
                DataTable dataTable = dbHelper.GetDataTable(query);
                ApplyQueryResult(dataTable);
            }
            catch (Exception ex)
            {
                ClearDisplayedRows();
                MessageBox.Show("错误：筛选查询失败（旧结果已清空，不保留旧表冒充新查询成功）：" + ex.Message);
            }
        }
        // 确认按钮点击事件
        private void Wdrawbeams_Click(object sender, RoutedEventArgs e)
        {
            selectedRow = Wdatalist.SelectedItem as DataRowView;
            if (selectedRow == null)
            {
                MessageBox.Show("请选择一行数据后再点击确定。");
                return;
            }

            if (OutAssignDictPtr == null)
            {
                this.DialogResult = true;
                this.Close();
                return;
            }

            try
            {
                LastSelectionNotice = string.Empty;
                if (!TryApplySelectedRow(selectedRow, out string error))
                {
                    MessageBox.Show(error, "无法选用轴承", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!string.IsNullOrEmpty(LastSelectionNotice))
                {
                    MessageBox.Show(LastSelectionNotice, "部分新增/修正字段未提供", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }

                this.DialogResult = true;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("回填轴承参数失败：" + ex.Message, "无法选用轴承", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>
        /// 标准轴承（1001~1004）选用回填：按当前表名解析类型，走共享合同原子校验与写入。
        /// 其它表（含未支持表/自定义表）明确拒绝，不写任何字段。
        /// </summary>
        internal bool TryApplySelectedRow(DataRowView selectedRow, out string error)
        {
            error = string.Empty;
            if (selectedRow == null)
            {
                error = "请选择一行数据后再点击确定。";
                return false;
            }
            CTANDict target = OutAssignDictPtr;
            if (target == null)
            {
                error = "目标轴承参数未绑定，无法回填。";
                return false;
            }

            // 只使用当前窗口实例选中的表，不使用其他窗口遗留的静态 Bname。
            string tableName = currentTableName;
            if (string.IsNullOrWhiteSpace(tableName))
            {
                error = "请先选择当前数据表后再选用/回填。";
                return false;
            }
            CTANBearing? compatibilityTarget = ResolveCompatibilityTarget();
            if (string.Equals(tableName, "custombearing", StringComparison.OrdinalIgnoreCase))
            {
                if (!ShaftBearingCompatibility.ValidateDatabaseBackfill(
                        compatibilityTarget,
                        tableName,
                        isCustomTable: true,
                        standardTypeCode: 0,
                        out string customCompatibilityError))
                {
                    error = customCompatibilityError;
                    return false;
                }
                return TryApplyCustomRow(selectedRow, out error);
            }
            if (!BearingSelectionContract.TryResolveStandardTypeCode(tableName, out int typeCode))
            {
                error = compatibilityTarget != null
                    && ShaftBearingCompatibility.IsSlewingBearing(compatibilityTarget)
                    ? "摆线轮滚针轴承固定为滚针轴承（1002），数据库导入只接受滚针轴承表（needlebearing）；当前表不支持或不是滚针轴承表，未执行回填。"
                    : $"当前表“{tableName}”不支持轴承选用回填；仅支持深沟球、滚针、圆锥滚子单列、角接触球单列及自定义轴承表。";
                return false;
            }
            if (!ShaftBearingCompatibility.ValidateDatabaseBackfill(
                    compatibilityTarget,
                    tableName,
                    isCustomTable: false,
                    standardTypeCode: typeCode,
                    out string compatibilityError))
            {
                error = compatibilityError;
                return false;
            }
            if (!BearingSelectionContract.TryApplyStandardRow(selectedRow.Row, typeCode, target, out error))
            {
                return false;
            }
            mSelectBearingType = typeCode;
            IsBearingSelected = true;
            return true;
        }

        internal bool TryApplyStandardRow(DataRowView selectedRow, out string error)
        {
            return TryApplySelectedRow(selectedRow, out error);
        }

        /// <summary>
        /// 自定义轴承选用：全量解析校验通过后原子回填；旧列名别名兼容，缺失新增/修正列保留目标既有值。
        /// </summary>
        private bool TryApplyCustomRow(DataRowView row, out string error)
        {
            error = string.Empty;
            LastSelectionNotice = string.Empty;
            if (row == null)
            {
                error = "请选择一行数据后再点击确定。";
                return false;
            }
            if (OutAssignDictPtr == null)
            {
                error = "目标轴承参数未绑定，无法回填。";
                return false;
            }
            if (!CustomBearingDataContract.TryApplyCustomRowDetailed(
                    row.Row,
                    OutAssignDictPtr,
                    out error,
                    out IReadOnlyList<string> unavailableOptionalFields))
            {
                return false;
            }
            if (unavailableOptionalFields != null && unavailableOptionalFields.Count > 0)
            {
                LastSelectionNotice =
                    "已回填该表实际提供的字段。当前表未提供以下新增/修正字段列，已保留目标既有值、未伪造："
                    + string.Join("、", unavailableOptionalFields);
            }
            if (OutAssignDictPtr.TryGetValue("轴承", out CTANDouble typeEntry)
                && typeEntry != null
                && CustomBearingDataContract.IsFinite(typeEntry.Value))
            {
                mSelectBearingType = (int)typeEntry.Value;
            }
            IsBearingSelected = true;
            return true;
        }

        private string FindActualFilterColumn(IReadOnlyList<string> candidates)
        {
            if (_currentTableColumns.Count == 0)
            {
                return null;
            }
            foreach (string candidate in candidates)
            {
                string exact = _currentTableColumns.FirstOrDefault(
                    c => string.Equals(c, candidate, StringComparison.Ordinal));
                if (exact != null)
                {
                    return exact;
                }
            }
            foreach (string candidate in candidates)
            {
                string ignoreCase = _currentTableColumns.FirstOrDefault(
                    c => string.Equals(c, candidate, StringComparison.OrdinalIgnoreCase));
                if (ignoreCase != null)
                {
                    return ignoreCase;
                }
            }
            return null;
        }

        private bool TryResolveFilterColumn(string filterKind, out string column, out string error)
        {
            column = null;
            error = string.Empty;
            if (_currentTableColumns.Count == 0)
            {
                error = $"当前表“{currentTableName}”尚未加载真实列信息，无法执行{filterKind}筛选。";
                return false;
            }

            bool isCustom = string.Equals(currentTableName, "custombearing", StringComparison.OrdinalIgnoreCase);
            string[] candidates;
            if (filterKind == "内径")
            {
                candidates = isCustom
                    ? new[] { "内径", "d", "Fw", "FW" }
                    : new[] { "d", "内径", "Fw", "FW" };
            }
            else if (filterKind == "外径")
            {
                candidates = isCustom
                    ? new[] { "外径", "_D", "Ew", "EW" }
                    : new[] { "_D", "外径", "D", "Ew", "EW" };
            }
            else
            {
                candidates = new[] { "Cr" };
            }

            column = FindActualFilterColumn(candidates);
            if (string.IsNullOrEmpty(column))
            {
                error = $"当前表“{currentTableName}”没有可用于{filterKind}筛选的实际列"
                    + $"（已检查候选列：{string.Join("/", candidates)}；实际列：{string.Join("、", _currentTableColumns)}），不能编造列，已取消筛选。";
                return false;
            }
            return true;
        }

        private static bool TryReadFilterBound(TextBox box, string label, out double? value, out string error)
        {
            value = null;
            error = string.Empty;
            string text = box?.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }
            if (!double.TryParse(
                    text.Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double parsed)
                || !CustomBearingDataContract.IsFinite(parsed))
            {
                error = $"{label}必须为有限数字（当前输入：“{text}”）。";
                return false;
            }
            value = parsed;
            return true;
        }

        private bool TryBuildFilterClause(out string clause, out string error)
        {
            clause = string.Empty;
            error = string.Empty;
            var whereClause = new StringBuilder();

            if (Winnerdiameter.IsChecked == true)
            {
                if (!TryResolveFilterColumn("内径", out string innerColumn, out error))
                {
                    return false;
                }
                if (!TryReadFilterBound(Wmininnerdiameter, "内径下限", out double? innerMin, out error)
                    || !TryReadFilterBound(Wmaxinnerdiameter, "内径上限", out double? innerMax, out error))
                {
                    return false;
                }
                if (innerMin.HasValue && innerMax.HasValue && innerMin.Value > innerMax.Value)
                {
                    error = "内径区间的下限不能大于上限。";
                    return false;
                }
                if (innerMin.HasValue)
                {
                    whereClause.Append($" AND `{innerColumn}` >= {innerMin.Value.ToString("R", CultureInfo.InvariantCulture)}");
                }
                if (innerMax.HasValue)
                {
                    whereClause.Append($" AND `{innerColumn}` <= {innerMax.Value.ToString("R", CultureInfo.InvariantCulture)}");
                }
            }

            if (Woutsidediameter.IsChecked == true)
            {
                if (!TryResolveFilterColumn("外径", out string outerColumn, out error))
                {
                    return false;
                }
                if (!TryReadFilterBound(Wminoutsidediameter, "外径下限", out double? outerMin, out error)
                    || !TryReadFilterBound(Wmaxoutsidediameter, "外径上限", out double? outerMax, out error))
                {
                    return false;
                }
                if (outerMin.HasValue && outerMax.HasValue && outerMin.Value > outerMax.Value)
                {
                    error = "外径区间的下限不能大于上限。";
                    return false;
                }
                if (outerMin.HasValue)
                {
                    whereClause.Append($" AND `{outerColumn}` >= {outerMin.Value.ToString("R", CultureInfo.InvariantCulture)}");
                }
                if (outerMax.HasValue)
                {
                    whereClause.Append($" AND `{outerColumn}` <= {outerMax.Value.ToString("R", CultureInfo.InvariantCulture)}");
                }
            }

            if (Wdynamicloads.IsChecked == true)
            {
                if (!TryResolveFilterColumn("Cr", out string crColumn, out error))
                {
                    return false;
                }
                if (!TryReadFilterBound(Wmindynamicloads, "Cr下限", out double? crMin, out error)
                    || !TryReadFilterBound(Wmaxdynamicloads, "Cr上限", out double? crMax, out error))
                {
                    return false;
                }
                if (crMin.HasValue && crMax.HasValue && crMin.Value > crMax.Value)
                {
                    error = "Cr区间的下限不能大于上限。";
                    return false;
                }
                if (crMin.HasValue)
                {
                    whereClause.Append($" AND `{crColumn}` >= {crMin.Value.ToString("R", CultureInfo.InvariantCulture)}");
                }
                if (crMax.HasValue)
                {
                    whereClause.Append($" AND `{crColumn}` <= {crMax.Value.ToString("R", CultureInfo.InvariantCulture)}");
                }
            }

            clause = whereClause.ToString();
            return true;
        }
        //CheckBox的使用////////////////////////////////////////////////////////start 
        private void Woutsidediameter_checked(object sender, RoutedEventArgs e)
        {
            if (Wminoutsidediameter != null) Wminoutsidediameter.IsEnabled = true;
            if (Wmaxoutsidediameter != null) Wmaxoutsidediameter.IsEnabled = true;
            if (this.IsLoaded && !string.IsNullOrEmpty(currentTableName)) UpdateTable(sender, e);
        }
        private void Winnerdiameter_checked(object sender, RoutedEventArgs e)
        {
            if (Wmininnerdiameter != null) Wmininnerdiameter.IsEnabled = true;
            if (Wmaxinnerdiameter != null) Wmaxinnerdiameter.IsEnabled = true;
            if (this.IsLoaded && !string.IsNullOrEmpty(currentTableName)) UpdateTable(sender, e);
        }
        private void Wdynamicloads_checked(object sender, RoutedEventArgs e)
        {
            if (Wmindynamicloads != null) Wmindynamicloads.IsEnabled = true;
            if (Wmaxdynamicloads != null) Wmaxdynamicloads.IsEnabled = true;
            if (this.IsLoaded && !string.IsNullOrEmpty(currentTableName)) UpdateTable(sender, e);
        }
        private void Woutsidediameter_Unchecked(object sender, RoutedEventArgs e)
        {
            if (Wminoutsidediameter != null) Wminoutsidediameter.IsEnabled = false;
            if (Wmaxoutsidediameter != null) Wmaxoutsidediameter.IsEnabled = false;
            if (this.IsLoaded && !string.IsNullOrEmpty(currentTableName)) UpdateTable(sender, e);
        }
        private void Winnerdiameter_Unchecked(object sender, RoutedEventArgs e)
        {
            if (Wmininnerdiameter != null) Wmininnerdiameter.IsEnabled = false;
            if (Wmaxinnerdiameter != null) Wmaxinnerdiameter.IsEnabled = false;
            if (this.IsLoaded && !string.IsNullOrEmpty(currentTableName)) UpdateTable(sender, e);
        }
        private void Wdynamicloads_Unchecked(object sender, RoutedEventArgs e)
        {
            if (Wmindynamicloads != null) Wmindynamicloads.IsEnabled = false;
            if (Wmaxdynamicloads != null) Wmaxdynamicloads.IsEnabled = false;
            if (this.IsLoaded && !string.IsNullOrEmpty(currentTableName)) UpdateTable(sender, e);
        }
        //CheckBox的使用 ////////////////////////////////////////////////////////end
        //private void Wdrawbeams_Click(object sender, RoutedEventArgs e)
        //{
        //    CTANGirderPage girderPage = new CTANGirderPage();
        //    Pdrawbeams.Navigate(girderPage);
        //}
        /// <summary>
        /// 修改按钮
        /// </summary>
        private void Revise_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (Wdatalist.SelectedIndex < 0)
                {
                    MessageBox.Show("请先选择一行要修改的数据！");
                    return;
                }

                if (string.IsNullOrWhiteSpace(currentTableName))
                {
                    MessageBox.Show("请先从左侧列表选择当前表，再修改数据。");
                    return;
                }

                DataRowView selectedRow = (DataRowView)Wdatalist.Items[Wdatalist.SelectedIndex];
                string tableName = currentTableName;

                if (string.Equals(tableName, "custombearing", StringComparison.OrdinalIgnoreCase))
                {
                    // 自定义轴承：使用专用编辑窗口
                    var editWindow = new CustomBearingEditWindow("Revise", tableName, ConnectionString, selectedRow);
                    bool? result = editWindow.ShowDialog();
                    if (result == true)
                    {
                        UpdateTable(null, null);
                    }
                    return;
                }

                // 传入原始 DataRowView，由编辑窗口立即捕获列名/原始类型/NULL/空串/空格快照，
                // 不再把 DBNull 经 ToString 变成空串，也不依赖静态 Bname/State。
                Add_New addNewWindow = new Add_New(tableName, "Revise", selectedRow);
                bool? reviseResult = addNewWindow.ShowDialog();
                if (reviseResult == true)
                {
                    UpdateTable(null, null);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"修改数据错误: {ex.Message}");
            }
        }
        private void Add_Click(object sender, RoutedEventArgs e)
        {
            string tableName = currentTableName;
            if (string.IsNullOrWhiteSpace(tableName))
            {
                MessageBox.Show("请先从左侧列表选择当前表，再添加数据。");
                return;
            }
            if (string.Equals(tableName, "custombearing", StringComparison.OrdinalIgnoreCase))
            {
                // 自定义轴承：使用专用编辑窗口
                var editWindow = new CustomBearingEditWindow("Add", tableName, ConnectionString);
                bool? result = editWindow.ShowDialog();
                if (result == true)
                {
                    UpdateTable(null, null);
                }
            }
            else
            {
                Add_New addNewWindow = new Add_New(tableName, "Add");
                bool? result = addNewWindow.ShowDialog();
                if (result == true)
                {
                    UpdateTable(null, null);
                }
            }
        }
        /// <summary>
        /// 删除按钮
        /// </summary>
        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(currentTableName))
                {
                    MessageBox.Show("请先从左侧列表选择当前表，再删除数据。");
                    return;
                }
                DataRowView selectedRow = Wdatalist.SelectedItem as DataRowView;
                if (selectedRow == null && Wdatalist.SelectedIndex >= 0 && Wdatalist.SelectedIndex < Wdatalist.Items.Count)
                {
                    selectedRow = Wdatalist.Items[Wdatalist.SelectedIndex] as DataRowView;
                }
                if (selectedRow == null)
                {
                    MessageBox.Show("请先选择一行要删除的数据！");
                    return;
                }

                MessageBoxResult confirmResult = (MessageBoxResult)MessageBox.Show("确定要删除选中的这条数据吗？\n此操作无法恢复。", "确认删除", (MessageBoxButtons)MessageBoxButton.YesNo, (MessageBoxIcon)MessageBoxImage.Warning);
                if (confirmResult != MessageBoxResult.Yes)
                {
                    return;
                }

                if (!TryDeleteSelectedRow(selectedRow, out string deleteError))
                {
                    // 失败时不清空/不重新加载当前行，保留旧选择与旧数据。
                    MessageBox.Show("删除数据失败：" + deleteError, "删除失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                MessageBox.Show("数据删除成功！");
                UpdateTable(null, null);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"删除数据错误: {ex.Message}");
            }
        }

        /// <summary>
        /// 按当前窗口实例已加载的真实表与选中行执行删除（无弹窗、事务、恰好 1 行才提交）。
        /// 参数保留原始类型/NULL/空串/前后空格，不 Trim 字符串，也不使用旧静态 Bname。
        /// </summary>
        internal bool TryDeleteSelectedRow(DataRowView selectedRow, out string error)
        {
            error = string.Empty;
            try
            {
                string deleteTableName = currentTableName;
                if (string.IsNullOrWhiteSpace(deleteTableName))
                {
                    error = "请先从左侧列表选择当前表，再删除数据。";
                    return false;
                }
                if (selectedRow == null || selectedRow.Row == null || selectedRow.Row.Table == null)
                {
                    error = "请先选择一行要删除的数据！";
                    return false;
                }
                if (selectedRow.Row.RowState == DataRowState.Deleted || selectedRow.Row.RowState == DataRowState.Detached)
                {
                    error = "选中的行已失效，无法删除。";
                    return false;
                }
                if (_currentTableColumns.Count == 0)
                {
                    error = $"当前表“{deleteTableName}”尚未加载真实列信息，无法删除。";
                    return false;
                }

                DataRow row = selectedRow.Row;
                DataTable table = row.Table;
                if (table.Columns.Count == 0 || table.Columns.Count != _currentTableColumns.Count)
                {
                    error = $"选中行的列信息与当前已加载表“{deleteTableName}”不一致，已拒绝删除。";
                    return false;
                }

                var rowColumns = new Dictionary<string, DataColumn>(StringComparer.Ordinal);
                foreach (DataColumn column in table.Columns)
                {
                    rowColumns[column.ColumnName] = column;
                }

                var whereConditions = new List<string>();
                var cmdParams = new List<MySqlParameter>();
                for (int i = 0; i < _currentTableColumns.Count; i++)
                {
                    string loadedColumnName = _currentTableColumns[i];
                    if (!rowColumns.TryGetValue(loadedColumnName, out DataColumn rowColumn))
                    {
                        rowColumn = table.Columns.Cast<DataColumn>().FirstOrDefault(
                            c => string.Equals(c.ColumnName, loadedColumnName, StringComparison.OrdinalIgnoreCase));
                    }
                    if (rowColumn == null)
                    {
                        error = $"选中行缺少当前表“{deleteTableName}”的列“{loadedColumnName}”，已拒绝删除。";
                        return false;
                    }

                    object colValue;
                    try
                    {
                        colValue = row[rowColumn];
                    }
                    catch (Exception ex)
                    {
                        error = $"读取选中行列“{loadedColumnName}”失败：{ex.Message}";
                        return false;
                    }

                    string escapedColumn = $"`{EscapeIdentifier(loadedColumnName)}`";
                    if (colValue == null || colValue == DBNull.Value)
                    {
                        whereConditions.Add($"{escapedColumn} IS NULL");
                    }
                    else
                    {
                        // 参数化并保留原始类型/空串/前后空格，绝不 Trim 破坏精确匹配。
                        string paramName = $"@where{i}";
                        whereConditions.Add($"{escapedColumn} = {paramName}");
                        cmdParams.Add(new MySqlParameter(paramName, colValue));
                    }
                }

                if (whereConditions.Count == 0)
                {
                    error = "无法根据选中行构建删除条件，已拒绝删除。";
                    return false;
                }

                string deleteQuery = $"DELETE FROM `{EscapeIdentifier(deleteTableName)}` WHERE {string.Join(" AND ", whereConditions)}";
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

                    using (MySqlTransaction transaction = conn.BeginTransaction())
                    {
                        try
                        {
                            using (var cmd = new MySqlCommand(deleteQuery, conn, transaction))
                            {
                                cmd.Parameters.AddRange(cmdParams.ToArray());
                                int rowsAffected = cmd.ExecuteNonQuery();
                                if (rowsAffected != 1)
                                {
                                    transaction.Rollback();
                                    if (rowsAffected == 0)
                                    {
                                        error = "未找到与选中行完全匹配的记录（0 行受影响），已回滚，未删除任何数据。";
                                    }
                                    else
                                    {
                                        error = $"删除条件匹配了 {rowsAffected} 行（非唯一/多行），已回滚，未删除任何数据。";
                                    }
                                    return false;
                                }
                            }
                            transaction.Commit();
                            return true;
                        }
                        catch (Exception ex)
                        {
                            try { transaction.Rollback(); } catch { }
                            error = "删除失败（已回滚）：" + ex.Message;
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                error = "删除失败：" + ex.Message;
                return false;
            }
        }

        private static string EscapeIdentifier(string identifier)
        {
            return (identifier ?? string.Empty).Replace("`", "``");
        }
#region 导出方法
        private void Export_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(currentTableName))
            {
                MessageBox.Show("请先从左侧列表中选择一个轴承类型。");
                return;
            }

            if (!TryBuildFilterClause(out string filterClause, out string filterError))
            {
                MessageBox.Show(filterError, "筛选条件无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string query = $"SELECT * FROM `{currentTableName}` WHERE 1=1";
            query += filterClause;

            try
            {
                DataTable dataTable = dbHelper.GetDataTable(query);

                if (dataTable.Rows.Count == 0)
                {
                    MessageBox.Show("没有符合条件的数据可供导出。");
                    return;
                }

                SaveFileDialog saveFileDialog = new SaveFileDialog();
                saveFileDialog.Title = "导出数据";
                saveFileDialog.FileName = $"{currentTableName}_export_{DateTime.Now:yyyyMMddHHmmss}";
                saveFileDialog.Filter = "CSV 文件 (*.csv)|*.csv|TXT 文件 (*.txt)|*.txt|Excel 文件 (*.xlsx)|*.xlsx|JSON 文件 (*.json)|*.json|SQL 脚本 (*.sql)|*.sql|XML 文件 (*.xml)|*.xml|Markdown 表格 (*.md)|*.md|所有文件 (*.*)|*.*";
                saveFileDialog.DefaultExt = ".csv";

                if (saveFileDialog.ShowDialog() == true)
                {
                    string filePath = saveFileDialog.FileName;
                    string extension = Path.GetExtension(filePath).ToLower();

                    switch (extension)
                    {
                        case ".csv": ExportToCsv(dataTable, filePath); break;
                        case ".txt": ExportToTxt(dataTable, filePath); break;
                        case ".xlsx": ExportToExcel(dataTable, filePath); break;
                        case ".json": ExportToJson(dataTable, filePath); break;
                        case ".sql": ExportToSql(dataTable, filePath); break;
                        case ".xml": ExportToXml(dataTable, filePath); break;
                        case ".md": ExportToMarkdown(dataTable, filePath); break;
                        default: MessageBox.Show("不支持的文件格式。"); break;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出数据错误: {ex.Message}");
            }
        }

        private void ExportToCsv(DataTable dataTable, string filePath)
        {
            StringBuilder sb = new StringBuilder();
            IEnumerable<string> columnNames = dataTable.Columns.Cast<DataColumn>().Select(column => EscapeCsvField(column.ColumnName));
            sb.AppendLine(string.Join(",", columnNames));
            foreach (DataRow row in dataTable.Rows)
            {
                IEnumerable<string> fields = row.ItemArray.Select(field => EscapeCsvField(field.ToString()));
                sb.AppendLine(string.Join(",", fields));
            }
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
            MessageBox.Show($"CSV 文件已成功导出到:\n{filePath}");
        }

        private void ExportToTxt(DataTable dataTable, string filePath)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Join("\t", dataTable.Columns.Cast<DataColumn>().Select(col => col.ColumnName)));
            foreach (DataRow row in dataTable.Rows)
            {
                var fields = row.ItemArray.Select(field => field.ToString().Replace("\r\n", " ").Replace("\n", " "));
                sb.AppendLine(string.Join("\t", fields));
            }
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
            MessageBox.Show($"TXT 文件已成功导出到:\n{filePath}");
        }

        private void ExportToExcel(DataTable dataTable, string filePath)
        {
            using (IWorkbook workbook = new SXSSFWorkbook(100))
            {
                ISheet sheet = workbook.CreateSheet("数据");
                IRow headerRow = sheet.CreateRow(0);
                for (int i = 0; i < dataTable.Columns.Count; i++)
                {
                    headerRow.CreateCell(i).SetCellValue(dataTable.Columns[i].ColumnName);
                }
                for (int i = 0; i < dataTable.Rows.Count; i++)
                {
                    IRow dataRow = sheet.CreateRow(i + 1);
                    for (int j = 0; j < dataTable.Columns.Count; j++)
                    {
                        dataRow.CreateCell(j).SetCellValue(dataTable.Rows[i][j].ToString());
                    }
                }
                for (int i = 0; i < dataTable.Columns.Count; i++)
                {
                    sheet.SetColumnWidth(i, 20 * 256);
                }
                using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
                {
                    workbook.Write(fs);
                }
            }
            MessageBox.Show($"Excel 文件已成功导出到:\n{filePath}");
        }

        private void ExportToJson(DataTable dataTable, string filePath)
        {
            var data = dataTable.AsEnumerable().Select(row =>
                dataTable.Columns.Cast<DataColumn>().ToDictionary(col => col.ColumnName, col => row[col])
            ).ToList();
            string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(filePath, json, Encoding.UTF8);
            MessageBox.Show($"JSON 文件已成功导出到:\n{filePath}");
        }

        private void ExportToSql(DataTable dataTable, string filePath)
        {
            StringBuilder sqlBuilder = new StringBuilder();
            string tableName = Path.GetFileNameWithoutExtension(filePath);
            sqlBuilder.AppendLine($"-- SQL 导出脚本");
            sqlBuilder.AppendLine($"-- 生成时间: {DateTime.Now}");
            sqlBuilder.AppendLine($"-- 表名: {tableName}");
            sqlBuilder.AppendLine();
            sqlBuilder.AppendLine($"-- 创建表结构");
            sqlBuilder.AppendLine($"CREATE TABLE `{tableName}` (");
            for (int i = 0; i < dataTable.Columns.Count; i++)
            {
                DataColumn col = dataTable.Columns[i];
                string sqlType = MapDotNetTypeToSqlType(col.DataType);
                string columnDef = $"    `{col.ColumnName}` {sqlType}";
                if (i < dataTable.Columns.Count - 1) { columnDef += ","; }
                sqlBuilder.AppendLine(columnDef);
            }
            sqlBuilder.AppendLine(");");
            sqlBuilder.AppendLine();
            sqlBuilder.AppendLine($"-- 插入数据");
            string columnNames = string.Join(", ", dataTable.Columns.Cast<DataColumn>().Select(c => $"`{c.ColumnName}`"));
            foreach (DataRow row in dataTable.Rows)
            {
                var values = row.ItemArray.Select(value => FormatSqlValue(value));
                string valuesStr = string.Join(", ", values);
                sqlBuilder.AppendLine($"INSERT INTO `{tableName}` ({columnNames}) VALUES ({valuesStr});");
            }
            File.WriteAllText(filePath, sqlBuilder.ToString(), new UTF8Encoding(true));
            MessageBox.Show($"SQL 脚本已成功导出到:\n{filePath}");
        }

        private void ExportToXml(DataTable dataTable, string filePath)
        {
            if (string.IsNullOrEmpty(dataTable.TableName))
            {
                dataTable.TableName = !string.IsNullOrEmpty(currentTableName) ? currentTableName : "ExportData";
            }
            dataTable.WriteXml(filePath);
            MessageBox.Show($"XML 文件已成功导出到:\n{filePath}");
        }

        private void ExportToMarkdown(DataTable dataTable, string filePath)
        {
            StringBuilder mdBuilder = new StringBuilder();
            mdBuilder.AppendLine($"| {string.Join(" | ", dataTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName))} |");
            mdBuilder.AppendLine($"| {string.Join(" | ", dataTable.Columns.Cast<DataColumn>().Select(_ => "---"))} |");
            foreach (DataRow row in dataTable.Rows)
            {
                var values = row.ItemArray.Select(v => v.ToString().Replace("|", "\\|"));
                mdBuilder.AppendLine($"| {string.Join(" | ", values)} |");
            }
            File.WriteAllText(filePath, mdBuilder.ToString(), new UTF8Encoding(true));
            MessageBox.Show($"Markdown 表格已成功导出到:\n{filePath}");
        }

        private string MapDotNetTypeToSqlType(Type dotNetType)
        {
            if (dotNetType == typeof(string)) return "VARCHAR(255)";
            if (dotNetType == typeof(int) || dotNetType == typeof(long)) return "INT";
            if (dotNetType == typeof(decimal) || dotNetType == typeof(double) || dotNetType == typeof(float)) return "DECIMAL(18, 4)";
            if (dotNetType == typeof(DateTime)) return "DATETIME";
            if (dotNetType == typeof(bool)) return "TINYINT(1)";
            return "TEXT";
        }

        private string FormatSqlValue(object value)
        {
            if (value == DBNull.Value || value == null) return "NULL";
            if (value is string) return $"'{value.ToString().Replace("'", "''")}'";
            if (value is DateTime) return $"'{((DateTime)value).ToString("yyyy-MM-dd HH:mm:ss")}'";
            if (value is bool) return ((bool)value) ? "1" : "0";
            return value.ToString();
        }

        private string EscapeCsvField(string field)
        {
            if (field.Contains(",") || field.Contains("\"") || field.Contains("\r") || field.Contains("\n"))
            {
                return $"\"{field.Replace("\"", "\"\"")}\"";
            }
            return field;
        }
#endregion
    }
}
