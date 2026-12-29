using System;
using System.Windows;
using System.Windows.Threading;

namespace RVReducerDesignApp
{
    /// <summary>
    /// Shaft workspace presentation lifecycle: deferred redraw on restore/activate,
    /// cancellation on unload, and the real model-change notification hook.
    /// Drawing here is pure presentation and never raises ModelChanged.
    /// </summary>
    public partial class CTANGirderPage
    {
        private bool mWorkspaceDrawingPending;
        private int mWorkspaceDrawingRevision;
        private DispatcherOperation? mWorkspaceScheduledDraw;

        internal event EventHandler? ModelChanged;

        internal void NotifyModelChanged()
        {
            ModelChanged?.Invoke(this, EventArgs.Empty);
        }

        internal void RefreshWorkspaceDrawing()
        {
            OnShaftWorkspaceRefreshRequested();
            mWorkspaceDrawingPending = true;
            mWorkspaceDrawingRevision++;
            CancelScheduledWorkspaceOperation();

            if (currentShaft == null)
            {
                ClearWorkspaceDrawing();
                mWorkspaceDrawingPending = false;
                return;
            }

            if (!IsLoaded)
                return;

            ScheduleWorkspaceDrawing();
        }

        internal void CancelScheduledWorkspaceDrawing()
        {
            mWorkspaceDrawingRevision++;
            CancelScheduledWorkspaceOperation();
        }

        private void CancelScheduledWorkspaceOperation()
        {
            DispatcherOperation? operation = mWorkspaceScheduledDraw;
            mWorkspaceScheduledDraw = null;
            if (operation == null)
                return;
            try
            {
                if (operation.Status == DispatcherOperationStatus.Pending)
                    operation.Abort();
            }
            catch
            {
                // 旧调度可能已完成；版本号校验会阻止它再次绘制。
            }
        }

        private void OnWorkspacePageLoaded()
        {
            if (currentShaft == null)
            {
                CancelScheduledWorkspaceDrawing();
                ClearWorkspaceDrawing();
                mWorkspaceDrawingPending = false;
                return;
            }

            if (mWorkspaceDrawingPending || !HasRenderedWorkspaceContent())
                RefreshWorkspaceDrawing();
        }

        private void OnWorkspaceCanvasSizeChanged(Size newSize)
        {
            if (!mWorkspaceDrawingPending || !IsLoaded)
                return;
            if (newSize.Width > 0 && newSize.Height > 0)
                ScheduleWorkspaceDrawing();
        }

        private void ScheduleWorkspaceDrawing()
        {
            if (!IsLoaded)
                return;
            if (mWorkspaceScheduledDraw != null
                && mWorkspaceScheduledDraw.Status == DispatcherOperationStatus.Pending)
                return;

            int revision = ++mWorkspaceDrawingRevision;
            mWorkspaceScheduledDraw = Dispatcher.BeginInvoke(
                new Action(() => ExecuteScheduledWorkspaceDrawing(revision)),
                DispatcherPriority.Loaded);
        }

        private void ExecuteScheduledWorkspaceDrawing(int revision)
        {
            mWorkspaceScheduledDraw = null;
            if (revision != mWorkspaceDrawingRevision)
                return;
            if (!mWorkspaceDrawingPending)
                return;
            if (!IsLoaded)
                return;
            if (currentShaft == null)
            {
                ClearWorkspaceDrawing();
                mWorkspaceDrawingPending = false;
                return;
            }
            if (Pcanvas.ActualWidth <= 0 || Pcanvas.ActualHeight <= 0)
                return;

            DrawCurrentShaftWorkspace();
            mWorkspaceDrawingPending = false;
        }

        private void DrawCurrentShaftWorkspace()
        {
            if (currentShaft == null)
            {
                ClearWorkspaceDrawing();
                return;
            }

            ClearHighlight();
            currentShaft.DrawShaftWithComponents(annotationCanvas, Pcanvas);
            currentShaft.RebuildComponentDict();
            OnShaftDrawingCommitted();
            RefreshAxisSectionSelector();
            ScheduleCenter(resetScale: false);
        }

        private void ClearWorkspaceDrawing()
        {
            OnShaftWorkspaceDrawingCleared();
            ClearHighlight();
            annotationCanvas.Children.Clear();
            Pcanvas.Children.Clear();
            if (!Pcanvas.Children.Contains(annotationCanvas))
                Pcanvas.Children.Add(annotationCanvas);
            RefreshAxisSectionSelector(-1);
            if (IsLoaded)
                Shaft.componentDict.Clear();
        }

        private bool HasRenderedWorkspaceContent()
        {
            if (annotationCanvas.Children.Count > 0)
                return true;
            foreach (UIElement child in Pcanvas.Children)
            {
                if (!ReferenceEquals(child, annotationCanvas))
                    return true;
            }
            return false;
        }
    }
}
