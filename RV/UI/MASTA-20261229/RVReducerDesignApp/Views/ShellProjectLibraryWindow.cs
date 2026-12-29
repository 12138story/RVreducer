using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using RVReducerDesignApp.Services;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace RVReducerDesignApp.Views
{
    /// <summary>
    /// M5-P1-DIALOG：工程管理窗口。
    /// 仅通过 MainWindow 公开的工程库宿主 API 读写工程库，不直接接触工程持久化文件或域数据键。
    /// 所有颜色与字号均通过 DynamicResource 引用 Styles/Appearance.xaml / UiShell.xaml 中真实存在的资源。
    /// </summary>
    public sealed class ShellProjectLibraryWindow : Window
    {
        private const int MaxNameLength = 80;
        private const int MaxImportFileBytes = 20 * 1024 * 1024;
        private const long MaxImportTotalBytes = 100L * 1024 * 1024;
        private const int MaxImportFileCount = 100;
        private const string FileTooLargeMessage = "单个工程文件不能超过 20 MiB。";
        private const string BatchTotalTooLargeMessage = "一次最多读取总大小 100 MiB 的工程文件，该文件超出总大小限制，未读取。";
        private const string FileCountTooLargeMessage = "一次最多导入 100 个文件，该文件超出数量限制，未读取。";
        private const string PdfNotSupportedMessage = "该文件是 PDF，不是原生工程 JSON；PDF 仅用于查看，不能作为工程导入。";
        private const string HtmlNotSupportedMessage = "该文件是网页文件，不是原生工程 JSON；当前尚未适配网页版工程格式，无法导入。";
        private const string WebJsonNotSupportedMessage = "检测到网页版 RV Studio 工程/工程库 JSON；当前尚未适配网页格式，无法导入。";

        private readonly MainWindow mOwner;
        private readonly List<ShellProjectRecord> mProjects = new();
        private readonly List<ImportEntry> mImportEntries = new();

        private TextBlock mTitleText = null!;
        private TextBlock mActiveProjectText = null!;
        private TextBlock mCountText = null!;
        private Grid mManagerRoot = null!;
        private Grid mImportRoot = null!;
        private ScrollViewer mListScroll = null!;
        private StackPanel mListPanel = null!;
        private ScrollViewer mEditScroll = null!;
        private TextBlock mEditTitleText = null!;
        private TextBlock mEditNoteText = null!;
        private TextBlock mEditErrorText = null!;
        private TextBox mEditNameBox = null!;
        private Button mEditConfirmButton = null!;
        private TextBlock mNoticeText = null!;
        private TextBlock mStatusText = null!;
        private StackPanel mImportRowsPanel = null!;
        private TextBlock mImportSummaryText = null!;
        private TextBlock mImportStatusText = null!;
        private Button mImportConfirmButton = null!;

        private ViewMode mViewMode = ViewMode.Manager;
        private EditMode mEditMode = EditMode.None;
        private Guid mActiveProjectId;
        private string mActiveProjectName = string.Empty;
        private string mHostNotice = string.Empty;
        private Guid? mEditProjectId;
        private Guid? mPendingRenameId;
        private bool mImportCloseOnCancel;
        private bool mShown;

        private enum ViewMode
        {
            Manager,
            Import
        }

        private enum EditMode
        {
            None,
            New,
            Rename
        }

        private sealed class ImportEntry
        {
            public string FileName = string.Empty;
            public string? Error;
            public string BaseName = string.Empty;
            public string PreviewName = string.Empty;
            public string Json = string.Empty;
            public string Warnings = string.Empty;
            public string RowError = string.Empty;
            public TextBox? NameBox;
            public TextBlock? RowErrorText;
        }

        public ShellProjectLibraryWindow(MainWindow owner)
        {
            mOwner = owner ?? throw new ArgumentNullException(nameof(owner));

            Title = "工程管理";
            Width = 760;
            Height = 660;
            MinWidth = 520;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Owner = mOwner;
            ResizeMode = ResizeMode.CanResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            SetResourceReference(BackgroundProperty, "ShellSurfaceBrush");
            SetResourceReference(ForegroundProperty, "ShellInkBrush");
            SetResourceReference(FontFamilyProperty, "ShellFontFamily");
            SetResourceReference(FontSizeProperty, "ShellBaseFontSize");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            BuildUi();
            PreviewKeyDown += Window_PreviewKeyDown;
            Loaded += Window_Loaded;
        }

        /// <summary>
        /// 打开当前窗口内的名称编辑区域。在 ShowDialog 之前调用时挂起到 Loaded；
        /// 在窗口已打开（含 ShowDialog 之后派发）时立即切换。
        /// </summary>
        public void ShowRename(Guid id)
        {
            if (id == Guid.Empty)
            {
                ShowStatus("未找到要重命名的工程。", true);
                return;
            }

            if (!IsLoaded)
            {
                mPendingRenameId = id;
                // 调用方既可能紧接着调用 ShowDialog()，也可能只调用 ShowRename(id) 后返回。
                // 若后者，则在当前 UI 消息处理返回、确认窗口未被显示后由窗口自行以模态方式打开，
                // 保证名称编辑区域可见；若调用方已同步调用 ShowDialog()，这里不会重复显示。
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (mShown || IsLoaded || IsVisible)
                        return;
                    if (!mPendingRenameId.HasValue)
                        return;
                    try
                    {
                        ShowDialog();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }), DispatcherPriority.Background);
                return;
            }

            BeginRename(id);
        }

        /// <summary>选择原生工程 JSON 文件，逐文件预检后打开导入预览窗口。</summary>
        public static void ShowImport(MainWindow owner)
        {
            if (owner == null)
                throw new ArgumentNullException(nameof(owner));

            List<ImportEntry>? entries = PickAndPrecheckImportFiles(owner);
            if (entries == null || entries.Count == 0)
                return;

            var window = new ShellProjectLibraryWindow(owner);
            window.LoadImportEntries(entries, closeOnCancel: true);
            window.ShowDialog();
        }

        private void BuildUi()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Content = root;

            // 顶部标题栏
            var header = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 16, 20, 12)
            };
            header.SetResourceReference(Border.BackgroundProperty, "ShellWorkspaceHeaderBrush");
            header.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var headerText = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
            mTitleText = CreateText("工程管理", "ShellBrandFontSize", "ShellTitleBrush", wrap: false);
            mTitleText.FontWeight = FontWeights.SemiBold;
            headerText.Children.Add(mTitleText);

            mActiveProjectText = CreateText(string.Empty, "ShellAuxFontSize", "ShellMutedBrush", wrap: false);
            mActiveProjectText.TextTrimming = TextTrimming.CharacterEllipsis;
            mActiveProjectText.Margin = new Thickness(0, 4, 0, 0);
            headerText.Children.Add(mActiveProjectText);
            Grid.SetColumn(headerText, 0);
            headerGrid.Children.Add(headerText);

            var countChip = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            countChip.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            countChip.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            mCountText = CreateText("共 0 个工程", "ShellAuxFontSize", "ShellMutedBrush", wrap: false);
            countChip.Child = mCountText;
            Grid.SetColumn(countChip, 1);
            headerGrid.Children.Add(countChip);
            header.Child = headerGrid;

            BuildManagerRoot(root);
            BuildImportRoot(root);
        }

        private void BuildManagerRoot(Grid root)
        {
            mManagerRoot = new Grid { Margin = new Thickness(20, 14, 20, 14) };
            mManagerRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mManagerRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mManagerRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mManagerRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(mManagerRoot, 1);
            root.Children.Add(mManagerRoot);

            // 顶部：新建 / 导入
            var toolbar = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 12) };
            var description = CreateText("工程独立保存，切换前会保存当前草稿。", "ShellAuxFontSize", "ShellMutedBrush");
            description.Margin = new Thickness(0, 0, 0, 8);
            toolbar.Children.Add(description);

            var topActions = new WrapPanel { Orientation = Orientation.Horizontal };
            var newButton = CreateButton("新建工程", "ShellToolButtonStyle", (_, _) => BeginNewProject());
            newButton.Margin = new Thickness(0, 0, 8, 6);
            newButton.ToolTip = "使用原程序初始参数创建新工程";
            topActions.Children.Add(newButton);

            var importButton = CreateButton("导入工程", "ShellPrimaryButtonStyle", (_, _) => BeginImportFromDialog());
            importButton.Margin = new Thickness(0, 0, 0, 6);
            importButton.ToolTip = "选择一个或多个原生工程 JSON 文件导入";
            topActions.Children.Add(importButton);
            toolbar.Children.Add(topActions);
            Grid.SetRow(toolbar, 0);
            mManagerRoot.Children.Add(toolbar);

            // 中部：列表与就地名称编辑区共享同一可用区域，避免小窗口/140% 字号溢出
            var contentGrid = new Grid();
            Grid.SetRow(contentGrid, 1);
            mManagerRoot.Children.Add(contentGrid);

            mListScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                CanContentScroll = false,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ApplyScrollBarStyle(mListScroll);
            mListPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 2, 6, 2) };
            mListScroll.Content = mListPanel;
            contentGrid.Children.Add(mListScroll);

            mEditScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ApplyScrollBarStyle(mEditScroll);

            var editPanel = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 2, 6, 2)
            };
            editPanel.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            editPanel.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");

            var editStack = new StackPanel { Orientation = Orientation.Vertical };
            mEditTitleText = CreateText("重命名工程", "ShellSectionTitleFontSize", "ShellInkBrush");
            mEditTitleText.FontWeight = FontWeights.SemiBold;
            editStack.Children.Add(mEditTitleText);

            var nameLabel = CreateText("工程名称", "ShellAuxFontSize", "ShellMutedBrush");
            nameLabel.Margin = new Thickness(0, 12, 0, 5);
            editStack.Children.Add(nameLabel);

            mEditNameBox = new TextBox
            {
                MaxLength = MaxNameLength,
                AcceptsReturn = false,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            mEditNameBox.SetResourceReference(FrameworkElement.StyleProperty, "ShellAssistantTextBoxStyle");
            mEditNameBox.KeyDown += EditNameBox_KeyDown;
            mEditNameBox.TextChanged += EditNameBox_TextChanged;
            editStack.Children.Add(mEditNameBox);

            mEditNoteText = CreateText("使用原程序初始参数创建，请核对工况后计算。", "ShellAuxFontSize", "ShellMutedBrush");
            mEditNoteText.Margin = new Thickness(0, 8, 0, 0);
            mEditNoteText.Visibility = Visibility.Collapsed;
            editStack.Children.Add(mEditNoteText);

            mEditErrorText = CreateText(string.Empty, "ShellAuxFontSize", "ShellExitTextHoverBrush");
            mEditErrorText.Margin = new Thickness(0, 8, 0, 0);
            mEditErrorText.Visibility = Visibility.Collapsed;
            editStack.Children.Add(mEditErrorText);

            var editActions = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            var cancelEditButton = CreateButton("取消", "ShellToolButtonStyle", (_, _) => CancelEdit());
            cancelEditButton.Margin = new Thickness(0, 0, 8, 6);
            editActions.Children.Add(cancelEditButton);
            mEditConfirmButton = CreateButton("保存名称", "ShellPrimaryButtonStyle", (_, _) => SubmitEdit());
            mEditConfirmButton.Margin = new Thickness(0, 0, 0, 6);
            editActions.Children.Add(mEditConfirmButton);
            editStack.Children.Add(editActions);

            editPanel.Child = editStack;
            mEditScroll.Content = editPanel;
            contentGrid.Children.Add(mEditScroll);

            // 底部 notice / status 区
            var noticeStack = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 2, 0, 0) };
            var formatNote = CreateText("导入仅支持原生工程 JSON（.json）；网页版工程格式和 PDF 均未适配，不能作为工程导入。", "ShellAuxFontSize", "ShellMutedBrush");
            formatNote.Margin = new Thickness(0, 0, 0, 4);
            noticeStack.Children.Add(formatNote);

            mNoticeText = CreateText(string.Empty, "ShellAuxFontSize", "ShellTextBrush");
            mNoticeText.Visibility = Visibility.Collapsed;
            mNoticeText.Margin = new Thickness(0, 0, 0, 4);
            noticeStack.Children.Add(mNoticeText);

            mStatusText = CreateText(string.Empty, "ShellAuxFontSize", "ShellAccentBrush");
            mStatusText.Visibility = Visibility.Collapsed;
            noticeStack.Children.Add(mStatusText);

            Grid.SetRow(noticeStack, 2);
            mManagerRoot.Children.Add(noticeStack);

            // 底部：导出恢复文件 / 关闭
            var footerBorder = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 0),
                Margin = new Thickness(0, 8, 0, 0)
            };
            footerBorder.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            var footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var recoveryButton = CreateButton("导出恢复文件", "ShellToolButtonStyle", (_, _) => ExportLibraryRecovery());
            recoveryButton.HorizontalAlignment = HorizontalAlignment.Left;
            recoveryButton.ToolTip = "导出工程库恢复文件，用于工程库损坏时保留数据。";
            Grid.SetColumn(recoveryButton, 0);
            footerGrid.Children.Add(recoveryButton);

            var closeButton = CreateButton("关闭", "ShellToolButtonStyle", (_, _) => Close());
            closeButton.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(closeButton, 1);
            footerGrid.Children.Add(closeButton);

            footerBorder.Child = footerGrid;
            Grid.SetRow(footerBorder, 3);
            mManagerRoot.Children.Add(footerBorder);
        }

        private void BuildImportRoot(Grid root)
        {
            mImportRoot = new Grid
            {
                Margin = new Thickness(20, 14, 20, 14),
                Visibility = Visibility.Collapsed
            };
            mImportRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mImportRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mImportRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mImportRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(mImportRoot, 1);
            root.Children.Add(mImportRoot);

            var intro = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 10) };
            var introText = CreateText("可编辑每个工程名称。重名时自动添加编号，不会覆盖已有工程；确认后仅导入有效工程，有错误的文件不会导入。", "ShellBaseFontSize", "ShellTextBrush");
            introText.Margin = new Thickness(0, 0, 0, 5);
            intro.Children.Add(introText);
            var formatNote = CreateText(
                "仅支持原 WPF 原生工程 JSON（.json）；网页版工程格式与 PDF 均未适配，不能导入。单个文件不超过 20 MiB，一次最多 100 个文件、总读取不超过 100 MiB。",
                "ShellAuxFontSize",
                "ShellMutedBrush");
            intro.Children.Add(formatNote);
            Grid.SetRow(intro, 0);
            mImportRoot.Children.Add(intro);

            var importScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                CanContentScroll = false,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ApplyScrollBarStyle(importScroll);
            mImportRowsPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 2, 6, 2) };
            importScroll.Content = mImportRowsPanel;
            Grid.SetRow(importScroll, 1);
            mImportRoot.Children.Add(importScroll);

            var summaryPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 2, 0, 0) };
            mImportSummaryText = CreateText("0 个文件可导入，0 个文件有错误且不会导入。", "ShellAuxFontSize", "ShellTextBrush");
            summaryPanel.Children.Add(mImportSummaryText);
            mImportStatusText = CreateText(string.Empty, "ShellAuxFontSize", "ShellExitTextHoverBrush");
            mImportStatusText.Margin = new Thickness(0, 4, 0, 0);
            mImportStatusText.Visibility = Visibility.Collapsed;
            summaryPanel.Children.Add(mImportStatusText);
            Grid.SetRow(summaryPanel, 2);
            mImportRoot.Children.Add(summaryPanel);

            var footerBorder = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 0),
                Margin = new Thickness(0, 8, 0, 0)
            };
            footerBorder.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            var footerGrid = new Grid();
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cancelHint = CreateText("取消不会修改工程。", "ShellAuxFontSize", "ShellMutedBrush");
            cancelHint.VerticalAlignment = VerticalAlignment.Center;
            cancelHint.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(cancelHint, 0);
            footerGrid.Children.Add(cancelHint);

            var importActions = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var cancelImportButton = CreateButton("取消", "ShellToolButtonStyle", (_, _) => CancelImport());
            cancelImportButton.Margin = new Thickness(0, 0, 8, 6);
            importActions.Children.Add(cancelImportButton);
            mImportConfirmButton = CreateButton("导入全部有效工程", "ShellPrimaryButtonStyle", (_, _) => ConfirmImport());
            mImportConfirmButton.Margin = new Thickness(0, 0, 0, 6);
            mImportConfirmButton.IsEnabled = false;
            importActions.Children.Add(mImportConfirmButton);
            Grid.SetColumn(importActions, 1);
            footerGrid.Children.Add(importActions);

            footerBorder.Child = footerGrid;
            Grid.SetRow(footerBorder, 3);
            mImportRoot.Children.Add(footerBorder);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            mShown = true;
            RefreshFromHost();

            if (mPendingRenameId.HasValue)
            {
                Guid pending = mPendingRenameId.Value;
                mPendingRenameId = null;
                if (mViewMode == ViewMode.Manager)
                    BeginRename(pending);
            }

            if (mViewMode == ViewMode.Import)
            {
                ApplyPreviewNames();
                BuildImportRows();
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
                return;

            if (mViewMode == ViewMode.Import)
            {
                e.Handled = true;
                CancelImport();
            }
            else if (mEditMode != EditMode.None)
            {
                e.Handled = true;
                CancelEdit();
            }
            else
            {
                e.Handled = true;
                Close();
            }
        }

        private void EditNameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                SubmitEdit();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelEdit();
            }
        }

        private void EditNameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (mEditErrorText.Visibility == Visibility.Visible)
            {
                mEditErrorText.Text = string.Empty;
                mEditErrorText.Visibility = Visibility.Collapsed;
            }
        }

        private bool RefreshFromHost()
        {
            try
            {
                IReadOnlyList<ShellProjectRecord>? records = mOwner.GetManagedProjects();
                var snapshot = new List<ShellProjectRecord>();
                if (records != null)
                {
                    foreach (ShellProjectRecord? record in records)
                    {
                        if (record == null)
                            continue;
                        snapshot.Add(new ShellProjectRecord
                        {
                            Id = record.Id,
                            Name = record.Name ?? string.Empty,
                            CreatedUtc = record.CreatedUtc,
                            UpdatedUtc = record.UpdatedUtc,
                            NativeJson = string.Empty
                        });
                    }
                }

                mProjects.Clear();
                mProjects.AddRange(snapshot);
                mActiveProjectId = mOwner.ActiveProjectId;
                mActiveProjectName = mOwner.ActiveProjectName ?? string.Empty;
                mHostNotice = mOwner.ProjectLibraryNotice ?? string.Empty;
            }
            catch (Exception ex)
            {
                ShowStatus(FormatHostError(ex.Message, "读取工程列表失败。"), true);
                return false;
            }

            mNoticeText.Text = mHostNotice;
            mNoticeText.Visibility = string.IsNullOrWhiteSpace(mHostNotice) ? Visibility.Collapsed : Visibility.Visible;
            UpdateActiveProjectText();
            RebuildProjectRows();
            UpdateHeaderCount();
            return true;
        }

        private void UpdateHeaderCount()
        {
            if (mCountText == null)
                return;

            if (mViewMode == ViewMode.Import)
                mCountText.Text = "已选择 " + mImportEntries.Count.ToString(CultureInfo.InvariantCulture) + " 个文件";
            else
                mCountText.Text = "共 " + mProjects.Count.ToString(CultureInfo.InvariantCulture) + " 个工程";
        }

        private void UpdateActiveProjectText()
        {
            string activeName = mActiveProjectName;
            if (string.IsNullOrWhiteSpace(activeName))
            {
                ShellProjectRecord? active = mProjects.FirstOrDefault(p => p.Id == mActiveProjectId);
                if (active != null)
                    activeName = active.Name;
            }
            if (string.IsNullOrWhiteSpace(activeName))
                activeName = "未命名工程";

            string line = "当前工程：" + activeName;
            mActiveProjectText.Text = line;
            mActiveProjectText.ToolTip = line;
        }

        private void RebuildProjectRows()
        {
            mListPanel.Children.Clear();
            if (mProjects.Count == 0)
            {
                var empty = CreateText("暂无工程。", "ShellAuxFontSize", "ShellMutedBrush");
                empty.Margin = new Thickness(8);
                mListPanel.Children.Add(empty);
                return;
            }

            foreach (ShellProjectRecord record in mProjects)
                mListPanel.Children.Add(CreateProjectRow(record));
        }

        private Border CreateProjectRow(ShellProjectRecord record)
        {
            bool isActive = record.Id == mActiveProjectId;
            string displayName = string.IsNullOrWhiteSpace(record.Name) ? "未命名工程" : record.Name;

            var row = new Border
            {
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 16, 14, 16),
                Margin = new Thickness(0, 0, 0, 10),
                SnapsToDevicePixels = true
            };

            var iconTile = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = true
            };
            iconTile.SetResourceReference(Border.BackgroundProperty, "ShellAccentSoftBrush");
            iconTile.SetResourceReference(Border.BorderBrushProperty, "ShellCheckedBorderBrush");

            var icon = new WpfPath
            {
                Width = 20,
                Height = 20,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                SnapsToDevicePixels = true
            };
            icon.SetResourceReference(WpfPath.DataProperty, "ShellIconSystemGeometry");
            icon.SetResourceReference(WpfPath.StrokeProperty, "ShellAccentBrush");
            iconTile.Child = icon;

            var textStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var nameLine = new Grid();
            nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameText = CreateText(displayName, "ShellParamLabelFontSize", "ShellInkBrush");
            nameText.FontWeight = FontWeights.SemiBold;
            nameText.ToolTip = displayName;
            Grid.SetColumn(nameText, 0);
            nameLine.Children.Add(nameText);

            if (isActive)
            {
                var chipText = CreateText("当前工程", "ShellAuxFontSize", "ShellCheckedTextBrush", wrap: false);
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 2, 7, 2),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(8, 0, 0, 0),
                    Child = chipText,
                    SnapsToDevicePixels = true
                };
                chip.SetResourceReference(Border.BackgroundProperty, "ShellAccentSoftBrush");
                chip.SetResourceReference(Border.BorderBrushProperty, "ShellAccentBrush");
                Grid.SetColumn(chip, 1);
                nameLine.Children.Add(chip);
            }
            textStack.Children.Add(nameLine);

            var timeText = CreateText(FormatUpdatedTime(record.UpdatedUtc), "ShellAuxFontSize", "ShellMutedBrush");
            timeText.Margin = new Thickness(0, 4, 0, 0);
            textStack.Children.Add(timeText);

            var actions = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var openButton = CreateButton(isActive ? "当前" : "打开", "ShellToolButtonStyle", (_, _) => OnOpenProject(record.Id));
            openButton.IsEnabled = !isActive;
            openButton.Margin = new Thickness(0, 2, 6, 2);
            openButton.ToolTip = isActive ? "当前工程" : "打开并切换到该工程";
            actions.Children.Add(openButton);

            var renameButton = CreateButton("重命名", "ShellToolButtonStyle", (_, _) => BeginRename(record.Id));
            renameButton.Margin = new Thickness(0, 2, 6, 2);
            renameButton.ToolTip = "修改工程名称";
            actions.Children.Add(renameButton);

            var exportButton = CreateButton("导出", "ShellToolButtonStyle", (_, _) => OnExportProject(record.Id));
            exportButton.Margin = new Thickness(0, 2, 0, 2);
            exportButton.ToolTip = "导出工程 JSON";
            actions.Children.Add(exportButton);

            double baseFontSize = 13.0;
            if (TryFindResource("ShellBaseFontSize") is double currentFontSize && currentFontSize > 0)
                baseFontSize = currentFontSize;
            var layout = new ProjectRowLayoutPanel
            {
                IconGap = 12,
                ActionGap = 16,
                StackedGap = 8,
                MinTextWidth = 220.0 * (baseFontSize / 13.0)
            };
            layout.Children.Add(iconTile);
            layout.Children.Add(textStack);
            layout.Children.Add(actions);
            row.Child = layout;
            AttachRowFeedback(row, isActive);
            return row;
        }

        /// <summary>
        /// 工程行自适应布局：宽屏时图标、名称/时间与操作按钮同一横行；
        /// 可用宽度不足或字号放大后名称区低于最小宽度时，操作区自动下移到名称下方并允许按钮换行。
        /// </summary>
        private sealed class ProjectRowLayoutPanel : Panel
        {
            public double IconGap { get; set; } = 12;
            public double ActionGap { get; set; } = 16;
            public double StackedGap { get; set; } = 8;
            public double MinTextWidth { get; set; } = 220;

            private double mActionsNaturalWidth;

            protected override Size MeasureOverride(Size availableSize)
            {
                if (InternalChildren.Count < 3)
                    return MeasureFallback(availableSize);

                UIElement icon = InternalChildren[0];
                UIElement text = InternalChildren[1];
                UIElement actions = InternalChildren[2];

                icon.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                actions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

                double iconWidth = icon.DesiredSize.Width;
                double actionsNaturalWidth = actions.DesiredSize.Width;
                mActionsNaturalWidth = actionsNaturalWidth;
                bool finiteWidth = IsFinite(availableSize.Width);
                double horizontalTextWidth = finiteWidth
                    ? availableSize.Width - iconWidth - IconGap - ActionGap - actionsNaturalWidth
                    : double.PositiveInfinity;
                bool stacked = finiteWidth && horizontalTextWidth < MinTextWidth;

                if (stacked)
                {
                    double contentWidth = Math.Max(0, availableSize.Width - iconWidth - IconGap);
                    text.Measure(new Size(contentWidth, double.PositiveInfinity));
                    actions.Measure(new Size(contentWidth, double.PositiveInfinity));
                    double topHeight = Math.Max(icon.DesiredSize.Height, text.DesiredSize.Height);
                    return new Size(availableSize.Width, topHeight + StackedGap + actions.DesiredSize.Height);
                }

                text.Measure(new Size(finiteWidth ? Math.Max(0, horizontalTextWidth) : double.PositiveInfinity, double.PositiveInfinity));
                double height = Math.Max(icon.DesiredSize.Height, Math.Max(text.DesiredSize.Height, actions.DesiredSize.Height));
                double width = finiteWidth
                    ? availableSize.Width
                    : iconWidth + IconGap + Math.Max(text.DesiredSize.Width, MinTextWidth) + ActionGap + actionsNaturalWidth;
                return new Size(width, height);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                if (InternalChildren.Count < 3)
                    return ArrangeFallback(finalSize);

                UIElement icon = InternalChildren[0];
                UIElement text = InternalChildren[1];
                UIElement actions = InternalChildren[2];

                double iconWidth = icon.DesiredSize.Width;
                double iconHeight = icon.DesiredSize.Height;
                double contentX = iconWidth + IconGap;
                double availableTextWidth = finalSize.Width - contentX - ActionGap - mActionsNaturalWidth;
                bool stacked = availableTextWidth < MinTextWidth;

                if (stacked)
                {
                    double contentWidth = Math.Max(0, finalSize.Width - contentX);
                    double topHeight = Math.Max(iconHeight, text.DesiredSize.Height);
                    icon.Arrange(new Rect(0, Math.Max(0, (topHeight - iconHeight) / 2), iconWidth, iconHeight));
                    text.Arrange(new Rect(contentX, 0, contentWidth, text.DesiredSize.Height));
                    actions.Arrange(new Rect(contentX, topHeight + StackedGap, contentWidth, actions.DesiredSize.Height));
                    return finalSize;
                }

                double actionsWidth = Math.Min(mActionsNaturalWidth, Math.Max(0, finalSize.Width - contentX));
                double actionsX = Math.Max(contentX, finalSize.Width - actionsWidth);
                double textWidth = Math.Max(0, actionsX - ActionGap - contentX);
                double contentHeight = Math.Max(iconHeight, Math.Max(text.DesiredSize.Height, actions.DesiredSize.Height));
                icon.Arrange(new Rect(0, Math.Max(0, (contentHeight - iconHeight) / 2), iconWidth, iconHeight));
                text.Arrange(new Rect(contentX, 0, textWidth, text.DesiredSize.Height));
                actions.Arrange(new Rect(
                    actionsX,
                    Math.Max(0, (contentHeight - actions.DesiredSize.Height) / 2),
                    actionsWidth,
                    actions.DesiredSize.Height));
                return finalSize;
            }

            private Size MeasureFallback(Size availableSize)
            {
                double width = 0;
                double height = 0;
                foreach (UIElement child in InternalChildren)
                {
                    child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    width += child.DesiredSize.Width;
                    height = Math.Max(height, child.DesiredSize.Height);
                }
                return new Size(
                    IsFinite(availableSize.Width) ? availableSize.Width : width,
                    height);
            }

            private Size ArrangeFallback(Size finalSize)
            {
                double x = 0;
                foreach (UIElement child in InternalChildren)
                {
                    Size desired = child.DesiredSize;
                    child.Arrange(new Rect(x, 0, desired.Width, desired.Height));
                    x += desired.Width;
                }
                return finalSize;
            }

            private static bool IsFinite(double value)
            {
                return !double.IsInfinity(value) && !double.IsNaN(value);
            }
        }

        private static void AttachRowFeedback(Border row, bool isActive)
        {
            void ApplyBase()
            {
                if (isActive)
                {
                    row.SetResourceReference(Border.BackgroundProperty, "ShellAccentSoftBrush");
                    row.SetResourceReference(Border.BorderBrushProperty, "ShellAccentBrush");
                }
                else
                {
                    row.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
                    row.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
                }
            }

            void ApplyHover()
            {
                if (isActive)
                    return;
                row.SetResourceReference(Border.BackgroundProperty, "ShellHoverBrush");
                row.SetResourceReference(Border.BorderBrushProperty, "ShellLineStrongBrush");
            }

            ApplyBase();
            row.MouseEnter += (_, _) => ApplyHover();
            row.MouseLeave += (_, _) => ApplyBase();
            row.PreviewMouseDown += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && !isActive && row.IsEnabled)
                {
                    row.SetResourceReference(Border.BackgroundProperty, "ShellPressedBrush");
                    row.SetResourceReference(Border.BorderBrushProperty, "ShellAccentBrush");
                }
            };
            row.PreviewMouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Left)
                    return;
                if (row.IsMouseOver)
                    ApplyHover();
                else
                    ApplyBase();
            };
        }

        private void OnOpenProject(Guid id)
        {
            if (id == mActiveProjectId)
            {
                Close();
                return;
            }

            if (!TrySaveCurrentProjectOrReport())
                return;

            bool ok;
            string error = string.Empty;
            try
            {
                ok = mOwner.TrySwitchProject(id, out error);
            }
            catch (Exception ex)
            {
                ok = false;
                error = ex.Message;
            }

            RefreshFromHost();
            if (!ok)
            {
                ShowStatus(FormatHostError(error, "切换工程失败。"), true);
                return;
            }

            Close();
        }

        private void OnExportProject(Guid id)
        {
            ShellProjectRecord? record = mProjects.FirstOrDefault(p => p.Id == id);
            if (record == null)
            {
                RefreshFromHost();
                record = mProjects.FirstOrDefault(p => p.Id == id);
                if (record == null)
                {
                    ShowStatus("未找到要导出的工程，工程列表可能已变化。", true);
                    return;
                }
            }

            string sourceName = record.Name;
            if (string.IsNullOrWhiteSpace(sourceName))
                sourceName = string.IsNullOrWhiteSpace(mActiveProjectName) ? "工程" : mActiveProjectName;

            var dialog = new SaveFileDialog
            {
                Title = "导出工程",
                Filter = "原生工程 JSON (*.json)|*.json",
                DefaultExt = ".json",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = MakeSafeFileName(sourceName) + ".json",
                RestoreDirectory = true
            };
            if (dialog.ShowDialog(this) != true)
                return;

            bool ok;
            string error = string.Empty;
            try
            {
                ok = mOwner.TryExportProject(id, dialog.FileName, out error);
            }
            catch (Exception ex)
            {
                ok = false;
                error = ex.Message;
            }

            RefreshFromHost();
            if (!ok)
            {
                ShowStatus(FormatHostError(error, "导出工程失败。"), true);
                return;
            }

            ShowStatus("已导出工程 JSON。", false);
        }

        private void ExportLibraryRecovery()
        {
            var dialog = new SaveFileDialog
            {
                Title = "导出工程库恢复文件",
                Filter = "工程库恢复文件 (*.json)|*.json",
                DefaultExt = ".json",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = "project-library-recovery.json",
                RestoreDirectory = true
            };
            if (dialog.ShowDialog(this) != true)
                return;

            bool ok;
            string error = string.Empty;
            try
            {
                ok = mOwner.TryExportLibraryRecovery(dialog.FileName, out error);
            }
            catch (Exception ex)
            {
                ok = false;
                error = ex.Message;
            }

            RefreshFromHost();
            if (!ok)
            {
                ShowStatus(FormatHostError(error, "导出工程库恢复文件失败。"), true);
                return;
            }

            ShowStatus("已导出工程库恢复文件。", false);
        }

        private bool TrySaveCurrentProjectOrReport()
        {
            bool ok;
            string error = string.Empty;
            try
            {
                ok = mOwner.TrySaveCurrentProject(out error);
            }
            catch (Exception ex)
            {
                ok = false;
                error = ex.Message;
            }

            RefreshFromHost();
            if (!ok)
            {
                ShowStatus(FormatHostError(error, "保存当前工程失败，未执行后续操作。"), true);
                return false;
            }
            return true;
        }

        private void BeginNewProject()
        {
            if (mViewMode != ViewMode.Manager)
            {
                mImportEntries.Clear();
                mImportRowsPanel.Children.Clear();
                SetViewMode(ViewMode.Manager);
                RefreshFromHost();
            }

            mEditMode = EditMode.New;
            mEditProjectId = null;
            mEditTitleText.Text = "新建工程";
            mEditNameBox.Text = "未命名工程";
            mEditNoteText.Text = "使用原程序初始参数创建，请核对工况后计算。";
            mEditNoteText.Visibility = Visibility.Visible;
            mEditConfirmButton.Content = "创建并打开";
            ShowEditError(string.Empty);
            ShowStatus(string.Empty, false);
            mEditScroll.Visibility = Visibility.Visible;
            mListScroll.Visibility = Visibility.Collapsed;
            FocusEditNameBox(selectAll: true);
        }

        private void BeginRename(Guid id)
        {
            if (id == Guid.Empty)
            {
                ShowStatus("未找到要重命名的工程。", true);
                return;
            }

            if (mViewMode != ViewMode.Manager)
            {
                mImportEntries.Clear();
                mImportRowsPanel.Children.Clear();
                SetViewMode(ViewMode.Manager);
            }

            if (!RefreshFromHost())
                return;

            ShellProjectRecord? record = mProjects.FirstOrDefault(p => p.Id == id);
            if (record == null)
            {
                ShowStatus("未找到要重命名的工程，工程列表可能已变化。", true);
                return;
            }

            mEditMode = EditMode.Rename;
            mEditProjectId = id;
            mEditTitleText.Text = "重命名工程";
            mEditNameBox.Text = record.Name;
            mEditNoteText.Visibility = Visibility.Collapsed;
            mEditConfirmButton.Content = "保存名称";
            ShowEditError(string.Empty);
            ShowStatus(string.Empty, false);
            mEditScroll.Visibility = Visibility.Visible;
            mListScroll.Visibility = Visibility.Collapsed;
            FocusEditNameBox(selectAll: true);
        }

        private void SubmitEdit()
        {
            if (mEditMode == EditMode.None)
                return;

            string rawName = mEditNameBox.Text ?? string.Empty;
            string normalizedName;
            try
            {
                normalizedName = ShellProjectLibraryStore.ValidateName(rawName);
            }
            catch (ArgumentException ex)
            {
                ShowEditError(ex.Message);
                return;
            }

            if (mEditMode == EditMode.New)
            {
                if (!TrySaveCurrentProjectOrReport())
                    return;

                bool ok;
                string error = string.Empty;
                try
                {
                    ok = mOwner.TryCreateProject(normalizedName, out error);
                }
                catch (Exception ex)
                {
                    ok = false;
                    error = ex.Message;
                }

                RefreshFromHost();
                if (!ok)
                {
                    string message = FormatHostError(error, "创建工程失败。");
                    ShowEditError(message);
                    ShowStatus(message, true);
                    return;
                }

                ExitEditMode();
                Close();
                return;
            }

            if (mEditMode == EditMode.Rename)
            {
                Guid? targetId = mEditProjectId;
                if (!targetId.HasValue || targetId.Value == Guid.Empty)
                {
                    const string missing = "未找到要重命名的工程。";
                    ShowEditError(missing);
                    ShowStatus(missing, true);
                    return;
                }

                if (!TrySaveCurrentProjectOrReport())
                    return;

                bool ok;
                string error = string.Empty;
                try
                {
                    ok = mOwner.TryRenameProject(targetId.Value, normalizedName, out error);
                }
                catch (Exception ex)
                {
                    ok = false;
                    error = ex.Message;
                }

                RefreshFromHost();
                if (!ok)
                {
                    string message = FormatHostError(error, "重命名工程失败。");
                    ShowEditError(message);
                    ShowStatus(message, true);
                    return;
                }

                ExitEditMode();
                ShowStatus("已保存工程名称。", false);
            }
        }

        private void CancelEdit()
        {
            if (mEditMode == EditMode.None)
                return;
            ExitEditMode();
            ShowStatus(string.Empty, false);
        }

        private void ExitEditMode()
        {
            mEditMode = EditMode.None;
            mEditProjectId = null;
            mEditErrorText.Text = string.Empty;
            mEditErrorText.Visibility = Visibility.Collapsed;
            mEditScroll.Visibility = Visibility.Collapsed;
            mListScroll.Visibility = Visibility.Visible;
        }

        private void FocusEditNameBox(bool selectAll)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsLoaded || mEditMode == EditMode.None)
                    return;
                mEditNameBox.Focus();
                if (selectAll)
                    mEditNameBox.SelectAll();
                else
                {
                    mEditNameBox.CaretIndex = mEditNameBox.Text.Length;
                    mEditNameBox.SelectionLength = 0;
                }
            }), DispatcherPriority.Input);
        }

        private void BeginImportFromDialog()
        {
            List<ImportEntry>? entries = PickAndPrecheckImportFiles(this);
            if (entries == null || entries.Count == 0)
                return;

            if (mEditMode != EditMode.None)
                CancelEdit();

            LoadImportEntries(entries, closeOnCancel: false);
        }

        private void LoadImportEntries(List<ImportEntry> entries, bool closeOnCancel)
        {
            ExitEditMode();
            mImportEntries.Clear();
            mImportEntries.AddRange(entries);
            mImportCloseOnCancel = closeOnCancel;
            mImportRowsPanel.Children.Clear();
            SetStatus(string.Empty, false);
            SetImportStatus(string.Empty, false);
            SetViewMode(ViewMode.Import);

            if (IsLoaded)
            {
                RefreshFromHost();
                ApplyPreviewNames();
                BuildImportRows();
            }
        }

        private void ApplyPreviewNames()
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ShellProjectRecord record in mProjects)
            {
                if (string.IsNullOrWhiteSpace(record.Name))
                    continue;
                string existing = record.Name.Trim();
                if (existing.Length > 0)
                    used.Add(existing);
            }

            foreach (ImportEntry entry in mImportEntries)
            {
                if (!string.IsNullOrEmpty(entry.Error))
                    continue;

                string baseName = string.IsNullOrWhiteSpace(entry.BaseName) ? entry.FileName : entry.BaseName;
                try
                {
                    entry.PreviewName = ShellProjectLibraryStore.UniqueName(baseName, used);
                }
                catch (ArgumentException)
                {
                    try
                    {
                        entry.PreviewName = ShellProjectLibraryStore.UniqueName("未命名工程", used);
                    }
                    catch (ArgumentException)
                    {
                        entry.PreviewName = "未命名工程";
                    }
                }
                used.Add(entry.PreviewName);
            }
        }

        private void BuildImportRows()
        {
            mImportRowsPanel.Children.Clear();
            int validCount = 0;
            int errorCount = 0;

            foreach (ImportEntry entry in mImportEntries)
            {
                if (!string.IsNullOrEmpty(entry.Error))
                {
                    errorCount++;
                    mImportRowsPanel.Children.Add(CreateImportErrorRow(entry));
                }
                else
                {
                    validCount++;
                    mImportRowsPanel.Children.Add(CreateImportValidRow(entry));
                }
            }

            if (mImportEntries.Count == 0)
            {
                var empty = CreateText("未选择文件。", "ShellAuxFontSize", "ShellMutedBrush");
                empty.Margin = new Thickness(8);
                mImportRowsPanel.Children.Add(empty);
            }

            mImportSummaryText.Text =
                validCount.ToString(CultureInfo.InvariantCulture) + " 个文件可导入，" +
                errorCount.ToString(CultureInfo.InvariantCulture) + " 个文件有错误且不会导入。";
            mImportConfirmButton.IsEnabled = validCount > 0;
            mImportConfirmButton.Content = validCount > 0
                ? "导入 " + validCount.ToString(CultureInfo.InvariantCulture) + " 个有效工程"
                : "导入全部有效工程";
            UpdateHeaderCount();
        }

        private Border CreateImportValidRow(ImportEntry entry)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10),
                SnapsToDevicePixels = true
            };
            row.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            row.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");

            var stack = new StackPanel { Orientation = Orientation.Vertical };
            var fileText = CreateText("文件：" + entry.FileName, "ShellAuxFontSize", "ShellMutedBrush");
            fileText.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(fileText);

            var nameBox = new TextBox
            {
                MaxLength = MaxNameLength,
                AcceptsReturn = false,
                Text = entry.PreviewName ?? string.Empty,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            nameBox.SetResourceReference(FrameworkElement.StyleProperty, "ShellAssistantTextBoxStyle");
            entry.NameBox = nameBox;

            var rowError = CreateText(string.Empty, "ShellAuxFontSize", "ShellExitTextHoverBrush");
            rowError.Margin = new Thickness(0, 6, 0, 0);
            rowError.Visibility = Visibility.Collapsed;
            entry.RowErrorText = rowError;
            entry.RowError = string.Empty;

            nameBox.TextChanged += (_, _) =>
            {
                if (entry.RowErrorText != null && entry.RowErrorText.Visibility == Visibility.Visible)
                {
                    entry.RowError = string.Empty;
                    entry.RowErrorText.Text = string.Empty;
                    entry.RowErrorText.Visibility = Visibility.Collapsed;
                }
            };

            stack.Children.Add(nameBox);
            if (!string.IsNullOrWhiteSpace(entry.Warnings))
            {
                var warningText = CreateText("提示：" + entry.Warnings, "ShellAuxFontSize", "ShellMutedBrush");
                warningText.Margin = new Thickness(0, 6, 0, 0);
                stack.Children.Add(warningText);
            }
            stack.Children.Add(rowError);

            row.Child = stack;
            return row;
        }

        private Border CreateImportErrorRow(ImportEntry entry)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10),
                SnapsToDevicePixels = true
            };
            row.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            row.SetResourceReference(Border.BorderBrushProperty, "ShellExitTextHoverBrush");

            var stack = new StackPanel { Orientation = Orientation.Vertical };
            var fileText = CreateText("文件：" + entry.FileName, "ShellAuxFontSize", "ShellInkBrush");
            fileText.FontWeight = FontWeights.SemiBold;
            stack.Children.Add(fileText);

            var errorText = CreateText(
                string.IsNullOrWhiteSpace(entry.Error) ? "文件格式不受支持，无法导入。" : entry.Error!,
                "ShellAuxFontSize",
                "ShellExitTextHoverBrush");
            errorText.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(errorText);

            row.Child = stack;
            return row;
        }

        private void ConfirmImport()
        {
            if (mViewMode != ViewMode.Import)
                return;

            List<ImportEntry> validEntries = mImportEntries
                .Where(entry => string.IsNullOrEmpty(entry.Error))
                .ToList();
            if (validEntries.Count == 0)
            {
                SetImportStatus("没有可导入的有效工程。", true);
                return;
            }

            if (!RefreshFromHost())
                return;

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ShellProjectRecord record in mProjects)
            {
                if (string.IsNullOrWhiteSpace(record.Name))
                    continue;
                string existing = record.Name.Trim();
                if (existing.Length > 0)
                    used.Add(existing);
            }

            var planned = new List<(ImportEntry Entry, string FinalName)>();
            bool hasError = false;
            ImportEntry? firstErrorEntry = null;

            foreach (ImportEntry entry in validEntries)
            {
                SetRowError(entry, string.Empty);
                string rawName = entry.NameBox != null ? entry.NameBox.Text : entry.PreviewName;
                string normalized;
                try
                {
                    normalized = ShellProjectLibraryStore.ValidateName(rawName ?? string.Empty);
                }
                catch (ArgumentException ex)
                {
                    SetRowError(entry, ex.Message);
                    hasError = true;
                    firstErrorEntry ??= entry;
                    continue;
                }

                string uniqueName;
                try
                {
                    uniqueName = ShellProjectLibraryStore.UniqueName(normalized, used);
                }
                catch (ArgumentException ex)
                {
                    SetRowError(entry, ex.Message);
                    hasError = true;
                    firstErrorEntry ??= entry;
                    continue;
                }

                used.Add(uniqueName);
                planned.Add((entry, uniqueName));
            }

            if (hasError || planned.Count != validEntries.Count)
            {
                SetImportStatus("请修正标出的工程名称后再导入。", true);
                if (firstErrorEntry?.NameBox != null)
                {
                    firstErrorEntry.NameBox.Focus();
                    firstErrorEntry.NameBox.SelectAll();
                }
                return;
            }

            var items = new List<(string Name, string NativeJson)>(planned.Count);
            foreach ((ImportEntry entry, string finalName) in planned)
                items.Add((finalName, entry.Json));

            if (!TrySaveCurrentProjectOrReport())
                return;

            bool ok;
            string error = string.Empty;
            try
            {
                ok = mOwner.TryImportProjects(items, out error);
            }
            catch (Exception ex)
            {
                ok = false;
                error = ex.Message;
            }

            RefreshFromHost();
            if (!ok)
            {
                SetImportStatus(FormatHostError(error, "导入工程失败，工程库未被修改。"), true);
                return;
            }

            Close();
        }

        private void CancelImport()
        {
            if (mViewMode != ViewMode.Import)
                return;

            mImportEntries.Clear();
            mImportRowsPanel.Children.Clear();
            SetImportStatus(string.Empty, false);

            if (mImportCloseOnCancel)
            {
                Close();
                return;
            }

            SetViewMode(ViewMode.Manager);
            SetStatus(string.Empty, false);
            RefreshFromHost();
        }

        private void SetRowError(ImportEntry entry, string message)
        {
            string text = message ?? string.Empty;
            entry.RowError = text;
            if (entry.RowErrorText == null)
                return;
            entry.RowErrorText.Text = text;
            entry.RowErrorText.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SetViewMode(ViewMode mode)
        {
            mViewMode = mode;
            bool manager = mode == ViewMode.Manager;
            mManagerRoot.Visibility = manager ? Visibility.Visible : Visibility.Collapsed;
            mImportRoot.Visibility = manager ? Visibility.Collapsed : Visibility.Visible;
            Title = manager ? "工程管理" : "导入工程";
            mTitleText.Text = manager ? "工程管理" : "导入工程";
            UpdateHeaderCount();
        }

        private void ShowEditError(string message)
        {
            string text = (message ?? string.Empty).Trim();
            mEditErrorText.Text = text;
            mEditErrorText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowStatus(string message, bool isError)
        {
            if (mViewMode == ViewMode.Import)
                SetImportStatus(message, isError);
            else
                SetStatus(message, isError);
        }

        private void SetStatus(string message, bool isError)
        {
            string text = (message ?? string.Empty).Trim();
            mStatusText.Text = text;
            mStatusText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (text.Length > 0)
                mStatusText.SetResourceReference(TextBlock.ForegroundProperty, isError ? "ShellExitTextHoverBrush" : "ShellAccentBrush");
        }

        private void SetImportStatus(string message, bool isError)
        {
            string text = (message ?? string.Empty).Trim();
            mImportStatusText.Text = text;
            mImportStatusText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (text.Length > 0)
                mImportStatusText.SetResourceReference(TextBlock.ForegroundProperty, isError ? "ShellExitTextHoverBrush" : "ShellAccentBrush");
        }

        private static List<ImportEntry>? PickAndPrecheckImportFiles(Window dialogOwner)
        {
            var dialog = new OpenFileDialog
            {
                Title = "导入工程",
                Filter = "原生工程 JSON (*.json)|*.json",
                Multiselect = true,
                CheckFileExists = true,
                CheckPathExists = true,
                RestoreDirectory = true
            };
            if (dialog.ShowDialog(dialogOwner) != true)
                return null;

            string[] paths = dialog.FileNames;
            if (paths == null || paths.Length == 0)
                return null;

            var entries = new List<ImportEntry>(paths.Length);
            long totalBytesRead = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                bool countLimitExceeded = i >= MaxImportFileCount;
                entries.Add(PrecheckImportFile(paths[i], ref totalBytesRead, countLimitExceeded));
            }
            return entries;
        }

        private static ImportEntry PrecheckImportFile(string? path, ref long totalBytesRead, bool countLimitExceeded)
        {
            string fileName = "(未知文件)";
            try
            {
                if (!string.IsNullOrWhiteSpace(path))
                {
                    string candidate = IOPath.GetFileName(path);
                    if (!string.IsNullOrWhiteSpace(candidate))
                        fileName = candidate;
                }
            }
            catch
            {
                fileName = "(未知文件)";
            }

            var entry = new ImportEntry { FileName = fileName };
            try
            {
                if (countLimitExceeded)
                    throw new InvalidDataException(FileCountTooLargeMessage);
                if (string.IsNullOrWhiteSpace(path))
                    throw new InvalidDataException("文件路径无效。");

                string fullPath;
                try
                {
                    fullPath = IOPath.GetFullPath(path);
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    throw new InvalidDataException("文件路径无效。", ex);
                }

                string extension = IOPath.GetExtension(fullPath).ToLowerInvariant();
                if (extension != ".json")
                {
                    if (extension == ".pdf")
                        throw new NotSupportedException(PdfNotSupportedMessage);
                    if (extension == ".html" || extension == ".htm")
                        throw new NotSupportedException(HtmlNotSupportedMessage);
                    throw new NotSupportedException("仅支持原生工程 JSON（.json）文件；不支持该文件格式。");
                }

                byte[] bytes;
                using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length > MaxImportFileBytes)
                        throw new InvalidDataException(FileTooLargeMessage);
                    if (stream.Length == 0)
                        throw new InvalidDataException("文件为空。");
                    if (totalBytesRead + stream.Length > MaxImportTotalBytes)
                        throw new InvalidDataException(BatchTotalTooLargeMessage);
                    bytes = ReadLimitedBytes(stream, MaxImportFileBytes);
                    totalBytesRead += bytes.Length;
                }

                if (IsPdfBytes(bytes))
                    throw new NotSupportedException(PdfNotSupportedMessage);

                string text = DecodeStrictText(bytes);
                if (LooksLikeHtml(text))
                    throw new NotSupportedException(HtmlNotSupportedMessage);

                string? unsupported = DetectUnsupportedJsonFormat(text);
                if (!string.IsNullOrEmpty(unsupported))
                    throw new NotSupportedException(unsupported);

                string fallbackName = IOPath.GetFileNameWithoutExtension(fileName);
                if (string.IsNullOrWhiteSpace(fallbackName))
                    fallbackName = "未命名工程";
                if (fallbackName.Length > MaxNameLength)
                    fallbackName = fallbackName.Substring(0, MaxNameLength);

                var parsed = ShellProjectDocumentCodec.Parse(text, fallbackName);
                if (parsed == null)
                    throw new InvalidDataException("解析结果为空。");
                string? parsedName = parsed.Name;
                string? parsedJson = parsed.Json;
                if (string.IsNullOrWhiteSpace(parsedJson))
                    throw new InvalidDataException("原生工程内容为空。");

                string name = string.IsNullOrWhiteSpace(parsedName) ? fallbackName : parsedName!.Trim();
                if (string.IsNullOrWhiteSpace(name))
                    name = "未命名工程";

                string validatedName;
                try
                {
                    validatedName = ShellProjectLibraryStore.ValidateName(name);
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidDataException("工程名称无效：" + ex.Message, ex);
                }

                entry.BaseName = validatedName;
                entry.PreviewName = validatedName;
                entry.Json = parsedJson!;
                entry.Warnings = FormatWarnings(parsed.Warnings);
            }
            catch (Exception ex)
            {
                entry.Error = DescribeImportError(ex);
                entry.BaseName = string.Empty;
                entry.PreviewName = string.Empty;
                entry.Json = string.Empty;
                entry.Warnings = string.Empty;
            }
            return entry;
        }

        private static byte[] ReadLimitedBytes(Stream stream, int maxBytes)
        {
            using var memory = new MemoryStream();
            byte[] buffer = new byte[8192];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (memory.Length + read > maxBytes)
                    throw new InvalidDataException(FileTooLargeMessage);
                memory.Write(buffer, 0, read);
            }
            return memory.ToArray();
        }

        private static bool IsPdfBytes(byte[] bytes)
        {
            int limit = Math.Min(bytes.Length - 4, 1024);
            for (int i = 0; i < limit; i++)
            {
                if (bytes[i] == (byte)'%' &&
                    bytes[i + 1] == (byte)'P' &&
                    bytes[i + 2] == (byte)'D' &&
                    bytes[i + 3] == (byte)'F' &&
                    bytes[i + 4] == (byte)'-')
                    return true;
            }
            return false;
        }

        private static string DecodeStrictText(byte[] bytes)
        {
            using var memory = new MemoryStream(bytes, writable: false);
            using var reader = new StreamReader(
                memory,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        private static bool LooksLikeHtml(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            string trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            if (trimmed.Length == 0)
                return false;

            if (trimmed.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("<head", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("<body", StringComparison.OrdinalIgnoreCase))
                return true;

            int probeLength = Math.Min(trimmed.Length, 512);
            return trimmed.IndexOf("<html", 0, probeLength, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string? DetectUnsupportedJsonFormat(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text, new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 256
                });
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return null;

                bool hasNativePayload =
                    root.TryGetProperty("ShaftData", out _) ||
                    root.TryGetProperty("PageDictData", out _) ||
                    root.TryGetProperty("RVStudioProject", out _);
                if (hasNativePayload)
                    return null;

                if (text.IndexOf("rv-studio-project", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WebJsonNotSupportedMessage;

                if (root.TryGetProperty("format", out JsonElement formatElement) &&
                    formatElement.ValueKind == JsonValueKind.String)
                {
                    string? format = formatElement.GetString();
                    if (!string.IsNullOrEmpty(format))
                    {
                        if (format.StartsWith("rv-wpf-project-library", StringComparison.OrdinalIgnoreCase))
                            return "检测到工程库文件，不是单个工程 JSON；请改用单个工程导出文件。";
                        if (format.StartsWith("rv-studio", StringComparison.OrdinalIgnoreCase))
                            return WebJsonNotSupportedMessage;
                    }
                }

                if (root.TryGetProperty("projects", out JsonElement projectsElement) &&
                    projectsElement.ValueKind == JsonValueKind.Array)
                    return "检测到工程库文件，不是单个工程 JSON；请改用单个工程导出文件。";

                if (root.TryGetProperty("data", out _) ||
                    root.TryGetProperty("values", out _) ||
                    root.TryGetProperty("updated", out _))
                    return "该 JSON 不是原 WPF 工程格式（可能是网页版工程）；当前尚未适配，无法导入。";
            }
            catch (JsonException)
            {
            }
            return null;
        }

        private static string FormatWarnings(object? warnings)
        {
            if (warnings == null)
                return string.Empty;
            if (warnings is string single)
                return single.Trim();
            if (warnings is System.Collections.IEnumerable enumerable)
            {
                var parts = new List<string>();
                foreach (object? item in enumerable)
                {
                    if (item == null)
                        continue;
                    string text = item.ToString() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(text))
                        parts.Add(text.Trim());
                }
                return string.Join("；", parts);
            }
            return (warnings.ToString() ?? string.Empty).Trim();
        }

        private static string DescribeImportError(Exception exception)
        {
            string message = (exception.Message ?? string.Empty).Trim();
            if (exception is NotSupportedException)
                return message.Length > 0 ? message : "不支持该文件格式。";
            if (exception is DecoderFallbackException)
                return "文件不是有效的 UTF-8 文本，无法作为原生工程 JSON 读取。";
            if (exception is JsonException)
                return message.Length > 0 ? "JSON 校验失败：" + message : "文件不是有效的 JSON。";
            if (exception is InvalidDataException)
                return message.Length > 0 ? message : "文件不是有效的原生工程 JSON。";
            if (exception is FileNotFoundException || exception is DirectoryNotFoundException)
                return "文件不存在或已被移动，无法读取。";
            if (exception is UnauthorizedAccessException)
                return "没有权限读取该文件。";
            if (exception is IOException)
                return message.Length > 0 ? "读取文件失败：" + message : "读取文件失败。";
            if (exception is ArgumentException)
                return message.Length > 0 ? message : "文件参数无效。";
            return message.Length > 0 ? message : "文件预检失败。";
        }

        private static string FormatHostError(string? error, string fallback)
        {
            string text = (error ?? string.Empty).Trim();
            return text.Length > 0 ? text : fallback;
        }

        private static string FormatUpdatedTime(DateTime updatedUtc)
        {
            DateTime local;
            if (updatedUtc == default)
                return "更新时间：未知";
            if (updatedUtc.Kind == DateTimeKind.Utc)
                local = updatedUtc.ToLocalTime();
            else if (updatedUtc.Kind == DateTimeKind.Local)
                local = updatedUtc;
            else
                local = DateTime.SpecifyKind(updatedUtc, DateTimeKind.Utc).ToLocalTime();
            return "更新时间：" + local.ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
        }

        private static string MakeSafeFileName(string? name)
        {
            string source = string.IsNullOrWhiteSpace(name) ? "工程" : name.Trim();
            char[] invalid = IOPath.GetInvalidFileNameChars();
            var builder = new StringBuilder(source.Length);
            foreach (char ch in source)
            {
                if (char.IsControl(ch) ||
                    ch == '\\' || ch == '/' || ch == ':' || ch == '*' || ch == '?' ||
                    ch == '"' || ch == '<' || ch == '>' || ch == '|' ||
                    Array.IndexOf(invalid, ch) >= 0)
                    builder.Append('-');
                else
                    builder.Append(ch);
            }

            string safe = builder.ToString().Trim().TrimEnd('.', ' ');
            if (safe.Length == 0)
                safe = "工程";

            string upper = safe.ToUpperInvariant();
            bool reserved =
                upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" ||
                (upper.Length == 4 &&
                 (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)) &&
                 char.IsDigit(upper[3]));
            if (reserved)
                safe = "_" + safe;

            if (safe.Length > 100)
                safe = safe.Substring(0, 100).TrimEnd('.', ' ');
            if (safe.Length == 0)
                safe = "工程";
            return safe;
        }

        private static TextBlock CreateText(string text, string fontSizeKey, string foregroundKey, bool wrap = true)
        {
            var block = new TextBlock
            {
                Text = text,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
            };
            block.SetResourceReference(TextBlock.FontSizeProperty, fontSizeKey);
            block.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
            return block;
        }

        private static Button CreateButton(string text, string styleKey, RoutedEventHandler click)
        {
            var button = new Button
            {
                Content = text,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
            button.Click += click;
            return button;
        }

        private static void ApplyScrollBarStyle(ScrollViewer scrollViewer)
        {
            if (Application.Current?.TryFindResource("ShellWorkspaceScrollBarStyle") is Style style)
                scrollViewer.Resources[typeof(ScrollBar)] = style;
        }
    }
}
