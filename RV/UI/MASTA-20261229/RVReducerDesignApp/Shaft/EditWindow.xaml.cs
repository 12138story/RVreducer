using RVReducerDesignApp;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RWPF
{
    /// <summary>
    /// EditWindow.xaml 的交互逻辑
    /// </summary>
    public partial class EditWindow : Window
    {
        public List<DrawAxisDimension> UpdatedDimensions { get; private set; }
        public int axisIndex { get; set; }

        private int originalBaseIndex = -1;
        private double nonEccentricDefaultPhase = AxisSectionInput.DefaultNonEccentricPhase;
        private DrawAxisDimension? originalSnapshot;

        public EditWindow(List<DrawAxisDimension> initialDimensions)
        {
            InitializeComponent();
            EnsureNumericInputs();
            PreviewKeyDown += EditWindow_PreviewKeyDown;
            if (initialDimensions != null && initialDimensions.Count > 0 && initialDimensions[0] != null)
            {
                LoadDimension(initialDimensions[0]);
            }
            UpdateInputEnableStates();
        }

        private void EnsureNumericInputs()
        {
            ShellNumericInput.EnsureNumericTextBox(Plongtextbox);
            ShellNumericInput.EnsureNumericTextBox(Pinterdiametertextbox);
            ShellNumericInput.EnsureNumericTextBox(Poutterdiametertextbox);
            ShellNumericInput.EnsureNumericTextBox(Pmininterdiametertextbox);
            ShellNumericInput.EnsureNumericTextBox(Pminouterdiametertextbox);
            ShellNumericInput.EnsureNumericTextBox(Peccentricdiametertextbox);
            ShellNumericInput.EnsureNumericTextBox(Pphasetextbox);
        }

        public EditWindow(DrawAxisDimension initialDimension)
            : this(initialDimension == null
                ? new List<DrawAxisDimension>()
                : new List<DrawAxisDimension> { initialDimension })
        {
        }

        private void LoadDimension(DrawAxisDimension dimension)
        {
            originalSnapshot = CloneSnapshot(dimension);
            int resolvedIndex = originalSnapshot.OriginalIndex >= 0 ? originalSnapshot.OriginalIndex : originalSnapshot.BaseIndex;
            axisIndex = resolvedIndex;
            originalBaseIndex = originalSnapshot.BaseIndex >= 0 ? originalSnapshot.BaseIndex : resolvedIndex;
            nonEccentricDefaultPhase = (double.IsNaN(originalSnapshot.Phase) || double.IsInfinity(originalSnapshot.Phase))
                ? AxisSectionInput.DefaultNonEccentricPhase
                : originalSnapshot.Phase;

            // 完整回填 15 个输入字段（不修改传入对象）
            Plongtextbox.Text = AxisSectionInput.FormatNumber(originalSnapshot.BaseWidth);
            Pinterdiametertextbox.Text = AxisSectionInput.FormatNumber(originalSnapshot.BaseInnerDiameter);
            Poutterdiametertextbox.Text = AxisSectionInput.FormatNumber(originalSnapshot.BaseOuterDiameter);
            Pinterdiametercheckbox.IsChecked = originalSnapshot.IsInnerTapered;
            Pouterdiametercheckbox.IsChecked = originalSnapshot.IsOuterTapered;
            Pmininterdiametertextbox.Text = AxisSectionInput.FormatNumber(originalSnapshot.SmallEndInnerDiameter);
            Pminouterdiametertextbox.Text = AxisSectionInput.FormatNumber(originalSnapshot.SmallEndOuterDiameter);
            PdirectioninnerL.IsChecked = originalSnapshot.IsDirectionInnerLChecked;
            PdirectioninnerR.IsChecked = originalSnapshot.IsDirectionInnerRChecked;
            PdirectionouterL.IsChecked = originalSnapshot.IsDirectionOuterLChecked;
            PdirectionouterR.IsChecked = originalSnapshot.IsDirectionOuterRChecked;
            Peccentricshaftcheckbox.IsChecked = originalSnapshot.IsPeccentricshaft;
            Peccentricdiametertextbox.Text = AxisSectionInput.FormatNumber(originalSnapshot.EccentricDiameter);
            Pphasetextbox.Text = AxisSectionInput.FormatNumber(originalSnapshot.Phase);
            UpdateInputEnableStates();
        }

        private static DrawAxisDimension CloneSnapshot(DrawAxisDimension source)
        {
            return new DrawAxisDimension
            {
                BaseWidth = source.BaseWidth,
                BaseInnerDiameter = source.BaseInnerDiameter,
                BaseOuterDiameter = source.BaseOuterDiameter,
                IsInnerTapered = source.IsInnerTapered,
                IsOuterTapered = source.IsOuterTapered,
                SmallEndInnerDiameter = source.SmallEndInnerDiameter,
                SmallEndOuterDiameter = source.SmallEndOuterDiameter,
                IsDirectionInnerLChecked = source.IsDirectionInnerLChecked,
                IsDirectionInnerRChecked = source.IsDirectionInnerRChecked,
                IsDirectionOuterLChecked = source.IsDirectionOuterLChecked,
                IsDirectionOuterRChecked = source.IsDirectionOuterRChecked,
                IsPeccentricshaft = source.IsPeccentricshaft,
                EccentricDiameter = source.EccentricDiameter,
                Phase = source.Phase,
                SectionType = source.SectionType,
                BaseOffsetX = source.BaseOffsetX,
                BaseOffsetY = source.BaseOffsetY,
                BaseFace = source.BaseFace,
                cPolygonType = source.cPolygonType,
                BaseIndex = source.BaseIndex,
                OriginalIndex = source.OriginalIndex,
                CurrentLength = source.CurrentLength,
                FillShape = source.FillShape
            };
        }

        private void UpdateInputEnableStates()
        {
            bool innerTapered = Pinterdiametercheckbox.IsChecked == true;
            PdirectioninnerL.IsEnabled = innerTapered;
            PdirectioninnerR.IsEnabled = innerTapered;
            Pmininterdiametertextbox.IsEnabled = innerTapered;

            bool outerTapered = Pouterdiametercheckbox.IsChecked == true;
            PdirectionouterL.IsEnabled = outerTapered;
            PdirectionouterR.IsEnabled = outerTapered;
            Pminouterdiametertextbox.IsEnabled = outerTapered;

            bool eccentric = Peccentricshaftcheckbox.IsChecked == true;
            Pphasetextbox.IsEnabled = eccentric;
            Peccentricdiametertextbox.IsEnabled = eccentric;
        }

        private void SetStatus(string message, bool isError)
        {
            if (AxisInputStatus == null)
                return;
            AxisInputStatus.Text = message;
            AxisInputStatus.SetResourceReference(
                TextBlock.ForegroundProperty,
                isError ? "ShellAccentBrush" : "ShellMutedBrush");
        }

        private void CloseWithResult(bool result)
        {
            try
            {
                DialogResult = result;
            }
            catch (InvalidOperationException)
            {
                // 非模态直接实例化（例如自动化探针）时，退化为关闭窗口。
                Close();
            }
        }

        private void Peditbutton_Click(object sender, RoutedEventArgs e)
        {
            bool isInnerTapered = Pinterdiametercheckbox.IsChecked == true;
            bool isOuterTapered = Pouterdiametercheckbox.IsChecked == true;
            bool isPeccentricshaft = Peccentricshaftcheckbox.IsChecked == true;

            bool accepted;
            AxisSectionInputValues values;
            string error;
            if (originalSnapshot != null)
            {
                accepted = AxisSectionInput.TryUpdate(
                    originalSnapshot,
                    Plongtextbox.Text,
                    Pinterdiametertextbox.Text,
                    Poutterdiametertextbox.Text,
                    isInnerTapered,
                    Pmininterdiametertextbox.Text,
                    PdirectioninnerL.IsChecked == true,
                    PdirectioninnerR.IsChecked == true,
                    isOuterTapered,
                    Pminouterdiametertextbox.Text,
                    PdirectionouterL.IsChecked == true,
                    PdirectionouterR.IsChecked == true,
                    isPeccentricshaft,
                    Peccentricdiametertextbox.Text,
                    Pphasetextbox.Text,
                    nonEccentricDefaultPhase,
                    out values,
                    out error);
            }
            else
            {
                accepted = AxisSectionInput.TryCreate(
                    Plongtextbox.Text,
                    Pinterdiametertextbox.Text,
                    Poutterdiametertextbox.Text,
                    isInnerTapered,
                    Pmininterdiametertextbox.Text,
                    PdirectioninnerL.IsChecked == true,
                    PdirectioninnerR.IsChecked == true,
                    isOuterTapered,
                    Pminouterdiametertextbox.Text,
                    PdirectionouterL.IsChecked == true,
                    PdirectionouterR.IsChecked == true,
                    isPeccentricshaft,
                    Peccentricdiametertextbox.Text,
                    Pphasetextbox.Text,
                    nonEccentricDefaultPhase,
                    out values,
                    out error);
            }
            if (!accepted)
            {
                SetStatus(error, true);
                return;
            }

            int targetIndex = axisIndex >= 0 ? axisIndex : (originalBaseIndex >= 0 ? originalBaseIndex : 0);
            DrawAxisDimension updatedDimension = values.ToDrawAxisDimension(targetIndex);
            if (originalSnapshot != null)
            {
                updatedDimension.BaseIndex = originalSnapshot.BaseIndex;
                updatedDimension.OriginalIndex = originalSnapshot.OriginalIndex;
                updatedDimension.BaseOffsetX = originalSnapshot.BaseOffsetX;
                updatedDimension.BaseOffsetY = originalSnapshot.BaseOffsetY;
                updatedDimension.BaseFace = originalSnapshot.BaseFace;
                updatedDimension.cPolygonType = originalSnapshot.cPolygonType;
                updatedDimension.CurrentLength = originalSnapshot.CurrentLength;
                updatedDimension.FillShape = originalSnapshot.FillShape;
            }
            else if (originalBaseIndex >= 0)
                updatedDimension.BaseIndex = originalBaseIndex;

            UpdatedDimensions = new List<DrawAxisDimension> { updatedDimension };
            CloseWithResult(true);
        }

        private void Pcancelbutton_Click(object sender, RoutedEventArgs e)
        {
            CloseWithResult(false);
        }

        private void EditWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CloseWithResult(false);
            }
        }

        /// <summary>
        /// <!-- 锥形外径 CheckBox -->
        /// </summary>
        private void Pouterdiametercheckbox_Checked(object sender, RoutedEventArgs e)
        {
            UpdateInputEnableStates();
        }

        private void Pouterdiametercheckbox_Unchecked(object sender, RoutedEventArgs e)
        {
            UpdateInputEnableStates();
        }

        /// <summary>
        /// <!-- 锥形内径 CheckBox -->
        /// </summary>
        private void Pinterdiametercheckbox_Checked(object sender, RoutedEventArgs e)
        {
            UpdateInputEnableStates();
        }

        private void Pinterdiametercheckbox_Unchecked(object sender, RoutedEventArgs e)
        {
            UpdateInputEnableStates();
        }

        /// <summary>
        /// <!-- 偏心距 CheckBox -->
        /// </summary>
        private void Peccentricshaftcheckbox_Checked(object sender, RoutedEventArgs e)
        {
            UpdateInputEnableStates();
        }

        private void Peccentricshaftcheckbox_Unchecked(object sender, RoutedEventArgs e)
        {
            UpdateInputEnableStates();
        }
    }
}
