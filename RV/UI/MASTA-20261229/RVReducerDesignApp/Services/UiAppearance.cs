using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace RVReducerDesignApp
{
    /// <summary>浅色 / 深色主题。</summary>
    public enum UiTheme
    {
        Light,
        Dark
    }

    /// <summary>字号档位：标准 100%、较大 112%、大 125%、特大 140%。</summary>
    public enum UiFontScale
    {
        Standard,
        Large112,
        Large125,
        ExtraLarge140
    }

    public readonly struct UiAppearanceState
    {
        public UiAppearanceState(UiTheme theme, UiFontScale fontScale)
            : this(theme, fontScale, UnitDisplayMode.Chinese)
        {
        }

        public UiAppearanceState(UiTheme theme, UiFontScale fontScale, UnitDisplayMode unitDisplayMode)
        {
            Theme = theme;
            FontScale = fontScale;
            UnitDisplayMode = unitDisplayMode;
        }

        public UiTheme Theme { get; }
        public UiFontScale FontScale { get; }
        public UnitDisplayMode UnitDisplayMode { get; }

        public static UiAppearanceState Default => new UiAppearanceState(UiTheme.Light, UiFontScale.Standard, UnitDisplayMode.Chinese);
        public double Scale => UiAppearanceManager.ScaleOf(FontScale);
        public string ThemeToken => Theme == UiTheme.Dark ? "dark" : "light";
        public string FontScaleToken => FontScale switch
        {
            UiFontScale.Large112 => "large112",
            UiFontScale.Large125 => "large125",
            UiFontScale.ExtraLarge140 => "extraLarge140",
            _ => "standard"
        };
        public string UnitDisplayToken => UnitDisplayMode == UnitDisplayMode.Symbol ? "symbol" : "chinese";
    }

    /// <summary>
    /// 仅负责界面外观：主题语义色、字号资源、单位显示模式以及工作副本内的 .ui-state/appearance.json 持久化。
    /// 不读写工程数据、原 AppData 或任何密钥/用户配置。
    /// </summary>
    public static class UiAppearanceManager
    {
        public const string StateDirectoryName = ".ui-state";
        public const string StateFileName = "appearance.json";
        public const string StateFileRelativePath = StateDirectoryName + "/" + StateFileName;

        private static readonly object sSyncRoot = new object();
        private static bool sInitialized;
        private static UiAppearanceState sCurrent = UiAppearanceState.Default;

        public static UiAppearanceState Current
        {
            get
            {
                lock (sSyncRoot)
                {
                    return sCurrent;
                }
            }
        }

        public static double ScaleOf(UiFontScale fontScale) => fontScale switch
        {
            UiFontScale.Large112 => 1.12,
            UiFontScale.Large125 => 1.25,
            UiFontScale.ExtraLarge140 => 1.40,
            _ => 1.0
        };

        /// <summary>
        /// 读取持久化外观并应用到应用资源。坏文件或缺失时回退标准浅色；不会因为读取而写文件。
        /// </summary>
        public static void Initialize()
        {
            UiAppearanceState state;
            lock (sSyncRoot)
            {
                if (!sInitialized)
                {
                    sInitialized = true;
                    sCurrent = TryLoadState() ?? UiAppearanceState.Default;
                }
                state = sCurrent;
            }
            ShellUnitDisplay.SetMode(state.UnitDisplayMode);
        }

        /// <summary>应用当前已加载的外观资源（幂等）。</summary>
        public static void ApplyCurrentResources()
        {
            UiAppearanceState state = Current;
            ShellUnitDisplay.SetMode(state.UnitDisplayMode);
            ApplyResources(state.Theme, ScaleOf(state.FontScale));
        }

        /// <summary>
        /// 应用并可选持久化外观设置。persist=false 时只更新当前界面。
        /// 返回 true 表示已应用且（未要求保存或保存成功）；返回 false 表示界面已应用但保存失败。
        /// </summary>
        public static bool Apply(UiTheme theme, UiFontScale fontScale, bool persist)
        {
            return Apply(theme, fontScale, Current.UnitDisplayMode, persist);
        }

        /// <summary>
        /// 应用并可选持久化主题、字号与单位显示模式；任一维度变化不丢失其他维度。
        /// </summary>
        public static bool Apply(UiTheme theme, UiFontScale fontScale, UnitDisplayMode unitDisplayMode, bool persist)
        {
            UiAppearanceState state = new UiAppearanceState(theme, fontScale, unitDisplayMode);
            return ApplyState(state, persist);
        }

        /// <summary>
        /// 只应用（并可选持久化）单位显示模式，保留当前主题与字号。
        /// </summary>
        public static bool ApplyUnitDisplayMode(UnitDisplayMode unitDisplayMode, bool persist = true)
        {
            UiAppearanceState current = Current;
            UiAppearanceState state = new UiAppearanceState(current.Theme, current.FontScale, unitDisplayMode);
            return ApplyState(state, persist);
        }

        private static bool ApplyState(UiAppearanceState state, bool persist)
        {
            lock (sSyncRoot)
            {
                sInitialized = true;
                sCurrent = state;
            }
            ShellUnitDisplay.SetMode(state.UnitDisplayMode);
            ApplyResources(state.Theme, ScaleOf(state.FontScale));
            if (!persist)
                return true;
            return TrySaveState(state);
        }

        private static Dictionary<string, object> BuildResources(UiTheme theme, double scale)
        {
            bool dark = theme == UiTheme.Dark;
            Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);

            void AddBrush(string key, string lightColor, string darkColor)
            {
                values[key] = Solid(dark ? darkColor : lightColor);
            }

            void AddDouble(string key, double baseValue)
            {
                values[key] = Math.Round(baseValue * scale, 2);
            }

            AddBrush("ShellBgBrush", "#F1F2F4", "#101A27");
            AddBrush("ShellWorkspaceBrush", "#F4F5F6", "#101A27");
            AddBrush("ShellSurfaceBrush", "#FFFFFF", "#172434");
            AddBrush("ShellSoftBrush", "#F6F7F8", "#1B2A3D");
            AddBrush("ShellLineBrush", "#D6DADF", "#2D4158");
            AddBrush("ShellLineStrongBrush", "#B8C0C8", "#3A4F68");
            AddBrush("ShellInkBrush", "#28343F", "#D5E3F1");
            AddBrush("ShellTextBrush", "#36434F", "#C4DDF0");
            AddBrush("ShellMutedBrush", "#65717C", "#94AABE");
            AddBrush("ShellSubtleBrush", "#7B8FA1", "#8BA5BB");
            AddBrush("ShellAccentBrush", "#2C6DBA", "#73B3FF");
            AddBrush("ShellAccentSoftBrush", "#EAF2FC", "#20374E");
            AddBrush("ShellHoverBrush", "#EDF3F9", "#243A54");
            AddBrush("ShellPressedBrush", "#DCE9F7", "#2C4866");
            AddBrush("ShellPressedTextBrush", "#205A91", "#D5E9FF");
            AddBrush("ShellDisabledTextBrush", "#9BAFBE", "#7A8FA6");
            AddBrush("ShellFocusBrush", "#2C6DBA", "#75B6FF");
            AddBrush("ShellFocusPrimaryBrush", "#124B86", "#C7E2FF");
            AddBrush("ShellOverlayMaskBrush", "#280F2438", "#66060B12");

            AddBrush("ShellSidebarBrush", "#ECEEF1", "#152131");
            AddBrush("ShellSidebarBorderBrush", "#CDD2D8", "#2D4158");
            AddBrush("ShellTopBrush", "#233447", "#152B44");
            AddBrush("ShellTopBorderBrush", "#1A5277", "#3E6988");
            AddBrush("ShellTopTextBrush", "#EDF3FB", "#DFECF7");
            AddBrush("ShellTopMutedBrush", "#B6C8D9", "#93ADC3");
            AddBrush("ShellTopDividerBrush", "#476078", "#3E5B76");
            AddBrush("ShellTopChipBrush", "#1B2B3C", "#1C2F44");
            AddBrush("ShellTopChipBorderBrush", "#496078", "#3E5B76");
            AddBrush("ShellTopStatusBrush", "#6FB294", "#7CC0A2");
            AddBrush("ShellTopStatusTextBrush", "#A2D4BB", "#A9D9C2");
            AddBrush("ShellTopValueBrush", "#DCE7F4", "#DFECF7");
            AddBrush("ShellTopFocusBrush", "#8CCBFF", "#A9D8FF");
            AddBrush("ShellBrandBadgeBrush", "#264458", "#233D57");
            AddBrush("ShellBrandBadgeBorderBrush", "#64C1DD", "#64C1DD");
            AddBrush("ShellBrandBadgeTextBrush", "#D2FCFF", "#D2FCFF");
            values["ShellTopGradientBrush"] = dark
                ? GradientStops(("#152B44", 0), ("#1C354C", 0.56), ("#173048", 1))
                : Gradient("#293C4B", "#293C4B");
            values["ShellTopAccentLineBrush"] = GradientStops(
                ("#002475EC", 0), ("#AA409CFF", 0.24), ("#BB48D0DC", 0.64), ("#00409CFF", 1));
            values["ShellBrandLogoBrush"] = Gradient("#1E688F", "#284A71");
            AddBrush("ShellTopSearchBrush", "#66102B42", "#66102B42");
            AddBrush("ShellTopSearchBorderBrush", "#774B7896", "#774B7896");
            AddBrush("ShellTopHoverBrush", "#246389AA", "#246389AA");
            AddBrush("ShellTopHoverBorderBrush", "#78B8DC", "#78B8DC");
            AddBrush("ShellTopAvatarBrush", "#415A74", "#2A4660");
            AddBrush("ShellToolbarBrush", "#FAFAFB", "#162333");
            AddBrush("ShellToolbarBorderBrush", "#CDD2D8", "#2D4158");
            AddBrush("ShellWorkflowBarBrush", "#ECEFF2", "#152334");
            AddBrush("ShellWorkflowBarBorderBrush", "#CFD5DC", "#2D4158");
            AddBrush("ShellObjectChipBrush", "#FFFFFF", "#213E56");
            AddBrush("ShellObjectChipBorderBrush", "#CFDFEC", "#41647E");
            AddBrush("ShellObjectChipTextBrush", "#6389A6", "#B4D3E8");
            AddBrush("ShellObjectChipSelectedBrush", "#E7F2FC", "#24445D");
            AddBrush("ShellObjectChipSelectedBorderBrush", "#99C3E2", "#6393B4");
            AddBrush("ShellObjectChipSelectedTextBrush", "#2A6C9F", "#C1E1FF");
            AddBrush("ShellStatusBrush", "#E4E8EC", "#1B2E41");
            AddBrush("ShellStatusBorderBrush", "#C6CDD4", "#344B61");
            AddBrush("ShellStatusTextBrush", "#465867", "#99B3C9");
            AddBrush("ShellStatusMutedBrush", "#5C7891", "#99B3C9");
            AddBrush("ShellStatusSubtleBrush", "#6F879B", "#8EA9BF");
            AddBrush("ShellStatusDotBrush", "#3B83CA", "#64B3DF");
            AddBrush("ShellScrollBarThumbBrush", "#BFCCD9", "#47617A");
            AddBrush("ShellScrollBarThumbHoverBrush", "#9DB4C9", "#5E7C99");
            AddBrush("ShellScrollBarThumbDraggingBrush", "#819CB5", "#7698B8");
            AddBrush("ShellNavTitleBrush", "#344958", "#BDD2E4");
            AddBrush("ShellNavMutedBrush", "#7C92A5", "#93ADC3");
            AddBrush("ShellTitleBrush", "#263D4E", "#DFECF7");
            AddBrush("ShellDescriptionBrush", "#667786", "#93ADC3");

            AddBrush("ShellToolTextBrush", "#4E657B", "#B8CEE2");
            AddBrush("ShellCheckedBorderBrush", "#BFD3E6", "#3C607E");
            AddBrush("ShellCheckedTextBrush", "#205A91", "#B7DDFF");
            AddBrush("ShellExitHoverBrush", "#FFF2F2", "#3A2731");
            AddBrush("ShellExitPressedBrush", "#FFE5E5", "#4A2B35");
            AddBrush("ShellExitTextHoverBrush", "#B65E5E", "#E5AAA6");
            AddBrush("ShellExitTextPressedBrush", "#9E4A4A", "#F2BDBD");
            AddBrush("ShellPrimaryBorderBrush", "#397ECC", "#3D7AD0");
            AddBrush("ShellPrimaryHoverBrush", "#2A73C9", "#3A7CDB");
            AddBrush("ShellPrimaryPressedBrush", "#235FA8", "#2F6CC0");
            AddBrush("ShellPrimaryForegroundBrush", "#FFFFFF", "#FFFFFF");
            values["ShellPrimaryGradient"] = dark
                ? Gradient("#356FC6", "#247D96")
                : Gradient("#346F9D", "#346F9D");
            values["ShellWorkspaceHeaderBrush"] = dark
                ? Gradient("#18283A", "#192B3D")
                : Gradient("#FAFBFC", "#FAFBFC");

            AddBrush("ShellTreeSelectedBrush", "#E0EDF9", "#213E5C");
            AddBrush("ShellTreeHoverBrush", "#EAF0F6", "#243A54");
            AddBrush("ShellTreeSelectedBorderBrush", "#CADEF0", "#3C607E");
            AddBrush("ShellTreeSelectedTextBrush", "#205A91", "#B7DDFF");
            AddBrush("ShellTreeItemTextBrush", "#4E657B", "#A6C0D6");
            AddBrush("ShellTreeArrowBrush", "#7B95AD", "#87A4BE");
            AddBrush("ShellTreeArrowActiveBrush", "#3B83CA", "#64B3DF");
            AddBrush("ShellTreeArrowHoverBrush", "#256CB0", "#A9D0F0");
            AddBrush("ShellTabHeaderBrush", "#FBFDFF", "#142333");
            AddBrush("ShellTabTextBrush", "#60788D", "#9AB2C8");
            AddBrush("ShellTabHoverBrush", "#F1F6FC", "#20374E");
            AddBrush("ShellTabHoverTextBrush", "#216CB2", "#91C7FF");
            AddBrush("ShellTabSelectedBrush", "#3B83CA", "#64B3DF");
            AddBrush("ShellTabSelectedTextBrush", "#216CB2", "#91C7FF");
            AddBrush("ShellTabDisabledTextBrush", "#A9B7C5", "#6C8196");

            // 旧页面数据岛在浅/深主题下都保持白底深字，避免白字白底与图片反色。
            AddBrush("ShellDataIslandBrush", "#FFFFFF", "#FFFFFF");
            AddBrush("ShellDataIslandAltRowBrush", "#F7FAFD", "#F7FAFD");
            AddBrush("ShellDataIslandLineBrush", "#D9E1E9", "#D9E1E9");
            AddBrush("ShellDataIslandInkBrush", "#25384C", "#25384C");
            AddBrush("ShellDataIslandMutedBrush", "#566F85", "#566F85");
            AddBrush("ShellDataIslandInputBrush", "#FFFFFF", "#FFFFFF");
            AddBrush("ShellParamRowBrushA", "#F1F5F9", "#F1F5F9");
            AddBrush("ShellParamRowBrushB", "#FFFFFF", "#FFFFFF");
            AddBrush("ShellDrawingSurfaceBrush", "#FFFFFF", "#FFFFFF");

            // M2-B1/V1 渐开线齿轮对象语义色：按参考 appearance.css 最终浅/深色值。
            AddBrush("ShellGearSunInkBrush", "#387EB2", "#92C4F1");
            AddBrush("ShellGearSunSoftBrush", "#EDF2F6", "#22384F");
            AddBrush("ShellGearSunBorderBrush", "#C4D0D9", "#365B7A");
            AddBrush("ShellGearPlanetInkBrush", "#3E8585", "#94D1C8");
            AddBrush("ShellGearPlanetSoftBrush", "#EEF3F1", "#1F3E3F");
            AddBrush("ShellGearPlanetBorderBrush", "#C4D3CE", "#356366");
            AddBrush("ShellGearSharedInkBrush", "#6F879B", "#9DB5C9");
            AddBrush("ShellGearSharedSoftBrush", "#F1F5FA", "#1E2D3E");
            AddBrush("ShellGearSharedBorderBrush", "#CDD5DD", "#34495F");
            AddBrush("ShellGearSunTitleBrush", "#256496", "#9ACBFF");
            AddBrush("ShellGearPlanetTitleBrush", "#34756F", "#99D8CF");
            AddBrush("ShellGearSharedTitleBrush", "#385D7C", "#AEC8DD");
            AddBrush("ShellGearPairEmblemBrush", "#6D93B1", "#9DB5C9");
            AddBrush("ShellGearCommonSunBrush", "#4D85B0", "#89BDF0");
            AddBrush("ShellGearCommonPlanetBrush", "#538F8B", "#8CCAC2");
            AddBrush("ShellGearCommonJoinBrush", "#95A8B7", "#95A8B7");
            AddBrush("ShellGearPanelBrush", "#FFFFFF", "#172738");
            values["ShellGearSunHeaderBrush"] = dark
                ? Gradient("#203D5A", "#1C3249")
                : Gradient("#EDF2F6", "#EDF2F6");
            values["ShellGearPlanetHeaderBrush"] = dark
                ? Gradient("#1C4144", "#1B333B")
                : Gradient("#EEF3F1", "#EEF3F1");
            AddBrush("ShellGearSunHeaderBorderBrush", "#B0CDE6", "#385877");
            AddBrush("ShellGearPlanetHeaderBorderBrush", "#ACD3C9", "#355E62");
            AddBrush("ShellGearSunEmblemBrush", "#D5E8FF", "#294E72");
            AddBrush("ShellGearSunEmblemBorderBrush", "#9CC2E4", "#3E6890");
            AddBrush("ShellGearSunEmblemInkBrush", "#2E75AE", "#A1D2FF");
            AddBrush("ShellGearPlanetEmblemBrush", "#D4ECE5", "#265552");
            AddBrush("ShellGearPlanetEmblemBorderBrush", "#99C8BD", "#3E736E");
            AddBrush("ShellGearPlanetEmblemInkBrush", "#347E73", "#A0DDD3");
            AddBrush("ShellGearSunSymbolBrush", "#8BA9C4", "#8BA9C4");
            AddBrush("ShellGearPlanetSymbolBrush", "#89AFB3", "#89AFB3");
            AddBrush("ShellGearSharedFieldBrush", "#FFFFFF", "#1A2C40");
            AddBrush("ShellGearSharedFieldBorderBrush", "#CAD3DC", "#3C5570");
            AddBrush("ShellGearSunFieldBrush", "#FFFFFF", "#1A2F45");
            AddBrush("ShellGearSunFieldBorderBrush", "#CAD3DC", "#3B5B78");
            AddBrush("ShellGearPlanetFieldBrush", "#FFFFFF", "#1B343E");
            AddBrush("ShellGearPlanetFieldBorderBrush", "#CAD5D0", "#3C6668");
            AddBrush("ShellGearLabelBrush", "#3E4F5D", "#B8CDE0");
            AddBrush("ShellGearUnitBrush", "#667684", "#B5CDE0");
            AddBrush("ShellGearSubtitleBrush", "#6A7985", "#A1BACF");
            AddBrush("ShellGearDetailInkBrush", "#6E8AA3", "#A4BFD6");
            AddBrush("ShellGearDetailLineBrush", "#DCE7EF", "#2D4158");
            AddBrush("ShellGearSharedDividerBrush", "#E0E9F1", "#2D4158");
            AddBrush("ShellParameterHelpInkBrush", "#6E8CA7", "#94B6D0");
            AddBrush("ShellParameterHelpBorderBrush", "#B9CBD9", "#4C6A85");
            AddBrush("ShellParameterHelpHoverInkBrush", "#2579B7", "#C8E7FF");
            AddBrush("ShellParameterHelpHoverBorderBrush", "#8CBADE", "#72A5D1");
            AddBrush("ShellParameterHelpHoverBrush", "#E4F0FD", "#2A4B68");

            AddDouble("ShellBaseFontSize", 13);
            AddDouble("ShellAuxFontSize", 12);
            AddDouble("ShellButtonFontSize", 13);
            AddDouble("ShellTabFontSize", 13);
            AddDouble("ShellNavItemFontSize", 12);
            AddDouble("ShellNavTitleFontSize", 15);
            AddDouble("ShellHeaderTitleFontSize", 24);
            AddDouble("ShellWorkspaceTitleFontSize", 17);
            AddDouble("ShellBrandFontSize", 16);
            AddDouble("ShellBrandBadgeFontSize", 13);
            AddDouble("ShellSectionTitleFontSize", 14);
            AddDouble("ShellParamLabelFontSize", 13);
            AddDouble("ShellInputValueFontSize", 14);
            AddDouble("ShellComboFontSize", 13);
            AddDouble("ShellInputMinHeight", 24);
            AddDouble("ShellButtonMinHeight", 28);
            AddDouble("ShellNavRowMinHeight", 32);
            AddDouble("ShellParamRowHeight", 30);
            AddDouble("ShellResultRowHeight", 32);
            AddDouble("ShellResultHeaderHeight", 36);
            AddDouble("ShellParameterValueMinHeight", 28);
            AddDouble("ShellParameterLabelMinHeight", 20);
            AddDouble("ShellParameterHelpButtonSize", 15);
            AddDouble("ShellGearObjectTitleFontSize", 14);
            AddDouble("ShellGearObjectSymbolFontSize", 17);
            AddDouble("ShellTopSearchWidth", 270);
            AddDouble("ShellBearingTypeSelectorWidth", 196);

            return values;
        }

        private static SolidColorBrush Solid(string colorText)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorText));
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush Gradient(string startColor, string endColor)
        {
            LinearGradientBrush brush = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(startColor),
                (Color)ColorConverter.ConvertFromString(endColor),
                new Point(0, 0),
                new Point(1, 0));
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush GradientStops(params (string ColorText, double Offset)[] stops)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0)
            };
            for (int i = 0; i < stops.Length; i++)
            {
                brush.GradientStops.Add(new GradientStop(
                    (Color)ColorConverter.ConvertFromString(stops[i].ColorText),
                    stops[i].Offset));
            }
            brush.Freeze();
            return brush;
        }

        private static void ApplyResources(UiTheme theme, double scale)
        {
            Application? app = Application.Current;
            if (app == null)
                return;

            Dictionary<string, object> values = BuildResources(theme, scale);
            ResourceDictionary? target = FindAppearanceDictionary(app);
            if (target != null)
            {
                foreach (KeyValuePair<string, object> pair in values)
                    target[pair.Key] = pair.Value;
            }
            else
            {
                foreach (KeyValuePair<string, object> pair in values)
                    app.Resources[pair.Key] = pair.Value;
            }
        }

        private static ResourceDictionary? FindAppearanceDictionary(Application app)
        {
            var merged = app.Resources.MergedDictionaries;
            for (int i = merged.Count - 1; i >= 0; i--)
            {
                ResourceDictionary dictionary = merged[i];
                string? source = dictionary.Source?.OriginalString;
                if (!string.IsNullOrEmpty(source)
                    && source.EndsWith("Appearance.xaml", StringComparison.OrdinalIgnoreCase))
                {
                    return dictionary;
                }
            }
            for (int i = merged.Count - 1; i >= 0; i--)
            {
                ResourceDictionary dictionary = merged[i];
                if (dictionary.Contains("ShellBgBrush"))
                    return dictionary;
            }
            return null;
        }

        /// <summary>
        /// 基于可执行文件目录向上定位当前隔离工作副本（solution）根目录。
        /// 仅当同时存在 RVReducerBasic.sln 与 RVReducerDesignApp/RVReducerDesignApp.csproj 时认定。
        /// </summary>
        private static string? TryFindWorkspaceRoot()
        {
            string? directory = AppContext.BaseDirectory;
            for (int depth = 0; depth < 16 && !string.IsNullOrEmpty(directory); depth++)
            {
                string candidate = Path.GetFullPath(directory);
                if (File.Exists(Path.Combine(candidate, "RVReducerBasic.sln"))
                    && File.Exists(Path.Combine(candidate, "RVReducerDesignApp", "RVReducerDesignApp.csproj")))
                {
                    return candidate;
                }
                DirectoryInfo? parent = Directory.GetParent(candidate);
                directory = parent?.FullName;
            }
            return null;
        }

        private static UiAppearanceState? TryLoadState()
        {
            try
            {
                string? root = TryFindWorkspaceRoot();
                if (root == null)
                    return null;
                if (!TryGetSafeStatePaths(root, out string stateDirectory, out string file))
                    return null;
                if (!Directory.Exists(stateDirectory) || !File.Exists(file))
                    return null;

                string json = File.ReadAllText(file, Encoding.UTF8);
                using JsonDocument document = JsonDocument.Parse(json);
                JsonElement rootElement = document.RootElement;
                if (rootElement.ValueKind != JsonValueKind.Object)
                    return null;
                if (!rootElement.TryGetProperty("theme", out JsonElement themeElement)
                    || themeElement.ValueKind != JsonValueKind.String)
                    return null;
                if (!rootElement.TryGetProperty("fontScale", out JsonElement fontElement)
                    || fontElement.ValueKind != JsonValueKind.String)
                    return null;

                UiTheme? theme = ParseTheme(themeElement.GetString());
                UiFontScale? fontScale = ParseFontScale(fontElement.GetString());
                if (theme == null || fontScale == null)
                    return null;
                UnitDisplayMode unitDisplayMode = ReadUnitDisplayMode(rootElement);
                return new UiAppearanceState(theme.Value, fontScale.Value, unitDisplayMode);
            }
            catch
            {
                // 损坏或不可读的外观文件回退标准浅色。
                return null;
            }
        }

        private static UiTheme? ParseTheme(string? token) => token switch
        {
            "light" => UiTheme.Light,
            "dark" => UiTheme.Dark,
            _ => null
        };

        private static UiFontScale? ParseFontScale(string? token) => token switch
        {
            "standard" => UiFontScale.Standard,
            "large112" => UiFontScale.Large112,
            "large125" => UiFontScale.Large125,
            "extraLarge140" => UiFontScale.ExtraLarge140,
            _ => null
        };

        private static UnitDisplayMode ReadUnitDisplayMode(JsonElement rootElement)
        {
            // 旧 appearance.json 缺少单位字段时默认中文；字段存在但值未知/类型不对也不丢主题与字号。
            JsonElement element;
            if (!rootElement.TryGetProperty("unitDisplay", out element)
                && !rootElement.TryGetProperty("unitDisplayMode", out element)
                && !rootElement.TryGetProperty("unitMode", out element))
                return UnitDisplayMode.Chinese;
            if (element.ValueKind != JsonValueKind.String)
                return UnitDisplayMode.Chinese;
            return ParseUnitDisplayMode(element.GetString()) ?? UnitDisplayMode.Chinese;
        }

        private static UnitDisplayMode? ParseUnitDisplayMode(string? token)
        {
            switch (token?.Trim().ToLowerInvariant())
            {
                case "chinese":
                case "中文":
                    return UnitDisplayMode.Chinese;
                case "symbol":
                case "符号":
                    return UnitDisplayMode.Symbol;
                default:
                    return null;
            }
        }

        private static bool TrySaveState(UiAppearanceState state)
        {
            string? tempPath = null;
            try
            {
                string? root = TryFindWorkspaceRoot();
                if (root == null)
                    return false;
                if (!TryGetSafeStatePaths(root, out string stateDirectory, out string targetPath))
                    return false;
                if (IsReparsePointOrLink(stateDirectory) || IsReparsePointOrLink(targetPath))
                    return false;

                if (!Directory.Exists(stateDirectory))
                    Directory.CreateDirectory(stateDirectory);
                if (!TryGetSafeStatePaths(root, out stateDirectory, out targetPath))
                    return false;
                tempPath = targetPath + ".tmp";
                if (IsReparsePointOrLink(tempPath))
                    return false;

                string json = JsonSerializer.Serialize(
                    new Dictionary<string, string>
                    {
                        ["theme"] = state.ThemeToken,
                        ["fontScale"] = state.FontScaleToken,
                        ["unitDisplay"] = state.UnitDisplayToken
                    },
                    new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(tempPath, json + Environment.NewLine, new UTF8Encoding(false));
                File.Move(tempPath, targetPath, true);
                tempPath = null;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (tempPath != null)
                {
                    try
                    {
                        if (File.Exists(tempPath))
                            File.Delete(tempPath);
                    }
                    catch
                    {
                        // 清理临时文件失败不影响调用方对外观的判断。
                    }
                }
            }
        }

        /// <summary>
        /// 仅校验当前项目根内 .ui-state 及其外观文件路径：拒绝任何符号链接/junction
        /// （ReparsePoint），不跟随写出，也不扫描工作副本外的目录。
        /// </summary>
        private static bool TryGetSafeStatePaths(string root, out string stateDirectory, out string targetPath)
        {
            stateDirectory = string.Empty;
            targetPath = string.Empty;

            string rootFull = Path.GetFullPath(root);
            if (IsReparsePointOrLink(rootFull))
                return false;

            string rootPrefix = rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string stateDir = Path.GetFullPath(Path.Combine(rootFull, StateDirectoryName));
            string target = Path.GetFullPath(Path.Combine(stateDir, StateFileName));
            string statePrefix = stateDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            if (!stateDir.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                || !target.StartsWith(statePrefix, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetDirectoryName(stateDir), rootFull, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetDirectoryName(target), stateDir, StringComparison.OrdinalIgnoreCase))
                return false;

            if (IsReparsePointOrLink(stateDir) || IsReparsePointOrLink(target))
                return false;

            stateDirectory = stateDir;
            targetPath = target;
            return true;
        }

        private static bool IsReparsePointOrLink(string path)
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path))
                    return false;
                FileAttributes attributes = File.GetAttributes(path);
                return (attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return true;
            }
        }
    }
}
