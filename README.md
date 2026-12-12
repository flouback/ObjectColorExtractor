# ObjectColorExtractor

A small .NET MAUI app. You type a sentence, and a small language model that runs
**on the device** (ONNX Runtime GenAI, no cloud calls) returns two fields:

| Sentence              | object   | color   |
|-----------------------|----------|---------|
| I want a blue square  | square   | blue    |
| I want a brown car    | car      | brown   |
| I want a car          | car      |         |

If a field is not in the sentence, it is left empty.

A small model guesses. In tests it returned "spanish", "french" and "big" as colors.
So the answer is checked twice, with no word lists:
- In code (`ExtractionPrompt.Parse`): a field is kept only if its words appear in the sentence.
- By the model: if it proposed a color, a second short prompt asks it to classify that
  word (color, language, nationality, size, material, ...). The color is kept only if
  the answer is "color". Small models answer this category question far more reliably
  than a yes/no question (which this model answered "yes" for every word).

Known gap: words that are both a color and a material, such as "gold" and "silver",
are classified as "material" and so dropped.

Making of Video:
https://drive.google.com/file/d/1OhU3zhWT1bFQyo_0hlrWHMSD2cjx0-UD/view?usp=sharing


## Project layout

```
ObjectColorExtractor/
├── MauiProgram.cs              DI setup: picks the runtime, sets ModelBaseUrl
├── App.xaml.cs                 Starts the app with MainPage resolved from DI
├── MainPage.xaml(.cs)          The view: bindings only (download panel, entry, Extract, results)
├── ViewModels/MainViewModel.cs Page state and commands (MVVM, CommunityToolkit.Mvvm)
├── Services/
│   ├── IIntentExtractor.cs     The seam the UI depends on (interface + result record)
│   ├── ExtractionPrompt.cs     Runtime-independent: prompt text and output parsing
│   ├── OnnxGenAiExtractor.cs   ONNX Runtime GenAI implementation
│   ├── IModelProvider.cs       What the UI needs to get the model (+ ModelProvider.cs)
│   ├── ModelStore.cs           Where the model folder is (bundled or downloaded)
│   └── ModelDownloader.cs      First-run model download from a static site
├── tools/
│   ├── publish_model.py        Splits a model folder into chunks + manifest.json for hosting
│   └── eval/                   Scores the prompts on a Mac (eval.py + cases.txt)
├── tests/                      Unit tests (xUnit, plain .NET): dotnet test tests/ObjectColorExtractor.Tests
├── .github/workflows/build.yml  CI: unit tests + Android and iOS builds on push and pull request
├── AGENTS.md                   Working notes for coding agents: decisions, traps, checks
└── .claude/skills/             Agent skills: run-ios-simulator, eval-prompts, publish-model
```

No model weights are in the repo (`.gitignore` excludes `models/`, `*.onnx`, etc.).

## Prerequisites

- .NET 11 SDK with the MAUI workload (`dotnet workload install maui`)
- For Android: Android SDK platform **API 37** (the .NET 11 Android target requires it),
  installed through the SDK Manager or `sdkmanager`. You must accept the Android SDK
  licences first (`sdkmanager --licenses`).
- If your shell sets an environment variable named `device`, the Android build tries to boot
  an emulator with that name. Build with `-p:Device=` to override it, or unset the variable.
- For iOS: Xcode 27.2 (required by the .NET 11 iOS pack)
- iOS links ONNX Runtime statically. The csproj adds, for iOS only,
  `Microsoft.ML.OnnxRuntime.Extensions` (it provides `RegisterCustomOps`, which the managed
  ONNX Runtime binding calls) and the linker flags `-lsqlite3 -framework CoreML`.
- Python with `huggingface_hub` (only to download the model)

## Getting the model

The app loads a folder that contains an ONNX GenAI model (it must contain
`genai_config.json`). The default model is **Qwen2.5-0.5B-Instruct**, an int4 CPU
ONNX GenAI export (about 0.86 GB):

