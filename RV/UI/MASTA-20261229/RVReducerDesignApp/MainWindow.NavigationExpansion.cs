using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RVReducerDesignApp
{
    /// <summary>Presentation state only; does not change the selected model object.</summary>
    public static class ShellNavigationBranch
    {
        public static readonly DependencyProperty HasChildrenProperty = DependencyProperty.RegisterAttached(
            "HasChildren", typeof(bool), typeof(ShellNavigationBranch), new PropertyMetadata(false));
        public static bool GetHasChildren(DependencyObject element) => (bool)element.GetValue(HasChildrenProperty);
        public static void SetHasChildren(DependencyObject element, bool value) => element.SetValue(HasChildrenProperty, value);
        public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.RegisterAttached(
            "IsExpanded", typeof(bool), typeof(ShellNavigationBranch), new PropertyMetadata(false));
        public static bool GetIsExpanded(DependencyObject element) => (bool)element.GetValue(IsExpandedProperty);
        public static void SetIsExpanded(DependencyObject element, bool value) => element.SetValue(IsExpandedProperty, value);
    }

    public partial class MainWindow
    {
        private readonly HashSet<string> mCollapsedNavigationModules = new(StringComparer.Ordinal);
        private bool mNavigationExpansionPending;
        private bool? mManualAxesExpanded;

        private void QueueNavigationExpansionRefresh()
        {
            if (mNavigationExpansionPending) return;
            mNavigationExpansionPending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                mNavigationExpansionPending = false;
                RefreshNavigationExpansion();
            }));
        }

        private void RefreshNavigationExpansion()
        {
            RefreshModelHierarchy();
        }

        private void SetNavigationExpanded(string moduleId, bool expanded)
        {
            if (expanded) mCollapsedNavigationModules.Remove(moduleId);
            else mCollapsedNavigationModules.Add(moduleId);
            RefreshNavigationExpansion();
        }

        private void ShellModule_ExpansionKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not RadioButton radio || radio.Tag is not string id
                || radio.IsChecked != true || !ShellNavigationBranch.GetHasChildren(radio)) return;
            if (e.Key == Key.Left || e.Key == Key.Right)
            {
                SetNavigationExpanded(id, e.Key == Key.Right);
                e.Handled = true;
            }
        }
    }
}
