using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Forms.Integration;
using System.Windows.Threading;
using VtkBridge;
using System.Windows.Forms;
using RWPF;

namespace RVReducerDesignApp
{
    public partial class Test3DPage : Page
    {
        private const double RenderIntervalMilliseconds = 33;
        private const string VtkChildWindowClassName = "vtkOpenGL";
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;

        [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string? className, string? windowTitle);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetParent(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        private VtkWrapper? vtkWrapper;
        private readonly DispatcherTimer renderTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(RenderIntervalMilliseconds)
        };
        private System.Windows.Forms.Panel? vtkPanel;
        private List<DrawAxisDimension>? axisDimensions;

        private bool isPageActive;
        private bool isVtkInitialized;
        private bool isInitializingNative;
        private bool hasPendingInitialize;
        private bool hasPendingModelUpdate;
        private bool hasDeferredFlush;
        private bool hasNativeSizeSyncError;
        private string? nativeSizeSyncErrorMessage;
        private int renderedSectionCount;
        private string? lastError;
        private long lifecycleGeneration;

        private readonly object pendingOperationsGate = new object();
        private readonly List<DispatcherOperation> pendingOperations = new List<DispatcherOperation>();

        // 添加公共属性
        public List<DrawAxisDimension>? AxisDimensions
        {
            get => axisDimensions;
            set => axisDimensions = value;
        }

        public bool IsVtkInitialized => isVtkInitialized && vtkWrapper != null;
        public int RenderedSectionCount => renderedSectionCount;
        public string? LastError => lastError;

        public Test3DPage()
        {
            InitializeComponent();
            InitializeRenderTimer();

            // Page/容器/宿主 的加载与卸载统一走幂等处理；真实布局尺寸以 VtkViewport 为准
            this.Loaded += PageOrHost_Loaded;
            this.Unloaded += PageOrHost_Unloaded;
            this.IsVisibleChanged += PageOrHost_IsVisibleChanged;
            VtkViewport.Loaded += PageOrHost_Loaded;
            VtkViewport.Unloaded += PageOrHost_Unloaded;
            VtkViewport.IsVisibleChanged += PageOrHost_IsVisibleChanged;
            VtkViewport.SizeChanged += VtkViewport_SizeChanged;
            vtkHost.Loaded += PageOrHost_Loaded;
            vtkHost.Unloaded += PageOrHost_Unloaded;
            vtkHost.IsVisibleChanged += PageOrHost_IsVisibleChanged;
            vtkHost.SizeChanged += VtkViewport_SizeChanged;

            SetStatus("等待 3D 视图加载。", false);
        }

        private void InitializeRenderTimer()
        {
            renderTimer.Tick += RenderTimer_Tick;
        }

        private void PageOrHost_Loaded(object sender, RoutedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                ScheduleOnUi(() => PageOrHost_Loaded(sender, e));
                return;
            }

            try
            {
                if (!IsLoaded || !VtkViewport.IsLoaded || !vtkHost.IsLoaded) return;

                bool firstActivation = !isPageActive;
                isPageActive = true;

                if (firstActivation)
                {
                    hasPendingInitialize = true;
                    hasPendingModelUpdate = true;
                }

                TryFlushPendingWork();
            }
            catch (Exception ex)
            {
                RecordError("3D 页面加载失败: " + ex.Message);
            }
        }

        private void PageOrHost_Unloaded(object sender, RoutedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                try
                {
                    Dispatcher.Invoke(new Action(() => PageOrHost_Unloaded(sender, e)));
                }
                catch (Exception ex)
                {
                    System.Threading.Interlocked.Increment(ref lifecycleGeneration);
                    lastError = "3D 页面卸载失败: " + ex.Message;
                }
                return;
            }

