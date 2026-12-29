using System;
using System.Collections.Generic;
using System.Linq;

namespace RVReducerDesignApp
{
    public enum ShellSearchResultKind
    {
        Part,
        Parameter,
        Command
    }

    public sealed class ShellCommandDefinition
    {
        public ShellCommandDefinition(string id, string title, string subtitle, string[] aliases)
        {
            Id = id;
            Title = title;
            Subtitle = subtitle;
            Aliases = aliases;
        }

        public string Id { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string[] Aliases { get; }
    }

    /// <summary>已有命令入口清单；只映射现有按钮/页签，不新增计算或外部服务调用。</summary>
    public static class ShellCommandCatalog
    {
        public static IReadOnlyList<ShellCommandDefinition> Commands { get; } = new[]
        {
            new ShellCommandDefinition("open", "导入工程", "将 JSON 工程文件导入本地工程库", new[] { "打开", "工程", "JSON" }),
            new ShellCommandDefinition("save", "保存当前工程", "保存到当前本地工程库", new[] { "保存", "工程", "草稿" }),
            new ShellCommandDefinition("export", "导出工程或报告", "导出为 JSON 文件或 PDF 报告", new[] { "导出", "报告", "JSON", "PDF" }),
            new ShellCommandDefinition("project-manage", "工程管理", "工程库 · 打开工程管理窗口", new[] { "工程", "工程库", "管理", "项目", "项目库" }),
            new ShellCommandDefinition("project-new", "新建工程", "工程库 · 新建独立工程", new[] { "新建", "新工程", "项目", "工程" }),
            new ShellCommandDefinition("project-rename", "重命名当前工程", "工程库 · 修改当前工程显示名称（不改模型数据键）", new[] { "重命名", "改名", "名称", "工程" }),
            new ShellCommandDefinition("compute", "计算当前对象", "当前对象 · 定位并聚焦“计算”按钮，请点击执行；按当前对象范围计算整机、渐开线齿轮副或摆线针轮副", new[] { "计算", "校核" }),
            new ShellCommandDefinition("gear-recommend", "齿轮推荐", "当前工程 · 打开已有齿轮推荐面板", new[] { "推荐", "齿轮", "设计" }),
            new ShellCommandDefinition("shaft-recommend", "曲轴自动设计", "打开设计条件与当前曲轴方案", new[] { "轴推荐", "推荐", "轴", "曲轴", "设计" }),
            new ShellCommandDefinition("bearing-db", "轴承数据库", "当前工程 · 打开已有轴承数据库窗口", new[] { "数据库", "轴承", "查询" }),
            new ShellCommandDefinition("help", "使用帮助", "当前工程 · 打开已有帮助窗口", new[] { "帮助", "说明" }),
            new ShellCommandDefinition("ai", "AI 助手", "当前工程 · 打开已有 AI 助手页签", new[] { "ai", "助手", "对话" }),
            new ShellCommandDefinition("appearance", "外观设置", "当前工程 · 打开已有外观设置面板", new[] { "外观", "主题", "字号", "设置" }),
            new ShellCommandDefinition("exit", "退出", "关闭当前主窗口", new[] { "退出", "关闭" })
        };
    }

    public sealed class ShellSearchResult
    {
        public string GroupTitle { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public string SubTitle { get; init; } = string.Empty;
        public ShellSearchResultKind Kind { get; init; }
        public ShellNavigationObject? NavigationObject { get; init; }
        public ShellParameterEntry? Parameter { get; init; }
        public ShellCommandDefinition? Command { get; init; }
        public string SearchText { get; init; } = string.Empty;
    }

    public sealed class ShellNavigationSearchIndex
    {
        private readonly IReadOnlyList<ShellSearchResult> mParts;
        private readonly IReadOnlyList<ShellSearchResult> mParameters;
        private readonly IReadOnlyList<ShellSearchResult> mCommands;

        public ShellNavigationSearchIndex(
            IReadOnlyList<ShellSearchResult> parts,
            IReadOnlyList<ShellSearchResult> parameters,
            IReadOnlyList<ShellSearchResult> commands)
        {
            mParts = parts;
            mParameters = parameters;
            mCommands = commands;
        }

