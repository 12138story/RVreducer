using System.Windows;
using System.Windows.Input;

namespace RVReducerDesignApp
{
    /// <summary>Show command/navigation focus cues for keyboard use, not pointer clicks.
    /// The inherited value reaches template children and stays scoped to each window.</summary>
    public static class ShellFocusCue
    {
        public static readonly DependencyProperty IsKeyboardNavigationProperty = DependencyProperty.RegisterAttached(
            "IsKeyboardNavigation", typeof(bool), typeof(ShellFocusCue),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits,
                (element, _) => ShellControlMotion.RefreshFocusCue(element)));

        public static bool GetIsKeyboardNavigation(DependencyObject element) => (bool)element.GetValue(IsKeyboardNavigationProperty);
        public static void SetIsKeyboardNavigation(DependencyObject element, bool value) => element.SetValue(IsKeyboardNavigationProperty, value);

        private static bool sInitialized;
        internal static void Initialize()
        {
            if (sInitialized) return;
            sInitialized = true;
            // Preview events run before focus moves. Listen to handled events too,
            // without consuming input or removing keyboard focus from the control.
            EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent,
                new KeyEventHandler((sender, args) =>
                {
                    if (args.Key is Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down
                        or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.F6)
                        SetIsKeyboardNavigation((Window)sender, true);
                }), true);
            EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseDownEvent,
                new MouseButtonEventHandler((sender, _) => SetIsKeyboardNavigation((Window)sender, false)), true);
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewTouchDownEvent,
                new System.EventHandler<TouchEventArgs>((sender, _) => SetIsKeyboardNavigation((Window)sender!, false)), true);
            EventManager.RegisterClassHandler(typeof(Window), Stylus.PreviewStylusDownEvent,
                new StylusDownEventHandler((sender, _) => SetIsKeyboardNavigation((Window)sender, false)), true);
        }
    }
}
