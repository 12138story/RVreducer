using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RVReducerDesignApp;

class Program
{
    const string ContactKey = "接触最小安全系数";
    const string BendingKey = "弯曲最小安全系数";
    const string HelixKey = "螺旋线修形方式";
    const string ContactPatternKey = "是否对接触区进行控制";
    const string ProfileKey = "齿廓修形是否能够补偿变形";
    const string RigidShaftKey = "是否为刚性轴";

    static readonly string[] SharedDeclarationKeys = { HelixKey, ProfileKey, ContactPatternKey };

    static readonly List<string> Failures = new();
    static readonly Dictionary<string, object?> Observations = new();
    static int PassCount;

    sealed class ComboOption
    {
        public int Id;
        public string Label = "";
        public int Index;
    }

    sealed class ComboInspection
    {
        public CTANComboBox? Combo;
        public List<ComboOption> Options = new();
        public Dictionary<int, List<string>> TipsById = new();
        public List<string> DirectTips = new();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetDllDirectory(string lpPathName);

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("Usage: ISO6336SharedContactRegression <fixture.json> <runtimeDir> <evidenceDir>");
            return 2;
        }

        string fixturePath = Path.GetFullPath(args[0]);
        string runtimeDir = Path.GetFullPath(args[1]);
        string evidenceDir = Path.GetFullPath(args[2]);
        if (!File.Exists(fixturePath))
        {
            Console.Error.WriteLine("Fixture not found: " + fixturePath);
            return 2;
        }
        if (!Directory.Exists(runtimeDir))
        {
            Console.Error.WriteLine("Runtime directory not found: " + runtimeDir);
            return 2;
        }

