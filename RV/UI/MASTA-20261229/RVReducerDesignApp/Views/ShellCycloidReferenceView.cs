using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// M2-V13：摆线针轮副总览下方的紧凑静态结构参考区。
    /// 仅读取传入 pair 已有原 Image.Source 的显示引用，不移动/不替换原 Image 与 Source，不生成动态齿形，
    /// 不改算法、参数绑定或保存结构；“查看 2D 图例”只选中当前主窗口现有的 2D 图例页签。
    /// </summary>
    public static class ShellCycloidReferenceView
    {
        public static FrameworkElement Create(CTANRVSet rvSet, CTANCycloidGearPair pair)
        {
            if (rvSet == null)
                throw new ArgumentNullException(nameof(rvSet));
            if (pair == null)
                throw new ArgumentNullException(nameof(pair));

            Image? pinwheelImage = null;
            try
            {
                pinwheelImage = pair.mGear?.mImage;
            }
            catch
            {
                // 正常缺图降级：保持为空源，由参考区显示“暂无原图”。
            }

            Image? cycloidImage = null;
            try
            {
                if (pair.mCycloidPinionList != null && pair.mCycloidPinionList.Length > 0)
                    cycloidImage = pair.mCycloidPinionList[0]?.mImage;
            }
            catch
            {
                // 正常缺图降级：保持为空源，由参考区显示“暂无原图”。
            }

            return new CycloidReferenceView(pinwheelImage, cycloidImage);
        }

        private sealed class CycloidReferenceView : Grid
        {
            private const double DrawingHeight = 104.0;
            private const string EmptyMessage = "暂无原图";
            private const string CaptionText = "原始结构示意图";

            private readonly WeakReference<Image>? mPinwheelImage;
            private readonly WeakReference<Image>? mCycloidImage;
            private readonly DependencyPropertyDescriptor mSourceDescriptor;
            private readonly EventHandler mSourceChangedHandler;
            private readonly ReferenceDisplaySourceConverter mDisplaySourceConverter = new();
            private readonly Button mOpenButton;
            private readonly Image mDisplayImage;
            private readonly TextBlock mFallbackText;
            private readonly ReferenceOption mPinwheelOption;
            private readonly ReferenceOption mCycloidOption;

            private Image? mWatchedSourceImage;
            private bool mShowCycloid;
            private bool mLoaded;

            public CycloidReferenceView(Image? pinwheelImage, Image? cycloidImage)
            {
                Name = "EngineeringReferenceView";
                HorizontalAlignment = HorizontalAlignment.Stretch;
                VerticalAlignment = VerticalAlignment.Top;
                Background = Brushes.Transparent;
                SnapsToDevicePixels = true;
                AutomationProperties.SetName(this, "结构参考");

                // 只保留原 Image 的弱引用，避免参考区本身长期强引用旧对象根；当前选中源由显示绑定临时持有，卸载即解绑。
                mPinwheelImage = pinwheelImage != null ? new WeakReference<Image>(pinwheelImage) : null;
                mCycloidImage = cycloidImage != null ? new WeakReference<Image>(cycloidImage) : null;
                mSourceDescriptor = DependencyPropertyDescriptor.FromProperty(Image.SourceProperty, typeof(Image));
                mSourceChangedHandler = OnOriginalImageSourceChanged;

                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                // 顶部：标题 + 紧凑按钮（不新增大卡片套层）
                var header = new Grid
                {
                    Margin = new Thickness(0, 0, 0, 1)
                };
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var title = new TextBlock
                {
                    Text = "结构参考",
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                title.SetResourceReference(TextBlock.FontSizeProperty, "ShellBaseFontSize");
                title.SetResourceReference(TextBlock.FontFamilyProperty, "ShellFontFamily");
                title.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
                header.Children.Add(title);

                mOpenButton = new Button
                {
                    Name = "EngineeringReferenceOpenButton",
                    Content = "查看 2D 图例",
                    ToolTip = "打开现有“2D 图例”页签查看完整图",
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    MinHeight = 20,
                    MinWidth = 0,
                    Padding = new Thickness(7, 1, 7, 1)
                };
                mOpenButton.SetResourceReference(FrameworkElement.StyleProperty, "ShellToolButtonStyle");
                mOpenButton.SetResourceReference(Control.FontSizeProperty, "ShellAuxFontSize");
                AutomationProperties.SetName(mOpenButton, "查看 2D 图例");
                ToolTipService.SetShowOnDisabled(mOpenButton, true);
                mOpenButton.Click += OnOpenButtonClick;
                Grid.SetColumn(mOpenButton, 1);
                header.Children.Add(mOpenButton);
                Grid.SetRow(header, 0);
                Children.Add(header);

                // 轻量选择：针轮 / 摆线轮 A/B（A/B 原图相同，取第 0 个摆线轮原有 Source）
                string groupName = "EngineeringReferenceOption_" + Guid.NewGuid().ToString("N");
                mPinwheelOption = CreateOption(
                    "针轮",
                    "查看针轮结构参考图",
                    "ShellGearSunInkBrush",
                    groupName);
                mCycloidOption = CreateOption(
                    "摆线轮 A/B",
                    "查看摆线轮 A/B 结构参考图",
                    "ShellGearPlanetInkBrush",
                    groupName);
                mCycloidOption.Root.Margin = new Thickness(6, 0, 0, 0);

                var selectorPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 1, 0, 0)
                };
                selectorPanel.Children.Add(mPinwheelOption.Root);
                selectorPanel.Children.Add(mCycloidOption.Root);
                Grid.SetRow(selectorPanel, 1);
                Children.Add(selectorPanel);

                // 白色图纸区域：有意保留白底，不随深色主题反相；完整 Uniform 缩放，不裁剪标注。
                var drawingSurface = new Border
                {
                    Name = "EngineeringReferenceDrawing",
                    Height = DrawingHeight,
                    Background = Brushes.White,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(4),
                    Margin = new Thickness(0, 4, 0, 1),
                    SnapsToDevicePixels = true,
                    Cursor = Cursors.Hand,
                    ToolTip = "点击打开现有“2D 图例”页签查看完整图"
                };
                drawingSurface.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                AutomationProperties.SetName(drawingSurface, "结构参考图纸");
                drawingSurface.MouseLeftButtonUp += OnDrawingSurfaceMouseLeftButtonUp;

                var drawingGrid = new Grid
                {
                    Background = Brushes.White
                };

                mDisplayImage = new Image
                {
                    Name = "EngineeringReferenceImage",
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    SnapsToDevicePixels = true,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(mDisplayImage, BitmapScalingMode.HighQuality);
                AutomationProperties.SetName(mDisplayImage, "结构参考图");
                drawingGrid.Children.Add(mDisplayImage);

                mFallbackText = new TextBlock
                {
                    Name = "EngineeringReferenceEmpty",
                    Text = EmptyMessage,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false
                };
                mFallbackText.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
                mFallbackText.SetResourceReference(TextBlock.FontFamilyProperty, "ShellFontFamily");
                mFallbackText.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                drawingGrid.Children.Add(mFallbackText);

                drawingSurface.Child = drawingGrid;
                Grid.SetRow(drawingSurface, 2);
                Children.Add(drawingSurface);

                // 底部仅保留静态参考说明小字
                var caption = new TextBlock
                {
                    Name = "EngineeringReferenceCaption",
                    Text = CaptionText,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.NoWrap
                };
                caption.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
                caption.SetResourceReference(TextBlock.FontFamilyProperty, "ShellFontFamily");
                caption.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
                Grid.SetRow(caption, 3);
                Children.Add(caption);

                mPinwheelOption.Radio.IsChecked = true;
                mPinwheelOption.Radio.Checked += OnPinwheelOptionChecked;
                mCycloidOption.Radio.Checked += OnCycloidOptionChecked;
                UpdateOptionVisuals();
                ApplySelectedSource();

                Loaded += OnLoaded;
                Unloaded += OnUnloaded;
            }

            private static ReferenceOption CreateOption(
                string label,
                string automationName,
                string inkBrushKey,
                string groupName)
            {
                var radio = new RadioButton
                {
                    Content = label,
                    GroupName = groupName,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Focusable = true,
                    Margin = new Thickness(0)
                };
                Style? optionStyle = CreateOptionStyle(inkBrushKey);
                if (optionStyle != null)
                {
                    radio.Style = optionStyle;
                }
                else
                {
                    radio.SetResourceReference(Control.FontSizeProperty, "ShellAuxFontSize");
                    radio.SetResourceReference(Control.FontFamilyProperty, "ShellFontFamily");
                    radio.SetResourceReference(Control.ForegroundProperty, "ShellTextBrush");
                    radio.Padding = new Thickness(6, 1, 6, 2);
                    radio.FocusVisualStyle = null;
                }
                AutomationProperties.SetName(radio, automationName);

                var underline = new Border
                {
                    Height = 1.5,
                    CornerRadius = new CornerRadius(1),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(6, 0, 6, 0),
                    Visibility = Visibility.Hidden,
                    SnapsToDevicePixels = true
                };
                underline.SetResourceReference(Border.BackgroundProperty, inkBrushKey);

                var content = new StackPanel
                {
                    Orientation = Orientation.Vertical
                };
                content.Children.Add(radio);
                content.Children.Add(underline);

                var shell = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent,
                    Child = content,
                    SnapsToDevicePixels = true
                };
                return new ReferenceOption(shell, radio, underline);
            }

            private static Style? CreateOptionStyle(string inkBrushKey)
            {
                try
                {
                    string xaml = """
<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
       xmlns:app="clr-namespace:RVReducerDesignApp;assembly=RVReducerDesignApp"
       TargetType="{x:Type RadioButton}">
    <Setter Property="Foreground" Value="{DynamicResource ShellTextBrush}"/>
    <Setter Property="FontSize" Value="{DynamicResource ShellAuxFontSize}"/>
    <Setter Property="FontFamily" Value="{DynamicResource ShellFontFamily}"/>
    <Setter Property="Padding" Value="6,1,6,2"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
        <Setter.Value>
            <ControlTemplate TargetType="{x:Type RadioButton}">
                <Grid Background="Transparent">
                    <Border x:Name="HoverBackground"
                            Background="{DynamicResource ShellHoverBrush}"
                            CornerRadius="3"
                            Opacity="0"
                            IsHitTestVisible="False"/>
                    <ContentPresenter Content="{TemplateBinding Content}"
                                      ContentTemplate="{TemplateBinding ContentTemplate}"
                                      Margin="{TemplateBinding Padding}"
                                      HorizontalAlignment="Center"
                                      VerticalAlignment="Center"
                                      RecognizesAccessKey="True"/>
                    <Border x:Name="FocusRing"
                            BorderBrush="{DynamicResource ShellFocusBrush}"
                            BorderThickness="1.5"
                            CornerRadius="3"
                            IsHitTestVisible="False"
                            Visibility="Collapsed"/>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                        <Setter TargetName="HoverBackground" Property="Opacity" Value="1"/>
                    </Trigger>
                    <MultiTrigger>
                        <MultiTrigger.Conditions>
                            <Condition Property="IsKeyboardFocused" Value="True"/>
                            <Condition Property="app:ShellFocusCue.IsKeyboardNavigation" Value="True"/>
                        </MultiTrigger.Conditions>
                        <Setter TargetName="FocusRing" Property="Visibility" Value="Visible"/>
                    </MultiTrigger>
                    <Trigger Property="IsChecked" Value="True">
                        <Setter Property="Foreground" Value="{DynamicResource __ACCENT__}"/>
                        <Setter Property="FontWeight" Value="SemiBold"/>
                    </Trigger>
                    <Trigger Property="IsEnabled" Value="False">
                        <Setter Property="Foreground" Value="{DynamicResource ShellDisabledTextBrush}"/>
                        <Setter Property="Opacity" Value="0.55"/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>
""";
                    string resolved = xaml.Replace("__ACCENT__", inkBrushKey, StringComparison.Ordinal);
                    return XamlReader.Parse(resolved) as Style;
                }
                catch
                {
                    return null;
                }
            }

            private void OnLoaded(object sender, RoutedEventArgs e)
            {
                mLoaded = true;
                try
                {
                    SwitchSourceWatcher(ResolveSelectedImage());
                    ApplySelectedSource();
                }
                catch
                {
                    UpdateDisplayFallbackSafe();
                }

                try
                {
                    UpdateOpenButtonState();
                }
                catch
                {
                    mOpenButton.IsEnabled = false;
                }
            }

            private void OnUnloaded(object sender, RoutedEventArgs e)
            {
                mLoaded = false;
                try
                {
                    SwitchSourceWatcher(null);
                }
                catch
                {
                    // 未知异常不抛出，避免影响主界面卸载流程。
                }

                try
                {
                    ClearDisplayBinding();
                }
                catch
                {
                    // 未知异常不抛出。
                }
            }

            private void OnPinwheelOptionChecked(object sender, RoutedEventArgs e)
            {
                SelectOption(showCycloid: false);
            }

            private void OnCycloidOptionChecked(object sender, RoutedEventArgs e)
            {
                SelectOption(showCycloid: true);
            }

            private void SelectOption(bool showCycloid)
            {
                if (mShowCycloid == showCycloid)
                {
                    UpdateOptionVisuals();
                    return;
                }

                mShowCycloid = showCycloid;
                UpdateOptionVisuals();
                try
                {
                    if (mLoaded)
                        SwitchSourceWatcher(ResolveSelectedImage());
                    ApplySelectedSource();
                }
                catch
                {
                    UpdateDisplayFallbackSafe();
                }
            }

            private void UpdateOptionVisuals()
            {
                UpdateOptionVisual(mPinwheelOption, !mShowCycloid);
                UpdateOptionVisual(mCycloidOption, mShowCycloid);
            }

            private static void UpdateOptionVisual(ReferenceOption option, bool selected)
            {
                option.Underline.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
            }

            private Image? ResolveSelectedImage()
            {
                try
                {
                    WeakReference<Image>? reference = mShowCycloid ? mCycloidImage : mPinwheelImage;
                    if (reference != null && reference.TryGetTarget(out Image? image))
                        return image;
                }
                catch
                {
                    // 未知异常按缺图降级。
                }
                return null;
            }

            private void ApplySelectedSource()
            {
                Image? sourceImage = ResolveSelectedImage();
                try
                {
                    if (sourceImage == null)
                    {
                        ClearDisplayBinding();
                    }
                    else
                    {
                        var binding = new Binding(nameof(Image.Source))
                        {
                            Source = sourceImage,
                            Mode = BindingMode.OneWay,
                            Converter = mDisplaySourceConverter
                        };
                        BindingOperations.SetBinding(mDisplayImage, Image.SourceProperty, binding);
                        mDisplayImage.GetBindingExpression(Image.SourceProperty)?.UpdateTarget();
                    }
                }
                catch
                {
                    try
                    {
                        ClearDisplayBinding();
                    }
                    catch
                    {
                        // 未知异常不抛出。
                    }
                }
                UpdateDisplayFallbackSafe();
            }

            private void ClearDisplayBinding()
            {
                try
                {
                    BindingOperations.ClearBinding(mDisplayImage, Image.SourceProperty);
                }
                catch
                {
                    // 未知异常不抛出。
                }
                try
                {
                    mDisplayImage.Source = null;
                }
                catch
                {
                    // 未知异常不抛出。
                }
            }

            private void UpdateDisplayFallbackSafe()
            {
                try
                {
                    bool hasImage = mDisplayImage.Source != null;
                    mDisplayImage.Visibility = hasImage ? Visibility.Visible : Visibility.Collapsed;
                    mFallbackText.Visibility = hasImage ? Visibility.Collapsed : Visibility.Visible;
                    if (!hasImage)
                        mFallbackText.Text = EmptyMessage;
                }
                catch
                {
                    try
                    {
                        mDisplayImage.Visibility = Visibility.Collapsed;
                        mFallbackText.Visibility = Visibility.Visible;
                    }
                    catch
                    {
                        // 未知异常不抛出。
                    }
                }
            }

            private void SwitchSourceWatcher(Image? image)
            {
                if (ReferenceEquals(mWatchedSourceImage, image))
                    return;

                if (mWatchedSourceImage != null)
                {
                    Image oldImage = mWatchedSourceImage;
                    mWatchedSourceImage = null;
                    try
                    {
                        mSourceDescriptor.RemoveValueChanged(oldImage, mSourceChangedHandler);
                    }
                    catch
                    {
                        // 未知异常不抛出。
                    }
                }

                if (image != null)
                {
                    try
                    {
                        mSourceDescriptor.AddValueChanged(image, mSourceChangedHandler);
                        mWatchedSourceImage = image;
                    }
                    catch
                    {
                        mWatchedSourceImage = null;
                    }
                }
            }

            private void OnOriginalImageSourceChanged(object? sender, EventArgs e)
            {
                if (!mLoaded || sender == null || !ReferenceEquals(sender, mWatchedSourceImage))
                    return;
                try
                {
                    mDisplayImage.GetBindingExpression(Image.SourceProperty)?.UpdateTarget();
                }
                catch
                {
                    // 未知异常不抛出。
                }
                UpdateDisplayFallbackSafe();
            }

            private void OnOpenButtonClick(object sender, RoutedEventArgs e)
            {
                OpenExistingExampleTab();
            }

            private void OnDrawingSurfaceMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
            {
                OpenExistingExampleTab();
                e.Handled = true;
            }

            private void UpdateOpenButtonState()
            {
                bool canOpen = false;
                try
                {
                    Window? window = Window.GetWindow(this);
                    canOpen = window != null && window.FindName("mExampleTab") is TabItem;
                }
                catch
                {
                    canOpen = false;
                }
                mOpenButton.IsEnabled = canOpen;
            }

            private void OpenExistingExampleTab()
            {
                try
                {
                    Window? window = Window.GetWindow(this);
                    if (window == null)
                        return;
                    if (window.FindName("mExampleTab") is TabItem exampleTab)
                    {
                        exampleTab.IsSelected = true;
                    }
                }
                catch
                {
                    // 未知异常不抛出，取消/无目标时不产生副作用。
                }
            }

            private sealed class ReferenceDisplaySourceConverter : IValueConverter
            {
                public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
                {
                    try
                    {
                        if (value is ImageSource source
                            && ShellFigureCatalog.TryResolveDisplaySource(
                                source,
                                out ImageSource? displaySource,
                                out _,
                                out _,
                                out _)
                            && displaySource != null)
                        {
                            return displaySource;
                        }
                    }
                    catch
                    {
                        // 未知异常按缺图降级。
                    }
                    return null;
                }

                public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
                {
                    return Binding.DoNothing;
                }
            }

            private sealed class ReferenceOption
            {
                public ReferenceOption(
                    Border root,
                    RadioButton radio,
                    Border underline)
                {
                    Root = root;
                    Radio = radio;
                    Underline = underline;
                }

                public Border Root { get; }
                public RadioButton Radio { get; }
                public Border Underline { get; }
            }
        }
    }
}
