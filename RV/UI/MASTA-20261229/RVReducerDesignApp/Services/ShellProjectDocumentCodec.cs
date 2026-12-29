using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace RVReducerDesignApp
{
    /// <summary>
    /// Parsed, validated WPF project document wrapper.
    /// Json keeps the original text supplied to Parse (before any legacy migration).
    /// </summary>
    public sealed class ShellProjectDocument
    {
        private readonly List<string> mWarnings;
        private readonly JObject mRootObject;
        private readonly ParsedProject mProject;

        private ShellProjectDocument(string json, string name, JObject rootObject, ParsedProject project, List<string> warnings)
        {
            Json = json;
            Name = name;
            mRootObject = rootObject;
            mProject = project;
            mWarnings = warnings;
        }

        public string Json { get; }
        public string Name { get; }
        public IReadOnlyList<string> Warnings => mWarnings;

        internal JObject RootObject => mRootObject;
        internal ParsedProject Project => mProject;

        internal static ShellProjectDocument Create(
            string json,
            string name,
            JObject rootObject,
            ParsedProject project,
            List<string> warnings)
        {
            return new ShellProjectDocument(json, name, rootObject, project, warnings);
        }
    }

    internal sealed class ParsedProject
    {
        public Dictionary<string, ProjectPageDescriptor> KnownPages { get; } = new Dictionary<string, ProjectPageDescriptor>(StringComparer.Ordinal);
        public Dictionary<string, List<string>> DynamicLists { get; } = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        public ProjectShaftDocument Shafts { get; } = new ProjectShaftDocument();
        public List<ProjectCanvasLink> CanvasLinks { get; } = new List<ProjectCanvasLink>();
    }

    internal sealed class ProjectPageDescriptor
    {
        public string Path = string.Empty;
        public string PageType = string.Empty;
        public string? DataKey;
        public string? Header;
        public string? TreeNodeName;
        public string? ExplicitDataKey;
        public string? AliasPath;
        public string? InputGridAliasPath;
        public string? TreeParentPath;
        public int TreeIndex = -1;
        public bool IsDynamic;
        public int ShaftEndRole;
        public int MainBearingSide;
        public bool IsShaftReserve;
        public JObject Values = new JObject();
    }

    internal sealed class ProjectShaftDocument
    {
        public bool HasExtensionShafts;
        public JToken? TopLevelShaftToken;
        public JToken? CurrentToken;
        public List<JToken> AllTokens { get; } = new List<JToken>();
        public int ShaftIdCounter;
        public int CurrentAllIndex = -1;
    }

    internal sealed class ProjectCanvasLink
    {
        public string PagePath = string.Empty;
        public string ShaftRef = "current";
        public string ComponentKind = string.Empty;
        public int ComponentIndex;
    }

    /// <summary>
    /// Explicit capture / parse / apply codec for the WPF design project.
    /// It only manipulates source data and bindings; it never runs calculations,
    /// never touches Native/VTK state, and never writes project names into root data keys.
    /// </summary>
    public static class ShellProjectDocumentCodec
    {
        private const int CurrentVersion = 1;
        private const string ProjectFormat = "RVReducerDesignApp.ShellProject";
        private const string ProjectSource = "RVReducerDesignApp";
        private const string DefaultName = "未命名工程";

        private const string RootPath = "root";
        private const string InvPairPath = "invGearPair";
        private const string InvSunPath = "invGearPair.gears[0]";
        private const string InvPlanetPath = "invGearPair.gears[1]";
        private const string InvTorquePath = "invGearPair.torque";
        private const string CycloidPairPath = "cycloidGearPair";
        private const string CycloidGearPath = "cycloidGearPair.gear";
        private const string CycloidPin0Path = "cycloidGearPair.pinions[0]";
        private const string CycloidPin1Path = "cycloidGearPair.pinions[1]";
        private const string CycloidSlew0Path = "cycloidGearPair.slewingBearings[0]";
        private const string CycloidSlew1Path = "cycloidGearPair.slewingBearings[1]";
        private const string ShaftSystemPath = "crankShaftSystem";
        private const string CrankShaftPath = "crankShaftSystem.crankShaft";
        private const string MainBearingPath = "mainBearing";
        private const string GearDrawerPath = "gearRecommendationDrawer";
        private const string ShaftDrawerPath = "shaftRecommendationDrawer";

        private const string CrankBearingsList = "crankShaftSystem.bearings";
        private const string CrankCycloidPinionsList = "crankShaftSystem.cycloidPinions";
        private const string CrankCycloidSlewingList = "crankShaftSystem.cycloidSlewingBearings";
        private const string CrankGearsList = "crankShaftSystem.gears";
        private const string MainBearingsList = "mainBearing.bearings";

        private static readonly string[] sDynamicListKeys =
        {
            CrankBearingsList,
            CrankCycloidPinionsList,
            CrankCycloidSlewingList,
            CrankGearsList,
            MainBearingsList
        };

        private static readonly string[] sInvGearSharedKeys =
        {
            "法向模数", "压力角", "螺旋角", "中心距", "使用系数", "均载系数",
            "润滑油粘度(v40)", "行星轮个数",
            "螺旋线修形方式", "是否对接触区进行控制", "齿廓修形是否能够补偿变形",
            "接触最小安全系数", "齿轮副类型", "驱动齿轮", "触点间隙[j_bn]"
        };

        private static readonly string[] sCycloidSharedKeys =
        {
            "偏心距", "设计齿宽", "量棒直径", "量棒公差", "精度等级",
            "弹性模量", "使用系数", "摆线轮传递总力矩", "齿数"
        };

        private static readonly string[] sSharedLoadFactorKeys =
        {
            "螺旋线修形方式", "齿廓修形是否能够补偿变形", "是否对接触区进行控制"
        };

        private static readonly JsonSerializerSettings sReadSettings = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            FloatParseHandling = FloatParseHandling.Double,
            DateParseHandling = DateParseHandling.None,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Include
        };

        private static readonly JsonSerializerSettings sShaftWriteSettings = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            ContractResolver = new NoRuntimeBrushContractResolver()
        };

        private sealed class NoRuntimeBrushContractResolver : DefaultContractResolver
        {
            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
            {
                JsonProperty property = base.CreateProperty(member, memberSerialization);
                if (member.Name == nameof(DrawBase.FillShape)
                    || member.Name == "CanvasGraphic"
                    || member.Name == "componentDict")
                {
                    property.ShouldSerialize = _ => false;
                }
                return property;
            }
        }

        private sealed class StagedShaftState
        {
            public Shaft? CurrentShaft;
            public List<Shaft> AllShafts = new List<Shaft>();
            public int ShaftIdCounter;
            public int CurrentAllIndex = -1;
        }

        private sealed class CapturedPage
        {
            public string Path = string.Empty;
            public CTANBasicContentPageObj Page = null!;
            public bool IsDynamic;
            public string? AliasPath;
            public string? InputGridAliasPath;
            public string? TreeParentPath;
            public int TreeIndex = -1;
            public string? DataKey;
            public string? Header;
            public string? TreeNodeName;
            public string? ExplicitDataKey;
            public int MainBearingSide;
            public JObject Values = new JObject();
        }

        // ---------------------------------------------------------------------
        // Public API
        // ---------------------------------------------------------------------

        public static string Capture(
            CTANRVSet root,
            IEnumerable<CTANBasicContentPageObj> pages,
            string name,
            string? originalJson = null)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));

            // pages is the caller's current registry view. Only pages reachable
            // from root are captured; other root's registry residue is ignored.
            _ = pages;

            JObject? baseRoot = null;
            if (!string.IsNullOrWhiteSpace(originalJson))
            {
                ShellProjectDocument baseDoc = Parse(originalJson, name);
                baseRoot = (JObject)baseDoc.RootObject.DeepClone();
            }

            // Capture must persist synchronized source-to-graphic geometry even when
            // this model is not attached to the active MainWindow edit subscription.
            ShaftAssemblyLinks.SynchronizeAssemblyGraphics(root);

            List<CapturedPage> captured = CapturePages(root, out Dictionary<string, List<string>> dynamicLists, out List<ProjectCanvasLink> canvasLinks, out StagedShaftState shaftState);
            string normalizedName = NormalizeCaptureName(name, baseRoot);

            JObject output = baseRoot ?? new JObject();

            // Merge legacy compatibility view. Preserve unknown legacy pages/params;
            // live known values always overwrite old values.
            JObject legacyPages = output["PageDictData"] is JObject oldLegacyPages
                ? (JObject)oldLegacyPages.DeepClone()
                : new JObject();

            HashSet<string> nonMainLegacyNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (CapturedPage capturedPage in captured)
            {
                if (IsMainBearingCapturedPath(capturedPage.Path))
                    continue;
                string? legacyName = ResolveCapturedLegacyPageName(capturedPage);
                if (string.IsNullOrWhiteSpace(legacyName))
                    continue;
                MergeCapturedLegacyPageValues(legacyPages, legacyName!, capturedPage.Values);
                nonMainLegacyNames.Add(legacyName!);
            }
            foreach (CapturedPage capturedPage in captured)
            {
                if (!IsMainBearingCapturedPath(capturedPage.Path))
                    continue;
                string? legacyName = ResolveCapturedLegacyPageName(capturedPage);
                if (string.IsNullOrWhiteSpace(legacyName))
                    continue;
                string mainLegacyName = ResolveMainBearingLegacyPageName(capturedPage, legacyName!, nonMainLegacyNames);
                MergeCapturedLegacyPageValues(legacyPages, mainLegacyName, capturedPage.Values);
                nonMainLegacyNames.Add(mainLegacyName);
            }
            output["PageDictData"] = legacyPages;

            // Top-level ShaftData is the legacy current-shaft view. Keep unknown
            // top-level fields on the document, but live current shaft wins.
            JToken? currentShaftToken = shaftState.CurrentShaft != null
                ? CaptureShaftToken(shaftState.CurrentShaft)
                : null;
            output["ShaftData"] = currentShaftToken != null ? currentShaftToken.DeepClone() : JValue.CreateNull();

            JObject? oldExt = output["RVStudioProject"] as JObject;
            JObject ext = oldExt != null
                ? (JObject)oldExt.DeepClone()
                : new JObject();

            // Preserve unknown extension page descriptors; replace known schema pages.
            JObject oldExtPages = new JObject();
            if (oldExt != null && oldExt["Pages"] is JObject oldPagesObject)
                oldExtPages = oldPagesObject;
            JObject newExtPages = new JObject();
            foreach (JProperty oldPageProp in oldExtPages.Properties())
            {
                if (!TryClassifyKnownPagePath(oldPageProp.Name, out _))
                    newExtPages[oldPageProp.Name] = oldPageProp.Value.DeepClone();
            }

            foreach (CapturedPage capturedPage in captured)
            {
                JObject descriptor = oldExtPages[capturedPage.Path] is JObject oldDescriptor
                    ? (JObject)oldDescriptor.DeepClone()
                    : new JObject();

                descriptor["PageType"] = new JValue(capturedPage.Page.GetType().FullName ?? capturedPage.Page.GetType().Name);
                descriptor["DataKey"] = NullableStringToken(capturedPage.DataKey);
                descriptor["Header"] = NullableStringToken(capturedPage.Header);
                descriptor["Name"] = NullableStringToken(capturedPage.TreeNodeName);
                descriptor["ExplicitDataKey"] = NullableStringToken(capturedPage.ExplicitDataKey);
                descriptor["AliasPath"] = NullableStringToken(capturedPage.AliasPath);
                descriptor["InputGridAliasPath"] = NullableStringToken(capturedPage.InputGridAliasPath);
                descriptor["TreeParentPath"] = NullableStringToken(capturedPage.TreeParentPath);
                descriptor["TreeIndex"] = new JValue(capturedPage.TreeIndex);
                if (IsMainBearingCapturedPath(capturedPage.Path))
                {
                    descriptor["MainBearingSide"] = new JValue(capturedPage.MainBearingSide);
                }
                if (TryParseIndexedPath(capturedPage.Path, CrankBearingsList, out _)
                    && capturedPage.Page is CTANBearing crankBearing)
                {
                    if (!IsValidShaftEndRole(crankBearing.ShaftEndRole))
                        throw new InvalidOperationException($"页面 {capturedPage.Path} 的曲轴端别值 {crankBearing.ShaftEndRole} 非法，无法保存。");
                    descriptor["ShaftEndRole"] = new JValue(crankBearing.ShaftEndRole);
                    descriptor["IsShaftReserve"] = new JValue(
                        crankBearing.IsShaftReserve && crankBearing.CanvasGraphic == null);
                }

                JObject mergedValues = descriptor["Values"] is JObject oldValues
                    ? (JObject)oldValues.DeepClone()
                    : new JObject();
                foreach (JProperty valueProp in capturedPage.Values.Properties())
                    mergedValues[valueProp.Name] = valueProp.Value.DeepClone();
                descriptor["Values"] = mergedValues;
                newExtPages[capturedPage.Path] = descriptor;
            }
            ext["Pages"] = newExtPages;

            // Preserve unknown dynamic list keys from original extension, overwrite known ones.
            JObject oldExtDynamicLists = new JObject();
            if (oldExt != null && oldExt["DynamicLists"] is JObject oldListsObject)
                oldExtDynamicLists = oldListsObject;
            JObject newDynamicLists = new JObject();
            foreach (JProperty oldListProp in oldExtDynamicLists.Properties())
            {
                if (!sDynamicListKeys.Contains(oldListProp.Name, StringComparer.Ordinal))
                    newDynamicLists[oldListProp.Name] = oldListProp.Value.DeepClone();
            }
            foreach (string listKey in sDynamicListKeys)
            {
                JArray listArray = new JArray();
                if (dynamicLists.TryGetValue(listKey, out List<string>? listPaths))
                {
                    foreach (string path in listPaths)
                        listArray.Add(path);
                }
                newDynamicLists[listKey] = listArray;
            }
            ext["DynamicLists"] = newDynamicLists;

            JArray allShaftsArray = new JArray();
            foreach (Shaft shaft in shaftState.AllShafts)
                allShaftsArray.Add(CaptureShaftToken(shaft));

            JObject shaftsObject = new JObject
            {
                ["ShaftIdCounter"] = new JValue(shaftState.ShaftIdCounter),
                ["CurrentAllIndex"] = new JValue(shaftState.CurrentAllIndex),
                ["Current"] = currentShaftToken != null ? currentShaftToken.DeepClone() : JValue.CreateNull(),
                ["All"] = allShaftsArray
            };
            ext["Shafts"] = shaftsObject;

            JArray linksArray = new JArray();
            foreach (ProjectCanvasLink link in canvasLinks)
            {
                linksArray.Add(new JObject
                {
                    ["PagePath"] = link.PagePath,
                    ["ShaftRef"] = link.ShaftRef,
                    ["ComponentKind"] = link.ComponentKind,
                    ["ComponentIndex"] = link.ComponentIndex
                });
            }
            ext["CanvasLinks"] = linksArray;

            ext["Version"] = new JValue(CurrentVersion);
            if (ext["Format"] == null)
                ext["Format"] = new JValue(ProjectFormat);
            if (ext["Source"] == null)
                ext["Source"] = new JValue(ProjectSource);
            ext["Name"] = new JValue(normalizedName);
            ext["SavedAtUtc"] = new JValue(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            output["RVStudioProject"] = ext;

            return output.ToString(Formatting.Indented);
        }

        public static ShellProjectDocument Parse(string json, string fallbackName = "未命名工程")
        {
            if (json == null)
                throw new ArgumentNullException(nameof(json));

            JObject root;
            try
            {
                JToken? token = JsonConvert.DeserializeObject<JToken>(json, sReadSettings);
                if (token is not JObject rootObject)
                    throw new InvalidDataException("工程 JSON 顶层必须是对象。");
                root = rootObject;
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("工程 JSON 格式无效：" + ex.Message, ex);
            }

            RejectWebProjectFormat(root);

            List<string> warnings = new List<string>();
            ParsedProject project = new ParsedProject();
            foreach (string listKey in sDynamicListKeys)
                project.DynamicLists[listKey] = new List<string>();

            JObject? ext = root["RVStudioProject"] as JObject;
            bool hasExtension = root.TryGetValue("RVStudioProject", out JToken? extToken) && extToken.Type != JTokenType.Null;
            if (hasExtension && ext == null)
                throw new InvalidDataException("RVStudioProject 必须是对象。");

            int? extensionVersion = null;
            string? extensionName = null;
            if (ext != null)
            {
                if (!ext.TryGetValue("Version", out JToken? versionToken))
                    throw new InvalidDataException("RVStudioProject 缺少 Version。");
                int version = ReadIntToken(versionToken, "RVStudioProject.Version");
                if (version != CurrentVersion)
                    throw new NotSupportedException($"不支持的 RVStudioProject 版本：{version}（仅支持 {CurrentVersion}）。");
                extensionVersion = version;

                if (ext.TryGetValue("Name", out JToken? nameToken) && nameToken.Type != JTokenType.Null)
                {
                    if (nameToken.Type != JTokenType.String)
                        throw new InvalidDataException("RVStudioProject.Name 必须是字符串。");
                    extensionName = nameToken.Value<string>();
                }
            }

            // Validate top-level legacy fields regardless of extension presence.
            ProjectShaftDocument shafts = project.Shafts;
            if (root.TryGetValue("ShaftData", out JToken? topShaftToken) && topShaftToken.Type != JTokenType.Null)
            {
                ValidateShaftToken(topShaftToken, "ShaftData", warnings);
                shafts.TopLevelShaftToken = topShaftToken.DeepClone();
            }

            JObject pageDictData = ParseLegacyPageDict(root, warnings);
            if (ext != null)
            {
                ParseExtensionPages(ext, project, warnings);
                ParseExtensionDynamicLists(ext, project, warnings);
                ValidateKnownPageRelationships(project);
                ParseExtensionShafts(ext, shafts, warnings);
                ParseExtensionCanvasLinks(ext, project);
            }
            else
            {
                BuildLegacyProject(project, pageDictData, root, warnings);
            }

            // Validate shaft state and canvas links against staged shafts before returning,
            // so malformed documents fail at Parse time without touching any target.
            StagedShaftState stagedShafts = BuildStagedShaftState(project.Shafts, null);
            ValidateCanvasLinks(project, stagedShafts);

            // Validate binding-critical fresh-root-independent structure of known pages.
            string name = NormalizeName(extensionName, fallbackName);
            ShellProjectDocument document = ShellProjectDocument.Create(json, name, root, project, warnings);
            return document;
        }

        public static void Apply(ShellProjectDocument document, CTANRVSet root, Dictionary<int, CTANBasicContentPageObj> registry)
        {
            if (document == null)
                throw new ArgumentNullException(nameof(document));
            if (root == null)
                throw new ArgumentNullException(nameof(root));
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));

            ParsedProject project = document.Project;
            if (project.Shafts.HasExtensionShafts)
            {
                if (project.Shafts.CurrentAllIndex < -1
                    || project.Shafts.CurrentAllIndex >= project.Shafts.AllTokens.Count)
                    throw new InvalidDataException("Shafts.CurrentAllIndex 超出 All 列表范围。");
                if (project.Shafts.ShaftIdCounter < 0)
                    throw new InvalidDataException("Shafts.ShaftIdCounter 不能为负数。");
            }

            // Resolve fresh fixed pages and validate every descriptor before mutation.
            Dictionary<string, CTANBasicContentPageObj> fixedPages = EnumerateFixedPages(root)
                .ToDictionary(p => p.Path, p => p.Page, StringComparer.Ordinal);

            ValidateAgainstFreshRoot(project, fixedPages);

            StagedShaftState stagedShafts = BuildStagedShaftState(project.Shafts, null);
            ValidateCanvasLinks(project, stagedShafts);

            // Capture fresh defaults before any mutation; canonical fallback uses these.
            Dictionary<string, Dictionary<string, double>> freshDefaults = CaptureFreshDefaults(root);
            ValidateCanonicalKeysPresent(freshDefaults);

            // Prepare dynamic page instances after validation, still before mutating root.
            Dictionary<string, CTANBasicContentPageObj> allPathPages = new Dictionary<string, CTANBasicContentPageObj>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, CTANBasicContentPageObj> pair in fixedPages)
                allPathPages[pair.Key] = pair.Value;

            Dictionary<string, CTANBasicContentPageObj> createdDynamicPages = new Dictionary<string, CTANBasicContentPageObj>(StringComparer.Ordinal);
            foreach (string listKey in sDynamicListKeys)
            {
                List<string> listPaths = project.DynamicLists[listKey];
                foreach (string path in listPaths)
                {
                    ProjectPageDescriptor desc = project.KnownPages[path];
                    CTANBasicContentPageObj page = CreateDynamicPage(listKey, desc, root);
                    SetPageIdentity(page, desc, isRoot: false);
                    if (string.Equals(listKey, MainBearingsList, StringComparison.Ordinal)
                        && page is CTANBearing mainBearingSide)
                    {
                        ApplyMainBearingIdentity(mainBearingSide, desc, root);
                    }
                    RegisterNewDynamicPage(page, registry);
                    createdDynamicPages[path] = page;
                    allPathPages[path] = page;
                }
            }

            // Restore shaft state via the narrow partial API.
            CTANGirderPage designPage = root.mCrankShaftSystem.mCrankShaft.mShaftDesignPage
                ?? throw new InvalidOperationException("fresh root 缺少曲轴设计页面。");
            designPage.RestoreProjectShaftState(new CTANGirderPage.ProjectShaftState
            {
                CurrentShaft = stagedShafts.CurrentShaft,
                AllShafts = new List<Shaft>(stagedShafts.AllShafts),
                ShaftIdCounter = stagedShafts.ShaftIdCounter,
                CurrentAllIndex = stagedShafts.CurrentAllIndex
            });

            // Apply aliases (data dictionary / input page grid ownership).
            foreach (ProjectPageDescriptor desc in project.KnownPages.Values)
            {
                if (desc.AliasPath == null && desc.InputGridAliasPath == null)
                    continue;
                CTANBasicContentPageObj page = allPathPages[desc.Path];
                if (desc.AliasPath != null)
                {
                    if (!allPathPages.TryGetValue(desc.AliasPath, out CTANBasicContentPageObj? target) || target == null)
                        throw new InvalidDataException($"页面 {desc.Path} 的别名目标 {desc.AliasPath} 无法解析。");
                    page.mDataStorageDict = target.mDataStorageDict;
                }
                if (desc.InputGridAliasPath != null)
                {
                    if (!allPathPages.TryGetValue(desc.InputGridAliasPath, out CTANBasicContentPageObj? targetGrid) || targetGrid == null)
                        throw new InvalidDataException($"页面 {desc.Path} 的输入网格别名目标 {desc.InputGridAliasPath} 无法解析。");
                    page.mInputPageGrid = targetGrid.mInputPageGrid;
                }
            }

            // Replace dynamic lists on root, preserving exact order.
            List<CTANBearing> crankBearings = project.DynamicLists[CrankBearingsList]
                .Select(p => (CTANBearing)createdDynamicPages[p]).ToList();
            List<CTANCycloidPinion> crankCycloids = project.DynamicLists[CrankCycloidPinionsList]
                .Select(p => (CTANCycloidPinion)createdDynamicPages[p]).ToList();
            List<CTANSlewingBearing> crankSlewing = project.DynamicLists[CrankCycloidSlewingList]
                .Select(p => (CTANSlewingBearing)createdDynamicPages[p]).ToList();
            List<CTANInvGear> crankGears = project.DynamicLists[CrankGearsList]
                .Select(p => (CTANInvGear)createdDynamicPages[p]).ToList();
            List<CTANBearing> mainBearings = project.DynamicLists[MainBearingsList]
                .Select(p => (CTANBearing)createdDynamicPages[p]).ToList();

            root.mCrankShaftSystem.mBearingList.Clear();
            root.mCrankShaftSystem.mBearingList.AddRange(crankBearings);
            root.mCrankShaftSystem.mCrankShaftSystemCycloidPinionList.Clear();
            root.mCrankShaftSystem.mCrankShaftSystemCycloidPinionList.AddRange(crankCycloids);
            root.mCrankShaftSystem.mCrankShaftSystemSlewingBearingList.Clear();
            root.mCrankShaftSystem.mCrankShaftSystemSlewingBearingList.AddRange(crankSlewing);
            root.mCrankShaftSystem.mCrankShaftSystemGearList.Clear();
            root.mCrankShaftSystem.mCrankShaftSystemGearList.AddRange(crankGears);
            root.mCrankShaftSystem.mBearingCount = root.mCrankShaftSystem.mBearingList.Count;
            root.mCrankShaftSystem.mComponentList.Clear();

            root.mMainBearing.mBearingList.Clear();
            root.mMainBearing.mBearingList.AddRange(mainBearings);
            root.mMainBearing.mBearingCount = root.mMainBearing.mBearingList.Count;

            // Clear our managed model bindings before writing values. This avoids stale
            // target-side writes fighting canonical sources during injection; output
            // DataRow bindings are not CTANDouble-sourced and are left intact.
            ClearManagedModelBindings(root);

            // Apply dictionary values.
            HashSet<string> aliasPaths = new HashSet<string>(
                project.KnownPages.Values.Where(p => p.AliasPath != null).Select(p => p.Path),
                StringComparer.Ordinal);

            foreach (string path in EnumerateKnownPageOrder(project))
            {
                if (aliasPaths.Contains(path))
                    continue;
                ProjectPageDescriptor desc = project.KnownPages[path];
                CTANBasicContentPageObj page = allPathPages[path];
                ApplyPageValues(page.mDataStorageDict, desc.Values, overwriteExisting: true, path);
            }
            foreach (string path in EnumerateKnownPageOrder(project))
            {
                if (!aliasPaths.Contains(path))
                    continue;
                ProjectPageDescriptor desc = project.KnownPages[path];
                CTANBasicContentPageObj page = allPathPages[path];
                // Alias pages share canonical dictionary; never let stale alias copy
                // override canonical values. Preserve any unknown-only keys.
                ApplyPageValues(page.mDataStorageDict, desc.Values, overwriteExisting: false, path);
            }

            // Restore all shared relationships and verify them.
            RestoreSharedBindings(root, project, freshDefaults);
            VerifySharedBindings(root);

            // Rebuild dynamic tree structure according to captured parent/index.
            RestoreTreeStructure(project, fixedPages, allPathPages, root);

            // Restore CanvasGraphic associations using stored shaft/component indices.
            foreach (KeyValuePair<string, CTANBasicContentPageObj> pair in allPathPages)
                ClearCanvasGraphic(pair.Value);
            foreach (ProjectCanvasLink link in project.CanvasLinks)
            {
                if (!allPathPages.TryGetValue(link.PagePath, out CTANBasicContentPageObj? page) || page == null)
                    throw new InvalidDataException($"CanvasLink 页面不存在：{link.PagePath}");
                Shaft shaft = ResolveShaftReference(stagedShafts, link.ShaftRef);
                object component = ResolveShaftComponent(shaft, link.ComponentKind, link.ComponentIndex, link.PagePath);
                SetCanvasGraphic(page, component, link.PagePath);
            }

            // 恢复曲轴端支承的可选元数据；已装配或固定主模型页面不得按备用排除。
            foreach (KeyValuePair<string, CTANBasicContentPageObj> pair in allPathPages)
            {
                if (pair.Value is not CTANBearing bearing)
                    continue;
                if (!TryParseIndexedPath(pair.Key, CrankBearingsList, out _))
                    continue;
                if (!project.KnownPages.TryGetValue(pair.Key, out ProjectPageDescriptor? desc))
                    continue;
                bearing.ShaftEndRole = desc.ShaftEndRole;
                bool hasGraphic = bearing.CanvasGraphic != null;
                bool fixedMainPage = ShaftAssemblyLinks.IsFixedMainModelPage(bearing, root);
                bearing.IsShaftReserve = desc.IsShaftReserve && !hasGraphic && !fixedMainPage;
            }

            // Main-bearing / crank counts and registry consistency.
            root.mCrankShaftSystem.mBearingCount = root.mCrankShaftSystem.mBearingList.Count;
            root.mMainBearing.mBearingCount = root.mMainBearing.mBearingList.Count;
            SynchronizeRegistry(root, fixedPages, createdDynamicPages, registry);
            RestoreComponentList(root, project, allPathPages);
            ShaftAssemblyLinks.SynchronizeAssemblyGraphics(root);
        }

        public static string WithName(string json, string name)
        {
            if (json == null)
                throw new ArgumentNullException(nameof(json));
            string normalizedName = NormalizeName(name, null);
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("工程名称不能为空。", nameof(name));

            ShellProjectDocument doc = Parse(json, normalizedName);
            JObject root = (JObject)doc.RootObject.DeepClone();
            if (root["RVStudioProject"] is JObject ext)
            {
                ext["Version"] = new JValue(CurrentVersion);
                ext["Name"] = new JValue(normalizedName);
            }
            else
            {
                root["RVStudioProject"] = new JObject
                {
                    ["Version"] = new JValue(CurrentVersion),
                    ["Format"] = new JValue(ProjectFormat),
                    ["Source"] = new JValue(ProjectSource),
                    ["Name"] = new JValue(normalizedName)
                };
            }
            return root.ToString(Formatting.Indented);
        }

        // ---------------------------------------------------------------------
        // Capture
        // ---------------------------------------------------------------------

        private static List<CapturedPage> CapturePages(
            CTANRVSet root,
            out Dictionary<string, List<string>> dynamicLists,
            out List<ProjectCanvasLink> canvasLinks,
            out StagedShaftState shaftState)
        {
            List<(string Path, CTANBasicContentPageObj Page)> fixedPages = EnumerateFixedPages(root).ToList();
            List<CapturedPage> captured = new List<CapturedPage>();
            Dictionary<CTANBasicContentPageObj, string> pageToPath = new Dictionary<CTANBasicContentPageObj, string>(ReferenceEqualityComparer.Instance);

            foreach ((string path, CTANBasicContentPageObj page) in fixedPages)
            {
                if (page == null)
                    throw new NotSupportedException($"固定页面 {path} 为空，无法捕获。");
                if (pageToPath.TryGetValue(page, out string? existingPath))
                    throw new NotSupportedException($"页面对象在 {existingPath} 与 {path} 重复出现，无法保存唯一结构。");
                pageToPath[page] = path;
                captured.Add(CreateCapturedPage(path, page, isDynamic: false));
            }

            dynamicLists = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string listKey in sDynamicListKeys)
                dynamicLists[listKey] = new List<string>();

            AddCapturedDynamicList(
                CrankBearingsList,
                root.mCrankShaftSystem.mBearingList,
                page => page,
                "crankShaftSystem.bearings",
                captured,
                pageToPath,
                dynamicLists);
            AddCapturedDynamicList(
                CrankCycloidPinionsList,
                root.mCrankShaftSystem.mCrankShaftSystemCycloidPinionList,
                page => page,
                "crankShaftSystem.cycloidPinions",
                captured,
                pageToPath,
                dynamicLists);
            AddCapturedDynamicList(
                CrankCycloidSlewingList,
                root.mCrankShaftSystem.mCrankShaftSystemSlewingBearingList,
                page => page,
                "crankShaftSystem.cycloidSlewingBearings",
                captured,
                pageToPath,
                dynamicLists);
            AddCapturedDynamicList(
                CrankGearsList,
                root.mCrankShaftSystem.mCrankShaftSystemGearList,
                page => page,
                "crankShaftSystem.gears",
                captured,
                pageToPath,
                dynamicLists);
            AddCapturedDynamicList(
                MainBearingsList,
                root.mMainBearing.mBearingList,
                page => page,
                "mainBearing.bearings",
                captured,
                pageToPath,
                dynamicLists);

            foreach (string mainPath in dynamicLists[MainBearingsList])
            {
                CapturedPage? mainCaptured = captured.FirstOrDefault(p =>
                    string.Equals(p.Path, mainPath, StringComparison.Ordinal));
                if (mainCaptured != null)
                    NormalizeCapturedMainBearing(root, mainCaptured);
            }

            // Capture tree parent/index for every page in root subtree; reject unknown tree nodes.
            Dictionary<CTANBasicContentPageObj, (string? ParentPath, int Index)> treeMap =
                new Dictionary<CTANBasicContentPageObj, (string?, int)>(ReferenceEqualityComparer.Instance);
            CaptureTree(root.mTreeViewItem, null, -1, pageToPath, treeMap);
            foreach (CapturedPage page in captured)
            {
                if (treeMap.TryGetValue(page.Page, out (string? ParentPath, int Index) treeInfo))
                {
                    page.TreeParentPath = treeInfo.ParentPath;
                    page.TreeIndex = treeInfo.Index;
                }
                else
                {
                    page.TreeParentPath = null;
                    page.TreeIndex = -1;
                }
            }

            // Detect shared dictionary/input-grid ownership (aliases).
            Dictionary<CTANDict, string> dictOwners = new Dictionary<CTANDict, string>(ReferenceEqualityComparer.Instance);
            Dictionary<CTANGrid, string> gridOwners = new Dictionary<CTANGrid, string>(ReferenceEqualityComparer.Instance);
            foreach (CapturedPage page in captured)
            {
                if (page.Page.mDataStorageDict == null)
                    throw new NotSupportedException($"页面 {page.Path} 的 mDataStorageDict 为空，无法捕获。");
                if (dictOwners.TryGetValue(page.Page.mDataStorageDict, out string? dictOwner))
                    page.AliasPath = dictOwner;
                else
                    dictOwners[page.Page.mDataStorageDict] = page.Path;

                if (page.Page.mInputPageGrid != null)
                {
                    if (gridOwners.TryGetValue(page.Page.mInputPageGrid, out string? gridOwner))
                        page.InputGridAliasPath = gridOwner;
                    else
                        gridOwners[page.Page.mInputPageGrid] = page.Path;
                }
            }

            // Capture values (read only).
            foreach (CapturedPage page in captured)
            {
                page.Values = CaptureDictValues(page.Page.mDataStorageDict, page.Path);
            }

            shaftState = CaptureShaftState(root);
            canvasLinks = CaptureCanvasLinks(captured, pageToPath, shaftState);
            return captured;
        }

        private static CapturedPage CreateCapturedPage(string path, CTANBasicContentPageObj page, bool isDynamic)
        {
            CapturedPage captured = new CapturedPage
            {
                Path = path,
                Page = page,
                IsDynamic = isDynamic,
                DataKey = page.GetDataKey(),
                Header = page.mTreeViewItem?.Header?.ToString(),
                TreeNodeName = page.mTreeViewItem?.Name,
                ExplicitDataKey = page.mDataKey
            };
            if (page is CTANBearing bearing
                && (bearing.MainBearingSide == CTANBearing.MainBearingSideLeft
                    || bearing.MainBearingSide == CTANBearing.MainBearingSideRight))
            {
                captured.MainBearingSide = bearing.MainBearingSide;
            }
            return captured;
        }

        private static bool IsMainBearingCapturedPath(string path)
        {
            return TryParseIndexedPath(path, MainBearingsList, out _);
        }

        private static string? ResolveCapturedLegacyPageName(CapturedPage capturedPage)
        {
            string? legacyName = capturedPage.DataKey;
            if (string.IsNullOrWhiteSpace(legacyName))
                legacyName = capturedPage.Header;
            if (string.IsNullOrWhiteSpace(legacyName))
            {
                if (capturedPage.Values.Count == 0)
                    return null;
                throw new InvalidOperationException($"页面 {capturedPage.Path} 没有可用的保存名称，无法生成旧 PageDictData 兼容视图。");
            }
            return legacyName;
        }

        private static void MergeCapturedLegacyPageValues(JObject legacyPages, string legacyName, JObject values)
        {
            JObject target = legacyPages[legacyName] is JObject existingTarget
                ? (JObject)existingTarget.DeepClone()
                : new JObject();
            foreach (JProperty valueProperty in values.Properties())
                target[valueProperty.Name] = valueProperty.Value.DeepClone();
            legacyPages[legacyName] = target;
        }

        private static bool IsReservedNonMainLegacyPageName(string name)
        {
            switch (name)
            {
                case "减速器":
                case "渐开线齿轮副":
                case "太阳轮":
                case "行星轮":
                case "太阳轮载荷":
                case "摆线针轮副":
                case "针轮":
                case "摆线轮0":
                case "摆线轮1":
                case "摆线轮0轴承":
                case "摆线轮1轴承":
                case "曲轴系":
                case "曲轴":
                case "主轴":
                case "减速器齿轮推荐输入参数":
                case "减速器轴推荐输入参数":
                case "左侧圆锥滚子轴承":
                case "右侧圆锥滚子轴承":
                case "左侧摆线轮":
                case "右侧摆线轮":
                case "左侧摆线轮滚针轴承":
                case "右侧摆线轮滚针轴承":
                case "曲轴行星轮":
                case "曲轴太阳轮":
                    return true;
                default:
                    return false;
            }
        }

        private static string ResolveMainBearingLegacyPageName(
            CapturedPage capturedPage,
            string candidate,
            HashSet<string> nonMainLegacyNames)
        {
            int side = capturedPage.MainBearingSide;
            string baseName;
            if (side == CTANBearing.MainBearingSideLeft)
            {
                baseName = CTANMainBearing.GetMainBearingSideDataKey(true);
            }
            else if (side == CTANBearing.MainBearingSideRight)
            {
                baseName = CTANMainBearing.GetMainBearingSideDataKey(false);
            }
            else
            {
                string raw = string.IsNullOrWhiteSpace(candidate) ? "主轴承附件" : candidate.Trim();
                if (CTANMainBearing.IsMainBearingDedicatedDataKey(raw)
                    && !nonMainLegacyNames.Contains(raw)
                    && !IsReservedNonMainLegacyPageName(raw))
                {
                    baseName = raw;
                }
                else
                {
                    baseName = "主轴承_" + raw;
                }
            }

            if (nonMainLegacyNames.Contains(baseName)
                || (side == CTANBearing.MainBearingSideUnspecified
                    && IsReservedNonMainLegacyPageName(baseName)))
            {
                string prefixed = baseName.StartsWith("主轴承_", StringComparison.Ordinal)
                    ? baseName
                    : "主轴承_" + baseName;
                string uniqueName = prefixed;
                if (nonMainLegacyNames.Contains(uniqueName) || IsReservedNonMainLegacyPageName(uniqueName))
                {
                    int suffix = 2;
                    do
                    {
                        uniqueName = prefixed + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                        suffix++;
                    }
                    while (nonMainLegacyNames.Contains(uniqueName) || IsReservedNonMainLegacyPageName(uniqueName));
                }
                baseName = uniqueName;
            }
            return baseName;
        }

        private static void NormalizeCapturedMainBearing(CTANRVSet root, CapturedPage capturedPage)
        {
            if (capturedPage.Page is not CTANBearing bearing)
                return;
            int side = CTANMainBearing.ResolveMainBearingSideIdentity(bearing);
            if (side != CTANBearing.MainBearingSideLeft && side != CTANBearing.MainBearingSideRight)
            {
                capturedPage.MainBearingSide = CTANBearing.MainBearingSideUnspecified;
                return;
            }
            bool left = side == CTANBearing.MainBearingSideLeft;
            int typeCode = ResolveMainBearingSideTypeCode(bearing, root);
            string roleName = CTANMainBearing.GetMainBearingSideRoleName(left, typeCode);
            string dataKey = CTANMainBearing.GetMainBearingSideDataKey(left);
            capturedPage.MainBearingSide = side;
            capturedPage.TreeNodeName = roleName;
            capturedPage.DataKey = dataKey;
            capturedPage.ExplicitDataKey = dataKey;
            if (string.IsNullOrWhiteSpace(capturedPage.Header))
                capturedPage.Header = CTANMainBearing.GetMainBearingSideDisplayName(left);
        }

        private static int ResolveRootMainBearingTypeCode(CTANRVSet? root)
        {
            double raw = 0d;
            if (root?.mMainBearing?.mDataStorageDict != null
                && root.mMainBearing.mDataStorageDict.TryGetValue("主轴承类型", out CTANDouble? entry)
                && entry != null)
            {
                raw = entry.Value;
            }
            return raw == 1d || raw == CTANBearing.AngularContactBallBearing
                ? CTANBearing.AngularContactBallBearing
                : CTANBearing.TaperedRollerBearing;
        }

        private static int ResolveMainBearingSideTypeCode(CTANBearing bearing, CTANRVSet? root)
        {
            if (bearing?.mDataStorageDict != null
                && bearing.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? entry)
                && entry != null)
            {
                double raw = entry.Value;
                if (raw == CTANBearing.AngularContactBallBearing)
                    return CTANBearing.AngularContactBallBearing;
                if (raw == CTANBearing.TaperedRollerBearing)
                    return CTANBearing.TaperedRollerBearing;
            }
            return ResolveRootMainBearingTypeCode(root);
        }

        private static int ResolveMainBearingSideTypeCode(ProjectPageDescriptor desc, CTANRVSet? root)
        {
            if (desc != null)
            {
                if (desc.Values.TryGetValue("轴承类型", out JToken? token)
                    && token != null
                    && (token.Type == JTokenType.Integer || token.Type == JTokenType.Float || token.Type == JTokenType.String))
                {
                    try
                    {
                        double raw = ReadDoubleToken(token, "主轴承 轴承类型");
                        if (!double.IsNaN(raw) && !double.IsInfinity(raw)
                            && raw == Math.Truncate(raw)
                            && raw >= int.MinValue && raw <= int.MaxValue)
                        {
                            int parsed = (int)raw;
                            if (parsed == CTANBearing.TaperedRollerBearing
                                || parsed == CTANBearing.AngularContactBallBearing)
                            {
                                return parsed;
                            }
                        }
                    }
                    catch (InvalidDataException)
                    {
                    }
                }
                foreach (string? candidate in new[] { desc.TreeNodeName, desc.DataKey, desc.Header })
                {
                    if (string.Equals(candidate, BearingMenuHelper.LeftAngularContactRoleName, StringComparison.Ordinal)
                        || string.Equals(candidate, BearingMenuHelper.RightAngularContactRoleName, StringComparison.Ordinal))
                    {
                        return CTANBearing.AngularContactBallBearing;
                    }
                    if (string.Equals(candidate, BearingMenuHelper.LeftTaperedRoleName, StringComparison.Ordinal)
                        || string.Equals(candidate, BearingMenuHelper.RightTaperedRoleName, StringComparison.Ordinal))
                    {
                        return CTANBearing.TaperedRollerBearing;
                    }
                }
            }
            return ResolveRootMainBearingTypeCode(root);
        }

        private static int InferMainBearingSideFromDescriptor(ProjectPageDescriptor desc)
        {
            if (desc == null)
                return CTANBearing.MainBearingSideUnspecified;
            string?[] candidates =
            {
                desc.TreeNodeName,
                desc.ExplicitDataKey,
                desc.DataKey,
                desc.Header
            };
            foreach (string? candidate in candidates)
            {
                if (CTANMainBearing.TryGetMainBearingSideFromText(candidate, out bool left))
                    return left ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight;
            }
            return CTANBearing.MainBearingSideUnspecified;
        }

        private static void ApplyMainBearingIdentity(CTANBearing bearing, ProjectPageDescriptor desc, CTANRVSet root)
        {
            if (bearing == null || desc == null)
                return;
            int side = desc.MainBearingSide;
            if (side != CTANBearing.MainBearingSideLeft && side != CTANBearing.MainBearingSideRight)
            {
                side = InferMainBearingSideFromDescriptor(desc);
                desc.MainBearingSide = side;
            }
            int typeCode = ResolveMainBearingSideTypeCode(desc, root);
            if (side != CTANBearing.MainBearingSideLeft && side != CTANBearing.MainBearingSideRight)
            {
                bearing.MainBearingSide = CTANBearing.MainBearingSideUnspecified;
                return;
            }
            bool left = side == CTANBearing.MainBearingSideLeft;
            bearing.MainBearingSide = side;
            if (bearing.mTreeViewItem != null)
            {
                bearing.mTreeViewItem.Name = CTANMainBearing.GetMainBearingSideRoleName(left, typeCode);
                if (string.IsNullOrWhiteSpace(desc.Header))
                    bearing.mTreeViewItem.Header = CTANMainBearing.GetMainBearingSideDisplayName(left);
            }
            bearing.mDataKey = CTANMainBearing.GetMainBearingSideDataKey(left);
            if (!desc.Values.ContainsKey("轴承类型")
                && bearing.mDataStorageDict != null
                && bearing.mDataStorageDict.TryGetValue("轴承类型", out CTANDouble? typeEntry)
                && typeEntry != null)
            {
                typeEntry.Value = typeCode;
            }
        }

        private static void AddCapturedDynamicList<T>(
            string listKey,
            IEnumerable<T>? list,
            Func<T, CTANBasicContentPageObj> cast,
            string pathPrefix,
            List<CapturedPage> captured,
            Dictionary<CTANBasicContentPageObj, string> pageToPath,
            Dictionary<string, List<string>> dynamicLists)
        {
            if (list == null)
                throw new NotSupportedException($"动态列表 {listKey} 为空，无法捕获。");

            int index = 0;
            foreach (T item in list)
            {
                if (item == null)
                    throw new NotSupportedException($"动态列表 {listKey}[{index}] 为空，无法捕获。");
                CTANBasicContentPageObj page = cast(item);
                string path = $"{pathPrefix}[{index}]";
                if (pageToPath.TryGetValue(page, out string? existingPath))
                    throw new NotSupportedException($"动态页面在 {existingPath} 与 {path} 重复出现，无法保存唯一结构。");
                pageToPath[page] = path;
                captured.Add(CreateCapturedPage(path, page, isDynamic: true));
                dynamicLists[listKey].Add(path);
                index++;
            }
        }

        private static void CaptureTree(
            TreeViewItem item,
            string? parentPath,
            int indexInParent,
            Dictionary<CTANBasicContentPageObj, string> pageToPath,
            Dictionary<CTANBasicContentPageObj, (string? ParentPath, int Index)> treeMap)
        {
            if (item == null)
                return;
            if (item.DataContext is not CTANBasicContentPageObj page)
                throw new NotSupportedException($"树节点 '{item.Header}' 没有页面对象上下文，无法保存树结构。");
            if (!pageToPath.TryGetValue(page, out string? path))
                throw new NotSupportedException($"树节点 '{item.Header}' 指向未捕获页面，无法保存树结构。");
            if (treeMap.ContainsKey(page))
                throw new NotSupportedException($"页面 {path} 在树中出现多次，无法保存树结构。");

            treeMap[page] = (parentPath, indexInParent);
            for (int i = 0; i < item.Items.Count; i++)
            {
                if (item.Items[i] is TreeViewItem child)
                {
                    CaptureTree(child, path, i, pageToPath, treeMap);
                }
                else
                {
                    throw new NotSupportedException($"树节点 {path} 的第 {i} 个子项不是 TreeViewItem，无法保存树结构。");
                }
            }
        }

        private static JObject CaptureDictValues(CTANDict dict, string path)
        {
            JObject values = new JObject();
            foreach (KeyValuePair<string, CTANDouble> pair in dict)
            {
                if (pair.Value == null)
                    throw new InvalidOperationException($"页面 {path} 的参数 {pair.Key} 尚未初始化，无法捕获。");
                values[pair.Key] = new JValue(pair.Value.Value);
            }
            return values;
        }

        private static StagedShaftState CaptureShaftState(CTANRVSet root)
        {
            CTANGirderPage designPage = root.mCrankShaftSystem.mCrankShaft.mShaftDesignPage
                ?? throw new NotSupportedException("页面 crankShaftSystem.crankShaft 缺少轴设计页面，无法捕获轴集。");
            CTANGirderPage.ProjectShaftState state = designPage.CaptureProjectShaftState();
            StagedShaftState staged = new StagedShaftState
            {
                CurrentShaft = state.CurrentShaft,
                AllShafts = new List<Shaft>(state.AllShafts),
                ShaftIdCounter = state.ShaftIdCounter,
                CurrentAllIndex = state.CurrentAllIndex
            };
            for (int i = 0; i < staged.AllShafts.Count; i++)
            {
                if (staged.AllShafts[i] == null)
                    throw new NotSupportedException($"allShafts[{i}] 为空，无法捕获轴集。");
            }
            return staged;
        }

        private static JToken CaptureShaftToken(Shaft shaft)
        {
            if (shaft == null)
                throw new NotSupportedException("Shaft 为空，无法捕获轴数据。");
            JsonSerializer serializer = JsonSerializer.Create(sShaftWriteSettings);
            JToken token = JToken.FromObject(shaft, serializer);
            StripRuntimeFields(token);
            return token;
        }

        private static List<ProjectCanvasLink> CaptureCanvasLinks(
            List<CapturedPage> captured,
            Dictionary<CTANBasicContentPageObj, string> pageToPath,
            StagedShaftState shaftState)
        {
            List<ProjectCanvasLink> links = new List<ProjectCanvasLink>();
            foreach (CapturedPage capturedPage in captured)
            {
                object? graphic = GetCanvasGraphic(capturedPage.Page);
                if (graphic == null)
                    continue;

                if (!TryFindShaftComponent(shaftState, graphic, out string shaftRef, out string kind, out int componentIndex))
                {
                    throw new NotSupportedException(
                        $"页面 {capturedPage.Path} 的 CanvasGraphic 未关联到任何已捕获 Shaft 组件，无法保存该关联。");
                }

                links.Add(new ProjectCanvasLink
                {
                    PagePath = capturedPage.Path,
                    ShaftRef = shaftRef,
                    ComponentKind = kind,
                    ComponentIndex = componentIndex
                });
            }
            return links;
        }

        private static object? GetCanvasGraphic(CTANBasicContentPageObj page)
        {
            if (page is CTANBearing bearing)
                return bearing.CanvasGraphic;
            if (page is CTANInvGear gear)
                return gear.CanvasGraphic;
            if (page is CTANCycloidPinion pinion)
                return pinion.CanvasGraphic;
            return null;
        }

        private static void ClearCanvasGraphic(CTANBasicContentPageObj page)
        {
            if (page is CTANBearing bearing)
            {
                bearing.CanvasGraphic = null!;
            }
            else if (page is CTANInvGear gear)
            {
                gear.CanvasGraphic = null!;
            }
            else if (page is CTANCycloidPinion pinion)
            {
                pinion.CanvasGraphic = null!;
            }
        }

        private static void SetCanvasGraphic(CTANBasicContentPageObj page, object component, string pagePath)
        {
            if (page is CTANBearing bearing)
            {
                if (component is not DrawBearing drawBearing)
                    throw new InvalidDataException($"页面 {pagePath} 的 CanvasGraphic 组件类型不匹配，期望 DrawBearing。");
                bearing.CanvasGraphic = drawBearing;
            }
            else if (page is CTANInvGear gear)
            {
                if (component is not DrawGear drawGear)
                    throw new InvalidDataException($"页面 {pagePath} 的 CanvasGraphic 组件类型不匹配，期望 DrawGear。");
                gear.CanvasGraphic = drawGear;
            }
            else if (page is CTANCycloidPinion pinion)
            {
                if (component is not DrawCycloidWheel drawCycloidWheel)
                    throw new InvalidDataException($"页面 {pagePath} 的 CanvasGraphic 组件类型不匹配，期望 DrawCycloidWheel。");
                pinion.CanvasGraphic = drawCycloidWheel;
            }
            else
            {
                throw new NotSupportedException($"页面 {pagePath} 不支持 CanvasGraphic 关联。");
            }
        }

        private static bool TryFindShaftComponent(
            StagedShaftState shafts,
            object graphic,
            out string shaftRef,
            out string componentKind,
            out int componentIndex)
        {
            if (shafts.CurrentShaft != null && TryFindComponentInShaft(shafts.CurrentShaft, graphic, out componentKind, out componentIndex))
            {
                shaftRef = "current";
                return true;
            }

            for (int i = 0; i < shafts.AllShafts.Count; i++)
            {
                if (TryFindComponentInShaft(shafts.AllShafts[i], graphic, out componentKind, out componentIndex))
                {
                    shaftRef = "all[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                    return true;
                }
            }

            shaftRef = "current";
            componentKind = string.Empty;
            componentIndex = -1;
            return false;
        }

        private static bool TryFindComponentInShaft(
            Shaft shaft,
            object graphic,
            out string componentKind,
            out int componentIndex)
        {
            if (graphic is DrawBearing drawBearing)
            {
                for (int i = 0; i < shaft.Bearings.Count; i++)
                {
                    if (ReferenceEquals(shaft.Bearings[i], drawBearing))
                    {
                        componentKind = "Bearing";
                        componentIndex = i;
                        return true;
                    }
                }
            }
            else if (graphic is DrawGear drawGear)
            {
                for (int i = 0; i < shaft.Gears.Count; i++)
                {
                    if (ReferenceEquals(shaft.Gears[i], drawGear))
                    {
                        componentKind = "Gear";
                        componentIndex = i;
                        return true;
                    }
                }
            }
            else if (graphic is DrawCycloidWheel drawCycloidWheel)
            {
                for (int i = 0; i < shaft.CycloidWheels.Count; i++)
                {
                    if (ReferenceEquals(shaft.CycloidWheels[i], drawCycloidWheel))
                    {
                        componentKind = "CycloidWheel";
                        componentIndex = i;
                        return true;
                    }
                }
            }

            componentKind = string.Empty;
            componentIndex = -1;
            return false;
        }

        // ---------------------------------------------------------------------
        // Parse
        // ---------------------------------------------------------------------

        private static void RejectWebProjectFormat(JObject root)
        {
            if (root.TryGetValue("format", out JToken? formatToken) && formatToken.Type == JTokenType.String)
            {
                string format = formatToken.Value<string>() ?? string.Empty;
                if (format.StartsWith("rv-studio", StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("网页工程 JSON（rv-studio）不是 WPF 工程格式，不能作为 Shell 工程文档导入或冒充兼容。");
            }

            if (root["projects"] is JArray
                && (root["activeId"] != null || root["revision"] != null || root["format"] != null))
            {
                throw new NotSupportedException("网页工程库 JSON（rv-studio-project-library）不是 WPF 工程格式，不能导入或冒充兼容。");
            }

            bool hasWpfMarker = root.ContainsKey("ShaftData")
                || root.ContainsKey("PageDictData")
                || root.ContainsKey("RVStudioProject");
            if (!hasWpfMarker)
            {
                bool looksLikeWebProject = root["values"] is JObject
                    && (root["name"] != null || root["node"] != null || root["updated"] != null || root["state"] != null);
                if (looksLikeWebProject)
                    throw new NotSupportedException("网页工程 JSON（name/values/state）不是 WPF 工程格式，不能导入或冒充兼容。");
            }
        }

        private static JObject ParseLegacyPageDict(JObject root, List<string> warnings)
        {
            if (!root.TryGetValue("PageDictData", out JToken? token) || token.Type == JTokenType.Null)
                return new JObject();
            if (token is not JObject pageDictData)
                throw new InvalidDataException("PageDictData 必须是对象。");

            foreach (JProperty pageProp in pageDictData.Properties())
            {
                if (pageProp.Value is not JObject values)
                    throw new InvalidDataException($"PageDictData['{pageProp.Name}'] 必须是参数对象。");
                ValidateValuesObject(values, $"PageDictData['{pageProp.Name}']");
            }
            return pageDictData;
        }

        private static void ParseExtensionPages(JObject ext, ParsedProject project, List<string> warnings)
        {
            if (!ext.TryGetValue("Pages", out JToken? pagesToken) || pagesToken.Type == JTokenType.Null)
                return;
            if (pagesToken is not JObject pagesObject)
                throw new InvalidDataException("RVStudioProject.Pages 必须是对象。");

            foreach (JProperty pageProp in pagesObject.Properties())
            {
                string path = pageProp.Name;
                if (string.IsNullOrWhiteSpace(path))
                    throw new InvalidDataException("RVStudioProject.Pages 不能包含空路径。");
                if (pageProp.Value is not JObject descriptorObject)
                    throw new InvalidDataException($"RVStudioProject.Pages['{path}'] 必须是对象。");

                if (!TryClassifyKnownPagePath(path, out bool isDynamic))
                {
                    AddWarning(warnings, $"未知页面 '{path}' 已保留在原始 JSON 中，但当前版本不会应用到模型。");
                    continue;
                }

                if (!descriptorObject.TryGetValue("PageType", out JToken? typeToken) || typeToken.Type != JTokenType.String)
                    throw new InvalidDataException($"RVStudioProject.Pages['{path}'].PageType 必须是字符串。");
                string pageType = typeToken.Value<string>() ?? string.Empty;
                Type expectedType = ExpectedTypeForKnownPath(path);
                if (!PageTypeMatches(pageType, expectedType))
                    throw new InvalidDataException($"页面 {path} 的 PageType '{pageType}' 与当前版本期望类型 '{expectedType.FullName}' 不匹配。");

                ProjectPageDescriptor desc = new ProjectPageDescriptor
                {
                    Path = path,
                    PageType = pageType,
                    IsDynamic = isDynamic,
                    DataKey = ReadNullableString(descriptorObject, "DataKey", $"Pages['{path}']"),
                    Header = ReadNullableString(descriptorObject, "Header", $"Pages['{path}']"),
                    TreeNodeName = ReadNullableString(descriptorObject, "Name", $"Pages['{path}']"),
                    ExplicitDataKey = ReadNullableString(descriptorObject, "ExplicitDataKey", $"Pages['{path}']"),
                    AliasPath = ReadNullableString(descriptorObject, "AliasPath", $"Pages['{path}']"),
                    InputGridAliasPath = ReadNullableString(descriptorObject, "InputGridAliasPath", $"Pages['{path}']"),
                    TreeParentPath = ReadNullableString(descriptorObject, "TreeParentPath", $"Pages['{path}']"),
                    TreeIndex = ReadOptionalInt(descriptorObject, "TreeIndex", -1, $"Pages['{path}']")
                };
                if (desc.TreeIndex < -1)
                    throw new InvalidDataException($"Pages['{path}'].TreeIndex 不能小于 -1。");
                if (TryParseIndexedPath(path, CrankBearingsList, out _))
                {
                    desc.ShaftEndRole = ReadOptionalShaftEndRole(descriptorObject, $"Pages['{path}']");
                    desc.IsShaftReserve = ReadOptionalShaftEndReserve(descriptorObject, $"Pages['{path}']");
                }

                if (descriptorObject.TryGetValue("Values", out JToken? valuesToken) && valuesToken.Type != JTokenType.Null)
                {
                    if (valuesToken is not JObject valuesObject)
                        throw new InvalidDataException($"Pages['{path}'].Values 必须是对象。");
                    ValidateValuesObject(valuesObject, $"Pages['{path}'].Values");
                    desc.Values = (JObject)valuesObject.DeepClone();
                }

                if (IsMainBearingCapturedPath(path))
                {
                    if (descriptorObject.TryGetValue("MainBearingSide", out JToken? sideToken)
                        && sideToken.Type != JTokenType.Null)
                    {
                        int side = ReadIntToken(sideToken, $"Pages['{path}'].MainBearingSide");
                        if (side != CTANBearing.MainBearingSideUnspecified
                            && side != CTANBearing.MainBearingSideLeft
                            && side != CTANBearing.MainBearingSideRight)
                        {
                            throw new InvalidDataException(
                                $"Pages['{path}'].MainBearingSide 值 {side} 非法（仅允许 0 未指定、1 左主轴承、2 右主轴承）。");
                        }
                        desc.MainBearingSide = side;
                    }
                    else
                    {
                        desc.MainBearingSide = InferMainBearingSideFromDescriptor(desc);
                    }
                }

                project.KnownPages[path] = desc;
            }
        }

        private static void ParseExtensionDynamicLists(JObject ext, ParsedProject project, List<string> warnings)
        {
            HashSet<string> dynamicPagePathsInLists = new HashSet<string>(StringComparer.Ordinal);
            if (ext.TryGetValue("DynamicLists", out JToken? listsToken) && listsToken.Type != JTokenType.Null)
            {
                if (listsToken is not JObject listsObject)
                    throw new InvalidDataException("RVStudioProject.DynamicLists 必须是对象。");

                foreach (JProperty listProp in listsObject.Properties())
                {
                    string listKey = listProp.Name;
                    if (!sDynamicListKeys.Contains(listKey, StringComparer.Ordinal))
                    {
                        AddWarning(warnings, $"未知动态列表 '{listKey}' 已保留在原始 JSON 中，但当前版本不会应用到模型。");
                        continue;
                    }
                    if (listProp.Value is not JArray listArray)
                        throw new InvalidDataException($"DynamicLists['{listKey}'] 必须是数组。");

                    List<string> paths = project.DynamicLists[listKey];
                    paths.Clear();
                    for (int i = 0; i < listArray.Count; i++)
                    {
                        if (listArray[i].Type != JTokenType.String)
                            throw new InvalidDataException($"DynamicLists['{listKey}'][{i}] 必须是页面路径字符串。");
                        string path = listArray[i].Value<string>() ?? string.Empty;
                        string expectedPath = $"{listKey}[{i}]";
                        if (!string.Equals(path, expectedPath, StringComparison.Ordinal))
                            throw new InvalidDataException($"DynamicLists['{listKey}'][{i}] 路径应为 '{expectedPath}'，实际为 '{path}'。");
                        if (!project.KnownPages.TryGetValue(path, out ProjectPageDescriptor? desc))
                            throw new InvalidDataException($"动态列表 '{listKey}' 引用了不存在的页面 '{path}'。");
                        if (!desc.IsDynamic)
                            throw new InvalidDataException($"动态列表 '{listKey}' 引用了非动态页面 '{path}'。");
                        if (!dynamicPagePathsInLists.Add(path))
                            throw new InvalidDataException($"动态页面 '{path}' 在动态列表中被重复引用。");

                        Type expectedType = ExpectedTypeForDynamicList(listKey);
                        if (!PageTypeMatches(desc.PageType, expectedType))
                            throw new InvalidDataException($"动态页面 '{path}' 的类型 '{desc.PageType}' 与列表 '{listKey}' 期望类型 '{expectedType.FullName}' 不匹配。");
                        paths.Add(path);
                    }
                }
            }

            // Every known dynamic page descriptor must be listed exactly once.
            foreach (ProjectPageDescriptor desc in project.KnownPages.Values)
            {
                if (desc.IsDynamic && !dynamicPagePathsInLists.Contains(desc.Path))
                    throw new InvalidDataException($"动态页面 '{desc.Path}' 未列入 DynamicLists，无法恢复。");
            }
        }

        private static void ParseExtensionShafts(JObject ext, ProjectShaftDocument shafts, List<string> warnings)
        {
            if (!ext.TryGetValue("Shafts", out JToken? shaftsToken) || shaftsToken.Type == JTokenType.Null)
            {
                shafts.HasExtensionShafts = false;
                return;
            }
            if (shaftsToken is not JObject shaftsObject)
                throw new InvalidDataException("RVStudioProject.Shafts 必须是对象。");

            shafts.HasExtensionShafts = true;
            shafts.ShaftIdCounter = ReadOptionalInt(shaftsObject, "ShaftIdCounter", 0, "Shafts");
            if (shafts.ShaftIdCounter < 0)
                throw new InvalidDataException("Shafts.ShaftIdCounter 不能为负数。");
            shafts.CurrentAllIndex = ReadOptionalInt(shaftsObject, "CurrentAllIndex", -1, "Shafts");
            if (shafts.CurrentAllIndex < -1)
                throw new InvalidDataException("Shafts.CurrentAllIndex 不能小于 -1。");

            shafts.AllTokens.Clear();
            if (shaftsObject.TryGetValue("All", out JToken? allToken) && allToken.Type != JTokenType.Null)
            {
                if (allToken is not JArray allArray)
                    throw new InvalidDataException("Shafts.All 必须是数组。");
                for (int i = 0; i < allArray.Count; i++)
                {
                    JToken item = allArray[i];
                    if (item.Type == JTokenType.Null)
                        throw new InvalidDataException($"Shafts.All[{i}] 不能为 null。");
                    ValidateShaftToken(item, $"Shafts.All[{i}]", warnings);
                    shafts.AllTokens.Add(item.DeepClone());
                }
            }
            if (shafts.CurrentAllIndex >= shafts.AllTokens.Count && shafts.CurrentAllIndex != -1)
                throw new InvalidDataException("Shafts.CurrentAllIndex 超出 All 列表范围。");

            if (shaftsObject.TryGetValue("Current", out JToken? currentToken) && currentToken.Type != JTokenType.Null)
            {
                ValidateShaftToken(currentToken, "Shafts.Current", warnings);
                shafts.CurrentToken = currentToken.DeepClone();
            }
            else
            {
                shafts.CurrentToken = null;
            }

            if (shafts.CurrentAllIndex == -1 && shafts.CurrentToken == null && shafts.AllTokens.Count == 0)
            {
                // Valid empty shaft set.
            }
        }

        private static void ParseExtensionCanvasLinks(JObject ext, ParsedProject project)
        {
            project.CanvasLinks.Clear();
            if (!ext.TryGetValue("CanvasLinks", out JToken? linksToken) || linksToken.Type == JTokenType.Null)
                return;
            if (linksToken is not JArray linksArray)
                throw new InvalidDataException("RVStudioProject.CanvasLinks 必须是数组。");

            HashSet<string> seenPages = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < linksArray.Count; i++)
            {
                if (linksArray[i] is not JObject linkObject)
                    throw new InvalidDataException($"CanvasLinks[{i}] 必须是对象。");
                string pagePath = ReadRequiredString(linkObject, "PagePath", $"CanvasLinks[{i}]");
                string shaftRef = ReadRequiredString(linkObject, "ShaftRef", $"CanvasLinks[{i}]");
                string kind = ReadRequiredString(linkObject, "ComponentKind", $"CanvasLinks[{i}]");
                int index = ReadRequiredInt(linkObject, "ComponentIndex", $"CanvasLinks[{i}]");
                if (index < 0)
                    throw new InvalidDataException($"CanvasLinks[{i}].ComponentIndex 不能为负数。");
                if (kind != "Bearing" && kind != "Gear" && kind != "CycloidWheel")
                    throw new NotSupportedException($"CanvasLinks[{i}] 使用不支持的组件类型 '{kind}'。");
                if (!IsValidShaftRef(shaftRef))
                    throw new InvalidDataException($"CanvasLinks[{i}].ShaftRef '{shaftRef}' 无效。");
                if (!project.KnownPages.TryGetValue(pagePath, out ProjectPageDescriptor? desc))
                    throw new InvalidDataException($"CanvasLinks[{i}] 引用了不存在的页面 '{pagePath}'。");
                if (!SupportsCanvasGraphic(desc.Path))
                    throw new NotSupportedException($"CanvasLinks[{i}] 引用的页面 '{pagePath}' 不支持 CanvasGraphic。");
                if (!seenPages.Add(pagePath))
                    throw new InvalidDataException($"页面 '{pagePath}' 在 CanvasLinks 中重复出现。");

                project.CanvasLinks.Add(new ProjectCanvasLink
                {
                    PagePath = pagePath,
                    ShaftRef = shaftRef,
                    ComponentKind = kind,
                    ComponentIndex = index
                });
            }
        }

        private static void BuildLegacyProject(
            ParsedProject project,
            JObject pageDictData,
            JObject root,
            List<string> warnings)
        {
            // Fixed legacy page names.
            Dictionary<string, string> fixedNameToPath = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["减速器"] = RootPath,
                ["渐开线齿轮副"] = InvPairPath,
                ["太阳轮"] = InvSunPath,
                ["行星轮"] = InvPlanetPath,
                ["太阳轮载荷"] = InvTorquePath,
                ["摆线针轮副"] = CycloidPairPath,
                ["针轮"] = CycloidGearPath,
                ["摆线轮0"] = CycloidPin0Path,
                ["摆线轮1"] = CycloidPin1Path,
                ["摆线轮0轴承"] = CycloidSlew0Path,
                ["摆线轮1轴承"] = CycloidSlew1Path,
                ["曲轴系"] = ShaftSystemPath,
                ["曲轴"] = CrankShaftPath,
                ["主轴"] = MainBearingPath,
                ["减速器齿轮推荐输入参数"] = GearDrawerPath,
                ["减速器轴推荐输入参数"] = ShaftDrawerPath
            };

            // Fixed pages present in the old PageDictData.
            foreach (JProperty pageProp in pageDictData.Properties())
            {
                string legacyName = pageProp.Name;
                if (fixedNameToPath.TryGetValue(legacyName, out string? path))
                {
                    if (!project.KnownPages.ContainsKey(path))
                    {
                        Type expectedType = ExpectedTypeForKnownPath(path);
                        project.KnownPages[path] = new ProjectPageDescriptor
                        {
                            Path = path,
                            PageType = expectedType.FullName ?? expectedType.Name,
                            DataKey = legacyName,
                            Header = legacyName,
                            TreeNodeName = null,
                            ExplicitDataKey = null,
                            AliasPath = null,
                            InputGridAliasPath = null,
                            TreeParentPath = GetFixedTreeParentPath(path),
                            TreeIndex = -1,
                            IsDynamic = false,
                            Values = (JObject)pageProp.Value.DeepClone()
                        };
                    }
                }
            }

            // Legacy known dynamic pages. They had no stable path in old JSON; reconstruct
            // using the legacy names and explicit list order.
            AddLegacyDynamicPage(project, pageDictData, "左侧圆锥滚子轴承", CrankBearingsList, "crankShaftSystem.bearings", 0, "CTANBearing", ShaftSystemPath, null, warnings);
            AddLegacyDynamicPage(project, pageDictData, "右侧圆锥滚子轴承", CrankBearingsList, "crankShaftSystem.bearings", 1, "CTANBearing", ShaftSystemPath, null, warnings);

            AddLegacyDynamicPage(project, pageDictData, "左侧摆线轮", CrankCycloidPinionsList, "crankShaftSystem.cycloidPinions", 0, "CTANCycloidPinion", ShaftSystemPath, CycloidPin0Path, warnings);
            AddLegacyDynamicPage(project, pageDictData, "右侧摆线轮", CrankCycloidPinionsList, "crankShaftSystem.cycloidPinions", 1, "CTANCycloidPinion", ShaftSystemPath, CycloidPin1Path, warnings);
            AddLegacyDynamicPage(project, pageDictData, "左侧摆线轮滚针轴承", CrankCycloidSlewingList, "crankShaftSystem.cycloidSlewingBearings", 0, "CTANSlewingBearing",
                project.KnownPages.ContainsKey("crankShaftSystem.cycloidPinions[0]") ? "crankShaftSystem.cycloidPinions[0]" : ShaftSystemPath,
                CycloidSlew0Path, warnings);
            AddLegacyDynamicPage(project, pageDictData, "右侧摆线轮滚针轴承", CrankCycloidSlewingList, "crankShaftSystem.cycloidSlewingBearings", 1, "CTANSlewingBearing",
                project.KnownPages.ContainsKey("crankShaftSystem.cycloidPinions[1]") ? "crankShaftSystem.cycloidPinions[1]" : ShaftSystemPath,
                CycloidSlew1Path, warnings);
            AddLegacyDynamicPage(project, pageDictData, "曲轴行星轮", CrankGearsList, "crankShaftSystem.gears", 0, "CTANInvGear", ShaftSystemPath, InvPlanetPath, warnings);
            AddLegacyDynamicPage(project, pageDictData, "曲轴太阳轮", CrankGearsList, "crankShaftSystem.gears", 1, "CTANInvGear", ShaftSystemPath, null, warnings);

            // 主轴承使用独立的旧格式键，与曲轴旧键完全隔离；主轴端别由专用键按左右恢复。
            AddLegacyDynamicPage(project, pageDictData, CTANMainBearing.LeftMainBearingDisplayName, MainBearingsList, "mainBearing.bearings", 0, "CTANBearing", MainBearingPath, null, warnings, CTANBearing.MainBearingSideLeft);
            AddLegacyDynamicPage(project, pageDictData, CTANMainBearing.RightMainBearingDisplayName, MainBearingsList, "mainBearing.bearings", 1, "CTANBearing", MainBearingPath, null, warnings, CTANBearing.MainBearingSideRight);
            foreach (JProperty pageProp in pageDictData.Properties())
            {
                string legacyName = pageProp.Name;
                if (string.Equals(legacyName, CTANMainBearing.LeftMainBearingDisplayName, StringComparison.Ordinal)
                    || string.Equals(legacyName, CTANMainBearing.RightMainBearingDisplayName, StringComparison.Ordinal)
                    || !legacyName.StartsWith("主轴承_", StringComparison.Ordinal))
                {
                    continue;
                }
                int mainSide = CTANMainBearing.TryGetMainBearingSideFromText(legacyName, out bool mainLeft)
                    ? (mainLeft ? CTANBearing.MainBearingSideLeft : CTANBearing.MainBearingSideRight)
                    : CTANBearing.MainBearingSideUnspecified;
                AddLegacyDynamicPage(project, pageDictData, legacyName, MainBearingsList, "mainBearing.bearings", 0, "CTANBearing", MainBearingPath, null, warnings, mainSide);
            }

            // Old DisplayLoadedData created the known crank-system alias pages whenever
            // any of these trigger keys existed, even if the dynamic page keys themselves
            // were absent from PageDictData. Mirror that compatibility behavior.
            bool legacyTreeRestore = pageDictData.ContainsKey("左侧圆锥滚子轴承")
                || pageDictData.ContainsKey("左侧摆线轮")
                || pageDictData.ContainsKey("曲轴行星轮");
            if (legacyTreeRestore)
            {
                EnsureLegacyDynamicPage(project, pageDictData, "左侧圆锥滚子轴承", CrankBearingsList, "crankShaftSystem.bearings", "CTANBearing", ShaftSystemPath, null);
                EnsureLegacyDynamicPage(project, pageDictData, "右侧圆锥滚子轴承", CrankBearingsList, "crankShaftSystem.bearings", "CTANBearing", ShaftSystemPath, null);
                EnsureLegacyDynamicPage(project, pageDictData, "曲轴行星轮", CrankGearsList, "crankShaftSystem.gears", "CTANInvGear", ShaftSystemPath, InvPlanetPath);
                EnsureLegacyDynamicPage(project, pageDictData, "左侧摆线轮", CrankCycloidPinionsList, "crankShaftSystem.cycloidPinions", "CTANCycloidPinion", ShaftSystemPath, CycloidPin0Path);
                EnsureLegacyDynamicPage(project, pageDictData, "右侧摆线轮", CrankCycloidPinionsList, "crankShaftSystem.cycloidPinions", "CTANCycloidPinion", ShaftSystemPath, CycloidPin1Path);
                EnsureLegacyDynamicPage(project, pageDictData, "左侧摆线轮滚针轴承", CrankCycloidSlewingList, "crankShaftSystem.cycloidSlewingBearings", "CTANSlewingBearing",
                    project.KnownPages.ContainsKey("crankShaftSystem.cycloidPinions[0]") ? "crankShaftSystem.cycloidPinions[0]" : ShaftSystemPath,
                    CycloidSlew0Path);
                EnsureLegacyDynamicPage(project, pageDictData, "右侧摆线轮滚针轴承", CrankCycloidSlewingList, "crankShaftSystem.cycloidSlewingBearings", "CTANSlewingBearing",
                    project.KnownPages.ContainsKey("crankShaftSystem.cycloidPinions[1]") ? "crankShaftSystem.cycloidPinions[1]" : ShaftSystemPath,
                    CycloidSlew1Path);
            }

            // Ensure dynamic lists exist and are ordered by their indices (holes are invalid).
            foreach (string listKey in new[]
                     {
                         CrankBearingsList, CrankCycloidPinionsList, CrankCycloidSlewingList, CrankGearsList, MainBearingsList
                     })
            {
                List<string> paths = project.DynamicLists[listKey];
                paths.Sort((a, b) => ParseIndexFromPath(a).CompareTo(ParseIndexFromPath(b)));
                for (int i = 0; i < paths.Count; i++)
                {
                    string expectedPath = $"{listKey}[{i}]";
                    if (!string.Equals(paths[i], expectedPath, StringComparison.Ordinal))
                        throw new NotSupportedException($"旧工程动态列表 {listKey} 存在无法表示的索引空洞或重复索引：{paths[i]}。");
                }
            }

            // Unknown old pages are preserved in raw JSON but not applied.
            foreach (JProperty pageProp in pageDictData.Properties())
            {
                string legacyName = pageProp.Name;
                if (fixedNameToPath.ContainsKey(legacyName))
                    continue;
                if (project.KnownPages.Values.Any(p =>
                        p.IsDynamic && string.Equals(p.DataKey, legacyName, StringComparison.Ordinal)))
                    continue;
                AddWarning(warnings, $"旧工程页面 '{legacyName}' 未映射到当前模型，已保留在原始 JSON 中但不会应用。");
            }

            ValidateKnownPageRelationships(project);

            // Legacy shaft state is the top-level ShaftData only (no allShafts in old files).
            project.Shafts.HasExtensionShafts = false;
            project.Shafts.CurrentToken = null;
            project.Shafts.AllTokens.Clear();
            project.Shafts.ShaftIdCounter = 0;
            project.Shafts.CurrentAllIndex = -1;

            // Infer legacy CanvasGraphic links using the original old rules (type + order by BaseOffsetX).
            if (project.Shafts.TopLevelShaftToken != null)
            {
                Shaft? legacyShaft = DeserializeShaftToken(project.Shafts.TopLevelShaftToken, "ShaftData", null);
                if (legacyShaft != null)
                    BuildLegacyCanvasLinks(project, legacyShaft, warnings);
            }
        }

        private static void AddLegacyDynamicPage(
            ParsedProject project,
            JObject pageDictData,
            string legacyName,
            string listKey,
            string pathPrefix,
            int legacyIndex,
            string expectedTypeName,
            string? treeParentPath,
            string? aliasPath,
            List<string> warnings,
            int mainBearingSide = CTANBearing.MainBearingSideUnspecified)
        {
            if (!pageDictData.TryGetValue(legacyName, out JToken? pageToken) || pageToken is not JObject valuesObject)
                return;

            Type expectedType = ResolveTypeByShortName(expectedTypeName);
            // Compact the restored list index around present dynamically-known items so
            // gaps (e.g. only right bearing present) do not create path holes.
            List<string> listPaths = project.DynamicLists[listKey];
            int newIndex = listPaths.Count;
            string path = $"{pathPrefix}[{newIndex}]";
            ProjectPageDescriptor desc = new ProjectPageDescriptor
            {
                Path = path,
                PageType = expectedType.FullName ?? expectedType.Name,
                DataKey = legacyName,
                Header = legacyName,
                TreeNodeName = legacyName,
                ExplicitDataKey = null,
                AliasPath = aliasPath,
                InputGridAliasPath = aliasPath,
                TreeParentPath = treeParentPath,
                TreeIndex = -1,
                IsDynamic = true,
                MainBearingSide = mainBearingSide,
                Values = (JObject)valuesObject.DeepClone()
            };
            project.KnownPages[path] = desc;
            listPaths.Add(path);
        }

        private static void EnsureLegacyDynamicPage(
            ParsedProject project,
            JObject pageDictData,
            string legacyName,
            string listKey,
            string pathPrefix,
            string expectedTypeName,
            string? treeParentPath,
            string? aliasPath)
        {
            if (project.KnownPages.Values.Any(p =>
                    p.IsDynamic
                    && string.Equals(p.DataKey, legacyName, StringComparison.Ordinal)
                    && p.Path.StartsWith(pathPrefix + "[", StringComparison.Ordinal)))
            {
                return;
            }

            Type expectedType = ResolveTypeByShortName(expectedTypeName);
            List<string> listPaths = project.DynamicLists[listKey];
            int newIndex = listPaths.Count;
            string path = $"{pathPrefix}[{newIndex}]";
            JObject values = pageDictData.TryGetValue(legacyName, out JToken? existing) && existing is JObject existingObject
                ? (JObject)existingObject.DeepClone()
                : new JObject();
            ProjectPageDescriptor desc = new ProjectPageDescriptor
            {
                Path = path,
                PageType = expectedType.FullName ?? expectedType.Name,
                DataKey = legacyName,
                Header = legacyName,
                TreeNodeName = legacyName,
                ExplicitDataKey = null,
                AliasPath = aliasPath,
                InputGridAliasPath = aliasPath,
                TreeParentPath = treeParentPath,
                TreeIndex = -1,
                IsDynamic = true,
                Values = values
            };
            project.KnownPages[path] = desc;
            listPaths.Add(path);
        }

        private enum LegacyCanvasCategory
        {
            TaperBearing,
            NeedleBearing,
            CycloidWheel,
            Gear
        }

        private sealed class LegacyGraphicsMatch
        {
            public List<int> Matched = new List<int>();
            public List<int> InvalidGraphics = new List<int>();
        }

        private static void BuildLegacyCanvasLinks(ParsedProject project, Shaft shaft, List<string> warnings)
        {
            _ = warnings;
            // Only dynamic descriptors already present in KnownPages participate. Never
            // create pages from graphics, sort by X, or guess from left/right names.
            List<ProjectPageDescriptor> dynamicPages = new List<ProjectPageDescriptor>();
            foreach (ProjectPageDescriptor descriptor in project.KnownPages.Values)
            {
                if (descriptor.IsDynamic && SupportsCanvasGraphic(descriptor.Path))
                    dynamicPages.Add(descriptor);
            }
            if (dynamicPages.Count == 0)
                return;

            Dictionary<object, ProjectPageDescriptor> occupiedGraphics =
                new Dictionary<object, ProjectPageDescriptor>(ReferenceEqualityComparer.Instance);

            foreach (ProjectPageDescriptor desc in dynamicPages)
            {
                if (!TryGetDynamicListKeyForPath(desc.Path, out string listKey))
                    continue;
                if (string.Equals(listKey, MainBearingsList, StringComparison.Ordinal))
                    continue;

                List<int> broadPool = GetLegacyBroadCandidatePool(shaft, listKey);
                Dictionary<string, double> values = MergeLegacyPageValues(project, desc, out List<string> conflicts, out string? aliasSourcePath);
                if (conflicts.Count > 0)
                {
                    string conflictDetail = $"页面与固定来源 '{aliasSourcePath}' 的显式参数冲突：" + string.Join("；", conflicts);
                    throw CreateLegacyCanvasLinkException(desc, broadPool, Array.Empty<int>(), conflictDetail);
                }

                LegacyCanvasCategory category;
                List<int> pool;
                switch (listKey)
                {
                    case CrankBearingsList:
                    case MainBearingsList:
                    {
                        List<string> typeProblems = new List<string>();
                        if (!TryReadLegacyInteger(values, "轴承类型", typeProblems, out int pageBearingType))
                            throw CreateLegacyCanvasLinkException(desc, broadPool, Array.Empty<int>(), "缺少必要匹配数据：" + string.Join("；", typeProblems));
                        if (pageBearingType == CTANBearing.TaperedRollerBearing)
                        {
                            category = LegacyCanvasCategory.TaperBearing;
                            pool = GetLegacyBearingIndices(shaft, "圆锥滚子轴承");
                        }
                        else if (pageBearingType == CTANBearing.NeedleBearing)
                        {
                            category = LegacyCanvasCategory.NeedleBearing;
                            pool = GetLegacyBearingIndices(shaft, "滚针轴承");
                        }
                        else
                        {
                            throw CreateLegacyCanvasLinkException(
                                desc,
                                broadPool,
                                Array.Empty<int>(),
                                $"参数 '轴承类型' 值 {pageBearingType.ToString(CultureInfo.InvariantCulture)} 不是受支持的圆锥/滚针轴承类型");
                        }
                        break;
                    }
                    case CrankCycloidSlewingList:
                    {
                        List<string> typeProblems = new List<string>();
                        if (!TryReadLegacyInteger(values, "轴承类型", typeProblems, out int pageBearingType))
                            throw CreateLegacyCanvasLinkException(desc, broadPool, Array.Empty<int>(), "缺少必要匹配数据：" + string.Join("；", typeProblems));
                        if (pageBearingType != CTANBearing.NeedleBearing)
                        {
                            throw CreateLegacyCanvasLinkException(
                                desc,
                                broadPool,
                                Array.Empty<int>(),
                                $"参数 '轴承类型' 值 {pageBearingType.ToString(CultureInfo.InvariantCulture)} 不是滚针轴承类型");
                        }
                        category = LegacyCanvasCategory.NeedleBearing;
                        pool = GetLegacyBearingIndices(shaft, "滚针轴承");
                        break;
                    }
                    case CrankCycloidPinionsList:
                        category = LegacyCanvasCategory.CycloidWheel;
                        pool = GetLegacyIndexRange(shaft.CycloidWheels.Count);
                        break;
                    case CrankGearsList:
                        category = LegacyCanvasCategory.Gear;
                        pool = GetLegacyIndexRange(shaft.Gears.Count);
                        break;
                    default:
                        continue;
                }

                LegacyGraphicsMatch match;
                switch (category)
                {
                    case LegacyCanvasCategory.TaperBearing:
                        match = MatchLegacyTaperCandidates(desc, values, shaft, pool);
                        break;
                    case LegacyCanvasCategory.NeedleBearing:
                        match = MatchLegacyNeedleCandidates(project, desc, values, shaft, pool);
                        break;
                    case LegacyCanvasCategory.CycloidWheel:
                        match = MatchLegacyCycloidCandidates(desc, values, shaft, pool);
                        break;
                    case LegacyCanvasCategory.Gear:
                        match = MatchLegacyGearCandidates(desc, values, shaft, pool);
                        break;
                    default:
                        continue;
                }

                if (match.Matched.Count == 0)
                {
                    string detail = "没有满足必要几何定位键的候选图形";
                    if (match.InvalidGraphics.Count > 0)
                        detail += "；图形几何缺失或非有限索引 [" + FormatLegacyIndexList(match.InvalidGraphics) + "]";
                    throw CreateLegacyCanvasLinkException(desc, pool, match.Matched, detail);
                }
                if (match.Matched.Count > 1)
                {
                    throw CreateLegacyCanvasLinkException(desc, pool, match.Matched, "匹配不唯一，命中多个候选图形");
                }

                int componentIndex = match.Matched[0];
                object component;
                string componentKind;
                switch (category)
                {
                    case LegacyCanvasCategory.TaperBearing:
                    case LegacyCanvasCategory.NeedleBearing:
                        component = shaft.Bearings[componentIndex];
                        componentKind = "Bearing";
                        break;
                    case LegacyCanvasCategory.CycloidWheel:
                        component = shaft.CycloidWheels[componentIndex];
                        componentKind = "CycloidWheel";
                        break;
                    default:
                        component = shaft.Gears[componentIndex];
                        componentKind = "Gear";
                        break;
                }

                if (occupiedGraphics.TryGetValue(component, out ProjectPageDescriptor? occupiedBy))
                {
                    string otherPage = string.IsNullOrWhiteSpace(occupiedBy.DataKey) ? occupiedBy.Path : occupiedBy.DataKey!;
                    throw CreateLegacyCanvasLinkException(
                        desc,
                        pool,
                        match.Matched,
                        $"候选图形索引 {componentIndex.ToString(CultureInfo.InvariantCulture)} 已被页面 '{otherPage}' ({occupiedBy.Path}) 占用");
                }
                occupiedGraphics[component] = desc;
                project.CanvasLinks.Add(new ProjectCanvasLink
                {
                    PagePath = desc.Path,
                    ShaftRef = "current",
                    ComponentKind = componentKind,
                    ComponentIndex = componentIndex
                });
            }
        }

        private static Dictionary<string, double> MergeLegacyPageValues(
            ParsedProject project,
            ProjectPageDescriptor desc,
            out List<string> conflicts,
            out string? aliasSourcePath)
        {
            conflicts = new List<string>();
            aliasSourcePath = desc.AliasPath;
            Dictionary<string, double> values = new Dictionary<string, double>(StringComparer.Ordinal);
            string pageLabel = string.IsNullOrWhiteSpace(desc.DataKey) ? desc.Path : desc.DataKey!;
            foreach (JProperty property in desc.Values.Properties())
            {
                values[property.Name] = ReadDoubleToken(property.Value, $"旧工程页面 '{pageLabel}' 参数 '{property.Name}'");
            }

            if (string.IsNullOrWhiteSpace(desc.AliasPath)
                || !project.KnownPages.TryGetValue(desc.AliasPath, out ProjectPageDescriptor? source)
                || source.IsDynamic)
            {
                return values;
            }

            foreach (JProperty property in source.Values.Properties())
            {
                double sourceValue = ReadDoubleToken(property.Value, $"固定来源页面 '{source.Path}' 参数 '{property.Name}'");
                if (!values.TryGetValue(property.Name, out double pageValue))
                {
                    values[property.Name] = sourceValue;
                    continue;
                }
                if (!LegacyExplicitValuesEqual(pageValue, sourceValue))
                {
                    conflicts.Add($"参数 '{property.Name}' 页面值 {FormatLegacyValue(pageValue)} 与固定来源 '{source.Path}' 值 {FormatLegacyValue(sourceValue)} 不一致");
                }
            }
            return values;
        }

        private static bool LegacyExplicitValuesEqual(double left, double right)
        {
            if (double.IsNaN(left) && double.IsNaN(right))
                return true;
            if (double.IsNaN(left) || double.IsNaN(right))
                return false;
            if (double.IsInfinity(left) || double.IsInfinity(right))
                return left.Equals(right);
            return LegacyApproximatelyEqual(left, right);
        }

        private static LegacyGraphicsMatch MatchLegacyTaperCandidates(
            ProjectPageDescriptor desc,
            Dictionary<string, double> values,
            Shaft shaft,
            List<int> pool)
        {
            List<string> problems = new List<string>();
            double innerDiameter = 0d;
            double outerDiameter = 0d;
            double widthT = 0d;
            double widthB = 0d;
            double widthC = 0d;
            int face = 0;
            int orientation = 0;
            double distance = 0d;
            TryReadLegacyDimension(values, "轴承内径d", problems, out innerDiameter);
            TryReadLegacyDimension(values, "轴承外径D", problems, out outerDiameter);
            TryReadLegacyDimension(values, "轴承宽度T", problems, out widthT);
            TryReadLegacyDimension(values, "轴承宽度B", problems, out widthB);
            TryReadLegacyDimension(values, "轴承宽度C", problems, out widthC);
            TryReadLegacyInteger(values, "轴承定位面", problems, out face);
            TryReadLegacyFinite(values, "轴承定位面距基准面距离", problems, out distance);
            TryReadLegacyInteger(values, "轴承朝向", problems, out orientation);
            if (problems.Count > 0)
                throw CreateLegacyCanvasLinkException(desc, pool, Array.Empty<int>(), "缺少必要匹配数据：" + string.Join("；", problems));

            LegacyGraphicsMatch match = new LegacyGraphicsMatch();
            foreach (int index in pool)
            {
                DrawBearing graphic = shaft.Bearings[index];
                if (!LegacyTaperGraphicFinite(graphic))
                {
                    match.InvalidGraphics.Add(index);
                    continue;
                }
                if (LegacyApproximatelyEqual(graphic.BaseInnerDiameter, innerDiameter)
                    && LegacyApproximatelyEqual(graphic.BaseOuterDiameter, outerDiameter)
                    && LegacyApproximatelyEqual(graphic.BaseWidth, widthT)
                    && LegacyApproximatelyEqual(graphic.TaperedRollerT, widthT)
                    && LegacyApproximatelyEqual(graphic.TaperedRollerB, widthB)
                    && LegacyApproximatelyEqual(graphic.TaperedRollerC, widthC)
                    && graphic.BaseFace == face
                    && graphic.TaperedRollerForceDirection == orientation
                    && LegacyApproximatelyEqual(graphic.BaseOffsetX, distance))
                {
                    match.Matched.Add(index);
                }
            }
            return match;
        }

        private static LegacyGraphicsMatch MatchLegacyNeedleCandidates(
            ParsedProject project,
            ProjectPageDescriptor desc,
            Dictionary<string, double> values,
            Shaft shaft,
            List<int> pool)
        {
            List<string> problems = new List<string>();
            double innerDiameter = 0d;
            double outerDiameter = 0d;
            double width = 0d;
            int face = 0;
            double distance = 0d;
            double displayY = 0d;
            TryReadLegacyDimension(values, "轴承内径Fw", problems, out innerDiameter);
            TryReadLegacyDimension(values, "轴承外径Ew", problems, out outerDiameter);
            TryReadLegacyDimension(values, "轴承宽度Bc", problems, out width);
            TryReadLegacyInteger(values, "轴承定位面", problems, out face);
            TryReadLegacyFinite(values, "轴承定位面距基准面距离", problems, out distance);
            if (problems.Count == 0)
                TryResolveLegacyNeedleDisplayY(project, desc, values, problems, out displayY);
            if (problems.Count > 0)
                throw CreateLegacyCanvasLinkException(desc, pool, Array.Empty<int>(), "缺少必要匹配数据：" + string.Join("；", problems));

            LegacyGraphicsMatch match = new LegacyGraphicsMatch();
            foreach (int index in pool)
            {
                DrawBearing graphic = shaft.Bearings[index];
                if (!LegacyNeedleGraphicFinite(graphic))
                {
                    match.InvalidGraphics.Add(index);
                    continue;
                }
                if (LegacyApproximatelyEqual(graphic.BaseInnerDiameter, innerDiameter)
                    && LegacyApproximatelyEqual(graphic.BaseOuterDiameter, outerDiameter)
                    && LegacyApproximatelyEqual(graphic.BaseWidth, width)
                    && graphic.BaseFace == face
                    && LegacyApproximatelyEqual(graphic.BaseOffsetX, distance)
                    && LegacyApproximatelyEqual(graphic.YDirectionOffset, displayY))
                {
                    match.Matched.Add(index);
                }
            }
            return match;
        }

        private static LegacyGraphicsMatch MatchLegacyCycloidCandidates(
            ProjectPageDescriptor desc,
            Dictionary<string, double> values,
            Shaft shaft,
            List<int> pool)
        {
            List<string> problems = new List<string>();
            double tipDiameter = 0d;
            double width = 0d;
            int face = 0;
            double distance = 0d;
            double displayY = 0d;
            TryReadLegacyDimension(values, "摆线轮顶圆直径", problems, out tipDiameter);
            TryReadLegacyDimension(values, "设计齿宽", problems, out width);
            TryReadLegacyInteger(values, "定位面", problems, out face);
            TryReadLegacyFinite(values, "定位面距基准面距离", problems, out distance);
            if (problems.Count == 0)
                TryResolveLegacyCycloidDisplayY(desc, values, problems, out displayY);
            if (problems.Count > 0)
                throw CreateLegacyCanvasLinkException(desc, pool, Array.Empty<int>(), "缺少必要匹配数据：" + string.Join("；", problems));

            LegacyGraphicsMatch match = new LegacyGraphicsMatch();
            foreach (int index in pool)
            {
                DrawCycloidWheel graphic = shaft.CycloidWheels[index];
                if (!LegacyCycloidGraphicFinite(graphic))
                {
                    match.InvalidGraphics.Add(index);
                    continue;
                }
                if (graphic.BaseFace == face
                    && LegacyApproximatelyEqual(graphic.BaseOuterDiameter, tipDiameter)
                    && LegacyApproximatelyEqual(graphic.TipRadius * 2d, tipDiameter)
                    && LegacyApproximatelyEqual(graphic.BaseWidth, width)
                    && LegacyApproximatelyEqual(graphic.BaseOffsetX, distance)
                    && LegacyApproximatelyEqual(graphic.YDirectionOffset, displayY))
                {
                    match.Matched.Add(index);
                }
            }
            return match;
        }

        private static LegacyGraphicsMatch MatchLegacyGearCandidates(
            ProjectPageDescriptor desc,
            Dictionary<string, double> values,
            Shaft shaft,
            List<int> pool)
        {
            List<string> problems = new List<string>();
            double outerDiameter = 0d;
            double width = 0d;
            int face = 0;
            double distance = 0d;
            double yOffset = 0d;
            TryReadLegacyDimension(values, "齿顶圆直径[da]", problems, out outerDiameter);
            TryReadLegacyDimension(values, "设计齿宽", problems, out width);
            TryReadLegacyInteger(values, "定位面", problems, out face);
            TryReadLegacyFinite(values, "定位面距基准面距离", problems, out distance);
            TryReadLegacyFinite(values, "Y方向偏移", problems, out yOffset);
            if (problems.Count > 0)
                throw CreateLegacyCanvasLinkException(desc, pool, Array.Empty<int>(), "缺少必要匹配数据：" + string.Join("；", problems));

            LegacyGraphicsMatch match = new LegacyGraphicsMatch();
            foreach (int index in pool)
            {
                DrawGear graphic = shaft.Gears[index];
                if (!LegacyGearGraphicFinite(graphic))
                {
                    match.InvalidGraphics.Add(index);
                    continue;
                }
                if (graphic.BaseFace == face
                    && LegacyApproximatelyEqual(graphic.BaseOuterDiameter, outerDiameter)
                    && LegacyApproximatelyEqual(graphic.BaseWidth, width)
                    && LegacyApproximatelyEqual(graphic.BaseOffsetX, distance)
                    && LegacyApproximatelyEqual(graphic.BaseOffsetY, yOffset))
                {
                    match.Matched.Add(index);
                }
            }
            return match;
        }

        private static bool TryResolveLegacyCycloidDisplayY(
            ProjectPageDescriptor desc,
            Dictionary<string, double> values,
            List<string> problems,
            out double displayY)
        {
            displayY = 0d;
            bool hasOwnY = values.TryGetValue("Y方向偏移", out double ownY);
            if (hasOwnY && !IsLegacyFinite(ownY))
            {
                problems.Add("参数 Y方向偏移 不是有限数值");
                return false;
            }
            if (hasOwnY && ownY != 0d)
            {
                displayY = ownY;
                return true;
            }
            if (!TryGetLegacyAliasFixedIndex(desc, out int fixedIndex) || (fixedIndex != 0 && fixedIndex != 1))
            {
                problems.Add("缺少明确的固定来源索引0/1，无法按自动规则推导 Y方向偏移 显示值");
                return false;
            }
            if (!TryReadLegacyFinite(values, "偏心距", problems, out double eccentricity))
                return false;
            displayY = fixedIndex == 0 ? eccentricity : -eccentricity;
            return true;
        }

        private static bool TryResolveLegacyNeedleDisplayY(
            ParsedProject project,
            ProjectPageDescriptor desc,
            Dictionary<string, double> values,
            List<string> problems,
            out double displayY)
        {
            displayY = 0d;
            bool hasOwnY = values.TryGetValue("Y方向偏移", out double ownY);
            if (hasOwnY && !IsLegacyFinite(ownY))
            {
                problems.Add("参数 Y方向偏移 不是有限数值");
                return false;
            }
            if (hasOwnY && ownY != 0d)
            {
                displayY = ownY;
                return true;
            }
            if (!TryGetLegacyAliasFixedIndex(desc, out int fixedIndex) || (fixedIndex != 0 && fixedIndex != 1))
            {
                problems.Add("缺少明确的固定来源索引0/1，无法按自动规则推导 Y方向偏移 显示值");
                return false;
            }
            if (!TryReadLegacyFixedPinionEccentricity(project, fixedIndex, problems, out double eccentricity))
                return false;
            displayY = fixedIndex == 0 ? eccentricity : -eccentricity;
            return true;
        }

        private static bool TryGetLegacyAliasFixedIndex(ProjectPageDescriptor desc, out int fixedIndex)
        {
            fixedIndex = -1;
            if (string.IsNullOrWhiteSpace(desc.AliasPath))
                return false;
            if (TryParseIndexedPath(desc.AliasPath, "cycloidGearPair.pinions", out fixedIndex))
                return true;
            if (TryParseIndexedPath(desc.AliasPath, "cycloidGearPair.slewingBearings", out fixedIndex))
                return true;
            return false;
        }

        private static bool TryReadLegacyFixedPinionEccentricity(
            ParsedProject project,
            int fixedIndex,
            List<string> problems,
            out double eccentricity)
        {
            eccentricity = 0d;
            string path = fixedIndex == 0 ? CycloidPin0Path : fixedIndex == 1 ? CycloidPin1Path : string.Empty;
            if (path.Length == 0
                || !project.KnownPages.TryGetValue(path, out ProjectPageDescriptor? pinion)
                || pinion.IsDynamic)
            {
                problems.Add($"固定摆线轮来源 cycloidGearPair.pinions[{fixedIndex.ToString(CultureInfo.InvariantCulture)}] 不存在，无法推导 Y方向偏移 显示值");
                return false;
            }
            if (!pinion.Values.TryGetValue("偏心距", out JToken? token))
            {
                problems.Add($"固定摆线轮来源 {path} 缺少参数 偏心距，无法推导 Y方向偏移 显示值");
                return false;
            }
            double raw = ReadDoubleToken(token, $"固定摆线轮来源 {path} 参数 '偏心距'");
            if (!IsLegacyFinite(raw))
            {
                problems.Add($"固定摆线轮来源 {path} 参数 偏心距 不是有限数值");
                return false;
            }
            eccentricity = raw;
            return true;
        }

        private static List<int> GetLegacyBroadCandidatePool(Shaft shaft, string listKey)
        {
            switch (listKey)
            {
                case CrankBearingsList:
                case MainBearingsList:
                    return GetLegacyIndexRange(shaft.Bearings.Count);
                case CrankCycloidSlewingList:
                    return GetLegacyBearingIndices(shaft, "滚针轴承");
                case CrankCycloidPinionsList:
                    return GetLegacyIndexRange(shaft.CycloidWheels.Count);
                case CrankGearsList:
                    return GetLegacyIndexRange(shaft.Gears.Count);
                default:
                    return new List<int>();
            }
        }

        private static List<int> GetLegacyBearingIndices(Shaft shaft, string bearingType)
        {
            List<int> indices = new List<int>();
            for (int i = 0; i < shaft.Bearings.Count; i++)
            {
                if (string.Equals(shaft.Bearings[i].BearingType, bearingType, StringComparison.Ordinal))
                    indices.Add(i);
            }
            return indices;
        }

        private static List<int> GetLegacyIndexRange(int count)
        {
            List<int> indices = new List<int>(Math.Max(0, count));
            for (int i = 0; i < count; i++)
                indices.Add(i);
            return indices;
        }

        private static bool IsLegacyFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool LegacyApproximatelyEqual(double left, double right)
        {
            if (!IsLegacyFinite(left) || !IsLegacyFinite(right))
                return false;
            double scale = Math.Max(1d, Math.Max(Math.Abs(left), Math.Abs(right)));
            return Math.Abs(left - right) <= 1e-6d * scale;
        }

        private static bool TryReadLegacyFinite(
            Dictionary<string, double> values,
            string key,
            List<string> problems,
            out double value)
        {
            value = 0d;
            if (!values.TryGetValue(key, out double raw))
            {
                problems.Add($"缺少参数 {key}");
                return false;
            }
            if (!IsLegacyFinite(raw))
            {
                problems.Add($"参数 {key} 不是有限数值");
                return false;
            }
            value = raw;
            return true;
        }

        private static bool TryReadLegacyDimension(
            Dictionary<string, double> values,
            string key,
            List<string> problems,
            out double value)
        {
            if (!TryReadLegacyFinite(values, key, problems, out value))
                return false;
            if (value <= 0d)
            {
                problems.Add($"参数 {key} 不是有效正数几何值");
                return false;
            }
            return true;
        }

        private static bool TryReadLegacyInteger(
            Dictionary<string, double> values,
            string key,
            List<string> problems,
            out int value)
        {
            value = 0;
            if (!TryReadLegacyFinite(values, key, problems, out double raw))
                return false;
            double rounded = Math.Round(raw);
            if (Math.Abs(raw - rounded) > 1e-6d
                || rounded < int.MinValue
                || rounded > int.MaxValue)
            {
                problems.Add($"参数 {key} 不是有效整数");
                return false;
            }
            value = (int)rounded;
            return true;
        }

        private static bool LegacyTaperGraphicFinite(DrawBearing graphic)
        {
            return IsLegacyFinite(graphic.BaseInnerDiameter)
                && IsLegacyFinite(graphic.BaseOuterDiameter)
                && IsLegacyFinite(graphic.BaseWidth)
                && IsLegacyFinite(graphic.TaperedRollerT)
                && IsLegacyFinite(graphic.TaperedRollerB)
                && IsLegacyFinite(graphic.TaperedRollerC)
                && IsLegacyFinite(graphic.BaseOffsetX);
        }

        private static bool LegacyNeedleGraphicFinite(DrawBearing graphic)
        {
            return IsLegacyFinite(graphic.BaseInnerDiameter)
                && IsLegacyFinite(graphic.BaseOuterDiameter)
                && IsLegacyFinite(graphic.BaseWidth)
                && IsLegacyFinite(graphic.BaseOffsetX)
                && IsLegacyFinite(graphic.YDirectionOffset);
        }

        private static bool LegacyCycloidGraphicFinite(DrawCycloidWheel graphic)
        {
            return IsLegacyFinite(graphic.BaseOuterDiameter)
                && IsLegacyFinite(graphic.TipRadius)
                && IsLegacyFinite(graphic.TipRadius * 2d)
                && IsLegacyFinite(graphic.BaseWidth)
                && IsLegacyFinite(graphic.BaseOffsetX)
                && IsLegacyFinite(graphic.YDirectionOffset);
        }

        private static bool LegacyGearGraphicFinite(DrawGear graphic)
        {
            return IsLegacyFinite(graphic.BaseOuterDiameter)
                && IsLegacyFinite(graphic.BaseWidth)
                && IsLegacyFinite(graphic.BaseOffsetX)
                && IsLegacyFinite(graphic.BaseOffsetY);
        }

        private static string FormatLegacyValue(double value)
        {
            if (double.IsNaN(value))
                return "NaN";
            if (double.IsPositiveInfinity(value))
                return "Infinity";
            if (double.IsNegativeInfinity(value))
                return "-Infinity";
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string FormatLegacyIndexList(IEnumerable<int> indices)
        {
            return string.Join(", ", indices.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        }

        private static InvalidDataException CreateLegacyCanvasLinkException(
            ProjectPageDescriptor desc,
            IEnumerable<int> candidateIndices,
            IEnumerable<int> matchedIndices,
            string detail)
        {
            string pageLabel = string.IsNullOrWhiteSpace(desc.DataKey) ? desc.Path : desc.DataKey!;
            return new InvalidDataException(
                $"旧工程页面 '{pageLabel}' ({desc.Path}) 的图形关联无法唯一确定：{detail}。候选索引 [{FormatLegacyIndexList(candidateIndices)}]；匹配候选索引 [{FormatLegacyIndexList(matchedIndices)}]。已拒绝导入并保留原始文档，未修改任何文件或模型。");
        }

        // ---------------------------------------------------------------------
        // Parse validation helpers
        // ---------------------------------------------------------------------

        private static void ValidateKnownPageRelationships(ParsedProject project)
        {
            foreach (ProjectPageDescriptor desc in project.KnownPages.Values)
            {
                if (!desc.IsDynamic)
                {
                    if (desc.AliasPath != null || desc.InputGridAliasPath != null)
                        throw new InvalidDataException($"固定页面 '{desc.Path}' 不支持字典/输入网格别名。");
                    string? expectedParent = GetFixedTreeParentPath(desc.Path);
                    if (desc.TreeParentPath != null
                        && !string.Equals(desc.TreeParentPath, expectedParent, StringComparison.Ordinal))
                    {
                        throw new NotSupportedException(
                            $"固定页面 '{desc.Path}' 的树父节点 '{desc.TreeParentPath}' 不受支持（期望 '{expectedParent ?? "null"}'）。");
                    }
                }

                ValidateAliasPath(project, desc);
                ValidateTreeParentPath(project, desc);
            }
        }

        private static void ValidateAliasPath(ParsedProject project, ProjectPageDescriptor desc)
        {
            if (desc.AliasPath != null)
            {
                if (string.Equals(desc.AliasPath, desc.Path, StringComparison.Ordinal))
                    throw new InvalidDataException($"页面 '{desc.Path}' 的 AliasPath 不能指向自身。");
                if (!IsResolvablePagePath(project, desc.AliasPath))
                    throw new InvalidDataException($"页面 '{desc.Path}' 的别名目标 '{desc.AliasPath}' 不存在。");
                if (project.KnownPages.TryGetValue(desc.AliasPath, out ProjectPageDescriptor? target))
                {
                    if (target.AliasPath != null)
                        throw new InvalidDataException($"页面 '{desc.Path}' 的别名目标 '{desc.AliasPath}' 不能再是别名页。");
                }
            }
            if (desc.InputGridAliasPath != null)
            {
                if (string.Equals(desc.InputGridAliasPath, desc.Path, StringComparison.Ordinal))
                    throw new InvalidDataException($"页面 '{desc.Path}' 的 InputGridAliasPath 不能指向自身。");
                if (!IsResolvablePagePath(project, desc.InputGridAliasPath))
                    throw new InvalidDataException($"页面 '{desc.Path}' 的输入网格别名目标 '{desc.InputGridAliasPath}' 不存在。");
            }
        }

        private static void ValidateTreeParentPath(ParsedProject project, ProjectPageDescriptor desc)
        {
            if (desc.Path == RootPath && desc.TreeParentPath != null)
                throw new InvalidDataException("根页面 root 的 TreeParentPath 必须为 null。");
            if (desc.TreeParentPath == null)
                return;
            if (string.Equals(desc.TreeParentPath, desc.Path, StringComparison.Ordinal))
                throw new InvalidDataException($"页面 '{desc.Path}' 的 TreeParentPath 不能指向自身。");
            if (!IsResolvablePagePath(project, desc.TreeParentPath))
                throw new InvalidDataException($"页面 '{desc.Path}' 的树父节点 '{desc.TreeParentPath}' 不存在。");

            // Cycle detection.
            HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal) { desc.Path };
            string? current = desc.TreeParentPath;
            while (current != null)
            {
                if (!visited.Add(current))
                    throw new InvalidDataException($"页面 '{desc.Path}' 的树父子关系存在循环。");
                if (project.KnownPages.TryGetValue(current, out ProjectPageDescriptor? parentDesc))
                    current = parentDesc.TreeParentPath;
                else
                    current = null;
            }
        }

        private static bool IsResolvablePagePath(ParsedProject project, string path)
        {
            return IsKnownFixedPath(path) || project.KnownPages.ContainsKey(path);
        }

        private static void ValidateCanvasLinks(ParsedProject project, StagedShaftState stagedShafts)
        {
            HashSet<string> seenPages = new HashSet<string>(StringComparer.Ordinal);
            foreach (ProjectCanvasLink link in project.CanvasLinks)
            {
                if (!project.KnownPages.TryGetValue(link.PagePath, out ProjectPageDescriptor? desc))
                    throw new InvalidDataException($"CanvasLink 页面不存在：{link.PagePath}");
                if (!SupportsCanvasGraphic(desc.Path))
                    throw new NotSupportedException($"页面 {link.PagePath} 不支持 CanvasGraphic 关联。");
                if (!seenPages.Add(link.PagePath))
                    throw new InvalidDataException($"页面 {link.PagePath} 在 CanvasLinks 中重复出现。");

                Shaft shaft;
                try
                {
                    shaft = ResolveShaftReference(stagedShafts, link.ShaftRef);
                }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException($"CanvasLink {link.PagePath} 的轴引用无效：{ex.Message}", ex);
                }

                object component = ResolveShaftComponent(shaft, link.ComponentKind, link.ComponentIndex, link.PagePath);
                ValidateCanvasComponentType(desc.Path, link.ComponentKind, component);
            }
        }

        private static void ValidateCanvasComponentType(string pagePath, string kind, object component)
        {
            Type actualPageType = ExpectedTypeForKnownPath(pagePath);
            if (typeof(CTANBearing).IsAssignableFrom(actualPageType) && (kind != "Bearing" || component is not DrawBearing))
                throw new InvalidDataException($"CanvasLink {pagePath} 期望 Bearing/DrawBearing。");
            if (actualPageType == typeof(CTANInvGear) && (kind != "Gear" || component is not DrawGear))
                throw new InvalidDataException($"CanvasLink {pagePath} 期望 Gear/DrawGear。");
            if (actualPageType == typeof(CTANCycloidPinion) && (kind != "CycloidWheel" || component is not DrawCycloidWheel))
                throw new InvalidDataException($"CanvasLink {pagePath} 期望 CycloidWheel/DrawCycloidWheel。");
        }

        private static void ValidateAgainstFreshRoot(ParsedProject project, Dictionary<string, CTANBasicContentPageObj> fixedPages)
        {
            foreach (ProjectPageDescriptor desc in project.KnownPages.Values)
            {
                Type expectedType = ExpectedTypeForKnownPath(desc.Path);
                if (!PageTypeMatches(desc.PageType, expectedType))
                    throw new InvalidDataException($"页面 {desc.Path} 的 PageType '{desc.PageType}' 与期望类型 '{expectedType.FullName}' 不匹配。");

                if (!desc.IsDynamic)
                {
                    if (!fixedPages.TryGetValue(desc.Path, out CTANBasicContentPageObj? actual))
                    {
                        if (TryParseIndexedPath(desc.Path, "cycloidGearPair.pinions", out _)
                            || TryParseIndexedPath(desc.Path, "cycloidGearPair.slewingBearings", out _))
                        {
                            throw new NotSupportedException($"固定摆线轮数组索引超出当前 fresh root 范围：{desc.Path}。");
                        }
                        throw new NotSupportedException($"fresh root 无法解析固定页面 {desc.Path}。");
                    }
                    if (!expectedType.IsInstanceOfType(actual))
                        throw new InvalidDataException($"fresh root 的固定页面 {desc.Path} 类型与文档不匹配。");
                }

                if (desc.AliasPath != null)
                {
                    if (!IsResolvableAgainstFreshRoot(project, fixedPages, desc.AliasPath))
                        throw new InvalidDataException($"页面 {desc.Path} 的别名目标 '{desc.AliasPath}' 无法解析。");
                }
                if (desc.InputGridAliasPath != null)
                {
                    if (!IsResolvableAgainstFreshRoot(project, fixedPages, desc.InputGridAliasPath))
                        throw new InvalidDataException($"页面 {desc.Path} 的输入网格别名目标 '{desc.InputGridAliasPath}' 无法解析。");
                }
                if (desc.TreeParentPath != null && !IsResolvableAgainstFreshRoot(project, fixedPages, desc.TreeParentPath))
                    throw new InvalidDataException($"页面 {desc.Path} 的树父节点 '{desc.TreeParentPath}' 无法解析。");
            }

            foreach (string listKey in sDynamicListKeys)
            {
                List<string> paths = project.DynamicLists[listKey];
                for (int i = 0; i < paths.Count; i++)
                {
                    string expectedPath = $"{listKey}[{i}]";
                    if (!string.Equals(paths[i], expectedPath, StringComparison.Ordinal))
                        throw new InvalidDataException($"动态列表 {listKey} 的第 {i} 项路径应为 '{expectedPath}'。");
                    if (!project.KnownPages.TryGetValue(paths[i], out ProjectPageDescriptor? desc))
                        throw new InvalidDataException($"动态列表 {listKey} 引用了不存在的页面 '{paths[i]}'。");
                    Type expectedType = ExpectedTypeForDynamicList(listKey);
                    if (!PageTypeMatches(desc.PageType, expectedType))
                        throw new InvalidDataException($"动态页面 {paths[i]} 的类型 '{desc.PageType}' 与列表 {listKey} 不匹配。");
                }
            }

        }

        private static bool IsResolvableAgainstFreshRoot(
            ParsedProject project,
            Dictionary<string, CTANBasicContentPageObj> fixedPages,
            string path)
        {
            return fixedPages.ContainsKey(path) || project.KnownPages.ContainsKey(path);
        }

        // ---------------------------------------------------------------------
        // Apply helpers
        // ---------------------------------------------------------------------

        private static Dictionary<string, CTANBasicContentPageObj> EnumerateFixedPageMap(CTANRVSet root)
        {
            return EnumerateFixedPages(root).ToDictionary(p => p.Path, p => p.Page, StringComparer.Ordinal);
        }

        private static IEnumerable<(string Path, CTANBasicContentPageObj Page)> EnumerateFixedPages(CTANRVSet root)
        {
            if (root == null)
                throw new ArgumentNullException(nameof(root));
            yield return (RootPath, root);

            CTANInvGearPair invPair = root.mInvGearPair
                ?? throw new NotSupportedException("root.mInvGearPair 为空。");
            yield return (InvPairPath, invPair);
            if (invPair.mGears == null)
                throw new NotSupportedException("invGearPair.mGears 为空。");
            for (int i = 0; i < invPair.mGears.Length; i++)
            {
                if (invPair.mGears[i] == null)
                    throw new NotSupportedException($"invGearPair.mGears[{i}] 为空。");
                yield return ($"invGearPair.gears[{i}]", invPair.mGears[i]);
            }
            if (invPair.mTorque == null)
                throw new NotSupportedException("invGearPair.mTorque 为空。");
            yield return (InvTorquePath, invPair.mTorque);

            CTANCycloidGearPair cycloidPair = root.mCycloidGearPair
                ?? throw new NotSupportedException("root.mCycloidGearPair 为空。");
            yield return (CycloidPairPath, cycloidPair);
            if (cycloidPair.mGear == null)
                throw new NotSupportedException("cycloidGearPair.mGear 为空。");
            yield return (CycloidGearPath, cycloidPair.mGear);
            if (cycloidPair.mCycloidPinionList == null)
                throw new NotSupportedException("cycloidGearPair.mCycloidPinionList 为空。");
            for (int i = 0; i < cycloidPair.mCycloidPinionList.Length; i++)
            {
                if (cycloidPair.mCycloidPinionList[i] == null)
                    throw new NotSupportedException($"cycloidGearPair.mCycloidPinionList[{i}] 为空。");
                yield return ($"cycloidGearPair.pinions[{i}]", cycloidPair.mCycloidPinionList[i]);
            }
            if (cycloidPair.mSlewingBearingList == null)
                throw new NotSupportedException("cycloidGearPair.mSlewingBearingList 为空。");
            for (int i = 0; i < cycloidPair.mSlewingBearingList.Length; i++)
            {
                if (cycloidPair.mSlewingBearingList[i] == null)
                    throw new NotSupportedException($"cycloidGearPair.mSlewingBearingList[{i}] 为空。");
                yield return ($"cycloidGearPair.slewingBearings[{i}]", cycloidPair.mSlewingBearingList[i]);
            }

            CTANCrankShaftSystem shaftSystem = root.mCrankShaftSystem
                ?? throw new NotSupportedException("root.mCrankShaftSystem 为空。");
            yield return (ShaftSystemPath, shaftSystem);
            if (shaftSystem.mCrankShaft == null)
                throw new NotSupportedException("crankShaftSystem.mCrankShaft 为空。");
            yield return (CrankShaftPath, shaftSystem.mCrankShaft);

            CTANMainBearing mainBearing = root.mMainBearing
                ?? throw new NotSupportedException("root.mMainBearing 为空。");
            yield return (MainBearingPath, mainBearing);

            if (root.mSetGearContentDrawer == null)
                throw new NotSupportedException("root.mSetGearContentDrawer 为空。");
            yield return (GearDrawerPath, root.mSetGearContentDrawer);
            if (root.mSetShaftContentDrawer == null)
                throw new NotSupportedException("root.mSetShaftContentDrawer 为空。");
            yield return (ShaftDrawerPath, root.mSetShaftContentDrawer);
        }

        private static CTANBasicContentPageObj CreateDynamicPage(
            string listKey,
            ProjectPageDescriptor desc,
            CTANRVSet root)
        {
            CTANBasicContentPageObj page;
            switch (listKey)
            {
                case CrankBearingsList:
                case MainBearingsList:
                    page = new CTANBearing();
                    break;
                case CrankCycloidPinionsList:
                    page = new CTANCycloidPinion();
                    break;
                case CrankCycloidSlewingList:
                    page = new CTANSlewingBearing();
                    break;
                case CrankGearsList:
                    page = new CTANInvGear();
                    break;
                default:
                    throw new NotSupportedException($"不支持的动态列表：{listKey}（页面 {desc.Path}）。");
            }

            if (page is CTANBearing bearing)
            {
                bearing.mBelongedSet = root;
            }
            else if (page is CTANCycloidPinion pinion)
            {
                pinion.mParentPage = root.mCycloidGearPair;
            }
            return page;
        }

        private static void SetPageIdentity(CTANBasicContentPageObj page, ProjectPageDescriptor desc, bool isRoot)
        {
            if (isRoot)
                return;
            if (desc.Header != null)
                page.mTreeViewItem.Header = desc.Header;
            if (desc.TreeNodeName != null)
                page.mTreeViewItem.Name = desc.TreeNodeName;
            page.mDataKey = desc.ExplicitDataKey;
        }

        private static void RegisterNewDynamicPage(CTANBasicContentPageObj page, Dictionary<int, CTANBasicContentPageObj> registry)
        {
            Dictionary<int, CTANBasicContentPageObj> global = MainWindow.sPageIDDict;
            if (!ReferenceEquals(global, registry))
            {
                if (global != null && page.mID >= 0
                    && global.TryGetValue(page.mID, out CTANBasicContentPageObj? globalEntry)
                    && ReferenceEquals(globalEntry, page))
                {
                    global.Remove(page.mID);
                }
            }

            if (page.mID < 0
                || (registry.TryGetValue(page.mID, out CTANBasicContentPageObj? existing) && !ReferenceEquals(existing, page)))
            {
                page.mID = FindFreeRegistryId(registry);
            }
            registry[page.mID] = page;
        }

        private static void SynchronizeRegistry(
            CTANRVSet root,
            Dictionary<string, CTANBasicContentPageObj> fixedPages,
            Dictionary<string, CTANBasicContentPageObj> createdDynamicPages,
            Dictionary<int, CTANBasicContentPageObj> registry)
        {
            HashSet<CTANBasicContentPageObj> reachable = new HashSet<CTANBasicContentPageObj>(ReferenceEqualityComparer.Instance);
            foreach (CTANBasicContentPageObj page in fixedPages.Values)
                reachable.Add(page);
            foreach (CTANBasicContentPageObj page in createdDynamicPages.Values)
                reachable.Add(page);

            // Drop stale entries belonging to other root / prior dynamic builds.
            foreach (KeyValuePair<int, CTANBasicContentPageObj> pair in registry.ToList())
            {
                if (!reachable.Contains(pair.Value))
                    registry.Remove(pair.Key);
            }

            Dictionary<int, CTANBasicContentPageObj> global = MainWindow.sPageIDDict;
            foreach (CTANBasicContentPageObj page in reachable)
            {
                if (!registry.TryGetValue(page.mID, out CTANBasicContentPageObj? existing)
                    || !ReferenceEquals(existing, page))
                {
                    if (page.mID < 0
                        || (registry.TryGetValue(page.mID, out CTANBasicContentPageObj? collision) && !ReferenceEquals(collision, page)))
                    {
                        page.mID = FindFreeRegistryId(registry);
                    }
                    registry[page.mID] = page;
                }
                if (!ReferenceEquals(global, registry) && global != null
                    && global.TryGetValue(page.mID, out CTANBasicContentPageObj? globalEntry)
                    && ReferenceEquals(globalEntry, page))
                {
                    global.Remove(page.mID);
                }
            }
        }

        private static int FindFreeRegistryId(Dictionary<int, CTANBasicContentPageObj> registry)
        {
            for (int i = 0; i < 10_000_000; i++)
            {
                if (!registry.ContainsKey(i))
                    return i;
            }
            throw new InvalidOperationException("无法在注册表中分配页面 ID。");
        }

        private static void RestoreComponentList(
            CTANRVSet root,
            ParsedProject project,
            Dictionary<string, CTANBasicContentPageObj> allPathPages)
        {
            // Existing CanvasLinks are the only persisted component-shaft relationship;
            // reconstruct mComponentList/mBelongedShaftPage from them with the same
            // restored page instances held by the registry (no schema additions).
            CTANCrankShaftSystem shaftSystem = root.mCrankShaftSystem;
            shaftSystem.mComponentList.Clear();
            foreach (ProjectCanvasLink link in project.CanvasLinks)
            {
                if (!allPathPages.TryGetValue(link.PagePath, out CTANBasicContentPageObj? page) || page == null)
                    continue;
                page.mBelongedShaftPage = shaftSystem;
                shaftSystem.mComponentList[page.mID] = page;
            }
        }

        private static void ApplyPageValues(
            CTANDict dict,
            JObject values,
            bool overwriteExisting,
            string pagePath)
        {
            foreach (JProperty prop in values.Properties())
            {
                double value = ReadDoubleToken(prop.Value, $"页面 {pagePath} 参数 '{prop.Name}'");
                if (dict.TryGetValue(prop.Name, out CTANDouble? existing) && existing != null)
                {
                    if (overwriteExisting)
                        existing.SetCurrentValue(CTANDouble.ValueProperty, value);
                }
                else
                {
                    CTANDouble newValue = new CTANDouble();
                    newValue.SetCurrentValue(CTANDouble.ValueProperty, value);
                    dict[prop.Name] = newValue;
                }
            }
        }

        private static void RestoreTreeStructure(
            ParsedProject project,
            Dictionary<string, CTANBasicContentPageObj> fixedPages,
            Dictionary<string, CTANBasicContentPageObj> allPathPages,
            CTANRVSet root)
        {
            // Update non-root fixed page identity from snapshot.
            foreach (KeyValuePair<string, CTANBasicContentPageObj> pair in fixedPages)
            {
                if (string.Equals(pair.Key, RootPath, StringComparison.Ordinal))
                    continue;
                if (project.KnownPages.TryGetValue(pair.Key, out ProjectPageDescriptor? desc))
                    SetPageIdentity(pair.Value, desc, isRoot: false);
            }

            // Group captured dynamic pages by parent page path, preserving captured order.
            Dictionary<string, List<(int Index, string Path, CTANBasicContentPageObj Page)>> dynamicChildren =
                new Dictionary<string, List<(int, string, CTANBasicContentPageObj)>>(StringComparer.Ordinal);
            foreach (string listKey in sDynamicListKeys)
            {
                foreach (string path in project.DynamicLists[listKey])
                {
                    ProjectPageDescriptor desc = project.KnownPages[path];
                    if (desc.TreeParentPath == null)
                        continue;
                    if (!allPathPages.TryGetValue(path, out CTANBasicContentPageObj? page))
                        throw new InvalidDataException($"动态页面 {path} 无法解析。");
                    if (!dynamicChildren.TryGetValue(desc.TreeParentPath, out List<(int, string, CTANBasicContentPageObj)>? list))
                    {
                        list = new List<(int, string, CTANBasicContentPageObj)>();
                        dynamicChildren[desc.TreeParentPath] = list;
                    }
                    list.Add((desc.TreeIndex, path, page));
                }
            }

            foreach (KeyValuePair<string, List<(int Index, string Path, CTANBasicContentPageObj Page)>> parentGroup in dynamicChildren)
            {
                if (!allPathPages.TryGetValue(parentGroup.Key, out CTANBasicContentPageObj? parentPage))
                    throw new InvalidDataException($"树父页面 {parentGroup.Key} 无法解析。");
                List<(int Index, string Path, CTANBasicContentPageObj Page)> ordered = parentGroup.Value
                    .OrderBy(x => x.Index < 0 ? int.MaxValue : x.Index)
                    .ThenBy(x => x.Path, StringComparer.Ordinal)
                    .ToList();
                foreach ((int index, string path, CTANBasicContentPageObj page) in ordered)
                {
                    // Ensure no stale parent first.
                    RemoveTreeItemFromAllParents(root.mTreeViewItem, page.mTreeViewItem);
                    if (index >= 0 && index <= parentPage.mTreeViewItem.Items.Count)
                        parentPage.mTreeViewItem.Items.Insert(index, page.mTreeViewItem);
                    else
                        parentPage.mTreeViewItem.Items.Add(page.mTreeViewItem);
                }
            }

            // Detached dynamic pages must not remain in any tree.
            foreach (string listKey in sDynamicListKeys)
            {
                foreach (string path in project.DynamicLists[listKey])
                {
                    ProjectPageDescriptor desc = project.KnownPages[path];
                    if (desc.TreeParentPath == null && allPathPages.TryGetValue(path, out CTANBasicContentPageObj? page))
                        RemoveTreeItemFromAllParents(root.mTreeViewItem, page.mTreeViewItem);
                }
            }
        }

        private static void RemoveTreeItemFromAllParents(TreeViewItem rootItem, TreeViewItem target)
        {
            if (rootItem == null || target == null)
                return;
            for (int i = rootItem.Items.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(rootItem.Items[i], target))
                {
                    rootItem.Items.RemoveAt(i);
                }
                else if (rootItem.Items[i] is TreeViewItem child)
                {
                    RemoveTreeItemFromAllParents(child, target);
                }
            }
        }

        private static void ClearManagedModelBindings(CTANRVSet root)
        {
            foreach (CTANDouble target in CollectManagedBindingTargets(root))
            {
                BindingExpression? expression = BindingOperations.GetBindingExpression(target, CTANDouble.ValueProperty);
                if (expression?.ParentBinding?.Source is CTANDouble)
                    BindingOperations.ClearBinding(target, CTANDouble.ValueProperty);
            }
        }

        private static List<CTANDouble> CollectManagedBindingTargets(CTANRVSet root)
        {
            List<CTANDouble> targets = new List<CTANDouble>();
            HashSet<CTANDouble> seen = new HashSet<CTANDouble>(ReferenceEqualityComparer.Instance);
            void Add(CTANBasicContentPageObj page, string key)
            {
                if (page.mDataStorageDict.TryGetValue(key, out CTANDouble? value) && value != null && seen.Add(value))
                    targets.Add(value);
            }

            CTANInvGearPair invPair = root.mInvGearPair;
            foreach (string key in sInvGearSharedKeys)
                Add(invPair.mGears[1], key);
            Add(invPair.mGears[1], "旋向");

            CTANCycloidGearPair cycloidPair = root.mCycloidGearPair;
            if (cycloidPair.mCycloidPinionList != null && cycloidPair.mCycloidPinionList.Length >= 2)
            {
                foreach (string key in sCycloidSharedKeys)
                    Add(cycloidPair.mCycloidPinionList[0], key);
                Add(cycloidPair.mCycloidPinionList[1], "使用系数");
                Add(cycloidPair.mCycloidPinionList[1], "弹性模量");
                Add(cycloidPair.mCycloidPinionList[1], "摆线轮传递总力矩");
            }
            Add(cycloidPair.mGear, "齿数");

            Add(root, "太阳轮齿数");
            Add(root, "行星轮齿数");
            Add(root, "摆线轮齿数");
            Add(root, "针轮齿数");
            Add(root, "减速器输出力矩");
            Add(root, "减速器输出转速");

            Add(invPair.mTorque, "转速");
            Add(invPair.mTorque, "扭矩");

            Add(root.mMainBearing, "轴承转速");
            Add(root.mMainBearing, "主轴许用弯曲正应力");
            Add(root.mMainBearing, "主轴许用剪应力");
            Add(root.mMainBearing, "轴承设计寿命");
            return targets;
        }

        private static Dictionary<string, Dictionary<string, double>> CaptureFreshDefaults(CTANRVSet root)
        {
            Dictionary<string, Dictionary<string, double>> result = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
            foreach ((string path, CTANBasicContentPageObj page) in EnumerateFixedPages(root))
            {
                Dictionary<string, double> dict = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, CTANDouble> pair in page.mDataStorageDict)
                {
                    if (pair.Value == null)
                        throw new InvalidOperationException($"fresh root 页面 {path} 参数 {pair.Key} 尚未初始化。");
                    dict[pair.Key] = pair.Value.Value;
                }
                result[path] = dict;
            }
            return result;
        }

        private static void ValidateCanonicalKeysPresent(Dictionary<string, Dictionary<string, double>> fresh)
        {
            void Require(string path, string key)
            {
                if (!fresh.TryGetValue(path, out Dictionary<string, double>? dict) || !dict.ContainsKey(key))
                    throw new InvalidOperationException($"fresh root 缺少关键共享参数 {path}.{key}，无法恢复绑定关系。");
            }

            foreach (string key in sInvGearSharedKeys)
            {
                Require(InvSunPath, key);
                Require(InvPlanetPath, key);
            }
            Require(InvSunPath, "旋向");
            Require(InvPlanetPath, "旋向");
            Require(InvSunPath, "齿数");
            Require(InvPlanetPath, "齿数");
            Require(InvTorquePath, "转速");
            Require(InvTorquePath, "扭矩");

            Require(CycloidGearPath, "齿数");
            Require(CycloidGearPath, "使用系数");
            Require(CycloidGearPath, "弹性模量");
            if (!fresh.ContainsKey(CycloidPin0Path) || !fresh.ContainsKey(CycloidPin1Path))
                throw new InvalidOperationException("fresh root 缺少摆线轮 A/B 页面，无法恢复共享绑定。");
            foreach (string key in sCycloidSharedKeys)
            {
                Require(CycloidPin0Path, key);
                Require(CycloidPin1Path, key);
            }

            foreach (string key in new[] { "太阳轮齿数", "行星轮齿数", "摆线轮齿数", "针轮齿数", "减速器输出力矩", "减速器输出转速", "太阳轮转速", "太阳轮力矩", "摆线轮力矩" })
                Require(RootPath, key);
            Require(MainBearingPath, "轴承转速");
            Require(MainBearingPath, "主轴许用弯曲正应力");
            Require(MainBearingPath, "主轴许用剪应力");
            Require(MainBearingPath, "轴承设计寿命");
            Require(ShaftDrawerPath, "许用弯曲正应力");
            Require(ShaftDrawerPath, "许用剪应力");
            Require(ShaftDrawerPath, "轴承设计寿命");
            Require(GearDrawerPath, "减速器输出力矩");
            Require(GearDrawerPath, "减速器输出转速");
        }

        private static void RestoreSharedBindings(
            CTANRVSet root,
            ParsedProject model,
            Dictionary<string, Dictionary<string, double>> fresh)
        {
            CTANDict rootDict = root.mDataStorageDict;
            CTANInvGearPair invPair = root.mInvGearPair;
            CTANDict sunDict = invPair.mGears[0].mDataStorageDict;
            CTANDict planetDict = invPair.mGears[1].mDataStorageDict;
            CTANDict torqueDict = invPair.mTorque.mDataStorageDict;

            CTANCycloidGearPair cycloidPair = root.mCycloidGearPair;
            if (cycloidPair.mCycloidPinionList == null || cycloidPair.mCycloidPinionList.Length < 2)
                throw new NotSupportedException("当前 fresh root 的摆线轮数量少于 2，无法恢复共享绑定。");
            CTANDict pin0Dict = cycloidPair.mCycloidPinionList[0].mDataStorageDict;
            CTANDict pin1Dict = cycloidPair.mCycloidPinionList[1].mDataStorageDict;
            CTANDict cycloidGearDict = cycloidPair.mGear.mDataStorageDict;

            CTANDict mainDict = root.mMainBearing.mDataStorageDict;
            CTANDict shaftDrawerDict = root.mSetShaftContentDrawer.mDataStorageDict;
            CTANDict gearDrawerDict = root.mSetGearContentDrawer.mDataStorageDict;

            // 1) InvGear shared columns: sun is canonical; contact safety minimum and
            // shared load-factor declarations preserve the existing sun/fallback rule.
            foreach (string key in sInvGearSharedKeys)
            {
                double value;
                bool strictSunRule = string.Equals(key, CTANInvGearPair.ContactSafetyMinimumKey, StringComparison.Ordinal)
                    || sSharedLoadFactorKeys.Contains(key, StringComparer.Ordinal);
                if (strictSunRule)
                    value = CanonicalStrictSource(model, InvSunPath, key, fresh);
                else
                    value = CanonicalSource(model, InvSunPath, key, InvPlanetPath, key, fresh);

                SetDouble(GetRequiredDouble(sunDict, key, InvSunPath), value);
                SetDouble(GetRequiredDouble(planetDict, key, InvPlanetPath), value);
            }

            // Reverse-sign binding: sun direction is canonical, planet is negative.
            double sunDirection = CanonicalDirection(model, InvSunPath, InvPlanetPath, fresh);
            SetDouble(GetRequiredDouble(sunDict, "旋向", InvSunPath), sunDirection);
            SetDouble(GetRequiredDouble(planetDict, "旋向", InvPlanetPath), -sunDirection);

            // 2) Cycloid shared values. Actual constructor graph:
            //    pinion[1] -> pinion[0] for shared keys;
            //    gear -> pinion[1] for 使用系数/弹性模量;
            //    pinion[0] -> gear(+1) for 齿数;
            //    root 摆线轮力矩 -> pinion[1] 摆线轮传递总力矩 (overrides earlier target binding).
            double pinionTeeth = 0;
            double pinionTotalTorque = 0;
            foreach (string key in sCycloidSharedKeys)
            {
                double value;
                if (key == "使用系数" || key == "弹性模量")
                {
                    value = CanonicalSource(model, CycloidGearPath, key, CycloidPin1Path, key, fresh);
                    SetDouble(GetRequiredDouble(cycloidGearDict, key, CycloidGearPath), value);
                }
                else if (key == "摆线轮传递总力矩")
                {
                    value = CanonicalSource(model, RootPath, "摆线轮力矩", CycloidPin1Path, "摆线轮传递总力矩", fresh);
                    pinionTotalTorque = value;
                    SetDouble(GetRequiredDouble(rootDict, "摆线轮力矩", RootPath), value);
                }
                else if (key == "齿数")
                {
                    value = CanonicalSource(model, CycloidPin1Path, "齿数", CycloidPin0Path, "齿数", fresh);
                    pinionTeeth = value;
                }
                else
                {
                    value = CanonicalSource(model, CycloidPin1Path, key, CycloidPin0Path, key, fresh);
                }

                SetDouble(GetRequiredDouble(pin0Dict, key, CycloidPin0Path), value);
                SetDouble(GetRequiredDouble(pin1Dict, key, CycloidPin1Path), value);
            }

            double cycloidGearTeeth = pinionTeeth + 1.0;
            SetDouble(GetRequiredDouble(cycloidGearDict, "齿数", CycloidGearPath), cycloidGearTeeth);
            SetDouble(GetRequiredDouble(rootDict, "摆线轮齿数", RootPath), pinionTeeth);
            SetDouble(GetRequiredDouble(rootDict, "针轮齿数", RootPath), cycloidGearTeeth);
            SetDouble(GetRequiredDouble(pin0Dict, "摆线轮传递总力矩", CycloidPin0Path), pinionTotalTorque);
            SetDouble(GetRequiredDouble(pin1Dict, "摆线轮传递总力矩", CycloidPin1Path), pinionTotalTorque);

            // 3) Gear pair teeth: sun/planet gear pages are sources for root teeth counts.
            double sunTeeth = CanonicalSource(model, InvSunPath, "齿数", RootPath, "太阳轮齿数", fresh);
            SetDouble(GetRequiredDouble(sunDict, "齿数", InvSunPath), sunTeeth);
            SetDouble(GetRequiredDouble(rootDict, "太阳轮齿数", RootPath), sunTeeth);

            double planetTeeth = CanonicalSource(model, InvPlanetPath, "齿数", RootPath, "行星轮齿数", fresh);
            SetDouble(GetRequiredDouble(planetDict, "齿数", InvPlanetPath), planetTeeth);
            SetDouble(GetRequiredDouble(rootDict, "行星轮齿数", RootPath), planetTeeth);

            // 4) Output bindings: root drives torque/pinion totals; torque drives main speed.
            double sunSpeed = CanonicalSource(model, RootPath, "太阳轮转速", InvTorquePath, "转速", fresh);
            SetDouble(GetRequiredDouble(rootDict, "太阳轮转速", RootPath), sunSpeed);
            SetDouble(GetRequiredDouble(torqueDict, "转速", InvTorquePath), sunSpeed);
            SetDouble(GetRequiredDouble(mainDict, "轴承转速", MainBearingPath), sunSpeed);

            double sunTorque = CanonicalSource(model, RootPath, "太阳轮力矩", InvTorquePath, "扭矩", fresh);
            SetDouble(GetRequiredDouble(rootDict, "太阳轮力矩", RootPath), sunTorque);
            SetDouble(GetRequiredDouble(torqueDict, "扭矩", InvTorquePath), sunTorque);

            // 5) Cross-component bindings: drawer sources drive main bearing/root targets.
            double allowBending = CanonicalSource(model, ShaftDrawerPath, "许用弯曲正应力", MainBearingPath, "主轴许用弯曲正应力", fresh);
            SetDouble(GetRequiredDouble(shaftDrawerDict, "许用弯曲正应力", ShaftDrawerPath), allowBending);
            SetDouble(GetRequiredDouble(mainDict, "主轴许用弯曲正应力", MainBearingPath), allowBending);

            double allowShear = CanonicalSource(model, ShaftDrawerPath, "许用剪应力", MainBearingPath, "主轴许用剪应力", fresh);
            SetDouble(GetRequiredDouble(shaftDrawerDict, "许用剪应力", ShaftDrawerPath), allowShear);
            SetDouble(GetRequiredDouble(mainDict, "主轴许用剪应力", MainBearingPath), allowShear);

            double bearingLife = CanonicalSource(model, ShaftDrawerPath, "轴承设计寿命", MainBearingPath, "轴承设计寿命", fresh);
            SetDouble(GetRequiredDouble(shaftDrawerDict, "轴承设计寿命", ShaftDrawerPath), bearingLife);
            SetDouble(GetRequiredDouble(mainDict, "轴承设计寿命", MainBearingPath), bearingLife);

            double outTorque = CanonicalSource(model, GearDrawerPath, "减速器输出力矩", RootPath, "减速器输出力矩", fresh);
            SetDouble(GetRequiredDouble(gearDrawerDict, "减速器输出力矩", GearDrawerPath), outTorque);
            SetDouble(GetRequiredDouble(rootDict, "减速器输出力矩", RootPath), outTorque);

            double outRpm = CanonicalSource(model, GearDrawerPath, "减速器输出转速", RootPath, "减速器输出转速", fresh);
            SetDouble(GetRequiredDouble(gearDrawerDict, "减速器输出转速", GearDrawerPath), outRpm);
            SetDouble(GetRequiredDouble(rootDict, "减速器输出转速", RootPath), outRpm);

            // ---- Re-establish bindings in the same order as the model constructors. ----

            // InvGear pair
            foreach (string key in sInvGearSharedKeys)
            {
                GetRequiredDouble(sunDict, key, InvSunPath).SetDataBingingToTANDouble(
                    GetRequiredDouble(planetDict, key, InvPlanetPath));
            }
            BindingOperations.SetBinding(
                GetRequiredDouble(planetDict, "旋向", InvPlanetPath),
                CTANDouble.ValueProperty,
                new Binding("Value")
                {
                    Source = GetRequiredDouble(sunDict, "旋向", InvSunPath),
                    Mode = BindingMode.TwoWay,
                    Converter = CTANConverter.sReverseSignConverter,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });

            // Cycloid pair: pinion[1] -> pinion[0]
            foreach (string key in sCycloidSharedKeys)
            {
                GetRequiredDouble(pin1Dict, key, CycloidPin1Path).SetDataBingingToTANDouble(
                    GetRequiredDouble(pin0Dict, key, CycloidPin0Path));
            }
            // pinion[0] -> gear teeth (+1)
            BindingOperations.SetBinding(
                GetRequiredDouble(cycloidGearDict, "齿数", CycloidGearPath),
                CTANDouble.ValueProperty,
                new Binding("Value")
                {
                    Source = GetRequiredDouble(pin0Dict, "齿数", CycloidPin0Path),
                    Mode = BindingMode.TwoWay,
                    Converter = CTANConverter.sCycloidTeethNumberConverter,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });
            // gear -> pinion[1] for use factor/elastic modulus
            foreach (string key in new[] { "使用系数", "弹性模量" })
            {
                GetRequiredDouble(cycloidGearDict, key, CycloidGearPath).SetDataBingingToTANDouble(
                    GetRequiredDouble(pin1Dict, key, CycloidPin1Path));
            }

            // RVSet input tooth-count bindings
            GetRequiredDouble(sunDict, "齿数", InvSunPath).SetDataBingingToTANDouble(
                GetRequiredDouble(rootDict, "太阳轮齿数", RootPath));
            GetRequiredDouble(planetDict, "齿数", InvPlanetPath).SetDataBingingToTANDouble(
                GetRequiredDouble(rootDict, "行星轮齿数", RootPath));
            GetRequiredDouble(pin1Dict, "齿数", CycloidPin1Path).SetDataBingingToTANDouble(
                GetRequiredDouble(rootDict, "摆线轮齿数", RootPath));
            GetRequiredDouble(cycloidGearDict, "齿数", CycloidGearPath).SetDataBingingToTANDouble(
                GetRequiredDouble(rootDict, "针轮齿数", RootPath));

            // RVSet output bindings
            GetRequiredDouble(rootDict, "太阳轮转速", RootPath).SetDataBingingToTANDoubleOneWay(
                GetRequiredDouble(torqueDict, "转速", InvTorquePath));
            GetRequiredDouble(rootDict, "太阳轮力矩", RootPath).SetDataBingingToTANDoubleOneWay(
                GetRequiredDouble(torqueDict, "扭矩", InvTorquePath));
            GetRequiredDouble(rootDict, "摆线轮力矩", RootPath).SetDataBingingToTANDoubleOneWay(
                GetRequiredDouble(pin1Dict, "摆线轮传递总力矩", CycloidPin1Path));
            GetRequiredDouble(torqueDict, "转速", InvTorquePath).SetDataBingingToTANDouble(
                GetRequiredDouble(mainDict, "轴承转速", MainBearingPath));

            // Cross-component bindings
            GetRequiredDouble(shaftDrawerDict, "许用弯曲正应力", ShaftDrawerPath).SetDataBingingToTANDouble(
                GetRequiredDouble(mainDict, "主轴许用弯曲正应力", MainBearingPath));
            GetRequiredDouble(shaftDrawerDict, "许用剪应力", ShaftDrawerPath).SetDataBingingToTANDouble(
                GetRequiredDouble(mainDict, "主轴许用剪应力", MainBearingPath));
            GetRequiredDouble(shaftDrawerDict, "轴承设计寿命", ShaftDrawerPath).SetDataBingingToTANDouble(
                GetRequiredDouble(mainDict, "轴承设计寿命", MainBearingPath));
            GetRequiredDouble(gearDrawerDict, "减速器输出力矩", GearDrawerPath).SetDataBingingToTANDouble(
                GetRequiredDouble(rootDict, "减速器输出力矩", RootPath));
            GetRequiredDouble(gearDrawerDict, "减速器输出转速", GearDrawerPath).SetDataBingingToTANDouble(
                GetRequiredDouble(rootDict, "减速器输出转速", RootPath));
        }

        private static void VerifySharedBindings(CTANRVSet root)
        {
            CTANDict rootDict = root.mDataStorageDict;
            CTANInvGearPair invPair = root.mInvGearPair;
            CTANDict sunDict = invPair.mGears[0].mDataStorageDict;
            CTANDict planetDict = invPair.mGears[1].mDataStorageDict;
            CTANDict torqueDict = invPair.mTorque.mDataStorageDict;
            CTANCycloidGearPair cycloidPair = root.mCycloidGearPair;
            CTANDict pin0Dict = cycloidPair.mCycloidPinionList[0].mDataStorageDict;
            CTANDict pin1Dict = cycloidPair.mCycloidPinionList[1].mDataStorageDict;
            CTANDict cycloidGearDict = cycloidPair.mGear.mDataStorageDict;
            CTANDict mainDict = root.mMainBearing.mDataStorageDict;
            CTANDict shaftDrawerDict = root.mSetShaftContentDrawer.mDataStorageDict;
            CTANDict gearDrawerDict = root.mSetGearContentDrawer.mDataStorageDict;

            void Expect(CTANDouble target, CTANDouble source, string label)
            {
                BindingExpression? expression = BindingOperations.GetBindingExpression(target, CTANDouble.ValueProperty);
                if (expression?.ParentBinding == null)
                    throw new InvalidOperationException($"共享关系未恢复（缺少绑定）：{label}");
                if (!ReferenceEquals(expression.ParentBinding.Source, source))
                    throw new InvalidOperationException($"共享关系未恢复（绑定来源不匹配）：{label}");
            }

            foreach (string key in sInvGearSharedKeys)
                Expect(GetRequiredDouble(planetDict, key, InvPlanetPath), GetRequiredDouble(sunDict, key, InvSunPath), $"invGearPair.planet.{key}");
            Expect(GetRequiredDouble(planetDict, "旋向", InvPlanetPath), GetRequiredDouble(sunDict, "旋向", InvSunPath), "invGearPair.planet.旋向");

            foreach (string key in sCycloidSharedKeys)
                Expect(GetRequiredDouble(pin0Dict, key, CycloidPin0Path), GetRequiredDouble(pin1Dict, key, CycloidPin1Path), $"cycloidGearPair.pinion0.{key}");
            Expect(GetRequiredDouble(pin1Dict, "使用系数", CycloidPin1Path), GetRequiredDouble(cycloidGearDict, "使用系数", CycloidGearPath), "cycloidGearPair.pinion1.使用系数");
            Expect(GetRequiredDouble(pin1Dict, "弹性模量", CycloidPin1Path), GetRequiredDouble(cycloidGearDict, "弹性模量", CycloidGearPath), "cycloidGearPair.pinion1.弹性模量");
            Expect(GetRequiredDouble(pin1Dict, "摆线轮传递总力矩", CycloidPin1Path), GetRequiredDouble(rootDict, "摆线轮力矩", RootPath), "cycloidGearPair.pinion1.摆线轮传递总力矩");
            Expect(GetRequiredDouble(cycloidGearDict, "齿数", CycloidGearPath), GetRequiredDouble(pin0Dict, "齿数", CycloidPin0Path), "cycloidGearPair.gear.齿数");

            Expect(GetRequiredDouble(rootDict, "太阳轮齿数", RootPath), GetRequiredDouble(sunDict, "齿数", InvSunPath), "root.太阳轮齿数");
            Expect(GetRequiredDouble(rootDict, "行星轮齿数", RootPath), GetRequiredDouble(planetDict, "齿数", InvPlanetPath), "root.行星轮齿数");
            Expect(GetRequiredDouble(rootDict, "摆线轮齿数", RootPath), GetRequiredDouble(pin1Dict, "齿数", CycloidPin1Path), "root.摆线轮齿数");
            Expect(GetRequiredDouble(rootDict, "针轮齿数", RootPath), GetRequiredDouble(cycloidGearDict, "齿数", CycloidGearPath), "root.针轮齿数");

            Expect(GetRequiredDouble(torqueDict, "转速", InvTorquePath), GetRequiredDouble(rootDict, "太阳轮转速", RootPath), "invGearPair.torque.转速");
            Expect(GetRequiredDouble(torqueDict, "扭矩", InvTorquePath), GetRequiredDouble(rootDict, "太阳轮力矩", RootPath), "invGearPair.torque.扭矩");
            Expect(GetRequiredDouble(mainDict, "轴承转速", MainBearingPath), GetRequiredDouble(torqueDict, "转速", InvTorquePath), "mainBearing.轴承转速");

            Expect(GetRequiredDouble(mainDict, "主轴许用弯曲正应力", MainBearingPath), GetRequiredDouble(shaftDrawerDict, "许用弯曲正应力", ShaftDrawerPath), "mainBearing.主轴许用弯曲正应力");
            Expect(GetRequiredDouble(mainDict, "主轴许用剪应力", MainBearingPath), GetRequiredDouble(shaftDrawerDict, "许用剪应力", ShaftDrawerPath), "mainBearing.主轴许用剪应力");
            Expect(GetRequiredDouble(mainDict, "轴承设计寿命", MainBearingPath), GetRequiredDouble(shaftDrawerDict, "轴承设计寿命", ShaftDrawerPath), "mainBearing.轴承设计寿命");

            Expect(GetRequiredDouble(rootDict, "减速器输出力矩", RootPath), GetRequiredDouble(gearDrawerDict, "减速器输出力矩", GearDrawerPath), "root.减速器输出力矩");
            Expect(GetRequiredDouble(rootDict, "减速器输出转速", RootPath), GetRequiredDouble(gearDrawerDict, "减速器输出转速", GearDrawerPath), "root.减速器输出转速");
        }

        // ---------------------------------------------------------------------
        // Shared value helpers
        // ---------------------------------------------------------------------

        private static double CanonicalStrictSource(
            ParsedProject model,
            string sourcePath,
            string sourceKey,
            Dictionary<string, Dictionary<string, double>> fresh)
        {
            if (TryGetDocumentValue(model, sourcePath, sourceKey, out double value))
                return value;
            return GetFreshValue(fresh, sourcePath, sourceKey);
        }

        private static double CanonicalSource(
            ParsedProject model,
            string sourcePath,
            string sourceKey,
            string targetPath,
            string targetKey,
            Dictionary<string, Dictionary<string, double>> fresh)
        {
            if (TryGetDocumentValue(model, sourcePath, sourceKey, out double sourceValue))
                return sourceValue;
            if (TryGetDocumentValue(model, targetPath, targetKey, out double targetValue))
                return targetValue;
            return GetFreshValue(fresh, sourcePath, sourceKey);
        }

        private static double CanonicalDirection(
            ParsedProject model,
            string sunPath,
            string planetPath,
            Dictionary<string, Dictionary<string, double>> fresh)
        {
            if (TryGetDocumentValue(model, sunPath, "旋向", out double sunValue))
                return sunValue;
            if (TryGetDocumentValue(model, planetPath, "旋向", out double planetValue))
                return -planetValue;
            return GetFreshValue(fresh, sunPath, "旋向");
        }

        private static bool TryGetDocumentValue(ParsedProject model, string path, string key, out double value)
        {
            value = 0;
            if (!model.KnownPages.TryGetValue(path, out ProjectPageDescriptor? desc))
                return false;
            if (!desc.Values.TryGetValue(key, out JToken? token))
                return false;
            value = ReadDoubleToken(token, $"文档页面 {path} 参数 '{key}'");
            return true;
        }

        private static double GetFreshValue(
            Dictionary<string, Dictionary<string, double>> fresh,
            string path,
            string key)
        {
            if (!fresh.TryGetValue(path, out Dictionary<string, double>? dict) || !dict.TryGetValue(key, out double value))
                throw new InvalidOperationException($"fresh root 缺少关键共享参数 {path}.{key}。");
            return value;
        }

        private static CTANDouble GetRequiredDouble(CTANDict dict, string key, string context)
        {
            if (!dict.TryGetValue(key, out CTANDouble? value) || value == null)
                throw new InvalidOperationException($"{context} 缺少参数 {key}。");
            return value;
        }

        private static void SetDouble(CTANDouble target, double value)
        {
            target.SetCurrentValue(CTANDouble.ValueProperty, value);
        }

        private static IEnumerable<string> EnumerateKnownPageOrder(ParsedProject project)
        {
            List<string> fixedOrder = new List<string>
            {
                RootPath, InvPairPath, InvSunPath, InvPlanetPath, InvTorquePath,
                CycloidPairPath, CycloidGearPath, CycloidPin0Path, CycloidPin1Path,
                CycloidSlew0Path, CycloidSlew1Path,
                ShaftSystemPath, CrankShaftPath, MainBearingPath,
                GearDrawerPath, ShaftDrawerPath
            };
            foreach (string path in fixedOrder)
            {
                if (project.KnownPages.ContainsKey(path))
                    yield return path;
            }

            foreach (string listKey in sDynamicListKeys)
            {
                foreach (string path in project.DynamicLists[listKey])
                {
                    if (project.KnownPages.ContainsKey(path))
                        yield return path;
                }
            }

            // Any fixed descriptors not in the standard order (e.g. extra fixed array index)
            // are still applied deterministically.
            foreach (string path in project.KnownPages.Keys.OrderBy(p => p, StringComparer.Ordinal))
            {
                if (fixedOrder.Contains(path, StringComparer.Ordinal))
                    continue;
                if (project.KnownPages[path].IsDynamic)
                    continue;
                yield return path;
            }
        }

        // ---------------------------------------------------------------------
        // Path / type helpers
        // ---------------------------------------------------------------------

        private static bool TryClassifyKnownPagePath(string path, out bool isDynamic)
        {
            if (IsKnownFixedPath(path))
            {
                isDynamic = false;
                return true;
            }
            if (TryGetDynamicListKeyForPath(path, out _))
            {
                isDynamic = true;
                return true;
            }
            isDynamic = false;
            return false;
        }

        private static bool TryGetDynamicListKeyForPath(string path, out string listKey)
        {
            foreach (string key in sDynamicListKeys)
            {
                if (TryParseIndexedPath(path, key, out _))
                {
                    listKey = key;
                    return true;
                }
            }
            listKey = string.Empty;
            return false;
        }

        private static bool IsKnownFixedPath(string path)
        {
            switch (path)
            {
                case RootPath:
                case InvPairPath:
                case InvSunPath:
                case InvPlanetPath:
                case InvTorquePath:
                case CycloidPairPath:
                case CycloidGearPath:
                case CycloidPin0Path:
                case CycloidPin1Path:
                case CycloidSlew0Path:
                case CycloidSlew1Path:
                case ShaftSystemPath:
                case CrankShaftPath:
                case MainBearingPath:
                case GearDrawerPath:
                case ShaftDrawerPath:
                    return true;
            }
            if (TryParseIndexedPath(path, "invGearPair.gears", out _)
                || TryParseIndexedPath(path, "cycloidGearPair.pinions", out _)
                || TryParseIndexedPath(path, "cycloidGearPair.slewingBearings", out _))
                return true;
            return false;
        }

        private static bool TryParseIndexedPath(string path, string prefix, out int index)
        {
            index = -1;
            string start = prefix + "[";
            if (!path.StartsWith(start, StringComparison.Ordinal) || !path.EndsWith("]", StringComparison.Ordinal))
                return false;
            string digits = path.Substring(start.Length, path.Length - start.Length - 1);
            if (digits.Length == 0 || !digits.All(char.IsDigit))
                return false;
            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out index) || index < 0)
                return false;
            return true;
        }

        private static int ParseIndexFromPath(string path)
        {
            if (TryGetDynamicListKeyForPath(path, out string listKey)
                && TryParseIndexedPath(path, listKey, out int index))
                return index;
            throw new InvalidDataException($"无法从路径解析索引：{path}");
        }

        private static Type ExpectedTypeForKnownPath(string path)
        {
            if (TryGetDynamicListKeyForPath(path, out string listKey))
                return ExpectedTypeForDynamicList(listKey);

            if (TryParseIndexedPath(path, "invGearPair.gears", out _))
                return typeof(CTANInvGear);
            if (TryParseIndexedPath(path, "cycloidGearPair.pinions", out _))
                return typeof(CTANCycloidPinion);
            if (TryParseIndexedPath(path, "cycloidGearPair.slewingBearings", out _))
                return typeof(CTANSlewingBearing);

            switch (path)
            {
                case RootPath: return typeof(CTANRVSet);
                case InvPairPath: return typeof(CTANInvGearPair);
                case InvSunPath:
                case InvPlanetPath: return typeof(CTANInvGear);
                case InvTorquePath: return typeof(CTANTorque);
                case CycloidPairPath: return typeof(CTANCycloidGearPair);
                case CycloidGearPath: return typeof(CTANCycloidGear);
                case ShaftSystemPath: return typeof(CTANCrankShaftSystem);
                case CrankShaftPath: return typeof(CTANCrankShaft);
                case MainBearingPath: return typeof(CTANMainBearing);
                case GearDrawerPath: return typeof(SetGearContentDrawer);
                case ShaftDrawerPath: return typeof(SetShaftContentDrawer);
            }
            throw new NotSupportedException($"未知固定页面路径：{path}");
        }

        private static Type ExpectedTypeForDynamicList(string listKey)
        {
            switch (listKey)
            {
                case CrankBearingsList:
                case MainBearingsList:
                    return typeof(CTANBearing);
                case CrankCycloidPinionsList:
                    return typeof(CTANCycloidPinion);
                case CrankCycloidSlewingList:
                    return typeof(CTANSlewingBearing);
                case CrankGearsList:
                    return typeof(CTANInvGear);
            }
            throw new NotSupportedException($"未知动态列表：{listKey}");
        }

        private static bool PageTypeMatches(string pageType, Type expectedType)
        {
            return string.Equals(pageType, expectedType.FullName, StringComparison.Ordinal)
                || string.Equals(pageType, expectedType.Name, StringComparison.Ordinal);
        }

        private static Type ResolveTypeByShortName(string name)
        {
            Type? type = typeof(CTANRVSet).Assembly.GetType("RVReducerDesignApp." + name, throwOnError: false)
                ?? typeof(CTANRVSet).Assembly.GetTypes().FirstOrDefault(t => t.Name == name);
            if (type == null)
                throw new NotSupportedException($"无法解析页面类型名称：{name}");
            return type;
        }

        private static string? GetFixedTreeParentPath(string path)
        {
            if (TryParseIndexedPath(path, "invGearPair.gears", out _))
                return InvPairPath;
            if (TryParseIndexedPath(path, "cycloidGearPair.pinions", out _))
                return CycloidPairPath;
            if (TryParseIndexedPath(path, "cycloidGearPair.slewingBearings", out int slewIndex))
                return $"cycloidGearPair.pinions[{slewIndex}]";
            switch (path)
            {
                case RootPath:
                case GearDrawerPath:
                case ShaftDrawerPath:
                    return null;
                case InvPairPath:
                case CycloidPairPath:
                case ShaftSystemPath:
                case MainBearingPath:
                    return RootPath;
                case InvSunPath:
                case InvPlanetPath:
                case InvTorquePath:
                    return InvPairPath;
                case CycloidGearPath:
                    return CycloidPairPath;
                case CrankShaftPath:
                    return ShaftSystemPath;
            }
            return null;
        }

        private static bool SupportsCanvasGraphic(string path)
        {
            Type type = ExpectedTypeForKnownPath(path);
            return typeof(CTANBearing).IsAssignableFrom(type)
                || type == typeof(CTANInvGear)
                || type == typeof(CTANCycloidPinion);
        }

        // ---------------------------------------------------------------------
        // Shaft helpers
        // ---------------------------------------------------------------------

        private static void ValidateShaftToken(JToken token, string context, List<string> warnings)
        {
            _ = DeserializeShaftToken(token, context, warnings);
        }

        private static Shaft? DeserializeShaftToken(JToken? token, string context, List<string>? warnings)
        {
            if (token == null || token.Type == JTokenType.Null)
                return null;
            if (token is not JObject shaftObject)
                throw new InvalidDataException($"{context} 必须是对象或 null。");

            JObject cleaned = (JObject)shaftObject.DeepClone();
            StripRuntimeFields(cleaned);
            Shaft? shaft;
            try
            {
                shaft = cleaned.ToObject<Shaft>(JsonSerializer.Create(sReadSettings));
            }
            catch (Exception ex) when (ex is JsonException || ex is InvalidCastException || ex is FormatException || ex is OverflowException)
            {
                throw new InvalidDataException($"{context} 轴数据无效：{ex.Message}", ex);
            }
            if (shaft == null)
                throw new InvalidDataException($"{context} 轴数据为空。");
            NormalizeShaft(shaft, context, warnings);
            return shaft;
        }

        private static void StripRuntimeFields(JToken token)
        {
            if (token is JObject obj)
            {
                foreach (string name in new[] { "FillShape", "CanvasGraphic", "componentDict" })
                {
                    if (obj.TryGetValue(name, out JToken? value))
                        value.Parent?.Remove();
                }
                foreach (JToken child in obj.Properties().Select(p => p.Value).ToList())
                    StripRuntimeFields(child);
            }
            else if (token is JArray array)
            {
                foreach (JToken child in array)
                    StripRuntimeFields(child);
            }
        }

        private static void NormalizeShaft(Shaft shaft, string context, List<string>? warnings)
        {
            shaft.OriginalAxisSections ??= new List<DrawAxisDimension>();
            shaft.AxisSections ??= new List<DrawAxisDimension>();
            shaft.Bearings ??= new List<DrawBearing>();
            shaft.Gears ??= new List<DrawGear>();
            shaft.CycloidWheels ??= new List<DrawCycloidWheel>();

            if (shaft.OriginalAxisSections.Count == 0 && shaft.AxisSections.Count > 0)
            {
                List<DrawAxisDimension> migrated = new List<DrawAxisDimension>(shaft.AxisSections.Count);
                for (int i = 0; i < shaft.AxisSections.Count; i++)
                {
                    DrawAxisDimension source = shaft.AxisSections[i]
                        ?? throw new InvalidDataException($"{context}.AxisSections[{i}] 为空。");
                    DrawAxisDimension clone = CloneAxisSection(source);
                    clone.BaseIndex = i;
                    clone.OriginalIndex = i;
                    clone.FillShape = null!;
                    migrated.Add(clone);
                }
                shaft.OriginalAxisSections = migrated;
                warnings?.Add($"{context} 缺少 OriginalAxisSections，已由 AxisSections 深克隆补齐（{migrated.Count} 段）；原 JSON 保持不变。");
            }

            ValidateAxisList(shaft.OriginalAxisSections, context + ".OriginalAxisSections");
            ValidateAxisList(shaft.AxisSections, context + ".AxisSections");
            for (int i = 0; i < shaft.Bearings.Count; i++)
            {
                if (shaft.Bearings[i] == null)
                    throw new InvalidDataException($"{context}.Bearings[{i}] 为空。");
                shaft.Bearings[i].FillShape = null!;
            }
            for (int i = 0; i < shaft.Gears.Count; i++)
            {
                if (shaft.Gears[i] == null)
                    throw new InvalidDataException($"{context}.Gears[{i}] 为空。");
                shaft.Gears[i].FillShape = null!;
            }
            for (int i = 0; i < shaft.CycloidWheels.Count; i++)
            {
                if (shaft.CycloidWheels[i] == null)
                    throw new InvalidDataException($"{context}.CycloidWheels[{i}] 为空。");
                shaft.CycloidWheels[i].FillShape = null!;
            }
        }

        private static void ValidateAxisList(List<DrawAxisDimension> sections, string context)
        {
            for (int i = 0; i < sections.Count; i++)
            {
                if (sections[i] == null)
                    throw new InvalidDataException($"{context}[{i}] 为空。");
                sections[i].FillShape = null!;
            }
        }

        private static DrawAxisDimension CloneAxisSection(DrawAxisDimension original)
        {
            return new DrawAxisDimension
            {
                BaseInnerDiameter = original.BaseInnerDiameter,
                BaseOuterDiameter = original.BaseOuterDiameter,
                BaseWidth = original.BaseWidth,
                BaseOffsetX = original.BaseOffsetX,
                BaseFace = original.BaseFace,
                BaseIndex = original.BaseIndex,
                BaseOffsetY = original.BaseOffsetY,
                cPolygonType = original.cPolygonType,
                FillShape = null!,
                IsInnerTapered = original.IsInnerTapered,
                IsOuterTapered = original.IsOuterTapered,
                SmallEndInnerDiameter = original.SmallEndInnerDiameter,
                SmallEndOuterDiameter = original.SmallEndOuterDiameter,
                IsDirectionInnerLChecked = original.IsDirectionInnerLChecked,
                IsDirectionInnerRChecked = original.IsDirectionInnerRChecked,
                IsDirectionOuterLChecked = original.IsDirectionOuterLChecked,
                IsDirectionOuterRChecked = original.IsDirectionOuterRChecked,
                IsPeccentricshaft = original.IsPeccentricshaft,
                EccentricDiameter = original.EccentricDiameter,
                Phase = original.Phase,
                SectionType = original.SectionType,
                CurrentLength = original.CurrentLength,
                OriginalIndex = original.OriginalIndex
            };
        }

        private static StagedShaftState BuildStagedShaftState(ProjectShaftDocument shafts, List<string>? warnings)
        {
            StagedShaftState state = new StagedShaftState();
            if (shafts.HasExtensionShafts)
            {
                state.ShaftIdCounter = shafts.ShaftIdCounter;
                state.CurrentAllIndex = shafts.CurrentAllIndex;
                for (int i = 0; i < shafts.AllTokens.Count; i++)
                {
                    Shaft? shaft = DeserializeShaftToken(shafts.AllTokens[i], $"Shafts.All[{i}]", warnings);
                    if (shaft == null)
                        throw new InvalidDataException($"Shafts.All[{i}] 为空。");
                    state.AllShafts.Add(shaft);
                }
                if (state.CurrentAllIndex >= 0)
                {
                    if (state.CurrentAllIndex >= state.AllShafts.Count)
                        throw new InvalidDataException("Shafts.CurrentAllIndex 超出 All 列表范围。");
                    state.CurrentShaft = state.AllShafts[state.CurrentAllIndex];
                    // Validate Current token too if present.
                    if (shafts.CurrentToken != null)
                        _ = DeserializeShaftToken(shafts.CurrentToken, "Shafts.Current", null);
                }
                else if (shafts.CurrentToken != null)
                {
                    state.CurrentShaft = DeserializeShaftToken(shafts.CurrentToken, "Shafts.Current", warnings);
                }
            }
            else
            {
                state.CurrentShaft = shafts.TopLevelShaftToken != null
                    ? DeserializeShaftToken(shafts.TopLevelShaftToken, "ShaftData", warnings)
                    : null;
                state.ShaftIdCounter = state.CurrentShaft != null
                    ? Math.Max(0, state.CurrentShaft.ShaftId + 1)
                    : 0;
                state.CurrentAllIndex = -1;
            }
            return state;
        }

        private static Shaft ResolveShaftReference(StagedShaftState state, string shaftRef)
        {
            if (string.Equals(shaftRef, "current", StringComparison.Ordinal))
            {
                if (state.CurrentShaft == null)
                    throw new InvalidDataException("CanvasLink 引用了 current，但当前没有 Shaft。");
                return state.CurrentShaft;
            }
            if (shaftRef.StartsWith("all[", StringComparison.Ordinal) && shaftRef.EndsWith("]", StringComparison.Ordinal))
            {
                string digits = shaftRef.Substring(4, shaftRef.Length - 5);
                if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                    && index >= 0 && index < state.AllShafts.Count)
                {
                    return state.AllShafts[index];
                }
            }
            throw new InvalidDataException($"无法解析 ShaftRef：{shaftRef}");
        }

        private static bool IsValidShaftRef(string shaftRef)
        {
            if (string.Equals(shaftRef, "current", StringComparison.Ordinal))
                return true;
            if (shaftRef.StartsWith("all[", StringComparison.Ordinal) && shaftRef.EndsWith("]", StringComparison.Ordinal))
            {
                string digits = shaftRef.Substring(4, shaftRef.Length - 5);
                return digits.Length > 0 && digits.All(char.IsDigit)
                    && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
                    && index >= 0;
            }
            return false;
        }

        private static object ResolveShaftComponent(Shaft shaft, string kind, int index, string context)
        {
            switch (kind)
            {
                case "Bearing":
                    if (index < 0 || index >= shaft.Bearings.Count)
                        throw new InvalidDataException($"CanvasLink {context} 的 Bearing 索引 {index} 超出范围。");
                    return shaft.Bearings[index];
                case "Gear":
                    if (index < 0 || index >= shaft.Gears.Count)
                        throw new InvalidDataException($"CanvasLink {context} 的 Gear 索引 {index} 超出范围。");
                    return shaft.Gears[index];
                case "CycloidWheel":
                    if (index < 0 || index >= shaft.CycloidWheels.Count)
                        throw new InvalidDataException($"CanvasLink {context} 的 CycloidWheel 索引 {index} 超出范围。");
                    return shaft.CycloidWheels[index];
                default:
                    throw new NotSupportedException($"CanvasLink {context} 使用不支持的组件类型：{kind}");
            }
        }

        // ---------------------------------------------------------------------
        // JSON token helpers
        // ---------------------------------------------------------------------

        private static void ValidateValuesObject(JObject values, string context)
        {
            foreach (JProperty prop in values.Properties())
                _ = ReadDoubleToken(prop.Value, $"{context} 参数 '{prop.Name}'");
        }

        private static double ReadDoubleToken(JToken token, string context)
        {
            if (token == null)
                throw new InvalidDataException($"{context} 缺少数值。");
            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                try
                {
                    return Convert.ToDouble(((JValue)token).Value, CultureInfo.InvariantCulture);
                }
                catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
                {
                    throw new InvalidDataException($"{context} 不是有效数值：{token}", ex);
                }
            }
            if (token.Type == JTokenType.String)
            {
                string text = token.Value<string>() ?? string.Empty;
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                    return value;
                if (string.Equals(text, "NaN", StringComparison.OrdinalIgnoreCase))
                    return double.NaN;
                if (string.Equals(text, "Infinity", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(text, "+Infinity", StringComparison.OrdinalIgnoreCase))
                    return double.PositiveInfinity;
                if (string.Equals(text, "-Infinity", StringComparison.OrdinalIgnoreCase))
                    return double.NegativeInfinity;
                throw new InvalidDataException($"{context} 不是有效数值：'{text}'");
            }
            throw new InvalidDataException($"{context} 必须是数值或 NaN/Infinity 字符串，实际为 {token.Type}。");
        }

        private static int ReadIntToken(JToken token, string context)
        {
            if (token.Type == JTokenType.Integer)
                return checked((int)token.Value<long>());
            if (token.Type == JTokenType.Float)
            {
                double value = token.Value<double>();
                if (double.IsNaN(value) || double.IsInfinity(value) || Math.Truncate(value) != value
                    || value < int.MinValue || value > int.MaxValue)
                    throw new InvalidDataException($"{context} 必须是整数。");
                return (int)value;
            }
            throw new InvalidDataException($"{context} 必须是整数。");
        }

        private static int ReadOptionalInt(JObject obj, string name, int defaultValue, string context)
        {
            if (!obj.TryGetValue(name, out JToken? token) || token.Type == JTokenType.Null)
                return defaultValue;
            return ReadIntToken(token, $"{context}.{name}");
        }

        private static bool IsValidShaftEndRole(int role)
        {
            return role == CTANBearing.ShaftEndRoleUnspecified
                || role == CTANBearing.ShaftEndRoleLeft
                || role == CTANBearing.ShaftEndRoleRight;
        }

        private static int ReadOptionalShaftEndRole(JObject obj, string context)
        {
            if (!obj.TryGetValue("ShaftEndRole", out JToken? token) || token.Type == JTokenType.Null)
                return CTANBearing.ShaftEndRoleUnspecified;
            int role;
            try
            {
                role = ReadIntToken(token, context + ".ShaftEndRole");
            }
            catch (OverflowException ex)
            {
                throw new InvalidDataException($"{context}.ShaftEndRole 值超出范围。", ex);
            }
            if (!IsValidShaftEndRole(role))
            {
                throw new InvalidDataException(
                    $"{context}.ShaftEndRole 值 {role} 非法（仅允许 0 未指定、1 左端、2 右端）。");
            }
            return role;
        }

        private static bool ReadOptionalShaftEndReserve(JObject obj, string context)
        {
            if (!obj.TryGetValue("IsShaftReserve", out JToken? token) || token.Type == JTokenType.Null)
                return false;
            if (token.Type != JTokenType.Boolean)
                throw new InvalidDataException($"{context}.IsShaftReserve 必须是布尔值。");
            return token.Value<bool>();
        }

        private static int ReadRequiredInt(JObject obj, string name, string context)
        {
            if (!obj.TryGetValue(name, out JToken? token) || token.Type == JTokenType.Null)
                throw new InvalidDataException($"{context}.{name} 不能为空。");
            return ReadIntToken(token, $"{context}.{name}");
        }

        private static string ReadRequiredString(JObject obj, string name, string context)
        {
            if (!obj.TryGetValue(name, out JToken? token) || token.Type != JTokenType.String)
                throw new InvalidDataException($"{context}.{name} 必须是字符串。");
            string value = token.Value<string>() ?? string.Empty;
            if (value.Length == 0)
                throw new InvalidDataException($"{context}.{name} 不能为空。");
            return value;
        }

        private static string? ReadNullableString(JObject obj, string name, string context)
        {
            if (!obj.TryGetValue(name, out JToken? token) || token.Type == JTokenType.Null)
                return null;
            if (token.Type != JTokenType.String)
                throw new InvalidDataException($"{context}.{name} 必须是字符串或 null。");
            return token.Value<string>();
        }

        private static JToken NullableStringToken(string? value)
        {
            return value == null ? JValue.CreateNull() : new JValue(value);
        }

        private static string NormalizeName(string? preferred, string? fallback)
        {
            string name = (preferred ?? string.Empty).Trim();
            if (name.Length > 0)
                return name;
            name = (fallback ?? string.Empty).Trim();
            return name.Length > 0 ? name : DefaultName;
        }

        private static string NormalizeCaptureName(string name, JObject? baseRoot)
        {
            string explicitName = (name ?? string.Empty).Trim();
            if (explicitName.Length > 0)
                return explicitName;
            if (baseRoot?["RVStudioProject"] is JObject ext
                && ext.TryGetValue("Name", out JToken? token)
                && token.Type == JTokenType.String)
            {
                string? existing = token.Value<string>();
                if (!string.IsNullOrWhiteSpace(existing))
                    return existing.Trim();
            }
            return DefaultName;
        }

        private static void AddWarning(List<string> warnings, string message)
        {
            if (!warnings.Contains(message, StringComparer.Ordinal))
                warnings.Add(message);
        }
    }
}
