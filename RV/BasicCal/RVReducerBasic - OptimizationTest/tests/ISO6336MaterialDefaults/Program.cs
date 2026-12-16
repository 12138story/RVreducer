using System.Text.Json;
using RvCalc;

internal static class Program
{
    private const int TotalInput = 174;
    private const int SunMfg0 = 101;
    private const int WheelMfg0 = 117;
    private const int OldDefault = 9;
    private const int EnumMaterialCount = 14;
    private const int MaxSamples = 16;

    private static readonly List<CheckResult> Checks = new();
    private static readonly List<string> Failures = new();
    private static readonly Dictionary<string, object?> Inputs = new();
    private static readonly Dictionary<string, object?> Observations = new();
    private static readonly Dictionary<string, object?> Coverage = new();

    private static int _expectedDefault = 10;
    private static string _resultPath = "";

    private sealed class CheckResult
    {
        public string Id { get; set; } = "";
        public bool Passed { get; set; }
        public string Detail { get; set; } = "";
        public object? Differences { get; set; }
    }

    private sealed class TemplateData
    {
        public int[] Div { get; set; } = Array.Empty<int>();
        public double[] In { get; set; } = Array.Empty<double>();
    }

    private static bool Same(double a, double b) => double.IsFinite(a) && double.IsFinite(b) && a == b;

    private static void Check(string id, bool passed, string detail, object? differences = null)
    {
        Checks.Add(new CheckResult { Id = id, Passed = passed, Detail = detail, Differences = differences });
        Console.WriteLine((passed ? "PASS " : "FAIL ") + id + ": " + detail);
        if (!passed) Failures.Add(id + ": " + detail);
    }

    private static object[] Differences(double[] current, double[] reference, Func<int, bool>? include = null)
    {
        if (current.Length != reference.Length)
            return new object[] { new { lengthMismatch = true, current = current.Length, reference = reference.Length } };
        return Enumerable.Range(0, current.Length)
            .Where(i => include == null || include(i))
            .Where(i => !Same(current[i], reference[i]))
            .Select(i => (object)new { index = i, current = current[i], reference = reference[i] })
            .ToArray();
    }

