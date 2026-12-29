using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;
using RVReducerDesignApp.Services;
using RVReducerDesignApp.Views;

namespace RVReducerDesignApp
{
    /// <summary>左侧工程列表显示项（只读绑定快照）。</summary>
    public sealed class ShellProjectListItem
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Subtitle { get; init; } = string.Empty;
        public Visibility ActiveVisibility { get; init; } = Visibility.Collapsed;
        public string ToolTip { get; init; } = string.Empty;
    }

    public partial class MainWindow
    {
        private const string DefaultProjectName = "默认工程";
        private const string ProjectWindowTitleSuffix = "摆线针轮行星减速器设计系统";
        private const string MinimalNativeProjectJson = "{\"ShaftData\":null,\"PageDictData\":{}}";
        private const int AutoSavePeriodSeconds = 15;
        private const int AutoSaveDebounceSeconds = 2;

        private static readonly JsonSerializerOptions RecoveryJsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private enum ProjectDraftState
        {
            Saved,
            Unsaved,
            Failed
        }

        private sealed class ManagedProjectRuntime
        {
            public Guid ProjectId { get; init; }
            public string Name { get; set; } = string.Empty;
            public CTANRVSet Root { get; init; } = null!;
            public Dictionary<int, CTANBasicContentPageObj> Registry { get; init; } = new();
            public ShellCalculationFreshness? Freshness { get; set; }
            public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
        }

        private ShellProjectLibraryStore? mProjectLibraryStore;
        private bool mProjectLibraryEnabled;
        private ShellProjectLibraryState? mProjectLibraryState;
        private ManagedProjectRuntime? mActiveRuntime;
        private bool mProjectLibraryWriteLocked;
        private bool mProjectLibraryCorrupted;
        private byte[]? mCorruptedLibraryBytes;
        private string mInitialProjectNativeJson = string.Empty;
        private string mProjectLibraryNotice = string.Empty;
        private ProjectDraftState mProjectDraftState = ProjectDraftState.Unsaved;
        private string mProjectDraftMessage = string.Empty;
        private DispatcherTimer? mProjectDebounceTimer;
        private DispatcherTimer? mProjectAutoSaveTimer;
        private bool mProjectDirty;
        private bool mSuppressProjectDirtyTracking;
        private bool mProjectWorkspaceInitialized;
        private bool mProjectWorkspaceDisposed;
        private bool mProjectAllowCloseWithoutSave;
        private bool mProjectCloseDialogOpen;
        private bool mProjectSelectorHandlerAttached;

        #region 公开 HOST API

        /// <summary>返回工程库记录快照，调用方修改集合/字段不会影响当前工作状态。</summary>
        public IReadOnlyList<ShellProjectRecord> GetManagedProjects()
        {
            var snapshot = new List<ShellProjectRecord>();
            ShellProjectLibraryState? state = mProjectLibraryState;
            if (state?.Projects == null)
                return snapshot;
            foreach (ShellProjectRecord? record in state.Projects)
            {
                if (record == null)
                    continue;
                snapshot.Add(new ShellProjectRecord
                {
                    Id = record.Id,
                    Name = record.Name,
                    CreatedUtc = record.CreatedUtc,
                    UpdatedUtc = record.UpdatedUtc,
                    NativeJson = record.NativeJson
                });
            }
            return snapshot;
        }

        public Guid ActiveProjectId =>
            mProjectLibraryState?.ActiveId
            ?? mActiveRuntime?.ProjectId
            ?? Guid.Empty;

        public string ActiveProjectName
        {
            get
            {
                ShellProjectLibraryState? state = mProjectLibraryState;
                if (state != null)
                {
                    ShellProjectRecord? active = FindProjectRecord(state, state.ActiveId);
                    if (active != null)
                        return active.Name;
                }
                return mActiveRuntime?.Name ?? string.Empty;
            }
        }

        public string ProjectLibraryNotice => mProjectLibraryNotice;

        public bool TrySaveCurrentProject(out string error)
        {
            return TrySaveCurrentProjectCore(validateInputs: true, out error);
        }

        public bool TrySwitchProject(Guid id, out string error)
        {
            error = string.Empty;
            if (IsProjectAiRunning())
            {
                error = BuildAiBusyMessage("切换工程");
                return false;
            }
            if (mProjectLibraryState == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            if (id == Guid.Empty)
            {
                error = "工程标识无效。";
                return false;
            }
            ShellProjectRecord? record = FindProjectRecord(mProjectLibraryState, id);
            if (record == null)
            {
                error = "未找到要切换的工程。";
                return false;
            }
            if (!TryValidateAllProjectInputs(out error))
                return false;
            if (id == ActiveProjectId)
                return true;

            if (!TrySaveCurrentProjectCore(validateInputs: false, out string saveError))
            {
                error = "保存当前工程失败，未切换：" + saveError;
                return false;
            }

            // 保存当前工程可能替换了状态对象，重新按 Id 读取目标记录。
            record = FindProjectRecord(mProjectLibraryState, id);
            if (record == null)
            {
                error = "未找到要切换的工程。";
                return false;
            }
            string targetName = record.Name;
            string targetJson = record.NativeJson;
            if (!TryPrepareRuntime(record.Id, targetName, targetJson, out ManagedProjectRuntime? target, out string prepareError))
            {
                error = "无法打开工程“" + targetName + "”：" + prepareError;
                return false;
            }

            ShellProjectLibraryState oldState = mProjectLibraryState ?? throw new InvalidOperationException("工程库状态丢失。");
            ShellProjectLibraryState candidate = ShellProjectLibraryStore.Clone(oldState);
            candidate.ActiveId = record.Id;
            ShellProjectRecord? candidateRecordForSwitch = FindProjectRecord(candidate, record.Id);
            if (candidateRecordForSwitch != null
                && TryCaptureRuntimeJson(target, targetName, record.NativeJson, out string normalizedSwitchJson, out _)
                && !AreNativeProjectContentsEquivalent(candidateRecordForSwitch.NativeJson, normalizedSwitchJson))
            {
                candidateRecordForSwitch.NativeJson = normalizedSwitchJson;
                candidateRecordForSwitch.UpdatedUtc = DateTime.UtcNow;
                if (candidateRecordForSwitch.UpdatedUtc < candidateRecordForSwitch.CreatedUtc)
                    candidateRecordForSwitch.UpdatedUtc = candidateRecordForSwitch.CreatedUtc;
            }
            if (!TryCommitLibraryState(candidate, out string commitError))
            {
                DisposeRuntime(target);
                error = "写入工程库活动工程失败，未切换：" + commitError;
                return false;
            }

            ShellProjectLibraryState committedState = mProjectLibraryState!;
            if (!TryActivateRuntime(target, out string activateError))
            {
                mProjectLibraryState = oldState;
                DisposeRuntime(target);
                string rollbackSuffix = string.Empty;
                if (!TryRollbackLibraryState(committedState, oldState, out string rollbackError))
                    rollbackSuffix = "；工程库活动工程回退失败：" + rollbackError;
                error = activateError + "；已回退到原工程" + rollbackSuffix;
                SetProjectDraftState(ProjectDraftState.Failed, error);
                mProjectLibraryNotice = error;
                RefreshProjectChrome();
                return false;
            }

            mProjectDirty = false;
            mProjectLibraryNotice = BuildWarningsNotice(target.Warnings);
            SetProjectDraftState(ProjectDraftState.Saved);
            RefreshProjectChrome();
            ShowShellStatusNotice("已切换到工程：" + targetName);
            return true;
        }

        public bool TryCreateProject(string name, out string error)
        {
            error = string.Empty;
            if (IsProjectAiRunning())
            {
                error = BuildAiBusyMessage("新建工程");
                return false;
            }
            if (mProjectLibraryState == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            if (mProjectLibraryWriteLocked)
            {
                error = GetProjectWriteLockedMessage();
                return false;
            }
            string validatedName;
            try
            {
                validatedName = ShellProjectLibraryStore.ValidateName(name);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            if (HasProjectName(mProjectLibraryState, validatedName, exceptId: null))
            {
                error = "工程名称已存在：" + validatedName + "。请使用其他名称。";
                return false;
            }
            if (!TryValidateAllProjectInputs(out error))
                return false;
            if (!TrySaveCurrentProjectCore(validateInputs: false, out string saveError))
            {
                error = "保存当前工程失败，未新建：" + saveError;
                return false;
            }
            if (string.IsNullOrWhiteSpace(mInitialProjectNativeJson))
            {
                error = "缺少启动时初始数据快照，无法新建工程。";
                return false;
            }

            string newJson;
            try
            {
                newJson = ApplyProjectNameToJson(mInitialProjectNativeJson, validatedName);
            }
            catch (Exception ex)
            {
                error = "构造新工程初始数据失败：" + ex.Message;
                return false;
            }

            DateTime now = DateTime.UtcNow;
            var record = new ShellProjectRecord
            {
                Id = Guid.NewGuid(),
                Name = validatedName,
                CreatedUtc = now,
                UpdatedUtc = now,
                NativeJson = newJson
            };
            if (!TryPrepareRuntime(record.Id, record.Name, record.NativeJson, out ManagedProjectRuntime? target, out string prepareError))
            {
                error = "验证新工程初始数据失败：" + prepareError;
                return false;
            }
            if (TryCaptureRuntimeJson(target, record.Name, record.NativeJson, out string normalizedNewJson, out _)
                && !AreNativeProjectContentsEquivalent(record.NativeJson, normalizedNewJson))
            {
                record.NativeJson = normalizedNewJson;
            }

            ShellProjectLibraryState oldState = mProjectLibraryState ?? throw new InvalidOperationException("工程库状态丢失。");
            ShellProjectLibraryState candidate = ShellProjectLibraryStore.Clone(oldState);
            candidate.Projects.Add(record);
            candidate.ActiveId = record.Id;
            if (!TryCommitLibraryState(candidate, out string commitError))
            {
                DisposeRuntime(target);
                error = "写入工程库失败，未新建：" + commitError;
                return false;
            }

            ShellProjectLibraryState committedState = mProjectLibraryState!;
            if (!TryActivateRuntime(target, out string activateError))
            {
                mProjectLibraryState = oldState;
                DisposeRuntime(target);
                string rollbackSuffix = string.Empty;
                if (!TryRollbackLibraryState(committedState, oldState, out string rollbackError))
                    rollbackSuffix = "；工程库回退失败：" + rollbackError;
                error = activateError + "；已回退到原工程" + rollbackSuffix;
                SetProjectDraftState(ProjectDraftState.Failed, error);
                mProjectLibraryNotice = error;
                RefreshProjectChrome();
                return false;
            }

            mProjectDirty = false;
            mProjectLibraryNotice = string.Empty;
            SetProjectDraftState(ProjectDraftState.Saved);
            RefreshProjectChrome();
            ShowShellStatusNotice("已新建工程：" + validatedName + "。新工程采用启动时初始数据，请核对原程序初始工况。");
            return true;
        }

        public bool TryRenameProject(Guid id, string name, out string error)
        {
            error = string.Empty;
            if (mProjectLibraryState == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            if (mProjectLibraryWriteLocked)
            {
                error = GetProjectWriteLockedMessage();
                return false;
            }
            string validatedName;
            try
            {
                validatedName = ShellProjectLibraryStore.ValidateName(name);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            ShellProjectRecord? record = FindProjectRecord(mProjectLibraryState, id);
            if (record == null)
            {
                error = "未找到要重命名的工程。";
                return false;
            }
            if (HasProjectName(mProjectLibraryState, validatedName, exceptId: id))
            {
                error = "工程名称已存在：" + validatedName + "。请使用其他名称。";
                return false;
            }
            if (string.Equals(record.Name, validatedName, StringComparison.Ordinal))
                return true;

            string updatedJson;
            try
            {
                updatedJson = ApplyProjectNameToJson(record.NativeJson, validatedName);
            }
            catch (Exception ex)
            {
                error = "重命名工程数据失败：" + ex.Message;
                return false;
            }

            ShellProjectLibraryState oldState = mProjectLibraryState;
            ShellProjectLibraryState candidate = ShellProjectLibraryStore.Clone(oldState);
            ShellProjectRecord? candidateRecord = FindProjectRecord(candidate, id);
            if (candidateRecord == null)
            {
                error = "未找到要重命名的工程。";
                return false;
            }
            candidateRecord.Name = validatedName;
            candidateRecord.NativeJson = updatedJson;
            candidateRecord.UpdatedUtc = DateTime.UtcNow;
            if (candidateRecord.UpdatedUtc < candidateRecord.CreatedUtc)
                candidateRecord.UpdatedUtc = candidateRecord.CreatedUtc;
            if (!TryCommitLibraryState(candidate, out string commitError))
            {
                error = "重命名保存失败：" + commitError;
                return false;
            }

            bool isActive = id == ActiveProjectId;
            if (isActive && mActiveRuntime != null)
                mActiveRuntime.Name = validatedName;
            mProjectLibraryNotice = string.Empty;
            if (isActive)
            {
                RefreshProjectChrome();
                ShowShellStatusNotice("已重命名当前工程为：" + validatedName);
            }
            else
            {
                RefreshProjectList();
            }
            return true;
        }

        public bool TryImportProjects(IEnumerable<(string Name, string NativeJson)> items, out string error)
        {
            error = string.Empty;
            if (IsProjectAiRunning())
            {
                error = BuildAiBusyMessage("导入工程");
                return false;
            }
            if (mProjectLibraryState == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            if (mProjectLibraryWriteLocked)
            {
                error = GetProjectWriteLockedMessage();
                return false;
            }
            if (items == null)
            {
                error = "待导入工程列表不能为空。";
                return false;
            }
            List<(string Name, string NativeJson)> pending = items.ToList();
            if (pending.Count == 0)
            {
                error = "没有可导入的工程文件。";
                return false;
            }

            // 先解析全部待导入文件，任何不兼容文件都拒绝整个批次且不修改当前工程。
            var parsed = new List<(string RequestedName, ShellProjectDocument Document)>();
            for (int i = 0; i < pending.Count; i++)
            {
                (string itemName, string itemJson) = pending[i];
                string fallbackName = string.IsNullOrWhiteSpace(itemName) ? "未命名工程" : itemName;
                try
                {
                    if (string.IsNullOrWhiteSpace(itemJson))
                        throw new ArgumentException("工程内容为空。");
                    ShellProjectLibraryStore.ValidateNativeJson(itemJson);
                    ShellProjectDocument document = ShellProjectDocumentCodec.Parse(itemJson, fallbackName);
                    if (document == null || string.IsNullOrWhiteSpace(document.Json))
                        throw new InvalidDataException("解析结果为空。");
                    parsed.Add((itemName ?? string.Empty, document));
                }
                catch (Exception ex)
                {
                    string display = string.IsNullOrWhiteSpace(itemName)
                        ? "第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 个文件"
                        : "“" + itemName + "”";
                    error = "导入文件" + display + "不兼容或无法解析：" + ex.Message;
                    return false;
                }
            }

            // 计算导入名称：重名自动追加（2）等后缀，保持与既有工程名不冲突。
            var existingNames = mProjectLibraryState.Projects
                .Where(record => record != null)
                .Select(record => record.Name)
                .ToList();
            var records = new List<ShellProjectRecord>();
            DateTime now = DateTime.UtcNow;
            foreach ((string requestedName, ShellProjectDocument document) in parsed)
            {
                string baseName = string.IsNullOrWhiteSpace(requestedName) ? document.Name : requestedName;
                if (string.IsNullOrWhiteSpace(baseName))
                    baseName = "未命名工程";
                string uniqueName;
                try
                {
                    uniqueName = ShellProjectLibraryStore.UniqueName(baseName, existingNames);
                }
                catch (Exception ex)
                {
                    error = "导入工程名称无效：" + ex.Message;
                    return false;
                }
                string nativeJson;
                try
                {
                    nativeJson = ApplyProjectNameToJson(document.Json, uniqueName);
                }
                catch (Exception ex)
                {
                    error = "导入工程“" + uniqueName + "”名称写入失败：" + ex.Message;
                    return false;
                }
                records.Add(new ShellProjectRecord
                {
                    Id = Guid.NewGuid(),
                    Name = uniqueName,
                    CreatedUtc = now,
                    UpdatedUtc = now,
                    NativeJson = nativeJson
                });
                existingNames.Add(uniqueName);
            }

            if (!TryValidateAllProjectInputs(out error))
                return false;
            if (!TrySaveCurrentProjectCore(validateInputs: false, out string saveError))
            {
                error = "保存当前工程失败，未导入：" + saveError;
                return false;
            }

            ShellProjectRecord firstRecord = records[0];
            if (!TryPrepareRuntime(firstRecord.Id, firstRecord.Name, firstRecord.NativeJson, out ManagedProjectRuntime? target, out string prepareError))
            {
                error = "验证导入工程失败（" + firstRecord.Name + "）：" + prepareError;
                return false;
            }
            if (TryCaptureRuntimeJson(target, firstRecord.Name, firstRecord.NativeJson, out string normalizedImportJson, out _)
                && !AreNativeProjectContentsEquivalent(firstRecord.NativeJson, normalizedImportJson))
            {
                firstRecord.NativeJson = normalizedImportJson;
            }

            ShellProjectLibraryState oldState = mProjectLibraryState ?? throw new InvalidOperationException("工程库状态丢失。");
            ShellProjectLibraryState candidate = ShellProjectLibraryStore.Clone(oldState);
            candidate.Projects.AddRange(records);
            candidate.ActiveId = firstRecord.Id;
            if (!TryCommitLibraryState(candidate, out string commitError))
            {
                DisposeRuntime(target);
                error = "写入工程库失败，未导入：" + commitError;
                return false;
            }

            ShellProjectLibraryState committedState = mProjectLibraryState!;
            if (!TryActivateRuntime(target, out string activateError))
            {
                mProjectLibraryState = oldState;
                DisposeRuntime(target);
                string rollbackSuffix = string.Empty;
                if (!TryRollbackLibraryState(committedState, oldState, out string rollbackError))
                    rollbackSuffix = "；工程库回退失败：" + rollbackError;
                error = activateError + "；已回退到原工程" + rollbackSuffix;
                SetProjectDraftState(ProjectDraftState.Failed, error);
                mProjectLibraryNotice = error;
                RefreshProjectChrome();
                return false;
            }

            mProjectDirty = false;
            mProjectLibraryNotice = string.Empty;
            SetProjectDraftState(ProjectDraftState.Saved);
            RefreshProjectChrome();
            ShowShellStatusNotice("已导入 " + records.Count.ToString(CultureInfo.InvariantCulture) + " 个工程，当前打开：" + firstRecord.Name);
            return true;
        }

        public bool TryExportProject(Guid id, string path, out string error)
        {
            error = string.Empty;
            if (mProjectLibraryState == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            ShellProjectRecord? record = FindProjectRecord(mProjectLibraryState, id);
            if (record == null)
            {
                error = "未找到要导出的工程。";
                return false;
            }
            if (!TryNormalizeExportPath(path, out string fullPath, out error))
                return false;

            string json;
            if (id == ActiveProjectId)
            {
                if (!TryValidateAllProjectInputs(out error))
                    return false;
                if (!TryCaptureActiveProjectJson(out json, out string captureError))
                {
                    error = captureError;
                    return false;
                }
            }
            else
            {
                json = record.NativeJson ?? string.Empty;
                if (string.IsNullOrWhiteSpace(json))
                {
                    error = "工程记录没有可导出的数据。";
                    return false;
                }
                try
                {
                    ShellProjectLibraryStore.ValidateNativeJson(json);
                }
                catch (Exception ex)
                {
                    error = "工程记录数据无效：" + ex.Message;
                    return false;
                }
            }

            try
            {
                WriteFileAtomically(fullPath, json);
            }
            catch (Exception ex)
            {
                error = "写入导出文件失败：" + ex.Message;
                return false;
            }
            return true;
        }

        public bool TryExportLibraryRecovery(string path, out string error)
        {
            error = string.Empty;
            if (!TryNormalizeExportPath(path, out string fullPath, out error))
                return false;

            IReadOnlyList<ShellProjectRecord> projects = GetManagedProjects();
            Guid activeId = ActiveProjectId;
            string? currentJson = null;
            if (mProjectLibraryState != null && mActiveRuntime != null)
            {
                if (TryValidateAllProjectInputs(out _) && TryCaptureActiveProjectJson(out string captured, out _))
                    currentJson = captured;
                else
                {
                    ShellProjectRecord? activeRecord = FindProjectRecord(mProjectLibraryState, activeId);
                    currentJson = activeRecord?.NativeJson;
                }
            }
            byte[]? rawBytes = mCorruptedLibraryBytes ?? TryReadProjectLibraryBytes();
            var projectPayload = new List<Dictionary<string, object?>>();
            foreach (ShellProjectRecord record in projects)
            {
                projectPayload.Add(new Dictionary<string, object?>
                {
                    ["Id"] = record.Id.ToString("D"),
                    ["Name"] = record.Name,
                    ["CreatedUtc"] = record.CreatedUtc.ToString("O", CultureInfo.InvariantCulture),
                    ["UpdatedUtc"] = record.UpdatedUtc.ToString("O", CultureInfo.InvariantCulture),
                    ["NativeJson"] = record.NativeJson
                });
            }
            var payload = new Dictionary<string, object?>
            {
                ["Format"] = "rv-wpf-project-recovery",
                ["Version"] = 1,
                ["ExportedUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ["Notice"] = mProjectLibraryNotice,
                ["LibraryFilePath"] = mProjectLibraryStore?.FilePath ?? string.Empty,
                ["LibraryCorrupted"] = mProjectLibraryCorrupted,
                ["WriteLocked"] = mProjectLibraryWriteLocked,
                ["LibraryRevision"] = mProjectLibraryState?.Revision ?? 0,
                ["ActiveId"] = activeId.ToString("D"),
                ["ActiveProjectName"] = ActiveProjectName,
                ["Projects"] = projectPayload,
                ["CurrentProjectJson"] = currentJson,
                ["RawCorruptedFileBase64"] = rawBytes != null ? Convert.ToBase64String(rawBytes) : null
            };

            string json;
            try
            {
                json = JsonSerializer.Serialize(payload, RecoveryJsonOptions);
            }
            catch (Exception ex)
            {
                error = "生成恢复文件失败：" + ex.Message;
                return false;
            }
            try
            {
                WriteFileAtomically(fullPath, json);
            }
            catch (Exception ex)
            {
                error = "写入恢复文件失败：" + ex.Message;
                return false;
            }
            return true;
        }

        #endregion

        #region 生命周期与初始化

        private void InitializeProjectWorkspace(ShellProjectLibraryStore? store, bool enabled)
        {
            mProjectLibraryEnabled = enabled;
            mProjectLibraryStore = null;
            mProjectLibraryState = null;
            mActiveRuntime = null;
            mProjectLibraryWriteLocked = false;
            mProjectLibraryCorrupted = false;
            mCorruptedLibraryBytes = null;
            mInitialProjectNativeJson = string.Empty;
            mProjectLibraryNotice = string.Empty;
            mProjectDraftMessage = string.Empty;
            mProjectDirty = false;
            mProjectWorkspaceInitialized = false;
            mProjectWorkspaceDisposed = false;
            mProjectAllowCloseWithoutSave = false;

            // 遗留回归测试通过 MainWindow(enableProjectLibrary: false) 构造无工程库窗口：
            // 完整跳过捕获、工程库初始化和定时器启动，保持原窗口标题/根显示与关闭行为不变。
            if (!enabled)
                return;

            string initialJson = string.Empty;
            string initialSnapshotError = string.Empty;
            try
            {
                initialJson = ShellProjectDocumentCodec.Capture(
                    mRVElementSet,
                    EnumerateActivePages(),
                    DefaultProjectName,
                    originalJson: null);
                ShellProjectLibraryStore.ValidateNativeJson(initialJson);
                mInitialProjectNativeJson = initialJson;
            }
            catch (Exception ex)
            {
                initialSnapshotError = ex.Message;
                initialJson = MinimalNativeProjectJson;
                mInitialProjectNativeJson = string.Empty;
            }

            if (enabled && store == null)
            {
                try
                {
                    store = new ShellProjectLibraryStore(ShellProjectLibraryStore.GetDefaultFilePath());
                }
                catch (Exception ex)
                {
                    mProjectLibraryWriteLocked = true;
                    mProjectLibraryNotice = "无法定位工程库文件：" + ex.Message + "；当前工程仅在内存中保留，可另存 JSON。";
                }
            }
            mProjectLibraryStore = enabled ? store : null;
            if (mProjectLibraryStore != null)
                mProjectLibraryEnabled = true;

            ShellProjectLibraryState? state = null;
            ManagedProjectRuntime? runtimeToActivate = null;
            bool restoreActiveRuntime = false;
            string initialSaveError = string.Empty;

            if (mProjectLibraryStore != null)
            {
                ShellProjectLibraryState? loaded = null;
                bool loadFailed = false;
                string loadError = string.Empty;
                try
                {
                    loaded = mProjectLibraryStore.Load();
                }
                catch (Exception ex)
                {
                    loadFailed = true;
                    loadError = ex.Message;
                    mProjectLibraryCorrupted = true;
                    mProjectLibraryWriteLocked = true;
                    mCorruptedLibraryBytes = TryReadProjectLibraryBytes(mProjectLibraryStore.FilePath);
                }

                if (loadFailed)
                {
                    state = BuildInitialInMemoryState(initialJson);
                    mProjectLibraryNotice = "工程库文件无法读取：" + loadError
                        + "。已保留原文件并暂停写入；可导出恢复文件，当前工程仍可另存为 JSON。";
                    if (!string.IsNullOrWhiteSpace(initialSnapshotError))
                        mProjectLibraryNotice += "（另：初始工程快照生成失败：" + initialSnapshotError + "）";
                }
                else if (loaded == null)
                {
                    DateTime now = DateTime.UtcNow;
                    var record = new ShellProjectRecord
                    {
                        Id = Guid.NewGuid(),
                        Name = DefaultProjectName,
                        CreatedUtc = now,
                        UpdatedUtc = now,
                        NativeJson = initialJson
                    };
                    state = new ShellProjectLibraryState
                    {
                        Format = "rv-wpf-project-library",
                        Version = 1,
                        Revision = 0,
                        ActiveId = record.Id,
                        Projects = new List<ShellProjectRecord> { record }
                    };
                    if (!string.IsNullOrWhiteSpace(initialSnapshotError))
                    {
                        mProjectLibraryWriteLocked = true;
                        mProjectLibraryNotice = "无法生成初始工程快照：" + initialSnapshotError
                            + "；工程库已暂停写入，当前工程可另存为 JSON。";
                    }
                    else
                    {
                        try
                        {
                            state = mProjectLibraryStore.Save(state, 0);
                        }
                        catch (Exception ex)
                        {
                            initialSaveError = ex.Message;
                            mProjectLibraryNotice = "工程库初始化写入失败：" + ex.Message
                                + "；当前工程仅在内存中保留，可另存为 JSON。";
                        }
                    }
                }
                else
                {
                    state = loaded;
                    ShellProjectRecord? activeRecord = FindProjectRecord(loaded, loaded.ActiveId);
                    if (activeRecord == null)
                    {
                        mProjectLibraryWriteLocked = true;
                        mProjectLibraryNotice = "工程库中的当前工程记录缺失；已暂停写入，请导出恢复文件。";
                    }
                    else if (TryPrepareRuntime(activeRecord.Id, activeRecord.Name, activeRecord.NativeJson, out ManagedProjectRuntime? prepared, out string prepareError))
                    {
                        runtimeToActivate = prepared;
                        restoreActiveRuntime = true;
                    }
                    else
                    {
                        mProjectLibraryWriteLocked = true;
                        mProjectLibraryNotice = "无法恢复工程库中的当前工程“" + activeRecord.Name + "”：" + prepareError
                            + "。已保留原工程库文件并暂停写入；当前显示启动初始工况，可另存为 JSON 或导出恢复文件。";
                    }
                    if (!string.IsNullOrWhiteSpace(initialSnapshotError) && string.IsNullOrWhiteSpace(mProjectLibraryNotice))
                    {
                        mProjectLibraryNotice = "启动初始工程快照生成失败：" + initialSnapshotError + "；不影响打开已有工程，但新建工程暂不可用。";
                    }
                }
            }
            else
            {
                state = BuildInitialInMemoryState(initialJson);
                if (!string.IsNullOrWhiteSpace(initialSnapshotError))
                {
                    mProjectLibraryNotice = "无法生成初始工程快照：" + initialSnapshotError + "；当前工程可另存为 JSON。";
                }
            }

            if (state == null)
                state = BuildInitialInMemoryState(initialJson);
            mProjectLibraryState = state;

            ShellProjectRecord? active = FindProjectRecord(state, state.ActiveId);
            var initialRuntime = new ManagedProjectRuntime
            {
                ProjectId = state.ActiveId,
                Name = active?.Name ?? DefaultProjectName,
                Root = mRVElementSet,
                Registry = MainWindow.sPageIDDict,
                Freshness = mCalculationFreshness
            };
            mActiveRuntime = initialRuntime;
            mProjectWorkspaceInitialized = true;

            if (restoreActiveRuntime && runtimeToActivate != null)
            {
                if (TryActivateRuntime(runtimeToActivate, out string activateError))
                {
                    mActiveRuntime = runtimeToActivate;
                }
                else
                {
                    DisposeRuntime(runtimeToActivate);
                    mActiveRuntime = initialRuntime;
                    mProjectLibraryWriteLocked = true;
                    mProjectLibraryNotice = "恢复工程库当前工程的界面失败：" + activateError
                        + "；已回退到启动初始工况并暂停写入，当前工程可另存为 JSON。";
                }
            }

            if (!string.IsNullOrWhiteSpace(mProjectLibraryNotice))
            {
                if (mProjectLibraryWriteLocked)
                    SetProjectDraftState(ProjectDraftState.Failed, mProjectLibraryNotice);
                else
                    SetProjectDraftState(ProjectDraftState.Unsaved, mProjectLibraryNotice);
            }
            else if (!string.IsNullOrWhiteSpace(initialSaveError))
            {
                SetProjectDraftState(ProjectDraftState.Failed, "工程库初始化写入失败：" + initialSaveError);
            }
            else
            {
                SetProjectDraftState(ProjectDraftState.Saved);
            }

            if (!mProjectSelectorHandlerAttached)
            {
                AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(MainWindow_ProjectSelectorChanged), true);
                mProjectSelectorHandlerAttached = true;
            }
            StartProjectTimers();
            RefreshProjectChrome();
            RefreshShellProjectCard();
            if (!string.IsNullOrWhiteSpace(mProjectLibraryNotice))
                ShowShellStatusNotice(mProjectLibraryNotice);
        }

        private ShellProjectLibraryState BuildInitialInMemoryState(string initialJson)
        {
            DateTime now = DateTime.UtcNow;
            var record = new ShellProjectRecord
            {
                Id = Guid.NewGuid(),
                Name = DefaultProjectName,
                CreatedUtc = now,
                UpdatedUtc = now,
                NativeJson = string.IsNullOrWhiteSpace(initialJson) ? MinimalNativeProjectJson : initialJson
            };
            return new ShellProjectLibraryState
            {
                Format = "rv-wpf-project-library",
                Version = 1,
                Revision = 0,
                ActiveId = record.Id,
                Projects = new List<ShellProjectRecord> { record }
            };
        }

        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (mProjectWorkspaceDisposed || mProjectAllowCloseWithoutSave)
                return;
            if (mProjectCloseDialogOpen)
            {
                e.Cancel = true;
                return;
            }
            if (!mProjectWorkspaceInitialized)
                return;

            if (TrySaveCurrentProject(out string error))
                return;
            mProjectCloseDialogOpen = true;
            try
            {
                MessageBoxResult result = MessageBox.Show(
                    this,
                    "本地草稿未能保存：\n" + error + "\n\n选择“是”继续退出（未保存的修改将丢失）；选择“否”取消退出并返回当前工程。",
                    "本地草稿保存失败",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No);
                if (result != MessageBoxResult.Yes)
                    e.Cancel = true;
                else
                    mProjectAllowCloseWithoutSave = true;
            }
            finally
            {
                mProjectCloseDialogOpen = false;
            }
        }

        private void DisposeProjectWorkspace()
        {
            if (mProjectWorkspaceDisposed)
                return;
            mProjectWorkspaceDisposed = true;
            if (mProjectSelectorHandlerAttached)
            {
                RemoveHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(MainWindow_ProjectSelectorChanged));
                mProjectSelectorHandlerAttached = false;
            }
            if (mProjectDebounceTimer != null)
            {
                mProjectDebounceTimer.Stop();
                mProjectDebounceTimer = null;
            }
            if (mProjectAutoSaveTimer != null)
            {
                mProjectAutoSaveTimer.Stop();
                mProjectAutoSaveTimer = null;
            }
        }

        private void StartProjectTimers()
        {
            if (mProjectDebounceTimer == null)
            {
                mProjectDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(AutoSaveDebounceSeconds) };
                mProjectDebounceTimer.Tick += (_, _) =>
                {
                    mProjectDebounceTimer?.Stop();
                    TryAutoSaveCurrentProject(periodic: false);
                };
            }
            mProjectDebounceTimer.Start();
            if (mProjectAutoSaveTimer == null)
            {
                mProjectAutoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(AutoSavePeriodSeconds) };
                mProjectAutoSaveTimer.Tick += (_, _) => TryAutoSaveCurrentProject(periodic: true);
            }
            mProjectAutoSaveTimer.Start();
        }

        #endregion

        #region 自动保存与草稿状态

        private void MainWindow_ProjectSelectorChanged(object sender, SelectionChangedEventArgs e)
        {
            if (mSuppressProjectDirtyTracking)
                return;
            if (e.OriginalSource is ComboBox)
                MarkProjectModelChanged();
        }

        internal void MarkProjectModelChanged()
        {
            if (!mProjectWorkspaceInitialized || mProjectWorkspaceDisposed || mSuppressProjectDirtyTracking)
                return;
            mProjectDirty = true;
            if (mProjectLibraryWriteLocked)
            {
                SetProjectDraftState(ProjectDraftState.Failed, mProjectLibraryNotice);
                return;
            }
            SetProjectDraftState(ProjectDraftState.Unsaved, "内容已修改，等待自动保存。");
            if (mProjectDebounceTimer != null)
            {
                mProjectDebounceTimer.Stop();
                mProjectDebounceTimer.Start();
            }
        }

        private void TryAutoSaveCurrentProject(bool periodic)
        {
            if (!mProjectWorkspaceInitialized || mProjectWorkspaceDisposed)
                return;
            if (mSuppressProjectDirtyTracking || IsProjectAiRunning())
                return;
            if (mProjectLibraryState == null || mActiveRuntime == null)
                return;
            if (mProjectLibraryWriteLocked)
            {
                if (mProjectDirty)
                    SetProjectDraftState(ProjectDraftState.Failed, mProjectLibraryNotice);
                return;
            }
            if (!periodic && !mProjectDirty)
                return;
            if (!TryValidateAllProjectInputs(out _))
            {
                if (mProjectDirty)
                    SetProjectDraftState(ProjectDraftState.Unsaved, "存在未完成或无效输入，尚未自动保存。");
                return;
            }
            if (!TryCaptureActiveProjectJson(out string captured, out string captureError))
            {
                mProjectLibraryNotice = "自动保存失败：" + captureError;
                SetProjectDraftState(ProjectDraftState.Failed, mProjectLibraryNotice);
                ShowShellStatusNotice("本地草稿自动保存失败：" + captureError);
                return;
            }
            ShellProjectRecord? activeRecord = FindProjectRecord(mProjectLibraryState, mProjectLibraryState.ActiveId);
            if (activeRecord == null)
                return;
            if (AreNativeProjectContentsEquivalent(activeRecord.NativeJson, captured))
            {
                mProjectDirty = false;
                if (mProjectDraftState != ProjectDraftState.Saved)
                    SetProjectDraftState(ProjectDraftState.Saved);
                return;
            }
            if (TryPersistCapturedNativeJson(captured, out string persistError))
            {
                mProjectDirty = false;
                mProjectLibraryNotice = string.Empty;
                SetProjectDraftState(ProjectDraftState.Saved);
            }
            else
            {
                mProjectLibraryNotice = "自动保存失败：" + persistError;
                SetProjectDraftState(ProjectDraftState.Failed, mProjectLibraryNotice);
                ShowShellStatusNotice("本地草稿自动保存失败：" + persistError);
            }
        }

        private void SetProjectDraftState(ProjectDraftState state, string? detail = null)
        {
            mProjectDraftState = state;
            mProjectDraftMessage = detail ?? string.Empty;
            if (ShellProjectDraftStatusText == null)
                return;
            string text = state switch
            {
                ProjectDraftState.Saved => "本地草稿已保存",
                ProjectDraftState.Failed => "本地草稿保存失败",
                _ => "本地草稿未保存"
            };
            ShellProjectDraftStatusText.Text = text;
            ShellProjectDraftStatusText.ToolTip = string.IsNullOrWhiteSpace(detail) ? null : detail;
            string brushKey = state switch
            {
                ProjectDraftState.Saved => "ShellAccentBrush",
                ProjectDraftState.Failed => "ShellExitTextHoverBrush",
                _ => "ShellNavMutedBrush"
            };
            ShellProjectDraftStatusText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        }

        private bool TrySaveCurrentProjectCore(bool validateInputs, out string error)
        {
            error = string.Empty;
            if (mProjectLibraryState == null || mActiveRuntime == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            if (mProjectLibraryWriteLocked)
            {
                error = GetProjectWriteLockedMessage();
                SetProjectDraftState(ProjectDraftState.Failed, error);
                return false;
            }
            if (validateInputs && !TryValidateAllProjectInputs(out error))
            {
                SetProjectDraftState(ProjectDraftState.Unsaved, error);
                return false;
            }
            if (!TryCaptureActiveProjectJson(out string captured, out string captureError))
            {
                error = captureError;
                mProjectLibraryNotice = "保存当前工程失败：" + error;
                SetProjectDraftState(ProjectDraftState.Failed, error);
                return false;
            }
            if (!TryPersistCapturedNativeJson(captured, out string persistError))
            {
                error = persistError;
                mProjectLibraryNotice = "保存当前工程失败：" + error;
                SetProjectDraftState(ProjectDraftState.Failed, error);
                ShowShellStatusNotice("本地草稿保存失败：" + error);
                return false;
            }
            mProjectDirty = false;
            mProjectLibraryNotice = string.Empty;
            SetProjectDraftState(ProjectDraftState.Saved);
            return true;
        }

        private bool TryPersistCapturedNativeJson(string capturedJson, out string error)
        {
            error = string.Empty;
            ShellProjectLibraryState? state = mProjectLibraryState;
            if (state == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            ShellProjectRecord? activeRecord = FindProjectRecord(state, state.ActiveId);
            if (activeRecord == null)
            {
                error = "未找到当前工程记录。";
                return false;
            }
            if (AreNativeProjectContentsEquivalent(activeRecord.NativeJson, capturedJson))
                return true;

            ShellProjectLibraryState candidate = ShellProjectLibraryStore.Clone(state);
            ShellProjectRecord? candidateRecord = FindProjectRecord(candidate, candidate.ActiveId);
            if (candidateRecord == null)
            {
                error = "未找到当前工程记录。";
                return false;
            }
            try
            {
                ShellProjectLibraryStore.ValidateNativeJson(capturedJson);
            }
            catch (Exception ex)
            {
                error = "当前工程数据无效：" + ex.Message;
                return false;
            }
            candidateRecord.NativeJson = capturedJson;
            candidateRecord.UpdatedUtc = DateTime.UtcNow;
            if (candidateRecord.UpdatedUtc < candidateRecord.CreatedUtc)
                candidateRecord.UpdatedUtc = candidateRecord.CreatedUtc;
            return TryCommitLibraryState(candidate, out error);
        }

        /// <summary>
        /// 仅对带 RVStudioProject 扩展的原生工程 JSON 改写名称；旧版纯 PageDictData/ShaftData JSON 不存在扩展名，
        /// 名称由工程记录与 fallbackName 提供，避免向旧格式写入不完整扩展破坏后续 Parse/Apply。
        /// </summary>
        private static string ApplyProjectNameToJson(string json, string name)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("原生工程内容为空。");
            JObject root = JObject.Parse(json);
            string result;
            if (root["RVStudioProject"] is JObject)
                result = ShellProjectDocumentCodec.WithName(json, name);
            else if (root.TryGetValue("RVStudioProject", out JToken? extensionToken) && extensionToken.Type != JTokenType.Null)
                result = ShellProjectDocumentCodec.WithName(json, name);
            else
                result = json;
            ShellProjectLibraryStore.ValidateNativeJson(result);
            return result;
        }

        /// <summary>
        /// Codec.Capture 每次写入 RVStudioProject.SavedAtUtc 元数据；比较实际工程内容时忽略该易变字段，
        /// 避免防抖/周期保存只因时间戳变化而每秒写入。
        /// </summary>
        private static bool AreNativeProjectContentsEquivalent(string? left, string? right)
        {
            if (string.Equals(left, right, StringComparison.Ordinal))
                return true;
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
                return false;
            try
            {
                JObject leftRoot = JObject.Parse(left);
                JObject rightRoot = JObject.Parse(right);
                RemoveVolatileProjectMetadata(leftRoot);
                RemoveVolatileProjectMetadata(rightRoot);
                return JToken.DeepEquals(leftRoot, rightRoot);
            }
            catch
            {
                return false;
            }
        }

        private static void RemoveVolatileProjectMetadata(JObject root)
        {
            if (root["RVStudioProject"] is JObject extension)
                extension.Remove("SavedAtUtc");
        }

        private bool TryCommitLibraryState(ShellProjectLibraryState candidate, out string error)
        {
            error = string.Empty;
            if (mProjectLibraryWriteLocked)
            {
                error = GetProjectWriteLockedMessage();
                return false;
            }
            if (mProjectLibraryState == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            if (mProjectLibraryStore == null)
            {
                candidate.Revision = mProjectLibraryState.Revision + 1;
                mProjectLibraryState = candidate;
                return true;
            }
            try
            {
                candidate.Revision = mProjectLibraryState.Revision;
                ShellProjectLibraryState saved = mProjectLibraryStore.Save(candidate, mProjectLibraryState.Revision);
                mProjectLibraryState = saved;
                return true;
            }
            catch (Exception ex)
            {
                error = "写入工程库失败：" + ex.Message;
                return false;
            }
        }

        private bool TryRollbackLibraryState(
            ShellProjectLibraryState committedState,
            ShellProjectLibraryState rollbackSource,
            out string error)
        {
            error = string.Empty;
            if (mProjectLibraryStore == null)
            {
                mProjectLibraryState = ShellProjectLibraryStore.Clone(rollbackSource);
                return true;
            }
            try
            {
                ShellProjectLibraryState rollback = ShellProjectLibraryStore.Clone(rollbackSource);
                ShellProjectLibraryState restored = mProjectLibraryStore.Save(rollback, committedState.Revision);
                mProjectLibraryState = restored;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        #endregion

        #region 输入校验与文档捕获

        private bool TryValidateAllProjectInputs(out string error)
        {
            error = string.Empty;
            if (mRVElementSet == null)
                return true;

            var invalid = new List<string>();
            var seenDescriptions = new HashSet<string>(StringComparer.Ordinal);
            var seenControls = new HashSet<FrameworkElement>(ReferenceEqualityComparer.Instance);
            var pendingCommits = new List<BindingExpression>();
            IReadOnlyList<CTANBasicContentPageObj> pages = EnumerateActivePages();
            CTANBasicContentPageObj? current = GetCurrentSelectedPageObject();
            if (current != null)
            {
                var ordered = new List<CTANBasicContentPageObj> { current };
                ordered.AddRange(pages.Where(page => !ReferenceEquals(page, current)));
                pages = ordered;
            }
            foreach (CTANBasicContentPageObj page in pages)
            {
                if (page == null)
                    continue;
                try
                {
                    string displayName = ShellNavigationCatalog.GetDisplayName(mRVElementSet, page);
                    IReadOnlyList<ShellParameterEntry> entries = ShellParameterDiscovery.Discover(page, displayName);
                    foreach (ShellParameterEntry entry in entries)
                    {
                        if (entry.Control is not TextBox textBox)
                            continue;
                        if (!seenControls.Add(textBox))
                            continue;
                        if (textBox.IsReadOnly || !textBox.IsEnabled)
                            continue;
                        BindingExpression? expression = textBox.GetBindingExpression(TextBox.TextProperty);
                        Binding? binding = expression?.ParentBinding
                            ?? BindingOperations.GetBinding(textBox, TextBox.TextProperty);
                        bool isNumeric = binding?.Source is CTANDouble || ShellNumericInput.GetEnabled(textBox);
                        if (!isNumeric)
                            continue;
                        string text = textBox.Text ?? string.Empty;
                        if (!ShouldTreatAsProjectInputText(expression, binding, text))
                            continue;
                        if (!TryConvertProjectInputText(binding, text, out string problem))
                        {
                            string description = FormatProjectInputField(entry, problem);
                            if (seenDescriptions.Add(description))
                                invalid.Add(description);
                            continue;
                        }
                        if (expression != null && binding != null
                            && binding.UpdateSourceTrigger != UpdateSourceTrigger.PropertyChanged
                            && expression.Status is BindingStatus.Active or BindingStatus.UpdateSourceError)
                        {
                            pendingCommits.Add(expression);
                        }
                    }
                }
                catch (Exception ex)
                {
                    error = "校验当前工程输入失败：" + ex.Message + "；未修改当前数据。";
                    return false;
                }
            }
            if (invalid.Count > 0)
            {
                int shown = Math.Min(8, invalid.Count);
                string fields = string.Join("、", invalid.Take(shown));
                string more = invalid.Count > shown ? " 等 " + invalid.Count + " 项" : string.Empty;
                error = "当前输入存在未完成或无效内容：" + fields + more + "。已保留当前输入文本，请修正后再继续。";
                return false;
            }
            // 全部输入通过“捕获安全性”校验后再统一提交，避免半数控件已提交、半数仍保留文本。
            foreach (BindingExpression pendingCommit in pendingCommits)
            {
                try
                {
                    pendingCommit.UpdateSource();
                }
                catch (Exception ex)
                {
                    error = "提交当前工程输入失败：" + ex.Message + "；未修改当前工程。";
                    return false;
                }
            }
            return true;
        }

        private static bool ShouldTreatAsProjectInputText(BindingExpression? expression, Binding? binding, string text)
        {
            if (expression != null
                && expression.Status is BindingStatus.Active or BindingStatus.UpdateSourceError)
            {
                return true;
            }
            // 从未激活/从未编辑且未绑定成功的隐藏 TextBox 文本为空或仍与源当前显示值一致时不阻塞保存。
            if (string.IsNullOrWhiteSpace(text))
                return false;
            if (binding?.Source is CTANDouble source)
            {
                try
                {
                    object? expected = binding.Converter != null
                        ? binding.Converter.Convert(
                            source.Value,
                            typeof(string),
                            binding.ConverterParameter,
                            binding.ConverterCulture ?? CultureInfo.CurrentCulture)
                        : source.Value.ToString(CultureInfo.CurrentCulture);
                    if (expected is string expectedText
                        && string.Equals(expectedText, text, StringComparison.Ordinal))
                    {
                        return false;
                    }
                }
                catch
                {
                    // 预判失败时按已编辑文本继续校验。
                }
            }
            return true;
        }

        private static bool TryConvertProjectInputText(Binding? binding, string text, out string problem)
        {
            problem = string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                problem = "未填写";
                return false;
            }
            object? converted;
            if (binding?.Converter != null)
            {
                try
                {
                    converted = binding.Converter.ConvertBack(
                        text,
                        typeof(double),
                        binding.ConverterParameter,
                        binding.ConverterCulture ?? CultureInfo.CurrentCulture);
                }
                catch
                {
                    problem = "格式无效";
                    return false;
                }
            }
            else
            {
                CultureInfo culture = binding?.ConverterCulture ?? CultureInfo.CurrentCulture;
                if (!double.TryParse(text, NumberStyles.Any, culture, out double parsed))
                {
                    problem = "格式无效";
                    return false;
                }
                converted = parsed;
            }
            if (converted == null
                || ReferenceEquals(converted, Binding.DoNothing)
                || ReferenceEquals(converted, DependencyProperty.UnsetValue))
            {
                problem = "格式无效";
                return false;
            }
            // 可表示的 double（包含旧 NaN/Infinity 历史文本）允许保存；是否可算由计算路径单独校核。
            if (converted is double)
                return true;
            try
            {
                _ = Convert.ToDouble(converted, CultureInfo.InvariantCulture);
                return true;
            }
            catch
            {
                problem = "格式无效";
                return false;
            }
        }

        private static string FormatProjectInputField(ShellParameterEntry entry, string problem)
        {
            string owner = !string.IsNullOrWhiteSpace(entry.OwnerDisplayName)
                ? entry.OwnerDisplayName
                : entry.ObjectDisplayName;
            string label = string.IsNullOrWhiteSpace(entry.Label) ? "未命名参数" : entry.Label;
            string field = string.IsNullOrWhiteSpace(owner) ? label : owner + " / " + label;
            return string.IsNullOrWhiteSpace(problem) ? field : field + "（" + problem + "）";
        }

        private IReadOnlyList<CTANBasicContentPageObj> EnumerateActivePages()
        {
            var result = new List<CTANBasicContentPageObj>();
            var seen = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);
            void AddPage(CTANBasicContentPageObj? page)
            {
                if (page != null && seen.Add(page))
                    result.Add(page);
            }
            AddPage(mRVElementSet);
            foreach (KeyValuePair<int, CTANBasicContentPageObj> pair in MainWindow.sPageIDDict)
                AddPage(pair.Value);
            void WalkTree(TreeViewItem? item)
            {
                if (item == null)
                    return;
                AddPage(item.DataContext as CTANBasicContentPageObj);
                foreach (object child in item.Items)
                {
                    if (child is TreeViewItem childItem)
                        WalkTree(childItem);
                }
            }
            if (mRVElementSet != null)
                WalkTree(mRVElementSet.mTreeViewItem);
            return result;
        }

        private bool TryCaptureActiveProjectJson(out string json, out string error)
        {
            json = string.Empty;
            error = string.Empty;
            ShellProjectLibraryState? state = mProjectLibraryState;
            if (state == null)
            {
                error = "工程库尚未初始化。";
                return false;
            }
            ShellProjectRecord? activeRecord = FindProjectRecord(state, state.ActiveId);
            if (activeRecord == null)
            {
                error = "未找到当前工程记录。";
                return false;
            }
            try
            {
                string captured = ShellProjectDocumentCodec.Capture(
                    mRVElementSet,
                    EnumerateActivePages(),
                    activeRecord.Name,
                    activeRecord.NativeJson);
                ShellProjectLibraryStore.ValidateNativeJson(captured);
                json = captured;
                return true;
            }
            catch (Exception ex)
            {
                error = "捕获当前工程数据失败：" + ex.Message;
                return false;
            }
        }

        #endregion

        #region 运行目标准备/激活与隔离

        private bool TryPrepareRuntime(
            Guid id,
            string name,
            string nativeJson,
            out ManagedProjectRuntime? runtime,
            out string error)
        {
            runtime = null;
            error = string.Empty;
            ShellProjectDocument document;
            try
            {
                ShellProjectLibraryStore.ValidateNativeJson(nativeJson);
                document = ShellProjectDocumentCodec.Parse(nativeJson, name);
                if (document == null || string.IsNullOrWhiteSpace(document.Json))
                    throw new InvalidDataException("解析得到的工程内容为空。");
            }
            catch (Exception ex)
            {
                error = "无法解析工程“" + name + "”：" + ex.Message;
                return false;
            }

            Dictionary<int, CTANBasicContentPageObj> previousRegistry = MainWindow.sPageIDDict;
            var previousComponentDict = new Dictionary<Shaft.ComponentKey, DrawBase>(Shaft.componentDict);
            CTANRVSet? previousWholeMachine = WholeMachineSnapshot.CurrentSet;
            var targetRegistry = new Dictionary<int, CTANBasicContentPageObj>();
            CTANRVSet? freshRoot = null;
            try
            {
                MainWindow.sPageIDDict = targetRegistry;
                freshRoot = new CTANRVSet();
                freshRoot.mCrankShaftSystem.mBelongedSet = freshRoot;
                ShellProjectDocumentCodec.Apply(document, freshRoot, targetRegistry);
            }
            catch (Exception ex)
            {
                error = "构造工程“" + name + "”失败：" + ex.Message;
                return false;
            }
            finally
            {
                MainWindow.sPageIDDict = previousRegistry;
                RestoreComponentDict(previousComponentDict);
                RestoreWholeMachineSnapshot(previousWholeMachine);
            }

            if (freshRoot == null)
            {
                error = "构造工程“" + name + "”失败：目标对象为空。";
                return false;
            }

            try
            {
                // 在目标根上安装参数卡片（仅操作新根页面控件，不接触当前 UI 宿主）。
                ShellParameterCards.Install(freshRoot, mInputPage, OpenParameterHelp);
                ShellParameterGearCards.Install(freshRoot, mInputPage, OpenParameterHelp);
                ShellCycloidParameterCards.Install(freshRoot, mInputPage, OpenParameterHelp);
            }
            catch (Exception ex)
            {
                error = "安装工程“" + name + "”参数卡片失败：" + ex.Message;
                return false;
            }

            ShellCalculationFreshness freshness;
            try
            {
                freshness = new ShellCalculationFreshness(freshRoot);
            }
            catch (Exception ex)
            {
                error = "初始化工程“" + name + "”计算状态失败：" + ex.Message;
                return false;
            }

            runtime = new ManagedProjectRuntime
            {
                ProjectId = id,
                Name = name,
                Root = freshRoot,
                Registry = targetRegistry,
                Freshness = freshness,
                Warnings = document.Warnings ?? Array.Empty<string>()
            };
            return true;
        }

        private static bool TryCaptureRuntimeJson(
            ManagedProjectRuntime runtime,
            string name,
            string? originalJson,
            out string json,
            out string error)
        {
            json = string.Empty;
            error = string.Empty;
            try
            {
                string captured = ShellProjectDocumentCodec.Capture(
                    runtime.Root,
                    runtime.Registry.Values,
                    name,
                    originalJson);
                ShellProjectLibraryStore.ValidateNativeJson(captured);
                json = captured;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private bool TryActivateRuntime(ManagedProjectRuntime target, out string error)
        {
            error = string.Empty;
            ManagedProjectRuntime? previousRuntime = mActiveRuntime;
            CTANRVSet previousRoot = mRVElementSet;
            Dictionary<int, CTANBasicContentPageObj> previousRegistry = MainWindow.sPageIDDict;
            ShellCalculationFreshness? previousFreshness = mCalculationFreshness;
            CTANRVSet? previousWholeMachine = WholeMachineSnapshot.CurrentSet;
            AIChatPanel previousAiPanel = mAIChatPanel;
            CTANBasicContentPageObj? previousSelectedPage = mSelectedPageObject;
            TreeViewItem? previousSelectedTree = mSelectedTreeItem;
            ShellNavigationModule? previousModule = mCurrentShellModule;
            IReadOnlyList<ShellNavigationModule> previousModules = mShellModules;

            try
            {
                PrepareShaftWorkspaceForProjectSwap(previousRoot);
                CloseProjectOverlaysForSwap();
                DetachOldProjectHostsForSwap();
                mSuppressProjectDirtyTracking = true;
                try
                {
                    mRVElementSet = target.Root;
                    MainWindow.sPageIDDict = target.Registry;
                    AttachShaftModelSubscription(mRVElementSet);
                    mTreeView.Items.Clear();
                    mTreeView.Items.Add(mRVElementSet.mTreeViewItem);
                    ExpandAllTreeItems(mRVElementSet.mTreeViewItem);

                    if (target.Freshness != null)
                    {
                        target.Freshness.Changed -= MainWindow_CalculationFreshnessChanged;
                        target.Freshness.Changed += MainWindow_CalculationFreshnessChanged;
                    }
                    mCalculationFreshness = target.Freshness;

                    WholeMachineSnapshot.Register(mRVElementSet);
                    RebuildActiveShaftComponentDict(mRVElementSet);
                    mRVElementSet.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage?.RefreshWorkspaceDrawing();

                    mAIChatPanel = new AIChatPanel();
                    if (ShellAssistantPanel != null)
                        ShellAssistantPanel.AiPanel = mAIChatPanel;

                    mSelectedPageObject = null;
                    mSelectedTreeItem = null;
                    mCurrentShellModule = null;
                    mShellModules = Array.Empty<ShellNavigationModule>();
                    if (mContentTab != null)
                    {
                        mInShellSelection = true;
                        try
                        {
                            mContentTab.SelectedItem = mInputTab;
                        }
                        finally
                        {
                            mInShellSelection = false;
                        }
                    }
                    AttachShellModuleContextMenus();
                    mShellNavigationInitialized = false;
                    InitializeShellNavigation();
                    OpenShellModule(ShellNavigationCatalog.ConditionsModuleId, preferredObject: mRVElementSet, ensureInputTab: true);
                    RefreshCalculationFreshnessDisplay();
                }
                finally
                {
                    mSuppressProjectDirtyTracking = false;
                }
            }
            catch (Exception ex)
            {
                error = "激活工程界面失败：" + ex.Message;
                try
                {
                    if (target.Freshness != null)
                        target.Freshness.Changed -= MainWindow_CalculationFreshnessChanged;
                    DetachShaftModelSubscription();
                    ReleaseShaft3DWorkspaceForRoot(target.Root, cancelWorkspaceDrawing: true);
                    mRVElementSet = previousRoot;
                    MainWindow.sPageIDDict = previousRegistry;
                    mCalculationFreshness = previousFreshness;
                    AttachShaftModelSubscription(previousRoot);
                    mTreeView.Items.Clear();
                    mTreeView.Items.Add(previousRoot.mTreeViewItem);
                    ExpandAllTreeItems(previousRoot.mTreeViewItem);
                    RestoreWholeMachineSnapshot(previousWholeMachine);
                    RebuildActiveShaftComponentDict(previousRoot);
                    previousRoot?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage?.RefreshWorkspaceDrawing();
                    mAIChatPanel = previousAiPanel;
                    if (ShellAssistantPanel != null)
                        ShellAssistantPanel.AiPanel = previousAiPanel;
                    mSelectedPageObject = previousSelectedPage;
                    mSelectedTreeItem = previousSelectedTree;
                    mCurrentShellModule = previousModule;
                    mShellModules = previousModules;
                    AttachShellModuleContextMenus();
                    mShellNavigationInitialized = false;
                    InitializeShellNavigation();
                    OpenShellModule(
                        ShellNavigationCatalog.ConditionsModuleId,
                        preferredObject: previousSelectedPage ?? previousRoot,
                        ensureInputTab: true);
                    RefreshCalculationFreshnessDisplay();
                }
                catch
                {
                    // 保留原始激活错误；回退过程中不再覆盖错误信息。
                }
                return false;
            }

            if (previousFreshness != null && !ReferenceEquals(previousFreshness, target.Freshness))
            {
                previousFreshness.Changed -= MainWindow_CalculationFreshnessChanged;
                previousFreshness.Dispose();
            }
            if (previousRuntime != null && !ReferenceEquals(previousRuntime, target))
                previousRuntime.Freshness = null;
            mActiveRuntime = target;
            return true;
        }

        private void CloseProjectOverlaysForSwap()
        {
            ReleaseManualWorkspaceForProjectSwap();
            ExitShaftAutomaticMode(restoreManualChrome: false);
            if (mShellSearchOpen)
                CloseShellSearch(restoreFocus: false);
            if (IsAppearancePanelOpen)
                HideAppearancePanel();
            DrawerTopInContainer.IsOpen = false;
            DrawerTopInContainerShaft.IsOpen = false;
            if (DrawerContentHost != null)
                DrawerContentHost.Content = null;
            if (DrawerContentHostShaft != null)
                DrawerContentHostShaft.Content = null;
            if (IsShellAssistantOpen)
            {
                mShellAssistantOpen = false;
                UpdateShellAssistantTitleButtons(null);
                mAssistantMotionVersion++;
                FinishAssistantHiddenImmediate();
            }
        }

        private void DetachOldProjectHostsForSwap()
        {
            DetachCycloidOutputGridFromHost();
            if (mInputPage?.mPage != null)
                mInputPage.mPage.Content = null;
            if (mOutputPage?.mPage != null)
                mOutputPage.mPage.Content = null;
            if (mExamplePage?.mPage != null)
                mExamplePage.mPage.Content = null;
            if (m3DPage?.mPage != null)
                m3DPage.mPage.Content = null;
            if (mPropertyPage?.mPage != null)
                mPropertyPage.mPage.Content = null;
            DetachFigureSourceWatchers();
            mFigureViewer.Clear();
            if (ShellObjectSwitcherPanel != null)
                ShellObjectSwitcherPanel.Children.Clear();
            if (ShellAssistantPanel != null)
                ShellAssistantPanel.UpdateParameterHelp(null, "未选择对象", string.Empty, Array.Empty<ShellParameterEntry>());
        }

        private static void RebuildActiveShaftComponentDict(CTANRVSet root)
        {
            Shaft.componentDict.Clear();
            Shaft? shaft = root?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage?.currentShaft;
            if (shaft != null)
                shaft.RebuildComponentDict();
        }

        private static void RestoreComponentDict(Dictionary<Shaft.ComponentKey, DrawBase> saved)
        {
            Shaft.componentDict.Clear();
            foreach (KeyValuePair<Shaft.ComponentKey, DrawBase> pair in saved)
                Shaft.componentDict[pair.Key] = pair.Value;
        }

        private static void RestoreWholeMachineSnapshot(CTANRVSet? snapshot)
        {
            if (snapshot != null)
            {
                WholeMachineSnapshot.Register(snapshot);
                return;
            }
            try
            {
                FieldInfo? field = typeof(WholeMachineSnapshot).GetField("_current", BindingFlags.Static | BindingFlags.NonPublic);
                field?.SetValue(null, null);
            }
            catch
            {
                // 快照仅用于辅助工具；恢复失败不覆盖当前 UI/数据状态。
            }
        }

        private void DisposeRuntime(ManagedProjectRuntime? runtime)
        {
            if (runtime == null)
                return;
            try
            {
                runtime.Root?.mCrankShaftSystem?.mCrankShaft?.mShaftDesignPage?.CancelScheduledWorkspaceDrawing();
                ReleaseShaft3DWorkspaceForRoot(runtime.Root, cancelWorkspaceDrawing: true);
                if (runtime.Freshness != null)
                {
                    runtime.Freshness.Changed -= MainWindow_CalculationFreshnessChanged;
                    runtime.Freshness.Dispose();
                }
            }
            catch
            {
                // 释放失败不影响事务回退结果。
            }
            runtime.Freshness = null;
        }

        #endregion

        #region 界面入口与同步

        private void ShellProjectListItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not Guid id)
                return;
            if (id == ActiveProjectId)
                return;
            if (!TrySwitchProject(id, out string error))
            {
                ShowShellStatusNotice(error);
                if (!IsProjectAiRunning())
                {
                    MessageBox.Show(this, error, "无法切换工程", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void ShellProjectRenameButton_Click(object sender, RoutedEventArgs e)
        {
            OpenProjectRenameDialog(ActiveProjectId);
        }

        private void ShellProjectManageButton_Click(object sender, RoutedEventArgs e)
        {
            OpenProjectLibraryManager();
        }

        internal void OpenProjectLibraryManager()
        {
            if (mProjectLibraryState == null)
            {
                ShowShellStatusNotice("工程库尚未初始化。");
                return;
            }
            var window = new ShellProjectLibraryWindow(this);
            window.ShowDialog();
        }

        internal void OpenProjectRenameDialog(Guid id)
        {
            if (mProjectLibraryState == null || id == Guid.Empty)
            {
                ShowShellStatusNotice("当前没有可重命名的工程。");
                return;
            }
            var window = new ShellProjectLibraryWindow(this);
            window.ShowRename(id);
            window.ShowDialog();
        }

        private string? GetManagedProjectDisplayName()
        {
            if (!mProjectWorkspaceInitialized)
                return null;
            string name = ActiveProjectName;
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }

        private string GetDefaultProjectExportFileName(string extension)
        {
            string baseName = ActiveProjectName;
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = "未命名工程";
            foreach (char invalid in Path.GetInvalidFileNameChars())
                baseName = baseName.Replace(invalid, '_');
            baseName = baseName.Trim().TrimEnd('.');
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = "未命名工程";
            if (string.IsNullOrEmpty(extension))
                extension = ".json";
            if (!extension.StartsWith(".", StringComparison.Ordinal))
                extension = "." + extension;
            return baseName + extension;
        }

        private void RefreshProjectChrome()
        {
            string name = ActiveProjectName;
            Title = string.IsNullOrWhiteSpace(name)
                ? ProjectWindowTitleSuffix
                : name + " - " + ProjectWindowTitleSuffix;
            RefreshShellProjectCard();
            RefreshProjectList();
        }

        private void RefreshProjectList()
        {
            if (ShellProjectList == null)
                return;
            List<ShellProjectListItem> items = new List<ShellProjectListItem>();
            Guid activeId = ActiveProjectId;
            foreach (ShellProjectRecord record in GetManagedProjects())
            {
                bool active = record.Id == activeId;
                items.Add(new ShellProjectListItem
                {
                    Id = record.Id,
                    Name = record.Name,
                    Subtitle = active ? "当前工程" : "点击切换",
                    ActiveVisibility = active ? Visibility.Visible : Visibility.Collapsed,
                    ToolTip = active ? "当前工程：" + record.Name : "切换到工程：" + record.Name
                });
            }
            ShellProjectList.ItemsSource = items;
            if (ShellProjectListCountText != null)
                ShellProjectListCountText.Text = "共 " + items.Count.ToString(CultureInfo.InvariantCulture) + " 个";
        }

        private static ShellProjectRecord? FindProjectRecord(ShellProjectLibraryState? state, Guid id)
        {
            if (state?.Projects == null)
                return null;
            foreach (ShellProjectRecord record in state.Projects)
            {
                if (record != null && record.Id == id)
                    return record;
            }
            return null;
        }

        private static bool HasProjectName(ShellProjectLibraryState state, string name, Guid? exceptId)
        {
            if (state?.Projects == null)
                return false;
            foreach (ShellProjectRecord record in state.Projects)
            {
                if (record == null)
                    continue;
                if (exceptId.HasValue && record.Id == exceptId.Value)
                    continue;
                if (string.Equals(record.Name, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private bool IsProjectAiRunning()
        {
            AIChatPanel? panel = mAIChatPanel;
            return panel != null && panel.IsRunning;
        }

        private static string BuildAiBusyMessage(string action)
        {
            return "AI 助手正在运行，请等待当前对话完成后再" + action + "。";
        }

        private string GetProjectWriteLockedMessage()
        {
            if (mProjectLibraryCorrupted)
                return "工程库文件损坏，已保留原文件并暂停写入；请导出恢复文件或另存 JSON。";
            return "工程库当前处于只读锁定状态，无法写入；请另存 JSON 或导出恢复文件。";
        }

        private static string BuildWarningsNotice(IReadOnlyList<string>? warnings)
        {
            if (warnings == null || warnings.Count == 0)
                return string.Empty;
            return string.Join("；", warnings.Where(w => !string.IsNullOrWhiteSpace(w)));
        }

        private bool TryNormalizeExportPath(string path, out string fullPath, out string error)
        {
            fullPath = string.Empty;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "导出路径不能为空。";
                return false;
            }
            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                error = "导出路径无效：" + ex.Message;
                return false;
            }
            if (string.IsNullOrEmpty(Path.GetFileName(fullPath)))
            {
                error = "导出路径必须指向一个文件。";
                return false;
            }
            if (Directory.Exists(fullPath))
            {
                error = "导出路径指向目录：" + fullPath;
                return false;
            }
            if (mProjectLibraryStore != null
                && string.Equals(fullPath, mProjectLibraryStore.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                error = "导出路径不能覆盖当前工程库文件：" + fullPath;
                return false;
            }
            return true;
        }

        private static void WriteFileAtomically(string fullPath, string content)
        {
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tempPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                if (File.Exists(fullPath))
                    File.Replace(tempPath, fullPath, null, ignoreMetadataErrors: true);
                else
                    File.Move(tempPath, fullPath, overwrite: false);
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch
                {
                }
                throw;
            }
        }

        private byte[]? TryReadProjectLibraryBytes()
        {
            if (mProjectLibraryStore == null)
                return null;
            return TryReadProjectLibraryBytes(mProjectLibraryStore.FilePath);
        }

        private static byte[]? TryReadProjectLibraryBytes(string filePath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
                    return File.ReadAllBytes(filePath);
            }
            catch
            {
            }
            return null;
        }

        #endregion
    }
}
