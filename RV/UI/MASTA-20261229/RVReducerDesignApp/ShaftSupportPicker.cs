using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    internal sealed class ShaftSupportPicker : Window
    {
        private readonly MainWindow mOwner;
        private int mSelectedSide;
        private string mNotice = string.Empty;
        private bool mNoticeIsError;
        private bool mBusy;
        private CTANBearing? mPreferred;
        private int mPreferredGroup;
        private bool mUnassignedExpanded;
        private bool mReserveExpanded;

        private Grid mEndButtonsHost = null!;
        private TextBlock mTaskText = null!;
        private StackPanel mBodyStack = null!;
        private TextBlock mNoticeText = null!;

        internal ShaftSupportPicker(MainWindow owner, int initialSide, CTANBearing? preferred = null)
        {
            mOwner = owner ?? throw new ArgumentNullException(nameof(owner));
            mSelectedSide = initialSide == 1 || initialSide == 2 ? initialSide : 0;
            mPreferred = preferred;

            Title = "曲轴左右端支承";
            Width = 760;
            Height = 570;
            MinWidth = 620;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            ShowInTaskbar = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            SetResourceReference(BackgroundProperty, "ShellSurfaceBrush");
            SetResourceReference(ForegroundProperty, "ShellInkBrush");
            SetResourceReference(FontFamilyProperty, "ShellFontFamily");
            SetResourceReference(FontSizeProperty, "ShellBaseFontSize");

            BuildUi();
            Loaded += Window_Loaded;
            PreviewKeyDown += Window_PreviewKeyDown;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            FitToWorkArea();
            RefreshUi();
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && !mBusy)
            {
                e.Handled = true;
                Close();
            }
        }

        private void FitToWorkArea()
        {
            Rect area = SystemParameters.WorkArea;
            if (area.Width <= 0 || area.Height <= 0)
                return;
            Width = Math.Min(Width, Math.Max(MinWidth, area.Width - 60));
            Height = Math.Min(Height, Math.Max(MinHeight, area.Height - 60));
        }

        private void BuildUi()
        {
            var root = new Grid
            {
                Margin = new Thickness(20, 16, 20, 16)
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var title = new TextBlock
            {
                Text = "曲轴左右端支承",
                FontWeight = FontWeights.SemiBold
            };
            title.SetResourceReference(TextBlock.FontSizeProperty, "ShellWorkspaceTitleFontSize");
            title.SetResourceReference(TextBlock.ForegroundProperty, "ShellTitleBrush");
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            mEndButtonsHost = new Grid
            {
                Margin = new Thickness(0, 12, 0, 0)
            };
            mEndButtonsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mEndButtonsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            mEndButtonsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(mEndButtonsHost, 1);
            root.Children.Add(mEndButtonsHost);

            var taskBorder = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 9, 12, 9)
            };
            taskBorder.SetResourceReference(Border.BackgroundProperty, "ShellAccentSoftBrush");
            taskBorder.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");

            var taskPanel = new StackPanel();
            var taskLabel = new TextBlock { Text = "当前任务" };
            taskLabel.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            taskLabel.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            taskPanel.Children.Add(taskLabel);

            mTaskText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
                FontWeight = FontWeights.SemiBold
            };
            mTaskText.SetResourceReference(TextBlock.FontSizeProperty, "ShellBaseFontSize");
            mTaskText.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            taskPanel.Children.Add(mTaskText);
            taskBorder.Child = taskPanel;
            Grid.SetRow(taskBorder, 2);
            root.Children.Add(taskBorder);

            var scroll = new ScrollViewer
            {
                Margin = new Thickness(0, 12, 0, 0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false
            };
            mBodyStack = new StackPanel();
            scroll.Content = mBodyStack;
            Grid.SetRow(scroll, 3);
            root.Children.Add(scroll);

            var footer = new Grid
            {
                Margin = new Thickness(0, 12, 0, 0)
            };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            mNoticeText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            mNoticeText.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            mNoticeText.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            Grid.SetColumn(mNoticeText, 0);
            footer.Children.Add(mNoticeText);

            Button closeButton = CreateButton("关闭", "ShellToolButtonStyle");
            closeButton.Margin = new Thickness(0);
            closeButton.Click += (_, _) =>
            {
                if (!mBusy)
                    Close();
            };
            Grid.SetColumn(closeButton, 1);
            footer.Children.Add(closeButton);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            Content = root;
        }

        private void RefreshUi()
        {
            try
            {
                ShaftSupportPickerSnapshot snapshot = mOwner.CaptureShaftSupportPickerSnapshot();
                UpdateEndButtons(snapshot);
                UpdatePreferredGroup(snapshot);
                UpdateTaskAndBody(snapshot);
                UpdateNotice();
            }
            catch (Exception ex)
            {
                mTaskText.Text = "读取支承状态失败：" + ex.Message;
                mBodyStack.Children.Clear();
                mBodyStack.Children.Add(CreateMessageCard("读取支承状态失败，窗口未修改任何数据。"));
                mNotice = "读取支承状态失败：" + ex.Message;
                mNoticeIsError = true;
                UpdateNotice();
            }
        }

        private void UpdateEndButtons(ShaftSupportPickerSnapshot snapshot)
        {
            mEndButtonsHost.Children.Clear();
            AddEndButton(snapshot, 1);
            AddEndButton(snapshot, 2);
        }

        private void AddEndButton(ShaftSupportPickerSnapshot snapshot, int side)
        {
            bool selected = mSelectedSide == side;
            ShaftSupportPickerEndState state = side == 1 ? snapshot.Left : snapshot.Right;
            string statusText = BuildEndButtonStatus(snapshot, state);

            var panel = new StackPanel();
            var title = new TextBlock
            {
                Text = side == 1 ? "左端支承" : "右端支承",
                FontWeight = FontWeights.SemiBold
            };
            title.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            title.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            panel.Children.Add(title);

            var status = new TextBlock
            {
                Text = statusText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            status.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            status.SetResourceReference(
                TextBlock.ForegroundProperty,
                selected ? "ShellAccentBrush" : "ShellMutedBrush");
            panel.Children.Add(status);

            var button = new Button
            {
                Tag = side,
                Content = panel,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Padding = new Thickness(12, 9, 12, 9),
                MinHeight = 68
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "ShellToolButtonStyle");
            button.SetResourceReference(
                Control.BackgroundProperty,
                selected ? "ShellAccentSoftBrush" : "ShellSurfaceBrush");
            button.SetResourceReference(
                Control.BorderBrushProperty,
                selected ? "ShellAccentBrush" : "ShellLineBrush");
            AutomationProperties.SetName(button, (side == 1 ? "左端支承" : "右端支承") + " " + statusText);
            button.Click += (_, _) =>
            {
                if (mBusy)
                    return;
                mSelectedSide = side;
                mNotice = string.Empty;
                mNoticeIsError = false;
                RefreshUi();
            };

            Grid.SetColumn(button, side == 1 ? 0 : 2);
            mEndButtonsHost.Children.Add(button);
        }

        private string BuildEndButtonStatus(
            ShaftSupportPickerSnapshot snapshot,
            ShaftSupportPickerEndState state)
        {
            if (!snapshot.HasContext)
                return "不可用";
            if (state.Ambiguous)
                return "异常 · 多个对象";
            if (state.Mounted.Count == 1)
                return "已装 · " + mOwner.DescribeShaftSupport(state.Mounted[0]);
            if (state.Designated.Count == 1)
                return "未装 · " + mOwner.DescribeShaftSupport(state.Designated[0]);
            return "空位 · 点击选择";
        }

        private void UpdateTaskAndBody(ShaftSupportPickerSnapshot snapshot)
        {
            ShaftSupportPickerEndState? state = null;
            if (mSelectedSide == 1)
                state = snapshot.Left;
            else if (mSelectedSide == 2)
                state = snapshot.Right;

            mTaskText.Text = BuildTaskText(snapshot, state);
            mBodyStack.Children.Clear();
            if (!snapshot.HasContext)
            {
                mBodyStack.Children.Add(CreateMessageCard(snapshot.Error));
                return;
            }

            if (state == null)
            {
                AddUnassignedSection(snapshot, allowAssign: false, targetSide: 0);
                AddReserveSection(snapshot);
                return;
            }

            RenderSelectedEnd(snapshot, state, mSelectedSide);
            bool canAssign = !state.Ambiguous
                && state.Mounted.Count == 0
                && state.Designated.Count == 0;
            AddUnassignedSection(snapshot, canAssign, mSelectedSide);
            AddReserveSection(snapshot);
        }

        private string BuildTaskText(
            ShaftSupportPickerSnapshot snapshot,
            ShaftSupportPickerEndState? state)
        {
            if (!snapshot.HasContext)
                return "当前工程没有可管理的曲轴系支承。";
            if (mSelectedSide != 1 && mSelectedSide != 2 || state == null)
                return "选择左端或右端，新建支承或使用已有参数。";

            string role = SideRole(mSelectedSide);
            if (state.Ambiguous)
                return role + "有多个有效对象，暂不能操作；请先核对部件树或二维装配。";
            if (state.Mounted.Count == 1)
            {
                if (state.Designated.Count > 0)
                    return "查看" + role + "已装配支承；多余的未装配支承可设为备用。";
                return "查看" + role + "已装配支承；不能再装配或新建。";
            }
            if (state.Designated.Count == 1)
            {
                bool pendingSelection = string.Equals(
                    mOwner.DescribeShaftSupport(state.Designated[0]),
                    "待选型",
                    StringComparison.Ordinal);
                return pendingSelection
                    ? "为" + role + "支承选型。"
                    : "确认" + role + "支承的安装位置。";
            }
            if (snapshot.Unassigned.Count > 0)
                return "为" + role + "使用已有参数，或新建" + role + "支承。";
            return "新建" + role + "支承，再到参数区选型。";
        }

        private void RenderSelectedEnd(
            ShaftSupportPickerSnapshot snapshot,
            ShaftSupportPickerEndState state,
            int side)
        {
            string role = SideRole(side);
            if (state.Ambiguous)
            {
                mBodyStack.Children.Add(CreateSectionTitle(role + "当前状态"));
                var names = new List<string>();
                foreach (CTANBearing bearing in state.Mounted)
                    names.Add(mOwner.GetShaftSupportName(bearing));
                foreach (CTANBearing bearing in state.Designated)
                    names.Add(mOwner.GetShaftSupportName(bearing));
                mBodyStack.Children.Add(CreateMessageCard(
                    role + "存在多个有效对象：" + string.Join("、", names)
                    + "。当前不能装配或新建，请在部件树或二维装配中核对。"));
                return;
            }

            if (state.Mounted.Count == 1)
            {
                mBodyStack.Children.Add(CreateSectionTitle(role + "当前支承"));
                CTANBearing mounted = state.Mounted[0];
                var actions = new List<FrameworkElement>
                {
                    CreateActionButton("查看参数", "ShellToolButtonStyle", () => ViewParameters(mounted))
                };
                mBodyStack.Children.Add(CreateSupportCard(
                    mounted,
                    "已装配 · 不允许重复装配",
                    actions));

                if (state.Designated.Count > 0)
                {
                    mBodyStack.Children.Add(CreateSectionTitle(role + "其他未装配支承"));
                    foreach (CTANBearing extra in state.Designated)
                    {
                        var extraActions = new List<FrameworkElement>
                        {
                            CreateActionButton(
                                "设为备用",
                                "ShellToolButtonStyle",
                                () => SetReserve(extra, reserve: true))
                        };
                        mBodyStack.Children.Add(CreateSupportCard(
                            extra,
                            "未装配 · 该端已装配，不能重复装配",
                            extraActions));
                    }
                }
                return;
            }

            if (state.Designated.Count == 1)
            {
                mBodyStack.Children.Add(CreateSectionTitle(role + "当前未装配支承"));
                CTANBearing designated = state.Designated[0];
                bool pendingSelection = string.Equals(
                    mOwner.DescribeShaftSupport(designated),
                    "待选型",
                    StringComparison.Ordinal);
                var actions = new List<FrameworkElement>
                {
                    CreateActionButton(
                        "选型 / 编辑参数",
                        pendingSelection ? "ShellPrimaryButtonStyle" : "ShellToolButtonStyle",
                        () => ViewParameters(designated))
                };
                if (!pendingSelection)
                {
                    actions.Add(CreateActionButton(
                        "定位装配",
                        "ShellPrimaryButtonStyle",
                        () => MountSupport(designated, side)));
                }
                actions.Add(CreateActionButton(
                    "设为备用",
                    "ShellToolButtonStyle",
                    () => SetReserve(designated, reserve: true)));
                mBodyStack.Children.Add(CreateSupportCard(
                    designated,
                    "未装配 · " + role + "指定",
                    actions));
                return;
            }

            mBodyStack.Children.Add(CreateSectionTitle(role + "当前状态"));
            mBodyStack.Children.Add(CreateEmptyEndCard(side, snapshot.Unassigned.Count));
        }

        private void AddUnassignedSection(
            ShaftSupportPickerSnapshot snapshot,
            bool allowAssign,
            int targetSide)
        {
            if (snapshot.Unassigned.Count == 0)
                return;
            int count = snapshot.Unassigned.Count;
            CTANBearing? current = mPreferred;
            bool hasCurrent = current != null && ContainsReference(snapshot.Unassigned, current);

            var content = new StackPanel
            {
                Margin = new Thickness(0, 6, 0, 0)
            };
            foreach (CTANBearing bearing in OrderWithPreferred(snapshot.Unassigned, current))
            {
                var actions = new List<FrameworkElement>();
                if (allowAssign && (targetSide == 1 || targetSide == 2))
                {
                    string role = SideRole(targetSide);
                    actions.Add(CreateActionButton(
                        "用于" + role,
                        "ShellPrimaryButtonStyle",
                        () => AssignToSide(bearing, targetSide)));
                }
                actions.Add(CreateActionButton(
                    "设为备用",
                    "ShellToolButtonStyle",
                    () => SetReserve(bearing, reserve: true)));
                content.Children.Add(CreateSupportCard(
                    bearing,
                    "待分配 · 未装配",
                    actions,
                    hasCurrent && ReferenceEquals(bearing, current)));
            }

            var header = new StackPanel();
            header.Children.Add(CreateGroupTitle("待分配（" + count + "）"));
            header.Children.Add(CreateGroupHint("展开可使用已有参数。计算前，请将未使用的参数转为备用。"));
            if (count > 1)
            {
                Button batchButton = CreateActionButton(
                    "全部转为备用（" + count + "）",
                    "ShellToolButtonStyle",
                    () => MoveAllUnassignedToReserve(snapshot.Unassigned));
                batchButton.Margin = new Thickness(0, 6, 0, 4);
                batchButton.HorizontalAlignment = HorizontalAlignment.Left;
                ToolTipService.SetToolTip(
                    batchButton,
                    "备用参数可恢复，不参与计算。");
                header.Children.Add(batchButton);
                header.Children.Add(CreateGroupHint("备用参数可恢复，不参与计算。"));
            }

            Expander expander = CreateGroupExpander(
                header,
                content,
                mUnassignedExpanded,
                expanded =>
                {
                    if (expanded)
                        mUnassignedExpanded = true;
                    else
                        mUnassignedExpanded = false;
                },
                "待分配（" + count + "）");
            mBodyStack.Children.Add(expander);
        }

        private void AddReserveSection(ShaftSupportPickerSnapshot snapshot)
        {
            if (snapshot.Reserve.Count == 0)
                return;
            int count = snapshot.Reserve.Count;
            CTANBearing? current = mPreferred;
            bool hasCurrent = current != null && ContainsReference(snapshot.Reserve, current);

            var content = new StackPanel
            {
                Margin = new Thickness(0, 6, 0, 0)
            };
            foreach (CTANBearing bearing in OrderWithPreferred(snapshot.Reserve, current))
            {
                var actions = new List<FrameworkElement>
                {
                    CreateActionButton(
                        "从备用恢复",
                        "ShellToolButtonStyle",
                        () => SetReserve(bearing, reserve: false))
                };
                content.Children.Add(CreateSupportCard(
                    bearing,
                    "备用 · 保留数据，不参与计算",
                    actions,
                    hasCurrent && ReferenceEquals(bearing, current)));
            }

            var header = new StackPanel();
            header.Children.Add(CreateGroupTitle("备用（" + count + "）"));
            header.Children.Add(CreateGroupHint("保留数据，可恢复；不参与计算。"));
            Expander expander = CreateGroupExpander(
                header,
                content,
                mReserveExpanded,
                expanded =>
                {
                    if (expanded)
                        mReserveExpanded = true;
                    else
                        mReserveExpanded = false;
                },
                "备用（" + count + "）");
            mBodyStack.Children.Add(expander);
        }

        private Expander CreateGroupExpander(
            FrameworkElement header,
            FrameworkElement content,
            bool expanded,
            Action<bool> onExpandedChanged,
            string automationName)
        {
            var expander = new Expander
            {
                Header = header,
                Content = content,
                IsExpanded = expanded,
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(expander, automationName);
            expander.Expanded += (_, _) => onExpandedChanged(true);
            expander.Collapsed += (_, _) => onExpandedChanged(false);
            return expander;
        }

        private TextBlock CreateGroupTitle(string text)
        {
            var title = new TextBlock
            {
                Text = text,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            title.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            title.SetResourceReference(TextBlock.ForegroundProperty, "ShellTitleBrush");
            return title;
        }

        private TextBlock CreateGroupHint(string text)
        {
            var hint = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            };
            hint.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            hint.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            return hint;
        }

        private void UpdatePreferredGroup(ShaftSupportPickerSnapshot snapshot)
        {
            int group = 0;
            if (mPreferred != null)
            {
                if (ContainsReference(snapshot.Unassigned, mPreferred))
                    group = 1;
                else if (ContainsReference(snapshot.Reserve, mPreferred))
                    group = 2;
            }
            if (group != mPreferredGroup)
            {
                if (group == 1)
                    mUnassignedExpanded = true;
                else if (group == 2)
                    mReserveExpanded = true;
                mPreferredGroup = group;
            }
        }

        private static bool ContainsReference(List<CTANBearing> list, CTANBearing? bearing)
        {
            if (bearing == null)
                return false;
            foreach (CTANBearing candidate in list)
            {
                if (ReferenceEquals(candidate, bearing))
                    return true;
            }
            return false;
        }

        private static IEnumerable<CTANBearing> OrderWithPreferred(
            List<CTANBearing> list,
            CTANBearing? preferred)
        {
            if (preferred != null && ContainsReference(list, preferred))
                yield return preferred;
            foreach (CTANBearing bearing in list)
            {
                if (preferred != null && ReferenceEquals(bearing, preferred))
                    continue;
                yield return bearing;
            }
        }

        private Border CreateEmptyEndCard(int side, int unassignedCount)
        {
            string role = SideRole(side);
            Border border = CreateCardBorder();
            var panel = new StackPanel();

            var title = new TextBlock
            {
                Text = role + "尚未安装支承",
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            title.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            title.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            panel.Children.Add(title);

            var info = new TextBlock
            {
                Text = unassignedCount > 0
                    ? "新建后到参数区选型；也可展开下方“待分配（" + unassignedCount + "）”，用已有参数。"
                    : "新建后到参数区选型：可从数据库导入，或用轴承推荐。",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            info.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            info.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            panel.Children.Add(info);

            Button createButton = CreateActionButton(
                "新建" + role + "支承",
                "ShellPrimaryButtonStyle",
                () => CreateEndSupport(side));
            createButton.Margin = new Thickness(0, 10, 0, 0);
            panel.Children.Add(createButton);

            border.Child = panel;
            return border;
        }

        private Border CreateSupportCard(
            CTANBearing bearing,
            string statusText,
            List<FrameworkElement> actions,
            bool currentSelection = false)
        {
            Border border = CreateCardBorder();
            if (currentSelection)
            {
                border.SetResourceReference(Border.BackgroundProperty, "ShellAccentSoftBrush");
                border.SetResourceReference(Border.BorderBrushProperty, "ShellAccentBrush");
            }
            var panel = new StackPanel();

            if (currentSelection)
            {
                var badge = new TextBlock
                {
                    Text = "当前选择",
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 3)
                };
                badge.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
                badge.SetResourceReference(TextBlock.ForegroundProperty, "ShellAccentBrush");
                panel.Children.Add(badge);
            }

            var description = new TextBlock
            {
                Text = mOwner.DescribeShaftSupport(bearing),
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold
            };
            description.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            description.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            panel.Children.Add(description);

            var meta = new TextBlock
            {
                Text = statusText + " · 名称：" + mOwner.GetShaftSupportName(bearing),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            };
            meta.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            meta.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            panel.Children.Add(meta);

            if (actions.Count > 0)
            {
                var actionPanel = new WrapPanel
                {
                    Margin = new Thickness(0, 8, 0, 0)
                };
                foreach (FrameworkElement action in actions)
                    actionPanel.Children.Add(action);
                panel.Children.Add(actionPanel);
            }

            border.Child = panel;
            return border;
        }

        private Border CreateCardBorder()
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            border.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            return border;
        }

        private Border CreateMessageCard(string message)
        {
            Border border = CreateCardBorder();
            var text = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap
            };
            text.SetResourceReference(TextBlock.FontSizeProperty, "ShellBaseFontSize");
            text.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            border.Child = text;
            return border;
        }

        private TextBlock CreateSectionTitle(string text)
        {
            var title = new TextBlock
            {
                Text = text,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 6)
            };
            title.SetResourceReference(TextBlock.FontSizeProperty, "ShellSectionTitleFontSize");
            title.SetResourceReference(TextBlock.ForegroundProperty, "ShellTitleBrush");
            return title;
        }

        private static Button CreateButton(string text, string styleKey)
        {
            var button = new Button
            {
                Content = text,
                MinWidth = 84,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0)
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
            AutomationProperties.SetName(button, text);
            return button;
        }

        private static Button CreateActionButton(
            string text,
            string styleKey,
            Action action)
        {
            Button button = CreateButton(text, styleKey);
            button.Margin = new Thickness(0, 0, 8, 6);
            button.Click += (_, _) => action();
            return button;
        }

        private void UpdateNotice()
        {
            bool hasNotice = !string.IsNullOrWhiteSpace(mNotice);
            mNoticeText.Text = hasNotice ? mNotice : "摆线轮的配套滚针随轮装配。";
            string brushKey = !hasNotice
                ? "ShellMutedBrush"
                : (mNoticeIsError ? "ShellExitTextHoverBrush" : "ShellAccentBrush");
            mNoticeText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        }

        private static string SideRole(int side)
        {
            return side == 1 ? "左端" : "右端";
        }

        private static void SetErrorNotice(ref string notice, ref bool isError, string message)
        {
            notice = message;
            isError = true;
        }

        private static void SetInfoNotice(ref string notice, ref bool isError, string message)
        {
            notice = message;
            isError = false;
        }

        private bool TryRefreshOwner(out string error)
        {
            try
            {
                mOwner.RefreshShaftSupportUi();
                error = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private bool TryFocusOwner(CTANBearing bearing, out string error)
        {
            try
            {
                mOwner.FocusShaftSupport(bearing);
                error = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private void CreateEndSupport(int side)
        {
            if (mBusy || mSelectedSide != side)
                return;
            mBusy = true;
            try
            {
                if (!mOwner.TryCreateShaftEndSupport(side, out CTANBearing? created, out string error)
                    || created == null)
                {
                    SetErrorNotice(ref mNotice, ref mNoticeIsError, "新建失败：" + error);
                    RefreshUi();
                    return;
                }

                string role = SideRole(side);
                string name = mOwner.GetShaftSupportName(created);
                bool refreshed = TryRefreshOwner(out string refreshError);
                bool focused = TryFocusOwner(created, out string focusError);
                string notice = "已新建" + role + "支承“" + name
                    + "”。请在参数区从数据库导入或使用轴承推荐完成选型。";
                if (!focused && !string.IsNullOrWhiteSpace(focusError))
                    notice += " 未能切换到参数页：" + focusError;
                else if (!refreshed && !string.IsNullOrWhiteSpace(refreshError))
                    notice += " 界面刷新未完成：" + refreshError;
                mOwner.ShowShaftSupportNotice(notice);
                Close();
            }
            catch (Exception ex)
            {
                SetErrorNotice(ref mNotice, ref mNoticeIsError, "新建失败：" + ex.Message);
                try
                {
                    RefreshUi();
                }
                catch
                {
                    // 窗口内刷新失败不覆盖按钮操作结果。
                }
            }
            finally
            {
                mBusy = false;
            }
        }

        private void AssignToSide(CTANBearing bearing, int side)
        {
            if (mBusy || mSelectedSide != side)
                return;
            mBusy = true;
            try
            {
                if (!mOwner.TryAssignShaftSupportRole(bearing, side, out string error))
                {
                    SetErrorNotice(ref mNotice, ref mNoticeIsError, "指定端失败：" + error);
                    RefreshUi();
                    return;
                }

                string role = SideRole(side);
                string name = mOwner.GetShaftSupportName(bearing);
                bool refreshed = TryRefreshOwner(out string refreshError);
                bool focused = TryFocusOwner(bearing, out string focusError);
                string notice = "已将“" + name + "”指定为" + role + "支承；类型和参数未变更。";
                if (!focused && !string.IsNullOrWhiteSpace(focusError))
                    notice += " 未能切换到参数页：" + focusError;
                else if (!refreshed && !string.IsNullOrWhiteSpace(refreshError))
                    notice += " 界面刷新未完成：" + refreshError;
                mOwner.ShowShaftSupportNotice(notice);
                SetInfoNotice(ref mNotice, ref mNoticeIsError, notice);
                Close();
            }
            catch (Exception ex)
            {
                SetErrorNotice(ref mNotice, ref mNoticeIsError, "指定端失败：" + ex.Message);
                try
                {
                    RefreshUi();
                }
                catch
                {
                    // 窗口内刷新失败不覆盖按钮操作结果。
                }
            }
            finally
            {
                mBusy = false;
            }
        }

        private void ViewParameters(CTANBearing bearing)
        {
            if (mBusy)
                return;
            if (!mOwner.IsShaftSupportManaged(bearing))
            {
                SetErrorNotice(ref mNotice, ref mNoticeIsError, "所选对象已不属于当前曲轴系，未打开参数。");
                RefreshUi();
                return;
            }
            mBusy = true;
            try
            {
                if (!TryFocusOwner(bearing, out string error))
                {
                    SetErrorNotice(ref mNotice, ref mNoticeIsError, "未能打开参数：" + error);
                    RefreshUi();
                    return;
                }
                Close();
            }
            finally
            {
                mBusy = false;
            }
        }

        private void MountSupport(CTANBearing bearing, int side)
        {
            if (mBusy)
                return;
            mBusy = true;
            try
            {
                if (!mOwner.TryMountShaftSupport(bearing, side, out string error))
                {
                    SetErrorNotice(ref mNotice, ref mNoticeIsError, "定位装配失败：" + error);
                    RefreshUi();
                    return;
                }

                string role = SideRole(side);
                string name = mOwner.GetShaftSupportName(bearing);
                bool refreshed = TryRefreshOwner(out string refreshError);
                bool focused = TryFocusOwner(bearing, out string focusError);
                string notice = "已定位装配“" + name + "”到" + role + "。";
                if (!focused && !string.IsNullOrWhiteSpace(focusError))
                    notice += " 参数页定位未完成：" + focusError;
                else if (!refreshed && !string.IsNullOrWhiteSpace(refreshError))
                    notice += " 界面刷新未完成：" + refreshError;
                mOwner.ShowShaftSupportNotice(notice);
                SetInfoNotice(ref mNotice, ref mNoticeIsError, notice);
                RefreshUi();
            }
            catch (Exception ex)
            {
                SetErrorNotice(ref mNotice, ref mNoticeIsError, "定位装配失败：" + ex.Message);
                try
                {
                    RefreshUi();
                }
                catch
                {
                    // 窗口内刷新失败不覆盖按钮操作结果。
                }
            }
            finally
            {
                mBusy = false;
            }
        }

        private void SetReserve(CTANBearing bearing, bool reserve)
        {
            if (mBusy)
                return;
            mBusy = true;
            try
            {
                if (!mOwner.TrySetShaftSupportReserve(bearing, reserve, out string error))
                {
                    SetErrorNotice(
                        ref mNotice,
                        ref mNoticeIsError,
                        (reserve ? "设为备用失败：" : "从备用恢复失败：") + error);
                    RefreshUi();
                    return;
                }

                string name = mOwner.GetShaftSupportName(bearing);
                if (!reserve)
                {
                    mPreferred = bearing;
                    mPreferredGroup = 0;
                }
                bool refreshed = TryRefreshOwner(out string refreshError);
                string notice = reserve
                    ? "已将“" + name + "”设为备用：保留全部参数数据，不参与计算。"
                    : "已从备用恢复“" + name + "”：参数保留，请选择用于左端或右端。";
                if (!refreshed && !string.IsNullOrWhiteSpace(refreshError))
                    notice += " 界面刷新未完成：" + refreshError;
                mOwner.ShowShaftSupportNotice(notice);
                SetInfoNotice(ref mNotice, ref mNoticeIsError, notice);
                RefreshUi();
            }
            catch (Exception ex)
            {
                SetErrorNotice(
                    ref mNotice,
                    ref mNoticeIsError,
                    (reserve ? "设为备用失败：" : "从备用恢复失败：") + ex.Message);
                try
                {
                    RefreshUi();
                }
                catch
                {
                    // 窗口内刷新失败不覆盖按钮操作结果。
                }
            }
            finally
            {
                mBusy = false;
            }
        }

        private void MoveAllUnassignedToReserve(List<CTANBearing> snapshotUnassigned)
        {
            if (mBusy)
                return;
            mBusy = true;
            try
            {
                if (!mOwner.TryMoveUnassignedShaftSupportsToReserve(
                        snapshotUnassigned,
                        out int movedCount,
                        out string error))
                {
                    SetErrorNotice(
                        ref mNotice,
                        ref mNoticeIsError,
                        "全部转为备用失败：" + error);
                    RefreshUi();
                    return;
                }

                bool refreshed = TryRefreshOwner(out string refreshError);
                string notice = "已将" + movedCount
                    + "个待分配支承转为备用：保留数据可恢复，不参与计算。";
                if (!refreshed && !string.IsNullOrWhiteSpace(refreshError))
                    notice += " 界面刷新未完成：" + refreshError;
                mOwner.ShowShaftSupportNotice(notice);
                SetInfoNotice(ref mNotice, ref mNoticeIsError, notice);
                RefreshUi();
            }
            catch (Exception ex)
            {
                SetErrorNotice(
                    ref mNotice,
                    ref mNoticeIsError,
                    "全部转为备用失败：" + ex.Message);
                try
                {
                    RefreshUi();
                }
                catch
                {
                    // 窗口内刷新失败不覆盖按钮操作结果。
                }
            }
            finally
            {
                mBusy = false;
            }
        }
    }
}