    private static void RequireInput(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static double[] LoadBuilderValues(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        RequireInput(doc.RootElement.TryGetProperty("values", out var values), "builder JSON missing 'values'");
        return values.EnumerateArray().Select(v => v.GetDouble()).ToArray();
    }

    private static TemplateData LoadTemplate(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        RequireInput(root.TryGetProperty("div", out var div), "template JSON missing 'div'");
        RequireInput(root.TryGetProperty("in", out var input), "template JSON missing 'in'");
        return new TemplateData
        {
            Div = div.EnumerateArray().Select(v => v.GetInt32()).ToArray(),
            In = input.EnumerateArray().Select(v => v.GetDouble()).ToArray()
        };
    }

    private static void Run(string[] args)
    {
        string beforeBuilderPath = Path.GetFullPath(args[0]);
        string beforeTemplatePath = Path.GetFullPath(args[1]);
        string currentTemplatePath = Path.GetFullPath(args[2]);

        Inputs["beforeBuilderJson"] = beforeBuilderPath;
        Inputs["beforeTemplateJson"] = beforeTemplatePath;
        Inputs["currentTemplateJson"] = currentTemplatePath;
        Inputs["resultJson"] = _resultPath;
        Inputs["expectedDefaultMaterialType"] = _expectedDefault;

        double[] beforeBuilder = LoadBuilderValues(beforeBuilderPath);
        TemplateData beforeTemplate = LoadTemplate(beforeTemplatePath);
        TemplateData currentTemplate = LoadTemplate(currentTemplatePath);

        RequireInput(beforeBuilder.Length == TotalInput, $"beforeBuilder.values length is {beforeBuilder.Length}, expected {TotalInput}");
        RequireInput(beforeTemplate.Div.Length == 34 && beforeTemplate.In.Length == TotalInput, "beforeTemplate shape invalid");
        RequireInput(currentTemplate.Div.Length == 34 && currentTemplate.In.Length == TotalInput, "currentTemplate shape invalid");

        RequireInput(beforeBuilder.All(double.IsFinite) && beforeTemplate.In.All(double.IsFinite) && currentTemplate.In.All(double.IsFinite), "input evidence must contain only finite numbers");

        Observations["beforeBuilder"] = new { sun101 = beforeBuilder[SunMfg0], wheel117 = beforeBuilder[WheelMfg0] };
        Observations["beforeTemplate"] = new { sun101 = beforeTemplate.In[SunMfg0], wheel117 = beforeTemplate.In[WheelMfg0] };
        Observations["currentTemplate"] = new { sun101 = currentTemplate.In[SunMfg0], wheel117 = currentTemplate.In[WheelMfg0] };

        Check("input.beforeBuilder.oldDefault9",
            Same(beforeBuilder[SunMfg0], OldDefault) && Same(beforeBuilder[WheelMfg0], OldDefault),
            $"values[101]={beforeBuilder[SunMfg0]}, values[117]={beforeBuilder[WheelMfg0]} (old default {OldDefault})");
        Check("input.beforeTemplate.oldDefault9",
            Same(beforeTemplate.In[SunMfg0], OldDefault) && Same(beforeTemplate.In[WheelMfg0], OldDefault),
            $"in[101]={beforeTemplate.In[SunMfg0]}, in[117]={beforeTemplate.In[WheelMfg0]} (old default {OldDefault})");

        double[] newDefault = new InvGearInput().ToArray();
        RequireInput(newDefault.All(double.IsFinite), "builder default must contain only finite numbers");
        Observations["newBuilderDefault"] = new { sun101 = newDefault[SunMfg0], wheel117 = newDefault[WheelMfg0] };

        // 1) Compiled InvGearInput default, two fresh rounds, other 172 fields equal old builder.
        Coverage["builderDefaultRounds"] = 2;
        for (int round = 1; round <= 2; round++)
        {
            double[] current = new InvGearInput().ToArray();
            bool materialOk = Same(current[SunMfg0], _expectedDefault) && Same(current[WheelMfg0], _expectedDefault);
            Check($"builder.default.round{round}.materialType",
                materialOk,
                $"ToArray()[101]={current[SunMfg0]}, [117]={current[WheelMfg0]}, expected={_expectedDefault}",
                materialOk ? null : new { sun101 = current[SunMfg0], wheel117 = current[WheelMfg0] });

            object[] otherDiffs = Differences(current, beforeBuilder, i => i != SunMfg0 && i != WheelMfg0);
            Check($"builder.default.round{round}.other172MatchBefore",
                otherDiffs.Length == 0,
                $"{otherDiffs.Length} differing indices outside 101/117 vs before builder",
                otherDiffs.Length == 0 ? null : otherDiffs);
        }

        // 2) Template div unchanged; only 101/117 changed, both to expected default.
        bool divEqual = beforeTemplate.Div.SequenceEqual(currentTemplate.Div);
        Check("template.divUnchanged", divEqual,
            $"div length before={beforeTemplate.Div.Length}, current={currentTemplate.Div.Length}, equal={divEqual}",
            divEqual ? null : new { before = beforeTemplate.Div, current = currentTemplate.Div });

        int[] changedIndices = Enumerable.Range(0, TotalInput)
            .Where(i => !Same(beforeTemplate.In[i], currentTemplate.In[i]))
            .ToArray();
        object[] templateDiffs = changedIndices
            .Select(i => (object)new { index = i, before = beforeTemplate.In[i], current = currentTemplate.In[i] })
            .ToArray();
        Observations["templateChangedIndices"] = changedIndices;
        bool onlyExpectedChanged = changedIndices.Length == 2
            && changedIndices.Contains(SunMfg0) && changedIndices.Contains(WheelMfg0);
        Check("template.only101And117Changed", onlyExpectedChanged,
            $"changed indices=[{string.Join(",", changedIndices)}]",
            templateDiffs);

        bool templateValuesOk = Same(currentTemplate.In[SunMfg0], _expectedDefault)
            && Same(currentTemplate.In[WheelMfg0], _expectedDefault);
        Check("template.current101And117AreExpected", templateValuesOk,
            $"in[101]={currentTemplate.In[SunMfg0]}, in[117]={currentTemplate.In[WheelMfg0]}, expected={_expectedDefault}",
            templateValuesOk ? null : new { sun101 = currentTemplate.In[SunMfg0], wheel117 = currentTemplate.In[WheelMfg0] });

        // 3) Enumerate materials 1..14 on both gears: 196 pairs x 2 rounds.
        Coverage["enumMaterialRange"] = "1..14";
        Coverage["enumPairs"] = EnumMaterialCount * EnumMaterialCount;
        Coverage["enumRounds"] = 2;
        Coverage["enumCases"] = 2 * EnumMaterialCount * EnumMaterialCount;
        int pairMismatchCount = 0;
        int otherMismatchCount = 0;
        int repeatMismatchCount = 0;
        var pairSamples = new List<object>();
        var otherSamples = new List<object>();
        var repeatSamples = new List<object>();
        for (int round = 1; round <= 2; round++)
        {
            for (int sun = 1; sun <= EnumMaterialCount; sun++)
            {
                for (int wheel = 1; wheel <= EnumMaterialCount; wheel++)
                {
                    var builder = new InvGearInput();
                    builder.太阳轮加工[0] = sun;
                    builder.行星轮加工[0] = wheel;
                    double[] first = builder.ToArray();
                    double[] second = builder.ToArray();

                    if (!Same(first[SunMfg0], sun) || !Same(first[WheelMfg0], wheel))
                    {
                        pairMismatchCount++;
                        if (pairSamples.Count < MaxSamples)
                            pairSamples.Add(new { round, sun, wheel, actualSun101 = first[SunMfg0], actualWheel117 = first[WheelMfg0] });
                    }

                    for (int i = 0; i < TotalInput; i++)
                    {
                        if (i == SunMfg0 || i == WheelMfg0) continue;
                        if (!Same(first[i], newDefault[i]))
                        {
                            otherMismatchCount++;
                            if (otherSamples.Count < MaxSamples)
                                otherSamples.Add(new { round, sun, wheel, index = i, current = first[i], newDefault = newDefault[i] });
                        }
                    }

                    object[] repeatDiffs = Differences(second, first);
                    if (repeatDiffs.Length != 0)
                    {
                        repeatMismatchCount += repeatDiffs.Length;
                        if (repeatSamples.Count < MaxSamples)
                            repeatSamples.Add(new { round, sun, wheel, differences = repeatDiffs.Take(4).ToArray() });
                    }
                }
            }
        }
        Check("builder.enum1to14.pairsKeepExplicitValues",
            pairMismatchCount == 0,
            $"392 cases (196 pairs x 2 rounds); {pairMismatchCount} mismatches at indices 101/117",
            pairMismatchCount == 0 ? null : new { count = pairMismatchCount, samples = pairSamples });
        Check("builder.enum1to14.other172MatchNewDefault",
            otherMismatchCount == 0,
            $"392 cases; {otherMismatchCount} differing field occurrences outside 101/117",
            otherMismatchCount == 0 ? null : new { count = otherMismatchCount, samples = otherSamples });
        Check("builder.enum1to14.repeatToArrayUnchanged",
            repeatMismatchCount == 0,
            $"392 cases; {repeatMismatchCount} differing field occurrences on repeated ToArray",
            repeatMismatchCount == 0 ? null : new { count = repeatMismatchCount, samples = repeatSamples });

        // 4) Explicit 9 must remain 9; no hidden +1 anywhere in ToArray.
        var both9Builder = new InvGearInput();
        both9Builder.太阳轮加工[0] = 9;
        both9Builder.行星轮加工[0] = 9;
        double[] both9 = both9Builder.ToArray();
        bool both9Ok = Same(both9[SunMfg0], 9) && Same(both9[WheelMfg0], 9);
        object[] both9OtherDiffs = Differences(both9, newDefault, i => i != SunMfg0 && i != WheelMfg0);
        Check("builder.explicit9.bothKept", both9Ok,
            $"ToArray()[101]={both9[SunMfg0]}, [117]={both9[WheelMfg0]}, expected=9/9 (no +1)",
            both9Ok ? null : new { sun101 = both9[SunMfg0], wheel117 = both9[WheelMfg0] });
        Check("builder.explicit9.other172MatchNewDefault",
            both9OtherDiffs.Length == 0,
            $"{both9OtherDiffs.Length} differing indices outside 101/117 vs new default",
            both9OtherDiffs.Length == 0 ? null : both9OtherDiffs);

        var sun9Builder = new InvGearInput();
        sun9Builder.太阳轮加工[0] = 9;
        double[] sun9 = sun9Builder.ToArray();
        Check("builder.explicit9.sunOnly",
            Same(sun9[SunMfg0], 9) && Same(sun9[WheelMfg0], newDefault[WheelMfg0]),
            $"ToArray()[101]={sun9[SunMfg0]} (expected 9), [117]={sun9[WheelMfg0]} (expected default {newDefault[WheelMfg0]})");

        var wheel9Builder = new InvGearInput();
        wheel9Builder.行星轮加工[0] = 9;
        double[] wheel9 = wheel9Builder.ToArray();
        Check("builder.explicit9.wheelOnly",
            Same(wheel9[SunMfg0], newDefault[SunMfg0]) && Same(wheel9[WheelMfg0], 9),
            $"ToArray()[101]={wheel9[SunMfg0]} (expected default {newDefault[SunMfg0]}), [117]={wheel9[WheelMfg0]} (expected 9)");

        // 5) SetDefaults resets material type to expected default and restores defaults.
        var resetBuilder = new InvGearInput();
        resetBuilder.太阳轮加工[0] = 3;
        resetBuilder.行星轮加工[0] = 7;
        resetBuilder.太阳轮几何[0] = 999;
        resetBuilder.法向模数 = 9;
        resetBuilder.SetDefaults();
        double[] resetArray = resetBuilder.ToArray();
        bool resetMaterialOk = Same(resetArray[SunMfg0], _expectedDefault) && Same(resetArray[WheelMfg0], _expectedDefault);
        Check("builder.setDefaults.resetsMaterialType", resetMaterialOk,
            $"ToArray()[101]={resetArray[SunMfg0]}, [117]={resetArray[WheelMfg0]}, expected={_expectedDefault}",
            resetMaterialOk ? null : new { sun101 = resetArray[SunMfg0], wheel117 = resetArray[WheelMfg0] });
        object[] resetDiffs = Differences(resetArray, newDefault);
        Check("builder.setDefaults.restoresDefaults",
            resetDiffs.Length == 0,
            $"{resetDiffs.Length} differing indices vs new default",
            resetDiffs.Length == 0 ? null : resetDiffs);

        // 6) Repeated ToArray on a fresh builder is unchanged.
        var repeatBuilder = new InvGearInput();
        double[] repeatFirst = repeatBuilder.ToArray();
        double[] repeatSecond = repeatBuilder.ToArray();
        object[] repeatDiff = Differences(repeatSecond, repeatFirst);
        Check("builder.repeatToArray.unchanged",
            repeatDiff.Length == 0,
            $"{repeatDiff.Length} differing indices between consecutive ToArray calls",
            repeatDiff.Length == 0 ? null : repeatDiff);
    }

    private static void WriteResult(Exception? exception)
    {
        var result = new
        {
            check = "EC16/F07 RvCalc InvGearInput default MaterialType contract",
            scope = "Local default/ToArray/template contract only; does not certify ISO 6336 material or strength calculations, native DLL, WPF, or Table 4 interpolation/St classification.",
            inputs = Inputs,
            expectedDefaultMaterialType = _expectedDefault,
            coverage = Coverage,
            passed = Failures.Count == 0 && exception == null,
            failures = Failures,
            exception = exception == null ? null : new { type = exception.GetType().FullName, message = exception.Message, detail = exception.ToString() },
            observations = Observations,
            checks = Checks
        };
        string? dir = Path.GetDirectoryName(_resultPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_resultPath, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("Usage: ISO6336MaterialDefaults <beforeBuilderJson> <beforeTemplateJson> <currentTemplateJson> <resultJson> [expectedDefaultMaterialType=10]");
            return 2;
        }
        _resultPath = Path.GetFullPath(args[3]);
        try
        {
            if (args.Length > 4)
            {
                if (!int.TryParse(args[4], out _expectedDefault))
                    throw new ArgumentException("expectedDefaultMaterialType must be an integer");
            }
            Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Failures.Add("exception: " + ex.Message);
            try { WriteResult(ex); } catch (Exception writeEx) { Console.Error.WriteLine(writeEx); }
            return 2;
        }

        WriteResult(null);
        Console.WriteLine(Failures.Count == 0 ? "RESULT PASS" : $"RESULT FAIL ({Failures.Count})");
        return Failures.Count == 0 ? 0 : 1;
    }
}