```bash
pip install -U huggingface_hub
huggingface-cli download hazemmabbas/Qwen2.5-0.5B-int4-block-32-acc-3-Instruct-onnx-cpu \
  --local-dir ./model-download
```

This is a third-party conversion, not an official Qwen release. Check the licence on
the model card before you ship anything with it. The earlier Phi-3.5-mini model
(about 2.6 GB) still works: pass `ExtractionPrompt.ChatFormat.Phi3` in `MauiProgram.cs`
and use a Phi model folder.

By default the app reads the model from `FileSystem.AppDataDirectory/model` (see
"Model availability: download or bundle" for the other option). In normal use it
downloads it there itself on first launch (see "Hosting the model on a static site" below).
For development you can also copy the folder in by hand:

- **Android (debug build)**: push to a temp folder, then copy inside the app sandbox:
  ```bash
  adb push ./model-download/. /data/local/tmp/model
  adb shell run-as com.companyname.objectcolorextractor sh -c \
    'mkdir -p files/model && cp -r /data/local/tmp/model/. files/model/'
  ```
  `run-as` only works on debug builds.
- **iOS simulator**: copy into the app container shown by
  `xcrun simctl get_app_container booted <bundle-id> data`, under `Library/model`
  (MAUI's `FileSystem.AppDataDirectory` on iOS is the app's `Library` folder).

If the model is missing, the app shows a download panel and keeps Extract disabled.

## Model availability: download or bundle

One build property chooses how the app gets the model. It is set at build time, so each
build does one or the other.

| `BundleModel` | What happens |
|---|---|
| `false` (default) | The app downloads the model on first run from `ModelBaseUrl` (next section). |
| `true` | The build copies the model folder into the app. No download, no network needed. |

Set it in `ObjectColorExtractor.csproj`, or per build on the command line:

```bash
dotnet build -f net11.0-ios -p:BundleModel=true
dotnet build -f net11.0-android -p:BundleModel=true -p:BundledModelDir=models/qwen2.5-0.5b-int4
```

`BundledModelDir` (default `models/qwen2.5-0.5b-int4`) is the local folder to copy. The build
fails with a clear message if it has no `genai_config.json`.

How it works (`Services/ModelStore.cs`, plus the "Model availability" block in the csproj):

- `BundleModel=true` defines the `BUNDLED_MODEL` compile symbol.
- **iOS:** the files become bundle resources in `ObjectColorExtractor.app/model/` and are
  loaded from there directly. They are not copied, so they take no extra space.
- **Android:** the files become uncompressed APK assets under `assets/model/`. ONNX Runtime
  needs real files, so on first run the app copies them to app storage, showing
  "Preparing the model". The copy goes to a temporary folder first and is renamed only
  when complete. On Android, the model is stored twice: once in the APK and once in app storage.

Things to know before shipping a bundled build:

- The app grows by the model size (about 830 MB for Qwen2.5-0.5B).
- Google Play limits the base app download to 200 MB, so a bundled model there needs Play
  Asset Delivery (an install-time or fast-follow asset pack). Bundling as done here is meant
  for sideloading, enterprise distribution, testing and demos.
- The App Store accepts large apps, but downloads over a size limit need Wi-Fi.
- If you switch between bundled and download builds on the same folder, run a clean build
  (`dotnet clean` or delete `bin/` and `obj/`), so no model files are left in the app.

## Hosting the model on a static site

With the default `BundleModel=false`, the model is not shipped in the app package. On first launch the app checks for
`model/genai_config.json`; if it is missing, it shows the download size and a
**Download model** button, then fetches the files from your site.

