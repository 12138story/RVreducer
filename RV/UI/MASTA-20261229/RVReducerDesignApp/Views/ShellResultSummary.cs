using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// M3-R2：结果页参数版本/来源上下文行与安全宿主辅助。
    /// 仅构造 Auto 状态行 + 原结果内容的宿主，并负责在重新挂载前把原结果 Grid 从旧宿主 detach；
    /// 不替换原表格、绑定、单位或计算数据。
    /// </summary>
    public static class ShellResultSummary
    {
        public static TextBlock CreateStatusTextBlock(string text)
        {
            // 复用 R1 的紧凑小字号文本样式（ShellAuxFontSize + 动态主题前景 + 自动换行）。
            return ShellResultNotice.CreateTextBlock(text ?? string.Empty);
        }

        public static Border CreateStatusHost(TextBlock statusText)
        {
            var host = new Border
            {
                Child = statusText,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(5, 4, 5, 0),
                SnapsToDevicePixels = true
            };
            host.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            host.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            return host;
        }

        public static FrameworkElement CreateOutputWorkspace(TextBlock statusText, FrameworkElement content)
        {
            if (content == null)
                return new Grid();
            if (statusText == null)
                return content;

            DetachElementFromParent(content);
            var workspace = new Grid();
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            workspace.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border statusHost = CreateStatusHost(statusText);
            Grid.SetRow(statusHost, 0);
            Grid.SetColumn(statusHost, 0);
            workspace.Children.Add(statusHost);

            Grid.SetRow(content, 1);
            Grid.SetColumn(content, 0);
            workspace.Children.Add(content);
            return workspace;
        }

        public static void DetachElementFromParent(UIElement? element)
        {
            if (element == null)
                return;

            for (int i = 0; i < 4; i++)
            {
                DependencyObject? visualParent = element is Visual ? VisualTreeHelper.GetParent(element) : null;
                DependencyObject? logicalParent = LogicalTreeHelper.GetParent(element);
                bool removed = false;
                if (visualParent != null)
                    removed |= RemoveElementFromParent(visualParent, element);
                if (logicalParent != null && !ReferenceEquals(logicalParent, visualParent))
                    removed |= RemoveElementFromParent(logicalParent, element);
                if (!removed)
                    break;
            }
        }

        private static bool RemoveElementFromParent(DependencyObject? parent, UIElement element)
        {
            switch (parent)
            {
                case Panel panel:
                    if (!panel.Children.Contains(element))
                        return false;
                    panel.Children.Remove(element);
                    return true;
                case Border border when ReferenceEquals(border.Child, element):
                    border.Child = null;
                    return true;
                case Decorator decorator when ReferenceEquals(decorator.Child, element):
                    decorator.Child = null;
                    return true;
                case ContentControl contentControl when ReferenceEquals(contentControl.Content, element):
                    contentControl.Content = null;
                    return true;
                case Page page when ReferenceEquals(page.Content, element):
                    page.Content = null;
                    return true;
                default:
                    return false;
            }
        }
    }
}
