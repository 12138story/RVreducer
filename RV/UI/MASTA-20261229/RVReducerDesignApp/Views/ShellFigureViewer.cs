using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace RVReducerDesignApp
{
    /// <summary>
    /// 现有静态 2D 原图查看器：只绑定原对象已有 Image.Source 引用，不生成/不重绘图，不搬动原 Image/Grid/Canvas。
    /// 默认按可用视口完整适配；支持适合窗口、100%、缩放与内部滚动；手动缩放保留到当前对象页，换图复位。
    /// </summary>
    public sealed class ShellFigureViewer : UserControl
    {
        public const string DefaultFigureCaption = "原始参数示意图，不随当前参数更新";

        private const double StagePadding = 12.0;
        private const double MinScale = 0.02;
        private const double MaxScale = 8.0;

        private readonly ComboBox mSelector;
        private readonly Button mFitButton;
        private readonly Button mActualSizeButton;
        private readonly Button mZoomInButton;
        private readonly Button mZoomOutButton;
        private readonly TextBlock mZoomText;
        private readonly TextBlock mTitleText;
        private readonly TextBlock mCaptionText;
        private readonly Border mMessagePanel;
        private readonly TextBlock mMessageText;
        private readonly ScrollViewer mFallbackScrollViewer;
        private readonly Border mFallbackHost;
        private readonly ScrollViewer mScrollViewer;
        private readonly Border mStage;
        private readonly Image mFigureImage;

        private IReadOnlyList<ShellFigureEntry> mEntries = Array.Empty<ShellFigureEntry>();
        private ShellFigureEntry? mSelectedEntry;
        private CTANBasicContentPageObj? mCurrentPageObject;
        private string mCurrentPageDisplayName = string.Empty;
        private bool mHasUnsupportedOriginalContent;
        private FrameworkElement? mOriginalFallbackRoot;
        private ImageSource? mLastAppliedSource;
        private ImageSource? mValidatedSource;
        private double mNaturalWidth;
        private double mNaturalHeight;
        private bool mFitMode = true;
        private double mScale = 1.0;
        private bool mUpdatingControls;
        private bool mFitRefreshScheduled;

        public ShellFigureViewer()
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Padding = new Thickness(0);
            var root = new Grid
            {
                Background = Brushes.White,
                ClipToBounds = true,
                SnapsToDevicePixels = true,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            // 顶部主题工具条
            var toolbarBorder = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 8, 12, 6)
            };
            toolbarBorder.SetResourceReference(Border.BackgroundProperty, "ShellWorkflowBarBrush");
            toolbarBorder.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            Grid.SetRow(toolbarBorder, 0);
            root.Children.Add(toolbarBorder);

            var toolbarPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            toolbarBorder.Child = toolbarPanel;

            mSelector = new ComboBox
            {
                Name = "FigureSelector",
                MinWidth = 150,
                MaxWidth = 300,
                Margin = new Thickness(0, 0, 10, 6),
                VerticalAlignment = VerticalAlignment.Center,
                DisplayMemberPath = "Title"
            };
            mSelector.SetResourceReference(FrameworkElement.StyleProperty, "ShellAssistantComboBoxStyle");
            mSelector.SelectionChanged += FigureSelector_SelectionChanged;
            toolbarPanel.Children.Add(mSelector);

            mFitButton = CreateToolbarButton("FitButton", "适合窗口", FitButton_Click);
            mActualSizeButton = CreateToolbarButton("ActualSizeButton", "100%", ActualSizeButton_Click);
            mZoomInButton = CreateToolbarButton("ZoomInButton", "放大", ZoomInButton_Click);
            mZoomOutButton = CreateToolbarButton("ZoomOutButton", "缩小", ZoomOutButton_Click);
            toolbarPanel.Children.Add(mFitButton);
            toolbarPanel.Children.Add(mActualSizeButton);
            toolbarPanel.Children.Add(mZoomInButton);
            toolbarPanel.Children.Add(mZoomOutButton);

            mZoomText = new TextBlock
            {
                Name = "FigureZoomText",
                Text = "100%",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 6)
            };
            mZoomText.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            mZoomText.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            toolbarPanel.Children.Add(mZoomText);

            // 白底图纸舞台；深色主题下仍保持白纸白底。
            mStage = new Border
            {
                Name = "FigureStage",
                Background = Brushes.White,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(12, 10, 12, 8),
                ClipToBounds = true
            };
            mStage.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            Grid.SetRow(mStage, 1);
            root.Children.Add(mStage);

            var stageLayers = new Grid
            {
                Name = "FigureStageLayers",
                Background = Brushes.White
            };
            mStage.Child = stageLayers;

            mScrollViewer = new ScrollViewer
            {
                Name = "FigureScrollViewer",
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                CanContentScroll = false,
                Focusable = false,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            mScrollViewer.SizeChanged += FigureViewport_SizeChanged;
            stageLayers.Children.Add(mScrollViewer);

            var stageContent = new Grid
            {
                Name = "FigureStageContent",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent
            };
            mFigureImage = new Image
            {
                Name = "FigureImage",
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(mFigureImage, BitmapScalingMode.HighQuality);
            stageContent.Children.Add(mFigureImage);

            mScrollViewer.Content = stageContent;

            // 不支持的非 Image 原始图例控件：保留真实原根对象入口，不搬动其子元素。
            mFallbackScrollViewer = new ScrollViewer
            {
                Name = "FigureFallbackScrollViewer",
                Background = Brushes.White,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                CanContentScroll = false,
                Focusable = false,
                Visibility = Visibility.Collapsed
            };
            mFallbackHost = new Border
            {
                Name = "FigureFallbackHost",
                Background = Brushes.White,
                Padding = new Thickness(12)
            };
            mFallbackScrollViewer.Content = mFallbackHost;
            stageLayers.Children.Add(mFallbackScrollViewer);

            mMessagePanel = new Border
            {
                Name = "FigureMessagePanel",
                Background = Brushes.White,
                Padding = new Thickness(18),
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            mMessageText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460,
                TextAlignment = TextAlignment.Center
            };
            mMessageText.SetResourceReference(TextBlock.ForegroundProperty, "ShellDataIslandInkBrush");
            mMessageText.SetResourceReference(TextBlock.FontSizeProperty, "ShellBaseFontSize");
            mMessagePanel.Child = mMessageText;
            stageLayers.Children.Add(mMessagePanel);

            // 底部零件名与固定说明
            var footer = new StackPanel
            {
                Margin = new Thickness(12, 0, 12, 10)
            };
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            mTitleText = new TextBlock
            {
                Name = "FigureTitleText",
                Text = string.Empty,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            mTitleText.SetResourceReference(TextBlock.ForegroundProperty, "ShellDataIslandInkBrush");
            mTitleText.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            footer.Children.Add(mTitleText);

            mCaptionText = new TextBlock
            {
                Name = "FigureCaptionText",
                Text = DefaultFigureCaption,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            mCaptionText.SetResourceReference(TextBlock.ForegroundProperty, "ShellDataIslandMutedBrush");
            mCaptionText.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            footer.Children.Add(mCaptionText);

            SizeChanged += FigureViewer_SizeChanged;
            Loaded += (_, _) =>
            {
                if (mFitMode)
                    ScheduleFitRefresh();
            };
        }

        private Button CreateToolbarButton(string name, string content, RoutedEventHandler click)
        {
            var button = new Button
            {
                Name = name,
                Content = content,
                Margin = new Thickness(0, 0, 8, 6),
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 0
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "ShellToolButtonStyle");
            button.SetResourceReference(Control.FontSizeProperty, "ShellButtonFontSize");
            button.Click += click;
            return button;
        }

        public void SetContext(
            CTANBasicContentPageObj pageObject,
            IReadOnlyList<ShellFigureEntry>? entries,
            bool hasUnsupportedOriginalContent,
            FrameworkElement? originalFallbackRoot,
            string? pageDisplayName)
        {
            bool pageChanged = !ReferenceEquals(mCurrentPageObject, pageObject);
            mCurrentPageObject = pageObject;
            mCurrentPageDisplayName = pageDisplayName ?? string.Empty;
            mHasUnsupportedOriginalContent = hasUnsupportedOriginalContent;
            mOriginalFallbackRoot = originalFallbackRoot;

            ShellFigureEntry? previousEntry = mSelectedEntry;
            ImageSource? previousSource = mLastAppliedSource;
            var newEntries = entries != null && entries.Count > 0
                ? entries.ToList()
                : new List<ShellFigureEntry>();

            int selectedIndex = 0;
            bool resetFit = pageChanged;
            if (!pageChanged && previousEntry != null && newEntries.Count > 0)
            {
                int found = -1;
                for (int i = 0; i < newEntries.Count; i++)
                {
                    if (ReferenceEquals(newEntries[i].SourceImage, previousEntry.SourceImage)
                        && string.Equals(newEntries[i].Title, previousEntry.Title, StringComparison.Ordinal))
                    {
                        found = i;
                        break;
                    }
                }
                if (found >= 0)
                    selectedIndex = found;
                else
                    resetFit = true;
            }
            else if (!pageChanged && previousEntry == null)
            {
                resetFit = true;
            }

            bool entriesChanged = pageChanged || !AreEntriesEquivalent(mEntries, newEntries);
            if (entriesChanged)
            {
                mEntries = newEntries;
                mUpdatingControls = true;
                try
                {
                    mSelector.ItemsSource = null;
                    mSelector.DisplayMemberPath = "Title";
                    mSelector.ItemsSource = mEntries;
                    if (mEntries.Count > 0)
                        mSelector.SelectedIndex = selectedIndex;
                    mSelector.Visibility = mEntries.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                }
                finally
                {
                    mUpdatingControls = false;
                }
            }
            else
            {
                // 同一页面且条目/原图引用未变：不重设 ComboBox.ItemsSource，避免触发无意义的级联 SelectionChanged。
                selectedIndex = Math.Min(Math.Max(selectedIndex, 0), Math.Max(0, mEntries.Count - 1));
            }

            ShellFigureEntry? selected = mEntries.Count > 0
                ? mEntries[Math.Min(Math.Max(selectedIndex, 0), mEntries.Count - 1)]
                : null;
            bool sourceChanged = !ReferenceEquals(selected?.SourceImage, previousEntry?.SourceImage)
                || !ReferenceEquals(selected?.SourceImage?.Source, previousSource);
            if (sourceChanged)
                resetFit = true;

            ApplySelectedEntry(selected, resetFit);
        }

        private static bool AreEntriesEquivalent(
            IReadOnlyList<ShellFigureEntry> previous,
            IReadOnlyList<ShellFigureEntry> next)
        {
            if (ReferenceEquals(previous, next))
                return true;
            if (previous.Count != next.Count)
                return false;
            for (int i = 0; i < previous.Count; i++)
            {
                if (!ReferenceEquals(previous[i].SourceImage, next[i].SourceImage)
                    || !ReferenceEquals(previous[i].OwnerPage, next[i].OwnerPage)
                    || !string.Equals(previous[i].Title, next[i].Title, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        public void Clear()
        {
            mEntries = Array.Empty<ShellFigureEntry>();
            mSelectedEntry = null;
            mCurrentPageObject = null;
            mCurrentPageDisplayName = string.Empty;
            mHasUnsupportedOriginalContent = false;
            mOriginalFallbackRoot = null;
            HideFallbackOriginalRoot();
            mLastAppliedSource = null;
            mValidatedSource = null;
            mNaturalWidth = 0;
            mNaturalHeight = 0;
            mFitMode = true;
            mScale = 1.0;

            mUpdatingControls = true;
            try
            {
                mSelector.ItemsSource = null;
                mSelector.Visibility = Visibility.Collapsed;
            }
            finally
            {
                mUpdatingControls = false;
            }

            BindingOperations.ClearBinding(mFigureImage, Image.SourceProperty);
            mFigureImage.Source = null;
            mFigureImage.Width = double.NaN;
            mFigureImage.Height = double.NaN;
            mFigureImage.Visibility = Visibility.Collapsed;
            mMessagePanel.Visibility = Visibility.Collapsed;
            SetFigureButtonsEnabled(false);
            mTitleText.Text = string.Empty;
            mCaptionText.Text = DefaultFigureCaption;
            mZoomText.Text = "100%";
        }

        private void ApplySelectedEntry(ShellFigureEntry? entry, bool resetFit)
        {
            mSelectedEntry = entry;
            mUpdatingControls = true;
            try
            {
                if (entry != null)
                {
                    int index = -1;
                    for (int i = 0; i < mEntries.Count; i++)
                    {
                        if (ReferenceEquals(mEntries[i], entry))
                        {
                            index = i;
                            break;
                        }
                    }
                    if (index >= 0)
                        mSelector.SelectedIndex = index;
                }
            }
            finally
            {
                mUpdatingControls = false;
            }

            ImageSource? source = entry?.SourceImage?.Source;
            if (entry != null && source != null)
            {
                if (!ShellFigureCatalog.TryResolveDisplaySource(
                        source,
                        out ImageSource? displaySource,
                        out double naturalWidth,
                        out double naturalHeight,
                        out string? loadError)
                    || displaySource == null)
                {
                    HideFallbackOriginalRoot();
                    mScrollViewer.Visibility = Visibility.Visible;
                    ClearFigureImageBinding();
                    mValidatedSource = null;
                    mNaturalWidth = 0;
                    mNaturalHeight = 0;
                    mLastAppliedSource = source;
                    mTitleText.Text = ResolveEntryTitle(entry);
                    mTitleText.ToolTip = null;
                    mCaptionText.Text = DefaultFigureCaption;
                    mFitMode = true;
                    mScale = 1.0;
                    mZoomText.Text = "100%";
                    SetFigureButtonsEnabled(false);
                    ShowFigureMessage(loadError ?? "无法加载原始图例图片。");
                    return;
                }

                HideFallbackOriginalRoot();
                mScrollViewer.Visibility = Visibility.Visible;
                mMessagePanel.Visibility = Visibility.Collapsed;
                mValidatedSource = displaySource;
                mNaturalWidth = naturalWidth;
                mNaturalHeight = naturalHeight;
                // 普通 WPF SourceBinding：直接绑定原 Image 的 Source，原 Source 变化时自动保留变化。
                // 前导斜杠等需改写的源仅通过显示转换器返回同资源 pack 视图源，原 Image.Source 引用不变。
                BindingOperations.SetBinding(
                    mFigureImage,
                    Image.SourceProperty,
                    new Binding(nameof(Image.Source))
                    {
                        Source = entry.SourceImage,
                        Mode = BindingMode.OneWay,
                        Converter = FigureDisplaySourceConverter.Instance
                    });
                mFigureImage.GetBindingExpression(Image.SourceProperty)?.UpdateTarget();
                mLastAppliedSource = entry.SourceImage.Source;
                mFigureImage.Visibility = Visibility.Visible;
                mTitleText.Text = ResolveEntryTitle(entry);
                mTitleText.ToolTip = string.IsNullOrWhiteSpace(entry.SourceDescription)
                    ? null
                    : entry.SourceDescription;
                mCaptionText.Text = DefaultFigureCaption;
                SetFigureButtonsEnabled(true);
                if (resetFit)
                {
                    mFitMode = true;
                    mScale = 1.0;
                }
                if (mFitMode)
                {
                    if (mScrollViewer.ActualWidth > 1 && mScrollViewer.ActualHeight > 1)
                        UpdateFitScale();
                    else
                        ScheduleFitRefresh();
                }
                else
                {
                    ApplyScale();
                }
                return;
            }

            mValidatedSource = null;
            mNaturalWidth = 0;
            mNaturalHeight = 0;
            mLastAppliedSource = source;
            ClearFigureImageBinding();
            mFitMode = true;
            mScale = 1.0;
            mZoomText.Text = "100%";
            SetFigureButtonsEnabled(false);
            mTitleText.Text = string.IsNullOrWhiteSpace(mCurrentPageDisplayName)
                ? "原始图例"
                : mCurrentPageDisplayName;
            mTitleText.ToolTip = null;
            mCaptionText.Text = DefaultFigureCaption;

            if (mHasUnsupportedOriginalContent && mOriginalFallbackRoot != null && mEntries.Count == 0)
            {
                mMessagePanel.Visibility = Visibility.Collapsed;
                ShowFallbackOriginalRoot(mOriginalFallbackRoot);
                return;
            }

            HideFallbackOriginalRoot();
            mScrollViewer.Visibility = Visibility.Visible;
            ShowFigureMessage(mHasUnsupportedOriginalContent
                ? "当前对象的原始图例控件暂不可用。"
                : "当前图例没有可显示的原始图片。");
        }

        private string ResolveEntryTitle(ShellFigureEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(entry.Title))
                return entry.Title;
            return string.IsNullOrWhiteSpace(mCurrentPageDisplayName) ? "原始图例" : mCurrentPageDisplayName;
        }

        private void ClearFigureImageBinding()
        {
            BindingOperations.ClearBinding(mFigureImage, Image.SourceProperty);
            mFigureImage.Source = null;
            mFigureImage.Width = double.NaN;
            mFigureImage.Height = double.NaN;
            mFigureImage.Visibility = Visibility.Collapsed;
        }

        private void ShowFigureMessage(string message)
        {
            mMessageText.Text = message;
            mMessagePanel.Visibility = Visibility.Visible;
        }

        private void SetFigureButtonsEnabled(bool enabled)
        {
            mFitButton.IsEnabled = enabled;
            mActualSizeButton.IsEnabled = enabled;
            mZoomInButton.IsEnabled = enabled;
            mZoomOutButton.IsEnabled = enabled;
        }

        private void ShowFallbackOriginalRoot(FrameworkElement root)
        {
            if (root == null)
                return;
            if (!ReferenceEquals(mFallbackHost.Child, root))
            {
                if (mFallbackHost.Child != null)
                    mFallbackHost.Child = null;
                DetachOriginalRootFromParent(root);
                mFallbackHost.Child = root;
            }
            mScrollViewer.Visibility = Visibility.Collapsed;
            mFallbackScrollViewer.Visibility = Visibility.Visible;
            mMessagePanel.Visibility = Visibility.Collapsed;
        }

        private void HideFallbackOriginalRoot()
        {
            if (mFallbackHost != null && mFallbackHost.Child != null)
                mFallbackHost.Child = null;
            if (mFallbackScrollViewer != null)
                mFallbackScrollViewer.Visibility = Visibility.Collapsed;
            if (mScrollViewer != null)
                mScrollViewer.Visibility = Visibility.Visible;
        }

        private static void DetachOriginalRootFromParent(FrameworkElement root)
        {
            DependencyObject? parent = LogicalTreeHelper.GetParent(root);
            if (parent == null && root is Visual visual)
                parent = VisualTreeHelper.GetParent(visual);
            switch (parent)
            {
                case Panel panel:
                    panel.Children.Remove(root);
                    break;
                case Border border when ReferenceEquals(border.Child, root):
                    border.Child = null;
                    break;
                case ContentControl contentControl when ReferenceEquals(contentControl.Content, root):
                    contentControl.Content = null;
                    break;
                case Decorator decorator when ReferenceEquals(decorator.Child, root):
                    decorator.Child = null;
                    break;
                case Page page when ReferenceEquals(page.Content, root):
                    page.Content = null;
                    break;
            }
        }

        private void FigureSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // FigureSelector 位于 FigureViewer 内，其 SelectionChanged 会沿视觉树冒泡到 mContentTab；
            // 无论是否程序化更新都先在本地处理，避免外层宿主把图例选择误判为页签/对象切换。
            e.Handled = true;
            if (mUpdatingControls)
                return;
            if (mSelector.SelectedItem is ShellFigureEntry entry && !ReferenceEquals(entry, mSelectedEntry))
            {
                // 换图复位到适合窗口（允许手动缩放只保留到本页当前图）。
                mFitMode = true;
                mScale = 1.0;
                ApplySelectedEntry(entry, resetFit: true);
            }
        }

        private void FigureViewer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (mFitMode)
                ScheduleFitRefresh();
        }

        private void FigureViewport_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (mFitMode)
                ScheduleFitRefresh();
        }

        private void ScheduleFitRefresh()
        {
            if (!mFitMode)
                return;
            if (mFigureImage.Source != null)
                UpdateFitScale();
            if (mFitRefreshScheduled)
                return;
            mFitRefreshScheduled = true;
            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(() =>
                {
                    mFitRefreshScheduled = false;
                    if (mFitMode)
                        UpdateFitScale();
                }));
        }

        private void UpdateFitScale()
        {
            if (!mFitMode || mFigureImage.Source == null || mValidatedSource == null)
                return;
            if (!ReferenceEquals(mFigureImage.Source, mValidatedSource))
                return;
            if (mNaturalWidth <= 0 || mNaturalHeight <= 0)
                return;

            double viewWidth = mScrollViewer.ActualWidth;
            double viewHeight = mScrollViewer.ActualHeight;
            if (viewWidth <= 1 || viewHeight <= 1)
                return;

            double availableWidth = Math.Max(1, viewWidth - StagePadding * 2);
            double availableHeight = Math.Max(1, viewHeight - StagePadding * 2);
            double fitScale = Math.Min(availableWidth / mNaturalWidth, availableHeight / mNaturalHeight);
            if (double.IsNaN(fitScale) || double.IsInfinity(fitScale) || fitScale <= 0)
                return;

            mScale = fitScale;
            ApplyScale();
            if (mScrollViewer.HorizontalOffset > 0 || mScrollViewer.VerticalOffset > 0)
                mScrollViewer.ScrollToHome();
        }

        private void ApplyScale()
        {
            if (mFigureImage.Source == null || mValidatedSource == null)
                return;
            if (!ReferenceEquals(mFigureImage.Source, mValidatedSource))
                return;
            if (mNaturalWidth <= 0 || mNaturalHeight <= 0)
                return;

            double width = Math.Max(1, mNaturalWidth * mScale);
            double height = Math.Max(1, mNaturalHeight * mScale);
            if (double.IsNaN(mFigureImage.Width) || Math.Abs(mFigureImage.Width - width) > 0.25)
                mFigureImage.Width = width;
            if (double.IsNaN(mFigureImage.Height) || Math.Abs(mFigureImage.Height - height) > 0.25)
                mFigureImage.Height = height;
            mZoomText.Text = Math.Round(mScale * 100).ToString(CultureInfo.InvariantCulture) + "%";
        }

        private void FitButton_Click(object sender, RoutedEventArgs e)
        {
            mFitMode = true;
            UpdateFitScale();
            mScrollViewer.ScrollToHome();
            ScheduleFitRefresh();
        }

        private void ActualSizeButton_Click(object sender, RoutedEventArgs e)
        {
            if (mFigureImage.Source == null)
                return;
            mFitMode = false;
            mScale = 1.0;
            ApplyScale();
            mScrollViewer.ScrollToHome();
        }

        private void ZoomInButton_Click(object sender, RoutedEventArgs e)
        {
            if (mFigureImage.Source == null)
                return;
            mFitMode = false;
            if (mScale <= 0 || double.IsNaN(mScale))
                mScale = 1.0;
            mScale = Math.Min(MaxScale, mScale * 1.25);
            ApplyScale();
        }

        private void ZoomOutButton_Click(object sender, RoutedEventArgs e)
        {
            if (mFigureImage.Source == null)
                return;
            mFitMode = false;
            if (mScale <= 0 || double.IsNaN(mScale))
                mScale = 1.0;
            mScale = Math.Max(MinScale, mScale / 1.25);
            ApplyScale();
        }
    }

    public sealed class FigureDisplaySourceConverter : IValueConverter
    {
        public static FigureDisplaySourceConverter Instance { get; } = new FigureDisplaySourceConverter();

        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return ShellFigureCatalog.ResolveDisplaySource(value as ImageSource);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }
}
