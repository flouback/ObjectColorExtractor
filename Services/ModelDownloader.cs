using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ObjectColorExtractor.Services;

public sealed record ModelManifest(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("totalSize")] long TotalSize,
    [property: JsonPropertyName("files")] IReadOnlyList<ModelFile> Files);

public sealed record ModelFile(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("parts")] IReadOnlyList<ModelPart> Parts);

public sealed record ModelPart(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("sha256")] string Sha256);

/// <summary>
/// Downloads the model from a static site on first use.
///
/// The site hosts the files produced by tools/publish_model.py: a manifest.json
/// plus the model files, large ones split into chunks. Files are downloaded
/// into a staging folder, every chunk and every file is checked against its
/// SHA-256, and only then is the staging folder renamed to the model folder.
/// So the model folder either is complete or does not exist.
///
/// Interrupted downloads resume: chunks already written and verified are kept.
/// This class knows nothing about the inference runtime; it only fills a folder.
/// </summary>
public sealed class ModelDownloader
{
    private const string ManifestName = "manifest.json";

    private readonly HttpClient _http;
    private readonly Uri _baseUri;
    private readonly string _modelDir;
    private readonly string _stagingDir;

    public ModelDownloader(HttpClient http, Uri baseUri, string modelDir)
    {
        _http = http;
        _baseUri = baseUri.AbsoluteUri.EndsWith('/') ? baseUri : new Uri(baseUri.AbsoluteUri + "/");
        _modelDir = modelDir;
        _stagingDir = modelDir.TrimEnd(System.IO.Path.DirectorySeparatorChar) + ".download";
    }

    /// <summary>True once a complete model is in place.</summary>
    public bool IsModelPresent => File.Exists(System.IO.Path.Combine(_modelDir, "genai_config.json"));

    public async Task<ModelManifest> GetManifestAsync(CancellationToken ct = default)
    {
        using var response = await _http.GetAsync(new Uri(_baseUri, ManifestName), ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonSerializer.DeserializeAsync<ModelManifest>(stream, cancellationToken: ct)
               ?? throw new InvalidDataException("Empty model manifest.");
    }

    /// <summary>
    /// Downloads every file in the manifest. Progress reports a value from 0 to 1.
    /// </summary>
    public async Task DownloadAsync(ModelManifest manifest, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_stagingDir);
        long total = Math.Max(1, manifest.Files.Sum(f => f.Size));
        long done = 0;

        foreach (var file in manifest.Files)
        {
            string target = SafeCombine(_stagingDir, file.Path);
            long resumed = await DownloadFileAsync(file, target, bytes =>
            {
                done += bytes;
                progress?.Report((double)done / total);
            }, ct);
            done += resumed; // bytes kept from an earlier, interrupted run
            progress?.Report((double)done / total);
        }

        // Everything verified: swap the staging folder in.
        if (Directory.Exists(_modelDir))
            Directory.Delete(_modelDir, recursive: true);
        Directory.Move(_stagingDir, _modelDir);
        progress?.Report(1);
    }

    /// <summary>
    /// Downloads one file, part by part, appending to <paramref name="target"/>.
    /// Returns the number of bytes that were already present (resumed) and so
    /// were not reported through <paramref name="onBytes"/>.
    /// </summary>
    private async Task<long> DownloadFileAsync(ModelFile file, string target, Action<long> onBytes, CancellationToken ct)
    {
        // Resume: keep only whole parts that were written before.
        long existing = File.Exists(target) ? new FileInfo(target).Length : 0;
        long keep = 0;
        int firstPart = 0;
        foreach (var part in file.Parts)
        {
            if (keep + part.Size > existing) break;
            keep += part.Size;
            firstPart++;
        }

        await using (var output = new FileStream(target, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
        {
            output.SetLength(keep);
            output.Position = keep;

            for (int i = firstPart; i < file.Parts.Count; i++)
            {
                var part = file.Parts[i];
                long start = output.Position;
                try
                {
                    await DownloadPartAsync(part, output, onBytes, ct);
                }
                catch
                {
                    // Drop the incomplete part so a retry starts at a clean boundary.
                    output.SetLength(start);
                    throw;
                }
            }
        }

        // Final check of the whole file (also covers parts kept from a previous run).
        string actual = await HashFileAsync(target, ct);
        if (!actual.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(target);
            throw new InvalidDataException($"Checksum mismatch for {file.Path}. The download was discarded; try again.");
        }

        return keep;
    }

    private async Task DownloadPartAsync(ModelPart part, Stream output, Action<long> onBytes, CancellationToken ct)
    {
        using var response = await _http.GetAsync(new Uri(_baseUri, part.Url), HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(ct);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        long received = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            hash.AppendData(buffer, 0, read);
            received += read;
            onBytes(read);
        }

        string actual = Convert.ToHexString(hash.GetHashAndReset());
        if (received != part.Size || !actual.Equals(part.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Chunk {part.Url} is corrupt or incomplete.");
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }

    /// <summary>Rejects manifest paths that try to escape the model folder.</summary>
    private static string SafeCombine(string root, string relative)
    {
        string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, relative));
        string rootFull = System.IO.Path.GetFullPath(root) + System.IO.Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootFull, StringComparison.Ordinal))
            throw new InvalidDataException($"Invalid path in manifest: {relative}");
        return full;
    }
}
