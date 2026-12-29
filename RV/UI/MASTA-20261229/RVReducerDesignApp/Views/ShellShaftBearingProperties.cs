using System.Runtime.CompilerServices;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace RVReducerDesignApp.Views
{
    /// <summary>Compact presentation of existing shaft-support fields, retaining exact input instances.</summary>
    internal static class ShellShaftBearingProperties
    {
        private static readonly ConditionalWeakTable<CTANBearing, object> installed = new();

        internal static void Install(CTANBearing bearing)
        {
            if (installed.TryGetValue(bearing, out _)) return;
            bearing.mInputPageGrid.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
            // Reflow the original type/import and recommendation/life commands without duplicating handlers.
            foreach (int rowIndex in new[] { 0, 2 })
            {
                var actions = new WrapPanel { Margin = new Thickness(0, 3, 0, 3) };
                var sourceGrids = bearing.mInputPageGrid.Children.OfType<CTANGridWithControl>()
                    .Where(grid => Grid.GetRow(grid) == rowIndex).ToArray();
                foreach (var sourceGrid in sourceGrids)
                {
                    foreach (Control control in ReadActions(sourceGrid).ToArray())
                    {
                        ShellResultSummary.DetachElementFromParent(control);
                        control.Margin = new Thickness(0, 0, 7, 3);
                        control.ClearValue(Control.ForegroundProperty);
                        control.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
                        if (control is Button button)
                        {
                            button.SetResourceReference(FrameworkElement.StyleProperty, "ShellToolButtonStyle");
                            button.Padding = new Thickness(7, 4, 7, 4);
                        }
                        else if (control is ComboBox combo)
                        {
                            combo.SetResourceReference(FrameworkElement.StyleProperty, "ShellParameterCardComboBoxStyle");
                            combo.Width = 180;
                            combo.SetResourceReference(Control.BackgroundProperty, "ShellSurfaceBrush");
                        }
                        else if (control is TextBox text && text.IsReadOnly)
                        {
                            text.Background = Brushes.Transparent;
                            text.BorderThickness = new Thickness(0);
                            text.SetResourceReference(Control.FontSizeProperty, "ShellParamLabelFontSize");
                        }
                        actions.Children.Add(control);
                    }
                    sourceGrid.Visibility = Visibility.Collapsed;
                }
                Grid.SetRow(actions, rowIndex);
                bearing.mInputPageGrid.Children.Add(actions);
            }
            // Custom bearing has a separate existing editor; it remains unchanged.
            for (int type = 0; type < 4; type++)
            {
                var host = bearing.mBearingInputGridList[type];
                var sections = bearing.mBearingInputGridTable[type];
                foreach (UIElement child in host.Children) child.Visibility = Visibility.Collapsed;
                host.RowDefinitions.Clear();
                host.ColumnDefinitions.Clear();
                host.ColumnDefinitions.Add(new ColumnDefinition());
                for (int section = 0; section < sections.Length; section++)
                {
                    host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var group = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
                    var heading = new TextBlock
                    {
                        Text = new[] { "额定载荷与系数", "结构尺寸", "寿命工况", "定位参数" }[section],
                        FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4)
                    };
                    heading.SetResourceReference(TextBlock.ForegroundProperty, "ShellNavTitleBrush");
                    heading.SetResourceReference(TextBlock.FontSizeProperty, "ShellParamLabelFontSize");
                    group.Children.Add(heading);
                    var fields = sections[section].mControlTable;
                    for (int row = 1; row < fields.Length; row++)
                    {
                        var cells = fields[row];
                        if (cells == null || cells.Length < 3 || cells[2]?.mObject is not Control editor
                            || (editor is not TextBox && editor is not ComboBox)) continue;
                        string label = (cells[0]?.mObject as TextBox)?.Text ?? "";
                        string unit = (cells[1]?.mObject as TextBox)?.Text ?? "";
                        if (string.IsNullOrWhiteSpace(label)) continue;
                        ShellResultSummary.DetachElementFromParent(editor);
                        editor.Margin = new Thickness(0);
                        editor.Padding = new Thickness(0);
                        editor.Background = Brushes.Transparent;
                        editor.BorderThickness = new Thickness(0);
                        editor.VerticalContentAlignment = VerticalAlignment.Center;
                        editor.HorizontalAlignment = HorizontalAlignment.Stretch;
                        editor.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
                        editor.SetResourceReference(Control.FontSizeProperty, "ShellInputValueFontSize");
                        if (editor is TextBox text) text.TextAlignment = TextAlignment.Right;
                        if (editor is ComboBox combo)
                        {
                            combo.SetResourceReference(FrameworkElement.StyleProperty, "ShellParameterCardComboBoxStyle");
                            ShellParameterCards.EnsureCardComboBoxClickBridge(combo);
                        }
                        var name = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, ToolTip = label };
                        name.SetResourceReference(TextBlock.FontSizeProperty, "ShellParamLabelFontSize");
                        name.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
                        var values = new DockPanel();
                        if (!string.IsNullOrWhiteSpace(unit))
                        {
                            var suffix = new TextBlock { Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                            suffix.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
                            suffix.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                            ShellUnitDisplay.Attach(suffix, unit);
                            DockPanel.SetDock(suffix, Dock.Right);
                            values.Children.Add(suffix);
                        }
                        values.Children.Add(editor);
                        var box = new Border { Child = values };
                        box.SetResourceReference(FrameworkElement.StyleProperty, "ShellParameterCardValueBoxStyle");
                        var property = ShellPropertyRow.Create(name, box);
                        property.Margin = new Thickness(0, 0, 0, 3);
                        AutomationProperties.SetName(editor, label);
                        group.Children.Add(property);
                    }
                    Grid.SetRow(group, section);
                    host.Children.Add(group);
                }
            }
            installed.Add(bearing, new object());
        }

        private static IEnumerable<Control> ReadActions(Panel panel)
        {
            foreach (UIElement child in panel.Children.OfType<UIElement>().OrderBy(Grid.GetColumn))
            {
                if (child is Control control) yield return control;
                else if (child is Panel nested)
                    foreach (Control action in ReadActions(nested)) yield return action;
            }
        }
    }
}
