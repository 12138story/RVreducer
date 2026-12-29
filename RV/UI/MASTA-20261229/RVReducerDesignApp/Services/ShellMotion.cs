using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 仅 RV 软件内的轻量界面动效与偏好：默认开启，不读取/修改 Windows 动画设置。
    /// 偏好仅保存到隔离工作副本的 .ui-state/motion.json（不触碰 appearance.json）。
    /// 本服务同时提供 V3a 页面/面板/列宽动画原语，V3b 的 hover/Expander 可复用同一缓动与模式。
    /// </summary>
    public static class ShellMotion
    {
        public const string StateDirectoryName = ".ui-state";
        public const string StateFileName = "motion.json";
        public const string StateFileRelativePath = StateDirectoryName + "/" + StateFileName;
        public const int PageTransitionMs = 190;
        public const int PanelRevealMs = 240;
        public const int AssistantColumnMs = 230;
        public const int SearchRevealMs = 190;
        public const int AppearanceRevealMs = 190;
        public const int ExitFadeMs = 120;

        private static readonly object sPrefSync = new object();
        private static bool sInitialized;
        private static bool sEnabled = true;

        private static readonly object sElementSync = new object();
        private static readonly Dictionary<UIElement, ElementMotionState> sElementStates = new();

        public static bool IsEnabled
        {
            get
            {
                lock (sPrefSync)
                    return sEnabled;
            }
        }

        /// <summary>读取持久化偏好；缺失、坏 JSON、路径不安全或不可读时默认开启。</summary>
        public static void Initialize()
        {
            lock (sPrefSync)
            {
                if (sInitialized)
                    return;
                sInitialized = true;
                sEnabled = TryLoadEnabled() ?? true;
            }
        }

        public static bool TrySetEnabled(bool enabled)
        {
            return TrySetEnabled(enabled, out _);
        }

        /// <summary>
        /// 立即更新本次会话设置并尽量持久化。写入失败时保留会话设置，返回 false 并给出可理解提示。
        /// </summary>
        public static bool TrySetEnabled(bool enabled, out string message)
        {
            lock (sPrefSync)
            {
                sInitialized = true;
                sEnabled = enabled;
            }

            bool saved = TrySaveEnabled(enabled);
            if (saved)
            {
                message = enabled ? "轻动效已开启并保存。" : "轻动效已关闭并保存。";
                return true;
            }

            message = enabled
                ? "轻动效已在本软件本次会话开启，但未能保存偏好；下次打开将使用上次设置。"
                : "轻动效已在本软件本次会话关闭，但未能保存偏好；下次打开将使用上次设置。";
            return false;
        }

        /// <summary>V3b 可复用的缓动曲线创建：KeySpline(.2,.75,.25,1)。</summary>
        public static DoubleAnimationUsingKeyFrames CreateEaseDoubleAnimation(double from, double to, int durationMs)
        {
            int ms = Math.Max(0, durationMs);
            var animation = new DoubleAnimationUsingKeyFrames
            {
                Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
                FillBehavior = FillBehavior.HoldEnd
            };
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(from, KeyTime.FromPercent(0)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(
                to,
                KeyTime.FromPercent(1),
                new KeySpline(0.2, 0.75, 0.25, 1)));
            return animation;
        }

        public static GridLengthAnimation CreateGridLengthAnimation(double from, double to, int durationMs)
        {
            return new GridLengthAnimation
            {
                From = from,
                To = to,
                Duration = new Duration(TimeSpan.FromMilliseconds(Math.Max(0, durationMs))),
                FillBehavior = FillBehavior.HoldEnd
            };
        }

        /// <summary>页面/面板淡入并上移归位；保留目标原有 RenderTransform，结束后恢复原样。</summary>
        public static void FadeSlideIn(
            UIElement? element,
            double fromOpacity = 0,
            double fromX = 0,
            double fromY = 6,
            int durationMs = PageTransitionMs,
            Action? completed = null)
        {
            if (element == null)
                return;
            if (!IsEnabled)
            {
                CancelElementMotion(element, resetToVisible: true);
                return;
            }
            StartMotion(element, fromOpacity, 1, fromX, fromY, 0, 0, durationMs, completed);
        }

        /// <summary>面板淡出并小幅位移；不再可交互由调用方立即设置 IsHitTestVisible=false，结束后再真正收起。</summary>
        public static void FadeSlideOut(
            UIElement? element,
            double toX,
            double toY,
            int durationMs = ExitFadeMs,
            Action? completed = null)
        {
            if (element == null)
            {
                completed?.Invoke();
                return;
            }
            if (!IsEnabled)
            {
                CancelElementMotion(element, resetToVisible: false);
                element.Opacity = 0;
                completed?.Invoke();
                return;
            }

            double fromOpacity = element.Opacity;
            if (double.IsNaN(fromOpacity) || double.IsInfinity(fromOpacity))
                fromOpacity = 1;
            double fromX = 0;
            double fromY = 0;
            lock (sElementSync)
            {
                if (sElementStates.TryGetValue(element, out ElementMotionState? state))
                {
                    fromX = state.Translate.X;
                    fromY = state.Translate.Y;
                }
            }
            StartMotion(element, fromOpacity, 0, fromX, fromY, toX, toY, durationMs, completed);
        }

        /// <summary>立即取消目标当前动画并恢复 opacity=1 / 原有 RenderTransform；不留下残留时钟。</summary>
        public static void CancelElementMotion(UIElement? element, bool resetToVisible = true)
        {
            if (element == null)
                return;
            ElementMotionState? state;
            lock (sElementSync)
            {
                if (sElementStates.TryGetValue(element, out state))
                {
                    state.Version++;
                    sElementStates.Remove(element);
                }
            }
            if (state != null)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                state.Translate.BeginAnimation(TranslateTransform.XProperty, null);
                state.Translate.BeginAnimation(TranslateTransform.YProperty, null);
                RestoreElementTransform(element, state);
            }
            if (resetToVisible)
                element.Opacity = 1.0;
        }

        /// <summary>关闭或关闭偏好时清理全部元素动画并恢复正确可见状态。</summary>
        public static void CancelAllElementMotions()
        {
            List<UIElement> elements;
            lock (sElementSync)
            {
                elements = new List<UIElement>(sElementStates.Keys);
            }
            foreach (UIElement element in elements)
                CancelElementMotion(element, resetToVisible: true);
        }

        /// <summary>供自定义 GridLengthAnimation 使用，等比近似 cubic-bezier(.2,.75,.25,1)。</summary>
        public static double EvaluateEaseOut(double progress)
        {
            if (progress <= 0)
                return 0;
            if (progress >= 1)
                return 1;
            double lo = 0;
            double hi = 1;
            for (int i = 0; i < 24; i++)
            {
                double mid = (lo + hi) / 2.0;
                double x = Bezier(mid, 0.2, 0.25);
                if (x < progress)
                    lo = mid;
                else
                    hi = mid;
            }
            double t = (lo + hi) / 2.0;
            return Bezier(t, 0.75, 1.0);
        }

        private static double Bezier(double t, double p1, double p2)
        {
            double u = 1.0 - t;
            return 3.0 * u * u * t * p1 + 3.0 * u * t * t * p2 + t * t * t;
        }

        private static void StartMotion(
            UIElement element,
            double fromOpacity,
            double toOpacity,
            double fromX,
            double fromY,
            double toX,
            double toY,
            int durationMs,
            Action? completed)
        {
            ElementMotionState state;
            lock (sElementSync)
            {
                if (!sElementStates.TryGetValue(element, out ElementMotionState? existing) || existing == null)
                {
                    state = new ElementMotionState
                    {
                        OriginalTransform = element.RenderTransform,
                        OriginalOrigin = element.RenderTransformOrigin
                    };
                    var group = new TransformGroup();
                    if (state.OriginalTransform != null && !state.OriginalTransform.Value.IsIdentity)
                    {
                        Transform copy = (Transform)state.OriginalTransform.CloneCurrentValue();
                        group.Children.Add(copy);
                    }
                    state.Translate = new TranslateTransform();
                    group.Children.Add(state.Translate);
                    sElementStates[element] = state;
                    element.RenderTransform = group;
                }
                else
                {
                    state = existing;
                }
                state.Version++;
                state.ActiveVersion = state.Version;
            }

            int version = state.ActiveVersion;
            element.BeginAnimation(UIElement.OpacityProperty, null);
            state.Translate.BeginAnimation(TranslateTransform.XProperty, null);
            state.Translate.BeginAnimation(TranslateTransform.YProperty, null);

            // 基准值放在终点，动画被移除时不会闪回旧值。
            element.Opacity = toOpacity;
            state.Translate.X = toX;
            state.Translate.Y = toY;

            if (durationMs <= 0)
            {
                CompleteMotion(element, state, version, toOpacity, completed);
                return;
            }

            DoubleAnimationUsingKeyFrames opacityAnimation = CreateEaseDoubleAnimation(fromOpacity, toOpacity, durationMs);
            DoubleAnimationUsingKeyFrames xAnimation = CreateEaseDoubleAnimation(fromX, toX, durationMs);
            DoubleAnimationUsingKeyFrames yAnimation = CreateEaseDoubleAnimation(fromY, toY, durationMs);
            opacityAnimation.Completed += (_, _) =>
                CompleteMotion(element, state, version, toOpacity, completed);

            state.Translate.BeginAnimation(TranslateTransform.XProperty, xAnimation, HandoffBehavior.SnapshotAndReplace);
            state.Translate.BeginAnimation(TranslateTransform.YProperty, yAnimation, HandoffBehavior.SnapshotAndReplace);
            element.BeginAnimation(UIElement.OpacityProperty, opacityAnimation, HandoffBehavior.SnapshotAndReplace);
        }

        private static void CompleteMotion(
            UIElement element,
            ElementMotionState state,
            int version,
            double finalOpacity,
            Action? completed)
        {
            lock (sElementSync)
            {
                if (!sElementStates.TryGetValue(element, out ElementMotionState? current)
                    || !ReferenceEquals(current, state)
                    || state.ActiveVersion != version)
                    return;
                state.Version++;
                sElementStates.Remove(element);
            }

            element.BeginAnimation(UIElement.OpacityProperty, null);
            state.Translate.BeginAnimation(TranslateTransform.XProperty, null);
            state.Translate.BeginAnimation(TranslateTransform.YProperty, null);
            element.Opacity = finalOpacity;
            RestoreElementTransform(element, state);
            completed?.Invoke();
        }

        private static void RestoreElementTransform(UIElement element, ElementMotionState state)
        {
            element.RenderTransform = state.OriginalTransform;
            element.RenderTransformOrigin = state.OriginalOrigin;
        }

        private sealed class ElementMotionState
        {
            public Transform? OriginalTransform;
            public Point OriginalOrigin;
            public TranslateTransform Translate = new TranslateTransform();
            public int Version;
            public int ActiveVersion;
        }

        private static bool? TryLoadEnabled()
        {
            try
            {
                string? root = TryFindWorkspaceRoot();
                if (root == null)
                    return null;
                if (!TryGetSafeStatePaths(root, out _, out string file))
                    return null;
                if (!File.Exists(file))
                    return null;
                string json = File.ReadAllText(file, Encoding.UTF8);
                using JsonDocument document = JsonDocument.Parse(json);
                JsonElement rootElement = document.RootElement;
                if (rootElement.ValueKind != JsonValueKind.Object)
                    return null;
                if (!rootElement.TryGetProperty("enabled", out JsonElement enabledElement)
                    || enabledElement.ValueKind != JsonValueKind.True && enabledElement.ValueKind != JsonValueKind.False)
                    return null;
                return enabledElement.GetBoolean();
            }
            catch
            {
                return null;
            }
        }

        private static bool TrySaveEnabled(bool enabled)
        {
            string? tempPath = null;
            try
            {
                string? root = TryFindWorkspaceRoot();
                if (root == null)
                    return false;
                if (!TryGetSafeStatePaths(root, out string stateDirectory, out string targetPath))
                    return false;
                if (!Directory.Exists(stateDirectory))
                    Directory.CreateDirectory(stateDirectory);
                if (!TryGetSafeStatePaths(root, out stateDirectory, out targetPath))
                    return false;
                if (IsReparsePointOrLink(stateDirectory) || IsReparsePointOrLink(targetPath))
                    return false;

                tempPath = targetPath + ".tmp";
                if (IsReparsePointOrLink(tempPath))
                    return false;
                string json = JsonSerializer.Serialize(
                    new Dictionary<string, bool> { ["enabled"] = enabled },
                    new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(tempPath, json + Environment.NewLine, new UTF8Encoding(false));
                File.Move(tempPath, targetPath, true);
                tempPath = null;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (tempPath != null)
                {
                    try
                    {
                        if (File.Exists(tempPath))
                            File.Delete(tempPath);
                    }
                    catch
                    {
                        // 清理临时文件失败不影响调用方反馈。
                    }
                }
            }
        }

        private static string? TryFindWorkspaceRoot()
        {
            string? directory = AppContext.BaseDirectory;
            for (int depth = 0; depth < 16 && !string.IsNullOrEmpty(directory); depth++)
            {
                string candidate = Path.GetFullPath(directory!);
                if (File.Exists(Path.Combine(candidate, "RVReducerBasic.sln"))
                    && File.Exists(Path.Combine(candidate, "RVReducerDesignApp", "RVReducerDesignApp.csproj")))
                    return candidate;
                DirectoryInfo? parent = Directory.GetParent(candidate);
                directory = parent?.FullName;
            }
            return null;
        }

        private static bool TryGetSafeStatePaths(string root, out string stateDirectory, out string targetPath)
        {
            stateDirectory = string.Empty;
            targetPath = string.Empty;
            string rootFull = Path.GetFullPath(root);
            if (IsReparsePointOrLink(rootFull))
                return false;

            string rootPrefix = rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string stateDir = Path.GetFullPath(Path.Combine(rootFull, StateDirectoryName));
            string target = Path.GetFullPath(Path.Combine(stateDir, StateFileName));
            string statePrefix = stateDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!stateDir.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                || !target.StartsWith(statePrefix, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetDirectoryName(stateDir), rootFull, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetDirectoryName(target), stateDir, StringComparison.OrdinalIgnoreCase))
                return false;
            if (IsReparsePointOrLink(stateDir) || IsReparsePointOrLink(target))
                return false;
            stateDirectory = stateDir;
            targetPath = target;
            return true;
        }

        private static bool IsReparsePointOrLink(string path)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path))
                    return false;
                FileAttributes attributes = File.GetAttributes(path);
                return (attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return true;
            }
        }
    }

    /// <summary>列宽 GridLength 的可控轻量动画（230ms 助手面板让位/收起），使用统一 ease-out。</summary>
    public sealed class GridLengthAnimation : AnimationTimeline
    {
        public static readonly DependencyProperty FromProperty =
            DependencyProperty.Register(
                nameof(From),
                typeof(double),
                typeof(GridLengthAnimation),
                new PropertyMetadata(0.0));

        public static readonly DependencyProperty ToProperty =
            DependencyProperty.Register(
                nameof(To),
                typeof(double),
                typeof(GridLengthAnimation),
                new PropertyMetadata(0.0));

        public double From
        {
            get => (double)GetValue(FromProperty);
            set => SetValue(FromProperty, value);
        }

        public double To
        {
            get => (double)GetValue(ToProperty);
            set => SetValue(ToProperty, value);
        }

        public override Type TargetPropertyType => typeof(GridLength);

        protected override Freezable CreateInstanceCore()
        {
            return new GridLengthAnimation();
        }

        public override object GetCurrentValue(
            object defaultOriginValue,
            object defaultDestinationValue,
            AnimationClock animationClock)
        {
            double progress = animationClock.CurrentProgress ?? 1.0;
            double eased = ShellMotion.EvaluateEaseOut(progress);
            return new GridLength(From + (To - From) * eased, GridUnitType.Pixel);
        }
    }
}