        Directory.CreateDirectory(evidenceDir);
        try
        {
            ConfigureResolution(runtimeDir);
            return Run(fixturePath, runtimeDir, evidenceDir);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 2;
        }
    }

    static void ConfigureResolution(string runtimeDir)
    {
        // Managed fallback: the main owner supplies a complete target runtime directory.
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            if (string.IsNullOrEmpty(name.Name))
                return null;
            string[] candidates =
            {
                Path.Combine(runtimeDir, name.Name + ".dll"),
                Path.Combine(runtimeDir, "runtimes", "win-x64", "native", name.Name + ".dll"),
            };
            foreach (string candidate in candidates)
            {
                if (!File.Exists(candidate))
                    continue;
                try
                {
                    return ctx.LoadFromAssemblyPath(Path.GetFullPath(candidate));
                }
                catch
                {
                }
            }
            return null;
        };

        try
        {
            SetDllDirectory(runtimeDir);
        }
        catch
        {
        }

        string nativePath = Path.Combine(runtimeDir, "RVReducerBasic.dll");
        if (!File.Exists(nativePath))
            throw new FileNotFoundException("RVReducerBasic.dll not found in runtime directory", nativePath);

        NativeLibrary.SetDllImportResolver(typeof(CTANInvGearPair).Assembly, (name, assembly, path) =>
        {
            if (string.Equals(Path.GetFileName(name), "RVReducerBasic.dll", StringComparison.OrdinalIgnoreCase))
                return NativeLibrary.Load(nativePath);
            return IntPtr.Zero;
        });
    }

    static int Run(string fixturePath, string runtimeDir, string evidenceDir)
    {
        double[] fixture = LoadFixture(fixturePath);
        bool fixtureOk = fixture.Length == 174 && fixture.All(double.IsFinite);
        Check(fixtureOk, "fixture baseline has 174 finite inputs");
        if (!fixtureOk)
        {
            WriteResult(evidenceDir, runtimeDir, fixturePath);
            return 2;
        }

        // Use real product theme resources without App.InitializeComponent()/StartupUri,
        // which would start a second MainWindow while pumping the dispatcher.
        var app = new App();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/HandyControl;component/Themes/SkinDefault.xaml")
        });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/HandyControl;component/Themes/Theme.xaml")
        });
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var window = new MainWindow { Width = 1280, Height = 860 };
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.Show();
        Pump();
        Check(ReferenceEquals(Application.Current, app) && app.Windows.OfType<MainWindow>().Count() == 1,
            "single real MainWindow shown offscreen (no StartupUri second window)");

        var set = (CTANRVSet)typeof(MainWindow)
            .GetField("mRVElementSet", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(window)!;
        var pair = set.mInvGearPair;
        var restore = typeof(MainWindow)
            .GetMethod("RestoreProjectData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        var button = (Button)window.FindName("CalButton")!;
        SelectPair(pair);
        var inputTab = window.FindName("mInputTab") as TabItem;
        if (inputTab != null)
        {
            inputTab.IsSelected = true;
            Pump();
        }

        // 1) Actual WPF labels/tooltips and SHmin shared presentation.
        TestUiLabelsAndTooltips(pair, window);

        // 1b) Pair-level shared modification/contact declarations: UI wording + real ComboBox sync.
        TestSharedDeclarationPresentation(pair);
        TestSharedDeclarationCombos(pair, set, fixture);

        // 2) Real CTANDouble.SetCurrentValue shared/independent binding and native slots.
        Fill(pair, fixture);
        pair.UpdateDllInputDoubleList();
        TestSharedAndIndependentBindings(pair, set);

        // 3) Real example-1 fixture calculation: common SHmin 1 / 1.2 / 1.6 inverse ratio.
        TestSharedCalculation(pair, set, button, fixture);

        // 4) Actual AppDataStorage save + real MainWindow.RestoreProjectData binding retention.
        TestPersistence(pair, set, window, restore, fixture, evidenceDir);

        // 5) Existing modification integer keys 3/4/5 via real combo -> input127 -> save/restore.
        TestModificationKeys(pair, set, window, restore, fixture, evidenceDir);

        // 6) Constructed old projects (sun 1.2 / planet 1.6) in both page orders.
        TestOldConflictRestores(pair, set, window, restore, fixture, evidenceDir);

        // 7) Old asymmetric shared modification fields: both page orders, missing-sun fallback,
        //    normalized resave/reopen, disk immutability and post-load two-column edits.
        TestOldSharedFieldRestores(pair, set, window, restore, fixture, evidenceDir);

        // Optional offscreen screenshots into the requested evidence directory.
        try
        {
            Fill(pair, fixture);
            SetGear(pair, 0, ContactKey, 1.2);
            SetGear(pair, 0, BendingKey, 2.0);
            SetGear(pair, 1, BendingKey, 1.75);
            Pump();
            CaptureEvidence(window, pair, evidenceDir);
        }
        catch (Exception ex)
        {
            Console.WriteLine("NOTE screenshot skipped: " + ex.Message);
        }

        WriteResult(evidenceDir, runtimeDir, fixturePath);
        Console.WriteLine($"SUMMARY pass={PassCount} fail={Failures.Count}");
        try
        {
            window.Close();
        }
        catch
        {
        }
        try
        {
            app.Shutdown();
        }
        catch
        {
        }
        return Failures.Count == 0 ? 0 : 1;
    }

    static void Check(bool ok, string text)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + text);
        if (ok)
            PassCount++;
        else
            Failures.Add(text);
    }

    static bool Same(double a, double b, double tolerance = 1e-9)
    {
        if (!double.IsFinite(a) || !double.IsFinite(b))
            return false;
        return Math.Abs(a - b) <= tolerance * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
    }

    static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    static void Put(CTANDict dict, string key, double value) =>
        dict[key].SetCurrentValue(CTANDouble.ValueProperty, value);

    static double GetGear(CTANInvGearPair pair, int gearIndex, string key) =>
        pair.mGears[gearIndex].mDataStorageDict[key].Value;

    static void SetGear(CTANInvGearPair pair, int gearIndex, string key, double value) =>
        Put(pair.mGears[gearIndex].mDataStorageDict, key, value);

    static void SelectPair(CTANInvGearPair pair)
    {
        pair.mTreeViewItem.IsSelected = true;
        Pump();
    }

    static double[] LoadFixture(string fixturePath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(fixturePath));
        if (!doc.RootElement.TryGetProperty("cases", out var cases) ||
            !cases.TryGetProperty("baseline", out var baseline) ||
            !baseline.TryGetProperty("input", out var input))
            throw new InvalidDataException("fixture must contain cases.baseline.input");
        return input.EnumerateArray().Select(v => v.GetDouble()).ToArray();
    }

    static void Fill(CTANInvGearPair p, double[] x)
    {
        string[] geo = {
            "齿数", "旋向", "设计齿宽", "齿顶高系数", "齿廓变位系数", "顶隙系数", "齿根圆角系数", "挖根量",
            "齿顶修形量", "齿根修形量", "是否使用滚动角", "跨齿数", "齿顶倒角量", "轮幅外圆直径",
            "齿轮齿顶高变化[k·mn]", "齿厚的偏差上限[E_sns]", "齿厚的偏差下限[E_sni]",
            "齿顶圆容差上限", "齿顶圆容差下限", "最大机械加工余量[q_max]", "最小机械加工余量[q_min]",
            "Y圆直径[d_y]", "刀具类型", "齿条刀的齿顶高系数", "齿条刀的齿顶圆半径系数", "插齿刀齿数",
            "插齿刀加工中心距", "插齿刀具齿顶直径", "插齿刀基圆直径", "插齿刀齿顶形状直径",
            "插齿刀具参数横向压力角[alpha_wt0]"
        };
        string[] mat = {
            "弹性模量", "泊松比", "屈服强度", "密度", "试验齿轮接触疲劳极限应力",
            "试验齿轮弯曲疲劳极限应力", "屈服强度", "抗拉强度"
        };
        string[] hard = {
            "材料类型", "加工质量", "表面硬度(HRC)", "芯部硬度(HRC)", "表面是否喷丸",
            "是否允许表面出现有限点蚀"
        };
        string[] app = {
            "轮齿是否反向弯折", "是否对接触区进行控制", "螺旋线修形方式", "齿廓修形是否能够补偿变形",
            "齿坯类型", "接触最小安全系数", "弯曲最小安全系数"
        };
        string[] tol = {
            "精度等级", "端面节线偏差", "齿廓偏差", "螺旋线偏差",
            "接触表面粗糙度(Ra)", "齿根表面粗糙度(Ra)"
        };
        for (int g = 0; g < 2; g++)
        {
            var d = p.mGears[g].mDataStorageDict;
            for (int j = 0; j < geo.Length; j++)
                Put(d, geo[j], x[31 * g + j]);
            for (int j = 0; j < 8; j++)
                Put(d, mat[j], x[93 + 16 * g + j]);
            for (int j = 0; j < 6; j++)
                Put(d, hard[j], x[101 + 16 * g + j] - (j == 0 ? 1 : 0));
            for (int j = 0; j < 7; j++)
                Put(d, app[j], x[125 + 8 * g + j]);
            for (int j = 0; j < 6; j++)
                Put(d, tol[j], x[149 + 6 * g + j]);
            Put(d, "定位面距基准面距离", x[170 + 2 * g]);
            Put(d, "定位面", x[171 + 2 * g]);
        }
        var q = p.mGears[0].mDataStorageDict;
        string[] common = {
            "法向模数", "压力角", "螺旋角", "中心距", "齿轮副类型", "行星轮个数", "驱动齿轮", "触点间隙[j_bn]"
        };
        for (int j = 0; j < 8; j++)
            Put(q, common[j], x[62 + j] / ((j == 1 || j == 2) ? CTANConstantValue.Degree : 1.0));
        string[] pair = {
            "使用系数", "均载系数", "轴承间距偏移量", "润滑油粘度(v40)",
            "修形方法", "接触最小安全系数", "弯曲最小安全系数"
        };
        for (int j = 0; j < 7; j++)
            Put(q, pair[j], x[141 + j]);
        string[] load = { "扭矩", "转速", "预期寿命" };
        for (int j = 0; j < 3; j++)
            Put(p.mTorque.mDataStorageDict, load[j], x[161 + j]);
        string[] ass = {
            "安装类型", "是否为刚性轴", "太阳轮轴直径",
            "太阳轮齿宽中点至轴承跨距中点距离", "轴承跨距"
        };
        for (int j = 0; j < 5; j++)
            Put(q, ass[j], x[164 + j]);
        Pump();
    }

    static double[] ReadInput(CTANRVSet set)
    {
        int start = set.mDivisionIndexList[1, 1];
        return Enumerable.Range(0, 174).Select(i => set.mInputDoubleDataStorage[start + i]).ToArray();
    }

    static double[] ReadOutput(CTANRVSet set)
    {
        int start = set.mDivisionIndexList[1, 2];
        return Enumerable.Range(0, 284).Select(i => set.mOutputDoubleDataStorage[start + i]).ToArray();
    }

    static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        string s = text!
            .Replace("（", "(")
            .Replace("）", ")")
            .Replace("，", ",")
            .Replace("＝", "=")
            .Replace("　", " ")
            .Replace("–", "-")
            .Replace("—", "-")
            .Replace("_", "")
            .Replace("0,5", "0.5");
        s = s.ToLowerInvariant();
        return new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray());
    }

    static bool HasSharedExplanation(string? text)
    {
        string n = Normalize(text);
        return n.Contains("共用") || n.Contains("共享") || n.Contains("公共") ||
               (n.Contains("两轮") && (n.Contains("同一") || n.Contains("同用")));
    }

    static bool HasConflictExplanation(string? text)
    {
        string n = Normalize(text);
        bool old = n.Contains("旧") || n.Contains("历史");
        bool conflict = n.Contains("冲突") || n.Contains("不一致") || n.Contains("不同") ||
                        n.Contains("不等") || n.Contains("差异");
        return old && conflict;
    }

    static bool HasProfileLoadCondition(string? text)
    {
        string n = Normalize(text);
        bool half = n.Contains("50%", StringComparison.Ordinal) ||
                    n.Contains("50％", StringComparison.Ordinal) ||
                    (n.Contains("50", StringComparison.Ordinal) && n.Contains("百分", StringComparison.Ordinal));
        bool actualLoad = n.Contains("实际载荷", StringComparison.Ordinal) ||
                          n.Contains("实际负载", StringComparison.Ordinal) ||
                          (n.Contains("实际", StringComparison.Ordinal) && n.Contains("载荷", StringComparison.Ordinal));
        bool compensate = n.Contains("补偿", StringComparison.Ordinal);
        return half && actualLoad && compensate;
    }

    static List<string> DistinctTexts(IEnumerable<string> values) =>
        values.Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

    static bool TryConvertToInt(object? value, out int result)
    {
        result = 0;
        if (value == null)
            return false;
        try
        {
            if (value is int i) { result = i; return true; }
            if (value is long l) { result = (int)l; return true; }
            if (value is double d) { result = (int)Math.Round(d); return true; }
            if (value is float f) { result = (int)Math.Round(f); return true; }
            if (value is string s)
                return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
            result = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            return true;
        }
        catch
        {
            return false;
        }
    }

    static bool TryReadComboItem(object? item, out int id, out string label)
    {
        id = 0;
        label = "";
        if (item == null)
            return false;
        if (item is KeyValuePair<string, int> kv)
        {
            id = kv.Value;
            label = kv.Key ?? "";
            return true;
        }
        if (item is KeyValuePair<string, double> kvd)
        {
            id = (int)Math.Round(kvd.Value);
            label = kvd.Key ?? "";
            return true;
        }
        if (item is DictionaryEntry de)
        {
            label = de.Key?.ToString() ?? "";
            return TryConvertToInt(de.Value, out id);
        }
        var type = item.GetType();
        string? foundLabel = null;
        int? foundId = null;
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length != 0)
                continue;
            object? v;
            try { v = p.GetValue(item); }
            catch { continue; }
            if (v is string s &&
                (p.Name.Equals("Key", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Equals("Label", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Equals("Name", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Equals("Display", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Equals("Text", StringComparison.OrdinalIgnoreCase)))
            {
                foundLabel = s;
            }
            else if (TryConvertToInt(v, out int candidate) &&
                     (p.Name.Equals("Value", StringComparison.OrdinalIgnoreCase) ||
                      p.Name.Equals("Id", StringComparison.OrdinalIgnoreCase) ||
                      p.Name.Equals("Key", StringComparison.OrdinalIgnoreCase)))
            {
                foundId = candidate;
            }
        }
        if (foundLabel != null && foundId.HasValue)
        {
            label = foundLabel;
            id = foundId.Value;
            return true;
        }
        return false;
    }

    static List<ComboOption> ReadComboOptions(ComboBox combo)
    {
        var result = new List<ComboOption>();
        int index = 0;
        foreach (object? item in combo.Items)
        {
            if (TryReadComboItem(item, out int id, out string label))
                result.Add(new ComboOption { Id = id, Label = label, Index = index });
            index++;
        }
        return result;
    }

    static CTANComboBox? FindComboInRow(CTANInvGearPair pair, int gearIndex, int section, string rowName)
    {
        var grid = pair.mGears[gearIndex].mInputGridList[section];
        if (grid.mControlTable == null ||
            !grid.mRowNameToIndex.TryGetValue(rowName, out int row) ||
            row < 0 || row >= grid.mControlTable.Length)
            return null;
        var cells = grid.mControlTable[row];
        if (cells == null)
            return null;
        foreach (var cell in cells)
        {
            if (cell?.mObject is CTANComboBox combo)
                return combo;
        }
        return null;
    }

    static bool SelectComboByKey(CTANComboBox combo, int key)
    {
        var options = ReadComboOptions(combo);
        var option = options.FirstOrDefault(o => o.Id == key);
        if (option == null)
            return false;
        combo.SelectedIndex = option.Index;
        Pump();
        return true;
    }

    static int GetSelectedComboKey(ComboBox combo)
    {
        if (combo.SelectedValue != null && TryConvertToInt(combo.SelectedValue, out int selected))
            return selected;
        var options = ReadComboOptions(combo);
        int idx = combo.SelectedIndex;
        return idx >= 0 && idx < options.Count ? options[idx].Id : int.MinValue;
    }

    static void ExtractTooltipText(object? value, List<string> sink, int depth = 0)
    {
        if (value == null || depth > 8)
            return;
        if (value is string s)
        {
            if (!string.IsNullOrWhiteSpace(s))
                sink.Add(s);
            return;
        }
        if (value is TextBlock textBlock)
        {
            if (!string.IsNullOrWhiteSpace(textBlock.Text))
                sink.Add(textBlock.Text);
            foreach (var inline in textBlock.Inlines)
                ExtractTooltipText(inline, sink, depth + 1);
            return;
        }
        if (value is System.Windows.Documents.Run run)
        {
            if (!string.IsNullOrWhiteSpace(run.Text))
                sink.Add(run.Text);
            return;
        }
        if (value is TextBox textBox)
        {
            if (!string.IsNullOrWhiteSpace(textBox.Text))
                sink.Add(textBox.Text);
            return;
        }
        if (value is HeaderedContentControl headered)
        {
            ExtractTooltipText(headered.Header, sink, depth + 1);
            ExtractTooltipText(headered.Content, sink, depth + 1);
            return;
        }
        if (value is ContentControl contentControl)
        {
            ExtractTooltipText(contentControl.Content, sink, depth + 1);
            return;
        }
        if (value is Panel panel)
        {
            foreach (var child in panel.Children)
                ExtractTooltipText(child, sink, depth + 1);
            return;
        }
        if (value is Decorator decorator)
        {
            ExtractTooltipText(decorator.Child, sink, depth + 1);
            return;
        }
        if (value is FrameworkElement element)
        {
            if (element.ToolTip != null)
                ExtractTooltipText(element.ToolTip, sink, depth + 1);
            return;
        }
        if (value is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
                ExtractTooltipText(item, sink, depth + 1);
            return;
        }
        string fallback = value.ToString() ?? "";
        if (!string.IsNullOrWhiteSpace(fallback))
            sink.Add(fallback);
    }

    static void AddToolTipFromObject(DependencyObject? obj, List<string> tips)
    {
        if (obj == null)
            return;
        try
        {
            if (obj is FrameworkElement element && element.ToolTip != null)
                ExtractTooltipText(element.ToolTip, tips);
            object? attached = ToolTipService.GetToolTip(obj);
            if (attached != null)
                ExtractTooltipText(attached, tips);
        }
        catch
        {
        }
    }

    static void CollectDescendantTooltips(DependencyObject obj, List<string> tips, int depth)
    {
        if (depth > 6)
            return;
        AddToolTipFromObject(obj, tips);
        if (obj is Visual visual)
        {
            int count = VisualTreeHelper.GetChildrenCount(visual);
            for (int i = 0; i < count; i++)
            {
                if (VisualTreeHelper.GetChild(visual, i) is DependencyObject child)
                    CollectDescendantTooltips(child, tips, depth + 1);
            }
        }
        else if (obj is ContentControl contentControl && contentControl.Content is DependencyObject content)
        {
            CollectDescendantTooltips(content, tips, depth + 1);
        }
    }

    static void CollectElementText(DependencyObject obj, List<string> texts, int depth)
    {
        if (depth > 6)
            return;
        if (obj is TextBox textBox)
        {
            if (!string.IsNullOrWhiteSpace(textBox.Text))
                texts.Add(textBox.Text);
            return;
        }
        if (obj is TextBlock textBlock)
        {
            if (!string.IsNullOrWhiteSpace(textBlock.Text))
                texts.Add(textBlock.Text);
            return;
        }
        if (obj is ContentControl contentControl)
        {
            if (contentControl.Content is string s && !string.IsNullOrWhiteSpace(s))
                texts.Add(s);
            else if (contentControl.Content is DependencyObject child)
                CollectElementText(child, texts, depth + 1);
        }
        if (obj is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is DependencyObject dep)
                    CollectElementText(dep, texts, depth + 1);
            }
            return;
        }
        if (obj is Decorator decorator && decorator.Child is DependencyObject decoratorChild)
            CollectElementText(decoratorChild, texts, depth + 1);
    }

    static void CollectGridRow(CTANGridWithControl grid, string key, List<string> tips, List<string> texts)
    {
        if (grid.mControlTable == null)
            return;
        var rows = new HashSet<int>();
        if (grid.mRowNameToIndex.TryGetValue(key, out int namedRow))
            rows.Add(namedRow);
        for (int r = 0; r < grid.mControlTable.Length; r++)
        {
            var row = grid.mControlTable[r];
            if (row == null)
                continue;
            foreach (var cell in row)
            {
                if (cell?.mObject is TextBox textBox)
                {
                    string t = textBox.Text ?? "";
                    if (t == key || t.StartsWith(key, StringComparison.Ordinal))
                    {
                        rows.Add(r);
                        break;
                    }
                }
            }
        }
        foreach (int row in rows)
        {
            if (row < 0 || row >= grid.mControlTable.Length)
                continue;
            var cells = grid.mControlTable[row];
            if (cells != null)
            {
                foreach (var cell in cells)
                {
                    if (cell?.mObject is DependencyObject dep)
                    {
                        AddToolTipFromObject(dep, tips);
                        CollectDescendantTooltips(dep, tips, 0);
                        CollectElementText(dep, texts, 0);
                    }
                }
            }
            if (grid.mContentPanelTable != null &&
                row < grid.mContentPanelTable.Length &&
                grid.mContentPanelTable[row] != null)
            {
                foreach (var panel in grid.mContentPanelTable[row])
                {
                    if (panel == null)
                        continue;
                    AddToolTipFromObject(panel, tips);
                    if (panel.Content is DependencyObject content)
                    {
                        AddToolTipFromObject(content, tips);
                        CollectDescendantTooltips(content, tips, 0);
                        CollectElementText(content, texts, 0);
                    }
                }
            }
            foreach (UIElement child in grid.Children)
            {
                if (child is DependencyObject dep && Grid.GetRow(child) == row)
                {
                    AddToolTipFromObject(dep, tips);
                    CollectDescendantTooltips(dep, tips, 0);
                    CollectElementText(dep, texts, 0);
                }
            }
        }
    }

    static void CollectRowDescriptors(CTANInvGearPair pair, int section, string key,
        List<string> tips, List<string> texts)
    {
        if (pair.mInputGridList != null && section < pair.mInputGridList.Length)
            CollectGridRow(pair.mInputGridList[section], key, tips, texts);
        for (int g = 0; g < 2; g++)
        {
            var grids = pair.mGears[g].mInputGridList;
            if (grids != null && section < grids.Length)
                CollectGridRow(grids[section], key, tips, texts);
        }
    }

    static void WalkWindowTooltips(DependencyObject dep, List<string> tips,
        HashSet<DependencyObject> seen, int depth)
    {
        if (dep == null || depth > 12 || !seen.Add(dep))
            return;
        AddToolTipFromObject(dep, tips);
        if (dep is Visual visual)
        {
            int count = VisualTreeHelper.GetChildrenCount(visual);
            for (int i = 0; i < count; i++)
            {
                if (VisualTreeHelper.GetChild(visual, i) is DependencyObject child)
                    WalkWindowTooltips(child, tips, seen, depth + 1);
            }
        }
        foreach (object child in LogicalTreeHelper.GetChildren(dep))
        {
            if (child is DependencyObject childDep)
                WalkWindowTooltips(childDep, tips, seen, depth + 1);
        }
    }

    static List<string> CollectShminTooltips(CTANInvGearPair pair, Window window, out List<string> texts)
    {
        var tips = new List<string>();
        texts = new List<string>();
        CollectRowDescriptors(pair, 4, ContactKey, tips, texts);
        for (int g = 0; g < 2; g++)
        {
            if (pair.mGears[g].mDataStorageDict.TryGetValue(ContactKey, out var d))
                AddToolTipFromObject(d, tips);
        }
        WalkWindowTooltips(window, tips, new HashSet<DependencyObject>(), 0);
        return DistinctTexts(tips);
    }

    static void AddItemMetadataTooltips(ComboBox combo, List<string> tips)
    {
        foreach (object? item in combo.Items)
        {
            if (item == null || item is string || item is KeyValuePair<string, int> || item is DictionaryEntry)
                continue;
            var type = item.GetType();
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length != 0)
                    continue;
                string name = p.Name;
                if (!(name.Contains("Tip", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("Tool", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("Hint", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("Desc", StringComparison.OrdinalIgnoreCase) ||
                      name.Contains("Note", StringComparison.OrdinalIgnoreCase)))
                    continue;
                object? v;
                try { v = p.GetValue(item); }
                catch { continue; }
                if (v is string s && !string.IsNullOrWhiteSpace(s))
                    tips.Add(s);
            }
        }
        if (combo.ItemContainerStyle != null)
        {
            foreach (var setter in combo.ItemContainerStyle.Setters.OfType<Setter>())
            {
                if (setter.Property == FrameworkElement.ToolTipProperty &&
                    setter.Value is string s && !string.IsNullOrWhiteSpace(s))
                    tips.Add(s);
            }
        }
        for (int i = 0; i < combo.Items.Count; i++)
        {
            try
            {
                if (combo.ItemContainerGenerator.ContainerFromIndex(i) is ComboBoxItem container)
                    AddToolTipFromObject(container, tips);
            }
            catch
            {
            }
        }
    }

    static List<string> CollectComboDirectTips(CTANInvGearPair pair, int gearIndex, int section,
        string rowName, CTANComboBox combo)
    {
        var tips = new List<string>();
        AddToolTipFromObject(combo, tips);
        CollectDescendantTooltips(combo, tips, 0);
        var dummyTexts = new List<string>();
        CollectRowDescriptors(pair, section, rowName, tips, dummyTexts);
        AddItemMetadataTooltips(combo, tips);
        return DistinctTexts(tips);
    }

    static ComboInspection InspectCombo(CTANInvGearPair pair, int gearIndex, int section, string rowName)
    {
        var inspection = new ComboInspection();
        var combo = FindComboInRow(pair, gearIndex, section, rowName);
        inspection.Combo = combo;
        if (combo == null)
            return inspection;

        inspection.Options = ReadComboOptions(combo);
        inspection.DirectTips = CollectComboDirectTips(pair, gearIndex, section, rowName, combo);
        foreach (var option in inspection.Options)
            inspection.TipsById[option.Id] = new List<string>(inspection.DirectTips);

        var originalValues = new Dictionary<int, double>();
        for (int g = 0; g < 2; g++)
        {
            if (pair.mGears[g].mDataStorageDict.TryGetValue(rowName, out var d))
                originalValues[g] = d.Value;
        }
        int originalSelectedIndex = combo.SelectedIndex;
        foreach (var option in inspection.Options)
        {
            if (!SelectComboByKey(combo, option.Id))
                continue;
            var dynamicTips = CollectComboDirectTips(pair, gearIndex, section, rowName, combo);
            if (inspection.TipsById.TryGetValue(option.Id, out var list))
                list.AddRange(dynamicTips);
            else
                inspection.TipsById[option.Id] = new List<string>(dynamicTips);
        }
        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = originalSelectedIndex >= 0 && originalSelectedIndex < combo.Items.Count
                ? originalSelectedIndex
                : -1;
            Pump();
        }
        foreach (var kv in originalValues)
            Put(pair.mGears[kv.Key].mDataStorageDict, rowName, kv.Value);
        Pump();
        return inspection;
    }

    static string JoinNormalized(ComboInspection inspection, int id)
    {
        if (!inspection.TipsById.TryGetValue(id, out var tips))
            return "";
        return Normalize(string.Join(" ", tips));
    }

    static void CheckTooltipTerms(ComboInspection inspection, int id, string[] terms, string text)
    {
        string joined = JoinNormalized(inspection, id);
        bool ok = terms.All(term => joined.Contains(Normalize(term), StringComparison.Ordinal));
        Check(ok, text + (ok
            ? ""
            : " missing=[" + string.Join(",", terms.Where(t => !joined.Contains(Normalize(t), StringComparison.Ordinal))) + "]"));
    }

    static void TestUiLabelsAndTooltips(CTANInvGearPair pair, Window window)
    {
        for (int g = 0; g < 2; g++)
        {
            string wheel = g == 0 ? "sun" : "planet";
            var helix = InspectCombo(pair, g, 4, HelixKey);
            Check(helix.Combo != null, $"{wheel}: helix combo exists in real UI grid");
            var helixIds = helix.Options.Select(o => o.Id).ToArray();
            Check(helixIds.SequenceEqual(new[] { 1, 3, 4, 5, 6 }),
                $"{wheel}: helix combo IDs remain [1,3,4,5,6] (got [{string.Join(",", helixIds)}])");
            Check(!helixIds.Contains(2), $"{wheel}: helix combo does not add type 2");
            string label3 = helix.Options.FirstOrDefault(o => o.Id == 3)?.Label ?? "";
            string normalizedLabel3 = Normalize(label3);
            Check(normalizedLabel3.Contains("cβ=0.5(fma+fsh)", StringComparison.Ordinal) ||
                  (normalizedLabel3.Contains("cβ", StringComparison.Ordinal) &&
                   normalizedLabel3.Contains("0.5", StringComparison.Ordinal) &&
                   normalizedLabel3.Contains("fma", StringComparison.Ordinal) &&
                   normalizedLabel3.Contains("fsh", StringComparison.Ordinal)),
                $"{wheel}: helix key3 label states Cβ=0.5(fma+fsh): {label3}");
            CheckTooltipTerms(helix, 4, new[] { "分析扭矩", "最佳制造实践" }, $"{wheel}: helix tooltip for key4");
            CheckTooltipTerms(helix, 5, new[] { "分析扭矩", "最佳制造实践" }, $"{wheel}: helix tooltip for key5");
            Observations[$"{wheel}HelixKey3Label"] = label3;
            Observations[$"{wheel}HelixTooltip"] = string.Join(" | ", helix.DirectTips.Distinct());

            var contactPattern = InspectCombo(pair, g, 4, ContactPatternKey);
            Check(contactPattern.Combo != null, $"{wheel}: contact pattern combo exists");
            var contactIds = contactPattern.Options.Select(o => o.Id).ToArray();
            Check(contactIds.SequenceEqual(new[] { 0, 1 }),
                $"{wheel}: contact pattern IDs remain [0,1] (got [{string.Join(",", contactIds)}])");
            string label0 = Normalize(contactPattern.Options.FirstOrDefault(o => o.Id == 0)?.Label);
            string label1 = Normalize(contactPattern.Options.FirstOrDefault(o => o.Id == 1)?.Label);
            Check(label0.Contains("未验证", StringComparison.Ordinal) || label0.Contains("未经验证", StringComparison.Ordinal),
                $"{wheel}: contact pattern key0 label says unverified: {label0}");
            Check(label1.Contains("已验证", StringComparison.Ordinal) || label1.Contains("经验证", StringComparison.Ordinal),
                $"{wheel}: contact pattern key1 label says verified: {label1}");

            var rigid = InspectCombo(pair, g, 6, RigidShaftKey);
            Check(rigid.Combo != null, $"{wheel}: rigid shaft combo exists");
            var rigidIds = rigid.Options.Select(o => o.Id).ToArray();
            Check(rigidIds.SequenceEqual(new[] { 0, 1 }),
                $"{wheel}: rigid shaft IDs remain [0,1] (got [{string.Join(",", rigidIds)}])");
            string rigid0 = JoinNormalized(rigid, 0);
            string rigid1 = JoinNormalized(rigid, 1);
            Check(rigid0.Contains("无强化", StringComparison.Ordinal) &&
                  rigid0.Contains("键", StringComparison.Ordinal) &&
                  rigid0.Contains("滑配", StringComparison.Ordinal) &&
                  rigid0.Contains("热套", StringComparison.Ordinal),
                $"{wheel}: rigid=0 tooltip states no stiffening incl key/sliding fit/normal shrink fit");
            Check(rigid1.Contains("1.15", StringComparison.Ordinal) &&
                  (rigid1.Contains("d1/dsh", StringComparison.Ordinal) ||
                   rigid1.Contains("条件", StringComparison.Ordinal) ||
                   rigid1.Contains("约束", StringComparison.Ordinal)),
                $"{wheel}: rigid=1 tooltip states the 1.15 condition");
            Observations[$"{wheel}RigidTooltip0"] = rigid0;
            Observations[$"{wheel}RigidTooltip1"] = rigid1;
        }

        Check(pair.mGears[0].mDataStorageDict.ContainsKey(ContactKey) &&
              pair.mGears[1].mDataStorageDict.ContainsKey(ContactKey),
            "SHmin dictionary key retained in both wheels");
        var shTips = CollectShminTooltips(pair, window, out var shTexts);
        Check(shTexts.Any(HasSharedExplanation) || shTips.Any(HasSharedExplanation),
            "SHmin row label/tooltip explains the two-wheel shared value");
        Observations["shminSharedLabels"] = string.Join(" | ", DistinctTexts(shTexts));
        Observations["shminSharedTooltips"] = string.Join(" | ", shTips);
    }

    static void CollectFieldPresentation(CTANInvGearPair pair, string key, List<string> tips, List<string> texts)
    {
        CollectRowDescriptors(pair, 4, key, tips, texts);
        for (int g = 0; g < 2; g++)
        {
            var combo = FindComboInRow(pair, g, 4, key);
            if (combo == null)
                continue;
            tips.AddRange(CollectComboDirectTips(pair, g, 4, key, combo));
            foreach (var option in ReadComboOptions(combo))
                texts.Add(option.Label);
        }
    }

    static void TestSharedDeclarationPresentation(CTANInvGearPair pair)
    {
        foreach (string key in SharedDeclarationKeys)
        {
            var tips = new List<string>();
            var texts = new List<string>();
            CollectFieldPresentation(pair, key, tips, texts);
            var distinctTips = DistinctTexts(tips);
            var distinctTexts = DistinctTexts(texts);
            bool shared = distinctTips.Any(HasSharedExplanation) || distinctTexts.Any(HasSharedExplanation);
            Check(shared, $"{key}: UI label/tooltip presents pair-level two-wheel shared declaration");
            Observations[$"sharedDeclaration_{key}_labels"] = string.Join(" | ", distinctTexts);
            Observations[$"sharedDeclaration_{key}_tips"] = string.Join(" | ", distinctTips);

            if (key == ProfileKey)
            {
                bool loadCondition = distinctTips.Concat(distinctTexts).Any(HasProfileLoadCondition);
                Check(loadCondition,
                    "profile modification UI explains the actual-load-level 50% compensation condition");
                for (int g = 0; g < 2; g++)
                {
                    string wheel = g == 0 ? "sun" : "planet";
                    var combo = FindComboInRow(pair, g, 4, key);
                    Check(combo != null, $"{wheel}: profile combo exists in real UI grid");
                    if (combo == null)
                        continue;
                    var ids = ReadComboOptions(combo).Select(o => o.Id).ToArray();
                    Check(ids.SequenceEqual(new[] { 0, 1 }),
                        $"{wheel}: profile combo IDs remain [0,1] (got [{string.Join(",", ids)}])");
                }
            }
        }
    }

    static void CheckSharedComboState(CTANInvGearPair pair, CTANRVSet set, string rowName, int expectedKey,
        int sunInputIndex, int planetInputIndex, string label)
    {
        pair.UpdateDllInputDoubleList();
        var input = ReadInput(set);
        var sunCombo = FindComboInRow(pair, 0, 4, rowName);
        var planetCombo = FindComboInRow(pair, 1, 4, rowName);
        bool dictOk = Same(GetGear(pair, 0, rowName), expectedKey, 1e-12) &&
                      Same(GetGear(pair, 1, rowName), expectedKey, 1e-12);
        bool displayOk = sunCombo != null && planetCombo != null &&
                         GetSelectedComboKey(sunCombo) == expectedKey &&
                         GetSelectedComboKey(planetCombo) == expectedKey;
        bool slotsOk = Same(input[sunInputIndex], expectedKey, 1e-12) &&
                       Same(input[planetInputIndex], expectedKey, 1e-12);
        bool ok = dictOk && displayOk && slotsOk;
        Check(ok,
            $"{label}: both wheel dictionaries/combos/input[{sunInputIndex},{planetInputIndex}] equal expected {expectedKey}" +
            (ok ? "" : $" (dict={dictOk}, display={displayOk}, slots={slotsOk})"));
    }

    static void CheckSharedComboEdit(CTANInvGearPair pair, CTANRVSet set, int gearIndex, string rowName,
        int key, int sunInputIndex, int planetInputIndex, string label)
    {
        var combo = FindComboInRow(pair, gearIndex, 4, rowName);
        if (combo == null)
        {
            Check(false, $"{label}: gear{gearIndex} real combo exists");
            return;
        }
        bool selected = SelectComboByKey(combo, key);
        var sunCombo = FindComboInRow(pair, 0, 4, rowName);
        var planetCombo = FindComboInRow(pair, 1, 4, rowName);
        pair.UpdateDllInputDoubleList();
        var input = ReadInput(set);
        bool dictOk = Same(GetGear(pair, 0, rowName), key, 1e-12) &&
                      Same(GetGear(pair, 1, rowName), key, 1e-12);
        bool displayOk = sunCombo != null && planetCombo != null &&
                         GetSelectedComboKey(sunCombo) == key &&
                         GetSelectedComboKey(planetCombo) == key;
        bool slotsOk = Same(input[sunInputIndex], key, 1e-12) &&
                       Same(input[planetInputIndex], key, 1e-12);
        bool ok = selected && dictOk && displayOk && slotsOk;
        Check(ok,
            $"{label}: real gear{gearIndex} combo edit key={key} synchronizes both wheel dictionaries/combos/input[{sunInputIndex},{planetInputIndex}]" +
            (ok ? "" : $" (selected={selected}, dict={dictOk}, display={displayOk}, slots={slotsOk})"));
    }

    static void TestSharedDeclarationCombos(CTANInvGearPair pair, CTANRVSet set, double[] fixture)
    {
        SelectPair(pair);
        Fill(pair, fixture);
        SetGear(pair, 0, ContactKey, 1.2);
        SetGear(pair, 0, BendingKey, 2.0);
        SetGear(pair, 1, BendingKey, 1.75);
        Pump();

        int[] helixKeys = { 1, 3, 4, 5, 6 };
        for (int i = 0; i < helixKeys.Length; i++)
        {
            int key = helixKeys[i];
            int gearIndex = i % 2;
            CheckSharedComboEdit(pair, set, gearIndex, HelixKey, key, 127, 135,
                $"helix rotation key {key}");
        }
        CheckSharedComboEdit(pair, set, 0, ProfileKey, 1, 128, 136, "profile 1 from sun");
        CheckSharedComboEdit(pair, set, 1, ProfileKey, 0, 128, 136, "profile 0 from planet");
        CheckSharedComboEdit(pair, set, 0, ContactPatternKey, 1, 126, 134, "favourable 1 from sun");
        CheckSharedComboEdit(pair, set, 1, ContactPatternKey, 0, 126, 134, "favourable 0 from planet");

        pair.UpdateDllInputDoubleList();
        var input = ReadInput(set);
        Check(Same(input[130], 1.2, 1e-12) && Same(input[138], 1.2, 1e-12) && Same(input[146], 1.2, 1e-12),
            "shared declaration combo edits leave shared SHmin input 130/138/146 = 1.2");
        Check(Same(input[131], 2.0, 1e-12) && Same(input[139], 1.75, 1e-12),
            "shared declaration combo edits leave independent SFmin input 131=2.0 and 139=1.75");
        Check(Same(GetGear(pair, 0, ContactKey), 1.2, 1e-12) && Same(GetGear(pair, 1, ContactKey), 1.2, 1e-12) &&
              Same(GetGear(pair, 0, BendingKey), 2.0, 1e-12) && Same(GetGear(pair, 1, BendingKey), 1.75, 1e-12),
            "shared declaration combo edits leave SHmin shared and SFmin independent UI values");
    }

    static void TestSharedAndIndependentBindings(CTANInvGearPair pair, CTANRVSet set)
    {
        // Exercise the actual editable TextBox binding, not only its data object.
        for (int gearIndex = 0; gearIndex < 2; gearIndex++)
        {
            var grid = pair.mGears[gearIndex].mInputGridList[4];
            int row = grid.mRowNameToIndex[ContactKey];
            var box = (TextBox)grid.mControlTable![row][2].mObject;
            double entered = gearIndex == 0 ? 1.3 : 1.5;
            box.SetCurrentValue(TextBox.TextProperty, entered.ToString(CultureInfo.InvariantCulture));
            box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            Pump();
            Check(Same(GetGear(pair, 0, ContactKey), entered, 1e-12) &&
                  Same(GetGear(pair, 1, ContactKey), entered, 1e-12),
                $"real TextBox edit gear{gearIndex} SHmin={entered} synchronizes both wheels");
        }
        SetGear(pair, 0, ContactKey, 1.2);
        Pump();
        Check(Same(GetGear(pair, 0, ContactKey), 1.2, 1e-12) &&
              Same(GetGear(pair, 1, ContactKey), 1.2, 1e-12),
            "CTANDouble.SetCurrentValue sun SHmin=1.2 synchronizes planet");
        pair.UpdateDllInputDoubleList();
        var input = ReadInput(set);
        Check(Same(input[130], 1.2, 1e-12) && Same(input[138], 1.2, 1e-12) && Same(input[146], 1.2, 1e-12),
            "sun SHmin=1.2 writes input 130/138/146 consistently");

        SetGear(pair, 1, ContactKey, 1.6);
        Pump();
        Check(Same(GetGear(pair, 0, ContactKey), 1.6, 1e-12) &&
              Same(GetGear(pair, 1, ContactKey), 1.6, 1e-12),
            "CTANDouble.SetCurrentValue planet SHmin=1.6 synchronizes sun");
        pair.UpdateDllInputDoubleList();
        input = ReadInput(set);
        Check(Same(input[130], 1.6, 1e-12) && Same(input[138], 1.6, 1e-12) && Same(input[146], 1.6, 1e-12),
            "planet SHmin=1.6 writes input 130/138/146 consistently");

        SetGear(pair, 0, BendingKey, 2.0);
        Pump();
        Check(Same(GetGear(pair, 0, BendingKey), 2.0, 1e-12) &&
              Same(GetGear(pair, 1, BendingKey), 1.0, 1e-12),
            "sun SFmin=2.0 does not synchronize planet SFmin");
        SetGear(pair, 1, BendingKey, 1.75);
        Pump();
        Check(Same(GetGear(pair, 0, BendingKey), 2.0, 1e-12) &&
              Same(GetGear(pair, 1, BendingKey), 1.75, 1e-12),
            "planet SFmin=1.75 does not synchronize sun SFmin");
        pair.UpdateDllInputDoubleList();
        input = ReadInput(set);
        Check(Same(input[131], 2.0, 1e-12) && Same(input[139], 1.75, 1e-12),
            "SFmin remains independent at input 131=2.0 and 139=1.75");
        Check(Same(input[130], 1.6, 1e-12) && Same(input[138], 1.6, 1e-12) && Same(input[146], 1.6, 1e-12),
            "SFmin edits leave shared SHmin input slots unchanged");
    }

    static void TestSharedCalculation(CTANInvGearPair pair, CTANRVSet set, Button button, double[] fixture)
    {
        SelectPair(pair);
        Fill(pair, fixture);
        pair.UpdateDllInputDoubleList();
        var outputs = new Dictionary<double, double[]>();
        foreach (double shmin in new[] { 1.0, 1.2, 1.6 })
        {
            SelectPair(pair);
            SetGear(pair, 0, ContactKey, shmin);
            Pump();
            Check(Same(GetGear(pair, 1, ContactKey), shmin, 1e-12),
                $"SHmin {shmin}: shared binding synchronizes planet before calculation");
            pair.UpdateDllInputDoubleList();
            var input = ReadInput(set);
            Check(Same(input[130], shmin, 1e-12) && Same(input[138], shmin, 1e-12) &&
                  Same(input[146], shmin, 1e-12),
                $"SHmin {shmin}: input 130/138/146 all equal shared value");
            Check(Same(input[131], 1.0, 1e-12) && Same(input[139], 1.0, 1e-12),
                $"SHmin {shmin}: SFmin slots remain 1/1 from fixture");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump();
            var output = ReadOutput(set);
            Check(output.All(double.IsFinite), $"SHmin {shmin}: all 284 outputs finite after real UI calculation");
            outputs[shmin] = output;
        }

        var baseline = outputs[1.0];
        Check(baseline[2] > 0 && baseline[144] > 0, "observed baseline out[2]/out[144] are positive");
        foreach (double shmin in new[] { 1.2, 1.6 })
        {
            var output = outputs[shmin];
            double expectedSun = baseline[2] / shmin;
            double expectedPlanet = baseline[144] / shmin;
            bool ratio = Same(output[2], expectedSun) && Same(output[144], expectedPlanet);
            Check(ratio,
                $"SHmin {shmin}: out[2]={output[2]:R} out[144]={output[144]:R} follow observed baseline {baseline[2]:R}/{shmin} and {baseline[144]:R}/{shmin} (eq6 conditional ratio)");
            var changed = new List<int>();
            for (int i = 0; i < 284; i++)
            {
                if (i == 2 || i == 144)
                    continue;
                if (!Same(output[i], baseline[i]))
                    changed.Add(i);
            }
            Check(changed.Count == 0,
                $"SHmin {shmin}: other stress/geometry outputs stay at baseline" +
                (changed.Count == 0 ? "" : " changed=[" + string.Join(",", changed) + "]"));
        }
        Observations["calcBaselineOut2"] = baseline[2];
        Observations["calcBaselineOut144"] = baseline[144];
        Observations["calcOut2BySHmin"] = new Dictionary<string, double>
        {
            ["1"] = outputs[1.0][2],
            ["1.2"] = outputs[1.2][2],
            ["1.6"] = outputs[1.6][2],
        };
        Observations["calcOut144BySHmin"] = new Dictionary<string, double>
        {
            ["1"] = outputs[1.0][144],
            ["1.2"] = outputs[1.2][144],
            ["1.6"] = outputs[1.6][144],
        };
    }

    static void TestPersistence(CTANInvGearPair pair, CTANRVSet set, Window window,
        MethodInfo restore, double[] fixture, string evidenceDir)
    {
        SelectPair(pair);
        Fill(pair, fixture);
        SetGear(pair, 0, ContactKey, 1.2);
        SetGear(pair, 0, BendingKey, 2.0);
        SetGear(pair, 1, BendingKey, 1.75);
        Pump();

        string path = Path.Combine(evidenceDir, "persistence.json");
        AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, path);
        Check(File.Exists(path), "AppDataStorage.SaveAllData wrote real project JSON");

        SetGear(pair, 0, ContactKey, 9.0);
        SetGear(pair, 0, BendingKey, 7.0);
        SetGear(pair, 1, BendingKey, 8.0);
        Pump();
        var loaded = AppDataStorage.LoadAllDataFromPath(path);
        Check(loaded != null, "AppDataStorage.LoadAllDataFromPath loaded saved project");
        if (loaded != null)
        {
            restore.Invoke(window, new object[] { loaded });
            Pump();
        }

        Check(Same(GetGear(pair, 0, ContactKey), 1.2, 1e-12) &&
              Same(GetGear(pair, 1, ContactKey), 1.2, 1e-12),
            "save/restore keeps shared SHmin 1.2 on both wheels");
        pair.UpdateDllInputDoubleList();
        var input = ReadInput(set);
        Check(Same(input[130], 1.2, 1e-12) && Same(input[138], 1.2, 1e-12) && Same(input[146], 1.2, 1e-12),
            "save/restore maps shared SHmin to input 130/138/146 = 1.2");
        Check(Same(input[131], 2.0, 1e-12) && Same(input[139], 1.75, 1e-12),
            "save/restore keeps SFmin input 131=2.0 and 139=1.75 independent");
        Check(Same(GetGear(pair, 0, BendingKey), 2.0, 1e-12) &&
              Same(GetGear(pair, 1, BendingKey), 1.75, 1e-12),
            "save/restore keeps SFmin UI values 2.0/1.75 independent");

        SetGear(pair, 0, ContactKey, 1.35);
        Pump();
        Check(Same(GetGear(pair, 0, ContactKey), 1.35, 1e-12) &&
              Same(GetGear(pair, 1, ContactKey), 1.35, 1e-12),
            "after restore shared binding still works sun->planet");
        pair.UpdateDllInputDoubleList();
        input = ReadInput(set);
        Check(Same(input[130], 1.35, 1e-12) && Same(input[138], 1.35, 1e-12) && Same(input[146], 1.35, 1e-12),
            "after restore sun SHmin edit writes 130/138/146 = 1.35");

        SetGear(pair, 1, ContactKey, 1.45);
        Pump();
        Check(Same(GetGear(pair, 0, ContactKey), 1.45, 1e-12) &&
              Same(GetGear(pair, 1, ContactKey), 1.45, 1e-12),
            "after restore shared binding still works planet->sun");
        pair.UpdateDllInputDoubleList();
        input = ReadInput(set);
        Check(Same(input[130], 1.45, 1e-12) && Same(input[138], 1.45, 1e-12) && Same(input[146], 1.45, 1e-12),
            "after restore planet SHmin edit writes 130/138/146 = 1.45");

        SetGear(pair, 0, BendingKey, 2.8);
        Pump();
        Check(Same(GetGear(pair, 0, BendingKey), 2.8, 1e-12) &&
              Same(GetGear(pair, 1, BendingKey), 1.75, 1e-12),
            "after restore SFmin sun edit does not synchronize planet");
        SetGear(pair, 1, BendingKey, 1.6);
        Pump();
        Check(Same(GetGear(pair, 0, BendingKey), 2.8, 1e-12) &&
              Same(GetGear(pair, 1, BendingKey), 1.6, 1e-12),
            "after restore SFmin planet edit does not synchronize sun");
        pair.UpdateDllInputDoubleList();
        input = ReadInput(set);
        Check(Same(input[131], 2.8, 1e-12) && Same(input[139], 1.6, 1e-12),
            "after restore SFmin input slots remain independent");
    }

    static void TestModificationKeys(CTANInvGearPair pair, CTANRVSet set, Window window,
        MethodInfo restore, double[] fixture, string evidenceDir)
    {
        var combo = FindComboInRow(pair, 0, 4, HelixKey);
        Check(combo != null, "helix combo available for key 3/4/5 persistence test");
        if (combo == null)
            return;

        foreach (int key in new[] { 3, 4, 5 })
        {
            SelectPair(pair);
            Fill(pair, fixture);
            Pump();
            Check(SelectComboByKey(combo, key), $"existing helix combo selects key {key}");
            Check(Same(GetGear(pair, 0, HelixKey), key, 1e-12),
                $"helix combo key {key} updates sun dictionary");
            pair.UpdateDllInputDoubleList();
            var input = ReadInput(set);
            Check(Same(input[127], key, 1e-12),
                $"helix combo key {key} writes input[127]={key} (got {input[127]:R})");

            var options = ReadComboOptions(combo);
            Check(options.Any(o => o.Id == key), $"helix combo still contains existing key {key}");
            if (key == 3)
            {
                string label = options.First(o => o.Id == 3).Label;
                Check(Normalize(label).Contains("cβ=0.5(fma+fsh)", StringComparison.Ordinal),
                    "key3 label premise present before save/restore");
            }
            else
            {
                string tooltip = Normalize(string.Join(" ", CollectComboDirectTips(pair, 0, 4, HelixKey, combo)));
                Check(tooltip.Contains("分析扭矩", StringComparison.Ordinal) &&
                      tooltip.Contains("最佳制造实践", StringComparison.Ordinal),
                    $"key{key} tooltip premise present before save/restore");
            }

            string path = Path.Combine(evidenceDir, $"combo-key-{key}.json");
            AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, path);
            int mutationKey = key == 3 ? 4 : 1;
            Check(SelectComboByKey(combo, mutationKey), $"helix combo can mutate away from key {key}");
            Check(Same(GetGear(pair, 0, HelixKey), mutationKey, 1e-12),
                $"helix combo mutation to key {mutationKey} updates dictionary");

            var loaded = AppDataStorage.LoadAllDataFromPath(path);
            Check(loaded != null, $"saved project for helix key {key} loaded");
            if (loaded != null)
            {
                restore.Invoke(window, new object[] { loaded });
                Pump();
            }
            Check(Same(GetGear(pair, 0, HelixKey), key, 1e-12),
                $"save/restore retains helix dictionary value {key}");
            Check(GetSelectedComboKey(combo) == key,
                $"save/restore retains real combo selection value {key}");
            pair.UpdateDllInputDoubleList();
            input = ReadInput(set);
            Check(Same(input[127], key, 1e-12),
                $"save/restore retains input[127]={key} (got {input[127]:R})");

            if (key == 3)
            {
                options = ReadComboOptions(combo);
                string label = options.First(o => o.Id == 3).Label;
                Check(Normalize(label).Contains("cβ=0.5(fma+fsh)", StringComparison.Ordinal),
                    "key3 label premise present after restore");
            }
            else
            {
                string tooltip = Normalize(string.Join(" ", CollectComboDirectTips(pair, 0, 4, HelixKey, combo)));
                Check(tooltip.Contains("分析扭矩", StringComparison.Ordinal) &&
                      tooltip.Contains("最佳制造实践", StringComparison.Ordinal),
                    $"key{key} tooltip premise present after restore");
            }
        }
    }

    static void PrepareOldConflictFile(string templateJson, string outputPath, bool sunFirst)
    {
        var root = JsonNode.Parse(templateJson)!.AsObject();
        var pageDict = root["PageDictData"]!.AsObject();
        if (!pageDict.TryGetPropertyValue("太阳轮", out _) ||
            !pageDict.TryGetPropertyValue("行星轮", out _))
            throw new InvalidDataException("saved project is missing 太阳轮/行星轮 pages");
        var sunPage = pageDict["太阳轮"]!.AsObject();
        var planetPage = pageDict["行星轮"]!.AsObject();
        sunPage[ContactKey] = JsonValue.Create(1.2);
        sunPage[BendingKey] = JsonValue.Create(2.0);
        planetPage[ContactKey] = JsonValue.Create(1.6);
        planetPage[BendingKey] = JsonValue.Create(1.75);

        var reordered = new JsonObject();
        foreach (var kv in pageDict)
        {
            if (kv.Key == "太阳轮" || kv.Key == "行星轮")
                continue;
            reordered[kv.Key] = kv.Value?.DeepClone();
        }
        var sunClone = sunPage.DeepClone();
        var planetClone = planetPage.DeepClone();
        if (sunFirst)
        {
            reordered["太阳轮"] = sunClone;
            reordered["行星轮"] = planetClone;
        }
        else
        {
            reordered["行星轮"] = planetClone;
            reordered["太阳轮"] = sunClone;
        }
        root["PageDictData"] = reordered;
        root["ShaftData"] = null;
        File.WriteAllText(outputPath,
            root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }),
            new UTF8Encoding(false));
    }

    static void TestOldConflictRestores(CTANInvGearPair pair, CTANRVSet set, Window window,
        MethodInfo restore, double[] fixture, string evidenceDir)
    {
        string oldDir = Path.Combine(evidenceDir, "old-projects");
        Directory.CreateDirectory(oldDir);
        SelectPair(pair);
        Fill(pair, fixture);
        string templatePath = Path.Combine(oldDir, "template.json");
        AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, templatePath);
        string templateJson = File.ReadAllText(templatePath);
        string sunFirstPath = Path.Combine(oldDir, "old-conflict-sun-first.json");
        string planetFirstPath = Path.Combine(oldDir, "old-conflict-planet-first.json");
        PrepareOldConflictFile(templateJson, sunFirstPath, true);
        PrepareOldConflictFile(templateJson, planetFirstPath, false);

        var variants = new[]
        {
            new { Name = "old-sun-first", Path = sunFirstPath, SunFirst = true },
            new { Name = "old-planet-first", Path = planetFirstPath, SunFirst = false },
        };
        foreach (var variant in variants)
        {
            var saved = AppDataStorage.LoadAllDataFromPath(variant.Path);
            Check(saved != null, $"{variant.Name}: old project loaded via AppDataStorage");
            if (saved == null)
                continue;
            var keys = saved.PageDictData.Keys.ToList();
            int sunIndex = keys.IndexOf("太阳轮");
            int planetIndex = keys.IndexOf("行星轮");
            Check(sunIndex >= 0 && planetIndex >= 0, $"{variant.Name}: PageDictData contains 太阳轮 and 行星轮");
            Check(variant.SunFirst ? sunIndex < planetIndex : planetIndex < sunIndex,
                $"{variant.Name}: loaded page iteration order matches constructed order");

            string beforeHash = Sha256File(variant.Path);
            long beforeLength = new FileInfo(variant.Path).Length;
            DateTime beforeWrite = File.GetLastWriteTimeUtc(variant.Path);
            var dirBefore = SnapshotDirectory(oldDir);

            restore.Invoke(window, new object[] { saved });
            Pump();

            Check(Same(GetGear(pair, 0, ContactKey), 1.2, 1e-12) &&
                  Same(GetGear(pair, 1, ContactKey), 1.2, 1e-12),
                $"{variant.Name}: old sun 1.2 / planet 1.6 restores both to old sun value 1.2");
            Check(Same(GetGear(pair, 0, BendingKey), 2.0, 1e-12) &&
                  Same(GetGear(pair, 1, BendingKey), 1.75, 1e-12),
                $"{variant.Name}: old SFmin 2.0/1.75 restored independently (not shared)");
            pair.UpdateDllInputDoubleList();
            var input = ReadInput(set);
            Check(Same(input[130], 1.2, 1e-12) && Same(input[138], 1.2, 1e-12) && Same(input[146], 1.2, 1e-12),
                $"{variant.Name}: input 130/138/146 all equal old sun value 1.2");
            Check(Same(input[131], 2.0, 1e-12) && Same(input[139], 1.75, 1e-12),
                $"{variant.Name}: input SFmin slots 131/139 stay 2.0/1.75");

            var tips = CollectShminTooltips(pair, window, out var texts);
            bool conflict = tips.Any(HasConflictExplanation);
            Check(conflict, $"{variant.Name}: UI tooltip explains old-value conflict");
            Check(tips.Any(HasSharedExplanation) || texts.Any(HasSharedExplanation),
                $"{variant.Name}: UI still explains shared SHmin value");
            Observations[$"{variant.Name}ConflictTooltip"] =
                string.Join(" | ", tips.Where(HasConflictExplanation).Distinct());

            string afterHash = Sha256File(variant.Path);
            long afterLength = new FileInfo(variant.Path).Length;
            DateTime afterWrite = File.GetLastWriteTimeUtc(variant.Path);
            Check(beforeHash == afterHash && beforeLength == afterLength && beforeWrite == afterWrite,
                $"{variant.Name}: original AppSavedData file was not silently rewritten to disk");
            var dirAfter = SnapshotDirectory(oldDir);
            bool sameDir = dirBefore.Count == dirAfter.Count &&
                           dirBefore.All(kv => dirAfter.TryGetValue(kv.Key, out var value) && value == kv.Value);
            Check(sameDir, $"{variant.Name}: RestoreProjectData did not write/normalize project files");

            SetGear(pair, 0, BendingKey, 3.0);
            Pump();
            Check(Same(GetGear(pair, 0, BendingKey), 3.0, 1e-12) &&
                  Same(GetGear(pair, 1, BendingKey), 1.75, 1e-12),
                $"{variant.Name}: SFmin sun edit after restore does not synchronize planet");
            SetGear(pair, 1, BendingKey, 1.5);
            Pump();
            Check(Same(GetGear(pair, 0, BendingKey), 3.0, 1e-12) &&
                  Same(GetGear(pair, 1, BendingKey), 1.5, 1e-12),
                $"{variant.Name}: SFmin planet edit after restore does not synchronize sun");
        }
    }

    static void PrepareOldSharedFieldFile(string templateJson, string outputPath, bool sunFirst,
        bool omitSunSharedFields, double sunHelix, double sunProfile, double sunFavourable,
        double planetHelix, double planetProfile, double planetFavourable)
    {
        var root = JsonNode.Parse(templateJson)!.AsObject();
        var pageDict = root["PageDictData"]!.AsObject();
        if (!pageDict.TryGetPropertyValue("太阳轮", out _) ||
            !pageDict.TryGetPropertyValue("行星轮", out _))
            throw new InvalidDataException("saved project is missing 太阳轮/行星轮 pages");
        var sunPage = pageDict["太阳轮"]!.AsObject();
        var planetPage = pageDict["行星轮"]!.AsObject();
        if (omitSunSharedFields)
        {
            sunPage.Remove(HelixKey);
            sunPage.Remove(ProfileKey);
            sunPage.Remove(ContactPatternKey);
        }
        else
        {
            sunPage[HelixKey] = JsonValue.Create(sunHelix);
            sunPage[ProfileKey] = JsonValue.Create(sunProfile);
            sunPage[ContactPatternKey] = JsonValue.Create(sunFavourable);
        }
        planetPage[HelixKey] = JsonValue.Create(planetHelix);
        planetPage[ProfileKey] = JsonValue.Create(planetProfile);
        planetPage[ContactPatternKey] = JsonValue.Create(planetFavourable);

        var reordered = new JsonObject();
        foreach (var kv in pageDict)
        {
            if (kv.Key == "太阳轮" || kv.Key == "行星轮")
                continue;
            reordered[kv.Key] = kv.Value?.DeepClone();
        }
        var sunClone = sunPage.DeepClone();
        var planetClone = planetPage.DeepClone();
        if (sunFirst)
        {
            reordered["太阳轮"] = sunClone;
            reordered["行星轮"] = planetClone;
        }
        else
        {
            reordered["行星轮"] = planetClone;
            reordered["太阳轮"] = sunClone;
        }
        root["PageDictData"] = reordered;
        root["ShaftData"] = null;
        File.WriteAllText(outputPath,
            root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }),
            new UTF8Encoding(false));
    }

    static bool SavedPageHasNumber(JsonElement page, string key, double expected)
    {
        return page.TryGetProperty(key, out var value) &&
               value.ValueKind == JsonValueKind.Number &&
               value.TryGetDouble(out double number) &&
               Same(number, expected, 1e-12);
    }

    static bool CheckSavedSharedPage(JsonElement root, string pageName, double expectedHelix,
        double expectedProfile, double expectedFavourable)
    {
        if (!root.TryGetProperty("PageDictData", out var pageDict) ||
            !pageDict.TryGetProperty(pageName, out var page) ||
            page.ValueKind != JsonValueKind.Object)
            return false;
        return SavedPageHasNumber(page, HelixKey, expectedHelix) &&
               SavedPageHasNumber(page, ProfileKey, expectedProfile) &&
               SavedPageHasNumber(page, ContactPatternKey, expectedFavourable);
    }

    static void RunOldSharedVariant(CTANInvGearPair pair, CTANRVSet set, Window window,
        MethodInfo restore, string oldDir, string variantName, string oldPath,
        bool sunFirst, int expectedHelix, int expectedProfile, int expectedFavourable,
        bool postLoadEditFromSun)
    {
        var saved = AppDataStorage.LoadAllDataFromPath(oldPath);
        Check(saved != null, $"{variantName}: old project loaded via AppDataStorage");
        if (saved == null)
            return;
        var keys = saved.PageDictData.Keys.ToList();
        int sunIndex = keys.IndexOf("太阳轮");
        int planetIndex = keys.IndexOf("行星轮");
        Check(sunIndex >= 0 && planetIndex >= 0, $"{variantName}: PageDictData contains 太阳轮 and 行星轮");
        Check(sunFirst ? sunIndex < planetIndex : planetIndex < sunIndex,
            $"{variantName}: loaded page iteration order matches constructed order");

        string beforeHash = Sha256File(oldPath);
        long beforeLength = new FileInfo(oldPath).Length;
        DateTime beforeWrite = File.GetLastWriteTimeUtc(oldPath);
        var dirBefore = SnapshotDirectory(oldDir);

        restore.Invoke(window, new object[] { saved });
        Pump();

        CheckSharedComboState(pair, set, HelixKey, expectedHelix, 127, 135,
            $"{variantName}: old restore helix");
        CheckSharedComboState(pair, set, ProfileKey, expectedProfile, 128, 136,
            $"{variantName}: old restore profile");
        CheckSharedComboState(pair, set, ContactPatternKey, expectedFavourable, 126, 134,
            $"{variantName}: old restore favourable");

        string afterHash = Sha256File(oldPath);
        long afterLength = new FileInfo(oldPath).Length;
        DateTime afterWrite = File.GetLastWriteTimeUtc(oldPath);
        Check(beforeHash == afterHash && beforeLength == afterLength && beforeWrite == afterWrite,
            $"{variantName}: original old project JSON was not silently rewritten to disk");
        var dirAfter = SnapshotDirectory(oldDir);
        bool sameDir = dirBefore.Count == dirAfter.Count &&
                       dirBefore.All(kv => dirAfter.TryGetValue(kv.Key, out var value) && value == kv.Value);
        Check(sameDir, $"{variantName}: RestoreProjectData did not write/normalize old project files");

        string resavedPath = Path.Combine(oldDir, variantName + "-resaved.json");
        AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, resavedPath);
        Check(File.Exists(resavedPath), $"{variantName}: resaved normalized project JSON written");
        using (var savedDoc = JsonDocument.Parse(File.ReadAllText(resavedPath)))
        {
            bool pagesOk =
                CheckSavedSharedPage(savedDoc.RootElement, "太阳轮", expectedHelix, expectedProfile, expectedFavourable) &&
                CheckSavedSharedPage(savedDoc.RootElement, "行星轮", expectedHelix, expectedProfile, expectedFavourable);
            Check(pagesOk,
                $"{variantName}: resaved JSON stores shared sun helix/profile/favourable values on both pages");
        }

        int altHelix = expectedHelix == 1 ? 6 : 1;
        int altProfile = expectedProfile == 1 ? 0 : 1;
        int altFav = expectedFavourable == 1 ? 0 : 1;
        int firstGear = postLoadEditFromSun ? 0 : 1;
        int secondGear = 1 - firstGear;
        CheckSharedComboEdit(pair, set, firstGear, HelixKey, altHelix, 127, 135,
            $"{variantName}: post-load helix gear{firstGear}");
        CheckSharedComboEdit(pair, set, secondGear, HelixKey, expectedHelix, 127, 135,
            $"{variantName}: post-load helix gear{secondGear}");
        CheckSharedComboEdit(pair, set, firstGear, ProfileKey, altProfile, 128, 136,
            $"{variantName}: post-load profile gear{firstGear}");
        CheckSharedComboEdit(pair, set, secondGear, ProfileKey, expectedProfile, 128, 136,
            $"{variantName}: post-load profile gear{secondGear}");
        CheckSharedComboEdit(pair, set, firstGear, ContactPatternKey, altFav, 126, 134,
            $"{variantName}: post-load favourable gear{firstGear}");
        CheckSharedComboEdit(pair, set, secondGear, ContactPatternKey, expectedFavourable, 126, 134,
            $"{variantName}: post-load favourable gear{secondGear}");

        var reopened = AppDataStorage.LoadAllDataFromPath(resavedPath);
        Check(reopened != null, $"{variantName}: resaved project loaded for reopen");
        if (reopened != null)
        {
            restore.Invoke(window, new object[] { reopened });
            Pump();
        }
        CheckSharedComboState(pair, set, HelixKey, expectedHelix, 127, 135,
            $"{variantName}: reopen helix");
        CheckSharedComboState(pair, set, ProfileKey, expectedProfile, 128, 136,
            $"{variantName}: reopen profile");
        CheckSharedComboState(pair, set, ContactPatternKey, expectedFavourable, 126, 134,
            $"{variantName}: reopen favourable");

        CheckSharedComboEdit(pair, set, secondGear, HelixKey, altHelix, 127, 135,
            $"{variantName}: post-reopen helix gear{secondGear}");
        CheckSharedComboEdit(pair, set, firstGear, ProfileKey, altProfile, 128, 136,
            $"{variantName}: post-reopen profile gear{firstGear}");
        CheckSharedComboEdit(pair, set, secondGear, ContactPatternKey, altFav, 126, 134,
            $"{variantName}: post-reopen favourable gear{secondGear}");

        Check(Sha256File(oldPath) == beforeHash &&
              new FileInfo(oldPath).Length == beforeLength &&
              File.GetLastWriteTimeUtc(oldPath) == beforeWrite,
            $"{variantName}: original old project JSON still untouched after resave/reopen");
    }

    static void TestOldSharedFieldRestores(CTANInvGearPair pair, CTANRVSet set, Window window,
        MethodInfo restore, double[] fixture, string evidenceDir)
    {
        string oldDir = Path.Combine(evidenceDir, "old-shared-fields");
        Directory.CreateDirectory(oldDir);
        SelectPair(pair);
        Fill(pair, fixture);
        Pump();
        string templatePath = Path.Combine(oldDir, "template.json");
        AppDataStorage.SaveAllData(null, MainWindow.sPageIDDict.Values, templatePath);
        string templateJson = File.ReadAllText(templatePath);

        string sunFirstPath = Path.Combine(oldDir, "old-shared-sun-first.json");
        string planetFirstPath = Path.Combine(oldDir, "old-shared-planet-first.json");
        PrepareOldSharedFieldFile(templateJson, sunFirstPath, true, false,
            5.0, 1.0, 1.0, 1.0, 0.0, 0.0);
        PrepareOldSharedFieldFile(templateJson, planetFirstPath, false, false,
            5.0, 1.0, 1.0, 1.0, 0.0, 0.0);
        RunOldSharedVariant(pair, set, window, restore, oldDir, "old-shared-sun-first",
            sunFirstPath, true, 5, 1, 1, true);
        RunOldSharedVariant(pair, set, window, restore, oldDir, "old-shared-planet-first",
            planetFirstPath, false, 5, 1, 1, false);

        // Missing sun fields: keep pre-load sun values (set through real combos) instead of planet JSON values.
        SelectPair(pair);
        Fill(pair, fixture);
        Pump();
        CheckSharedComboEdit(pair, set, 0, HelixKey, 4, 127, 135,
            "missing-sun pre-load helix from sun");
        CheckSharedComboEdit(pair, set, 0, ProfileKey, 1, 128, 136,
            "missing-sun pre-load profile from sun");
        CheckSharedComboEdit(pair, set, 0, ContactPatternKey, 1, 126, 134,
            "missing-sun pre-load favourable from sun");
        string missingSunPath = Path.Combine(oldDir, "old-shared-missing-sun.json");
        PrepareOldSharedFieldFile(templateJson, missingSunPath, true, true,
            0.0, 0.0, 0.0, 1.0, 0.0, 0.0);
        RunOldSharedVariant(pair, set, window, restore, oldDir, "old-shared-missing-sun",
            missingSunPath, true, 4, 1, 1, true);
    }

    static string Sha256File(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    static Dictionary<string, string> SnapshotDirectory(string directory)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(directory, "*", SearchOption.TopDirectoryOnly)
                     .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(file);
            result[Path.GetFileName(file)] =
                $"{info.Length}:{info.LastWriteTimeUtc.ToString("O", CultureInfo.InvariantCulture)}:{Sha256File(file)}";
        }
        return result;
    }

    static void CaptureEvidence(Window window, CTANInvGearPair pair, string evidenceDir)
    {
        SelectPair(pair);
        var inputTab = window.FindName("mInputTab") as TabItem;
        if (inputTab != null)
        {
            inputTab.IsSelected = true;
            Pump();
        }
        var pairTabField = typeof(CTANInvGearPair)
            .GetField("mPairInnerTab", BindingFlags.Instance | BindingFlags.NonPublic);
        if (pairTabField?.GetValue(pair) is TabControl pairTabs && pairTabs.Items.Count > 3)
        {
            pairTabs.SelectedIndex = 3;
            Pump();
        }
        Capture((FrameworkElement)window.Content, Path.Combine(evidenceDir, "input-shared-contact.png"));
        var outputTab = window.FindName("mOutputTab") as TabItem;
        if (outputTab != null)
        {
            outputTab.IsSelected = true;
            Pump();
        }
        Capture((FrameworkElement)window.Content, Path.Combine(evidenceDir, "output.png"));
        if (inputTab != null)
        {
            inputTab.IsSelected = true;
            Pump();
        }
    }

    static void Capture(FrameworkElement element, string path)
    {
        element.Measure(new Size(1280, 860));
        element.Arrange(new Rect(0, 0, 1280, 860));
        element.UpdateLayout();
        Pump();
        var image = new RenderTargetBitmap(1280, 860, 96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        png.Save(stream);
    }

    static void WriteResult(string evidenceDir, string runtimeDir, string fixturePath)
    {
        Observations["fixturePath"] = fixturePath;
        Observations["runtimeDir"] = runtimeDir;
        string nativePath = Path.Combine(runtimeDir, "RVReducerBasic.dll");
        if (File.Exists(nativePath))
            Observations["rvReducerBasicSha256"] = Sha256File(nativePath);
        string json = JsonSerializer.Serialize(new
        {
            passCount = PassCount,
            failCount = Failures.Count,
            failures = Failures,
            observations = Observations,
        }, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        });
        File.WriteAllText(Path.Combine(evidenceDir, "result.json"), json);
    }
}
