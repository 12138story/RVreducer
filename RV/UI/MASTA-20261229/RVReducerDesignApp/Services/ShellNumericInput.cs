using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace RVReducerDesignApp
{
    /// <summary>
    /// M2-V12 数值输入框交互：首次普通左键/键盘焦点自动全选，已聚焦后保留原有点击定位、
    /// 拖选、双击、Ctrl+A、剪贴板与右键菜单语义。仅处理数值绑定的可编辑 TextBox，
    /// 不改变任何 Binding 表达式、转换器、UpdateSourceTrigger 或文本格式。
    /// </summary>
    public static class ShellNumericInput
    {
        private static int sInitialized;
        private static bool sSuppressKeyboardSelect;

        private static readonly ConditionalWeakTable<Border, object> sValueHosts = new();

        private static readonly MouseButtonEventHandler sTextBoxPreviewMouseDownHandler =
            OnTextBoxPreviewMouseDown;
        private static readonly KeyboardFocusChangedEventHandler sTextBoxGotKeyboardFocusHandler =
            OnTextBoxGotKeyboardFocus;
        private static readonly MouseButtonEventHandler sValueHostPreviewMouseDownHandler =
            OnValueHostPreviewMouseDown;

        /// <summary>
        /// 显式把其它可编辑数字输入控件加入数值输入行为（无需数值绑定即可启用）。
        /// 默认 false，不会自动套用到所有 TextBox；关闭后该控件不再满足显式数值标记。
        /// </summary>
        public static readonly DependencyProperty EnabledProperty =
            DependencyProperty.RegisterAttached(
                "Enabled",
                typeof(bool),
                typeof(ShellNumericInput),
                new PropertyMetadata(false, OnEnabledChanged));

        public static bool GetEnabled(DependencyObject obj)
        {
            return obj != null && obj.GetValue(EnabledProperty) is bool value && value;
        }

        public static void SetEnabled(DependencyObject obj, bool value)
        {
            if (obj != null)
                obj.SetValue(EnabledProperty, value);
        }

        /// <summary>
        /// 数值卡片外框（Border）显式加入点击留白/归属小字/单位区域进入内部唯一数值编辑框的行为。
        /// 关闭时会移除全部事件订阅。
        /// </summary>
        public static readonly DependencyProperty IsValueHostProperty =
            DependencyProperty.RegisterAttached(
                "IsValueHost",
                typeof(bool),
                typeof(ShellNumericInput),
                new PropertyMetadata(false, OnIsValueHostChanged));

        public static bool GetIsValueHost(DependencyObject obj)
        {
            return obj != null && obj.GetValue(IsValueHostProperty) is bool value && value;
        }

        public static void SetIsValueHost(DependencyObject obj, bool value)
        {
            if (obj != null)
                obj.SetValue(IsValueHostProperty, value);
        }

        /// <summary>
        /// 一次性注册类级 TextBox 处理器；重复调用无效果，不按控件实例持有引用。
        /// </summary>
        public static void EnsureInitialized()
        {
            if (Interlocked.CompareExchange(ref sInitialized, 1, 0) != 0)
                return;

            EventManager.RegisterClassHandler(
                typeof(TextBox),
                UIElement.PreviewMouseDownEvent,
                sTextBoxPreviewMouseDownHandler);
            EventManager.RegisterClassHandler(
                typeof(TextBox),
                UIElement.GotKeyboardFocusEvent,
                sTextBoxGotKeyboardFocusHandler);
        }

        /// <summary>
        /// 由 CTANDouble 绑定方法调用的初始化入口：注册类级处理器并显式标记该 TextBox。
        /// 通过复制 Binding 得到的 Shell 参数卡片 TextBox 则由 Binding.Source/Target 类型识别，
        /// 无需修改视图层。
        /// </summary>
        public static void EnsureNumericTextBox(TextBox? textBox)
        {
            EnsureInitialized();
            if (textBox != null)
                SetEnabled(textBox, true);
        }

        private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is bool enabled && enabled)
                EnsureInitialized();
        }

        private static void OnIsValueHostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Border border)
                return;

            bool enabled = e.NewValue is bool value && value;
            if (enabled)
            {
                EnsureInitialized();
                if (sValueHosts.TryGetValue(border, out _))
                    return;
                sValueHosts.Add(border, new object());
                border.PreviewMouseDown += sValueHostPreviewMouseDownHandler;
            }
            else if (sValueHosts.TryGetValue(border, out _))
            {
                border.PreviewMouseDown -= sValueHostPreviewMouseDownHandler;
                sValueHosts.Remove(border);
            }
        }

        private static void OnTextBoxPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled || sender is not TextBox textBox || e.ChangedButton != MouseButton.Left)
                return;
            if (!IsNumericEditableTextBox(textBox))
                return;
            if (ShouldBlockPointerSelectAll(Mouse.RightButton, Mouse.MiddleButton, Keyboard.Modifiers))
                return;
            if (textBox.IsKeyboardFocused || textBox.IsKeyboardFocusWithin)
                return;

            // 仅拦截首次进入该数值框的这一下按下，避免 TextEditor 默认 caret 定位覆盖全选；
            // 之后已聚焦的点击不再拦截，保留 caret/拖选/双击/右键等原生行为。
            e.Handled = true;
            FocusAndSelectAll(textBox);
        }

        private static void OnTextBoxGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (e.Handled || sSuppressKeyboardSelect)
                return;
            if (sender is not TextBox textBox)
                return;
            if (!ReferenceEquals(e.NewFocus, textBox))
                return;
            if (!IsNumericEditableTextBox(textBox))
                return;
            if (!ShouldSelectAllOnKeyboardFocus(
                    Mouse.LeftButton,
                    Mouse.RightButton,
                    Mouse.MiddleButton,
                    Keyboard.Modifiers))
                return;
            if (IsMenuFocusOrigin(e.OldFocus as DependencyObject))
                return;

            // Tab/Shift+Tab、程序化焦点或普通左键进入路径同步全选，不排队 Dispatcher；
            // 右键/中键、修饰键点击及右键菜单关闭返回焦点时保留原生选区语义。
            textBox.SelectAll();
        }

        private static void OnValueHostPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled || sender is not Border border || e.ChangedButton != MouseButton.Left)
                return;
            if (ShouldBlockPointerSelectAll(Mouse.RightButton, Mouse.MiddleButton, Keyboard.Modifiers))
                return;
            if (e.OriginalSource is not DependencyObject source)
                return;

            // 下拉框、帮助按钮等交互元素保留原语义，不劫持。
            if (IsWithin<ComboBox>(source) || IsWithin<ButtonBase>(source))
                return;

            TextBox? target = FindSoleNumericTextBox(border);
            if (target == null)
                return;

            // 点中数值框本体及其内部模板时交给 TextBox 类处理器/原生逻辑。
            if (IsDescendantOrSelf(source, target))
                return;
            if (target.IsKeyboardFocused || target.IsKeyboardFocusWithin)
                return;

            e.Handled = true;
            FocusAndSelectAll(target);
        }

        private static void FocusAndSelectAll(TextBox textBox)
        {
            bool previous = sSuppressKeyboardSelect;
            sSuppressKeyboardSelect = true;
            try
            {
                textBox.Focus();
            }
            finally
            {
                sSuppressKeyboardSelect = previous;
            }
            textBox.SelectAll();
        }

        internal static bool ShouldBlockPointerSelectAll(
            MouseButtonState rightButton,
            MouseButtonState middleButton,
            ModifierKeys modifiers)
        {
            if (rightButton == MouseButtonState.Pressed || middleButton == MouseButtonState.Pressed)
                return true;
            return HasClickModifiers(modifiers);
        }

        internal static bool ShouldSelectAllOnKeyboardFocus(
            MouseButtonState leftButton,
            MouseButtonState rightButton,
            MouseButtonState middleButton,
            ModifierKeys modifiers)
        {
            if (rightButton == MouseButtonState.Pressed || middleButton == MouseButtonState.Pressed)
                return false;
            if (leftButton == MouseButtonState.Pressed && HasClickModifiers(modifiers))
                return false;
            return true;
        }

        private static bool HasClickModifiers(ModifierKeys modifiers)
        {
            return (modifiers & (ModifierKeys.Shift | ModifierKeys.Control | ModifierKeys.Alt)) != 0;
        }

        private static bool IsMenuFocusOrigin(DependencyObject? oldFocus)
        {
            if (oldFocus == null)
                return false;
            if (oldFocus is MenuItem || oldFocus is MenuBase)
                return true;
            return IsWithin<MenuItem>(oldFocus) || IsWithin<MenuBase>(oldFocus);
        }

        private static bool IsNumericEditableTextBox(TextBox? textBox)
        {
            if (textBox == null)
                return false;
            if (textBox.IsReadOnly || !textBox.IsEnabled)
                return false;
            if (GetEnabled(textBox))
                return true;

            BindingExpression? expression = BindingOperations.GetBindingExpression(textBox, TextBox.TextProperty);
            Binding? binding = expression?.ParentBinding ?? BindingOperations.GetBinding(textBox, TextBox.TextProperty);
            if (binding == null)
                return false;
            if (binding.Source is CTANDouble)
                return true;

            string? path = binding.Path?.Path;
            object? dataItem = expression?.DataItem;
            if (dataItem != null && TryResolveNumericPath(dataItem.GetType(), path))
                return true;
            if (binding.Source != null && TryResolveNumericPath(binding.Source.GetType(), path))
                return true;

            bool usesDataContext = binding.Source == null
                && binding.RelativeSource == null
                && string.IsNullOrEmpty(binding.ElementName);
            return usesDataContext
                && dataItem == null
                && textBox.DataContext != null
                && TryResolveNumericPath(textBox.DataContext.GetType(), path);
        }

        private static bool TryResolveNumericPath(Type? sourceType, string? path)
        {
            if (sourceType == null)
                return false;
            if (string.IsNullOrWhiteSpace(path) || path == ".")
                return IsNumericType(sourceType);

            Type current = sourceType;
            int index = 0;
            while (index < path.Length)
            {
                while (index < path.Length && path[index] == '.')
                    index++;
                if (index >= path.Length)
                    break;

                int start = index;
                int bracketDepth = 0;
                int parenDepth = 0;
                while (index < path.Length)
                {
                    char c = path[index];
                    if (c == '[')
                        bracketDepth++;
                    else if (c == ']')
                        bracketDepth--;
                    else if (c == '(')
                        parenDepth++;
                    else if (c == ')')
                        parenDepth--;
                    else if (c == '.' && bracketDepth == 0 && parenDepth == 0)
                        break;
                    index++;
                }

                string segment = path.Substring(start, index - start).Trim();
                Type? next = ResolvePathSegment(current, segment);
                if (next == null)
                    return false;
                current = next;
                if (index < path.Length && path[index] == '.')
                    index++;
            }
            return IsNumericType(current);
        }

        private static Type? ResolvePathSegment(Type current, string segment)
        {
            if (segment.Length == 0)
                return null;
            if (segment[0] == '[' && segment[segment.Length - 1] == ']')
                return TryGetIndexerValueType(current);
            if (segment.IndexOf('(') >= 0 || segment.IndexOf(')') >= 0 || segment.IndexOf(',') >= 0)
                return null;

            PropertyInfo? property = current.GetProperty(
                segment,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            return property?.PropertyType;
        }

        private static Type? TryGetIndexerValueType(Type type)
        {
            if (type.IsGenericType)
            {
                Type definition = type.GetGenericTypeDefinition();
                if (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
                    return type.GetGenericArguments()[1];
                if (definition == typeof(IList<>))
                    return type.GetGenericArguments()[0];
            }

            foreach (Type contract in type.GetInterfaces())
            {
                if (!contract.IsGenericType)
                    continue;
                Type definition = contract.GetGenericTypeDefinition();
                if (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
                    return contract.GetGenericArguments()[1];
                if (definition == typeof(IList<>))
                    return contract.GetGenericArguments()[0];
            }

            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length > 0)
                    return property.PropertyType;
            }
            return null;
        }

        private static bool IsNumericType(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type.IsEnum)
                return false;
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.Byte:
                case TypeCode.SByte:
                case TypeCode.Int16:
                case TypeCode.UInt16:
                case TypeCode.Int32:
                case TypeCode.UInt32:
                case TypeCode.Int64:
                case TypeCode.UInt64:
                case TypeCode.Single:
                case TypeCode.Double:
                case TypeCode.Decimal:
                    return true;
                default:
                    return false;
            }
        }

        private static TextBox? FindSoleNumericTextBox(Border host)
        {
            TextBox? single = null;
            int count = 0;
            bool hasComboBox = false;
            CollectInputs(host, ref single, ref count, ref hasComboBox);
            if (hasComboBox || count != 1 || single == null)
                return null;
            return IsNumericEditableTextBox(single) ? single : null;
        }

        private static void CollectInputs(
            DependencyObject node,
            ref TextBox? single,
            ref int count,
            ref bool hasComboBox)
        {
            if (node is ComboBox)
            {
                hasComboBox = true;
                return;
            }
            if (node is TextBox textBox)
            {
                count++;
                if (count == 1)
                    single = textBox;
                return;
            }

            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject dependencyObject)
                    CollectInputs(dependencyObject, ref single, ref count, ref hasComboBox);
            }
        }

        private static bool IsWithin<T>(DependencyObject node) where T : DependencyObject
        {
            DependencyObject? current = node;
            while (current != null)
            {
                if (current is T)
                    return true;
                current = GetParent(current);
            }
            return false;
        }

        private static bool IsDescendantOrSelf(DependencyObject node, DependencyObject ancestor)
        {
            DependencyObject? current = node;
            while (current != null)
            {
                if (ReferenceEquals(current, ancestor))
                    return true;
                current = GetParent(current);
            }
            return false;
        }

        private static DependencyObject? GetParent(DependencyObject node)
        {
            DependencyObject? visualParent = node is System.Windows.Media.Visual
                ? System.Windows.Media.VisualTreeHelper.GetParent(node)
                : null;
            return visualParent ?? LogicalTreeHelper.GetParent(node);
        }
    }
}
