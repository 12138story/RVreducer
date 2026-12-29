using System;

namespace RVReducerDesignApp
{
    /// <summary>参数说明页显示的本地说明与来源；没有明确本地来源时只给出“暂无专用说明”。</summary>
    public sealed class ShellParameterHelpInfo
    {
        public ShellParameterHelpInfo(string description, string source)
        {
            Description = description;
            Source = source;
        }

        public string Description { get; }
        public string Source { get; }
    }

    public static class ShellParameterHelpCatalog
    {
        public const string NoDedicatedDescriptionText = "暂无专用说明";

        private const string HelpDocSource = "原程序帮助文档《开始使用》";
        private const string HelpDocNotesSource = HelpDocSource + " · 注意事项";
        private const string HelpDocLocationSource = HelpDocSource + " · 定位参数说明";

        /// <summary>
        /// 只收录原程序随附帮助文档中有明确文字说明的字段；未收录字段不回退到网页演示说明，
        /// 也不编造公式或工程定义。
        /// </summary>
        public static ShellParameterHelpInfo GetHelp(ShellParameterEntry? entry)
        {
            if (entry == null)
                return new ShellParameterHelpInfo(NoDedicatedDescriptionText, string.Empty);

            string label = (entry.Label ?? string.Empty).Trim();
            string objectName = (entry.ObjectDisplayName ?? string.Empty).Trim();
            string category = (entry.Category ?? string.Empty).Trim();

            if (label == "设计齿宽" && objectName.Contains("针轮", StringComparison.Ordinal))
            {
                return new ShellParameterHelpInfo(
                    "针轮的设计齿宽是摆线轮0和摆线轮1的设计齿宽之和。",
                    HelpDocNotesSource);
            }

            if (label == "齿廓变位系数")
            {
                return new ShellParameterHelpInfo(
                    "齿廓变位系数均要设置为正值。",
                    HelpDocNotesSource);
            }

            if (label == "减速器输出力矩")
            {
                return new ShellParameterHelpInfo(
                    "在进行齿轮推荐时，选择曲轴固定时，减速器输出力矩需要设置为负值。",
                    HelpDocNotesSource);
            }

            if (category.Contains("定位", StringComparison.Ordinal)
                && (label == "定位面距基准面距离" || label == "Y方向偏移"))
            {
                if (objectName == "行星轮" || objectName == "太阳轮")
                {
                    return new ShellParameterHelpInfo(
                        "只需要初始设定一个行星轮的定位参数即可，太阳轮的定位参数会自动进行更新。",
                        HelpDocLocationSource);
                }

                if (objectName.Contains("轴承", StringComparison.Ordinal)
                    || objectName.Contains("支承", StringComparison.Ordinal))
                {
                    return new ShellParameterHelpInfo(
                        "轴承的定位参数会在轴计算后自动更新，滚针轴承位于摆线轮下。",
                        HelpDocLocationSource);
                }
            }

            return new ShellParameterHelpInfo(NoDedicatedDescriptionText, string.Empty);
        }
    }
}