        public IReadOnlyList<ShellSearchResult> Query(string? rawQuery)
        {
            string query = (rawQuery ?? string.Empty).Trim();
            string[] tokens = query.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var results = new List<ShellSearchResult>();
            AppendGroup(mParts, tokens, results);
            AppendGroup(mParameters, tokens, results);
            AppendGroup(mCommands, tokens, results);
            return results;
        }

        private static void AppendGroup(
            IReadOnlyList<ShellSearchResult> source,
            string[] tokens,
            List<ShellSearchResult> target)
        {
            foreach (ShellSearchResult item in source)
            {
                if (tokens.Length == 0)
                {
                    target.Add(item);
                    continue;
                }
                bool match = true;
                foreach (string token in tokens)
                {
                    if (item.SearchText.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                    target.Add(item);
            }
        }
    }

    public static class ShellNavigationSearch
    {
        public const string PartsGroupTitle = "部件";
        public const string CommandsGroupTitle = "命令";

        public static ShellNavigationSearchIndex BuildIndex(
            CTANRVSet rvSet,
            IReadOnlyList<ShellNavigationModule> modules,
            CTANBasicContentPageObj? currentObject,
            string currentObjectDisplayName,
            IReadOnlyList<ShellParameterEntry> parameters)
        {
            var parts = new List<ShellSearchResult>();
            var seenObjects = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);
            foreach (ShellNavigationModule module in modules)
            {
                foreach (ShellNavigationObject navigationObject in module.Objects)
                {
                    if (!seenObjects.Add(navigationObject.PageObject))
                        continue;
                    string originalHeader = navigationObject.OriginalHeader;
                    string dataKey = navigationObject.PageObject.GetDataKey();
                    string subtitle = "当前工程 · 所属模块：" + module.Title;
                    string searchText = navigationObject.DisplayName + " " + subtitle + " " + originalHeader + " " + dataKey;
                    parts.Add(new ShellSearchResult
                    {
                        GroupTitle = PartsGroupTitle,
                        Title = navigationObject.DisplayName,
                        SubTitle = subtitle,
                        Kind = ShellSearchResultKind.Part,
                        NavigationObject = navigationObject,
                        SearchText = searchText
                    });
                }
            }

            var parameterResults = new List<ShellSearchResult>();
            string scopeName = string.IsNullOrWhiteSpace(currentObjectDisplayName)
                ? "未选择对象"
                : currentObjectDisplayName;
            string parameterGroupTitle = "当前对象参数（" + scopeName + "）";
            foreach (ShellParameterEntry parameter in parameters)
            {
                string? owner = parameter.OwnerDisplayName;
                if (string.IsNullOrWhiteSpace(owner))
                    owner = scopeName;
                // 仅显示层按当前单位模式格式化；Entry.Unit 与 SearchText 仍保持原始 canonical 单位。
                string unitText = string.IsNullOrWhiteSpace(parameter.Unit)
                    ? string.Empty
                    : " " + ShellUnitDisplay.FormatCurrent(parameter.Unit);
                string subtitle = "所属对象：" + owner + " · 分类：" + parameter.Category + " · 当前值：" + parameter.ValueText + unitText;
                string searchText = string.Join(" ", new[]
                {
                    parameter.Label,
                    parameter.Unit,
                    owner,
                    parameter.Category,
                    parameter.TabHeader,
                    scopeName
                });
                parameterResults.Add(new ShellSearchResult
                {
                    GroupTitle = parameterGroupTitle,
                    Title = parameter.Label,
                    SubTitle = subtitle,
                    Kind = ShellSearchResultKind.Parameter,
                    Parameter = parameter,
                    SearchText = searchText
                });
            }

            var commands = new List<ShellSearchResult>();
            foreach (ShellCommandDefinition command in ShellCommandCatalog.Commands)
            {
                string searchText = command.Title + " " + string.Join(" ", command.Aliases) + " 命令";
                commands.Add(new ShellSearchResult
                {
                    GroupTitle = CommandsGroupTitle,
                    Title = command.Title,
                    SubTitle = command.Subtitle,
                    Kind = ShellSearchResultKind.Command,
                    Command = command,
                    SearchText = searchText
                });
            }

            return new ShellNavigationSearchIndex(parts, parameterResults, commands);
        }
    }
}
