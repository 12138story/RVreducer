using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace RVReducerDesignApp.Views
{
    internal sealed partial class ShellMainBearingWorkspace
    {
        // 只重排主轴承。保留每种轴承原有的输入控件、字段表和类型切换内容。
        internal static void InstallSide(CTANBearing bearing, CTANScrollPage viewport,
            ComboBox type, ContentControl editor, Button import, Button recommend, Button compute, TextBox life)
        {
            var root = bearing.mInputPageGrid;
            if (root.Tag is SideLayout) return;
            root.Tag = new SideLayout();
            root.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
            foreach (var element in new FrameworkElement[] { type, import, recommend, compute, life })
                DetachFromParent(element);
            foreach (UIElement element in root.Children)
                if (element != editor) element.Visibility = Visibility.Collapsed;
            root.SetBinding(FrameworkElement.WidthProperty, new Binding("ViewportWidth")
                { Source = viewport, Converter = new ViewportInsetConverter(32), Mode = BindingMode.OneWay });
            root.MaxWidth = 1390;
            root.Margin = new Thickness(12, 10, 12, 12);
            root.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var row in root.RowDefinitions) row.Height = GridLength.Auto;
            editor.HorizontalContentAlignment = HorizontalAlignment.Stretch;

            var toolbar = new WrapPanel { Orientation = Orientation.Horizontal };
            var label = SectionTitle("轴承类型");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(2, 0, 16, 0);
            toolbar.Children.Add(label);
            ApplyCardComboBoxStyle(type);
            var select = CreateCard(type);
            select.SetResourceReference(FrameworkElement.WidthProperty, "ShellBearingTypeSelectorWidth");
            select.Padding = new Thickness(9, 1, 6, 1);
            toolbar.Children.Add(select);
            foreach (var action in new[] { import, recommend, compute })
            {
                action.ClearValue(Control.ForegroundProperty);
                action.ClearValue(Control.BackgroundProperty);
                action.ClearValue(Control.BorderBrushProperty);
                action.ClearValue(Control.FontSizeProperty);
                action.Style = (Style)Application.Current.FindResource(action == compute ? "ShellPrimaryButtonStyle" : "ShellToolButtonStyle");
                action.Padding = new Thickness(14, 6, 14, 6);
                action.Margin = new Thickness(12, 0, 0, 0);
                if (action == compute) DockPanel.SetDock(action, Dock.Right);
                toolbar.Children.Add(action);
            }
            recommend.Content = "单侧轴承推荐";
            recommend.ToolTip = "根据本侧输入的转速、载荷和预期寿命推荐轴承";
            ApplyCardTextBoxStyle(life);
            life.Width = double.NaN;
            life.MinWidth = 66;
            life.VerticalAlignment = VerticalAlignment.Center;
            life.SetResourceReference(Control.ForegroundProperty, "ShellAccentBrush");
            life.MaxWidth = 190;
            DockPanel.SetDock(life, Dock.Right);

            var result = CreateText("单侧寿命", "ShellBaseFontSize", "ShellMutedBrush", FontWeights.Medium, false);
            result.VerticalAlignment = VerticalAlignment.Center;
            result.Margin = new Thickness(8, 0, 2, 0);
            DockPanel.SetDock(result, Dock.Right);
            toolbar.Children.Add(result);
            toolbar.Children.Add(life);
            root.Children.Add(CreateCard(toolbar));

            for (int i = 0; i < 4; i++)
            {
                var grid = bearing.mBearingInputGridList[i];
                grid.RowDefinitions.Clear();
                grid.ColumnDefinitions.Clear();
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var sections = bearing.mBearingInputGridTable[i];
                for (int j = 0; j < sections.Length; j++)
                {
                    var section = sections[j];
                    var fields = ReadSourceFields(section);
                    var stack = new StackPanel();
                    stack.Children.Add(SectionTitle(new[] { "额定载荷与系数", "结构尺寸", "寿命计算工况", "轴承定位" }[j]));
                    foreach (var field in fields)
                    {
                        var input = field.Control;
                        DetachFromParent(input);
                        if (input is TextBox text) ApplyCardTextBoxStyle(text);
                        if (input is ComboBox combo) ApplyCardComboBoxStyle(combo);
                        input.VerticalAlignment = VerticalAlignment.Center;
                        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                        row.ColumnDefinitions.Add(new ColumnDefinition());
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
                        var name = CreateText(field.Label, "ShellBaseFontSize", "ShellInkBrush", FontWeights.Normal, true);
                        name.VerticalAlignment = VerticalAlignment.Center;
                        row.Children.Add(name);
                        var fieldBox = new DockPanel();
                        if (!string.IsNullOrWhiteSpace(field.Unit))
                        {
                            var unit = CreateText(field.Unit, "ShellAuxFontSize", "ShellMutedBrush", FontWeights.Normal, false);
                            ShellUnitDisplay.Attach(unit, field.Unit);
                            unit.Margin = new Thickness(10, 0, 0, 0);
                            unit.VerticalAlignment = VerticalAlignment.Center;
                            DockPanel.SetDock(unit, Dock.Right);
                            fieldBox.Children.Add(unit);
                        }
                        fieldBox.Children.Add(input);
                        var box = CreateCard(fieldBox);
                        box.Padding = new Thickness(10, 2, 10, 2);
                        box.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterValueMinHeight");
                        Grid.SetColumn(box, 1);
                        row.Children.Add(box);
                        stack.Children.Add(row);
                    }
                    section.mGroupBox.Visibility = Visibility.Collapsed;
                    var card = CreateCard(stack);
                    card.Padding = new Thickness(18, 13, 18, 12);
                    card.Margin = new Thickness(j % 2 == 0 ? 0 : 6, 12, j % 2 == 0 ? 6 : 0, 0);
                    Grid.SetRow(card, j / 2);
                    Grid.SetColumn(card, j % 2);
                    grid.Children.Add(card);
                    int sectionIndex = j;
                    void FitEditor()
                    {
                        bool compact = viewport.ActualHeight < 555 && viewport.ActualWidth >= 990 * UiAppearanceManager.Current.Scale;
                        bool narrow = viewport.ActualWidth < 700 * UiAppearanceManager.Current.Scale;
                        grid.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                        grid.ColumnDefinitions[2].Width = compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                        while (grid.RowDefinitions.Count <= (narrow ? sectionIndex : sectionIndex / 2))
                            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        Grid.SetRow(card, narrow ? sectionIndex : compact ? (sectionIndex == 3 ? 1 : 0) : sectionIndex / 2);
                        Grid.SetColumn(card, narrow ? 0 : compact ? Math.Min(sectionIndex, 2) : sectionIndex % 2);
                        Grid.SetRowSpan(card, compact && sectionIndex < 2 ? 2 : 1);
                        card.Margin = narrow ? new Thickness(0, 6, 0, 0) : compact ? new Thickness(sectionIndex == 0 ? 0 : 9, 8, 0, 0)
                            : new Thickness(sectionIndex % 2 == 0 ? 0 : 6, 12, sectionIndex % 2 == 0 ? 6 : 0, 0);
                        card.Padding = compact ? new Thickness(11, 7, 11, 7) : new Thickness(18, 13, 18, 12);
                        foreach (var item in stack.Children)
                            if (item is Grid line)
                                line.Margin = new Thickness(0, compact ? 1 : 3, 0, compact ? 1 : 3);
                    }
                    void Resize(object sender, SizeChangedEventArgs args) => FitEditor();
                    card.Loaded += (_, _) => { viewport.SizeChanged -= Resize; viewport.SizeChanged += Resize; FitEditor(); };
                    card.Unloaded += (_, _) => viewport.SizeChanged -= Resize;
                }
            }
        }

        private sealed class SideLayout { }
    }
}
