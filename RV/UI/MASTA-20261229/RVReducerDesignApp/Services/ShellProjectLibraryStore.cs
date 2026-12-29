using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;

namespace RVReducerDesignApp
{
    /// <summary>工程库中的单个工程记录。NativeJson 保存完整原生工程 JSON 原文。</summary>
    public sealed class ShellProjectRecord
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public DateTime UpdatedUtc { get; set; }
        public string NativeJson { get; set; } = string.Empty;
    }

    /// <summary>工程库持久化状态。</summary>
    public sealed class ShellProjectLibraryState
    {
        public string Format { get; set; } = "rv-wpf-project-library";
        public int Version { get; set; } = 1;
        public long Revision { get; set; }
        public Guid ActiveId { get; set; }
        public List<ShellProjectRecord> Projects { get; set; } = new();
    }

    /// <summary>
    /// M5-P1-STORE：工程库纯持久化层。
    /// 只负责校验、深克隆、乐观并发、独占保存与原子替换；不操作界面、不依赖真实工程库路径。
    /// </summary>
    public sealed class ShellProjectLibraryStore
    {
        private const string LibraryFormat = "rv-wpf-project-library";
        private const int CurrentVersion = 1;
        private const int MaxNameLength = 80;
        private const string BackupExtension = ".bak";
        private const string GateExtension = ".lock";
        private const string TempExtension = ".tmp";
        private const int GateWaitMilliseconds = 1000;
        private const int GateRetryMilliseconds = 20;

        private static readonly JsonSerializerOptions LibraryJsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = false,
            AllowTrailingCommas = false,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 256
        };

        public ShellProjectLibraryStore(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("工程库路径不能为空。", nameof(path));

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                throw new ArgumentException("工程库路径无效：" + ex.Message, nameof(path), ex);
            }

            if (string.IsNullOrEmpty(Path.GetFileName(fullPath)))
                throw new ArgumentException("工程库路径必须指向一个文件。", nameof(path));

            FilePath = fullPath;
            EnsureSafePath();
        }

        public string FilePath { get; }

        public ShellProjectLibraryState? Load()
        {
            EnsureSafePath();
            if (Directory.Exists(FilePath))
                throw new IOException("工程库路径指向目录而不是文件：" + FilePath);
            if (!File.Exists(FilePath))
                return null;
            return LoadFileCore();
        }

        public ShellProjectLibraryState Save(ShellProjectLibraryState candidate, long expectedRevision)
        {
            EnsureSafePath();

            ShellProjectLibraryState working = Clone(candidate);
            ValidateState(working);

            string? directory = Path.GetDirectoryName(FilePath);
            if (string.IsNullOrEmpty(directory))
                throw new InvalidOperationException("无法确定工程库所在目录：" + FilePath);

            if (!Directory.Exists(directory))
                Directory.CreateDirectory(directory);
            EnsureSafePath();

            string gatePath = FilePath + GateExtension;
            string backupPath = FilePath + BackupExtension;
            FileStream? gate = null;
            try
            {
                gate = AcquireGate(gatePath);
                EnsureSafePath();

                ShellProjectLibraryState? existing = LoadFileCore();
                long existingRevision = existing?.Revision ?? 0;
                if (existingRevision != expectedRevision)
                {
                    throw new InvalidOperationException(
                        "工程库已被其他操作修改：期望 Revision " + expectedRevision + "，实际 Revision " + existingRevision + "。");
                }

                if (existingRevision == long.MaxValue)
                    throw new InvalidOperationException("工程库 Revision 已达上限，无法继续保存。");

                working.Revision = existingRevision + 1;

                string json = JsonSerializer.Serialize(working, LibraryJsonOptions);
                WriteAtomically(json, backupPath);

                return working;
            }
            finally
            {
                if (gate != null)
                    gate.Dispose();
            }
        }

        public static ShellProjectLibraryState Clone(ShellProjectLibraryState value)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            List<ShellProjectRecord>? projects = null;
            if (value.Projects != null)
            {
                projects = new List<ShellProjectRecord>(value.Projects.Count);
                foreach (ShellProjectRecord? record in value.Projects)
                {
                    if (record == null)
                    {
                        projects.Add(null!);
                        continue;
                    }
                    projects.Add(new ShellProjectRecord
                    {
                        Id = record.Id,
                        Name = record.Name,
                        CreatedUtc = record.CreatedUtc,
                        UpdatedUtc = record.UpdatedUtc,
                        NativeJson = record.NativeJson
                    });
                }
            }

            return new ShellProjectLibraryState
            {
                Format = value.Format,
                Version = value.Version,
                Revision = value.Revision,
                ActiveId = value.ActiveId,
                Projects = projects!
            };
        }

        public static string ValidateName(string name)
        {
            if (name == null)
                throw new ArgumentNullException(nameof(name));

            string trimmed = name.Trim();
            if (trimmed.Length == 0)
                throw new ArgumentException("工程名称不能为空。", nameof(name));
            if (trimmed.Length > MaxNameLength)
                throw new ArgumentException("工程名称长度不能超过 " + MaxNameLength + " 个字符。", nameof(name));

            foreach (char ch in trimmed)
            {
                if (char.IsControl(ch) || ch == '\u2028' || ch == '\u2029')
                    throw new ArgumentException("工程名称不能包含换行或控制字符。", nameof(name));
            }

            return trimmed;
        }

        public static string UniqueName(string name, IEnumerable<string> existingNames)
        {
            string baseName = ValidateName(name);
            if (existingNames == null)
                throw new ArgumentNullException(nameof(existingNames));

            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string? existingName in existingNames)
            {
                if (existingName == null)
                    continue;
                string trimmed = existingName.Trim();
                if (trimmed.Length > 0)
                    existing.Add(trimmed);
            }

            if (!existing.Contains(baseName))
                return baseName;

            for (int index = 2; ; index++)
            {
                string suffix = "（" + index.ToString(CultureInfo.InvariantCulture) + "）";
                int maxBaseLength = MaxNameLength - suffix.Length;
                if (maxBaseLength < 1)
                    maxBaseLength = 1;

                string prefix = baseName.Length <= maxBaseLength
                    ? baseName
                    : baseName.Substring(0, maxBaseLength).TrimEnd();
                if (prefix.Length == 0)
                    prefix = baseName.Substring(0, Math.Min(baseName.Length, maxBaseLength));

                string candidate = prefix + suffix;
                if (!existing.Contains(candidate))
                    return candidate;
            }
        }

        public static void ValidateNativeJson(string json)
        {
            if (json == null)
                throw new ArgumentNullException(nameof(json));
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("原生工程 JSON 不能为空。");

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json, new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 256
                });
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("原生工程内容不是有效的 JSON。", ex);
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("原生工程 JSON 根节点必须是对象。");

                bool hasShaftData = false;
                bool hasPageDictData = false;
                var rootNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty property in root.EnumerateObject())
                {
                    if (!rootNames.Add(property.Name))
                        throw new InvalidDataException("原生工程 JSON 包含重复字段：" + property.Name);

                    if (string.Equals(property.Name, "ShaftData", StringComparison.Ordinal))
                    {
                        hasShaftData = true;
                        ValidateShaftDataElement(property.Value);
                    }
                    else if (string.Equals(property.Name, "PageDictData", StringComparison.Ordinal))
                    {
                        hasPageDictData = true;
                        ValidatePageDictDataElement(property.Value);
                    }
                }

                if (!hasShaftData && !hasPageDictData)
                    throw new InvalidDataException("原生工程 JSON 至少需要包含 ShaftData 或 PageDictData。");

                ValidateFiniteNumbers(root);
            }
        }

        public static string GetDefaultFilePath()
        {
            string baseDirectory = AppContext.BaseDirectory;
            if (string.IsNullOrWhiteSpace(baseDirectory))
                throw new InvalidOperationException("无法获取应用程序目录，不能定位隔离工程库路径。");

            string? current;
            try
            {
                current = Path.GetFullPath(baseDirectory);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                throw new InvalidOperationException("应用程序目录无效，不能定位隔离工程库路径。", ex);
            }

            DirectoryInfo? directory = new DirectoryInfo(current);
            while (directory != null)
            {
                string candidateRoot = directory.FullName;
                if (IsIsolatedSolutionRoot(candidateRoot))
                {
                    return Path.Combine(candidateRoot, ".ui-state", "project-library.json");
                }
                directory = directory.Parent;
            }

            throw new InvalidOperationException(
                "未能从应用程序目录向上找到同时包含 RVReducerBasic.sln 与 RVReducerDesignApp.csproj 的隔离 solution 目录：" + current);
        }

        private static bool IsIsolatedSolutionRoot(string directory)
        {
            if (!File.Exists(Path.Combine(directory, "RVReducerBasic.sln")))
                return false;

            if (File.Exists(Path.Combine(directory, "RVReducerDesignApp.csproj")))
                return true;

            return File.Exists(Path.Combine(directory, "RVReducerDesignApp", "RVReducerDesignApp.csproj"));
        }

        private static void ValidateShaftDataElement(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object && element.ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("原生工程中的 ShaftData 必须是 JSON 对象或 null。");
        }

        private static void ValidatePageDictDataElement(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("原生工程中的 PageDictData 必须是 JSON 对象。");

            var pageNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty page in element.EnumerateObject())
            {
                if (!pageNames.Add(page.Name))
                    throw new InvalidDataException("PageDictData 包含重复页面字段：“" + page.Name + "”。");

                if (page.Value.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("PageDictData 页面“" + page.Name + "”必须是 JSON 对象。");

                var parameterNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty parameter in page.Value.EnumerateObject())
                {
                    if (!parameterNames.Add(parameter.Name))
                    {
                        throw new InvalidDataException(
                            "PageDictData 页面“" + page.Name + "”包含重复参数字段：“" + parameter.Name + "”。");
                    }

                    if (parameter.Value.ValueKind == JsonValueKind.Number)
                    {
                        if (!parameter.Value.TryGetDouble(out double value) || !double.IsFinite(value))
                        {
                            throw new InvalidDataException(
                                "PageDictData 页面“" + page.Name + "”的参数“" + parameter.Name + "”不是有限数值。");
                        }
                        continue;
                    }

                    if (parameter.Value.ValueKind == JsonValueKind.String &&
                        IsLegacyNonFiniteString(parameter.Value.GetString()))
                    {
                        continue;
                    }

                    throw new InvalidDataException(
                        "PageDictData 页面“" + page.Name + "”的参数“" + parameter.Name +
                        "”必须是数值，或历史结果字符串 \"NaN\"、\"Infinity\"、\"-Infinity\"。");
                }
            }
        }

        private static bool IsLegacyNonFiniteString(string? value)
        {
            return string.Equals(value, "NaN", StringComparison.Ordinal)
                || string.Equals(value, "Infinity", StringComparison.Ordinal)
                || string.Equals(value, "-Infinity", StringComparison.Ordinal);
        }

        private static void ValidateFiniteNumbers(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Number:
                    if (!element.TryGetDouble(out double number) || !double.IsFinite(number))
                        throw new InvalidDataException("原生工程 JSON 包含非有限数值。");
                    break;
                case JsonValueKind.Object:
                    var names = new HashSet<string>(StringComparer.Ordinal);
                    foreach (JsonProperty property in element.EnumerateObject())
                    {
                        if (!names.Add(property.Name))
                            throw new InvalidDataException("原生工程 JSON 对象包含重复字段：" + property.Name);
                        ValidateFiniteNumbers(property.Value);
                    }
                    break;
                case JsonValueKind.Array:
                    foreach (JsonElement item in element.EnumerateArray())
                        ValidateFiniteNumbers(item);
                    break;
            }
        }

        private static void ValidateState(ShellProjectLibraryState state)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            if (!string.Equals(state.Format, LibraryFormat, StringComparison.Ordinal))
                throw new InvalidDataException("工程库格式标识无效：" + (state.Format ?? "<null>") + "。");

            if (state.Version != CurrentVersion)
            {
                throw new NotSupportedException(
                    "不支持的工程库版本：" + state.Version.ToString(CultureInfo.InvariantCulture) +
                    "。当前仅支持版本 " + CurrentVersion.ToString(CultureInfo.InvariantCulture) + "。");
            }

            if (state.Revision < 0)
                throw new InvalidDataException("工程库 Revision 不能为负数。");

            if (state.Projects == null)
                throw new InvalidDataException("工程库 Projects 不能为 null。");

            if (state.ActiveId == Guid.Empty)
                throw new InvalidDataException("工程库 ActiveId 不能为空。");

            var ids = new HashSet<Guid>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool activeFound = false;

            foreach (ShellProjectRecord? record in state.Projects)
            {
                if (record == null)
                    throw new InvalidDataException("工程库包含空的工程记录。");

                if (record.Id == Guid.Empty)
                    throw new InvalidDataException("工程记录 Id 不能为空。");

                if (!ids.Add(record.Id))
                    throw new InvalidDataException("工程记录 Id 重复：" + record.Id);

                string normalizedName;
                try
                {
                    normalizedName = ValidateName(record.Name);
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidDataException("工程记录名称无效：" + ex.Message, ex);
                }
                record.Name = normalizedName;

                if (!names.Add(normalizedName))
                    throw new InvalidDataException("工程名称重复：" + normalizedName);

                if (record.CreatedUtc == default || record.UpdatedUtc == default)
                    throw new InvalidDataException("工程记录时间不能为空值。");

                if (record.UpdatedUtc < record.CreatedUtc)
                    throw new InvalidDataException("工程记录 UpdatedUtc 不能早于 CreatedUtc。");

                if (string.IsNullOrWhiteSpace(record.NativeJson))
                    throw new InvalidDataException("工程记录 NativeJson 不能为空。");

                try
                {
                    ValidateNativeJson(record.NativeJson);
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidDataException("工程记录 NativeJson 无效：" + ex.Message, ex);
                }

                if (record.Id == state.ActiveId)
                    activeFound = true;
            }

            if (!activeFound)
                throw new InvalidDataException("工程库 ActiveId 必须引用 Projects 中存在的工程。");
        }

        private ShellProjectLibraryState? LoadFileCore()
        {
            if (Directory.Exists(FilePath))
                throw new IOException("工程库路径指向目录而不是文件：" + FilePath);
            if (!File.Exists(FilePath))
                return null;

            string text;
            try
            {
                using var stream = new FileStream(
                    FilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(
                    stream,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                    detectEncodingFromByteOrderMarks: true);
                text = reader.ReadToEnd();
            }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("工程库文件不是有效的文本编码。", ex);
            }

            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidDataException("工程库文件为空或损坏。");

            ValidateLibraryDocument(text);

            ShellProjectLibraryState? state;
            try
            {
                state = JsonSerializer.Deserialize<ShellProjectLibraryState>(text, LibraryJsonOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("工程库文件不是有效的 JSON 或结构损坏。", ex);
            }

            if (state == null)
                throw new InvalidDataException("工程库文件内容为空或损坏。");

            ValidateState(state);
            return state;
        }

        private static void ValidateLibraryDocument(string text)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(text, new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = 256
                });
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("工程库文件不是有效的 JSON 或结构损坏。", ex);
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("工程库文件根节点必须是 JSON 对象。");

                var names = new HashSet<string>(StringComparer.Ordinal);
                bool hasVersion = false;
                bool hasFormat = false;
                bool hasRevision = false;
                bool hasActiveId = false;
                bool hasProjects = false;
                int version = 0;

                foreach (JsonProperty property in root.EnumerateObject())
                {
                    if (!names.Add(property.Name))
                        throw new InvalidDataException("工程库文件包含重复字段：" + property.Name);

                    switch (property.Name)
                    {
                        case "Format":
                            hasFormat = true;
                            if (property.Value.ValueKind != JsonValueKind.String)
                                throw new InvalidDataException("工程库文件 Format 字段必须是字符串。");
                            break;
                        case "Version":
                            hasVersion = true;
                            if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out version))
                                throw new InvalidDataException("工程库文件 Version 字段必须是整数。");
                            break;
                        case "Revision":
                            hasRevision = true;
                            if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt64(out _))
                                throw new InvalidDataException("工程库文件 Revision 字段必须是整数。");
                            break;
                        case "ActiveId":
                            hasActiveId = true;
                            if (property.Value.ValueKind != JsonValueKind.String)
                                throw new InvalidDataException("工程库文件 ActiveId 字段必须是字符串。");
                            break;
                        case "Projects":
                            hasProjects = true;
                            if (property.Value.ValueKind != JsonValueKind.Array)
                                throw new InvalidDataException("工程库文件 Projects 字段必须是数组。");
                            break;
                    }
                }

                if (!hasVersion)
                    throw new InvalidDataException("工程库文件缺少 Version 字段。");
                if (version != CurrentVersion)
                {
                    throw new NotSupportedException(
                        "不支持的工程库版本：" + version.ToString(CultureInfo.InvariantCulture) +
                        "。当前仅支持版本 " + CurrentVersion.ToString(CultureInfo.InvariantCulture) + "。");
                }
                if (!hasFormat)
                    throw new InvalidDataException("工程库文件缺少 Format 字段。");
                if (!hasRevision)
                    throw new InvalidDataException("工程库文件缺少 Revision 字段。");
                if (!hasActiveId)
                    throw new InvalidDataException("工程库文件缺少 ActiveId 字段。");
                if (!hasProjects)
                    throw new InvalidDataException("工程库文件缺少 Projects 字段。");
            }
        }

        private void WriteAtomically(string json, string backupPath)
        {
            string tempPath = FilePath + "." + Guid.NewGuid().ToString("N") + TempExtension;

            try
            {
                byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json);
                using (var stream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    4096,
                    FileOptions.WriteThrough))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                }

                EnsureNoReparsePointsInPath(FilePath);
                EnsureNoReparsePointsInPath(backupPath);
                if (Directory.Exists(backupPath))
                    throw new IOException("工程库备份路径指向目录：" + backupPath);

                if (Directory.Exists(FilePath))
                    throw new IOException("工程库路径指向目录而不是文件：" + FilePath);

                if (File.Exists(FilePath))
                {
                    File.Replace(tempPath, FilePath, backupPath, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, FilePath, overwrite: false);
                }
            }
            catch
            {
                TryDeleteFile(tempPath);
                throw;
            }
        }

        private FileStream AcquireGate(string gatePath)
        {
            EnsureNoReparsePointsInPath(gatePath);
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(GateWaitMilliseconds);
            while (true)
            {
                try
                {
                    return new FileStream(gatePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
                }
                catch (IOException ex)
                {
                    if (DateTime.UtcNow >= deadline)
                        throw new IOException("无法获取工程库独占保存锁，可能有其他保存操作正在进行：" + gatePath, ex);
                    Thread.Sleep(GateRetryMilliseconds);
                }
            }
        }

        private void EnsureSafePath()
        {
            EnsureNoReparsePointsInPath(FilePath);
            if (Directory.Exists(FilePath))
                throw new IOException("工程库路径指向目录而不是文件：" + FilePath);
        }

        private static void EnsureNoReparsePointsInPath(string fullPath)
        {
            string? root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrEmpty(root))
                throw new IOException("无法解析工程库路径的根目录：" + fullPath);

            string remainder = fullPath.Substring(root.Length);
            string[] segments = remainder.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);

            string current = root;
            foreach (string segment in segments)
            {
                current = Path.Combine(current, segment);
                if (IsReparsePoint(current))
                    throw new IOException("工程库路径包含符号链接或联接点，已拒绝：" + current);

                if (!File.Exists(current) && !Directory.Exists(current))
                    break;
            }
        }

        private static bool IsReparsePoint(string path)
        {
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    return true;
            }
            catch (FileNotFoundException)
            {
            }
            catch (DirectoryNotFoundException)
            {
            }
            catch (IOException)
            {
            }

            try
            {
                var fileInfo = new FileInfo(path);
                if (!string.IsNullOrEmpty(fileInfo.LinkTarget))
                    return true;
            }
            catch
            {
            }

            try
            {
                var directoryInfo = new DirectoryInfo(path);
                if (!string.IsNullOrEmpty(directoryInfo.LinkTarget))
                    return true;
            }
            catch
            {
            }

            return false;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
            }
        }

    }
}
