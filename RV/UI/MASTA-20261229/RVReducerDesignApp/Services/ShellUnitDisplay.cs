using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace RVReducerDesignApp
{
    /// <summary>单位显示方式：中文名称或物理符号。仅影响显示文本，绝不换算数值。</summary>
    public enum UnitDisplayMode
    {
        Chinese,
        Symbol
    }

    /// <summary>
    /// 单位显示核心：把原单位词/符号别名映射为中文名称或物理符号，未知词与空单位原样保留。
    /// 只做纯显示别名映射，不修改原单位数组、CTANDict、DataTable、输入控件或保存结构。
    /// </summary>
    public sealed class ShellUnitDisplay : INotifyPropertyChanged
    {
        private UnitDisplayMode mMode = UnitDisplayMode.Chinese;

        private ShellUnitDisplay()
        {
        }

        private sealed class UnitDefinition
        {
            public UnitDefinition(string chinese, string symbol)
            {
                Chinese = chinese;
                Symbol = symbol;
            }

            public string Chinese { get; }
            public string Symbol { get; }
        }

        /// <summary>可被 WPF Binding/MultiBinding 观察的当前单位显示状态（INotifyPropertyChanged）。</summary>
        public static ShellUnitDisplay Instance { get; } = new ShellUnitDisplay();

        public event PropertyChangedEventHandler? PropertyChanged;

        public UnitDisplayMode Mode => mMode;

        public static UnitDisplayMode CurrentMode => Instance.Mode;

        /// <summary>供 Attach 保存原始单位词（canonical）的附加依赖属性。</summary>
        public static readonly DependencyProperty CanonicalUnitProperty = DependencyProperty.RegisterAttached(
            "CanonicalUnit",
            typeof(string),
            typeof(ShellUnitDisplay),
            new PropertyMetadata(string.Empty));

        private static readonly Dictionary<string, UnitDefinition> sUnitsByAlias = BuildAliasMap();

        /// <summary>切换当前单位显示状态并通知所有绑定；相同模式不重复触发通知。</summary>
        public static void SetMode(UnitDisplayMode mode)
        {
            if (Instance.mMode == mode)
                return;
            Instance.mMode = mode;
            Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs(nameof(Mode)));
        }

        /// <summary>按指定模式格式化单位词；未知词与空单位原样返回。</summary>
        public static string Format(string? canonical, UnitDisplayMode mode)
        {
            if (string.IsNullOrEmpty(canonical))
                return canonical ?? string.Empty;

            if (sUnitsByAlias.TryGetValue(canonical, out UnitDefinition? definition))
                return mode == UnitDisplayMode.Symbol ? definition.Symbol : definition.Chinese;

            string trimmed = canonical.Trim();
            if (trimmed.Length == 0 || trimmed.Length == canonical.Length)
                return canonical;
            if (sUnitsByAlias.TryGetValue(trimmed, out definition))
                return mode == UnitDisplayMode.Symbol ? definition.Symbol : definition.Chinese;
            return canonical;
        }

        /// <summary>按当前界面模式格式化单位词。</summary>
        public static string FormatCurrent(string? canonical)
        {
            return Format(canonical, Instance.Mode);
        }

        /// <summary>查询某个单位词/别名是否已收录，返回其中文名称与物理符号。</summary>
        public static bool TryGetUnit(string? canonical, out string chinese, out string symbol)
        {
            chinese = string.Empty;
            symbol = string.Empty;
            if (string.IsNullOrEmpty(canonical))
                return false;
            if (!sUnitsByAlias.TryGetValue(canonical, out UnitDefinition? definition))
            {
                string trimmed = canonical.Trim();
                if (trimmed.Length == 0 || !sUnitsByAlias.TryGetValue(trimmed, out definition))
                    return false;
            }
            chinese = definition.Chinese;
            symbol = definition.Symbol;
            return true;
        }

        /// <summary>把原始单位词绑定到 TextBlock.Text，只更新显示，不写回数据。</summary>
        public static void Attach(TextBlock target, string canonical)
        {
            if (target == null)
                return;
            AttachCore(target, TextBlock.TextProperty, canonical);
        }

        /// <summary>把原始单位词绑定到 TextBox.Text（单向显示），不覆盖/写回数据。</summary>
        public static void Attach(TextBox target, string canonical)
        {
            if (target == null)
                return;
            AttachCore(target, TextBox.TextProperty, canonical);
        }

        public static string GetCanonical(DependencyObject element)
        {
            if (element == null)
                return string.Empty;
            return element.GetValue(CanonicalUnitProperty) as string ?? string.Empty;
        }

        public static void SetCanonical(DependencyObject element, string? canonical)
        {
            if (element == null)
                return;
            element.SetValue(CanonicalUnitProperty, canonical ?? string.Empty);
        }

        /// <summary>
        /// 供后续结果单位列使用：把原值 Binding（通常是单位词）与当前模式组合成 MultiBinding。
        /// 只在显示层做格式转换，不写回原 Binding 的源。
        /// </summary>
        public static MultiBinding CreateBinding(Binding valueBinding)
        {
            if (valueBinding == null)
                throw new ArgumentNullException(nameof(valueBinding));

            MultiBinding multi = new MultiBinding
            {
                Mode = BindingMode.OneWay,
                Converter = UnitDisplayMultiConverter.Instance
            };
            multi.Bindings.Add(valueBinding);
            multi.Bindings.Add(CreateModeBinding());
            return multi;
        }

        /// <summary>用固定单位词创建可随模式切换自动更新的 MultiBinding。</summary>
        public static MultiBinding CreateBinding(string canonical)
        {
            MultiBinding multi = new MultiBinding
            {
                Mode = BindingMode.OneWay,
                Converter = UnitDisplayMultiConverter.Instance
            };
            multi.Bindings.Add(new Binding(nameof(UnitDisplayLiteral.Value))
            {
                Source = new UnitDisplayLiteral(canonical ?? string.Empty),
                Mode = BindingMode.OneTime
            });
            multi.Bindings.Add(CreateModeBinding());
            return multi;
        }

        /// <summary>绑定当前单位显示模式的 Binding（指向单例的 INotifyPropertyChanged 状态）。</summary>
        public static Binding CreateModeBinding()
        {
            return new Binding(nameof(Mode))
            {
                Source = Instance,
                Mode = BindingMode.OneWay
            };
        }

        private static void AttachCore(DependencyObject target, DependencyProperty textProperty, string? canonical)
        {
            target.SetValue(CanonicalUnitProperty, canonical ?? string.Empty);
            if (target is TextBlock textBlock)
                textBlock.Text = FormatCurrent(canonical);
            else if (target is TextBox textBox)
                textBox.Text = FormatCurrent(canonical);

            MultiBinding multi = new MultiBinding
            {
                Mode = BindingMode.OneWay,
                Converter = UnitDisplayMultiConverter.Instance
            };
            multi.Bindings.Add(new Binding
            {
                Source = target,
                Path = new PropertyPath(CanonicalUnitProperty),
                Mode = BindingMode.OneWay
            });
            multi.Bindings.Add(CreateModeBinding());
            BindingOperations.SetBinding(target, textProperty, multi);
        }

        private static Dictionary<string, UnitDefinition> BuildAliasMap()
        {
            Dictionary<string, UnitDefinition> map = new Dictionary<string, UnitDefinition>(StringComparer.Ordinal);

            void AddUnit(string chinese, string symbol, params string[] extraAliases)
            {
                UnitDefinition definition = new UnitDefinition(chinese, symbol);
                Register(map, definition, chinese);
                Register(map, definition, symbol);
                for (int i = 0; i < extraAliases.Length; i++)
                    Register(map, definition, extraAliases[i]);
            }

            // 长度与常见长度平方/立方。
            AddUnit("毫米", "mm");
            AddUnit("米", "m");
            AddUnit("微米", "μm", "µm");
            AddUnit("厘米", "cm");
            AddUnit("平方毫米", "mm²", "mm2", "毫米²");
            AddUnit("平方厘米", "cm²", "cm2", "厘米²");
            AddUnit("平方米", "m²", "m2", "米²");
            AddUnit("立方毫米", "mm³", "mm3", "毫米³");
            AddUnit("立方厘米", "cm³", "cm3", "厘米³");
            AddUnit("立方米", "m³", "m3", "米³");

            // 角度。
            AddUnit("度", "°", "deg");
            AddUnit("弧度", "rad");

            // 力与力矩（严格区分 N、kN、Nm、N·m，仅做同量级别名）。
            AddUnit("牛", "N", "牛顿");
            AddUnit("千牛", "kN");
            AddUnit("牛米", "N·m", "牛·米", "牛顿米", "N.m", "Nm");
            AddUnit("千牛米", "kN·m", "千牛·米", "kN.m", "kNm");

            // 压力 / 应力（仓库源码实际使用“兆帕”和“Mpa”）。
            AddUnit("帕", "Pa");
            AddUnit("千帕", "kPa");
            AddUnit("兆帕", "MPa", "Mpa");
            AddUnit("吉帕", "GPa");

            // 转速与速度。
            AddUnit("转/分钟", "r/min", "转每分钟", "转每分", "转/分", "rpm");
            AddUnit("米/秒", "m/s", "米每秒");

            // 时间。
            AddUnit("小时", "h");
            AddUnit("分钟", "min");
            AddUnit("秒", "s");

            // 质量、功率、频率。
            AddUnit("千克", "kg", "公斤");
            AddUnit("瓦", "W", "瓦特");
            AddUnit("千瓦", "kW");
            AddUnit("赫兹", "Hz");

            // 百分比与计数单位（计数不捏造物理量，中文/符号均保留原词）。
            AddUnit("百分号", "%");
            AddUnit("个", "个");
            AddUnit("根", "根");

            // 仓库实际出现的黏度/密度单位，只做同倍率符号别名，不换算数值。
            AddUnit("平方毫米每秒", "mm²/s", "mm2/s");
            AddUnit("千克每立方毫米", "kg/mm³", "kg/mm3");

            // 温度单位（若后续界面引入）：摄氏度与 ℃ 为同量级别名，不做温标换算。
            AddUnit("摄氏度", "℃", "°C");

            return map;
        }

        private static void Register(Dictionary<string, UnitDefinition> map, UnitDefinition definition, string alias)
        {
            if (string.IsNullOrEmpty(alias) || map.ContainsKey(alias))
                return;
            map.Add(alias, definition);
        }
    }

    /// <summary>固定单位词的 Binding 源（仅用于 CreateBinding(string)）。</summary>
    public sealed class UnitDisplayLiteral
    {
        public UnitDisplayLiteral(string value)
        {
            Value = value;
        }

        public string Value { get; }
    }

    /// <summary>MultiBinding 转换器：第一个值=原始单位词，第二个值=当前 UnitDisplayMode，仅返回显示文本。</summary>
    public sealed class UnitDisplayMultiConverter : IMultiValueConverter
    {
        public static UnitDisplayMultiConverter Instance { get; } = new UnitDisplayMultiConverter();

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            string canonical = string.Empty;
            if (values != null && values.Length > 0 && values[0] != null)
                canonical = values[0] as string ?? values[0].ToString() ?? string.Empty;

            UnitDisplayMode mode = UnitDisplayMode.Chinese;
            if (values != null && values.Length > 1)
            {
                if (values[1] is UnitDisplayMode currentMode)
                    mode = currentMode;
                else if (values[1] is string token && IsSymbolToken(token))
                    mode = UnitDisplayMode.Symbol;
            }

            return ShellUnitDisplay.Format(canonical, mode);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            // 仅显示转换：绝不回写原始单位数据。
            return new object[] { Binding.DoNothing, Binding.DoNothing };
        }

        private static bool IsSymbolToken(string token)
        {
            return string.Equals(token, "symbol", StringComparison.OrdinalIgnoreCase) || token == "符号";
        }
    }
}
