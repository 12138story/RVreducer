namespace RvCalc;

/// <summary>已有渐开线强度输出的数值有效性；有限值不代表标准适用性验收。</summary>
public static class GearStrengthResultStatus
{
    public static string? InvalidReason(double[] output, int offset = 0)
    {
        if (offset < 0 || output.Length - offset < 284)
            return "强度输出不完整，不可用于验算。";
        string[] names = { "名义接触应力", "计算接触应力", "许用接触应力", "名义弯曲应力", "计算弯曲应力", "许用弯曲应力" };
        var failed = new List<string>();
        for (int g = 0; g < 2; g++)
            for (int j = 0; j < names.Length; j++)
                if (!double.IsFinite(output[offset + g * 142 + j]))
                    failed.Add($"{(g == 0 ? "小轮" : "大轮")}{names[j]}");
        return failed.Count == 0 ? null : "关键强度结果无效（" + string.Join("、", failed) + "），不可用于验算；其余输出仅供诊断。";
    }
}
