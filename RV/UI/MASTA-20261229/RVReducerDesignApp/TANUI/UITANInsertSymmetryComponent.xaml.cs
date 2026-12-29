using RVReducerDesignApp;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RVReducerDesignApp.TANUI
{
public partial class UITANInsertSymmetryComponent : Window
{
    public bool IsAssignComponent = false;
    public int AssignPageID = -1;
    public CTANBasicContentPageObj mAssignComponentPage = null!;
    public CTANComboBox mComponentListComboBox = null!;
    private CTANTextBox mAssembleDistanceBox = null!;
    private CTANComboBox mAssembleFaceTypeBox = null!;
    private CTANTextBox mYOffsetBox = null!;
    private CTANComboBox mOrientationBox = null!;
    private CTANCrankShaftSystem? _assignedShaftSystem;
    private CTANBasicContentPageObj? _currentSelectedPage;
    private readonly List<KeyValuePair<string, int>> _rawComponentEntries =
        new List<KeyValuePair<string, int>>();
    private Dictionary<string, int>? refComponentListDict;
    private bool _fixedComponentMode;
    private CTANBearing? _fixedComponentPage;
    private int _fixedEndSide;

    public CTANCrankShaftSystem? AssignedShaftSystem
    {
        get => _assignedShaftSystem;
        set
        {
            _assignedShaftSystem = value;
            RebuildComponentList();
        }
    }

    private TextBlock tb3 = null!; //便于后续根据条件调整文本及可见性！
    public ShaftAssemblyRequest? ValidatedRequest { get; private set; }

    /// <summary>
    /// 调用方在弹窗内执行的额外校验（对象归属、重复装配、关联轴承几何等）。
    /// 返回 null/空串表示通过；返回文本会在对话框内联显示且不关闭/不提交。
    /// </summary>
    public Func<CTANBasicContentPageObj, string?>? SelectionValidator { get; set; }

    /// <summary>
    /// 定位/区间校验（页面、定位面、定位距离、真实宽度）；返回 null/空串表示通过。
    /// 返回文本会在对话框内联显示且不关闭/不提交，供用户原地改正。
    /// </summary>
    internal Func<CTANBasicContentPageObj, int, double, double, string?>? PlacementValidator { get; set; }

    /// <summary>
    /// 端部支承专用固定对象模式：仅传入该支承对象，不再让用户重复选择部件；
    /// 明确显示左右端 + 真实类型尺寸，定位面/距离/朝向仍由用户确认并复用已有值。
    /// </summary>
    internal void SetFixedBearingEnd(CTANBearing bearing, int side)
    {
        if (bearing == null)
            return;
        _fixedComponentMode = true;
        _fixedComponentPage = bearing;
        _fixedEndSide = side;
        string sideLabel = side == 1 ? "左端支承" : side == 2 ? "右端支承" : "端部支承";
        Title = side == 1 ? "定位左端支承" : side == 2 ? "定位右端支承" : "定位端部支承";
        if (FindName("UiConfirmButton") is Button confirmButton)
            confirmButton.Content = "确认装配";

        Dictionary<string, int> singleEntry = new Dictionary<string, int>();
        ShaftAssemblyLinks.AddExportEntry(singleEntry, bearing, sideLabel);
        SetComponentListBox(singleEntry);
        if (mComponentListComboBox.Items.Count > 0)
            mComponentListComboBox.SelectedIndex = 0;

        if (UiComponentSelectorLabel != null)
            UiComponentSelectorLabel.Visibility = Visibility.Collapsed;
        if (UiComponentSelector != null)
            UiComponentSelector.Visibility = Visibility.Collapsed;
        if (UiFixedComponentSummary != null)
        {
            UiFixedComponentSummary.Text = sideLabel + "：" + CTANGirderPage.DescribeEndSupport(bearing);
            UiFixedComponentSummary.Visibility = Visibility.Visible;
        }
        if (UiGuidanceText != null)
        {
            string sideText = side == 1
                ? "支承整体须在轴中点左侧。"
                : side == 2
                    ? "支承整体须在轴中点右侧。"
                    : "支承整体须位于轴中点对应一侧。";
            UiGuidanceText.Text = "说明：距离从轴左端向右量到所选定位面。" + sideText;
        }
        if (UiOrientationRequiredText != null)
        {
            UiOrientationRequiredText.Text =
                "【必填】请选择轴承朝向。正向表示附加轴向力指向轴右端，反向指向轴左端。";
        }
    }

    public UITANInsertSymmetryComponent()
    {
        InitializeComponent();

        mComponentListComboBox = UiComponentSelector;
        mAssembleDistanceBox = UiDistanceInput;
        mAssembleFaceTypeBox = UiFaceSelector;
        mYOffsetBox = UiYOffsetInput;
        mOrientationBox = UiOrientationSelector;
        tb3 = UiFieldLabel;

        ApplyDialogThemeResources();

        mComponentListComboBox.SelectionChanged += ComponentListComboBox_SelectionChanged;
        mOrientationBox.SelectionChanged += OrientationBox_SelectionChanged;
        UiConfirmButton.Click += Button_Click;
        UiCancelButton.Click += CancelButton_Click;
        Loaded += (_, __) => ClampDialogToWorkArea();

        mComponentListComboBox.SelectedValuePath = "Value";
        mComponentListComboBox.DisplayMemberPath = "Key";
        mAssembleFaceTypeBox.SetComboBoxWithKeyValue(
            new[] { CTANRVSet.AssembleLeftBaseNotation, CTANRVSet.AssembleMiddleBaseNotation, CTANRVSet.AssembleRightBaseNotation },
            new[] { "左端面", "中间点", "右端面" });
        mOrientationBox.SetComboBoxWithKeyValue(
            new[] { CTANBearing.BearingExForceToRightNotation, CTANBearing.BearingExForceToLeftNotation },
            new[] { "正向", "反向" });

        CollapseOptionalFields();
        ClampDialogToWorkArea();
    }

    private void ClampDialogToWorkArea()
    {
        try
        {
            Rect workArea = SystemParameters.WorkArea;
            if (workArea.Height > 0)
            {
                MaxHeight = Math.Max(260d, workArea.Height - 32d);
                if (UiContentScroll != null)
                    UiContentScroll.MaxHeight = Math.Max(180d, MaxHeight - 96d);
            }
            if (workArea.Width > 0)
            {
                double maxWidth = Math.Max(360d, workArea.Width - 32d);
                MaxWidth = Math.Min(720d, maxWidth);
            }
        }
        catch
        {
        }
    }

    private void OrientationBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateOrientationNotice();
        if (UiErrorText != null && UiErrorText.Visibility == Visibility.Visible)
            ClearError();
    }

    private void ApplyDialogThemeResources()
    {
        // 本对话框显式复用参数卡片的主题资源与下拉样式，避免深色主题仍落回旧白色数据岛。
        // 数字输入仍以 ShellInputValueFontSize(16 DIP 基准) 随主题字号档位缩放。
        Control[] inputControls =
        {
            mComponentListComboBox,
            mAssembleDistanceBox,
            mAssembleFaceTypeBox,
            mYOffsetBox,
            mOrientationBox
        };
        foreach (Control control in inputControls)
        {
            if (control is ComboBox comboBox)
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
                comboBox.SetResourceReference(Control.FontSizeProperty, "ShellInputValueFontSize");
                RVReducerDesignApp.Views.ShellParameterCards.EnsureCardComboBoxClickBridge(comboBox);
            }
            else if (control is TextBox textBox)
            {
                textBox.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
                textBox.SetResourceReference(Control.BackgroundProperty, "ShellSurfaceBrush");
                textBox.SetResourceReference(Control.BorderBrushProperty, "ShellLineBrush");
                textBox.BorderThickness = new Thickness(1);
                textBox.Padding = new Thickness(6, 2, 6, 2);
                textBox.VerticalContentAlignment = VerticalAlignment.Center;
                textBox.SetResourceReference(Control.FontSizeProperty, "ShellInputValueFontSize");
            }
            else
            {
                control.SetResourceReference(Control.FontSizeProperty, "ShellInputValueFontSize");
            }
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelButton_Click(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        IsAssignComponent = false;
        ValidatedRequest = null;
        Close();
    }

    private void ClearError()
    {
        if (UiErrorText != null)
        {
            UiErrorText.Text = string.Empty;
            UiErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowError(string? message)
    {
        IsAssignComponent = false;
        ValidatedRequest = null;
        if (UiErrorText != null)
        {
            UiErrorText.Text = string.IsNullOrWhiteSpace(message) ? "输入无效，请检查后再试。" : message!;
            UiErrorText.Visibility = Visibility.Visible;
        }
    }

    private void CollapseOptionalFields()
    {
        if (tb3 != null)
            tb3.Visibility = Visibility.Collapsed;
        if (mYOffsetBox != null)
            mYOffsetBox.Visibility = Visibility.Collapsed;
        if (mOrientationBox != null)
            mOrientationBox.Visibility = Visibility.Collapsed;
    }

    private bool TryResolveSelectedPage(out CTANBasicContentPageObj? page, out int pageId, out string error)
    {
        page = null;
        pageId = -1;
        error = string.Empty;

        if (_fixedComponentMode && _fixedComponentPage != null)
        {
            page = _fixedComponentPage;
            pageId = _fixedComponentPage.mID;
            return true;
        }

        if (mComponentListComboBox == null || mComponentListComboBox.SelectedIndex < 0)
        {
            error = "请选择要装配的零部件。";
            return false;
        }

        object? selectedValue = mComponentListComboBox.SelectedValue;
        if (selectedValue == null && mComponentListComboBox.SelectedItem is KeyValuePair<string, int> pair)
            selectedValue = pair.Value;
        if (selectedValue == null)
        {
            error = "请选择要装配的零部件。";
            return false;
        }

        try
        {
            pageId = Convert.ToInt32(selectedValue, CultureInfo.InvariantCulture);
        }
        catch
        {
            error = "所选零部件的页面标识无效。";
            return false;
        }

        if (pageId < 0
            || MainWindow.sPageIDDict == null
            || !MainWindow.sPageIDDict.TryGetValue(pageId, out CTANBasicContentPageObj resolved)
            || resolved == null)
        {
            error = "所选零部件不存在或已失效。";
            return false;
        }

        page = resolved;
        return true;
    }

    private static bool TryReadComboInt(ComboBox? combo, out int value)
    {
        value = 0;
        if (combo == null || combo.SelectedIndex < 0 || combo.SelectedItem == null)
            return false;
        object? raw = combo.SelectedValue;
        if (raw == null && combo.SelectedItem is KeyValuePair<string, int> pair)
            raw = pair.Value;
        if (raw == null)
            return false;
        try
        {
            value = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string FormatNumber(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static void SetTextFromDict(CTANTextBox? box, CTANDict? dict, string key)
    {
        if (box == null)
            return;
        if (ShaftAssemblyLinks.TryGetDictValue(dict, key, out double value))
            box.Text = FormatNumber(value);
        else
            box.Text = string.Empty;
    }

    private static void SelectComboValueFromDict(ComboBox? combo, CTANDict? dict, string key)
    {
        if (combo == null)
            return;
        combo.SelectedIndex = -1;
        if (ShaftAssemblyLinks.TryGetDictValue(dict, key, out double raw)
            && Math.Abs(raw - Math.Round(raw)) < 0.0001d)
        {
            int value = (int)Math.Round(raw);
            combo.SelectedValue = value;
            if (combo.SelectedValue == null)
                combo.SelectedIndex = -1;
        }
    }

    private void UpdateOrientationNotice()
    {
        bool requiresOrientation = false;
        if (_currentSelectedPage is CTANBearing bearing
            && ShaftAssemblyLinks.TryReadBearingType(bearing, out int typeId, out _, out _)
            && typeId == CTANBearing.TaperedRollerBearing)
        {
            requiresOrientation = true;
        }
        bool hasValidSelection = TryReadComboInt(mOrientationBox, out int orientation)
            && (orientation == CTANBearing.BearingExForceToRightNotation
                || orientation == CTANBearing.BearingExForceToLeftNotation);
        if (UiOrientationRequiredText != null)
        {
            UiOrientationRequiredText.Visibility =
                requiresOrientation && !hasValidSelection
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
    }

    private void ComponentListComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ClearError();
        IsAssignComponent = false;
        ValidatedRequest = null;

        if (mComponentListComboBox == null || mComponentListComboBox.SelectedIndex < 0)
        {
            _currentSelectedPage = null;
            CollapseOptionalFields();
            UpdateOrientationNotice();
            return;
        }

        if (!TryResolveSelectedPage(out CTANBasicContentPageObj? page, out int pageId, out string error) || page == null)
        {
            _currentSelectedPage = null;
            ShowError(error);
            CollapseOptionalFields();
            UpdateOrientationNotice();
            return;
        }

        AssignPageID = pageId;
        ApplySelectionToInputs(page);
    }

    private void ApplySelectionToInputs(CTANBasicContentPageObj page)
    {
        _currentSelectedPage = page;
        CTANDict dict = page.mDataStorageDict;
        CollapseOptionalFields();

        if (page is CTANBearing bearing)
        {
            SetTextFromDict(mAssembleDistanceBox, dict, "轴承定位面距基准面距离");
            SelectComboValueFromDict(mAssembleFaceTypeBox, dict, "轴承定位面");

            if (!ShaftAssemblyLinks.TryReadBearingType(bearing, out int typeId, out _, out _))
            {
                mOrientationBox.SelectedIndex = -1;
                UpdateOrientationNotice();
                return;
            }

            if (typeId == CTANBearing.TaperedRollerBearing)
            {
                tb3.Text = "轴承朝向:";
                tb3.Visibility = Visibility.Visible;
                mOrientationBox.Visibility = Visibility.Visible;
                mYOffsetBox.Visibility = Visibility.Collapsed;
                SelectComboValueFromDict(mOrientationBox, dict, "轴承朝向");
                if (!TryReadComboInt(mOrientationBox, out int orientation)
                    || (orientation != CTANBearing.BearingExForceToRightNotation
                        && orientation != CTANBearing.BearingExForceToLeftNotation))
                {
                    mOrientationBox.SelectedIndex = -1;
                    mOrientationBox.SelectedValue = null;
                }
                UpdateOrientationNotice();
                return;
            }
            else if (typeId == CTANBearing.NeedleBearing)
            {
                tb3.Text = "Y方向偏移:";
                tb3.Visibility = Visibility.Visible;
                mYOffsetBox.Visibility = Visibility.Visible;
                mOrientationBox.Visibility = Visibility.Collapsed;
                mOrientationBox.SelectedIndex = -1;
                SetTextFromDict(mYOffsetBox, dict, "Y方向偏移");
                UpdateOrientationNotice();
                return;
            }
            else
            {
                mOrientationBox.SelectedIndex = -1;
                UpdateOrientationNotice();
                return;
            }
        }

        if (page is CTANInvGear || page is CTANCycloidPinion)
        {
            tb3.Text = "Y方向偏移:";
            tb3.Visibility = Visibility.Visible;
            mYOffsetBox.Visibility = Visibility.Visible;
            mOrientationBox.Visibility = Visibility.Collapsed;
            mOrientationBox.SelectedIndex = -1;
            SetTextFromDict(mAssembleDistanceBox, dict, "定位面距基准面距离");
            SelectComboValueFromDict(mAssembleFaceTypeBox, dict, "定位面");
            SetTextFromDict(mYOffsetBox, dict, "Y方向偏移");
            UpdateOrientationNotice();
            return;
        }

        mOrientationBox.SelectedIndex = -1;
        SetTextFromDict(mAssembleDistanceBox, dict, "定位面距基准面距离");
        SelectComboValueFromDict(mAssembleFaceTypeBox, dict, "定位面");
        UpdateOrientationNotice();
    }

    private void Button_Click(object sender, RoutedEventArgs e)
    {
        ClearError();
        IsAssignComponent = false;
        ValidatedRequest = null;

        if (AssignedShaftSystem == null)
        {
            ShowError("当前没有可用的曲轴系。");
            return;
        }
        if (!TryResolveSelectedPage(out CTANBasicContentPageObj? page, out int pageId, out string resolveError) || page == null)
        {
            ShowError(resolveError);
            return;
        }

        bool isBearing = page is CTANBearing;
        bool isGear = page is CTANInvGear;
        bool isCycloid = page is CTANCycloidPinion;
        if (!isBearing && !isGear && !isCycloid)
        {
            ShowError("所选零部件类型不支持轴上装配。");
            return;
        }

        if (!TryReadComboInt(mAssembleFaceTypeBox, out int face)
            || (face != CTANRVSet.AssembleLeftBaseNotation
                && face != CTANRVSet.AssembleMiddleBaseNotation
                && face != CTANRVSet.AssembleRightBaseNotation))
        {
            ShowError("请选择有效的定位面。");
            return;
        }
        if (!ShaftAssemblyLinks.TryParseFiniteNumber(mAssembleDistanceBox.Text, out double distance))
        {
            ShowError("请输入有效的定位面距基准面距离（有限数值）。");
            return;
        }

        int bearingTypeId = 0;
        string bearingTypeName = string.Empty;
        double inner = 0d;
        double outer = 0d;
        double width = 0d;
        double taperedB = 0d;
        double taperedC = 0d;
        double contactAngle = 0d;
        double geometryDiameter = 0d;
        double geometryWidth = 0d;
        double cycloidRootDiameter = 0d;
        bool usesYOffset = isGear || isCycloid;
        bool usesOrientation = false;
        string error;

        if (isBearing)
        {
            CTANBearing bearing = (CTANBearing)page;
            if (!ShaftAssemblyLinks.TryValidateBearingGeometry(
                bearing,
                out bearingTypeId,
                out bearingTypeName,
                out inner,
                out outer,
                out width,
                out taperedB,
                out taperedC,
                out contactAngle,
                out error))
            {
                ShowError(error);
                return;
            }
            geometryDiameter = outer;
            geometryWidth = width;
            usesYOffset = bearingTypeId == CTANBearing.NeedleBearing;
            usesOrientation = bearingTypeId == CTANBearing.TaperedRollerBearing;
        }
        else if (isGear)
        {
            if (!ShaftAssemblyLinks.TryValidateGearGeometry((CTANInvGear)page, out geometryDiameter, out geometryWidth, out error))
            {
                ShowError(error);
                return;
            }
            usesYOffset = true;
            usesOrientation = false;
        }
        else
        {
            if (!ShaftAssemblyLinks.TryValidateCycloidGeometry(
                (CTANCycloidPinion)page,
                out geometryDiameter,
                out cycloidRootDiameter,
                out geometryWidth,
                out error))
            {
                ShowError(error);
                return;
            }
            usesYOffset = true;
            usesOrientation = false;
        }

        double yOffset = 0d;
        if (usesYOffset)
        {
            if (!ShaftAssemblyLinks.TryParseFiniteNumber(mYOffsetBox.Text, out yOffset))
            {
                ShowError("请输入有效的 Y 方向偏移（有限数值）。");
                return;
            }
        }
        else if (ShaftAssemblyLinks.TryGetDictValue(page.mDataStorageDict, "Y方向偏移", out double existingY))
        {
            yOffset = existingY;
        }

        int orientation = 0;
        if (usesOrientation)
        {
            if (!TryReadComboInt(mOrientationBox, out orientation)
                || (orientation != CTANBearing.BearingExForceToRightNotation
                    && orientation != CTANBearing.BearingExForceToLeftNotation))
            {
                UpdateOrientationNotice();
                ShowError(_fixedComponentMode
                    ? "【必填】请选择轴承朝向。正向表示附加轴向力指向轴右端，反向指向轴左端。"
                    : "请选择有效的轴承朝向（正向/反向）；圆锥滚子轴承朝向为必填项，系统不会自动猜测默认值。");
                return;
            }
        }

        if (PlacementValidator != null)
        {
            string? placementError = PlacementValidator(page, face, distance, geometryWidth);
            if (!string.IsNullOrWhiteSpace(placementError))
            {
                ShowError(placementError);
                return;
            }
        }

        if (SelectionValidator != null)
        {
            string? validationError = SelectionValidator(page);
            if (!string.IsNullOrWhiteSpace(validationError))
            {
                ShowError(validationError);
                return;
            }
        }

        ValidatedRequest = new ShaftAssemblyRequest
        {
            Page = page,
            PageId = pageId,
            AssembleDistance = distance,
            AssembleFaceType = face,
            YDirectionOffset = yOffset,
            HasYDirectionOffset = usesYOffset,
            Orientation = orientation,
            HasOrientation = usesOrientation,
            BearingTypeId = bearingTypeId,
            BearingTypeName = bearingTypeName,
            BearingInnerDiameter = inner,
            GeometryDiameter = geometryDiameter,
            GeometryWidth = geometryWidth,
            TaperedB = taperedB,
            TaperedC = taperedC,
            ContactAngle = contactAngle,
            CycloidRootDiameter = cycloidRootDiameter
        };
        IsAssignComponent = true;
        AssignPageID = pageId;
        mAssignComponentPage = page;
        Close();
    }

    public void SetComponentListBox(int[] InComponentIDList, string[] InComponentName)
    {
        IsAssignComponent = false;
        AssignPageID = -1;
        ValidatedRequest = null;
        mAssignComponentPage = null!;
        refComponentListDict = null;
        _currentSelectedPage = null;
        _rawComponentEntries.Clear();
        if (InComponentIDList != null && InComponentName != null)
        {
            int count = Math.Min(InComponentIDList.Length, InComponentName.Length);
            for (int i = 0; i < count; i++)
            {
                _rawComponentEntries.Add(
                    new KeyValuePair<string, int>(InComponentName[i] ?? string.Empty, InComponentIDList[i]));
            }
        }
        ClearError();
        RebuildComponentList();
        CollapseOptionalFields();
        UpdateOrientationNotice();
    }

    public void SetComponentListBox(Dictionary<string, int> refedDict)
    {
        IsAssignComponent = false;
        AssignPageID = -1;
        ValidatedRequest = null;
        mAssignComponentPage = null!;
        refComponentListDict = refedDict ?? new Dictionary<string, int>();
        _currentSelectedPage = null;
        _rawComponentEntries.Clear();
        foreach (KeyValuePair<string, int> entry in refComponentListDict)
            _rawComponentEntries.Add(new KeyValuePair<string, int>(entry.Key, entry.Value));
        ClearError();
        mComponentListComboBox.SelectedValuePath = "Value";
        mComponentListComboBox.DisplayMemberPath = "Key";
        RebuildComponentList();
        CollapseOptionalFields();
        UpdateOrientationNotice();
    }

    private void RebuildComponentList()
    {
        if (mComponentListComboBox == null)
            return;
        var displayEntries = new Dictionary<string, int>();
        bool hadGearOrCycloid = false;
        int filteredAssembled = 0;
        foreach (KeyValuePair<string, int> entry in _rawComponentEntries)
        {
            CTANBasicContentPageObj? page = ResolvePageById(entry.Value);
            string displayName = entry.Key ?? string.Empty;
            if (page is CTANInvGear || page is CTANCycloidPinion)
            {
                hadGearOrCycloid = true;
                if (IsAssembledOnCurrentShaft(page))
                {
                    filteredAssembled++;
                    continue;
                }
                displayName = FormatGearOrCycloidCandidateName(page, displayName);
            }
            string uniqueName = MakeUniqueCandidateName(displayEntries, displayName);
            displayEntries[uniqueName] = entry.Value;
        }

        mComponentListComboBox.SelectedValuePath = "Value";
        mComponentListComboBox.DisplayMemberPath = "Key";
        mComponentListComboBox.ItemsSource = displayEntries;
        mComponentListComboBox.SelectedIndex = -1;
        if (displayEntries.Count == 0 && hadGearOrCycloid)
        {
            ShowError("候选齿轮/摆线轮均已装配到当前轴上，不能重复选择；如需重新装配请先删除或卸下后再添加。");
        }
        else if (filteredAssembled > 0)
        {
            ClearError();
        }
    }

    private static CTANBasicContentPageObj? ResolvePageById(int pageId)
    {
        if (pageId < 0 || MainWindow.sPageIDDict == null)
            return null;
        return MainWindow.sPageIDDict.TryGetValue(pageId, out CTANBasicContentPageObj? page)
            ? page
            : null;
    }

    private bool IsAssembledOnCurrentShaft(CTANBasicContentPageObj page)
    {
        CTANCrankShaftSystem? system = _assignedShaftSystem;
        if (system == null)
            return false;
        CTANRVSet? root = system.mBelongedSet;
        Shaft? shaft = system.mCrankShaft?.mShaftDesignPage?.currentShaft;
        return ShaftAssemblyLinks.IsPageAssembledOnShaft(page, system, shaft, root);
    }

    private string FormatGearOrCycloidCandidateName(CTANBasicContentPageObj page, string originalName)
    {
        CTANRVSet? root = _assignedShaftSystem?.mBelongedSet;
        if (page is CTANCycloidPinion cycloid)
        {
            int index = -1;
            CTANCycloidPinion[]? pinions = root?.mCycloidGearPair?.mCycloidPinionList;
            if (pinions != null)
            {
                for (int i = 0; i < pinions.Length; i++)
                {
                    if (ReferenceEquals(pinions[i], cycloid))
                    {
                        index = i;
                        break;
                    }
                }
            }
            if (index < 0)
                index = ResolveCycloidIndexFromText(cycloid, originalName);
            if (index == 0)
                return "摆线轮 A（左侧，固定主模型）";
            if (index == 1)
                return "摆线轮 B（右侧，固定主模型）";
            return (string.IsNullOrWhiteSpace(originalName) ? "摆线轮" : originalName) + "（固定主模型）";
        }

        if (page is CTANInvGear gear)
        {
            int index = -1;
            CTANInvGear[]? gears = root?.mInvGearPair?.mGears;
            if (gears != null)
            {
                for (int i = 0; i < gears.Length; i++)
                {
                    if (ReferenceEquals(gears[i], gear))
                    {
                        index = i;
                        break;
                    }
                }
            }
            if (index < 0)
                index = ResolveGearIndexFromText(gear, originalName);
            if (index == 0)
                return "太阳轮（齿轮 A，固定主模型）";
            if (index == 1)
                return "行星轮（齿轮 B，固定主模型）";
            return (string.IsNullOrWhiteSpace(originalName) ? "齿轮" : originalName) + "（固定主模型）";
        }

        return originalName;
    }

    private static int ResolveCycloidIndexFromText(CTANBasicContentPageObj page, string originalName)
    {
        string text = (page.mTreeViewItem?.Header?.ToString() ?? string.Empty)
            + "|" + (page.mTreeViewItem?.Name ?? string.Empty)
            + "|" + (originalName ?? string.Empty);
        if (text.Contains("摆线轮0", StringComparison.Ordinal)
            || text.Contains("摆线轮 A", StringComparison.Ordinal)
            || text.Contains("摆线轮A", StringComparison.Ordinal)
            || text.Contains("左侧摆线轮", StringComparison.Ordinal))
        {
            return 0;
        }
        if (text.Contains("摆线轮1", StringComparison.Ordinal)
            || text.Contains("摆线轮 B", StringComparison.Ordinal)
            || text.Contains("摆线轮B", StringComparison.Ordinal)
            || text.Contains("右侧摆线轮", StringComparison.Ordinal))
        {
            return 1;
        }
        return -1;
    }

    private static int ResolveGearIndexFromText(CTANBasicContentPageObj page, string originalName)
    {
        string text = (page.mTreeViewItem?.Header?.ToString() ?? string.Empty)
            + "|" + (page.mTreeViewItem?.Name ?? string.Empty)
            + "|" + (originalName ?? string.Empty);
        if (text.Contains("太阳轮", StringComparison.Ordinal)
            || text.Contains("齿轮 A", StringComparison.Ordinal)
            || text.Contains("齿轮A", StringComparison.Ordinal)
            || text.Contains("齿轮0", StringComparison.Ordinal))
        {
            return 0;
        }
        if (text.Contains("行星轮", StringComparison.Ordinal)
            || text.Contains("齿轮 B", StringComparison.Ordinal)
            || text.Contains("齿轮B", StringComparison.Ordinal)
            || text.Contains("齿轮1", StringComparison.Ordinal))
        {
            return 1;
        }
        return -1;
    }

    private static string MakeUniqueCandidateName(Dictionary<string, int> existing, string desiredName)
    {
        string baseName = string.IsNullOrWhiteSpace(desiredName) ? "对象" : desiredName;
        if (!existing.ContainsKey(baseName))
            return baseName;
        int suffix = 2;
        while (existing.ContainsKey($"{baseName} ({suffix})"))
            suffix++;
        return $"{baseName} ({suffix})";
    }
}
}
