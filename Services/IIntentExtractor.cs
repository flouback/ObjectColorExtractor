namespace ObjectColorExtractor.Services;

/// <summary>
/// The result of extracting fields from a sentence. A null field means
/// "not present in the sentence" (the UI shows it as empty).
/// </summary>
public sealed record ExtractionResult(string? Object, string? Color);

/// <summary>
/// The seam between the UI and whatever runs the model.
/// The app only ever talks to this interface, so the runtime can be swapped
/// (ONNX Runtime GenAI today; ONNX Runtime C API, llama.cpp, Core ML, a
/// remote endpoint for tests, etc. tomorrow) without touching the UI.
/// See README.md, "Switching runtimes".
/// </summary>
public interface IIntentExtractor
{
    Task<ExtractionResult> ExtractAsync(string sentence, CancellationToken cancellationToken = default);
}
