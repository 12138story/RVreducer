using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace RVReducerDesignApp
{
    /// <summary>一个真实 CTANBasicContentPageObj 在浅层导航中的显示条目。只读引用真实对象与真实树节点，不复制、不改写数据标识。</summary>
    public sealed class ShellNavigationObject
    {
        public ShellNavigationObject(
            string moduleId,
            CTANBasicContentPageObj pageObject,
            TreeViewItem treeItem,
            string displayName,
            string? typeLabel = null)
        {
            ModuleId = moduleId;
            PageObject = pageObject;
            TreeItem = treeItem;
            DisplayName = displayName;
            TypeLabel = typeLabel ?? string.Empty;
        }

        public string ModuleId { get; }
        public CTANBasicContentPageObj PageObject { get; }
        public TreeViewItem TreeItem { get; }
        public string DisplayName { get; }
        public string TypeLabel { get; }

        /// <summary>读取原树节点标题作为搜索别名，仅用于显示/匹配，不写回。</summary>
        public string OriginalHeader => TreeItem.Header?.ToString() ?? string.Empty;
    }

    /// <summary>五个浅层导航模块之一；对象集合在每次打开模块/搜索前由真实对象树重建。</summary>
    public sealed class ShellNavigationModule
    {
        public ShellNavigationModule(string id, string title, string iconResourceKey, IReadOnlyList<ShellNavigationObject> objects)
        {
            Id = id;
            Title = title;
            IconResourceKey = iconResourceKey;
            Objects = objects;
        }

        public string Id { get; }
        public string Title { get; }
        public string IconResourceKey { get; }
        public IReadOnlyList<ShellNavigationObject> Objects { get; }

        public ShellNavigationObject? FindObject(CTANBasicContentPageObj? pageObject)
        {
            if (pageObject == null)
                return null;
            return Objects.FirstOrDefault(o => ReferenceEquals(o.PageObject, pageObject));
        }
    }

    /// <summary>
    /// 导航目录/显示名映射。
    /// 硬约束：只读取原树节点与对象引用；绝不写 mTreeViewItem.Header / Name / mDataKey / mID。
    /// A/B 等中性显示名全部在此独立映射，保存键继续由原对象 GetDataKey() 提供。
    /// </summary>
    public static class ShellNavigationCatalog
    {
        public const string ConditionsModuleId = "conditions";
        public const string GearModuleId = "gear";
        public const string CycloidModuleId = "cycloid";
        public const string ShaftModuleId = "shaft";
        public const string MainModuleId = "main";

        public static IReadOnlyList<ShellNavigationModule> BuildModules(CTANRVSet rvSet)
        {
            var modules = new List<ShellNavigationModule>
            {
                new ShellNavigationModule(
                    ConditionsModuleId,
                    "整机与工况",
                    "ShellIconGearboxGeometry",
                    BuildObjects(rvSet, ConditionsModuleId, rvSet.mTreeViewItem, includeChildren: false)),
                new ShellNavigationModule(
                    GearModuleId,
                    "渐开线齿轮副",
                    "ShellIconPairGeometry",
                    BuildObjects(rvSet, GearModuleId, rvSet.mInvGearPair.mTreeViewItem, includeChildren: true)),
                new ShellNavigationModule(
                    CycloidModuleId,
                    "摆线针轮副",
                    "ShellIconCycloidPairGeometry",
                    BuildObjects(rvSet, CycloidModuleId, rvSet.mCycloidGearPair.mTreeViewItem, includeChildren: true)),
                new ShellNavigationModule(
                    ShaftModuleId,
                    "曲轴系",
                    "ShellIconCrankshaftGeometry",
                    BuildObjects(rvSet, ShaftModuleId, rvSet.mCrankShaftSystem.mTreeViewItem, includeChildren: true)),
                new ShellNavigationModule(
                    MainModuleId,
                    "主轴与支承",
                    "ShellIconBearingGeometry",
                    BuildObjects(rvSet, MainModuleId, rvSet.mMainBearing.mTreeViewItem, includeChildren: true))
            };
            return modules;
        }

        private static IReadOnlyList<ShellNavigationObject> BuildObjects(
            CTANRVSet rvSet,
            string moduleId,
            TreeViewItem moduleRootTreeItem,
            bool includeChildren)
        {
            var result = new List<ShellNavigationObject>();
            var seen = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);
            CollectObjects(rvSet, moduleId, moduleRootTreeItem, includeChildren, result, seen);
            return result;
        }

        private static void CollectObjects(
            CTANRVSet rvSet,
            string moduleId,
            TreeViewItem treeItem,
            bool includeChildren,
            List<ShellNavigationObject> result,
            HashSet<CTANBasicContentPageObj> seen)
        {
            if (treeItem?.DataContext is CTANBasicContentPageObj pageObject && seen.Add(pageObject))
            {
                result.Add(new ShellNavigationObject(
                    moduleId,
                    pageObject,
                    treeItem,
                    GetDisplayName(rvSet, moduleId, pageObject),
                    GetObjectTypeLabel(moduleId, pageObject)));
            }

            if (!includeChildren)
                return;

            foreach (object child in treeItem.Items)
            {
                if (child is TreeViewItem childItem)
                    CollectObjects(rvSet, moduleId, childItem, includeChildren: true, result, seen);
            }
        }

        /// <summary>独立显示名映射：不写任何原对象/原树节点属性。</summary>
        public static string GetDisplayName(CTANRVSet rvSet, CTANBasicContentPageObj pageObject)
        {
            string moduleId = FindModuleId(rvSet, pageObject) ?? string.Empty;
            return GetDisplayName(rvSet, moduleId, pageObject);
        }

        public static string GetDisplayName(CTANRVSet rvSet, string moduleId, CTANBasicContentPageObj pageObject)
        {
            if (pageObject == null)
                return "未选择对象";

            if (moduleId == ConditionsModuleId && ReferenceEquals(pageObject, rvSet))
                return "整机总览";

            if (moduleId == GearModuleId)
            {
                var pair = rvSet.mInvGearPair;
                if (ReferenceEquals(pageObject, pair))
                    return "齿轮副总览";
                if (ReferenceEquals(pageObject, pair.mGears[0]))
                    return "太阳轮";
                if (ReferenceEquals(pageObject, pair.mGears[1]))
                    return "行星轮";
                if (ReferenceEquals(pageObject, pair.mTorque))
                    return "太阳轮载荷";
            }

            if (moduleId == CycloidModuleId)
            {
                var pair = rvSet.mCycloidGearPair;
                if (ReferenceEquals(pageObject, pair))
                    return "摆线针轮副总览";
                if (ReferenceEquals(pageObject, pair.mGear))
                    return "针轮";
                if (pair.mCycloidPinionList != null)
                {
                    for (int i = 0; i < pair.mCycloidPinionList.Length; i++)
                    {
                        if (ReferenceEquals(pageObject, pair.mCycloidPinionList[i]))
                            return i == 0 ? "摆线轮 A" : i == 1 ? "摆线轮 B" : "摆线轮 " + i;
                    }
                }
                if (pair.mSlewingBearingList != null)
                {
                    for (int i = 0; i < pair.mSlewingBearingList.Length; i++)
                    {
                        if (ReferenceEquals(pageObject, pair.mSlewingBearingList[i]))
                            return i == 0 ? "摆线轮 A 支承" : i == 1 ? "摆线轮 B 支承" : "摆线轮 " + i + " 支承";
                    }
                }
            }

            if (moduleId == ShaftModuleId)
            {
                var system = rvSet.mCrankShaftSystem;
                if (ReferenceEquals(pageObject, system))
                    return "曲轴系总览";
                if (ReferenceEquals(pageObject, system.mCrankShaft))
                    return "曲轴";
                return MapShaftDynamicDisplayName(pageObject);
            }

            if (moduleId == MainModuleId)
            {
                if (ReferenceEquals(pageObject, rvSet.mMainBearing))
                    return "主轴设计";
                if (pageObject is CTANBearing bearing)
                {
                    int side = CTANMainBearing.ResolveMainBearingSideIdentity(bearing);
                    if (side == CTANBearing.MainBearingSideLeft)
                        return CTANMainBearing.LeftMainBearingDisplayName;
                    if (side == CTANBearing.MainBearingSideRight)
                        return CTANMainBearing.RightMainBearingDisplayName;
                }
                return ReadOriginalHeader(pageObject);
            }

            return ReadOriginalHeader(pageObject);
        }

        private static string GetObjectTypeLabel(string moduleId, CTANBasicContentPageObj pageObject)
        {
            if (!string.Equals(moduleId, MainModuleId, StringComparison.Ordinal)
                || pageObject is not CTANBearing bearing
                || bearing.mDataStorageDict == null
                || !bearing.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? typeEntry)
                || typeEntry == null)
            {
                return string.Empty;
            }
            double raw = typeEntry.Value;
            if (double.IsNaN(raw) || double.IsInfinity(raw) || raw != Math.Truncate(raw)
                || raw < int.MinValue || raw > int.MaxValue)
                return string.Empty;
            return CTANMainBearing.GetMainBearingSideTypeDisplayName((int)raw);
        }

        private static string MapShaftDynamicDisplayName(CTANBasicContentPageObj pageObject)
        {
            string header = ReadOriginalHeader(pageObject);
            return header switch
            {
                "左侧摆线轮" => "曲轴系摆线轮 A",
                "右侧摆线轮" => "曲轴系摆线轮 B",
                "左侧摆线轮滚针轴承" => "曲轴系摆线轮 A 支承",
                "右侧摆线轮滚针轴承" => "曲轴系摆线轮 B 支承",
                _ => string.IsNullOrWhiteSpace(header) ? "未命名对象" : header
            };
        }

        /// <summary>只读原树节点 Header；任何显示映射都不得写回。</summary>
        private static string ReadOriginalHeader(CTANBasicContentPageObj pageObject)
        {
            return pageObject.mTreeViewItem?.Header?.ToString()
                ?? pageObject.GetDataKey()
                ?? "未命名对象";
        }

        public static string? FindModuleId(CTANRVSet rvSet, CTANBasicContentPageObj? pageObject)
        {
            if (pageObject == null)
                return null;
            if (ReferenceEquals(pageObject, rvSet))
                return ConditionsModuleId;
            if (IsObjectInTreeSubtree(rvSet.mInvGearPair.mTreeViewItem, pageObject))
                return GearModuleId;
            if (IsObjectInTreeSubtree(rvSet.mCycloidGearPair.mTreeViewItem, pageObject))
                return CycloidModuleId;
            if (IsObjectInTreeSubtree(rvSet.mCrankShaftSystem.mTreeViewItem, pageObject))
                return ShaftModuleId;
            if (IsObjectInTreeSubtree(rvSet.mMainBearing.mTreeViewItem, pageObject))
                return MainModuleId;
            return null;
        }

        public static bool IsObjectInTreeSubtree(TreeViewItem? treeItem, CTANBasicContentPageObj pageObject)
        {
            if (treeItem == null)
                return false;
            if (ReferenceEquals(treeItem.DataContext, pageObject))
                return true;
            foreach (object child in treeItem.Items)
            {
                if (child is TreeViewItem childItem && IsObjectInTreeSubtree(childItem, pageObject))
                    return true;
            }
            return false;
        }

        public static bool ExpandTreePath(TreeViewItem root, TreeViewItem target)
        {
            if (root == null || target == null)
                return false;
            if (ReferenceEquals(root, target))
            {
                root.IsExpanded = true;
                return true;
            }
            foreach (object child in root.Items)
            {
                if (child is TreeViewItem childItem && ExpandTreePath(childItem, target))
                {
                    root.IsExpanded = true;
                    return true;
                }
            }
            return false;
        }

        public static string GetIconResourceKey(string? moduleId)
        {
            return moduleId switch
            {
                ConditionsModuleId => "ShellIconGearboxGeometry",
                GearModuleId => "ShellIconPairGeometry",
                CycloidModuleId => "ShellIconCycloidPairGeometry",
                ShaftModuleId => "ShellIconCrankshaftGeometry",
                MainModuleId => "ShellIconBearingGeometry",
                _ => "ShellIconGearboxGeometry"
            };
        }

        /// <summary>
        /// 对象图标统一只读映射：真实类型优先（CTANBearing 含 CTANSlewingBearing，再次扭矩/摆线对象），
        /// 然后齿轮副太阳轮/行星轮名称映射，其余回退模块图标；不写任何对象状态。
        /// </summary>
        public static string GetObjectIconResourceKey(
            CTANBasicContentPageObj? pageObject,
            string? displayName,
            string? moduleId)
        {
            if (pageObject is CTANBearing)
                return "ShellIconBearingGeometry";
            if (pageObject is CTANTorque)
                return "ShellIconTorqueGeometry";
            if (pageObject is CTANCycloidGear)
                return "ShellIconPinwheelGeometry";
            if (pageObject is CTANCycloidPinion)
                return "ShellIconCycloidWheelGeometry";
            if (pageObject is CTANCycloidGearPair)
                return "ShellIconCycloidPairGeometry";

            string name = displayName ?? string.Empty;
            if (string.Equals(moduleId, GearModuleId, StringComparison.Ordinal))
            {
                if (name.Contains("载荷", StringComparison.Ordinal))
                    return "ShellIconTorqueGeometry";
                if (name.Contains("行星轮", StringComparison.Ordinal))
                    return "ShellIconPlanetGeometry";
                if (name.Contains("太阳轮", StringComparison.Ordinal))
                    return "ShellIconSunGeometry";
                return "ShellIconPairGeometry";
            }
            if (name.Contains("支承", StringComparison.Ordinal))
                return "ShellIconBearingGeometry";
            return GetIconResourceKey(moduleId);
        }
    }

    /// <summary>从当前对象真实输入页面控件树发现的参数条目（不是从网页模拟数据生成）。</summary>
    public sealed class ShellParameterEntry
    {
        public CTANBasicContentPageObj PageObject { get; init; } = null!;
        public FrameworkElement Control { get; init; } = null!;
        public string ObjectDisplayName { get; init; } = string.Empty;
        public string OwnerDisplayName { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;
        public string Unit { get; init; } = string.Empty;
        public string Category { get; init; } = string.Empty;
        public string TabHeader { get; init; } = string.Empty;
        // 发现时快照；面板打开参数说明时由真实输入控件的现有输入事件轻量更新，仅用于只读显示。
        public string ValueText { get; set; } = string.Empty;
    }

    /// <summary>遍历当前对象实际输入控件（标签、输入框/下拉框、分类），供搜索和真实控件定位使用。</summary>
    public static class ShellParameterDiscovery
    {
        private sealed class WalkContext
        {
            public string TabHeader { get; init; } = string.Empty;
            public string GroupHeader { get; init; } = string.Empty;
            public string ExpanderHeader { get; init; } = string.Empty;
        }

        private sealed class GridContext
        {
            public GridContext(CTANGridWithControl grid, string tabHeader, string groupHeader, string expanderHeader)
            {
                Grid = grid;
                TabHeader = tabHeader;
                GroupHeader = groupHeader;
                ExpanderHeader = expanderHeader;
            }

            public CTANGridWithControl Grid { get; }
            public string TabHeader { get; }
            public string GroupHeader { get; }
            public string ExpanderHeader { get; }
        }

        public static IReadOnlyList<ShellParameterEntry> Discover(
            CTANBasicContentPageObj? pageObject,
            string objectDisplayName)
        {
            var entries = new List<ShellParameterEntry>();
            if (pageObject == null)
                return entries;
            if (string.IsNullOrWhiteSpace(objectDisplayName))
                objectDisplayName = pageObject.GetDataKey();

            var grids = new List<GridContext>();
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            var seenGrids = new HashSet<CTANGridWithControl>(ReferenceEqualityComparer.Instance);
            CollectGrids(pageObject.mInputPageGrid, new WalkContext(), grids, visited, seenGrids);

            var seenControls = new HashSet<FrameworkElement>(ReferenceEqualityComparer.Instance);
            foreach (GridContext gridContext in grids)
            {
                CollectEntriesFromGrid(pageObject, objectDisplayName, gridContext, entries, seenControls);
            }
            return entries;
        }

        private static void CollectGrids(
            DependencyObject? node,
            WalkContext context,
            List<GridContext> grids,
            HashSet<DependencyObject> visited,
            HashSet<CTANGridWithControl> seenGrids)
        {
            if (node == null || !visited.Add(node))
                return;

            WalkContext next = context;
            if (node is TabItem tabItem)
            {
                next = new WalkContext
                {
                    TabHeader = tabItem.Header?.ToString() ?? string.Empty,
                    GroupHeader = context.GroupHeader,
                    ExpanderHeader = context.ExpanderHeader
                };
            }
            else if (node is Expander expander)
            {
                next = new WalkContext
                {
                    TabHeader = context.TabHeader,
                    GroupHeader = context.GroupHeader,
                    ExpanderHeader = expander.Header?.ToString() ?? string.Empty
                };
            }
            else if (node is GroupBox groupBox)
            {
                next = new WalkContext
                {
                    TabHeader = context.TabHeader,
                    GroupHeader = groupBox.Header?.ToString() ?? string.Empty,
                    ExpanderHeader = context.ExpanderHeader
                };
            }

            if (node is CTANGridWithControl grid && seenGrids.Add(grid))
                grids.Add(new GridContext(grid, next.TabHeader, next.GroupHeader, next.ExpanderHeader));

            foreach (DependencyObject child in GetLogicalChildren(node))
                CollectGrids(child, next, grids, visited, seenGrids);
        }

        internal static IEnumerable<DependencyObject> GetLogicalChildren(DependencyObject node)
        {
            if (node is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                    if (child is DependencyObject dependencyObject)
                        yield return dependencyObject;
                yield break;
            }
            if (node is Decorator decorator)
            {
                if (decorator.Child is DependencyObject child)
                    yield return child;
                yield break;
            }
            if (node is ContentControl contentControl)
            {
                if (contentControl.Content is DependencyObject content)
                    yield return content;
                yield break;
            }
            if (node is ItemsControl itemsControl)
            {
                foreach (object item in itemsControl.Items)
                    if (item is DependencyObject dependencyObject)
                        yield return dependencyObject;
                yield break;
            }
            foreach (object child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject dependencyObject)
                    yield return dependencyObject;
        }

        private static void CollectEntriesFromGrid(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            GridContext gridContext,
            List<ShellParameterEntry> entries,
            HashSet<FrameworkElement> seenControls)
        {
            CTANGridWithControl grid = gridContext.Grid;
            int rows = grid.mControlTable?.Length ?? 0;
            if (rows <= 0)
                return;
            int cols = grid.mControlTable![0]?.Length ?? 0;
            if (cols <= 0)
                return;

            string[] headerTexts = new string[cols];
            bool firstRowIsHeader = false;
            for (int col = 0; col < cols; col++)
                headerTexts[col] = GetCellDisplayText(grid, 0, col);
            if (rows > 0 && string.Equals(headerTexts.Length > 0 ? headerTexts[0].Trim() : string.Empty, "名称", StringComparison.Ordinal))
                firstRowIsHeader = true;

            string category = BuildCategoryLabel(gridContext);
            string tabHeader = gridContext.TabHeader ?? string.Empty;

            for (int row = firstRowIsHeader ? 1 : 0; row < rows; row++)
            {
                string label = GetCellDisplayText(grid, row, 0).Trim();
                if (string.IsNullOrWhiteSpace(label))
                    continue;

                for (int col = 1; col < cols; col++)
                {
                    object? cell = GetCellObject(grid, row, col);
                    FrameworkElement? control = cell as FrameworkElement;
                    bool isInputTextBox = control is TextBox textBox && !textBox.IsReadOnly;
                    bool isInputComboBox = control is ComboBox;
                    if (!isInputTextBox && !isInputComboBox)
                        continue;

                    string unit = col > 1 ? GetCellDisplayText(grid, row, 1).Trim() : string.Empty;
                    string ownerDisplay = GetOwnerDisplayName(headerTexts, col, objectDisplayName);
                    if (control != null
                        && ShellVisibleParameterRegistry.TryGetPresentedControl(
                            pageObject, control, out FrameworkElement? presentedControl, out string? ownerOverride)
                        && presentedControl != null)
                    {
                        control = presentedControl;
                        if (!string.IsNullOrWhiteSpace(ownerOverride))
                            ownerDisplay = ownerOverride;
                    }
                    if (control == null || !seenControls.Add(control))
                        continue;

                    string valueText = ReadControlValue(control);
                    entries.Add(new ShellParameterEntry
                    {
                        PageObject = pageObject,
                        Control = control,
                        ObjectDisplayName = objectDisplayName,
                        OwnerDisplayName = ownerDisplay,
                        Label = label,
                        Unit = unit,
                        Category = category,
                        TabHeader = tabHeader,
                        ValueText = valueText
                    });
                }
            }
        }

        private static string GetOwnerDisplayName(string[] headerTexts, int column, string objectDisplayName)
        {
            if (column >= 0 && column < headerTexts.Length)
            {
                string header = headerTexts[column].Trim();
                if (!string.IsNullOrWhiteSpace(header))
                {
                    bool generic =
                        string.Equals(header, "数值", StringComparison.Ordinal) ||
                        string.Equals(header, "值", StringComparison.Ordinal) ||
                        string.Equals(header, "参数", StringComparison.Ordinal);
                    if (!generic)
                        return header;
                }
            }
            return objectDisplayName;
        }

        private static string BuildCategoryLabel(GridContext context)
        {
            var parts = new List<string>();
            void AddPart(string? value)
            {
                string trimmed = (value ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(trimmed))
                    return;
                if (parts.Any(p => string.Equals(p, trimmed, StringComparison.Ordinal)))
                    return;
                parts.Add(trimmed);
            }
            AddPart(context.TabHeader);
            AddPart(context.ExpanderHeader);
            AddPart(context.GroupHeader);
            string result = parts.Count == 0 ? "参数输入" : string.Join(" / ", parts);
            // 显示层中性名：仅在搜索/定位提示中映射，不改原页面分类标题或保存键。
            return result
                .Replace("摆线轮0", "摆线轮 A")
                .Replace("摆线轮1", "摆线轮 B");
        }

        private static object? GetCellObject(CTANGridWithControl grid, int row, int col)
        {
            if (grid.mContentPanelTable != null
                && row >= 0 && row < grid.mContentPanelTable.Length
                && grid.mContentPanelTable[row] != null
                && col >= 0 && col < grid.mContentPanelTable[row].Length)
            {
                object? content = grid.mContentPanelTable[row][col]?.Content;
                if (content != null)
                    return content;
            }
            if (grid.mControlTable != null
                && row >= 0 && row < grid.mControlTable.Length
                && grid.mControlTable[row] != null
                && col >= 0 && col < grid.mControlTable[row].Length)
            {
                return grid.mControlTable[row][col]?.mObject;
            }
            return null;
        }

        private static string GetCellDisplayText(CTANGridWithControl grid, int row, int col)
        {
            object? cell = GetCellObject(grid, row, col);
            if (cell is DependencyObject dependencyObject)
            {
                string canonicalUnit = ShellUnitDisplay.GetCanonical(dependencyObject);
                if (!string.IsNullOrEmpty(canonicalUnit))
                    return canonicalUnit;
            }
            return cell switch
            {
                TextBox textBox => textBox.Text ?? string.Empty,
                TextBlock textBlock => textBlock.Text ?? string.Empty,
                _ => string.Empty
            };
        }

        public static string ReadControlValue(FrameworkElement control)
        {
            if (control is TextBox textBox)
            {
                string text = textBox.Text?.Trim() ?? string.Empty;
                return string.IsNullOrEmpty(text) ? "（空）" : text;
            }
            if (control is ComboBox comboBox)
            {
                object? selected = comboBox.SelectedItem;
                if (selected != null)
                {
                    if (selected is KeyValuePair<string, int> pair)
                        return pair.Key;
                    var keyProperty = selected.GetType().GetProperty("Key");
                    if (keyProperty != null)
                    {
                        object? key = keyProperty.GetValue(selected);
                        if (key != null)
                            return key.ToString() ?? string.Empty;
                    }
                    string? selectedText = selected.ToString();
                    if (!string.IsNullOrWhiteSpace(selectedText))
                        return selectedText;
                }
                string text = comboBox.Text?.Trim() ?? string.Empty;
                return string.IsNullOrEmpty(text) ? "（未选择）" : text;
            }
            return string.Empty;
        }
    }

    /// <summary>
    /// 侧栏紧凑参数页临时定位登记：仅登记当前这批实际显示的侧栏控件，
    /// 按准确页面对象与控件匹配，恢复侧栏时解除；不改变原页面归属检查。
    /// </summary>
    internal static class ShellSidebarParameterLocator
    {
        internal sealed class SidebarLocation
        {
            public SidebarLocation(
                CTANBasicContentPageObj pageObject,
                FrameworkElement control,
                FrameworkElement sidebarRoot,
                FrameworkElement? categoryPanel,
                RadioButton? categoryRadioButton,
                Expander? expander)
            {
                PageObject = pageObject;
                Control = control;
                SidebarRoot = sidebarRoot;
                CategoryPanel = categoryPanel;
                CategoryRadioButton = categoryRadioButton;
                Expander = expander;
            }

            public CTANBasicContentPageObj PageObject { get; }
            public FrameworkElement Control { get; }
            public FrameworkElement SidebarRoot { get; }
            public FrameworkElement? CategoryPanel { get; }
            public RadioButton? CategoryRadioButton { get; }
            public Expander? Expander { get; }
        }

        private static readonly ConditionalWeakTable<FrameworkElement, SidebarLocation> sLocations = new();

        internal static void Register(
            CTANBasicContentPageObj? pageObject,
            FrameworkElement? control,
            FrameworkElement? sidebarRoot,
            FrameworkElement? categoryPanel,
            RadioButton? categoryRadioButton,
            Expander? expander)
        {
            if (pageObject == null || control == null || sidebarRoot == null)
                return;
            sLocations.Remove(control);
            sLocations.Add(control, new SidebarLocation(
                pageObject,
                control,
                sidebarRoot,
                categoryPanel,
                categoryRadioButton,
                expander));
        }

        internal static void Unregister(FrameworkElement? control)
        {
            if (control == null)
                return;
            sLocations.Remove(control);
        }

        internal static bool TryGet(
            CTANBasicContentPageObj? pageObject,
            FrameworkElement? control,
            out SidebarLocation? location)
        {
            location = null;
            if (pageObject == null || control == null)
                return false;
            if (!sLocations.TryGetValue(control, out SidebarLocation? found) || found == null)
                return false;
            if (!ReferenceEquals(found.PageObject, pageObject) || !ReferenceEquals(found.Control, control))
                return false;
            location = found;
            return true;
        }
    }

    /// <summary>参数定位：切换真实对象/外层参数页签/内层分类页签，BringIntoView 实际控件并短暂高亮；找不到时明确返回失败原因。</summary>
    public static class ShellParameterLocator
    {
        public static bool TryLocate(
            CTANBasicContentPageObj pageObject,
            ShellParameterEntry entry,
            out string failureReason)
        {
            failureReason = string.Empty;
            if (pageObject == null || entry == null)
            {
                failureReason = "缺少目标对象或参数条目。";
                return false;
            }
            if (!ReferenceEquals(pageObject, entry.PageObject))
            {
                failureReason = "参数所属对象与当前目标对象不一致。";
                return false;
            }
            FrameworkElement control = entry.Control;
            if (control == null)
            {
                failureReason = "缺少实际输入控件。";
                return false;
            }

            if (ShellSidebarParameterLocator.TryGet(pageObject, control, out ShellSidebarParameterLocator.SidebarLocation? sidebarLocation)
                && sidebarLocation != null)
            {
                return TryLocateInSidebar(pageObject, control, sidebarLocation, out failureReason);
            }

            // 1) 按发现时记录的真实分类页签 Header 切换内层 TabControl；2) 展开折叠分类 Expander。
            SelectTabByHeader(pageObject.mInputPageGrid, entry.TabHeader);
            ExpandAncestorExpanders(control, pageObject.mInputPageGrid);

            // 布局后再实际滚动/聚焦/高亮；不可见则明确失败。
            pageObject.mInputPageGrid.UpdateLayout();
            SelectTabByHeader(pageObject.mInputPageGrid, entry.TabHeader);
            ExpandAncestorExpanders(control, pageObject.mInputPageGrid);
            pageObject.mInputPageGrid.UpdateLayout();
            control.BringIntoView();
            pageObject.mInputPageGrid.UpdateLayout();
            if (!IsInEitherTree(control, pageObject.mInputPageGrid) || !control.IsVisible)
            {
                failureReason = "实际输入控件已不在当前对象页面或当前不可见，未完成定位。";
                return false;
            }
            if (control.Focusable)
                control.Focus();
            if (control is TextBox textBox)
                textBox.SelectAll();
            ShellNavigationHighlighter.Flash(control);
            return true;
        }

        private static bool TryLocateInSidebar(
            CTANBasicContentPageObj pageObject,
            FrameworkElement control,
            ShellSidebarParameterLocator.SidebarLocation location,
            out string failureReason)
        {
            failureReason = string.Empty;
            FrameworkElement sidebarRoot = location.SidebarRoot;
            if (!ReferenceEquals(location.PageObject, pageObject)
                || !ReferenceEquals(location.Control, control)
                || !IsInEitherTree(control, sidebarRoot))
            {
                failureReason = "实际输入控件不在已登记的当前侧栏中，未完成定位。";
                return false;
            }

            RadioButton? radioButton = location.CategoryRadioButton;
            if (radioButton != null && radioButton.IsChecked != true)
                radioButton.IsChecked = true;
            if (location.CategoryPanel != null)
                location.CategoryPanel.Visibility = Visibility.Visible;
            if (location.Expander != null)
                location.Expander.IsExpanded = true;
            ExpandAncestorExpanders(control, sidebarRoot);
            sidebarRoot.UpdateLayout();

            if (radioButton != null && radioButton.IsChecked != true)
                radioButton.IsChecked = true;
            if (location.CategoryPanel != null)
                location.CategoryPanel.Visibility = Visibility.Visible;
            if (location.Expander != null)
                location.Expander.IsExpanded = true;
            ExpandAncestorExpanders(control, sidebarRoot);
            sidebarRoot.UpdateLayout();

            if (!sidebarRoot.IsVisible
                || !control.IsVisible
                || !IsInEitherTree(control, sidebarRoot)
                || (location.CategoryPanel != null && !IsInEitherTree(control, location.CategoryPanel))
                || (radioButton != null && radioButton.IsChecked != true))
            {
                failureReason = "实际侧栏输入控件不在当前正确可见侧栏或当前不可见，未完成定位。";
                return false;
            }

            control.BringIntoView();
            sidebarRoot.UpdateLayout();
            if (!control.IsVisible)
            {
                failureReason = "实际侧栏输入控件当前不可见，未完成定位。";
                return false;
            }
            if (control.Focusable)
                control.Focus();
            if (control is TextBox textBox)
                textBox.SelectAll();
            ShellNavigationHighlighter.Flash(control);
            return true;
        }

        private static void SelectTabByHeader(DependencyObject root, string? tabHeader)
        {
            if (string.IsNullOrWhiteSpace(tabHeader))
                return;
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            SelectTabByHeaderRecursive(root, tabHeader, visited);
        }

        private static bool SelectTabByHeaderRecursive(
            DependencyObject node,
            string tabHeader,
            HashSet<DependencyObject> visited)
        {
            if (!visited.Add(node))
                return false;
            if (node is TabControl tabControl)
            {
                foreach (object item in tabControl.Items)
                {
                    if (item is TabItem tabItem
                        && string.Equals(tabItem.Header?.ToString(), tabHeader, StringComparison.Ordinal))
                    {
                        if (!ReferenceEquals(tabControl.SelectedItem, tabItem))
                            tabControl.SelectedItem = tabItem;
                        return true;
                    }
                }
            }
            foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(node))
            {
                if (SelectTabByHeaderRecursive(child, tabHeader, visited))
                    return true;
            }
            return false;
        }

        private static void ExpandAncestorExpanders(DependencyObject node, DependencyObject root)
        {
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(node);
            while (queue.Count > 0)
            {
                DependencyObject current = queue.Dequeue();
                if (!visited.Add(current) || ReferenceEquals(current, root))
                    continue;
                if (current is Expander expander)
                    expander.IsExpanded = true;
                DependencyObject? logicalParent = LogicalTreeHelper.GetParent(current);
                if (logicalParent != null)
                    queue.Enqueue(logicalParent);
                if (current is Visual)
                {
                    DependencyObject? visualParent = VisualTreeHelper.GetParent(current);
                    if (visualParent != null)
                        queue.Enqueue(visualParent);
                }
            }
        }

        private static bool IsInEitherTree(DependencyObject node, DependencyObject root)
        {
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(node);
            while (queue.Count > 0)
            {
                DependencyObject current = queue.Dequeue();
                if (!visited.Add(current))
                    continue;
                if (ReferenceEquals(current, root))
                    return true;
                DependencyObject? logicalParent = LogicalTreeHelper.GetParent(current);
                if (logicalParent != null)
                    queue.Enqueue(logicalParent);
                if (current is Visual)
                {
                    DependencyObject? visualParent = VisualTreeHelper.GetParent(current);
                    if (visualParent != null)
                        queue.Enqueue(visualParent);
                }
            }
            return false;
        }
    }

    /// <summary>定位后短暂高亮实际输入控件（使用 Adorner，不修改旧控件绑定/资源）。</summary>
    public static class ShellNavigationHighlighter
    {
        public static void Flash(FrameworkElement target)
        {
            if (target == null)
                return;
            AdornerLayer? layer = AdornerLayer.GetAdornerLayer(target);
            if (layer == null)
                return;
            var adorner = new ShellHighlightAdorner(target);
            layer.Add(adorner);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                layer.Remove(adorner);
            };
            timer.Start();
        }

        private sealed class ShellHighlightAdorner : Adorner
        {
            private readonly Border mBorder;

            public ShellHighlightAdorner(UIElement adornedElement) : base(adornedElement)
            {
                IsHitTestVisible = false;
                mBorder = new Border
                {
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(4),
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = true,
                    Background = Brushes.Transparent
                };
                mBorder.SetResourceReference(Border.BorderBrushProperty, "ShellFocusBrush");
                AddVisualChild(mBorder);
            }

            protected override int VisualChildrenCount => 1;

            protected override Visual GetVisualChild(int index) => mBorder;

            protected override Size MeasureOverride(Size constraint)
            {
                mBorder.Measure(AdornedElement.RenderSize);
                return AdornedElement.RenderSize;
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                mBorder.Arrange(new Rect(finalSize));
                return finalSize;
            }
        }
    }
}
