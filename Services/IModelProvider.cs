namespace ObjectColorExtractor.Services;

public enum ModelState
{
    /// <summary>The model folder is complete; extraction can run.</summary>
    Ready,
    /// <summary>Download build (default): fetch the model from the static site.</summary>
    NeedsDownload,
    /// <summary>Bundled build on Android: copy the model out of the APK once.</summary>
    NeedsUnpack,
}

/// <summary>
/// Everything the UI needs to know about getting the model onto the device,
/// whether it is bundled in the app or downloaded on first run.
/// </summary>
public interface IModelProvider
{
    ModelState State { get; }
    Task<ModelManifest> GetManifestAsync(CancellationToken ct = default);
    Task DownloadAsync(ModelManifest manifest, IProgress<double>? progress = null, CancellationToken ct = default);
    Task UnpackAsync(IProgress<double>? progress = null, CancellationToken ct = default);
}
