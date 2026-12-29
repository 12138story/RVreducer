using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    public partial class CTANGirderPage
    {
        private const double ManualAxisDefaultRow2MinHeight = 150d;

        private bool mManualAxisPanelTaken;
        private int mManualAxisOriginalRow = 2;
        private int mManualAxisOriginalChildIndex = -1;
        private bool mManualLayoutSaved;
        private GridLength mManualSavedRow2Height = new GridLength(2, GridUnitType.Star);
        private double mManualSavedRow2MinHeight = ManualAxisDefaultRow2MinHeight;
        private Visibility mManualSavedToolbarVisibility = Visibility.Visible;
        private Visibility mManualSavedParameterGridVisibility = Visibility.Visible;

        #region 轴段设计面板：取出与还原

        internal FrameworkElement TakeManualAxisPanel()
        {
            if (Pparametergrid == null)
                return new Border();

            if (!mManualAxisPanelTaken)
            {
                mManualAxisPanelTaken = true;
                mManualAxisOriginalRow = Grid.GetRow(Pparametergrid);
                mManualAxisOriginalChildIndex = grid != null ? grid.Children.IndexOf(Pparametergrid) : -1;

                bool automaticPreviewActive = isAutomaticPreviewMode || automaticPreviewLayoutSaved;
                if (!automaticPreviewActive)
                    CaptureManualAxisLayoutState();
                else
                    mManualLayoutSaved = false;
            }

            DetachManualPanelFromParent(Pparametergrid);
            ApplyManualAxisTakenLayout();
            Pparametergrid.HorizontalAlignment = HorizontalAlignment.Stretch;
            Pparametergrid.VerticalAlignment = VerticalAlignment.Stretch;

            RefreshAxisSectionSelector(AxisSectionSelector != null ? AxisSectionSelector.SelectedIndex : -1);
            return Pparametergrid;
        }

        internal void RestoreManualAxisPanel()
        {
            if (!mManualAxisPanelTaken)
                return;

            if (Pparametergrid != null)
            {
                DetachManualPanelFromParent(Pparametergrid);
                if (grid != null)
                {
                    if (!grid.Children.Contains(Pparametergrid))
                    {
                        int insertIndex = mManualAxisOriginalChildIndex;
                        if (insertIndex < 0 || insertIndex > grid.Children.Count)
                            grid.Children.Add(Pparametergrid);
                        else
                            grid.Children.Insert(insertIndex, Pparametergrid);
                    }
                    Grid.SetRow(Pparametergrid, mManualAxisOriginalRow >= 0 ? mManualAxisOriginalRow : 2);
                }
            }

            bool automaticPreviewActive = isAutomaticPreviewMode || automaticPreviewLayoutSaved;
            if (automaticPreviewActive)
            {
                if (grid != null && grid.RowDefinitions.Count > 2)
                {
                    grid.RowDefinitions[2].Height = new GridLength(0);
                    grid.RowDefinitions[2].MinHeight = 0;
                }
                if (AssemblyToolbar != null)
                    AssemblyToolbar.Visibility = Visibility.Collapsed;
                if (Pparametergrid != null)
                    Pparametergrid.Visibility = Visibility.Collapsed;
            }
            else
            {
                RestoreManualAxisLayoutValues();
            }

            mManualAxisPanelTaken = false;
            mManualLayoutSaved = false;
            mManualAxisOriginalRow = 2;
            mManualAxisOriginalChildIndex = -1;

            RefreshAxisSectionSelector(AxisSectionSelector != null ? AxisSectionSelector.SelectedIndex : -1);
        }

        private void CaptureManualAxisLayoutState()
        {
            if (grid != null && grid.RowDefinitions.Count > 2)
            {
                mManualSavedRow2Height = grid.RowDefinitions[2].Height;
                mManualSavedRow2MinHeight = grid.RowDefinitions[2].MinHeight;
            }
            if (AssemblyToolbar != null)
                mManualSavedToolbarVisibility = AssemblyToolbar.Visibility;
            if (Pparametergrid != null)
                mManualSavedParameterGridVisibility = Pparametergrid.Visibility;
            mManualLayoutSaved = true;
        }

        private void ApplyManualAxisTakenLayout()
        {
            if (grid != null && grid.RowDefinitions.Count > 2)
            {
                grid.RowDefinitions[2].Height = new GridLength(0);
                grid.RowDefinitions[2].MinHeight = 0;
            }
            if (AssemblyToolbar != null)
                AssemblyToolbar.Visibility = Visibility.Collapsed;
            if (Pparametergrid != null)
                Pparametergrid.Visibility = Visibility.Visible;
        }

        private void RestoreManualAxisLayoutValues()
        {
            if (!mManualLayoutSaved)
            {
                if (grid != null && grid.RowDefinitions.Count > 2)
                {
                    grid.RowDefinitions[2].Height = new GridLength(2, GridUnitType.Star);
                    grid.RowDefinitions[2].MinHeight = ManualAxisDefaultRow2MinHeight;
                }
                if (AssemblyToolbar != null)
                    AssemblyToolbar.Visibility = Visibility.Visible;
                if (Pparametergrid != null)
                    Pparametergrid.Visibility = Visibility.Visible;
                return;
            }

            if (grid != null && grid.RowDefinitions.Count > 2)
            {
                grid.RowDefinitions[2].Height = mManualSavedRow2Height;
                grid.RowDefinitions[2].MinHeight = mManualSavedRow2MinHeight;
            }
            if (AssemblyToolbar != null)
                AssemblyToolbar.Visibility = mManualSavedToolbarVisibility;
            if (Pparametergrid != null)
                Pparametergrid.Visibility = mManualSavedParameterGridVisibility;
        }

        private static void DetachManualPanelFromParent(FrameworkElement element)
        {
            if (element == null)
                return;

            DependencyObject? parent = element.Parent;
            if (parent == null)
                parent = VisualTreeHelper.GetParent(element);
            if (parent == null)
                return;

            if (parent is Panel panel)
            {
                panel.Children.Remove(element);
                return;
            }
            if (parent is ContentControl contentControl)
            {
                if (ReferenceEquals(contentControl.Content, element))
                    contentControl.Content = null;
                return;
            }
            if (parent is Decorator decorator)
            {
                if (ReferenceEquals(decorator.Child, element))
                    decorator.Child = null;
                return;
            }
            if (parent is ContentPresenter contentPresenter)
            {
                if (ReferenceEquals(contentPresenter.Content, element))
                    contentPresenter.Content = null;
            }
        }

        #endregion

        #region 轴段输入回填、内联修改与删除

        private DrawAxisDimension? GetSelectedOriginalAxisSection()
        {
            List<DrawAxisDimension>? sections = currentShaft?.OriginalAxisSections;
            if (sections == null || sections.Count == 0)
                return null;
            int index = AxisSectionSelector != null ? AxisSectionSelector.SelectedIndex : -1;
            if (index < 0 || index >= sections.Count)
                return null;
            return sections[index];
        }

        private void SyncAxisInputsFromSelectedSection()
        {
            DrawAxisDimension? section = GetSelectedOriginalAxisSection();
            if (section == null)
                return;

            if (Plongtextbox != null)
                Plongtextbox.Text = AxisSectionInput.FormatNumber(section.BaseWidth);
            if (Pinterdiametertextbox != null)
                Pinterdiametertextbox.Text = AxisSectionInput.FormatNumber(section.BaseInnerDiameter);
            if (Poutterdiametertextbox != null)
                Poutterdiametertextbox.Text = AxisSectionInput.FormatNumber(section.BaseOuterDiameter);

            if (Pinterdiametercheckbox != null)
                Pinterdiametercheckbox.IsChecked = section.IsInnerTapered;
            if (Pouterdiametercheckbox != null)
                Pouterdiametercheckbox.IsChecked = section.IsOuterTapered;
            if (Peccentricshaftcheckbox != null)
                Peccentricshaftcheckbox.IsChecked = section.IsPeccentricshaft;

            if (Pmininterdiametertextbox != null)
                Pmininterdiametertextbox.Text = AxisSectionInput.FormatNumber(section.SmallEndInnerDiameter);
            if (Pminouterdiametertextbox != null)
                Pminouterdiametertextbox.Text = AxisSectionInput.FormatNumber(section.SmallEndOuterDiameter);
            if (PdirectioninnerL != null)
                PdirectioninnerL.IsChecked = section.IsDirectionInnerLChecked;
            if (PdirectioninnerR != null)
                PdirectioninnerR.IsChecked = section.IsDirectionInnerRChecked;
            if (PdirectionouterL != null)
                PdirectionouterL.IsChecked = section.IsDirectionOuterLChecked;
            if (PdirectionouterR != null)
                PdirectionouterR.IsChecked = section.IsDirectionOuterRChecked;
            if (Peccentricdiametertextbox != null)
                Peccentricdiametertextbox.Text = AxisSectionInput.FormatNumber(section.EccentricDiameter);
            if (Pphasetextbox != null)
                Pphasetextbox.Text = AxisSectionInput.FormatNumber(section.Phase);

            UpdateAxisFeatureInputEnableStates();
        }

        private void UpdateAxisFeatureInputEnableStates()
        {
            bool innerTapered = Pinterdiametercheckbox != null && Pinterdiametercheckbox.IsChecked == true;
            if (PdirectioninnerL != null)
                PdirectioninnerL.IsEnabled = innerTapered;
            if (PdirectioninnerR != null)
                PdirectioninnerR.IsEnabled = innerTapered;
            if (Pmininterdiametertextbox != null)
                Pmininterdiametertextbox.IsEnabled = innerTapered;

            bool outerTapered = Pouterdiametercheckbox != null && Pouterdiametercheckbox.IsChecked == true;
            if (PdirectionouterL != null)
                PdirectionouterL.IsEnabled = outerTapered;
            if (PdirectionouterR != null)
                PdirectionouterR.IsEnabled = outerTapered;
            if (Pminouterdiametertextbox != null)
                Pminouterdiametertextbox.IsEnabled = outerTapered;

            bool eccentric = Peccentricshaftcheckbox != null && Peccentricshaftcheckbox.IsChecked == true;
            if (Peccentricdiametertextbox != null)
                Peccentricdiametertextbox.IsEnabled = eccentric;
            if (Pphasetextbox != null)
                Pphasetextbox.IsEnabled = eccentric;
        }

        private void ApplyManualAxisInputsToSelectedSection()
        {
            if (isAutomaticPreviewMode)
                return;
            if (currentShaft == null)
            {
                SetAxisInputStatus("请先插入轴段后再修改。", true);
                return;
            }

            int selectedIndex = AxisSectionSelector != null ? AxisSectionSelector.SelectedIndex : -1;
            int originalIndex = selectedIndex;
            if (originalIndex < 0
                && selectedComponentKey.HasValue
                && selectedComponentKey.Value.Type == PolygonType.Axis)
            {
                originalIndex = ResolveOriginalAxisIndex(selectedComponentKey.Value.Index);
            }
            if (originalIndex < 0 || originalIndex >= currentShaft.OriginalAxisSections.Count)
            {
                SetAxisInputStatus("请先选择要修改的轴段。", true);
                return;
            }

            DrawAxisDimension original = currentShaft.OriginalAxisSections[originalIndex];
            if (original == null)
            {
                SetAxisInputStatus("未找到要修改的轴段。", true);
                return;
            }

            double nonEccentricDefaultPhase =
                (double.IsNaN(original.Phase) || double.IsInfinity(original.Phase))
                    ? AxisSectionInput.DefaultNonEccentricPhase
                    : original.Phase;

            bool accepted = AxisSectionInput.TryUpdate(
                original,
                Plongtextbox.Text,
                Pinterdiametertextbox.Text,
                Poutterdiametertextbox.Text,
                Pinterdiametercheckbox.IsChecked == true,
                Pmininterdiametertextbox.Text,
                PdirectioninnerL.IsChecked == true,
                PdirectioninnerR.IsChecked == true,
                Pouterdiametercheckbox.IsChecked == true,
                Pminouterdiametertextbox.Text,
                PdirectionouterL.IsChecked == true,
                PdirectionouterR.IsChecked == true,
                Peccentricshaftcheckbox.IsChecked == true,
                Peccentricdiametertextbox.Text,
                Pphasetextbox.Text,
                nonEccentricDefaultPhase,
                out AxisSectionInputValues values,
                out string error);
            if (!accepted)
            {
                SetAxisInputStatus(error, true);
                return;
            }

            DrawAxisDimension updatedSection = values.ToDrawAxisDimension(originalIndex);
            updatedSection.BaseIndex = original.BaseIndex;
            updatedSection.OriginalIndex = original.OriginalIndex;
            updatedSection.BaseOffsetX = original.BaseOffsetX;
            updatedSection.BaseOffsetY = original.BaseOffsetY;
            updatedSection.BaseFace = original.BaseFace;
            updatedSection.cPolygonType = original.cPolygonType;
            updatedSection.CurrentLength = original.CurrentLength;
            updatedSection.FillShape = original.FillShape;
            currentShaft.OriginalAxisSections[originalIndex] = updatedSection;
            for (int i = 0; i < currentShaft.OriginalAxisSections.Count; i++)
            {
                currentShaft.OriginalAxisSections[i].BaseIndex = i;
                currentShaft.OriginalAxisSections[i].OriginalIndex = i;
            }

            ClearHighlight();
            currentShaft.DrawShaftWithComponents(annotationCanvas, Pcanvas);
            currentShaft.RebuildComponentDict();
            OnShaftDrawingCommitted();
            RefreshAxisSectionSelector(originalIndex);
            ScheduleCenter(resetScale: false);
            SetAxisInputStatus(
                $"已修改轴段 {FormatAxisSectionRange(originalIndex)}（长度 {AxisSectionInput.FormatNumber(updatedSection.BaseWidth)} mm）。",
                false);
            NotifyModelChanged();
        }

        private void DeleteAxisSectionButton_Click(object sender, RoutedEventArgs e)
        {
            if (isAutomaticPreviewMode)
                return;
            if (currentShaft == null || currentShaft.OriginalAxisSections.Count == 0)
            {
                SetAxisInputStatus("当前没有可删除的轴段。", true);
                return;
            }

            int originalIndex = AxisSectionSelector != null ? AxisSectionSelector.SelectedIndex : -1;
            if (originalIndex < 0
                && selectedComponentKey.HasValue
                && selectedComponentKey.Value.Type == PolygonType.Axis)
            {
                originalIndex = ResolveOriginalAxisIndex(selectedComponentKey.Value.Index);
            }
            if (originalIndex < 0 || originalIndex >= currentShaft.OriginalAxisSections.Count)
            {
                SetAxisInputStatus("请先选择要删除的轴段。", true);
                return;
            }

            int beforeCount = currentShaft.OriginalAxisSections.Count;
            selectedComponentKey = new Shaft.ComponentKey(PolygonType.Axis, originalIndex);
            DeleteComponent();
            if (currentShaft != null && currentShaft.OriginalAxisSections.Count != beforeCount)
                SyncAxisInputsFromSelectedSection();
        }

        #endregion

        #region 右键装配入口转到手动部件列表

        private void OpenManualAssemblyFromShaftPage()
        {
            MainWindow? mainWindow = Window.GetWindow(this) as MainWindow;
            if (mainWindow == null)
            {
                SetAxisInputStatus("当前主窗口不可用，无法打开手动部件列表。", true);
                return;
            }
            mainWindow.OpenManualAssembly();
        }

        #endregion

        #region 齿轮/摆线轮手工就地装配

        internal FrameworkElement BuildManualWheelPanel(CTANBasicContentPageObj source, Action onMounted)
        {
            bool isGear = source is CTANInvGear;
            bool isCycloid = source is CTANCycloidPinion;
            string titleText = isGear ? "装配齿轮" : isCycloid ? "装配摆线轮" : "装配部件";
            string sourceName = ResolveManualWheelSourceName(source);
            string? menuPartName = (Window.GetWindow(this) as MainWindow)?.ManualMenuPartName(source);
            if (!string.IsNullOrWhiteSpace(menuPartName))
                sourceName = menuPartName;
            string summaryText = BuildManualWheelSourceSummary(source);

            var content = new StackPanel();
            content.Children.Add(CreateManualPanelTitle(titleText));

            Border card = CreateManualCardBorder();
            card.Margin = new Thickness(0, 8, 0, 0);
            var cardStack = new StackPanel();
            cardStack.Children.Add(CreateManualHint("待装配部件"));
            var nameText = new TextBlock
            {
                Text = sourceName,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 3, 0, 0)
            };
            nameText.SetResourceReference(TextBlock.FontSizeProperty, "ShellBaseFontSize");
            nameText.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            AutomationProperties.SetName(nameText, "待装配部件名称");
            cardStack.Children.Add(nameText);

            var geometryText = CreateManualHint(summaryText);
            geometryText.Margin = new Thickness(0, 4, 0, 0);
            cardStack.Children.Add(geometryText);
            card.Child = cardStack;
            content.Children.Add(card);

            TextBlock faceLabel = CreateManualFieldLabel("定位面");
            faceLabel.Margin = new Thickness(0, 10, 0, 0);
            content.Children.Add(faceLabel);

            var faceSelector = new ComboBox
            {
                Name = "ManualWheelFaceSelector",
                MinWidth = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 3, 0, 0),
                SelectedValuePath = "Tag"
            };
            if (TryFindResource("ShaftComboBoxStyle") is Style comboStyle)
                faceSelector.Style = comboStyle;
            faceSelector.MinWidth = 0;
            faceSelector.Margin = new Thickness(0, 3, 0, 0);
            faceSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
            faceSelector.Items.Add(new ComboBoxItem { Content = "左端面", Tag = CTANRVSet.AssembleLeftBaseNotation });
            faceSelector.Items.Add(new ComboBoxItem { Content = "中间点", Tag = CTANRVSet.AssembleMiddleBaseNotation });
            faceSelector.Items.Add(new ComboBoxItem { Content = "右端面", Tag = CTANRVSet.AssembleRightBaseNotation });
            AutomationProperties.SetName(faceSelector, "定位面");
            int preferredFace = ReadManualWheelSourceFace(source);
            faceSelector.SelectedValue = preferredFace;
            if (faceSelector.SelectedIndex < 0)
            {
                faceSelector.SelectedIndex = preferredFace == CTANRVSet.AssembleLeftBaseNotation
                    ? 0
                    : preferredFace == CTANRVSet.AssembleMiddleBaseNotation ? 1 : 2;
            }
            content.Children.Add(faceSelector);

            TextBlock faceHint = CreateManualHint("距离从轴左端向右量到所选定位面。");
            faceHint.Margin = new Thickness(0, 4, 0, 0);
            content.Children.Add(faceHint);

            TextBlock distanceLabel = CreateManualFieldLabel("距左端距离(mm)");
            distanceLabel.Margin = new Thickness(0, 8, 0, 0);
            content.Children.Add(distanceLabel);

            TextBox distanceBox = CreateManualInputTextBox("ManualWheelDistanceInput", "距左端距离");
            distanceBox.Margin = new Thickness(0, 3, 0, 0);
            distanceBox.Text = ReadManualWheelSourceNumberText(source, "定位面距基准面距离", "0");
            content.Children.Add(distanceBox);

            TextBlock yOffsetLabel = CreateManualFieldLabel("Y偏移(mm)");
            yOffsetLabel.Margin = new Thickness(0, 8, 0, 0);
            content.Children.Add(yOffsetLabel);

            TextBox yOffsetBox = CreateManualInputTextBox("ManualWheelYOffsetInput", "Y偏移");
            yOffsetBox.Margin = new Thickness(0, 3, 0, 0);
            yOffsetBox.Text = ReadManualWheelSourceNumberText(source, "Y方向偏移", "0");
            content.Children.Add(yOffsetBox);

            var statusText = new TextBlock
            {
                Name = "ManualWheelStatusText",
                Text = string.Empty,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            statusText.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            statusText.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            AutomationProperties.SetName(statusText, "装配状态提示");
            content.Children.Add(statusText);

            var confirmButton = new Button
            {
                Name = "ManualWheelConfirmButton",
                Content = "确认装配",
                Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            confirmButton.SetResourceReference(FrameworkElement.StyleProperty, "ShellPrimaryButtonStyle");
            confirmButton.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellInputMinHeight");
            AutomationProperties.SetName(confirmButton, "确认装配");
            confirmButton.Click += (_, _) =>
            {
                HandleManualWheelConfirm(
                    source,
                    faceSelector,
                    distanceBox,
                    yOffsetBox,
                    statusText,
                    onMounted);
            };
            content.Children.Add(confirmButton);

            if (!isGear && !isCycloid)
            {
                SetManualWheelStatus(statusText, "仅支持装配固定齿轮或固定摆线轮。", true);
            }

            return WrapManualPanelScroll(content);
        }

        internal void RemoveManualGraphic(CTANBasicContentPageObj alias)
        {
            if (alias == null || isAutomaticPreviewMode)
                return;
            if (currentShaft == null)
            {
                SetAxisInputStatus("当前没有可用的轴装配，无法删除。", true);
                return;
            }

            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;

            object? graphic = ShaftAssemblyLinks.GetCanvasGraphic(alias);
            if (graphic == null && root != null && sys != null)
            {
                foreach (CTANBasicContentPageObj candidate in
                    ShaftAssemblyLinks.GetShaftAliasesForFixedPage(alias, root, sys))
                {
                    graphic = ShaftAssemblyLinks.GetCanvasGraphic(candidate);
                    if (graphic != null)
                        break;
                }
            }
            if (graphic == null)
            {
                SetAxisInputStatus("所选部件当前未装配到当前轴，无法删除。", true);
                return;
            }

            if (graphic is DrawGear gearGraphic)
            {
                int gearIndex = FindReferenceIndex(currentShaft.Gears, gearGraphic);
                if (gearIndex < 0)
                {
                    SetAxisInputStatus("未在当前轴上找到所选齿轮图形，未执行删除。", true);
                    return;
                }
                selectedComponentKey = new Shaft.ComponentKey(PolygonType.Gear, gearIndex);
            }
            else if (graphic is DrawCycloidWheel cycloidGraphic)
            {
                int cycloidIndex = FindReferenceIndex(currentShaft.CycloidWheels, cycloidGraphic);
                if (cycloidIndex < 0)
                {
                    SetAxisInputStatus("未在当前轴上找到所选摆线轮图形，未执行删除。", true);
                    return;
                }
                selectedComponentKey = new Shaft.ComponentKey(PolygonType.CycloidWheel, cycloidIndex);
            }
            else
            {
                SetAxisInputStatus("所选部件不是已装配的齿轮或摆线轮，未执行删除。", true);
                return;
            }

            DeleteComponent();
        }

        private void HandleManualWheelConfirm(
            CTANBasicContentPageObj source,
            ComboBox faceSelector,
            TextBox distanceBox,
            TextBox yOffsetBox,
            TextBlock statusText,
            Action onMounted)
        {
            if (source == null || (source is not CTANInvGear && source is not CTANCycloidPinion))
            {
                SetManualWheelStatus(statusText, "仅支持装配固定齿轮或固定摆线轮。", true);
                return;
            }
            if (!TryReadManualWheelFace(faceSelector, out int face))
            {
                SetManualWheelStatus(statusText, "请选择定位面（左端面/中间点/右端面）。", true);
                return;
            }
            if (!ShaftAssemblyLinks.TryParseFiniteNumber(distanceBox.Text, out double distance))
            {
                SetManualWheelStatus(statusText, "请输入有效的距左端距离（mm，有限数值）。", true);
                return;
            }
            if (!ShaftAssemblyLinks.TryParseFiniteNumber(yOffsetBox.Text, out double yOffset))
            {
                SetManualWheelStatus(statusText, "请输入有效的 Y偏移（mm，有限数值）。", true);
                return;
            }

            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;
            if (root == null || sys == null)
            {
                SetManualWheelStatus(statusText, "当前没有可用的曲轴系。", true);
                return;
            }
            if (currentShaft == null)
            {
                SetManualWheelStatus(statusText, "请先插入轴段后再装配零部件。", true);
                return;
            }

            string validationError =
                ShaftAssemblyLinks.ValidateGearOrCycloidSelection(source, root, sys, currentShaft) ?? string.Empty;
            if (!string.IsNullOrEmpty(validationError))
            {
                SetManualWheelStatus(statusText, "装配失败：" + validationError, true);
                return;
            }

            ShaftAssemblyRequest request;
            if (source is CTANInvGear fixedGear)
            {
                if (!ShaftAssemblyLinks.TryValidateGearGeometry(
                    fixedGear,
                    out double geometryDiameter,
                    out double geometryWidth,
                    out string geometryError))
                {
                    SetManualWheelStatus(statusText, "装配失败：" + geometryError, true);
                    return;
                }
                if (!TryValidateManualWheelPlacement(distance, face, geometryWidth, out string placementError))
                {
                    SetManualWheelStatus(statusText, "装配失败：" + placementError, true);
                    return;
                }
                request = new ShaftAssemblyRequest
                {
                    Page = fixedGear,
                    PageId = fixedGear.mID,
                    AssembleDistance = distance,
                    AssembleFaceType = face,
                    YDirectionOffset = yOffset,
                    HasYDirectionOffset = true,
                    HasOrientation = false,
                    GeometryDiameter = geometryDiameter,
                    GeometryWidth = geometryWidth
                };
            }
            else
            {
                CTANCycloidPinion fixedCycloid = (CTANCycloidPinion)source;
                int cycloidIndex = ShaftAssemblyLinks.FindFixedCycloidIndex(root, fixedCycloid);
                if (cycloidIndex < 0)
                {
                    SetManualWheelStatus(statusText, "装配失败：未找到对应的固定摆线轮对象。", true);
                    return;
                }
                if (!ShaftAssemblyLinks.TryValidateCycloidGeometry(
                    fixedCycloid,
                    out double tipDiameter,
                    out double rootDiameter,
                    out double geometryWidth,
                    out string geometryError))
                {
                    SetManualWheelStatus(statusText, "装配失败：" + geometryError, true);
                    return;
                }
                CTANSlewingBearing[]? slewingList = root.mCycloidGearPair?.mSlewingBearingList;
                if (slewingList == null || cycloidIndex >= slewingList.Length || slewingList[cycloidIndex] == null)
                {
                    SetManualWheelStatus(statusText, "装配失败：未找到摆线轮对应的滚针轴承对象。", true);
                    return;
                }
                CTANSlewingBearing fixedSlewing = slewingList[cycloidIndex];
                if (!ShaftAssemblyLinks.TryValidateSlewingBearingGeometry(
                    fixedSlewing,
                    out _,
                    out _,
                    out double bearingWidth,
                    out string bearingGeometryError))
                {
                    SetManualWheelStatus(statusText, "装配失败：" + bearingGeometryError, true);
                    return;
                }
                if (!ShaftAssemblyLinks.TryComputeCycloidNeedlePlacement(
                    distance,
                    face,
                    geometryWidth,
                    bearingWidth,
                    out _,
                    out _,
                    out string needlePlacementError))
                {
                    SetManualWheelStatus(statusText, "装配失败：" + needlePlacementError, true);
                    return;
                }
                if (!TryValidateManualWheelPlacement(distance, face, geometryWidth, out string placementError))
                {
                    SetManualWheelStatus(statusText, "装配失败：" + placementError, true);
                    return;
                }
                request = new ShaftAssemblyRequest
                {
                    Page = fixedCycloid,
                    PageId = fixedCycloid.mID,
                    AssembleDistance = distance,
                    AssembleFaceType = face,
                    YDirectionOffset = yOffset,
                    HasYDirectionOffset = true,
                    HasOrientation = false,
                    GeometryDiameter = tipDiameter,
                    GeometryWidth = geometryWidth,
                    CycloidRootDiameter = rootDiameter
                };
            }

            if (!TryCommitGearOrCycloidAssembly(request, out string commitError, out string successMessage))
            {
                SetManualWheelStatus(statusText, "装配失败：" + commitError, true);
                return;
            }
            SetManualWheelStatus(statusText, successMessage, false);
            onMounted?.Invoke();
        }

        private bool TryValidateManualWheelPlacement(
            double distance,
            int face,
            double width,
            out string error)
        {
            error = string.Empty;
            if (face != CTANRVSet.AssembleLeftBaseNotation
                && face != CTANRVSet.AssembleMiddleBaseNotation
                && face != CTANRVSet.AssembleRightBaseNotation)
            {
                error = "请选择有效的定位面（左端面/中间点/右端面）。";
                return false;
            }
            if (!ShaftAssemblyLinks.IsFiniteCoordinate(distance))
            {
                error = "请输入有效的距左端距离（mm，有限数值）。";
                return false;
            }
            if (!ShaftAssemblyLinks.IsPositiveFinite(width))
            {
                error = "所选部件宽度无效，无法校验装配位置。";
                return false;
            }
            if (!TryGetStandardShaftLength(out double shaftLength))
            {
                error = "当前轴缺少有效轴段长度，无法校验装配位置。";
                return false;
            }
            if (!TryComputeStandardTaperedInterval(
                distance,
                face,
                width,
                out double start,
                out double end,
                out string intervalError))
            {
                error = "定位参数无效（" + intervalError + "）；请检查定位面与距左端距离。";
                return false;
            }
            double tolerance = 1e-6d * Math.Max(1d, shaftLength);
            if (start < -tolerance || end > shaftLength + tolerance)
            {
                error = "定位超出轴长范围（轴长 " + AxisSectionInput.FormatNumber(shaftLength)
                    + " mm，占用区间 [" + AxisSectionInput.FormatNumber(start) + "，"
                    + AxisSectionInput.FormatNumber(end)
                    + "] mm）；请调整定位面或距左端距离。";
                return false;
            }
            return true;
        }

        private static bool TryReadManualWheelFace(ComboBox faceSelector, out int face)
        {
            face = 0;
            if (faceSelector == null)
                return false;
            if (faceSelector.SelectedItem is ComboBoxItem selectedItem && selectedItem.Tag is int itemFace)
            {
                if (itemFace == CTANRVSet.AssembleLeftBaseNotation
                    || itemFace == CTANRVSet.AssembleMiddleBaseNotation
                    || itemFace == CTANRVSet.AssembleRightBaseNotation)
                {
                    face = itemFace;
                    return true;
                }
            }
            if (faceSelector.SelectedValue is int selectedFace
                && (selectedFace == CTANRVSet.AssembleLeftBaseNotation
                    || selectedFace == CTANRVSet.AssembleMiddleBaseNotation
                    || selectedFace == CTANRVSet.AssembleRightBaseNotation))
            {
                face = selectedFace;
                return true;
            }
            switch (faceSelector.SelectedIndex)
            {
                case 0:
                    face = CTANRVSet.AssembleLeftBaseNotation;
                    return true;
                case 1:
                    face = CTANRVSet.AssembleMiddleBaseNotation;
                    return true;
                case 2:
                    face = CTANRVSet.AssembleRightBaseNotation;
                    return true;
                default:
                    return false;
            }
        }

        private static int ReadManualWheelSourceFace(CTANBasicContentPageObj source)
        {
            if (source?.mDataStorageDict != null
                && ShaftAssemblyLinks.TryGetDictValue(source.mDataStorageDict, "定位面", out double rawFace))
            {
                double rounded = Math.Round(rawFace);
                if (Math.Abs(rawFace - rounded) <= 1e-6d)
                {
                    int face = (int)rounded;
                    if (face == CTANRVSet.AssembleLeftBaseNotation
                        || face == CTANRVSet.AssembleMiddleBaseNotation
                        || face == CTANRVSet.AssembleRightBaseNotation)
                    {
                        return face;
                    }
                }
            }
            return CTANRVSet.AssembleLeftBaseNotation;
        }

        private static string ReadManualWheelSourceNumberText(
            CTANBasicContentPageObj source,
            string key,
            string fallback)
        {
            if (source?.mDataStorageDict != null
                && ShaftAssemblyLinks.TryGetDictValue(source.mDataStorageDict, key, out double value))
            {
                return AxisSectionInput.FormatNumber(value);
            }
            return fallback;
        }

        private static string ResolveManualWheelSourceName(CTANBasicContentPageObj source)
        {
            if (source == null)
                return "未选择部件";
            string? header = source.mTreeViewItem?.Header?.ToString();
            if (!string.IsNullOrWhiteSpace(header))
                return header!.Trim();
            string dataKey = source.GetDataKey();
            if (!string.IsNullOrWhiteSpace(dataKey))
                return dataKey.Trim();
            return source is CTANInvGear ? "齿轮" : source is CTANCycloidPinion ? "摆线轮" : "部件";
        }

        private static string BuildManualWheelSourceSummary(CTANBasicContentPageObj source)
        {
            if (source is CTANInvGear gear)
            {
                if (ShaftAssemblyLinks.TryValidateGearGeometry(gear, out double diameter, out double width, out _))
                {
                    return "齿轮 · 齿顶圆直径 " + AxisSectionInput.FormatNumber(diameter)
                        + " mm · 齿宽 " + AxisSectionInput.FormatNumber(width) + " mm";
                }
                return "齿轮 · 几何参数不完整，请先在齿轮参数页补全。";
            }
            if (source is CTANCycloidPinion pinion)
            {
                if (ShaftAssemblyLinks.TryValidateCycloidGeometry(
                    pinion,
                    out double tipDiameter,
                    out double rootDiameter,
                    out double width,
                    out _))
                {
                    return "摆线轮 · 顶圆直径 " + AxisSectionInput.FormatNumber(tipDiameter)
                        + " mm · 根圆直径 " + AxisSectionInput.FormatNumber(rootDiameter)
                        + " mm · 齿宽 " + AxisSectionInput.FormatNumber(width) + " mm";
                }
                return "摆线轮 · 几何参数不完整，请先在摆线轮参数页补全。";
            }
            return "仅支持固定齿轮或固定摆线轮。";
        }

        private void SetManualWheelStatus(TextBlock statusText, string message, bool isError)
        {
            string text = message ?? string.Empty;
            if (statusText != null)
            {
                statusText.Text = text;
                statusText.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    isError ? "ShellAccentBrush" : "ShellMutedBrush");
            }
            SetAxisInputStatus(text, isError);
        }

        private static TextBlock CreateManualPanelTitle(string text)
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

        private static TextBlock CreateManualFieldLabel(string text)
        {
            var label = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.FontSizeProperty, "ShellParamLabelFontSize");
            label.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            return label;
        }

        private static TextBlock CreateManualHint(string text)
        {
            var hint = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap
            };
            hint.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            hint.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            return hint;
        }

        private static Border CreateManualCardBorder()
        {
            var border = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(10, 8, 10, 8)
            };
            border.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            return border;
        }

        private static TextBox CreateManualInputTextBox(string name, string automationName)
        {
            var textBox = new TextBox
            {
                Name = name,
                MinWidth = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 2, 6, 2),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            textBox.SetResourceReference(Control.FontSizeProperty, "ShellInputValueFontSize");
            textBox.SetResourceReference(Control.ForegroundProperty, "ShellInkBrush");
            textBox.SetResourceReference(Control.BackgroundProperty, "ShellSurfaceBrush");
            textBox.SetResourceReference(Control.BorderBrushProperty, "ShellLineBrush");
            textBox.SetResourceReference(TextBoxBase.CaretBrushProperty, "ShellAccentBrush");
            textBox.SetResourceReference(FrameworkElement.MinHeightProperty, "ShellInputMinHeight");
            AutomationProperties.SetName(textBox, automationName);
            ShellNumericInput.EnsureNumericTextBox(textBox);
            return textBox;
        }

        private static FrameworkElement WrapManualPanelScroll(UIElement content)
        {
            var panel = new Border
            {
                Child = content,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(10, 8, 10, 10),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            panel.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");
            panel.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Content = panel
            };
            return scroll;
        }

        private bool TryCommitGearOrCycloidAssembly(
            ShaftAssemblyRequest? request,
            out string error,
            out string successMessage)
        {
            error = string.Empty;
            successMessage = string.Empty;
            if (request == null || request.Page == null)
            {
                error = "缺少装配请求数据。";
                return false;
            }

            CTANRVSet? root = ParentCrankShaft?.mBelongedSet;
            CTANCrankShaftSystem? sys =
                ParentCrankShaft?.ParentCrankShaftSystem ?? root?.mCrankShaftSystem;
            if (root == null || sys == null)
            {
                error = "当前没有可用的曲轴系。";
                return false;
            }
            if (currentShaft == null)
            {
                error = "请先插入轴段后再装配零部件。";
                return false;
            }

            string validationError =
                ShaftAssemblyLinks.ValidateGearOrCycloidSelection(request.Page, root, sys, currentShaft) ?? string.Empty;
            if (!string.IsNullOrEmpty(validationError))
            {
                error = validationError;
                return false;
            }

            if (request.Page is CTANInvGear fixedGear)
            {
                int fixedIndex = ShaftAssemblyLinks.FindFixedGearIndex(root, fixedGear);
                if (fixedIndex < 0)
                {
                    error = "未找到对应的固定齿轮对象。";
                    return false;
                }

                DrawGear gear = new DrawGear();
                gear.DefineFromArray(new object[]
                {
                    request.GeometryDiameter,
                    request.GeometryWidth,
                    request.AssembleDistance,
                    request.YDirectionOffset,
                    request.AssembleFaceType
                });

                ShaftAssemblyLinks.ApplyGearRequestToPage(fixedGear, request);
                CTANInvGear? gearAlias = ShaftAssemblyLinks.EnsureGearShaftAlias(
                    fixedGear,
                    fixedIndex,
                    root,
                    sys);
                if (gearAlias == null)
                {
                    error = "无法创建曲轴侧齿轮别名。";
                    return false;
                }
                // 固定主模型只共享参数字典/输入页，不重挂树节点；轴侧别名持有自己的树节点/registry/CanvasGraphic。
                ShaftAssemblyLinks.ClearCanvasGraphic(fixedGear);
                ShaftAssemblyLinks.DetachPageAssembly(fixedGear, root, sys);
                gearAlias.CanvasGraphic = gear;
                currentShaft.Gears.Add(gear);
                ShaftAssemblyLinks.RenumberShaftComponents(currentShaft);
                ShaftAssemblyLinks.EnsureRegistered(gearAlias, sys);
                ShaftAssemblyLinks.AssignPageToShaft(gearAlias, sys);
                CompleteShaftAssemblyMutation();
                successMessage = "已装配齿轮到当前轴。";
                return true;
            }

            if (request.Page is CTANCycloidPinion fixedCycloid)
            {
                int cycloidIndex = ShaftAssemblyLinks.FindFixedCycloidIndex(root, fixedCycloid);
                if (cycloidIndex < 0)
                {
                    error = "未找到对应的固定摆线轮对象。";
                    return false;
                }
                CTANSlewingBearing[]? slewingList = root.mCycloidGearPair?.mSlewingBearingList;
                if (slewingList == null || cycloidIndex >= slewingList.Length || slewingList[cycloidIndex] == null)
                {
                    error = "未找到摆线轮对应的滚针轴承对象。";
                    return false;
                }
                CTANSlewingBearing fixedSlewing = slewingList[cycloidIndex];
                if (!ShaftAssemblyLinks.TryValidateSlewingBearingGeometry(
                    fixedSlewing,
                    out double bearingInner,
                    out double bearingOuter,
                    out double bearingWidth,
                    out string bearingGeometryError))
                {
                    error = bearingGeometryError;
                    return false;
                }
                if (!ShaftAssemblyLinks.TryComputeCycloidNeedlePlacement(
                    request.AssembleDistance,
                    request.AssembleFaceType,
                    request.GeometryWidth,
                    bearingWidth,
                    out int bearingFace,
                    out double bearingDistance,
                    out string placementError))
                {
                    error = placementError;
                    return false;
                }

                DrawBearing needleBearing = new DrawBearing();
                needleBearing.YDirectionOffset = request.YDirectionOffset;
                needleBearing.DefineFromArray(new object[]
                {
                    "滚针轴承",
                    bearingFace,
                    bearingDistance,
                    bearingInner,
                    bearingOuter,
                    bearingWidth
                });

                DrawCycloidWheel cycloidWheel = new DrawCycloidWheel();
                cycloidWheel.DefineFromArray(new object[]
                {
                    request.GeometryDiameter,
                    request.GeometryWidth,
                    request.AssembleDistance,
                    request.YDirectionOffset,
                    request.AssembleFaceType,
                    request.CycloidRootDiameter,
                    bearingOuter
                });

                ShaftAssemblyLinks.ApplyCycloidRequestToPage(
                    fixedCycloid,
                    fixedSlewing,
                    request,
                    bearingFace,
                    bearingDistance);
                ShaftAssemblyLinks.EnsureCycloidShaftAliases(
                    fixedCycloid,
                    fixedSlewing,
                    cycloidIndex,
                    root,
                    sys,
                    out CTANCycloidPinion? cycloidAlias,
                    out CTANSlewingBearing? slewingAlias);
                if (cycloidAlias == null || slewingAlias == null)
                {
                    error = "无法创建曲轴侧摆线轮/滚针轴承别名。";
                    return false;
                }
                // 固定主模型只共享参数字典/输入页，不重挂树节点；轴侧别名持有自己的树节点/registry/CanvasGraphic。
                ShaftAssemblyLinks.ClearCanvasGraphic(fixedCycloid);
                ShaftAssemblyLinks.DetachPageAssembly(fixedCycloid, root, sys);
                ShaftAssemblyLinks.ClearCanvasGraphic(fixedSlewing);
                ShaftAssemblyLinks.DetachPageAssembly(fixedSlewing, root, sys);
                cycloidAlias.CanvasGraphic = cycloidWheel;
                slewingAlias.CanvasGraphic = needleBearing;
                currentShaft.Bearings.Add(needleBearing);
                currentShaft.CycloidWheels.Add(cycloidWheel);
                ShaftAssemblyLinks.RenumberShaftComponents(currentShaft);
                ShaftAssemblyLinks.EnsureRegistered(cycloidAlias, sys);
                ShaftAssemblyLinks.EnsureRegistered(slewingAlias, sys);
                ShaftAssemblyLinks.AssignPageToShaft(cycloidAlias, sys);
                ShaftAssemblyLinks.AssignPageToShaft(slewingAlias, sys);
                CompleteShaftAssemblyMutation();
                successMessage = "已装配摆线轮及配套滚针轴承到当前轴。";
                return true;
            }

            error = "所选零部件类型不受支持。";
            return false;
        }

        private static int FindReferenceIndex<T>(IList<T>? list, T? target) where T : class
        {
            if (list == null || target == null)
                return -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target))
                    return i;
            }
            return -1;
        }

        #endregion
    }
}
