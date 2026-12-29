using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private sealed class ShaftProxyNodeSpec
        {
            public ShellNavigationObject? NavigationObject { get; set; }
            public string? GroupKey { get; set; }
            public string? GroupTitle { get; set; }
            public List<ShaftProxyNodeSpec> Children { get; } = new List<ShaftProxyNodeSpec>();
            public bool ContainsSelected { get; set; }
        }

        private string mShaftPartsTreeSignature = string.Empty;
        private TreeViewItem? mShaftPendingGroupProxy;
        private TreeViewItem? mShaftReserveGroupProxy;
        private readonly Dictionary<string, bool> mShaftSupportGroupExpanded =
            new Dictionary<string, bool>(StringComparer.Ordinal);

        private CTANGirderPage? GetShaftSupportDesignPage()
        {
            return mRVElementSet?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage;
        }

        private static int NormalizeShaftSupportEnd(int side)
        {
            return side == 1 || side == 2 ? side : 0;
        }

        private int ResolveShaftSupportEnd(CTANBearing? bearing)
        {
            if (bearing == null)
                return 0;
            int side = 0;
            CTANGirderPage? designPage = GetShaftSupportDesignPage();
            if (designPage != null)
            {
                try
                {
                    side = designPage.SupportEndOf(bearing);
                }
                catch
                {
                    side = 0;
                }
            }
            side = NormalizeShaftSupportEnd(side);
            if (side == 0)
                side = NormalizeShaftSupportEnd(bearing.ShaftEndRole);
            return side;
        }

        private bool IsShaftSupportAssembled(CTANBearing bearing)
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null || bearing == null)
                return false;
            Shaft? currentShaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
            return ShaftAssemblyLinks.IsPageAssembledOnShaft(
                bearing,
                system,
                currentShaft,
                mRVElementSet);
        }

        private bool IsShaftCycloidWheelInstalledForHint(CTANCycloidPinion? pinion)
        {
            if (pinion == null)
                return false;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system != null)
            {
                Shaft? currentShaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
                try
                {
                    if (ShaftAssemblyLinks.IsPageAssembledOnShaft(
                            pinion,
                            system,
                            currentShaft,
                            mRVElementSet))
                    {
                        return true;
                    }
                }
                catch
                {
                }
            }
            CTANBearing? needle = FindShaftCycloidNeedleForWheel(pinion);
            return needle != null && IsShaftSupportAssembled(needle);
        }

        private bool IsShaftCycloidNeedleAssembledForHint(CTANSlewingBearing? needle)
        {
            if (needle == null)
                return false;
            if (IsShaftSupportAssembled(needle))
                return true;
            CTANCycloidPinion? wheel = FindShaftCycloidWheelForNeedle(needle);
            return wheel != null && IsShaftCycloidWheelInstalledForHint(wheel);
        }

        private static string BuildShaftCycloidNeedleHint(string letter, bool wheelInstalled)
        {
            return wheelInstalled
                ? "配套滚针随摆线轮 " + letter + " 一起装配，无需单独定位。"
                : "请先装配摆线轮 " + letter + "；配套滚针随摆线轮 " + letter + " 一起装配，无需单独定位。";
        }

        private static bool HasShaftSupportGeometry(CTANBearing bearing)
        {
            if (bearing == null)
                return false;
            try
            {
                return ShaftAssemblyLinks.TryValidateBearingGeometry(
                    bearing,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _,
                    out _);
            }
            catch
            {
                return false;
            }
        }

        private static string GetShaftSupportSummary(CTANBearing bearing)
        {
            if (bearing == null)
                return "待选型";
            try
            {
                string? summary = CTANGirderPage.DescribeEndSupport(bearing);
                return string.IsNullOrWhiteSpace(summary) ? "待选型" : summary!.Trim();
            }
            catch
            {
                return "待选型";
            }
        }

        private static string GetShaftSupportOriginalName(CTANBearing bearing)
        {
            if (bearing == null)
                return string.Empty;
            string header = bearing.mTreeViewItem?.Header?.ToString()?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(header))
                return header;
            string name = bearing.mTreeViewItem?.Name?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(name))
                return name;
            return bearing.GetDataKey() ?? string.Empty;
        }

        private static bool IsAllDigitsOrEmpty(string? text)
        {
            string value = (text ?? string.Empty).Trim();
            if (value.Length == 0)
                return true;
            foreach (char c in value)
            {
                if (c < '0' || c > '9')
                    return false;
            }
            return true;
        }

        private static bool IsGenericShaftSupportName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return true;
            string trimmed = name!.Trim();
            if (string.Equals(trimmed, "轴承", StringComparison.Ordinal)
                || string.Equals(trimmed, "支承", StringComparison.Ordinal)
                || string.Equals(trimmed, "未命名对象", StringComparison.Ordinal))
            {
                return true;
            }
            if ((trimmed.StartsWith("轴承", StringComparison.Ordinal)
                 || trimmed.StartsWith("支承", StringComparison.Ordinal))
                && IsAllDigitsOrEmpty(trimmed.Substring(2)))
            {
                return true;
            }
            foreach (string generated in new[]
                     {
                         "左端支承", "右端支承", "备用支承", "待分配支承",
                         "左端圆锥滚子支承", "右端圆锥滚子支承",
                         "左侧圆锥滚子轴承", "右侧圆锥滚子轴承",
                         "左侧角接触球轴承", "右侧角接触球轴承"
                     })
            {
                if (string.Equals(trimmed, generated, StringComparison.Ordinal))
                    return true;
            }
            foreach (string prefix in new[] { "左端支承", "右端支承", "备用支承", "待分配支承" })
            {
                if (trimmed.StartsWith(prefix, StringComparison.Ordinal)
                    && IsAllDigitsOrEmpty(trimmed.Substring(prefix.Length)))
                {
                    return true;
                }
            }
            return false;
        }

        private string GetShaftSupportStatusText(
            CTANBearing bearing,
            out bool assembled,
            out bool geometryComplete)
        {
            assembled = IsShaftSupportAssembled(bearing);
            geometryComplete = HasShaftSupportGeometry(bearing);
            if (bearing.IsShaftReserve)
                return "备用";
            if (assembled)
                return "已装配";
            return geometryComplete ? "待装配" : "待选型";
        }

        private static string GetShaftSupportRoleLabel(int side, bool reserve)
        {
            if (reserve)
                return "备用支承";
            if (side == 1)
                return "左端支承";
            if (side == 2)
                return "右端支承";
            return "待分配支承";
        }

        private string BuildShaftSupportCaption(CTANBearing bearing, out string toolTip)
        {
            int side = ResolveShaftSupportEnd(bearing);
            bool reserve = bearing.IsShaftReserve;
            string status = GetShaftSupportStatusText(bearing, out bool assembled, out bool geometryComplete);
            string roleLabel = GetShaftSupportRoleLabel(side, reserve);
            string originalName = GetShaftSupportOriginalName(bearing);
            string customName = IsGenericShaftSupportName(originalName) ? string.Empty : originalName;
            string summary = GetShaftSupportSummary(bearing);
            bool showOriginalName = reserve || side == 0;

            var parts = new List<string>();
            void AddPart(string? value)
            {
                string trimmed = (value ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(trimmed))
                    return;
                if (parts.Count > 0
                    && string.Equals(parts[parts.Count - 1], trimmed, StringComparison.Ordinal))
                {
                    return;
                }
                parts.Add(trimmed);
            }

            if (showOriginalName)
            {
                AddPart(originalName);
            }
            else if (!string.IsNullOrWhiteSpace(customName)
                     && !string.Equals(customName, roleLabel, StringComparison.Ordinal))
            {
                AddPart(customName);
            }
            AddPart(roleLabel);
            AddPart(status);
            string caption = string.Join(" · ", parts);

            var tipLines = new List<string>();
            if (!string.IsNullOrWhiteSpace(originalName))
                tipLines.Add("原名：" + originalName);
            tipLines.Add("位置：" + roleLabel + " · 类型与尺寸：" + summary + " · 状态：" + status);
            if (reserve)
            {
                tipLines.Add("备用参数不参与计算；点击上方“使用备用参数”指定到左端或右端。");
            }
            else if (assembled)
            {
                tipLines.Add("已装配；可在参数页修改定位，重装前请先卸下（保留参数）。");
            }
            else if (side == 0)
            {
                tipLines.Add(geometryComplete
                    ? "待分配；点击“选择安装位置”指定到左端或右端。"
                    : "待分配；请先点击“选择安装位置”指定到左端或右端。");
            }
            else if (geometryComplete)
            {
                tipLines.Add(side == 1
                    ? "已选型未装配；点击“装配左端支承”直接装配。"
                    : "已选型未装配；点击“装配右端支承”直接装配。");
            }
            else
            {
                tipLines.Add("待选型；请在右侧参数区完成选型后再装配。");
            }
            toolTip = string.Join("\n", tipLines);
            return caption;
        }

        private string BuildShaftTreeCaption(ShellNavigationObject navigationObject, out string? toolTip)
        {
            toolTip = null;
            if (navigationObject == null)
                return string.Empty;

            CTANBasicContentPageObj? pageObject = navigationObject.PageObject;
            if (pageObject is CTANBearing supportCandidate
                && TryGetCurrentCrankSupportBearing(supportCandidate, out CTANBearing? supportBearing)
                && supportBearing != null)
            {
                string supportCaption = BuildShaftSupportCaption(supportBearing, out string supportToolTip);
                toolTip = supportToolTip;
                return supportCaption;
            }

            string originalName = navigationObject.DisplayName ?? string.Empty;
            if (pageObject is CTANCycloidPinion pinion
                && TryGetShaftCycloidAliasIndex(pinion, out int wheelIndex, out bool wheelIsNeedle)
                && !wheelIsNeedle)
            {
                toolTip = string.IsNullOrWhiteSpace(originalName) ? null : "原名：" + originalName;
                return "摆线轮 " + GetShaftCycloidLetter(wheelIndex);
            }
            if (pageObject is CTANSlewingBearing slewing
                && TryGetShaftCycloidAliasIndex(slewing, out int needleIndex, out bool needleIsNeedle)
                && needleIsNeedle)
            {
                toolTip = string.IsNullOrWhiteSpace(originalName) ? null : "原名：" + originalName;
                return GetShaftCycloidLetter(needleIndex) + " 配套滚针";
            }
            return originalName;
        }

        private ShaftProxyNodeSpec? BuildShaftProxySpecTree(
            ShellNavigationModule module,
            CTANBasicContentPageObj? selectedObject)
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system?.mTreeViewItem == null || module == null)
                return null;

            var navByTreeItem = new Dictionary<TreeViewItem, ShellNavigationObject>(ReferenceEqualityComparer.Instance);
            var supportNavByPage = new Dictionary<CTANBasicContentPageObj, ShellNavigationObject>(ReferenceEqualityComparer.Instance);
            foreach (ShellNavigationObject navigationObject in module.Objects)
            {
                if (navigationObject?.TreeItem == null || navigationObject.PageObject == null)
                    continue;
                navByTreeItem[navigationObject.TreeItem] = navigationObject;
                if (TryGetCurrentCrankSupportBearing(navigationObject.PageObject, out _))
                    supportNavByPage[navigationObject.PageObject] = navigationObject;
            }

            ShaftProxyNodeSpec? rootSpec = BuildShaftRegularProxySpec(
                system.mTreeViewItem,
                navByTreeItem,
                selectedObject);
            if (rootSpec == null)
                return null;

            var classified = new List<(CTANBearing Bearing, ShellNavigationObject Nav, int Side, bool Reserve)>();
            var seen = new HashSet<CTANBearing>(ReferenceEqualityComparer.Instance);
            List<CTANBearing>? activeSupports = null;
            try
            {
                activeSupports = system.ActiveShaftSupports();
            }
            catch
            {
                activeSupports = null;
            }
            if (activeSupports != null)
            {
                foreach (CTANBearing bearing in activeSupports)
                {
                    if (bearing == null || bearing is CTANSlewingBearing || !seen.Add(bearing))
                        continue;
                    if (!supportNavByPage.TryGetValue(bearing, out ShellNavigationObject? navigationObject)
                        || navigationObject == null)
                    {
                        continue;
                    }
                    classified.Add((bearing, navigationObject, ResolveShaftSupportEnd(bearing), bearing.IsShaftReserve));
                }
            }
            if (system.mBearingList != null)
            {
                foreach (CTANBearing bearing in system.mBearingList)
                {
                    if (bearing == null || bearing is CTANSlewingBearing || !seen.Add(bearing))
                        continue;
                    if (!supportNavByPage.TryGetValue(bearing, out ShellNavigationObject? navigationObject)
                        || navigationObject == null)
                    {
                        continue;
                    }
                    classified.Add((bearing, navigationObject, ResolveShaftSupportEnd(bearing), bearing.IsShaftReserve));
                }
            }

            List<(CTANBearing Bearing, ShellNavigationObject Nav, int Side, bool Reserve)> positioned =
                classified.Where(item => !item.Reserve && item.Side != 0)
                    .OrderBy(item => item.Side == 1 ? 0 : 1)
                    .ToList();
            List<(CTANBearing Bearing, ShellNavigationObject Nav, int Side, bool Reserve)> pending =
                classified.Where(item => !item.Reserve && item.Side == 0).ToList();
            List<(CTANBearing Bearing, ShellNavigationObject Nav, int Side, bool Reserve)> reserveItems =
                classified.Where(item => item.Reserve).ToList();

            var regularChildren = rootSpec.Children.ToList();
            rootSpec.Children.Clear();
            foreach (var item in positioned)
                rootSpec.Children.Add(CreateShaftSupportSpec(item.Nav, selectedObject));
            rootSpec.Children.AddRange(regularChildren);
            if (pending.Count > 0)
            {
                var group = new ShaftProxyNodeSpec
                {
                    GroupKey = "pending",
                    GroupTitle = "待分配参数 (" + pending.Count + ")"
                };
                foreach (var item in pending)
                    group.Children.Add(CreateShaftSupportSpec(item.Nav, selectedObject));
                group.ContainsSelected = group.Children.Any(child => child.ContainsSelected);
                rootSpec.Children.Add(group);
            }
            if (reserveItems.Count > 0)
            {
                var group = new ShaftProxyNodeSpec
                {
                    GroupKey = "reserve",
                    GroupTitle = "备用参数 (" + reserveItems.Count + ")"
                };
                foreach (var item in reserveItems)
                    group.Children.Add(CreateShaftSupportSpec(item.Nav, selectedObject));
                group.ContainsSelected = group.Children.Any(child => child.ContainsSelected);
                rootSpec.Children.Add(group);
            }
            return rootSpec;
        }

        private ShaftProxyNodeSpec? BuildShaftRegularProxySpec(
            TreeViewItem? realItem,
            Dictionary<TreeViewItem, ShellNavigationObject> navByTreeItem,
            CTANBasicContentPageObj? selectedObject)
        {
            if (realItem == null
                || !navByTreeItem.TryGetValue(realItem, out ShellNavigationObject? navigationObject)
                || navigationObject == null)
            {
                return null;
            }
            if (TryGetCurrentCrankSupportBearing(navigationObject.PageObject, out _))
                return null;

            var spec = new ShaftProxyNodeSpec
            {
                NavigationObject = navigationObject,
                ContainsSelected = ReferenceEquals(navigationObject.PageObject, selectedObject)
            };
            foreach (object child in realItem.Items)
            {
                if (child is not TreeViewItem childReal)
                    continue;
                ShaftProxyNodeSpec? childSpec = BuildShaftRegularProxySpec(childReal, navByTreeItem, selectedObject);
                if (childSpec == null)
                    continue;
                if (childSpec.ContainsSelected)
                    spec.ContainsSelected = true;
                spec.Children.Add(childSpec);
            }
            return spec;
        }

        private static ShaftProxyNodeSpec CreateShaftSupportSpec(
            ShellNavigationObject navigationObject,
            CTANBasicContentPageObj? selectedObject)
        {
            return new ShaftProxyNodeSpec
            {
                NavigationObject = navigationObject,
                ContainsSelected = ReferenceEquals(navigationObject.PageObject, selectedObject)
            };
        }

        private static string ComputeShaftProxySpecSignature(ShaftProxyNodeSpec root)
        {
            var builder = new StringBuilder();
            AppendShaftProxySpecSignature(builder, root);
            return builder.ToString();
        }

        private static void AppendShaftProxySpecSignature(StringBuilder builder, ShaftProxyNodeSpec spec)
        {
            if (spec.GroupKey != null)
            {
                builder.Append("G:").Append(spec.GroupKey).Append('(');
            }
            else if (spec.NavigationObject != null)
            {
                builder.Append("P:")
                    .Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(spec.NavigationObject.PageObject))
                    .Append('[');
            }
            foreach (ShaftProxyNodeSpec child in spec.Children)
            {
                builder.Append(',');
                AppendShaftProxySpecSignature(builder, child);
            }
            builder.Append(')');
        }

        private void RefreshShaftPartsTreeState(
            ShellNavigationModule module,
            CTANBasicContentPageObj? selectedObject)
        {
            if (ShellShaftPartsTree == null || module == null)
                return;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null
                || !string.Equals(module.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                return;
            }

            ShaftProxyNodeSpec? rootSpec = BuildShaftProxySpecTree(module, selectedObject);
            if (rootSpec == null)
                return;
            string signature = ComputeShaftProxySpecSignature(rootSpec);
            TreeViewItem? existingRoot = ShellShaftPartsTree.Items.Count == 1 ? ShellShaftPartsTree.Items[0] as TreeViewItem : null;
            bool canUpdateInPlace = string.Equals(signature, mShaftPartsTreeSignature, StringComparison.Ordinal)
                && existingRoot != null
                && mShaftPartsProxyByPage.Count > 0;

            if (canUpdateInPlace)
            {
                mSyncingShaftPartsTree = true;
                bool updated = false;
                try
                {
                    if (existingRoot != null)
                        updated = UpdateShaftProxyTreeInPlace(existingRoot, rootSpec, selectedObject);
                    if (updated && selectedObject != null
                        && mShaftPartsProxyByPage.TryGetValue(selectedObject, out TreeViewItem? selectedProxy)
                        && selectedProxy != null)
                    {
                        ExpandShaftProxyPath(ShellShaftPartsTree.Items, selectedProxy);
                        if (!selectedProxy.IsSelected)
                            selectedProxy.IsSelected = true;
                    }
                }
                finally
                {
                    mSyncingShaftPartsTree = false;
                }
                if (updated)
                {
                    UpdateShaftPartsTreeHeaderWidths();
                    return;
                }
            }

            mSyncingShaftPartsTree = true;
            try
            {
                ShellShaftPartsTree.Items.Clear();
                mShaftPartsProxyByPage.Clear();
                mShaftPendingGroupProxy = null;
                mShaftReserveGroupProxy = null;
                TreeViewItem? rootProxy = BuildShaftProxyItem(rootSpec, selectedObject);
                if (rootProxy != null)
                    ShellShaftPartsTree.Items.Add(rootProxy);
                if (selectedObject != null
                    && mShaftPartsProxyByPage.TryGetValue(selectedObject, out TreeViewItem? selectedProxy)
                    && selectedProxy != null)
                {
                    ExpandShaftProxyPath(ShellShaftPartsTree.Items, selectedProxy);
                    selectedProxy.IsSelected = true;
                }
                mShaftPartsTreeSignature = signature;
            }
            finally
            {
                mSyncingShaftPartsTree = false;
            }
            UpdateShaftPartsTreeHeaderWidths();
        }

        private TreeViewItem? BuildShaftProxyItem(
            ShaftProxyNodeSpec spec,
            CTANBasicContentPageObj? selectedObject)
        {
            if (spec == null)
                return null;

            TreeViewItem item;
            if (spec.GroupKey != null)
            {
                string groupKey = spec.GroupKey;
                var caption = new TextBlock
                {
                    Text = spec.GroupTitle ?? groupKey,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                    MaxWidth = 160,
                    FontWeight = FontWeights.SemiBold
                };
                caption.SetResourceReference(TextBlock.FontSizeProperty, "ShellNavItemFontSize");
                caption.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                bool expanded = spec.ContainsSelected
                    || (mShaftSupportGroupExpanded.TryGetValue(groupKey, out bool savedExpanded) && savedExpanded);
                item = new TreeViewItem
                {
                    Header = caption,
                    Tag = groupKey,
                    IsExpanded = expanded
                };
                item.Expanded += (_, _) => mShaftSupportGroupExpanded[groupKey] = true;
                item.Collapsed += (_, _) =>
                {
                    if (!spec.ContainsSelected)
                        mShaftSupportGroupExpanded[groupKey] = false;
                };
                if (TryFindResource("ShellTreeViewItemStyle") is Style groupStyle)
                    item.Style = groupStyle;
                if (string.Equals(groupKey, "pending", StringComparison.Ordinal))
                    mShaftPendingGroupProxy = item;
                else if (string.Equals(groupKey, "reserve", StringComparison.Ordinal))
                    mShaftReserveGroupProxy = item;
            }
            else if (spec.NavigationObject != null)
            {
                ShellNavigationObject navigationObject = spec.NavigationObject;
                string captionText = BuildShaftTreeCaption(navigationObject, out string? toolTip);
                var caption = new TextBlock
                {
                    Text = captionText,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                    MaxWidth = 160
                };
                caption.SetResourceReference(TextBlock.FontSizeProperty, "ShellNavItemFontSize");
                caption.SetBinding(
                    TextBlock.ForegroundProperty,
                    new Binding("Foreground")
                    {
                        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TreeViewItem), 1)
                    });
                item = new TreeViewItem
                {
                    Header = caption,
                    Tag = navigationObject,
                    IsExpanded = true,
                    ToolTip = toolTip
                };
                if (TryFindResource("ShellTreeViewItemStyle") is Style itemStyle)
                    item.Style = itemStyle;
                item.ContextMenu = ResolveShaftPartsContextMenu(navigationObject);
                mShaftPartsProxyByPage[navigationObject.PageObject] = item;
            }
            else
            {
                return null;
            }

            foreach (ShaftProxyNodeSpec childSpec in spec.Children)
            {
                TreeViewItem? childItem = BuildShaftProxyItem(childSpec, selectedObject);
                if (childItem != null)
                    item.Items.Add(childItem);
            }
            return item;
        }

        private bool UpdateShaftProxyTreeInPlace(
            TreeViewItem existing,
            ShaftProxyNodeSpec spec,
            CTANBasicContentPageObj? selectedObject)
        {
            if (existing == null || spec == null)
                return false;
            if (spec.GroupKey != null)
            {
                existing.Tag = spec.GroupKey;
                if (existing.Header is TextBlock groupHeader)
                    groupHeader.Text = spec.GroupTitle ?? spec.GroupKey;
                if (string.Equals(spec.GroupKey, "pending", StringComparison.Ordinal))
                    mShaftPendingGroupProxy = existing;
                else if (string.Equals(spec.GroupKey, "reserve", StringComparison.Ordinal))
                    mShaftReserveGroupProxy = existing;
                if (spec.ContainsSelected)
                {
                    existing.IsExpanded = true;
                    mShaftSupportGroupExpanded[spec.GroupKey] = true;
                }
                else if (mShaftSupportGroupExpanded.TryGetValue(spec.GroupKey, out bool expanded) && expanded)
                {
                    existing.IsExpanded = true;
                }
            }
            else if (spec.NavigationObject != null)
            {
                ShellNavigationObject navigationObject = spec.NavigationObject;
                existing.Tag = navigationObject;
                existing.ContextMenu = ResolveShaftPartsContextMenu(navigationObject);
                string captionText = BuildShaftTreeCaption(navigationObject, out string? toolTip);
                if (existing.Header is TextBlock header)
                    header.Text = captionText;
                existing.ToolTip = toolTip;
                mShaftPartsProxyByPage[navigationObject.PageObject] = existing;
            }
            if (existing.Items.Count != spec.Children.Count)
                return false;
            for (int i = 0; i < spec.Children.Count; i++)
            {
                if (existing.Items[i] is not TreeViewItem childItem)
                    return false;
                if (!UpdateShaftProxyTreeInPlace(childItem, spec.Children[i], selectedObject))
                    return false;
            }
            return true;
        }

        private static bool ExpandShaftProxyPath(ItemCollection items, TreeViewItem target)
        {
            if (items == null || target == null)
                return false;
            foreach (object entry in items)
            {
                if (entry is not TreeViewItem item)
                    continue;
                if (ReferenceEquals(item, target))
                    return true;
                if (ExpandShaftProxyPath(item.Items, target))
                {
                    item.IsExpanded = true;
                    return true;
                }
            }
            return false;
        }

        private void RefreshShaftSupportProxyCaptionsOnly()
        {
            if (ShellShaftPartsTree == null || ShellShaftPartsTree.Items.Count == 0)
                return;
            if (mCurrentShellModule == null
                || !string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal))
            {
                return;
            }
            foreach (KeyValuePair<CTANBasicContentPageObj, TreeViewItem> pair in mShaftPartsProxyByPage.ToList())
            {
                TreeViewItem? item = pair.Value;
                if (item?.Tag is not ShellNavigationObject navigationObject)
                    continue;
                if (navigationObject.PageObject is not CTANBearing supportCandidate)
                    continue;
                if (!TryGetCurrentCrankSupportBearing(supportCandidate, out CTANBearing? supportBearing)
                    || supportBearing == null)
                {
                    continue;
                }
                string caption = BuildShaftSupportCaption(supportBearing, out string toolTip);
                if (item.Header is TextBlock header)
                    header.Text = caption;
                item.ToolTip = toolTip;
            }
            UpdateShaftPartsTreeHeaderWidths();
        }

        private void UpdateShaftSupportActionButton(CTANBasicContentPageObj? pageObj)
        {
            if (ShellShaftNewBearingButton == null)
                return;

            string content = "左右端支承";
            string toolTip = "管理左右端支承：打开端部支承管理窗口";
            if (IsShaftDesignModuleObject(pageObj) && pageObj != null)
            {
                if (pageObj is CTANCycloidPinion pinion
                    && TryGetShaftCycloidAliasIndex(pinion, out int wheelIndex, out bool wheelIsNeedle)
                    && !wheelIsNeedle)
                {
                    string letter = GetShaftCycloidLetter(wheelIndex);
                    content = "查看 " + letter + " 配套滚针";
                    toolTip = BuildShaftCycloidNeedleHint(
                        letter,
                        IsShaftCycloidWheelInstalledForHint(pinion));
                }
                else if (pageObj is CTANSlewingBearing slewing
                    && TryGetShaftCycloidAliasIndex(slewing, out int needleIndex, out bool needleIsNeedle)
                    && needleIsNeedle)
                {
                    string letter = GetShaftCycloidLetter(needleIndex);
                    content = "返回摆线轮 " + letter;
                    toolTip = "返回摆线轮 " + letter + " 的参数页；"
                        + BuildShaftCycloidNeedleHint(
                            letter,
                            IsShaftCycloidNeedleAssembledForHint(slewing));
                }
                else if (TryGetCurrentCrankSupportBearing(pageObj, out CTANBearing? bearing)
                    && bearing != null)
                {
                    int side = ResolveShaftSupportEnd(bearing);
                    bool assembled = IsShaftSupportAssembled(bearing);
                    bool geometryComplete = HasShaftSupportGeometry(bearing);
                    if (bearing.IsShaftReserve)
                    {
                        content = "使用备用参数";
                        toolTip = "将备用参数指定到左端或右端支承。";
                    }
                    else if (assembled)
                    {
                        content = side == 1
                            ? "管理左端支承"
                            : side == 2
                                ? "管理右端支承"
                                : "选择安装位置";
                        toolTip = side == 1
                            ? "管理左端支承；当前已装配，可调整定位，重装前请先卸下（保留参数）。"
                            : side == 2
                                ? "管理右端支承；当前已装配，可调整定位，重装前请先卸下（保留参数）。"
                                : "当前支承已装配，可调整定位；重装前请先卸下（保留参数）。";
                    }
                    else if (geometryComplete && (side == 1 || side == 2))
                    {
                        content = side == 1 ? "装配左端支承" : "装配右端支承";
                        toolTip = side == 1
                            ? "已选型，直接装配到左端支承。"
                            : "已选型，直接装配到右端支承。";
                    }
                    else if (!geometryComplete && (side == 1 || side == 2))
                    {
                        content = side == 1 ? "管理左端支承" : "管理右端支承";
                        toolTip = "当前待选型；请在右侧参数区完成选型后再装配。";
                    }
                    else
                    {
                        content = "选择安装位置";
                        toolTip = geometryComplete
                            ? "待分配；选择安装位置并指定到左端或右端支承。"
                            : "待分配且待选型；请先选择安装位置，指定到左端或右端支承。";
                    }
                }
            }
            ShellShaftNewBearingButton.Content = content;
            ShellShaftNewBearingButton.ToolTip = toolTip;
        }

        private static string GetShaftCycloidLetter(int index)
        {
            return index == 0 ? "A" : index == 1 ? "B" : (index + 1).ToString();
        }

        private bool TryFindShaftTreeParent(
            TreeViewItem? root,
            TreeViewItem? target,
            out TreeViewItem? parent)
        {
            parent = null;
            if (root == null || target == null)
                return false;
            foreach (object child in root.Items)
            {
                if (child is not TreeViewItem childItem)
                    continue;
                if (ReferenceEquals(childItem, target))
                {
                    parent = root;
                    return true;
                }
                if (TryFindShaftTreeParent(childItem, target, out parent))
                    return true;
            }
            return false;
        }

        private bool TryGetShaftCycloidAliasIndex(
            CTANBasicContentPageObj? page,
            out int index,
            out bool isNeedle)
        {
            index = -1;
            isNeedle = false;
            if (page == null)
                return false;

            if (page is CTANSlewingBearing)
            {
                isNeedle = true;
                CTANSlewingBearing[]? fixedNeedles = mRVElementSet?.mCycloidGearPair?.mSlewingBearingList;
                if (fixedNeedles != null)
                {
                    for (int i = 0; i < fixedNeedles.Length; i++)
                    {
                        if (fixedNeedles[i] != null
                            && ManualChecksSharesSource(page, fixedNeedles[i]))
                        {
                            index = i;
                            return true;
                        }
                    }
                }
                CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
                if (system != null
                    && TryFindShaftTreeParent(system.mTreeViewItem, page.mTreeViewItem, out TreeViewItem? parent)
                    && parent?.DataContext is CTANCycloidPinion parentPinion
                    && TryGetShaftCycloidAliasIndex(parentPinion, out index, out _))
                {
                    return true;
                }
            }
            else if (page is CTANCycloidPinion)
            {
                isNeedle = false;
                CTANCycloidPinion[]? fixedPinions = mRVElementSet?.mCycloidGearPair?.mCycloidPinionList;
                if (fixedPinions != null)
                {
                    for (int i = 0; i < fixedPinions.Length; i++)
                    {
                        CTANCycloidPinion? fixedPinion = fixedPinions[i];
                        if (fixedPinion != null
                            && ManualChecksSharesSource(page, fixedPinion))
                        {
                            index = i;
                            return true;
                        }
                    }
                }
            }
            else
            {
                return false;
            }
            return false;
        }

        private CTANBearing? FindShaftCycloidNeedleForWheel(CTANCycloidPinion pinion)
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null || pinion == null)
                return null;
            if (pinion.mTreeViewItem != null)
            {
                foreach (object child in pinion.mTreeViewItem.Items)
                {
                    if (child is TreeViewItem childItem
                        && childItem.DataContext is CTANSlewingBearing childBearing
                        && ShellNavigationCatalog.IsObjectInTreeSubtree(system.mTreeViewItem, childBearing))
                    {
                        return childBearing;
                    }
                }
            }
            List<CTANSlewingBearing> associated =
                ShaftAssemblyLinks.FindAssociatedCycloidBearingPages(pinion, mRVElementSet, system);
            if (associated != null)
            {
                foreach (CTANSlewingBearing slewing in associated)
                {
                    if (slewing != null
                        && ShellNavigationCatalog.IsObjectInTreeSubtree(system.mTreeViewItem, slewing))
                    {
                        return slewing;
                    }
                }
            }
            if (TryGetShaftCycloidAliasIndex(pinion, out int index, out bool isNeedle)
                && !isNeedle
                && system.mCrankShaftSystemSlewingBearingList != null)
            {
                CTANSlewingBearing[]? fixedNeedles = mRVElementSet?.mCycloidGearPair?.mSlewingBearingList;
                if (fixedNeedles != null
                    && index >= 0
                    && index < fixedNeedles.Length
                    && fixedNeedles[index] != null)
                {
                    foreach (CTANSlewingBearing installedNeedle in system.mCrankShaftSystemSlewingBearingList)
                    {
                        if (installedNeedle != null
                            && ManualChecksSharesSource(installedNeedle, fixedNeedles[index]))
                        {
                            return installedNeedle;
                        }
                    }
                }
            }
            return null;
        }

        private CTANCycloidPinion? FindShaftCycloidWheelForNeedle(CTANSlewingBearing needle)
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system == null || needle == null)
                return null;
            if (TryFindShaftTreeParent(system.mTreeViewItem, needle.mTreeViewItem, out TreeViewItem? parent)
                && parent?.DataContext is CTANCycloidPinion parentPinion
                && ShellNavigationCatalog.IsObjectInTreeSubtree(system.mTreeViewItem, parentPinion))
            {
                return parentPinion;
            }
            if (TryGetShaftCycloidAliasIndex(needle, out int index, out bool isNeedle)
                && isNeedle
                && system.mCrankShaftSystemCycloidPinionList != null)
            {
                CTANCycloidPinion[]? fixedPinions = mRVElementSet?.mCycloidGearPair?.mCycloidPinionList;
                if (fixedPinions != null
                    && index >= 0
                    && index < fixedPinions.Length
                    && fixedPinions[index] != null)
                {
                    foreach (CTANCycloidPinion installedPinion in system.mCrankShaftSystemCycloidPinionList)
                    {
                        if (installedPinion != null
                            && ManualChecksSharesSource(installedPinion, fixedPinions[index]))
                        {
                            return installedPinion;
                        }
                    }
                }
            }
            return null;
        }

        private void ExecuteShaftSupportContextAction()
        {
            CTANBasicContentPageObj? selected = GetSelectedShaftTreePageObject() ?? mSelectedPageObject;
            if (!IsShaftDesignModuleObject(selected))
                selected = null;

            if (selected is CTANCycloidPinion pinion
                && TryGetShaftCycloidAliasIndex(pinion, out _, out bool wheelIsNeedle)
                && !wheelIsNeedle)
            {
                CTANBearing? needle = FindShaftCycloidNeedleForWheel(pinion);
                if (needle == null)
                {
                    ShowShellStatusNotice("未找到该摆线轮的配套滚针。");
                    return;
                }
                FocusShaftSupport(needle);
                return;
            }

            if (selected is CTANSlewingBearing slewing
                && TryGetShaftCycloidAliasIndex(slewing, out _, out bool needleIsNeedle)
                && needleIsNeedle)
            {
                CTANCycloidPinion? wheel = FindShaftCycloidWheelForNeedle(slewing);
                if (wheel == null)
                {
                    ShowShellStatusNotice("未找到该滚针所属的摆线轮。");
                    return;
                }
                FocusShaftTreePage(wheel, ensureInputTab: true);
                return;
            }

            if (selected != null
                && TryGetCurrentCrankSupportBearing(selected, out CTANBearing? bearing)
                && bearing != null)
            {
                int side = ResolveShaftSupportEnd(bearing);
                if (bearing.IsShaftReserve)
                {
                    OpenShaftSupports(side, bearing);
                    return;
                }
                if (side == 1 || side == 2)
                {
                    bool assembled = IsShaftSupportAssembled(bearing);
                    bool geometryComplete = HasShaftSupportGeometry(bearing);
                    CTANGirderPage? designPage = GetShaftSupportDesignPage();
                    if (!assembled && geometryComplete && designPage != null)
                    {
                        bool mounted;
                        try
                        {
                            mounted = designPage.MountEndSupport(bearing, side);
                        }
                        catch (Exception ex)
                        {
                            ShowShellStatusNotice("装配失败：" + ex.Message);
                            return;
                        }
                        if (mounted)
                        {
                            ShowShellStatusNotice(side == 1 ? "已装配左端支承。" : "已装配右端支承。");
                        }
                        return;
                    }
                    OpenShaftSupports(side, bearing);
                    return;
                }
                OpenShaftSupports(0, bearing);
                return;
            }

            OpenShaftSupports(0, null);
        }

        internal void FocusShaftSupport(CTANBearing bearing)
        {
            if (bearing == null)
                return;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            if (system?.mTreeViewItem == null)
            {
                ShowShellStatusNotice("当前工程没有曲轴系，无法定位支承。");
                return;
            }
            if (bearing.mTreeViewItem == null
                || !ShellNavigationCatalog.IsObjectInTreeSubtree(system.mTreeViewItem, bearing))
            {
                ShowShellStatusNotice("所选支承不在当前曲轴系部件树中。");
                return;
            }
            FocusShaftTreePage(bearing, ensureInputTab: true);
        }

        private void FocusShaftTreePage(CTANBasicContentPageObj? page, bool ensureInputTab)
        {
            if (page == null)
                return;
            if (!mShellNavigationInitialized)
            {
                SelectPageObject(page, page.mTreeViewItem, ensureInputTab);
                return;
            }
            bool shaftModuleActive = mCurrentShellModule != null
                && string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal);
            if (shaftModuleActive
                && mCurrentShellModule!.FindObject(page) is ShellNavigationObject navigationObject
                && ShellShaftPartsTree != null
                && ShellShaftPartsTree.Items.Count > 0
                && mShaftPartsProxyByPage.ContainsKey(page))
            {
                SelectPageObject(page, navigationObject.TreeItem, ensureInputTab);
                return;
            }
            OpenShellModule(
                ShellNavigationCatalog.ShaftModuleId,
                preferredObject: page,
                ensureInputTab: ensureInputTab);
            SyncShaftPartsTreeSelection(page);
        }

        internal void RefreshShaftSupportUi()
        {
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            CTANGirderPage? designPage = GetShaftSupportDesignPage();
            if (designPage != null)
            {
                try
                {
                    designPage.RefreshEndSupportStatus();
                }
                catch
                {
                    // 支承状态刷新失败不应阻断树/参数展示刷新。
                }
            }

            if (mShellNavigationInitialized
                && mCurrentShellModule != null
                && string.Equals(mCurrentShellModule.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal)
                && system != null)
            {
                if (IsShaftNavigationModuleStale())
                {
                    RefreshCurrentShellModuleObjects();
                }
                else if (ShellShaftPartsTree != null && ShellShaftPartsTree.Items.Count > 0)
                {
                    RefreshShaftPartsTreeState(mCurrentShellModule, mSelectedPageObject);
                    CTANBasicContentPageObj? selected = mSelectedPageObject ?? GetSelectedShaftTreePageObject();
                    UpdateShaftSupportObjectDescription(selected);
                    UpdateShaftUnmountButton(selected);
                    if (selected != null)
                    {
                        UpdateShaftDesignDetailsForObject(selected);
                        SyncShaftPartsTreeSelection(selected);
                    }
                }
            }

            try
            {
                mCalculationFreshness?.SyncCrankShaftModel();
            }
            catch
            {
                // 计算新鲜度同步失败不应中断界面刷新。
            }
            MarkProjectModelChanged();
            try
            {
                RefreshCalculationFreshnessDisplay();
            }
            catch
            {
                // 状态条刷新失败不应中断当前操作。
            }
        }

        private bool IsShaftNavigationModuleStale()
        {
            if (mCurrentShellModule == null || mRVElementSet == null)
                return true;
            ShellNavigationModule? freshModule = ShellNavigationCatalog.BuildModules(mRVElementSet)
                .FirstOrDefault(m => string.Equals(m.Id, ShellNavigationCatalog.ShaftModuleId, StringComparison.Ordinal));
            if (freshModule == null)
                return true;
            IReadOnlyList<ShellNavigationObject> currentObjects = mCurrentShellModule.Objects;
            if (freshModule.Objects.Count != currentObjects.Count)
                return true;
            for (int i = 0; i < currentObjects.Count; i++)
            {
                ShellNavigationObject current = currentObjects[i];
                ShellNavigationObject fresh = freshModule.Objects[i];
                if (current == null || fresh == null)
                    return true;
                if (!ReferenceEquals(current.PageObject, fresh.PageObject)
                    || !ReferenceEquals(current.TreeItem, fresh.TreeItem))
                {
                    return true;
                }
            }
            return false;
        }

        private void UpdateShaftSupportObjectDescription(CTANBasicContentPageObj? pageObj)
        {
            if (!IsShaftDesignModuleObject(pageObj))
                return;
            UpdateShaftSupportActionButton(pageObj);
            UpdateShaftWorkflowHint(pageObj);
            RefreshShaftSupportProxyCaptionsOnly();

            if (pageObj == null)
                return;

            if (pageObj is CTANCycloidPinion pinion
                && TryGetShaftCycloidAliasIndex(pinion, out int wheelIndex, out bool wheelIsNeedle)
                && !wheelIsNeedle)
            {
                string letter = GetShaftCycloidLetter(wheelIndex);
                string title = "摆线轮 " + letter;
                ApplyShaftSupportDisplayTitle(title);
                if (ShellObjectDescriptionText != null)
                {
                    ShellObjectDescriptionText.Text = BuildPrioritizedObjectDescription(
                        pageObj,
                        BuildShaftCycloidNeedleHint(
                            letter,
                            IsShaftCycloidWheelInstalledForHint(pinion))
                            + "点击“查看 " + letter + " 配套滚针”查看滚针参数");
                }
                return;
            }

            if (pageObj is CTANSlewingBearing slewing
                && TryGetShaftCycloidAliasIndex(slewing, out int needleIndex, out bool needleIsNeedle)
                && needleIsNeedle)
            {
                string letter = GetShaftCycloidLetter(needleIndex);
                string title = "摆线轮 " + letter + " 配套滚针";
                ApplyShaftSupportDisplayTitle(title);
                if (ShellObjectDescriptionText != null)
                {
                    ShellObjectDescriptionText.Text = BuildPrioritizedObjectDescription(
                        pageObj,
                        "摆线轮 " + letter + " 配套滚针（滚针轴承）；"
                            + BuildShaftCycloidNeedleHint(
                                letter,
                                IsShaftCycloidNeedleAssembledForHint(slewing)));
                }
                return;
            }

            if (TryGetCurrentCrankSupportBearing(pageObj, out CTANBearing? supportBearing)
                && supportBearing != null)
            {
                int side = ResolveShaftSupportEnd(supportBearing);
                bool reserve = supportBearing.IsShaftReserve;
                string status = GetShaftSupportStatusText(
                    supportBearing,
                    out bool assembled,
                    out bool geometryComplete);
                string roleLabel = GetShaftSupportRoleLabel(side, reserve);
                string originalName = GetShaftSupportOriginalName(supportBearing);
                string customName = IsGenericShaftSupportName(originalName) ? string.Empty : originalName;
                string title = string.IsNullOrWhiteSpace(customName)
                    || string.Equals(customName, roleLabel, StringComparison.Ordinal)
                    ? roleLabel
                    : roleLabel + " · " + customName;
                ApplyShaftSupportDisplayTitle(title);
                if (ShellObjectDescriptionText != null)
                {
                    string summary = GetShaftSupportSummary(supportBearing);
                    string detail = string.IsNullOrWhiteSpace(summary)
                        || string.Equals(summary, status, StringComparison.Ordinal)
                        ? status
                        : summary + " · " + status;
                    string baseDescription;
                    if (reserve)
                    {
                        baseDescription = detail
                            + "；不参与计算，点击“使用备用参数”指定到左端或右端";
                    }
                    else if (assembled)
                    {
                        baseDescription = detail
                            + "；可在参数页修改定位，重装前请先卸下（保留参数）";
                    }
                    else if (side == 0)
                    {
                        baseDescription = detail
                            + "；待分配，请先点击“选择安装位置”指定到左端或右端";
                    }
                    else if (geometryComplete)
                    {
                        baseDescription = detail
                            + (side == 1
                                ? "；点击“装配左端支承”直接装配"
                                : "；点击“装配右端支承”直接装配");
                    }
                    else
                    {
                        baseDescription = "待选型。请在右侧选择轴承类型并填写参数，或从数据库导入。";
                    }
                    ShellObjectDescriptionText.Text = BuildPrioritizedObjectDescription(pageObj, baseDescription);
                }
                return;
            }

            if (ShellObjectDescriptionText == null)
                return;
            CTANCrankShaftSystem? system = mRVElementSet?.mCrankShaftSystem;
            bool overview = ReferenceEquals(pageObj, system)
                || ReferenceEquals(pageObj, system?.mCrankShaft);
            if (pageObj is CTANBearing bearing && bearing.CanvasGraphic == null)
            {
                ShellObjectDescriptionText.Text = BuildPrioritizedObjectDescription(
                    pageObj,
                    "支承参数 · 选型后装配到端部");
                return;
            }
            ShellObjectDescriptionText.Text = BuildPrioritizedObjectDescription(
                pageObj,
                overview
                    ? "二维装配与轴段编辑；管理左右端支承"
                    : "部件参数 · 修改后同步二维装配");
        }

        private void ApplyShaftSupportDisplayTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return;
            if (ShellObjectTitleText != null)
                ShellObjectTitleText.Text = title;
            if (ShellHeaderObjectText != null)
                ShellHeaderObjectText.Text = title;
            if (ShellCurrentObjectText != null)
                ShellCurrentObjectText.Text = title;
            if (ShellStatusObjectText != null)
                ShellStatusObjectText.Text = "当前对象：" + title;
        }

        private void UpdateShaftWorkflowHint(CTANBasicContentPageObj? pageObj)
        {
            if (ShellShaftWorkflowHintText == null)
                return;
            if (!IsShaftDesignModuleObject(pageObj))
                return;

            string hint = "管理左右端支承；计算整个曲轴系查看轴应力";
            if (pageObj is CTANCycloidPinion pinion
                && TryGetShaftCycloidAliasIndex(pinion, out int wheelIndex, out bool wheelIsNeedle)
                && !wheelIsNeedle)
            {
                string letter = GetShaftCycloidLetter(wheelIndex);
                hint = BuildShaftCycloidNeedleHint(
                    letter,
                    IsShaftCycloidWheelInstalledForHint(pinion));
            }
            else if (pageObj is CTANSlewingBearing slewing
                && TryGetShaftCycloidAliasIndex(slewing, out int needleIndex, out bool needleIsNeedle)
                && needleIsNeedle)
            {
                string letter = GetShaftCycloidLetter(needleIndex);
                hint = BuildShaftCycloidNeedleHint(
                    letter,
                    IsShaftCycloidNeedleAssembledForHint(slewing));
            }
            else if (TryGetCurrentCrankSupportBearing(pageObj, out CTANBearing? supportBearing)
                && supportBearing != null)
            {
                int side = ResolveShaftSupportEnd(supportBearing);
                bool reserve = supportBearing.IsShaftReserve;
                string status = GetShaftSupportStatusText(
                    supportBearing,
                    out bool assembled,
                    out bool geometryComplete);
                string roleLabel = GetShaftSupportRoleLabel(side, reserve);
                if (reserve)
                {
                    hint = "备用参数不参与计算；点击“使用备用参数”指定到左端或右端。";
                }
                else if (assembled)
                {
                    hint = roleLabel + "已装配；可在参数页修改定位，重装前请先卸下（保留参数）。";
                }
                else if (side == 0)
                {
                    hint = roleLabel + " · " + status + "；"
                        + "点击“选择安装位置”指定到左端或右端。";
                }
                else if (geometryComplete)
                {
                    hint = roleLabel + " · " + status + "；"
                        + (side == 1
                            ? "点击“装配左端支承”直接装配。"
                            : "点击“装配右端支承”直接装配。");
                }
                else
                {
                    hint = roleLabel + " · " + status + "；"
                        + "完成选型后可定位装配。";
                }
            }
            if (!string.Equals(ShellShaftWorkflowHintText.Text, hint, StringComparison.Ordinal))
                ShellShaftWorkflowHintText.Text = hint;
        }
    }
}
