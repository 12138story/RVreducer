using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// M2-C：摆线针轮副总览（24 项）、针轮（9 项）、摆线轮 A/B（各 12 项）与太阳轮载荷（3 项）
    /// 的显示层参数卡片。原输入控件、原 CTANGridWithControl、原绑定、mControlTable、树节点与支承父子关系全部保留；
    /// 新显示控件复制原绑定/枚举/属性，仅用于显示与编辑同一模型对象，不新增字段、不改变算法或保存结构。
    /// </summary>
    internal static class ShellCycloidParameterCards
    {
        private const double CardViewportInset = 24.0;
        private const double PairOverviewPanelHorizontalMargin = 8.0;
        private const double PairOverviewMaxGridWidth = 1500.0;
        private const double PairOverviewViewportInset = CardViewportInset + 32.0;
        private const double CompactOverviewRowGap = 4.0;
        private const double CompactOverviewFigureSlotMinHeight = 160.0;

        private static readonly ConditionalWeakTable<CTANBasicContentPageObj, object> sInstalled = new();
        private static readonly CompactOverviewColumnWidthConverter sOverviewColumnWidthConverter = new();

        private enum CardOwnerKind
        {
            Neutral,
            Sun,
            Planet
        }

        private enum CycloidObjectKind
        {
            Pinwheel,
            CycloidA,
            CycloidB
        }

        public static void Install(
            CTANRVSet? rvSet,
            CTANScrollPage? viewport,
            Action<ShellParameterEntry>? openParameterHelp)
        {
            if (rvSet == null || viewport == null || openParameterHelp == null)
                return;

            CTANCycloidGearPair? pair = rvSet.mCycloidGearPair;
            if (pair != null)
            {
                InstallPairOverview(pair, rvSet, viewport, openParameterHelp);
                if (pair.mGear != null)
                    InstallSinglePage(pair.mGear, rvSet, viewport, openParameterHelp, CycloidObjectKind.Pinwheel);
                if (pair.mCycloidPinionList != null)
                {
                    if (pair.mCycloidPinionList.Length > 0 && pair.mCycloidPinionList[0] != null)
                        InstallSinglePage(pair.mCycloidPinionList[0], rvSet, viewport, openParameterHelp, CycloidObjectKind.CycloidA);
                    if (pair.mCycloidPinionList.Length > 1 && pair.mCycloidPinionList[1] != null)
                        InstallSinglePage(pair.mCycloidPinionList[1], rvSet, viewport, openParameterHelp, CycloidObjectKind.CycloidB);
                }
            }

            CTANTorque? torque = rvSet.mInvGearPair?.mTorque;
            if (torque != null)
                InstallTorque(torque, rvSet, viewport, openParameterHelp);
        }

        private static void InstallPairOverview(
            CTANCycloidGearPair pair,
            CTANRVSet rvSet,
            CTANScrollPage viewport,
            Action<ShellParameterEntry> openParameterHelp)
        {
            if (sInstalled.TryGetValue(pair, out _))
                return;
            if (pair.mInputPageGrid == null)
                return;

            List<CTANGridWithControl> grids = FindInputGrids(pair.mInputPageGrid);
            if (grids.Count == 0)
                return;

            CTANCycloidPinion? pinionA = pair.mCycloidPinionList != null && pair.mCycloidPinionList.Length > 0
                ? pair.mCycloidPinionList[0]
                : null;
            CTANCycloidPinion? pinionB = pair.mCycloidPinionList != null && pair.mCycloidPinionList.Length > 1
                ? pair.mCycloidPinionList[1]
                : null;

            CTANGridWithControl? gearGrid = null;
            CTANGridWithControl? pinionAGrid = null;
            CTANGridWithControl? pinionBGrid = null;
            foreach (CTANGridWithControl grid in grids)
            {
                if (gearGrid == null
                    && (GridBindsToDict(grid, pair.mGear?.mDataStorageDict)
                        || HeaderContains(grid, "针轮")))
                {
                    gearGrid = grid;
                    continue;
                }
                if (pinionAGrid == null
                    && (GridBindsToDict(grid, pinionA?.mDataStorageDict)
                        || HeaderContains(grid, "摆线轮0")))
                {
                    pinionAGrid = grid;
                    continue;
                }
                if (pinionBGrid == null
                    && (GridBindsToDict(grid, pinionB?.mDataStorageDict)
                        || HeaderContains(grid, "摆线轮1")))
                {
                    pinionBGrid = grid;
                }
            }

            if (gearGrid == null && pinionAGrid == null && pinionBGrid == null)
                return;

            string objectDisplayName = GetDisplayName(rvSet, pair);
            string pinwheelName = GetDisplayName(rvSet, pair.mGear);
            string pinionAName = pinionA != null ? GetDisplayName(rvSet, pinionA) : "摆线轮 A";
            string pinionBName = pinionB != null ? GetDisplayName(rvSet, pinionB) : "摆线轮 B";

            StackPanel contentWrap = CreateContentWrap(pair.mGear ?? (CTANBasicContentPageObj)pair);
            var overviewPanels = new List<Border>();
            var overviewRoot = new StackPanel
            {
                Name = "EngineeringCycloidOverview",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Top
            };
            TextBlock overviewNote = CreateText(
                "针轮齿数比摆线轮多 1；针轮使用系数/弹性模量、A/B 几何与工况参数按原模型同步；定位参数分别在对应单轮页设置。",
                "ShellAuxFontSize",
                "ShellGearSubtitleBrush",
                FontWeights.Normal,
                wrap: true);
            overviewNote.Margin = new Thickness(
                PairOverviewPanelHorizontalMargin,
                0,
                PairOverviewPanelHorizontalMargin,
                10);
            overviewRoot.Children.Add(overviewNote);

            if (gearGrid != null && pair.mGear != null)
            {
                List<BuiltCard> cards = BuildCardsFromGrid(
                    pair, objectDisplayName, gearGrid, pair.mGear,
                    CardOwnerKind.Neutral, pinwheelName, pinwheelName, openParameterHelp,
                    compactOverview: true);
                if (cards.Count > 0)
                {
                    Border panel = CreateOverviewPanel(
                        CardOwnerKind.Neutral, pair.mGear, pinwheelName,
                        "几何参数 · " + cards.Count + " 项",
                        out StackPanel content);
                    content.Children.Add(BuildCompactOverviewRows(cards));
                    content.Children.Add(CreateOverviewFigureSlot(rvSet, pair));
                    overviewPanels.Add(panel);
                }
            }

            if (pinionAGrid != null && pinionA != null)
            {
                List<BuiltCard> cards = BuildCardsFromGrid(
                    pair, objectDisplayName, pinionAGrid, pinionA,
                    CardOwnerKind.Sun, pinionAName, pinionAName, openParameterHelp,
                    compactOverview: true);
                if (cards.Count > 0)
                {
                    Border panel = CreateOverviewPanel(
                        CardOwnerKind.Sun, pinionA, pinionAName,
                        "几何/工况参数 · " + cards.Count + " 项",
                        out StackPanel content);
                    content.Children.Add(BuildCompactOverviewRows(cards));
                    overviewPanels.Add(panel);
                }
            }

            if (pinionBGrid != null && pinionB != null)
            {
                List<BuiltCard> cards = BuildCardsFromGrid(
                    pair, objectDisplayName, pinionBGrid, pinionB,
                    CardOwnerKind.Planet, pinionBName, pinionBName, openParameterHelp,
                    compactOverview: true);
                if (cards.Count > 0)
                {
                    Border panel = CreateOverviewPanel(
                        CardOwnerKind.Planet, pinionB, pinionBName,
                        "几何/工况参数 · " + cards.Count + " 项",
                        out StackPanel content);
                    content.Children.Add(BuildCompactOverviewRows(cards));
                    overviewPanels.Add(panel);
                }
            }

            if (overviewPanels.Count > 0)
            {
                var overviewGrid = new ShellParameterCardPanel
                {
                    Name = "CycloidPairOverviewColumns",
                    MaxColumns = 3,
                    MinItemWidth = 300,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Top
                };
                foreach (Border panel in overviewPanels)
                {
                    panel.Margin = new Thickness(0, 0, 0, 8);
                    overviewGrid.Children.Add(panel);
                }
                overviewRoot.SetBinding(
                    FrameworkElement.WidthProperty,
                    new Binding("ViewportWidth")
                    {
                        Source = viewport,
                        Mode = BindingMode.OneWay,
                        Converter = new PairOverviewViewportWidthConverter(
                            PairOverviewViewportInset,
                            0,
                            PairOverviewMaxGridWidth)
                    });
                overviewRoot.Children.Add(overviewGrid);
                contentWrap.Children.Add(overviewRoot);
                AttachCardRoot(pair, contentWrap, viewport);
                return;
            }

            AttachCardRoot(pair, contentWrap, viewport);
        }

        private static void InstallSinglePage(
            CTANBasicContentPageObj pageObject,
            CTANRVSet rvSet,
            CTANScrollPage viewport,
            Action<ShellParameterEntry> openParameterHelp,
            CycloidObjectKind kind)
        {
            if (sInstalled.TryGetValue(pageObject, out _))
                return;
            if (pageObject.mInputPageGrid == null)
                return;
            if (pageObject.mInputGridList == null || pageObject.mInputGridList.Length < 2)
                return;

            CTANGridWithControl? geometryGrid = pageObject.mInputGridList[0];
            CTANGridWithControl? locateGrid = pageObject.mInputGridList[1];
            string objectDisplayName = GetDisplayName(rvSet, pageObject);

            CardOwnerKind style;
            string title;
            string subtitle;
            string? note;
            switch (kind)
            {
                case CycloidObjectKind.Pinwheel:
                    style = CardOwnerKind.Neutral;
                    title = string.IsNullOrWhiteSpace(objectDisplayName) ? "针轮" : objectDisplayName;
                    subtitle = "几何参数 · 定位参数";
                    note = "针轮齿数比摆线轮多 1；使用系数和弹性模量同步。";
                    break;
                case CycloidObjectKind.CycloidA:
                    style = CardOwnerKind.Sun;
                    title = string.IsNullOrWhiteSpace(objectDisplayName) ? "摆线轮 A" : objectDisplayName;
                    subtitle = "几何参数 · 定位参数";
                    note = "几何与工况参数与另一摆线轮同步；定位参数分别设置。";
                    break;
                default:
                    style = CardOwnerKind.Planet;
                    title = string.IsNullOrWhiteSpace(objectDisplayName) ? "摆线轮 B" : objectDisplayName;
                    subtitle = "几何参数 · 定位参数";
                    note = "几何与工况参数与另一摆线轮同步；定位参数分别设置。";
                    break;
            }

            List<BuiltCard> geometryCards = geometryGrid != null
                ? BuildCardsFromGrid(pageObject, objectDisplayName, geometryGrid, pageObject, style, title, title, openParameterHelp)
                : new List<BuiltCard>();
            List<BuiltCard> locateCards = locateGrid != null
                ? BuildCardsFromGrid(pageObject, objectDisplayName, locateGrid, pageObject, style, title, title, openParameterHelp)
                : new List<BuiltCard>();

            StackPanel contentWrap = CreateContentWrap(pageObject);
            Border panel = CreatePanelShell(style, pageObject, title,
                subtitle + " · " + (geometryCards.Count + locateCards.Count) + " 项",
                note, out StackPanel content);
            if (geometryCards.Count > 0)
                content.Children.Add(BuildGroup("几何参数 · " + geometryCards.Count + " 项", geometryCards));
            if (locateCards.Count > 0)
                content.Children.Add(BuildGroup("定位参数 · " + locateCards.Count + " 项", locateCards));
            contentWrap.Children.Add(panel);
            AttachCardRoot(pageObject, contentWrap, viewport);
        }

        private static void InstallTorque(
            CTANTorque torque,
            CTANRVSet rvSet,
            CTANScrollPage viewport,
            Action<ShellParameterEntry> openParameterHelp)
        {
            if (sInstalled.TryGetValue(torque, out _))
                return;
            if (torque.mInputPageGrid == null)
                return;
            if (torque.mInputGridList == null || torque.mInputGridList.Length == 0)
                return;
            CTANGridWithControl? grid = torque.mInputGridList[0];
            if (grid == null)
                return;

            string objectDisplayName = GetDisplayName(rvSet, torque);
            if (string.IsNullOrWhiteSpace(objectDisplayName))
                objectDisplayName = "太阳轮载荷";
            List<BuiltCard> cards = BuildCardsFromGrid(
                torque, objectDisplayName, grid, torque,
                CardOwnerKind.Sun, "太阳轮载荷", "太阳轮载荷", openParameterHelp);
            if (cards.Count == 0)
                return;

            StackPanel contentWrap = CreateContentWrap(torque);
            Border panel = CreatePanelShell(
                CardOwnerKind.Sun, torque, "太阳轮载荷",
                "载荷输入 · " + cards.Count + " 项",
                "用于太阳轮受载工况，区别于整机输出力矩与转速。",
                out StackPanel content);
            content.Children.Add(BuildGroup(null, cards));
            contentWrap.Children.Add(panel);
            AttachCardRoot(torque, contentWrap, viewport);
        }

        private static List<BuiltCard> BuildCardsFromGrid(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            CTANGridWithControl grid,
            CTANBasicContentPageObj dataContext,
            CardOwnerKind kind,
            string ownerText,
            string ownerOverride,
            Action<ShellParameterEntry> openParameterHelp,
            bool compactOverview = false)
        {
            var cards = new List<BuiltCard>();
            if (grid.mControlTable == null)
                return cards;

            int rowCount = grid.mControlTable.Length;
            for (int row = 1; row < rowCount; row++)
            {
                string label = ReadDisplayCellText(grid, row, 0).Trim();
                if (string.IsNullOrWhiteSpace(label))
                    continue;
                FrameworkElement? sourceControl = GetGridInputControl(grid, row);
                if (sourceControl == null)
                    continue;
                string unit = ReadDisplayCellText(grid, row, 1).Trim();
                object? labelToolTip = ReadCellToolTip(grid, row, 0);
                BuiltCard? card = BuildFieldCard(
                    pageObject, objectDisplayName, label, unit, labelToolTip,
                    sourceControl, dataContext, kind, ownerText, openParameterHelp, compactOverview);
                if (card == null)
                    continue;
                ShellVisibleParameterRegistry.Register(pageObject, sourceControl, card.Control, ownerOverride);
                cards.Add(card);
            }
            return cards;
        }

        private static BuiltCard? BuildFieldCard(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            string label,
            string unit,
            object? labelToolTip,
            FrameworkElement sourceControl,
            CTANBasicContentPageObj dataContext,
            CardOwnerKind kind,
            string ownerText,
            Action<ShellParameterEntry> openParameterHelp,
            bool compactOverview = false)
        {
            if (compactOverview)
            {
                return BuildCompactOverviewRow(
                    pageObject, objectDisplayName, label, unit, labelToolTip,
                    sourceControl, dataContext, kind, ownerText, openParameterHelp);
            }

            FrameworkElement? presentedControl = CreatePresentedControl(sourceControl);
            if (presentedControl == null)
                return null;
            presentedControl.DataContext = dataContext;

            string inkKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedInkBrush",
                CardOwnerKind.Sun => "ShellGearSunInkBrush",
                _ => "ShellGearPlanetInkBrush"
            };
            string boxStyleKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedValueBoxStyle",
                CardOwnerKind.Sun => "ShellGearSunValueBoxStyle",
                _ => "ShellGearPlanetValueBoxStyle"
            };
            string fieldBrushKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedFieldBrush",
                CardOwnerKind.Sun => "ShellGearSunFieldBrush",
                _ => "ShellGearPlanetFieldBrush"
            };
            string fieldBorderKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedFieldBorderBrush",
                CardOwnerKind.Sun => "ShellGearSunFieldBorderBrush",
                _ => "ShellGearPlanetFieldBorderBrush"
            };

            var card = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Top,
                DataContext = dataContext
            };

            var labelRow = new Grid { Margin = new Thickness(0, 0, 8, 0) };
            labelRow.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterLabelMinHeight");
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock labelText = CreateText(label, "ShellParamLabelFontSize", "ShellGearLabelBrush", FontWeights.Normal, wrap: true);
            labelText.VerticalAlignment = VerticalAlignment.Center;
            if (labelToolTip != null)
                labelText.ToolTip = labelToolTip;
            labelRow.Children.Add(labelText);

            var helpButton = new Button
            {
                Content = "?",
                ToolTip = "查看“" + label + "”参数说明"
            };
            if (Application.Current?.TryFindResource("ShellParameterHelpButtonStyle") is Style helpStyle)
                helpButton.Style = helpStyle;
            AutomationProperties.SetName(helpButton, label + "参数说明");
            Grid.SetColumn(helpButton, 1);
            helpButton.Click += (_, _) =>
                OpenHelpForPresentedControl(pageObject, objectDisplayName, presentedControl, openParameterHelp);
            labelRow.Children.Add(helpButton);
            // Label and editor share a property row; retain the original controls and bindings.

            var valueBox = new Border();
            if (Application.Current?.TryFindResource(boxStyleKey) is Style boxStyle)
            {
                valueBox.Style = boxStyle;
            }
            else
            {
                valueBox.CornerRadius = new CornerRadius(6);
                valueBox.BorderThickness = new Thickness(1);
                valueBox.Padding = new Thickness(11, 0, 11, 0);
                valueBox.SnapsToDevicePixels = true;
                valueBox.VerticalAlignment = VerticalAlignment.Stretch;
                valueBox.SetResourceReference(Border.BackgroundProperty, fieldBrushKey);
                valueBox.SetResourceReference(Border.BorderBrushProperty, fieldBorderKey);
                valueBox.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterValueMinHeight");
            }

            var valueGrid = new Grid();
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Object ownership is shown once in the assembly navigation and section header.

            Grid.SetColumn(presentedControl, 1);
            presentedControl.VerticalAlignment = VerticalAlignment.Center;
            valueGrid.Children.Add(presentedControl);

            if (!string.IsNullOrWhiteSpace(unit))
            {
                TextBlock unitText = CreateText(unit, "ShellBaseFontSize", "ShellGearUnitBrush", FontWeights.Medium, wrap: false);
                ShellUnitDisplay.Attach(unitText, unit);
                unitText.Margin = new Thickness(9, 0, 0, 0);
                unitText.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(unitText, 2);
                valueGrid.Children.Add(unitText);
            }

            valueBox.Child = valueGrid;
            card.Children.Add(ShellPropertyRow.Create(labelRow, valueBox));
            return new BuiltCard(card, presentedControl);
        }

        private static BuiltCard? BuildCompactOverviewRow(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            string label,
            string unit,
            object? labelToolTip,
            FrameworkElement sourceControl,
            CTANBasicContentPageObj dataContext,
            CardOwnerKind kind,
            string ownerText,
            Action<ShellParameterEntry> openParameterHelp)
        {
            FrameworkElement? presentedControl = CreatePresentedControl(sourceControl);
            if (presentedControl == null)
                return null;
            presentedControl.DataContext = dataContext;

            string inkKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedInkBrush",
                CardOwnerKind.Sun => "ShellGearSunInkBrush",
                _ => "ShellGearPlanetInkBrush"
            };
            string titleKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedTitleBrush",
                CardOwnerKind.Sun => "ShellGearSunTitleBrush",
                _ => "ShellGearPlanetTitleBrush"
            };
            string boxStyleKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedValueBoxStyle",
                CardOwnerKind.Sun => "ShellGearSunValueBoxStyle",
                _ => "ShellGearPlanetValueBoxStyle"
            };
            string fieldBrushKey = kind switch
            {
                CardOwnerKind.Neutral => "ShellGearSharedFieldBrush",
                CardOwnerKind.Sun => "ShellGearSunFieldBrush",
                _ => "ShellGearPlanetFieldBrush"
            };

            var row = new Grid
            {
                Name = "EngineeringParameterRow",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Top,
                DataContext = dataContext
            };
            row.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterValueMinHeight");
            var labelColumn = new ColumnDefinition();
            labelColumn.SetBinding(
                ColumnDefinition.WidthProperty,
                CreateCompactColumnWidthBinding(presentedControl, "Label"));
            var valueColumn = new ColumnDefinition();
            valueColumn.SetBinding(
                ColumnDefinition.WidthProperty,
                CreateCompactColumnWidthBinding(presentedControl, "Value"));
            row.ColumnDefinitions.Add(labelColumn);
            row.ColumnDefinitions.Add(valueColumn);

            var labelCell = new Grid
            {
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            labelCell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            labelCell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock labelText = CreateText(label, "ShellParamLabelFontSize", "ShellGearLabelBrush", FontWeights.Normal, wrap: true);
            labelText.VerticalAlignment = VerticalAlignment.Center;
            if (labelToolTip != null)
                labelText.ToolTip = labelToolTip;
            labelCell.Children.Add(labelText);

            var helpButton = new Button
            {
                Content = "?",
                ToolTip = "查看“" + label + "”参数说明",
                VerticalAlignment = VerticalAlignment.Center
            };
            if (Application.Current?.TryFindResource("ShellParameterHelpButtonStyle") is Style helpStyle)
                helpButton.Style = helpStyle;
            helpButton.Margin = new Thickness(4, 0, 0, 0);
            AutomationProperties.SetName(helpButton, label + "参数说明");
            Grid.SetColumn(helpButton, 1);
            helpButton.Click += (_, _) =>
                OpenHelpForPresentedControl(pageObject, objectDisplayName, presentedControl, openParameterHelp);
            labelCell.Children.Add(helpButton);
            row.Children.Add(labelCell);

            var valueBox = new Border
            {
                Name = "EngineeringValueHost",
                Style = CreateCompactValueBoxStyle(
                    Application.Current?.TryFindResource(boxStyleKey) as Style,
                    inkKey,
                    fieldBrushKey)
            };
            ShellControlMotion.SetFeedback(valueBox, true);
            ShellNumericInput.SetIsValueHost(valueBox, true);

            var valuePanel = new Grid();
            valuePanel.ColumnDefinitions.Add(new ColumnDefinition());
            valuePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            presentedControl.VerticalAlignment = VerticalAlignment.Center;
            presentedControl.HorizontalAlignment = HorizontalAlignment.Stretch;
            valuePanel.Children.Add(presentedControl);

            if (!string.IsNullOrWhiteSpace(unit))
            {
                TextBlock unitText = CreateText(unit, "ShellBaseFontSize", "ShellGearUnitBrush", FontWeights.Medium, wrap: true);
                ShellUnitDisplay.Attach(unitText, unit);
                unitText.TextAlignment = TextAlignment.Right;
                unitText.HorizontalAlignment = HorizontalAlignment.Right;
                unitText.VerticalAlignment = VerticalAlignment.Center;
                unitText.Margin = new Thickness(6, 0, 0, 0);
                Grid.SetColumn(unitText, 1);
                valuePanel.Children.Add(unitText);
            }

            valueBox.Child = valuePanel;
            Grid.SetColumn(valueBox, 1);
            row.Children.Add(valueBox);
            return new BuiltCard(row, presentedControl);
        }

        private static Binding CreateCompactColumnWidthBinding(FrameworkElement presentedControl, string side)
        {
            return new Binding("FontSize")
            {
                Source = presentedControl,
                Mode = BindingMode.OneWay,
                Converter = sOverviewColumnWidthConverter,
                ConverterParameter = side
            };
        }

        private static Style CreateCompactValueBoxStyle(Style? baseStyle, string inkKey, string fieldBrushKey)
        {
            Style style = baseStyle != null
                ? new Style(typeof(Border), baseStyle)
                : new Style(typeof(Border));
            style.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(3)));
            style.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Border.PaddingProperty, new Thickness(8, 2, 8, 2)));
            style.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty, true));
            style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch));
            style.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("ShellLineBrush")));
            if (baseStyle == null)
            {
                style.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(fieldBrushKey)));
                style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, new DynamicResourceExtension("ShellParameterValueMinHeight")));
                style.Setters.Add(new Setter(ShellControlMotion.FeedbackProperty, true));
                style.Setters.Add(new Setter(ShellNumericInput.IsValueHostProperty, true));
            }
            AddCompactValueBoxTrigger(style, UIElement.IsMouseOverProperty, inkKey);
            AddCompactValueBoxTrigger(style, UIElement.IsKeyboardFocusWithinProperty, inkKey);
            return style;
        }

        private static void AddCompactValueBoxTrigger(Style style, DependencyProperty property, string inkKey)
        {
            var trigger = new Trigger
            {
                Property = property,
                Value = true
            };
            trigger.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension(inkKey)));
            trigger.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1)));
            trigger.Setters.Add(new Setter(Border.PaddingProperty, new Thickness(8, 2, 8, 2)));
            trigger.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(3)));
            style.Triggers.Add(trigger);
        }

        private static StackPanel BuildCompactOverviewRows(IReadOnlyList<BuiltCard> cards)
        {
            var rows = new StackPanel();
            for (int i = 0; i < cards.Count; i++)
            {
                FrameworkElement root = cards[i].Root;
                root.Margin = new Thickness(0, 0, 0, i == cards.Count - 1 ? 0 : CompactOverviewRowGap);
                rows.Children.Add(root);
            }
            return rows;
        }

        private static ContentControl CreateOverviewFigureSlot(CTANRVSet rvSet, CTANCycloidGearPair pair)
        {
            var slot = new ContentControl
            {
                Name = "EngineeringFigureSlot",
                MinHeight = CompactOverviewFigureSlotMinHeight,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch
            };
            slot.Content = ShellCycloidReferenceView.Create(rvSet, pair);
            return slot;
        }

        private static string GetPanelIconResourceKey(CTANBasicContentPageObj? dataContext, CardOwnerKind kind)
        {
            if (dataContext is CTANTorque)
                return "ShellIconTorqueGeometry";
            if (dataContext is CTANCycloidGear)
                return "ShellIconPinwheelGeometry";
            if (dataContext is CTANCycloidPinion)
                return "ShellIconCycloidWheelGeometry";
            if (dataContext is CTANCycloidGearPair)
                return "ShellIconCycloidPairGeometry";
            return kind switch
            {
                CardOwnerKind.Sun => "ShellIconSunGeometry",
                CardOwnerKind.Planet => "ShellIconPlanetGeometry",
                _ => "ShellIconCycloidPairGeometry"
            };
        }

        private static Border CreateOverviewPanel(
            CardOwnerKind kind,
            CTANBasicContentPageObj dataContext,
            string title,
            string countText,
            out StackPanel content)
        {
            string lineKey;
            string titleKey;
            if (kind == CardOwnerKind.Sun)
            {
                lineKey = "ShellGearSunInkBrush";
                titleKey = "ShellGearSunTitleBrush";
            }
            else if (kind == CardOwnerKind.Planet)
            {
                lineKey = "ShellGearPlanetInkBrush";
                titleKey = "ShellGearPlanetTitleBrush";
            }
            else
            {
                lineKey = "ShellGearSharedInkBrush";
                titleKey = "ShellGearSharedTitleBrush";
            }

            var panel = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                DataContext = dataContext
            };
            panel.SetResourceReference(Border.BackgroundProperty, "ShellGearPanelBrush");
            panel.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var objectLine = new Border
            {
                Height = 2,
                CornerRadius = new CornerRadius(3, 3, 0, 0),
                SnapsToDevicePixels = true
            };
            objectLine.SetResourceReference(Border.BackgroundProperty, lineKey);
            Grid.SetRow(objectLine, 0);
            root.Children.Add(objectLine);

            var body = new StackPanel
            {
                Margin = new Thickness(12, 10, 12, 12)
            };
            Grid.SetRow(body, 1);

            var header = new Grid { Margin = new Thickness(0, 0, 8, 0) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock titleText = CreateText(
                title,
                "ShellGearObjectTitleFontSize",
                titleKey,
                FontWeight.FromOpenTypeWeight(550),
                wrap: true);
            titleText.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(titleText);

            TextBlock countTextBlock = CreateText(
                countText,
                "ShellAuxFontSize",
                "ShellGearSubtitleBrush",
                FontWeights.Normal,
                wrap: false);
            countTextBlock.VerticalAlignment = VerticalAlignment.Center;
            countTextBlock.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(countTextBlock, 1);
            header.Children.Add(countTextBlock);
            body.Children.Add(header);

            content = new StackPanel();
            body.Children.Add(content);
            root.Children.Add(body);
            panel.Child = root;
            return panel;
        }

        private static Border CreatePanelShell(
            CardOwnerKind kind,
            CTANBasicContentPageObj dataContext,
            string title,
            string subtitle,
            string? note,
            out StackPanel content)
        {
            string borderKey;
            string headerKey;
            string headerBorderKey;
            string titleKey;
            string emblemBrushKey;
            string emblemBorderKey;
            string emblemInkKey;
            if (kind == CardOwnerKind.Sun)
            {
                borderKey = "ShellGearSunBorderBrush";
                headerKey = "ShellGearSunHeaderBrush";
                headerBorderKey = "ShellGearSunHeaderBorderBrush";
                titleKey = "ShellGearSunTitleBrush";
                emblemBrushKey = "ShellGearSunEmblemBrush";
                emblemBorderKey = "ShellGearSunEmblemBorderBrush";
                emblemInkKey = "ShellGearSunEmblemInkBrush";
            }
            else if (kind == CardOwnerKind.Planet)
            {
                borderKey = "ShellGearPlanetBorderBrush";
                headerKey = "ShellGearPlanetHeaderBrush";
                headerBorderKey = "ShellGearPlanetHeaderBorderBrush";
                titleKey = "ShellGearPlanetTitleBrush";
                emblemBrushKey = "ShellGearPlanetEmblemBrush";
                emblemBorderKey = "ShellGearPlanetEmblemBorderBrush";
                emblemInkKey = "ShellGearPlanetEmblemInkBrush";
            }
            else
            {
                borderKey = "ShellGearSharedBorderBrush";
                headerKey = "ShellWorkspaceHeaderBrush";
                headerBorderKey = "ShellGearSharedDividerBrush";
                titleKey = "ShellGearSharedTitleBrush";
                emblemBrushKey = "ShellGearSharedSoftBrush";
                emblemBorderKey = "ShellGearSharedBorderBrush";
                emblemInkKey = "ShellGearSharedTitleBrush";
            }
            string iconKey = GetPanelIconResourceKey(dataContext, kind);

            var panel = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 18),
                DataContext = dataContext
            };
            panel.SetResourceReference(Border.BackgroundProperty, "ShellGearPanelBrush");
            panel.SetResourceReference(Border.BorderBrushProperty, borderKey);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            content = new StackPanel();
            var headerBorder = new Border
            {
                CornerRadius = new CornerRadius(7, 7, 0, 0),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 17, 20, 17)
            };
            headerBorder.SetResourceReference(Border.BackgroundProperty, headerKey);
            headerBorder.SetResourceReference(Border.BorderBrushProperty, headerBorderKey);

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var emblem = new Border
            {
                Width = 33,
                Height = 33,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 11, 0)
            };
            emblem.SetResourceReference(Border.BackgroundProperty, emblemBrushKey);
            emblem.SetResourceReference(Border.BorderBrushProperty, emblemBorderKey);
            if (Application.Current?.TryFindResource(iconKey) is Geometry iconGeometry)
            {
                var icon = new Path
                {
                    Data = iconGeometry,
                    Width = 22,
                    Height = 22,
                    Stretch = Stretch.Uniform,
                    Fill = Brushes.Transparent,
                    StrokeThickness = 1.75,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                icon.SetResourceReference(Shape.StrokeProperty, emblemInkKey);
                emblem.Child = icon;
            }
            headerGrid.Children.Add(emblem);

            var headingStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock titleText = CreateText(
                title,
                "ShellGearObjectTitleFontSize",
                titleKey,
                FontWeight.FromOpenTypeWeight(550),
                wrap: true);
            TextBlock subtitleText = CreateText(
                subtitle,
                "ShellAuxFontSize",
                "ShellGearSubtitleBrush",
                FontWeights.Normal,
                wrap: true);
            subtitleText.Margin = new Thickness(0, 5, 0, 0);
            headingStack.Children.Add(titleText);
            headingStack.Children.Add(subtitleText);
            Grid.SetColumn(headingStack, 1);
            headerGrid.Children.Add(headingStack);
            headerBorder.Child = headerGrid;
            root.Children.Add(headerBorder);

            if (!string.IsNullOrWhiteSpace(note))
            {
                TextBlock noteText = CreateText(note, "ShellAuxFontSize", "ShellGearSubtitleBrush", FontWeights.Normal, wrap: true);
                noteText.Margin = new Thickness(0, 17, 0, 10);
                content.Children.Add(noteText);
            }

            var body = new Border
            {
                Padding = new Thickness(20, string.IsNullOrWhiteSpace(note) ? 17 : 0, 20, 18),
                Child = content
            };
            Grid.SetRow(body, 1);
            root.Children.Add(body);
            panel.Child = root;
            return panel;
        }

        private static StackPanel BuildGroup(string? title, IReadOnlyList<BuiltCard> cards)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            if (!string.IsNullOrWhiteSpace(title))
            {
                TextBlock heading = CreateText(title, "ShellAuxFontSize", "ShellGearSubtitleBrush", FontWeights.Medium, wrap: true);
                heading.Margin = new Thickness(0, 0, 0, 12);
                stack.Children.Add(heading);
            }
            var panel = new ShellParameterCardPanel();
            foreach (BuiltCard card in cards)
                panel.Children.Add(card.Root);
            stack.Children.Add(panel);
            return stack;
        }

        private static StackPanel CreateContentWrap(CTANBasicContentPageObj dataContext)
        {
            return new StackPanel
            {
                Margin = new Thickness(10, 8, 10, 12),
                MaxWidth = 1500,
                HorizontalAlignment = HorizontalAlignment.Center,
                DataContext = dataContext
            };
        }

        private static void AttachCardRoot(
            CTANBasicContentPageObj pageObject,
            FrameworkElement contentWrap,
            CTANScrollPage viewport)
        {
            var rootBorder = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };
            rootBorder.SetResourceReference(Border.BackgroundProperty, "ShellWorkspaceBrush");
            var insetConverter = new CycloidViewportInsetConverter(CardViewportInset);
            rootBorder.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ViewportWidth")
                {
                    Source = viewport,
                    Mode = BindingMode.OneWay,
                    Converter = insetConverter
                });
            rootBorder.SetBinding(
                FrameworkElement.MinHeightProperty,
                new Binding("ViewportHeight")
                {
                    Source = viewport,
                    Mode = BindingMode.OneWay,
                    Converter = insetConverter
                });
            rootBorder.Child = contentWrap;

            foreach (UIElement child in pageObject.mInputPageGrid.Children)
                child.Visibility = Visibility.Collapsed;
            pageObject.mInputPageGrid.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");

            Grid.SetRow(rootBorder, 0);
            Grid.SetColumn(rootBorder, 0);
            if (pageObject.mInputPageGrid.RowDefinitions.Count > 0)
                Grid.SetRowSpan(rootBorder, pageObject.mInputPageGrid.RowDefinitions.Count);
            if (pageObject.mInputPageGrid.ColumnDefinitions.Count > 0)
                Grid.SetColumnSpan(rootBorder, pageObject.mInputPageGrid.ColumnDefinitions.Count);
            pageObject.mInputPageGrid.Children.Add(rootBorder);
            sInstalled.Add(pageObject, new object());
        }

        private static FrameworkElement? CreatePresentedControl(FrameworkElement sourceControl)
        {
            if (sourceControl is TextBox sourceBox)
            {
                Binding? binding = BindingOperations.GetBinding(sourceBox, TextBox.TextProperty);
                if (binding == null)
                    return null;
                var newBox = new TextBox
                {
                    IsEnabled = sourceBox.IsEnabled,
                    IsReadOnly = sourceBox.IsReadOnly,
                    ToolTip = sourceBox.ToolTip
                };
                BindingOperations.SetBinding(newBox, TextBox.TextProperty, CloneBinding(binding));
                ApplyCardTextBoxStyle(newBox);
                return newBox;
            }

            if (sourceControl is ComboBox sourceCombo)
            {
                Binding? binding = BindingOperations.GetBinding(sourceCombo, ComboBox.SelectedValueProperty);
                if (binding == null)
                    return null;
                var newCombo = new ComboBox
                {
                    IsEnabled = sourceCombo.IsEnabled,
                    ToolTip = sourceCombo.ToolTip,
                    IsEditable = sourceCombo.IsEditable,
                    StaysOpenOnEdit = sourceCombo.StaysOpenOnEdit,
                    ItemsSource = sourceCombo.ItemsSource,
                    SelectedValuePath = sourceCombo.SelectedValuePath,
                    DisplayMemberPath = sourceCombo.DisplayMemberPath,
                    ItemStringFormat = sourceCombo.ItemStringFormat,
                    ItemTemplate = sourceCombo.ItemTemplate,
                    ItemTemplateSelector = sourceCombo.ItemTemplateSelector
                };
                BindingOperations.SetBinding(newCombo, ComboBox.SelectedValueProperty, CloneBinding(binding));
                ApplyCardComboBoxStyle(newCombo);
                return newCombo;
            }

            return null;
        }

        private static Binding CloneBinding(Binding source)
        {
            var copy = new Binding
            {
                Path = source.Path,
                Mode = source.Mode,
                UpdateSourceTrigger = source.UpdateSourceTrigger,
                Converter = source.Converter,
                ConverterParameter = source.ConverterParameter,
                ConverterCulture = source.ConverterCulture,
                XPath = source.XPath,
                BindsDirectlyToSource = source.BindsDirectlyToSource,
                IsAsync = source.IsAsync,
                AsyncState = source.AsyncState,
                UpdateSourceExceptionFilter = source.UpdateSourceExceptionFilter,
                ValidatesOnExceptions = source.ValidatesOnExceptions,
                ValidatesOnDataErrors = source.ValidatesOnDataErrors,
                ValidatesOnNotifyDataErrors = source.ValidatesOnNotifyDataErrors,
                NotifyOnValidationError = source.NotifyOnValidationError,
                NotifyOnSourceUpdated = source.NotifyOnSourceUpdated,
                NotifyOnTargetUpdated = source.NotifyOnTargetUpdated,
                StringFormat = source.StringFormat,
                TargetNullValue = source.TargetNullValue,
                FallbackValue = source.FallbackValue,
                BindingGroupName = source.BindingGroupName,
                Delay = source.Delay
            };
            if (source.Source != null)
                copy.Source = source.Source;
            else
            {
                copy.RelativeSource = source.RelativeSource;
                copy.ElementName = source.ElementName;
            }
            foreach (ValidationRule rule in source.ValidationRules)
                copy.ValidationRules.Add(rule);
            return copy;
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
            ShellParameterCards.EnsureCardComboBoxClickBridge(comboBox);
        }

        private static void OpenHelpForPresentedControl(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            FrameworkElement presentedControl,
            Action<ShellParameterEntry> openParameterHelp)
        {
            IReadOnlyList<ShellParameterEntry> entries = ShellParameterDiscovery.Discover(pageObject, objectDisplayName);
            for (int i = 0; i < entries.Count; i++)
            {
                if (ReferenceEquals(entries[i].Control, presentedControl))
                {
                    openParameterHelp(entries[i]);
                    return;
                }
            }
        }

        private static string GetDisplayName(CTANRVSet rvSet, CTANBasicContentPageObj? pageObject)
        {
            if (pageObject == null)
                return string.Empty;
            string name = ShellNavigationCatalog.GetDisplayName(rvSet, pageObject);
            if (string.IsNullOrWhiteSpace(name))
                name = pageObject.GetDataKey();
            return name;
        }

        private static List<CTANGridWithControl> FindInputGrids(DependencyObject root)
        {
            var result = new List<CTANGridWithControl>();
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            CollectInputGrids(root, result, visited);
            return result;
        }

        private static void CollectInputGrids(
            DependencyObject node,
            List<CTANGridWithControl> result,
            HashSet<DependencyObject> visited)
        {
            if (!visited.Add(node))
                return;
            if (node is CTANGridWithControl grid)
                result.Add(grid);
            foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(node))
                CollectInputGrids(child, result, visited);
        }

        private static bool GridBindsToDict(CTANGridWithControl grid, CTANDict? dict)
        {
            if (dict == null || grid.mControlTable == null)
                return false;
            for (int row = 1; row < grid.mControlTable.Length; row++)
            {
                FrameworkElement? control = GetGridInputControl(grid, row);
                Binding? binding = GetControlBinding(control);
                object? source = binding?.Source;
                if (source == null)
                    continue;
                foreach (CTANDouble value in dict.Values)
                {
                    if (ReferenceEquals(value, source))
                        return true;
                }
            }
            return false;
        }

        private static bool HeaderContains(CTANGridWithControl grid, string text)
        {
            string header = grid.mGroupBox?.Header?.ToString() ?? string.Empty;
            return header.IndexOf(text, StringComparison.Ordinal) >= 0;
        }

        private static Binding? GetControlBinding(FrameworkElement? control)
        {
            if (control is TextBox textBox)
                return BindingOperations.GetBinding(textBox, TextBox.TextProperty);
            if (control is ComboBox comboBox)
                return BindingOperations.GetBinding(comboBox, ComboBox.SelectedValueProperty);
            return null;
        }

        private static FrameworkElement? GetGridInputControl(CTANGridWithControl grid, int row)
        {
            if (row < 0)
                return null;
            if (grid.mContentPanelTable != null
                && row < grid.mContentPanelTable.Length
                && grid.mContentPanelTable[row] != null
                && grid.mContentPanelTable[row].Length > 2
                && grid.mContentPanelTable[row][2]?.Content is FrameworkElement contentControl)
            {
                return contentControl;
            }
            if (grid.mControlTable != null
                && row < grid.mControlTable.Length
                && grid.mControlTable[row] != null
                && grid.mControlTable[row].Length > 2
                && grid.mControlTable[row][2]?.mObject is FrameworkElement control)
            {
                return control;
            }
            return null;
        }

        private static string ReadDisplayCellText(CTANGridWithControl grid, int row, int col)
        {
            if (grid.mControlTable == null || row < 1 || row >= grid.mControlTable.Length)
                return string.Empty;
            CTANObject[]? cells = grid.mControlTable[row];
            if (cells == null || col < 0 || col >= cells.Length)
                return string.Empty;
            object? cellObject = cells[col]?.mObject;
            if (cellObject is DependencyObject dependencyObject)
            {
                string canonicalUnit = ShellUnitDisplay.GetCanonical(dependencyObject);
                if (!string.IsNullOrEmpty(canonicalUnit))
                    return canonicalUnit;
            }
            return (cellObject as TextBox)?.Text
                ?? (cellObject as TextBlock)?.Text
                ?? string.Empty;
        }

        private static object? ReadCellToolTip(CTANGridWithControl grid, int row, int col)
        {
            if (grid.mControlTable == null || row < 1 || row >= grid.mControlTable.Length)
                return null;
            CTANObject[]? cells = grid.mControlTable[row];
            if (cells == null || col < 0 || col >= cells.Length)
                return null;
            return (cells[col]?.mObject as FrameworkElement)?.ToolTip;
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

        private sealed class BuiltCard
        {
            public BuiltCard(FrameworkElement root, FrameworkElement control)
            {
                Root = root;
                Control = control;
            }

            public FrameworkElement Root { get; }
            public FrameworkElement Control { get; }
        }

        private sealed class CompactOverviewColumnWidthConverter : IValueConverter
        {
            private const double StandardFontSize = 16.0;
            private const double LargeFontSize = 20.0;
            private const double StandardLabelRatio = 0.48;
            private const double LargeLabelRatio = 0.48;

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                double fontSize = value is double size && !double.IsNaN(size) && !double.IsInfinity(size) && size > 0
                    ? size
                    : StandardFontSize;
                double labelRatio;
                if (fontSize <= StandardFontSize)
                    labelRatio = StandardLabelRatio;
                else if (fontSize >= LargeFontSize)
                    labelRatio = LargeLabelRatio;
                else
                    labelRatio = StandardLabelRatio
                        + (LargeLabelRatio - StandardLabelRatio)
                        * ((fontSize - StandardFontSize) / (LargeFontSize - StandardFontSize));

                bool isValueColumn = string.Equals(parameter as string, "Value", StringComparison.OrdinalIgnoreCase);
                double ratio = isValueColumn ? 1.0 - labelRatio : labelRatio;
                return new GridLength(ratio, GridUnitType.Star);
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }

        private sealed class CycloidViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public CycloidViewportInsetConverter(double inset)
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

        private sealed class PairOverviewViewportWidthConverter : IValueConverter
        {
            private readonly double mInset;
            private readonly double mMinWidth;
            private readonly double mMaxWidth;

            public PairOverviewViewportWidthConverter(double inset, double minWidth, double maxWidth)
            {
                mInset = inset;
                mMinWidth = minWidth;
                mMaxWidth = maxWidth;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double dimension && !double.IsNaN(dimension) && !double.IsInfinity(dimension))
                {
                    double width = dimension - mInset;
                    if (width < mMinWidth)
                        width = mMinWidth;
                    if (width > mMaxWidth)
                        width = mMaxWidth;
                    return width;
                }
                return mMinWidth;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }
    }
}