            try
            {
                isPageActive = false;
                ReleaseResourcesInternal(true);
            }
            catch (Exception ex)
            {
                RecordError("3D 页面卸载失败: " + ex.Message);
            }
        }

        private void PageOrHost_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                ScheduleOnUi(() => PageOrHost_IsVisibleChanged(sender, e));
                return;
            }

            try
            {
                if (!IsVisible || !VtkViewport.IsVisible || !vtkHost.IsVisible)
                {
                    StopRenderTimer();
                    return;
                }

                TryFlushPendingWork();
                if (CanRunRenderTimer()) StartRenderTimer();
            }
            catch (Exception ex)
            {
                RecordError("3D 视图可见性处理失败: " + ex.Message);
            }
        }

        private void VtkViewport_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                ScheduleOnUi(() => VtkViewport_SizeChanged(sender, e));
                return;
            }

            try
            {
                if (!IsVisible
                    || !VtkViewport.IsVisible
                    || !vtkHost.IsVisible
                    || VtkViewport.ActualWidth <= 0
                    || VtkViewport.ActualHeight <= 0)
                {
                    StopRenderTimer();
                    return;
                }

                TryFlushPendingWork();
                if (CanRunRenderTimer()) StartRenderTimer();
            }
            catch (Exception ex)
            {
                RecordError("3D 视图尺寸处理失败: " + ex.Message);
            }
        }

        public void InitializeVtk()
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    ScheduleOnUi(InitializeVtk);
                    return;
                }

                hasPendingInitialize = true;
                if (!IsLoaded || !VtkViewport.IsLoaded || !vtkHost.IsLoaded)
                {
                    SetStatus("已记录 3D 视图初始化请求，等待页面加载后执行。", false);
                    return;
                }

                TryFlushPendingWork();
            }
            catch (Exception ex)
            {
                RecordError("VTK 初始化失败: " + ex.Message);
            }
        }

        public void UpdateModelButton_Click()
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    ScheduleOnUi(UpdateModelButton_Click);
                    return;
                }

                hasPendingModelUpdate = true;
                if (!IsLoaded || !VtkViewport.IsLoaded || !vtkHost.IsLoaded)
                {
                    SetStatus("已记录 3D 模型更新请求，等待页面加载后执行。", false);
                    return;
                }

                TryFlushPendingWork();
            }
            catch (Exception ex)
            {
                RecordError("更新 3D 模型失败: " + ex.Message);
            }
        }

        /// <summary>
        /// 可重复调用的资源释放入口，供页面卸载及后续主窗口/工程切换复用。
        /// </summary>
        public void ReleaseResources()
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    try
                    {
                        Dispatcher.Invoke(new Action(ReleaseResources));
                    }
                    catch (Exception ex)
                    {
                        System.Threading.Interlocked.Increment(ref lifecycleGeneration);
                        lastError = "释放 3D 资源失败: " + ex.Message;
                    }
                    return;
                }

                ReleaseResourcesInternal(true);
            }
            catch (Exception ex)
            {
                lastError = "释放 3D 资源失败: " + ex.Message;
                if (Dispatcher.CheckAccess()) SetStatus(lastError, true);
            }
        }

        private void TryFlushPendingWork(bool allowDefer = true)
        {
            if (!Dispatcher.CheckAccess())
            {
                ScheduleOnUi(() => TryFlushPendingWork(allowDefer));
                return;
            }

            if (!IsLoaded || !VtkViewport.IsLoaded || !vtkHost.IsLoaded) return;
            if (isInitializingNative) return;
            if (!hasPendingInitialize && !hasPendingModelUpdate)
            {
                if (CanRunRenderTimer()) StartRenderTimer();
                return;
            }

            if (!TryValidateAxisDimensions(out var orderedAxes, out var validationError, out var isEmpty))
            {
                if (isEmpty)
                {
                    HandleEmptyAxis();
                }
                else
                {
                    HandleValidationError(validationError ?? "轴段数据校验失败，无法生成 3D 模型。");
                }
                return;
            }

            if (!CanUseViewportForNative())
            {
                if (allowDefer) ScheduleDeferredFlush();
                SetStatus("等待 3D 视图容器可见并完成布局...", false);
                return;
            }

            if (!IsVtkInitialized)
            {
                if (!InitializeNativeNow(allowDefer))
                {
                    return;
                }
            }

            if (hasPendingModelUpdate)
            {
                ApplyModel(orderedAxes);
            }
            else
            {
                hasPendingInitialize = false;
                hasPendingModelUpdate = false;
                ShowSuccessStatusPreservingNativeSizeError(
                    $"3D 视图已就绪（{orderedAxes.Count} 段轴段待更新）。",
                    false);
            }
        }

        private bool TryValidateAxisDimensions(
            [NotNullWhen(true)] out List<DrawAxisDimension>? orderedAxes,
            out string? validationError,
            out bool isEmpty)
        {
            orderedAxes = null;
            validationError = null;
            isEmpty = false;

            var axes = axisDimensions;
            if (axes == null || axes.Count == 0)
            {
                isEmpty = true;
                return false;
            }

            foreach (var axis in axes)
            {
                if (axis == null)
                {
                    validationError = "轴段数据包含空项，无法生成 3D 模型。";
                    return false;
                }

                if (!IsFinite(axis.BaseWidth)
                    || !IsFinite(axis.BaseInnerDiameter)
                    || !IsFinite(axis.BaseOuterDiameter))
                {
                    validationError = $"轴段{axis.BaseIndex}包含非有限数值，无法生成 3D 模型。";
                    return false;
                }

                if (axis.BaseWidth <= 0)
                {
                    validationError = $"轴段{axis.BaseIndex}长度必须大于 0。";
                    return false;
                }

                if (axis.BaseInnerDiameter < 0 || axis.BaseOuterDiameter <= 0)
                {
                    validationError = $"轴段{axis.BaseIndex}直径必须为有效正值。";
                    return false;
                }

                if (axis.BaseInnerDiameter >= axis.BaseOuterDiameter)
                {
                    validationError = $"轴段{axis.BaseIndex}内径不能大于等于外径。";
                    return false;
                }

                if (axis.IsInnerTapered)
                {
                    if (!IsFinite(axis.SmallEndInnerDiameter))
                    {
                        validationError = $"轴段{axis.BaseIndex}锥形孔径小端直径无效，无法生成 3D 模型。";
                        return false;
                    }

                    if (axis.SmallEndInnerDiameter < 0)
                    {
                        validationError = $"轴段{axis.BaseIndex}锥形孔径小端直径不能小于 0。";
                        return false;
                    }

                    if (axis.SmallEndInnerDiameter >= axis.BaseInnerDiameter)
                    {
                        validationError = $"轴段{axis.BaseIndex}锥形孔径小端直径必须小于大端孔径。";
                        return false;
                    }
                }

                if (axis.IsOuterTapered)
                {
                    if (!IsFinite(axis.SmallEndOuterDiameter))
                    {
                        validationError = $"轴段{axis.BaseIndex}锥形外径小端直径无效，无法生成 3D 模型。";
                        return false;
                    }

                    if (axis.SmallEndOuterDiameter <= 0)
                    {
                        validationError = $"轴段{axis.BaseIndex}锥形外径小端直径必须大于 0。";
                        return false;
                    }

                    if (axis.SmallEndOuterDiameter >= axis.BaseOuterDiameter)
                    {
                        validationError = $"轴段{axis.BaseIndex}锥形外径小端直径必须小于大端外径。";
                        return false;
                    }
                }

                if (axis.IsInnerTapered
                    && axis.IsDirectionInnerLChecked == axis.IsDirectionInnerRChecked)
                {
                    validationError = axis.IsDirectionInnerLChecked
                        ? $"轴段{axis.BaseIndex}锥形孔径方向只能选择左端或右端之一。"
                        : $"轴段{axis.BaseIndex}勾选锥形孔径后必须选择方向。";
                    return false;
                }

                if (axis.IsOuterTapered
                    && axis.IsDirectionOuterLChecked == axis.IsDirectionOuterRChecked)
                {
                    validationError = axis.IsDirectionOuterLChecked
                        ? $"轴段{axis.BaseIndex}锥形外径方向只能选择左端或右端之一。"
                        : $"轴段{axis.BaseIndex}勾选锥形外径后必须选择方向。";
                    return false;
                }

                // 两端任一截面都必须满足外径 > 内径：L 表示左端为大端，R 表示右端为大端
                double leftInnerDiameter = (axis.IsInnerTapered && axis.IsDirectionInnerRChecked)
                    ? axis.SmallEndInnerDiameter
                    : axis.BaseInnerDiameter;
                double rightInnerDiameter = (axis.IsInnerTapered && axis.IsDirectionInnerLChecked)
                    ? axis.SmallEndInnerDiameter
                    : axis.BaseInnerDiameter;
                double leftOuterDiameter = (axis.IsOuterTapered && axis.IsDirectionOuterRChecked)
                    ? axis.SmallEndOuterDiameter
                    : axis.BaseOuterDiameter;
                double rightOuterDiameter = (axis.IsOuterTapered && axis.IsDirectionOuterLChecked)
                    ? axis.SmallEndOuterDiameter
                    : axis.BaseOuterDiameter;
                if (leftOuterDiameter <= leftInnerDiameter || rightOuterDiameter <= rightInnerDiameter)
                {
                    validationError = $"轴段{axis.BaseIndex}锥形两端的外径必须大于对应端的内径。";
                    return false;
                }

                if (axis.IsPeccentricshaft)
                {
                    if (!IsFinite(axis.EccentricDiameter) || !IsFinite(axis.Phase))
                    {
                        validationError = $"轴段{axis.BaseIndex}偏心距或相位角无效，无法生成 3D 模型。";
                        return false;
                    }

                    // 自动拆分轴段以 Phase=0、SectionType=2 保存带符号 Y 偏移（可为负）；
                    // 其余偏心段按 G2 规则要求偏心距非负。
                    if (axis.EccentricDiameter < 0 && !(axis.SectionType == 2 && axis.Phase == 0))
                    {
                        validationError = $"轴段{axis.BaseIndex}偏心距不能小于 0。";
                        return false;
                    }
                }
            }

            orderedAxes = axes.OrderBy(a => a.BaseIndex).ToList();
            return true;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private bool CanUseViewportForNative()
        {
            return IsLoaded
                && VtkViewport.IsLoaded
                && vtkHost.IsLoaded
                && IsVisible
                && VtkViewport.IsVisible
                && vtkHost.IsVisible
                && VtkViewport.ActualWidth > 0
                && VtkViewport.ActualHeight > 0;
        }

        private bool CanRunRenderTimer()
        {
            return IsVtkInitialized
                && renderedSectionCount > 0
                && IsLoaded
                && VtkViewport.IsLoaded
                && vtkHost.IsLoaded
                && IsVisible
                && VtkViewport.IsVisible
                && vtkHost.IsVisible
                && VtkViewport.ActualWidth > 0
                && VtkViewport.ActualHeight > 0;
        }

        private bool InitializeNativeNow(bool allowDefer)
        {
            if (IsVtkInitialized) return true;
            if (isInitializingNative) return false;
            isInitializingNative = true;
            long generation = lifecycleGeneration;
            try
            {
                if (!CanUseViewportForNative()) return false;

                var panel = vtkPanel;
                if (panel == null)
                {
                    panel = new System.Windows.Forms.Panel { Dock = DockStyle.Fill };
                    panel.SizeChanged += VtkPanel_SizeChanged;
                    panel.ClientSizeChanged += VtkPanel_ClientSizeChanged;
                    vtkPanel = panel;
                }
                if (!ReferenceEquals(vtkHost.Child, panel))
                {
                    vtkHost.Child = panel;
                }

                // Child 赋值后立即安排布局，确保原生宿主/Panel 已获得实际尺寸再初始化
                VtkViewport.InvalidateMeasure();
                vtkHost.InvalidateMeasure();
                vtkHost.InvalidateArrange();
                VtkViewport.UpdateLayout();
                vtkHost.UpdateLayout();
                panel.PerformLayout();

                if (generation != lifecycleGeneration
                    || !ReferenceEquals(vtkPanel, panel)
                    || !ReferenceEquals(vtkHost.Child, panel))
                {
                    return false;
                }

                if (!CanUseViewportForNative() || !IsNativeSurfaceReady(panel))
                {
                    // 布局尚未稳定：由带生命周期代际校验的延迟回调重试
                    if (allowDefer) ScheduleDeferredFlush();
                    SetStatus("等待 3D 视图容器可见并完成布局...", false);
                    return false;
                }

                if (!panel.IsHandleCreated)
                {
                    var unused = panel.Handle;
                }
                if (panel.Handle == IntPtr.Zero)
                {
                    throw new InvalidOperationException("无法创建渲染面板句柄");
                }

                var panelHandle = panel.Handle;
                if (generation != lifecycleGeneration) return false;

                vtkWrapper = new VtkWrapper();
                vtkWrapper.Initialize(panelHandle);
                vtkWrapper.RequestRender();
                isVtkInitialized = true;
                lastError = null;
                hasNativeSizeSyncError = false;
                nativeSizeSyncErrorMessage = null;

                if (generation == lifecycleGeneration
                    && ReferenceEquals(vtkPanel, panel)
                    && ReferenceEquals(vtkHost.Child, panel)
                    && !panel.IsDisposed
                    && panel.IsHandleCreated
                    && panel.Handle == panelHandle)
                {
                    SyncNativeChildWindowSize(panel, panelHandle);
                    ScheduleNativeSizeSync(panel, panelHandle, generation);
                }
                return true;
            }
            catch (Exception ex)
            {
                var message = "VTK 初始化失败: " + ex.Message;
                var releaseErrors = ReleaseResourcesInternal(false);
                if (releaseErrors.Count > 0)
                {
                    message += "；" + string.Join("；", releaseErrors);
                }
                RecordError(message);
                return false;
            }
            finally
            {
                isInitializingNative = false;
            }
        }

        private bool IsNativeSurfaceReady(System.Windows.Forms.Panel panel)
        {
            return IsLoaded
                && IsVisible
                && VtkViewport.IsLoaded
                && VtkViewport.IsVisible
                && VtkViewport.ActualWidth > 0
                && VtkViewport.ActualHeight > 0
                && vtkHost.IsLoaded
                && vtkHost.IsVisible
                && vtkHost.ActualWidth > 0
                && vtkHost.ActualHeight > 0
                && panel.Width > 0
                && panel.Height > 0;
        }

        private void VtkPanel_SizeChanged(object? sender, EventArgs e)
        {
            TrySyncPanelNativeSize(sender as System.Windows.Forms.Panel);
        }

        private void VtkPanel_ClientSizeChanged(object? sender, EventArgs e)
        {
            TrySyncPanelNativeSize(sender as System.Windows.Forms.Panel);
        }

        private void TrySyncPanelNativeSize(System.Windows.Forms.Panel? panel)
        {
            if (panel == null || !Dispatcher.CheckAccess()) return;
            if (!IsVtkInitialized || vtkWrapper == null) return;
            if (!ReferenceEquals(vtkPanel, panel) || !ReferenceEquals(vtkHost.Child, panel)) return;
            if (panel.IsDisposed || !panel.IsHandleCreated) return;
            SyncNativeChildWindowSize(panel);
        }

        private void SyncNativeChildWindowSize(System.Windows.Forms.Panel panel)
        {
            if (!ReferenceEquals(vtkPanel, panel) || panel.IsDisposed || !panel.IsHandleCreated) return;
            SyncNativeChildWindowSize(panel, panel.Handle);
        }

        private void SyncNativeChildWindowSize(System.Windows.Forms.Panel panel, IntPtr panelHandle)
        {
            if (panelHandle == IntPtr.Zero) return;
            if (panel.IsDisposed || !panel.IsHandleCreated || panel.Handle != panelHandle) return;
            if (!ReferenceEquals(vtkPanel, panel) || !ReferenceEquals(vtkHost.Child, panel)) return;

            // ClientSize 已是物理像素，直接作为子窗口的物理像素尺寸，避免重复 DPI 缩放
            var clientSize = panel.ClientSize;
            int width = clientSize.Width;
            int height = clientSize.Height;
            if (width <= 0 || height <= 0) return;

            IntPtr child = IntPtr.Zero;
            while ((child = FindWindowEx(panelHandle, child, VtkChildWindowClassName, null)) != IntPtr.Zero)
            {
                if (GetParent(child) != panelHandle) continue;
                uint processId = 0;
                GetWindowThreadProcessId(child, out processId);
                if (processId != (uint)Environment.ProcessId) continue;

                if (!SetWindowPos(child, IntPtr.Zero, 0, 0, width, height, SwpNoZOrder | SwpNoActivate))
                {
                    int error = Marshal.GetLastWin32Error();
                    string message = $"调整 3D 视图原生窗口尺寸失败（Win32 错误 {error}）。";
                    bool changed = !hasNativeSizeSyncError
                        || !string.Equals(nativeSizeSyncErrorMessage, message, StringComparison.Ordinal);
                    hasNativeSizeSyncError = true;
                    nativeSizeSyncErrorMessage = message;
                    lastError = message;
                    if (changed)
                    {
                        SetStatus(message, true);
                    }
                }
                else
                {
                    ClearNativeSizeSyncError();
                }
            }
        }

        private void ClearNativeSizeSyncError()
        {
            if (!hasNativeSizeSyncError) return;
            hasNativeSizeSyncError = false;
            var previous = nativeSizeSyncErrorMessage;
            nativeSizeSyncErrorMessage = null;
            if (previous != null && string.Equals(lastError, previous, StringComparison.Ordinal))
            {
                lastError = null;
            }
        }

        private void ShowSuccessStatusPreservingNativeSizeError(string message, bool clearLastError)
        {
            if (hasNativeSizeSyncError && !string.IsNullOrEmpty(nativeSizeSyncErrorMessage))
            {
                lastError = nativeSizeSyncErrorMessage;
                SetStatus(nativeSizeSyncErrorMessage, true);
                return;
            }

            if (clearLastError) lastError = null;
            SetStatus(message, false);
        }

        private void ScheduleNativeSizeSync(System.Windows.Forms.Panel panel, IntPtr panelHandle, long generation)
        {
            ScheduleOnUi(() =>
            {
                if (generation != lifecycleGeneration) return;
                if (!IsVtkInitialized || vtkWrapper == null) return;
                if (!ReferenceEquals(vtkPanel, panel) || !ReferenceEquals(vtkHost.Child, panel)) return;
                if (panel.IsDisposed || !panel.IsHandleCreated || panel.Handle != panelHandle) return;
                SyncNativeChildWindowSize(panel, panelHandle);
            }, DispatcherPriority.Loaded);
        }

        private void ApplyModel(List<DrawAxisDimension> orderedAxes)
        {
            if (!IsVtkInitialized || vtkWrapper == null) return;
            var wrapper = vtkWrapper;

            try
            {
                wrapper.ResetModel();
                foreach (var axis in orderedAxes)
                {
                    wrapper.UpdateParameters(
                        axis.BaseWidth,
                        axis.BaseInnerDiameter,
                        axis.BaseOuterDiameter,
                        axis.IsInnerTapered,
                        axis.IsOuterTapered,
                        axis.SmallEndInnerDiameter,
                        axis.SmallEndOuterDiameter,
                        axis.IsDirectionInnerLChecked,
                        axis.IsDirectionInnerRChecked,
                        axis.IsDirectionOuterLChecked,
                        axis.IsDirectionOuterRChecked,
                        axis.IsPeccentricshaft,
                        axis.EccentricDiameter,
                        axis.Phase,
                        axis.BaseIndex
                    );
                }

                renderedSectionCount = orderedAxes.Count;
                wrapper.RequestRender();
                hasPendingModelUpdate = false;
                hasPendingInitialize = false;
                ShowSuccessStatusPreservingNativeSizeError(
                    $"已更新 3D 模型（共 {orderedAxes.Count} 段）。",
                    true);
                StartRenderTimer();
            }
            catch (Exception ex)
            {
                var message = "更新 3D 模型失败: " + ex.Message;
                StopRenderTimer();
                renderedSectionCount = 0;
                hasPendingModelUpdate = false;
                hasPendingInitialize = false;
                var releaseErrors = ReleaseResourcesInternal(false);
                if (releaseErrors.Count > 0)
                {
                    message += "；" + string.Join("；", releaseErrors);
                }
                RecordError(message);
            }
        }

        private void HandleEmptyAxis()
        {
            StopRenderTimer();
            hasPendingModelUpdate = false;
            hasPendingInitialize = false;
            renderedSectionCount = 0;

            string? resetError = TryResetNativeModel();
            if (resetError != null)
            {
                var releaseErrors = ReleaseResourcesInternal(false);
                if (releaseErrors.Count > 0)
                {
                    resetError += "；" + string.Join("；", releaseErrors);
                }
                RecordError(resetError);
                return;
            }

            ShowSuccessStatusPreservingNativeSizeError("当前没有轴段数据，3D 模型为空。", true);
        }

        private void HandleValidationError(string message)
        {
            StopRenderTimer();
            hasPendingModelUpdate = false;
            hasPendingInitialize = false;
            renderedSectionCount = 0;

            string? resetError = TryResetNativeModel();
            if (resetError != null)
            {
                var releaseErrors = ReleaseResourcesInternal(false);
                message += "；" + resetError;
                if (releaseErrors.Count > 0)
                {
                    message += "；" + string.Join("；", releaseErrors);
                }
            }

            RecordError(message);
        }

        private string? TryResetNativeModel()
        {
            if (!IsVtkInitialized || vtkWrapper == null) return null;
            var wrapper = vtkWrapper;
            try
            {
                wrapper.ResetModel();
                wrapper.RequestRender();
                return null;
            }
            catch (Exception ex)
            {
                return "清空 3D 模型失败: " + ex.Message;
            }
        }

        private void RenderTimer_Tick(object? sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess()) return;

            if (!CanRunRenderTimer())
            {
                StopRenderTimer();
                return;
            }

            var wrapper = vtkWrapper;
            if (wrapper == null)
            {
                StopRenderTimer();
                return;
            }

            try
            {
                wrapper.RequestRender();
            }
            catch (Exception ex)
            {
                var message = "3D 渲染失败: " + ex.Message;
                StopRenderTimer();
                var releaseErrors = ReleaseResourcesInternal(false);
                if (releaseErrors.Count > 0)
                {
                    message += "；" + string.Join("；", releaseErrors);
                }
                RecordError(message);
            }
        }

        private void StartRenderTimer()
        {
            try
            {
                if (!CanRunRenderTimer()) return;
                if (!renderTimer.IsEnabled)
                {
                    renderTimer.Start();
                }
            }
            catch (Exception ex)
            {
                StopRenderTimer();
                RecordError("启动 3D 渲染定时器失败: " + ex.Message);
            }
        }

        private void StopRenderTimer(List<string>? errors = null)
        {
            try
            {
                renderTimer.Stop();
            }
            catch (Exception ex)
            {
                if (errors != null)
                {
                    errors.Add("停止渲染定时器失败: " + ex.Message);
                }
            }
        }

        private List<string> ReleaseResourcesInternal(bool updateStatus)
        {
            lifecycleGeneration++;
            AbortPendingOperations();
            hasDeferredFlush = false;
            hasPendingModelUpdate = false;
            hasPendingInitialize = false;

            var errors = new List<string>();
            StopRenderTimer(errors);
            ReleaseNativeResources(errors);
            renderedSectionCount = 0;

            if (errors.Count > 0)
            {
                var message = "释放 3D 资源失败: " + string.Join("；", errors);
                lastError = message;
                if (updateStatus) SetStatus(message, true);
            }
            else if (updateStatus)
            {
                if (!string.IsNullOrEmpty(lastError))
                {
                    SetStatus(lastError, true);
                }
                else
                {
                    SetStatus("3D 资源已释放。", false);
                }
            }

            return errors;
        }

        private void ReleaseNativeResources(List<string> errors)
        {
            var panelForEvents = vtkPanel;
            if (panelForEvents != null)
            {
                try
                {
                    panelForEvents.SizeChanged -= VtkPanel_SizeChanged;
                    panelForEvents.ClientSizeChanged -= VtkPanel_ClientSizeChanged;
                }
                catch (Exception ex)
                {
                    errors.Add("解除渲染面板尺寸事件失败: " + ex.Message);
                }
            }

            var wrapper = vtkWrapper;
            vtkWrapper = null;
            if (wrapper != null)
            {
                try
                {
                    wrapper.StopEventLoop();
                }
                catch (Exception ex)
                {
                    errors.Add("停止 VTK 事件循环失败: " + ex.Message);
                }

                try
                {
                    wrapper.Cleanup();
                }
                catch (Exception ex)
                {
                    errors.Add("清理 VTK 资源失败: " + ex.Message);
                }

                try
                {
                    wrapper.Dispose();
                }
                catch (Exception ex)
                {
                    errors.Add("释放 VTK 对象失败: " + ex.Message);
                }
            }

            try
            {
                if (vtkHost != null)
                {
                    vtkHost.Child = null;
                }
            }
            catch (Exception ex)
            {
                errors.Add("清空渲染宿主失败: " + ex.Message);
            }

            var panel = vtkPanel;
            vtkPanel = null;
            if (panel != null)
            {
                try
                {
                    if (!panel.IsDisposed)
                    {
                        panel.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    errors.Add("释放渲染面板失败: " + ex.Message);
                }
            }

            hasNativeSizeSyncError = false;
            nativeSizeSyncErrorMessage = null;
            isVtkInitialized = false;
        }

        private void ScheduleDeferredFlush()
        {
            if (hasDeferredFlush) return;
            hasDeferredFlush = true;
            ScheduleOnUi(() =>
            {
                hasDeferredFlush = false;
                TryFlushPendingWork(false);
            }, DispatcherPriority.Loaded);
        }

        private void ScheduleOnUi(Action action, DispatcherPriority priority = DispatcherPriority.Normal)
        {
            if (action == null) return;
            try
            {
                long generation = lifecycleGeneration;
                DispatcherOperation? operation = null;
                Action callback = () =>
                {
                    UntrackOperation(operation);
                    if (generation != lifecycleGeneration) return;
                    try
                    {
                        action();
                    }
                    catch (Exception ex)
                    {
                        RecordError("3D 页面调度异常: " + ex.Message);
                    }
                };
                operation = Dispatcher.BeginInvoke(callback, priority);
                TrackOperation(operation);
            }
            catch (Exception ex)
            {
                lastError = "3D 页面调度失败: " + ex.Message;
            }
        }

        private void TrackOperation(DispatcherOperation operation)
        {
            if (operation == null) return;
            lock (pendingOperationsGate)
            {
                pendingOperations.Add(operation);
            }
        }

        private void UntrackOperation(DispatcherOperation? operation)
        {
            if (operation == null) return;
            lock (pendingOperationsGate)
            {
                pendingOperations.Remove(operation);
            }
        }

        private void AbortPendingOperations()
        {
            DispatcherOperation[] operations;
            lock (pendingOperationsGate)
            {
                operations = pendingOperations.ToArray();
                pendingOperations.Clear();
            }

            foreach (var operation in operations)
            {
                try
                {
                    if (operation != null && operation.Status == DispatcherOperationStatus.Pending)
                    {
                        operation.Abort();
                    }
                }
                catch
                {
                    // 代际校验仍会阻止迟到回调重新创建资源
                }
            }
        }

        private void RecordError(string message)
        {
            lastError = message;
            SetStatus(message, true);
        }

        private void SetStatus(string message, bool isError)
        {
            if (!Dispatcher.CheckAccess())
            {
                try
                {
                    Dispatcher.BeginInvoke(new Action(() => SetStatus(message, isError)));
                }
                catch
                {
                    // 关闭/卸载期间无法更新界面时保留 LastError
                }
                return;
            }

            if (ModelStatusText == null) return;
            ModelStatusText.Text = message ?? string.Empty;
            ModelStatusText.SetResourceReference(
                TextBlock.ForegroundProperty,
                isError ? "ShellExitTextPressedBrush" : "ShellTextBrush");
        }
    }

    public class PerfectShaft : Test3DPage
    {
        public PerfectShaft()
        {
        }
    }
}
