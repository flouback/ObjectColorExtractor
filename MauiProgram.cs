using Microsoft.Extensions.Logging;
using ObjectColorExtractor.Services;
using ObjectColorExtractor.ViewModels;

namespace ObjectColorExtractor;

public static class MauiProgram
{
	/// <summary>
	/// Folder on your static site that holds manifest.json and the model files
	/// produced by tools/publish_model.py. Must end with '/'. Use https in production.
	/// </summary>
	public const string ModelBaseUrl = "https://flouback.com/ai/models/qwen2.5-0.5b-int4/";

	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

		// Runtime choice lives here. To switch runtimes, register a different
		// IIntentExtractor (see README.md, "Switching runtimes").
		// Where the model lives depends on the BundleModel build property (see ModelStore).
		var store = new ModelStore();
		builder.Services.AddSingleton(store);
		builder.Services.AddSingleton<IIntentExtractor>(
			_ => new OnnxGenAiExtractor(store.ModelDir, ExtractionPrompt.ChatFormat.Qwen2, FileSystem.AppDataDirectory));
		// First-run model download from your static site (runtime-independent).
		// Not used when the model is bundled.
		builder.Services.AddSingleton(_ => new ModelDownloader(
			new HttpClient { Timeout = TimeSpan.FromMinutes(10) },
			new Uri(ModelBaseUrl),
			store.ModelDir));
		builder.Services.AddSingleton<IModelProvider, ModelProvider>();
		builder.Services.AddTransient<MainViewModel>();
		builder.Services.AddTransient<MainPage>();

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
