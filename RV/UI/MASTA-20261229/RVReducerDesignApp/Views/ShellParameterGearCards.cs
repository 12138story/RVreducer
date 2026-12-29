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
    /// M2-B1：仅对渐开线齿轮副（CTANInvGearPair）与太阳轮/行星轮（CTANInvGear）的
    /// “几何参数”页签（含原“其他几何参数”折叠区）做显示层卡片呈现。
    /// 原几何输入控件实例、绑定、mControlTable、CTANGridWithControl 与旧几何容器全部保留在逻辑树中（隐藏），
    /// 新卡片使用独立的新输入控件复用原 Binding 的 Source/Converter/Validation/枚举项源，不移动原控件，
    /// 不做 Text→Text 代理；其余六类输入页签、材料按钮、精度事件与七组结果表一律不触碰。
    /// </summary>
    internal static class ShellParameterGearCards
    {
        private const string GeometryTabHeader = "几何参数";
        private const string GeometryTabName = "tabGeometry";
        private const string MaterialTabHeader = "物性参数";
        private const string MaterialTabName = "tabMaterial";
        private const string ManufactureTabHeader = "加工参数";
        private const string ManufactureTabName = "tabManufacture";
        private const string ApplicationTabHeader = "应用参数";
        private const string ApplicationTabName = "tabApplication";
        private const string PrecisionTabHeader = "精度参数";
        private const string PrecisionTabName = "tabTolerance";
        private const string AssemblyTabHeader = "安装参数";
        private const string AssemblyTabName = "tabAssembly";
        private const string LocateTabHeader = "定位参数";
        private const string LocateTabName = "tabLocate";
        private const string SharedOwnerDisplayName = "齿轮副共用";
        private const double CardViewportInset = 24.0;
        private const double CategoryTabViewportInset = 14.0;
        private static readonly FontWeight GearTitleWeight = FontWeight.FromOpenTypeWeight(550);

        private static readonly ConditionalWeakTable<CTANBasicContentPageObj, object> sInstalled = new();
        private static readonly ConditionalWeakTable<TabControl, CategoryTabState> sCategoryTabStates = new();

        // 仅这 8 个几何/其他几何键存在 CTANDouble.ValueProperty 两轮共用绑定。
        private static readonly HashSet<string> SharedGeometryLabels = new(StringComparer.Ordinal)
        {
            "法向模数",
            "压力角",
            "螺旋角",
            "中心距",
            "齿轮副类型",
            "行星轮个数",
            "驱动齿轮",
            "触点间隙[j_bn]"
        };

        // 应用参数网格 4 中真正由 CTANDouble.ValueProperty 两轮绑定共用的 8 项模型键（不含显示后缀）。
        private static readonly HashSet<string> SharedApplicationKeys = new(StringComparer.Ordinal)
        {
            "使用系数",
            "均载系数",
            "润滑油粘度(v40)",
            "接触最小安全系数",
            "行星轮个数",
            "螺旋线修形方式",
            "是否对接触区进行控制",
            "齿廓修形是否能够补偿变形"
        };

        private static readonly string[] MainGroupTitles =
        {
            "齿向与齿数",
            "尺寸与齿形",
            "修形与细节"
        };

        public static void Install(
            CTANRVSet? rvSet,
            CTANScrollPage? viewport,
            Action<ShellParameterEntry>? openParameterHelp)
        {
            if (rvSet == null || viewport == null || openParameterHelp == null)
                return;

            CTANInvGearPair? pair = rvSet.mInvGearPair;
            if (pair == null || pair.mGears == null || pair.mGears.Length < 2)
                return;
            CTANInvGear gear0 = pair.mGears[0];
            CTANInvGear gear1 = pair.mGears[1];
            if (gear0 == null || gear1 == null)
                return;

            InstallPage(pair, rvSet, viewport, isPair: true, gear0, gear1, openParameterHelp);
            InstallPage(gear0, rvSet, viewport, isPair: false, gear0, gear1, openParameterHelp);
            InstallPage(gear1, rvSet, viewport, isPair: false, gear0, gear1, openParameterHelp);
        }

        private static void InstallPage(
            CTANBasicContentPageObj pageObject,
            CTANRVSet rvSet,
            CTANScrollPage viewport,
            bool isPair,
            CTANInvGear gear0,
            CTANInvGear gear1,
            Action<ShellParameterEntry> openParameterHelp)
        {
            if (sInstalled.TryGetValue(pageObject, out _))
                return;
            if (pageObject.mInputPageGrid == null)
                return;

            TabControl? categoryTab = FindInnerCategoryTabControl(pageObject.mInputPageGrid);
            TabItem? geometryTab = FindCategoryTab(categoryTab, GeometryTabHeader, GeometryTabName);
            if (categoryTab == null || geometryTab?.Content is not UIElement geometryOldContent)
                return;

            string objectDisplayName = ShellNavigationCatalog.GetDisplayName(rvSet, pageObject);
            if (string.IsNullOrWhiteSpace(objectDisplayName))
                objectDisplayName = pageObject.GetDataKey();

            var migratedTabs = new List<TabItem>();

            StackPanel geometryWrap = BuildGeometryContentWrap(
                pageObject, objectDisplayName, isPair, gear0, gear1, openParameterHelp);
            ReplaceTabContentWithCards(geometryTab, geometryOldContent, geometryWrap, viewport);
            migratedTabs.Add(geometryTab);

            TabItem? materialTab = FindCategoryTab(categoryTab, MaterialTabHeader, MaterialTabName);
            if (materialTab?.Content is UIElement materialOldContent)
            {
                StackPanel materialWrap = BuildMaterialContentWrap(
                    pageObject, objectDisplayName, isPair, gear0, gear1, openParameterHelp);
                ReplaceTabContentWithCards(materialTab, materialOldContent, materialWrap, viewport);
                migratedTabs.Add(materialTab);
            }

            TabItem? manufactureTab = FindCategoryTab(categoryTab, ManufactureTabHeader, ManufactureTabName);
            if (manufactureTab?.Content is UIElement manufactureOldContent)
            {
                StackPanel manufactureWrap = BuildManufactureContentWrap(
                    pageObject, objectDisplayName, isPair, gear0, gear1, openParameterHelp);
                ReplaceTabContentWithCards(manufactureTab, manufactureOldContent, manufactureWrap, viewport);
                migratedTabs.Add(manufactureTab);
            }

            TabItem? applicationTab = FindCategoryTab(categoryTab, ApplicationTabHeader, ApplicationTabName);
            if (applicationTab?.Content is UIElement applicationOldContent)
            {
                StackPanel applicationWrap = BuildApplicationContentWrap(
                    pageObject, objectDisplayName, isPair, gear0, gear1, openParameterHelp);
                ReplaceTabContentWithCards(applicationTab, applicationOldContent, applicationWrap, viewport);
                migratedTabs.Add(applicationTab);
            }

            TabItem? precisionTab = FindCategoryTab(categoryTab, PrecisionTabHeader, PrecisionTabName);
            if (precisionTab?.Content is UIElement precisionOldContent)
            {
                StackPanel precisionWrap = BuildIndependentTabContentWrap(
                    pageObject, objectDisplayName, isPair, gear0, gear1, gridIndex: 5,
                    "精度参数 · 6 项独立参数", openParameterHelp);
                ReplaceTabContentWithCards(precisionTab, precisionOldContent, precisionWrap, viewport);
                migratedTabs.Add(precisionTab);
            }

            TabItem? assemblyTab = FindCategoryTab(categoryTab, AssemblyTabHeader, AssemblyTabName);
            if (assemblyTab?.Content is UIElement assemblyOldContent)
            {
                StackPanel assemblyWrap = BuildIndependentTabContentWrap(
                    pageObject, objectDisplayName, isPair, gear0, gear1, gridIndex: 6,
                    "安装参数 · 5 项独立参数", openParameterHelp);
                ReplaceTabContentWithCards(assemblyTab, assemblyOldContent, assemblyWrap, viewport);
                migratedTabs.Add(assemblyTab);
            }

            TabItem? locateTab = FindCategoryTab(categoryTab, LocateTabHeader, LocateTabName);
            if (locateTab?.Content is UIElement locateOldContent)
            {
                StackPanel locateWrap = BuildIndependentTabContentWrap(
                    pageObject, objectDisplayName, isPair, gear0, gear1, gridIndex: 7,
                    "定位参数 · 3 项独立参数", openParameterHelp);
                ReplaceTabContentWithCards(locateTab, locateOldContent, locateWrap, viewport);
                migratedTabs.Add(locateTab);
            }

            if (Application.Current?.TryFindResource("ShellGearCategoryTabControlStyle") is Style categoryTabStyle)
                categoryTab.Style = categoryTabStyle;
            if (Application.Current?.TryFindResource("ShellGearCategoryTabItemStyle") is Style categoryItemStyle)
            {
                foreach (TabItem tabItem in categoryTab.Items.OfType<TabItem>())
                    tabItem.Style = categoryItemStyle;
            }
            pageObject.mInputPageGrid.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
            sCategoryTabStates.Remove(categoryTab);
            sCategoryTabStates.Add(categoryTab, new CategoryTabState(viewport, migratedTabs));
            categoryTab.SelectionChanged -= CategoryTab_SelectionChanged;
            categoryTab.SelectionChanged += CategoryTab_SelectionChanged;
            UpdateCategoryTabConstraint(categoryTab);

            sInstalled.Add(pageObject, new object());
        }

        private static StackPanel BuildGeometryContentWrap(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            bool isPair,
            CTANInvGear gear0,
            CTANInvGear gear1,
            Action<ShellParameterEntry> openParameterHelp)
        {
            List<BuiltCard> sharedMain = BuildSharedCards(
                pageObject, objectDisplayName, isPair, gear0, gear1,
                GetSpecs(0).Where(spec => spec.IsShared), openParameterHelp);
            List<BuiltCard> sharedOther = BuildSharedCards(
                pageObject, objectDisplayName, isPair, gear0, gear1,
                GetSpecs(1).Where(spec => spec.IsShared), openParameterHelp);

            StackPanel contentWrap = CreateContentWrap(gear0);
            contentWrap.Children.Add(BuildSharedSection(sharedMain, sharedOther, gear0));

            if (isPair)
            {
                var objectPanels = new GearObjectColumnsPanel();
                objectPanels.Children.Add(BuildObjectPanel(
                    pageObject, objectDisplayName, isPair, gear0, 0, openParameterHelp));
                objectPanels.Children.Add(BuildObjectPanel(
                    pageObject, objectDisplayName, isPair, gear1, 1, openParameterHelp));
                contentWrap.Children.Add(objectPanels);
            }
            else
            {
                int gearIndex = ReferenceEquals(pageObject, gear1) ? 1 : 0;
                CTANInvGear pageGear = gearIndex == 0 ? gear0 : gear1;
                contentWrap.Children.Add(BuildObjectPanel(
                    pageObject, objectDisplayName, isPair: false, pageGear, gearIndex, openParameterHelp));
            }
            return contentWrap;
        }

        private static StackPanel BuildMaterialContentWrap(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            bool isPair,
            CTANInvGear gear0,
            CTANInvGear gear1,
            Action<ShellParameterEntry> openParameterHelp)
        {
            StackPanel contentWrap = CreateContentWrap(gear0);
            if (isPair)
            {
                var objectPanels = new GearObjectColumnsPanel();
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear0, 0, "物性参数 · 7 项独立参数", gridIndex: 2,
                    includeMaterialButton: true, openParameterHelp));
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear1, 1, "物性参数 · 7 项独立参数", gridIndex: 2,
                    includeMaterialButton: true, openParameterHelp));
                contentWrap.Children.Add(objectPanels);
            }
            else
            {
                int gearIndex = ReferenceEquals(pageObject, gear1) ? 1 : 0;
                CTANInvGear pageGear = gearIndex == 0 ? gear0 : gear1;
                contentWrap.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, pageGear, gearIndex, "物性参数 · 7 项独立参数", gridIndex: 2,
                    includeMaterialButton: true, openParameterHelp));
            }
            return contentWrap;
        }

        private static StackPanel BuildManufactureContentWrap(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            bool isPair,
            CTANInvGear gear0,
            CTANInvGear gear1,
            Action<ShellParameterEntry> openParameterHelp)
        {
            StackPanel contentWrap = CreateContentWrap(gear0);
            if (isPair)
            {
                var objectPanels = new GearObjectColumnsPanel();
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear0, 0, "加工参数 · 6 项独立参数", gridIndex: 3,
                    includeMaterialButton: false, openParameterHelp));
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear1, 1, "加工参数 · 6 项独立参数", gridIndex: 3,
                    includeMaterialButton: false, openParameterHelp));
                contentWrap.Children.Add(objectPanels);
            }
            else
            {
                int gearIndex = ReferenceEquals(pageObject, gear1) ? 1 : 0;
                CTANInvGear pageGear = gearIndex == 0 ? gear0 : gear1;
                contentWrap.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, pageGear, gearIndex, "加工参数 · 6 项独立参数", gridIndex: 3,
                    includeMaterialButton: false, openParameterHelp));
            }
            return contentWrap;
        }

        private static StackPanel BuildApplicationContentWrap(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            bool isPair,
            CTANInvGear gear0,
            CTANInvGear gear1,
            Action<ShellParameterEntry> openParameterHelp)
        {
            List<FieldSpec> gear0Specs = GetApplicationSpecs(gear0);
            List<BuiltCard> sharedCards = BuildSharedCards(
                pageObject, objectDisplayName, isPair, gear0, gear1,
                gear0Specs.Where(spec => spec.IsShared), openParameterHelp);

            StackPanel contentWrap = CreateContentWrap(gear0);
            contentWrap.Children.Add(BuildApplicationSharedSection(sharedCards, gear0));

            if (isPair)
            {
                var objectPanels = new GearObjectColumnsPanel();
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear0, 0, "应用参数 · 2 项独立参数", gridIndex: 4,
                    includeMaterialButton: false, openParameterHelp));
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear1, 1, "应用参数 · 2 项独立参数", gridIndex: 4,
                    includeMaterialButton: false, openParameterHelp));
                contentWrap.Children.Add(objectPanels);
            }
            else
            {
                int gearIndex = ReferenceEquals(pageObject, gear1) ? 1 : 0;
                CTANInvGear pageGear = gearIndex == 0 ? gear0 : gear1;
                contentWrap.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, pageGear, gearIndex, "应用参数 · 2 项独立参数", gridIndex: 4,
                    includeMaterialButton: false, openParameterHelp));
            }
            return contentWrap;
        }

        private static StackPanel BuildIndependentTabContentWrap(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            bool isPair,
            CTANInvGear gear0,
            CTANInvGear gear1,
            int gridIndex,
            string subtitle,
            Action<ShellParameterEntry> openParameterHelp)
        {
            StackPanel contentWrap = CreateContentWrap(gear0);
            if (isPair)
            {
                var objectPanels = new GearObjectColumnsPanel();
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear0, 0, subtitle, gridIndex,
                    includeMaterialButton: false, openParameterHelp));
                objectPanels.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, gear1, 1, subtitle, gridIndex,
                    includeMaterialButton: false, openParameterHelp));
                contentWrap.Children.Add(objectPanels);
            }
            else
            {
                int gearIndex = ReferenceEquals(pageObject, gear1) ? 1 : 0;
                CTANInvGear pageGear = gearIndex == 0 ? gear0 : gear1;
                contentWrap.Children.Add(BuildSimpleObjectPanel(
                    pageObject, objectDisplayName, pageGear, gearIndex, subtitle, gridIndex,
                    includeMaterialButton: false, openParameterHelp));
            }
            return contentWrap;
        }

        private static StackPanel CreateContentWrap(CTANInvGear dataContext)
        {
            return new StackPanel
            {
                Margin = new Thickness(10, 8, 10, 12),
                MaxWidth = 1500,
                HorizontalAlignment = HorizontalAlignment.Center,
                DataContext = dataContext
            };
        }

        private static void ReplaceTabContentWithCards(
            TabItem tabItem,
            UIElement oldContent,
            FrameworkElement contentWrap,
            CTANScrollPage viewport)
        {
            var rootBorder = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };
            rootBorder.SetResourceReference(Border.BackgroundProperty, "ShellWorkspaceBrush");
            var insetConverter = new GearViewportInsetConverter(CardViewportInset);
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

            // 保留旧容器在逻辑树中（仅收起），供发现器继续读取分类/页签元数据与原控件映射。
            tabItem.Content = null;
            oldContent.Visibility = Visibility.Collapsed;
            var host = new Grid();
            host.SetResourceReference(Panel.BackgroundProperty, "ShellWorkspaceBrush");
            host.Children.Add(oldContent);
            host.Children.Add(rootBorder);
            tabItem.Content = host;
        }

        private static List<BuiltCard> BuildSharedCards(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            bool isPair,
            CTANInvGear gear0,
            CTANInvGear gear1,
            IEnumerable<FieldSpec> specs,
            Action<ShellParameterEntry> openParameterHelp)
        {
            var built = new List<BuiltCard>();
            foreach (FieldSpec spec in specs)
            {
                FrameworkElement? sourceControl = GetOriginalControl(gear0, spec.GridIndex, spec.Row);
                if (sourceControl == null)
                    continue;

                BuiltCard? card = BuildFieldCard(
                    pageObject, objectDisplayName, spec, sourceControl, gear0, gearIndex: 0,
                    isShared: true, openParameterHelp);
                if (card == null)
                    continue;

                if (isPair)
                {
                    // Pair 共用项两轮原控件都映射到同一张可见共用卡；发现器按可见控件去重后只保留一条。
                    ShellVisibleParameterRegistry.Register(pageObject, sourceControl, card.Control, SharedOwnerDisplayName);
                    FrameworkElement? planetSource = GetOriginalControl(gear1, spec.GridIndex, spec.Row);
                    if (planetSource != null)
                        ShellVisibleParameterRegistry.Register(pageObject, planetSource, card.Control, SharedOwnerDisplayName);
                }
                else
                {
                    CTANInvGear pageGear = ReferenceEquals(pageObject, gear1) ? gear1 : gear0;
                    FrameworkElement? pageSource = GetOriginalControl(pageGear, spec.GridIndex, spec.Row);
                    if (pageSource != null)
                        ShellVisibleParameterRegistry.Register(pageObject, pageSource, card.Control, SharedOwnerDisplayName);
                }
                built.Add(card);
            }
            return built;
        }

        private static Border BuildObjectPanel(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            bool isPair,
            CTANInvGear sourceGear,
            int gearIndex,
            Action<ShellParameterEntry> openParameterHelp)
        {
            var mainCards = new List<BuiltCard>();
            foreach (FieldSpec spec in GetSpecs(0))
            {
                if (spec.IsShared)
                    continue;
                FrameworkElement? sourceControl = GetOriginalControl(sourceGear, spec.GridIndex, spec.Row);
                if (sourceControl == null)
                    continue;
                BuiltCard? card = BuildFieldCard(
                    pageObject, objectDisplayName, spec, sourceControl, sourceGear, gearIndex,
                    isShared: false, openParameterHelp);
                if (card == null)
                    continue;
                ShellVisibleParameterRegistry.Register(pageObject, sourceControl, card.Control, null);
                mainCards.Add(card);
            }

            var otherCards = new List<BuiltCard>();
            foreach (FieldSpec spec in GetSpecs(1))
            {
                if (spec.IsShared)
                    continue;
                FrameworkElement? sourceControl = GetOriginalControl(sourceGear, spec.GridIndex, spec.Row);
                if (sourceControl == null)
                    continue;
                BuiltCard? card = BuildFieldCard(
                    pageObject, objectDisplayName, spec, sourceControl, sourceGear, gearIndex,
                    isShared: false, openParameterHelp);
                if (card == null)
                    continue;
                ShellVisibleParameterRegistry.Register(pageObject, sourceControl, card.Control, null);
                otherCards.Add(card);
            }

            string subtitle = isPair
                ? "几何参数 · 独立参数"
                : "几何参数 · 独立参数（其余共用项见上方齿轮副设置）";
            Border panel = CreateObjectPanelShell(gearIndex, sourceGear, subtitle, out StackPanel content);

            for (int groupIndex = 0; groupIndex < MainGroupTitles.Length; groupIndex++)
            {
                int targetGroup = groupIndex;
                List<BuiltCard> groupCards = mainCards
                    .Where(card => GetMainGroupIndex(card.Spec.Label) == targetGroup)
                    .ToList();
                if (groupCards.Count > 0)
                    content.Children.Add(BuildGroup(MainGroupTitles[groupIndex] + " · " + groupCards.Count + " 项", groupCards));
            }

            if (otherCards.Count > 0)
            {
                FrameworkElement otherExpander = CreateGeometryExpander(
                    "其他几何参数 · " + otherCards.Count + " 项",
                    BuildGroup(null, otherCards),
                    sharedBand: false);
                content.Children.Add(otherExpander);
            }

            return panel;
        }

        private static Border BuildSimpleObjectPanel(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            CTANInvGear sourceGear,
            int gearIndex,
            string subtitle,
            int gridIndex,
            bool includeMaterialButton,
            Action<ShellParameterEntry> openParameterHelp)
        {
            var cards = new List<BuiltCard>();
            foreach (FieldSpec spec in GetSpecs(gridIndex, sourceGear))
            {
                if (spec.IsShared)
                    continue;
                FrameworkElement? sourceControl = GetOriginalControl(sourceGear, spec.GridIndex, spec.Row);
                if (sourceControl == null)
                    continue;
                BuiltCard? card = BuildFieldCard(
                    pageObject, objectDisplayName, spec, sourceControl, sourceGear, gearIndex,
                    isShared: false, openParameterHelp,
                    ensureFullTextToolTip: gridIndex >= 2 && gridIndex <= 4);
                if (card == null)
                    continue;
                ShellVisibleParameterRegistry.Register(pageObject, sourceControl, card.Control, null);
                cards.Add(card);
            }

            Border panel = CreateObjectPanelShell(gearIndex, sourceGear, subtitle, out StackPanel content);
            if (cards.Count > 0)
                content.Children.Add(BuildGroup(null, cards));
            if (includeMaterialButton)
            {
                FrameworkElement? action = BuildMaterialActionButton(sourceGear, gearIndex);
                if (action != null)
                    content.Children.Add(action);
            }
            return panel;
        }

        private static Border CreateObjectPanelShell(
            int gearIndex,
            CTANInvGear sourceGear,
            string subtitle,
            out StackPanel content)
        {
            string objectTitle = gearIndex == 0 ? "太阳轮" : "行星轮";
            string borderKey = gearIndex == 0 ? "ShellGearSunBorderBrush" : "ShellGearPlanetBorderBrush";
            string titleKey = gearIndex == 0 ? "ShellGearSunTitleBrush" : "ShellGearPlanetTitleBrush";
            string headerKey = gearIndex == 0 ? "ShellGearSunHeaderBrush" : "ShellGearPlanetHeaderBrush";
            string headerBorderKey = gearIndex == 0 ? "ShellGearSunHeaderBorderBrush" : "ShellGearPlanetHeaderBorderBrush";
            string emblemBrushKey = gearIndex == 0 ? "ShellGearSunEmblemBrush" : "ShellGearPlanetEmblemBrush";
            string emblemBorderKey = gearIndex == 0 ? "ShellGearSunEmblemBorderBrush" : "ShellGearPlanetEmblemBorderBrush";
            string emblemInkKey = gearIndex == 0 ? "ShellGearSunEmblemInkBrush" : "ShellGearPlanetEmblemInkBrush";
            string symbolKey = gearIndex == 0 ? "ShellGearSunSymbolBrush" : "ShellGearPlanetSymbolBrush";

            var panel = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                DataContext = sourceGear
            };
            panel.SetResourceReference(Border.BackgroundProperty, "ShellGearPanelBrush");
            panel.SetResourceReference(Border.BorderBrushProperty, borderKey);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var headerBorder = new Border
            {
                CornerRadius = new CornerRadius(7, 7, 0, 0),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10, 6, 10, 6)
            };
            headerBorder.SetResourceReference(Border.BackgroundProperty, headerKey);
            headerBorder.SetResourceReference(Border.BorderBrushProperty, headerBorderKey);

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var emblem = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 11, 0),
                Child = CreateGearObjectIcon(gearIndex, 22, emblemInkKey)
            };
            emblem.SetResourceReference(Border.BackgroundProperty, emblemBrushKey);
            emblem.SetResourceReference(Border.BorderBrushProperty, emblemBorderKey);
            headerGrid.Children.Add(emblem);

            var headingStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock titleText = CreateText(objectTitle, "ShellGearObjectTitleFontSize", titleKey, GearTitleWeight, wrap: false);
            TextBlock subtitleText = CreateText(
                subtitle,
                "ShellAuxFontSize",
                "ShellGearSubtitleBrush",
                FontWeights.Normal,
                wrap: true);
            subtitleText.Visibility = Visibility.Collapsed;
            titleText.ToolTip = subtitle;
            headingStack.Children.Add(titleText);
            headingStack.Children.Add(subtitleText);
            Grid.SetColumn(headingStack, 1);
            headerGrid.Children.Add(headingStack);

            TextBlock symbolText = CreateText(
                gearIndex == 0 ? "Z\u2081" : "Z\u2082",
                "ShellGearObjectSymbolFontSize",
                symbolKey,
                FontWeights.Normal,
                wrap: false);
            symbolText.FontFamily = new FontFamily("Consolas");
            symbolText.VerticalAlignment = VerticalAlignment.Center;
            symbolText.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(symbolText, 2);
            headerGrid.Children.Add(symbolText);

            headerBorder.Child = headerGrid;
            root.Children.Add(headerBorder);

            var body = new Border { Padding = new Thickness(12, 0, 12, 12) };
            content = new StackPanel();
            body.Child = content;
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            panel.Child = root;
            return panel;
        }

        private static FrameworkElement? BuildMaterialActionButton(CTANInvGear sourceGear, int gearIndex)
        {
            CTANButton? sourceButton = sourceGear?.mImportMaterialBtn;
            if (sourceButton == null)
                return null;

            string buttonText = sourceButton.Content?.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(buttonText))
                buttonText = "设为一般合金钢参数";

            var button = new Button
            {
                Content = buttonText,
                IsEnabled = sourceButton.IsEnabled,
                ToolTip = sourceButton.ToolTip,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 0)
            };
            if (Application.Current?.TryFindResource("ShellToolButtonStyle") is Style toolStyle)
                button.Style = toolStyle;
            string inkKey = gearIndex == 0 ? "ShellGearSunInkBrush" : "ShellGearPlanetInkBrush";
            string softKey = gearIndex == 0 ? "ShellGearSunSoftBrush" : "ShellGearPlanetSoftBrush";
            string borderKey = gearIndex == 0 ? "ShellGearSunBorderBrush" : "ShellGearPlanetBorderBrush";
            button.SetResourceReference(Control.ForegroundProperty, inkKey);
            button.SetResourceReference(Control.BackgroundProperty, softKey);
            button.SetResourceReference(Control.BorderBrushProperty, borderKey);
            AutomationProperties.SetName(button, buttonText);
            button.Click += (_, _) =>
            {
                if (sourceButton.IsEnabled)
                    sourceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            return button;
        }

        private static Border BuildSharedSection(
            IReadOnlyList<BuiltCard> sharedMain,
            IReadOnlyList<BuiltCard> sharedOther,
            CTANInvGear dataContext)
        {
            int total = sharedMain.Count + sharedOther.Count;
            FrameworkElement? foldSection = null;
            if (sharedOther.Count > 0)
            {
                foldSection = CreateGeometryExpander(
                    "其他几何参数（两轮共用） · " + sharedOther.Count + " 项",
                    BuildSharedGroup(sharedOther),
                    sharedBand: true);
            }
            return BuildSharedSectionShell("齿轮副设置", total, sharedMain, foldSection, dataContext);
        }

        private static Border BuildApplicationSharedSection(
            IReadOnlyList<BuiltCard> sharedCards,
            CTANInvGear dataContext)
        {
            return BuildSharedSectionShell("齿轮副共用参数", sharedCards.Count, sharedCards, null, dataContext);
        }

        private static Border BuildSharedSectionShell(
            string title,
            int total,
            IReadOnlyList<BuiltCard> mainCards,
            FrameworkElement? foldSection,
            CTANInvGear dataContext)
        {
            var panel = new Border
            {
                CornerRadius = new CornerRadius(0),
                BorderThickness = new Thickness(0, 1, 0, 1),
                Padding = new Thickness(0, 8, 0, 0),
                Margin = new Thickness(0, 0, 0, 12),
                Background = Brushes.Transparent,
                DataContext = dataContext
            };
            panel.SetResourceReference(Border.BorderBrushProperty, "ShellGearSharedBorderBrush");

            var content = new StackPanel();
            var header = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var titlePanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            FrameworkElement pairIcon = CreatePairIcon(18, "ShellGearPairEmblemBrush");
            pairIcon.Margin = new Thickness(0, 0, 8, 0);
            pairIcon.VerticalAlignment = VerticalAlignment.Center;
            titlePanel.Children.Add(pairIcon);
            TextBlock titleText = CreateText(title, "ShellParamLabelFontSize", "ShellGearSharedTitleBrush", GearTitleWeight, wrap: false);
            titlePanel.Children.Add(titleText);
            header.Children.Add(titlePanel);

            var scopePanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            TextBlock scopeLead = CreateText("同时用于", "ShellAuxFontSize", "ShellGearSubtitleBrush", FontWeights.Normal, wrap: false);
            scopeLead.Margin = new Thickness(0, 0, 5, 0);
            scopePanel.Children.Add(scopeLead);
            TextBlock scopeSun = CreateText("太阳轮", "ShellAuxFontSize", "ShellGearCommonSunBrush", FontWeights.Normal, wrap: false);
            scopeSun.Margin = new Thickness(0, 0, 5, 0);
            scopePanel.Children.Add(scopeSun);
            TextBlock scopeJoin = CreateText("与", "ShellAuxFontSize", "ShellGearCommonJoinBrush", FontWeights.Normal, wrap: false);
            scopeJoin.Margin = new Thickness(0, 0, 5, 0);
            scopePanel.Children.Add(scopeJoin);
            TextBlock scopePlanet = CreateText("行星轮", "ShellAuxFontSize", "ShellGearCommonPlanetBrush", FontWeights.Normal, wrap: false);
            scopePlanet.Margin = new Thickness(0, 0, 5, 0);
            scopePanel.Children.Add(scopePlanet);
            if (total > 0)
            {
                scopePanel.Children.Add(CreateText(
                    "· " + total + " 项共用参数",
                    "ShellAuxFontSize",
                    "ShellGearSubtitleBrush",
                    FontWeights.Normal,
                    wrap: false));
            }
            Grid.SetColumn(scopePanel, 1);
            header.Children.Add(scopePanel);
            content.Children.Add(header);

            if (mainCards.Count > 0)
                content.Children.Add(BuildSharedGroup(mainCards));
            if (foldSection != null)
                content.Children.Add(foldSection);

            panel.Child = content;
            return panel;
        }

        private static StackPanel BuildSharedGroup(IReadOnlyList<BuiltCard> cards)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var panel = new GearSharedFieldsPanel();
            foreach (BuiltCard card in cards)
                panel.Children.Add(card.Root);
            stack.Children.Add(panel);
            return stack;
        }

        private static FrameworkElement CreateGeometryExpander(string headerText, UIElement? content, bool sharedBand)
        {
            var expander = new Expander
            {
                Header = CreateText(headerText, "ShellAuxFontSize", "ShellGearDetailInkBrush", FontWeights.Normal, wrap: true),
                IsExpanded = false,
                Margin = new Thickness(0),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Top,
                Content = content
            };
            if (Application.Current?.TryFindResource("ShellParameterExpanderStyle") is Style expanderStyle)
                expander.Style = expanderStyle;
            expander.SetResourceReference(Control.ForegroundProperty, "ShellGearDetailInkBrush");
            var wrapper = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Margin = sharedBand ? new Thickness(0) : new Thickness(0, 7, 0, 0),
                Child = expander
            };
            wrapper.SetResourceReference(
                Border.BorderBrushProperty,
                sharedBand ? "ShellGearSharedDividerBrush" : "ShellGearDetailLineBrush");
            return wrapper;
        }

        private static StackPanel BuildGroup(string? title, IReadOnlyList<BuiltCard> cards)
        {
            var stack = new StackPanel();
            if (!string.IsNullOrWhiteSpace(title))
            {
                TextBlock heading = CreateText(title, "ShellAuxFontSize", "ShellGearSubtitleBrush", FontWeights.Medium, wrap: true);
                heading.Margin = new Thickness(0, 6, 0, 4);
                stack.Children.Add(heading);
            }
            else
            {
                stack.Margin = new Thickness(0, 8, 0, 0);
            }
            var panel = new ShellParameterCardPanel();
            foreach (BuiltCard card in cards)
                panel.Children.Add(card.Root);
            stack.Children.Add(panel);
            return stack;
        }

        private static BuiltCard? BuildFieldCard(
            CTANBasicContentPageObj pageObject,
            string objectDisplayName,
            FieldSpec spec,
            FrameworkElement sourceControl,
            CTANInvGear dataContext,
            int gearIndex,
            bool isShared,
            Action<ShellParameterEntry> openParameterHelp,
            bool ensureFullTextToolTip = false)
        {
            FrameworkElement? presentedControl = CreatePresentedControl(sourceControl);
            if (presentedControl == null)
                return null;
            presentedControl.DataContext = dataContext;
            if (ensureFullTextToolTip
                && presentedControl is ComboBox tooltipCombo
                && tooltipCombo.ToolTip == null)
            {
                tooltipCombo.SetBinding(
                    FrameworkElement.ToolTipProperty,
                    new Binding("SelectedItem.Key")
                    {
                        RelativeSource = new RelativeSource(RelativeSourceMode.Self)
                    });
            }

            GearFieldStyle style = isShared
                ? GearFieldStyle.Shared
                : (gearIndex == 0 ? GearFieldStyle.Sun : GearFieldStyle.Planet);
            string inkKey = style switch
            {
                GearFieldStyle.Shared => "ShellGearSharedInkBrush",
                GearFieldStyle.Sun => "ShellGearSunInkBrush",
                _ => "ShellGearPlanetInkBrush"
            };
            string fieldBrushKey = style switch
            {
                GearFieldStyle.Shared => "ShellGearSharedFieldBrush",
                GearFieldStyle.Sun => "ShellGearSunFieldBrush",
                _ => "ShellGearPlanetFieldBrush"
            };
            string fieldBorderKey = style switch
            {
                GearFieldStyle.Shared => "ShellGearSharedFieldBorderBrush",
                GearFieldStyle.Sun => "ShellGearSunFieldBorderBrush",
                _ => "ShellGearPlanetFieldBorderBrush"
            };
            string boxStyleKey = style switch
            {
                GearFieldStyle.Shared => "ShellGearSharedValueBoxStyle",
                GearFieldStyle.Sun => "ShellGearSunValueBoxStyle",
                _ => "ShellGearPlanetValueBoxStyle"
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

            TextBlock labelText = CreateText(spec.Label, "ShellParamLabelFontSize", "ShellGearLabelBrush", FontWeights.Normal, wrap: true);
            labelText.VerticalAlignment = VerticalAlignment.Center;
            if (spec.LabelToolTip != null)
                labelText.ToolTip = spec.LabelToolTip;
            labelRow.Children.Add(labelText);

            var helpButton = new Button
            {
                Content = "?",
                ToolTip = "查看“" + spec.Label + "”参数说明"
            };
            if (Application.Current?.TryFindResource("ShellParameterHelpButtonStyle") is Style helpStyle)
                helpButton.Style = helpStyle;
            AutomationProperties.SetName(helpButton, spec.Label + "参数说明");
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

            if (!string.IsNullOrWhiteSpace(spec.Unit))
            {
                TextBlock unitText = CreateText(spec.Unit, "ShellBaseFontSize", "ShellGearUnitBrush", FontWeights.Medium, wrap: false);
                ShellUnitDisplay.Attach(unitText, spec.Unit);
                unitText.Margin = new Thickness(9, 0, 0, 0);
                unitText.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(unitText, 2);
                valueGrid.Children.Add(unitText);
            }

            valueBox.Child = valueGrid;
            card.Children.Add(ShellPropertyRow.Create(labelRow, valueBox));

            if (spec.IsMirrored)
            {
                TextBlock note = CreateText("与另一轮旋向反向联动", "ShellAuxFontSize", "ShellGearSubtitleBrush", FontWeights.Normal, wrap: true);
                note.Margin = new Thickness(0, 6, 0, 0);
                card.Children.Add(note);
            }

            return new BuiltCard(card, presentedControl, spec);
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

        private static FrameworkElement CreatePairIcon(double size, string inkKey)
        {
            return CreateShellIcon("ShellIconPairGeometry", size, inkKey);
        }

        private static FrameworkElement CreateGearObjectIcon(int gearIndex, double size, string inkKey)
        {
            string iconKey = gearIndex == 0 ? "ShellIconSunGeometry" : "ShellIconPlanetGeometry";
            return CreateShellIcon(iconKey, size, inkKey);
        }

        private static FrameworkElement CreateShellIcon(string iconKey, double size, string inkKey)
        {
            if (Application.Current?.TryFindResource(iconKey) is not Geometry geometry)
                return new Grid { Width = size, Height = size };
            var icon = new Path
            {
                Data = geometry,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Fill = Brushes.Transparent,
                StrokeThickness = 1.75,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            icon.SetResourceReference(Shape.StrokeProperty, inkKey);
            return icon;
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

        private static TabControl? FindInnerCategoryTabControl(DependencyObject root)
        {
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            return FindInnerCategoryTabControlRecursive(root, visited);
        }

        private static TabControl? FindInnerCategoryTabControlRecursive(DependencyObject node, HashSet<DependencyObject> visited)
        {
            if (!visited.Add(node))
                return null;
            if (node is TabControl tabControl)
                return tabControl;
            foreach (DependencyObject child in ShellParameterDiscovery.GetLogicalChildren(node))
            {
                TabControl? found = FindInnerCategoryTabControlRecursive(child, visited);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static TabItem? FindCategoryTab(TabControl? categoryTab, string header, string name)
        {
            if (categoryTab == null)
                return null;
            return categoryTab.Items.OfType<TabItem>().FirstOrDefault(tabItem =>
                string.Equals(tabItem.Header?.ToString(), header, StringComparison.Ordinal)
                || string.Equals(tabItem.Name, name, StringComparison.Ordinal));
        }

        private static void CategoryTab_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 仅处理内层 TabControl 自身的页签切换；过滤 ComboBox 等子控件冒泡的 SelectionChanged。
            if (!ReferenceEquals(e.OriginalSource, sender) || sender is not TabControl categoryTab)
                return;
            UpdateCategoryTabConstraint(categoryTab);
        }

        private static void UpdateCategoryTabConstraint(TabControl categoryTab)
        {
            if (!sCategoryTabStates.TryGetValue(categoryTab, out CategoryTabState? state) || state == null)
                return;

            bool migratedTabActive = categoryTab.SelectedItem is TabItem selectedTab
                && state.MigratedTabs.Contains(selectedTab);
            if (migratedTabActive)
            {
                if (categoryTab.GetBindingExpression(FrameworkElement.WidthProperty) == null)
                {
                    categoryTab.SetBinding(
                        FrameworkElement.WidthProperty,
                        new Binding("ViewportWidth")
                        {
                            Source = state.Viewport,
                            Mode = BindingMode.OneWay,
                            Converter = new GearViewportInsetConverter(CategoryTabViewportInset)
                        });
                }
                categoryTab.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                categoryTab.ClearValue(FrameworkElement.WidthProperty);
                categoryTab.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        }

        private static List<FieldSpec> GetSpecs(int gridIndex, CTANInvGear? sourceGear = null)
        {
            if (gridIndex >= 4 && gridIndex <= 7 && sourceGear != null)
            {
                string[] displaySource = gridIndex switch
                {
                    4 => CTANInvGear.mApplicationParaText,
                    5 => CTANInvGear.mTolerenceParaText,
                    6 => CTANInvGear.mAssembleParaText,
                    7 => CTANBasicContentPageObj.mShaftAssembleText,
                    _ => Array.Empty<string>()
                };
                return GetOriginalGridSpecs(
                    sourceGear,
                    gridIndex,
                    displaySource,
                    gridIndex == 4 ? SharedApplicationKeys : null);
            }
            string[] source = gridIndex switch
            {
                0 => CTANInvGear.mGeometryParaText,
                1 => CTANInvGear.mOtherGeometryParaText,
                2 => CTANInvGear.mMaterialParaText,
                3 => CTANInvGear.mManufactureParaText,
                _ => Array.Empty<string>()
            };
            int count = source.Length / 2;
            var specs = new List<FieldSpec>(count);
            for (int i = 0; i < count; i++)
            {
                string label = source[2 * i];
                string unit = source[2 * i + 1];
                if (string.IsNullOrWhiteSpace(label))
                    continue;
                specs.Add(new FieldSpec(
                    label,
                    unit,
                    gridIndex,
                    row: i + 1,
                    isShared: gridIndex <= 1 && SharedGeometryLabels.Contains(label),
                    isMirrored: gridIndex == 0 && string.Equals(label, "旋向", StringComparison.Ordinal)));
            }
            return specs;
        }

        private static List<FieldSpec> GetApplicationSpecs(CTANInvGear gear)
        {
            return GetOriginalGridSpecs(
                gear,
                4,
                CTANInvGear.mApplicationParaText,
                SharedApplicationKeys);
        }

        private static List<FieldSpec> GetOriginalGridSpecs(
            CTANInvGear gear,
            int gridIndex,
            string[] source,
            HashSet<string>? sharedKeys)
        {
            int count = source.Length / 2;
            CTANGridWithControl? grid = null;
            if (gear?.mInputGridList != null && gridIndex >= 0 && gridIndex < gear.mInputGridList.Length)
                grid = gear.mInputGridList[gridIndex];

            var specs = new List<FieldSpec>(count);
            for (int i = 0; i < count; i++)
            {
                int row = i + 1;
                string dataKey = source[2 * i];
                string fallbackUnit = source[2 * i + 1];
                string label = grid != null ? ReadDisplayCellText(grid, row, 0) : string.Empty;
                if (string.IsNullOrWhiteSpace(label))
                    label = dataKey;
                string unit = grid != null ? ReadDisplayCellText(grid, row, 1) : fallbackUnit;
                object? labelToolTip = grid != null ? ReadCellToolTip(grid, row, 0) : null;
                specs.Add(new FieldSpec(
                    label,
                    unit,
                    gridIndex,
                    row: row,
                    isShared: sharedKeys != null && sharedKeys.Contains(dataKey),
                    isMirrored: false,
                    dataKey: dataKey,
                    labelToolTip: labelToolTip));
            }
            return specs;
        }

        private static string ReadDisplayCellText(CTANGridWithControl grid, int row, int col)
        {
            if (grid.mControlTable == null || row < 0 || row >= grid.mControlTable.Length)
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
            return (cellObject as TextBox)?.Text ?? string.Empty;
        }

        private static object? ReadCellToolTip(CTANGridWithControl grid, int row, int col)
        {
            if (grid.mControlTable == null || row < 0 || row >= grid.mControlTable.Length)
                return null;
            CTANObject[]? cells = grid.mControlTable[row];
            if (cells == null || col < 0 || col >= cells.Length)
                return null;
            return (cells[col]?.mObject as FrameworkElement)?.ToolTip;
        }

        private static FrameworkElement? GetOriginalControl(CTANInvGear? gear, int gridIndex, int row)
        {
            if (gear?.mInputGridList == null || gridIndex < 0 || gridIndex >= gear.mInputGridList.Length)
                return null;
            CTANGridWithControl? grid = gear.mInputGridList[gridIndex];
            if (grid?.mControlTable == null || row < 0 || row >= grid.mControlTable.Length)
                return null;
            CTANObject[]? rowCells = grid.mControlTable[row];
            if (rowCells == null || rowCells.Length <= 2)
                return null;
            return rowCells[2]?.mObject as FrameworkElement;
        }

        private static int GetMainGroupIndex(string label)
        {
            if (string.Equals(label, "旋向", StringComparison.Ordinal)
                || string.Equals(label, "齿数", StringComparison.Ordinal))
            {
                return 0;
            }
            switch (label)
            {
                case "设计齿宽":
                case "齿顶高系数":
                case "齿廓变位系数":
                case "顶隙系数":
                case "齿根圆角系数":
                    return 1;
                default:
                    return 2;
            }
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

        private enum GearFieldStyle
        {
            Shared,
            Sun,
            Planet
        }

        private sealed class FieldSpec
        {
            public FieldSpec(
                string label,
                string unit,
                int gridIndex,
                int row,
                bool isShared,
                bool isMirrored,
                string? dataKey = null,
                object? labelToolTip = null)
            {
                Label = label;
                Unit = unit;
                GridIndex = gridIndex;
                Row = row;
                IsShared = isShared;
                IsMirrored = isMirrored;
                DataKey = dataKey ?? label;
                LabelToolTip = labelToolTip;
            }

            public string Label { get; }
            public string Unit { get; }
            public int GridIndex { get; }
            public int Row { get; }
            public bool IsShared { get; }
            public bool IsMirrored { get; }
            public string DataKey { get; }
            public object? LabelToolTip { get; }
        }

        private sealed class BuiltCard
        {
            public BuiltCard(FrameworkElement root, FrameworkElement control, FieldSpec spec)
            {
                Root = root;
                Control = control;
                Spec = spec;
            }

            public FrameworkElement Root { get; }
            public FrameworkElement Control { get; }
            public FieldSpec Spec { get; }
        }

        private sealed class CategoryTabState
        {
            public CategoryTabState(CTANScrollPage viewport, IEnumerable<TabItem> migratedTabs)
            {
                Viewport = viewport;
                MigratedTabs = new HashSet<TabItem>(migratedTabs);
            }

            public CTANScrollPage Viewport { get; }
            public HashSet<TabItem> MigratedTabs { get; }
        }

        /// <summary>
        /// 齿轮副共用参数带专用列布局：容器宽 &gt; 900DIP×字号倍率时 4 列，
        /// &lt;= 900×倍率时 2 列，&lt;= 420×倍率时 1 列；不改动全局 ShellParameterCardPanel 的 2/1 列规则。
        /// </summary>
        private sealed class GearSharedFieldsPanel : Panel
        {
            private const double BaseTwoColumnThreshold = 420.0;
            private const double BaseColumnGap = 15.0;
            private const double BaseRowGap = 4.0;
            private const double FallbackMinCardWidth = 200.0;

            private static double GetScale(FrameworkElement element)
            {
                if (element.TryFindResource("ShellParamLabelFontSize") is double fontSize && fontSize > 0)
                    return Math.Max(1.0, fontSize / 13.0);
                return Math.Max(1.0, UiAppearanceManager.Current.Scale);
            }

            private static void ComputeMetrics(
                double width,
                double scale,
                out int columns,
                out double cardWidth,
                out double columnGap,
                out double rowGap)
            {
                columnGap = BaseColumnGap * scale;
                rowGap = BaseRowGap * scale;
                bool finite = !double.IsInfinity(width) && !double.IsNaN(width) && width > 0;
                if (!finite)
                {
                    columns = 2;
                    cardWidth = FallbackMinCardWidth * scale;
                    return;
                }
                // Property rows need room for both the label and a usable editor.
                if (width > BaseTwoColumnThreshold * scale)
                    columns = 2;
                else
                    columns = 1;
                cardWidth = Math.Max(0, (width - columnGap * (columns - 1)) / columns);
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

        /// <summary>
        /// 物性/加工对象双区自适应列：保留与 M2-A 卡片一致的动态字号换算，
        /// 仅在可用宽度足以容纳两轮独立区（含较长枚举显示文本与对象小字）时并排，否则上下堆叠。
        /// </summary>
        private sealed class GearObjectColumnsPanel : Panel
        {
            private const double BaseMinPanelWidth = 280.0;
            private const double BaseColumnGap = 20.0;
            private const double BaseRowGap = 20.0;

            private static double GetScale(FrameworkElement element)
            {
                if (element.TryFindResource("ShellParamLabelFontSize") is double fontSize && fontSize > 0)
                    return Math.Max(1.0, fontSize / 13.0);
                return Math.Max(1.0, UiAppearanceManager.Current.Scale);
            }

            private static void ComputeMetrics(
                double width,
                double scale,
                out int columns,
                out double panelWidth,
                out double columnGap,
                out double rowGap)
            {
                columnGap = BaseColumnGap * scale;
                rowGap = BaseRowGap * scale;
                double minWidth = BaseMinPanelWidth * scale;
                bool finite = !double.IsInfinity(width) && !double.IsNaN(width) && width > 0;
                if (!finite)
                {
                    columns = 2;
                    panelWidth = minWidth;
                    return;
                }
                if (width >= minWidth * 2 + columnGap)
                {
                    columns = 2;
                    panelWidth = (width - columnGap) / 2.0;
                }
                else
                {
                    columns = 1;
                    panelWidth = Math.Max(0, width);
                }
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                double scale = GetScale(this);
                ComputeMetrics(availableSize.Width, scale, out int columns, out double panelWidth, out double columnGap, out double rowGap);
                double totalHeight = 0;
                double rowHeight = 0;
                for (int i = 0; i < InternalChildren.Count; i++)
                {
                    UIElement child = InternalChildren[i];
                    child.Measure(new Size(panelWidth, double.PositiveInfinity));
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
                    : panelWidth * columns + columnGap * (columns - 1);
                return new Size(desiredWidth, totalHeight);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                double scale = GetScale(this);
                ComputeMetrics(finalSize.Width, scale, out int columns, out double panelWidth, out double columnGap, out double rowGap);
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
                        double x = column * (panelWidth + columnGap);
                        InternalChildren[i].Arrange(new Rect(x, y, panelWidth, rowHeight));
                    }
                    y += rowHeight;
                    if (rowEnd < InternalChildren.Count)
                        y += rowGap;
                }
                return finalSize;
            }
        }

        private sealed class GearViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public GearViewportInsetConverter(double inset)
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
}
