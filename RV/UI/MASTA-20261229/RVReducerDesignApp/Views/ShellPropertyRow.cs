using System.Windows;
using System.Windows.Controls;

namespace RVReducerDesignApp.Views
{
    /// <summary>Aligned property label and editor. Owns presentation only; bindings remain on the original editor.</summary>
    internal static class ShellPropertyRow
    {
        internal static Grid Create(FrameworkElement label, FrameworkElement editor)
        {
            var row = new Grid { Name = "ShellPropertyRow", VerticalAlignment = VerticalAlignment.Top };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.48, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.52, GridUnitType.Star) });
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(editor, 1);
            row.Children.Add(label);
            row.Children.Add(editor);
            return row;
        }
    }
}
