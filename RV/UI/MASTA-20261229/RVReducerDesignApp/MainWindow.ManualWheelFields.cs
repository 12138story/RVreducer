using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private readonly List<ManualWheelFieldAttachment> mManualWheelFieldAttachments = new List<ManualWheelFieldAttachment>();

        /// <summary>
        /// 手动装配侧栏专用紧凑参数页：借用原输入页网格中的真实原始输入控件，
        /// 按分类与单字段行重新排布（标签、帮助、原控件、单位），离开面板时完整还原。
        /// 不创建新绑定、不克隆输入控件、不改变原模型与事件处理。
        /// </summary>
        private FrameworkElement ManualPartsBuildWheelCompactFields(CTANBasicContentPageObj editPage, bool isCycloid)
        {
            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 0, 6)
            };
            if (editPage?.mInputPageGrid == null)
            {
                root.Children.Add(ManualPartsCreateText("该部件没有可编辑的参数页。", "ShellAuxFontSize", "ShellMutedBrush"));
                return root;
            }

            var grids = new List<ManualPartsWheelGridInfo>();
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            var seenGrids = new HashSet<CTANGridWithControl>(ReferenceEqualityComparer.Instance);
            ManualPartsCollectWheelInputGrids(
                editPage.mInputPageGrid,
                string.Empty,
                string.Empty,
                string.Empty,
                grids,
                visited,
                seenGrids);
            if (grids.Count == 0)
            {
                root.Children.Add(ManualPartsCreateText("该部件没有可编辑的参数页。", "ShellAuxFontSize", "ShellMutedBrush"));
                return root;
            }

            string displayName = string.Empty;
            if (mRVElementSet != null)
                displayName = ShellNavigationCatalog.GetDisplayName(mRVElementSet, editPage);
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = editPage.GetDataKey() ?? string.Empty;
            IReadOnlyList<ShellParameterEntry> entries = ShellParameterDiscovery.Discover(editPage, displayName);

            List<ManualPartsWheelCategory> categories = ManualPartsBuildWheelCategories(
                editPage,
                displayName,
                entries,
                grids,
                isCycloid);
            if (categories.Count == 0)
            {
                root.Children.Add(ManualPartsCreateText("该部件没有可编辑的参数页。", "ShellAuxFontSize", "ShellMutedBrush"));
                return root;
            }

            var categoryPanels = new List<StackPanel>();
            for (int i = 0; i < categories.Count; i++)
            {
                ManualPartsWheelCategory category = categories[i];
                var categoryPanel = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed
                };
                foreach (ManualPartsWheelSection section in category.Sections)
                {
                    if (section.Rows.Count == 0)
                        continue;
                    var sectionPanel = new StackPanel
                    {
                        Orientation = Orientation.Vertical,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    foreach (FrameworkElement row in section.Rows)
                        sectionPanel.Children.Add(row);
                    if (!string.IsNullOrWhiteSpace(section.ExpanderTitle))
                    {
                        var expander = new Expander
                        {
                            Header = ManualPartsWheelCreateExpanderHeader(section.ExpanderTitle),
                            IsExpanded = false,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            HorizontalContentAlignment = HorizontalAlignment.Stretch,
                            VerticalContentAlignment = VerticalAlignment.Top,
                            Margin = new Thickness(0, 2, 0, 6),
                            Padding = new Thickness(0),
                            Background = Brushes.Transparent,
                            BorderBrush = Brushes.Transparent,
                            BorderThickness = new Thickness(0),
                            Content = sectionPanel
                        };
                        if (Application.Current?.TryFindResource("ShellParameterExpanderStyle") is Style expanderStyle)
                            expander.Style = expanderStyle;
                        categoryPanel.Children.Add(expander);
                    }
                    else
                    {
                        categoryPanel.Children.Add(sectionPanel);
                    }
                }
                foreach (FrameworkElement action in category.Actions)
                {
                    var actionHost = new StackPanel
                    {
                        Orientation = Orientation.Vertical,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Margin = new Thickness(0, 2, 0, 8)
                    };
                    actionHost.Children.Add(action);
                    categoryPanel.Children.Add(actionHost);
                }
                categoryPanels.Add(categoryPanel);
            }

            var categoryRadios = new List<RadioButton?>(categories.Count);
            for (int i = 0; i < categories.Count; i++)
                categoryRadios.Add(null);

            if (categories.Count > 1)
            {
                var selector = new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                string groupName = "ManualWheelCategory_" + Guid.NewGuid().ToString("N");
                for (int i = 0; i < categories.Count; i++)
                {
                    ManualPartsWheelCategory category = categories[i];
                    StackPanel capturedPanel = categoryPanels[i];
                    var chip = new RadioButton
                    {
                        Content = category.Title,
                        GroupName = groupName,
                        IsChecked = i == 0,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    if (Application.Current?.TryFindResource("ShellObjectChipRadioStyle") is Style chipStyle)
                        chip.Style = chipStyle;
                    AutomationProperties.SetName(chip, "参数分类：" + category.Title);
                    categoryRadios[i] = chip;
                    chip.Checked += (_, _) =>
                    {
                        for (int j = 0; j < categoryPanels.Count; j++)
                        {
                            categoryPanels[j].Visibility = ReferenceEquals(categoryPanels[j], capturedPanel)
                                ? Visibility.Visible
                                : Visibility.Collapsed;
                        }
                    };
                    selector.Children.Add(chip);
                }
                root.Children.Add(selector);
            }

            foreach (StackPanel panel in categoryPanels)
                root.Children.Add(panel);
            ManualPartsRegisterWheelFieldAddressing(editPage, root, categoryPanels, categoryRadios);
            return root;
        }

        private void ManualPartsRestoreWheelFields()
        {
            if (mManualWheelFieldAttachments.Count == 0)
                return;
            var restoreOrder = new List<ManualWheelFieldAttachment>(mManualWheelFieldAttachments);
            restoreOrder.Sort((left, right) => left.OriginalIndex.CompareTo(right.OriginalIndex));
            for (int i = 0; i < restoreOrder.Count; i++)
            {
                ManualWheelFieldAttachment attachment = restoreOrder[i];
                ShellSidebarParameterLocator.Unregister(attachment.Control);
                if (!ReferenceEquals(attachment.SourceControl, attachment.Control))
                    ShellSidebarParameterLocator.Unregister(attachment.SourceControl);
                try
                {
                    ManualPartsRestoreWheelAttachment(attachment);
                }
                catch
                {
                    // 还原侧栏借用控件失败不应阻断关闭或切换面板。
                    ManualPartsWheelRestoreFallback(attachment);
                }
            }
            mManualWheelFieldAttachments.Clear();
        }

        private static void ManualPartsRestoreWheelAttachment(ManualWheelFieldAttachment attachment)
        {
            FrameworkElement control = attachment.Control;
            bool hasTarget = attachment.Cell != null
                || attachment.PanelParent != null
                || attachment.ContentParent != null
                || attachment.DecoratorParent != null;
            bool alreadyInTarget =
                (attachment.Cell != null && ReferenceEquals(attachment.Cell.Content, control))
                || (attachment.PanelParent != null && attachment.PanelParent.Children.Contains(control))
                || (attachment.ContentParent != null && ReferenceEquals(attachment.ContentParent.Content, control))
                || (attachment.DecoratorParent != null && ReferenceEquals(attachment.DecoratorParent.Child, control));

            if (hasTarget && !alreadyInTarget)
            {
                ManualPartsWheelDetachFromCurrentParent(control);
                if (attachment.Cell != null)
                {
                    if (!ReferenceEquals(attachment.Cell.Content, control))
                        attachment.Cell.Content = control;
                }
                else if (attachment.PanelParent != null)
                {
                    if (!attachment.PanelParent.Children.Contains(control))
                    {
                        int index = attachment.OriginalIndex;
                        if (index < 0 || index > attachment.PanelParent.Children.Count)
                            attachment.PanelParent.Children.Add(control);
                        else
                            attachment.PanelParent.Children.Insert(index, control);
                    }
                }
                else if (attachment.ContentParent != null)
                {
                    if (!ReferenceEquals(attachment.ContentParent.Content, control))
                        attachment.ContentParent.Content = control;
                }
                else if (attachment.DecoratorParent != null)
                {
                    if (!ReferenceEquals(attachment.DecoratorParent.Child, control))
                        attachment.DecoratorParent.Child = control;
                }
            }

            control.HorizontalAlignment = attachment.OriginalHorizontalAlignment;
            control.VerticalAlignment = attachment.OriginalVerticalAlignment;
            control.MinWidth = attachment.OriginalMinWidth;
            control.Margin = attachment.OriginalMargin;
            if (attachment.OriginalTextAlignment.HasValue && control is TextBox restoredTextBox)
                restoredTextBox.TextAlignment = attachment.OriginalTextAlignment.Value;
            if (ReferenceEquals(attachment.OriginalLocalStyle, DependencyProperty.UnsetValue))
                control.ClearValue(FrameworkElement.StyleProperty);
            else
                control.SetValue(FrameworkElement.StyleProperty, attachment.OriginalLocalStyle);
            if (ReferenceEquals(attachment.OriginalLocalStyle, DependencyProperty.UnsetValue)
                && attachment.OriginalStyle != null
                && !ReferenceEquals(control.Style, attachment.OriginalStyle))
            {
                control.Style = attachment.OriginalStyle;
            }
        }

        private static void ManualPartsWheelRestoreFallback(ManualWheelFieldAttachment attachment)
        {
            FrameworkElement control = attachment.Control;
            try
            {
                if (ManualPartsWheelGetParent(control) != null)
                    return;
            }
            catch
            {
            }
            try
            {
                if (attachment.Cell != null)
                {
                    if (!ReferenceEquals(attachment.Cell.Content, control))
                        attachment.Cell.Content = control;
                    return;
                }
                if (attachment.PanelParent != null)
                {
                    if (!attachment.PanelParent.Children.Contains(control))
                        attachment.PanelParent.Children.Add(control);
                    return;
                }
                if (attachment.ContentParent != null)
                {
                    if (!ReferenceEquals(attachment.ContentParent.Content, control))
                        attachment.ContentParent.Content = control;
                    return;
                }
                if (attachment.DecoratorParent != null)
                {
                    if (!ReferenceEquals(attachment.DecoratorParent.Child, control))
                        attachment.DecoratorParent.Child = control;
                    return;
                }
            }
            catch
            {
            }
            try
            {
                Border? frame = attachment.InputFrame;
                if (frame != null && !ReferenceEquals(frame.Child, control))
                    frame.Child = control;
            }
            catch
            {
            }
        }

        private static DependencyObject? ManualPartsWheelGetParent(FrameworkElement control)
        {
            DependencyObject? parent = control.Parent;
            if (parent == null && control is Visual)
                parent = VisualTreeHelper.GetParent(control);
            return parent;
        }

        private static void ManualPartsWheelDetachFromCurrentParent(FrameworkElement control)
        {
            DependencyObject? parent = ManualPartsWheelGetParent(control);
            if (parent is Panel panel)
            {
                if (panel.Children.Contains(control))
                    panel.Children.Remove(control);
                return;
            }
            if (parent is Decorator decorator)
            {
                if (ReferenceEquals(decorator.Child, control))
                    decorator.Child = null;
                return;
            }
            if (parent is ContentControl contentControl)
            {
                if (ReferenceEquals(contentControl.Content, control))
                    contentControl.Content = null;
                return;
            }
            DetachElementFromParent(control);
        }

        private List<ManualPartsWheelCategory> ManualPartsBuildWheelCategories(
            CTANBasicContentPageObj editPage,
            string displayName,
            IReadOnlyList<ShellParameterEntry> entries,
            List<ManualPartsWheelGridInfo> grids,
            bool isCycloid)
        {
            var categories = new List<ManualPartsWheelCategory>();
            foreach (ManualPartsWheelGridInfo info in grids)
            {
                CTANGridWithControl grid = info.Grid;
                if (grid.mControlTable == null)
                    continue;

                string categoryTitle = ManualPartsWheelCategoryTitle(info, isCycloid);
                string expanderTitle = (info.ExpanderHeader ?? string.Empty).Trim();
                if (isCycloid)
                    expanderTitle = string.Empty;

                ManualPartsWheelCategory? category = categories.FirstOrDefault(
                    c => string.Equals(c.Title, categoryTitle, StringComparison.Ordinal));
                if (category == null)
                {
                    category = new ManualPartsWheelCategory(categoryTitle);
                    categories.Add(category);
                }
                ManualPartsWheelSection? section = category.Sections.FirstOrDefault(
                    s => string.Equals(s.ExpanderTitle, expanderTitle, StringComparison.Ordinal));
                if (section == null)
                {
                    section = new ManualPartsWheelSection(expanderTitle);
                    category.Sections.Add(section);
                }

                string entryCategory = ManualPartsWheelBuildCategoryLabel(info);
                int rowCount = grid.mControlTable.Length;
                for (int row = 1; row < rowCount; row++)
                {
                    CTANObject[]? rowCells = grid.mControlTable[row];
                    if (rowCells == null || rowCells.Length <= 2)
                        continue;

                    FrameworkElement? sourceControl = ManualPartsWheelGetInputControl(grid, row, 2);
                    if (sourceControl == null)
                        continue;

                    string label = ManualPartsWheelReadCellText(grid, row, 0).Trim();
                    if (sourceControl is CTANButton)
                    {
                        FrameworkElement actionControl = ManualPartsWheelBorrowControl(
                            editPage,
                            grid,
                            row,
                            2,
                            sourceControl,
                            adaptForRow: false,
                            out _,
                            out _);
                        category.Actions.Add(actionControl);
                        continue;
                    }
                    if (string.IsNullOrWhiteSpace(label))
                        continue;

                    string unit = ManualPartsWheelReadCellText(grid, row, 1).Trim();
                    if (isCycloid && string.Equals(label, "精度等级", StringComparison.Ordinal))
                        unit = string.Empty;
                    object? labelToolTip = ManualPartsWheelReadCellToolTip(grid, row, 0);
                    ShellParameterEntry? helpEntry = ManualPartsWheelResolveHelpEntry(
                        editPage,
                        displayName,
                        entries,
                        sourceControl,
                        label,
                        unit,
                        entryCategory,
                        info.TabHeader,
                        expanderTitle,
                        info.GroupHeader);
                    Action? helpAction = null;
                    if (helpEntry != null)
                    {
                        ShellParameterEntry resolvedEntry = helpEntry;
                        helpAction = () => OpenParameterHelp(resolvedEntry);
                    }
                    Grid labelCell = ManualPartsWheelCreateLabelCell(
                        label,
                        labelToolTip,
                        helpAction);
                    TextBlock? unitText = null;
                    if (!string.IsNullOrWhiteSpace(unit))
                    {
                        unitText = new TextBlock
                        {
                            Text = unit,
                            TextWrapping = TextWrapping.Wrap,
                            TextAlignment = TextAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        unitText.SetResourceReference(TextBlock.FontSizeProperty, "ShellBaseFontSize");
                        unitText.SetResourceReference(TextBlock.ForegroundProperty, "ShellGearUnitBrush");
                        ShellUnitDisplay.Attach(unitText, unit);
                    }
                    FrameworkElement inputControl = ManualPartsWheelBorrowControl(
                        editPage,
                        grid,
                        row,
                        2,
                        sourceControl,
                        adaptForRow: true,
                        out bool isPresented,
                        out ManualWheelFieldAttachment attachment);
                    FrameworkElement rowInputHost = inputControl;
                    if (isPresented || !ManualPartsWheelHasVisibleBorder(inputControl))
                    {
                        Border inputFrame = ManualPartsWheelCreateInputFrame();
                        inputFrame.Child = inputControl;
                        attachment.InputFrame = inputFrame;
                        rowInputHost = inputFrame;
                    }
                    var rowPanel = new ManualWheelFieldRow(category.Fields, labelCell, rowInputHost, unitText, inputControl);
                    section.Rows.Add(rowPanel);
                }
            }
            return categories;
        }

        private static void ManualPartsRegisterWheelFieldAddressing(
            CTANBasicContentPageObj editPage,
            FrameworkElement root,
            List<StackPanel> categoryPanels,
            List<RadioButton?> categoryRadios)
        {
            for (int i = 0; i < categoryPanels.Count; i++)
            {
                RadioButton? radio = i < categoryRadios.Count ? categoryRadios[i] : null;
                StackPanel categoryPanel = categoryPanels[i];
                foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(categoryPanel))
                {
                    ManualPartsRegisterWheelFieldAddressingRecursive(
                        editPage,
                        root,
                        categoryPanel,
                        radio,
                        child,
                        null);
                }
            }
        }

        private static void ManualPartsRegisterWheelFieldAddressingRecursive(
            CTANBasicContentPageObj editPage,
            FrameworkElement root,
            FrameworkElement categoryPanel,
            RadioButton? radio,
            DependencyObject node,
            Expander? currentExpander)
        {
            if (node is Expander expander)
            {
                foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(expander))
                {
                    ManualPartsRegisterWheelFieldAddressingRecursive(
                        editPage,
                        root,
                        categoryPanel,
                        radio,
                        child,
                        expander);
                }
                return;
            }
            if (node is ManualWheelFieldRow row)
            {
                ShellSidebarParameterLocator.Register(
                    editPage,
                    row.InputControl,
                    root,
                    categoryPanel,
                    radio,
                    currentExpander);
                return;
            }
            if (node is FrameworkElement)
            {
                foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(node))
                {
                    ManualPartsRegisterWheelFieldAddressingRecursive(
                        editPage,
                        root,
                        categoryPanel,
                        radio,
                        child,
                        currentExpander);
                }
            }
        }

        private static string ManualPartsWheelCategoryTitle(ManualPartsWheelGridInfo info, bool isCycloid)
        {
            if (isCycloid)
            {
                if (!string.IsNullOrWhiteSpace(info.GroupHeader))
                    return info.GroupHeader.Trim();
                if (!string.IsNullOrWhiteSpace(info.TabHeader))
                    return info.TabHeader.Trim();
                if (!string.IsNullOrWhiteSpace(info.ExpanderHeader))
                    return info.ExpanderHeader.Trim();
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(info.TabHeader))
                    return info.TabHeader.Trim();
                if (!string.IsNullOrWhiteSpace(info.GroupHeader))
                    return info.GroupHeader.Trim();
                if (!string.IsNullOrWhiteSpace(info.ExpanderHeader))
                    return info.ExpanderHeader.Trim();
            }
            return "参数";
        }

        private static string ManualPartsWheelBuildCategoryLabel(ManualPartsWheelGridInfo info)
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
            AddPart(info.TabHeader);
            AddPart(info.ExpanderHeader);
            AddPart(info.GroupHeader);
            string result = parts.Count == 0 ? "参数输入" : string.Join(" / ", parts);
            return result
                .Replace("摆线轮0", "摆线轮 A")
                .Replace("摆线轮1", "摆线轮 B");
        }

        private static Grid ManualPartsWheelCreateLabelCell(
            string label,
            object? labelToolTip,
            Action? openHelp)
        {
            var cell = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var labelText = new TextBlock
            {
                Text = label,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            labelText.SetResourceReference(TextBlock.FontSizeProperty, "ShellParamLabelFontSize");
            labelText.SetResourceReference(TextBlock.ForegroundProperty, "ShellGearLabelBrush");
            if (labelToolTip != null)
                labelText.ToolTip = labelToolTip;
            cell.Children.Add(labelText);

            var helpButton = new Button
            {
                Content = "?",
                ToolTip = "查看“" + label + "”参数说明",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            };
            if (Application.Current?.TryFindResource("ShellParameterHelpButtonStyle") is Style helpStyle)
                helpButton.Style = helpStyle;
            AutomationProperties.SetName(helpButton, label + "参数说明");
            if (openHelp != null)
                helpButton.Click += (_, _) => openHelp();
            Grid.SetColumn(helpButton, 1);
            cell.Children.Add(helpButton);
            return cell;
        }

        private static TextBlock ManualPartsWheelCreateExpanderHeader(string title)
        {
            var block = new TextBlock
            {
                Text = title,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.Normal
            };
            block.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            block.SetResourceReference(TextBlock.ForegroundProperty, "ShellGearDetailInkBrush");
            return block;
        }

        private static ShellParameterEntry? ManualPartsWheelResolveHelpEntry(
            CTANBasicContentPageObj editPage,
            string displayName,
            IReadOnlyList<ShellParameterEntry> entries,
            FrameworkElement control,
            string label,
            string unit,
            string category,
            string tabHeader,
            string expanderHeader,
            string groupHeader)
        {
            FrameworkElement helpTarget = control;
            if (ShellVisibleParameterRegistry.TryGetPresentedControl(
                    editPage,
                    control,
                    out FrameworkElement? presentedControl,
                    out _)
                && presentedControl != null)
            {
                helpTarget = presentedControl;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                ShellParameterEntry entry = entries[i];
                if (!ReferenceEquals(entry.PageObject, editPage))
                    continue;
                if (!string.Equals(entry.Label, label, StringComparison.Ordinal))
                    continue;
                if (ReferenceEquals(entry.Control, helpTarget) || ReferenceEquals(entry.Control, control))
                    return entry;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                ShellParameterEntry entry = entries[i];
                if (!ReferenceEquals(entry.PageObject, editPage))
                    continue;
                if (!string.Equals(entry.Label, label, StringComparison.Ordinal))
                    continue;
                if (string.Equals(entry.Category, category, StringComparison.Ordinal))
                    return entry;
            }
            return new ShellParameterEntry
            {
                PageObject = editPage,
                Control = helpTarget,
                ObjectDisplayName = displayName,
                OwnerDisplayName = displayName,
                Label = label,
                Unit = unit,
                Category = category,
                TabHeader = tabHeader ?? string.Empty,
                ValueText = ShellParameterDiscovery.ReadControlValue(control)
            };
        }

        private FrameworkElement ManualPartsWheelBorrowControl(
            CTANBasicContentPageObj editPage,
            CTANGridWithControl grid,
            int row,
            int column,
            FrameworkElement sourceControl,
            bool adaptForRow,
            out bool isPresented,
            out ManualWheelFieldAttachment attachment)
        {
            isPresented = false;
            FrameworkElement control = sourceControl;
            if (ShellVisibleParameterRegistry.TryGetPresentedControl(
                    editPage,
                    sourceControl,
                    out FrameworkElement? presentedControl,
                    out _)
                && presentedControl != null
                && !ReferenceEquals(presentedControl, sourceControl))
            {
                control = presentedControl;
                isPresented = true;
            }

            object originalLocalStyle = control.ReadLocalValue(FrameworkElement.StyleProperty);
            Style? originalStyle = control.Style;
            HorizontalAlignment originalHorizontalAlignment = control.HorizontalAlignment;
            VerticalAlignment originalVerticalAlignment = control.VerticalAlignment;
            double originalMinWidth = control.MinWidth;
            Thickness originalMargin = control.Margin;
            TextAlignment? originalTextAlignment = control is TextBox sourceTextBox
                ? sourceTextBox.TextAlignment
                : (TextAlignment?)null;

            CTANContentControl? contentCell = null;
            Panel? panelParent = null;
            ContentControl? contentParent = null;
            Decorator? decoratorParent = null;
            int originalIndex = -1;

            if (isPresented)
            {
                // 呈现控件有独立 DataContext，父级通常为 Grid：只移动它本身，不隐藏原表 source control 单元格，
                // 也不改写 Grid.Row/Grid.Column（附加属性会随控件保留，还原时按原索引放回原父级）。
                DependencyObject? parent = ManualPartsWheelGetParent(control);
                if (parent is Panel presentedPanel)
                {
                    panelParent = presentedPanel;
                    originalIndex = presentedPanel.Children.IndexOf(control);
                    presentedPanel.Children.Remove(control);
                }
                else if (parent is ContentControl presentedContent && ReferenceEquals(presentedContent.Content, control))
                {
                    contentParent = presentedContent;
                    presentedContent.Content = null;
                }
                else if (parent is Decorator presentedDecorator && ReferenceEquals(presentedDecorator.Child, control))
                {
                    decoratorParent = presentedDecorator;
                    presentedDecorator.Child = null;
                }
                else
                {
                    DetachElementFromParent(control);
                }
            }
            else
            {
                if (grid.mContentPanelTable != null
                    && row >= 0 && row < grid.mContentPanelTable.Length
                    && grid.mContentPanelTable[row] != null
                    && column >= 0 && column < grid.mContentPanelTable[row].Length)
                {
                    CTANContentControl? candidate = grid.mContentPanelTable[row][column];
                    if (candidate != null && ReferenceEquals(candidate.Content, control))
                        contentCell = candidate;
                }
                if (contentCell != null)
                {
                    contentCell.Content = null;
                }
                else
                {
                    DependencyObject? parent = ManualPartsWheelGetParent(control);
                    if (parent is Panel sourcePanel)
                    {
                        panelParent = sourcePanel;
                        originalIndex = sourcePanel.Children.IndexOf(control);
                        sourcePanel.Children.Remove(control);
                    }
                    else if (parent is ContentControl sourceContent && ReferenceEquals(sourceContent.Content, control))
                    {
                        contentParent = sourceContent;
                        sourceContent.Content = null;
                    }
                    else if (parent is Decorator sourceDecorator && ReferenceEquals(sourceDecorator.Child, control))
                    {
                        decoratorParent = sourceDecorator;
                        sourceDecorator.Child = null;
                    }
                    else
                    {
                        DetachElementFromParent(control);
                    }
                }
            }

            attachment = new ManualWheelFieldAttachment(
                control,
                sourceControl,
                isPresented,
                contentCell,
                panelParent,
                originalIndex,
                contentParent,
                decoratorParent,
                originalHorizontalAlignment,
                originalVerticalAlignment,
                originalMinWidth,
                originalMargin,
                originalLocalStyle,
                originalStyle,
                originalTextAlignment);
            mManualWheelFieldAttachments.Add(attachment);

            if (adaptForRow)
            {
                control.HorizontalAlignment = HorizontalAlignment.Stretch;
                control.VerticalAlignment = VerticalAlignment.Stretch;
                control.MinWidth = 0;
                control.Margin = new Thickness(0);
                if (control is TextBox rowTextBox)
                    rowTextBox.TextAlignment = TextAlignment.Right;
            }
            return control;
        }

        private static bool ManualPartsWheelHasVisibleBorder(FrameworkElement control)
        {
            if (control is Control bordered)
            {
                Thickness thickness = bordered.BorderThickness;
                if (thickness.Left <= 0 && thickness.Top <= 0 && thickness.Right <= 0 && thickness.Bottom <= 0)
                    return false;
                Brush? brush = bordered.BorderBrush;
                if (brush == null || brush.Opacity <= 0.01)
                    return false;
                if (brush is SolidColorBrush solid && solid.Color.A == 0)
                    return false;
                return true;
            }
            return false;
        }

        private static Border ManualPartsWheelCreateInputFrame()
        {
            var frame = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(3, 1, 3, 1),
                Background = Brushes.Transparent,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            if (Application.Current?.TryFindResource("ShellInputBorderBrush") is Brush inputBorder)
                frame.BorderBrush = inputBorder;
            else if (Application.Current?.TryFindResource("ShellControlBorderBrush") is Brush controlBorder)
                frame.BorderBrush = controlBorder;
            else if (Application.Current?.TryFindResource("ShellCardBorderBrush") is Brush cardBorder)
                frame.BorderBrush = cardBorder;
            else if (Application.Current?.TryFindResource("ShellBorderBrush") is Brush shellBorder)
                frame.BorderBrush = shellBorder;
            else
                frame.BorderBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x94, 0xA0));
            if (Application.Current?.TryFindResource("ShellInputBackgroundBrush") is Brush inputBackground)
                frame.Background = inputBackground;
            return frame;
        }

        private static void ManualPartsCollectWheelInputGrids(
            DependencyObject? node,
            string tabHeader,
            string expanderHeader,
            string groupHeader,
            List<ManualPartsWheelGridInfo> grids,
            HashSet<DependencyObject> visited,
            HashSet<CTANGridWithControl> seenGrids)
        {
            if (node == null || !visited.Add(node))
                return;

            string nextTab = tabHeader;
            string nextExpander = expanderHeader;
            string nextGroup = groupHeader;
            if (node is TabItem tabItem)
            {
                nextTab = tabItem.Header?.ToString() ?? string.Empty;
                nextExpander = expanderHeader;
                nextGroup = groupHeader;
            }
            else if (node is Expander expander)
            {
                nextExpander = expander.Header?.ToString() ?? string.Empty;
            }
            else if (node is GroupBox groupBox)
            {
                nextGroup = groupBox.Header?.ToString() ?? string.Empty;
            }

            if (node is CTANGridWithControl grid && seenGrids.Add(grid))
                grids.Add(new ManualPartsWheelGridInfo(grid, nextTab, nextExpander, nextGroup));

            foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(node))
            {
                ManualPartsCollectWheelInputGrids(
                    child,
                    nextTab,
                    nextExpander,
                    nextGroup,
                    grids,
                    visited,
                    seenGrids);
            }
        }

        private static FrameworkElement? ManualPartsWheelGetInputControl(CTANGridWithControl grid, int row, int column)
        {
            if (grid.mContentPanelTable != null
                && row >= 0 && row < grid.mContentPanelTable.Length
                && grid.mContentPanelTable[row] != null
                && column >= 0 && column < grid.mContentPanelTable[row].Length
                && grid.mContentPanelTable[row][column]?.Content is FrameworkElement contentControl)
            {
                return contentControl;
            }
            if (grid.mControlTable != null
                && row >= 0 && row < grid.mControlTable.Length
                && grid.mControlTable[row] != null
                && column >= 0 && column < grid.mControlTable[row].Length)
            {
                return grid.mControlTable[row][column]?.mObject as FrameworkElement;
            }
            return null;
        }

        private static string ManualPartsWheelReadCellText(CTANGridWithControl grid, int row, int column)
        {
            if (grid.mControlTable == null || row < 0 || row >= grid.mControlTable.Length)
                return string.Empty;
            CTANObject[]? cells = grid.mControlTable[row];
            if (cells == null || column < 0 || column >= cells.Length)
                return string.Empty;
            object? cellObject = cells[column]?.mObject;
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

        private static object? ManualPartsWheelReadCellToolTip(CTANGridWithControl grid, int row, int column)
        {
            if (grid.mControlTable == null || row < 0 || row >= grid.mControlTable.Length)
                return null;
            CTANObject[]? cells = grid.mControlTable[row];
            if (cells == null || column < 0 || column >= cells.Length)
                return null;
            return (cells[column]?.mObject as FrameworkElement)?.ToolTip;
        }

        private sealed class ManualPartsWheelGridInfo
        {
            public ManualPartsWheelGridInfo(
                CTANGridWithControl grid,
                string tabHeader,
                string expanderHeader,
                string groupHeader)
            {
                Grid = grid;
                TabHeader = tabHeader ?? string.Empty;
                ExpanderHeader = expanderHeader ?? string.Empty;
                GroupHeader = groupHeader ?? string.Empty;
            }

            public CTANGridWithControl Grid { get; }
            public string TabHeader { get; }
            public string ExpanderHeader { get; }
            public string GroupHeader { get; }
        }

        private sealed class ManualPartsWheelSection
        {
            public ManualPartsWheelSection(string expanderTitle)
            {
                ExpanderTitle = expanderTitle ?? string.Empty;
            }

            public string ExpanderTitle { get; }
            public List<FrameworkElement> Rows { get; } = new List<FrameworkElement>();
        }

        private sealed class ManualPartsWheelCategory
        {
            public ManualPartsWheelCategory(string title)
            {
                Title = title;
            }

            public string Title { get; }
            public List<ManualPartsWheelSection> Sections { get; } = new List<ManualPartsWheelSection>();
            public List<FrameworkElement> Actions { get; } = new List<FrameworkElement>();
            public ManualWheelFieldGroup Fields { get; } = new ManualWheelFieldGroup();
        }

        private sealed class ManualWheelFieldAttachment
        {
            public ManualWheelFieldAttachment(
                FrameworkElement control,
                FrameworkElement sourceControl,
                bool isPresented,
                CTANContentControl? cell,
                Panel? panelParent,
                int originalIndex,
                ContentControl? contentParent,
                Decorator? decoratorParent,
                HorizontalAlignment originalHorizontalAlignment,
                VerticalAlignment originalVerticalAlignment,
                double originalMinWidth,
                Thickness originalMargin,
                object originalLocalStyle,
                Style? originalStyle,
                TextAlignment? originalTextAlignment)
            {
                Control = control;
                SourceControl = sourceControl;
                IsPresented = isPresented;
                Cell = cell;
                PanelParent = panelParent;
                OriginalIndex = originalIndex;
                ContentParent = contentParent;
                DecoratorParent = decoratorParent;
                OriginalHorizontalAlignment = originalHorizontalAlignment;
                OriginalVerticalAlignment = originalVerticalAlignment;
                OriginalMinWidth = originalMinWidth;
                OriginalMargin = originalMargin;
                OriginalLocalStyle = originalLocalStyle;
                OriginalStyle = originalStyle;
                OriginalTextAlignment = originalTextAlignment;
            }

            public FrameworkElement Control { get; }
            public FrameworkElement SourceControl { get; }
            public bool IsPresented { get; }
            public CTANContentControl? Cell { get; }
            public Panel? PanelParent { get; }
            public int OriginalIndex { get; }
            public ContentControl? ContentParent { get; }
            public Decorator? DecoratorParent { get; }
            public HorizontalAlignment OriginalHorizontalAlignment { get; }
            public VerticalAlignment OriginalVerticalAlignment { get; }
            public double OriginalMinWidth { get; }
            public Thickness OriginalMargin { get; }
            public object OriginalLocalStyle { get; }
            public Style? OriginalStyle { get; }
            public TextAlignment? OriginalTextAlignment { get; }
            public Border? InputFrame { get; set; }
        }

        /// <summary>
        /// 同一分类字段行共享的列宽：单位槽按当前有效字号计算并在组内取统一宽度，
        /// 无单位行也保留同宽空位；输入框使用统一高度。仅参与当前面板布局，无事件订阅或静态引用。
        /// </summary>
        private sealed class ManualWheelFieldGroup
        {
            private const double BaseFontSize = 13.0;
            private const double BaseMinUnitSlotWidth = 52.0;
            private const double BaseMaxUnitSlotWidth = 64.0;
            public const double BaseColumnGap = 8.0;
            public const double BaseUnitGap = 6.0;
            public const double BaseInlineLabelWidth = 148.0;
            public const double BaseMinInlineControlWidth = 110.0;
            public const double BaseMinStackedControlWidth = 90.0;
            public const double BaseInlineMinWidth = 360.0;
            public const double BaseStackedLabelGap = 4.0;

            private readonly List<ManualWheelFieldRow> mRows = new List<ManualWheelFieldRow>();
            private bool mUpdating;

            public double Scale { get; private set; } = 1.0;
            public bool Stacked { get; private set; }
            public bool UnitBelow { get; private set; }
            public double LabelWidth { get; private set; }
            public double UnitSlotWidth { get; private set; }
            public double InputHeight { get; private set; }

            public void Add(ManualWheelFieldRow row)
            {
                if (row == null)
                    return;
                mRows.Add(row);
            }

            public void UpdateLayoutMetrics(ManualWheelFieldRow requester, double width)
            {
                if (mUpdating)
                    return;
                mUpdating = true;
                try
                {
                    double scale = ResolveScale(requester);
                    double columnGap = BaseColumnGap * scale;
                    double unitGap = BaseUnitGap * scale;
                    double inlineLabelWidth = BaseInlineLabelWidth * scale;
                    double minInlineControlWidth = BaseMinInlineControlWidth * scale;
                    double minStackedControlWidth = BaseMinStackedControlWidth * scale;
                    double inlineMinWidth = BaseInlineMinWidth * scale;

                    double maxUnitNatural = 0;
                    for (int i = 0; i < mRows.Count; i++)
                    {
                        TextBlock? unit = mRows[i].UnitText;
                        if (unit == null)
                            continue;
                        unit.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        double natural = unit.DesiredSize.Width;
                        if (natural > maxUnitNatural)
                            maxUnitNatural = natural;
                    }

                    double minSlot = BaseMinUnitSlotWidth * scale;
                    double maxSlot = BaseMaxUnitSlotWidth * scale;
                    double slot = Math.Ceiling(Math.Max(minSlot, Math.Min(maxSlot, maxUnitNatural)));
                    double inlineControlWidth = width - inlineLabelWidth - columnGap - unitGap - slot;
                    bool canInline = width >= inlineMinWidth
                        && inlineControlWidth >= minInlineControlWidth;

                    bool stacked;
                    bool unitBelow;
                    double labelWidth;
                    double controlWidth;
                    double unitConstraint;
                    if (canInline)
                    {
                        stacked = false;
                        unitBelow = false;
                        labelWidth = inlineLabelWidth;
                        controlWidth = Math.Max(0, inlineControlWidth);
                        unitConstraint = slot;
                    }
                    else
                    {
                        stacked = true;
                        labelWidth = width;
                        unitBelow = width - unitGap - slot < minStackedControlWidth;
                        controlWidth = Math.Max(0, unitBelow ? width : width - unitGap - slot);
                        unitConstraint = unitBelow ? Math.Max(0, width) : slot;
                    }

                    double inputHeight = 0;
                    for (int i = 0; i < mRows.Count; i++)
                    {
                        ManualWheelFieldRow row = mRows[i];
                        row.LabelCell.Measure(new Size(Math.Max(0, labelWidth), double.PositiveInfinity));
                        row.InputHost.Measure(new Size(controlWidth, double.PositiveInfinity));
                        double rowInputHeight = row.InputHost.DesiredSize.Height;
                        if (rowInputHeight > inputHeight)
                            inputHeight = rowInputHeight;
                        TextBlock? unit = row.UnitText;
                        if (unit != null)
                            unit.Measure(new Size(Math.Max(0, unitConstraint), double.PositiveInfinity));
                    }

                    Scale = scale;
                    Stacked = stacked;
                    UnitBelow = unitBelow;
                    LabelWidth = labelWidth;
                    UnitSlotWidth = slot;
                    InputHeight = inputHeight;
                }
                finally
                {
                    mUpdating = false;
                }
            }

            private double ResolveScale(ManualWheelFieldRow requester)
            {
                double fontSize = 0;
                for (int i = 0; i < mRows.Count; i++)
                {
                    TextBlock? unit = mRows[i].UnitText;
                    if (unit == null)
                        continue;
                    double unitFontSize = unit.FontSize;
                    if (!double.IsNaN(unitFontSize) && !double.IsInfinity(unitFontSize) && unitFontSize > 0)
                    {
                        fontSize = unitFontSize;
                        break;
                    }
                }
                if (fontSize <= 0
                    && requester.TryFindResource("ShellBaseFontSize") is double baseFontSize
                    && !double.IsNaN(baseFontSize)
                    && !double.IsInfinity(baseFontSize)
                    && baseFontSize > 0)
                {
                    fontSize = baseFontSize;
                }
                if (fontSize <= 0)
                    fontSize = BaseFontSize;
                return Math.Max(0.75, fontSize / BaseFontSize);
            }
        }

        /// <summary>
        /// 单字段紧凑行：默认左侧标签（可折行）+ 帮助，右侧真实输入控件 + 单位；
        /// 宽度不足时自动改为标签在上、控件与单位在下；单位过宽时再落到控件下方。
        /// 同组行共享标签列、单位槽与输入高度，无单位行也保留同宽空位。
        /// 完全按可用宽度测量与排布，不横向滚动、不缩放字号。
        /// </summary>
        private sealed class ManualWheelFieldRow : Panel
        {
            private readonly ManualWheelFieldGroup mGroup;
            private double mMeasuredWidth = double.NaN;
            private bool mStacked;
            private double mLabelWidth;
            private bool mUnitBelow;
            private double mUnitSlotWidth;
            private double mInputHeight;
            private double mScale = 1.0;

            public ManualWheelFieldRow(
                ManualWheelFieldGroup group,
                Grid labelCell,
                FrameworkElement inputHost,
                TextBlock? unitText,
                FrameworkElement inputControl)
            {
                mGroup = group;
                LabelCell = labelCell;
                InputHost = inputHost;
                UnitText = unitText;
                InputControl = inputControl;
                UseLayoutRounding = true;
                SnapsToDevicePixels = true;
                Margin = new Thickness(0, 0, 0, 8);
                Children.Add(labelCell);
                Children.Add(inputHost);
                if (unitText != null)
                    Children.Add(unitText);
                group?.Add(this);
            }

            public FrameworkElement InputControl { get; }
            public Grid LabelCell { get; }
            public FrameworkElement InputHost { get; }
            public TextBlock? UnitText { get; }

            protected override Size MeasureOverride(Size availableSize)
            {
                double width = availableSize.Width;
                if (double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
                    width = 320.0;
                double height = MeasureLayout(width);
                return new Size(width, height);
            }

            private double MeasureLayout(double width)
            {
                mMeasuredWidth = width;
                mGroup.UpdateLayoutMetrics(this, width);
                mStacked = mGroup.Stacked;
                mUnitBelow = mGroup.UnitBelow;
                mLabelWidth = mGroup.LabelWidth;
                mUnitSlotWidth = mGroup.UnitSlotWidth;
                mInputHeight = mGroup.InputHeight;
                mScale = mGroup.Scale;

                double labelHeight = LabelCell.DesiredSize.Height;
                double unitHeight = UnitText?.DesiredSize.Height ?? 0;
                if (!mStacked)
                    return Math.Max(labelHeight, Math.Max(mInputHeight, unitHeight));

                double stackedGap = ManualWheelFieldGroup.BaseStackedLabelGap * mScale;
                if (mUnitBelow)
                {
                    double height = labelHeight + stackedGap + mInputHeight;
                    if (UnitText != null)
                        height += ManualWheelFieldGroup.BaseUnitGap * mScale + unitHeight;
                    return height;
                }
                return labelHeight + stackedGap + Math.Max(mInputHeight, unitHeight);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                double width = Math.Max(0, finalSize.Width);
                if (double.IsNaN(mMeasuredWidth) || Math.Abs(mMeasuredWidth - width) > 0.5)
                    MeasureLayout(width);

                double totalHeight = Math.Max(0, finalSize.Height);
                double labelHeight = LabelCell.DesiredSize.Height;
                double unitHeight = UnitText?.DesiredSize.Height ?? 0;

                if (!mStacked)
                {
                    LabelCell.Arrange(new Rect(
                        0,
                        Math.Max(0, (totalHeight - labelHeight) / 2),
                        mLabelWidth,
                        labelHeight));
                    double x = mLabelWidth + ManualWheelFieldGroup.BaseColumnGap * mScale;
                    double unitGap = ManualWheelFieldGroup.BaseUnitGap * mScale;
                    double controlWidth = Math.Max(0, width - x - unitGap - mUnitSlotWidth);
                    InputHost.Arrange(new Rect(
                        x,
                        Math.Max(0, (totalHeight - mInputHeight) / 2),
                        controlWidth,
                        mInputHeight));
                    if (UnitText != null)
                    {
                        UnitText.Arrange(new Rect(
                            Math.Max(0, width - mUnitSlotWidth),
                            Math.Max(0, (totalHeight - unitHeight) / 2),
                            mUnitSlotWidth,
                            unitHeight));
                    }
                    return finalSize;
                }

                double y = 0;
                LabelCell.Arrange(new Rect(0, y, width, labelHeight));
                y += labelHeight + ManualWheelFieldGroup.BaseStackedLabelGap * mScale;
                double stackedUnitGap = ManualWheelFieldGroup.BaseUnitGap * mScale;
                if (mUnitBelow)
                {
                    InputHost.Arrange(new Rect(0, y, width, mInputHeight));
                    y += mInputHeight;
                    if (UnitText != null)
                    {
                        y += stackedUnitGap;
                        UnitText.Arrange(new Rect(0, y, width, unitHeight));
                    }
                    return finalSize;
                }

                double valueWidth = Math.Max(0, width - stackedUnitGap - mUnitSlotWidth);
                double rowHeight = Math.Max(mInputHeight, unitHeight);
                InputHost.Arrange(new Rect(
                    0,
                    y + Math.Max(0, (rowHeight - mInputHeight) / 2),
                    valueWidth,
                    mInputHeight));
                if (UnitText != null)
                {
                    UnitText.Arrange(new Rect(
                        Math.Max(0, width - mUnitSlotWidth),
                        y + Math.Max(0, (rowHeight - unitHeight) / 2),
                        mUnitSlotWidth,
                        unitHeight));
                }
                return finalSize;
            }
        }
    }
}
