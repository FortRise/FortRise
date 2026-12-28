using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using Microsoft.Extensions.Logging;
using Monocle;
using Nanoray.Pintail;

namespace FortRise;

internal sealed class ModOrder : IComparer<ModuleMetadata>
{
    public int Compare(ModuleMetadata x, ModuleMetadata y)
    {
        if (x.Priority > y.Priority)
        {
            return 1;
        }

        if (x.Priority < y.Priority)
        {
            return -1;
        }

        return 0;
    }
}

internal partial class ModuleManager
{
    public enum LoadError { Delayed, Failure }
    public LoadState State { get; set; }

    /// <summary>
    /// Contains a read-only access to all of the Modules.
    /// </summary>
    public ReadOnlyCollection<Mod> Modules => InternalFortModules.AsReadOnly();

    /// <summary>
    /// Contains a read-only access to all of the Mods' metadata and resource.
    /// </summary>
    public ReadOnlyCollection<IModResource> Mods => InternalMods.AsReadOnly();

    public IReadOnlyDictionary<RegistryBatchType, List<RegistryQueue>> RegistryBatches => registryBatch;

    public static ModuleManager Instance { get; private set; }
    internal List<Mod> InternalFortModules = [];
    internal List<IModResource> InternalMods = [];
    internal HashSet<ModuleMetadata> InternalModuleMetadatas = [];
    internal ModEventsManager EventsManager = new();

    // TODO: combine these into one
    internal Dictionary<string, Mod> NameToFortModule = [];
    internal Dictionary<string, IModResource> NameToMod = [];
    internal Dictionary<string, Subtexture> NameToIcon = [];
    internal Dictionary<string, bool> ActiveMods = [];
    private readonly Dictionary<string, ModuleMetadata> nameToMetadata = [];

    internal HashSet<string> BlacklistedMods;
    internal HashSet<string> DisabledMods = [];
    internal string DisabledModsPath;

    private readonly Dictionary<RegistryBatchType, List<RegistryQueue>> registryBatch = [];
    private readonly Dictionary<string, List<RegistryUnloader>> modUnloaders = [];
    private readonly Dictionary<string, IModRegistry> registries = [];
    private readonly IProxyManager<string> proxyManager;
    private readonly Dictionary<(string modTargetName, string modRequesterName), ModuleBuilder> proxyModuleBuilders = [];

    private static readonly TimeSpan NewModSettleTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HotReloadSettleTime = TimeSpan.FromMilliseconds(500);
    private readonly ConcurrentDictionary<string, DateTime> pendingNewMods = new();
    private readonly ConcurrentDictionary<string, (ModuleMetadata Metadata, DateTime LastChange)> pendingHotReloads = new();
    private readonly Dictionary<string, FileSystemWatcher> hotReloadWatchers = [];
    private readonly Dictionary<string, Action> pendingRefreshes = [];
    private FileSystemWatcher newModWatcher;
    private string watchedModsDirectory;

    private readonly List<ModuleMetadata> loadOrder = [];
    private readonly Dictionary<string, int> loadOrderIndex = [];

    private readonly Dictionary<string, List<(RegistryBatchType BatchType, RegistryQueue Queue)>> modQueues = [];
    private string registryOwner;

    private readonly ILogger logger;
    private readonly ILoggerFactory loggerFactory;
    private readonly ModFlags flags;
    private readonly ModEnvironment environment;

