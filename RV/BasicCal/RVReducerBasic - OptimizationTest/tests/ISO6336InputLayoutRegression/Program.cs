using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RvCalc;

internal static class Program
{
    private const int TotalInput = 174;
    private const int DivideLength = 34;
    private const int OutputPerGear = 142;
    private const int OutputTotal = 284;
    private const int MaxSamples = 16;

    private const int SunApp = 125;
    private const int PlanetApp = 133;
    private const int CommonApp = 141;
    private const int Assemble = 164;

    // Native consumers:
    // InvoluteSingleGearProperties.cpp DefineApplicationData:
    //   [reverse, favorable, helix, profile, blank, SHmin, SFmin] (+ reserved slot 7)
    // TANInvoluteGear.cpp DefineGearPairAssembleData:
    //   [type, stiffFlag, dsh, offset, span] (+ reserved slot 5)
    private const int SunBlank = 129;
    private const int SunSHmin = 130;
    private const int SunSFmin = 131;
    private const int SunAppReserved = 132;
    private const int PlanetBlank = 137;
    private const int PlanetSHmin = 138;
    private const int PlanetSFmin = 139;
    private const int PlanetAppReserved = 140;
    private const int CommonSHmin = 146;
    private const int CommonSFmin = 147;
    private const int AssemblyType = 164;
    private const int AssemblyStiff = 165;
    private const int AssemblyDsh = 166;
    private const int AssemblyOffset = 167;
    private const int AssemblySpan = 168;
    private const int AssemblyReserved = 169;

    private static readonly int[] ExpectedDivide =
    {
        174, 284,
        31, 3, 93, 93,
        8, 4, 32, 125,
        8, 3, 24, 149,
        6, 2, 12, 161,
        3, 1, 3, 164,
        6, 1, 6, 170,
        2, 2, 4, 142,
        142, 2, 284, 284
    };

    private static readonly List<CheckResult> Checks = new();
    private static readonly List<string> Failures = new();
    private static readonly Dictionary<string, object?> Inputs = new();
    private static readonly Dictionary<string, object?> Observations = new();
    private static readonly Dictionary<string, object?> Coverage = new();
    private static string _resultPath = "";
    private static string _subcommand = "";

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

    private sealed class CompareResult
    {
        public int Count { get; set; }
        public int MismatchCount { get; set; }
        public double MaxAbs { get; set; }
        public double MaxRel { get; set; }
        public List<object> Samples { get; set; } = new();
    }

    private static bool Same(double a, double b) =>
        double.IsFinite(a) && double.IsFinite(b) && a == b;

    private static bool Close(double actual, double expected, double relTol = 1e-9, double absTol = 1e-9)
    {
        if (!double.IsFinite(actual) || !double.IsFinite(expected)) return false;
        var scale = Math.Max(Math.Abs(actual), Math.Abs(expected));
        return Math.Abs(actual - expected) <= absTol + relTol * scale;
    }

    private static void Check(string id, bool passed, string detail, object? differences = null)
    {
        Checks.Add(new CheckResult { Id = id, Passed = passed, Detail = detail, Differences = differences });
        Console.WriteLine((passed ? "PASS " : "FAIL ") + id + ": " + detail);
        if (!passed) Failures.Add(id + ": " + detail);
    }

