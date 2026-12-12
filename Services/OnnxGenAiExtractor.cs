using System.Text;
using Microsoft.ML.OnnxRuntimeGenAI;

namespace ObjectColorExtractor.Services;

/// <summary>
/// On-device extractor backed by ONNX Runtime GenAI. Loads a small instruct
/// model (e.g. Phi-3.5-mini-instruct, int4 CPU ONNX export) from a folder and
/// generates greedily, so the same sentence gives the same answer.
/// </summary>
public sealed class OnnxGenAiExtractor : IIntentExtractor, IDisposable
{
    private const int MaxNewTokens = 64;   // the answer is a tiny JSON object
    private const int ContextLength = 1024; // prompt + answer budget

    private readonly string _modelDir;
    private readonly ExtractionPrompt.ChatFormat _format;
    private readonly SemaphoreSlim _gate = new(1, 1); // one generation at a time
    private Model? _model;
    private Tokenizer? _tokenizer;
    private readonly string? _debugLogPath;

    /// <param name="modelDir">Folder containing genai_config.json and the ONNX files.</param>
    /// <param name="format">Chat template of the model.</param>
    /// <param name="debugLogDir">DEBUG builds append raw model output to last_outputs.txt here. Null: no log.</param>
    public OnnxGenAiExtractor(string modelDir, ExtractionPrompt.ChatFormat format = ExtractionPrompt.ChatFormat.Qwen2,
        string? debugLogDir = null)
    {
        _modelDir = modelDir;
        _format = format;
        _debugLogPath = debugLogDir is null ? null : Path.Combine(debugLogDir, "last_outputs.txt");
    }

    public bool IsModelAvailable =>
        File.Exists(Path.Combine(_modelDir, "genai_config.json"));

    public async Task<ExtractionResult> ExtractAsync(string sentence, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sentence))
            return new ExtractionResult(null, null);

        if (!IsModelAvailable)
            throw new FileNotFoundException(
                $"No model found in '{_modelDir}'. See README.md, section 'Getting the model'.");

        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Inference is CPU-bound and blocking; keep it off the UI thread.
            string output = await Task.Run(() => Generate(ExtractionPrompt.Build(sentence, _format), MaxNewTokens, cancellationToken), cancellationToken);
            // Keep the raw model output for troubleshooting prompt/parse issues.
            DebugLog($"{sentence}\t{output.Replace("\n", "\\n")}\n");
            var result = ExtractionPrompt.Parse(output, sentence);

            // Second pass: make sure the proposed color really is a color.
            if (result.Color is { } color)
            {
                string kind = await Task.Run(() => Generate(ExtractionPrompt.BuildColorCheck(color, _format), 4, cancellationToken), cancellationToken);
                DebugLog($"  color check '{color}': {kind}\n");
                if (!ExtractionPrompt.IsColorAnswer(kind))
                    result = result with { Color = null };
            }
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private string Generate(string prompt, int maxNewTokens, CancellationToken cancellationToken)
    {
        _model ??= new Model(_modelDir);
        _tokenizer ??= new Tokenizer(_model);

        using var sequences = _tokenizer.Encode(prompt);
        using var generatorParams = new GeneratorParams(_model);
        // Upper bound on total length (prompt + answer); the hard cap on new
        // tokens is MaxNewTokens below.
        generatorParams.SetSearchOption("max_length", ContextLength);
        generatorParams.SetSearchOption("do_sample", false); // greedy: deterministic output

        using var generator = new Generator(_model, generatorParams);
        generator.AppendTokenSequences(sequences);

        using var stream = _tokenizer.CreateStream();
        var answer = new StringBuilder();

        for (int generated = 0; generated < maxNewTokens && !generator.IsDone(); generated++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            generator.GenerateNextToken();

            // Decode only the newly generated token.
            ReadOnlySpan<int> tokens = generator.GetSequence(0);
            answer.Append(stream.Decode(tokens[^1]));
        }

        return answer.ToString();
    }

    [System.Diagnostics.Conditional("DEBUG")]
    private void DebugLog(string line)
    {
        if (_debugLogPath is not null)
            File.AppendAllText(_debugLogPath, line);
    }

    public void Dispose()
    {
        _tokenizer?.Dispose();
        _model?.Dispose();
        _gate.Dispose();
    }
}
