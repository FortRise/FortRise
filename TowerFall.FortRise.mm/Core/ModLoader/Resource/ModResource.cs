using System;
using System.Collections.Generic;

namespace FortRise;

public abstract class ModResource : IModResource
{
    public Dictionary<string, IResourceInfo> Resources = new();
    private readonly string rootPrefix;
    private bool disposedValue;

    public ModuleMetadata Metadata { get; private set; }
    public IModContent Content { get; private set; }
    public Dictionary<string, IResourceInfo> OwnedResources => Resources;


    public ModResource(ModuleMetadata metadata, IModContent content)
    {
        Metadata = metadata;
        Content = content;
        rootPrefix = $"mod:{(metadata is not null ? metadata.Name : "::global::")}/";
    }


    public void Add(string path, IResourceInfo resource)
    {
        resource.Root = rootPrefix;

        if (Logger.Verbosity >= Logger.LogLevel.Verbose)
        {
            Logger.Verbose("[RESOURCE] Loaded On:" + rootPrefix);
            Logger.Verbose("[RESOURCE] Loaded:" + path);
        }

        if (!Resources.TryAdd(path, resource))
        {
            return;
        }

        ResourceTree.TreeMap.Add($"{rootPrefix}{path}", resource);
    }


    public abstract void Lookup(string prefix);

    protected virtual void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                DisposeInternal();
            }

            disposedValue = true;
        }
    }

    internal virtual void DisposeInternal() {}

    ~ModResource()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: false);
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
