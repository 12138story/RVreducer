using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private sealed class ModelTreeEntry
        {
            internal ModelTreeEntry(string key, string title, string module, CTANBasicContentPageObj? page = null,
                Action? select = null, string status = "", string? detail = null)
            { Key = key; Title = title; Module = module; Page = page; Select = select; Status = status; Detail = detail ?? title; }
            public string Key { get; }
            public string Title { get; }
            public string Module { get; }
            public CTANBasicContentPageObj? Page { get; }
            public Action? Select { get; }
            public string Status { get; }
            public string Detail { get; }
            public bool IsAssembly => Key is "gear" or "cycloid" or "shaft" or "main";
            public List<ModelTreeEntry> Children { get; } = new();
        }

        private CTANRVSet? mHierarchyRoot;
        private bool mSyncingHierarchy;
        private string? mHierarchyLastSelection;
        private string? mHierarchyRequestedSelection;
        private CTANBasicContentPageObj? mHierarchyPageAtRequest;
        private string? mHierarchyPointerSelection;
        private readonly Dictionary<string, TreeViewItem> mHierarchyItems = new(StringComparer.Ordinal);

        private ModelTreeEntry ModelEntry(string key, string title, string module, CTANBasicContentPageObj page,
            Action? select = null, string status = "", string? detail = null) =>
            new(key, title, module, page, select ?? (() => OpenShellModule(module, page, true, routeToAssembly: false)), status, detail);

        private ModelTreeEntry BuildModelHierarchy()
        {
            var rv = mRVElementSet;
            var root = ModelEntry("rv", "整机与工况", ShellNavigationCatalog.ConditionsModuleId, rv);
            var gear = rv.mInvGearPair;
            var gears = ModelEntry("gear", "渐开线齿轮副", "gear", gear);
            root.Children.Add(gears);
            var sun = ModelEntry("gear/sun", "太阳轮", "gear", gear.mGears[0]);
            sun.Children.Add(ModelEntry("gear/sun/load", "载荷与转速", "gear", gear.mTorque));
            gears.Children.Add(sun);
            gears.Children.Add(ModelEntry("gear/planet", "行星轮", "gear", gear.mGears[1]));

            var pair = rv.mCycloidGearPair;
            var cycloid = ModelEntry("cycloid", "摆线针轮副", "cycloid", pair);
            root.Children.Add(cycloid);
            cycloid.Children.Add(ModelEntry("cycloid/pinwheel", "针轮", "cycloid", pair.mGear));
            for (int i = 0; i < pair.mCycloidPinionList.Length; i++)
            {
                string side = i == 0 ? "A" : i == 1 ? "B" : (i + 1).ToString();
                var wheel = ModelEntry("cycloid/wheel" + i, "摆线轮 " + side, "cycloid", pair.mCycloidPinionList[i]);
                if (i < pair.mSlewingBearingList.Length)
                    wheel.Children.Add(ModelEntry(wheel.Key + "/needle", "配套滚针支承", "cycloid", pair.mSlewingBearingList[i],
                        detail: "摆线轮 " + side + " 的配套滚针支承；与曲轴上的装配引用共用参数"));
                cycloid.Children.Add(wheel);
            }

            var c = ManualChecksBuildContext();
            var sys = rv.mCrankShaftSystem;
            var shaft = ModelEntry("shaft", "曲轴系", "shaft", sys, () =>
            {
                GoManualStep(2);
                SelectPageObject(sys, sys.mTreeViewItem, true);
            });
            root.Children.Add(shaft);
            var crank = ModelEntry("shaft/crank", "曲轴", "shaft", sys.mCrankShaft, () => GoManualStep(1));
            shaft.Children.Add(crank);
            var axes = new ModelTreeEntry("shaft/crank/axes", "轴段", "shaft");
            crank.Children.Add(axes);
            var geometries = BuildManualAxisGeometryInfos(c.DesignPage!);
            foreach (var info in geometries.OrderBy(x => x.SplitIndex))
            {
                int original = info.OriginalIndex, split = info.SplitIndex;
                string key = "shaft/crank/axes/" + split;
                axes.Children.Add(new ModelTreeEntry(key, info.DisplayName, "shaft", select: () =>
                {
                    mHierarchyRequestedSelection = key;
                    SelectManualAxisGeometry(original, split);
                }, detail: info.DisplayName + " · Ø" + FormatManualAxisGeometryNumber(info.OuterDiameter)
                    + " · 长 " + FormatManualAxisGeometryNumber(info.Length) + " mm"));
            }
            if (axes.Children.Count == 0)
                axes.Children.Add(new ModelTreeEntry("shaft/crank/axes/new", "插入轴段…", "shaft", select: () => GoManualStep(1), status: "操作"));

            var unmounted = new ModelTreeEntry("shaft/unmounted", "未装配部件", "shaft");
            var reserve = new ModelTreeEntry("shaft/reserve", "备用支承", "shaft");
            var seen = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);
            ModelTreeEntry Part(string key, string title, CTANBasicContentPageObj page, bool mounted, bool shared = false)
            {
                seen.Add(page);
                return ModelEntry(key, title, "shaft", page, () => SelectManualComponent(page),
                    mounted ? shared ? "引用" : "" : "未装",
                    shared ? title + " · 装配引用，参数与对应传动副对象共享；" + (mounted ? "已装配" : "未装配")
                           : title + " · " + (mounted ? "已装配" : "未装配"));
            }
            void AddPart(ModelTreeEntry entry, bool mounted, bool spare = false) =>
                (spare ? reserve : mounted ? crank : unmounted).Children.Add(entry);
            for (int i = 0; i < sys.mCrankShaftSystemGearList.Count; i++)
            {
                var item = sys.mCrankShaftSystemGearList[i];
                bool shared = ManualChecksSharesSource(item, c.FixedSun) || ManualChecksSharesSource(item, c.FixedPlanet);
                string name = ManualChecksSharesSource(item, c.FixedSun) ? "太阳轮" : ManualChecksSharesSource(item, c.FixedPlanet) ? "行星轮" : ManualChecksGetHeader(item, "齿轮");
                bool mounted = ManualChecksIsGearMounted(item, c.Shaft);
                AddPart(Part("shaft/gear/" + i, name, item, mounted, shared), mounted);
            }
            for (int i = 0; i < sys.mBearingList.Count; i++)
            {
                var item = sys.mBearingList[i];
                bool mounted = ManualChecksIsBearingMounted(item, c.Shaft);
                int side = ResolveShaftSupportEnd(item);
                string name = side == 1 ? "左端支承" : side == 2 ? "右端支承" : ManualChecksGetHeader(item, "支承");
                AddPart(Part("shaft/bearing/" + i, name, item, mounted), mounted, item.IsShaftReserve);
            }
            for (int i = 0; i < sys.mCrankShaftSystemCycloidPinionList.Count; i++)
            {
                var item = sys.mCrankShaftSystemCycloidPinionList[i];
                int source = Array.FindIndex(pair.mCycloidPinionList, fixedWheel => ManualChecksSharesSource(item, fixedWheel));
                string name = source >= 0 ? "摆线轮 " + (source == 0 ? "A" : source == 1 ? "B" : (source + 1).ToString()) : ManualChecksGetHeader(item, "摆线轮");
                bool mounted = ManualChecksIsCycloidMounted(item, c.Shaft);
                var wheel = Part("shaft/wheel/" + i, name, item, mounted, source >= 0);
                if (source >= 0 && source < pair.mSlewingBearingList.Length)
                {
                    var needle = ManualChecksFindAlias(sys.mCrankShaftSystemSlewingBearingList, pair.mSlewingBearingList[source], rv,
                        b => ManualChecksIsNeedleMounted(b, c.Shaft));
                    if (needle != null && !seen.Contains(needle))
                        wheel.Children.Add(Part(wheel.Key + "/needle", "配套滚针支承", needle, ManualChecksIsNeedleMounted(needle, c.Shaft), true));
                }
                AddPart(wheel, mounted);
            }
            for (int i = 0; i < sys.mCrankShaftSystemSlewingBearingList.Count; i++)
            {
                var item = sys.mCrankShaftSystemSlewingBearingList[i];
                if (seen.Contains(item)) continue;
                bool mounted = ManualChecksIsNeedleMounted(item, c.Shaft);
                AddPart(Part("shaft/needle/" + i, ManualChecksGetHeader(item, "滚针支承"), item, mounted), mounted);
            }
            if (unmounted.Children.Count > 0) shaft.Children.Add(unmounted);
            if (reserve.Children.Count > 0) shaft.Children.Add(reserve);
            // Missing roles are explicit actions, not fabricated part objects.
            var add = new ModelTreeEntry("shaft/add", "添加装配…", "shaft");
            if (!c.PlanetInstalled) add.Children.Add(new ModelTreeEntry("shaft/add/planet", "装配行星轮…", "shaft", select: OpenManualGear, status: "操作"));
            if (!c.LeftInstalled) add.Children.Add(new ModelTreeEntry("shaft/add/left", "配置左端支承…", "shaft", select: () => OpenManualSupport(1), status: "操作"));
            if (!c.RightInstalled) add.Children.Add(new ModelTreeEntry("shaft/add/right", "配置右端支承…", "shaft", select: () => OpenManualSupport(2), status: "操作"));
            if (!c.WheelInstalledA) add.Children.Add(new ModelTreeEntry("shaft/add/wheelA", "装配摆线轮 A…", "shaft", select: () => OpenManualCycloidWheel(0), status: "操作"));
            if (!c.WheelInstalledB) add.Children.Add(new ModelTreeEntry("shaft/add/wheelB", "装配摆线轮 B…", "shaft", select: () => OpenManualCycloidWheel(1), status: "操作"));
            if (!c.SunInstalled) add.Children.Add(new ModelTreeEntry("shaft/add/sun", "装配太阳轮…", "shaft", select: OpenManualSunGear, status: "操作"));
            if (add.Children.Count > 0) shaft.Children.Add(add);

            var main = ModelEntry("main", "主轴与支承", "main", rv.mMainBearing);
            root.Children.Add(main);
            foreach (bool left in new[] { true, false })
            {
                var side = rv.mMainBearing.GetMainBearingSide(left);
                string title = left ? "左主轴承" : "右主轴承";
                main.Children.Add(side != null
                    ? ModelEntry("main/" + (left ? "left" : "right"), title, "main", side, () => OpenMainBearingSide(left))
                    : new ModelTreeEntry("main/" + (left ? "left" : "right"), title + "选型…", "main", select: () => OpenMainBearingSide(left), status: "操作"));
            }
            foreach (var other in rv.mMainBearing.mBearingList.Where(b => !ReferenceEquals(b, rv.mMainBearing.GetMainBearingSide(true)) && !ReferenceEquals(b, rv.mMainBearing.GetMainBearingSide(false))))
                main.Children.Add(ModelEntry("main/extra/" + other.mID, ManualChecksGetHeader(other, "其他主轴承"), "main", other));
            return root;
        }

        private void RefreshModelHierarchy()
        {
            if (ModelHierarchyTree == null || !mShellNavigationInitialized || mSyncingHierarchy) return;
            mSyncingHierarchy = true;
            try
            {
                if (!ReferenceEquals(mHierarchyRoot, mRVElementSet))
                {
                    mHierarchyRoot = mRVElementSet;
                    ModelHierarchyTree.Items.Clear();
                    mHierarchyItems.Clear();
                    mHierarchyLastSelection = null;
                    mHierarchyRequestedSelection = null;
                    mHierarchyPageAtRequest = null;
                }
                var root = BuildModelHierarchy();
                var live = new HashSet<string>(StringComparer.Ordinal);
                ReconcileModelItems(ModelHierarchyTree.Items, new[] { root }, live, 0);
                foreach (string key in mHierarchyItems.Keys.Where(key => !live.Contains(key)).ToArray()) mHierarchyItems.Remove(key);
                if (mHierarchyRequestedSelection != null && mHierarchyItems.TryGetValue(mHierarchyRequestedSelection, out var candidate)
                    && candidate.Tag is ModelTreeEntry pending
                    && (pending.Module != mCurrentShellModule?.Id || pending.Page != null && !ReferenceEquals(pending.Page, mSelectedPageObject)
                        || pending.Page == null && (!ReferenceEquals(mHierarchyPageAtRequest, mSelectedPageObject)
                            || pending.Select != null && (!pending.Key.Contains("/axes/") || mManualStep != 1))))
                    mHierarchyRequestedSelection = null;
                var chosen = mHierarchyRequestedSelection != null && mHierarchyItems.TryGetValue(mHierarchyRequestedSelection, out var requested)
                    ? requested : mHierarchyItems.Values.FirstOrDefault(item => item.Tag is ModelTreeEntry entry
                        && ReferenceEquals(entry.Page, mSelectedPageObject) && entry.Module == mCurrentShellModule?.Id);
                if (chosen != null)
                {
                    string key = ((ModelTreeEntry)chosen.Tag).Key;
                    if (key != mHierarchyLastSelection)
                    {
                        for (var parent = ItemsControl.ItemsControlFromItemContainer(chosen) as TreeViewItem; parent != null;
                            parent = ItemsControl.ItemsControlFromItemContainer(parent) as TreeViewItem) parent.IsExpanded = true;
                    }
                    // Selecting a hidden descendant asks WPF to bring it into view and
                    // reopens the branch. Keep the engineering selection, but show no
                    // misleading ancestor highlight while that object is hidden.
                    bool visible = true;
                    for (var parent = ItemsControl.ItemsControlFromItemContainer(chosen) as TreeViewItem; parent != null;
                        parent = ItemsControl.ItemsControlFromItemContainer(parent) as TreeViewItem)
                        visible &= parent.IsExpanded;
                    if (visible) chosen.IsSelected = true;
                    else if (ModelHierarchyTree.SelectedItem is TreeViewItem hiddenSelection) hiddenSelection.IsSelected = false;
                    mHierarchyLastSelection = key;
                }
            }
            finally { mSyncingHierarchy = false; }
        }

        private void ReconcileModelItems(ItemCollection items, IEnumerable<ModelTreeEntry> entries, HashSet<string> live, int depth)
        {
            int index = 0;
            foreach (var entry in entries)
            {
                live.Add(entry.Key);
                if (!mHierarchyItems.TryGetValue(entry.Key, out var item))
                {
                    item = new TreeViewItem { IsExpanded = depth == 0 };
                    item.SetResourceReference(FrameworkElement.StyleProperty, "ShellHierarchyItemStyle");
                    item.Expanded += ModelBranchExpansionChanged;
                    item.Collapsed += ModelBranchExpansionChanged;
                    mHierarchyItems.Add(entry.Key, item);
                }
                item.Tag = entry;
                item.ToolTip = entry.Detail;
                AutomationProperties.SetAutomationId(item, "ModelTree/" + entry.Key);
                AutomationProperties.SetName(item, entry.Title);
                if (item.Header is not Grid header)
                {
                    header = new Grid();
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(21) });
                    header.ColumnDefinitions.Add(new ColumnDefinition());
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var icon = new System.Windows.Shapes.Path();
                    icon.SetResourceReference(FrameworkElement.StyleProperty, "ShellModelIconStyle");
                    var label = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                    var state = new TextBlock { Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    state.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
                    state.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                    Grid.SetColumn(label, 1); Grid.SetColumn(state, 2);
                    header.Children.Add(icon); header.Children.Add(label); header.Children.Add(state); item.Header = header;
                }
                ((System.Windows.Shapes.Path)header.Children[0]).SetResourceReference(System.Windows.Shapes.Path.DataProperty, ModelIconKey(entry));
                ((TextBlock)header.Children[1]).Text = entry.Title;
                ((TextBlock)header.Children[2]).Text = entry.Status;
                header.SetBinding(FrameworkElement.WidthProperty, new Binding(nameof(FrameworkElement.ActualWidth))
                { Source = ModelHierarchyTree, Converter = new ManualChecksInsetConverter(22 + 14 * depth), Mode = BindingMode.OneWay });
                var navigation = entry.Page == null ? null : FindShellNavigationObject(entry.Page);
                item.ContextMenu = navigation == null ? null : entry.Module == "shaft"
                    ? ResolveShaftPartsContextMenu(navigation) : navigation.TreeItem.ContextMenu;
                if (items.IndexOf(item) != index)
                {
                    if ((ItemsControl.ItemsControlFromItemContainer(item) ?? item.Parent as ItemsControl) is ItemsControl owner) owner.Items.Remove(item);
                    items.Insert(index, item);
                }
                ReconcileModelItems(item.Items, entry.Children, live, depth + 1);
                index++;
            }
            while (items.Count > index) items.RemoveAt(index);
        }

        private void ModelBranchExpansionChanged(object sender, RoutedEventArgs e)
        {
            // WPF owns independent expansion state; selection never collapses sibling branches.
            e.Handled = true;
            if (!mSyncingHierarchy) QueueNavigationExpansionRefresh();
        }

        private static string ModelIconKey(ModelTreeEntry entry)
        {
            string kind = entry.Status == "操作" || entry.Key == "shaft/add" ? "Add"
                : entry.Key == "rv" ? "Assembly"
                : entry.Key == "gear" ? "GearPair"
                : entry.Key == "cycloid" ? "CycloidPair"
                : entry.Key == "shaft" || entry.Key == "shaft/crank" ? "Shaft"
                : entry.Key == "main" ? "MainShaft"
                : entry.Key == "gear/sun/load" ? "Load"
                : entry.Key == "shaft/crank/axes" || entry.Key == "shaft/unmounted" || entry.Key == "shaft/reserve" ? "Group"
                : entry.Key.StartsWith("shaft/crank/axes/", StringComparison.Ordinal) ? "Section"
                : entry.Page is CTANBearing || entry.Page is CTANSlewingBearing ? "Bearing"
                : entry.Key == "cycloid/pinwheel" ? "Ring"
                : entry.Key.StartsWith("cycloid/wheel", StringComparison.Ordinal) || entry.Key.StartsWith("shaft/wheel/", StringComparison.Ordinal) ? "Cycloid"
                : "Gear";
            return "ShellModelIcon" + kind + "Geometry";
        }

        private void ModelHierarchyTree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var source = e.OriginalSource as DependencyObject;
            while (source != null && !ReferenceEquals(source, ModelHierarchyTree))
            {
                if (source is TreeViewItem item && item.Tag is ModelTreeEntry entry)
                {
                    // Configuration actions and grouping rows never mutate the model on right click.
                    if (entry.Page == null) { item.ContextMenu = null; return; }
                    mHierarchyPointerSelection = entry.Key;
                    item.IsSelected = true;
                    return;
                }
                source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            }
        }

        private void ModelHierarchyTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (mSyncingHierarchy || e.NewValue is not TreeViewItem item || item.Tag is not ModelTreeEntry entry) return;
            // WPF promotes selection to a collapsed ancestor. This is an expansion action,
            // so retain the current engineering object rather than opening the ancestor page.
            if (!item.IsExpanded && mHierarchyLastSelection?.StartsWith(entry.Key + "/", StringComparison.Ordinal) == true
                && mHierarchyPointerSelection != entry.Key)
            {
                QueueNavigationExpansionRefresh();
                return;
            }
            mHierarchyPointerSelection = null;
            mHierarchyRequestedSelection = entry.Key;
            entry.Select?.Invoke();
            mHierarchyPageAtRequest = mSelectedPageObject;
            QueueNavigationExpansionRefresh();
        }

        private void ModelHierarchyTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject? source = e.OriginalSource as DependencyObject;
            while (source != null && !ReferenceEquals(source, ModelHierarchyTree))
            {
                if (source is System.Windows.Controls.Primitives.ToggleButton) return;
                if (source is TreeViewItem item && item.Tag is ModelTreeEntry entry)
                {
                    mHierarchyPointerSelection = entry.Key;
                    if (entry.Select == null && item.HasItems)
                    { item.IsExpanded = !item.IsExpanded; e.Handled = true; }
                    break;
                }
                source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            }
        }
    }
}
