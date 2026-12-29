using System;
using System.Windows;
using System.Windows.Controls;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 2D 轴系视图的“适应视图”呈现逻辑。
    /// 只调整既有 canvasScaleTransform / canvasTranslateTransform 以及标注的呈现尺寸，
    /// 不修改轴段、部件、BaseOffset、CurrentLength 或任何计算/持久化数据。
    /// </summary>
    public partial class CTANGirderPage
    {
        private const double ShaftFitPadding = 12.0;
        private bool mIsCanvasScaleChangedSubscribed;

        private void CTANGirderPage_ViewportFitLoaded(object sender, RoutedEventArgs e)
        {
            AttachViewportFitHooks();
            ApplyAnnotationPresentationCompensation();
        }

        private void CTANGirderPage_ViewportFitUnloaded(object sender, RoutedEventArgs e)
        {
            DetachViewportFitHooks();
        }

        private void AttachViewportFitHooks()
        {
            if (canvasScaleTransform != null && !mIsCanvasScaleChangedSubscribed)
            {
                canvasScaleTransform.Changed += CanvasScaleTransform_Changed;
                mIsCanvasScaleChangedSubscribed = true;
            }
        }

        private void DetachViewportFitHooks()
        {
            if (mIsCanvasScaleChangedSubscribed)
            {
                if (canvasScaleTransform != null)
                    canvasScaleTransform.Changed -= CanvasScaleTransform_Changed;
                mIsCanvasScaleChangedSubscribed = false;
            }
        }

        private void CanvasScaleTransform_Changed(object? sender, EventArgs e)
        {
            ApplyAnnotationPresentationCompensation();
        }

        private void FitViewButton_Click(object sender, RoutedEventArgs e)
        {
            FitViewToContent();
        }

        /// <summary>
        /// 按真实装配边界（轴段、轮件、支承）与同一份标注 helper 的尺寸/界线范围计算适配视口，
        /// 不把固定的模型单位留白塞进 fit；标注间距/字号按屏幕尺寸换算，保持屏幕留白紧凑。
        /// </summary>
        public void FitViewToContent()
        {
            if (Pcanvas == null
                || annotationCanvas == null
                || canvasScaleTransform == null
                || canvasTranslateTransform == null
                || isUserPanning)
                return;

            double viewportWidth = Pcanvas.ActualWidth;
            double viewportHeight = Pcanvas.ActualHeight;
            if (!IsFinitePositiveNumber(viewportWidth) || !IsFinitePositiveNumber(viewportHeight))
                return;

            if (!ShaftTotalLengthAnnotation.TryGetActiveModel(annotationCanvas, Pcanvas, out ShaftAnnotationModel model))
                return;

            double availableWidth = viewportWidth - 2.0 * ShaftFitPadding;
            double availableHeight = viewportHeight - 2.0 * ShaftFitPadding;
            if (!IsFinitePositiveNumber(availableWidth) || !IsFinitePositiveNumber(availableHeight))
                return;

            // 内容屏幕尺寸随缩放单调不减，用二分求满足紧凑留白的最大缩放。
            double lowScale = MinScale;
            double highScale = MaxScale;
            for (int i = 0; i < 32; i++)
            {
                double candidate = (lowScale + highScale) / 2.0;
                Rect candidateBounds = ShaftTotalLengthAnnotation.ComputeContentBounds(Pcanvas, model, candidate);
                if (candidateBounds.IsEmpty)
                    break;
                double candidateWidth = candidateBounds.Width * candidate;
                double candidateHeight = candidateBounds.Height * candidate;
                if (!IsFiniteNumber(candidateWidth) || !IsFiniteNumber(candidateHeight))
                    break;
                if (candidateWidth <= availableWidth + 1e-6 && candidateHeight <= availableHeight + 1e-6)
                    lowScale = candidate;
                else
                    highScale = candidate;
            }

            double scale = lowScale;
            Rect fitBounds = ShaftTotalLengthAnnotation.ComputeContentBounds(Pcanvas, model, scale);
            if (fitBounds.IsEmpty
                || !IsFiniteNumber(fitBounds.X)
                || !IsFiniteNumber(fitBounds.Y)
                || !IsFiniteNumber(fitBounds.Width)
                || !IsFiniteNumber(fitBounds.Height)
                || (!IsFinitePositiveNumber(fitBounds.Width) && !IsFinitePositiveNumber(fitBounds.Height)))
            {
                return;
            }

            double centerX = fitBounds.X + fitBounds.Width / 2.0;
            double centerY = fitBounds.Y + fitBounds.Height / 2.0;
            if (!IsFiniteNumber(centerX) || !IsFiniteNumber(centerY))
                return;

            // 兼容 Pcanvas 的 RenderTransformOrigin（当前为 0.5,0.5）：
            // 屏幕坐标 = origin + translate + scale * (content - origin)。
            double originX = Pcanvas.RenderTransformOrigin.X * viewportWidth;
            double originY = Pcanvas.RenderTransformOrigin.Y * viewportHeight;
            double viewportCenterX = viewportWidth / 2.0;
            double viewportCenterY = viewportHeight / 2.0;
            double translateX = viewportCenterX - originX - scale * (centerX - originX);
            double translateY = viewportCenterY - originY - scale * (centerY - originY);
            if (!IsFiniteNumber(translateX) || !IsFiniteNumber(translateY))
                return;

            // 显式适应视图优先于尚未触发的自动居中/复位去抖，避免延迟回调覆盖本次视图。
            if (centerDebounceTimer != null && centerDebounceTimer.IsEnabled)
                centerDebounceTimer.Stop();
            pendingResetScale = false;

            canvasScaleTransform.ScaleX = scale;
            canvasScaleTransform.ScaleY = scale;
            canvasTranslateTransform.X = translateX;
            canvasTranslateTransform.Y = translateY;

            ApplyAnnotationPresentationCompensation();
            // 显式/自动适应成功后进入自动适应模式：后续内容变化继续按真实内容重新适配，
            // 直到用户主动平移或缩放（此时保持用户视图意图）。
            MarkShaftViewportAutoFitApplied();
        }

        /// <summary>
        /// 标注与模型共用同一画布变换保证坐标对齐；缩放时由集中 helper 按屏幕基准重算字号、
        /// 测量居中位置、箭头大小与间距/线宽，不使用 LayoutUpdated 重建全图或循环调度。
        /// </summary>
        private void ApplyAnnotationPresentationCompensation()
        {
            if (annotationCanvas == null || canvasScaleTransform == null)
                return;

            double scale = canvasScaleTransform.ScaleX;
            if (!IsFinitePositiveNumber(scale))
                scale = 1.0;
            ShaftTotalLengthAnnotation.ApplyPresentation(annotationCanvas, scale);
        }

        private static bool IsFiniteNumber(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsFinitePositiveNumber(double value)
        {
            return IsFiniteNumber(value) && value > 0;
        }
    }
}
