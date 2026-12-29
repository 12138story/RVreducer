using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 轴侧支承轴承的类型兼容性约束：
    /// 1. 摆线轮滚针支承（CTANSlewingBearing）固定为滚针轴承 1002，界面不可改类型，数据库只接受滚针表；
    /// 2. 普通支承已装配到轴上时，不允许切到二维装配图形无法表示的类型（尤其是自定义 1005），
    ///    也不允许用自定义表回填，避免保留旧图形却把类型改成新值；
    /// 3. 加载旧工程时只读取并保留原值，不在读取阶段静默改写字典，仅通过 GetWarning 提示不一致。
    /// </summary>
    internal static class ShaftBearingCompatibility
    {
        private const string BearingTypeKey = "轴承类型";
        private const string BearingInnerTypeKey = "轴承";
        private const string NeedleGraphicTypeName = "滚针轴承";

        private static readonly ConditionalWeakTable<CTANDict, object> sSlewingDictionaries =
            new ConditionalWeakTable<CTANDict, object>();
        private static readonly ConditionalWeakTable<CTANComboBox, TypeGuardState> sTypeGuardStates =
            new ConditionalWeakTable<CTANComboBox, TypeGuardState>();
        private static readonly ConditionalWeakTable<DependencyObject, object> sLockedRoots =
            new ConditionalWeakTable<DependencyObject, object>();
        private static readonly HashSet<CTANComboBox> sRevertingCombos =
            new HashSet<CTANComboBox>(ReferenceEqualityComparer.Instance);
        private static readonly object sMarker = new object();

        private sealed class TypeGuardState
        {
            public TypeGuardState(CTANBearing bearing, double lastAllowedRaw)
            {
                Bearing = bearing;
                LastAllowedRaw = lastAllowedRaw;
            }

            public CTANBearing Bearing { get; set; }
            public double LastAllowedRaw { get; set; }
        }

        static ShaftBearingCompatibility()
        {
            // 统一拦截轴承页的“轴承类型”下拉框选择，避免每个轴承页重复订阅事件。
            try
            {
                EventManager.RegisterClassHandler(
                    typeof(CTANComboBox),
                    ComboBox.SelectionChangedEvent,
                    new SelectionChangedEventHandler(OnAnyComboBoxSelectionChanged));
            }
            catch
            {
            }
        }

        internal static void RegisterSlewingBearing(CTANBearing? bearing)
        {
            if (bearing is CTANSlewingBearing && bearing.mDataStorageDict != null)
                sSlewingDictionaries.GetValue(bearing.mDataStorageDict, _ => sMarker);
        }

        internal static bool IsSlewingDictionary(CTANDict? dict)
        {
            return dict != null && sSlewingDictionaries.TryGetValue(dict, out _);
        }

        internal static bool IsSlewingBearing(CTANBearing? bearing)
        {
            if (bearing == null)
                return false;
            return bearing is CTANSlewingBearing || IsSlewingDictionary(bearing.mDataStorageDict);
        }

        internal static CTANBearing? FindBearingByDictionary(CTANDict? dict)
        {
            if (dict == null || MainWindow.sPageIDDict == null)
                return null;
            CTANBearing? fallback = null;
            foreach (CTANBasicContentPageObj page in MainWindow.sPageIDDict.Values)
            {
                if (page is not CTANBearing bearing)
                    continue;
                if (!ReferenceEquals(bearing.mDataStorageDict, dict))
                    continue;
                if (bearing is CTANSlewingBearing)
                    return bearing;
                fallback ??= bearing;
            }
            return fallback;
        }

        internal static bool IsRepresentableOnShaft(int typeId)
        {
            return typeId == CTANBearing.DeepGrooveBallBearing
                || typeId == CTANBearing.NeedleBearing
                || typeId == CTANBearing.TaperedRollerBearing
                || typeId == CTANBearing.AngularContactBallBearing;
        }

        internal static bool IsAssembledOnShaft(CTANBearing? bearing)
        {
            if (bearing == null)
                return false;
            if (bearing.CanvasGraphic != null)
                return true;

            CTANRVSet? root = bearing.mBelongedSet;
            CTANCrankShaftSystem? system = root?.mCrankShaftSystem;
            if (system == null && bearing.mBelongedShaftPage is CTANCrankShaftSystem belongedSystem)
                system = belongedSystem;
            if (system == null)
                return false;

            Shaft? shaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
            return ShaftAssemblyLinks.IsPageAssembledOnShaft(bearing, system, shaft, root);
        }

        internal static double ReadRawBearingType(CTANBearing? bearing)
        {
            if (bearing?.mDataStorageDict == null)
                return double.NaN;
            if (!bearing.mDataStorageDict.TryGetValue(BearingTypeKey, out CTANDouble? entry) || entry == null)
                return double.NaN;
            return entry.Value;
        }

        internal static bool TryGetIntegralBearingType(double rawValue, out int typeId)
        {
            typeId = 0;
            if (!double.IsFinite(rawValue))
                return false;
            double rounded = Math.Round(rawValue);
            if (Math.Abs(rawValue - rounded) > 1e-6d
                || rounded < int.MinValue
                || rounded > int.MaxValue)
            {
                return false;
            }
            typeId = (int)rounded;
            return true;
        }

        internal static bool TryGetBearingType(CTANBearing? bearing, out int typeId)
        {
            typeId = 0;
            return bearing != null && TryGetIntegralBearingType(ReadRawBearingType(bearing), out typeId);
        }

        internal static string GetBearingTypeDisplayName(double rawValue)
        {
            if (!TryGetIntegralBearingType(rawValue, out int typeId))
                return $"无效值（{rawValue.ToString("R", CultureInfo.InvariantCulture)}）";
            if (typeId == CTANBearing.DeepGrooveBallBearing)
                return "深沟球轴承（1001）";
            if (typeId == CTANBearing.NeedleBearing)
                return "滚针轴承（1002）";
            if (typeId == CTANBearing.TaperedRollerBearing)
                return "圆锥滚子轴承（1003）";
            if (typeId == CTANBearing.AngularContactBallBearing)
                return "角接触球轴承（1004）";
            if (typeId == CTANBearing.CustomBearing)
                return "自定义轴承（1005）";
            return $"未知类型（{typeId.ToString(CultureInfo.InvariantCulture)}）";
        }

        private static string GetStandardGraphicTypeName(int typeId)
        {
            if (typeId == CTANBearing.DeepGrooveBallBearing)
                return "深沟球轴承";
            if (typeId == CTANBearing.NeedleBearing)
                return "滚针轴承";
            if (typeId == CTANBearing.TaperedRollerBearing)
                return "圆锥滚子轴承";
            if (typeId == CTANBearing.AngularContactBallBearing)
                return "角接触球轴承";
            return string.Empty;
        }

        /// <summary>
        /// 返回当前轴承在轴侧/二维装配中的兼容性警告；无问题返回空串。
        /// 本方法只读取现有对象与字典，不修改任何参数；加载旧工程时原值继续保留。
        /// </summary>
        internal static string GetWarning(CTANBasicContentPageObj page)
        {
            if (page is not CTANBearing bearing)
                return string.Empty;

            try
            {
                EnsureTypeChangeGuard(bearing);
            }
            catch
            {
                // 界面守卫失败不影响只读警告输出。
            }

            double rawType = ReadRawBearingType(bearing);
            bool hasIntegralType = TryGetIntegralBearingType(rawType, out int typeId);
            bool slewing = IsSlewingBearing(bearing);

            if (slewing)
            {
                if (!hasIntegralType || typeId != CTANBearing.NeedleBearing)
                {
                    return "摆线轮滚针轴承固定为滚针轴承（1002），但当前保存的轴承类型为"
                        + $"“{GetBearingTypeDisplayName(rawType)}”。界面类型不可更改，旧工程原值已保留；"
                        + "当前类型不适用于二维装配与曲轴应力分析，请恢复为滚针轴承参数后重新装配。";
                }
                if (bearing.CanvasGraphic is DrawBearing slewingGraphic
                    && !string.Equals(slewingGraphic.BearingType, NeedleGraphicTypeName, StringComparison.Ordinal))
                {
                    return $"摆线轮滚针轴承固定为滚针轴承（1002），但已装配图形类型为“{slewingGraphic.BearingType}”；"
                        + "图形与固定类型不符，请重新装配后再进行计算。";
                }
                return string.Empty;
            }

            bool assembled = IsAssembledOnShaft(bearing);
            bool representable = hasIntegralType && IsRepresentableOnShaft(typeId);
            if (!representable)
            {
                string shown = GetBearingTypeDisplayName(rawType);
                if (assembled)
                {
                    return $"该支承已装配到轴上，但当前轴承类型为“{shown}”；该类型无法由现有二维装配图形表示，"
                        + "继续保留旧图形会与新类型不符。请先卸下支承（保留参数）再改为标准类型（1001~1004）；"
                        + "自定义轴承（1005）仅用于单轴承寿命计算，不能装配到轴上。";
                }
                if (hasIntegralType && typeId == CTANBearing.CustomBearing)
                {
                    return "自定义轴承（1005）仅支持单轴承寿命计算，不能装配到轴上，也不参与曲轴应力分析；"
                        + "如需轴上装配或应力分析，请改为标准轴承类型（1001~1004）。";
                }
                return $"当前轴承类型“{shown}”无效或不受支持，无法装配到轴上；请选择标准轴承类型（1001~1004）。";
            }

            if (assembled && bearing.CanvasGraphic is DrawBearing graphic)
            {
                string expectedName = GetStandardGraphicTypeName(typeId);
                if (!string.IsNullOrEmpty(expectedName)
                    && !string.Equals(graphic.BearingType, expectedName, StringComparison.Ordinal))
                {
                    return $"当前轴承类型为“{expectedName}”，但已装配图形类型为“{graphic.BearingType}”，"
                        + "图形与新类型不符；请重新同步/装配后再进行装配计算。";
                }
            }
            return string.Empty;
        }

        /// <summary>
        /// 校验界面把轴承类型切到 requestedRaw 是否允许；不允许时返回原因。
        /// </summary>
        internal static bool TryValidateTypeChange(CTANBearing? bearing, double requestedRaw, out string error)
        {
            error = string.Empty;
            if (bearing == null)
                return true;

            bool hasIntegralType = TryGetIntegralBearingType(requestedRaw, out int requestedType);
            if (IsSlewingBearing(bearing))
            {
                if (!hasIntegralType || requestedType != CTANBearing.NeedleBearing)
                {
                    error = "摆线轮滚针轴承固定为滚针轴承（1002），轴承类型不可更改；已恢复原值。";
                    return false;
                }
                return true;
            }

            if (hasIntegralType && IsRepresentableOnShaft(requestedType))
                return true;

            if (IsAssembledOnShaft(bearing))
            {
                error = $"该支承已装配到轴上，不能切换到无法由现有二维装配图形表示的类型"
                    + $"（{GetBearingTypeDisplayName(requestedRaw)}）；否则会保留旧图形且与新类型不符。"
                    + "请先执行“卸下轴承（保留参数）”，再修改类型或回填自定义轴承。";
                return false;
            }

            if (!hasIntegralType || requestedType <= 0)
            {
                error = $"所选轴承类型无效（{requestedRaw.ToString("R", CultureInfo.InvariantCulture)}），未执行更改。";
                return false;
            }
            return true;
        }

        internal static bool TryValidateTypeChange(CTANBearing? bearing, int requestedType, out string error)
        {
            return TryValidateTypeChange(bearing, (double)requestedType, out error);
        }

        /// <summary>
        /// 数据库轴承表回填兼容性校验（在写入任何字典字段之前调用，保持失败原子性）。
        /// </summary>
        internal static bool ValidateDatabaseBackfill(
            CTANBearing? target,
            string? tableName,
            bool isCustomTable,
            int standardTypeCode,
            out string error)
        {
            error = string.Empty;
            if (target == null)
                return true;

            string safeTableName = string.IsNullOrWhiteSpace(tableName) ? "（未选择）" : tableName!;
            if (IsSlewingBearing(target))
            {
                if (isCustomTable)
                {
                    error = "摆线轮滚针轴承固定为滚针轴承（1002），数据库导入只接受滚针轴承表（needlebearing），"
                        + "不支持自定义轴承表回填；未修改任何参数。";
                    return false;
                }
                if (standardTypeCode != CTANBearing.NeedleBearing)
                {
                    error = "摆线轮滚针轴承固定为滚针轴承（1002），数据库导入只接受滚针轴承表（needlebearing）；"
                        + $"当前表“{safeTableName}”不能用于该轴承，未修改任何参数。";
                    return false;
                }
                return true;
            }

            if (isCustomTable)
            {
                if (IsAssembledOnShaft(target))
                {
                    error = "该支承已装配到轴上，不能用自定义轴承表（1005）回填；自定义轴承（1005）无法由现有二维装配图形表示，"
                        + "保留旧图形会与新类型不符。请先卸下支承（保留参数）后再回填自定义轴承，或继续选用标准轴承表；未修改任何参数。";
                    return false;
                }
                return true;
            }

            if (standardTypeCode != 0
                && IsAssembledOnShaft(target)
                && !IsRepresentableOnShaft(standardTypeCode))
            {
                error = $"该支承已装配到轴上，不能用无法由现有二维装配图形表示的类型"
                    + $"（{GetBearingTypeDisplayName(standardTypeCode)}）回填；请先卸下支承（保留参数）；未修改任何参数。";
                return false;
            }
            return true;
        }

        internal static void ConfigureSlewingBearingUi(CTANSlewingBearing? bearing)
        {
            if (bearing == null)
                return;
            RegisterSlewingBearing(bearing);
            LockSlewingTypeSelectors(bearing);
            AttachSlewingReloadLock(bearing);
        }

        internal static void EnsureTypeChangeGuard(CTANBasicContentPageObj? page)
        {
            if (page is not CTANBearing bearing)
                return;
            if (IsSlewingBearing(bearing))
            {
                RegisterSlewingBearing(bearing);
                LockSlewingTypeSelectors(bearing);
                AttachSlewingReloadLock(bearing);
                return;
            }

            CTANComboBox? combo = FindOuterTypeComboBox(bearing);
            if (combo == null)
                return;
            double rawType = ReadRawBearingType(bearing);
            if (sTypeGuardStates.TryGetValue(combo, out TypeGuardState? state) && state != null)
            {
                state.Bearing = bearing;
            }
            else
            {
                sTypeGuardStates.Add(combo, new TypeGuardState(bearing, rawType));
            }
        }

        private static void AttachSlewingReloadLock(CTANBearing bearing)
        {
            CTANGrid? grid = bearing.mInputPageGrid;
            if (grid == null || sLockedRoots.TryGetValue(grid, out _))
                return;
            sLockedRoots.GetValue(grid, _ => sMarker);
            grid.Loaded += (_, __) => LockSlewingTypeSelectors(bearing);
        }

        private static void LockSlewingTypeSelectors(CTANBearing bearing)
        {
            if (bearing.mInputPageGrid == null)
                return;
            CTANDict? dict = bearing.mDataStorageDict;
            foreach (CTANComboBox combo in EnumerateVisualDescendants<CTANComboBox>(bearing.mInputPageGrid))
            {
                if (!IsTypeSelectorCombo(bearing, dict, combo))
                    continue;
                combo.IsEnabled = false;
                combo.Focusable = false;
                combo.ToolTip = "摆线轮滚针轴承固定为滚针轴承（1002），轴承类型不可更改。";
            }
        }

        private static CTANComboBox? FindOuterTypeComboBox(CTANBearing bearing)
        {
            if (bearing.mInputPageGrid == null)
                return null;
            CTANDouble? typeEntry = null;
            bearing.mDataStorageDict?.TryGetValue(BearingTypeKey, out typeEntry);
            foreach (CTANComboBox combo in EnumerateVisualDescendants<CTANComboBox>(bearing.mInputPageGrid))
            {
                if (IsBoundToEntry(combo, typeEntry))
                    return combo;
            }
            foreach (CTANComboBox combo in EnumerateVisualDescendants<CTANComboBox>(bearing.mInputPageGrid))
            {
                if (combo.Items.Count == 5)
                    return combo;
            }
            return null;
        }

        private static bool IsTypeSelectorCombo(CTANBearing bearing, CTANDict? dict, CTANComboBox combo)
        {
            if (dict == null)
                return false;
            if (dict.TryGetValue(BearingTypeKey, out CTANDouble? outerEntry) && IsBoundToEntry(combo, outerEntry))
                return true;
            if (dict.TryGetValue(BearingInnerTypeKey, out CTANDouble? innerEntry) && IsBoundToEntry(combo, innerEntry))
                return true;
            return false;
        }

        private static bool IsOuterTypeSelectorCombo(CTANBearing bearing, CTANComboBox combo)
        {
            CTANDouble? typeEntry = null;
            if (bearing.mDataStorageDict != null)
                bearing.mDataStorageDict.TryGetValue(BearingTypeKey, out typeEntry);
            if (IsBoundToEntry(combo, typeEntry))
                return true;
            return combo.Items.Count == 5;
        }

        private static bool IsBoundToEntry(CTANComboBox combo, CTANDouble? entry)
        {
            if (combo == null || entry == null)
                return false;
            try
            {
                BindingExpression? expression = BindingOperations.GetBindingExpression(combo, ComboBox.SelectedValueProperty);
                if (expression?.ParentBinding?.Source is CTANDouble source)
                    return ReferenceEquals(source, entry);
            }
            catch
            {
            }
            return false;
        }

        private static void OnAnyComboBoxSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is not CTANComboBox combo || sRevertingCombos.Contains(combo))
                return;

            CTANBearing? bearing = FindBearingForCombo(combo);
            if (bearing == null || !IsOuterTypeSelectorCombo(bearing, combo))
                return;

            if (IsSlewingBearing(bearing))
            {
                // 滚针支承的类型下拉框已禁用；此处只锁控件，不回写旧工程读取到的原值。
                LockSlewingTypeSelectors(bearing);
                return;
            }

            // 双向绑定的 SelectedValue 写入字典可能晚于 SelectionChanged，必须以下拉框实际选中项为准。
            if (!TryReadSelectedComboType(combo, out double requestedRaw))
                return;

            double removedTypeValue = double.NaN;
            bool hasRemovedType = TryReadRemovedTypeValue(e, out removedTypeValue);
            if (!sTypeGuardStates.TryGetValue(combo, out TypeGuardState? state) || state == null)
            {
                double guessedOld = hasRemovedType ? removedTypeValue : requestedRaw;
                state = new TypeGuardState(bearing, guessedOld);
                sTypeGuardStates.Add(combo, state);
            }

            if (TryValidateTypeChange(bearing, requestedRaw, out string error))
            {
                state.Bearing = bearing;
                state.LastAllowedRaw = requestedRaw;
                WriteRawBearingType(bearing, requestedRaw);
                return;
            }

            double previousRaw = state.LastAllowedRaw;
            if (!double.IsFinite(previousRaw) && hasRemovedType)
                previousRaw = removedTypeValue;
            RevertComboSelection(combo, bearing, state, previousRaw, error);
        }

        private static bool TryReadSelectedComboType(CTANComboBox combo, out double value)
        {
            value = double.NaN;
            if (combo == null)
                return false;
            if (TryExtractTypeValue(combo.SelectedValue, out value))
                return true;
            if (TryExtractTypeValue(combo.SelectedItem, out value))
                return true;
            return false;
        }

        private static bool TryExtractTypeValue(object? item, out double value)
        {
            value = double.NaN;
            if (item == null)
                return false;
            if (item is KeyValuePair<string, int> intPair)
            {
                value = intPair.Value;
                return true;
            }
            if (item is KeyValuePair<string, double> doublePair)
            {
                value = doublePair.Value;
                return true;
            }
            if (item is System.Collections.DictionaryEntry entry)
                return TryConvertTypeValue(entry.Value, out value);
            return TryConvertTypeValue(item, out value);
        }

        private static bool TryConvertTypeValue(object? raw, out double value)
        {
            value = double.NaN;
            if (raw == null)
                return false;
            if (raw is int intValue)
            {
                value = intValue;
                return true;
            }
            if (raw is double doubleValue)
            {
                value = doubleValue;
                return true;
            }
            if (raw is float floatValue)
            {
                value = floatValue;
                return true;
            }
            if (raw is long longValue)
            {
                value = longValue;
                return true;
            }
            if (raw is decimal decimalValue)
            {
                value = (double)decimalValue;
                return true;
            }
            if (raw is short shortValue)
            {
                value = shortValue;
                return true;
            }
            if (raw is byte byteValue)
            {
                value = byteValue;
                return true;
            }
            if (raw is string text)
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            return false;
        }

        private static void WriteRawBearingType(CTANBearing bearing, double rawValue)
        {
            if (bearing.mDataStorageDict == null
                || !double.IsFinite(rawValue)
                || !bearing.mDataStorageDict.TryGetValue(BearingTypeKey, out CTANDouble? entry)
                || entry == null)
            {
                return;
            }
            if (Math.Abs(entry.Value - rawValue) > 1e-9d)
                entry.Value = rawValue;
        }

        private static CTANBearing? FindBearingForCombo(CTANComboBox combo)
        {
            if (combo.DataContext is CTANBearing direct)
                return direct;
            DependencyObject? current = combo;
            int guard = 0;
            while (current != null && guard++ < 64)
            {
                if (current is FrameworkElement element && element.DataContext is CTANBearing inherited)
                    return inherited;
                DependencyObject? parent = null;
                try
                {
                    parent = LogicalTreeHelper.GetParent(current);
                }
                catch
                {
                }
                if (parent == null)
                {
                    try
                    {
                        parent = VisualTreeHelper.GetParent(current);
                    }
                    catch
                    {
                    }
                }
                current = parent;
            }
            return null;
        }

        private static bool TryReadRemovedTypeValue(SelectionChangedEventArgs e, out double value)
        {
            value = double.NaN;
            if (e?.RemovedItems == null)
                return false;
            foreach (object item in e.RemovedItems)
            {
                if (item is KeyValuePair<string, int> intPair)
                {
                    value = intPair.Value;
                    return true;
                }
                if (item is KeyValuePair<string, double> doublePair)
                {
                    value = doublePair.Value;
                    return true;
                }
            }
            return false;
        }

        private static void RevertComboSelection(
            CTANComboBox combo,
            CTANBearing bearing,
            TypeGuardState state,
            double previousRaw,
            string error)
        {
            if (!sRevertingCombos.Add(combo))
                return;
            try
            {
                double safePreviousRaw = double.IsFinite(previousRaw) ? previousRaw : state.LastAllowedRaw;
                if (bearing.mDataStorageDict != null
                    && bearing.mDataStorageDict.TryGetValue(BearingTypeKey, out CTANDouble? entry)
                    && entry != null
                    && double.IsFinite(safePreviousRaw))
                {
                    entry.Value = safePreviousRaw;
                }

                if (TryGetIntegralBearingType(safePreviousRaw, out int previousType))
                {
                    combo.SelectedValue = previousType;
                    if (combo.SelectedValue == null)
                    {
                        int index = FindComboIndexByValue(combo, previousType);
                        combo.SelectedIndex = index;
                    }
                }
                else
                {
                    combo.SelectedIndex = -1;
                }
                state.LastAllowedRaw = safePreviousRaw;
            }
            finally
            {
                sRevertingCombos.Remove(combo);
            }

            string message = string.IsNullOrWhiteSpace(error)
                ? "当前轴承类型不允许更改，已恢复原值。"
                : error!;
            Window? owner = Window.GetWindow(combo);
            if (owner != null)
            {
                System.Windows.MessageBox.Show(
                    owner,
                    message,
                    "轴承类型不可更改",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else
            {
                System.Windows.MessageBox.Show(
                    message,
                    "轴承类型不可更改",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private static int FindComboIndexByValue(CTANComboBox combo, int value)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                object item = combo.Items[i];
                if (item is KeyValuePair<string, int> intPair && intPair.Value == value)
                    return i;
                if (item is KeyValuePair<string, double> doublePair && Math.Abs(doublePair.Value - value) < 1e-6d)
                    return i;
            }
            return -1;
        }

        private static IEnumerable<T> EnumerateVisualDescendants<T>(DependencyObject root)
            where T : DependencyObject
        {
            if (root == null)
                yield break;
            var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                DependencyObject current = stack.Pop();
                if (!visited.Add(current))
                    continue;
                foreach (object child in LogicalTreeHelper.GetChildren(current))
                {
                    if (child is DependencyObject childObject)
                    {
                        if (childObject is T match)
                            yield return match;
                        stack.Push(childObject);
                    }
                }
                if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                {
                    int count = 0;
                    try
                    {
                        count = VisualTreeHelper.GetChildrenCount(current);
                    }
                    catch
                    {
                        count = 0;
                    }
                    for (int i = 0; i < count; i++)
                    {
                        DependencyObject? childObject = null;
                        try
                        {
                            childObject = VisualTreeHelper.GetChild(current, i);
                        }
                        catch
                        {
                        }
                        if (childObject == null)
                            continue;
                        if (childObject is T match)
                            yield return match;
                        stack.Push(childObject);
                    }
                }
            }
        }
    }
}
