using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// 主轴根页专用三步工作区（仅由 ShellParameterCards 在 includeMainBearingActionButton 分支接入）。
    /// 第一步直接移动并复用原 CTANGridWithControl 的真实输入控件（原绑定、真实数据字典、参数发现/搜索保持有效），
    /// 原输入网格与旧计算按钮网格仅收起保留在逻辑树中；不修改模型、保存格式或任何图形/结果页。
    /// </summary>
    internal sealed partial class ShellMainBearingWorkspace
    {
        // 推荐输出索引（与 CTANBearing.BearingMenuHelper.TryAddBearingsList 及 UIMainBearing.DrawMainBearingPage 一致）：
        // 0 推荐轴径(mm)、1 推荐轴长(mm)；
        // 2/3/4 左侧定位面/距基准面距离(mm)/朝向；5/6/7 右侧定位面/距基准面距离(mm)/朝向；
        // 8 内径d、9 外径D；
        // 圆锥滚子(1003)：10 宽度T、11 宽度B、12 宽度C、15 e、16 Y、17 Y0；
        // 角接触球(1004)：10 宽度B、11 接触角(rad)；
        // 13 Cr、14 C0r、18 作用点距离左端面距离a、20 轴承类型码(1003/1004)。
        // 定位面：-1 右端面、0 中间点、1 左端面；朝向：-1 反向、1 正向。
        private const int IndexShaftDiameter = 0;
        private const int IndexShaftLength = 1;
        private const int IndexLeftFace = 2;
        private const int IndexLeftDistance = 3;
        private const int IndexLeftDirection = 4;
        private const int IndexRightFace = 5;
        private const int IndexRightDistance = 6;
        private const int IndexRightDirection = 7;
        private const int IndexInnerDiameter = 8;
        private const int IndexOuterDiameter = 9;
        private const int IndexWidthPrimary = 10;
        private const int IndexWidthSecondaryOrAngle = 11;
        private const int IndexWidthTertiary = 12;
        private const int IndexPointA = 18;
        private const int IndexBearingType = 20;

        // 自适应断点（均乘以当前主题字号缩放比例，使用真实视口宽度判断）。
        private const double CompactWidthThreshold = 650;
        private const double WideFieldWidthThreshold = 850;
        private const double SidePanelWidthThreshold = 900;

        private static readonly string[] sExpectedInputLabels =
        {
            "Fx", "Fy", "Fz",
            "Mx", "My", "Mz",
            "作用点的Z轴坐标", "轴承转速", "主轴承类型",
            "主轴许用弯曲正应力", "主轴许用剪应力", "轴承设计寿命"
        };

        private readonly CTANMainBearing mModel;
        private readonly CTANScrollPage mViewport;
        private readonly CTANGridWithControl mInputGrid;
        private readonly Action<ShellParameterEntry> mOpenParameterHelp;
        private readonly CTANGridWithControl? mActionButtonGrid;
        private readonly Dictionary<string, SourceField> mFieldByLabel;
        private readonly string mObjectDisplayName;

        private Border mRootBorder = null!;
        private StackPanel mStep1Panel = null!;
        private StackPanel mStep2Panel = null!;
        private StackPanel mStep3Panel = null!;
        private StackPanel mStep2Dynamic = null!;
        private StackPanel mStep3Dynamic = null!;
        private Border mStep1NoticeBorder = null!;
        private TextBlock mStep1NoticeText = null!;

        private int mSelectedStep = 1;
        private bool mLoaded;
        private bool mIsRefreshing;
        private bool mHandlingAction;
        private string mStep1Message = string.Empty;
        private string mStep2Message = string.Empty;

        private double[]? mPending;
        private bool mRecommendationCurrent;
        private string mDesignStatus = string.Empty;
        private SideSnapshot mLeftSide = SideSnapshot.Empty;
        private SideSnapshot mRightSide = SideSnapshot.Empty;

        private ShellMainBearingWorkspace(
            CTANMainBearing model,
            CTANRVSet rvSet,
            CTANScrollPage viewport,
            CTANGridWithControl inputGrid,
            Action<ShellParameterEntry> openParameterHelp,
            List<SourceField> fields,
            CTANGridWithControl? actionButtonGrid)
        {
            mModel = model;
            mViewport = viewport;
            mInputGrid = inputGrid;
            mOpenParameterHelp = openParameterHelp;
            mActionButtonGrid = actionButtonGrid;
            mFieldByLabel = new Dictionary<string, SourceField>(StringComparer.Ordinal);
            foreach (SourceField field in fields)
            {
                if (!mFieldByLabel.ContainsKey(field.Label))
                    mFieldByLabel.Add(field.Label, field);
            }
            mObjectDisplayName = ShellNavigationCatalog.GetDisplayName(rvSet, model);
            if (string.IsNullOrWhiteSpace(mObjectDisplayName))
                mObjectDisplayName = model.GetDataKey();
        }

        public static bool Install(
            CTANMainBearing model,
            CTANRVSet rvSet,
            CTANScrollPage viewport,
            CTANGridWithControl inputGrid,
            Action<ShellParameterEntry> openParameterHelp)
        {
            if (model == null || rvSet == null || viewport == null || inputGrid == null || openParameterHelp == null)
                return false;
            if (model.mInputPageGrid == null || inputGrid.mControlTable == null)
                return false;

            List<SourceField> allFields = ReadSourceFields(inputGrid);
            var byLabel = new Dictionary<string, SourceField>(StringComparer.Ordinal);
            foreach (SourceField field in allFields)
            {
                if (!string.IsNullOrWhiteSpace(field.Label) && !byLabel.ContainsKey(field.Label))
                    byLabel.Add(field.Label, field);
            }
            var fields = new List<SourceField>(sExpectedInputLabels.Length);
            foreach (string label in sExpectedInputLabels)
            {
                if (!byLabel.TryGetValue(label, out SourceField? field) || field == null)
                    return false;
                fields.Add(field);
            }
            CTANGridWithControl? actionButtonGrid = FindActionButtonGrid(model, inputGrid);
            var workspace = new ShellMainBearingWorkspace(
                model, rvSet, viewport, inputGrid, openParameterHelp, fields, actionButtonGrid);
            workspace.Attach();
            return true;
        }

        private void Attach()
        {
            BuildUi();

            if (mInputGrid.mGroupBox != null)
                mInputGrid.mGroupBox.Visibility = Visibility.Collapsed;
            if (mActionButtonGrid != null)
                mActionButtonGrid.Visibility = Visibility.Collapsed;

            Grid.SetRow(mRootBorder, 0);
            Grid.SetColumn(mRootBorder, 0);
            mModel.mInputPageGrid.Children.Add(mRootBorder);
            mRootBorder.Tag = this;
            mRootBorder.Loaded += OnWorkspaceLoaded;
            mRootBorder.Unloaded += OnWorkspaceUnloaded;

            RefreshFromModel(true);
        }

        private void BuildUi()
        {
            var viewportInsetConverter = new ViewportInsetConverter(2.0);
            mRootBorder = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                MaxWidth = 1420
            };
            AutomationProperties.SetAutomationId(mRootBorder, "ShellMainBearingWorkspace");
            AutomationProperties.SetName(mRootBorder, "主轴与主轴承工作区");
            mRootBorder.SetResourceReference(Border.BackgroundProperty, "ShellWorkspaceBrush");
            mRootBorder.SetBinding(
                FrameworkElement.WidthProperty,
                new Binding("ViewportWidth")
                {
                    Source = mViewport,
                    Mode = BindingMode.OneWay,
                    Converter = viewportInsetConverter
                });
            mRootBorder.SetBinding(
                FrameworkElement.MinHeightProperty,
                new Binding("ViewportHeight")
                {
                    Source = mViewport,
                    Mode = BindingMode.OneWay,
                    Converter = viewportInsetConverter
                });

            var contentBorder = new Border
            {
                Padding = new Thickness(12, 8, 12, 10),
                MaxWidth = 1420,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Top
            };
            var rootGrid = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            FrameworkElement header = BuildHeader();
            Grid.SetRow(header, 0);
            rootGrid.Children.Add(header);

            FrameworkElement body = BuildBody();
            body.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(body, 1);
            rootGrid.Children.Add(body);

            contentBorder.Child = rootGrid;
            mRootBorder.Child = contentBorder;
        }

        private readonly List<Border> stepBadges = new();
        private readonly List<TextBlock> stepLabels = new();
        private Grid sidePanel = null!;
        private Grid? mStep1Layout;
        private StackPanel? mStep1Form;
        private Border? mHeaderCard;
        private readonly List<Border> mHeaderLines = new();
        private Grid? mStep2Table;
        private Grid? mStep3Sides;
        private Border? mStep3LeftCard;
        private Border? mStep3RightCard;
        private readonly List<Grid> mStep3DetailGrids = new();
        private double mLastLayoutWidth = double.NaN;
        private double mLastLayoutScale = double.NaN;
        private bool mLayoutPending;
        private readonly List<StackPanel> groups = new();
        private readonly List<FrameworkElement> inputs = new();
        private readonly List<Grid> fieldGroups = new();

        private FrameworkElement BuildHeader()
        {
            var track = new Grid();
            string[] labels = { "设计条件", "主轴承选型", "结果与校核" };
            for (int i = 0; i < labels.Length; i++)
            {
                if (i > 0)
                {
                    track.ColumnDefinitions.Add(new ColumnDefinition());
                    var line = new Border { Height = 1, Margin = new Thickness(18, 0, 18, 0) };
                    line.SetResourceReference(Border.BackgroundProperty, "ShellLineBrush");
                    Grid.SetColumn(line, 2 * i - 1);
                    track.Children.Add(line);
                    mHeaderLines.Add(line);
                }
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                int step = i + 1;
                var number = CreateText(step.ToString(), "ShellBaseFontSize", "ShellSurfaceBrush", FontWeights.Bold, false);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.VerticalAlignment = VerticalAlignment.Center;
                var badge = new Border { Child = number, Width = 26, Height = 26, CornerRadius = new CornerRadius(13) };
                var label = CreateText(labels[i], "ShellSectionTitleFontSize", "ShellInkBrush", FontWeights.SemiBold, false);
                label.Margin = new Thickness(10, 0, 0, 0);
                label.VerticalAlignment = VerticalAlignment.Center;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(badge);
                row.Children.Add(label);
                var button = new Button { Content = row, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                    Padding = new Thickness(4, 1, 4, 1), MinHeight = 30, Cursor = System.Windows.Input.Cursors.Hand };
                AutomationProperties.SetName(button, labels[i]);
                AutomationProperties.SetAutomationId(button, "MainBearingStep" + step + "Tab");
                button.Click += (_, _) => SetStep(step);
                Grid.SetColumn(button, 2 * i);
                track.Children.Add(button);
                stepBadges.Add(badge);
                stepLabels.Add(label);
            }
            var card = CreateCard(track);
            card.Padding = new Thickness(20, 6, 20, 6);
            mHeaderCard = card;
            return card;
        }

        private FrameworkElement BuildBody()
        {
            var body = new Grid();
            mStep1Panel = BuildStep1Panel();
            mStep2Panel = BuildStep2Panel();
            mStep3Panel = BuildStep3Panel();
            body.Children.Add(mStep1Panel);
            body.Children.Add(mStep2Panel);
            body.Children.Add(mStep3Panel);

            UpdateSpacing();
            return body;
        }

        private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!mLoaded || mLayoutPending) return;
            mLayoutPending = true;
            mRootBorder.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                mLayoutPending = false;
                if (!mLoaded) return;
                double width = GetAdaptiveViewportWidth(), scale = GetThemeScale();
                if (Math.Abs(width - mLastLayoutWidth) >= 0.5 || Math.Abs(scale - mLastLayoutScale) >= 0.001)
                    UpdateSpacing();
            }));
        }

        private static double GetThemeScale()
        {
            double scale = UiAppearanceManager.Current.Scale;
            return IsFinite(scale) && scale > 0 ? scale : 1.0;
        }

        private double GetAdaptiveViewportWidth()
        {
            // The host width stays stable when a vertical scrollbar appears.
            double width = mViewport.ActualWidth;
            if (!IsFinite(width) || width <= 0)
                width = mViewport.ViewportWidth;
            if (!IsFinite(width) || width <= 0)
                width = mRootBorder != null ? mRootBorder.ActualWidth : 0;
            return IsFinite(width) && width > 0 ? width : 0;
        }

        private bool IsCompactWidth()
        {
            double width = GetAdaptiveViewportWidth();
            return width <= 0 || width < CompactWidthThreshold * GetThemeScale();
        }

        private void UpdateSpacing()
        {
            double width = GetAdaptiveViewportWidth();
            double scale = GetThemeScale();
            mLastLayoutWidth = width;
            mLastLayoutScale = scale;
            bool compact = width <= 0 || width < CompactWidthThreshold * scale;
            int columns = compact ? 1 : (width < WideFieldWidthThreshold * scale ? 2 : 3);
            bool showSidePanel = !compact && width > 0 && width >= SidePanelWidthThreshold * scale;
            UpdateHeaderLayout(compact);
            UpdateStep1Layout(showSidePanel);
            foreach (var panel in groups)
                panel.Margin = new Thickness(0, 1, 0, 0);
            foreach (Grid grid in fieldGroups)
            {
                int rowCount = Math.Max(1, (grid.Children.Count + columns - 1) / columns);
                if (grid.ColumnDefinitions.Count == columns && grid.RowDefinitions.Count == rowCount)
                    continue;
                grid.ColumnDefinitions.Clear();
                grid.RowDefinitions.Clear();
                for (int col = 0; col < columns; col++) grid.ColumnDefinitions.Add(new ColumnDefinition());
                for (int row = 0; row < rowCount; row++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int i = 0; i < grid.Children.Count; i++)
                {
                    Grid.SetRow(grid.Children[i], i / columns);
                    Grid.SetColumn(grid.Children[i], i % columns);
                }
            }
            for (int i = 0; i < inputs.Count; i++)
                inputs[i].Margin = new Thickness(0, 2, i % columns == columns - 1 ? 0 : 12, 3);
            UpdateStep2Layout(compact);
            UpdateStep3Layout(compact);
        }

        private void UpdateHeaderLayout(bool compact)
        {
            if (mHeaderCard != null)
                mHeaderCard.Padding = compact ? new Thickness(12, 6, 12, 6) : new Thickness(20, 6, 20, 6);
            double lineMargin = compact ? 4 : 18;
            foreach (Border line in mHeaderLines)
                line.Margin = new Thickness(lineMargin, 0, lineMargin, 0);
        }

        private void UpdateStep1Layout(bool showSidePanel)
        {
            if (mStep1Layout == null || mStep1Form == null || sidePanel == null)
                return;
            if (mStep1Layout.ColumnDefinitions.Count < 2)
                return;
            if (showSidePanel)
            {
                mStep1Layout.ColumnDefinitions[0].Width = new GridLength(3.3, GridUnitType.Star);
                mStep1Layout.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
                mStep1Layout.ColumnDefinitions[1].MinWidth = 222;
                Grid.SetColumn(mStep1Form, 0);
                Grid.SetColumnSpan(mStep1Form, 1);
                mStep1Form.Margin = new Thickness(0, 0, 14, 0);
                sidePanel.Visibility = Visibility.Visible;
            }
            else
            {
                // 窄视口下隐藏与宿主中央重复的当前主轴承侧卡，设计条件主表占满全宽。
                mStep1Layout.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                mStep1Layout.ColumnDefinitions[1].Width = new GridLength(0);
                mStep1Layout.ColumnDefinitions[1].MinWidth = 0;
                Grid.SetColumn(mStep1Form, 0);
                Grid.SetColumnSpan(mStep1Form, 2);
                mStep1Form.Margin = new Thickness(0);
                sidePanel.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateStep2Layout(bool compact)
        {
            // Keep the comparison readable as one label and two wrapped value columns.
            // No minimum value-column width: existing cell text can wrap in a narrow editor.
            if (mStep2Table?.ColumnDefinitions.Count == 3)
                mStep2Table.ColumnDefinitions[0].Width = new GridLength(compact ? 96 : 132);
        }

        private void UpdateStep3Layout(bool compact)
        {
            Grid? sides = mStep3Sides;
            if (sides != null && mStep3LeftCard != null && mStep3RightCard != null)
            {
                bool already = compact
                    ? sides.ColumnDefinitions.Count == 1 && sides.RowDefinitions.Count == 2
                    : sides.ColumnDefinitions.Count == 3 && sides.RowDefinitions.Count == 0;
                if (!already)
                {
                    sides.ColumnDefinitions.Clear();
                    sides.RowDefinitions.Clear();
                    if (compact)
                    {
                        sides.ColumnDefinitions.Add(new ColumnDefinition());
                        sides.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        sides.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        Grid.SetRow(mStep3LeftCard, 0);
                        Grid.SetColumn(mStep3LeftCard, 0);
                        Grid.SetRow(mStep3RightCard, 1);
                        Grid.SetColumn(mStep3RightCard, 0);
                    }
                    else
                    {
                        sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                        sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        Grid.SetRow(mStep3LeftCard, 0);
                        Grid.SetColumn(mStep3LeftCard, 0);
                        Grid.SetRow(mStep3RightCard, 0);
                        Grid.SetColumn(mStep3RightCard, 2);
                    }
                }
                mStep3LeftCard.Margin = compact ? new Thickness(0, 0, 0, 10) : new Thickness(0);
                mStep3RightCard.Margin = new Thickness(0);
            }
            foreach (Grid details in mStep3DetailGrids)
                UpdateStep3DetailGrid(details, compact);
        }

        private static void UpdateStep3DetailGrid(Grid details, bool compact)
        {
            int itemCount = details.Children.Count / 3;
            if (itemCount == 0)
                return;
            int expectedRows = compact ? itemCount * 2 : itemCount;
            if (details.ColumnDefinitions.Count == (compact ? 1 : 2) && details.RowDefinitions.Count == expectedRows)
                return;
            details.ColumnDefinitions.Clear();
            details.RowDefinitions.Clear();
            if (compact)
            {
                details.ColumnDefinitions.Add(new ColumnDefinition());
                for (int i = 0; i < expectedRows; i++)
                    details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int i = 0; i < itemCount; i++)
                {
                    int childIndex = i * 3;
                    var label = (TextBlock)details.Children[childIndex];
                    var divider = (Border)details.Children[childIndex + 1];
                    var value = (TextBlock)details.Children[childIndex + 2];
                    label.Margin = new Thickness(0, 7, 0, 0);
                    value.Margin = new Thickness(0, 1, 0, 7);
                    Grid.SetRow(label, i * 2);
                    Grid.SetColumn(label, 0);
                    Grid.SetRow(value, i * 2 + 1);
                    Grid.SetColumn(value, 0);
                    Grid.SetRow(divider, i * 2 + 1);
                    Grid.SetColumn(divider, 0);
                    Grid.SetColumnSpan(divider, 1);
                    divider.VerticalAlignment = VerticalAlignment.Bottom;
                }
            }
            else
            {
                details.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
                details.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                for (int i = 0; i < expectedRows; i++)
                    details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int i = 0; i < itemCount; i++)
                {
                    int childIndex = i * 3;
                    var label = (TextBlock)details.Children[childIndex];
                    var divider = (Border)details.Children[childIndex + 1];
                    var value = (TextBlock)details.Children[childIndex + 2];
                    label.Margin = new Thickness(0, 9, 8, 9);
                    value.Margin = new Thickness(0, 9, 0, 9);
                    Grid.SetRow(label, i);
                    Grid.SetColumn(label, 0);
                    Grid.SetRow(value, i);
                    Grid.SetColumn(value, 1);
                    Grid.SetRow(divider, i);
                    Grid.SetColumn(divider, 0);
                    Grid.SetColumnSpan(divider, 2);
                    divider.VerticalAlignment = VerticalAlignment.Top;
                }
            }
        }

        private static TextBlock SectionTitle(string text)
        {
            var title = CreateText(text, "ShellSectionTitleFontSize", "ShellNavTitleBrush", FontWeights.SemiBold, true);
            title.Margin = new Thickness(0, 0, 0, 4);
            return title;
        }

        private StackPanel BuildStep1Panel()
        {
            var panel = new StackPanel();
            var layout = new Grid();
            mStep1Layout = layout;
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3.3, GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 222 });
            var form = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            mStep1Form = form;
            layout.Children.Add(form);
            sidePanel = new Grid();
            Grid.SetColumn(sidePanel, 1);
            layout.Children.Add(sidePanel);
            panel.Children.Add(layout);
            for (int group = 0; group < 2; group++)
            {
                var block = new StackPanel();
                groups.Add(block);
                block.Children.Add(SectionTitle(group == 0 ? "载荷与力矩" : "运行条件与设计约束"));
                var grid = new Grid();
                fieldGroups.Add(grid);
                for (int col = 0; col < 3; col++) grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int i = group * 6; i < group * 6 + 6; i++)
                {
                    FrameworkElement field = BuildFieldCell(mFieldByLabel[sExpectedInputLabels[i]], i);
                    Grid.SetRow(field, i % 6 / 3);
                    Grid.SetColumn(field, i % 3);
                    grid.Children.Add(field);
                    inputs.Add(field);
                }
                block.Children.Add(grid);
                var card = CreateCard(block);
                card.Margin = new Thickness(0, 0, 0, 10);
                form.Children.Add(card);
            }
            var actions = new DockPanel();
            var recommend = CreatePrimaryButton("推荐主轴承", "MainBearingRecommendButton", OnRecommendClick);
            recommend.Margin = new Thickness(14, 0, 0, 0);
            DockPanel.SetDock(recommend, Dock.Right);
            actions.Children.Add(recommend);
            var hint = CreateText("转速与齿轮副同步，许用应力和设计寿命与曲轴自动设计同步。", "ShellAuxFontSize", "ShellMutedBrush", FontWeights.Normal, true);
            hint.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(hint);
            form.Children.Add(actions);
            mStep1NoticeText = CreateText("", "ShellBaseFontSize", "ShellInkBrush", FontWeights.Medium, true);
            mStep1NoticeBorder = CreateCard(mStep1NoticeText);
            mStep1NoticeBorder.Margin = new Thickness(0, 8, 0, 0);
            form.Children.Add(mStep1NoticeBorder);
            return panel;
        }

        private void UpdateSidePanel()
        {
            sidePanel.Children.Clear();
            var stack = new StackPanel { Margin = new Thickness(4, 4, 4, 0) };
            stack.Children.Add(SectionTitle("当前主轴承"));
            stack.Children.Add(CreateText("可单独选型或编辑，不影响曲轴支承。", "ShellAuxFontSize", "ShellMutedBrush", FontWeights.Normal, true));
            foreach (bool left in new[] { true, false })
            {
                var side = left ? mLeftSide : mRightSide;
                string name = left ? "左主轴承" : "右主轴承";
                var line = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 7) };
                line.SetResourceReference(Border.BackgroundProperty, "ShellLineBrush");
                stack.Children.Add(line);
                var row = new DockPanel();
                var state = CreateText(side.HasSelection ? "已选型" : "未选型", "ShellAuxFontSize",
                    side.HasSelection ? "ShellAccentBrush" : "ShellMutedBrush", FontWeights.Medium, false);
                DockPanel.SetDock(state, Dock.Right);
                row.Children.Add(state);
                row.Children.Add(CreateText(name, "ShellParamLabelFontSize", "ShellNavTitleBrush", FontWeights.Bold, false));
                stack.Children.Add(row);
                var info = CreateText(side.HasSelection ? side.TypeName + "\n" + side.BriefDimensions : mModel.GetMainBearingSide(left) == null ? "尚未指定轴承规格" : "待填写有效尺寸",
                    "ShellBaseFontSize", "ShellMutedBrush", FontWeights.Normal, true);
                info.Margin = new Thickness(0, 5, 0, 7);
                stack.Children.Add(info);
                var edit = CreateSecondaryButton((side.HasSelection ? "编辑" : "选择") + name,
                    left ? "MainBearingManualLeft" : "MainBearingManualRight", (_, _) => OpenSide(left));
                edit.HorizontalAlignment = HorizontalAlignment.Stretch;
                edit.Margin = new Thickness(0);
                stack.Children.Add(edit);
            }
            if (mPending != null)
            {
                var pendingButton = CreatePrimaryButton("查看待应用方案", "MainReviewPending", (_, _) => SetStep(2));
                pendingButton.Margin = new Thickness(0, 12, 0, 0);
                pendingButton.HorizontalAlignment = HorizontalAlignment.Stretch;
                stack.Children.Add(pendingButton);
            }
            var card = CreateCard(stack);
            card.VerticalAlignment = VerticalAlignment.Stretch;
            sidePanel.Children.Add(card);
        }

        private FrameworkElement BuildFieldCell(SourceField field, int index)
        {
            var cell = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Top };
            string displayLabel = index switch
            {
                0 => "X 向力  Fx", 1 => "Y 向力  Fy", 2 => "Z 向力  Fz",
                3 => "X 向力矩  Mx", 4 => "Y 向力矩  My", 5 => "Z 向力矩  Mz",
                6 => "作用点 Z 坐标", _ => GetDisplayLabel(field.Label)
            };

            var labelRow = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock labelText = CreateText(
                displayLabel,
                "ShellParamLabelFontSize",
                "ShellGearLabelBrush",
                FontWeights.Normal,
                wrap: true);
            labelText.VerticalAlignment = VerticalAlignment.Center;
            labelRow.Children.Add(labelText);

            FrameworkElement control = field.Control;
            var helpButton = new Button
            {
                Content = "?",
                ToolTip = "查看“" + displayLabel + "”参数说明"
            };
            if (Application.Current?.TryFindResource("ShellParameterHelpButtonStyle") is Style helpStyle)
                helpButton.Style = helpStyle;
            AutomationProperties.SetName(helpButton, displayLabel + "参数说明");
            AutomationProperties.SetAutomationId(helpButton, "MainBearingHelp_" + index.ToString(CultureInfo.InvariantCulture));
            Grid.SetColumn(helpButton, 1);
            helpButton.Click += (_, _) => OpenHelpForControl(control);
            labelRow.Children.Add(helpButton);

            var valueBox = new Border();
            if (Application.Current?.TryFindResource("ShellParameterCardValueBoxStyle") is Style valueBoxStyle)
            {
                valueBox.Style = valueBoxStyle;
            }
            else
            {
                valueBox.CornerRadius = new CornerRadius(6);
                valueBox.BorderThickness = new Thickness(1);
                valueBox.Padding = new Thickness(11, 0, 11, 0);
                valueBox.SnapsToDevicePixels = true;
                valueBox.VerticalAlignment = VerticalAlignment.Stretch;
                valueBox.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");
                valueBox.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                valueBox.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterValueMinHeight");
            }
            valueBox.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellParameterValueMinHeight");

            var valueGrid = new Grid();
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            valueGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            DetachFromParent(control);
            if (control is TextBox textBox)
                ApplyCardTextBoxStyle(textBox);
            else if (control is ComboBox comboBox)
                ApplyCardComboBoxStyle(comboBox);
            control.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(control, displayLabel);
            AutomationProperties.SetAutomationId(control, "MainBearingInput_" + (index + 1).ToString(CultureInfo.InvariantCulture));
            Grid.SetColumn(control, 0);
            valueGrid.Children.Add(control);

            if (!string.IsNullOrWhiteSpace(field.Unit))
            {
                TextBlock unitText = CreateText(field.Unit, "ShellBaseFontSize", "ShellGearUnitBrush", FontWeights.Medium, wrap: false);
                ShellUnitDisplay.Attach(unitText, field.Unit);
                unitText.Margin = new Thickness(8, 0, 0, 0);
                unitText.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(unitText, 1);
                valueGrid.Children.Add(unitText);
            }

            valueBox.Child = valueGrid;
            cell.Children.Add(ShellPropertyRow.Create(labelRow, valueBox));
            return cell;
        }

        private StackPanel BuildStep2Panel()
        {
            var panel = new StackPanel { Orientation = Orientation.Vertical, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Stretch };
            mStep2Dynamic = new StackPanel { Orientation = Orientation.Vertical };
            panel.Children.Add(mStep2Dynamic);
            return panel;
        }

        private StackPanel BuildStep3Panel()
        {
            var panel = new StackPanel { Orientation = Orientation.Vertical, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Stretch };
            mStep3Dynamic = new StackPanel { Orientation = Orientation.Vertical };
            panel.Children.Add(mStep3Dynamic);
            return panel;
        }

        private void RefreshFromModel(bool refreshModelState)
        {
            if (mRootBorder == null || mIsRefreshing)
                return;
            mIsRefreshing = true;
            try
            {
                if (refreshModelState) mModel.RefreshMainDesignState();
                mPending = mModel.PendingRecommendation;
                mRecommendationCurrent = mModel.IsMainRecommendationCurrent;
                mDesignStatus = mModel.MainDesignStatus;
                mLeftSide = ReadSideSnapshot(mModel.GetMainBearingSide(true));
                mRightSide = ReadSideSnapshot(mModel.GetMainBearingSide(false));
                UpdateStepVisibility();
                if (mSelectedStep == 1)
                {
                    UpdateSidePanel();
                    UpdateStep1Notice();
                }
                else if (mSelectedStep == 2) RefreshStep2();
                else RefreshStep3();
            }
            finally
            {
                mIsRefreshing = false;
            }
        }

        private void UpdateStepVisibility()
        {
            if (mStep1Panel == null)
                return;
            mStep1Panel.Visibility = mSelectedStep == 1 ? Visibility.Visible : Visibility.Collapsed;
            mStep2Panel.Visibility = mSelectedStep == 2 ? Visibility.Visible : Visibility.Collapsed;
            mStep3Panel.Visibility = mSelectedStep == 3 ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < stepBadges.Count; i++)
            {
                bool selected = mSelectedStep == i + 1;
                stepBadges[i].SetResourceReference(Border.BackgroundProperty, selected ? "ShellAccentBrush" : "ShellWorkspaceBrush");
                ((TextBlock)stepBadges[i].Child).SetResourceReference(TextBlock.ForegroundProperty, selected ? "ShellSurfaceBrush" : "ShellMutedBrush");
                stepLabels[i].SetResourceReference(TextBlock.ForegroundProperty, selected ? "ShellAccentBrush" : "ShellMutedBrush");
            }
        }

        private void UpdateStep1Notice()
        {
            if (mStep1NoticeBorder == null || mStep1NoticeText == null)
                return;
            string message = mStep1Message;
            if (string.IsNullOrWhiteSpace(message))
            {
                mStep1NoticeText.Text = string.Empty;
                mStep1NoticeBorder.Visibility = Visibility.Collapsed;
                return;
            }
            mStep1NoticeText.Text = message;
            mStep1NoticeBorder.Visibility = Visibility.Visible;
        }

        private void RefreshStep2()
        {
            if (mStep2Dynamic == null)
                return;
            mStep2Dynamic.Children.Clear();
            mStep2Table = null;

            double[]? pending = mPending;
            if (pending == null || pending.Length <= IndexBearingType)
            {
                var emptyStack = new StackPanel();
                emptyStack.Children.Add(SectionTitle("主轴承选型"));
                var text = CreateText(mRecommendationCurrent ? "当前推荐已应用。可单独调整一侧，或返回设计条件重新推荐。" : "可按设计条件推荐一对主轴承，或单独选择其中一侧。", "ShellBaseFontSize", "ShellMutedBrush", FontWeights.Normal, true);
                emptyStack.Children.Add(text);
                if (!string.IsNullOrWhiteSpace(mStep2Message))
                {
                    TextBlock error = CreateText(mStep2Message, "ShellBaseFontSize", "ShellAccentBrush", FontWeights.Normal, wrap: true);
                    error.Margin = new Thickness(0, 6, 0, 0);
                    emptyStack.Children.Add(error);
                }
                var emptyActions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
                emptyActions.Children.Add(CreatePrimaryButton("推荐主轴承", "MainBearingPreviewFromSelection", OnRecommendClick));
                emptyActions.Children.Add(CreateSecondaryButton("手动选型：左主轴承", "MainBearingManualLeftButton", (_, _) => OpenSide(left: true)));
                emptyActions.Children.Add(CreateSecondaryButton("手动选型：右主轴承", "MainBearingManualRightButton", (_, _) => OpenSide(left: false)));
                emptyActions.Children.Add(CreateSecondaryButton("返回设计条件", "MainBearingBackToDesignButton", (_, _) => SetStep(1)));
                emptyStack.Children.Add(emptyActions);
                Border emptyCard = CreateCard(emptyStack);
                mStep2Dynamic.Children.Add(emptyCard);
                return;
            }

            int pendingTypeCode = GetPendingTypeCode(pending);
            string pendingType = GetBearingTypeName(pendingTypeCode);
            string pendingDims = FormatPendingDimensions(pending, pendingTypeCode);
            string pendingLeftPosition = FormatPendingPosition(pending, left: true);
            string pendingRightPosition = FormatPendingPosition(pending, left: false);
            string summaryText = "推荐方案    ·    轴径 "
                + FormatNumber(pending[IndexShaftDiameter]) + " mm · 推荐轴长 "
                + FormatNumber(pending[IndexShaftLength]) + " mm";

            var content = new StackPanel { Orientation = Orientation.Vertical };
            TextBlock summary = CreateText(summaryText, "ShellSectionTitleFontSize", "ShellInkBrush", FontWeights.SemiBold, wrap: true);
            content.Children.Add(summary);

            var table = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            AddComparisonRow(table, "对照项", "当前方案", "待应用方案", header: true);
            AddComparisonRow(table, "左主轴承类型", mLeftSide.TypeName, pendingType);
            AddComparisonRow(table, "左主轴承尺寸", mLeftSide.DimensionsText, pendingDims);
            AddComparisonRow(table, "左主轴承定位", mLeftSide.PositionText, pendingLeftPosition);
            AddComparisonRow(table, "右主轴承类型", mRightSide.TypeName, pendingType);
            AddComparisonRow(table, "右主轴承尺寸", mRightSide.DimensionsText, pendingDims);
            AddComparisonRow(table, "右主轴承定位", mRightSide.PositionText, pendingRightPosition);
            content.Children.Add(table);

            if (!string.IsNullOrWhiteSpace(mStep2Message))
            {
                TextBlock error = CreateText(mStep2Message, "ShellBaseFontSize", "ShellAccentBrush", FontWeights.Normal, wrap: true);
                error.Margin = new Thickness(0, 8, 0, 0);
                content.Children.Add(error);
            }

            content.Children.Add(CreateInfoStrip(
                "应用将更新左右主轴承的选型和定位，保留单侧工况及曲轴支承。"));

            var actions = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0)
            };
            actions.Children.Add(CreatePrimaryButton("应用方案", "MainBearingApplyButton", OnApplyClick));
            actions.Children.Add(CreateSecondaryButton("取消推荐", "MainBearingDiscardButton", OnDiscardClick));
            content.Children.Add(actions);

            mStep2Table = table;
            UpdateStep2Layout(IsCompactWidth());
            Border card = CreateCard(content);
            mStep2Dynamic.Children.Add(card);
        }

        private void AddComparisonRow(
            Grid table,
            string label,
            string currentText,
            string pendingText,
            bool header = false)
        {
            int row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AddTableCell(table, row, 0, label, header, isLabelColumn: true);
            AddTableCell(table, row, 1, currentText, header, isLabelColumn: false);
            AddTableCell(table, row, 2, pendingText, header, isLabelColumn: false);
        }

        private static void AddTableCell(
            Grid table,
            int row,
            int col,
            string text,
            bool header,
            bool isLabelColumn)
        {
            var border = new Border
            {
                Padding = new Thickness(12, 8, 12, 8),
                BorderThickness = new Thickness(0, 0, col < 2 ? 1 : 0, 1)
            };
            border.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            if (header || isLabelColumn)
                border.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            else
                border.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");

            string fontSizeKey = header ? "ShellParamLabelFontSize" : "ShellBaseFontSize";
            string foregroundKey = header
                ? "ShellNavTitleBrush"
                : (isLabelColumn ? "ShellGearLabelBrush" : "ShellInkBrush");
            TextBlock cellText = CreateText(
                text,
                fontSizeKey,
                foregroundKey,
                header ? FontWeights.SemiBold : FontWeights.Normal,
                wrap: true);
            border.Child = cellText;
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            table.Children.Add(border);
        }

        private void RefreshStep3()
        {
            if (mStep3Dynamic == null)
                return;
            mStep3Dynamic.Children.Clear();
            mStep3Sides = null;
            mStep3LeftCard = null;
            mStep3RightCard = null;
            mStep3DetailGrids.Clear();

            var content = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Stretch };

            content.Children.Add(CreateInfoStrip(mRecommendationCurrent
                ? "已按许用应力和设计寿命筛选。单侧寿命使用各侧的转速和载荷，请核对工况后计算。"
                : mPending != null ? "下方显示当前轴承。待应用方案请在“主轴承选型”中确认。" : mDesignStatus));

            var sides = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border leftCard = BuildSideCard("左主轴承", mLeftSide, left: true);
            Border rightCard = BuildSideCard("右主轴承", mRightSide, left: false);
            Grid.SetColumn(leftCard, 0);
            Grid.SetColumn(rightCard, 2);
            sides.Children.Add(leftCard);
            sides.Children.Add(rightCard);
            content.Children.Add(sides);

            mStep3Sides = sides;
            mStep3LeftCard = leftCard;
            mStep3RightCard = rightCard;
            mStep3Dynamic.Children.Add(content);
            UpdateStep3Layout(IsCompactWidth());
        }

        private Border BuildSideCard(string title, SideSnapshot side, bool left)
        {
            var stack = new StackPanel { Margin = new Thickness(6, 7, 6, 6) };
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock titleText = CreateText(title, "ShellSectionTitleFontSize", "ShellNavTitleBrush", FontWeights.SemiBold, wrap: true);
            header.Children.Add(titleText);
            TextBlock stateText = CreateText(
                side.HasSelection ? "已选型" : "未选型",
                "ShellAuxFontSize",
                side.HasSelection ? "ShellAccentBrush" : "ShellMutedBrush",
                FontWeights.Medium,
                wrap: false);
            Grid.SetColumn(stateText, 1);
            header.Children.Add(stateText);
            stack.Children.Add(header);

            var details = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            details.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            details.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            AddDetailRow(details, "类型", side.TypeName);
            AddDetailRow(details, "尺寸", side.DimensionsText);
            AddDetailRow(details, "额定 / 系数", side.RatingText);
            AddDetailRow(details, "轴承定位", side.PositionText);
            var bearing = mModel.GetMainBearingSide(left);
            string Read(string key) => bearing == null ? "—" : FormatBearingValue(bearing, key);
            AddDetailRow(details, "计算转速", bearing == null ? "—" : Read("转速") + " 转/分钟");
            AddDetailRow(details, "计算载荷", bearing == null ? "—" : $"径向 {Read("径向力")} N  ·  轴向 {Read("轴向力")} N");
            AddDetailRow(details, "单侧寿命", bearing?.LifeDisplayText ?? "未计算");
            stack.Children.Add(details);
            mStep3DetailGrids.Add(details);

            var actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            string buttonText = side.HasSelection ? "编辑与寿命计算" : "手动选型";
            string automationId = left ? "MainBearingViewLeftButton" : "MainBearingViewRightButton";
            actions.Children.Add(CreateSecondaryButton(buttonText, automationId, (_, _) => OpenSide(left)));
            stack.Children.Add(actions);

            Border card = CreateCard(stack);
            card.VerticalAlignment = VerticalAlignment.Stretch;
            return card;
        }

        private static void AddDetailRow(Grid grid, string label, string value)
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock labelText = CreateText(label, "ShellAuxFontSize", "ShellMutedBrush", FontWeights.Normal, wrap: true);
            labelText.Margin = new Thickness(0, 9, 8, 9);
            Grid.SetRow(labelText, row);
            Grid.SetColumn(labelText, 0);
            grid.Children.Add(labelText);

            TextBlock valueText = CreateText(value, "ShellBaseFontSize", "ShellInkBrush", FontWeights.Normal, wrap: true);
            valueText.Margin = new Thickness(0, 9, 0, 9);
            if (label == "单侧寿命")
            {
                valueText.FontWeight = FontWeights.SemiBold;
                valueText.SetResourceReference(TextBlock.ForegroundProperty, "ShellAccentBrush");
            }
            var divider = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top };
            divider.SetResourceReference(Border.BackgroundProperty, "ShellLineBrush");
            Grid.SetRow(divider, row);
            Grid.SetColumnSpan(divider, 2);
            grid.Children.Add(divider);
            Grid.SetRow(valueText, row);
            Grid.SetColumn(valueText, 1);
            grid.Children.Add(valueText);
        }

        private void OnRecommendClick(object sender, RoutedEventArgs e)
        {
            if (mHandlingAction)
                return;
            mHandlingAction = true;
            try
            {
                mStep1Message = string.Empty;
                string error = string.Empty;
                bool succeeded;
                try
                {
                    succeeded = mModel.TryPreviewMainBearing(out error);
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    error = "推荐主轴承异常：" + ex.Message;
                }
                if (!succeeded)
                {
                    mSelectedStep = 1;
                    mStep1Message = string.IsNullOrWhiteSpace(error) ? "推荐主轴承失败。" : error;
                    RefreshFromModel(false);
                    return;
                }
                double[]? pending = null;
                try
                {
                    pending = mModel.PendingRecommendation;
                }
                catch
                {
                    pending = null;
                }
                if (pending == null || pending.Length <= IndexBearingType)
                {
                    mStep1Message = "推荐已完成，但未生成待应用方案，请重试。";
                    RefreshFromModel(false);
                    return;
                }
                mStep1Message = string.Empty;
                mStep2Message = string.Empty;
                mSelectedStep = 2;
                RefreshFromModel(true);
            }
            finally
            {
                mHandlingAction = false;
            }
        }

        private void OnApplyClick(object sender, RoutedEventArgs e)
        {
            if (mHandlingAction)
                return;
            mHandlingAction = true;
            try
            {
                mStep2Message = string.Empty;
                string error = string.Empty;
                bool succeeded;
                try
                {
                    succeeded = mModel.TryApplyMainBearingPreview(out error);
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    error = "应用推荐方案异常：" + ex.Message;
                }
                if (!succeeded)
                {
                    mStep2Message = string.IsNullOrWhiteSpace(error) ? "应用推荐方案失败。" : error;
                    RefreshFromModel(false);
                    return;
                }
                mStep1Message = string.Empty;
                mStep2Message = string.Empty;
                mSelectedStep = 3;
                RefreshFromModel(true);
            }
            finally
            {
                mHandlingAction = false;
            }
        }

        private void OnDiscardClick(object sender, RoutedEventArgs e)
        {
            if (mHandlingAction)
                return;
            mHandlingAction = true;
            try
            {
                try
                {
                    mModel.DiscardMainBearingPreview();
                }
                catch (Exception ex)
                {
                    mStep2Message = "取消推荐异常：" + ex.Message;
                    RefreshFromModel(false);
                    return;
                }
                mStep1Message = string.Empty;
                mStep2Message = string.Empty;
                mSelectedStep = 1;
                RefreshFromModel(true);
            }
            finally
            {
                mHandlingAction = false;
            }
        }

        internal static void ShowConditions(CTANMainBearing model)
        {
            foreach (FrameworkElement child in model.mInputPageGrid.Children)
                if (child.Tag is ShellMainBearingWorkspace workspace) workspace.SetStep(1);
        }

        private void SetStep(int step)
        {
            if (step < 1 || step > 3)
                return;
            mViewport.ScrollToTop();
            mSelectedStep = step;
            RefreshFromModel(true);
        }

        private void OpenSide(bool left)
        {
            if (Window.GetWindow(mRootBorder) is MainWindow mainWindow)
            {
                mainWindow.OpenMainBearingSide(left);
            }
        }

        private void OnWorkspaceLoaded(object sender, RoutedEventArgs e)
        {
            if (!ReferenceEquals(sender, mRootBorder))
                return;
            mLoaded = true;
            mViewport.SizeChanged -= OnViewportSizeChanged;
            mViewport.SizeChanged += OnViewportSizeChanged;
            mRootBorder.SizeChanged -= OnViewportSizeChanged;
            mRootBorder.SizeChanged += OnViewportSizeChanged;
            UpdateSpacing();
            mModel.MainDesignChanged -= OnModelDesignChanged;
            mModel.MainDesignChanged += OnModelDesignChanged;
            RefreshFromModel(true);
        }

        private void OnWorkspaceUnloaded(object sender, RoutedEventArgs e)
        {
            if (!ReferenceEquals(sender, mRootBorder))
                return;
            if (!mLoaded)
                return;
            mLoaded = false;
            mViewport.SizeChanged -= OnViewportSizeChanged;
            mRootBorder.SizeChanged -= OnViewportSizeChanged;
            mModel.MainDesignChanged -= OnModelDesignChanged;
        }

        private void OnModelDesignChanged()
        {
            if (!mLoaded)
                return;
            if (mIsRefreshing || mHandlingAction)
                return;
            Dispatcher? dispatcher = mRootBorder?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!mLoaded)
                        return;
                    mStep1Message = string.Empty;
                    mStep2Message = string.Empty;
                    RefreshFromModel(true);
                }));
                return;
            }
            mStep1Message = string.Empty;
            mStep2Message = string.Empty;
            RefreshFromModel(true);
        }

        private void OpenHelpForControl(FrameworkElement control)
        {
            IReadOnlyList<ShellParameterEntry> entries = ShellParameterDiscovery.Discover(mModel, mObjectDisplayName);
            for (int i = 0; i < entries.Count; i++)
            {
                if (ReferenceEquals(entries[i].Control, control))
                {
                    mOpenParameterHelp(entries[i]);
                    return;
                }
            }
        }

        private static Button CreatePrimaryButton(string content, string automationId, RoutedEventHandler click)
        {
            var button = new Button
            {
                Content = content,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 112,
                Padding = new Thickness(18, 8, 18, 8),
                Margin = new Thickness(0, 0, 8, 8)
            };
            if (Application.Current?.TryFindResource("ShellPrimaryButtonStyle") is Style primaryStyle)
                button.Style = primaryStyle;
            button.Click += click;
            AutomationProperties.SetName(button, content);
            AutomationProperties.SetAutomationId(button, automationId);
            return button;
        }

        private static Button CreateSecondaryButton(string content, string automationId, RoutedEventHandler click)
        {
            var button = new Button
            {
                Content = content,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinHeight = 30,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 8)
            };
            if (Application.Current?.TryFindResource("ShellToolButtonStyle") is Style toolStyle)
                button.Style = toolStyle;
            button.SetResourceReference(Control.BackgroundProperty, "ShellSoftBrush");
            button.SetResourceReference(Control.BorderBrushProperty, "ShellLineBrush");
            button.Click += click;
            AutomationProperties.SetName(button, content);
            AutomationProperties.SetAutomationId(button, automationId);
            return button;
        }

        private static Border CreateCard(UIElement child)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = child
            };
            card.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            return card;
        }

        private static Border CreateInfoStrip(string text)
        {
            var strip = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 6, 0, 0)
            };
            strip.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            strip.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            TextBlock textBlock = CreateText(text, "ShellAuxFontSize", "ShellMutedBrush", FontWeights.Normal, wrap: true);
            strip.Child = textBlock;
            return strip;
        }

        private static TextBlock CreateText(string? text, string fontSizeKey, string foregroundKey, FontWeight fontWeight, bool wrap)
        {
            var block = new TextBlock
            {
                Text = text ?? string.Empty,
                FontWeight = fontWeight,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            block.SetResourceReference(TextBlock.FontSizeProperty, fontSizeKey);
            block.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
            return block;
        }

        private static string GetDisplayLabel(string label)
        {
            if (label == "主轴承类型")
                return label;
            if (label.StartsWith("主轴", StringComparison.Ordinal))
            {
                string stripped = label.Substring(2);
                if (!string.IsNullOrWhiteSpace(stripped))
                    return stripped;
            }
            return label;
        }

        private static void ApplyCardTextBoxStyle(TextBox textBox)
        {
            textBox.Background = Brushes.Transparent;
            textBox.BorderBrush = Brushes.Transparent;
            textBox.BorderThickness = new Thickness(0);
            textBox.Padding = new Thickness(0);
            textBox.Margin = new Thickness(0);
            textBox.TextAlignment = TextAlignment.Right;
            textBox.VerticalContentAlignment = VerticalAlignment.Center;
            textBox.HorizontalAlignment = HorizontalAlignment.Stretch;
            textBox.FontFamily = new FontFamily("Bahnschrift, Consolas, Microsoft YaHei UI");
            textBox.FontWeight = FontWeights.Normal;
            textBox.FocusVisualStyle = null;
            textBox.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
            textBox.SetResourceReference(Control.FontSizeProperty, "ShellInputValueFontSize");
        }

        private static void ApplyCardComboBoxStyle(ComboBox comboBox)
        {
            if (Application.Current?.TryFindResource("ShellParameterCardComboBoxStyle") is Style comboStyle)
                comboBox.Style = comboStyle;
            comboBox.Background = Brushes.Transparent;
            comboBox.BorderBrush = Brushes.Transparent;
            comboBox.BorderThickness = new Thickness(0);
            comboBox.Padding = new Thickness(0, 2, 0, 2);
            comboBox.VerticalContentAlignment = VerticalAlignment.Center;
            comboBox.HorizontalAlignment = HorizontalAlignment.Stretch;
            comboBox.FocusVisualStyle = null;
            comboBox.FontWeight = FontWeights.Normal;
            comboBox.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
            comboBox.SetResourceReference(Control.FontSizeProperty, "ShellComboFontSize");
            ShellParameterCards.EnsureCardComboBoxClickBridge(comboBox);
        }

        private static void DetachFromParent(UIElement element)
        {
            if (element == null)
                return;
            DependencyObject? parent = VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element);
            switch (parent)
            {
                case Panel panel:
                    panel.Children.Remove(element);
                    break;
                case ContentControl contentControl when ReferenceEquals(contentControl.Content, element):
                    contentControl.Content = null;
                    break;
                case Decorator decorator when ReferenceEquals(decorator.Child, element):
                    decorator.Child = null;
                    break;
            }
        }

        private static List<SourceField> ReadSourceFields(CTANGridWithControl grid)
        {
            var fields = new List<SourceField>();
            CTANObject[][]? table = grid.mControlTable;
            if (table == null)
                return fields;
            for (int row = 1; row < table.Length; row++)
            {
                string label = ReadCellText(grid, row, 0).Trim();
                if (string.IsNullOrWhiteSpace(label))
                    continue;
                object? cellObject = table[row] != null && table[row].Length > 2
                    ? table[row][2]?.mObject
                    : null;
                FrameworkElement? control = cellObject as FrameworkElement;
                if (control is not TextBox && control is not ComboBox)
                    continue;
                string unit = ReadCellText(grid, row, 1).Trim();
                fields.Add(new SourceField(label, unit, control));
            }
            return fields;
        }

        private static string ReadCellText(CTANGridWithControl grid, int row, int column)
        {
            CTANObject[][]? table = grid.mControlTable;
            if (table == null || row < 0 || row >= table.Length)
                return string.Empty;
            CTANObject[]? rowCells = table[row];
            if (rowCells == null || column < 0 || column >= rowCells.Length)
                return string.Empty;
            object? cellObject = rowCells[column]?.mObject;
            if (cellObject is DependencyObject dependencyObject)
            {
                string canonicalUnit = ShellUnitDisplay.GetCanonical(dependencyObject);
                if (!string.IsNullOrEmpty(canonicalUnit))
                    return canonicalUnit;
            }
            return cellObject switch
            {
                TextBox textBox => textBox.Text ?? string.Empty,
                TextBlock textBlock => textBlock.Text ?? string.Empty,
                _ => string.Empty
            };
        }

        private static CTANGridWithControl? FindActionButtonGrid(CTANMainBearing model, CTANGridWithControl inputGrid)
        {
            foreach (UIElement child in model.mInputPageGrid.Children)
            {
                if (child is not CTANGridWithControl grid || ReferenceEquals(grid, inputGrid))
                    continue;
                CTANObject[][]? table = grid.mControlTable;
                if (table == null)
                    continue;
                foreach (CTANObject[]? row in table)
                {
                    if (row == null)
                        continue;
                    foreach (CTANObject? cell in row)
                    {
                        if (cell?.mObject is CTANButton)
                            return grid;
                    }
                }
            }
            return null;
        }

        private static SideSnapshot ReadSideSnapshot(CTANBearing? bearing)
        {
            if (bearing == null)
                return SideSnapshot.Empty;
            try
            {
                double rawType = 0;
                if (!TryReadBearingValue(bearing, "轴承类型", out rawType))
                    return SideSnapshot.Empty;
                int typeCode = (int)Math.Round(rawType);
                string typeName = GetBearingTypeName(typeCode);
                if (typeCode != CTANBearing.DeepGrooveBallBearing
                    && typeCode != CTANBearing.NeedleBearing
                    && typeCode != CTANBearing.TaperedRollerBearing
                    && typeCode != CTANBearing.AngularContactBallBearing
                    && typeCode != CTANBearing.CustomBearing)
                {
                    return SideSnapshot.Empty;
                }

                if (typeCode == CTANBearing.NeedleBearing)
                {
                    if (!TryReadBearingValue(bearing, "轴承内径Fw", out double fw)
                        || !TryReadBearingValue(bearing, "轴承外径Ew", out double ew)
                        || !TryReadBearingValue(bearing, "轴承宽度Bc", out double bc)
                        || !(fw > 0) || !(ew > fw) || !(bc > 0))
                    {
                        return SideSnapshot.Empty;
                    }
                }
                else
                {
                    if (!TryReadBearingValue(bearing, "轴承内径d", out double d)
                        || !TryReadBearingValue(bearing, "轴承外径D", out double outer)
                        || !(d > 0) || !(outer > d))
                    {
                        return SideSnapshot.Empty;
                    }
                    if (typeCode == CTANBearing.TaperedRollerBearing)
                    {
                        if (!TryReadBearingValue(bearing, "轴承宽度T", out double t) || !(t > 0))
                            return SideSnapshot.Empty;
                    }
                    else
                    {
                        if (!TryReadBearingValue(bearing, "轴承宽度B", out double b) || !(b > 0))
                            return SideSnapshot.Empty;
                    }
                }

                string typeNameResolved = typeName;
                string dimensions = FormatBearingDimensions(bearing, typeCode);
                string brief = FormatBearingBriefDimensions(bearing, typeCode);
                string position = FormatBearingPosition(bearing);
                string rating = FormatBearingRating(bearing, typeCode);
                return new SideSnapshot
                {
                    Exists = true,
                    HasSelection = true,
                    TypeName = typeNameResolved,
                    DimensionsText = dimensions,
                    BriefDimensions = brief,
                    PositionText = position,
                    RatingText = rating,
                };
            }
            catch
            {
                return SideSnapshot.Empty;
            }
        }

        private static bool TryReadBearingValue(CTANBearing bearing, string key, out double value)
        {
            value = 0;
            if (bearing?.mDataStorageDict == null)
                return false;
            if (!bearing.mDataStorageDict.TryGetValue(key, out CTANDouble? entry) || entry == null)
                return false;
            value = entry.Value;
            return IsFinite(value);
        }

        private static string FormatBearingDimensions(CTANBearing bearing, int typeCode)
        {
            if (typeCode == CTANBearing.NeedleBearing)
            {
                return "Fw " + FormatBearingValue(bearing, "轴承内径Fw")
                    + " mm · Ew " + FormatBearingValue(bearing, "轴承外径Ew")
                    + " mm · Bc " + FormatBearingValue(bearing, "轴承宽度Bc") + " mm";
            }
            string text = "d " + FormatBearingValue(bearing, "轴承内径d")
                + " mm · D " + FormatBearingValue(bearing, "轴承外径D");
            if (typeCode == CTANBearing.TaperedRollerBearing)
            {
                text += " mm · T " + FormatBearingValue(bearing, "轴承宽度T")
                    + " mm · B " + FormatBearingValue(bearing, "轴承宽度B")
                    + " mm · C " + FormatBearingValue(bearing, "轴承宽度C")
                    + " mm · a " + FormatBearingValue(bearing, "作用点距离左端面距离a") + " mm";
            }
            else
            {
                text += " mm · B " + FormatBearingValue(bearing, "轴承宽度B")
                    + " mm · a " + FormatBearingValue(bearing, "作用点距离左端面距离a") + " mm";
                if (typeCode == CTANBearing.AngularContactBallBearing)
                    text += " · 接触角 " + FormatBearingValue(bearing, "接触角") + "°";
            }
            return text;
        }

        private static string FormatBearingBriefDimensions(CTANBearing bearing, int typeCode)
        {
            if (typeCode == CTANBearing.NeedleBearing)
            {
                return "Fw " + FormatBearingValue(bearing, "轴承内径Fw")
                    + " · Ew " + FormatBearingValue(bearing, "轴承外径Ew")
                    + " · Bc " + FormatBearingValue(bearing, "轴承宽度Bc") + " mm";
            }
            string widthKey = typeCode == CTANBearing.TaperedRollerBearing ? "轴承宽度T" : "轴承宽度B";
            string widthLabel = typeCode == CTANBearing.TaperedRollerBearing ? "T" : "B";
            return "d " + FormatBearingValue(bearing, "轴承内径d")
                + " · D " + FormatBearingValue(bearing, "轴承外径D")
                + " · " + widthLabel + " " + FormatBearingValue(bearing, widthKey) + " mm";
        }

        private static string FormatBearingPosition(CTANBearing bearing)
        {
            if (!TryReadBearingValue(bearing, "轴承定位面", out double face)
                || !TryReadBearingValue(bearing, "轴承定位面距基准面距离", out double distance)
                || !TryReadBearingValue(bearing, "轴承朝向", out double direction))
            {
                return "未配置";
            }
            return FormatPosition(face, distance, direction);
        }

        private static string FormatBearingRating(CTANBearing bearing, int typeCode)
        {
            if (!TryReadBearingValue(bearing, "基本额定动载荷Cr", out double cr)
                || !TryReadBearingValue(bearing, "基本额定静载荷C0r", out double c0r))
            {
                return "—";
            }
            string text = "Cr " + FormatNumber(cr) + " N · C0r " + FormatNumber(c0r) + " N";
            if (typeCode == CTANBearing.TaperedRollerBearing
                && TryReadBearingValue(bearing, "计算系数e", out double e)
                && TryReadBearingValue(bearing, "计算系数Y", out double y)
                && TryReadBearingValue(bearing, "计算系数Y0", out double y0))
            {
                text += " · e " + FormatNumber(e) + " · Y " + FormatNumber(y) + " · Y0 " + FormatNumber(y0);
            }
            return text;
        }

        private static string FormatBearingValue(CTANBearing bearing, string key)
        {
            return TryReadBearingValue(bearing, key, out double value) ? FormatNumber(value) : "—";
        }

        private static int GetPendingTypeCode(double[] pending)
        {
            if (pending.Length <= IndexBearingType || !IsFinite(pending[IndexBearingType]))
                return 0;
            return (int)Math.Round(pending[IndexBearingType]);
        }

        private static string GetBearingTypeName(int typeCode)
        {
            if (typeCode == CTANBearing.DeepGrooveBallBearing)
                return "深沟球轴承";
            if (typeCode == CTANBearing.NeedleBearing)
                return "滚针轴承";
            if (typeCode == CTANBearing.TaperedRollerBearing)
                return "圆锥滚子轴承";
            if (typeCode == CTANBearing.AngularContactBallBearing)
                return "角接触球轴承";
            if (typeCode == CTANBearing.CustomBearing)
                return "自定义轴承";
            return "未选型";
        }

        private static string FormatPendingDimensions(double[] pending, int typeCode)
        {
            if (!HasPendingIndexes(pending, IndexPointA))
                return "—";
            if (typeCode == CTANBearing.TaperedRollerBearing)
            {
                return "d " + FormatNumber(pending[IndexInnerDiameter])
                    + " mm · D " + FormatNumber(pending[IndexOuterDiameter])
                    + " mm · T " + FormatNumber(pending[IndexWidthPrimary])
                    + " mm · B " + FormatNumber(pending[IndexWidthSecondaryOrAngle])
                    + " mm · C " + FormatNumber(pending[IndexWidthTertiary])
                    + " mm · a " + FormatNumber(pending[IndexPointA]) + " mm";
            }
            if (typeCode == CTANBearing.AngularContactBallBearing)
            {
                double angleDeg = pending[IndexWidthSecondaryOrAngle] * 180.0 / Math.PI;
                return "d " + FormatNumber(pending[IndexInnerDiameter])
                    + " mm · D " + FormatNumber(pending[IndexOuterDiameter])
                    + " mm · B " + FormatNumber(pending[IndexWidthPrimary])
                    + " mm · a " + FormatNumber(pending[IndexPointA])
                    + " mm · 接触角 " + FormatNumber(Math.Round(angleDeg, 2)) + "°";
            }
            if (typeCode == 0)
                return "—";
            return "d " + FormatNumber(pending[IndexInnerDiameter])
                + " mm · D " + FormatNumber(pending[IndexOuterDiameter])
                + " mm · B " + FormatNumber(pending[IndexWidthPrimary]) + " mm";
        }

        private static string FormatPendingPosition(double[] pending, bool left)
        {
            int faceIndex = left ? IndexLeftFace : IndexRightFace;
            int distanceIndex = left ? IndexLeftDistance : IndexRightDistance;
            int directionIndex = left ? IndexLeftDirection : IndexRightDirection;
            if (!HasPendingIndexes(pending, IndexRightDirection))
                return "—";
            return FormatPosition(
                pending[faceIndex],
                pending[distanceIndex],
                pending[directionIndex]);
        }

        private static bool HasPendingIndexes(double[] pending, int maxIndex)
        {
            if (pending == null || pending.Length <= maxIndex)
                return false;
            for (int i = 0; i <= maxIndex; i++)
            {
                if (!IsFinite(pending[i]))
                    return false;
            }
            return true;
        }

        private static string FormatPosition(double face, double distance, double direction)
        {
            if (!IsFinite(face) || !IsFinite(distance) || !IsFinite(direction))
                return "—";
            return "定位面 " + DescribeFace(face)
                + " · 距基准面 " + FormatNumber(distance) + " mm"
                + " · 朝向 " + DescribeDirection(direction);
        }

        private static string DescribeFace(double value)
        {
            int code = (int)Math.Round(value);
            if (code == -1)
                return "右端面";
            if (code == 0)
                return "中间点";
            if (code == 1)
                return "左端面";
            return "未识别(" + FormatNumber(value) + ")";
        }

        private static string DescribeDirection(double value)
        {
            int code = (int)Math.Round(value);
            if (code == -1)
                return "反向";
            if (code == 1)
                return "正向";
            return "未设置(" + FormatNumber(value) + ")";
        }

        private static string FormatNumber(double value)
        {
            if (!IsFinite(value))
                return "—";
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private sealed class SourceField
        {
            public SourceField(string label, string unit, FrameworkElement control)
            {
                Label = label;
                Unit = unit;
                Control = control;
            }

            public string Label { get; }
            public string Unit { get; }
            public FrameworkElement Control { get; }
        }

        private sealed class SideSnapshot
        {
            public static readonly SideSnapshot Empty = new SideSnapshot();

            public bool Exists { get; init; }
            public bool HasSelection { get; init; }
            public string TypeName { get; init; } = "未选型";
            public string DimensionsText { get; init; } = "—";
            public string BriefDimensions { get; init; } = "—";
            public string PositionText { get; init; } = "—";
            public string RatingText { get; init; } = "—";
        }

        private sealed class ViewportInsetConverter : IValueConverter
        {
            private readonly double mInset;

            public ViewportInsetConverter(double inset)
            {
                mInset = inset;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                if (value is double dimension && !double.IsNaN(dimension) && !double.IsInfinity(dimension))
                    return Math.Max(0, dimension - mInset);
                return value;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }
    }
}
