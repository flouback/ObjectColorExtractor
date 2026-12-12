using System.Text.Json;

namespace ObjectColorExtractor.Services;

/// <summary>
/// Runtime-independent parts of the job: the prompt sent to the model and the
/// parsing of the model's answer. Any runtime that implements IIntentExtractor
/// can reuse this.
/// </summary>
public static class ExtractionPrompt
{
    // Phi-3 / Phi-3.5 chat format. For a different model, change only this
    // template (see README, "Using a different model").
    private const string SystemMessage =
        """
        You extract two fields from a short sentence: "object" and "color".
        Reply with JSON only, in this exact shape: {"object": "...", "color": "..."}
        Use lowercase words copied from the sentence.
        "color" must be a color name such as red, blue or dark green. Languages,
        nationalities, sizes and other adjectives are not colors.
        If a field is not stated in the sentence, use an empty string. Never guess.

        Examples:
        Sentence: I want a blue square
        {"object": "square", "color": "blue"}
        Sentence: I want a brown car
        {"object": "car", "color": "brown"}
        Sentence: I want a car
        {"object": "car", "color": ""}
        Sentence: There was a man who spoke spanish
        {"object": "man", "color": ""}
        """;

    // Second, very short question: what kind of word is the proposed color?
    // A small model often labels any adjective as the color ("spanish", "big").
    // Asking it to pick a category is far more reliable than asking yes/no.
    private const string ColorCheckMessage =
        """
        What kind of word is it? Choose one:
        color, language, nationality, size, speed, material, age, feeling, other.
        Shades such as pale yellow are colors too.
        Reply with the category only.

        Word: white
        color
        Word: purple
        color
        Word: spanish
        language
        Word: big
        size
        Word: metal
        material
        """;

    /// <summary>Chat formats for the supported model families.</summary>
    public enum ChatFormat { Phi3, Qwen2 }

    /// <summary>Prompt that asks the model for the object and color.</summary>
    public static string Build(string sentence, ChatFormat format = ChatFormat.Phi3) =>
        Chat(SystemMessage, $"Sentence: {sentence.Trim()}", format);

    /// <summary>Prompt that asks the model what kind of word <paramref name="color"/> is.</summary>
    public static string BuildColorCheck(string color, ChatFormat format = ChatFormat.Phi3) =>
        Chat(ColorCheckMessage, $"Word: {color}", format);

    /// <summary>True if the model's answer to <see cref="BuildColorCheck"/> is "color".</summary>
    public static bool IsColorAnswer(string modelOutput) =>
        modelOutput.TrimStart().StartsWith("color", StringComparison.OrdinalIgnoreCase);

    private static string Chat(string system, string user, ChatFormat format) => format switch
    {
        ChatFormat.Qwen2 =>
            $"<|im_start|>system\n{system}<|im_end|>\n<|im_start|>user\n{user}<|im_end|>\n<|im_start|>assistant\n",
        _ =>
            $"<|system|>\n{system}<|end|>\n<|user|>\n{user}<|end|>\n<|assistant|>\n",
    };

    /// <summary>
    /// Parses the model output and checks it against the sentence.
    /// Small models sometimes add prose around the JSON, so we take the first {...}
    /// block. Because small models also guess, a field is kept only if its words
    /// appear in the sentence; anything else is left empty rather than guessed.
    /// (Whether the color really is a color is checked by asking the model again,
    /// see <see cref="BuildColorCheck"/>.)
    /// </summary>
    public static ExtractionResult Parse(string modelOutput, string sentence)
    {
        var raw = ParseJson(modelOutput);
        string? obj = raw.Object is { } o && AppearsIn(o, sentence) ? o : null;
        string? color = raw.Color is { } c && AppearsIn(c, sentence) ? c : null;
        return new ExtractionResult(obj, color);
    }

    /// <summary>True if every word of <paramref name="value"/> is a word of the sentence.</summary>
    private static bool AppearsIn(string value, string sentence)
    {
        var sentenceWords = new HashSet<string>(
            sentence.ToLowerInvariant().Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries));
        return value.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries).All(sentenceWords.Contains);
    }

    private static readonly char[] WordSeparators = [' ', '-', ',', '.', '!', '?', ';', ':', '"', '\''];

    /// <summary>The model's JSON answer as-is, or empty fields if there is none.</summary>
    private static ExtractionResult ParseJson(string modelOutput)
    {
        int start = modelOutput.IndexOf('{');
        int end = start < 0 ? -1 : FindMatchingBrace(modelOutput, start);
        if (end < 0)
            return new ExtractionResult(null, null);

        try
        {
            using var doc = JsonDocument.Parse(modelOutput.Substring(start, end - start + 1));
            string? obj = ReadField(doc.RootElement, "object");
            string? color = ReadField(doc.RootElement, "color");
            return new ExtractionResult(obj, color);
        }
        catch (JsonException)
        {
            return new ExtractionResult(null, null);
        }
    }

    /// <summary>
    /// Index of the '}' that closes the '{' at <paramref name="start"/>,
    /// ignoring braces inside JSON strings. Returns -1 if it never closes.
    /// </summary>
    private static int FindMatchingBrace(string text, int start)
    {
        int depth = 0;
        bool inString = false;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (c == '\\') i++;          // skip escaped character
                else if (c == '"') inString = false;
            }
            else if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return i;
        }
        return -1;
    }

    private static string? ReadField(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;

        string text = value.GetString()?.Trim().ToLowerInvariant() ?? string.Empty;
        return text.Length == 0 ? null : text;
    }
}
