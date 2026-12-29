using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace RVReducerDesignApp
{
    /// <summary>
    /// V3b 控件轻反馈与齿轮参数 Expander 动效：
    /// 通过具名样式上的附加属性挂接，所有动画均受 ShellMotion.IsEnabled 门控；
    /// 不修改共享冻结画刷，仅动画每个控件模板内的独立叠层/箭头/高度/透明度，结束时清理时钟。
    /// </summary>
    public static class ShellControlMotion
    {
        public const int HoverMs = 150;
        public const int PressMs = 120;
        public const int FocusMs = 150;
        public const int PrimaryHoverMs = 180;
        public const int ExpanderArrowMs = 190;
        public const int ExpanderContentMs = 200;
        public const int BorderFeedbackMs = 150;

        public static readonly DependencyProperty FeedbackProperty =
            DependencyProperty.RegisterAttached(
                "Feedback",
                typeof(bool),
                typeof(ShellControlMotion),
                new PropertyMetadata(false, OnFeedbackChanged));

        public static bool GetFeedback(DependencyObject obj)
        {
            return (bool)obj.GetValue(FeedbackProperty);
        }

        public static void SetFeedback(DependencyObject obj, bool value)
        {
            obj.SetValue(FeedbackProperty, value);
        }

        private static readonly Dictionary<FrameworkElement, ControlFeedbackState> sControls = new();
        private static readonly Dictionary<Border, BorderFeedbackState> sBorders = new();
        private static readonly Dictionary<Expander, ExpanderFeedbackState> sExpanders = new();
        private static readonly Dictionary<DependencyObject, Dictionary<DependencyProperty, int>> sAnimationVersions = new();
        private static readonly DependencyPropertyDescriptor sExpanderIsExpandedDescriptor =
            DependencyPropertyDescriptor.FromProperty(Expander.IsExpandedProperty, typeof(Expander))!;
        private static int sNextAnimationId;

        private static void OnFeedbackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement element)
                return;
            bool enabled = e.NewValue is bool b && b;
            if (enabled)
            {
                element.Loaded -= Element_Loaded;
                element.Unloaded -= Element_Unloaded;
                element.Loaded += Element_Loaded;
                element.Unloaded += Element_Unloaded;
                if (element.IsLoaded)
                    AttachElement(element);
            }
            else
            {
                element.Loaded -= Element_Loaded;
                element.Unloaded -= Element_Unloaded;
                DetachElement(element);
            }
        }

        private static void Element_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element)
                AttachElement(element);
        }

        private static void Element_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element)
                DetachElement(element);
        }

        private static void AttachElement(FrameworkElement element)
        {
            if (element is Expander expander)
            {
                AttachExpander(expander);
                return;
            }
            if (element is Border border)
            {
                AttachBorder(border);
                return;
            }
            if (element is Control control)
                AttachControl(control);
        }

        private static void DetachElement(FrameworkElement element)
        {
            if (element is Expander expander)
            {
                if (sExpanders.TryGetValue(expander, out ExpanderFeedbackState? es))
                {
                    DetachExpander(es);
                    sExpanders.Remove(expander);
                }
                return;
            }
            if (element is Border border)
            {
                if (sBorders.TryGetValue(border, out BorderFeedbackState? bs))
                {
                    DetachBorder(bs);
                    sBorders.Remove(border);
                }
                return;
            }
            if (element is Control control && sControls.TryGetValue(control, out ControlFeedbackState? cs))
            {
                DetachControl(cs);
                sControls.Remove(control);
            }
        }

        // ======================= 控件叠层反馈（按钮 / 页签 / 对象 chip / 问号） =======================

        private sealed class ControlFeedbackState
        {
            public Control Control = null!;
            public Border? HoverOverlay;
            public Border? PressOverlay;
            public Border? FocusRing;
            public FrameworkElement? ShadowHost;
            public TranslateTransform? RootTranslate;
            public bool IsPrimary;
            public bool Hover;
            public bool Pressed;
        }

        private static void AttachControl(Control control)
        {
            if (sControls.ContainsKey(control))
                return;
            control.ApplyTemplate();
            var state = new ControlFeedbackState { Control = control };
            FrameworkTemplate? template = control.Template;
            if (template != null)
            {
                state.HoverOverlay = template.FindName("MotionHoverOverlay", control) as Border;
                state.PressOverlay = template.FindName("MotionPressOverlay", control) as Border;
                state.FocusRing = template.FindName("FocusRing", control) as Border;
                if (IsPrimaryButton(control))
                {
                    state.IsPrimary = true;
                    if (template.FindName("MotionRoot", control) is FrameworkElement root)
                        state.RootTranslate = EnsureMutableTranslateTransform(root);
                    state.ShadowHost = template.FindName("MotionShadowHost", control) as FrameworkElement;
                }
            }

            if (state.HoverOverlay != null)
            {
                CancelUIElementAnimation(state.HoverOverlay, UIElement.OpacityProperty);
                state.HoverOverlay.Opacity = 0;
            }
            if (state.PressOverlay != null)
            {
                CancelUIElementAnimation(state.PressOverlay, UIElement.OpacityProperty);
                state.PressOverlay.Opacity = 0;
            }
            if (state.FocusRing != null)
            {
                CancelUIElementAnimation(state.FocusRing, UIElement.OpacityProperty);
                state.FocusRing.Opacity = ShellMotion.IsEnabled ? 0 : 1;
            }
            if (state.RootTranslate != null)
            {
                CancelAnimatableAnimation(state.RootTranslate, TranslateTransform.YProperty);
                SetAnimatableDouble(state.RootTranslate, TranslateTransform.YProperty, 0);
            }
            if (state.ShadowHost != null)
            {
                CancelUIElementAnimation(state.ShadowHost, UIElement.OpacityProperty);
                state.ShadowHost.Opacity = 0;
            }

            sControls[control] = state;
            control.MouseEnter += OnControlMouseEnter;
            control.MouseLeave += OnControlMouseLeave;
            control.PreviewMouseDown += OnControlPreviewMouseDown;
            control.PreviewMouseUp += OnControlPreviewMouseUp;
            control.LostMouseCapture += OnControlLostMouseCapture;
            control.IsKeyboardFocusWithinChanged += OnControlFocusWithinChanged;
            control.IsEnabledChanged += OnControlEnabledChanged;
            if (control.IsKeyboardFocusWithin)
                UpdateControlFocus(state);
        }

        private static void DetachControl(ControlFeedbackState state)
        {
            Control control = state.Control;
            control.MouseEnter -= OnControlMouseEnter;
            control.MouseLeave -= OnControlMouseLeave;
            control.PreviewMouseDown -= OnControlPreviewMouseDown;
            control.PreviewMouseUp -= OnControlPreviewMouseUp;
            control.LostMouseCapture -= OnControlLostMouseCapture;
            control.IsKeyboardFocusWithinChanged -= OnControlFocusWithinChanged;
            control.IsEnabledChanged -= OnControlEnabledChanged;
            if (state.HoverOverlay != null)
            {
                CancelUIElementAnimation(state.HoverOverlay, UIElement.OpacityProperty);
                state.HoverOverlay.Opacity = 0;
            }
            if (state.PressOverlay != null)
            {
                CancelUIElementAnimation(state.PressOverlay, UIElement.OpacityProperty);
                state.PressOverlay.Opacity = 0;
            }
            if (state.FocusRing != null)
            {
                CancelUIElementAnimation(state.FocusRing, UIElement.OpacityProperty);
                state.FocusRing.Opacity = 1;
            }
            if (state.RootTranslate != null)
            {
                CancelAnimatableAnimation(state.RootTranslate, TranslateTransform.YProperty);
                SetAnimatableDouble(state.RootTranslate, TranslateTransform.YProperty, 0);
            }
            if (state.ShadowHost != null)
            {
                CancelUIElementAnimation(state.ShadowHost, UIElement.OpacityProperty);
                state.ShadowHost.Opacity = 0;
            }
        }

        private static bool IsPrimaryButton(Control control)
        {
            if (control is not Button)
                return false;
            if (Application.Current?.TryFindResource("ShellPrimaryButtonStyle") is Style primaryStyle)
                return ReferenceEquals(control.Style, primaryStyle);
            return false;
        }

        private static void OnControlMouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is Control control && sControls.TryGetValue(control, out ControlFeedbackState? state))
            {
                state.Hover = control.IsEnabled;
                UpdateControlState(state);
            }
        }

        private static void OnControlMouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is Control control && sControls.TryGetValue(control, out ControlFeedbackState? state))
            {
                state.Hover = false;
                state.Pressed = false;
                UpdateControlState(state);
            }
        }

        private static void OnControlPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            if (sender is Control control && control.IsEnabled
                && sControls.TryGetValue(control, out ControlFeedbackState? state))
            {
                state.Pressed = true;
                state.Hover = true;
                UpdateControlState(state);
            }
        }

        private static void OnControlPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            if (sender is Control control && sControls.TryGetValue(control, out ControlFeedbackState? state))
            {
                state.Pressed = false;
                state.Hover = control.IsEnabled && control.IsMouseOver;
                UpdateControlState(state);
            }
        }

        private static void OnControlLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (sender is Control control && sControls.TryGetValue(control, out ControlFeedbackState? state))
            {
                state.Pressed = false;
                state.Hover = control.IsEnabled && control.IsMouseOver;
                UpdateControlState(state);
            }
        }

        private static void OnControlFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Control control && sControls.TryGetValue(control, out ControlFeedbackState? state))
                UpdateControlFocus(state);
        }

        private static void OnControlEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Control control && sControls.TryGetValue(control, out ControlFeedbackState? state))
            {
                if (!control.IsEnabled)
                {
                    state.Hover = false;
                    state.Pressed = false;
                }
                UpdateControlState(state);
                UpdateControlFocus(state);
            }
        }

        private static void UpdateControlState(ControlFeedbackState state)
        {
            bool enabled = state.Control.IsEnabled;
            double hoverTarget = enabled && state.Hover ? 1.0 : 0.0;
            double pressTarget = enabled && state.Pressed ? 1.0 : 0.0;
            AnimateOpacity(state.HoverOverlay, hoverTarget, HoverMs);
            AnimateOpacity(state.PressOverlay, pressTarget, PressMs);
            if (state.IsPrimary)
                UpdatePrimaryElevation(state);
        }

        internal static void RefreshFocusCue(DependencyObject element)
        {
            if (element is FrameworkElement control && sControls.TryGetValue(control, out var state))
                UpdateControlFocus(state);
        }

        private static void UpdateControlFocus(ControlFeedbackState state)
        {
            if (state.FocusRing == null)
                return;
            if (!ShellMotion.IsEnabled)
            {
                CancelUIElementAnimation(state.FocusRing, UIElement.OpacityProperty);
                state.FocusRing.Opacity = 1;
                return;
            }
            bool focused = state.Control.IsKeyboardFocusWithin && ShellFocusCue.GetIsKeyboardNavigation(state.Control);
            double target = focused ? 1.0 : 0.0;
            double from = focused ? 0.0 : state.FocusRing.Opacity;
            if (double.IsNaN(from) || double.IsInfinity(from))
                from = focused ? 0.0 : 1.0;
            AnimateUIElementDouble(state.FocusRing, UIElement.OpacityProperty, from, target, FocusMs, null);
        }

        private static void UpdatePrimaryElevation(ControlFeedbackState state)
        {
            bool enabled = state.Control.IsEnabled;
            bool activeHover = enabled && state.Hover;
            double targetY = activeHover ? (state.Pressed ? 0.0 : -1.0) : 0.0;
            double shadowTarget = activeHover && !state.Pressed ? 0.55 : 0.0;
            int duration = state.Pressed ? PressMs : (activeHover ? PrimaryHoverMs : HoverMs);
            if (state.RootTranslate != null)
            {
                double from = state.RootTranslate.Y;
                if (double.IsNaN(from))
                    from = 0;
                AnimateAnimatableDouble(state.RootTranslate, TranslateTransform.YProperty, from, targetY, duration, null);
            }
            AnimateOpacity(state.ShadowHost, shadowTarget, duration);
        }

        // ======================= 值框边框 Adorner 反馈 =======================

        private sealed class BorderFeedbackState
        {
            public Border Border = null!;
            public string HoverBrushKey = "ShellLineStrongBrush";
            public string FocusBrushKey = "ShellFocusBrush";
            public string ActiveBrushKey = string.Empty;
            public BorderFeedbackAdorner? Adorner;
            public AdornerLayer? Layer;
            public bool Hover;
            public bool Focused;
            public bool Pressed;
        }

        private sealed class BorderFeedbackAdorner : Adorner
        {
            private readonly Border mOverlay;

            public BorderFeedbackAdorner(UIElement adornedElement) : base(adornedElement)
            {
                IsHitTestVisible = false;
                mOverlay = new Border
                {
                    IsHitTestVisible = false,
                    SnapsToDevicePixels = true,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(6),
                    Opacity = 0
                };
                AddVisualChild(mOverlay);
                AddLogicalChild(mOverlay);
            }

            public Border Overlay => mOverlay;

            protected override int VisualChildrenCount => 1;

            protected override Visual GetVisualChild(int index)
            {
                return mOverlay;
            }

            protected override Size MeasureOverride(Size constraint)
            {
                Size size = AdornedElement.RenderSize;
                mOverlay.Measure(size);
                return size;
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                mOverlay.Arrange(new Rect(finalSize));
                return finalSize;
            }
        }

        private static void AttachBorder(Border border)
        {
            if (sBorders.ContainsKey(border))
                return;
            var state = new BorderFeedbackState { Border = border };
            ResolveBorderBrushKeys(border, out string hoverKey, out string focusKey);
            state.HoverBrushKey = hoverKey;
            state.FocusBrushKey = focusKey;
            sBorders[border] = state;

            border.MouseEnter += OnBorderMouseEnter;
            border.MouseLeave += OnBorderMouseLeave;
            border.PreviewMouseDown += OnBorderPreviewMouseDown;
            border.PreviewMouseUp += OnBorderPreviewMouseUp;
            border.LostMouseCapture += OnBorderLostMouseCapture;
            border.IsKeyboardFocusWithinChanged += OnBorderFocusWithinChanged;
            border.IsEnabledChanged += OnBorderEnabledChanged;
            EnsureBorderAdorner(state);
            if (border.IsKeyboardFocusWithin)
            {
                state.Focused = true;
                UpdateBorderState(state);
            }
        }

        private static void DetachBorder(BorderFeedbackState state)
        {
            Border border = state.Border;
            border.MouseEnter -= OnBorderMouseEnter;
            border.MouseLeave -= OnBorderMouseLeave;
            border.PreviewMouseDown -= OnBorderPreviewMouseDown;
            border.PreviewMouseUp -= OnBorderPreviewMouseUp;
            border.LostMouseCapture -= OnBorderLostMouseCapture;
            border.IsKeyboardFocusWithinChanged -= OnBorderFocusWithinChanged;
            border.IsEnabledChanged -= OnBorderEnabledChanged;
            if (state.Adorner != null)
            {
                CancelUIElementAnimation(state.Adorner.Overlay, UIElement.OpacityProperty);
                state.Adorner.Overlay.Opacity = 0;
                try
                {
                    state.Layer?.Remove(state.Adorner);
                }
                catch
                {
                    // 卸载时 AdornerLayer 可能已移除，忽略。
                }
                state.Adorner = null;
                state.Layer = null;
            }
        }

        private static void ResolveBorderBrushKeys(Border border, out string hoverKey, out string focusKey)
        {
            hoverKey = "ShellLineStrongBrush";
            focusKey = "ShellFocusBrush";
            Application? app = Application.Current;
            if (app == null)
                return;
            if (ReferenceEquals(border.Style, app.TryFindResource("ShellGearSunValueBoxStyle")))
            {
                hoverKey = "ShellGearSunInkBrush";
                focusKey = "ShellGearSunInkBrush";
            }
            else if (ReferenceEquals(border.Style, app.TryFindResource("ShellGearPlanetValueBoxStyle")))
            {
                hoverKey = "ShellGearPlanetInkBrush";
                focusKey = "ShellGearPlanetInkBrush";
            }
            else if (ReferenceEquals(border.Style, app.TryFindResource("ShellGearSharedValueBoxStyle")))
            {
                hoverKey = "ShellGearSharedInkBrush";
                focusKey = "ShellGearSharedInkBrush";
            }
        }

        private static void EnsureBorderAdorner(BorderFeedbackState state)
        {
            if (state.Adorner != null)
                return;
            AdornerLayer? layer = AdornerLayer.GetAdornerLayer(state.Border);
            if (layer == null)
                return;
            var adorner = new BorderFeedbackAdorner(state.Border);
            adorner.Overlay.CornerRadius = state.Border.CornerRadius;
            adorner.Overlay.SetResourceReference(Border.BorderBrushProperty, state.FocusBrushKey);
            state.ActiveBrushKey = state.FocusBrushKey;
            try
            {
                layer.Add(adorner);
                state.Adorner = adorner;
                state.Layer = layer;
            }
            catch
            {
                state.Adorner = null;
                state.Layer = null;
            }
        }

        private static void OnBorderMouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is Border border && sBorders.TryGetValue(border, out BorderFeedbackState? state))
            {
                if (!border.IsEnabled)
                    return;
                state.Hover = true;
                UpdateBorderState(state);
            }
        }

        private static void OnBorderMouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is Border border && sBorders.TryGetValue(border, out BorderFeedbackState? state))
            {
                state.Hover = false;
                state.Pressed = false;
                UpdateBorderState(state);
            }
        }

        private static void OnBorderPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            if (sender is Border border && border.IsEnabled
                && sBorders.TryGetValue(border, out BorderFeedbackState? state))
            {
                state.Pressed = true;
                state.Hover = true;
                UpdateBorderState(state);
            }
        }

        private static void OnBorderPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            if (sender is Border border && sBorders.TryGetValue(border, out BorderFeedbackState? state))
            {
                state.Pressed = false;
                state.Hover = border.IsEnabled && border.IsMouseOver;
                UpdateBorderState(state);
            }
        }

        private static void OnBorderLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (sender is Border border && sBorders.TryGetValue(border, out BorderFeedbackState? state))
            {
                state.Pressed = false;
                state.Hover = border.IsEnabled && border.IsMouseOver;
                UpdateBorderState(state);
            }
        }

        private static void OnBorderFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Border border && sBorders.TryGetValue(border, out BorderFeedbackState? state))
            {
                state.Focused = border.IsKeyboardFocusWithin;
                UpdateBorderState(state);
            }
        }

        private static void OnBorderEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Border border && sBorders.TryGetValue(border, out BorderFeedbackState? state))
            {
                if (!border.IsEnabled)
                {
                    state.Hover = false;
                    state.Pressed = false;
                }
                UpdateBorderState(state);
            }
        }

        private static void UpdateBorderState(BorderFeedbackState state)
        {
            EnsureBorderAdorner(state);
            if (state.Adorner == null)
                return;
            bool active = state.Border.IsEnabled && (state.Hover || state.Focused || state.Pressed);
            string brushKey = state.Focused || state.Pressed ? state.FocusBrushKey : state.HoverBrushKey;
            if (!string.Equals(brushKey, state.ActiveBrushKey, StringComparison.Ordinal))
            {
                state.Adorner.Overlay.SetResourceReference(Border.BorderBrushProperty, brushKey);
                state.ActiveBrushKey = brushKey;
            }
            state.Adorner.Overlay.CornerRadius = state.Border.CornerRadius;
            double target = active && ShellMotion.IsEnabled ? 1.0 : 0.0;
            double current = state.Adorner.Overlay.Opacity;
            AnimateUIElementDouble(state.Adorner.Overlay, UIElement.OpacityProperty, current, target, BorderFeedbackMs, null);
        }

        // ======================= 齿轮参数 Expander =======================

        private sealed class ExpanderFeedbackState
        {
            public Expander Expander = null!;
            public Border? ContentHost;
            public ContentPresenter? Presenter;
            public RotateTransform? ArrowRotate;
            public int Version;
        }

        private static void AttachExpander(Expander expander)
        {
            if (sExpanders.ContainsKey(expander))
                return;
            expander.ApplyTemplate();
            var state = new ExpanderFeedbackState { Expander = expander };
            FrameworkTemplate? template = expander.Template;
            if (template != null)
            {
                state.ContentHost = template.FindName("ExpandContentHost", expander) as Border;
                state.Presenter = template.FindName("ExpandContent", expander) as ContentPresenter;
                Path? arrow = null;
                if (template.FindName("HeaderSite", expander) is ToggleButton headerSite)
                {
                    // ArrowPath lives inside HeaderSite's own ToggleButton.ControlTemplate namescope.
                    headerSite.ApplyTemplate();
                    arrow = headerSite.Template?.FindName("ArrowPath", headerSite) as Path;
                }
                if (arrow == null)
                    arrow = template.FindName("ArrowPath", expander) as Path;
                if (arrow != null)
                    state.ArrowRotate = EnsureMutableRotateTransform(arrow);
            }
            sExpanders[expander] = state;
            sExpanderIsExpandedDescriptor.AddValueChanged(expander, OnExpanderIsExpandedChanged);
            ApplyExpanderStateImmediate(state);
        }

        private static void DetachExpander(ExpanderFeedbackState state)
        {
            sExpanderIsExpandedDescriptor.RemoveValueChanged(state.Expander, OnExpanderIsExpandedChanged);
            state.Version++;
            CancelExpanderAnimations(state);
        }

        private static void CancelExpanderAnimations(ExpanderFeedbackState state)
        {
            if (state.ContentHost != null)
            {
                CancelUIElementAnimation(state.ContentHost, FrameworkElement.HeightProperty);
                CancelUIElementAnimation(state.ContentHost, UIElement.OpacityProperty);
            }
            if (state.ArrowRotate != null)
                CancelAnimatableAnimation(state.ArrowRotate, RotateTransform.AngleProperty);
        }

        private static void ApplyExpanderStateImmediate(ExpanderFeedbackState state)
        {
            state.Version++;
            CancelExpanderAnimations(state);
            if (state.ArrowRotate != null)
                SetAnimatableDouble(state.ArrowRotate, RotateTransform.AngleProperty, state.Expander.IsExpanded ? 90 : 0);
            if (state.ContentHost == null)
                return;
            if (state.Expander.IsExpanded)
            {
                state.ContentHost.Visibility = Visibility.Visible;
                state.ContentHost.Height = double.NaN;
                state.ContentHost.Opacity = 1;
            }
            else
            {
                state.ContentHost.Height = 0;
                state.ContentHost.Opacity = 0;
                state.ContentHost.Visibility = Visibility.Collapsed;
            }
        }

        private static void OnExpanderIsExpandedChanged(object? sender, EventArgs e)
        {
            if (sender is Expander expander && sExpanders.TryGetValue(expander, out ExpanderFeedbackState? state))
                AnimateExpander(state, expander.IsExpanded);
        }

        private static void AnimateExpander(ExpanderFeedbackState state, bool expanded)
        {
            state.Version++;
            int version = state.Version;
            Border? host = state.ContentHost;
            ContentPresenter? presenter = state.Presenter;
            if (host == null || presenter == null)
                return;

            if (!ShellMotion.IsEnabled)
            {
                ApplyExpanderStateImmediate(state);
                return;
            }

            if (state.ArrowRotate != null)
            {
                double fromAngle = state.ArrowRotate.Angle;
                if (double.IsNaN(fromAngle))
                    fromAngle = expanded ? 0 : 90;
                AnimateAnimatableDouble(
                    state.ArrowRotate,
                    RotateTransform.AngleProperty,
                    fromAngle,
                    expanded ? 90.0 : 0.0,
                    ExpanderArrowMs,
                    null);
            }

            if (expanded)
            {
                double currentHeight = GetExpanderCurrentHeight(host);
                double currentOpacity = host.Opacity;
                if (double.IsNaN(currentOpacity))
                    currentOpacity = 0;
                host.Visibility = Visibility.Visible;
                double targetHeight = MeasureExpanderContentHeight(state.Expander, host, presenter);
                if (targetHeight <= 0.5)
                {
                    CancelUIElementAnimation(host, FrameworkElement.HeightProperty);
                    host.Height = double.NaN;
                    host.Opacity = 1;
                    return;
                }
                AnimateUIElementDouble(
                    host,
                    FrameworkElement.HeightProperty,
                    Math.Min(currentHeight, targetHeight),
                    targetHeight,
                    ExpanderContentMs,
                    () =>
                    {
                        if (version != state.Version || !state.Expander.IsExpanded)
                            return;
                        host.BeginAnimation(FrameworkElement.HeightProperty, null);
                        host.Height = double.NaN;
                        host.Opacity = 1;
                    });
                AnimateUIElementDouble(
                    host,
                    UIElement.OpacityProperty,
                    currentOpacity,
                    1.0,
                    ExpanderContentMs,
                    () =>
                    {
                        if (version != state.Version)
                            return;
                        host.Opacity = 1;
                    });
            }
            else
            {
                double currentHeight = GetExpanderCurrentHeight(host);
                double currentOpacity = host.Opacity;
                if (double.IsNaN(currentOpacity))
                    currentOpacity = 1;
                if (currentHeight <= 0.01 && host.Visibility != Visibility.Visible)
                {
                    CancelUIElementAnimation(host, FrameworkElement.HeightProperty);
                    CancelUIElementAnimation(host, UIElement.OpacityProperty);
                    host.Height = 0;
                    host.Opacity = 0;
                    host.Visibility = Visibility.Collapsed;
                    return;
                }
                AnimateUIElementDouble(
                    host,
                    FrameworkElement.HeightProperty,
                    currentHeight,
                    0.0,
                    ExpanderContentMs,
                    () =>
                    {
                        if (version != state.Version || state.Expander.IsExpanded)
                            return;
                        host.BeginAnimation(FrameworkElement.HeightProperty, null);
                        host.Height = 0;
                        host.Opacity = 0;
                        host.Visibility = Visibility.Collapsed;
                    });
                AnimateUIElementDouble(
                    host,
                    UIElement.OpacityProperty,
                    currentOpacity,
                    0.0,
                    ExpanderContentMs,
                    () =>
                    {
                        if (version != state.Version)
                            return;
                        host.Opacity = 0;
                    });
            }
        }

        private static double GetExpanderCurrentHeight(Border host)
        {
            if (host.Visibility != Visibility.Visible)
                return 0;
            if (host.ActualHeight > 0.5)
                return host.ActualHeight;
            object value = host.GetValue(FrameworkElement.HeightProperty);
            if (value is double d && !double.IsNaN(d) && !double.IsInfinity(d))
                return Math.Max(0, d);
            return 0;
        }

        private static double MeasureExpanderContentHeight(Expander expander, Border host, ContentPresenter presenter)
        {
            double width = host.ActualWidth;
            if (width <= 0)
                width = expander.ActualWidth;
            if (width > 0)
                presenter.Measure(new Size(width, double.PositiveInfinity));
            else
                presenter.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double height = presenter.DesiredSize.Height;
            if (height <= 0.5)
                height = presenter.ActualHeight;
            return Math.Max(0, height);
        }

        // ======================= 通用双精度动画（opacity / height / translate / angle） =======================

        private static void AnimateOpacity(UIElement? target, double to, int durationMs)
        {
            if (target == null)
                return;
            double from = target.Opacity;
            if (double.IsNaN(from) || double.IsInfinity(from))
                from = 0;
            AnimateUIElementDouble(target, UIElement.OpacityProperty, from, to, durationMs, null);
        }

        private static void AnimateUIElementDouble(
            UIElement target,
            DependencyProperty property,
            double from,
            double to,
            int durationMs,
            Action? completed)
        {
            if (!ShellMotion.IsEnabled || durationMs <= 0 || Math.Abs(from - to) < 0.001)
            {
                CancelUIElementAnimation(target, property);
                target.SetValue(property, to);
                completed?.Invoke();
                return;
            }
            int id = NextAnimationId(target, property);
            target.BeginAnimation(property, null);
            target.SetValue(property, to);
            DoubleAnimationUsingKeyFrames animation = ShellMotion.CreateEaseDoubleAnimation(from, to, durationMs);
            animation.Completed += (_, _) =>
            {
                if (!IsCurrentAnimation(target, property, id))
                    return;
                ClearAnimationVersion(target, property);
                target.BeginAnimation(property, null);
                target.SetValue(property, to);
                completed?.Invoke();
            };
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private static void CancelUIElementAnimation(UIElement target, DependencyProperty property)
        {
            ClearAnimationVersion(target, property);
            target.BeginAnimation(property, null);
        }

        private static void AnimateAnimatableDouble(
            Animatable target,
            DependencyProperty property,
            double from,
            double to,
            int durationMs,
            Action? completed)
        {
            if (target.IsFrozen)
            {
                ClearAnimationVersion(target, property);
                completed?.Invoke();
                return;
            }
            if (!ShellMotion.IsEnabled || durationMs <= 0 || Math.Abs(from - to) < 0.001)
            {
                CancelAnimatableAnimation(target, property);
                SetAnimatableDouble(target, property, to);
                completed?.Invoke();
                return;
            }
            int id = NextAnimationId(target, property);
            target.BeginAnimation(property, null);
            SetAnimatableDouble(target, property, to);
            DoubleAnimationUsingKeyFrames animation = ShellMotion.CreateEaseDoubleAnimation(from, to, durationMs);
            animation.Completed += (_, _) =>
            {
                if (!IsCurrentAnimation(target, property, id))
                    return;
                ClearAnimationVersion(target, property);
                if (!target.IsFrozen)
                {
                    target.BeginAnimation(property, null);
                    SetAnimatableDouble(target, property, to);
                }
                completed?.Invoke();
            };
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private static void CancelAnimatableAnimation(Animatable target, DependencyProperty property)
        {
            ClearAnimationVersion(target, property);
            if (!target.IsFrozen)
                target.BeginAnimation(property, null);
        }

        private static void SetAnimatableDouble(Animatable target, DependencyProperty property, double value)
        {
            if (!target.IsFrozen)
                target.SetValue(property, value);
        }

        /// <summary>
        /// 模板中的 Freezable（TranslateTransform/RotateTransform）在模板密封后可能被冻结；
        /// 挂接时为每个控件克隆一份独立可变 transform 并赋回拥有它的元素，保留原 X/Y/Angle/Center 基准与结构。
        /// </summary>
        private static TranslateTransform? EnsureMutableTranslateTransform(FrameworkElement element)
        {
            Transform? original = element.RenderTransform;
            if (original is TranslateTransform existing && !existing.IsFrozen)
                return existing;
            if (original is TranslateTransform frozen)
            {
                var clone = new TranslateTransform(frozen.X, frozen.Y);
                element.RenderTransform = clone;
                return clone;
            }
            var translate = new TranslateTransform();
            if (original != null && !original.Value.IsIdentity)
            {
                var group = new TransformGroup();
                if (original.CloneCurrentValue() is Transform copy)
                    group.Children.Add(copy);
                group.Children.Add(translate);
                element.RenderTransform = group;
            }
            else
            {
                element.RenderTransform = translate;
            }
            return translate;
        }

        private static RotateTransform? EnsureMutableRotateTransform(FrameworkElement element)
        {
            Transform? original = element.RenderTransform;
            if (original is RotateTransform existing && !existing.IsFrozen)
                return existing;
            if (original is RotateTransform frozen)
            {
                var clone = new RotateTransform(frozen.Angle, frozen.CenterX, frozen.CenterY);
                element.RenderTransform = clone;
                return clone;
            }
            if (original == null)
            {
                var rotate = new RotateTransform(0);
                element.RenderTransform = rotate;
                return rotate;
            }
            var groupTransform = new TransformGroup();
            if (!original.Value.IsIdentity && original.CloneCurrentValue() is Transform copy)
                groupTransform.Children.Add(copy);
            var groupRotate = new RotateTransform(0);
            groupTransform.Children.Add(groupRotate);
            element.RenderTransform = groupTransform;
            return groupRotate;
        }

        private static int NextAnimationId(DependencyObject target, DependencyProperty property)
        {
            int id = ++sNextAnimationId;
            if (!sAnimationVersions.TryGetValue(target, out Dictionary<DependencyProperty, int>? map))
            {
                map = new Dictionary<DependencyProperty, int>();
                sAnimationVersions[target] = map;
            }
            map[property] = id;
            return id;
        }

        private static bool IsCurrentAnimation(DependencyObject target, DependencyProperty property, int id)
        {
            return sAnimationVersions.TryGetValue(target, out Dictionary<DependencyProperty, int>? map)
                && map.TryGetValue(property, out int current)
                && current == id;
        }

        private static void ClearAnimationVersion(DependencyObject target, DependencyProperty property)
        {
            if (!sAnimationVersions.TryGetValue(target, out Dictionary<DependencyProperty, int>? map))
                return;
            map.Remove(property);
            if (map.Count == 0)
                sAnimationVersions.Remove(target);
        }

        // ======================= 偏好关闭 / 窗口关闭清理 =======================

        /// <summary>动效关闭时立即把全部控件/Expander 恢复到对应最终状态并清理所有时钟。</summary>
        public static void CompleteAllImmediately()
        {
            foreach (ControlFeedbackState state in new List<ControlFeedbackState>(sControls.Values))
            {
                bool enabled = state.Control.IsEnabled;
                if (state.HoverOverlay != null)
                {
                    CancelUIElementAnimation(state.HoverOverlay, UIElement.OpacityProperty);
                    state.HoverOverlay.Opacity = enabled && state.Hover ? 1 : 0;
                }
                if (state.PressOverlay != null)
                {
                    CancelUIElementAnimation(state.PressOverlay, UIElement.OpacityProperty);
                    state.PressOverlay.Opacity = enabled && state.Pressed ? 1 : 0;
                }
                if (state.FocusRing != null)
                {
                    CancelUIElementAnimation(state.FocusRing, UIElement.OpacityProperty);
                    state.FocusRing.Opacity = 1;
                }
                if (state.IsPrimary)
                {
                    bool activeHover = enabled && state.Hover;
                    if (state.RootTranslate != null)
                    {
                        CancelAnimatableAnimation(state.RootTranslate, TranslateTransform.YProperty);
                        SetAnimatableDouble(
                            state.RootTranslate,
                            TranslateTransform.YProperty,
                            activeHover ? (state.Pressed ? 0 : -1) : 0);
                    }
                    if (state.ShadowHost != null)
                    {
                        CancelUIElementAnimation(state.ShadowHost, UIElement.OpacityProperty);
                        state.ShadowHost.Opacity = activeHover && !state.Pressed ? 0.55 : 0;
                    }
                }
            }
            foreach (BorderFeedbackState state in new List<BorderFeedbackState>(sBorders.Values))
            {
                if (state.Adorner == null)
                    continue;
                CancelUIElementAnimation(state.Adorner.Overlay, UIElement.OpacityProperty);
                state.Adorner.Overlay.Opacity = 0;
            }
            foreach (ExpanderFeedbackState state in new List<ExpanderFeedbackState>(sExpanders.Values))
                ApplyExpanderStateImmediate(state);
        }

        /// <summary>窗口关闭时解绑事件、移除 Adorner、清理全部动画与计时引用。</summary>
        public static void Uninstall()
        {
            foreach (ControlFeedbackState state in new List<ControlFeedbackState>(sControls.Values))
            {
                state.Control.Loaded -= Element_Loaded;
                state.Control.Unloaded -= Element_Unloaded;
                DetachControl(state);
            }
            sControls.Clear();
            foreach (BorderFeedbackState state in new List<BorderFeedbackState>(sBorders.Values))
            {
                state.Border.Loaded -= Element_Loaded;
                state.Border.Unloaded -= Element_Unloaded;
                DetachBorder(state);
            }
            sBorders.Clear();
            foreach (ExpanderFeedbackState state in new List<ExpanderFeedbackState>(sExpanders.Values))
            {
                state.Expander.Loaded -= Element_Loaded;
                state.Expander.Unloaded -= Element_Unloaded;
                state.Version++;
                DetachExpander(state);
            }
            sExpanders.Clear();
            sAnimationVersions.Clear();
        }
    }
}
