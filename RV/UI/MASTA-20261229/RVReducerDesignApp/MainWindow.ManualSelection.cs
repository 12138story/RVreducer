using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace RVReducerDesignApp
{
    internal sealed class ManualAssemblyMenuState
    {
        public bool SunInstalled;
        public bool PlanetInstalled;
        public bool WheelInstalledA;
        public bool WheelInstalledB;
        public bool NeedleInstalledA;
        public bool NeedleInstalledB;
        public bool LeftInstalled;
        public bool RightInstalled;
    }

    public partial class MainWindow
    {
        private ComboBox? mManualAxisSelector;
        private SelectionChangedEventHandler? mManualAxisSelectorHandler;
        private bool mSyncingManualAxisSelection;
        private int mManualAxisSyncedIndex = -2;
        private int mManualAxisSyncedCount = -1;
        private int mManualAxisSyncedGeometryCount = -1;
        private Shaft? mManualAxisSyncedShaft;
        private bool mSuppressManualAfterModelChangeRefresh;

        private sealed class ManualAxisGeometryInfo
        {
            public int OriginalIndex { get; set; }
            public int SplitIndex { get; set; }
            public int LocalIndex { get; set; }
            public int SiblingCount { get; set; }
            public int TotalCount { get; set; }
            public double AxialStart { get; set; }
            public double AxialEnd { get; set; }
            public double Length { get; set; }
            public double OuterDiameter { get; set; }
            public double InnerDiameter { get; set; }
            public double EccentricAmount { get; set; }
            public bool IsEccentric { get; set; }
            public bool IsTapered { get; set; }

            public string DisplayName => MainWindow.FormatManualAxisGeometryName(SplitIndex);
        }

        internal void SelectManualAxis(int originalIndex)
        {
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null)
                return;
            int count = page.currentShaft?.OriginalAxisSections?.Count ?? 0;
            if (originalIndex < 0 || originalIndex >= count)
            {
                if (IsManualDesignWorkspaceActive && mManualStep == 1 && mManualUiActive)
                {
                    EnsureManualInputTabSelected();
                    RefreshManualAxisSelectionState(forceLeftRefresh: true);
                    ClearManualAxisHighlight();
                }
                return;
            }

            ComboBox? selector = page.AxisSectionSelector;
            if (selector != null && selector.SelectedIndex != originalIndex)
            {
                bool previousSuppress = mSyncingManualAxisSelection;
                mSyncingManualAxisSelection = true;
                try
                {
                    selector.SelectedIndex = originalIndex;
                }
                finally
                {
                    mSyncingManualAxisSelection = previousSuppress;
                }
            }

            bool alreadyStep1 = IsManualDesignWorkspaceActive && mManualStep == 1 && mManualUiActive;
            if (!alreadyStep1)
                GoManualStep(1);
            if (!IsManualDesignWorkspaceActive)
                return;

            EnsureManualInputTabSelected();
            EnsureManualAxisSelectorSubscription();
            if (alreadyStep1)
                RefreshManualAxisSelectionState(forceLeftRefresh: true);
            else
                SyncManualAxisHighlightForCurrentState();
        }

        internal void SelectManualAxisGeometry(int originalIndex, int splitIndex)
        {
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null || !IsManualAxisGeometrySelectionValid(page, originalIndex, splitIndex))
                return;

            SelectManualAxis(originalIndex);
            if (!IsManualDesignWorkspaceActive || mManualStep != 1 || !mManualUiActive)
                return;
            if (!IsManualAxisGeometrySelectionValid(page, originalIndex, splitIndex))
                return;

            EnsureManualInputTabSelected();
            EnsureManualAxisSelectorSubscription();
            try
            {
                page.HighlightManualAxisGeometry(originalIndex, splitIndex);
            }
            catch
            {
                // 单段高亮失败不阻断基础段选择与树/卡刷新。
            }
            RefreshManualAxisSelectionState(forceLeftRefresh: true);
        }

        private static bool IsManualAxisGeometrySelectionValid(
            CTANGirderPage page,
            int originalIndex,
            int splitIndex)
        {
            Shaft? shaft = page.currentShaft;
            List<DrawAxisDimension>? originals = shaft?.OriginalAxisSections;
            List<DrawAxisDimension>? geometries = shaft?.AxisSections;
            if (originals == null || geometries == null)
                return false;
            if (originalIndex < 0 || originalIndex >= originals.Count)
                return false;
            if (splitIndex < 0 || splitIndex >= geometries.Count)
                return false;
            DrawAxisDimension? geometry = geometries[splitIndex];
            return geometry != null && geometry.OriginalIndex == originalIndex;
        }

        internal void SelectManualComponent(CTANBasicContentPageObj page)
        {
            if (page == null)
                return;
            NavigateManualPart(page, 0);
        }

        internal ManualAssemblyMenuState GetManualAssemblyMenuState()
        {
            try
            {
                ManualChecksContext context = ManualChecksBuildContext();
                return new ManualAssemblyMenuState
                {
                    SunInstalled = context.SunInstalled,
                    PlanetInstalled = context.PlanetInstalled,
                    WheelInstalledA = context.WheelInstalledA,
                    WheelInstalledB = context.WheelInstalledB,
                    NeedleInstalledA = context.NeedleInstalledA,
                    NeedleInstalledB = context.NeedleInstalledB,
                    LeftInstalled = context.LeftInstalled,
                    RightInstalled = context.RightInstalled
                };
            }
            catch
            {
                return new ManualAssemblyMenuState();
            }
        }

        internal void OpenManualGear()
        {
            OpenManualGear(isSun: false);
        }

        internal void OpenManualSunGear()
        {
            OpenManualGear(isSun: true);
        }

        private void OpenManualGear(bool isSun)
        {
            ManualChecksContext context = ManualChecksBuildContext();
            CTANBasicContentPageObj? target;
            string label;
            if (isSun)
            {
                target = context.SunInstalled && context.SunAlias != null
                    ? context.SunAlias
                    : context.FixedSun;
                label = "太阳轮";
            }
            else
            {
                target = context.PlanetInstalled && context.PlanetAlias != null
                    ? context.PlanetAlias
                    : context.FixedPlanet;
                label = "行星轮";
            }
            if (!EnsureManualAssemblyAxisReady(label))
                return;
            NavigateManualPart(target, 0);
        }

        internal void OpenManualCycloidWheel(int index)
        {
            int normalizedIndex = index == 1 ? 1 : 0;
            ManualChecksContext context = ManualChecksBuildContext();
            bool installed = normalizedIndex == 0
                ? context.WheelInstalledA
                : context.WheelInstalledB;
            CTANCycloidPinion? alias = normalizedIndex == 0
                ? context.WheelAliasA
                : context.WheelAliasB;
            CTANCycloidPinion? fixedWheel = normalizedIndex == 0
                ? context.FixedWheelA
                : context.FixedWheelB;
            CTANBasicContentPageObj? target = installed && alias != null
                ? alias
                : fixedWheel;
            string label = normalizedIndex == 0 ? "摆线轮 A" : "摆线轮 B";
            if (!EnsureManualAssemblyAxisReady(label))
                return;
            NavigateManualPart(target, 0);
        }

        internal void OpenManualChecks()
        {
            GoManualStep(3);
        }

        internal void OpenManualSupport(int side)
        {
            int normalizedSide = NormalizeShaftSupportEnd(side);
            ManualChecksContext context = ManualChecksBuildContext();
            if (normalizedSide == 0)
            {
                if (!context.LeftInstalled)
                    normalizedSide = 1;
                else if (!context.RightInstalled)
                    normalizedSide = 2;
                else
                    normalizedSide = 0;
            }
            string label = normalizedSide == 1
                ? "左端支承"
                : normalizedSide == 2
                    ? "右端支承"
                    : "端部支承";
            if (!EnsureManualAssemblyAxisReady(label))
                return;
            CTANBearing? target = normalizedSide == 1
                ? context.LeftBearing
                : normalizedSide == 2
                    ? context.RightBearing
                    : null;
            NavigateManualPart(target, normalizedSide);
        }

        private bool EnsureManualAssemblyAxisReady(string targetName)
        {
            CTANGirderPage? page = GetShaftSupportDesignPage();
            int sectionCount = page?.currentShaft?.OriginalAxisSections?.Count ?? 0;
            if (sectionCount > 0)
                return true;

            if (IsManualDesignWorkspaceActive && mManualStep == 1 && mManualUiActive)
            {
                EnsureManualInputTabSelected();
                RefreshManualAxisSelectionState(forceLeftRefresh: true);
            }
            else
            {
                GoManualStep(1);
            }

            string message = string.IsNullOrWhiteSpace(targetName)
                ? "尚无轴段：请先插入轴段后再装配零部件。"
                : "尚无轴段：请先插入轴段后再装配" + targetName + "。";
            ShowShaftSupportNotice(message);
            GetShaftSupportDesignPage()?.ShowManualContextGuidance(message);
            return false;
        }

        internal void RefreshAfterManualCanvasMutation()
        {
            if (!IsManualDesignWorkspaceActive)
            {
                try
                {
                    if (mShellNavigationInitialized && mCurrentShellModule != null)
                        RefreshCurrentShellModuleObjects();
                }
                catch
                {
                    // 非手动工作区的模型变更同步失败不应中断调用方。
                }
                return;
            }

            // 优先保留同一用户对象/端位；已删除别名清理失效引用并尽量回落到固定源。
            EnsureManualStateInitialized();

            bool previousSuppress = mSuppressManualAfterModelChangeRefresh;
            mSuppressManualAfterModelChangeRefresh = true;
            try
            {
                if (mShellNavigationInitialized && mCurrentShellModule != null)
                    RefreshCurrentShellModuleObjects();
            }
            catch
            {
                // 树/导航同步失败时仍按真实模型强制重建右侧面板与预检。
            }
            finally
            {
                mSuppressManualAfterModelChangeRefresh = previousSuppress;
            }

            EnsureManualStateInitialized();
            RefreshManualWorkspaceInternal(rebuildRightPane: true);
            if (mManualStep == 2)
                RefreshManualComponentHighlightForCurrentTarget();
        }

        private void NavigateManualPart(CTANBasicContentPageObj? target, int side)
        {
            int normalizedSide = NormalizeShaftSupportEnd(side);
            CTANBasicContentPageObj? resolved = target != null
                ? ResolveManualComponentTarget(target)
                : null;
            if (resolved == null)
            {
                GoManualStep(2, normalizedSide);
            }
            else
            {
                if (normalizedSide == 0)
                    normalizedSide = ResolveManualComponentSide(resolved);
                GoManualStep(2, normalizedSide, resolved);
            }
            if (!IsManualDesignWorkspaceActive)
                return;
            EnsureManualInputTabSelected();
            if (mManualStep == 2)
                RefreshManualComponentHighlightForCurrentTarget();
        }

        private CTANBasicContentPageObj ResolveManualComponentTarget(CTANBasicContentPageObj page)
        {
            if (page == null)
                return page!;
            CTANRVSet? root = mRVElementSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            if (root == null || system == null)
                return page;
            if (!ShaftAssemblyLinks.IsFixedMainModelPage(page, root))
                return page;

            Shaft? shaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
            List<CTANBasicContentPageObj> aliases =
                ShaftAssemblyLinks.GetShaftAliasesForFixedPage(page, root, system);
            CTANBasicContentPageObj? preferred = null;
            foreach (CTANBasicContentPageObj candidate in aliases)
            {
                if (candidate == null
                    || ReferenceEquals(candidate, page)
                    || !ManualComponentTypeMatches(page, candidate)
                    || !IsShaftDesignModuleObject(candidate))
                {
                    continue;
                }
                preferred ??= candidate;
                if (ShaftAssemblyLinks.IsPageAssembledOnShaft(candidate, system, shaft, root))
                    return candidate;
            }
            return preferred ?? page;
        }

        private static bool ManualComponentTypeMatches(
            CTANBasicContentPageObj source,
            CTANBasicContentPageObj candidate)
        {
            if (source is CTANInvGear)
                return candidate is CTANInvGear;
            if (source is CTANCycloidPinion)
                return candidate is CTANCycloidPinion;
            if (source is CTANSlewingBearing)
                return candidate is CTANSlewingBearing;
            if (source is CTANBearing)
                return candidate is CTANBearing && candidate is not CTANSlewingBearing;
            return false;
        }

        private static T? FindFixedManualSource<T>(
            T[]? fixedCandidates,
            CTANBasicContentPageObj alias)
            where T : CTANBasicContentPageObj
        {
            if (fixedCandidates == null || alias == null)
                return null;
            foreach (T candidate in fixedCandidates)
            {
                if (candidate == null || ReferenceEquals(candidate, alias))
                    continue;
                if (ManualChecksSharesSource(candidate, alias))
                    return candidate;
            }
            return null;
        }

        private CTANBasicContentPageObj? ResolveManualFallbackTargetForRemovedAlias(
            CTANBasicContentPageObj? alias)
        {
            if (alias == null)
                return null;
            CTANRVSet? root = mRVElementSet;
            if (root == null)
                return null;
            if (alias is CTANCycloidPinion)
                return FindFixedManualSource(root.mCycloidGearPair?.mCycloidPinionList, alias);
            if (alias is CTANInvGear)
                return FindFixedManualSource(root.mInvGearPair?.mGears, alias);
            if (alias is CTANSlewingBearing)
                return FindFixedManualSource(root.mCycloidGearPair?.mSlewingBearingList, alias);
            return null;
        }

        private int ResolveManualComponentSide(CTANBasicContentPageObj target)
        {
            if (target is CTANBearing bearing && bearing is not CTANSlewingBearing)
                return NormalizeShaftSupportEnd(ResolveShaftSupportEnd(bearing));
            return 0;
        }

        private void RefreshManualComponentHighlightForCurrentTarget()
        {
            if (!IsManualDesignWorkspaceActive || mManualStep != 2)
                return;
            CTANBasicContentPageObj? target = mManualTarget;
            if (target != null && !IsManualTargetStillValid(target))
                target = null;
            EnsureShaftPartLinkageSubscription();
            SyncShaftDiagramHighlight(target);
        }

        private void EnsureManualInputTabSelected()
        {
            if (mContentTab == null || mInputTab == null)
                return;
            if (ReferenceEquals(mContentTab.SelectedItem, mInputTab))
                return;
            bool previousGuard = mInShellSelection;
            mInShellSelection = true;
            try
            {
                mContentTab.SelectedItem = mInputTab;
            }
            finally
            {
                mInShellSelection = previousGuard;
            }
        }

        private void EnsureManualAxisSelectorSubscription()
        {
            CTANGirderPage? page = GetShaftSupportDesignPage();
            ComboBox? selector = page?.AxisSectionSelector;
            if (ReferenceEquals(mManualAxisSelector, selector))
                return;
            DetachManualAxisSelectorSubscription();
            if (selector == null)
                return;
            mManualAxisSelectorHandler = ManualAxisSectionSelector_SelectionChanged;
            selector.SelectionChanged += mManualAxisSelectorHandler;
            mManualAxisSelector = selector;
            mManualAxisSyncedIndex = -2;
            mManualAxisSyncedCount = -1;
            mManualAxisSyncedGeometryCount = -1;
            mManualAxisSyncedShaft = null;
        }

        private void DetachManualAxisSelectorSubscription()
        {
            ComboBox? selector = mManualAxisSelector;
            SelectionChangedEventHandler? handler = mManualAxisSelectorHandler;
            mManualAxisSelector = null;
            mManualAxisSelectorHandler = null;
            if (selector == null || handler == null)
                return;
            try
            {
                selector.SelectionChanged -= handler;
            }
            catch
            {
                // 旧曲轴页已释放时忽略解绑异常。
            }
        }

        private void ManualAxisSectionSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (mSyncingManualAxisSelection)
                return;
            if (!IsManualDesignWorkspaceActive || mManualStep != 1 || !mManualUiActive)
                return;
            if (sender is not ComboBox selector)
                return;
            CTANGirderPage? page = GetShaftSupportDesignPage();
            int sectionCount = page?.currentShaft?.OriginalAxisSections?.Count ?? 0;
            if (selector.Items.Count > 0 && selector.SelectedIndex < 0)
                return;
            if (selector.Items.Count == 0 && sectionCount > 0)
                return;
            RefreshManualAxisSelectionState(forceLeftRefresh: false);
        }

        private static List<ManualAxisGeometryInfo> BuildManualAxisGeometryInfos(CTANGirderPage? page)
        {
            var result = new List<ManualAxisGeometryInfo>();
            Shaft? shaft = page?.currentShaft;
            List<DrawAxisDimension>? originals = shaft?.OriginalAxisSections;
            List<DrawAxisDimension>? geometries = shaft?.AxisSections;
            if (originals == null || geometries == null || originals.Count == 0 || geometries.Count == 0)
                return result;

            int originalCount = originals.Count;
            var counts = new int[originalCount];
            var seen = new int[originalCount];
            var starts = new double[geometries.Count];
            double cursor = 0;
            for (int i = 0; i < geometries.Count; i++)
            {
                starts[i] = cursor;
                DrawAxisDimension? geometry = geometries[i];
                double width = 0;
                if (geometry != null)
                {
                    int originalIndex = geometry.OriginalIndex;
                    if (originalIndex >= 0 && originalIndex < originalCount)
                        counts[originalIndex]++;
                    width = geometry.BaseWidth;
                }
                if (double.IsFinite(width) && width > 0)
                    cursor += width;
            }

            int totalCount = 0;
            for (int i = 0; i < counts.Length; i++)
                totalCount += counts[i];
            if (totalCount == 0)
                return result;

            for (int i = 0; i < geometries.Count; i++)
            {
                DrawAxisDimension? geometry = geometries[i];
                if (geometry == null)
                    continue;
                int originalIndex = geometry.OriginalIndex;
                if (originalIndex < 0 || originalIndex >= originalCount)
                    continue;
                int localIndex = seen[originalIndex]++;
                bool isEccentric = geometry.IsPeccentricshaft || geometry.SectionType == 2;
                bool isTapered = geometry.IsInnerTapered || geometry.IsOuterTapered;
                double length = geometry.BaseWidth;
                double start = starts[i];
                double end = double.IsFinite(length) && length > 0 ? start + length : start;
                result.Add(new ManualAxisGeometryInfo
                {
                    OriginalIndex = originalIndex,
                    SplitIndex = i,
                    LocalIndex = localIndex,
                    SiblingCount = counts[originalIndex],
                    TotalCount = totalCount,
                    AxialStart = start,
                    AxialEnd = end,
                    Length = length,
                    OuterDiameter = geometry.BaseOuterDiameter,
                    InnerDiameter = geometry.BaseInnerDiameter,
                    EccentricAmount = isEccentric && double.IsFinite(geometry.EccentricDiameter)
                        ? geometry.EccentricDiameter
                        : 0,
                    IsEccentric = isEccentric,
                    IsTapered = isTapered
                });
            }
            return result;
        }

        private static void ResolveManualAxisSelection(
            CTANGirderPage? page,
            List<ManualAxisGeometryInfo> geometries,
            out int selectedOriginalIndex,
            out int selectedSplitIndex)
        {
            selectedOriginalIndex = -1;
            selectedSplitIndex = -1;
            if (page == null || geometries == null)
                return;

            int originalCount = page.currentShaft?.OriginalAxisSections?.Count ?? 0;
            int selectorIndex = page.AxisSectionSelector?.SelectedIndex ?? -1;
            if (selectorIndex < 0 || selectorIndex >= originalCount)
                selectorIndex = -1;

            int highlightedIndex = -1;
            try
            {
                highlightedIndex = page.ManualSelectedGeometryIndex;
            }
            catch
            {
                highlightedIndex = -1;
            }
            ManualAxisGeometryInfo? highlighted = null;
            for (int i = 0; i < geometries.Count; i++)
            {
                if (geometries[i].SplitIndex == highlightedIndex)
                {
                    highlighted = geometries[i];
                    break;
                }
            }
            if (selectorIndex < 0 && highlighted != null)
                selectorIndex = highlighted.OriginalIndex;
            selectedOriginalIndex = selectorIndex;
            if (selectorIndex < 0)
                return;

            if (highlighted != null && highlighted.OriginalIndex == selectorIndex)
            {
                selectedSplitIndex = highlighted.SplitIndex;
                return;
            }
            for (int i = 0; i < geometries.Count; i++)
            {
                if (geometries[i].OriginalIndex == selectorIndex)
                {
                    selectedSplitIndex = geometries[i].SplitIndex;
                    return;
                }
            }
        }

        private static string FormatManualAxisGeometryNumber(double value)
        {
            if (!double.IsFinite(value))
                return "—";
            if (Math.Abs(value) < 1e-12)
                return "0";
            string text = value.ToString("G12", CultureInfo.InvariantCulture);
            return text == "-0" ? "0" : text;
        }

        private static string FormatManualAxisGeometryName(int splitIndex)
        {
            int number = splitIndex + 1;
            if (number <= 0)
                return "轴段";
            return "第" + FormatChineseNumber(number) + "段";
        }

        private static string FormatChineseNumber(int number)
        {
            if (number <= 0)
                return number.ToString(CultureInfo.InvariantCulture);
            if (number >= 10000)
                return number.ToString(CultureInfo.InvariantCulture);
            string[] digits = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };
            string[] units = { "", "十", "百", "千" };
            var values = new int[4];
            int remaining = number;
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = remaining % 10;
                remaining /= 10;
            }
            var builder = new StringBuilder();
            bool pendingZero = false;
            for (int i = values.Length - 1; i >= 0; i--)
            {
                int digit = values[i];
                if (digit == 0)
                {
                    if (builder.Length > 0)
                        pendingZero = true;
                    continue;
                }
                if (pendingZero)
                {
                    builder.Append("零");
                    pendingZero = false;
                }
                if (!(digit == 1 && i == 1 && builder.Length == 0))
                    builder.Append(digits[digit]);
                builder.Append(units[i]);
            }
            return builder.ToString();
        }

        private static string FormatManualAxisEditRange(
            List<ManualAxisGeometryInfo> geometries,
            List<DrawAxisDimension> originals,
            int originalIndex)
        {
            if (originalIndex < 0 || originalIndex >= originals.Count)
                return string.Empty;
            double start = double.PositiveInfinity;
            double end = double.NegativeInfinity;
            for (int i = 0; i < geometries.Count; i++)
            {
                ManualAxisGeometryInfo geometry = geometries[i];
                if (geometry.OriginalIndex != originalIndex)
                    continue;
                if (double.IsFinite(geometry.AxialStart) && geometry.AxialStart < start)
                    start = geometry.AxialStart;
                if (double.IsFinite(geometry.AxialEnd) && geometry.AxialEnd > end)
                    end = geometry.AxialEnd;
            }
            if (!double.IsFinite(start) || !double.IsFinite(end) || end < start)
            {
                double cursor = 0;
                double sectionStart = 0;
                double sectionEnd = 0;
                for (int i = 0; i < originals.Count; i++)
                {
                    double width = originals[i]?.BaseWidth ?? 0;
                    if (!double.IsFinite(width) || width < 0)
                        width = 0;
                    if (i == originalIndex)
                    {
                        sectionStart = cursor;
                        sectionEnd = cursor + width;
                        break;
                    }
                    cursor += width;
                }
                start = sectionStart;
                end = sectionEnd;
            }
            return FormatManualAxisGeometryNumber(start)
                + "–"
                + FormatManualAxisGeometryNumber(end)
                + " mm";
        }

        private static string FormatManualAxisSignedEccentric(double value)
        {
            if (!double.IsFinite(value) || Math.Abs(value) < 1e-9)
                return "0";
            string text = value.ToString("G12", CultureInfo.InvariantCulture);
            if (text == "-0")
                return "0";
            return value > 0 && !text.StartsWith("-", StringComparison.Ordinal)
                ? "+" + text
                : text;
        }

        private static bool ManualAxisGeometryNumberMatches(double first, double second)
        {
            if (double.IsNaN(first) || double.IsNaN(second))
                return double.IsNaN(first) && double.IsNaN(second);
            if (double.IsInfinity(first) || double.IsInfinity(second))
                return first.Equals(second);
            double scale = Math.Max(1.0, Math.Max(Math.Abs(first), Math.Abs(second)));
            return Math.Abs(first - second) <= 1e-6 * scale;
        }

        private static double ManualAxisOriginalEccentricAmount(DrawAxisDimension? original)
        {
            if (original == null)
                return 0;
            bool eccentric = original.IsPeccentricshaft || original.SectionType == 2;
            return eccentric && double.IsFinite(original.EccentricDiameter)
                ? original.EccentricDiameter
                : 0;
        }

        private static bool ManualAxisGeometryMatchesOriginal(
            ManualAxisGeometryInfo geometry,
            DrawAxisDimension? original)
        {
            if (geometry == null || original == null)
                return false;
            bool originalEccentric = original.IsPeccentricshaft || original.SectionType == 2;
            bool originalTapered = original.IsInnerTapered || original.IsOuterTapered;
            return geometry.IsEccentric == originalEccentric
                && geometry.IsTapered == originalTapered
                && ManualAxisGeometryNumberMatches(geometry.Length, original.BaseWidth)
                && ManualAxisGeometryNumberMatches(geometry.OuterDiameter, original.BaseOuterDiameter)
                && ManualAxisGeometryNumberMatches(geometry.InnerDiameter, original.BaseInnerDiameter)
                && ManualAxisGeometryNumberMatches(
                    geometry.EccentricAmount,
                    ManualAxisOriginalEccentricAmount(original));
        }

        private static bool ManualAxisEccentricChangedByAssembly(
            ManualAxisGeometryInfo geometry,
            DrawAxisDimension? original)
        {
            if (geometry == null || original == null || !geometry.IsEccentric)
                return false;
            bool originalEccentric = original.IsPeccentricshaft || original.SectionType == 2;
            if (!originalEccentric)
                return true;
            return !ManualAxisGeometryNumberMatches(
                    geometry.EccentricAmount,
                    ManualAxisOriginalEccentricAmount(original))
                || !ManualAxisGeometryNumberMatches(
                    geometry.OuterDiameter,
                    original.BaseOuterDiameter);
        }

        private void UpdateManualAxisGeometryCard(CTANGirderPage? page)
        {
            if (page == null)
                return;
            try
            {
                Border? card = page.ManualAxisGeometryCard;
                if (card == null)
                    return;
                if (!IsManualDesignWorkspaceActive || mManualStep != 1 || !mManualUiActive)
                {
                    ClearManualAxisGeometryCard(page);
                    return;
                }

                List<ManualAxisGeometryInfo> geometries = BuildManualAxisGeometryInfos(page);
                ResolveManualAxisSelection(
                    page,
                    geometries,
                    out int selectedOriginalIndex,
                    out int selectedSplitIndex);
                ManualAxisGeometryInfo? selected = null;
                for (int i = 0; i < geometries.Count; i++)
                {
                    if (geometries[i].SplitIndex == selectedSplitIndex
                        && geometries[i].OriginalIndex == selectedOriginalIndex)
                    {
                        selected = geometries[i];
                        break;
                    }
                }
                if (selected == null)
                {
                    ClearManualAxisGeometryCard(page);
                    return;
                }

                DrawAxisDimension? original = null;
                List<DrawAxisDimension>? originals = page.currentShaft?.OriginalAxisSections;
                if (originals != null
                    && selected.OriginalIndex >= 0
                    && selected.OriginalIndex < originals.Count)
                {
                    original = originals[selected.OriginalIndex];
                }
                bool isSplit = selected.SiblingCount > 1;
                bool sameAsOriginal = ManualAxisGeometryMatchesOriginal(selected, original);
                if (!isSplit && sameAsOriginal)
                {
                    ClearManualAxisGeometryCard(page);
                    return;
                }

                if (page.ManualAxisGeometryCardTitle != null)
                {
                    page.ManualAxisGeometryCardTitle.Text =
                        selected.DisplayName + " · 只读";
                }
                if (page.ManualAxisGeometryCardDims != null)
                {
                    page.ManualAxisGeometryCardDims.Text =
                        "长 " + FormatManualAxisGeometryNumber(selected.Length)
                        + " mm · 外径 Ø" + FormatManualAxisGeometryNumber(selected.OuterDiameter)
                        + " mm · 内径 Ø" + FormatManualAxisGeometryNumber(selected.InnerDiameter)
                        + " mm · 偏心 " + FormatManualAxisSignedEccentric(selected.EccentricAmount)
                        + " mm";
                }
                if (page.ManualAxisGeometryCardHint != null)
                {
                    var hintParts = new List<string>();
                    hintParts.Add(
                        "轴向 "
                        + FormatManualAxisGeometryNumber(selected.AxialStart)
                        + "–"
                        + FormatManualAxisGeometryNumber(selected.AxialEnd)
                        + " mm。");
                    if (ManualAxisEccentricChangedByAssembly(selected, original))
                    {
                        hintParts.Add("偏心量由摆线轮定位决定，外径取配套滚针内径。");
                    }
                    else if (!isSplit && !sameAsOriginal)
                    {
                        hintParts.Add("当前几何尺寸由装配决定，仅只读显示。");
                    }
                    page.ManualAxisGeometryCardHint.Text = string.Concat(hintParts);
                }
                card.Visibility = Visibility.Visible;
            }
            catch
            {
                ClearManualAxisGeometryCard(page);
            }
        }

        private void ClearManualAxisGeometryCard(CTANGirderPage? page)
        {
            if (page == null)
                return;
            try
            {
                if (page.ManualAxisGeometryCardTitle != null)
                    page.ManualAxisGeometryCardTitle.Text = string.Empty;
                if (page.ManualAxisGeometryCardDims != null)
                    page.ManualAxisGeometryCardDims.Text = string.Empty;
                if (page.ManualAxisGeometryCardHint != null)
                    page.ManualAxisGeometryCardHint.Text = string.Empty;
                if (page.ManualAxisGeometryCard != null)
                    page.ManualAxisGeometryCard.Visibility = Visibility.Collapsed;
            }
            catch
            {
                // 只读卡片清理失败不应影响选择或刷新。
            }
        }

        private void RefreshManualAxisSelectionState(bool forceLeftRefresh)
        {
            if (!IsManualDesignWorkspaceActive || mManualStep != 1 || !mManualUiActive)
                return;
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null)
                return;
            EnsureManualAxisSelectorSubscription();
            int count = page.currentShaft?.OriginalAxisSections?.Count ?? 0;
            int geometryCount = page.currentShaft?.AxisSections?.Count ?? 0;
            int selected = page.AxisSectionSelector?.SelectedIndex ?? -1;
            if (selected < 0 || selected >= count)
                selected = -1;
            bool changed = forceLeftRefresh
                || mManualAxisSyncedIndex != selected
                || mManualAxisSyncedCount != count
                || mManualAxisSyncedGeometryCount != geometryCount
                || !ReferenceEquals(mManualAxisSyncedShaft, page.currentShaft);
            if (changed)
            {
                mManualAxisSyncedIndex = selected;
                mManualAxisSyncedCount = count;
                mManualAxisSyncedGeometryCount = geometryCount;
                mManualAxisSyncedShaft = page.currentShaft;
                RefreshManualLeftAndProgressCore();
            }
            ApplyManualAxisHighlightAndRefreshCard(page, selected);
        }

        private void SyncManualAxisHighlightForCurrentState()
        {
            if (!IsManualDesignWorkspaceActive || mManualStep != 1 || !mManualUiActive)
                return;
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null)
                return;
            EnsureManualAxisSelectorSubscription();
            int count = page.currentShaft?.OriginalAxisSections?.Count ?? 0;
            int geometryCount = page.currentShaft?.AxisSections?.Count ?? 0;
            int selected = page.AxisSectionSelector?.SelectedIndex ?? -1;
            if (selected < 0 || selected >= count)
                selected = -1;
            mManualAxisSyncedIndex = selected;
            mManualAxisSyncedCount = count;
            mManualAxisSyncedGeometryCount = geometryCount;
            mManualAxisSyncedShaft = page.currentShaft;
            ApplyManualAxisHighlightAndRefreshCard(page, selected);
        }

        private void ApplyManualAxisHighlightAndRefreshCard(CTANGirderPage page, int index)
        {
            ApplyManualAxisHighlightForCurrentState(page, index);
            UpdateManualAxisEditTargetLabel(page, index);
            if (index >= 0)
                UpdateManualAxisGeometryCard(page);
            else
                ClearManualAxisGeometryCard(page);
        }

        private static void UpdateManualAxisEditTargetLabel(CTANGirderPage? page, int selectedOriginalIndex)
        {
            if (page == null)
                return;
            List<DrawAxisDimension>? originals = page.currentShaft?.OriginalAxisSections;
            int count = originals?.Count ?? 0;
            List<ManualAxisGeometryInfo> geometries = BuildManualAxisGeometryInfos(page);
            bool singleOriginalSplit = count == 1 && geometries.Count > 1;
            bool showSelector = count > 1;

            if (page.AxisSectionSelector != null)
                page.AxisSectionSelector.Visibility = showSelector ? Visibility.Visible : Visibility.Collapsed;
            if (page.AxisSectionSelectorLabel != null)
                page.AxisSectionSelectorLabel.Visibility = showSelector ? Visibility.Visible : Visibility.Collapsed;
            if (page.EditAxisSectionButton != null)
                page.EditAxisSectionButton.Content = singleOriginalSplit ? "修改整轴尺寸" : "修改轴段";
            if (page.Psurebutton != null)
                page.Psurebutton.Content = "插入轴段";
            if (page.DeleteAxisSectionButton != null)
                page.DeleteAxisSectionButton.Content = singleOriginalSplit ? "删除整轴" : "删除轴段";
            if (page.ManualAxisEditImpactHint != null)
            {
                page.ManualAxisEditImpactHint.Text = singleOriginalSplit
                    ? "修改长度或删除将影响整根轴。"
                    : "修改或删除将影响所选轴段。";
            }

            if (page.ManualAxisEditTargetLabel == null)
                return;
            if (count <= 0)
            {
                page.ManualAxisEditTargetLabel.Text = "新建轴段";
                return;
            }
            if (singleOriginalSplit)
            {
                page.ManualAxisEditTargetLabel.Text = "整轴尺寸";
                return;
            }
            if (count > 1)
            {
                string range = originals != null
                    ? FormatManualAxisEditRange(geometries, originals, selectedOriginalIndex)
                    : string.Empty;
                page.ManualAxisEditTargetLabel.Text = string.IsNullOrEmpty(range)
                    ? "编辑范围"
                    : "编辑范围 " + range;
                return;
            }
            page.ManualAxisEditTargetLabel.Text = selectedOriginalIndex >= 0
                ? "编辑第一段"
                : "编辑轴段";
        }

        private static void ApplyManualAxisHighlightForCurrentState(CTANGirderPage page, int index)
        {
            try
            {
                page.HighlightManualAxis(index >= 0 ? index : -1);
            }
            catch
            {
                // 轴段高亮为呈现联动，失败不应中断导航或刷新。
            }
        }

        private void ClearManualAxisHighlight()
        {
            CTANGirderPage? page = GetShaftSupportDesignPage();
            if (page == null)
                return;
            ApplyManualAxisHighlightAndRefreshCard(page, -1);
        }
    }
}
