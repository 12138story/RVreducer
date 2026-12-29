using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// M3-G3d：轴图组件删除确认对话框。
    /// 纯 C# 构建、随主题/字号动态资源切换；默认焦点与 Enter/Esc/关闭均安全取消，
    /// 只有显式点击“删除”才返回 true，调用方据此决定是否进入删除模型逻辑。
    /// </summary>
    public sealed class ShellShaftDeleteDialog : Window
    {
        public const string CancelButtonName = "CancelButton";
        public const string DeleteButtonName = "DeleteButton";

        private readonly string mHeadingText;
        private readonly string mBodyText;
        private readonly string mConfirmButtonText;

        public Button CancelButton { get; private set; } = null!;
        public Button DeleteButton { get; private set; } = null!;

        public ShellShaftDeleteDialog(string componentName, int componentNumber)
            : this(
                "确认删除",
                BuildLegacyHeading(componentName, componentNumber),
                "本操作不可撤销。",
                "删除")
        {
        }

        private ShellShaftDeleteDialog(
            string windowTitle,
            string headingText,
            string bodyText,
            string confirmButtonText)
        {
            mHeadingText = headingText;
            mBodyText = bodyText;
            mConfirmButtonText = confirmButtonText;

            Title = windowTitle;
            Width = 380;
            MinWidth = 320;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            SetResourceReference(BackgroundProperty, "ShellSurfaceBrush");
            SetResourceReference(ForegroundProperty, "ShellInkBrush");
            SetResourceReference(FontFamilyProperty, "ShellFontFamily");
            SetResourceReference(FontSizeProperty, "ShellBaseFontSize");

            BuildUi();
            PreviewKeyDown += Dialog_PreviewKeyDown;
            Loaded += Dialog_Loaded;
        }

        private static string BuildLegacyHeading(string componentName, int componentNumber)
        {
            string name = string.IsNullOrWhiteSpace(componentName) ? "组件" : componentName.Trim();
            return $"删除{name} {componentNumber}";
        }

        public static bool Confirm(Window? owner, string componentName, int componentNumber)
        {
            return Show(owner, componentName, componentNumber);
        }

        public static bool Show(Window? owner, string componentName, int componentNumber)
        {
            var dialog = new ShellShaftDeleteDialog(componentName, componentNumber);
            return ShowCustom(owner, dialog);
        }

        public static bool ConfirmPermanentBearing(Window? owner, string bearingHeader)
        {
            string header = string.IsNullOrWhiteSpace(bearingHeader) ? "轴承" : bearingHeader;
            var dialog = new ShellShaftDeleteDialog(
                "确认永久删除轴承",
                $"永久删除轴承“{header}”",
                "同时删除轴承参数和装配；仅移出轴请使用卸下，永久删除不可撤销。",
                "永久删除");
            return ShowCustom(owner, dialog);
        }

        public static bool ConfirmAxis(Window? owner, bool wholeShaft, string axialRange)
        {
            string range = string.IsNullOrWhiteSpace(axialRange) ? "未知范围" : axialRange.Trim();
            string heading = wholeShaft
                ? "删除整轴"
                : $"删除轴段（{range}）";
            string body = wholeShaft
                ? (string.IsNullOrWhiteSpace(axialRange)
                    ? "将删除整根轴，本操作不可撤销。"
                    : $"将删除整根轴（轴向范围 {range}），本操作不可撤销。")
                : $"将删除轴向范围 {range} 内的轴段，本操作不可撤销。";
            var dialog = new ShellShaftDeleteDialog(
                "确认删除轴",
                heading,
                body,
                "删除");
            return ShowCustom(owner, dialog);
        }

        private static bool ShowCustom(Window? owner, ShellShaftDeleteDialog dialog)
        {
            Window? resolvedOwner = ResolveOwner(owner, dialog);
            if (resolvedOwner != null)
            {
                dialog.Owner = resolvedOwner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return dialog.ShowDialog() == true;
        }

        private static Window? ResolveOwner(Window? owner, Window dialog)
        {
            if (IsUsableOwner(owner, dialog))
                return owner;

            Window? mainWindow = Application.Current?.MainWindow;
            if (IsUsableOwner(mainWindow, dialog))
                return mainWindow;

            return null;
        }

        private static bool IsUsableOwner(Window? candidate, Window dialog)
        {
            return candidate != null
                && !ReferenceEquals(candidate, dialog)
                && (candidate.IsLoaded || candidate.IsVisible);
        }

        private void BuildUi()
        {
            var root = new Grid
            {
                Margin = new Thickness(20, 18, 20, 16)
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var messageStack = new StackPanel
            {
                Orientation = Orientation.Vertical
            };

            var titleText = new TextBlock
            {
                Text = mHeadingText,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold
            };
            titleText.SetResourceReference(TextBlock.FontSizeProperty, "ShellInputValueFontSize");
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            messageStack.Children.Add(titleText);

            var warningText = new TextBlock
            {
                Text = mBodyText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            warningText.SetResourceReference(TextBlock.FontSizeProperty, "ShellBaseFontSize");
            warningText.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            messageStack.Children.Add(warningText);

            Grid.SetRow(messageStack, 0);
            root.Children.Add(messageStack);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };

            CancelButton = CreateButton("取消", "ShellToolButtonStyle", CancelButtonName);
            CancelButton.IsCancel = true;
            CancelButton.IsDefault = true;
            CancelButton.IsEnabled = true;
            CancelButton.Margin = new Thickness(0, 0, 8, 0);
            CancelButton.Click += (_, _) => CloseWithResult(false);
            actions.Children.Add(CancelButton);

            DeleteButton = CreateButton(mConfirmButtonText, "ShellExitButtonStyle", DeleteButtonName);
            DeleteButton.IsCancel = false;
            DeleteButton.IsDefault = false;
            DeleteButton.SetResourceReference(Control.ForegroundProperty, "ShellExitTextHoverBrush");
            DeleteButton.SetResourceReference(Control.BorderBrushProperty, "ShellLineBrush");
            DeleteButton.Click += (_, _) => CloseWithResult(true);
            actions.Children.Add(DeleteButton);

            Grid.SetRow(actions, 1);
            root.Children.Add(actions);

            Content = root;

            if (NameScope.GetNameScope(this) == null)
                NameScope.SetNameScope(this, new NameScope());
            NameScope.GetNameScope(this)!.RegisterName(CancelButtonName, CancelButton);
            NameScope.GetNameScope(this)!.RegisterName(DeleteButtonName, DeleteButton);
        }

        private static Button CreateButton(string text, string styleKey, string name)
        {
            var button = new Button
            {
                Content = text,
                Name = name,
                MinWidth = 84,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
            AutomationProperties.SetName(button, text);
            AutomationProperties.SetAutomationId(button, name);
            return button;
        }

        private void Dialog_Loaded(object sender, RoutedEventArgs e)
        {
            FocusCancelButton();
            Dispatcher.BeginInvoke(new Action(FocusCancelButton), DispatcherPriority.Input);
        }

        private void FocusCancelButton()
        {
            if (!IsLoaded || !CancelButton.IsEnabled)
                return;
            FocusManager.SetFocusedElement(this, CancelButton);
            CancelButton.Focus();
            Keyboard.Focus(CancelButton);
        }

        private void Dialog_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter)
            {
                e.Handled = true;
                CloseWithResult(false);
            }
        }

        private void CloseWithResult(bool confirmed)
        {
            try
            {
                DialogResult = confirmed;
            }
            catch (InvalidOperationException)
            {
                Close();
            }
        }
    }
}
