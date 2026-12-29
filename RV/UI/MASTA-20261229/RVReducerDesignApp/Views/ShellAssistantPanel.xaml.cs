using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace RVReducerDesignApp.Views
{
    public enum ShellAssistantPage
    {
        Ai,
        ParameterHelp
    }

    /// <summary>参数说明列表项：一行呈现真实标签、归属/分类、当前值与单位。</summary>
    public sealed class ShellParameterHelpItem : INotifyPropertyChanged
    {
        public ShellParameterHelpItem(ShellParameterEntry entry)
        {
            Entry = entry;
            Label = string.IsNullOrWhiteSpace(entry.Label) ? "未命名参数" : entry.Label;
            string owner = string.IsNullOrWhiteSpace(entry.OwnerDisplayName)
                ? (string.IsNullOrWhiteSpace(entry.ObjectDisplayName) ? "未标注归属" : entry.ObjectDisplayName)
                : entry.OwnerDisplayName;
            string category = string.IsNullOrWhiteSpace(entry.Category) ? "未分类" : entry.Category;
            ScopeLine = "归属：" + owner + " · 分类：" + category;
            ValueLine = BuildValueLine(entry);
        }

        public ShellParameterEntry Entry { get; }
        public string Label { get; }
        public string ScopeLine { get; }
        public string ValueLine { get; private set; }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>不重建列表项，仅通知当前值文本变化，保留焦点、滚动与选中。</summary>
        internal void RefreshValueLine()
        {
            string next = BuildValueLine(Entry);
            if (string.Equals(ValueLine, next, StringComparison.Ordinal))
                return;
            ValueLine = next;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueLine)));
        }

        private static string BuildValueLine(ShellParameterEntry entry)
        {
            string value = string.IsNullOrWhiteSpace(entry.ValueText) ? "（空）" : entry.ValueText;
            string unit = string.IsNullOrWhiteSpace(entry.Unit)
                ? string.Empty
                : " " + ShellUnitDisplay.FormatCurrent(entry.Unit);
            return "当前值：" + value + unit;
        }
    }

    /// <summary>
    /// 右侧“设计辅助”面板 UI：AI 对话与参数说明两页共用同一宿主。
    /// 本类只做显示与选择/定位请求转发，不调用 AI 服务、不读写工程数据。
    /// </summary>
    public partial class ShellAssistantPanel : UserControl
    {
        private readonly List<ShellParameterHelpItem> mParameterItems = new();
        private readonly Dictionary<FrameworkElement, ShellParameterHelpItem> mItemsByControl =
            new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<FrameworkElement> mSubscribedControls =
            new(ReferenceEqualityComparer.Instance);
        private ShellAssistantPage mCurrentPage = ShellAssistantPage.Ai;
        private CTANBasicContentPageObj? mCurrentObject;
        private string mCurrentObjectDisplayName = string.Empty;
        private IReadOnlyList<ShellParameterEntry> mEntries = Array.Empty<ShellParameterEntry>();
        private ShellParameterEntry? mSelectedEntry;
        private bool mUpdatingParameterList;
        private bool mListeningUnitDisplay;

        public event Action<ShellAssistantPage>? PageChanged;
        public event Action<ShellParameterEntry>? LocateParameterRequested;
        public event Action? CloseRequested;

        public ShellAssistantPanel()
        {
            InitializeComponent();
            Loaded += ShellAssistantPanel_Loaded;
            IsVisibleChanged += ShellAssistantPanel_IsVisibleChanged;
            Unloaded += ShellAssistantPanel_Unloaded;
            SetPage(ShellAssistantPage.Ai);
        }

        public ShellAssistantPage CurrentPage => mCurrentPage;

        public ShellParameterEntry? SelectedParameter => mSelectedEntry;

        /// <summary>由 MainWindow 注入原 mAIChatPanel 单实例，本面板不创建第二个聊天控件。</summary>
        public AIChatPanel? AiPanel
        {
            get => AiContentHost.Content as AIChatPanel;
            set => AiContentHost.Content = value;
        }

        public void SetPage(ShellAssistantPage page)
        {
            mCurrentPage = page;
            bool ai = page == ShellAssistantPage.Ai;
            if (AiTabButton != null)
                AiTabButton.IsChecked = ai;
            if (HelpTabButton != null)
                HelpTabButton.IsChecked = !ai;
            if (AiPage != null)
                AiPage.Visibility = ai ? Visibility.Visible : Visibility.Collapsed;
            if (HelpScrollViewer != null)
                HelpScrollViewer.Visibility = ai ? Visibility.Collapsed : Visibility.Visible;
            if (SubtitleText != null)
                SubtitleText.Text = ai ? "AI 对话" : "参数说明 · 跟随当前选择";
            if (ai)
                DetachAllInputHandlers();
            PageChanged?.Invoke(page);
            if (!ai)
                SyncControlSubscriptions();
        }

        public void UpdateContext(string? objectName, string? moduleTitle)
        {
            if (ContextObjectText != null)
                ContextObjectText.Text = string.IsNullOrWhiteSpace(objectName) ? "未选择对象" : objectName;
            if (ContextModuleText != null)
            {
                ContextModuleText.Text = string.IsNullOrWhiteSpace(moduleTitle)
                    ? string.Empty
                    : "所属模块：" + moduleTitle;
            }
        }

        /// <summary>只更新当前工作对象图标 Path.Data，不改布局或其余属性。</summary>
        public void UpdateContextIcon(string? iconKey)
        {
            if (ContextObjectIcon == null || string.IsNullOrWhiteSpace(iconKey))
                return;
            if (TryFindResource(iconKey) is Geometry geometry)
                ContextObjectIcon.Data = geometry;
        }

        public void UpdateParameterHelp(
            CTANBasicContentPageObj? pageObject,
            string? objectName,
            string? moduleTitle,
            IReadOnlyList<ShellParameterEntry>? entries)
        {
            bool sameObject = pageObject != null && ReferenceEquals(pageObject, mCurrentObject);
            FrameworkElement? previousControl = sameObject ? mSelectedEntry?.Control : null;

            DetachAllInputHandlers();
            mCurrentObject = pageObject;
            mCurrentObjectDisplayName = string.IsNullOrWhiteSpace(objectName) ? "未选择对象" : objectName;
            mEntries = entries ?? Array.Empty<ShellParameterEntry>();

            if (HelpObjectNameText != null)
                HelpObjectNameText.Text = mCurrentObjectDisplayName;
            if (HelpObjectMetaText != null)
            {
                if (pageObject == null)
                {
                    HelpObjectMetaText.Text = "从左侧设计导航选择对象后显示参数。";
                }
                else
                {
                    string modulePart = string.IsNullOrWhiteSpace(moduleTitle)
                        ? string.Empty
                        : "所属模块：" + moduleTitle + " · ";
                    HelpObjectMetaText.Text = modulePart + mEntries.Count + " 项实际输入字段";
                }
            }

            mUpdatingParameterList = true;
            try
            {
                mParameterItems.Clear();
                mItemsByControl.Clear();
                foreach (ShellParameterEntry entry in mEntries)
                {
                    var item = new ShellParameterHelpItem(entry);
                    mParameterItems.Add(item);
                    if (entry.Control != null)
                        mItemsByControl[entry.Control] = item;
                }
                ParameterHelpList.ItemsSource = null;
                ParameterHelpList.ItemsSource = mParameterItems;

                bool hasEntries = mParameterItems.Count > 0;
                HelpEmptyText.Visibility = hasEntries ? Visibility.Collapsed : Visibility.Visible;
                ParameterHelpList.Visibility = hasEntries ? Visibility.Visible : Visibility.Collapsed;

                ShellParameterHelpItem? selectedItem = null;
                if (hasEntries && previousControl != null)
                {
                    selectedItem = mParameterItems.FirstOrDefault(
                        item => ReferenceEquals(item.Entry.Control, previousControl));
                }
                ParameterHelpList.SelectedItem = selectedItem;
            }
            finally
            {
                mUpdatingParameterList = false;
            }

            UpdateParameterDetail();
            SyncControlSubscriptions();
        }

        private bool IsHelpTrackingActive =>
            Visibility == Visibility.Visible
            && mCurrentPage == ShellAssistantPage.ParameterHelp
            && mCurrentObject != null
            && mItemsByControl.Count > 0;

        private void ShellAssistantPanel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsVisible)
                DetachAllInputHandlers();
            else
                SyncControlSubscriptions();
        }

        private void ShellAssistantPanel_Loaded(object sender, RoutedEventArgs e)
        {
            AttachUnitDisplayListener();
            RefreshUnitDisplay();
        }

        private void ShellAssistantPanel_Unloaded(object sender, RoutedEventArgs e)
        {
            DetachAllInputHandlers();
            DetachUnitDisplayListener();
        }

        private void AttachUnitDisplayListener()
        {
            if (mListeningUnitDisplay)
                return;
            ShellUnitDisplay.Instance.PropertyChanged += UnitDisplay_PropertyChanged;
            mListeningUnitDisplay = true;
        }

        private void DetachUnitDisplayListener()
        {
            if (!mListeningUnitDisplay)
                return;
            ShellUnitDisplay.Instance.PropertyChanged -= UnitDisplay_PropertyChanged;
            mListeningUnitDisplay = false;
        }

        private void UnitDisplay_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!string.IsNullOrEmpty(e.PropertyName)
                && !string.Equals(e.PropertyName, nameof(ShellUnitDisplay.Mode), StringComparison.Ordinal))
            {
                return;
            }
            if (Dispatcher.CheckAccess())
                RefreshUnitDisplay();
            else
                Dispatcher.BeginInvoke(new Action(RefreshUnitDisplay));
        }

        private void RefreshUnitDisplay()
        {
            foreach (ShellParameterHelpItem item in mParameterItems)
                item.RefreshValueLine();
            RefreshSelectedUnitText();
        }

        private void RefreshSelectedUnitText()
        {
            if (mSelectedEntry == null || ParameterUnitText == null)
                return;
            string unit = string.IsNullOrWhiteSpace(mSelectedEntry.Unit)
                ? "—"
                : ShellUnitDisplay.FormatCurrent(mSelectedEntry.Unit);
            ParameterUnitText.Text = "单位：" + unit;
        }

        /// <summary>
        /// 仅在参数说明页打开时挂接当前对象真实输入控件的既有输入事件；
        /// 用引用集合去重，对象切换/切页/关闭时只解除旧控件，避免重复注册与泄漏。
        /// 本类只读控件当前值用于显示，不触发计算、不写设置、不改任何绑定或模型数据。
        /// </summary>
        private void SyncControlSubscriptions()
        {
            if (!IsHelpTrackingActive)
            {
                DetachAllInputHandlers();
                return;
            }

            if (mSubscribedControls.Count > 0)
            {
                foreach (FrameworkElement stale in mSubscribedControls
                    .Where(control => !mItemsByControl.ContainsKey(control))
                    .ToList())
                {
                    DetachControl(stale);
                }
            }
            foreach (FrameworkElement control in mItemsByControl.Keys)
                AttachControl(control);
        }

        private void AttachControl(FrameworkElement control)
        {
            if (!mSubscribedControls.Add(control))
                return;
            if (control is TextBox textBox)
                textBox.TextChanged += HelpInput_TextChanged;
            else if (control is ComboBox comboBox)
                comboBox.SelectionChanged += HelpInput_SelectionChanged;
        }

        private void DetachControl(FrameworkElement control)
        {
            if (!mSubscribedControls.Remove(control))
                return;
            if (control is TextBox textBox)
                textBox.TextChanged -= HelpInput_TextChanged;
            else if (control is ComboBox comboBox)
                comboBox.SelectionChanged -= HelpInput_SelectionChanged;
        }

        private void DetachAllInputHandlers()
        {
            if (mSubscribedControls.Count == 0)
                return;
            foreach (FrameworkElement control in mSubscribedControls.ToList())
                DetachControl(control);
        }

        private void HelpInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is FrameworkElement control)
                RefreshValueFromControl(control);
        }

        private void HelpInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is FrameworkElement control)
                RefreshValueFromControl(control);
        }

        private void RefreshValueFromControl(FrameworkElement control)
        {
            if (!IsHelpTrackingActive)
                return;
            if (!mItemsByControl.TryGetValue(control, out ShellParameterHelpItem? item))
                return;
            ShellParameterEntry entry = item.Entry;
            string valueText = ShellParameterDiscovery.ReadControlValue(control);
            entry.ValueText = valueText;
            item.RefreshValueLine();
            if (mSelectedEntry != null && ReferenceEquals(mSelectedEntry, entry))
                UpdateParameterValueText(valueText);
        }

        private void UpdateParameterValueText(string? valueText)
        {
            if (ParameterValueText == null)
                return;
            string value = string.IsNullOrWhiteSpace(valueText) ? "（空）" : valueText;
            ParameterValueText.Text = "当前值：" + value;
        }

        /// <summary>
        /// 在当前对象已发现的真实参数中选中指定条目。按真实控件引用优先匹配，
        /// 再以对象引用 + 标签/归属/分类核对，避免同名参数跨对象混淆。
        /// </summary>
        public bool SelectParameter(ShellParameterEntry? entry)
        {
            if (entry == null)
                return false;

            ShellParameterHelpItem? item = mParameterItems.FirstOrDefault(
                candidate => ReferenceEquals(candidate.Entry.PageObject, entry.PageObject)
                    && ReferenceEquals(candidate.Entry.Control, entry.Control));
            if (item == null)
            {
                item = mParameterItems.FirstOrDefault(
                    candidate => ReferenceEquals(candidate.Entry.PageObject, entry.PageObject)
                        && string.Equals(candidate.Entry.Label, entry.Label, StringComparison.Ordinal)
                        && string.Equals(candidate.Entry.OwnerDisplayName, entry.OwnerDisplayName, StringComparison.Ordinal)
                        && string.Equals(candidate.Entry.Category, entry.Category, StringComparison.Ordinal));
            }
            if (item == null)
                return false;

            mUpdatingParameterList = true;
            try
            {
                ParameterHelpList.SelectedItem = item;
            }
            finally
            {
                mUpdatingParameterList = false;
            }
            UpdateParameterDetail();
            ParameterHelpList.ScrollIntoView(item);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (ParameterDetailCard != null)
                    ParameterDetailCard.BringIntoView();
            }));
            return true;
        }

        private void UpdateParameterDetail()
        {
            ShellParameterHelpItem? item = ParameterHelpList.SelectedItem as ShellParameterHelpItem;
            mSelectedEntry = item?.Entry;
            if (mSelectedEntry == null)
            {
                ParameterDetailTitleText.Text = "选择参数后查看说明";
                ParameterDetailHintText.Visibility = Visibility.Visible;
                ParameterDetailBody.Visibility = Visibility.Collapsed;
                return;
            }

            ShellParameterEntry entry = mSelectedEntry;
            ParameterDetailHintText.Visibility = Visibility.Collapsed;
            ParameterDetailBody.Visibility = Visibility.Visible;
            ParameterDetailTitleText.Text = string.IsNullOrWhiteSpace(entry.Label) ? "未命名参数" : entry.Label;

            string objectDisplay = string.IsNullOrWhiteSpace(entry.ObjectDisplayName)
                ? mCurrentObjectDisplayName
                : entry.ObjectDisplayName;
            string ownerDisplay = string.IsNullOrWhiteSpace(entry.OwnerDisplayName)
                ? objectDisplay
                : entry.OwnerDisplayName;
            string category = string.IsNullOrWhiteSpace(entry.Category) ? "未分类" : entry.Category;

            ParameterObjectText.Text = "当前对象：" + objectDisplay;
            ParameterOwnerText.Text = "对象归属：" + ownerDisplay;
            ParameterCategoryText.Text = "分类：" + category;
            RefreshSelectedUnitText();
            UpdateParameterValueText(entry.ValueText);

            string location = "参数输入";
            if (!string.IsNullOrWhiteSpace(entry.TabHeader))
                location += " / " + entry.TabHeader;
            if (!string.IsNullOrWhiteSpace(entry.Category))
                location += " / " + entry.Category;
            ParameterLocationText.Text = "输入位置：" + location;

            ShellParameterHelpInfo help = ShellParameterHelpCatalog.GetHelp(entry);
            ParameterDescriptionText.Text = help.Description;
            if (string.IsNullOrWhiteSpace(help.Source))
            {
                ParameterSourceText.Text = string.Empty;
                ParameterSourceText.Visibility = Visibility.Collapsed;
            }
            else
            {
                ParameterSourceText.Text = "来源：" + help.Source;
                ParameterSourceText.Visibility = Visibility.Visible;
            }
        }

        private void ParameterHelpList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (mUpdatingParameterList)
                return;
            UpdateParameterDetail();
        }

        private void ParameterHelpList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (mSelectedEntry != null)
                LocateParameterRequested?.Invoke(mSelectedEntry);
        }

        private void LocateParameterButton_Click(object sender, RoutedEventArgs e)
        {
            if (mSelectedEntry != null)
                LocateParameterRequested?.Invoke(mSelectedEntry);
        }

        private void AiTabButton_Click(object sender, RoutedEventArgs e)
        {
            SetPage(ShellAssistantPage.Ai);
        }

        private void HelpTabButton_Click(object sender, RoutedEventArgs e)
        {
            SetPage(ShellAssistantPage.ParameterHelp);
        }

        private void CloseAssistantButton_Click(object sender, RoutedEventArgs e)
        {
            CloseRequested?.Invoke();
        }
    }
}