    internal ModuleManager(ILogger logger, ILoggerFactory factory)
    {
        Instance = this;
        flags = new ModFlags(RiseCore.IsWindows, RiseCore.IsSteam);
        environment = new ModEnvironment(
            RiseCore.FortRiseVersion,
            RiseCore.GameRootPath,
            AppDomain.CurrentDomain.BaseDirectory
        );
        this.logger = logger;
        loggerFactory = factory;

        proxyManager = new ProxyManager<string>((proxyInfo) =>
        {
            var key = (proxyInfo.Target.Context, proxyInfo.Proxy.Context);

            ref var moduleBuilder = ref CollectionsMarshal.GetValueRefOrAddDefault(proxyModuleBuilders, key, out bool exists);

            if (!exists)
            {
                string proxyAsmName =
                    $"{GetType().Namespace}.Proxies{Guid.CreateVersion7()}, Version={GetType().Assembly.GetName().Version}, Culture=neutral";
                var assemblyBuilder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(proxyAsmName), AssemblyBuilderAccess.RunAndCollect);
                moduleBuilder = assemblyBuilder.DefineDynamicModule($"{GetType().Namespace}.Proxies");
            }

            return moduleBuilder;
        },
        new()
        {
            ProxyPrepareBehavior = ProxyManagerProxyPrepareBehavior.Eager,
            ProxyObjectInterfaceMarking = ProxyObjectInterfaceMarking.IncludeProxyTargetInstance | ProxyObjectInterfaceMarking.IncludeProxyInfo,
            AccessLevelChecking = AccessLevelChecking.DisabledButOnlyAllowPublicMembers
        });
    }

    #region Mod Discovery

    internal void LoadModsFromDirectory(string modPath)
    {
        var mods = new List<ModuleMetadata>();

        foreach (var dir in Directory.GetDirectories(modPath))
        {
            if (dir.Contains("_RelinkerCache"))
            {
                continue;
            }

            if (BlacklistedMods != null && BlacklistedMods.Contains(Path.GetFileName(dir)))
            {
                logger.LogDebug("Ignored '{dir}' as it is blacklisted.", dir);
                continue;
            }

            var meta = LoadDir(dir);
            if (meta is not null)
            {
                mods.Add(meta);
            }
        }

        foreach (var file in Directory.GetFiles(modPath))
        {
            if (!file.EndsWith("zip"))
            {
                continue;
            }

            if (BlacklistedMods != null && BlacklistedMods.Contains(Path.GetFileName(file)))
            {
                logger.LogDebug("Ignored '{file}' as it is blacklisted.", file);
                continue;
            }

            var meta = LoadZip(file);
            if (meta is not null)
            {
                mods.AddRange(meta);
            }
        }

        mods.Sort(new ModOrder());
        LoadMods(mods);
    }

    private static ModuleMetadata LoadDir(string dir)
    {
        var metaPath = Path.Combine(dir, "meta.json");
        if (!File.Exists(metaPath))
        {
            return null;
        }

        var result = ModuleMetadata.ParseMetadata(dir, metaPath);
        if (!result.Check(out ModuleMetadata moduleMetadata, out string error))
        {
            ErrorPanel.StoreError(error);
            Logger.Error(error);
            return null;
        }

        return moduleMetadata;
    }

    private static List<ModuleMetadata> LoadZip(string file)
    {
        var modules = new List<ModuleMetadata>();
        using var zipFile = ZipFile.OpenRead(file);

        foreach (var entry in zipFile.Entries)
        {
            var normalizedPath = entry.FullName.Replace('\\', '/');
            if (!normalizedPath.Equals("meta.json") && !normalizedPath.EndsWith("/meta.json"))
            {
                continue;
            }

            int lastSlashIndex = normalizedPath.LastIndexOf('/');
            var rootZip = lastSlashIndex >= 0 ? normalizedPath[..lastSlashIndex] : string.Empty;

            using var memStream = entry.ExtractStream();
            var result = ModuleMetadata.ParseMetadata(file, memStream, true);

            if (result.Check(out var metadata, out string error))
            {
                metadata.RootZip = rootZip;
                modules.Add(metadata);
            }
            else
            {
                ErrorPanel.StoreError(error);
                RiseCore.logger.LogError("{error}", error);
            }
        }

        return modules;
    }

    #endregion

    #region Boot Loading

    private void LoadMods(List<ModuleMetadata> mods)
    {
        if (RiseCore.logger.IsEnabled(LogLevel.Debug))
        {
            RiseCore.logger.LogDebug("Dependency Graph: ");
            foreach (var mod in mods)
            {
                if ((mod.Dependencies is null || mod.Dependencies.Length == 0)
                    && (mod.OptionalDependencies is null || mod.OptionalDependencies.Length == 0))
                {
                    continue;
                }

                RiseCore.logger.LogDebug("{modName}", mod.Name);
                if (mod.Dependencies is not null)
                {
                    foreach (var dep in mod.Dependencies)
                    {
                        RiseCore.logger.LogDebug("- {name}::{version}", dep.Name, dep.Version);
                    }
                }
                if (mod.OptionalDependencies is not null)
                {
                    foreach (var dep in mod.OptionalDependencies)
                    {
                        RiseCore.logger.LogDebug("- {name}::{version}", dep.Name, dep.Version);
                    }
                }
            }
        }

        for (int i = mods.Count - 1; i >= 0; i -= 1)
        {
            var mod = mods[i];
            if (!IsProtected(mod) && DisabledMods.Contains(mod.Name))
            {
                logger.LogInformation("'{modName}' is disabled, skipping.", mod.Name);
                RegisterInactive(mod);
                mods.RemoveAt(i);
            }
        }

        // load mods whose required and optional dependencies are all satisfied
        LoadModsPass(mods, ignoreOptional: false, pendingOptionalFilter: null);

        // load mods ignoring optional dependencies that are not pending
        var pendingNames = new HashSet<string>(mods.Count);
        foreach (var mod in mods)
        {
            pendingNames.Add(mod.Name);
        }
        LoadModsPass(mods, ignoreOptional: false, pendingOptionalFilter: pendingNames);

        // load any remaining mods ignoring all optional dependencies
        LoadModsPass(mods, ignoreOptional: true, pendingOptionalFilter: null);

        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = mods.Count - 1; i >= 0; i -= 1)
            {
                var mod = mods[i];
                if (mod.Dependencies is null)
                {
                    continue;
                }

                bool blockedByInactive = false;
                bool missingDep = false;
                foreach (var dep in mod.Dependencies)
                {
                    if (!nameToMetadata.ContainsKey(dep.Name))
                    {
                        missingDep = true;
                        break;
                    }

                    if (!IsActive(dep.Name))
                    {
                        blockedByInactive = true;
                    }
                }

                if (!missingDep && blockedByInactive)
                {
                    RegisterInactive(mod);
                    mods.RemoveAt(i);
                    changed = true;
                }
            }
        }

        foreach (var mod in mods)
        {
            if (mod.Dependencies is null)
            {
                continue;
            }

            foreach (var dep in mod.Dependencies)
            {
                if (!CheckDependencyMetadata(dep, storeError: true))
                {
                    break;
                }
            }
        }
    }

    private void LoadModsPass(List<ModuleMetadata> mods, bool ignoreOptional, HashSet<string> pendingOptionalFilter)
    {
        bool progress = true;
        while (progress)
        {
            progress = false;
            for (int i = mods.Count - 1; i >= 0; i -= 1)
            {
                var mod = mods[i];
                bool satisfied = true;

                if (mod.Dependencies is not null)
                {
                    foreach (var dep in mod.Dependencies)
                    {
                        if (!CheckDependencyMetadata(dep, storeError: false))
                        {
                            satisfied = false;
                            break;
                        }
                    }
                }

                if (satisfied && !ignoreOptional && mod.OptionalDependencies is not null)
                {
                    foreach (var dep in mod.OptionalDependencies)
                    {
                        if (pendingOptionalFilter is not null && !pendingOptionalFilter.Contains(dep.Name))
                        {
                            continue;
                        }

                        if (!CheckDependencyMetadata(dep, storeError: false))
                        {
                            satisfied = false;
                            break;
                        }
                    }
                }

                if (!satisfied)
                {
                    continue;
                }

                mods.RemoveAt(i);
                pendingOptionalFilter?.Remove(mod.Name);
                if (LoadModSkipDependecies(mod).Check(out _, out _))
                {
                    progress = true;
                }
            }
        }
    }

    public bool CheckDependencyMetadata(ModuleMetadata metadata, bool storeError)
    {
        if (!nameToMetadata.TryGetValue(metadata.Name, out var internalMetadata))
        {
            return false;
        }

        if (!IsActive(internalMetadata.Name))
        {
            return false;
        }

        if (metadata.Version.IsSatisfiedBy(internalMetadata.Version))
        {
            return true;
        }

        if (!storeError)
        {
            return false;
        }

        string op = "^";
        switch (metadata.Version.Operator)
        {
            case "=":
                ErrorPanel.StoreError($"Dependency Version Mismatched {metadata.Name} {metadata.Version} != {internalMetadata.Version}");
                logger.LogError(
                    "Dependency Version Mismatched {modName} {modVersion} != {targetModVersion}",
                    metadata.Name, metadata.Version, internalMetadata.Version
                );
                return false;
            case ">":
                op = "<";
                break;
            case ">=":
                op = "<=";
                break;
            case "<":
            case "<=":
                op = metadata.Version.Operator;
                ErrorPanel.StoreError($"Possible mod instability with incompatible range {metadata.Name} {metadata.Version} {op} {internalMetadata.Version}");
                logger.LogError(
                    "Possible mod instability with incompatible range {modName} {modVersion} {op} {targetModVersion}",
                    metadata.Name, metadata.Version, op, internalMetadata.Version
                );
                return false;
            case "~":
                ErrorPanel.StoreError($"Outdated Minor Dependency {metadata.Name} {metadata.Version} < {internalMetadata.Version}");
                logger.LogError(
                    "Outdated Minor Dependency {modName} {modVersion} < {targetModVersion}",
                    metadata.Name, metadata.Version, internalMetadata.Version
                );
                return false;
            case "^":
                ErrorPanel.StoreError($"Outdated Major Dependency {metadata.Name} {metadata.Version} < {internalMetadata.Version}");
                logger.LogError(
                    "Outdated Major Dependency {modName} {modVersion} < {targetModVersion}",
                    metadata.Name, metadata.Version, internalMetadata.Version
                );
                return false;
            default:
                break;
        }

        ErrorPanel.StoreError($"Outdated Dependency {metadata.Name} {metadata.Version} {op} {internalMetadata.Version}");
        logger.LogError(
            "Outdated Dependency {modName} {modVersion} {op} {targetModVersion}",
            metadata.Name, metadata.Version, op, internalMetadata.Version
        );
        return false;
    }

    public Result<Unit, LoadError> LoadModSkipDependecies(ModuleMetadata metadata)
    {
        if (ActiveMods.TryGetValue(metadata.Name, out bool active) && active)
        {
            logger.LogWarning("'{modName}' is already loaded, skipping.", metadata.Name);
            return LoadError.Failure;
        }

        Assembly asm = null;
        IModContent content = new ModContent(metadata);
        IModResource modResource;
        if (!string.IsNullOrEmpty(metadata.PathZip))
        {
            modResource = !string.IsNullOrEmpty(metadata.RootZip)
                ? new ZipModResource(metadata, content, metadata.RootZip)
                : new ZipModResource(metadata, content);
        }
        else if (!string.IsNullOrEmpty(metadata.PathDirectory))
        {
            modResource = new FolderModResource(metadata, content);
        }
        else
        {
            logger.LogError("Mod named: '{modName}' not found!", metadata.Name);
            ErrorPanel.StoreError($"'{metadata.Name}' not found!");
            return LoadError.Failure;
        }

        // first load decides the position, reloads keep it
        if (loadOrderIndex.TryAdd(metadata.Name, loadOrder.Count))
        {
            loadOrder.Add(metadata);
        }

        ResourceTree.AddMod(metadata, modResource);

        if (!string.IsNullOrEmpty(metadata.DLL))
        {
            metadata.AssemblyLoadContext = new ModAssemblyLoadContext(metadata);

            using var stream = modResource.GetResource(metadata.DLL)?.Stream
                ?? throw new FileNotFoundException($"{metadata.DLL} not found on mod: '{metadata}'");

            asm = Resolver.LoadModAssembly(modResource, metadata.DLL, stream);
        }

        NameToMod[metadata.Name] = modResource;
        InsertInLoadOrder(InternalMods, modResource, static x => x.Metadata);
        InternalModuleMetadatas.Add(metadata);
        nameToMetadata[metadata.Name] = metadata;

        if (asm != null)
        {
            foreach (var t in asm.GetTypes())
            {
                if (t.BaseType != typeof(Mod))
                {
                    continue;
                }

                var modLogger = loggerFactory.CreateLogger(metadata.Name);
                var context = GetModuleContext(metadata, modLogger);
                EventsManager.ModBeforeInstantiation.Raise(null, new BeforeModInstantiationEventArgs(content, context));
                var mod = Activator.CreateInstance(t, [content, context, modLogger]) as Mod;

                mod.Meta = metadata;
                mod.ParseArgs(RiseCore.ApplicationArgs);
                mod.OnLoad?.Invoke(mod.Context);

                InsertInLoadOrder(InternalFortModules, mod, static x => x.Meta);
                NameToFortModule[metadata.Name] = mod;

                logger.LogInformation("{modName} {modVersion} has been loaded.", mod.Meta.Name, mod.Meta.Version);
                break;
            }
        }
        else
        {
            // for content mods that do not have C# Mod class
            var modLogger = loggerFactory.CreateLogger(metadata.Name);
            var context = GetModuleContext(metadata, modLogger);
            EventsManager.ModBeforeInstantiation.Raise(null, new BeforeModInstantiationEventArgs(content, context));

            logger.LogInformation("{modName} {modVersion} has been loaded.", metadata.Name, metadata.Version);
        }

        ActiveMods[metadata.Name] = true;

        if (State == LoadState.Ready)
        {
            WatchForHotReload(metadata);
        }

        return new Unit();
    }

    private ModuleContext GetModuleContext(ModuleMetadata metadata, ILogger logger)
    {
        return new ModuleContext(
            AddOrGetRegistry(metadata, logger),
            new ModInterop(this, metadata, proxyManager),
            new ModEvents(metadata, EventsManager),
            flags,
            new ModStorage(metadata),
            environment,
            logger,
            new NotificationHandler(metadata),
            new LimitedHarmony(new Harmony(metadata.Name))
        );
    }

    internal void Initialize()
    {
        State = LoadState.Initialize;

        foreach (var batch in registryBatch[RegistryBatchType.Initialization])
        {
            batch.Invoke();
        }

        foreach (var fortModule in InternalFortModules)
        {
            fortModule.OnInitialize?.Invoke(fortModule.Context);
            EventsManager.ModInitialize.Raise(fortModule, fortModule.Meta);
        }

        EventsManager.ModLoadStateFinished.Raise(null, LoadState.Initialize);

        LogPatches();
    }

    internal FortRiseModule CreateFortRiseModule()
    {
        var fortRiseMetadata = new ModuleMetadata()
        {
            Name = "FortRise",
            Version = RiseCore.FortRiseVersion,
        };

        var module = new FortRiseModule(new ModContent(fortRiseMetadata), GetModuleContext(fortRiseMetadata, logger), logger);
        InternalFortModules.Add(module);
        InternalModuleMetadatas.Add(module.Meta);
        nameToMetadata[module.Meta.Name] = module.Meta;

        return module;
    }

    #endregion

    #region Queries

