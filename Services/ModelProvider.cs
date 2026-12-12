namespace ObjectColorExtractor.Services;

/// <summary>Combines ModelStore (where the model is) and ModelDownloader (how to fetch it).</summary>
public sealed class ModelProvider(ModelStore store, ModelDownloader downloader) : IModelProvider
{
    public ModelState State =>
        store.IsReady ? ModelState.Ready
        : store.NeedsUnpack ? ModelState.NeedsUnpack
        : ModelState.NeedsDownload;

    public Task<ModelManifest> GetManifestAsync(CancellationToken ct = default) =>
        downloader.GetManifestAsync(ct);

    public Task DownloadAsync(ModelManifest manifest, IProgress<double>? progress = null, CancellationToken ct = default) =>
        downloader.DownloadAsync(manifest, progress, ct);

    public Task UnpackAsync(IProgress<double>? progress = null, CancellationToken ct = default) =>
        store.UnpackAsync(progress, ct);
}
