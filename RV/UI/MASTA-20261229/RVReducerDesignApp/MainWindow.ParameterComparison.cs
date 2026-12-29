using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private readonly List<(Border Cell, CTANBasicContentPageObj Page, bool Header, string Brush)> mCompactComparisonColumns = new();

        private void BuildGearComparisonOverview()
        {
            var pair = mRVElementSet.mInvGearPair;
            var sun = pair.mGears[0]; var planet = pair.mGears[1];
            CompactNote("点击列标题选择零件，右侧编辑；对比数据同步更新。");

            var table = new Grid();
            AutomationProperties.SetAutomationId(table, "GearParameterComparison");
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            table.ColumnDefinitions.Add(new ColumnDefinition()); table.ColumnDefinitions.Add(new ColumnDefinition());
            void Cell(int row, int column, UIElement content, CTANBasicContentPageObj? page = null, bool header = false)
            {
                while (table.RowDefinitions.Count <= row) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var cell = new Border { Child = content, Padding = new Thickness(column == 0 ? 9 : 5, header ? 8 : 7, column == 0 ? 5 : 9, header ? 8 : 7),
                    BorderThickness = new Thickness(column == 0 ? 0 : 1, 0, 0, 1) };
                cell.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                cell.SetResourceReference(Border.BackgroundProperty, header ? "ShellSoftBrush" : row % 2 == 0 ? "ShellSoftBrush" : "ShellSurfaceBrush");
                if (page != null)
                {
                    string brush = column == 1 ? "ShellGearSunInkBrush" : "ShellGearPlanetInkBrush";
                    mCompactComparisonColumns.Add((cell, page, header, brush));
                    cell.Tag = row;
                }
                Grid.SetRow(cell, row); Grid.SetColumn(cell, column); table.Children.Add(cell);
            }
            var caption = CompactText("参数 / 单位", true); caption.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            Cell(0, 0, caption, header: true);
            Cell(0, 1, ComparisonObjectButton("太阳轮", sun, "ShellModelIconGearGeometry", "ShellGearSunInkBrush"), sun, true);
            Cell(0, 2, ComparisonObjectButton("行星轮", planet, "ShellModelIconGearGeometry", "ShellGearPlanetInkBrush"), planet, true);
            var rows = new[] { ("齿数", ""), ("设计齿宽", "mm"), ("齿廓变位系数", ""), ("齿顶高系数", ""), ("顶隙系数", ""), ("齿根圆角系数", "") };
            for (int index = 0; index < rows.Length; index++)
            {
                var field = rows[index];
                var label = new StackPanel(); label.Children.Add(CompactText(field.Item1));
                if (!string.IsNullOrEmpty(field.Item2))
                {
                    var unit = CompactText(field.Item2); unit.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                    label.Children.Add(unit);
                }
                Cell(index + 1, 0, label);
                foreach (int col in new[] { 1, 2 })
                {
                    var page = col == 1 ? sun : planet;
                    var value = CompactText(CompactValue(page, field.Item1)); value.HorizontalAlignment = HorizontalAlignment.Right;
                    value.SetResourceReference(TextBlock.FontFamilyProperty, "ShellNumberFontFamily");
                    AutomationProperties.SetAutomationId(value, "Compare/" + (col == 1 ? "sun/" : "planet/") + field.Item1);
                    mCompactValues.Add((value, () => CompactValue(page, field.Item1)));
                    Cell(index + 1, col, value, page);
                }
            }
            AddComparisonSection("零件参数", "ShellIconPairGeometry", table, "只读");

            var common = new StackPanel();
            AddComparisonValue(common, "法向模数", "mm", () => CompactValue(sun, "法向模数"));
            AddComparisonValue(common, "压力角", "°", () => CompactValue(sun, "压力角"));
            common.Children.Add(ComparisonAction("编辑齿轮副共用参数", pair));
            AddComparisonSection("共用几何", "ShellIconSettingsGeometry", common);

            var load = new StackPanel();
            AddComparisonValue(load, "转速", "r/min", () => CompactValue(pair.mTorque, "转速"));
            AddComparisonValue(load, "扭矩", "N·m", () => CompactValue(pair.mTorque, "扭矩"));
            load.Children.Add(ComparisonAction("编辑载荷与转速", pair.mTorque));
            AddComparisonSection("太阳轮载荷", "ShellModelIconLoadGeometry", load);
        }

        private Button ComparisonObjectButton(string title, CTANBasicContentPageObj page, string icon, string brush)
        {
            var content = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
            var glyph = new Path { Width = 16, Height = 16, Stretch = Stretch.Uniform, StrokeThickness = 1.2,
                StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(0, 0, 0, 4) };
            glyph.SetResourceReference(Path.DataProperty, icon); glyph.SetResourceReference(Path.StrokeProperty, brush);
            content.Children.Add(glyph);
            var text = CompactText(title, true); text.HorizontalAlignment = HorizontalAlignment.Center;
            text.SetResourceReference(TextBlock.ForegroundProperty, brush); content.Children.Add(text);
            var button = new Button { Content = content, Padding = new Thickness(1), ToolTip = "选择" + title + "，在右侧编辑原参数" };
            button.SetResourceReference(StyleProperty, "ShellToolButtonStyle");
            AutomationProperties.SetAutomationId(button, "WorkspaceSelect/" + title);
            AutomationProperties.SetName(button, title);
            button.Click += (_, _) => OpenShellModule("gear", page, true, routeToAssembly: false);
            return button;
        }

        private Button ComparisonAction(string title, CTANBasicContentPageObj page)
        {
            var button = new Button { Content = title + "  ›", HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(3, 3, 3, 4) };
            button.SetResourceReference(StyleProperty, "ShellToolButtonStyle");
            AutomationProperties.SetName(button, title);
            button.Click += (_, _) => OpenShellModule("gear", page, true, routeToAssembly: false);
            return button;
        }

        private void AddComparisonSection(string title, string icon, UIElement content, string? hint = null)
        {
            var heading = new DockPanel();
            if (hint != null)
            {
                var note = CompactText(hint); note.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                DockPanel.SetDock(note, Dock.Right); heading.Children.Add(note);
            }
            var glyph = new Path { Width = 15, Height = 15, Stretch = Stretch.Uniform, StrokeThickness = 1.3, Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center };
            glyph.SetResourceReference(Path.DataProperty, icon); glyph.SetResourceReference(Path.StrokeProperty, "ShellAccentBrush");
            DockPanel.SetDock(glyph, Dock.Left); heading.Children.Add(glyph); heading.Children.Add(CompactText(title, true));
            var body = new DockPanel(); var head = CompactHeading(heading); DockPanel.SetDock(head, Dock.Top);
            body.Children.Add(head); body.Children.Add(content);
            var card = CompactFrame(body); card.Margin = new Thickness(0, 0, 0, 12);
            mCompactOverviewBody!.Children.Add(card);
        }

        private void AddComparisonValue(StackPanel panel, string label, string unit, Func<string> value)
        {
            var row = new Grid { Margin = new Thickness(9, 7, 9, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(CompactText(label));
            var data = CompactText(""); data.FontWeight = FontWeights.SemiBold;
            Grid.SetColumn(data, 1); row.Children.Add(data);
            mCompactValues.Add((data, () => value() + " " + unit));
            panel.Children.Add(row);
        }

        private void RefreshCompactComparisonSelection()
        {
            foreach (var field in mCompactComparisonColumns)
            {
                bool selected = ReferenceEquals(field.Page, mSelectedPageObject);
                field.Cell.SetResourceReference(Border.BackgroundProperty, selected ? "ShellAccentSoftBrush" : field.Header ? "ShellSoftBrush"
                    : field.Cell.Tag is int row && row % 2 == 0 ? "ShellSoftBrush" : "ShellSurfaceBrush");
                field.Cell.SetResourceReference(Border.BorderBrushProperty, selected && field.Header ? "ShellAccentBrush" : "ShellLineBrush");
                field.Cell.BorderThickness = new Thickness(1, 0, 0, selected && field.Header ? 2 : 1);
            }
        }
    }
}