1. **Publish the files.** Split the model into chunks and write a manifest:
   ```bash
   python3 tools/publish_model.py models/qwen2.5-0.5b-int4 site/models/qwen2.5-0.5b-int4
   ```
   This writes `manifest.json` plus the model files. Files larger than `--chunk-mb`
   (default 24 MiB) are split into `.partNNN` chunks, because many static hosts limit
   the size of a single file (for example GitHub Pages rejects files over 100 MB and
   Cloudflare Pages over 25 MiB; check your host's limits).
2. **Upload** the contents of `site/` to your static site.
3. **Point the app at it:** set `ModelBaseUrl` in `MauiProgram.cs` to the folder that
   contains `manifest.json`, with a trailing `/`. Use `https`.

How the download behaves (`Services/ModelDownloader.cs`):

- Every chunk and every whole file is checked against the SHA-256 in the manifest.
- Files go to `model.download/` first. Only when all of them verify is the folder renamed
  to `model/`, so a half-downloaded model is never loaded.
- If the download stops (app killed, network lost), tapping the button again keeps the
  chunks already verified and fetches only the rest.
- The downloader knows nothing about ONNX; it only fills a folder, so it works unchanged
  with another runtime or model.

To test against a local server, serve `site/` (`python3 -m http.server 8765` from inside
it) and set `ModelBaseUrl` to `http://localhost:8765/models/qwen2.5-0.5b-int4/`. The iOS
`Info.plist` allows plain `http` only for local addresses (`NSAllowsLocalNetworking`).
From the Android emulator, the host is `10.0.2.2`, and Android blocks plain `http` unless
you allow cleartext traffic, so use `https` there.

Not handled yet: updating to a newer model version (the app only checks that a model is
present), and pausing the download when the app goes to the background on iOS.

## Running

```bash
dotnet build -f net11.0-android
# then deploy from Visual Studio / Rider to an Android device or emulator
```

## Switching runtimes

The UI never touches a runtime directly. It calls `IIntentExtractor.ExtractAsync`.
To change how inference happens:

1. **Write a new class** that implements `IIntentExtractor`. For example
   `OnnxRuntimeCApiExtractor` (the lower-level ONNX Runtime, if you run your own
   tokenizer and decoding loop), `LlamaCppExtractor` (GGUF models via a binding), or a
   `CoreMlExtractor`.
2. **Reuse `ExtractionPrompt`** if your model takes the same kind of prompt. It holds the
   instructions and the JSON parsing, so the output format stays identical across runtimes.
   If the model uses a different chat template, change only `ExtractionPrompt.Build`.
3. **Register it in `MauiProgram.cs`**, replacing the `OnnxGenAiExtractor` line:
   ```csharp
   builder.Services.AddSingleton<IIntentExtractor>(_ => new LlamaCppExtractor(path));
   ```
   Nothing else changes: `MainPage` only sees the interface.
4. **Use a fake for tests**: an `IIntentExtractor` that returns fixed results lets you test
   the UI and the parsing without a model.

Where each piece lives: runtime-specific code goes in `Services/<Runtime>Extractor.cs`;
anything about the task (prompt, parsing, the result type) stays in `Services/`
outside the runtime files. Native packages are referenced only in the csproj.

## Using a different model

`ExtractionPrompt.Build` supports two chat formats: `ChatFormat.Qwen2` (the default,
`<|im_start|>` tags) and `ChatFormat.Phi3`. For another family, add a case to the switch
in `ExtractionPrompt.Build` and select it in `MauiProgram.cs`. `MaxNewTokens` and
`ContextLength` are in `OnnxGenAiExtractor.cs`.

## How it was built

Built with Claude as the coding assistant, from a blank MAUI template. The first pass:
scaffold with `dotnet new maui`, define the interface, then add the ONNX GenAI class and
the UI. The prompt uses a few-shot example for each case in the brief, and the parser
accepts JSON that the model wraps in extra text.

## Status

- Compiles for `net11.0-android` once the API 37 platform is installed (`dotnet build -f net11.0-android`).
- Phi-3.5-mini and Qwen2.5-0.5B both answer the three sample sentences correctly when run from Python on macOS (onnxruntime-genai 0.20.0). The app was also run in the iOS simulator (iPhone Air, Qwen2.5-0.5B) and returned the correct fields for all three sentences.
- Android, iOS simulator and iOS device (arm64) all build with .NET 11 and Xcode 27.2. Signing for a real iPhone still needs your own provisioning profile.
