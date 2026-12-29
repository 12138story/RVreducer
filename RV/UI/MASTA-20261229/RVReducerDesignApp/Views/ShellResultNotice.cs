using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// M3-R1：结果页几何/状态说明的统一呈现辅助。
    /// 只负责主题化外观、绑定克隆与结果 Grid 的 Auto/* 布局，不参与几何判断或数值计算。
    /// </summary>
    public static class ShellResultNotice
    {
        public const string NormalForegroundResourceKey = "ShellTextBrush";
        public const string ErrorForegroundResourceKey = "ShellExitTextPressedBrush";

        public static TextBlock CreateTextBlock(string text)
        {
            var block = new TextBlock
            {
                Text = text ?? string.Empty,
                TextWrapping = TextWrapping.Wrap
            };
            if (Application.Current?.TryFindResource("ShellResultNoticeTextStyle") is Style textStyle)
                block.Style = textStyle;
            else
            {
                block.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
                block.SetResourceReference(TextBlock.ForegroundProperty, NormalForegroundResourceKey);
            }
            return block;
        }

        public static Border CreateHost(TextBlock textBlock)
        {
            var host = new Border
            {
                Child = textBlock
            };
            if (Application.Current?.TryFindResource("ShellResultNoticeHostStyle") is Style hostStyle)
                host.Style = hostStyle;
            else
            {
                host.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
                host.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                host.BorderThickness = new Thickness(1);
                host.CornerRadius = new CornerRadius(4);
                host.Padding = new Thickness(10, 6, 10, 6);
                host.Margin = new Thickness(5, 5, 5, 0);
            }
            return host;
        }

        public static void ApplyState(TextBlock textBlock, bool isError)
        {
            textBlock.SetResourceReference(
                TextBlock.ForegroundProperty,
                isError ? ErrorForegroundResourceKey : NormalForegroundResourceKey);
        }

        public static void ConfigureOutputLayout(Grid outputGrid, FrameworkElement noticeHost, UIElement content)
        {
            outputGrid.Children.Clear();
            outputGrid.RowDefinitions.Clear();
            outputGrid.ColumnDefinitions.Clear();
            outputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // 说明行保持 Auto，原七组结果页签放入 * 行；旧 ScrollViewer 无限高测量时 WPF 会按内容高度处理 * 行。
            outputGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outputGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(noticeHost, 0);
            Grid.SetColumn(noticeHost, 0);
            outputGrid.Children.Add(noticeHost);
            Grid.SetRow(content, 1);
            Grid.SetColumn(content, 0);
            outputGrid.Children.Add(content);
        }

        public static void BindClone(TextBlock clone, TextBlock source)
        {
            if (clone == null || source == null)
                return;
            clone.SetBinding(TextBlock.TextProperty,
                new Binding(nameof(TextBlock.Text)) { Source = source, Mode = BindingMode.OneWay });
            clone.SetBinding(TextBlock.ForegroundProperty,
                new Binding(nameof(TextBlock.Foreground)) { Source = source, Mode = BindingMode.OneWay });
        }
    }
}
