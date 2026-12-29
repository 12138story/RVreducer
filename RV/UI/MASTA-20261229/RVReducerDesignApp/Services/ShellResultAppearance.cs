using System;
using System.Collections.Generic;
using System.Data;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace RVReducerDesignApp
{
    /// <summary>
    /// V4：在结果页宿主上显式给原有输出 DataGrid / 内层结果页签套用主题样式。
    /// 只改呈现 Style/列 ElementStyle/HeaderStyle，不替换 DataGrid、列、DataTable、绑定或数据。
    /// </summary>
    public static class ShellResultAppearance
    {
        private static readonly ConditionalWeakTable<DataGrid, object> sStyledGrids = new();
        private static readonly ConditionalWeakTable<TabControl, object> sStyledTabs = new();
        private static readonly ConditionalWeakTable<DataGridColumn, object> sUnitColumns = new();

        public static bool ApplyToTree(DependencyObject? root)
        {
            if (root == null)
                return false;
            var grids = new List<DataGrid>();
            var tabs = new List<TabControl>();
            var visited = new HashSet<DependencyObject>();
            Traverse(root, visited, grids, tabs);

            foreach (TabControl tab in tabs)
                ApplyTabControl(tab);
            foreach (DataGrid grid in grids)
                ApplyDataGrid(grid);
            return grids.Count > 0;
        }

        private static void ApplyTabControl(TabControl tab)
        {
            if (sStyledTabs.TryGetValue(tab, out _))
                return;
            if (Application.Current?.TryFindResource("ShellResultTabItemStyle") is Style itemStyle)
            {
                tab.ItemContainerStyle = itemStyle;
                foreach (object item in tab.Items)
                {
                    if (item is TabItem tabItem)
                        tabItem.Style = itemStyle;
                }
            }
            if (Application.Current?.TryFindResource("ShellResultTabControlStyle") is Style tabStyle)
                tab.Style = tabStyle;
            sStyledTabs.Add(tab, new object());
        }

        private static void ApplyDataGrid(DataGrid grid)
        {
            if (sStyledGrids.TryGetValue(grid, out _))
                return;
            if (Application.Current?.TryFindResource("ShellResultDataGridStyle") is Style gridStyle)
                grid.Style = gridStyle;

            // 明确保持自动行高 + 最小行高 32*scale，长标签仍可自动撑高，不覆盖原 IsReadOnly / ItemsSource / 列绑定。
            grid.RowHeight = double.NaN;
            // 用资源引用而非一次性 double 本地值，保证字号档/外观切换后 32*scale 动态更新。
            grid.SetResourceReference(DataGrid.MinRowHeightProperty, "ShellResultRowHeight");

            Style? labelCellStyle = Application.Current?.TryFindResource("ShellResultLabelCellStyle") as Style;
            Style? numericCellStyle = Application.Current?.TryFindResource("ShellResultNumericCellStyle") as Style;
            Style? labelHeaderStyle = Application.Current?.TryFindResource("ShellResultDataGridColumnHeaderStyle") as Style;
            Style? numericHeaderStyle = Application.Current?.TryFindResource("ShellResultDataGridNumericHeaderStyle") as Style;

            for (int i = 0; i < grid.Columns.Count; i++)
            {
                DataGridColumn column = grid.Columns[i];
                bool numeric = IsNumericColumn(grid, column, i);
                if (column is DataGridTextColumn textColumn)
                {
                    Style? cellStyle = numeric ? numericCellStyle : labelCellStyle;
                    if (cellStyle != null && !ReferenceEquals(textColumn.ElementStyle, cellStyle))
                        textColumn.ElementStyle = cellStyle;
                    if (IsUnitColumn(column))
                        WrapUnitColumnBinding(textColumn);
                }
                Style? headerStyle = numeric
                    ? ResolveNumericHeaderStyle(column, numericHeaderStyle)
                    : labelHeaderStyle;
                if (headerStyle != null && !ReferenceEquals(column.HeaderStyle, headerStyle))
                    column.HeaderStyle = headerStyle;
            }
            sStyledGrids.Add(grid, new object());
        }

        private static Style? ResolveNumericHeaderStyle(DataGridColumn column, Style? defaultStyle)
        {
            string header = column.Header?.ToString()?.Trim() ?? string.Empty;
            if (string.Equals(header, "太阳轮", StringComparison.Ordinal))
                return Application.Current?.TryFindResource("ShellResultSunNumericHeaderStyle") as Style ?? defaultStyle;
            if (string.Equals(header, "行星轮", StringComparison.Ordinal))
                return Application.Current?.TryFindResource("ShellResultPlanetNumericHeaderStyle") as Style ?? defaultStyle;
            return defaultStyle;
        }

        private static bool IsNumericColumn(DataGrid grid, DataGridColumn column, int index)
        {
            if (column is not DataGridTextColumn textColumn)
                return false;
            if (IsUnitColumn(column))
                return false;
            string? path = GetBindingPath(textColumn.Binding);
            if (!string.IsNullOrWhiteSpace(path))
            {
                object? source = grid.ItemsSource;
                if (source is DataView view && view.Table != null && view.Table.Columns.Contains(path))
                    return IsNumericType(view.Table.Columns[path]!.DataType);
                if (source is DataTable table && table.Columns.Contains(path))
                    return IsNumericType(table.Columns[path]!.DataType);
            }
            // CTANDataTable 标准结果表固定前 2 列为文本名称/单位，其余为数值列。
            return index >= 2;
        }

        private static bool IsUnitColumn(DataGridColumn column)
        {
            if (column is not DataGridTextColumn textColumn)
                return false;
            string header = textColumn.Header?.ToString()?.Trim() ?? string.Empty;
            if (string.Equals(header, "单位", StringComparison.Ordinal))
                return true;
            return string.Equals(GetBindingPath(textColumn.Binding)?.Trim(), "单位", StringComparison.Ordinal);
        }

        private static string? GetBindingPath(BindingBase? bindingBase)
        {
            if (bindingBase is Binding binding)
                return binding.Path?.Path;
            if (bindingBase is MultiBinding multiBinding
                && multiBinding.Bindings.Count > 0
                && multiBinding.Bindings[0] is Binding firstBinding)
            {
                return firstBinding.Path?.Path;
            }
            return null;
        }

        private static void WrapUnitColumnBinding(DataGridTextColumn textColumn)
        {
            if (sUnitColumns.TryGetValue(textColumn, out _))
                return;
            // 只在原单位列 Binding 上包一层 OneWay MultiBinding，保留原列/原 DataGrid/DataTable。
            if (textColumn.Binding is Binding originalBinding)
                textColumn.Binding = ShellUnitDisplay.CreateBinding(originalBinding);
            sUnitColumns.Add(textColumn, new object());
        }

        private static bool IsNumericType(Type? type)
        {
            if (type == null)
                return false;
            return type == typeof(double)
                || type == typeof(float)
                || type == typeof(decimal)
                || type == typeof(int)
                || type == typeof(long)
                || type == typeof(short);
        }

        private static void Traverse(
            DependencyObject node,
            HashSet<DependencyObject> visited,
            List<DataGrid> grids,
            List<TabControl> tabs)
        {
            if (!visited.Add(node))
                return;
            if (node is DataGrid dataGrid)
                grids.Add(dataGrid);
            if (node is TabControl tabControl)
            {
                tabs.Add(tabControl);
                foreach (object item in tabControl.Items)
                {
                    if (item is TabItem tabItem && tabItem.Content is DependencyObject tabContent)
                        Traverse(tabContent, visited, grids, tabs);
                }
            }
            if (node is ContentControl contentControl && contentControl.Content is DependencyObject content)
                Traverse(content, visited, grids, tabs);
            if (node is Page page && page.Content is DependencyObject pageContent)
                Traverse(pageContent, visited, grids, tabs);
            if (node is Decorator decorator && decorator.Child != null)
                Traverse(decorator.Child, visited, grids, tabs);
            if (node is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                    Traverse(child, visited, grids, tabs);
            }
            if (node is FrameworkElement || node is FrameworkContentElement)
            {
                foreach (object child in LogicalTreeHelper.GetChildren(node))
                {
                    if (child is DependencyObject dependencyChild)
                        Traverse(dependencyChild, visited, grids, tabs);
                }
            }
            if (node is Visual || node is Visual3D)
            {
                int visualCount = VisualTreeHelper.GetChildrenCount(node);
                for (int i = 0; i < visualCount; i++)
                {
                    DependencyObject visualChild = VisualTreeHelper.GetChild(node, i);
                    Traverse(visualChild, visited, grids, tabs);
                }
            }
        }
    }
}
