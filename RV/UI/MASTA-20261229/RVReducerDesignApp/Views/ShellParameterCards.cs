using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// M2-A：仅对 CTANRVSet（整机）与 CTANMainBearing（主轴根对象）两个真实对象做显示层重排。
    /// 原输入控件实例（含 BindingExpression、ComboBox ItemsSource/SelectedValue 绑定和按钮事件）
    /// 直接移入分组卡片；原 CTANGridWithControl / mControlTable 保留在逻辑树中且仅收起，
    /// ShellParameterDiscovery 仍可发现并定位真实输入控件。不改数据对象、数据键、保存格式和领域逻辑。
    /// </summary>
    internal static class ShellParameterCards
    {
        private static readonly ConditionalWeakTable<CTANBasicContentPageObj, object> sInstalled = new();
        private static readonly ConditionalWeakTable<ComboBox, object> sCardComboBoxClickBridges = new();

        private static readonly SectionSpec[] RvSetSections =
        {
            new SectionSpec("01", "输出工况", new FieldSpec[]
            {
                new FieldSpec("减速器输出部件", "整机"),
                new FieldSpec("减速器输出力矩", "整机"),
                new FieldSpec("减速器输出转速", "整机")
            }),
            new SectionSpec("02", "传动齿数", new FieldSpec[]
            {
                new FieldSpec("太阳轮齿数", "太阳轮"),
                new FieldSpec("行星轮齿数", "行星轮"),
                new FieldSpec("摆线轮齿数", "摆线轮"),
                new FieldSpec("针轮齿数", "针轮")
            })
        };

        private static readonly SectionSpec[] MainBearingSections =
        {
            new SectionSpec("01", "载荷与力矩", new FieldSpec[]
            {
                new FieldSpec("Fx", "主轴"),
                new FieldSpec("Fy", "主轴"),
                new FieldSpec("Fz", "主轴"),
                new FieldSpec("Mx", "主轴"),
                new FieldSpec("My", "主轴"),
                new FieldSpec("Mz", "主轴")
            }),
            new SectionSpec("02", "位置与转速", new FieldSpec[]
            {
                new FieldSpec("作用点的Z轴坐标", "主轴"),
                new FieldSpec("轴承转速", "主轴")
            }),
            new SectionSpec("03", "设计约束与轴承", new FieldSpec[]
            {
                new FieldSpec("主轴许用弯曲正应力", "主轴"),
                new FieldSpec("主轴许用剪应力", "主轴"),
                new FieldSpec("轴承设计寿命", "主轴"),
                new FieldSpec("主轴承类型", "主轴")
            })
        };

        public static void Install(
            CTANRVSet? rvSet,
            CTANScrollPage? viewport,
            Action<ShellParameterEntry>? openParameterHelp)
        {
            if (rvSet == null || viewport == null || openParameterHelp == null)
                return;
            InstallPage(rvSet, rvSet, viewport, RvSetSections, openParameterHelp, includeMainBearingActionButton: false);
            if (rvSet.mMainBearing != null)
                InstallPage(rvSet.mMainBearing, rvSet, viewport, MainBearingSections, openParameterHelp, includeMainBearingActionButton: true);
        }

        private static void InstallPage(
            CTANBasicContentPageObj pageObject,
            CTANRVSet rvSet,
            CTANScrollPage viewport,
            SectionSpec[] sectionSpecs,
            Action<ShellParameterEntry> openParameterHelp,
            bool includeMainBearingActionButton)
        {
            if (sInstalled.TryGetValue(pageObject, out _))
                return;
            if (pageObject.mInputPageGrid == null || pageObject.mInputGridList == null || pageObject.mInputGridList.Length == 0)
                return;
            CTANGridWithControl? inputGrid = pageObject.mInputGridList[0];
            if (inputGrid == null || inputGrid.mControlTable == null || inputGrid.mGroupBox == null)
                return;

            if (includeMainBearingActionButton
                && pageObject is CTANMainBearing mainBearing
                && ShellMainBearingWorkspace.Install(mainBearing, rvSet, viewport, inputGrid, openParameterHelp))
            {
                // 主轴根页改用专用三步工作区；原输入网格/绑定/控件表与旧按钮网格保留在逻辑树中（仅收起）。
                pageObject.mInputPageGrid.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
                if (pageObject.mInputPageGrid.RowDefinitions.Count > 0)
                    pageObject.mInputPageGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
                sInstalled.Add(pageObject, new object());
                return;
            }

            List<SourceField> sourceFields = ReadSourceFields(inputGrid);
            if (sourceFields.Count == 0)
                return;

            string objectDisplayName = ShellNavigationCatalog.GetDisplayName(rvSet, pageObject);
            var byLabel = new Dictionary<string, SourceField>(StringComparer.Ordinal);
            foreach (SourceField field in sourceFields)
            {
                if (!string.IsNullOrWhiteSpace(field.Label) && !byLabel.ContainsKey(field.Label))
                    byLabel.Add(field.Label, field);
            }
            var used = new HashSet<SourceField>();

            var rootPanel = new StackPanel { Orientation = Orientation.Vertical };
            var contentBorder = new Border
            {
                Padding = new Thickness(16, 12, 16, 16),
                MaxWidth = 1230,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            contentBorder.Child = rootPanel;

            var rootBorder = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            rootBorder.SetResourceReference(Border.BackgroundProperty, "ShellWorkspaceBrush");
            // CTANScrollPage 的 HorizontalScrollBarVisibility=Auto 会以无限宽测量内容，
            // 导致仅靠 MaxWidth 会把卡片根撑到最大宽度而溢出可视区。这里直接以 MainWindow
            // 传入的真实 CTANScrollPage（mInputPage）为 Binding.Source，取它的视口尺寸，
            // 扣除 Frame 边框 2 DIP 后约束卡片根宽高；不依赖通用 ScrollViewer 祖先查找，
            // 也不全局改旧页横向滚动设置。
            var viewportInsetConverter = new ShellViewportInsetConverter(2.0);
            rootBorder.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ViewportWidth")
                {
                    Source = viewport,
                    Mode = BindingMode.OneWay,
                    Converter = viewportInsetConverter
                });
            // 仅用于让卡片页背景覆盖当前输入页滚动视口（避免浅色数据岛在深色主题下露出），不是数据绑定代理。
            rootBorder.SetBinding(
                FrameworkElement.MinHeightProperty,
                new Binding("ViewportHeight")
                {
                    Source = viewport,
                    Mode = BindingMode.OneWay,
                    Converter = viewportInsetConverter
                });
            rootBorder.Child = contentBorder;

            foreach (SectionSpec section in sectionSpecs)
            {
                var cards = new List<UIElement>();
                foreach (FieldSpec fieldSpec in section.Fields)
                {
                    if (!byLabel.TryGetValue(fieldSpec.Label, out SourceField? source) || source == null)
                        continue;
                    if (!used.Add(source))
                        continue;
                    cards.Add(BuildCard(pageObject, objectDisplayName, source, fieldSpec.ObjectTag, openParameterHelp));
                }
                if (cards.Count > 0)
                    rootPanel.Children.Add(BuildSection(section.Index, section.Title, cards));
            }

            // 兜底：若原对象未来新增字段而尚未加入分组，仍完整呈现到“其他参数”，不隐藏原输入。
            var remainingCards = new List<UIElement>();
            foreach (SourceField source in sourceFields)
            {
                if (used.Contains(source))
                    continue;
                used.Add(source);
                remainingCards.Add(BuildCard(pageObject, objectDisplayName, source, objectDisplayName, openParameterHelp));
            }
            if (remainingCards.Count > 0)
            {
                rootPanel.Children.Add(BuildSection(
                    (sectionSpecs.Length + 1).ToString("00"),
                    "其他参数",
                    remainingCards));
            }

            if (includeMainBearingActionButton
                && TryFindActionButtonGrid(pageObject, inputGrid, out CTANGridWithControl? buttonGrid, out CTANButton? actionButton))
            {
                DetachFromParent(actionButton!);
                if (buttonGrid != null)
                    buttonGrid.Visibility = Visibility.Collapsed;
                actionButton!.ClearValue(Control.ForegroundProperty);
                actionButton.ClearValue(Control.FontSizeProperty);
                if (Application.Current?.TryFindResource("ShellPrimaryButtonStyle") is Style primaryStyle)
                    actionButton.Style = primaryStyle;
                actionButton.HorizontalAlignment = HorizontalAlignment.Left;
                actionButton.Margin = new Thickness(0, 2, 0, 0);
                actionButton.Visibility = Visibility.Visible;
                var actionBar = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                actionBar.Children.Add(actionButton);
                rootPanel.Children.Add(actionBar);
            }

            // 源三列表仅收起，不从逻辑树移除；原 CTANGridWithControl 与其 mControlTable 继续供发现器使用。
            inputGrid.mGroupBox.Visibility = Visibility.Collapsed;
            pageObject.mInputPageGrid.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
            if (pageObject.mInputPageGrid.RowDefinitions.Count > 0)
                pageObject.mInputPageGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
            Grid.SetRow(rootBorder, 0);
            Grid.SetColumn(rootBorder, 0);
            pageObject.mInputPageGrid.Children.Add(rootBorder);
            sInstalled.Add(pageObject, new object());
        }

        private static List<SourceField> ReadSourceFields(CTANGridWithControl grid)
        {
            var fields = new List<SourceField>();
            CTANObject[][]? table = grid.mControlTable;
            if (table == null)
                return fields;
            for (int row = 1; row < table.Length; row++)
            {
                string label = ReadCellText(grid, row, 0).Trim();
                if (string.IsNullOrWhiteSpace(label))
                    continue;
                object? cellObject = table[row] != null && table[row].Length > 2
                    ? table[row][2]?.mObject
                    : null;
                FrameworkElement? control = cellObject as FrameworkElement;
                if (control is not TextBox && control is not ComboBox)
                    continue;
                string unit = ReadCellText(grid, row, 1).Trim();
                fields.Add(new SourceField(label, unit, control));
            }
            return fields;
        }

        private static string ReadCellText(CTANGridWithControl grid, int row, int column)
        {
            CTANObject[][]? table = grid.mControlTable;
            if (table == null || row < 0 || row >= table.Length)
                return string.Empty;
            CTANObject[]? rowCells = table[row];
            if (rowCells == null || column < 0 || column >= rowCells.Length)
                return string.Empty;
            object? cellObject = rowCells[column]?.mObject;
            if (cellObject is DependencyObject dependencyObject)
            {
                string canonicalUnit = ShellUnitDisplay.GetCanonical(dependencyObject);
                if (!string.IsNullOrEmpty(canonicalUnit))
                    return canonicalUnit;
            }
            return cellObject switch
            {
                TextBox textBox => textBox.Text ?? string.Empty,
                TextBlock textBlock => textBlock.Text ?? string.Empty,
                _ => string.Empty
            };
        }

        private static FrameworkElement BuildSection(string index, string title, IReadOnlyList<UIElement> cards)
        {
            var section = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            section.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            section.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock indexText = CreateText(index, "ShellAuxFontSize", "ShellAccentBrush", FontWeights.Normal, wrap: false);
            indexText.FontFamily = new FontFamily("Consolas");
            indexText.Margin = new Thickness(0, 0, 8, 0);
            header.Children.Add(indexText);

            TextBlock titleText = CreateText(title, "ShellSectionTitleFontSize", "ShellNavTitleBrush", FontWeights.SemiBold, wrap: true);
            Grid.SetColumn(titleText, 1);
            header.Children.Add(titleText);

            var rule = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0)
            };
            rule.SetResourceReference(Border.BackgroundProperty, "ShellLineBrush");
            Grid.SetColumn(rule, 2);
            header.Children.Add(rule);

            TextBlock countText = CreateText(
                cards.Count.ToString() + " 项参数",
                "ShellAuxFontSize",
                "ShellMutedBrush",
                FontWeights.Normal,
                wrap: false);
            Grid.SetColumn(countText, 3);
            header.Children.Add(countText);

            var panel = new ShellParameterCardPanel();
            foreach (UIElement card in cards)
                panel.Children.Add(card);
            Grid.SetRow(panel, 1);

            section.Children.Add(header);
            section.Children.Add(panel);
            return section;
        }

        private static FrameworkElement BuildCard(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            SourceField source,
            string objectTag,
            Action<ShellParameterEntry> openParameterHelp)
        {
            var card = new StackPanel { VerticalAlignment = VerticalAlignment.Top };

            var labelRow = new Grid { Margin = new Thickness(0, 0, 8, 0) };
            labelRow.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterLabelMinHeight");
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock labelText = CreateText(source.Label, "ShellParamLabelFontSize", "ShellGearLabelBrush", FontWeights.Normal, wrap: true);
            labelText.VerticalAlignment = VerticalAlignment.Center;
            labelRow.Children.Add(labelText);

            var helpButton = new Button
            {
                Content = "?",
                ToolTip = "查看“" + source.Label + "”参数说明"
            };
            if (Application.Current?.TryFindResource("ShellParameterHelpButtonStyle") is Style helpStyle)
                helpButton.Style = helpStyle;
            AutomationProperties.SetName(helpButton, source.Label + "参数说明");
            Grid.SetColumn(helpButton, 1);
            helpButton.Click += (_, _) =>
                OpenHelpForControl(pageObject, objectDisplayName, source.Control, openParameterHelp);
            labelRow.Children.Add(helpButton);
            // Label and editor share a property row; retain the original controls and bindings.

            var valueBox = new Border();
            if (Application.Current?.TryFindResource("ShellParameterCardValueBoxStyle") is Style valueBoxStyle)
            {
                valueBox.Style = valueBoxStyle;
            }
            else
            {
                valueBox.CornerRadius = new CornerRadius(6);
                valueBox.BorderThickness = new Thickness(1);
                valueBox.Padding = new Thickness(11, 0, 11, 0);
                valueBox.SnapsToDevicePixels = true;
                valueBox.VerticalAlignment = VerticalAlignment.Stretch;
                valueBox.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");
                valueBox.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                valueBox.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterValueMinHeight");
            }

            var valueGrid = new Grid();
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Object ownership is shown once in the assembly navigation and section header.

            // 只移动原输入控件实例并调整显示样式，保留其原绑定与控件逻辑。
            DetachFromParent(source.Control);
            if (source.Control is TextBox textBox)
                ApplyCardTextBoxStyle(textBox);
            else if (source.Control is ComboBox comboBox)
                ApplyCardComboBoxStyle(comboBox);
            Grid.SetColumn(source.Control, 1);
            source.Control.VerticalAlignment = VerticalAlignment.Center;
            valueGrid.Children.Add(source.Control);

            if (!string.IsNullOrWhiteSpace(source.Unit))
            {
                TextBlock unitText = CreateText(source.Unit, "ShellBaseFontSize", "ShellGearUnitBrush", FontWeights.Medium, wrap: false);
                ShellUnitDisplay.Attach(unitText, source.Unit);
                unitText.Margin = new Thickness(9, 0, 0, 0);
                unitText.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(unitText, 2);
                valueGrid.Children.Add(unitText);
            }

            valueBox.Child = valueGrid;
            card.Children.Add(ShellPropertyRow.Create(labelRow, valueBox));
            return card;
        }

        private static TextBlock CreateText(string? text, string fontSizeKey, string foregroundKey, FontWeight fontWeight, bool wrap)
        {
            var block = new TextBlock
            {
                Text = text ?? string.Empty,
                FontWeight = fontWeight,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            block.SetResourceReference(TextBlock.FontSizeProperty, fontSizeKey);
            block.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
            return block;
        }

        private static void ApplyCardTextBoxStyle(TextBox textBox)
        {
            textBox.Background = Brushes.Transparent;
            textBox.BorderBrush = Brushes.Transparent;
            textBox.BorderThickness = new Thickness(0);
            textBox.Padding = new Thickness(0);
            textBox.Margin = new Thickness(0);
            textBox.TextAlignment = TextAlignment.Right;
            textBox.VerticalContentAlignment = VerticalAlignment.Center;
            textBox.HorizontalAlignment = HorizontalAlignment.Stretch;
            textBox.FontFamily = new FontFamily("Bahnschrift, Consolas, Microsoft YaHei UI");
            textBox.FontWeight = FontWeights.Normal;
            textBox.FocusVisualStyle = null;
            textBox.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
            textBox.SetResourceReference(Control.FontSizeProperty, "ShellInputValueFontSize");
        }

        private static void ApplyCardComboBoxStyle(ComboBox comboBox)
        {
            if (Application.Current?.TryFindResource("ShellParameterCardComboBoxStyle") is Style comboStyle)
                comboBox.Style = comboStyle;
            // 原 CTANComboBox 构造时设置了本地数据岛资源引用，这里覆盖为卡片语义色。
            comboBox.Background = Brushes.Transparent;
            comboBox.BorderBrush = Brushes.Transparent;
            comboBox.BorderThickness = new Thickness(0);
            comboBox.Padding = new Thickness(0, 2, 0, 2);
            comboBox.VerticalContentAlignment = VerticalAlignment.Center;
            comboBox.HorizontalAlignment = HorizontalAlignment.Stretch;
            comboBox.FocusVisualStyle = null;
            comboBox.FontWeight = FontWeights.Normal;
            comboBox.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
            comboBox.SetResourceReference(Control.FontSizeProperty, "ShellComboFontSize");
            EnsureCardComboBoxClickBridge(comboBox);
        }

        internal static void EnsureCardComboBoxClickBridge(ComboBox comboBox)
        {
            if (comboBox == null)
                return;
            if (sCardComboBoxClickBridges.TryGetValue(comboBox, out _))
                return;
            sCardComboBoxClickBridges.Add(comboBox, new object());
            comboBox.PreviewMouseLeftButtonDown += CardComboBox_PreviewMouseLeftButtonDown;
        }

        private static void CardComboBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled || sender is not ComboBox comboBox || !comboBox.IsEnabled)
                return;
            if (e.OriginalSource is not DependencyObject source)
                return;
            // Popup 选项位于独立视觉树，不属于 ComboBox 视觉子树；仅处理卡片字段/箭头区域点击。
            if (!IsVisualDescendantOrSelf(source, comboBox))
                return;
            bool open = !comboBox.IsDropDownOpen;
            comboBox.IsDropDownOpen = open;
            if (open)
                comboBox.Focus();
            e.Handled = true;
        }

        private static bool IsVisualDescendantOrSelf(DependencyObject source, DependencyObject root)
        {
            DependencyObject? current = source;
            while (current != null)
            {
                if (ReferenceEquals(current, root))
                    return true;
                if (current is not Visual)
                    return false;
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private static void OpenHelpForControl(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            FrameworkElement control,
            Action<ShellParameterEntry> openParameterHelp)
        {
            IReadOnlyList<ShellParameterEntry> entries = ShellParameterDiscovery.Discover(pageObject, objectDisplayName);
            for (int i = 0; i < entries.Count; i++)
            {
                if (ReferenceEquals(entries[i].Control, control))
                {
                    openParameterHelp(entries[i]);
                    return;
                }
            }
        }

        private static bool TryFindActionButtonGrid(
            CTANBasicContentPageObj pageObject,
            CTANGridWithControl inputGrid,
            out CTANGridWithControl? buttonGrid,
            out CTANButton? actionButton)
        {
            buttonGrid = null;
            actionButton = null;
            foreach (UIElement child in pageObject.mInputPageGrid.Children)
            {
                if (child is not CTANGridWithControl grid || ReferenceEquals(grid, inputGrid))
                    continue;
                CTANObject[][]? table = grid.mControlTable;
                if (table == null)
                    continue;
                foreach (CTANObject[]? row in table)
                {
                    if (row == null)
                        continue;
                    foreach (CTANObject? cell in row)
                    {
                        if (cell?.mObject is CTANButton button)
                        {
                            buttonGrid = grid;
                            actionButton = button;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static void DetachFromParent(UIElement element)
        {
            if (element == null)
                return;
            DependencyObject? parent = VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
            switch (parent)
            {
                case Panel panel:
                    panel.Children.Remove(element);
                    break;
                case ContentControl contentControl when ReferenceEquals(contentControl.Content, element):
                    contentControl.Content = null;
                    break;
                case Decorator decorator when ReferenceEquals(decorator.Child, element):
                    decorator.Child = null;
                    break;
            }
        }

        private sealed class FieldSpec
        {
            public FieldSpec(string label, string objectTag)
            {
                Label = label;
                ObjectTag = objectTag;
            }

            public string Label { get; }
            public string ObjectTag { get; }
        }

        private sealed class SectionSpec
        {
            public SectionSpec(string index, string title, FieldSpec[] fields)
            {
                Index = index;
                Title = title;
                Fields = fields;
            }

            public string Index { get; }
            public string Title { get; }
            public FieldSpec[] Fields { get; }
        }

        private sealed class SourceField
        {
            public SourceField(string label, string unit, FrameworkElement control)
            {
                Label = label;
                Unit = unit;
                Control = control;
            }

            public string Label { get; }
            public string Unit { get; }
            public FrameworkElement Control { get; }
        }

        /// <summary>把 CTANScrollPage 的视口尺寸减去 Frame 边框 2 DIP，避免内容恰好等宽/等高时出现微小滚动条。</summary>
        private sealed class ShellViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public ShellViewportInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double dimension && !double.IsNaN(dimension) && !double.IsInfinity(dimension))
                    return Math.Max(0, dimension - mInset);
                return value;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }
    }

    /// <summary>
    /// 卡片自适应列布局：按可用宽度与字号档位在 2 列 / 1 列间换行，不压缩字号。
    /// 仅存在于当前页面布局树中，不保存任何全局静态引用。
    /// </summary>
    internal sealed class ShellParameterCardPanel : Panel
    {
        public int MaxColumns { get; set; } = 2;
        public double MinItemWidth { get; set; } = 320.0;
        private const double BaseColumnGap = 24.0;
        private const double BaseRowGap = 4.0;

        private static double GetScale(FrameworkElement element)
        {
            if (element.TryFindResource("ShellParamLabelFontSize") is double fontSize && fontSize > 0)
                return Math.Max(1.0, fontSize / 13.0);
            return Math.Max(1.0, UiAppearanceManager.Current.Scale);
        }

        private void ComputeMetrics(
            double width,
            double scale,
            out int columns,
            out double cardWidth,
            out double columnGap,
            out double rowGap)
        {
            columnGap = BaseColumnGap * scale;
            rowGap = BaseRowGap * scale;
            double minWidth = MinItemWidth * scale;
            bool finite = !double.IsInfinity(width) && !double.IsNaN(width) && width > 0;
            if (!finite)
            {
                columns = 2;
                cardWidth = minWidth;
                return;
            }
            if (width >= minWidth * 2 + columnGap)
            {
                columns = Math.Min(MaxColumns, Math.Max(1, (int)((width + columnGap) / (minWidth + columnGap))));
                cardWidth = (width - columnGap * (columns - 1)) / columns;
            }
            else
            {
                columns = 1;
                cardWidth = Math.Max(0, width);
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double scale = GetScale(this);
            ComputeMetrics(availableSize.Width, scale, out int columns, out double cardWidth, out double columnGap, out double rowGap);
            double totalHeight = 0;
            double rowHeight = 0;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                UIElement child = InternalChildren[i];
                child.Measure(new Size(cardWidth, double.PositiveInfinity));
                rowHeight = Math.Max(rowHeight, child.DesiredSize.Height);
                bool endOfRow = ((i + 1) % columns == 0) || (i == InternalChildren.Count - 1);
                if (!endOfRow)
                    continue;
                totalHeight += rowHeight;
                if (i != InternalChildren.Count - 1)
                    totalHeight += rowGap;
                rowHeight = 0;
            }
            double desiredWidth = !double.IsInfinity(availableSize.Width) && !double.IsNaN(availableSize.Width) && availableSize.Width > 0
                ? availableSize.Width
                : cardWidth * columns + columnGap * (columns - 1);
            return new Size(desiredWidth, totalHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double scale = GetScale(this);
            ComputeMetrics(finalSize.Width, scale, out int columns, out double cardWidth, out double columnGap, out double rowGap);
            double y = 0;
            for (int rowStart = 0; rowStart < InternalChildren.Count; rowStart += columns)
            {
                int rowEnd = Math.Min(rowStart + columns, InternalChildren.Count);
                double rowHeight = 0;
                for (int i = rowStart; i < rowEnd; i++)
                    rowHeight = Math.Max(rowHeight, InternalChildren[i].DesiredSize.Height);
                for (int i = rowStart; i < rowEnd; i++)
                {
                    int column = i - rowStart;
                    double x = column * (cardWidth + columnGap);
                    InternalChildren[i].Arrange(new Rect(x, y, cardWidth, rowHeight));
                }
                y += rowHeight;
                if (rowEnd < InternalChildren.Count)
                    y += rowGap;
            }
            return finalSize;
        }
    }
}
