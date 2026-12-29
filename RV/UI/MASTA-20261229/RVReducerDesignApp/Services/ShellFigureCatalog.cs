using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 一个来自原对象 mExamplePageGrid / mPropertyGrid 的原始 Image 图例条目。
    /// 只保存原 Image 引用与标题，不复制、不搬动、不替换原 Image / Grid / Canvas，也不生成新图。
    /// </summary>
    public sealed class ShellFigureEntry
    {
        public ShellFigureEntry(string title, Image sourceImage, CTANBasicContentPageObj ownerPage)
        {
            Title = title;
            SourceImage = sourceImage;
            OwnerPage = ownerPage;
        }

        public string Title { get; }
        public Image SourceImage { get; }
        public CTANBasicContentPageObj OwnerPage { get; }
        public string SourceDescription => SourceImage?.Source?.ToString() ?? string.Empty;
    }

    /// <summary>
    /// 当前对象的 2D 原图目录结果。WatchedImages 包含候选原图（即使当前 Source 为空），用于监听 Source 变化。
    /// </summary>
    public sealed class ShellFigureCatalogResult
    {
        public static ShellFigureCatalogResult Empty { get; } =
            new ShellFigureCatalogResult(Array.Empty<ShellFigureEntry>(), Array.Empty<Image>(), false, null);

        public ShellFigureCatalogResult(
            IReadOnlyList<ShellFigureEntry> entries,
            IReadOnlyList<Image> watchedImages,
            bool hasUnsupportedOriginalContent,
            FrameworkElement? unsupportedOriginalRoot)
        {
            Entries = entries;
            WatchedImages = watchedImages;
            HasUnsupportedOriginalContent = hasUnsupportedOriginalContent;
            UnsupportedOriginalRoot = unsupportedOriginalRoot;
        }

        public IReadOnlyList<ShellFigureEntry> Entries { get; }
        public IReadOnlyList<Image> WatchedImages { get; }
        public bool HasUnsupportedOriginalContent { get; }
        public FrameworkElement? UnsupportedOriginalRoot { get; }
        public bool HasAnyFigure => Entries.Count > 0 || HasUnsupportedOriginalContent;
    }

    /// <summary>
    /// 轻量只读图例目录：仅从真实对象已有的 mExamplePageGrid / mPropertyGrid 子 Image.Source 取图。
    /// 单对象取自身原图；总览对象按真实成员对象取原图（pair 太阳轮/行星轮，cy 针轮/A/B，whole 至少 5 张原图）。
    /// 无有效 Source 的对象返回空目录，由宿主隐藏 2D 页签。
    /// </summary>
    public static class ShellFigureCatalog
    {
        public static ShellFigureCatalogResult Build(CTANRVSet rvSet, CTANBasicContentPageObj? pageObject)
        {
            if (pageObject == null)
                return ShellFigureCatalogResult.Empty;

            IReadOnlyList<CTANBasicContentPageObj> owners = ResolveOwnerPages(rvSet, pageObject);
            var entries = new List<ShellFigureEntry>();
            var watchedImages = new List<Image>();
            var watchedSet = new HashSet<Image>();
            bool hasUnsupportedOriginalContent = false;
            FrameworkElement? unsupportedOriginalRoot = null;

            foreach (CTANBasicContentPageObj owner in owners)
            {
                if (owner == null)
                    continue;

                List<Image> exampleImages = CollectImages(owner.mExamplePageGrid, out bool exampleUnsupported);
                List<Image> propertyImages = CollectImages(owner.mPropertyGrid, out _);
                if (exampleUnsupported)
                {
                    hasUnsupportedOriginalContent = true;
                    if (unsupportedOriginalRoot == null)
                        unsupportedOriginalRoot = owner.mExamplePageGrid;
                }

                foreach (Image image in exampleImages)
                {
                    if (watchedSet.Add(image))
                        watchedImages.Add(image);
                }
                foreach (Image image in propertyImages)
                {
                    if (watchedSet.Add(image))
                        watchedImages.Add(image);
                }

                var validImages = new List<Image>();
                foreach (Image image in exampleImages)
                {
                    if (image.Source != null)
                        validImages.Add(image);
                }
                // mExamplePageGrid 是 2D 原图的真实宿主：只要它存在原 Image，就以当前 Source 为准
                // （Source=null 不视为有效图）；仅当示例网格完全没有 Image 时才回退读取属性网格中的原图。
                if (exampleImages.Count == 0)
                {
                    foreach (Image image in propertyImages)
                    {
                        if (image.Source != null)
                            validImages.Add(image);
                    }
                }

                string ownerTitle = ResolveOwnerDisplayName(rvSet, owner);
                for (int i = 0; i < validImages.Count; i++)
                {
                    string title = validImages.Count > 1
                        ? ownerTitle + " " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : ownerTitle;
                    entries.Add(new ShellFigureEntry(title, validImages[i], owner));
                }
            }

            return new ShellFigureCatalogResult(entries, watchedImages, hasUnsupportedOriginalContent, unsupportedOriginalRoot);
        }

        private static readonly string sComponentPackPrefix = CreateComponentPackPrefix();
        private static readonly Uri sComponentPackBaseUri = new Uri(sComponentPackPrefix, UriKind.Absolute);
        private static readonly ConditionalWeakTable<ImageSource, ResolvedViewSource> sResolvedViewSources =
            new ConditionalWeakTable<ImageSource, ResolvedViewSource>();

        private static string CreateComponentPackPrefix()
        {
            string? assemblyName = typeof(ShellFigureCatalog).Assembly.GetName().Name;
            if (string.IsNullOrWhiteSpace(assemblyName))
                assemblyName = "RVReducerDesignApp";
            return "pack://application:,,,/" + assemblyName + ";component/";
        }

        /// <summary>
        /// 解析并校验一个原 Image.Source。普通相对路径 Resource\... 在同一个 BitmapImage 上补组件 pack BaseUri；
        /// 前导 \Resource\... 等无法在不改写原 BitmapImage.UriSource 的情况下解析的源，只给 viewer 显示缓存
        /// 一份同组件嵌入资源的绝对 pack URI BitmapImage，原 Image.Source 引用与属性绑定保持不变。
        /// 解码/尺寸读取失败只返回错误文本，不向调用方抛出。
        /// </summary>
        public static bool TryPrepareImageSource(
            ImageSource? source,
            out double naturalWidth,
            out double naturalHeight,
            out string? error)
        {
            return TryResolveDisplaySource(source, out _, out naturalWidth, out naturalHeight, out error);
        }

        public static bool TryResolveDisplaySource(
            ImageSource? source,
            out ImageSource? displaySource,
            out double naturalWidth,
            out double naturalHeight,
            out string? error)
        {
            displaySource = null;
            naturalWidth = 0;
            naturalHeight = 0;
            error = null;
            if (source == null)
            {
                error = "当前图例没有可用的图片源。";
                return false;
            }

            try
            {
                ImageSource candidate = source;
                bool hasRelativeUri = false;
                string relativeOriginal = string.Empty;
                if (source is BitmapImage bitmapImage
                    && bitmapImage.UriSource is Uri uriSource
                    && !uriSource.IsAbsoluteUri)
                {
                    hasRelativeUri = true;
                    relativeOriginal = uriSource.OriginalString;
                }

                if (hasRelativeUri && HasLeadingSeparator(relativeOriginal))
                {
                    // 原 BitmapImage 的相对 UriSource 带前导分隔符，直接改 UriSource 不可靠；
                    // 不改原源，仅给 viewer 显示同组件 pack 资源缓存视图源。
                    if (!TryGetResolvedViewBitmap(source, relativeOriginal, out candidate, out error))
                        return false;
                }
                else if (hasRelativeUri)
                {
                    // 普通 Resource\...：在同一个 BitmapImage 实例上补组件 pack BaseUri，保留引用。
                    TryApplyComponentBaseUri(source as BitmapImage);
                }

                if (!TryReadDimensions(candidate, out naturalWidth, out naturalHeight, out string? readError))
                {
                    if (hasRelativeUri && !HasLeadingSeparator(relativeOriginal))
                    {
                        if (!TryGetResolvedViewBitmap(source, relativeOriginal, out candidate, out error))
                        {
                            error = readError;
                            return false;
                        }
                        if (!TryReadDimensions(candidate, out naturalWidth, out naturalHeight, out error))
                            return false;
                    }
                    else
                    {
                        error = readError;
                        return false;
                    }
                }

                displaySource = candidate;
                return true;
            }
            catch (Exception ex)
            {
                error = "无法加载原始图例图片：" + ex.Message;
                return false;
            }
        }

        public static ImageSource? ResolveDisplaySource(ImageSource? source)
        {
            if (source == null)
                return null;
            return TryResolveDisplaySource(source, out ImageSource? displaySource, out _, out _, out _)
                ? displaySource
                : null;
        }

        private static bool HasLeadingSeparator(string path)
        {
            return !string.IsNullOrEmpty(path) && (path[0] == '\\' || path[0] == '/');
        }

        private static void TryApplyComponentBaseUri(BitmapImage? bitmapImage)
        {
            if (bitmapImage == null || bitmapImage.IsFrozen)
                return;
            try
            {
                if (bitmapImage is IUriContext uriContext)
                {
                    Uri? currentBase = uriContext.BaseUri;
                    if (currentBase == null
                        || !currentBase.IsAbsoluteUri
                        || !string.Equals(currentBase.AbsoluteUri, sComponentPackBaseUri.AbsoluteUri, StringComparison.OrdinalIgnoreCase))
                    {
                        uriContext.BaseUri = sComponentPackBaseUri;
                    }
                }
            }
            catch
            {
                // 由后续尺寸读取/显示错误路径统一给出可读错误。
            }
        }

        private static bool TryGetResolvedViewBitmap(
            ImageSource sourceKey,
            string relativePath,
            out ImageSource resolved,
            out string? error)
        {
            error = null;
            if (sResolvedViewSources.TryGetValue(sourceKey, out ResolvedViewSource? cached) && cached != null)
            {
                resolved = cached.Source;
                return true;
            }
            try
            {
                string relative = relativePath.TrimStart('\\', '/').Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(relative))
                {
                    resolved = sourceKey;
                    error = "原始图例路径为空。";
                    return false;
                }
                var packBitmap = new BitmapImage();
                packBitmap.BeginInit();
                packBitmap.UriSource = new Uri(sComponentPackPrefix + relative, UriKind.Absolute);
                // 直接读取同一组件嵌入资源字节，不复制松散资源文件。
                packBitmap.CacheOption = BitmapCacheOption.OnLoad;
                packBitmap.EndInit();
                _ = packBitmap.Width;
                _ = packBitmap.Height;
                if (packBitmap.CanFreeze)
                    packBitmap.Freeze();
                sResolvedViewSources.Add(sourceKey, new ResolvedViewSource(packBitmap));
                resolved = packBitmap;
                return true;
            }
            catch (Exception ex)
            {
                resolved = sourceKey;
                error = "无法加载原始图例图片：" + ex.Message;
                return false;
            }
        }

        private static bool TryReadDimensions(
            ImageSource source,
            out double width,
            out double height,
            out string? error)
        {
            width = 0;
            height = 0;
            error = null;
            try
            {
                width = ReadNaturalWidth(source);
                height = ReadNaturalHeight(source);
                if (width <= 0 || height <= 0)
                {
                    error = "原始图例尺寸无效。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "无法加载原始图例图片：" + ex.Message;
                return false;
            }
        }

        private sealed class ResolvedViewSource
        {
            public ResolvedViewSource(ImageSource source)
            {
                Source = source;
            }

            public ImageSource Source { get; }
        }

        private static double ReadNaturalWidth(ImageSource source)
        {
            double width = source.Width;
            if (!double.IsNaN(width) && !double.IsInfinity(width) && width > 0)
                return width;
            if (source is BitmapSource bitmap && bitmap.PixelWidth > 0)
            {
                double dpi = bitmap.DpiX;
                return dpi > 0 ? bitmap.PixelWidth * 96.0 / dpi : bitmap.PixelWidth;
            }
            return 0;
        }

        private static double ReadNaturalHeight(ImageSource source)
        {
            double height = source.Height;
            if (!double.IsNaN(height) && !double.IsInfinity(height) && height > 0)
                return height;
            if (source is BitmapSource bitmap && bitmap.PixelHeight > 0)
            {
                double dpi = bitmap.DpiY;
                return dpi > 0 ? bitmap.PixelHeight * 96.0 / dpi : bitmap.PixelHeight;
            }
            return 0;
        }

        private static IReadOnlyList<CTANBasicContentPageObj> ResolveOwnerPages(
            CTANRVSet rvSet,
            CTANBasicContentPageObj pageObject)
        {
            var owners = new List<CTANBasicContentPageObj>();

            if (pageObject is CTANRVSet)
            {
                AddGearOwners(rvSet?.mInvGearPair, owners);
                AddCycloidOwners(rvSet?.mCycloidGearPair, owners);
                return owners;
            }

            if (pageObject is CTANInvGearPair invGearPair)
            {
                AddGearOwners(invGearPair, owners);
                return owners;
            }

            if (pageObject is CTANCycloidGearPair cycloidGearPair)
            {
                AddCycloidOwners(cycloidGearPair, owners);
                return owners;
            }

            owners.Add(pageObject);
            return owners;
        }

        private static void AddGearOwners(CTANInvGearPair? pair, List<CTANBasicContentPageObj> owners)
        {
            if (pair?.mGears == null)
                return;
            foreach (CTANInvGear gear in pair.mGears)
            {
                if (gear != null)
                    owners.Add(gear);
            }
        }

        private static void AddCycloidOwners(CTANCycloidGearPair? pair, List<CTANBasicContentPageObj> owners)
        {
            if (pair == null)
                return;
            if (pair.mGear != null)
                owners.Add(pair.mGear);
            if (pair.mCycloidPinionList != null)
            {
                foreach (CTANCycloidPinion pinion in pair.mCycloidPinionList)
                {
                    if (pinion != null)
                        owners.Add(pinion);
                }
            }
            // 支承轴承仅在其原 Image.Source 真实存在时才产出条目；初始 Source=null 不会成为有效图。
            if (pair.mSlewingBearingList != null)
            {
                foreach (CTANSlewingBearing bearing in pair.mSlewingBearingList)
                {
                    if (bearing != null)
                        owners.Add(bearing);
                }
            }
        }

        private static string ResolveOwnerDisplayName(CTANRVSet rvSet, CTANBasicContentPageObj owner)
        {
            string name = rvSet != null
                ? ShellNavigationCatalog.GetDisplayName(rvSet, owner)
                : owner.mTreeViewItem?.Header?.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name) || string.Equals(name, "未选择对象", StringComparison.Ordinal))
                name = owner.mTreeViewItem?.Header?.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
                name = owner.GetDataKey();
            if (string.IsNullOrWhiteSpace(name))
                name = "原始图例";
            return name;
        }

        private static List<Image> CollectImages(DependencyObject? root, out bool hasUnsupportedContent)
        {
            var images = new List<Image>();
            hasUnsupportedContent = false;
            if (root == null)
                return images;

            var visited = new HashSet<DependencyObject>();
            WalkImages(root, images, visited, ref hasUnsupportedContent);
            return images;
        }

        private static void WalkImages(
            DependencyObject node,
            List<Image> images,
            HashSet<DependencyObject> visited,
            ref bool hasUnsupportedContent)
        {
            if (node == null || !visited.Add(node))
                return;

            if (node is Image image)
            {
                images.Add(image);
                return;
            }

            if (node is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                {
                    if (child == null)
                        continue;
                    if (child is Image || child is Panel || child is Border
                        || child is ContentControl || child is Decorator)
                    {
                        WalkImages(child, images, visited, ref hasUnsupportedContent);
                    }
                    else
                    {
                        // 真实存在但暂不支持的原始图例控件：保留入口，不误隐藏对应的 2D 页签。
                        hasUnsupportedContent = true;
                    }
                }
                return;
            }

            if (node is Border border)
            {
                if (border.Child != null)
                    WalkImages(border.Child, images, visited, ref hasUnsupportedContent);
                return;
            }

            if (node is ContentControl contentControl)
            {
                if (contentControl.Content is DependencyObject content)
                    WalkImages(content, images, visited, ref hasUnsupportedContent);
                return;
            }

            if (node is Decorator decorator)
            {
                if (decorator.Child != null)
                    WalkImages(decorator.Child, images, visited, ref hasUnsupportedContent);
                return;
            }

            hasUnsupportedContent = true;
        }
    }
}
