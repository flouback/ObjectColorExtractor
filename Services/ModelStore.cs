namespace ObjectColorExtractor.Services;

/// <summary>
/// Decides where the model folder lives. The choice is made at build time:
///
///   dotnet build                      -> model downloaded on first run (default)
///   dotnet build -p:BundleModel=true  -> model shipped inside the app
///
/// BundleModel=true defines the BUNDLED_MODEL symbol (see the .csproj).
///  - iOS: the files are app bundle resources and are read in place. No copy.
///  - Android: the files are APK assets. ONNX Runtime needs real files, so they
///    are copied once to app storage on first run.
/// </summary>
public sealed class ModelStore
{
    private const string MarkerFile = "genai_config.json";
    private const string BundleFolder = "model";

#if BUNDLED_MODEL
    public const bool IsBundled = true;
#else
    public const bool IsBundled = false;
#endif

    /// <summary>The folder the runtime loads the model from.</summary>
    public string ModelDir { get; } = ResolveModelDir();

    public bool IsReady => File.Exists(Path.Combine(ModelDir, MarkerFile));

    /// <summary>True when the model is bundled but still has to be copied out of the package (Android).</summary>
    public bool NeedsUnpack => IsBundled && !IsReady;

    private static string ResolveModelDir()
    {
#if BUNDLED_MODEL && IOS
        return Path.Combine(Foundation.NSBundle.MainBundle.ResourcePath, BundleFolder);
#else
        return Path.Combine(FileSystem.AppDataDirectory, BundleFolder);
#endif
    }

    /// <summary>Copies the bundled model out of the APK. Safe to call again after an interruption.</summary>
    public async Task UnpackAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
#if BUNDLED_MODEL && ANDROID
        var assets = Android.App.Application.Context.Assets!;
        string[] names = assets.List(BundleFolder) ?? [];
        string staging = ModelDir + ".unpack";
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);

        // Sizes are only known by opening each asset; stored uncompressed, so Length works.
        var sizes = names.ToDictionary(n => n, n =>
        {
            using var fd = assets.OpenFd($"{BundleFolder}/{n}");
            return fd.Length;
        });
        long total = Math.Max(1, sizes.Values.Sum()), done = 0;
        var buffer = new byte[1 << 20];

        foreach (var name in names)
        {
            await using var input = assets.Open($"{BundleFolder}/{name}");
            await using var output = File.Create(Path.Combine(staging, name));
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                progress?.Report((double)done / total);
            }
        }

        if (Directory.Exists(ModelDir))
            Directory.Delete(ModelDir, recursive: true);
        Directory.Move(staging, ModelDir);
#else
        await Task.CompletedTask;
#endif
    }
}