#nullable enable
    internal ILogger? GetModLogger(string modName)
    {
        foreach (var mod in InternalFortModules)
        {
            if (mod.Meta.Name == modName)
            {
                return mod.Logger;
            }
        }

        return null;
    }

    public bool IsModLoaded(ModuleMetadata metadata)
    {
        if (metadata.Name.StartsWith("FortRise"))
        {
            return true;
        }

        return IsActive(metadata.Name);
    }

    private bool IsActive(string modName)
    {
        if (ActiveMods.TryGetValue(modName, out bool active))
        {
            return active;
        }

        // FortRise itself is never part of ActiveMods
        return modName.StartsWith("FortRise");
    }

    private static bool IsProtected(ModuleMetadata metadata) => metadata.Name.StartsWith("FortRise");

    #endregion

    #region Enable and Disable

    public void UnloadMod(ModuleMetadata metadata) => SetModsActive([], [metadata]);

    public void EnableMod(ModuleMetadata metadata) => SetModsActive([metadata], []);

    public void SetModsActive(IEnumerable<ModuleMetadata> toEnable, IEnumerable<ModuleMetadata> toDisable)
    {
        if (State != LoadState.Ready)
        {
            logger.LogWarning("Mods can only be loaded or unloaded at runtime once the game is ready.");
            return;
        }

        HashSet<string> disable = [];
        List<ModuleMetadata> roots = [];

        foreach (var metadata in toDisable)
        {
            if (!IsProtected(metadata) && IsActive(metadata.Name) && disable.Add(metadata.Name))
            {
                roots.Add(metadata);
            }
        }

        List<ModuleMetadata> enable = [];
        foreach (var metadata in toEnable)
        {
            if (!IsActive(metadata.Name) && !disable.Contains(metadata.Name))
            {
                enable.Add(metadata);
                roots.Add(metadata);
            }
        }

        if (roots.Count == 0)
        {
            return;
        }

        DisabledMods.UnionWith(disable);
        foreach (var metadata in enable)
        {
            DisabledMods.Remove(metadata.Name);
        }

        if (DisabledModsPath is not null)
        {
            try
            {
                List<string> names = [.. DisabledMods.Order()];
                File.WriteAllText(DisabledModsPath, JsonSerializer.Serialize(names));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not write the disabled mods to '{path}'.", DisabledModsPath);
            }
        }

        // Every active mod that depends on a changed mod was loaded against the old state, so rewind it too.
        var rewind = CollectActiveDependents(roots);
        UnloadInReverseOrder(rewind);
        GC.Collect();
        GC.WaitForPendingFinalizers();

        List<ModuleMetadata> toLoad = [.. enable];
        foreach (var metadata in rewind)
        {
            if (!disable.Contains(metadata.Name))
            {
                toLoad.Add(metadata);
            }
        }

        // Also re-enable inactive dependents whose dependencies are now being enabled.
        HashSet<string> visited = [.. enable.Select(x => x.Name)];
        Stack<ModuleMetadata> stack = new(enable);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            foreach (var other in loadOrder)
            {
                if (visited.Contains(other.Name) || IsActive(other.Name) || IsProtected(other)
                    || DisabledMods.Contains(other.Name) || !IsModDepends(other, current))
                {
                    continue;
                }

                visited.Add(other.Name);
                toLoad.Add(other);
                stack.Push(other);
            }
        }

        LoadInOrder(toLoad);
        RunPendingRefreshes();
    }

    internal void RequestRefresh(string key, Action refresh)
    {
        if (State == LoadState.Ready)
        {
            pendingRefreshes[key] = refresh;
        }
    }

    private void RunPendingRefreshes()
    {
        foreach (var (key, refresh) in pendingRefreshes)
        {
            try
            {
                refresh();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to refresh '{key}' after loading or unloading mods.", key);
            }
        }

        pendingRefreshes.Clear();
    }

    private void RegisterInactive(ModuleMetadata metadata)
    {
        if (loadOrderIndex.TryAdd(metadata.Name, loadOrder.Count))
        {
            loadOrder.Add(metadata);
        }

        InternalModuleMetadatas.Add(metadata);
        nameToMetadata[metadata.Name] = metadata;
        ActiveMods[metadata.Name] = false;
    }

    #endregion

    #region Hot Reload

    internal IndexReservationPool? IDReservationPool { get; private set; }

    internal void QueueHotReload(ModuleMetadata metadata)
    {
        pendingHotReloads[metadata.Name] = (metadata, DateTime.UtcNow);
    }

    internal void UpdateHotReload()
    {
        UpdateNewMods();

        if (pendingHotReloads.IsEmpty || State != LoadState.Ready)
        {
            return;
        }

        List<KeyValuePair<string, (ModuleMetadata Metadata, DateTime LastChange)>> ready = [];
        foreach (var pending in pendingHotReloads)
        {
            var (metadata, lastChange) = pending.Value;
            if (DateTime.UtcNow - lastChange < HotReloadSettleTime)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(metadata.DLL))
            {
                try
                {
                    using var stream = File.Open(Path.Combine(metadata.PathDirectory, metadata.DLL), FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (stream.Length <= 0)
                    {
                        continue;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
            }

            ready.Add(pending);
        }

        foreach (var pending in ready)
        {
            if (!pendingHotReloads.TryRemove(pending))
            {
                continue;
            }

            var metadata = pending.Value.Metadata;
            logger.LogInformation("{modName} {modVersion} hot reloading.", metadata.Name, metadata.Version);
            ReloadMod(metadata);
        }
    }

    internal void StartHotReloadWatchers()
    {
        foreach (var metadata in loadOrder)
        {
            if (IsActive(metadata.Name))
            {
                WatchForHotReload(metadata);
            }
        }
    }

    private void WatchForHotReload(ModuleMetadata metadata)
    {
        if (hotReloadWatchers.ContainsKey(metadata.Name)
            || IsProtected(metadata)
            || !string.IsNullOrEmpty(metadata.PathZip)
            || string.IsNullOrEmpty(metadata.PathDirectory)
            || !Directory.Exists(metadata.PathDirectory))
        {
            return;
        }

#pragma warning disable FR001
        if (!RiseCore.HotReloadMods && !(NameToFortModule.TryGetValue(metadata.Name, out var mod) && mod.HotReload))
        {
            return;
        }
#pragma warning restore FR001

        var watcher = new FileSystemWatcher(metadata.PathDirectory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName
                | NotifyFilters.Size | NotifyFilters.CreationTime,
        };

        void OnChange(object _, FileSystemEventArgs e)
        {
            if (!IsIgnoredHotReloadChange(e.FullPath))
            {
                QueueHotReload(metadata);
            }
        }

        watcher.Changed += OnChange;
        watcher.Created += OnChange;
        watcher.Deleted += OnChange;
        watcher.Renamed += (_, e) =>
        {
            if (!IsIgnoredHotReloadChange(e.FullPath) || !IsIgnoredHotReloadChange(e.OldFullPath))
            {
                QueueHotReload(metadata);
            }
        };
        watcher.Error += (_, _) => QueueHotReload(metadata);

        watcher.EnableRaisingEvents = true;
        hotReloadWatchers[metadata.Name] = watcher;

        logger.LogInformation("Watching '{modName}' for hot reload.", metadata.Name);
    }

    private static bool IsIgnoredHotReloadChange(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (normalized.Contains("/.git/") || normalized.EndsWith("/.git"))
        {
            return true;
        }

        var name = Path.GetFileName(normalized);
        return name.EndsWith('~') || name.StartsWith(".#")
            || name.EndsWith(".swp") || name.EndsWith(".swx") || name.EndsWith(".swo")
            || name.EndsWith(".tmp");
    }

    public void ReloadMod(ModuleMetadata metadata)
    {
        if (State != LoadState.Ready || IsProtected(metadata) || !IsActive(metadata.Name))
        {
            return;
        }

        var rewind = CollectActiveDependents([metadata]);
        LevelHotReload.BeforeUnload(rewind);

        IDReservationPool = new IndexReservationPool(rewind.Select(x => x.Name));
        try
        {
            UnloadInReverseOrder(rewind);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            LoadInOrder(rewind);
        }
        finally
        {
            var session = IDReservationPool;
            IDReservationPool = null;
            session.ReleaseUnclaimed((step, release) => TryUnloadStep(metadata, step, release));
        }

        RunPendingRefreshes();
        LevelHotReload.AfterReload();
    }

    #endregion

    #region Runtime Load and Unload

    internal void UnloadAll()
    {
        List<ModuleMetadata> active = [];
        foreach (var metadata in loadOrder)
        {
            if (!IsProtected(metadata) && IsActive(metadata.Name))
            {
                active.Add(metadata);
            }
        }

        UnloadInReverseOrder(active);
    }

    private List<ModuleMetadata> CollectActiveDependents(IEnumerable<ModuleMetadata> roots)
    {
        List<ModuleMetadata> result = [];
        HashSet<string> visited = [];
        Stack<ModuleMetadata> stack = new(roots);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!visited.Add(current.Name))
            {
                continue;
            }

            if (!IsProtected(current) && IsActive(current.Name))
            {
                result.Add(current);
            }

            foreach (var other in loadOrder)
            {
                if (!visited.Contains(other.Name) && IsActive(other.Name) && IsModDepends(other, current))
                {
                    stack.Push(other);
                }
            }
        }

        return result;
    }

    private void UnloadInReverseOrder(List<ModuleMetadata> mods)
    {
        mods.Sort((x, y) => GetLoadOrderIndex(y).CompareTo(GetLoadOrderIndex(x)));
        foreach (var metadata in mods)
        {
            NameToFortModule.TryGetValue(metadata.Name, out var mod);
            var resource = GetMod(metadata.Name);

            if (mod is not null)
            {
                TryUnloadStep(metadata, "unpatching", () => mod.Context.Harmony.UnpatchAll());
                TryUnloadStep(metadata, "OnUnload", () => mod.OnUnload?.Invoke(mod.Context));
                if (hotReloadWatchers.Remove(metadata.Name, out var watcher))
                {
                    watcher.EnableRaisingEvents = false;
                    watcher.Dispose();
                }
            }

            if (modUnloaders.Remove(metadata.Name, out var unloaders))
            {
                foreach (var unload in unloaders)
                {
                    TryUnloadStep(metadata, "detaching registry entries", unload.Unload);
                }
            }

            if (modQueues.Remove(metadata.Name, out var queues))
            {
                foreach (var (batchType, queue) in queues)
                {
                    if (registryBatch.TryGetValue(batchType, out var batch))
                    {
                        batch.Remove(queue);
                    }
                }
            }

            registries.Remove(metadata.Name);
            ModEventsManager.Instance.RemoveByMetadata(metadata);

            if (resource is not null)
            {
                ResourceTree.RemoveMod(metadata, resource);
                InternalMods.Remove(resource);
            }

            NameToMod.Remove(metadata.Name);
            NameToFortModule.Remove(metadata.Name);
            if (mod is not null)
            {
                InternalFortModules.Remove(mod);
            }

            ActiveMods[metadata.Name] = false;

            List<(string modTargetName, string modRequesterName)> toRemove = [];
            foreach (var key in proxyModuleBuilders.Keys)
            {
                if (key.modRequesterName == metadata.Name || key.modTargetName == metadata.Name)
                {
                    toRemove.Add(key);
                }
            }

            foreach (var proxyCacheRemove in toRemove)
            {
                proxyModuleBuilders.Remove(proxyCacheRemove);
            }

            PintailCache.RemoveMod(proxyManager, metadata.Name, logger);

            if (metadata.AssemblyLoadContext is not null)
            {
                metadata.AssemblyLoadContext.Dispose();
                metadata.AssemblyLoadContext.Unload();
                metadata.AssemblyLoadContext = null;
            }

            logger.LogInformation("{modName} {modVersion} has been unloaded.", metadata.Name, metadata.Version);
        }
    }

    private void LoadInOrder(List<ModuleMetadata> mods)
    {
        List<ModuleMetadata> pending = [.. mods.OrderBy(x => loadOrderIndex.TryGetValue(x.Name, out int i) ? i : int.MaxValue)];
        List<ModuleMetadata> loaded = [];

        while (pending.Count > 0)
        {
            int next = pending.FindIndex(metadata =>
                metadata.Dependencies is null || metadata.Dependencies.All(dep => CheckDependencyMetadata(dep, false)));
            if (next < 0)
            {
                break;
            }

            var metadata = pending[next];
            pending.RemoveAt(next);

            if (LoadModSkipDependecies(metadata).Check(out _, out _))
            {
                loaded.Add(metadata);
            }
        }

        foreach (var metadata in pending)
        {
            logger.LogWarning("'{modName}' was not loaded, one or more dependencies are not loaded.", metadata.Name);
        }

        if (loaded.Count == 0)
        {
            return;
        }

        var events = EventsManager;

        foreach (var metadata in loaded)
        {
            events.ModLoadStateFinished.RaiseFor(metadata, null, LoadState.Load);
        }

        foreach (var metadata in loaded)
        {
            if (!NameToIcon.ContainsKey(metadata.Name) && GetMod(metadata.Name) is { } resource)
            {
                LoadIcon(resource);
            }
        }

        var dataLoadArgs = new DataLoadEventArgs(false);
        foreach (var metadata in loaded)
        {
            events.OnBeforeDataLoad.RaiseFor(metadata, null, dataLoadArgs);
        }

        foreach (var metadata in loaded)
        {
            events.OnAfterDataLoad.RaiseFor(metadata, null, dataLoadArgs);
        }

        var game = (TowerFall.TFGame)Engine.Instance;
        foreach (var metadata in loaded)
        {
            events.GameInitialized.RaiseFor(metadata, game, game);
        }

        foreach (var metadata in loaded)
        {
            if (NameToFortModule.TryGetValue(metadata.Name, out var mod))
            {
                mod.OnInitialize?.Invoke(mod.Context);
                events.ModInitialize.Raise(mod, mod.Meta);
            }
        }

        foreach (var metadata in loaded)
        {
            events.ModLoadStateFinished.RaiseFor(metadata, null, LoadState.Initialize);
        }

        foreach (var metadata in loaded)
        {
            events.ModLoadStateFinished.RaiseFor(metadata, null, LoadState.Ready);
        }

        if (Engine.Instance.Scene is TowerFall.MainMenu menu)
        {
            var menuArgs = new MenuLoadedEventArgs(menu, false);
            foreach (var metadata in loaded)
            {
                events.GameLoaded.RaiseFor(metadata, null, menuArgs);
            }
        }
    }

    internal void LoadIcon(IModResource mod)
    {
        if (!mod.OwnedResources.TryGetValue("icon.png", out var img))
        {
            return;
        }

        using var png = img.Stream;
        var texture = new Monocle.Texture(
            Microsoft.Xna.Framework.Graphics.Texture2D.FromStream(Engine.Instance.GraphicsDevice, png));

        NameToIcon[mod.Metadata.Name] = new Subtexture(texture);
    }

    private void TryUnloadStep(ModuleMetadata metadata, string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "'{modName}' failed while {step}, continuing the unload.", metadata.Name, step);
            ErrorPanel.StoreError($"'{metadata.Name}' failed while {step}: {ex.Message}");
        }
    }

    private int GetLoadOrderIndex(ModuleMetadata metadata)
    {
        return metadata is not null && loadOrderIndex.TryGetValue(metadata.Name, out int index) ? index : -1;
    }

    private void InsertInLoadOrder<T>(List<T> list, T item, Func<T, ModuleMetadata> getMetadata)
    {
        int index = GetLoadOrderIndex(getMetadata(item));
        int at = list.Count;

        for (int i = 0; i < list.Count; i += 1)
        {
            if (GetLoadOrderIndex(getMetadata(list[i])) > index)
            {
                at = i;
                break;
            }
        }

        list.Insert(at, item);
    }

    internal void WatchForNewMods(string modsDirectory)
    {
        if (newModWatcher is not null || !Directory.Exists(modsDirectory))
        {
            return;
        }

        watchedModsDirectory = Path.GetFullPath(modsDirectory);
        newModWatcher = new FileSystemWatcher(watchedModsDirectory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };

        void OnChange(object? _, FileSystemEventArgs e)
        {
            var relative = Path.GetRelativePath(watchedModsDirectory!, e.FullPath);
            var top = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (top is "." or ".." || top.StartsWith('.') || top == "_RelinkerCache")
            {
                return;
            }

            var candidate = Path.Combine(watchedModsDirectory!, top);
            bool isZip = top.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate);
            if (isZip || Directory.Exists(candidate))
            {
                pendingNewMods[candidate] = DateTime.UtcNow;
            }
        }

        newModWatcher.Created += OnChange;
        newModWatcher.Changed += OnChange;
        newModWatcher.Renamed += OnChange;
        newModWatcher.EnableRaisingEvents = true;
    }

    private void UpdateNewMods()
    {
        if (pendingNewMods.IsEmpty || State != LoadState.Ready)
        {
            return;
        }

        List<ModuleMetadata> found = [];
        foreach (var pending in pendingNewMods)
        {
            // a new write re-adds the path, so a mod still being copied is retried once it settles
            if (DateTime.UtcNow - pending.Value < NewModSettleTime || !pendingNewMods.TryRemove(pending))
            {
                continue;
            }

            var path = pending.Key;
            var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            bool isKnown = false;
            foreach (var metadata in InternalModuleMetadatas)
            {
                var modPath = metadata.IsZipped ? metadata.PathZip : metadata.PathDirectory;
                if (!string.IsNullOrEmpty(modPath)
                    && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(modPath)), fullPath, StringComparison.Ordinal))
                {
                    isKnown = true;
                    break;
                }
            }

            if (isKnown || (BlacklistedMods?.Contains(Path.GetFileName(path)) ?? false))
            {
                continue;
            }

            List<ModuleMetadata> read;
            try
            {
                read = Directory.Exists(path)
                    ? (LoadDir(path) is { } metadata ? [metadata] : [])
                    : (File.Exists(path) ? LoadZip(path) : []);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                logger.LogDebug("Could not read '{path}' yet: {error}", path, ex.Message);
                continue;
            }

            foreach (var metadata in read)
            {
                if (nameToMetadata.ContainsKey(metadata.Name))
                {
                    logger.LogWarning("'{modName}' from '{path}' is already known, restart the game to use this copy.", metadata.Name, path);
                    continue;
                }
                found.Add(metadata);
            }
        }

        if (found.Count == 0)
        {
            return;
        }

        found.Sort(new ModOrder());
        found.Reverse();

        List<ModuleMetadata> toLoad = [];
        foreach (var metadata in found)
        {
            if (DisabledMods.Contains(metadata.Name))
            {
                RegisterInactive(metadata);
            }
            else
            {
                toLoad.Add(metadata);
            }
        }

        try
        {
            LoadInOrder(toLoad);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load newly added mods.");
        }

        foreach (var metadata in toLoad)
        {
            if (IsActive(metadata.Name))
            {
                NotificationManager.Instance.Send($"{metadata.Name} {metadata.Version} has been loaded.", NotificationType.Info, null);
            }
            else
            {
                RegisterInactive(metadata);
                NotificationManager.Instance.Send($"{metadata.Name} could not be loaded, check the logs.", NotificationType.Warning, null);
            }
        }

        RunPendingRefreshes();
    }

    #endregion

    #region Dependencies and Lookup

    internal static bool IsModDepends(ModuleMetadata mod, ModuleMetadata targetMod)
    {
        if (mod.Dependencies is null)
        {
            return false;
        }

        foreach (var dependent in mod.Dependencies)
        {
            if (dependent.Name == targetMod.Name)
            {
                return true;
            }
        }

        if (mod.OptionalDependencies != null)
        {
            foreach (var dependent in mod.OptionalDependencies)
            {
                if (dependent.Name == targetMod.Name)
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal IReadOnlyList<IModResource> GetModDependents(string modName)
    {
        List<IModResource> list = [];
        foreach (var mod in InternalMods)
        {
            var dependencies = mod.Metadata.Dependencies;
            for (int i = 0; i < dependencies?.Length; i++)
            {
                if (dependencies[i].Name == modName)
                {
                    list.Add(mod);
                    break;
                }
            }

            if (mod.Metadata.OptionalDependencies != null)
            {
                var optDependencies = mod.Metadata.OptionalDependencies;
                for (int i = 0; i < optDependencies.Length; i++)
                {
                    if (optDependencies[i].Name == modName)
                    {
                        list.Add(mod);
                        break;
                    }
                }
            }
        }

        return list;
    }

    internal IModResource? GetMod(string modName)
    {
        NameToMod.TryGetValue(modName, out IModResource? resource);
        return resource;
    }

    #endregion

    #region Registries

    internal IModRegistry? GetRegistry(string modName)
    {
        registries.TryGetValue(modName, out IModRegistry? value);
        return value;
    }

    internal IModRegistry? GetRegistry(ModuleMetadata metadata)
    {
        registries.TryGetValue(metadata.Name, out IModRegistry? value);
        return value;
    }
#nullable disable
    internal IModRegistry AddOrGetRegistry(ModuleMetadata metadata) => AddOrGetRegistry(metadata, GetModLogger(metadata.Name));

    internal IModRegistry AddOrGetRegistry(ModuleMetadata metadata, ILogger logger)
    {
        ref var registry = ref CollectionsMarshal.GetValueRefOrAddDefault(registries, metadata.Name, out bool exists);
        if (!exists)
        {
            registryOwner = metadata.Name;
            try
            {
                registry = new ModRegistry(metadata, this, logger);
            }
            finally
            {
                registryOwner = null;
            }
        }

        return registry;
    }

    private void TrackQueue(RegistryBatchType batchType, RegistryQueue queue)
    {
        if (registryOwner is null)
        {
            return;
        }

        ref var queues = ref CollectionsMarshal.GetValueRefOrAddDefault(modQueues, registryOwner, out bool exists);
        if (!exists)
        {
            queues = [];
        }

        queues.Add((batchType, queue));
    }

    internal PreparedRegistryQueue<T> CreatePrepareQueue<T>(Action<List<T>> prepare, Action<T> invoker)
        where T : class
        => CreatePrepareQueue(prepare, invoker, RegistryBatchType.Initialization);

    internal PreparedRegistryQueue<T> CreatePrepareQueue<T>(Action<List<T>> prepare, Action<T> invoker, RegistryBatchType batchType)
        where T : class
    {
        ref var col = ref CollectionsMarshal.GetValueRefOrAddDefault(registryBatch, batchType, out bool exists);
        if (!exists)
        {
            col = [];
        }

        var registryQueue = new PreparedRegistryQueue<T>(this, prepare, invoker);
        col.Add(registryQueue);
        TrackQueue(batchType, registryQueue);

        return registryQueue;
    }

    internal RegistryQueue<T> CreateQueue<T>(Action<T> invoker)
        where T : class
        => CreateQueue(invoker, RegistryBatchType.Initialization);

    internal RegistryQueue<T> CreateQueue<T>(Action<T> invoker, RegistryBatchType batchType)
        where T : class
    {
        ref var col = ref CollectionsMarshal.GetValueRefOrAddDefault(registryBatch, batchType, out bool exists);
        if (!exists)
        {
            col = [];
        }

        var registryQueue = new RegistryQueue<T>(this, invoker);
        col.Add(registryQueue);
        TrackQueue(batchType, registryQueue);

        return registryQueue;
    }

    internal RegistryQueue<T> CreateQueue<T>(ModuleMetadata metadata, Action<T> invoker, Action<T> detach)
        where T : class
        => CreateQueue(metadata, invoker, detach, RegistryBatchType.Initialization);

    internal RegistryQueue<T> CreateQueue<T>(ModuleMetadata metadata, Action<T> invoker, Action<T> detach, RegistryBatchType batchType)
        where T : class
    {
        ref var col = ref CollectionsMarshal.GetValueRefOrAddDefault(registryBatch, batchType, out bool exists);
        ref var modBatch = ref CollectionsMarshal.GetValueRefOrAddDefault(modUnloaders, metadata.Name, out bool modExists);

        if (!exists)
        {
            col = [];
        }

        if (!modExists)
        {
            modBatch = [];
        }

        var registryQueue = new RegistryQueue<T>(this, invoker);
        col.Add(registryQueue);
        TrackQueue(batchType, registryQueue);
        modBatch.Add(new RegistryUnloader<T>(detach, registryQueue));

        return registryQueue;
    }

    #endregion

    #region Diagnostics

    private void LogPatches()
    {
        if (!logger.IsEnabled(LogLevel.Debug))
        {
            return;
        }

        StringBuilder builder = new StringBuilder("\n");

        foreach (var method in Harmony.GetAllPatchedMethods())
        {
            builder.AppendLine($"\t{method.DeclaringType.FullName}/{method.Name}");
            Dictionary<string, PatchInfo> infos = [];
            var patches = Harmony.GetPatchInfo(method);

            foreach (var owner in patches.Owners)
            {
                if (owner is not null)
                {
                    infos[owner] = new PatchInfo();
                }
            }

            foreach (var prefix in patches.Prefixes)
            {
                ref var patchInfo = ref CollectionsMarshal.GetValueRefOrNullRef(infos, prefix.owner);
                if (!Unsafe.IsNullRef(ref patchInfo))
                {
                    patchInfo.Prefix = prefix.PatchMethod.ReturnType != typeof(bool);
                    patchInfo.SkippingPrefix = prefix.PatchMethod.ReturnType == typeof(bool);
                }
            }

            foreach (var postfix in patches.Postfixes)
            {
                ref var patchInfo = ref CollectionsMarshal.GetValueRefOrNullRef(infos, postfix.owner);
                if (!Unsafe.IsNullRef(ref patchInfo))
                {
                    patchInfo.Postfix = true;
                }
            }

            foreach (var transpiler in patches.Transpilers)
            {
                ref var patchInfo = ref CollectionsMarshal.GetValueRefOrNullRef(infos, transpiler.owner);
                if (!Unsafe.IsNullRef(ref patchInfo))
                {
                    patchInfo.Transpiler = true;
                }
            }

            foreach (var finalizer in patches.Finalizers)
            {
                ref var patchInfo = ref CollectionsMarshal.GetValueRefOrNullRef(infos, finalizer.owner);
                if (!Unsafe.IsNullRef(ref patchInfo))
                {
                    patchInfo.Finalizer = true;
                }
            }

            foreach (var (owner, patchInfo) in infos)
            {
                List<string> opts = new(5);
                if (patchInfo.Prefix) opts.Add("prefix");
                if (patchInfo.Postfix) opts.Add("postfix");
                if (patchInfo.Transpiler) opts.Add("transpiler");
                if (patchInfo.Finalizer) opts.Add("finalizer");
                if (patchInfo.SkippingPrefix) opts.Add("skippingPrefix");

                builder.AppendLine($"\t\t {owner} [{string.Join(',', opts)}]");
            }
        }

        logger.LogDebug("Patches from Harmony: {patches}", builder.ToString());
    }

    private record struct PatchInfo(
        bool Prefix,
        bool Postfix,
        bool Transpiler,
        bool Finalizer,
        bool SkippingPrefix = false
    );

    #endregion
}
