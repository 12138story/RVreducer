using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    /// <summary>
    /// M2-CRASH-FIX：GridView 自定义表头拖拽行为。
    /// WPF 默认 GridViewColumnHeader 会在模板里的 PART_HeaderGripper 上调用 SplitCursor，
    /// 通过 Cursor.LoadFromStream 从流创建光标并在 Temp/WPF 写临时文件；受限环境下会抛
    /// UnauthorizedAccessException 导致卡退。这里只给显式模板中的独立命名 Thumb 挂接事件，
    /// 光标使用系统内置 Cursors.SizeWE，完全不触碰 WPF 内置 PART_HeaderGripper/SplitCursor。
    /// </summary>
    public static class ShellGridViewHeaderBehavior
    {
        public const double MinimumColumnWidth = 24.0;

        public static readonly DependencyProperty IsColumnResizeGripperProperty =
            DependencyProperty.RegisterAttached(
                "IsColumnResizeGripper",
                typeof(bool),
                typeof(ShellGridViewHeaderBehavior),
                new PropertyMetadata(false, OnIsColumnResizeGripperChanged));

        private static readonly ConditionalWeakTable<Thumb, GripperState> sStates = new();

        public static bool GetIsColumnResizeGripper(DependencyObject obj)
        {
            return obj is Thumb && obj.GetValue(IsColumnResizeGripperProperty) is bool value && value;
        }

        public static void SetIsColumnResizeGripper(DependencyObject obj, bool value)
        {
            obj.SetValue(IsColumnResizeGripperProperty, value);
        }

        private static void OnIsColumnResizeGripperChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Thumb thumb)
                return;

            bool enabled = e.NewValue is bool value && value;
            if (enabled)
            {
                Detach(thumb);
                var state = new GripperState(thumb);
                sStates.Add(thumb, state);
                state.Attach();
            }
            else
            {
                Detach(thumb);
            }
        }

        private static void Detach(Thumb thumb)
        {
            if (sStates.TryGetValue(thumb, out GripperState? state))
            {
                state.Detach();
                sStates.Remove(thumb);
            }
        }

        private static GridViewColumnHeader? FindOwnerHeader(Thumb thumb)
        {
            if (thumb.TemplatedParent is GridViewColumnHeader templatedHeader)
                return templatedHeader;

            DependencyObject? current = VisualTreeHelper.GetParent(thumb);
            while (current != null)
            {
                if (current is GridViewColumnHeader header)
                    return header;
                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private sealed class GripperState
        {
            private readonly Thumb _thumb;
            private GridViewColumn? _column;
            private double _originalWidth;
            private double _resizeWidth;
            private bool _isDragging;
            private bool _isApplyingWidth;
            private bool _thumbEventsAttached;

            public GripperState(Thumb thumb)
            {
                _thumb = thumb;
            }

            public void Attach()
            {
                _thumb.Cursor = Cursors.SizeWE;
                _thumb.Loaded += OnLoaded;
                _thumb.Unloaded += OnUnloaded;
                if (_thumb.IsLoaded)
                    AttachThumbEvents();
            }

            public void Detach()
            {
                _thumb.Loaded -= OnLoaded;
                _thumb.Unloaded -= OnUnloaded;
                DetachThumbEvents();
                ResetDragState();
            }

            private void OnLoaded(object sender, RoutedEventArgs e)
            {
                AttachThumbEvents();
            }

            private void OnUnloaded(object sender, RoutedEventArgs e)
            {
                DetachThumbEvents();
                ResetDragState();
            }

            private void AttachThumbEvents()
            {
                if (_thumbEventsAttached)
                    return;

                _thumb.Cursor = Cursors.SizeWE;
                _thumb.DragStarted += OnDragStarted;
                _thumb.DragDelta += OnDragDelta;
                _thumb.DragCompleted += OnDragCompleted;
                _thumb.MouseDoubleClick += OnMouseDoubleClick;
                _thumbEventsAttached = true;
            }

            private void DetachThumbEvents()
            {
                if (!_thumbEventsAttached)
                    return;

                _thumb.DragStarted -= OnDragStarted;
                _thumb.DragDelta -= OnDragDelta;
                _thumb.DragCompleted -= OnDragCompleted;
                _thumb.MouseDoubleClick -= OnMouseDoubleClick;
                _thumbEventsAttached = false;
            }

            private GridViewColumn? ResolveColumn()
            {
                GridViewColumnHeader? header = FindOwnerHeader(_thumb);
                if (header == null || header.Role != GridViewColumnHeaderRole.Normal)
                    return null;

                // Padding/Floating 表头没有可拖拽列；Floating 列重排拖拽时也不能改列宽。
                return header.Column;
            }

            private void OnDragStarted(object sender, DragStartedEventArgs e)
            {
                if (_isDragging)
                {
                    e.Handled = true;
                    return;
                }

                GridViewColumn? column = ResolveColumn();
                if (column == null)
                {
                    e.Handled = true;
                    return;
                }

                double currentWidth = double.IsNaN(column.Width) ? column.ActualWidth : column.Width;
                if (double.IsNaN(currentWidth) || double.IsInfinity(currentWidth))
                    currentWidth = MinimumColumnWidth;

                _column = column;
                _originalWidth = column.Width;
                _resizeWidth = currentWidth;
                _isDragging = true;
                e.Handled = true;
            }

            private void OnDragDelta(object sender, DragDeltaEventArgs e)
            {
                if (!_isDragging || _column == null || _isApplyingWidth)
                {
                    e.Handled = true;
                    return;
                }

                _isApplyingWidth = true;
                try
                {
                    double nextWidth = _resizeWidth + e.HorizontalChange;
                    if (double.IsNaN(nextWidth) || double.IsInfinity(nextWidth))
                        nextWidth = MinimumColumnWidth;
                    nextWidth = Math.Max(MinimumColumnWidth, nextWidth);
                    _resizeWidth = nextWidth;
                    _column.Width = nextWidth;
                }
                finally
                {
                    _isApplyingWidth = false;
                }

                e.Handled = true;
            }

            private void OnDragCompleted(object sender, DragCompletedEventArgs e)
            {
                if (_column != null && e.Canceled)
                {
                    _isApplyingWidth = true;
                    try
                    {
                        // 还原拖拽前的原始值（原为自动宽度时恢复 Double.NaN）。
                        _column.Width = _originalWidth;
                    }
                    finally
                    {
                        _isApplyingWidth = false;
                    }
                }

                ResetDragState();
                e.Handled = true;
            }

            private void OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Left || _isApplyingWidth)
                    return;

                GridViewColumn? column = ResolveColumn();
                if (column == null)
                    return;

                _isApplyingWidth = true;
                try
                {
                    // 与 WPF 默认行为一致：已是自动宽度时先写入实际宽度以触发变更通知，再恢复自动宽度。
                    if (double.IsNaN(column.Width))
                        column.Width = column.ActualWidth;
                    column.Width = double.NaN;
                }
                finally
                {
                    _isApplyingWidth = false;
                }

                e.Handled = true;
            }

            private void ResetDragState()
            {
                _column = null;
                _originalWidth = double.NaN;
                _resizeWidth = 0;
                _isDragging = false;
                _isApplyingWidth = false;
            }
        }
    }
}