    private static void RequireInput(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static string Sha256OfFile(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    private static CompareResult CompareValues(
        double[] current,
        double[] reference,
        double relTol,
        double absTol,
        Func<int, bool>? include = null,
        bool exact = false)
    {
        var result = new CompareResult();
        if (current.Length != reference.Length)
        {
            result.MismatchCount = Math.Abs(current.Length - reference.Length);
            result.Count = result.MismatchCount;
            result.Samples.Add(new { lengthMismatch = true, current = current.Length, reference = reference.Length });
            return result;
        }

        for (int i = 0; i < current.Length; i++)
        {
            if (include != null && !include(i)) continue;
            result.Count++;
            var a = current[i];
            var b = reference[i];
            var finite = double.IsFinite(a) && double.IsFinite(b);
            var diff = finite ? Math.Abs(a - b) : double.PositiveInfinity;
            var scale = finite ? Math.Max(Math.Abs(a), Math.Abs(b)) : double.PositiveInfinity;
            if (finite && diff > result.MaxAbs) result.MaxAbs = diff;
            if (finite && scale > 0 && diff / scale > result.MaxRel) result.MaxRel = diff / scale;

            var ok = exact ? Same(a, b) : finite && diff <= absTol + relTol * (finite ? scale : 0);
            if (!ok)
            {
                result.MismatchCount++;
                if (result.Samples.Count < MaxSamples)
                    result.Samples.Add(new { index = i, current = a, reference = b });
            }
        }
        return result;
    }

    private static CompareResult CompareArrayExact(double[] current, double[] reference, Func<int, bool>? include = null)
        => CompareValues(current, reference, 0, 0, include, exact: true);

    private static CompareResult CompareOutputs(double[] current, double[] reference, Func<int, bool>? include = null)
        => CompareValues(current, reference, 1e-9, 1e-9, include);

    private static CompareResult CompareArraysClose(double[] current, double[] reference)
        => CompareValues(current, reference, 1e-12, 1e-12);

    private static string DescribeCompare(CompareResult r) =>
        $"compared={r.Count}, mismatches={r.MismatchCount}, maxAbs={r.MaxAbs:G6}, maxRel={r.MaxRel:G6}";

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

    private static (string[] planetSlots, Dictionary<string, int> argLengths) LoadRegistryContract(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        RequireInput(root.TryGetProperty("interfaces", out var interfaces), "registry JSON missing 'interfaces'");
        JsonElement? desc = null;
        foreach (var item in interfaces.EnumerateArray())
        {
            if (item.TryGetProperty("name", out var name) && name.GetString() == "CalInvGearStress2")
            {
                desc = item;
                break;
            }
        }
        if (!desc.HasValue) throw new InvalidDataException("registry JSON missing CalInvGearStress2");
        var descEl = desc.Value;

        var argLengths = new Dictionary<string, int>();
        if (descEl.TryGetProperty("args", out var args))
        {
            foreach (var arg in args.EnumerateArray())
            {
                if (arg.TryGetProperty("name", out var n) && arg.TryGetProperty("length", out var len))
                    argLengths[n.GetString() ?? ""] = len.GetInt32();
            }
        }

        List<string>? planetSlots = null;
        if (descEl.TryGetProperty("params", out var parameters))
        {
            foreach (var p in parameters.EnumerateArray())
            {
                bool isPlanet = false;
                if (p.TryGetProperty("name", out var pn) && pn.GetString() == "行星轮个数")
                    isPlanet = true;
                if (p.TryGetProperty("alias", out var alias))
                {
                    foreach (var a in alias.EnumerateArray())
                        if (a.GetString() == "planetCount") isPlanet = true;
                }
                if (!isPlanet) continue;

                planetSlots = new List<string>();
                if (p.TryGetProperty("slot", out var slot)) planetSlots.Add(slot.GetString() ?? "");
                if (p.TryGetProperty("slots", out var slots))
                    foreach (var s in slots.EnumerateArray())
                        planetSlots.Add(s.GetString() ?? "");
                break;
            }
        }
        RequireInput(planetSlots != null, "registry CalInvGearStress2 missing planetCount parameter");
        return (planetSlots!.ToArray(), argLengths);
    }

    private static (int[] divide, double[] input) LoadExample1Fixture(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        RequireInput(root.TryGetProperty("divide", out var divEl), "example1 JSON missing 'divide'");
        RequireInput(root.TryGetProperty("cases", out var cases), "example1 JSON missing 'cases'");
        RequireInput(cases.TryGetProperty("baseline", out var baseline), "example1 JSON missing cases.baseline");
        RequireInput(baseline.TryGetProperty("input", out var inputEl), "example1 baseline missing 'input'");

        int[] divide = divEl.EnumerateArray().Select(v => v.GetInt32()).ToArray();
        double[] input;
        if (inputEl.ValueKind == JsonValueKind.String)
        {
            var text = inputEl.GetString() ?? "";
            var parts = text.Replace(',', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            input = parts.Select(p => double.Parse(p, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
        }
        else if (inputEl.ValueKind == JsonValueKind.Array)
        {
            input = inputEl.EnumerateArray().Select(v => v.GetDouble()).ToArray();
        }
        else
        {
            throw new InvalidDataException("example1 baseline input must be a whitespace string or numeric array");
        }
        return (divide, input);
    }

    private static InvGearInput BuilderFromFixture(double[] fixture)
    {
        var b = new InvGearInput();
        Array.Copy(fixture, 0, b.太阳轮几何, 0, 31);
        Array.Copy(fixture, 31, b.行星轮几何, 0, 31);
        Array.Copy(fixture, 62, b.公共几何, 0, 9);
        // The public builder stores pressure/helix angles in degrees and ToArray converts to radians.
        b.公共几何[1] = fixture[63] / AngleUtil.Degree;
        b.公共几何[2] = fixture[64] / AngleUtil.Degree;

        Array.Copy(fixture, 93, b.太阳轮材料, 0, 8);
        Array.Copy(fixture, 101, b.太阳轮加工, 0, 8);
        Array.Copy(fixture, 109, b.行星轮材料, 0, 8);
        Array.Copy(fixture, 117, b.行星轮加工, 0, 8);
        Array.Copy(fixture, 125, b.太阳轮应用, 0, 8);
        Array.Copy(fixture, 133, b.行星轮应用, 0, 8);
        Array.Copy(fixture, 141, b.公共应用, 0, 8);
        Array.Copy(fixture, 149, b.太阳轮公差, 0, 6);
        Array.Copy(fixture, 155, b.行星轮公差, 0, 6);
        Array.Copy(fixture, 161, b.载荷, 0, 3);
        Array.Copy(fixture, 164, b.装配, 0, 6);
        Array.Copy(fixture, 170, b.太阳轮定位, 0, 2);
        Array.Copy(fixture, 172, b.行星轮定位, 0, 2);
        return b;
    }

    private static string SliceText(double[] values, int start, int count) =>
        string.Join(",", Enumerable.Range(start, count).Select(i => values[i].ToString("G9", CultureInfo.InvariantCulture)));

    private static void RunLayout(string templatePath, string registryPath)
    {
        Inputs["templateJson"] = templatePath;
        Inputs["registryJson"] = registryPath;
        Inputs["rvCalcAssembly"] = new
        {
            path = typeof(InvGearInput).Assembly.Location,
            sha256 = Sha256OfFile(typeof(InvGearInput).Assembly.Location)
        };

        double[] defaultArray = new InvGearInput().ToArray();
        int[] divide = InvGearInput.GetDivideIndex();
        RequireInput(defaultArray.Length == TotalInput, $"builder default length {defaultArray.Length}, expected {TotalInput}");
        RequireInput(divide.Length == DivideLength, $"divide length {divide.Length}, expected {DivideLength}");
        RequireInput(defaultArray.All(double.IsFinite), "builder default must contain only finite values");

        Observations["defaultSlots"] = new
        {
            sunApp125To132 = defaultArray[SunApp..(SunApp + 8)],
            planetApp133To140 = defaultArray[PlanetApp..(PlanetApp + 8)],
            commonApp141To148 = defaultArray[CommonApp..(CommonApp + 8)],
            assemble164To169 = defaultArray[Assemble..(Assemble + 6)],
            planetCount67 = defaultArray[67]
        };
        Observations["divide"] = divide;

        Check("builder.default.shapeAndFinite",
            defaultArray.Length == TotalInput && defaultArray.All(double.IsFinite),
            $"ToArray length={defaultArray.Length}; all finite={defaultArray.All(double.IsFinite)}");

        bool divideOk = divide.SequenceEqual(ExpectedDivide);
        Check("builder.divide34.unexpectedChange",
            divideOk,
            $"length={divide.Length}, exact canonical match={divideOk}; index29={divide[29]}",
            divideOk ? null : new { actual = divide, expected = ExpectedDivide });

        bool defaultAppSunOk = Enumerable.Range(SunApp, 8).All(i => Same(defaultArray[i], new double[] { 0, 1, 1, 0, 1, 1, 1, 0 }[i - SunApp]));
        bool defaultAppPlanetOk = Enumerable.Range(PlanetApp, 8).All(i => Same(defaultArray[i], new double[] { 0, 1, 1, 0, 1, 1, 1, 0 }[i - PlanetApp]));
        bool defaultCommonOk = Enumerable.Range(CommonApp, 8).All(i => Same(defaultArray[i], new double[] { 1.25, 1, 0, 320, 1, 1, 1, 0 }[i - CommonApp]));
        bool defaultAssembleOk = Enumerable.Range(Assemble, 6).All(i => Same(defaultArray[i], new double[] { 5, 0, 17, 0, 34, 0 }[i - Assemble]));
        Check("builder.default.nativeSlotContract",
            defaultAppSunOk && defaultAppPlanetOk && defaultCommonOk && defaultAssembleOk,
            $"sun=[{SliceText(defaultArray, SunApp, 8)}], planet=[{SliceText(defaultArray, PlanetApp, 8)}], common=[{SliceText(defaultArray, CommonApp, 8)}], assemble=[{SliceText(defaultArray, Assemble, 6)}]");

        bool defaultSlotsDetail = Same(defaultArray[67], 3)
            && Same(defaultArray[SunBlank], 1) && Same(defaultArray[SunSHmin], 1) && Same(defaultArray[SunSFmin], 1) && Same(defaultArray[SunAppReserved], 0)
            && Same(defaultArray[PlanetBlank], 1) && Same(defaultArray[PlanetSHmin], 1) && Same(defaultArray[PlanetSFmin], 1) && Same(defaultArray[PlanetAppReserved], 0)
            && Same(defaultArray[CommonSHmin], 1) && Same(defaultArray[CommonSFmin], 1)
            && Same(defaultArray[AssemblyType], 5) && Same(defaultArray[AssemblyStiff], 0) && Same(defaultArray[AssemblyDsh], 17)
            && Same(defaultArray[AssemblyOffset], 0) && Same(defaultArray[AssemblySpan], 34) && Same(defaultArray[AssemblyReserved], 0);
        Check("builder.default.slotPositions",
            defaultSlotsDetail,
            $"67={defaultArray[67]}, sun[129..132]={SliceText(defaultArray, 129, 4)}, planet[137..140]={SliceText(defaultArray, 137, 4)}, common[146..147]={SliceText(defaultArray, 146, 2)}, assemble[164..169]={SliceText(defaultArray, 164, 6)}");

        // Asymmetric contract values required for the layout regression.
        var builder = new InvGearInput();
        builder.太阳轮应用[5] = 1.5; // SHmin -> native slot 130
        builder.太阳轮应用[6] = 2.0; // SFmin -> native slot 131
        builder.行星轮应用[5] = 1.3; // SHmin -> native slot 138
        builder.行星轮应用[6] = 1.75; // SFmin -> native slot 139
        builder.装配[2] = 100; // dsh -> native slot 166
        builder.装配[3] = 5;   // offset -> native slot 167
        builder.装配[4] = 125; // span -> native slot 168
        double[] asymmetric = builder.ToArray();
        RequireInput(asymmetric.All(double.IsFinite), "asymmetric builder input must be finite");

        Observations["asymmetricSlots"] = new
        {
            sunApp125To132 = asymmetric[SunApp..(SunApp + 8)],
            planetApp133To140 = asymmetric[PlanetApp..(PlanetApp + 8)],
            commonApp141To148 = asymmetric[CommonApp..(CommonApp + 8)],
            assemble164To169 = asymmetric[Assemble..(Assemble + 6)]
        };

        bool slot130 = Same(asymmetric[SunSHmin], 1.5);
        bool slot131 = Same(asymmetric[SunSFmin], 2.0);
        bool slot132 = Same(asymmetric[SunAppReserved], 0);
        bool slot138 = Same(asymmetric[PlanetSHmin], 1.3);
        bool slot139 = Same(asymmetric[PlanetSFmin], 1.75);
        bool slot140 = Same(asymmetric[PlanetAppReserved], 0);
        bool slot166 = Same(asymmetric[AssemblyDsh], 100);
        bool slot167 = Same(asymmetric[AssemblyOffset], 5);
        bool slot168 = Same(asymmetric[AssemblySpan], 125);
        bool slot169 = Same(asymmetric[AssemblyReserved], 0);
        bool slot129 = Same(asymmetric[SunBlank], 1);
        bool slot137 = Same(asymmetric[PlanetBlank], 1);
        Check("builder.asymmetric.slotMapping",
            slot130 && slot131 && slot132 && slot138 && slot139 && slot140 && slot166 && slot167 && slot168 && slot169 && slot129 && slot137,
            $"sun SHmin[130]={asymmetric[SunSHmin]}, SFmin[131]={asymmetric[SunSFmin]}, reserved[132]={asymmetric[SunAppReserved]}; " +
            $"planet SHmin[138]={asymmetric[PlanetSHmin]}, SFmin[139]={asymmetric[PlanetSFmin]}, reserved[140]={asymmetric[PlanetAppReserved]}; " +
            $"assembles dsh[166]={asymmetric[AssemblyDsh]}, offset[167]={asymmetric[AssemblyOffset]}, span[168]={asymmetric[AssemblySpan]}, reserved[169]={asymmetric[AssemblyReserved]}; " +
            $"blank129={asymmetric[SunBlank]}, blank137={asymmetric[PlanetBlank]}");

        var expectedChanged = new HashSet<int>
        {
            SunSHmin, SunSFmin, PlanetSHmin, PlanetSFmin, AssemblyDsh, AssemblyOffset, AssemblySpan
        };
        var asymDiffs = CompareArraysClose(asymmetric, defaultArray);
        int[] changedIndices = Enumerable.Range(0, TotalInput)
            .Where(i => !Same(asymmetric[i], defaultArray[i]))
            .ToArray();
        bool onlyExpectedChanged = changedIndices.Length == expectedChanged.Count
            && changedIndices.All(expectedChanged.Contains);
        Check("builder.asymmetric.other167Unchanged",
            onlyExpectedChanged,
            $"changed indices=[{string.Join(",", changedIndices)}], expected=[{string.Join(",", expectedChanged.OrderBy(i => i))}]",
            onlyExpectedChanged ? null : new { changedIndices, expected = expectedChanged.OrderBy(i => i).ToArray(), maxAbs = asymDiffs.MaxAbs });

        // Planet count must only change slot 67 and not blank type (129/137) or dsh (166).
        var planetBuilder = new InvGearInput();
        planetBuilder.太阳轮应用[5] = 1.5;
        planetBuilder.太阳轮应用[6] = 2.0;
        planetBuilder.行星轮应用[5] = 1.3;
        planetBuilder.行星轮应用[6] = 1.75;
        planetBuilder.装配[2] = 100;
        planetBuilder.装配[3] = 5;
        planetBuilder.装配[4] = 125;
        double[] beforePlanet = planetBuilder.ToArray();
        planetBuilder.行星轮个数 = 4;
        double[] afterPlanet = planetBuilder.ToArray();
        int[] planetChanged = Enumerable.Range(0, TotalInput)
            .Where(i => !Same(afterPlanet[i], beforePlanet[i]))
            .ToArray();
        bool planetCountOnly67 = planetChanged.Length == 1 && planetChanged[0] == 67
            && Same(afterPlanet[67], 4)
            && Same(afterPlanet[SunBlank], 1) && Same(afterPlanet[PlanetBlank], 1)
            && Same(afterPlanet[AssemblyDsh], 100) && Same(afterPlanet[AssemblyOffset], 5) && Same(afterPlanet[AssemblySpan], 125)
            && Same(afterPlanet[SunSHmin], 1.5) && Same(afterPlanet[SunSFmin], 2.0)
            && Same(afterPlanet[PlanetSHmin], 1.3) && Same(afterPlanet[PlanetSFmin], 1.75);
        Observations["planetCountChangedIndices"] = planetChanged;
        Check("builder.planetCount.onlySlot67",
            planetCountOnly67,
            $"planetCount 3->4 changed indices=[{string.Join(",", planetChanged)}]; 67={afterPlanet[67]}, " +
            $"blank129={afterPlanet[SunBlank]}, blank137={afterPlanet[PlanetBlank]}, dsh166={afterPlanet[AssemblyDsh]}, offset167={afterPlanet[AssemblyOffset]}, span168={afterPlanet[AssemblySpan]}",
            planetCountOnly67 ? null : new { changed = planetChanged, samples = planetChanged.Take(MaxSamples).Select(i => new { index = i, before = beforePlanet[i], after = afterPlanet[i] }).ToArray() });

        // SetDefaults restores every default field including corrected app/assembly slots.
        var resetBuilder = new InvGearInput();
        resetBuilder.太阳轮应用[4] = 9;
        resetBuilder.太阳轮应用[5] = 1.5;
        resetBuilder.太阳轮应用[6] = 2.0;
        resetBuilder.太阳轮应用[7] = 7;
        resetBuilder.行星轮应用[4] = 8;
        resetBuilder.行星轮应用[5] = 1.3;
        resetBuilder.行星轮应用[6] = 1.75;
        resetBuilder.行星轮应用[7] = 6;
        resetBuilder.公共应用[2] = 45;
        resetBuilder.装配[2] = 100;
        resetBuilder.装配[3] = 5;
        resetBuilder.装配[4] = 125;
        resetBuilder.行星轮个数 = 6;
        resetBuilder.法向模数 = 99;
        resetBuilder.太阳轮定位[0] = 77;
        resetBuilder.SetDefaults();
        double[] resetArray = resetBuilder.ToArray();
        var resetDiffs = CompareArrayExact(resetArray, defaultArray);
        bool resetSlotOk = Same(resetArray[67], 3)
            && Same(resetArray[SunApp + 4], 1) && Same(resetArray[SunSHmin], 1) && Same(resetArray[SunSFmin], 1) && Same(resetArray[SunAppReserved], 0)
            && Same(resetArray[PlanetApp + 4], 1) && Same(resetArray[PlanetSHmin], 1) && Same(resetArray[PlanetSFmin], 1) && Same(resetArray[PlanetAppReserved], 0)
            && Same(resetArray[CommonApp + 2], 0)
            && Same(resetArray[AssemblyDsh], 17) && Same(resetArray[AssemblyOffset], 0) && Same(resetArray[AssemblySpan], 34);
        Check("builder.setDefaults.restoresAll",
            resetDiffs.MismatchCount == 0 && resetSlotOk,
            $"{DescribeCompare(resetDiffs)}; slot67={resetArray[67]}, sunApp[129..132]={SliceText(resetArray, 129, 4)}, assemble[164..169]={SliceText(resetArray, 164, 6)}",
            resetDiffs.MismatchCount == 0 ? null : resetDiffs.Samples);

        // MapFromRecommend maps geometry/common/load but must not overwrite app/assemble or blank/dsh.
        var mapBuilder = new InvGearInput();
        mapBuilder.太阳轮应用[5] = 1.5;
        mapBuilder.太阳轮应用[6] = 2.0;
        mapBuilder.行星轮应用[5] = 1.3;
        mapBuilder.行星轮应用[6] = 1.75;
        mapBuilder.公共应用[2] = 0;
        mapBuilder.装配[2] = 100;
        mapBuilder.装配[3] = 5;
        mapBuilder.装配[4] = 125;
        double[] beforeMap = mapBuilder.ToArray();
        double[] recommend = new double[91];
        recommend[0] = 2.5;   // mn
        recommend[1] = 20;    // alpha (deg)
        recommend[2] = 0;     // beta (deg)
        recommend[3] = 135;   // aw
        recommend[4] = 1;     // gear pair type
        recommend[5] = 4;     // planet count
        recommend[6] = 0;     // driving gear
        recommend[7] = 0;     // j_bn
        recommend[8] = 123.5; // speed
        for (int i = 9; i <= 70; i++) recommend[i] = 10.0 + i;
        for (int i = 71; i <= 88; i++) recommend[i] = i - 70;
        recommend[89] = 777;
        recommend[90] = 123.5;
        RequireInput(recommend.All(double.IsFinite), "recommend mapping fixture must be finite");
        mapBuilder.MapFromRecommend(recommend);
        double[] mapped = mapBuilder.ToArray();
        RequireInput(mapped.All(double.IsFinite), "mapped builder input must be finite");

        bool geomSunOk = Enumerable.Range(0, 31).All(i => Same(mapped[i], recommend[9 + i]));
        bool geomPlanetOk = Enumerable.Range(0, 31).All(i => Same(mapped[31 + i], recommend[40 + i]));
        bool commonOk = Same(mapped[62], recommend[0])
            && Same(mapped[63], recommend[1] * AngleUtil.Degree)
            && Same(mapped[64], recommend[2] * AngleUtil.Degree)
            && Same(mapped[65], recommend[3])
            && Same(mapped[66], recommend[4])
            && Same(mapped[67], recommend[5])
            && Same(mapped[68], recommend[6])
            && Same(mapped[69], recommend[7])
            && Same(mapped[70], recommend[8]);
        bool loadOk = Same(mapped[161], 777) && Same(mapped[162], 123.5) && Same(mapped[163], beforeMap[163]);
        var appAsmUnchanged = CompareArrayExact(mapped, beforeMap, i => i >= 125 && i <= 148 || i >= 164 && i <= 169);
        bool noPollution = Same(mapped[SunBlank], 1) && Same(mapped[PlanetBlank], 1)
            && Same(mapped[SunSHmin], 1.5) && Same(mapped[SunSFmin], 2.0)
            && Same(mapped[PlanetSHmin], 1.3) && Same(mapped[PlanetSFmin], 1.75)
            && Same(mapped[AssemblyDsh], 100) && Same(mapped[AssemblyOffset], 5) && Same(mapped[AssemblySpan], 125)
            && Same(mapped[AssemblyReserved], 0);
        Check("builder.mapFromRecommend.mappingAndNoPollution",
            geomSunOk && geomPlanetOk && commonOk && loadOk && appAsmUnchanged.MismatchCount == 0 && noPollution,
            $"sunGeom={geomSunOk}, planetGeom={geomPlanetOk}, common={commonOk}, load={loadOk}, app/asmChanged={appAsmUnchanged.MismatchCount}, " +
            $"mapped planetCount67={mapped[67]}, blank129={mapped[SunBlank]}, blank137={mapped[PlanetBlank]}, dsh166={mapped[AssemblyDsh]}, offset167={mapped[AssemblyOffset]}, span168={mapped[AssemblySpan]}",
            appAsmUnchanged.MismatchCount == 0 ? null : appAsmUnchanged.Samples);

        // Current template defaults must match the real compiled builder and the 34-element divide contract.
        TemplateData template = LoadTemplate(templatePath);
        RequireInput(template.Div.Length == DivideLength && template.In.Length == TotalInput, "template shape invalid");
        RequireInput(template.In.All(double.IsFinite), "template input must be finite");
        bool templateDivOk = template.Div.SequenceEqual(ExpectedDivide);
        Check("template.div34.matchesCanonicalAndBuilder",
            templateDivOk && template.Div.SequenceEqual(divide),
            $"template div length={template.Div.Length}, canonical match={templateDivOk}, builder match={template.Div.SequenceEqual(divide)}, index29={template.Div[29]}",
            templateDivOk ? null : new { actual = template.Div, expected = ExpectedDivide });

        var templateDiffs = CompareArrayExact(template.In, defaultArray);
        Observations["templateVsBuilder"] = new { mismatchCount = templateDiffs.MismatchCount, samples = templateDiffs.Samples };
        Check("template.defaultsMatchCompiledBuilder",
            templateDiffs.MismatchCount == 0,
            $"{DescribeCompare(templateDiffs)}; template[129..132]={SliceText(template.In, 129, 4)}, template[137..140]={SliceText(template.In, 137, 4)}, template[164..169]={SliceText(template.In, 164, 6)}",
            templateDiffs.MismatchCount == 0 ? null : templateDiffs.Samples);

        // Registry must declare planetCount only at in[67], not in app/assembly slots.
        var (planetSlots, argLengths) = LoadRegistryContract(registryPath);
        bool registeredPlanetOk = planetSlots.Length == 1 && planetSlots[0] == "in[67]";
        Observations["registryPlanetCountSlots"] = planetSlots;
        Observations["registryArgLengths"] = argLengths;
        Check("registry.planetCountOnlyIn67",
            registeredPlanetOk,
            $"planetCount slots=[{string.Join(",", planetSlots)}], expected=[in[67]]",
            registeredPlanetOk ? null : new { actual = planetSlots, expected = new[] { "in[67]" } });

        argLengths.TryGetValue("div", out int divLen);
        argLengths.TryGetValue("in", out int inLen);
        argLengths.TryGetValue("out", out int outLen);
        bool argLengthsOk = divLen == 34 && inLen == 174 && outLen == 284;
        Check("registry.argsLengths174And34",
            argLengthsOk,
            $"div={divLen}, in={inLen}, out={outLen}");

        // Repeated ToArray on the same mutated builder stays stable.
        double[] repeatFirst = builder.ToArray();
        double[] repeatSecond = builder.ToArray();
        var repeatDiffs = CompareArrayExact(repeatSecond, repeatFirst);
        Check("builder.repeatToArray.stable",
            repeatDiffs.MismatchCount == 0,
            DescribeCompare(repeatDiffs));
        Coverage["builderSlots"] = TotalInput;
        Coverage["divideSlots"] = DivideLength;
        Coverage["templateSlots"] = TotalInput;
        Coverage["asymmetricSHmin"] = new { sun = 1.5, planet = 1.3 };
        Coverage["asymmetricSFmin"] = new { sun = 2.0, planet = 1.75 };
        Coverage["assembly"] = new { dsh = 100, offset = 5, span = 125 };
    }

    private sealed class NativeStress : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string? lpPathName);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void StressFn(IntPtr div, IntPtr input, IntPtr output);

        private readonly IntPtr _lib;
        private readonly StressFn _fn;

        public string DllPath { get; }

        public NativeStress(string path)
        {
            DllPath = Path.GetFullPath(path);
            if (!File.Exists(DllPath))
                throw new FileNotFoundException("RVReducerBasic.dll not found", DllPath);
            SetDllDirectory(Path.GetDirectoryName(DllPath));
            _lib = NativeLibrary.Load(DllPath);
            var export = NativeLibrary.GetExport(_lib, "CalInvGearStress2");
            _fn = Marshal.GetDelegateForFunctionPointer<StressFn>(export);
        }

        public double[] Call(int[] divide, double[] input)
        {
            if (divide.Length != DivideLength) throw new ArgumentException("divide must contain 34 ints");
            if (input.Length != TotalInput) throw new ArgumentException("input must contain 174 doubles");
            IntPtr pDiv = Marshal.AllocHGlobal(divide.Length * sizeof(int));
            IntPtr pIn = Marshal.AllocHGlobal(input.Length * sizeof(double));
            IntPtr pOut = Marshal.AllocHGlobal(OutputTotal * sizeof(double));
            try
            {
                Marshal.Copy(divide, 0, pDiv, divide.Length);
                Marshal.Copy(input, 0, pIn, input.Length);
                Marshal.Copy(new double[OutputTotal], 0, pOut, OutputTotal);
                _fn(pDiv, pIn, pOut);
                var output = new double[OutputTotal];
                Marshal.Copy(pOut, output, 0, OutputTotal);
                return output;
            }
            finally
            {
                Marshal.FreeHGlobal(pDiv);
                Marshal.FreeHGlobal(pIn);
                Marshal.FreeHGlobal(pOut);
            }
        }

        public void Dispose()
        {
            if (_lib != IntPtr.Zero) NativeLibrary.Free(_lib);
        }
    }

    private static void RunNative(string example1Path, string productDllPath)
    {
        Inputs["example1Json"] = example1Path;
        Inputs["productDll"] = productDllPath;
        Inputs["rvCalcAssembly"] = new
        {
            path = typeof(InvGearInput).Assembly.Location,
            sha256 = Sha256OfFile(typeof(InvGearInput).Assembly.Location)
        };
        Inputs["productDllSha256"] = Sha256OfFile(productDllPath);

        var (fixtureDivide, fixture) = LoadExample1Fixture(example1Path);
        RequireInput(fixtureDivide.Length == DivideLength && fixtureDivide.SequenceEqual(ExpectedDivide),
            "example1 divide must match the canonical 34-element layout");
        RequireInput(fixture.Length == TotalInput && fixture.All(double.IsFinite),
            "example1 baseline input must contain 174 finite values");

        double baseSunSF = fixture[SunSFmin];
        double basePlanetSF = fixture[PlanetSFmin];
        RequireInput(double.IsFinite(baseSunSF) && baseSunSF > 0 && double.IsFinite(basePlanetSF) && basePlanetSF > 0,
            "fixture per-gear SFmin must be finite and positive");

        Observations["fixture"] = new
        {
            planetCount67 = fixture[67],
            sunApp125To132 = fixture[SunApp..(SunApp + 8)],
            planetApp133To140 = fixture[PlanetApp..(PlanetApp + 8)],
            commonApp141To148 = fixture[CommonApp..(CommonApp + 8)],
            assemble164To169 = fixture[Assemble..(Assemble + 6)],
            sunSFmin = baseSunSF,
            planetSFmin = basePlanetSF
        };
        bool fixtureSlotPrecondition = Same(fixture[SunBlank], 1)
            && Same(fixture[SunSHmin], 1) && Same(fixture[SunSFmin], 1) && Same(fixture[SunAppReserved], 0)
            && Same(fixture[PlanetBlank], 1)
            && Same(fixture[PlanetSHmin], 1) && Same(fixture[PlanetSFmin], 1) && Same(fixture[PlanetAppReserved], 0)
            && Same(fixture[AssemblyDsh], 100) && Same(fixture[AssemblyOffset], 0)
            && Same(fixture[AssemblySpan], 125) && Same(fixture[AssemblyReserved], 0);
        Check("native.fixture.correctedSlotPrecondition",
            fixtureSlotPrecondition,
            $"sun[129..132]={SliceText(fixture, 129, 4)}, planet[137..140]={SliceText(fixture, 137, 4)}, assemble[164..169]={SliceText(fixture, 164, 6)}");

        using var native = new NativeStress(productDllPath);
        double[] baseline = native.Call(fixtureDivide, fixture);
        bool baselineFinite = baseline.Length == OutputTotal && baseline.All(double.IsFinite);
        Check("native.baseline.all284Finite",
            baselineFinite,
            $"length={baseline.Length}, allFinite={baselineFinite}, sigmaFP sun out[5]={baseline[5]}, planet out[147]={baseline[147]}");
        Observations["baselineStress"] = new
        {
            sun0To5 = baseline[..6],
            planet0To5 = baseline[(OutputPerGear)..(OutputPerGear + 6)],
            sunSigmaFP = baseline[5],
            planetSigmaFP = baseline[147]
        };

        // SFmin is native per-gear application slot 6: sun in[131], planet in[139].
        // Eq. 5 sigmaFP denominator response is checked relative to the observed baseline:
        // expected_new = baseline_sigmaFP * baseline_SFmin / new_SFmin.
        var sunVariantInput = (double[])fixture.Clone();
        sunVariantInput[SunSFmin] = 2.0;
        double[] sunVariant = native.Call(fixtureDivide, sunVariantInput);
        bool sunVariantFinite = sunVariant.All(double.IsFinite);
        double sunExpected = baseline[5] * baseSunSF / 2.0;
        var sunOther = CompareOutputs(sunVariant, baseline, i => i != 5);
        Check("native.sfmin.sunInverseRatio",
            sunVariantFinite && Close(sunVariant[5], sunExpected),
            $"sun SFmin {baseSunSF}->2.0: out[5] actual={sunVariant[5]}, baseline={baseline[5]}, expected={sunExpected}, ratio={sunVariant[5] / baseline[5]:G9}");
        Check("native.sfmin.sunOtherOutputsUnchanged",
            sunVariantFinite && sunOther.MismatchCount == 0,
            $"{DescribeCompare(sunOther)}; planet out[147] actual={sunVariant[147]}, baseline={baseline[147]}",
            sunOther.MismatchCount == 0 ? null : sunOther.Samples);
        Observations["sfminSunVariant"] = new
        {
            newSunSFmin = 2.0,
            observedSigmaFP = sunVariant[5],
            expectedSigmaFP = sunExpected,
            observedRatio = sunVariant[5] / baseline[5],
            expectedRatio = baseSunSF / 2.0,
            otherOutputMismatches = sunOther.MismatchCount
        };

        var planetVariantInput = (double[])fixture.Clone();
        planetVariantInput[PlanetSFmin] = 1.75;
        double[] planetVariant = native.Call(fixtureDivide, planetVariantInput);
        bool planetVariantFinite = planetVariant.All(double.IsFinite);
        double planetExpected = baseline[147] * basePlanetSF / 1.75;
        var planetOther = CompareOutputs(planetVariant, baseline, i => i != 147);
        Check("native.sfmin.planetInverseRatio",
            planetVariantFinite && Close(planetVariant[147], planetExpected),
            $"planet SFmin {basePlanetSF}->1.75: out[147] actual={planetVariant[147]}, baseline={baseline[147]}, expected={planetExpected}, ratio={planetVariant[147] / baseline[147]:G9}");
        Check("native.sfmin.planetOtherOutputsUnchanged",
            planetVariantFinite && planetOther.MismatchCount == 0,
            $"{DescribeCompare(planetOther)}; sun out[5] actual={planetVariant[5]}, baseline={baseline[5]}",
            planetOther.MismatchCount == 0 ? null : planetOther.Samples);
        Observations["sfminPlanetVariant"] = new
        {
            newPlanetSFmin = 1.75,
            observedSigmaFP = planetVariant[147],
            expectedSigmaFP = planetExpected,
            observedRatio = planetVariant[147] / baseline[147],
            expectedRatio = basePlanetSF / 1.75,
            otherOutputMismatches = planetOther.MismatchCount
        };

        var bothVariantInput = (double[])fixture.Clone();
        bothVariantInput[SunSFmin] = 2.0;
        bothVariantInput[PlanetSFmin] = 1.75;
        double[] bothVariant = native.Call(fixtureDivide, bothVariantInput);
        bool bothFinite = bothVariant.All(double.IsFinite);
        double bothSunExpected = baseline[5] * baseSunSF / 2.0;
        double bothPlanetExpected = baseline[147] * basePlanetSF / 1.75;
        var bothOther = CompareOutputs(bothVariant, baseline, i => i != 5 && i != 147);
        Check("native.sfmin.bothInverseRatio",
            bothFinite && Close(bothVariant[5], bothSunExpected) && Close(bothVariant[147], bothPlanetExpected),
            $"out[5] actual={bothVariant[5]} expected={bothSunExpected}; out[147] actual={bothVariant[147]} expected={bothPlanetExpected}");
        Check("native.sfmin.bothOtherOutputsUnchanged",
            bothFinite && bothOther.MismatchCount == 0,
            DescribeCompare(bothOther),
            bothOther.MismatchCount == 0 ? null : bothOther.Samples);
        Observations["sfminBothVariant"] = new
        {
            sunSFmin = 2.0,
            planetSFmin = 1.75,
            sunObservedSigmaFP = bothVariant[5],
            sunExpectedSigmaFP = bothSunExpected,
            planetObservedSigmaFP = bothVariant[147],
            planetExpectedSigmaFP = bothPlanetExpected,
            otherOutputMismatches = bothOther.MismatchCount
        };

        // Non-zero assembly offset: dsh=100, offset=5, span=125 in native slots 166/167/168.
        // Builder public fields are set semantically; explicitCorrect is independently placed
        // directly into the native 174-array contract for interface-correspondence comparison.
        var builder = BuilderFromFixture(fixture);
        builder.太阳轮应用[4] = 1;
        builder.太阳轮应用[5] = 1.5;
        builder.太阳轮应用[6] = 2.0;
        builder.太阳轮应用[7] = 0;
        builder.行星轮应用[4] = 1;
        builder.行星轮应用[5] = 1.3;
        builder.行星轮应用[6] = 1.75;
        builder.行星轮应用[7] = 0;
        builder.装配[0] = 1;
        builder.装配[1] = 0;
        builder.装配[2] = 100;
        builder.装配[3] = 5;
        builder.装配[4] = 125;
        builder.装配[5] = 0;
        double[] builderArray = builder.ToArray();
        RequireInput(builderArray.Length == TotalInput && builderArray.All(double.IsFinite),
            "builder array for native assembly test must be finite");

        double[] explicitCorrect = (double[])fixture.Clone();
        explicitCorrect[SunBlank] = 1;
        explicitCorrect[SunSHmin] = 1.5;
        explicitCorrect[SunSFmin] = 2.0;
        explicitCorrect[SunAppReserved] = 0;
        explicitCorrect[PlanetBlank] = 1;
        explicitCorrect[PlanetSHmin] = 1.3;
        explicitCorrect[PlanetSFmin] = 1.75;
        explicitCorrect[PlanetAppReserved] = 0;
        explicitCorrect[AssemblyType] = 1;
        explicitCorrect[AssemblyStiff] = 0;
        explicitCorrect[AssemblyDsh] = 100;
        explicitCorrect[AssemblyOffset] = 5;
        explicitCorrect[AssemblySpan] = 125;
        explicitCorrect[AssemblyReserved] = 0;

        bool builderSlotsOk = Same(builderArray[SunBlank], 1)
            && Same(builderArray[SunSHmin], 1.5) && Same(builderArray[SunSFmin], 2.0) && Same(builderArray[SunAppReserved], 0)
            && Same(builderArray[PlanetBlank], 1)
            && Same(builderArray[PlanetSHmin], 1.3) && Same(builderArray[PlanetSFmin], 1.75) && Same(builderArray[PlanetAppReserved], 0)
            && Same(builderArray[AssemblyDsh], 100) && Same(builderArray[AssemblyOffset], 5)
            && Same(builderArray[AssemblySpan], 125) && Same(builderArray[AssemblyReserved], 0);
        Check("native.assembly.builderExplicitSlots",
            builderSlotsOk,
            $"sun[129..132]={SliceText(builderArray, 129, 4)}, planet[137..140]={SliceText(builderArray, 137, 4)}, assemble[164..169]={SliceText(builderArray, 164, 6)}");

        var arrayCompare = CompareArraysClose(builderArray, explicitCorrect);
        Check("native.assembly.builderArrayMatchesExplicitCorrectArray",
            arrayCompare.MismatchCount == 0,
            DescribeCompare(arrayCompare),
            arrayCompare.MismatchCount == 0 ? null : arrayCompare.Samples);

        double[] outBuilder = native.Call(fixtureDivide, builderArray);
        double[] outExplicit = native.Call(fixtureDivide, explicitCorrect);
        bool builderOutFinite = outBuilder.All(double.IsFinite);
        bool explicitOutFinite = outExplicit.All(double.IsFinite);
        var outputCompare = CompareOutputs(outBuilder, outExplicit);
        Check("native.assembly.builderOutputMatchesExplicitCorrectOutput",
            builderOutFinite && explicitOutFinite && outputCompare.MismatchCount == 0,
            $"builderFinite={builderOutFinite}, explicitFinite={explicitOutFinite}, {DescribeCompare(outputCompare)}",
            outputCompare.MismatchCount == 0 ? null : outputCompare.Samples);

        double[] explicitZeroOffset = (double[])explicitCorrect.Clone();
        explicitZeroOffset[AssemblyOffset] = 0;
        double[] outZeroOffset = native.Call(fixtureDivide, explicitZeroOffset);
        bool zeroFinite = outZeroOffset.All(double.IsFinite);
        int[] offsetChanged = Enumerable.Range(0, OutputTotal)
            .Where(i => !Close(outExplicit[i], outZeroOffset[i], 1e-9, 1e-9))
            .ToArray();
        var offsetCompare = CompareOutputs(outExplicit, outZeroOffset);
        Check("native.assembly.nonzeroOffsetObservedFinite",
            builderOutFinite && explicitOutFinite && zeroFinite && offsetChanged.Length > 0,
            $"finite builder={builderOutFinite}, offset5={explicitOutFinite}, offset0={zeroFinite}; changed output indices count={offsetChanged.Length}, maxAbs={offsetCompare.MaxAbs:G6}, maxRel={offsetCompare.MaxRel:G6}");
        Coverage["nativeCalls"] = 7;
        Coverage["sfminCases"] = new[] { "sun=2.0", "planet=1.75", "sun=2.0,planet=1.75" };
        Observations["assemblyNonzeroOffset"] = new
        {
            dsh = 100,
            offset = 5,
            span = 125,
            builderArrayVsExplicit = new { count = arrayCompare.Count, mismatches = arrayCompare.MismatchCount, maxAbs = arrayCompare.MaxAbs, maxRel = arrayCompare.MaxRel },
            builderOutputVsExplicit = new { count = outputCompare.Count, mismatches = outputCompare.MismatchCount, maxAbs = outputCompare.MaxAbs, maxRel = outputCompare.MaxRel },
            offset5VsOffset0 = new { changedCount = offsetChanged.Length, changedIndices = offsetChanged.Take(MaxSamples).ToArray(), maxAbs = offsetCompare.MaxAbs, maxRel = offsetCompare.MaxRel },
            stress = new
            {
                offset5 = new { sun0To5 = outExplicit[..6], planet0To5 = outExplicit[OutputPerGear..(OutputPerGear + 6)] },
                offset0 = new { sun0To5 = outZeroOffset[..6], planet0To5 = outZeroOffset[OutputPerGear..(OutputPerGear + 6)] }
            }
        };
    }

    private static void WriteResult(Exception? exception)
    {
        var scope = _subcommand switch
        {
            "layout" => "RvCalc public InvGearInput layout/template/registry contract only. Valid finite inputs only; no invalid-input robustness checks and no NaN equality. Does not certify full ISO 6336 calculations, WPF/AgentCalcTools, or native DLL output.",
            "native" => "Actual RVReducerBasic.dll CalInvGearStress2 calls with existing example1 baseline fixture. SFmin checks verify only the conditional inverse denominator ratio of sigmaFP relative to observed baseline, not independent recomputation of numerator factors or full ISO 6336-3. Non-zero assembly offset check is builder-to-explicit-correct-array interface correspondence plus observed sensitivity, not an independent ISO 6336-1 eq.59/KHbeta/KFbeta formula verification.",
            _ => "ISO6336 input layout regression."
        };
        var result = new
        {
            check = "ISO6336 InputLayoutRegression",
            subcommand = _subcommand,
            scope,
            inputs = Inputs,
            coverage = Coverage,
            passed = Failures.Count == 0 && exception == null,
            failures = Failures,
            exception = exception == null ? null : new { type = exception.GetType().FullName, message = exception.Message, detail = exception.ToString() },
            observations = Observations,
            checks = Checks
        };
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals
        };
        string? dir = Path.GetDirectoryName(_resultPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_resultPath, JsonSerializer.Serialize(result, options));
    }

    private static void Usage()
    {
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  ISO6336InputLayoutRegression layout <templateJson> <registryJson> <resultJson>");
        Console.Error.WriteLine("  ISO6336InputLayoutRegression native <example1Json> <RVReducerBasicDll> <resultJson>");
    }

    private static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Usage();
            return 2;
        }
        _subcommand = args[0].ToLowerInvariant();
        if (_subcommand == "layout")
        {
            if (args.Length != 4) { Usage(); return 2; }
            _resultPath = Path.GetFullPath(args[3]);
        }
        else if (_subcommand == "native")
        {
            if (args.Length != 4) { Usage(); return 2; }
            _resultPath = Path.GetFullPath(args[3]);
        }
        else
        {
            Usage();
            return 2;
        }

        try
        {
            if (_subcommand == "layout")
                RunLayout(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]));
            else
                RunNative(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]));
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
