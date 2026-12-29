using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    public partial class MainWindow
    {
        private Grid? mCompactWorkspace;
        private Border? mCompactOverview;
        private StackPanel? mCompactOverviewBody;
        private TextBlock? mCompactPropertyTitle;
        private TextBlock? mCompactSummaryTitle;
        private Button? mCompactToggle;
        private CTANRVSet? mCompactRoot;
        private string? mCompactModule;
        private bool mCompactRefreshing;
        private bool mCompactOverviewHidden;
        private double mCompactOverviewFraction = 0.30;
        private bool mCompactUserSized;
        private readonly List<(TextBlock Text, Func<string> Value)> mCompactValues = new();

        private void InitializeCompactWorkspace()
        {
            mInputTab.Content = null;
            mCompactWorkspace = new Grid { Margin = new Thickness(5, 4, 5, 4) };
            mCompactWorkspace.ColumnDefinitions.Add(new ColumnDefinition());
            mCompactWorkspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            mCompactWorkspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(540) });
            mCompactOverviewBody = new StackPanel { Margin = new Thickness(10, 8, 10, 10) };
            mCompactSummaryTitle = CompactText("对象总览", true);
            var summaryDock = new DockPanel();
            summaryDock.Children.Add(mCompactSummaryTitle);
            var summaryPanel = new DockPanel();
            var summaryHeader = CompactHeading(summaryDock); DockPanel.SetDock(summaryHeader, Dock.Top);
            summaryPanel.Children.Add(summaryHeader);
            summaryPanel.Children.Add(new ScrollViewer { Content = mCompactOverviewBody,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            mCompactOverview = CompactFrame(summaryPanel);
            mCompactWorkspace.Children.Add(mCompactOverview);

            var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch,
                ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
            splitter.SetResourceReference(BackgroundProperty, "ShellLineBrush");
            Grid.SetColumn(splitter, 1); mCompactWorkspace.Children.Add(splitter);
            splitter.DragCompleted += (_, _) => CaptureCompactColumnWidth();

            var propertyPanel = new DockPanel();
            var heading = new DockPanel();
            mCompactToggle = new Button { Content = "收起总览", Padding = new Thickness(5, 2, 5, 2), ToolTip = "为原有参数页提供完整宽度" };
            mCompactToggle.SetResourceReference(StyleProperty, "ShellToolButtonStyle");
            AutomationProperties.SetAutomationId(mCompactToggle, "CompactOverviewToggle");
            mCompactToggle.Click += (_, _) => { mCompactOverviewHidden = !mCompactOverviewHidden; FitCompactColumns(true); };
            DockPanel.SetDock(mCompactToggle, Dock.Right); heading.Children.Add(mCompactToggle);
            mCompactPropertyTitle = CompactText("对象属性", true); heading.Children.Add(mCompactPropertyTitle);
            var propertyHeader = CompactHeading(heading); DockPanel.SetDock(propertyHeader, Dock.Top);
            propertyPanel.Children.Add(propertyHeader); propertyPanel.Children.Add(mInputPage);
            var propertyFrame = CompactFrame(propertyPanel); Grid.SetColumn(propertyFrame, 2);
            mCompactWorkspace.Children.Add(propertyFrame);
            mCompactWorkspace.SizeChanged += (_, _) => FitCompactColumns(false);
            mInputTab.Content = mCompactWorkspace;
        }

        private static TextBlock CompactText(string text, bool bold = false)
        {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            block.SetResourceReference(TextBlock.FontSizeProperty, "ShellAuxFontSize");
            block.SetResourceReference(TextBlock.ForegroundProperty, "ShellInkBrush");
            return block;
        }
        private static Border CompactFrame(UIElement content)
        {
            var frame = new Border { Child = content, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) };
            frame.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            frame.SetResourceReference(Border.BackgroundProperty, "ShellSurfaceBrush");
            return frame;
        }
        private static Border CompactHeading(UIElement content)
        {
            var frame = new Border { Child = content, Padding = new Thickness(9, 5, 9, 5), BorderThickness = new Thickness(0, 0, 0, 1) };
            frame.SetResourceReference(Border.BackgroundProperty, "ShellSoftBrush");
            frame.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            return frame;
        }

        private void FitCompactColumns(bool resetWidth)
        {
            if (mCompactWorkspace == null) return;
            bool shaft = mCurrentShellModule?.Id == "shaft";
            double scale = UiAppearanceManager.Current.Scale;
            double available = Math.Max(0, mCompactWorkspace.ActualWidth - 5);
            bool narrow = available > 0 && available < 800 * scale;
            bool hidden = shaft || mCompactOverviewHidden || narrow;
            mCompactOverview!.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
            mCompactWorkspace.Children[1].Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
            var left = mCompactWorkspace.ColumnDefinitions[0]; var right = mCompactWorkspace.ColumnDefinitions[2];
            left.MinWidth = hidden ? 0 : 280 * scale;
            mCompactWorkspace.ColumnDefinitions[1].Width = new GridLength(hidden ? 0 : 5);
            var propertyFrame = (Border)mCompactWorkspace.Children[2];
            ((DockPanel)propertyFrame.Child).Children[0].Visibility = shaft ? Visibility.Collapsed : Visibility.Visible;
            right.MinWidth = hidden ? 0 : 520 * scale;
            if (hidden)
            {
                left.Width = new GridLength(0);
                right.Width = new GridLength(1, GridUnitType.Star);
            }
            else
            {
                // Summary has a bounded reading width; the editor receives all remaining
                // space, including when the window grows after first opening.
                double max = Math.Max(left.MinWidth, Math.Min(available * 0.45, available - right.MinWidth));
                double requested = available * mCompactOverviewFraction;
                if (!mCompactUserSized) requested = Math.Min(requested, 430 * scale);
                left.Width = new GridLength(Math.Clamp(requested, left.MinWidth, max));
                right.Width = new GridLength(1, GridUnitType.Star);
            }
            mCompactToggle!.Content = narrow ? "总览已自动收起" : mCompactOverviewHidden ? "展开总览" : "收起总览";
            mCompactToggle.IsEnabled = !narrow;
        }

        private void CaptureCompactColumnWidth()
        {
            if (mCompactWorkspace == null || mCompactOverview?.IsVisible != true) return;
            double available = mCompactWorkspace.ActualWidth - 5;
            if (available > 0)
            {
                mCompactOverviewFraction = Math.Clamp(mCompactWorkspace.ColumnDefinitions[0].ActualWidth / available, 0.15, 0.45);
                mCompactUserSized = true;
            }
            FitCompactColumns(false);
        }

        private void RefreshCompactWorkspace()
        {
            if (mCompactWorkspace == null || !mShellNavigationInitialized || mCurrentShellModule == null || mCompactRefreshing) return;
            mCompactRefreshing = true;
            try
            {
                string module = mCurrentShellModule.Id;
                if (!ReferenceEquals(mCompactRoot, mRVElementSet) || mCompactModule != module)
                {
                    mCompactRoot = mRVElementSet; mCompactModule = module;
                    BuildCompactOverview(module); FitCompactColumns(true);
                }
                else FitCompactColumns(false);
                mCompactPropertyTitle!.Text = "对象属性 · " + (mSelectedPageObject == null ? "未选择" : ShellNavigationCatalog.GetDisplayName(mRVElementSet, mSelectedPageObject));
                foreach (var field in mCompactValues) field.Text.Text = field.Value();
                RefreshCompactComparisonSelection();
            }
            finally { mCompactRefreshing = false; }
        }

        private static string CompactValue(CTANBasicContentPageObj page, string key)
        {
            return page.mDataStorageDict.TryGetValue(key, out var value) && double.IsFinite(value.Value)
                ? value.Value.ToString("0.####", CultureInfo.CurrentCulture) : "—";
        }
        private void CompactNote(string text)
        {
            var note = CompactText(text); note.Margin = new Thickness(0, 5, 0, 12);
            note.SetResourceReference(TextBlock.ForegroundProperty, "ShellMutedBrush");
            mCompactOverviewBody!.Children.Add(note);
        }
        private void CompactSection(string text)
        {
            var heading = CompactText(text, true); heading.Margin = new Thickness(0, 10, 0, 6);
            mCompactOverviewBody!.Children.Add(heading);
        }
        private void CompactRow(string label, Func<string> value)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 1) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var title = CompactText(label); title.Margin = new Thickness(7, 7, 5, 7); grid.Children.Add(title);
            var data = CompactText(value()); data.HorizontalAlignment = HorizontalAlignment.Right; data.Margin = new Thickness(3, 7, 7, 7);
            Grid.SetColumn(data, 1); grid.Children.Add(data);
            mCompactValues.Add((data, value));
            var border = new Border { Child = grid, BorderThickness = new Thickness(0, 0, 0, 1) };
            border.SetResourceReference(Border.BorderBrushProperty, "ShellLineBrush");
            mCompactOverviewBody!.Children.Add(border);
        }
        private void CompactSelect(string label, string module, CTANBasicContentPageObj target, Action? action = null)
        {
            var button = new Button { Content = label, HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(7, 5, 7, 5) };
            button.SetResourceReference(StyleProperty, "ShellToolButtonStyle");
            button.SetResourceReference(Control.BorderBrushProperty, "ShellLineBrush");
            button.SetResourceReference(Control.BackgroundProperty, "ShellSoftBrush");
            AutomationProperties.SetAutomationId(button, "WorkspaceSelect/" + label);
            button.Click += (_, _) => { if (action != null) action(); else OpenShellModule(module, target, true, routeToAssembly: false); };
            mCompactOverviewBody!.Children.Add(button);
        }

        private void BuildCompactOverview(string module)
        {
            mCompactOverviewBody!.Children.Clear(); mCompactValues.Clear(); mCompactComparisonColumns.Clear();
            var rv = mRVElementSet;
            if (module == "gear")
            {
                mCompactSummaryTitle!.Text = "渐开线齿轮副 · 参数对比";
                BuildGearComparisonOverview();
            }
            else if (module == "cycloid")
            {
                mCompactSummaryTitle!.Text = "摆线针轮副 · 对象总览";
                CompactNote("针轮、摆线轮及配套支承沿用原有对象；装配引用共用参数。");
                var pair = rv.mCycloidGearPair;
                CompactSelect("摆线针轮副共用参数", module, pair);
                CompactSection("针轮"); CompactRow("齿数", () => CompactValue(pair.mGear, "齿数"));
                CompactRow("滚针半径 / mm", () => CompactValue(pair.mGear, "滚针半径"));
                CompactSelect("针轮", module, pair.mGear);
                for (int i = 0; i < pair.mCycloidPinionList.Length; i++)
                {
                    int side = i; var wheel = pair.mCycloidPinionList[i]; string title = "摆线轮 " + (i == 0 ? "A" : "B");
                    CompactSection(title); CompactRow("齿数 / 齿宽 mm", () => CompactValue(wheel, "齿数") + " / " + CompactValue(wheel, "设计齿宽"));
                    CompactSelect(title, module, wheel);
                    if (side < pair.mSlewingBearingList.Length) CompactSelect(title + " 配套滚针支承", module, pair.mSlewingBearingList[side]);
                }
            }
            else if (module == "main")
            {
                mCompactSummaryTitle!.Text = "主轴与支承 · 当前设计";
                CompactNote("在右侧设置设计条件、预览推荐和查看校核；左右寿命分别按本侧工况计算。");
                CompactSelect("设计条件与推荐", module, rv.mMainBearing);
                CompactSection("设计载荷 / 力矩");
                foreach (var key in new[] { "Fx", "Fy", "Fz", "Mx", "My", "Mz" })
                { string field = key; CompactRow(key, () => CompactValue(rv.mMainBearing, field)); }
                foreach (bool left in new[] { true, false })
                {
                    bool isLeft = left; string title = left ? "左主轴承" : "右主轴承";
                    CompactSection(title);
                    CompactRow("选型", () => rv.mMainBearing.GetMainBearingSide(isLeft)?.GetDataKey() ?? "未选型");
                    CompactRow("单侧寿命", () => rv.mMainBearing.GetMainBearingSide(isLeft)?.LifeDisplayText ?? "未计算");
                    CompactSelect(title + " · 选型与寿命", module, rv.mMainBearing, () => OpenMainBearingSide(isLeft));
                }
            }
            else
            {
                mCompactSummaryTitle!.Text = "整机 · 当前输入";
                CompactNote("当前工程的输出工况与传动参数。选择下方对象可查看和编辑对应部件。");
                CompactSection("输出工况");
                CompactRow("输出转速 / r/min", () => CompactValue(rv, "减速器输出转速"));
                CompactRow("输出力矩 / N·m", () => CompactValue(rv, "减速器输出力矩"));
                CompactSelect("渐开线齿轮副", "gear", rv.mInvGearPair);
                CompactSelect("摆线针轮副", "cycloid", rv.mCycloidGearPair);
                CompactSelect("曲轴系", "shaft", rv.mCrankShaftSystem);
                CompactSelect("主轴与支承", "main", rv.mMainBearing);
            }
        }
    }
}
