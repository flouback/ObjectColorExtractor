using ObjectColorExtractor.Services;

namespace ObjectColorExtractor.Tests;

/// <summary>
/// Fast tests that need no model files: they cover the checks OnnxGenAiExtractor
/// makes before it ever loads ONNX Runtime.
/// </summary>
public sealed class OnnxGenAiExtractorTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("oce-tests-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_sentence_returns_empty_result_without_a_model(string sentence)
    {
        using var extractor = new OnnxGenAiExtractor(_dir);

        var result = await extractor.ExtractAsync(sentence);

        Assert.Equal(new ExtractionResult(null, null), result);
    }

    [Fact]
    public async Task Missing_model_throws_FileNotFoundException()
    {
        using var extractor = new OnnxGenAiExtractor(_dir);

        var ex = await Assert.ThrowsAsync<FileNotFoundException>(
            () => extractor.ExtractAsync("I want a blue square"));
        Assert.Contains(_dir, ex.Message);
    }

    [Fact]
    public void IsModelAvailable_follows_genai_config_json()
    {
        using var extractor = new OnnxGenAiExtractor(_dir);
        Assert.False(extractor.IsModelAvailable);

        File.WriteAllText(Path.Combine(_dir, "genai_config.json"), "{}");
        Assert.True(extractor.IsModelAvailable);
    }
}
